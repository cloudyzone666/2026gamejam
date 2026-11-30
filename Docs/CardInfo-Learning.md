# 卡面信息精简：技术学习记录

日期：2026-11-25。需求是卡面仅保留生命、护盾和敌方意图，下方书本 UI 不动。本轮复用现有组件，不引入新依赖或架构。

| 技术与层次 | 在本次修改中的职责 | 选择原因与掌握程度 |
| --- | --- | --- |
| `GameObject.SetActive`、`[SerializeField]`，基础、核心 | `CharacterCardView.HideSecondaryInformation` 隐藏姓名、职业、位次、距离、状态和衬底；保留原对象及序列化引用 | 隐藏适合此次可逆的显示需求；同时关闭刷新时的重新激活，避免旋转、翻面后文字回显。值得独立掌握对象激活与组件引用。 |
| uGUI `Image.fillAmount`、`Mathf.Clamp01`，基础、核心 | 继续用当前生命 / 生命上限更新双方血条，现有护盾更新不变 | 复用已有数据和条形组件，显示与战斗结算分开；无需另写一套数值系统。值得独立掌握比例填充。 |
| `RectTransform` 父子层级与宽度更新，基础、核心，可深入 | 将原有生命条底板、填充和数字移到卡根节点，作为 `CardVisual` 的同级；随卡宽度更新显示范围 | 子对象继承父对象旋转，因此生命 UI 移出旋转根即可保持正向。应掌握局部坐标与变换继承；透视网格投影细节暂时只需了解，本次没有修改它。 |
| C# 方法封装和现有 `IEnumerator` 协程，基础 / 进阶了解 | 一个小方法集中关闭次要信息；现有受击协程只保留闪红，停止生成伤害数字 | 直接复用当前视图和反馈流程。方法封装应掌握；协程逐帧动画暂时理解运行过程即可，本轮没有引入新的动画系统。 |

建议先读 `Assets/Scripts/Battle/CharacterCardView.cs` 的 `Refresh`、`HideSecondaryInformation` 和 `UpdateVisualWidth`，再在 `Assets/Prefabs/Battle/CharacterCard.prefab` 中比较 `CardVisual` 与生命/护盾 UI 的层级。

接线已直接保存到原 Prefab，原场景继续引用它，无需手工挂脚本或拖 Inspector 字段。实际验证记录及尚未验证部分见 `ENV_CHECK.md` 的 2026-11-25 条目。
