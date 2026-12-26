// Energetic Response (能量反应) blast shape talent for Spheres of Power Destruction Sphere.
// - Grants a persistent toggle ability. While active, the caster is treated as armed with
//   destructive blast (melee touch, or ranged touch with Snap Shot feats) and replaces
//   their attacks of opportunity with destructive blast.
// - Cannot apply effects that increase casting time or spend SP to enhance blast damage.
// - Does not provoke AoO for casting, though making a ranged attack can still provoke normally.
using System;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereDestruction
    {
        internal static BlueprintFeature EnergeticResponseTalent { get; private set; }
        internal static BlueprintBuff EnergeticResponseBuff { get; private set; }
        internal static BlueprintActivatableAbility EnergeticResponseToggle { get; private set; }
        private static BlueprintItemWeapon s_EnergeticTouchWeapon;

        internal static bool IsEnergeticResponseActive(UnitEntityData unit)
        {
            if (unit?.Descriptor == null || EnergeticResponseTalent == null || EnergeticResponseBuff == null)
                return false;
            return unit.Descriptor.HasFact(EnergeticResponseTalent)
                   && unit.Descriptor.Buffs?.GetBuff(EnergeticResponseBuff) != null;
        }

        internal static void LoadEnergeticResponseCached(BlueprintsCache cache)
        {
            EnergeticResponseTalent = cache.Load(Id("DestructionTalentEnergeticResponse")) as BlueprintFeature;
            EnergeticResponseBuff = cache.Load(Id("DestructionEnergeticResponseBuff")) as BlueprintBuff;
            EnergeticResponseToggle = cache.Load(Id("DestructionEnergeticResponseToggle")) as BlueprintActivatableAbility;
            s_EnergeticTouchWeapon = cache.Load(BlueprintGuid.Parse(TouchWeaponId)) as BlueprintItemWeapon;
        }

        internal static void RegisterEnergeticResponseBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireRay,
            BlueprintItemWeapon touchWeapon)
        {
            s_EnergeticTouchWeapon = touchWeapon;

            const string desc =
                "你可以如同使用近战武器一般，以破坏轰击进行借机攻击。你被视为持有破坏轰击武装；若你具备用远程武器进行借机攻击的能力（如即时射击 Snap Shot），也可以用破坏轰击进行远程借机攻击。\n" +
                "以破坏轰击进行借机攻击视为一种（轰击形状），且你不能应用任何会增加施法时间的效果，也不能消耗魔力点来提升其伤害。以此方式使用破坏轰击不会因施法引发借机攻击，但若用于发动远程攻击，仍可能如常引发借机攻击。\n" +
                "开启此持久开关后，默认使用当前魔域工作台中的破坏轰击配方替代原本的借机攻击。";

            EnergeticResponseBuff = f.Buff("DestructionEnergeticResponseBuff", "能量反应",
                "已开启能量反应：你的借机攻击将默认被破坏轰击（近战接触，具备远程借机能力时可远程接触）取代。",
                Array.Empty<BlueprintComponent>());
            EnergeticResponseBuff.Stacking = StackingType.Replace;
            SetEnum(EnergeticResponseBuff, "m_Flags", "HiddenInUi");
            if (fireRay?.Icon != null) Set(EnergeticResponseBuff, "m_Icon", fireRay.Icon);

            EnergeticResponseToggle = f.Add(new BlueprintActivatableAbility
            {
                ActivationType = AbilityActivationType.Immediately,
                DeactivateImmediately = true,
                Group = ActivatableAbilityGroup.None,
                DoNotTurnOffOnRest = true,
                DeactivateIfCombatEnded = false
            }, "DestructionEnergeticResponseToggle", "能量反应（借机轰击）", desc);
            Set(EnergeticResponseToggle, "m_Buff", Ref<BlueprintBuffReference>(EnergeticResponseBuff));
            if (fireRay?.Icon != null) Set(EnergeticResponseToggle, "m_Icon", fireRay.Icon);

            var grantToggle = new AddFacts { name = "EnergeticResponseGrantToggle" };
            Set(grantToggle, "m_Facts", new[] { Ref<BlueprintUnitFactReference>(EnergeticResponseToggle) });

            EnergeticResponseTalent = f.Feature("DestructionTalentEnergeticResponse", "能量反应（轰击形状）",
                desc,
                CopyData(reqBase),
                grantToggle);
            EnergeticResponseTalent.IsClassFeature = true;
            EnergeticResponseTalent.Groups = new[] { FeatureGroup.Feat };
        }

        internal static void RegisterEnergeticResponseCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentEnergeticResponse", SphereIds.Destruction, "能量反应（轰击形状）",
                "授予持久开关：开启后视为持有破坏轰击武装，默认用破坏轰击取代借机攻击（禁用增加施法时间的效果与强化伤害）。",
                () => EnergeticResponseTalent, hasBase));
        }

        private static bool TryExecuteEnergeticResponseAoO(UnitAttackOfOpportunity command)
        {
            var executor = command?.Executor;
            var target = command?.Target;
            if (executor?.Descriptor == null || target?.Descriptor == null || target.Descriptor.State.IsDead)
                return false;
            if (!IsEnergeticResponseActive(executor))
                return false;

            var owner = executor.Descriptor;
            var recipe = ResolveRecipe(owner, BlastParent, "Touch").Clone();
            NormalizeRecipe(owner, recipe);

            // Energetic Response restrictions:
            // - Cannot spend SP to enhance blast damage
            // - Cannot apply effects that increase casting time
            recipe.SetFlag("EnhanceDamage", false);
            recipe.SetFlag("GatherEnergy", false);
            recipe.SetFlag("MultiSatellite", false);
            recipe.MetamagicMask = 0;

            float dist = (executor.Position - target.Position).magnitude;
            float meleeReach = executor.Stats.ReachRange.Meters + executor.Corpulence + target.Corpulence;
            bool hasSnapShot = (bool)executor.State.Features.SnapShot;
            bool isRanged = hasSnapShot && dist > meleeReach + 0.05f;

            recipe.TemplateKey = isRanged ? "Ray" : "Touch";

            int cost = CalculateRecipeCost(owner, recipe, recipe.TemplateKey);
            if (!SpheresRules.HasEnoughSP(owner, SphereIds.Destruction, cost))
                return false; // Fall back to normal weapon AoO if out of SP

            if (cost > 0)
                SpheresRules.SpendSP(owner, SphereIds.Destruction, cost);

            var sourceBp = isRanged ? BlastRay : BlastTouch;
            var ctx = new MechanicsContext(executor, target, sourceBp);
            var weaponBp = s_EnergeticTouchWeapon;
            var touchWeapon = weaponBp != null
                ? weaponBp.CreateEntity<ItemEntityWeapon>()
                : executor.Body?.EmptyHandWeapon;
            if (touchWeapon == null)
                return false;

            // Does not provoke AoO for casting, but a ranged attack can still provoke normally.
            var atkRoll = new RuleAttackRoll(executor, target, touchWeapon, 0)
            {
                Reason = new RuleReason(ctx),
                ForceFlatFooted = command.ForceFlatFooted,
                AttackType = isRanged ? AttackType.RangedTouch : AttackType.Touch,
                DoNotProvokeAttacksOfOpportunity = !isRanged
            };
            ctx.TriggerRule(atkRoll);
            if (!atkRoll.IsHit)
                return true;

            atkRoll.ConsumeMirrorImageIfNecessary();
            var sr = ctx.TriggerRule(new RuleSpellResistanceCheck(ctx, target));
            if (sr.IsSpellResisted)
                return true;

            ContextActionDestructiveBlast.ExecuteBlast(ctx, executor, target, recipe, isAoE: false, applyEnergyAuraBuff: false);
            return true;
        }

        // ---------- Harmony Patches ----------

        [HarmonyPatch(typeof(UnitHelper), nameof(UnitHelper.GetThreatHand))]
        private static class EnergeticResponseThreatHandPatch
        {
            private static void Postfix(UnitEntityData unit, ref WeaponSlot __result)
            {
                if (__result != null || unit == null) return;
                if (!IsEnergeticResponseActive(unit)) return;
                var primary = unit.Body?.PrimaryHand;
                if (primary != null && primary.HasWeapon)
                    __result = primary;
            }
        }

        [HarmonyPatch(typeof(UnitHelper), nameof(UnitHelper.GetThreatRange))]
        private static class EnergeticResponseThreatRangePatch
        {
            private static void Postfix(UnitEntityData unit, WeaponSlot hand, ref float? __result)
            {
                if (unit == null || hand == null) return;
                if (!IsEnergeticResponseActive(unit)) return;

                float baseReach = unit.Stats.ReachRange.Meters;
                if ((bool)unit.State.Features.SnapShot)
                {
                    float snapRange = baseReach
                                      + (unit.State.Features.ImprovedSnapShot ? 5.Feet().Meters : 0f)
                                      + (unit.State.Features.GreaterSnapShot ? 5.Feet().Meters : 0f);
                    if (!__result.HasValue || __result.Value < snapRange)
                        __result = snapRange;
                }
                else
                {
                    if (!__result.HasValue || __result.Value < baseReach)
                        __result = baseReach;
                }
            }
        }

        [HarmonyPatch(typeof(UnitAttackOfOpportunity), "OnAction")]
        private static class EnergeticResponseAoOActionPatch
        {
            private static bool Prefix(UnitAttackOfOpportunity __instance, ref UnitCommand.ResultType __result)
            {
                if (__instance == null) return true;
                if (!TryExecuteEnergeticResponseAoO(__instance)) return true;
                __result = UnitCommand.ResultType.Success;
                return false;
            }
        }
    }
}
