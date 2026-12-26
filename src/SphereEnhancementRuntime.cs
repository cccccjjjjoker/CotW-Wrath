// Enhancement Sphere (附魔魔域) for Spheres of Power:
// - Base ability: Enhance (近距, 标准动作, 专注维持; +1 SP 免专注持续 1 分钟/CL; 敌对目标意志豁免无效)
// - Enhance Equipment: 强化主手武器 / 副手武器 / 盔甲 / 盾牌 (+1 + floor(CL/5) 增强加值, 上限 +5; 不与原有增强加值叠加)
// - Talents: Mass Enhancement, Greater Enhancement, Dual Enhancement, Deep Enhancement,
//            Alter Movement (Speed/Slow), Mental Enhancement (Int/Wis/Cha), Physical Enhancement (Str/Dex/Con)
// - Workbench: Single effect-free base template "Enhance", with Effect1 / Effect2 (Dual) sub-options and toggles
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
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.PubSubSystem;
using Kingmaker.ResourceLinks;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.ElementsSystem;
using Kingmaker.Visual.Particles;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    // ---------- Supporting Runtime Components ----------

    [TypeId("b7a1c0034d9a4c1b8e21a00300000001")]
    public sealed class UnitPartSphereMovementAlter : UnitPart
    {
        [JsonProperty] public int SlowCount;
        [JsonProperty] public int SlowCasterMsd;
        [JsonProperty] public int LastCheckedTurnRound = -1;
        [JsonProperty] public bool FiveFootStepProvoked;

        public bool IsSlowed => SlowCount > 0;
    }

    [TypeId("b7a1c0034d9a4c1b8e21a00300000008")]
    public sealed class UnitPartSphereNormalize : UnitPart
    {
        [JsonProperty] public int AttackCount;
        [JsonProperty] public int SaveCount;
        [JsonProperty] public int SkillCount;
        [JsonProperty] public int OtherCount;

        public bool HasAny => AttackCount > 0 || SaveCount > 0 || SkillCount > 0 || OtherCount > 0;
    }

    [TypeId("b7a1c0034d9a4c1b8e21a00300000009")]
    public sealed class UnitPartSphereViciousAccuracy : UnitPart
    {
        [JsonProperty] public int PrimaryWeaponCount;
        [JsonProperty] public int NaturalWeaponCount;

        public bool HasAny => PrimaryWeaponCount > 0 || NaturalWeaponCount > 0;
    }

    [TypeId("b7a1c0034d9a4c1b8e21a0030000000b")]
    public sealed class UnitPartSphereSupplyVigor : UnitPart
    {
        [JsonProperty] public Dictionary<StatType, List<int>> ActiveProtections = new Dictionary<StatType, List<int>>();

        public void AddProtection(StatType stat, int value)
        {
            if (stat == StatType.Unknown || value <= 0) return;
            if (ActiveProtections == null) ActiveProtections = new Dictionary<StatType, List<int>>();
            if (!ActiveProtections.TryGetValue(stat, out var list))
            {
                list = new List<int>();
                ActiveProtections[stat] = list;
            }
            list.Add(value);
        }

        public void RemoveProtection(StatType stat, int value)
        {
            if (stat == StatType.Unknown || value <= 0 || ActiveProtections == null) return;
            if (ActiveProtections.TryGetValue(stat, out var list))
            {
                list.Remove(value);
                if (list.Count == 0)
                    ActiveProtections.Remove(stat);
            }
        }

        public int GetMaxVigor(StatType stat)
        {
            if (stat == StatType.Unknown || ActiveProtections == null) return 0;
            if (!ActiveProtections.TryGetValue(stat, out var list) || list.Count == 0) return 0;
            int max = 0;
            foreach (var v in list)
                if (v > max) max = v;
            return max;
        }
    }

    [TypeId("b7a1c0034d9a4c1b8e21a0030000000a")]
    public sealed class PrerequisiteEnhancementCasterLevel : Prerequisite
    {
        public int RequiredCL = 5;

        protected override bool CheckInternal(
            Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState selectionState,
            UnitDescriptor unit,
            Kingmaker.UnitLogic.Class.LevelUp.LevelUpState state)
        {
            if (unit == null) return false;
            return SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) >= RequiredCL;
        }

        protected override string GetUITextInternal(UnitDescriptor unit)
            => $"附魔魔域施法者等级 {RequiredCL} 级";
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a1c0034d9a4c1b8e21a00300000002")]
    public sealed class EnhancementBaseSpellSyncComponent : UnitFactComponentDelegate
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();

        protected override void OnDeactivate()
        {
            if (Owner?.Descriptor == null || SpheresCore.SpheresSpellbook == null || SphereEnhancement.EnhanceParent == null)
                return;
            var sb = Owner.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb != null && sb.IsKnown(SphereEnhancement.EnhanceParent))
                sb.RemoveSpell(SphereEnhancement.EnhanceParent);
        }

        private void Sync()
        {
            if (Owner?.Descriptor == null || SphereEnhancement.EnhanceParent == null) return;
            foreach (var ab in Owner.Abilities.Enumerable.Where(a => a.Blueprint == SphereEnhancement.EnhanceParent).ToArray())
                Owner.RemoveFact(ab);

            if (SpheresCore.SpheresSpellbook != null)
            {
                SpheresRules.EnsureSpheresSpellbook(Owner.Descriptor);
            }
        }
    }

    [TypeId("b7a1c0034d9a4c1b8e21a00300000003")]
    public sealed class EnhancementOptionVisibility : BlueprintComponent, IAbilityVisibilityProvider
    {
        public BlueprintFeatureReference RequiredFeature;

        public bool IsAbilityVisible(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return false;
            var feat = RequiredFeature?.Get();
            return feat == null || unit.HasFact(feat);
        }
    }

    [TypeId("b7a1c0034d9a4c1b8e21a00300000004")]
    public sealed class SpheresEnhancementResourceLogic : AbilityResourceLogic
    {
        public string FallbackEffectId = SphereEnhancement.OptEquipMain;

        public override int CalculateCost(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit?.Unit == null) return 0;
            var recipe = SphereEnhancement.ResolveRecipe(unit, ability.Blueprint, FallbackEffectId);
            return SphereEnhancement.CalculateRecipeCost(unit, recipe) + SpheresRules.GetMetamagicExtraSpCost(ability);
        }

        public override bool IsAbilityRestrictionPassed(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return false;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part == null || !part.TraditionLocked) return false;
            return SpheresRules.HasEnoughSP(unit, SphereIds.Enhancement, CalculateCost(ability));
        }

        public override void Spend(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return;
            SpheresRules.SpendSP(unit, SphereIds.Enhancement, CalculateCost(ability));
        }
    }

    [Serializable]
    public sealed class SphereEnhancementBuffData
    {
        [JsonProperty] public string EffectId = "";
        [JsonProperty] public int CasterLevel = 1;
        [JsonProperty] public int EquipBonus = 1;
        [JsonProperty] public int CasterMsd = 11;
        [JsonProperty] public bool NaturalWeapon;
        [JsonProperty] public bool NaturalArmor;
        [JsonProperty] public bool RaggedEdgesEmpowered;
        [JsonProperty] public bool NormExtraAttack;
        [JsonProperty] public bool NormExtraSave;
        [JsonProperty] public bool NormExtraSkill;
        [JsonProperty] public bool NormExtraOther;
        [JsonProperty] public bool Inherent;
        [JsonProperty] public bool AutoVigor;
        [JsonIgnore] internal bool AddedAooBeforeInit;
        [JsonIgnore] internal StatType AppliedVigorStat = StatType.Unknown;
        [JsonIgnore] internal int AppliedVigorValue;
        [JsonProperty] public ItemEntity EnchantedItem;
        [JsonIgnore] internal ItemEnchantment AppliedEnchantment;
        [JsonIgnore] internal List<ItemEnchantment> AppliedEnchantments = new List<ItemEnchantment>();
    }

    [Serializable]
    public sealed class SphereRaggedEdgesBleedData
    {
        [JsonProperty] public int BleedAmount = 1;
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0034d9a4c1b8e21a00300000007")]
    public sealed class SphereRaggedEdgesBleedComponent : UnitBuffComponentDelegate<SphereRaggedEdgesBleedData>, ITickEachRound
    {
        public void OnNewRound()
        {
            if (Owner == null || Owner.State.IsDead || Data == null || Data.BleedAmount <= 0) return;
            var caster = Context?.MaybeCaster ?? Owner;
            var dmg = new DirectDamage(DiceFormula.Zero, Data.BleedAmount) { IgnoreReduction = true };
            var rule = new RuleDealDamage(caster, Owner, new DamageBundle(dmg));
            if (Context != null)
                rule.Reason = Context;
            Rulebook.Trigger(rule);
        }
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0034d9a4c1b8e21a00300000005")]
    public sealed class SphereEnhancementBuffComponent : UnitBuffComponentDelegate<SphereEnhancementBuffData>,
        IUnitEquipmentHandler, IUnitActiveEquipmentSetHandler,
        IInitiatorRulebookHandler<RuleAttackWithWeapon>,
        IInitiatorRulebookHandler<RuleAttackRoll>,
        IInitiatorRulebookHandler<RulePrepareDamage>,
        IGlobalSubscriber, ISubscriber
    {
        private IFxHandle m_BuffFxHandle;
        private string m_BuffFxAssetId;
        private GameObject m_CustomBuffFxGo;
        private string m_CustomBuffFxKey;

        protected override void OnTurnOn() => ApplyEffect();
        protected override void OnTurnOff() => RemoveEffect();

        protected override void OnDeactivate()
        {
            if (Buff == null || !Buff.IsReapplying)
                RemoveEffect();
        }

        public void HandleEquipmentSlotUpdated(ItemSlot slot, ItemEntity previousItem)
        {
            if (slot?.Owner != Owner) return;
            if (SphereEnhancement.IsEquipmentEffect(Data.EffectId) || SphereEnhancement.IsWeaponEffect(Data.EffectId))
                ApplyEffect();
        }

        public void HandleUnitChangeActiveEquipmentSet(UnitDescriptor unit)
        {
            if (unit != Owner) return;
            if (SphereEnhancement.IsEquipmentEffect(Data.EffectId) || SphereEnhancement.IsWeaponEffect(Data.EffectId))
                ApplyEffect();
        }

        public void OnEventAboutToTrigger(RuleAttackWithWeapon evt) { }

        public void OnEventAboutToTrigger(RuleAttackRoll evt)
        {
            if (Owner == null || evt?.Initiator != Owner || evt.IsFake) return;
            if (Data.EffectId != SphereEnhancement.OptDeadlyKeen) return;
            if (!IsWeaponMatchingEffect(evt.Weapon)) return;
            int bonus = SphereEnhancement.GetDeadlyWeaponConfirmBonus(Data.CasterLevel);
            if (bonus > 0)
                evt.CriticalConfirmationBonus += bonus;
        }

        public void OnEventDidTrigger(RuleAttackRoll evt) { }

        public void OnEventAboutToTrigger(RulePrepareDamage evt)
        {
            if (Owner == null || evt?.Initiator != Owner || evt.DamageBundle == null) return;
            if (!SphereEnhancement.IsDeadlyDrEffect(Data.EffectId)) return;
            if (!IsWeaponMatchingEffect(evt.DamageBundle.Weapon)) return;

            var form = SphereEnhancement.GetDeadlyDrForm(Data.EffectId);
            var mat = SphereEnhancement.GetDeadlyDrMaterial(Data.EffectId);
            foreach (var dmg in evt.DamageBundle)
            {
                if (dmg is PhysicalDamage physical)
                {
                    if (form != 0) physical.AddForm(form);
                    if (mat != 0) physical.AddMaterial(mat);
                }
            }
        }

        public void OnEventDidTrigger(RulePrepareDamage evt) { }

        public void OnEventDidTrigger(RuleAttackWithWeapon evt)
        {
            if (Owner == null || evt?.Initiator != Owner || evt.Target == null || evt.AttackRoll == null || evt.AttackRoll.IsFake)
                return;

            bool isMatchingWeapon = IsWeaponMatchingEffect(evt.Weapon);
            if (!isMatchingWeapon) return;

            if (SphereEnhancement.IsEnergyEffect(Data.EffectId) && evt.AttackRoll.IsHit)
            {
                int bonusDmg = SphereEnhancement.GetEnergyBonusDamage(Data.CasterLevel);
                if (Data.EffectId == SphereEnhancement.OptEnergySonic)
                {
                    var dmg = new EnergyDamage(new DiceFormula(1, DiceType.D6), bonusDmg, DamageEnergyType.Sonic);
                    var rule = new RuleDealDamage(Owner, evt.Target, new DamageBundle(dmg));
                    if (Context != null) rule.Reason = Context;
                    Rulebook.Trigger(rule);
                }
                else if (Data.EffectId == SphereEnhancement.OptEnergyForce)
                {
                    var dmg = new ForceDamage(new ModifiableDiceFormula(new DiceFormula(1, DiceType.D6)), bonusDmg);
                    var rule = new RuleDealDamage(Owner, evt.Target, new DamageBundle(dmg));
                    if (Context != null) rule.Reason = Context;
                    Rulebook.Trigger(rule);
                }
                else if (bonusDmg > 0)
                {
                    var dmg = new EnergyDamage(new DiceFormula(0, DiceType.Zero), bonusDmg, SphereEnhancement.GetEnergyDamageType(Data.EffectId));
                    var rule = new RuleDealDamage(Owner, evt.Target, new DamageBundle(dmg));
                    if (Context != null) rule.Reason = Context;
                    Rulebook.Trigger(rule);
                }
            }
            else if (Data.EffectId == SphereEnhancement.OptRaggedEdges && evt.AttackRoll.IsHit)
            {
                int bleedAmt = SphereEnhancement.GetRaggedEdgesBleed(Data.CasterLevel, Data.RaggedEdgesEmpowered);
                if (bleedAmt > 0)
                {
                    var immediateDmg = new DirectDamage(DiceFormula.Zero, bleedAmt) { IgnoreReduction = true };
                    var immediateRule = new RuleDealDamage(Owner, evt.Target, new DamageBundle(immediateDmg));
                    if (Context != null) immediateRule.Reason = Context;
                    Rulebook.Trigger(immediateRule);
                }
                if (bleedAmt > 0 && SphereEnhancement.RaggedEdgesBleedBuff != null)
                {
                    var existing = evt.Target.Descriptor?.Buffs?.GetBuff(SphereEnhancement.RaggedEdgesBleedBuff);
                    if (existing != null)
                    {
                        foreach (var c in existing.Components)
                        {
                            if (c is EntityFactComponent ec && ec.SourceBlueprintComponent is SphereRaggedEdgesBleedComponent)
                            {
                                var dp = ec.GetType().GetProperty("Data", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                                if (dp?.GetValue(ec) is SphereRaggedEdgesBleedData bd && bd.BleedAmount < bleedAmt)
                                    bd.BleedAmount = bleedAmt;
                            }
                        }
                    }
                    else
                    {
                        var added = evt.Target.Descriptor?.AddBuff(SphereEnhancement.RaggedEdgesBleedBuff, Context ?? new MechanicsContext(Owner, evt.Target, Buff?.Blueprint), null);
                        if (added != null)
                        {
                            foreach (var c in added.Components)
                            {
                                if (c is EntityFactComponent ec && ec.SourceBlueprintComponent is SphereRaggedEdgesBleedComponent)
                                {
                                    var dp = ec.GetType().GetProperty("Data", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                                    if (dp?.GetValue(ec) is SphereRaggedEdgesBleedData bd)
                                        bd.BleedAmount = bleedAmt;
                                }
                            }
                        }
                    }
                }
            }
            else if (Data.EffectId == SphereEnhancement.OptRavenousMiss && !evt.AttackRoll.IsHit && !evt.Target.Descriptor.State.IsDead)
            {
                int dice = SphereEnhancement.GetRavenousMissDice(Data.CasterLevel);
                var dmg = new DirectDamage(new DiceFormula(dice, DiceType.D6), 0) { IgnoreReduction = true };
                var rule = new RuleDealDamage(Owner, evt.Target, new DamageBundle(dmg));
                if (Context != null) rule.Reason = Context;
                Rulebook.Trigger(rule);
            }
        }

        private bool IsWeaponMatchingEffect(ItemEntityWeapon weapon)
        {
            if (weapon?.Blueprint == null) return false;
            if (Data.NaturalWeapon)
                return weapon.Blueprint.IsNatural || weapon.Blueprint.IsUnarmed;

            var primary = Owner?.Body?.PrimaryHand?.MaybeWeapon;
            if (primary == null && Owner?.Body?.PrimaryHand?.MaybeShield?.WeaponComponent != null)
                primary = Owner.Body.PrimaryHand.MaybeShield.WeaponComponent;
            return ReferenceEquals(weapon, primary);
        }

        internal void ConfigureAndApply(string effectId, int cl, int equipBonus, int casterMsd,
            bool naturalWeapon = false, bool naturalArmor = false, bool raggedEdgesEmpowered = false)
        {
            RemoveEffect();
            Data.EffectId = effectId;
            Data.CasterLevel = cl;
            Data.EquipBonus = equipBonus;
            Data.CasterMsd = casterMsd;
            Data.NaturalWeapon = naturalWeapon;
            Data.NaturalArmor = naturalArmor;
            Data.RaggedEdgesEmpowered = raggedEdgesEmpowered;
            ApplyEffect();
        }

        private void ApplyEffect()
        {
            if (Owner == null || string.IsNullOrEmpty(Data.EffectId)) return;
            RemoveEffect(keepFxIfSame: true);
            EnsureBuffFx();

            switch (Data.EffectId)
            {
                case SphereEnhancement.OptEquipMain:
                case SphereEnhancement.OptEquipOff:
                case SphereEnhancement.OptEquipArmor:
                case SphereEnhancement.OptEquipShield:
                    ApplyEquipmentEnchant();
                    break;
                case SphereEnhancement.OptEnergyAcid:
                case SphereEnhancement.OptEnergyFire:
                case SphereEnhancement.OptEnergyCold:
                case SphereEnhancement.OptEnergyElec:
                {
                    var ench = SphereEnhancement.GetEnergyEnchantment(Data.EffectId);
                    if (ench != null)
                        ApplyWeaponEnchant(ench, offHand: false);
                    break;
                }
                case SphereEnhancement.OptEnergySonic:
                case SphereEnhancement.OptEnergyForce:
                    // Alternative Energy damage is triggered directly in OnEventDidTrigger(RuleAttackWithWeapon)
                    break;
                case SphereEnhancement.OptSuperiorReflexes:
                {
                    int bonus = SphereEnhancement.GetSuperiorReflexesBonus(Data.CasterLevel);
                    Owner.Stats.Initiative?.AddModifierUnique(bonus, Runtime, ModifierDescriptor.UntypedStackable);
                    Owner.Stats.AttackOfOpportunityCount?.AddModifierUnique(bonus, Runtime, ModifierDescriptor.UntypedStackable);
                    Owner.State.AddCondition(UnitCondition.AttackOfOpportunityBeforeInitiative);
                    Data.AddedAooBeforeInit = true;
                    break;
                }
                case SphereEnhancement.OptRavenousVicious:
                {
                    if (SphereEnhancement.ViciousEnchant != null)
                        ApplyWeaponEnchant(SphereEnhancement.ViciousEnchant, offHand: false);
                    break;
                }
                case SphereEnhancement.OptDeadlyKeen:
                {
                    if (SphereEnhancement.KeenEnchant != null)
                        ApplyWeaponEnchant(SphereEnhancement.KeenEnchant, offHand: false);
                    break;
                }
                case SphereEnhancement.OptViciousAccuracy:
                {
                    var vaPart = Owner.Ensure<UnitPartSphereViciousAccuracy>();
                    if (Data.NaturalWeapon) vaPart.NaturalWeaponCount++;
                    else vaPart.PrimaryWeaponCount++;
                    break;
                }
                case SphereEnhancement.OptNormalizeAttack:
                case SphereEnhancement.OptNormalizeSave:
                case SphereEnhancement.OptNormalizeSkill:
                case SphereEnhancement.OptNormalizeOther:
                {
                    var nPart = Owner.Ensure<UnitPartSphereNormalize>();
                    if (Data.EffectId == SphereEnhancement.OptNormalizeAttack || Data.NormExtraAttack) nPart.AttackCount++;
                    if (Data.EffectId == SphereEnhancement.OptNormalizeSave || Data.NormExtraSave) nPart.SaveCount++;
                    if (Data.EffectId == SphereEnhancement.OptNormalizeSkill || Data.NormExtraSkill) nPart.SkillCount++;
                    if (Data.EffectId == SphereEnhancement.OptNormalizeOther || Data.NormExtraOther) nPart.OtherCount++;
                    break;
                }
                case SphereEnhancement.OptCripple:
                {
                    int pen = -SphereEnhancement.GetCripplePenalty(Data.CasterLevel);
                    Owner.Stats.AdditionalAttackBonus?.AddModifierUnique(pen, Runtime, ModifierDescriptor.Penalty);
                    Owner.Stats.SaveFortitude?.AddModifierUnique(pen, Runtime, ModifierDescriptor.Penalty);
                    Owner.Stats.SaveReflex?.AddModifierUnique(pen, Runtime, ModifierDescriptor.Penalty);
                    Owner.Stats.SaveWill?.AddModifierUnique(pen, Runtime, ModifierDescriptor.Penalty);
                    foreach (var sk in SphereEnhancement.AllSkills)
                        Owner.Stats.GetStat(sk)?.AddModifierUnique(pen, Runtime, ModifierDescriptor.Penalty);
                    break;
                }
                case SphereEnhancement.OptStaunchFort:
                    Owner.Stats.SaveFortitude?.AddModifierUnique(SphereEnhancement.GetStaunchBonus(Data.CasterLevel), Runtime, ModifierDescriptor.UntypedStackable);
                    break;
                case SphereEnhancement.OptStaunchRef:
                    Owner.Stats.SaveReflex?.AddModifierUnique(SphereEnhancement.GetStaunchBonus(Data.CasterLevel), Runtime, ModifierDescriptor.UntypedStackable);
                    break;
                case SphereEnhancement.OptStaunchWill:
                    Owner.Stats.SaveWill?.AddModifierUnique(SphereEnhancement.GetStaunchBonus(Data.CasterLevel), Runtime, ModifierDescriptor.UntypedStackable);
                    break;
                case SphereEnhancement.OptMoveFast:
                {
                    int step = SphereEnhancement.GetSpeedStep(Data.CasterLevel);
                    Owner.Stats.Speed.AddModifierUnique(step * 10, Runtime, ModifierDescriptor.Enhancement);
                    Owner.Stats.GetStat(StatType.SkillMobility)?.AddModifierUnique(step * 2, Runtime, ModifierDescriptor.Enhancement);
                    Owner.Stats.GetStat(StatType.SkillAthletics)?.AddModifierUnique(step * 2, Runtime, ModifierDescriptor.Enhancement);
                    break;
                }
                case SphereEnhancement.OptMoveSlow:
                {
                    var part = Owner.Ensure<UnitPartSphereMovementAlter>();
                    part.SlowCount++;
                    part.SlowCasterMsd = Math.Max(part.SlowCasterMsd, Data.CasterMsd);
                    Owner.Stats.Speed.UpdateValue();
                    break;
                }
                case SphereEnhancement.OptMentalInt:
                case SphereEnhancement.OptMentalWis:
                case SphereEnhancement.OptMentalCha:
                case SphereEnhancement.OptPhysStr:
                case SphereEnhancement.OptPhysDex:
                case SphereEnhancement.OptPhysCon:
                {
                    var st = SphereEnhancement.GetAbilityStatForEffect(Data.EffectId);
                    var modDesc = Data.Inherent ? ModifierDescriptor.UntypedStackable : ModifierDescriptor.Enhancement;
                    if (st != StatType.Unknown)
                    {
                        Owner.Stats.GetStat(st)?.AddModifierUnique(SphereEnhancement.GetAbilityScoreBonus(Data.CasterLevel), Runtime, modDesc);
                        if (Data.AutoVigor)
                            ApplyVigorToStat(st);
                    }
                    break;
                }
                case SphereEnhancement.OptVigorStr:
                case SphereEnhancement.OptVigorDex:
                case SphereEnhancement.OptVigorCon:
                case SphereEnhancement.OptVigorInt:
                case SphereEnhancement.OptVigorWis:
                case SphereEnhancement.OptVigorCha:
                {
                    var st = SphereEnhancement.GetAbilityStatForEffect(Data.EffectId);
                    if (st != StatType.Unknown)
                        ApplyVigorToStat(st);
                    break;
                }
                default:
                    if (SphereEnhancement.IsFocusEffect(Data.EffectId))
                    {
                        var st = SphereEnhancement.GetFocusSkillStat(Data.EffectId);
                        if (st != StatType.Unknown)
                            Owner.Stats.GetStat(st)?.AddModifierUnique(SphereEnhancement.GetFocusBonus(Data.CasterLevel), Runtime, ModifierDescriptor.Enhancement);
                    }
                    break;
            }
        }

        private void ApplyVigorToStat(StatType statType)
        {
            if (Owner?.Stats == null || statType == StatType.Unknown) return;
            int vigorVal = SphereEnhancement.GetSupplyVigorValue(Data.CasterLevel);
            if (vigorVal <= 0) return;

            var part = Owner.Ensure<UnitPartSphereSupplyVigor>();
            part.AddProtection(statType, vigorVal);
            Data.AppliedVigorStat = statType;
            Data.AppliedVigorValue = vigorVal;

            // Ignore up to vigorVal points of existing ability damage, drain, or penalties on the selected stat
            if (Owner.Stats.GetStat(statType) is ModifiableValueAttributeStat attr)
            {
                int negativeTotal = attr.Damage + attr.Drain;
                foreach (var mod in attr.Modifiers)
                {
                    if (mod != null && mod.ModValue < 0 && !ReferenceEquals(mod.Source, Fact))
                        negativeTotal += -mod.ModValue;
                }
                int restore = Math.Min(vigorVal, negativeTotal);
                if (restore > 0)
                    attr.AddModifierUnique(restore, Runtime, ModifierDescriptor.UntypedStackable);
            }
        }

        private void EnsureBuffFx()
        {
            if (Owner?.View == null || Owner.State.IsDead) return;
            var spec = SphereEnhancement.GetEffectFx(Data.EffectId);
            if (spec == null)
            {
                DestroyBuffFx();
                return;
            }

            if (!string.IsNullOrEmpty(spec.CustomVfxKey))
            {
                if (m_CustomBuffFxGo != null && m_CustomBuffFxKey == spec.CustomVfxKey)
                    return;
                DestroyBuffFx();
                m_CustomBuffFxGo = SphereEnhancement.SpawnCustomBuffVfx(spec.CustomVfxKey, Owner);
                if (m_CustomBuffFxGo != null)
                    m_CustomBuffFxKey = spec.CustomVfxKey;
                return;
            }

            var link = spec.BuffFx;
            if (link == null || string.IsNullOrEmpty(link.AssetId))
            {
                DestroyBuffFx();
                return;
            }
            if (m_BuffFxHandle != null && !m_BuffFxHandle.IsDestroyed && m_BuffFxAssetId == link.AssetId)
                return;

            DestroyBuffFx();
            try
            {
                var prefab = link.Load();
                if (prefab == null) return;
                var handle = FxHelper.SpawnFxOnUnit(prefab, Owner.View);
                if (handle != null)
                {
                    m_BuffFxHandle = handle;
                    m_BuffFxAssetId = link.AssetId;
                }
            }
            catch { }
        }

        private void DestroyBuffFx()
        {
            if (m_BuffFxHandle != null)
            {
                try { FxHelper.Destroy(m_BuffFxHandle); } catch { }
                m_BuffFxHandle = null;
            }
            m_BuffFxAssetId = null;

            if (m_CustomBuffFxGo != null)
            {
                try { UnityEngine.Object.Destroy(m_CustomBuffFxGo); } catch { }
                m_CustomBuffFxGo = null;
            }
            m_CustomBuffFxKey = null;
        }

        private void RemoveEffect(bool keepFxIfSame = false)
        {
            if (Owner == null) return;

            var desiredSpec = keepFxIfSame ? SphereEnhancement.GetEffectFx(Data.EffectId) : null;
            var desiredFxId = desiredSpec?.BuffFx?.AssetId;
            var desiredCustomKey = desiredSpec?.CustomVfxKey;
            bool sameNative = !string.IsNullOrEmpty(desiredFxId) && m_BuffFxAssetId == desiredFxId;
            bool sameCustom = !string.IsNullOrEmpty(desiredCustomKey) && m_CustomBuffFxKey == desiredCustomKey;
            if (!keepFxIfSame || (!sameNative && !sameCustom))
                DestroyBuffFx();

            if (Data.AppliedEnchantments != null && Data.AppliedEnchantments.Count > 0)
            {
                foreach (var e in Data.AppliedEnchantments)
                {
                    try { e?.Owner?.RemoveEnchantment(e); } catch { }
                }
                Data.AppliedEnchantments.Clear();
            }

            if (Data.AppliedEnchantment != null)
            {
                try
                {
                    Data.AppliedEnchantment.Owner?.RemoveEnchantment(Data.AppliedEnchantment);
                }
                catch { }
                Data.AppliedEnchantment = null;
                Data.EnchantedItem = null;
            }

            Owner.Stats?.Speed?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.AC?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Initiative?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.AttackOfOpportunityCount?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.AdditionalAttackBonus?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.SaveFortitude?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.SaveReflex?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.SaveWill?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Intelligence?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Wisdom?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Charisma?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Strength?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Dexterity?.RemoveModifiersFrom(Runtime);
            Owner.Stats?.Constitution?.RemoveModifiersFrom(Runtime);
            foreach (var sk in SphereEnhancement.AllSkills)
                Owner.Stats?.GetStat(sk)?.RemoveModifiersFrom(Runtime);

            if (Data.AddedAooBeforeInit)
            {
                Owner.State.RemoveCondition(UnitCondition.AttackOfOpportunityBeforeInitiative);
                Data.AddedAooBeforeInit = false;
            }

            if (Data.AppliedVigorStat != StatType.Unknown && Data.AppliedVigorValue > 0)
            {
                var vigorPart = Owner.Get<UnitPartSphereSupplyVigor>();
                vigorPart?.RemoveProtection(Data.AppliedVigorStat, Data.AppliedVigorValue);
                Data.AppliedVigorStat = StatType.Unknown;
                Data.AppliedVigorValue = 0;
            }

            var part = Owner?.Get<UnitPartSphereMovementAlter>();
            if (part != null && Data.EffectId == SphereEnhancement.OptMoveSlow && part.SlowCount > 0)
            {
                part.SlowCount--;
                if (part.SlowCount <= 0)
                {
                    part.SlowCount = 0;
                    part.SlowCasterMsd = 0;
                    part.LastCheckedTurnRound = -1;
                    part.FiveFootStepProvoked = false;
                }
                Owner.Stats?.Speed?.UpdateValue();
            }

            if (SphereEnhancement.IsNormalizeEffect(Data.EffectId))
            {
                var nPart = Owner?.Get<UnitPartSphereNormalize>();
                if (nPart != null)
                {
                    if ((Data.EffectId == SphereEnhancement.OptNormalizeAttack || Data.NormExtraAttack) && nPart.AttackCount > 0) nPart.AttackCount--;
                    if ((Data.EffectId == SphereEnhancement.OptNormalizeSave || Data.NormExtraSave) && nPart.SaveCount > 0) nPart.SaveCount--;
                    if ((Data.EffectId == SphereEnhancement.OptNormalizeSkill || Data.NormExtraSkill) && nPart.SkillCount > 0) nPart.SkillCount--;
                    if ((Data.EffectId == SphereEnhancement.OptNormalizeOther || Data.NormExtraOther) && nPart.OtherCount > 0) nPart.OtherCount--;
                }
            }

            if (Data.EffectId == SphereEnhancement.OptViciousAccuracy)
            {
                var vaPart = Owner?.Get<UnitPartSphereViciousAccuracy>();
                if (vaPart != null)
                {
                    if (Data.NaturalWeapon && vaPart.NaturalWeaponCount > 0) vaPart.NaturalWeaponCount--;
                    else if (!Data.NaturalWeapon && vaPart.PrimaryWeaponCount > 0) vaPart.PrimaryWeaponCount--;
                }
            }
        }

        private void ApplyWeaponEnchant(BlueprintWeaponEnchantment bpEnch, bool offHand)
        {
            if (Owner?.Body == null || Context == null || bpEnch == null) return;
            if (Data.AppliedEnchantments == null)
                Data.AppliedEnchantments = new List<ItemEnchantment>();

            if (Data.NaturalWeapon)
            {
                var targets = new List<ItemEntity>();
                // One natural weapon if present
                ItemEntityWeapon nat = null;
                if (Owner.Body.AdditionalLimbs != null)
                {
                    foreach (var limb in Owner.Body.AdditionalLimbs)
                    {
                        var lw = limb?.MaybeWeapon;
                        if (lw?.Blueprint != null && lw.Blueprint.IsNatural && !lw.Blueprint.IsUnarmed)
                        {
                            nat = lw;
                            break;
                        }
                    }
                }
                if (nat == null)
                {
                    var pw = Owner.Body.PrimaryHand?.MaybeWeapon;
                    if (pw?.Blueprint != null && pw.Blueprint.IsNatural && !pw.Blueprint.IsUnarmed)
                        nat = pw;
                }
                if (nat != null)
                    targets.Add(nat);

                // Unarmed strike
                var unarmed = Owner.Body.EmptyHandWeapon;
                if (unarmed != null && !targets.Contains(unarmed))
                    targets.Add(unarmed);

                foreach (var t in targets)
                {
                    var applied = t.AddEnchantment(bpEnch, Context, null);
                    if (applied != null)
                        Data.AppliedEnchantments.Add(applied);
                }
                if (Data.AppliedEnchantments.Count > 0)
                {
                    Data.EnchantedItem = targets[0];
                    Data.AppliedEnchantment = Data.AppliedEnchantments[0];
                }
                return;
            }

            var hand = offHand ? Owner.Body.SecondaryHand : Owner.Body.PrimaryHand;
            ItemEntity weapon = hand?.MaybeWeapon;
            if (weapon == null && hand?.MaybeShield?.WeaponComponent != null)
                weapon = hand.MaybeShield.WeaponComponent;
            if (weapon == null) return;

            Data.EnchantedItem = weapon;
            Data.AppliedEnchantment = weapon.AddEnchantment(bpEnch, Context, null);
            if (Data.AppliedEnchantment != null)
                Data.AppliedEnchantments.Add(Data.AppliedEnchantment);
        }

        private void ApplyEquipmentEnchant()
        {
            if (Owner?.Body == null || Context == null) return;
            int idx = Math.Max(0, Math.Min(5, Data.EquipBonus - 1));

            if (Data.EffectId == SphereEnhancement.OptEquipMain || Data.EffectId == SphereEnhancement.OptEquipOff)
            {
                var bpEnch = SphereEnhancement.WeaponEnchantments?[idx];
                if (bpEnch == null) return;
                ApplyWeaponEnchant(bpEnch, offHand: Data.EffectId == SphereEnhancement.OptEquipOff);
                return;
            }

            if (Data.NaturalArmor)
            {
                Owner.Stats.AC?.AddModifierUnique(Data.EquipBonus, Runtime, ModifierDescriptor.NaturalArmorEnhancement);
                return;
            }

            ItemEntityArmor armor = null;
            if (Data.EffectId == SphereEnhancement.OptEquipArmor)
                armor = Owner.Body.Armor?.MaybeArmor;
            else if (Data.EffectId == SphereEnhancement.OptEquipShield)
                armor = Owner.Body.SecondaryHand?.MaybeShield?.ArmorComponent;

            if (armor == null) return;
            var bpArmorEnch = SphereEnhancement.ArmorEnchantments?[idx];
            if (bpArmorEnch == null) return;
            Data.EnchantedItem = armor;
            Data.AppliedEnchantment = armor.AddEnchantment(bpArmorEnch, Context, null);
            if (Data.AppliedEnchantment != null)
                Data.AppliedEnchantments.Add(Data.AppliedEnchantment);
        }
    }

    [TypeId("b7a1c0034d9a4c1b8e21a00300000006")]
    public sealed class ContextActionSphereEnhance : ContextAction
    {
        public string FallbackEffectId = SphereEnhancement.OptEquipMain;

        public override string GetCaption() => "附魔魔域：结附";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            var primaryTarget = Target?.Unit;
            if (caster?.Descriptor == null || primaryTarget?.Descriptor == null) return;

            var recipe = SphereEnhancement.ResolveRecipe(caster.Descriptor, Context?.SourceAbility, FallbackEffectId);
            ExecuteEnhance(Context, caster, primaryTarget, recipe);
        }

        private static readonly ConditionalWeakTable<MechanicsContext, object> s_StartedConcentrationCasts =
            new ConditionalWeakTable<MechanicsContext, object>();

        internal static void ExecuteEnhance(MechanicsContext context, UnitEntityData caster, UnitEntityData primaryTarget, SphereAbilityRecipe recipe, bool isAdmixtureForcedSingle = false)
        {
            if (context == null || caster?.Descriptor == null || primaryTarget?.Descriptor == null || recipe == null) return;

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Enhancement);
            int dc = context.Params?.DC ?? SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Enhancement);
            int equipBonus = SphereEnhancement.GetEquipmentEnhancementBonus(caster.Descriptor, cl);
            int msd = SpheresRules.GetMSD(caster.Descriptor);

            string effect1 = recipe.GetSelection("Effect1", "");
            if (string.IsNullOrEmpty(effect1))
                effect1 = SphereEnhancement.OptEquipMain;
            string effect2 = recipe.GetSelection("Effect2", "");

            bool hasDeep = SphereEnhancement.DeepTalent != null && caster.Descriptor.HasFact(SphereEnhancement.DeepTalent);
            bool hasGreater = SphereEnhancement.GreaterTalent != null && caster.Descriptor.HasFact(SphereEnhancement.GreaterTalent);
            bool hasEquip = SphereEnhancement.IsEquipmentEffect(effect1) || (!string.IsNullOrEmpty(effect2) && SphereEnhancement.IsEquipmentEffect(effect2));

            bool isInherent = recipe.HasFlag("InherentSP")
                              && SphereEnhancement.InherentEnhancementTalent != null
                              && caster.Descriptor.HasFact(SphereEnhancement.InherentEnhancementTalent)
                              && cl >= 17
                              && (SphereEnhancement.IsAbilityScoreEffect(effect1) || (!string.IsNullOrEmpty(effect2) && SphereEnhancement.IsAbilityScoreEffect(effect2)));
            bool autoVigor = SphereEnhancement.SupplyVigorTalent != null && caster.Descriptor.HasFact(SphereEnhancement.SupplyVigorTalent);

            bool isDeepTwoRounds = !isInherent && hasDeep && recipe.HasFlag("DeepTwoRounds");
            bool isNoConc = !isInherent && !isDeepTwoRounds && recipe.HasFlag("NoConcentration");
            bool isConcentration = !isInherent && !isDeepTwoRounds && !isNoConc;

            TimeSpan? duration;
            if (isInherent)
            {
                int rounds = Math.Max(1, cl) * (context.HasMetamagic(Metamagic.Extend) ? 2 : 1);
                duration = TimeSpan.FromSeconds(rounds * 6);
            }
            else if (isDeepTwoRounds)
            {
                int rounds = context.HasMetamagic(Metamagic.Extend) ? 4 : 2;
                duration = TimeSpan.FromSeconds(rounds * 6);
            }
            else if (isNoConc)
            {
                double baseMinutes;
                if (hasEquip && hasGreater && hasDeep)
                    baseMinutes = Math.Max(1, cl) * 60.0;
                else if ((hasEquip && hasGreater) || hasDeep)
                    baseMinutes = Math.Max(1, cl) * 10.0;
                else
                    baseMinutes = Math.Max(1, cl);

                if (context.HasMetamagic(Metamagic.Extend))
                    baseMinutes *= 2.0;

                duration = TimeSpan.FromMinutes(baseMinutes);
            }
            else
            {
                duration = null; // Maintained via SphereConcentrationManager
            }

            if (isConcentration)
            {
                MechanicsContext castKey = context.SourceAbilityContext ?? context;
                if (!s_StartedConcentrationCasts.TryGetValue(castKey, out _))
                {
                    s_StartedConcentrationCasts.Add(castKey, new object());
                    int lingerSeconds = hasDeep ? 12 : 0;
                    string label = string.IsNullOrEmpty(effect2)
                        ? SphereEnhancement.EffectLabel(effect1)
                        : $"{SphereEnhancement.EffectLabel(effect1)} + {SphereEnhancement.EffectLabel(effect2)}";
                    SphereConcentrationManager.BeginConcentration(caster, context.SourceAbilityContext?.Ability, label, 0, null, lingerSeconds);
                }
            }

            var srcComp = context.SourceAbility?.GetComponent<SphereAbilityComponent>();
            bool isNativeMassSlot = srcComp != null && srcComp.SlotShapeId == "EnhanceMass";
            var targets = (isNativeMassSlot || isAdmixtureForcedSingle)
                ? new List<UnitEntityData> { primaryTarget }
                : GatherTargets(caster, primaryTarget, recipe.HasFlag("Mass"), recipe.HasFlag("MassEnemies"), context);
            foreach (var target in targets)
            {
                if (target?.Descriptor == null || target.Descriptor.State.IsDead) continue;

                if (target.IsEnemy(caster))
                {
                    var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, target));
                    if (sr.IsSpellResisted) continue;

                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Will, dc));
                    if (context.HasMetamagic(Metamagic.Persistent) && !save.Success)
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Will, dc) { PersistentSpell = true });
                    if (save.Success) continue;
                }

                bool natWeapon = recipe.HasFlag("NaturalWeapon");
                bool natArmor = recipe.HasFlag("NaturalArmor");
                bool raggedSp = recipe.HasFlag("RaggedEdgesSP");
                bool normAtk = recipe.HasFlag("NormExtraAttack");
                bool normSave = recipe.HasFlag("NormExtraSave");
                bool normSkill = recipe.HasFlag("NormExtraSkill");
                bool normOther = recipe.HasFlag("NormExtraOther");
                ApplySingleEffect(context, caster, target, effect1, isPrimarySlot: true, duration, cl, equipBonus, msd, isConcentration, natWeapon, natArmor, raggedSp, normAtk, normSave, normSkill, normOther, isInherent, autoVigor);
                SphereEnhancement.SpawnEffectCastFx(effect1, target);
                if (!string.IsNullOrEmpty(effect2) && effect2 != effect1)
                {
                    ApplySingleEffect(context, caster, target, effect2, isPrimarySlot: false, duration, cl, equipBonus, msd, isConcentration, natWeapon, natArmor, raggedSp, normAtk, normSave, normSkill, normOther, isInherent, autoVigor);
                    string fx1 = SphereEnhancement.GetEffectFx(effect1)?.CastFx?.AssetId;
                    string fx2 = SphereEnhancement.GetEffectFx(effect2)?.CastFx?.AssetId;
                    if (!string.IsNullOrEmpty(fx2) && fx2 != fx1)
                        SphereEnhancement.SpawnEffectCastFx(effect2, target);
                }
            }
        }

        private static void ApplySingleEffect(
            MechanicsContext context,
            UnitEntityData caster,
            UnitEntityData target,
            string effectId,
            bool isPrimarySlot,
            TimeSpan? duration,
            int cl,
            int equipBonus,
            int msd,
            bool registerToConcentration,
            bool naturalWeapon,
            bool naturalArmor,
            bool raggedEdgesEmpowered,
            bool normExtraAttack,
            bool normExtraSave,
            bool normExtraSkill,
            bool normExtraOther,
            bool inherent,
            bool autoVigor)
        {
            var buffBp = SphereEnhancement.IsDebuffEffect(effectId)
                ? SphereEnhancement.EnhanceBuffDebuff
                : (isPrimarySlot ? SphereEnhancement.EnhanceBuffPrimary : SphereEnhancement.EnhanceBuffSecondary);
            if (buffBp == null) return;

            var buff = target.Descriptor.AddBuff(buffBp, context, duration);
            if (buff == null) return;

            foreach (var c in buff.Components)
            {
                if (c is EntityFactComponent entityComp && entityComp.SourceBlueprintComponent is SphereEnhancementBuffComponent)
                {
                    var dataProp = entityComp.GetType().GetProperty("Data", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (dataProp?.GetValue(entityComp) is SphereEnhancementBuffData data)
                    {
                        data.EffectId = effectId;
                        data.CasterLevel = cl;
                        data.EquipBonus = equipBonus;
                        data.CasterMsd = msd;
                        data.NaturalWeapon = naturalWeapon;
                        data.NaturalArmor = naturalArmor;
                        data.RaggedEdgesEmpowered = raggedEdgesEmpowered;
                        data.NormExtraAttack = normExtraAttack;
                        data.NormExtraSave = normExtraSave;
                        data.NormExtraSkill = normExtraSkill;
                        data.NormExtraOther = normExtraOther;
                        data.Inherent = inherent;
                        data.AutoVigor = autoVigor;
                    }
                    entityComp.TurnOff();
                    entityComp.TurnOn();
                }
            }

            if (registerToConcentration)
                SphereConcentrationManager.RegisterBuff(caster, buff);
        }

        private static List<UnitEntityData> GatherTargets(UnitEntityData caster, UnitEntityData primaryTarget, bool isMass, bool targetEnemies, MechanicsContext context)
        {
            if (!isMass)
                return new List<UnitEntityData> { primaryTarget };

            var result = new List<UnitEntityData>();
            bool hasReach = context.HasMetamagic(Metamagic.Reach);
            var radiusFeet = SphereEnhancement.GetMassRadius(context.SourceAbility, hasReach, context.SourceAbilityContext?.Ability);
            float casterCorpulence = caster.View != null ? caster.View.Corpulence : 0f;
            float maxDist = radiusFeet.Meters + casterCorpulence;

            if (!targetEnemies)
                result.Add(caster);

            var units = Game.Instance?.State?.Units;
            if (units == null) return result;

            foreach (var u in units)
            {
                if (u == null || u == caster || u.Descriptor?.State?.IsDead != false) continue;
                if (targetEnemies)
                {
                    if (!u.IsEnemy(caster)) continue;
                }
                else
                {
                    if (!u.IsAlly(caster)) continue;
                }

                float targetCorpulence = u.View != null ? u.View.Corpulence : 0f;
                if (caster.DistanceTo(u) <= maxDist + targetCorpulence)
                    result.Add(u);
            }

            return result;
        }
    }

    internal sealed class EnhancementWorkbenchProvider : ISphereWorkbenchProvider
    {
        public string SphereId => SphereIds.Enhancement;
        public string DisplayName => "附魔魔域";

        public bool IsUnlocked(UnitDescriptor unit) => SpheresCore.HasEnhancementSphere(unit);

        public SphereAbilityRecipe CreateDefaultRecipe() => SphereEnhancement.CreateDefaultRecipe();

        public void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereEnhancement.NormalizeRecipe(unit, recipe);

        public IReadOnlyList<WorkbenchTemplateOption> GetTemplates(UnitDescriptor unit) =>
            new[]
            {
                new WorkbenchTemplateOption("Enhance", "结附（基础底板）", "近距标准动作结附，可通过下方子选项决定具体强化或削弱效果")
            };

        public IReadOnlyList<WorkbenchChoiceGroup> GetChoiceGroups(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var groups = new List<WorkbenchChoiceGroup>();

            var items1 = new List<WorkbenchOptionItem>();
            foreach (var eid in SphereEnhancement.AllEffectIds)
            {
                if (!SphereEnhancement.HasEffectUnlocked(unit, eid)) continue;
                string gk = SphereEnhancement.GetEffectGroup(eid);
                items1.Add(new WorkbenchOptionItem(
                    eid,
                    SphereEnhancement.EffectLabel(eid),
                    SphereEnhancement.EffectFullDescription(eid),
                    0,
                    gk,
                    SphereEnhancement.EffectGroupLabel(gk),
                    SphereEnhancement.EffectSubLabel(eid),
                    SphereEnhancement.GetEffectIcon(eid)));
            }
            groups.Add(new WorkbenchChoiceGroup("Effect1", "主结附效果", false, "", items1));

            if (SphereEnhancement.DualTalent != null && unit != null && unit.HasFact(SphereEnhancement.DualTalent))
            {
                string e1 = recipe?.GetSelection("Effect1", "") ?? "";
                if (!string.IsNullOrEmpty(e1))
                {
                    var items2 = new List<WorkbenchOptionItem>();
                    foreach (var eid in SphereEnhancement.AllEffectIds)
                    {
                        if (eid == e1 || !SphereEnhancement.HasEffectUnlocked(unit, eid)) continue;
                        if (!SphereEnhancement.IsSameEffectGroup(e1, eid)) continue;
                        string gk = SphereEnhancement.GetEffectGroup(eid);
                        items2.Add(new WorkbenchOptionItem(
                            eid,
                            SphereEnhancement.EffectLabel(eid),
                            SphereEnhancement.EffectFullDescription(eid),
                            1,
                            gk,
                            SphereEnhancement.EffectGroupLabel(gk),
                            SphereEnhancement.EffectSubLabel(eid),
                            SphereEnhancement.GetEffectIcon(eid)));
                    }
                    if (items2.Count > 0)
                        groups.Add(new WorkbenchChoiceGroup("Effect2", "双重附魔副效果 (+1 SP)", true, "无", items2));
                }
            }

            return groups;
        }

        public IReadOnlyList<WorkbenchOptionItem> GetToggleOptions(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var list = new List<WorkbenchOptionItem>
            {
                new WorkbenchOptionItem("NoConcentration", "免专注持续 (+1 SP)", "消耗 1 点魔力点免除专注，持续 1 分钟/CL（深度附魔或高等装备为 10 分钟/CL，兼具为 1 小时/CL）", 1)
            };

            if (SphereEnhancement.DeepTalent != null && unit != null && unit.HasFact(SphereEnhancement.DeepTalent))
            {
                list.Add(new WorkbenchOptionItem("DeepTwoRounds", "深度附魔：直接持续 2 轮 (+0 SP)",
                    "无需维持专注且不额外消耗魔力点，结附直接持续 2 轮（与「免专注持续」互斥）", 0));
            }

            if (SphereEnhancement.MassTalent != null && unit != null && unit.HasFact(SphereEnhancement.MassTalent))
            {
                list.Add(new WorkbenchOptionItem("Mass", "群体附魔 (+1 SP)",
                    "额外消耗 1 点魔力点，令结附变成以自身为中心的范围效果（范围为结附的施法距离，受法术及远等距离修正影响），默认仅对盟友（含自身）生效", 1));

                if (recipe != null && recipe.HasFlag("Mass"))
                {
                    list.Add(new WorkbenchOptionItem("MassEnemies", "群体附魔目标：仅限敌人 (+0 SP)",
                        "开启后仅对范围内所有敌方目标生效；关闭时仅对范围内所有盟友（含自身）生效", 0));
                }
            }

            string e1 = recipe?.GetSelection("Effect1", "") ?? "";
            string e2 = recipe?.GetSelection("Effect2", "") ?? "";
            bool hasNatural = SphereEnhancement.NaturalEnhancementTalent != null && unit != null && unit.HasFact(SphereEnhancement.NaturalEnhancementTalent);
            bool hasWeapon = SphereEnhancement.IsWeaponEffect(e1) || (!string.IsNullOrEmpty(e2) && SphereEnhancement.IsWeaponEffect(e2));
            bool hasArmor = SphereEnhancement.IsArmorEffect(e1) || (!string.IsNullOrEmpty(e2) && SphereEnhancement.IsArmorEffect(e2));
            if (hasNatural && hasWeapon)
            {
                list.Add(new WorkbenchOptionItem("NaturalWeapon", "肉体附魔：天然武器与徒手 (+0 SP)",
                    "开启后将武器类结附改为作用于目标的一种天然武器及其徒手攻击", 0));
            }
            if (hasNatural && hasArmor)
            {
                list.Add(new WorkbenchOptionItem("NaturalArmor", "肉体附魔：天生护甲 (+0 SP)",
                    "开启后将盔甲/盾牌强化改为给予目标等效的天生护甲增强加值（无天生护甲视为 +0）", 0));
            }

            if (e1 == SphereEnhancement.OptRaggedEdges || e2 == SphereEnhancement.OptRaggedEdges)
            {
                list.Add(new WorkbenchOptionItem("RaggedEdgesSP", "锋利边缘：强化出血 (+1 SP)",
                    "额外消耗 1 点魔力点，将出血伤害从 1/2 CL 提升为 1/CL", 1));
            }

            bool hasInherent = SphereEnhancement.InherentEnhancementTalent != null && unit != null
                               && unit.HasFact(SphereEnhancement.InherentEnhancementTalent)
                               && SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) >= 17;
            bool hasAbilityScore = SphereEnhancement.IsAbilityScoreEffect(e1) || (!string.IsNullOrEmpty(e2) && SphereEnhancement.IsAbilityScoreEffect(e2));
            if (hasInherent && hasAbilityScore)
            {
                list.Add(new WorkbenchOptionItem("InherentSP", "固有结附：无类型加值 (+1 SP)",
                    "额外消耗 1 点魔力点，使强化精神/强化肉体的属性加值变为无类型（可与增强加值叠加），但持续时间缩短至 1 轮/CL", 1));
            }

            if (SphereEnhancement.IsNormalizeEffect(e1) || (!string.IsNullOrEmpty(e2) && SphereEnhancement.IsNormalizeEffect(e2)))
            {
                int cl = unit != null ? SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) : 1;
                int maxChoices = SphereEnhancement.GetNormalizeMaxChoices(cl);
                if (maxChoices > 1)
                {
                    string[] normOpts =
                    {
                        SphereEnhancement.OptNormalizeAttack,
                        SphereEnhancement.OptNormalizeSave,
                        SphereEnhancement.OptNormalizeSkill,
                        SphereEnhancement.OptNormalizeOther
                    };
                    foreach (var nopt in normOpts)
                    {
                        if (e1 == nopt || e2 == nopt) continue;
                        string flag = SphereEnhancement.GetNormalizeFlagForEffect(nopt);
                        list.Add(new WorkbenchOptionItem(flag, $"常态化额外选择：{SphereEnhancement.EffectSubLabel(nopt)} (+0 SP)",
                            $"每 5 CL 可额外多选一项 d20 检定（当前最多共选 {maxChoices} 项）。", 0));
                    }
                }
            }

            return list;
        }

        public int CalculateCost(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereEnhancement.CalculateRecipeCost(unit, recipe);

        public bool IsFullRound(UnitDescriptor unit, SphereAbilityRecipe recipe) => false;

        public string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereEnhancement.DescribeRecipe(unit, recipe);

        public string GetSlotHintText(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            "能力定制槽位（先选主结附天赋与子选项；拥有双重附魔时可从同一结附再选副效果；点击已填入槽位移除）";

        public Sprite GetIcon(SphereAbilityRecipe recipe)
        {
            string e1 = recipe?.GetSelection("Effect1", "");
            return SphereEnhancement.GetEffectIcon(string.IsNullOrEmpty(e1) ? SphereEnhancement.OptEquipMain : e1);
        }

        public Sprite GetOptionIcon(string category, string valueId)
        {
            if (category == "Group:Effect1" || category == "Group:Effect2")
                return SphereEnhancement.GetEffectIcon(valueId);
            return null;
        }

        public int GetCustomSlotCount(string templateKey) => SphereEnhancement.CustomSlotsCount;

        public BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex) =>
            SphereEnhancement.GetCustomSlotBlueprint(templateKey, slotIndex);

        public void ExecuteRecipe(SphereAbilityRecipe recipe, MechanicsContext context, TargetWrapper target) =>
            ContextActionSphereEnhance.ExecuteEnhance(context, context?.MaybeCaster, target?.Unit, recipe);
    }
}
