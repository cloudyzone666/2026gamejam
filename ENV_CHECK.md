# Card_Cards：交付及验证记录

## 当前迭代：2026-12-05 蓝线背包、统一按钮及棕色背衬（专项验证及正式构建完成）

依据：用户四项细化反馈、画蓝线的`BookUiRound2-FinalBook.png`及旧按钮棕色背衬截图。以下为本轮实际执行，北京时间（UTC+8）；未提交或推送。

完成：背包显示四角改为Canvas(668,417)、(1050,417)、(668,652)、(1089,652)，外框沿蓝线扩展，原5×3／15格、装备及落点提示随同一投影适配。四操作共用静置底形／Alpha，内部保留各自符号；控件大小与透明命中机制沿用。恢复原作者画在四旧按钮背后的不规则棕色背衬，只对四旧绿按钮及轮廓局部修补。页内及页边增加暖棕灰污渍、断线、划痕，透明格子之下和按钮底形均可见纹理。头像、属性条、上轮位置与装备图标比例保持。

接线：已通过`BookUiAuthoring.ApplyPolish`保存现有SampleScene，仅背包Rect和三处投影角参数发生本轮序列化变化；原Sprite GUID、按钮与控制器引用沿用，无手动Inspector步骤。没有新增组件、依赖、ProjectSettings、Layer、碰撞或动画事件修改；规则和容量未改。

| 本轮实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译与Development构建 | **19:54:00成功，0错误／0警告** | `Logs/BookUiRound3-DevelopmentBuild01.json`、同名`.log` |
| 实际Windows书本专项 | **19:55:09通过10组，运行错误0**，D3D11、1280×720，7张截图 | `Logs/BookUiRound3-Player01.json`、同名`.log`及`-Screenshots/` |
| 蓝线与新增区域真实拖放 | 421×235显示范围、右上(1050,417)／右下(1089,652)、重复布局无累加通过；虚拟鼠标实际拖至旧轮廓外新增右上与右下区域，分别落4,0／4,2格，绿预览及同一物品转移成功，实际图片UV抓点误差要求小于2px | Player报告checks／inputDiagnostics及两张新增区拖放截图 |
| 统一按钮及原交互 | 四Sprite Alpha轮廓一致、内符号RGB有区别；20个不透明中心／轮廓点命中正确按钮，16个透明角点拒绝自身；三缩放下15格及3槽、悬停、三部位穿戴、同部位互换、错误部位及外部回滚、双击、空白取消、调整退出均通过 | 同一Player报告 |
| 素材与画面检查 | 四图Alpha逐像素差0；grid/frame原文件SHA不变。修补种子与扩张限制到四旧按钮区域，头像右上496像素及攻击条右端400像素对比原图统一调色后额外改动0。实际查看本轮穿戴、操作悬停及两个新增区拖拽截图，棕块与网格内部纹理可见 | `Logs/BookUiRound3-ArtChecks.json`、`BookUiRound3-ArtProtectedPixels.json`；`Logs/BookUiRound3-FinalBook.png`裁自本轮实际截图(0,372,1280,348) |
| 正式Windows构建 | **19:58:08成功，0错误／0警告，development=false、buildOptions=None**；未另行运行正式包，交互证据来自同源Development包 | `Logs/BookUiRound3-WindowsBuild01.json`、同名`.log`；`Builds/BookUiRound3/Windows/CardCards.exe` |
| 静态与保护 | 41份本轮前配置／场景／Prefab快照只有授权SampleScene变化，其余40份字节一致；构建自动写回URP留档后从本轮备份恢复。Assets缺失meta0、重复GUID0；代码／文档空白检查见最终静态报告 | `Logs/BookUiRound3-StaticReview.json`、`Logs/BookUiRound3-Baseline/protected.json` |

本轮未执行Editor Play Mode、24战全流程、地图/Esc重测或物理键鼠试玩。地图/Esc生产逻辑未改，上轮专项结果仅代表上轮版本。输入采用隔离虚拟键鼠，书本测试在Start前关闭Run／存档，不读写普通存档。截图来自隐藏D3D11 Player临时URP相机／RenderTexture，不代表桌面背缓冲。保留先前未提交工作、无关文件`h origin main`及用户已运行的旧Player。

修图过程发现最初整块色相筛选会触及头像蓝角和绿属性条，已改为四旧按钮独立种子／修补范围，并通过上述像素对照；最终构建使用修正素材。原Desktop网格／边框／操作源当前缺失，脚本保留未变网格／框，操作从本轮备份的首轮裁切Sprite提取符号；保存原裁切源到`Logs/BookUiPolish-ActionSources`，重跑不叠加处理。学习报告`Docs/BookUiPolish-Learning.md`补充显示边界与容量分离、同形Sprite及局部掩膜职责。

最短人工验收：运行本轮正式包，检查蓝线右界、四同形按钮／各自符号、棕色背衬与格内纹理；把装备拖入右上及右下格，悬停操作并进入／退出调整。分发保留整个`Builds/BookUiRound3/Windows/`目录；美术偏好和物理手感仍待用户试玩。

## 历史迭代：2026-12-05 书本第二轮细化、地图与Esc（专项验证及正式构建完成）

依据：用户六项细化反馈及桌面`BookUiPolish-FinalBook.png`参考。以下均为本轮实际执行，北京时间（UTC+8）；未提交或推送。

完成：四操作控件从64×56扩大到96×80，Sprite按比例显示，透明边距按Alpha拒绝命中；原按钮外围恢复原纸色。背包网格／框左移20像素、右页上沿拱高降低约15像素；装备槽逻辑内边距9→2像素，保持原图比例与投影。两页边缘添加暖棕灰线条、渗污及原图叶形角纹，柔化外封皮角。按348像素高参考，底图与BookInfo整体下移67个Canvas像素，直属Canvas的背包同步移动。左上原菜单位置改为130×34的“查看地图”，旧可见菜单持续隐藏，原Esc暂停／关闭／取消优先级与奖励整理按钮状态保持。

接线：`BookUiAuthoring.ApplyPolish`已保存现有SampleScene的布局和导航；无手动Inspector步骤。沿用原Canvas、BattleInfo与四网格、RunView、SaveMenuView及引用，没有重建Canvas、增加依赖或修改引擎／输入／ProjectSettings。四张96×96操作贴图启用CPU可读Alpha，其余书本贴图仍不可读。战斗规则未改。

| 本轮实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译与Development构建 | **18:58:41成功，0错误／0警告**；场景布局与导航已保存 | `Logs/BookUiRound2-DevelopmentBuild01.json`、同名`.log` |
| 实际Windows书本专项 | **18:59:42通过9组，运行错误0**，D3D11、1280×720，6张截图 | `Logs/BookUiRound2-Player01.json`、同名`.log`及`-Screenshots/` |
| 位置、按钮与装备 | 67像素整体下移、背包左移20、96×80操作、重复布局不累计偏移通过；真实Canvas射线20个不透明中心／轮廓点命中正确按钮，16个透明角点拒绝自身；装备槽实际mesh面积超过旧9像素内边距的1.4倍，投影顶点均在正确格内 | Player报告checks及inputDiagnostics；4张Action meta均isReadable=1 |
| 原书本交互 | 15格与3槽在0.73／1／1.27缩放下映射、斜面空区拒绝命中、真实虚拟鼠标悬停／三部位穿戴／同部位互换／错误部位及外部回滚／远格偏心抓取／双击／空白取消／操作与调整退出通过；实际图片UV抓点误差要求小于2px | 同一Player报告 |
| 实际Windows地图及Esc专项 | **18:59:48通过2组，运行错误0**，2张截图。真实虚拟鼠标经过新建、确认、开局祝福、角色及地图节点进入整备，再从左上地图打开／返回且队伍路线不变；真实虚拟键盘Esc暂停／继续且未同帧重开，恢复后地图仍可用，刷新不会让菜单按钮重现 | `Logs/BookUiRound2-Navigation01.json`、同名`.log`及`-Screenshots/`；仅用`Logs/RunVerificationBookUiRound2-01`存档目录 |
| 画面人工检查 | 实际查看本轮穿戴、操作悬停、地图及暂停截图；图标更大、书本位置与参考一致，页边有协调纹理。最终书本预览裁自本轮实际1280×720截图的(0,372,1280,348)区域 | `Logs/BookUiRound2-FinalBook.png`、`Logs/BookUiPolish-BookPreview.png` |
| 正式Windows构建 | **19:01:51成功，0错误／0警告，development=false、buildOptions=None**；未另行运行正式包，交互证据来自同源Development包 | `Logs/BookUiRound2-WindowsBuild01.json`、同名`.log`；`Builds/BookUiRound2/Windows/CardCards.exe` |
| 静态与保护 | 41份本轮前配置／场景／Prefab快照只有授权SampleScene改变，其余40份字节一致；构建自动写回URP留档后恢复。Assets缺失meta0、重复GUID0；差异空白检查见最终静态报告 | `Logs/BookUiRound2-StaticReview.json`、`Logs/BookUiRound2-Baseline/protected.json` |

本轮未执行Editor Play Mode、24战全流程回归或物理键鼠试玩。截图来自实际隐藏D3D11 Player临时URP相机／RenderTexture，不代表桌面背缓冲；两套专项输入均隔离，不读写普通玩家存档。未改Package、Unity版本、Layer、碰撞或动画事件。保留首轮未提交工作和无关未跟踪文件`h origin main`。分发须保留整个`Builds/BookUiRound2/Windows/`目录。

最短人工验收：运行本轮正式包，在整备查看更大的四操作与装备图标；拖放三部位及同部位互换，悬停仍有名称／AP说明；左上“查看地图”打开后返回；按Esc打开暂停，再按Esc继续，应恢复原整备。美术偏好与物理手感仍待用户试玩。学习报告`Docs/BookUiPolish-Learning.md`新增第二轮布局、透明命中与导航职责。

## 历史迭代：2026-12-05 书本清理、图标与倾斜网格（专项验证及正式构建完成）

依据：用户要求清理书本白边／顶部残留、提高饱和度和线条对比；使用提供的网格、边框及四操作图标，移除按钮文字与装备方底，并整体适配倾斜。以下为本次实际执行，时间为北京时间（UTC+8）；未提交或推送。

完成：清理书本外围及上沿，修整右页矩形补丁、左页旧操作底图与装备槽加号。网格和边框先去白、还原平面线稿，再与装备和落点提示统一投影到书页；保留5×3背包，不因参考图4×4改变容量。四操作顺序为静置／旋转／翻面／调整，切分排除右上杂物，名称及AP标签清空隐藏，悬停继续提供说明；调整期间图标高亮。装备沿用已有透明原图，移除运行时方底，先在逻辑平面等比居中再投影。鼠标落格与装备射线使用同一逆映射，拖拽跨背包与扁装备槽保持图像抓点。

接线：现有 `SampleScene` 的 Canvas 增加 `BookUiPresentation`、绑定六张Sprite并调整现有按钮／四个网格，控制器和Prefab引用保留。运行时通过 `BattleView.ApplyPlaytestLayout` 恢复同一布局，无需手动挂载或Inspector绑定。没有新增依赖、修改Unity／输入版本、Layer、碰撞或动画事件；本轮不处理背景画风和战斗卡面浮动边缘。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译与Development构建 | **18:04:22成功，0错误／0警告**，Unity2022.3.62f3c1；场景接线已保存 | `Logs/BookUiPolish-DevelopmentBuild03.json`、同名 `.log`；`Logs/BookUiPolish-authoring.json` |
| 实际Windows专项 | **18:05:19通过7组，运行错误0**，Direct3D11、1280×720，6张截图；本轮未执行Editor Play Mode或全流程24战回归 | `Logs/BookUiPolish-Player02.json`、同名 `.log`、同名 `-Screenshots/` |
| 几何与真实输入 | 15格与三个穿戴槽在0.73／1／1.27局部缩放下正反映射；倾斜包围盒空区拒绝命中；真实Input System虚拟鼠标检查四图标悬停、三个部位装备、同部位互换、错误部位／外部回滚、远端格偏心抓取、双击、空白取消及调整退出。实际Canvas mesh的同UV抓点误差要求小于2px；未改变原生命装备规则 | 最终Player报告的checks及inputDiagnostics |
| 素材与画面 | 实际查看本轮整备、穿戴、两个拖拽位置、操作说明和调整退出画面；书本外围显示背景，网格／框贴合，装备无方底。七张输出素材最外圈均透明；书本保留抗锯齿与浅色内页 | `Logs/BookUiPolish-BookPreview.png`、`BookUiPolish-ActionsPreview.png`；最终Player六张截图；`Logs/BookUiPolish-FinalBook.png`为其中一张截图的书本区域裁切 |
| 正式Windows构建 | **18:08:01成功，0错误／0警告，development=false、buildOptions=None**；正式包未另行运行，实际交互与画面证据来自同源Development包 | `Logs/BookUiPolish-WindowsBuild01.json`、同名 `.log`；`Builds/BookUiPolish/Windows/CardCards.exe` |
| 静态与保护 | C#／Markdown差异空白检查通过；Assets缺失meta0、重复GUID0。41份配置／场景／Prefab快照中只有本轮授权的SampleScene改变，其余40份恢复并核对一致；保留Unity场景固有空字段格式 | `Logs/BookUiPolish-StaticReview.json`、`Logs/BookUiPolish-Baseline/protected.json` |

输入使用隔离虚拟鼠标／键盘；测试在Start前关闭Run与存档服务，仅创建运行时装备，不读写正常玩家存档。截图来自实际隐藏D3D11 Player的临时URP相机／RenderTexture，不代表可见桌面背缓冲或物理鼠标手感。正式包分发须保留整个 `Builds/BookUiPolish/Windows/` 目录。美术偏好与物理拖拽手感待用户试玩。

过程记录：首次编译发现专项使用了Unity2022不存在的带参 `CanvasRenderer.GetMesh`，已改为无参读取且不销毁Unity持有的mesh；早期nographics构建有环境探针警告，最终D3D11构建0警告。Player01的互换检查错误要求生命不变，但短匕比剑多2生命；按既有满血换装规则修正夹具并拆开实例／返回格／生命断言后，Player02全部通过，未改生产规则。Unity构建自动写回的URP资产留档后恢复本轮原始字节，无关未跟踪文件 `h origin main` 保留。

最短人工验收：打开 `SampleScene` 或本轮正式包，查看书本外围和新网格；在战前向三个穿戴槽拖入对应装备，再将同部位装备直接互换，错误部位应回原位；悬停四个图标应显示名称与AP、按钮上没有文字。战中进入调整后图标高亮，悬停说明退出免费，再点一次退出。技术学习见 [书本倾斜界面学习](Docs/BookUiPolish-Learning.md)。

## 历史迭代：2026-12-04 治疗耗尽后的目标选择（Windows回归及正式构建完成）

依据：用户反馈旋转的治疗次数耗尽后仍需点击队友，要求同时排查其他操作。以下为本次实际执行，时间为北京时间（UTC+8），未提交或推送。

实现：静置、旋转、正面翻到背面及背面翻回正面统一在 `BattleActionResolver.AssignTargets` 跳过耗尽治疗的目标分配，结算继续沿用既有治疗次数限制。效果保留在只读计划中，用于悬停显示“回复生命0（治疗次数耗尽）”；职业治疗也使用同一提示。伤害、护盾等有效效果保留，必要的队友加盾选择仍存在；两段敌方效果之间只有耗尽治疗时，共用一次敌人选择。全满血不消耗治疗次数的既有行为保留。

接线：只修改共同目标规划、预览及验证脚本，沿用 `SampleScene`、既有BattleController／BattleView和Prefab，无新增Inspector绑定、组件、依赖、场景或项目配置修改。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译与测试包 | **18:39:14成功，0错误／0警告**，Unity2022.3.62f3c1，独立Development包 | `Logs/HealingTargets-DevelopmentBuild01.json`、同名 `.log` |
| 实际Windows自动回归 | **18:41:09通过58组，运行错误0**；Direct3D11、1280×720，29张截图；本轮未执行Editor Play Mode | `Logs/HealingTargets-Player01.json`、同名 `.log`、同名 `-Screenshots/` |
| 目标流程专项 | 15个生产控制器夹具覆盖三操作及双向翻面，有次数选敌再选己、耗尽只选敌；预览原因、取消无副作用、AP／姿态／操作次数、纯治疗零目标、职业治疗、有效加盾保留、敌→治疗→敌分组均通过 | 最终Player中5项新增目标规则检查 |
| 真实Canvas点击 | 使用真实“回春”祝福及旋转职业伤害；有次数时点敌后仍等待队友且资源尚未提交，点队友后才治疗；零次数时点敌即结算伤害与自身护盾，无回血或额外队友选择。已查看实际耗尽悬停截图 | 最终Player的 `Exhausted healing real UI`；`HealingUi-01-exhausted-rotation-preview` 截图 |
| 原规则回归 | 216场固定配装、432场轮盘对照、六次完整24战冒险均通过；不用轮盘124／120／104回合、伤亡2／2／2，使用轮盘97／96／88回合、伤亡1／1／0；不同死亡效果、退场完成才补位、永久阵亡、装备／祝福损失、介绍离开关闭、战中禁换位及存读档继续通过 | 最终Player对应规则／UI检查与 `FULLRUN SUMMARY` |
| 正式构建 | **18:42:31成功，0错误／0警告，development=false、buildOptions=None**；正式包未另行运行，实际回归来自同源Development包 | `Logs/HealingTargets-WindowsBuild01.json`、同名 `.log`；`Builds/HealingTargets/Windows/CardCards.exe` |
| 静态与保护 | 差异空白检查通过，Assets缺失meta0／重复GUID0；41个受保护配置／场景／Prefab与启动前快照逐字节一致 | `Logs/HealingTargets-StaticReview.json`、`Logs/HealingTargets-Baseline/protected.json` |

