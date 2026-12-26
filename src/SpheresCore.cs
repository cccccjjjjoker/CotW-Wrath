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
    public enum SphereTier
    {
        Low = 1,
        Mid = 2,
        High = 3
    }

    internal static class SphereIds
    {
        internal const string Destruction = "Destruction";
        internal const string Enhancement = "Enhancement";
        internal const string Creation = "Creation";
        internal const string Protection = "Protection";
        internal const string General = "General";

        internal static readonly string[] AllSpheres = { Destruction, Enhancement, Creation, Protection, General };

        internal static string DisplayName(string sphereId)
        {
            switch (sphereId)
            {
                case Destruction: return "破坏魔域";
                case Enhancement: return "附魔魔域";
                case Creation: return "创造魔域";
                case Protection: return "守护魔域";
                case General: return "通用能力与专长";
                default: return sphereId ?? "未知魔域";
            }
        }
    }

    internal sealed class SphereTalentEntry
    {
        internal readonly string Token;
        internal readonly string SphereId;
        internal readonly string Name;
        internal readonly string Description;
        internal readonly Func<BlueprintFeature> GetFeature;
        internal readonly Func<UnitDescriptor, bool> MeetsPrereq;

        internal SphereTalentEntry(
            string token,
            string sphereId,
            string name,
            string description,
            Func<BlueprintFeature> getFeature,
            Func<UnitDescriptor, bool> meetsPrereq)
        {
            Token = token;
            SphereId = sphereId;
            Name = name;
            Description = description;
            GetFeature = getFeature;
            MeetsPrereq = meetsPrereq;
        }
    }

    internal static class SphereTalentRegistry
    {
        private static readonly List<SphereTalentEntry> Entries = new List<SphereTalentEntry>();

        internal static void Register(SphereTalentEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Token)) return;
            if (!Entries.Any(e => e.Token == entry.Token))
                Entries.Add(entry);
        }

        internal static IReadOnlyList<SphereTalentEntry> AllTalents() => Entries;

        internal static BlueprintFeature FindByToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            return Entries.FirstOrDefault(e => e.Token == token)?.GetFeature?.Invoke();
        }
    }

    internal sealed class WorkbenchTemplateOption
    {
        internal readonly string Key;
        internal readonly string Label;
        internal readonly string Description;
        internal readonly string Prefix;

        internal WorkbenchTemplateOption(string key, string label, string description, string prefix = "形状")
        {
            Key = key;
            Label = label;
            Description = description;
            Prefix = string.IsNullOrEmpty(prefix) ? "形状" : prefix;
        }
    }

    internal sealed class WorkbenchOptionItem
    {
        internal readonly string Id;
        internal readonly string Label;
        internal readonly string Description;
        internal readonly int ExtraSpCost;
        internal readonly string GroupKey;
        internal readonly string GroupLabel;
        internal readonly string SubLabel;
        internal readonly Sprite Icon;

        internal WorkbenchOptionItem(
            string id,
            string label,
            string description,
            int extraSpCost = 0,
            string groupKey = null,
            string groupLabel = null,
            string subLabel = null,
            Sprite icon = null)
        {
            Id = id;
            Label = label;
            Description = description;
            ExtraSpCost = extraSpCost;
            GroupKey = groupKey;
            GroupLabel = groupLabel;
            SubLabel = subLabel;
            Icon = icon;
        }
    }

    internal sealed class WorkbenchChoiceGroup
    {
        internal readonly string GroupId;
        internal readonly string Title;
        internal readonly bool IsNullable;
        internal readonly string NullLabel;
        internal readonly IReadOnlyList<WorkbenchOptionItem> Items;

        internal WorkbenchChoiceGroup(
            string groupId,
            string title,
            bool isNullable,
            string nullLabel,
            IReadOnlyList<WorkbenchOptionItem> items)
        {
            GroupId = groupId;
            Title = title;
            IsNullable = isNullable;
            NullLabel = nullLabel;
            Items = items;
        }
    }

    internal interface ISphereWorkbenchProvider
    {
        string SphereId { get; }
        string DisplayName { get; }
        bool IsUnlocked(UnitDescriptor unit);
        SphereAbilityRecipe CreateDefaultRecipe();
        void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe);
        IReadOnlyList<WorkbenchTemplateOption> GetTemplates(UnitDescriptor unit);
        IReadOnlyList<WorkbenchChoiceGroup> GetChoiceGroups(UnitDescriptor unit, SphereAbilityRecipe recipe);
        IReadOnlyList<WorkbenchOptionItem> GetToggleOptions(UnitDescriptor unit, SphereAbilityRecipe recipe);
        int CalculateCost(UnitDescriptor unit, SphereAbilityRecipe recipe);
        bool IsFullRound(UnitDescriptor unit, SphereAbilityRecipe recipe);
        string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe);
        string GetSlotHintText(UnitDescriptor unit, SphereAbilityRecipe recipe);
        Sprite GetIcon(SphereAbilityRecipe recipe);
        Sprite GetOptionIcon(string category, string valueId);
        int GetCustomSlotCount(string templateKey);
        BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex);
        void ExecuteRecipe(SphereAbilityRecipe recipe, MechanicsContext context, TargetWrapper target);
    }

    internal static class SphereWorkbenchRegistry
    {
        private static readonly List<ISphereWorkbenchProvider> Providers = new List<ISphereWorkbenchProvider>();

        internal static void RegisterProvider(ISphereWorkbenchProvider provider)
        {
            if (provider == null || string.IsNullOrEmpty(provider.SphereId)) return;
            int idx = Providers.FindIndex(p => p.SphereId == provider.SphereId);
            if (idx >= 0) Providers[idx] = provider;
            else Providers.Add(provider);
        }

        internal static ISphereWorkbenchProvider GetProvider(string sphereId)
        {
            if (string.IsNullOrEmpty(sphereId)) return null;
            return Providers.FirstOrDefault(p => p.SphereId == sphereId);
        }

        internal static IReadOnlyList<ISphereWorkbenchProvider> AllProviders() => Providers;

        internal static IReadOnlyList<ISphereWorkbenchProvider> GetUnlockedProviders(UnitDescriptor unit)
        {
            return Providers.Where(p => unit != null && p.IsUnlocked(unit)).ToList();
        }
    }

    [Serializable]
    public sealed class SphereAbilityRecipe
    {
        [JsonProperty] public string SphereId = SphereIds.Destruction;
        [JsonProperty] public string TemplateKey = "Ray";
        [JsonProperty] public int BorderIndex = 0;
        [JsonProperty] public int BorderColorIndex = 0;
        [JsonProperty] public uint MetamagicMask = 0;
        [JsonProperty] public Dictionary<string, string> Selections = new Dictionary<string, string>();
        [JsonProperty] public HashSet<string> Flags = new HashSet<string>();

        public bool HasMetamagic(Metamagic metamagic)
            => metamagic != 0 && (MetamagicMask & (uint)metamagic) != 0;

        public void SetMetamagic(Metamagic metamagic, bool enabled)
        {
            if (metamagic == 0) return;
            if (enabled) MetamagicMask |= (uint)metamagic;
            else MetamagicMask &= ~(uint)metamagic;
        }

        public string GetSelection(string key, string defaultValue = "")
        {
            if (Selections == null || string.IsNullOrEmpty(key)) return defaultValue;
            return Selections.TryGetValue(key, out var val) && val != null ? val : defaultValue;
        }

        public void SetSelection(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (Selections == null) Selections = new Dictionary<string, string>();
            Selections[key] = value ?? "";
        }

        public bool HasFlag(string flag)
        {
            return Flags != null && !string.IsNullOrEmpty(flag) && Flags.Contains(flag);
        }

        public void SetFlag(string flag, bool enabled)
        {
            if (string.IsNullOrEmpty(flag)) return;
            if (Flags == null) Flags = new HashSet<string>();
            if (enabled) Flags.Add(flag);
            else Flags.Remove(flag);
        }

        public SphereAbilityRecipe Clone()
        {
            return new SphereAbilityRecipe
            {
                SphereId = SphereId,
                TemplateKey = TemplateKey,
                BorderIndex = BorderIndex,
                BorderColorIndex = BorderColorIndex,
                MetamagicMask = MetamagicMask,
                Selections = Selections != null
                    ? new Dictionary<string, string>(Selections)
                    : new Dictionary<string, string>(),
                Flags = Flags != null
                    ? new HashSet<string>(Flags)
                    : new HashSet<string>()
            };
        }
    }

    [Serializable]
    public sealed class DestructionBlastPreset
    {
        [JsonProperty] public string Name = "破坏轰击";
        [JsonProperty] public string ShapeId = "Ray";          // Ray, Touch, SculptCone, SculptLine, ExplosiveOrb
        [JsonProperty] public string BlastType1 = "Bludgeoning"; // Bludgeoning, Acid, Cold, Electricity, Fire, Force
        [JsonProperty] public string BlastType2 = "";            // Second type when Admixture is used
        [JsonProperty] public bool EnhanceDamage = false;        // +1 SP -> 1d6/CL (min 2d6)
        [JsonProperty] public bool GatherEnergy = false;         // Casting time +1 step -> -1 SP
        [JsonProperty] public int ExtendedRangeSteps = 0;        // 0, 1, 2
        [JsonProperty] public bool ExpandOrb = false;            // ExplosiveOrb +1 SP -> 10ft + 5ft/CL

        public DestructionBlastPreset Clone()
        {
            return new DestructionBlastPreset
            {
                Name = Name,
                ShapeId = ShapeId,
                BlastType1 = BlastType1,
                BlastType2 = BlastType2,
                EnhanceDamage = EnhanceDamage,
                GatherEnergy = GatherEnergy,
                ExtendedRangeSteps = ExtendedRangeSteps,
                ExpandOrb = ExpandOrb
            };
        }
    }

    [Serializable]
    public sealed class RegisteredSphereSpell
    {
        [JsonProperty] public string BlueprintGuid = "";
        [JsonProperty] public string SphereId = SphereIds.Destruction;
        [JsonProperty] public string TemplateKey = "";
        [JsonProperty] public string ShapeId = "Ray";
        [JsonProperty] public int SlotIndex = 0;
        [JsonProperty] public int Circle = 1; // 0..10
        [JsonProperty] public string CustomName = "破坏轰击";
        [JsonProperty] public DestructionBlastPreset Preset = new DestructionBlastPreset();
        [JsonProperty] public SphereAbilityRecipe Recipe;

        public SphereAbilityRecipe GetEffectiveRecipe()
        {
            if (Recipe != null) return Recipe;
            var p = Preset ?? new DestructionBlastPreset();
            string shape = !string.IsNullOrEmpty(TemplateKey) ? TemplateKey : (!string.IsNullOrEmpty(ShapeId) ? ShapeId : p.ShapeId);
            var r = new SphereAbilityRecipe
            {
                SphereId = string.IsNullOrEmpty(SphereId) ? SphereIds.Destruction : SphereId,
                TemplateKey = string.IsNullOrEmpty(shape) ? "Ray" : shape
            };
            r.SetSelection("BlastType1", string.IsNullOrEmpty(p.BlastType1) ? "Bludgeoning" : p.BlastType1);
            r.SetSelection("BlastType2", p.BlastType2 ?? "");
            r.SetFlag("EnhanceDamage", p.EnhanceDamage);
            r.SetFlag("GatherEnergy", p.GatherEnergy);
            r.SetFlag("ExpandOrb", p.ExpandOrb);
            return r;
        }

        public RegisteredSphereSpell Clone()
        {
            return new RegisteredSphereSpell
            {
                BlueprintGuid = BlueprintGuid,
                SphereId = SphereId,
                TemplateKey = TemplateKey,
                ShapeId = ShapeId,
                SlotIndex = SlotIndex,
                Circle = Circle,
                CustomName = CustomName,
                Preset = Preset != null ? Preset.Clone() : new DestructionBlastPreset(),
                Recipe = Recipe != null ? Recipe.Clone() : null
            };
        }
    }

    public enum SphereCastingType
    {
        Arcane = 0,
        Divine = 1,
        Psychic = 2
    }

    [TypeId("b7a1c0014d9a4c1b8e21a00100000001")]
    public sealed class UnitPartSpheres : UnitPart, IUnitPartSurviveRespec
    {
        // Tradition & Boons/Drawbacks
        [JsonProperty] public bool TraditionLocked = false;
        [JsonProperty] public StatType CastingAbility = StatType.Intelligence;
        [JsonProperty] public bool IsArcane = true;
        [JsonProperty] public SphereCastingType? CastingType = null;
        [JsonProperty] public bool VerbalCasting = true;
        [JsonProperty] public int SomaticRank = 2;          // 0, 1, 2
        [JsonProperty] public bool PreparedCaster = true;
        [JsonProperty] public bool EmotionalCasting = false;
        [JsonProperty] public bool BoonEmpowered = false;
        [JsonProperty] public bool BoonDeathful = false;

        // Prepared SP allocations (active until next rest vs pending for next rest)
        [JsonProperty] public Dictionary<string, int> PreparedAllocations = new Dictionary<string, int>();
        [JsonProperty] public Dictionary<string, int> PendingPreparedAllocations = null;
        [JsonProperty] public Dictionary<string, int> PreparedSpent = new Dictionary<string, int>();

        // Talents learned via Workbench
        [JsonProperty] public List<string> LearnedTalents = new List<string>();

        // Registered custom spells in SpheresSpellbook
        [JsonProperty] public List<RegisteredSphereSpell> RegisteredSpells = new List<RegisteredSphereSpell>();

        // Active workbench draft preset & generic draft recipes
        [JsonProperty] public List<DestructionBlastPreset> BlastPresets = new List<DestructionBlastPreset>();
        [JsonProperty] public int ActivePresetIndex = 0;
        [JsonProperty] public Dictionary<string, SphereAbilityRecipe> DraftRecipes = new Dictionary<string, SphereAbilityRecipe>();

        public bool ShouldSurviveRespec => true;

        public void CopyAfterRespec(UnitEntityData toUnit)
        {
            if (toUnit == null) return;
            var restored = toUnit.Ensure<UnitPartSpheres>();
            // On respec, unlock tradition & clear learned talents/registered spells so player can re-build cleanly
            restored.TraditionLocked = false;
            restored.CastingAbility = CastingAbility;
            restored.IsArcane = IsArcane;
            restored.CastingType = CastingType;
            restored.VerbalCasting = VerbalCasting;
            restored.SomaticRank = SomaticRank;
            restored.PreparedCaster = PreparedCaster;
            restored.EmotionalCasting = EmotionalCasting;
            restored.BoonEmpowered = BoonEmpowered;
            restored.BoonDeathful = BoonDeathful;
            restored.PreparedAllocations = new Dictionary<string, int>();
            restored.PendingPreparedAllocations = new Dictionary<string, int>();
            restored.PreparedSpent = new Dictionary<string, int>();
            restored.LearnedTalents = new List<string>();
            restored.RegisteredSpells = new List<RegisteredSphereSpell>();
            restored.BlastPresets = BlastPresets != null
                ? BlastPresets.Select(p => p.Clone()).ToList()
                : new List<DestructionBlastPreset>();
            restored.ActivePresetIndex = ActivePresetIndex;
            restored.DraftRecipes = new Dictionary<string, SphereAbilityRecipe>();
        }

        internal SphereAbilityRecipe GetDraftRecipe(UnitDescriptor unit, ISphereWorkbenchProvider provider)
        {
            if (provider == null) return new SphereAbilityRecipe();
            if (DraftRecipes == null) DraftRecipes = new Dictionary<string, SphereAbilityRecipe>();
            if (!DraftRecipes.TryGetValue(provider.SphereId, out var recipe) || recipe == null)
            {
                recipe = provider.CreateDefaultRecipe();
                DraftRecipes[provider.SphereId] = recipe;
            }
            provider.NormalizeRecipe(unit, recipe);
            return recipe;
        }

        public SphereCastingType GetCastingType()
        {
            if (CastingType.HasValue) return CastingType.Value;
            return IsArcane ? SphereCastingType.Arcane : SphereCastingType.Divine;
        }

        public void SetCastingType(SphereCastingType type)
        {
            CastingType = type;
            IsArcane = (type == SphereCastingType.Arcane);
        }

        public bool IsPreparedCaster => PreparedCaster;

        public int GetDrawbackCount()
        {
            int count = 0;
            if (VerbalCasting) count += 1;
            count += Math.Max(0, Math.Min(2, SomaticRank));
            if (PreparedCaster) count += 1;
            if (EmotionalCasting) count += 1;
            return count;
        }

        public int GetBoonCount()
        {
            int count = 0;
            if (BoonEmpowered) count += 1;
            if (BoonDeathful) count += 1;
            return count;
        }

        public int GetUnspentDrawbackCount()
        {
            return Math.Max(0, GetDrawbackCount() - GetBoonCount() * 2);
        }

        public void ApplyWizardStandardPreset()
        {
            CastingAbility = StatType.Intelligence;
            SetCastingType(SphereCastingType.Arcane);
            VerbalCasting = true;
            SomaticRank = 2;
            PreparedCaster = true;
            EmotionalCasting = false;
            BoonEmpowered = false;
            BoonDeathful = false;
        }

        public DestructionBlastPreset GetActivePreset()
        {
            EnsurePresets();
            if (ActivePresetIndex < 0 || ActivePresetIndex >= BlastPresets.Count)
                ActivePresetIndex = 0;
            return BlastPresets[ActivePresetIndex];
        }

        public void EnsurePresets()
        {
            if (BlastPresets == null) BlastPresets = new List<DestructionBlastPreset>();
            if (BlastPresets.Count == 0)
            {
                BlastPresets.Add(new DestructionBlastPreset
                {
                    Name = "基础射线轰击",
                    ShapeId = "Ray",
                    BlastType1 = "Bludgeoning"
                });
            }
            if (RegisteredSpells == null) RegisteredSpells = new List<RegisteredSphereSpell>();
            if (LearnedTalents == null) LearnedTalents = new List<string>();
        }

        public RegisteredSphereSpell FindRegisteredSpell(BlueprintGuid guid)
        {
            if (RegisteredSpells == null) return null;
            string s = guid.ToString();
            return RegisteredSpells.FirstOrDefault(x => string.Equals(x.BlueprintGuid, s, StringComparison.OrdinalIgnoreCase));
        }

        public int GetAllocated(string sphereId)
        {
            if (PreparedAllocations == null || string.IsNullOrEmpty(sphereId)) return 0;
            return PreparedAllocations.TryGetValue(sphereId, out int v) ? Math.Max(0, v) : 0;
        }

        public int GetSpent(string sphereId)
        {
            if (PreparedSpent == null || string.IsNullOrEmpty(sphereId)) return 0;
            return PreparedSpent.TryGetValue(sphereId, out int v) ? Math.Max(0, v) : 0;
        }

        public int GetTotalAllocated()
        {
            if (PreparedAllocations == null) return 0;
            int sum = 0;
            foreach (var kv in PreparedAllocations) sum += Math.Max(0, kv.Value);
            return sum;
        }

        public int GetRemainingPrepared(string sphereId)
        {
            return Math.Max(0, GetAllocated(sphereId) - GetSpent(sphereId));
        }

        public bool SetAllocation(string sphereId, int amount, int maxPool)
        {
            if (string.IsNullOrEmpty(sphereId)) return false;
            if (PreparedAllocations == null) PreparedAllocations = new Dictionary<string, int>();
            int currentOther = GetTotalAllocated() - GetAllocated(sphereId);
            int clamped = Math.Max(0, Math.Min(amount, Math.Max(0, maxPool - currentOther)));
            PreparedAllocations[sphereId] = clamped;
            return true;
        }

        public void EnsurePendingAllocations()
        {
            if (PendingPreparedAllocations != null) return;
            PendingPreparedAllocations = new Dictionary<string, int>();
            if (PreparedAllocations != null)
            {
                foreach (var kv in PreparedAllocations)
                    PendingPreparedAllocations[kv.Key] = Math.Max(0, kv.Value);
            }
        }

        public int GetPendingAllocated(string sphereId)
        {
            EnsurePendingAllocations();
            if (string.IsNullOrEmpty(sphereId)) return 0;
            return PendingPreparedAllocations.TryGetValue(sphereId, out int v) ? Math.Max(0, v) : 0;
        }

        public int GetTotalPendingAllocated()
        {
            EnsurePendingAllocations();
            int sum = 0;
            foreach (var kv in PendingPreparedAllocations) sum += Math.Max(0, kv.Value);
            return sum;
        }

        public bool SetPendingAllocation(string sphereId, int amount, int maxPool)
        {
            if (string.IsNullOrEmpty(sphereId)) return false;
            EnsurePendingAllocations();
            int currentOther = GetTotalPendingAllocated() - GetPendingAllocated(sphereId);
            int clamped = Math.Max(0, Math.Min(amount, Math.Max(0, maxPool - currentOther)));
            PendingPreparedAllocations[sphereId] = clamped;
            return true;
        }

        public bool HasPendingAllocationChanges()
        {
            EnsurePendingAllocations();
            foreach (var sid in SphereIds.AllSpheres)
            {
                if (GetAllocated(sid) != GetPendingAllocated(sid))
                    return true;
            }
            return false;
        }

        public void RecordPreparedSpend(string sphereId, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(sphereId)) return;
            if (PreparedSpent == null) PreparedSpent = new Dictionary<string, int>();
            PreparedSpent[sphereId] = GetSpent(sphereId) + amount;
        }

        public void ResetOnRest(int maxPool)
        {
            if (PreparedSpent == null) PreparedSpent = new Dictionary<string, int>();
            PreparedSpent.Clear();
            if (PreparedAllocations == null) PreparedAllocations = new Dictionary<string, int>();
            if (PendingPreparedAllocations != null)
            {
                PreparedAllocations.Clear();
                foreach (var kv in PendingPreparedAllocations)
                    PreparedAllocations[kv.Key] = Math.Max(0, kv.Value);
            }
            int total = GetTotalAllocated();
            if (total > maxPool)
            {
                int excess = total - maxPool;
                foreach (var key in PreparedAllocations.Keys.ToArray())
                {
                    if (excess <= 0) break;
                    int cur = PreparedAllocations[key];
                    int take = Math.Min(cur, excess);
                    PreparedAllocations[key] = cur - take;
                    excess -= take;
                }
            }
            else if (total == 0 && maxPool > 0 && Owner != null && SpheresCore.HasDestructionSphere(Owner))
            {
                PreparedAllocations[SphereIds.Destruction] = maxPool;
            }
            PendingPreparedAllocations = new Dictionary<string, int>(PreparedAllocations);
        }
    }

    [AllowedOn(typeof(BlueprintAbility), false)]
    [TypeId("b7a1c0014d9a4c1b8e21a00100000002")]
    public sealed class SphereAbilityComponent : BlueprintComponent
    {
        public string SphereId = SphereIds.Destruction;
        public bool IsDestructiveBlast = false;
        public bool IsCustomRegisteredSlot = false;
        public string SlotShapeId = "Ray";
        public int SlotIndex = -1;
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a1c0014d9a4c1b8e21a00100000003")]
    public sealed class SphereFirstLevelGrantComponent : UnitFactComponentDelegate, IOwnerGainLevelHandler
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();
        public void HandleUnitGainLevel() => Sync();

        private void Sync()
        {
            if (Owner == null) return;
            var part = Owner.Ensure<UnitPartSpheres>();
            part.EnsurePresets();

            SpheresRules.EnsureSpheresSpellbook(Owner.Descriptor);

            // Re-sync learned talents from UnitPartSpheres
            if (part.LearnedTalents != null)
            {
                foreach (var token in part.LearnedTalents)
                {
                    var feat = SphereTalentRegistry.FindByToken(token) ?? SphereDestruction.FindTalentByToken(token);
                    if (feat != null && !Owner.HasFact(feat))
                        Owner.AddFact(feat);
                }
            }

            int maxPool = SpheresRules.GetSpellPoolMax(Owner.Descriptor);
            if (part.TraditionLocked && part.GetTotalAllocated() == 0 && maxPool > 0)
            {
                part.SetAllocation(SphereIds.Destruction, maxPool, maxPool);
                part.EnsurePendingAllocations();
                if (part.GetTotalPendingAllocated() == 0)
                    part.SetPendingAllocation(SphereIds.Destruction, maxPool, maxPool);
            }
        }
    }
}
