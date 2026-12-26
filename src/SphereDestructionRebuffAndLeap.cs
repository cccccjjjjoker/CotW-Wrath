// Rebuff (斥退) & Energy Leap (能量跃迁) blast shape talents for Spheres of Power Destruction Sphere.
//
// Rebuff (斥退):
// - Guard 1 ally within range for 1 round:
//   - Gains Evasion (Reflex).
//   - AC +2 cover bonus against ranged attacks (+2 per 5 CL).
//   - Reflex save +1 cover bonus (+1 per 5 CL).
// - +1 SP toggle (RebuffSwift): Swift action.
// - +1 SP toggle (RebuffArea): affects all allies within 10 + 5 * floor(CL / 5) ft of caster.
// - Both toggles (+2 SP): Swift action + area of allies.
//
// Energy Leap (能量跃迁):
// - Spend 1 SP to move in a straight line up to effective destructive blast range.
// - Does not provoke attacks of opportunity (uses UnitPartForceMove.Push with provokeAoO=false).
// - Enemies occupying spaces along the path take the destructive blast effect (Reflex save for half, SR applies).
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using Newtonsoft.Json;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    [Serializable]
    public sealed class DestructionRebuffBuffData
    {
        [JsonProperty] public int RangedAcBonus = 2;
        [JsonProperty] public int ReflexBonus = 1;
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000060")]
    public sealed class DestructionRebuffBuffComponent : UnitBuffComponentDelegate<DestructionRebuffBuffData>,
        ITargetRulebookHandler<RuleCalculateAC>, ITargetRulebookSubscriber,
        IInitiatorRulebookHandler<RuleSavingThrow>, IInitiatorRulebookSubscriber
    {
        public void OnEventAboutToTrigger(RuleCalculateAC evt)
        {
            if (evt == null || evt.AttackType == AttackType.Melee || evt.AttackType == AttackType.Touch)
                return;
            if (!evt.AttackType.IsRanged())
                return;
            int bonus = Math.Max(0, Data.RangedAcBonus);
            if (bonus > 0)
                evt.AddModifier(bonus, Fact, ModifierDescriptor.Circumstance);
        }

        public void OnEventDidTrigger(RuleCalculateAC evt) { }

        public void OnEventAboutToTrigger(RuleSavingThrow evt)
        {
            if (evt == null || evt.Type != SavingThrowType.Reflex)
                return;
            int bonus = Math.Max(0, Data.ReflexBonus);
            if (bonus > 0)
                evt.AddModifier(bonus, Fact, ModifierDescriptor.Circumstance);
        }

        public void OnEventDidTrigger(RuleSavingThrow evt) { }
    }

    internal static partial class SphereDestruction
    {
        internal static BlueprintFeature RebuffTalent { get; private set; }
        internal static BlueprintFeature EnergyLeapTalent { get; private set; }
        internal static BlueprintAbility BlastRebuff { get; private set; }
        internal static BlueprintAbility BlastEnergyLeap { get; private set; }
        internal static BlueprintBuff RebuffBuff { get; private set; }

        internal static int GetRebuffRangedAcBonus(int cl) => 2 + 2 * (Math.Max(0, cl) / 5);
        internal static int GetRebuffReflexBonus(int cl) => 1 + Math.Max(0, cl) / 5;
        internal static float GetRebuffAreaRadiusMeters(int cl) => (10 + 5 * (Math.Max(0, cl) / 5)).Feet().Meters;

        internal static void ExecuteRebuff(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || RebuffBuff == null) return;

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int acBonus = GetRebuffRangedAcBonus(cl);
            int refBonus = GetRebuffReflexBonus(cl);
            int mult = context.HasMetamagic(Metamagic.Extend) ? 2 : 1;
            var dur = TimeSpan.FromSeconds(6 * mult);

            var targets = new List<UnitEntityData>();
            if (recipe != null && recipe.HasFlag("RebuffArea"))
            {
                float radiusMeters = GetRebuffAreaRadiusMeters(cl);
                var units = Game.Instance?.State?.Units;
                if (units != null)
                {
                    foreach (var u in units)
                    {
                        if (u == null || u.Descriptor == null || u.Descriptor.State.IsDead) continue;
                        if (caster.IsEnemy(u)) continue;
                        float dist = Math.Max(0f, (u.Position - caster.Position).magnitude - u.Corpulence - caster.Corpulence);
                        if (dist <= radiusMeters)
                            targets.Add(u);
                    }
                }
            }
            else if (target != null && !target.Descriptor.State.IsDead)
            {
                targets.Add(target);
            }
            else
            {
                targets.Add(caster);
            }

            foreach (var ally in targets)
            {
                var buff = ally.Descriptor.AddBuff(RebuffBuff, context, dur);
                var runtime = buff?.Components.FirstOrDefault(c => c.SourceBlueprintComponent is DestructionRebuffBuffComponent);
                var data = runtime?.GetData<DestructionRebuffBuffData>();
                if (data != null)
                {
                    data.RangedAcBonus = acBonus;
                    data.ReflexBonus = refBonus;
                }
            }
        }

        internal static void ExecuteEnergyLeap(MechanicsContext context, UnitEntityData caster, Vector3 targetPos, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;

            Vector3 startPos = caster.Position;
            Vector3 delta = targetPos - startPos;
            delta.y = 0f;
            float maxRange = GetEnergyBeamMaxRangeMeters(caster);
            float dist = delta.magnitude;
            if (dist < 0.05f) return;

            Vector3 dir = delta.normalized;
            float moveDist = Math.Min(dist, maxRange);
            Vector3 endPos = startPos + dir * moveDist;
            endPos.y = startPos.y;

            // Collect enemies occupying spaces along the straight path before pushing
            var hitTargets = new List<UnitEntityData>();
            var units = Game.Instance?.State?.Units;
            if (units != null)
            {
                float pathHalfWidth = Math.Max(1.5f.Feet().Meters, caster.Corpulence);
                foreach (var u in units)
                {
                    if (u == null || u == caster || u.Descriptor == null || u.Descriptor.State.IsDead) continue;
                    if (!caster.IsEnemy(u)) continue;
                    if (IsImmuneToOwnBlast(caster, u)) continue;
                    float d = DistancePointToSegmentXZ(u.Position, startPos, endPos);
                    if (d <= pathHalfWidth + u.Corpulence)
                        hitTargets.Add(u);
                }
            }

            // Straight-line push that does NOT provoke attacks of opportunity
            caster.Ensure<UnitPartForceMove>().Push(dir, moveDist, provokeAttackOfOpportunity: false);

            // Deal destructive blast effect (Reflex save for half, SR applies) to enemies along path
            var blastRecipe = recipe.Clone();
            foreach (var enemy in hitTargets)
            {
                if (enemy.Descriptor.State.IsDead) continue;
                var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, enemy));
                if (sr.IsSpellResisted) continue;
                ContextActionDestructiveBlast.ExecuteBlast(context, caster, enemy, blastRecipe, isAoE: true, applyEnergyAuraBuff: false);
            }
        }

        internal static void LoadRebuffAndLeapCached(BlueprintsCache cache)
        {
            RebuffTalent = cache.Load(Id("DestructionTalentRebuff")) as BlueprintFeature;
            EnergyLeapTalent = cache.Load(Id("DestructionTalentEnergyLeap")) as BlueprintFeature;
            BlastRebuff = cache.Load(Id("DestructiveBlastRebuff")) as BlueprintAbility;
            BlastEnergyLeap = cache.Load(Id("DestructiveBlastEnergyLeap")) as BlueprintAbility;
            RebuffBuff = cache.Load(Id("DestructionRebuffBuff")) as BlueprintBuff;
        }

        internal static void RegisterRebuffAndLeapBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireball,
            BlueprintAbility fireRay)
        {
            var rebuffIcon = fireRay?.Icon ?? fireball?.Icon;
            var leapIcon = fireball?.Icon ?? fireRay?.Icon;

            // Rebuff buff (Evasion + ranged AC bonus + Reflex bonus via DestructionRebuffBuffComponent)
            RebuffBuff = f.Buff("DestructionRebuffBuff", "斥退护卫",
                "受到破坏轰击的斥退护卫：获得反射闪避（Evasion），对抗远程攻击的 AC 与反射豁免获得掩蔽加值。",
                new Evasion { name = "DestructionRebuffEvasion", SavingThrow = SavingThrowType.Reflex },
                new DestructionRebuffBuffComponent { name = "DestructionRebuffComp" });
            RebuffBuff.Stacking = StackingType.Replace;
            if (rebuffIcon != null) Set(RebuffBuff, "m_Icon", rebuffIcon);

            const string rebuffDesc =
                "你可以用破坏轰击在 1 轮内护卫射程内的 1 个盟友，使其免受远程武器、范围效果甚至其他破坏轰击的伤害：\n" +
                "目标获得反射闪避（Evasion）能力、对抗远程攻击的 AC +2 掩蔽加值，以及反射豁免 +1 掩蔽加值；你每拥有 5 施法者等级，这两项加值分别再提升 +2 / +1。\n" +
                "通过消耗 1 点魔力点，你可以以一个迅捷动作发动斥退，或者将此益处赋予自身周围 10 尺 + 每 5 施法者等级 5 尺内的所有盟友；你也可以消耗 2 点魔力点同时获得这两项强化。";

            RebuffTalent = MakeTalent(f, "DestructionTalentRebuff", "斥退（轰击形状）", rebuffDesc, reqBase);

            BlastRebuff = MakeBlastVariant(f, "DestructiveBlastRebuff", "破坏轰击：斥退", rebuffDesc,
                rebuffIcon, AbilityRange.Close, isAoE: false, shapeId: "Rebuff", requiredFeature: RebuffTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastRebuff.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastRebuff.CanTargetEnemies = false;
            BlastRebuff.CanTargetFriends = true;
            BlastRebuff.CanTargetSelf = true;
            BlastRebuff.CanTargetPoint = false;
            BlastRebuff.EffectOnEnemy = AbilityEffectOnUnit.None;
            BlastRebuff.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            BlastRebuff.SpellResistance = false;

            const string leapDesc =
                "你可以消耗 1 点魔力点，沿直线移动至多等同于你破坏轰击射程的距离。此次移动不会引发借机攻击。\n" +
                "你对路径上占据空间的敌人造成你破坏轰击的效果（反射豁免减半，受法术抗力影响）。";

            EnergyLeapTalent = MakeTalent(f, "DestructionTalentEnergyLeap", "能量跃迁（轰击形状）", leapDesc, reqBase);

            BlastEnergyLeap = MakeBlastVariant(f, "DestructiveBlastEnergyLeap", "破坏轰击：能量跃迁", leapDesc,
                leapIcon, AbilityRange.Close, isAoE: true, shapeId: "EnergyLeap", requiredFeature: EnergyLeapTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergyLeap.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastEnergyLeap.CanTargetPoint = true;
            BlastEnergyLeap.CanTargetEnemies = true;
            BlastEnergyLeap.CanTargetFriends = false;
            BlastEnergyLeap.CanTargetSelf = false;
            BlastEnergyLeap.SpellResistance = false;
        }

        internal static void RegisterRebuffAndLeapCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentRebuff", SphereIds.Destruction, "斥退（轰击形状）",
                "护卫 1 个盟友 1 轮：获得反射闪避、远程 AC +2 与反射豁免 +1（每 5 CL 再 +2/+1）。可 +1 SP 迅捷发动或影响周围 10 + 5/5 CL 尺盟友（+2 SP 兼得）。",
                () => RebuffTalent, hasBase));
            addEntry(new SphereTalentEntry("DestructionTalentEnergyLeap", SphereIds.Destruction, "能量跃迁（轰击形状）",
                "消耗 1 SP 沿直线移动至多等同于破坏轰击射程的距离（不引发借机攻击），对路径上的敌人造成破坏轰击效果（反射豁免减半）。",
                () => EnergyLeapTalent, hasBase));
        }
    }
}
