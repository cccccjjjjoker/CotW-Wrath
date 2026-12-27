# 启动耗时排查与法术书识别复测

**建议第一步只做计时，保留当前识别行为。** 先拿到一份慢启动的阶段数据，再选择一个耗时最高的步骤优化。缺少原反馈环境时，可以先完成计时和离线回放，把实机结果留为待测。

## 现象和证据边界

- 基线为 [main 的 d557e23](https://github.com/sxl1216/CotW-Wrath/commit/d557e231e43be54a434f95fc1b6a870aee7e4c38)。有玩家反馈注册窗口约 **755 秒**，其中法术书识别约 **380 秒**。目前只有二手统计，缺少原始日志、确切构建及 Mod 组合。两段可能重叠，不能相加或全部归因于 CotW。
- [RegisterModule 的调用位置](https://github.com/sxl1216/CotW-Wrath/blob/d557e231e43be54a434f95fc1b6a870aee7e4c38/src/BlueprintRegistration.cs#L235-L242) 和 [ReportModule](https://github.com/sxl1216/CotW-Wrath/blob/d557e231e43be54a434f95fc1b6a870aee7e4c38/src/ModEntry.cs#L106-L143) 表明注册完成后才记录日志。相邻记录间可能包含蓝图反序列化及其他 Mod 的回调。UMM 的初始化时间也不覆盖整个蓝图注册过程。
- [Register / Reconcile](https://github.com/sxl1216/CotW-Wrath/blob/d557e231e43be54a434f95fc1b6a870aee7e4c38/src/SpellbookRecognition.cs#L67-L99) 预载 13 个已知选择，收集法术书，再取一份快照遍历当时已加载的选择。见 [快照实现](https://github.com/sxl1216/CotW-Wrath/blob/d557e231e43be54a434f95fc1b6a870aee7e4c38/src/SublimeChord.cs#L321-L333)。[CheckPicker / Inject](https://github.com/sxl1216/CotW-Wrath/blob/d557e231e43be54a434f95fc1b6a870aee7e4c38/src/SpellbookRecognition.cs#L178-L226) 会请求候选蓝图，识别进程中的升级组件，并为命中的列表重新取候选、生成变体。
- 本地原版蓝图样本中，候选数 1～250 的 457 个选择共引用 7,123 次，涉及 2,281 个不同 GUID。按原顺序、全部能成功返回的模拟回放，复用后调用减少 4,842 次，返回对象及顺序一致。**这只证明有重复请求。原生缓存命中成本、实际启动加载范围及耗时收益均待测。**

## P1　先定位耗时，单独提交计时改动

- [ ] 在 `ModEntry` 分别记录首轮注册总耗时与待重试数，包含 Medium 和 Way of the Shield。用 `Stopwatch` 包住 `SpellbookRecognition.Register`，在结束时汇总一次。禁用、异常或提前返回时记录状态，避免把缺失数据当作零耗时。不要每个蓝图写一行日志。
- [ ] 建议用下表字段。**当前基线没有这些日志**。若测试的是线下修订包 `d557e23-fix3-ui`，可先搜索 `CotW startup`，已有对应计时与候选复用。要单独测复用收益，基线和实验版应使用相同计时代码。
- [ ] 请原反馈者记录游戏版本、Mod 版本和顺序、构建提交或 DLL 哈希，记录从同一启动点到主菜单的时间。先留第一次冷启动日志，再做同等预热条件下的复测。有条件时各跑 3 次，报告各次值与中位数。公开日志请先去掉本地用户名及私人路径。

| 记录项 | 耗时偏高时优先看 |
|---|---|
| `initial dispatch ms / pending` | 包含识别阶段。总时间高、识别短时，先分段检查其他模块及重试。 |
| `Spellbook recognition ms / preload` | 总时间和预载耗时。若预载慢，定位具体选择 GUID 和依赖。 |
| `books / snapshot` | 前者含龙脉术士重复项处理、首次快照和筛选，后者是第二份快照。先分开计量。 |
| `check / inject` | 前者查候选加载和进程子项。后者拆分克隆、组件重定向、OnEnable、AddCachedBlueprint。 |
| `selections / pickers / booksFound / added` | 对照检查数、命中数、法术书数及新增变体数量。 |
| `requests / reused / slowest` | 候选请求数、复用数、最慢步骤对应的选择 GUID 与毫秒。建议同时记下该步骤属于 check 还是 inject。 |

**可选对照**　用现有 ModMenu 法术书识别开关做一次开关对照，每次重启。关闭会移除额外进阶选项，只到主菜单，不读档、不升级、不保存。恢复原设置并重启。该对照只能估算整个模块的影响。

## P2　根据 P1 选一个实验，每次只改变一个因素

1. 若 `check` 高且重复请求多，在同一次识别遍历内让 CheckPicker 和 Inject 共用按 GUID 的临时字典。仅复用成功且 ID 相符的对象，失败允许重试，结束即释放。保留[后加载选择处理](https://github.com/sxl1216/CotW-Wrath/blob/d557e231e43be54a434f95fc1b6a870aee7e4c38/src/SpellbookRecognition.cs#L546-L585)。若提供方在遍历中替换同 GUID 对象，应使该项失效或放弃该处复用。
2. 若 `inject` 高，按选择 GUID 统计生成量，确认已存在的法术书不会重复生成，再定位最慢的克隆或发布回调。若主要耗时在预载或快照，先验证筛选期间新增的选择，避免直接删掉第二份快照。
3. 若耗时转移到首次升级、未见稳定收益或有选项差异，撤回该次优化，保留计时。无需为提速关闭第三方兼容。

## P3　验收与回报

- [ ] 在同一整合下比较基线与实验版的启动总耗时、识别各阶段和第一次打开进阶选择的耗时。
- [ ] 至少覆盖原版奥术、神术各一组，以及一个第三方后加载法术书。核对候选 GUID 集合、顺序、无重复、选择后施法等级和法术位正常。补测同 GUID 替换、首次查询落空后再提供的情况。
- [ ] 将结果按下面一行一构建回填。若只有离线结果，请保留“实机待测”，避免把调用次数降幅视为启动提速。

| 提交 / 开关 | 到主菜单 s | 注册 / 识别 ms | preload / books / snapshot / check / inject ms | requests / reused | 最慢 GUID | 首次升级及兼容结果 |
|---|---:|---|---|---|---|---|
| 基线 | 待测 | — | — | — | — | — |
| 单项改动 | 待测 | — | — | — | — | — |

## 如何复核离线样本

1. 仅读取本机原版 `blueprints.zip` 的 JBP，筛选 `Data.$type` 为 `BlueprintFeatureSelection` 且 `m_AllFeatures` 长度在 1～250 的记录。先记录游戏版本和选择数。
2. 依原顺序收集非空引用的 GUID。记录引用数、不同 GUID 数和无法解析数。用同一份 GUID 到对象的映射，分别逐项调用模拟加载函数、通过本轮字典调用该函数，逐项比对结果对象与顺序。
3. 另加两个边界用例。首次查不到而第二次能找到时，第二次必须命中。开始新一轮后，同 GUID 换成新对象时必须得到新对象。游戏内如发生同轮替换，还需另做失效验证。

完整目录的回放没有模拟实际加载顺序、提前退出或第三方回调。请把回放计数和启动计时分栏记录。规则与存档回归见[缺陷复测清单](BUG-REGRESSION.zh-CN.md)。