UI输入使用隔离Input System虚拟鼠标与实际Canvas，截图来自隐藏Player的URP RenderTexture；物理鼠标手感仍待人工试玩。所有检查使用 `Logs/RunVerificationHealingTargets-Player01`，不读写正常玩家存档。构建生成的URP写回另存 `Logs/HealingTargets-UniversalRP-build-generated.asset` 后恢复本轮启动前快照；无关未跟踪文件和此前未提交工作保留。

最短人工验收：给带敌方伤害的旋转装“回春”，受伤后用完两次治疗；下次旋转只点敌人应立即结算伤害和自身护盾。静置与双向翻面的混合治疗同样检查，仍有有效队友加盾时应继续要求选择队友。无需Inspector接线。技术学习报告见 `Docs/HealingTargeting-Learning.md`；分发保留整个 `Builds/HealingTargets/Windows/` 目录。

## 历史迭代：2026-12-04 死亡效果区分与延后补位（Windows回归及正式构建完成）

依据：用户要求怪物恢复原死亡效果，人物保持向上淡出，双方均等死亡效果播放完再补位。本节覆盖下方“双方纯向上”的历史表现；永久阵亡、战前重试及换装规则继续沿用。未提交或推送，时间为北京时间（UTC+8）。

实现：怪物恢复原右上漂移22／12像素消散，人物保留向上64像素淡出。`BattleView.RefreshCards` 把仍在退场的卡传入视觉布局；`CardFormationLayout` 保留各自卡位并跳过死亡卡的根变换，退场隐藏后由 `LateUpdate` 自动释放卡位，再让后续角色补位，无需等待额外战斗刷新。战斗判死、禁交互、射程及胜负结算仍即时执行；连续死亡逐个释放已完成的位置。沿用既有场景与Prefab，无新增Inspector绑定或依赖，无配置／Layer／碰撞／动画事件修改。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译及测试构建 | 18:16:47成功，0错误／0警告；独立Development包 | `Logs/DeathTiming-DevelopmentBuild01.json`、同名 `.log` |
| 实际Windows自动回归 | **18:18:50通过52组，运行错误0**；Direct3D11、1280×720，28张截图；本轮未执行Editor Play Mode | `Logs/DeathTiming-Player01.json`、同名 `.log`、同名 `-Screenshots/` |
| 死亡与补位专项 | 怪物轨迹恢复22／12、人物仍纯向上；双方存活邻居的根位置与大小在退场期间不变，反复刷新与暂停稳定；动画完成后真实逐帧等待自动补位，不调用Refresh推动；三只怪物错峰死亡保留各自未完成卡位；最终胜利重叠、全灭、换局取消与上一轮永久阵亡存读档继续通过 | 最终Player的 `Ordinary enemy death` 与 `Production casualty path`；本次已查看怪物／人物中间退场截图 |
| 原规则回归 | 216场固定配装、432场轮盘对照、六次完整24战冒险通过；不用轮盘124／120／104回合、伤亡2／2／2，使用轮盘97／96／88回合、伤亡1／1／0。完整冒险未弱化敌人、未强制胜利；死亡专项仍使用明确的准备夹具 | 最终Player的 `BALANCE`、`TURN BALANCE`、`FULLRUN SUMMARY` |
| 正式构建 | **18:20:13成功，0错误／0警告，development=false、buildOptions=None**。正式包未另行运行，实际回归来自同源Development包 | `Logs/DeathTiming-WindowsBuild01.json`、同名 `.log`；`Builds/DeathTiming/Windows/CardCards.exe` |
| 静态与保护 | 差异空白检查通过；无缺失meta／重复GUID；41个受保护配置／场景／Prefab与本轮Unity启动前快照逐字节一致 | `Logs/DeathTiming-StaticReview.json`、`Logs/DeathTiming-Baseline/protected.json` |

自动输入使用隔离Input System虚拟鼠标与真实Canvas；截图为实际隐藏Player的URP RenderTexture输出，物理鼠标手感仍待人工试玩。全部存档使用 `Logs/RunVerificationDeathTiming-Player01`，不读写正常玩家存档。构建自动写回的URP资产另存 `Logs/DeathTiming-UniversalRP-build-generated.asset` 后恢复启动前快照并核对hash；上轮未提交修改及无关未跟踪文件保留。

最短人工验收：多敌战逐只击杀，怪物按旧效果消散完后队伍才补位；我方至少两人时令前排阵亡，观察向上淡出完后后排才移动；退场中暂停／继续，不应提前补位。最新正式包为 `Builds/DeathTiming/Windows/CardCards.exe`，分发保留整个Windows目录。对应学习报告 `Docs/CasualtyRules-Learning.md` 已补视觉卡位、`LateUpdate` 与动画共同控制位置的职责说明。

## 历史迭代：2026-12-04 阵亡与站位（Windows自动回归及正式构建完成）

依据：本次四项优化要求及用户对“保留战前重试机制、结算后永久离队”的明确选择。规则见 `Docs/Plans/2026-12-04-casualty-and-formation.md`，优先于旧战后复活、战中换位规则。时间为北京时间（UTC+8），未提交或推送。

完成：我方阵亡者不再战后复活，携带装备与祝福不返还；存档只保留幸存者并紧凑站位，允许伤亡后继续招募及全灭空队伍终局。战斗中暂留死者身份播放退场，结算演出完成后清理名单。双方死亡纯向上64像素、0.85秒淡出，保留暂停冻结、禁交互及旧演出取消规则。战前可拖动换位；战中调整只换装，拖动与控制器API双重禁止换位，轮盘轮转不变。敌人点击不固定介绍，移出鼠标或死亡即关闭。

接线：沿用 `SampleScene`、`BattleController`、`BattleView`、`BattleInfoPanelView` 和既有卡面Prefab，无新增Inspector绑定。没有新增依赖、修改引擎／输入配置、场景、Prefab、Layer、碰撞或动画事件。既有战中退出恢复本场战前快照的规则按用户选择保留；结算后保存及继续不会复活死者。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译与测试包构建 | 17:34:46成功，0错误／0警告，Unity2022.3.62f3c1；独立Development包 | `Logs/CasualtyRules-DevelopmentBuild01.json`、同名 `.log` |
| 实际Windows自动回归 | **17:37:09通过52组，运行错误0**；Direct3D11、1280×720，28张截图；本轮未执行Editor Play Mode | `Logs/CasualtyRules-Player01.json`、同名 `.log`、同名 `-Screenshots/` |
| 本轮生产场景专项 | 通过真实前四场结算及招募建立合法双人档；真实鼠标战前换位、普通战斗／调整拒绝换位且无虚影／资源变化、调整仍可实际拖动换装；敌人点击后不固定，移出关闭；真实敌人攻击击杀我方，逐帧中间透明度与纯上移、暂停／刷新不重播；胜利移除死者及其装备祝福、保留幸存物品，Rewards实际存取及保存返回／继续／下一战均不复活；再击杀末名队员，退场后保存不可继续的Lost空队终局 | 最终Player报告 `Production casualty path`、`DeathUi-01/02/03` 三张截图。前四场为弱化敌人生命的专项准备，不代表平衡样本 |
| 敌方退场与存档服务 | 原独立死亡、胜利重叠、暂停及换局取消回归，新增只向上断言；服务验证死者携带物不转移、背包保留、伤亡后第8战招募、终局空队保存；保留512张地图、奖励及备份检查 | 最终Player报告 `Ordinary enemy death`、`RunServiceChecks` |
| 原规则与完整冒险 | 216场固定配装、432场有／无轮盘对照，以及种子141／271／811各三次不用／使用轮盘的24战冒险均完成；不用轮盘总回合124／120／104、观察伤亡2／2／2，使用轮盘97／96／88、伤亡1／1／0；完整冒险不降低敌人生命／攻击或强制胜利，仅加速表现 | 最终Player报告 `BALANCE`、`TURN BALANCE`、`FULLRUN SUMMARY`；自动策略不代表人工最优或平衡验收 |
| 正式Windows构建 | **17:38:21成功，0错误／0警告，development=false、buildOptions=None**；正式包未另行运行，实际回归来自同源Development包 | `Logs/CasualtyRules-WindowsBuild01.json`、同名 `.log`；`Builds/CasualtyRules/Windows/CardCards.exe` |
| 静态与配置保护 | 差异空白检查通过，Assets无缺失meta／重复GUID；41个受保护配置／场景／Prefab与Unity启动前快照逐字节一致；初始无关未跟踪文件保留 | `Logs/CasualtyRules-StaticReview.json`、`Logs/CasualtyRules-Baseline/protected.json` |

画面使用实际隐藏Windows Player的URP RenderTexture输出；已查看本轮普通我方及最终全灭的中间淡出截图。输入检查使用隔离Input System虚拟鼠标及真实Canvas，物理鼠标手感、永久死亡规则的整局平衡仍待人工试玩。分发需保留整个 `Builds/CasualtyRules/Windows/` 目录。

过程记录：首次沙箱Unity停在Sentinel授权窗口，关闭该进程后获准在沙箱外运行；先行Compile01碰到尚在编写的验证函数引用，未作为通过证据，最终由DevelopmentBuild01完整编译与Player01覆盖。构建自动写回的URP资产另存 `Logs/CasualtyRules-UniversalRP-build-generated.asset`，已恢复本轮启动前快照并核对hash，没有保留项目配置改动。所有自动检查使用 `Logs/RunVerificationCasualtyRules-Player01` 隔离目录，不读写正常玩家存档。

人工验收：打开正式包或 `SampleScene` → 战前拖动换位 → 开战后调整仅换装 → 悬停并点击敌人后移出 → 队员死亡时观察向上淡出 → 幸存者获胜后保存并继续，确认死者及携带物不回来。技术学习见 `Docs/CasualtyRules-Learning.md`。

## 历史迭代：2026-12-04 第二轮界面与换装（Windows自动回归及正式构建完成）

依据：用户本次十一项试玩反馈。新规则见 `Docs/Plans/2026-12-04-ui-equipment-polish.md`，优先于下方历史生命装备规则。以下均为本次实际执行，时间为北京时间（UTC+8）；未提交或推送。

完成：每只普通敌人独立0.85秒淡出、立即退出存活队列及交互，暂停冻结；最终胜利沿用既有演出且不重复接管此前死卡。人物／操作祝福均显示名称后的括号效果，悬停正文随内容增高。移除右上取消入口，点空白取消角色／目标；整备及整顿仅取消选角，不改变阶段或返还AP。满血换装保持新上限满血，受伤只改上限并夹取；同部位装备直接拖放交换，旧物回来源原格，满背包也可换。隐藏书本人名、背包操作说明、底部战况／消息及其深色底板、中间文字播报；中间行居中放亮色描边行动点及开始战斗／结束回合。

接线：`SampleScene` 沿用既有Canvas、BattleView、BattleInfoPanelView、RunView、网格和卡面Prefab；`ApplyPlaytestLayout` 由局部作者工具与运行时共用。既有隐藏对象和序列化引用保留，不重建场景或要求人工Inspector操作。无新增Package、Prefab、Layer、碰撞或动画事件，无引擎／输入设置变更。实际配置仍为Unity2022.3.62f3c1、URP14.0.12、Input System1.14.2、activeInputHandler=1。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译与局部场景接线 | 两次局部刷新成功，退出码0；本轮未运行Editor Play Mode，以下为真实Windows Player证据 | `Logs/UiPolish-Authoring02.log`，入口 `BookUiAuthoring.RefreshPlaytestLayout` |
| 最终测试包构建 | 15:26:36完成，0错误／0警告；独立Development包只用于验证 | `Logs/UiPolish-DevelopmentBuild03.json`、同名 `.log`；`Builds/UiPolish/Development/` |
| 最终Windows实际自动回归 | **15:29:09完成51组，运行错误0**；Direct3D11、1280×720，25张截图 | `Logs/UiPolish-Player03.json`、同名 `.log`、`Logs/UiPolish-Player03-Screenshots/` |
| 换装规则 | 整备／整顿／奖励三阶段；满血增上限、受伤保留与降上限夹取；满背包／跨角色同部位互换、ID与来源格保留、失败及预览无副作用、读档及姿态不补血。执行生产Controller／网格API，拖拽视图预检与模型共用CanTransfer；未用物理鼠标验收拖放手感 | 最终Player03的 `Equipment production API` 检查 |
| 实际界面输入及说明 | 隔离Input System虚拟鼠标驱动真实Canvas；选角色、开始战斗、翻面、背包及空白点击；验证整备／选目标／普通选角／整顿取消保持资源；按钮、角色与空背包不误取消。三槽和三操作括号效果完整，正文高度与屏幕范围通过；隐藏项及中央控件位置亮色通过 | 最终Player03的 `Playtest UI`、`inputDiagnostics`；截图前缀 `PlaytestUi-01/02/03` |
| 死亡表现 | 确定单体祝福实际击杀第一只敌人；中间透明度、0血显示、禁止射线、重复刷新不重播、暂停冻结、结束不复活、新冒险取消；第一只尚在淡出时击杀最后一只，胜利仅驱动最后一张并正常进入奖励 | 最终Player03的 `Ordinary enemy death`；`Presentation-02-individual-monster-dissolve-20261204-072826-619.png` |
| 原规则与整局回归 | 216场配装横截面、432场轮盘对照；三次不转轮盘24战完成（108／114／97回合），三次每个可用我方回合转轮盘24战完成（95／94／88回合），六局观察倒地0；奖励策略改用直接换装，未降低敌人数值或强制胜利 | 最终Player03的 `BALANCE`、`TURN BALANCE`、`FULLRUN SUMMARY`；自动策略不能证明人工平衡 |
| 最终Windows正式构建 | **15:29:43成功，0错误／0警告**，报告 `development=false`、`buildOptions=None`；正式包关闭Unity右下Development Build标记 | `Logs/UiPolish-WindowsBuild02.json`、同名 `.log`；入口 `Builds/UiPolish/Windows/CardCards.exe` |
| 正式包启动 | 隐藏启动实际Release，D3D11初始化后存活且无运行异常，隔离存档；15:33记录后只关闭本轮自启进程，保留用户旧程序。仅为启动检查，未在Release重跑完整游戏或物理鼠标 | `Logs/UiPolish-ReleaseBoot.json`、同名 `.log` |
| 静态与配置保护 | Assets缺失meta0、重复GUID0，C#／Markdown差异空白检查通过，36个Package／ProjectSettings／Settings受保护文件与本轮启动前快照逐字节一致 | `Logs/UiPolish-StaticReview.json`、`Logs/UiPolish-Baseline/protected.json` |

截图来源为真实D3D11测试Player的URP RenderTexture输出，不是可见桌面背缓冲或人工物理鼠标。实际查看了本轮完整人物祝福、操作括号效果、中央控件和怪物中间淡出截图；其余图片已生成但未逐张人工复核。人工仍需确认拖放手感、界面可读性和最终玩法平衡。正式分发保留整个 `Builds/UiPolish/Windows/` 目录；不要把Development目录当最终试玩包。

过程记录：Player01发现空网格因不参与射线而误判空白，已补网格矩形检测；画面发现底部文字隐藏后深色底板残留，已同时隐藏。Player02在已通过UI／装备后因死亡验证采用随机起始祝福而未完成预定攻击；夹具改用生产API装确定单体祝福，Player03完整通过，未因此修改伤害规则。早期Release构建保留为中间记录，最终以WindowsBuild02为准。Unity构建写回的URP序列化另存 `Logs/UiPolish-UniversalRP-build-generated.asset`，原文件已从本轮快照恢复；没有用Git回退已有工作，也未删除初始未跟踪文件。

人工最短验收：打开本轮正式包或SampleScene → 同部位新胸甲直接拖进旧胸甲槽，检查旧物回原格 → 分别在满血和受伤时换生命装备 → 看人物及操作括号效果 → 选目标后点空白 → 一场多敌战斗逐只击杀并暂停观察淡出。技术学习报告：`Docs/UiEquipmentPolish-Learning.md`。

