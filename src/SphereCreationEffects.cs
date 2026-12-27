// Creation Sphere (创造魔域) — rules, volume math, material checks,
// weapon/armor SoundType classification, recipe helpers, and range patch.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Shields;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.Utility;
using Kingmaker.Visual.Sound;
using UnityEngine;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereCreation
    {
        // Volume is tracked in quarters of a Small object to avoid floating-point errors:
        // Medium = 8, Small = 4, Tiny = 2, Diminutive = 1
        internal const int VolMedium = 8;
        internal const int VolSmall = 4;
        internal const int VolTiny = 2;
        internal const int VolDiminutive = 1;

        internal static string TemplateLabel(string templateKey)
        {
            switch (templateKey)
            {
                case TemplateEquip: return "临时装备";
                case TemplateAmmo: return "临时弹药";
                case TemplateDropObject: return "坠落造物";
                case TemplateDropWeapon: return "坠落武器";
                case TemplateGas: return "气体";
                case TemplateAcidSplash: return "泼酸";
                case TemplatePlasmaCurrent: return "电流";
                case TemplateAlterDestroy: return "摧毁";
                case TemplateAlterRepair: return "修复";
                case TemplateAlterMaterial: return "变更材质";
                case TemplateAlterForge: return "塑形";
                case TemplateAlterBurst: return "改变爆发";
                case TemplateAlterSize: return "放大/缩小";
                case TemplateAlterMaterialBody: return "物质躯体";
                default: return "创造";
            }
        }

        // ---------- Alter helpers ----------

        internal static bool HasPotentAlteration(UnitDescriptor unit)
            => unit != null && PotentAlterationTalent != null && unit.HasFact(PotentAlterationTalent);

        internal static bool HasChangeMaterial(UnitDescriptor unit)
            => unit != null && ChangeMaterialTalent != null && unit.HasFact(ChangeMaterialTalent);

        internal static bool HasForge(UnitDescriptor unit)
            => unit != null && ForgeTalent != null && unit.HasFact(ForgeTalent);

        internal static bool HasAlteringBurst(UnitDescriptor unit)
            => unit != null && AlteringBurstTalent != null && unit.HasFact(AlteringBurstTalent);

        internal static bool HasMagnifyMinimize(UnitDescriptor unit)
            => unit != null && MagnifyMinimizeTalent != null && unit.HasFact(MagnifyMinimizeTalent);

        internal static bool HasFleshcraft(UnitDescriptor unit)
            => unit != null && FleshcraftTalent != null && unit.HasFact(FleshcraftTalent);

        internal static bool HasMaterialBody(UnitDescriptor unit)
            => unit != null && MaterialBodyTalent != null && unit.HasFact(MaterialBodyTalent);

        internal static bool IsConstruct(UnitEntityData unit)
            => unit?.Descriptor != null && ConstructTypeFeature != null && unit.Descriptor.HasFact(ConstructTypeFeature);

        internal static bool IsUndead(UnitEntityData unit)
            => unit?.Descriptor != null && (unit.Descriptor.IsUndead || (UndeadTypeFeature != null && unit.Descriptor.HasFact(UndeadTypeFeature)));

        internal static bool IsElemental(UnitEntityData unit)
            => unit?.Descriptor != null && ElementalSubtypeFeature != null && unit.Descriptor.HasFact(ElementalSubtypeFeature);

        internal static bool IsLivingCreature(UnitEntityData unit)
            => unit?.Descriptor != null && !IsConstruct(unit) && !IsUndead(unit) && !IsElemental(unit);

        internal static bool IsMythicalMaterial(string matId)
            => matId == MatAdamantine || matId == MatAbysium || matId == MatDjezet
            || matId == MatInubrix || matId == MatNoqual || matId == MatOrichalcum
            || matId == MatSiccatiteHot || matId == MatSiccatiteCold;

        internal static (int Hardness, int HpPerInch) GetMaterialHardnessAndHpPerInch(string matId)
        {
            switch (matId)
            {
                case MatStone: return (8, 15);
                case MatMetal: return (10, 30);
                case MatSilver: return (8, 10);
                case MatColdIron: return (10, 30);
                case MatMithral: return (15, 30);
                case MatAdamantine: return (20, 40);
                case MatAbysium: return (5, 10);
                case MatDjezet: return (0, 0);
                case MatInubrix: return (5, 10);
                case MatNoqual: return (5, 10);
                case MatOrichalcum: return (15, 30);
                case MatSiccatiteHot:
                case MatSiccatiteCold: return (10, 30);
                case MatWood:
                default: return (5, 10);
            }
        }

        internal static int GetAlterSizeMaxSteps(UnitDescriptor unit, bool boosted)
        {
            if (!boosted) return 1;
            int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
            return 1 + (1 + cl / 5);
        }

        // Exact user-approved cumulative size stat tables (per step traversed):
        // Size enum: Fine=0, Diminutive=1(微型), Tiny=2(超小型), Small=3(小型), Medium=4(中型), Large=5(大型), Huge=6(超大型), Gargantuan=7(巨型), Colossal=8(超巨型)
        internal static (int Str, int Dex, int Con) GetEnlargeStepDelta(Size enteredSize)
        {
            switch (enteredSize)
            {
                case Size.Diminutive: return (0, -2, 0);
                case Size.Tiny: return (2, -2, 0);
                case Size.Small: return (4, -2, 0);
                case Size.Medium: return (2, -2, 0);
                case Size.Large: return (4, -2, 2);
                case Size.Huge: return (4, -2, 2);
                default: return (0, 0, 0);
            }
        }

        internal static (int Str, int Dex, int Con) GetReduceStepDelta(Size enteredSize)
        {
            switch (enteredSize)
            {
                case Size.Diminutive: return (-2, 2, 0);
                case Size.Tiny: return (-4, 2, 0);
                case Size.Small: return (-2, 2, 0);
                case Size.Medium: return (-4, 2, -2);
                case Size.Large: return (-4, 2, -2);
                case Size.Huge: return (-4, 0, -2);
                default: return (0, 0, 0);
            }
        }

        internal static (int Str, int Dex, int Con) CalculateSizeStatDelta(Size startSize, Size targetSize)
        {
            int str = 0, dex = 0, con = 0;
            if (targetSize > startSize)
            {
                for (int s = (int)startSize + 1; s <= (int)targetSize; s++)
                {
                    var d = GetEnlargeStepDelta((Size)s);
                    str += d.Str; dex += d.Dex; con += d.Con;
                }
            }
            else if (targetSize < startSize)
            {
                for (int s = (int)startSize - 1; s >= (int)targetSize; s--)
                {
                    var d = GetReduceStepDelta((Size)s);
                    str += d.Str; dex += d.Dex; con += d.Con;
                }
            }
            return (str, dex, con);
        }

        internal static bool IsItemMagical(Kingmaker.Items.ItemEntity item)
            => item?.Enchantments != null && item.Enchantments.Count > 0;

        internal static bool IsMaterialEnchantment(BlueprintItemEnchantment ench)
        {
            if (ench == null) return false;
            var g = ench.AssetGuid;
            return (ColdIronEnchant != null && g == ColdIronEnchant.AssetGuid)
                || (SilverEnchant != null && g == SilverEnchant.AssetGuid)
                || (AdamantineEnchant != null && g == AdamantineEnchant.AssetGuid)
                || (GhostTouchWeaponEnchant != null && g == GhostTouchWeaponEnchant.AssetGuid)
                || (MithralArmorEnchant != null && g == MithralArmorEnchant.AssetGuid)
                || (AdamantineArmorLightEnchant != null && g == AdamantineArmorLightEnchant.AssetGuid)
                || (AdamantineArmorMediumEnchant != null && g == AdamantineArmorMediumEnchant.AssetGuid)
                || (AdamantineArmorHeavyEnchant != null && g == AdamantineArmorHeavyEnchant.AssetGuid)
                || (AbysiumWeaponEnchant != null && g == AbysiumWeaponEnchant.AssetGuid)
                || (AbysiumArmorEnchant != null && g == AbysiumArmorEnchant.AssetGuid)
                || (InubrixWeaponEnchant != null && g == InubrixWeaponEnchant.AssetGuid)
                || (NoqualWeaponEnchant != null && g == NoqualWeaponEnchant.AssetGuid)
                || (NoqualArmorEnchant != null && g == NoqualArmorEnchant.AssetGuid)
                || (OrichalcumWeaponEnchant != null && g == OrichalcumWeaponEnchant.AssetGuid)
                || (OrichalcumArmorEnchant != null && g == OrichalcumArmorEnchant.AssetGuid)
                || (SiccatiteHotWeaponEnchant != null && g == SiccatiteHotWeaponEnchant.AssetGuid)
                || (SiccatiteHotArmorEnchant != null && g == SiccatiteHotArmorEnchant.AssetGuid)
                || (SiccatiteColdWeaponEnchant != null && g == SiccatiteColdWeaponEnchant.AssetGuid)
                || (SiccatiteColdArmorEnchant != null && g == SiccatiteColdArmorEnchant.AssetGuid);
        }

        // Standard PF1e hardness values for worn armor/clothing when computing non-magical shrink Strength check DC (12 + hardness).
        internal static int GetItemHardness(Kingmaker.Items.ItemEntity item)
        {
            if (item == null) return 0;
            if (item.Enchantments != null)
            {
                foreach (var e in item.Enchantments)
                {
                    var bp = e?.Blueprint;
                    if (bp == null) continue;
                    var g = bp.AssetGuid;
                    if ((AdamantineEnchant != null && g == AdamantineEnchant.AssetGuid)
                        || (AdamantineArmorLightEnchant != null && g == AdamantineArmorLightEnchant.AssetGuid)
                        || (AdamantineArmorMediumEnchant != null && g == AdamantineArmorMediumEnchant.AssetGuid)
                        || (AdamantineArmorHeavyEnchant != null && g == AdamantineArmorHeavyEnchant.AssetGuid))
                        return 20;
                    if ((MithralArmorEnchant != null && g == MithralArmorEnchant.AssetGuid)
                        || (OrichalcumWeaponEnchant != null && g == OrichalcumWeaponEnchant.AssetGuid)
                        || (OrichalcumArmorEnchant != null && g == OrichalcumArmorEnchant.AssetGuid))
                        return 15;
                    if ((ColdIronEnchant != null && g == ColdIronEnchant.AssetGuid)
                        || (SiccatiteHotWeaponEnchant != null && g == SiccatiteHotWeaponEnchant.AssetGuid)
                        || (SiccatiteHotArmorEnchant != null && g == SiccatiteHotArmorEnchant.AssetGuid)
                        || (SiccatiteColdWeaponEnchant != null && g == SiccatiteColdWeaponEnchant.AssetGuid)
                        || (SiccatiteColdArmorEnchant != null && g == SiccatiteColdArmorEnchant.AssetGuid))
                        return 10;
                    if (SilverEnchant != null && g == SilverEnchant.AssetGuid)
                        return 8;
                    if ((AbysiumWeaponEnchant != null && g == AbysiumWeaponEnchant.AssetGuid)
                        || (AbysiumArmorEnchant != null && g == AbysiumArmorEnchant.AssetGuid)
                        || (InubrixWeaponEnchant != null && g == InubrixWeaponEnchant.AssetGuid)
                        || (NoqualWeaponEnchant != null && g == NoqualWeaponEnchant.AssetGuid)
                        || (NoqualArmorEnchant != null && g == NoqualArmorEnchant.AssetGuid))
                        return 5;
                }
            }

            if (item is Kingmaker.Items.ItemEntityArmor armorEntity && armorEntity.Blueprint != null)
            {
                string guidStr = armorEntity.Blueprint.AssetGuid.ToString();
                foreach (var a in ArmorCatalog)
                {
                    if (string.Equals(a.Guid, guidStr, StringComparison.OrdinalIgnoreCase))
                        return a.IsMetal ? 10 : 2;
                }
                var group = armorEntity.Blueprint.ProficiencyGroup;
                return group == ArmorProficiencyGroup.Light ? 2 : 10;
            }

            // Clothing / shirt slot defaults to cloth hardness (1)
            return 1;
        }

        // Volume in quarters of a Small object for a given Size category:
        // Fine/Diminutive=1, Tiny=2, Small=4, Medium=8, Large=16, Huge=32, Gargantuan=64, Colossal=128
        internal static int GetObjectVolumeQuarters(Size size)
        {
            if (size <= Size.Diminutive) return 1;
            int shift = Math.Min(7, (int)size - (int)Size.Diminutive);
            return 1 << shift;
        }

        internal static Size ShiftItemSize(Size creatureSize, int delta)
        {
            int target = Math.Max((int)Size.Fine, Math.Min((int)Size.Colossal, (int)creatureSize + delta));
            return (Size)target;
        }

        // User-approved relative size rules for worn/carried items:
        // Armor, clothing/shirt, tower shield, two-handed weapon => same as wearer (0)
        // One-handed weapon, heavy shield => -1
        // Light weapon, light shield => -2
        // Dagger (incl. PunchingDagger), buckler => -3
        internal static Size GetEquippedWeaponSize(Size wearerSize, BlueprintItemWeapon bp)
        {
            var wt = bp?.Type;
            if (wt == null) return ShiftItemSize(wearerSize, -1);
            if (wt.Category == WeaponCategory.Dagger || wt.Category == WeaponCategory.PunchingDagger)
                return ShiftItemSize(wearerSize, -3);
            if (wt.IsTwoHanded)
                return wearerSize;
            if (wt.IsLight)
                return ShiftItemSize(wearerSize, -2);
            return ShiftItemSize(wearerSize, -1);
        }

        internal static Size GetEquippedShieldSize(Size wearerSize, Kingmaker.Items.ItemEntityShield shield)
        {
            var group = shield?.ArmorComponent?.Blueprint?.ProficiencyGroup ?? ArmorProficiencyGroup.Buckler;
            switch (group)
            {
                case ArmorProficiencyGroup.TowerShield: return wearerSize;
                case ArmorProficiencyGroup.HeavyShield: return ShiftItemSize(wearerSize, -1);
                case ArmorProficiencyGroup.LightShield: return ShiftItemSize(wearerSize, -2);
                case ArmorProficiencyGroup.Buckler:
                default: return ShiftItemSize(wearerSize, -3);
            }
        }

        internal static bool HasDistantCreation(UnitDescriptor unit)
            => unit != null && DistantCreationTalent != null && unit.HasFact(DistantCreationTalent);

        internal static bool HasPrecisionBombardment(UnitDescriptor unit)
            => unit != null && PrecisionBombardmentFeat != null && unit.HasFact(PrecisionBombardmentFeat);

        internal static bool CanAlterObjectSize(UnitDescriptor caster, string matId, Size objectSize, bool halfVolume = false)
        {
            if (caster == null) return false;
            int maxVol = GetMaxVolumeQuarters(caster, matId, larger: false);
            if (halfVolume) maxVol = Math.Max(1, maxVol / 2);
            return GetObjectVolumeQuarters(objectSize) <= maxVol;
        }

        internal static bool IsAlterTemplate(string templateKey)
            => templateKey == TemplateAlterDestroy || templateKey == TemplateAlterRepair
            || templateKey == TemplateAlterMaterial || templateKey == TemplateAlterForge
            || templateKey == TemplateAlterBurst || templateKey == TemplateAlterSize
            || templateKey == TemplateAlterMaterialBody;

        internal static bool SupportsAlterBurstMode(string templateKey)
            => templateKey == TemplateAlterDestroy || templateKey == TemplateAlterRepair
            || templateKey == TemplateAlterMaterial || templateKey == TemplateAlterForge
            || templateKey == TemplateAlterSize;

        // ---------- Plasma Production helpers ----------

        internal static bool HasPlasmaProduction(UnitDescriptor unit)
            => unit != null && PlasmaProductionTalent != null && unit.HasFact(PlasmaProductionTalent);

        internal static int GetPlasmaCurrentDiceCount(int cl, bool larger)
        {
            cl = Math.Max(1, cl);
            return larger ? cl : Math.Max(1, cl / 2);
        }

        // ---------- Acidic Creation helpers ----------

        internal static bool HasAcidicCreation(UnitDescriptor unit)
            => unit != null && AcidicCreationTalent != null && unit.HasFact(AcidicCreationTalent);

        internal static int GetAcidSplashDiceCount(int cl)
            => 1 + Math.Max(0, cl) / 2;

        // ---------- Gaseous Generation helpers ----------

        internal static bool HasGaseousGeneration(UnitDescriptor unit)
            => unit != null && GaseousGenerationTalent != null && unit.HasFact(GaseousGenerationTalent);

        internal static string GasTypeLabel(string gasType)
        {
            switch (gasType)
            {
                case GasPoison: return "吸入式毒气";
                case GasFlammable: return "高度易燃气体";
                case GasAcid: return "强酸气体";
                default: return "烟雾 / 蒸汽";
            }
        }

        internal static string GasTypeDescription(string gasType)
        {
            switch (gasType)
            {
                case GasPoison: return "CL 10 解锁。每轮强韧豁免（魔域 DC），失败反胃 1 轮（浓缩 DC+2 且反胃 2 轮）。";
                case GasFlammable: return "CL 15 解锁。区域内生物受火焰伤害时在「气体半径 + 10 尺」内引爆，造成 (半径/5)×3d6 火焰伤害（浓缩 ×2，反射减半），随后气体消散。";
                case GasAcid: return "需「强酸创造」。每轮造成 1d6 + (CL-1)/4 d6 酸蚀伤害（浓缩翻倍）。";
                default: return "CL 1 解锁。提供雾系隐蔽（5 尺内 20%，5 尺外 50%）；浓缩叠加减速、近战 -2 与阻断普通远程。";
            }
        }

        internal static bool IsGasTypeUnlocked(UnitDescriptor unit, string gasType)
        {
            if (string.IsNullOrEmpty(gasType) || gasType == GasSmoke) return true;
            if (unit == null) return false;
            int cl = SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation);
            switch (gasType)
            {
                case GasAcid: return AcidicCreationTalent != null && unit.HasFact(AcidicCreationTalent);
                case GasPoison: return cl >= 10;
                case GasFlammable: return cl >= 15;
                default: return false;
            }
        }

        internal static int GetMaxGasRadiusFeet(UnitDescriptor unit, bool larger)
        {
            int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
            int maxR = cl >= 13 ? 20 : cl >= 9 ? 15 : cl >= 5 ? 10 : 5;
            if (larger && unit != null && LargerCreationTalent != null && unit.HasFact(LargerCreationTalent))
                maxR += 5;
            return Math.Min(25, maxR);
        }

        internal static int GetGasAcidDiceCount(int cl, bool condensed)
        {
            int dice = 1 + Math.Max(0, cl - 1) / 4;
            return condensed ? dice * 2 : dice;
        }

        internal static int GetGasFlammableDiceCount(int radiusFeet, bool condensed)
        {
            int steps = Math.Max(1, radiusFeet / 5);
            int dice = steps * 3;
            return condensed ? dice * 2 : dice;
        }

        internal static string MaterialLabel(string matId)
        {
            switch (matId)
            {
                case MatStone: return "石头";
                case MatMetal: return "铁/钢";
                case MatSilver: return "银";
                case MatColdIron: return "寒铁";
                case MatMithral: return "秘银";
                case MatForce: return "力场";
                case MatAdamantine: return "精金";
                case MatAbysium: return "渊铀";
                case MatDjezet: return "血汞";
                case MatInubrix: return "虚铅";
                case MatNoqual: return "零晶";
                case MatOrichalcum: return "山铜";
                case MatSiccatiteHot: return "热漠石";
                case MatSiccatiteCold: return "冷漠石";
                default: return "木材/基础";
            }
        }

        internal static string MaterialDescription(string matId)
        {
            switch (matId)
            {
                case MatStone: return "需「扩展材质」（CL 1）。坠落造物材质倍率 ×2。硬度 8 / 15 HP/in。";
                case MatMetal: return "需「扩展材质」（CL 5）。开放全部金属武器与金属盔甲/盾牌；坠落造物材质倍率 ×2。硬度 10 / 30 HP/in。";
                case MatSilver: return "需「扩展材质」（CL 10）。武器/弹药穿透银 DR；坠落造物材质倍率 ×2。硬度 8 / 10 HP/in。";
                case MatColdIron: return "需「扩展材质」（CL 15）。武器/弹药穿透寒铁 DR；坠落造物材质倍率 ×2。硬度 10 / 30 HP/in。";
                case MatMithral: return "需「扩展材质」（CL 15）。武器/弹药视作银材质；坠落造物材质倍率 ×2。硬度 15 / 30 HP/in。";
                case MatForce: return "需「力场造物」。无重量，可伤害虚体生物（幽冥）；坠落造物材质倍率 ×1（不可用于物质躯体）。";
                case MatAdamantine: return "需「神话材质造师」（CL 15）。武器/弹药穿透精金 DR；体积/持续 CL 减半；坠落造物材质倍率 ×2。硬度 20 / 40 HP/in。";
                case MatAbysium: return "需「神话材质造师」（CL 15）。持有/穿戴者持续恶心（毒素效果，移除后持续 1d4 小时）；体积/持续 CL 减半。硬度 5 / 10 HP/in。";
                case MatDjezet: return "需「神话材质造师」（CL 15）。液态天金，仅可用于「物质躯体」（不提供 DR，改为施放法术的法术等级 +1）；体积/持续 CL 减半。";
                case MatInubrix: return "需「神话材质造师」（CL 15）。武器伤害降 1 级，无视铁钢护甲/盾牌 AC 加值，无法伤害构装体；体积/持续 CL 减半。硬度 5 / 10 HP/in。";
                case MatNoqual: return "需「神话材质造师」（CL 15）。武器对构装体/不死 +1 伤；防具对抗法术豁免 +2 但有 20% 施法失败；体积/持续 CL 减半。硬度 5 / 10 HP/in。";
                case MatOrichalcum: return "需「神话材质造师」（CL 15）。武器命中 +1；防具轻/中/重甲先攻 +1/+2/+3；体积/持续 CL 减半。硬度 15 / 30 HP/in。";
                case MatSiccatiteHot: return "需「神话材质造师」（CL 15）。武器命中 +1 火伤；持有/穿戴者每轮受 1 火伤，防具提供 5 点寒冷抗性；体积/持续 CL 减半。硬度 10 / 30 HP/in。";
                case MatSiccatiteCold: return "需「神话材质造师」（CL 15）。武器命中 +1 冰伤；持有/穿戴者每轮受 1 冰伤，防具提供 5 点火焰抗性；体积/持续 CL 减半。硬度 10 / 30 HP/in。";
                default: return "默认植物性/基础非金属材质。坠落造物材质倍率 ×1。硬度 5 / 10 HP/in。";
            }
        }

        internal static bool IsMaterialUnlocked(UnitDescriptor unit, string matId)
        {
            if (string.IsNullOrEmpty(matId) || matId == MatWood) return true;
            if (unit == null) return false;
            int cl = SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation);
            bool hasExpanded = ExpandedMaterialsTalent != null && unit.HasFact(ExpandedMaterialsTalent);
            switch (matId)
            {
                case MatStone: return hasExpanded && cl >= 1;
                case MatMetal: return hasExpanded && cl >= 5;
                case MatSilver: return hasExpanded && cl >= 10;
                case MatColdIron:
                case MatMithral: return hasExpanded && cl >= 15;
                case MatForce: return ForceObjectTalent != null && unit.HasFact(ForceObjectTalent);
                case MatAdamantine:
                case MatAbysium:
                case MatDjezet:
                case MatInubrix:
                case MatNoqual:
                case MatOrichalcum:
                case MatSiccatiteHot:
                case MatSiccatiteCold:
                    return MythicalMaterialTalent != null && unit.HasFact(MythicalMaterialTalent) && cl >= 15;
                default: return false;
            }
        }

        internal static bool IsMetalUnlocked(UnitDescriptor unit, string matId)
            => matId == MatMetal || matId == MatSilver || matId == MatColdIron || matId == MatMithral
            || matId == MatForce || IsMythicalMaterial(matId);

        internal static int GetEffectiveCL(UnitDescriptor unit, string matId)
        {
            int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
            if (IsMythicalMaterial(matId)) cl = Math.Max(1, cl / 2);
            return cl;
        }

        internal static int GetMaxVolumeQuarters(UnitDescriptor unit, string matId, bool larger)
        {
            int cl = GetEffectiveCL(unit, matId);
            int vol = cl * VolSmall; // 1 Small per CL
            if (larger && unit != null && LargerCreationTalent != null && unit.HasFact(LargerCreationTalent))
                vol *= 2;
            return vol;
        }

        internal static bool HasDividedCreation(UnitDescriptor unit)
            => unit != null && DividedCreationTalent != null && unit.HasFact(DividedCreationTalent);

        internal static int GetAmmoChargeCount(UnitDescriptor unit, string matId, bool larger)
        {
            if (!HasDividedCreation(unit))
                return 1;
            return GetMaxVolumeQuarters(unit, matId, larger); // Equal to max Diminutive objects creatable
        }

        internal static int GetSizeInSmallObjects(Size size)
        {
            switch (size)
            {
                case Size.Small: return 1;
                case Size.Medium: return 2;
                case Size.Large: return 4;
                case Size.Huge: return 8;
                case Size.Gargantuan: return 16;
                case Size.Colossal: return 32;
                default: return 1;
            }
        }

        internal static readonly Size[] DropObjectSizes =
        {
            Size.Small, Size.Medium, Size.Large, Size.Huge, Size.Gargantuan, Size.Colossal
        };

        internal static string SizeLabel(Size size)
        {
            switch (size)
            {
                case Size.Small: return "小型";
                case Size.Medium: return "中型";
                case Size.Large: return "大型";
                case Size.Huge: return "超大型";
                case Size.Gargantuan: return "巨型";
                case Size.Colossal: return "超巨型";
                default: return size.ToString();
            }
        }

        internal static (Size ObjectSize, int Count) ResolveDropObjectSizeAndCount(
            UnitDescriptor unit, SphereAbilityRecipe recipe, string matId, int effectiveCl, bool larger)
        {
            int maxSmall = Math.Max(1, effectiveCl) * (larger ? 2 : 1);
            Size maxSize = GetDropObjectSize(effectiveCl, larger);
            bool hasDivided = unit != null && DividedCreationTalent != null && unit.HasFact(DividedCreationTalent);
            if (!hasDivided || recipe == null)
                return (maxSize, 1);

            string sizeStr = recipe.GetSelection("DropSize", "");
            if (string.IsNullOrEmpty(sizeStr) || sizeStr == "Max" || !Enum.TryParse(sizeStr, out Size chosen))
                return (maxSize, 1);

            int unitSmall = GetSizeInSmallObjects(chosen);
            if (unitSmall > maxSmall)
                return (maxSize, 1);

            // No cap on divided creation count per user design
            int count = recipe.HasFlag("SingleDrop") ? 1 : Math.Max(1, maxSmall / unitSmall);
            return (chosen, count);
        }

        internal static Size GetDropObjectSize(int effectiveCl, bool larger)
        {
            int smallCount = Math.Max(1, effectiveCl) * (larger ? 2 : 1);
            if (smallCount >= 64) return Size.Colossal;
            if (smallCount >= 32) return Size.Colossal;
            if (smallCount >= 16) return Size.Gargantuan;
            if (smallCount >= 8) return Size.Huge;
            if (smallCount >= 4) return Size.Large;
            if (smallCount >= 2) return Size.Medium;
            return Size.Small;
        }

        internal static (int Rolls, Kingmaker.RuleSystem.DiceType Dice) GetDropObjectBaseDice(Size size)
        {
            switch (size)
            {
                case Size.Small: return (1, Kingmaker.RuleSystem.DiceType.D6);
                case Size.Medium: return (1, Kingmaker.RuleSystem.DiceType.D8);
                case Size.Large: return (2, Kingmaker.RuleSystem.DiceType.D6);
                case Size.Huge: return (3, Kingmaker.RuleSystem.DiceType.D6);
                case Size.Gargantuan: return (4, Kingmaker.RuleSystem.DiceType.D6);
                case Size.Colossal: return (5, Kingmaker.RuleSystem.DiceType.D6);
                default: return (1, Kingmaker.RuleSystem.DiceType.D6);
            }
        }

        internal static int GetDropMaterialMultiplier(string matId)
        {
            switch (matId)
            {
                case MatStone:
                case MatMetal:
                case MatSilver:
                case MatColdIron:
                case MatMithral:
                case MatAdamantine:
                case MatAbysium:
                case MatInubrix:
                case MatNoqual:
                case MatOrichalcum:
                case MatSiccatiteHot:
                case MatSiccatiteCold:
                    return 2;
                default:
                    return 1;
            }
        }

        internal static int GetDropHeightMultiplier(UnitDescriptor unit)
            => unit != null && CreatedMomentumTalent != null && unit.HasFact(CreatedMomentumTalent) ? 2 : 1;

        internal static float GetSplashRadiusFeet(Size objectSize)
        {
            if (objectSize < Size.Large) return 0f;
            return 5f + ((int)objectSize - (int)Size.Large) * 5f;
        }

        // Verified native armor catalog (Medium = 8 quarters)
        internal static readonly (string Id, string Label, string Guid, bool IsMetal)[] ArmorCatalog =
        {
            ("Padded", "棉甲", NativePaddedArmorId, false),
            ("Leather", "皮甲", NativeLeatherArmorId, false),
            ("Studded", "镶嵌皮甲", NativeStuddedArmorId, false),
            ("Hide", "兽皮甲", NativeHideArmorId, false),
            ("Haramaki", "腹卷", NativeHaramakiArmorId, false),
            ("Chainshirt", "链甲衫", NativeChainshirtId, true),
            ("Chainmail", "链甲", NativeChainmailId, true),
            ("Scalemail", "鳞甲", NativeScalemailId, true),
            ("Breastplate", "胸甲", NativeBreastplateId, true),
            ("Banded", "板条甲", NativeBandedArmorId, true),
            ("Halfplate", "半身板甲", NativeHalfplateId, true),
            ("Fullplate", "全身板甲", NativeFullplateId, true),
        };

        // Verified native shield catalog (with Medium-baseline volume in quarters)
        internal static readonly (string Id, string Label, string Guid, int VolumeQuarters)[] ShieldCatalog =
        {
            ("Buckler", "小圆盾", NativeBucklerId, VolDiminutive),
            ("LightShield", "轻型盾牌", NativeLightShieldId, VolTiny),
            ("HeavyShield", "重型盾牌", NativeHeavyShieldId, VolSmall),
            ("TowerShield", "塔盾", NativeTowerShieldId, VolMedium),
        };

        internal static bool TryGetArmorEntry(string armorId, out (string Id, string Label, string Guid, bool IsMetal) entry)
        {
            foreach (var a in ArmorCatalog)
            {
                if (a.Id == armorId) { entry = a; return true; }
            }
            entry = default;
            return false;
        }

        internal static bool TryGetShieldEntry(string shieldId, out (string Id, string Label, string Guid, int VolumeQuarters) entry)
        {
            foreach (var s in ShieldCatalog)
            {
                if (s.Id == shieldId) { entry = s; return true; }
            }
            entry = default;
            return false;
        }

        internal static BlueprintArmorEnchantment GetArmorMaterialEnchantment(string matId, BlueprintItemArmor armorBp)
        {
            if (matId == MatMithral) return MithralArmorEnchant;
            if (matId == MatAdamantine)
            {
                var group = armorBp?.ProficiencyGroup ?? ArmorProficiencyGroup.Light;
                if (group == ArmorProficiencyGroup.Heavy) return AdamantineArmorHeavyEnchant;
                if (group == ArmorProficiencyGroup.Medium) return AdamantineArmorMediumEnchant;
                return AdamantineArmorLightEnchant;
            }
            if (matId == MatAbysium) return AbysiumArmorEnchant;
            if (matId == MatNoqual) return NoqualArmorEnchant;
            if (matId == MatOrichalcum) return OrichalcumArmorEnchant;
            if (matId == MatSiccatiteHot) return SiccatiteHotArmorEnchant;
            if (matId == MatSiccatiteCold) return SiccatiteColdArmorEnchant;
            return null;
        }

        internal static int GetWeaponVolumeQuarters(BlueprintWeaponType wt)
        {
            if (wt == null) return VolSmall;
            if (wt.Category == WeaponCategory.Dagger || wt.Category == WeaponCategory.PunchingDagger)
                return VolDiminutive;
            if (wt.IsTwoHanded) return VolMedium;
            if (wt.IsLight) return VolTiny;
            return VolSmall;
        }

        internal static int GetEquipTotalVolumeQuarters(SphereAbilityRecipe recipe)
        {
            if (recipe == null) return 0;
            int total = 0;

            string mainCat = recipe.GetSelection("WeaponCategory", "");
            if (!string.IsNullOrEmpty(mainCat) && mainCat != "None" && Enum.TryParse(mainCat, out WeaponCategory wc)
                && SpiritWeaponForms.NativeItems.TryGetValue(wc, out string mainGuid))
            {
                var bp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(mainGuid));
                total += GetWeaponVolumeQuarters(bp?.Type);
            }

            string offHand = recipe.GetSelection("OffHandItem", "");
            if (!string.IsNullOrEmpty(offHand) && offHand != "None")
            {
                if (offHand.StartsWith("S:", StringComparison.Ordinal) && TryGetShieldEntry(offHand.Substring(2), out var shield))
                    total += shield.VolumeQuarters;
                else if (offHand.StartsWith("W:", StringComparison.Ordinal)
                         && Enum.TryParse(offHand.Substring(2), out WeaponCategory owc)
                         && SpiritWeaponForms.NativeItems.TryGetValue(owc, out string offGuid))
                {
                    var bp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(offGuid));
                    total += GetWeaponVolumeQuarters(bp?.Type);
                }
            }

            string armorId = recipe.GetSelection("ArmorItem", "");
            if (!string.IsNullOrEmpty(armorId) && armorId != "None" && TryGetArmorEntry(armorId, out _))
                total += VolMedium;

            return total;
        }

        // Automatic wood/metal classification via m_VisualParameters.m_SoundType + 3 documented exceptions
        internal static bool IsWoodOrNonMetalWeapon(WeaponCategory cat, BlueprintWeaponType wt)
        {
            // Exception 1: Quarterstaff is BluntNatural in vanilla blueprints
            if (cat == WeaponCategory.Quarterstaff) return true;
            // Exception 2: Crossbows are mechanical/complex weapons -> require metal unlock
            if (cat == WeaponCategory.LightCrossbow || cat == WeaponCategory.HeavyCrossbow) return false;
            if (wt?.VisualParameters == null) return false;

            var soundType = wt.VisualParameters.SoundType;
            return soundType == WeaponSoundType.BluntWood
                || (soundType == WeaponSoundType.Arrow && cat != WeaponCategory.LightCrossbow && cat != WeaponCategory.HeavyCrossbow);
        }

        internal static BlueprintWeaponEnchantment GetMaterialEnchantment(string matId)
        {
            switch (matId)
            {
                case MatSilver:
                case MatMithral:
                    return SilverEnchant;
                case MatColdIron:
                    return ColdIronEnchant;
                case MatAdamantine:
                    return AdamantineEnchant;
                case MatForce:
                    return GhostTouchWeaponEnchant;
                case MatAbysium:
                    return AbysiumWeaponEnchant;
                case MatInubrix:
                    return InubrixWeaponEnchant;
                case MatNoqual:
                    return NoqualWeaponEnchant;
                case MatOrichalcum:
                    return OrichalcumWeaponEnchant;
                case MatSiccatiteHot:
                    return SiccatiteHotWeaponEnchant;
                case MatSiccatiteCold:
                    return SiccatiteColdWeaponEnchant;
                default:
                    return null;
            }
        }

        internal static Color? GetMaterialTint(string matId)
        {
            switch (matId)
            {
                case MatWood: return new Color(0.58f, 0.39f, 0.22f, 1f);
                case MatStone: return null; // preserve original stone look
                case MatMetal: return new Color(0.68f, 0.72f, 0.76f, 1f);
                case MatSilver: return new Color(0.90f, 0.93f, 0.98f, 1f);
                case MatColdIron: return new Color(0.38f, 0.48f, 0.56f, 1f);
                case MatMithral: return new Color(0.72f, 0.86f, 1.00f, 1f);
                case MatAdamantine: return new Color(0.28f, 0.26f, 0.24f, 1f);
                case MatForce: return new Color(0.35f, 0.72f, 1.00f, 0.78f);
                case MatAbysium: return new Color(0.24f, 0.86f, 0.72f, 1f);
                case MatDjezet: return new Color(0.72f, 0.22f, 0.16f, 1f);
                case MatInubrix: return new Color(0.56f, 0.58f, 0.64f, 0.85f);
                case MatNoqual: return new Color(0.62f, 0.84f, 0.62f, 1f);
                case MatOrichalcum: return new Color(0.68f, 0.56f, 0.36f, 1f);
                case MatSiccatiteHot: return new Color(0.98f, 0.48f, 0.26f, 1f);
                case MatSiccatiteCold: return new Color(0.55f, 0.84f, 0.98f, 1f);
                default: return null;
            }
        }

        internal static string GetDefaultWeaponCategoryName(WeaponCategory cat)
            => Kingmaker.Blueprints.Root.LocalizedTexts.Instance.Stats.GetText(cat) ?? cat.ToString();

        internal static string FormatWeaponStats(BlueprintItemWeapon bp)
        {
            var wt = bp?.Type;
            if (wt == null) return "";
            var dmg = wt.BaseDamage;
            string dmgText = $"{dmg.Rolls}d{(int)dmg.Dice}";
            int edge = wt.CriticalRollEdge;
            string critRange = edge >= 20 ? "20" : $"{edge}-20";
            string critMult;
            switch (wt.CriticalModifier)
            {
                case Kingmaker.Enums.Damage.DamageCriticalModifierType.X3: critMult = "×3"; break;
                case Kingmaker.Enums.Damage.DamageCriticalModifierType.X4: critMult = "×4"; break;
                default: critMult = "×2"; break;
            }
            return $"{dmgText} / {critRange} {critMult}";
        }

        internal static (string GroupKey, string GroupLabel) GetWeaponClassificationGroup(BlueprintWeaponType wt)
        {
            if (wt == null) return ("OneHandedMelee", "单手近战");
            if (wt.IsRanged) return ("Ranged", "远程武器");
            if (wt.IsTwoHanded) return ("TwoHandedMelee", "双手近战");
            if (wt.IsLight) return ("LightMelee", "轻型近战");
            return ("OneHandedMelee", "单手近战");
        }

        internal static (string GroupKey, string GroupLabel) GetArmorClassificationGroup(BlueprintItemArmor armorBp)
        {
            var group = armorBp?.ProficiencyGroup ?? ArmorProficiencyGroup.Light;
            switch (group)
            {
                case ArmorProficiencyGroup.Heavy: return ("HeavyArmor", "重甲");
                case ArmorProficiencyGroup.Medium: return ("MediumArmor", "中甲");
                default: return ("LightArmor", "轻甲");
            }
        }

        internal static int ResolveDropWeaponCount(UnitDescriptor unit, BlueprintItemWeapon bpWeapon, string matId, bool larger, SphereAbilityRecipe recipe = null)
        {
            if (recipe?.HasFlag("SingleDrop") == true || unit == null || bpWeapon?.Type == null || !HasDividedCreation(unit))
                return 1;
            int volQ = Math.Max(1, GetWeaponVolumeQuarters(bpWeapon.Type));
            int maxVolQ = GetMaxVolumeQuarters(unit, matId, larger);
            return Math.Max(1, maxVolQ / volQ);
        }

        internal static Sprite GetTemplateIcon(string templateKey)
        {
            switch (templateKey)
            {
                case TemplateEquip: return iconEquip ?? iconBase;
                case TemplateAmmo: return iconAmmo ?? iconBase;
                case TemplateDropWeapon: return iconDropWeapon ?? iconBase;
                case TemplateGas: return PsychicOriginalIcons.Load("FogCloud") ?? iconBase;
                case TemplateAcidSplash: return iconAmmo ?? iconBase;
                case TemplatePlasmaCurrent: return iconElec ?? iconDropObject ?? iconBase;
                case TemplateAlterRepair:
                case TemplateAlterMaterial:
                case TemplateAlterMaterialBody: return iconEquip ?? iconBase;
                case TemplateAlterForge: return iconDropWeapon ?? iconBase;
                case TemplateAlterDestroy:
                case TemplateAlterBurst:
                case TemplateAlterSize:
                default: return iconDropObject ?? iconBase;
            }
        }

        // ---------- Recipe helpers ----------

        internal static SphereAbilityRecipe CreateDefaultRecipe()
        {
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Creation,
                TemplateKey = TemplateDropObject
            };
            r.SetSelection("Material", MatWood);
            r.SetSelection("WeaponCategory", WeaponCategory.Quarterstaff.ToString());
            r.SetSelection("OffHandItem", "None");
            r.SetSelection("ArmorItem", "None");
            r.SetSelection("DropSize", "Max");
            r.SetSelection("GasType", GasSmoke);
            r.SetSelection("GasRadius", "5");
            r.SetSelection("BurstRadius", "10");
            r.SetSelection("BurstTargetFilter", "Both");
            r.SetSelection("SizeDir", "Enlarge");
            r.SetSelection("SizeTargetMode", "Gear");
            r.SetSelection("ForgeMode", "Spikes");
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
            r.TemplateKey = !string.IsNullOrEmpty(fallbackTemplateKey) ? fallbackTemplateKey : TemplateDropObject;
            NormalizeRecipe(unit, r);
            return r;
        }

        internal static void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return;
            recipe.SphereId = SphereIds.Creation;
            if (!AllTemplates.Contains(recipe.TemplateKey))
                recipe.TemplateKey = TemplateDropObject;

            string mat = recipe.GetSelection("Material", MatWood);
            if (!IsMaterialUnlocked(unit, mat))
                recipe.SetSelection("Material", MatWood);

            if (recipe.HasFlag("Larger") && (unit == null || LargerCreationTalent == null || !unit.HasFact(LargerCreationTalent)))
                recipe.SetFlag("Larger", false);
            if (recipe.HasFlag("Lengthened") && (unit == null || LengthenedCreationTalent == null || !unit.HasFact(LengthenedCreationTalent)))
                recipe.SetFlag("Lengthened", false);
            if (recipe.HasFlag("Acidic") && (unit == null || AcidicCreationTalent == null || !unit.HasFact(AcidicCreationTalent)))
                recipe.SetFlag("Acidic", false);
            if (recipe.HasFlag("Plasma") && (unit == null || PlasmaProductionTalent == null || !unit.HasFact(PlasmaProductionTalent)))
                recipe.SetFlag("Plasma", false);

            // Drop abilities are instantaneous (no concentration fee)
            if (recipe.TemplateKey == TemplateDropObject || recipe.TemplateKey == TemplateDropWeapon)
            {
                recipe.SetFlag("NoConcentration", false);
                recipe.SetFlag("Lengthened", false);
            }
            else if (recipe.HasFlag("Lengthened") && recipe.HasFlag("NoConcentration"))
            {
                // Lengthened Creation already grants no-concentration 1 hour/CL for 1 SP; never double-charge.
                recipe.SetFlag("NoConcentration", false);
            }

            if (recipe.TemplateKey == TemplateGas)
            {
                if (!HasGaseousGeneration(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else
                {
                    recipe.SetFlag("Acidic", false);
                    recipe.SetFlag("Plasma", false);
                    string gasType = recipe.GetSelection("GasType", GasSmoke);
                    if (!IsGasTypeUnlocked(unit, gasType))
                        recipe.SetSelection("GasType", GasSmoke);

                    int maxRadius = GetMaxGasRadiusFeet(unit, recipe.HasFlag("Larger"));
                    if (!int.TryParse(recipe.GetSelection("GasRadius", ""), out int chosenR) || !GasRadiusTiers.Contains(chosenR) || chosenR > maxRadius)
                        recipe.SetSelection("GasRadius", maxRadius.ToString());
                }
            }
            else
            {
                recipe.SetFlag("Condensed", false);
            }

            if (recipe.TemplateKey == TemplateAcidSplash)
            {
                if (!HasAcidicCreation(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else
                {
                    recipe.SetFlag("Acidic", false);
                    recipe.SetFlag("Plasma", false);
                    recipe.SetFlag("NoConcentration", false);
                }
            }
            else
            {
                recipe.SetFlag("AcidSplashGround", false);
            }

            if (recipe.TemplateKey == TemplatePlasmaCurrent)
            {
                if (!HasPlasmaProduction(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else
                {
                    recipe.SetFlag("Acidic", false);
                    recipe.SetFlag("Plasma", false);
                    recipe.SetFlag("NoConcentration", false);
                    recipe.SetFlag("Lengthened", false);
                }
            }

            bool isAlter = recipe.TemplateKey == TemplateAlterDestroy || recipe.TemplateKey == TemplateAlterRepair
                || recipe.TemplateKey == TemplateAlterMaterial || recipe.TemplateKey == TemplateAlterForge
                || recipe.TemplateKey == TemplateAlterBurst || recipe.TemplateKey == TemplateAlterSize
                || recipe.TemplateKey == TemplateAlterMaterialBody;
            if (isAlter)
            {
                recipe.SetFlag("Acidic", false);
                recipe.SetFlag("Plasma", false);
                recipe.SetFlag("Larger", false);
                if (recipe.TemplateKey != TemplateAlterMaterialBody)
                    recipe.SetFlag("NoConcentration", false);
                if (recipe.TemplateKey != TemplateAlterMaterial && recipe.TemplateKey != TemplateAlterSize && recipe.TemplateKey != TemplateAlterMaterialBody)
                    recipe.SetFlag("Lengthened", false);

                if ((recipe.TemplateKey == TemplateAlterDestroy || recipe.TemplateKey == TemplateAlterRepair) && !HasPotentAlteration(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else if (recipe.TemplateKey == TemplateAlterMaterial && !HasChangeMaterial(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else if (recipe.TemplateKey == TemplateAlterForge && !HasForge(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else if (recipe.TemplateKey == TemplateAlterBurst && !HasAlteringBurst(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else if (recipe.TemplateKey == TemplateAlterSize && !HasMagnifyMinimize(unit))
                    recipe.TemplateKey = TemplateDropObject;
                else if (recipe.TemplateKey == TemplateAlterMaterialBody && !HasMaterialBody(unit))
                    recipe.TemplateKey = TemplateDropObject;

                if (recipe.TemplateKey == TemplateAlterMaterialBody)
                {
                    string bodyMat = recipe.GetSelection("Material", MatWood);
                    if (bodyMat == MatForce || !IsMaterialUnlocked(unit, bodyMat))
                        recipe.SetSelection("Material", MatWood);
                }
                else if (recipe.GetSelection("Material", MatWood) == MatDjezet)
                {
                    recipe.SetSelection("Material", MatWood);
                }

                if (recipe.TemplateKey == TemplateAlterForge)
                {
                    string fm = recipe.GetSelection("ForgeMode", "Spikes");
                    if (fm != "Spikes" && ((fm != "Blind" && fm != "CureBlind" && fm != "ConDamage") || !HasFleshcraft(unit)))
                        recipe.SetSelection("ForgeMode", "Spikes");
                }
                else
                {
                    recipe.SetSelection("ForgeMode", "Spikes");
                }

                bool canFleshLiving = HasFleshcraft(unit)
                    && (recipe.TemplateKey == TemplateAlterDestroy || recipe.TemplateKey == TemplateAlterRepair || recipe.TemplateKey == TemplateAlterSize);
                if (!canFleshLiving)
                    recipe.SetFlag("FleshLiving", false);

                if (recipe.TemplateKey == TemplateAlterSize)
                {
                    string dir = recipe.GetSelection("SizeDir", "Enlarge");
                    if (dir != "Enlarge" && dir != "Reduce") recipe.SetSelection("SizeDir", "Enlarge");
                    string mode = recipe.GetSelection("SizeTargetMode", "Gear");
                    if (mode == "Creature" && !HasPotentAlteration(unit) && !HasFleshcraft(unit))
                        recipe.SetSelection("SizeTargetMode", "Gear");
                    else if (mode != "Gear" && mode != "Creature")
                        recipe.SetSelection("SizeTargetMode", "Gear");
                    if (recipe.HasFlag("FleshLiving"))
                        recipe.SetSelection("SizeTargetMode", "Creature");
                }
                else
                {
                    recipe.SetFlag("SizeBoost", false);
                }

                if (recipe.TemplateKey != TemplateAlterBurst)
                {
                    if (!SupportsAlterBurstMode(recipe.TemplateKey) || !HasAlteringBurst(unit))
                        recipe.SetFlag("AlterBurstMode", false);
                    if (!recipe.HasFlag("AlterBurstMode"))
                        recipe.SetFlag("BurstWide", false);
                    else
                    {
                        string filter = recipe.GetSelection("BurstTargetFilter", "Both");
                        if (filter != "Ally" && filter != "Enemy" && filter != "Both")
                            recipe.SetSelection("BurstTargetFilter", "Both");
                    }
                }
                else
                {
                    recipe.SetFlag("AlterBurstMode", false);
                }
            }
            else
            {
                recipe.SetFlag("SizeBoost", false);
                recipe.SetFlag("AlterBurstMode", false);
                recipe.SetFlag("BurstWide", false);
                recipe.SetFlag("FleshLiving", false);
                recipe.SetSelection("ForgeMode", "Spikes");
                if (recipe.GetSelection("Material", MatWood) == MatDjezet)
                    recipe.SetSelection("Material", MatWood);
            }

            if (recipe.TemplateKey != TemplateDropObject && recipe.TemplateKey != TemplateDropWeapon)
                recipe.SetFlag("SingleDrop", false);
            if (recipe.TemplateKey == TemplateAlterMaterial)
            {
                var slot = recipe.GetSelection("MaterialSlot", "");
                if (slot != "MainHand" && slot != "OffHand" && slot != "Armor" && slot != "Shield")
                    recipe.SetSelection("MaterialSlot", "MainHand");
            }
            if (recipe.TemplateKey == TemplateDropObject)
            {
                string dropSize = recipe.GetSelection("DropSize", "Max");
                if (dropSize != "Max")
                {
                    bool hasDivided = unit != null && DividedCreationTalent != null && unit.HasFact(DividedCreationTalent);
                    int effCl = GetEffectiveCL(unit, recipe.GetSelection("Material", MatWood));
                    int maxSmall = Math.Max(1, effCl) * (recipe.HasFlag("Larger") ? 2 : 1);
                    if (!hasDivided || !Enum.TryParse(dropSize, out Size chosen) || GetSizeInSmallObjects(chosen) > maxSmall)
                        recipe.SetSelection("DropSize", "Max");
                }
            }

            // Validate weapon/armor selections against material unlock
            string currentMat = recipe.GetSelection("Material", MatWood);
            bool allowMetal = IsMetalUnlocked(unit, currentMat);

            if (recipe.TemplateKey == TemplateEquip || recipe.TemplateKey == TemplateDropWeapon)
            {
                string mainCat = recipe.GetSelection("WeaponCategory", "");
                if (!string.IsNullOrEmpty(mainCat) && mainCat != "None")
                {
                    if (!Enum.TryParse(mainCat, out WeaponCategory wc)
                        || !SpiritWeaponForms.NativeItems.TryGetValue(wc, out string wGuid))
                    {
                        recipe.SetSelection("WeaponCategory", recipe.TemplateKey == TemplateDropWeapon ? WeaponCategory.Quarterstaff.ToString() : "None");
                    }
                    else if (!allowMetal)
                    {
                        var bp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(wGuid));
                        if (bp?.Type != null && !IsWoodOrNonMetalWeapon(wc, bp.Type))
                            recipe.SetSelection("WeaponCategory", recipe.TemplateKey == TemplateDropWeapon ? WeaponCategory.Quarterstaff.ToString() : "None");
                    }
                }
                else if (recipe.TemplateKey == TemplateDropWeapon)
                {
                    recipe.SetSelection("WeaponCategory", WeaponCategory.Quarterstaff.ToString());
                }
            }

            if (recipe.TemplateKey == TemplateEquip)
            {
                string offHand = recipe.GetSelection("OffHandItem", "None");
                if (!string.IsNullOrEmpty(offHand) && offHand != "None")
                {
                    if (offHand.StartsWith("S:", StringComparison.Ordinal))
                    {
                        if (!TryGetShieldEntry(offHand.Substring(2), out _))
                            recipe.SetSelection("OffHandItem", "None");
                    }
                    else if (offHand.StartsWith("W:", StringComparison.Ordinal))
                    {
                        if (!Enum.TryParse(offHand.Substring(2), out WeaponCategory owc)
                            || !SpiritWeaponForms.NativeItems.TryGetValue(owc, out string owGuid))
                        {
                            recipe.SetSelection("OffHandItem", "None");
                        }
                        else if (!allowMetal)
                        {
                            var bp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(owGuid));
                            if (bp?.Type != null && !IsWoodOrNonMetalWeapon(owc, bp.Type))
                                recipe.SetSelection("OffHandItem", "None");
                        }
                    }
                    else
                    {
                        recipe.SetSelection("OffHandItem", "None");
                    }
                }

                string armorId = recipe.GetSelection("ArmorItem", "None");
                if (!string.IsNullOrEmpty(armorId) && armorId != "None")
                {
                    if (!TryGetArmorEntry(armorId, out var aEntry) || (aEntry.IsMetal && !allowMetal))
                        recipe.SetSelection("ArmorItem", "None");
                }

                // Without Divided Creation, Create: Temporary Equipment can only create 1 item.
                // With Divided Creation, it may also create 2 one-handed or light weapons simultaneously (can be different).
                string finalMain = recipe.GetSelection("WeaponCategory", "None");
                string finalOff = recipe.GetSelection("OffHandItem", "None");
                string finalArmor = recipe.GetSelection("ArmorItem", "None");
                bool hasMain = !string.IsNullOrEmpty(finalMain) && finalMain != "None";
                bool hasOff = !string.IsNullOrEmpty(finalOff) && finalOff != "None";
                bool hasArmor = !string.IsNullOrEmpty(finalArmor) && finalArmor != "None";

                if (!HasDividedCreation(unit))
                {
                    if (hasMain)
                    {
                        recipe.SetSelection("OffHandItem", "None");
                        recipe.SetSelection("ArmorItem", "None");
                    }
                    else if (hasOff)
                    {
                        recipe.SetSelection("ArmorItem", "None");
                    }
                }
                else
                {
                    if (hasMain && hasOff && finalOff.StartsWith("W:", StringComparison.Ordinal))
                    {
                        bool mainTwoHanded = false;
                        if (Enum.TryParse(finalMain, out WeaponCategory mwc)
                            && SpiritWeaponForms.NativeItems.TryGetValue(mwc, out string mwGuid))
                        {
                            var mbp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(mwGuid));
                            mainTwoHanded = mbp?.Type?.IsTwoHanded == true;
                        }
                        if (mainTwoHanded)
                            recipe.SetSelection("OffHandItem", "None");
                        else if (hasArmor)
                            recipe.SetSelection("ArmorItem", "None");
                    }
                    else if (hasMain)
                    {
                        recipe.SetSelection("OffHandItem", "None");
                        recipe.SetSelection("ArmorItem", "None");
                    }
                    else if (hasOff)
                    {
                        recipe.SetSelection("ArmorItem", "None");
                    }
                }
            }
        }

        internal static int CalculateRecipeCost(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return 1;
            int cost = 1; // Base Create cost
            if (recipe.HasFlag("NoConcentration")) cost += 1;
            if (recipe.HasFlag("Larger")) cost += 1;
            if (recipe.HasFlag("Lengthened")) cost += 1;
            if (recipe.HasFlag("Acidic")) cost += 1;
            if (recipe.HasFlag("Plasma")) cost += 1;
            if (recipe.TemplateKey == TemplateGas && recipe.HasFlag("Condensed")) cost += 1;
            if (recipe.TemplateKey == TemplateAcidSplash)
            {
                cost += 1; // Acidic Creation surcharge (2 SP total base)
                if (recipe.HasFlag("AcidSplashGround")) cost += 1;
            }
            if ((recipe.TemplateKey == TemplateAlterBurst || (SupportsAlterBurstMode(recipe.TemplateKey) && recipe.HasFlag("AlterBurstMode")))
                && recipe.HasFlag("BurstWide"))
                cost += 1;
            if (recipe.TemplateKey == TemplateAlterSize && recipe.HasFlag("SizeBoost")) cost += 1;
            if (recipe.HasFlag("FleshLiving")
                && (recipe.TemplateKey == TemplateAlterDestroy || recipe.TemplateKey == TemplateAlterRepair || recipe.TemplateKey == TemplateAlterSize))
                cost += 1;
            return Math.Max(0, cost);
        }

        internal static string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return "";
            string mat = recipe.GetSelection("Material", MatWood);
            bool larger = recipe.HasFlag("Larger");
            int effCl = GetEffectiveCL(unit, mat);
            int maxVol = GetMaxVolumeQuarters(unit, mat, larger);
            string tk = recipe.TemplateKey;

            var parts = new List<string>
            {
                $"用途：{TemplateLabel(tk)}"
            };
            if (tk != TemplateGas && tk != TemplateAcidSplash && tk != TemplatePlasmaCurrent
                && tk != TemplateAlterDestroy && tk != TemplateAlterRepair && tk != TemplateAlterForge
                && tk != TemplateAlterBurst && tk != TemplateAlterSize)
                parts.Add($"材质：{MaterialLabel(mat)}");

            if (tk == TemplateAlterDestroy)
            {
                int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                string tgt = recipe.HasFlag("FleshLiving") ? "构装体或活体生物（敌人强韧无效）" : "构装体";
                parts.Add($"对{tgt}造成 1d6+{cl} 伤害");
                AppendAlterBurstSummary(unit, recipe, parts);
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAlterRepair)
            {
                int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                string tgt = recipe.HasFlag("FleshLiving") ? "构装体或活体生物（敌人强韧无效，友方跳过）" : "构装体";
                parts.Add($"修复{tgt} 1d6+{cl} 生命值");
                AppendAlterBurstSummary(unit, recipe, parts);
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAlterMaterial)
            {
                parts.Add(recipe.HasFlag("Lengthened") ? "持续：1 小时/CL" : "持续：1 分钟/CL");
                string slot = recipe.GetSelection("MaterialSlot", "MainHand");
                parts.Add("变更材质：" + (slot == "Armor" ? "盔甲" : slot == "Shield" ? "盾牌" : slot == "OffHand" ? "副手武器" : "主手武器"));
                AppendAlterBurstSummary(unit, recipe, parts);
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAlterMaterialBody)
            {
                var (hardness, hpPerInch) = GetMaterialHardnessAndHpPerInch(mat);
                if (mat == MatDjezet)
                {
                    parts.Add("液态血汞：无 DR，施放法术的法术等级 +1");
                }
                else
                {
                    int maxAbsorb = hpPerInch * Math.Max(1, effCl / 3);
                    string bypass = hardness < 20 ? "（精金穿透）" : "（无穿透）";
                    parts.Add($"DR {hardness}{bypass}，累计抵消 {maxAbsorb} 点伤害后结束");
                    parts.Add("天生武器视作对应材质");
                }
                if (HasFleshcraft(unit))
                    parts.Add("血肉塑造：毒病豁免 +4，50% 护命");
                parts.Add(recipe.HasFlag("Lengthened") ? "免专注（1 小时/CL）"
                    : recipe.HasFlag("NoConcentration") ? "免专注（1 分钟/CL）"
                    : "专注（最长 1 分钟/CL）");
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAlterForge)
            {
                string fm = recipe.GetSelection("ForgeMode", "Spikes");
                if (fm == "Blind")
                    parts.Add("血肉塑造：永久目盲并无效化盲感/盲视（敌人强韧豁免无效）");
                else if (fm == "CureBlind")
                    parts.Add("血肉塑造：治愈目盲");
                else if (fm == "ConDamage")
                    parts.Add("血肉塑造：2d6 点体质伤害（敌人强韧豁免无效）");
                else
                {
                    int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                    parts.Add($"无豁免 {cl} 点穿刺伤害；非飞行且足部有装备则移速减半（24h 或受治疗清除）");
                }
                AppendAlterBurstSummary(unit, recipe, parts);
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAlterBurst)
            {
                int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                int r = recipe.HasFlag("BurstWide") ? 20 : 10;
                parts.Add($"半径：{r} 尺困难地形");
                parts.Add($"每轮反射豁免，失败受 {cl} 点穿刺伤害（非飞行敌人受伤后移速减半 24h 或至受治疗）");
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAlterSize)
            {
                bool isEnlarge = recipe.GetSelection("SizeDir", "Enlarge") != "Reduce";
                bool fleshLiving = recipe.HasFlag("FleshLiving");
                bool isCreature = fleshLiving || recipe.GetSelection("SizeTargetMode", "Gear") == "Creature";
                int steps = GetAlterSizeMaxSteps(unit, recipe.HasFlag("SizeBoost"));
                bool hasBurst = HasAlteringBurst(unit);
                parts.Add($"方向：{(isEnlarge ? "放大" : "缩小")} {steps} 级");
                parts.Add($"目标：{(fleshLiving ? "活体生物体型（血肉塑造，敌人强韧无效）" : isCreature ? "生物体型（强效变化）" : (hasBurst ? "穿戴护甲与衣物（改变爆发）" : "穿戴护甲/衣物（优先护甲）"))}");
                parts.Add(recipe.HasFlag("Lengthened") ? "持续：1 小时/CL" : "持续：1 分钟/CL");
                AppendAlterBurstSummary(unit, recipe, parts);
                return string.Join(" ｜ ", parts);
            }

            if (tk == TemplatePlasmaCurrent)
            {
                int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                int dice = GetPlasmaCurrentDiceCount(cl, larger);
                parts.Add($"伤害：{dice}d6 电击（远程接触，不受法术抗力影响）");
                parts.Add("连锁：5 尺内其他敌人，每次传递 -1d6");
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateAcidSplash)
            {
                int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                int dice = GetAcidSplashDiceCount(cl);
                bool coverGround = recipe.HasFlag("AcidSplashGround");
                bool lengthened = recipe.HasFlag("Lengthened");
                parts.Add($"覆盖伤害：{dice}d6 酸蚀/轮（反射豁免无效，每轮自动重骰清除）");
                parts.Add(lengthened ? "持续：10 分钟/CL" : "持续：1 轮/CL");
                if (coverGround)
                    parts.Add($"兼覆地面：{(larger ? 10 : 5)} 尺酸池（进入或每轮 1d6 酸蚀）");
                return string.Join(" ｜ ", parts);
            }
            else if (tk == TemplateGas)
            {
                string gasType = recipe.GetSelection("GasType", GasSmoke);
                bool condensed = recipe.HasFlag("Condensed");
                int cl = unit != null ? Math.Max(1, SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation)) : 1;
                int maxR = GetMaxGasRadiusFeet(unit, larger);
                int r = int.TryParse(recipe.GetSelection("GasRadius", ""), out int pr) && pr > 0 ? Math.Min(pr, maxR) : maxR;
                parts.Add($"气体：{GasTypeLabel(gasType)}");
                parts.Add($"半径：{r} 尺{(condensed ? "（浓缩）" : "（标准）")}");
                if (gasType == GasAcid)
                    parts.Add($"酸蚀伤害：{GetGasAcidDiceCount(cl, condensed)}d6/轮");
                else if (gasType == GasPoison)
                    parts.Add(condensed ? "强韧豁免（DC+2）：反胃 2 轮" : "强韧豁免：反胃 1 轮");
                else if (gasType == GasFlammable)
                    parts.Add($"受火引爆：{GetGasFlammableDiceCount(r, condensed)}d6 火焰（{r + 10} 尺半径，反射减半）");
            }
            else if (tk == TemplateAmmo)
            {
                if (HasDividedCreation(unit))
                    parts.Add($"次数：{maxVol} 次攻击（= 当前体积上限微型物体数）");
                else
                    parts.Add("次数：1 次攻击（需「分离创造」方可批量创造）");
            }
            else if (tk == TemplateDropObject)
            {
                var (size, count) = ResolveDropObjectSizeAndCount(unit, recipe, mat, effCl, larger);
                var (rolls, dice) = GetDropObjectBaseDice(size);
                int matMult = GetDropMaterialMultiplier(mat);
                int heightMult = GetDropHeightMultiplier(unit);
                int totalRolls = Math.Min(20, rolls * matMult * heightMult);
                string countPrefix = count > 1 ? $"{count} × " : "";
                var multNotes = new List<string>();
                if (matMult > 1) multNotes.Add($"材质×{matMult}");
                if (heightMult > 1) multNotes.Add($"造势动量×{heightMult}");
                string multSuffix = multNotes.Count > 0 ? $"（{string.Join("，", multNotes)}）" : "";
                parts.Add($"体型：{countPrefix}{SizeLabel(size)}  伤害：{countPrefix}{totalRolls}{dice.ToString().ToLowerInvariant()} 钝击/穿刺/挥砍{multSuffix}");
            }
            else if (tk == TemplateDropWeapon)
            {
                string catStr = recipe.GetSelection("WeaponCategory", WeaponCategory.Quarterstaff.ToString());
                string weapName = Enum.TryParse(catStr, out WeaponCategory wc) ? GetDefaultWeaponCategoryName(wc) : catStr;
                BlueprintItemWeapon bpWeapon = null;
                if (Enum.TryParse(catStr, out WeaponCategory wc2)
                    && SpiritWeaponForms.NativeItems.TryGetValue(wc2, out string wGuid))
                {
                    bpWeapon = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(wGuid));
                }
                int count = ResolveDropWeaponCount(unit, bpWeapon, mat, larger, recipe);
                string countPrefix = count > 1 ? $"{count} × " : "";
                string statsText = bpWeapon != null ? FormatWeaponStats(bpWeapon) : "";
                int heightMult = GetDropHeightMultiplier(unit);
                string heightText = heightMult > 1 ? $"×{heightMult}（造势动量）" : "×1";
                var weapParts = $"武器：{countPrefix}{weapName}";
                if (!string.IsNullOrEmpty(statsText))
                    weapParts += $"（{statsText}）";
                parts.Add($"{weapParts}  数量：{count} 发  高度倍率：{heightText}");
            }
            else
            {
                int usedVol = GetEquipTotalVolumeQuarters(recipe);
                var items = new List<string>();
                string mainCat = recipe.GetSelection("WeaponCategory", "");
                if (!string.IsNullOrEmpty(mainCat) && mainCat != "None" && Enum.TryParse(mainCat, out WeaponCategory mwc))
                    items.Add(GetDefaultWeaponCategoryName(mwc));
                string offHand = recipe.GetSelection("OffHandItem", "");
                if (!string.IsNullOrEmpty(offHand) && offHand != "None")
                {
                    if (offHand.StartsWith("S:", StringComparison.Ordinal) && TryGetShieldEntry(offHand.Substring(2), out var sh))
                        items.Add(sh.Label);
                    else if (offHand.StartsWith("W:", StringComparison.Ordinal) && Enum.TryParse(offHand.Substring(2), out WeaponCategory owc))
                        items.Add(GetDefaultWeaponCategoryName(owc));
                }
                string armorId = recipe.GetSelection("ArmorItem", "");
                if (!string.IsNullOrEmpty(armorId) && armorId != "None" && TryGetArmorEntry(armorId, out var ar))
                    items.Add(ar.Label);

                parts.Add(items.Count > 0 ? $"装备：{string.Join(" + ", items)}" : "装备：未选择");
                parts.Add($"体积：{usedVol / 4f:0.##}/{maxVol / 4f:0.##} 小型物体");
            }

            if (recipe.HasFlag("Acidic")) parts.Add("附带强酸（+1d6 酸蚀）");
            if (recipe.HasFlag("Plasma")) parts.Add("附带火焰（+1 SP，+1d6 火焰）");
            if (recipe.HasFlag("Lengthened"))
                parts.Add("免专注（1 小时/CL）");
            else if (recipe.HasFlag("NoConcentration"))
                parts.Add("免专注（1 分钟/CL）");

            return string.Join(" ｜ ", parts);
        }

        private static void AppendAlterBurstSummary(UnitDescriptor unit, SphereAbilityRecipe recipe, List<string> parts)
        {
            if (recipe == null || !recipe.HasFlag("AlterBurstMode")) return;
            bool wide = recipe.HasFlag("BurstWide");
            bool distant = HasDistantCreation(unit);
            bool allowMagic = wide && HasPotentAlteration(unit);
            int r = wide ? 20 : 10;
            string center = distant ? "目标点为中心" : "自身为中心";
            string limit = wide ? "常规体型上限" : "半数体型上限";
            string magic = allowMagic ? "含魔法装备" : "仅非魔法装备";
            string filter = recipe.GetSelection("BurstTargetFilter", "Both");
            string targetText = filter == "Ally" ? "仅盟友" : filter == "Enemy" ? "仅敌人" : "不分敌友";
            parts.Add($"改变爆发：{center} {r} 尺（{targetText}，{limit}，{magic}）");
        }

        // ---------- Harmony Patch: Distant Creation range extension ----------

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.GetApproachDistance))]
        private static class CreationRangePatch
        {
            private static void Postfix(AbilityData __instance, ref float __result)
            {
                if (__instance?.Blueprint == null || __instance.Caster == null) return;
                var comp = __instance.Blueprint.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Creation) return;

                bool isDrop = comp.SlotShapeId == TemplateDropObject || comp.SlotShapeId == TemplateDropWeapon;
                if (isDrop && HasPrecisionBombardment(__instance.Caster))
                    __result = Math.Max(__result, 40f.Feet().Meters);

                if (DistantCreationTalent == null) return;
                var fact = __instance.Caster.GetFact(DistantCreationTalent);
                if (fact == null) return;

                int ranks = Math.Min(2, fact.GetRank());
                int cl = SpheresRules.GetSphereCasterLevel(__instance.Caster, SphereIds.Creation);
                // Close: 25 + 5*(CL/2), Medium: 100 + 10*CL, Long: 400 + 40*CL
                float feet = ranks >= 2 ? (400f + 40f * cl) : (100f + 10f * cl);
                __result = Math.Max(__result, feet.Feet().Meters);
            }
        }
    }
}
