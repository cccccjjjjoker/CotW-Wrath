// Spheres of Power: Destruction Sphere (破坏魔域) & initial talents + custom spellbook slots.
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
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.Controllers.Projectiles;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.ResourceLinks;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UI.Common;
using Kingmaker.UI.UnitSettings;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.View;
using Kingmaker.Visual;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using Kingmaker.Visual.HitSystem;
using Kingmaker.Visual.Particles;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using Kingmaker.Visual.Trails;
using TurnBased.Controllers;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereDestruction
    {
        // ---------- Runtime helpers & Harmony patches ----------

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Range), MethodType.Getter)]
        private static class DestructionRangePatch
        {
            private static void Postfix(AbilityData __instance, ref AbilityRange __result)
            {
                if (__instance?.Blueprint?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                if (__instance.Blueprint == BlastTouch || __instance.Blueprint == BlastEnergyAura || __instance.Blueprint == BlastEnergySatellite || __instance.Blueprint == BlastEnergyStrike) return;
                var comp = __instance.Blueprint.GetComponent<SphereAbilityComponent>();
                if (comp.IsCustomRegisteredSlot && (comp.SlotShapeId == "Touch" || comp.SlotShapeId == "EnergyAura" || comp.SlotShapeId == "EnergySatellite" || comp.SlotShapeId == "EnergyStrike")) return;
                var unit = __instance.Caster;
                if (unit == null || ExtendedRangeTalent == null) return;
                var fact = unit.GetFact(ExtendedRangeTalent);
                int steps = fact?.GetRank() ?? 0;
                if (steps <= 0) return;
                for (int i = 0; i < steps; i++)
                {
                    if (__result == AbilityRange.Close) __result = AbilityRange.Medium;
                    else if (__result == AbilityRange.Medium) __result = AbilityRange.Long;
                }
            }
        }

        [HarmonyPatch(typeof(MechanicActionBarSlotSpell), nameof(MechanicActionBarSlotSpell.GetConvertedAbilityData))]
        private static class DestructionSpellSlotConversionPatch
        {
            private static void Postfix(MechanicActionBarSlotSpell __instance, ref SlotConversion __result)
            {
                var spell = __instance?.Spell;
                var bp = spell?.Blueprint;
                if (bp == null) return;
                if (bp != BlastParent
                    && bp != SphereEnhancement.EnhanceParent
                    && bp != SphereCreation.CreateParent
                    && bp != SphereProtection.AegisParent)
                    return;
                var visible = spell.GetConversions().Where(a => a.IsVisible()).ToList();
                __result = new SlotConversion(visible);
            }
        }

        [HarmonyPatch(typeof(AbilityTargetsAround), nameof(AbilityTargetsAround.AoERadius), MethodType.Getter)]
        private static class ExplosiveOrbRadiusPatch
        {
            private static void Postfix(AbilityTargetsAround __instance, ref Feet __result)
            {
                var ownerBp = __instance?.OwnerBlueprint as BlueprintAbility;
                if (ownerBp == null) return;
                var comp = ownerBp.GetComponent<SphereAbilityComponent>();
                if (ownerBp != BlastOrb && !(comp != null && comp.IsCustomRegisteredSlot && comp.SlotShapeId == "ExplosiveOrb"))
                    return;

                var prop = Kingmaker.Game.Instance?.SelectionCharacter?.SelectedUnit;
                var caster = prop != null ? prop.Value.Value : null;
                if (caster?.Descriptor != null)
                {
                    var preset = ResolvePreset(caster.Descriptor, ownerBp);
                    if (preset?.ExpandOrb == true)
                    {
                        int cl = SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
                        __result = new Feet(10 + 5 * cl);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(AbilityTargetsAround), nameof(AbilityTargetsAround.Select))]
        private static class ExplosiveOrbSelectTargetsPatch
        {
            private static bool Prefix(AbilityTargetsAround __instance, AbilityExecutionContext context, TargetWrapper anchor, ref IEnumerable<TargetWrapper> __result)
            {
                var ownerBp = (__instance?.OwnerBlueprint as BlueprintAbility) ?? context?.AbilityBlueprint;
                if (ownerBp == null) return true;
                var comp = ownerBp.GetComponent<SphereAbilityComponent>();
                if (ownerBp != BlastOrb && !(comp != null && comp.IsCustomRegisteredSlot && comp.SlotShapeId == "ExplosiveOrb"))
                    return true;

                var caster = context?.MaybeCaster;
                if (caster?.Descriptor == null) return true;
                var preset = ResolvePreset(caster.Descriptor, ownerBp);
                if (preset?.ExpandOrb != true) return true;

                int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
                var radius = new Feet(10 + 5 * cl);
                var center = anchor.IsUnit ? anchor.Unit.EyePosition : anchor.Point;
                IEnumerable<UnitEntityData> source = Kingmaker.Designers.GameHelper.GetTargetsAround(center, radius, checkLOS: true, includeDead: false);

                if (context.HasMetamagic(Metamagic.Selective))
                    source = source.Where(caster.IsEnemy);

                __result = source.Select(u => new TargetWrapper(u)).ToList();
                return false;
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.SpellDescriptor), MethodType.Getter)]
        private static class DestructionAbilitySpellDescriptorPatch
        {
            private static void Postfix(AbilityData __instance, ref SpellDescriptor __result)
            {
                if (__instance?.Caster == null || __instance.Blueprint == null) return;
                if (__instance.Blueprint.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                __result |= GetBlastSpellDescriptor(__instance.Caster, __instance.Blueprint);
            }
        }

        [HarmonyPatch(typeof(AbilityExecutionContext), MethodType.Constructor,
            new[] { typeof(AbilityData), typeof(AbilityParams), typeof(TargetWrapper), typeof(RulebookEventContext), typeof(UnitEntityData) })]
        private static class DestructionExecutionContextDescriptorPatch
        {
            private static void Postfix(AbilityExecutionContext __instance, AbilityData ability)
            {
                if (__instance == null || ability?.Blueprint == null) return;
                if (ability.Blueprint.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                var desc = ability.SpellDescriptor;
                if (desc != SpellDescriptor.None)
                    __instance.AddSpellDescriptor(desc);
            }
        }

        [HarmonyPatch(typeof(IncreaseSpellDescriptorDC), nameof(IncreaseSpellDescriptorDC.OnEventAboutToTrigger))]
        private static class DestructionIncreaseDescriptorDCPatch
        {
            private static void Postfix(IncreaseSpellDescriptorDC __instance, Kingmaker.RuleSystem.Rules.Abilities.RuleCalculateAbilityParams evt)
            {
                if (__instance == null || evt?.AbilityData?.Blueprint == null) return;
                if (__instance.SpellsOnly && evt.Spellbook == null) return;
                if (evt.AbilityData.Blueprint.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                if (evt.Spell.GetComponent<SpellDescriptorComponent>() != null) return;

                var desc = evt.AbilityData.SpellDescriptor;
                if (evt.Initiator != null)
                    desc = UnitPartChangeSpellElementalDamage.ReplaceSpellDescriptorIfCan(evt.Initiator, desc);
                if (desc.HasAnyFlag(__instance.Descriptor))
                    evt.AddBonusDC(__instance.BonusDC, __instance.ModifierDescriptor);
            }
        }

        [HarmonyPatch(typeof(IncreaseSpellDescriptorCasterLevel), nameof(IncreaseSpellDescriptorCasterLevel.OnEventAboutToTrigger))]
        private static class DestructionIncreaseDescriptorCLPatch
        {
            private static void Postfix(IncreaseSpellDescriptorCasterLevel __instance, Kingmaker.RuleSystem.Rules.Abilities.RuleCalculateAbilityParams evt)
            {
                if (__instance == null || evt?.AbilityData?.Blueprint == null) return;
                if (__instance.SpellsOnly && evt.Spellbook == null) return;
                if (evt.AbilityData.Blueprint.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                if (evt.Spell.GetComponent<SpellDescriptorComponent>() != null) return;

                var desc = evt.AbilityData.SpellDescriptor;
                if (evt.Initiator != null)
                    desc = UnitPartChangeSpellElementalDamage.ReplaceSpellDescriptorIfCan(evt.Initiator, desc);
                if (desc.HasAnyFlag(__instance.Descriptor))
                    evt.AddBonusCasterLevel(__instance.BonusCasterLevel, __instance.ModifierDescriptor);
            }
        }

        [HarmonyPatch]
        private static class DestructionAddContextCLBonusPatch
        {
            private static Type s_TargetType;
            private static FieldInfo s_SpellsOnlyField;
            private static FieldInfo s_DescriptorField;
            private static FieldInfo s_BonusCLField;
            private static FieldInfo s_ModifierDescriptorField;
            private static MethodInfo s_ContextGetter;

            [HarmonyPrepare]
            private static bool Prepare()
            {
                s_TargetType = AccessTools.TypeByName("TabletopTweaks.Core.NewComponents.AddContextCasterLevelBonus");
                if (s_TargetType == null) return false;
                s_SpellsOnlyField = AccessTools.Field(s_TargetType, "SpellsOnly");
                s_DescriptorField = AccessTools.Field(s_TargetType, "Descriptor");
                s_BonusCLField = AccessTools.Field(s_TargetType, "BonusCasterLevel");
                s_ModifierDescriptorField = AccessTools.Field(s_TargetType, "ModifierDescriptor");
                s_ContextGetter = AccessTools.PropertyGetter(typeof(UnitFactComponentDelegate), "Context");
                return s_SpellsOnlyField != null && s_DescriptorField != null && s_BonusCLField != null && s_ModifierDescriptorField != null;
            }

            [HarmonyTargetMethod]
            private static MethodBase TargetMethod() => AccessTools.Method(s_TargetType, "OnEventAboutToTrigger", new[] { typeof(Kingmaker.RuleSystem.Rules.Abilities.RuleCalculateAbilityParams) });

            private static void Postfix(object __instance, Kingmaker.RuleSystem.Rules.Abilities.RuleCalculateAbilityParams evt)
            {
                if (__instance == null || evt?.AbilityData?.Blueprint == null) return;
                bool spellsOnly = (bool)s_SpellsOnlyField.GetValue(__instance);
                if (spellsOnly && evt.Spellbook == null) return;
                if (evt.AbilityData.Blueprint.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                if (evt.Spell.GetComponent<SpellDescriptorComponent>() != null) return;

                var desc = evt.AbilityData.SpellDescriptor;
                if (evt.Initiator != null)
                    desc = UnitPartChangeSpellElementalDamage.ReplaceSpellDescriptorIfCan(evt.Initiator, desc);

                var targetWrapper = (SpellDescriptorWrapper)s_DescriptorField.GetValue(__instance);
                if (desc.HasAnyFlag(targetWrapper.Value))
                {
                    var bonusVal = s_BonusCLField.GetValue(__instance) as ContextValue;
                    var modDesc = (ModifierDescriptor)s_ModifierDescriptorField.GetValue(__instance);
                    var ctx = s_ContextGetter?.Invoke(__instance, null) as MechanicsContext;
                    int bonus = bonusVal != null ? bonusVal.Calculate(ctx) : 0;
                    if (bonus != 0)
                        evt.AddBonusCasterLevel(bonus, modDesc);
                }
            }
        }

        private const string DruidClassGuid = "610d836f3a3a9ed42a4349b62f002e96";
        private const string ConstructTypeGuid = "fd389783027d63343b4a5634bd81645f";

        internal static bool IsElectricBlastContext(MechanicsContext ctx, UnitEntityData caster)
        {
            if (ctx?.SourceAbility == null || caster?.Descriptor == null) return false;
            if (ctx.SourceAbility.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return false;
            if (ElectricBlastTalent == null || !caster.Descriptor.HasFact(ElectricBlastTalent)) return false;

            var recipe = ResolveRecipe(caster.Descriptor, ctx.SourceAbility);
            if (recipe == null) return false;
            string t1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            if (t1 == "Electricity") return true;
            if (AdmixtureTalent != null && caster.Descriptor.HasFact(AdmixtureTalent))
            {
                string t2 = recipe.GetSelection("BlastType2", "");
                if (!string.IsNullOrEmpty(t2) && t2 != t1 && t2 == "Electricity")
                    return true;
            }
            return false;
        }

        internal static bool IsTargetMetalOrWearingMetalArmor(UnitEntityData target)
        {
            if (target == null) return false;

            var armor = target.Body?.Armor?.MaybeArmor;
            if (armor?.Blueprint != null)
            {
                foreach (var rest in armor.Blueprint.GetComponents<Kingmaker.Blueprints.Items.Components.EquipmentRestrictionClass>())
                {
                    if (rest.Not && rest.Class != null && rest.Class.AssetGuid.ToString() == DruidClassGuid)
                        return true;
                }
                if (armor.Blueprint.ProficiencyGroup == Kingmaker.Blueprints.Items.Armors.ArmorProficiencyGroup.Heavy)
                    return true;
            }

            var bpName = target.Blueprint?.name ?? "";
            var raceName = target.Descriptor?.Progression?.Race?.name ?? "";
            bool isConstruct = false;
            var constructBp = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(BlueprintGuid.Parse(ConstructTypeGuid));
            if (constructBp != null && target.Descriptor != null && target.Descriptor.HasFact(constructBp))
                isConstruct = true;

            if (isConstruct)
            {
                if (ContainsMetalCreatureKeyword(bpName) || ContainsMetalCreatureKeyword(raceName))
                    return true;
            }

            return false;
        }

        private static bool ContainsMetalCreatureKeyword(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("IronGolem", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("GolemIron", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("AdamantineGolem", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("GolemAdamantine", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("MithralGolem", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("GolemMithral", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Clockwork", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Automaton", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Inevitable", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Kolyarut", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Marut", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Zelekhut", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [HarmonyPatch(typeof(RuleCalculateAC), nameof(RuleCalculateAC.OnTrigger))]
        private static class ElectricBlastACPenaltyPatch
        {
            private static void Prefix(RuleCalculateAC __instance)
            {
                if (__instance?.Initiator == null || __instance.Target == null) return;
                if (!(Rulebook.CurrentContext?.PreviousEvent is RuleAttackRoll atk)) return;
                var ctx = atk.Reason?.Context;
                if (!IsElectricBlastContext(ctx, __instance.Initiator)) return;
                if (!IsTargetMetalOrWearingMetalArmor(__instance.Target)) return;

                var fact = __instance.Initiator.GetFact(ElectricBlastTalent);
                if (fact != null)
                    __instance.AddModifier(-3, fact, ModifierDescriptor.UntypedStackable);
            }
        }

        [HarmonyPatch(typeof(RuleSavingThrow), nameof(RuleSavingThrow.OnTrigger))]
        private static class ElectricBlastSavePenaltyPatch
        {
            private static void Prefix(RuleSavingThrow __instance)
            {
                if (__instance?.Initiator == null) return;
                var ctx = __instance.Reason?.Context;
                var caster = ctx?.MaybeCaster;
                if (caster == null || __instance.Initiator == caster) return;
                if (!IsElectricBlastContext(ctx, caster)) return;
                if (!IsTargetMetalOrWearingMetalArmor(__instance.Initiator)) return;

                var stat = __instance.Initiator.Stats?.GetStat(RuleSavingThrow.GetStatFromSavingThrow(__instance.Type));
                var fact = caster.GetFact(ElectricBlastTalent);
                if (stat != null && fact != null)
                    __instance.AddTemporaryModifier(stat.AddModifier(-3, fact, ModifierDescriptor.UntypedStackable));
            }
        }

        internal sealed class ChainBlastState
        {
            public bool LastTargetDamaged;
        }

        internal static readonly ConditionalWeakTable<MechanicsContext, ChainBlastState> ChainStates =
            new ConditionalWeakTable<MechanicsContext, ChainBlastState>();

        internal static readonly ConditionalWeakTable<BaseDamage, object> CraftedBlastDamages =
            new ConditionalWeakTable<BaseDamage, object>();

        [ThreadStatic]
        private static bool s_InCraftedBlastDamage;

        [ThreadStatic]
        internal static bool s_InMinimizedBlastDamage;

        [HarmonyPatch(typeof(RuleCalculateDamage), "CalculateDamageValue")]
        private static class CraftedBlastCalculateDamageValuePatch
        {
            private static void Prefix(BaseDamage damage, out bool __state)
            {
                __state = s_InCraftedBlastDamage;
                if (damage != null && CraftedBlastDamages.TryGetValue(damage, out _))
                    s_InCraftedBlastDamage = true;
            }

            private static void Finalizer(bool __state)
            {
                s_InCraftedBlastDamage = __state;
            }
        }

        [HarmonyPatch(typeof(RuleCalculateDamage), "Roll")]
        private static class CraftedBlastRollPatch
        {
            private static bool Prefix(DiceFormula damageFormula, int unitsCount, DamageCalculationType calculationType, ref int __result)
            {
                if (!s_InCraftedBlastDamage && !s_InMinimizedBlastDamage) return true;
                if (damageFormula == DiceFormula.Zero || damageFormula.Dice == DiceType.Zero || damageFormula.Rolls <= 0 || unitsCount <= 0)
                {
                    __result = 0;
                    return false;
                }
                if (s_InMinimizedBlastDamage)
                {
                    int minDie = s_InCraftedBlastDamage ? 3 : 1;
                    __result = damageFormula.Rolls * unitsCount * minDie;
                    return false;
                }
                if (calculationType == DamageCalculationType.Maximized)
                    return true;

                int totalDice = damageFormula.Rolls * unitsCount;
                int sum = 0;
                for (int i = 0; i < totalDice; i++)
                {
                    int die = calculationType == DamageCalculationType.Minimized
                        ? 1
                        : RulebookEvent.Dice.D(new DiceFormula(1, damageFormula.Dice));
                    if (die <= 2) die = 3;
                    sum += die;
                }
                __result = sum;
                return false;
            }
        }

        // ---------- Runtime FX / Projectile Tinting by Damage Type (Option B) ----------

        private sealed class BoxedColor
        {
            public Color Value;
        }

        private sealed class TintedFxState
        {
            public (ParticleSystem Ps, ParticleSystem.MinMaxGradient StartColor, bool ColorOverLifetimeEnabled, ParticleSystem.MinMaxGradient ColorOverLifetime)[] Particles;
            public (LineRenderer Lr, Gradient ColorGradient)[] LineRenderers;
            public (RayView Ray, Gradient OriginGradient)[] RayViews;
            public (TrailRenderer Trail, Gradient ColorGradient)[] TrailRenderers;
            public (CompositeTrailRenderer Trail, Color MultiplyColor, Gradient ColorOverLifetime, Gradient ColorOverLength)[] CompositeTrails;
            public (Light Light, Color Color)[] Lights;
            public (Material Mat, int PropId, Color OrigColor)[] MaterialColors;
        }

        private sealed class ScaledFxState
        {
            public Vector3 OriginalLocalScale;
            public (ParticleSystem Ps, ParticleSystemScalingMode Mode, ParticleSystemSimulationSpace SimSpace, float StartSpeedMultiplier)[] ParticleModes;
            public (CompositeTrailRenderer Trail, float Width)[] TrailWidths;
            public (Light Light, float Range)[] LightRanges;
        }

        private static float s_NativeConeBaseMeters = 15.Feet().Meters;
        private static float s_NativeLineBaseMeters = 120.Feet().Meters;

        [ThreadStatic]
        private static Color? s_ActiveBlastTint;

        [ThreadStatic]
        private static float? s_ActiveBlastScale;

        private static readonly ConditionalWeakTable<Projectile, BoxedColor> s_ProjectileTints =
            new ConditionalWeakTable<Projectile, BoxedColor>();

        private static readonly Dictionary<int, TintedFxState> s_TintedFxStates =
            new Dictionary<int, TintedFxState>();

        private static readonly Dictionary<int, ScaledFxState> s_ScaledFxStates =
            new Dictionary<int, ScaledFxState>();

        private static readonly int[] s_ColorPropIds =
        {
            Shader.PropertyToID("_TintColor"),
            Shader.PropertyToID("_BaseColor"),
            Shader.PropertyToID("_Color"),
            Shader.PropertyToID("_EmissionColor"),
            Shader.PropertyToID("_RimColor")
        };

        private static readonly FieldInfo RayViewOriginGradientField =
            AccessTools.Field(typeof(RayView), "m_ColorGradientOrigin");

        private static Color GetSingleTypeTint(string typeId)
        {
            switch (typeId)
            {
                case "Acid":
                case "Alkali":
                case "Adhesive":
                case "Corrosive":
                    return new Color(0.28f, 0.92f, 0.22f, 1f);
                case "Cold":
                case "Drenching":
                case "Freezing":
                    return new Color(0.32f, 0.78f, 1.00f, 1f);
                case "Electricity":
                case "Attracting":
                    return new Color(0.25f, 0.62f, 1.00f, 1f);
                case "Fire":
                case "Blistering":
                case "Searing":
                case "Sweltering":
                    return new Color(1.00f, 0.36f, 0.12f, 1f);
                case "Force":
                    return new Color(0.76f, 0.34f, 1.00f, 1f);
                case "Blinding":
                case "Incandescent":
                case "Radiant":
                    return new Color(1.00f, 0.94f, 0.62f, 1f);
                case "Invigorating":
                    return new Color(1.00f, 0.88f, 0.45f, 1f);
                case "Gloom":
                case "Nether":
                case "Tenebrous":
                    return new Color(0.42f, 0.20f, 0.58f, 1f);
                case "Gore":
                    return new Color(0.78f, 0.14f, 0.14f, 1f);
                case "Shock":
                    return new Color(0.35f, 0.72f, 1.00f, 1f);
                case "Shrapnel":
                case "Stone":
                    return new Color(0.68f, 0.62f, 0.52f, 1f);
                default: return new Color(0.95f, 0.72f, 0.34f, 1f);
            }
        }

        internal static Color GetBlastTintColor(SphereAbilityRecipe recipe)
        {
            string t1 = recipe?.GetSelection("BlastType1", "Bludgeoning") ?? "Bludgeoning";
            string t2 = recipe?.GetSelection("BlastType2", "") ?? "";
            Color c1 = GetSingleTypeTint(t1);
            if (!string.IsNullOrEmpty(t2) && t2 != t1)
                return Color.Lerp(c1, GetSingleTypeTint(t2), 0.35f);
            return c1;
        }

        private static Color TintColorPreserveAlpha(Color orig, Color tint)
        {
            float lum = Mathf.Clamp(orig.maxColorComponent, 0.35f, 1f);
            return new Color(tint.r * lum, tint.g * lum, tint.b * lum, orig.a);
        }

        private static Gradient CloneGradient(Gradient src)
        {
            if (src == null) return null;
            var g = new Gradient { mode = src.mode };
            g.SetKeys(src.colorKeys.ToArray(), src.alphaKeys.ToArray());
            return g;
        }

        private static Gradient TintGradient(Gradient src, Color tint)
        {
            if (src == null) return null;
            var g = new Gradient { mode = src.mode };
            var ck = src.colorKeys.ToArray();
            for (int i = 0; i < ck.Length; i++)
                ck[i].color = TintColorPreserveAlpha(ck[i].color, tint);
            g.SetKeys(ck, src.alphaKeys.ToArray());
            return g;
        }

        private static ParticleSystem.MinMaxGradient TintMinMaxGradient(ParticleSystem.MinMaxGradient src, Color tint)
        {
            switch (src.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(TintColorPreserveAlpha(src.color, tint));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(
                        TintColorPreserveAlpha(src.colorMin, tint),
                        TintColorPreserveAlpha(src.colorMax, tint));
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(TintGradient(src.gradient, tint));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(
                        TintGradient(src.gradientMin, tint),
                        TintGradient(src.gradientMax, tint));
                default:
                    return src;
            }
        }

        private static ParticleSystem.MinMaxGradient CloneMinMaxGradient(ParticleSystem.MinMaxGradient src)
        {
            switch (src.mode)
            {
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(CloneGradient(src.gradient));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(
                        CloneGradient(src.gradientMin),
                        CloneGradient(src.gradientMax));
                default:
                    return src;
            }
        }

        internal static void ApplyFxTint(GameObject root, Color tint)
        {
            if (root == null) return;
            int id = root.GetInstanceID();
            if (!s_TintedFxStates.TryGetValue(id, out var state))
            {
                var particles = root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                var lrs = root.GetComponentsInChildren<LineRenderer>(includeInactive: true);
                var rays = root.GetComponentsInChildren<RayView>(includeInactive: true);
                var trails = root.GetComponentsInChildren<TrailRenderer>(includeInactive: true);
                var compTrails = root.GetComponentsInChildren<CompositeTrailRenderer>(includeInactive: true);
                var lights = root.GetComponentsInChildren<Light>(includeInactive: true);
                var renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
                var matColors = new List<(Material Mat, int PropId, Color OrigColor)>();
                var seenMats = new HashSet<int>();
                foreach (var rend in renderers)
                {
                    if (rend == null) continue;
                    var mats = rend.materials;
                    if (mats == null) continue;
                    foreach (var mat in mats)
                    {
                        if (mat == null || !seenMats.Add(mat.GetInstanceID())) continue;
                        foreach (int propId in s_ColorPropIds)
                        {
                            if (mat.HasProperty(propId))
                                matColors.Add((mat, propId, mat.GetColor(propId)));
                        }
                    }
                }

                state = new TintedFxState
                {
                    Particles = particles.Select(ps =>
                    {
                        var col = ps.colorOverLifetime;
                        return (ps, CloneMinMaxGradient(ps.main.startColor), col.enabled, CloneMinMaxGradient(col.color));
                    }).ToArray(),
                    LineRenderers = lrs.Select(lr => (lr, CloneGradient(lr.colorGradient))).ToArray(),
                    RayViews = rays.Select(r =>
                    {
                        var orig = RayViewOriginGradientField?.GetValue(r) as Gradient;
                        return (r, CloneGradient(orig));
                    }).ToArray(),
                    TrailRenderers = trails.Select(tr => (tr, CloneGradient(tr.colorGradient))).ToArray(),
                    CompositeTrails = compTrails.Select(ct =>
                        (ct, ct.MultiplyColor, CloneGradient(ct.ColorOverLifetime), CloneGradient(ct.ColorOverLength))).ToArray(),
                    Lights = lights.Select(l => (l, l.color)).ToArray(),
                    MaterialColors = matColors.ToArray()
                };
                s_TintedFxStates[id] = state;
            }

            foreach (var entry in state.Particles)
            {
                if (entry.Ps == null) continue;
                var main = entry.Ps.main;
                main.startColor = TintMinMaxGradient(entry.StartColor, tint);
                var col = entry.Ps.colorOverLifetime;
                if (entry.ColorOverLifetimeEnabled)
                    col.color = TintMinMaxGradient(entry.ColorOverLifetime, tint);
                entry.Ps.Clear(withChildren: false);
                entry.Ps.Simulate(0f, withChildren: false, restart: true);
                entry.Ps.Play(withChildren: false);
            }

            foreach (var entry in state.LineRenderers)
            {
                if (entry.Lr != null && entry.ColorGradient != null)
                    entry.Lr.colorGradient = TintGradient(entry.ColorGradient, tint);
            }

            if (RayViewOriginGradientField != null)
            {
                foreach (var entry in state.RayViews)
                {
                    if (entry.Ray != null && entry.OriginGradient != null)
                        RayViewOriginGradientField.SetValue(entry.Ray, TintGradient(entry.OriginGradient, tint));
                }
            }

            foreach (var entry in state.TrailRenderers)
            {
                if (entry.Trail != null && entry.ColorGradient != null)
                    entry.Trail.colorGradient = TintGradient(entry.ColorGradient, tint);
            }

            foreach (var entry in state.CompositeTrails)
            {
                if (entry.Trail == null) continue;
                entry.Trail.MultiplyColor = new Color(1f, 1f, 1f, entry.MultiplyColor.a);
                if (entry.ColorOverLifetime != null)
                    entry.Trail.ColorOverLifetime = TintGradient(entry.ColorOverLifetime, tint);
                if (entry.ColorOverLength != null)
                    entry.Trail.ColorOverLength = TintGradient(entry.ColorOverLength, tint);
            }

            foreach (var entry in state.Lights)
            {
                if (entry.Light != null)
                    entry.Light.color = tint;
            }

            if (state.MaterialColors != null)
            {
                foreach (var entry in state.MaterialColors)
                {
                    if (entry.Mat != null)
                        entry.Mat.SetColor(entry.PropId, TintColorPreserveAlpha(entry.OrigColor, tint));
                }
            }
        }

        internal static void ApplyFxScale(GameObject root, float scale)
        {
            if (root == null || Mathf.Abs(scale - 1f) <= 0.01f) return;
            // RayView already stretches its LineRenderer between SourcePoint and TargetPoint (exact Length.Meters).
            if (root.GetComponentInChildren<RayView>(includeInactive: true) != null) return;
            int id = root.GetInstanceID();
            if (!s_ScaledFxStates.TryGetValue(id, out var state))
            {
                var particles = root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                var trails = root.GetComponentsInChildren<CompositeTrailRenderer>(includeInactive: true);
                var lights = root.GetComponentsInChildren<Light>(includeInactive: true);
                state = new ScaledFxState
                {
                    OriginalLocalScale = root.transform.localScale,
                    ParticleModes = particles.Select(ps =>
                    {
                        var m = ps.main;
                        return (ps, m.scalingMode, m.simulationSpace, m.startSpeedMultiplier);
                    }).ToArray(),
                    TrailWidths = trails.Select(tr => (tr, tr.Width)).ToArray(),
                    LightRanges = lights.Select(l => (l, l.range)).ToArray()
                };
                s_ScaledFxStates[id] = state;
            }

            root.transform.localScale = state.OriginalLocalScale * scale;

            foreach (var entry in state.ParticleModes)
            {
                if (entry.Ps == null) continue;
                var main = entry.Ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                if (entry.SimSpace == ParticleSystemSimulationSpace.World)
                    main.startSpeedMultiplier = entry.StartSpeedMultiplier * scale;
                entry.Ps.Clear(withChildren: false);
                entry.Ps.Simulate(0f, withChildren: false, restart: true);
                entry.Ps.Play(withChildren: false);
            }

            foreach (var entry in state.TrailWidths)
            {
                if (entry.Trail != null)
                    entry.Trail.Width = entry.Width * scale;
            }

            foreach (var entry in state.LightRanges)
            {
                if (entry.Light != null)
                    entry.Light.range = entry.Range * scale;
            }
        }

        private static IEnumerator<AbilityDeliveryTarget> WrapBlastDelivery(IEnumerator<AbilityDeliveryTarget> inner, Color tint, float? scale)
        {
            while (true)
            {
                bool moved;
                Color? prevTint = s_ActiveBlastTint;
                float? prevScale = s_ActiveBlastScale;
                s_ActiveBlastTint = tint;
                s_ActiveBlastScale = scale;
                try
                {
                    moved = inner.MoveNext();
                }
                finally
                {
                    s_ActiveBlastTint = prevTint;
                    s_ActiveBlastScale = prevScale;
                }
                if (!moved) yield break;
                yield return inner.Current;
            }
        }

        [HarmonyPatch(typeof(AbilityDeliverProjectile), nameof(AbilityDeliverProjectile.Deliver), new[] { typeof(AbilityExecutionContext), typeof(TargetWrapper) })]
        private static class DestructionDeliverTintPatch
        {
            private static void Postfix(AbilityDeliverProjectile __instance, AbilityExecutionContext context, ref IEnumerator<AbilityDeliveryTarget> __result)
            {
                if (__result == null) return;
                var bp = context?.AbilityBlueprint;
                if (bp?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                var caster = context.MaybeCaster?.Descriptor;
                if (caster == null) return;
                var recipe = ResolveRecipe(caster, bp);
                Color tint = GetBlastTintColor(recipe);

                float? scale = null;
                if (__instance != null)
                {
                    if (__instance.Type == AbilityProjectileType.Cone && s_NativeConeBaseMeters > 0.1f)
                        scale = Mathf.Clamp(__instance.Length.Meters / s_NativeConeBaseMeters, 0.25f, 4f);
                }

                __result = WrapBlastDelivery(__result, tint, scale);
            }
        }

        [HarmonyPatch(typeof(AbilityDeliverDestructionChain), nameof(AbilityDeliverDestructionChain.Deliver), new[] { typeof(AbilityExecutionContext), typeof(TargetWrapper) })]
        private static class DestructionDeliverChainTintPatch
        {
            private static void Postfix(AbilityExecutionContext context, ref IEnumerator<AbilityDeliveryTarget> __result)
            {
                if (__result == null) return;
                var bp = context?.AbilityBlueprint;
                if (bp?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;
                var caster = context.MaybeCaster?.Descriptor;
                if (caster == null) return;
                var recipe = ResolveRecipe(caster, bp);
                Color tint = GetBlastTintColor(recipe);
                __result = WrapBlastDelivery(__result, tint, null);
            }
        }

        [HarmonyPatch(typeof(ProjectileController), "CreateView")]
        private static class DestructionProjectileCreateViewPatch
        {
            private static void Postfix(Projectile projectile)
            {
                if (projectile == null) return;
                if (s_ActiveBlastTint.HasValue)
                {
                    Color tint = s_ActiveBlastTint.Value;
                    s_ProjectileTints.GetValue(projectile, _ => new BoxedColor()).Value = tint;
                    if (projectile.View != null)
                        ApplyFxTint(projectile.View, tint);
                }
                if (s_ActiveBlastScale.HasValue && projectile.View != null)
                {
                    ApplyFxScale(projectile.View, s_ActiveBlastScale.Value);
                }
            }
        }

        [HarmonyPatch(typeof(FxHelper), nameof(FxHelper.SpawnFx))]
        private static class DestructionSpawnFxTintPatch
        {
            private static void Postfix(IFxHandle __result)
            {
                if ((!s_ActiveBlastTint.HasValue && !s_ActiveBlastScale.HasValue) || __result == null) return;
                Color? tint = s_ActiveBlastTint;
                float? scale = s_ActiveBlastScale;
                __result.RunAfterSpawn(go =>
                {
                    if (tint.HasValue) ApplyFxTint(go, tint.Value);
                    if (scale.HasValue) ApplyFxScale(go, scale.Value);
                });
            }
        }

        [HarmonyPatch(typeof(HitPlayer), nameof(HitPlayer.PlayProjectileHit))]
        private static class DestructionProjectileHitTintPatch
        {
            private static void Prefix(Projectile projectile, out (bool Changed, Color? Prev) __state)
            {
                if (projectile != null && s_ProjectileTints.TryGetValue(projectile, out var boxed))
                {
                    __state = (true, s_ActiveBlastTint);
                    s_ActiveBlastTint = boxed.Value;
                }
                else
                {
                    __state = (false, null);
                }
            }

            private static void Finalizer((bool Changed, Color? Prev) __state)
            {
                if (__state.Changed)
                    s_ActiveBlastTint = __state.Prev;
            }
        }

        [HarmonyPatch(typeof(GameObjectsPool), nameof(GameObjectsPool.Release))]
        private static class DestructionFxPoolReleasePatch
        {
            private static void Prefix(GameObject instance)
            {
                if (instance == null) return;
                int id = instance.GetInstanceID();
                if (!s_TintedFxStates.TryGetValue(id, out var state)) return;

                if (state.Particles != null)
                {
                    foreach (var entry in state.Particles)
                    {
                        if (entry.Ps == null) continue;
                        var main = entry.Ps.main;
                        main.startColor = entry.StartColor;
                        var col = entry.Ps.colorOverLifetime;
                        col.enabled = entry.ColorOverLifetimeEnabled;
                        col.color = entry.ColorOverLifetime;
                    }
                }
                if (state.LineRenderers != null)
                {
                    foreach (var entry in state.LineRenderers)
                    {
                        if (entry.Lr != null && entry.ColorGradient != null)
                            entry.Lr.colorGradient = entry.ColorGradient;
                    }
                }
                if (RayViewOriginGradientField != null && state.RayViews != null)
                {
                    foreach (var entry in state.RayViews)
                    {
                        if (entry.Ray != null && entry.OriginGradient != null)
                            RayViewOriginGradientField.SetValue(entry.Ray, entry.OriginGradient);
                    }
                }
                if (state.TrailRenderers != null)
                {
                    foreach (var entry in state.TrailRenderers)
                    {
                        if (entry.Trail != null && entry.ColorGradient != null)
                            entry.Trail.colorGradient = entry.ColorGradient;
                    }
                }
                if (state.CompositeTrails != null)
                {
                    foreach (var entry in state.CompositeTrails)
                    {
                        if (entry.Trail == null) continue;
                        entry.Trail.MultiplyColor = entry.MultiplyColor;
                        if (entry.ColorOverLifetime != null)
                            entry.Trail.ColorOverLifetime = entry.ColorOverLifetime;
                        if (entry.ColorOverLength != null)
                            entry.Trail.ColorOverLength = entry.ColorOverLength;
                    }
                }
                if (state.Lights != null)
                {
                    foreach (var entry in state.Lights)
                    {
                        if (entry.Light != null)
                            entry.Light.color = entry.Color;
                    }
                }
                if (state.MaterialColors != null)
                {
                    foreach (var entry in state.MaterialColors)
                    {
                        if (entry.Mat != null)
                            entry.Mat.SetColor(entry.PropId, entry.OrigColor);
                    }
                }

                s_TintedFxStates.Remove(id);
            }
        }

        [HarmonyPatch(typeof(GameObjectsPool), nameof(GameObjectsPool.Release))]
        private static class DestructionScaledFxPoolReleasePatch
        {
            private static void Prefix(GameObject instance)
            {
                if (instance == null) return;
                int id = instance.GetInstanceID();
                if (!s_ScaledFxStates.TryGetValue(id, out var state)) return;

                instance.transform.localScale = state.OriginalLocalScale;
                if (state.ParticleModes != null)
                {
                    foreach (var entry in state.ParticleModes)
                    {
                        if (entry.Ps == null) continue;
                        var main = entry.Ps.main;
                        main.scalingMode = entry.Mode;
                        main.startSpeedMultiplier = entry.StartSpeedMultiplier;
                    }
                }
                if (state.TrailWidths != null)
                {
                    foreach (var entry in state.TrailWidths)
                    {
                        if (entry.Trail != null)
                            entry.Trail.Width = entry.Width;
                    }
                }
                if (state.LightRanges != null)
                {
                    foreach (var entry in state.LightRanges)
                    {
                        if (entry.Light != null)
                            entry.Light.range = entry.Range;
                    }
                }

                s_ScaledFxStates.Remove(id);
            }
        }
    }
}
