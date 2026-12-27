// Creation Sphere (创造魔域) — Create-focused implementation:
// - Base ability: Create (近距, 标准动作, 1 SP, 专注维持最长 1 分钟/CL; +1 SP 免专注 1 分钟/CL)
// - Three sub-options:
//   1. Create: Temporary Equipment (临时装备, 支持单次多件, 以中型为基准折算体积)
//   2. Create: Temporary Ammo (临时弹药, 非投掷远程武器, 次数 = 体积上限可造微型物体数)
//   3. Create: Falling Object / Weapon (坠落造物, 含坠落物体与坠落武器)
// - Follows docs/CreationSphere.Design.zh-CN.md
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Shields;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Enums;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Components;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereCreation
    {
        internal const string ModuleName = "Spheres of Power: Creation Sphere";
        internal const int CustomSlotsCount = 4;

        // Template keys
        internal const string TemplateEquip = "CreateEquip";
        internal const string TemplateAmmo = "CreateAmmo";
        internal const string TemplateDropObject = "CreateDropObject";
        internal const string TemplateDropWeapon = "CreateDropWeapon";
        internal const string TemplateGas = "CreateGas";
        internal const string TemplateAcidSplash = "CreateAcidSplash";
        internal const string TemplatePlasmaCurrent = "CreatePlasmaCurrent";
        internal const string TemplateAlterDestroy = "AlterDestroy";
        internal const string TemplateAlterRepair = "AlterRepair";
        internal const string TemplateAlterMaterial = "AlterMaterial";
        internal const string TemplateAlterForge = "AlterForge";
        internal const string TemplateAlterBurst = "AlterBurst";
        internal const string TemplateAlterSize = "AlterSize";
        internal const string TemplateAlterMaterialBody = "AlterMaterialBody";

        internal static readonly string[] AllTemplates =
        {
            TemplateEquip, TemplateAmmo, TemplateDropObject, TemplateDropWeapon, TemplateGas, TemplateAcidSplash, TemplatePlasmaCurrent,
            TemplateAlterDestroy, TemplateAlterRepair, TemplateAlterMaterial, TemplateAlterForge, TemplateAlterBurst, TemplateAlterSize,
            TemplateAlterMaterialBody
        };

        internal static readonly int[] AcidPoolRadiusTiers = { 5, 10 };
        internal static readonly int[] AlterBurstRadiusTiers = { 10, 20 };
        internal const string ConstructTypeGuid = "fd389783027d63343b4a5634bd81645f";
        internal const string UndeadTypeGuid = "734a29b693e9ec346ba2951b27987e33";
        internal const string ElementalSubtypeGuid = "198fd8924dabcb5478d0f78bd453c586";

        // Gas type IDs (Gaseous Generation)
        internal const string GasSmoke = "Smoke";
        internal const string GasPoison = "Poison";
        internal const string GasFlammable = "Flammable";
        internal const string GasAcid = "Acid";

        internal static readonly string[] AllGasTypes =
        {
            GasSmoke, GasPoison, GasFlammable, GasAcid
        };

        internal static readonly int[] GasRadiusTiers = { 5, 10, 15, 20, 25 };

        // Material IDs
        internal const string MatWood = "Wood";
        internal const string MatStone = "Stone";
        internal const string MatMetal = "Metal";
        internal const string MatSilver = "Silver";
        internal const string MatColdIron = "ColdIron";
        internal const string MatMithral = "Mithral";
        internal const string MatForce = "Force";
        internal const string MatAdamantine = "Adamantine";
        internal const string MatAbysium = "Abysium";
        internal const string MatDjezet = "Djezet";
        internal const string MatInubrix = "Inubrix";
        internal const string MatNoqual = "Noqual";
        internal const string MatOrichalcum = "Orichalcum";
        internal const string MatSiccatiteHot = "SiccatiteHot";
        internal const string MatSiccatiteCold = "SiccatiteCold";

        internal static readonly string[] AllMaterials =
        {
            MatWood, MatStone, MatMetal, MatSilver, MatColdIron, MatMithral, MatForce, MatAdamantine,
            MatAbysium, MatDjezet, MatInubrix, MatNoqual, MatOrichalcum, MatSiccatiteHot, MatSiccatiteCold
        };

        // Verified native donor GUIDs
        internal const string RockThrowProjectileId = "0b84cce27ec7b2346935f1359882d74d";       // RockThrow00
        internal const string RockThrowUpProjectileId = "c2d7b322ede73d64ebfe018205b5b59b";     // RockThrow00_Up
        internal const string HalberdProjectileId = "c8559cabbf082234e80ad8e046bfa1a1";         // HandOfTheApprenticeProjectile
        internal const string StandardDartId = "a20308f698383b744bb459847333d64b";              // StandardDart (donor for DropObjectWeapon)
        internal const string DartWeaponTypeId = "f415ae950523a7843a74d7780dd551af";            // Dart BlueprintWeaponType
        internal const string ColdIronEnchantId = "e5990dc76d2a613409916071c898eee8";
        internal const string SilverEnchantId = "0ae8fc9f2e255584faf4d14835224875";
        internal const string AdamantineEnchantId = "ab39e7d59dd12f4429ffef5dca88dc7b";
        internal const string GhostTouchWeaponEnchantId = "47857e1a5a3ec1a46adf6491b1423b4f";

        // Icon donors (verified native spells/abilities)
        private const string StoneCallIconId = "5181c2ed0190fc34b8a1162783af5bf4";
        private const string MagicWeaponGreaterIconId = "0f92caa35619f234298d95a4b6dda90d";
        private const string RainOfHalberdsIconId = "a759d339d98572a42a0c6e1dcc33453d";
        private const string ArrowIconId = "9a46dfd390f943647ab4395fc997936d"; // AcidArrow

        // Verified native armor/shield donors for temporary equipment (from blueprints.zip)
        internal const string NativePaddedArmorId = "598540b85673d984a8d45effcadda93f";
        internal const string NativeLeatherArmorId = "9f76e9a3353e914479c5ddb4b4a82fb4";
        internal const string NativeStuddedArmorId = "afbe88d27a0eb544583e00fa78ffb2c7";
        internal const string NativeHideArmorId = "385be51e5706a55418384f70d8341371";
        internal const string NativeHaramakiArmorId = "9e27c61d6eac09e4ba98980e6df3645c";
        internal const string NativeChainshirtId = "c65f6fc979d5556489b20e478189cbdd";
        internal const string NativeChainmailId = "02e9f83be5d1c5d4e927b5c44ed34840";
        internal const string NativeScalemailId = "d7963e1fcf260c148877afd3252dbc91";
        internal const string NativeBreastplateId = "9809987cc12d94545a64ff20e6fdb216";
        internal const string NativeBandedArmorId = "1638fa11f5af1814191cf6c05cdcf2b6";
        internal const string NativeHalfplateId = "ed6bbd7ecd050c04690fe11d4c3b3f7d";
        internal const string NativeFullplateId = "559b0b6f194656c428c403a000ceee78";

        internal const string NativeBucklerId = "78aef04821150bd479314bc974ea73e2";
        internal const string NativeLightShieldId = "a85d51d0fb905f940b951eec60388bac";
        internal const string NativeHeavyShieldId = "f4cef3ba1a15b0f4fa7fd66b602ff32b";
        internal const string NativeTowerShieldId = "6a1a429f023e5134fb16a4962cb79257";

        // Verified native armor material enchantments
        internal const string MithralArmorEnchantId = "7b95a819181574a4799d93939aa99aff";
        internal const string AdamantineArmorLightEnchantId = "5faa3aaee432ac444b101de2b7b0faf7";
        internal const string AdamantineArmorMediumEnchantId = "aa25531ab5bb58941945662aa47b73e7";
        internal const string AdamantineArmorHeavyEnchantId = "933456ff83c454146a8bf434e39b1f93";
        internal const string NauseatedBuffId = "956331dba5125ef48afe41875a00ca0e";
        internal const string MindFogVisualAssetId = "597682efc0419a142a3174fd6bb408f7";
        internal const string AcidFogVisualAssetId = "9b925e994ccece64c94087c4050866a9";
        internal const string ChainLightningId = "645558d63604747428d55f0dd3a4cb58";
        internal const string ElecRayId = "96ca3143601d6b242802655336620d91";

        // Features
        internal static BlueprintFeature BaseFeature { get; private set; }
        internal static BlueprintFeature LargerCreationTalent { get; private set; }
        internal static BlueprintFeature LengthenedCreationTalent { get; private set; }
        internal static BlueprintFeature DistantCreationTalent { get; private set; }
        internal static BlueprintFeature ExpandedMaterialsTalent { get; private set; }
        internal static BlueprintFeature ForceObjectTalent { get; private set; }
        internal static BlueprintFeature MythicalMaterialTalent { get; private set; }
        internal static BlueprintFeature CreatedMomentumTalent { get; private set; }
        internal static BlueprintFeature DividedCreationTalent { get; private set; }
        internal static BlueprintFeature AcidicCreationTalent { get; private set; }
        internal static BlueprintFeature PlasmaProductionTalent { get; private set; }
        internal static BlueprintFeature GaseousGenerationTalent { get; private set; }
        internal static BlueprintFeature PotentAlterationTalent { get; private set; }
        internal static BlueprintFeature ChangeMaterialTalent { get; private set; }
        internal static BlueprintFeature ForgeTalent { get; private set; }
        internal static BlueprintFeature AlteringBurstTalent { get; private set; }
        internal static BlueprintFeature MagnifyMinimizeTalent { get; private set; }
        internal static BlueprintFeature FleshcraftTalent { get; private set; }
        internal static BlueprintFeature MaterialBodyTalent { get; private set; }
        internal static BlueprintFeature PrecisionBombardmentFeat { get; private set; }

        // Abilities
        internal static BlueprintAbility CreateParent { get; private set; }
        internal static BlueprintAbility VariantEquip { get; private set; }
        internal static BlueprintAbility VariantAmmo { get; private set; }
        internal static BlueprintAbility VariantDropObject { get; private set; }
        internal static BlueprintAbility VariantDropWeapon { get; private set; }
        internal static BlueprintAbility VariantGas { get; private set; }
        internal static BlueprintAbility VariantAcidSplash { get; private set; }
        internal static BlueprintAbility VariantPlasmaCurrent { get; private set; }
        internal static BlueprintAbility VariantAlterDestroy { get; private set; }
        internal static BlueprintAbility VariantAlterRepair { get; private set; }
        internal static BlueprintAbility VariantAlterMaterial { get; private set; }
        internal static BlueprintAbility VariantAlterForge { get; private set; }
        internal static BlueprintAbility VariantAlterBurst { get; private set; }
        internal static BlueprintAbility VariantAlterSize { get; private set; }
        internal static BlueprintAbility VariantAlterMaterialBody { get; private set; }

        // Custom spellbook slots per template
        private static readonly Dictionary<string, BlueprintAbility[]> CustomSlots = new Dictionary<string, BlueprintAbility[]>();

        // Buffs
        internal static BlueprintBuff TempEquipmentBuff { get; private set; }
        internal static BlueprintBuff TempAmmoBuff { get; private set; }
        internal static BlueprintBuff GasFogBuff { get; private set; }
        internal static BlueprintBuff GasCondensedBuff { get; private set; }
        internal static BlueprintBuff GasFlammableTagBuff { get; private set; }
        internal static BlueprintBuff AcidSplashBuff { get; private set; }
        internal static BlueprintBuff AlterMaterialBuff { get; private set; }
        internal static BlueprintBuff AlterForgeBuff { get; private set; }
        internal static BlueprintBuff AlterBurstTerrainBuff { get; private set; }
        internal static BlueprintBuff AlterSizeBuff { get; private set; }
        internal static BlueprintBuff AlterForgeBlindBuff { get; private set; }
        internal static BlueprintBuff AlterMaterialBodyBuff { get; private set; }
        internal static BlueprintBuff AbysiumSickenedBuff { get; private set; }
        internal static BlueprintBuff NauseatedBuff { get; private set; }
        internal static BlueprintFeature ConstructTypeFeature { get; private set; }
        internal static BlueprintFeature UndeadTypeFeature { get; private set; }
        internal static BlueprintFeature ElementalSubtypeFeature { get; private set; }

        // Gas area effect blueprints keyed by radius in feet
        internal static readonly Dictionary<int, BlueprintAbilityAreaEffect> GasAreas = new Dictionary<int, BlueprintAbilityAreaEffect>();

        // Acid pool area effect blueprints keyed by radius in feet (5, 10 ft)
        internal static readonly Dictionary<int, BlueprintAbilityAreaEffect> AcidPoolAreas = new Dictionary<int, BlueprintAbilityAreaEffect>();

        // Alter burst (ground spikes) area effect blueprints keyed by radius in feet (10, 20 ft)
        internal static readonly Dictionary<int, BlueprintAbilityAreaEffect> AlterBurstAreas = new Dictionary<int, BlueprintAbilityAreaEffect>();

        // Cached enchantments & projectiles
        internal static BlueprintWeaponEnchantment ColdIronEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment SilverEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment AdamantineEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment GhostTouchWeaponEnchant { get; private set; }
        internal static BlueprintArmorEnchantment MithralArmorEnchant { get; private set; }
        internal static BlueprintArmorEnchantment AdamantineArmorLightEnchant { get; private set; }
        internal static BlueprintArmorEnchantment AdamantineArmorMediumEnchant { get; private set; }
        internal static BlueprintArmorEnchantment AdamantineArmorHeavyEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment AbysiumWeaponEnchant { get; private set; }
        internal static BlueprintArmorEnchantment AbysiumArmorEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment InubrixWeaponEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment NoqualWeaponEnchant { get; private set; }
        internal static BlueprintArmorEnchantment NoqualArmorEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment OrichalcumWeaponEnchant { get; private set; }
        internal static BlueprintArmorEnchantment OrichalcumArmorEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment SiccatiteHotWeaponEnchant { get; private set; }
        internal static BlueprintArmorEnchantment SiccatiteHotArmorEnchant { get; private set; }
        internal static BlueprintWeaponEnchantment SiccatiteColdWeaponEnchant { get; private set; }
        internal static BlueprintArmorEnchantment SiccatiteColdArmorEnchant { get; private set; }
        internal static BlueprintProjectile RockProjectile { get; private set; }
        internal static BlueprintProjectile HalberdProjectile { get; private set; }
        internal static BlueprintProjectile ChainLightningFirstProjectile { get; private set; }
        internal static BlueprintProjectile ChainLightningJumpProjectile { get; private set; }
        internal static BlueprintItemWeapon DropObjectWeapon { get; private set; }

        // Icons
        private static Sprite iconBase;
        private static Sprite iconEquip;
        private static Sprite iconAmmo;
        private static Sprite iconDropObject;
        private static Sprite iconDropWeapon;
        private static Sprite iconElec;

        private const string BaseDesc =
            "你可以凭空构筑实体物质，将其化作临时装备、远程弹药，或直接砸向敌人。\n" +
            "当你获得创造魔域时，你获得「创造」。\n" +
            "以一个标准动作并消耗 1 点魔力点，你可以在近距（25 尺 + 5 尺/2CL）内创造非魔法物体。默认情况下，创造出的物体仅由植物性材料（木材、麻布或皮革类基础材质）构成，且在你维持专注期间存在（最长 1 分钟/CL）；额外消耗 1 点魔力点可使其在无需专注的情况下持续 1 分钟/CL（拥有「延长创造」时为 1 小时/CL）。\n" +
            "你单次可创造的物体体积上限取决于你的施法者等级：每 1 个施法者等级等效于 1 个小型物体（1 中型 = 2 小型 = 4 超小型 = 8 微型；拥有「扩大创造」时可额外消耗 1 点魔力点使上限翻倍）。\n" +
            "获得创造时，你可以选择以下用途：「临时装备」、「临时弹药」或「坠落造物（坠落物体/坠落武器）」。可在魔域工作台（法术书界面按钮或 P 键）中组合材质、增幅与持续时间选项，并登录至法术书（0~10 环）。";

        internal static void Register(BlueprintsCache cache)
        {
            SphereWorkbenchRegistry.RegisterProvider(new CreationWorkbenchProvider());

            // Cache-hit reload branch
            if (cache.Load(Id("CreationSphereFeature")) is BlueprintFeature existingBase)
            {
                BaseFeature = existingBase;
                LargerCreationTalent = cache.Load(Id("CreationTalentLarger")) as BlueprintFeature;
                LengthenedCreationTalent = cache.Load(Id("CreationTalentLengthened")) as BlueprintFeature;
                DistantCreationTalent = cache.Load(Id("CreationTalentDistant")) as BlueprintFeature;
                ExpandedMaterialsTalent = cache.Load(Id("CreationTalentExpandedMaterials")) as BlueprintFeature;
                ForceObjectTalent = cache.Load(Id("CreationTalentForceObject")) as BlueprintFeature;
                MythicalMaterialTalent = cache.Load(Id("CreationTalentMythicalMaterial")) as BlueprintFeature;
                CreatedMomentumTalent = cache.Load(Id("CreationTalentCreatedMomentum")) as BlueprintFeature;
                DividedCreationTalent = cache.Load(Id("CreationTalentDivided")) as BlueprintFeature;
                AcidicCreationTalent = cache.Load(Id("CreationTalentAcidic")) as BlueprintFeature;
                PlasmaProductionTalent = cache.Load(Id("CreationTalentPlasma")) as BlueprintFeature;
                GaseousGenerationTalent = cache.Load(Id("CreationTalentGaseous")) as BlueprintFeature;
                PotentAlterationTalent = cache.Load(Id("CreationTalentPotentAlteration")) as BlueprintFeature;
                ChangeMaterialTalent = cache.Load(Id("CreationTalentChangeMaterial")) as BlueprintFeature;
                ForgeTalent = cache.Load(Id("CreationTalentForge")) as BlueprintFeature;
                AlteringBurstTalent = cache.Load(Id("CreationTalentAlteringBurst")) as BlueprintFeature;
                MagnifyMinimizeTalent = cache.Load(Id("CreationTalentMagnifyMinimize")) as BlueprintFeature;
                FleshcraftTalent = cache.Load(Id("CreationTalentFleshcraft")) as BlueprintFeature;
                MaterialBodyTalent = cache.Load(Id("CreationTalentMaterialBody")) as BlueprintFeature;
                PrecisionBombardmentFeat = cache.Load(Id("CreationFeatPrecisionBombardment")) as BlueprintFeature;

                CreateParent = cache.Load(Id("CreateParentAbility")) as BlueprintAbility;
                VariantEquip = cache.Load(Id("CreateVariantEquip")) as BlueprintAbility;
                VariantAmmo = cache.Load(Id("CreateVariantAmmo")) as BlueprintAbility;
                VariantDropObject = cache.Load(Id("CreateVariantDropObject")) as BlueprintAbility;
                VariantDropWeapon = cache.Load(Id("CreateVariantDropWeapon")) as BlueprintAbility;
                VariantGas = cache.Load(Id("CreateVariantGas")) as BlueprintAbility;
                VariantAcidSplash = cache.Load(Id("CreateVariantAcidSplash")) as BlueprintAbility;
                VariantPlasmaCurrent = cache.Load(Id("CreateVariantPlasmaCurrent")) as BlueprintAbility;
                VariantAlterDestroy = cache.Load(Id("AlterVariantDestroy")) as BlueprintAbility;
                VariantAlterRepair = cache.Load(Id("AlterVariantRepair")) as BlueprintAbility;
                VariantAlterMaterial = cache.Load(Id("AlterVariantMaterial")) as BlueprintAbility;
                VariantAlterForge = cache.Load(Id("AlterVariantForge")) as BlueprintAbility;
                VariantAlterBurst = cache.Load(Id("AlterVariantBurst")) as BlueprintAbility;
                VariantAlterSize = cache.Load(Id("AlterVariantSize")) as BlueprintAbility;
                VariantAlterMaterialBody = cache.Load(Id("AlterVariantMaterialBody")) as BlueprintAbility;

                TempEquipmentBuff = cache.Load(Id("CreationTempEquipmentBuff")) as BlueprintBuff;
                TempAmmoBuff = cache.Load(Id("CreationTempAmmoBuff")) as BlueprintBuff;
                GasFogBuff = cache.Load(Id("CreationGasFogBuff")) as BlueprintBuff;
                GasCondensedBuff = cache.Load(Id("CreationGasCondensedBuff")) as BlueprintBuff;
                GasFlammableTagBuff = cache.Load(Id("CreationGasFlammableTagBuff")) as BlueprintBuff;
                AcidSplashBuff = cache.Load(Id("CreationAcidSplashBuff")) as BlueprintBuff;
                AlterMaterialBuff = cache.Load(Id("CreationAlterMaterialBuff")) as BlueprintBuff;
                AlterForgeBuff = cache.Load(Id("CreationAlterForgeBuff")) as BlueprintBuff;
                AlterBurstTerrainBuff = cache.Load(Id("CreationAlterBurstTerrainBuff")) as BlueprintBuff;
                AlterSizeBuff = cache.Load(Id("CreationAlterSizeBuff")) as BlueprintBuff;
                AlterForgeBlindBuff = cache.Load(Id("CreationAlterForgeBlindBuff")) as BlueprintBuff;
                AlterMaterialBodyBuff = cache.Load(Id("CreationAlterMaterialBodyBuff")) as BlueprintBuff;
                AbysiumSickenedBuff = cache.Load(Id("CreationAbysiumSickenedBuff")) as BlueprintBuff;
                DropObjectWeapon = cache.Load(Id("CreationDropObjectWeapon")) as BlueprintItemWeapon;

                AbysiumWeaponEnchant = cache.Load(Id("CreationEnchAbysiumWeapon")) as BlueprintWeaponEnchantment;
                AbysiumArmorEnchant = cache.Load(Id("CreationEnchAbysiumArmor")) as BlueprintArmorEnchantment;
                InubrixWeaponEnchant = cache.Load(Id("CreationEnchInubrixWeapon")) as BlueprintWeaponEnchantment;
                NoqualWeaponEnchant = cache.Load(Id("CreationEnchNoqualWeapon")) as BlueprintWeaponEnchantment;
                NoqualArmorEnchant = cache.Load(Id("CreationEnchNoqualArmor")) as BlueprintArmorEnchantment;
                OrichalcumWeaponEnchant = cache.Load(Id("CreationEnchOrichalcumWeapon")) as BlueprintWeaponEnchantment;
                OrichalcumArmorEnchant = cache.Load(Id("CreationEnchOrichalcumArmor")) as BlueprintArmorEnchantment;
                SiccatiteHotWeaponEnchant = cache.Load(Id("CreationEnchSiccatiteHotWeapon")) as BlueprintWeaponEnchantment;
                SiccatiteHotArmorEnchant = cache.Load(Id("CreationEnchSiccatiteHotArmor")) as BlueprintArmorEnchantment;
                SiccatiteColdWeaponEnchant = cache.Load(Id("CreationEnchSiccatiteColdWeapon")) as BlueprintWeaponEnchantment;
                SiccatiteColdArmorEnchant = cache.Load(Id("CreationEnchSiccatiteColdArmor")) as BlueprintArmorEnchantment;

                GasAreas.Clear();
                foreach (var r in GasRadiusTiers)
                {
                    if (cache.Load(Id($"CreationGasArea_{r}")) is BlueprintAbilityAreaEffect area)
                        GasAreas[r] = area;
                }

                AcidPoolAreas.Clear();
                foreach (var r in AcidPoolRadiusTiers)
                {
                    if (cache.Load(Id($"CreationAcidPoolArea_{r}")) is BlueprintAbilityAreaEffect area)
                        AcidPoolAreas[r] = area;
                }

                AlterBurstAreas.Clear();
                foreach (var r in AlterBurstRadiusTiers)
                {
                    if (cache.Load(Id($"CreationAlterBurstArea_{r}")) is BlueprintAbilityAreaEffect area)
                        AlterBurstAreas[r] = area;
                }

                CustomSlots.Clear();
                foreach (var tk in AllTemplates)
                {
                    var arr = new BlueprintAbility[CustomSlotsCount];
                    for (int i = 0; i < CustomSlotsCount; i++)
                        arr[i] = cache.Load(Id($"CreateCustomSlot_{tk}_{i}")) as BlueprintAbility;
                    CustomSlots[tk] = arr;
                }

                LoadNativeDonors(cache);
                EnsureTalentEntriesRegistered();
                SpheresCore.SyncTalentSelections();
                return;
            }

            var f = new PsychicAssets(cache);
            LoadNativeDonors(cache);

            // 1. Buffs
            TempEquipmentBuff = f.Buff("CreationTempEquipmentBuff", "创造：临时装备",
                "持有由创造魔域生成的临时装备；效果结束时，这些临时装备将被自动收回并销毁。",
                new SphereTempEquipmentBuffComponent { name = "CreationTempEquipmentBuffComp" });
            TempEquipmentBuff.Stacking = StackingType.Stack;
            if (iconEquip != null) Set(TempEquipmentBuff, "m_Icon", iconEquip);

            TempAmmoBuff = f.Buff("CreationTempAmmoBuff", "创造：临时弹药",
                "非投掷类远程武器正在使用创造魔域生成的临时弹药；攻击次数耗尽或持续时间结束时失效。",
                new SphereTempAmmoBuffComponent { name = "CreationTempAmmoBuffComp" });
            TempAmmoBuff.Stacking = StackingType.Replace;
            if (iconAmmo != null) Set(TempAmmoBuff, "m_Icon", iconAmmo);

            var gasIcon = PsychicOriginalIcons.Load("FogCloud") ?? iconBase;
            GasFogBuff = f.Buff("CreationGasFogBuff", "创造气体：隐蔽",
                "处于创造魔域生成的气体云雾中：5 尺内获得 20% 隐蔽，5 尺外获得 50% 全隐蔽；对向外攻击同样适用。",
                PsychicWeatherSpells.Fog(false));
            GasFogBuff.Stacking = StackingType.Stack;
            if (gasIcon != null) Set(GasFogBuff, "m_Icon", gasIcon);

            GasCondensedBuff = f.Buff("CreationGasCondensedBuff", "创造气体：浓缩",
                "处于浓缩气体中：移动速度减半，近战攻击与伤害检定承受 -2 减值，且普通远程武器攻击自动失手（射线不受影响）。",
                new Kingmaker.UnitLogic.FactLogic.AddCondition { name = "CreationGasCondensedSlow", Condition = UnitCondition.Slowed },
                new PsychicSolidFogPenalty { name = "CreationGasCondensedMeleePenalty" },
                new PsychicWeatherMiss { name = "CreationGasCondensedRangedBlock", Incoming = true, Outgoing = true });
            GasCondensedBuff.Stacking = StackingType.Stack;
            if (gasIcon != null) Set(GasCondensedBuff, "m_Icon", gasIcon);

            GasFlammableTagBuff = f.Buff("CreationGasFlammableTagBuff", "创造气体：易燃",
                "身处高度易燃气体中：若受到火焰伤害，整片气体将在「气体半径 + 10 尺」范围内引爆并立即消散。",
                new SphereGasFlammableTagComponent { name = "CreationGasFlammableTagComp" });
            GasFlammableTagBuff.Stacking = StackingType.Stack;
            if (gasIcon != null) Set(GasFlammableTagBuff, "m_Icon", gasIcon);

            AcidSplashBuff = f.Buff("CreationAcidSplashBuff", "创造：强酸覆盖",
                "被创造魔域生成的强酸覆盖：每轮承受 1d6 + 1d6/2CL 点酸蚀伤害；每轮结束自动进行一次反射豁免（魔域 DC），成功即清除强酸。持续时间结束时自动移除。",
                new SphereAcidSplashBuffComponent { name = "CreationAcidSplashBuffComp" });
            AcidSplashBuff.Stacking = StackingType.Replace;
            if (iconAmmo != null) Set(AcidSplashBuff, "m_Icon", iconAmmo);

            AlterMaterialBuff = f.Buff("CreationAlterMaterialBuff", "改变：变更材质",
                "选定的一件装备暂时获得指定材质的特性，持续时间结束时恢复原状。",
                new SphereAlterMaterialBuffComponent { name = "CreationAlterMaterialBuffComp" });
            AlterMaterialBuff.Stacking = StackingType.Stack;
            if (iconEquip != null) Set(AlterMaterialBuff, "m_Icon", iconEquip);

            AlterForgeBuff = f.Buff("CreationAlterForgeBuff", "改变：足部尖刺",
                "足部装备长出尖刺阻碍移动：移动速度减半（持续 24 小时，或在接受至少 1 点治疗时立即移除）。",
                new SphereAlterForgeSpeedPenaltyComponent { name = "CreationAlterForgeSpeedComp" });
            AlterForgeBuff.Stacking = StackingType.Replace;
            if (iconDropWeapon != null) Set(AlterForgeBuff, "m_Icon", iconDropWeapon);

            AlterBurstTerrainBuff = f.Buff("CreationAlterBurstTerrainBuff", "改变爆发：尖刺地面",
                "处于尖刺覆盖的困难地形中：移动速度受限。",
                new Kingmaker.UnitLogic.FactLogic.AddCondition { name = "CreationAlterBurstDifficult", Condition = UnitCondition.DifficultTerrain });
            AlterBurstTerrainBuff.Stacking = StackingType.Stack;
            if (iconBase != null) Set(AlterBurstTerrainBuff, "m_Icon", iconBase);

            AlterSizeBuff = f.Buff("CreationAlterSizeBuff", "改变：放大/缩小",
                "目标的体型或穿戴的盔甲/衣物被创造魔域临时放大或缩小；持续时间结束时自动恢复。",
                new SphereAlterSizeBuffComponent { name = "CreationAlterSizeBuffComp" });
            AlterSizeBuff.Stacking = StackingType.Replace;
            if (iconBase != null) Set(AlterSizeBuff, "m_Icon", iconBase);

            AlterForgeBlindBuff = f.Buff("CreationAlterForgeBlindBuff", "塑形：血肉目盲",
                "血肉被创造魔域重塑导致永久目盲，且盲感与盲视均被无效化（可通过「塑形：治愈目盲」等效果移除）。",
                new Kingmaker.UnitLogic.FactLogic.AddCondition { name = "CreationAlterForgeBlindCond", Condition = UnitCondition.Blindness },
                new SphereAlterForgeBlindComponent { name = "CreationAlterForgeBlindComp" });
            AlterForgeBlindBuff.Stacking = StackingType.Replace;
            if (iconDropWeapon != null) Set(AlterForgeBlindBuff, "m_Icon", iconDropWeapon);

            AlterMaterialBodyBuff = f.Buff("CreationAlterMaterialBodyBuff", "改变：物质躯体",
                "目标的皮肤被转化为指定固体材质，获得相应伤害减免与材质效果；累计抵消伤害达到上限或持续时间结束时恢复。",
                new SphereAlterMaterialBodyBuffComponent { name = "CreationAlterMaterialBodyBuffComp" });
            AlterMaterialBodyBuff.Stacking = StackingType.Replace;
            if (iconEquip != null) Set(AlterMaterialBodyBuff, "m_Icon", iconEquip);

            // Dedicated non-unarmed ranged weapon blueprint for Create: Falling Object attack rolls
            var dartTypeNative = cache.Load(BlueprintGuid.Parse(DartWeaponTypeId)) as BlueprintWeaponType;
            var dartWeaponNative = cache.Load(BlueprintGuid.Parse(StandardDartId)) as BlueprintItemWeapon;
            if (dartTypeNative != null && dartWeaponNative != null)
            {
                var dropWt = f.Clone(dartTypeNative, "CreationDropObjectWeaponType", "坠落造物",
                    "由创造魔域「坠落造物」投落的实体造物。");
                SetEnum(dropWt, "m_AttackType", "Ranged");
                Set(dropWt, "m_AttackRange", new Kingmaker.Utility.Feet(40));
                Set(dropWt, "m_BaseDamage", new Kingmaker.RuleSystem.DiceFormula(1, Kingmaker.RuleSystem.DiceType.D6));
                Set(dropWt, "m_CriticalRollEdge", 20);
                SetEnum(dropWt, "m_CriticalModifier", "X2");
                Set(dropWt, "m_IsTwoHanded", false);
                Set(dropWt, "m_IsOneHanded", true);
                Set(dropWt, "m_IsLight", false);

                DropObjectWeapon = f.Clone(dartWeaponNative, "CreationDropObjectWeapon", "坠落造物",
                    "由创造魔域「坠落造物」投落的实体造物。");
                Set(DropObjectWeapon, "m_Type", Ref<BlueprintWeaponTypeReference>(dropWt));
                Set(DropObjectWeapon, "m_OverrideDamageDice", false);
                if (iconDropObject != null) Set(DropObjectWeapon, "m_Icon", iconDropObject);
            }

            AbysiumSickenedBuff = f.Buff("CreationAbysiumSickenedBuff", "渊铀毒性：恶心",
                "长时间接触渊铀导致的毒素恶心状态；移除渊铀装备后仍将持续 1d4 小时。",
                new Kingmaker.UnitLogic.FactLogic.AddCondition { name = "CreationAbysiumSickenedCond", Condition = UnitCondition.Sickened },
                new SpellDescriptorComponent { name = "CreationAbysiumPoisonDesc", Descriptor = SpellDescriptor.Poison });
            AbysiumSickenedBuff.Stacking = StackingType.Replace;
            if (iconAmmo != null) Set(AbysiumSickenedBuff, "m_Icon", iconAmmo);

            // Custom Skymetal enchantments (Mythical Material Maker)
            AbysiumWeaponEnchant = f.Add(new BlueprintWeaponEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalWeaponComponent { name = "CreationEnchAbysiumWeaponComp", MaterialId = MatAbysium }
                }
            }, "CreationEnchAbysiumWeapon", "渊铀", "渊铀武器：持有者持续处于恶心状态（毒素效果），移除后持续 1d4 小时。");
            AbysiumArmorEnchant = f.Add(new BlueprintArmorEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalArmorComponent { name = "CreationEnchAbysiumArmorComp", MaterialId = MatAbysium }
                }
            }, "CreationEnchAbysiumArmor", "渊铀", "渊铀防具：穿戴者持续处于恶心状态（毒素效果），移除后持续 1d4 小时。");

            InubrixWeaponEnchant = f.Add(new BlueprintWeaponEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalWeaponComponent { name = "CreationEnchInubrixWeaponComp", MaterialId = MatInubrix }
                }
            }, "CreationEnchInubrixWeapon", "虚铅", "虚铅武器：伤害如同体型小一级的同种武器，无视铁与钢护甲/盾牌提供的 AC 加值，且无法对构装体造成伤害。");

            NoqualWeaponEnchant = f.Add(new BlueprintWeaponEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalWeaponComponent { name = "CreationEnchNoqualWeaponComp", MaterialId = MatNoqual }
                }
            }, "CreationEnchNoqualWeapon", "零晶", "零晶武器：对构装体及不死生物造成 +1 伤害加值。");
            NoqualArmorEnchant = f.Add(new BlueprintArmorEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalArmorComponent { name = "CreationEnchNoqualArmorComp", MaterialId = MatNoqual }
                }
            }, "CreationEnchNoqualArmor", "零晶", "零晶防具：对抗法术及类法能力豁免 +2，但施法时承受 20% 法术失败率。");

            OrichalcumWeaponEnchant = f.Add(new BlueprintWeaponEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalWeaponComponent { name = "CreationEnchOrichalcumWeaponComp", MaterialId = MatOrichalcum }
                }
            }, "CreationEnchOrichalcumWeapon", "山铜", "山铜武器：攻击检定获得 +1 加值。");
            OrichalcumArmorEnchant = f.Add(new BlueprintArmorEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalArmorComponent { name = "CreationEnchOrichalcumArmorComp", MaterialId = MatOrichalcum }
                }
            }, "CreationEnchOrichalcumArmor", "山铜", "山铜防具：轻甲 +1、中甲 +2、重甲 +3 先攻加值。");

            SiccatiteHotWeaponEnchant = f.Add(new BlueprintWeaponEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalWeaponComponent { name = "CreationEnchSiccatiteHotWeaponComp", MaterialId = MatSiccatiteHot }
                }
            }, "CreationEnchSiccatiteHotWeapon", "热漠石", "热漠石武器：命中额外造成 1 点火焰伤害，但每轮对持有者造成 1 点火焰伤害。");
            SiccatiteHotArmorEnchant = f.Add(new BlueprintArmorEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalArmorComponent { name = "CreationEnchSiccatiteHotArmorComp", MaterialId = MatSiccatiteHot }
                }
            }, "CreationEnchSiccatiteHotArmor", "热漠石", "热漠石防具：提供 5 点寒冷抗性，但每轮对穿戴者造成 1 点火焰伤害。");

            SiccatiteColdWeaponEnchant = f.Add(new BlueprintWeaponEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalWeaponComponent { name = "CreationEnchSiccatiteColdWeaponComp", MaterialId = MatSiccatiteCold }
                }
            }, "CreationEnchSiccatiteColdWeapon", "冷漠石", "冷漠石武器：命中额外造成 1 点寒冷伤害，但每轮对持有者造成 1 点寒冷伤害。");
            SiccatiteColdArmorEnchant = f.Add(new BlueprintArmorEnchantment
            {
                ComponentsArray = new BlueprintComponent[]
                {
                    new SphereSkymetalArmorComponent { name = "CreationEnchSiccatiteColdArmorComp", MaterialId = MatSiccatiteCold }
                }
            }, "CreationEnchSiccatiteColdArmor", "冷漠石", "冷漠石防具：提供 5 点火焰抗性，但每轮对穿戴者造成 1 点寒冷伤害。");

            // Gas area effect blueprints (5, 10, 15, 20, 25 ft)
            GasAreas.Clear();
            var fogVisual = new Kingmaker.ResourceLinks.PrefabLink { AssetId = MindFogVisualAssetId };
            foreach (var r in GasRadiusTiers)
            {
                var run = new Kingmaker.UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectRunAction
                {
                    name = $"CreationGasAreaRun_{r}",
                    UnitEnter = Actions(new ContextActionSphereGasPulse { name = $"CreationGasEnter_{r}", Kind = GasPulseKind.Enter }),
                    UnitExit = Actions(new ContextActionSphereGasPulse { name = $"CreationGasExit_{r}", Kind = GasPulseKind.Exit }),
                    UnitMove = Actions(),
                    Round = Actions(new ContextActionSphereGasPulse { name = $"CreationGasRound_{r}", Kind = GasPulseKind.Round })
                };
                var area = f.Add(new BlueprintAbilityAreaEffect
                {
                    Shape = AreaEffectShape.Cylinder,
                    Size = new Kingmaker.Utility.Feet(r),
                    AffectEnemies = true,
                    AggroEnemies = false,
                    SpellResistance = false,
                    Fx = fogVisual,
                    ComponentsArray = new BlueprintComponent[] { run }
                }, $"CreationGasArea_{r}", $"创造气体（{r}尺）", "由创造魔域「气体生成」创造的气体区域。");
                SetEnum(area, "m_TargetType", "Any");
                Set(area, "m_TickRoundAfterSpawn", false);
                GasAreas[r] = area;
            }

            // Acid pool area effect blueprints (5, 10 ft)
            AcidPoolAreas.Clear();
            // Grease's circular ground visual only. No grease mechanics or edits to the original prefab.
            var acidVisual = new Kingmaker.ResourceLinks.PrefabLink { AssetId = "34fee07c0fdeec54385f66d59343ae9c" };
            foreach (var r in AcidPoolRadiusTiers)
            {
                var run = new Kingmaker.UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectRunAction
                {
                    name = $"CreationAcidPoolRun_{r}",
                    UnitEnter = Actions(new ContextActionSphereAcidPoolPulse { name = $"CreationAcidPoolEnter_{r}" }),
                    UnitExit = Actions(),
                    UnitMove = Actions(),
                    Round = Actions(new ContextActionSphereAcidPoolPulse { name = $"CreationAcidPoolRound_{r}" })
                };
                var area = f.Add(new BlueprintAbilityAreaEffect
                {
                    Shape = AreaEffectShape.Cylinder,
                    Size = new Kingmaker.Utility.Feet(r),
                    AffectEnemies = true,
                    AggroEnemies = true,
                    SpellResistance = false,
                    Fx = acidVisual,
                    ComponentsArray = new BlueprintComponent[] { run }
                }, $"CreationAcidPoolArea_{r}", $"创造酸池（{r}尺）", "由创造魔域「强酸创造：泼酸」在目标脚下生成的酸性危险地形。");
                SetEnum(area, "m_TargetType", "Any");
                Set(area, "m_TickRoundAfterSpawn", false);
                AcidPoolAreas[r] = area;
            }

            // Alter burst area effect blueprints (10, 20 ft)
            AlterBurstAreas.Clear();
            foreach (var r in AlterBurstRadiusTiers)
            {
                var run = new Kingmaker.UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectRunAction
                {
                    name = $"CreationAlterBurstRun_{r}",
                    UnitEnter = Actions(new ContextActionSphereAlterBurstPulse { name = $"CreationAlterBurstEnter_{r}", Kind = AlterBurstPulseKind.Enter }),
                    UnitExit = Actions(new ContextActionSphereAlterBurstPulse { name = $"CreationAlterBurstExit_{r}", Kind = AlterBurstPulseKind.Exit }),
                    UnitMove = Actions(),
                    Round = Actions(new ContextActionSphereAlterBurstPulse { name = $"CreationAlterBurstRound_{r}", Kind = AlterBurstPulseKind.Round })
                };
                var area = f.Add(new BlueprintAbilityAreaEffect
                {
                    Shape = AreaEffectShape.Cylinder,
                    Size = new Kingmaker.Utility.Feet(r),
                    AffectEnemies = true,
                    AggroEnemies = true,
                    SpellResistance = false,
                    ComponentsArray = new BlueprintComponent[] { run }
                }, $"CreationAlterBurstArea_{r}", $"改变爆发：尖刺地面（{r}尺）", "由创造魔域「改变爆发」形成的尖刺困难地形，范围内敌人每轮需反射豁免否则受到穿刺伤害；非飞行敌人受伤后移速减半持续 24 小时或直至接受至少 1 点治疗。");
                SetEnum(area, "m_TargetType", "Any");
                Set(area, "m_TickRoundAfterSpawn", false);
                AlterBurstAreas[r] = area;
            }

            // 2. Base sphere feature
            BaseFeature = f.Feature("CreationSphereFeature", "创造魔域", BaseDesc,
                new CreationBaseSpellSyncComponent { name = "CreationBaseSpellSync" });
            BaseFeature.IsClassFeature = true;
            BaseFeature.Groups = new[] { FeatureGroup.Feat };
            if (iconBase != null) Set(BaseFeature, "m_Icon", iconBase);

            var reqBase = new PrerequisiteFeature { name = "ReqCreationSphere", Group = Prerequisite.GroupType.All };
            Set(reqBase, "m_Feature", Ref<BlueprintFeatureReference>(BaseFeature));

            // 3. Talents
            LargerCreationTalent = MakeTalent(f, "CreationTalentLarger", "扩大创造",
                "创造物体时，你可以额外消耗 1 点魔力点使体积上限翻倍（每施法者等级等效于 2 个小型物体 / 1 个中型物体）。",
                reqBase, iconBase);
            LengthenedCreationTalent = MakeTalent(f, "CreationTalentLengthened", "延长创造",
                "创造物体时，你可以额外消耗 1 点魔力点，使其免专注持续时间提升为每施法者等级 1 小时。",
                reqBase, iconBase);
            DistantCreationTalent = MakeTalent(f, "CreationTalentDistant", "增距创造",
                "将创造的施法距离提升 1 档（近距→中距→远距）。最多可选择 2 次。",
                reqBase, iconBase);
            DistantCreationTalent.Ranks = 2;
            ExpandedMaterialsTalent = MakeTalent(f, "CreationTalentExpandedMaterials", "扩展材质（材质）",
                "解锁更多可创造材质，且石头/金属砸人享有 ×2 材质倍率：\n" +
                "• CL 1：石头\n• CL 5：基础金属（铁/钢，开放全部金属武器与金属盔甲/盾牌）\n• CL 10：贵金属（金/银）\n• CL 15：宝石、特殊金属（寒铁、秘银）",
                reqBase, iconEquip);
            ForceObjectTalent = MakeTalent(f, "CreationTalentForceObject", "力场造物（材质）",
                "可以创造由力场能量构成的无重量装备与物体，能够阻挡并伤害虚体生物（具力场描述符）。",
                reqBase, iconEquip);

            var anyMatList = new[]
            {
                Ref<BlueprintFeatureReference>(ExpandedMaterialsTalent),
                Ref<BlueprintFeatureReference>(ForceObjectTalent),
                Ref<BlueprintFeatureReference>(AcidicCreationTalent),
                Ref<BlueprintFeatureReference>(PlasmaProductionTalent),
                Ref<BlueprintFeatureReference>(GaseousGenerationTalent)
            };
            PrerequisiteFeaturesFromList MakeReqAnyMat(string name)
            {
                var p = new PrerequisiteFeaturesFromList { name = name, Group = Prerequisite.GroupType.All, Amount = 1 };
                Set(p, "m_Features", anyMatList.Select(CopyData).ToArray());
                return p;
            }

            var reqCl15 = new PrerequisiteCreationCasterLevel { name = "ReqCreationCL15", Group = Prerequisite.GroupType.All, RequiredCL = 15 };
            MythicalMaterialTalent = f.Feature("CreationTalentMythicalMaterial", "神话材质造师（材质）",
                "需任意（材质）天赋与 CL 15。将渊铀、精金、血汞（仅用于物质躯体）、虚铅、零晶、山铜、热漠石、冷漠石加入可创造与可变更材质列表。\n" +
                "涉及这些材质时，计算体型与持续时间的施法者等级减半。",
                CopyData(reqBase), MakeReqAnyMat("ReqCreationMythicalAnyMat"), reqCl15);
            MythicalMaterialTalent.IsClassFeature = true;
            MythicalMaterialTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconEquip != null) Set(MythicalMaterialTalent, "m_Icon", iconEquip);

            var reqCl10 = new PrerequisiteCreationCasterLevel { name = "ReqCreationCL10", Group = Prerequisite.GroupType.All, RequiredCL = 10 };
            FleshcraftTalent = f.Feature("CreationTalentFleshcraft", "血肉塑造（材质）",
                "需任意（材质）天赋与 CL 10。你可以额外消耗 1 点魔力点，使「改变：放大/缩小」与「摧毁/修复」对活体生物（非构装体、非元素、非不死生物）生效（敌人需强韧豁免，成功则无效；友方跳过豁免）。\n" +
                "「塑形」额外获得选项（敌人需强韧豁免，友方跳过）：\n" +
                "• 施加目盲（永久，且无效化盲感与盲视）\n" +
                "• 治愈目盲\n" +
                "• 造成 2d6 点体质伤害\n" +
                "联动「物质躯体」：对抗疾病与毒药豁免 +4，并获得 50% 护命。",
                CopyData(reqBase), MakeReqAnyMat("ReqCreationFleshcraftAnyMat"), reqCl10);
            FleshcraftTalent.IsClassFeature = true;
            FleshcraftTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconBase != null) Set(FleshcraftTalent, "m_Icon", iconBase);

            CreatedMomentumTalent = MakeTalent(f, "CreationTalentCreatedMomentum", "造势动量",
                "使用坠落造物或坠落武器时，高度倍率由 ×1 提升至 ×2（与普通物体的石/金属 ×2 材质倍率叠加）。",
                reqBase, iconDropObject);

            var reqMomentum = new PrerequisiteFeature { name = "ReqCreationCreatedMomentum", Group = Prerequisite.GroupType.All };
            Set(reqMomentum, "m_Feature", Ref<BlueprintFeatureReference>(CreatedMomentumTalent));
            PrecisionBombardmentFeat = f.Feature("CreationFeatPrecisionBombardment", "精准轰炸",
                "先决条件：创造魔域（造势动量）。\n" +
                "当使用创造向目标投落物体，或用「造势动量」发动攻击，且以目标的常规 AC 为判定目标时，你可以将该次攻击视作所有用途下的武器攻击检定：可将适用于任意远程武器的专长应用于此攻击，并将作为标准动作创造并投落单个物体的坠落造物/坠落武器视作一次攻击动作（适配武域）。\n" +
                "投落物体时的射程增量如同用作武器般提高至 40 尺。来自「致命瞄准（Deadly Aim）」等专长或天赋的额外伤害不会因硬度或坠落距离而翻倍。",
                reqMomentum);
            PrecisionBombardmentFeat.IsClassFeature = false;
            PrecisionBombardmentFeat.Groups = new[] { FeatureGroup.Feat, FeatureGroup.CombatFeat };
            if (iconDropObject != null) Set(PrecisionBombardmentFeat, "m_Icon", iconDropObject);
            DividedCreationTalent = MakeTalent(f, "CreationTalentDivided", "分离创造",
                "• 坠落造物：可一次投落多个同类物体（只要总体积不超过当前上限）。\n" +
                "• 临时弹药：加成次数由 1 次攻击提升为当前体积上限可创造的微型物体数量（常规为 CL×4）。\n" +
                "• 临时装备：允许同时创造两把单手或轻型武器（可以是不同的武器）。",
                reqBase, iconDropObject);
            AcidicCreationTalent = MakeTalent(f, "CreationTalentAcidic", "强酸创造（材质）",
                "• 涂覆造物/弹药：额外消耗 1 点魔力点为创造的物体、弹药或坠落造物涂覆强酸，命中额外造成 1d6 点酸蚀伤害（不参与材质与高度倍率）。\n" +
                "• 泼酸（2 SP）：解锁「创造：泼酸」目标技，反射豁免无效；失败则被强酸覆盖 1 轮/CL（延长创造为 10 分钟/CL），每轮承受 1d6 + 1d6/2CL 酸蚀伤害，每轮自动重骰反射豁免以清除。可额外 +1 SP「兼覆地面」，无论目标豁免成败均在脚下生成 5 尺酸池（扩大创造 10 尺），进入或每轮造成 1d6 酸蚀伤害。\n" +
                "• 联动「气体生成」：解锁强酸气体。",
                reqBase, iconAmmo);
            PlasmaProductionTalent = MakeTalent(f, "CreationTalentPlasma", "等离子体制造（材质）",
                "• 火焰附着：额外消耗 1 点魔力，使创造的物体、弹药或坠落造物附着火焰，命中额外造成 1d6 点火焰伤害（不参与材质与高度倍率）。\n" +
                "• 电流（1 SP）：解锁「创造：电流」目标技（非魔法电流，不受法术抗力影响）。对创造射程内一名敌人进行远程接触攻击，造成 1d6/2CL（最低 1d6）电击伤害；勾选「扩大创造（+1 SP）」提升至 1d6/CL。与链式轰击相同，命中并造成伤害后会连锁跳跃至 5 尺内的另一名敌人（固定间距 5 尺），每次传递伤害减少 1d6（降至 0、未命中或无目标时中断）。",
                reqBase, iconElec ?? iconDropObject);
            GaseousGenerationTalent = MakeTalent(f, "CreationTalentGaseous", "气体生成（材质）",
                "解锁「创造：气体」模板（线性半径上限：CL 1 为 5 尺，CL 5 为 10 尺，CL 9 为 15 尺，CL 13 为 20 尺；扩大创造可再 +5 尺），可在工作台自由选择更小半径与浓缩（+1 SP）。\n" +
                "• 烟雾/蒸汽（CL 1）：提供雾系隐蔽；浓缩叠加减速、近战 -2 与阻断普通远程。\n" +
                "• 强酸气体（需强酸创造）：每轮造成 1d6 + (CL-1)/4 d6 酸蚀伤害（浓缩翻倍）。\n" +
                "• 吸入式毒气（CL 10）：每轮强韧豁免（魔域 DC），失败反胃 1 轮（浓缩 DC+2 且反胃 2 轮）。\n" +
                "• 高度易燃气体（CL 15）：区域内受火焰伤害时在「气体半径 + 10 尺」内引爆，造成 (半径/5)×3d6 火焰伤害（浓缩 ×2，反射减半），随后消散。",
                reqBase, gasIcon);
            PotentAlterationTalent = MakeTalent(f, "CreationTalentPotentAlteration", "强效变化（改变）",
                "解锁「改变：摧毁」与「改变：修复」（1 SP，仅对构装体生效，造成 1d6 + CL 伤害或修复 1d6 + CL 生命值）。\n" +
                "配合「放大/缩小」时，允许直接对符合条件的生物施放，使其体型变化并逐级叠加属性调整。",
                reqBase, iconBase);
            ChangeMaterialTalent = MakeTalent(f, "CreationTalentChangeMaterial", "变更材质（改变）",
                "解锁「改变：变更材质」，在体型上限内为目标当前穿戴的主手武器、副手武器、盔甲或盾牌中的一件临时替换已解锁材质（变更后每件物品仅保留一种材质附魔；持续 1 分钟/CL，延长创造为 1 小时/CL）。",
                reqBase, iconEquip);
            ForgeTalent = MakeTalent(f, "CreationTalentForge", "塑形（改变）",
                "解锁「改变：塑形」（1 SP，无豁免）：使敌人身上装备长出尖刺，造成等于施法者等级（最低 1）的穿刺伤害；若其不具备飞行能力且足部有装备，移动速度减半持续 24 小时，或直至接受至少 1 点治疗。",
                reqBase, iconDropWeapon);
            var reqForge = new PrerequisiteFeature { name = "ReqCreationForge", Group = Prerequisite.GroupType.All };
            Set(reqForge, "m_Feature", Ref<BlueprintFeatureReference>(ForgeTalent));
            AlteringBurstTalent = f.Feature("CreationTalentAlteringBurst", "改变爆发（改变）",
                "需「塑形」。解锁「改变：改变爆发」：\n" +
                "• 地面尖刺：1 SP，使 10 尺半径（+1 SP 扩至 20 尺）地面长出尖刺形成困难地形；范围内敌人每轮进行反射豁免（魔域 DC），失败受 CL（最低 1）穿刺伤害，成功免伤；不具备飞行能力的敌人受伤后移动速度减半持续 24 小时，或直至接受至少 1 点治疗。\n" +
                "• 群体改变模式：在工作台中为其他改变能力选择「改变爆发」的生效阵营，将其改为自身周围 10 尺半径的群体效果（可选仅盟友/仅敌人/不分敌友；体型上限减半，非魔法装备可受影响）。\n" +
                "• 强化范围（+1 SP）：半径扩至 20 尺并恢复常规体型上限；若同时拥有「强效变化」，还可影响魔法装备。\n" +
                "• 联动「增距创造」：群体改变可改为以射程内目标点为中心；联动「放大/缩小」：可同时作用于护甲与衣物。",
                CopyData(reqBase), reqForge);
            AlteringBurstTalent.IsClassFeature = true;
            AlteringBurstTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconBase != null) Set(AlteringBurstTalent, "m_Icon", iconBase);
            MagnifyMinimizeTalent = MakeTalent(f, "CreationTalentMagnifyMinimize", "放大/缩小（改变）",
                "解锁「改变：放大/缩小」（1 分钟/CL）：默认改变穿戴装备 1 个体型等级（+1 SP 可再提高 1 + CL/5 级），需目标护甲栏或衣物栏有装备（均装备时优先护甲，拥有「改变爆发」时同时生效）。\n" +
                "• 魔法护甲/衣物过大或过小：目标视作重载。\n" +
                "• 非魔法穿戴装备过小：目标进行 DC 12+材质硬度 的力量检定，失败重载，成功失去盔甲/衣物加值与效果。\n" +
                "• 非魔法装备过大：目标重载；放大 2 级及以上时失去盔甲/衣物加值与效果。\n" +
                "• 配合「强效变化」可改为直接调整生物体型并逐级叠加属性调整（受改变体型上限限制）。",
                reqBase, iconBase);

            var reqChangeMat = new PrerequisiteFeature { name = "ReqCreationChangeMat", Group = Prerequisite.GroupType.All };
            Set(reqChangeMat, "m_Feature", Ref<BlueprintFeatureReference>(ChangeMaterialTalent));
            var reqCl5 = new PrerequisiteCreationCasterLevel { name = "ReqCreationCL5", Group = Prerequisite.GroupType.All, RequiredCL = 5 };
            MaterialBodyTalent = f.Feature("CreationTalentMaterialBody", "物质躯体（改变）",
                "需任意（材质）天赋、「变更材质（改变）」与 CL 5。解锁「改变：物质躯体」：\n" +
                "以标准动作消耗 1 点魔力点，将一名自愿生物的皮肤转化为你所能创造的固体材质（不含力场），专注维持最长 1 分钟/CL（+1 SP 免专注 1 分钟/CL，延长创造 1 小时/CL）。\n" +
                "目标获得等于材质硬度的伤害减免（硬度 < 20 时可被精金穿透），天生武器视作对应材质，并一并触发对应特殊天金效果；累计抵消伤害达到 材质每英寸HP × max(1, CL/3) 后结束。\n" +
                "• 血汞：不提供伤害减免，改为施放法术的法术等级 +1。\n" +
                "• 联动「血肉塑造」：对抗疾病与毒药豁免 +4，并获得 50% 护命。",
                CopyData(reqBase), MakeReqAnyMat("ReqCreationMatBodyAnyMat"), reqChangeMat, reqCl5);
            MaterialBodyTalent.IsClassFeature = true;
            MaterialBodyTalent.Groups = new[] { FeatureGroup.Feat };
            if (iconEquip != null) Set(MaterialBodyTalent, "m_Icon", iconEquip);

            // 4. Parent ability & variants
            var variantsComp = new AbilityVariants { name = "CreateAbilityVariants" };
            CreateParent = f.Ability("CreateParentAbility", "创造", BaseDesc,
                AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Close,
                variantsComp,
                new SpellComponent { name = "CreateParentSpellSchool", School = SpellSchool.Conjuration },
                new SphereAbilityComponent { name = "CreateParentSphereComp", SphereId = SphereIds.Creation });
            CreateParent.CanTargetSelf = true;
            CreateParent.CanTargetFriends = true;
            CreateParent.CanTargetEnemies = true;
            CreateParent.CanTargetPoint = false;
            CreateParent.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            CreateParent.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            CreateParent.SpellResistance = false;
            CreateParent.AvailableMetamagic = SphereDestruction.SphereAvailableMetamagic;
            if (iconBase != null) Set(CreateParent, "m_Icon", iconBase);

            VariantEquip = MakeCreateVariant(f, "CreateVariantEquip", "创造：临时装备",
                "以标准动作消耗 1 点魔力点，为自己或近距内一名盟友创造 1 件临时非魔法装备（拥有「分离创造」后可同时创造两把单手或轻型武器，可不同）。",
                iconEquip, TemplateEquip, isCustomSlot: false, slotIndex: -1);
            VariantAmmo = MakeCreateVariant(f, "CreateVariantAmmo", "创造：临时弹药",
                "以标准动作消耗 1 点魔力点，为自己或近距内一名盟友的非投掷类远程武器提供临时弹药（默认仅加成 1 次攻击；拥有「分离创造」后次数等于当前体积上限可创造的微型物体数量，常规为 CL×4）。",
                iconAmmo, TemplateAmmo, isCustomSlot: false, slotIndex: -1);
            VariantDropObject = MakeCreateVariant(f, "CreateVariantDropObject", "创造：坠落造物",
                "以标准动作消耗 1 点魔力点，在近距内敌方目标上方创造物体并砸落，造成钝击/穿刺/挥砍混合伤害（吃施法主属性、材质与高度倍率，大型及以上带溅射）。",
                iconDropObject, TemplateDropObject, isCustomSlot: false, slotIndex: -1);
            VariantDropWeapon = MakeCreateVariant(f, "CreateVariantDropWeapon", "创造：坠落武器",
                "以标准动作消耗 1 点魔力点，创造指定武器并砸向目标，使用该武器自身的伤害骰、重击范围与倍率（通常不吃施法者加成远程攻击的专长、能力或其他增益；需「精准轰炸」方可联动远程专长与攻击动作）。",
                iconDropWeapon, TemplateDropWeapon, isCustomSlot: false, slotIndex: -1);
            VariantGas = MakeCreateVariant(f, "CreateVariantGas", "创造：气体",
                "以标准动作消耗 1 点魔力点，在目标点创造一片可自选半径的气体（需「气体生成」天赋）。默认专注维持最长 1 分钟/CL，可消耗 1 SP 免专注或使用「延长创造」。",
                gasIcon, TemplateGas, isCustomSlot: false, slotIndex: -1);
            VariantGas.ComponentsArray = VariantGas.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "CreateVariantGasVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(GaseousGenerationTalent) }
            }).ToArray();
            VariantAcidSplash = MakeCreateVariant(f, "CreateVariantAcidSplash", "创造：泼酸",
                "以标准动作消耗 2 点魔力点（基础 1 + 强酸 1），向近距内目标泼洒强酸（需「强酸创造」天赋）。反射豁免无效；失败则每轮承受 1d6 + 1d6/2CL 酸蚀伤害（持续 1 轮/CL，延长创造 10 分钟/CL，每轮自动反射清除）。可在工作台勾选「兼覆地面 (+1 SP)」在目标脚下留下一滩 5 尺酸池（扩大创造 10 尺）。",
                iconAmmo, TemplateAcidSplash, isCustomSlot: false, slotIndex: -1);
            VariantAcidSplash.ComponentsArray = VariantAcidSplash.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "CreateVariantAcidSplashVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(AcidicCreationTalent) }
            }).ToArray();
            VariantPlasmaCurrent = MakeCreateVariant(f, "CreateVariantPlasmaCurrent", "创造：电流",
                "以标准动作消耗 1 点魔力点，在创造射程内对一名敌人释放非魔法电流（需「等离子体制造」天赋，不受法术抗力影响）。远程接触攻击命中造成 1d6/2CL（最低 1d6）电击伤害；拥有「扩大创造」时可额外消耗 1 SP 提升至 1d6/CL。命中并造成伤害后，电流会连锁跳跃至固定 5 尺间距内的下一名敌人，每次传递伤害减少 1d6，直至伤害归零、未命中或无可用目标。",
                iconElec ?? iconDropObject, TemplatePlasmaCurrent, isCustomSlot: false, slotIndex: -1);
            VariantPlasmaCurrent.ComponentsArray = VariantPlasmaCurrent.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "CreateVariantPlasmaCurrentVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(PlasmaProductionTalent) }
            }).ToArray();

            VariantAlterDestroy = MakeCreateVariant(f, "AlterVariantDestroy", "改变：摧毁",
                "以标准动作消耗 1 点魔力点，对近距内一名构装体造成 1d6 + CL 点伤害（需「强效变化」天赋）。",
                iconDropObject, TemplateAlterDestroy, isCustomSlot: false, slotIndex: -1);
            VariantAlterDestroy.ComponentsArray = VariantAlterDestroy.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantDestroyVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(PotentAlterationTalent) }
            }).ToArray();

            VariantAlterRepair = MakeCreateVariant(f, "AlterVariantRepair", "改变：修复",
                "以标准动作消耗 1 点魔力点，修复近距内一名构装体 1d6 + CL 点生命值（需「强效变化」天赋）。",
                iconEquip, TemplateAlterRepair, isCustomSlot: false, slotIndex: -1);
            VariantAlterRepair.ComponentsArray = VariantAlterRepair.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantRepairVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(PotentAlterationTalent) }
            }).ToArray();

            VariantAlterMaterial = MakeCreateVariant(f, "AlterVariantMaterial", "改变：变更材质",
                "以标准动作消耗 1 点魔力点，在体型上限内临时将目标主手武器、副手武器、盔甲或盾牌中的一件替换为已解锁材质（每件物品仅保留一种材质附魔；需「变更材质」天赋）。",
                iconEquip, TemplateAlterMaterial, isCustomSlot: false, slotIndex: -1);
            VariantAlterMaterial.ComponentsArray = VariantAlterMaterial.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantMaterialVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(ChangeMaterialTalent) }
            }).ToArray();

            VariantAlterForge = MakeCreateVariant(f, "AlterVariantForge", "改变：塑形",
                "以标准动作消耗 1 点魔力点，使近距内一名敌人装备长出尖刺，造成 CL（最低 1）穿刺伤害（无豁免）；若其不具备飞行且足部有装备，移速减半持续 24 小时或直至接受至少 1 点治疗（需「塑形」天赋）。",
                iconDropWeapon, TemplateAlterForge, isCustomSlot: false, slotIndex: -1);
            VariantAlterForge.ComponentsArray = VariantAlterForge.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantForgeVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(ForgeTalent) }
            }).ToArray();

            VariantAlterBurst = MakeCreateVariant(f, "AlterVariantBurst", "改变：改变爆发",
                "以标准动作消耗 1 点魔力点，使目标点 10 尺半径（可 +1 SP 扩至 20 尺）地面长出尖刺形成困难地形；范围内敌人每轮反射豁免，失败受 CL（最低 1）穿刺伤害，非飞行敌人受伤后移速减半持续 24 小时或直至接受至少 1 点治疗（需「改变爆发」天赋）。",
                iconBase, TemplateAlterBurst, isCustomSlot: false, slotIndex: -1);
            VariantAlterBurst.ComponentsArray = VariantAlterBurst.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantBurstVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(AlteringBurstTalent) }
            }).ToArray();

            VariantAlterSize = MakeCreateVariant(f, "AlterVariantSize", "改变：放大/缩小",
                "以标准动作消耗 1 点魔力点，放大或缩小目标穿戴的盔甲/衣物（或配合「强效变化」直接改变生物体型并逐级叠加属性调整），持续 1 分钟/CL（需「放大/缩小」天赋）。",
                iconBase, TemplateAlterSize, isCustomSlot: false, slotIndex: -1);
            VariantAlterSize.ComponentsArray = VariantAlterSize.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantSizeVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(MagnifyMinimizeTalent) }
            }).ToArray();

            VariantAlterMaterialBody = MakeCreateVariant(f, "AlterVariantMaterialBody", "改变：物质躯体",
                "以标准动作消耗 1 点魔力点，将目标自愿生物的皮肤转化为指定固体材质（不含力场），获得对应硬度伤害减免、天生武器材质与特殊材质效果（需「物质躯体」天赋）。",
                iconEquip, TemplateAlterMaterialBody, isCustomSlot: false, slotIndex: -1);
            VariantAlterMaterialBody.ComponentsArray = VariantAlterMaterialBody.ComponentsArray.Concat(new BlueprintComponent[]
            {
                new CreationOptionVisibility { name = "AlterVariantMaterialBodyVisibility", RequiredFeature = Ref<BlueprintFeatureReference>(MaterialBodyTalent) }
            }).ToArray();

            var allVariants = new[]
            {
                VariantEquip, VariantAmmo, VariantDropObject, VariantDropWeapon, VariantGas, VariantAcidSplash, VariantPlasmaCurrent,
                VariantAlterDestroy, VariantAlterRepair, VariantAlterMaterial, VariantAlterForge, VariantAlterBurst, VariantAlterSize,
                VariantAlterMaterialBody
            };
            Set(variantsComp, "m_Variants", allVariants.Select(Ref<BlueprintAbilityReference>).ToArray());
            foreach (var v in allVariants)
                Set(v, "m_Parent", Ref<BlueprintAbilityReference>(CreateParent));

            // 5. Custom spellbook slots
            CustomSlots.Clear();
            foreach (var tk in AllTemplates)
            {
                var arr = new BlueprintAbility[CustomSlotsCount];
                var icon = tk == TemplateEquip || tk == TemplateAlterRepair || tk == TemplateAlterMaterial || tk == TemplateAlterMaterialBody ? iconEquip
                         : tk == TemplateAmmo ? iconAmmo
                         : tk == TemplateDropWeapon || tk == TemplateAlterForge ? iconDropWeapon
                         : tk == TemplatePlasmaCurrent ? (iconElec ?? iconDropObject)
                         : tk == TemplateGas ? gasIcon
                         : tk == TemplateAcidSplash ? iconAmmo
                         : iconDropObject;
                for (int i = 0; i < CustomSlotsCount; i++)
                {
                    arr[i] = MakeCreateVariant(f, $"CreateCustomSlot_{tk}_{i}",
                        $"自定义创造 ({TemplateLabel(tk)} #{i + 1})", BaseDesc, icon, tk, isCustomSlot: true, slotIndex: i);
                }
                CustomSlots[tk] = arr;
            }

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            RegisterCombatFeatSelections(cache, PrecisionBombardmentFeat);

            EnsureTalentEntriesRegistered();
            SpheresCore.SyncTalentSelections();
        }

        private static void RegisterCombatFeatSelections(BlueprintsCache cache, BlueprintFeature feat)
        {
            if (cache == null || feat == null) return;
            var selectionIds = new[] { BlueprintRegistration.BasicFeatsId }
                .Concat(BlueprintRegistration.NativeCombatFeatSelectionIds);
            var selections = selectionIds
                .Select(id => cache.Load(BlueprintGuid.Parse(id)) as Kingmaker.Blueprints.Classes.Selection.BlueprintFeatureSelection)
                .Where(s => s != null)
                .ToArray();
            if (selections.Length > 0)
                T09CombatFeats.Append(selections, new[] { feat });
        }

        private static void LoadNativeDonors(BlueprintsCache cache)
        {
            if (cache == null) return;
            RockProjectile = cache.Load(BlueprintGuid.Parse(RockThrowProjectileId)) as BlueprintProjectile;
            HalberdProjectile = cache.Load(BlueprintGuid.Parse(HalberdProjectileId)) as BlueprintProjectile;
            var chainLightning = cache.Load(BlueprintGuid.Parse(ChainLightningId)) as BlueprintAbility;
            var chainSrc = chainLightning?.GetComponent<AbilityDeliverChain>();
            ChainLightningFirstProjectile = chainSrc?.ProjectileFirst;
            ChainLightningJumpProjectile = chainSrc?.Projectile ?? ChainLightningFirstProjectile;
            ColdIronEnchant = cache.Load(BlueprintGuid.Parse(ColdIronEnchantId)) as BlueprintWeaponEnchantment;
            SilverEnchant = cache.Load(BlueprintGuid.Parse(SilverEnchantId)) as BlueprintWeaponEnchantment;
            AdamantineEnchant = cache.Load(BlueprintGuid.Parse(AdamantineEnchantId)) as BlueprintWeaponEnchantment;
            GhostTouchWeaponEnchant = cache.Load(BlueprintGuid.Parse(GhostTouchWeaponEnchantId)) as BlueprintWeaponEnchantment;
            MithralArmorEnchant = cache.Load(BlueprintGuid.Parse(MithralArmorEnchantId)) as BlueprintArmorEnchantment;
            AdamantineArmorLightEnchant = cache.Load(BlueprintGuid.Parse(AdamantineArmorLightEnchantId)) as BlueprintArmorEnchantment;
            AdamantineArmorMediumEnchant = cache.Load(BlueprintGuid.Parse(AdamantineArmorMediumEnchantId)) as BlueprintArmorEnchantment;
            AdamantineArmorHeavyEnchant = cache.Load(BlueprintGuid.Parse(AdamantineArmorHeavyEnchantId)) as BlueprintArmorEnchantment;
            NauseatedBuff = cache.Load(BlueprintGuid.Parse(NauseatedBuffId)) as BlueprintBuff;
            ConstructTypeFeature = cache.Load(BlueprintGuid.Parse(ConstructTypeGuid)) as BlueprintFeature;
            UndeadTypeFeature = cache.Load(BlueprintGuid.Parse(UndeadTypeGuid)) as BlueprintFeature;
            ElementalSubtypeFeature = cache.Load(BlueprintGuid.Parse(ElementalSubtypeGuid)) as BlueprintFeature;

            iconBase = (cache.Load(BlueprintGuid.Parse(StoneCallIconId)) as BlueprintUnitFact)?.Icon;
            iconDropObject = iconBase;
            iconEquip = (cache.Load(BlueprintGuid.Parse(MagicWeaponGreaterIconId)) as BlueprintUnitFact)?.Icon ?? iconBase;
            iconDropWeapon = (cache.Load(BlueprintGuid.Parse(RainOfHalberdsIconId)) as BlueprintUnitFact)?.Icon ?? iconEquip;
            iconAmmo = (cache.Load(BlueprintGuid.Parse(ArrowIconId)) as BlueprintUnitFact)?.Icon ?? iconEquip;
            iconElec = (cache.Load(BlueprintGuid.Parse(ElecRayId)) as BlueprintUnitFact)?.Icon ?? iconDropObject;
        }

        private static BlueprintFeature MakeTalent(PsychicAssets f, string token, string name, string desc, Prerequisite req, Sprite icon)
        {
            var feat = f.Feature(token, name, desc, CopyData(req));
            feat.IsClassFeature = true;
            feat.Groups = new[] { FeatureGroup.Feat };
            if (icon != null) Set(feat, "m_Icon", icon);
            return feat;
        }

        private static BlueprintAbility MakeCreateVariant(
            PsychicAssets f,
            string token,
            string name,
            string desc,
            Sprite icon,
            string templateKey,
            bool isCustomSlot,
            int slotIndex)
        {
            bool isOffensive = templateKey == TemplateDropObject || templateKey == TemplateDropWeapon || templateKey == TemplateAcidSplash || templateKey == TemplatePlasmaCurrent
                || templateKey == TemplateAlterDestroy || templateKey == TemplateAlterForge || templateKey == TemplateAlterBurst;
            bool isPointArea = templateKey == TemplateGas || templateKey == TemplateAlterBurst;
            bool isAlterFlexible = SupportsAlterBurstMode(templateKey);
            var resLogic = new SpheresCreationResourceLogic { name = token + "ResLogic", FallbackTemplateKey = templateKey };
            Set(resLogic, "m_RequiredResource", Ref<BlueprintAbilityResourceReference>(SpheresCore.SpellPoolResource));
            Set(resLogic, "m_IsSpendResource", true);

            var school = IsAlterTemplate(templateKey) ? SpellSchool.Transmutation : SpellSchool.Conjuration;
            var ab = f.Ability(token, name, desc, AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Close,
                new SpellComponent { name = token + "SpellSchool", School = school },
                new SphereAbilityComponent
                {
                    name = token + "SphereComp",
                    SphereId = SphereIds.Creation,
                    IsDestructiveBlast = false,
                    IsCustomRegisteredSlot = isCustomSlot,
                    SlotShapeId = templateKey,
                    SlotIndex = slotIndex
                },
                resLogic,
                Run(new ContextActionSphereCreate { name = token + "Action", FallbackTemplateKey = templateKey }));

            if (templateKey == TemplateAcidSplash)
            {
                var projectile = CopyData(f.Native<BlueprintAbility>(ArrowIconId).GetComponent<AbilityDeliverProjectile>());
                projectile.name = token + "AcidArrow";
                projectile.NeedAttackRoll = false; // Splash uses Reflex, not a second attack roll.
                ab.ComponentsArray = ab.ComponentsArray.Concat(new BlueprintComponent[] { projectile }).ToArray();
            }
            if (isPointArea || (isAlterFlexible && isCustomSlot))
            {
                var radius = new AbilityAoERadius { name = token + "AreaPreview" };
                Set(radius, "m_Radius", new Kingmaker.Utility.Feet(isPointArea ? 10 : 0));
                SetEnum(radius, "m_TargetType", "Any");
                ab.ComponentsArray = ab.ComponentsArray.Concat(new BlueprintComponent[] { radius }).ToArray();
            }
            ab.CanTargetSelf = isAlterFlexible || !isOffensive || isPointArea;
            ab.CanTargetFriends = isAlterFlexible || !isOffensive || isPointArea;
            ab.CanTargetEnemies = isAlterFlexible || isOffensive || isPointArea;
            ab.CanTargetPoint = isPointArea;
            ab.EffectOnAlly = (isOffensive && !isPointArea && !isAlterFlexible) ? AbilityEffectOnUnit.None : (isPointArea ? AbilityEffectOnUnit.Harmful : AbilityEffectOnUnit.Helpful);
            ab.EffectOnEnemy = (isOffensive || isPointArea || isAlterFlexible) ? AbilityEffectOnUnit.Harmful : AbilityEffectOnUnit.None;
            ab.SpellResistance = false;
            ab.AvailableMetamagic = SphereDestruction.SphereAvailableMetamagic;
            if (icon != null) Set(ab, "m_Icon", icon);
            return ab;
        }

        private static void EnsureTalentEntriesRegistered()
        {
            bool HasBase(UnitDescriptor u) => u != null && BaseFeature != null && u.HasFact(BaseFeature);
            void Add(string token, string name, string desc, Func<BlueprintFeature> get, Func<UnitDescriptor, bool> req)
                => SphereTalentRegistry.Register(new SphereTalentEntry(token, SphereIds.Creation, name, desc, get, req));

            Add("CreationSphereFeature", "创造魔域（基础）",
                "解锁创造魔域与「创造」（临时装备、临时弹药、坠落造物与坠落武器）。", () => BaseFeature, u => u != null && !HasBase(u));
            Add("CreationTalentLarger", "扩大创造",
                "额外消耗 1 SP，单次创造的体积上限翻倍（每 CL 等效 2 个小型 / 1 个中型物体）。", () => LargerCreationTalent, HasBase);
            Add("CreationTalentLengthened", "延长创造",
                "额外消耗 1 SP，免专注持续时间提升为 1 小时/CL。", () => LengthenedCreationTalent, HasBase);
            Add("CreationTalentDistant", "增距创造（可学 2 次）",
                "将创造施法距离提升 1 档（近距→中距→远距），最多可学 2 次。", () => DistantCreationTalent, HasBase);
            Add("CreationTalentExpandedMaterials", "扩展材质（材质）",
                "CL 1 解锁石头，CL 5 基础金属，CL 10 贵金属（银），CL 15 特殊金属（寒铁/秘银）。", () => ExpandedMaterialsTalent, HasBase);
            Add("CreationTalentForceObject", "力场造物（材质）",
                "可制造无重量力场装备与物体，阻挡并伤害虚体生物。", () => ForceObjectTalent, HasBase);
            bool HasAnyMaterialTalent(UnitDescriptor u)
                => u != null && (
                    (ExpandedMaterialsTalent != null && u.HasFact(ExpandedMaterialsTalent))
                    || (ForceObjectTalent != null && u.HasFact(ForceObjectTalent))
                    || (AcidicCreationTalent != null && u.HasFact(AcidicCreationTalent))
                    || (PlasmaProductionTalent != null && u.HasFact(PlasmaProductionTalent))
                    || (GaseousGenerationTalent != null && u.HasFact(GaseousGenerationTalent))
                    || (FleshcraftTalent != null && u.HasFact(FleshcraftTalent))
                    || (MythicalMaterialTalent != null && u.HasFact(MythicalMaterialTalent)));

            Add("CreationTalentMythicalMaterial", "神话材质造师（材质）",
                "需任意（材质）天赋与 CL 15。解锁渊铀、精金、血汞（仅物质躯体）、虚铅、零晶、山铜、热漠石、冷漠石（计算体型与持续时间时 CL 减半）。", () => MythicalMaterialTalent,
                u => HasBase(u) && HasAnyMaterialTalent(u)
                     && SpheresRules.GetSphereCasterLevel(u, SphereIds.Creation) >= 15);
            Add("CreationTalentFleshcraft", "血肉塑造（材质）",
                "需任意（材质）天赋与 CL 10。可额外 +1 SP 使摧毁/修复/放大/缩小作用于活体生物（敌人强韧无效，友方跳过）；塑形增加目盲（永久且无效化盲感/盲视）、治愈目盲、2d6 体质伤害选项；联动物质躯体 +4 毒病豁免与 50% 护命。",
                () => FleshcraftTalent,
                u => HasBase(u) && HasAnyMaterialTalent(u)
                     && SpheresRules.GetSphereCasterLevel(u, SphereIds.Creation) >= 10);
            Add("CreationTalentMaterialBody", "物质躯体（改变）",
                "需任意（材质）天赋、「变更材质」与 CL 5。将自愿生物皮肤转化为固体材质，获得硬度 DR、天生武器材质与特殊材质效果（累计抵消 HP/in × max(1, CL/3) 后结束）；血汞改为法术等级 +1；联动血肉塑造 +4 毒病豁免与 50% 护命。",
                () => MaterialBodyTalent,
                u => HasBase(u) && HasAnyMaterialTalent(u)
                     && ChangeMaterialTalent != null && u.HasFact(ChangeMaterialTalent)
                     && SpheresRules.GetSphereCasterLevel(u, SphereIds.Creation) >= 5);
            Add("CreationTalentCreatedMomentum", "造势动量",
                "坠落造物与坠落武器的高度倍率由 ×1 提升至 ×2。", () => CreatedMomentumTalent, HasBase);
            Add("CreationTalentDivided", "分离创造",
                "坠落造物可一次投落多个同类物体；临时弹药提升至体积上限微型物体数；临时装备可同时创造两把不同的单手或轻型武器。", () => DividedCreationTalent, HasBase);
            Add("CreationTalentAcidic", "强酸创造（材质）",
                "额外消耗 1 SP 为造物/弹药涂酸（+1d6 酸蚀）；解锁「创造：泼酸」（2 SP，目标反射无效否则 1d6+1d6/2CL 每轮，每轮自动反射清除；+1 SP 兼覆脚下 5/10 尺酸池）；联动气体生成解锁强酸气体。",
                () => AcidicCreationTalent, HasBase);
            Add("CreationTalentPlasma", "等离子体制造（材质）",
                "额外消耗 1 点魔力可使造物/弹药附着火焰（+1d6 火焰）；并解锁「创造：电流」（1 SP，非魔法电流远程接触 1d6/2CL，扩大创造 +1 SP 为 1d6/CL，连锁 5 尺内其他敌人且每次传递 -1d6）。",
                () => PlasmaProductionTalent, HasBase);
            Add("CreationTalentGaseous", "气体生成（材质）",
                "解锁「创造：气体」：线性半径（CL1/5/9/13 对应 5/10/15/20 尺，扩大创造 +5 尺），支持烟雾、强酸气体、吸入式毒气（反胃）与易燃气体（受火引爆，(半径/5)×3d6 火焰），浓缩 +1 SP。",
                () => GaseousGenerationTalent, HasBase);
            Add("CreationTalentPotentAlteration", "强效变化（改变）",
                "解锁「改变：摧毁/修复」（1 SP，仅对构装体生效，1d6+CL）；并允许「放大/缩小」直接作用于生物体型。",
                () => PotentAlterationTalent, HasBase);
            Add("CreationTalentChangeMaterial", "变更材质（改变）",
                "解锁「改变：变更材质」，在体型上限内将目标穿戴的主手武器、副手武器、盔甲或盾牌中的一件临时替换为已解锁材质（仅保留一种材质附魔）。",
                () => ChangeMaterialTalent, HasBase);
            Add("CreationTalentForge", "塑形（改变）",
                "解锁「改变：塑形」（1 SP，无豁免）：造成 CL（最低 1）穿刺伤害；非飞行且足部有装备时移速减半持续 24h 或至接受治疗。",
                () => ForgeTalent, HasBase);
            Add("CreationTalentAlteringBurst", "改变爆发（改变）",
                "需「塑形」。解锁地面尖刺困难地形（10 尺 / +1 SP 20 尺，非飞行敌人受伤后移速减半 24h 或至受治疗）；并可作为群体范围开关叠加到其他改变能力上（10 尺半数体型上限、非魔法装备；+1 SP 扩至 20 尺常规上限，强效变化可含魔法装备；增距创造可指定目标点；可选仅盟友/仅敌人/不分敌友）。",
                () => AlteringBurstTalent, u => HasBase(u) && ForgeTalent != null && u.HasFact(ForgeTalent));
            Add("CreationTalentMagnifyMinimize", "放大/缩小（改变）",
                "放大或缩小穿戴护甲/衣物（优先护甲，改变爆发时同时生效；非魔法过小做 DC 12+材质硬度力量检定），配合强效变化可直接调整生物体型并逐级叠加属性调整（受体型上限限制）。",
                () => MagnifyMinimizeTalent, HasBase);
        }

        internal static BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex)
        {
            if (string.IsNullOrEmpty(templateKey) || slotIndex < 0 || slotIndex >= CustomSlotsCount) return null;
            return CustomSlots.TryGetValue(templateKey, out var arr) ? arr[slotIndex] : null;
        }
    }
}
