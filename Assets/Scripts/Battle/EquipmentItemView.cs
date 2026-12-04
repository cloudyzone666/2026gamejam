using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Click previews; dragging uses a non-interactive ghost and an atomic controller transfer.</summary>
    public sealed class EquipmentItemView : MonoBehaviour, IPointerClickHandler, IInitializePotentialDragHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private InventoryGridView source;
        private EquipmentInstance item;
        private Image background;
        private Image icon;
        private Text label;
        private Outline outline;
        private RectTransform ghost;
        private CanvasGroup sourceGroup;
        private bool dragging;
        private float suppressClickUntil;
        private Vector2 pointerPosition;
        private Camera pointerCamera;
        private InventoryGridView hoveredGrid;
        private int hoveredX;
        private int hoveredY;
        private bool validPlacement;
        private string placementError;
        private Vector2 grabOffset;

        public EquipmentInstance Item => item;
        public InventoryGridView Source => source;
        public bool IsDragging => dragging;

        public void Initialize(InventoryGridView grid, EquipmentInstance equipment, Image image)
        {
            source = grid;
            item = equipment;
            background = image;
            icon = BattleUiFactory.Image("Icon", transform, Color.white);
            label = BattleUiFactory.Text("Label", transform, BattleView.GetInterfaceFont(), 14);
            label.color = new Color(0.23f, 0.16f, 0.12f, 1f);
            RefreshAppearance(icon, label, item.Definition);
            outline = gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.46f, 0.22f, 0.12f, 1f);
            outline.effectDistance = new Vector2(2f, -2f);
            outline.enabled = false;
            sourceGroup = gameObject.AddComponent<CanvasGroup>();
        }

        public void Refresh(int x, int y)
        {
            RectTransform rect = (RectTransform)transform;
            rect.anchoredPosition = new Vector2(x * source.CellStep.x, -y * source.CellStep.y);
            rect.sizeDelta = source.PlacementSize(item, item.Rotated);
            background.color = PaperColor(item.Definition.kind);
            RefreshAppearance(icon, label, item.Definition);
            outline.enabled = ReferenceEquals(source.View.SelectedEquipment, this);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (dragging || Time.unscaledTime < suppressClickUntil || eventData.button != PointerEventData.InputButton.Left) return;
            source.View.SelectEquipment(this, false);
            if (eventData.clickCount == 2)
            {
                string error;
                BattleUnitState recipient = source.View.InfoPanel.InspectedAlly;
                if (!source.View.Controller.TryAutoMoveEquipment(item, source.Grid, recipient, out error))
                    source.View.ShowHint(error);
            }
            else
            {
                source.View.InfoPanel.InspectItem(item);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!dragging && source != null && source.View != null)
                source.View.InfoPanel.PreviewItem(item, this, eventData.position);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (source != null && source.View != null && source.View.InfoPanel != null) source.View.InfoPanel.HidePreview(this);
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) { eventData.useDragThreshold = true; }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || source == null || item == null
                || !source.View.Controller.CanModifyEquipment || !source.View.BeginEquipmentDrag(this)) return;
            dragging = true;
            Vector2 pressLocal;
            RectTransform ownRect = (RectTransform)transform;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(ownRect, eventData.pressPosition,
                eventData.pressEventCamera, out pressLocal);
            grabOffset = new Vector2(pressLocal.x - ownRect.rect.xMin, ownRect.rect.yMax - pressLocal.y);
            sourceGroup.alpha = 0.35f;
            Image ghostImage = BattleUiFactory.Image("EquipmentDragGhost", source.View.DragLayer, PaperColor(item.Definition.kind));
            ghost = ghostImage.rectTransform;
            ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f);
            ghost.pivot = new Vector2(0f, 1f);
            CanvasGroup group = ghost.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0.85f;
            Image ghostIcon = BattleUiFactory.Image("Icon", ghost, Color.white);
            Text ghostLabel = BattleUiFactory.Text("Label", ghost, BattleView.GetInterfaceFont(), 13);
            ghostLabel.color = new Color(0.23f, 0.16f, 0.12f, 1f);
            RefreshAppearance(ghostIcon, ghostLabel, item.Definition);
            UpdateGhostSize();
            source.View.ShowHint("每件装备占一格；拖动到绿框落位，红框不可放。");
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            pointerPosition = eventData.position;
            pointerCamera = eventData.pressEventCamera;
            UpdateDragPreview();
        }

        private void UpdateDragPreview()
        {
            if (!dragging || ghost == null) return;
            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(source.View.DragLayer,
                pointerPosition, pointerCamera, out local)) ghost.localPosition = local + new Vector2(-grabOffset.x, grabOffset.y);
            InventoryGridView.ClearPreviews(source.View);
            hoveredGrid = InventoryGridView.FindGrid(source.View, pointerPosition, pointerCamera, out hoveredX, out hoveredY);
            validPlacement = false;
            placementError = "未放入目标网格，物品保留原位。";
            if (hoveredGrid != null)
            {
                if (hoveredGrid.IsEquipmentSlot) hoveredX = hoveredY = 0;
                validPlacement = source.View.Controller.CanModifyEquipment
                    && InventoryGridState.CanTransfer(source.Grid, hoveredGrid.Grid, item, hoveredX, hoveredY, false, out placementError);
                if (hoveredGrid.Grid.Owner != null && !hoveredGrid.Grid.Owner.IsAlive)
                {
                    validPlacement = false;
                    placementError = "倒下的角色不能换装。";
                }
                hoveredGrid.ShowPreview(item, hoveredX, hoveredY, false, validPlacement);
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!dragging) return;
            pointerPosition = eventData.position;
            UpdateDragPreview();
            InventoryGridView destination = hoveredGrid;
            int x = hoveredX, y = hoveredY;
            bool valid = validPlacement;
            string error = placementError;
            InventoryGridState originalGrid = source.Grid;
            EquipmentInstance movingItem = item;
            BattleView view = source.View;
            CancelDrag();
            suppressClickUntil = Time.unscaledTime + 0.15f;
            if (destination == null || !valid) { view.ShowHint(error); return; }
            if (!view.Controller.TryMoveEquipment(movingItem, originalGrid, destination.Grid, x, y, false, out error))
                view.ShowHint(error);
        }

        public void CancelDrag()
        {
            if (ghost != null) Destroy(ghost.gameObject);
            ghost = null;
            if (sourceGroup != null) sourceGroup.alpha = 1f;
            if (source != null && source.View != null)
            {
                InventoryGridView.ClearPreviews(source.View);
                source.View.EndEquipmentDrag(this);
            }
            dragging = false;
            hoveredGrid = null;
        }

        private void UpdateGhostSize()
        {
            if (ghost != null)
            {
                InventoryGridView bag = source.View.BackpackGrid;
                ghost.sizeDelta = bag != null ? bag.PlacementSize(item, false) : source.PlacementSize(item, false);
                grabOffset.x = Mathf.Clamp(grabOffset.x, 0f, ghost.sizeDelta.x - 1f);
                grabOffset.y = Mathf.Clamp(grabOffset.y, 0f, ghost.sizeDelta.y - 1f);
            }
        }

        private void Update()
        {
            if (source == null || item == null) return;
            if (outline != null) outline.enabled = ReferenceEquals(source.View.SelectedEquipment, this);
        }

        private static void RefreshAppearance(Image iconImage, Text nameLabel, EquipmentDefinition definition)
        {
            bool hasIcon = definition.icon != null;
            iconImage.sprite = definition.icon;
            iconImage.enabled = hasIcon;
            iconImage.type = Image.Type.Simple;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            RectTransform iconRect = iconImage.rectTransform;
            BattleUiFactory.Stretch(iconRect, 6f);

            nameLabel.text = "?";
            nameLabel.enabled = !hasIcon;
            nameLabel.raycastTarget = false;
            nameLabel.resizeTextForBestFit = false;
            nameLabel.fontSize = 20;
            nameLabel.alignment = TextAnchor.MiddleCenter;
            BattleUiFactory.Stretch(nameLabel.rectTransform, 6f);
        }

        private static Color PaperColor(EquipmentSlotKind kind)
        {
            switch (kind)
            {
                case EquipmentSlotKind.Handheld: return new Color(0.69f, 0.76f, 0.69f, 0.96f);
                case EquipmentSlotKind.Worn: return new Color(0.74f, 0.68f, 0.53f, 0.96f);
                default: return new Color(0.82f, 0.68f, 0.42f, 0.96f);
            }
        }

        private void OnDisable() { if (source != null && source.View != null && source.View.InfoPanel != null) source.View.InfoPanel.HidePreview(this); CancelDrag(); }
        private void OnDestroy() { CancelDrag(); }
    }
}
