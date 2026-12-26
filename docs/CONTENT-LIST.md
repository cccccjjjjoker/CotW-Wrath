# Call of the Wild — Wrath 内容清单（0.14.106）

> 参考 `D://Downloads//README.md` 中 **PrestigePlus** 的表格格式整理，列出本 mod 目前新增的全部内容，以及对原版/第三方内容的修改与兼容。原版名词已对齐游戏官方 `zhCN.json`。

### [CotW-Wrath](https://github.com/sxl1216/CotW-Wrath)
> *前置：* TabletopTweaks-Core、ModMenu（部分内容按需联动 TTT-Base、ExpandedContent、DarkCodex、PrestigePlus、MicroscopicContentExpansion、HomebrewArchetypes、Mystical Mayhem 等）<br>
> *中文：* **自带中文**（内置 `Localization-QL` 8,393 条 + `Way of the Shield` 内嵌 `zhCN.json` + 三版进阶职业硬编码中文已统一术语与百科标签）<br>
> *安装方式：* **非 UMM**（Owlcat 原生 Modification，内含打包好的 `MediumClass` 与 `WayOfTheShield` 模块）<br>
> *当前版本：* **0.14.106**（正式 Release，部分标注项未完成或未做完整实机测试）<br>

<table>
  <tr><th colspan="3">新增内容列表</th></tr>

  <tr><td rowspan="5">基础职业</td>
      <td colspan="2">异能者 Psychic<br>智力自发 0–9 环施法、思想/情绪成分、凝神自持、逻辑法术、灵能池，含多个戒律与基础/高阶灵能增幅</td></tr>
  <tr><td colspan="2">秘学士 Occultist<br>原版 CotW 移植基础职业（依赖对应外部根完整性）</td></tr>
  <tr><td colspan="2">唤魂师 Spiritualist<br>感知自发 0–6 环施法，带专属幻灵宠物与六大情绪焦点（愤怒、绝望、憎恨、恐惧、热忱、仁慈），参考传奇唤魂师补强</td></tr>
  <tr><td colspan="2">通灵者 Medium（内置模块）<br>含变体：<b>虔信者 Devoted Medium</b>、<b>博学者 Loremaster</b>；参考传奇通灵者改版重做（共鸣上限 3+Lv/2+魅力、英灵亲和 5 次、英灵专长 5 次、多重降灵 10/14/18、星界灯塔改造）</td></tr>
  <tr><td colspan="2">咒术使 Incanter<br>域能体系（Spheres of Power）配套基础职业（<b>半成品</b>）</td></tr>

  <tr><td rowspan="11">进阶职业</td>
      <td colspan="2">超凡之弦 Sublime Chord<br>10 级，4–9 环魅力自发奥术（融合吟游诗人/法师法表），叠加已有奥术职业施法者等级与吟游诗人/歌者吟游演艺/战怒之歌效果与轮数，含奥术之歌、永恒之歌、无限火焰之歌</td></tr>
  <tr><td colspan="2">奥法追随者 Ultimate Magus<br>10 级，准备+自发双奥术进阶，施法者等级提升、双向扩展法术知识、额外超魔专长、增强施法（牺牲法术位套用超魔）</td></tr>
  <tr><td colspan="2">虔心祈者 Contemplative<br>10 级，神术进阶，1/6 级各获 1 个额外领域，含神圣健康、滑溜心智、神圣完整、神圣之躯、神圣之魂、永恒之躯、神秘融合</td></tr>
  <tr><td colspan="2">天命诉者 Sovereign Speaker<br>9 级，1–9 级每级获 1 个额外领域，3/6/9 级额外领域法术位；附带<b>天命诸神 Sovereign Host</b> 信仰与自然法器专长</td></tr>
  <tr><td colspan="2">织奥之梭 War Weaver<br>5 级，奥术进阶，秘法织锦（单体有益法术转群体），静滞编织（预先存法并以移动动作释放），5 级扩展射程</td></tr>
  <tr><td colspan="2">否决之刃 Abjurant Champion<br>5 级，满基础攻击加值 + 满施法进阶（支持奥/神/异能），防护法术防御等级加成/自动法术延时/迅捷施法、奥术增幅、战法合一</td></tr>
  <tr><td colspan="2">战争巨人 War Hulk<br>10 级，0 基础攻击加值成长，每级 +3 力量，5 级和 10 级各成长一次体型，投石与刀刀顺劈等能力</td></tr>
  <tr><td colspan="2">模仿士 Chameleon<br>10 级，奥术/神术/战斗/潜藏四专攻灵活切换，神奥双 6 环全职业法表（施法者等级=2×等级），模仿职业特性与属性恩赐</td></tr>
  <tr><td colspan="2">红袍法师 Red Wizard<br>10 级，经典 3 版进阶职业；环法已做但削弱（未保留原版 24 小时常驻 +40 施法者等级）；含专精防御、法术威能（专精学派）、强化专精；<i>未进行完整实机测试</i></td></tr>
  <tr><td colspan="2">哈鲁阿长老 Halruaan Elder<br>10 级，满奥术进阶，提供三个偏好超魔（熟习施法）、专精法术/高等专精法术与环法；<i>未进行完整实机测试</i></td></tr>
  <tr><td colspan="2">双源织法者 Twinweave<br>10 级，神术、奥术与异能三修；通过将三本法术书的可知同步到一本中，实现可使用超魔法术作为素材的三法术融合；<i>未完全做完，未进行完整实机测试</i></td></tr>

  <tr><td rowspan="37">变体</td>
      <td rowspan="4">圣武士 Paladin</td>
      <td>复仇暴徒 Vindictive Bastard（独立职业，保留圣武士法术书、复仇制裁、独行战术）</td></tr>
  <tr><td>神圣使徒 Sacred Servant（额外领域，领域等级按圣武士-3、领域法术位随自身圣武士解锁）</td></tr>
  <tr><td>易洛理圣武士 Iroran Paladin（易洛理信仰，武僧级徒手、魅力防御、气池、个人试炼、重骰光环）</td></tr>
  <tr><td>神圣盾卫 Sacred Shield（内置 <code>Way of the Shield</code> 模块）</td></tr>
  <tr><td rowspan="1">反圣武士 Antipaladin</td>
      <td>献媚者 Insinuator（需 MCE；无施法，每日呼唤异界生物并启用对应阵营能力）</td></tr>
  <tr><td rowspan="1">吟游诗人 Bard</td>
      <td>宫廷诗人 Court Bard</td></tr>
  <tr><td rowspan="3">歌者 Skald</td>
      <td>贝尔克泽恩战鼓手 War Drummer</td></tr>
  <tr><td>炽阳歌手 Sunsinger（莎伦瑞信仰，引导太阳能量、光柱）</td></tr>
  <tr><td>都市歌者 Urban Skald（可控属性狂暴、人群之后、激怒嘲讽）</td></tr>
  <tr><td rowspan="1">血怒者 Bloodrager</td>
      <td>都市之血 Urban Bloodrager</td></tr>
  <tr><td rowspan="1">术士 Sorcerer</td>
      <td>原初术士 Primal Sorcerer（四原初元素血脉）</td></tr>
  <tr><td rowspan="3">魔战士 Magus</td>
      <td>自然契约魔战士 Nature-Bonded Magus（含共生 Symbiosis）</td></tr>
  <tr><td>念刃 Mindblade（异能施法魔战士）</td></tr>
  <tr><td>盾侍 Skirnir（奥术护盾、法术护盾 Spellshield）</td></tr>
  <tr><td rowspan="1">战士 Fighter</td>
      <td>教官 Drill Sergeant（含战术家 Tactician）</td></tr>
  <tr><td rowspan="2">猎人 Hunter</td>
      <td>野性猎者 Feral Hunter</td></tr>
  <tr><td>图腾猎人 Totem-Bonded</td></tr>
  <tr><td rowspan="2">游荡者 Rogue</td>
      <td>游荡剑客（游荡者） Swashbuckler</td></tr>
  <tr><td>浪荡子 Rake</td></tr>
  <tr><td rowspan="1">杀手 Slayer</td>
      <td>墓园守卫 Grave Warden</td></tr>
  <tr><td rowspan="1">武僧 Monk</td>
      <td>僧官 Sage Counselor</td></tr>
  <tr><td rowspan="3">巫师 Witch</td>
      <td>树篱女巫 Hedge Witch</td></tr>
  <tr><td>荒野女巫 Havocker（念力炸裂 + 法术燃魂 Spellburn）</td></tr>
  <tr><td>祈求者 Invoker</td></tr>
  <tr><td rowspan="6">异能者 Psychic</td>
      <td>恐怖编织者 Terror Weaver</td></tr>
  <tr><td>玛伽姆比亚心灵师 Magaambyan Telepath</td></tr>
  <tr><td>异化者 Mutation Mind</td></tr>
  <tr><td>异能掠心者 Psychic Marauder</td></tr>
  <tr><td>遗忘者 Amnesiac（保留法术知识、每小时法术回想）</td></tr>
  <tr><td>秘术观星者 Esoteric Starseeker（需全部 90 项星座法术提供方完整）</td></tr>
  <tr><td rowspan="2">萨满 Shaman</td>
      <td>督御使 Overseer</td></tr>
  <tr><td>述古者 Speaker for the Past（需 TTT-Base；18 项时间/先祖法术 + 16 项往昔启示）</td></tr>
  <tr><td rowspan="1">法师 Wizard</td>
      <td>灵语者 Spirit Whisperer（自动发现当前游戏全部萨满精魂）</td></tr>
  <tr><td rowspan="1">先知 Oracle</td>
      <td>精魂向导 Spirit Guide（自动发现当前游戏全部萨满精魂）</td></tr>
  <tr><td rowspan="1">奥能师 Arcanist</td>
      <td>法术专家 Spell Specialist</td></tr>
  <tr><td rowspan="2">调查员 Investigator</td>
      <td>灵异神探 Psychic Detective（需 HomebrewArchetypes）</td></tr>
  <tr><td>秘兽学者 Cryptid Scholar（需 HomebrewArchetypes）</td></tr>

  <tr><td rowspan="12">职业特性、学派、领域与天赋</td>
      <td>法师子学派与奥术发现</td>
      <td>艾巴萨罗姆：奥术工匠 Arcane Crafter、传送学派 Teleportation（已拆出 Summoner's Charm 独立特性）、强化子学派 Enhancement、元素混合 Admixture（已拆出 Intense Spells 独立特性）、幻象学派 Phantasm、不死/预言子学派 Undead &amp; Prophecy；发现：弹性幻术 Resilient Illusions、时间断续 Time Stutter、感染魅惑 Infectious Charms、森林相关发现</td></tr>
  <tr><td>裁决域 Inquisition</td>
      <td>传教 Conversion、勇敢 Valor、追猎 Persistence、猎端 Heresy、监禁 Imprisonment、愤怒 Anger（替换牧师/审判官领域）</td></tr>
  <tr><td>狂暴特技 Rage Power</td>
      <td>超速反射 Quick Reflexes、无拘狂怒 Unrestrained Rage、五系能量抗力 Energy Resistance、敏锐精确 Sharpened Accuracy、惊骇狂嚎 Terrifying Howl、迷信 Superstition、猎巫人 Witch Hunter、幽魂狂暴 Ghost Rager、扰法者 Disruptive、破法者 Spellbreaker、凶兽 Ferocious Beast</td></tr>
  <tr><td>术士血承变异</td>
      <td>混血魔宠 Bloodline Familiar、血之强化 Blood Intensity、穿刺之血 Blood Piercing</td></tr>
  <tr><td>萨满精魂与精魂巫术</td>
      <td>学识精魂 Lore Spirit（含 Wish 变体）；8 项 CotW 精魂巫术（冲击巨浪 Crashing Waves、苦难诅咒 Curse of Suffering、虚空缠身 Enveloping Void、流体魔法 Fluid Magic 等，按已装精魂挂入）</td></tr>
  <tr><td>先知秘示域 Mystery</td>
      <td>时间秘示域 Time Mystery（启示与奖励法术，配合述古者与时间停止）</td></tr>
  <tr><td>吟游诗人/歌者演艺与杰作</td>
      <td>多才多艺 Versatile Performance（灵巧、隐匿、察觉、沟通、使用魔法装置）与武艺表演 Martial Performance；天堂喧嚣 Clamor of Heavens（10 级）、廿三步舞 Dance of 23 Steps（4 级）</td></tr>
  <tr><td>武僧气力 Ki Power</td>
      <td>5 项气力法术适应（含风之衣 Cloak of Winds 需 TTT、阿卡西构形 Akashic Form 需 PrestigePlus）</td></tr>
  <tr><td>操念使实用原力</td>
      <td>涤净烈焰 Purifying Flames、火焰喷进 Flame Jet、风之视野 Windsight、寒流 Cold Snap、烟雾迸发 Smoke Storm、长鞭飓风 Whip Hurricane（需 DarkCodex）</td></tr>
  <tr><td>游荡者/杀手/战士/魔战士天赋与奥秘</td>
      <td>高级游荡/杀手天赋（普通专长、收割者 Reaping Stalker）；战士/魔战士训练选项（习武为艺 Versatile Training、适应训练 Adaptable Training、炫目威吓 Dazzling Intimidation、魔战士战技大师 Maneuver Mastery、魔宠 Familiar）</td></tr>
  <tr><td>坚定防御者防御能力</td>
      <td>增强伤害减免 Increased Damage Reduction（DR 2/- 至 DR 4/-）</td></tr>
  <tr><td>域能体系 Spheres of Power</td>
      <td><b>半成品</b>：核心框架（魔力池、魔道源流、MSB/MSD、通用工作台与原生「魔域 (P)」UI）、专注基础设施、破坏魔域（Destruction）、附魔魔域（Enhancement）</td></tr>

  <tr><td rowspan="5">专长</td>
      <td>通用 / 战斗专长</td>
      <td>Steadfast Personality、Extended Bane、Improved Combat Expertise、Shielded Mage、巧妙闪躲 Artful Dodge、骨魔之狡诈 Osyluth Guile、击倒猛攻 Felling Smash、毁灭打击 Devastating Strike、野性优雅 Feral Grace、精通双武器伴攻 Improved Two-Weapon Feint、精类遗孤 Fey Foundling、刺剑式/刺剑闪 Swordplay Style/Upset、蛇龙流系（Style/Vengeance/Wrath/Scales/Skin）与恶毒踩踏 Vicious Stomp、神选武器链 Weapon of the Chosen、震慑强袭 Stunning Assault、自然施法/野性言语/变异形态/武器变形（Natural Spell, Wild Speech, Mutated Shape, Weapon Shift）、额外调查员天赋 Extra Investigator Talent（需 HA）、额外法术合成/残酷专攻等联动专长</td></tr>
  <tr><td>团队专长 Teamwork</td>
      <td>准线规避 Coordinated Shot、见缝插针 Target of Opportunity、心灵羁绊 Bonded Mind、弃兵断翼 Broken Wing Gambit、折箭伤爪 Wounded Paw Gambit、法术共享 Share Spells</td></tr>
  <tr><td>超魔与施法专长</td>
      <td>超魔（击倒法术） Toppling Spell、自发集中 Spontaneous Metafocus、强能巫术 Amplified Hex、血暴魔法 Rage Casting、原力调用 Kinetic Invocation、精魂守护 Spiritual Guardian、自然法器 Worldly Focus、哈鲁阿导师 Halruaan Adept、魔法纹身 Tattoo Focus、熔火狂暴 Flumefire Rage</td></tr>
  <tr><td>D&amp;D 3 版移植专长</td>
      <td>创生圣言 Words of Creation、神圣超魔 Divine Metamagic、诗歌法术 Lyric Spell、超魔之歌 Metamagic Song</td></tr>
  <tr><td>盾牌之道（内置模块）</td>
      <td>小圆盾格挡/神话小圆盾格挡、轻盾格挡、盾牌支撑、无碍持盾、擅长小圆盾、强击流/强击·返/强击·绝、瞬间换防、方阵阵型、精通包抄、掩护射击、持盾防御/神话持盾防御、精通背靠背、矮身迎敌、持盾法师、单手握持切换</td></tr>

  <tr><td rowspan="135">法术</td>
      <td colspan="2">雷云侵袭 Aggressive Thundercloud</td></tr>
  <tr><td colspan="2">高等雷云侵袭 Aggressive Thundercloud, Greater</td></tr>
  <tr><td colspan="2">凌空而行 Air Walk</td></tr>
  <tr><td colspan="2">共用凌空而行 Air Walk, Communal</td></tr>
  <tr><td colspan="2">盟军斗篷 Allied Cloak</td></tr>
  <tr><td colspan="2">秘法眼 Arcane Eye</td></tr>
  <tr><td colspan="2">毁灭灵光 Aura of Doom</td></tr>
  <tr><td colspan="2">狂语乱言 Babble</td></tr>
  <tr><td colspan="2">球形闪电 Ball Lightning</td></tr>
  <tr><td colspan="2">坟冢黑雾 Barrow Haze</td></tr>
  <tr><td colspan="2">心有灵犀 Battlemind Link</td></tr>
  <tr><td colspan="2">剑魂指引 Blade Tutor</td></tr>
  <tr><td colspan="2">酷烈苛责 Blistering Invective</td></tr>
  <tr><td colspan="2">硬化血甲 Blood Armor</td></tr>
  <tr><td colspan="2">血腥之爪 Bloody Claws</td></tr>
  <tr><td colspan="2">弓之精魂 Bow Spirit</td></tr>
  <tr><td colspan="2">肾上腺素激增 Burst of Adrenaline</td></tr>
  <tr><td colspan="2">力场爆发 Burst of Force</td></tr>
  <tr><td colspan="2">洞察力激增 Burst of Insight</td></tr>
  <tr><td colspan="2">导引精气 Channel Vigor</td></tr>
  <tr><td colspan="2">以太凝聚场 Condensed Ether</td></tr>
  <tr><td colspan="2">触发术 Contingency</td></tr>
  <tr><td colspan="2">控制构装 Control Construct</td></tr>
  <tr><td colspan="2">操控死灵 Control Undead</td></tr>
  <tr><td colspan="2">无尽之眼 Countless Eyes</td></tr>
  <tr><td colspan="2">强效降咒 Curse, Major</td></tr>
  <tr><td colspan="2">群体眩晕术 Daze, Mass</td></tr>
  <tr><td colspan="2">闪耀之刃 Dazzling Blade</td></tr>
  <tr><td colspan="2">群体闪耀之刃 Dazzling Blade, Mass</td></tr>
  <tr><td colspan="2">衰弱预兆 Debilitating Portent</td></tr>
  <tr><td colspan="2">即效延迟剂 Delayed Consumption</td></tr>
  <tr><td colspan="2">思维分割 Divide Mind</td></tr>
  <tr><td colspan="2">地动术 Earth Tremor</td></tr>
  <tr><td colspan="2">贪婪之徽 Emblem of Greed</td></tr>
  <tr><td colspan="2">无相之风 Fickle Winds</td></tr>
  <tr><td colspan="2">爆炎手里剑 Fiery Shuriken</td></tr>
  <tr><td colspan="2">火种术 Fire Seeds</td></tr>
  <tr><td colspan="2">火焰箭 Flame Arrow</td></tr>
  <tr><td colspan="2">信仰之火 Flames of the Faithful</td></tr>
  <tr><td colspan="2">炽焰法球 Flaming Sphere</td></tr>
  <tr><td colspan="2">高等炽焰法球 Flaming Sphere, Greater</td></tr>
  <tr><td colspan="2">闪燃术 Flashfire</td></tr>
  <tr><td colspan="2">液体形态 Fluid Form</td></tr>
  <tr><td colspan="2">雪球风暴 Flurry of Snowballs</td></tr>
  <tr><td colspan="2">云雾术 Fog Cloud</td></tr>
  <tr><td colspan="2">魂术圣泉 Font of Spirit Magic</td></tr>
  <tr><td colspan="2">力场剑 Force Sword</td></tr>
  <tr><td colspan="2">强力击 Forceful Strike</td></tr>
  <tr><td colspan="2">镇魂曲 Ghostbane Dirge（保留已知问题）</td></tr>
  <tr><td colspan="2">群体镇魂曲 Ghostbane Dirge, Mass（保留已知问题）</td></tr>
  <tr><td colspan="2">巨人形态I Giant Form I</td></tr>
  <tr><td colspan="2">巨人形态II Giant Form II</td></tr>
  <tr><td colspan="2">法术无效结界 Globe of Invulnerability</td></tr>
  <tr><td colspan="2">次等法术无效结界 Globe of Invulnerability, Lesser</td></tr>
  <tr><td colspan="2">死灵定身术 Halt Undead</td></tr>
  <tr><td colspan="2">巫术易伤 Hex Vulnerability</td></tr>
  <tr><td colspan="2">惨嚎剧痛 Howling Agony</td></tr>
  <tr><td colspan="2">智能壁垒 Intellect Fortress</td></tr>
  <tr><td colspan="2">战意鼓舞 Invigorate</td></tr>
  <tr><td colspan="2">群体战意鼓舞 Invigorate, Mass</td></tr>
  <tr><td colspan="2">迷舞 Irresistible Dance</td></tr>
  <tr><td colspan="2">借予审判 Lend Judgment</td></tr>
  <tr><td colspan="2">高等传递审判 Lend Judgment, Greater</td></tr>
  <tr><td colspan="2">真视祷言 Litany of Truth</td></tr>
  <tr><td colspan="2">弱点感知 Locate Weakness</td></tr>
  <tr><td colspan="2">法师之剑 Mage's Sword</td></tr>
  <tr><td colspan="2">魔法兽形态 Magical Beast Shape</td></tr>
  <tr><td colspan="2">精神屏障 I Mental Barrier I</td></tr>
  <tr><td colspan="2">精神屏障 II Mental Barrier II</td></tr>
  <tr><td colspan="2">精神屏障 III Mental Barrier III</td></tr>
  <tr><td colspan="2">精神屏障 IV Mental Barrier IV</td></tr>
  <tr><td colspan="2">精神屏障 V Mental Barrier V</td></tr>
  <tr><td colspan="2">心灵戳刺 I Mind Thrust I</td></tr>
  <tr><td colspan="2">心灵戳刺 II Mind Thrust II</td></tr>
  <tr><td colspan="2">心灵戳刺 III Mind Thrust III</td></tr>
  <tr><td colspan="2">心灵戳刺 IV Mind Thrust IV</td></tr>
  <tr><td colspan="2">心灵戳刺 V Mind Thrust V</td></tr>
  <tr><td colspan="2">心灵戳刺 VI Mind Thrust VI</td></tr>
  <tr><td colspan="2">隐雾术 Obscuring Mist</td></tr>
  <tr><td colspan="2">虚空法球 Orb of the Void</td></tr>
  <tr><td colspan="2">翱翔天际 Overland Flight</td></tr>
  <tr><td colspan="2">痛苦打击 Pain Strike</td></tr>
  <tr><td colspan="2">群体痛苦打击 Pain Strike, Mass</td></tr>
  <tr><td colspan="2">荣耀之路 Path of Glory</td></tr>
  <tr><td colspan="2">高等荣耀之路 Path of Glory, Greater</td></tr>
  <tr><td colspan="2">心灵碾压 I Psychic Crush I</td></tr>
  <tr><td colspan="2">心灵碾压 II Psychic Crush II</td></tr>
  <tr><td colspan="2">心灵碾压 III Psychic Crush III</td></tr>
  <tr><td colspan="2">心灵碾压 IV Psychic Crush IV</td></tr>
  <tr><td colspan="2">心灵碾压 V Psychic Crush V</td></tr>
  <tr><td colspan="2">心智手术 Psychic Surgery</td></tr>
  <tr><td colspan="2">叱责 Rebuke</td></tr>
  <tr><td colspan="2">幻灵治愈术 Rejuvenate Eidolon</td></tr>
  <tr><td colspan="2">正义狂热 Righteous Vigor</td></tr>
  <tr><td colspan="2">风之河 River of Wind</td></tr>
  <tr><td colspan="2">圣域术 Sanctuary</td></tr>
  <tr><td colspan="2">野蛮大嘴 Savage Maw</td></tr>
  <tr><td colspan="2">冲搅之风 Scouring Winds</td></tr>
  <tr><td colspan="2">尖叫 Screech</td></tr>
  <tr><td colspan="2">复苏之风 Second Wind</td></tr>
  <tr><td colspan="2">感知魂术 Sense Spirit Magic</td></tr>
  <tr><td colspan="2">片状闪电 Sheet Lightning</td></tr>
  <tr><td colspan="2">沉默术 Silence</td></tr>
  <tr><td colspan="2">雪风暴 Sleet Storm</td></tr>
  <tr><td colspan="2">制裁魍魉 Smite Abomination</td></tr>
  <tr><td colspan="2">重雾术 Solid Fog</td></tr>
  <tr><td colspan="2">魂灵呼唤 Spirit Call</td></tr>
  <tr><td colspan="2">感心之刃 Spirit-Bound Blade</td></tr>
  <tr><td colspan="2">灵能盟友 Spiritual Ally</td></tr>
  <tr><td colspan="2">灵能武器 Spiritual Weapon</td></tr>
  <tr><td colspan="2">怨毒反击 Spite</td></tr>
  <tr><td colspan="2">绞杀 Suffocation</td></tr>
  <tr><td colspan="2">群体绞杀 Suffocation, Mass</td></tr>
  <tr><td colspan="2">神经过载 Synapse Overload</td></tr>
  <tr><td colspan="2">神经脉冲 Synaptic Pulse</td></tr>
  <tr><td colspan="2">高等神经脉冲 Synaptic Pulse, Greater</td></tr>
  <tr><td colspan="2">通感超载 Synesthesia</td></tr>
  <tr><td colspan="2">群体通感超载 Synesthesia, Mass</td></tr>
  <tr><td colspan="2">永恒静滞 Temporal Stasis</td></tr>
  <tr><td colspan="2">思维护盾 I Thought Shield I</td></tr>
  <tr><td colspan="2">思维护盾 II Thought Shield II</td></tr>
  <tr><td colspan="2">思维护盾 III Thought Shield III</td></tr>
  <tr><td colspan="2">三相 Threefold Aspect</td></tr>
  <tr><td colspan="2">时间停止 Time Stop</td></tr>
  <tr><td colspan="2">溢血之触 Touch of Bloodletting</td></tr>
  <tr><td colspan="2">暮光之刃 Twilight Knife</td></tr>
  <tr><td colspan="2">亡灵形态 I Undead Anatomy I</td></tr>
  <tr><td colspan="2">亡灵形态 II Undead Anatomy II</td></tr>
  <tr><td colspan="2">亡灵形态 III Undead Anatomy III</td></tr>
  <tr><td colspan="2">藤蔓打击 Vine Strike</td></tr>
  <tr><td colspan="2">目盲之墙 Wall of Blindness</td></tr>
  <tr><td colspan="2">晕厥之墙 Wall of Nausea</td></tr>
  <tr><td colspan="2">戒卫武器 Warding Weapon</td></tr>
  <tr><td colspan="2">御风而行 Wind Walk</td></tr>
  <tr><td colspan="2">神怒武器 Wrathful Weapon</td></tr>

  <tr><td rowspan="1">附魔</td>
      <td>护甲附魔</td>
      <td>荒野 Wild（+3，野性变身期间保留护甲与增强加值）</td></tr>

  <tr><th colspan="3">对原版及第三方内容的修改与兼容</th></tr>

  <tr><td rowspan="10">原版机制修改</td>
      <td>共通学派·超魔大师重做</td>
      <td>按桌面规则重做：8 级提供已习得全部超魔的动态开关，不升环、不改施法时间，按调整值消耗每日次数；替换原版 8/12/16/20 级固定超魔（奥术工匠同享）</td></tr>
  <tr><td>酸雾术及植物变体补齐重雾术</td>
      <td>挂载雾系隐蔽，阻止普通远程攻击进出（射线不受影响），移除原版「对抗普通远程 +8 防御等级」，将 -2 近战攻伤替换为不叠加的重雾惩罚，同步更新法术与 Buff 描述</td></tr>
  <tr><td>操纵亡者 / 次等操纵亡者重做</td>
      <td>按桌面规则改为复活单具尸体（继承生命骰/体型/属性/装备，单次 2 HD/CL、总量 4 HD/CL、10 分钟/CL），替代原版召唤 1d4+2 通用骷髅</td></tr>
  <tr><td>武器类型特性补全</td>
      <td>为链枷/重型链枷/双截棍/十手等补缴械（+2），镰刀等补绊摔（+2）；武器变形可将特性传给变形后的天生武器</td></tr>
  <tr><td>结盟施法者补全</td>
      <td>相邻拥有同专长且当前能施放同一法术的盟友在场时，专注与克服法术抗力加值升至 +4 并额外获得 +1 施法者等级</td></tr>
  <tr><td>徒手副手双武器战斗规则</td>
      <td>精通徒手击打授予两个开关：空副手视作轻型武器用于双武器战斗；主手以徒手击打替代爪击等天生武器</td></tr>
  <tr><td>精魂法术表与战斗秘示域替换</td>
      <td>战斗/烈焰精魂 4 环改火墙术、烈焰 8 环改燃雾术、波涛 1 环改冻伤；先知战斗秘示域 4 级（2 环）奖励法术改为云雾术 Fog Cloud</td></tr>
  <tr><td>武器变形适用范围放宽</td>
      <td>从仅限德鲁伊/变形者的野性变身放宽为所有变形效果（<code>UnitBody.IsPolymorphed</code>）</td></tr>
  <tr><td>原生进阶职业通用法术书识别</td>
      <td>结构化自动发现并向原生进阶施法选择器（诡术师、龙脉术士、奥法骑士、博学士、秘术师、冬巫）及第三方选择器注入合法法术书</td></tr>
  <tr><td>盾牌之道规则修改（内置模块）</td>
      <td>小圆盾/轻型盾牌格挡、盾牌专攻/熟练度与塔盾姿态调整、双武器盾击、骑乘长矛（Couched Spears）等</td></tr>

  <tr><td rowspan="2">呈现与本地化</td>
      <td>Tooltip 与占位缩写修复</td>
      <td>隐藏能力 Tooltip 中的 <code>&lt;null&gt;</code> 行及纯「立即 / Instantaneous」持续时间行；修复本 mod 无图标能力占位缩写全部显示 <code>CW</code> 的问题</td></tr>
  <tr><td>内置汉化与术语统一</td>
      <td>随包分发 <code>Localization-QL</code> 中文（8,393 条）及 <code>Way of the Shield</code> 内嵌 <code>zhCN.json</code>；14 个三版来源进阶职业硬编码中文对齐原版 <code>zhCN.json</code> 术语并补全 <code>{g|...}</code> 百科/状态标签</td></tr>

  <tr><td rowspan="7">第三方 Mod 兼容</td>
      <td>PrestigePlus</td>
      <td>秘契骑士（Esoteric Knight）支持异能施法者（异能者/遗忘者/通灵者/念刃/灵异神探）；支持 <code>Spellupgrade</code>/<code>Spellupgrade2</code> 法术书识别及吟游诗人杰作子菜单</td></tr>
  <tr><td>DarkCodex</td>
      <td>念力骑士（Kinetic Knight）3 级补发 Blade Rush；长鞭飓风对接 Kinetic Whip</td></tr>
  <tr><td>RealityMachina Brawler</td>
      <td>战斗专长池集成；模范拳师（Exemplar）鼓舞勇气按等级 -2 及吟游演艺资源去重修复</td></tr>
  <tr><td>TabletopTweaks-Base / Core</td>
      <td>风之衣、述古者（Sands of Time）、进阶训练、混合奥法与专长池联动</td></tr>
  <tr><td>MicroscopicContentExpansion</td>
      <td>献媚者（Insinuator）变体、残酷专攻、腐蚀引导兼容</td></tr>
  <tr><td>HomebrewArchetypes</td>
      <td>灵异神探、秘兽学者变体、额外调查员天赋</td></tr>
  <tr><td>Mystical Mayhem</td>
      <td>额外法术合成专长联动</td></tr>
</table>
