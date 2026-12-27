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
    internal static class SpheresRules
    {
        private static readonly Dictionary<BlueprintGuid, SphereTier> ClassTiers = new Dictionary<BlueprintGuid, SphereTier>();

        internal static void RegisterClass(BlueprintCharacterClass cls, SphereTier tier)
        {
            if (cls != null) ClassTiers[cls.AssetGuid] = tier;
        }

        internal static void ApplyRecipeMetamagic(AbilityData data, SphereAbilityRecipe recipe)
        {
            if (data == null || recipe == null) return;
            if (recipe.MetamagicMask == 0)
            {
                if (data.MetamagicData != null && data.MetamagicData.NotEmpty)
                    data.MetamagicData = null;
                return;
            }
            var md = new MetamagicData();
            uint mask = recipe.MetamagicMask & ~(uint)Metamagic.Heighten;
            for (int bit = 0; bit < 31; bit++)
            {
                uint flag = 1u << bit;
                if ((mask & flag) != 0)
                    md.Add((Metamagic)flag);
            }
            data.MetamagicData = md;
        }

        internal static void NotifySpellbookAndActionBar(UnitDescriptor unit)
        {
            if (unit == null) return;
            try
            {
                var settings = unit.Unit?.UISettings;
                if (settings != null)
                    settings.SetDirty();
            }
            catch { }
            try
            {
                EventBus.RaiseEvent<ILearnSpellHandler>(h => h.HandleLearnSpell());
            }
            catch { }
        }

        internal static List<(Metamagic Flag, string Name, Sprite Icon, int ExtraSp)> CollectOwnedMetamagicFeats(UnitDescriptor unit)
        {
            var result = new List<(Metamagic Flag, string Name, Sprite Icon, int ExtraSp)>();
            if (unit?.Progression?.Features?.Enumerable == null) return result;
            var seen = new HashSet<Metamagic>();
            foreach (var feat in unit.Progression.Features.Enumerable)
            {
                if (feat?.Blueprint == null) continue;
                var comp = feat.Blueprint.GetComponent<AddMetamagicFeat>();
                if (comp == null || comp.Metamagic == 0 || comp.Metamagic == Metamagic.Heighten) continue;
                if (!seen.Add(comp.Metamagic)) continue;
                int extraSp = GetSingleMetamagicCost(unit, comp.Metamagic);
                result.Add((comp.Metamagic, feat.Name, feat.Icon, extraSp));
            }
            return result;
        }

        internal static string FormatMetamagicMask(uint mask)
        {
            if (mask == 0) return "";
            try { return UIUtilityTexts.GetMetamagicList((Metamagic)mask); }
            catch { return ((Metamagic)mask).ToString(); }
        }

        internal static int CalculateMetamagicMaskExtraSp(UnitDescriptor unit, uint mask)
        {
            if (mask == 0) return 0;
            mask &= ~(uint)Metamagic.Heighten;
            int total = 0;
            for (int bit = 0; bit < 31; bit++)
            {
                uint flag = 1u << bit;
                if ((mask & flag) != 0)
                    total += GetSingleMetamagicCost(unit, (Metamagic)flag);
            }
            return Math.Max(0, total);
        }

        internal static void EnsureSpheresSpellbook(UnitDescriptor unit)
        {
            if (unit == null || SpheresCore.SpheresSpellbook == null) return;
            if (!IsSpherecaster(unit)) return;

            var sb = unit.DemandSpellbook(SpheresCore.SpheresSpellbook);
            if (sb == null) return;

            // Ensure base level >= 1 so save/load & Spellbook UI never treat it as empty/uninitialized
            if (sb.RawBaseLevel < 1)
                sb.AddBaseLevel();

            if (SpheresCore.HasDestructionSphere(unit) && SphereDestruction.BlastParent != null && !sb.IsKnown(SphereDestruction.BlastParent))
                sb.AddKnown(0, SphereDestruction.BlastParent, false);

            if (SpheresCore.HasEnhancementSphere(unit) && SphereEnhancement.EnhanceParent != null && !sb.IsKnown(SphereEnhancement.EnhanceParent))
                sb.AddKnown(0, SphereEnhancement.EnhanceParent, false);
            if (SpheresCore.HasCreationSphere(unit) && SphereCreation.CreateParent != null && !sb.IsKnown(SphereCreation.CreateParent))
                sb.AddKnown(0, SphereCreation.CreateParent, false);
            if (SpheresCore.HasProtectionSphere(unit) && SphereProtection.AegisParent != null && !sb.IsKnown(SphereProtection.AegisParent))
                sb.AddKnown(0, SphereProtection.AegisParent, false);

            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part?.RegisteredSpells != null)
            {
                foreach (var reg in part.RegisteredSpells)
                {
                    if (reg == null) continue;
                    var recipe = reg.GetEffectiveRecipe();
                    var provider = SphereWorkbenchRegistry.GetProvider(recipe.SphereId);
                    var bp = provider?.GetCustomSlotBlueprint(recipe.TemplateKey, reg.SlotIndex)
                             ?? SphereDestruction.GetCustomSlotBlueprint(reg.ShapeId, reg.SlotIndex);
                    if (bp != null)
                    {
                        if (!sb.IsKnown(bp))
                            sb.AddKnown(Math.Max(0, Math.Min(10, reg.Circle)), bp, false);
                        var known = sb.GetKnownSpells(Math.Max(0, Math.Min(10, reg.Circle))).FirstOrDefault(a => a?.Blueprint == bp);
                        if (known != null)
                            ApplyRecipeMetamagic(known, recipe);
                    }
                }
            }
        }

        internal static bool IsSpherecaster(UnitDescriptor unit)
            => GetTotalSphereClassLevel(unit) > 0;

        internal static int GetTotalSphereClassLevel(UnitDescriptor unit)
        {
            if (unit?.Progression == null) return 0;
            int total = 0;
            foreach (var cd in unit.Progression.Classes)
            {
                if (cd?.CharacterClass == null) continue;
                if (ClassTiers.ContainsKey(cd.CharacterClass.AssetGuid))
                    total += cd.Level;
            }
            return total;
        }

        internal static int GetMSB(UnitDescriptor unit) => GetTotalSphereClassLevel(unit);

        internal static int GetMSD(UnitDescriptor unit) => 11 + GetMSB(unit);

        internal static int GetTotalTalentPoints(UnitDescriptor unit)
        {
            if (unit?.Progression == null || !IsSpherecaster(unit)) return 0;
            int total = 2; // First spherecasting class level grants 2 bonus magic talents
            if (Incanter.Class != null)
            {
                int incLv = unit.Progression.GetClassLevel(Incanter.Class);
                if (incLv > 0)
                    total += incLv + (incLv + 1) / 2; // 1 per level + 1 at odd levels
            }
            if (SpheresCore.ExtraMagicTalentFeat != null)
            {
                var extra = unit.Progression.Features.GetFact(SpheresCore.ExtraMagicTalentFeat);
                if (extra != null) total += extra.GetRank();
            }
            return total;
        }

        internal static int GetSpentTalentPoints(UnitDescriptor unit)
        {
            var part = unit?.Unit?.Get<UnitPartSpheres>();
            return part?.LearnedTalents?.Count ?? 0;
        }

        internal static int GetRemainingTalentPoints(UnitDescriptor unit)
            => Math.Max(0, GetTotalTalentPoints(unit) - GetSpentTalentPoints(unit));

        internal static bool LearnTalent(UnitEntityData unit, string token, BlueprintFeature feat)
        {
            if (unit?.Descriptor == null || feat == null) return false;
            if (GetRemainingTalentPoints(unit.Descriptor) <= 0) return false;
            var part = unit.Ensure<UnitPartSpheres>();
            part.EnsurePresets();
            if (part.LearnedTalents.Contains(token) && feat.Ranks <= 1) return false;
            int currentCount = part.LearnedTalents.Count(t => t == token);
            if (currentCount >= feat.Ranks) return false;
            part.LearnedTalents.Add(token);
            unit.AddFact(feat);
            return true;
        }

        internal static int GetBaseCasterLevel(UnitDescriptor unit)
        {
            if (unit?.Progression == null) return 0;
            int quarters = 0;
            int totalLevels = 0;
            foreach (var cd in unit.Progression.Classes)
            {
                if (cd?.CharacterClass == null) continue;
                if (!ClassTiers.TryGetValue(cd.CharacterClass.AssetGuid, out var tier)) continue;
                totalLevels += cd.Level;
                switch (tier)
                {
                    case SphereTier.High: quarters += cd.Level * 4; break;
                    case SphereTier.Mid: quarters += cd.Level * 3; break;
                    case SphereTier.Low: quarters += cd.Level * 2; break;
                }
            }
            if (totalLevels <= 0) return 0;
            int cl = Math.Max(1, quarters / 4);

            // Tradition Boons: Empowered Abilities & Deathful Magic (performance bonus -> take highest)
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part != null)
            {
                int boonBonus = 0;
                if (part.BoonEmpowered)
                {
                    int curSp = GetCurrentSpellPoints(unit);
                    int maxSp = GetSpellPoolMax(unit);
                    if (curSp <= 0) boonBonus = Math.Max(boonBonus, 2);
                    else if (curSp <= maxSp / 2) boonBonus = Math.Max(boonBonus, 1);
                }
                if (part.BoonDeathful && unit.Unit?.Stats?.HitPoints != null)
                {
                    int maxHp = Math.Max(1, unit.Unit.Stats.HitPoints.ModifiedValue);
                    int curHp = Math.Max(0, unit.Unit.HPLeft);
                    if (curHp <= maxHp / 4) boonBonus = Math.Max(boonBonus, 2);
                    else if (curHp <= maxHp / 2) boonBonus = Math.Max(boonBonus, 1);
                }
                cl += boonBonus;
            }
            return cl;
        }

        internal static int GetSphereCasterLevel(UnitDescriptor unit, string sphereId)
        {
            if (unit == null || !IsSpherecaster(unit)) return 0;
            int cl = GetBaseCasterLevel(unit);
            if (sphereId == SphereIds.Destruction && SpheresCore.DestructionFocusFeature != null && unit.HasFact(SpheresCore.DestructionFocusFeature))
                cl += 1;
            if (sphereId == SphereIds.Destruction && Incanter.DestructionSpecFeature != null && unit.HasFact(Incanter.DestructionSpecFeature))
                cl += 1;
            return Math.Max(1, cl);
        }

        internal static StatType GetCastingAbility(UnitDescriptor unit)
        {
            var part = unit?.Unit?.Get<UnitPartSpheres>();
            return part != null ? part.CastingAbility : StatType.Intelligence;
        }

        internal static int GetCastingModifier(UnitDescriptor unit)
        {
            if (unit?.Stats == null) return 0;
            var stat = GetCastingAbility(unit);
            return (unit.Stats.GetStat(stat) as ModifiableValueAttributeStat)?.Bonus ?? 0;
        }

        internal static int GetSphereDC(UnitDescriptor unit, string sphereId)
        {
            return 10 + GetSphereCasterLevel(unit, sphereId) / 2 + GetCastingModifier(unit);
        }

        internal static int GetUnspentDrawbackPoolBonus(int unspentDrawbacks, int totalSphereLevels)
        {
            if (unspentDrawbacks <= 0 || totalSphereLevels <= 0) return 0;
            switch (unspentDrawbacks)
            {
                case 1: return 1 + totalSphereLevels / 6;
                case 2: return 1 + totalSphereLevels / 3;
                case 3: return (totalSphereLevels + 1) / 2;
                case 4: return 1 + (totalSphereLevels * 2) / 3;
                default: return totalSphereLevels; // 5+ drawbacks: +1 per spherecaster level
            }
        }

        internal static int GetPreviewSpellPoolMax(UnitDescriptor unit)
        {
            if (unit == null) return 0;
            int totalLevels = GetTotalSphereClassLevel(unit);
            if (totalLevels <= 0) return 0;
            int cam = GetCastingModifier(unit);
            var part = unit.Unit?.Get<UnitPartSpheres>();
            int unspentDrawbacks = part != null ? part.GetUnspentDrawbackCount() : 4; // Default Wizard preset has 4 unspent drawbacks
            int traditionBonus = GetUnspentDrawbackPoolBonus(unspentDrawbacks, totalLevels);
            return Math.Max(1, totalLevels + cam + traditionBonus);
        }

        internal static int GetSpellPoolMax(UnitDescriptor unit)
        {
            if (unit == null) return 0;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part == null || !part.TraditionLocked) return 0;
            return GetPreviewSpellPoolMax(unit);
        }

        internal static int GetCurrentSpellPoints(UnitDescriptor unit)
        {
            if (unit?.Resources == null || SpheresCore.SpellPoolResource == null) return 0;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part == null || !part.TraditionLocked) return 0;
            return unit.Resources.GetResourceAmount(SpheresCore.SpellPoolResource);
        }

        internal static bool HasEnoughSP(UnitDescriptor unit, string sphereId, int cost)
        {
            if (cost <= 0) return true;
            if (unit == null || SpheresCore.SpellPoolResource == null) return false;
            if (unit.Resources.GetResourceAmount(SpheresCore.SpellPoolResource) < cost) return false;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part != null && part.IsPreparedCaster)
            {
                if (part.GetRemainingPrepared(sphereId) < cost) return false;
            }
            return true;
        }

        internal static bool SpendSP(UnitDescriptor unit, string sphereId, int cost)
        {
            if (cost <= 0) return true;
            if (!HasEnoughSP(unit, sphereId, cost)) return false;
            unit.Resources.Spend(SpheresCore.SpellPoolResource, cost);
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part != null && part.IsPreparedCaster)
                part.RecordPreparedSpend(sphereId, cost);
            return true;
        }

        internal static bool IsSphereAbility(BlueprintAbility bp)
            => bp?.GetComponent<SphereAbilityComponent>() != null;

        internal static int GetSingleMetamagicCost(UnitDescriptor unit, Metamagic metamagic)
        {
            if (metamagic == Metamagic.Heighten || metamagic == 0) return 0;
            int cost = metamagic.DefaultCost();
            var features = unit?.Unit?.State?.Features;
            if (features != null &&
                ((metamagic == Metamagic.Empower && (bool)features.FavoriteMetamagicEmpower) ||
                 (metamagic == Metamagic.Maximize && (bool)features.FavoriteMetamagicMaximize) ||
                 (metamagic == Metamagic.Quicken && (bool)features.FavoriteMetamagicQuicken) ||
                 (metamagic == Metamagic.Reach && (bool)features.FavoriteMetamagicReach) ||
                 (metamagic == Metamagic.Extend && (bool)features.FavoriteMetamagicExtend) ||
                 (metamagic == Metamagic.Selective && (bool)features.FavoriteMetamagicSelective) ||
                 (metamagic == Metamagic.Bolstered && (bool)features.FavoriteMetamagicBolstered) ||
                 (metamagic == Metamagic.Persistent && (bool)features.FavoriteMetamagicPersistent) ||
                 (metamagic == Metamagic.Piercing && (bool)features.FavoriteMetamagicPiercing) ||
                 (metamagic == Metamagic.Intensified && (bool)features.FavoriteMetamagicIntensified)))
            {
                cost--;
            }
            if (metamagic != Metamagic.CompletelyNormal)
                cost = Math.Max(0, cost);
            return cost;
        }

        internal static int GetMetamagicCount(AbilityData ability)
        {
            if (ability?.MetamagicData == null || !ability.MetamagicData.NotEmpty) return 0;
            uint mask = (uint)(ability.MetamagicData.MetamagicMask & ~Metamagic.Heighten);
            int count = 0;
            while (mask != 0)
            {
                count += (int)(mask & 1u);
                mask >>= 1;
            }
            return count;
        }

        [ThreadStatic]
        internal static bool s_CalculatingMetamagicSpCost;

        [ThreadStatic]
        internal static int? s_TooltipOverrideCL;

        [ThreadStatic]
        internal static int? s_TooltipOverrideDC;

        [ThreadStatic]
        internal static bool s_InTooltipParams;

        internal static int GetMetamagicExtraSpCost(AbilityData ability)
        {
            if (ability?.MetamagicData == null || !ability.MetamagicData.NotEmpty) return 0;
            uint mask = (uint)(ability.MetamagicData.MetamagicMask & ~Metamagic.Heighten);
            if (mask == 0) return 0;

            var sb = ability.Spellbook ?? ability.Caster?.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb != null && ability.Blueprint != null)
            {
                var applied = new List<Metamagic>();
                for (int bit = 0; bit < 31; bit++)
                {
                    uint flag = 1u << bit;
                    if ((mask & flag) != 0)
                        applied.Add((Metamagic)flag);
                }
                if (applied.Count > 0)
                {
                    bool prev = s_CalculatingMetamagicSpCost;
                    s_CalculatingMetamagicSpCost = true;
                    try
                    {
                        var rule = Kingmaker.RuleSystem.Rulebook.Trigger(
                            new RuleApplyMetamagic(sb, ability.Blueprint, applied, 0, 0));
                        return Math.Max(0, rule.Result.SpellLevelCost);
                    }
                    finally
                    {
                        s_CalculatingMetamagicSpCost = prev;
                    }
                }
            }

            int total = 0;
            for (int bit = 0; bit < 31; bit++)
            {
                uint flag = 1u << bit;
                if ((mask & flag) != 0)
                    total += GetSingleMetamagicCost(ability.Caster, (Metamagic)flag);
            }
            return Math.Max(0, total);
        }

        // Action step scale: 0 = Free, 1 = Swift, 2 = Move, 3 = Standard, 4 = Full-Round
        internal static int GetBaseActionStep(AbilityData ability)
        {
            if (ability?.Blueprint == null) return 3;
            var bp = ability.Blueprint;
            var comp = bp.GetComponent<SphereAbilityComponent>();
            if (comp != null && comp.IsDestructiveBlast)
            {
                bool isAura = bp == SphereDestruction.BlastEnergyAura || (comp.IsCustomRegisteredSlot && comp.SlotShapeId == "EnergyAura");
                bool isSat = bp == SphereDestruction.BlastEnergySatellite || (comp.IsCustomRegisteredSlot && comp.SlotShapeId == "EnergySatellite");
                bool isRebuff = bp == SphereDestruction.BlastRebuff || (comp.IsCustomRegisteredSlot && comp.SlotShapeId == "Rebuff");
                var unit = ability.Caster;
                if (isRebuff)
                {
                    if (unit?.Unit != null)
                    {
                        var recipe = SphereDestruction.ResolveRecipe(unit, bp, "Rebuff");
                        if (recipe.HasFlag("RebuffSwift"))
                            return 1;
                    }
                    return 3;
                }
                if (isSat)
                {
                    if (unit?.Unit != null)
                    {
                        var recipe = SphereDestruction.ResolveRecipe(unit, bp, "EnergySatellite");
                        if (recipe.HasFlag("MultiSatellite") && SphereDestruction.GetMaxSatellites(unit) > 1)
                            return 4;
                    }
                    return 3;
                }
                if (unit?.Unit != null && SphereDestruction.GatherEnergyTalent != null && unit.HasFact(SphereDestruction.GatherEnergyTalent))
                {
                    var preset = SphereDestruction.ResolvePreset(unit, bp);
                    if (preset?.GatherEnergy == true)
                        return isAura ? 3 : 4;
                }
                if (isAura) return 2;
            }

            if (bp.IsFullRoundAction) return 4;
            switch (bp.ActionType)
            {
                case UnitCommand.CommandType.Free: return 0;
                case UnitCommand.CommandType.Swift: return 1;
                case UnitCommand.CommandType.Move: return 2;
                default: return 3;
            }
        }

        internal static int GetEffectiveActionStep(AbilityData ability)
        {
            int baseStep = GetBaseActionStep(ability);
            int count = GetMetamagicCount(ability);
            if (count <= 0) return Math.Max(1, baseStep);

            bool hasQuicken = ability.HasMetamagic(Metamagic.Quicken);
            int delta = hasQuicken ? (count - 1 - 2) : count;
            int minStep = 1;
            var bp = ability.Blueprint;
            var comp = bp?.GetComponent<SphereAbilityComponent>();
            if (comp != null && comp.IsDestructiveBlast && (bp == SphereDestruction.BlastEnergyStrike || (comp.IsCustomRegisteredSlot && comp.SlotShapeId == "EnergyStrike")))
                minStep = 3; // Energy Strike cannot be reduced below Standard action
            return Math.Max(minStep, Math.Min(4, baseStep + delta));
        }

        internal static string DescribeActionStep(int step)
        {
            switch (step)
            {
                case 0: return "自由动作";
                case 1: return "迅捷动作";
                case 2: return "移动动作";
                case 3: return "标准动作";
                default: return "整轮动作";
            }
        }

        internal static bool RegisterCustomSpellToBook(UnitEntityData unit, int circle, string customName, ISphereWorkbenchProvider provider, SphereAbilityRecipe draft)
        {
            if (unit?.Descriptor == null || provider == null || draft == null || SpheresCore.SpheresSpellbook == null) return false;
            circle = Math.Max(0, Math.Min(10, circle));
            var part = unit.Ensure<UnitPartSpheres>();
            part.EnsurePresets();

            var normalized = draft.Clone();
            provider.NormalizeRecipe(unit.Descriptor, normalized);
            string templateKey = string.IsNullOrEmpty(normalized.TemplateKey) ? "Ray" : normalized.TemplateKey;
            int maxSlots = provider.GetCustomSlotCount(templateKey);
            int freeSlot = SphereWorkbenchLogic.FindSlot(maxSlots, part.RegisteredSpells.Where(r =>
            {
                var er = r.GetEffectiveRecipe();
                return er.SphereId == provider.SphereId && er.TemplateKey == templateKey;
            }).Select(r => r.SlotIndex), -1);
            if (freeSlot < 0) return false;

            var bp = provider.GetCustomSlotBlueprint(templateKey, freeSlot);
            if (bp == null) return false;

            unit.Descriptor.DemandSpellbook(SpheresCore.SpheresSpellbook);
            var sb = unit.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb == null) return false;

            var entry = new RegisteredSphereSpell
            {
                BlueprintGuid = bp.AssetGuid.ToString(),
                SphereId = provider.SphereId,
                TemplateKey = templateKey,
                ShapeId = templateKey,
                SlotIndex = freeSlot,
                Circle = circle,
                CustomName = string.IsNullOrWhiteSpace(customName) ? provider.DisplayName : customName.Trim(),
                Recipe = normalized
            };
            part.RegisteredSpells.Add(entry);
            sb.RemoveSpell(bp);
            var addedData = sb.AddKnown(circle, bp, true);
            if (addedData == null && !sb.IsKnown(bp))
            {
                part.RegisteredSpells.Remove(entry);
                return false;
            }
            if (addedData != null)
                ApplyRecipeMetamagic(addedData, normalized);
            EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.AddSpellHandler(addedData ?? new AbilityData(bp, sb, circle)));
            NotifySpellbookAndActionBar(unit.Descriptor);
            return true;
        }

        internal static bool RegisterCustomSpellToBook(UnitEntityData unit, int circle, string customName, DestructionBlastPreset draft)
        {
            if (draft == null) return false;
            var provider = SphereWorkbenchRegistry.GetProvider(SphereIds.Destruction);
            if (provider == null) return false;
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = string.IsNullOrEmpty(draft.ShapeId) ? "Ray" : draft.ShapeId
            };
            r.SetSelection("BlastType1", draft.BlastType1);
            r.SetSelection("BlastType2", draft.BlastType2);
            r.SetFlag("EnhanceDamage", draft.EnhanceDamage);
            r.SetFlag("GatherEnergy", draft.GatherEnergy);
            r.SetFlag("ExpandOrb", draft.ExpandOrb);
            return RegisterCustomSpellToBook(unit, circle, customName, provider, r);
        }

        internal static bool UpdateCustomSpellInBook(
            UnitEntityData unit,
            RegisteredSphereSpell existing,
            int circle,
            string customName,
            ISphereWorkbenchProvider provider,
            SphereAbilityRecipe draft)
        {
            if (existing == null)
                return RegisterCustomSpellToBook(unit, circle, customName, provider, draft);
            if (unit?.Descriptor == null || provider == null || draft == null || SpheresCore.SpheresSpellbook == null) return false;

            circle = Math.Max(0, Math.Min(10, circle));
            var normalized = draft.Clone();
            provider.NormalizeRecipe(unit.Descriptor, normalized);
            string newTemplateKey = string.IsNullOrEmpty(normalized.TemplateKey) ? "Ray" : normalized.TemplateKey;
            var oldRecipe = existing.GetEffectiveRecipe();

            if (oldRecipe.SphereId == provider.SphereId && oldRecipe.TemplateKey == newTemplateKey)
            {
                var bp = provider.GetCustomSlotBlueprint(newTemplateKey, existing.SlotIndex);
                if (bp == null) return false;
                unit.Descriptor.DemandSpellbook(SpheresCore.SpheresSpellbook);
                var sb = unit.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
                if (sb == null) return false;

                int oldCircle = existing.Circle;
                var before = existing.Clone();
                existing.Circle = circle;
                existing.CustomName = string.IsNullOrWhiteSpace(customName) ? provider.DisplayName : customName.Trim();
                existing.Recipe = normalized;
                existing.TemplateKey = newTemplateKey;
                existing.ShapeId = newTemplateKey;

                if (oldCircle != circle || !sb.IsKnown(bp))
                {
                    sb.RemoveSpell(bp);
                    var addedData = sb.AddKnown(circle, bp, true);
                    if (addedData == null && !sb.IsKnown(bp))
                    {
                        existing.Circle = oldCircle;
                        existing.CustomName = before.CustomName;
                        existing.Recipe = before.Recipe;
                        existing.TemplateKey = before.TemplateKey;
                        existing.ShapeId = before.ShapeId;
                        var restored = sb.AddKnown(oldCircle, bp, true);
                        if (restored != null) ApplyRecipeMetamagic(restored, oldRecipe);
                        NotifySpellbookAndActionBar(unit.Descriptor);
                        return false;
                    }
                    if (addedData != null)
                        ApplyRecipeMetamagic(addedData, normalized);
                    EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.RemoveSpellHandler(new AbilityData(bp, sb, oldCircle)));
                    EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.AddSpellHandler(addedData ?? new AbilityData(bp, sb, circle)));
                }
                else
                {
                    var known = sb.GetKnownSpells(circle).FirstOrDefault(a => a?.Blueprint == bp);
                    if (known != null)
                        ApplyRecipeMetamagic(known, normalized);
                }
                NotifySpellbookAndActionBar(unit.Descriptor);
                return true;
            }

            // A change of template needs a different blueprint. Reserve it before
            // removing the source: a failed registration must not lose its slot.
            if (!RegisterCustomSpellToBook(unit, circle, customName, provider, normalized))
                return false;
            UnregisterCustomSpellFromBook(unit, existing);
            return true;
        }

        internal static void UnregisterCustomSpellFromBook(UnitEntityData unit, RegisteredSphereSpell entry)
        {
            if (unit?.Descriptor == null || entry == null || SpheresCore.SpheresSpellbook == null) return;
            var part = unit.Get<UnitPartSpheres>();
            if (part == null) return;
            part.RegisteredSpells.Remove(entry);
            var recipe = entry.GetEffectiveRecipe();
            var provider = SphereWorkbenchRegistry.GetProvider(recipe.SphereId);
            var bp = provider?.GetCustomSlotBlueprint(recipe.TemplateKey, entry.SlotIndex)
                     ?? SphereDestruction.GetCustomSlotBlueprint(entry.ShapeId, entry.SlotIndex);
            var sb = unit.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (bp != null && sb != null)
            {
                sb.RemoveSpell(bp);
                EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.RemoveSpellHandler(new AbilityData(bp, sb, entry.Circle)));
                NotifySpellbookAndActionBar(unit.Descriptor);
            }
        }
    }
}
