// Energy Beam (能量光束) blast shape talent for Spheres of Power Destruction Sphere.
// - Spend 1 SP to channel a continuous line beam from the caster up to Close range (affected by Extended Range).
// - Duration: Concentration. Moving more than 10 ft in a single round immediately breaks concentration.
// - While moving (<= 10 ft/round), the beam endpoint translates by the same delta (direction unchanged).
// - On creation and once per round as a Free action while concentrating, move the beam endpoint up to
//   10 + 5 * floor(CL / 4) ft in any direction (clamped within caster's Close/effective range).
// - Smooth sweep with per-frame XZ point-to-segment checks + substep interpolation so fast sweeps never miss.
// - Creatures inside on creation, entering/swept by the beam, or still inside at turn end take destructive
//   blast damage & effects (Reflex save for half, SR applies). Each creature at most once per round.
// - Visual: dual-layer LineRenderer (outer glow + bright core) tinted by blast type + endpoint impact particles.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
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
    public sealed class EnergyBeamState
    {
        [JsonProperty] public bool Active;
        [JsonProperty] public float EndX;
        [JsonProperty] public float EndY;
        [JsonProperty] public float EndZ;
        [JsonProperty] public float LastCasterX;
        [JsonProperty] public float LastCasterY;
        [JsonProperty] public float LastCasterZ;
        [JsonProperty] public float CasterMoveAccumMeters;
        [JsonProperty] public int LastMoveResetRound = -1;
        [JsonProperty] public TimeSpan LastMoveResetTime;
        [JsonProperty] public int LastAdjustRound = -1;
        [JsonProperty] public TimeSpan LastAdjustTime;
        [JsonProperty] public int CasterLevel = 1;
        [JsonProperty] public int DC = 10;
        [JsonProperty] public SphereAbilityRecipe Recipe;
        [JsonIgnore] internal Dictionary<string, int> UnitHitRoundMap = new Dictionary<string, int>();
        [JsonIgnore] internal Dictionary<string, TimeSpan> UnitHitTimeMap = new Dictionary<string, TimeSpan>();

        public Vector3 EndPosition
        {
            get => new Vector3(EndX, EndY, EndZ);
            set
            {
                EndX = value.x;
                EndY = value.y;
                EndZ = value.z;
            }
        }

        public Vector3 LastCasterPosition
        {
            get => new Vector3(LastCasterX, LastCasterY, LastCasterZ);
            set
            {
                LastCasterX = value.x;
                LastCasterY = value.y;
                LastCasterZ = value.z;
            }
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000050")]
    public sealed class UnitPartDestructionEnergyBeam : UnitPart
    {
        [JsonProperty] public EnergyBeamState State;

        public bool HasActiveBeam => State != null && State.Active;
    }

    internal sealed class EnergyBeamUpdater : MonoBehaviour
    {
        internal UnitEntityData Caster;
        internal MechanicsContext Context;
        internal EnergyBeamState State;

        private LineRenderer m_OuterLine;
        private LineRenderer m_InnerLine;
        private GameObject m_EndFx;
        private bool m_IsSweeping;
        private Vector3 m_SweepTarget;
        private float m_SweepSpeedMps = 18.0f;
        private float m_NextCheckTime;

        private static Material s_BeamMat;
        private static Material s_SparkMat;

        private static Material GetBeamMaterial()
        {
            if (s_BeamMat != null) return s_BeamMat;
            try
            {
                var shader = Shader.Find("Sprites/Default")
                             ?? Shader.Find("Particles/Alpha Blended")
                             ?? Shader.Find("UI/Default");
                if (shader == null) return null;
                s_BeamMat = new Material(shader);
                return s_BeamMat;
            }
            catch { return null; }
        }

        private static Material GetSparkMaterial()
        {
            if (s_SparkMat != null) return s_SparkMat;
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
                s_SparkMat = mat;
                return mat;
            }
            catch { return null; }
        }

        internal void BuildVisuals(Color tint)
        {
            var mat = GetBeamMaterial();

            var outerGo = new GameObject("OuterBeam");
            outerGo.transform.SetParent(transform, false);
            m_OuterLine = outerGo.AddComponent<LineRenderer>();
            m_OuterLine.positionCount = 2;
            m_OuterLine.useWorldSpace = true;
            m_OuterLine.startWidth = 0.55f;
            m_OuterLine.endWidth = 0.70f;
            m_OuterLine.numCapVertices = 6;
            if (mat != null) m_OuterLine.sharedMaterial = mat;
            m_OuterLine.startColor = new Color(tint.r, tint.g, tint.b, 0.55f);
            m_OuterLine.endColor = new Color(tint.r, tint.g, tint.b, 0.40f);

            var innerGo = new GameObject("InnerCore");
            innerGo.transform.SetParent(transform, false);
            m_InnerLine = innerGo.AddComponent<LineRenderer>();
            m_InnerLine.positionCount = 2;
            m_InnerLine.useWorldSpace = true;
            m_InnerLine.startWidth = 0.18f;
            m_InnerLine.endWidth = 0.24f;
            m_InnerLine.numCapVertices = 6;
            if (mat != null) m_InnerLine.sharedMaterial = mat;
            var core = Color.Lerp(tint, Color.white, 0.65f);
            m_InnerLine.startColor = new Color(core.r, core.g, core.b, 0.95f);
            m_InnerLine.endColor = new Color(core.r, core.g, core.b, 0.85f);

            // Endpoint spark/impact particle
            m_EndFx = new GameObject("BeamEndSpark");
            m_EndFx.transform.SetParent(transform, false);
            var ps = m_EndFx.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var rend = ps.GetComponent<ParticleSystemRenderer>();
            var sparkMat = GetSparkMaterial();
            if (rend != null && sparkMat != null)
            {
                rend.sharedMaterial = sparkMat;
                rend.renderMode = ParticleSystemRenderMode.Billboard;
            }
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.20f, 0.42f);
            main.startColor = new ParticleSystem.MinMaxGradient(core, tint);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 24;

            var em = ps.emission;
            em.rateOverTime = 26f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(core, 0f), new GradientColorKey(tint, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            ps.Play();
            UpdateLinePositions();
        }

        internal void CommandSweep(Vector3 newEndPos)
        {
            if (State == null || !State.Active) return;
            m_SweepTarget = newEndPos;
            m_IsSweeping = true;
        }

        private void Update()
        {
            if (Caster == null || Caster.Descriptor == null || Caster.Descriptor.State.IsDead || State == null || !State.Active)
            {
                DestroySelf();
                return;
            }

            if (Game.Instance == null || Game.Instance.IsPaused) return;

            // Reset per-round caster movement accumulator
            if (CombatController.IsInTurnBasedCombat())
            {
                int round = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
                if (State.LastMoveResetRound != round)
                {
                    State.LastMoveResetRound = round;
                    State.CasterMoveAccumMeters = 0f;
                }
            }
            else
            {
                var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
                if (now >= State.LastMoveResetTime + TimeSpan.FromSeconds(6))
                {
                    State.LastMoveResetTime = now;
                    State.CasterMoveAccumMeters = 0f;
                }
            }

            // Track caster movement: translate beam endpoint by same delta, break concentration if > 10 ft in one round
            Vector3 curCaster = Caster.Position;
            Vector3 prevCaster = State.LastCasterPosition;
            Vector3 delta = curCaster - prevCaster;
            float flatDelta = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
            if (flatDelta > 0.01f)
            {
                State.LastCasterPosition = curCaster;
                State.CasterMoveAccumMeters += flatDelta;
                State.EndPosition = State.EndPosition + new Vector3(delta.x, 0f, delta.z);
                if (m_IsSweeping)
                    m_SweepTarget += new Vector3(delta.x, 0f, delta.z);

                float maxAllowedMove = 10.Feet().Meters + 0.08f;
                if (State.CasterMoveAccumMeters > maxAllowedMove)
                {
                    SphereConcentrationManager.EndConcentration(Caster, "一轮内移动超过 10 尺，能量光束中断");
                    return;
                }
            }

            // Smooth sweep with substep interpolation so fast sweeps never miss targets
            if (m_IsSweeping)
            {
                Vector3 prevEnd = State.EndPosition;
                Vector3 nextEnd = Vector3.MoveTowards(prevEnd, m_SweepTarget, m_SweepSpeedMps * Time.deltaTime);

                // Clamp within effective Close range from caster
                float maxRange = SphereDestruction.GetEnergyBeamMaxRangeMeters(Caster);
                Vector3 toEnd = nextEnd - curCaster;
                toEnd.y = 0f;
                if (toEnd.magnitude > maxRange && toEnd.magnitude > 0.001f)
                {
                    Vector3 clamped = curCaster + toEnd.normalized * maxRange;
                    nextEnd.x = clamped.x;
                    nextEnd.z = clamped.z;
                }

                float sweepDist = Vector3.Distance(
                    new Vector3(prevEnd.x, 0f, prevEnd.z),
                    new Vector3(nextEnd.x, 0f, nextEnd.z));
                int steps = Mathf.Clamp(Mathf.CeilToInt(sweepDist / 0.5f), 1, 16);
                for (int s = 1; s <= steps; s++)
                {
                    float t = (float)s / steps;
                    Vector3 interpEnd = Vector3.Lerp(prevEnd, nextEnd, t);
                    SphereDestruction.CheckEnergyBeamLineHits(Caster, Context, State, curCaster, interpEnd, forceNewRoundTick: false);
                }

                State.EndPosition = nextEnd;
                if ((nextEnd - m_SweepTarget).sqrMagnitude < 0.0025f)
                    m_IsSweeping = false;
            }

            UpdateLinePositions();

            // Periodic detection for units entering the stationary beam
            float nowRt = Time.unscaledTime;
            if (nowRt >= m_NextCheckTime)
            {
                m_NextCheckTime = nowRt + 0.12f;
                SphereDestruction.CheckEnergyBeamLineHits(Caster, Context, State, curCaster, State.EndPosition, forceNewRoundTick: false);
            }
        }

        private void UpdateLinePositions()
        {
            if (Caster == null || State == null) return;
            Vector3 start = Caster.Position + Vector3.up * 1.15f;
            Vector3 end = State.EndPosition + Vector3.up * 1.0f;

            if (m_OuterLine != null)
            {
                m_OuterLine.SetPosition(0, start);
                m_OuterLine.SetPosition(1, end);
            }
            if (m_InnerLine != null)
            {
                m_InnerLine.SetPosition(0, start);
                m_InnerLine.SetPosition(1, end);
            }
            if (m_EndFx != null)
            {
                m_EndFx.transform.position = end;
            }
        }

        private void DestroySelf()
        {
            try { UnityEngine.Object.Destroy(gameObject); } catch { }
        }
    }

    internal static class EnergyBeamVisualManager
    {
        private static readonly Dictionary<string, EnergyBeamUpdater> s_Updaters = new Dictionary<string, EnergyBeamUpdater>();

        internal static EnergyBeamUpdater GetUpdater(UnitEntityData caster)
        {
            if (caster == null || string.IsNullOrEmpty(caster.UniqueId)) return null;
            return s_Updaters.TryGetValue(caster.UniqueId, out var u) && u != null ? u : null;
        }

        internal static void Clear(UnitEntityData caster)
        {
            if (caster == null || string.IsNullOrEmpty(caster.UniqueId)) return;
            if (s_Updaters.TryGetValue(caster.UniqueId, out var u))
            {
                s_Updaters.Remove(caster.UniqueId);
                if (u != null)
                {
                    try { UnityEngine.Object.Destroy(u.gameObject); } catch { }
                }
            }
        }

        internal static EnergyBeamUpdater SpawnOrReplace(UnitEntityData caster, MechanicsContext context, EnergyBeamState state)
        {
            if (caster == null || state == null) return null;
            Clear(caster);
            try
            {
                var root = new GameObject("CotW_EnergyBeam_" + caster.UniqueId);
                var updater = root.AddComponent<EnergyBeamUpdater>();
                updater.Caster = caster;
                updater.Context = context;
                updater.State = state;

                var recipe = state.Recipe ?? SphereDestruction.CreateDefaultRecipe("EnergyBeam");
                Color tint = SphereDestruction.GetBlastTintColor(recipe);
                updater.BuildVisuals(tint);

                s_Updaters[caster.UniqueId] = updater;
                return updater;
            }
            catch
            {
                return null;
            }
        }
    }

    [AllowedOn(typeof(BlueprintBuff), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000051")]
    public sealed class DestructionEnergyBeamBuffComponent : UnitBuffComponentDelegate,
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
            EnergyBeamVisualManager.Clear(Owner);
            var part = Owner?.Get<UnitPartDestructionEnergyBeam>();
            if (part?.State != null)
                part.State.Active = false;
            base.OnTurnOff();
        }

        private void EnsureVisual()
        {
            var part = Owner?.Get<UnitPartDestructionEnergyBeam>();
            if (part?.State == null || !part.State.Active)
            {
                Buff?.Remove();
                return;
            }
            if (EnergyBeamVisualManager.GetUpdater(Owner) == null)
                EnergyBeamVisualManager.SpawnOrReplace(Owner, Context, part.State);
        }

        public void HandleUnitTurnEnded(UnitEntityData unit)
        {
            if (!CombatController.IsInTurnBasedCombat()) return;
            var part = Owner?.Get<UnitPartDestructionEnergyBeam>();
            var state = part?.State;
            if (state == null || !state.Active || unit == null) return;
            if (SphereDestruction.IsUnitOnBeamLine(Owner, unit, Owner.Position, state.EndPosition))
                SphereDestruction.TryEnergyBeamHitUnit(Owner, Context, state, unit);
        }

        public void OnNewRound()
        {
            if (CombatController.IsInTurnBasedCombat()) return;
            var part = Owner?.Get<UnitPartDestructionEnergyBeam>();
            var state = part?.State;
            if (state == null || !state.Active)
            {
                Buff?.Remove();
                return;
            }
            SphereDestruction.CheckEnergyBeamLineHits(Owner, Context, state, Owner.Position, state.EndPosition, forceNewRoundTick: true);
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000052")]
    public sealed class ContextActionEnergyBeamAdjust : ContextAction
    {
        public override string GetCaption() => "调整能量光束终点";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            if (caster?.Descriptor == null) return;
            var part = caster.Get<UnitPartDestructionEnergyBeam>();
            var state = part?.State;
            if (state == null || !state.Active) return;

            if (!SphereDestruction.CanAdjustEnergyBeamNow(state)) return;

            Vector3 targetPos = Target.IsUnit ? Target.Unit.Position : Target.Point;
            Vector3 clamped = SphereDestruction.ClampEnergyBeamAdjustTarget(caster, state, targetPos);
            SphereDestruction.ConsumeEnergyBeamAdjust(state);

            var updater = EnergyBeamVisualManager.GetUpdater(caster)
                          ?? EnergyBeamVisualManager.SpawnOrReplace(caster, Context, state);
            updater?.CommandSweep(clamped);
        }
    }

    internal static partial class SphereDestruction
    {
        internal static BlueprintFeature EnergyBeamTalent { get; private set; }
        internal static BlueprintAbility BlastEnergyBeam { get; private set; }
        internal static BlueprintAbility EnergyBeamAdjustAbility { get; private set; }
        internal static BlueprintBuff EnergyBeamBuff { get; private set; }

        internal static Feet GetEnergyBeamAdjustStepFeet(int cl) => new Feet(10 + 5 * (Math.Max(0, cl) / 4));

        internal static float GetEnergyBeamMaxRangeMeters(UnitEntityData caster)
        {
            if (caster?.Descriptor == null) return 25.Feet().Meters;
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

        internal static bool CanAdjustEnergyBeamNow(EnergyBeamState state)
        {
            if (state == null || !state.Active) return false;
            if (CombatController.IsInTurnBasedCombat())
            {
                int round = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
                return state.LastAdjustRound != round;
            }
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
            return now >= state.LastAdjustTime + TimeSpan.FromSeconds(6);
        }

        internal static void ConsumeEnergyBeamAdjust(EnergyBeamState state)
        {
            if (state == null) return;
            if (CombatController.IsInTurnBasedCombat())
                state.LastAdjustRound = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
            else
                state.LastAdjustTime = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
        }

        internal static Vector3 ClampEnergyBeamAdjustTarget(UnitEntityData caster, EnergyBeamState state, Vector3 desiredPos)
        {
            Vector3 curEnd = state.EndPosition;
            float maxStep = GetEnergyBeamAdjustStepFeet(state.CasterLevel).Meters;
            Vector3 stepVec = desiredPos - curEnd;
            stepVec.y = 0f;
            if (stepVec.magnitude > maxStep && stepVec.magnitude > 0.001f)
                stepVec = stepVec.normalized * maxStep;
            Vector3 next = curEnd + stepVec;
            next.y = desiredPos.y;

            float maxRange = GetEnergyBeamMaxRangeMeters(caster);
            Vector3 fromCaster = next - caster.Position;
            fromCaster.y = 0f;
            if (fromCaster.magnitude > maxRange && fromCaster.magnitude > 0.001f)
            {
                Vector3 clamped = caster.Position + fromCaster.normalized * maxRange;
                next.x = clamped.x;
                next.z = clamped.z;
            }
            return next;
        }

        internal static float DistancePointToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 pv = new Vector2(p.x, p.z);
            Vector2 av = new Vector2(a.x, a.z);
            Vector2 bv = new Vector2(b.x, b.z);
            Vector2 ab = bv - av;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.0001f) return Vector2.Distance(pv, av);
            float t = Mathf.Clamp01(Vector2.Dot(pv - av, ab) / lenSq);
            Vector2 proj = av + ab * t;
            return Vector2.Distance(pv, proj);
        }

        internal static bool IsUnitOnBeamLine(UnitEntityData caster, UnitEntityData unit, Vector3 start, Vector3 end)
        {
            if (unit == null || unit.Descriptor == null || unit.Descriptor.State.IsDead) return false;
            float beamHalfWidth = 1.5f.Feet().Meters;
            float dist = DistancePointToSegmentXZ(unit.Position, start, end);
            return dist <= beamHalfWidth + unit.Corpulence;
        }

        internal static void CheckEnergyBeamLineHits(UnitEntityData caster, MechanicsContext context, EnergyBeamState state, Vector3 start, Vector3 end, bool forceNewRoundTick)
        {
            var units = Game.Instance?.State?.Units;
            if (units == null || state == null || !state.Active) return;
            foreach (var u in units)
            {
                if (u == null || u.Descriptor == null || u.Descriptor.State.IsDead) continue;
                if (!IsUnitOnBeamLine(caster, u, start, end)) continue;
                TryEnergyBeamHitUnit(caster, context, state, u, forceNewRoundTick);
            }
        }

        internal static void TryEnergyBeamHitUnit(UnitEntityData caster, MechanicsContext context, EnergyBeamState state, UnitEntityData target, bool forceNewRoundTick = false)
        {
            if (caster?.Descriptor == null || target?.Descriptor == null || state == null || !state.Active || target.Descriptor.State.IsDead) return;
            if (IsImmuneToOwnBlast(caster, target)) return;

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
                    if (state.UnitHitTimeMap.TryGetValue(target.UniqueId, out var lastTime) && now < lastTime + TimeSpan.FromSeconds(6))
                        return;
                    state.UnitHitTimeMap[target.UniqueId] = now;
                }
            }

            var ctx = context ?? new MechanicsContext(caster, target, BlastEnergyBeam ?? BlastParent);
            var sr = ctx.TriggerRule(new RuleSpellResistanceCheck(ctx, target));
            if (sr.IsSpellResisted) return;

            var recipe = state.Recipe?.Clone() ?? CreateDefaultRecipe("EnergyBeam");
            ContextActionDestructiveBlast.ExecuteBlast(ctx, caster, target, recipe, isAoE: true, applyEnergyAuraBuff: false);
        }

        internal static void DissipateEnergyBeam(UnitEntityData caster, string reason = null)
        {
            if (caster == null) return;
            EnergyBeamVisualManager.Clear(caster);
            var part = caster.Get<UnitPartDestructionEnergyBeam>();
            if (part?.State != null)
                part.State.Active = false;

            if (EnergyBeamBuff != null && caster.Descriptor?.Buffs != null)
            {
                var buff = caster.Descriptor.Buffs.GetBuff(EnergyBeamBuff);
                buff?.Remove();
            }
        }

        internal static void CreateEnergyBeam(MechanicsContext context, UnitEntityData caster, Vector3 endPos, SphereAbilityRecipe recipe)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;
            DissipateEnergyBeam(caster);

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int dc = context.Params?.DC ?? SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Destruction);

            // Clamp initial endpoint within effective Close range
            float maxRange = GetEnergyBeamMaxRangeMeters(caster);
            Vector3 toEnd = endPos - caster.Position;
            toEnd.y = 0f;
            if (toEnd.magnitude > maxRange && toEnd.magnitude > 0.001f)
            {
                Vector3 clamped = caster.Position + toEnd.normalized * maxRange;
                endPos.x = clamped.x;
                endPos.z = clamped.z;
            }

            int curRound = CombatController.IsInTurnBasedCombat()
                ? (Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0)
                : -1;
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;

            var state = new EnergyBeamState
            {
                Active = true,
                EndPosition = endPos,
                LastCasterPosition = caster.Position,
                CasterMoveAccumMeters = 0f,
                LastMoveResetRound = curRound,
                LastMoveResetTime = now,
                LastAdjustRound = -1,
                LastAdjustTime = TimeSpan.Zero,
                CasterLevel = cl,
                DC = dc,
                Recipe = recipe.Clone()
            };

            var part = caster.Ensure<UnitPartDestructionEnergyBeam>();
            part.State = state;

            var buff = EnergyBeamBuff != null ? caster.Descriptor.AddBuff(EnergyBeamBuff, context, null) : null;
            SphereConcentrationManager.BeginConcentration(
                caster,
                context.SourceAbilityContext?.Ability,
                "能量光束",
                0,
                (u, r) => DissipateEnergyBeam(u, r));
            if (buff != null)
                SphereConcentrationManager.RegisterBuff(caster, buff);

            EnergyBeamVisualManager.SpawnOrReplace(caster, context, state);

            // Immediate hit check along the line on creation
            CheckEnergyBeamLineHits(caster, context, state, caster.Position, endPos, forceNewRoundTick: false);
        }

        internal static void LoadEnergyBeamCached(BlueprintsCache cache)
        {
            EnergyBeamTalent = cache.Load(Id("DestructionTalentEnergyBeam")) as BlueprintFeature;
            BlastEnergyBeam = cache.Load(Id("DestructiveBlastEnergyBeam")) as BlueprintAbility;
            EnergyBeamAdjustAbility = cache.Load(Id("DestructionEnergyBeamAdjust")) as BlueprintAbility;
            EnergyBeamBuff = cache.Load(Id("DestructionEnergyBeamBuff")) as BlueprintBuff;
        }

        internal static void RegisterEnergyBeamBlueprints(
            PsychicAssets f,
            Prerequisite reqBase,
            BlueprintAbility fireRay)
        {
            var icon = fireRay?.Icon;

            const string desc =
                "你可以消耗 1 点魔力点，引导一道持续不断的毁灭性能量光束。\n" +
                "该光束是一道从你身上发出、射程至多为近距的线形区域，只要你持续专注便会一直存在——若你在一轮内移动超过 10 尺，你的专注会立即被打断。如果你移动了，光束的终点也会随之平移相同距离（除非主动调整，否则不会改变方向）。\n" +
                "当光束首次生成时，以及在后续你保持专注的每一轮中，你可以以自由动作（每轮限 1 次）将光束的终点向任意方向移动至多 10 尺 + 每 4 施法者等级 5 尺（仍须处于近距射程内）。\n" +
                "若生物在光束生成时处于其范围内、主动进入光束（或被光束扫过），或在其回合结束时仍处于光束内，都会承受破坏轰击的伤害与效果（反射豁免减半，受法术抗力影响）。单个生物每轮只能承受一次此伤害。";

            EnergyBeamAdjustAbility = f.Ability("DestructionEnergyBeamAdjust", "调整能量光束终点",
                "以自由动作（每轮限 1 次）将能量光束的终点平滑移动至多 10 尺 + 5 尺/4 CL（须留在当前破坏轰击射程内）。被扫过的生物须进行反射豁免减半（每轮最多 1 次）。",
                AbilityType.Supernatural, UnitCommand.CommandType.Free, AbilityRange.Custom,
                Run(new ContextActionEnergyBeamAdjust { name = "EnergyBeamAdjustAction" }));
            EnergyBeamAdjustAbility.CustomRange = new Feet(25);
            EnergyBeamAdjustAbility.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            EnergyBeamAdjustAbility.CanTargetPoint = true;
            EnergyBeamAdjustAbility.CanTargetEnemies = true;
            EnergyBeamAdjustAbility.CanTargetFriends = true;
            EnergyBeamAdjustAbility.CanTargetSelf = false;
            EnergyBeamAdjustAbility.SpellResistance = false;
            if (icon != null) Set(EnergyBeamAdjustAbility, "m_Icon", icon);

            var grantAdjust = new AddFacts { name = "EnergyBeamGrantAdjustAbility" };
            Set(grantAdjust, "m_Facts", new[] { Ref<BlueprintUnitFactReference>(EnergyBeamAdjustAbility) });

            EnergyBeamBuff = f.Buff("DestructionEnergyBeamBuff", "能量光束",
                "正在专注引导持续的毁灭性能量光束。一轮内移动超过 10 尺会中断专注。每轮可使用自由动作「调整能量光束终点」扫射新位置。",
                grantAdjust,
                new DestructionEnergyBeamBuffComponent { name = "DestructionEnergyBeamBuffComp" });
            EnergyBeamBuff.Stacking = StackingType.Replace;
            if (icon != null) Set(EnergyBeamBuff, "m_Icon", icon);

            EnergyBeamTalent = MakeTalent(f, "DestructionTalentEnergyBeam", "能量光束（轰击形状）", desc, reqBase);

            BlastEnergyBeam = MakeBlastVariant(f, "DestructiveBlastEnergyBeam", "破坏轰击：能量光束", desc,
                icon, AbilityRange.Close, isAoE: true, shapeId: "EnergyBeam", requiredFeature: EnergyBeamTalent,
                isCustomSlot: false, slotIndex: -1);
            BlastEnergyBeam.Animation = UnitAnimationActionCastSpell.CastAnimationStyle.Directional;
            BlastEnergyBeam.CanTargetPoint = true;
            BlastEnergyBeam.CanTargetEnemies = true;
            BlastEnergyBeam.CanTargetFriends = true;
            BlastEnergyBeam.CanTargetSelf = false;
        }

        internal static void RegisterEnergyBeamCatalogueEntries(Action<SphereTalentEntry> addEntry, Func<UnitDescriptor, bool> hasBase)
        {
            addEntry(new SphereTalentEntry("DestructionTalentEnergyBeam", SphereIds.Destruction, "能量光束（轰击形状）",
                "消耗 1 SP 专注引导持续线形光束（近距射程，移动超 10 尺中断）。每轮自由动作可调整终点 10 + 5/4 CL 尺，扫射/进入/回合结束均结算反射减半伤害（每轮限 1 次）。",
                () => EnergyBeamTalent, hasBase));
        }

        [HarmonyPatch(typeof(BlueprintAbility), nameof(BlueprintAbility.GetRange))]
        private static class EnergyBeamAdjustRangePatch
        {
            private static void Postfix(BlueprintAbility __instance, AbilityData abilityData, ref Feet __result)
            {
                if (__instance != EnergyBeamAdjustAbility) return;
                var caster = abilityData?.Caster?.Unit;
                if (caster == null) return;
                __result = new Feet(GetEnergyBeamMaxRangeMeters(caster) / 0.3048f);
            }
        }
    }
}
