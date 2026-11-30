# 八战一章与技能：技术学习报告

日期：2026-11-27。本文按本轮实际代码说明技术职责，不把源码存在等同于编译、运行或平衡已经通过。实际接线和验证来源以 `ENV_CHECK.md` 最新记录为准；新增数值和遭遇内容的审查状态见 `Docs/Plans/2026-11-27-run-content-review.md`。

## 2026-11-29 修复补充

- **基础，需掌握：uGUI 回调和角色身份。**`BattleView.HandleAllyClicked` 区分“切换操作者”与“给当前行动选队友目标”。选中目标后继续显示 `SelectedAlly`，避免左页和技能槽描述 B、按钮却操作 A。复用现有回调，不增加另一套选择系统。
- **核心，需独立掌握：行动计划与提交。**阅读 `BattleActionResolver.BuildPlan` 和 `BattleController.CommitAction`：先生成各段效果与目标需求，全部选齐才一次扣 AP，按职业→装备→技能结算，最后切形态。双目标技能需要选两个不同目标；点完一段并不代表整次行动已提交。
- **基础，会用即可：`ScriptableObject`、序列化数组与 `StringBuilder`。**`DraftParty.asset` 保存真正参与战斗的职业词条，作者工具保留它们；只改解析器而不恢复空数组仍不会有职业效果。装备详情通过条件追加非零属性，避免显示无用的 `+0`。
- **基础，需掌握：同一 Canvas 的层级顺序。**`BookTooltipView.Show` 把整个浮窗容器置于最后一个兄弟位置，显示在局内底栏之上。只把容器内的面板置顶无法越过外部的 `RunInterface`；沿用现有 Canvas 比新增覆盖排序 Canvas 更简单。浮窗仍不拦截射线。
- **验证辅助，暂时了解：协程、反射与 UI 射线。**开发验证器读取真实按钮并派发监听器，检查实际场景里的目标选择与显示；反射只服务验证，不是玩法架构。该覆盖与鼠标输入注入、人工试玩应分别记录。

小练习：独立做三个按钮“选角色 A／选角色 B／对队友加盾”，分别记录操作者和接收者；加盾完成后确认角色信息仍显示操作者。随后加入“选齐两个不同队友才提交”和“取消不扣资源”，练习本次修复的核心边界。

## 先掌握两条执行链

局内推进：`RunView` 收到地图点击 → `RunController.EnterNode` 检查是否可达 → 现有 `BattleController.BeginEncounter` 保留我方并准备新敌人 → 战斗结束事件 → 生成并保存两组奖励 → 分别领取／跳过 → 回地图或章末通关。

行动结算（2026-11-29 用户修订）：`BattleController` 先检查 AP、形态、静置和射程限制 → `BattleActionResolver.BuildPlan` 按职业、装备、技能收集效果 → 玩家选齐所有分段目标 → `CommitAction` 一次扣点和提交 → 依次修改生命／护盾 → 所有效果完成后旋转／翻面并刷新 UI。技能读取行动前当前形态的攻击／防御／辅助，职业和装备继续使用原触发形态与原公式。

两条链分工很关键：**战斗控制器负责一场，局内控制器负责多场之间保留什么、何时领奖和存档。**进入第二战不能调用“新一局”路径，否则角色会被重新创建成满血、技能也会消失。

## 本轮使用的技术与选择原因

