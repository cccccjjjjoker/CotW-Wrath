// Spheres of Power: Destruction Sphere (破坏魔域) & initial talents + custom spellbook slots.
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
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.Controllers.Projectiles;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.ResourceLinks;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UI.Common;
using Kingmaker.UI.UnitSettings;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Kingmaker.Visual;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using Kingmaker.Visual.HitSystem;
using Kingmaker.Visual.Particles;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using Kingmaker.Visual.Trails;
using TurnBased.Controllers;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereDestruction
    {
        internal const string ModuleName = "Spheres of Power: Destruction Sphere";
        internal const int CustomSlotsPerShape = 4;

        // Native donor GUIDs (used only for active spell FX / icons / deliveries)
        private const string FireballIconId = "2d81362af43aeac4387a3d4fced489c3";
        private const string FireDomainRayId = "4ecdf240d81533f47a5279f5075296b9";
        private const string AcidRayId = "435222be97067a447b2b40d3c58a058e";
        private const string ColdRayId = "7ef096fdc8394e149a9e8dced7576fee";
        private const string ElecRayId = "96ca3143601d6b242802655336620d91";
        private const string FireRayId = "cdb106d53c65bbc4086183d54c3b97c7";       // ScorchingRay
        private const string LightningBoltId = "d2cff9243a7ee804cb6d5be47af30c73"; // LightningBolt
        private const string SilverDartsId = "b0ffc8eaff404f2e9e0a3ee9f4c35486";   // SilverDarts
        private const string ConeLineProjectileId = "868f9126707bdc5428528dd492524d52";
        private const string ChainLightningId = "645558d63604747428d55f0dd3a4cb58";
        private const string TouchWeaponId = "bb337517547de1a4189518d404ec49d4";
        private const string BurningBuffId = "e92ecaa76b5db674fa5b0aaff5b21bc9";

        internal static BlueprintFeature BaseFeature { get; private set; }
        internal static BlueprintAbility BlastParent { get; private set; }
        internal static BlueprintAbility BlastRay { get; private set; }
        internal static BlueprintAbility BlastTouch { get; private set; }
        internal static BlueprintAbility BlastOrb { get; private set; }
        internal static BlueprintAbility BlastCone { get; private set; }
        internal static BlueprintAbility BlastLine { get; private set; }
        internal static BlueprintAbility BlastChain { get; private set; }
        internal static BlueprintAbility BlastEnergyAura { get; private set; }

        // Talents (passive features — no icons)
        internal static BlueprintFeature AcidBlastTalent { get; private set; }
        internal static BlueprintFeature FrostBlastTalent { get; private set; }
        internal static BlueprintFeature ElectricBlastTalent { get; private set; }
        internal static BlueprintFeature FireBlastTalent { get; private set; }
        internal static BlueprintFeature ForceBlastTalent { get; private set; }
        internal static BlueprintFeature SculptBlastTalent { get; private set; }
        internal static BlueprintFeature ExplosiveOrbTalent { get; private set; }
        internal static BlueprintFeature ChainBlastTalent { get; private set; }
        internal static BlueprintFeature EnergyAuraTalent { get; private set; }
        internal static BlueprintFeature ExtendedRangeTalent { get; private set; }
        internal static BlueprintFeature GatherEnergyTalent { get; private set; }
        internal static BlueprintFeature AdmixtureTalent { get; private set; }
        internal static BlueprintFeature CascadeFailureTalent { get; private set; }
        internal static BlueprintFeature CraftedBlastTalent { get; private set; }
        internal static BlueprintFeature FocusedBlastTalent { get; private set; }

        // Status buffs for blast types
        internal static BlueprintBuff AcidDotBuff { get; private set; }
        internal static BlueprintBuff FrostStaggeredBuff { get; private set; }
        internal static BlueprintBuff ElectricMetalDebuff { get; private set; }
        internal static BlueprintBuff FireBurningBuff { get; private set; }
        internal static BlueprintBuff ForceProneBuff { get; private set; }
        internal static BlueprintBuff CascadeFailureDebuff { get; private set; }
        internal static BlueprintBuff EnergyAuraBuff { get; private set; }

        // Custom spellbook slot blueprints keyed by shapeId -> array of CustomSlotsPerShape
        private static readonly Dictionary<string, BlueprintAbility[]> CustomSlots = new Dictionary<string, BlueprintAbility[]>();

        // Cached sprites for dynamic blast icons
        private static Sprite iconBludgeon;
        private static Sprite iconAcid;
        private static Sprite iconCold;
        private static Sprite iconElec;
        private static Sprite iconFire;
        private static Sprite iconForce;

        internal static readonly string[] BlastTypes = { "Bludgeoning", "Acid", "Cold", "Electricity", "Fire", "Force", "Attracting", "Alkali", "Adhesive", "Blinding", "Corrosive", "Drenching", "Freezing", "Blistering", "Incandescent", "Invigorating", "Gloom", "Gore", "Nether", "Radiant", "Searing", "Shock", "Shrapnel", "Stone", "Sweltering", "Tenebrous" };
        internal static readonly string[] BlastShapes = { "Ray", "Touch", "ExplosiveOrb", "SculptCone", "SculptLine", "Chain", "EnergyAura", "EnergySatellite", "EnergyStrike", "EnergySphere", "EnergyBeam", "Rebuff", "EnergyLeap", "EnergyWall", "BlastSalvo" };

        private static readonly List<SphereTalentEntry> TalentCatalogue = new List<SphereTalentEntry>();

        internal static IReadOnlyList<SphereTalentEntry> AllTalentEntries() => TalentCatalogue;

        internal static BlueprintFeature FindTalentByToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            return TalentCatalogue.FirstOrDefault(e => e.Token == token)?.GetFeature();
        }

        internal static BlueprintAbility GetCustomSlotBlueprint(string shapeId, int slotIndex)
        {
            if (string.IsNullOrEmpty(shapeId) || slotIndex < 0 || slotIndex >= CustomSlotsPerShape) return null;
            return CustomSlots.TryGetValue(shapeId, out var arr) ? arr[slotIndex] : null;
        }

        internal static Sprite GetBlastIcon(string typeId)
        {
            switch (typeId)
            {
                case "Acid":
                case "Alkali":
                case "Adhesive":
                case "Corrosive":
                    return iconAcid ?? iconBludgeon;
                case "Cold":
                case "Drenching":
                case "Freezing":
                    return iconCold ?? iconBludgeon;
                case "Electricity":
                case "Attracting":
                case "Shock":
                    return iconElec ?? iconBludgeon;
                case "Fire":
                case "Blistering":
                case "Incandescent":
                case "Searing":
                case "Sweltering":
                    return iconFire ?? iconBludgeon;
                case "Force":
                case "Invigorating":
                case "Gloom":
                case "Nether":
                case "Tenebrous":
                    return iconForce ?? iconBludgeon;
                case "Blinding":
                case "Radiant":
                case "Gore":
                case "Shrapnel":
                case "Stone":
                default: return iconBludgeon;
            }
        }

        internal static string BlastTypeLabel(string typeId)
        {
            switch (typeId)
            {
                case "Bludgeoning": return "基础钝击";
                case "Acid": return "强酸轰击";
                case "Cold": return "霜冻轰击";
                case "Electricity": return "电流轰击";
                case "Fire": return "火焰轰击";
                case "Force": return "力场轰击";
                case "Attracting": return "引电轰击";
                case "Alkali": return "碱性轰击";
                case "Adhesive": return "黏液轰击";
                case "Blinding": return "炫目轰击";
                case "Corrosive": return "腐蚀轰击";
                case "Drenching": return "浸寒轰击";
                case "Freezing": return "冻脆轰击";
                case "Blistering": return "暴晒轰击";
                case "Incandescent": return "炽日轰击";
                case "Invigorating": return "生机轰击";
                case "Gloom": return "暗蚀轰击";
                case "Gore": return "血腥轰击";
                case "Nether": return "冥魂轰击";
                case "Radiant": return "镭射轰击";
                case "Searing": return "灼热轰击";
                case "Shock": return "休克轰击";
                case "Shrapnel": return "碎片轰击";
                case "Stone": return "岩石轰击";
                case "Sweltering": return "酷热轰击";
                case "Tenebrous": return "晦暗轰击";
                default: return typeId;
            }
        }

        internal static string BlastShapeLabel(string shapeId)
        {
            switch (shapeId)
            {
                case "Ray": return "远程射线";
                case "Touch": return "近战接触";
                case "ExplosiveOrb": return "爆裂球体";
                case "SculptCone": return "雕刻锥形";
                case "SculptLine": return "雕刻线形";
                case "Chain": return "链式轰击";
                case "EnergyAura": return "能量光环";
                case "EnergySatellite": return "能量卫星";
                case "EnergyStrike": return "聚能打击";
                case "EnergySphere": return "能量法球";
                case "EnergyBeam": return "能量光束";
                case "Rebuff": return "斥退";
                case "EnergyLeap": return "能量跃迁";
                case "EnergyWall": return "能量墙";
                case "BlastSalvo": return "复数轰击";
                default: return shapeId;
            }
        }

        internal static bool HasBlastType(UnitDescriptor unit, string typeId)
        {
            if (unit == null) return false;
            switch (typeId)
            {
                case "Bludgeoning": return true;
                case "Acid": return AcidBlastTalent != null && unit.HasFact(AcidBlastTalent);
                case "Cold": return FrostBlastTalent != null && unit.HasFact(FrostBlastTalent);
                case "Electricity": return ElectricBlastTalent != null && unit.HasFact(ElectricBlastTalent);
                case "Fire": return FireBlastTalent != null && unit.HasFact(FireBlastTalent);
                case "Force": return ForceBlastTalent != null && unit.HasFact(ForceBlastTalent);
                case "Attracting": return AttractingBlastTalent != null && unit.HasFact(AttractingBlastTalent);
                case "Alkali": return AlkaliBlastTalent != null && unit.HasFact(AlkaliBlastTalent);
                case "Adhesive": return AdhesiveBlastTalent != null && unit.HasFact(AdhesiveBlastTalent);
                case "Blinding": return BlindingBlastTalent != null && unit.HasFact(BlindingBlastTalent);
                case "Corrosive": return CorrosiveBlastTalent != null && unit.HasFact(CorrosiveBlastTalent);
                case "Drenching": return DrenchingBlastTalent != null && unit.HasFact(DrenchingBlastTalent);
                case "Freezing": return FreezingBlastTalent != null && unit.HasFact(FreezingBlastTalent);
                case "Blistering": return BlisteringBlastTalent != null && unit.HasFact(BlisteringBlastTalent);
                case "Incandescent": return IncandescentBlastTalent != null && unit.HasFact(IncandescentBlastTalent);
                case "Invigorating": return InvigoratingBlastTalent != null && unit.HasFact(InvigoratingBlastTalent);
                case "Gloom": return GloomBlastTalent != null && unit.HasFact(GloomBlastTalent);
                case "Gore": return GoreBlastTalent != null && unit.HasFact(GoreBlastTalent);
                case "Nether": return NetherBlastTalent != null && unit.HasFact(NetherBlastTalent);
                case "Radiant": return RadiantBlastTalent != null && unit.HasFact(RadiantBlastTalent);
                case "Searing": return SearingBlastTalent != null && unit.HasFact(SearingBlastTalent);
                case "Shock": return ShockBlastTalent != null && unit.HasFact(ShockBlastTalent);
                case "Shrapnel": return ShrapnelBlastTalent != null && unit.HasFact(ShrapnelBlastTalent);
                case "Stone": return StoneBlastTalent != null && unit.HasFact(StoneBlastTalent);
                case "Sweltering": return SwelteringBlastTalent != null && unit.HasFact(SwelteringBlastTalent);
                case "Tenebrous": return TenebrousBlastTalent != null && unit.HasFact(TenebrousBlastTalent);
                default: return false;
            }
        }

        internal static SpellDescriptor GetBlastTypeDescriptor(string typeId)
        {
            switch (typeId)
            {
                case "Acid":
                case "Alkali":
                case "Adhesive":
                case "Corrosive":
                    return SpellDescriptor.Acid;
                case "Cold":
                case "Freezing":
                    return SpellDescriptor.Cold;
                case "Electricity":
                case "Attracting":
                case "Shock":
                    return SpellDescriptor.Electricity;
                case "Fire":
                case "Blistering":
                case "Searing":
                case "Sweltering":
                    return SpellDescriptor.Fire;
                case "Force":
                case "Invigorating":
                    return SpellDescriptor.Force;
                default: return SpellDescriptor.None;
            }
        }

        internal static SpellDescriptor GetRecipeSpellDescriptor(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return SpellDescriptor.None;
            string t1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            if (unit != null && !HasBlastType(unit, t1))
                t1 = "Bludgeoning";

            SpellDescriptor desc = GetBlastTypeDescriptor(t1);
            bool hasAdmixture = AdmixtureTalent != null && unit != null && unit.HasFact(AdmixtureTalent);
            if (hasAdmixture)
            {
                string t2 = recipe.GetSelection("BlastType2", "");
                if (!string.IsNullOrEmpty(t2) && t2 != t1 && HasBlastType(unit, t2))
                    desc |= GetBlastTypeDescriptor(t2);
            }
            return desc;
        }

        internal static SpellDescriptor GetBlastSpellDescriptor(UnitDescriptor unit, BlueprintAbility ability)
        {
            if (unit == null || ability?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true)
                return SpellDescriptor.None;
            var recipe = ResolveRecipe(unit, ability);
            return GetRecipeSpellDescriptor(unit, recipe);
        }

        internal static bool HasShape(UnitDescriptor unit, string shapeId)
        {
            if (unit == null) return false;
            switch (shapeId)
            {
                case "Ray":
                case "Touch":
                    return true;
                case "ExplosiveOrb":
                    return ExplosiveOrbTalent != null && unit.HasFact(ExplosiveOrbTalent);
                case "SculptCone":
                case "SculptLine":
                    return SculptBlastTalent != null && unit.HasFact(SculptBlastTalent);
                case "Chain":
                    return ChainBlastTalent != null && unit.HasFact(ChainBlastTalent);
                case "EnergyAura":
                    return EnergyAuraTalent != null && unit.HasFact(EnergyAuraTalent);
                case "EnergySatellite":
                    return EnergySatelliteTalent != null && unit.HasFact(EnergySatelliteTalent);
                case "EnergyStrike":
                    return EnergyStrikeTalent != null && unit.HasFact(EnergyStrikeTalent);
                case "EnergySphere":
                    return EnergySphereTalent != null && unit.HasFact(EnergySphereTalent);
                case "EnergyBeam":
                    return EnergyBeamTalent != null && unit.HasFact(EnergyBeamTalent);
                case "Rebuff":
                    return RebuffTalent != null && unit.HasFact(RebuffTalent);
                case "EnergyLeap":
                    return EnergyLeapTalent != null && unit.HasFact(EnergyLeapTalent);
                case "EnergyWall":
                    return EnergyWallTalent != null && unit.HasFact(EnergyWallTalent);
                case "BlastSalvo":
                    return BlastSalvoTalent != null && unit.HasFact(BlastSalvoTalent);
                default:
                    return false;
            }
        }

        internal static SphereAbilityRecipe ResolveRecipe(UnitDescriptor unit, BlueprintAbility ability, string fallbackShape = "Ray")
        {
            var part = unit?.Unit?.Get<UnitPartSpheres>();
            if (part == null) return CreateDefaultRecipe(fallbackShape);
            var comp = ability?.GetComponent<SphereAbilityComponent>();
            if (comp != null && comp.IsCustomRegisteredSlot)
            {
                var reg = part.FindRegisteredSpell(ability.AssetGuid);
                if (reg != null) return reg.GetEffectiveRecipe();
            }
            var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Destruction);
            var draft = provider != null ? part.GetDraftRecipe(unit, provider) : CreateDefaultRecipe(fallbackShape);
            if (!string.IsNullOrEmpty(fallbackShape))
            {
                var clone = draft.Clone();
                clone.TemplateKey = fallbackShape;
                return clone;
            }
            return draft;
        }

        internal static SphereAbilityRecipe CreateDefaultRecipe(string shapeId = "Ray")
        {
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = string.IsNullOrEmpty(shapeId) ? "Ray" : shapeId
            };
            r.SetSelection("BlastType1", "Bludgeoning");
            r.SetSelection("BlastType2", "");
            return r;
        }

        internal static void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return;
            recipe.SphereId = SphereIds.Destruction;
            if (string.IsNullOrEmpty(recipe.TemplateKey) || !HasShape(unit, recipe.TemplateKey))
                recipe.TemplateKey = "Ray";

            string t1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            if (string.IsNullOrEmpty(t1) || !HasBlastType(unit, t1))
                t1 = "Bludgeoning";
            recipe.SetSelection("BlastType1", t1);

            bool hasAdmixture = AdmixtureTalent != null && unit != null && unit.HasFact(AdmixtureTalent);
            string t2 = recipe.GetSelection("BlastType2", "");
            if (!hasAdmixture || string.IsNullOrEmpty(t2) || t2 == t1 || !HasBlastType(unit, t2))
                recipe.SetSelection("BlastType2", "");

            if (GatherEnergyTalent == null || unit == null || !unit.HasFact(GatherEnergyTalent))
                recipe.SetFlag("GatherEnergy", false);

            if (ExplosiveOrbTalent == null || unit == null || !unit.HasFact(ExplosiveOrbTalent) || recipe.TemplateKey != "ExplosiveOrb")
                recipe.SetFlag("ExpandOrb", false);

            if (PenetratingBlastTalent == null || unit == null || !unit.HasFact(PenetratingBlastTalent))
                recipe.SetFlag("PenetratingEmpower", false);

            if (GuidedBlastTalent == null || unit == null || !unit.HasFact(GuidedBlastTalent) || !IsAttackRollShape(recipe.TemplateKey))
                recipe.SetFlag("GuidedBlast", false);

            if (recipe.TemplateKey == "EnergySatellite")
            {
                recipe.SetFlag("GatherEnergy", false);
                recipe.SetFlag("EnhanceDamage", false);
                int maxSat = GetMaxSatellites(unit);
                if (maxSat <= 1)
                    recipe.SetFlag("MultiSatellite", false);
                if (recipe.HasFlag("MultiSatellite") && maxSat > 1)
                {
                    for (int i = 2; i <= maxSat; i++)
                    {
                        string k1 = GetSatelliteTypeKey(i, 1);
                        string v1 = recipe.GetSelection(k1, t1);
                        if (string.IsNullOrEmpty(v1) || !HasBlastType(unit, v1))
                            v1 = t1;
                        recipe.SetSelection(k1, v1);

                        string k2 = GetSatelliteTypeKey(i, 2);
                        string v2 = recipe.GetSelection(k2, "");
                        if (!hasAdmixture || string.IsNullOrEmpty(v2) || v2 == v1 || !HasBlastType(unit, v2))
                            recipe.SetSelection(k2, "");
                    }
                }
            }
            else
            {
                recipe.SetFlag("MultiSatellite", false);
            }

            if (recipe.TemplateKey != "EnergySphere")
                recipe.SetFlag("EnergySphereExtendDuration", false);

            if (recipe.TemplateKey != "Rebuff")
            {
                recipe.SetFlag("RebuffSwift", false);
                recipe.SetFlag("RebuffArea", false);
            }

            if (recipe.TemplateKey != "EnergyWall")
            {
                recipe.SetFlag("WallEnhanced", false);
                recipe.SetFlag("WallDome", false);
            }
            else if (recipe.HasFlag("WallDome") && recipe.HasFlag("WallEnhanced"))
            {
                recipe.SetFlag("WallEnhanced", false);
            }

            if (recipe.TemplateKey != "BlastSalvo")
            {
                recipe.SetFlag("SalvoEmpower", false);
                recipe.SetFlag("SalvoTouch", false);
            }

            SphereDestructionAdmixtureFeats.NormalizeBlastRecipe(unit, recipe);
        }

        internal static int CalculateRecipeCost(UnitDescriptor unit, SphereAbilityRecipe recipe, string overrideShape = null)
        {
            if (recipe == null) return 0;
            string shape = overrideShape ?? recipe.TemplateKey;
            if (shape == "EnergySatellite")
                return CalculateEnergySatelliteCost(unit, recipe);

            int cost = 0;
            if (recipe.HasFlag("EnhanceDamage")) cost += 1;
            string t1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            cost += GetBlastTypeExtraSpCost(t1);

            string activeAdmixFeat = SphereDestructionAdmixtureFeats.GetActiveMode(unit, recipe);
            if (!string.IsNullOrEmpty(activeAdmixFeat))
            {
                cost += SphereDestructionAdmixtureFeats.CalculateExtraSpCost(unit, recipe);
            }
            else
            {
                string t2 = recipe.GetSelection("BlastType2", "");
                bool hasAdmixture = AdmixtureTalent != null && unit != null && unit.HasFact(AdmixtureTalent)
                    && !string.IsNullOrEmpty(t2)
                    && t2 != t1
                    && HasBlastType(unit, t2);
                if (hasAdmixture)
                {
                    cost += 1;
                    cost += GetBlastTypeExtraSpCost(t2);
                }
            }

            if (shape == "SculptCone" || shape == "SculptLine" || shape == "Chain" || shape == "EnergyAura" || shape == "EnergyBeam" || shape == "EnergyLeap") cost += 1;
            else if (shape == "ExplosiveOrb" && recipe.HasFlag("ExpandOrb")) cost += 1;
            else if (shape == "EnergySphere" && recipe.HasFlag("EnergySphereExtendDuration")) cost += 1;
            else if (shape == "Rebuff")
            {
                if (recipe.HasFlag("RebuffSwift")) cost += 1;
                if (recipe.HasFlag("RebuffArea")) cost += 1;
            }
            else if (shape == "EnergyWall")
            {
                if (recipe.HasFlag("WallDome") || recipe.HasFlag("WallEnhanced")) cost += 1;
            }
            else if (shape == "BlastSalvo" && recipe.HasFlag("SalvoEmpower")) cost += 1;

            if (recipe.HasFlag("PenetratingEmpower") && PenetratingBlastTalent != null && unit != null && unit.HasFact(PenetratingBlastTalent))
                cost += 1;
            if (recipe.HasFlag("GuidedBlast") && GuidedBlastTalent != null && unit != null && unit.HasFact(GuidedBlastTalent) && IsAttackRollShape(shape))
                cost += 1;

            if (recipe.HasFlag("GatherEnergy") && GatherEnergyTalent != null && unit != null && unit.HasFact(GatherEnergyTalent))
                cost = Math.Max(0, cost - 1);

            return cost;
        }

        internal static string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return BaseDesc;
            string shapeId = string.IsNullOrEmpty(recipe.TemplateKey) ? "Ray" : recipe.TemplateKey;
            int cl = SpheresRules.s_TooltipOverrideCL ?? (unit != null ? SpheresRules.GetSphereCasterLevel(unit, SphereIds.Destruction) : 1);
            if (shapeId == "EnergySatellite")
            {
                int satDice = Math.Min(10, 1 + Math.Max(0, cl - 1) / 2);
                return DescribeEnergySatelliteRecipe(unit, recipe, cl, satDice);
            }
            bool enhanced = recipe.HasFlag("EnhanceDamage");
            int dice = enhanced ? Math.Max(2, cl) : Math.Min(10, 1 + Math.Max(0, cl - 1) / 2);
            int cost = CalculateRecipeCost(unit, recipe, shapeId);

            string t1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            string t2 = recipe.GetSelection("BlastType2", "");
            string typeStr = BlastTypeLabel(t1);
            string admixAddon = SphereDestructionAdmixtureFeats.DescribeAddon(unit, recipe);
            if (!string.IsNullOrEmpty(admixAddon))
                typeStr += " + " + admixAddon;
            else if (!string.IsNullOrEmpty(t2) && t2 != t1)
                typeStr += " + " + BlastTypeLabel(t2);

            string dmgText = shapeId == "EnergyAura" ? $"{dice} 点（最小伤害，{dice}d6 取 1）" : $"{dice}d6";
            SpellDescriptor descFlags = GetRecipeSpellDescriptor(unit, recipe);
            string descLine = descFlags != SpellDescriptor.None
                ? $"• 法术描述符：{UIUtilityTexts.GetSpellDescriptor(descFlags)}\n"
                : "";

            return $"破坏魔域自定义法术\n" +
                   $"• 形状：{BlastShapeLabel(shapeId)}\n" +
                   $"• 轰击类型：{typeStr}\n" +
                   descLine +
                   $"• 伤害：{dmgText}\n" +
                   $"• 魔力点消耗：{cost} SP";
        }

        internal static DestructionBlastPreset ResolvePreset(UnitDescriptor unit, BlueprintAbility ability)
        {
            var r = ResolveRecipe(unit, ability);
            return new DestructionBlastPreset
            {
                ShapeId = r.TemplateKey,
                BlastType1 = r.GetSelection("BlastType1", "Bludgeoning"),
                BlastType2 = r.GetSelection("BlastType2", ""),
                EnhanceDamage = r.HasFlag("EnhanceDamage"),
                GatherEnergy = r.HasFlag("GatherEnergy"),
                ExpandOrb = r.HasFlag("ExpandOrb")
            };
        }

        internal static int CalculatePresetCost(UnitDescriptor unit, DestructionBlastPreset preset, string overrideShape = null)
        {
            if (preset == null) return 0;
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = overrideShape ?? preset.ShapeId
            };
            r.SetSelection("BlastType1", preset.BlastType1);
            r.SetSelection("BlastType2", preset.BlastType2);
            r.SetFlag("EnhanceDamage", preset.EnhanceDamage);
            r.SetFlag("GatherEnergy", preset.GatherEnergy);
            r.SetFlag("ExpandOrb", preset.ExpandOrb);
            return CalculateRecipeCost(unit, r, overrideShape);
        }

        internal static string DescribePreset(UnitDescriptor unit, DestructionBlastPreset preset, string shapeId)
        {
            if (preset == null) return BaseDesc;
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = shapeId
            };
            r.SetSelection("BlastType1", preset.BlastType1);
            r.SetSelection("BlastType2", preset.BlastType2);
            r.SetFlag("EnhanceDamage", preset.EnhanceDamage);
            r.SetFlag("GatherEnergy", preset.GatherEnergy);
            r.SetFlag("ExpandOrb", preset.ExpandOrb);
            return DescribeRecipe(unit, r);
        }

        internal const Metamagic SphereAvailableMetamagic =
            Metamagic.Empower | Metamagic.Maximize | Metamagic.Quicken | Metamagic.Extend |
            Metamagic.Reach | Metamagic.CompletelyNormal | Metamagic.Persistent |
            Metamagic.Selective | Metamagic.Bolstered | Metamagic.Piercing | Metamagic.Intensified |
            PsychicCasting.Logical | TopplingSpell.Metamagic;

        private const string BaseDesc =
            "当你获得破坏魔域时，你获得「破坏轰击」。\n" +
            "以一个标准动作，你可以通过近战或远程接触攻击对近距（25尺 + 5尺/2CL）内的一个目标释放破坏轰击，造成 1d6 钝击伤害（每奇数施法者等级额外 +1d6，19 级达到 10d6）。\n" +
            "使用时可选择消耗 1 魔力点，将伤害提升至每施法者等级 1d6（至少 2d6）。破坏轰击受法术抗力影响。\n" +
            "可在魔域工作台（法术书界面按钮或 F8）中自由组合轰击形态、类型与增幅，并自定义命名登录至法术书（0~10 环）。";

        internal static void Register(BlueprintsCache cache)
        {
            EnsureCatalogueInitialized();
            SphereWorkbenchRegistry.RegisterProvider(new DestructionWorkbenchProvider());

            if (cache.Load(Id("DestructionSphereFeature")) is BlueprintFeature existing)
            {
                BaseFeature = existing;
                BlastParent = cache.Load(Id("DestructiveBlastParent")) as BlueprintAbility;
                BlastRay = cache.Load(Id("DestructiveBlastRay")) as BlueprintAbility;
                BlastTouch = cache.Load(Id("DestructiveBlastTouch")) as BlueprintAbility;
                BlastOrb = cache.Load(Id("DestructiveBlastOrb")) as BlueprintAbility;
                BlastCone = cache.Load(Id("DestructiveBlastCone")) as BlueprintAbility;
                BlastLine = cache.Load(Id("DestructiveBlastLine")) as BlueprintAbility;
                BlastChain = cache.Load(Id("DestructiveBlastChain")) as BlueprintAbility;
                BlastEnergyAura = cache.Load(Id("DestructiveBlastEnergyAura")) as BlueprintAbility;
                AcidBlastTalent = cache.Load(Id("DestructionTalentAcid")) as BlueprintFeature;
                FrostBlastTalent = cache.Load(Id("DestructionTalentFrost")) as BlueprintFeature;
                ElectricBlastTalent = cache.Load(Id("DestructionTalentElectric")) as BlueprintFeature;
                FireBlastTalent = cache.Load(Id("DestructionTalentFire")) as BlueprintFeature;
                ForceBlastTalent = cache.Load(Id("DestructionTalentForce")) as BlueprintFeature;
                SculptBlastTalent = cache.Load(Id("DestructionTalentSculpt")) as BlueprintFeature;
                ExplosiveOrbTalent = cache.Load(Id("DestructionTalentExplosiveOrb")) as BlueprintFeature;
                ChainBlastTalent = cache.Load(Id("DestructionTalentChain")) as BlueprintFeature;
                EnergyAuraTalent = cache.Load(Id("DestructionTalentEnergyAura")) as BlueprintFeature;
                ExtendedRangeTalent = cache.Load(Id("DestructionTalentExtendedRange")) as BlueprintFeature;
                GatherEnergyTalent = cache.Load(Id("DestructionTalentGatherEnergy")) as BlueprintFeature;
                AdmixtureTalent = cache.Load(Id("DestructionTalentAdmixture")) as BlueprintFeature;
                CascadeFailureTalent = cache.Load(Id("DestructionTalentCascadeFailure")) as BlueprintFeature;
                CraftedBlastTalent = cache.Load(Id("DestructionTalentCraftedBlast")) as BlueprintFeature;
                FocusedBlastTalent = cache.Load(Id("DestructionTalentFocusedBlast")) as BlueprintFeature;
                AcidDotBuff = cache.Load(Id("DestructionAcidDotBuff")) as BlueprintBuff;
                FrostStaggeredBuff = cache.Load(Id("DestructionFrostStaggeredBuff")) as BlueprintBuff;
                ElectricMetalDebuff = cache.Load(Id("DestructionElectricMetalDebuff")) as BlueprintBuff;
                FireBurningBuff = cache.Load(Id("DestructionFireBurningBuff")) as BlueprintBuff;
                ForceProneBuff = cache.Load(Id("DestructionForceProneBuff")) as BlueprintBuff;
                CascadeFailureDebuff = cache.Load(Id("DestructionCascadeFailureDebuff")) as BlueprintBuff;
                EnergyAuraBuff = cache.Load(Id("DestructionEnergyAuraBuff")) as BlueprintBuff;

                foreach (var shapeId in BlastShapes)
                {
                    var arr = new BlueprintAbility[CustomSlotsPerShape];
                    for (int i = 0; i < CustomSlotsPerShape; i++)
                        arr[i] = cache.Load(Id($"DestructionCustom_{shapeId}_{i}")) as BlueprintAbility;
                    CustomSlots[shapeId] = arr;
                }
                LoadEnergySatelliteCached(cache);
                LoadBatchTalentsCached(cache);
                LoadEnergeticResponseCached(cache);
                LoadEnergySphereCached(cache);
                LoadBatch2TalentsCached(cache);
                LoadEnergyBeamCached(cache);
                LoadRebuffAndLeapCached(cache);
                LoadBatch3TalentsCached(cache);
                LoadEnergyWallCached(cache);
                LoadBlastSalvoCached(cache);
                return;
            }

            var f = new PsychicAssets(cache);
            var fireball = f.Native<BlueprintAbility>(FireballIconId);
            var fireRay = f.Native<BlueprintAbility>(FireDomainRayId);
            var scorchingRay = f.Native<BlueprintAbility>(FireRayId);
            var lightningBolt = f.Native<BlueprintAbility>(LightningBoltId);
            var silverDarts = f.Native<BlueprintAbility>(SilverDartsId);
            var acidRay = f.Native<BlueprintAbility>(AcidRayId);
            var coldRay = f.Native<BlueprintAbility>(ColdRayId);
            var elecRay = f.Native<BlueprintAbility>(ElecRayId);
            var coneProj = f.Native<BlueprintProjectile>(ConeLineProjectileId);
            var chainLightning = f.Native<BlueprintAbility>(ChainLightningId);
            var touchWeapon = f.Native<BlueprintItemWeapon>(TouchWeaponId);
            var nativeBurn = f.Native<BlueprintBuff>(BurningBuffId);

            iconBludgeon = fireRay.Icon;
            iconAcid = acidRay.Icon;
            iconCold = coldRay.Icon;
            iconElec = elecRay.Icon;
            iconFire = fireball.Icon;
            iconForce = fireRay.Icon;

            // 1. Status buffs for blast types (keep buff icons for combat status bar clarity)
            AcidDotBuff = f.Buff("DestructionAcidDotBuff", "强酸腐蚀", "受到强酸轰击腐蚀，下回合开始时承受额外强酸伤害。",
                new DestructionAcidDotComponent { name = "DestructionAcidDotComp" });
            AcidDotBuff.Stacking = StackingType.Replace;
            if (acidRay.Icon != null) Set(AcidDotBuff, "m_Icon", acidRay.Icon);

            FrostStaggeredBuff = f.Buff("DestructionFrostStaggeredBuff", "霜冻恍惚", "受到霜冻轰击影响而恍惚 1 轮。",
                new AddCondition { name = "DestructionFrostStaggeredCond", Condition = UnitCondition.Staggered },
                new SpellDescriptorComponent { name = "DestructionFrostStaggeredDesc", Descriptor = SpellDescriptor.Cold });
            FrostStaggeredBuff.Stacking = StackingType.Replace;
            if (coldRay.Icon != null) Set(FrostStaggeredBuff, "m_Icon", coldRay.Icon);

            ElectricMetalDebuff = f.Buff("DestructionElectricMetalDebuff", "感电失衡", "因穿戴金属护甲受到电流轰击，AC 与豁免检定受到 -3 减值。",
                new AddStatBonus { name = "DestructionElecAC", Stat = StatType.AC, Value = -3, Descriptor = ModifierDescriptor.UntypedStackable },
                new AddStatBonus { name = "DestructionElecFort", Stat = StatType.SaveFortitude, Value = -3, Descriptor = ModifierDescriptor.UntypedStackable },
                new AddStatBonus { name = "DestructionElecRef", Stat = StatType.SaveReflex, Value = -3, Descriptor = ModifierDescriptor.UntypedStackable },
                new AddStatBonus { name = "DestructionElecWill", Stat = StatType.SaveWill, Value = -3, Descriptor = ModifierDescriptor.UntypedStackable });
            ElectricMetalDebuff.Stacking = StackingType.Replace;
            if (elecRay.Icon != null) Set(ElectricMetalDebuff, "m_Icon", elecRay.Icon);

            FireBurningBuff = f.Clone(nativeBurn, "DestructionFireBurningBuff", "火焰燃烧", "被火焰轰击点燃，每回合承受 1d6 火焰伤害，每轮可进行反射豁免扑灭。");
            FireBurningBuff.Stacking = StackingType.Replace;

            ForceProneBuff = f.Buff("DestructionForceProneBuff", "力场击倒", "被力场轰击击倒在地。",
                new AddCondition { name = "DestructionForceProneCond", Condition = UnitCondition.Prone });
            ForceProneBuff.Stacking = StackingType.Replace;
            if (fireRay.Icon != null) Set(ForceProneBuff, "m_Icon", fireRay.Icon);

            CascadeFailureDebuff = f.Buff("DestructionCascadeFailureDebuff", "倾泻破灭",
                "因受到破坏轰击伤害，在施法者下一轮结束前，对其破坏轰击的所有豁免检定承受 -1 减值（可叠加）。",
                new DestructionCascadeFailureComponent { name = "DestructionCascadeFailureComp" });
            CascadeFailureDebuff.Stacking = StackingType.Stack;
            if (fireball.Icon != null) Set(CascadeFailureDebuff, "m_Icon", fireball.Icon);

            EnergyAuraBuff = f.Buff("DestructionEnergyAuraBuff", "能量光环",
                "环绕破坏能量光环，持续相当于施法主属性调整值轮（至少 1 轮，可受延时超魔影响）。每回合结束时对周围 5 尺 + 5 尺/10 施法者等级内的敌对生物造成破坏轰击最小伤害（反射豁免可完全抵消）。",
                new DestructionEnergyAuraComponent { name = "DestructionEnergyAuraComp" });
            EnergyAuraBuff.Stacking = StackingType.Replace;
            if (fireball.Icon != null) Set(EnergyAuraBuff, "m_Icon", fireball.Icon);

            // 2. Destructive Blast delivery templates
            var scorchingDeliver = scorchingRay.GetComponent<AbilityDeliverProjectile>();
            var rayProj = scorchingDeliver != null
                ? CopyData(scorchingDeliver)
                : CopyData(fireRay.GetComponent<AbilityDeliverProjectile>());
            var rayProjRefs = Get(rayProj, "m_Projectiles") as BlueprintProjectileReference[];
            if (rayProjRefs != null && rayProjRefs.Length > 1)
                Set(rayProj, "m_Projectiles", new[] { rayProjRefs[0] });
            rayProj.UseMaxProjectilesCount = false;
            rayProj.DelayBetweenProjectiles = 0f;

            BlastRay = MakeBlastVariant(f, "DestructiveBlastRay", "破坏轰击：远程射线", BaseDesc, fireRay.Icon,
                AbilityRange.Close, isAoE: false, shapeId: "Ray", requiredFeature: null,
                isCustomSlot: false, slotIndex: -1, rayProj);
            BlastRay.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastRay.CanTargetEnemies = true;
            BlastRay.CanTargetFriends = true;
            BlastRay.CanTargetSelf = false;

            var touchDelivery = new AbilityDeliverTouch { name = "DestructiveBlastTouchDelivery" };
            Set(touchDelivery, "m_TouchWeapon", Ref<BlueprintItemWeaponReference>(touchWeapon));
            BlastTouch = MakeBlastVariant(f, "DestructiveBlastTouch", "破坏轰击：近战接触", BaseDesc, fireRay.Icon,
                AbilityRange.Touch, isAoE: false, shapeId: "Touch", requiredFeature: null,
                isCustomSlot: false, slotIndex: -1, touchDelivery);
            BlastTouch.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Touch;
            BlastTouch.CanTargetEnemies = true;
            BlastTouch.CanTargetFriends = true;
            BlastTouch.CanTargetSelf = false;

            // 3. Base Feature & Talents (NO icons on passive sphere/talent features)
            var variantsComp = new AbilityVariants { name = "DestructiveBlastVariants" };
            BlastParent = f.Ability("DestructiveBlastParent", "破坏轰击", BaseDesc,
                AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Close,
                variantsComp,
                new SpellComponent { name = "DestructiveBlastParentSpell", School = SpellSchool.Evocation },
                new SphereAbilityComponent { name = "DestructiveBlastParentSphere", SphereId = SphereIds.Destruction, IsDestructiveBlast = true });
            BlastParent.CanTargetEnemies = true;
            BlastParent.CanTargetFriends = true;
            BlastParent.CanTargetPoint = true;
            BlastParent.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            BlastParent.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            BlastParent.SpellResistance = true;
            BlastParent.AvailableMetamagic = SphereAvailableMetamagic;
            if (fireball.Icon != null) Set(BlastParent, "m_Icon", fireball.Icon);

            BaseFeature = f.Feature("DestructionSphereFeature", "破坏魔域", BaseDesc,
                new DestructionBaseSpellSyncComponent { name = "DestructionBaseSpellSync" });
            BaseFeature.IsClassFeature = true;
            BaseFeature.Groups = new[] { FeatureGroup.Feat };

            var reqBase = new PrerequisiteFeature { name = "ReqDestructionBase", Group = Prerequisite.GroupType.All };
            Set(reqBase, "m_Feature", Ref<BlueprintFeatureReference>(BaseFeature));

            AcidBlastTalent = MakeTalent(f, "DestructionTalentAcid", "强酸轰击（轰击类型）",
                "将破坏轰击改为造成强酸伤害。任何被你的强酸轰击伤害的生物在下一回合承受每伤害骰 1 点强酸伤害。",
                reqBase);

            FrostBlastTalent = MakeTalent(f, "DestructionTalentFrost", "霜冻轰击（轰击类型）",
                "将破坏轰击改为造成寒冷伤害。任何被霜冻轰击伤害的生物必须进行强韧豁免，未通过则恍惚 1 轮。",
                reqBase);

            ElectricBlastTalent = MakeTalent(f, "DestructionTalentElectric", "电流轰击（轰击类型）",
                "将破坏轰击改为造成电击伤害。此轰击在攻击穿金属盔甲或主要由金属组成的敌人，或此类敌人对此轰击进行豁免检定时，承受 -3 减值。",
                reqBase);

            FireBlastTalent = MakeTalent(f, "DestructionTalentFire", "火焰轰击（轰击类型）",
                "将破坏轰击改为造成火焰伤害。受到火焰轰击伤害的目标必须进行反射豁免，未通过则被点燃（每回合 1d6 火焰伤害）。",
                reqBase);

            ForceBlastTalent = MakeTalent(f, "DestructionTalentForce", "力场轰击（轰击类型）",
                "消耗 +1 魔力点，将破坏轰击改为造成力场伤害。任何被力场轰击伤害的生物必须进行反射豁免，未通过则倒地。",
                reqBase);

            SculptBlastTalent = MakeTalent(f, "DestructionTalentSculpt", "雕刻轰击（轰击形状）",
                "消耗 +1 魔力点，将破坏轰击变为近距（30 尺）锥形或中距（60 尺）线形（以自己为起点）。无需攻击检定，范围内目标可进行反射豁免减半。",
                reqBase);

            ExplosiveOrbTalent = MakeTalent(f, "DestructionTalentExplosiveOrb", "爆裂球体（轰击形状）",
                "在射程内任意一点引发 5 尺半径破坏轰击爆炸；可消耗 +1 魔力点将爆炸半径提升至 10 尺 + 5 尺/施法者等级。范围内目标可进行反射豁免减半。",
                reqBase);

            ExtendedRangeTalent = f.Feature("DestructionTalentExtendedRange", "轰击及远",
                "将你的破坏轰击射程提升 1 档（近距→中距→远距）。可多次选取（最多 2 次），效果叠加。",
                CopyData(reqBase));
            ExtendedRangeTalent.Ranks = 2;
            ExtendedRangeTalent.Groups = new[] { FeatureGroup.Feat };

            GatherEnergyTalent = MakeTalent(f, "DestructionTalentGatherEnergy", "聚集能量",
                "将破坏轰击的施法时间提升 1 档（标准动作→整轮动作），使本次破坏轰击的魔力点消耗降低 1 点（最低 0 点）。",
                reqBase);

            AdmixtureTalent = MakeTalent(f, "DestructionTalentAdmixture", "混合轰击（轰击类型）",
                "额外消耗 1 魔力点，在一次破坏轰击中同时应用两种轰击类型（伤害各占一半，并同时附加两者的效果）。",
                reqBase);

            CascadeFailureTalent = MakeTalent(f, "DestructionTalentCascadeFailure", "倾泻破灭",
                "当一个生物因你的破坏轰击受到伤害，在你的下一轮结束前，其对你的破坏轰击的所有豁免检定承受 -1 减值。如果目标在同一轮内多次受到你的破坏轰击伤害，此减值会叠加。",
                reqBase);

            CraftedBlastTalent = MakeTalent(f, "DestructionTalentCraftedBlast", "调整轰击",
                "当你使用未受轰击类型天赋修正的破坏轰击时，此轰击的伤害类型视为钝击、穿刺和挥砍，并且将所有骰出的 1 或 2 视为 3。",
                reqBase);

            FocusedBlastTalent = MakeTalent(f, "DestructionTalentFocusedBlast", "收束轰击",
                "当破坏轰击不被轰击形状天赋修正时，破坏轰击的每一个伤害骰都获得 +1 的额外伤害奖励。",
                reqBase);

            ChainBlastTalent = MakeTalent(f, "DestructionTalentChain", "链式轰击（轰击形状）",
                "额外消耗 1 魔力点，对至多 1 + 1/2 施法者等级（至少 2 个）目标依次进行远程接触攻击（每目标间距不超过 10 尺 + 5 尺/5 施法者等级，每个目标最多攻击 1 次）。若未命中、被法术抗力抵消或因豁免/免疫未能造成伤害，则链条中断。",
                reqBase);

            EnergyAuraTalent = MakeTalent(f, "DestructionTalentEnergyAura", "能量光环（轰击形状）",
                "以移动动作消耗 1 魔力点开启破坏能量光环，持续相当于施法主属性调整值轮。每回合结束时对自身周围 5 尺 + 5 尺/10 施法者等级内的所有敌对生物造成等同于破坏轰击最小伤害的伤害（反射豁免可完全抵消）。同时只能激活一个能量光环。",
                reqBase);

            // AoE Variants
            var fireballDeliverSrc = fireball.GetComponent<AbilityDeliverProjectile>();
            var orbProj = fireballDeliverSrc != null ? CopyData(fireballDeliverSrc) : null;
            if (orbProj != null)
            {
                orbProj.name = "DestructiveBlastOrbProjectile";
                orbProj.NeedAttackRoll = false;
                orbProj.UseMaxProjectilesCount = false;
                orbProj.DelayBetweenProjectiles = 0f;
            }
            var orbTargets = new AbilityTargetsAround { name = "DestructiveBlastOrbTargets" };
            Set(orbTargets, "m_Radius", new Feet(5));
            SetEnum(orbTargets, "m_TargetType", "Any");
            Set(orbTargets, "m_Condition", new ConditionsChecker { Conditions = Array.Empty<Condition>() });
            var orbComps = orbProj != null
                ? new BlueprintComponent[] { orbProj, orbTargets }
                : new BlueprintComponent[] { orbTargets };
            BlastOrb = MakeBlastVariant(f, "DestructiveBlastOrb", "破坏轰击：爆裂球体",
                "在目标点引爆破坏轰击（默认 5 尺半径，开启扩展后为 10 尺 + 5 尺/CL），范围内目标可进行反射豁免减半。",
                fireball.Icon, AbilityRange.Close, isAoE: true, shapeId: "ExplosiveOrb", requiredFeature: ExplosiveOrbTalent,
                isCustomSlot: false, slotIndex: -1, orbComps);
            BlastOrb.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastOrb.CanTargetPoint = true;
            BlastOrb.CanTargetEnemies = true;
            BlastOrb.CanTargetFriends = true;
            BlastOrb.CanTargetSelf = true;

            var coneDeliverSrc = silverDarts.GetComponent<AbilityDeliverProjectile>();
            if (coneDeliverSrc != null && coneDeliverSrc.Length.Meters > 0.1f)
                s_NativeConeBaseMeters = coneDeliverSrc.Length.Meters;
            var coneDelivery = coneDeliverSrc != null
                ? CopyData(coneDeliverSrc)
                : new AbilityDeliverProjectile { name = "DestructiveBlastConeDelivery" };
            coneDelivery.name = "DestructiveBlastConeDelivery";
            coneDelivery.Type = AbilityProjectileType.Cone;
            Set(coneDelivery, "m_Length", new Feet(30));
            Set(coneDelivery, "m_LineWidth", new Feet(5));
            if (coneDeliverSrc == null)
                Set(coneDelivery, "m_Projectiles", new[] { Ref<BlueprintProjectileReference>(coneProj) });
            BlastCone = MakeBlastVariant(f, "DestructiveBlastCone", "破坏轰击：雕刻锥形",
                "消耗 +1 魔力点，释放 30 尺锥形破坏轰击。无需攻击检定，范围内目标可进行反射豁免减半。",
                fireball.Icon, AbilityRange.Projectile, isAoE: true, shapeId: "SculptCone", requiredFeature: SculptBlastTalent,
                isCustomSlot: false, slotIndex: -1, coneDelivery);
            BlastCone.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastCone.CanTargetPoint = true;
            BlastCone.CanTargetEnemies = true;
            BlastCone.CanTargetFriends = true;

            var lineDeliverSrc = lightningBolt.GetComponent<AbilityDeliverProjectile>();
            if (lineDeliverSrc != null && lineDeliverSrc.Length.Meters > 0.1f)
                s_NativeLineBaseMeters = lineDeliverSrc.Length.Meters;
            var lineDelivery = lineDeliverSrc != null
                ? CopyData(lineDeliverSrc)
                : new AbilityDeliverProjectile { name = "DestructiveBlastLineDelivery" };
            lineDelivery.name = "DestructiveBlastLineDelivery";
            lineDelivery.Type = AbilityProjectileType.Line;
            Set(lineDelivery, "m_Length", new Feet(60));
            Set(lineDelivery, "m_LineWidth", new Feet(5));
            if (lineDeliverSrc == null)
                Set(lineDelivery, "m_Projectiles", new[] { Ref<BlueprintProjectileReference>(coneProj) });
            BlastLine = MakeBlastVariant(f, "DestructiveBlastLine", "破坏轰击：雕刻线形",
                "消耗 +1 魔力点，释放 60 尺线形破坏轰击。无需攻击检定，范围内目标可进行反射豁免减半。",
                fireball.Icon, AbilityRange.Projectile, isAoE: true, shapeId: "SculptLine", requiredFeature: SculptBlastTalent,
                isCustomSlot: false, slotIndex: -1, lineDelivery);
            BlastLine.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastLine.CanTargetPoint = true;
            BlastLine.CanTargetEnemies = true;
            BlastLine.CanTargetFriends = true;

            var chainSrc = chainLightning.GetComponent<AbilityDeliverChain>();
            BlueprintProjectile chainFirstProj = chainSrc?.ProjectileFirst ?? (rayProjRefs != null && rayProjRefs.Length > 0 ? rayProjRefs[0]?.Get() : null);
            BlueprintProjectile chainJumpProj = chainSrc?.Projectile ?? chainFirstProj;
            var chainDelivery = new AbilityDeliverDestructionChain
            {
                name = "DestructiveBlastChainDelivery",
                ProjectileFirstRef = Ref<BlueprintProjectileReference>(chainFirstProj),
                ProjectileRef = Ref<BlueprintProjectileReference>(chainJumpProj)
            };
            BlastChain = MakeBlastVariant(f, "DestructiveBlastChain", "破坏轰击：链式轰击",
                "消耗 +1 魔力点，对至多 1 + 1/2 CL（至少 2 个）目标依次进行远程接触攻击（间距不超过 10 尺 + 5 尺/5 CL）。未命中、被法术抗力抵消或未造成伤害时链条中断。",
                elecRay.Icon ?? fireball.Icon, AbilityRange.Close, isAoE: false, shapeId: "Chain", requiredFeature: ChainBlastTalent,
                isCustomSlot: false, slotIndex: -1, chainDelivery);
            BlastChain.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastChain.CanTargetEnemies = true;
            BlastChain.CanTargetFriends = true;
            BlastChain.CanTargetSelf = false;

            BlastEnergyAura = MakeBlastVariant(f, "DestructiveBlastEnergyAura", "破坏轰击：能量光环",
                "以移动动作消耗 +1 魔力点开启破坏能量光环，每回合结束时对 5 尺 + 5 尺/10 CL 内敌对目标造成最小破坏轰击伤害（反射豁免可抵消），持续施法主属性调整值轮。",
                fireball.Icon, AbilityRange.Personal, isAoE: false, shapeId: "EnergyAura", requiredFeature: EnergyAuraTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergyAura.ActionType = UnitCommand.CommandType.Move;
            BlastEnergyAura.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Self;
            BlastEnergyAura.CanTargetEnemies = false;
            BlastEnergyAura.CanTargetFriends = false;
            BlastEnergyAura.CanTargetPoint = false;
            BlastEnergyAura.CanTargetSelf = true;
            BlastEnergyAura.EffectOnEnemy = AbilityEffectOnUnit.None;
            BlastEnergyAura.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            BlastEnergyAura.SpellResistance = false;

            RegisterEnergySatelliteBlueprints(cache, f, reqBase, fireball, fireRay, rayProj);
            RegisterBatchTalentsBlueprints(f, reqBase, acidRay, elecRay, fireRay);
            RegisterEnergeticResponseBlueprints(f, reqBase, fireRay, touchWeapon);
            RegisterEnergySphereBlueprints(f, reqBase, fireball, fireRay);
            RegisterBatch2TalentsBlueprints(f, reqBase, acidRay, coldRay, fireRay, fireball);
            RegisterEnergyBeamBlueprints(f, reqBase, fireRay);
            RegisterRebuffAndLeapBlueprints(f, reqBase, fireball, fireRay);
            RegisterBatch3TalentsBlueprints(f, reqBase, acidRay, elecRay, fireRay, fireball);
            RegisterEnergyWallBlueprints(f, reqBase, fireball, fireRay);
            RegisterBlastSalvoBlueprints(f, reqBase, fireRay, fireball, rayProj);

            var children = new[] { BlastRay, BlastTouch, BlastOrb, BlastCone, BlastLine, BlastChain, BlastEnergyAura, BlastEnergySatellite, BlastEnergyStrike, BlastEnergySphere, BlastEnergyBeam, BlastRebuff, BlastEnergyLeap, BlastEnergyWall, BlastSalvo };
            Set(variantsComp, "m_Variants", children.Select(Ref<BlueprintAbilityReference>).ToArray());
            foreach (var child in children)
                Set(child, "m_Parent", Ref<BlueprintAbilityReference>(BlastParent));

            // 4. Pre-register custom spellbook slots (Spell type) for each shape
            CustomSlots.Clear();
            foreach (var shapeId in BlastShapes)
            {
                var arr = new BlueprintAbility[CustomSlotsPerShape];
                for (int i = 0; i < CustomSlotsPerShape; i++)
                {
                    BlueprintComponent[] deliveries = null;
                    AbilityRange rng = AbilityRange.Close;
                    bool isAoE = false;
                    bool canTargetPoint = false;
                    bool canTargetSelf = false;
                    Sprite slotIcon = fireball.Icon;

                    if (shapeId == "Ray")
                    {
                        deliveries = new BlueprintComponent[] { CopyData(rayProj) };
                        slotIcon = fireRay.Icon;
                    }
                    else if (shapeId == "Touch")
                    {
                        deliveries = new BlueprintComponent[] { CopyData(touchDelivery) };
                        rng = AbilityRange.Touch;
                        slotIcon = fireRay.Icon;
                    }
                    else if (shapeId == "ExplosiveOrb")
                    {
                        deliveries = orbProj != null
                            ? new BlueprintComponent[] { CopyData(orbProj), CopyData(orbTargets) }
                            : new BlueprintComponent[] { CopyData(orbTargets) };
                        isAoE = true;
                        canTargetPoint = true;
                        canTargetSelf = true;
                    }
                    else if (shapeId == "SculptCone")
                    {
                        deliveries = new BlueprintComponent[] { CopyData(coneDelivery) };
                        rng = AbilityRange.Projectile;
                        isAoE = true;
                        canTargetPoint = true;
                    }
                    else if (shapeId == "SculptLine")
                    {
                        deliveries = new BlueprintComponent[] { CopyData(lineDelivery) };
                        rng = AbilityRange.Projectile;
                        isAoE = true;
                        canTargetPoint = true;
                    }
                    else if (shapeId == "Chain")
                    {
                        deliveries = new BlueprintComponent[] { CopyData(chainDelivery) };
                        slotIcon = elecRay.Icon ?? fireball.Icon;
                    }
                    else if (shapeId == "EnergySatellite")
                    {
                        deliveries = null;
                        rng = AbilityRange.Personal;
                        canTargetSelf = true;
                        slotIcon = VengefulCometsIcon ?? fireball.Icon;
                    }
                    else if (shapeId == "EnergyStrike")
                    {
                        deliveries = null;
                        rng = AbilityRange.Weapon;
                        canTargetSelf = false;
                        slotIcon = fireRay.Icon;
                    }
                    else if (shapeId == "EnergySphere")
                    {
                        deliveries = null;
                        rng = AbilityRange.Close;
                        canTargetPoint = true;
                        canTargetSelf = true;
                        slotIcon = fireball.Icon;
                    }
                    else if (shapeId == "EnergyBeam")
                    {
                        deliveries = null;
                        rng = AbilityRange.Close;
                        isAoE = true;
                        canTargetPoint = true;
                        canTargetSelf = false;
                        slotIcon = fireRay.Icon;
                    }
                    else if (shapeId == "Rebuff")
                    {
                        deliveries = null;
                        rng = AbilityRange.Close;
                        isAoE = false;
                        canTargetPoint = false;
                        canTargetSelf = true;
                        slotIcon = fireRay.Icon;
                    }
                    else if (shapeId == "EnergyLeap")
                    {
                        deliveries = null;
                        rng = AbilityRange.Close;
                        isAoE = true;
                        canTargetPoint = true;
                        canTargetSelf = false;
                        slotIcon = fireball.Icon;
                    }
                    else if (shapeId == "EnergyWall")
                    {
                        deliveries = null;
                        rng = AbilityRange.Close;
                        isAoE = true;
                        canTargetPoint = true;
                        canTargetSelf = true;
                        slotIcon = fireball.Icon;
                    }
                    else if (shapeId == "BlastSalvo")
                    {
                        var salvoSrc = BlastSalvo?.GetComponent<AbilityDeliverDestructionSalvo>();
                        deliveries = salvoSrc != null ? new BlueprintComponent[] { CopyData(salvoSrc) } : null;
                        rng = AbilityRange.Close;
                        isAoE = false;
                        canTargetPoint = false;
                        canTargetSelf = false;
                        slotIcon = fireRay.Icon;
                    }
                    else // EnergyAura
                    {
                        deliveries = null;
                        rng = AbilityRange.Personal;
                        canTargetSelf = true;
                    }

                    var slotAb = deliveries != null
                        ? MakeBlastVariant(f, $"DestructionCustom_{shapeId}_{i}",
                            $"自定义破坏轰击 ({BlastShapeLabel(shapeId)} #{i + 1})",
                            BaseDesc, slotIcon, rng, isAoE, shapeId, requiredFeature: null,
                            isCustomSlot: true, slotIndex: i, deliveries)
                        : MakeBlastVariant(f, $"DestructionCustom_{shapeId}_{i}",
                            $"自定义破坏轰击 ({BlastShapeLabel(shapeId)} #{i + 1})",
                            BaseDesc, slotIcon, rng, isAoE, shapeId, requiredFeature: null,
                            isCustomSlot: true, slotIndex: i);
                    slotAb.Type = AbilityType.Spell;
                    if (shapeId == "EnergyAura" || shapeId == "EnergySatellite")
                    {
                        slotAb.ActionType = shapeId == "EnergyAura" ? UnitCommand.CommandType.Move : UnitCommand.CommandType.Standard;
                        slotAb.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Self;
                        slotAb.CanTargetEnemies = false;
                        slotAb.CanTargetFriends = false;
                        slotAb.CanTargetPoint = false;
                        slotAb.CanTargetSelf = true;
                        slotAb.EffectOnEnemy = AbilityEffectOnUnit.None;
                        slotAb.EffectOnAlly = AbilityEffectOnUnit.Helpful;
                        slotAb.SpellResistance = false;
                    }
                    else if (shapeId == "Rebuff")
                    {
                        slotAb.ActionType = UnitCommand.CommandType.Standard;
                        slotAb.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
                        slotAb.CanTargetEnemies = false;
                        slotAb.CanTargetFriends = true;
                        slotAb.CanTargetPoint = false;
                        slotAb.CanTargetSelf = true;
                        slotAb.EffectOnEnemy = AbilityEffectOnUnit.None;
                        slotAb.EffectOnAlly = AbilityEffectOnUnit.Helpful;
                        slotAb.SpellResistance = false;
                    }
                    else if (shapeId == "EnergyLeap")
                    {
                        slotAb.ActionType = UnitCommand.CommandType.Standard;
                        slotAb.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
                        slotAb.CanTargetEnemies = true;
                        slotAb.CanTargetFriends = false;
                        slotAb.CanTargetPoint = true;
                        slotAb.CanTargetSelf = false;
                        slotAb.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                        slotAb.EffectOnAlly = AbilityEffectOnUnit.None;
                        slotAb.SpellResistance = false;
                    }
                    else if (shapeId == "EnergyWall")
                    {
                        slotAb.ActionType = UnitCommand.CommandType.Standard;
                        slotAb.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
                        slotAb.CanTargetEnemies = true;
                        slotAb.CanTargetFriends = true;
                        slotAb.CanTargetPoint = true;
                        slotAb.CanTargetSelf = true;
                        slotAb.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                        slotAb.EffectOnAlly = AbilityEffectOnUnit.Harmful;
                        slotAb.SpellResistance = false;
                    }
                    else
                    {
                        slotAb.Animation = shapeId == "Touch"
                            ? UnitAnimationActionCastSpell.CastAnimationStyle.Touch
                            : UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
                        slotAb.CanTargetEnemies = true;
                        slotAb.CanTargetFriends = true;
                        slotAb.CanTargetPoint = canTargetPoint;
                        slotAb.CanTargetSelf = canTargetSelf;
                    }
                    arr[i] = slotAb;
                }
                CustomSlots[shapeId] = arr;
            }

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            SpheresCore.SyncTalentSelections();
        }

        private static void EnsureCatalogueInitialized()
        {
            if (TalentCatalogue.Count > 0) return;
            bool HasBase(UnitDescriptor u) => u != null && BaseFeature != null && u.HasFact(BaseFeature);

            void AddEntry(SphereTalentEntry entry)
            {
                TalentCatalogue.Add(entry);
                SphereTalentRegistry.Register(entry);
            }

            AddEntry(new SphereTalentEntry("DestructionSphereFeature", SphereIds.Destruction, "破坏魔域（基础）",
                "解锁破坏魔域与基础破坏轰击能力。", () => BaseFeature, u => u != null && !HasBase(u)));
            AddEntry(new SphereTalentEntry("DestructionTalentAcid", SphereIds.Destruction, "强酸轰击（轰击类型）",
                "将破坏轰击改为造成强酸伤害，下回合额外承受每骰 1 点强酸伤害。", () => AcidBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentFrost", SphereIds.Destruction, "霜冻轰击（轰击类型）",
                "将破坏轰击改为造成寒冷伤害，强韧豁免未通过则恍惚 1 轮。", () => FrostBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentElectric", SphereIds.Destruction, "电流轰击（轰击类型）",
                "将破坏轰击改为造成电击伤害，穿金属盔甲或主要由金属组成的敌人对抗此轰击承受 -3 减值。", () => ElectricBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentFire", SphereIds.Destruction, "火焰轰击（轰击类型）",
                "将破坏轰击改为造成火焰伤害，反射豁免未通过则被点燃（每轮 1d6）。", () => FireBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentForce", SphereIds.Destruction, "力场轰击（轰击类型）",
                "消耗 +1 SP 造成力场伤害，反射豁免未通过则倒地。", () => ForceBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentSculpt", SphereIds.Destruction, "雕刻轰击（轰击形状）",
                "消耗 +1 SP 将轰击变为 30 尺锥形或 60 尺线形（反射减半）。", () => SculptBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentExplosiveOrb", SphereIds.Destruction, "爆裂球体（轰击形状）",
                "在目标点引发 5 尺半径爆炸（反射减半），可 +1 SP 扩展为 10 尺 + 5 尺/CL。", () => ExplosiveOrbTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentChain", SphereIds.Destruction, "链式轰击（轰击形状）",
                "额外消耗 1 SP，对至多 1 + 1/2 CL（至少 2 个）目标依次进行远程接触攻击（间距不超过 10 尺 + 5 尺/5 CL），未命中、被抗力或未造成伤害则中断。", () => ChainBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentEnergyAura", SphereIds.Destruction, "能量光环（轰击形状）",
                "移动动作 +1 SP 开启，每回合结束对 5 尺 + 5 尺/10 CL 内敌对生物造成最小轰击伤害（反射豁免抵消），持续施法主属性调整值轮。", () => EnergyAuraTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentEnergySatellite", SphereIds.Destruction, "能量卫星（轰击形状）",
                "消耗 1 SP 凝聚 1 颗环绕自身的能量卫星（每 10 CL 上限 +1，持续 1 分钟/CL）。可整轮一次凝聚上限数量并分别指定类型。迅捷动作发射 1 颗或标准动作齐射全部（射程 5 + 5/2 CL 尺，反射豁免减半）。不可与聚集能量或强化伤害并用。", () => EnergySatelliteTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentExtendedRange", SphereIds.Destruction, "轰击及远（可学 2 次）",
                "将破坏轰击射程提升 1 档（近距→中距→远距），最多可学 2 次。", () => ExtendedRangeTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentGatherEnergy", SphereIds.Destruction, "聚集能量",
                "施法时间提升为整轮动作，使本次轰击魔力点消耗 -1（最低 0）。", () => GatherEnergyTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentAdmixture", SphereIds.Destruction, "混合轰击（轰击类型）",
                "额外消耗 +1 SP，同时融合两种轰击类型（伤害各半、效果叠加）。", () => AdmixtureTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentCascadeFailure", SphereIds.Destruction, "倾泻破灭",
                "目标因破坏轰击受伤后，在你的下一轮结束前对你破坏轰击的豁免承受 -1 减值（可叠加）。", () => CascadeFailureTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentCraftedBlast", SphereIds.Destruction, "调整轰击",
                "未受轰击类型天赋修正的破坏轰击视为钝击、穿刺与挥砍伤害，且骰出的 1 或 2 视为 3。", () => CraftedBlastTalent, HasBase));
            AddEntry(new SphereTalentEntry("DestructionTalentFocusedBlast", SphereIds.Destruction, "收束轰击",
                "未受轰击形状天赋修正的破坏轰击每个伤害骰获得 +1 额外伤害。", () => FocusedBlastTalent, HasBase));
            RegisterBatchCatalogueEntries(AddEntry, HasBase);
            RegisterEnergeticResponseCatalogueEntries(AddEntry, HasBase);
            RegisterEnergySphereCatalogueEntries(AddEntry, HasBase);
            RegisterBatch2CatalogueEntries(AddEntry, HasBase);
            RegisterEnergyBeamCatalogueEntries(AddEntry, HasBase);
            RegisterRebuffAndLeapCatalogueEntries(AddEntry, HasBase);
            RegisterBatch3CatalogueEntries(AddEntry, HasBase);
            RegisterEnergyWallCatalogueEntries(AddEntry, HasBase);
            RegisterBlastSalvoCatalogueEntries(AddEntry, HasBase);
        }

        private static BlueprintFeature MakeTalent(PsychicAssets f, string token, string name, string desc, Prerequisite req)
        {
            var feat = f.Feature(token, name, desc, CopyData(req));
            feat.IsClassFeature = true;
            feat.Groups = new[] { FeatureGroup.Feat };
            return feat;
        }

        private static BlueprintAbility MakeBlastVariant(
            PsychicAssets f,
            string token,
            string name,
            string desc,
            UnityEngine.Sprite icon,
            AbilityRange range,
            bool isAoE,
            string shapeId,
            BlueprintFeature requiredFeature,
            bool isCustomSlot,
            int slotIndex,
            params BlueprintComponent[] delivery)
        {
            var resLogic = new SpheresDestructionResourceLogic { name = token + "ResLogic", ShapeId = shapeId };
            Set(resLogic, "m_RequiredResource", Ref<BlueprintAbilityResourceReference>(SpheresCore.SpellPoolResource));
            Set(resLogic, "m_IsSpendResource", true);
            var comps = new List<BlueprintComponent>
            {
                new SpellComponent { name = token + "SpellSchool", School = SpellSchool.Evocation },
                new SphereAbilityComponent
                {
                    name = token + "SphereComp",
                    SphereId = SphereIds.Destruction,
                    IsDestructiveBlast = true,
                    IsCustomRegisteredSlot = isCustomSlot,
                    SlotShapeId = shapeId,
                    SlotIndex = slotIndex
                },
                resLogic,
                Run(new ContextActionDestructiveBlast { name = token + "Action", IsAoE = isAoE, ShapeId = shapeId })
            };
            if (!isCustomSlot)
            {
                comps.Add(new DestructionShapeVisibility
                {
                    name = token + "Visibility",
                    RequiredFeature = requiredFeature != null ? Ref<BlueprintFeatureReference>(requiredFeature) : null
                });
            }
            comps.AddRange(delivery);

            var ab = f.Ability(token, name, desc, AbilityType.Spell, UnitCommand.CommandType.Standard, range, comps.ToArray());
            ab.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            ab.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            ab.SpellResistance = true;
            ab.AvailableMetamagic = SphereAvailableMetamagic;
            if (icon != null) Set(ab, "m_Icon", icon);
            return ab;
        }
    }
}
