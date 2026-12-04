# 界面与换装优化：技术学习报告

2026-12-04，内容仅对应本轮实际代码。

| 技术与层次 | 当前职责、选择原因及阅读入口 |
| --- | --- |
| Coroutine / IEnumerator、yield return（核心，值得掌握） | CharacterCardView.BeginDefeatDissolve / DissolveAfterDefeat 逐帧改变透明度；复用已有淡出方法，不必引入动画控制器。暂停时不累计时间；禁用和重绑时停止协程，避免旧动画污染下一场。 |
| CanvasGroup、uGUI Text / Button / Outline（基础） | CanvasGroup 同时控制整张卡的透明度和鼠标阻挡；ApplyPlaytestLayout 调整 RectTransform，关闭多余文本并为亮色行动点描边。隐藏保留场景引用，不需要重建书本 UI。 |
| EventSystem.RaycastAll、New Input System（核心，值得掌握） | BattleView.IsEmptyBattlefieldPoint 从实际鼠标位置查询命中对象，按钮、卡面和背包被排除；地图、暂停等状态还需门禁。不能仅以“不是角色卡”判断空白，否则会误取消操作。 |
| 状态快照与普通 C# 方法（核心） | BattleController.TryMoveEquipment 先记录装备双方是否满血，移动成功后调用 RecalculateAfterEquipmentChange。普通 RecalculateStats 和读档不补血，避免把换装特殊规则扩散到所有属性刷新。 |
| out 参数、引用身份与先检查后提交（核心） | InventoryGridState.CanTransfer / TryPlanTransfer 先检查新旧物品在两边是否放得下，TryTransfer 再同时提交。旧物回来源格，所以背包满时也能换；失败不会先卸掉旧装备。 |
| ScriptableObject 数据复用、字符串插值、StringBuilder（基础） | description 是现有祝福资产的说明；人物和操作详情直接复用，按“名称（效果）”拼接，避免另维护一套效果文案。预览仍按实际规则计算最终整数。 |
| BuildPipeline.BuildPlayer、BuildOptions（了解即可） | 同一构建工具新增正式包入口，BuildOptions.None 不显示 Development Build 英文；Development 包单独用于验证。无需为了移除英文修改引擎或 Project Settings。 |

建议独立掌握前三条中的协程生命周期、鼠标命中判断，以及换装的“先预检后提交”。小练习：做两个仅一格的背包，拖放两个物品互换；目标不兼容时两边保持原样，再给物品增加生命上限并实现满血／受伤两种换装结果。作者工具和构建 API 暂时会使用即可，不需要因此扩展项目架构。
