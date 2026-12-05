using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Draws one contiguous grid. This view never changes occupied cells itself.</summary>
    public sealed class InventoryGridView : MonoBehaviour
    {
        public const float CellSize = 40f;
        public const float Gap = 5f;
        [SerializeField] private Vector2 cellSize = new Vector2(CellSize, CellSize);
        [SerializeField] private Vector2 cellGap = new Vector2(Gap, Gap);
        [SerializeField] private Color cellColor = Color.clear;
        [SerializeField] private Color lineColor = Color.clear;
        [SerializeField] private Sprite cellSprite;
        [SerializeField] private Sprite frameSprite;
        [SerializeField] private bool projectToBookPage;
        [SerializeField] private Vector2 pageTopLeft;
        [SerializeField] private Vector2 pageTopRight;
        [SerializeField] private Vector2 pageBottomLeft;
        [SerializeField] private Vector2 pageBottomRight;
        private static readonly List<InventoryGridView> registered = new List<InventoryGridView>();
        private readonly Dictionary<EquipmentInstance, EquipmentItemView> items = new Dictionary<EquipmentInstance, EquipmentItemView>();
        private readonly List<Image> cells = new List<Image>();
        private BattleView view;
        private InventoryGridState grid;
        private Image placementPreview;
        private Image pageFrame;
        private int drawnWidth = -1;
        private int drawnHeight = -1;

        public InventoryGridState Grid => grid;
        public BattleView View => view;
        public RectTransform Rect => (RectTransform)transform;
        public Vector2 CellStep => cellSize + cellGap;
        public bool IsEquipmentSlot => grid != null && grid.Owner != null;
        public bool HasBookProjection => projectToBookPage;

        /// <summary>Corners are in this grid RectTransform's local coordinates (+y points up).</summary>
        public void ConfigureBookPresentation(Sprite cell, Sprite frame, Vector2 topLeft, Vector2 topRight,
            Vector2 bottomLeft, Vector2 bottomRight)
        {
            cellSprite = cell;
            frameSprite = frame;
            pageTopLeft = topLeft;
            pageTopRight = topRight;
            pageBottomLeft = bottomLeft;
            pageBottomRight = bottomRight;
            projectToBookPage = true;
            drawnWidth = drawnHeight = -1;
            Refresh();
        }

        public void Initialize(BattleView battleView) { view = battleView; }

        public void Bind(InventoryGridState state)
        {
            if (ReferenceEquals(grid, state)) return;
            foreach (EquipmentItemView item in items.Values)
            {
                item.CancelDrag();
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
            }
            items.Clear();
            grid = state;
            drawnWidth = -1;
            drawnHeight = -1;
            HidePreview();
        }

        public void Refresh()
        {
            if (view == null) return;
            int width = grid == null ? 0 : grid.Width;
            int height = grid == null ? 0 : grid.Height;
            if (drawnWidth != width || drawnHeight != height) RebuildCells(width, height);
            if (grid == null) { RefreshFrame(); return; }
            var removed = new List<EquipmentInstance>();
            foreach (var pair in items)
                if (grid.Find(pair.Key) == null) removed.Add(pair.Key);
            foreach (EquipmentInstance item in removed)
            {
                EquipmentItemView oldView = items[item];
                // A transfer calls Refresh synchronously from the controller after drag release.
                oldView.CancelDrag();
                oldView.gameObject.SetActive(false);
                Destroy(oldView.gameObject);
                items.Remove(item);
            }
            foreach (InventoryPlacement placement in grid.Placements)
            {
                EquipmentItemView itemView;
                if (!items.TryGetValue(placement.Item, out itemView))
                {
                    RectTransform rect = BattleUiFactory.Rect(placement.Item.Definition.displayName, transform);
                    Image image = rect.gameObject.AddComponent<Image>();
                    image.raycastTarget = true;
                    itemView = rect.gameObject.AddComponent<EquipmentItemView>();
                    itemView.Initialize(this, placement.Item, image);
                    items.Add(placement.Item, itemView);
                }
                itemView.Refresh(placement.X, placement.Y);
            }
            RefreshFrame();
            if (placementPreview != null) placementPreview.transform.SetAsLastSibling();
        }

        private void RebuildCells(int width, int height)
        {
            foreach (Image cell in cells) if (cell != null) Destroy(cell.gameObject);
            cells.Clear();
            drawnWidth = width;
            drawnHeight = height;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    Image cell = BattleUiFactory.Image($"Cell_{x}_{y}", transform, cellSprite != null ? Color.white : cellColor);
                    cell.sprite = cellSprite;
                    cell.type = Image.Type.Simple;
                    LayoutCellGraphic(cell, x, y, cellSprite != null ? 4f : 0f);
                    if (cellSprite == null && lineColor.a > 0f)
                    {
                        const float thickness = 1.25f;
                        AddCellEdge(cell.transform, "Top", Vector2.zero, new Vector2(cellSize.x, thickness));
                        AddCellEdge(cell.transform, "Bottom", new Vector2(0f, -cellSize.y + thickness), new Vector2(cellSize.x, thickness));
                        AddCellEdge(cell.transform, "Left", Vector2.zero, new Vector2(thickness, cellSize.y));
                        AddCellEdge(cell.transform, "Right", new Vector2(cellSize.x - thickness, 0f), new Vector2(thickness, cellSize.y));
                    }
                    cell.transform.SetAsFirstSibling();
                    cells.Add(cell);
                }
        }

        private void AddCellEdge(Transform parent, string name, Vector2 position, Vector2 size)
        {
            // Outline duplicates the entire quad and fills transparent cells. Thin images keep the paper visible.
            Image edge = BattleUiFactory.Image(name, parent, lineColor);
            edge.rectTransform.anchoredPosition = position;
            edge.rectTransform.sizeDelta = size;
        }

        public Vector2 ItemSize(int width, int height)
        {
            return cellSize;
        }

        public Vector2 PlacementSize(EquipmentInstance item, bool rotated)
        {
            return cellSize;
        }

        private Vector2 LogicalSize => new Vector2(Mathf.Max(0f, drawnWidth * CellStep.x - cellGap.x),
            Mathf.Max(0f, drawnHeight * CellStep.y - cellGap.y));

        /// <summary>Converts unprojected grid pixels (origin top-left, +y down) into grid-local coordinates.</summary>
        public Vector2 GridToLocal(Vector2 point)
        {
            Vector2 size = LogicalSize;
            if (!projectToBookPage || size.x <= 0f || size.y <= 0f)
                return new Vector2(Rect.rect.xMin + point.x, Rect.rect.yMax - point.y);
            return BookPageMeshEffect.Project(pageTopLeft, pageTopRight, pageBottomLeft, pageBottomRight,
                point.x / size.x, point.y / size.y);
        }

        public Vector2 CellScreenCenter(int x, int y, Camera camera = null)
        {
            Vector2 point = GridToLocal(new Vector2(x * CellStep.x + cellSize.x * 0.5f,
                y * CellStep.y + cellSize.y * 0.5f));
            return RectTransformUtility.WorldToScreenPoint(camera, Rect.TransformPoint(point));
        }

        public Vector2 CellDisplaySize(int x, int y)
        {
            GetCellBounds(x, y, out Vector2 minimum, out Vector2 maximum);
            return maximum - minimum;
        }

        private void GetCellBounds(int x, int y, out Vector2 minimum, out Vector2 maximum)
        {
            Vector2 tl = GridToLocal(new Vector2(x * CellStep.x, y * CellStep.y));
            Vector2 tr = GridToLocal(new Vector2(x * CellStep.x + cellSize.x, y * CellStep.y));
            Vector2 bl = GridToLocal(new Vector2(x * CellStep.x, y * CellStep.y + cellSize.y));
            Vector2 br = GridToLocal(new Vector2(x * CellStep.x + cellSize.x, y * CellStep.y + cellSize.y));
            minimum = Vector2.Min(Vector2.Min(tl, tr), Vector2.Min(bl, br));
            maximum = Vector2.Max(Vector2.Max(tl, tr), Vector2.Max(bl, br));
        }

        internal void LayoutCellGraphic(Graphic graphic, int x, int y, float inset = 0f)
        {
            LayoutGraphic(graphic, CellLogicalRect(x, y, inset));
        }

        internal void LayoutEquipmentGraphic(Graphic graphic, int x, int y)
        {
            LayoutGraphic(graphic, EquipmentLogicalRect(graphic, x, y));
        }

        private Rect CellLogicalRect(int x, int y, float inset)
        {
            return new Rect(x * CellStep.x + inset, y * CellStep.y + inset,
                Mathf.Max(1f, cellSize.x - inset * 2f), Mathf.Max(1f, cellSize.y - inset * 2f));
        }

        private Rect EquipmentLogicalRect(Graphic graphic, int x, int y)
        {
            // The shallow painted equipment sockets need less padding than the tall backpack cells.
            Rect logical = CellLogicalRect(x, y, IsEquipmentSlot ? 2f : 9f);
            Image image = graphic as Image;
            if (image == null || image.sprite == null) return logical;
            // Fit on the flat paper first. Image.preserveAspect would fit to the projected bounding box instead.
            image.preserveAspect = false;
            Rect sprite = image.sprite.rect;
            float scale = Mathf.Min(logical.width / sprite.width, logical.height / sprite.height);
            Vector2 size = new Vector2(sprite.width, sprite.height) * scale;
            return new Rect(logical.center - size * 0.5f, size);
        }

        private void LayoutGraphic(Graphic graphic, Rect logical)
        {
            RectTransform target = graphic.rectTransform;
            RectTransform parent = (RectTransform)target.parent;
            Vector2 tl = parent.InverseTransformPoint(Rect.TransformPoint(GridToLocal(new Vector2(logical.xMin, logical.yMin))));
            Vector2 tr = parent.InverseTransformPoint(Rect.TransformPoint(GridToLocal(new Vector2(logical.xMax, logical.yMin))));
            Vector2 bl = parent.InverseTransformPoint(Rect.TransformPoint(GridToLocal(new Vector2(logical.xMin, logical.yMax))));
            Vector2 br = parent.InverseTransformPoint(Rect.TransformPoint(GridToLocal(new Vector2(logical.xMax, logical.yMax))));
            Vector2 minimum = Vector2.Min(Vector2.Min(tl, tr), Vector2.Min(bl, br));
            Vector2 maximum = Vector2.Max(Vector2.Max(tl, tr), Vector2.Max(bl, br));
            target.anchorMin = target.anchorMax = new Vector2(0f, 1f);
            target.pivot = new Vector2(0f, 1f);
            target.localRotation = Quaternion.identity;
            target.localScale = Vector3.one;
            target.anchoredPosition = new Vector2(minimum.x - parent.rect.xMin, maximum.y - parent.rect.yMax);
            target.sizeDelta = maximum - minimum;
            Vector2 origin = new Vector2(minimum.x, maximum.y);
            BookPageMeshEffect effect = graphic.GetComponent<BookPageMeshEffect>();
            if (effect == null) effect = graphic.gameObject.AddComponent<BookPageMeshEffect>();
            effect.SetCorners(tl - origin, tr - origin, bl - origin, br - origin);
        }

        internal Sprite CellSprite => cellSprite;

        internal bool TryGetGrabPoint(Vector2 screenPoint, Camera camera, Graphic icon, int x, int y,
            out Vector2 normalized)
        {
            normalized = new Vector2(0.5f, 0.5f);
            if (!TryScreenToLogical(screenPoint, camera, out Vector2 logical)) return false;
            Rect picture = EquipmentLogicalRect(icon, x, y);
            // Coordinates may lie outside the picture when the player grabs an empty part of the cell.
            normalized = new Vector2((logical.x - picture.xMin) / picture.width,
                (logical.y - picture.yMin) / picture.height);
            return true;
        }

        internal Vector2 LayoutDragGhost(RectTransform ghost, Graphic icon, Graphic label, int x, int y,
            Vector2 grabPoint)
        {
            RectTransform parent = (RectTransform)ghost.parent;
            Vector2 tl = PointIn(parent, x * CellStep.x, y * CellStep.y);
            Vector2 tr = PointIn(parent, x * CellStep.x + cellSize.x, y * CellStep.y);
            Vector2 bl = PointIn(parent, x * CellStep.x, y * CellStep.y + cellSize.y);
            Vector2 br = PointIn(parent, x * CellStep.x + cellSize.x, y * CellStep.y + cellSize.y);
            Vector2 minimum = Vector2.Min(Vector2.Min(tl, tr), Vector2.Min(bl, br));
            Vector2 maximum = Vector2.Max(Vector2.Max(tl, tr), Vector2.Max(bl, br));
            Vector2 origin = new Vector2(minimum.x, maximum.y);
            ghost.sizeDelta = maximum - minimum;
            Rect picture = EquipmentLogicalRect(icon, x, y);
            Vector2 innerTl = PointIn(parent, picture.xMin, picture.yMin) - origin;
            Vector2 innerTr = PointIn(parent, picture.xMax, picture.yMin) - origin;
            Vector2 innerBl = PointIn(parent, picture.xMin, picture.yMax) - origin;
            Vector2 innerBr = PointIn(parent, picture.xMax, picture.yMax) - origin;
            LayoutGhostGraphic(icon, innerTl, innerTr, innerBl, innerBr);
            LayoutGhostGraphic(label, innerTl, innerTr, innerBl, innerBr);
            return BookPageMeshEffect.Project(innerTl, innerTr, innerBl, innerBr, grabPoint.x, grabPoint.y);
        }

        private Vector2 PointIn(RectTransform coordinateSpace, float x, float y)
        {
            return coordinateSpace.InverseTransformPoint(Rect.TransformPoint(GridToLocal(new Vector2(x, y))));
        }

        private static void LayoutGhostGraphic(Graphic graphic, Vector2 tl, Vector2 tr, Vector2 bl, Vector2 br)
        {
            Vector2 minimum = Vector2.Min(Vector2.Min(tl, tr), Vector2.Min(bl, br));
            Vector2 maximum = Vector2.Max(Vector2.Max(tl, tr), Vector2.Max(bl, br));
            RectTransform rect = graphic.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(minimum.x, maximum.y);
            rect.sizeDelta = maximum - minimum;
            Vector2 origin = new Vector2(minimum.x, maximum.y);
            BookPageMeshEffect effect = graphic.GetComponent<BookPageMeshEffect>();
            if (effect == null) effect = graphic.gameObject.AddComponent<BookPageMeshEffect>();
            effect.SetCorners(tl - origin, tr - origin, bl - origin, br - origin);
        }

        private void RefreshFrame()
        {
            if (frameSprite == null || grid == null)
            {
                if (pageFrame != null) pageFrame.gameObject.SetActive(false);
                return;
            }
            if (pageFrame == null) pageFrame = BattleUiFactory.Image("BookGridFrame", transform, Color.white);
            pageFrame.gameObject.SetActive(true);
            pageFrame.sprite = frameSprite;
            const float padding = 8f;
            Vector2 size = LogicalSize;
            LayoutGraphic(pageFrame, new Rect(-padding, -padding, size.x + padding * 2f, size.y + padding * 2f));
            pageFrame.transform.SetAsFirstSibling();
        }

        public bool TryGetCell(Vector2 screenPoint, Camera camera, out int x, out int y)
        {
            x = y = -1;
            if (grid == null || !gameObject.activeInHierarchy) return false;
            if (!TryScreenToLogical(screenPoint, camera, out Vector2 logical)) return false;
            Vector2 size = LogicalSize;
            x = Mathf.FloorToInt(logical.x / CellStep.x);
            y = Mathf.FloorToInt(logical.y / CellStep.y);
            return logical.x >= 0f && logical.y >= 0f && logical.x < size.x && logical.y < size.y
                && x >= 0 && y >= 0 && x < grid.Width && y < grid.Height;
        }

        private bool TryScreenToLogical(Vector2 screenPoint, Camera camera, out Vector2 logical)
        {
            logical = Vector2.zero;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Rect, screenPoint, camera, out Vector2 local)) return false;
            if (projectToBookPage)
            {
                if (!BookPageMeshEffect.TryUnproject(pageTopLeft, pageTopRight, pageBottomLeft,
                    pageBottomRight, local, out Vector2 uv)) return false;
                logical = Vector2.Scale(uv, LogicalSize);
            }
            else
            {
                logical = new Vector2(local.x - Rect.rect.xMin, Rect.rect.yMax - local.y);
            }
            return true;
        }

        public void ShowPreview(EquipmentInstance item, int x, int y, bool rotated, bool valid)
        {
            if (placementPreview == null)
                placementPreview = BattleUiFactory.Image("PlacementPreview", transform, Color.white);
            placementPreview.gameObject.SetActive(true);
            LayoutCellGraphic(placementPreview, x, y, 4f);
            placementPreview.color = valid ? new Color(0.20f, 0.80f, 0.43f, 0.48f) : new Color(0.92f, 0.23f, 0.25f, 0.48f);
            placementPreview.transform.SetAsLastSibling();
        }

        public void HidePreview()
        {
            if (placementPreview != null) placementPreview.gameObject.SetActive(false);
        }

        public static InventoryGridView FindGrid(BattleView battleView, Vector2 screenPoint, Camera camera, out int x, out int y)
        {
            x = y = -1;
            foreach (InventoryGridView candidate in registered)
                if (candidate != null && ReferenceEquals(candidate.view, battleView) && candidate.TryGetCell(screenPoint, camera, out x, out y))
                    return candidate;
            return null;
        }

        public static void ClearPreviews(BattleView battleView)
        {
            foreach (InventoryGridView candidate in registered)
                if (candidate != null && ReferenceEquals(candidate.view, battleView)) candidate.HidePreview();
        }

        private void OnEnable() { if (!registered.Contains(this)) registered.Add(this); }
        private void OnDisable() { registered.Remove(this); HidePreview(); }
        private void OnDestroy() { registered.Remove(this); }
    }
}