## 历史迭代：2026-12-04 试玩修复（最终Windows自动验证通过）

依据：本次用户提出五项试玩问题及两张背景导入，并明确所有姿态伤害应使用统一角色攻击力，伤害祝福说明的倍率表示该操作总伤害。规则修订见 `Docs/Plans/2026-12-04-playtest-fixes.md`。本节优先于下方历史状态；时间为北京时间（UTC+8）。未提交或推送。

完成：轮盘每个我方回合全队一次、1 AP；攻击固定为角色初始上端攻击与装备之和，不随姿态变化；伤害祝福替换职业基础伤害、保留职业非伤害效果，攻击8的镜刃只造成12。移除左下额外祝福栏，操作悬停显示对应祝福及最终整数数值，去掉射程数值和重复伤害句。敌人头顶区分普攻／重击，显示鼓舞与暗语后的数值，浅色字加深色描边；详情说明基础循环和范围外跳过。近战射程2、祭司4，三Boss分别3／4／4。

接线：`SampleScene` 既有 `Canvas/Background` 和 `RunView` 已绑定森林／汹涌暗泉／骷髅巢穴三张Sprite；第9–16／17–24战使用新图，Boss奖励不提前换图、继续后与读档按阶段刷新。旧 `EquippedSkill` 场景对象保留但隐藏且不注册点击，刷新与作者工具不会重新显示；真实三祝福槽数据和奖励接收保留。没有新增挂载要求，无需人工Inspector绑定。未安装包、更改引擎／输入设置、Layer、碰撞或动画事件。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity导入与接线 | 三背景同步导入为Single Sprite，保存现有场景；两张PNG与用户源图SHA256一致 | `Logs/PlaytestFixes-Authoring.log`、`Logs/MapBackground-authoring.json`、静态报告 |
| 真实Editor Play Mode | 02:44:09完成47组、运行错误0，Null图形；早于最终意图描边和敌人详情截图检查，最终代码由下方Player02覆盖 | `Logs/PlaytestFixes-PlayMode02.json`、同名 `.log` |
| 固定攻击与镜刃 | 三基攻、带／不带+5装备、旋转与双向翻面，24种真实Controller组合；8→12、13→19向下取整；单次伤害、无隐藏职业叠伤，预览与结算一致 | 最终Player02的SkillRuleChecks与 `PRODUCTION MIRROR-BLADE HOVER` |
| 轮盘与敌人 | 连续四回合恢复、同回合拒绝重复、不刷新战斗资源；4096种子×4回合；真实Canvas点击与1.8秒动画／暂停；敌人普攻4→重击8、鼓舞2再暗语×2实际伤害20，后排近战超射程跳过，前排倒下后紧凑进入范围 | `TurnWheelRuleChecks`、最终Player02的checks与分布记录 |
| 地图与存档 | 1／8／9／16／17／24战背景、8Boss奖励与下一地图；有效快照真实Save／Resume恢复9／17战背景，Image不拦截鼠标 | 最终Player02的背景checks与两张背景截图 |
| 自动对战与完整冒险 | 216场固定配装横截面、432场不用／首回合转轮盘对照；三次不用轮盘24战通关（108／115／98回合），三次每个可用我方回合转轮盘24战通关（95／96／88回合，分别转95／96／88次），六局观察倒地0。未降低敌人生命或攻击，未强制胜利 | 最终Player02的 `BALANCE`、`TURN BALANCE`、`FULLRUN SUMMARY`；自动策略不代表人工最优解 |
| 最终Windows构建 | 02:49:47成功，0错误／0警告；输出 `Builds/PlaytestFixes/Windows/CardCards.exe` | `Logs/PlaytestFixes-WindowsBuild02.json`、`Logs/PlaytestFixes-Build02.log` |
| 最终Windows实际运行 | 02:52:06完成48组、运行错误0，Direct3D11、1280×720、21张截图；重点复核镜刃最终数值、敌人循环／射程详情和暗语浅色意图，并与Player01两新背景画面核对 | `Logs/PlaytestFixes-Player02.json`、同名 `.log`、`Logs/PlaytestFixes-Player02-Screenshots/` |
| 静态与配置保护 | Assets无缺失meta、无重复GUID；两源图原样导入；37个受保护文件与Unity启动前快照逐字节一致；C#／Markdown差异空白检查通过，保留Unity序列化空字段原格式 | `Logs/PlaytestFixes-StaticReview.json`、`Logs/PlaytestFixes-Baseline/protected.json` |

画面来源为隐藏Windows Player的URP RenderTexture输出，自动UI检查使用真实Canvas射线及点击事件；并非人工物理鼠标试玩或可见窗口背缓冲证明。没有为自动样本额外调整生命／倍率；新伤害语义与近战射程会改变战长、后排威胁，最终平衡、时长及物理操作手感仍需人工试玩。镜反自然领取发生在末战奖励，不代表整局镜反构筑已验证平衡。

中间证据保留：PlayMode01因验证夹具引用未完成的辅助方法而编译失败，已改为直接遍历并由PlayMode02／Player覆盖。首次沙箱内Unity启动未完成初始化，停止该次进程后获准在沙箱外执行；Authoring成功。Build01有一条Null图形环境无法更新探针的警告；最终Build02启用D3D11后0警告。两次构建自动补写的URP序列化另存 `Logs/PlaytestFixes-UniversalRP-build-generated*.asset`，工程文件从启动前快照恢复；没有保留关键项目配置改动。Player01为意图颜色复核前47组版本，最终以Player02为准。

技术学习报告：`Docs/PlaytestFixes-Learning.md`。人工验收：正常打开 `SampleScene` 或最终Windows程序；镜刃悬停应显示攻击8、伤害12，实打扣除12（护盾先抵挡）；轮盘本回合使用后禁用、结束敌方回合后恢复；查看敌人详情的4／8循环与射程；第9／17战及读档后观察新背景。分发需保留整个Windows输出目录。

## 历史迭代：2026-12-03 Turn 轮盘与镜反（Editor及Windows自动验证通过）

依据：用户明确同意 [轮盘与镜反规划案](Docs/Plans/2026-12-03-turn-wheel-and-mirror-design.md) 的全部六项审查清单，并授权执行。以下为本次实际证据，时间采用北京时间（UTC+8）。未提交／推送。

实现：顶部中央独立轮盘，1 AP、每战全队一次、四等概率、自动停稳；斩半／轮转／暗语／反转按批准契约结算；第19祝福镜反为最高档翻面、自身150%护盾力与一次最多12返伤；有效敌方意图预告、蓄力提交窗口、Boss阶段衔接、暂停／退出／重开与独立随机流。新章节 `forest_turn_v1`、格式4、独立目录，旧 `forest_blessings_v1` 及更早存档保留，不自动迁移或加载。原18个祝福的定义、资产和GUID未改。

接线：现有 `SampleScene` 的 `BattleView.Initialize()` 自动且幂等生成 `Canvas/BattleWheel`、绑定按钮和控制器，置于暂停／横幅层之下；镜反沿用翻面槽、祝福奖励与存档链。无需手动 Inspector 操作。没有重建场景、改Layer／碰撞／动画事件、安装包或更换输入／引擎。历史 `BookUiAuthoring.Apply()` 未运行，仅添加其局部调用同一轮盘初始化方法，避免重建现有Canvas。

| 本次实际验证 | 结果与边界 | 证据 |
| --- | --- | --- |
| Unity编译及真实Editor Play Mode | 23:37通过39组检查、运行错误0；Unity2022.3.62f3c1，Null图形；不是字形／布局证明。此后新增奖励覆盖和文字描边，由最终构建编译与Player02覆盖 | `Logs/TurnWheel-PlayMode01.json`、同名 `.log` |
| 规则与生命周期 | 1AP一次、连点、AP0静置、选目标／整顿／暂停门禁、组件禁用续转、退出取消、1–4存活阵型和倒地身份；半上限向下取整／护盾／打断／Boss／胜利；整回合暗语实际伤害与到期；8类模板的6种意图覆盖、一次推进和Boss阶段；镜反两个翻面方向、一次吸收返伤、12上限、无治疗次数、到期、致死双灭与已发动重击不能补打断 | `TurnWheelRuleChecks.cs`；Editor01及Player02的checks |
| 独立随机与真实UI | 4096种子可复现，斩半／轮转／暗语／反转分别1032／997／1007／1060次；真实Canvas射线和点击启动全部四结果、完整1.8秒动画、暂停冻结、同节点重进结果一致、不推进奖励随机、转动中返标题无残留 | `TurnWheelVerification.cs`；同报告checks和`WHEEL DISTRIBUTION` |
| 原规则回归 | 512张种子地图、保存安全／备份、开局与招募、三槽／AP／射程／回血／临时盾／破绽／蓄力等；216场正常生命与攻击值固定配装对战、三次真实不转轮盘冒险均通关（83／75／73回合，观察倒地0） | 原 `BlessingVerification.Suite` 本次重新执行，Editor01及Player02 |
| 有／无轮盘对照 | 432场＝3种子×3配装×24节点×2策略，全部胜利、无回合上限中止；每场新建队伍，未降低敌人生命或原始攻击。轮盘策略不看隐藏结果，一律首回合转一次；只跳过轮盘表现时间。逐场记录结果／战长／净损血／倒地／实际落点／镜反次数 | Player02的 `TURN BALANCE`，汇总见下表 |
| 真实轮盘完整冒险 | 种子141／271／811各24战通关，生产路线／奖励／招募／装备／恢复及4／8／16战保存重读；总回合81／84／76，观察倒地0。每战开场真实随机落点，未强制胜利，只加速演出 | Player02的 `TURN FULLRUN SUMMARY` |
| 镜反正式奖励池与领取 | 使用实际19祝福池、所有槽已满状态，4096种子×3阶段＝12288次正式Generate；三候选均去重，前两阶段不出现镜反，第三阶段出现305次、首次seed18。真实seed141第24战自然出现镜反，正式ClaimSkill领取到翻面槽，保存重读不丢失 | Player02的 `TURN MIRROR REWARD POOL`、`TURN MIRROR REAL CLAIM`，奖励截图 |
| 最终Windows构建 | 23:45:26成功，0错误／0警告，9.884秒。编译了文字可读性与新增奖励检查的最终源码 | `Logs/TurnWheel-WindowsBuild02.json`、`Logs/TurnWheel-Build02.log`；`Builds/TurnWheel/Windows/CardCards.exe` |
| 最终Windows实际运行 | 23:47:08通过41组检查、运行错误0；Direct3D11、1280×720、Microsoft YaHei。以上回归／对照／完整冒险均在新Player实际重新执行 | `Logs/TurnWheel-Player02.json`、同名 `.log` |
| 真实画面 | 17张实际Player截图，四结果、转动暂停、悬停说明、4v4、镜反状态和自然奖励；复核后轮盘112直径不遮挡内侧卡面血盾／敌人意图。首次截图的深色状态可读性不足，最终改浅金／浅紫白字加深描边。截图使用URP RenderTexture；隐藏窗口背缓冲与物理鼠标手感未验证 | `Logs/TurnWheel-Player02-Screenshots/`；01目录保留原可读性对照 |
| 静态与资源保护 | 已跟踪差异及新增C#／Markdown空白检查通过；Unity `.meta` 空字段沿用 `key: ` 格式，保留其行尾空格。Assets无缺失meta、无重复GUID。140个保护文件SHA256与本次Unity启动前快照一致；Packages、ProjectSettings、Settings、场景和Prefab无最终差异。Unity2022.3.62f3c1、URP14.0.12、Input System1.14.2、activeInputHandler1 | `Logs/TurnWheel-StaticReview.json`、`Logs/TurnWheel-Baseline/protected.json`；注意快照在内容编辑后、Unity启动前捕获，原18祝福不变另由Git差异证明 |

固定配装对照（每档每策略72场）：

| 配装 | 不用轮盘：平均回合／净损血／倒地 | 开场必转：平均回合／净损血／倒地 |
| --- | --- | --- |
| 基础 | 4.917／9.208／5 | 4.542／10.375／6 |
| 普通 | 3.833／2.611／0 | 3.847／4.208／0 |
| 较强 | 2.806／2.347／0 | 2.944／3.431／0 |
| 全部 | 3.852／4.722／5 | 3.778／6.005／6 |

按实际落点与相同条件的不转基线比较：斩半39场平均少1.231回合、少损血3.487；轮转63场多0.286回合、多损血4；暗语69场多0.275回合、多损血2.754；反转45场少0.111回合、少损血0.644。这里只包含72个独立种子／节点落点，重复三档配装，短样本斩半18.1%、暗语31.9%，不能替代长期各25%的定义。策略沿用原即时收益启发式，尚未针对暗语／站位风险优化；测试不证明开场必转是好策略。已批准的概率、数值和次数未因采样擅自调整。

镜反的独立夹具验证了真实返伤，但三次自然成长冒险仅在第一局最后一战后领取它，记录实战镜反次数均0，固定配装也不含它；因此这些完整冒险和对照不证明镜反平衡。第一次自然镜反选择替代原奖励启发式以覆盖领取链，已在报告警告中说明；发生于第24战后，无后续对战影响。人工仍需试玩镜反构筑、何时值得转、负面结果可读性、物理鼠标、整局节奏与主题感，不能把自动全胜视为最终平衡。

过程边界：首次沙箱Unity启动停于Sentinel授权窗口、未产生日志；停止该无进展进程后使用已批准的沙箱外Unity执行。Editor01／Player01均通过；首轮无图形构建Build01成功但有1条环境探针警告，最终启用D3D11构建02为0警告。文字可读性修复、新增镜反奖励覆盖后，Player02通过最终版本；没有把旧轮次通过替代新代码验证。

构建自动写入的URP资产另存 `Logs/TurnWheel-Baseline/UniversalRP-BuildGenerated.asset`，随后恢复启动前字节并核对hash。所有验证使用 `Logs/RunVerificationTurnWheel-*` 隔离目录，未读写正常玩家存档；旧目录仅检查文件存在。无关未跟踪文件 `h origin main` 保留。技术学习见 [Turn轮盘与镜反学习](Docs/TurnWheel-Learning.md)。

## 上一轮：2026-12-03 祝福与整数数值重构（Editor及Windows自动验证通过）

依据：用户认可详细建议、补充“技能改称祝福、主要为攻击／护盾／治疗、整数与50%步进”，审查规划后明确授权执行。规则基线见 [本次设计](Docs/Plans/2026-12-03-blessings-design.md)，使用方法见 [README](README.md)。

本次实现范围：三个操作祝福槽与18种祝福；开局每操作一个普通候选供三选一，招募追加普通祝福三选一；1–4人开战确定2／2／3／4 AP，归零不自动结束；每回合操作次数限制；姿态后祝福属性；攻击力／护盾力／回血力与整数固定装备；双方临时护盾、每角色每战2次祝福治疗；有限跨战恢复；敌人模板、蓄力打断、破绽、独立Boss与阶段；持久奖励与遭遇快照。

新章节 `forest_blessings_v1` 使用独立目录和存档格式4。旧 `forest_run_24_v2` 原文件保留，新版不继续旧规则冒险，不自动迁移或覆盖。取消历史战前生命装备穿脱补满；装备只增上限。开局和招募选择必须完成，保存后重读候选不变。

接线方式：复用现有SampleScene、RunRoot与书页／奖励／招募UI，新流程和三槽由现有组件运行时展示，无新增手动Inspector步骤。临时盾条不依赖旧护盾上限；意图与详情展示破绽、蓄力进度、阶段，行动预览使用最终整数及条件。未授权引入依赖或更改引擎／关键设置。

