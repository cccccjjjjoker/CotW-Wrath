// Spheres of Might (武域体系) core rules: progression tables, PM/DC calculations, Martial Focus, Stances, and Battered helpers.
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.Utility;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class MightRules
    {
        private static readonly Dictionary<BlueprintGuid, MightTier> ClassTiers = new Dictionary<BlueprintGuid, MightTier>();
        private static readonly Dictionary<BlueprintGuid, StatType> ClassPmStats = new Dictionary<BlueprintGuid, StatType>();

        // Exact Spheres of Might talent progression tables (index 0 = level 0, 1..20 = class level 1..20)
        private static readonly int[] HighProgression =
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20
        };

        private static readonly int[] MidProgression =
        {
            0, 0, 1, 2, 3, 3, 4, 5, 6, 6, 7, 8, 9, 9, 10, 11, 12, 12, 13, 14, 15
        };

        private static readonly int[] LowProgression =
        {
            0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10
        };

        internal static void RegisterClass(BlueprintCharacterClass cls, MightTier tier, StatType? pmStat = null)
        {
            if (cls == null) return;
            ClassTiers[cls.AssetGuid] = tier;
            if (pmStat.HasValue)
                ClassPmStats[cls.AssetGuid] = pmStat.Value;
        }

        internal static int GetTalentCountForTier(MightTier tier, int level)
        {
            if (level <= 0) return 0;
            if (level > 20) return GetTalentCountForTier(tier, 20) + (level - 20) * (tier == MightTier.High ? 1 : 0);
            switch (tier)
            {
                case MightTier.High: return HighProgression[level];
                case MightTier.Mid: return MidProgression[level];
                case MightTier.Low: return LowProgression[level];
                default: return 0;
            }
        }

        internal static int GetPractitionerLevel(UnitDescriptor unit)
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

        internal static bool IsPractitioner(UnitDescriptor unit)
        {
            if (unit == null) return false;
            if (GetPractitionerLevel(unit) > 0) return true;
            if (MightCore.MartialFocusFeature != null && unit.HasFact(MightCore.MartialFocusFeature)) return true;
            if (MightCore.ExtraCombatTalentSelection != null && unit.Progression?.Features?.Enumerable?.Any(
                    f => f?.Blueprint?.GetComponent<MightTalentComponent>() != null) == true)
                return true;
            return false;
        }

        /// <summary>
        /// Practitioner Modifier (PM) stat:
        /// Uses the highest attribute bonus among all registered practitioner classes (and UnitPartMight override).
        /// Defaults to Wisdom if the unit has no class granting a specific PM.
        /// </summary>
        internal static StatType GetPractitionerAbility(UnitDescriptor unit)
        {
            if (unit?.Stats == null) return StatType.Wisdom;

            StatType bestStat = StatType.Wisdom;
            int bestBonus = int.MinValue;
            bool foundAny = false;

            var part = unit.Unit?.Get<UnitPartMight>();
            if (part?.PractitionerAbility != null)
            {
                var s = part.PractitionerAbility.Value;
                int b = (unit.Stats.GetStat(s) as ModifiableValueAttributeStat)?.Bonus ?? 0;
                bestStat = s;
                bestBonus = b;
                foundAny = true;
            }

            if (unit.Progression?.Classes != null)
            {
                foreach (var cd in unit.Progression.Classes)
                {
                    if (cd?.CharacterClass == null || cd.Level <= 0) continue;
                    if (ClassPmStats.TryGetValue(cd.CharacterClass.AssetGuid, out var clsStat))
                    {
                        int b = (unit.Stats.GetStat(clsStat) as ModifiableValueAttributeStat)?.Bonus ?? 0;
                        if (!foundAny || b > bestBonus)
                        {
                            bestStat = clsStat;
                            bestBonus = b;
                            foundAny = true;
                        }
                    }
                }
            }

            return foundAny ? bestStat : StatType.Wisdom;
        }

        internal static int GetPractitionerModifier(UnitDescriptor unit)
        {
            if (unit?.Stats == null) return 0;
            var stat = GetPractitionerAbility(unit);
            return (unit.Stats.GetStat(stat) as ModifiableValueAttributeStat)?.Bonus ?? 0;
        }

        /// <summary>
        /// Default Spheres of Might DC formula: 10 + 1/2 BAB + PM.
        /// </summary>
        internal static int GetSphereDC(UnitDescriptor unit, string sphereId = null)
        {
            if (unit?.Stats == null) return 10;
            int bab = unit.Stats.BaseAttackBonus?.ModifiedValue ?? 0;
            return 10 + bab / 2 + GetPractitionerModifier(unit);
        }

        internal static bool HasSphere(UnitDescriptor unit, string sphereId)
        {
            if (unit?.Progression?.Features?.Enumerable == null || string.IsNullOrEmpty(sphereId)) return false;
            return unit.Progression.Features.Enumerable.Any(f =>
            {
                var comp = f?.Blueprint?.GetComponent<MightTalentComponent>();
                return comp != null && string.Equals(comp.SphereId, sphereId, StringComparison.OrdinalIgnoreCase);
            });
        }

        internal static int GetTalentCountInSphere(UnitDescriptor unit, string sphereId)
        {
            if (unit?.Progression?.Features?.Enumerable == null || string.IsNullOrEmpty(sphereId)) return 0;
            int count = 0;
            foreach (var f in unit.Progression.Features.Enumerable)
            {
                var comp = f?.Blueprint?.GetComponent<MightTalentComponent>();
                if (comp != null && string.Equals(comp.SphereId, sphereId, StringComparison.OrdinalIgnoreCase))
                    count += Math.Max(1, f.GetRank());
            }
            return count;
        }

        // ---------- Martial Focus ----------

        internal static int GetCombatRound()
            => Game.Instance?.TurnBasedCombatController?.RoundNumber ?? -1;

        internal static double GetGameSeconds()
            => Game.Instance?.TimeController?.GameTime.TotalSeconds ?? 0.0;

        internal static bool HasMartialFocus(UnitEntityData unit)
        {
            if (unit == null) return false;
            if (MightCore.MartialFocusBuff != null && unit.HasFact(MightCore.MartialFocusBuff))
                return true;
            return unit.Get<UnitPartMight>()?.HasMartialFocus ?? false;
        }

        internal static bool CanRegainFocusThisRound(UnitEntityData unit)
        {
            if (unit == null) return false;
            if (HasMartialFocus(unit)) return false;
            if (unit.Descriptor.State.IsDead ||
                unit.State.HasCondition(UnitCondition.Unconscious) ||
                unit.State.HasCondition(UnitCondition.Sleeping))
                return false;

            var part = unit.Get<UnitPartMight>();
            if (part == null) return true;

            int round = GetCombatRound();
            if (round >= 0)
                return part.LastFocusRegainRound != round;

            // Real-time fallback: 6 seconds = 1 round
            double now = GetGameSeconds();
            return (now - part.LastFocusRegainTime) >= 5.5;
        }

        internal static bool GrantMartialFocus(UnitEntityData unit, bool checkRoundLimit = true)
        {
            if (unit == null) return false;
            if (unit.Descriptor.State.IsDead ||
                unit.State.HasCondition(UnitCondition.Unconscious) ||
                unit.State.HasCondition(UnitCondition.Sleeping))
                return false;

            if (HasMartialFocus(unit)) return false;
            if (checkRoundLimit && !CanRegainFocusThisRound(unit)) return false;

            var part = unit.Ensure<UnitPartMight>();
            part.HasMartialFocus = true;
            part.LastFocusRegainRound = GetCombatRound();
            part.LastFocusRegainTime = GetGameSeconds();

            if (MightCore.MartialFocusBuff != null && !unit.HasFact(MightCore.MartialFocusBuff))
            {
                unit.AddBuff(MightCore.MartialFocusBuff, unit);
            }
            return true;
        }

        internal static bool ExpendMartialFocus(UnitEntityData unit)
        {
            if (unit == null || !HasMartialFocus(unit)) return false;
            ClearMartialFocus(unit);
            return true;
        }

        internal static void ClearMartialFocus(UnitEntityData unit)
        {
            if (unit == null) return;
            var part = unit.Get<UnitPartMight>();
            if (part != null)
                part.HasMartialFocus = false;

            if (MightCore.MartialFocusBuff != null)
            {
                var buff = unit.Buffs.GetBuff(MightCore.MartialFocusBuff);
                buff?.Remove();
            }
        }

        // ---------- Battered (动摇) ----------

        internal static bool IsBattered(UnitEntityData unit)
            => unit != null && MightCore.BatteredBuff != null && unit.HasFact(MightCore.BatteredBuff);

        internal static void ApplyBattered(UnitEntityData target, UnitEntityData caster, int rounds)
        {
            if (target == null || MightCore.BatteredBuff == null || rounds <= 0) return;
            var duration = TimeSpan.FromSeconds(rounds * 6.0);
            target.AddBuff(MightCore.BatteredBuff, caster ?? target, duration);
        }

        // ---------- Stance ----------

        internal static bool HasActiveStance(UnitEntityData unit)
        {
            if (unit == null) return false;
            return unit.Buffs.Enumerable.Any(b => b?.Blueprint?.GetComponent<MightStanceBuffComponent>() != null);
        }

        internal static void ClearActiveStance(UnitEntityData unit)
        {
            if (unit == null) return;
            var stances = unit.Buffs.Enumerable
                .Where(b => b?.Blueprint?.GetComponent<MightStanceBuffComponent>() != null)
                .ToList();
            foreach (var b in stances)
                b.Remove();
        }

        // ---------- Attack Action Helper ----------

        /// <summary>
        /// Determines whether a weapon attack represents a standard Attack Action (攻击动作)
        /// rather than a full attack, AoO, charge, or extra attack.
        /// </summary>
        internal static bool IsAttackAction(RuleAttackWithWeapon attack)
        {
            if (attack == null) return false;
            return !attack.IsFullAttack &&
                   !attack.IsAttackOfOpportunity &&
                   !attack.IsCharge &&
                   !attack.ExtraAttack &&
                   attack.AttackNumber == 0 &&
                   attack.AttackBonusPenalty == 0;
        }
    }
}
