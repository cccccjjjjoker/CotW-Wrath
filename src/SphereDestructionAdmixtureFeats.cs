// Admixture Feats (混爆专长) for Spheres of Power: Destruction Sphere.
// Uses ISphereWorkbenchProvider forwarding with automatic Enh_/Gen_ key & flag prefixing
// so future options, groups, toggles, and Alter* templates added to Enhancement or Creation
// spheres automatically appear and work here without manual compatibility updates.
//
// - Parent selection: BlueprintFeatureSelection "混爆专长" added to BasicFeatSelection (247a4068296e8be42890143f451b4b45).
// - Enhancing Admixture (结附混爆):
//     Prerequisites: DestructionTalentAdmixture, Enhancement Sphere.
//     Replaces BlastType2. Extra +1 SP + Enhancement recipe's extra SP (Mass/MassEnemies excluded & not charged).
//     Uses Enhancement CL/DC, independent SR check (even if blast ignores SR) and Will save per enemy.
//     Without Mass Enhancement: first affected target only. With Mass Enhancement: all affected targets.
// - Generative Admixture (衍变混爆):
//     Prerequisites: DestructionTalentAdmixture, Creation Sphere.
//     Replaces BlastType2. Extra +1 SP + Creation recipe's extra SP.
//     Uses Creation CL/DC, independent SR check (even if blast ignores SR).
//     Automatically forwards all Alter* templates (except AlterBurst) plus CreateDropObject/CreateDropWeapon.
//     Alter modes: without Altering Burst, first affected target only; with Altering Burst, all affected targets.
//     Create modes: separate attack roll per object/weapon; Divided Creation drops multiple objects/weapons.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Mechanics;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class SphereDestructionAdmixtureFeats
    {
        internal const string ModuleName = "Spheres of Power: Admixture Feats";

        internal const string ModeNone = "";
        internal const string ModeEnhancing = "Enhancing";
        internal const string ModeGenerative = "Generative";

        private const string EnhPrefix = "Enh_";
        private const string GenPrefix = "Gen_";
        private const string GenModeKey = "Gen_Mode";

        private static readonly HashSet<string> EnhExcludedFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "Mass",
            "MassEnemies"
        };

        private static readonly HashSet<string> GenExcludedFlags = new HashSet<string>(StringComparer.Ordinal)
        {
            "NoConcentration",
            "AlterBurstMode"
        };

        private static readonly HashSet<string> GenExcludedGroups = new HashSet<string>(StringComparer.Ordinal)
        {
            "BurstTargetFilter"
        };

        internal static BlueprintFeatureSelection AdmixtureFeatSelection { get; private set; }
        internal static BlueprintFeature EnhancingAdmixtureFeat { get; private set; }
        internal static BlueprintFeature GenerativeAdmixtureFeat { get; private set; }

        [ThreadStatic]
        internal static bool SuppressIgnoreSR;

        // Track first-target-only applications per cast (cast root MechanicsContext).
        private static readonly ConditionalWeakTable<MechanicsContext, object> s_EnhAppliedCasts =
            new ConditionalWeakTable<MechanicsContext, object>();
        private static readonly ConditionalWeakTable<MechanicsContext, object> s_GenAlterAppliedCasts =
            new ConditionalWeakTable<MechanicsContext, object>();

        internal static bool HasEnhancing(UnitDescriptor unit)
            => unit != null && EnhancingAdmixtureFeat != null && unit.HasFact(EnhancingAdmixtureFeat);

        internal static bool HasGenerative(UnitDescriptor unit)
            => unit != null && GenerativeAdmixtureFeat != null && unit.HasFact(GenerativeAdmixtureFeat);

        internal static bool HasAnyAdmixtureFeat(UnitDescriptor unit)
            => HasEnhancing(unit) || HasGenerative(unit);

        internal static string GetActiveMode(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null || unit == null) return ModeNone;
            bool hasAdmix = SphereDestruction.AdmixtureTalent != null && unit.HasFact(SphereDestruction.AdmixtureTalent);
            if (!hasAdmix) return ModeNone;

            string mode = recipe.GetSelection("AdmixtureFeat", ModeNone);
            if (mode == ModeEnhancing && HasEnhancing(unit) && SpheresCore.HasEnhancementSphere(unit))
                return ModeEnhancing;
            if (mode == ModeGenerative && HasGenerative(unit) && SpheresCore.HasCreationSphere(unit))
                return ModeGenerative;
            return ModeNone;
        }

        private static bool IsGenerativeTemplateKey(string templateKey)
        {
            if (string.IsNullOrEmpty(templateKey)) return false;
            return templateKey == SphereCreation.TemplateDropObject
                || templateKey == SphereCreation.TemplateDropWeapon
                || (templateKey.StartsWith("Alter", StringComparison.Ordinal) && templateKey != SphereCreation.TemplateAlterBurst);
        }

        private static bool IsAlterTemplateKey(string templateKey)
            => !string.IsNullOrEmpty(templateKey)
               && templateKey != SphereCreation.TemplateDropObject
               && templateKey != SphereCreation.TemplateDropWeapon;

        internal static void Register(BlueprintsCache cache)
        {
            if (cache.Load(Id("SpheresAdmixtureFeatSelection")) is BlueprintFeatureSelection existing)
            {
                AdmixtureFeatSelection = existing;
                EnhancingAdmixtureFeat = cache.Load(Id("SpheresEnhancingAdmixtureFeat")) as BlueprintFeature;
                GenerativeAdmixtureFeat = cache.Load(Id("SpheresGenerativeAdmixtureFeat")) as BlueprintFeature;
                return;
            }

            var f = new PsychicAssets(cache);

            var reqAdmix = new PrerequisiteFeature { name = "ReqAdmixTalentForFeats", Group = Prerequisite.GroupType.All };
            if (SphereDestruction.AdmixtureTalent != null)
                Set(reqAdmix, "m_Feature", Ref<BlueprintFeatureReference>(SphereDestruction.AdmixtureTalent));

            var reqEnh = new PrerequisiteFeature { name = "ReqEnhSphereForAdmix", Group = Prerequisite.GroupType.All };
            if (SphereEnhancement.BaseFeature != null)
                Set(reqEnh, "m_Feature", Ref<BlueprintFeatureReference>(SphereEnhancement.BaseFeature));

            EnhancingAdmixtureFeat = f.Feature(
                "SpheresEnhancingAdmixtureFeat",
                "结附混爆（混爆）",
                "先决条件：破坏魔域（混合轰击），附魔魔域。\n" +
                "使用「混合轰击」时，你可以替代原本的第二轰击类型，额外消耗 1 点魔力点（加上结附自身额外消耗，但群体附魔不额外再扣 SP），" +
                "使第 1 个受到轰击伤害的目标成为你所掌握的一个结附效果的目标。" +
                "若你拥有「群体附魔」天赋，则所有受到轰击影响的目标都会成为结附目标。\n" +
                "结附效果作为独立附加效果结算：使用附魔魔域施法者等级与 DC，即使破坏轰击无视法术抗力，结附仍须独立判定法术抗力与意志豁免。",
                CopyData(reqAdmix), reqEnh);
            EnhancingAdmixtureFeat.IsClassFeature = false;
            EnhancingAdmixtureFeat.Groups = Array.Empty<FeatureGroup>();

            var reqCre = new PrerequisiteFeature { name = "ReqCreSphereForAdmix", Group = Prerequisite.GroupType.All };
            if (SphereCreation.BaseFeature != null)
                Set(reqCre, "m_Feature", Ref<BlueprintFeatureReference>(SphereCreation.BaseFeature));

            GenerativeAdmixtureFeat = f.Feature(
                "SpheresGenerativeAdmixtureFeat",
                "衍变混爆（混爆）",
                "先决条件：破坏魔域（混合轰击），创造魔域。\n" +
                "使用「混合轰击」时，你可以替代原本的第二轰击类型，额外消耗 1 点魔力点（加上创造效果自身额外消耗）：\n" +
                "• 使 1 个受到伤害的生物成为你所掌握的一个「改变（Alter）」效果的目标；若你拥有「改变爆发」，则可应用于所有受创目标（默认半体积，扩展爆发 20 尺允许全体积与魔法装备）。\n" +
                "• 或对受创目标额外释放一次「创造：坠落造物」或「创造：坠落武器」（需单独进行攻击检定；若你拥有「分离创造」，则可按体积上限同时投落多个物体或多把武器）。\n" +
                "附加效果使用创造魔域施法者等级与 DC，即使破坏轰击无视法术抗力，仍须独立判定法术抗力。",
                CopyData(reqAdmix), reqCre);
            GenerativeAdmixtureFeat.IsClassFeature = false;
            GenerativeAdmixtureFeat.Groups = Array.Empty<FeatureGroup>();

            AdmixtureFeatSelection = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 2,
                Obligatory = false,
                IsClassFeature = false,
                IgnorePrerequisites = false,
                Groups = new[] { FeatureGroup.Feat }
            },
            "SpheresAdmixtureFeatSelection",
            "混爆专长",
            "混爆专长赋予你使用「混合轰击」天赋的新方式，允许你将其他魔域的能力作为独立附加效果添加到破坏轰击中（替代原本的第二轰击类型）。\n" +
            "可多次选择以学习不同的混爆专长。");

            var subRefs = new[]
            {
                Ref<BlueprintFeatureReference>(EnhancingAdmixtureFeat),
                Ref<BlueprintFeatureReference>(GenerativeAdmixtureFeat)
            };
            Set(AdmixtureFeatSelection, "m_AllFeatures", subRefs);
            Set(AdmixtureFeatSelection, "m_Features", subRefs);

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            // Register parent selection into BasicFeatSelection so all admixture feats are grouped under it.
            if (cache.Load(BlueprintGuid.Parse(BlueprintRegistration.BasicFeatsId)) is BlueprintFeatureSelection basicFeats)
            {
                var selRef = Ref<BlueprintFeatureReference>(AdmixtureFeatSelection);
                var all = (BlueprintFeatureReference[])Get(basicFeats, "m_AllFeatures") ?? Array.Empty<BlueprintFeatureReference>();
                if (!all.Any(r => r != null && r.Guid == selRef.Guid))
                    Set(basicFeats, "m_AllFeatures", all.Concat(new[] { selRef }).ToArray());
                var own = (BlueprintFeatureReference[])Get(basicFeats, "m_Features") ?? Array.Empty<BlueprintFeatureReference>();
                if (!own.Any(r => r != null && r.Guid == selRef.Guid))
                    Set(basicFeats, "m_Features", own.Concat(new[] { selRef }).ToArray());
            }
        }

        // ---------- Generic Prefixed Sub-Recipe Helpers ----------

        private static SphereAbilityRecipe ExtractPrefixedRecipe(
            SphereAbilityRecipe blastRecipe,
            string sphereId,
            string templateKey,
            string prefix,
            string preserveSkipKey = null)
        {
            var r = new SphereAbilityRecipe
            {
                SphereId = sphereId,
                TemplateKey = templateKey
            };
            if (blastRecipe == null) return r;

            if (blastRecipe.Selections != null)
            {
                foreach (var kv in blastRecipe.Selections)
                {
                    if (kv.Key == preserveSkipKey) continue;
                    if (kv.Key != null && kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                        r.SetSelection(kv.Key.Substring(prefix.Length), kv.Value);
                }
            }
            if (blastRecipe.Flags != null)
            {
                foreach (var fl in blastRecipe.Flags)
                {
                    if (fl != null && fl.StartsWith(prefix, StringComparison.Ordinal))
                        r.SetFlag(fl.Substring(prefix.Length), true);
                }
            }
            return r;
        }

        private static void WriteBackPrefixedRecipe(
            SphereAbilityRecipe blastRecipe,
            SphereAbilityRecipe subRecipe,
            string prefix,
            string preserveSkipKey = null)
        {
            if (blastRecipe == null || subRecipe == null) return;

            if (blastRecipe.Selections != null)
            {
                var toRemove = blastRecipe.Selections.Keys
                    .Where(k => k != null && k != preserveSkipKey && k.StartsWith(prefix, StringComparison.Ordinal))
                    .ToArray();
                foreach (var k in toRemove)
                    blastRecipe.Selections.Remove(k);
            }
            if (subRecipe.Selections != null)
            {
                foreach (var kv in subRecipe.Selections)
                    if (!string.IsNullOrEmpty(kv.Key))
                        blastRecipe.SetSelection(prefix + kv.Key, kv.Value);
            }

            if (blastRecipe.Flags != null)
            {
                var toRemove = blastRecipe.Flags
                    .Where(f => f != null && f.StartsWith(prefix, StringComparison.Ordinal))
                    .ToArray();
                foreach (var f in toRemove)
                    blastRecipe.Flags.Remove(f);
            }
            if (subRecipe.Flags != null)
            {
                foreach (var f in subRecipe.Flags)
                    if (!string.IsNullOrEmpty(f))
                        blastRecipe.SetFlag(prefix + f, true);
            }
        }

        internal static SphereAbilityRecipe BuildEnhancementSubRecipe(SphereAbilityRecipe blastRecipe)
        {
            var r = ExtractPrefixedRecipe(blastRecipe, SphereIds.Enhancement, "EnhanceSingle", EnhPrefix);
            // Mass SP is intentionally NOT set/charged per user ruling #2.
            foreach (var f in EnhExcludedFlags)
                r.SetFlag(f, false);
            return r;
        }

        internal static SphereAbilityRecipe BuildCreationSubRecipe(SphereAbilityRecipe blastRecipe, bool forOptionsDisplay = false, UnitDescriptor unit = null)
        {
            string genMode = blastRecipe?.GetSelection(GenModeKey, SphereCreation.TemplateDropObject) ?? SphereCreation.TemplateDropObject;
            var r = ExtractPrefixedRecipe(blastRecipe, SphereIds.Creation, genMode, GenPrefix, GenModeKey);
            r.SetFlag("NoConcentration", false);
            if (forOptionsDisplay && unit != null && IsAlterTemplateKey(genMode)
                && SphereCreation.HasAlteringBurst(unit) && SphereCreation.SupportsAlterBurstMode(genMode))
            {
                // Expose BurstWide in Creation's toggle list when the caster owns Altering Burst.
                r.SetFlag("AlterBurstMode", true);
            }
            else
            {
                r.SetFlag("AlterBurstMode", false);
            }
            return r;
        }

        // ---------- Normalization, Cost & Description ----------

        internal static void NormalizeBlastRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null || unit == null) return;
            string active = GetActiveMode(unit, recipe);
            recipe.SetSelection("AdmixtureFeat", active);

            if (active != ModeNone)
            {
                // Admixture feats strictly replace BlastType2.
                recipe.SetSelection("BlastType2", "");
            }

            if (active == ModeEnhancing)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Enhancement);
                var enh = BuildEnhancementSubRecipe(recipe);
                provider?.NormalizeRecipe(unit, enh);
                foreach (var f in EnhExcludedFlags)
                    enh.SetFlag(f, false);
                WriteBackPrefixedRecipe(recipe, enh, EnhPrefix);
            }
            else if (active == ModeGenerative)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Creation);
                var allowedList = provider?.GetTemplates(unit)
                    ?.Where(t => IsGenerativeTemplateKey(t.Key))
                    .Select(t => t.Key);
                var allowed = allowedList != null
                    ? new HashSet<string>(allowedList, StringComparer.Ordinal)
                    : null;

                string genMode = recipe.GetSelection(GenModeKey, SphereCreation.TemplateDropObject);
                if (allowed == null || allowed.Count == 0 || !allowed.Contains(genMode))
                    genMode = SphereCreation.TemplateDropObject;
                recipe.SetSelection(GenModeKey, genMode);

                var cre = BuildCreationSubRecipe(recipe, forOptionsDisplay: true, unit: unit);
                provider?.NormalizeRecipe(unit, cre);
                cre.SetFlag("NoConcentration", false);
                cre.SetFlag("AlterBurstMode", false);
                WriteBackPrefixedRecipe(recipe, cre, GenPrefix, GenModeKey);
            }
        }

        internal static int CalculateExtraSpCost(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            string active = GetActiveMode(unit, recipe);
            if (active == ModeEnhancing)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Enhancement);
                var enh = BuildEnhancementSubRecipe(recipe);
                // Base +1 SP for Admixture + Enhancement effect's extra SP (Mass SP is 0 per user ruling).
                int extra = provider != null ? provider.CalculateCost(unit, enh) : 0;
                return 1 + extra;
            }
            if (active == ModeGenerative)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Creation);
                var cre = BuildCreationSubRecipe(recipe, forOptionsDisplay: true, unit: unit);
                // Creation.CalculateCost includes the base 1 SP for Create/Alter;
                // Admixture feat replaces that with its +1 SP surcharge plus any optional extras.
                int creTotal = provider != null ? provider.CalculateCost(unit, cre) : 1;
                return Math.Max(1, creTotal);
            }
            return 0;
        }

        internal static string DescribeAddon(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            string active = GetActiveMode(unit, recipe);
            if (active == ModeEnhancing)
            {
                var enh = BuildEnhancementSubRecipe(recipe);
                string e1 = SphereEnhancement.EffectLabel(enh.GetSelection("Effect1", SphereEnhancement.OptEquipMain));
                string e2 = enh.GetSelection("Effect2", "");
                string label = string.IsNullOrEmpty(e2) ? e1 : $"{e1} + {SphereEnhancement.EffectLabel(e2)}";
                bool hasMass = SphereEnhancement.MassTalent != null && unit != null && unit.HasFact(SphereEnhancement.MassTalent);
                return $"结附混爆：{label}（{(hasMass ? "全体受创目标" : "首个受创目标")}）";
            }
            if (active == ModeGenerative)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Creation);
                string genMode = recipe.GetSelection(GenModeKey, SphereCreation.TemplateDropObject);
                string modeLabel = provider?.GetTemplates(unit)?.FirstOrDefault(t => t.Key == genMode)?.Label ?? genMode;
                return $"衍变混爆：{modeLabel}";
            }
            return "";
        }

        // ---------- Workbench UI Forwarding ----------

        internal static void AddChoiceGroups(UnitDescriptor unit, SphereAbilityRecipe recipe, List<WorkbenchChoiceGroup> groups)
        {
            if (unit == null || recipe == null) return;
            bool hasAdmix = SphereDestruction.AdmixtureTalent != null && unit.HasFact(SphereDestruction.AdmixtureTalent);
            if (!hasAdmix) return;

            var modeItems = new List<WorkbenchOptionItem>();
            if (HasEnhancing(unit) && SpheresCore.HasEnhancementSphere(unit))
                modeItems.Add(new WorkbenchOptionItem(ModeEnhancing, "结附混爆", "替代第二轰击类型（+1 SP），对受创目标独立施加结附效果（独立 SR 与意志豁免；有群体附魔则全员生效且不额外扣 SP）。"));
            if (HasGenerative(unit) && SpheresCore.HasCreationSphere(unit))
                modeItems.Add(new WorkbenchOptionItem(ModeGenerative, "衍变混爆", "替代第二轰击类型（+1 SP），对受创目标附加改变效果或坠落造物/坠落武器（独立 SR/攻击检定）。"));

            if (modeItems.Count == 0) return;

            groups.Add(new WorkbenchChoiceGroup("AdmixtureFeat", "混爆专长（替代第二轰击类型）", true, "无", modeItems));

            string active = GetActiveMode(unit, recipe);
            if (active == ModeEnhancing)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Enhancement);
                if (provider == null) return;
                var enh = BuildEnhancementSubRecipe(recipe);
                foreach (var g in provider.GetChoiceGroups(unit, enh))
                {
                    if (g == null || string.IsNullOrEmpty(g.GroupId)) continue;
                    groups.Add(new WorkbenchChoiceGroup(
                        EnhPrefix + g.GroupId,
                        "结附混爆：" + g.Title,
                        g.IsNullable,
                        g.NullLabel,
                        g.Items));
                }
            }
            else if (active == ModeGenerative)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Creation);
                if (provider == null) return;

                var templates = provider.GetTemplates(unit)?
                    .Where(t => IsGenerativeTemplateKey(t.Key))
                    .Select(t => new WorkbenchOptionItem(t.Key, t.Label, t.Description))
                    .ToList() ?? new List<WorkbenchOptionItem>();

                if (templates.Count > 0)
                    groups.Add(new WorkbenchChoiceGroup(GenModeKey, "衍变混爆：附加效果", false, "", templates));

                var cre = BuildCreationSubRecipe(recipe, forOptionsDisplay: true, unit: unit);
                foreach (var g in provider.GetChoiceGroups(unit, cre))
                {
                    if (g == null || string.IsNullOrEmpty(g.GroupId) || GenExcludedGroups.Contains(g.GroupId)) continue;
                    groups.Add(new WorkbenchChoiceGroup(
                        GenPrefix + g.GroupId,
                        "衍变混爆：" + g.Title,
                        g.IsNullable,
                        g.NullLabel,
                        g.Items));
                }
            }
        }

        internal static void AddToggleOptions(UnitDescriptor unit, SphereAbilityRecipe recipe, List<WorkbenchOptionItem> list)
        {
            string active = GetActiveMode(unit, recipe);
            if (active == ModeEnhancing)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Enhancement);
                if (provider == null) return;
                var enh = BuildEnhancementSubRecipe(recipe);
                foreach (var opt in provider.GetToggleOptions(unit, enh))
                {
                    if (opt == null || string.IsNullOrEmpty(opt.Id) || EnhExcludedFlags.Contains(opt.Id)) continue;
                    list.Add(new WorkbenchOptionItem(
                        EnhPrefix + opt.Id,
                        "结附：" + opt.Label,
                        opt.Description,
                        opt.ExtraSpCost,
                        opt.GroupKey,
                        opt.GroupLabel,
                        opt.SubLabel,
                        opt.Icon));
                }
            }
            else if (active == ModeGenerative)
            {
                var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Creation);
                if (provider == null) return;
                var cre = BuildCreationSubRecipe(recipe, forOptionsDisplay: true, unit: unit);
                foreach (var opt in provider.GetToggleOptions(unit, cre))
                {
                    if (opt == null || string.IsNullOrEmpty(opt.Id) || GenExcludedFlags.Contains(opt.Id)) continue;
                    list.Add(new WorkbenchOptionItem(
                        GenPrefix + opt.Id,
                        "衍变：" + opt.Label,
                        opt.Description,
                        opt.ExtraSpCost,
                        opt.GroupKey,
                        opt.GroupLabel,
                        opt.SubLabel,
                        opt.Icon));
                }
            }
        }

        internal static Sprite GetOptionIcon(string category, string valueId)
        {
            if (string.IsNullOrEmpty(category)) return null;
            if (category.StartsWith("Group:" + EnhPrefix, StringComparison.Ordinal))
            {
                string inner = "Group:" + category.Substring(("Group:" + EnhPrefix).Length);
                return SphereWorkbenchRegistry.GetProvider(SphereIds.Enhancement)?.GetOptionIcon(inner, valueId);
            }
            if (category.StartsWith("Group:" + GenPrefix, StringComparison.Ordinal))
            {
                string inner = "Group:" + category.Substring(("Group:" + GenPrefix).Length);
                return SphereWorkbenchRegistry.GetProvider(SphereIds.Creation)?.GetOptionIcon(inner, valueId);
            }
            return null;
        }

        // ---------- Runtime Execution ----------

        internal static void TryExecuteAfterBlast(
            MechanicsContext context,
            UnitEntityData caster,
            UnitEntityData target,
            SphereAbilityRecipe blastRecipe,
            bool blastDamagedOrAffected)
        {
            if (context == null || caster?.Descriptor == null || target?.Descriptor == null || blastRecipe == null) return;
            if (!blastDamagedOrAffected || target.Descriptor.State.IsDead) return;

            string active = GetActiveMode(caster.Descriptor, blastRecipe);
            if (active == ModeNone) return;

            var castRoot = context.SourceAbilityContext ?? context;

            if (active == ModeEnhancing)
            {
                bool hasMass = SphereEnhancement.MassTalent != null && caster.Descriptor.HasFact(SphereEnhancement.MassTalent);
                if (!hasMass)
                {
                    if (s_EnhAppliedCasts.TryGetValue(castRoot, out _)) return;
                    s_EnhAppliedCasts.Add(castRoot, new object());
                }

                // Independent Enhancement SR check & Will save (even if Destruction blast ignores SR).
                int enhCl = SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Enhancement);
                int enhDc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Enhancement);
                var enhRecipe = BuildEnhancementSubRecipe(blastRecipe);
                SphereWorkbenchRegistry.GetProvider(SphereIds.Enhancement)?.NormalizeRecipe(caster.Descriptor, enhRecipe);

                bool prevSuppress = SuppressIgnoreSR;
                SuppressIgnoreSR = true;
                try
                {
                    var enhCtx = CreateScaledContext(context, enhCl, enhDc);
                    ContextActionSphereEnhance.ExecuteEnhance(enhCtx, caster, target, enhRecipe, isAdmixtureForcedSingle: true);
                }
                finally
                {
                    SuppressIgnoreSR = prevSuppress;
                }
            }
            else if (active == ModeGenerative)
            {
                var creRecipe = BuildCreationSubRecipe(blastRecipe, forOptionsDisplay: false, unit: caster.Descriptor);
                SphereWorkbenchRegistry.GetProvider(SphereIds.Creation)?.NormalizeRecipe(caster.Descriptor, creRecipe);
                string genMode = creRecipe.TemplateKey;
                bool isAlter = IsAlterTemplateKey(genMode);

                if (isAlter)
                {
                    bool hasBurst = SphereCreation.HasAlteringBurst(caster.Descriptor);
                    if (!hasBurst)
                    {
                        if (s_GenAlterAppliedCasts.TryGetValue(castRoot, out _)) return;
                        s_GenAlterAppliedCasts.Add(castRoot, new object());
                    }

                    bool wide = hasBurst && creRecipe.HasFlag("BurstWide");
                    bool halfVolume = hasBurst && !wide;
                    bool allowMagical = !hasBurst || (wide && SphereCreation.HasPotentAlteration(caster.Descriptor));

                    bool prevSuppress = SuppressIgnoreSR;
                    SuppressIgnoreSR = true;
                    try
                    {
                        var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, target));
                        if (sr.IsSpellResisted) return;

                        int creCl = SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation);
                        int creDc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Creation);
                        var creCtx = CreateScaledContext(context, creCl, creDc);
                        ContextActionSphereCreate.ExecuteAlterSingleForAdmixture(creCtx, caster, target, creRecipe, halfVolume, allowMagical);
                    }
                    finally
                    {
                        SuppressIgnoreSR = prevSuppress;
                    }
                }
                else
                {
                    // Drop Object / Drop Weapon: separate attack roll per object/weapon.
                    // Divided Creation drops multiple objects or weapons within volume limit.
                    int creCl = SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation);
                    int creDc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Creation);
                    var creCtx = CreateScaledContext(context, creCl, creDc);
                    ContextActionSphereCreate.ExecuteCreate(creCtx, caster, target, creRecipe);
                }
            }
        }

        private static MechanicsContext CreateScaledContext(MechanicsContext source, int cl, int dc)
        {
            if (source == null) return null;
            try
            {
                var nested = new MechanicsContext(
                    source.MaybeCaster,
                    source.MaybeOwner,
                    source.AssociatedBlueprint,
                    source,
                    source.MainTarget);
                if (nested.Params != null)
                {
                    nested.Params.CasterLevel = Math.Max(1, cl);
                    nested.Params.DC = dc;
                    return nested;
                }
            }
            catch { }
            return source;
        }
    }
}
