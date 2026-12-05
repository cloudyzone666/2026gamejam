using System;
using System.Collections.Generic;
using CardCards.Run;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Scene UI wiring and presentation. Rules and inventory transactions remain in the controller.</summary>
    public sealed class BattleView : MonoBehaviour
    {
        [Header("Character cards")]
        [SerializeField] private CharacterCardView characterCardPrefab;
        [SerializeField] private RectTransform allyContainer;
        [SerializeField] private RectTransform enemyContainer;
        [SerializeField] private CardFormationSettings cardFormationSettings;
        [Header("Battle information")]
        [SerializeField] private Text turnText;
        [SerializeField] private Text instructionText;
        [SerializeField] private Text selectionText;
        [SerializeField] private Text actionPointText;
        [SerializeField] private Text logText;
        [Header("Actions")]
        [SerializeField] private Button standbyButton;
        [SerializeField] private Button rotateButton;
        [SerializeField] private Button flipButton;
        [SerializeField] private Button adjustButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button endTurnButton;
        [Header("Information and inventory")]
        [SerializeField] private BattleInfoPanelView infoPanel;
        [SerializeField] private InventoryGridView backpackGrid;
        [SerializeField] private RectTransform dragLayer;
        [Header("Result")]
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private Text resultText;
        [SerializeField] private Button restartButton;

        private static Font sharedFont;
        private readonly Dictionary<BattleUnitState, CharacterCardView> allyCards = new Dictionary<BattleUnitState, CharacterCardView>();
        private readonly Dictionary<BattleUnitState, CharacterCardView> enemyCards = new Dictionary<BattleUnitState, CharacterCardView>();
        private BattleController controller;
        private RunController runController;
        private bool buttonsBound;
        private bool configured;
        private EquipmentItemView activeEquipmentDrag;
        private CardFormationSettings runtimePresentationSettings;
        private readonly List<CharacterCardView> visibleCards = new List<CharacterCardView>(4);
        private readonly List<RaycastResult> pointerHits = new List<RaycastResult>();
        private readonly List<CharacterCardView> resultCards = new List<CharacterCardView>(4);
        private BattleTransitionView transitions;
        private BattleWheelView wheel;
        private bool preserveVictoryCards;
        private bool enemyFormationWasEnabled;

        public BattleController Controller => controller;
        public RectTransform DragLayer => dragLayer;
        public BattleInfoPanelView InfoPanel => infoPanel;
        public InventoryGridView BackpackGrid => backpackGrid;
        public EquipmentItemView SelectedEquipment { get; private set; }
        public bool SuppressResultPanel { get; set; }
        public bool IsDraggingEquipment => activeEquipmentDrag != null;
        public bool IsDraggingCard
        {
            get
            {
                foreach (CharacterCardView card in allyCards.Values)
                    if (card != null && card.IsDragging) return true;
                return false;
            }
        }
        public bool IsTransitionPlaying => transitions != null && transitions.IsPlaying;
        public bool IsResultPresentationPlaying => transitions != null && transitions.IsResultPlaying;
        public event Action ResultPresentationComplete;
        public CardFormationLayout AllyFormation { get; private set; }
        public CardFormationLayout EnemyFormation { get; private set; }
        public CardFormationSettings PresentationSettings => runtimePresentationSettings != null ? runtimePresentationSettings : cardFormationSettings;
        public bool CanReorderCards => controller != null && controller.CanReorderAllies && !controller.IsWheelSpinning
            && !IsTransitionPlaying;

        public void Initialize(BattleController battleController)
        {
            controller = battleController;
            runController = FindObjectOfType<RunController>(true);
            configured = HasRequiredReferences();
            if (!configured)
            {
                Debug.LogError("BattleView 的 Inspector 引用未绑定完整，请检查卡面、四个行动、信息栏、背包与拖拽层。", this);
                return;
            }
            Font font = GetInterfaceFont();
            ApplyPlaytestLayout();
            EnsureWheelPresentation(font);
            InitializeTransitions(font);
            if (runtimePresentationSettings == null)
            {
                runtimePresentationSettings = cardFormationSettings != null
                    ? Instantiate(cardFormationSettings) : ScriptableObject.CreateInstance<CardFormationSettings>();
                runtimePresentationSettings.name = "Card Formation (Runtime Preview)";
                AllyFormation = allyContainer.GetComponent<CardFormationLayout>();
                if (AllyFormation == null) AllyFormation = allyContainer.gameObject.AddComponent<CardFormationLayout>();
                EnemyFormation = enemyContainer.GetComponent<CardFormationLayout>();
                if (EnemyFormation == null) EnemyFormation = enemyContainer.gameObject.AddComponent<CardFormationLayout>();
                AllyFormation.Configure(runtimePresentationSettings, false);
                EnemyFormation.Configure(runtimePresentationSettings, true);
            }
            foreach (Text text in GetComponentsInChildren<Text>(true)) text.font = font;
            if (EventSystem.current != null) EventSystem.current.pixelDragThreshold = 6;
            infoPanel.Initialize(this);
            backpackGrid.Initialize(this);
            BindActionTooltip(standbyButton, BattleActionKind.Standby);
            BindActionTooltip(rotateButton, BattleActionKind.Rotate);
            BindActionTooltip(flipButton, BattleActionKind.Flip);
            BindActionTooltip(adjustButton, BattleActionKind.Reorganize);
            if (!buttonsBound)
            {
                standbyButton.onClick.AddListener(HandleStandby);
                rotateButton.onClick.AddListener(HandleRotate);
                flipButton.onClick.AddListener(HandleFlip);
                adjustButton.onClick.AddListener(HandleAdjust);
                endTurnButton.onClick.AddListener(HandleEndTurn);
                restartButton.onClick.AddListener(HandleRestart);
                buttonsBound = true;
            }
            Refresh();
        }

        /// <summary>Shared by runtime and the local authoring refresh; serialized references remain valid.</summary>
        public void ApplyPlaytestLayout()
        {
            if (cancelButton != null) cancelButton.gameObject.SetActive(false);
            if (instructionText != null) instructionText.gameObject.SetActive(false);
            if (selectionText != null) selectionText.gameObject.SetActive(false);
            if (logText != null) logText.gameObject.SetActive(false);
            Transform hint = transform.Find("BackpackHint");
            if (hint != null) hint.gameObject.SetActive(false);
            Transform unitName = transform.Find("BookInfo/UnitName");
            if (unitName != null) unitName.gameObject.SetActive(false);
            if (actionPointText != null)
            {
                PlaceMiddleControl(actionPointText.rectTransform, 550f, 170f);
                actionPointText.fontSize = 18;
                actionPointText.color = new Color(1f, .96f, .74f, 1f);
                Outline outline = actionPointText.GetComponent<Outline>();
                if (outline == null) outline = actionPointText.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(.10f, .17f, .17f, .95f);
                outline.effectDistance = new Vector2(1f, -1f);
            }
            if (endTurnButton != null) PlaceMiddleControl((RectTransform)endTurnButton.transform, 730f, 170f);
            BookUiPresentation book = GetComponent<BookUiPresentation>();
            if (book != null) book.Apply(this);
        }

        private static void PlaceMiddleControl(RectTransform rect, float x, float width)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, -290f);
            rect.sizeDelta = new Vector2(width, 28f);
        }

        /// <summary>Also used by the book authoring tool; no Inspector binding is required.</summary>
        public void EnsureWheelPresentation(Font font = null)
        {
            if (wheel == null)
            {
                Transform existing = transform.Find("BattleWheel");
                if (existing == null)
                {
                    var root = new GameObject("BattleWheel", typeof(RectTransform), typeof(BattleWheelView));
                    root.transform.SetParent(transform, false);
                    existing = root.transform;
                }
                wheel = existing.GetComponent<BattleWheelView>();
                if (wheel == null) wheel = existing.gameObject.AddComponent<BattleWheelView>();
            }
            wheel.Initialize(this, controller, font != null ? font : GetInterfaceFont());
            // Keep the new control below the already-authored drag, result, run and pause layers.
            int layer = dragLayer != null ? dragLayer.GetSiblingIndex() : transform.childCount - 1;
            wheel.transform.SetSiblingIndex(layer);
            if (transitions != null) PlaceTransitionLayer();
            RefreshWheelVisibility();
        }

        private void RefreshWheelVisibility()
        {
            if (wheel == null) return;
            bool visible = controller != null && controller.isActiveAndEnabled
                && controller.Phase != BattlePhase.Preparation && controller.Phase != BattlePhase.Victory
                && controller.Phase != BattlePhase.Defeat;
            if (runController != null)
                visible &= !runController.IsAtTitle && runController.Progress != null
                    && runController.Progress.stage == RunStage.Battle
                    && (runController.View == null || !runController.View.MapVisible
                        && !runController.View.RewardsVisible && !runController.View.RecruitmentVisible);
            if (wheel.gameObject.activeSelf != visible) wheel.gameObject.SetActive(visible);
            if (visible) wheel.Refresh();
        }

        private void InitializeTransitions(Font font)
        {
            if (transitions == null)
            {
                var root = new GameObject("BattleTransition", typeof(RectTransform), typeof(BattleTransitionView));
                root.transform.SetParent(transform, false);
                transitions = root.GetComponent<BattleTransitionView>();
            }
            transitions.Initialize(font, () => controller == null || !controller.isActiveAndEnabled || controller.IsSuspended,
                HandleTransitionCompleted);
            PlaceTransitionLayer();
        }

        private void PlaceTransitionLayer()
        {
            transitions.transform.SetAsLastSibling();
            // The save/pause interface stays above the banner, including when it is inactive.
            SaveMenuView menu = GetComponentInChildren<SaveMenuView>(true);
            if (menu == null) return;
            Transform menuRoot = menu.transform;
            while (menuRoot.parent != null && menuRoot.parent != transform) menuRoot = menuRoot.parent;
            if (menuRoot.parent == transform) transitions.transform.SetSiblingIndex(menuRoot.GetSiblingIndex());
        }

        public void BeginTurnPresentation(BattlePhase phase)
        {
            if (!configured || !isActiveAndEnabled ||
                (phase != BattlePhase.PlayerTurn && phase != BattlePhase.EnemyTurn)) return;
            CancelTransitions();
            CancelTransientInteractions();
            PlaceTransitionLayer();
            transitions.PlayTurn(phase, controller.TurnNumber);
            Refresh();
        }

        public void BeginResultPresentation(BattlePhase phase)
        {
            if (!configured || !isActiveAndEnabled ||
                (phase != BattlePhase.Victory && phase != BattlePhase.Defeat)) return;
            CancelTransitions();
            CancelTransientInteractions();
            if (phase == BattlePhase.Victory)
            {
                // Capture before Refresh hides the last defeated enemy. Earlier defeated cards stay hidden.
                foreach (CharacterCardView card in enemyCards.Values)
                    if (card != null && card.gameObject.activeSelf && !card.IsDefeatDissolving) resultCards.Add(card);
                preserveVictoryCards = true;
                enemyFormationWasEnabled = EnemyFormation != null && EnemyFormation.enabled;
                if (EnemyFormation != null) EnemyFormation.enabled = false;
            }
            PlaceTransitionLayer();
            transitions.PlayResult(phase, DissolveResultCards);
            Refresh();
        }

        private void DissolveResultCards(float progress)
        {
            for (int i = 0; i < resultCards.Count; i++)
                if (resultCards[i] != null) resultCards[i].SetDefeatDissolve(progress);
        }

        private void HandleTransitionCompleted(BattlePhase phase)
        {
            bool result = phase == BattlePhase.Victory || phase == BattlePhase.Defeat;
            RestoreResultCards(result);
            Refresh();
            if (result) ResultPresentationComplete?.Invoke();
        }

        public void CancelTransitions()
        {
            if (transitions != null) transitions.Cancel();
            RestoreResultCards(false);
        }

        private void RestoreResultCards(bool hide)
        {
            foreach (CharacterCardView card in resultCards)
            {
                if (card == null) continue;
                card.ResetDefeatDissolve();
                if (hide) card.gameObject.SetActive(false);
            }
            resultCards.Clear();
            if (preserveVictoryCards && EnemyFormation != null) EnemyFormation.enabled = enemyFormationWasEnabled;
            preserveVictoryCards = false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void CompletePresentationForVerification()
        {
            if (transitions != null) transitions.CompleteForVerification();
        }
#endif

        public void Refresh()
        {
            if (!configured || controller == null) return;
            BattlePhase phase = controller.Phase;
            bool finished = phase == BattlePhase.Victory || phase == BattlePhase.Defeat;
            turnText.text = phase == BattlePhase.Preparation ? "战前整备" : $"第 {controller.TurnNumber} 回合 · {GetPhaseName(phase)}";
            actionPointText.text = phase == BattlePhase.Preparation ? "整备中" : $"行动点 {controller.ActionPoints} / {controller.MaxActionPoints}";
            instructionText.text = controller.LastMessage;
            if (selectionText != null) selectionText.text = GetSelectionText();
            string reason;
            standbyButton.interactable = !IsTransitionPlaying && controller.CanBeginAction(BattleActionKind.Standby, out reason);
            rotateButton.interactable = !IsTransitionPlaying && controller.CanBeginAction(BattleActionKind.Rotate, out reason);
            flipButton.interactable = !IsTransitionPlaying && controller.CanBeginAction(BattleActionKind.Flip, out reason);
            adjustButton.interactable = !controller.IsSuspended && !IsTransitionPlaying && (phase == BattlePhase.Reorganizing || controller.CanBeginAction(BattleActionKind.Reorganize, out reason));
            SetButtonText(adjustButton, phase == BattlePhase.Reorganizing ? "退出\n0" : "调整\n1");
            BookUiPresentation book = GetComponent<BookUiPresentation>();
            if (book != null) book.RefreshActionState(phase == BattlePhase.Reorganizing);
            endTurnButton.interactable = !controller.IsSuspended && !IsTransitionPlaying && (phase == BattlePhase.Preparation || phase == BattlePhase.PlayerTurn);
            SetButtonText(endTurnButton, phase == BattlePhase.Preparation ? "开始战斗" : "结束回合");
            resultPanel.SetActive(finished && !SuppressResultPanel && !IsTransitionPlaying);
            restartButton.interactable = finished && !controller.IsSuspended && !IsTransitionPlaying;
            if (finished) resultText.text = phase == BattlePhase.Victory ? "战斗胜利\n敌方已全部倒下" : "战斗失败\n我方已全部倒下";
            RefreshCards(controller.Allies, allyCards, allyContainer, false);
            RefreshCards(controller.Enemies, enemyCards, enemyContainer, true);
            backpackGrid.Bind(controller.Backpack);
            backpackGrid.Refresh();
            infoPanel.Refresh();
            RefreshWheelVisibility();
            if (!controller.CanModifyEquipment && activeEquipmentDrag != null) activeEquipmentDrag.CancelDrag();
        }

        private void RefreshCards(IReadOnlyList<BattleUnitState> units,
            Dictionary<BattleUnitState, CharacterCardView> cards, RectTransform container, bool isEnemy)
        {
            if (isEnemy && preserveVictoryCards)
            {
                foreach (CharacterCardView card in resultCards)
                    if (card != null) card.Refresh(false, false, false, false, 0, 0);
                return;
            }
            // Identity, rather than living-index, owns each view. Reordering never rebinds a dragged card.
            var obsolete = new List<BattleUnitState>();
            foreach (var pair in cards)
                if (!Contains(units, pair.Key)) obsolete.Add(pair.Key);
            foreach (BattleUnitState oldUnit in obsolete)
            {
                cards[oldUnit].ClearBinding();
                cards[oldUnit].gameObject.SetActive(false);
                Destroy(cards[oldUnit].gameObject);
                cards.Remove(oldUnit);
            }
            CardFormationLayout formation = isEnemy ? EnemyFormation : AllyFormation;
            visibleCards.Clear();
            foreach (BattleUnitState unit in units)
            {
                CharacterCardView card;
                bool created = !cards.TryGetValue(unit, out card);
                if (created)
                {
                    card = Instantiate(characterCardPrefab, container, false);
                    card.Initialize(this);
                    card.Bind(unit, isEnemy ? (UnityEngine.Events.UnityAction<BattleUnitState>)HandleEnemyClicked : HandleAllyClicked, GetInterfaceFont());
                    if (isEnemy)
                    {
                        BookTooltipTarget tooltipTarget = card.GetComponent<BookTooltipTarget>();
                        if (tooltipTarget == null) tooltipTarget = card.gameObject.AddComponent<BookTooltipTarget>();
                        tooltipTarget.Bind(infoPanel, unit);
                    }
                    cards.Add(unit, card);
                }
                // Reward saves reconstruct encounter definitions; a settled victory must not
                // bring those monsters back after the disappearance or when loading rewards.
                bool show = unit.IsAlive && (!isEnemy || controller.Phase != BattlePhase.Victory);
                if (!unit.IsAlive && !created && card.gameObject.activeSelf && !card.IsDefeatDissolving)
                    card.BeginDefeatDissolve(() => controller == null || !controller.isActiveAndEnabled || controller.IsSuspended);
                if (card.IsDefeatDissolving)
                {
                    card.Refresh(false, false, false, false, 0, 0);
                    // Retain its visual slot until the disappearance finishes; combat ranks already exclude it.
                    visibleCards.Add(card);
                    continue;
                }
                card.gameObject.SetActive(show);
                if (!show) continue;
                int order = controller.GetLivingOrder(unit);
                visibleCards.Add(card);
                int distance = isEnemy && controller.SelectedAlly != null ? controller.GetDistance(controller.SelectedAlly, unit) : 0;
                bool target = controller.Phase == BattlePhase.SelectingTarget && controller.CanTarget(unit);
                card.Refresh(ReferenceEquals(unit, controller.SelectedAlly), target, !controller.IsSuspended && !IsTransitionPlaying,
                    ReferenceEquals(unit, controller.ActiveEnemy), order, distance);
            }
            formation.SetCards(visibleCards);
        }

        private static bool Contains(IReadOnlyList<BattleUnitState> units, BattleUnitState target)
        {
            for (int i = 0; i < units.Count; i++) if (ReferenceEquals(units[i], target)) return true;
            return false;
        }

        public void CommitCardReorder(BattleUnitState unit, Vector2 screenPoint)
        {
            if (!CanReorderCards || !RectTransformUtility.RectangleContainsScreenPoint(allyContainer, screenPoint, null))
            {
                ShowHint("请在我方队列内松手；原位次已保留。");
                return;
            }
            float firstX = 0f, lastX = 0f;
            bool found = false;
            foreach (BattleUnitState ally in controller.Allies)
            {
                if (!ally.IsAlive) continue;
                float x = AllyFormation.GetCardScreenPosition(allyCards[ally]).x;
                if (!found) { firstX = x; found = true; }
                lastX = x;
            }
            bool increasing = lastX >= firstX;
            int insertion = 0;
            foreach (BattleUnitState ally in controller.Allies)
            {
                if (!ally.IsAlive || ReferenceEquals(ally, unit)) continue;
                float x = AllyFormation.GetCardScreenPosition(allyCards[ally]).x;
                if (increasing ? screenPoint.x > x : screenPoint.x < x) insertion++;
            }
            string error;
            if (!controller.TryMoveAlly(unit, insertion, out error)) ShowHint(error);
        }

        public void SelectEquipment(EquipmentItemView itemView, bool inspect = true)
        {
            SelectedEquipment = itemView;
            if (inspect && itemView != null) infoPanel.InspectItem(itemView.Item);
        }

        private void Update()
        {
            RefreshWheelVisibility();
            if (controller == null || infoPanel == null) return;
            if (SaveMenuView.EscapeHandledThisFrame || controller.IsSuspended ||
                runController != null && (runController.IsAtTitle || runController.IsPaused)) return;
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (CancelActiveDrag()) return;
                if (runController != null && runController.View != null && runController.View.TryCloseTransientDetails()) return;
                foreach (BookTooltipView tooltip in FindObjectsOfType<BookTooltipView>(true))
                {
                    if (!tooltip.IsVisible || !tooltip.gameObject.activeInHierarchy) continue;
                    if (tooltip == infoPanel.Tooltip) infoPanel.CloseTooltip();
                    else tooltip.Close();
                    ClearCardPins();
                    return;
                }
                ClearCardPins();
                if (controller.Phase == BattlePhase.SelectingTarget)
                { controller.CancelSelection(); return; }
                if (runController != null) runController.OpenPauseMenu();
                return;
            }
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !IsDraggingEquipment && !IsDraggingCard
                && !controller.IsWheelSpinning && !IsTransitionPlaying)
            {
                Vector2 position = Mouse.current.position.ReadValue();
                if (IsEmptyBattlefieldPoint(position))
                {
                    ClearCardPins();
                    SelectedEquipment = null;
                    infoPanel.CloseTooltip();
                    controller.CancelSelection();
                }
            }
        }

        private bool CancelActiveDrag()
        {
            bool cancelled = false;
            if (activeEquipmentDrag != null) { activeEquipmentDrag.CancelDrag(); cancelled = true; }
            foreach (CharacterCardView card in allyCards.Values)
            {
                if (!card.IsDragging) continue;
                card.CancelDrag();
                cancelled = true;
            }
            return cancelled;
        }

        public void CancelTransientInteractions()
        {
            CancelActiveDrag();
            ClearCardPins();
            SelectedEquipment = null;
            if (infoPanel != null) infoPanel.CloseTooltip();
            foreach (BookTooltipView tooltip in FindObjectsOfType<BookTooltipView>(true)) tooltip.Close();
            if (runController != null && runController.View != null) runController.View.CloseTransientDetails();
            if (controller != null && controller.Phase == BattlePhase.SelectingTarget) controller.CancelSelection();
        }

        public void ClearCardPins()
        {
            if (AllyFormation != null) AllyFormation.ClearPin();
            if (EnemyFormation != null) EnemyFormation.ClearPin();
        }

        private bool IsEmptyBattlefieldPoint(Vector2 point)
        {
            if (runController != null && (runController.IsAtTitle || runController.IsPaused || runController.View != null
                && (runController.View.MapVisible || runController.View.RewardsVisible || runController.View.RecruitmentVisible))) return false;
            RectTransform canvas = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, point, null, out Vector2 local)) return false;
            if (!canvas.rect.Contains(local)) return false;
            // Empty inventory cells deliberately do not block raycasts, but they are still controls.
            foreach (InventoryGridView grid in GetComponentsInChildren<InventoryGridView>())
                if (grid.TryGetCell(point, null, out _, out _)) return false;
            pointerHits.Clear();
            if (EventSystem.current != null)
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, pointerHits);
            foreach (RaycastResult hit in pointerHits)
                if (hit.gameObject.GetComponentInParent<CharacterCardView>() != null
                    || hit.gameObject.GetComponentInParent<Selectable>() != null
                    || hit.gameObject.GetComponentInParent<InventoryGridView>() != null
                    || hit.gameObject.GetComponentInParent<EquipmentItemView>() != null
                    || hit.gameObject.GetComponentInParent<BookTooltipView>() != null) return false;
            return true;
        }

        public bool BeginEquipmentDrag(EquipmentItemView itemView)
        {
            if (activeEquipmentDrag != null || IsDraggingCard || controller.IsWheelSpinning || !controller.CanModifyEquipment) return false;
            activeEquipmentDrag = itemView;
            SelectedEquipment = itemView;
            infoPanel.ShowCharacterPage();
            return true;
        }

        public void EndEquipmentDrag(EquipmentItemView itemView)
        {
            if (ReferenceEquals(activeEquipmentDrag, itemView)) activeEquipmentDrag = null;
        }

        public void ShowHint(string message)
        {
            if (instructionText != null && !string.IsNullOrEmpty(message)) instructionText.text = message;
        }

        private string GetSelectionText()
        {
            BattleUnitState selected = controller.SelectedAlly;
            if (controller.Phase == BattlePhase.SelectingTarget)
                return controller.PendingTargetRule == EffectTarget.AllySingle ? "选择我方目标 · 取消不耗行动点" : "选择射程内敌人 · 点我方卡取消";
            if (controller.Phase == BattlePhase.Reorganizing) return "整顿中：拖动角色换位 / 拖动装备换装；完成后主动退出";
            if (controller.Phase == BattlePhase.Preparation) return "可自由换位与换装；准备好后点击“开始战斗”";
            if (controller.Phase == BattlePhase.EnemyTurn || controller.Phase == BattlePhase.Resolving)
                return "行动结算中，暂不能操作；仍可点击卡面查看信息。";
            if (selected == null) return "先选角色，再选行动与目标；灰色行动表示当前不可用。";
            var unavailable = new System.Text.StringBuilder();
            var reasons = new Dictionary<string, string>();
            AddActionReason(reasons, BattleActionKind.Standby, "静置");
            AddActionReason(reasons, BattleActionKind.Rotate, "旋转");
            AddActionReason(reasons, BattleActionKind.Flip, "翻面");
            AddActionReason(reasons, BattleActionKind.Reorganize, "调整");
            foreach (var pair in reasons)
            {
                if (unavailable.Length > 0) unavailable.Append("  |  ");
                unavailable.Append(pair.Value + "：" + pair.Key);
            }
            return unavailable.Length > 0 ? unavailable.ToString() : $"已选 {selected.Name} · {selected.CurrentForm.name} · 攻击 {selected.Attack} · 射程 {selected.AttackRange}";
        }

        private void AddActionReason(Dictionary<string, string> reasons, BattleActionKind action, string label)
        {
            string reason;
            if (controller.CanBeginAction(action, out reason)) return;
            reason = reason.TrimEnd('。');
            string existing;
            reasons[reason] = reasons.TryGetValue(reason, out existing) ? existing + "/" + label : label;
        }

        private static string GetPhaseName(BattlePhase phase)
        {
            switch (phase)
            {
                case BattlePhase.PlayerTurn: return "我方回合";
                case BattlePhase.SelectingTarget: return "选择目标";
                case BattlePhase.Resolving: return "结算中";
                case BattlePhase.EnemyTurn: return "敌方回合";
                case BattlePhase.Reorganizing: return "整顿中";
                case BattlePhase.Victory: return "胜利";
                case BattlePhase.Defeat: return "失败";
                default: return "战前整备";
            }
        }

        public static Font GetInterfaceFont()
        {
            if (sharedFont != null) return sharedFont;
            foreach (string fontName in Font.GetOSInstalledFontNames())
                if (fontName == "Microsoft YaHei" || fontName == "微软雅黑")
                {
                    sharedFont = Font.CreateDynamicFontFromOSFont(fontName, 18);
                    break;
                }
            if (sharedFont == null) sharedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return sharedFont;
        }

        private bool HasRequiredReferences()
        {
            return controller != null && characterCardPrefab != null && allyContainer != null && enemyContainer != null
                && turnText != null && instructionText != null && actionPointText != null
                && standbyButton != null && rotateButton != null && flipButton != null && adjustButton != null
                && endTurnButton != null && resultPanel != null && resultText != null && restartButton != null
                && infoPanel != null && backpackGrid != null && dragLayer != null;
        }

        private static void SetButtonText(Button button, string label)
        {
            Text text = button.GetComponentInChildren<Text>(true);
            if (text != null && text.gameObject.activeSelf) text.text = label;
        }

        private void BindActionTooltip(Button button, BattleActionKind action)
        {
            BookTooltipTarget target = button.GetComponent<BookTooltipTarget>();
            if (target == null) target = button.gameObject.AddComponent<BookTooltipTarget>();
            target.BindAction(infoPanel, action);
        }

        private void HandleStandby() { controller.BeginAction(BattleActionKind.Standby); }
        private void HandleRotate() { controller.BeginAction(BattleActionKind.Rotate); }
        private void HandleFlip() { controller.BeginAction(BattleActionKind.Flip); }
        private void HandleAdjust()
        {
            if (controller.Phase == BattlePhase.Reorganizing) controller.ExitReorganization();
            else controller.BeginAction(BattleActionKind.Reorganize);
        }
        private void HandleEndTurn()
        {
            if (controller.Phase == BattlePhase.Preparation) controller.StartBattle();
            else controller.EndPlayerTurn();
        }
        private void HandleRestart()
        {
            ClearCardPins();
            if (activeEquipmentDrag != null) activeEquipmentDrag.CancelDrag();
            SelectedEquipment = null;
            controller.RestartBattle();
        }
        private void HandleAllyClicked(BattleUnitState unit)
        {
            if (controller.IsSuspended || IsTransitionPlaying) return;
            if (controller.Phase == BattlePhase.SelectingTarget)
            {
                if (controller.PendingTargetRule == EffectTarget.AllySingle && controller.CanTarget(unit)) controller.SelectTarget(unit);
                else controller.CancelSelection();
                // Choosing a recipient does not switch the character that owns the action buttons.
                if (controller.SelectedAlly != null) infoPanel.InspectUnit(controller.SelectedAlly);
                return;
            }
            controller.SelectAlly(unit);
            infoPanel.InspectUnit(unit);
        }
        private void HandleEnemyClicked(BattleUnitState unit)
        {
            if (controller.IsSuspended || IsTransitionPlaying) return;
            infoPanel.InspectUnit(unit);
            if (controller.Phase == BattlePhase.SelectingTarget) controller.SelectTarget(unit);
        }

        private void OnDisable() { CancelTransitions(); }

        private void OnDestroy()
        {
            CancelTransitions();
            if (runtimePresentationSettings != null) Destroy(runtimePresentationSettings);
            if (!buttonsBound) return;
            standbyButton.onClick.RemoveListener(HandleStandby);
            rotateButton.onClick.RemoveListener(HandleRotate);
            flipButton.onClick.RemoveListener(HandleFlip);
            adjustButton.onClick.RemoveListener(HandleAdjust);
            endTurnButton.onClick.RemoveListener(HandleEndTurn);
            restartButton.onClick.RemoveListener(HandleRestart);
        }
    }
}
