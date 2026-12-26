// Blast Salvo (复数轰击 / 轰击齐射) blast shape talent for Spheres of Power Destruction Sphere.
// Also includes UniversalRayAutoRetargetPatch: automatically redirects multi-projectile
// attack-roll ray spells to the nearest living enemy within range when the current target dies.
//
// Blast Salvo rules:
// - Base (+0 SP): fires 2 streams of destructive blast (default Ranged Touch; optional SalvoTouch toggle for Melee Touch).
// - SalvoEmpower (+1 SP): fires 3 + floor(CL / 6) streams (i.e. +1 stream, plus +1 per 6 CL).
// - Total blast damage dice D are evenly distributed across streams, with any remainder placed on the last stream.
// - Each stream must receive at least 1 die; if D < requested streams, actual stream count is capped to D.
// - Regardless of how many streams hit the same target:
//     - Blast type effects, Cascade Failure, and Admixture feats trigger at most ONCE per target.
//     - Separate streams still perform independent attack rolls, SR checks, and damage.
// - Automatically switches to the nearest living enemy in range if the current target dies between streams.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.Controllers.Projectiles;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.Items;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    // Persisted next to the mod assembly; ModMenu toggle controls this at runtime (immediate effect).
    internal static class RayAutoRetargetSettings
    {
        private const string FileName = "ray-auto-retarget.json";
        private static readonly object Gate = new object();
        private static bool? enabled;

        internal static bool Enabled
        {
            get { lock (Gate) return enabled ?? (bool)(enabled = Load()); }
        }

        internal static void Set(bool value)
        {
            lock (Gate) { enabled = value; Save(value); }
        }

        private static string FilePath
        {
            get
            {
                try
                {
                    var dir = Path.GetDirectoryName(typeof(RayAutoRetargetSettings).Assembly.Location);
                    if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, FileName);
                }
                catch { }
                return null;
            }
        }

        private static bool Load()
        {
            try
            {
                var path = FilePath;
                if (path == null || !File.Exists(path)) return true; // on by default
                var text = File.ReadAllText(path);
                var match = System.Text.RegularExpressions.Regex.Match(text, "\"enabled\"\\s*:\\s*(true|false)");
                if (match.Success) return match.Groups[1].Value == "true";
            }
            catch { }
            return true;
        }

        private static void Save(bool value)
        {
            try
            {
                var path = FilePath;
                if (path != null) File.WriteAllText(path,
                    "{\n  \"enabled\": " + (value ? "true" : "false") + "\n}\n");
            }
            catch { }
        }
    }

    internal sealed class SalvoCastState
    {
        public readonly HashSet<string> TypeEffectTargets = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> CascadeTargets = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> AdmixtureTargets = new HashSet<string>(StringComparer.Ordinal);
    }

    internal sealed class RayRetargetState
    {
        public UnitEntityData Caster;
        public UnitEntityData OriginalTarget;
        public UnitEntityData CurrentTarget;
        public float RangeMeters;
        public bool Redirected;
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000080")]
    public sealed class AbilityDeliverDestructionSalvo : AbilityDeliverEffect
    {
        public BlueprintProjectileReference ProjectileRef;

        public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper target)
        {
            var caster = context?.MaybeCaster;
            var currentTarget = target?.Unit;
            if (caster?.Descriptor == null || currentTarget == null) yield break;

            var bp = context.AbilityBlueprint;
            var recipe = SphereDestruction.ResolveRecipe(caster.Descriptor, bp, "BlastSalvo");
            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            bool enhanceDamage = recipe.HasFlag("EnhanceDamage");
            int maxBaseDice = context.HasMetamagic(Metamagic.Intensified) ? 15 : 10;
            int totalDice = enhanceDamage ? Math.Max(2, cl) : (1 + Math.Max(0, cl - 1) / 2);
            if (!enhanceDamage && totalDice > maxBaseDice) totalDice = maxBaseDice;
            if (totalDice < 1) yield break;

            int requestedStreams = SphereDestruction.GetSalvoStreamCount(cl, recipe.HasFlag("SalvoEmpower"));
            int streamCount = Math.Min(requestedStreams, totalDice);
            int[] dicePerStream = SphereDestruction.DistributeSalvoDice(totalDice, streamCount);

            bool isTouch = recipe.HasFlag("SalvoTouch");
            float rangeMeters = isTouch
                ? Math.Max(6.Feet().Meters, caster.Corpulence + 5.Feet().Meters)
                : SphereDestruction.GetSalvoEffectiveRangeMeters(caster, context);

            var projBp = ProjectileRef?.Get();
            var rayWeaponBp = BlueprintRoot.Instance?.SystemMechanics?.RayWeapon;
            var touchWeaponBp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse("bb337517547de1a4189518d404ec49d4"));
            var weaponBp = isTouch ? (touchWeaponBp ?? rayWeaponBp) : rayWeaponBp;

            var castRoot = context.SourceAbilityContext ?? context;
            var salvoState = SphereDestruction.SalvoStates.GetValue(castRoot, _ => new SalvoCastState());
            // Ensure castRoot is referenced so SalvoStates entry lives for the entire delivery.
            GC.KeepAlive(salvoState);

            for (int i = 0; i < streamCount; i++)
            {
                if (caster.Descriptor.State.IsDead) yield break;

                // If the current target is dead, auto-retarget the nearest living enemy in range.
                if (currentTarget == null || SphereDestruction.IsUnitDeadOrInvalid(currentTarget))
                {
                    var next = SphereDestruction.FindNearestLivingEnemyInRange(caster, currentTarget, rangeMeters);
                    if (next == null) yield break;
                    currentTarget = next;
                }

                if (!isTouch && projBp != null && Game.Instance?.ProjectileController != null)
                {
                    var proj = Game.Instance.ProjectileController.Launch(caster, currentTarget, projBp);
                    if (proj != null)
                    {
                        proj.IsFirstProjectile = (i == 0);
                        while (!proj.IsHit)
                        {
                            if (proj.Cleared) break;
                            yield return null;
                        }
                    }
                }
                else if (isTouch && i > 0)
                {
                    // Yield one frame between melee touch strikes so death/state updates settle.
                    yield return null;
                }

                RuleAttackRoll attackRoll = null;
                if (weaponBp != null)
                {
                    attackRoll = new RuleAttackRoll(caster, currentTarget, weaponBp.CreateEntity<ItemEntityWeapon>(), 0)
                    {
                        AttackType = isTouch ? AttackType.Touch : AttackType.RangedTouch
                    };
                    context.TriggerRule(attackRoll);
                    attackRoll.ConsumeMirrorImageIfNecessary();
                }

                int? prevDice = SphereDestruction.s_SalvoDiceOverride;
                SphereDestruction.s_SalvoDiceOverride = dicePerStream[i];
                try
                {
                    yield return new AbilityDeliveryTarget(currentTarget) { AttackRoll = attackRoll };
                }
                finally
                {
                    SphereDestruction.s_SalvoDiceOverride = prevDice;
                }
            }
        }
    }

    internal static partial class SphereDestruction
    {
        internal static BlueprintFeature BlastSalvoTalent { get; private set; }
        internal static BlueprintAbility BlastSalvo { get; private set; }

        [ThreadStatic]
        internal static int? s_SalvoDiceOverride;

        internal static readonly ConditionalWeakTable<MechanicsContext, SalvoCastState> SalvoStates =
            new ConditionalWeakTable<MechanicsContext, SalvoCastState>();

        [ThreadStatic]
        private static RayRetargetState s_ActiveRayRetarget;

        private static readonly FieldInfo RuleTargetField =
            AccessTools.Field(typeof(RulebookTargetEvent), "Target");

        internal static int GetSalvoStreamCount(int cl, bool empowered)
            => empowered ? (3 + Math.Max(0, cl) / 6) : 2;

        internal static int[] DistributeSalvoDice(int totalDice, int streamCount)
        {
            if (streamCount <= 0 || totalDice <= 0) return Array.Empty<int>();
            streamCount = Math.Min(streamCount, totalDice);
            int[] result = new int[streamCount];
            int baseDice = totalDice / streamCount;
            int remainder = totalDice % streamCount;
            for (int i = 0; i < streamCount; i++)
                result[i] = (i == streamCount - 1) ? (baseDice + remainder) : baseDice;
            return result;
        }

        internal static bool IsUnitDeadOrInvalid(UnitEntityData unit)
            => unit == null || !unit.IsInGame || unit.Descriptor?.State == null || unit.Descriptor.State.IsDead || unit.HPLeft <= 0;

        internal static float GetSalvoEffectiveRangeMeters(UnitEntityData caster, AbilityExecutionContext context)
        {
            if (caster?.Descriptor == null) return 25.Feet().Meters;
            int cl = context?.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            AbilityRange rng = AbilityRange.Close;
            if (ExtendedRangeTalent != null)
            {
                int steps = caster.Descriptor.GetFact(ExtendedRangeTalent)?.GetRank() ?? 0;
                for (int i = 0; i < steps; i++)
                {
                    if (rng == AbilityRange.Close) rng = AbilityRange.Medium;
                    else if (rng == AbilityRange.Medium) rng = AbilityRange.Long;
                }
            }
            if (context != null && context.HasMetamagic(Metamagic.Reach))
            {
                if (rng == AbilityRange.Close) rng = AbilityRange.Medium;
                else if (rng == AbilityRange.Medium) rng = AbilityRange.Long;
            }
            switch (rng)
            {
                case AbilityRange.Medium: return (100 + 10 * cl).Feet().Meters;
                case AbilityRange.Long: return (400 + 40 * cl).Feet().Meters;
                default: return (25 + 5 * (cl / 2)).Feet().Meters;
            }
        }

        internal static float GetAbilityRangeMeters(UnitEntityData caster, AbilityExecutionContext context)
        {
            if (caster == null || context?.AbilityBlueprint == null) return 30.Feet().Meters;
            int cl = context.Params?.CasterLevel ?? 1;
            AbilityRange rng = context.Ability?.Range ?? context.AbilityBlueprint.Range;
            if (context.HasMetamagic(Metamagic.Reach))
            {
                if (rng == AbilityRange.Touch) rng = AbilityRange.Close;
                else if (rng == AbilityRange.Close) rng = AbilityRange.Medium;
                else if (rng == AbilityRange.Medium) rng = AbilityRange.Long;
            }
            switch (rng)
            {
                case AbilityRange.Touch: return Math.Max(6.Feet().Meters, caster.Corpulence + 5.Feet().Meters);
                case AbilityRange.Close: return (25 + 5 * (cl / 2)).Feet().Meters;
                case AbilityRange.Medium: return (100 + 10 * cl).Feet().Meters;
                case AbilityRange.Long: return (400 + 40 * cl).Feet().Meters;
                case AbilityRange.Custom: return Math.Max(5.Feet().Meters, context.AbilityBlueprint.CustomRange.Meters);
                default: return 35.Feet().Meters;
            }
        }

        internal static UnitEntityData FindNearestLivingEnemyInRange(UnitEntityData caster, UnitEntityData deadTarget, float maxRangeMeters)
        {
            if (caster == null || Game.Instance?.State?.Units == null) return null;
            UnitEntityData best = null;
            float bestDist = float.MaxValue;
            Vector3 casterPos = caster.Position;
            float casterCorp = caster.Corpulence;

            foreach (var u in Game.Instance.State.Units)
            {
                if (u == null || u == caster || u == deadTarget) continue;
                if (IsUnitDeadOrInvalid(u)) continue;
                if (!caster.IsEnemy(u)) continue;

                float distFromCaster = Math.Max(0f, (u.Position - casterPos).magnitude - casterCorp - u.Corpulence);
                if (distFromCaster > maxRangeMeters) continue;

                if (distFromCaster < bestDist)
                {
                    bestDist = distFromCaster;
                    best = u;
                }
            }
            return best;
        }

        internal static void LoadBlastSalvoCached(BlueprintsCache cache)
        {
            BlastSalvoTalent = cache.Load(Id("DestructionTalentBlastSalvo")) as BlueprintFeature;
            BlastSalvo = cache.Load(Id("DestructiveBlastSalvo")) as BlueprintAbility;
        }

        internal static void RegisterBlastSalvoBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireRay,
            BlueprintAbility fireball,
            AbilityDeliverProjectile rayProj)
        {
            var icon = fireRay?.Icon ?? fireball?.Icon;
            BlueprintProjectile salvoProj = null;
            var refs = rayProj != null ? (Get(rayProj, "m_Projectiles") as BlueprintProjectileReference[]) : null;
            if (refs != null && refs.Length > 0)
                salvoProj = refs[0]?.Get();

            var salvoDelivery = new AbilityDeliverDestructionSalvo
            {
                name = "DestructiveBlastSalvoDelivery",
                ProjectileRef = salvoProj != null ? Ref<BlueprintProjectileReference>(salvoProj) : null
            };

            const string desc =
                "你不再只释放单一发破坏轰击，而是齐射出一轮毁灭能量：\n" +
                "• 默认发出 2 道涌流（远程接触攻击；可在工作台勾选改为近战接触涌流）。\n" +
                "• 可额外消耗 1 SP 将涌流数量提升至 3 + floor(CL/6) 道。\n" +
                "• 总伤害骰自动平均分配到每道涌流（多余骰数加在最后一发）；每道至少须分配 1 颗骰子，不足时自动截断涌流数。\n" +
                "• 若当前目标在齐射途中死亡，后续涌流会自动切换至射程内最近的存活敌人。\n" +
                "• 同一目标即使被多道涌流击中，轰击类型效果、倾泻破灭与混爆专长也只对其生效一次。";

            BlastSalvoTalent = MakeTalent(f, "DestructionTalentBlastSalvo", "复数轰击（轰击形状）", desc, reqBase);

            BlastSalvo = MakeBlastVariant(f, "DestructiveBlastSalvo", "破坏轰击：复数轰击", desc,
                icon, AbilityRange.Close, isAoE: false, shapeId: "BlastSalvo", requiredFeature: BlastSalvoTalent,
                isCustomSlot: false, slotIndex: -1, salvoDelivery);
            BlastSalvo.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastSalvo.CanTargetEnemies = true;
            BlastSalvo.CanTargetFriends = true;
            BlastSalvo.CanTargetSelf = false;
        }

        internal static void RegisterBlastSalvoCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentBlastSalvo", SphereIds.Destruction, "复数轰击（轰击形状）",
                "齐射 2 道破坏轰击涌流（可 +1 SP 增至 3 + floor(CL/6) 道；可选近战接触）。伤害骰自动平均分配（余数归末发），目标死亡自动切换最近敌人；同目标附加效果仅生效一次。",
                () => BlastSalvoTalent, hasBase));
        }

        // ---------- Universal Multi-Ray Auto-Retarget ----------

        private static bool HasEbonsDynamicProjectile(BlueprintAbility bp)
        {
            if (bp?.ComponentsArray == null) return false;
            foreach (var c in bp.ComponentsArray)
            {
                if (c != null && c.GetType().Name == "AbilityDeliverProjectileDynamic")
                    return true;
            }
            return false;
        }

        [HarmonyPatch(typeof(AbilityDeliverProjectile), nameof(AbilityDeliverProjectile.Deliver), new[] { typeof(AbilityExecutionContext), typeof(TargetWrapper) })]
        private static class UniversalRayAutoRetargetPatch
        {
            private static void Postfix(AbilityDeliverProjectile __instance, AbilityExecutionContext context, TargetWrapper target, ref IEnumerator<AbilityDeliveryTarget> __result)
            {
                if (!RayAutoRetargetSettings.Enabled) return;
                if (__result == null || __instance == null || context?.MaybeCaster == null) return;
                if (__instance.Type != AbilityProjectileType.Simple || !__instance.NeedAttackRoll) return;
                if (target == null || !target.IsUnit) return;
                // Avoid interfering with Ebon's Content Mod dynamic multi-projectile spells.
                if (HasEbonsDynamicProjectile(context.AbilityBlueprint)) return;
                var projRefs = __instance.Projectiles;
                if (projRefs.Length <= 1) return;

                var state = new RayRetargetState
                {
                    Caster = context.MaybeCaster,
                    OriginalTarget = target.Unit,
                    CurrentTarget = target.Unit,
                    RangeMeters = GetAbilityRangeMeters(context.MaybeCaster, context)
                };
                __result = WrapRayRetarget(__result, state);
            }
        }

        private static IEnumerator<AbilityDeliveryTarget> WrapRayRetarget(IEnumerator<AbilityDeliveryTarget> inner, RayRetargetState state)
        {
            while (true)
            {
                bool moved;
                var prev = s_ActiveRayRetarget;
                s_ActiveRayRetarget = state;
                try
                {
                    moved = inner.MoveNext();
                }
                finally
                {
                    s_ActiveRayRetarget = prev;
                }

                if (!moved) yield break;

                var cur = inner.Current;
                if (cur != null && state.Redirected && state.CurrentTarget != null && cur.Target?.Unit == state.OriginalTarget)
                {
                    yield return new AbilityDeliveryTarget(state.CurrentTarget)
                    {
                        AttackRoll = cur.AttackRoll,
                        Projectile = cur.Projectile
                    };
                }
                else
                {
                    yield return cur;
                }
            }
        }

        [HarmonyPatch]
        private static class UniversalRayLaunchRetargetPatch
        {
            [HarmonyTargetMethods]
            private static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var m in typeof(ProjectileController).GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (m.Name != "Launch") continue;
                    var ps = m.GetParameters();
                    if (ps.Length >= 3 && ps[1].ParameterType == typeof(TargetWrapper) && ps[2].ParameterType == typeof(BlueprintProjectile))
                        yield return m;
                }
            }

            private static void Prefix(ref TargetWrapper target)
            {
                var state = s_ActiveRayRetarget;
                if (state == null || target == null || !target.IsUnit) return;
                if (state.CurrentTarget == null) state.CurrentTarget = target.Unit;
                if (target.Unit != state.OriginalTarget && target.Unit != state.CurrentTarget) return;

                if (IsUnitDeadOrInvalid(state.CurrentTarget))
                {
                    var next = FindNearestLivingEnemyInRange(state.Caster, state.CurrentTarget, state.RangeMeters);
                    if (next != null)
                    {
                        state.CurrentTarget = next;
                        state.Redirected = true;
                        target = new TargetWrapper(next);
                    }
                }
                else if (state.Redirected && state.CurrentTarget != null)
                {
                    target = new TargetWrapper(state.CurrentTarget);
                }
            }
        }

        [HarmonyPatch(typeof(RuleAttackRoll), nameof(RuleAttackRoll.OnTrigger))]
        private static class UniversalRayAttackRetargetPatch
        {
            private static void Prefix(RuleAttackRoll __instance)
            {
                var state = s_ActiveRayRetarget;
                if (state == null || !state.Redirected || state.CurrentTarget == null || __instance == null) return;
                if (__instance.Initiator != state.Caster) return;
                if (__instance.Target != state.OriginalTarget) return;
                RuleTargetField?.SetValue(__instance, state.CurrentTarget);
            }
        }

        [HarmonyPatch(typeof(AbilityDeliverDestructionSalvo), nameof(AbilityDeliverDestructionSalvo.Deliver), new[] { typeof(AbilityExecutionContext), typeof(TargetWrapper) })]
        private static class DestructionDeliverSalvoTintPatch
        {
            private static void Postfix(AbilityExecutionContext context, ref IEnumerator<AbilityDeliveryTarget> __result)
            {
                if (__result == null) return;
                var bp = context?.AbilityBlueprint;
                if (bp?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                var caster = context.MaybeCaster?.Descriptor;
                if (caster == null) return;
                var recipe = ResolveRecipe(caster, bp, "BlastSalvo");
                Color tint = GetBlastTintColor(recipe);
                __result = WrapBlastDelivery(__result, tint, null);
            }
        }
    }
}
