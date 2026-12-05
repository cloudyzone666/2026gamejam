using UnityEngine;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Fits existing book controls to the painted pages; inventory rules stay in the controller.</summary>
    public sealed class BookUiPresentation : MonoBehaviour
    {
        // Match the supplied lower-screen crop. Assign absolute positions so authoring/runtime refreshes never accumulate offsets.
        public const float DownwardOffset = 67f;
        [SerializeField] private Sprite gridCell;
        [SerializeField] private Sprite gridFrame;
        [SerializeField] private Sprite standbyIcon;
        [SerializeField] private Sprite rotateIcon;
        [SerializeField] private Sprite flipIcon;
        [SerializeField] private Sprite adjustIcon;
        private Image adjustImage;
        private Outline adjustOutline;

        public void Apply(BattleView view)
        {
            PlaceBookRoot("BookSurface");
            PlaceBookRoot("BookInfo");
            ConfigureAction("StandbyButton", standbyIcon, new Vector2(370f, -372f), new Vector2(96f, 80f));
            ConfigureAction("RotateButton", rotateIcon, new Vector2(435f, -374f), new Vector2(96f, 80f));
            ConfigureAction("FlipButton", flipIcon, new Vector2(387f, -441f), new Vector2(96f, 80f));
            Button adjust = ConfigureAction("AdjustButton", adjustIcon, new Vector2(453f, -445f), new Vector2(96f, 80f));
            if (adjust != null)
            {
                adjustImage = adjust.GetComponent<Image>();
                adjustOutline = adjust.GetComponent<Outline>();
                if (adjustOutline == null) adjustOutline = adjust.gameObject.AddComponent<Outline>();
                adjustOutline.effectColor = new Color(.97f, .76f, .24f, .95f);
                adjustOutline.effectDistance = new Vector2(2f, -2f);
                adjustOutline.enabled = false;
            }

            InventoryGridView backpack = view.BackpackGrid;
            if (backpack != null)
            {
                PlaceGrid(backpack, new Vector2(668f, -350f - DownwardOffset), new Vector2(421f, 235f));
                backpack.ConfigureBookPresentation(gridCell, gridFrame,
                    Vector2.zero, new Vector2(382f, 0f), new Vector2(0f, -235f), new Vector2(421f, -235f));
            }

            // The existing painted brown sockets remain on the page. Only their contents are projected.
            ConfigureSocket("HandheldGrid", new Vector2(169f, -500f), 16f, 107f, 92f);
            ConfigureSocket("WornGrid", new Vector2(279f, -502f), 14f, 107f, 94f);
            ConfigureSocket("AccessoryGrid", new Vector2(389f, -504f), 12f, 107f, 96f);
        }

        private void PlaceBookRoot(string name)
        {
            RectTransform rect = transform.Find(name) as RectTransform;
            if (rect == null) return;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(640f, -360f - DownwardOffset);
            rect.sizeDelta = new Vector2(1280f, 720f);
        }

        public void RefreshActionState(bool reorganizing)
        {
            if (adjustImage != null)
                adjustImage.color = reorganizing ? new Color(1f, .90f, .60f, 1f) : Color.white;
            if (adjustOutline != null) adjustOutline.enabled = reorganizing;
        }

        private Button ConfigureAction(string name, Sprite sprite, Vector2 position, Vector2 size)
        {
            Transform control = transform.Find("BookInfo/" + name);
            if (control == null || sprite == null) return null;
            Button button = control.GetComponent<Button>();
            Image image = control.GetComponent<Image>();
            if (button == null || image == null) return null;
            RectTransform rect = (RectTransform)control;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            // The larger controls overlap only in transparent padding; those pixels must not steal a neighbour's click.
            image.alphaHitTestMinimumThreshold = .1f;
            image.color = Color.white;
            image.raycastTarget = true;
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, .96f, .77f, 1f);
            colors.pressedColor = new Color(.72f, .75f, .63f, 1f);
            colors.disabledColor = new Color(.61f, .65f, .61f, .70f);
            button.colors = colors;
            foreach (Text label in button.GetComponentsInChildren<Text>(true))
            {
                label.text = string.Empty;
                label.gameObject.SetActive(false);
            }
            return button;
        }

        private void ConfigureSocket(string name, Vector2 position, float leftInset, float right, float bottomRight)
        {
            Transform socket = transform.Find("BookInfo/" + name);
            InventoryGridView grid = socket == null ? null : socket.GetComponent<InventoryGridView>();
            if (grid == null) return;
            PlaceGrid(grid, position, new Vector2(107f, 52f));
            grid.ConfigureBookPresentation(null, null, new Vector2(leftInset, -1f),
                new Vector2(right, 0f), new Vector2(0f, -51f), new Vector2(bottomRight, -52f));
        }

        private static void PlaceGrid(InventoryGridView grid, Vector2 position, Vector2 size)
        {
            RectTransform rect = grid.Rect;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
