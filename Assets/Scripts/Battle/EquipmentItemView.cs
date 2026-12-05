using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Click previews; dragging uses a non-interactive ghost and an atomic controller transfer.</summary>
    public sealed class EquipmentItemView : MonoBehaviour, IPointerClickHandler, IInitializePotentialDragHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler, ICanvasRaycastFilter
    {
        private InventoryGridView source;
        private EquipmentInstance item;
        private Image background;
        private Image icon;
        private Text label;
        private Image selectionFrame;
        private RectTransform ghost;
        private Image ghostIcon;
        private Text ghostLabel;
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
        private Vector2 grabPoint;
        private int cellX;
        private int cellY;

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
            // The equipment is a transparent cutout; the grid supplies the only paper/background.
            background.color = Color.clear;
            selectionFrame = BattleUiFactory.Image("SelectionFrame", transform, new Color(0.50f, 0.26f, 0.06f, 0.9f));
            selectionFrame.enabled = false;
            sourceGroup = gameObject.AddComponent<CanvasGroup>();
        }

        public void Refresh(int x, int y)
        {
            cellX = x;
            cellY = y;
            source.LayoutCellGraphic(background, x, y);
            background.color = Color.clear;
            RefreshAppearance(icon, label, item.Definition);
            source.LayoutEquipmentGraphic(icon, x, y);
            source.LayoutCellGraphic(label, x, y, 9f);
            selectionFrame.sprite = source.CellSprite != null ? source.CellSprite
                : source.View.BackpackGrid != null ? source.View.BackpackGrid.CellSprite : null;
            source.LayoutCellGraphic(selectionFrame, x, y, 3f);
            selectionFrame.enabled = selectionFrame.sprite != null && ReferenceEquals(source.View.SelectedEquipment, this);
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            return source != null && source.TryGetCell(screenPoint, eventCamera, out int x, out int y)
                && x == cellX && y == cellY;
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
            // Store a point on the picture, so fitting it into a differently shaped slot keeps that point under the cursor.
            source.TryGetGrabPoint(eventData.pressPosition, eventData.pressEventCamera, icon, cellX, cellY, out grabPoint);
            sourceGroup.alpha = 0.35f;
            Image ghostImage = BattleUiFactory.Image("EquipmentDragGhost", source.View.DragLayer, Color.clear);
            ghost = ghostImage.rectTransform;
            ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f);
            ghost.pivot = new Vector2(0f, 1f);
            CanvasGroup group = ghost.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0.85f;
            ghostIcon = BattleUiFactory.Image("Icon", ghost, Color.white);
            ghostLabel = BattleUiFactory.Text("Label", ghost, BattleView.GetInterfaceFont(), 13);
            ghostLabel.color = new Color(0.23f, 0.16f, 0.12f, 1f);
            RefreshAppearance(ghostIcon, ghostLabel, item.Definition);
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
            InventoryGridView shape = hoveredGrid != null ? hoveredGrid : source;
            int shapeX = hoveredGrid != null ? hoveredX : cellX;
            int shapeY = hoveredGrid != null ? hoveredY : cellY;
            grabOffset = shape.LayoutDragGhost(ghost, ghostIcon, ghostLabel, shapeX, shapeY, grabPoint);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(source.View.DragLayer,
                pointerPosition, pointerCamera, out Vector2 local)) ghost.localPosition = local - grabOffset;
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
            ghostIcon = null;
            ghostLabel = null;
            if (sourceGroup != null) sourceGroup.alpha = 1f;
            if (source != null && source.View != null)
            {
                InventoryGridView.ClearPreviews(source.View);
                source.View.EndEquipmentDrag(this);
            }
            dragging = false;
            hoveredGrid = null;
        }

        private void Update()
        {
            if (source == null || item == null) return;
            if (selectionFrame != null)
                selectionFrame.enabled = selectionFrame.sprite != null && ReferenceEquals(source.View.SelectedEquipment, this);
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

        private void OnDisable() { if (source != null && source.View != null && source.View.InfoPanel != null) source.View.InfoPanel.HidePreview(this); CancelDrag(); }
        private void OnDestroy() { CancelDrag(); }
    }
}
