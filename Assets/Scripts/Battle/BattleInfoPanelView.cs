using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>The book's left page always shows an ally; inspection floats above the book.</summary>
    public sealed class BattleInfoPanelView : MonoBehaviour
    {
        [SerializeField] private Text unitNameText;
        [SerializeField] private Text healthValueText;
        [SerializeField] private Text attackValueText;
        [SerializeField] private Image healthFill;
        [SerializeField] private Image attackFill;
        [SerializeField] private InventoryGridView handheldGrid;
        [SerializeField] private InventoryGridView wornGrid;
        [SerializeField] private InventoryGridView accessoryGrid;
        [SerializeField] private BookTooltipView tooltip;

        private BattleView view;
        private BattleUnitState inspectedAlly;
        private BattleUnitState inspectedEnemy;
        private BattleUnitState previewedAlly;
        private EquipmentInstance inspectedItem;
        private BattleActionKind? inspectedAction;

        public BattleUnitState InspectedAlly => inspectedAlly;
        public BookTooltipView Tooltip => tooltip;
        public bool HasItemTooltip => inspectedItem != null && tooltip != null && tooltip.IsVisible;
        public bool HasEnemyTooltip => inspectedEnemy != null && tooltip != null && tooltip.IsVisible;
        public bool HasCharacterTooltip => previewedAlly != null && tooltip != null && tooltip.IsVisible;

        // Result phases still allow reward-time equipment inspection after the presentation ends.
        private bool CanInspect => view != null && view.Controller != null && !view.Controller.IsSuspended
            && !view.IsTransitionPlaying && !view.IsDraggingEquipment;

        public void Initialize(BattleView battleView)
        {
            view = battleView;
            if (unitNameText != null) unitNameText.gameObject.SetActive(false);
            handheldGrid.Initialize(view);
            wornGrid.Initialize(view);
            accessoryGrid.Initialize(view);
            if (tooltip != null) tooltip.Initialize();
        }

        public void Refresh()
        {
            if (view == null || view.Controller == null) return;
            if (!Contains(view.Controller.Allies, inspectedAlly) || !inspectedAlly.IsAlive)
            {
                inspectedAlly = null;
                foreach (BattleUnitState ally in view.Controller.Allies)
                    if (ally.IsAlive) { inspectedAlly = ally; break; }
            }
            if (inspectedItem != null && !ItemExists(inspectedItem)) CloseTooltip();
            if (inspectedEnemy != null && (!Contains(view.Controller.Enemies, inspectedEnemy) || !inspectedEnemy.IsAlive)) CloseTooltip();
            if (previewedAlly != null && (!Contains(view.Controller.Allies, previewedAlly) || !previewedAlly.IsAlive)) CloseTooltip();
            healthValueText.text = inspectedAlly == null ? "—" : $"{inspectedAlly.CurrentHealth}/{inspectedAlly.MaxHealth}";
            attackValueText.text = inspectedAlly == null ? "—" : inspectedAlly.Attack.ToString();
            healthFill.fillAmount = inspectedAlly == null || inspectedAlly.MaxHealth == 0 ? 0f
                : (float)inspectedAlly.CurrentHealth / inspectedAlly.MaxHealth;
            // Attack has no maximum: the painted strip is decorative, with its actual value above it.
            attackFill.fillAmount = inspectedAlly == null ? 0f : 1f;
            BindEquipmentGrid(handheldGrid, EquipmentSlotKind.Handheld);
            BindEquipmentGrid(wornGrid, EquipmentSlotKind.Worn);
            BindEquipmentGrid(accessoryGrid, EquipmentSlotKind.Accessory);
            if (tooltip != null && tooltip.IsVisible)
            {
                if (inspectedItem != null) tooltip.RefreshContent(inspectedItem.Definition.displayName, DescribeItem(inspectedItem));
                else if (inspectedEnemy != null) tooltip.RefreshContent(inspectedEnemy.Name, DescribeEnemy(inspectedEnemy));
                else if (previewedAlly != null) tooltip.RefreshContent(previewedAlly.Name, DescribeCharacter(previewedAlly));
                else if (inspectedAction.HasValue) tooltip.RefreshContent(ActionName(inspectedAction.Value), DescribeAction(inspectedAction.Value));
            }
        }

        private void BindEquipmentGrid(InventoryGridView gridView, EquipmentSlotKind kind)
        {
            InventoryGridState grid = null;
            if (inspectedAlly != null)
                foreach (InventoryGridState candidate in inspectedAlly.EquipmentGrids)
                    if (candidate.AllowedKind == kind) { grid = candidate; break; }
            gridView.Bind(grid);
            gridView.Refresh();
        }

        public void InspectUnit(BattleUnitState unit)
        {
            if (unit == null || !CanInspect) return;
            if (unit.IsEnemy)
            {
                RectTransform card = FindUnitRect(unit);
                BookTooltipTarget source = card == null ? null : card.GetComponent<BookTooltipTarget>();
                if (source != null) ShowEnemy(unit, source, PointerPosition());
            }
            else
            {
                inspectedAlly = unit;
                CloseTooltip();
                Refresh();
            }
        }

        public void InspectItem(EquipmentInstance item) { ShowItem(item, this, PointerPosition(), true); }
        public void PreviewItem(EquipmentInstance item, Object source, Vector2 position) { ShowItem(item, source, position, false); }
        public void PreviewEnemy(BattleUnitState unit, Object source, Vector2 position) { ShowEnemy(unit, source, position); }
        public void PreviewCharacter(BattleUnitState unit, Object source, Vector2 position)
        {
            if (unit == null || unit.IsEnemy || !unit.IsAlive || !CanInspect
                || tooltip == null || tooltip.IsPinned) return;
            previewedAlly = unit;
            inspectedItem = null;
            inspectedEnemy = null;
            inspectedAction = null;
            tooltip.Show(unit.Name, DescribeCharacter(unit), source, position, false, FindUnitRect(unit));
        }
        public void HidePreview(Object source) { if (tooltip != null) tooltip.HidePreview(source); }
        public void ShowCharacterPage() { CloseTooltip(); Refresh(); }

        public void CloseTooltip()
        {
            inspectedItem = null;
            inspectedEnemy = null;
            previewedAlly = null;
            inspectedAction = null;
            if (tooltip != null) tooltip.Close();
        }

        private void ShowItem(EquipmentInstance item, Object source, Vector2 position, bool pinned)
        {
            if (item == null || !CanInspect || tooltip == null) return;
            if (!pinned && tooltip.IsPinned) return;
            inspectedItem = item;
            inspectedEnemy = null;
            previewedAlly = null;
            inspectedAction = null;
            tooltip.Show(item.Definition.displayName, DescribeItem(item), source, position, pinned);
        }

        private void ShowEnemy(BattleUnitState unit, Object source, Vector2 position)
        {
            if (unit == null || !unit.IsEnemy || !unit.IsAlive || !CanInspect || tooltip == null || tooltip.IsPinned) return;
            inspectedEnemy = unit;
            previewedAlly = null;
            inspectedItem = null;
            inspectedAction = null;
            tooltip.Show(unit.Name, DescribeEnemy(unit), source, position, false, FindUnitRect(unit));
        }

        public void PreviewAction(BattleActionKind action, Object source, Vector2 position)
        {
            if (!CanInspect || tooltip == null || tooltip.IsPinned) return;
            inspectedAction = action;
            inspectedEnemy = null;
            previewedAlly = null;
            inspectedItem = null;
            tooltip.Show(ActionName(action), DescribeAction(action), source, position, false);
        }

        private string DescribeAction(BattleActionKind action)
        {
            BattleController controller = view.Controller;
            if (action == BattleActionKind.Reorganize && controller.Phase == BattlePhase.Reorganizing)
                return "退出整顿 · 0 AP\n整顿期间仅可更换装备，换位仅限战前整备。\n退出后才能继续行动；请主动结束我方回合。";
            int cost = action == BattleActionKind.Standby ? 0 : action == BattleActionKind.Flip ? 2 : 1;
            var text = new StringBuilder($"消耗 {cost} AP\n");
            string reason;
            text.AppendLine(controller.CanBeginAction(action, out reason) ? "当前可以执行" : reason);
            if (action == BattleActionKind.Reorganize)
                text.Append("仅更换装备；角色换位仅限战前整备。完成后主动退出，退出免费。");
            else
            {
                BattleUnitState actor = controller.SelectedAlly ?? inspectedAlly;
                if (actor == null) return text.ToString();
                text.AppendLine($"{actor.Name} · 攻击力 {actor.Attack}");
                text.Append(controller.PreviewAction(actor, action));
            }
            return text.ToString().TrimEnd();
        }

        private static string ActionName(BattleActionKind action)
        {
            return action == BattleActionKind.Standby ? "静置" : action == BattleActionKind.Rotate ? "旋转"
                : action == BattleActionKind.Flip ? "翻面" : "调整 / 退出整顿";
        }

        private string DescribeEnemy(BattleUnitState enemy)
        {
            string distance = inspectedAlly == null ? "" : $"\n距 {inspectedAlly.Name}：{view.Controller.GetDistance(inspectedAlly, enemy)}";
            string shield = enemy.UsesPattern || enemy.UsesPressureBehavior ? $"{enemy.CurrentArmor}（下次敌方回合开始清除）"
                : $"{enemy.CurrentArmor}/{enemy.MaxArmor}";
            string stats = enemy.UsesPressureBehavior ? $"攻击 {enemy.Attack}    护盾力 {enemy.Defense}\n" : string.Empty;
            return $"生命 {enemy.CurrentHealth}/{enemy.MaxHealth}    护盾 {shield}\n"
                + stats
                + $"位次 {view.Controller.GetLivingOrder(enemy)}    射程 {enemy.AttackRange}\n"
                + $"下一步：{view.Controller.DescribeEnemyIntent(enemy)}"
                + "\n" + enemy.PatternDescription
                + "\n攻击仅指向我方最前的存活角色；距离超过射程则跳过攻击。"
                + (enemy.HasVulnerability ? "\n破绽：下一次伤害行动额外承受4点伤害，不叠加。" : "")
                + (enemy.IsCharging ? $"\n打断进度：{enemy.ChargeDamage}/{enemy.BreakThreshold}（实际生命伤害）" : "") + distance;
        }

        private string DescribeCharacter(BattleUnitState ally)
        {
            var blessings = new StringBuilder();
            var actions = new[] { BattleActionKind.Standby, BattleActionKind.Rotate, BattleActionKind.Flip };
            foreach (BattleActionKind action in actions)
            {
                SkillDefinition blessing = ally.GetBlessing(action);
                blessings.AppendLine(ActionName(action) + "祝福：" + (blessing == null ? "空槽"
                    : $"{blessing.displayName}（{blessing.description}）"));
            }
            blessings.Append($"治疗次数 {ally.HealingChargesRemaining}/2");
            if (ally.HasMirrorReflection)
                blessings.Append($"\n镜反：下次护盾实际吸收正数伤害时等量返伤，最多 {ally.MirrorReflectionLimit}；下次我方回合开始清除。");
            string standby = ally.HasUsedStandby ? "本回合已静置" : ally.HasChangedFormThisTurn ? "本回合已变换形态，无法静置" : "本回合可静置";
            return $"生命 {ally.CurrentHealth}/{ally.MaxHealth}    护盾 {ally.CurrentArmor}（下次我方回合开始清除）\n"
                + $"攻击 {ally.Attack}    护盾力 {ally.Defense}    回血力 {ally.Support}\n"
                + $"位次 {view.Controller.GetLivingOrder(ally)}    射程 {ally.AttackRange}\n\n"
                + $"当前形态：{ally.CurrentForm.name}\n"
                + $"正面职业：{ally.FrontTop.name} / {ally.FrontBottom.name}\n背面形态：{ally.BackForm.name}\n\n"
                + $"{standby}\n{blessings}";
        }

        private RectTransform FindUnitRect(BattleUnitState unit)
        {
            foreach (CharacterCardView card in view.GetComponentsInChildren<CharacterCardView>(true))
                if (ReferenceEquals(card.Unit, unit)) return card.transform as RectTransform;
            return null;
        }

        private static string DescribeItem(EquipmentInstance instance)
        {
            return instance.Definition.BonusDescription;
        }

        private static string TargetName(EffectTarget target)
        {
            switch (target)
            {
                case EffectTarget.Self: return "自身";
                case EffectTarget.AllySingle: return "我方单体";
                case EffectTarget.AllyAll: return "我方全体";
                case EffectTarget.EnemyAll: return "敌方全体";
                default: return "敌方单体";
            }
        }

        private static Vector2 PointerPosition()
        {
            return Mouse.current == null ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) : Mouse.current.position.ReadValue();
        }

        private static bool Contains(System.Collections.Generic.IReadOnlyList<BattleUnitState> units, BattleUnitState unit)
        {
            if (unit == null) return false;
            foreach (BattleUnitState candidate in units) if (ReferenceEquals(candidate, unit)) return true;
            return false;
        }

        private bool ItemExists(EquipmentInstance item)
        {
            if (view.Controller.Backpack != null && view.Controller.Backpack.Find(item) != null) return true;
            foreach (BattleUnitState ally in view.Controller.Allies)
                foreach (InventoryGridState grid in ally.EquipmentGrids)
                    if (grid.Find(item) != null) return true;
            return false;
        }
    }
}
