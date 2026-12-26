// Destruction Sphere (破坏魔域) talents batch 2:
// - Epicenter (台风眼): Immune to all damage and effects from own destructive blasts (including non-instantaneous shapes).
// - Blinding Blast (炫目轰击): +1 SP, untyped (d8 vs undead/sunlight-vulnerable), Fort save or Blinded 1 round.
// - Corrosive Blast (腐蚀轰击): +1 SP, acid, hit/failed Reflex -> B/P/S weakness (1/2 dice, min 1) for 1d4 rounds (once per attack).
// - Drenching Blast (浸寒轰击): bludgeoning, Cold/Electricity weakness (1/2 dice) for 1d4 rounds.
// - Freezing Blast (冻脆轰击): cold, Bludgeoning/Cold weakness (1/2 dice) for 1d4 rounds.
// - Blistering Blast (暴晒轰击): fire, -2 Fortitude saves for 1d4 rounds.
// - Incandescent Blast (炽日轰击): untyped d4 (d8 vs undead/sunlight-vulnerable), -2 Perception & Will saves for 1d4 rounds.
// - Invigorating Blast (生机轰击): +1 SP, positive energy d4 vs non-living; living gain temp HP (cap max HP, 1 hour) + Fort or Dazed 1 round.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Newtonsoft.Json;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    [Flags]
    public enum SphereWeaknessFlags
    {
        None = 0,
        Bludgeoning = 1 << 0,
        Piercing = 1 << 1,
        Slashing = 1 << 2,
        Cold = 1 << 3,
        Electricity = 1 << 4,
        Fire = 1 << 5
    }

    [Serializable]
    public sealed class SphereWeaknessBuffData
    {
        [JsonProperty] public int WeaknessValue = 1;
        [JsonProperty] public SphereWeaknessFlags Flags = SphereWeaknessFlags.None;
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000040")]
    public sealed class SphereWeaknessBuffComponent : UnitBuffComponentDelegate<SphereWeaknessBuffData>
    {
        public SphereWeaknessFlags DefaultFlags = SphereWeaknessFlags.None;

        protected override void OnTurnOn()
        {
            base.OnTurnOn();
            if (Data.Flags == SphereWeaknessFlags.None)
                Data.Flags = DefaultFlags;
        }
    }

    [Serializable]
    public sealed class SphereTempHpBuffData
    {
        [JsonProperty] public int Amount;
        [JsonIgnore] internal ModifiableValue.Modifier AppliedMod;
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000041")]
    public sealed class SphereTempHpBuffComponent : UnitBuffComponentDelegate<SphereTempHpBuffData>
    {
        protected override void OnTurnOn()
        {
            base.OnTurnOn();
            ApplyModifier();
        }

        protected override void OnPostLoad()
        {
            base.OnPostLoad();
            ApplyModifier();
        }

        protected override void OnTurnOff()
        {
            if (Data.AppliedMod != null)
            {
                try { Data.AppliedMod.Remove(); } catch { }
                Data.AppliedMod = null;
            }
            Owner?.Stats?.TemporaryHitPoints?.RemoveModifiersFrom(Runtime);
            base.OnTurnOff();
        }

        internal void SetAmount(int amount)
        {
            Data.Amount = Math.Max(0, amount);
            if (Data.AppliedMod != null)
            {
                try { Data.AppliedMod.Remove(); } catch { }
                Data.AppliedMod = null;
            }
            ApplyModifier();
        }

        private void ApplyModifier()
        {
            if (Owner?.Stats?.TemporaryHitPoints == null || Data.Amount <= 0) return;
            Owner.Stats.TemporaryHitPoints.RemoveModifiersFrom(Runtime);
            Data.AppliedMod = Owner.Stats.TemporaryHitPoints.AddModifier(Data.Amount, Runtime, ModifierDescriptor.UntypedStackable);
        }
    }

    internal static partial class SphereDestruction
    {
        private const string UndeadTypeGuid = "734a29b693e9ec346ba2951b27987e33";

        // Features
        internal static BlueprintFeature EpicenterTalent { get; private set; }
        internal static BlueprintFeature BlindingBlastTalent { get; private set; }
        internal static BlueprintFeature CorrosiveBlastTalent { get; private set; }
        internal static BlueprintFeature DrenchingBlastTalent { get; private set; }
        internal static BlueprintFeature FreezingBlastTalent { get; private set; }
        internal static BlueprintFeature BlisteringBlastTalent { get; private set; }
        internal static BlueprintFeature IncandescentBlastTalent { get; private set; }
        internal static BlueprintFeature InvigoratingBlastTalent { get; private set; }

        // Status Buffs
        internal static BlueprintBuff BlindingBlindBuff { get; private set; }
        internal static BlueprintBuff CorrosiveWeaknessBuff { get; private set; }
        internal static BlueprintBuff DrenchingWeaknessBuff { get; private set; }
        internal static BlueprintBuff FreezingWeaknessBuff { get; private set; }
        internal static BlueprintBuff BlisteringFortDebuff { get; private set; }
        internal static BlueprintBuff IncandescentDebuff { get; private set; }
        internal static BlueprintBuff InvigoratingTempHpBuff { get; private set; }
        internal static BlueprintBuff InvigoratingDazedBuff { get; private set; }

        internal static int GetBlastTypeExtraSpCost(string typeId)
        {
            switch (typeId)
            {
                case "Force":
                case "Blinding":
                case "Corrosive":
                case "Invigorating":
                case "Shock":
                    return 1;
                default:
                    return 0;
            }
        }

        internal static bool IsImmuneToOwnBlast(UnitEntityData caster, UnitEntityData target)
        {
            if (caster == null || target == null || caster != target) return false;
            return EpicenterTalent != null && caster.Descriptor?.HasFact(EpicenterTalent) == true;
        }

        internal static bool IsUndeadOrSunlightVulnerable(UnitEntityData target)
        {
            if (target?.Descriptor == null) return false;
            if (target.Descriptor.IsUndead) return true;
            var undeadBp = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(BlueprintGuid.Parse(UndeadTypeGuid));
            if (undeadBp != null && target.Descriptor.HasFact(undeadBp)) return true;

            string bpName = target.Blueprint?.name ?? "";
            string raceName = target.Descriptor.Progression?.Race?.name ?? "";
            if (ContainsSunlightVulnerableKeyword(bpName) || ContainsSunlightVulnerableKeyword(raceName))
                return true;

            foreach (var f in target.Descriptor.Progression?.Features?.Enumerable ?? Enumerable.Empty<Feature>())
            {
                string fn = f?.Blueprint?.name ?? "";
                if (fn.IndexOf("LightSensitivity", StringComparison.OrdinalIgnoreCase) >= 0
                    || fn.IndexOf("LightBlindness", StringComparison.OrdinalIgnoreCase) >= 0
                    || fn.IndexOf("Sunlight", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static bool ContainsSunlightVulnerableKeyword(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Vampire", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Wraith", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Spectre", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Wight", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Bodak", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Drow", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool IsNonLivingTarget(UnitEntityData target)
        {
            if (target?.Descriptor == null) return false;
            if (target.Descriptor.IsUndead) return true;
            var undeadBp = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(BlueprintGuid.Parse(UndeadTypeGuid));
            if (undeadBp != null && target.Descriptor.HasFact(undeadBp)) return true;
            var constructBp = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(BlueprintGuid.Parse(ConstructTypeGuid));
            if (constructBp != null && target.Descriptor.HasFact(constructBp)) return true;
            return false;
        }

        internal static int Roll1d4DurationSeconds(int extendMult)
        {
            int rounds = RulebookEvent.Dice.D(new DiceFormula(1, DiceType.D4));
            if (rounds < 1) rounds = 1;
            return rounds * 6 * Math.Max(1, extendMult);
        }

        internal static void ApplyWeaknessBuff(UnitEntityData target, BlueprintBuff buffBp, MechanicsContext context, int weaknessValue, int durationSeconds, SphereWeaknessFlags flags)
        {
            if (target?.Descriptor == null || buffBp == null || weaknessValue <= 0) return;
            var buff = target.Descriptor.AddBuff(buffBp, context, TimeSpan.FromSeconds(Math.Max(6, durationSeconds)));
            if (buff == null) return;
            var runtime = buff.Components.FirstOrDefault(c => c.SourceBlueprintComponent is SphereWeaknessBuffComponent);
            var data = runtime?.GetData<SphereWeaknessBuffData>();
            if (data != null)
            {
                if (weaknessValue > data.WeaknessValue)
                    data.WeaknessValue = weaknessValue;
                data.Flags |= flags;
            }
        }

        internal static void ApplyInvigoratingToLiving(
            MechanicsContext context,
            UnitEntityData caster,
            UnitEntityData target,
            int diceCount,
            int perDieBonus,
            int dc,
            bool isEmpower,
            bool isMaximize,
            int extendMult)
        {
            if (target?.Descriptor == null || target.Descriptor.State.IsDead) return;

            int rolled = 0;
            for (int i = 0; i < diceCount; i++)
                rolled += isMaximize ? 4 : RulebookEvent.Dice.D(new DiceFormula(1, DiceType.D4));
            float total = rolled + perDieBonus * diceCount;
            if (isEmpower) total *= 1.5f;
            int amount = Math.Max(0, (int)total);

            if (amount > 0 && InvigoratingTempHpBuff != null)
            {
                int maxHp = Math.Max(1, target.Descriptor.Stats.HitPoints.ModifiedValue);
                int currentTemp = target.Descriptor.Stats.TemporaryHitPoints?.ModifiedValue ?? 0;
                int allowed = Math.Max(0, maxHp - currentTemp);
                int granted = Math.Min(amount, allowed);
                if (granted > 0)
                {
                    var buff = target.Descriptor.AddBuff(InvigoratingTempHpBuff, context, TimeSpan.FromHours(Math.Max(1, extendMult)));
                    var runtime = buff?.Components.FirstOrDefault(c => c.SourceBlueprintComponent is SphereTempHpBuffComponent);
                    var data = runtime?.GetData<SphereTempHpBuffData>();
                    if (data != null)
                    {
                        int newAmount = Math.Max(data.Amount, granted);
                        data.Amount = newAmount;
                        target.Descriptor.Stats.TemporaryHitPoints?.RemoveModifiersFrom(runtime);
                        data.AppliedMod = target.Descriptor.Stats.TemporaryHitPoints?.AddModifier(newAmount, runtime, ModifierDescriptor.UntypedStackable);
                    }
                }
            }

            if (InvigoratingDazedBuff != null)
            {
                var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc));
                if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                    save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc) { PersistentSpell = true });
                if (!save.Success)
                    target.Descriptor.AddBuff(InvigoratingDazedBuff, context, TimeSpan.FromSeconds(6 * Math.Max(1, extendMult)));
            }
        }

        internal static void LoadBatch2TalentsCached(BlueprintsCache cache)
        {
            EpicenterTalent = cache.Load(Id("DestructionTalentEpicenter")) as BlueprintFeature;
            BlindingBlastTalent = cache.Load(Id("DestructionTalentBlinding")) as BlueprintFeature;
            CorrosiveBlastTalent = cache.Load(Id("DestructionTalentCorrosive")) as BlueprintFeature;
            DrenchingBlastTalent = cache.Load(Id("DestructionTalentDrenching")) as BlueprintFeature;
            FreezingBlastTalent = cache.Load(Id("DestructionTalentFreezing")) as BlueprintFeature;
            BlisteringBlastTalent = cache.Load(Id("DestructionTalentBlistering")) as BlueprintFeature;
            IncandescentBlastTalent = cache.Load(Id("DestructionTalentIncandescent")) as BlueprintFeature;
            InvigoratingBlastTalent = cache.Load(Id("DestructionTalentInvigorating")) as BlueprintFeature;

            BlindingBlindBuff = cache.Load(Id("DestructionBlindingBlindBuff")) as BlueprintBuff;
            CorrosiveWeaknessBuff = cache.Load(Id("DestructionCorrosiveWeaknessBuff")) as BlueprintBuff;
            DrenchingWeaknessBuff = cache.Load(Id("DestructionDrenchingWeaknessBuff")) as BlueprintBuff;
            FreezingWeaknessBuff = cache.Load(Id("DestructionFreezingWeaknessBuff")) as BlueprintBuff;
            BlisteringFortDebuff = cache.Load(Id("DestructionBlisteringFortDebuff")) as BlueprintBuff;
            IncandescentDebuff = cache.Load(Id("DestructionIncandescentDebuff")) as BlueprintBuff;
            InvigoratingTempHpBuff = cache.Load(Id("DestructionInvigoratingTempHpBuff")) as BlueprintBuff;
            InvigoratingDazedBuff = cache.Load(Id("DestructionInvigoratingDazedBuff")) as BlueprintBuff;
        }

        internal static void RegisterBatch2TalentsBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility acidRay,
            BlueprintAbility coldRay,
            BlueprintAbility fireRay,
            BlueprintAbility fireball)
        {
            // 1. Buffs
            BlindingBlindBuff = f.Buff("DestructionBlindingBlindBuff", "炫目目盲",
                "受到炫目轰击影响而目盲 1 轮。",
                new AddCondition { name = "DestructionBlindingBlindCond", Condition = UnitCondition.Blindness });
            BlindingBlindBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(BlindingBlindBuff, "m_Icon", fireRay.Icon);

            CorrosiveWeaknessBuff = f.Buff("DestructionCorrosiveWeaknessBuff", "腐蚀弱点",
                "受到腐蚀轰击影响，获得钝击、穿刺与挥砍弱点（数值等于轰击伤害骰数的 1/2），单次攻击只生效一次，在抗力与易伤之前结算。",
                new SphereWeaknessBuffComponent { name = "DestructionCorrosiveWeakComp", DefaultFlags = SphereWeaknessFlags.Bludgeoning | SphereWeaknessFlags.Piercing | SphereWeaknessFlags.Slashing },
                new SpellDescriptorComponent { name = "DestructionCorrosiveWeakDesc", Descriptor = SpellDescriptor.Acid });
            CorrosiveWeaknessBuff.Stacking = StackingType.Replace;
            if (acidRay?.Icon != null) Set(CorrosiveWeaknessBuff, "m_Icon", acidRay.Icon);

            DrenchingWeaknessBuff = f.Buff("DestructionDrenchingWeaknessBuff", "浸寒弱点",
                "受到浸寒轰击影响，获得寒冷与电击弱点（数值等于轰击伤害骰数的 1/2），在抗力与易伤之前结算。",
                new SphereWeaknessBuffComponent { name = "DestructionDrenchingWeakComp", DefaultFlags = SphereWeaknessFlags.Cold | SphereWeaknessFlags.Electricity },
                new SpellDescriptorComponent { name = "DestructionDrenchingWeakDesc", Descriptor = SpellDescriptor.Cold });
            DrenchingWeaknessBuff.Stacking = StackingType.Replace;
            if (coldRay?.Icon != null) Set(DrenchingWeaknessBuff, "m_Icon", coldRay.Icon);

            FreezingWeaknessBuff = f.Buff("DestructionFreezingWeaknessBuff", "冻脆弱点",
                "受到冻脆轰击影响，获得钝击与寒冷弱点（数值等于轰击伤害骰数的 1/2），在抗力与易伤之前结算。",
                new SphereWeaknessBuffComponent { name = "DestructionFreezingWeakComp", DefaultFlags = SphereWeaknessFlags.Bludgeoning | SphereWeaknessFlags.Cold },
                new SpellDescriptorComponent { name = "DestructionFreezingWeakDesc", Descriptor = SpellDescriptor.Cold });
            FreezingWeaknessBuff.Stacking = StackingType.Replace;
            if (coldRay?.Icon != null) Set(FreezingWeaknessBuff, "m_Icon", coldRay.Icon);

            BlisteringFortDebuff = f.Buff("DestructionBlisteringFortDebuff", "暴晒灼伤",
                "受到暴晒轰击影响，强韧豁免承受 -2 减值。",
                new AddStatBonus { name = "DestructionBlisteringFortPen", Stat = StatType.SaveFortitude, Value = -2, Descriptor = ModifierDescriptor.UntypedStackable },
                new SpellDescriptorComponent { name = "DestructionBlisteringFortDesc", Descriptor = SpellDescriptor.Fire });
            BlisteringFortDebuff.Stacking = StackingType.Replace;
            if (fireball?.Icon != null) Set(BlisteringFortDebuff, "m_Icon", fireball.Icon);

            IncandescentDebuff = f.Buff("DestructionIncandescentDebuff", "炽日耀目",
                "受到炽日轰击影响，察觉检定与意志豁免承受 -2 减值。",
                new AddStatBonus { name = "DestructionIncandescentPercPen", Stat = StatType.SkillPerception, Value = -2, Descriptor = ModifierDescriptor.UntypedStackable },
                new AddStatBonus { name = "DestructionIncandescentWillPen", Stat = StatType.SaveWill, Value = -2, Descriptor = ModifierDescriptor.UntypedStackable });
            IncandescentDebuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(IncandescentDebuff, "m_Icon", fireRay.Icon);

            InvigoratingTempHpBuff = f.Buff("DestructionInvigoratingTempHpBuff", "生机临时生命",
                "受到生机轰击赐予的临时生命值（不得超过最大生命值），持续 1 小时。",
                new SphereTempHpBuffComponent { name = "DestructionInvigoratingTempHpComp" });
            InvigoratingTempHpBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(InvigoratingTempHpBuff, "m_Icon", fireRay.Icon);

            InvigoratingDazedBuff = f.Buff("DestructionInvigoratingDazedBuff", "生机晕眩",
                "受到生机轰击的强效能量冲击而晕眩 1 轮。",
                new AddCondition { name = "DestructionInvigoratingDazedCond", Condition = UnitCondition.Dazed });
            InvigoratingDazedBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(InvigoratingDazedBuff, "m_Icon", fireRay.Icon);

            // 2. Talent Features
            EpicenterTalent = MakeTalent(f, "DestructionTalentEpicenter", "台风眼",
                "你免疫自身破坏轰击造成的任何伤害与其他效果。这包括忽略你自己的晶体轰击制造的困难地形，以及免疫你自己的能量墙、能量云与其他任何持续时间非立即的轰击形状。",
                reqBase);

            BlindingBlastTalent = MakeTalent(f, "DestructionTalentBlinding", "炫目轰击（轰击类型，光）",
                "你可以消耗 1 点魔力点，使破坏轰击造成无类型伤害。任何被攻击命中、或若需要豁免，则未通过反射豁免的生物必须通过强韧豁免，否则目盲 1 轮。对抗不死生物以及任何对阳光脆弱的生物时，伤害骰提升为 d8。",
                reqBase);

            CorrosiveBlastTalent = MakeTalent(f, "DestructionTalentCorrosive", "腐蚀轰击（轰击类型，酸）",
                "你可以消耗 1 点魔力点，使你的破坏轰击造成强酸伤害。任何被该攻击命中、或（若需要豁免）未通过反射豁免的生物在 1d4 轮内获得钝击、穿刺与挥砍弱点，数值等于你破坏轰击伤害骰数量的 1/2（最低 1）。该弱点在单次攻击中只生效一次，并在抗力与易伤之前结算。",
                reqBase);

            DrenchingBlastTalent = MakeTalent(f, "DestructionTalentDrenching", "浸寒轰击（轰击类型，寒）",
                "你的破坏轰击造成钝击伤害。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物在 1d4 轮内获得寒冷与电击弱点，数值等于你破坏轰击伤害骰数量的 1/2。（伤害弱点在抗力与易伤之前结算，同类型仅最高者生效。）",
                reqBase);

            FreezingBlastTalent = MakeTalent(f, "DestructionTalentFreezing", "冻脆轰击（轰击类型，寒）",
                "你的破坏轰击造成寒冷伤害。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物则在 1d4 轮内获得钝击与寒冷弱点，数值等于你破坏轰击伤害骰数量的 1/2。（伤害弱点在抗力与易伤之前结算，同类型仅最高者生效。）",
                reqBase);

            BlisteringBlastTalent = MakeTalent(f, "DestructionTalentBlistering", "暴晒轰击（轰击类型，火）",
                "你的破坏轰击造成火焰伤害。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物在强韧豁免上承受 -2 减值，持续 1d4 轮。",
                reqBase);

            IncandescentBlastTalent = MakeTalent(f, "DestructionTalentIncandescent", "炽日轰击（轰击类型，光）",
                "你的破坏轰击造成无类型伤害，并使用 d4 替代 d6 作为伤害骰。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物在察觉检定与意志豁免上承受 -2 减值，持续 1d4 轮。对抗不死生物以及任何对阳光脆弱的生物时，伤害骰提升为 d8。",
                reqBase);

            InvigoratingBlastTalent = MakeTalent(f, "DestructionTalentInvigorating", "生机轰击（轰击类型，力场）",
                "你可以消耗 1 点魔力点，使破坏轰击对非活物生物造成正能量伤害，并使用 d4 替代 d6 作为伤害骰。活物生物不会受到伤害，而是获得等量的临时生命值（不得超过其最大生命值），持续 1 小时；但同时也必须通过强韧豁免，否则陷入晕眩 1 轮。",
                reqBase);
        }

        internal static void RegisterBatch2CatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentEpicenter", SphereIds.Destruction, "台风眼",
                "免疫自身破坏轰击造成的任何伤害与其他效果（含能量法球、光环等非立即形状）。",
                () => EpicenterTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentBlinding", SphereIds.Destruction, "炫目轰击（轰击类型，光）",
                "额外消耗 1 SP，造成无类型伤害（对不死/阳光脆弱为 d8），强韧豁免未通过则目盲 1 轮。",
                () => BlindingBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentCorrosive", SphereIds.Destruction, "腐蚀轰击（轰击类型，酸）",
                "额外消耗 1 SP，造成强酸伤害，命中/未通过反射豁免则 1d4 轮内获得 1/2 骰数钝击/穿刺/挥砍弱点（最低 1，单次攻击仅生效一次）。",
                () => CorrosiveBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentDrenching", SphereIds.Destruction, "浸寒轰击（轰击类型，寒）",
                "造成钝击伤害，命中/未通过反射豁免则 1d4 轮内获得 1/2 骰数寒冷/电击弱点。",
                () => DrenchingBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentFreezing", SphereIds.Destruction, "冻脆轰击（轰击类型，寒）",
                "造成寒冷伤害，命中/未通过反射豁免则 1d4 轮内获得 1/2 骰数钝击/寒冷弱点。",
                () => FreezingBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentBlistering", SphereIds.Destruction, "暴晒轰击（轰击类型，火）",
                "造成火焰伤害，命中/未通过反射豁免则强韧豁免 -2，持续 1d4 轮。",
                () => BlisteringBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentIncandescent", SphereIds.Destruction, "炽日轰击（轰击类型，光）",
                "造成无类型 d4 伤害（对不死/阳光脆弱为 d8），命中/未通过反射豁免则察觉与意志豁免 -2，持续 1d4 轮。",
                () => IncandescentBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentInvigorating", SphereIds.Destruction, "生机轰击（轰击类型，力场）",
                "额外消耗 1 SP，对非活物造成正能量 d4 伤害；活物免伤并获得等量临时生命（上限最大生命，1 小时），但须通过强韧豁免否则晕眩 1 轮。",
                () => InvigoratingBlastTalent, hasBase));
        }

        // ---------- Harmony Patch: Damage Weakness (applied before resistance/vulnerability) ----------

        [HarmonyPatch(typeof(RuleCalculateDamage), nameof(RuleCalculateDamage.OnTrigger))]
        private static class SphereDamageWeaknessPatch
        {
            private static void Prefix(RuleCalculateDamage __instance)
            {
                if (__instance?.Target?.Descriptor?.Buffs == null || __instance.DamageBundle == null) return;

                int maxBludg = 0, maxPierce = 0, maxSlash = 0, maxCold = 0, maxElec = 0, maxFire = 0;
                EntityFact srcBludg = null, srcPierce = null, srcSlash = null, srcCold = null, srcElec = null, srcFire = null;

                foreach (var buff in __instance.Target.Descriptor.Buffs.Enumerable)
                {
                    if (buff == null || !buff.IsActive || buff.IsSuppressed) continue;
                    foreach (var c in buff.Components)
                    {
                        if (c.SourceBlueprintComponent is SphereWeaknessBuffComponent comp)
                        {
                            var data = c.GetData<SphereWeaknessBuffData>();
                            if (data == null || data.WeaknessValue <= 0) continue;
                            var flags = data.Flags != SphereWeaknessFlags.None ? data.Flags : comp.DefaultFlags;
                            int v = data.WeaknessValue;

                            if ((flags & SphereWeaknessFlags.Bludgeoning) != 0 && v > maxBludg) { maxBludg = v; srcBludg = buff; }
                            if ((flags & SphereWeaknessFlags.Piercing) != 0 && v > maxPierce) { maxPierce = v; srcPierce = buff; }
                            if ((flags & SphereWeaknessFlags.Slashing) != 0 && v > maxSlash) { maxSlash = v; srcSlash = buff; }
                            if ((flags & SphereWeaknessFlags.Cold) != 0 && v > maxCold) { maxCold = v; srcCold = buff; }
                            if ((flags & SphereWeaknessFlags.Electricity) != 0 && v > maxElec) { maxElec = v; srcElec = buff; }
                            if ((flags & SphereWeaknessFlags.Fire) != 0 && v > maxFire) { maxFire = v; srcFire = buff; }
                        }
                    }
                }

                if (maxBludg == 0 && maxPierce == 0 && maxSlash == 0 && maxCold == 0 && maxElec == 0 && maxFire == 0)
                    return;

                // Physical weakness applies at most once per attack/bundle using the highest matching value
                int bestPhys = 0;
                BaseDamage bestPhysDmg = null;
                EntityFact bestPhysSrc = null;

                foreach (var dmg in __instance.DamageBundle)
                {
                    if (dmg is PhysicalDamage phys)
                    {
                        if ((phys.Form & PhysicalDamageForm.Bludgeoning) != 0 && maxBludg > bestPhys)
                        { bestPhys = maxBludg; bestPhysDmg = phys; bestPhysSrc = srcBludg; }
                        if ((phys.Form & PhysicalDamageForm.Piercing) != 0 && maxPierce > bestPhys)
                        { bestPhys = maxPierce; bestPhysDmg = phys; bestPhysSrc = srcPierce; }
                        if ((phys.Form & PhysicalDamageForm.Slashing) != 0 && maxSlash > bestPhys)
                        { bestPhys = maxSlash; bestPhysDmg = phys; bestPhysSrc = srcSlash; }
                    }
                    else if (dmg is EnergyDamage energy)
                    {
                        if (energy.EnergyType == DamageEnergyType.Cold && maxCold > 0 && srcCold != null)
                            energy.AddModifierTargetRelated(maxCold, srcCold);
                        else if (energy.EnergyType == DamageEnergyType.Electricity && maxElec > 0 && srcElec != null)
                            energy.AddModifierTargetRelated(maxElec, srcElec);
                        else if (energy.EnergyType == DamageEnergyType.Fire && maxFire > 0 && srcFire != null)
                            energy.AddModifierTargetRelated(maxFire, srcFire);
                    }
                }

                if (bestPhys > 0 && bestPhysDmg != null && bestPhysSrc != null)
                    bestPhysDmg.AddModifierTargetRelated(bestPhys, bestPhysSrc);
            }
        }
    }
}
