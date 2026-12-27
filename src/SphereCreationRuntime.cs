// Creation Sphere (创造魔域) — runtime components, buffs, projectile helpers,
// material tinting with pool cleanup, ContextActionSphereCreate, and Workbench provider.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Items.Armors;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Shields;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers;
using Kingmaker.Controllers.Projectiles;
using Kingmaker.Controllers.Units;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Abilities;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.AreaEffects;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.Buffs;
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
    [TypeId("b7a1c0044d9a4c1b8e21a00400000001")]
    public sealed class PrerequisiteCreationCasterLevel : Prerequisite
    {
        public int RequiredCL = 15;

        protected override bool CheckInternal(
            Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState selectionState,
            UnitDescriptor unit,
            Kingmaker.UnitLogic.Class.LevelUp.LevelUpState state)
            => unit != null && SpheresRules.GetSphereCasterLevel(unit, SphereIds.Creation) >= RequiredCL;

        protected override string GetUITextInternal(UnitDescriptor unit)
            => $"创造魔域施法者等级 {RequiredCL} 级";
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a1c0044d9a4c1b8e21a00400000002")]
    public sealed class CreationBaseSpellSyncComponent : UnitFactComponentDelegate
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();

        protected override void OnDeactivate()
        {
            if (Owner?.Descriptor == null || SpheresCore.SpheresSpellbook == null || SphereCreation.CreateParent == null)
                return;
            var sb = Owner.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb != null && sb.IsKnown(SphereCreation.CreateParent))
                sb.RemoveSpell(SphereCreation.CreateParent);
        }

        private void Sync()
        {
            if (Owner?.Descriptor == null || SphereCreation.CreateParent == null) return;
            foreach (var ab in Owner.Abilities.Enumerable.Where(a => a.Blueprint == SphereCreation.CreateParent).ToArray())
                Owner.RemoveFact(ab);
            if (SpheresCore.SpheresSpellbook != null)
                SpheresRules.EnsureSpheresSpellbook(Owner.Descriptor);
        }
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000003")]
    public sealed class SpheresCreationResourceLogic : AbilityResourceLogic
    {
        public string FallbackTemplateKey = SphereCreation.TemplateDropObject;

        public override int CalculateCost(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit?.Unit == null) return 1;
            var recipe = SphereCreation.ResolveRecipe(unit, ability.Blueprint, FallbackTemplateKey);
            return SphereCreation.CalculateRecipeCost(unit, recipe) + SpheresRules.GetMetamagicExtraSpCost(ability);
        }

        public override bool IsAbilityRestrictionPassed(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return false;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part == null || !part.TraditionLocked) return false;
            return SpheresRules.HasEnoughSP(unit, SphereIds.Creation, CalculateCost(ability));
        }

        public override void Spend(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return;
            SpheresRules.SpendSP(unit, SphereIds.Creation, CalculateCost(ability));
        }
    }

    // ---------- Temporary Equipment Buff ----------

    [Serializable]
    public sealed class SphereTempEquipmentBuffData
    {
        [JsonProperty] public List<string> CreatedItemUniqueIds = new List<string>();
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000004")]
    public sealed class SphereTempEquipmentBuffComponent : UnitBuffComponentDelegate<SphereTempEquipmentBuffData>
    {
        internal void RegisterItem(ItemEntity item)
        {
            if (item == null || string.IsNullOrEmpty(item.UniqueId)) return;
            if (Data.CreatedItemUniqueIds == null) Data.CreatedItemUniqueIds = new List<string>();
            if (!Data.CreatedItemUniqueIds.Contains(item.UniqueId))
                Data.CreatedItemUniqueIds.Add(item.UniqueId);
        }

        protected override void OnDeactivate()
        {
            if (Owner == null || Data?.CreatedItemUniqueIds == null || Data.CreatedItemUniqueIds.Count == 0)
                return;

            var ids = new HashSet<string>(Data.CreatedItemUniqueIds);
            // Check equipped slots first
            if (Owner.Body != null)
            {
                foreach (var slot in Owner.Body.AllSlots)
                {
                    var item = slot?.MaybeItem;
                    if (item != null && ids.Contains(item.UniqueId))
                        slot.RemoveItem();
                }
            }
            // Also remove from inventory if unequipped
            if (Owner.Inventory != null)
            {
                foreach (var item in Owner.Inventory.Items.ToArray())
                {
                    if (item != null && ids.Contains(item.UniqueId))
                        Owner.Inventory.Remove(item);
                }
            }
            Data.CreatedItemUniqueIds.Clear();
        }
    }

    // ---------- Temporary Ammo Buff ----------

    [Serializable]
    public sealed class SphereTempAmmoBuffData
    {
        [JsonProperty] public string MaterialId = SphereCreation.MatWood;
        [JsonProperty] public int RemainingCharges = 4;
        [JsonProperty] public bool Acidic = false;
        [JsonProperty] public bool Plasma = false;
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000005")]
    public sealed class SphereTempAmmoBuffComponent : UnitBuffComponentDelegate<SphereTempAmmoBuffData>,
        IInitiatorRulebookHandler<RulePrepareDamage>,
        IInitiatorRulebookHandler<RuleAttackWithWeapon>
    {
        internal void Configure(string matId, int charges, bool acidic, bool plasma)
        {
            Data.MaterialId = matId;
            Data.RemainingCharges = charges;
            Data.Acidic = acidic;
            Data.Plasma = plasma;
        }

        private static bool IsNonThrownRanged(ItemEntityWeapon weapon)
        {
            if (weapon?.Blueprint == null || !weapon.Blueprint.IsRanged) return false;
            var cat = weapon.Blueprint.Category;
            return cat != WeaponCategory.ThrowingAxe
                && cat != WeaponCategory.Javelin
                && cat != WeaponCategory.Dart;
        }

        private static PhysicalDamageMaterial GetPhysicalMaterial(string matId)
        {
            switch (matId)
            {
                case SphereCreation.MatColdIron: return PhysicalDamageMaterial.ColdIron;
                case SphereCreation.MatSilver:
                case SphereCreation.MatMithral: return PhysicalDamageMaterial.Silver;
                case SphereCreation.MatAdamantine: return PhysicalDamageMaterial.Adamantite;
                default: return 0;
            }
        }

        public void OnEventAboutToTrigger(RulePrepareDamage evt)
        {
            if (evt?.DamageBundle?.Weapon == null || Data == null || Data.RemainingCharges <= 0) return;
            if (!IsNonThrownRanged(evt.DamageBundle.Weapon)) return;

            var mat = GetPhysicalMaterial(Data.MaterialId);
            if (mat != 0)
            {
                foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
                    pd.AddMaterial(mat);
            }
            if (Data.MaterialId == SphereCreation.MatForce)
            {
                foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
                    pd.Reality |= DamageRealityType.Ghost;
            }
            if (Data.Acidic)
            {
                evt.Add(new EnergyDamage(new DiceFormula(1, DiceType.D6), DamageEnergyType.Acid));
            }
            if (Data.Plasma)
            {
                evt.Add(new EnergyDamage(new DiceFormula(1, DiceType.D6), DamageEnergyType.Fire));
            }
        }

        public void OnEventDidTrigger(RulePrepareDamage evt) { }

        public void OnEventAboutToTrigger(RuleAttackWithWeapon evt) { }

        public void OnEventDidTrigger(RuleAttackWithWeapon evt)
        {
            if (evt?.Weapon == null || Data == null || Data.RemainingCharges <= 0) return;
            if (!IsNonThrownRanged(evt.Weapon)) return;
            Data.RemainingCharges -= 1;
            if (Data.RemainingCharges <= 0)
                Buff?.Remove();
        }
    }

    // ---------- Falling Object Visual Tint Helper (with Pool Cleanup) ----------

    internal static class CreationProjectileVisuals
    {
        private sealed class TintState
        {
            public Vector3 OriginalScale;
            public (Renderer R, MaterialPropertyBlock Prev)[] Renderers;
            public (Renderer R, bool WasEnabled)[] HiddenRenderers;
            public List<GameObject> TempObjects;
        }

        private static readonly Dictionary<int, TintState> s_States = new Dictionary<int, TintState>();

        private static TintState EnsureState(GameObject view)
        {
            int id = view.GetInstanceID();
            if (s_States.TryGetValue(id, out var state)) return state;

            var renderers = view.GetComponentsInChildren<Renderer>(true);
            var list = new List<(Renderer, MaterialPropertyBlock)>(renderers.Length);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                var prev = new MaterialPropertyBlock();
                r.GetPropertyBlock(prev);
                list.Add((r, prev));
            }
            state = new TintState
            {
                OriginalScale = view.transform.localScale,
                Renderers = list.ToArray()
            };
            s_States[id] = state;
            return state;
        }

        private static void AttachElementalParticles(GameObject view, TintState state, bool acidic, bool plasma)
        {
            if (!acidic && !plasma) return;
            if (state.TempObjects == null) state.TempObjects = new List<GameObject>();

            if (acidic)
                state.TempObjects.Add(CreateElementalParticleChild(view.transform, "CotWCreationAcidFx",
                    new Color(0.28f, 0.92f, 0.22f, 0.85f), new Color(0.12f, 0.55f, 0.08f, 0.0f), -1.8f));
            if (plasma)
                state.TempObjects.Add(CreateElementalParticleChild(view.transform, "CotWCreationPlasmaFx",
                    new Color(1.00f, 0.62f, 0.14f, 0.92f), new Color(0.88f, 0.18f, 0.04f, 0.0f), 1.6f));
        }

        private static GameObject CreateElementalParticleChild(Transform parent, string name, Color startColor, Color endColor, float gravityModifier)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 0.45f;
            main.startSpeed = 0.8f;
            main.startSize = 0.42f;
            main.startColor = startColor;
            main.gravityModifier = gravityModifier;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;

            var emission = ps.emission;
            emission.rateOverTime = 28f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(startColor, 0f), new GradientColorKey(endColor, 1f) },
                new[] { new GradientAlphaKey(startColor.a, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.9f), new Keyframe(1f, 0.2f)));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                var shader = Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    var mat = new Material(shader);
                    mat.color = startColor;
                    renderer.material = mat;
                }
            }

            ps.Play();
            return go;
        }

        internal static void ApplyRockVisual(Projectile proj, Size objectSize, string matId, bool acidic = false, bool plasma = false)
        {
            if (proj?.View == null) return;
            float scale = 0.65f + Math.Max(0, (int)objectSize - (int)Size.Small) * 0.38f;
            var tint = SphereCreation.GetMaterialTint(matId);
            var view = proj.View;
            var state = EnsureState(view);

            view.transform.localScale = state.OriginalScale * scale;
            if (tint.HasValue)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_Color", tint.Value);
                foreach (var entry in state.Renderers)
                {
                    if (entry.R != null)
                        entry.R.SetPropertyBlock(block);
                }
            }
            AttachElementalParticles(view, state, acidic, plasma);
        }

        internal static void AttachWeaponModel(Projectile proj, BlueprintItemWeapon bpWeapon, string matId)
        {
            if (proj?.View == null || bpWeapon?.VisualParameters == null) return;
            GameObject prefab = null;
            try { prefab = bpWeapon.VisualParameters.Model; }
            catch { prefab = null; }
            if (prefab == null) return;

            var view = proj.View;
            var state = EnsureState(view);

            // Hide original projectile renderers while our weapon model is attached
            if (state.HiddenRenderers == null)
            {
                var origRenderers = view.GetComponentsInChildren<Renderer>(true);
                state.HiddenRenderers = origRenderers
                    .Where(r => r != null)
                    .Select(r => (r, r.enabled))
                    .ToArray();
            }
            foreach (var entry in state.HiddenRenderers)
            {
                if (entry.R != null)
                    entry.R.enabled = false;
            }

            var modelInstance = UnityEngine.Object.Instantiate(prefab, view.transform, false);
            modelInstance.name = "CotWCreationWeaponModel";
            modelInstance.transform.localPosition = Vector3.zero;
            modelInstance.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            modelInstance.transform.localScale = Vector3.one * 1.15f;

            var tint = SphereCreation.GetMaterialTint(matId);
            if (tint.HasValue)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_Color", tint.Value);
                foreach (var r in modelInstance.GetComponentsInChildren<Renderer>(true))
                {
                    if (r != null)
                        r.SetPropertyBlock(block);
                }
            }

            if (state.TempObjects == null) state.TempObjects = new List<GameObject>();
            state.TempObjects.Add(modelInstance);
        }

        [HarmonyPatch(typeof(GameObjectsPool), nameof(GameObjectsPool.Release))]
        private static class CreationProjectilePoolReleasePatch
        {
            private static void Prefix(GameObject instance)
            {
                if (instance == null) return;
                int id = instance.GetInstanceID();
                if (!s_States.TryGetValue(id, out var state)) return;
                instance.transform.localScale = state.OriginalScale;
                if (state.Renderers != null)
                {
                    foreach (var entry in state.Renderers)
                    {
                        if (entry.R != null)
                            entry.R.SetPropertyBlock(entry.Prev);
                    }
                }
                if (state.HiddenRenderers != null)
                {
                    foreach (var entry in state.HiddenRenderers)
                    {
                        if (entry.R != null)
                            entry.R.enabled = entry.WasEnabled;
                    }
                }
                if (state.TempObjects != null)
                {
                    foreach (var go in state.TempObjects)
                    {
                        if (go != null)
                            UnityEngine.Object.Destroy(go);
                    }
                    state.TempObjects.Clear();
                }
                s_States.Remove(id);
            }
        }
    }

    // ---------- Falling Weapon Height Multiplier Scope ----------

    internal sealed class CreationDropWeaponScope : IDisposable
    {
        [ThreadStatic]
        internal static bool Active;

        [ThreadStatic]
        internal static int ActiveHeightMultiplier;

        [ThreadStatic]
        internal static ItemEntityWeapon ActiveWeapon;

        [ThreadStatic]
        internal static bool AllowRangedFeats;

        private readonly bool prevActive;
        private readonly int prevMult;
        private readonly ItemEntityWeapon prevWeapon;
        private readonly bool prevAllowRangedFeats;

        internal CreationDropWeaponScope(ItemEntityWeapon weapon, int heightMult, bool allowRangedFeats)
        {
            prevActive = Active;
            prevMult = ActiveHeightMultiplier;
            prevWeapon = ActiveWeapon;
            prevAllowRangedFeats = AllowRangedFeats;

            Active = true;
            ActiveWeapon = weapon;
            ActiveHeightMultiplier = heightMult;
            AllowRangedFeats = allowRangedFeats;
        }

        public void Dispose()
        {
            Active = prevActive;
            ActiveHeightMultiplier = prevMult;
            ActiveWeapon = prevWeapon;
            AllowRangedFeats = prevAllowRangedFeats;
        }
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonusWithoutTarget), nameof(RuleCalculateAttackBonusWithoutTarget.OnTrigger))]
    internal static class CreationDropAttackBonusFilterPatch
    {
        private static readonly System.Reflection.PropertyInfo ResultProp =
            AccessTools.Property(typeof(RuleCalculateAttackBonusWithoutTarget), nameof(RuleCalculateAttackBonusWithoutTarget.Result));
        private static readonly System.Reflection.PropertyInfo StatModsProp =
            AccessTools.Property(typeof(RuleCalculateAttackBonusWithoutTarget), nameof(RuleCalculateAttackBonusWithoutTarget.StatModifiersAtTheMoment));

        private static void Postfix(RuleCalculateAttackBonusWithoutTarget __instance)
        {
            if (!CreationDropWeaponScope.Active || CreationDropWeaponScope.AllowRangedFeats) return;
            if (__instance?.Initiator == null || __instance.Weapon == null) return;
            if (CreationDropWeaponScope.ActiveWeapon != null && !ReferenceEquals(__instance.Weapon, CreationDropWeaponScope.ActiveWeapon))
                return;

            // Default falling object / falling weapon attacks do not receive caster's ranged attack feats,
            // abilities, or other bonuses; keep only BAB (minus penalty) and casting ability stat modifier.
            int bab = (int)__instance.Initiator.Stats.BaseAttackBonus - __instance.AttackBonusPenalty;
            var statType = ContextData<AttackBonusStatReplacement>.Current?.Stat ?? __instance.AttackBonusStat;
            int statBonus = statType != StatType.Unknown
                ? (__instance.Initiator.Stats.GetStat<ModifiableValueAttributeStat>(statType)?.Bonus ?? 0)
                : 0;
            ResultProp?.SetValue(__instance, bab + statBonus);
            StatModsProp?.SetValue(__instance, Array.Empty<ModifiableValue.Modifier>());
        }
    }

    [HarmonyPatch(typeof(RuleCalculateAttackBonus), nameof(RuleCalculateAttackBonus.OnTrigger))]
    internal static class CreationDropTargetAttackBonusFilterPatch
    {
        private static readonly System.Reflection.PropertyInfo ResultProp =
            AccessTools.Property(typeof(RuleCalculateAttackBonus), nameof(RuleCalculateAttackBonus.Result));

        private static void Postfix(RuleCalculateAttackBonus __instance)
        {
            if (!CreationDropWeaponScope.Active || CreationDropWeaponScope.AllowRangedFeats) return;
            if (__instance?.Initiator == null || __instance.Weapon == null) return;
            if (CreationDropWeaponScope.ActiveWeapon != null && !ReferenceEquals(__instance.Weapon, CreationDropWeaponScope.ActiveWeapon))
                return;

            int bab = (int)__instance.Initiator.Stats.BaseAttackBonus - __instance.AttackBonusPenalty;
            var statType = ContextData<AttackBonusStatReplacement>.Current?.Stat ?? __instance.AttackBonusStat;
            int statBonus = statType != StatType.Unknown
                ? (__instance.Initiator.Stats.GetStat<ModifiableValueAttributeStat>(statType)?.Bonus ?? 0)
                : 0;
            int baseTotal = bab + statBonus;
            if (__instance.Result > baseTotal)
                ResultProp?.SetValue(__instance, baseTotal);
        }
    }

    [HarmonyPatch(typeof(RulePrepareDamage), nameof(RulePrepareDamage.OnTrigger))]
    internal static class CreationDropWeaponDamagePatch
    {
        private static void Prefix(RulePrepareDamage __instance)
        {
            if (!CreationDropWeaponScope.Active || __instance?.DamageBundle == null) return;
            var expectedWeapon = CreationDropWeaponScope.ActiveWeapon;
            var weapon = __instance.DamageBundle.Weapon;
            if (expectedWeapon != null && !ReferenceEquals(weapon, expectedWeapon)) return;

            if (!CreationDropWeaponScope.AllowRangedFeats && __instance.ParentRule != null)
            {
                __instance.ParentRule.DisableSneakDamage = true;
            }

            // Height multiplier applies only to base physical damage dice; flat bonus damage from
            // feats like Deadly Aim is never multiplied by hardness or fall distance.
            int mult = CreationDropWeaponScope.ActiveHeightMultiplier;
            if (mult <= 1 || expectedWeapon == null) return;

            var basePhys = __instance.DamageBundle.OfType<PhysicalDamage>().FirstOrDefault();
            if (basePhys?.Dice == null) return;
            var cur = basePhys.Dice.ModifiedValue;
            if (cur.Rolls <= 0) return;

            int newRolls = Math.Min(20, cur.Rolls * mult);
            basePhys.Dice.Modify(new DiceFormula(newRolls, cur.Dice), ModifierDescriptor.UntypedStackable);
        }
    }

    // ---------- Gaseous Generation runtime ----------

    internal enum GasPulseKind
    {
        Enter = 0,
        Exit = 1,
        Round = 2
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000007")]
    public sealed class CreationOptionVisibility : BlueprintComponent, IAbilityVisibilityProvider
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

    internal sealed class SphereGasState
    {
        internal string GasType = SphereCreation.GasSmoke;
        internal int RadiusFeet = 5;
        internal bool Condensed;
        internal int CasterLevel = 1;
        internal int DC = 10;
        internal bool Detonated;
        internal readonly Dictionary<string, List<Buff>> UnitBuffs = new Dictionary<string, List<Buff>>();
    }

    internal static class SphereGasRegistry
    {
        private static readonly Dictionary<string, SphereGasState> States = new Dictionary<string, SphereGasState>();
        private static readonly Dictionary<string, AreaEffectEntityData> Areas = new Dictionary<string, AreaEffectEntityData>();

        internal static void Register(AreaEffectEntityData area, SphereGasState state)
        {
            if (area == null || state == null || string.IsNullOrEmpty(area.UniqueId)) return;
            States[area.UniqueId] = state;
            Areas[area.UniqueId] = area;
        }

        internal static SphereGasState Get(AreaEffectEntityData area)
        {
            if (area == null || string.IsNullOrEmpty(area.UniqueId)) return null;
            return States.TryGetValue(area.UniqueId, out var s) ? s : null;
        }

        internal static void TrackBuff(AreaEffectEntityData area, UnitEntityData unit, Buff buff)
        {
            var state = Get(area);
            if (state == null || unit == null || buff == null || string.IsNullOrEmpty(unit.UniqueId)) return;
            if (!state.UnitBuffs.TryGetValue(unit.UniqueId, out var list))
            {
                list = new List<Buff>();
                state.UnitBuffs[unit.UniqueId] = list;
            }
            if (!list.Contains(buff))
                list.Add(buff);
        }

        internal static void RemoveUnitBuffs(AreaEffectEntityData area, UnitEntityData unit)
        {
            var state = Get(area);
            if (state == null || unit == null || string.IsNullOrEmpty(unit.UniqueId)) return;
            if (!state.UnitBuffs.TryGetValue(unit.UniqueId, out var list)) return;
            foreach (var b in list.ToArray())
            {
                if (b != null) b.Remove();
            }
            state.UnitBuffs.Remove(unit.UniqueId);
        }

        internal static void CleanupArea(AreaEffectEntityData area)
        {
            if (area == null || string.IsNullOrEmpty(area.UniqueId)) return;
            if (States.TryGetValue(area.UniqueId, out var state))
            {
                foreach (var kv in state.UnitBuffs.ToArray())
                {
                    foreach (var b in kv.Value.ToArray())
                    {
                        if (b != null) b.Remove();
                    }
                }
                state.UnitBuffs.Clear();
                States.Remove(area.UniqueId);
            }
            Areas.Remove(area.UniqueId);
        }

        internal static void DetonateFlammableContaining(UnitEntityData unit)
        {
            if (unit == null || Game.Instance?.State?.AreaEffects == null) return;
            foreach (var kv in States.ToArray())
            {
                var state = kv.Value;
                if (state == null || state.Detonated || state.GasType != SphereCreation.GasFlammable) continue;
                if (!state.UnitBuffs.ContainsKey(unit.UniqueId)) continue;
                if (!Areas.TryGetValue(kv.Key, out var area) || area == null) continue;
                DetonateArea(area, state);
            }
        }

        internal static void DetonateArea(AreaEffectEntityData area, SphereGasState state)
        {
            if (area == null || state == null || state.Detonated) return;
            state.Detonated = true;

            var ctx = area.Context;
            var caster = ctx?.MaybeCaster;
            var center = area.View?.transform?.position ?? area.Position;
            int blastRadiusFeet = state.RadiusFeet + 10;
            float blastMeters = blastRadiusFeet.Feet().Meters;
            int diceCount = SphereCreation.GetGasFlammableDiceCount(state.RadiusFeet, state.Condensed);

            if (caster != null && ctx != null && Game.Instance?.State?.Units != null)
            {
                foreach (var other in Game.Instance.State.Units.ToArray())
                {
                    if (other == null || !other.IsInGame || other.Descriptor.State.IsDead) continue;
                    float dist = (other.Position - center).magnitude;
                    if (dist > blastMeters + (other.View != null ? other.View.Corpulence : 0f)) continue;

                    var save = new RuleSavingThrow(other, SavingThrowType.Reflex, state.DC);
                    ctx.TriggerRule(save);
                    var fireDmg = new EnergyDamage(new DiceFormula(diceCount, DiceType.D6), DamageEnergyType.Fire);
                    ctx.TriggerRule(new RuleDealDamage(caster, other, new DamageBundle(fireDmg))
                    {
                        HalfBecauseSavingThrow = save.IsPassed
                    });
                }
            }

            CleanupArea(area);
            try { area.ForceEnd(); }
            catch { }
        }
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000008")]
    public sealed class ContextActionSphereGasPulse : ContextAction
    {
        internal GasPulseKind Kind;

        public override string GetCaption() => "创造气体效果结算";

        public override void RunAction()
        {
            var area = ContextData<AreaEffectContextData>.Current?.Entity;
            var unit = Target?.Unit;
            if (area == null || unit?.Descriptor == null) return;
            var state = SphereGasRegistry.Get(area);
            if (state == null || state.Detonated) return;

            if (Kind == GasPulseKind.Exit)
            {
                SphereGasRegistry.RemoveUnitBuffs(area, unit);
                return;
            }

            if (Kind == GasPulseKind.Enter)
            {
                if (SphereCreation.GasFogBuff != null)
                {
                    var fog = unit.AddBuff(SphereCreation.GasFogBuff, Context, null);
                    SphereGasRegistry.TrackBuff(area, unit, fog);
                }
                if (state.Condensed && SphereCreation.GasCondensedBuff != null)
                {
                    var cond = unit.AddBuff(SphereCreation.GasCondensedBuff, Context, null);
                    SphereGasRegistry.TrackBuff(area, unit, cond);
                }
                if (state.GasType == SphereCreation.GasFlammable && SphereCreation.GasFlammableTagBuff != null)
                {
                    var flam = unit.AddBuff(SphereCreation.GasFlammableTagBuff, Context, null);
                    SphereGasRegistry.TrackBuff(area, unit, flam);
                }
                return;
            }

            // Round pulse
            var caster = Context?.MaybeCaster;
            if (caster == null || unit.Descriptor.State.IsDead) return;

            if (state.GasType == SphereCreation.GasAcid)
            {
                int dice = SphereCreation.GetGasAcidDiceCount(state.CasterLevel, state.Condensed);
                var acid = new EnergyDamage(new DiceFormula(dice, DiceType.D6), DamageEnergyType.Acid);
                Context.TriggerRule(new RuleDealDamage(caster, unit, new DamageBundle(acid)));
            }
            else if (state.GasType == SphereCreation.GasPoison && SphereCreation.NauseatedBuff != null)
            {
                int dc = state.DC + (state.Condensed ? 2 : 0);
                var save = new RuleSavingThrow(unit, SavingThrowType.Fortitude, dc);
                Context.TriggerRule(save);
                if (!save.IsPassed)
                {
                    int rounds = state.Condensed ? 2 : 1;
                    unit.AddBuff(SphereCreation.NauseatedBuff, Context, TimeSpan.FromSeconds(rounds * 6.0));
                }
            }
        }
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000009")]
    public sealed class SphereGasFlammableTagComponent : UnitBuffComponentDelegate,
        ITargetRulebookHandler<RuleDealDamage>
    {
        public void OnEventAboutToTrigger(RuleDealDamage evt) { }

        public void OnEventDidTrigger(RuleDealDamage evt)
        {
            if (evt == null || Owner == null || evt.ResultList == null) return;
            bool tookFire = false;
            foreach (var r in evt.ResultList)
            {
                if (r.Source is EnergyDamage ed && ed.EnergyType == DamageEnergyType.Fire && r.FinalValue > 0)
                {
                    tookFire = true;
                    break;
                }
            }
            if (!tookFire) return;
            SphereGasRegistry.DetonateFlammableContaining(Owner);
        }
    }

    // ---------- Acidic Creation: Acid Splash & Acid Pool runtime ----------

    [Serializable]
    public sealed class SphereAcidSplashBuffData
    {
        [JsonProperty] public int CasterLevel = 1;
        [JsonProperty] public int DC = 10;
    }

    [TypeId("b7a1c0044d9a4c1b8e21a0040000000a")]
    public sealed class SphereAcidSplashBuffComponent : UnitBuffComponentDelegate<SphereAcidSplashBuffData>,
        ITickEachRound
    {
        internal void Configure(int cl, int dc)
        {
            Data.CasterLevel = Math.Max(1, cl);
            Data.DC = dc;
        }

        public void OnNewRound()
        {
            if (Owner?.Descriptor == null || Context == null) return;
            if (Owner.Descriptor.State.IsDead)
            {
                Buff?.Remove();
                return;
            }

            var caster = Context.MaybeCaster ?? Owner;
            int dice = SphereCreation.GetAcidSplashDiceCount(Data.CasterLevel);
            var acid = new EnergyDamage(new DiceFormula(dice, DiceType.D6), DamageEnergyType.Acid);
            Context.TriggerRule(new RuleDealDamage(caster, Owner, new DamageBundle(acid)));

            if (Owner.Descriptor.State.IsDead)
            {
                Buff?.Remove();
                return;
            }

            // Automatic Reflex save each round to wash away acid and end effect
            var save = new RuleSavingThrow(Owner, SavingThrowType.Reflex, Data.DC);
            Context.TriggerRule(save);
            if (save.IsPassed)
                Buff?.Remove();
        }
    }

    [TypeId("b7a1c0044d9a4c1b8e21a0040000000b")]
    public sealed class ContextActionSphereAcidPoolPulse : ContextAction
    {
        public override string GetCaption() => "创造酸池伤害结算";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            var unit = Target?.Unit;
            if (caster == null || unit?.Descriptor == null || unit.Descriptor.State.IsDead) return;

            var acid = new EnergyDamage(new DiceFormula(1, DiceType.D6), DamageEnergyType.Acid);
            Context.TriggerRule(new RuleDealDamage(caster, unit, new DamageBundle(acid)));
        }
    }

    // ---------- Alter Subsystem runtime components ----------

    [Serializable]
    public sealed class SphereAlterMaterialBuffData
    {
        [JsonProperty] public string Slot = "MainHand";
        [JsonProperty] public string MaterialId = SphereCreation.MatWood;
        [JsonProperty] public List<ItemEnchantment> Applied = new List<ItemEnchantment>();
        [JsonProperty] public List<ItemEntity> OriginalItems = new List<ItemEntity>();
        [JsonProperty] public List<BlueprintItemEnchantmentReference> Originals = new List<BlueprintItemEnchantmentReference>();
    }

    [TypeId("b7a1c0044d9a4c1b8e21a0040000000c")]
    public sealed class SphereAlterMaterialBuffComponent : UnitBuffComponentDelegate<SphereAlterMaterialBuffData>
    {
        internal string Slot => Data.Slot;
        internal void Configure(string matId, string slot, bool halfVolume = false, bool allowMagical = true)
        {
            RemoveAll();
            Data.Slot = slot;
            Data.MaterialId = matId;
            if (Owner?.Body == null) return;

            var casterDesc = Context?.MaybeCaster?.Descriptor ?? Owner.Descriptor;
            var wearerSize = Owner.Descriptor?.State?.Size ?? Size.Medium;
            var weapEnch = SphereCreation.GetMaterialEnchantment(matId);

            var armorSlot = slot == "Armor" ? Owner.Body.Armor?.MaybeArmor : null;
            if (armorSlot != null
                && (allowMagical || !SphereCreation.IsItemMagical(armorSlot))
                && SphereCreation.CanAlterObjectSize(casterDesc, matId, wearerSize, halfVolume))
            {
                var ae = SphereCreation.GetArmorMaterialEnchantment(matId, armorSlot.Blueprint);
                ReplaceMaterialEnchantment(armorSlot, ae);
            }

            var shield = slot == "Shield" ? Owner.Body.SecondaryHand?.MaybeShield : null;
            if (shield != null)
            {
                var shieldSize = SphereCreation.GetEquippedShieldSize(wearerSize, shield);
                if (SphereCreation.CanAlterObjectSize(casterDesc, matId, shieldSize, halfVolume))
                {
                    if (shield.ArmorComponent != null && (allowMagical || !SphereCreation.IsItemMagical(shield.ArmorComponent)))
                    {
                        var sae = SphereCreation.GetArmorMaterialEnchantment(matId, shield.ArmorComponent.Blueprint);
                        ReplaceMaterialEnchantment(shield.ArmorComponent, sae);
                    }
                    if (shield.WeaponComponent != null && (allowMagical || !SphereCreation.IsItemMagical(shield.WeaponComponent)))
                    {
                        ReplaceMaterialEnchantment(shield.WeaponComponent, weapEnch);
                    }
                }
            }

            var hand = slot == "OffHand" ? Owner.Body.SecondaryHand : slot == "MainHand" ? Owner.Body.PrimaryHand : null;
            var mainWeapon = hand?.MaybeShield == null ? hand?.MaybeWeapon : null;
            if (mainWeapon?.Blueprint == null || mainWeapon.Blueprint.IsNatural || mainWeapon.Blueprint.IsUnarmed) return;
            if (mainWeapon != null && (allowMagical || !SphereCreation.IsItemMagical(mainWeapon)))
            {
                var weapSize = SphereCreation.GetEquippedWeaponSize(wearerSize, mainWeapon.Blueprint);
                if (SphereCreation.CanAlterObjectSize(casterDesc, matId, weapSize, halfVolume))
                {
                    ReplaceMaterialEnchantment(mainWeapon, weapEnch);
                }
            }
        }

        private void ReplaceMaterialEnchantment(ItemEntity item, BlueprintItemEnchantment newEnch)
        {
            if (item == null) return;
            // Ensure only one material enchantment remains on the item after altering.
            if (item.Enchantments != null && item.Enchantments.Count > 0)
            {
                foreach (var e in item.Enchantments.ToArray())
                {
                    if (e?.Blueprint != null && SphereCreation.IsMaterialEnchantment(e.Blueprint))
                    {
                        item.RemoveEnchantment(e);
                        Data.OriginalItems.Add(item);
                        Data.Originals.Add(PsychicAssets.Ref<BlueprintItemEnchantmentReference>(e.Blueprint));
                    }
                }
            }
            if (newEnch != null)
            {
                var added = item.AddEnchantment(newEnch, Context, null);
                if (added != null) Data.Applied.Add(added);
            }
        }

        private void RemoveAll()
        {
            foreach (var e in Data.Applied.ToArray())
                e?.Owner?.RemoveEnchantment(e);
            Data.Applied.Clear();
            for (int i = 0; i < Data.OriginalItems.Count && i < Data.Originals.Count; ++i)
            {
                var item = Data.OriginalItems[i];
                var bp = Data.Originals[i]?.Get();
                if (item != null && bp != null && !item.Enchantments.Any(x => x.Blueprint == bp))
                    item.AddEnchantment(bp, Context, null);
            }
            Data.OriginalItems.Clear();
            Data.Originals.Clear();
        }

        protected override void OnDeactivate() => RemoveAll();
    }

    [TypeId("b7a1c0044d9a4c1b8e21a0040000000d")]
    public sealed class SphereAlterForgeSpeedPenaltyComponent : UnitBuffComponentDelegate,
        ITargetRulebookHandler<RuleHealDamage>, ITargetRulebookSubscriber
    {
        protected override void OnActivate()
        {
            ApplyHalfSpeed();
        }

        protected override void OnDeactivate()
        {
            RemoveSpeedModifier();
        }

        private void ApplyHalfSpeed()
        {
            if (Owner?.Stats?.Speed == null) return;
            RemoveSpeedModifier();
            int baseSpeed = Math.Max(0, Owner.Stats.Speed.BaseValue);
            int penalty = -(baseSpeed / 2);
            if (penalty < 0)
                Owner.Stats.Speed.AddModifier(penalty, Fact, ModifierDescriptor.Penalty);
        }

        private void RemoveSpeedModifier()
        {
            if (Owner?.Stats?.Speed == null) return;
            foreach (var m in Owner.Stats.Speed.Modifiers.Where(m => ReferenceEquals(m.Source, Fact)).ToArray())
                Owner.Stats.Speed.RemoveModifier(m);
        }

        public void OnEventAboutToTrigger(RuleHealDamage evt) { }

        public void OnEventDidTrigger(RuleHealDamage evt)
        {
            if (evt != null && evt.Value >= 1)
                Buff?.Remove();
        }
    }

    internal enum AlterBurstPulseKind
    {
        Enter = 0,
        Exit = 1,
        Round = 2
    }

    internal sealed class SphereAlterBurstState
    {
        internal int CasterLevel = 1;
        internal int DC = 10;
        internal readonly Dictionary<string, Buff> TerrainBuffs = new Dictionary<string, Buff>();
    }

    internal static class SphereAlterBurstRegistry
    {
        private static readonly Dictionary<string, SphereAlterBurstState> States = new Dictionary<string, SphereAlterBurstState>();

        internal static void Register(AreaEffectEntityData area, SphereAlterBurstState state)
        {
            if (area == null || state == null || string.IsNullOrEmpty(area.UniqueId)) return;
            States[area.UniqueId] = state;
        }

        internal static SphereAlterBurstState Get(AreaEffectEntityData area)
        {
            if (area == null || string.IsNullOrEmpty(area.UniqueId)) return null;
            return States.TryGetValue(area.UniqueId, out var s) ? s : null;
        }

        internal static void TrackTerrainBuff(AreaEffectEntityData area, UnitEntityData unit, Buff buff)
        {
            var state = Get(area);
            if (state == null || unit == null || buff == null || string.IsNullOrEmpty(unit.UniqueId)) return;
            state.TerrainBuffs[unit.UniqueId] = buff;
        }

        internal static void RemoveTerrainBuff(AreaEffectEntityData area, UnitEntityData unit)
        {
            var state = Get(area);
            if (state == null || unit == null || string.IsNullOrEmpty(unit.UniqueId)) return;
            if (state.TerrainBuffs.TryGetValue(unit.UniqueId, out var b))
            {
                if (b != null) b.Remove();
                state.TerrainBuffs.Remove(unit.UniqueId);
            }
        }
    }

    [TypeId("b7a1c0044d9a4c1b8e21a0040000000e")]
    public sealed class ContextActionSphereAlterBurstPulse : ContextAction
    {
        internal AlterBurstPulseKind Kind;

        public override string GetCaption() => "改变爆发：尖刺地面结算";

        public override void RunAction()
        {
            var area = ContextData<AreaEffectContextData>.Current?.Entity;
            var unit = Target?.Unit;
            if (area == null || unit?.Descriptor == null) return;
            var state = SphereAlterBurstRegistry.Get(area);
            if (state == null) return;

            if (Kind == AlterBurstPulseKind.Exit)
            {
                SphereAlterBurstRegistry.RemoveTerrainBuff(area, unit);
                return;
            }

            if (Kind == AlterBurstPulseKind.Enter)
            {
                if (SphereCreation.AlterBurstTerrainBuff != null)
                {
                    var b = unit.AddBuff(SphereCreation.AlterBurstTerrainBuff, Context, null);
                    SphereAlterBurstRegistry.TrackTerrainBuff(area, unit, b);
                }
                return;
            }

            // Round pulse: Reflex save, fail -> CL (min 1) piercing damage, pass -> no damage
            var caster = Context?.MaybeCaster;
            if (caster == null || unit.Descriptor.State.IsDead) return;
            if (!unit.IsEnemy(caster)) return;

            var save = new RuleSavingThrow(unit, SavingThrowType.Reflex, state.DC);
            Context.TriggerRule(save);
            if (!save.IsPassed)
            {
                int dmgVal = Math.Max(1, state.CasterLevel);
                var pierce = new PhysicalDamage(new ModifiableDiceFormula(DiceFormula.Zero), dmgVal, PhysicalDamageForm.Piercing);
                var dmgRule = new RuleDealDamage(caster, unit, new DamageBundle(pierce));
                Context.TriggerRule(dmgRule);

                bool dealtDamage = dmgRule.ResultList != null && dmgRule.ResultList.Any(r => r.FinalValue > 0);
                if (dealtDamage && !unit.Descriptor.State.IsDead
                    && !unit.Descriptor.State.Features.Flying
                    && SphereCreation.AlterForgeBuff != null)
                {
                    unit.AddBuff(SphereCreation.AlterForgeBuff, Context, TimeSpan.FromHours(24));
                }
            }
        }
    }

    [Serializable]
    public sealed class SphereAlterSizeBuffData
    {
        [JsonProperty] public bool IsCreatureMode;
        [JsonProperty] public int OriginalSize = (int)Size.Medium;
        [JsonProperty] public int TargetSize = (int)Size.Medium;
        [JsonProperty] public int StrDelta;
        [JsonProperty] public int DexDelta;
        [JsonProperty] public int ConDelta;
        [JsonProperty] public bool ApplyHeavyEncumbrance;
        [JsonProperty] public bool DisableArmor;
        [JsonProperty] public bool DisableShirt;
    }

    [TypeId("b7a1c0044d9a4c1b8e21a0040000000f")]
    public sealed class SphereAlterSizeBuffComponent : UnitBuffComponentDelegate<SphereAlterSizeBuffData>
    {
        [JsonIgnore] private ModifiableValueArmorClass.DexBonusLimiter dexLimiter;

        internal void ConfigureCreature(Size origSize, Size targetSize, int strDelta, int dexDelta, int conDelta)
        {
            RemoveEffects();
            Data.IsCreatureMode = true;
            Data.OriginalSize = (int)origSize;
            Data.TargetSize = (int)targetSize;
            Data.StrDelta = strDelta;
            Data.DexDelta = dexDelta;
            Data.ConDelta = conDelta;
            Data.ApplyHeavyEncumbrance = false;
            Data.DisableArmor = false;
            Data.DisableShirt = false;
            ApplyEffects();
        }

        internal void ConfigureGear(bool applyHeavy, bool disableArmor, bool disableShirt)
        {
            RemoveEffects();
            Data.IsCreatureMode = false;
            Data.ApplyHeavyEncumbrance = applyHeavy;
            Data.DisableArmor = disableArmor;
            Data.DisableShirt = disableShirt;
            ApplyEffects();
        }

        private void ApplyEffects()
        {
            if (Owner?.Descriptor == null || Owner.Stats == null) return;

            if (Data.IsCreatureMode)
            {
                Owner.Descriptor.State.Size = (Size)Data.TargetSize;
                if (Data.StrDelta != 0)
                    Owner.Stats.Strength.AddModifier(Data.StrDelta, Fact, ModifierDescriptor.UntypedStackable);
                if (Data.DexDelta != 0)
                    Owner.Stats.Dexterity.AddModifier(Data.DexDelta, Fact, ModifierDescriptor.UntypedStackable);
                if (Data.ConDelta != 0)
                    Owner.Stats.Constitution.AddModifier(Data.ConDelta, Fact, ModifierDescriptor.UntypedStackable);
                return;
            }

            if (Data.ApplyHeavyEncumbrance)
            {
                Owner.Stats.SkillMobility.AddModifier(-6, Fact, ModifierDescriptor.Encumbrance);
                Owner.Stats.SkillAthletics.AddModifier(-6, Fact, ModifierDescriptor.Encumbrance);
                Owner.Stats.SkillStealth.AddModifier(-6, Fact, ModifierDescriptor.Encumbrance);
                if (!Owner.Descriptor.State.Features.ImmunityToEncumbranceSpeedPenalty)
                {
                    int spdPen = Owner.Stats.Speed.Racial >= 30 ? -10 : -5;
                    Owner.Stats.Speed.AddModifier(spdPen, Fact, ModifierDescriptor.Encumbrance);
                }
                dexLimiter?.Remove();
                dexLimiter = Owner.Stats.AC.AddDexBonusLimiter(1, ModifiableValueArmorClass.DexBonusLimiter.SourceType.Encumbrance);
            }

            if (Data.DisableArmor && Owner.Body?.Armor != null)
                Owner.Body.Armor.RetainDeactivateFlag();
            if (Data.DisableShirt && Owner.Body?.Shirt != null)
                Owner.Body.Shirt.RetainDeactivateFlag();
        }

        private void RemoveEffects()
        {
            if (Owner?.Descriptor == null || Owner.Stats == null) return;

            if (Data.IsCreatureMode)
            {
                Owner.Descriptor.State.Size = (Size)Data.OriginalSize;
                RemoveStatMods(Owner.Stats.Strength);
                RemoveStatMods(Owner.Stats.Dexterity);
                RemoveStatMods(Owner.Stats.Constitution);
            }

            RemoveStatMods(Owner.Stats.SkillMobility);
            RemoveStatMods(Owner.Stats.SkillAthletics);
            RemoveStatMods(Owner.Stats.SkillStealth);
            RemoveStatMods(Owner.Stats.Speed);

            if (dexLimiter != null)
            {
                dexLimiter.Remove();
                dexLimiter = null;
            }

            if (Data.DisableArmor && Owner.Body?.Armor != null)
                Owner.Body.Armor.ReleaseDeactivateFlag();
            if (Data.DisableShirt && Owner.Body?.Shirt != null)
                Owner.Body.Shirt.ReleaseDeactivateFlag();
        }

        private void RemoveStatMods(ModifiableValue stat)
        {
            if (stat == null) return;
            foreach (var m in stat.Modifiers.Where(m => ReferenceEquals(m.Source, Fact)).ToArray())
                stat.RemoveModifier(m);
        }

        protected override void OnDeactivate() => RemoveEffects();
    }

    // ---------- Fleshcraft Blindness (nullifies Blindsense / Blindsight) ----------

    [TypeId("b7a1c0044d9a4c1b8e21a00400000010")]
    public sealed class SphereAlterForgeBlindComponent : UnitBuffComponentDelegate
    {
    }

    [HarmonyPatch(typeof(UnitPartBlindsense), nameof(UnitPartBlindsense.Reach))]
    internal static class SphereAlterForgeBlindSuppressBlindsensePatch
    {
        private static void Postfix(UnitPartBlindsense __instance, ref bool __result)
        {
            if (!__result || __instance?.Owner == null || SphereCreation.AlterForgeBlindBuff == null) return;
            if (__instance.Owner.Buffs.HasFact(SphereCreation.AlterForgeBlindBuff))
                __result = false;
        }
    }

    // ---------- Shared Skymetal Helpers ----------

    internal static class SphereSkymetalHelpers
    {
        private static bool IsIronOrSteelArmorDescriptor(ModifierDescriptor d)
            => d == ModifierDescriptor.Armor
            || d == ModifierDescriptor.ArmorEnhancement
            || d == ModifierDescriptor.ArmorFocus
            || d == ModifierDescriptor.Shield
            || d == ModifierDescriptor.ShieldEnhancement
            || d == ModifierDescriptor.Focus;

        internal static void ApplyInubrixArmorBypass(RuleCalculateAC evt, EntityFact source)
        {
            if (evt?.Target?.Stats?.AC?.Modifiers == null) return;
            int total = 0;
            foreach (var m in evt.Target.Stats.AC.Modifiers)
            {
                if (IsIronOrSteelArmorDescriptor(m.ModDescriptor))
                    total += m.ModValue;
            }
            if (total > 0)
                evt.AddModifier(-total, source, ModifierDescriptor.UntypedStackable);
        }

        internal static DiceFormula StepDownDamageDice(DiceFormula df)
        {
            if (df.Rolls <= 0) return df;
            switch (df.Dice)
            {
                case DiceType.D12: return new DiceFormula(df.Rolls, DiceType.D10);
                case DiceType.D10: return new DiceFormula(df.Rolls, DiceType.D8);
                case DiceType.D8: return new DiceFormula(df.Rolls, DiceType.D6);
                case DiceType.D6: return new DiceFormula(df.Rolls, DiceType.D4);
                case DiceType.D4: return new DiceFormula(df.Rolls, DiceType.D3);
                case DiceType.D3: return new DiceFormula(df.Rolls, DiceType.D2);
                default: return df;
            }
        }

        internal static void ApplyAbysiumResidualSickened(UnitEntityData unit, MechanicsContext ctx)
        {
            if (unit?.Descriptor == null || SphereCreation.AbysiumSickenedBuff == null) return;
            int hours = UnityEngine.Random.Range(1, 5); // 1d4 hours
            unit.AddBuff(SphereCreation.AbysiumSickenedBuff, ctx ?? new MechanicsContext(unit, unit, SphereCreation.AbysiumSickenedBuff), TimeSpan.FromHours(hours));
        }

        internal static void TriggerSelfElementalDamage(UnitEntityData unit, MechanicsContext ctx, DamageEnergyType energy)
        {
            if (unit?.Descriptor == null || unit.Descriptor.State.IsDead) return;
            var dmg = new EnergyDamage(new ModifiableDiceFormula(DiceFormula.Zero), 1, energy);
            var rule = new RuleDealDamage(unit, unit, new DamageBundle(dmg));
            if (ctx != null) ctx.TriggerRule(rule);
            else Rulebook.Trigger(rule);
        }

        internal static int ReduceElementalDamage(RuleDealDamage evt, DamageEnergyType energy, int amount)
        {
            if (evt?.DamageBundle == null || amount <= 0) return 0;
            foreach (var ed in evt.DamageBundle.OfType<EnergyDamage>())
            {
                if (ed.EnergyType == energy && !ed.IgnoreReduction)
                    ed.ReductionBecauseResistance.Add(ModifierDescriptor.None, amount);
            }
            return amount;
        }
    }

    // ---------- Material Body (物质躯体) Buff ----------

    [Serializable]
    public sealed class SphereAlterMaterialBodyBuffData
    {
        [JsonProperty] public string MaterialId = SphereCreation.MatWood;
        [JsonProperty] public int Hardness;
        [JsonProperty] public int RemainingAbsorb;
        [JsonProperty] public bool HasFleshcraft;
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000011")]
    public sealed class SphereAlterMaterialBodyBuffComponent : UnitBuffComponentDelegate<SphereAlterMaterialBodyBuffData>,
        ITickEachRound,
        ITargetRulebookHandler<RuleDealDamage>,
        IInitiatorRulebookHandler<RulePrepareDamage>,
        IInitiatorRulebookHandler<RuleCalculateAbilityParams>,
        IInitiatorRulebookHandler<RuleCalculateAC>,
        IInitiatorRulebookHandler<RuleSavingThrow>,
        IInitiatorRulebookHandler<RuleCastSpell>,
        IInitiatorRulebookHandler<RuleCalculateAttackBonusWithoutTarget>
    {
        [JsonIgnore] private bool appliedFortification;

        internal void Configure(string matId, int effCl, bool hasFleshcraft)
        {
            RemovePersistentMods();
            Data.MaterialId = matId;
            Data.HasFleshcraft = hasFleshcraft;

            var (hardness, hpPerInch) = SphereCreation.GetMaterialHardnessAndHpPerInch(matId);
            Data.Hardness = hardness;
            Data.RemainingAbsorb = matId == SphereCreation.MatDjezet
                ? 0
                : hpPerInch * Math.Max(1, effCl / 3);

            ApplyPersistentMods();
        }

        private void ApplyPersistentMods()
        {
            if (Owner?.Descriptor == null || Owner.Stats == null) return;

            if (Data.HasFleshcraft && !appliedFortification)
            {
                Owner.Ensure<UnitPartFortification>().Add(50);
                appliedFortification = true;
            }

            if (Data.MaterialId == SphereCreation.MatAbysium)
            {
                Owner.AddBuff(SphereCreation.AbysiumSickenedBuff, Context, null);
            }
            else if (Data.MaterialId == SphereCreation.MatOrichalcum)
            {
                Owner.Stats.Initiative.AddModifier(2, Fact, ModifierDescriptor.UntypedStackable);
            }
        }

        private void RemovePersistentMods()
        {
            if (Owner?.Descriptor == null) return;

            if (appliedFortification)
            {
                Owner.Get<UnitPartFortification>()?.Remove(50);
                appliedFortification = false;
            }

            if (Owner.Stats?.Initiative != null)
            {
                foreach (var m in Owner.Stats.Initiative.Modifiers.Where(m => ReferenceEquals(m.Source, Fact)).ToArray())
                    Owner.Stats.Initiative.RemoveModifier(m);
            }
        }

        protected override void OnTurnOn()
        {
            if (Data.HasFleshcraft && !appliedFortification && Owner != null)
            {
                Owner.Ensure<UnitPartFortification>().Add(50);
                appliedFortification = true;
            }
        }

        protected override void OnDeactivate()
        {
            RemovePersistentMods();
            if (Data.MaterialId == SphereCreation.MatAbysium && Owner != null)
            {
                // Replace aura sickened with lingering 1d4 hour poison sickened
                var existing = Owner.Buffs.GetBuff(SphereCreation.AbysiumSickenedBuff);
                existing?.Remove();
                SphereSkymetalHelpers.ApplyAbysiumResidualSickened(Owner, Context);
            }
        }

        public void OnNewRound()
        {
            if (Owner == null || Owner.Descriptor.State.IsDead) return;
            if (Data.MaterialId == SphereCreation.MatSiccatiteHot)
                SphereSkymetalHelpers.TriggerSelfElementalDamage(Owner, Context, DamageEnergyType.Fire);
            else if (Data.MaterialId == SphereCreation.MatSiccatiteCold)
                SphereSkymetalHelpers.TriggerSelfElementalDamage(Owner, Context, DamageEnergyType.Cold);
        }

        public void OnEventAboutToTrigger(RuleDealDamage evt)
        {
            if (evt?.DamageBundle == null || Owner == null) return;

            // Siccatite body elemental resistance (5)
            if (Data.MaterialId == SphereCreation.MatSiccatiteHot)
                SphereSkymetalHelpers.ReduceElementalDamage(evt, DamageEnergyType.Cold, 5);
            else if (Data.MaterialId == SphereCreation.MatSiccatiteCold)
                SphereSkymetalHelpers.ReduceElementalDamage(evt, DamageEnergyType.Fire, 5);

            // DR = hardness (Djezet has no DR / no depletion)
            if (Data.MaterialId == SphereCreation.MatDjezet || Data.Hardness <= 0 || Data.RemainingAbsorb <= 0)
                return;

            foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
            {
                if (pd.IgnoreReduction) continue;
                bool bypassedByAdamantine = Data.Hardness < 20 && (pd.MaterialsMask & PhysicalDamageMaterial.Adamantite) != 0;
                if (bypassedByAdamantine) continue;
                pd.ReductionBecauseHardness.Set(Data.Hardness, Fact);
            }
        }

        public void OnEventDidTrigger(RuleDealDamage evt)
        {
            if (evt?.ResultList == null || Data.MaterialId == SphereCreation.MatDjezet || Data.Hardness <= 0)
                return;

            int absorbedThisEvent = 0;
            foreach (var r in evt.ResultList)
            {
                if (r.Source is PhysicalDamage pd && !pd.IgnoreReduction)
                {
                    bool bypassed = Data.Hardness < 20 && (pd.MaterialsMask & PhysicalDamageMaterial.Adamantite) != 0;
                    if (!bypassed && r.Reduction > 0)
                        absorbedThisEvent += Math.Min(Data.Hardness, r.Reduction);
                }
            }
            if (absorbedThisEvent > 0)
            {
                Data.RemainingAbsorb -= absorbedThisEvent;
                if (Data.RemainingAbsorb <= 0)
                    Buff?.Remove();
            }
        }

        public void OnEventAboutToTrigger(RulePrepareDamage evt)
        {
            if (evt?.DamageBundle == null || Owner == null) return;
            var weapon = evt.DamageBundle.Weapon;
            bool isNatural = weapon == null || weapon.Blueprint?.IsNatural == true || weapon.Blueprint?.Category == WeaponCategory.UnarmedStrike;
            if (!isNatural) return;

            var matId = Data.MaterialId;
            if (matId == SphereCreation.MatInubrix && SphereCreation.IsConstruct(evt.Target))
            {
                foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
                    pd.AddDecline(new DamageDecline(DamageDeclineType.Total, Fact));
                return;
            }

            foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
            {
                if (matId == SphereCreation.MatColdIron) pd.AddMaterial(PhysicalDamageMaterial.ColdIron);
                else if (matId == SphereCreation.MatSilver || matId == SphereCreation.MatMithral) pd.AddMaterial(PhysicalDamageMaterial.Silver);
                else if (matId == SphereCreation.MatAdamantine) pd.AddMaterial(PhysicalDamageMaterial.Adamantite);
                if (matId == SphereCreation.MatInubrix && pd.Dice != null)
                {
                    var cur = pd.Dice.ModifiedValue;
                    var down = SphereSkymetalHelpers.StepDownDamageDice(cur);
                    if (down.Dice != cur.Dice)
                        pd.Dice.Modify(down, ModifierDescriptor.UntypedStackable);
                }
                if (matId == SphereCreation.MatNoqual && (SphereCreation.IsConstruct(evt.Target) || SphereCreation.IsUndead(evt.Target)))
                    pd.AddModifier(1, Fact);
            }

            if (matId == SphereCreation.MatSiccatiteHot)
                evt.Add(new EnergyDamage(new ModifiableDiceFormula(DiceFormula.Zero), 1, DamageEnergyType.Fire));
            else if (matId == SphereCreation.MatSiccatiteCold)
                evt.Add(new EnergyDamage(new ModifiableDiceFormula(DiceFormula.Zero), 1, DamageEnergyType.Cold));
        }

        public void OnEventDidTrigger(RulePrepareDamage evt) { }

        public void OnEventAboutToTrigger(RuleCalculateAbilityParams evt)
        {
            if (evt == null || Data.MaterialId != SphereCreation.MatDjezet) return;
            evt.AddBonusSpellLevel(1);
        }

        public void OnEventDidTrigger(RuleCalculateAbilityParams evt) { }

        public void OnEventAboutToTrigger(RuleCalculateAC evt)
        {
            if (evt == null || Data.MaterialId != SphereCreation.MatInubrix) return;
            SphereSkymetalHelpers.ApplyInubrixArmorBypass(evt, Fact);
        }

        public void OnEventDidTrigger(RuleCalculateAC evt) { }

        public void OnEventAboutToTrigger(RuleCalculateAttackBonusWithoutTarget evt)
        {
            if (evt == null || Data.MaterialId != SphereCreation.MatOrichalcum) return;
            var w = evt.Weapon;
            bool isNatural = w == null || w.Blueprint?.IsNatural == true || w.Blueprint?.Category == WeaponCategory.UnarmedStrike;
            if (isNatural)
                evt.AddModifier(1, Fact, ModifierDescriptor.UntypedStackable);
        }

        public void OnEventDidTrigger(RuleCalculateAttackBonusWithoutTarget evt) { }

        public void OnEventAboutToTrigger(RuleSavingThrow evt)
        {
            if (evt == null) return;
            var desc = evt.Reason?.Context?.SpellDescriptor ?? SpellDescriptor.None;
            if (Data.HasFleshcraft && (desc & (SpellDescriptor.Disease | SpellDescriptor.Poison)) != 0)
                evt.AddModifier(4, Fact, ModifierDescriptor.UntypedStackable);
            if (Data.MaterialId == SphereCreation.MatNoqual && evt.Reason?.Context?.SourceAbility?.Type == AbilityType.Spell)
                evt.AddModifier(2, Fact, ModifierDescriptor.UntypedStackable);
        }

        public void OnEventDidTrigger(RuleSavingThrow evt) { }

        public void OnEventAboutToTrigger(RuleCastSpell evt)
        {
            if (evt == null || Data.MaterialId != SphereCreation.MatNoqual) return;
            if (evt.SpellFailureChance < 20)
                evt.SpellFailureChance = 20;
        }

        public void OnEventDidTrigger(RuleCastSpell evt) { }
    }

    // ---------- Mythical Skymetal Weapon & Armor Enchantment Components ----------

    [TypeId("b7a1c0044d9a4c1b8e21a00400000012")]
    public sealed class SphereSkymetalWeaponComponent : WeaponEnchantmentLogic,
        ITickEachRound,
        IInitiatorRulebookHandler<RulePrepareDamage>,
        IInitiatorRulebookHandler<RuleCalculateAttackBonusWithoutTarget>,
        IInitiatorRulebookHandler<RuleCalculateAC>
    {
        public string MaterialId = SphereCreation.MatAbysium;
        [JsonIgnore] private Buff abysiumBuff;

        protected override void OnActivate()
        {
            var wielder = Owner?.Wielder?.Unit;
            if (wielder == null) return;
            if (MaterialId == SphereCreation.MatAbysium && SphereCreation.AbysiumSickenedBuff != null)
                abysiumBuff = wielder.AddBuff(SphereCreation.AbysiumSickenedBuff, Context, null);
        }

        protected override void OnDeactivate()
        {
            var wielder = Owner?.Wielder?.Unit;
            if (abysiumBuff != null)
            {
                abysiumBuff.Remove();
                abysiumBuff = null;
            }
            if (MaterialId == SphereCreation.MatAbysium && wielder != null)
                SphereSkymetalHelpers.ApplyAbysiumResidualSickened(wielder, Context);
        }

        public void OnNewRound()
        {
            var wielder = Owner?.Wielder?.Unit;
            if (wielder == null || wielder.Descriptor.State.IsDead) return;
            if (MaterialId == SphereCreation.MatSiccatiteHot)
                SphereSkymetalHelpers.TriggerSelfElementalDamage(wielder, Context, DamageEnergyType.Fire);
            else if (MaterialId == SphereCreation.MatSiccatiteCold)
                SphereSkymetalHelpers.TriggerSelfElementalDamage(wielder, Context, DamageEnergyType.Cold);
        }

        public void OnEventAboutToTrigger(RulePrepareDamage evt)
        {
            if (evt?.DamageBundle == null || evt.DamageBundle.Weapon != Owner) return;
            if (MaterialId == SphereCreation.MatInubrix)
            {
                if (SphereCreation.IsConstruct(evt.Target))
                {
                    foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
                        pd.AddDecline(new DamageDecline(DamageDeclineType.Total, Context?.AssociatedBlueprint is Kingmaker.Blueprints.Facts.BlueprintUnitFact fbp ? Owner.Wielder?.Unit?.GetFact(fbp) : null));
                    return;
                }
                foreach (var pd in evt.DamageBundle.OfType<PhysicalDamage>())
                {
                    if (pd.Dice != null)
                    {
                        var cur = pd.Dice.ModifiedValue;
                        var down = SphereSkymetalHelpers.StepDownDamageDice(cur);
                        if (down.Dice != cur.Dice)
                            pd.Dice.Modify(down, ModifierDescriptor.UntypedStackable);
                    }
                }
            }
            else if (MaterialId == SphereCreation.MatNoqual && (SphereCreation.IsConstruct(evt.Target) || SphereCreation.IsUndead(evt.Target)))
            {
                var first = evt.DamageBundle.OfType<PhysicalDamage>().FirstOrDefault();
                if (first != null)
                    first.AddModifier(1, Owner.Wielder?.Unit?.Descriptor?.Facts?.List?.FirstOrDefault());
            }
            else if (MaterialId == SphereCreation.MatSiccatiteHot)
            {
                evt.Add(new EnergyDamage(new ModifiableDiceFormula(DiceFormula.Zero), 1, DamageEnergyType.Fire));
            }
            else if (MaterialId == SphereCreation.MatSiccatiteCold)
            {
                evt.Add(new EnergyDamage(new ModifiableDiceFormula(DiceFormula.Zero), 1, DamageEnergyType.Cold));
            }
        }

        public void OnEventDidTrigger(RulePrepareDamage evt) { }

        public void OnEventAboutToTrigger(RuleCalculateAttackBonusWithoutTarget evt)
        {
            if (evt == null || evt.Weapon != Owner || MaterialId != SphereCreation.MatOrichalcum) return;
            evt.AddModifier(1, Owner.Wielder?.Unit?.Descriptor?.Facts?.List?.FirstOrDefault(), ModifierDescriptor.UntypedStackable);
        }

        public void OnEventDidTrigger(RuleCalculateAttackBonusWithoutTarget evt) { }

        public void OnEventAboutToTrigger(RuleCalculateAC evt)
        {
            if (evt == null || MaterialId != SphereCreation.MatInubrix) return;
            if (evt.Initiator == Owner?.Wielder?.Unit)
                SphereSkymetalHelpers.ApplyInubrixArmorBypass(evt, Owner.Wielder?.Unit?.Descriptor?.Facts?.List?.FirstOrDefault());
        }

        public void OnEventDidTrigger(RuleCalculateAC evt) { }
    }

    [TypeId("b7a1c0044d9a4c1b8e21a00400000013")]
    public sealed class SphereSkymetalArmorComponent : ArmorEnchantmentLogic,
        ITickEachRound,
        ITargetRulebookHandler<RuleDealDamage>,
        IInitiatorRulebookHandler<RuleSavingThrow>,
        IInitiatorRulebookHandler<RuleCastSpell>
    {
        public string MaterialId = SphereCreation.MatAbysium;
        [JsonIgnore] private Buff abysiumBuff;
        [JsonIgnore] private ModifiableValue.Modifier initMod;

        protected override void OnActivate()
        {
            var wielder = Owner?.Wielder?.Unit;
            if (wielder == null) return;
            if (MaterialId == SphereCreation.MatAbysium && SphereCreation.AbysiumSickenedBuff != null)
                abysiumBuff = wielder.AddBuff(SphereCreation.AbysiumSickenedBuff, Context, null);
            else if (MaterialId == SphereCreation.MatOrichalcum)
            {
                var group = Owner.Blueprint?.ProficiencyGroup ?? ArmorProficiencyGroup.Light;
                int bonus = group == ArmorProficiencyGroup.Heavy ? 3 : group == ArmorProficiencyGroup.Medium ? 2 : 1;
                initMod = wielder.Stats.Initiative.AddModifier(bonus, ModifierDescriptor.UntypedStackable);
            }
        }

        protected override void OnDeactivate()
        {
            var wielder = Owner?.Wielder?.Unit;
            if (abysiumBuff != null)
            {
                abysiumBuff.Remove();
                abysiumBuff = null;
            }
            if (initMod != null)
            {
                initMod.Remove();
                initMod = null;
            }
            if (MaterialId == SphereCreation.MatAbysium && wielder != null)
                SphereSkymetalHelpers.ApplyAbysiumResidualSickened(wielder, Context);
        }

        public void OnNewRound()
        {
            var wielder = Owner?.Wielder?.Unit;
            if (wielder == null || wielder.Descriptor.State.IsDead) return;
            if (MaterialId == SphereCreation.MatSiccatiteHot)
                SphereSkymetalHelpers.TriggerSelfElementalDamage(wielder, Context, DamageEnergyType.Fire);
            else if (MaterialId == SphereCreation.MatSiccatiteCold)
                SphereSkymetalHelpers.TriggerSelfElementalDamage(wielder, Context, DamageEnergyType.Cold);
        }

        public void OnEventAboutToTrigger(RuleDealDamage evt)
        {
            if (evt == null) return;
            if (MaterialId == SphereCreation.MatSiccatiteHot)
                SphereSkymetalHelpers.ReduceElementalDamage(evt, DamageEnergyType.Cold, 5);
            else if (MaterialId == SphereCreation.MatSiccatiteCold)
                SphereSkymetalHelpers.ReduceElementalDamage(evt, DamageEnergyType.Fire, 5);
        }

        public void OnEventDidTrigger(RuleDealDamage evt) { }

        public void OnEventAboutToTrigger(RuleSavingThrow evt)
        {
            if (evt == null || MaterialId != SphereCreation.MatNoqual) return;
            if (evt.Reason?.Context?.SourceAbility?.Type == AbilityType.Spell)
                evt.AddModifier(2, Owner.Wielder?.Unit?.Descriptor?.Facts?.List?.FirstOrDefault(), ModifierDescriptor.UntypedStackable);
        }

        public void OnEventDidTrigger(RuleSavingThrow evt) { }

        public void OnEventAboutToTrigger(RuleCastSpell evt)
        {
            if (evt == null || MaterialId != SphereCreation.MatNoqual) return;
            if (evt.SpellFailureChance < 20)
                evt.SpellFailureChance = 20;
        }

        public void OnEventDidTrigger(RuleCastSpell evt) { }
    }

    // ---------- Context Action ----------

    [TypeId("b7a1c0044d9a4c1b8e21a00400000006")]
    public sealed class ContextActionSphereCreate : ContextAction
    {
        public string FallbackTemplateKey = SphereCreation.TemplateDropObject;

        public override string GetCaption() => "创造魔域：创造";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            if (caster?.Descriptor == null) return;
            var recipe = SphereCreation.ResolveRecipe(caster.Descriptor, Context?.SourceAbility, FallbackTemplateKey);
            if (recipe.TemplateKey == SphereCreation.TemplateGas || recipe.TemplateKey == SphereCreation.TemplateAlterBurst)
            {
                if (Target == null) return;
                if (recipe.TemplateKey == SphereCreation.TemplateGas)
                    ExecuteGas(Context, caster, Target, recipe);
                else
                    ExecuteAlterBurst(Context, caster, Target, recipe);
                return;
            }
            if (SphereCreation.SupportsAlterBurstMode(recipe.TemplateKey) && recipe.HasFlag("AlterBurstMode"))
            {
                ExecuteAlterBurstMode(Context, caster, Target, recipe);
                return;
            }
            var target = Target?.Unit;
            if (target?.Descriptor == null) return;
            ExecuteCreate(Context, caster, target, recipe);
        }

        internal static void ExecuteCreate(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;

            string tk = recipe.TemplateKey;
            if (tk == SphereCreation.TemplateGas)
            {
                var ptTarget = target != null ? new TargetWrapper(target) : new TargetWrapper(caster);
                ExecuteGas(context, caster, ptTarget, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterBurst)
            {
                var ptTarget = target != null ? new TargetWrapper(target) : new TargetWrapper(caster);
                ExecuteAlterBurst(context, caster, ptTarget, recipe);
                return;
            }
            if (SphereCreation.SupportsAlterBurstMode(tk) && recipe.HasFlag("AlterBurstMode"))
            {
                var ptTarget = target != null ? new TargetWrapper(target) : new TargetWrapper(caster);
                ExecuteAlterBurstMode(context, caster, ptTarget, recipe);
                return;
            }
            if (target?.Descriptor == null) return;
            if (tk == SphereCreation.TemplateAcidSplash)
            {
                ExecuteAcidSplash(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplatePlasmaCurrent)
            {
                ExecutePlasmaCurrent(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterDestroy)
            {
                ExecuteAlterDestroy(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterRepair)
            {
                ExecuteAlterRepair(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterMaterial)
            {
                ExecuteAlterMaterial(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterMaterialBody)
            {
                ExecuteAlterMaterialBody(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterForge)
            {
                ExecuteAlterForge(context, caster, target, recipe);
                return;
            }
            if (tk == SphereCreation.TemplateAlterSize)
            {
                ExecuteAlterSize(context, caster, target, recipe);
                return;
            }
            string matId = recipe.GetSelection("Material", SphereCreation.MatWood);
            bool larger = recipe.HasFlag("Larger");
            bool lengthened = recipe.HasFlag("Lengthened");
            bool noConc = recipe.HasFlag("NoConcentration");
            bool acidic = recipe.HasFlag("Acidic");
            bool plasma = recipe.HasFlag("Plasma");
            int effCl = SphereCreation.GetEffectiveCL(caster.Descriptor, matId);

            if (tk == SphereCreation.TemplateEquip)
            {
                ExecuteTempEquip(context, caster, target, recipe, matId, effCl, larger, noConc, lengthened, acidic, plasma);
                return;
            }
            if (tk == SphereCreation.TemplateAmmo)
            {
                ExecuteTempAmmo(context, caster, target, matId, effCl, larger, noConc, lengthened, acidic, plasma);
                return;
            }
            if (tk == SphereCreation.TemplateDropWeapon)
            {
                ExecuteDropWeapon(context, caster, target, recipe, matId, effCl, larger, acidic, plasma);
                return;
            }
            ExecuteDropObject(context, caster, target, recipe, matId, effCl, larger, acidic, plasma);
        }

        internal static void ExecuteAlterSingleForAdmixture(
            MechanicsContext context,
            UnitEntityData caster,
            UnitEntityData target,
            SphereAbilityRecipe recipe,
            bool halfVolume,
            bool allowMagical)
        {
            if (context == null || caster?.Descriptor == null || target?.Descriptor == null || recipe == null) return;
            string tk = recipe.TemplateKey;
            if (tk == SphereCreation.TemplateAlterDestroy)
                ExecuteAlterDestroy(context, caster, target, recipe, halfVolume);
            else if (tk == SphereCreation.TemplateAlterRepair)
                ExecuteAlterRepair(context, caster, target, recipe, halfVolume);
            else if (tk == SphereCreation.TemplateAlterMaterial)
                ExecuteAlterMaterial(context, caster, target, recipe, halfVolume, allowMagical);
            else if (tk == SphereCreation.TemplateAlterMaterialBody)
                ExecuteAlterMaterialBody(context, caster, target, recipe);
            else if (tk == SphereCreation.TemplateAlterForge)
                ExecuteAlterForge(context, caster, target, recipe, halfVolume);
            else if (tk == SphereCreation.TemplateAlterSize)
                ExecuteAlterSize(context, caster, target, recipe, halfVolume, allowMagical);
        }

        private static void ExecuteAlterBurstMode(MechanicsContext context, UnitEntityData caster, TargetWrapper target, SphereAbilityRecipe recipe)
        {
            if (!SphereCreation.HasAlteringBurst(caster.Descriptor)) return;
            if (Game.Instance?.State?.Units == null) return;

            bool wide = recipe.HasFlag("BurstWide");
            bool distant = SphereCreation.HasDistantCreation(caster.Descriptor);
            bool halfVolume = !wide;
            bool allowMagical = wide && SphereCreation.HasPotentAlteration(caster.Descriptor);

            int radiusFeet = wide ? 20 : 10;
            float radiusMeters = radiusFeet.Feet().Meters;
            Vector3 center = (distant && target != null)
                ? (target.Unit != null ? target.Unit.Position : target.Point)
                : caster.Position;

            string filter = recipe.GetSelection("BurstTargetFilter", "Both");
            string tk = recipe.TemplateKey;
            foreach (var u in Game.Instance.State.Units.ToArray())
            {
                if (u == null || !u.IsInGame || u.Descriptor?.State == null || u.Descriptor.State.IsDead) continue;
                if (filter == "Ally" && !u.IsAlly(caster)) continue;
                if (filter == "Enemy" && !u.IsEnemy(caster)) continue;
                float corpulence = u.View != null ? u.View.Corpulence : 0f;
                if ((u.Position - center).magnitude > radiusMeters + corpulence) continue;

                if (tk == SphereCreation.TemplateAlterDestroy)
                    ExecuteAlterDestroy(context, caster, u, recipe, halfVolume);
                else if (tk == SphereCreation.TemplateAlterRepair)
                    ExecuteAlterRepair(context, caster, u, recipe, halfVolume);
                else if (tk == SphereCreation.TemplateAlterMaterial)
                    ExecuteAlterMaterial(context, caster, u, recipe, halfVolume, allowMagical);
                else if (tk == SphereCreation.TemplateAlterForge)
                    ExecuteAlterForge(context, caster, u, recipe, halfVolume);
                else if (tk == SphereCreation.TemplateAlterSize)
                    ExecuteAlterSize(context, caster, u, recipe, halfVolume, allowMagical);
            }
        }

        private static bool TryPassLivingFortSaveIfEnemy(MechanicsContext context, UnitEntityData caster, UnitEntityData target)
        {
            if (target == null || caster == null || target.IsAlly(caster)) return false;
            int dc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Creation);
            var save = new RuleSavingThrow(target, SavingThrowType.Fortitude, dc);
            context.TriggerRule(save);
            return save.IsPassed;
        }

        private static void ExecuteAlterDestroy(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe, bool halfVolume = false)
        {
            bool fleshLiving = recipe != null && recipe.HasFlag("FleshLiving") && SphereCreation.HasFleshcraft(caster.Descriptor);
            bool validConstruct = SphereCreation.HasPotentAlteration(caster.Descriptor) && SphereCreation.IsConstruct(target);
            bool validLiving = fleshLiving && SphereCreation.IsLivingCreature(target);
            if (!validConstruct && !validLiving) return;
            if (!SphereCreation.CanAlterObjectSize(caster.Descriptor, SphereCreation.MatWood, target.Descriptor.State.Size, halfVolume))
                return;
            if (validLiving && !validConstruct && TryPassLivingFortSaveIfEnemy(context, caster, target))
                return;
            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            var dmg = new DirectDamage(new DiceFormula(1, DiceType.D6), cl) { IgnoreReduction = true };
            if (context.HasMetamagic(Metamagic.Empower) || recipe.HasMetamagic(Metamagic.Empower)) dmg.EmpowerBonus.Set(1.5f, Metamagic.Empower);
            if (context.HasMetamagic(Metamagic.Maximize) || recipe.HasMetamagic(Metamagic.Maximize)) dmg.CalculationType.Set(DamageCalculationType.Maximized, Metamagic.Maximize);
            context.TriggerRule(new RuleDealDamage(caster, target, new DamageBundle(dmg)));
        }

        private static void ExecuteAlterRepair(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe, bool halfVolume = false)
        {
            bool fleshLiving = recipe != null && recipe.HasFlag("FleshLiving") && SphereCreation.HasFleshcraft(caster.Descriptor);
            bool validConstruct = SphereCreation.HasPotentAlteration(caster.Descriptor) && SphereCreation.IsConstruct(target);
            bool validLiving = fleshLiving && SphereCreation.IsLivingCreature(target);
            if (!validConstruct && !validLiving) return;
            if (!SphereCreation.CanAlterObjectSize(caster.Descriptor, SphereCreation.MatWood, target.Descriptor.State.Size, halfVolume))
                return;
            if (validLiving && !validConstruct && TryPassLivingFortSaveIfEnemy(context, caster, target))
                return;
            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            var heal = new RuleHealDamage(caster, target, new DiceFormula(1, DiceType.D6), cl) { Reason = context };
            if (context.HasMetamagic(Metamagic.Empower) || recipe.HasMetamagic(Metamagic.Empower)) heal.Empower.Set(true, Metamagic.Empower);
            if (context.HasMetamagic(Metamagic.Maximize) || recipe.HasMetamagic(Metamagic.Maximize)) heal.CalculationType.Set(DamageCalculationType.Maximized, Metamagic.Maximize);
            context.TriggerRule(heal);
        }

        private static void ExecuteAlterMaterialBody(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (!SphereCreation.HasMaterialBody(caster.Descriptor)) return;
            if (SphereCreation.AlterMaterialBodyBuff == null) return;

            string matId = recipe.GetSelection("Material", SphereCreation.MatWood);
            if (matId == SphereCreation.MatForce || !SphereCreation.IsMaterialUnlocked(caster.Descriptor, matId))
                matId = SphereCreation.MatWood;

            int effCl = SphereCreation.GetEffectiveCL(caster.Descriptor, matId);
            bool lengthened = recipe.HasFlag("Lengthened")
                && SphereCreation.LengthenedCreationTalent != null
                && caster.Descriptor.HasFact(SphereCreation.LengthenedCreationTalent);
            bool noConc = recipe.HasFlag("NoConcentration");
            bool hasFlesh = SphereCreation.HasFleshcraft(caster.Descriptor);

            var duration = GetDuration(effCl, noConc, lengthened);
            var buff = target.AddBuff(SphereCreation.AlterMaterialBodyBuff, context, duration);
            SphereRuntime.WithComponent<SphereAlterMaterialBodyBuffComponent>(buff, comp => comp.Configure(matId, effCl, hasFlesh));

            if (!noConc && !lengthened && buff != null)
            {
                SphereConcentrationManager.BeginConcentration(
                    caster,
                    context.SourceAbilityContext?.Ability,
                    $"改变：物质躯体（{SphereCreation.MaterialLabel(matId)}）",
                    effCl * 10);
                SphereConcentrationManager.RegisterBuff(caster, buff);
            }
        }

        private static void ExecuteAlterMaterial(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe, bool halfVolume = false, bool allowMagical = true)
        {
            if (!SphereCreation.HasChangeMaterial(caster.Descriptor)) return;
            string matId = recipe.GetSelection("Material", SphereCreation.MatWood);
            if (!SphereCreation.IsMaterialUnlocked(caster.Descriptor, matId))
                matId = SphereCreation.MatWood;
            int effCl = SphereCreation.GetEffectiveCL(caster.Descriptor, matId);
            bool lengthened = recipe.HasFlag("Lengthened")
                && SphereCreation.LengthenedCreationTalent != null
                && caster.Descriptor.HasFact(SphereCreation.LengthenedCreationTalent);
            var duration = GetDuration(effCl, noConc: true, lengthened: lengthened);
            if (SphereCreation.AlterMaterialBuff == null) return;
            string slot = recipe.GetSelection("MaterialSlot", "MainHand");
            foreach (var old in target.Buffs.Enumerable.Where(x => x.Blueprint == SphereCreation.AlterMaterialBuff).ToArray())
            {
                bool sameSlot = false;
                SphereRuntime.WithComponent<SphereAlterMaterialBuffComponent>(old, c => sameSlot = c.Slot == slot);
                if (sameSlot) old.Remove();
            }
            var buff = target.AddBuff(SphereCreation.AlterMaterialBuff, context, duration);
            SphereRuntime.WithComponent<SphereAlterMaterialBuffComponent>(buff, comp => comp.Configure(matId, slot, halfVolume, allowMagical));
        }

        private static void ExecuteAlterForge(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe, bool halfVolume = false)
        {
            if (!SphereCreation.HasForge(caster.Descriptor)) return;
            var targetSize = target.Descriptor.State.Size;
            if (!SphereCreation.CanAlterObjectSize(caster.Descriptor, SphereCreation.MatWood, targetSize, halfVolume))
                return;

            string forgeMode = recipe?.GetSelection("ForgeMode", "Spikes") ?? "Spikes";
            if (forgeMode != "Spikes" && SphereCreation.HasFleshcraft(caster.Descriptor))
            {
                if (forgeMode == "Blind")
                {
                    if (!SphereCreation.IsLivingCreature(target)) return;
                    if (TryPassLivingFortSaveIfEnemy(context, caster, target)) return;
                    if (SphereCreation.AlterForgeBlindBuff != null)
                        target.AddBuff(SphereCreation.AlterForgeBlindBuff, context, null);
                    return;
                }
                if (forgeMode == "CureBlind")
                {
                    if (SphereCreation.AlterForgeBlindBuff != null)
                        target.Buffs.GetBuff(SphereCreation.AlterForgeBlindBuff)?.Remove();
                    foreach (var b in target.Buffs.Enumerable.ToArray())
                    {
                        if (b?.Blueprint?.GetComponents<Kingmaker.UnitLogic.FactLogic.AddCondition>()
                                .Any(c => c.Condition == UnitCondition.Blindness) == true)
                        {
                            b.Remove();
                        }
                    }
                    return;
                }
                if (forgeMode == "ConDamage")
                {
                    if (!SphereCreation.IsLivingCreature(target)) return;
                    if (TryPassLivingFortSaveIfEnemy(context, caster, target)) return;
                    context.TriggerRule(new RuleDealStatDamage(caster, target, StatType.Constitution, new DiceFormula(2, DiceType.D6), 0));
                    return;
                }
            }

            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            // No saving throw: CL (min 1) piercing damage
            var pierce = new PhysicalDamage(new ModifiableDiceFormula(DiceFormula.Zero), cl, PhysicalDamageForm.Piercing);
            context.TriggerRule(new RuleDealDamage(caster, target, new DamageBundle(pierce)));

            if (target.Descriptor.State.IsDead) return;
            bool isFlying = target.Descriptor.State.Features.Flying;
            bool hasFootwear = target.Body?.Feet?.HasItem == true;
            if (!isFlying && hasFootwear && SphereCreation.AlterForgeBuff != null)
            {
                target.AddBuff(SphereCreation.AlterForgeBuff, context, TimeSpan.FromHours(24));
            }
        }

        private static void ExecuteAlterBurst(MechanicsContext context, UnitEntityData caster, TargetWrapper target, SphereAbilityRecipe recipe)
        {
            if (!SphereCreation.HasAlteringBurst(caster.Descriptor)) return;
            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            int dc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Creation);
            int radius = recipe.HasFlag("BurstWide") ? 20 : 10;
            if (!SphereCreation.AlterBurstAreas.TryGetValue(radius, out var areaBp) || areaBp == null)
                return;

            var duration = TimeSpan.FromSeconds(cl * 60.0);
            var area = AreaEffectsController.Spawn(context, areaBp, target, duration);
            if (area == null) return;

            SphereAlterBurstRegistry.Register(area, new SphereAlterBurstState
            {
                CasterLevel = cl,
                DC = dc
            });
        }

        private static void ExecuteAlterSize(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe, bool halfVolume = false, bool allowMagical = true)
        {
            if (!SphereCreation.HasMagnifyMinimize(caster.Descriptor)) return;
            if (SphereCreation.AlterSizeBuff == null) return;

            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            bool isEnlarge = recipe.GetSelection("SizeDir", "Enlarge") != "Reduce";
            bool fleshLiving = recipe.HasFlag("FleshLiving") && SphereCreation.HasFleshcraft(caster.Descriptor);
            bool isCreature = fleshLiving
                || (recipe.GetSelection("SizeTargetMode", "Gear") == "Creature"
                    && (SphereCreation.HasPotentAlteration(caster.Descriptor) || SphereCreation.HasFleshcraft(caster.Descriptor)));
            bool boosted = recipe.HasFlag("SizeBoost");
            bool lengthened = recipe.HasFlag("Lengthened")
                && SphereCreation.LengthenedCreationTalent != null
                && caster.Descriptor.HasFact(SphereCreation.LengthenedCreationTalent);
            int steps = SphereCreation.GetAlterSizeMaxSteps(caster.Descriptor, boosted);
            var duration = GetDuration(cl, noConc: true, lengthened: lengthened);

            if (isCreature)
            {
                if (fleshLiving)
                {
                    if (!SphereCreation.IsLivingCreature(target)) return;
                    if (TryPassLivingFortSaveIfEnemy(context, caster, target)) return;
                }
                Size origSize = target.Descriptor.State.Size;
                if (!SphereCreation.CanAlterObjectSize(caster.Descriptor, SphereCreation.MatWood, origSize, halfVolume))
                    return;
                int delta = isEnlarge ? steps : -steps;
                int targetInt = Math.Max((int)Size.Fine, Math.Min((int)Size.Colossal, (int)origSize + delta));
                Size targetSize = (Size)targetInt;
                if (targetSize == origSize) return;
                var (strD, dexD, conD) = SphereCreation.CalculateSizeStatDelta(origSize, targetSize);
                var buff = target.AddBuff(SphereCreation.AlterSizeBuff, context, duration);
                SphereRuntime.WithComponent<SphereAlterSizeBuffComponent>(buff, comp => comp.ConfigureCreature(origSize, targetSize, strD, dexD, conD));
                return;
            }

            // Gear mode (worn armor & clothing/shirt)
            // Size limit: armor and clothing count as objects of the wearer's size.
            if (!SphereCreation.CanAlterObjectSize(caster.Descriptor, SphereCreation.MatWood, target.Descriptor.State.Size, halfVolume))
                return;

            var armor = target.Body?.Armor?.MaybeArmor;
            var shirt = target.Body?.Shirt?.MaybeItem;
            if (armor == null && shirt == null) return;

            // Without Altering Burst, prioritize armor over clothing when both are equipped.
            // With Altering Burst, affect both armor and clothing simultaneously.
            bool hasBurst = SphereCreation.HasAlteringBurst(caster.Descriptor);
            if (!hasBurst)
            {
                if (armor != null) shirt = null;
            }

            // In burst mode without Potent Alteration + 1 SP, skip magical gear items.
            if (!allowMagical)
            {
                if (armor != null && SphereCreation.IsItemMagical(armor)) armor = null;
                if (shirt != null && SphereCreation.IsItemMagical(shirt)) shirt = null;
                if (armor == null && shirt == null) return;
            }

            bool applyHeavy = false;
            bool disableArmor = false;
            bool disableShirt = false;

            if (armor != null)
            {
                if (SphereCreation.IsItemMagical(armor))
                {
                    // Magical armor becoming too large or too small encumbers wearer (Heavy)
                    applyHeavy = true;
                }
                else if (!isEnlarge)
                {
                    // Non-magical armor shrunk: Strength check DC 12 + material hardness
                    // Failure -> Heavy encumbrance; Success -> lose armor bonuses & effects
                    int dc = 12 + SphereCreation.GetItemHardness(armor);
                    var strCheck = new RuleSkillCheck(target, StatType.Strength, dc);
                    context.TriggerRule(strCheck);
                    if (strCheck.Success) disableArmor = true;
                    else applyHeavy = true;
                }
                else
                {
                    if (steps >= 2) disableArmor = true;
                    else applyHeavy = true;
                }
            }

            if (shirt != null)
            {
                if (SphereCreation.IsItemMagical(shirt))
                {
                    // Magical clothing becoming too large or too small encumbers wearer (Heavy)
                    applyHeavy = true;
                }
                else if (!isEnlarge)
                {
                    // Non-magical clothing shrunk: Strength check DC 12 + material hardness
                    // Failure -> Heavy encumbrance; Success -> lose clothing bonuses & effects
                    int dc = 12 + SphereCreation.GetItemHardness(shirt);
                    var strCheck = new RuleSkillCheck(target, StatType.Strength, dc);
                    context.TriggerRule(strCheck);
                    if (strCheck.Success) disableShirt = true;
                    else applyHeavy = true;
                }
                else
                {
                    if (steps >= 2) disableShirt = true;
                    else applyHeavy = true;
                }
            }

            var gBuff = target.AddBuff(SphereCreation.AlterSizeBuff, context, duration);
            SphereRuntime.WithComponent<SphereAlterSizeBuffComponent>(gBuff, comp => comp.ConfigureGear(applyHeavy, disableArmor, disableShirt));
        }

        private static void ExecuteGas(MechanicsContext context, UnitEntityData caster, TargetWrapper target, SphereAbilityRecipe recipe)
        {
            if (!SphereCreation.HasGaseousGeneration(caster.Descriptor)) return;
            bool larger = recipe.HasFlag("Larger");
            bool noConc = recipe.HasFlag("NoConcentration");
            bool lengthened = recipe.HasFlag("Lengthened");
            bool condensed = recipe.HasFlag("Condensed");
            string gasType = recipe.GetSelection("GasType", SphereCreation.GasSmoke);
            if (!SphereCreation.IsGasTypeUnlocked(caster.Descriptor, gasType))
                gasType = SphereCreation.GasSmoke;

            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            int dc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Creation);
            int maxR = SphereCreation.GetMaxGasRadiusFeet(caster.Descriptor, larger);
            int radius = int.TryParse(recipe.GetSelection("GasRadius", ""), out int pr) && SphereCreation.GasRadiusTiers.Contains(pr)
                ? Math.Min(pr, maxR)
                : maxR;

            if (!SphereCreation.GasAreas.TryGetValue(radius, out var areaBp) || areaBp == null)
                return;

            var duration = GetDuration(cl, noConc, lengthened);
            var area = AreaEffectsController.Spawn(context, areaBp, target, duration);
            if (area == null) return;

            var state = new SphereGasState
            {
                GasType = gasType,
                RadiusFeet = radius,
                Condensed = condensed,
                CasterLevel = cl,
                DC = dc
            };
            SphereGasRegistry.Register(area, state);

            if (!noConc && !lengthened)
            {
                SphereConcentrationManager.BeginConcentration(
                    caster,
                    context.SourceAbilityContext?.Ability,
                    $"创造：气体（{SphereCreation.GasTypeLabel(gasType)}）",
                    cl * 10,
                    onEnded: (_, __) => SphereGasRegistry.CleanupArea(area));
                SphereConcentrationManager.RegisterAreaEffect(caster, area);
            }
        }

        private static void ExecuteAcidSplash(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (!SphereCreation.HasAcidicCreation(caster.Descriptor)) return;
            bool larger = recipe.HasFlag("Larger");
            bool lengthened = recipe.HasFlag("Lengthened");
            bool coverGround = recipe.HasFlag("AcidSplashGround");
            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            int dc = SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Creation);

            // Duration: 1 round/CL, or 10 minutes/CL with Lengthened Creation
            var duration = lengthened
                ? TimeSpan.FromSeconds(cl * 600.0)
                : TimeSpan.FromSeconds(cl * 6.0);

            var save = new RuleSavingThrow(target, SavingThrowType.Reflex, dc);
            context.TriggerRule(save);
            if (!save.IsPassed && SphereCreation.AcidSplashBuff != null)
            {
                var buff = target.AddBuff(SphereCreation.AcidSplashBuff, context, duration);
                SphereRuntime.WithComponent<SphereAcidSplashBuffComponent>(buff, comp => comp.Configure(cl, dc));
            }

            if (coverGround)
            {
                int poolRadius = larger ? 10 : 5;
                if (SphereCreation.AcidPoolAreas.TryGetValue(poolRadius, out var poolBp) && poolBp != null)
                    AreaEffectsController.Spawn(context, poolBp, new TargetWrapper(target), duration);
            }
        }

        private static void ExecutePlasmaCurrent(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe)
        {
            if (!SphereCreation.HasPlasmaProduction(caster.Descriptor)) return;
            bool larger = recipe.HasFlag("Larger")
                && SphereCreation.LargerCreationTalent != null
                && caster.Descriptor.HasFact(SphereCreation.LargerCreationTalent);
            int cl = Math.Max(1, SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Creation));
            int currentDice = SphereCreation.GetPlasmaCurrentDiceCount(cl, larger);
            var castStat = SpheresRules.GetCastingAbility(caster.Descriptor);
            float jumpMeters = 5f.Feet().Meters;

            var firstProjBp = SphereCreation.ChainLightningFirstProjectile;
            var jumpProjBp = SphereCreation.ChainLightningJumpProjectile ?? firstProjBp;
            var rayWeaponBp = Kingmaker.Blueprints.Root.BlueprintRoot.Instance?.SystemMechanics?.RayWeapon;
            var rayWeapon = rayWeaponBp != null
                ? rayWeaponBp.CreateEntity<ItemEntityWeapon>()
                : caster.Body.EmptyHandWeapon;

            var usedTargets = new HashSet<UnitEntityData> { target };
            UnitEntityData currentLauncher = caster;
            UnitEntityData currentTarget = target;

            while (currentTarget != null && currentDice > 0)
            {
                var projBp = ReferenceEquals(currentLauncher, caster) ? firstProjBp : jumpProjBp;
                if (projBp != null && Game.Instance?.ProjectileController != null)
                {
                    var proj = Game.Instance.ProjectileController.Launch(currentLauncher, currentTarget, projBp);
                    if (proj != null)
                        proj.IsFirstProjectile = ReferenceEquals(currentLauncher, caster);
                }

                var atkRule = new RuleAttackRoll(caster, currentTarget, rayWeapon, 0)
                {
                    AttackType = AttackType.RangedTouch
                };
                using (ContextData<AttackBonusStatReplacement>.Request().Setup(castStat))
                    context.TriggerRule(atkRule);
                atkRule.ConsumeMirrorImageIfNecessary();

                if (!atkRule.IsHit)
                    break;

                var elec = new EnergyDamage(new DiceFormula(currentDice, DiceType.D6), DamageEnergyType.Electricity);
                var deal = new RuleDealDamage(caster, currentTarget, new DamageBundle(elec));
                context.TriggerRule(deal);
                if (deal.Result <= 0)
                    break;

                currentDice -= 1;
                if (currentDice <= 0 || Game.Instance?.State?.Units == null)
                    break;

                UnitEntityData nextTarget = null;
                float bestDist = float.MaxValue;
                var originPos = currentTarget.Position;
                foreach (var unit in Game.Instance.State.Units)
                {
                    if (unit == null || !unit.IsInGame || unit.Descriptor.State.IsDead || usedTargets.Contains(unit)) continue;
                    if (!caster.IsEnemy(unit)) continue;
                    float dist = Math.Max(0f, (unit.Position - originPos).magnitude - unit.Corpulence - currentTarget.Corpulence);
                    if (dist <= jumpMeters && dist < bestDist)
                    {
                        bestDist = dist;
                        nextTarget = unit;
                    }
                }
                if (nextTarget == null)
                    break;

                usedTargets.Add(nextTarget);
                currentLauncher = currentTarget;
                currentTarget = nextTarget;
            }
        }

        private static TimeSpan? GetDuration(int effCl, bool noConc, bool lengthened)
        {
            if (lengthened) return TimeSpan.FromSeconds(effCl * 3600.0);
            return TimeSpan.FromSeconds(effCl * 60.0);
        }

        private static ItemEntityWeapon CreateTempWeaponEntity(
            MechanicsContext context, WeaponCategory cat, string matId, bool acidic, bool plasma, out int volumeQuarters)
        {
            volumeQuarters = SphereCreation.VolSmall;
            if (!SpiritWeaponForms.NativeItems.TryGetValue(cat, out string itemGuid))
                return null;
            var bpWeapon = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(itemGuid));
            if (bpWeapon == null) return null;

            volumeQuarters = SphereCreation.GetWeaponVolumeQuarters(bpWeapon.Type);
            var item = new ItemEntityWeapon(bpWeapon);
            var matEnch = SphereCreation.GetMaterialEnchantment(matId);
            if (matEnch != null) item.AddEnchantment(matEnch, context, null);
            if (acidic && SphereEnhancement.CorrosiveEnchant != null)
                item.AddEnchantment(SphereEnhancement.CorrosiveEnchant, context, null);
            if (plasma && SphereEnhancement.FlamingEnchant != null)
                item.AddEnchantment(SphereEnhancement.FlamingEnchant, context, null);
            return item;
        }

        private static void ExecuteTempEquip(
            MechanicsContext context, UnitEntityData caster, UnitEntityData target,
            SphereAbilityRecipe recipe, string matId, int effCl, bool larger,
            bool noConc, bool lengthened, bool acidic, bool plasma)
        {
            int maxVol = SphereCreation.GetMaxVolumeQuarters(caster.Descriptor, matId, larger);
            int remainingVol = maxVol;
            bool hasDivided = SphereCreation.HasDividedCreation(caster.Descriptor);
            bool mainIsNonTwoHanded = false;
            var createdItems = new List<ItemEntity>();

            // 1. Main-hand weapon
            string mainCatStr = recipe.GetSelection("WeaponCategory", "");
            if (!string.IsNullOrEmpty(mainCatStr) && mainCatStr != "None" && Enum.TryParse(mainCatStr, out WeaponCategory mainCat))
            {
                var mainWeapon = CreateTempWeaponEntity(context, mainCat, matId, acidic, plasma, out int wVol);
                if (mainWeapon != null && wVol <= remainingVol)
                {
                    mainIsNonTwoHanded = mainWeapon.Blueprint?.Type?.IsTwoHanded != true;
                    remainingVol -= wVol;
                    bool inserted = false;
                    if (target.Body?.PrimaryHand != null && !target.Body.PrimaryHand.HasItem)
                    {
                        using (ContextData<ItemEntity.CanBeEquippedForce>.Request())
                            inserted = target.Body.PrimaryHand.InsertItem(mainWeapon);
                    }
                    if (!inserted && target.Inventory != null)
                        target.Inventory.Add(mainWeapon);
                    createdItems.Add(mainWeapon);
                }
            }

            // 2. Off-hand weapon or shield
            // Without Divided Creation, only 1 item may be created total.
            // With Divided Creation, a second one-handed/light weapon may be created alongside a non-two-handed main-hand weapon.
            string offHandStr = recipe.GetSelection("OffHandItem", "None");
            bool allowOffHand = createdItems.Count == 0
                || (hasDivided && mainIsNonTwoHanded && !string.IsNullOrEmpty(offHandStr) && offHandStr.StartsWith("W:", StringComparison.Ordinal));
            if (allowOffHand && !string.IsNullOrEmpty(offHandStr) && offHandStr != "None")
            {
                if (offHandStr.StartsWith("S:", StringComparison.Ordinal)
                    && SphereCreation.TryGetShieldEntry(offHandStr.Substring(2), out var shieldEntry)
                    && shieldEntry.VolumeQuarters <= remainingVol)
                {
                    var bpShield = ResourcesLibrary.TryGetBlueprint<BlueprintItemShield>(BlueprintGuid.Parse(shieldEntry.Guid));
                    if (bpShield != null)
                    {
                        var shield = new ItemEntityShield(bpShield);
                        var armorEnch = SphereCreation.GetArmorMaterialEnchantment(matId, bpShield.ArmorComponent);
                        if (armorEnch != null && shield.ArmorComponent != null)
                            shield.ArmorComponent.AddEnchantment(armorEnch, context, null);
                        if (shield.WeaponComponent != null)
                        {
                            var matEnch = SphereCreation.GetMaterialEnchantment(matId);
                            if (matEnch != null) shield.WeaponComponent.AddEnchantment(matEnch, context, null);
                            if (acidic && SphereEnhancement.CorrosiveEnchant != null)
                                shield.WeaponComponent.AddEnchantment(SphereEnhancement.CorrosiveEnchant, context, null);
                            if (plasma && SphereEnhancement.FlamingEnchant != null)
                                shield.WeaponComponent.AddEnchantment(SphereEnhancement.FlamingEnchant, context, null);
                        }

                        remainingVol -= shieldEntry.VolumeQuarters;
                        bool inserted = false;
                        if (target.Body?.SecondaryHand != null && !target.Body.SecondaryHand.HasItem)
                        {
                            using (ContextData<ItemEntity.CanBeEquippedForce>.Request())
                                inserted = target.Body.SecondaryHand.InsertItem(shield);
                        }
                        if (!inserted && target.Inventory != null)
                            target.Inventory.Add(shield);
                        createdItems.Add(shield);
                    }
                }
                else if (offHandStr.StartsWith("W:", StringComparison.Ordinal)
                         && Enum.TryParse(offHandStr.Substring(2), out WeaponCategory offCat))
                {
                    var offWeapon = CreateTempWeaponEntity(context, offCat, matId, acidic, plasma, out int owVol);
                    if (offWeapon != null && owVol <= remainingVol)
                    {
                        remainingVol -= owVol;
                        bool inserted = false;
                        if (target.Body?.SecondaryHand != null && !target.Body.SecondaryHand.HasItem)
                        {
                            using (ContextData<ItemEntity.CanBeEquippedForce>.Request())
                                inserted = target.Body.SecondaryHand.InsertItem(offWeapon);
                        }
                        if (!inserted && target.Inventory != null)
                            target.Inventory.Add(offWeapon);
                        createdItems.Add(offWeapon);
                    }
                }
            }

            // 3. Armor (Medium = 8 quarters) — only if nothing else was created
            string armorId = recipe.GetSelection("ArmorItem", "None");
            if (createdItems.Count == 0
                && !string.IsNullOrEmpty(armorId) && armorId != "None"
                && SphereCreation.TryGetArmorEntry(armorId, out var armorEntry)
                && SphereCreation.VolMedium <= remainingVol)
            {
                var bpArmor = ResourcesLibrary.TryGetBlueprint<BlueprintItemArmor>(BlueprintGuid.Parse(armorEntry.Guid));
                if (bpArmor != null)
                {
                    var armor = new ItemEntityArmor(bpArmor);
                    var armorEnch = SphereCreation.GetArmorMaterialEnchantment(matId, bpArmor);
                    if (armorEnch != null) armor.AddEnchantment(armorEnch, context, null);

                    remainingVol -= SphereCreation.VolMedium;
                    bool inserted = false;
                    if (target.Body?.Armor != null && !target.Body.Armor.HasItem)
                    {
                        using (ContextData<ItemEntity.CanBeEquippedForce>.Request())
                            inserted = target.Body.Armor.InsertItem(armor);
                    }
                    if (!inserted && target.Inventory != null)
                        target.Inventory.Add(armor);
                    createdItems.Add(armor);
                }
            }

            if (createdItems.Count == 0) return;

            var duration = GetDuration(effCl, noConc, lengthened);
            var buff = target.AddBuff(SphereCreation.TempEquipmentBuff, context, duration);
            SphereRuntime.WithComponent<SphereTempEquipmentBuffComponent>(buff, comp =>
            {
                foreach (var it in createdItems) comp.RegisterItem(it);
            });

            if (!noConc && !lengthened && buff != null)
            {
                SphereConcentrationManager.BeginConcentration(caster, context.SourceAbilityContext?.Ability, "创造：临时装备", effCl * 10);
                SphereConcentrationManager.RegisterBuff(caster, buff);
            }
        }

        private static void ExecuteTempAmmo(
            MechanicsContext context, UnitEntityData caster, UnitEntityData target,
            string matId, int effCl, bool larger, bool noConc, bool lengthened, bool acidic, bool plasma)
        {
            var duration = GetDuration(effCl, noConc, lengthened);
            var buff = target.AddBuff(SphereCreation.TempAmmoBuff, context, duration);
            SphereRuntime.WithComponent<SphereTempAmmoBuffComponent>(buff, comp => comp.Configure(
                matId,
                SphereCreation.GetAmmoChargeCount(caster.Descriptor, matId, larger),
                acidic,
                plasma));
            if (!noConc && !lengthened && buff != null)
            {
                SphereConcentrationManager.BeginConcentration(caster, context.SourceAbilityContext?.Ability, "创造：临时弹药", effCl * 10);
                SphereConcentrationManager.RegisterBuff(caster, buff);
            }
        }

        private static void ExecuteDropObject(
            MechanicsContext context, UnitEntityData caster, UnitEntityData target,
            SphereAbilityRecipe recipe, string matId, int effCl, bool larger, bool acidic, bool plasma)
        {
            var (objSize, count) = SphereCreation.ResolveDropObjectSizeAndCount(caster.Descriptor, recipe, matId, effCl, larger);
            var (baseRolls, baseDice) = SphereCreation.GetDropObjectBaseDice(objSize);
            int matMult = SphereCreation.GetDropMaterialMultiplier(matId);
            int heightMult = SphereCreation.GetDropHeightMultiplier(caster.Descriptor);
            int totalRolls = Math.Min(20, baseRolls * matMult * heightMult);

            bool vsTouch = (int)objSize >= (int)(target.State?.Size ?? Size.Medium);
            bool allowRangedFeats = !vsTouch && SphereCreation.HasPrecisionBombardment(caster.Descriptor);
            bool isAttackAction = allowRangedFeats && count == 1 &&
                context.SourceAbilityContext?.Ability?.ActionType == Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Standard;
            var castStat = SpheresRules.GetCastingAbility(caster.Descriptor);
            float splashFeet = SphereCreation.GetSplashRadiusFeet(objSize);
            float splashMeters = splashFeet > 0f ? splashFeet.Feet().Meters : 0f;
            int halfRolls = Math.Max(1, totalRolls / 2);

            for (int i = 0; i < count; i++)
            {
                int idx = i;
                var dropWeapon = SphereCreation.DropObjectWeapon != null
                    ? new ItemEntityWeapon(SphereCreation.DropObjectWeapon)
                    : caster.Body.EmptyHandWeapon;

                void ResolveHit()
                {
                    if (caster?.Descriptor == null || target?.Descriptor == null) return;
                    if (target.Descriptor.State.IsDead) return;

                    // Attack roll using Casting Ability Modifier; touch AC if object size >= target size.
                    // Without Precision Bombardment (or when targeting touch AC), suppress caster ranged feats/bonuses.
                    RuleAttackRoll atkRule;
                    if (allowRangedFeats)
                    {
                        var weaponAtk = new RuleAttackWithWeapon(caster, target, dropWeapon, 0)
                        {
                            IsFullAttack = !isAttackAction,
                            ExtraAttack = !isAttackAction,
                            IsFirstAttack = (idx == 0),
                            ReplaceAttackType = true,
                            AttackTypeReplacement = AttackType.Ranged
                        };
                        using (ContextData<AttackBonusStatReplacement>.Request().Setup(castStat))
                        using (new CreationDropWeaponScope(dropWeapon, heightMult: 1, allowRangedFeats: true))
                            context.TriggerRule(weaponAtk);
                        atkRule = weaponAtk.AttackRoll;
                        if (atkRule == null || !atkRule.IsHit) return;
                    }
                    else
                    {
                        atkRule = new RuleAttackRoll(caster, target, dropWeapon, 0)
                        {
                            AttackType = vsTouch ? AttackType.RangedTouch : AttackType.Ranged
                        };
                        using (ContextData<AttackBonusStatReplacement>.Request().Setup(castStat))
                        using (new CreationDropWeaponScope(dropWeapon, heightMult: 1, allowRangedFeats: false))
                            context.TriggerRule(atkRule);
                        if (!atkRule.IsHit) return;
                    }

                    var dmgBundle = BuildDropDamageBundle(totalRolls, baseDice, matId, acidic, plasma);
                    var dealRule = new RuleDealDamage(caster, target, dmgBundle)
                    {
                        DisableSneakDamage = !allowRangedFeats
                    };
                    using (new CreationDropWeaponScope(dropWeapon, heightMult: 1, allowRangedFeats))
                        context.TriggerRule(dealRule);

                    // Splash damage for Large or larger objects
                    if (splashMeters > 0f && Game.Instance?.State?.Units != null)
                    {
                        foreach (var other in Game.Instance.State.Units.ToArray())
                        {
                            if (other == null || other == target || !other.IsInGame || other.Descriptor.State.IsDead) continue;
                            if (!caster.IsEnemy(other)) continue;
                            if ((other.Position - target.Position).magnitude > splashMeters + other.View.Corpulence) continue;
                            var splashBundle = BuildDropDamageBundle(halfRolls, baseDice, matId, false, false);
                            context.TriggerRule(new RuleDealDamage(caster, other, splashBundle) { DisableSneakDamage = true });
                        }
                    }
                }

                // Launch visual rock projectile with material tint and elemental FX; resolve attack/damage on hit
                if (SphereCreation.RockProjectile != null && Game.Instance?.ProjectileController != null)
                {
                    var proj = Game.Instance.ProjectileController.Launch(caster, target, SphereCreation.RockProjectile);
                    if (proj != null)
                    {
                        proj.IsFirstProjectile = (idx == 0);
                        CreationProjectileVisuals.ApplyRockVisual(proj, objSize, matId, acidic, plasma);
                        proj.Callback = _ => ResolveHit();
                        continue;
                    }
                }

                ResolveHit();
            }
        }

        private static DamageBundle BuildDropDamageBundle(int rolls, DiceType dice, string matId, bool acidic, bool plasma)
        {
            var bundle = new DamageBundle();
            var desc = new DamageTypeDescription
            {
                Type = DamageType.Physical,
                Physical = new DamageTypeDescription.PhysicalData
                {
                    Form = PhysicalDamageForm.Bludgeoning | PhysicalDamageForm.Piercing | PhysicalDamageForm.Slashing
                }
            };
            var phys = new PhysicalDamage(new ModifiableDiceFormula(new DiceFormula(rolls, dice)), 0,
                desc.Physical.Form);
            if (matId == SphereCreation.MatColdIron) phys.AddMaterial(PhysicalDamageMaterial.ColdIron);
            else if (matId == SphereCreation.MatSilver || matId == SphereCreation.MatMithral) phys.AddMaterial(PhysicalDamageMaterial.Silver);
            else if (matId == SphereCreation.MatAdamantine) phys.AddMaterial(PhysicalDamageMaterial.Adamantite);
            else if (matId == SphereCreation.MatForce) phys.Reality |= DamageRealityType.Ghost;
            bundle.Add(phys);

            if (acidic) bundle.Add(new EnergyDamage(new DiceFormula(1, DiceType.D6), DamageEnergyType.Acid));
            if (plasma) bundle.Add(new EnergyDamage(new DiceFormula(1, DiceType.D6), DamageEnergyType.Fire));
            return bundle;
        }

        private static void ExecuteDropWeapon(
            MechanicsContext context, UnitEntityData caster, UnitEntityData target,
            SphereAbilityRecipe recipe, string matId, int effCl, bool larger, bool acidic, bool plasma)
        {
            string catStr = recipe.GetSelection("WeaponCategory", WeaponCategory.Quarterstaff.ToString());
            if (!Enum.TryParse(catStr, out WeaponCategory cat))
                cat = WeaponCategory.Quarterstaff;
            if (!SpiritWeaponForms.NativeItems.TryGetValue(cat, out string itemGuid))
                SpiritWeaponForms.NativeItems.TryGetValue(WeaponCategory.Quarterstaff, out itemGuid);
            if (string.IsNullOrEmpty(itemGuid)) return;

            var bpWeapon = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(itemGuid));
            if (bpWeapon == null) return;

            int count = SphereCreation.ResolveDropWeaponCount(caster.Descriptor, bpWeapon, matId, larger, recipe);

            // Use weapon's own damage dice, crit range/mult, and WeaponCategory for feats; height multiplier applies to base physical dice
            var castStat = SpheresRules.GetCastingAbility(caster.Descriptor);
            int heightMult = SphereCreation.GetDropHeightMultiplier(caster.Descriptor);
            var matEnch = SphereCreation.GetMaterialEnchantment(matId);

            bool allowRangedFeats = SphereCreation.HasPrecisionBombardment(caster.Descriptor);
            bool isAttackAction = allowRangedFeats && count == 1 &&
                context.SourceAbilityContext?.Ability?.ActionType == Kingmaker.UnitLogic.Commands.Base.UnitCommand.CommandType.Standard;

            for (int i = 0; i < count; i++)
            {
                if (target.Descriptor.State.IsDead) break;

                int idx = i;
                var weapon = new ItemEntityWeapon(bpWeapon);
                if (matEnch != null) weapon.AddEnchantment(matEnch, context, null);
                if (acidic && SphereEnhancement.CorrosiveEnchant != null)
                    weapon.AddEnchantment(SphereEnhancement.CorrosiveEnchant, context, null);
                if (plasma && SphereEnhancement.FlamingEnchant != null)
                    weapon.AddEnchantment(SphereEnhancement.FlamingEnchant, context, null);

                void ResolveWeaponHit()
                {
                    if (caster?.Descriptor == null || target?.Descriptor == null) return;
                    if (target.Descriptor.State.IsDead) return;

                    var atk = new RuleAttackWithWeapon(caster, target, weapon, 0)
                    {
                        IsFullAttack = !isAttackAction,
                        ExtraAttack = !isAttackAction,
                        IsFirstAttack = (idx == 0)
                    };
                    using (ContextData<AttackBonusStatReplacement>.Request().Setup(castStat))
                    using (new CreationDropWeaponScope(weapon, heightMult, allowRangedFeats))
                        context.TriggerRule(atk);
                }

                // Visual projectile with attached weapon model (fallback to Halberd projectile); resolve attack/damage on hit
                if (SphereCreation.HalberdProjectile != null && Game.Instance?.ProjectileController != null)
                {
                    var proj = Game.Instance.ProjectileController.Launch(caster, target, SphereCreation.HalberdProjectile);
                    if (proj != null)
                    {
                        proj.IsFirstProjectile = (idx == 0);
                        CreationProjectileVisuals.AttachWeaponModel(proj, bpWeapon, matId);
                        proj.Callback = _ => ResolveWeaponHit();
                        continue;
                    }
                }

                ResolveWeaponHit();
            }
        }
    }

    // ---------- Workbench Provider ----------

    internal sealed class CreationWorkbenchProvider : ISphereWorkbenchProvider
    {
        public string SphereId => SphereIds.Creation;
        public string DisplayName => "创造魔域";

        public bool IsUnlocked(UnitDescriptor unit) => SpheresCore.HasCreationSphere(unit);

        public SphereAbilityRecipe CreateDefaultRecipe() => SphereCreation.CreateDefaultRecipe();

        public void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereCreation.NormalizeRecipe(unit, recipe);

        public IReadOnlyList<WorkbenchTemplateOption> GetTemplates(UnitDescriptor unit)
        {
            var list = new List<WorkbenchTemplateOption>
            {
                new WorkbenchTemplateOption(SphereCreation.TemplateEquip, "临时装备", "为目标创造 1 件临时非魔法装备；拥有「分离创造」时可同时创造两把单手或轻型武器（可不同）。", "创造"),
                new WorkbenchTemplateOption(SphereCreation.TemplateAmmo, "临时弹药", "为目标非投掷远程武器提供临时弹药（默认 1 次攻击；拥有「分离创造」后次数 = 体积上限微型物体数）。", "创造"),
                new WorkbenchTemplateOption(SphereCreation.TemplateDropObject, "坠落造物", "投落普通物体砸向敌人（钝击/穿刺/挥砍混合，吃材质与高度倍率，大型带溅射）。", "创造"),
                new WorkbenchTemplateOption(SphereCreation.TemplateDropWeapon, "坠落武器", "创造指定武器并砸向敌人（使用武器自身伤害骰、重击范围与倍率，吃高度倍率；通常不吃远程攻击专长/增益，需「精准轰炸」方可联动）。", "创造")
            };
            if (SphereCreation.HasGaseousGeneration(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateGas, "气体", "在目标点创造可自选半径的气体（烟雾/强酸/毒气/易燃），支持浓缩 (+1 SP)。", "创造"));
            if (SphereCreation.HasAcidicCreation(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAcidSplash, "泼酸", "向目标泼洒强酸（2 SP，反射无效，失败每轮 1d6+1d6/2CL 酸蚀，每轮反射清除）；可选 +1 SP 兼覆脚下酸池。", "创造"));
            if (SphereCreation.HasPlasmaProduction(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplatePlasmaCurrent, "电流", "释放非魔法电流（1 SP，远程接触 1d6/2CL，扩大创造 +1 SP 为 1d6/CL，连锁 5 尺内其他敌人且每次传递 -1d6）。", "创造"));
            if (SphereCreation.HasPotentAlteration(unit))
            {
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterDestroy, "摧毁", "（强效变化，1 SP）仅对构装体生效，造成 1d6 + CL 伤害。", "改变"));
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterRepair, "修复", "（强效变化，1 SP）仅对构装体生效，修复 1d6 + CL 生命值。", "改变"));
            }
            if (SphereCreation.HasChangeMaterial(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterMaterial, "变更材质", "（1 SP）选择主手武器、副手武器、盔甲或盾牌，临时改变该件装备的材质。", "改变"));
            if (SphereCreation.HasForge(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterForge, "塑形", "（1 SP，无豁免）使敌人装备长刺造成 CL（最低 1）穿刺伤害；非飞行且足部有装备时移速减半（24h 或受治疗清除）。", "改变"));
            if (SphereCreation.HasAlteringBurst(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterBurst, "改变爆发", "（1 SP）10 尺（+1 SP 扩至 20 尺）地面尖刺困难地形，范围内敌人每轮反射豁免否则受 CL（最低 1）穿刺伤害，非飞行敌人受伤后移速减半（24h 或受治疗清除）。", "改变"));
            if (SphereCreation.HasMagnifyMinimize(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterSize, "放大/缩小", "（1 SP，1 分钟/CL）放大或缩小目标穿戴的盔甲/衣物；拥有「强效变化」或「血肉塑造」时可改为直接改变生物体型。", "改变"));
            if (SphereCreation.HasMaterialBody(unit))
                list.Add(new WorkbenchTemplateOption(SphereCreation.TemplateAlterMaterialBody, "物质躯体", "（1 SP，专注 1 分钟/CL）将自愿生物皮肤转化为固体材质（不含力场），获得硬度 DR、天生武器材质与特殊材质效果。", "改变"));
            return list;
        }

        public IReadOnlyList<WorkbenchChoiceGroup> GetChoiceGroups(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var groups = new List<WorkbenchChoiceGroup>();

            string tk = recipe?.TemplateKey;
            if (tk == SphereCreation.TemplateAlterMaterial)
                groups.Add(new WorkbenchChoiceGroup("MaterialSlot", "变更材质部位", false, "", new List<WorkbenchOptionItem>
                {
                    new WorkbenchOptionItem("MainHand", "主手武器", "仅改变主手武器。"),
                    new WorkbenchOptionItem("OffHand", "副手武器", "仅改变副手武器，不包括盾牌。"),
                    new WorkbenchOptionItem("Armor", "盔甲", "仅改变穿戴的盔甲。"),
                    new WorkbenchOptionItem("Shield", "盾牌", "同时改变盾牌的防具和盾击部件。")
                }));

            if (tk == SphereCreation.TemplateAlterForge)
            {
                if (SphereCreation.HasFleshcraft(unit))
                {
                    groups.Add(new WorkbenchChoiceGroup("ForgeMode", "塑形模式", false, "", new List<WorkbenchOptionItem>
                    {
                        new WorkbenchOptionItem("Spikes", "装备长刺（默认）", "无豁免造成 CL（最低 1）穿刺伤害；非飞行且足部有装备时移速减半（24h 或受治疗清除）。"),
                        new WorkbenchOptionItem("Blind", "施加目盲（血肉塑造）", "仅对活体生物生效（敌人强韧豁免无效）：永久目盲，并无效化盲感与盲视。"),
                        new WorkbenchOptionItem("CureBlind", "治愈目盲（血肉塑造）", "移除目标身上的目盲状态（含血肉目盲）。"),
                        new WorkbenchOptionItem("ConDamage", "体质伤害（血肉塑造）", "仅对活体生物生效（敌人强韧豁免无效）：造成 2d6 点体质伤害。")
                    }));
                }
                return groups;
            }

            if (tk == SphereCreation.TemplateAlterMaterialBody)
            {
                var bodyMatItems = new List<WorkbenchOptionItem>();
                foreach (var matId in SphereCreation.AllMaterials)
                {
                    if (matId == SphereCreation.MatForce) continue;
                    if (!SphereCreation.IsMaterialUnlocked(unit, matId)) continue;
                    string matLabel = SphereCreation.MaterialLabel(matId);
                    bodyMatItems.Add(new WorkbenchOptionItem(
                        matId, matLabel, SphereCreation.MaterialDescription(matId),
                        groupKey: "AllMaterials", groupLabel: "可选材质", subLabel: matLabel));
                }
                groups.Add(new WorkbenchChoiceGroup("Material", "皮肤材质", false, "", bodyMatItems));
                return groups;
            }

            if (tk == SphereCreation.TemplateAcidSplash || tk == SphereCreation.TemplatePlasmaCurrent
                || tk == SphereCreation.TemplateAlterDestroy || tk == SphereCreation.TemplateAlterRepair
                || tk == SphereCreation.TemplateAlterBurst)
            {
                return groups;
            }

            if (tk == SphereCreation.TemplateAlterSize)
            {
                groups.Add(new WorkbenchChoiceGroup("SizeDir", "变化方向", false, "", new List<WorkbenchOptionItem>
                {
                    new WorkbenchOptionItem("Enlarge", "放大", "使目标或穿戴装备增大体型等级。"),
                    new WorkbenchOptionItem("Reduce", "缩小", "使目标或穿戴装备缩小体型等级。")
                }));
                var modeItems = new List<WorkbenchOptionItem>
                {
                    new WorkbenchOptionItem("Gear", "穿戴盔甲/衣物", "需目标护甲或衣物栏有装备（均装备时优先护甲，拥有改变爆发时同时生效）：魔法护甲/衣物重载；非魔法过小做 DC 12+材质硬度 力量检定（失败重载，成功失效）；非魔法过大重载（≥2 级失效）。")
                };
                if (SphereCreation.HasPotentAlteration(unit) || SphereCreation.HasFleshcraft(unit))
                    modeItems.Add(new WorkbenchOptionItem("Creature", "生物体型（强效变化/血肉塑造）", "直接调整符合条件的生物体型，并按每级经过的体型逐级叠加力量/敏捷/体质调整。"));
                groups.Add(new WorkbenchChoiceGroup("SizeTargetMode", "作用对象", false, "", modeItems));
                return groups;
            }

            if (recipe?.TemplateKey == SphereCreation.TemplateGas)
            {
                var gasItems = new List<WorkbenchOptionItem>();
                foreach (var gt in SphereCreation.AllGasTypes)
                {
                    if (!SphereCreation.IsGasTypeUnlocked(unit, gt)) continue;
                    gasItems.Add(new WorkbenchOptionItem(gt, SphereCreation.GasTypeLabel(gt), SphereCreation.GasTypeDescription(gt)));
                }
                groups.Add(new WorkbenchChoiceGroup("GasType", "气体类型", false, "", gasItems));

                bool larger = recipe.HasFlag("Larger");
                int maxR = SphereCreation.GetMaxGasRadiusFeet(unit, larger);
                var radiusItems = new List<WorkbenchOptionItem>();
                foreach (var r in SphereCreation.GasRadiusTiers)
                {
                    if (r > maxR) continue;
                    radiusItems.Add(new WorkbenchOptionItem(r.ToString(), $"{r} 尺", $"创造半径为 {r} 尺的圆形气体区域（当前上限 {maxR} 尺）。"));
                }
                groups.Add(new WorkbenchChoiceGroup("GasRadius", "气体半径", false, "", radiusItems));
                return groups;
            }

            var matItems = new List<WorkbenchOptionItem>();
            foreach (var matId in SphereCreation.AllMaterials)
            {
                if (matId == SphereCreation.MatDjezet) continue; // Djezet is Material Body only
                if (!SphereCreation.IsMaterialUnlocked(unit, matId)) continue;
                string matLabel = SphereCreation.MaterialLabel(matId);
                matItems.Add(new WorkbenchOptionItem(
                    matId, matLabel, SphereCreation.MaterialDescription(matId),
                    groupKey: "AllMaterials", groupLabel: "可选材质", subLabel: matLabel));
            }
            groups.Add(new WorkbenchChoiceGroup("Material", "材质", false, "", matItems));

            if (recipe?.TemplateKey == SphereCreation.TemplateDropObject
                && SphereCreation.DividedCreationTalent != null
                && unit != null
                && unit.HasFact(SphereCreation.DividedCreationTalent))
            {
                string mat = recipe.GetSelection("Material", SphereCreation.MatWood);
                bool larger = recipe.HasFlag("Larger");
                int effCl = SphereCreation.GetEffectiveCL(unit, mat);
                int maxSmall = Math.Max(1, effCl) * (larger ? 2 : 1);
                Size maxSize = SphereCreation.GetDropObjectSize(effCl, larger);

                var sizeItems = new List<WorkbenchOptionItem>
                {
                    new WorkbenchOptionItem("Max", $"最大单物体（{SphereCreation.SizeLabel(maxSize)} ×1）",
                        "不拆分，投落当前体积上限对应的单个最大物体。")
                };
                foreach (var sz in SphereCreation.DropObjectSizes)
                {
                    int unitSmall = SphereCreation.GetSizeInSmallObjects(sz);
                    if (unitSmall > maxSmall) continue;
                    int cnt = Math.Max(1, maxSmall / unitSmall);
                    if (cnt <= 1) continue;
                    if (recipe.HasFlag("SingleDrop")) cnt = 1;
                    sizeItems.Add(new WorkbenchOptionItem(
                        sz.ToString(),
                        $"{SphereCreation.SizeLabel(sz)} ×{cnt}",
                        cnt == 1 ? "只创造并投落一件该体型的造物。" : $"拆分为 {cnt} 个{SphereCreation.SizeLabel(sz)}物体依次投落，分别进行攻击检定（无数量上限）。"));
                }
                if (sizeItems.Count > 1)
                    groups.Add(new WorkbenchChoiceGroup("DropSize", "分离创造：单物体体型", false, "", sizeItems));
            }

            if (recipe?.TemplateKey == SphereCreation.TemplateEquip || recipe?.TemplateKey == SphereCreation.TemplateDropWeapon)
            {
                string mat = recipe.GetSelection("Material", SphereCreation.MatWood);
                bool larger = recipe.HasFlag("Larger");
                bool allowMetal = SphereCreation.IsMetalUnlocked(unit, mat);
                bool isEquip = recipe.TemplateKey == SphereCreation.TemplateEquip;
                var weapItems = new List<WorkbenchOptionItem>();
                foreach (var kv in SpiritWeaponForms.NativeItems)
                {
                    var bp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(kv.Value));
                    if (bp?.Type == null) continue;
                    bool isWood = SphereCreation.IsWoodOrNonMetalWeapon(kv.Key, bp.Type);
                    if (!allowMetal && !isWood) continue;
                    var (gKey, gLabel) = SphereCreation.GetWeaponClassificationGroup(bp.Type);
                    string wName = SphereCreation.GetDefaultWeaponCategoryName(kv.Key);
                    string stats = SphereCreation.FormatWeaponStats(bp);
                    if (isEquip)
                    {
                        weapItems.Add(new WorkbenchOptionItem(
                            kv.Key.ToString(),
                            wName,
                            $"等效体积：{SphereCreation.GetWeaponVolumeQuarters(bp.Type) / 4f:0.##} 小型物体 ｜ 伤害/重击：{stats}",
                            groupKey: gKey, groupLabel: gLabel, subLabel: wName,
                            icon: bp.Icon));
                    }
                    else
                    {
                        int dropCount = SphereCreation.ResolveDropWeaponCount(unit, bp, mat, larger, recipe);
                        weapItems.Add(new WorkbenchOptionItem(
                            kv.Key.ToString(),
                            $"{wName}（{stats}）",
                            $"伤害骰与重击：{stats} ｜ 当前可投落数量：{dropCount} 发 ｜ 等效体积：{SphereCreation.GetWeaponVolumeQuarters(bp.Type) / 4f:0.##} 小型物体",
                            groupKey: gKey, groupLabel: gLabel, subLabel: $"{wName}（{stats}）×{dropCount}",
                            icon: bp.Icon));
                    }
                }
                if (weapItems.Count > 0)
                    groups.Add(new WorkbenchChoiceGroup("WeaponCategory", isEquip ? "主手武器" : "武器类别", isEquip, "无", weapItems));

                if (isEquip)
                {
                    var offItems = new List<WorkbenchOptionItem>();
                    foreach (var s in SphereCreation.ShieldCatalog)
                    {
                        var sbp = ResourcesLibrary.TryGetBlueprint<BlueprintItemShield>(BlueprintGuid.Parse(s.Guid));
                        offItems.Add(new WorkbenchOptionItem(
                            "S:" + s.Id,
                            s.Label,
                            $"盾牌 ｜ 等效体积：{s.VolumeQuarters / 4f:0.##} 小型物体",
                            groupKey: "Shield", groupLabel: "盾牌", subLabel: s.Label,
                            icon: sbp?.Icon));
                    }
                    foreach (var kv in SpiritWeaponForms.NativeItems)
                    {
                        var bp = ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(kv.Value));
                        if (bp?.Type == null || bp.Type.IsTwoHanded) continue;
                        bool isWood = SphereCreation.IsWoodOrNonMetalWeapon(kv.Key, bp.Type);
                        if (!allowMetal && !isWood) continue;
                        var (gKey, gLabel) = SphereCreation.GetWeaponClassificationGroup(bp.Type);
                        string wName = SphereCreation.GetDefaultWeaponCategoryName(kv.Key);
                        string stats = SphereCreation.FormatWeaponStats(bp);
                        offItems.Add(new WorkbenchOptionItem(
                            "W:" + kv.Key,
                            wName,
                            $"副手武器 ｜ 等效体积：{SphereCreation.GetWeaponVolumeQuarters(bp.Type) / 4f:0.##} 小型物体 ｜ 伤害/重击：{stats}",
                            groupKey: gKey, groupLabel: gLabel, subLabel: wName,
                            icon: bp.Icon));
                    }
                    bool hasDivided = SphereCreation.HasDividedCreation(unit);
                    groups.Add(new WorkbenchChoiceGroup("OffHandItem",
                        hasDivided ? "副手武器（可双持）/ 盾牌" : "副手武器 / 盾牌（单件）", true, "无", offItems));

                    var armorItems = new List<WorkbenchOptionItem>();
                    foreach (var a in SphereCreation.ArmorCatalog)
                    {
                        if (a.IsMetal && !allowMetal) continue;
                        var abp = ResourcesLibrary.TryGetBlueprint<BlueprintItemArmor>(BlueprintGuid.Parse(a.Guid));
                        var (aKey, aLabel) = SphereCreation.GetArmorClassificationGroup(abp);
                        armorItems.Add(new WorkbenchOptionItem(
                            a.Id,
                            a.Label,
                            $"{aLabel} / {(a.IsMetal ? "金属盔甲" : "非金属盔甲")} ｜ 等效体积：2 小型物体",
                            groupKey: aKey, groupLabel: aLabel, subLabel: a.Label,
                            icon: abp?.Icon));
                    }
                    if (armorItems.Count > 0)
                        groups.Add(new WorkbenchChoiceGroup("ArmorItem", "盔甲", true, "无", armorItems));
                }
            }


            return groups;
        }


        public IReadOnlyList<WorkbenchOptionItem> GetToggleOptions(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var list = new List<WorkbenchOptionItem>();
            string tk = recipe?.TemplateKey ?? SphereCreation.TemplateDropObject;
            bool isDrop = tk == SphereCreation.TemplateDropObject || tk == SphereCreation.TemplateDropWeapon;
            if (tk == SphereCreation.TemplateDropObject || tk == SphereCreation.TemplateDropWeapon)
                list.Add(new WorkbenchOptionItem("SingleDrop", "只创造一件", "仅投下一件所选造物或武器。满足精准轰炸的其他条件时，视为一次攻击动作。", 0));
            bool isAcidSplash = tk == SphereCreation.TemplateAcidSplash;
            bool isPlasmaCurrent = tk == SphereCreation.TemplatePlasmaCurrent;
            bool isAlter = tk == SphereCreation.TemplateAlterDestroy || tk == SphereCreation.TemplateAlterRepair
                || tk == SphereCreation.TemplateAlterMaterial || tk == SphereCreation.TemplateAlterForge
                || tk == SphereCreation.TemplateAlterBurst || tk == SphereCreation.TemplateAlterSize
                || tk == SphereCreation.TemplateAlterMaterialBody;

            if (isAlter)
            {
                bool hasBurst = SphereCreation.HasAlteringBurst(unit);
                if (tk == SphereCreation.TemplateAlterMaterialBody)
                {
                    list.Add(new WorkbenchOptionItem("NoConcentration", "免专注持续 (+1 SP)", "额外消耗 1 SP，免专注持续 1 分钟/CL。", 1));
                    if (SphereCreation.LengthenedCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LengthenedCreationTalent))
                        list.Add(new WorkbenchOptionItem("Lengthened", "延长创造 (+1 SP)", "消耗 1 SP，无需专注并持续 1 小时/CL（与「免专注持续」互斥）。", 1));
                    return list;
                }
                if (SphereCreation.HasFleshcraft(unit)
                    && (tk == SphereCreation.TemplateAlterDestroy || tk == SphereCreation.TemplateAlterRepair || tk == SphereCreation.TemplateAlterSize))
                {
                    list.Add(new WorkbenchOptionItem("FleshLiving", "血肉塑造：作用于活体生物 (+1 SP)", "额外消耗 1 SP，允许对活体生物（非构装体、非元素、非不死生物）生效；敌人强韧豁免成功则无效，友方跳过豁免。", 1));
                }
                if (tk == SphereCreation.TemplateAlterBurst)
                {
                    list.Add(new WorkbenchOptionItem("BurstWide", "扩大尖刺范围 (+1 SP)", "将地面尖刺困难地形半径由 10 尺提升至 20 尺。", 1));
                }
                else if (hasBurst && SphereCreation.SupportsAlterBurstMode(tk))
                {
                    list.Add(new WorkbenchOptionItem("AlterBurstMode", "改变爆发", "以自身为中心，习得增距创造后可指定中心。基础半径 10 尺。", 0));
                    if (recipe != null && recipe.HasFlag("AlterBurstMode"))
                        list.Add(new WorkbenchOptionItem("BurstWide", "改变爆发：扩大至 20 尺与常规上限 (+1 SP)", "消耗 1 SP 将半径扩至 20 尺、恢复常规体型上限；若同时拥有「强效变化」，还能影响魔法装备。", 1));
                }
                if (tk == SphereCreation.TemplateAlterSize)
                    list.Add(new WorkbenchOptionItem("SizeBoost", "强化体型变化 (+1 SP)", "使放大/缩小的级数再提高 1 + CL/5 级。", 1));
                if ((tk == SphereCreation.TemplateAlterMaterial || tk == SphereCreation.TemplateAlterSize)
                    && SphereCreation.LengthenedCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LengthenedCreationTalent))
                    list.Add(new WorkbenchOptionItem("Lengthened", "延长创造 (+1 SP)", "将持续时间由 1 分钟/CL 提升至 1 小时/CL。", 1));
                return list;
            }

            if (isPlasmaCurrent)
            {
                if (SphereCreation.LargerCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LargerCreationTalent))
                    list.Add(new WorkbenchOptionItem("Larger", "扩大创造 (+1 SP)", "将电流基础伤害由 1d6/2CL（最低 1d6）提升至 1d6/CL。", 1));
                return list;
            }

            if (isAcidSplash)
            {
                list.Add(new WorkbenchOptionItem("AcidSplashGround", "兼覆地面 (+1 SP)", "无论目标豁免成败，同时在目标脚下生成 5 尺酸池（扩大创造 10 尺），进入或每轮造成 1d6 酸蚀伤害。", 1));
                if (SphereCreation.LengthenedCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LengthenedCreationTalent))
                    list.Add(new WorkbenchOptionItem("Lengthened", "延长创造 (+1 SP)", "将强酸覆盖与酸池持续时间由 1 轮/CL 提升至 10 分钟/CL。", 1));
                if (SphereCreation.LargerCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LargerCreationTalent))
                    list.Add(new WorkbenchOptionItem("Larger", "扩大创造 (+1 SP)", "将「兼覆地面」生成的酸池半径由 5 尺提升至 10 尺。", 1));
                return list;
            }

            if (!isDrop)
            {
                list.Add(new WorkbenchOptionItem("NoConcentration", "免专注持续 (+1 SP)", "额外消耗 1 SP，免专注持续 1 分钟/CL。", 1));
                if (SphereCreation.LengthenedCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LengthenedCreationTalent))
                    list.Add(new WorkbenchOptionItem("Lengthened", "延长创造 (+1 SP)", "消耗 1 SP，无需专注并持续 1 小时/CL（与「免专注持续」互斥）。", 1));
            }
            if (tk == SphereCreation.TemplateGas)
                list.Add(new WorkbenchOptionItem("Condensed", "浓缩气体 (+1 SP)", "叠加减速、近战 -2 与阻断普通远程；毒气 DC+2 且反胃 2 轮，强酸与易燃引爆伤害 ×2。", 1));
            if (SphereCreation.LargerCreationTalent != null && unit != null && unit.HasFact(SphereCreation.LargerCreationTalent))
                list.Add(new WorkbenchOptionItem("Larger", "扩大创造 (+1 SP)",
                    tk == SphereCreation.TemplateGas ? "气体最大可选半径 +5 尺。" : "单次体积上限翻倍（坠落造物提升一档体型）。", 1));
            if (tk != SphereCreation.TemplateGas)
            {
                if (SphereCreation.AcidicCreationTalent != null && unit != null && unit.HasFact(SphereCreation.AcidicCreationTalent))
                    list.Add(new WorkbenchOptionItem("Acidic", "强酸创造 (+1 SP)", "命中额外造成 1d6 酸蚀伤害。", 1));
                if (SphereCreation.PlasmaProductionTalent != null && unit != null && unit.HasFact(SphereCreation.PlasmaProductionTalent))
                    list.Add(new WorkbenchOptionItem("Plasma", "等离子体制造 (+1 SP)", "命中额外造成 1d6 火焰伤害。", 1));
            }

            return list;
        }

        public int CalculateCost(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereCreation.CalculateRecipeCost(unit, recipe);

        public bool IsFullRound(UnitDescriptor unit, SphereAbilityRecipe recipe) => false;

        public string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereCreation.DescribeRecipe(unit, recipe);

        public string GetSlotHintText(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            "能力定制槽位（选择用途、材质、武器类别与增幅选项后登录至法术书）";

        public Sprite GetIcon(SphereAbilityRecipe recipe) =>
            SphereCreation.GetTemplateIcon(recipe?.TemplateKey);

        public Sprite GetOptionIcon(string category, string valueId) => null;

        public int GetCustomSlotCount(string templateKey) => SphereCreation.CustomSlotsCount;

        public BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex) =>
            SphereCreation.GetCustomSlotBlueprint(templateKey, slotIndex);

        public void ExecuteRecipe(SphereAbilityRecipe recipe, MechanicsContext context, TargetWrapper target) =>
            ContextActionSphereCreate.ExecuteCreate(context, context?.MaybeCaster, target?.Unit, recipe);
    }
}
