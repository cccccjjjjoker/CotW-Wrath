// Enhancement Sphere (附魔魔域) for Spheres of Power:
// - Base ability: Enhance (近距, 标准动作, 专注维持; +1 SP 免专注持续 1 分钟/CL; 敌对目标意志豁免无效)
// - Enhance Equipment: 强化主手武器 / 副手武器 / 盔甲 / 盾牌 (+1 + floor(CL/5) 增强加值, 上限 +5; 不与原有增强加值叠加)
// - Talents: Mass Enhancement, Greater Enhancement, Dual Enhancement, Deep Enhancement,
//            Alter Movement (Speed/Slow), Mental Enhancement (Int/Wis/Cha), Physical Enhancement (Str/Dex/Con)
// - Workbench: Single effect-free base template "Enhance", with Effect1 / Effect2 (Dual) sub-options and toggles
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.PubSubSystem;
using Kingmaker.ResourceLinks;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.ElementsSystem;
using Kingmaker.Visual.Particles;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereEnhancement
    {
        internal const string ModuleName = "Spheres of Power: Enhancement Sphere";
        internal const int CustomSlotsCount = 8;

        // Native icon & enchantment donors
        private const string MagicWeaponGreaterId = "0f92caa35619f234298d95a4b6dda90d";
        private const string MagicalVestmentId = "2d4263d80f5136b4296d6eb43a221d7d";
        private const string ExpeditiousRetreatId = "4f8181e7a7f1d904fbaea64220e83379";
        private const string SlowId = "f492622e473d34747806bdb39356eb89";
        private const string BullsStrengthId = "4c3d08935262b6544ae97599b3a9556d";
        private const string CatsGraceId = "de7a025d48ad5da4991e7d3c682cf69d";
        private const string BearsEnduranceId = "a900628aea19aa74aad0ece0e65d091a";
        private const string FoxsCunningId = "ae4d3ad6a8fda1542acf2e9bbc13d113";
        private const string OwlsWisdomId = "f0455c9295b53904f9e02fc571dd2ce1";
        private const string EaglesSplendorId = "446f7bf201dc1934f96ac0a26e324803";

        private const string CorrosiveEnchantId = "633b38ff1d11de64a91d490c683ab1c8";
        private const string FlamingEnchantId = "30f90becaaac51f41bf56641966c4121";
        private const string FrostEnchantId = "421e54078b7719d40915ce0672511d0b";
        private const string ShockEnchantId = "7bda5277d36ad114f9f9fd21d0dab658";
        private const string ViciousEnchantId = "a1455a289da208144981e4b1ef92cc56";
        private const string KeenEnchantId = "102a9c8c9b7a75e4fb5844e79deaf4c0";
        private const string NativeBleedBuffId = "75039846c3d85d940aa96c249b97e562";

        // Additional icon & FX donors for new talents
        private const string ArcaneWeaponFlamingChoiceId = "05b7cbe45b1444a4f8bf4570fb2c0208";
        private const string ArcaneWeaponFrostChoiceId = "b338e43a8f81a2f43a73a4ae676353a5";
        private const string ArcaneWeaponShockChoiceId = "a3a9e9a2f909cd74e9aee7788a7ec0c6";
        private const string ArcaneWeaponUnholyChoiceId = "561803a819460f34ea1fe079edabecce";
        private const string ArcaneWeaponKeenChoiceId = "24fe1f546e07987418557837b0e0f8f5";
        private const string ArcaneWeaponFlamingBuffId = "32e17840df49fbd48b835d080f5673a4";
        private const string ArcaneWeaponFrostBuffId = "39f8c2ca61fa4bb419b13813001125ce";
        private const string ArcaneWeaponShockBuffId = "5b76e44a1ed84704e858c38e7e97e7f2";
        private const string ArcaneWeaponUnholyBuffId = "9140db37a973e6543b5906d6da5780f7";
        private const string ArcaneWeaponKeenBuffId = "49083bf0cdd00ec4dacbffb4be26e69a";
        private const string LawDomainBaseAbilityId = "a970537ea2da20e42ae709c0bb8f793f";
        private const string TrueStrikeId = "2c38da66e5a599347ac95b3294acbe00";
        private const string RestorationGreaterId = "fafd77c6bfa85c04ba31fdc1c962c914";
        private const string CombatReflexesId = "0f8939ae6f220984e8fb568abbdfba95";
        private const string AcidArrowId = "9a46dfd390f943647ab4395fc997936d";
        private const string SorcerousClawsCorrosiveId = "3774c1b6f27247cca0871bd1c2642349";
        private const string BestowCurseId = "989ab5c44240907489aba0a8568d0603";
        private const string StunningBarrierId = "a5ec7892fb1c2f74598b3a82f3fd679f";
        private const string SkillFocusSelectionId = "c9629ef9eebb88b479b2fbc5e836656a";
        private const string SkillFocusAthleticsId = "9db907332bdaec1468cff3a99efef5b4";      // Physique
        private const string SkillFocusMobilityId = "52dd89af385466c499338b7297896ded";       // Acrobatics
        private const string SkillFocusThieveryId = "7feda1b98f0c169418aa9af78a85953b";
        private const string SkillFocusStealthId = "3a8d34905eae4a74892aae37df3352b9";
        private const string SkillFocusKnowledgeArcanaId = "cad1b9175e8c0e64583432a22134d33c";
        private const string SkillFocusKnowledgeWorldId = "611e863120c0f9a4cab2d099f1eb20b4";
        private const string SkillFocusLoreNatureId = "6507d2da389ed55448e0e1e5b871c013";
        private const string SkillFocusLoreReligionId = "c541f80af8d0af4498e1abb6025780c7";
        private const string SkillFocusPerceptionId = "f74c6bdf5c5f5374fb9302ecdc1f7d64";
        private const string SkillFocusPersuasionId = "1621be43793c5bb43be55493e9c45924";     // Diplomacy
        private const string SkillFocusUMDId = "f43ffc8e3f8ad8a43be2d44ad6e27914";

        private static readonly string[] NativeWeaponPlusIds =
        {
            "d704f90f54f813043a525f304f6c0050", // +1
            "9e9bab3020ec5f64499e007880b37e52", // +2
            "d072b841ba0668846adeb007f623bd6c", // +3
            "6a6a0901d799ceb49b33d4851ff72132", // +4
            "746ee366e50611146821d61e391edf16"  // +5
        };

        private static readonly string[] NativeArmorPlusIds =
        {
            "a9ea95c5e02f9b7468447bc1010fe152", // +1
            "758b77a97640fd747abf149f5bf538d0", // +2
            "9448d3026111d6d49b31fc85e7f3745a", // +3
            "eaeb89df5be2b784c96181552414ae5a", // +4
            "6628f9d77fd07b54c911cd8930c0d531"  // +5
        };

        // Effect option IDs
        internal const string OptEquipMain = "EquipMainHand";
        internal const string OptEquipOff = "EquipOffHand";
        internal const string OptEquipArmor = "EquipArmor";
        internal const string OptEquipShield = "EquipShield";
        internal const string OptNaturalDefense = "EquipNaturalDefense";
        internal const string OptMoveFast = "MoveFast";
        internal const string OptMoveSlow = "MoveSlow";
        internal const string OptMentalInt = "MentalInt";
        internal const string OptMentalWis = "MentalWis";
        internal const string OptMentalCha = "MentalCha";
        internal const string OptPhysStr = "PhysicalStr";
        internal const string OptPhysDex = "PhysicalDex";
        internal const string OptPhysCon = "PhysicalCon";

        // New talents' effect option IDs
        internal const string OptEnergyAcid = "EnergyAcid";
        internal const string OptEnergyFire = "EnergyFire";
        internal const string OptEnergyCold = "EnergyCold";
        internal const string OptEnergyElec = "EnergyElec";
        internal const string OptCripple = "Cripple";
        internal const string OptFocusAthletics = "FocusAthletics";
        internal const string OptFocusMobility = "FocusMobility";
        internal const string OptFocusThievery = "FocusThievery";
        internal const string OptFocusStealth = "FocusStealth";
        internal const string OptFocusKnowledgeArcana = "FocusKnowledgeArcana";
        internal const string OptFocusKnowledgeWorld = "FocusKnowledgeWorld";
        internal const string OptFocusLoreNature = "FocusLoreNature";
        internal const string OptFocusLoreReligion = "FocusLoreReligion";
        internal const string OptFocusPerception = "FocusPerception";
        internal const string OptFocusPersuasion = "FocusPersuasion";
        internal const string OptFocusUMD = "FocusUMD";
        internal const string OptRaggedEdges = "RaggedEdges";
        internal const string OptRavenousVicious = "RavenousVicious";
        internal const string OptRavenousMiss = "RavenousMiss";
        internal const string OptStaunchFort = "StaunchFort";
        internal const string OptStaunchRef = "StaunchRef";
        internal const string OptStaunchWill = "StaunchWill";
        internal const string OptDeadlyKeen = "DeadlyKeen";
        internal const string OptDeadlyBludgeoning = "DeadlyBludgeoning";
        internal const string OptDeadlyColdIron = "DeadlyColdIron";
        internal const string OptDeadlyPiercing = "DeadlyPiercing";
        internal const string OptDeadlySilver = "DeadlySilver";
        internal const string OptDeadlySlashing = "DeadlySlashing";
        internal const string OptNormalizeAttack = "NormalizeAttack";
        internal const string OptNormalizeSave = "NormalizeSave";
        internal const string OptNormalizeSkill = "NormalizeSkill";
        internal const string OptNormalizeOther = "NormalizeOther";
        internal const string OptViciousAccuracy = "ViciousAccuracy";
        internal const string OptSuperiorReflexes = "SuperiorReflexes";
        internal const string OptVigorStr = "VigorStr";
        internal const string OptVigorDex = "VigorDex";
        internal const string OptVigorCon = "VigorCon";
        internal const string OptVigorInt = "VigorInt";
        internal const string OptVigorWis = "VigorWis";
        internal const string OptVigorCha = "VigorCha";
        internal const string OptEnergySonic = "EnergySonic";
        internal const string OptEnergyForce = "EnergyForce";

        internal static readonly string[] AllEffectIds =
        {
            OptEquipMain, OptEquipOff, OptEquipArmor, OptEquipShield,
            OptNaturalDefense,
            OptMoveFast, OptMoveSlow,
            OptMentalInt, OptMentalWis, OptMentalCha,
            OptPhysStr, OptPhysDex, OptPhysCon,
            OptEnergyAcid, OptEnergyFire, OptEnergyCold, OptEnergyElec, OptEnergySonic, OptEnergyForce,
            OptCripple,
            OptFocusAthletics, OptFocusMobility, OptFocusThievery, OptFocusStealth,
            OptFocusKnowledgeArcana, OptFocusKnowledgeWorld, OptFocusLoreNature, OptFocusLoreReligion,
            OptFocusPerception, OptFocusPersuasion, OptFocusUMD,
            OptRaggedEdges,
            OptRavenousVicious, OptRavenousMiss,
            OptStaunchFort, OptStaunchRef, OptStaunchWill,
            OptDeadlyKeen, OptDeadlyBludgeoning, OptDeadlyColdIron, OptDeadlyPiercing, OptDeadlySilver, OptDeadlySlashing,
            OptNormalizeAttack, OptNormalizeSave, OptNormalizeSkill, OptNormalizeOther,
            OptViciousAccuracy,
            OptSuperiorReflexes,
            OptVigorStr, OptVigorDex, OptVigorCon, OptVigorInt, OptVigorWis, OptVigorCha
        };

        // Features
        internal static BlueprintFeature BaseFeature { get; private set; }
        internal static BlueprintFeature MassTalent { get; private set; }
        internal static BlueprintFeature GreaterTalent { get; private set; }
        internal static BlueprintFeature DualTalent { get; private set; }
        internal static BlueprintFeature DeepTalent { get; private set; }
        internal static BlueprintFeature AlterMovementTalent { get; private set; }
        internal static BlueprintFeature MentalTalent { get; private set; }
        internal static BlueprintFeature PhysicalTalent { get; private set; }
        internal static BlueprintFeature RangedEnhancementTalent { get; private set; }
        internal static BlueprintFeature NaturalEnhancementTalent { get; private set; }
        internal static BlueprintFeature EnergyEnhancementTalent { get; private set; }
        internal static BlueprintFeature CrippleTalent { get; private set; }
        internal static BlueprintFeature EnhanceFocusTalent { get; private set; }
        internal static BlueprintFeature RaggedEdgesTalent { get; private set; }
        internal static BlueprintFeature RavenousWeaponTalent { get; private set; }
        internal static BlueprintFeature StaunchResistanceTalent { get; private set; }
        internal static BlueprintFeature DeadlyWeaponTalent { get; private set; }
        internal static BlueprintFeature NormalizeTalent { get; private set; }
        internal static BlueprintFeature ViciousAccuracyTalent { get; private set; }
        internal static BlueprintFeature SuperiorReflexesTalent { get; private set; }
        internal static BlueprintFeature SupplyVigorTalent { get; private set; }
        internal static BlueprintFeature AlternativeEnergyTalent { get; private set; }
        internal static BlueprintFeature InherentEnhancementTalent { get; private set; }

        // Abilities
        internal static BlueprintAbility EnhanceParent { get; private set; }
        internal static BlueprintAbility[] CustomSlots { get; private set; }
        internal static BlueprintAbility[] MassCustomSlots { get; private set; }
        internal static BlueprintAbility VariantEquipMain { get; private set; }
        internal static BlueprintAbility VariantEquipOff { get; private set; }
        internal static BlueprintAbility VariantEquipArmor { get; private set; }
        internal static BlueprintAbility VariantEquipShield { get; private set; }
        internal static BlueprintAbility VariantMoveFast { get; private set; }
        internal static BlueprintAbility VariantMoveSlow { get; private set; }
        internal static BlueprintAbility VariantMentalInt { get; private set; }
        internal static BlueprintAbility VariantMentalWis { get; private set; }
        internal static BlueprintAbility VariantMentalCha { get; private set; }
        internal static BlueprintAbility VariantPhysStr { get; private set; }
        internal static BlueprintAbility VariantPhysDex { get; private set; }
        internal static BlueprintAbility VariantPhysCon { get; private set; }

        // Enchantments (+1..+6 & special)
        internal static BlueprintWeaponEnchantment[] WeaponEnchantments { get; private set; }
        internal static BlueprintArmorEnchantment[] ArmorEnchantments { get; private set; }
        internal static BlueprintWeaponEnchantment CorrosiveEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment FlamingEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment FrostEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment ShockEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment ViciousEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment KeenEnchant { get; private set; }

        // Buffs
        internal static BlueprintBuff EnhanceBuffPrimary { get; private set; }
        internal static BlueprintBuff EnhanceBuffSecondary { get; private set; }
        internal static BlueprintBuff EnhanceBuffDebuff { get; private set; }
        internal static BlueprintBuff RaggedEdgesBleedBuff { get; private set; }

        // Icons
        private static Sprite iconWeapon;
        private static Sprite iconArmor;
        private static Sprite iconFast;
        private static Sprite iconSlow;
        private static Sprite iconInt;
        private static Sprite iconWis;
        private static Sprite iconCha;
        private static Sprite iconStr;
        private static Sprite iconDex;
        private static Sprite iconCon;
        private static Sprite iconEnergyAcid;
        private static Sprite iconEnergyFire;
        private static Sprite iconEnergyCold;
        private static Sprite iconEnergyElec;
        private static Sprite iconRavenousUnholy;
        private static Sprite iconCripple;
        private static Sprite iconStaunch;
        private static Sprite iconBleedingAttack;
        private static Sprite iconSkillFocusDefault;
        private static Sprite iconDeadlyKeen;
        private static Sprite iconNormalize;
        private static Sprite iconViciousAccuracy;
        private static Sprite iconSuperiorReflexes;
        private static Sprite iconSupplyVigor;
        private static Sprite iconEnergySonic;
        private static Sprite iconEnergyForce;
        private static readonly Dictionary<string, Sprite> SkillFocusIcons = new Dictionary<string, Sprite>();

        // Reused native VFX or procedural custom VFX per EffectId
        internal sealed class EnhanceFxSpec
        {
            internal PrefabLink CastFx;
            internal PrefabLink BuffFx;
            internal string CustomVfxKey; // "EnhanceFocus" / "RaggedEdges"
        }

        private static readonly Dictionary<string, EnhanceFxSpec> EffectFxMap = new Dictionary<string, EnhanceFxSpec>();

        private const string BaseDesc =
            "你可以将魔法效果施加到生物或者物体上，从而改变他们的属性。\n" +
            "以一个标准动作，你可以使用「结附」影响一个近距（25尺 + 5尺/2CL）内的生物或装备，结附效果随着你维持专注一直存在；" +
            "你可以消耗 1 点魔力点来让效果在无需专注的情形下持续 1 分钟/CL。如果目标是敌人，该生物可以进行一次意志豁免无效你的强化。\n" +
            "当你获得附魔魔域时，你自动获得「强化装备」结附效果：强化一件武器、盔甲或盾牌，使其获得 +1 增强加值（每 5 CL 再 +1，20 级达到 +5，不与装备原有增强加值叠加）。\n" +
            "可在魔域工作台（法术书界面按钮或 P 键）中以「结附」为基础底板组合各结附效果、双重附魔、群体附魔与深度/免专注选项，并登录至法术书（0~10 环）。";

        internal static void Register(BlueprintsCache cache)
        {
            SphereWorkbenchRegistry.RegisterProvider(new EnhancementWorkbenchProvider());

            if (cache.Load(Id("EnhancementSphereFeature")) is BlueprintFeature existingBase)
            {
                BaseFeature = existingBase;
                MassTalent = cache.Load(Id("EnhancementTalentMass")) as BlueprintFeature;
                GreaterTalent = cache.Load(Id("EnhancementTalentGreater")) as BlueprintFeature;
                DualTalent = cache.Load(Id("EnhancementTalentDual")) as BlueprintFeature;
                DeepTalent = cache.Load(Id("EnhancementTalentDeep")) as BlueprintFeature;
                AlterMovementTalent = cache.Load(Id("EnhancementTalentAlterMovement")) as BlueprintFeature;
                MentalTalent = cache.Load(Id("EnhancementTalentMental")) as BlueprintFeature;
                PhysicalTalent = cache.Load(Id("EnhancementTalentPhysical")) as BlueprintFeature;
                RangedEnhancementTalent = cache.Load(Id("EnhancementTalentRanged")) as BlueprintFeature;
                NaturalEnhancementTalent = cache.Load(Id("EnhancementTalentNatural")) as BlueprintFeature;
                EnergyEnhancementTalent = cache.Load(Id("EnhancementTalentEnergy")) as BlueprintFeature;
                CrippleTalent = cache.Load(Id("EnhancementTalentCripple")) as BlueprintFeature;
                EnhanceFocusTalent = cache.Load(Id("EnhancementTalentFocus")) as BlueprintFeature;
                RaggedEdgesTalent = cache.Load(Id("EnhancementTalentRaggedEdges")) as BlueprintFeature;
                RavenousWeaponTalent = cache.Load(Id("EnhancementTalentRavenous")) as BlueprintFeature;
                StaunchResistanceTalent = cache.Load(Id("EnhancementTalentStaunch")) as BlueprintFeature;
                DeadlyWeaponTalent = cache.Load(Id("EnhancementTalentDeadlyWeapon")) as BlueprintFeature;
                NormalizeTalent = cache.Load(Id("EnhancementTalentNormalize")) as BlueprintFeature;
                ViciousAccuracyTalent = cache.Load(Id("EnhancementTalentViciousAccuracy")) as BlueprintFeature;
                SuperiorReflexesTalent = cache.Load(Id("EnhancementTalentSuperiorReflexes")) as BlueprintFeature;
                SupplyVigorTalent = cache.Load(Id("EnhancementTalentSupplyVigor")) as BlueprintFeature;
                AlternativeEnergyTalent = cache.Load(Id("EnhancementTalentAlternativeEnergy")) as BlueprintFeature;
                InherentEnhancementTalent = cache.Load(Id("EnhancementTalentInherent")) as BlueprintFeature;

                EnhanceParent = cache.Load(Id("EnhanceParentAbility")) as BlueprintAbility;
                EnhanceBuffPrimary = cache.Load(Id("EnhanceEffectBuffPrimary")) as BlueprintBuff;
                EnhanceBuffSecondary = cache.Load(Id("EnhanceEffectBuffSecondary")) as BlueprintBuff;
                EnhanceBuffDebuff = cache.Load(Id("EnhanceEffectBuffDebuff")) as BlueprintBuff;
                RaggedEdgesBleedBuff = cache.Load(Id("EnhanceRaggedEdgesBleedBuff")) as BlueprintBuff;

                CustomSlots = new BlueprintAbility[CustomSlotsCount];
                MassCustomSlots = new BlueprintAbility[CustomSlotsCount];
                for (int i = 0; i < CustomSlotsCount; i++)
                {
                    CustomSlots[i] = cache.Load(Id("EnhanceCustomSlot" + i)) as BlueprintAbility;
                    MassCustomSlots[i] = cache.Load(Id("EnhanceMassCustomSlot" + i)) as BlueprintAbility;
                }

                WeaponEnchantments = new BlueprintWeaponEnchantment[6];
                ArmorEnchantments = new BlueprintArmorEnchantment[6];
                for (int i = 0; i < 5; i++)
                {
                    WeaponEnchantments[i] = cache.Load(BlueprintGuid.Parse(NativeWeaponPlusIds[i])) as BlueprintWeaponEnchantment;
                    ArmorEnchantments[i] = cache.Load(BlueprintGuid.Parse(NativeArmorPlusIds[i])) as BlueprintArmorEnchantment;
                }
                WeaponEnchantments[5] = cache.Load(Id("EnhanceWeaponPlus6")) as BlueprintWeaponEnchantment;
                ArmorEnchantments[5] = cache.Load(Id("EnhanceArmorPlus6")) as BlueprintArmorEnchantment;
                CorrosiveEnchant = cache.Load(BlueprintGuid.Parse(CorrosiveEnchantId)) as BlueprintWeaponEnchantment;
                FlamingEnchant = cache.Load(BlueprintGuid.Parse(FlamingEnchantId)) as BlueprintWeaponEnchantment;
                FrostEnchant = cache.Load(BlueprintGuid.Parse(FrostEnchantId)) as BlueprintWeaponEnchantment;
                ShockEnchant = cache.Load(BlueprintGuid.Parse(ShockEnchantId)) as BlueprintWeaponEnchantment;
                ViciousEnchant = cache.Load(BlueprintGuid.Parse(ViciousEnchantId)) as BlueprintWeaponEnchantment;
                KeenEnchant = cache.Load(BlueprintGuid.Parse(KeenEnchantId)) as BlueprintWeaponEnchantment;

                EnsureIconsLoaded(cache);
                EnsureEffectFxMapLoaded(cache);
                EnsureTalentEntriesRegistered();
                SpheresCore.SyncTalentSelections();
                return;
            }

            var f = new PsychicAssets(cache);
            var magicWeapon = f.Native<BlueprintAbility>(MagicWeaponGreaterId);
            var magicalVestment = f.Native<BlueprintAbility>(MagicalVestmentId);
            var expRetreat = f.Native<BlueprintAbility>(ExpeditiousRetreatId);
            var slow = f.Native<BlueprintAbility>(SlowId);
            var bullsStr = f.Native<BlueprintAbility>(BullsStrengthId);
            var catsGrace = f.Native<BlueprintAbility>(CatsGraceId);
            var bearsEnd = f.Native<BlueprintAbility>(BearsEnduranceId);
            var foxsCun = f.Native<BlueprintAbility>(FoxsCunningId);
            var owlsWis = f.Native<BlueprintAbility>(OwlsWisdomId);
            var eaglesSpl = f.Native<BlueprintAbility>(EaglesSplendorId);

            iconWeapon = magicWeapon.Icon;
            iconArmor = magicalVestment.Icon;
            iconFast = expRetreat.Icon;
            iconSlow = slow.Icon;
            iconStr = bullsStr.Icon;
            iconDex = catsGrace.Icon;
            iconCon = bearsEnd.Icon;
            iconInt = foxsCun.Icon;
            iconWis = owlsWis.Icon;
            iconCha = eaglesSpl.Icon;
            EnsureIconsLoaded(cache);

            EnsureEffectFxMapLoaded(cache);

            // 1. Enchantments (+1..+5 native, +6 cloned)
            WeaponEnchantments = new BlueprintWeaponEnchantment[6];
            ArmorEnchantments = new BlueprintArmorEnchantment[6];
            for (int i = 0; i < 5; i++)
            {
                WeaponEnchantments[i] = f.Native<BlueprintWeaponEnchantment>(NativeWeaponPlusIds[i]);
                ArmorEnchantments[i] = f.Native<BlueprintArmorEnchantment>(NativeArmorPlusIds[i]);
            }

            var w6 = f.Clone(WeaponEnchantments[4], "EnhanceWeaponPlus6", "强化武器 +6", "武器获得 +6 增强加值。");
            w6.ComponentsArray = new BlueprintComponent[]
            {
                new WeaponEnhancementBonus { name = "EnhanceWeaponPlus6Comp", EnhancementBonus = 6, Stack = false }
            };
            Set(w6, "m_EnchantmentCost", 6);
            WeaponEnchantments[5] = w6;

            var a6 = f.Clone(ArmorEnchantments[4], "EnhanceArmorPlus6", "强化防具 +6", "盔甲或盾牌获得 +6 增强加值。");
            a6.ComponentsArray = new BlueprintComponent[]
            {
                new ArmorEnhancementBonus { name = "EnhanceArmorPlus6Comp", EnhancementValue = 6 }
            };
            Set(a6, "m_EnchantmentCost", 6);
            ArmorEnchantments[5] = a6;

            CorrosiveEnchant = f.Native<BlueprintWeaponEnchantment>(CorrosiveEnchantId);
            FlamingEnchant = f.Native<BlueprintWeaponEnchantment>(FlamingEnchantId);
            FrostEnchant = f.Native<BlueprintWeaponEnchantment>(FrostEnchantId);
            ShockEnchant = f.Native<BlueprintWeaponEnchantment>(ShockEnchantId);
            ViciousEnchant = f.Native<BlueprintWeaponEnchantment>(ViciousEnchantId);
            KeenEnchant = f.Native<BlueprintWeaponEnchantment>(KeenEnchantId);

            // 2. Effect Buffs (Primary, Secondary for Dual, Debuff for Slow/Cripple, Bleed for Ragged Edges)
            EnhanceBuffPrimary = CreateEnhanceBuff(f, "EnhanceEffectBuffPrimary", "结附强化",
                "处于附魔魔域的结附强化效果下。", iconWeapon, isDebuff: false);
            EnhanceBuffSecondary = CreateEnhanceBuff(f, "EnhanceEffectBuffSecondary", "结附强化（双重）",
                "处于附魔魔域的双重附魔第二效果下。", iconWeapon, isDebuff: false);
            EnhanceBuffDebuff = CreateEnhanceBuff(f, "EnhanceEffectBuffDebuff", "结附减益",
                "处于附魔魔域的减益结附效果下。", iconSlow, isDebuff: true);

            RaggedEdgesBleedBuff = f.Clone(f.Native<BlueprintBuff>(NativeBleedBuffId), "EnhanceRaggedEdgesBleedBuff",
                "锋利边缘：出血", "每轮开始时受到出血伤害。任何治疗效果可止住出血。");
            RaggedEdgesBleedBuff.Stacking = StackingType.Replace;
            var bleedRound = RaggedEdgesBleedBuff.GetComponent<AddFactContextActions>();
            if (bleedRound?.NewRound != null)
                bleedRound.NewRound.Actions = Array.Empty<GameAction>();
            RaggedEdgesBleedBuff.ComponentsArray = (RaggedEdgesBleedBuff.ComponentsArray ?? Array.Empty<BlueprintComponent>())
                .Concat(new BlueprintComponent[] { new SphereRaggedEdgesBleedComponent { name = "RaggedEdgesBleedTickComp" } })
                .ToArray();
            if ((iconBleedingAttack ?? iconWeapon) != null) Set(RaggedEdgesBleedBuff, "m_Icon", iconBleedingAttack ?? iconWeapon);

            // 3. Base Feature & Talents
            BaseFeature = f.Feature("EnhancementSphereFeature", "附魔魔域", BaseDesc,
                new EnhancementBaseSpellSyncComponent { name = "EnhancementBaseSpellSync" });
            BaseFeature.IsClassFeature = true;
            BaseFeature.Groups = new[] { FeatureGroup.Feat };

            var reqBase = new PrerequisiteFeature { name = "ReqEnhancementBase", Group = Prerequisite.GroupType.All };
            Set(reqBase, "m_Feature", Ref<BlueprintFeatureReference>(BaseFeature));

            MassTalent = MakeTalent(f, "EnhancementTalentMass", "群体附魔",
                "施放结附时可额外消耗 1 魔力点，令结附变成以自身为中心的范围效果。半径等于结附的施法距离，受法术及远等距离修正影响。可选仅敌人、仅盟友（含自身）或不分敌我。",
                reqBase);

            GreaterTalent = MakeTalent(f, "EnhancementTalentGreater", "高等附魔",
                "使用强化装备时，增强加值 +1（最高可达 +6）。且当你消耗魔力点免除专注时，强化装备改为持续 10 分钟/CL（若同时拥有深度附魔，改为持续 1 小时/CL）。",
                reqBase);

            DualTalent = MakeTalent(f, "EnhancementTalentDual", "双重附魔",
                "使用结附时可额外消耗 1 魔力点，同时选择两个不同的结附子选项（可来自同一结附天赋，例如强化肉体同时强化力量与体质，或强化两件装备）。",
                reqBase);

            DeepTalent = MakeTalent(f, "EnhancementTalentDeep", "深度附魔",
                "当你消耗 1 魔力点免除专注时，结附改为持续 10 分钟/CL；当你以专注维持结附时，停止或打断专注后效果额外持续 2 轮；并可选择直接免专注持续 2 轮（不额外消耗魔力点）。",
                reqBase);

            AlterMovementTalent = MakeTalent(f, "EnhancementTalentAlterMovement", "变速结附（结附）",
                "解锁加速与减速两种变速结附：\n" +
                "• 加速：移动速度获得 +10 尺增强加值，灵巧与运动检定获得 +2 增强加值；5 CL 起每次再 +10 尺与 +2，此后每 5 CL 再增加一次（上限 +50 尺 / +10）。\n" +
                "• 减速：目标所有移动速度减半（最低 5 尺），进行五尺快步时会引发借机攻击，除非成功通过一次灵巧检定对抗你的 MSD。",
                reqBase);

            MentalTalent = MakeTalent(f, "EnhancementTalentMental", "强化精神（结附）",
                "解锁智力、感知与魅力结附：令目标选定的一项精神属性获得 +2 增强加值（每 7 CL 额外 +2）。",
                reqBase);

            PhysicalTalent = MakeTalent(f, "EnhancementTalentPhysical", "强化肉体（结附）",
                "解锁力量、敏捷与体质结附：令目标选定的一项肉体属性获得 +2 增强加值（每 7 CL 额外 +2）。",
                reqBase);

            RangedEnhancementTalent = MakeTalent(f, "EnhancementTalentRanged", "增距附魔",
                "你可以在中距范围内结附目标。你可以多次选择这个天赋，每选择一次距离增加 1 级（近距提升为中距，中距提升为远距）。",
                reqBase);
            RangedEnhancementTalent.Ranks = 2;

            NaturalEnhancementTalent = MakeTalent(f, "EnhancementTalentNatural", "肉体附魔",
                "武器结附同时强化目标的所有天生武器和徒手打击。强化装备新增「天生防御」，可单独给予天生防御增强加值。",
                reqBase);

            EnergyEnhancementTalent = MakeTalent(f, "EnhancementTalentEnergy", "能量结附（结附）",
                "结附一件武器，赋予其烈酸、炽焰、寒霜或震电附魔。此外，武器命中时额外造成 1/2 CL 的对应能量伤害。",
                reqBase);
            if (iconEnergyFire != null) Set(EnergyEnhancementTalent, "m_Icon", iconEnergyFire);

            CrippleTalent = MakeTalent(f, "EnhancementTalentCripple", "致残（结附）",
                "结附一个生物，使该生物的所有 d20 检定（攻击、豁免、属性检定和技能检定）受到 -1 减值。每拥有 5 个施法者等级，此减值再加 1。",
                reqBase);
            if (iconCripple != null) Set(CrippleTalent, "m_Icon", iconCripple);

            EnhanceFocusTalent = MakeTalent(f, "EnhancementTalentFocus", "馈送心神（结附）",
                "结附一个生物并选择一项技能，令其在选定技能检定上获得 +5 + 1/4 CL 的增强加值。",
                reqBase);
            if (iconSkillFocusDefault != null) Set(EnhanceFocusTalent, "m_Icon", iconSkillFocusDefault);

            RaggedEdgesTalent = MakeTalent(f, "EnhancementTalentRaggedEdges", "锋利边缘（结附）",
                "结附一把武器，令其命中时造成 1/2 CL（最低 1 点）出血伤害；可在工作台消耗 +1 SP 将出血伤害提升为 1/CL。",
                reqBase);
            if (iconBleedingAttack != null) Set(RaggedEdgesTalent, "m_Icon", iconBleedingAttack);

            RavenousWeaponTalent = MakeTalent(f, "EnhancementTalentRavenous", "饥饿之刃（结附）",
                "结附一件武器：使其获得恶毒附魔，或在攻击未命中时对目标造成 1d6 + 1d6/4 CL 无类型伤害。",
                reqBase);
            if (iconRavenousUnholy != null) Set(RavenousWeaponTalent, "m_Icon", iconRavenousUnholy);

            StaunchResistanceTalent = MakeTalent(f, "EnhancementTalentStaunch", "坚韧抗力（结附）",
                "结附一个生物，令其选定的一项豁免获得 +2 无类型加值，每 5 CL 再 +1（最多 +5）。",
                reqBase);
            if (iconStaunch != null) Set(StaunchResistanceTalent, "m_Icon", iconStaunch);

            DeadlyWeaponTalent = MakeTalent(f, "EnhancementTalentDeadlyWeapon", "致命武器（结附）",
                "你可以结附一件武器：若它尚未拥有锐锋（Keen）特殊武器能力，则赋予其该能力；此外，每拥有 3 个施法者等级，其重击确认检定获得 +1 加值（最低 0）。\n" +
                "或者，你也可以改变该武器的物理特性，使其能够穿透以下伤害减免类型之一：钝击、寒铁、穿刺、银或挥砍。",
                reqBase);
            if (iconDeadlyKeen != null) Set(DeadlyWeaponTalent, "m_Icon", iconDeadlyKeen);

            NormalizeTalent = MakeTalent(f, "EnhancementTalentNormalize", "常态化（结附）",
                "你可以结附一名生物的能力，使其在常态化的参数内运作，降低大成功或大失败的概率。从攻击检定、豁免检定、技能检定或其他 d20 检定中选择一项（每拥有 5 个施法者等级可额外再选一项）。\n" +
                "每当被结附的生物进行选定类型的 d20 检定时，改为掷出 2d10 并相加；两颗 d10 均掷出 1 时，视为自然 1。若同时受到双骰取高类效果影响，则掷出 4d10 并取最高的 2 颗相加。",
                reqBase);
            if (iconNormalize != null) Set(NormalizeTalent, "m_Icon", iconNormalize);

            var reqDeadly = new PrerequisiteFeature { name = "ReqEnhancementDeadlyWeapon", Group = Prerequisite.GroupType.All };
            Set(reqDeadly, "m_Feature", Ref<BlueprintFeatureReference>(DeadlyWeaponTalent));
            var reqCl5 = new PrerequisiteEnhancementCasterLevel { name = "ReqEnhancementCL5", Group = Prerequisite.GroupType.All, RequiredCL = 5 };
            ViciousAccuracyTalent = f.Feature("EnhancementTalentViciousAccuracy", "凶狠精准（结附）",
                "你可以结附一件武器，使其进行的所有攻击检定改为使用 d24 而非 d20。这不会改变该武器的重击威胁范围（掷出 21 或任何高于 20 的点数不会威胁重击）。",
                CopyData(reqBase), reqDeadly, reqCl5);
            ViciousAccuracyTalent.IsClassFeature = true;
            ViciousAccuracyTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconViciousAccuracy != null) Set(ViciousAccuracyTalent, "m_Icon", iconViciousAccuracy);

            SuperiorReflexesTalent = MakeTalent(f, "EnhancementTalentSuperiorReflexes", "卓越反射（结附）",
                "你可以结附生物，使其先攻检定获得 +1 加值，并允许其每轮额外进行 1 次借机攻击。此外，目标在措手不及时也能进行借机攻击。\n" +
                "施法者等级 5 级起，以及此后每 4 个等级，先攻加值额外 +1，每轮额外的借机攻击次数再 +1。",
                reqBase);
            if (iconSuperiorReflexes != null) Set(SuperiorReflexesTalent, "m_Icon", iconSuperiorReflexes);

            SupplyVigorTalent = MakeTalent(f, "EnhancementTalentSupplyVigor", "注入活力（结附）",
                "你可以结附生物，使其忽略某一项选定属性所承受的 2 点属性伤害、属性吸取或属性减值，并在持续时间内将后续受到的任何此类伤害或吸取降低该数值的一半（此减免不影响作为代价承受的属性伤害或吸取）。每拥有 7 个施法者等级，此数值再增加 2 点。\n" +
                "如果你拥有「强化肉体」或「强化精神」，则此天赋的增益将无需额外代价地自动提供给被这两个天赋强化的任意属性。",
                reqBase);
            if (iconSupplyVigor != null) Set(SupplyVigorTalent, "m_Icon", iconSupplyVigor);

            var reqEnergy = new PrerequisiteFeature { name = "ReqEnhancementEnergy", Group = Prerequisite.GroupType.All };
            Set(reqEnergy, "m_Feature", Ref<BlueprintFeatureReference>(EnergyEnhancementTalent));
            var reqAltCl5 = new PrerequisiteEnhancementCasterLevel { name = "ReqEnhancementAltEnergyCL5", Group = Prerequisite.GroupType.All, RequiredCL = 5 };
            AlternativeEnergyTalent = f.Feature("EnhancementTalentAlternativeEnergy", "替代能量",
                "使用「能量结附」强化武器时，你可以选择音波伤害。施法者等级 10 级时，你可以选择力场伤害。将这些选项视同「炽焰」特殊武器能力（命中额外造成 1d6 对应能量伤害），但改为分别造成音波或力场伤害（仍附加能量结附的 1/2 CL 额外伤害）。",
                CopyData(reqBase), reqEnergy, reqAltCl5);
            AlternativeEnergyTalent.IsClassFeature = true;
            AlternativeEnergyTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconEnergySonic != null) Set(AlternativeEnergyTalent, "m_Icon", iconEnergySonic);

            var reqDeep = new PrerequisiteFeature { name = "ReqEnhancementDeep", Group = Prerequisite.GroupType.All };
            Set(reqDeep, "m_Feature", Ref<BlueprintFeatureReference>(DeepTalent));
            var reqMental = new PrerequisiteFeature { name = "ReqEnhancementMental", Group = Prerequisite.GroupType.All };
            Set(reqMental, "m_Feature", Ref<BlueprintFeatureReference>(MentalTalent));
            var reqPhysical = new PrerequisiteFeature { name = "ReqEnhancementPhysical", Group = Prerequisite.GroupType.All };
            Set(reqPhysical, "m_Feature", Ref<BlueprintFeatureReference>(PhysicalTalent));
            var reqCl17 = new PrerequisiteEnhancementCasterLevel { name = "ReqEnhancementCL17", Group = Prerequisite.GroupType.All, RequiredCL = 17 };
            InherentEnhancementTalent = f.Feature("EnhancementTalentInherent", "固有结附（结附）",
                "使用「强化精神」或「强化肉体」为生物提供属性加值时，你可以额外消耗 1 点魔力点来暂时改变该生物的本质能力：该结附的加值类型变为无类型，但持续时间缩短至最高每施法者等级 1 轮。此无类型属性加值可与另一次正常施放的「强化精神」或「强化肉体」所提供的增强加值叠加。",
                CopyData(reqBase), reqDeep, reqMental, reqPhysical, reqCl17);
            InherentEnhancementTalent.IsClassFeature = true;
            InherentEnhancementTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconInt != null) Set(InherentEnhancementTalent, "m_Icon", iconInt);

            // 4. Parent ability & variants
            var variantsComp = new AbilityVariants { name = "EnhanceAbilityVariants" };
            EnhanceParent = f.Ability("EnhanceParentAbility", "结附", BaseDesc,
                AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Close,
                variantsComp,
                new SpellComponent { name = "EnhanceParentSpellSchool", School = SpellSchool.Transmutation },
                new SphereAbilityComponent { name = "EnhanceParentSphereComp", SphereId = SphereIds.Enhancement });
            EnhanceParent.CanTargetSelf = true;
            EnhanceParent.CanTargetFriends = true;
            EnhanceParent.CanTargetEnemies = true;
            EnhanceParent.CanTargetPoint = false;
            EnhanceParent.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            EnhanceParent.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            EnhanceParent.SpellResistance = true;
            EnhanceParent.AvailableMetamagic = SphereDestruction.SphereAvailableMetamagic;
            if (iconWeapon != null) Set(EnhanceParent, "m_Icon", iconWeapon);

            VariantEquipMain = MakeEnhanceVariant(f, "EnhanceVariantEquipMain", "结附：强化主手武器",
                "强化目标主手武器，提供 +1（每 5 CL +1，上限 +5；高等附魔 +1）增强加值。专注维持，不消耗魔力点。",
                iconWeapon, OptEquipMain, null, isCustomSlot: false, slotIndex: -1);
            VariantEquipOff = MakeEnhanceVariant(f, "EnhanceVariantEquipOff", "结附：强化副手武器",
                "强化目标副手武器，提供 +1（每 5 CL +1，上限 +5；高等附魔 +1）增强加值。专注维持，不消耗魔力点。",
                iconWeapon, OptEquipOff, null, isCustomSlot: false, slotIndex: -1);
            VariantEquipArmor = MakeEnhanceVariant(f, "EnhanceVariantEquipArmor", "结附：强化盔甲",
                "强化目标盔甲，提供 +1（每 5 CL +1，上限 +5；高等附魔 +1）增强加值。专注维持，不消耗魔力点。",
                iconArmor, OptEquipArmor, null, isCustomSlot: false, slotIndex: -1);
            VariantEquipShield = MakeEnhanceVariant(f, "EnhanceVariantEquipShield", "结附：强化盾牌",
                "强化目标盾牌，提供 +1（每 5 CL +1，上限 +5；高等附魔 +1）增强加值。专注维持，不消耗魔力点。",
                iconArmor, OptEquipShield, null, isCustomSlot: false, slotIndex: -1);
            var naturalDefense = MakeEnhanceVariant(f, "EnhanceVariantNaturalDefense", "结附：强化天生防御",
                "使天生防御获得与强化盔甲等量的增强加值，无需穿戴盔甲。",
                iconArmor, OptNaturalDefense, NaturalEnhancementTalent, isCustomSlot: false, slotIndex: -1);

            VariantMoveFast = MakeEnhanceVariant(f, "EnhanceVariantMoveFast", "结附：变速（加速）",
                "令目标移动速度获得 +10 尺（5 CL 起每 5 CL +10 尺，上限 +50 尺）及灵巧/运动 +2（每 5 CL +2，上限 +10）增强加值。",
                iconFast, OptMoveFast, AlterMovementTalent, isCustomSlot: false, slotIndex: -1);
            VariantMoveSlow = MakeEnhanceVariant(f, "EnhanceVariantMoveSlow", "结附：变速（减速）",
                "令目标移动速度减半（最低 5 尺），进行五尺快步时须通过灵巧检定对抗你的 MSD 否则引发借机攻击。",
                iconSlow, OptMoveSlow, AlterMovementTalent, isCustomSlot: false, slotIndex: -1);

            VariantMentalInt = MakeEnhanceVariant(f, "EnhanceVariantMentalInt", "结附：强化智力",
                "令目标智力获得 +2（每 7 CL 额外 +2）增强加值。",
                iconInt, OptMentalInt, MentalTalent, isCustomSlot: false, slotIndex: -1);
            VariantMentalWis = MakeEnhanceVariant(f, "EnhanceVariantMentalWis", "结附：强化感知",
                "令目标感知获得 +2（每 7 CL 额外 +2）增强加值。",
                iconWis, OptMentalWis, MentalTalent, isCustomSlot: false, slotIndex: -1);
            VariantMentalCha = MakeEnhanceVariant(f, "EnhanceVariantMentalCha", "结附：强化魅力",
                "令目标魅力获得 +2（每 7 CL 额外 +2）增强加值。",
                iconCha, OptMentalCha, MentalTalent, isCustomSlot: false, slotIndex: -1);

            VariantPhysStr = MakeEnhanceVariant(f, "EnhanceVariantPhysStr", "结附：强化力量",
                "令目标力量获得 +2（每 7 CL 额外 +2）增强加值。",
                iconStr, OptPhysStr, PhysicalTalent, isCustomSlot: false, slotIndex: -1);
            VariantPhysDex = MakeEnhanceVariant(f, "EnhanceVariantPhysDex", "结附：强化敏捷",
                "令目标敏捷获得 +2（每 7 CL 额外 +2）增强加值。",
                iconDex, OptPhysDex, PhysicalTalent, isCustomSlot: false, slotIndex: -1);
            VariantPhysCon = MakeEnhanceVariant(f, "EnhanceVariantPhysCon", "结附：强化体质",
                "令目标体质获得 +2（每 7 CL 额外 +2）增强加值。",
                iconCon, OptPhysCon, PhysicalTalent, isCustomSlot: false, slotIndex: -1);

            var allVariants = new[]
            {
                VariantEquipMain, VariantEquipOff, VariantEquipArmor, VariantEquipShield,
                naturalDefense,
                VariantMoveFast, VariantMoveSlow,
                VariantMentalInt, VariantMentalWis, VariantMentalCha,
                VariantPhysStr, VariantPhysDex, VariantPhysCon
            };
            Set(variantsComp, "m_Variants", allVariants.Select(Ref<BlueprintAbilityReference>).ToArray());
            foreach (var v in allVariants)
                Set(v, "m_Parent", Ref<BlueprintAbilityReference>(EnhanceParent));

            // 5. Custom spellbook slots (for Workbench custom Enhance recipes)
            CustomSlots = new BlueprintAbility[CustomSlotsCount];
            MassCustomSlots = new BlueprintAbility[CustomSlotsCount];
            for (int i = 0; i < CustomSlotsCount; i++)
            {
                CustomSlots[i] = MakeEnhanceVariant(f, "EnhanceCustomSlot" + i,
                    $"自定义结附 #{i + 1}", BaseDesc, iconWeapon, OptEquipMain, null, isCustomSlot: true, slotIndex: i, isMassSlot: false);
                MassCustomSlots[i] = MakeEnhanceVariant(f, "EnhanceMassCustomSlot" + i,
                    $"自定义群体结附 #{i + 1}", BaseDesc, iconWeapon, OptEquipMain, null, isCustomSlot: true, slotIndex: i, isMassSlot: true);
            }

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            EnsureTalentEntriesRegistered();
            SpheresCore.SyncTalentSelections();
        }

        private static BlueprintBuff CreateEnhanceBuff(PsychicAssets f, string token, string name, string desc, Sprite icon, bool isDebuff)
        {
            var buff = f.Buff(token, name, desc, new SphereEnhancementBuffComponent { name = token + "Comp" });
            buff.Stacking = StackingType.Stack;
            Set(buff, "m_Flags", Enum.ToObject(
                typeof(BlueprintBuff).GetNestedType("Flags", BindingFlags.NonPublic),
                isDebuff ? 0x40 : 0)); // Harmful for debuff
            if (icon != null) Set(buff, "m_Icon", icon);
            return buff;
        }

        private static BlueprintFeature MakeTalent(PsychicAssets f, string token, string name, string desc, Prerequisite req)
        {
            var feat = f.Feature(token, name, desc, CopyData(req));
            feat.IsClassFeature = true;
            feat.Groups = new[] { FeatureGroup.Feat };
            return feat;
        }

        private static BlueprintAbility MakeEnhanceVariant(
            PsychicAssets f,
            string token,
            string name,
            string desc,
            Sprite icon,
            string effectId,
            BlueprintFeature requiredFeature,
            bool isCustomSlot,
            int slotIndex,
            bool isMassSlot = false)
        {
            var resLogic = new SpheresEnhancementResourceLogic { name = token + "ResLogic", FallbackEffectId = effectId };
            Set(resLogic, "m_RequiredResource", Ref<BlueprintAbilityResourceReference>(SpheresCore.SpellPoolResource));
            Set(resLogic, "m_IsSpendResource", true);

            var comps = new List<BlueprintComponent>
            {
                new SpellComponent { name = token + "SpellSchool", School = SpellSchool.Transmutation },
                new SphereAbilityComponent
                {
                    name = token + "SphereComp",
                    SphereId = SphereIds.Enhancement,
                    IsDestructiveBlast = false,
                    IsCustomRegisteredSlot = isCustomSlot,
                    SlotShapeId = isMassSlot ? "EnhanceMass" : "Enhance",
                    SlotIndex = slotIndex
                },
                resLogic,
                Run(new ContextActionSphereEnhance { name = token + "Action", FallbackEffectId = effectId })
            };

            if (isMassSlot)
            {
                var targetsAround = new AbilityTargetsAround { name = token + "TargetsAround" };
                Set(targetsAround, "m_Radius", new Feet(30));
                SetEnum(targetsAround, "m_TargetType", "Any");
                Set(targetsAround, "m_IncludeDead", false);
                comps.Add(targetsAround);
            }

            if (!isCustomSlot && requiredFeature != null)
            {
                comps.Add(new EnhancementOptionVisibility
                {
                    name = token + "Visibility",
                    RequiredFeature = Ref<BlueprintFeatureReference>(requiredFeature)
                });
            }

            var ab = f.Ability(token, name, desc, AbilityType.Spell, UnitCommand.CommandType.Standard,
                isMassSlot ? AbilityRange.Personal : AbilityRange.Close, comps.ToArray());
            ab.CanTargetSelf = true;
            ab.CanTargetFriends = !isMassSlot;
            ab.CanTargetEnemies = !isMassSlot;
            ab.CanTargetPoint = false;
            ab.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            ab.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            ab.SpellResistance = true;
            ab.AvailableMetamagic = SphereDestruction.SphereAvailableMetamagic;
            if (icon != null) Set(ab, "m_Icon", icon);
            return ab;
        }

        private static void EnsureTalentEntriesRegistered()
        {
            bool HasBase(UnitDescriptor u) => u != null && BaseFeature != null && u.HasFact(BaseFeature);
            void Add(string token, string name, string desc, Func<BlueprintFeature> get, Func<UnitDescriptor, bool> req)
                => SphereTalentRegistry.Register(new SphereTalentEntry(token, SphereIds.Enhancement, name, desc, get, req));

            Add("EnhancementSphereFeature", "附魔魔域（基础）",
                "解锁附魔魔域与结附（强化装备）能力。", () => BaseFeature, u => u != null && !HasBase(u));
            Add("EnhancementTalentMass", "群体附魔",
                "额外消耗 1 SP，令结附变为以自身为中心的范围效果（范围为结附的施法距离，受法术及远等修正影响），可选仅敌人、仅盟友或不分敌我。", () => MassTalent, HasBase);
            Add("EnhancementTalentGreater", "高等附魔",
                "强化装备加值 +1（上限 +6），免专注持续时间提升为 10 分钟/CL（配合深度附魔为 1 小时/CL）。", () => GreaterTalent, HasBase);
            Add("EnhancementTalentDual", "双重附魔",
                "额外消耗 1 SP，在同一次结附中同时选择两个不同的结附效果。", () => DualTalent, HasBase);
            Add("EnhancementTalentDeep", "深度附魔",
                "免专注持续时间提升为 10 分钟/CL；停止专注后效果额外持续 2 轮；并可免专注直接持续 2 轮。", () => DeepTalent, HasBase);
            Add("EnhancementTalentAlterMovement", "变速结附（结附）",
                "解锁加速（移速/灵巧/运动增强）与减速（移速减半，5尺快步须灵巧对抗 MSD）结附。", () => AlterMovementTalent, HasBase);
            Add("EnhancementTalentMental", "强化精神（结附）",
                "解锁智力、感知与魅力属性增强结附（+2 + 2/7 CL）。", () => MentalTalent, HasBase);
            Add("EnhancementTalentPhysical", "强化肉体（结附）",
                "解锁力量、敏捷与体质属性增强结附（+2 + 2/7 CL）。", () => PhysicalTalent, HasBase);
            Add("EnhancementTalentRanged", "增距附魔（可学 2 次）",
                "将结附施法距离提升 1 档（近距→中距→远距），最多可学 2 次。", () => RangedEnhancementTalent, HasBase);
            Add("EnhancementTalentNatural", "肉体附魔",
                "武器结附同时作用于全部天生武器及徒手打击。强化装备新增「天生防御」。", () => NaturalEnhancementTalent, HasBase);
            Add("EnhancementTalentEnergy", "能量结附（结附）",
                "赋予武器烈酸/炽焰/寒霜/震电附魔，并额外造成 1/2 CL 对应能量伤害。", () => EnergyEnhancementTalent, HasBase);
            Add("EnhancementTalentCripple", "致残（结附）",
                "令目标所有 d20 检定（攻击、豁免、属性与技能检定）受到 -1 - 1/5 CL 减值。", () => CrippleTalent, HasBase);
            Add("EnhancementTalentFocus", "馈送心神（结附）",
                "令目标选定的一项技能获得 +5 + 1/4 CL 增强加值。", () => EnhanceFocusTalent, HasBase);
            Add("EnhancementTalentRaggedEdges", "锋利边缘（结附）",
                "武器命中造成 1/2 CL（最低 1）出血伤害；+1 SP 可提升为 1/CL。", () => RaggedEdgesTalent, HasBase);
            Add("EnhancementTalentRavenous", "饥饿之刃（结附）",
                "武器获得恶毒附魔，或攻击未命中时造成 1d6 + 1d6/4 CL 无类型伤害。", () => RavenousWeaponTalent, HasBase);
            Add("EnhancementTalentStaunch", "坚韧抗力（结附）",
                "令目标选定的一项豁免获得 +2 + 1/5 CL（上限 +5）无类型加值。", () => StaunchResistanceTalent, HasBase);
            Add("EnhancementTalentDeadlyWeapon", "致命武器（结附）",
                "赋予武器锐锋与 +1/3 CL 重击确认加值，或使其穿透钝击/寒铁/穿刺/银/挥砍伤害减免。", () => DeadlyWeaponTalent, HasBase);
            Add("EnhancementTalentNormalize", "常态化（结附）",
                "选定攻击/豁免/技能/其他 d20 检定（每 5 CL 多选一项），改掷 2d10 相加（双 1 视为自然 1；有双骰取高时掷 4d10 取高 2）。", () => NormalizeTalent, HasBase);
            Add("EnhancementTalentViciousAccuracy", "凶狠精准（结附）",
                "需致命武器与 CL 5。武器攻击检定改用 d24（21~24 不触发重击威胁）。", () => ViciousAccuracyTalent,
                u => HasBase(u) && DeadlyWeaponTalent != null && u.HasFact(DeadlyWeaponTalent) && SpheresRules.GetSphereCasterLevel(u, SphereIds.Enhancement) >= 5);
            Add("EnhancementTalentSuperiorReflexes", "卓越反射（结附）",
                "先攻与每轮额外借机攻击 +1（5 CL 起每 4 CL 再 +1），并可在措手不及时进行借机攻击。", () => SuperiorReflexesTalent, HasBase);
            Add("EnhancementTalentSupplyVigor", "注入活力（结附）",
                "忽略选定属性 2 + 2/7 CL 点伤害/吸取/减值，并减免一半后续此类伤害/吸取；自动作用于强化肉体/强化精神强化的属性。", () => SupplyVigorTalent, HasBase);
            Add("EnhancementTalentAlternativeEnergy", "替代能量",
                "需能量结附与 CL 5。解锁能量结附音波（CL 5）与力场（CL 10）选项，造成 1d6 + 1/2 CL 对应伤害。", () => AlternativeEnergyTalent,
                u => HasBase(u) && EnergyEnhancementTalent != null && u.HasFact(EnergyEnhancementTalent) && SpheresRules.GetSphereCasterLevel(u, SphereIds.Enhancement) >= 5);
            Add("EnhancementTalentInherent", "固有结附（结附）",
                "需深度附魔、强化精神、强化肉体与 CL 17。强化精神/肉体可额外消耗 1 SP 变为无类型加值（持续 1 轮/CL），可与增强加值叠加。", () => InherentEnhancementTalent,
                u => HasBase(u) && DeepTalent != null && u.HasFact(DeepTalent)
                     && MentalTalent != null && u.HasFact(MentalTalent)
                     && PhysicalTalent != null && u.HasFact(PhysicalTalent)
                     && SpheresRules.GetSphereCasterLevel(u, SphereIds.Enhancement) >= 17);
        }

        internal static BlueprintAbility GetCustomSlotBlueprint(int slotIndex)
        {
            if (CustomSlots == null || slotIndex < 0 || slotIndex >= CustomSlots.Length) return null;
            return CustomSlots[slotIndex];
        }

        internal static BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex)
        {
            var arr = templateKey == "EnhanceMass" ? MassCustomSlots : CustomSlots;
            if (arr == null || slotIndex < 0 || slotIndex >= arr.Length) return null;
            return arr[slotIndex];
        }
    }
}
