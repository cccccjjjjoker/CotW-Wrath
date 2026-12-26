// Additional Destruction Sphere (破坏魔域) talents batch:
// - Penetrating Blast (贯穿轰击): CL 5; ignore CL energy resistance (+1 SP: 2x CL and treat immunity as 40 res).
// - Energy Strike (聚能打击): Standard action weapon strike + destructive blast on hit; no cast AoO; cannot reduce below Standard.
// - Guided Blast (引导轰击): +1 SP toggle for +20 circumstance bonus on blast attack rolls.
// - Attracting Blast (引电轰击): Electricity blast; target takes -2 AC for 1 round.
// - Alkali Blast (碱性轰击): Acid blast using d4 dice; ranged Trip combat maneuver (CL + casting stat).
// - Adhesive Blast (黏液轰击): Acid blast; Reflex save or Entangled + CantMove for 1 round.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    [TypeId("b7a1c0024d9a4c1b8e21a00100000020")]
    public sealed class PrerequisiteDestructionCasterLevel : Prerequisite
    {
        public int RequiredCL = 5;

        protected override bool CheckInternal(
            Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState selectionState,
            UnitDescriptor unit,
            Kingmaker.UnitLogic.Class.LevelUp.LevelUpState state)
        {
            if (unit == null) return false;
            return SpheresRules.GetSphereCasterLevel(unit, SphereIds.Destruction) >= RequiredCL;
        }

        protected override string GetUITextInternal(UnitDescriptor unit)
            => $"破坏魔域施法者等级 {RequiredCL} 级";
    }

    internal static partial class SphereDestruction
    {
        internal sealed class PenetratingDamageInfo
        {
            public int IgnoreAmount;
            public bool TreatImmunityAs40;
            public UnitEntityData Caster;
        }

        internal static readonly ConditionalWeakTable<BaseDamage, PenetratingDamageInfo> PenetratingDamages =
            new ConditionalWeakTable<BaseDamage, PenetratingDamageInfo>();

        // Features
        internal static BlueprintFeature PenetratingBlastTalent { get; private set; }
        internal static BlueprintFeature EnergyStrikeTalent { get; private set; }
        internal static BlueprintFeature GuidedBlastTalent { get; private set; }
        internal static BlueprintFeature AttractingBlastTalent { get; private set; }
        internal static BlueprintFeature AlkaliBlastTalent { get; private set; }
        internal static BlueprintFeature AdhesiveBlastTalent { get; private set; }

        // Abilities & Buffs
        internal static BlueprintAbility BlastEnergyStrike { get; private set; }
        internal static BlueprintBuff AttractingAcDebuff { get; private set; }
        internal static BlueprintBuff AdhesiveEntangledBuff { get; private set; }

        internal static bool IsAttackRollShape(string shapeId)
            => shapeId == "Ray" || shapeId == "Touch" || shapeId == "Chain" || shapeId == "EnergyStrike" || shapeId == "BlastSalvo";

        internal static void LoadBatchTalentsCached(BlueprintsCache cache)
        {
            PenetratingBlastTalent = cache.Load(Id("DestructionTalentPenetrating")) as BlueprintFeature;
            EnergyStrikeTalent = cache.Load(Id("DestructionTalentEnergyStrike")) as BlueprintFeature;
            GuidedBlastTalent = cache.Load(Id("DestructionTalentGuided")) as BlueprintFeature;
            AttractingBlastTalent = cache.Load(Id("DestructionTalentAttracting")) as BlueprintFeature;
            AlkaliBlastTalent = cache.Load(Id("DestructionTalentAlkali")) as BlueprintFeature;
            AdhesiveBlastTalent = cache.Load(Id("DestructionTalentAdhesive")) as BlueprintFeature;

            BlastEnergyStrike = cache.Load(Id("DestructiveBlastEnergyStrike")) as BlueprintAbility;
            AttractingAcDebuff = cache.Load(Id("DestructionAttractingAcDebuff")) as BlueprintBuff;
            AdhesiveEntangledBuff = cache.Load(Id("DestructionAdhesiveEntangledBuff")) as BlueprintBuff;
        }

        internal static void RegisterBatchTalentsBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility acidRay,
            BlueprintAbility elecRay,
            BlueprintAbility fireRay)
        {
            // 1. Debuff buffs
            AttractingAcDebuff = f.Buff("DestructionAttractingAcDebuff", "引电易伤",
                "受到引电轰击伤害，AC 承受 -2 减值，持续 1 轮。",
                new AddStatBonus { name = "DestructionAttractingAC", Stat = StatType.AC, Value = -2, Descriptor = ModifierDescriptor.UntypedStackable },
                new SpellDescriptorComponent { name = "DestructionAttractingDesc", Descriptor = SpellDescriptor.Electricity });
            AttractingAcDebuff.Stacking = StackingType.Replace;
            if (elecRay?.Icon != null) Set(AttractingAcDebuff, "m_Icon", elecRay.Icon);

            AdhesiveEntangledBuff = f.Buff("DestructionAdhesiveEntangledBuff", "黏液缠缚",
                "被黏液轰击的粘稠酸性树液缠住，陷入纠缠且无法移动，持续 1 轮。",
                new AddCondition { name = "DestructionAdhesiveEntangledCond", Condition = UnitCondition.Entangled },
                new AddCondition { name = "DestructionAdhesiveCantMoveCond", Condition = UnitCondition.CantMove },
                new SpellDescriptorComponent { name = "DestructionAdhesiveDesc", Descriptor = SpellDescriptor.Acid });
            AdhesiveEntangledBuff.Stacking = StackingType.Replace;
            if (acidRay?.Icon != null) Set(AdhesiveEntangledBuff, "m_Icon", acidRay.Icon);

            // 2. Talent features
            var reqCl5 = new PrerequisiteDestructionCasterLevel { name = "ReqDestructionPenetratingCL5", Group = Prerequisite.GroupType.All, RequiredCL = 5 };
            PenetratingBlastTalent = f.Feature("DestructionTalentPenetrating", "贯穿轰击",
                "你的破坏轰击自动忽略等同于你施法者等级的能量抗力。你可以在工作台开启额外选项消耗 1 点魔力点，将此效果提升至施法者等级的两倍，且在面对能量免疫效果时视为具备 40 点能量抗力。",
                CopyData(reqBase), reqCl5);
            PenetratingBlastTalent.IsClassFeature = true;
            PenetratingBlastTalent.Groups = new[] { FeatureGroup.Feat };

            EnergyStrikeTalent = MakeTalent(f, "DestructionTalentEnergyStrike", "聚能打击（轰击形状）",
                "以一个标准动作，你可以进行一次单独的武器攻击并同时释放破坏轰击。此次施法无法缩减至低于标准动作，且不会因施法引发借机攻击（但若进行的是远程攻击，仍可能如常引发）。若武器攻击命中目标，目标同时受到破坏轰击的命中与影响。若使用霰弹类散射武器，破坏轰击仅作用于攻击时选定的单一目标。",
                reqBase);

            GuidedBlastTalent = MakeTalent(f, "DestructionTalentGuided", "引导轰击（轰击形状）",
                "你可以在工作台消耗 1 点魔力点，为你破坏轰击的攻击检定提供 +20 环境加值。",
                reqBase);

            AttractingBlastTalent = MakeTalent(f, "DestructionTalentAttracting", "引电轰击（轰击类型，电）",
                "你可以将破坏轰击的伤害类型由钝击改为电击。被电击伤害的目标在 AC 上承受 -2 减值，持续 1 轮。",
                reqBase);

            AlkaliBlastTalent = MakeTalent(f, "DestructionTalentAlkali", "碱性轰击（轰击类型，酸）",
                "你的破坏轰击造成强酸伤害，并使用 d4 替代 d6 作为伤害骰。你可以从远程对被碱性轰击命中、或（若需要豁免）未通过反射豁免的一个或多个目标进行摔绊战技检定。此检定的战技加值为你的「施法者等级 + 施法属性调整值」。",
                reqBase);

            AdhesiveBlastTalent = MakeTalent(f, "DestructionTalentAdhesive", "黏液轰击（轰击类型，酸）",
                "你将破坏轰击转化为粘稠的酸性树液。你的破坏轰击造成强酸伤害，且任何被该攻击命中、或（若需要豁免）未通过反射豁免的生物必须通过一次反射豁免，否则陷入纠缠且无法移动，持续 1 轮。",
                reqBase);

            // 3. Energy Strike variant ability
            BlastEnergyStrike = MakeBlastVariant(f, "DestructiveBlastEnergyStrike", "破坏轰击：聚能打击",
                "以标准动作进行一次武器攻击并同时释放破坏轰击。施法无法缩减至低于标准动作，且不会因施法引发借机攻击。命中时目标同时受到破坏轰击伤害与效果。",
                fireRay?.Icon, AbilityRange.Weapon, isAoE: false, shapeId: "EnergyStrike", requiredFeature: EnergyStrikeTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergyStrike.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastEnergyStrike.CanTargetEnemies = true;
            BlastEnergyStrike.CanTargetFriends = true;
            BlastEnergyStrike.CanTargetSelf = false;
            BlastEnergyStrike.CanTargetPoint = false;
        }

        internal static void RegisterBatchCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentPenetrating", SphereIds.Destruction, "贯穿轰击",
                "需破坏魔域与 CL 5。自动忽略 CL 点能量抗力；可 +1 SP 提升至 2×CL 并将能量免疫视为 40 点能量抗力。",
                () => PenetratingBlastTalent,
                u => hasBase(u) && SpheresRules.GetSphereCasterLevel(u, SphereIds.Destruction) >= 5));
            addEntry(new SphereTalentEntry("DestructionTalentEnergyStrike", SphereIds.Destruction, "聚能打击（轰击形状）",
                "标准动作进行一次武器攻击并附带破坏轰击（无法低于标准动作，施法不引发借机攻击）。",
                () => EnergyStrikeTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentGuided", SphereIds.Destruction, "引导轰击（轰击形状）",
                "额外消耗 1 SP，为破坏轰击的攻击检定提供 +20 环境加值。",
                () => GuidedBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentAttracting", SphereIds.Destruction, "引电轰击（轰击类型，电）",
                "造成电击伤害，被伤害的目标 AC -2，持续 1 轮。",
                () => AttractingBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentAlkali", SphereIds.Destruction, "碱性轰击（轰击类型，酸）",
                "造成强酸伤害（使用 d4 替代 d6），并对命中/豁免失败的目标进行远程摔绊（CL + 施法属性调整值）。",
                () => AlkaliBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentAdhesive", SphereIds.Destruction, "黏液轰击（轰击类型，酸）",
                "造成强酸伤害，命中/豁免失败的目标须通过反射豁免否则陷入纠缠且无法移动 1 轮。",
                () => AdhesiveBlastTalent, hasBase));
        }

        internal static void TagPenetratingDamage(BaseDamage dmg, UnitEntityData caster, SphereAbilityRecipe recipe, int cl)
        {
            if (!(dmg is EnergyDamage) || caster?.Descriptor == null || recipe == null) return;
            if (PenetratingBlastTalent == null || !caster.Descriptor.HasFact(PenetratingBlastTalent)) return;
            bool empowered = recipe.HasFlag("PenetratingEmpower");
            PenetratingDamages.Remove(dmg);
            PenetratingDamages.Add(dmg, new PenetratingDamageInfo
            {
                IgnoreAmount = empowered ? Math.Max(0, cl * 2) : Math.Max(0, cl),
                TreatImmunityAs40 = empowered,
                Caster = caster
            });
        }

        internal static bool ExecuteEnergyStrike(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || target?.Descriptor == null || recipe == null) return false;
            var hand = caster.Body?.PrimaryHand;
            var weapon = hand?.MaybeWeapon;
            if (weapon == null && hand?.MaybeShield?.WeaponComponent != null)
                weapon = hand.MaybeShield.WeaponComponent;
            if (weapon == null)
                weapon = caster.Body?.EmptyHandWeapon;
            if (weapon == null) return false;

            var atk = new RuleAttackWithWeapon(caster, target, weapon, 0)
            {
                Reason = new RuleReason(context),
                ExtraAttack = true,
                IsFirstAttack = true,
                AttacksCount = 1,
                SkipAnimation = false,
                WeaponSlot = hand
            };
            context.TriggerRule(atk);
            if (atk.AttackRoll == null || !atk.AttackRoll.IsHit) return false;

            var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, target));
            return !sr.IsSpellResisted;
        }

        // ---------- Harmony Patches ----------

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.ProvokeAttackOfOpportunity), MethodType.Getter)]
        private static class EnergyStrikeNoCastAoOPatch
        {
            private static void Postfix(AbilityData __instance, ref bool __result)
            {
                if (!__result || __instance?.Blueprint == null) return;
                if (__instance.Blueprint == BlastEnergyStrike)
                {
                    __result = false;
                    return;
                }
                var comp = __instance.Blueprint.GetComponent<SphereAbilityComponent>();
                if (comp != null && comp.IsDestructiveBlast && comp.IsCustomRegisteredSlot && comp.SlotShapeId == "EnergyStrike")
                    __result = false;
            }
        }

        [HarmonyPatch(typeof(RuleCalculateAttackBonus), nameof(RuleCalculateAttackBonus.OnTrigger))]
        private static class GuidedBlastAttackBonusPatch
        {
            private static void Prefix(RuleCalculateAttackBonus __instance)
            {
                if (__instance?.Initiator?.Descriptor == null || GuidedBlastTalent == null) return;
                if (!__instance.Initiator.Descriptor.HasFact(GuidedBlastTalent)) return;
                var ctx = __instance.Reason?.Context;
                if (ctx?.SourceAbility == null) return;
                if (ctx.SourceAbility.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;

                var recipe = ResolveRecipe(__instance.Initiator.Descriptor, ctx.SourceAbility);
                if (recipe == null || !recipe.HasFlag("GuidedBlast")) return;
                var fact = __instance.Initiator.GetFact(GuidedBlastTalent);
                if (fact != null)
                    __instance.AddModifier(20, fact, ModifierDescriptor.Circumstance);
            }
        }

        [HarmonyPatch(typeof(RuleCalculateDamage), "CalculateDamageValue")]
        private static class PenetratingBlastDamagePatch
        {
            private static void Prefix(BaseDamage damage)
            {
                if (damage == null) return;
                if (!PenetratingDamages.TryGetValue(damage, out var info)) return;
                var fact = info.Caster?.GetFact(PenetratingBlastTalent);
                if (fact == null) return;

                if (info.TreatImmunityAs40 && damage.Immune)
                {
                    damage.ResetDecline();
                    damage.SetReductionBecauseResistance(40, fact);
                }

                if (info.IgnoreAmount > 0)
                {
                    damage.ReductionPenalty.Add(new Modifier(info.IgnoreAmount, fact));
                }
            }
        }
    }
}
