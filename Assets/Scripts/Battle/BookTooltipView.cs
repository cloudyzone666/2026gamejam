using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CardCards.Battle
{
    public interface IBookTooltipAnchor
    {
        RectTransform TooltipAnchor { get; }
    }

    /// <summary>Nonblocking inspection. Hover is temporary; click pins until an outside click or Escape.</summary>
    public sealed class BookTooltipView : MonoBehaviour
    {
        [SerializeField] private RectTransform panel;
        [SerializeField] private Text titleText;
        [SerializeField] private Text bodyText;

        private Object source;
        private bool pinned;
        private int openedFrame;
        private Vector2 lastPosition;
        private RectTransform avoidedRect;
        private CardPresentation avoidedPresentation;
        private readonly Vector3[] corners = new Vector3[4];
        private readonly List<Graphic> avoidedGraphics = new List<Graphic>(32);

        private const float ScreenMargin = 8f;
        private const float CardGap = 16f;

        public bool IsVisible => panel != null && panel.gameObject.activeSelf;
        public bool IsPinned => IsVisible && pinned;
        public Object Source => source;
        public string Title => titleText == null ? "" : titleText.text;
        public bool IsAvoidingSource => IsVisible && avoidedRect != null;

        public void Initialize()
        {
            if (panel == null) return;
            foreach (Graphic graphic in panel.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            CanvasGroup group = panel.GetComponent<CanvasGroup>();
            if (group == null) group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            Close();
        }

        public void Show(string title, string body, Object owner, Vector2 position, bool pin, RectTransform avoidRect = null)
        {
            if (panel == null || titleText == null || bodyText == null) return;
            source = owner;
            avoidedRect = avoidRect != null ? avoidRect : (owner as IBookTooltipAnchor)?.TooltipAnchor;
            avoidedPresentation = avoidedRect == null ? null : avoidedRect.GetComponent<CardPresentation>();
            avoidedGraphics.Clear();
            if (avoidedPresentation != null) avoidedRect.GetComponentsInChildren(true, avoidedGraphics);
            pinned = pin;
            openedFrame = Time.frameCount;
            panel.gameObject.SetActive(true);
            // The tooltip container shares the Canvas with the run HUD and its panels.
            transform.SetAsLastSibling();
            panel.SetAsLastSibling();
            lastPosition = position;
            RefreshContent(title, body);
        }

        public void RefreshContent(string title, string body)
        {
            if (panel == null || titleText == null || bodyText == null) return;
            titleText.text = title;
            bodyText.text = body;
            RectTransform parent = panel.parent as RectTransform;
            float availableHeight = parent == null ? 430f : Mathf.Max(120f, parent.rect.height - ScreenMargin * 2f);
            float height = Mathf.Clamp(bodyText.preferredHeight + 56f, 120f, availableHeight);
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            Position(lastPosition);
        }

        public void HidePreview(Object owner)
        {
            if (!pinned && ReferenceEquals(source, owner)) Close();
        }

        public void Close()
        {
            if (panel != null) panel.gameObject.SetActive(false);
            source = null;
            pinned = false;
            avoidedRect = null;
            avoidedPresentation = null;
            avoidedGraphics.Clear();
        }

        private void Update()
        {
            if (!IsVisible) return;
            // BattleView owns Escape priority so one press only dismisses one interaction.
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 position = mouse.position.ReadValue();
            if (!pinned) lastPosition = position;
            if (Time.frameCount > openedFrame && mouse.leftButton.wasPressedThisFrame
                && !RectTransformUtility.RectangleContainsScreenPoint(panel, position, null)) Close();
        }

        private void LateUpdate()
        {
            if (!IsVisible) return;
            if (avoidedRect != null && !avoidedRect.gameObject.activeInHierarchy) { Close(); return; }
            Position(lastPosition);
        }

        // Recheck after CardFormationLayout's LateUpdate has applied hover lift and floating.
        private void OnEnable() { Canvas.willRenderCanvases += RepositionBeforeRender; }
        private void RepositionBeforeRender() { if (IsVisible) Position(lastPosition); }

        private void Position(Vector2 screenPosition)
        {
            RectTransform parent = panel.parent as RectTransform;
            if (parent == null) return;
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0f, 1f);
            if (TryGetAvoidanceBounds(parent, out Rect cardBounds))
            {
                PositionAroundCard(parent, cardBounds);
                return;
            }
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPosition, null, out local)) return;
            local += new Vector2(18f, -18f);
            Rect bounds = parent.rect;
            local.x = Mathf.Clamp(local.x, bounds.xMin + 8f, bounds.xMax - panel.rect.width - 8f);
            local.y = Mathf.Clamp(local.y, bounds.yMin + panel.rect.height + 8f, bounds.yMax - 8f);
            panel.localPosition = new Vector3(local.x, local.y, 0f);
        }

        private void PositionAroundCard(RectTransform parent, Rect card)
        {
            Rect bounds = parent.rect;
            bounds = Rect.MinMaxRect(bounds.xMin + ScreenMargin, bounds.yMin + ScreenMargin,
                bounds.xMax - ScreenMargin, bounds.yMax - ScreenMargin);
            Vector2 size = panel.rect.size;
            bool preferRight = card.center.x <= bounds.center.x;
            Rect best = default(Rect);
            float leastOverlap = float.PositiveInfinity;
            for (int side = 0; side < 4; side++)
            {
                float x, y;
                if (side < 2)
                {
                    bool right = side == 0 ? preferRight : !preferRight;
                    x = right ? card.xMax + CardGap : card.xMin - size.x - CardGap;
                    y = card.yMax - size.y;
                }
                else
                {
                    x = card.center.x - size.x * 0.5f;
                    y = side == 2 ? card.yMin - size.y - CardGap : card.yMax + CardGap;
                }
                x = Mathf.Clamp(x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - size.x));
                y = Mathf.Clamp(y, bounds.yMin, Mathf.Max(bounds.yMin, bounds.yMax - size.y));
                Rect candidate = new Rect(x, y, size.x, size.y);
                float overlapWidth = Mathf.Max(0f, Mathf.Min(candidate.xMax, card.xMax + CardGap)
                    - Mathf.Max(candidate.xMin, card.xMin - CardGap));
                float overlapHeight = Mathf.Max(0f, Mathf.Min(candidate.yMax, card.yMax + CardGap)
                    - Mathf.Max(candidate.yMin, card.yMin - CardGap));
                float overlap = overlapWidth * overlapHeight;
                if (overlap < leastOverlap) { best = candidate; leastOverlap = overlap; }
                if (overlap <= 0f) break;
            }
            panel.localPosition = new Vector3(best.xMin, best.yMax, 0f);
        }

        private bool TryGetAvoidanceBounds(RectTransform parent, out Rect bounds)
        {
            bounds = default(Rect);
            if (avoidedRect == null || parent == null) return false;
            Vector3[] visibleCorners;
            if (avoidedPresentation != null && avoidedPresentation.isActiveAndEnabled)
                visibleCorners = avoidedPresentation.GetWorldCorners();
            else { avoidedRect.GetWorldCorners(corners); visibleCorners = corners; }
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            IncludeCorners(parent, visibleCorners, ref min, ref max);
            if (avoidedPresentation != null && avoidedPresentation.isActiveAndEnabled)
            {
                Transform artwork = avoidedRect.Find("CardVisual");
                // Bars and enemy intent sit outside CardVisual. Match their upright projection too.
                foreach (Graphic graphic in avoidedGraphics)
                {
                    if (graphic == null || !graphic.isActiveAndEnabled || graphic.color.a <= 0f
                        || graphic.transform == avoidedRect || graphic is CardHitArea) continue;
                    graphic.rectTransform.GetWorldCorners(corners);
                    bool perspective = artwork != null && (graphic.transform == artwork || graphic.transform.IsChildOf(artwork));
                    for (int i = 0; i < corners.Length; i++)
                        corners[i] = avoidedRect.TransformPoint(avoidedPresentation.ProjectRootPoint(
                            avoidedRect.InverseTransformPoint(corners[i]), perspective));
                    IncludeCorners(parent, corners, ref min, ref max);
                }
            }
            bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        private static void IncludeCorners(RectTransform parent, Vector3[] worldCorners, ref Vector2 min, ref Vector2 max)
        {
            foreach (Vector3 corner in worldCorners)
            {
                Vector2 local = parent.InverseTransformPoint(corner);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
        }

        public bool TryGetScreenRect(out Rect screenRect)
        {
            screenRect = default(Rect);
            if (!IsVisible) return false;
            panel.GetWorldCorners(corners);
            screenRect = ScreenBounds(corners);
            return true;
        }

        public bool TryGetAvoidedScreenRect(out Rect screenRect)
        {
            screenRect = default(Rect);
            RectTransform parent = panel == null ? null : panel.parent as RectTransform;
            if (!IsVisible || !TryGetAvoidanceBounds(parent, out Rect local)) return false;
            corners[0] = parent.TransformPoint(new Vector3(local.xMin, local.yMin));
            corners[1] = parent.TransformPoint(new Vector3(local.xMin, local.yMax));
            corners[2] = parent.TransformPoint(new Vector3(local.xMax, local.yMax));
            corners[3] = parent.TransformPoint(new Vector3(local.xMax, local.yMin));
            screenRect = ScreenBounds(corners);
            return true;
        }

        private Rect ScreenBounds(Vector3[] worldCorners)
        {
            Canvas canvas = panel.GetComponentInParent<Canvas>();
            Camera camera = canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector3 corner in worldCorners)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, corner);
                min = Vector2.Min(min, screen);
                max = Vector2.Max(max, screen);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void OnDisable()
        {
            Canvas.willRenderCanvases -= RepositionBeforeRender;
            Close();
        }
    }
}