| 技术 | 学习层次 | 当前项目职责与选择原因 |
|---|---|---|
| `ScriptableObject`、`[Serializable]`、枚举和数组 | 基础，需掌握 | `SkillDefinition`、`RunChapterDefinition` 保存共享配置，普通序列化类保存触发、效果和遭遇。调整内容不必改按钮代码；沿用工程已有资产方式，无需引入新的配置框架。 |
| 普通 C# 状态类、列表与快照 | 核心，需独立掌握 | `RunProgress`、`RunPartySnapshot` 保存一局的实际资源；`BattleUnitState` 保存当前角色。配置资产不保存本局受伤值，避免一局结束后污染下一局。 |
| 枚举状态机与条件检查 | 核心，需独立掌握 | `RunStage` 区分地图、整备、战斗、奖励、通关、失败。只有对应阶段允许选路或领奖，防止跳层、重复领奖和战斗中换装。复用明确的状态检查，避免到处添加互相矛盾的布尔开关。 |
| `event`、订阅和取消订阅 | 基础到进阶 | `RunController` 监听 `BattleStarting`、`BattleEnded` 和 `PartyChanged`，在边界保存状态并推进流程；`OnDestroy` 取消订阅。战斗模块通过事件报告结果，不必知道地图面板和奖励布局。 |
| `IEnumerator Start` 与协程等待 | 基础，会读即可 | `RunController.Start` 等待现有战斗初始化，再接入存档或新局；避免假定两个组件的 `Start` 必有固定顺序。它不是后台线程，仍运行在 Unity 主线程。 |
| 效果索引、引用复用与预算校验 | 核心，值得深入 | 一条技能有 1–2 个唯一效果，触发持有 `effectIndices`。两个触发引用 E0 时，E0 只收费一次；触发时只执行对应分支。`SkillBudget` 同时检查职业效果池、倍率步长、重复数和 90%–100% 预算填充。 |
| 分段选目标与一次提交 | 核心，需独立掌握 | `BuildPlan` 先列出目标需求，取消时不扣点或改变姿态；`CommitAction` 锁定阶段后提交。双目标不能选同一个角色，重复保持原目标，死者跳过。保留现有战斗流程，避免另起一套技能控制器。 |
| 图、邻接表与可达性 | 基础到进阶 | `RunMapNode.nextIds` 表示下一层连线，`RunMapGenerator.Generate` 建图，`GetAvailableNodes` 决定可点节点。规则与画线分开，UI 不靠按钮的位置推断路线。 |
| 局部伪随机数状态与按类别权重抽取 | 值得深入学习 | `RunRandom` 不使用 Unity 的全局随机状态，地图和奖励不会被美术浮动等其他随机调用干扰。`RunRewardService.Generate` 先按职业类别权重抽，再从该类别选技能；内容数量增加不会直接放大类别权重。 |
| 稳定内容 ID 与实例 ID | 核心，需掌握 | `definitionId` 找回“精铁剑是哪种配置”，`instanceId` 区分“背包里这两把精铁剑”。存档不依赖场景对象内存地址，恢复时通过章节配置查找真实资产。 |
| `JsonUtility`、文件替换、备份与 SHA-256 | 值得深入学习 | `RunSaveService` 用 JSON 保存普通数据，先写临时文件，再替换主档；主档与备份都有校验。损坏时回退有效备份，两个都坏时保留原文件并报告。SHA-256 用于发现内容损坏，不是加密或防作弊。 |
| uGUI、`RectTransform`、`Image` 和 `Button.onClick` | 基础，需掌握 | `RunView` 显示地图、奖励和结算；背景用普通 `Image`，保持比例、位于 Canvas 最底层且不拦截点击。原书本、装备拖拽和卡面 Prefab 复用，无需改成另一套 UI 系统。 |
| `AssetDatabase`、`SerializedObject` 与编辑器静态方法 | 先会使用，再深入 | `RunAuthoring.Apply` 从待审 JSON 生成独立 Draft 资产并绑定现有场景，原编成和装备资产保留。编辑器工具承担重复接线，不在运行时生成或改写项目资产。 |
| URP `RenderPipeline.SubmitRenderRequest`、`RenderTexture` 与 `try/finally` | 验证辅助，暂时了解 | 隐藏的 Windows 验证窗口不会可靠更新屏幕缓冲，因此显式验证时临时用相机渲染 Canvas 并读回 PNG，检查非空白。`finally` 恢复 Canvas、相机与目标纹理；普通游戏不执行这段逻辑，核心玩法也不依赖离屏捕获。 |

## 技能预算与实际生效要分开理解

