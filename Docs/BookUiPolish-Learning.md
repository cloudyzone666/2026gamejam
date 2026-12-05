# 书本倾斜界面：技术学习报告

## 第三轮细化：改变显示边界与复用按钮形状

本轮核心仍是`BookUiPresentation.Apply`的四角定义与`InventoryGridView.GridToLocal`／`TryGetCell`的正反映射。只修改背包显示四角即可让15格、装备、外框与预览一起铺满蓝线标出的范围，逻辑容量仍由原网格数据决定。显示尺寸与数据容量分离值得独立掌握；不需要为扩大画面另造一套背包或逐格手调位置。

四张操作PNG复用同一“静置”底形及Alpha，内部换入各自原符号，运行时继续用`Image`与原有Alpha命中。这属于基础Sprite复用：相同外形不会使功能相同，按钮的事件绑定仍决定其行为。离线`UniformActions`先分离符号与底形，再合成；`RemoveOldActionFaces`只在旧按钮范围修补，保留原棕色背衬。图像掩膜、邻域修补与多尺度污渍是作者工具知识，目前了解职责即可，优先学习运行时显示与输入共用几何。

没有新增Unity组件、依赖或C#框架。C#沿用`Vector2`构造、方法调用和数组；验证工具的可空`Vector2?`允许拖放测试选择指定落点，未改变游戏操作逻辑。独立练习：在现有2×2投影网格中只移动右上角，观察四格与图标如何同步变形，再点击旧边界之外的新区域，确认逆映射仍能识别同一逻辑格。

## 第二轮细化：先掌握布局、留白与命中

`BookUiPresentation.Apply`用`RectTransform`的左上锚点、`anchoredPosition`和`sizeDelta`设置绝对布局，底图与BookInfo同时下移67像素，背包单独同步。这属于基础知识，也是本次核心：父对象移动会带动子对象，直属Canvas的背包则必须另行处理。选择绝对赋值，使编辑器保存和运行时多次刷新得到同一位置；不采用每次再加偏移量，避免越刷越往下移。

`Image.preserveAspect`负责操作图标比例；装备仍在`InventoryGridView.EquipmentLogicalRect`先等比拟合再透视，装备槽内边距从9减到2像素。因此物品更大，图像与鼠标抓点继续使用同一位置计算。值得独立掌握的是容器大小、图片可见大小与透明边距之间的区别。

放大后相邻按钮的透明矩形边距重叠，`Image.alphaHitTestMinimumThreshold`按贴图Alpha排除这些区域，避免透明部分抢走另一按钮的点击。它要求贴图可读；`TextureImporter.isReadable`只对四张96×96操作图启用，保留少量CPU贴图数据，其他大图继续不可读。这是本次值得理解的uGUI命中技术；暂时不必深入纹理内存布局。最值得阅读的方法为`ConfigureAction`与`BookUiAuthoring.ImportSprite`。

`RunView.ApplyNavigationLayout`迁移地图按钮，`SaveMenuView.ApplyNavigationLayout`隐藏旧入口；输入仍由已有New Input System的`Keyboard.current.escapeKey.wasPressedThisFrame`处理。显示对象与操作逻辑分离，因此隐藏按钮后无需重写暂停系统。C#仅使用常量、条件表达式和现有方法调用，没有引入新架构；底图用离线System.Drawing抗锯齿路径、淡色混合与原图笔迹复用，游戏运行时不承担修图工作。

独立练习：在Canvas上放两个带透明边距的图标，放大到矩形相互重叠，分别体验未启用与启用Alpha命中的区别；再把两者挂到同一父对象，给父对象设置固定偏移，重复点击“刷新布局”十次，确认位置不会累计改变。

日期：2026-12-05。对应书本素材清理、透明操作图标及背包／装备槽的倾斜显示，不涉及战斗规则改动。验证证据见 ENV_CHECK。

## 基础知识：Sprite、Image 与 RectTransform

PNG 的透明通道决定哪些位置能看到下方书页。装备原图已有透明区域，旧界面额外生成的 Image 色块才是方底来源。因此这轮保留装备原图，移除底色，把格子、图标和选中提示分别绘制。

`BookUiPresentation.Apply` 负责绑定新 Sprite、定位四个操作按钮、隐藏旧 Text，并设置左右书页的目标四角。`RectTransform` 的 anchor、pivot 和 anchoredPosition 决定局部坐标的原点；本轮网格以左上为原点，向右为正 X、Unity 局部向上为正 Y。

这些属于应独立掌握的基础。先阅读 `BookUiPresentation.ConfigureAction` 与 `PlaceGrid`，理解为什么隐藏文字后还要把 Button.targetGraphic 改成实际图标：按钮的悬停、按下和禁用颜色由 targetGraphic 接收。

## 核心技术：显示与命中共用坐标变换

前倾书页有近大远小，只旋转每张装备图片无法让它们贴合同一组格子。本轮保留规则层的矩形网格，通过四个角把它映射到显示斜面。

`InventoryGridView.GridToLocal` 将逻辑位置投到书页；`TryGetCell` 通过逆映射将鼠标位置还原成逻辑格子。`RectTransformUtility` 和 `TransformPoint`／`InverseTransformPoint` 负责屏幕、网格和拖拽层之间的空间转换。`EquipmentItemView.IsRaycastLocationValid` 进一步排除四边形包围盒中实际不属于该装备的区域。

最值得独立掌握的是“同一份位置定义同时服务显示和输入”。建议按 `GridToLocal → TryGetCell → EquipmentItemView.UpdateDragPreview` 阅读。否则只把图片画斜，点击和拖放仍按矩形判断，就会产生看得见却点不到的问题。

## 进阶知识：BaseMeshEffect 与投影

`BookPageMeshEffect.ModifyMesh` 细分 uGUI 图形，并改变顶点位置而保留贴图 UV，使格线、装备及落点提示贴合页面。`Project` 与 `TryUnproject` 使用同一四角投影及逆变换。

这部分值得以后深入学习，但目前先理解输入是规则平面、输出是四边形即可。投影系数推导和网格细分不必立即背下来。选择这个方案是因为现有书本属于 Screen Space Overlay UI，可以沿用 Canvas、按钮、悬停和输入系统，局部接入就能完成需求；无需另加摄像机、离屏渲染或点击转发系统。

## C# 与编辑器工具

`[SerializeField]` 保留可存入场景的 Sprite 与四角参数；Dictionary 继续维护装备实例与显示对象的对应关系；`out` 参数同时返回逆映射是否成功与结果。没有引入新的语言框架。

`BookUiAuthoring.ApplyPolish` 使用 TextureImporter、SerializedObject 与 EditorSceneManager 导入透明素材、绑定引用并保存现有场景。开发者目前只需了解这一入口承担接线工作；优先学习运行时的坐标与输入流程。

## 独立练习

在一个空白 Canvas 中建立 2×2 网格，先完成平面点击；再定义一个上窄下宽的四边形，让每格和一张透明图标共同倾斜。点击四格中心应分别返回正确坐标，点击四边形外、包围矩形内的空区应无命中。最后加一个随鼠标移动的透明图标，比较未做逆映射与使用逆映射时的落格差异。
