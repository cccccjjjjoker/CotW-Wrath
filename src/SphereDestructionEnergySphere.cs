// Energy Sphere (能量法球) blast shape talent for Spheres of Power Destruction Sphere.
// - Shapes a destructive blast into a non-instantaneous sphere occupying a 5-ft square (2.5-ft radius).
// - Duration: Concentration by default; +1 SP toggle extends duration to 1 round/CL without concentration.
// - Speed: 20 ft + 5 ft per 2 CL.
// - Move action: commands the sphere to ACTUALLY MOVE smoothly toward the target point (not teleport).
//   Whenever it enters a square occupied by a creature, it stops and attempts to deal damage
//   (at most 1 direct hit attempt per round via moving).
// - Creatures passing through its space must succeed a Reflex save or take damage (Reflex negates, SR applies).
// - Massless and does not block movement. Must remain within destructive blast range or dissipates.
// - Reuses Flaming Sphere / Aggressive Thundercloud FX prefab with elemental tinting + fallback glow.
using System;
using System.Collections.Generic;
using System.Linq;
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
using Kingmaker.TurnBasedMode.Controllers;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.Visual.Animation.Kingmaker.Actions;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    [Serializable]
    public sealed class EnergySphereState
    {
        [JsonProperty] public bool Active;
        [JsonProperty] public float PosX;
        [JsonProperty] public float PosY;
        [JsonProperty] public float PosZ;
        [JsonProperty] public int CasterLevel = 1;
        [JsonProperty] public int DC = 10;
        [JsonProperty] public bool IsConcentration = true;
        [JsonProperty] public int RemainingRounds = 1;
        [JsonProperty] public int LastDirectAttackRound = -1;
        [JsonProperty] public TimeSpan LastDirectAttackTime;
        [JsonProperty] public SphereAbilityRecipe Recipe;
        [JsonIgnore] internal HashSet<string> UnitsInsideLastTick = new HashSet<string>();
        [JsonIgnore] internal Dictionary<string, int> UnitHitRoundMap = new Dictionary<string, int>();
        [JsonIgnore] internal Dictionary<string, TimeSpan> UnitHitTimeMap = new Dictionary<string, TimeSpan>();

        public Vector3 Position
        {
            get => new Vector3(PosX, PosY, PosZ);
            set
            {
                PosX = value.x;
                PosY = value.y;
                PosZ = value.z;
            }
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000030")]
    public sealed class UnitPartDestructionEnergySphere : UnitPart
    {
        [JsonProperty] public EnergySphereState State;

        public bool HasActiveSphere => State != null && State.Active;
    }

    internal sealed class EnergySphereMover : MonoBehaviour
    {
        internal UnitEntityData Caster;
        internal MechanicsContext Context;
        internal EnergySphereState State;

        private bool m_IsMoving;
        private Vector3 m_TargetPos;
        private float m_MoveVisualSpeed = 9.0f; // meters per second for smooth visible travel
        private float m_NextPassCheckTime;
        private GameObject m_FxInstance;

        internal void SetFxObject(GameObject fx)
        {
            m_FxInstance = fx;
        }

        internal void CommandMove(Vector3 targetPos, float maxDistanceMeters)
        {
            if (State == null || !State.Active) return;
            Vector3 current = transform.position;
            Vector3 delta = targetPos - current;
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist < 0.05f)
            {
                // Still attempt direct damage on anyone already standing in the sphere
                SphereDestruction.TryEnergySphereDirectHitAt(Caster, Context, State, current);
                return;
            }

            if (dist > maxDistanceMeters && maxDistanceMeters > 0.01f)
                delta = delta.normalized * maxDistanceMeters;

            Vector3 clampedTarget = current + delta;
            clampedTarget.y = targetPos.y;

            m_TargetPos = clampedTarget;
            m_IsMoving = true;
            transform.position = current;
            State.Position = current;
        }

        private void Update()
        {
            if (Caster == null || Caster.Descriptor == null || Caster.Descriptor.State.IsDead || State == null || !State.Active)
            {
                DestroySelf();
                return;
            }

            if (Game.Instance == null || Game.Instance.IsPaused) return;

            // Check range leash from caster
            float maxRange = SphereDestruction.GetEnergySphereLeashRangeMeters(Caster);
            float distFromCaster = Vector3.Distance(
                new Vector3(Caster.Position.x, 0f, Caster.Position.z),
                new Vector3(transform.position.x, 0f, transform.position.z));
            if (distFromCaster > maxRange + Caster.Corpulence + 0.25f)
            {
                SphereDestruction.DissipateEnergySphere(Caster, "超出破坏轰击射程而消散");
                return;
            }

            // Smooth movement
            if (m_IsMoving)
            {
                float step = m_MoveVisualSpeed * Time.deltaTime;
                Vector3 prev = transform.position;
                Vector3 next = Vector3.MoveTowards(prev, m_TargetPos, step);
                transform.position = next;
                State.Position = next;

                // Check if entering any occupied creature's space (stops on first creature if direct attack not yet used this round)
                var occupied = SphereDestruction.FindFirstUnitInSphereSpace(Caster, next);
                if (occupied != null)
                {
                    if (SphereDestruction.CanEnergySphereDirectHitNow(State))
                    {
                        m_IsMoving = false;
                        // Stop at the boundary / target position
                        State.Position = transform.position;
                        SphereDestruction.ConsumeEnergySphereDirectHit(State);
                        SphereDestruction.TryEnergySphereDamageUnit(Caster, Context, State, occupied, isDirectMoveHit: true);
                        return;
                    }
                    else
                    {
                        // Passing through when direct hit already spent: still triggers Reflex-negates pass-through if not already hit this round
                        SphereDestruction.TryEnergySpherePassThroughUnit(Caster, Context, State, occupied);
                    }
                }

                if ((next - m_TargetPos).sqrMagnitude < 0.0025f)
                {
                    m_IsMoving = false;
                    transform.position = m_TargetPos;
                    State.Position = m_TargetPos;
                }
            }

            // Periodic pass-through detection for creatures walking into/through the sphere
            float nowRealtime = Time.unscaledTime;
            if (nowRealtime >= m_NextPassCheckTime)
            {
                m_NextPassCheckTime = nowRealtime + 0.12f;
                SphereDestruction.CheckEnergySpherePassThrough(Caster, Context, State, transform.position);
            }
        }

        private void OnDestroy()
        {
            if (m_FxInstance != null)
            {
                try { UnityEngine.Object.Destroy(m_FxInstance); } catch { }
                m_FxInstance = null;
            }
        }

        private void DestroySelf()
        {
            try { UnityEngine.Object.Destroy(gameObject); } catch { }
        }
    }

    internal static class EnergySphereVisualManager
    {
        private static readonly Dictionary<string, EnergySphereMover> s_Movers = new Dictionary<string, EnergySphereMover>();
        private static Material s_GlowMat;

        private static Material GetGlowMaterial()
        {
            if (s_GlowMat != null) return s_GlowMat;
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
                        a *= a;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();
                mat.mainTexture = tex;
                s_GlowMat = mat;
                return mat;
            }
            catch { return null; }
        }

        internal static EnergySphereMover GetMover(UnitEntityData caster)
        {
            if (caster == null || string.IsNullOrEmpty(caster.UniqueId)) return null;
            if (s_Movers.TryGetValue(caster.UniqueId, out var mover) && mover != null)
                return mover;
            return null;
        }

        internal static void Clear(UnitEntityData caster)
        {
            if (caster == null || string.IsNullOrEmpty(caster.UniqueId)) return;
            if (s_Movers.TryGetValue(caster.UniqueId, out var mover))
            {
                s_Movers.Remove(caster.UniqueId);
                if (mover != null)
                {
                    try { UnityEngine.Object.Destroy(mover.gameObject); } catch { }
                }
            }
        }

        internal static EnergySphereMover SpawnOrReplace(UnitEntityData caster, MechanicsContext context, EnergySphereState state)
        {
            if (caster == null || state == null) return null;
            Clear(caster);

            try
            {
                var root = new GameObject("CotW_EnergySphere_" + caster.UniqueId);
                root.transform.position = state.Position + Vector3.up * 0.85f;

                var mover = root.AddComponent<EnergySphereMover>();
                mover.Caster = caster;
                mover.Context = context;
                mover.State = state;

                var recipe = state.Recipe ?? SphereDestruction.CreateDefaultRecipe("EnergySphere");
                Color tint = SphereDestruction.GetBlastTintColor(recipe);
                string primaryType = recipe.GetSelection("BlastType1", "Bludgeoning");
                bool isElecOrCold = primaryType == "Electricity" || primaryType == "Cold" || primaryType == "Attracting";
                string prefabId = isElecOrCold ? SphereDestruction.ThundercloudSphereFxId : SphereDestruction.FlamingSphereFxId;

                GameObject fxGo = null;
                try
                {
                    var prefab = new PrefabLink { AssetId = prefabId }.Load();
                    if (prefab != null)
                    {
                        fxGo = UnityEngine.Object.Instantiate(prefab, root.transform, false);
                        fxGo.transform.localPosition = Vector3.zero;
                        SphereDestruction.ApplyFxTint(fxGo, tint);
                    }
                }
                catch { }

                // Fallback / reinforcing procedural glowing core orb so it's always clearly visible
                var core = new GameObject("CoreOrb");
                core.transform.SetParent(root.transform, false);
                core.transform.localPosition = Vector3.zero;
                var ps = core.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var rend = ps.GetComponent<ParticleSystemRenderer>();
                var mat = GetGlowMaterial();
                if (rend != null && mat != null)
                {
                    rend.sharedMaterial = mat;
                    rend.renderMode = ParticleSystemRenderMode.Billboard;
                }
                var main = ps.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.35f);
                main.startColor = new ParticleSystem.MinMaxGradient(
                    Color.Lerp(tint, Color.white, 0.4f),
                    tint);
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 24;

                var em = ps.emission;
                em.rateOverTime = 24f;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.35f;

                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(Color.Lerp(tint, Color.white, 0.45f), 0f), new GradientColorKey(tint, 1f) },
                    new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;

                ps.Play();

                if (fxGo != null)
                    mover.SetFxObject(fxGo);

                s_Movers[caster.UniqueId] = mover;
                return mover;
            }
            catch
            {
                return null;
            }
        }
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000031")]
    public sealed class DestructionEnergySphereBuffComponent : UnitBuffComponentDelegate,
        ITurnBasedUnitTurnEndedHandler, ITickEachRound, IGlobalSubscriber
    {
        protected override void OnTurnOn()
        {
            base.OnTurnOn();
            EnsureVisual();
        }

        protected override void OnPostLoad()
        {
            base.OnPostLoad();
            EnsureVisual();
        }

        protected override void OnTurnOff()
        {
            EnergySphereVisualManager.Clear(Owner);
            var part = Owner?.Get<UnitPartDestructionEnergySphere>();
            if (part?.State != null)
                part.State.Active = false;
            base.OnTurnOff();
        }

        private void EnsureVisual()
        {
            var part = Owner?.Get<UnitPartDestructionEnergySphere>();
            if (part?.State == null || !part.State.Active)
            {
                Buff?.Remove();
                return;
            }
            if (EnergySphereVisualManager.GetMover(Owner) == null)
                EnergySphereVisualManager.SpawnOrReplace(Owner, Context, part.State);
        }

        public void HandleUnitTurnEnded(UnitEntityData unit)
        {
            if (!CombatController.IsInTurnBasedCombat()) return;
            if (Owner == null || unit != Owner) return;
            TickRound();
        }

        public void OnNewRound()
        {
            if (CombatController.IsInTurnBasedCombat()) return;
            TickRound();
        }

        private void TickRound()
        {
            var part = Owner?.Get<UnitPartDestructionEnergySphere>();
            var state = part?.State;
            if (state == null || !state.Active)
            {
                Buff?.Remove();
                return;
            }

            // Damage any unit remaining in the sphere's space at round end
            SphereDestruction.CheckEnergySpherePassThrough(Owner, Context, state, state.Position, forceNewRoundTick: true);

            if (!state.IsConcentration)
            {
                state.RemainingRounds--;
                if (state.RemainingRounds <= 0)
                    SphereDestruction.DissipateEnergySphere(Owner, "持续时间结束");
            }
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000032")]
    public sealed class ContextActionEnergySphereMove : ContextAction
    {
        public override string GetCaption() => "移动能量法球";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            if (caster?.Descriptor == null) return;
            var part = caster.Get<UnitPartDestructionEnergySphere>();
            var state = part?.State;
            if (state == null || !state.Active) return;

            var targetPos = Target.IsUnit ? Target.Unit.Position : Target.Point;
            float speedMeters = SphereDestruction.GetEnergySphereSpeedFeet(state.CasterLevel).Meters;
            var mover = EnergySphereVisualManager.GetMover(caster)
                        ?? EnergySphereVisualManager.SpawnOrReplace(caster, Context, state);
            mover?.CommandMove(targetPos, speedMeters);
        }
    }

    internal static partial class SphereDestruction
    {
        internal const string FlamingSphereFxId = "af6fac67b4ed1b04dae392e92cb228cd";
        internal const string ThundercloudSphereFxId = "cfacbb7d39eaf624382c58bad8ba2df1";

        internal static BlueprintFeature EnergySphereTalent { get; private set; }
        internal static BlueprintAbility BlastEnergySphere { get; private set; }
        internal static BlueprintAbility EnergySphereMoveAbility { get; private set; }
        internal static BlueprintBuff EnergySphereBuff { get; private set; }

        internal static Feet GetEnergySphereSpeedFeet(int cl) => new Feet(20 + 5 * (Math.Max(0, cl) / 2));

        internal static float GetEnergySphereRadiusMeters() => 2.5f.Feet().Meters; // 5-ft square

        internal static float GetEnergySphereLeashRangeMeters(UnitEntityData caster)
        {
            if (caster?.Descriptor == null || BlastEnergySphere == null) return 25.Feet().Meters;
            AbilityRange rng = AbilityRange.Close;
            if (ExtendedRangeTalent != null)
            {
                int steps = caster.Descriptor.GetFact(ExtendedRangeTalent)?.GetRank() ?? 0;
                for (int i = 0; i < steps; i++)
                {
                    if (rng == AbilityRange.Close) rng = AbilityRange.Medium;
                    else if (rng == AbilityRange.Medium) rng = AbilityRange.Long;
                }
            }
            int cl = SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            switch (rng)
            {
                case AbilityRange.Medium: return (100 + 10 * cl).Feet().Meters;
                case AbilityRange.Long: return (400 + 40 * cl).Feet().Meters;
                default: return (25 + 5 * (cl / 2)).Feet().Meters;
            }
        }

        internal static bool CanEnergySphereDirectHitNow(EnergySphereState state)
        {
            if (state == null) return false;
            if (CombatController.IsInTurnBasedCombat())
            {
                int round = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
                return state.LastDirectAttackRound != round;
            }
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
            return now >= state.LastDirectAttackTime + TimeSpan.FromSeconds(6);
        }

        internal static void ConsumeEnergySphereDirectHit(EnergySphereState state)
        {
            if (state == null) return;
            if (CombatController.IsInTurnBasedCombat())
                state.LastDirectAttackRound = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
            else
                state.LastDirectAttackTime = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
        }

        internal static UnitEntityData FindFirstUnitInSphereSpace(UnitEntityData caster, Vector3 spherePos)
        {
            var units = Game.Instance?.State?.Units;
            if (units == null) return null;
            float baseRadius = GetEnergySphereRadiusMeters();
            foreach (var u in units)
            {
                if (u == null || u.Descriptor == null || u.Descriptor.State.IsDead) continue;
                float dx = u.Position.x - spherePos.x;
                float dz = u.Position.z - spherePos.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist <= baseRadius + u.Corpulence)
                    return u;
            }
            return null;
        }

        internal static void TryEnergySphereDirectHitAt(UnitEntityData caster, MechanicsContext context, EnergySphereState state, Vector3 pos)
        {
            if (!CanEnergySphereDirectHitNow(state)) return;
            var unit = FindFirstUnitInSphereSpace(caster, pos);
            if (unit == null) return;
            ConsumeEnergySphereDirectHit(state);
            TryEnergySphereDamageUnit(caster, context, state, unit, isDirectMoveHit: true);
        }

        internal static void TryEnergySpherePassThroughUnit(UnitEntityData caster, MechanicsContext context, EnergySphereState state, UnitEntityData target, bool forceNewRoundTick = false)
        {
            if (caster == null || target == null || state == null || !state.Active || target.Descriptor.State.IsDead) return;
            if (state.UnitHitRoundMap == null) state.UnitHitRoundMap = new Dictionary<string, int>();
            if (state.UnitHitTimeMap == null) state.UnitHitTimeMap = new Dictionary<string, TimeSpan>();

            if (!forceNewRoundTick)
            {
                if (CombatController.IsInTurnBasedCombat())
                {
                    int round = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
                    if (state.UnitHitRoundMap.TryGetValue(target.UniqueId, out int lastRound) && lastRound == round)
                        return;
                    state.UnitHitRoundMap[target.UniqueId] = round;
                }
                else
                {
                    var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
                    if (state.UnitHitTimeMap.TryGetValue(target.UniqueId, out var lastTime) && now < lastTime + TimeSpan.FromSeconds(3))
                        return;
                    state.UnitHitTimeMap[target.UniqueId] = now;
                }
            }

            TryEnergySphereDamageUnit(caster, context, state, target, isDirectMoveHit: false);
        }

        internal static void CheckEnergySpherePassThrough(UnitEntityData caster, MechanicsContext context, EnergySphereState state, Vector3 spherePos, bool forceNewRoundTick = false)
        {
            var units = Game.Instance?.State?.Units;
            if (units == null || state == null || !state.Active) return;
            float baseRadius = GetEnergySphereRadiusMeters();
            foreach (var u in units)
            {
                if (u == null || u.Descriptor == null || u.Descriptor.State.IsDead) continue;
                float dx = u.Position.x - spherePos.x;
                float dz = u.Position.z - spherePos.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (dist <= baseRadius + u.Corpulence)
                {
                    if (forceNewRoundTick)
                    {
                        TryEnergySphereDamageUnit(caster, context, state, u, isDirectMoveHit: false);
                    }
                    else
                    {
                        TryEnergySpherePassThroughUnit(caster, context, state, u);
                    }
                }
            }
        }

        internal static void TryEnergySphereDamageUnit(UnitEntityData caster, MechanicsContext context, EnergySphereState state, UnitEntityData target, bool isDirectMoveHit)
        {
            if (caster?.Descriptor == null || target?.Descriptor == null || state == null || target.Descriptor.State.IsDead) return;
            if (IsImmuneToOwnBlast(caster, target)) return;
            var ctx = context ?? new MechanicsContext(caster, target, BlastEnergySphere ?? BlastParent);

            var sr = ctx.TriggerRule(new RuleSpellResistanceCheck(ctx, target));
            if (sr.IsSpellResisted) return;

            var save = ctx.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, state.DC));
            if (save.IsPassed && ctx.HasMetamagic(Metamagic.Persistent))
                save = ctx.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, state.DC) { PersistentSpell = true });
            if (save.Success) return; // Reflex negates

            var recipe = state.Recipe?.Clone() ?? CreateDefaultRecipe("EnergySphere");
            ContextActionDestructiveBlast.ExecuteBlast(ctx, caster, target, recipe, isAoE: false, applyEnergyAuraBuff: false);
        }

        internal static void DissipateEnergySphere(UnitEntityData caster, string reason = null)
        {
            if (caster == null) return;
            EnergySphereVisualManager.Clear(caster);
            var part = caster.Get<UnitPartDestructionEnergySphere>();
            if (part?.State != null)
                part.State.Active = false;

            if (EnergySphereBuff != null && caster.Descriptor?.Buffs != null)
            {
                var buff = caster.Descriptor.Buffs.GetBuff(EnergySphereBuff);
                buff?.Remove();
            }
        }

        internal static void CreateEnergySphere(MechanicsContext context, UnitEntityData caster, Vector3 spawnPos, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;

            // Replace any existing active sphere for this caster
            DissipateEnergySphere(caster);

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int dc = context.Params?.DC ?? SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Destruction);
            bool extendDur = recipe.HasFlag("EnergySphereExtendDuration");
            int rounds = Math.Max(1, cl) * (context.HasMetamagic(Metamagic.Extend) ? 2 : 1);

            var state = new EnergySphereState
            {
                Active = true,
                Position = spawnPos,
                CasterLevel = cl,
                DC = dc,
                IsConcentration = !extendDur,
                RemainingRounds = rounds,
                LastDirectAttackRound = -1,
                LastDirectAttackTime = TimeSpan.Zero,
                Recipe = recipe.Clone()
            };

            var part = caster.Ensure<UnitPartDestructionEnergySphere>();
            part.State = state;

            TimeSpan? dur = extendDur ? TimeSpan.FromSeconds(rounds * 6) : (TimeSpan?)null;
            var buff = EnergySphereBuff != null ? caster.Descriptor.AddBuff(EnergySphereBuff, context, dur) : null;

            if (!extendDur)
            {
                SphereConcentrationManager.BeginConcentration(
                    caster,
                    context.SourceAbilityContext?.Ability,
                    "能量法球",
                    0,
                    (u, r) => DissipateEnergySphere(u, r));
                if (buff != null)
                    SphereConcentrationManager.RegisterBuff(caster, buff);
            }

            EnergySphereVisualManager.SpawnOrReplace(caster, context, state);

            // Immediate hit check if spawned on top of a creature
            TryEnergySphereDirectHitAt(caster, context, state, spawnPos);
        }

        internal static void LoadEnergySphereCached(BlueprintsCache cache)
        {
            EnergySphereTalent = cache.Load(Id("DestructionTalentEnergySphere")) as BlueprintFeature;
            BlastEnergySphere = cache.Load(Id("DestructiveBlastEnergySphere")) as BlueprintAbility;
            EnergySphereMoveAbility = cache.Load(Id("DestructionEnergySphereMove")) as BlueprintAbility;
            EnergySphereBuff = cache.Load(Id("DestructionEnergySphereBuff")) as BlueprintBuff;
        }

        internal static void RegisterEnergySphereBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireball,
            BlueprintAbility fireRay)
        {
            var icon = fireball?.Icon ?? fireRay?.Icon;

            const string desc =
                "你可以将破坏轰击塑造成一个占据 5 尺方格的非立即法球。任何处于该空间内的生物都会受到你破坏轰击的伤害（反射豁免抵消）。" +
                "该法球拥有 20 尺 + 每 2 施法者等级 5 尺的移动速度。法球持续时间为专注，但你可以在工作台消耗 1 点魔力点将持续时间延长至每施法者等级 1 轮。\n" +
                "以一个移动动作，你可以指挥该法球平滑移动到新位置并攻击新目标。每当法球进入有生物占据的方格时，它会停下并尝试造成伤害；以此方式每轮最多只能尝试直接伤害 1 个目标。" +
                "法球没有质量且不会阻碍移动，但穿过其空间的生物必须成功通过反射豁免否则受到伤害。法球必须始终留在你的破坏轰击射程内，否则会消散。";

            EnergySphereMoveAbility = f.Ability("DestructionEnergySphereMove", "移动能量法球",
                "以一个移动动作指挥能量法球移动到新位置（最多 20 尺 + 5 尺/2 CL）。进入有生物占据的方格时会停下并尝试造成破坏轰击伤害（每轮最多 1 次直接伤害）。",
                AbilityType.Supernatural, UnitCommand.CommandType.Move, AbilityRange.Custom,
                Run(new ContextActionEnergySphereMove { name = "EnergySphereMoveAction" }));
            EnergySphereMoveAbility.CustomRange = new Feet(20);
            EnergySphereMoveAbility.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            EnergySphereMoveAbility.CanTargetPoint = true;
            EnergySphereMoveAbility.CanTargetEnemies = true;
            EnergySphereMoveAbility.CanTargetFriends = true;
            EnergySphereMoveAbility.CanTargetSelf = true;
            EnergySphereMoveAbility.SpellResistance = false;
            if (icon != null) Set(EnergySphereMoveAbility, "m_Icon", icon);

            var grantMove = new AddFacts { name = "EnergySphereGrantMoveAbility" };
            Set(grantMove, "m_Facts", new[] { Ref<BlueprintUnitFactReference>(EnergySphereMoveAbility) });

            EnergySphereBuff = f.Buff("DestructionEnergySphereBuff", "能量法球",
                "维持着一个可移动的破坏能量法球。可使用移动动作「移动能量法球」指挥其移动。",
                grantMove,
                new DestructionEnergySphereBuffComponent { name = "DestructionEnergySphereBuffComp" });
            EnergySphereBuff.Stacking = StackingType.Replace;
            if (icon != null) Set(EnergySphereBuff, "m_Icon", icon);

            EnergySphereTalent = MakeTalent(f, "DestructionTalentEnergySphere", "能量法球（轰击形状）", desc, reqBase);

            BlastEnergySphere = MakeBlastVariant(f, "DestructiveBlastEnergySphere", "破坏轰击：能量法球", desc,
                icon, AbilityRange.Close, isAoE: false, shapeId: "EnergySphere", requiredFeature: EnergySphereTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergySphere.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastEnergySphere.CanTargetPoint = true;
            BlastEnergySphere.CanTargetEnemies = true;
            BlastEnergySphere.CanTargetFriends = true;
            BlastEnergySphere.CanTargetSelf = true;
        }

        internal static void RegisterEnergySphereCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentEnergySphere", SphereIds.Destruction, "能量法球（轰击形状）",
                "塑造成可平滑移动的 5 尺能量法球（移速 20 + 5/2 CL 尺，反射豁免抵消）。默认专注维持，可 +1 SP 延长至 1 轮/CL。移动动作指挥移动并拦截首个生物。",
                () => EnergySphereTalent, hasBase));
        }

        // ---------- Harmony Patch for Dynamic Move Range ----------

        [HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange))]
        private static class EnergySphereMoveRangePatch
        {
            private static void Postfix(BlueprintAbility __instance, AbilityData abilityData, ref Feet __result)
            {
                if (__instance != EnergySphereMoveAbility) return;
                var caster = abilityData?.Caster?.Unit;
                var state = caster?.Get<UnitPartDestructionEnergySphere>()?.State;
                int cl = state?.CasterLevel ?? (abilityData?.Caster != null ? SpheresRules.GetSphereCasterLevel(abilityData.Caster, SphereIds.Destruction) : 1);
                __result = GetEnergySphereSpeedFeet(cl);
            }
        }
    }
}
