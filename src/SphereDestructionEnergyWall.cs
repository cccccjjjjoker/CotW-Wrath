// Energy Wall (能量墙) blast shape talent for Spheres of Power Destruction Sphere.
// - Base (+0 SP): 5 ft x 5 ft wall (AreaEffectShape.Wall), Concentration.
// - Enhanced Long Wall (WallEnhanced, +1 SP): 50 ft x 5 ft wall, no concentration, 1 round / CL (affected by Extend).
// - Hemispherical Dome (WallDome, +1 SP): approximated by AreaEffectShape.Cylinder, radius max(5, 5 * floor(CL/2)) ft,
//   no concentration, 1 round / CL (affected by Extend).
// - Reuses WallOfFireFxId (098a29fefbbc4564281afa5a6887cd2c) tinted by blast type via AreaEffectView.SpawnFxs.
// - Units already inside when created get a Reflex save to completely negate damage & effects.
// - Units entering/crossing after creation take destructive blast damage & effects directly (no save to avoid; SR applies; Epicenter compatible).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.ResourceLinks;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal sealed class EnergyWallState
    {
        public SphereAbilityRecipe Recipe;
        public int DC = 10;
        public int CasterLevel = 1;
        public bool IsDome;
        public bool IsEnhanced;
        public Color Tint = Color.white;
        public TimeSpan CreatedGameTime;
    }

    internal static class EnergyWallRegistry
    {
        private static readonly Dictionary<string, EnergyWallState> States = new Dictionary<string, EnergyWallState>();

        internal static void Register(AreaEffectEntityData area, EnergyWallState state)
        {
            if (area == null || state == null || string.IsNullOrEmpty(area.UniqueId)) return;
            PruneEnded();
            States[area.UniqueId] = state;
        }

        internal static EnergyWallState Get(AreaEffectEntityData area)
        {
            if (area == null || string.IsNullOrEmpty(area.UniqueId)) return null;
            return States.TryGetValue(area.UniqueId, out var s) ? s : null;
        }

        internal static void Remove(AreaEffectEntityData area)
        {
            if (area == null || string.IsNullOrEmpty(area.UniqueId)) return;
            States.Remove(area.UniqueId);
        }

        private static void PruneEnded()
        {
            if (States.Count < 16) return;
            var activeIds = new HashSet<string>(
                Game.Instance?.State?.AreaEffects?.Where(a => a != null && !a.IsEnded && !string.IsNullOrEmpty(a.UniqueId))
                    .Select(a => a.UniqueId) ?? Enumerable.Empty<string>());
            foreach (var key in States.Keys.Where(k => !activeIds.Contains(k)).ToArray())
                States.Remove(key);
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000070")]
    public sealed class DestructionEnergyWallRunAction : AbilityAreaEffectRunAction
    {
        private static readonly FieldInfo CreatedField = AccessTools.Field(typeof(AreaEffectEntityData), "m_CreationTime");

        internal static bool IsInitialSpawnWindow(AreaEffectEntityData area)
        {
            if (area == null || Game.Instance?.TimeController == null) return false;
            var state = EnergyWallRegistry.Get(area);
            var created = state != null ? state.CreatedGameTime : (CreatedField != null ? (TimeSpan)CreatedField.GetValue(area) : TimeSpan.Zero);
            return Game.Instance.TimeController.GameTime - created < TimeSpan.FromSeconds(0.15);
        }

        protected override void OnUnitEnter(MechanicsContext context, AreaEffectEntityData area, UnitEntityData unit)
        {
            if (area == null || area.IsEnded || unit?.Descriptor == null || unit.Descriptor.State.IsDead) return;
            if (IsInitialSpawnWindow(area)) return;

            var state = EnergyWallRegistry.Get(area);
            var caster = context?.MaybeCaster;
            if (state == null || caster?.Descriptor == null || state.Recipe == null) return;

            if (SphereDestruction.IsImmuneToOwnBlast(caster, unit)) return;
            if (context.HasMetamagic(Metamagic.Selective) && !caster.IsEnemy(unit)) return;

            var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, unit));
            if (sr.IsSpellResisted) return;

            // Crossing / entering an existing energy wall deals blast damage directly (no save to avoid).
            ContextActionDestructiveBlast.ExecuteBlast(context, caster, unit, state.Recipe.Clone(), isAoE: false, applyEnergyAuraBuff: false);
        }

        protected override void OnRound(MechanicsContext context, AreaEffectEntityData area)
        {
            // No periodic damage on round tick; damage triggers on spawn (Reflex negates) and on enter/crossing.
        }
    }

    internal static partial class SphereDestruction
    {
        internal const string WallOfFireFxAssetId = "098a29fefbbc4564281afa5a6887cd2c";
        private static readonly int[] DomeRadiusBuckets = { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50 };

        internal static BlueprintFeature EnergyWallTalent { get; private set; }
        internal static BlueprintAbility BlastEnergyWall { get; private set; }
        internal static BlueprintAbilityAreaEffect EnergyWallArea5 { get; private set; }
        internal static BlueprintAbilityAreaEffect EnergyWallArea50 { get; private set; }
        internal static readonly Dictionary<int, BlueprintAbilityAreaEffect> EnergyWallDomeAreas = new Dictionary<int, BlueprintAbilityAreaEffect>();

        private static readonly HashSet<BlueprintGuid> EnergyWallAreaGuids = new HashSet<BlueprintGuid>();
        private static readonly ConditionalWeakTable<IFxHandle, object> TintedWallHandles = new ConditionalWeakTable<IFxHandle, object>();

        internal static int GetEnergyWallDomeRadiusFeet(int cl)
        {
            int raw = Math.Max(5, 5 * (Math.Max(0, cl) / 2));
            return Math.Min(50, raw);
        }

        private static BlueprintAbilityAreaEffect GetOrNearestDomeArea(int radiusFeet)
        {
            if (EnergyWallDomeAreas.TryGetValue(radiusFeet, out var exact) && exact != null)
                return exact;
            int best = DomeRadiusBuckets[0];
            foreach (var b in DomeRadiusBuckets)
            {
                if (Math.Abs(b - radiusFeet) < Math.Abs(best - radiusFeet))
                    best = b;
            }
            return EnergyWallDomeAreas.TryGetValue(best, out var fallback) ? fallback : null;
        }

        internal static void ExecuteEnergyWall(MechanicsContext context, UnitEntityData caster, Vector3 targetPos, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int dc = context.Params?.DC ?? SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Destruction);
            bool isDome = recipe.HasFlag("WallDome");
            bool isEnhanced = !isDome && recipe.HasFlag("WallEnhanced");

            BlueprintAbilityAreaEffect areaBp;
            if (isDome)
            {
                int domeRadius = GetEnergyWallDomeRadiusFeet(cl);
                areaBp = GetOrNearestDomeArea(domeRadius);
            }
            else
            {
                areaBp = isEnhanced ? EnergyWallArea50 : EnergyWallArea5;
            }

            if (areaBp == null) return;

            bool needsConcentration = !isDome && !isEnhanced;
            int extendMult = context.HasMetamagic(Metamagic.Extend) ? 2 : 1;
            TimeSpan? duration = needsConcentration
                ? (TimeSpan?)null
                : TimeSpan.FromSeconds(Math.Max(1, cl) * 6.0 * extendMult);

            var targetWrapper = new TargetWrapper(targetPos);
            var area = AreaEffectsController.Spawn(context, areaBp, targetWrapper, duration);
            if (area == null) return;

            var state = new EnergyWallState
            {
                Recipe = recipe.Clone(),
                DC = dc,
                CasterLevel = cl,
                IsDome = isDome,
                IsEnhanced = isEnhanced,
                Tint = GetBlastTintColor(recipe),
                CreatedGameTime = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero
            };
            EnergyWallRegistry.Register(area, state);

            // Re-tint the spawned FX immediately if the view already exists
            if (area.View != null)
                BindEnergyWallFx(area.View, state.Tint);

            if (needsConcentration)
            {
                SphereConcentrationManager.BeginConcentration(
                    caster,
                    context.SourceAbilityContext?.Ability,
                    "能量墙",
                    maxRounds: 0,
                    onEnded: (c, reason) =>
                    {
                        if (!area.IsEnded) area.ForceEnd();
                        EnergyWallRegistry.Remove(area);
                    });
                SphereConcentrationManager.RegisterAreaEffect(caster, area);
            }

            // Units occupying the wall/dome space when created get a Reflex save to completely negate damage & effects.
            var insideUnits = new List<UnitEntityData>();
            var allUnits = Game.Instance?.State?.Units;
            if (allUnits != null)
            {
                if (isDome)
                {
                    float rMeters = areaBp.Size.Meters;
                    foreach (var u in allUnits)
                    {
                        if (u?.Descriptor == null || u.Descriptor.State.IsDead) continue;
                        Vector3 d = u.Position - targetPos;
                        d.y = 0f;
                        if (d.magnitude <= rMeters + u.Corpulence)
                            insideUnits.Add(u);
                    }
                }
                else
                {
                    // Wall oriented perpendicular to (targetPos - caster.Position), length = areaBp.Size, thickness = 5 ft
                    Vector3 forward = targetPos - caster.Position;
                    forward.y = 0f;
                    if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
                    forward.Normalize();
                    Vector3 right = new Vector3(forward.z, 0f, -forward.x);
                    float halfLen = areaBp.Size.Meters * 0.5f;
                    float halfThick = 5.Feet().Meters * 0.5f;

                    foreach (var u in allUnits)
                    {
                        if (u?.Descriptor == null || u.Descriptor.State.IsDead) continue;
                        Vector3 rel = u.Position - targetPos;
                        rel.y = 0f;
                        float along = Math.Abs(Vector3.Dot(rel, right));
                        float perp = Math.Abs(Vector3.Dot(rel, forward));
                        if (along <= halfLen + u.Corpulence && perp <= halfThick + u.Corpulence)
                            insideUnits.Add(u);
                    }
                }
            }

            var blastRecipe = recipe.Clone();
            foreach (var u in insideUnits)
            {
                if (IsImmuneToOwnBlast(caster, u)) continue;
                if (context.HasMetamagic(Metamagic.Selective) && !caster.IsEnemy(u)) continue;

                var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, u));
                if (sr.IsSpellResisted) continue;

                var save = context.TriggerRule(new RuleSavingThrow(u, SavingThrowType.Reflex, dc));
                if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                    save = context.TriggerRule(new RuleSavingThrow(u, SavingThrowType.Reflex, dc) { PersistentSpell = true });
                if (save.Success) continue; // Reflex negates on creation

                ContextActionDestructiveBlast.ExecuteBlast(context, caster, u, blastRecipe, isAoE: false, applyEnergyAuraBuff: false);
            }
        }

        private static void BindEnergyWallFx(AreaEffectView view, Color tint)
        {
            if (view == null) return;
            var handle = Get(view, "m_SpawnedFx") as IFxHandle;
            if (handle == null || handle.IsDestroyed || TintedWallHandles.TryGetValue(handle, out _)) return;
            TintedWallHandles.Add(handle, new object());
            handle.RunAfterSpawn(fxGo =>
            {
                if (!fxGo || handle.IsDestroyed) return;
                ApplyFxTint(fxGo, tint);
            });
        }

        internal static void LoadEnergyWallCached(BlueprintsCache cache)
        {
            EnergyWallTalent = cache.Load(Id("DestructionTalentEnergyWall")) as BlueprintFeature;
            BlastEnergyWall = cache.Load(Id("DestructiveBlastEnergyWall")) as BlueprintAbility;
            EnergyWallArea5 = cache.Load(Id("DestructionEnergyWallArea5")) as BlueprintAbilityAreaEffect;
            EnergyWallArea50 = cache.Load(Id("DestructionEnergyWallArea50")) as BlueprintAbilityAreaEffect;
            EnergyWallAreaGuids.Clear();
            if (EnergyWallArea5 != null) EnergyWallAreaGuids.Add(EnergyWallArea5.AssetGuid);
            if (EnergyWallArea50 != null) EnergyWallAreaGuids.Add(EnergyWallArea50.AssetGuid);

            EnergyWallDomeAreas.Clear();
            foreach (var r in DomeRadiusBuckets)
            {
                var bp = cache.Load(Id($"DestructionEnergyWallDome_{r}")) as BlueprintAbilityAreaEffect;
                if (bp != null)
                {
                    EnergyWallDomeAreas[r] = bp;
                    EnergyWallAreaGuids.Add(bp.AssetGuid);
                }
            }
        }

        internal static void RegisterEnergyWallBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireball,
            BlueprintAbility fireRay)
        {
            var icon = fireball?.Icon ?? fireRay?.Icon;

            BlueprintAbilityAreaEffect MakeWallArea(string token, string name, string desc, AreaEffectShape shape, int sizeFeet)
            {
                var run = new DestructionEnergyWallRunAction
                {
                    name = token + "Run",
                    UnitEnter = new ActionList { Actions = Array.Empty<GameAction>() },
                    UnitExit = new ActionList { Actions = Array.Empty<GameAction>() },
                    UnitMove = new ActionList { Actions = Array.Empty<GameAction>() },
                    Round = new ActionList { Actions = Array.Empty<GameAction>() }
                };
                var area = f.Add(new BlueprintAbilityAreaEffect
                {
                    Shape = shape,
                    Size = new Feet(sizeFeet),
                    Fx = new PrefabLink { AssetId = WallOfFireFxAssetId },
                    AffectEnemies = true,
                    AggroEnemies = true,
                    AffectDead = false,
                    SpellResistance = true,
                    CanBeUsedInTacticalCombat = false,
                    ComponentsArray = new BlueprintComponent[] { run }
                }, token, name, desc);
                SetEnum(area, "m_TargetType", "Any");
                Set(area, "m_TickRoundAfterSpawn", false);
                EnergyWallAreaGuids.Add(area.AssetGuid);
                return area;
            }

            EnergyWallAreaGuids.Clear();
            EnergyWallArea5 = MakeWallArea(
                "DestructionEnergyWallArea5",
                "能量墙",
                "5 尺 × 5 尺的破坏能量墙。生成时处于其中的生物可进行反射豁免完全避免伤害；之后穿过或进入能量墙的生物直接承受破坏轰击效果。",
                AreaEffectShape.Wall,
                5);

            EnergyWallArea50 = MakeWallArea(
                "DestructionEnergyWallArea50",
                "能量墙（强化）",
                "50 尺 × 5 尺的强化破坏能量墙，无需专注，持续 1 轮/施法者等级。生成时处于其中的生物可进行反射豁免完全避免伤害；之后穿过或进入能量墙的生物直接承受破坏轰击效果。",
                AreaEffectShape.Wall,
                50);

            EnergyWallDomeAreas.Clear();
            foreach (var r in DomeRadiusBuckets)
            {
                var dome = MakeWallArea(
                    $"DestructionEnergyWallDome_{r}",
                    "能量罩",
                    $"半径 {r} 尺的半球形破坏能量罩（柱形近似），无需专注，持续 1 轮/施法者等级。生成时处于其中的生物可进行反射豁免完全避免伤害；之后进入能量罩的生物直接承受破坏轰击效果。",
                    AreaEffectShape.Cylinder,
                    r);
                EnergyWallDomeAreas[r] = dome;
            }

            const string wallDesc =
                "将破坏轰击塑造成一道 5 尺 × 5 尺的能量墙（专注维持）。生成时站在其空间内的生物可进行反射豁免完全避免伤害与效果；之后穿过或进入能量墙的生物将直接承受破坏轰击效果（受法术抗力影响）。\n" +
                "• 强化长墙（+1 SP）：改为 50 尺长的能量墙，无需专注，持续 1 轮/CL。\n" +
                "• 半球形能量罩（+1 SP）：改为半径 max(5, 5 × floor(CL/2)) 尺的半球形能量罩（以柱形区域近似），无需专注，持续 1 轮/CL。";

            EnergyWallTalent = MakeTalent(f, "DestructionTalentEnergyWall", "能量墙（轰击形状）", wallDesc, reqBase);

            BlastEnergyWall = MakeBlastVariant(f, "DestructiveBlastEnergyWall", "破坏轰击：能量墙", wallDesc,
                icon, AbilityRange.Close, isAoE: true, shapeId: "EnergyWall", requiredFeature: EnergyWallTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergyWall.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastEnergyWall.CanTargetPoint = true;
            BlastEnergyWall.CanTargetEnemies = true;
            BlastEnergyWall.CanTargetFriends = true;
            BlastEnergyWall.CanTargetSelf = true;
            BlastEnergyWall.SpellResistance = false;
        }

        internal static void RegisterEnergyWallCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentEnergyWall", SphereIds.Destruction, "能量墙（轰击形状）",
                "塑造成 5 尺能量墙（专注维持）。可 +1 SP 强化为 50 尺长墙或半径 max(5, 5/2 CL) 尺的半球形能量罩（免专注，1 轮/CL）。生成时反射豁免抵消，穿过直接受伤。",
                () => EnergyWallTalent, hasBase));
        }

        [HarmonyPatch(typeof(AreaEffectView), nameof(AreaEffectView.SpawnFxs))]
        private static class EnergyWallSpawnFxTintPatch
        {
            static void Postfix(AreaEffectView __instance)
            {
                if (__instance == null) return;
                var bpRef = Get(__instance, "m_Blueprint") as BlueprintAbilityAreaEffectReference;
                var bp = bpRef?.Get();
                if (bp == null || !EnergyWallAreaGuids.Contains(bp.AssetGuid)) return;

                var entity = __instance.Data as AreaEffectEntityData;
                var state = EnergyWallRegistry.Get(entity);
                if (state != null)
                    BindEnergyWallFx(__instance, state.Tint);
            }
        }
    }
}
