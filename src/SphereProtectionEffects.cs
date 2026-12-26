// Protection Sphere (守护魔域) — helpers, recipe logic, range/action patches, and FX helpers.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Enums.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using UnityEngine;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereProtection
    {
        internal static string TemplateLabel(string templateKey)
        {
            switch (templateKey)
            {
                case TemplateAblating: return "侵蚀";
                case TemplateArmoredArmor: return "装甲魔法（盔甲）";
                case TemplateArmoredShield: return "装甲魔法（盾牌）";
                case TemplateBreathless: return "屏息";
                case TemplateDeathless: return "防死";
                case TemplateResistEnergy: return "能量抗力";
                case TemplateDeflection:
                default: return "偏转";
            }
        }

        internal static string EnergyLabel(string energyId)
        {
            switch (energyId)
            {
                case EnergyAcid: return "酸蚀";
                case EnergyCold: return "寒冷";
                case EnergyElectricity: return "电击";
                case EnergySonic: return "音波";
                case EnergyFire:
                default: return "火焰";
            }
        }

        internal static DamageEnergyType ToDamageEnergyType(string energyId)
        {
            switch (energyId)
            {
                case EnergyAcid: return DamageEnergyType.Acid;
                case EnergyCold: return DamageEnergyType.Cold;
                case EnergyElectricity: return DamageEnergyType.Electricity;
                case EnergySonic: return DamageEnergyType.Sonic;
                case EnergyFire:
                default: return DamageEnergyType.Fire;
            }
        }

        internal static bool HasDistantProtection(UnitDescriptor unit)
            => unit != null && DistantProtectionTalent != null && unit.HasFact(DistantProtectionTalent);

        internal static bool HasInstantGuard(UnitDescriptor unit)
            => unit != null && InstantGuardTalent != null && unit.HasFact(InstantGuardTalent);

        internal static bool HasMassAegis(UnitDescriptor unit)
            => unit != null && MassAegisTalent != null && unit.HasFact(MassAegisTalent);

        internal static bool HasAblating(UnitDescriptor unit)
            => unit != null && AblatingTalent != null && unit.HasFact(AblatingTalent);

        internal static bool HasArmoredMagic(UnitDescriptor unit)
            => unit != null && ArmoredMagicTalent != null && unit.HasFact(ArmoredMagicTalent);

        internal static bool HasBreathless(UnitDescriptor unit)
            => unit != null && BreathlessTalent != null && unit.HasFact(BreathlessTalent);

        internal static bool HasDeathless(UnitDescriptor unit)
            => unit != null && DeathlessTalent != null && unit.HasFact(DeathlessTalent);

        internal static bool HasEnergyResistance(UnitDescriptor unit)
            => unit != null && EnergyResistanceTalent != null && unit.HasFact(EnergyResistanceTalent);

        internal static int GetDeflectionBonus(int cl) => 1 + Math.Max(0, cl) / 5;
        internal static int GetAblatingRate(int cl) => Math.Min(50, 20 + (Math.Max(0, cl) / 3) * 5);
        internal static int GetArmoredArmorBonus(int cl) => 3 + Math.Max(0, cl) / 5;
        internal static int GetArmoredShieldBonus(int cl) => 1 + Math.Max(0, cl) / 5;
        internal static int GetEnergyResistanceValue(int cl) => 10 + Math.Max(0, cl);

        internal static float GetAegisRangeFeet(UnitDescriptor unit)
        {
            if (unit == null || DistantProtectionTalent == null) return 5f;
            var fact = unit.GetFact(DistantProtectionTalent);
            if (fact == null) return 5f;
            int ranks = Math.Min(3, fact.GetRank());
            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Protection));
            if (ranks >= 3) return 400f + 40f * cl;     // Long
            if (ranks == 2) return 100f + 10f * cl;     // Medium
            return 25f + 5f * (cl / 2);                 // Close
        }

        internal static string GetAegisFxAssetId(string templateKey)
        {
            switch (templateKey)
            {
                case TemplateDeflection: return ShieldOfFaithFxId;
                case TemplateAblating: return BlurBuffFxId;
                case TemplateArmoredArmor: return MageArmorFxId;
                case TemplateArmoredShield: return MageShieldFxId;
                case TemplateDeathless: return DeathWardFxId;
                case TemplateResistEnergy: return ResistEnergyFxId;
                default: return null;
            }
        }

        internal static Sprite GetTemplateIcon(string templateKey)
        {
            switch (templateKey)
            {
                case TemplateAblating: return iconAblating ?? iconDeflection;
                case TemplateArmoredArmor: return iconArmoredArmor ?? iconDeflection;
                case TemplateArmoredShield: return iconArmoredShield ?? iconDeflection;
                case TemplateBreathless: return iconBreathless ?? iconDeflection;
                case TemplateDeathless: return iconDeathless ?? iconDeflection;
                case TemplateResistEnergy: return iconResistEnergy ?? iconDeflection;
                case TemplateDeflection:
                default: return iconDeflection;
            }
        }

        // ---------- Recipe helpers ----------

        internal static SphereAbilityRecipe CreateDefaultRecipe()
        {
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Protection,
                TemplateKey = TemplateDeflection
            };
            r.SetSelection("EnergyType", EnergyFire);
            return r;
        }

        internal static SphereAbilityRecipe ResolveRecipe(UnitDescriptor unit, BlueprintAbility bp, string fallbackTemplateKey)
        {
            var comp = bp?.GetComponent<SphereAbilityComponent>();
            var part = unit?.Unit?.Get<UnitPartSpheres>();
            if (comp != null && comp.IsCustomRegisteredSlot && part != null && bp != null)
            {
                var reg = part.FindRegisteredSpell(bp.AssetGuid);
                if (reg != null)
                {
                    var eff = reg.GetEffectiveRecipe();
                    NormalizeRecipe(unit, eff);
                    return eff;
                }
            }
            var r = CreateDefaultRecipe();
            r.TemplateKey = !string.IsNullOrEmpty(fallbackTemplateKey) ? fallbackTemplateKey : TemplateDeflection;
            NormalizeRecipe(unit, r);
            return r;
        }

        internal static void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return;
            recipe.SphereId = SphereIds.Protection;
            if (!AllTemplates.Contains(recipe.TemplateKey))
                recipe.TemplateKey = TemplateDeflection;

            if (recipe.TemplateKey == TemplateAblating && !HasAblating(unit))
                recipe.TemplateKey = TemplateDeflection;
            else if ((recipe.TemplateKey == TemplateArmoredArmor || recipe.TemplateKey == TemplateArmoredShield) && !HasArmoredMagic(unit))
                recipe.TemplateKey = TemplateDeflection;
            else if (recipe.TemplateKey == TemplateBreathless && !HasBreathless(unit))
                recipe.TemplateKey = TemplateDeflection;
            else if (recipe.TemplateKey == TemplateDeathless && !HasDeathless(unit))
                recipe.TemplateKey = TemplateDeflection;
            else if (recipe.TemplateKey == TemplateResistEnergy && !HasEnergyResistance(unit))
                recipe.TemplateKey = TemplateDeflection;

            if (recipe.TemplateKey == TemplateResistEnergy)
            {
                string et = recipe.GetSelection("EnergyType", EnergyFire);
                if (!AllEnergyTypes.Contains(et))
                    recipe.SetSelection("EnergyType", EnergyFire);
            }

            if (recipe.HasFlag("InstantGuard") && !HasInstantGuard(unit))
                recipe.SetFlag("InstantGuard", false);
            if (recipe.HasFlag("MassAegis") && !HasMassAegis(unit))
                recipe.SetFlag("MassAegis", false);
        }

        internal static int CalculateRecipeCost(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return 1;
            int cost = 1; // Base Aegis cost
            if (recipe.HasFlag("MassAegis")) cost += 1;
            return cost;
        }

        internal static string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return "";
            int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Protection)) : 1;
            string tk = recipe.TemplateKey;
            var parts = new List<string> { $"护符：{TemplateLabel(tk)}" };

            switch (tk)
            {
                case TemplateDeflection:
                    parts.Add($"+{GetDeflectionBonus(cl)} 偏斜 AC");
                    break;
                case TemplateAblating:
                    parts.Add($"{GetAblatingRate(cl)}% 失手率（每次失手 -5%）");
                    break;
                case TemplateArmoredArmor:
                    parts.Add($"+{GetArmoredArmorBonus(cl)} 盔甲 AC（对虚体有效）");
                    break;
                case TemplateArmoredShield:
                    parts.Add($"+{GetArmoredShieldBonus(cl)} 盾牌 AC（对虚体有效）");
                    break;
                case TemplateBreathless:
                    parts.Add("毒病豁免 +4 士气 / 维生气泡免疫");
                    break;
                case TemplateDeathless:
                    parts.Add("死灵/死亡/负能量/有害治疗豁免 +4 士气 / 无豁免赋予意志豁免");
                    break;
                case TemplateResistEnergy:
                    string et = recipe.GetSelection("EnergyType", EnergyFire);
                    parts.Add($"{EnergyLabel(et)}抗力 {GetEnergyResistanceValue(cl)}");
                    break;
            }

            if (recipe.HasFlag("MassAegis"))
                parts.Add($"群体（周围 {GetAegisRangeFeet(unit):0} 尺内所有盟友）");

            if (recipe.HasFlag("InstantGuard"))
                parts.Add("迅捷动作 / 持续：1 轮");
            else if (recipe.HasFlag("MassAegis"))
                parts.Add("持续：10 分钟/CL");
            else
                parts.Add("持续：1 小时/CL");

            return string.Join(" ｜ ", parts);
        }

        // ---------- Harmony Patch: Distant Protection range extension ----------

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.GetApproachDistance))]
        private static class ProtectionRangePatch
        {
            private static void Postfix(AbilityData __instance, ref float __result)
            {
                if (__instance?.Blueprint == null || __instance.Caster == null) return;
                var comp = __instance.Blueprint.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Protection) return;
                if (DistantProtectionTalent == null) return;
                if (!__instance.Caster.HasFact(DistantProtectionTalent)) return;

                float feet = GetAegisRangeFeet(__instance.Caster);
                __result = Math.Max(__result, feet.Feet().Meters);
            }
        }

        // ---------- Harmony Patch: Instant Guard swift action ----------

        [HarmonyPatch(typeof(AbilityData), "GetDefaultActionType")]
        private static class ProtectionActionTypePatch
        {
            private static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result)
            {
                if (__instance?.Blueprint == null || __instance.Caster == null) return;
                var comp = __instance.Blueprint.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Protection) return;
                if (!HasInstantGuard(__instance.Caster)) return;

                var recipe = ResolveRecipe(__instance.Caster, __instance.Blueprint, comp.SlotShapeId);
                if (recipe.HasFlag("InstantGuard"))
                    __result = UnitCommand.CommandType.Swift;
            }
        }
    }
}
