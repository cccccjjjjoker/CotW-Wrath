// Enhancement Sphere (附魔魔域) for Spheres of Power:
// - Base ability: Enhance (近距, 标准动作, 专注维持; +1 SP 免专注持续 1 分钟/CL; 敌对目标意志豁免无效)
// - Enhance Equipment: 强化主手武器 / 副手武器 / 盔甲 / 盾牌 (+1 + floor(CL/5) 增强加值, 上限 +5; 不与原有增强加值叠加)
// - Talents: Mass Enhancement, Greater Enhancement, Dual Enhancement, Deep Enhancement,
//            Alter Movement (Speed/Slow), Mental Enhancement (Int/Wis/Cha), Physical Enhancement (Str/Dex/Con)
// - Workbench: Single effect-free base template "Enhance", with Effect1 / Effect2 (Dual) sub-options and toggles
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
using Kingmaker.Blueprints.Facts;
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Equipment;
using Kingmaker.Blueprints.JsonSystem;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.Designers.Mechanics.Facts;
using Kingmaker.EntitySystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.Enums;
using Kingmaker.Enums.Damage;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.PubSubSystem;
using Kingmaker.ResourceLinks;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Abilities.Components;
using Kingmaker.UnitLogic.Abilities.Components.Base;
using Kingmaker.UnitLogic.ActivatableAbilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Buffs.Components;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.UnitLogic.FactLogic;
using Kingmaker.UnitLogic.Mechanics;
using Kingmaker.UnitLogic.Mechanics.Actions;
using Kingmaker.UnitLogic.Mechanics.Components;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
using Kingmaker.ElementsSystem;
using Kingmaker.Visual.Particles;
using Kingmaker.Visual.Particles.FxSpawnSystem;
using Newtonsoft.Json;
using TurnBased.Controllers;
using UnityEngine;
using static CallOfTheWild.Wrath.Prototype.PsychicAssets;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static partial class SphereEnhancement
    {
        // ---------- Option Metadata & Scaling ----------

        internal static bool HasEffectUnlocked(UnitDescriptor unit, string effectId)
        {
            switch (effectId)
            {
                case OptNaturalDefense: return unit != null && NaturalEnhancementTalent != null && unit.HasFact(NaturalEnhancementTalent);
                case OptEquipMain:
                case OptEquipOff:
                case OptEquipArmor:
                case OptEquipShield:
                    return true;
                case OptMoveFast:
                case OptMoveSlow:
                    return unit != null && AlterMovementTalent != null && unit.HasFact(AlterMovementTalent);
                case OptMentalInt:
                case OptMentalWis:
                case OptMentalCha:
                    return unit != null && MentalTalent != null && unit.HasFact(MentalTalent);
                case OptPhysStr:
                case OptPhysDex:
                case OptPhysCon:
                    return unit != null && PhysicalTalent != null && unit.HasFact(PhysicalTalent);
                case OptEnergyAcid:
                case OptEnergyFire:
                case OptEnergyCold:
                case OptEnergyElec:
                    return unit != null && EnergyEnhancementTalent != null && unit.HasFact(EnergyEnhancementTalent);
                case OptEnergySonic:
                    return unit != null && EnergyEnhancementTalent != null && unit.HasFact(EnergyEnhancementTalent)
                           && AlternativeEnergyTalent != null && unit.HasFact(AlternativeEnergyTalent)
                           && SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) >= 5;
                case OptEnergyForce:
                    return unit != null && EnergyEnhancementTalent != null && unit.HasFact(EnergyEnhancementTalent)
                           && AlternativeEnergyTalent != null && unit.HasFact(AlternativeEnergyTalent)
                           && SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) >= 10;
                case OptCripple:
                    return unit != null && CrippleTalent != null && unit.HasFact(CrippleTalent);
                case OptFocusAthletics:
                case OptFocusMobility:
                case OptFocusThievery:
                case OptFocusStealth:
                case OptFocusKnowledgeArcana:
                case OptFocusKnowledgeWorld:
                case OptFocusLoreNature:
                case OptFocusLoreReligion:
                case OptFocusPerception:
                case OptFocusPersuasion:
                case OptFocusUMD:
                    return unit != null && EnhanceFocusTalent != null && unit.HasFact(EnhanceFocusTalent);
                case OptRaggedEdges:
                    return unit != null && RaggedEdgesTalent != null && unit.HasFact(RaggedEdgesTalent);
                case OptRavenousVicious:
                case OptRavenousMiss:
                    return unit != null && RavenousWeaponTalent != null && unit.HasFact(RavenousWeaponTalent);
                case OptStaunchFort:
                case OptStaunchRef:
                case OptStaunchWill:
                    return unit != null && StaunchResistanceTalent != null && unit.HasFact(StaunchResistanceTalent);
                case OptDeadlyKeen:
                case OptDeadlyBludgeoning:
                case OptDeadlyColdIron:
                case OptDeadlyPiercing:
                case OptDeadlySilver:
                case OptDeadlySlashing:
                    return unit != null && DeadlyWeaponTalent != null && unit.HasFact(DeadlyWeaponTalent);
                case OptNormalizeAttack:
                case OptNormalizeSave:
                case OptNormalizeSkill:
                case OptNormalizeOther:
                    return unit != null && NormalizeTalent != null && unit.HasFact(NormalizeTalent);
                case OptViciousAccuracy:
                    return unit != null && ViciousAccuracyTalent != null && unit.HasFact(ViciousAccuracyTalent);
                case OptSuperiorReflexes:
                    return unit != null && SuperiorReflexesTalent != null && unit.HasFact(SuperiorReflexesTalent);
                case OptVigorStr:
                case OptVigorDex:
                case OptVigorCon:
                case OptVigorInt:
                case OptVigorWis:
                case OptVigorCha:
                    return unit != null && SupplyVigorTalent != null && unit.HasFact(SupplyVigorTalent);
                default:
                    return false;
            }
        }

        internal static string EffectLabel(string effectId)
        {
            switch (effectId)
            {
                case OptEquipMain: return "强化装备：主手武器";
                case OptEquipOff: return "强化装备：副手武器";
                case OptNaturalDefense: return "强化装备：天生防御";
                case OptEquipArmor: return "强化装备：盔甲";
                case OptEquipShield: return "强化装备：盾牌";
                case OptMoveFast: return "变速结附：加速";
                case OptMoveSlow: return "变速结附：减速";
                case OptMentalInt: return "强化精神：智力";
                case OptMentalWis: return "强化精神：感知";
                case OptMentalCha: return "强化精神：魅力";
                case OptPhysStr: return "强化肉体：力量";
                case OptPhysDex: return "强化肉体：敏捷";
                case OptPhysCon: return "强化肉体：体质";
                case OptEnergyAcid: return "能量结附：烈酸";
                case OptEnergyFire: return "能量结附：炽焰";
                case OptEnergyCold: return "能量结附：寒霜";
                case OptEnergyElec: return "能量结附：震电";
                case OptEnergySonic: return "能量结附：音波";
                case OptEnergyForce: return "能量结附：力场";
                case OptCripple: return "致残";
                case OptFocusAthletics: return "馈送心神：运动";
                case OptFocusMobility: return "馈送心神：灵巧";
                case OptFocusThievery: return "馈送心神：巧手";
                case OptFocusStealth: return "馈送心神：隐匿";
                case OptFocusKnowledgeArcana: return "馈送心神：知识（神秘）";
                case OptFocusKnowledgeWorld: return "馈送心神：知识（世界）";
                case OptFocusLoreNature: return "馈送心神：学识（自然）";
                case OptFocusLoreReligion: return "馈送心神：学识（宗教）";
                case OptFocusPerception: return "馈送心神：察觉";
                case OptFocusPersuasion: return "馈送心神：沟通";
                case OptFocusUMD: return "馈送心神：使用魔法装置";
                case OptRaggedEdges: return "锋利边缘";
                case OptRavenousVicious: return "饥饿之刃：恶毒";
                case OptRavenousMiss: return "饥饿之刃：噬空";
                case OptStaunchFort: return "坚韧抗力：强韧";
                case OptStaunchRef: return "坚韧抗力：反射";
                case OptStaunchWill: return "坚韧抗力：意志";
                case OptDeadlyKeen: return "致命武器：锐锋";
                case OptDeadlyBludgeoning: return "致命武器：穿透钝击";
                case OptDeadlyColdIron: return "致命武器：穿透寒铁";
                case OptDeadlyPiercing: return "致命武器：穿透穿刺";
                case OptDeadlySilver: return "致命武器：穿透银";
                case OptDeadlySlashing: return "致命武器：穿透挥砍";
                case OptNormalizeAttack: return "常态化：攻击检定";
                case OptNormalizeSave: return "常态化：豁免检定";
                case OptNormalizeSkill: return "常态化：技能检定";
                case OptNormalizeOther: return "常态化：其他 d20";
                case OptViciousAccuracy: return "凶狠精准";
                case OptSuperiorReflexes: return "卓越反射";
                case OptVigorStr: return "注入活力：力量";
                case OptVigorDex: return "注入活力：敏捷";
                case OptVigorCon: return "注入活力：体质";
                case OptVigorInt: return "注入活力：智力";
                case OptVigorWis: return "注入活力：感知";
                case OptVigorCha: return "注入活力：魅力";
                default: return effectId ?? "强化装备：主手武器";
            }
        }

        internal static string EffectGroupLabel(string groupKey)
        {
            switch (groupKey)
            {
                case "Equip": return "强化装备";
                case "Move": return "变速结附";
                case "Mental": return "强化精神";
                case "Physical": return "强化肉体";
                case "Energy": return "能量结附";
                case "Cripple": return "致残";
                case "Focus": return "馈送心神";
                case "RaggedEdges": return "锋利边缘";
                case "Ravenous": return "饥饿之刃";
                case "Staunch": return "坚韧抗力";
                case "DeadlyWeapon": return "致命武器";
                case "Normalize": return "常态化";
                case "ViciousAccuracy": return "凶狠精准";
                case "SuperiorReflexes": return "卓越反射";
                case "Vigor": return "注入活力";
                default: return groupKey ?? "";
            }
        }

        internal static string EffectSubLabel(string effectId)
        {
            switch (effectId)
            {
                case OptEquipMain: return "主手武器";
                case OptEquipOff: return "副手武器";
                case OptNaturalDefense: return "天生防御";
                case OptEquipArmor: return "盔甲";
                case OptEquipShield: return "盾牌";
                case OptMoveFast: return "加速";
                case OptMoveSlow: return "减速";
                case OptMentalInt: return "智力";
                case OptMentalWis: return "感知";
                case OptMentalCha: return "魅力";
                case OptPhysStr: return "力量";
                case OptPhysDex: return "敏捷";
                case OptPhysCon: return "体质";
                case OptEnergyAcid: return "烈酸";
                case OptEnergyFire: return "炽焰";
                case OptEnergyCold: return "寒霜";
                case OptEnergyElec: return "震电";
                case OptEnergySonic: return "音波";
                case OptEnergyForce: return "力场";
                case OptCripple: return "致残";
                case OptFocusAthletics: return "运动";
                case OptFocusMobility: return "灵巧";
                case OptFocusThievery: return "巧手";
                case OptFocusStealth: return "隐匿";
                case OptFocusKnowledgeArcana: return "知识（神秘）";
                case OptFocusKnowledgeWorld: return "知识（世界）";
                case OptFocusLoreNature: return "学识（自然）";
                case OptFocusLoreReligion: return "学识（宗教）";
                case OptFocusPerception: return "察觉";
                case OptFocusPersuasion: return "沟通";
                case OptFocusUMD: return "使用魔法装置";
                case OptRaggedEdges: return "锋利边缘";
                case OptRavenousVicious: return "恶毒";
                case OptRavenousMiss: return "噬空";
                case OptStaunchFort: return "强韧";
                case OptStaunchRef: return "反射";
                case OptStaunchWill: return "意志";
                case OptDeadlyKeen: return "锐锋";
                case OptDeadlyBludgeoning: return "钝击";
                case OptDeadlyColdIron: return "寒铁";
                case OptDeadlyPiercing: return "穿刺";
                case OptDeadlySilver: return "银";
                case OptDeadlySlashing: return "挥砍";
                case OptNormalizeAttack: return "攻击检定";
                case OptNormalizeSave: return "豁免检定";
                case OptNormalizeSkill: return "技能检定";
                case OptNormalizeOther: return "其他 d20";
                case OptViciousAccuracy: return "凶狠精准";
                case OptSuperiorReflexes: return "卓越反射";
                case OptVigorStr: return "力量";
                case OptVigorDex: return "敏捷";
                case OptVigorCon: return "体质";
                case OptVigorInt: return "智力";
                case OptVigorWis: return "感知";
                case OptVigorCha: return "魅力";
                default: return EffectLabel(effectId);
            }
        }

        internal static string EffectFullDescription(string effectId)
        {
            switch (GetEffectGroup(effectId))
            {
                case "Equip":
                    return "强化一件武器、盔甲或盾牌，使其获得 +1 增强加值（每 5 CL 再 +1，20 级达到 +5，不与装备原有增强加值叠加）。拥有高等附魔时增强加值额外 +1（上限 +6）。";
                case "Move":
                    if (effectId == OptMoveSlow)
                        return "变速结附（减速）：目标所有移动速度减半（最低 5 尺），进行五尺快步时会引发借机攻击，除非成功通过一次灵巧检定对抗你的 MSD。";
                    return "变速结附（加速）：移动速度获得 +10 尺增强加值，灵巧与运动检定获得 +2 增强加值；5 CL 起每次再 +10 尺与 +2，此后每 5 CL 再增加一次（上限 +50 尺 / +10）。";
                case "Mental":
                    return "强化精神：解锁智力、感知与魅力结附，令目标选定的一项精神属性获得 +2 增强加值（每 7 CL 额外 +2）。";
                case "Physical":
                    return "强化肉体：解锁力量、敏捷与体质结附，令目标选定的一项肉体属性获得 +2 增强加值（每 7 CL 额外 +2）。";
                case "Energy":
                    return "能量结附：结附一件武器，赋予其烈酸、炽焰、寒霜或震电附魔。此外，武器命中时额外造成 1/2 CL 的对应能量伤害。";
                case "Cripple":
                    return "致残：结附一个生物，使该生物的所有 d20 检定（攻击、豁免、属性检定和技能检定）受到 -1 减值。每拥有 5 个施法者等级，此减值再加 1。";
                case "Focus":
                    return "馈送心神：你可以结附生物，让它们获得更高集中力。选择一项技能，结附生物在该项技能检定中获得 +5 + 1/4 CL 的增强加值。";
                case "RaggedEdges":
                    return "锋利边缘：你可以结附一把武器，令其攻击时额外造成 1/2 CL 的出血伤害（最少 1 点出血伤害）。你可以消耗 1 魔力点让武器造成 1 点/CL 出血伤害。";
                case "Ravenous":
                    return "饥饿之刃：你可以为一件武器施加此结附效果，使其获得恶毒附魔，或者当其使用者使用该武器进行攻击但未命中时，对目标造成 1d6 + 1d6/4 施法者等级无类型伤害。";
                case "Staunch":
                    return "坚韧抗力：你可以结附一个生物，令他们的一项豁免获得 +2 无类型加值。此加值 +1/5 CL（最多 +5）。";
                case "DeadlyWeapon":
                    return "致命武器：你可以结附一件武器：若它尚未拥有锐锋（Keen）特殊武器能力，则赋予其该能力；此外，每拥有 3 个施法者等级，其重击确认检定获得 +1 加值（最低 0）。或者，你也可以改变该武器的物理特性，使其能够穿透以下伤害减免类型之一：钝击、寒铁、穿刺、银或挥砍。";
                case "Normalize":
                    return "常态化：你可以结附一名生物的能力，使其在常态化的参数内运作，降低大成功或大失败的概率。从攻击检定、豁免检定、技能检定或其他 d20 检定中选择一项（每拥有 5 个施法者等级可额外再选一项）。每当被结附的生物进行选定类型的 d20 检定时，改为掷出 2d10 并相加；两颗 d10 均掷出 1 时，视为自然 1。若同时有双骰取高类效果，则掷 4d10 取高 2 颗相加。";
                case "ViciousAccuracy":
                    return "凶狠精准：你可以结附一件武器，使其进行的所有攻击检定改为使用 d24 而非 d20。这不会改变该武器的重击威胁范围（掷出 21 或任何高于 20 的点数不会威胁重击）。";
                case "SuperiorReflexes":
                    return "卓越反射：你可以结附生物，使其先攻检定获得 +1 加值，并允许其每轮额外进行 1 次借机攻击。此外，目标在措手不及时也能进行借机攻击。施法者等级 5 级起，以及此后每 4 个等级，先攻加值额外 +1，每轮额外的借机攻击次数再 +1。";
                case "Vigor":
                    return "注入活力：你可以结附生物，使其忽略某一项选定属性所承受的 2 点属性伤害、属性吸取或属性减值，并在持续时间内将后续受到的任何此类伤害或吸取降低该数值的一半（此减免不影响作为代价承受的属性伤害或吸取）。每拥有 7 个施法者等级，此数值再增加 2 点。如果你拥有「强化肉体」或「强化精神」，则此天赋的增益将无需额外代价地自动提供给被这两个天赋强化的任意属性。";
                default:
                    return EffectShortDescription(effectId);
            }
        }

        internal static string EffectShortDescription(string effectId)
        {
            switch (effectId)
            {
                case OptEquipMain: return "主手武器获得 +1 + 1/5 CL（上限 +5；高等附魔 +1）增强加值";
                case OptEquipOff: return "副手武器获得 +1 + 1/5 CL（上限 +5；高等附魔 +1）增强加值";
                case OptNaturalDefense: return "天生防御获得 +1 增强加值，每 5 CL 再增加 1（上限 +5，高等附魔额外 +1）。";
                case OptEquipArmor: return "盔甲获得 +1 + 1/5 CL（上限 +5；高等附魔 +1）增强加值";
                case OptEquipShield: return "盾牌获得 +1 + 1/5 CL（上限 +5；高等附魔 +1）增强加值";
                case OptMoveFast: return "移速 +10~+50 尺，灵巧与运动 +2~+10（增强加值）";
                case OptMoveSlow: return "移动速度减半（最低 5 尺），5 尺快步须灵巧检定对抗 MSD 否则引发借机";
                case OptMentalInt: return "智力获得 +2 + 2/7 CL 增强加值";
                case OptMentalWis: return "感知获得 +2 + 2/7 CL 增强加值";
                case OptMentalCha: return "魅力获得 +2 + 2/7 CL 增强加值";
                case OptPhysStr: return "力量获得 +2 + 2/7 CL 增强加值";
                case OptPhysDex: return "敏捷获得 +2 + 2/7 CL 增强加值";
                case OptPhysCon: return "体质获得 +2 + 2/7 CL 增强加值";
                case OptEnergyAcid: return "武器获得烈酸附魔，命中额外造成 1/2 CL 强酸伤害";
                case OptEnergyFire: return "武器获得炽焰附魔，命中额外造成 1/2 CL 火焰伤害";
                case OptEnergyCold: return "武器获得寒霜附魔，命中额外造成 1/2 CL 寒冷伤害";
                case OptEnergyElec: return "武器获得震电附魔，命中额外造成 1/2 CL 闪电伤害";
                case OptEnergySonic: return "武器命中额外造成 1d6 + 1/2 CL 音波伤害（CL 5 解锁）";
                case OptEnergyForce: return "武器命中额外造成 1d6 + 1/2 CL 力场伤害（CL 10 解锁）";
                case OptCripple: return "所有 d20 检定（攻击、豁免、属性与技能检定）受到 -1 - 1/5 CL 减值";
                case OptFocusAthletics: return "运动检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusMobility: return "灵巧检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusThievery: return "巧手检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusStealth: return "隐匿检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusKnowledgeArcana: return "知识（神秘）检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusKnowledgeWorld: return "知识（世界）检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusLoreNature: return "学识（自然）检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusLoreReligion: return "学识（宗教）检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusPerception: return "察觉检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusPersuasion: return "沟通检定获得 +5 + 1/4 CL 增强加值";
                case OptFocusUMD: return "使用魔法装置检定获得 +5 + 1/4 CL 增强加值";
                case OptRaggedEdges: return "武器命中造成 1/2 CL（最低 1）出血伤害；+1 SP 提升为 1/CL";
                case OptRavenousVicious: return "武器获得恶毒附魔";
                case OptRavenousMiss: return "武器攻击未命中时对目标造成 1d6 + 1d6/4 CL 无类型伤害";
                case OptStaunchFort: return "强韧豁免获得 +2 + 1/5 CL（上限 +5）无类型加值";
                case OptStaunchRef: return "反射豁免获得 +2 + 1/5 CL（上限 +5）无类型加值";
                case OptStaunchWill: return "意志豁免获得 +2 + 1/5 CL（上限 +5）无类型加值";
                case OptDeadlyKeen: return "武器获得锐锋（Keen）及 +1/3 CL 重击确认加值";
                case OptDeadlyBludgeoning: return "武器攻击视为穿透钝击伤害减免";
                case OptDeadlyColdIron: return "武器攻击视为穿透寒铁伤害减免";
                case OptDeadlyPiercing: return "武器攻击视为穿透穿刺伤害减免";
                case OptDeadlySilver: return "武器攻击视为穿透银伤害减免";
                case OptDeadlySlashing: return "武器攻击视为穿透挥砍伤害减免";
                case OptNormalizeAttack: return "攻击检定改掷 2d10 相加（双 1 视为自然 1）";
                case OptNormalizeSave: return "豁免检定改掷 2d10 相加（双 1 视为自然 1）";
                case OptNormalizeSkill: return "技能检定改掷 2d10 相加（双 1 视为自然 1）";
                case OptNormalizeOther: return "其他 d20 检定改掷 2d10 相加（双 1 视为自然 1）";
                case OptViciousAccuracy: return "武器攻击检定改用 d24（21~24 不威胁重击）";
                case OptSuperiorReflexes: return "先攻与额外借机攻击次数 +1（5 CL 起每 4 CL 再 +1），措手不及时也可进行借机攻击";
                case OptVigorStr: return "忽略 2 + 2/7 CL 点力量伤害/吸取/减值，并减免后续此类伤害/吸取一半数值";
                case OptVigorDex: return "忽略 2 + 2/7 CL 点敏捷伤害/吸取/减值，并减免后续此类伤害/吸取一半数值";
                case OptVigorCon: return "忽略 2 + 2/7 CL 点体质伤害/吸取/减值，并减免后续此类伤害/吸取一半数值";
                case OptVigorInt: return "忽略 2 + 2/7 CL 点智力伤害/吸取/减值，并减免后续此类伤害/吸取一半数值";
                case OptVigorWis: return "忽略 2 + 2/7 CL 点感知伤害/吸取/减值，并减免后续此类伤害/吸取一半数值";
                case OptVigorCha: return "忽略 2 + 2/7 CL 点魅力伤害/吸取/减值，并减免后续此类伤害/吸取一半数值";
                default: return "";
            }
        }

        internal static Sprite GetEffectIcon(string effectId)
        {
            switch (effectId)
            {
                case OptNaturalDefense:
                case OptEquipArmor:
                case OptEquipShield:
                    return iconArmor;
                case OptStaunchFort:
                case OptStaunchRef:
                case OptStaunchWill:
                    return iconStaunch ?? iconArmor;
                case OptMoveFast: return iconFast;
                case OptMoveSlow: return iconSlow;
                case OptCripple: return iconCripple ?? iconSlow;
                case OptMentalInt: return iconInt;
                case OptMentalWis: return iconWis;
                case OptMentalCha: return iconCha;
                case OptPhysStr: return iconStr;
                case OptPhysDex: return iconDex;
                case OptPhysCon: return iconCon;
                case OptEnergyAcid: return iconEnergyAcid ?? iconWeapon;
                case OptEnergyFire: return iconEnergyFire ?? iconWeapon;
                case OptEnergyCold: return iconEnergyCold ?? iconWeapon;
                case OptEnergyElec: return iconEnergyElec ?? iconWeapon;
                case OptEnergySonic: return iconEnergySonic ?? iconWeapon;
                case OptEnergyForce: return iconEnergyForce ?? iconWeapon;
                case OptRavenousVicious:
                case OptRavenousMiss:
                    return iconRavenousUnholy ?? iconWeapon;
                case OptRaggedEdges:
                    return iconBleedingAttack ?? iconWeapon;
                case OptDeadlyKeen:
                case OptDeadlyBludgeoning:
                case OptDeadlyColdIron:
                case OptDeadlyPiercing:
                case OptDeadlySilver:
                case OptDeadlySlashing:
                    return iconDeadlyKeen ?? iconWeapon;
                case OptNormalizeAttack:
                case OptNormalizeSave:
                case OptNormalizeSkill:
                case OptNormalizeOther:
                    return iconNormalize ?? iconArmor;
                case OptViciousAccuracy:
                    return iconViciousAccuracy ?? iconWeapon;
                case OptSuperiorReflexes:
                    return iconSuperiorReflexes ?? iconFast ?? iconWeapon;
                case OptVigorStr:
                case OptVigorDex:
                case OptVigorCon:
                case OptVigorInt:
                case OptVigorWis:
                case OptVigorCha:
                    return iconSupplyVigor ?? iconArmor;
                default:
                    if (IsFocusEffect(effectId))
                    {
                        if (SkillFocusIcons.TryGetValue(effectId, out var skIcon) && skIcon != null)
                            return skIcon;
                        return iconSkillFocusDefault ?? iconWeapon;
                    }
                    return iconWeapon;
            }
        }

        private static Sprite TryLoadIcon(BlueprintsCache cache, string guidStr)
        {
            if (cache == null || string.IsNullOrEmpty(guidStr)) return null;
            try
            {
                var bp = cache.Load(BlueprintGuid.Parse(guidStr));
                if (bp is BlueprintUnitFact uf && uf.Icon != null) return uf.Icon;
                if (bp is BlueprintAbility ab && ab.Icon != null) return ab.Icon;
                if (bp is BlueprintActivatableAbility aa && aa.Icon != null) return aa.Icon;
            }
            catch { }
            return null;
        }

        private static void EnsureIconsLoaded(BlueprintsCache cache)
        {
            if (cache == null) return;
            if (iconWeapon == null) iconWeapon = TryLoadIcon(cache, MagicWeaponGreaterId);
            if (iconArmor == null) iconArmor = TryLoadIcon(cache, MagicalVestmentId);
            if (iconFast == null) iconFast = TryLoadIcon(cache, ExpeditiousRetreatId);
            if (iconSlow == null) iconSlow = TryLoadIcon(cache, SlowId);
            if (iconStr == null) iconStr = TryLoadIcon(cache, BullsStrengthId);
            if (iconDex == null) iconDex = TryLoadIcon(cache, CatsGraceId);
            if (iconCon == null) iconCon = TryLoadIcon(cache, BearsEnduranceId);
            if (iconInt == null) iconInt = TryLoadIcon(cache, FoxsCunningId);
            if (iconWis == null) iconWis = TryLoadIcon(cache, OwlsWisdomId);
            if (iconCha == null) iconCha = TryLoadIcon(cache, EaglesSplendorId);

            if (iconEnergyAcid == null)
            {
                try { iconEnergyAcid = PsychicOriginalIcons.Load("CorrosiveWeapon"); } catch { }
                if (iconEnergyAcid == null)
                    iconEnergyAcid = TryLoadIcon(cache, SorcerousClawsCorrosiveId) ?? TryLoadIcon(cache, AcidArrowId) ?? iconWeapon;
            }
            if (iconEnergyFire == null)
                iconEnergyFire = TryLoadIcon(cache, ArcaneWeaponFlamingChoiceId) ?? iconWeapon;
            if (iconEnergyCold == null)
                iconEnergyCold = TryLoadIcon(cache, ArcaneWeaponFrostChoiceId) ?? iconWeapon;
            if (iconEnergyElec == null)
                iconEnergyElec = TryLoadIcon(cache, ArcaneWeaponShockChoiceId) ?? iconWeapon;
            if (iconRavenousUnholy == null)
                iconRavenousUnholy = TryLoadIcon(cache, ArcaneWeaponUnholyChoiceId) ?? iconWeapon;
            if (iconCripple == null)
                iconCripple = TryLoadIcon(cache, BestowCurseId) ?? iconSlow;
            if (iconStaunch == null)
                iconStaunch = TryLoadIcon(cache, StunningBarrierId) ?? iconArmor;
            if (iconBleedingAttack == null)
            {
                try { iconBleedingAttack = PsychicOriginalIcons.Load("BleedingAttack"); } catch { }
                if (iconBleedingAttack == null) iconBleedingAttack = iconWeapon;
            }
            if (iconSkillFocusDefault == null)
                iconSkillFocusDefault = TryLoadIcon(cache, SkillFocusSelectionId) ?? TryLoadIcon(cache, SkillFocusPerceptionId) ?? iconInt;
            if (iconDeadlyKeen == null)
                iconDeadlyKeen = TryLoadIcon(cache, ArcaneWeaponKeenChoiceId) ?? iconWeapon;
            if (iconNormalize == null)
                iconNormalize = TryLoadIcon(cache, LawDomainBaseAbilityId) ?? iconArmor;
            if (iconViciousAccuracy == null)
                iconViciousAccuracy = TryLoadIcon(cache, TrueStrikeId) ?? iconWeapon;
            if (iconSuperiorReflexes == null)
            {
                try { iconSuperiorReflexes = PsychicOriginalIcons.Load("SuperiorReflexes"); } catch { }
                if (iconSuperiorReflexes == null)
                    iconSuperiorReflexes = TryLoadIcon(cache, CombatReflexesId) ?? iconFast ?? iconWeapon;
            }
            if (iconSupplyVigor == null)
                iconSupplyVigor = TryLoadIcon(cache, RestorationGreaterId) ?? iconArmor;
            if (iconEnergySonic == null)
            {
                try { iconEnergySonic = PsychicOriginalIcons.Load("SonicWeapon"); } catch { }
                if (iconEnergySonic == null) iconEnergySonic = iconWeapon;
            }
            if (iconEnergyForce == null)
            {
                try { iconEnergyForce = PsychicOriginalIcons.Load("ForceWeapon"); } catch { }
                if (iconEnergyForce == null) iconEnergyForce = iconWeapon;
            }

            if (SkillFocusIcons.Count == 0)
            {
                void MapSkill(string optId, string featGuid)
                {
                    var s = TryLoadIcon(cache, featGuid) ?? iconSkillFocusDefault;
                    if (s != null) SkillFocusIcons[optId] = s;
                }
                MapSkill(OptFocusAthletics, SkillFocusAthleticsId);
                MapSkill(OptFocusMobility, SkillFocusMobilityId);
                MapSkill(OptFocusThievery, SkillFocusThieveryId);
                MapSkill(OptFocusStealth, SkillFocusStealthId);
                MapSkill(OptFocusKnowledgeArcana, SkillFocusKnowledgeArcanaId);
                MapSkill(OptFocusKnowledgeWorld, SkillFocusKnowledgeWorldId);
                MapSkill(OptFocusLoreNature, SkillFocusLoreNatureId);
                MapSkill(OptFocusLoreReligion, SkillFocusLoreReligionId);
                MapSkill(OptFocusPerception, SkillFocusPerceptionId);
                MapSkill(OptFocusPersuasion, SkillFocusPersuasionId);
                MapSkill(OptFocusUMD, SkillFocusUMDId);
            }
        }

        private static void EnsureEffectFxMapLoaded(BlueprintsCache cache)
        {
            if (EffectFxMap.Count > 0 || cache == null) return;
            var f = new PsychicAssets(cache);
            PopulateEffectFxMap(
                cache,
                f.Native<BlueprintAbility>(MagicWeaponGreaterId),
                f.Native<BlueprintAbility>(MagicalVestmentId),
                f.Native<BlueprintAbility>(ExpeditiousRetreatId),
                f.Native<BlueprintAbility>(SlowId),
                f.Native<BlueprintAbility>(BullsStrengthId),
                f.Native<BlueprintAbility>(CatsGraceId),
                f.Native<BlueprintAbility>(BearsEnduranceId),
                f.Native<BlueprintAbility>(FoxsCunningId),
                f.Native<BlueprintAbility>(OwlsWisdomId),
                f.Native<BlueprintAbility>(EaglesSplendorId));
        }

        private static EnhanceFxSpec ExtractBuffFxOrFallback(BlueprintsCache cache, string buffGuid, EnhanceFxSpec fallback)
        {
            try
            {
                if (cache.Load(BlueprintGuid.Parse(buffGuid)) is BlueprintBuff buff
                    && buff.FxOnStart != null && !string.IsNullOrEmpty(buff.FxOnStart.AssetId))
                {
                    return new EnhanceFxSpec
                    {
                        CastFx = fallback?.CastFx != null ? new PrefabLink { AssetId = fallback.CastFx.AssetId } : null,
                        BuffFx = new PrefabLink { AssetId = buff.FxOnStart.AssetId }
                    };
                }
            }
            catch { }
            return fallback;
        }

        private static void PopulateEffectFxMap(
            BlueprintsCache cache,
            BlueprintAbility magicWeapon,
            BlueprintAbility magicalVestment,
            BlueprintAbility expRetreat,
            BlueprintAbility slow,
            BlueprintAbility bullsStr,
            BlueprintAbility catsGrace,
            BlueprintAbility bearsEnd,
            BlueprintAbility foxsCun,
            BlueprintAbility owlsWis,
            BlueprintAbility eaglesSpl)
        {
            var weaponFx = ExtractFxSpec(magicWeapon);
            var armorFx = ExtractFxSpec(magicalVestment);
            var fastFx = ExtractFxSpec(expRetreat);
            var slowFx = ExtractFxSpec(slow);
            var strFx = ExtractFxSpec(bullsStr);
            var dexFx = ExtractFxSpec(catsGrace);
            var conFx = ExtractFxSpec(bearsEnd);
            var intFx = ExtractFxSpec(foxsCun);
            var wisFx = ExtractFxSpec(owlsWis);
            var chaFx = ExtractFxSpec(eaglesSpl);

            EffectFxMap[OptEquipMain] = weaponFx;
            EffectFxMap[OptEquipOff] = weaponFx;
            EffectFxMap[OptNaturalDefense] = armorFx;
            EffectFxMap[OptEquipArmor] = armorFx;
            EffectFxMap[OptEquipShield] = armorFx;
            EffectFxMap[OptMoveFast] = fastFx;
            EffectFxMap[OptMoveSlow] = slowFx;
            EffectFxMap[OptPhysStr] = strFx;
            EffectFxMap[OptPhysDex] = dexFx;
            EffectFxMap[OptPhysCon] = conFx;
            EffectFxMap[OptMentalInt] = intFx;
            EffectFxMap[OptMentalWis] = wisFx;
            EffectFxMap[OptMentalCha] = chaFx;

            // Energy Enhancement: Arcane Weapon buff FX if available, else MagicWeaponGreater FX
            EffectFxMap[OptEnergyAcid] = weaponFx;
            EffectFxMap[OptEnergyFire] = ExtractBuffFxOrFallback(cache, ArcaneWeaponFlamingBuffId, weaponFx);
            EffectFxMap[OptEnergyCold] = ExtractBuffFxOrFallback(cache, ArcaneWeaponFrostBuffId, weaponFx);
            EffectFxMap[OptEnergyElec] = ExtractBuffFxOrFallback(cache, ArcaneWeaponShockBuffId, weaponFx);

            // Ravenous Weapon: Arcane Weapon Unholy buff FX if available, else MagicWeaponGreater FX
            var ravenousFx = ExtractBuffFxOrFallback(cache, ArcaneWeaponUnholyBuffId, weaponFx);
            EffectFxMap[OptRavenousVicious] = ravenousFx;
            EffectFxMap[OptRavenousMiss] = ravenousFx;

            // Cripple: Bestow Curse icon & FX
            var curseAbility = cache?.Load(BlueprintGuid.Parse(BestowCurseId)) as BlueprintAbility;
            var curseFx = curseAbility != null ? ExtractFxSpec(curseAbility) : slowFx;
            EffectFxMap[OptCripple] = curseFx;

            // Staunch Resistance: Stunning Barrier icon & FX
            var barrierAbility = cache?.Load(BlueprintGuid.Parse(StunningBarrierId)) as BlueprintAbility;
            var barrierFx = barrierAbility != null ? ExtractFxSpec(barrierAbility) : armorFx;
            EffectFxMap[OptStaunchFort] = barrierFx;
            EffectFxMap[OptStaunchRef] = barrierFx;
            EffectFxMap[OptStaunchWill] = barrierFx;

            // Enhance Focus: new procedural golden-cyan insight aura VFX
            var focusFx = new EnhanceFxSpec { CustomVfxKey = "EnhanceFocus" };
            EffectFxMap[OptFocusAthletics] = focusFx;
            EffectFxMap[OptFocusMobility] = focusFx;
            EffectFxMap[OptFocusThievery] = focusFx;
            EffectFxMap[OptFocusStealth] = focusFx;
            EffectFxMap[OptFocusKnowledgeArcana] = focusFx;
            EffectFxMap[OptFocusKnowledgeWorld] = focusFx;
            EffectFxMap[OptFocusLoreNature] = focusFx;
            EffectFxMap[OptFocusLoreReligion] = focusFx;
            EffectFxMap[OptFocusPerception] = focusFx;
            EffectFxMap[OptFocusPersuasion] = focusFx;
            EffectFxMap[OptFocusUMD] = focusFx;

            // Ragged Edges: new procedural crimson bleed slash/ember VFX
            EffectFxMap[OptRaggedEdges] = new EnhanceFxSpec { CustomVfxKey = "RaggedEdges" };

            // Deadly Weapon: Arcane Weapon Keen buff FX if available, else MagicWeaponGreater FX
            var deadlyFx = ExtractBuffFxOrFallback(cache, ArcaneWeaponKeenBuffId, weaponFx);
            EffectFxMap[OptDeadlyKeen] = deadlyFx;
            EffectFxMap[OptDeadlyBludgeoning] = deadlyFx;
            EffectFxMap[OptDeadlyColdIron] = deadlyFx;
            EffectFxMap[OptDeadlyPiercing] = deadlyFx;
            EffectFxMap[OptDeadlySilver] = deadlyFx;
            EffectFxMap[OptDeadlySlashing] = deadlyFx;

            // Normalize: Touch of Law (LawDomainBaseAbility) icon & FX
            var lawAbility = cache?.Load(BlueprintGuid.Parse(LawDomainBaseAbilityId)) as BlueprintAbility;
            var normalizeFx = lawAbility != null ? ExtractFxSpec(lawAbility) : armorFx;
            EffectFxMap[OptNormalizeAttack] = normalizeFx;
            EffectFxMap[OptNormalizeSave] = normalizeFx;
            EffectFxMap[OptNormalizeSkill] = normalizeFx;
            EffectFxMap[OptNormalizeOther] = normalizeFx;

            // Vicious Accuracy: custom sharp amber-violet precision VFX
            EffectFxMap[OptViciousAccuracy] = new EnhanceFxSpec { CustomVfxKey = "ViciousAccuracy" };

            // Alternative Energy (Sonic / Force): MagicWeaponGreater FX
            EffectFxMap[OptEnergySonic] = weaponFx;
            EffectFxMap[OptEnergyForce] = weaponFx;

            // Superior Reflexes: new procedural electric gold/cyan spark VFX
            EffectFxMap[OptSuperiorReflexes] = new EnhanceFxSpec { CustomVfxKey = "SuperiorReflexes" };

            // Supply Vigor: Restoration Greater icon & FX
            var restAbility = cache?.Load(BlueprintGuid.Parse(RestorationGreaterId)) as BlueprintAbility;
            var vigorFx = restAbility != null ? ExtractFxSpec(restAbility) : armorFx;
            EffectFxMap[OptVigorStr] = vigorFx;
            EffectFxMap[OptVigorDex] = vigorFx;
            EffectFxMap[OptVigorCon] = vigorFx;
            EffectFxMap[OptVigorInt] = vigorFx;
            EffectFxMap[OptVigorWis] = vigorFx;
            EffectFxMap[OptVigorCha] = vigorFx;
        }

        private static EnhanceFxSpec ExtractFxSpec(BlueprintAbility donor)
        {
            var spec = new EnhanceFxSpec();
            if (donor == null) return spec;

            var castLink = FindFirstSpawnFxLink(donor);
            if (castLink != null && !string.IsNullOrEmpty(castLink.AssetId))
                spec.CastFx = new PrefabLink { AssetId = castLink.AssetId };

            var buffLink = FindFirstBuffFxLink(donor);
            if (buffLink != null && !string.IsNullOrEmpty(buffLink.AssetId))
                spec.BuffFx = new PrefabLink { AssetId = buffLink.AssetId };

            return spec;
        }

        private static PrefabLink FindFirstSpawnFxLink(BlueprintAbility ability)
        {
            if (ability == null) return null;
            var fx = ability.GetComponent<AbilitySpawnFx>();
            if (fx?.PrefabLink != null && !string.IsNullOrEmpty(fx.PrefabLink.AssetId))
                return fx.PrefabLink;

            var variants = ability.GetComponent<AbilityVariants>();
            if (variants?.Variants != null)
            {
                foreach (var v in variants.Variants)
                {
                    if (v == null) continue;
                    var vfx = v.GetComponent<AbilitySpawnFx>();
                    if (vfx?.PrefabLink != null && !string.IsNullOrEmpty(vfx.PrefabLink.AssetId))
                        return vfx.PrefabLink;
                }
            }
            return null;
        }

        private static PrefabLink FindFirstBuffFxLink(BlueprintAbility ability)
        {
            if (ability == null) return null;
            var link = FindFirstBuffFxInActions(ability.GetComponent<AbilityEffectRunAction>()?.Actions);
            if (link != null) return link;

            var variants = ability.GetComponent<AbilityVariants>();
            if (variants?.Variants != null)
            {
                foreach (var v in variants.Variants)
                {
                    if (v == null) continue;
                    link = FindFirstBuffFxInActions(v.GetComponent<AbilityEffectRunAction>()?.Actions);
                    if (link != null) return link;
                }
            }
            return null;
        }

        private static PrefabLink FindFirstBuffFxInActions(ActionList actionList)
        {
            if (actionList?.Actions == null) return null;
            foreach (var action in actionList.Actions)
            {
                if (action == null) continue;
                if (action is ContextActionApplyBuff apply && apply.Buff?.FxOnStart != null && !string.IsNullOrEmpty(apply.Buff.FxOnStart.AssetId))
                    return apply.Buff.FxOnStart;
                if (action is ContextActionConditionalSaved saved)
                {
                    var found = FindFirstBuffFxInActions(saved.Failed) ?? FindFirstBuffFxInActions(saved.Succeed);
                    if (found != null) return found;
                }
                else if (action is ContextActionSavingThrow st)
                {
                    var found = FindFirstBuffFxInActions(st.Actions);
                    if (found != null) return found;
                }
            }
            return null;
        }

        internal static EnhanceFxSpec GetEffectFx(string effectId)
        {
            if (string.IsNullOrEmpty(effectId)) return null;
            return EffectFxMap.TryGetValue(effectId, out var spec) ? spec : null;
        }

        internal static void SpawnEffectCastFx(string effectId, UnitEntityData target)
        {
            if (target?.View == null || target.Descriptor?.State?.IsDead == true) return;
            var spec = GetEffectFx(effectId);
            if (spec == null) return;

            if (!string.IsNullOrEmpty(spec.CustomVfxKey))
            {
                SpawnCustomCastVfx(spec.CustomVfxKey, target);
                return;
            }

            var link = spec.CastFx;
            if (link == null || string.IsNullOrEmpty(link.AssetId)) return;
            try
            {
                var prefab = link.Load();
                if (prefab != null)
                    FxHelper.SpawnFxOnUnit(prefab, target.View);
            }
            catch { }
        }

        private static Material s_CustomParticleMat;

        private static Material GetCustomParticleMaterial()
        {
            if (s_CustomParticleMat != null) return s_CustomParticleMat;
            try
            {
                var shader = Shader.Find("Particles/Standard Unlit")
                             ?? Shader.Find("Legacy Shaders/Particles/Additive")
                             ?? Shader.Find("Sprites/Default");
                if (shader == null) return null;
                var mat = new Material(shader);
                mat.hideFlags = HideFlags.HideAndDontSave;
                // Generate a soft radial glow texture
                const int size = 32;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                float half = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                        float a = Mathf.Pow(1f - d, 2.2f);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();
                mat.mainTexture = tex;
                s_CustomParticleMat = mat;
                return mat;
            }
            catch { return null; }
        }

        private static ParticleSystem CreateChildParticleSystem(Transform parent, string name, Material mat)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            var ps = child.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && mat != null)
            {
                renderer.sharedMaterial = mat;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
            return ps;
        }

        internal static void SpawnCustomCastVfx(string vfxKey, UnitEntityData target)
        {
            if (target?.View == null) return;
            try
            {
                var mat = GetCustomParticleMaterial();
                if (mat == null) return;

                var root = new GameObject("CotW_CustomCastVfx_" + vfxKey);
                root.transform.position = target.View.transform.position + Vector3.up * 1.15f;

                if (vfxKey == "EnhanceFocus")
                {
                    // Ascending golden-cyan insight burst
                    var ps = CreateChildParticleSystem(root.transform, "FocusBurst", mat);
                    var main = ps.main;
                    main.loop = false;
                    main.duration = 0.9f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.9f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.9f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1.0f, 0.90f, 0.45f, 0.95f),
                        new Color(0.35f, 0.92f, 1.0f, 0.90f));
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.maxParticles = 48;

                    var em = ps.emission;
                    em.rateOverTime = 0f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 0.55f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.94f, 0.6f), 0f), new GradientColorKey(new Color(0.35f, 0.9f, 1f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                }
                else if (vfxKey == "RaggedEdges")
                {
                    // Crimson slashing droplets burst
                    var ps = CreateChildParticleSystem(root.transform, "BleedBurst", mat);
                    var main = ps.main;
                    main.loop = false;
                    main.duration = 0.7f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.0f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
                    main.gravityModifier = 0.6f;
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(0.95f, 0.12f, 0.12f, 0.95f),
                        new Color(0.55f, 0.02f, 0.05f, 0.95f));
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.maxParticles = 40;

                    var em = ps.emission;
                    em.rateOverTime = 0f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.4f;

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.2f, 0.15f), 0f), new GradientColorKey(new Color(0.45f, 0.02f, 0.04f), 1f) },
                        new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                }
                else if (vfxKey == "ViciousAccuracy")
                {
                    // Sharp amber-violet precision burst
                    var ps = CreateChildParticleSystem(root.transform, "PrecisionBurst", mat);
                    var main = ps.main;
                    main.loop = false;
                    main.duration = 0.65f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.60f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1.0f, 0.72f, 0.22f, 0.95f),
                        new Color(0.75f, 0.30f, 0.95f, 0.90f));
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.maxParticles = 36;

                    var em = ps.emission;
                    em.rateOverTime = 0f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 0.45f;

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.78f, 0.30f), 0f), new GradientColorKey(new Color(0.72f, 0.28f, 0.95f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                }
                else if (vfxKey == "SuperiorReflexes")
                {
                    // Quick electric gold-cyan radial spark burst
                    var ps = CreateChildParticleSystem(root.transform, "ReflexBurst", mat);
                    var main = ps.main;
                    main.loop = false;
                    main.duration = 0.55f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.50f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.09f, 0.19f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1.0f, 0.96f, 0.40f, 0.95f),
                        new Color(0.25f, 0.95f, 1.0f, 0.95f));
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.maxParticles = 40;

                    var em = ps.emission;
                    em.rateOverTime = 0f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 0.50f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.98f, 0.55f), 0f), new GradientColorKey(new Color(0.2f, 0.95f, 1f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                }

                UnityEngine.Object.Destroy(root, 2.0f);
            }
            catch { }
        }

        internal static GameObject SpawnCustomBuffVfx(string vfxKey, UnitEntityData target)
        {
            if (target?.View == null) return null;
            try
            {
                var mat = GetCustomParticleMaterial();
                if (mat == null) return null;

                var root = new GameObject("CotW_CustomBuffVfx_" + vfxKey);
                root.transform.SetParent(target.View.transform, false);
                root.transform.localPosition = Vector3.up * 0.15f;

                if (vfxKey == "EnhanceFocus")
                {
                    // Gentle orbiting/rising golden-cyan insight motes
                    var ps = CreateChildParticleSystem(root.transform, "FocusAura", mat);
                    var main = ps.main;
                    main.loop = true;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.0f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.20f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1.0f, 0.88f, 0.40f, 0.75f),
                        new Color(0.38f, 0.88f, 1.0f, 0.70f));
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.maxParticles = 24;

                    var em = ps.emission;
                    em.rateOverTime = 8f;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 0.55f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.92f, 0.55f), 0f), new GradientColorKey(new Color(0.4f, 0.9f, 1f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.3f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                    return root;
                }
                if (vfxKey == "RaggedEdges")
                {
                    // Subtle crimson jagged embers swirling near waist/weapon height
                    root.transform.localPosition = Vector3.up * 0.95f;
                    var ps = CreateChildParticleSystem(root.transform, "RaggedAura", mat);
                    var main = ps.main;
                    main.loop = true;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.gravityModifier = 0.15f;
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(0.95f, 0.10f, 0.10f, 0.85f),
                        new Color(0.50f, 0.02f, 0.05f, 0.80f));
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.maxParticles = 20;

                    var em = ps.emission;
                    em.rateOverTime = 10f;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Sphere;
                    shape.radius = 0.5f;

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.18f, 0.12f), 0f), new GradientColorKey(new Color(0.42f, 0.02f, 0.04f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.25f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                    return root;
                }
                if (vfxKey == "ViciousAccuracy")
                {
                    // Subtle amber-violet targeting motes around weapon/torso height
                    root.transform.localPosition = Vector3.up * 1.05f;
                    var ps = CreateChildParticleSystem(root.transform, "PrecisionAura", mat);
                    var main = ps.main;
                    main.loop = true;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.3f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1.0f, 0.74f, 0.25f, 0.85f),
                        new Color(0.74f, 0.32f, 0.95f, 0.80f));
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.maxParticles = 20;

                    var em = ps.emission;
                    em.rateOverTime = 8f;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 0.52f;

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.80f, 0.32f), 0f), new GradientColorKey(new Color(0.70f, 0.28f, 0.95f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.88f, 0.3f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                    return root;
                }
                if (vfxKey == "SuperiorReflexes")
                {
                    // Brisk electric gold-cyan sparks around feet/waist
                    root.transform.localPosition = Vector3.up * 0.45f;
                    var ps = CreateChildParticleSystem(root.transform, "ReflexAura", mat);
                    var main = ps.main;
                    main.loop = true;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.80f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f);
                    main.startColor = new ParticleSystem.MinMaxGradient(
                        new Color(1.0f, 0.94f, 0.38f, 0.85f),
                        new Color(0.28f, 0.92f, 1.0f, 0.85f));
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.maxParticles = 24;

                    var em = ps.emission;
                    em.rateOverTime = 12f;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Circle;
                    shape.radius = 0.58f;
                    shape.rotation = new Vector3(-90f, 0f, 0f);

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(
                        new[] { new GradientColorKey(new Color(1f, 0.96f, 0.52f), 0f), new GradientColorKey(new Color(0.25f, 0.94f, 1f), 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.2f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    ps.Play();
                    return root;
                }

                UnityEngine.Object.Destroy(root);
                return null;
            }
            catch { return null; }
        }

        internal static readonly StatType[] AllSkills =
        {
            StatType.SkillAthletics, StatType.SkillMobility, StatType.SkillThievery, StatType.SkillStealth,
            StatType.SkillKnowledgeArcana, StatType.SkillKnowledgeWorld, StatType.SkillLoreNature, StatType.SkillLoreReligion,
            StatType.SkillPerception, StatType.SkillPersuasion, StatType.SkillUseMagicDevice
        };

        internal static bool IsEquipmentEffect(string effectId)
            => effectId == OptEquipMain || effectId == OptEquipOff || effectId == OptEquipArmor || effectId == OptEquipShield || effectId == OptNaturalDefense;

        internal static bool IsWeaponEffect(string effectId)
            => effectId == OptEquipMain || effectId == OptEquipOff || IsEnergyEffect(effectId)
               || effectId == OptRaggedEdges || effectId == OptRavenousVicious || effectId == OptRavenousMiss
               || GetEffectGroup(effectId) == "DeadlyWeapon" || effectId == OptViciousAccuracy;

        internal static bool IsDeadlyDrEffect(string effectId)
            => effectId == OptDeadlyBludgeoning || effectId == OptDeadlyColdIron
               || effectId == OptDeadlyPiercing || effectId == OptDeadlySilver || effectId == OptDeadlySlashing;

        internal static bool IsNormalizeEffect(string effectId)
            => GetEffectGroup(effectId) == "Normalize";

        internal static string GetNormalizeFlagForEffect(string effectId)
        {
            switch (effectId)
            {
                case OptNormalizeAttack: return "NormExtraAttack";
                case OptNormalizeSave: return "NormExtraSave";
                case OptNormalizeSkill: return "NormExtraSkill";
                case OptNormalizeOther: return "NormExtraOther";
                default: return "";
            }
        }

        internal static int GetDeadlyWeaponConfirmBonus(int cl) => Math.Max(0, cl / 3);

        internal static int GetNormalizeMaxChoices(int cl) => Math.Min(4, 1 + Math.Max(0, cl) / 5);

        internal static PhysicalDamageForm GetDeadlyDrForm(string effectId)
        {
            switch (effectId)
            {
                case OptDeadlyBludgeoning: return PhysicalDamageForm.Bludgeoning;
                case OptDeadlyPiercing: return PhysicalDamageForm.Piercing;
                case OptDeadlySlashing: return PhysicalDamageForm.Slashing;
                default: return 0;
            }
        }

        internal static PhysicalDamageMaterial GetDeadlyDrMaterial(string effectId)
        {
            switch (effectId)
            {
                case OptDeadlyColdIron: return PhysicalDamageMaterial.ColdIron;
                case OptDeadlySilver: return PhysicalDamageMaterial.Silver;
                default: return 0;
            }
        }

        internal static bool IsArmorEffect(string effectId)
            => effectId == OptEquipArmor || effectId == OptEquipShield;

        internal static bool IsEnergyEffect(string effectId)
            => effectId == OptEnergyAcid || effectId == OptEnergyFire || effectId == OptEnergyCold
               || effectId == OptEnergyElec || effectId == OptEnergySonic || effectId == OptEnergyForce;

        internal static bool IsAbilityScoreEffect(string effectId)
        {
            string g = GetEffectGroup(effectId);
            return g == "Mental" || g == "Physical";
        }

        internal static bool IsVigorEffect(string effectId)
            => GetEffectGroup(effectId) == "Vigor";

        internal static int GetSuperiorReflexesBonus(int cl)
            => cl >= 5 ? 2 + (cl - 5) / 4 : 1;

        internal static int GetSupplyVigorValue(int cl)
            => 2 + 2 * (Math.Max(0, cl) / 7);

        internal static StatType GetAbilityStatForEffect(string effectId)
        {
            switch (effectId)
            {
                case OptPhysStr:
                case OptVigorStr:
                    return StatType.Strength;
                case OptPhysDex:
                case OptVigorDex:
                    return StatType.Dexterity;
                case OptPhysCon:
                case OptVigorCon:
                    return StatType.Constitution;
                case OptMentalInt:
                case OptVigorInt:
                    return StatType.Intelligence;
                case OptMentalWis:
                case OptVigorWis:
                    return StatType.Wisdom;
                case OptMentalCha:
                case OptVigorCha:
                    return StatType.Charisma;
                default:
                    return StatType.Unknown;
            }
        }

        internal static bool IsFocusEffect(string effectId)
            => GetEffectGroup(effectId) == "Focus";

        internal static StatType GetFocusSkillStat(string effectId)
        {
            switch (effectId)
            {
                case OptFocusAthletics: return StatType.SkillAthletics;
                case OptFocusMobility: return StatType.SkillMobility;
                case OptFocusThievery: return StatType.SkillThievery;
                case OptFocusStealth: return StatType.SkillStealth;
                case OptFocusKnowledgeArcana: return StatType.SkillKnowledgeArcana;
                case OptFocusKnowledgeWorld: return StatType.SkillKnowledgeWorld;
                case OptFocusLoreNature: return StatType.SkillLoreNature;
                case OptFocusLoreReligion: return StatType.SkillLoreReligion;
                case OptFocusPerception: return StatType.SkillPerception;
                case OptFocusPersuasion: return StatType.SkillPersuasion;
                case OptFocusUMD: return StatType.SkillUseMagicDevice;
                default: return StatType.Unknown;
            }
        }

        internal static DamageEnergyType GetEnergyDamageType(string effectId)
        {
            switch (effectId)
            {
                case OptEnergyAcid: return DamageEnergyType.Acid;
                case OptEnergyFire: return DamageEnergyType.Fire;
                case OptEnergyCold: return DamageEnergyType.Cold;
                case OptEnergyElec: return DamageEnergyType.Electricity;
                case OptEnergySonic: return DamageEnergyType.Sonic;
                default: return DamageEnergyType.Fire;
            }
        }

        internal static BlueprintWeaponEnchantment GetEnergyEnchantment(string effectId)
        {
            switch (effectId)
            {
                case OptEnergyAcid: return CorrosiveEnchant;
                case OptEnergyFire: return FlamingEnchant;
                case OptEnergyCold: return FrostEnchant;
                case OptEnergyElec: return ShockEnchant;
                default: return null;
            }
        }

        internal static string GetEffectGroup(string effectId)
        {
            switch (effectId)
            {
                case OptEquipMain:
                case OptEquipOff:
                case OptNaturalDefense:
                case OptEquipArmor:
                case OptEquipShield:
                    return "Equip";
                case OptMoveFast:
                case OptMoveSlow:
                    return "Move";
                case OptMentalInt:
                case OptMentalWis:
                case OptMentalCha:
                    return "Mental";
                case OptPhysStr:
                case OptPhysDex:
                case OptPhysCon:
                    return "Physical";
                case OptEnergyAcid:
                case OptEnergyFire:
                case OptEnergyCold:
                case OptEnergyElec:
                case OptEnergySonic:
                case OptEnergyForce:
                    return "Energy";
                case OptCripple:
                    return "Cripple";
                case OptFocusAthletics:
                case OptFocusMobility:
                case OptFocusThievery:
                case OptFocusStealth:
                case OptFocusKnowledgeArcana:
                case OptFocusKnowledgeWorld:
                case OptFocusLoreNature:
                case OptFocusLoreReligion:
                case OptFocusPerception:
                case OptFocusPersuasion:
                case OptFocusUMD:
                    return "Focus";
                case OptRaggedEdges:
                    return "RaggedEdges";
                case OptRavenousVicious:
                case OptRavenousMiss:
                    return "Ravenous";
                case OptStaunchFort:
                case OptStaunchRef:
                case OptStaunchWill:
                    return "Staunch";
                case OptDeadlyKeen:
                case OptDeadlyBludgeoning:
                case OptDeadlyColdIron:
                case OptDeadlyPiercing:
                case OptDeadlySilver:
                case OptDeadlySlashing:
                    return "DeadlyWeapon";
                case OptNormalizeAttack:
                case OptNormalizeSave:
                case OptNormalizeSkill:
                case OptNormalizeOther:
                    return "Normalize";
                case OptViciousAccuracy:
                    return "ViciousAccuracy";
                case OptSuperiorReflexes:
                    return "SuperiorReflexes";
                case OptVigorStr:
                case OptVigorDex:
                case OptVigorCon:
                case OptVigorInt:
                case OptVigorWis:
                case OptVigorCha:
                    return "Vigor";
                default:
                    return "";
            }
        }

        internal static bool IsSameEffectGroup(string effectA, string effectB)
        {
            string ga = GetEffectGroup(effectA);
            return !string.IsNullOrEmpty(ga) && ga == GetEffectGroup(effectB);
        }

        internal static bool IsDebuffEffect(string effectId)
            => effectId == OptMoveSlow || effectId == OptCripple;

        internal static int GetEquipmentEnhancementBonus(UnitDescriptor caster, int cl)
        {
            int bonus = Math.Min(5, 1 + Math.Max(0, cl) / 5);
            if (caster != null && GreaterTalent != null && caster.HasFact(GreaterTalent))
                bonus += 1;
            return Math.Max(1, Math.Min(6, bonus));
        }

        internal static int GetAbilityScoreBonus(int cl) => 2 + 2 * (Math.Max(0, cl) / 7);

        internal static int GetSpeedStep(int cl) => Math.Min(5, 1 + Math.Max(0, cl) / 5);

        internal static int GetEnergyBonusDamage(int cl) => Math.Max(0, cl / 2);

        internal static int GetCripplePenalty(int cl) => 1 + Math.Max(0, cl) / 5;

        internal static int GetFocusBonus(int cl) => 5 + Math.Max(0, cl) / 4;

        internal static int GetRaggedEdgesBleed(int cl, bool empowered)
            => empowered ? Math.Max(1, cl) : Math.Max(1, cl / 2);

        internal static int GetRavenousMissDice(int cl) => 1 + Math.Max(0, cl) / 4;

        internal static int GetStaunchBonus(int cl) => Math.Min(5, 2 + Math.Max(0, cl) / 5);

        internal static Feet GetMassRadius(BlueprintAbility bp, bool hasReach, AbilityData ability = null, UnitDescriptor caster = null)
        {
            AbilityRange range = ability?.Range ?? bp?.Range ?? AbilityRange.Close;
            if (range == AbilityRange.Personal)
            {
                range = AbilityRange.Close;
                var unit = caster ?? ability?.Caster;
                if (unit != null && RangedEnhancementTalent != null)
                {
                    int steps = unit.GetFact(RangedEnhancementTalent)?.GetRank() ?? 0;
                    for (int i = 0; i < steps; i++)
                    {
                        if (range == AbilityRange.Close) range = AbilityRange.Medium;
                        else if (range == AbilityRange.Medium) range = AbilityRange.Long;
                    }
                }
            }
            if (hasReach && (range == AbilityRange.Touch || range == AbilityRange.Close || range == AbilityRange.Medium))
                range++;

            switch (range)
            {
                case AbilityRange.Close: return new Feet(30);
                case AbilityRange.Medium: return new Feet(40);
                case AbilityRange.Long: return new Feet(50);
                case AbilityRange.Custom: return bp != null ? bp.CustomRange : new Feet(30);
                default: return bp != null ? bp.GetRange(hasReach, ability) : new Feet(30);
            }
        }

        // ---------- Recipe Helpers ----------

        internal static SphereAbilityRecipe CreateDefaultRecipe()
        {
            return new SphereAbilityRecipe
            {
                SphereId = SphereIds.Enhancement,
                TemplateKey = "Enhance"
            };
        }

        internal static void NormalizeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return;
            recipe.SphereId = SphereIds.Enhancement;
            recipe.TemplateKey = "Enhance";

            string e1 = recipe.GetSelection("Effect1", "");
            if (recipe.HasFlag("NaturalArmor") && IsArmorEffect(e1) && HasEffectUnlocked(unit, OptNaturalDefense))
                e1 = OptNaturalDefense;
            if (!string.IsNullOrEmpty(e1) && !HasEffectUnlocked(unit, e1))
                e1 = "";
            recipe.SetSelection("Effect1", e1);

            bool hasDual = unit != null && DualTalent != null && unit.HasFact(DualTalent);
            string e2 = recipe.GetSelection("Effect2", "");
            if (recipe.HasFlag("NaturalArmor") && IsArmorEffect(e2) && HasEffectUnlocked(unit, OptNaturalDefense))
                recipe.SetSelection("Effect2", e2 = OptNaturalDefense);
            if (!hasDual || string.IsNullOrEmpty(e1) || string.IsNullOrEmpty(e2) || e2 == e1
                || !HasEffectUnlocked(unit, e2) || !IsSameEffectGroup(e1, e2))
            {
                recipe.SetSelection("Effect2", "");
            }

            if (unit == null || MassTalent == null || !unit.HasFact(MassTalent))
            {
                recipe.SetFlag("Mass", false);
                recipe.SetFlag("MassEnemies", false);
            }
            else if (!recipe.HasFlag("Mass"))
            {
                recipe.SetFlag("MassEnemies", false);
            }

            if (!recipe.HasFlag("Mass")) recipe.SetFlag("MassBoth", false);
            else if (recipe.HasFlag("MassBoth")) recipe.SetFlag("MassEnemies", false);
            recipe.TemplateKey = recipe.HasFlag("Mass") ? "EnhanceMass" : "Enhance";

            bool hasDeep = unit != null && DeepTalent != null && unit.HasFact(DeepTalent);
            if (!hasDeep)
                recipe.SetFlag("DeepTwoRounds", false);

            if (recipe.HasFlag("DeepTwoRounds") && recipe.HasFlag("NoConcentration"))
                recipe.SetFlag("NoConcentration", false);

            bool hasNatural = unit != null && NaturalEnhancementTalent != null && unit.HasFact(NaturalEnhancementTalent);
            bool hasWeapon = IsWeaponEffect(e1) || (!string.IsNullOrEmpty(e2) && IsWeaponEffect(e2));
            recipe.SetFlag("NaturalWeapon", hasNatural && hasWeapon);
            recipe.SetFlag("NaturalArmor", false);

            bool hasRagged = e1 == OptRaggedEdges || e2 == OptRaggedEdges;
            if (!hasRagged)
                recipe.SetFlag("RaggedEdgesSP", false);

            bool hasInherentTalent = unit != null && InherentEnhancementTalent != null && unit.HasFact(InherentEnhancementTalent)
                                     && SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) >= 17;
            bool hasAbilityScore = IsAbilityScoreEffect(e1) || (!string.IsNullOrEmpty(e2) && IsAbilityScoreEffect(e2));
            if (!hasInherentTalent || !hasAbilityScore)
                recipe.SetFlag("InherentSP", false);
            if (recipe.HasFlag("InherentSP"))
            {
                recipe.SetFlag("NoConcentration", false);
                recipe.SetFlag("DeepTwoRounds", false);
            }

            bool hasNorm = IsNormalizeEffect(e1) || (!string.IsNullOrEmpty(e2) && IsNormalizeEffect(e2));
            if (!hasNorm)
            {
                recipe.SetFlag("NormExtraAttack", false);
                recipe.SetFlag("NormExtraSave", false);
                recipe.SetFlag("NormExtraSkill", false);
                recipe.SetFlag("NormExtraOther", false);
            }
            else
            {
                int cl = unit != null ? SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) : 1;
                int maxChoices = GetNormalizeMaxChoices(cl);
                int used = 0;
                if (IsNormalizeEffect(e1)) used++;
                if (!string.IsNullOrEmpty(e2) && IsNormalizeEffect(e2)) used++;

                string[] normOpts = { OptNormalizeAttack, OptNormalizeSave, OptNormalizeSkill, OptNormalizeOther };
                foreach (var nopt in normOpts)
                {
                    string flag = GetNormalizeFlagForEffect(nopt);
                    if (string.IsNullOrEmpty(flag)) continue;
                    if (e1 == nopt || e2 == nopt || !recipe.HasFlag(flag))
                    {
                        recipe.SetFlag(flag, false);
                        continue;
                    }
                    if (used >= maxChoices)
                    {
                        recipe.SetFlag(flag, false);
                    }
                    else
                    {
                        used++;
                    }
                }
            }
        }

        internal static SphereAbilityRecipe ResolveRecipe(UnitDescriptor unit, BlueprintAbility ability, string fallbackEffectId = OptEquipMain)
        {
            if (unit?.Unit != null && ability != null)
            {
                var comp = ability.GetComponent<SphereAbilityComponent>();
                if (comp != null && comp.IsCustomRegisteredSlot)
                {
                    var reg = unit.Unit.Get<UnitPartSpheres>()?.FindRegisteredSpell(ability.AssetGuid);
                    if (reg != null)
                    {
                        var r = reg.GetEffectiveRecipe().Clone();
                        NormalizeRecipe(unit, r);
                        return r;
                    }
                }
            }

            var fb = CreateDefaultRecipe();
            fb.SetSelection("Effect1", string.IsNullOrEmpty(fallbackEffectId) ? OptEquipMain : fallbackEffectId);
            NormalizeRecipe(unit, fb);
            return fb;
        }

        internal static int CalculateRecipeCost(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return 0;
            int cost = 0;
            if (recipe.HasFlag("NoConcentration")) cost += 1;
            if (recipe.HasFlag("Mass")) cost += 1;
            if (recipe.HasFlag("RaggedEdgesSP")) cost += 1;
            if (recipe.HasFlag("InherentSP")) cost += 1;
            string e2 = recipe.GetSelection("Effect2", "");
            if (!string.IsNullOrEmpty(e2)) cost += 1;
            return cost;
        }

        internal static string DescribeDuration(UnitDescriptor unit, SphereAbilityRecipe recipe, int cl)
        {
            bool hasDeep = unit != null && DeepTalent != null && unit.HasFact(DeepTalent);
            bool hasGreater = unit != null && GreaterTalent != null && unit.HasFact(GreaterTalent);
            string e1 = recipe?.GetSelection("Effect1", OptEquipMain) ?? OptEquipMain;
            string e2 = recipe?.GetSelection("Effect2", "") ?? "";
            bool hasEquip = IsEquipmentEffect(e1) || (!string.IsNullOrEmpty(e2) && IsEquipmentEffect(e2));

            if (recipe != null && recipe.HasFlag("InherentSP"))
                return $"{Math.Max(1, cl)} 轮（1 轮/CL，固有结附）";

            if (recipe != null && recipe.HasFlag("DeepTwoRounds") && hasDeep)
                return "2 轮（无需专注）";

            if (recipe != null && recipe.HasFlag("NoConcentration"))
            {
                if (hasEquip && hasGreater && hasDeep)
                    return $"{Math.Max(1, cl)} 小时（1 小时/CL，无需专注）";
                if ((hasEquip && hasGreater) || hasDeep)
                    return $"{Math.Max(1, cl) * 10} 分钟（10 分钟/CL，无需专注）";
                return $"{Math.Max(1, cl)} 分钟（1 分钟/CL，无需专注）";
            }

            return hasDeep
                ? "专注维持（停止专注后额外持续 2 轮）"
                : "专注维持";
        }

        internal static string DescribeEffectCurrentValue(UnitDescriptor unit, string effectId, int cl, SphereAbilityRecipe recipe = null)
        {
            switch (GetEffectGroup(effectId))
            {
                case "Equip":
                    return $"装备增强加值 +{GetEquipmentEnhancementBonus(unit, cl)}";
                case "Move":
                    if (effectId == OptMoveSlow)
                    {
                        int msd = unit != null ? SpheresRules.GetMSD(unit) : 11;
                        return $"移动速度减半（最低 5 尺），5 尺快步须灵巧对抗 MSD {msd}";
                    }
                    int spdStep = GetSpeedStep(cl);
                    return $"移速 +{spdStep * 10} 尺，灵巧/运动 +{spdStep * 2}";
                case "Mental":
                case "Physical":
                    return recipe?.HasFlag("InherentSP") == true
                        ? $"属性无类型加值 +{GetAbilityScoreBonus(cl)}（可与增强加值叠加）"
                        : $"属性增强加值 +{GetAbilityScoreBonus(cl)}";
                case "Energy":
                    if (effectId == OptEnergySonic)
                        return $"额外音波伤害 1d6 + {GetEnergyBonusDamage(cl)}";
                    if (effectId == OptEnergyForce)
                        return $"额外力场伤害 1d6 + {GetEnergyBonusDamage(cl)}";
                    return $"额外能量伤害 +{GetEnergyBonusDamage(cl)}";
                case "Cripple":
                    return $"所有 d20 检定 -{GetCripplePenalty(cl)}";
                case "Focus":
                    return $"技能增强加值 +{GetFocusBonus(cl)}";
                case "RaggedEdges":
                    bool emp = recipe?.HasFlag("RaggedEdgesSP") == true;
                    return $"出血伤害 {GetRaggedEdgesBleed(cl, emp)} 点/轮";
                case "Ravenous":
                    if (effectId == OptRavenousMiss)
                        return $"未命中造成 {GetRavenousMissDice(cl)}d6 无类型伤害";
                    return "获得恶毒武器附魔";
                case "Staunch":
                    return $"豁免无类型加值 +{GetStaunchBonus(cl)}";
                case "DeadlyWeapon":
                    if (effectId == OptDeadlyKeen)
                        return $"赋予锐锋（Keen），重击确认 +{GetDeadlyWeaponConfirmBonus(cl)}";
                    return $"攻击穿透 {EffectSubLabel(effectId)} 伤害减免";
                case "Normalize":
                    return $"可选 {GetNormalizeMaxChoices(cl)} 项 d20 检定（2d10 相加；双 1 为自然 1；双骰取高时 4d10 取高 2）";
                case "ViciousAccuracy":
                    return "攻击检定改掷 d24（21~24 不触发重击威胁）";
                case "SuperiorReflexes":
                {
                    int b = GetSuperiorReflexesBonus(cl);
                    return $"先攻 +{b}，额外借机攻击 +{b}，措手不及可进行借机攻击";
                }
                case "Vigor":
                {
                    int v = GetSupplyVigorValue(cl);
                    return $"忽略 {v} 点属性伤害/吸取/减值，并减免后续此类伤害/吸取 {v / 2} 点";
                }
                default:
                    return "";
            }
        }

        internal static string DescribeRecipe(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            var r = recipe?.Clone() ?? CreateDefaultRecipe();
            NormalizeRecipe(unit, r);
            int cl = SpheresRules.s_TooltipOverrideCL ?? (unit != null ? SpheresRules.GetSphereCasterLevel(unit, SphereIds.Enhancement) : 1);
            int cost = CalculateRecipeCost(unit, r);

            string e1 = r.GetSelection("Effect1", "");
            string e2 = r.GetSelection("Effect2", "");
            if (string.IsNullOrEmpty(e1))
            {
                return $"施法者等级：{cl}    消耗：{cost} SP\n" +
                       "• 请先在上方选择主结附效果（未选择时施放默认为强化主手武器）\n" +
                       $"• 当前数值：{DescribeEffectCurrentValue(unit, OptEquipMain, cl, r)}";
            }

            string effectsDesc = $"• 主效果：{EffectLabel(e1)} — {EffectFullDescription(e1)}";
            if (!string.IsNullOrEmpty(e2))
                effectsDesc += $"\n• 副效果（双重附魔）：{EffectLabel(e2)} — {EffectFullDescription(e2)}";

            var valueParts = new List<string>();
            string v1 = DescribeEffectCurrentValue(unit, e1, cl, r);
            if (!string.IsNullOrEmpty(v1))
                valueParts.Add(v1);
            if (!string.IsNullOrEmpty(e2))
            {
                string v2 = DescribeEffectCurrentValue(unit, e2, cl, r);
                if (!string.IsNullOrEmpty(v2) && !valueParts.Contains(v2))
                    valueParts.Add(v2);
            }

            string valueLine = valueParts.Count > 0 ? $"\n• 当前数值：{string.Join(" | ", valueParts)}" : "";

            return $"施法者等级：{cl}    消耗：{cost} SP\n" +
                   effectsDesc +
                   valueLine;
        }

        // ---------- Harmony Patches (Range scaling, Slow speed halving & 5ft-step AoO check) ----------

        [HarmonyPatch(typeof(Kingmaker.UI.MVVM._VM.Tooltip.Templates.TooltipTemplateAbility), "Prepare")]
        private static class EnhancementMassTooltipTargetPatch
        {
            private static readonly FieldInfo AbilityDataField = AccessTools.Field(
                typeof(Kingmaker.UI.MVVM._VM.Tooltip.Templates.TooltipTemplateAbility), "m_AbilityData");
            private static readonly FieldInfo TargetField = AccessTools.Field(
                typeof(Kingmaker.UI.MVVM._VM.Tooltip.Templates.TooltipTemplateAbility), "m_Target");

            private static void Postfix(object __instance)
            {
                if (__instance == null || AbilityDataField == null || TargetField == null) return;
                if (!(AbilityDataField.GetValue(__instance) is AbilityData abilityData)) return;
                var comp = abilityData.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Enhancement || abilityData.Caster == null) return;

                var recipe = ResolveRecipe(abilityData.Caster, abilityData.Blueprint);
                if (recipe == null || !recipe.HasFlag("Mass")) return;

                bool hasReach = abilityData.HasMetamagic(Metamagic.Reach);
                var radiusFeet = GetMassRadius(abilityData.Blueprint, hasReach, abilityData, abilityData.Caster);
                string side = recipe.HasFlag("MassBoth") ? "不分敌我" : recipe.HasFlag("MassEnemies") ? "敌人" : "盟友（含自身）";
                TargetField.SetValue(__instance, $"自身为中心 {radiusFeet.Value} 尺内的所有{side}");
            }
        }

        [HarmonyPatch(typeof(AbilityTargetsAround), nameof(AbilityTargetsAround.AoERadius), MethodType.Getter)]
        private static class EnhancementMassRadiusPatch
        {
            private static void Postfix(AbilityTargetsAround __instance, ref Feet __result)
            {
                var ownerBp = __instance?.OwnerBlueprint as BlueprintAbility;
                if (ownerBp == null) return;
                var comp = ownerBp.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Enhancement || comp.SlotShapeId != "EnhanceMass") return;

                var prop = Game.Instance?.SelectionCharacter?.SelectedUnit;
                var caster = prop != null ? prop.Value.Value : null;
                if (caster?.Descriptor == null) return;

                bool hasReach = false;
                var reg = caster.Get<UnitPartSpheres>()?.FindRegisteredSpell(ownerBp.AssetGuid);
                if (reg != null)
                    hasReach = reg.GetEffectiveRecipe().HasMetamagic(Metamagic.Reach);

                __result = GetMassRadius(ownerBp, hasReach, null, caster.Descriptor);
            }
        }

        [HarmonyPatch(typeof(AbilityTargetsAround), nameof(AbilityTargetsAround.Select))]
        private static class EnhancementMassSelectTargetsPatch
        {
            private static bool Prefix(AbilityTargetsAround __instance, AbilityExecutionContext context, TargetWrapper anchor, ref IEnumerable<TargetWrapper> __result)
            {
                var ownerBp = (__instance?.OwnerBlueprint as BlueprintAbility) ?? context?.AbilityBlueprint;
                if (ownerBp == null) return true;
                var comp = ownerBp.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Enhancement || comp.SlotShapeId != "EnhanceMass") return true;

                var caster = context?.MaybeCaster;
                if (caster?.Descriptor == null) return true;

                var recipe = ResolveRecipe(caster.Descriptor, ownerBp);
                string side = SphereRuntime.Side(recipe, true);
                bool hasReach = context.HasMetamagic(Metamagic.Reach);
                var radiusFeet = GetMassRadius(ownerBp, hasReach, context.SourceAbilityContext?.Ability, caster.Descriptor);

                var center = anchor.IsUnit ? anchor.Unit.EyePosition : caster.EyePosition;
                var around = GameHelper.GetTargetsAround(center, radiusFeet, checkLOS: true, includeDead: false);

                var selected = new List<TargetWrapper>();
                if (side != "Enemy")
                    selected.Add(new TargetWrapper(caster));

                foreach (var u in around)
                {
                    if (u == null || u == caster || u.Descriptor?.State?.IsDead != false) continue;
                    if (side == "Enemy" && !u.IsEnemy(caster)) continue;
                    if (side != "Enemy" && side != "Both" && !u.IsAlly(caster)) continue;
                    selected.Add(new TargetWrapper(u));
                }

                __result = selected;
                return false;
            }
        }

        [HarmonyPatch(typeof(AbilityData), nameof(AbilityData.Range), MethodType.Getter)]
        private static class EnhancementRangePatch
        {
            private static void Postfix(AbilityData __instance, ref AbilityRange __result)
            {
                var comp = __instance?.Blueprint?.GetComponent<SphereAbilityComponent>();
                if (comp == null || comp.SphereId != SphereIds.Enhancement) return;
                if (comp.SlotShapeId == "EnhanceMass" || __result == AbilityRange.Personal) return;
                var unit = __instance.Caster;
                if (unit == null || RangedEnhancementTalent == null) return;
                var fact = unit.GetFact(RangedEnhancementTalent);
                int steps = fact?.GetRank() ?? 0;
                if (steps <= 0) return;
                for (int i = 0; i < steps; i++)
                {
                    if (__result == AbilityRange.Close) __result = AbilityRange.Medium;
                    else if (__result == AbilityRange.Medium) __result = AbilityRange.Long;
                }
            }
        }

        [HarmonyPatch(typeof(ModifiableValueSpeed), "OnUpdate")]
        private static class EnhancementSpeedHalvedPatch
        {
            private static readonly PropertyInfo ModifiedValueProp = AccessTools.Property(typeof(ModifiableValue), nameof(ModifiableValue.ModifiedValue));

            private static void Postfix(ModifiableValueSpeed __instance)
            {
                var unit = __instance?.Owner?.Unit;
                if (unit == null) return;
                var part = unit.Get<UnitPartSphereMovementAlter>();
                if (part == null || !part.IsSlowed) return;

                int cur = __instance.ModifiedValue;
                int halved = Math.Max(5, cur / 2);
                ModifiedValueProp?.SetValue(__instance, halved, null);
            }
        }

        [HarmonyPatch(typeof(TurnController), "TickMovement")]
        private static class EnhancementSlowFiveFootStepPatch
        {
            private static readonly PropertyInfo ImmuneAoOProp = AccessTools.Property(typeof(TurnController), nameof(TurnController.ImmuneAttackOfOpportunityOnDisengage));

            private static void Postfix(TurnController __instance, UnitEntityData unit)
            {
                if (__instance == null || unit == null) return;
                if (!CombatController.IsInTurnBasedCombat()) return;
                if (!__instance.GetEnabledFiveFootStep(unit)) return;

                var part = unit.Get<UnitPartSphereMovementAlter>();
                if (part == null || !part.IsSlowed) return;

                if (__instance.GetMetersMovedByFiveFootStep(unit) <= 0.01f) return;

                int round = Game.Instance?.TurnBasedCombatController?.RoundNumber ?? 0;
                if (part.LastCheckedTurnRound != round)
                {
                    part.LastCheckedTurnRound = round;
                    int msd = part.SlowCasterMsd > 0 ? part.SlowCasterMsd : 11;
                    var check = new RuleSkillCheck(unit, StatType.SkillMobility, msd) { ShowAnyway = true };
                    bool success = Rulebook.Trigger(check).Success;
                    part.FiveFootStepProvoked = !success;
                    if (!success)
                    {
                        Game.Instance?.CombatEngagementController?.ProvokeAttackOfOpportunity(unit);
                    }
                }

                if (part.FiveFootStepProvoked)
                    ImmuneAoOProp?.SetValue(__instance, false, null);
            }
        }

        // ---------- Normalize (2d10 / 4d10 keep highest 2) & Vicious Accuracy (d24, no crit threat > 20) ----------

        internal static bool HasNormalizeCategory(UnitEntityData unit, RulebookEvent prevEvent)
        {
            var part = unit?.Get<UnitPartSphereNormalize>();
            if (part == null || !part.HasAny) return false;
            if (prevEvent is RuleAttackRoll) return part.AttackCount > 0;
            if (prevEvent is RuleSavingThrow) return part.SaveCount > 0;
            if (prevEvent is RuleSkillCheck) return part.SkillCount > 0;
            return part.OtherCount > 0;
        }

        private static bool HasViciousAccuracyAttack(RulebookEvent prevEvent)
        {
            if (!(prevEvent is RuleAttackRoll atk) || atk.Initiator == null || atk.Weapon == null) return false;
            var part = atk.Initiator.Get<UnitPartSphereViciousAccuracy>();
            if (part == null || !part.HasAny) return false;
            if (part.NaturalWeaponCount > 0 && atk.Weapon.Blueprint != null && (atk.Weapon.Blueprint.IsNatural || atk.Weapon.Blueprint.IsUnarmed))
                return true;
            if (part.PrimaryWeaponCount > 0)
            {
                var primary = atk.Initiator.Body?.PrimaryHand?.MaybeWeapon;
                if (primary == null && atk.Initiator.Body?.PrimaryHand?.MaybeShield?.WeaponComponent != null)
                    primary = atk.Initiator.Body.PrimaryHand.MaybeShield.WeaponComponent;
                if (ReferenceEquals(atk.Weapon, primary))
                    return true;
            }
            return false;
        }

        private static void EmitBattleLogMessage(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                EventBus.RaiseEvent<ILogMessageUIHandler>(h => h.HandleLogMessage(text));
            }
            catch { }
        }

        [HarmonyPatch(typeof(RuleRollDice), nameof(RuleRollDice.OnTrigger))]
        private static class EnhancementRollDicePatch
        {
            private static readonly FieldInfo ResultField = AccessTools.Field(typeof(RuleRollDice), "m_Result");
            private static readonly FieldInfo RerollAmountField = AccessTools.Field(typeof(RuleRollDice), "m_RerollAmount");
            private static readonly FieldInfo ResultOverrideField = AccessTools.Field(typeof(RuleRollDice), "ResultOverride");

            private static void Postfix(RuleRollDice __instance)
            {
                if (!(__instance is RuleRollD20 d20) || d20.IsFake || d20.Initiator == null) return;
                if (ResultOverrideField?.GetValue(d20) is int?)
                {
                    var ov = (int?)ResultOverrideField.GetValue(d20);
                    if (ov.HasValue) return;
                }

                var prev = Rulebook.CurrentContext?.PreviousEvent;

                bool isVicious = HasViciousAccuracyAttack(prev) && prev is RuleAttackRoll atk && ReferenceEquals(d20, atk.D20 ?? d20) && atk.CriticalConfirmationD20 == null;
                bool isNormalize = HasNormalizeCategory(d20.Initiator, prev);

                // 0. Normalize (Attack) + Vicious Accuracy -> 2d12 (or 4d12 keep highest 2 when a take-best reroll is active)
                if (isVicious && isNormalize)
                {
                    int rerollAmt = RerollAmountField != null ? (int)RerollAmountField.GetValue(d20) : 0;
                    bool hasTakeBest = rerollAmt > 0 || (d20.Rerolls != null && d20.Rerolls.Any(r => r.Amount > 0));
                    int finalRoll;
                    if (hasTakeBest)
                    {
                        int[] dice = new int[4];
                        for (int i = 0; i < 4; i++) dice[i] = UnityEngine.Random.Range(1, 13);
                        int[] sorted = (int[])dice.Clone();
                        Array.Sort(sorted);
                        int hi1 = sorted[3], hi2 = sorted[2];
                        finalRoll = (hi1 == 1 && hi2 == 1) ? 1 : (hi1 + hi2);
                        string nat1 = (hi1 == 1 && hi2 == 1) ? "（自然 1）" : "";
                        EmitBattleLogMessage($"[常态化+凶狠精准] {d20.Initiator.CharacterName}：4d12取高2 = [{dice[0]}, {dice[1]}, {dice[2]}, {dice[3]}] → {hi1} + {hi2} = {finalRoll}{nat1}");
                    }
                    else
                    {
                        int a = UnityEngine.Random.Range(1, 13);
                        int b = UnityEngine.Random.Range(1, 13);
                        finalRoll = (a == 1 && b == 1) ? 1 : (a + b);
                        string nat1 = (a == 1 && b == 1) ? "（自然 1）" : "";
                        EmitBattleLogMessage($"[常态化+凶狠精准] {d20.Initiator.CharacterName}：2d12 = {a} + {b} = {finalRoll}{nat1}");
                    }
                    ResultField?.SetValue(d20, finalRoll);
                    return;
                }

                // 1. Vicious Accuracy (d24 on matching weapon attack rolls)
                if (isVicious)
                {
                    int rerollAmt = RerollAmountField != null ? (int)RerollAmountField.GetValue(d20) : 0;
                    int roll = UnityEngine.Random.Range(1, 25);
                    if (rerollAmt > 0)
                    {
                        for (int i = 0; i < rerollAmt; i++)
                            roll = Math.Max(roll, UnityEngine.Random.Range(1, 25));
                    }
                    else if (rerollAmt < 0)
                    {
                        for (int i = 0; i < -rerollAmt; i++)
                            roll = Math.Min(roll, UnityEngine.Random.Range(1, 25));
                    }
                    ResultField?.SetValue(d20, roll);
                    EmitBattleLogMessage($"[凶狠精准] {d20.Initiator.CharacterName}：1d24 = {roll}");
                    return;
                }

                // 2. Normalize (2d10, or 4d10 keep highest 2 when a take-best reroll is active)
                if (isNormalize)
                {
                    int rerollAmt = RerollAmountField != null ? (int)RerollAmountField.GetValue(d20) : 0;
                    bool hasTakeBest = rerollAmt > 0 || (d20.Rerolls != null && d20.Rerolls.Any(r => r.Amount > 0));
                    int finalRoll;
                    if (hasTakeBest)
                    {
                        int[] dice = new int[4];
                        for (int i = 0; i < 4; i++) dice[i] = UnityEngine.Random.Range(1, 11);
                        int[] sorted = (int[])dice.Clone();
                        Array.Sort(sorted);
                        int hi1 = sorted[3], hi2 = sorted[2];
                        finalRoll = (hi1 == 1 && hi2 == 1) ? 1 : (hi1 + hi2);
                        string nat1 = (hi1 == 1 && hi2 == 1) ? "（自然 1）" : "";
                        EmitBattleLogMessage($"[常态化] {d20.Initiator.CharacterName}：4d10取高2 = [{dice[0]}, {dice[1]}, {dice[2]}, {dice[3]}] → {hi1} + {hi2} = {finalRoll}{nat1}");
                    }
                    else
                    {
                        int a = UnityEngine.Random.Range(1, 11);
                        int b = UnityEngine.Random.Range(1, 11);
                        finalRoll = (a == 1 && b == 1) ? 1 : (a + b);
                        string nat1 = (a == 1 && b == 1) ? "（自然 1）" : "";
                        EmitBattleLogMessage($"[常态化] {d20.Initiator.CharacterName}：2d10 = {a} + {b} = {finalRoll}{nat1}");
                    }
                    ResultField?.SetValue(d20, finalRoll);
                }
            }
        }

        [HarmonyPatch(typeof(RuleAttackRoll), nameof(RuleAttackRoll.OnTrigger))]
        private static class EnhancementViciousAccuracyNoHighCritPatch
        {
            private static readonly PropertyInfo IsCriticalRollProp = AccessTools.Property(typeof(RuleAttackRoll), nameof(RuleAttackRoll.IsCriticalRoll));
            private static readonly PropertyInfo IsCriticalConfirmedProp = AccessTools.Property(typeof(RuleAttackRoll), nameof(RuleAttackRoll.IsCriticalConfirmed));
            private static readonly PropertyInfo ResultProp = AccessTools.Property(typeof(RuleAttackRoll), nameof(RuleAttackRoll.Result));

            private static void Postfix(RuleAttackRoll __instance)
            {
                if (__instance == null || __instance.IsFake || __instance.AutoCriticalThreat) return;
                if (__instance.D20 == null || __instance.D20.Result <= 20) return;
                if (!HasViciousAccuracyAttack(__instance)) return;

                if (__instance.IsCriticalRoll)
                {
                    IsCriticalRollProp?.SetValue(__instance, false, null);
                    if (__instance.IsCriticalConfirmed)
                    {
                        IsCriticalConfirmedProp?.SetValue(__instance, false, null);
                        if (__instance.Result == AttackResult.CriticalHit)
                            ResultProp?.SetValue(__instance, AttackResult.Hit, null);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.OnTrigger))]
        private static class EnhancementSupplyVigorStatDamagePatch
        {
            private static readonly PropertyInfo ResultProp = AccessTools.Property(typeof(RuleDealStatDamage), nameof(RuleDealStatDamage.Result));

            private static void Postfix(RuleDealStatDamage __instance)
            {
                if (__instance == null || __instance.Target == null || __instance.Stat == null || __instance.Result <= 0)
                    return;
                // Do not reduce self-inflicted attribute damage/drain paid as a cost
                if (__instance.Initiator == __instance.Target)
                    return;

                var vigorPart = __instance.Target.Get<UnitPartSphereSupplyVigor>();
                if (vigorPart == null) return;
                int vigorVal = vigorPart.GetMaxVigor(__instance.Stat.Type);
                int reduction = vigorVal / 2;
                if (reduction <= 0) return;

                int actualReduction = Math.Min(__instance.Result, reduction);
                if (actualReduction <= 0) return;

                if (__instance.IsDrain)
                    __instance.Stat.Drain = Math.Max(0, __instance.Stat.Drain - actualReduction);
                else
                    __instance.Stat.Damage = Math.Max(0, __instance.Stat.Damage - actualReduction);

                ResultProp?.SetValue(__instance, __instance.Result - actualReduction, null);
            }
        }
    }
}
