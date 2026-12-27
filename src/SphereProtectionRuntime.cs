// Protection Sphere (守护魔域) — runtime components, buffs, rules hooks, ContextAction, and Workbench provider.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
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
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.Visual.Particles;
using Newtonsoft.Json;
using UnityEngine;

namespace CallOfTheWild.Wrath.Prototype
{
    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a1c0054d9a4c1b8e21a00500000001")]
    public sealed class ProtectionBaseSpellSyncComponent : UnitFactComponentDelegate
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();

        protected override void OnDeactivate()
        {
            if (Owner?.Descriptor == null || SpheresCore.SpheresSpellbook == null || SphereProtection.AegisParent == null)
                return;
            var sb = Owner.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb != null && sb.IsKnown(SphereProtection.AegisParent))
                sb.RemoveSpell(SphereProtection.AegisParent);
        }

        private void Sync()
        {
            if (Owner?.Descriptor == null || SphereProtection.AegisParent == null) return;
            foreach (var ab in Owner.Abilities.Enumerable.Where(a => a.Blueprint == SphereProtection.AegisParent).ToArray())
                Owner.RemoveFact(ab);
            if (SpheresCore.SpheresSpellbook != null)
                SpheresRules.EnsureSpheresSpellbook(Owner.Descriptor);
        }
    }

    [TypeId("b7a1c0054d9a4c1b8e21a00500000002")]
    public sealed class SpheresProtectionResourceLogic : AbilityResourceLogic
    {
        public string FallbackTemplateKey = SphereProtection.TemplateDeflection;

        public override int CalculateCost(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit?.Unit == null) return 1;
            var recipe = SphereProtection.ResolveRecipe(unit, ability.Blueprint, FallbackTemplateKey);
            return SphereProtection.CalculateRecipeCost(unit, recipe) + SpheresRules.GetMetamagicExtraSpCost(ability);
        }

        public override bool IsAbilityRestrictionPassed(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return false;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part == null || !part.TraditionLocked) return false;
            return SpheresRules.HasEnoughSP(unit, SphereIds.Protection, CalculateCost(ability));
        }

        public override void Spend(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return;
            SpheresRules.SpendSP(unit, SphereIds.Protection, CalculateCost(ability));
        }
    }

    [TypeId("b7a1c0054d9a4c1b8e21a00500000003")]
    public sealed class ProtectionOptionVisibility : BlueprintComponent, IAbilityVisibilityProvider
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

    // ---------- Unified Aegis Buff Component ----------

    [Serializable]
    public sealed class SphereAegisBuffData
    {
        [JsonProperty] public int CasterLevel = 1;
        [JsonProperty] public int AblatingRate;
        [JsonProperty] public bool LastRollUsedAblating;
    }

    [TypeId("b7a1c0054d9a4c1b8e21a00500000004")]
    public sealed class SphereAegisBuffComponent : UnitBuffComponentDelegate<SphereAegisBuffData>,
        ITargetRulebookHandler<RuleAttackRoll>,
        ITargetRulebookHandler<RuleCalculateAC>,
        IInitiatorRulebookHandler<RuleSavingThrow>,
        ITargetRulebookHandler<RuleDealDamage>
    {
        public string TemplateKey = SphereProtection.TemplateDeflection;
        public string EnergyType = "";

        private static readonly BlueprintGuid IncorporealFeatureGuid = BlueprintGuid.Parse("c4a7f98d743bc784c9d4cf21050e957d");

        internal void Configure(int casterLevel)
        {
            RemoveStatMods();
            Data.CasterLevel = Math.Max(1, casterLevel);
            Data.AblatingRate = TemplateKey == SphereProtection.TemplateAblating
                ? SphereProtection.GetAblatingRate(Data.CasterLevel)
                : 0;
            Data.LastRollUsedAblating = false;
            ApplyStatMods();
        }

        private void ApplyStatMods()
        {
            if (Owner?.Stats?.AC == null) return;
            switch (TemplateKey)
            {
                case SphereProtection.TemplateDeflection:
                    Owner.Stats.AC.AddModifier(SphereProtection.GetDeflectionBonus(Data.CasterLevel), Fact, ModifierDescriptor.Deflection);
                    break;
                case SphereProtection.TemplateArmoredArmor:
                    Owner.Stats.AC.AddModifier(SphereProtection.GetArmoredArmorBonus(Data.CasterLevel), Fact, ModifierDescriptor.Armor);
                    break;
                case SphereProtection.TemplateArmoredShield:
                    Owner.Stats.AC.AddModifier(SphereProtection.GetArmoredShieldBonus(Data.CasterLevel), Fact, ModifierDescriptor.Shield);
                    break;
            }
        }

        private void RemoveStatMods()
        {
            if (Owner?.Stats?.AC == null) return;
            foreach (var m in Owner.Stats.AC.Modifiers.Where(m => ReferenceEquals(m.Source, Fact)).ToArray())
                Owner.Stats.AC.RemoveModifier(m);
        }

        protected override void OnTurnOn() => ApplyStatMods();
        protected override void OnDeactivate() => RemoveStatMods();

        // ---------- Ablating: miss chance & 5% decay ----------

        public void OnEventAboutToTrigger(RuleAttackRoll evt)
        {
            Data.LastRollUsedAblating = false;
            if (TemplateKey != SphereProtection.TemplateAblating || evt == null || Owner == null) return;
            if (Data.AblatingRate <= 0 || evt.IgnoreConcealment) return;

            var concealment = UnitPartConcealment.Calculate(evt.Initiator, Owner, attack: true);
            int concealChance = concealment == Concealment.Total ? 50 : concealment == Concealment.Partial ? 20 : 0;
            if (Data.AblatingRate > concealChance && Data.AblatingRate > evt.MissChanceValue)
            {
                evt.SetMissChance(Data.AblatingRate);
                Data.LastRollUsedAblating = true;
            }
        }

        public void OnEventDidTrigger(RuleAttackRoll evt)
        {
            if (TemplateKey != SphereProtection.TemplateAblating || !Data.LastRollUsedAblating || evt == null) return;
            Data.LastRollUsedAblating = false;

            // Only decay if this attack actually missed due to our Ablating miss chance
            if (!evt.IsHit && evt.MissChanceRoll != null && evt.MissChanceValue == Data.AblatingRate && (int)evt.MissChanceRoll <= evt.MissChanceValue)
            {
                Data.AblatingRate -= 5;
                if (Data.AblatingRate <= 0)
                    Buff?.Remove();
            }
        }

        // ---------- Armored Magic: apply Armor/Shield bonus against incorporeal attacks ----------

        public void OnEventAboutToTrigger(RuleCalculateAC evt)
        {
            if (evt == null || Owner == null) return;
            if (TemplateKey != SphereProtection.TemplateArmoredArmor && TemplateKey != SphereProtection.TemplateArmoredShield)
                return;
            if (!evt.AttackType.IsTouch()) return;
            if (!IsIncorporeal(evt.Initiator)) return;

            int bonus = TemplateKey == SphereProtection.TemplateArmoredArmor
                ? SphereProtection.GetArmoredArmorBonus(Data.CasterLevel)
                : SphereProtection.GetArmoredShieldBonus(Data.CasterLevel);
            evt.AddModifier(bonus, Fact, ModifierDescriptor.UntypedStackable);
        }

        public void OnEventDidTrigger(RuleCalculateAC evt) { }

        private static bool IsIncorporeal(UnitEntityData unit)
        {
            if (unit?.Descriptor == null) return false;
            var feat = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(IncorporealFeatureGuid);
            return feat != null && unit.Descriptor.HasFact(feat);
        }

        // ---------- Breathless / Deathless: saving throw morale bonuses ----------

        private static bool IsDeathlessContext(MechanicsContext ctx, UnitEntityData target)
        {
            if (ctx == null) return false;
            if (ctx.SpellSchool == SpellSchool.Necromancy) return true;
            var desc = ctx.SpellDescriptor;
            if ((desc & (SpellDescriptor.Death | SpellDescriptor.ChannelNegativeHarm)) != 0) return true;
            if ((desc & (SpellDescriptor.ChannelPositiveHarm | SpellDescriptor.Cure)) != 0)
            {
                var caster = ctx.MaybeCaster;
                if (caster != null && target != null && caster.IsEnemy(target))
                    return true;
            }
            return false;
        }

        public void OnEventAboutToTrigger(RuleSavingThrow evt)
        {
            if (evt == null) return;
            var ctx = evt.Reason?.Context;
            if (ctx == null) return;

            if (TemplateKey == SphereProtection.TemplateBreathless)
            {
                if ((ctx.SpellDescriptor & (SpellDescriptor.Poison | SpellDescriptor.Disease)) != 0)
                    evt.AddModifier(4, Fact, ModifierDescriptor.Morale);
            }
            else if (TemplateKey == SphereProtection.TemplateDeathless)
            {
                if (IsDeathlessContext(ctx, Owner))
                    evt.AddModifier(4, Fact, ModifierDescriptor.Morale);
            }
        }

        public void OnEventDidTrigger(RuleSavingThrow evt) { }

        // ---------- Energy Resistance & Deathless Will-save-when-no-save ----------

        public void OnEventAboutToTrigger(RuleDealDamage evt)
        {
            if (evt?.DamageBundle == null || Owner == null) return;

            if (TemplateKey == SphereProtection.TemplateResistEnergy)
            {
                var energyType = SphereProtection.ToDamageEnergyType(EnergyType);
                int resist = SphereProtection.GetEnergyResistanceValue(Data.CasterLevel);
                foreach (var ed in evt.DamageBundle.OfType<EnergyDamage>())
                {
                    if (ed.EnergyType == energyType && !ed.IgnoreReduction)
                        ed.SetReductionBecauseResistance(resist, Fact);
                }
            }
            else if (TemplateKey == SphereProtection.TemplateDeathless)
            {
                var ctx = evt.Reason?.Context;
                if (ctx == null || !IsDeathlessContext(ctx, Owner)) return;
                // Only grant a Will save if the effect didn't already allow one
                if (ctx.SavingThrow != null) return;

                int dc = 10;
                try
                {
                    dc = ctx.Params?.DC ?? 0;
                    if (dc <= 0 && evt.Initiator?.Descriptor != null)
                    {
                        int hd = evt.Initiator.Descriptor.Progression?.CharacterLevel ?? 1;
                        int bestMental = Math.Max(evt.Initiator.Stats.Intelligence.Bonus,
                            Math.Max(evt.Initiator.Stats.Wisdom.Bonus, evt.Initiator.Stats.Charisma.Bonus));
                        dc = 10 + hd / 2 + Math.Max(0, bestMental);
                    }
                }
                catch { }

                var willSave = new RuleSavingThrow(Owner, SavingThrowType.Will, dc) { Reason = evt.Reason };
                Rulebook.Trigger(willSave);
                if (willSave.IsPassed)
                {
                    foreach (var d in evt.DamageBundle)
                        d.AddDecline(new DamageDecline(DamageDeclineType.Total, Fact));
                }
            }
        }

        public void OnEventDidTrigger(RuleDealDamage evt) { }
    }

    // ---------- Context Action ----------

    [TypeId("b7a1c0054d9a4c1b8e21a00500000005")]
    public sealed class ContextActionSphereProtect : ContextAction
    {
        public string FallbackTemplateKey = SphereProtection.TemplateDeflection;

        public override string GetCaption() => "守护魔域：护符";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            var target = Target?.Unit;
            if (caster?.Descriptor == null || target?.Descriptor == null) return;

            var recipe = SphereProtection.ResolveRecipe(caster.Descriptor, Context?.SourceAbility, FallbackTemplateKey);
            ExecuteProtect(Context, caster, target, recipe);
        }

        internal static void ExecuteProtect(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || target?.Descriptor == null || recipe == null) return;

            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Protection));
            bool instant = recipe.HasFlag("InstantGuard") && SphereProtection.HasInstantGuard(caster.Descriptor);
            bool mass = recipe.HasFlag("MassAegis") && SphereProtection.HasMassAegis(caster.Descriptor);

            TimeSpan duration = instant
                ? TimeSpan.FromSeconds(6.0)                     // 1 round
                : mass
                    ? TimeSpan.FromSeconds(cl * 600.0)          // 10 min/CL
                    : TimeSpan.FromSeconds(cl * 3600.0);        // 1 hour/CL

            BlueprintBuff buffBp = ResolveBuff(recipe);
            if (buffBp == null) return;

            if (mass && Game.Instance?.State?.Units != null)
            {
                float radiusMeters = SphereProtection.GetAegisRangeFeet(caster.Descriptor).Feet().Meters;
                foreach (var u in Game.Instance.State.Units.ToArray())
                {
                    if (u == null || !u.IsInGame || u.Descriptor?.State == null || u.Descriptor.State.IsDead) continue;
                    if (!u.IsAlly(caster)) continue;
                    float corpulence = u.View != null ? u.View.Corpulence : 0f;
                    if ((u.Position - caster.Position).magnitude > radiusMeters + corpulence) continue;
                    ApplySingleAegis(context, caster, u, buffBp, cl, duration, recipe.TemplateKey);
                }
            }
            else
            {
                ApplySingleAegis(context, caster, target, buffBp, cl, duration, recipe.TemplateKey);
            }
        }

        private static BlueprintBuff ResolveBuff(SphereAbilityRecipe recipe)
        {
            switch (recipe.TemplateKey)
            {
                case SphereProtection.TemplateAblating: return SphereProtection.AblatingBuff;
                case SphereProtection.TemplateArmoredArmor: return SphereProtection.ArmoredArmorBuff;
                case SphereProtection.TemplateArmoredShield: return SphereProtection.ArmoredShieldBuff;
                case SphereProtection.TemplateBreathless: return SphereProtection.BreathlessBuff;
                case SphereProtection.TemplateDeathless: return SphereProtection.DeathlessBuff;
                case SphereProtection.TemplateResistEnergy:
                    string et = recipe.GetSelection("EnergyType", SphereProtection.EnergyFire);
                    return SphereProtection.EnergyResistBuffs.TryGetValue(et, out var rb) ? rb : null;
                case SphereProtection.TemplateDeflection:
                default: return SphereProtection.DeflectionBuff;
            }
        }

        private static void ApplySingleAegis(
            MechanicsContext context,
            UnitEntityData caster,
            UnitEntityData target,
            BlueprintBuff buffBp,
            int cl,
            TimeSpan duration,
            string templateKey)
        {
            // Spell resistance check for aegis
            var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, target));
            if (sr.IsSpellResisted) return;

            // Unwilling targets get a Will save to negate
            if (!target.IsAlly(caster))
            {
                int dc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Protection);
                var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Will, dc));
                if (save.IsPassed) return;
            }

            var buff = target.AddBuff(buffBp, context, duration);
            SphereRuntime.WithComponent<SphereAegisBuffComponent>(buff, comp => comp.Configure(cl));

            // Spawn one-shot cast FX on target
            string fxId = SphereProtection.GetAegisFxAssetId(templateKey);
            if (!string.IsNullOrEmpty(fxId) && target.View != null)
            {
                var link = new Kingmaker.ResourceLinks.PrefabLink { AssetId = fxId };
                var prefab = link.Load();
                if (prefab != null)
                    FxHelper.SpawnFxOnUnit(prefab, target.View);
            }
        }
    }

    // ---------- Workbench Provider ----------

    internal sealed class ProtectionWorkbenchProvider : ISphereWorkbenchProvider
    {
        public string SphereId => SphereIds.Protection;
        public string DisplayName => "守护魔域";

        public bool IsUnlocked(UnitDescriptor unit) => SpheresCore.HasProtectionSphere(unit);

        public SphereAbilityRecipe CreateDefaultRecipe() => SphereProtection.CreateDefaultRecipe();

        public void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereProtection.NormalizeRecipe(unit, recipe);

        public IReadOnlyList<WorkbenchTemplateOption> GetTemplates(UnitDescriptor unit)
        {
            var list = new List<WorkbenchTemplateOption>
            {
                new WorkbenchTemplateOption(SphereProtection.TemplateDeflection, "偏转", "赋予目标 +1 偏斜 AC（每 5 CL 再 +1）。")
            };
            if (SphereProtection.HasAblating(unit))
                list.Add(new WorkbenchTemplateOption(SphereProtection.TemplateAblating, "侵蚀", "20%+5%/3CL（上限 50%）失手率，每次因本护符失手降低 5%。"));
            if (SphereProtection.HasArmoredMagic(unit))
            {
                list.Add(new WorkbenchTemplateOption(SphereProtection.TemplateArmoredArmor, "装甲魔法（盔甲）", "+3+CL/5 盔甲 AC，对虚体生物攻击有效。"));
                list.Add(new WorkbenchTemplateOption(SphereProtection.TemplateArmoredShield, "装甲魔法（盾牌）", "+1+CL/5 盾牌 AC，对虚体生物攻击有效。"));
            }
            if (SphereProtection.HasBreathless(unit))
                list.Add(new WorkbenchTemplateOption(SphereProtection.TemplateBreathless, "屏息", "毒病豁免 +4 士气加值，并如同维生气泡般免疫需呼吸的效果。"));
            if (SphereProtection.HasDeathless(unit))
                list.Add(new WorkbenchTemplateOption(SphereProtection.TemplateDeathless, "防死", "死灵/死亡/负能量/有害治疗豁免 +4 士气加值；对无豁免效果给予意志豁免。"));
            if (SphereProtection.HasEnergyResistance(unit))
                list.Add(new WorkbenchTemplateOption(SphereProtection.TemplateResistEnergy, "能量抗力", "赋予酸/冷/电/火/音之一 10+CL 点能量抗力。"));
            return list;
        }

        public IReadOnlyList<WorkbenchChoiceGroup> GetChoiceGroups(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var groups = new List<WorkbenchChoiceGroup>();
            if (recipe?.TemplateKey == SphereProtection.TemplateResistEnergy)
            {
                var items = new List<WorkbenchOptionItem>();
                foreach (var e in SphereProtection.AllEnergyTypes)
                {
                    items.Add(new WorkbenchOptionItem(e, SphereProtection.EnergyLabel(e),
                        $"赋予目标对{SphereProtection.EnergyLabel(e)}伤害的 10 + 施法者等级点能量抗力。"));
                }
                groups.Add(new WorkbenchChoiceGroup("EnergyType", "能量类型", false, "", items));
            }
            return groups;
        }

        public IReadOnlyList<WorkbenchOptionItem> GetToggleOptions(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var list = new List<WorkbenchOptionItem>();
            if (SphereProtection.HasInstantGuard(unit))
                list.Add(new WorkbenchOptionItem("InstantGuard", "迅捷护卫 (+0 SP)", "以迅捷动作施加护符，持续时间缩短为 1 轮。", 0));
            if (SphereProtection.HasMassAegis(unit))
                list.Add(new WorkbenchOptionItem("MassAegis", "群体护符 (+1 SP)", "对自身周围射程范围内的所有盟友施加同一道护符，持续时间缩短为 10 分钟/CL。", 1));
            return list;
        }

        public int CalculateCost(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereProtection.CalculateRecipeCost(unit, recipe);

        public bool IsFullRound(UnitDescriptor unit, SphereAbilityRecipe recipe) => false;

        public string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereProtection.DescribeRecipe(unit, recipe);

        public string GetSlotHintText(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            "护符定制槽位（选择护符效果、能量类型与开关后登录至法术书）";

        public Sprite GetIcon(SphereAbilityRecipe recipe) =>
            SphereProtection.GetTemplateIcon(recipe?.TemplateKey);

        public Sprite GetOptionIcon(string category, string valueId) => null;

        public int GetCustomSlotCount(string templateKey) => SphereProtection.CustomSlotsCount;

        public BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex) =>
            SphereProtection.GetCustomSlotBlueprint(templateKey, slotIndex);

        public void ExecuteRecipe(SphereAbilityRecipe recipe, MechanicsContext context, TargetWrapper target) =>
            ContextActionSphereProtect.ExecuteProtect(context, context?.MaybeCaster, target?.Unit, recipe);
    }
}
