// Destruction Sphere (破坏魔域) talents batch 3:
// - Gloom Blast (暗蚀轰击): Negative energy, Fort or Nauseated 1 round; undead no damage, Fort or Blinded 1 round (bypasses undead immunity).
// - Gore Blast (血腥轰击): Bludgeoning, ignores SR/antimagic; -1 Fort saves for 1d4 rounds (-3 vs Disease/Poison).
// - Nether Blast (冥魂轰击): Negative energy, Will or Shaken 1 round; undead no damage, Will or Frightened 1 round (bypasses undead immunity).
// - Radiant Blast (镭射轰击): Untyped d4 (d8 vs undead/sunlight-vulnerable), Fort or treats all creatures as having 20% Concealment 1 round (bypasses undead immunity).
// - Searing Blast (灼热轰击): Fire damage, d8 dice.
// - Shock Blast (休克轰击): +1 SP, Electricity d4, Fort or Dazed 1 round.
// - Shrapnel Blast (碎片轰击): Slashing d4, bleed = max(1, dice/2), ignores SR/antimagic.
// - Stone Blast (岩石轰击): B/P/S physical damage, ignores SR/antimagic.
// - Sweltering Blast (酷热轰击): Fire, Fire weakness = max(1, dice/2) for 1d4 rounds.
// - Tenebrous Blast (晦暗轰击): Negative energy, -2 attack rolls for 1d4 rounds; undead no damage, Sickened 1 round (bypasses undead immunity).
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.PubSubSystem;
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
using Kingmaker.UnitLogic.Parts;
using Newtonsoft.Json;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000070")]
    public sealed class DestructionGoreFortDebuffComponent : UnitBuffComponentDelegate,
        IInitiatorRulebookHandler<RuleSavingThrow>, IInitiatorRulebookSubscriber
    {
        public void OnEventAboutToTrigger(RuleSavingThrow evt)
        {
            if (evt == null || evt.Type != SavingThrowType.Fortitude) return;
            var desc = evt.Reason?.Context?.SpellDescriptor ?? SpellDescriptor.None;
            bool isDiseaseOrPoison = (desc & (SpellDescriptor.Disease | SpellDescriptor.Poison)) != 0;
            int penalty = isDiseaseOrPoison ? -3 : -1;
            evt.AddModifier(penalty, Fact, ModifierDescriptor.UntypedStackable);
        }

        public void OnEventDidTrigger(RuleSavingThrow evt) { }
    }

    [Serializable]
    public sealed class DestructionShrapnelBleedData
    {
        [JsonProperty] public int BleedAmount = 1;
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000071")]
    public sealed class DestructionShrapnelBleedComponent : UnitBuffComponentDelegate<DestructionShrapnelBleedData>,
        ITickEachRound, ITargetRulebookHandler<RuleHealDamage>, ITargetRulebookSubscriber
    {
        public void OnNewRound()
        {
            if (Owner == null || Owner.Descriptor?.State?.IsDead == true)
            {
                Buff?.Remove();
                return;
            }
            int amt = Math.Max(1, Data.BleedAmount);
            var ctx = Context ?? new MechanicsContext(Owner, Owner, Buff?.Blueprint);
            var dmg = new DirectDamage(DiceFormula.Zero, amt) { IgnoreReduction = true };
            ctx.TriggerRule(new RuleDealDamage(ctx.MaybeCaster ?? Owner, Owner, new DamageBundle(dmg)));
        }

        public void OnEventAboutToTrigger(RuleHealDamage evt) { }

        public void OnEventDidTrigger(RuleHealDamage evt)
        {
            if (evt != null && evt.Value > 0)
                Buff?.Remove();
        }
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000072")]
    public sealed class DestructionRadiantConcealmentComponent : UnitBuffComponentDelegate
    {
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000073")]
    public sealed class DestructionBypassUndeadImmunityMarker : BlueprintComponent
    {
    }

    internal static partial class SphereDestruction
    {
        // Features
        internal static BlueprintFeature GloomBlastTalent { get; private set; }
        internal static BlueprintFeature GoreBlastTalent { get; private set; }
        internal static BlueprintFeature NetherBlastTalent { get; private set; }
        internal static BlueprintFeature RadiantBlastTalent { get; private set; }
        internal static BlueprintFeature SearingBlastTalent { get; private set; }
        internal static BlueprintFeature ShockBlastTalent { get; private set; }
        internal static BlueprintFeature ShrapnelBlastTalent { get; private set; }
        internal static BlueprintFeature StoneBlastTalent { get; private set; }
        internal static BlueprintFeature SwelteringBlastTalent { get; private set; }
        internal static BlueprintFeature TenebrousBlastTalent { get; private set; }

        // Buffs
        internal static BlueprintBuff GloomNauseatedBuff { get; private set; }
        internal static BlueprintBuff GloomUndeadBlindBuff { get; private set; }
        internal static BlueprintBuff GoreFortDebuff { get; private set; }
        internal static BlueprintBuff NetherShakenBuff { get; private set; }
        internal static BlueprintBuff NetherUndeadFrightenedBuff { get; private set; }
        internal static BlueprintBuff RadiantConcealmentBuff { get; private set; }
        internal static BlueprintBuff ShockDazedBuff { get; private set; }
        internal static BlueprintBuff ShrapnelBleedBuff { get; private set; }
        internal static BlueprintBuff SwelteringWeaknessBuff { get; private set; }
        internal static BlueprintBuff TenebrousAttackDebuff { get; private set; }
        internal static BlueprintBuff TenebrousUndeadSickenedBuff { get; private set; }

        [ThreadStatic]
        private static bool s_BypassUndeadBuffImmunity;

        internal static bool IsSpellResistanceIgnoredType(string typeId)
            => typeId == "Gore" || typeId == "Shrapnel" || typeId == "Stone";

        internal static bool IsRecipeIgnoringSR(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return false;
            string t1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            string t2 = recipe.GetSelection("BlastType2", "");
            bool hasAdmixture = AdmixtureTalent != null && unit != null && unit.HasFact(AdmixtureTalent)
                && !string.IsNullOrEmpty(t2) && t2 != t1 && HasBlastType(unit, t2);
            if (!hasAdmixture)
                return IsSpellResistanceIgnoredType(t1);
            return IsSpellResistanceIgnoredType(t1) && IsSpellResistanceIgnoredType(t2);
        }

        internal static bool IsNoDamageToUndeadType(string typeId)
            => typeId == "Gloom" || typeId == "Nether" || typeId == "Tenebrous";

        internal static void AddBuffBypassingUndeadImmunity(UnitEntityData target, BlueprintBuff buffBp, MechanicsContext context, TimeSpan duration)
        {
            if (target?.Descriptor == null || buffBp == null) return;
            bool prev = s_BypassUndeadBuffImmunity;
            s_BypassUndeadBuffImmunity = true;
            try
            {
                target.Descriptor.AddBuff(buffBp, context, duration);
            }
            finally
            {
                s_BypassUndeadBuffImmunity = prev;
            }
        }

        internal static void LoadBatch3TalentsCached(BlueprintsCache cache)
        {
            GloomBlastTalent = cache.Load(Id("DestructionTalentGloom")) as BlueprintFeature;
            GoreBlastTalent = cache.Load(Id("DestructionTalentGore")) as BlueprintFeature;
            NetherBlastTalent = cache.Load(Id("DestructionTalentNether")) as BlueprintFeature;
            RadiantBlastTalent = cache.Load(Id("DestructionTalentRadiant")) as BlueprintFeature;
            SearingBlastTalent = cache.Load(Id("DestructionTalentSearing")) as BlueprintFeature;
            ShockBlastTalent = cache.Load(Id("DestructionTalentShock")) as BlueprintFeature;
            ShrapnelBlastTalent = cache.Load(Id("DestructionTalentShrapnel")) as BlueprintFeature;
            StoneBlastTalent = cache.Load(Id("DestructionTalentStone")) as BlueprintFeature;
            SwelteringBlastTalent = cache.Load(Id("DestructionTalentSweltering")) as BlueprintFeature;
            TenebrousBlastTalent = cache.Load(Id("DestructionTalentTenebrous")) as BlueprintFeature;

            GloomNauseatedBuff = cache.Load(Id("DestructionGloomNauseatedBuff")) as BlueprintBuff;
            GloomUndeadBlindBuff = cache.Load(Id("DestructionGloomUndeadBlindBuff")) as BlueprintBuff;
            GoreFortDebuff = cache.Load(Id("DestructionGoreFortDebuff")) as BlueprintBuff;
            NetherShakenBuff = cache.Load(Id("DestructionNetherShakenBuff")) as BlueprintBuff;
            NetherUndeadFrightenedBuff = cache.Load(Id("DestructionNetherUndeadFrightenedBuff")) as BlueprintBuff;
            RadiantConcealmentBuff = cache.Load(Id("DestructionRadiantConcealmentBuff")) as BlueprintBuff;
            ShockDazedBuff = cache.Load(Id("DestructionShockDazedBuff")) as BlueprintBuff;
            ShrapnelBleedBuff = cache.Load(Id("DestructionShrapnelBleedBuff")) as BlueprintBuff;
            SwelteringWeaknessBuff = cache.Load(Id("DestructionSwelteringWeaknessBuff")) as BlueprintBuff;
            TenebrousAttackDebuff = cache.Load(Id("DestructionTenebrousAttackDebuff")) as BlueprintBuff;
            TenebrousUndeadSickenedBuff = cache.Load(Id("DestructionTenebrousUndeadSickenedBuff")) as BlueprintBuff;
        }

        internal static void RegisterBatch3TalentsBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility acidRay,
            BlueprintAbility elecRay,
            BlueprintAbility fireRay,
            BlueprintAbility fireball)
        {
            // 1. Buffs
            GloomNauseatedBuff = f.Buff("DestructionGloomNauseatedBuff", "暗蚀恶心",
                "受到暗蚀轰击影响而反胃恶心 1 轮。",
                new AddCondition { name = "DestructionGloomNauseatedCond", Condition = UnitCondition.Nauseated });
            GloomNauseatedBuff.Stacking = StackingType.Replace;
            if (acidRay?.Icon != null) Set(GloomNauseatedBuff, "m_Icon", acidRay.Icon);

            GloomUndeadBlindBuff = f.Buff("DestructionGloomUndeadBlindBuff", "暗蚀目盲",
                "受到暗蚀轰击影响而目盲 1 轮（绕过不死生物免疫）。",
                new AddCondition { name = "DestructionGloomUndeadBlindCond", Condition = UnitCondition.Blindness },
                new DestructionBypassUndeadImmunityMarker { name = "DestructionGloomBypassMark" });
            GloomUndeadBlindBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(GloomUndeadBlindBuff, "m_Icon", fireRay.Icon);

            GoreFortDebuff = f.Buff("DestructionGoreFortDebuff", "血腥污秽",
                "受到血腥轰击影响，强韧豁免承受 -1 减值（对抗疾病与毒素时为 -3）。",
                new DestructionGoreFortDebuffComponent { name = "DestructionGoreFortComp" });
            GoreFortDebuff.Stacking = StackingType.Replace;
            if (fireball?.Icon != null) Set(GoreFortDebuff, "m_Icon", fireball.Icon);

            NetherShakenBuff = f.Buff("DestructionNetherShakenBuff", "冥魂战栗",
                "受到冥魂轰击影响而战栗 1 轮。",
                new AddCondition { name = "DestructionNetherShakenCond", Condition = UnitCondition.Shaken });
            NetherShakenBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(NetherShakenBuff, "m_Icon", fireRay.Icon);

            NetherUndeadFrightenedBuff = f.Buff("DestructionNetherUndeadFrightenedBuff", "冥魂恐慌",
                "受到冥魂轰击影响而恐慌 1 轮（绕过不死生物免疫）。",
                new AddCondition { name = "DestructionNetherUndeadFrightenedCond", Condition = UnitCondition.Frightened },
                new DestructionBypassUndeadImmunityMarker { name = "DestructionNetherBypassMark" });
            NetherUndeadFrightenedBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(NetherUndeadFrightenedBuff, "m_Icon", fireRay.Icon);

            RadiantConcealmentBuff = f.Buff("DestructionRadiantConcealmentBuff", "镭射眩光",
                "受到镭射轰击影响，在 1 轮内视所有生物均具有隐蔽（20%）（绕过不死生物免疫）。",
                new DestructionRadiantConcealmentComponent { name = "DestructionRadiantConcealComp" },
                new DestructionBypassUndeadImmunityMarker { name = "DestructionRadiantBypassMark" });
            RadiantConcealmentBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(RadiantConcealmentBuff, "m_Icon", fireRay.Icon);

            ShockDazedBuff = f.Buff("DestructionShockDazedBuff", "休克晕眩",
                "受到休克轰击影响而晕眩 1 轮。",
                new AddCondition { name = "DestructionShockDazedCond", Condition = UnitCondition.Dazed },
                new SpellDescriptorComponent { name = "DestructionShockDazedDesc", Descriptor = SpellDescriptor.Electricity });
            ShockDazedBuff.Stacking = StackingType.Replace;
            if (elecRay?.Icon != null) Set(ShockDazedBuff, "m_Icon", elecRay.Icon);

            ShrapnelBleedBuff = f.Buff("DestructionShrapnelBleedBuff", "碎片流血",
                "被碎片轰击的锯齿利刃划伤，每轮承受流血伤害（治疗法术可止血，利刃 1 分钟后消失）。",
                new DestructionShrapnelBleedComponent { name = "DestructionShrapnelBleedComp" });
            ShrapnelBleedBuff.Stacking = StackingType.Replace;
            if (fireball?.Icon != null) Set(ShrapnelBleedBuff, "m_Icon", fireball.Icon);

            SwelteringWeaknessBuff = f.Buff("DestructionSwelteringWeaknessBuff", "酷热弱点",
                "受到酷热轰击影响，获得火焰弱点（数值等于轰击伤害骰数的 1/2），在抗力与易伤之前结算。",
                new SphereWeaknessBuffComponent { name = "DestructionSwelteringWeakComp", DefaultFlags = SphereWeaknessFlags.Fire },
                new SpellDescriptorComponent { name = "DestructionSwelteringWeakDesc", Descriptor = SpellDescriptor.Fire });
            SwelteringWeaknessBuff.Stacking = StackingType.Replace;
            if (fireball?.Icon != null) Set(SwelteringWeaknessBuff, "m_Icon", fireball.Icon);

            TenebrousAttackDebuff = f.Buff("DestructionTenebrousAttackDebuff", "晦暗蚀影",
                "受到晦暗轰击影响，攻击检定承受 -2 减值。",
                new AddStatBonus { name = "DestructionTenebrousAtkPen", Stat = StatType.AdditionalAttackBonus, Value = -2, Descriptor = ModifierDescriptor.UntypedStackable });
            TenebrousAttackDebuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(TenebrousAttackDebuff, "m_Icon", fireRay.Icon);

            TenebrousUndeadSickenedBuff = f.Buff("DestructionTenebrousUndeadSickenedBuff", "晦暗恶心",
                "受到晦暗轰击影响而恶心 1 轮（绕过不死生物免疫）。",
                new AddCondition { name = "DestructionTenebrousUndeadSickenedCond", Condition = UnitCondition.Sickened },
                new DestructionBypassUndeadImmunityMarker { name = "DestructionTenebrousBypassMark" });
            TenebrousUndeadSickenedBuff.Stacking = StackingType.Replace;
            if (fireRay?.Icon != null) Set(TenebrousUndeadSickenedBuff, "m_Icon", fireRay.Icon);

            // 2. Talent Features
            GloomBlastTalent = MakeTalent(f, "DestructionTalentGloom", "暗蚀轰击（轰击类型，负能量）",
                "你的破坏轰击造成负能量伤害。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物必须通过强韧豁免，否则恶心 1 轮。不死生物不受伤害，但若未通过强韧豁免则改为目盲 1 轮；此效果绕过不死生物类型的免疫特性。",
                reqBase);

            GoreBlastTalent = MakeTalent(f, "DestructionTalentGore", "血腥轰击（轰击类型，负能量）",
                "你的破坏轰击喷涌出大量的碎肉、内脏、鲜血与其他体液。血腥轰击造成钝击伤害，但无视法术抗力与法术反转，可穿透法术无效结界、反魔场或其他形式的反魔法效果；被命中或未通过反射豁免的生物在强韧豁免上承受 -1 减值（对抗疾病或毒素时提升至 -3），持续 1d4 轮。",
                reqBase);

            NetherBlastTalent = MakeTalent(f, "DestructionTalentNether", "冥魂轰击（轰击类型，负能量）",
                "你可以将破坏轰击的伤害类型改为负能量。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物必须通过意志豁免，否则战栗 1 轮。冥魂轰击不伤害不死生物，而是改为迫使不死生物通过意志豁免，否则恐慌 1 轮；此效果绕过不死生物类型的免疫特性。",
                reqBase);

            RadiantBlastTalent = MakeTalent(f, "DestructionTalentRadiant", "镭射轰击（轰击类型，光）",
                "你的破坏轰击造成无类型伤害，并使用 d4 替代 d6 作为伤害骰。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物必须通过强韧豁免，否则在 1 轮内视所有生物均具有隐蔽（20%）；此效果绕过不死生物类型的免疫特性。对抗不死生物以及任何对阳光脆弱的生物时，伤害骰提升为 d8。",
                reqBase);

            SearingBlastTalent = MakeTalent(f, "DestructionTalentSearing", "灼热轰击（轰击类型，火）",
                "你的破坏轰击造成火焰伤害，并使用 d8 替代 d6 作为伤害骰。",
                reqBase);

            ShockBlastTalent = MakeTalent(f, "DestructionTalentShock", "休克轰击（轰击类型，电）",
                "你可以消耗 1 点魔力点，使破坏轰击造成电击伤害。休克轰击使用 d4 替代 d6 作为伤害骰。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物必须通过强韧豁免，否则晕眩 1 轮。",
                reqBase);

            ShrapnelBlastTalent = MakeTalent(f, "DestructionTalentShrapnel", "碎片轰击（轰击类型，土）",
                "你的破坏轰击化作一股锯齿利刃洪流，造成挥砍伤害并使用 d4 替代 d6 作为伤害骰。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物都会承受流血伤害，数值等于所掷伤害骰数量的 1/2（最低 1 点）。此轰击无视法术抗力与反魔法效果，利刃 1 分钟后消失。",
                reqBase);

            StoneBlastTalent = MakeTalent(f, "DestructionTalentStone", "岩石轰击（轰击类型，土）",
                "你可以将破坏轰击的伤害类型改为同时视为挥砍、穿刺与钝击伤害。岩石轰击无视法术抗力与法术反转，可穿透法术无效结界、反魔场或其他形式的反魔法效果。",
                reqBase);

            SwelteringBlastTalent = MakeTalent(f, "DestructionTalentSweltering", "酷热轰击（轰击类型，火）",
                "你的破坏轰击造成火焰伤害。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物在 1d4 轮内获得火焰弱点，数值等于你破坏轰击伤害骰数量的 1/2。（伤害弱点在抗力与易伤之前结算，同类型仅最高者生效。）",
                reqBase);

            TenebrousBlastTalent = MakeTalent(f, "DestructionTalentTenebrous", "晦暗轰击（轰击类型，负能量）",
                "你的破坏轰击造成负能量伤害。任何被攻击命中、或（若需要豁免）未通过反射豁免的生物在攻击检定上承受 -2 减值，持续 1d4 轮。不死生物不受伤害，但改为恶心 1 轮；此效果绕过不死生物类型的免疫特性。",
                reqBase);
        }

        internal static void RegisterBatch3CatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentGloom", SphereIds.Destruction, "暗蚀轰击（轰击类型，负能量）",
                "负能量伤害，强韧未通过则恶心 1 轮；不死生物免伤，强韧未通过则目盲 1 轮（绕过免疫）。",
                () => GloomBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentGore", SphereIds.Destruction, "血腥轰击（轰击类型，负能量）",
                "钝击伤害，无视法术抗力/反魔；1d4 轮内强韧豁免 -1（对抗疾病/毒素为 -3）。",
                () => GoreBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentNether", SphereIds.Destruction, "冥魂轰击（轰击类型，负能量）",
                "负能量伤害，意志未通过则战栗 1 轮；不死生物免伤，意志未通过则恐慌 1 轮（绕过免疫）。",
                () => NetherBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentRadiant", SphereIds.Destruction, "镭射轰击（轰击类型，光）",
                "无类型 d4（对不死/阳光脆弱为 d8），强韧未通过则 1 轮内视所有生物有 20% 隐蔽（绕过免疫）。",
                () => RadiantBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentSearing", SphereIds.Destruction, "灼热轰击（轰击类型，火）",
                "火焰伤害，使用 d8 替代 d6 作为伤害骰。",
                () => SearingBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentShock", SphereIds.Destruction, "休克轰击（轰击类型，电）",
                "额外消耗 1 SP，电击 d4 伤害，强韧未通过则晕眩 1 轮。",
                () => ShockBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentShrapnel", SphereIds.Destruction, "碎片轰击（轰击类型，土）",
                "挥砍 d4 伤害，附带 1/2 骰数流血伤害（最低 1，1 分钟），无视法术抗力/反魔。",
                () => ShrapnelBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentStone", SphereIds.Destruction, "岩石轰击（轰击类型，土）",
                "钝击/穿刺/挥砍物理伤害，无视法术抗力/反魔。",
                () => StoneBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentSweltering", SphereIds.Destruction, "酷热轰击（轰击类型，火）",
                "火焰伤害，命中/未通过反射豁免者 1d4 轮内获得 1/2 骰数火焰弱点。",
                () => SwelteringBlastTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentTenebrous", SphereIds.Destruction, "晦暗轰击（轰击类型，负能量）",
                "负能量伤害，1d4 轮内攻击检定 -2；不死生物免伤但改为恶心 1 轮（绕过免疫）。",
                () => TenebrousBlastTalent, hasBase));
        }

        // ---------- Harmony Patches ----------

        [HarmonyPatch(typeof(RuleSpellResistanceCheck), nameof(RuleSpellResistanceCheck.OnTrigger))]
        private static class DestructionIgnoreSRPatch
        {
            private static void Prefix(RuleSpellResistanceCheck __instance)
            {
                if (__instance == null || __instance.IgnoreSpellResistance) return;
                if (SphereDestructionAdmixtureFeats.SuppressIgnoreSR) return;
                var ctx = __instance.Context;
                var ability = ctx?.SourceAbility;
                if (ability?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                var caster = __instance.Initiator?.Descriptor;
                if (caster == null) return;
                var recipe = ResolveRecipe(caster, ability);
                if (IsRecipeIgnoringSR(caster, recipe))
                    __instance.IgnoreSpellResistance = true;
            }
        }

        [HarmonyPatch(typeof(RuleCanApplyBuff), nameof(RuleCanApplyBuff.OnTrigger))]
        private static class DestructionBypassUndeadBuffImmunityPatch
        {
            private static void Prefix(RuleCanApplyBuff __instance)
            {
                if (__instance?.Blueprint == null) return;
                if (s_BypassUndeadBuffImmunity || __instance.Blueprint.GetComponent<DestructionBypassUndeadImmunityMarker>() != null)
                    __instance.IgnoreImmunity = true;
            }
        }

        [HarmonyPatch(typeof(UnitPartConcealment), nameof(UnitPartConcealment.Calculate))]
        private static class RadiantBlastConcealmentPatch
        {
            private static void Postfix(UnitEntityData initiator, ref Concealment __result)
            {
                if (__result >= Concealment.Partial) return;
                if (initiator?.Descriptor?.Buffs == null || RadiantConcealmentBuff == null) return;
                if (initiator.Descriptor.Buffs.GetBuff(RadiantConcealmentBuff) != null)
                    __result = Concealment.Partial;
            }
        }
    }
}