| 证据层级 | 本条记录状态 |
| --- | --- |
| 代码与内容 | 本轮Unity已编译并运行真实SampleScene，18种祝福与队伍资产、New Input System、三槽角色详情及存档接入通过自动检查 |
| 静态差异 | 全部差异`git diff --check`通过；18祝福倍率均为50%步进，新祝福相关资产／脚本meta齐全、Assets内无重复GUID。Packages、ProjectSettings、场景、Prefab及Settings均无最终差异；实际版本与输入配置符合基线 |
| Unity编译／规则与真实Play Mode | **通过**，22组检查、运行错误0；2026-12-03北京时间17:38完成，Unity2022.3.62f3c1、Null图形640×480。证据：`Logs/Blessings-PlayMode06.json`、`Logs/Blessings-PlayMode06.log` |
| 服务与保存重读 | 512张种子地图校验、敌群生命预算、祝福权重／无重复／保底、校验和／备份／安全恢复；开局候选读档不变且可领取、三槽及招募保存重读；同见PlayMode06报告checks |
| 正常数值独立对战 | 3种种子×24战位置×基础／正常／强力三档，共216场；未降低敌人生命或原始攻击，216胜、0败、0回合上限中止；记录回合、伤亡、净损血。属于每场新建队伍的横截面，不代表完整奖励成长。见PlayMode06报告`BALANCE`记录 |
| 三次真实完整冒险 | 种子141／271／811均通过生产路线、真实奖励、招募、装备、恢复及保存重读推进至24战通关，总我方回合分别83／75／73，观察阵亡均0。只为加速跳过演出，未改战斗规则、敌人生命、奖励、装备或恢复，未强制胜利。见同报告`FULLRUN SUMMARY` |
| 开局真实UI交互 | PlayMode06新增：活动RunView文字无“技能”、开局标题正确，装备候选／跳过／继续控件隐藏；使用真实Canvas射线定位并派发候选与接收者点击，确认对应祝福已装配。Null图形只能验证状态和射线，不能验证实际字形布局 |
| 首轮Windows构建与运行 | 首轮Player01在Direct3D11、1280×720通过自动规则与完整冒险；图形复核发现开局仍有历史技能标题／装备空栏，随后已修复。本结果是中间基线，不代表最终UI版本通过 |
| 最终Windows构建 | **Succeeded，0 errors／0 warnings**；北京时间17:40完成，10.46秒。`Logs/Blessings-WindowsBuild02.json`、`Logs/Blessings-Build02.log`；入口`Builds/Blessings/Windows/CardCards.exe`，分发须保留整个Windows目录 |
| 最终Windows运行／截图 | **通过，22组检查、运行错误0**；北京时间17:41完成，Direct3D11、1280×720、Microsoft YaHei。`Logs/Blessings-Player02.json`、`Logs/Blessings-Player02.log`、`Logs/Blessings-Player02-Screenshots/`。实际Player复跑216对战及3完整冒险，结果与Editor06一致；7张图已逐张复核标题、候选、接收者、整备、三槽、意图、奖励，无此次旧术语及空栏问题。截图为实际UI的URP RenderTexture输出，隐藏窗口背缓冲及物理鼠标手感未验证 |
| 人工试玩与平衡 | 待验证。十八种祝福及24战生命表为第一轮调试基线，尚不能声称“有来有回／有惊喜”已获实测确认 |

自动测试证明本次样本与规则流程可运行，不证明最终平衡或主观惊喜。最终PlayMode06中基础／正常／强力配装平均战长约4.92／3.83／2.81回合，Boss平均10／7.67／5.67回合。正常配装第8／16／24战为8／8／7回合；三次真实完整冒险最终Boss均5回合，第二阶段各观察到3个我方回合。真实冒险使用实际奖励成长，与固定配装横截面不同，不宜直接比较数值难度。

保留`Logs/Blessings-PlayMode05.json`作为内容调整前基线：当时基础／正常／强力配装Boss平均6／4.67／3.33回合。内容调整后06重新覆盖全部样本；05通过不能替代最终数据。三次真实整局仍无倒地，强力构筑部分普通战短于原定目标，人工仍需评价攻守取舍、过强组合、后半程重复度及惊喜；一个种子的第一Boss用了13回合，奖励成长差异仍需试玩评估。物理鼠标手感另验。技术学习见 [祝福实现学习报告](Docs/Blessings-Learning.md)。

中间失败01–04保留供排查，不混入最终通过结论：`Logs/Blessings-PlayMode01.json`为验证流程未先完成新开局祝福导致进入节点失败；`02`暴露地图阶段读档后开局祝福装配权限未恢复，已限定待选开局祝福放权且领取后关闭；`03`为Boss提示改写后验证仍匹配旧文字，已同步断言。独立审查另修复了Boss预告行动被阶段替换、跨阶段重复蓄力、群攻击杀补位扩大射程和落单支援强化提前过期，并加入真实控制器回归；`04`为等待演出时累计5000帧触发的验证驱动误报，改为实际推进计数与实时时限。完整三局先在05记录完成，调整数值和UI后06及Player02再次通过。JSON与对应日志保留原结果。

构建自动补写的URP资产已另存`Logs/Blessings-Baseline/UniversalRP-BuildGenerated.asset`，随后恢复任务前字节，SHA256与`Logs/Blessings-Baseline/UniversalRP.asset`一致。测试只写`Logs/RunVerificationBlessings-*`隔离目录；旧档检测只读文件存在信息，未加载或修改正常游戏存档。无提交／推送；无关未跟踪文件`h origin main`保留。

历史下列通过记录仍按原日期和原规则保留，其中AP、生命装备补满、单技能槽、压力敌人及v2→v3迁移均已由本轮替代。

## 历史交付：2026-12-03 战前生命装备补满与旋转单击

依据：用户本次试玩反馈，要求战前穿戴生命装备后当前生命等于新上限，战斗中仅增加上限；无名剑客旋转选敌人应只点击一次。

- 在`BattleController.TryMoveEquipment`成功转移并重算属性之后，仅`Preparation`阶段且接收者生命上限实际增加时回满生命。拖放、双击穿戴及角色间转移共用此入口。护盾不回满；卸装继续夹取，原槽放回、非生命装备、失败操作、战斗整顿、奖励整理及读档均不触发治疗。
- 根因确认：职业旋转与装配的单体旋转技能分别申请目标，导致玩家需要重复点击。`BattleActionResolver.BuildPlan`现在让连续同类单体效果共用一个目标索引；职业→技能的结算顺序、数值来源、一次扣点和最后切形态保持。显式双目标仍独立选取，敌我混合效果仍按段选择，目标死亡后后续效果跳过。

**无需手动场景／Prefab／Inspector接线。**生产改动仅以上两个现有脚本；沿用现有Button、uGUI事件、输入模块、装备和存档结构。未改资源数据、场景、Prefab、Layer、碰撞、动画、Unity版本、Packages或ProjectSettings。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译与完整战斗UI Play Mode | 45项通过、运行错误0；北京时间12月2日23:59完成，Null图形640×480。覆盖装备补血／不补血边界、单次真实鼠标按下松开完成职业＋技能旋转、伤害与AP、既有四操作及UI | `Logs/EquipRotate-BattleUI-PlayMode.json`、`Logs/EquipRotate-BattleUI-PlayMode.log` |
| 完整冒险Play Mode | 46项通过、运行错误0；北京时间12月3日00:02完成，Null图形640×480。新增职业＋技能共享目标、重复提交防重、双目标降级及敌我混合分段检查，既有冒险／横幅／奖励／存档回归通过 | `Logs/EquipRotate-PlayMode.json`、`Logs/EquipRotate-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors／0 warnings；北京时间12月3日00:03完成，用时18.653秒，构建进程退出码0 | `Logs/EquipRotate-WindowsBuild.json`、`Logs/EquipRotate-Build.log` |
| Windows完整战斗UI实际运行 | 46项通过、运行错误0；北京时间12月3日00:05完成，Direct3D11、1280×720。包含装备生命规则和真实UI输入模块的一次敌卡点击旋转检查，含中文字符检查 | `Logs/EquipRotate-BattlePlayer.json`、`Logs/EquipRotate-BattlePlayer.log` |
| Windows完整冒险实际运行 | 46项通过、运行错误0；北京时间12月3日00:06完成，Direct3D11、1280×720。技能、冒险、奖励、横幅、暂停和隔离存档回归通过 | `Logs/EquipRotate-Player.json`、`Logs/EquipRotate-Player.log` |
| 静态检查 | 41个保护文件与本轮基线SHA256一致，无资源删除／缺失meta；C#与Markdown差异空白检查通过。Unity2022.3.62f3c1、URP14.0.12、Input System1.14.2及`activeInputHandler: 1`保持 | `Logs/EquipRotate-StaticReview.json`、`Logs/EquipRotate-Baseline/protected.json` |

最新试玩入口：`Builds/EquipRotate/Windows/CardCards.exe`，需要保留整个Windows输出目录。可观察验收：受伤角色在战前穿戴生命+10装备后回满到新上限；战中整顿穿戴同一装备保持当前生命、只提高上限；无名剑客装配单体旋转技能后选择旋转，只点击一次射程内敌人就结算职业与技能、旋转并扣1AP。技术学习报告见`Docs/EquipRotate-Learning.md`。

完整冒险只使用`Logs/RunVerification-EquipRotate-Editor-01`及`Logs/RunVerification-EquipRotate-Player-01`隔离存档，独立战斗夹具隔离Run／菜单且不初始化正常存档服务；未读取或修改用户正常游戏存档。流程夹具会补充测试物品／技能、调整敌方生命并制造伤亡，不能证明原始数值平衡或整局时长；本次自动鼠标事件检查不替代人工操作手感。构建自动补写URP资产已另存`Logs/EquipRotate-UniversalRP-build-generated.asset`并恢复任务基线。此前未提交修改及无关未跟踪文件`h origin main`保留；未提交／推送。

## 历史交付：2026-12-02 详情避让、回合横幅与战后演出

依据：本次用户要求人物／怪物详情避让对应卡面；双方回合与战斗胜负显示参考《杀戮尖塔》的横幅，胜利后先让怪物逐渐消散，再显示奖励。

- 人物、怪物与招募候选详情按源卡实际可见范围选择左右／上下空位，纳入透视、悬停放大、浮动和血盾条／怪物意图；最终布局后重新定位。悬停我方人物只展示信息，不改变操作者或左页选择。装备继续使用原鼠标定位。
- 双方回合开始播放约0.9秒的暗色金字横幅，普通刷新不重播；横幅期间禁止行动与装备操作，敌方AI等横幅结束才行动。胜负横幅约1.2秒，失败标题使用红色强调。
- 胜利顺序为“战斗胜利”横幅→最后仍可见敌卡约0.85秒渐隐并向右上轻移→招募／奖励；已经隐藏的敌人不会重新出现。失败先显示“战斗失败”再打开终局界面。
- 胜负判定、奖励生成与存档立即执行，只延后打开结果界面。暂停冻结演出；返回标题、换局、重开及恢复存档取消旧动画，避免旧回调打开奖励。读取已保存的奖励直接恢复结算界面，不重播横幅；同时修复此时重建的怪物卡错误显示在奖励背景的问题。

**运行时自动接线，无需手动设置场景、Prefab或Inspector。**`BattleView.Initialize`在现有Canvas下创建`BattleTransition`，层级位于存档／暂停界面下方。未新增Layer／碰撞／动画事件／Shader／依赖，Unity 2022.3.62f3c1、URP14.0.12、Input System1.14.2及`activeInputHandler: 1`实际配置保持不变。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译及独立战斗规则Play Mode | 24项通过、运行错误0；北京时间15:59完成，Null图形640×480。覆盖既有人数AP、四行动、形态及装备规则 | `Logs/Presentation-BattleRules.json`、`Logs/Presentation-BattleRules.log` |
| 完整战斗UI Play Mode | 43项通过、运行错误0；北京时间16:25完成，Null图形640×480。覆盖真实四人悬停、队形、目标选择、调整、详情与战斗控件回归 | `Logs/Presentation-BattleUI-PlayMode.json`、`Logs/Presentation-BattleUI-PlayMode.log` |
| 完整冒险Play Mode | 45项通过、运行错误0；北京时间16:29完成，Null图形640×480。覆盖横幅、锁定、敌人等待、暂停／取消、胜败延后界面、即时保存、奖励读档及既有冒险回归 | `Logs/Presentation-PlayMode.json`、`Logs/Presentation-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors／0 warnings；北京时间16:31完成，用时12.059秒 | `Logs/Presentation-WindowsBuild.json`、`Logs/Presentation-Build.log` |
| Windows完整冒险实际运行 | 45项通过、运行错误0、进程退出码0；北京时间16:34完成，Direct3D11、1280×720、Microsoft YaHei，29张渲染截图 | `Logs/Presentation-Player.json`、`Logs/Presentation-Player.log` |
| Windows完整战斗UI实际运行 | 44项通过、运行错误0、进程退出码0；北京时间16:33完成，同为Direct3D11、1280×720，另包含真实图形下的中文字符检查，10张渲染截图 | `Logs/Presentation-BattlePlayer.json`、`Logs/Presentation-BattlePlayer.log` |
| 静态资源保护 | 41个场景／Prefab／渲染设置／Packages／ProjectSettings保护文件与本轮基线字节一致；累计修改Assets（含前次工作）meta齐全，无资源删除，两份新增脚本GUID各唯一 | `Logs/Presentation-StaticReview.json`、`Logs/Presentation-Baseline/protected.json` |
| 实际画面复核 | 已查看人物／怪物／招募详情避让、双方回合横幅、胜利横幅、敌卡半透明渐隐、延后奖励和失败横幅；奖励读档后背景无怪物卡 | `Logs/Presentation-Player-Screenshots/`、`Logs/Presentation-BattlePlayer-Screenshots/`；来自Player内URP相机／RenderTexture，并非桌面截图 |

最新试玩入口：`Builds/Presentation/Windows/CardCards.exe`，分发需保留整个Windows输出目录。可观察验收：悬停人物／怪物，详情在其周围且不覆盖源卡；开战／结束回合显示对应横幅；获胜后依次横幅、敌卡消散、奖励，失败先显示失败横幅；暂停／继续不跳过演出或重复结算。技术学习报告见`Docs/BattlePresentation-Learning.md`，说明坐标转换、可取消协程、CanvasGroup渐隐及结算与展示的分离。

本次完整冒险测试只使用`Logs/RunVerification-Presentation-*`隔离存档，独立战斗夹具在Start前隔离Run／菜单，不初始化正常存档服务；未读取或修改用户正常游戏存档。流程夹具会压低敌方生命、补充测试资源并制造伤亡，不能证明原始数值平衡或整局时长；真实鼠标／键盘手感仍待人工试玩。构建自动补写的URP资产另存为`Logs/Presentation-UniversalRP-build-generated.asset`，项目文件已恢复本轮基线字节。未提交／推送，前次任务修改及无关未跟踪文件`h origin main`保留。

中间失败证据保留：`Presentation-BattlePlayer-old-spacing-failure.*`为旧检查要求当前设计未采用的可见卡面重叠；`Presentation-BattleUI-disabled-run-reference-failure.*`为独立夹具仍引用已禁用Run导致Esc被标题状态拦截；`Presentation-BattleUI-pinned-tooltip-fixture-failure.*`为前一套检查遗留固定详情。已分别改为核对实际队形步距、隔离夹具Run引用及清理套件边界，最终上述报告通过；未因此更改正常游戏的卡片尺寸／间距或Esc逻辑。

## 历史交付：2026-12-02 人数行动点、空装开局与统一装备加成

依据：本次用户要求行动点上限随角色人数、初始无装备、装备取消上下端并只显示名称／稀有度／数值加成。

- 行动点容量按存活我方人数计算，开战及每个我方回合回满、不保留；UI与日志同步显示当前容量。阵亡成员保留身份但不提供行动点，招募后后续战斗按新人数计算。原动作消耗不变，因此单人1点时不能执行消耗2点的翻面。
- 新冒险穿戴槽与背包为空，招募角色默认空装；`FourVsFour.asset`、`DraftParty.asset`的8个角色与2份初始背包列表已清空。旧存档恢复仍按保存的物品、位置和实例ID加载，不删除已获得的装备。
- 36件装备定义统一为攻击／生命／护甲固定加成，取各件原上端属性作为迁移基准，移除上下端和装备行动触发效果。形态基础值乘倍率并取整后再加装备数值，旋转／翻面不改变同一装备的加成量；奖励五档稀有度及成长保留。旧档按新定义重算上限，超出新上限的旧生命或护甲会被夹取。
- 悬停、固定详情及奖励候选仅显示名称、稀有度和非零加成，例如“攻击力 +2”；背景描述、操作说明和旧效果段落已移除。三个Editor生成入口同步新数据规则。

