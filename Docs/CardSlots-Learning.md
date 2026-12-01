# 白色角色卡、悬停详情与单格装备

日期：2026-12-01。对应本次界面和背包简化；实际运行证据见ENV_CHECK.md。

| 技术与学习层次 | 本次职责 | 为什么这样实现、从哪里读 |
| --- | --- | --- |
| UGUI Image、Color、RectTransform（基础，核心） | 用无Sprite的白色Image画矩形卡底，现有立绘按比例放在上面 | 纯色矩形无需新增图片。读CharacterCardView.Bind／Refresh和RunAuthoring.BuildRecruitmentInterface；受击仍短暂闪红，正背卡底都恢复白色 |
| Button与IPointerEnterHandler／IPointerExitHandler（基础，核心） | 点击招募与悬停检查各自响应对应事件 | RecruitCardTooltipTarget只转发进入／离开，原Button继续负责招募；避免悬停修改队伍或奖励 |
| CanvasGroup与Graphic.raycastTarget（值得深入） | 详情浮窗可见，但不拦截卡片点击；离开／禁用后关闭 | 复用BookTooltipView.Initialize／HidePreview。可见UI不一定要参与射线检测，这是防止悬停闪烁、点击被遮挡的关键 |
| 配置、实例与只读预览（基础到进阶） | 招募详情使用实际初始装备计算属性，与入队后的数值一致 | RunView.DescribeRecruit创建脱离队伍的BattleUnitState预览，只用于读数；模板和现有队员均不修改 |
| C#属性与兼容字段（核心） | EquipmentInstance.Width／Height固定1，Rotated固定false；旧尺寸／转向字段仍能读取 | 在实例边界统一规则，旧配置和旧存档不会重新引入多格装备。保留格式避免为了界面简化更换存档版本 |
| 有序集合、边界检查与原子移动（核心） | 背包15个独立位置；一格一个物品，满格、部位不符或非法落点时原物品保留 | 沿用InventoryGridState.CanPlace／TryTransfer，只保留单位置冲突。先验证目标，再提交移动，不需要另建库存系统 |
| UnityEditor SerializedObject与PrefabUtility（进阶，暂时了解） | 保存白色Prefab与招募浮窗字段，使SampleScene直接可用 | RunAuthoring.ApplyCardSlots定向更新；游戏运行不依赖编辑器作者工具 |

建议独立掌握：一次UI操作如何从指针事件到控制器；显示与状态修改的边界；先检查再移动的完整性。历史兼容字段和编辑器批量接线暂时了解用途即可。

小练习：做一个三槽背包和三件物品。每件只能占一个槽，拖到已占用槽时返回原位；悬停显示名称，浮窗出现后仍能点击原物品。再读取一份包含width=2、rotated=true的旧数据，确认物品仍只占一槽且ID不变。
