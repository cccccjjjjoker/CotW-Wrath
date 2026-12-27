using System;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using UnityEngine;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class SphereRuntime
    {
        // GetComponent returns the shared blueprint delegate. Bind its own fact before
        // reading Owner, Data or Buff, even when called inside another fact's event.
        internal static void WithComponent<T>(Buff buff, Action<T> run) where T : BlueprintComponent
        {
            if (buff == null || buff.IsDisposed) return;
            foreach (var runtime in buff.Components)
            {
                if (!(runtime.SourceBlueprintComponent is T component)) continue;
                using (runtime.RequestEventContext()) run(component);
                return;
            }
        }

        [HarmonyPatch(typeof(AreaEffectView), nameof(AreaEffectView.SpawnFxs))]
        private static class PoolFx
        {
            private static void Postfix(AreaEffectView __instance)
            {
                var bp = (PsychicAssets.Get(__instance, "m_Blueprint") as BlueprintAbilityAreaEffectReference)?.Get();
                if (bp == null || !SphereCreation.AcidPoolAreas.ContainsValue(bp)) return;
                var fx = PsychicAssets.Get(__instance, "m_SpawnedFx") as IFxHandle;
                if (fx == null || fx.IsDestroyed) return;
                fx.RunAfterSpawn(go =>
                {
                    if (!go || fx.IsDestroyed) return;
                    SphereDestruction.ApplyFxTint(go, new Color(0.58f, 1.0f, 0.09f, 1f));
                    SphereDestruction.ApplyFxScale(go, bp.Size.Value / 10f);
                });
            }
        }

        internal static string Side(SphereAbilityRecipe r, bool mass)
        {
            if (r == null || !r.HasFlag(mass ? "Mass" : "AlterBurstMode")) return "";
            return mass ? (r.HasFlag("MassBoth") ? "Both" : r.HasFlag("MassEnemies") ? "Enemy" : "Ally")
                        : r.GetSelection("BurstTargetFilter", "Both");
        }

        internal static void SetSide(SphereAbilityRecipe r, bool mass, string side)
        {
            r.SetFlag(mass ? "Mass" : "AlterBurstMode", side != "");
            if (mass)
            {
                r.SetFlag("MassBoth", side == "Both");
                r.SetFlag("MassEnemies", side == "Enemy");
            }
            else r.SetSelection("BurstTargetFilter", side == "" ? "Both" : side);
        }

        private static SphereAbilityRecipe Preview(BlueprintAbility bp, UnitDescriptor unit)
        {
            var comp = bp?.GetComponent<SphereAbilityComponent>();
            if (unit == null || comp == null || comp.SphereId != SphereIds.Creation) return null;
            return SphereCreation.ResolveRecipe(unit, bp, comp.SlotShapeId);
        }

        private static bool Burst(AbilityData ability)
        {
            var bp = ability?.Blueprint;
            var comp = bp?.GetComponent<SphereAbilityComponent>();
            return comp != null && comp.SphereId == SphereIds.Creation && comp.IsCustomRegisteredSlot
                && SphereCreation.SupportsAlterBurstMode(comp.SlotShapeId)
                && Preview(bp, ability.Caster)?.HasFlag("AlterBurstMode") == true;
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.TargetAnchor), MethodType.Getter)]
        private static class BurstAnchor
        {
            private static void Postfix(AbilityData __instance, ref AbilityTargetAnchor __result)
            {
                if (Burst(__instance)) __result = SphereCreation.HasDistantCreation(__instance.Caster)
                    ? AbilityTargetAnchor.Point : AbilityTargetAnchor.Owner;
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.CanTargetPoint), MethodType.Getter)]
        private static class BurstPoint
        {
            private static void Postfix(AbilityData __instance, ref bool __result)
            {
                if (Burst(__instance)) __result = SphereCreation.HasDistantCreation(__instance.Caster);
            }
        }

        // Preview only. ContextActionSphereCreate already iterates every unit once.
        [HarmonyPatch(typeof(AbilityAoERadius), nameof(AbilityAoERadius.AoERadius), MethodType.Getter)]
        private static class Radius
        {
            private static void Postfix(AbilityAoERadius __instance, ref Feet __result)
            {
                var bp = __instance.OwnerBlueprint as BlueprintAbility;
                if (bp?.GetComponent<SphereAbilityComponent>()?.SphereId != SphereIds.Creation) return;
                var unit = Game.Instance?.SelectionCharacter?.SelectedUnit?.Value.Value?.Descriptor;
                var r = Preview(bp, unit);
                if (r == null) return;
                if (r.TemplateKey == SphereCreation.TemplateGas)
                {
                    int max = SphereCreation.GetMaxGasRadiusFeet(unit, r.HasFlag("Larger"));
                    __result = new Feet(int.TryParse(r.GetSelection("GasRadius", ""), out int radius) ? Math.Min(radius, max) : max);
                }
                else if (r.TemplateKey == SphereCreation.TemplateAlterBurst || r.HasFlag("AlterBurstMode"))
                    __result = new Feet(r.HasFlag("BurstWide") ? 20 : 10);
            }
        }

        [HarmonyPatch(typeof(AbilityAoERadius), nameof(AbilityAoERadius.Targets), MethodType.Getter)]
        private static class BurstTargets
        {
            private static void Postfix(AbilityAoERadius __instance, ref TargetType __result)
            {
                var bp = __instance.OwnerBlueprint as BlueprintAbility;
                if (bp?.GetComponent<SphereAbilityComponent>()?.SphereId != SphereIds.Creation) return;
                var r = Preview(bp, Game.Instance?.SelectionCharacter?.SelectedUnit?.Value.Value?.Descriptor);
                if (r?.HasFlag("AlterBurstMode") == true) __result = SideType(Side(r, false));
            }
        }

        internal static TargetType SideType(string side) =>
            side == "Enemy" ? TargetType.Enemy : side == "Ally" ? TargetType.Ally : TargetType.Any;

        [HarmonyPatch(typeof(AbilityTargetsAround), nameof(AbilityTargetsAround.Targets), MethodType.Getter)]
        private static class MassTargets
        {
            private static void Postfix(AbilityTargetsAround __instance, ref TargetType __result)
            {
                var bp = __instance.OwnerBlueprint as BlueprintAbility;
                if (bp?.GetComponent<SphereAbilityComponent>()?.SlotShapeId != "EnhanceMass") return;
                var unit = Game.Instance?.SelectionCharacter?.SelectedUnit?.Value.Value?.Descriptor;
                if (unit != null) __result = SideType(Side(SphereEnhancement.ResolveRecipe(unit, bp), true));
            }
        }
    }
}