**沿用现有场景、Prefab和Inspector绑定，无需手动接线。**未新增Layer／碰撞／动画／依赖，Unity 2022.3.62f3c1、URP14.0.12、Input System1.14.2及`activeInputHandler: 1`实际配置保持不变。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译及独立战斗规则Play Mode | 24项通过、运行错误0；北京时间14:55完成，Null图形640×480。覆盖1–4人开局／回满、阵亡后容量、招募增长、AP0切回合、跨形态固定装备增量及无装备额外触发 | `Logs/BalanceRules-BattleRules.json`、`Logs/BalanceRules-BattleRules.log` |
| 完整冒险真实Play Mode | 38项通过、运行错误0；北京时间14:57完成，Null图形640×480。包含空装新局、招募空装、30奖励定义／36总定义、介绍、奖励、单格交互、装备与存档回归 | `Logs/BalanceRules-PlayMode.json`、`Logs/BalanceRules-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors／1 warning；北京时间14:58完成。警告为无图形批处理环境无法更新Ambient／Reflection Probes | `Logs/BalanceRules-WindowsBuild.json`、`Logs/BalanceRules-Build.log` |
| Windows实际运行 | 38项通过、运行错误0、进程退出码0；北京时间15:02完成。Direct3D11、1280×720、Microsoft YaHei，使用隔离目录运行完整冒险与UI回归 | `Logs/BalanceRules-Player.json`、`Logs/BalanceRules-Player.log` |
| 静态资源与保护范围 | 54个修改Assets的meta齐全，现有GUID保留，36件迁移与30件稀有度倍率正确，初始列表全空，无删除资源；场景／Prefab／Packages／ProjectSettings等保护文件与基线字节一致 | `Logs/BalanceRules-StaticReview.json`、`Logs/BalanceRules-Baseline/`；最终复查33条基线记录（含重复路径）差异0 |
| 实际画面复核 | 已查看装备浮窗、单人空装战斗及奖励三张Player渲染图：只列有效属性、行动点1/1、空穿戴／背包、奖励名称／稀有度／加成可读 | `Logs/BalanceRules-Player-Screenshots/`，截图由Player内URP相机／RenderTexture生成 |

最新可执行入口：`Builds/BalanceRules/Windows/CardCards.exe`，分发需保留整个Windows输出目录。开始新冒险→进入首战即可观察空背包、空穿戴槽、行动点1/1；取得精铁剑后显示“攻击力 +2”，旋转与翻面不改变该装备增量。技术学习报告见 `Docs/BalanceRules-Learning.md`。

本次自动测试仅使用`Logs/RunVerification-BalanceRules-*`及临时隔离夹具；未读取或修改用户正常游戏存档。流程测试会压低敌方生命、补充测试资源并制造伤亡，不能证明原始数值平衡或整局时长；真实鼠标／键盘手感仍待人工试玩。独立战斗规则模式在Start前隔离Run／菜单，不初始化存档服务；完整Run套件则验证真实菜单和存档。构建补写的URP资产已另存`Logs/BalanceRules-UniversalRP-build-generated.asset`并恢复原字节；C#／Markdown及全部本次tracked差异空白检查通过。未提交／推送，既有无关未跟踪文件`h origin main`保留。

中间失败报告保留：`BalanceRules-PlayMode-old-label-failure.*`为旧检查仍使用“护盾”装备文案；`BalanceRules-PlayMode-reused-save-failure.*`为重复使用非空测试存档目录；`BalanceRules-PlayMode-old-starting-fixture-failure.*`为旧夹具假设角色自带剑甲；`BalanceRules-BattleRules-casualty-fixture-failure.*`为测试角色生命1在背面倍率下不满足既有配置校验。对应检查／夹具均已修正，最终上述报告通过。初次沙箱Unity授权弹窗未开始编译，进程已关闭，正式验证使用授权启动。

## 历史交付：2026-12-01 单冒险存档、主菜单与暂停

依据：用户审查单冒险自动存档、战中退出回到战前整备、终局保留摘要并禁用继续等方案后，明确授权“执行”。

- 启动显示主菜单：继续冒险、开始新冒险、退出游戏；显示战数、队伍人数、保存时间及有效游玩分钟。新冒险经确认、独立构造及验证后才替换旧档，写入失败保留原局。
- 点击上方“菜单 Esc”或按 Esc 暂停；可继续、保存返回主菜单、保存退出。Esc 先取消拖拽／关闭详情／取消目标，再打开菜单。暂停明确停止敌方实时等待协程并保留行动游标，恢复不重复攻击。
- 地图、整备、招募及领奖阶段保存完整结果；战斗中退出后恢复本场战前整备。保存失败保留内存结果并阻止继续推进，重试只写盘、不重复发放奖励。通关与败北均保存终局，不能继续已结束冒险。
- 沿用 `CardCards/forest_run_24_v2/run.json` 目录，文件格式升级为3，新增局ID、UTC保存时间和游玩时长。支持v2内存迁移并保留 `.v2` 原字节；临时文件及原子替换、备份、`.previous` 旧局归档、`.active` 当前局标识和 `.terminal` 终局快照共同防止恢复已放弃／已结束冒险。主档提交后辅助归档失败视为已保存并显示警告，避免重试已提交操作。

**场景接线已保存，无需手动设置Inspector。**新增 `SampleScene/Canvas/SaveInterface` 及 `SaveMenuView`，绑定 `RunRoot/RunController.saveMenu`。作者入口 `CardCards.EditorTools.SaveMenuAuthoring.Apply` 只定向更新存档菜单。保留已有战斗、书页、地图、奖励、招募及装备资源；未新增Layer／碰撞／动画、依赖或更改Unity／Packages／Project Settings。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译及菜单接线 | Unity 2022.3.62f3c1实际编译与定向接线成功，菜单引用完整 | `Logs/SaveFeature-Authoring-final.log` |
| Editor真实Play Mode | 38项通过、运行错误0；北京时间22:58完成；Null图形、640×480，只验证规则与接线 | `Logs/SaveFeature-PlayMode.json`、`Logs/SaveFeature-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors / 1 warning；北京时间22:59完成；警告为无图形批处理环境无法更新环境／反射探针 | `Logs/SaveFeature-WindowsBuild.json`、`Logs/SaveFeature-Build.log` |
| Windows实际运行 | 39项通过、运行错误0，进程退出码0；北京时间23:00完成；Direct3D11、1280×720、Microsoft YaHei | `Logs/SaveFeature-Player.json`、`Logs/SaveFeature-Player.log` |
| 独立进程冷启动 | 首个进程通过真实敌方回合制造败北并返回标题；第二个进程读取同一隔离目录，标题不接入运行中队伍、摘要保留、按钮与控制器均拒绝继续；1项通过、错误0、退出码0，23:01完成 | `Logs/SaveFeature-ColdStart.json`、`Logs/SaveFeature-ColdStart.log` |
| 存档与菜单覆盖 | 无档不自动开局，真实新局／确认／取消／续玩／保存返回／恢复按钮与射线；独占锁模拟写失败、新局保留原档、领奖失败禁止推进／退出且重试不重复；战前快照、敌方实时暂停、v2迁移、主档／终局／备份损坏与旧局隔离；既有24战／三图／招募／技能／稀有度回归 | 两份运行报告checks与inputDiagnostics；文件服务检查使用隔离真实文件及独占锁；UI为组件事件派发，未注入物理或虚拟鼠标／键盘 |
| 场景与保护范围 | 场景519→664个序列化对象，新增145、旧对象删除0；旧块仅Canvas子列表和RunController菜单引用两处变化。175个受保护文件哈希保持一致，构建自动补写URP资产另存后恢复 | `Logs/SaveFeature-SceneReview.json`、`Logs/SaveFeature-FinalStaticReview.json`、`Logs/SaveFeature-Baseline/`、`Logs/SaveFeature-UniversalRP-build-generated.asset` |
| 实际画面复核 | 已查看空档主菜单、暂停、替换确认、可继续主菜单及战斗五张图；中文／摘要完整，菜单按钮未遮挡原操作 | `Logs/SaveFeature-Player-Screenshots/`；Player中URP相机／RenderTexture截图，不是桌面截图 |

最新试玩入口：`Builds/SaveFeature/Windows/CardCards.exe`，须保留整个Windows输出目录。可观察验收：开始新冒险→推进／整备→菜单保存返回→继续保持进度；战中退出后回到同场战前；败北后重启只能开始新冒险。功能及技术学习报告见 `Docs/SaveSystem-Learning.md`，核心为状态快照、提交边界、失败重试和敌方协程暂停。

测试只使用 `Logs/RunVerification-SaveFeature-*` 及临时隔离文件，没有使用正常游戏启动读写用户存档。v2兼容来自隔离夹具，未验证用户真实旧档；文件锁与损坏测试不能证明真实断电下的操作系统持久性。流程夹具会压低敌人生命、补充测试资源及制造伤亡，不证明原数值平衡或时长。人工鼠标／Esc手感仍待试玩。保留Unity场景空字段的原序列化尾空格；C#／Markdown差异空白检查通过，不宣称全仓 `git diff --check` 无警告。未提交／推送，无关未跟踪文件 `h origin main` 保留。

中间失败证据保留：`Logs/SaveFeature-PlayMode-layout-failure.*`、`Logs/SaveFeature-PlayMode-map-back-failure.*` 分别发现旧菜单位置阻挡开始战斗／地图返回按钮，已移至现有按钮之外并通过最终真实射线回归。`Logs/SaveFeature-Authoring-incomplete-edit.log` 是并行编辑尚未结束时的一次编译错误，最终编译已通过；首次沙箱Unity启动受本机授权对话框阻塞，后续授权启动完成验证。

## 历史交付：2026-12-01 居中装备、五档稀有度与精简介绍

依据：用户要求格内素材居中、移除下方装备名称，授权设计随游戏推进变得更稀有／更强的装备与外观；介绍中显示稀有度、隐藏零数值与空段落。

- 背包、穿戴槽及拖动虚影统一四边6px居中显示等比素材，格内名称隐藏，名字仍显示在介绍。奖励候选保留可读的名称／稀有度。
- 六类装备各有白普通／绿精良／蓝稀有／紫史诗／橙传说五档，共30款透明外观、30份局内装备定义。原普通短匕保持原图颜色，皮甲／鳞甲和两种饰品有独立材质／宝石差异，高档增加宝石与符纹。头盔继续备用，金币未使用。
- 新生成的装备奖励按第1–4／5–8／9–12／13–16／17–24战分五档，从当档六件中随机三选一、不重复。非零整数属性和效果追加量按1／1.5／2／2.75／3.5倍向上取整，原0、效果倍率／类型／目标保持原样。高档使用独立后缀ID，不修改共享普通定义。
- 介绍新增稀有度，只显示非零属性和有效效果；整端无内容则隐藏上／下端标题。旧装备、自带装备及旧存档已经生成的候选保持原值，不因读档重抽或自动升级；新规则仅作用于之后生成的奖励。继续兼容 `forest_run_24_v2`、存档格式2。

**资源接线已保存，无需手动设置Inspector。**复用SampleScene／BattleView／RunView；本轮场景及Prefab与任务前字节一致。新增资源位于 `Assets/Art/Equipment/Variants/` 与 `Assets/Data/Run/Equipment/Upgrades/`。定向入口 `EquipmentArtAuthoring.ApplyRarities`；全量RunAuthoring重建后会复用同一入口，避免只剩普通池。未新增Layer／碰撞／动画或依赖，未改Unity、Packages或Project Settings。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译及定向资源生成 | Unity 2022.3.62f3c1实际编译成功；导入30变体，原始6＋局内30装备引用保存，24升级定义生成 | `Logs/EquipmentRarity-Authoring.log`、`Logs/EquipmentRarity-Authoring.json` |
| Editor真实Play Mode | 31项通过、运行错误0；北京时间16:54完成，Null图形、640×480，不证明渲染效果 | `Logs/EquipmentRarity-PlayMode.json`、`Logs/EquipmentRarity-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors / 1 warning；北京时间16:56完成，警告为无图形批处理环境无法更新探针 | `Logs/EquipmentRarity-WindowsBuild.json`、`Logs/EquipmentRarity-Build.log` |
| Windows实际运行 | 31项通过、运行错误0；北京时间16:57完成，Direct3D11、1280×720、Microsoft YaHei | `Logs/EquipmentRarity-Player.json`、`Logs/EquipmentRarity-Player.log` |
| 本轮运行覆盖 | 30变体／36定义／倍率；实际24场每组3个唯一同档装备；真实物品和拖动图标居中无名；传说鳞甲悬停只列有效值；第17战实际领取传说装→双击穿戴→存读档保持实例／变体／属性；第18战隔离旧普通待领奖励仍可继续领取；原招募／复活／技能／存档回归 | 两份报告的checks与inputDiagnostics；真实UI射线及组件事件派发，未注入物理或虚拟鼠标 |
| 静态范围及资源保护 | 12普通定义除图标／稀有度外数据保持；升级数值、目标／效果倍率、30PNG及meta／GUID引用符合设计；章节只改奖励池，场景／Prefab／原meta／Packages／ProjectSettings保持基线，未删除资源 | `Logs/EquipmentRarity-StaticReview.json`、`Logs/EquipmentRarity-Baseline/` |
| 本轮实际画面复核 | 已查看五档实际UI预览、精简后的传说鳞甲介绍、17战传说背包与奖励四图；图标居中且无格内名称，介绍无空属性／效果，奖励名称和稀有度完整 | `Logs/EquipmentRarity-Player-Screenshots/`；预览面板仅在验证中创建，不加入正常流程。Player截图来自URP相机／RenderTexture，并非桌面截图 |

最新试玩入口：`Builds/EquipmentRarity/Windows/CardCards.exe`，须保留整个Windows输出目录。可观察验收：整备查看居中无名图标，悬停介绍检查稀有度；随着进度领取不同颜色与数值的装备，穿戴后检查属性，退出续档保留实例及档位。人工鼠标手感、原数值整局平衡和时长仍待试玩。五档设计表与简短技术学习报告见 `Docs/EquipmentRarity-Learning.md`。

自动验证仅使用 `Logs/RunVerification-EquipmentRarity-Editor`／`Logs/RunVerification-EquipmentRarity-Player` 隔离存档；旧待领奖励兼容来自隔离夹具，不是用户真实存档前后哈希。流程夹具仍会压低敌人生命、调整测试资源及制造伤亡。构建自动补写URP资源已留在 `Logs/EquipmentRarity-UniversalRP-build-generated.asset`，项目中恢复本轮基线。未提交／推送，原有未提交修改及无关未跟踪文件保留。

## 历史交付：2026-12-01 装备素材导入

依据：用户提供 `武器.jpg`，要求导入装备素材、跳过首个金币；另确认头盔仅导入备用、不新增装备。

- 四件素材拆为透明 PNG 并导入 `Assets/Art/Equipment/`。剑／胸甲／戒指分别绑定现有武器／护甲／饰品，原始和局内共12份装备配置已保存引用；头盔仅备用，金币未导入。
- 背包、穿戴槽和拖动虚影由 `EquipmentItemView` 显示等比图标及名称，奖励由 `RunView` 显示左图右文。无图时回退名称；图标不拦截指针。未新增装备或更改属性、ID、奖励和存档规则。
- 场景接线已完成：复用 `SampleScene` 的现有 BattleView／RunView，由脚本创建 Image 子对象；无需手动挂载或绑定 Inspector。本轮场景、Prefab、Layer、碰撞、动画、Packages及Project Settings均无需改动。定向编辑器入口为 `EquipmentArtAuthoring.Apply`，正常游玩无需运行作者菜单。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译与素材导入 | Unity 2022.3.62f3c1实际编译通过；4张单Sprite及12份装备图标绑定完成 | `Logs/EquipmentArt-Import.log`、`Logs/EquipmentArt-Import.json` |
| Editor真实Play Mode | 27项通过、运行错误0；北京时间16:09完成，Null图形、640×480，不代表渲染效果 | `Logs/EquipmentArt-PlayMode.json`、`Logs/EquipmentArt-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors / 1 warning；北京时间16:11完成，警告为无图形批处理无法更新环境／反射探针 | `Logs/EquipmentArt-WindowsBuild.json`、`Logs/EquipmentArt-Build.log` |
| Windows实际运行 | 27项通过、运行错误0；北京时间16:12完成，Direct3D11、1280×720、Microsoft YaHei | `Logs/EquipmentArt-Player.json`、`Logs/EquipmentArt-Player.log` |
| 本轮运行检查 | Editor覆盖4素材与12配置，Player覆盖实际引用的局内装备；三类实物图标、拖动虚影的Sprite及不拦输入；三个奖励图标正确，图标中心真实射线后点击仅领取对应装备一次。原单格拖放／穿脱、旧字段存档、24战招募及技能UI回归保持通过 | 两份运行报告的checks与inputDiagnostics；未注入物理或虚拟鼠标 |
| 静态资源保护 | 130个非装备基线文件逐字节不变，包含场景／Prefab／URP／项目配置；12装备剔除新增icon及必要空contentId字段后精确还原基线，原数值不变。4张PNG和meta／GUID／资源引用完整，头盔无装备绑定 | `Logs/EquipmentArt-StaticReview.json`、`Logs/EquipmentArt-Baseline/hashes.json`；C#／Markdown差异空白检查通过，Unity序列化空字段格式沿用原样 |
| 本轮画面复核 | 已实际查看透明素材棋盘预览及Player背包／穿戴槽、拖动虚影、奖励三图；白底已去除，戒指内孔透明，图标等比，名称与奖励说明完整 | `Logs/EquipmentArt-Extracted.png`、`Logs/EquipmentArt-Player-Screenshots/EquipmentArt-*.png`；Player图为URP相机／RenderTexture渲染，不是桌面窗口截图 |

最新试玩入口：`Builds/EquipmentArt/Windows/CardCards.exe`，需保留整个 Windows 输出目录。可观察验收：整备时检查武器、护甲、饰品图标；双击穿脱、拖到空槽／占用槽验证交互；胜利后在奖励图标上点击领取。人工鼠标操作手感仍待用户试玩。

