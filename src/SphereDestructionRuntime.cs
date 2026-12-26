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
    [TypeId("b7a1c0024d9a4c1b8e21a00100000001")]
    public sealed class DestructionShapeVisibility : BlueprintComponent, IAbilityVisibilityProvider
    {
        public BlueprintFeatureReference RequiredFeature;

        public bool IsAbilityVisible(AbilityData ability)
        {
            var req = RequiredFeature?.Get();
            if (req == null) return true;
            return ability?.Caster != null && ability.Caster.HasFact(req);
        }
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a1c0024d9a4c1b8e21a00100000008")]
    public sealed class DestructionBaseSpellSyncComponent : UnitFactComponentDelegate
    {
        protected override void OnActivate() => Sync();
        protected override void OnPostLoad() => Sync();

        protected override void OnDeactivate()
        {
            if (Owner?.Descriptor == null || SpheresCore.SpheresSpellbook == null || SphereDestruction.BlastParent == null)
                return;
            var sb = Owner.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb != null && sb.IsKnown(SphereDestruction.BlastParent))
                sb.RemoveSpell(SphereDestruction.BlastParent);
        }

        private void Sync()
        {
            if (Owner?.Descriptor == null || SphereDestruction.BlastParent == null) return;

            foreach (var ab in Owner.Abilities.Enumerable.Where(a => a.Blueprint == SphereDestruction.BlastParent).ToArray())
                Owner.RemoveFact(ab);

            if (SpheresCore.SpheresSpellbook != null)
            {
                SpheresRules.EnsureSpheresSpellbook(Owner.Descriptor);
            }
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000002")]
    public sealed class SpheresDestructionResourceLogic : AbilityResourceLogic
    {
        public string ShapeId = "Ray";

        public override int CalculateCost(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit?.Unit == null) return 0;
            var recipe = SphereDestruction.ResolveRecipe(unit, ability.Blueprint, ShapeId);
            int baseCost = SphereDestruction.CalculateRecipeCost(unit, recipe, recipe.TemplateKey);
            return baseCost + SpheresRules.GetMetamagicExtraSpCost(ability);
        }

        public override bool IsAbilityRestrictionPassed(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return false;
            var part = unit.Unit?.Get<UnitPartSpheres>();
            if (part == null || !part.TraditionLocked) return false;
            int cost = CalculateCost(ability);
            return SpheresRules.HasEnoughSP(unit, SphereIds.Destruction, cost);
        }

        public override void Spend(AbilityData ability)
        {
            var unit = ability?.Caster;
            if (unit == null) return;
            int cost = CalculateCost(ability);
            SpheresRules.SpendSP(unit, SphereIds.Destruction, cost);
        }
    }

    [Serializable]
    public sealed class DestructionAcidDotData
    {
        [Newtonsoft.Json.JsonProperty] public int DamageAmount = 1;
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000003")]
    public sealed class DestructionAcidDotComponent : UnitBuffComponentDelegate<DestructionAcidDotData>, ITickEachRound
    {
        public void OnNewRound()
        {
            if (Owner == null || Context == null) return;
            int amount = Math.Max(1, Data.DamageAmount);
            var dmg = new EnergyDamage(new DiceFormula(0, DiceType.Zero), amount, DamageEnergyType.Acid);
            var caster = Context.MaybeCaster ?? Owner;
            var deal = new RuleDealDamage(caster, Owner, new DamageBundle(dmg));
            Context.TriggerRule(deal);
            if (deal.Result > 0 && Context.MaybeCaster != null)
                ContextActionDestructiveBlast.TryApplyCascadeFailure(Context, Context.MaybeCaster, Owner);
            Buff?.Remove();
        }
    }

    [Serializable]
    public sealed class DestructionCascadeFailureData
    {
        [Newtonsoft.Json.JsonProperty] public int RemainingCasterTurnEnds = 2;
        [Newtonsoft.Json.JsonProperty] public TimeSpan Expires;
        [Newtonsoft.Json.JsonProperty] public bool Initialized;
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000005")]
    public sealed class DestructionCascadeFailureComponent : UnitBuffComponentDelegate<DestructionCascadeFailureData>,
        IInitiatorRulebookHandler<RuleSavingThrow>, IInitiatorRulebookSubscriber,
        ITurnBasedUnitTurnEndedHandler, ITickEachRound, IGlobalSubscriber
    {
        protected override void OnTurnOn()
        {
            base.OnTurnOn();
            if (Data.Initialized) return;
            Data.Initialized = true;
            var caster = Context?.MaybeCaster;
            var currentTurn = Game.Instance?.TurnBasedCombatController?.CurrentTurn;
            bool isCastersTurn = CombatController.IsInTurnBasedCombat() && caster != null && currentTurn != null
                && (ReferenceEquals(currentTurn.Rider, caster) || ReferenceEquals(currentTurn.Mount, caster));
            Data.RemainingCasterTurnEnds = isCastersTurn ? 2 : 1;
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
            Data.Expires = now + TimeSpan.FromSeconds(12);
        }

        private bool IsExpired()
        {
            var caster = Context?.MaybeCaster;
            if (caster == null || caster.State.IsDead) return true;
            if (CombatController.IsInTurnBasedCombat())
                return Data.RemainingCasterTurnEnds <= 0;
            var now = Game.Instance?.TimeController?.GameTime ?? TimeSpan.Zero;
            return now >= Data.Expires;
        }

        public void OnEventAboutToTrigger(RuleSavingThrow evt)
        {
            if (evt == null || Owner == null || evt.Initiator != Owner) return;
            if (IsExpired())
            {
                Buff?.Remove();
                return;
            }
            var ctx = evt.Reason?.Context;
            var caster = Context?.MaybeCaster;
            if (ctx == null || caster == null || ctx.MaybeCaster != caster) return;
            if (ctx.SourceAbility?.GetComponent<SphereAbilityComponent>()?.IsDestructiveBlast != true) return;

            var stat = Owner.Stats?.GetStat(RuleSavingThrow.GetStatFromSavingThrow(evt.Type));
            if (stat != null && Fact != null)
                evt.AddTemporaryModifier(stat.AddModifier(-1, Fact, ModifierDescriptor.UntypedStackable));
        }

        public void OnEventDidTrigger(RuleSavingThrow evt) { }

        public void HandleUnitTurnEnded(UnitEntityData unit)
        {
            if (!CombatController.IsInTurnBasedCombat()) return;
            var caster = Context?.MaybeCaster;
            if (caster == null || unit != caster) return;
            Data.RemainingCasterTurnEnds--;
            if (Data.RemainingCasterTurnEnds <= 0)
                Buff?.Remove();
        }

        public void OnNewRound()
        {
            if (IsExpired())
                Buff?.Remove();
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000006")]
    public sealed class AbilityDeliverDestructionChain : AbilityDeliverEffect
    {
        public BlueprintProjectileReference ProjectileFirstRef;
        public BlueprintProjectileReference ProjectileRef;

        public override IEnumerator<AbilityDeliveryTarget> Deliver(AbilityExecutionContext context, TargetWrapper target)
        {
            var caster = context?.MaybeCaster;
            var currentTarget = target?.Unit;
            if (caster == null || currentTarget == null) yield break;

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int maxTargets = Math.Max(2, 1 + cl / 2);
            float jumpMeters = (10 + 5 * (cl / 5)).Feet().Meters;

            var usedTargets = new HashSet<UnitEntityData> { currentTarget };
            var state = SphereDestruction.ChainStates.GetValue(context, _ => new SphereDestruction.ChainBlastState());
            UnitEntityData currentLauncher = caster;

            var firstProjBp = ProjectileFirstRef?.Get();
            var jumpProjBp = ProjectileRef?.Get() ?? firstProjBp;
            var rayWeapon = BlueprintRoot.Instance?.SystemMechanics?.RayWeapon;

            for (int i = 0; i < maxTargets; i++)
            {
                var projBp = i == 0 ? firstProjBp : jumpProjBp;
                if (projBp != null)
                {
                    var proj = Game.Instance.ProjectileController.Launch(currentLauncher, currentTarget, projBp);
                    while (!proj.IsHit)
                    {
                        if (proj.Cleared) yield break;
                        yield return null;
                    }
                }

                RuleAttackRoll attackRoll = null;
                if (rayWeapon != null)
                {
                    attackRoll = new RuleAttackRoll(caster, currentTarget, rayWeapon.CreateEntity<ItemEntityWeapon>(), 0);
                    context.TriggerRule(attackRoll);
                    attackRoll.ConsumeMirrorImageIfNecessary();
                }

                state.LastTargetDamaged = false;
                yield return new AbilityDeliveryTarget(currentTarget) { AttackRoll = attackRoll };

                if (attackRoll != null && !attackRoll.IsHit)
                    yield break;
                if (!state.LastTargetDamaged)
                    yield break;

                if (i + 1 < maxTargets)
                {
                    UnitEntityData nextTarget = null;
                    float bestDist = float.MaxValue;
                    var originPos = currentTarget.Position;
                    foreach (var unit in Game.Instance.State.Units)
                    {
                        if (unit == null || unit.Descriptor.State.IsDead || usedTargets.Contains(unit)) continue;
                        if (!caster.IsEnemy(unit)) continue;
                        float dist = Math.Max(0f, (unit.Position - originPos).magnitude - unit.Corpulence - currentTarget.Corpulence);
                        if (dist <= jumpMeters && dist < bestDist)
                        {
                            bestDist = dist;
                            nextTarget = unit;
                        }
                    }
                    if (nextTarget == null) yield break;
                    usedTargets.Add(nextTarget);
                    currentLauncher = currentTarget;
                    currentTarget = nextTarget;
                }
            }
        }
    }

    [Serializable]
    public sealed class DestructionEnergyAuraData
    {
        [Newtonsoft.Json.JsonProperty] public int RemainingRounds = 1;
        [Newtonsoft.Json.JsonProperty] public bool Initialized;
        [Newtonsoft.Json.JsonProperty] public string BlastType1 = "Bludgeoning";
        [Newtonsoft.Json.JsonProperty] public string BlastType2 = "";
        [Newtonsoft.Json.JsonProperty] public bool EnhanceDamage;
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000007")]
    public sealed class DestructionEnergyAuraComponent : UnitBuffComponentDelegate<DestructionEnergyAuraData>,
        ITurnBasedUnitTurnEndedHandler, ITickEachRound, IGlobalSubscriber
    {
        [ThreadStatic]
        internal static SphereAbilityRecipe PendingRecipe;

        private IFxHandle m_AuraFxHandle;

        protected override void OnTurnOn()
        {
            base.OnTurnOn();
            if (!Data.Initialized)
            {
                Data.Initialized = true;
                int mod = Owner?.Descriptor != null ? SpheresRules.GetCastingModifier(Owner.Descriptor) : 0;
                int rounds = Math.Max(1, mod);
                if (Context != null && Context.HasMetamagic(Metamagic.Extend))
                    rounds *= 2;
                Data.RemainingRounds = rounds;
                if (PendingRecipe != null)
                {
                    Data.BlastType1 = PendingRecipe.GetSelection("BlastType1", "Bludgeoning");
                    Data.BlastType2 = PendingRecipe.GetSelection("BlastType2", "");
                    Data.EnhanceDamage = PendingRecipe.HasFlag("EnhanceDamage");
                }
            }
            RefreshVisual();
        }

        protected override void OnPostLoad()
        {
            base.OnPostLoad();
            RefreshVisual();
        }

        protected override void OnTurnOff()
        {
            if (m_AuraFxHandle != null)
            {
                FxHelper.Destroy(m_AuraFxHandle);
                m_AuraFxHandle = null;
            }
            base.OnTurnOff();
        }

        internal void RefreshVisual()
        {
            if (m_AuraFxHandle != null)
            {
                FxHelper.Destroy(m_AuraFxHandle);
                m_AuraFxHandle = null;
            }

            if (Owner?.View == null || Owner.State.IsDead) return;
            var prefab = new PrefabLink { AssetId = AuraRadiusVisual01458.RingAsset }.Load();
            if (prefab == null) return;

            var handle = FxHelper.SpawnFxOnUnit(prefab, Owner.View);
            if (handle == null) return;
            m_AuraFxHandle = handle;

            int cl = Owner.Descriptor != null ? SpheresRules.GetSphereCasterLevel(Owner.Descriptor, SphereIds.Destruction) : 1;
            float radiusFeet = 5f + 5f * (cl / 10);
            float scaleFactor = Mathf.Clamp(radiusFeet / AuraRadiusVisual01458.SourceRadiusFeet, 0.1f, 4f);

            var recipe = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = "EnergyAura"
            };
            recipe.SetSelection("BlastType1", Data.BlastType1);
            recipe.SetSelection("BlastType2", Data.BlastType2);
            Color tint = SphereDestruction.GetBlastTintColor(recipe);

            handle.RunAfterSpawn(go =>
            {
                if (go == null || handle.IsDestroyed) return;
                SphereDestruction.ApplyFxScale(go, scaleFactor);
                SphereDestruction.ApplyFxTint(go, tint);
            });
        }

        public void HandleUnitTurnEnded(UnitEntityData unit)
        {
            if (!CombatController.IsInTurnBasedCombat()) return;
            if (Owner == null || unit != Owner) return;
            PulseAndTick();
        }

        public void OnNewRound()
        {
            if (CombatController.IsInTurnBasedCombat()) return;
            PulseAndTick();
        }

        private void PulseAndTick()
        {
            if (Owner == null || Owner.State.IsDead || Context == null)
            {
                Buff?.Remove();
                return;
            }

            int cl = Context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(Owner.Descriptor, SphereIds.Destruction);
            int dc = Context.Params?.DC ?? SpheresRules.GetSphereDC(Owner.Descriptor, SphereIds.Destruction);
            float radiusMeters = (5 + 5 * (cl / 10)).Feet().Meters;

            var recipe = new SphereAbilityRecipe
            {
                SphereId = SphereIds.Destruction,
                TemplateKey = "EnergyAura"
            };
            recipe.SetSelection("BlastType1", Data.BlastType1);
            recipe.SetSelection("BlastType2", Data.BlastType2);
            recipe.SetFlag("EnhanceDamage", Data.EnhanceDamage);

            var targets = Game.Instance.State.Units
                .Where(u => u != null && !u.Descriptor.State.IsDead && Owner.IsEnemy(u)
                    && Math.Max(0f, (u.Position - Owner.Position).magnitude - u.Corpulence - Owner.Corpulence) <= radiusMeters)
                .ToList();

            foreach (var target in targets)
            {
                var sr = Context.TriggerRule(new RuleSpellResistanceCheck(Context, target));
                if (sr.IsSpellResisted) continue;

                var save = Context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc));
                if (save.IsPassed && Context.HasMetamagic(Metamagic.Persistent))
                    save = Context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc) { PersistentSpell = true });
                if (save.Success) continue;

                bool prevMin = SphereDestruction.s_InMinimizedBlastDamage;
                SphereDestruction.s_InMinimizedBlastDamage = true;
                try
                {
                    ContextActionDestructiveBlast.ExecuteBlast(Context, Owner, target, recipe, isAoE: false, applyEnergyAuraBuff: false);
                }
                finally
                {
                    SphereDestruction.s_InMinimizedBlastDamage = prevMin;
                }
            }

            Data.RemainingRounds--;
            if (Data.RemainingRounds <= 0)
                Buff?.Remove();
        }
    }

    [TypeId("b7a1c0024d9a4c1b8e21a00100000004")]
    public sealed class ContextActionDestructiveBlast : ContextAction
    {
        public bool IsAoE = false;
        public string ShapeId = "Ray";

        public override string GetCaption() => "Destructive Blast";

        public override void RunAction()
        {
            var caster = Context?.MaybeCaster;
            if (caster?.Descriptor == null) return;

            var recipe = SphereDestruction.ResolveRecipe(caster.Descriptor, Context?.SourceAbility, ShapeId);
            if (recipe?.TemplateKey == "EnergySphere")
            {
                var spawnPos = Target.IsUnit ? Target.Unit.Position : Target.Point;
                SphereDestruction.CreateEnergySphere(Context, caster, spawnPos, recipe);
                return;
            }
            if (recipe?.TemplateKey == "EnergyBeam")
            {
                var endPos = Target.IsUnit ? Target.Unit.Position : Target.Point;
                SphereDestruction.CreateEnergyBeam(Context, caster, endPos, recipe);
                return;
            }
            if (recipe?.TemplateKey == "Rebuff")
            {
                SphereDestruction.ExecuteRebuff(Context, caster, Target?.Unit, recipe);
                return;
            }
            if (recipe?.TemplateKey == "EnergyLeap")
            {
                var endPos = Target.IsUnit ? Target.Unit.Position : Target.Point;
                SphereDestruction.ExecuteEnergyLeap(Context, caster, endPos, recipe);
                return;
            }
            if (recipe?.TemplateKey == "EnergyWall")
            {
                var wallPos = Target.IsUnit ? Target.Unit.Position : Target.Point;
                SphereDestruction.ExecuteEnergyWall(Context, caster, wallPos, recipe);
                return;
            }

            var target = Target?.Unit;
            if (target == null) return;
            ExecuteBlast(Context, caster, target, recipe, IsAoE);
        }

        internal static void ExecuteBlast(MechanicsContext context, UnitEntityData caster, UnitEntityData target, SphereAbilityRecipe recipe, bool isAoE, bool applyEnergyAuraBuff = true)
        {
            if (context == null || caster?.Descriptor == null || recipe == null) return;

            string shapeKey = string.IsNullOrEmpty(recipe.TemplateKey) ? "Ray" : recipe.TemplateKey;
            if (applyEnergyAuraBuff && shapeKey == "EnergyStrike")
            {
                if (target == null) return;
                if (!SphereDestruction.ExecuteEnergyStrike(context, caster, target, recipe))
                    return;
            }
            if (applyEnergyAuraBuff && shapeKey == "EnergySatellite")
            {
                SphereDestruction.CreateEnergySatellites(context, caster, recipe);
                return;
            }
            if (applyEnergyAuraBuff && shapeKey == "EnergySphere")
            {
                var spawnPos = target != null ? target.Position : caster.Position;
                SphereDestruction.CreateEnergySphere(context, caster, spawnPos, recipe);
                return;
            }
            if (applyEnergyAuraBuff && shapeKey == "EnergyBeam")
            {
                var endPos = target != null ? target.Position : caster.Position;
                SphereDestruction.CreateEnergyBeam(context, caster, endPos, recipe);
                return;
            }
            if (applyEnergyAuraBuff && shapeKey == "Rebuff")
            {
                SphereDestruction.ExecuteRebuff(context, caster, target, recipe);
                return;
            }
            if (applyEnergyAuraBuff && shapeKey == "EnergyLeap")
            {
                var endPos = target != null ? target.Position : caster.Position;
                SphereDestruction.ExecuteEnergyLeap(context, caster, endPos, recipe);
                return;
            }
            if (applyEnergyAuraBuff && shapeKey == "EnergyWall")
            {
                var wallPos = target != null ? target.Position : caster.Position;
                SphereDestruction.ExecuteEnergyWall(context, caster, wallPos, recipe);
                return;
            }
            if (applyEnergyAuraBuff && shapeKey == "EnergyAura")
            {
                if (SphereDestruction.EnergyAuraBuff != null)
                {
                    var prevPending = DestructionEnergyAuraComponent.PendingRecipe;
                    DestructionEnergyAuraComponent.PendingRecipe = recipe;
                    try
                    {
                        int mod = SpheresRules.GetCastingModifier(caster.Descriptor);
                        int rounds = Math.Max(1, mod);
                        if (context.HasMetamagic(Metamagic.Extend))
                            rounds *= 2;
                        var auraBuff = caster.Descriptor.AddBuff(SphereDestruction.EnergyAuraBuff, context, TimeSpan.FromSeconds(rounds * 6));
                        var runtime = auraBuff?.Components.FirstOrDefault(c => c.SourceBlueprintComponent is DestructionEnergyAuraComponent);
                        var data = runtime?.GetData<DestructionEnergyAuraData>();
                        if (data != null)
                        {
                            data.BlastType1 = recipe.GetSelection("BlastType1", "Bludgeoning");
                            data.BlastType2 = recipe.GetSelection("BlastType2", "");
                            data.EnhanceDamage = recipe.HasFlag("EnhanceDamage");
                        }
                    }
                    finally
                    {
                        DestructionEnergyAuraComponent.PendingRecipe = prevPending;
                    }
                }
                return;
            }

            if (target == null) return;
            if (SphereDestruction.IsImmuneToOwnBlast(caster, target))
                return;
            if (isAoE && context.HasMetamagic(Metamagic.Selective) && !caster.IsEnemy(target))
                return;

            int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
            int dc = context.Params?.DC ?? SpheresRules.GetSphereDC(caster.Descriptor, SphereIds.Destruction);
            bool enhanceDamage = recipe.HasFlag("EnhanceDamage");
            int maxBaseDice = context.HasMetamagic(Metamagic.Intensified) ? 15 : 10;
            int diceCount = enhanceDamage ? Math.Max(2, cl) : (1 + Math.Max(0, cl - 1) / 2);
            if (!enhanceDamage && diceCount > maxBaseDice) diceCount = maxBaseDice;
            if (SphereDestruction.s_SalvoDiceOverride.HasValue)
                diceCount = Math.Max(1, SphereDestruction.s_SalvoDiceOverride.Value);

            SalvoCastState salvoState = null;
            if (shapeKey == "BlastSalvo")
            {
                var castRoot = context.SourceAbilityContext ?? context;
                SphereDestruction.SalvoStates.TryGetValue(castRoot, out salvoState);
            }

            string rawType1 = recipe.GetSelection("BlastType1", "Bludgeoning");
            string rawType2 = recipe.GetSelection("BlastType2", "");
            bool hasAdmixture = SphereDestruction.AdmixtureTalent != null
                && caster.Descriptor.HasFact(SphereDestruction.AdmixtureTalent)
                && !string.IsNullOrEmpty(rawType2)
                && rawType2 != rawType1
                && SphereDestruction.HasBlastType(caster.Descriptor, rawType2);

            string type1 = SphereDestruction.HasBlastType(caster.Descriptor, rawType1) ? rawType1 : "Bludgeoning";
            string type2 = hasAdmixture ? rawType2 : null;

            int perDieBonus = 0;
            if (Incanter.Class != null && Incanter.DestructionSpecFeature != null && caster.Descriptor.HasFact(Incanter.DestructionSpecFeature))
            {
                int incLevel = caster.Descriptor.Progression.GetClassLevel(Incanter.Class);
                if (incLevel >= 11) perDieBonus += 2;
                else if (incLevel >= 3) perDieBonus += 1;
            }

            bool isUnshaped = shapeKey == "Ray" || shapeKey == "Touch";
            if (isUnshaped && SphereDestruction.FocusedBlastTalent != null && caster.Descriptor.HasFact(SphereDestruction.FocusedBlastTalent))
                perDieBonus += 1;

            bool isBolstered = context.HasMetamagic(Metamagic.Bolstered);
            if (isBolstered)
                perDieBonus += 2;

            bool isEmpower = context.HasMetamagic(Metamagic.Empower);
            bool isMaximize = context.HasMetamagic(Metamagic.Maximize);

            bool useCrafted = type2 == null && type1 == "Bludgeoning"
                && SphereDestruction.CraftedBlastTalent != null
                && caster.Descriptor.HasFact(SphereDestruction.CraftedBlastTalent);

            bool savedHalf = false;
            if (isAoE)
            {
                var saveRule = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc));
                if (saveRule.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                    saveRule = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc) { PersistentSpell = true });
                savedHalf = saveRule.Success;
            }

            void ApplyDamageMetamagic(BaseDamage dmg)
            {
                if (dmg == null) return;
                if (isEmpower) dmg.EmpowerBonus.Set(1.5f, Metamagic.Empower);
                if (isMaximize) dmg.CalculationType.Set(DamageCalculationType.Maximized, Metamagic.Maximize);
            }

            void TryTriggerBolsteredAoE(BaseDamage primaryDmg, int diceForBolster)
            {
                if (!isBolstered) return;
                var abCtx = context as AbilityExecutionContext ?? (context.SourceAbilityContext as AbilityExecutionContext);
                if (abCtx == null) return;
                abCtx.BolsteredMetamagicTargets.Add(target);
                int bolsteredBonus = 2 * diceForBolster;
                var dmgTypeDesc = primaryDmg.CreateTypeDescription();
                foreach (var nearby in MetamagicHelper.GetBolsteredAreaEffectUnits(target.Position))
                {
                    if (nearby == null || abCtx.BolsteredMetamagicTargets.Contains(nearby)) continue;
                    if (!nearby.IsEnemy(caster) || nearby.Descriptor.State.IsFinallyDead) continue;
                    nearby.Ensure<UnitPartBolsteredAoE>().AddDamage(abCtx, dmgTypeDesc, bolsteredBonus);
                }
            }

            void TryTriggerToppling(int dealtDamage)
            {
                if (dealtDamage <= 0 || target.HPLeft <= 0) return;
                if (type1 != "Force" && type2 != "Force") return;
                if (!context.HasMetamagic(TopplingSpell.Metamagic)) return;
                if (!s_ToppledTargets.GetValue(context, _ => new HashSet<string>()).Add(target.UniqueId)) return;
                var stat = SpheresRules.GetCastingAbility(caster.Descriptor);
                context.TriggerRule(new RuleCombatManeuver(caster, target, CombatManeuver.Trip)
                {
                    Reason = new RuleReason(context),
                    ReplaceBaseStat = stat,
                    ReplaceAttackBonus = cl,
                    IgnoreConcealment = true
                });
            }

            int extendMult = context.HasMetamagic(Metamagic.Extend) ? 2 : 1;
            if (type2 == null)
            {
                if (type1 == "Invigorating" && !SphereDestruction.IsNonLivingTarget(target))
                {
                    if (!savedHalf)
                        SphereDestruction.ApplyInvigoratingToLiving(context, caster, target, diceCount, perDieBonus, dc, isEmpower, isMaximize, extendMult);
                    return;
                }
                if (SphereDestruction.IsNoDamageToUndeadType(type1) && target.Descriptor.IsUndead)
                {
                    if ((!isAoE || !savedHalf) && (salvoState == null || salvoState.TypeEffectTargets.Add(target.UniqueId)))
                        ApplyTypeEffect(context, caster, target, type1, diceCount, dc);
                    return;
                }
                var dmg = BuildDamage(type1, diceCount, perDieBonus * diceCount, useCrafted, target);
                ApplyDamageMetamagic(dmg);
                SphereDestruction.TagPenetratingDamage(dmg, caster, recipe, cl);
                var deal = new RuleDealDamage(caster, target, new DamageBundle(dmg))
                {
                    HalfBecauseSavingThrow = savedHalf,
                    DisablePrecisionDamage = isBolstered
                };
                context.TriggerRule(deal);
                TryTriggerBolsteredAoE(dmg, diceCount);
                if (deal.Result > 0)
                {
                    if (SphereDestruction.ChainStates.TryGetValue(context, out var chainState))
                        chainState.LastTargetDamaged = true;
                    if (salvoState == null || salvoState.CascadeTargets.Add(target.UniqueId))
                        TryApplyCascadeFailure(context, caster, target);
                }
                if ((!isAoE || !savedHalf) && (salvoState == null || salvoState.TypeEffectTargets.Add(target.UniqueId)))
                    ApplyTypeEffect(context, caster, target, type1, diceCount, dc);
                TryTriggerToppling(deal.Result);
                if (salvoState == null || salvoState.AdmixtureTargets.Add(target.UniqueId))
                    SphereDestructionAdmixtureFeats.TryExecuteAfterBlast(context, caster, target, recipe, deal.Result > 0 || (isAoE && !savedHalf));
            }
            else
            {
                int dice1 = Math.Max(1, diceCount / 2);
                int dice2 = Math.Max(1, diceCount - dice1);
                var dmgList = new List<BaseDamage>();
                bool t1LivingInvig = type1 == "Invigorating" && !SphereDestruction.IsNonLivingTarget(target);
                bool t2LivingInvig = type2 == "Invigorating" && !SphereDestruction.IsNonLivingTarget(target);
                bool t1NoDmgUndead = SphereDestruction.IsNoDamageToUndeadType(type1) && target.Descriptor.IsUndead;
                bool t2NoDmgUndead = SphereDestruction.IsNoDamageToUndeadType(type2) && target.Descriptor.IsUndead;

                BaseDamage dmg1 = null, dmg2 = null;
                if (t1LivingInvig)
                {
                    if (!savedHalf)
                        SphereDestruction.ApplyInvigoratingToLiving(context, caster, target, dice1, perDieBonus, dc, isEmpower, isMaximize, extendMult);
                }
                else if (!t1NoDmgUndead)
                {
                    dmg1 = BuildDamage(type1, dice1, perDieBonus * dice1, false, target);
                    ApplyDamageMetamagic(dmg1);
                    SphereDestruction.TagPenetratingDamage(dmg1, caster, recipe, cl);
                    dmgList.Add(dmg1);
                }

                if (t2LivingInvig)
                {
                    if (!savedHalf)
                        SphereDestruction.ApplyInvigoratingToLiving(context, caster, target, dice2, perDieBonus, dc, isEmpower, isMaximize, extendMult);
                }
                else if (!t2NoDmgUndead)
                {
                    dmg2 = BuildDamage(type2, dice2, perDieBonus * dice2, false, target);
                    ApplyDamageMetamagic(dmg2);
                    SphereDestruction.TagPenetratingDamage(dmg2, caster, recipe, cl);
                    dmgList.Add(dmg2);
                }

                int dealtResult = 0;
                if (dmgList.Count > 0)
                {
                    var deal = new RuleDealDamage(caster, target, new DamageBundle(dmgList.ToArray()))
                    {
                        HalfBecauseSavingThrow = savedHalf,
                        DisablePrecisionDamage = isBolstered
                    };
                    context.TriggerRule(deal);
                    dealtResult = deal.Result;
                    TryTriggerBolsteredAoE(dmgList[0], diceCount);
                    if (dealtResult > 0)
                    {
                        if (SphereDestruction.ChainStates.TryGetValue(context, out var chainState))
                            chainState.LastTargetDamaged = true;
                        if (salvoState == null || salvoState.CascadeTargets.Add(target.UniqueId))
                            TryApplyCascadeFailure(context, caster, target);
                    }
                }
                if ((!isAoE || !savedHalf) && (salvoState == null || salvoState.TypeEffectTargets.Add(target.UniqueId)))
                {
                    if (!t1LivingInvig) ApplyTypeEffect(context, caster, target, type1, dice1, dc);
                    if (!t2LivingInvig) ApplyTypeEffect(context, caster, target, type2, dice2, dc);
                }
                TryTriggerToppling(dealtResult);
                if (salvoState == null || salvoState.AdmixtureTargets.Add(target.UniqueId))
                    SphereDestructionAdmixtureFeats.TryExecuteAfterBlast(context, caster, target, recipe, dealtResult > 0 || (isAoE && !savedHalf));
            }
        }

        internal static void TryApplyCascadeFailure(MechanicsContext context, UnitEntityData caster, UnitEntityData target)
        {
            if (context == null || caster?.Descriptor == null || target?.Descriptor == null) return;
            if (target.HPLeft <= 0) return;
            if (SphereDestruction.CascadeFailureTalent == null || SphereDestruction.CascadeFailureDebuff == null) return;
            if (!caster.Descriptor.HasFact(SphereDestruction.CascadeFailureTalent)) return;
            target.Descriptor.AddBuff(SphereDestruction.CascadeFailureDebuff, context, null);
        }

        private static BaseDamage BuildDamage(string typeId, int dice, int bonus, bool crafted, UnitEntityData target = null)
        {
            DiceType dieType = DiceType.D6;
            if (typeId == "Alkali" || typeId == "Invigorating" || typeId == "Shock" || typeId == "Shrapnel")
                dieType = DiceType.D4;
            else if (typeId == "Searing")
                dieType = DiceType.D8;
            else if (typeId == "Incandescent" || typeId == "Radiant")
                dieType = SphereDestruction.IsUndeadOrSunlightVulnerable(target) ? DiceType.D8 : DiceType.D4;
            else if (typeId == "Blinding")
                dieType = SphereDestruction.IsUndeadOrSunlightVulnerable(target) ? DiceType.D8 : DiceType.D6;

            var formula = new DiceFormula(dice, dieType);
            switch (typeId)
            {
                case "Acid":
                case "Alkali":
                case "Adhesive":
                case "Corrosive":
                    return new EnergyDamage(formula, bonus, DamageEnergyType.Acid);
                case "Cold":
                case "Freezing":
                    return new EnergyDamage(formula, bonus, DamageEnergyType.Cold);
                case "Electricity":
                case "Attracting":
                case "Shock":
                    return new EnergyDamage(formula, bonus, DamageEnergyType.Electricity);
                case "Fire":
                case "Blistering":
                case "Searing":
                case "Sweltering":
                    return new EnergyDamage(formula, bonus, DamageEnergyType.Fire);
                case "Force":
                    return new ForceDamage(new ModifiableDiceFormula(formula), bonus);
                case "Blinding":
                case "Incandescent":
                case "Radiant":
                    return new DirectDamage(formula, bonus);
                case "Invigorating":
                    return new EnergyDamage(formula, bonus, DamageEnergyType.PositiveEnergy);
                case "Gloom":
                case "Nether":
                case "Tenebrous":
                    return new EnergyDamage(formula, bonus, DamageEnergyType.NegativeEnergy);
                case "Shrapnel":
                    return new PhysicalDamage(new ModifiableDiceFormula(formula), bonus, PhysicalDamageForm.Slashing);
                case "Stone":
                    return new PhysicalDamage(new ModifiableDiceFormula(formula), bonus,
                        PhysicalDamageForm.Bludgeoning | PhysicalDamageForm.Piercing | PhysicalDamageForm.Slashing);
                default:
                {
                    var form = crafted
                        ? (PhysicalDamageForm.Bludgeoning | PhysicalDamageForm.Piercing | PhysicalDamageForm.Slashing)
                        : PhysicalDamageForm.Bludgeoning;
                    var phys = new PhysicalDamage(new ModifiableDiceFormula(formula), bonus, form);
                    if (crafted)
                        SphereDestruction.CraftedBlastDamages.Add(phys, new object());
                    return phys;
                }
            }
        }

        private static readonly ConditionalWeakTable<MechanicsContext, HashSet<string>> s_ToppledTargets =
            new ConditionalWeakTable<MechanicsContext, HashSet<string>>();

        private static void ApplyTypeEffect(MechanicsContext context, UnitEntityData caster, UnitEntityData target, string typeId, int diceCount, int dc)
        {
            if (target.HPLeft <= 0) return;
            int mult = context != null && context.HasMetamagic(Metamagic.Extend) ? 2 : 1;
            switch (typeId)
            {
                case "Acid":
                {
                    var buff = target.Descriptor.AddBuff(SphereDestruction.AcidDotBuff, context, TimeSpan.FromSeconds(6 * mult));
                    var runtime = buff?.Components.FirstOrDefault(c => c.SourceBlueprintComponent is DestructionAcidDotComponent);
                    var data = runtime?.GetData<DestructionAcidDotData>();
                    if (data != null) data.DamageAmount = Math.Max(1, diceCount);
                    break;
                }
                case "Cold":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc) { PersistentSpell = true });
                    if (!save.Success)
                        target.Descriptor.AddBuff(SphereDestruction.FrostStaggeredBuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Electricity":
                {
                    // Electric Blast penalty (-3) applies directly to attack rolls and saving throws against this blast,
                    // not as a lingering debuff after hit.
                    break;
                }
                case "Fire":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc) { PersistentSpell = true });
                    if (!save.Success)
                        target.Descriptor.AddBuff(SphereDestruction.FireBurningBuff, context, TimeSpan.FromSeconds(18 * mult));
                    break;
                }
                case "Force":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc) { PersistentSpell = true });
                    if (!save.Success && SphereDestruction.ForceProneBuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.ForceProneBuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Attracting":
                {
                    if (SphereDestruction.AttractingAcDebuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.AttractingAcDebuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Alkali":
                {
                    int cl = context.Params?.CasterLevel ?? SpheresRules.GetSphereCasterLevel(caster.Descriptor, SphereIds.Destruction);
                    var stat = SpheresRules.GetCastingAbility(caster.Descriptor);
                    context.TriggerRule(new RuleCombatManeuver(caster, target, CombatManeuver.Trip)
                    {
                        Reason = new RuleReason(context),
                        ReplaceBaseStat = stat,
                        ReplaceAttackBonus = cl,
                        IgnoreConcealment = true
                    });
                    break;
                }
                case "Adhesive":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Reflex, dc) { PersistentSpell = true });
                    if (!save.Success && SphereDestruction.AdhesiveEntangledBuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.AdhesiveEntangledBuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Blinding":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc) { PersistentSpell = true });
                    if (!save.Success && SphereDestruction.BlindingBlindBuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.BlindingBlindBuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Corrosive":
                {
                    int weakVal = Math.Max(1, diceCount / 2);
                    int durSec = SphereDestruction.Roll1d4DurationSeconds(mult);
                    SphereDestruction.ApplyWeaknessBuff(
                        target, SphereDestruction.CorrosiveWeaknessBuff, context, weakVal, durSec,
                        SphereWeaknessFlags.Bludgeoning | SphereWeaknessFlags.Piercing | SphereWeaknessFlags.Slashing);
                    break;
                }
                case "Drenching":
                {
                    int weakVal = Math.Max(1, diceCount / 2);
                    int durSec = SphereDestruction.Roll1d4DurationSeconds(mult);
                    SphereDestruction.ApplyWeaknessBuff(
                        target, SphereDestruction.DrenchingWeaknessBuff, context, weakVal, durSec,
                        SphereWeaknessFlags.Cold | SphereWeaknessFlags.Electricity);
                    break;
                }
                case "Freezing":
                {
                    int weakVal = Math.Max(1, diceCount / 2);
                    int durSec = SphereDestruction.Roll1d4DurationSeconds(mult);
                    SphereDestruction.ApplyWeaknessBuff(
                        target, SphereDestruction.FreezingWeaknessBuff, context, weakVal, durSec,
                        SphereWeaknessFlags.Bludgeoning | SphereWeaknessFlags.Cold);
                    break;
                }
                case "Blistering":
                {
                    if (SphereDestruction.BlisteringFortDebuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.BlisteringFortDebuff, context, TimeSpan.FromSeconds(SphereDestruction.Roll1d4DurationSeconds(mult)));
                    break;
                }
                case "Incandescent":
                {
                    if (SphereDestruction.IncandescentDebuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.IncandescentDebuff, context, TimeSpan.FromSeconds(SphereDestruction.Roll1d4DurationSeconds(mult)));
                    break;
                }
                case "Gloom":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc) { PersistentSpell = true });
                    if (!save.Success)
                    {
                        if (target.Descriptor.IsUndead)
                            SphereDestruction.AddBuffBypassingUndeadImmunity(target, SphereDestruction.GloomUndeadBlindBuff, context, TimeSpan.FromSeconds(6 * mult));
                        else if (SphereDestruction.GloomNauseatedBuff != null)
                            target.Descriptor.AddBuff(SphereDestruction.GloomNauseatedBuff, context, TimeSpan.FromSeconds(6 * mult));
                    }
                    break;
                }
                case "Gore":
                {
                    if (SphereDestruction.GoreFortDebuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.GoreFortDebuff, context, TimeSpan.FromSeconds(SphereDestruction.Roll1d4DurationSeconds(mult)));
                    break;
                }
                case "Nether":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Will, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Will, dc) { PersistentSpell = true });
                    if (!save.Success)
                    {
                        if (target.Descriptor.IsUndead)
                            SphereDestruction.AddBuffBypassingUndeadImmunity(target, SphereDestruction.NetherUndeadFrightenedBuff, context, TimeSpan.FromSeconds(6 * mult));
                        else if (SphereDestruction.NetherShakenBuff != null)
                            target.Descriptor.AddBuff(SphereDestruction.NetherShakenBuff, context, TimeSpan.FromSeconds(6 * mult));
                    }
                    break;
                }
                case "Radiant":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc) { PersistentSpell = true });
                    if (!save.Success && SphereDestruction.RadiantConcealmentBuff != null)
                        SphereDestruction.AddBuffBypassingUndeadImmunity(target, SphereDestruction.RadiantConcealmentBuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Shock":
                {
                    var save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc));
                    if (save.IsPassed && context.HasMetamagic(Metamagic.Persistent))
                        save = context.TriggerRule(new RuleSavingThrow(target, SavingThrowType.Fortitude, dc) { PersistentSpell = true });
                    if (!save.Success && SphereDestruction.ShockDazedBuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.ShockDazedBuff, context, TimeSpan.FromSeconds(6 * mult));
                    break;
                }
                case "Shrapnel":
                {
                    if (SphereDestruction.ShrapnelBleedBuff != null)
                    {
                        int bleed = Math.Max(1, diceCount / 2);
                        var buff = target.Descriptor.AddBuff(SphereDestruction.ShrapnelBleedBuff, context, TimeSpan.FromMinutes(1 * mult));
                        var runtime = buff?.Components.FirstOrDefault(c => c.SourceBlueprintComponent is DestructionShrapnelBleedComponent);
                        var data = runtime?.GetData<DestructionShrapnelBleedData>();
                        if (data != null)
                            data.BleedAmount = Math.Max(data.BleedAmount, bleed);
                    }
                    break;
                }
                case "Sweltering":
                {
                    int weakVal = Math.Max(1, diceCount / 2);
                    int durSec = SphereDestruction.Roll1d4DurationSeconds(mult);
                    SphereDestruction.ApplyWeaknessBuff(
                        target, SphereDestruction.SwelteringWeaknessBuff, context, weakVal, durSec,
                        SphereWeaknessFlags.Fire);
                    break;
                }
                case "Tenebrous":
                {
                    if (target.Descriptor.IsUndead)
                        SphereDestruction.AddBuffBypassingUndeadImmunity(target, SphereDestruction.TenebrousUndeadSickenedBuff, context, TimeSpan.FromSeconds(6 * mult));
                    else if (SphereDestruction.TenebrousAttackDebuff != null)
                        target.Descriptor.AddBuff(SphereDestruction.TenebrousAttackDebuff, context, TimeSpan.FromSeconds(SphereDestruction.Roll1d4DurationSeconds(mult)));
                    break;
                }
            }
        }
    }

    internal sealed class DestructionWorkbenchProvider : ISphereWorkbenchProvider
    {
        public string SphereId => SphereIds.Destruction;
        public string DisplayName => "破坏魔域";

        public bool IsUnlocked(UnitDescriptor unit) => SpheresCore.HasDestructionSphere(unit);

        public SphereAbilityRecipe CreateDefaultRecipe() => SphereDestruction.CreateDefaultRecipe();

        public void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereDestruction.NormalizeRecipe(unit, recipe);

        public IReadOnlyList<WorkbenchTemplateOption> GetTemplates(UnitDescriptor unit)
        {
            var list = new List<WorkbenchTemplateOption>();
            foreach (var shapeId in SphereDestruction.BlastShapes)
            {
                if (!SphereDestruction.HasShape(unit, shapeId)) continue;
                string desc;
                switch (shapeId)
                {
                    case "Ray": desc = "远程接触攻击（默认形态），近距射程"; break;
                    case "Touch": desc = "近战接触攻击，接触射程"; break;
                    case "ExplosiveOrb": desc = "指定点 5 尺半径爆炸（反射豁免减半）"; break;
                    case "SculptCone": desc = "30 尺锥形范围伤害（+1 SP，反射豁免减半）"; break;
                    case "SculptLine": desc = "60 尺线形范围伤害（+1 SP，反射豁免减半）"; break;
                    case "Chain": desc = "链式远程接触攻击（+1 SP，至多 1 + 1/2 CL 个目标，未命中或未伤则中断）"; break;
                    case "EnergyAura": desc = "移动动作开启能量光环（+1 SP），每回合结束对周围敌对生物造成最小伤害（反射抵消）"; break;
                    case "EnergySatellite": desc = "消耗 1 SP 凝聚环绕自身的能量卫星（1 分钟/CL）；CL 10 起可整轮一次凝聚上限数量并分别指定类型。迅捷发射 1 颗或标准齐射全部（反射减半）"; break;
                    case "EnergyStrike": desc = "标准动作进行一次单独的武器攻击并附带破坏轰击（无法低于标准动作，施法不引发借机攻击）"; break;
                    case "EnergySphere": desc = "塑造成可平滑移动的 5 尺能量法球（移速 20 + 5/2 CL 尺，反射豁免抵消）。默认专注，可 +1 SP 延长至 1 轮/CL"; break;
                    case "EnergyBeam": desc = "消耗 1 SP 专注引导持续线形光束（近距射程，移动超 10 尺中断）。每轮自由动作可调整终点 10 + 5/4 CL 尺，扫射/进入/回合结束均结算反射减半伤害（每轮限 1 次）"; break;
                    case "Rebuff": desc = "护卫 1 个盟友 1 轮（反射闪避、远程 AC +2、反射豁免 +1，每 5 CL 再 +2/+1）。可 +1 SP 迅捷发动或改为自身周围 10 + 5/5 CL 尺盟友（+2 SP 兼得）"; break;
                    case "EnergyLeap": desc = "消耗 1 SP 沿直线移动至多等同于破坏轰击射程的距离（不引发借机攻击），对路径上的敌人造成破坏轰击效果（反射豁免减半）"; break;
                    case "EnergyWall": desc = "塑造成 5 尺能量墙（专注维持）。可 +1 SP 强化为 50 尺长墙或半径 max(5, 5/2 CL) 尺的半球形能量罩（免专注，1 轮/CL）。生成时反射抵消，穿过直接受伤"; break;
                    case "BlastSalvo": desc = "齐射 2 道破坏轰击涌流（可 +1 SP 增至 3 + floor(CL/6) 道；可选近战接触）。伤害骰自动平均分配（余数归末发），目标死亡自动切换射程内最近敌人；同一目标附加效果仅生效一次"; break;
                    default: desc = ""; break;
                }
                list.Add(new WorkbenchTemplateOption(shapeId, SphereDestruction.BlastShapeLabel(shapeId), desc));
            }
            return list;
        }

        public IReadOnlyList<WorkbenchChoiceGroup> GetChoiceGroups(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var groups = new List<WorkbenchChoiceGroup>();

            string BlastDesc(string typeId)
            {
                switch (typeId)
                {
                    case "Bludgeoning": return "默认钝击伤害，无额外消耗";
                    case "Acid": return "强酸伤害，下回合额外承受每骰 1 点酸伤";
                    case "Cold": return "寒冷伤害，强韧豁免未通过则恍惚 1 轮";
                    case "Electricity": return "电击伤害，穿金属甲或金属构成敌人对抗此轰击承受 -3 减值";
                    case "Fire": return "火焰伤害，反射豁免未通过则点燃（1d6/轮）";
                    case "Force": return "力场伤害（+1 SP），反射未通过则倒地";
                    case "Attracting": return "电击伤害，目标 AC -2 持续 1 轮";
                    case "Alkali": return "强酸伤害（d4 替代 d6），远程摔绊（CL + 施法属性调整值）";
                    case "Adhesive": return "强酸伤害，反射未通过则纠缠且无法移动 1 轮";
                    case "Blinding": return "无类型伤害（+1 SP；对不死/阳光脆弱为 d8），强韧未通过则目盲 1 轮";
                    case "Corrosive": return "强酸伤害（+1 SP），命中/未通过反射豁免者 1d4 轮内获得 1/2 骰数钝击/穿刺/挥砍弱点（单次攻击仅生效一次）";
                    case "Drenching": return "钝击伤害，1d4 轮内获得 1/2 骰数寒冷/电击弱点";
                    case "Freezing": return "寒冷伤害，1d4 轮内获得 1/2 骰数钝击/寒冷弱点";
                    case "Blistering": return "火焰伤害，1d4 轮内强韧豁免 -2";
                    case "Incandescent": return "无类型 d4 伤害（对不死/阳光脆弱为 d8），1d4 轮内察觉与意志豁免 -2";
                    case "Invigorating": return "正能量 d4 伤害（+1 SP，非活物）；活物免伤获等量临时生命（上限最大生命，1 小时），强韧未通过则晕眩 1 轮";
                    case "Gloom": return "负能量伤害，强韧未通过则恶心 1 轮；不死生物免伤，强韧未通过则目盲 1 轮（绕过免疫）";
                    case "Gore": return "钝击伤害，无视法术抗力/反魔；1d4 轮内强韧豁免 -1（对抗疾病/毒素 -3）";
                    case "Nether": return "负能量伤害，意志未通过则战栗 1 轮；不死生物免伤，意志未通过则恐慌 1 轮（绕过免疫）";
                    case "Radiant": return "无类型 d4（对不死/阳光脆弱为 d8），强韧未通过则 1 轮内视所有生物有 20% 隐蔽（绕过免疫）";
                    case "Searing": return "火焰伤害，使用 d8 替代 d6 作为伤害骰";
                    case "Shock": return "电击 d4 伤害（+1 SP），强韧未通过则晕眩 1 轮";
                    case "Shrapnel": return "挥砍 d4 伤害，附带 1/2 骰数流血伤害（最低 1，1 分钟），无视法术抗力/反魔";
                    case "Stone": return "钝击/穿刺/挥砍物理伤害，无视法术抗力/反魔";
                    case "Sweltering": return "火焰伤害，1d4 轮内获得 1/2 骰数火焰弱点";
                    case "Tenebrous": return "负能量伤害，1d4 轮内攻击检定 -2；不死生物免伤但改为恶心 1 轮（绕过免疫）";
                    default: return "";
                }
            }

            var primaryItems = new List<WorkbenchOptionItem>();
            foreach (var typeId in SphereDestruction.BlastTypes)
            {
                if (!SphereDestruction.HasBlastType(unit, typeId)) continue;
                int extra = SphereDestruction.GetBlastTypeExtraSpCost(typeId);
                primaryItems.Add(new WorkbenchOptionItem(typeId, SphereDestruction.BlastTypeLabel(typeId), BlastDesc(typeId), extra));
            }
            groups.Add(new WorkbenchChoiceGroup("BlastType1", "主轰击类型", false, "", primaryItems));

            bool hasAdmixture = SphereDestruction.AdmixtureTalent != null && unit != null && unit.HasFact(SphereDestruction.AdmixtureTalent);
            SphereDestructionAdmixtureFeats.AddChoiceGroups(unit, recipe, groups);
            string activeAdmixFeat = SphereDestructionAdmixtureFeats.GetActiveMode(unit, recipe);
            if (hasAdmixture && string.IsNullOrEmpty(activeAdmixFeat))
            {
                string t1 = recipe?.GetSelection("BlastType1", "Bludgeoning") ?? "Bludgeoning";
                var secItems = new List<WorkbenchOptionItem>();
                foreach (var typeId in SphereDestruction.BlastTypes)
                {
                    if (typeId == t1 || !SphereDestruction.HasBlastType(unit, typeId)) continue;
                    int extra = 1 + SphereDestruction.GetBlastTypeExtraSpCost(typeId);
                    secItems.Add(new WorkbenchOptionItem(typeId, SphereDestruction.BlastTypeLabel(typeId), "混合副类型（+1 SP，伤害各半、效果叠加）", extra));
                }
                groups.Add(new WorkbenchChoiceGroup("BlastType2", "混合轰击副类型 (+1 SP)", true, "无", secItems));
            }

            if (recipe?.TemplateKey == "EnergySatellite" && recipe.HasFlag("MultiSatellite"))
            {
                int maxSat = SphereDestruction.GetMaxSatellites(unit);
                for (int i = 2; i <= maxSat; i++)
                {
                    string k1 = SphereDestruction.GetSatelliteTypeKey(i, 1);
                    var satItems = new List<WorkbenchOptionItem>();
                    foreach (var typeId in SphereDestruction.BlastTypes)
                    {
                        if (!SphereDestruction.HasBlastType(unit, typeId)) continue;
                        int extra = SphereDestruction.GetBlastTypeExtraSpCost(typeId);
                        satItems.Add(new WorkbenchOptionItem(typeId, SphereDestruction.BlastTypeLabel(typeId), BlastDesc(typeId), extra));
                    }
                    groups.Add(new WorkbenchChoiceGroup(k1, $"卫星 #{i} 主轰击类型", false, "", satItems));

                    if (hasAdmixture)
                    {
                        string st1 = recipe.GetSelection(k1, recipe.GetSelection("BlastType1", "Bludgeoning"));
                        string k2 = SphereDestruction.GetSatelliteTypeKey(i, 2);
                        var satSecItems = new List<WorkbenchOptionItem>();
                        foreach (var typeId in SphereDestruction.BlastTypes)
                        {
                            if (typeId == st1 || !SphereDestruction.HasBlastType(unit, typeId)) continue;
                            int extra = 1 + SphereDestruction.GetBlastTypeExtraSpCost(typeId);
                            satSecItems.Add(new WorkbenchOptionItem(typeId, SphereDestruction.BlastTypeLabel(typeId), "混合副类型（+1 SP，伤害各半、效果叠加）", extra));
                        }
                        groups.Add(new WorkbenchChoiceGroup(k2, $"卫星 #{i} 混合副类型 (+1 SP)", true, "无", satSecItems));
                    }
                }
            }

            return groups;
        }

        public IReadOnlyList<WorkbenchOptionItem> GetToggleOptions(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var list = new List<WorkbenchOptionItem>();
            if (recipe?.TemplateKey == "EnergySatellite")
            {
                int maxSat = SphereDestruction.GetMaxSatellites(unit);
                if (maxSat > 1)
                {
                    list.Add(new WorkbenchOptionItem("MultiSatellite", $"整轮凝聚全部卫星（{maxSat} 颗，标准→整轮）",
                        $"施法时间提升 1 档至整轮动作，一次性凝聚 {maxSat} 颗能量卫星；每颗可分别选择轰击类型并支付各自额外 SP。", 0));
                }
                return list;
            }

            list.Add(new WorkbenchOptionItem("EnhanceDamage", "强化伤害 (+1 SP)", "将破坏轰击伤害提升至每施法者等级 1d6（至少 2d6）", 1));
            if (SphereDestruction.GatherEnergyTalent != null && unit != null && unit.HasFact(SphereDestruction.GatherEnergyTalent))
                list.Add(new WorkbenchOptionItem("GatherEnergy", "聚集能量 (-1 SP)", "施法动作升为整轮动作，本次魔力点消耗 -1（最低 0）", -1));
            if (SphereDestruction.ExplosiveOrbTalent != null && unit != null && unit.HasFact(SphereDestruction.ExplosiveOrbTalent) && recipe?.TemplateKey == "ExplosiveOrb")
                list.Add(new WorkbenchOptionItem("ExpandOrb", "扩展爆裂球体 (+1 SP)", "将爆炸半径提升至 10 尺 + 5 尺/CL", 1));
            if (SphereDestruction.PenetratingBlastTalent != null && unit != null && unit.HasFact(SphereDestruction.PenetratingBlastTalent))
                list.Add(new WorkbenchOptionItem("PenetratingEmpower", "强化贯穿轰击 (+1 SP)", "忽略 2×CL 点能量抗力，并将能量免疫视为 40 点能量抗力", 1));
            if (SphereDestruction.GuidedBlastTalent != null && unit != null && unit.HasFact(SphereDestruction.GuidedBlastTalent) && SphereDestruction.IsAttackRollShape(recipe?.TemplateKey))
                list.Add(new WorkbenchOptionItem("GuidedBlast", "引导轰击 (+1 SP)", "为破坏轰击的攻击检定提供 +20 环境加值", 1));
            if (recipe?.TemplateKey == "EnergySphere")
                list.Add(new WorkbenchOptionItem("EnergySphereExtendDuration", "延长能量法球持续时间 (+1 SP)", "无需维持专注，持续时间延长至每施法者等级 1 轮", 1));
            if (recipe?.TemplateKey == "Rebuff")
            {
                list.Add(new WorkbenchOptionItem("RebuffSwift", "迅捷斥退 (+1 SP)", "以迅捷动作发动斥退", 1));
                list.Add(new WorkbenchOptionItem("RebuffArea", "范围斥退 (+1 SP)", "将斥退护卫赋予自身周围 10 尺 + 5 尺/5 CL 内的所有盟友", 1));
            }
            if (recipe?.TemplateKey == "EnergyWall")
            {
                list.Add(new WorkbenchOptionItem("WallEnhanced", "强化长墙 (+1 SP)", "改为 50 尺长、5 尺宽的能量墙，无需专注，持续 1 轮/CL", 1));
                list.Add(new WorkbenchOptionItem("WallDome", "半球形能量罩 (+1 SP)", "改为半径 max(5, 5×floor(CL/2)) 尺的半球形能量罩（柱形近似），无需专注，持续 1 轮/CL", 1));
            }
            if (recipe?.TemplateKey == "BlastSalvo")
            {
                list.Add(new WorkbenchOptionItem("SalvoEmpower", "追加涌流 (+1 SP)", "将涌流数量提升至 3 + floor(CL/6) 道（每道至少分配 1 颗伤害骰）", 1));
                list.Add(new WorkbenchOptionItem("SalvoTouch", "近战接触涌流 (+0 SP)", "将复数轰击改为近战接触攻击（不发射远程射线）", 0));
            }
            SphereDestructionAdmixtureFeats.AddToggleOptions(unit, recipe, list);
            return list;
        }

        public int CalculateCost(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereDestruction.CalculateRecipeCost(unit, recipe, recipe?.TemplateKey);

        public bool IsFullRound(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return false;
            if (recipe.TemplateKey == "EnergySatellite")
                return recipe.HasFlag("MultiSatellite") && SphereDestruction.GetMaxSatellites(unit) > 1;
            return recipe.TemplateKey != "EnergyAura" && recipe.HasFlag("GatherEnergy")
                   && SphereDestruction.GatherEnergyTalent != null && unit != null && unit.HasFact(SphereDestruction.GatherEnergyTalent);
        }

        public string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            SphereDestruction.DescribeRecipe(unit, recipe);

        public string GetSlotHintText(UnitDescriptor unit, SphereAbilityRecipe recipe) =>
            "能力定制槽位（拖入或点击上方天赋填入；点击已填入槽位移除；默认远程接触 + 基础钝击）";

        public Sprite GetIcon(SphereAbilityRecipe recipe)
        {
            if (recipe?.TemplateKey == "EnergySatellite" && SphereDestruction.VengefulCometsIcon != null)
                return SphereDestruction.VengefulCometsIcon;
            return SphereDestruction.GetBlastIcon(recipe?.GetSelection("BlastType1", "Bludgeoning") ?? "Bludgeoning");
        }

        public Sprite GetOptionIcon(string category, string valueId)
        {
            if (category == "Group:BlastType1" || category == "Group:BlastType2"
                || (category != null && category.StartsWith("Group:Sat") && category.Contains("_Type")))
                return SphereDestruction.GetBlastIcon(valueId);
            return SphereDestructionAdmixtureFeats.GetOptionIcon(category, valueId);
        }

        public int GetCustomSlotCount(string templateKey) => SphereDestruction.CustomSlotsPerShape;

        public BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex) =>
            SphereDestruction.GetCustomSlotBlueprint(templateKey, slotIndex);

        public void ExecuteRecipe(SphereAbilityRecipe recipe, MechanicsContext context, TargetWrapper target)
        {
            if (recipe?.TemplateKey == "EnergySphere")
            {
                var caster = context?.MaybeCaster;
                if (caster != null)
                {
                    var spawnPos = target.IsUnit ? target.Unit.Position : target.Point;
                    SphereDestruction.CreateEnergySphere(context, caster, spawnPos, recipe);
                }
                return;
            }
            if (recipe?.TemplateKey == "EnergyBeam")
            {
                var caster = context?.MaybeCaster;
                if (caster != null)
                {
                    var endPos = target.IsUnit ? target.Unit.Position : target.Point;
                    SphereDestruction.CreateEnergyBeam(context, caster, endPos, recipe);
                }
                return;
            }
            if (recipe?.TemplateKey == "Rebuff")
            {
                SphereDestruction.ExecuteRebuff(context, context?.MaybeCaster, target?.Unit, recipe);
                return;
            }
            if (recipe?.TemplateKey == "EnergyLeap")
            {
                var caster = context?.MaybeCaster;
                if (caster != null)
                {
                    var endPos = target.IsUnit ? target.Unit.Position : target.Point;
                    SphereDestruction.ExecuteEnergyLeap(context, caster, endPos, recipe);
                }
                return;
            }
            if (recipe?.TemplateKey == "EnergyWall")
            {
                var caster = context?.MaybeCaster;
                if (caster != null)
                {
                    var wallPos = target.IsUnit ? target.Unit.Position : target.Point;
                    SphereDestruction.ExecuteEnergyWall(context, caster, wallPos, recipe);
                }
                return;
            }
            bool isAoE = recipe?.TemplateKey == "ExplosiveOrb" || recipe?.TemplateKey == "SculptCone" || recipe?.TemplateKey == "SculptLine";
            ContextActionDestructiveBlast.ExecuteBlast(context, context?.MaybeCaster, target?.Unit, recipe, isAoE);
        }
    }
}
