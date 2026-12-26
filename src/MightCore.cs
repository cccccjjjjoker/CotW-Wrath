// Spheres of Might (武域体系) core data structures, talent registry, stance/battered components, and UnitPart.
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;

namespace CallOfTheWild.Wrath.Prototype
{
    public enum MightTier
    {
        Low = 1,
        Mid = 2,
        High = 3
    }

    public enum MightTalentCategory
    {
        Base = 0,
        Discipline = 1,
        Legendary = 2,
        Stance = 3
    }

    internal static class MightSphereIds
    {
        internal const string Alchemy = "Alchemy";
        internal const string Athletics = "Athletics";
        internal const string Barrage = "Barrage";
        internal const string Barroom = "Barroom";
        internal const string Beastmastery = "Beastmastery";
        internal const string Berserker = "Berserker";
        internal const string Boxing = "Boxing";
        internal const string Brute = "Brute";
        internal const string DualWielding = "DualWielding";
        internal const string Duelist = "Duelist";
        internal const string Equipment = "Equipment";
        internal const string Fencing = "Fencing";
        internal const string Gladiator = "Gladiator";
        internal const string Guardian = "Guardian";
        internal const string Lancer = "Lancer";
        internal const string Leadership = "Leadership";
        internal const string OpenHand = "OpenHand";
        internal const string Scout = "Scout";
        internal const string Scoundrel = "Scoundrel";
        internal const string Shield = "Shield";
        internal const string Sniper = "Sniper";
        internal const string Tinker = "Tinker";
        internal const string Trap = "Trap";
        internal const string Warleader = "Warleader";
        internal const string Wrestling = "Wrestling";

        internal static readonly string[] AllSpheres =
        {
            Alchemy, Athletics, Barrage, Barroom, Beastmastery,
            Berserker, Boxing, Brute, DualWielding, Duelist,
            Equipment, Fencing, Gladiator, Guardian, Lancer,
            Leadership, OpenHand, Scout, Scoundrel, Shield,
            Sniper, Tinker, Trap, Warleader, Wrestling
        };

        internal static string DisplayName(string sphereId)
        {
            switch (sphereId)
            {
                case Alchemy: return "炼金武域";
                case Athletics: return "运动武域";
                case Barrage: return "弹幕武域";
                case Barroom: return "酒客武域";
                case Beastmastery: return "驯兽武域";
                case Berserker: return "狂战武域";
                case Boxing: return "拳击武域";
                case Brute: return "蛮横武域";
                case DualWielding: return "双持武域";
                case Duelist: return "决斗武域";
                case Equipment: return "装备武域";
                case Fencing: return "剑客武域";
                case Gladiator: return "斗士武域";
                case Guardian: return "卫士武域";
                case Lancer: return "长枪武域";
                case Leadership: return "领袖武域";
                case OpenHand: return "徒手武域";
                case Scout: return "斥候武域";
                case Scoundrel: return "恶棍武域";
                case Shield: return "盾牌武域";
                case Sniper: return "狙击武域";
                case Tinker: return "机巧武域";
                case Trap: return "陷阱武域";
                case Warleader: return "领战武域";
                case Wrestling: return "摔跤武域";
                default: return sphereId ?? "未知武域";
            }
        }
    }

    internal sealed class MightTalentEntry
    {
        internal readonly string Token;
        internal readonly string SphereId;
        internal readonly string Name;
        internal readonly string Description;
        internal readonly MightTalentCategory Category;
        internal readonly bool IsBaseSphere;
        internal readonly Func<BlueprintFeature> GetFeature;
        internal readonly Func<UnitDescriptor, bool> MeetsPrereq;
        internal readonly BlueprintGuid[] AssociatedFeatGuids;

        internal MightTalentEntry(
            string token,
            string sphereId,
            string name,
            string description,
            MightTalentCategory category,
            bool isBaseSphere,
            Func<BlueprintFeature> getFeature,
            Func<UnitDescriptor, bool> meetsPrereq = null,
            BlueprintGuid[] associatedFeatGuids = null)
        {
            Token = token;
            SphereId = sphereId;
            Name = name;
            Description = description;
            Category = category;
            IsBaseSphere = isBaseSphere;
            GetFeature = getFeature;
            MeetsPrereq = meetsPrereq;
            AssociatedFeatGuids = associatedFeatGuids ?? Array.Empty<BlueprintGuid>();
        }
    }

    internal static class MightTalentRegistry
    {
        private static readonly List<MightTalentEntry> Entries = new List<MightTalentEntry>();