自动验证仅使用 `Logs/RunVerification-EquipmentArt-Editor`／`Logs/RunVerification-EquipmentArt-Player` 隔离存档；流程夹具会改变测试敌方生命及队伍资源，不能证明原数值整局平衡。Unity构建自动补写的URP资产已另存 `Logs/EquipmentArt-UniversalRP-build-generated.asset` 并恢复本轮快照。未安装依赖、修改引擎或输入版本，未提交／推送。素材处理、核心API和学习练习见 `Docs/EquipmentArt-Learning.md`。

## 历史交付：2026-12-01 白色角色卡、悬停招募与单格装备

依据：用户要求角色卡底换成参考图那样的白色矩形，选人只显示卡面、悬停查看具体信息，所有装备改为1×1并取消多格占位。本轮复用现有立绘，不用参考图替换角色。

- 战场双方、角色正背面与招募卡均使用白色矩形底；原血条、护盾、敌方意图、旋转及受击短暂闪红保留。
- 招募界面默认只显示三张角色卡。悬停显示姓名、职业、初始实际属性、射程、自带装备及空技能槽；离开、禁用或招募后关闭。浮窗不拦截点击，点击卡片仍直接招募。
- 共享背包保持15个独立位置（5×3排列），每件装备只占一个位置。取消多格拼放和右键／R转向，保留拖动、双击穿脱、部位限制及原装备属性；12份装备资产均为1×1、不转向。历史尺寸和存档转向仍能读取，运行时统一单格，装备ID及原锚点位置保留。

**场景与Prefab接线已保存，无需手动挂载或绑定Inspector。**`CharacterCard.prefab/CardVisual/CardBackground`改为白底；`SampleScene/Canvas/RunInterface/RecruitPanel`调整三张卡布局，新增`RecruitTooltip`并绑定RunView。`RecruitCardTooltipTarget`由RunView初始化时挂到候选按钮；复用BookTooltipView处理浮窗。作者工具入口为`RunAuthoring.ApplyCardSlots`，正常游玩无需执行菜单。未安装依赖、改变Unity／输入／URP版本或修改Project Settings。

