// Protection Sphere (守护魔域) — Aegis-focused implementation (Abjuration school):
// - Base ability: Aegis (接触, 标准动作, 1 SP, 1 小时/CL; 非自愿意志豁免无效; 受法抗影响)
// - Base aegis: Deflection (+1 偏斜 AC, +1/5CL)
// - Talents: Distant Protection (ranks 3: Close/Medium/Long), Instant Guard (swift, 1 round), Mass Aegis (+1 SP, allies in range, 10 min/CL)
// - Aegis Talents: Ablating, Armored Magic (Armor/Shield), Breathless, Deathless, Energy Resistance (Acid/Cold/Elec/Fire/Sonic)
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Spells;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.ResourceLinks;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.Mechanics.Components;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereProtection
    {
        internal const string ModuleName = "Spheres of Power: Protection Sphere";
        internal const int CustomSlotsCount = 4;

        // Aegis effect IDs (used as TemplateKey for simplicity & distinct spellbook slots)
        internal const string TemplateDeflection = "AegisDeflection";
        internal const string TemplateAblating = "AegisAblating";
        internal const string TemplateArmoredArmor = "AegisArmoredArmor";
        internal const string TemplateArmoredShield = "AegisArmoredShield";
        internal const string TemplateBreathless = "AegisBreathless";
        internal const string TemplateDeathless = "AegisDeathless";
        internal const string TemplateResistEnergy = "AegisResistEnergy";

        internal static readonly string[] AllTemplates =
        {
            TemplateDeflection,
            TemplateAblating,
            TemplateArmoredArmor,
            TemplateArmoredShield,
            TemplateBreathless,
            TemplateDeathless,
            TemplateResistEnergy
        };

        // Energy types for Energy Resistance (aegis)
        internal const string EnergyAcid = "Acid";
        internal const string EnergyCold = "Cold";
        internal const string EnergyElectricity = "Electricity";
        internal const string EnergyFire = "Fire";
        internal const string EnergySonic = "Sonic";

        internal static readonly string[] AllEnergyTypes =
        {
            EnergyAcid, EnergyCold, EnergyElectricity, EnergyFire, EnergySonic
        };

        // Verified native donor spell/buff GUIDs (from blueprints.zip)
        internal const string ShieldOfFaithId = "183d5bb91dea3a1489a6db6c9cb64445";
        internal const string ShieldOfFaithFxId = "6bebb42fd1a2ab9499d19f7a1dce3359";
        internal const string BlurId = "14ec7a4e52e90fa47a4c8d63c69fd5c1";
        internal const string BlurBuffId = "dd3ad347240624d46a11a092b4dd4674";
        internal const string BlurBuffFxId = "ea8ddc3e798aa25458e2c8a15e484c68";
        internal const string MageArmorId = "9e1ad5d6f87d19e4d8883d63a6e35568";
        internal const string MageArmorFxId = "f447e243ab2c1da4c851c019c3196526";
        internal const string MageShieldId = "ef768022b0785eb43a18969903c537c4";
        internal const string MageShieldFxId = "d74f2108085429d4aa15a8cc374745ef";
        internal const string LifeBubbleId = "265582bc494c4b12b5860b508a2f89a2";
        internal const string LifeBubbleBuffId = "4aa87d3319124a2daf74d80ca5d4595e";
        internal const string DeathWardId = "0413915f355a38146bc6ad40cdf27b3f";
        internal const string DeathWardFxId = "cbfe312cb8e63e240a859efaad8e467c";
        internal const string ResistEnergyId = "21ffef7791ce73f468b6fca4d9371e8b";
        internal const string ResistEnergyFxId = "e23fec8d2024a8c48a8b4a57693e31a7";

        // Features
        internal static BlueprintFeature BaseFeature { get; private set; }
        internal static BlueprintFeature DistantProtectionTalent { get; private set; }
        internal static BlueprintFeature InstantGuardTalent { get; private set; }
        internal static BlueprintFeature MassAegisTalent { get; private set; }
        internal static BlueprintFeature AblatingTalent { get; private set; }
        internal static BlueprintFeature ArmoredMagicTalent { get; private set; }
        internal static BlueprintFeature BreathlessTalent { get; private set; }
        internal static BlueprintFeature DeathlessTalent { get; private set; }
        internal static BlueprintFeature EnergyResistanceTalent { get; private set; }

        // Abilities
        internal static BlueprintAbility AegisParent { get; private set; }
        internal static BlueprintAbility VariantDeflection { get; private set; }
        internal static BlueprintAbility VariantAblating { get; private set; }
        internal static BlueprintAbility VariantArmoredArmor { get; private set; }
        internal static BlueprintAbility VariantArmoredShield { get; private set; }
        internal static BlueprintAbility VariantBreathless { get; private set; }
        internal static BlueprintAbility VariantDeathless { get; private set; }
        internal static BlueprintAbility VariantResistEnergy { get; private set; }

        // Custom spellbook slots per template
        private static readonly Dictionary<string, BlueprintAbility[]> CustomSlots = new Dictionary<string, BlueprintAbility[]>();

        // Distinct Buffs per aegis effect (so different effects from the same talent stack naturally)
        internal static BlueprintBuff DeflectionBuff { get; private set; }
        internal static BlueprintBuff AblatingBuff { get; private set; }
        internal static BlueprintBuff ArmoredArmorBuff { get; private set; }
        internal static BlueprintBuff ArmoredShieldBuff { get; private set; }
        internal static BlueprintBuff BreathlessBuff { get; private set; }
        internal static BlueprintBuff DeathlessBuff { get; private set; }
        internal static readonly Dictionary<string, BlueprintBuff> EnergyResistBuffs = new Dictionary<string, BlueprintBuff>();

        // Icons
        internal static Sprite iconDeflection;
        internal static Sprite iconAblating;
        internal static Sprite iconArmoredArmor;
        internal static Sprite iconArmoredShield;
        internal static Sprite iconBreathless;
        internal static Sprite iconDeathless;
        internal static Sprite iconResistEnergy;

        private const string BaseDesc =
            "你是保卫之力的使用者。\n" +
            "当你获得守护魔域时，你获得「护符（偏转）」。\n" +
            "以一个标准动作并消耗 1 点魔力点，你可以接触一名生物并为其施加一道护符，持续每施法者等级 1 小时。非自愿目标可以进行意志豁免以抵抗获得护符，护符受法术抗力影响。\n" +
            "同一天赋的多个护符只要提供不同效果，便可同时施加在同一生物身上（例如「装甲魔法」可同时提供盔甲与盾牌加值，「能量抗力」可同时提供多种能量类型抗力）。\n" +
            "守护魔域视作防护系法术。可在魔域工作台（法术书界面按钮或 P 键）中组合迅捷护卫、群体护符与能量类型等选项，并登录至法术书（0~10 环）。";

        internal static void Register(BlueprintsCache cache)
        {
            SphereWorkbenchRegistry.RegisterProvider(new ProtectionWorkbenchProvider());

            // Cache-hit reload branch
            if (cache.Load(Id("ProtectionSphereFeature")) is BlueprintFeature existingBase)
            {
                BaseFeature = existingBase;
                DistantProtectionTalent = cache.Load(Id("ProtectionTalentDistant")) as BlueprintFeature;
                InstantGuardTalent = cache.Load(Id("ProtectionTalentInstantGuard")) as BlueprintFeature;
                MassAegisTalent = cache.Load(Id("ProtectionTalentMassAegis")) as BlueprintFeature;
                AblatingTalent = cache.Load(Id("ProtectionTalentAblating")) as BlueprintFeature;
                ArmoredMagicTalent = cache.Load(Id("ProtectionTalentArmoredMagic")) as BlueprintFeature;
                BreathlessTalent = cache.Load(Id("ProtectionTalentBreathless")) as BlueprintFeature;
                DeathlessTalent = cache.Load(Id("ProtectionTalentDeathless")) as BlueprintFeature;
                EnergyResistanceTalent = cache.Load(Id("ProtectionTalentEnergyResistance")) as BlueprintFeature;

                AegisParent = cache.Load(Id("ProtectionAegisParentAbility")) as BlueprintAbility;
                VariantDeflection = cache.Load(Id("ProtectionVariantDeflection")) as BlueprintAbility;
                VariantAblating = cache.Load(Id("ProtectionVariantAblating")) as BlueprintAbility;
                VariantArmoredArmor = cache.Load(Id("ProtectionVariantArmoredArmor")) as BlueprintAbility;
                VariantArmoredShield = cache.Load(Id("ProtectionVariantArmoredShield")) as BlueprintAbility;
                VariantBreathless = cache.Load(Id("ProtectionVariantBreathless")) as BlueprintAbility;
                VariantDeathless = cache.Load(Id("ProtectionVariantDeathless")) as BlueprintAbility;
                VariantResistEnergy = cache.Load(Id("ProtectionVariantResistEnergy")) as BlueprintAbility;

                DeflectionBuff = cache.Load(Id("ProtectionAegisDeflectionBuff")) as BlueprintBuff;
                AblatingBuff = cache.Load(Id("ProtectionAegisAblatingBuff")) as BlueprintBuff;
                ArmoredArmorBuff = cache.Load(Id("ProtectionAegisArmoredArmorBuff")) as BlueprintBuff;
                ArmoredShieldBuff = cache.Load(Id("ProtectionAegisArmoredShieldBuff")) as BlueprintBuff;
                BreathlessBuff = cache.Load(Id("ProtectionAegisBreathlessBuff")) as BlueprintBuff;
                DeathlessBuff = cache.Load(Id("ProtectionAegisDeathlessBuff")) as BlueprintBuff;

                EnergyResistBuffs.Clear();
                foreach (var e in AllEnergyTypes)
                {
                    if (cache.Load(Id($"ProtectionAegisResist_{e}_Buff")) is BlueprintBuff b)
                        EnergyResistBuffs[e] = b;
                }

                CustomSlots.Clear();
                foreach (var tk in AllTemplates)
                {
                    var arr = new BlueprintAbility[CustomSlotsCount];
                    for (int i = 0; i < CustomSlotsCount; i++)
                        arr[i] = cache.Load(Id($"ProtectionCustomSlot_{tk}_{i}")) as BlueprintAbility;
                    CustomSlots[tk] = arr;
                }

                LoadNativeDonors(cache);
                EnsureTalentEntriesRegistered();
                SpheresCore.SyncTalentSelections();
                return;
            }

            var f = new PsychicAssets(cache);
            LoadNativeDonors(cache);

            // 1. Buffs
            DeflectionBuff = MakeAegisBuff(f, "ProtectionAegisDeflectionBuff", "护符：偏转",
                "目标的防御等级（AC）获得 +1 偏斜加值，每 5 个施法者等级再 +1。",
                iconDeflection, null, TemplateDeflection);

            AblatingBuff = MakeAegisBuff(f, "ProtectionAegisAblatingBuff", "护符：侵蚀",
                "目标获得 20% + 每 3 个施法者等级 5%（上限 50%）的攻击失手率。每次因本护符失手率导致攻击未命中时降低 5%；降至 0% 以下时护符结束。",
                iconAblating, BlurBuffFxId, TemplateAblating);

            ArmoredArmorBuff = MakeAegisBuff(f, "ProtectionAegisArmoredArmorBuff", "护符：装甲魔法（盔甲）",
                "目标获得 +3 盔甲加值（每 5 个施法者等级再 +1）的 AC，不与其他盔甲加值叠加，但对虚体生物的攻击同样有效。",
                iconArmoredArmor, MageArmorFxId, TemplateArmoredArmor);

            ArmoredShieldBuff = MakeAegisBuff(f, "ProtectionAegisArmoredShieldBuff", "护符：装甲魔法（盾牌）",
                "目标获得 +1 盾牌加值（每 5 个施法者等级再 +1）的 AC，不与其他盾牌加值叠加，但对虚体生物的攻击同样有效。",
                iconArmoredShield, MageShieldFxId, TemplateArmoredShield);

            BreathlessBuff = MakeAegisBuff(f, "ProtectionAegisBreathlessBuff", "护符：屏息",
                "目标对抗毒药与疾病的豁免检定获得 +4 士气加值，并如同受到维生气泡保护般免疫需要呼吸的效果（如吸入式毒气）。",
                iconBreathless, null, TemplateBreathless);
            // Copy LifeBubbleBuff immunity components directly so behavior matches vanilla Life Bubble
            var lifeBubbleBuff = cache.Load(BlueprintGuid.Parse(LifeBubbleBuffId)) as BlueprintBuff;
            if (lifeBubbleBuff?.ComponentsArray != null)
            {
                var copied = lifeBubbleBuff.ComponentsArray
                    .Where(c => c != null)
                    .Select(CopyData)
                    .ToArray();
                BreathlessBuff.ComponentsArray = BreathlessBuff.ComponentsArray.Concat(copied).ToArray();
            }

            DeathlessBuff = MakeAegisBuff(f, "ProtectionAegisDeathlessBuff", "护符：防死",
                "目标对抗死灵法术、死亡效果、引导负能量及有害治疗/正能量效果时，豁免检定获得 +4 士气加值；若这些效果原本不允许豁免，目标仍可进行一次意志豁免以使其无效。",
                iconDeathless, DeathWardFxId, TemplateDeathless);

            EnergyResistBuffs.Clear();
            foreach (var e in AllEnergyTypes)
            {
                var b = MakeAegisBuff(f, $"ProtectionAegisResist_{e}_Buff", $"护符：能量抗力（{EnergyLabel(e)}）",
                    $"目标获得对{EnergyLabel(e)}伤害的 10 + 施法者等级点能量抗力。",
                    iconResistEnergy, ResistEnergyFxId, TemplateResistEnergy, e);
                EnergyResistBuffs[e] = b;
            }

            // 2. Base sphere feature
            BaseFeature = f.Feature("ProtectionSphereFeature", "守护魔域", BaseDesc,
                new ProtectionBaseSpellSyncComponent { name = "ProtectionBaseSpellSync" });
            BaseFeature.IsClassFeature = true;
            BaseFeature.Groups = new[] { FeatureGroup.Feat };
            if (iconDeflection != null) Set(BaseFeature, "m_Icon", iconDeflection);

            var reqBase = new PrerequisiteFeature { name = "ReqProtectionSphere", Group = Prerequisite.GroupType.All };
            Set(reqBase, "m_Feature", Ref<BlueprintFeatureReference>(BaseFeature));

            // 3. Talents
            DistantProtectionTalent = MakeTalent(f, "ProtectionTalentDistant", "增距守护",
                "赋予护符时，你可以将其施加给近距内的任意目标。你可以多次选择此天赋，每次选择都会将距离提高一档（近距→中距→远距）。",
                reqBase, iconDeflection);
            DistantProtectionTalent.Ranks = 3;

            InstantGuardTalent = MakeTalent(f, "ProtectionTalentInstantGuard", "迅捷护卫",
                "你可以以一个迅捷动作（而非标准动作）将护符施加给范围内的目标。以此方式使用时，该护符效果的持续时间缩短为 1 轮。你可以在施加该护符的同一动作内，直接解散它以驱动一项救援天赋。",
                reqBase, iconDeflection);

            MassAegisTalent = MakeTalent(f, "ProtectionTalentMassAegis", "群体护符（群体）",
                "使用护符时，你可以额外消耗 1 点魔力点，同时将同一道护符施加给自身周围射程范围内的所有盟友。使用群体护符时，每道护符的持续时间缩短为每施法者等级 10 分钟。",
                reqBase, iconDeflection);

            AblatingTalent = MakeTalent(f, "ProtectionTalentAblating", "侵蚀（护符）",
                "解锁「护符：侵蚀」：创造时失手率为 20% + 每 3 个施法者等级 5%（上限 50%）。每当因本护符失手率导致攻击未命中时降低 5%；降至 0% 以下时护符结束。若同时拥有其他来源失手率，仅取最高者生效，且仅在本护符失手率更高时才会降低。",
                reqBase, iconAblating);

            ArmoredMagicTalent = MakeTalent(f, "ProtectionTalentArmoredMagic", "装甲魔法（护符）",
                "解锁「护符：装甲魔法（盔甲）」与「护符：装甲魔法（盾牌）」：赋予 +3 盔甲加值或 +1 盾牌加值的 AC（每 5 个施法者等级再 +1）。不与其他盔甲/盾牌加值叠加，但对虚体生物的攻击同样有效。可分别施加并同时生效。",
                reqBase, iconArmoredArmor);

            BreathlessTalent = MakeTalent(f, "ProtectionTalentBreathless", "屏息（护符）",
                "解锁「护符：屏息」：目标对抗毒药与疾病的豁免检定获得 +4 士气加值，并如同维生气泡般免疫需要呼吸的效果（如吸入式毒气），能够承受极端压强并在无空气环境下存活（不免疫无需呼吸的云雾或气体攻击）。",
                reqBase, iconBreathless);

            DeathlessTalent = MakeTalent(f, "ProtectionTalentDeathless", "防死（护符）",
                "解锁「护符：防死」：目标对抗所有死灵法术、死亡效果、引导负能量及其他魔法即死效果，以及源于治疗法术、引导正能量与其他魔法治疗效果的有害效果时，豁免检定获得 +4 士气加值。若上述效果原本不允许豁免，目标仍可进行一次意志豁免以使其无效。",
                reqBase, iconDeathless);

            EnergyResistanceTalent = MakeTalent(f, "ProtectionTalentEnergyResistance", "能量抗力（护符）",
                "解锁「护符：能量抗力」：赋予目标对酸蚀、寒冷、电击、火焰或音波之一的 10 + 施法者等级点能量抗力。不同能量类型的护符可同时叠加。",
                reqBase, iconResistEnergy);

            // 4. Parent ability & variants
            var variantsComp = new AbilityVariants { name = "ProtectionAegisVariants" };
            AegisParent = f.Ability("ProtectionAegisParentAbility", "护符", BaseDesc,
                AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Touch,
                variantsComp,
                new SpellComponent { name = "ProtectionParentSpellSchool", School = SpellSchool.Abjuration },
                new SphereAbilityComponent { name = "ProtectionParentSphereComp", SphereId = SphereIds.Protection });
            AegisParent.CanTargetSelf = true;
            AegisParent.CanTargetFriends = true;
            AegisParent.CanTargetEnemies = true;
            AegisParent.CanTargetPoint = false;
            AegisParent.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            AegisParent.EffectOnEnemy = AbilityEffectOnUnit.None;
            AegisParent.SpellResistance = true;
            AegisParent.AvailableMetamagic = SphereDestruction.SphereAvailableMetamagic;
            if (iconDeflection != null) Set(AegisParent, "m_Icon", iconDeflection);

            VariantDeflection = MakeAegisVariant(f, "ProtectionVariantDeflection", "护符：偏转",
                "以标准动作消耗 1 点魔力点，令目标在防御等级（AC）上获得 +1 偏斜加值（每 5 个施法者等级再 +1），持续 1 小时/CL。",
                iconDeflection, TemplateDeflection, isCustomSlot: false, slotIndex: -1, requiredFeature: null);
            VariantAblating = MakeAegisVariant(f, "ProtectionVariantAblating", "护符：侵蚀",
                "以标准动作消耗 1 点魔力点，赋予目标 20% + 每 3 个施法者等级 5%（上限 50%）的攻击失手率；每次因本护符导致攻击未命中时失手率降低 5%，降至 0% 以下时结束（需「侵蚀」天赋）。",
                iconAblating, TemplateAblating, isCustomSlot: false, slotIndex: -1, requiredFeature: AblatingTalent);
            VariantArmoredArmor = MakeAegisVariant(f, "ProtectionVariantArmoredArmor", "护符：装甲魔法（盔甲）",
                "以标准动作消耗 1 点魔力点，赋予目标 +3 盔甲加值（每 5 个施法者等级再 +1）的 AC，对虚体攻击有效（需「装甲魔法」天赋）。",
                iconArmoredArmor, TemplateArmoredArmor, isCustomSlot: false, slotIndex: -1, requiredFeature: ArmoredMagicTalent);
            VariantArmoredShield = MakeAegisVariant(f, "ProtectionVariantArmoredShield", "护符：装甲魔法（盾牌）",
                "以标准动作消耗 1 点魔力点，赋予目标 +1 盾牌加值（每 5 个施法者等级再 +1）的 AC，对虚体攻击有效（需「装甲魔法」天赋）。",
                iconArmoredShield, TemplateArmoredShield, isCustomSlot: false, slotIndex: -1, requiredFeature: ArmoredMagicTalent);
            VariantBreathless = MakeAegisVariant(f, "ProtectionVariantBreathless", "护符：屏息",
                "以标准动作消耗 1 点魔力点，目标对抗毒药与疾病豁免获得 +4 士气加值，并如同维生气泡般免疫需呼吸的效果（需「屏息」天赋）。",
                iconBreathless, TemplateBreathless, isCustomSlot: false, slotIndex: -1, requiredFeature: BreathlessTalent);
            VariantDeathless = MakeAegisVariant(f, "ProtectionVariantDeathless", "护符：防死",
                "以标准动作消耗 1 点魔力点，目标对抗死灵法术、死亡效果、引导负能量及有害治疗/正能量效果获得 +4 士气加值，且对无豁免效果获得一次意志豁免（需「防死」天赋）。",
                iconDeathless, TemplateDeathless, isCustomSlot: false, slotIndex: -1, requiredFeature: DeathlessTalent);
            VariantResistEnergy = MakeAegisVariant(f, "ProtectionVariantResistEnergy", "护符：能量抗力",
                "以标准动作消耗 1 点魔力点，赋予目标对选定能量类型（默认火焰，可在工作台切换）10 + 施法者等级点的能量抗力（需「能量抗力」天赋）。",
                iconResistEnergy, TemplateResistEnergy, isCustomSlot: false, slotIndex: -1, requiredFeature: EnergyResistanceTalent);

            var allVariants = new[]
            {
                VariantDeflection,
                VariantAblating,
                VariantArmoredArmor,
                VariantArmoredShield,
                VariantBreathless,
                VariantDeathless,
                VariantResistEnergy
            };
            Set(variantsComp, "m_Variants", allVariants.Select(Ref<BlueprintAbilityReference>).ToArray());
            foreach (var v in allVariants)
                Set(v, "m_Parent", Ref<BlueprintAbilityReference>(AegisParent));

            // 5. Custom spellbook slots
            CustomSlots.Clear();
            foreach (var tk in AllTemplates)
            {
                var arr = new BlueprintAbility[CustomSlotsCount];
                var icon = GetTemplateIcon(tk);
                for (int i = 0; i < CustomSlotsCount; i++)
                {
                    arr[i] = MakeAegisVariant(f, $"ProtectionCustomSlot_{tk}_{i}",
                        $"自定义护符 ({TemplateLabel(tk)} #{i + 1})", BaseDesc, icon, tk, isCustomSlot: true, slotIndex: i, requiredFeature: null);
                }
                CustomSlots[tk] = arr;
            }

            foreach (var bp in f.Assets.Values)
                PsychicRepairComponents.UniqueNames(bp);
            f.Enable();
            foreach (var bp in f.Assets.Values)
                if (cache.Load(bp.AssetGuid) == null)
                    cache.AddCachedBlueprint(bp.AssetGuid, bp);

            EnsureTalentEntriesRegistered();
            SpheresCore.SyncTalentSelections();
        }

        private static void LoadNativeDonors(BlueprintsCache cache)
        {
            if (cache == null) return;
            iconDeflection = (cache.Load(BlueprintGuid.Parse(ShieldOfFaithId)) as BlueprintUnitFact)?.Icon;
            iconAblating = (cache.Load(BlueprintGuid.Parse(BlurId)) as BlueprintUnitFact)?.Icon ?? iconDeflection;
            iconArmoredArmor = (cache.Load(BlueprintGuid.Parse(MageArmorId)) as BlueprintUnitFact)?.Icon ?? iconDeflection;
            iconArmoredShield = (cache.Load(BlueprintGuid.Parse(MageShieldId)) as BlueprintUnitFact)?.Icon ?? iconDeflection;
            iconBreathless = (cache.Load(BlueprintGuid.Parse(LifeBubbleId)) as BlueprintUnitFact)?.Icon ?? iconDeflection;
            iconDeathless = (cache.Load(BlueprintGuid.Parse(DeathWardId)) as BlueprintUnitFact)?.Icon ?? iconDeflection;
            iconResistEnergy = (cache.Load(BlueprintGuid.Parse(ResistEnergyId)) as BlueprintUnitFact)?.Icon ?? iconDeflection;
        }

        private static BlueprintBuff MakeAegisBuff(
            PsychicAssets f,
            string token,
            string name,
            string desc,
            Sprite icon,
            string fxAssetId,
            string templateKey,
            string energyType = null)
        {
            var buff = f.Buff(token, name, desc,
                new SphereAegisBuffComponent
                {
                    name = token + "Comp",
                    TemplateKey = templateKey,
                    EnergyType = energyType ?? ""
                });
            buff.Stacking = StackingType.Replace;
            if (icon != null) Set(buff, "m_Icon", icon);
            if (!string.IsNullOrEmpty(fxAssetId))
                buff.FxOnStart = new PrefabLink { AssetId = fxAssetId };
            return buff;
        }

        private static BlueprintFeature MakeTalent(PsychicAssets f, string token, string name, string desc, Prerequisite req, Sprite icon)
        {
            var feat = f.Feature(token, name, desc, CopyData(req));
            feat.IsClassFeature = true;
            feat.Groups = new[] { FeatureGroup.Feat };
            if (icon != null) Set(feat, "m_Icon", icon);
            return feat;
        }

        private static BlueprintAbility MakeAegisVariant(
            PsychicAssets f,
            string token,
            string name,
            string desc,
            Sprite icon,
            string templateKey,
            bool isCustomSlot,
            int slotIndex,
            BlueprintFeature requiredFeature)
        {
            var resLogic = new SpheresProtectionResourceLogic { name = token + "ResLogic", FallbackTemplateKey = templateKey };
            Set(resLogic, "m_RequiredResource", Ref<BlueprintAbilityResourceReference>(SpheresCore.SpellPoolResource));
            Set(resLogic, "m_IsSpendResource", true);

            var comps = new List<BlueprintComponent>
            {
                new SpellComponent { name = token + "SpellSchool", School = SpellSchool.Abjuration },
                new SphereAbilityComponent
                {
                    name = token + "SphereComp",
                    SphereId = SphereIds.Protection,
                    IsDestructiveBlast = false,
                    IsCustomRegisteredSlot = isCustomSlot,
                    SlotShapeId = templateKey,
                    SlotIndex = slotIndex
                },
                resLogic,
                Run(new ContextActionSphereProtect { name = token + "Action", FallbackTemplateKey = templateKey })
            };
            if (requiredFeature != null)
            {
                comps.Add(new ProtectionOptionVisibility
                {
                    name = token + "Visibility",
                    RequiredFeature = Ref<BlueprintFeatureReference>(requiredFeature)
                });
            }

            var ab = f.Ability(token, name, desc, AbilityType.Spell, UnitCommand.CommandType.Standard, AbilityRange.Touch, comps.ToArray());
            ab.CanTargetSelf = true;
            ab.CanTargetFriends = true;
            ab.CanTargetEnemies = true;
            ab.CanTargetPoint = false;
            ab.EffectOnAlly = AbilityEffectOnUnit.Helpful;
            ab.EffectOnEnemy = AbilityEffectOnUnit.None;
            ab.SpellResistance = true;
            ab.AvailableMetamagic = SphereDestruction.SphereAvailableMetamagic;
            if (icon != null) Set(ab, "m_Icon", icon);
            return ab;
        }

        private static void EnsureTalentEntriesRegistered()
        {
            bool HasBase(UnitDescriptor u) => u != null && BaseFeature != null && u.HasFact(BaseFeature);
            void Add(string token, string name, string desc, Func<BlueprintFeature> get, Func<UnitDescriptor, bool> req)
                => SphereTalentRegistry.Register(new SphereTalentEntry(token, SphereIds.Protection, name, desc, get, req));

            Add("ProtectionSphereFeature", "守护魔域（基础）",
                "解锁守护魔域与「护符：偏转」（1 SP，1 小时/CL，+1 偏斜 AC，每 5 CL 再 +1）。", () => BaseFeature, u => u != null && !HasBase(u));
            Add("ProtectionTalentDistant", "增距守护（可学 3 次）",
                "将护符施放距离提升至近距；每次再次选择提升一档（近距→中距→远距）。", () => DistantProtectionTalent, HasBase);
            Add("ProtectionTalentInstantGuard", "迅捷护卫",
                "可以迅捷动作施加护符，持续时间缩短为 1 轮。", () => InstantGuardTalent, HasBase);
            Add("ProtectionTalentMassAegis", "群体护符（群体）",
                "额外消耗 1 SP，同时对自身周围射程范围内的所有盟友施加同一道护符，持续时间缩短为 10 分钟/CL。", () => MassAegisTalent, HasBase);
            Add("ProtectionTalentAblating", "侵蚀（护符）",
                "解锁「护符：侵蚀」：初始 20%+5%/3CL（上限 50%）失手率，每次因本护符失手降低 5%。", () => AblatingTalent, HasBase);
            Add("ProtectionTalentArmoredMagic", "装甲魔法（护符）",
                "解锁「护符：装甲魔法」（+3+CL/5 盔甲加值或 +1+CL/5 盾牌加值，对虚体攻击有效）。", () => ArmoredMagicTalent, HasBase);
            Add("ProtectionTalentBreathless", "屏息（护符）",
                "解锁「护符：屏息」：毒病豁免 +4 士气加值，并如同维生气泡般免疫需呼吸的效果。", () => BreathlessTalent, HasBase);
            Add("ProtectionTalentDeathless", "防死（护符）",
                "解锁「护符：防死」：死灵/死亡/负能量/有害治疗豁免 +4 士气加值，且对无豁免效果获得一次意志豁免。", () => DeathlessTalent, HasBase);
            Add("ProtectionTalentEnergyResistance", "能量抗力（护符）",
                "解锁「护符：能量抗力」：赋予酸/冷/电/火/音之一 10+CL 点能量抗力。", () => EnergyResistanceTalent, HasBase);
        }

        internal static BlueprintAbility GetCustomSlotBlueprint(string templateKey, int slotIndex)
        {
            if (string.IsNullOrEmpty(templateKey) || slotIndex < 0 || slotIndex >= CustomSlotsCount) return null;
            return CustomSlots.TryGetValue(templateKey, out var arr) ? arr[slotIndex] : null;
        }
    }
}
