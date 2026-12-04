# 阵亡与站位修订：技术学习

本报告只涉及 2026-12-04 本轮实际改动。

| 技术 | 层次与当前职责 | 为什么使用 |
| --- | --- | --- |
| `IsAlive`、条件判断、`List` 与 `RemoveAll` | 基础。区分战斗中的死亡状态和结算后队伍成员；存档只捕获幸存者 | 先保留死亡对象用于动画，再清除队伍记录，避免直接删名单导致卡面瞬间消失。装备和祝福跟随其所属角色失去，无需再建死亡物品系统 |
| 控制器阶段权限 | 核心，值得独立掌握。`CanReorderAllies` 只允许战前，`CanModifyEquipment` 仍允许战中调整 | UI 禁拖动和规则 API 拒绝同时生效，避免只隐藏交互后仍能从其他调用入口换位 |
| `IEnumerator`、协程、`Time.unscaledDeltaTime` | 进阶。沿用卡面退场协程，逐帧计算透明度与上移，显式检查暂停状态 | 复用已有淡出，不增加 Animator 资产；规则结算与动画分开，不因等待画面延迟保存结果 |
| `RectTransform.anchoredPosition`、`CanvasGroup` | Unity UI 基础。前者按阵营分别控制我方向上、怪物原右上漂移，后者调整整张卡透明度并关闭射线和交互 | 整张卡同步退场，避免只让立绘消失而血条或按钮残留 |
| 视觉卡位与 `LateUpdate` | 核心，值得独立掌握。`CardFormationLayout.SetCards` 保留仍在退场的卡位，布局跳过该卡的根变换；`RemoveCompletedCards` 在动画结束后释放位置，随后补位 | 只让布局等待画面完成，战斗逻辑仍立即排除死亡目标；不让动画与布局同时改同一个位置，也不需要新增计时器或修改射程规则 |
| `IPointerEnterHandler` / `IPointerExitHandler` 与浮窗来源对象 | 核心，值得独立掌握。敌人悬停与点击使用同一个卡面来源，鼠标移出按来源关闭临时说明 | 复用原浮窗，不增加第二套介绍；来源一致才能让移出事件关闭点击后显示的详情 |
| 已有快照、存档校验与事件回调 | 进阶。伤亡后人数不再等于累计招募次数，终局允许空队伍；结算演出完成后清理运行时死者 | 只改必要的队伍不变量，保留候选、领取、随机状态及战前快照机制 |

建议先阅读 `BattleController.TryMoveAlly`、`BattleView.RefreshCards`、`CardFormationLayout.LateUpdate`、`CharacterCardView.BeginDefeatDissolve` 与 `RunController.CaptureParty`，独立理解“规则是否允许”“是否显示”“是否保存”为何要分别判断。协程取消、浮窗定位和存档文件安全替换目前只需理解现有调用关系，无需为了本轮改动重写。