| 本次实际验证 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译及接线 | 实际Unity 2022.3.62f3c1编译成功，Prefab白底和招募浮窗接线已保存 | `Logs/CardSlots-Authoring.log`、`Logs/CardSlots-authoring.json` |
| Editor真实Play Mode | 25项通过、运行错误0；北京时间2026-12-01 15:09完成，Null图形、640×480 | `Logs/CardSlots-PlayMode.json`、`Logs/CardSlots-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors / 1 warning；北京时间15:11完成；警告为无图形批处理无法更新环境／反射探针 | `Logs/CardSlots-WindowsBuild.json`、`Logs/CardSlots-Build.log`；输出`Builds/CardSlots/Windows/CardCards.exe` |
| Windows实际运行 | 25项通过、运行错误0；北京时间15:12完成，Direct3D11、1280×720、Microsoft YaHei | `Logs/CardSlots-Player.json`、`Logs/CardSlots-Player.log` |
| 本轮运行断言 | 实际双方正背白卡；招募卡无常显详情、三候选悬停准确且不挡点击、退出／禁用／领取后关闭；15件容量、第16件拒绝；双击穿脱保持实例；偏心抓取拖到空槽成功、已占槽红预览与完整回滚；旧尺寸／转向存档兼容；原24战、三次招募、回归与技能UI回归保持通过 | 两份报告checks与inputDiagnostics；经过真实UI射线及组件监听器派发，未注入物理或虚拟鼠标 |
| 静态与序列化审计 | 场景504→519对象，新增15、删除0；29个旧对象改动均限招募布局、文字隐藏和浮窗绑定。Prefab99对象，仅白底Image改变，98个保持原样；125个Assets meta完整，GUID与引用无问题 | `Logs/CardSlots-StaticReview.json`；C#／Markdown差异空白检查通过 |
| 保护范围 | 112个受保护文件与本轮开始快照逐字节一致；构建补写的URP资产另存Logs并恢复原值，既有章节、队伍、技能、美术及项目配置保留 | `Logs/CardSlots-ProtectedReview.json`、`Logs/CardSlots-Baseline/`、`Logs/CardSlots-UniversalRP-build-generated.asset` |
| 本轮实际画面复核 | 查看招募默认、悬停详情、战斗／单格背包、装备技能奖励四图，白底、完整立绘及浮窗文字显示正常 | `Logs/CardSlots-Player-Screenshots/`；实际Player内URP相机／RenderTexture渲染，不是桌面窗口截图，其余生成图未逐张重查 |

自动测试只使用`Logs/RunVerification-CardSlots-Editor`和`Logs/RunVerification-CardSlots-Player`隔离存档，未打开正常用户存档。本轮旧档兼容证据来自带旧转向字段的隔离夹具；没有用户实际旧存档前后哈希。流程夹具仍会压低敌方生命、补充测试资源及制造伤亡，不证明整局平衡、时长或真实鼠标手感。原有未提交修改保留，本轮未提交或推送。

中间失败证据保留在`Logs/CardSlots-PlayMode-argument-failure.log`、`CardSlots-PlayMode-fixture-failure.*`和`CardSlots-PlayMode-ui-frame-failure.*`：分别为启动参数拼写错误、验证器直接JSON克隆将空奖励物化、界面激活同帧射线深度尚未更新。已修正参数、夹具空字段及真实帧等待，最终报告通过；没有放宽射线或存档校验。Unity序列化空字段尾空格沿用原格式，不宣称全量`git diff --check`通过。

用户可观察验收：运行`Builds/CardSlots/Windows/CardCards.exe`，查看战场白卡和一格一件装备；整备时双击穿脱，拖到空槽成功、占用槽拒绝；第4战招募页默认仅卡片，移动鼠标显示／隐藏详情，点击后只加入一人。需要保留整个Windows输出目录。技术学习报告见`Docs/CardSlots-Learning.md`，重点为指针事件、浮窗点击穿透、单格实例边界和原子移动。

## 历史交付：2026-11-30 压力敌群、二十四战与招募

依据：用户审查并逐项确认数值、概率行为、护盾、三张分支地图、招募与战后回归规则后，明确授权“执行”。本轮定稿见 `Docs/Plans/2026-11-30-progression-design.md`，覆盖历史八战及永久阵亡规则。

- 一局三张八战分支地图，第8、16、24场为Boss；前两场结算后换图，第24场结算后通关。每场按正整数总压力随机生成1–4只敌人，生命18×压力、攻击与防御加盾3×压力；攻防偏好按2:1、1:2、1:1概率执行。意图预告与实际行动一致，敌人开场0盾、无上限，旧盾在下一次敌方回合开始清除。
- 无名剑客单人开局；第4、8、16场胜利后强制三选一招募，队伍1→2→3→4。同次候选不同，允许同款重复入队，各自具有独立实例ID、装备和技能。新人满血、默认正面、空技能、自带配置装备，加入队尾。倒下队员胜利后原实例1血回归；存活者不免费恢复，全灭仍失败。
- 结算顺序为回归→招募→装备／技能奖励→继续。奖励档位随24战逐步提升。候选、领取状态、敌群与种子持久化；新版使用独立的 `CardCards/forest_run_24_v2/run.json`、格式版本2，旧八战存档保留。

**场景接线已保存，无需手工挂载或绑定Inspector。**沿用 `Assets/Scenes/SampleScene.unity`、`RunRoot`、`BattleRoot`；新增 `Canvas/RunInterface/RecruitPanel` 并绑定三张候选立绘、按钮与说明。`RunAuthoring.ApplyProgression` 为本轮定向接线入口，正常打开场景即可运行。未新增Layer、碰撞、动画事件或依赖，未更改Unity版本、Packages或Project Settings。

| 本轮实际检查 | 结果及边界 | 证据 |
| --- | --- | --- |
| Unity编译与定向接线 | 实际Unity编译成功，章节设置与招募界面已保存；原职业、技能、装备、书本与立绘继续复用 | `Logs/Progression-Authoring.log`、`Logs/Progression-authoring.json` |
| Editor真实Play Mode | 22项通过，运行错误0；北京时间2026-11-30 16:51完成。Unity 2022.3.62f3c1、Null图形、640×480，仅证明规则与流程 | `Logs/Progression-PlayMode.json`、`Logs/Progression-PlayMode.log` |
| Windows Development构建 | Succeeded，0 errors / 1 warning；北京时间16:52完成。警告为无图形批处理无法更新环境／反射探针 | `Logs/Progression-WindowsBuild.json`、`Logs/Progression-Build.log`；输出 `Builds/Progression/Windows/CardCards.exe` |
| Windows实际运行 | 22项通过，运行错误0；北京时间16:54完成。Direct3D11、1280×720、Microsoft YaHei | `Logs/Progression-Player.json`、`Logs/Progression-Player.log` |
| 自动回归范围 | 512组种子地图、整数压力与偏好概率、攻防意图及临时盾、全部24战、4/8/16真实招募按钮、三阶段切换、1血回归、同款独立实例、候选与领取读档、事件重入防护、全灭重开及既有技能UI回归 | 上述报告的checks与inputDiagnostics；经过真实UI射线及监听器派发，未注入物理或虚拟鼠标 |
| 资源保护 | 136个受保护文件与任务前快照逐字节一致；构建自动补写的URP资产已另存Logs并恢复；Assets无缺失meta | `Logs/Progression-ProtectedReview.json`、`Logs/Progression-Baseline/`、`Logs/Progression-UniversalRP-build-generated.asset` |
| 场景与静态差异 | 场景新增55对象、旧对象删除0；447个旧对象完全一致，仅RunView增加招募绑定、RunInterface增加面板子引用。新引用完整，Assets缺失meta／重复GUID均为0 | `Logs/Progression-FinalSceneReview.json`；C#／Markdown差异及新增文件空白检查通过 |
| 画面复核 | 实际查看战斗、招募、奖励、第二／第三地图、通关与失败七张图，文字与主要控件完整可读 | `Logs/Progression-Player-Screenshots/`；实际Player内URP相机／RenderTexture渲染，不是桌面窗口截图 |

验证仅使用 `Logs/RunVerification-Progression-Editor` 和 `Logs/RunVerification-Progression-Player` 隔离存档，未用正常游戏启动读写用户存档；本轮未建立用户旧存档的前后哈希证据。自动夹具会压低敌人生命、补充测试队员资源并制造伤亡，**不能证明原始数值整局可通关、目标时长或鼠标操作手感**。人工试玩与数值平衡仍待验收。未提交或推送，原有无关未跟踪文件保留。

场景原有对象及LF换行格式保留。Unity新生成的17组空 `m_Name`／`m_EditorClassIdentifier` 字段沿用Unity尾空格格式，因此全量 `git diff --check` 会提示这些字段；未对序列化文件作整体空白规范化，也不将全量检查描述为通过。

用户可观察验收：正常运行 `Builds/Progression/Windows/CardCards.exe`，确认从单人开始、敌人攻防预告与行动一致；第4场先招募再领奖；第8／16场完成奖励后换图，第24场通关；战斗中倒下的队员胜利后1血回归。请保留整个Windows输出目录。技术学习报告见 `Docs/Progression-Learning.md`，重点为模板与实例分离、胜利结算顺序、保存随机结果和事件重入防护。

## 历史交付：2026-11-29 三动作触发、目标显示与装备浮窗修复

依据：用户本轮授权“有 Bug 就改”，并明确确认：恢复 Unity 原有职业基础词条，按“职业→装备→装配技能”叠加；技能读取行动前当前形态，所有效果结束后再旋转／翻面；职业具体数值沿用原配置。全体效果按实时射程判定，前排阵亡后进入射程的后排可以命中。这些决定覆盖下方 2026-11-27 的“技能替换职业、行动后读数”记录；其他已确认局内规则保持有效。

完成内容：

- `BattleActionResolver` 恢复静置当前上端职业、旋转当前下端职业、翻入背面镜影及翻回正面双端职业效果；`BattleController` 完成所有效果后才切形态一次。`DraftParty` 的 12 组形态词条与原 `FourVsFour` 一致，作者工具不再清空职业数组；25 条技能说明同步为行动前读数。
- 修复既有 UI 缺陷：A 给 B 使用技能后，左页曾显示 B，实际按钮仍操作 A；现在左页、技能槽与选中操作者保持一致，双友中间与最终目标、取消也有回归。
- 装备浮窗移除首行部位／背包占地；只显示非零攻击／生命／护盾加成，全零时不显示空属性行。首次画面复核另发现局内底栏遮住浮窗底部，已将整个浮窗容器置顶，仍不拦截射线。

**本轮未直接观察用户的实时操作。**读取进程时试玩程序已退出；只读日志确认用户运行的是旧 `Builds/Run/Windows`，日志中未发现异常栈。只读存档显示：第三人正面未倒置、精铁剑＋皮甲、`melee_3` 旋转双目标技能，首人阵亡，处于第四战。该配置需要先选职业／装备共享目标，再选两个不同的技能目标；首点敌人后仍在等目标，属于分段提交规则。自动回归使用新局首战重现这一配置，验证选齐后真实伤害、AP 和变形正确；它不是原第四战实时复现，也不证明用户当时只遇到这一原因。

| 本轮实际检查 | 结果及边界 | 证据 |
| --- | --- | --- |
| 静态与独立复核 | 12 组职业词条与原编成一致，25 条技能说明同步；核心结算、索引、取消与死目标跳过复核未发现其他确定缺陷 | `Logs/ActionFix-StaticReview.json`、最终源码；不是运行证明 |
| Unity 编译与真实 Play Mode | 25 项通过，运行错误 0；2026-11-29 UTC 05:46:30。Null、640×480；早于最后的浮窗置顶两行修改，最终版本以 Player 证据为准 | `Logs/ActionFix-PlayMode.json`、`Logs/ActionFix-PlayMode.log` |
| 最终 Windows Development 构建 | Succeeded，0 errors / 0 warnings；UTC 05:50:38，独立输出 `Builds/ActionFix/Windows/CardCards.exe` | `Logs/ActionFix-WindowsBuild-final.json`、`Logs/ActionFix-Build-final.log` |
| 最终 Windows 实际运行 | 25 项通过，运行错误 0；UTC 05:51:42，Direct3D11、1280×720、Microsoft YaHei | `Logs/ActionFix-Player-final.json`、`Logs/ActionFix-Player-final.log` |
| 回归范围 | 空槽三动作职业效果、翻回双职业与技能仅一次、行动前攻防辅、旧容量先结算再变形、实时射程、第三人默认旋转与双目标配置、队友目标显示，以及现有地图／奖励／存档／八战与胜败重开 | 上述两份运行报告。场景交互通过真实 UI 射线和卡面／按钮监听器派发，未注入鼠标输入；夹具预装技能、调整敌人资源或制造伤亡，不代表平衡或 30–40 分钟时长验收 |
| 装备浮窗画面 | 本轮实际查看最终浮窗 PNG：没有 +0 或首行背包占位，底部说明完整可见；其余截图生成但未在本次逐张人工复核 | `Logs/ActionFix-Player-final-Screenshots/ActionFix-equipment-tooltip-20261129-055140-945.png`；实际 Player 内 URP 相机／RenderTexture 离屏图，不是桌面窗口截图 |
| 保护范围 | 33 个配置／场景／Prefab 等文件与本轮快照逐字节一致；构建补写的 URP 文件已留存 Logs，并恢复本轮开始值。用户主存档与备份哈希与构建前一致 | `Logs/ActionFix-ProtectedReview.json`、`Logs/ActionFix-20261129-ProtectedBaseline/`、`Logs/ActionFix-UniversalRP-build-generated.asset`、`Logs/ActionFix-UserSaveBefore.json` |

**场景接线保持完成，无需新增挂载或 Inspector 操作。**沿用 `SampleScene`、`BattleRoot`、`Canvas/BookTooltip` 和 `RunRoot`，未改场景、Prefab、Layer、动画或项目配置，未安装依赖、删除资源、提交或推送。新版正常启动会继续兼容同一存档；验证只使用 `Logs/RunVerification-ActionFix-*` 隔离目录。

用户可观察验收：运行 **`Builds/ActionFix/Windows/CardCards.exe`**（旧 `Builds/Run/Windows` 仍为旧包），让第三人旋转并按提示选齐目标，确认敌人护盾／生命下降后才变形；下一回合检查静置，检查正反翻面的职业效果；A 给 B 加盾后左页与下一次行动仍应属于 A；悬停精铁剑、皮甲确认仅显示非零加成且浮窗完整。手动试玩与整局时长／数值平衡仍待用户反馈。学习补充见 `Docs/RunAndSkills-Learning.md`。

## 历史交付：2026-11-27 单章地图、技能、连续战斗与林地背景

依据：用户逐项确认后明确要求“整理成待审表……把这个背景也加上，开始实施”。本轮保留当前 Unity 战斗与装备规则，实现种子分支地图、七场普通战＋一场 Boss、单角色一个技能槽、装备／技能独立三选一、跨战资源保留、战前检查点读档及胜负重开。技能替换原职业词条，按装备→行动后形态→技能结算；共享效果预算只计一次，双目标与重复遵守本次确认规则。

**场景接线已保存，无需手工挂脚本或拖字段。** `SampleScene` 新增 `RunRoot` 与 `Canvas/RunInterface`，战斗绑定独立 `Assets/Data/Run/DraftParty.asset`；章节、25 个技能、6 件装备副本和 22 个遭遇由 `RunAuthoring.Apply` 生成。原编成、装备、卡面 Prefab 与书页继续复用。`Canvas/Background` 已绑定用户原图的项目副本，1280×720、等比、底层绘制、不拦截点击。没有新增 Layer、碰撞、动画事件或安装依赖；实际配置仍为 Unity 2022.3.62f3c1、URP 14.0.12、Input System 1.14.2、`activeInputHandler=1`。

| 本次实际检查 | 结果及边界 | 本轮证据 |
| --- | --- | --- |
| 导入、脚本编译与资产接线 | 实际 Unity 编译成功；作者工具成功保存场景，25 个技能、22 个遭遇，`contentApproved=false` | `Logs/Run-InitialCompile.log`、`Logs/Run-Authoring.log`、`Logs/Run-authoring.json` |
| Editor 真实 Play Mode | 18 项通过，捕获运行错误 0；完成 UTC 11:51:56。Null 图形设备、640×480，只验证规则、接线和流程；早于最终提示文字、队列禁用保护和截图验证器修改，最终代码以下方 Player 为准 | `Logs/Run-PlayModeVerification-final.json`、`Logs/Run-PlayMode-final.log` |
| 最终 Windows Development 构建 | Succeeded，0 errors / 0 warnings；完成 UTC 12:05:02；输出 `Builds/Run/Windows/CardCards.exe` | `Logs/Run-WindowsBuild.json`、`Logs/Run-Build.log` |
| 最终 Windows 实际运行 | 18 项通过，捕获运行错误 0；Direct3D11、1280×720、Microsoft YaHei；完成 UTC 12:06:15 | `Logs/Run-PlayerVerification.json`、`Logs/Run-Player.log` |
| 图与奖励服务、技能及存档规则 | 512 组地图参数、4500 次类别权重抽样、共享预算与独立触发、行动后属性、双目标与不补选重复、装备先结算、资源/实例/技能/背包快照、损坏主档备份恢复及连续三次修复保存均通过 | 上述 Editor／Player 执行的 `RunServiceChecks`、`SkillRuleChecks`；不是纯源码推断 |
| 场景 UI 与局内闭环 | 实际 UI 射线检查＋`Button.onClick` 分发覆盖选路、查看/返回地图、开战、奖励整理/返回、装备领取、技能选择/角色接收、分别跳过与继续。真实控制器完成七普通战＋Boss、胜利读档保持结算、敌方 AI 击杀与失败重开 | Player `checks` 与 `inputDiagnostics`；**未注入物理或虚拟鼠标输入**，不等同人工点击试玩 |
| 资源静态复核 | 56 个新增资源/目录 meta、GUID、场景本地引用和必需绑定检查无问题；18 个原配置/装备资产相对 HEAD 保持一致；最终构建后 29 个受保护文件与任务前快照逐字节一致 | `Logs/Run-StaticReview.json`、`Logs/Run-PostBuildProtectedReview.json`、`Logs/Run-ProtectedBaseline/` |
| 画面复核 | 实际逐张查看最终六图：背景、地图、战斗、奖励、通关、失败。林地正常显示在书本后方；地图连线和完整节点摘要可读，奖励与结算文字可见。截图来自实际 D3D11 Player 内临时 URP 相机/RenderTexture 的 1280×720 离屏渲染 | 最终 Player 报告的六个 `screenshots`，后缀 `120614` 至 `120615`；不是可见桌面窗口截图 |
| 人工试玩、平衡与时长 | **未验证**。流程夹具会调低敌方生命、设置我方伤亡；它只能核对流程和持久化，不能证明实际配置八战可通关、难度或 30–40 分钟时长 | 内容待审表、README 的人工操作步骤 |

验证期间修复：损坏主档恢复后的文件替换改用独立 `.corrupt` 路径，避免覆盖好备份；只对明确的 Windows 临时共享/锁错误作有限重试。新增界面检查等待真正帧更新，避免读到尚未重建的 UI 深度；Player 输入模块断言等待 EventSystem 正常首帧激活，没有创建替代输入模块或放宽要求。地图/战斗切换时，父队列禁用期间跳过层级重排，重新启用由原 LateUpdate 恢复；最终日志未再出现该警告。节点摘要在视觉复核发现截断后已缩短。

失败与中间证据保留：`Logs/Run-PlayMode-file-replace-failure.*`、`Run-PlayMode-ui-firstfailure.*`、`Run-Player-input-firstfailure.*`。`Run-Player-hidden-screencapture.*` 的流程虽然通过，但隐藏窗口产生的六张全黑截图不能作为画面证据；最终验证器使用 URP 离屏请求、断言非空白，并在 `finally` 恢复 Canvas 和渲染设置。普通游戏启动不会运行验证夹具、修改 Canvas 模式或使用隔离存档。初次沙箱内 Unity 授权初始化挂起，已停止；以上证据来自随后获准的实际 Unity/Player 执行。

构建自动补写的 URP 序列化内容另存 `Logs/Run-UniversalRP-build-generated.asset`，项目中的该文件已从本次任务快照逐字节恢复；Packages、ProjectSettings 等 29 个受保护文件最终一致，没有更换版本或项目配置。C#／Markdown 已跟踪差异空白检查通过；Unity 保存 scene 的空字段尾空格按原格式保留，不宣称全量 `git diff --check` 通过。初始已有 `AGENTS.md`、卡面 Prefab/脚本、历史文档与策划案改动保留；未提交或推送。

待审内容见 `Docs/Plans/2026-11-27-run-content-review.md`：防御/辅助基础值、职业标签、25 条技能、敌方数值和五档投放仍为 Draft。当前角色正面仅支持近战/盾卫，远程与辅助专属候选暂不可装配，可跳过；没有为奖励池擅改职业。系统验收与这些平衡提案分开处理。技术学习报告见 `Docs/RunAndSkills-Learning.md`。

人工验收最短路径：正常打开 Windows 程序或在 `SampleScene` 进入 Play Mode → 选可达节点 → 整理装备并开始战斗 → 各领取或跳过一组奖励 → 下一层，观察资源不回满、阵亡不复活；战斗中退出后重开，应回到同路线的最近整备；最终击败 Boss 后结算或全灭后重开。请保留整个 `Builds/Run/Windows/` 目录，不能只复制 exe。

## 最新修改：2026-11-25 卡面信息精简

依据：用户要求卡面仅保留血条、护盾和意图，其余隐藏，下方书本 UI 不动。

- `CharacterCardView` 与原 `CharacterCard.prefab` 已修改：双方显示生命与护盾条及数值，敌方保留意图；姓名、上下职业、位次、距离、回合状态及文字衬底隐藏，受击飘字关闭，闪红保留。
- 复用原生命组件并移到卡根节点，与旋转的 `CardVisual` 同级；血条、数字随卡宽度调整并保持正向。立绘、卡面姿态、选中边框及命中/拖拽逻辑保留。
- Prefab 接线已保存，原场景引用不变，无需手工挂脚本或绑定 Inspector；书本场景、相关脚本与图片没有改动。未新增 Layer、碰撞、动画事件、依赖或项目配置变更。

| 本次实际检查 | 结果及边界 | 来源 |
| --- | --- | --- |
| 静态引用与范围审查 | Prefab 本地引用完整，生命组件双向父子关系正确，九个次要信息对象已隐藏；41 个受保护文件哈希一致，包含场景、书本脚本/UI 图片、布局配置、Packages、ProjectSettings 与已有 AGENTS | `Logs/CardInfo-StaticReview.json`、`Logs/CardInfo-protected-baseline.json`；另有独立只读差异复审 |
| Unity 编译 | Unity 2022.3.62f3c1 实际脚本编译成功 | `Logs/CardInfo-PlayMode.log`，`Tundra build success` |
| 真实 Play Mode | **整套未通过**：先完成 21 项规则检查，随后在 `CardFormationChecks.VerifyGeometry` 的 `Formation lost the requested card overlap.` 断言停止；捕获运行错误 0 | `Logs/CardInfo-PlayModeVerification.json`，完成于北京时间 2026-11-25 14:33:24；当前布局 overlap 为 0.072，布局配置与任务前一致，本轮未改动布局算法或放宽验证 |
| 视觉与交互验收 | 待在编辑器确认；此次为 Null 图形设备、640×480，无画面截图，布局断言之后的卡面/书本交互检查未执行 | 同上；未另跑 Windows 构建或 Player，旧验证记录不作本次通过证据 |

沙箱内首次启动停在 Sentinel 授权初始化，未生成验证日志，已停止该进程；上表编译与 Play Mode 来自随后获准的沙箱外无界面 Unity 运行。

可观察验收：在 1280×720 打开 `SampleScene` 并进入 Play Mode，双方卡面仅有生命/护盾及敌方意图信息；旋转、翻面、静置及重开后隐藏内容不回显，血条随生命变化且保持正向；书本姓名、属性、四行动按钮、装备和背包仍按原样显示及操作。学习记录见 `Docs/CardInfo-Learning.md`。

## 最新交付：2026-11-24 卡面重叠、透视与调参工具

依据：用户审核方案后明确要求“按此方案实施”。本次只调整双方角色卡面表现，保留原有战斗位次、行动规则、立绘及下方书本。已完成场景与 Prefab 接线，无需手工挂脚本或拖字段。

- 双方分别按屏幕左到右计算显示编号，默认 1/3 覆盖 2/4；显示编号与战斗前排编号分开。
- 悬停临时置顶；每侧可点击固定一张，悬停其他卡后离开恢复固定卡。点击同侧另一张切换，战场空白或 Esc 清除双方固定；死亡和重开清理失效状态。
- 镜像平面透视、中央小两边大、相位不同的待机浮动。悬停保持当前浮动高度，拖拽回到基线；实际投影轮廓负责点击，边缘悬停保持区避免抬升后闪烁。
- 菜单 `Card Cards/UI/卡面布局调节` 可调位置、重叠、缩放、透视、浮动、过渡及悬停展开；支持双方联动、暂停、Scene 编号/轮廓、恢复默认与 Undo。Play Mode 编辑副本，点击“保存参数”写入 `Assets/Data/Battle/CardFormation.asset`。

实际核对 Unity 2022.3.62f3c1、URP 14.0.12、Input System 1.14.2、`activeInputHandler=1`。没有安装依赖或更改 Project Settings。

| 本次实际检查 | 最终结果及边界 | 证据 |
| --- | --- | --- |
| Unity 编译及 Play Mode | 最终代码 38 项通过，捕获运行错误 0；完成 UTC 13:39:34。Null 图形设备、640×480，不用于证明渲染效果 | `Logs/CardFormation-PlayModeVerification.json`、`Logs/CardFormation-PlayMode.log` |
| 参数持久化 | 使用窗口保存按钮共用的 `SavePreview` 路径，写入一次性测试资源并强制重新导入，核对磁盘及加载值通过；完成 UTC 13:14:07。测试资源已清理，正式配置未被测试值覆盖 | `Logs/CardFormation-TuningVerification.json`、`Logs/CardFormation-TuningVerification.log` |
| 最终 Windows 构建 | Succeeded，0 errors / 0 warnings；完成 UTC 13:40:32，输出至 `Builds/CardFormation/Windows/CardCards.exe` | `Logs/CardFormation-WindowsBuild.json`、`Logs/CardFormation-Build.log` |
| 最终 Windows 实际运行 | 39 项通过，捕获运行错误 0；Direct3D11、1280×720、Microsoft YaHei；完成 UTC 13:41:46 | `Logs/CardFormation-PlayerVerification.json`、`Logs/CardFormation-Player.log` |
| 静态资源及保护范围 | 67 项资源/目录 meta 完整、GUID 及引用/绑定审查通过；75 个受保护文件一致。原场景 197 个非卡面序列化对象、Prefab 97 个既有组件保持原样，问题 0 项。两个原有可选空字段单独列出 | `Logs/CardFormation-StaticReview.json`、`Logs/CardFormation-Baseline/` |
| 画面复核 | 实际查看最终 10 张截图：整备、默认遮挡、双方固定、悬停盖过固定、物品浮窗、装备、目标选择、整顿、胜利、失败。卡面留在书本上方，镜像大小与透视可见，书本操作区保持原布局 | 上述 Player 报告的 `screenshots`；位于 `Logs/CardFormation-PlayerVerification-Screenshots/`，本轮时间后缀为 `134127` 至 `134145` |
| 人工操作 | 鼠标手感、美术取舍，以及编辑器窗口实际拖动滑条/按 Ctrl+Z，尚待用户验收；自动输入、保存路径检查及截图不等于人工试玩 | `Docs/CardFormation-Usage.md` 的人工验收步骤 |

本次输入回归经真实 Input System → EventSystem → Button/拖拽处理链路执行，覆盖投影四角和透明外角、双方边缘悬停、24 单位抬升与 1.15 倍悬停缩放、浮动及暂停、双侧固定及切换、空白/Esc、死亡与重开；同时回归装备、浮窗、四行动、整顿插入换位及完整胜负。参数测试仅修改运行时副本，并在 `finally` 中恢复。

验证器中修正了嵌套输入设备过滤的快照：`ReadOnlyArray` 只是底层数组视图，现使用数组副本恢复，防止结束子检查后 UI 指向已移除设备。输入隔离仅在显式验证期间运行，结束/失败时恢复，不改变普通游戏输入或项目配置。早期失败结果不作为通过证据，以上最终 JSON 的时间和状态为准。

Unity 构建自动补写的 URP 序列化版本保存于 `Logs/CardFormation-UniversalRP-build-generated.asset`，工程内原文件已恢复并由受保护文件审查核对。早期构建曾有 `-nographics` 更新 Ambient/Reflection Probes 的警告；最终构建报告为 0 warnings。C# 与 Markdown 差异空白检查通过；Unity 生成的 scene/prefab 空字段行尾空格继续保留，未宣称全量 `git diff --check` 通过。

接线：`Canvas/AllyRow`、`Canvas/EnemyRow` 使用 `CardFormationLayout`，旧 `HorizontalLayoutGroup` 停用并保留；`CharacterCard.prefab` 新增 `CardPresentation`，运行时配置网格投影与透明命中图形；`BattleView` 已绑定正式配置。未新增 Layer、碰撞或动画事件。下方书本及背包/装备脚本未修改。

使用说明与技术学习报告：`Docs/CardFormation-Usage.md`、`Docs/CardFormation-Learning.md`。Windows 包需保留整个 `Builds/CardFormation/Windows/` 目录。用户已有 `AGENTS.md` 和策划案文件保留，未提交或推送。

## 最新恢复记录：2026-11-24 书本界面

依据：恢复检查找回原对话中用户对书本界面的要求，以及 2026-11-23 的三项确认；本次用户要求先只读审计、保留正确实现，再从未完成处续做。下方 2026-11-23 立绘和 2026-11-20 四操作记录保持原样，它们的通过结果不能替代书本界面的验证。

本轮原始范围：

- 以用户的 `UI.png` 书本作为下方界面主体，保留既有角色立绘与卡面样式；上方战场适配空间，参考图上方四块暂不实现。
- 左页显示我方姓名、生命条及攻击条，四行动为 2×2；左下手持、身着、佩戴各一个装备槽，右页背包改为 5×3。
- 装备原始占地及 90° 转向在穿戴时保留；装备槽只容纳一件对应类型物品，不把其背包尺寸改为 1×1。
- 物品和敌人详情使用悬停/单击固定浮窗；离开来源对象后关闭临时浮窗，点击外部或 Esc 关闭固定浮窗，不切换左页我方角色，也不拦截正常操作。
- 移除旧日志、三页签及旧信息面板，保留回合、AP、取消、开始/结束回合与重开；双方卡下新增正向蓝色护盾条，卡面旋转不带动护盾显示。
- 复用现有战斗规则、装备移动与立绘；攻击没有上限，攻击条只作视觉底纹，实际值以数字表示。

中断时的检查结果（2026-11-24 本次只读审计）：

| 项目 | 已确认状态 | 来源与边界 |
| --- | --- | --- |
| 事前快照 | 相对快照有四个既有脚本改变，无快照文件缺失 | `Logs/BookUI-baseline.json` 与当前文件比对；检查阶段未覆盖或回滚文件 |
| 已写代码 | 新书页视图字段、物品/敌人悬停与浮窗脚本已写；单装备槽、5×3 背包已有实现 | `BattleInfoPanelView`、`BattleView`、`EquipmentItemView`、`InventoryGridView`、`BattleUnitState`、`BattleController` 及两个新 Tooltip 脚本的源码检查；不代表已运行 |
| 已有图片 | BookSurface、StatBarFill、StatBarFrame 已生成，属于恢复前已完成资源 | `Assets/Art/UI/`；不重复生成 |
| 接线断点 | 场景仍保存旧页签字段，新生命/攻击/浮窗字段未绑定，会造成空引用；旧 authoring 与验证器仍使用已删除字段 | `SampleScene.unity`、`FourActionsAuthoring.cs`、`BattleInfoPanelView.cs` 与验证源码 |
| 未完成资源 | UI 目录、三张 PNG、两个 Tooltip 脚本共六项缺 `.meta`；正向护盾条尚未接入 | 资源/GUID 与 Prefab 检查；未发现零字节文件、冲突标记或现有引用丢失 |
| 历史验证 | 最后成功结果属于 2026-11-23 立绘集成，早于书本代码修改 | `Logs/CharacterArt-Import.log`、`Logs/CharacterArt-Build.log`、`Logs/CharacterArt-PlayerVerification.json`；不能用于宣称本轮通过 |

恢复续做针对这些断点补齐书本场景与 Prefab 接线、缺失 `.meta`、正向盾条及验证器；保留已完成图片、现有立绘和正确代码。学习报告见 `Docs/BookUI-Learning.md`。没有以重跑旧整场景生成命令来恢复任务。

**恢复续做已完成，场景接线已保存，无需手工挂脚本或拖字段。** 本轮使用 Unity 2022.3.62f3c1，实际核对 URP 14.0.12、Input System 1.14.2、`activeInputHandler=1`；未安装依赖或更改 Project Settings。恢复检查详见 `Docs/Plans/2026-11-24-book-ui-recovery.md`。

| 本次实际检查 | 结果及边界 | 新证据 |
| --- | --- | --- |
| Unity 导入与编译 | 书本三张图片导入为 Sprite Single，缺失 meta 已补齐，场景与 Prefab 保存；后续最终 Windows 脚本编译通过 | `Logs/BookUI-Import.log`、`Logs/BookUI-Build.log` |
| Editor Play Mode | 33 项通过，捕获运行错误 0；完成 UTC 04:43:55。Null 图形设备、640×480，不证明视觉效果。此结果早于最终边线和验证器输入隔离调整，最终版本由下方 Player 验证 | `Logs/BookUI-PlayModeVerification.json`、`Logs/BookUI-PlayMode.log` |
| 最终 Windows 构建 | Succeeded，0 errors / 0 warnings；完成 UTC 04:58:58。独立输出至 `Builds/BookUI/Windows/CardCards.exe` | `Logs/BookUI-WindowsBuild.json`、`Logs/BookUI-Build.log` |
| 最终 Windows 实际运行 | 34 项通过，捕获运行错误 0；Direct3D11、1280×720、Microsoft YaHei；完成 UTC 04:59:41 | `Logs/BookUI-PlayerVerification.json`、`Logs/BookUI-Player.log` |
| 最终独立静态审查 | 58 项 meta、325 个序列化对象的引用与必需字段绑定通过；两个可选空字段已明确列出；67 个受保护配置、数据和既有美术文件与本次恢复快照逐字节一致，问题 0 项 | `Logs/BookUI-static-review.json`、`Logs/BookUI-Recovery-20261124/baseline.json` |
| 画面复核 | 实际查看最终 7 张截图：整备、物品浮窗、穿戴、选目标、整顿、胜利、失败。5×3 细边线可见且保留纸纹，左页生命/攻击及三槽可读，浮窗文字未裁切，旋转卡下护盾保持正向 | 上述 Player 报告 `screenshots` 内文件，均位于 `Logs/BookUI-Screenshots/`，本轮时间后缀为 `045933` 至 `045941` |
| 人工试玩 | 尚待用户操作与评价手感、美术；自动输入和截图不能代替人工试玩 | 下方旧人工验收步骤可作为战斗回归参考，书本操作见 README |

本次覆盖：5×3 与三单件槽；满槽、错部位、非法落点、满背包拒绝移动时状态不变；原 2×1 装备穿脱保持实例、尺寸和转向；敌人/物品真实悬停、离开、单击固定、Esc/外部点击关闭与拖动关闭；禁用行动悬停显示原因；四个书页按钮、取消、选目标与整顿退出；护盾比例及正向显示；完整胜负与两条重开路径。

验证中修正了两类问题：半透明格子使用 Outline 会产生整块深色叠影，现改为四条不拦截输入的细 Image；自动输入检查结束后恢复实体鼠标，会干扰随后浮窗检查，现将整套显式验证包在输入隔离的 `try/finally` 中，结束或失败时恢复设备。正常游戏启动不运行验证，也不隔离设备。失败的初次编译、Play Mode 和两次 Player 报告已保留为 `Logs/BookUI-Import-compilefailure.log`、`Logs/BookUI-PlayMode-firstfailure.*`、`Logs/BookUI-Player-firstfailure.*`、`Logs/BookUI-Player-secondfailure.*`，不作为通过证据。

较早两次构建各有一条 `-nographics` 无法更新 Ambient/Reflection Probes 的警告；最终增量构建报告为 0 warnings，实际 D3D11 画面也已检查。构建自动补写的 URP 资源已留存于 `Logs/BookUI-UniversalRP-final-build-generated.asset`；项目中的原资源按本次恢复快照逐字节保留，没有以 Git 回滚其他工作。旧 `Builds/Windows/` 包保留，本次运行或分发必须保留整个 `Builds/BookUI/Windows/` 目录。

本轮可观察验收：1280×720 下书本与双方队列互不遮挡；左页姓名、生命、攻击和三个单装备槽可读；右页恰为 5×3；四行动、取消及回合切换可用；物品/敌人悬停及固定浮窗可关闭且不影响拖拽；满槽、非法落点与背包放不下时物品不丢失；2×1 装备进槽再卸下保留实际尺寸和合法朝向；卡面旋转后护盾条与数字保持正向；完整胜负与重开维持原行为。

## 最新更新：2026-11-23 人物素材导入

依据：用户提供怪物设定PNG与双向剑客JPG，要求裁出骷髅蜘蛛并导入角色素材。蜘蛛裁框为原图像素 `(80,94,550,356)`，去除外侧连通白底；剑客保留双向全幅，等比缩至604×1024并去外侧白底。素材位于 `Assets/Art/Characters/`。

四名我方均绑定剑客Sprite，四名敌人均绑定蜘蛛Sprite；`CharacterCard.prefab/CardVisual/Portrait` 已绑定到视图，随原CardVisual旋转。上/下端文字有深色衬底，敌人图像与生命/护甲/血条分开。镜影没有独立素材，暂共用剑客图并加紫色。当前场景无需手工接线；角色数值、意图与规则未改。

| 本次实际检查 | 结果 | 来源 |
| --- | --- | --- |
| Unity导入与编译 | 通过，Unity2022.3.62f3c1实际导入为Sprite Single并保存Prefab/数据引用 | Logs/CharacterArt-Import.log |
| Windows构建 | Succeeded，0 errors / 1 warning | Logs/CharacterArt-Build.log、Logs/BattleWindowsBuild.json；本次完成UTC04:58:23 |
| Windows实际运行 | 30项现有检查通过，捕获运行错误0，Direct3D11、1280×720 | Logs/CharacterArt-PlayerVerification.json、Logs/CharacterArt-Player.log；本次完成UTC04:59:41 |
| 视觉复核 | 实际查看整备和整顿截图：蜘蛛完整可见，双向角色可见，180°旋转及镜影紫色表现正常，文字/生命条可读 | Player报告内01-preparation和05-reorganization截图 |
| 静态引用与保护范围 | meta、GUID、Inspector及资源引用审查通过；本轮事前快照中的场景、FirstBattle、Packages、ProjectSettings、AGENTS与恢复后的URP逐字节一致 | Logs/CharacterArt-static-review.json、Logs/CharacterArt-baseline.json |

唯一构建警告：`-nographics`批处理无法更新Ambient/Reflection Probes。当前卡面是Screen Space Overlay UI，实际Windows画面已检查；没有因此修改光照或Project Settings。未另跑本轮Editor Play Mode；上表Windows Player是本次运行证据，旧Play Mode结果属于下方2026-11-20记录。人工鼠标试玩与美术效果评价仍待用户。

构建对URP的补写版本保留为 `Logs/CharacterArt-UniversalRP-build-generated.asset`，原资源已按本轮快照恢复。上轮构建/Play Mode/静态报告备份在 `Logs/CharacterArt-PreviousResults/`，下方历史表的构建报告应读该备份；当前 `Logs/BattleWindowsBuild.json` 是本次立绘包报告。

学习与换图说明见 `Docs/CharacterArt-Learning.md`。原桌面素材未改；本轮未安装依赖、提交或推送。

日期：2026-11-20（北京时间）。本轮依据用户审查的方案与“开始实施”授权。旧首版2v2的结果是历史记录，不能替代下列本轮验证。

## 交付与入口

已完成单场“战前整备 → 4v4 → 胜负 → 重开”。四种操作与职业/装备词条、共享AP、三形态、真实射程、紧凑位次、角色/物品/敌人信息页、装备三区和共享背包已集成。

使用 Unity **2022.3.62f3c1** 运行 `Assets/Scenes/SampleScene.unity`，或启动 `Builds/Windows/CardCards.exe`。场景和Prefab引用已保存，无需手工挂脚本或拖字段。Windows包必须保留整个 `Builds/Windows/` 目录。

详细操作见 `README.md`，本轮数值和规则取舍见 `Docs/FourActions-Data.md`，技术学习报告见 `Docs/FourActions-Learning.md`。四人复用剑客职业作为验证阵容，射程为2/3/4/5；当前美术为占位视觉，尚需用户评价平衡与手感。

## 实际环境

| 项目 | 本次核对结果 | 依据 |
| --- | --- | --- |
| 工程根 | D:/cby/project/2026gamejam本身，也是Git工作区 | 文件结构、Git状态 |
| Unity | 2022.3.62f3c1 | ProjectVersion.txt、Editor/Player日志 |
| URP | 14.0.12 | manifest.json、packages-lock.json |
| 输入 | New Input System 1.14.2，activeInputHandler=1 | 包配置、ProjectSettings.asset、实际UI输入验证 |
| 窗口 | 1280×720，Windowed | 实际Windows Player断言及截图 |
| 字体 | Microsoft YaHei | Player报告和截图；使用本机系统字体 |
| 构建 | StandaloneWindows64 Development | 构建报告；未执行Release发布 |

本轮未安装Package、切换版本或主动修改Project Settings。Unity构建会补写UniversalRP.asset的预过滤/序列化字段；构建生成版本保留在 `Logs/FourActions-UniversalRP-build-generated.asset`，最终项目资源已逐字节恢复原快照。静态报告核对受保护配置；SceneTemplateSettings.json缺少事前快照，只记录当前SHA，不声称它未变化。

## 本次实际验证

| 检查 | 结果及边界 | 证据 |
| --- | --- | --- |
| 静态资源审查 | 46个资源/目录的meta齐全，GUID唯一；342个序列化对象的引用及Inspector字段检查通过；原FirstBattle未改 | Logs/FourActions-static-review.json |
| Unity编译 | 实际Editor和Windows脚本编译通过 | Logs/FourActions-PlayMode.log、Logs/FourActions-Build.log |
| 真实Play Mode | 23项检查通过，捕获运行错误0；批处理为Null图形设备、640×480，不能证明渲染效果 | Logs/BattleVerification.json |
| Windows构建 | Succeeded，0 errors / 0 warnings | Logs/BattleWindowsBuild.json |
| Windows程序运行 | 24项检查通过，捕获运行错误0；Direct3D11、1280×720、字体与输入链路通过 | Logs/FourActions-PlayerVerification.json、Logs/FourActions-Player.log |
| 可见画面复核 | 实际查看Player的整备、物品详情、装备、射程、整顿、胜利、失败七张截图；最终文字修正再次截图检查 | Player报告内screenshots的绝对路径 |
| 人工试玩 | 待用户操作；自动输入与截图不代表人工玩过 | 下方验收步骤 |

最终报告的completedUtc为准，转换北京时间需加8小时。Play Mode与Windows Player都通过同一套核心规则和输入检查，Player额外验证字形与截图。最后一次状态文字布局修正后重新完成Windows编译、构建和Player全套验证；Editor Play Mode的23项结果在该文字修正前取得，核心规则未再改变。

覆盖内容：

- AP4、动作费用、重复旋转、背面限制、恢复朝向、静置收手、取消不变更、重复提交保护。
- 职业/装备取值快照，静置16、旋转12/9，形态及装备上限下降夹取、上升不补满。
- 多段敌我目标选齐才提交；伤害、治疗、加甲；死亡跳过后段且无溢伤转移。
- 距离1–7、按角色限制射程、死亡紧凑、敌方射程及逐击重新选前排。
- 全队整顿、最后1AP等待主动退出、单人生存换装、静置后换位换装、阶段与死者权限。
- 网格类型、边界、碰撞、转向、失败回退、实例唯一性与外来网格拒绝。
- 虚拟鼠标经Input System → EventSystem实际选人、按钮、拖装备、角色插入换位；双击穿脱、右键/R转向、非法拖放回原位、单击只预览。
- 完整4v4胜利、只结束回合走到失败、两种终局重开、整备和背包重置。

验证输入来自虚拟鼠标/键盘。检查期间克隆InputSettings、隔离UI Actions设备并允许无焦点输入，结束后恢复；不会写入输入项目配置。截图证据来自可见Windows窗口；早期隐藏窗口的黑图和失败运行不作为通过依据。

已修正初轮验证发现的队列布局/缩放、装备双击和R转向、信息行裁切、敌人装饰叠数值、降上限误报受击、状态文字叠阵营标题等问题。最终结果以最新成功报告为依据。

## 场景及Inspector接线

- SampleScene/BattleRoot：BattleController引用FourVsFour.asset、场景BattleView；正常敌方间隔0.55秒，测试缩短值仅在内存中。
- Canvas：BattleView引用双方容器、CharacterCard Prefab、四操作/取消/结束/重开按钮、AP与提示、信息面板、背包网格、拖拽层和终局面板。CanvasScaler为1280×720、Expand。
- 信息面板：BattleInfoPanelView绑定三个书签、对应页面与文本，以及手持2×1、身着2×1、佩戴2×2网格；共享背包8×3。
- CharacterCard Prefab：按钮、卡面视觉根、中心对称姓名/职业、敌人血条与意图、外侧位次/距离引用齐全。卡面180°旋转，外侧文字保持可读。
- EventSystem：InputSystemUIInputModule，实际输入链路已验证。角色和装备视图按配置及稳定实例身份在运行时创建。

未新增Layer、碰撞或动画事件。`Assets/Editor/FourActionsAuthoring.cs` 只在显式菜单/批处理调用时写场景与数据，导入或正常运行不会执行；无需重复生成场景，避免覆盖后续手工调整。

## 范围与复跑

本轮复用原战斗脚本；新增效果解析器、装备/网格数据、信息与装备视图、六件装备资源和FourVsFour配置及配套meta。旧FirstBattle保留。用户已有AGENTS.md修改和策划案文件保留，未执行提交或推送。

C#与Markdown的差异空白检查通过；Unity自身生成的scene/prefab含空字段行尾空格，保留序列化格式，完整git diff --check仍会提示这些行，未把它报告为全量通过。

复跑：Unity菜单 `Card Cards/Verification/Run Play Mode Verification`；构建菜单 `Card Cards/Verification/Build Windows Development Player`。开发包参数 `--battle-smoke --battle-smoke-report <报告绝对路径>` 会运行检查并自动退出。普通启动不运行验证器。

尚未实现：30战推进、奖励、存档、随机词缀及状态/Buff持续/叠加玩法。伤害/治疗/加甲支持五种目标规则，但当前内容只投放敌方单体伤害和自身恢复。系统字体跨机器分发、Release构建与最终美术尚未验收。

## 用户可观察验收

1. 打开场景或程序：四名我方、四只敌人，前排靠中央，整备状态显示完整信息栏与8×3背包。
2. 选角色，拖动或双击装备穿脱；右键/R转向，非法位置回原位。拖角色只移动该角色，其他人相对顺序不变。
3. 开始战斗，选择前排剑客→旋转：只能选择射程内目标；取消不扣点，提交扣1点并卡面旋转。翻面扣2点，背面只能翻回。
4. 静置后该角色本回合收手；进入整顿扣1点，仍可换位换装。最后1点进入整顿时应等待主动退出才由敌方行动。
5. 检查护甲吸伤、死亡压缩、敌人意图与攻击；战斗胜负后重开应回到初始整备、装备和背包。
6. 评价中文可读性、选择提示、拖拽手感、行动节奏与数值，记录下一轮需要调整的内容。