        internal static void Register(MightTalentEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Token)) return;
            int idx = Entries.FindIndex(e => e.Token == entry.Token);
            if (idx >= 0) Entries[idx] = entry;
            else Entries.Add(entry);
        }

        internal static IReadOnlyList<MightTalentEntry> AllTalents() => Entries;

        internal static IReadOnlyList<MightTalentEntry> GetBySphere(string sphereId)
            => Entries.Where(e => string.Equals(e.SphereId, sphereId, StringComparison.OrdinalIgnoreCase)).ToList();

        internal static BlueprintFeature FindByToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            return Entries.FirstOrDefault(e => e.Token == token)?.GetFeature?.Invoke();
        }
    }

    [TypeId("b7a2c0014d9a4c1b8e21a00100000001")]
    public sealed class UnitPartMight : UnitPart, IUnitPartSurviveRespec
    {
        [JsonProperty] public bool HasMartialFocus = false;
        [JsonProperty] public int LastFocusRegainRound = -1;
        [JsonProperty] public double LastFocusRegainTime = -1000.0;

        // Martial Tradition & Practitioner Modifier (PM)
        [JsonProperty] public bool TraditionLocked = false;
        [JsonProperty] public string TraditionId = "";
        [JsonProperty] public StatType? PractitionerAbility = null;

        // Active Stance tracking (at most one active stance at a time)
        [JsonProperty] public string ActiveStanceGuid = "";
        [JsonProperty] public int ActiveStanceRemainingRounds = 0;
        [JsonProperty] public bool ActiveStanceUsesFocusDuration = false;

        // Talents learned via programmatic / future UI grants
        [JsonProperty] public List<string> LearnedTalents = new List<string>();

        public bool ShouldSurviveRespec => true;

        public void CopyAfterRespec(UnitEntityData toUnit)
        {
            if (toUnit == null) return;
            var restored = toUnit.Ensure<UnitPartMight>();
            restored.HasMartialFocus = false;
            restored.LastFocusRegainRound = -1;
            restored.LastFocusRegainTime = -1000.0;
            restored.TraditionLocked = false;
            restored.TraditionId = "";
            restored.PractitionerAbility = null;
            restored.ActiveStanceGuid = "";
            restored.ActiveStanceRemainingRounds = 0;
            restored.ActiveStanceUsesFocusDuration = false;
            restored.LearnedTalents = new List<string>();
        }
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000002")]
    public sealed class MightTalentComponent : BlueprintComponent
    {
        public string SphereId = MightSphereIds.Equipment;
        public MightTalentCategory Category = MightTalentCategory.Base;
        public bool IsBaseSphere = false;
        public string[] AssociatedFeatGuids = Array.Empty<string>();
    }

    /// <summary>
    /// Enforces the Spheres of Might single-stance rule:
    /// activating a new stance buff automatically ends any previous active stance.
    /// </summary>
    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000003")]
    public sealed class MightStanceBuffComponent : UnitBuffComponentDelegate
    {
        public string StanceId = "";

        protected override void OnActivate()
        {
            if (Owner == null || Buff?.Blueprint == null) return;
            var part = Owner.Ensure<UnitPartMight>();

            // Remove any other active stance buffs so only one stance is active at a time
            var toRemove = Owner.Buffs.Enumerable
                .Where(b => b != null && b != Buff && b.Blueprint?.GetComponent<MightStanceBuffComponent>() != null)
                .ToList();
            foreach (var old in toRemove)
                old.Remove();

            part.ActiveStanceGuid = Buff.Blueprint.AssetGuid.ToString();
        }

        protected override void OnDeactivate()
        {
            if (Owner == null || Buff?.Blueprint == null || Buff.IsReapplying) return;
            var part = Owner.Get<UnitPartMight>();
            if (part != null && string.Equals(part.ActiveStanceGuid, Buff.Blueprint.AssetGuid.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                part.ActiveStanceGuid = "";
                part.ActiveStanceRemainingRounds = 0;
                part.ActiveStanceUsesFocusDuration = false;
            }
        }
    }

    /// <summary>
    /// Spheres of Might Battered (动摇) condition:
    /// -2 penalty to CMD and cannot make attacks of opportunity.
    /// </summary>
    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000004")]
    public sealed class MightBatteredComponent : UnitBuffComponentDelegate,
        ITargetRulebookHandler<RuleCalculateCMD>, ITargetRulebookSubscriber
    {
        protected override void OnActivate()
        {
            Owner?.State?.AddCondition(UnitCondition.DisableAttacksOfOpportunity);
        }

        protected override void OnDeactivate()
        {
            if (Buff != null && Buff.IsReapplying) return;
            Owner?.State?.RemoveCondition(UnitCondition.DisableAttacksOfOpportunity);
        }

        public void OnEventAboutToTrigger(RuleCalculateCMD evt)
        {
            if (evt == null || evt.Target != Owner) return;
            evt.AddModifier(-2, Fact, ModifierDescriptor.Penalty);
        }

        public void OnEventDidTrigger(RuleCalculateCMD evt) { }
    }

    /// <summary>
    /// Marker component for the active Martial Focus indicator buff.
    /// Drops Martial Focus if the unit becomes unconscious, asleep, or dead.
    /// </summary>
    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000005")]
    public sealed class MightMartialFocusBuffComponent : UnitBuffComponentDelegate, ITickEachRound
    {
        protected override void OnActivate()
        {
            if (Owner == null) return;
            Owner.Ensure<UnitPartMight>().HasMartialFocus = true;
        }

        protected override void OnDeactivate()
        {
            if (Owner == null || (Buff != null && Buff.IsReapplying)) return;
            var part = Owner.Get<UnitPartMight>();
            if (part != null)
                part.HasMartialFocus = false;
        }

        public void OnNewRound()
        {
            if (Owner == null) return;
            if (Owner.Descriptor.State.IsDead ||
                Owner.State.HasCondition(UnitCondition.Unconscious) ||
                Owner.State.HasCondition(UnitCondition.Sleeping))
            {
                MightRules.ClearMartialFocus(Owner);
            }
        }
    }

    /// <summary>
    /// Marker component for the Fortitude/Reflex "Take 13" Martial Focus toggle buff.
    /// </summary>
    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000006")]
    public sealed class MightTake13SaveBuffComponent : BlueprintComponent { }

    /// <summary>
    /// Tabletop Total Defense (全防御) state component:
    /// disables attacks of opportunity and suppresses Fighting Defensively & Combat Expertise
    /// while active. The +4 dodge AC bonus is applied via AddStatBonus on the buff blueprint.
    /// </summary>
    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000009")]
    public sealed class MightTotalDefenseBuffComponent : UnitBuffComponentDelegate
    {
        protected override void OnActivate()
        {
            if (Owner == null) return;
            Owner.State?.AddCondition(UnitCondition.DisableAttacksOfOpportunity);
            SuppressConflictingModes(Owner);
        }

        protected override void OnDeactivate()
        {
            if (Buff != null && Buff.IsReapplying) return;
            Owner?.State?.RemoveCondition(UnitCondition.DisableAttacksOfOpportunity);
        }

        internal static void SuppressConflictingModes(UnitEntityData unit)
        {
            if (unit == null) return;
            if (unit.ActivatableAbilities != null)
            {
                foreach (var aa in unit.ActivatableAbilities.Enumerable.ToList())
                {
                    if (aa?.Blueprint == null || !aa.IsOn) continue;
                    var guid = aa.Blueprint.AssetGuid;
                    if (guid == MightCore.FightDefensivelyToggleGuid || guid == MightCore.CombatExpertiseToggleGuid)
                    {
                        aa.IsOn = false;
                        aa.Stop();
                    }
                }
            }
            if (unit.Buffs != null)
            {
                foreach (var b in unit.Buffs.Enumerable.ToList())
                {
                    if (b?.Blueprint == null) continue;
                    var guid = b.Blueprint.AssetGuid;
                    if (guid == MightCore.FightDefensivelyBuffGuid || guid == MightCore.CombatExpertiseBuffGuid)
                    {
                        b.Remove();
                    }
                }
            }
        }
    }

    /// <summary>
    /// Passive foundation component granted to every Spheres of Might practitioner.
    /// Ensures UnitPartMight and initial Martial Focus are synchronized.
    /// </summary>
    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000007")]
    public sealed class MightFocusFoundationComponent : UnitFactComponentDelegate, IOwnerGainLevelHandler
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();
        public void HandleUnitGainLevel() => Sync();

        private void Sync()
        {
            if (Owner == null) return;
            var part = Owner.Ensure<UnitPartMight>();
            if (!Owner.IsInCombat && !part.HasMartialFocus && !Owner.Descriptor.State.IsDead)
            {
                MightRules.GrantMartialFocus(Owner, checkRoundLimit: false);
            }
            else if (part.HasMartialFocus && MightCore.MartialFocusBuff != null && !Owner.HasFact(MightCore.MartialFocusBuff))
            {
                Owner.AddBuff(MightCore.MartialFocusBuff, Owner);
            }
        }
    }
}
