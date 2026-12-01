# 二十四战、压力敌群与招募：技术学习报告

日期：2026-11-30。本文只解释本次实际使用的实现方式。

| 技术与层次 | 当前职责 | 选择理由与阅读入口 |
|---|---|---|
| C#类、属性、枚举与List（基础，核心） | 表示队员、敌人偏好、攻击／防御意图和有序队伍 | 直接扩展原数据结构；先读BattleDefinition.EnemyDefinition、BattleUnitState的构造和意图属性 |
| 配置与实例分离（核心，值得掌握） | 同一剑客配置可以加入多次，但每名队员独立拥有生命、装备、技能和InstanceId | 配置ID说明“是哪种角色”，实例ID说明“具体是哪一名”；读RunController.CaptureParty／RestoreParty和BattleUnitState.InstanceId |
| ScriptableObject与Serializable／JsonUtility（基础到进阶） | Unity资产保存模板与奖励配置，普通可序列化类保存局内地图、候选及队员快照 | 沿用现有资产与JSON存档，不引入数据库；重点读RunChapterDefinition、RunProgress和RunSaveService |
| 有种子的伪随机与结果快照（进阶，核心） | 地图、压力拆分、候选及敌人行动可重复；看地图和读档不重抽 | 复用RunRandom，并把生成结果保存到node.enemySpawns；读RunEncounterGenerator.Populate／CreateEncounter和BattleUnitState.RollEnemyIntent |
| 阶段状态与边界结算（核心） | 24个全局战次分成三张地图，区别中途Boss与最终通关；仅胜利结算复活 | 单一进度避免跨图重置角色；读RunMapGenerator.Generate、RunController.OnBattleEnded／ContinueAfterRewards和BattleUnitState.ReviveAfterBattle |
| C#事件与事务门禁（进阶，值得深入） | PartyChanged通知保存与UI刷新；阻止事件同步回调再次领取招募 | 事件会立即调用订阅者，并非另开线程；rewardTransaction让ActiveRewards在领取期间拒绝重入。读ClaimRecruit、ActiveRewards、OnPartyChanged |
| Coroutine／IEnumerator（基础到进阶） | 敌人逐个展示并执行意图，在敌方回合开始清旧盾 | 沿用原逐行动流程；界面显示与结算读取同一意图。读BattleController.RunEnemyTurn |
| UGUI Button、Text、Image、RectTransform（基础） | 招募三选一展示立绘、属性、装备与技能槽，地图只显示当前八层 | 复用现有Canvas和按钮体系；读RunView.RefreshRecruitment／DrawMap及RunAuthoring.BuildRecruitmentInterface |
| UnityEditor SerializedObject与场景保存（进阶，暂时了解） | 保存新增招募字段引用，使正常打开场景即可使用 | 只用于一次性接线，游戏运行不依赖编辑器工具；读RunAuthoring.ApplyProgression |

## 最值得独立掌握的关系

长期队伍名单保留所有成员；本场战斗用IsAlive过滤行动、目标和可见卡面。死亡不删除队员，胜利结算才把0血恢复1血。普通治疗和存档加载不能偷偷承担复活职责。

先读BattleUnitState.ReviveAfterBattle，再读RunController.OnBattleEnded：先复活、再捕获快照、再创建招募和奖励、最后保存。这个顺序保证奖励页面和读档看到同一份队伍。

同款角色不能以模板ID充当实例ID。RunAllySnapshot同时保存definitionId与instanceId；RestoreParty查模板配置，再把同一个实例ID传入构造函数，恢复该成员的资源和装备。

## 一个可独立完成的小练习

写一个不依赖Unity场景的三人小队练习：两人使用同一个“剑客”模板，各有独立ID和生命。让其中一人降到0血，打印存活名单；执行胜利结算后恢复其1血；序列化再读取，断言两名剑客ID不同、装备不交换、总人数始终为三。完成后再加一次“领取奖励时回调再次领取”的事件，使用事务门禁确保只增加一个成员。

本次核心是实例身份、结算顺序、持久化随机结果和阶段推进。编辑器批量接线、校验和及截图渲染的内部细节目前了解用途即可，不必先深入掌握。
