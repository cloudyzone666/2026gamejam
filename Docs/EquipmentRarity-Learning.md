# 装备稀有度、外观变体与简洁介绍

2026-12-01。用户授权设计装备稀有度，并要求格内图标居中、隐藏名称、介绍显示稀有度及有效数值。

## 本轮设计

采用常见 RPG 的白、绿、蓝、紫、橙五档颜色语言。每档均有短匕、精铁剑、皮甲、铁鳞甲、护符、战纹六种装备，保持原有用途与上下端结构，共30份局内定义。普通短匕保留原素材颜色；皮甲改为棕色皮革，鳞甲为冷色金属，饰品以不同宝石／金属区分。稀有以上镶嵌宝石，史诗与传说增加符纹。图标变体只影响表现；实际强度由装备定义的数值决定。

| 稀有度 | 颜色 | 新生成奖励的场次 | 非零整数加成及效果追加量 |
| --- | --- | --- | --- |
| 普通 | 白 | 1–4 | 原值 ×1 |
| 精良 | 绿 | 5–8 | 原值 ×1.5 |
| 稀有 | 蓝 | 9–12 | 原值 ×2 |
| 史诗 | 紫 | 13–16 | 原值 ×2.75 |
| 传说 | 橙 | 17–24 | 原值 ×3.5 |

每场仍从对应档的六件中随机三选一，同次不重复。倍率向上取整，例如短匕上端攻击1→2→2→3→4，静置追加量1→2→2→3→4；铁鳞甲上端护盾4→6→8→11→14。低整数属性会因取整在相邻档出现相同值，整件装备的其他加成／追加效果仍按同一规则成长。原为0的项目保持0，原效果的攻击倍率、类型、目标与触发时机保持原样。

队员自带装备保持普通档；加入队伍时不因进度免费升级。已持有的普通装备及旧存档中已经生成的奖励保持原定义，新规则只影响之后生成的奖励。头盔继续备用，金币未使用。

## 使用的技术与职责

| 技术／C#特性 | 学习层次 | 本轮职责与选择原因 |
| --- | --- | --- |
| `enum`、只读表达式属性、`switch` | 核心基础 | `EquipmentDefinition.rarity` 明确五档；`RarityName`／`RarityColor`集中提供文字和配色。默认Common=0使缺字段的旧资源按普通处理。 |
| ScriptableObject 与稳定内容ID | 核心，值得独立掌握 | 普通与升级装备是独立定义，实例仍以原有ID保存。普通ID不改，高档追加`_r2`至`_r5`，读档通过完整池解析。避免运行中修改共享定义而影响所有同款物品。 |
| UGUI Image、RectTransform、透明PNG | 核心基础 | `EquipmentItemView.RefreshAppearance`令物品、装备槽和拖动虚影图标四边留6px、保持比例；禁用格内Text，名字保留在介绍。透明画布与原轮廓保留，图标不拦截指针。 |
| 确定性随机、按档筛选列表 | 基础到进阶 | `RunController.OnBattleEnded`复用原24场奖励档位，只筛当前档装备ID，再交给已有无放回三选一逻辑；候选在生成后保存，读档不重抽。没有增加第二套随机规则。 |
| 条件格式化、StringBuilder | 基础 | `BattleInfoPanelView.DescribeItem`列出稀有度；`AppendEnd`只显示非零属性和实际有效的效果，整端为空则略过。数据中的0和空数组仍保留，界面按内容显示。 |
| 编辑器AssetDatabase、Instantiate、CopySerialized、Mathf.CeilToInt | 进阶，暂时了解用法 | `EquipmentArtAuthoring.ApplyRarities`每次从普通件深复制派生高档，保存为可检查的asset；更新时保持GUID，重复执行不会把倍率累乘。`RunAuthoring.Apply`调用同一入口，重建内容后仍保留五档池。 |

最值得独立掌握：定义与实例的区别、稳定ID读档、UI锚点与射线、奖励随机结果的保存。素材的像素改色、编辑器批量导入与验证器反射可暂时了解；正常游玩不依赖编辑器工具。

建议阅读顺序：`EquipmentDefinition.cs` → `EquipmentItemView.RefreshAppearance` → `BattleInfoPanelView.AppendEnd` → `RunController.OnBattleEnded` → `EquipmentArtAuthoring.ApplyRarities`。

小练习：做三份同款装备定义，分别普通／稀有／传说；在独立UI里用三个槽显示等比图标，悬停只列稀有度与非零攻击。保存实例ID与定义ID后重载，确认同款不同档位保持各自数值。

## 资源与接线

30张外观位于 `Assets/Art/Equipment/Variants/`，升级定义位于 `Assets/Data/Run/Equipment/Upgrades/`。保留四张原始拆分图。变体使用固定像素改色、材质映射、宝石和符纹叠加，再以原透明度约束轮廓及戒指内孔；普通短匕与原Sword.png字节相同。处理脚本与五档素材预览留在 `Logs/CreateEquipmentVariants.ps1`、`Logs/EquipmentRarity-Variants.png`。

原场景及Prefab不需改动，无需手动挂脚本或拖Inspector字段。`EquipmentItemView`和`RunView`继续运行时创建图标，12份原始／局内普通装备与24升级定义的引用已由作者工具保存。Layer、碰撞和动画不涉及。实际编译、Play Mode、Windows构建与画面复核结果见 `ENV_CHECK.md` 最新记录；自动流程验证不能代替原数值整局平衡和鼠标手感试玩。
