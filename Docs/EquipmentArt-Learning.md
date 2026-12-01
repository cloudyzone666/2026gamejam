# 装备素材导入与 UI 显示

2026-12-01；依据用户提供的 `武器.jpg`，及“头盔先导入备用，不新增装备”的确认。

四件透明素材位于 `Assets/Art/Equipment/`。Sword 对应精铁剑／短匕，Breastplate 对应皮甲／铁鳞甲，Ring 对应护符／战纹；同类共用图标，以装备名称和详情区分。Helmet 仅供后续使用，不创建装备配置。金币没有导入。本轮只补图标引用，不改装备数值、ID、技能或奖励规则。

## 技术与职责

| 技术 | 层次 | 在项目中的职责与选用原因 |
| --- | --- | --- |
| PNG Alpha、Sprite、TextureImporter | 基础；导入 API 可按需查阅 | 从白底 JPEG 裁出透明 PNG；Sprite Single、Full Rect、无 mipmap、不压缩、Bilinear、Clamp。沿用项目已有的 UI Sprite 流程，避免增加图集或依赖。 |
| ScriptableObject 的 Sprite 引用 | 核心基础，值得独立掌握 | `EquipmentDefinition.icon` 保存表现资源。原有12份配置引用三类素材，运行时不按名字查找图片；存档仍保存装备稳定 ID，图片不写入存档。 |
| UGUI Image、RectTransform 相对锚点 | 核心基础，值得独立掌握 | `EquipmentItemView.RefreshAppearance` 同时服务背包、穿戴槽及拖动虚影；`preserveAspect` 保持细长剑的比例，底部留名称。有图显示图标，无图恢复文字。 |
| raycastTarget 与 CanvasGroup | 核心基础，值得独立掌握 | 图标／文字关闭射线接收，父物品或奖励 Button 负责交互；拖动虚影继续不阻挡射线。图片不会抢走拖放、双击和奖励领取。 |
| AssetDatabase、EditorUtility.SetDirty、菜单方法 | 进阶，暂时了解即可 | `EquipmentArtAuthoring.Apply` 定向设置4张纹理的导入参数并绑定已有装备，不重建场景。作者工具负责编辑期落盘，运行时只读取引用。 |
| C# 私有辅助方法、switch、集合 | 基础 | 公用外观方法避免物品和拖动虚影各写一套显示；作者工具按装备枚举选 Sprite。没有为素材引入新系统。 |

优先阅读 `EquipmentDefinition.icon` → `EquipmentItemView.RefreshAppearance`／`OnBeginDrag` → `RunView.RefreshEquipmentRewardIcon`。编辑期批量绑定不是运行时加载；正常打开 `SampleScene` 即可，原 `BattleView`／`RunView` 负责生成图标，不需手动挂组件或配置 Inspector。场景、Prefab、Layer、碰撞和动画事件均无需改动。

建议小练习：用一个 Button、一个子 Image 和一个子 Text 制作装备槽。给 Image 换两张不同长宽的图片，保持比例；关闭子对象的射线接收，确认点击图标仍触发父按钮；清空 Sprite 后显示完整名称。这个练习覆盖本轮最应掌握的资源引用、布局和输入关系。

## 素材来源与处理

源文件：`C:/Users/21712/Downloads/武器.jpg`，3508×2480。SHA256：`373E872A4ADD8EA54FF733C217C19CDC7748A5165A5BFDD5385B195C957615F6`。源图保持原样。

| 输出 | 原图裁切范围 x/y/宽/高 | 最终 PNG |
| --- | --- | --- |
| Helmet.png | 1360 / 210 / 510 / 610 | 415×552 |
| Ring.png | 2290 / 210 / 480 / 475 | 376×396 |
| Sword.png | 480 / 790 / 510 / 1210 | 420×1024 |
| Breastplate.png | 1290 / 920 / 740 / 660 | 677×599 |

使用 Windows 自带 System.Drawing 从边缘连通的近白背景生成透明度，戒指内孔另设背景种子；内部金属高光保留，只对接触背景的边缘像素去除白色底色，再紧裁并保留少量透明边距，最长边限制1024。处理脚本及棋盘预览留在 `Logs/ExtractEquipmentArt.ps1`、`Logs/EquipmentArt-Extracted.png`。没有安装图像处理依赖。

本轮实际验证证据及人工试玩边界见 `ENV_CHECK.md` 的装备素材记录。自动 UI 验证采用真实 EventSystem 射线和组件事件派发，不代表人工鼠标试玩。
