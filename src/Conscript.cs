// Spheres of Might: Conscript (应召者) base class & initial 8 combat specializations reusing native WotR capabilities.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Prerequisites;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Blueprints.Root;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using Kingmaker.UnitLogic.FactLogic;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class Conscript
    {
        internal const string ModuleName = "Spheres of Might: Conscript";

        private const string RootId = "2d77316c72b9ed44f888ceefc2a131f6";
        private const string FighterClassId = "48ac8db94d5de7645906c7d0ad3bcfbd";
        private const string RangerClassId = "cda0615668a6df14eb36ba19ee881af6";

        private const string SimpleWeaponProficiencyId = "e70ecf1ed95ca2f40b754f1adb22bbdd";
        private const string MartialWeaponProficiencyId = "203992ef5b35c864390b4e4a1e200629";
        private const string LightArmorProficiencyId = "6d3728d4e9c9898458fe5e9532951132";
        private const string LightBardingProficiencyId = "c62ba548b1a34b94b9802925b35737c2";
        private const string MediumArmorProficiencyId = "46f4fb320f35704488ba3d513397789d";
        private const string HeavyArmorProficiencyId = "1b0f68188dcc435429fb87a022239681";
        private const string BucklerProficiencyId = "7c28228ce4eed1543a6b670fd2a88e72";
        private const string ShieldsProficiencyId = "cb8686e7357a68c42bdd9d4e65334633";
        private const string TowerShieldProficiencyId = "6105f450bb2acbd458d277e71e19d835";

        private const string ArmorTrainingId = "3c380607706f209499d951b29d3c44f3";
        private const string WeaponTrainingSelectionId = "b8cecf4e5e464ad41b79d5b42b76b399";
        private const string WeaponTrainingRankUpSelectionId = "5f3cc7b9a46b880448275763fe70c0b0";
        private const string TeamworkFeatSelectionId = "d87e2f6a9278ac04caeb0f93eff95fcb";
        private const string SoloTacticsId = "5602845cd22683840a6f28ec46331051";
        private const string FavoriteEnemySelectionId = "16cc2c937ea8d714193017780e7d4fc6";
        private const string FavoriteEnemyRankUpId = "c1be13839472aad46b152cf10cf46179";
        private const string FavoriteTerrainSelectionId = "a6ea422d7308c0d428a541562faedefd";
        private const string FavoriteTerrainRankUpId = "c4de22ecac494c91b3d2f077ec162bbd";
        private const string AnimalCompanionSelectionDruidId = "571f8434d98560c43935e132df65fe76";
        private const string AnimalCompanionRankId = "1670990255e4fe948a863bafd5dbda5d";
        private const string SneakAttackId = "9b9eac6709e1c084cb18c3a366e0ec87";
        private const string FighterFeatSelectionId = "41c8486641f7d6d4283ca9dae4147a9f";

        private const string ClassDescription =
            "“你知道他们在说什么，在你手中的长矛……就是一支长矛而已。明白了吧？”\n" +
            "应召者（Conscript）不会自己去选择战斗的生活，他们被命运和环境推动。无论如何走上战场，能够活下来的应召者都有相似的原因：他们拥有天生的战斗才能，或找到了活下去的方法。\n" +
            "• {g|Encyclopedia:Hit_Dice}生命骰{/g}：d10\n" +
            "• {g|Encyclopedia:BAB}基础攻击加值{/g}：全额（高）\n" +
            "• 豁免：高强韧与反射，低意志\n" +
            "• 每级技能点：4 + 智力调整值\n" +
            "• 武器和护甲擅长：简易武器、轻甲、小圆盾\n" +
            "• 武域训练：高级域武者（每级 1 项武域天赋），并在 1 级从魅力、智力、感知中选择域武者调整值（PM）。\n" +
            "• 奖励天赋：1 级及此后每 2 级额外获得 1 项武域天赋。\n" +
            "• 奖励专长：1 级、2 级及此后每 2 级获得 1 项奖励专长（可选取战斗专长、团队专长或额外武域天赋），可用于兑换至多 5 点「战斗特化」。";

        private const string ClassShortDescription =
            "高级域武者（全 BAB、高强韧与反射），拥有最多武域天赋与可定制「战斗特化」的纯粹武域战士。";

        // Native-style descriptions for the 8 implemented combat specializations
        private const string ArmorTrainingDesc =
            "消耗特化点：1\n" +
            "从 3 级开始，应召者学会在穿戴护甲时更加灵活，如同战士的同名职业特性：穿戴护甲时，防具检定减值降低 1（最低为 0），且护甲允许的最大{g|Encyclopedia:Dexterity}敏捷{/g}{g|Encyclopedia:Bonus}加值{/g}提高 1。\n" +
            "在 6 级及此后每 4 级（10、14 和 18 级）时，这两项加值各提高 +1，最高可使防具检定减值降低 5、最大敏捷加值提高 +5。\n" +
            "此外，他在穿戴中甲时仍可以以正常速度移动；在 8 级时，穿戴重甲时也可以以正常速度移动。";

        private const string WeaponTrainingDesc =
            "消耗特化点：2\n" +
            "从 6 级开始，应召者获得武器训练，如同战士的同名职业特性。选择一组武器，使用该组武器进行{g|Encyclopedia:Attack}攻击{/g}和{g|Encyclopedia:Damage}伤害检定{/g}时获得 +1 {g|Encyclopedia:Bonus}加值{/g}。\n" +
            "在 10 级及此后每 4 级（14、18 级）时，应召者可进一步精通另一组武器，使新选武器组获得 +1 攻击和伤害加值，且此前所选武器组的加值各提高 +1。";

        private const string CoordinatedCombatantDesc =
            "消耗特化点：2\n" +
            "从 1 级开始，以及在 8 级时，应召者获得 1 个其满足先决条件的团队专长作为奖励专长。\n" +
            "此外，应召者获得独行战术（Solo Tactics）：在判定应召者是否能从自己的团队专长中获得加值时，应召者的所有盟友都视作拥有相同的团队专长。盟友本身不会获得该专长的好处，除非他们确实拥有该专长。";

        private const string FavoredEnemyDesc =
            "消耗特化点：2\n" +
            "从 2 级开始，应召者可以从游侠宿敌列表中选择一种生物类别。在对指定生物类别进行{g|Encyclopedia:Attack}攻击{/g}和{g|Encyclopedia:Damage}伤害检定{/g}时获得 +2 {g|Encyclopedia:Bonus}加值{/g}。\n" +
            "达到 8 级与 16 级时，应召者都可再选择一种宿敌。除此以外，还可使其对任意一种宿敌（也可以是刚选取的宿敌）的加值提高 2 点。\n" +
            "如果应召者选择类人生物或异界生物作为宿敌，必须选择与之相关的子类别。如果某个生物符合多种宿敌类别，加值不叠加，取最高值应用。";

        private const string FavoredTerrainDesc =
            "消耗特化点：1\n" +
            "从 3 级开始，应召者可以从游侠的偏好地形列表中选择一种地形。处于该地形中时，他在{g|Encyclopedia:Initiative}先攻检定{/g}以及知识（世界）、察觉、隐匿和学识（自然）技能检定上获得 +2 {g|Encyclopedia:Bonus}加值{/g}。\n" +
            "达到 8 级与 16 级时，应召者可再选择一种偏好地形。除此以外，还可使任意一种偏好地形（也可以是刚选取的偏好地形）的加值提高 2 点。";

        private const string GearTrainingDesc =
            "消耗特化点：1\n" +
            "在 1 级时，应召者获得所有军用武器、中甲以及盾牌（塔盾除外）的擅长。\n" +
            "在 6 级时，应召者还获得重甲与塔盾擅长。";

        private const string MountDesc =
            "消耗特化点：1\n" +
            "应召者将灵巧（Mobility）作为本职技能。\n" +
            "此外，应召者获得一匹坐骑，如同德鲁伊的动物伙伴，以应召者等级作为等效德鲁伊等级。\n" +
            "骑乘此坐骑时，应召者在灵巧检定上不承受防具检定减值。应召者的坐骑获得轻型马铠擅长作为奖励专长。";

        private const string SneakAttackDesc =
            "消耗特化点：2\n" +
            "从 3 级开始，若应召者能趁目标无法有效防卫自己时发动攻击，便可以打击要害造成额外伤害。\n" +
            "每当目标丧失{g|Encyclopedia:Dexterity}敏捷{/g} AC 加值（无论目标实际是否拥有敏捷加值）或被应召者夹击时，应召者的攻击便造成额外伤害。此额外伤害在 3 级时为 1d6，此后每 3 级增加 1d6。远程攻击仅在目标位于 30 尺内时才能造成偷袭。此额外伤害属于精准伤害，不随重击翻倍。";

        internal static string T(string token) => "Conscript" + token;

        internal static BlueprintCharacterClass Class { get; private set; }
        internal static BlueprintFeatureSelection BonusFeatSelection { get; private set; }
        internal static BlueprintFeature SkippedBonusFeatMarker { get; private set; }
        internal static BlueprintFeatureSelection PmStatSelection { get; private set; }

        private static readonly Dictionary<BlueprintGuid, int> SpecCosts = new Dictionary<BlueprintGuid, int>();
        private static readonly int[] BonusFeatLevels = { 1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20 };

        private static LevelEntry Entry(int level, params BlueprintFeatureBase[] features)
        {
            var e = new LevelEntry { Level = level };
            e.SetFeatures(features);
            return e;
        }

        internal static int GetSpentSpecPoints(UnitDescriptor unit)
        {
            if (unit == null) return 0;
            int total = 0;
            foreach (var kv in SpecCosts)
            {
                var bp = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(kv.Key);
                if (bp != null && unit.HasFact(bp))
                    total += kv.Value;
            }
            return total;
        }

        internal static bool IsBonusFeatLostAtLevel(int spentPoints, int classLevel)
        {
            switch (spentPoints)
            {
                case 0: return false;
                case 1: return classLevel == 1 || classLevel == 10 || classLevel == 20;
                case 2: return classLevel == 1 || classLevel == 6 || classLevel == 10 || classLevel == 14 || classLevel == 20;
                case 3: return classLevel == 1 || classLevel == 2 || classLevel == 6 || classLevel == 10 || classLevel == 14 || classLevel == 18 || classLevel == 20;
                case 4: return classLevel == 1 || classLevel == 2 || classLevel == 6 || classLevel == 8 || classLevel == 10 || classLevel == 14 || classLevel == 16 || classLevel == 18 || classLevel == 20;
                default: return true; // 5+ points loses all bonus feats
            }
        }

        internal static void Register(BlueprintsCache cache)
        {
            if (cache.Load(Id(T("ClassAsset"))) is BlueprintCharacterClass existingClass)
            {
                Class = existingClass;
                MightRules.RegisterClass(Class, MightTier.High);
                BonusFeatSelection = cache.Load(Id(T("BonusFeatSelection"))) as BlueprintFeatureSelection;
                SkippedBonusFeatMarker = cache.Load(Id(T("BonusFeatSkipped"))) as BlueprintFeature;
                PmStatSelection = cache.Load(Id(T("PmStatSelection"))) as BlueprintFeatureSelection;
                return;
            }

            var f = new PsychicAssets(cache);
            var fighter = f.Native<BlueprintCharacterClass>(FighterClassId);
            var ranger = f.Native<BlueprintCharacterClass>(RangerClassId);
            var root = f.Native<BlueprintRoot>(RootId);

            var simpleProf = f.Native<BlueprintFeature>(SimpleWeaponProficiencyId);
            var lightArmorProf = f.Native<BlueprintFeature>(LightArmorProficiencyId);
            var bucklerProf = f.Native<BlueprintFeature>(BucklerProficiencyId);

            if (root.Progression == null)
                throw new InvalidOperationException("Conscript native root progression missing.");

            Class = f.Add(new BlueprintCharacterClass
            {
                LocalizedName = Text(T("Class"), "name", "应召者"),
                LocalizedDescription = Text(T("Class"), "description", ClassDescription),
                LocalizedDescriptionShort = Text(T("Class"), "short", ClassShortDescription),
                SkillPoints = 4,
                PrestigeClass = false,
                HideInUI = false,
                ClassSkills = new[]
                {
                    StatType.SkillAthletics,
                    StatType.SkillMobility,
                    StatType.SkillKnowledgeWorld,
                    StatType.SkillLoreNature,
                    StatType.SkillPerception,
                    StatType.SkillPersuasion
                },
                IsArcaneCaster = false,
                IsDivineCaster = false,
                RecommendedAttributes = new[] { StatType.Strength, StatType.Dexterity, StatType.Constitution },
                NotRecommendedAttributes = Array.Empty<StatType>(),
                PrimaryColor = fighter.PrimaryColor,
                SecondaryColor = fighter.SecondaryColor,
                StartingGold = fighter.StartingGold,
                MaleEquipmentEntities = fighter.MaleEquipmentEntities,
                FemaleEquipmentEntities = fighter.FemaleEquipmentEntities,
                ComponentsArray = Array.Empty<BlueprintComponent>()
            }, T("ClassAsset"), "", "");

            Set(Class, "HitDie", Get(fighter, "HitDie"));                        // d10
            Set(Class, "m_BaseAttackBonus", Get(fighter, "m_BaseAttackBonus"));   // Full BAB
            Set(Class, "m_FortitudeSave", Get(ranger, "m_FortitudeSave"));        // High Fort
            Set(Class, "m_ReflexSave", Get(ranger, "m_ReflexSave"));              // High Ref
            Set(Class, "m_WillSave", Get(ranger, "m_WillSave"));                  // Low Will
            foreach (var field in new[] { "m_StartingItems", "m_EquipmentEntities", "m_Difficulty" })
                Set(Class, field, Get(fighter, field));
            Set(Class, "m_Archetypes", Array.Empty<BlueprintArchetypeReference>());
            if (fighter.m_Icon != null) Set(Class, "m_Icon", fighter.m_Icon);

            // Register as High practitioner class (PM is chosen via PmStatSelection at level 1)
            MightRules.RegisterClass(Class, MightTier.High);

            // Level 1 PM choice: Intelligence, Wisdom, or Charisma
            PmStatSelection = BuildPmStatSelection(f);

            // --- Build the 8 Combat Specializations ---
            var specArmorTraining = BuildArmorTrainingSpec(f, cache);
            SpecCosts[specArmorTraining.AssetGuid] = 1;

            var specWeaponTraining = BuildWeaponTrainingSpec(f, cache);
            SpecCosts[specWeaponTraining.AssetGuid] = 2;

            var specCoordinated = BuildCoordinatedCombatantSpec(f, cache);
            SpecCosts[specCoordinated.AssetGuid] = 2;

            var specFavoredEnemy = BuildFavoredEnemySpec(f, cache);
            SpecCosts[specFavoredEnemy.AssetGuid] = 2;

            var specFavoredTerrain = BuildFavoredTerrainSpec(f, cache);
            SpecCosts[specFavoredTerrain.AssetGuid] = 1;

            var specGearTraining = BuildGearTrainingSpec(f, cache);
            SpecCosts[specGearTraining.AssetGuid] = 1;

            var specMount = BuildMountSpec(f, cache);
            SpecCosts[specMount.AssetGuid] = 1;

            var specSneakAttack = BuildSneakAttackSpec(f, cache);
            SpecCosts[specSneakAttack.AssetGuid] = 2;

            var allSpecOptions = new BlueprintFeatureBase[]
            {
                specArmorTraining,
                specWeaponTraining,
                specCoordinated,
                specFavoredEnemy,
                specFavoredTerrain,
                specGearTraining,
                specMount,
                specSneakAttack
            };

            // Add budget + non-duplicate prerequisites to each specialization option
            foreach (var kv in SpecCosts)
            {
                var bp = allSpecOptions.OfType<BlueprintFeature>().FirstOrDefault(x => x.AssetGuid == kv.Key);
                if (bp != null)
                {
                    bp.ComponentsArray = (bp.ComponentsArray ?? Array.Empty<BlueprintComponent>())
                        .Concat(new BlueprintComponent[]
                        {
                            new PrerequisiteConscriptSpecBudget { name = "ReqConscriptSpecBudget_" + kv.Value, Cost = kv.Value, Group = Prerequisite.GroupType.All }
                        }).ToArray();
                }
            }

            // 5 specialization selection slots at level 1 (so up to five 1-point specs can be picked)
            var specSelections = new BlueprintFeatureSelection[5];
            for (int slot = 0; slot < 5; slot++)
            {
                var noneOpt = f.Feature(T($"NoSpec{slot + 1}"), $"无战斗特化 #{slot + 1}（0 点）",
                    "不在此栏位选择战斗特化。");
                var choices = new BlueprintFeatureBase[] { noneOpt }.Concat(allSpecOptions).ToArray();
                var sel = f.Add(new BlueprintFeatureSelection
                {
                    Ranks = 1,
                    Obligatory = true,
                    IsClassFeature = true
                }, T($"SpecSelection{slot + 1}"), $"战斗特化（槽位 {slot + 1}）",
                    "在 1 级时选择是否投入奖励专长兑换战斗特化（所有槽位总消耗不超过 5 点）。选择后将按消耗点数抵扣对应等级的奖励专长。");
                Set(sel, "m_AllFeatures", choices.Select(Ref<BlueprintFeatureReference>).ToArray());
                Set(sel, "m_Features", choices.Select(Ref<BlueprintFeatureReference>).ToArray());
                specSelections[slot] = sel;
            }

            // Bonus Feat Selection (1, 2, 4, ..., 20)
            SkippedBonusFeatMarker = f.Feature(T("BonusFeatSkipped"), "特化点数抵扣（跳过此专长）",
                "由于你在 1 级选择了战斗特化，本等级的应召者奖励专长已被特化点数抵扣。",
                new PrerequisiteConscriptBonusFeatLost { name = "ReqConscriptFeatLost", Group = Prerequisite.GroupType.All });
            SkippedBonusFeatMarker.HideInCharacterSheetAndLevelUp = false;

            BonusFeatSelection = BuildBonusFeatSelection(f, cache, SkippedBonusFeatMarker);

            // Level Entries (1..20)
            var entries = new List<LevelEntry>();
            for (int lvl = 1; lvl <= 20; lvl++)
            {
                var list = new List<BlueprintFeatureBase>();
                if (lvl == 1)
                {
                    list.Add(simpleProf);
                    list.Add(lightArmorProf);
                    list.Add(bucklerProf);
                    if (MightCore.MartialFocusFeature != null)
                        list.Add(MightCore.MartialFocusFeature);
                    list.Add(PmStatSelection);
                    for (int i = 0; i < specSelections.Length; i++)
                        list.Add(specSelections[i]);
                }

                // Combat Training: 1 talent per level (Expert combatant)
                if (MightCore.CombatTalentSelection != null)
                {
                    list.Add(MightCore.CombatTalentSelection);
                    // Bonus Talent: +1 at 1st level and every 2 levels thereafter (odd levels)
                    if (lvl % 2 == 1)
                        list.Add(MightCore.CombatTalentSelection);
                }

                if (BonusFeatLevels.Contains(lvl))
                    list.Add(BonusFeatSelection);

                entries.Add(Entry(lvl, list.ToArray()));
            }

            var progression = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                LevelEntries = entries.ToArray(),
                UIGroups = Array.Empty<UIGroup>()
            }, T("Progression"), "", "");
            Set(progression, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            var detList = new List<BlueprintFeatureBaseReference>
            {
                Ref<BlueprintFeatureBaseReference>(simpleProf),
                Ref<BlueprintFeatureBaseReference>(lightArmorProf),
                Ref<BlueprintFeatureBaseReference>(bucklerProf),
                Ref<BlueprintFeatureBaseReference>(PmStatSelection),
                Ref<BlueprintFeatureBaseReference>(specSelections[0])
            };
            if (MightCore.MartialFocusFeature != null)
                detList.Insert(3, Ref<BlueprintFeatureBaseReference>(MightCore.MartialFocusFeature));
            Set(progression, "m_UIDeterminatorsGroup", detList.ToArray());
            Set(Class, "m_Progression", Ref<BlueprintProgressionReference>(progression));

            var assets = f.Assets.Values.ToArray();
            foreach (var bp in assets) PsychicRepairComponents.UniqueNames(bp);
            f.Enable();

            var existing = assets.Select(bp => cache.Load(bp.AssetGuid)).ToArray();
            for (int i = 0; i < assets.Length; i++)
                if (existing[i] != null && existing[i].GetType() != assets[i].GetType())
                    throw new InvalidOperationException("Conscript GUID belongs to unexpected content: " + assets[i].AssetGuid);
            if (existing.Any(bp => bp != null) && existing.Any(bp => bp == null))
                throw new InvalidOperationException("Conscript registration is only partially present.");

            var previousClasses = (BlueprintCharacterClassReference[])Get(root.Progression, "m_CharacterClasses") ?? Array.Empty<BlueprintCharacterClassReference>();
            var added = new List<SimpleBlueprint>();
            try
            {
                for (int i = 0; i < assets.Length; i++)
                    if (existing[i] == null) { cache.AddCachedBlueprint(assets[i].AssetGuid, assets[i]); added.Add(assets[i]); }
                if (!previousClasses.Any(r => r?.Guid == Class.AssetGuid))
                    Set(root.Progression, "m_CharacterClasses", previousClasses.Concat(new[] { Ref<BlueprintCharacterClassReference>(Class) }).ToArray());
            }
            catch
            {
                Set(root.Progression, "m_CharacterClasses", previousClasses);
                foreach (var bp in added) cache.RemoveCachedBlueprint(bp.AssetGuid);
                throw;
            }

            MightCore.SyncTalentSelections();
        }

        private static BlueprintFeatureSelection BuildPmStatSelection(PsychicAssets f)
        {
            var stats = new[]
            {
                (Stat: StatType.Charisma, Token: "PmCharisma", Label: "域武者调整值：魅力"),
                (Stat: StatType.Intelligence, Token: "PmIntelligence", Label: "域武者调整值：智力"),
                (Stat: StatType.Wisdom, Token: "PmWisdom", Label: "域武者调整值：感知")
            };
            var opts = new List<BlueprintFeatureReference>();
            foreach (var (stat, token, label) in stats)
            {
                var feat = f.Feature(T(token), label,
                    $"选择 {label.Substring(8)} 作为应召者的域武者调整值（PM），用于计算武域能力的豁免 DC 等效果。",
                    new ConscriptPmStatComponent { name = "ConscriptPm_" + stat, Stat = stat });
                feat.IsClassFeature = true;
                opts.Add(Ref<BlueprintFeatureReference>(feat));
            }
            var sel = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 1,
                Obligatory = true,
                IsClassFeature = true
            }, T("PmStatSelection"), "域武者调整值（PM）",
                "在获得第 1 级应召者等级时，选择魅力、智力或感知作为你的域武者调整值（PM）。");
            Set(sel, "m_AllFeatures", opts.ToArray());
            Set(sel, "m_Features", opts.ToArray());
            return sel;
        }

        private static BlueprintFeature BuildArmorTrainingSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var armorTraining = f.Native<BlueprintFeature>(ArmorTrainingId);
            var speedFeature = f.Feature(T("ArmorTrainingSpeed"), "防具训练（速度）", ArmorTrainingDesc,
                new ArmorSpeedPenaltyRemoval { name = "ConscriptArmorSpeedRemoval" });
            speedFeature.Ranks = 2;
            speedFeature.IsClassFeature = true;
            if (armorTraining.Icon != null) Set(speedFeature, "m_Icon", armorTraining.Icon);

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = new[]
                {
                    Entry(3, armorTraining, speedFeature),
                    Entry(6, armorTraining),
                    Entry(8, speedFeature),
                    Entry(10, armorTraining),
                    Entry(14, armorTraining),
                    Entry(18, armorTraining)
                }
            }, T("SpecArmorTraining"), "防具训练（1 点）", ArmorTrainingDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (armorTraining.Icon != null) Set(prog, "m_Icon", armorTraining.Icon);
            return prog;
        }

        private static BlueprintFeature BuildWeaponTrainingSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var wtSel = f.Native<BlueprintFeatureSelection>(WeaponTrainingSelectionId);
            var wtRankUp = f.Native<BlueprintFeatureSelection>(WeaponTrainingRankUpSelectionId);

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = new[]
                {
                    Entry(6, wtSel),
                    Entry(10, wtSel, wtRankUp),
                    Entry(14, wtSel, wtRankUp),
                    Entry(18, wtSel, wtRankUp)
                }
            }, T("SpecWeaponTraining"), "武器训练（2 点）", WeaponTrainingDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (wtSel.Icon != null) Set(prog, "m_Icon", wtSel.Icon);
            return prog;
        }

        private static BlueprintFeature BuildCoordinatedCombatantSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var teamworkSel = f.Native<BlueprintFeatureSelection>(TeamworkFeatSelectionId);
            var soloTactics = f.Native<BlueprintFeature>(SoloTacticsId);

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = new[]
                {
                    Entry(1, teamworkSel, soloTactics),
                    Entry(8, teamworkSel)
                }
            }, T("SpecCoordinatedCombatant"), "齐心协力（2 点）", CoordinatedCombatantDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (soloTactics.Icon != null) Set(prog, "m_Icon", soloTactics.Icon);
            return prog;
        }

        private static BlueprintFeature BuildFavoredEnemySpec(PsychicAssets f, BlueprintsCache cache)
        {
            var feSel = f.Native<BlueprintFeatureSelection>(FavoriteEnemySelectionId);
            var feRankUp = f.Native<BlueprintFeatureSelection>(FavoriteEnemyRankUpId);

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = new[]
                {
                    Entry(2, feSel),
                    Entry(8, feSel, feRankUp),
                    Entry(16, feSel, feRankUp)
                }
            }, T("SpecFavoredEnemy"), "宿敌（2 点）", FavoredEnemyDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (feSel.Icon != null) Set(prog, "m_Icon", feSel.Icon);
            return prog;
        }

        private static BlueprintFeature BuildFavoredTerrainSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var ftSel = f.Native<BlueprintFeatureSelection>(FavoriteTerrainSelectionId);
            var ftRankUp = f.Native<BlueprintFeatureSelection>(FavoriteTerrainRankUpId);

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = new[]
                {
                    Entry(3, ftSel),
                    Entry(8, ftSel, ftRankUp),
                    Entry(16, ftSel, ftRankUp)
                }
            }, T("SpecFavoredTerrain"), "偏好地形（1 点）", FavoredTerrainDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (ftSel.Icon != null) Set(prog, "m_Icon", ftSel.Icon);
            return prog;
        }

        private static BlueprintFeature BuildGearTrainingSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var martialProf = f.Native<BlueprintFeature>(MartialWeaponProficiencyId);
            var medArmorProf = f.Native<BlueprintFeature>(MediumArmorProficiencyId);
            var shieldsProf = f.Native<BlueprintFeature>(ShieldsProficiencyId);
            var heavyArmorProf = f.Native<BlueprintFeature>(HeavyArmorProficiencyId);
            var towerShieldProf = f.Native<BlueprintFeature>(TowerShieldProficiencyId);

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = new[]
                {
                    Entry(1, martialProf, medArmorProf, shieldsProf),
                    Entry(6, heavyArmorProf, towerShieldProf)
                }
            }, T("SpecGearTraining"), "装备训练（1 点）", GearTrainingDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (heavyArmorProf.Icon != null) Set(prog, "m_Icon", heavyArmorProf.Icon);
            return prog;
        }

        private static BlueprintFeature BuildMountSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var companionSel = f.Native<BlueprintFeatureSelection>(AnimalCompanionSelectionDruidId);
            var companionRank = f.Native<BlueprintFeature>(AnimalCompanionRankId);
            var lightBardingProf = f.Native<BlueprintFeature>(LightBardingProficiencyId);

            var grantLightBarding = new AddFeatureToPet { name = "ConscriptMountLightBarding" };
            SetEnum(grantLightBarding, "m_PetType", "AnimalCompanion");
            Set(grantLightBarding, "m_Feature", Ref<BlueprintFeatureReference>(lightBardingProf));

            var mountBonus = f.Feature(T("MountBonus"), "坐骑（骑乘精通）", MountDesc,
                new AddClassSkill { name = "ConscriptMountMobilitySkill", Skill = StatType.SkillMobility },
                new ConscriptMountedNoAcpComponent { name = "ConscriptMountNoAcp" },
                grantLightBarding);
            mountBonus.IsClassFeature = true;
            if (companionSel.Icon != null) Set(mountBonus, "m_Icon", companionSel.Icon);

            var entries = new List<LevelEntry> { Entry(1, companionSel, mountBonus) };
            // Full druid animal companion progression: AnimalCompanionRank at levels 2..20 (Druid selection grants rank 1)
            for (int lvl = 2; lvl <= 20; lvl++)
                entries.Add(Entry(lvl, companionRank));

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = entries.ToArray()
            }, T("SpecMount"), "坐骑（1 点）", MountDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (companionSel.Icon != null) Set(prog, "m_Icon", companionSel.Icon);
            return prog;
        }

        private static BlueprintFeature BuildSneakAttackSpec(PsychicAssets f, BlueprintsCache cache)
        {
            var sneakAttack = f.Native<BlueprintFeature>(SneakAttackId);
            var entries = new List<LevelEntry>();
            for (int lvl = 3; lvl <= 18; lvl += 3)
                entries.Add(Entry(lvl, sneakAttack));

            var prog = f.Add(new BlueprintProgression
            {
                Ranks = 1,
                IsClassFeature = true,
                LevelEntries = entries.ToArray()
            }, T("SpecSneakAttack"), "偷袭（2 点）", SneakAttackDesc);
            Set(prog, "m_Classes", new[] { new BlueprintProgression.ClassWithLevel { m_Class = Ref<BlueprintCharacterClassReference>(Class) } });
            if (sneakAttack.Icon != null) Set(prog, "m_Icon", sneakAttack.Icon);
            return prog;
        }

        private static BlueprintFeatureSelection BuildBonusFeatSelection(
            PsychicAssets f, BlueprintsCache cache, BlueprintFeature skippedMarker)
        {
            var fighterFeats = cache.Load(BlueprintGuid.Parse(FighterFeatSelectionId)) as BlueprintFeatureSelection;
            var teamworkFeats = cache.Load(BlueprintGuid.Parse(TeamworkFeatSelectionId)) as BlueprintFeatureSelection;

            var sel = f.Add(new BlueprintFeatureSelection
            {
                Ranks = 11,
                Obligatory = false,
                IsClassFeature = true,
                Group = FeatureGroup.Feat
            }, T("BonusFeatSelection"), "应召者奖励专长",
                "1 级、2 级及此后每 2 级获得 1 项奖励专长，可选取任意满足先决条件的战斗专长、团队专长或额外武域天赋（若已选择战斗特化，则对应等级的奖励专长将被特化点数抵扣）。");

            var list = new List<BlueprintFeatureReference> { Ref<BlueprintFeatureReference>(skippedMarker) };
            if (MightCore.ExtraCombatTalentSelection != null)
                list.Add(Ref<BlueprintFeatureReference>(MightCore.ExtraCombatTalentSelection));
            if (fighterFeats != null)
                list.AddRange((BlueprintFeatureReference[])Get(fighterFeats, "m_AllFeatures") ?? Array.Empty<BlueprintFeatureReference>());
            if (teamworkFeats != null)
                list.AddRange((BlueprintFeatureReference[])Get(teamworkFeats, "m_AllFeatures") ?? Array.Empty<BlueprintFeatureReference>());

            var distinct = list.Where(r => r != null).GroupBy(r => r.Guid).Select(g => g.First()).ToArray();
            Set(sel, "m_AllFeatures", distinct);
            Set(sel, "m_Features", distinct);
            return sel;
        }
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a2c0024d9a4c1b8e21a00100000001")]
    public sealed class ConscriptPmStatComponent : UnitFactComponentDelegate, IOwnerGainLevelHandler
    {
        public StatType Stat = StatType.Wisdom;

        protected override void OnActivate() => Apply();
        protected override void OnPostLoad() => Apply();
        public void HandleUnitGainLevel() => Apply();

        private void Apply()
        {
            if (Owner == null) return;
            Owner.Ensure<UnitPartMight>().PractitionerAbility = Stat;
        }
    }

    [AllowedOn(typeof(BlueprintFeature), false)]
    [TypeId("b7a2c0024d9a4c1b8e21a00100000002")]
    public sealed class ConscriptMountedNoAcpComponent : UnitFactComponentDelegate,
        IInitiatorRulebookHandler<RuleCalculateArmorCheckPenalty>, IInitiatorRulebookSubscriber
    {
        public void OnEventAboutToTrigger(RuleCalculateArmorCheckPenalty evt) { }
        public void OnEventDidTrigger(RuleCalculateArmorCheckPenalty evt) { }
    }

    [TypeId("b7a2c0024d9a4c1b8e21a00100000003")]
    public sealed class PrerequisiteConscriptSpecBudget : Prerequisite
    {
        public int Cost = 1;

        protected override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state)
        {
            if (unit == null) return true;
            return Conscript.GetSpentSpecPoints(unit) + Cost <= 5;
        }

        protected override string GetUITextInternal(UnitDescriptor unit)
            => $"剩余战斗特化点数需不少于 {Cost} 点（上限 5 点）";
    }

    [TypeId("b7a2c0024d9a4c1b8e21a00100000004")]
    public sealed class PrerequisiteConscriptBonusFeatLost : Prerequisite
    {
        protected override bool CheckInternal(FeatureSelectionState selectionState, UnitDescriptor unit, LevelUpState state)
        {
            if (unit == null || Conscript.Class == null) return false;
            int spent = Conscript.GetSpentSpecPoints(unit);
            int nextLevel = state?.NextClassLevel ?? unit.Progression.GetClassLevel(Conscript.Class);
            return Conscript.IsBonusFeatLostAtLevel(spent, nextLevel);
        }

        protected override string GetUITextInternal(UnitDescriptor unit)
            => "当前等级的奖励专长已被战斗特化抵扣";
    }

    [HarmonyPatch(typeof(BlueprintFeatureSelection), nameof(BlueprintFeatureSelection.CanSelect))]
    internal static class ConscriptBonusFeatCanSelectPatch
    {
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static bool Prefix(
            BlueprintFeatureSelection __instance,
            UnitDescriptor __0,
            LevelUpState __1,
            FeatureSelectionState __2,
            IFeatureSelectionItem __3,
            ref bool __result)
        {
            if (Conscript.BonusFeatSelection == null || __instance != Conscript.BonusFeatSelection) return true;
            if (__0 == null || Conscript.Class == null || Conscript.SkippedBonusFeatMarker == null) return true;

            int spent = Conscript.GetSpentSpecPoints(__0);
            int nextLevel = __1?.NextClassLevel ?? __0.Progression.GetClassLevel(Conscript.Class);
            bool lost = Conscript.IsBonusFeatLostAtLevel(spent, nextLevel);
            bool isSkipped = __3?.Feature == Conscript.SkippedBonusFeatMarker;

            if (lost)
            {
                __result = isSkipped;
                return false;
            }

            if (isSkipped)
            {
                __result = false;
                return false;
            }
            return true;
        }
    }
}
