// Spheres of Might (武域体系) core blueprint registration and Harmony hooks:
// - Martial Focus (武术聚焦) buff, foundation feature, Regain Focus action (once per round), and Take-13 save toggle
// - Battered (动摇) condition buff (-2 CMD, disables attacks of opportunity)
// - Combat Talent selection & Extra Combat Talent feat (no prerequisites per SoM rules)
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Rest;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class MightCore
    {
        internal const string ModuleName = "Spheres of Might: Core Foundation";

        internal static readonly BlueprintGuid FightDefensivelyFeatureGuid = BlueprintGuid.Parse("ca22afeb94442b64fb8536e7a9f7dc11");
        internal static readonly BlueprintGuid FightDefensivelyToggleGuid = BlueprintGuid.Parse("09d742e8b50b0214fb71acfc99cc00b3");
        internal static readonly BlueprintGuid FightDefensivelyBuffGuid = BlueprintGuid.Parse("6ffd93355fb3bcf4592a5d976b1d32a9");
        internal static readonly BlueprintGuid CombatExpertiseToggleGuid = BlueprintGuid.Parse("a75f33b4ff41fc846acbac75d1a88442");
        internal static readonly BlueprintGuid CombatExpertiseBuffGuid = BlueprintGuid.Parse("e81cd772a7311554090e413ea28ceea1");

        private const string MartialFocusDesc =
            "武术聚焦（Martial Focus）：具有武域训练、额外武域天赋专长或武域天赋获取进度的角色可以保持武术聚焦状态。\n" +
            "在战斗外休息 1 分钟或战斗中使用「全防御」标准动作可恢复该状态（每轮最多恢复 1 次）。\n" +
            "保持武术聚焦时，可在进行强韧或反射豁免前消耗聚焦，将该次豁免检定视作掷出了 13；也可消耗聚焦来强化特定的武域天赋与能力。\n" +
            "武术聚焦会持续至你消耗它、失去意识、睡眠或死亡为止。";

        private const string TotalDefenseDesc =
            "全防御（Total Defense）：以一个标准动作保持完全防卫姿势，并在 1 轮内令 AC 获得 +4 闪避加值。\n" +
            "你在全防御期间无法进行防御式战斗，无法从「寓守于攻」专长中获益，也无法发动借机攻击。\n" +
            "若你是一名域武者（拥有武术聚焦能力），执行全防御时还会顺带恢复你的武术聚焦状态（每轮最多恢复 1 次）。";

        private const string RegainFocusDesc =
            "以标准动作重新集中精神并恢复你的武术聚焦状态。你不能在一轮内通过任何方式多次恢复武术聚焦。";

        private const string Take13Desc =
            "开启后，当你保持武术聚焦且进行强韧或反射豁免时，若 d20 掷骰结果低于 13，则自动消耗武术聚焦并将该次掷骰结果视为 13。";

        private const string BatteredDesc =
            "动摇（Battered）：该生物在战技防御（CMD）上承受 -2 减值，且无法发动借机攻击。";

        internal static BlueprintFeature MartialFocusFeature { get; private set; }
        internal static BlueprintBuff MartialFocusBuff { get; private set; }
        internal static BlueprintAbility TotalDefenseAbility { get; private set; }
        internal static BlueprintBuff TotalDefenseBuff { get; private set; }
        internal static BlueprintAbility RegainFocusAbility { get; private set; }
        internal static BlueprintActivatableAbility Take13SaveToggle { get; private set; }
        internal static BlueprintBuff Take13SaveBuff { get; private set; }
        internal static BlueprintBuff BatteredBuff { get; private set; }
        internal static BlueprintFeatureSelection CombatTalentSelection { get; private set; }
        internal static BlueprintFeatureSelection ExtraCombatTalentSelection { get; private set; }

        internal static void Register(BlueprintsCache cache)
        {
            if (cache.Load(Id("MightMartialFocusFeature")) is BlueprintFeature existing)
            {
                MartialFocusFeature = existing;
                MartialFocusBuff = cache.Load(Id("MightMartialFocusBuff")) as BlueprintBuff;
                TotalDefenseAbility = cache.Load(Id("MightTotalDefenseAbility")) as BlueprintAbility;
                TotalDefenseBuff = cache.Load(Id("MightTotalDefenseBuff")) as BlueprintBuff;
                RegainFocusAbility = cache.Load(Id("MightRegainFocusAbility")) as BlueprintAbility;
                Take13SaveToggle = cache.Load(Id("MightTake13SaveToggle")) as BlueprintActivatableAbility;
                Take13SaveBuff = cache.Load(Id("MightTake13SaveBuff")) as BlueprintBuff;
                BatteredBuff = cache.Load(Id("MightBatteredBuff")) as BlueprintBuff;
                CombatTalentSelection = cache.Load(Id("MightCombatTalentSelection")) as BlueprintFeatureSelection;
                ExtraCombatTalentSelection = cache.Load(Id("MightExtraCombatTalentSelection")) as BlueprintFeatureSelection;
                AttachTotalDefenseToAllCharacters(cache);
                return;
            }

            var f = new PsychicAssets(cache);
            var focusIconDonor = cache.Load(BlueprintGuid.Parse("06964d468fde1dc4aa71a92ea04d930d")) as BlueprintUnitFact; // CombatCasting
            var defenseIconDonor = cache.Load(BlueprintGuid.Parse("4c44724ffa8844f4d9bedb5bb27d144a")) as BlueprintUnitFact; // CombatExpertiseFeature
            var fightDefToggle = cache.Load(FightDefensivelyToggleGuid) as BlueprintActivatableAbility; // FightDefensivelyToggleAbility

            // Standalone Total Defense buff & ability (available to all characters)
            TotalDefenseBuff = f.Buff("MightTotalDefenseBuff", "全防御", TotalDefenseDesc,
                new AddStatBonus
                {
                    name = "MightTotalDefenseACBonus",
                    Stat = StatType.AC,
                    Value = 4,
                    Descriptor = ModifierDescriptor.Dodge
                },
                new MightTotalDefenseBuffComponent { name = "MightTotalDefenseBuffComp" });
            TotalDefenseBuff.Stacking = StackingType.Replace;
            if (fightDefToggle?.Icon != null)
                Set(TotalDefenseBuff, "m_Icon", fightDefToggle.Icon);
            else if (defenseIconDonor?.Icon != null)
                Set(TotalDefenseBuff, "m_Icon", defenseIconDonor.Icon);

            TotalDefenseAbility = f.Ability(
                "MightTotalDefenseAbility",
                "全防御",
                TotalDefenseDesc,
                AbilityType.Extraordinary,
                UnitCommand.CommandType.Standard,
                AbilityRange.Personal,
                Run(
                    Apply(TotalDefenseBuff, 1, DurationRate.Rounds, toCaster: true, fromSpell: false),
                    new MightActionRegainFocus { name = "MightTotalDefenseRegainFocus" }));
            TotalDefenseAbility.CanTargetSelf = true;
            TotalDefenseAbility.CanTargetFriends = false;
            TotalDefenseAbility.CanTargetEnemies = false;
            TotalDefenseAbility.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            TotalDefenseAbility.EffectOnEnemy = AbilityEffectOnUnit.None;
            if (fightDefToggle?.Icon != null)
                Set(TotalDefenseAbility, "m_Icon", fightDefToggle.Icon);
            else if (defenseIconDonor?.Icon != null)
                Set(TotalDefenseAbility, "m_Icon", defenseIconDonor.Icon);

            // Martial Focus active indicator buff
            MartialFocusBuff = f.Buff("MightMartialFocusBuff", "武术聚焦", MartialFocusDesc,
                new MightMartialFocusBuffComponent { name = "MightMartialFocusBuffComp" });
            MartialFocusBuff.Stacking = StackingType.Replace;
            SetEnum(MartialFocusBuff, "m_Flags", "StayOnDeath");
            if (focusIconDonor?.Icon != null)
                Set(MartialFocusBuff, "m_Icon", focusIconDonor.Icon);

            // Legacy Regain Martial Focus ability blueprint (retained for reference; practitioners use Total Defense)
            RegainFocusAbility = f.Ability(
                "MightRegainFocusAbility",
                "重获武术聚焦",
                RegainFocusDesc,
                AbilityType.Extraordinary,
                UnitCommand.CommandType.Standard,
                AbilityRange.Personal,
                Run(new MightActionRegainFocus { name = "MightActionRegainFocus" }),
                new MightCanRegainFocusRestriction { name = "MightCanRegainFocus" });
            RegainFocusAbility.CanTargetSelf = true;
            RegainFocusAbility.CanTargetFriends = false;
            RegainFocusAbility.CanTargetEnemies = false;
            RegainFocusAbility.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            RegainFocusAbility.EffectOnEnemy = AbilityEffectOnUnit.None;
            if (focusIconDonor?.Icon != null)
                Set(RegainFocusAbility, "m_Icon", focusIconDonor.Icon);

            // Take-13 Fortitude / Reflex save toggle
            Take13SaveBuff = f.Buff("MightTake13SaveBuff", "消耗聚焦：豁免取 13", Take13Desc,
                new MightTake13SaveBuffComponent { name = "MightTake13SaveMarker" });
            Take13SaveBuff.Stacking = StackingType.Replace;
            SetEnum(Take13SaveBuff, "m_Flags", "HiddenInUi");

            Take13SaveToggle = f.Add(new BlueprintActivatableAbility
            {
                ActivationType = AbilityActivationType.Immediately,
                Group = ActivatableAbilityGroup.None,
                DeactivateImmediately = true,
                DoNotTurnOffOnRest = true,
                DeactivateIfCombatEnded = false
            }, "MightTake13SaveToggle", "消耗聚焦：豁免取 13", Take13Desc);
            Set(Take13SaveToggle, "m_Buff", Ref<BlueprintBuffReference>(Take13SaveBuff));
            if (fightDefToggle?.Icon != null)
                Set(Take13SaveToggle, "m_Icon", fightDefToggle.Icon);
            else if (defenseIconDonor?.Icon != null)
                Set(Take13SaveToggle, "m_Icon", defenseIconDonor.Icon);

            // Foundation feature granting Martial Focus system + Take-13 toggle
            MartialFocusFeature = f.Feature(
                "MightMartialFocusFeature",
                "武术聚焦",
                MartialFocusDesc,
                Facts(Take13SaveToggle),
                new MightFocusFoundationComponent { name = "MightFocusFoundation" });
            MartialFocusFeature.IsClassFeature = true;
            MartialFocusFeature.ReapplyOnLevelUp = true;
            if (focusIconDonor?.Icon != null)
                Set(MartialFocusFeature, "m_Icon", focusIconDonor.Icon);

            // SoM Battered (动摇) condition buff
            BatteredBuff = f.Buff("MightBatteredBuff", "动摇", BatteredDesc,
                new MightBatteredComponent { name = "MightBatteredComp" });
            BatteredBuff.Stacking = StackingType.Replace;
            if (defenseIconDonor?.Icon != null)
                Set(BatteredBuff, "m_Icon", defenseIconDonor.Icon);

            // Level-up Combat Talent Selection (used by future practitioner classes/archetypes)
            CombatTalentSelection = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 35,
                Obligatory = false,
                IsClassFeature = true,
                IgnorePrerequisites = false
            }, "MightCombatTalentSelection", "武域天赋",
                "选择一项新的武域基础能力或你满足先决条件的武域天赋。");

            // General / Combat Feat: Extra Combat Talent (NO prerequisite per SoM rules)
            ExtraCombatTalentSelection = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 20,
                Obligatory = false,
                IsClassFeature = false,
                IgnorePrerequisites = false,
                Groups = new[] { FeatureGroup.Feat, FeatureGroup.CombatFeat },
                ComponentsArray = new BlueprintComponent[]
                {
                    Facts(MartialFocusFeature)
                }
            }, "MightExtraCombatTalentSelection", "额外武域天赋",
                "你获得 1 项额外的武域天赋或新的武域基础能力（须满足该天赋的先决条件），并获得武术聚焦能力。此专长可多次选取。");

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            // Register ExtraCombatTalentSelection in BasicFeatsSelection and native CombatFeat selections
            var selectionIds = new[] { BlueprintRegistration.BasicFeatsId }
                .Concat(BlueprintRegistration.NativeCombatFeatSelectionIds)
                .Distinct();
            var featRef = Ref<BlueprintFeatureReference>(ExtraCombatTalentSelection);
            foreach (var selId in selectionIds)
            {
                if (cache.Load(BlueprintGuid.Parse(selId)) is BlueprintFeatureSelection sel)
                {
                    var all = (BlueprintFeatureReference[])Get(sel, "m_AllFeatures") ?? Array.Empty<BlueprintFeatureReference>();
                    if (!all.Any(r => r != null && r.Guid == featRef.Guid))
                        Set(sel, "m_AllFeatures", all.Concat(new[] { featRef }).ToArray());
                    var own = (BlueprintFeatureReference[])Get(sel, "m_Features") ?? Array.Empty<BlueprintFeatureReference>();
                    if (!own.Any(r => r != null && r.Guid == featRef.Guid))
                        Set(sel, "m_Features", own.Concat(new[] { featRef }).ToArray());
                }
            }

            AttachTotalDefenseToAllCharacters(cache);
        }

        private static void AttachTotalDefenseToAllCharacters(BlueprintsCache cache)
        {
            if (TotalDefenseAbility == null) return;
            if (!(cache.Load(FightDefensivelyFeatureGuid) is BlueprintFeature fightDef)) return;
            var addFacts = fightDef.GetComponent<AddFacts>();
            if (addFacts == null) return;
            var tdRef = Ref<BlueprintUnitFactReference>(TotalDefenseAbility);
            var existing = (BlueprintUnitFactReference[])Get(addFacts, "m_Facts") ?? Array.Empty<BlueprintUnitFactReference>();
            if (!existing.Any(r => r != null && r.Guid == tdRef.Guid))
                Set(addFacts, "m_Facts", existing.Concat(new[] { tdRef }).ToArray());
        }

        internal static void SyncTalentSelections()
        {
            var refs = MightTalentRegistry.AllTalents()
                .Select(t => t.GetFeature?.Invoke())
                .Where(bp => bp != null)
                .GroupBy(bp => bp.AssetGuid)
                .Select(g => Ref<BlueprintFeatureReference>(g.First()))
                .ToArray();

            if (CombatTalentSelection != null)
            {
                Set(CombatTalentSelection, "m_AllFeatures", refs);
                Set(CombatTalentSelection, "m_Features", refs);
            }
            if (ExtraCombatTalentSelection != null)
            {
                Set(ExtraCombatTalentSelection, "m_AllFeatures", refs);
                Set(ExtraCombatTalentSelection, "m_Features", refs);
            }
        }

        // ---------- Harmony hooks ----------

        [HarmonyPatch(typeof(RestController), nameof(RestController.ApplyRest), new[] { typeof(UnitDescriptor) })]
        private static class MightRestFocusPatch
        {
            private static void Postfix(UnitDescriptor __0)
            {
                if (__0?.Unit == null || !MightRules.IsPractitioner(__0)) return;
                MightRules.GrantMartialFocus(__0.Unit, checkRoundLimit: false);
            }
        }

        /// <summary>
        /// When the unit has Martial Focus and the Take-13 toggle active,
        /// automatically expend Martial Focus on a Fortitude or Reflex save whose d20 roll is below 13.
        /// </summary>
        [HarmonyPatch(typeof(RuleRollDice), nameof(RuleRollDice.OnTrigger))]
        private static class MightTake13SavePatch
        {
            private static readonly FieldInfo ResultField = AccessTools.Field(typeof(RuleRollDice), "m_Result");
            private static readonly FieldInfo ResultOverrideField = AccessTools.Field(typeof(RuleRollDice), "ResultOverride");

            private static void Postfix(RuleRollDice __instance, RulebookEventContext context)
            {
                if (Take13SaveBuff == null || !(__instance is RuleRollD20 d20) || d20.IsFake) return;
                var unit = d20.Initiator;
                if (unit == null) return;
                if (!unit.HasFact(Take13SaveBuff)) return;
                if (!MightRules.HasMartialFocus(unit)) return;

                if (!(context?.PreviousEvent is RuleSavingThrow save)) return;
                if (save.Initiator != unit) return;
                if (save.Type != SavingThrowType.Fortitude && save.Type != SavingThrowType.Reflex) return;

                if (ResultOverrideField?.GetValue(d20) is int?)
                {
                    var ov = (int?)ResultOverrideField.GetValue(d20);
                    if (ov.HasValue) return;
                }

                if (d20.Result < 13 && MightRules.ExpendMartialFocus(unit))
                {
                    ResultField?.SetValue(d20, 13);
                }
            }
        }

        /// <summary>
        /// Prevents turning on Fighting Defensively or Combat Expertise while Total Defense is active.
        /// </summary>
        [HarmonyPatch(typeof(ActivatableAbility), "OnDidTurnOn")]
        private static class MightTotalDefenseToggleBlockPatch
        {
            private static void Postfix(ActivatableAbility __instance)
            {
                if (TotalDefenseBuff == null || __instance?.Blueprint == null || __instance.Owner?.Unit == null) return;
                var guid = __instance.Blueprint.AssetGuid;
                if (guid != FightDefensivelyToggleGuid && guid != CombatExpertiseToggleGuid) return;
                if (!__instance.Owner.Unit.HasFact(TotalDefenseBuff)) return;

                __instance.IsOn = false;
                __instance.Stop();
            }
        }
    }

    public sealed class MightActionRegainFocus : ContextAction
    {
        public override string GetCaption() => "Regain Martial Focus";

        public override void RunAction()
        {
            var unit = Context?.MaybeCaster;
            if (unit?.Descriptor == null) return;
            if (!MightRules.IsPractitioner(unit.Descriptor)) return;
            MightRules.GrantMartialFocus(unit, checkRoundLimit: true);
        }
    }

    [AllowedOn(typeof(BlueprintAbility), false)]
    [TypeId("b7a2c0014d9a4c1b8e21a00100000008")]
    public sealed class MightCanRegainFocusRestriction : BlueprintComponent, IAbilityCasterRestriction
    {
        public bool IsCasterRestrictionPassed(UnitEntityData caster)
            => caster != null && MightRules.CanRegainFocusThisRound(caster);

        public string GetAbilityCasterRestrictionUIText()
            => "当前已持有武术聚焦，或本轮已恢复过武术聚焦";
    }
}
