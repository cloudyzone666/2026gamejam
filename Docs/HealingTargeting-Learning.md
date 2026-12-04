# 治疗耗尽后的目标选择：技术学习报告

2026-12-04，针对静置、旋转、双向翻面的混合伤害与治疗操作。

## 本次实际使用的技术

| 技术 | 层次 | 当前职责 |
| --- | --- | --- |
| C# 参数、条件与 `continue` | 基础、应掌握 | `AssignTargets(plan, canHeal)` 在治疗次数耗尽时跳过治疗目标分配，继续处理伤害、护盾等效果。 |
| `List<T>` 与索引 | 基础、应掌握 | `Steps` 保存效果，`TargetRules` 保存实际需要点击的目标规则；效果通过 `TargetIndex` 读取玩家已选择的目标。 |
| 规划与结算分离 | 核心、值得深入 | `BuildPlan` 只读取当前资源并规划，`CommitAction` 在选齐目标后才扣AP、变形及应用效果；预览与取消不改变战斗状态。 |
| Unity运行时验证与uGUI输入 | 了解工具用途即可 | 规则夹具通过实际控制器验证三种操作；真实Canvas使用隔离的Input System虚拟鼠标检查玩家点击流程。验证代码仅在Editor或Development构建中存在。 |

## 为什么这样改

原来的结算已经用 `HealingChargesRemaining > 0` 判断能否治疗，但目标规划没有相同判断，因此出现“选了队友也不会回血”的额外步骤。本次在共同的目标分配入口应用同一条件，不为每个操作单独增加判断。

治疗效果仍留在 `Steps`，让 `BattleController.PreviewAction` 显示“治疗0（治疗次数耗尽）”；不把它加入 `TargetRules`。结算仍先跳过这段治疗，再读取目标索引，因此不会访问未分配的索引。职业治疗和祝福治疗使用相同的耗尽提示，与现有执行规则一致。

被跳过的治疗也不更新前一个有效单体目标：例如“敌方伤害→耗尽治疗→敌方伤害”共用一次敌人选择。“伤害→治疗与加盾”中的有效加盾仍会要求选择队友。满血不消耗次数的既有规则保留；本次没有根据满血自动取消治疗选择。

## 最值得独立掌握的代码

先阅读 `Assets/Scripts/Battle/BattleActionResolver.cs` 的 `BuildPlan` 与 `AssignTargets`，理解“效果条数”和“点击次数”为什么不同；再读 `Assets/Scripts/Battle/BattleController.cs` 的 `BeginAction`、`SelectTarget` 与 `CommitAction`，追踪一次选择如何最终提交。

这次的核心是让目标规划与实际执行使用一致的可用性条件，同时保持规划无副作用。运行时测试的协程调度、虚拟设备隔离和截图工具暂时了解用途即可，无需为了这个修复重写UI或学习新的动画系统。沿用现有场景、Prefab与Inspector绑定，无需重新接线。
