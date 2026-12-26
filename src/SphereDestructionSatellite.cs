// Energy Satellite (能量卫星) blast shape talent for Spheres of Power Destruction Sphere.
// - Spend 1 SP (Standard action) to condense 1 orbiting satellite lasting 1 min/CL or until fired.
// - Cannot be combined with Gather Energy or spending SP to enhance blast damage.
// - Max active satellites: 1 + floor(CL / 10).
// - When CL >= 10, toggling MultiSatellite increases casting time to Full-Round to condense up to maxCount
//   satellites at once; each satellite independently selects its blast type(s) and pays its own extra SP.
// - Uses List<string> BlastTypes per satellite so future 3-type Admixture talents plug in cleanly.
// - Swift action: Fire a single satellite (range 5 + 5 * floor(CL/2) ft, Reflex save half, SR applies).
// - Standard action: Fire all maintained satellites at once against a target.
// - Reuses Vengeful Comets icon & FX (with elemental tinting) and procedural orbiting spheres.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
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
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using Kingmaker.Visual.Particles;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using Newtonsoft.Json;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    [Serializable]
    public sealed class EnergySatelliteEntry
    {
        // List supports 1, 2, or future 3+ Admixture blast types cleanly without schema changes.
        [JsonProperty] public List<string> BlastTypes = new List<string>();
        [JsonProperty] public int CasterLevel = 1;
        [JsonProperty] public int DC = 10;
        [JsonProperty] public TimeSpan Expires;
        [JsonProperty] public string SourceAbilityGuid = "";

        public string PrimaryType =>
            BlastTypes != null && BlastTypes.Count > 0 && !string.IsNullOrEmpty(BlastTypes[0])
                ? BlastTypes[0]
                : "Bludgeoning";

        public string Label()
        {
            if (BlastTypes == null || BlastTypes.Count == 0)
                return SphereDestruction.BlastTypeLabel("Bludgeoning");
            return string.Join(" + ", BlastTypes.Where(t => !string.IsNullOrEmpty(t)).Select(SphereDestruction.BlastTypeLabel));
        }

        public SphereAbilityRecipe ToFireRecipe()
        {
            var r = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = "EnergySatellite"
            };
            if (BlastTypes != null)
            {
                for (int i = 0; i < BlastTypes.Count; i++)
                {
                    if (!string.IsNullOrEmpty(BlastTypes[i]))
                        r.SetSelection("BlastType" + (i + 1), BlastTypes[i]);
                }
            }
            if (string.IsNullOrEmpty(r.GetSelection("BlastType1", "")))
                r.SetSelection("BlastType1", "Bludgeoning");
            return r;
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000010")]
    public sealed class UnitPartDestructionSatellites : UnitPart
    {
        [JsonProperty] public List<EnergySatelliteEntry> Satellites = new List<EnergySatelliteEntry>();

        public void PruneExpired()
        {
            if (Satellites == null)
            {
                Satellites = new List<EnergySatelliteEntry>();
                return;
            }
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
            if (now > TimeSpan.Zero)
                Satellites.RemoveAll(s => s == null || (s.Expires > TimeSpan.Zero && now >= s.Expires));
            else
                Satellites.RemoveAll(s => s == null);
        }

        public int ActiveCount
        {
            get
            {
                PruneExpired();
                return Satellites.Count;
            }
        }

        public void AddSatellites(IEnumerable<EnergySatelliteEntry> entries, int maxCount, UnitEntityData owner, MechanicsContext context)
        {
            PruneExpired();
            if (maxCount < 1) maxCount = 1;
            foreach (var e in entries)
            {
                if (e == null) continue;
                while (Satellites.Count >= maxCount)
                    Satellites.RemoveAt(0); // FIFO: replace oldest satellite
                Satellites.Add(e);
            }
            SyncBuff(owner, context);
        }

        public EnergySatelliteEntry ConsumeAt(int index, UnitEntityData owner)
        {
            PruneExpired();
            if (index < 0 || index >= Satellites.Count) return null;
            var entry = Satellites[index];
            Satellites.RemoveAt(index);
            SyncBuff(owner, null);
            return entry;
        }

        public List<EnergySatelliteEntry> ConsumeAll(UnitEntityData owner)
        {
            PruneExpired();
            var list = new List<EnergySatelliteEntry>(Satellites);
            Satellites.Clear();
            SyncBuff(owner, null);
            return list;
        }

        public void SyncBuff(UnitEntityData owner, MechanicsContext context)
        {
            if (owner?.Descriptor == null || SphereDestruction.EnergySatelliteBuff == null) return;
            PruneExpired();
            if (Satellites.Count <= 0)
            {
                var existing = owner.Descriptor.Buffs?.GetBuff(SphereDestruction.EnergySatelliteBuff);
                existing?.Remove();
                return;
            }

            var buff = owner.Descriptor.Buffs?.GetBuff(SphereDestruction.EnergySatelliteBuff);
            if (buff == null)
            {
                var ctx = context ?? new MechanicsContext(owner, owner, SphereDestruction.EnergySatelliteBuff);
                buff = owner.Descriptor.AddBuff(SphereDestruction.EnergySatelliteBuff, ctx, null);
            }

            if (buff != null)
            {
                foreach (var c in buff.Components)
                {
                    if (c.SourceBlueprintComponent is DestructionSatelliteVisualComponent)
                    {
                        var comp = c.SourceBlueprintComponent as DestructionSatelliteVisualComponent;
                        // Trigger refresh via helper on owner
                    }
                }
                DestructionSatelliteOrbitUpdater.EnsureVisual(owner, Satellites);
            }
        }
    }

    internal static class DestructionSatelliteOrbitUpdater
    {
        private static readonly Dictionary<string, GameObject> s_OrbitRoots = new Dictionary<string, GameObject>();
        private static Material s_SphereMat;

        private static Material GetSphereMaterial()
        {
            if (s_SphereMat != null) return s_SphereMat;
            try
            {
                var shader = Shader.Find("Sprites/Default")
                             ?? Shader.Find("Particles/Alpha Blended")
                             ?? Shader.Find("UI/Default");
                if (shader == null) return null;
                var mat = new Material(shader);
                int size = 32;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1f - d);
                        a = a * a;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();
                mat.mainTexture = tex;
                s_SphereMat = mat;
                return mat;
            }
            catch { return null; }
        }

        internal static void ClearVisual(UnitEntityData owner)
        {
            if (owner == null || string.IsNullOrEmpty(owner.UniqueId)) return;
            if (s_OrbitRoots.TryGetValue(owner.UniqueId, out var go))
            {
                s_OrbitRoots.Remove(owner.UniqueId);
                if (go != null)
                {
                    try { UnityEngine.Object.Destroy(go); } catch { }
                }
            }
        }

        internal static void EnsureVisual(UnitEntityData owner, List<EnergySatelliteEntry> sats)
        {
            if (owner?.View == null || owner.Descriptor?.State?.IsDead == true || sats == null || sats.Count == 0)
            {
                ClearVisual(owner);
                return;
            }

            ClearVisual(owner);
            try
            {
                var root = new GameObject("CotW_EnergySatellites_" + owner.UniqueId);
                root.transform.SetParent(owner.View.transform, false);
                root.transform.localPosition = Vector3.up * 1.45f;

                var spinner = root.AddComponent<SatelliteOrbitSpinner>();
                spinner.Radius = 0.85f + (owner.View.Corpulence * 0.45f);
                spinner.SpeedDeg = 65f;

                var mat = GetSphereMaterial();
                for (int i = 0; i < sats.Count; i++)
                {
                    var entry = sats[i];
                    var tint = SphereDestruction.GetBlastTintColor(entry.ToFireRecipe());
                    float angle = (i * 360f / sats.Count) * Mathf.Deg2Rad;

                    var orb = new GameObject($"Satellite_{i}");
                    orb.transform.SetParent(root.transform, false);
                    orb.transform.localPosition = new Vector3(
                        Mathf.Cos(angle) * spinner.Radius,
                        Mathf.Sin(i * 1.7f) * 0.12f,
                        Mathf.Sin(angle) * spinner.Radius);

                    var ps = orb.AddComponent<ParticleSystem>();
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var rend = ps.GetComponent<ParticleSystemRenderer>();
                    if (rend != null && mat != null)
                    {
                        rend.sharedMaterial = mat;
                        rend.renderMode = ParticleSystemRenderMode.Billboard;
                    }
                    var main = ps.main;
                    main.loop = true;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.18f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.46f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        Color.Lerp(tint, Color.white, 0.35f),
                        tint);
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.maxParticles = 14;

                    var em = ps.emission;
                    em.rateOverTime = 16f;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.08f;

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(Color.Lerp(tint, Color.white, 0.4f), 0f), new GradientColorKey(tint, 1f) },
                        new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                }

                s_OrbitRoots[owner.UniqueId] = root;
            }
            catch { }
        }
    }

    internal sealed class SatelliteOrbitSpinner : MonoBehaviour
    {
        public float Radius = 1.0f;
        public float SpeedDeg = 65f;

        private void Update()
        {
            transform.Rotate(Vector3.up, SpeedDeg * Time.deltaTime, Space.Self);
        }
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000011")]
    public sealed class DestructionSatelliteVisualComponent : UnitBuffComponentDelegate, ITickEachRound
    {
        private IFxHandle m_CometFxHandle;

        protected override void OnTurnOn()
        {
            base.OnTurnOn();
            Refresh();
        }

        protected override void OnPostLoad()
        {
            base.OnPostLoad();
            Refresh();
        }

        protected override void OnTurnOff()
        {
            DestroyCometFx();
            DestructionSatelliteOrbitUpdater.ClearVisual(Owner);
            base.OnTurnOff();
        }

        public void OnNewRound()
        {
            var part = Owner?.Get<UnitPartDestructionSatellites>();
            if (part == null || part.ActiveCount <= 0)
            {
                Buff?.Remove();
                return;
            }
            DestructionSatelliteOrbitUpdater.EnsureVisual(Owner, part.Satellites);
        }

        private void DestroyCometFx()
        {
            if (m_CometFxHandle != null)
            {
                try { FxHelper.Destroy(m_CometFxHandle); } catch { }
                m_CometFxHandle = null;
            }
        }

        private void Refresh()
        {
            if (Owner?.View == null || Owner.State.IsDead) return;
            var part = Owner.Get<UnitPartDestructionSatellites>();
            if (part == null || part.ActiveCount <= 0)
            {
                Buff?.Remove();
                return;
            }

            // Spawn tinted Vengeful Comets ambient FX if available
            DestroyCometFx();
            var fxId = SphereDestruction.VengefulCometsBuffFxAssetId;
            if (!string.IsNullOrEmpty(fxId))
            {
                try
                {
                    var prefab = new PrefabLink { AssetId = fxId }.Load();
                    if (prefab != null)
                    {
                        var handle = FxHelper.SpawnFxOnUnit(prefab, Owner.View);
                        if (handle != null)
                        {
                            m_CometFxHandle = handle;
                            var tint = SphereDestruction.GetBlastTintColor(part.Satellites[0].ToFireRecipe());
                            handle.RunAfterSpawn(go =>
                            {
                                if (go == null || handle.IsDestroyed) return;
                                SphereDestruction.ApplyFxTint(go, tint);
                            });
                        }
                    }
                }
                catch { }
            }

            DestructionSatelliteOrbitUpdater.EnsureVisual(Owner, part.Satellites);
        }
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000012")]
    public sealed class EnergySatelliteTalentSyncComponent : UnitFactComponentDelegate
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();

        protected override void OnDeactivate()
        {
            if (Owner?.Descriptor == null) return;
            if (SphereDestruction.SatelliteFireParent != null)
            {
                foreach (var ab in Owner.Abilities.Enumerable.Where(a => a.Blueprint == SphereDestruction.SatelliteFireParent).ToArray())
                    Owner.RemoveFact(ab);
            }
            if (SphereDestruction.SatelliteFireAllAbility != null)
            {
                foreach (var ab in Owner.Abilities.Enumerable.Where(a => a.Blueprint == SphereDestruction.SatelliteFireAllAbility).ToArray())
                    Owner.RemoveFact(ab);
            }
        }

        private void Sync()
        {
            if (Owner?.Descriptor == null) return;
            if (SphereDestruction.SatelliteFireParent != null && !Owner.Abilities.Enumerable.Any(a => a.Blueprint == SphereDestruction.SatelliteFireParent))
                Owner.AddFact(SphereDestruction.SatelliteFireParent);
            if (SphereDestruction.SatelliteFireAllAbility != null && !Owner.Abilities.Enumerable.Any(a => a.Blueprint == SphereDestruction.SatelliteFireAllAbility))
                Owner.AddFact(SphereDestruction.SatelliteFireAllAbility);
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000013")]
    public sealed class DestructionSatelliteSlotVisibility : BlueprintComponent, IAbilityVisibilityProvider
    {
        public int SlotIndex = -1; // -1 means "any satellite active" (parent / fire-all)

        public bool IsAbilityVisible(AbilityData ability)
        {
            var unit = ability?.Caster?.Unit;
            if (unit == null) return false;
            var part = unit.Get<UnitPartDestructionSatellites>();
            if (part == null) return false;
            int count = part.ActiveCount;
            return SlotIndex < 0 ? count > 0 : count > SlotIndex;
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000014")]
    public sealed class ContextActionFireEnergySatellite : ContextAction
    {
        public int SlotIndex = 0; // -1 means fire ALL satellites

        public override string GetCaption() => SlotIndex < 0 ? "齐射全部能量卫星" : $"发射能量卫星 #{SlotIndex + 1}";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            var target = Target?.Unit;
            if (caster?.Descriptor == null || target?.Descriptor == null || target.Descriptor.State.IsDead) return;

            var part = caster.Get<UnitPartDestructionSatellites>();
            if (part == null) return;

            if (SlotIndex < 0)
            {
                var all = part.ConsumeAll(caster);
                foreach (var entry in all)
                {
                    if (target.Descriptor.State.IsDead) break;
                    SphereDestruction.FireSingleSatellite(Context, caster, target, entry);
                }
            }
            else
            {
                var entry = part.ConsumeAt(SlotIndex, caster);
                if (entry != null)
                    SphereDestruction.FireSingleSatellite(Context, caster, target, entry);
            }
        }
    }

    internal static partial class SphereDestruction
    {
        internal const string VengefulCometsId = "0e1272506f9f4480b7c3e7e1e53b6439";
        internal const string VengefulCometsBuffId = "df180c5adffa4d6dbb16e57fc1c48232";
        internal const string VengefulCometsAttackId = "788a5a29ade54215af346efa2287073b";
        internal const int MaxSatelliteSlots = 4;

        internal static BlueprintFeature EnergySatelliteTalent { get; private set; }
        internal static BlueprintAbility BlastEnergySatellite { get; private set; }
        internal static BlueprintBuff EnergySatelliteBuff { get; private set; }
        internal static BlueprintAbility SatelliteFireParent { get; private set; }
        internal static BlueprintAbility SatelliteFireAllAbility { get; private set; }
        internal static BlueprintAbility[] SatelliteFireSlots { get; private set; }
        internal static Sprite VengefulCometsIcon { get; private set; }
        internal static string VengefulCometsBuffFxAssetId { get; private set; }

        internal static int GetMaxSatellites(int cl) => 1 + Math.Max(0, cl) / 10;

        internal static int GetMaxSatellites(UnitDescriptor unit)
        {
            int cl = unit != null ? SpheresRules.GetSphereCasterLevel(unit, SphereIds.Destruction) : 1;
            return GetMaxSatellites(cl);
        }

        internal static Feet GetSatelliteRangeFeet(int cl) => new Feet(5 + 5 * (Math.Max(0, cl) / 2));

        internal static string GetSatelliteTypeKey(int satIndex, int typeIndex)
        {
            if (satIndex <= 1) return "BlastType" + typeIndex;
            return $"Sat{satIndex}_Type{typeIndex}";
        }

        // Collects 1..N distinct unlocked blast types for a given satellite (supports future 3-type Admixture).
        internal static List<string> CollectSatelliteTypes(UnitDescriptor unit, SphereAbilityRecipe recipe, int satIndex)
        {
            var result = new List<string>();
            if (recipe == null)
            {
                result.Add("Bludgeoning");
                return result;
            }

            string t1Key = GetSatelliteTypeKey(satIndex, 1);
            string fallback = satIndex <= 1 ? "Bludgeoning" : recipe.GetSelection("BlastType1", "Bludgeoning");
            string t1 = recipe.GetSelection(t1Key, fallback);
            if (string.IsNullOrEmpty(t1) || (unit != null && !HasBlastType(unit, t1)))
                t1 = "Bludgeoning";
            result.Add(t1);

            bool hasAdmixture = AdmixtureTalent != null && unit != null && unit.HasFact(AdmixtureTalent);
            if (hasAdmixture)
            {
                // Support up to 3 types seamlessly for future triple-admixture talents
                for (int k = 2; k <= 3; k++)
                {
                    string tk = recipe.GetSelection(GetSatelliteTypeKey(satIndex, k), "");
                    if (string.IsNullOrEmpty(tk)) continue;
                    if (unit != null && !HasBlastType(unit, tk)) continue;
                    if (result.Contains(tk)) continue;
                    result.Add(tk);
                }
            }
            return result;
        }

        internal static int CalculateSingleSatelliteTypeCost(IReadOnlyList<string> types)
        {
            if (types == null || types.Count == 0) return 0;
            int cost = 0;
            foreach (var t in types)
            {
                cost += GetBlastTypeExtraSpCost(t);
            }
            if (types.Count >= 2)
                cost += (types.Count - 1);
            return cost;
        }

        internal static int CalculateEnergySatelliteCost(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return 1;
            int cost = 1; // Base 1 SP for Energy Satellite shape
            int maxCount = GetMaxSatellites(unit);
            int spawnCount = (recipe.HasFlag("MultiSatellite") && maxCount > 1) ? maxCount : 1;
            for (int i = 1; i <= spawnCount; i++)
            {
                var types = CollectSatelliteTypes(unit, recipe, i);
                cost += CalculateSingleSatelliteTypeCost(types);
            }
            return cost;
        }

        internal static string DescribeEnergySatelliteRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe, int cl, int dice)
        {
            int maxCount = GetMaxSatellites(cl);
            bool isMulti = recipe != null && recipe.HasFlag("MultiSatellite") && maxCount > 1;
            int spawnCount = isMulti ? maxCount : 1;
            int totalCost = CalculateEnergySatelliteCost(unit, recipe);
            int rangeFt = 5 + 5 * (Math.Max(0, cl) / 2);

            var lines = new List<string>();
            for (int i = 1; i <= spawnCount; i++)
            {
                var types = CollectSatelliteTypes(unit, recipe, i);
                int extra = CalculateSingleSatelliteTypeCost(types);
                string labels = string.Join(" + ", types.Select(BlastTypeLabel));
                lines.Add($"  #{i} {labels}" + (extra > 0 ? $" (+{extra} SP)" : ""));
            }

            string actionLabel = isMulti ? "整轮动作" : "标准动作";
            return $"破坏魔域自定义法术\n" +
                   $"• 形状：能量卫星（{actionLabel}凝聚 {spawnCount} 颗，维持上限 {maxCount} 颗）\n" +
                   $"• 持续时间：{Math.Max(1, cl)} 分钟（或直到发射）\n" +
                   $"• 发射射程：{rangeFt} 尺（迅捷动作发射 1 颗 / 标准动作齐射全部，反射豁免减半）\n" +
                   $"• 卫星伤害：{dice}d6\n" +
                   $"• 卫星构成：\n{string.Join("\n", lines)}\n" +
                   $"• 魔力点消耗：{totalCost} SP（不可与聚集能量或强化伤害并用）";
        }

        internal static void CreateEnergySatellites(MechanicsContext context, UnitEntityData caster, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;
            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int dc = context.Params?.DC ?? SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Destruction);
            int maxCount = GetMaxSatellites(cl);
            int spawnCount = (recipe.HasFlag("MultiSatellite") && maxCount > 1) ? maxCount : 1;
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
            int durationMinutes = Math.Max(1, cl) * (context.HasMetamagic(Metamagic.Extend) ? 2 : 1);
            var expires = now > TimeSpan.Zero ? now + TimeSpan.FromMinutes(durationMinutes) : TimeSpan.Zero;

            var entries = new List<EnergySatelliteEntry>();
            for (int i = 1; i <= spawnCount; i++)
            {
                var types = CollectSatelliteTypes(caster.Descriptor, recipe, i);
                entries.Add(new EnergySatelliteEntry
                {
                    BlastTypes = types,
                    CasterLevel = cl,
                    DC = dc,
                    Expires = expires,
                    SourceAbilityGuid = context.SourceAbility?.AssetGuid.ToString() ?? ""
                });
            }

            var part = caster.Ensure<UnitPartDestructionSatellites>();
            part.AddSatellites(entries, maxCount, caster, context);
        }

        internal static void FireSingleSatellite(MechanicsContext context, UnitEntityData caster, UnitEntityData target, EnergySatelliteEntry entry)
        {
            if (context == null || caster?.Descriptor == null || target?.Descriptor == null || entry == null) return;
            if (target.Descriptor.State.IsDead) return;

            var sr = context.TriggerRule(new RuleSpellResistanceCheck(context, target));
            if (sr.IsSpellResisted) return;

            var fireRecipe = entry.ToFireRecipe();
            // Energy Satellite: Reflex save for half damage, cannot be enhanced by SP or Gather Energy
            fireRecipe.SetFlag("EnhanceDamage", false);
            fireRecipe.SetFlag("GatherEnergy", false);

            ContextActionDestructiveBlast.ExecuteBlast(context, caster, target, fireRecipe, isAoE: true, applyEnergyAuraBuff: false);
        }

        internal static void LoadEnergySatelliteCached(BlueprintsCache cache)
        {
            EnergySatelliteTalent = cache.Load(Id("DestructionTalentEnergySatellite")) as BlueprintFeature;
            BlastEnergySatellite = cache.Load(Id("DestructiveBlastEnergySatellite")) as BlueprintAbility;
            EnergySatelliteBuff = cache.Load(Id("DestructionEnergySatelliteBuff")) as BlueprintBuff;
            SatelliteFireParent = cache.Load(Id("DestructionSatelliteFireParent")) as BlueprintAbility;
            SatelliteFireAllAbility = cache.Load(Id("DestructionSatelliteFireAll")) as BlueprintAbility;
            SatelliteFireSlots = new BlueprintAbility[MaxSatelliteSlots];
            for (int i = 0; i < MaxSatelliteSlots; i++)
                SatelliteFireSlots[i] = cache.Load(Id("DestructionSatelliteFireSlot" + i)) as BlueprintAbility;

            EnsureVengefulCometsAssets(cache);
        }

        private static void EnsureVengefulCometsAssets(BlueprintsCache cache)
        {
            if (cache == null) return;
            try
            {
                var vc = cache.Load(BlueprintGuid.Parse(VengefulCometsId)) as BlueprintAbility;
                if (vc?.Icon != null && VengefulCometsIcon == null)
                    VengefulCometsIcon = vc.Icon;
            }
            catch { }
            try
            {
                var vcBuff = cache.Load(BlueprintGuid.Parse(VengefulCometsBuffId)) as BlueprintBuff;
                if (vcBuff?.FxOnStart != null && !string.IsNullOrEmpty(vcBuff.FxOnStart.AssetId) && string.IsNullOrEmpty(VengefulCometsBuffFxAssetId))
                    VengefulCometsBuffFxAssetId = vcBuff.FxOnStart.AssetId;
                if (vcBuff?.Icon != null && VengefulCometsIcon == null)
                    VengefulCometsIcon = vcBuff.Icon;
            }
            catch { }
        }

        internal static void RegisterEnergySatelliteBlueprints(
            BlueprintsCache cache,
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireball,
            BlueprintAbility fireRay,
            AbilityDeliverProjectile rayProj)
        {
            EnsureVengefulCometsAssets(cache);
            var satIcon = VengefulCometsIcon ?? fireball.Icon ?? fireRay.Icon;

            // 1. Buff for orbiting visuals
            EnergySatelliteBuff = f.Buff("DestructionEnergySatelliteBuff", "能量卫星",
                "环绕着破坏能量卫星，持续 1 分钟/施法者等级或直到发射。可使用迅捷动作发射 1 颗，或使用标准动作齐射全部卫星。",
                new DestructionSatelliteVisualComponent { name = "DestructionSatelliteVisualComp" });
            EnergySatelliteBuff.Stacking = StackingType.Replace;
            if (satIcon != null) Set(EnergySatelliteBuff, "m_Icon", satIcon);

            // 2. Talent
            EnergySatelliteTalent = f.Feature("DestructionTalentEnergySatellite", "能量卫星（轰击形状）",
                "你可以消耗 1 点魔力点，将你的破坏轰击凝聚为 1 颗环绕自身旋转的卫星，持续每施法者等级 1 分钟或直到发射为止。" +
                "此能力不能与「聚集能量」或消耗魔力点提升破坏轰击伤害并用。你同一时间最多可维持 1 颗卫星，每 10 施法者等级额外 +1 颗。" +
                "在工作台开启「整轮凝聚全部卫星」时，施法时间提升为整轮动作，一次性凝聚当前上限数量的卫星；每颗卫星可分别选择不同的轰击类型，并如常支付各自的额外魔力点或代价。\n" +
                "以一个迅捷动作，你可以发射其中 1 颗卫星（或以一个标准动作一次性齐射全部卫星），指定 5 尺 + 每 2 施法者等级 5 尺内的任意生物，对其造成破坏轰击伤害（反射豁免减半）。",
                CopyData(reqBase),
                new EnergySatelliteTalentSyncComponent { name = "EnergySatelliteTalentSync" });
            EnergySatelliteTalent.IsClassFeature = true;
            EnergySatelliteTalent.Groups = new[] { FeatureGroup.Feat };
            if (satIcon != null) Set(EnergySatelliteTalent, "m_Icon", satIcon);

            // 3. Condense satellite ability (variant under BlastParent)
            BlastEnergySatellite = MakeBlastVariant(f, "DestructiveBlastEnergySatellite", "破坏轰击：能量卫星",
                "消耗 1 点魔力点凝聚环绕自身的能量卫星（持续 1 分钟/CL 或直到发射）。不可与聚集能量或强化伤害并用。",
                satIcon, AbilityRange.Personal, isAoE: false, shapeId: "EnergySatellite", requiredFeature: EnergySatelliteTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergySatellite.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Self;
            BlastEnergySatellite.CanTargetEnemies = false;
            BlastEnergySatellite.CanTargetFriends = false;
            BlastEnergySatellite.CanTargetPoint = false;
            BlastEnergySatellite.CanTargetSelf = true;
            BlastEnergySatellite.EffectOnEnemy = AbilityEffectOnUnit.None;
            BlastEnergySatellite.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            BlastEnergySatellite.SpellResistance = false;

            // 4. Projectile delivery donor: VengefulCometsAttack -> fallback rayProj
            AbilityDeliverProjectile satProjDonor = null;
            try
            {
                var vcAtk = cache.Load(BlueprintGuid.Parse(VengefulCometsAttackId)) as BlueprintAbility;
                satProjDonor = vcAtk?.GetComponent<AbilityDeliverProjectile>();
            }
            catch { }
            if (satProjDonor == null) satProjDonor = rayProj;

            // 5. Swift action fire-single parent & slots
            var fireVariants = new AbilityVariants { name = "DestructionSatelliteFireVariants" };
            SatelliteFireParent = f.Ability("DestructionSatelliteFireParent", "发射能量卫星",
                "以一个迅捷动作发射 1 颗当前维持的能量卫星，指定 5 尺 + 5 尺/2 CL 内的任意目标造成破坏轰击伤害（反射豁免减半，受法术抗力影响）。",
                AbilityType.Spell, UnitCommand.CommandType.Swift, AbilityRange.Custom,
                fireVariants,
                new SpellComponent { name = "SatFireParentSpell", School = SpellSchool.Evocation },
                new SphereAbilityComponent { name = "SatFireParentSphere", SphereId = SphereIds.Destruction },
                new DestructionSatelliteSlotVisibility { name = "SatFireParentVis", SlotIndex = -1 });
            SatelliteFireParent.CustomRange = new Feet(10);
            SatelliteFireParent.CanTargetEnemies = true;
            SatelliteFireParent.CanTargetFriends = true;
            SatelliteFireParent.CanTargetSelf = false;
            SatelliteFireParent.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            SatelliteFireParent.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            SatelliteFireParent.SpellResistance = true;
            if (satIcon != null) Set(SatelliteFireParent, "m_Icon", satIcon);

            SatelliteFireSlots = new BlueprintAbility[MaxSatelliteSlots];
            for (int i = 0; i < MaxSatelliteSlots; i++)
            {
                var slotComps = new List<BlueprintComponent>
                {
                    new SpellComponent { name = $"SatFireSlot{i}Spell", School = SpellSchool.Evocation },
                    new SphereAbilityComponent { name = $"SatFireSlot{i}Sphere", SphereId = SphereIds.Destruction },
                    new DestructionSatelliteSlotVisibility { name = $"SatFireSlot{i}Vis", SlotIndex = i },
                    Run(new ContextActionFireEnergySatellite { name = $"SatFireSlot{i}Action", SlotIndex = i })
                };
                if (satProjDonor != null)
                {
                    var p = CopyData(satProjDonor);
                    p.name = $"SatFireSlot{i}Proj";
                    p.NeedAttackRoll = false;
                    p.UseMaxProjectilesCount = false;
                    p.DelayBetweenProjectiles = 0f;
                    slotComps.Add(p);
                }

                var slotAb = f.Ability($"DestructionSatelliteFireSlot{i}", $"发射能量卫星 #{i + 1}",
                    "以迅捷动作发射该颗能量卫星，对目标造成破坏轰击伤害（反射豁免减半，受法术抗力影响）。",
                    AbilityType.Spell, UnitCommand.CommandType.Swift, AbilityRange.Custom, slotComps.ToArray());
                slotAb.CustomRange = new Feet(10);
                slotAb.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
                slotAb.CanTargetEnemies = true;
                slotAb.CanTargetFriends = true;
                slotAb.CanTargetSelf = false;
                slotAb.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
                slotAb.EffectOnAlly = AbilityEffectOnUnit.Harmful;
                slotAb.SpellResistance = true;
                Set(slotAb, "m_Parent", Ref<BlueprintAbilityReference>(SatelliteFireParent));
                if (satIcon != null) Set(slotAb, "m_Icon", satIcon);
                SatelliteFireSlots[i] = slotAb;
            }
            Set(fireVariants, "m_Variants", SatelliteFireSlots.Select(Ref<BlueprintAbilityReference>).ToArray());

            // 6. Standard action fire-all ability
            var allComps = new List<BlueprintComponent>
            {
                new SpellComponent { name = "SatFireAllSpell", School = SpellSchool.Evocation },
                new SphereAbilityComponent { name = "SatFireAllSphere", SphereId = SphereIds.Destruction },
                new DestructionSatelliteSlotVisibility { name = "SatFireAllVis", SlotIndex = -1 },
                Run(new ContextActionFireEnergySatellite { name = "SatFireAllAction", SlotIndex = -1 })
            };
            if (satProjDonor != null)
            {
                var p = CopyData(satProjDonor);
                p.name = "SatFireAllProj";
                p.NeedAttackRoll = false;
                p.UseMaxProjectilesCount = false;
                p.DelayBetweenProjectiles = 0f;
                allComps.Add(p);
            }
            SatelliteFireAllAbility = f.Ability("DestructionSatelliteFireAll", "齐射全部能量卫星",
                "以一个标准动作一次性发射当前维持的全部能量卫星，对指定目标依次造成各颗卫星的破坏轰击伤害（每颗分别进行反射豁免减半与法术抗力检定）。",
                AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Custom, allComps.ToArray());
            SatelliteFireAllAbility.CustomRange = new Feet(10);
            SatelliteFireAllAbility.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            SatelliteFireAllAbility.CanTargetEnemies = true;
            SatelliteFireAllAbility.CanTargetFriends = true;
            SatelliteFireAllAbility.CanTargetSelf = false;
            SatelliteFireAllAbility.EffectOnEnemy = AbilityEffectOnUnit.Harmful;
            SatelliteFireAllAbility.EffectOnAlly = AbilityEffectOnUnit.Harmful;
            SatelliteFireAllAbility.SpellResistance = true;
            if (satIcon != null) Set(SatelliteFireAllAbility, "m_Icon", satIcon);
        }

        // ---------- Harmony patches for dynamic satellite range & UI labels ----------

        private static bool IsSatelliteFireAbility(BlueprintAbility bp, out int slotIndex)
        {
            slotIndex = -2;
            if (bp == null) return false;
            if (bp == SatelliteFireParent || bp == SatelliteFireAllAbility)
            {
                slotIndex = -1;
                return true;
            }
            if (SatelliteFireSlots != null)
            {
                for (int i = 0; i < SatelliteFireSlots.Length; i++)
                {
                    if (bp == SatelliteFireSlots[i])
                    {
                        slotIndex = i;
                        return true;
                    }
                }
            }
            return false;
        }

        [HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange))]
        private static class SatelliteFireRangePatch
        {
            private static void Postfix(BlueprintAbility __instance, AbilityData abilityData, ref Feet __result)
            {
                if (!IsSatelliteFireAbility(__instance, out _)) return;
                var caster = abilityData?.Caster;
                if (caster == null) return;
                int cl = SpheresRules.GetSphereCasterLevel(caster, SphereIds.Destruction);
                __result = GetSatelliteRangeFeet(cl);
            }
        }

        [HarmonyPatch(typeof(MechanicActionBarSlotAbility), nameof(MechanicActionBarSlotAbility.GetConvertedAbilityData))]
        private static class SatelliteFireSlotConversionPatch
        {
            private static void Postfix(MechanicActionBarSlotAbility __instance, ref SlotConversion __result)
            {
                var ab = __instance?.Ability;
                if (ab?.Blueprint != SatelliteFireParent) return;
                var visible = ab.GetConversions().Where(a => a.IsVisible()).ToList();
                __result = new SlotConversion(visible);
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Name), MethodType.Getter)]
        private static class SatelliteFireNamePatch
        {
            private static void Postfix(AbilityData __instance, ref string __result)
            {
                if (!IsSatelliteFireAbility(__instance?.Blueprint, out int slotIdx)) return;
                var unit = __instance?.Caster?.Unit;
                var part = unit?.Get<UnitPartDestructionSatellites>();
                if (part == null) return;
                part.PruneExpired();
                if (slotIdx >= 0 && slotIdx < part.Satellites.Count)
                {
                    __result = $"发射卫星 #{slotIdx + 1}：{part.Satellites[slotIdx].Label()}";
                }
                else if (__instance.Blueprint == SatelliteFireAllAbility && part.Satellites.Count > 0)
                {
                    __result = $"齐射全部能量卫星（{part.Satellites.Count} 颗）";
                }
                else if (__instance.Blueprint == SatelliteFireParent && part.Satellites.Count > 0)
                {
                    __result = $"发射能量卫星（{part.Satellites.Count} 颗）";
                }
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Icon), MethodType.Getter)]
        private static class SatelliteFireIconPatch
        {
            private static void Postfix(AbilityData __instance, ref Sprite __result)
            {
                if (!IsSatelliteFireAbility(__instance?.Blueprint, out int slotIdx) || slotIdx < 0) return;
                var unit = __instance?.Caster?.Unit;
                var part = unit?.Get<UnitPartDestructionSatellites>();
                if (part == null) return;
                part.PruneExpired();
                if (slotIdx < part.Satellites.Count)
                {
                    var icon = GetBlastIcon(part.Satellites[slotIdx].PrimaryType);
                    if (icon != null) __result = icon;
                }
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Description), MethodType.Getter)]
        private static class SatelliteFireDescPatch
        {
            private static void Postfix(AbilityData __instance, ref string __result)
            {
                if (!IsSatelliteFireAbility(__instance?.Blueprint, out int slotIdx)) return;
                var unit = __instance?.Caster?.Unit;
                var part = unit?.Get<UnitPartDestructionSatellites>();
                if (part == null) return;
                part.PruneExpired();
                if (part.Satellites.Count == 0) return;

                if (slotIdx >= 0 && slotIdx < part.Satellites.Count)
                {
                    var entry = part.Satellites[slotIdx];
                    int dice = Math.Min(10, 1 + Math.Max(0, entry.CasterLevel - 1) / 2);
                    int rangeFt = 5 + 5 * (Math.Max(0, entry.CasterLevel) / 2);
                    __result = $"迅捷动作发射该颗能量卫星（射程 {rangeFt} 尺，反射豁免减半，DC {entry.DC}）。\n" +
                               $"• 类型：{entry.Label()}\n" +
                               $"• 伤害：{dice}d6";
                }
                else if (__instance.Blueprint == SatelliteFireAllAbility)
                {
                    var lines = part.Satellites.Select((s, i) => $"  #{i + 1} {s.Label()}");
                    __result = $"标准动作一次性齐射当前全部 {part.Satellites.Count} 颗能量卫星（反射豁免减半）：\n" +
                               string.Join("\n", lines);
                }
            }
        }
    }
}