以“裂击”为例：配置只有一个 E0：单敌 0.8×伤害；静置和旋转都引用索引 0。成本是静置 12＋旋转 6＋E0 倍率价 30，共 48，预算 50。执行静置时不会连带执行旋转分支，执行旋转时也不会把 E0 结算两次。

`SkillBudget.CalculateCost` 遍历唯一效果数组算账，`BattleActionResolver.BuildPlan` 遍历当前行动匹配的触发决定实际执行。这是同一份数据的两个用途，不能把“引用两次”和“同次行动执行两次”混为一谈。真正的重复由 `additionalRepeats` 明确配置。

防御力与护盾也必须分清：防御力是新技能加盾的来源，护盾是承受伤害的当前资源。守卫的待审基础防御为 8，技能 0.6×时先向下取整为 4，再调用 `GainArmor`；最终不能超过现有护盾上限。防御力没有替代或反推护盾上限。

预算合格不能证明实战平衡：旋转可多次使用，治疗能影响后续七战，护盾收益又受上限影响。`SkillRuleChecks` 和预算断言负责规则正确；时长、难度与可通关性还要看完整试玩记录。

## 为什么存战前快照，而不恢复战斗进行到一半

一半战斗还包含敌方协程游标、正在选择的目标、待提交行动和动画表现。首版确认的读档规则允许重回最近整备，因此 `OnBattleStarting` 保存 `battleCheckpoint`，`RunSaveService.TryLoad` 调用 `RestoreBattleCheckpoint` 回到整备。这使恢复边界清楚，避免为了首版存档序列化所有临时战斗过程。

地图、奖励候选和随机状态仍保存在局内数据里。读档不会重新抽取已经生成的奖励；`equipmentResolved` 和 `skillResolved` 区分已领取、已跳过与未处理。`ClaimEquipment` 先确认背包真正放入成功，再把奖励标记完成；放不下时能整理背包后再领。

`JsonUtility` 对普通嵌套类的空值有序列化限制，所以存档封装还记录 `hasBattleCheckpoint` 和 `hasRewards`。这些存在标记与 payload 一起参与完整性校验，读回后恢复原本的“有／无”，避免没有奖励的地图阶段被误读成一个默认奖励对象。

## 建议阅读顺序与独立练习

先读 `RunController.EnterNode`、`OnBattleStarting`、`OnBattleEnded`、`ContinueAfterRewards`，沿一条路线理解状态转换；再读 `CaptureParty`／`RestoreParty` 和 `RunSaveService.TryLoad`，理解配置与实际资源如何接回。最后看 `RunMapGenerator.Generate` 和 `RunRewardService.Generate`，不必先钻伪随机算法的数学细节。

技能阅读顺序是 `SkillDefinition` → `SkillBudget.CalculateCost`／`TryValidate` → `BattleActionResolver.BuildPlan` → `BattleController.CommitAction`。本轮最值得独立掌握的是：共享配置与运行状态分离、先验证后提交、用稳定 ID 恢复资源，以及把目标选择与效果执行分开。

可在一个独立 C# 控制台小项目练习：定义三个阶段 `Map/Reward/Done`，地图用三层节点与邻接表；通过相同种子重复生成相同连线。奖励有三个候选和一个“已处理”标记，选择或跳过只能提交一次；把状态写入 JSON 后关闭重开，要求候选与处理状态完全相同。先不加 Unity UI，确认规则再接按钮。

第二个小练习：做一个技能，静置与旋转都引用同一效果，输出其成本；再让旋转独立引用 E1。要求成本按效果列表计算、执行按当前触发计算，打印两种情况下的差异。它可以脱离本项目直接验证“共享一次计价”的核心概念。

暂时只需了解：伪随机位运算的推导、图算法的通用最短路、完整存档迁移框架和资产序列化底层格式。本轮没有引入联网、事件总线、依赖注入、持续状态系统或通用任务调度框架，不需要为理解此功能先学习这些内容。
