// Spheres of Power (魔域体系) core rules, Spell Pool, Casting Traditions, Spheres Spellbook, and runtime hooks.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Rest;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.UI.Common;
using Kingmaker.Utility;
using Newtonsoft.Json;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class SpheresCore
    {
        internal const string ModuleName = "Spheres of Power: Core & Wizard Tradition";

        private const string SpellPoolDesc =
            "魔力池（Spell Pool）：魔力池上限等于「域法职业总等级 + 施法主属性调整值 + 通用缺陷奖励魔力点」（至少为 1），每日休息 8 小时恢复。\n" +
            "可在法术书界面点击「魔域工作台 (P)」或直接按 P 打开魔域管理面板，配置魔道源流、分配准备魔力点，并将自定义的魔域能力登录至法术书（0~10 环）。";

        private const string BonusTalentsDesc =
            "所有角色首次获得具备魔域施法能力的职业等级时，额外获得 2 点魔域天赋与 1 个魔道源流（可在魔域工作台 P 中自由定制优势与缺陷）。";

        internal static BlueprintAbilityResource SpellPoolResource { get; private set; }
        internal static BlueprintFeature CasterFoundationFeature { get; private set; }
        internal static BlueprintFeature ExtraMagicTalentFeat { get; private set; }
        internal static BlueprintFeatureSelection MagicTalentSelection { get; private set; }
        internal static BlueprintFeatureSelection ExtraMagicTalentSelection { get; private set; }
        internal static BlueprintFeature DestructionFocusFeature { get; private set; }
        internal static BlueprintSpellbook SpheresSpellbook { get; private set; }

        private static readonly BlueprintGuid[] SilenceBuffIds =
        {
            BlueprintGuid.Parse("e4b8a158e8aabfe41b5e0bd334d8c386"), // ThrowingAxeOfSilenceBuff
            Id("SilenceBuff"),
            BlueprintGuid.Parse("73e09d4c3e3a4d918988a0aae069f372")  // SlaughteringSilenceBuff
        };

        internal static bool HasDestructionSphere(UnitDescriptor unit)
            => unit != null && SphereDestruction.BaseFeature != null && unit.HasFact(SphereDestruction.BaseFeature);

        internal static bool HasEnhancementSphere(UnitDescriptor unit)
            => unit != null && SphereEnhancement.BaseFeature != null && unit.HasFact(SphereEnhancement.BaseFeature);

        internal static bool HasCreationSphere(UnitDescriptor unit)
            => unit != null && SphereCreation.BaseFeature != null && unit.HasFact(SphereCreation.BaseFeature);

        internal static bool HasProtectionSphere(UnitDescriptor unit)
            => unit != null && SphereProtection.BaseFeature != null && unit.HasFact(SphereProtection.BaseFeature);

        internal static void Register(BlueprintsCache cache)
        {
            if (cache.Load(Id("SpheresSpellPoolResource")) is BlueprintAbilityResource existingRes)
            {
                SpellPoolResource = existingRes;
                CasterFoundationFeature = cache.Load(Id("SpheresCasterFoundation")) as BlueprintFeature;
                ExtraMagicTalentFeat = cache.Load(Id("SpheresExtraMagicTalentFeat")) as BlueprintFeature;
                MagicTalentSelection = cache.Load(Id("SpheresMagicTalentSelection")) as BlueprintFeatureSelection;
                ExtraMagicTalentSelection = cache.Load(Id("SpheresExtraMagicTalentSelection")) as BlueprintFeatureSelection;
                DestructionFocusFeature = cache.Load(Id("SpheresFocusDestructionFeat")) as BlueprintFeature;
                SpheresSpellbook = cache.Load(Id("SpheresSpellbook")) as BlueprintSpellbook;
                return;
            }

            var f = new PsychicAssets(cache);
            var iconDonor = cache.Load(BlueprintGuid.Parse("06964d468fde1dc4aa71a92ea04d930d")) as BlueprintUnitFact; // CombatCasting
            var wizardBook = cache.Load(BlueprintGuid.Parse("5a38c9ac8607890409fcb8f6342da6f4")) as BlueprintSpellbook;

            SpellPoolResource = f.Add(new BlueprintAbilityResource(), "SpheresSpellPoolResource", "魔力池", SpellPoolDesc);
            var maxAmt = Get(SpellPoolResource, "m_MaxAmount");
            Set(maxAmt, "BaseValue", 1);
            Set(maxAmt, "m_Class", Array.Empty<BlueprintCharacterClassReference>());
            Set(maxAmt, "m_ClassDiv", Array.Empty<BlueprintCharacterClassReference>());
            Set(maxAmt, "m_Archetypes", Array.Empty<BlueprintArchetypeReference>());
            Set(maxAmt, "m_ArchetypesDiv", Array.Empty<BlueprintArchetypeReference>());
            Set(SpellPoolResource, "m_MaxAmount", maxAmt);
            Set(SpellPoolResource, "m_Min", 0);
            SpellPoolResource.LocalizedName = Text("SpheresSpellPoolResource", "name", "魔力池");
            SpellPoolResource.LocalizedDescription = Text("SpheresSpellPoolResource", "description", SpellPoolDesc);
            if (iconDonor?.Icon != null) Set(SpellPoolResource, "m_Icon", iconDonor.Icon);

            // Dedicated Spheres Spellbook (0-10 circles open, spontaneous, no native slot consumption)
            var perDayEntries = Enumerable.Range(0, 21).Select(_ => new SpellsLevelEntry
            {
                Count = new[] { 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9 }
            }).ToArray();
            var perDayTable = f.Add(new BlueprintSpellsTable { Levels = perDayEntries }, "SpheresSpellbookPerDay", "", "");
            var emptyList = f.Add(new BlueprintSpellList { SpellsByLevel = Enumerable.Range(0, 11).Select(l => new SpellLevelList(l)).ToArray() },
                "SpheresSpellbookEmptyList", "", "");
            // BlueprintSpellList.MaxLevel throws InvalidOperationException ("Sequence contains no elements")
            // when HasSpells is true (SpellsByLevel.Length > 0) while all SpellsFiltered lists are empty.
            Set(emptyList, "m_MaxLevel", 10);

            SpheresSpellbook = f.Add(new BlueprintSpellbook
            {
                Name = Text("SpheresSpellbook", "name", "魔域法术书"),
                Spontaneous = true,
                IsArcane = false,
                AllSpellsKnown = false,
                CanCopyScrolls = false,
                CastingAttribute = StatType.Intelligence,
                CantripsType = CantripsType.Cantrips
            }, "SpheresSpellbook", "魔域法术书", "");
            Set(SpheresSpellbook, "m_SpellsPerDay", Ref<BlueprintSpellsTableReference>(perDayTable));
            Set(SpheresSpellbook, "m_SpellList", Ref<BlueprintSpellListReference>(emptyList));

            var grantRes = new AddAbilityResources { name = "SpheresGrantPool", RestoreAmount = true, RestoreOnLevelUp = false };
            Set(grantRes, "m_Resource", Ref<BlueprintAbilityResourceReference>(SpellPoolResource));

            // No icon on passive foundation feature
            CasterFoundationFeature = f.Feature("SpheresCasterFoundation", "魔域施法基础",
                BonusTalentsDesc + "\n\n" + SpellPoolDesc,
                grantRes,
                new SphereFirstLevelGrantComponent { name = "SpheresFirstLevelGrant" });
            CasterFoundationFeature.IsClassFeature = true;
            CasterFoundationFeature.ReapplyOnLevelUp = true;

            // Legacy ExtraMagicTalentFeat (kept for save compatibility)
            ExtraMagicTalentFeat = f.Feature("SpheresExtraMagicTalentFeat", "额外魔域天赋（工作台点数）",
                "你获得 1 点额外魔域天赋点数，可在魔域工作台（P）中使用。此专长可多次选取。",
                new PrerequisiteIncanterOrSpherecaster { name = "ReqSpherecasterForExtraTalent", Group = Prerequisite.GroupType.All });
            ExtraMagicTalentFeat.Ranks = 10;
            ExtraMagicTalentFeat.IsClassFeature = false;
            ExtraMagicTalentFeat.HideInCharacterSheetAndLevelUp = true;

            // Level-up Magic Talent Selection (used by spherecaster class progression)
            MagicTalentSelection = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 35,
                Obligatory = false,
                IsClassFeature = true,
                IgnorePrerequisites = false
            }, "SpheresMagicTalentSelection", "魔域天赋",
                "选择一项新的魔域基础能力或你满足先决条件的魔域天赋。");

            // General Feat: Extra Magic Talent (selection in level-up & feat list)
            ExtraMagicTalentSelection = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 10,
                Obligatory = false,
                IsClassFeature = false,
                IgnorePrerequisites = false,
                Groups = new[] { FeatureGroup.Feat },
                ComponentsArray = new BlueprintComponent[]
                {
                    new PrerequisiteIncanterOrSpherecaster { name = "ReqSpherecasterForExtraTalentSel", Group = Prerequisite.GroupType.All }
                }
            }, "SpheresExtraMagicTalentSelection", "额外魔域天赋",
                "你获得 1 项额外的魔域天赋或新的魔域基础能力（须满足该天赋的先决条件）。此专长可多次选取。");

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            // Add ExtraMagicTalentSelection to BasicFeatsSelection
            if (cache.Load(BlueprintGuid.Parse(BlueprintRegistration.BasicFeatsId)) is BlueprintFeatureSelection basicFeats)
            {
                var featRef = Ref<BlueprintFeatureReference>(ExtraMagicTalentSelection);
                var all = (BlueprintFeatureReference[])Get(basicFeats, "m_AllFeatures") ?? Array.Empty<BlueprintFeatureReference>();
                if (!all.Any(r => r != null && r.Guid == featRef.Guid))
                    Set(basicFeats, "m_AllFeatures", all.Concat(new[] { featRef }).ToArray());
                var own = (BlueprintFeatureReference[])Get(basicFeats, "m_Features") ?? Array.Empty<BlueprintFeatureReference>();
                if (!own.Any(r => r != null && r.Guid == featRef.Guid))
                    Set(basicFeats, "m_Features", own.Concat(new[] { featRef }).ToArray());
            }
        }

        internal static void SyncTalentSelections()
        {
            var refs = SphereTalentRegistry.AllTalents()
                .Select(t => t.GetFeature?.Invoke())
                .Where(bp => bp != null)
                .GroupBy(bp => bp.AssetGuid)
                .Select(g => Ref<BlueprintFeatureReference>(g.First()))
                .ToArray();

            if (MagicTalentSelection != null)
            {
                Set(MagicTalentSelection, "m_AllFeatures", refs);
                Set(MagicTalentSelection, "m_Features", refs);
            }
            if (ExtraMagicTalentSelection != null)
            {
                Set(ExtraMagicTalentSelection, "m_AllFeatures", refs);
                Set(ExtraMagicTalentSelection, "m_Features", refs);
            }
            if (Incanter.DestructionSpecBonusTalentSelection != null)
            {
                Set(Incanter.DestructionSpecBonusTalentSelection, "m_AllFeatures", refs);
                Set(Incanter.DestructionSpecBonusTalentSelection, "m_Features", refs);
            }
        }

        // ---------- Harmony hooks ----------

        [HarmonyPatch(typeof(BlueprintAbilityResource), nameof(BlueprintAbilityResource.GetMaxAmount))]
        private static class SpellPoolMaxPatch
        {
            private static bool Prefix(BlueprintAbilityResource __instance, UnitDescriptor __0, ref int __result)
            {
                if (SpellPoolResource == null || __instance != SpellPoolResource) return true;
                __result = SpheresRules.GetSpellPoolMax(__0);
                return false;
            }
        }

        [HarmonyPatch(typeof(RestController), nameof(RestController.ApplyRest), new[] { typeof(UnitDescriptor) })]
        private static class SpheresRestPatch
        {
            private static void Postfix(UnitDescriptor __0)
            {
                if (__0?.Unit == null || !SpheresRules.IsSpherecaster(__0)) return;
                var part = __0.Unit.Ensure<UnitPartSpheres>();
                part.ResetOnRest(SpheresRules.GetSpellPoolMax(__0));
            }
        }

        // Keep SpheresSpellbook unlocked up to 10th circle and never block by native spell slots/stats
        [HarmonyPatch(typeof(Spellbook), "GetMaxSpellLevel")]
        private static class SpheresSpellbookMaxLevelPatch
        {
            private static bool Prefix(Spellbook __instance, ref int __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = 10;
                return false;
            }
        }

        [HarmonyPatch(typeof(Spellbook), "SpendInternal")]
        private static class SpheresSpellbookNoSlotSpendPatch
        {
            private static bool Prefix(Spellbook __instance, ref bool __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(Spellbook), nameof(Spellbook.GetAvailableForCastSpellCount))]
        private static class SpheresSpellbookAvailableCountPatch
        {
            private static bool Prefix(Spellbook __instance, ref int __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = -1;
                return false;
            }
        }

        [HarmonyPatch(typeof(Spellbook), nameof(Spellbook.GetSpellsPerDay))]
        private static class SpheresSpellbookSpellsPerDayPatch
        {
            private static bool Prefix(Spellbook __instance, ref int __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = 9;
                return false;
            }
        }

        [HarmonyPatch(typeof(Spellbook), nameof(Spellbook.GetSpontaneousSlots))]
        private static class SpheresSpellbookSpontaneousSlotsPatch
        {
            private static bool Prefix(Spellbook __instance, ref int __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = 9;
                return false;
            }
        }

        [HarmonyPatch(typeof(Spellbook), nameof(Spellbook.HasEnoughCastingStat))]
        private static class SpheresSpellbookCastingStatPatch
        {
            private static bool Prefix(Spellbook __instance, ref bool __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(Spellbook), nameof(Spellbook.HasEnoughCasterLevel))]
        private static class SpheresSpellbookCasterLevelPatch
        {
            private static bool Prefix(Spellbook __instance, ref bool __result)
            {
                if (SpheresSpellbook == null || __instance?.Blueprint != SpheresSpellbook) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(RuleCollectMetamagic), nameof(RuleCollectMetamagic.AddMetamagic))]
        private static class SpheresCollectMetamagicPatch
        {
            private static void Postfix(RuleCollectMetamagic __instance, Feature metamagicFeature)
            {
                if (__instance?.Spell == null || metamagicFeature == null) return;
                bool isSpheres = (SpheresSpellbook != null && __instance.Spellbook?.Blueprint == SpheresSpellbook)
                    || SpheresRules.IsSphereAbility(__instance.Spell);
                if (!isSpheres) return;

                var comp = metamagicFeature.GetComponent<AddMetamagicFeat>();
                if (comp == null) return;

                if (comp.Metamagic == Metamagic.Heighten)
                {
                    __instance.SpellMetamagics.Remove(metamagicFeature);
                    return;
                }

                if (!__instance.SpellMetamagics.Contains(metamagicFeature))
                    __instance.SpellMetamagics.Add(metamagicFeature);
            }
        }

        [HarmonyPatch(typeof(RuleApplyMetamagic), nameof(RuleApplyMetamagic.OnTrigger))]
        private static class SpheresApplyMetamagicPatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(RuleApplyMetamagic __instance)
            {
                if (__instance == null || SpheresRules.s_CalculatingMetamagicSpCost) return;
                bool isSpheres = (SpheresSpellbook != null && __instance.Spellbook?.Blueprint == SpheresSpellbook)
                    || SpheresRules.IsSphereAbility(__instance.Spell);
                if (!isSpheres) return;

                __instance.Result.SpellLevelCost = 0;
                __instance.Result.HeightenLevel = 0;
            }
        }

        [HarmonyPatch(typeof(AbilityData), "GetDefaultActionType")]
        private static class SpheresAbilityActionTypePatch
        {
            private static void Postfix(AbilityData __instance, ref UnitCommand.CommandType __result)
            {
                if (!SpheresRules.IsSphereAbility(__instance?.Blueprint)) return;
                int step = SpheresRules.GetEffectiveActionStep(__instance);
                switch (step)
                {
                    case 0:
                        __result = UnitCommand.CommandType.Free;
                        break;
                    case 1:
                        __result = UnitCommand.CommandType.Swift;
                        break;
                    case 2:
                        __result = UnitCommand.CommandType.Move;
                        break;
                    default:
                        __result = UnitCommand.CommandType.Standard;
                        break;
                }
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.RequireFullRoundAction), MethodType.Getter)]
        private static class SpheresAbilityFullRoundPatch
        {
            private static void Postfix(AbilityData __instance, ref bool __result)
            {
                if (!SpheresRules.IsSphereAbility(__instance?.Blueprint)) return;
                int step = SpheresRules.GetEffectiveActionStep(__instance);
                __result = step >= 4;
            }
        }

        // Dynamic Name / Description / Icon for custom registered spellbook slots
        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Name), MethodType.Getter)]
        private static class CustomSphereSpellNamePatch
        {
            private static void Postfix(AbilityData __instance, ref string __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || !comp.IsCustomRegisteredSlot || __instance.Caster?.Unit == null) return;
                var reg = __instance.Caster.Unit.Get<UnitPartSpheres>()?.FindRegisteredSpell(__instance.Blueprint.AssetGuid);
                if (reg != null && !string.IsNullOrWhiteSpace(reg.CustomName))
                    __result = reg.CustomName;
            }
        }

        [HarmonyPatch(typeof(UnitDescriptor), nameof(UnitDescriptor.ApplyPostLoadFixes))]
        private static class SpheresSpellbookPostLoadPatch
        {
            private static void Postfix(UnitDescriptor __instance)
            {
                if (__instance == null) return;
                SpheresRules.EnsureSpheresSpellbook(__instance);
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Description), MethodType.Getter)]
        private static class CustomSphereSpellDescPatch
        {
            private static void Postfix(AbilityData __instance, ref string __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || __instance.Caster?.Unit == null) return;

                int? prevCl = SpheresRules.s_TooltipOverrideCL;
                int? prevDc = SpheresRules.s_TooltipOverrideDC;
                if (!SpheresRules.s_InTooltipParams)
                {
                    SpheresRules.s_InTooltipParams = true;
                    try
                    {
                        var p = __instance.CalculateParams();
                        if (p != null)
                        {
                            SpheresRules.s_TooltipOverrideCL = p.CasterLevel;
                            SpheresRules.s_TooltipOverrideDC = p.DC;
                        }
                    }
                    catch { }
                    finally
                    {
                        SpheresRules.s_InTooltipParams = false;
                    }
                }

                try
                {
                    if (comp.IsCustomRegisteredSlot)
                    {
                        var reg = __instance.Caster.Unit.Get<UnitPartSpheres>()?.FindRegisteredSpell(__instance.Blueprint.AssetGuid);
                        if (reg != null)
                        {
                            var recipe = reg.GetEffectiveRecipe();
                            var provider = SphereWorkbenchRegistry.GetProvider(recipe.SphereId);
                            if (provider != null)
                                __result = provider.DescribeRecipe(__instance.Caster, recipe);
                            else if (reg.Preset != null)
                                __result = SphereDestruction.DescribePreset(__instance.Caster, reg.Preset, reg.ShapeId);
                        }
                    }

                    if (__instance.MetamagicData != null && __instance.MetamagicData.NotEmpty)
                    {
                        int extraSp = SpheresRules.GetMetamagicExtraSpCost(__instance);
                        string metaList = UIUtilityTexts.GetMetamagicList(__instance.MetamagicData.MetamagicMask);
                        __result = (__result ?? "") +
                            $"\n• 超魔：{metaList}\n• 超魔额外消耗：+{extraSp} SP";
                    }
                }
                finally
                {
                    SpheresRules.s_TooltipOverrideCL = prevCl;
                    SpheresRules.s_TooltipOverrideDC = prevDc;
                }
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.ShortenedDescription), MethodType.Getter)]
        private static class CustomSphereSpellShortDescPatch
        {
            private static void Postfix(AbilityData __instance, ref string __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || __instance.Caster?.Unit == null) return;
                if (comp.IsCustomRegisteredSlot || (__instance.MetamagicData != null && __instance.MetamagicData.NotEmpty))
                    __result = __instance.Description;
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Icon), MethodType.Getter)]
        private static class CustomSphereSpellIconPatch
        {
            private static void Postfix(AbilityData __instance, ref Sprite __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || !comp.IsCustomRegisteredSlot || __instance.Caster?.Unit == null) return;
                var reg = __instance.Caster.Unit.Get<UnitPartSpheres>()?.FindRegisteredSpell(__instance.Blueprint.AssetGuid);
                if (reg != null)
                {
                    var recipe = reg.GetEffectiveRecipe();
                    var provider = SphereWorkbenchRegistry.GetProvider(recipe.SphereId);
                    var icon = provider?.GetIcon(recipe) ?? SphereDestruction.GetBlastIcon(reg.Preset?.BlastType1);
                    if (icon != null) __result = icon;
                }
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.DecorationBorderNumber), MethodType.Getter)]
        private static class CustomSphereSpellBorderPatch
        {
            private static void Postfix(AbilityData __instance, ref int __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || !comp.IsCustomRegisteredSlot || __instance.Caster?.Unit == null) return;
                var reg = __instance.Caster.Unit.Get<UnitPartSpheres>()?.FindRegisteredSpell(__instance.Blueprint.AssetGuid);
                if (reg != null)
                {
                    var recipe = reg.GetEffectiveRecipe();
                    if (recipe.BorderIndex > 0)
                        __result = recipe.BorderIndex - 1;
                }
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.DecorationColorNumber), MethodType.Getter)]
        private static class CustomSphereSpellColorPatch
        {
            private static void Postfix(AbilityData __instance, ref int __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || !comp.IsCustomRegisteredSlot || __instance.Caster?.Unit == null) return;
                var reg = __instance.Caster.Unit.Get<UnitPartSpheres>()?.FindRegisteredSpell(__instance.Blueprint.AssetGuid);
                if (reg != null)
                {
                    var recipe = reg.GetEffectiveRecipe();
                    if (recipe.BorderIndex > 0)
                        __result = Math.Max(0, recipe.BorderColorIndex);
                }
            }
        }

        [HarmonyPatch(typeof(RuleCalculateAbilityParams), nameof(RuleCalculateAbilityParams.OnTrigger))]
        private static class SphereAbilityParamsPatch
        {
            private static void Prefix(RuleCalculateAbilityParams __instance)
            {
                var comp = __instance.Spell?.GetComponent<SphereAbilityComponent>();
                if (comp == null || __instance.Initiator?.Descriptor == null) return;
                var unit = __instance.Initiator.Descriptor;
                int cl = SpheresRules.GetSphereCasterLevel(unit, comp.SphereId);
                int dc = SpheresRules.GetSphereDC(unit, comp.SphereId);
                __instance.ReplaceCasterLevel = cl;
                __instance.ReplaceSpellLevel = cl / 2;
                int cam = SpheresRules.GetCastingModifier(unit);
                int expectedBase = 10 + cl / 2 + cam;
                if (dc != expectedBase)
                    __instance.AddBonusDC(dc - expectedBase);

                int msb = SpheresRules.GetMSB(unit);
                if (msb != cl)
                    __instance.AddBonusConcentration(msb - cl);
            }
        }

        [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.OnTrigger))]
        private static class SphereSpellResistancePatch
        {
            private static void Prefix(RuleSpellResistanceCheck __instance)
            {
                var ability = __instance.Context?.SourceAbility;
                var comp = ability?.GetComponent<SphereAbilityComponent>();
                if (comp == null || __instance.Initiator?.Descriptor == null) return;
                var unit = __instance.Initiator.Descriptor;
                int cl = SpheresRules.GetSphereCasterLevel(unit, comp.SphereId);
                int msb = SpheresRules.GetMSB(unit);
                if (msb != cl)
                    __instance.AddSpellPenetration(msb - cl, ModifierDescriptor.UntypedStackable);
            }
        }

        // Drawback: Verbal Casting (blocked by silence) & Emotional Casting (blocked by negative emotions unless Logical)
        [HarmonyPatch(typeof(AbilityData), "get_IsAvailableForCast")]
        private static class SphereDrawbackAvailabilityPatch
        {
            private static void Postfix(AbilityData __instance, ref bool __result)
            {
                if (!__result || __instance?.Blueprint == null || __instance.Caster?.Unit == null) return;
                if (__instance.Blueprint.GetComponent<SphereAbilityComponent>() == null) return;
                var unit = __instance.Caster.Unit;
                var part = unit.Get<UnitPartSpheres>();
                if (part == null || !part.TraditionLocked)
                {
                    __result = false;
                    return;
                }

                if (part.VerbalCasting)
                {
                    bool silenced = unit.Buffs.Enumerable.Any(b => b.IsTurnedOn && !b.IsSuppressed && SilenceBuffIds.Contains(b.Blueprint.AssetGuid));
                    if (silenced)
                    {
                        __result = false;
                        return;
                    }
                }

                if (part.EmotionalCasting && !__instance.HasMetamagic(PsychicCasting.Logical))
                {
                    if (unit.State.HasCondition(UnitCondition.Frightened))
                    {
                        __result = false;
                        return;
                    }
                    bool emotionBlocked = unit.Buffs.Enumerable.Any(b => !b.IsSuppressed && b.IsTurnedOn &&
                        (((b.Context?.SpellDescriptor ?? SpellDescriptor.None) |
                          (b.Blueprint.GetComponent<SpellDescriptorComponent>()?.Descriptor ?? SpellDescriptor.None)) & PsychicCasting.EmotionBlock) != 0);
                    if (emotionBlocked)
                    {
                        __result = false;
                        return;
                    }
                }
            }
        }

        // Drawback: Verbal Casting breaks stealth; Somatic Casting x1/x2 applies Arcane Spell Failure
        [HarmonyPatch(typeof(RuleCastSpell), nameof(RuleCastSpell.OnTrigger))]
        private static class SphereDrawbackCastPatch
        {
            private static void Prefix(RuleCastSpell __instance)
            {
                var comp = __instance.Spell?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || __instance.Initiator?.Descriptor == null) return;
                var unit = __instance.Initiator;
                var part = unit.Get<UnitPartSpheres>();
                if (part == null) return;

                // Verbal Casting: breaks stealth
                if (part.VerbalCasting && unit.State.IsInStealth)
                {
                    unit.State.IsInStealth = false;
                    unit.Stealth.Clear();
                    if (unit.IsPlayerFaction)
                        unit.Stealth.WantEnterStealth = false;
                }

                // Somatic Casting:
                // 1 rank -> ASF when wearing Medium or Heavy armor
                // 2 ranks -> ASF when wearing any armor or shield
                if (part.SomaticRank > 0)
                {
                    int asf = 0;
                    var armor = unit.Body?.Armor?.MaybeArmor;
                    if (armor != null)
                    {
                        var group = armor.Blueprint.ProficiencyGroup;
                        if (part.SomaticRank >= 2 || group == ArmorProficiencyGroup.Medium || group == ArmorProficiencyGroup.Heavy)
                            asf += armor.Blueprint.ArcaneSpellFailureChance;
                    }
                    if (part.SomaticRank >= 2)
                    {
                        var shield = unit.Body?.SecondaryHand?.MaybeShield;
                        if (shield?.ArmorComponent?.Blueprint != null)
                            asf += shield.ArmorComponent.Blueprint.ArcaneSpellFailureChance;
                    }
                    if (asf > 0)
                    {
                        int roll = Kingmaker.RuleSystem.RulebookEvent.Dice.D100;
                        if (roll <= asf)
                            __instance.SpellFailureChance = 200;
                    }
                }
            }
        }
    }

    [TypeId("b7a1c0014d9a4c1b8e21a00100000004")]
    public sealed class PrerequisiteIncanterOrSpherecaster : Prerequisite
    {
        protected override bool CheckInternal(Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState selectionState, UnitDescriptor unit, Kingmaker.UnitLogic.Class.LevelUp.LevelUpState state)
            => unit != null && SpheresRules.IsSpherecaster(unit);

        protected override string GetUITextInternal(UnitDescriptor unit)
            => "需要拥有至少 1 级魔域施法职业等级";
    }
}
