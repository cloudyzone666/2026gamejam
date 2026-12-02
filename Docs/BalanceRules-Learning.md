# 行动点与统一装备加成：技术学习报告

日期：2026-12-02。依据：本次用户提出的三项规则调整及对应实现。实际验证结果以 `ENV_CHECK.md` 最新记录为准。

## 本次实现

- 行动点上限为存活我方人数，开战及每个我方回合回满；阵亡成员保留在名单中用于存档，但不提供行动点。动作消耗保持静置0、旋转1、翻面2、调整1，因此单人不能翻面。
- 新冒险的穿戴槽和共享背包为空，新招募角色也不带装备。恢复存档使用另一条路径，按保存的物品ID、实例ID和位置恢复已有装备。
- 装备只有一组攻击、生命、护甲固定加成，不区分上下端，不再额外触发静置或旋转效果。36份装备定义及三个Editor生成入口同步更新。
- 固定值取各件原上端属性，不叠加原下端或已移除的行动触发效果。普通精铁剑攻击力+2，短匕+1；皮甲生命+4／护甲+2，铁鳞甲生命+2／护甲+4，护符生命+3，战纹攻击力+1／护甲+1。五档稀有度继续按1／1.5／2／2.75／3.5向上取整。
- 介绍与奖励只显示名称、稀有度和非零加成；背景描述、操作说明和上下端段落移除。

## 技术与职责

| 技术／特性 | 学习层级 | 当前职责与选择理由 |
| --- | --- | --- |
| C#属性、`foreach`、`IReadOnlyList` | 基础，核心需独立掌握 | `BattleController.MaxActionPoints`从存活成员计算容量，避免另存一个会随招募或阵亡失效的常量；`ActionPoints`限制在容量内。 |
| `ScriptableObject`与序列化字段 | 基础，并值得深入 | `EquipmentDefinition`保存共享配置，`EquipmentInstance`保存每件物品身份与位置，`BattleUnitState`保存实际角色状态。改运行时数值不会修改共享装备资源。复用现有结构，无需新系统。 |
| `Mathf.FloorToInt`、加法顺序、`Mathf.Min/Max` | 基础，核心需独立掌握 | `RecalculateStats`和`GetAttack`先算形态基础值乘倍率并取整，再加装备值。例：基础10×倍率1.5，装备+2得到17；换成倍率1时得到12，装备增量仍为2。提高生命／护甲上限不自动补满，降低上限夹取当前值。 |
| 动作计划与运行时快照 | 值得深入 | `BattleActionResolver.BuildPlan`只组合职业与技能效果，读取已含装备固定加成的攻击值；全部效果完成后才切换形态，避免一次行动读到两套数值。 |
| `StringBuilder`、UGUI `Text` | 暂时了解即可 | `StatBonusDescription`统一格式化非零数值，悬停与奖励共用，避免两处文案再次分歧。 |
| `AssetDatabase`、Editor作者脚本、GUID | 暂时了解即可 | 资源生成器写入同一平铺字段，保留原资源身份。旧存档按原ID找得到已持有物品，无需改存档格式。 |

## 最值得读的代码

先读 `Assets/Scripts/Battle/BattleController.cs` 的 `MaxActionPoints`、`StartBattle`和`StartPlayerTurn`，理解“容量”与“剩余点数”。再读 `Assets/Scripts/Battle/BattleUnitState.cs` 的 `GetAttack`和`RecalculateStats`，掌握“先形态，后装备”。最后看 `EquipmentDefinition.StatBonusDescription`如何供两处UI使用。

独立练习：用普通C#写一个有两种形态的角色，基础攻击10，倍率分别1和1.5；装备提供+2。验证装备前后是10→12和15→17，再卸下恢复10和15。然后加入一个死亡队员，计算队伍总人数和存活人数，解释为何行动点使用后者。无需场景或额外框架。

## 场景与存档边界

沿用 `SampleScene`、原Battle／Run组件、Prefab及Inspector绑定；无需新增挂载或手工接线，没有Layer、碰撞、动画或依赖改动。初始数据位于 `Assets/Data/Battle/FourVsFour.asset`和`Assets/Data/Run/DraftParty.asset`。

旧存档保留物品与候选ID，不清空已有背包；装备按新规则重新计算，超过新上限的旧生命或护甲会被夹取。当前自动测试使用独立存档目录，不能替代用户真实旧档或人工数值平衡试玩。
