using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Presentation only. The controller owns the result, elapsed time and one-time settlement.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class BattleWheelView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private RectTransform disk;
        [SerializeField] private Button spinButton;
        [SerializeField] private Text buttonText;
        [SerializeField] private Text availabilityText;
        [SerializeField] private Text statusText;
        [SerializeField] private RectTransform tooltipPanel;
        [SerializeField] private Text tooltipBody;

        private static Sprite circleSprite;
        private static Sprite pointerSprite;
        private BattleController controller;
        private BattleView owner;
        private bool hovering;
        private static readonly Color Ink = new Color(.22f, .17f, .13f);
        private static readonly Color Gold = new Color(.88f, .72f, .41f);
        private static readonly string[] Names = { "斩半", "轮转", "暗语", "反转" };

        public void Initialize(BattleView battleView, BattleController battleController, Font font)
        {
            owner = battleView;
            controller = battleController;
            if (disk == null) CreatePresentation(font);
            // Generated sprites are intentionally not saved into the scene. Restore them after reload.
            foreach (Image graphic in GetComponentsInChildren<Image>(true))
            {
                string objectName = graphic.gameObject.name;
                if (objectName == "Rim" || objectName == "WheelBacking" || objectName == "SpinButton" || objectName.StartsWith("Sector"))
                    graphic.sprite = GetCircleSprite();
                else if (objectName == "FixedPointer") graphic.sprite = GetPointerSprite();
            }
            foreach (Text label in GetComponentsInChildren<Text>(true)) label.font = font;
            // Initialize is also called after authoring. Do not accumulate click listeners.
            spinButton.onClick.RemoveListener(HandleSpin);
            spinButton.onClick.AddListener(HandleSpin);
            HideTooltip();
            Refresh();
        }

        private void CreatePresentation(Font font)
        {
            RectTransform root = (RectTransform)transform;
            root.anchorMin = root.anchorMax = new Vector2(.5f, 1f);
            root.pivot = new Vector2(.5f, 1f);
            root.anchoredPosition = new Vector2(0f, -14f);
            root.sizeDelta = new Vector2(132f, 174f);
            // Only the circle receives clicks; the surrounding status labels never block cards.
            // Four authored cards leave about 112 units between their innermost bars and intent labels.
            Image rim = Circle("Rim", root, Gold, new Vector2(0f, -58f), 112f);
            rim.raycastTarget = true;
            rim.alphaHitTestMinimumThreshold = .1f;
            Image shadow = Circle("WheelBacking", rim.transform, new Color(.18f, .15f, .16f), Vector2.zero, 108f);
            disk = Rect("Disk", shadow.transform, Vector2.zero, new Vector2(106f, 106f));
            Color[] colors =
            {
                new Color(.59f, .29f, .28f), new Color(.23f, .43f, .44f),
                new Color(.31f, .24f, .40f), new Color(.39f, .41f, .28f)
            };
            for (int i = 0; i < 4; i++)
            {
                Image sector = Circle("Sector" + i, disk, colors[i], Vector2.zero, 104f);
                sector.type = Image.Type.Filled;
                sector.fillMethod = Image.FillMethod.Radial360;
                sector.fillOrigin = (int)Image.Origin360.Top;
                sector.fillClockwise = true;
                sector.fillAmount = .25f;
                sector.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f - i * 90f);
                Vector2 iconPosition = i == 0 ? new Vector2(0f, 32f) : i == 1 ? new Vector2(35f, 4f)
                    : i == 2 ? new Vector2(0f, -31f) : new Vector2(-35f, 4f);
                RectTransform icon = Rect("Icon" + i, disk, iconPosition, new Vector2(24f, 24f));
                icon.localScale = Vector3.one * .85f;
                CreateIcon(i, icon);
                Vector2 labelPosition = i == 0 ? new Vector2(0f, 46f) : i == 1 ? new Vector2(35f, -13f)
                    : i == 2 ? new Vector2(0f, -46f) : new Vector2(-35f, -13f);
                Label("Name" + i, disk, Names[i], font, 9, new Color(1f, .96f, .84f),
                    labelPosition, new Vector2(30f, 13f));
            }
            // The pointer and action button are outside Disk, so only the four sectors rotate.
            Image pointer = Panel("FixedPointer", root, Gold, new Vector2(0f, -1f), new Vector2(14f, 14f));
            pointer.sprite = GetPointerSprite();
            Image buttonImage = Circle("SpinButton", root, new Color(.96f, .90f, .72f), new Vector2(0f, -58f), 44f);
            // Clicking any visible sector starts the same single transaction as the center label.
            spinButton = rim.gameObject.AddComponent<Button>();
            spinButton.targetGraphic = buttonImage;
            spinButton.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock buttonColors = spinButton.colors;
            buttonColors.highlightedColor = new Color(1f, .92f, .66f);
            buttonColors.pressedColor = new Color(.74f, .68f, .5f);
            buttonColors.disabledColor = new Color(.61f, .59f, .56f);
            spinButton.colors = buttonColors;
            buttonText = Label("Label", buttonImage.transform, "转动\n1 AP", font, 12, Ink,
                Vector2.zero, new Vector2(44f, 42f));
            Color readableGold = new Color(.97f, .91f, .70f, 1f);
            availabilityText = Label("Availability", root, "本回合 1/1 · 各 25%", font, 11, readableGold,
                new Vector2(0f, -125f), new Vector2(132f, 20f));
            AddReadableOutline(availabilityText);
            statusText = Label("Status", root, "我方回合可用", font, 11, readableGold,
                new Vector2(0f, -150f), new Vector2(108f, 40f));
            AddReadableOutline(statusText);
            statusText.resizeTextForBestFit = true;
            statusText.resizeTextMinSize = 11;
            statusText.resizeTextMaxSize = 11;

            tooltipPanel = Panel("WheelDetails", root, new Color(.96f, .92f, .81f, .99f),
                new Vector2(0f, -189f), new Vector2(368f, 266f)).rectTransform;
            tooltipPanel.pivot = new Vector2(.5f, 1f);
            Outline outline = tooltipPanel.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.32f, .24f, .15f, .9f);
            outline.effectDistance = new Vector2(1f, -1f);
            Text tooltipTitle = Label("Title", tooltipPanel, "命运轮盘 · 1 AP / 每战一次", font, 16, Ink,
                new Vector2(0f, -21f), new Vector2(344f, 27f));
            tooltipTitle.rectTransform.anchorMin = tooltipTitle.rectTransform.anchorMax = new Vector2(.5f, 1f);
            tooltipBody = Label("Body", tooltipPanel, "", font, 13, Ink,
                new Vector2(0f, -44f), new Vector2(342f, 215f));
            tooltipBody.rectTransform.anchorMin = tooltipBody.rectTransform.anchorMax = tooltipBody.rectTransform.pivot = new Vector2(.5f, 1f);
            tooltipBody.alignment = TextAnchor.UpperLeft;
            tooltipBody.verticalOverflow = VerticalWrapMode.Overflow;
            tooltipPanel.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            if (disk == null || spinButton == null) return;
            string reason = "战斗尚未开始。";
            bool canSpin = controller != null && controller.CanSpinWheel(out reason);
            spinButton.interactable = canSpin;
            if (controller == null) return;
            bool spinning = controller.IsWheelSpinning;
            int sector = Mathf.Clamp((int)controller.WheelResult, 0, 3);
            float progress = controller.WheelUsed ? Mathf.Clamp01(controller.WheelProgress) : 0f;
            float eased = 1f - Mathf.Pow(1f - progress, 3f);
            disk.localRotation = Quaternion.Euler(0f, 0f, (-1440f + sector * 90f) * eased);
            buttonText.text = spinning ? "转动中" : controller.WheelUsed ? Names[sector] : "转动\n1 AP";
            availabilityText.text = controller.WheelUsed ? "本回合已使用 · 各 25%" : "本回合 1/1 · 各 25%";
            statusText.text = spinning ? "停稳后生效" : controller.WheelUsed ? Names[sector] + " · 已生效"
                : canSpin ? "点击转动 · 悬停看效果" : reason;
            if (!spinning && controller.WheelUsed && controller.WheelResult == BattleWheelResult.DarkWhisper)
                statusText.text = controller.DarkWhisperActive ? "暗语 · 敌方伤害 ×2" : "暗语 · 已到期";
            if (hovering)
            {
                // Pause and transition layers remain above the wheel and its explanation.
                bool show = !controller.IsSuspended && (owner == null || !owner.IsTransitionPlaying) && !spinning;
                tooltipPanel.gameObject.SetActive(show);
                if (show)
                {
                    tooltipBody.text = DescribeWheel(reason, canSpin);
                    float bodyHeight = Mathf.Max(215f, tooltipBody.preferredHeight);
                    tooltipBody.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, bodyHeight);
                    tooltipPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, bodyHeight + 58f);
                }
            }
        }

        private string DescribeWheel(string reason, bool canSpin)
        {
            var text = new StringBuilder("四种结果各 25%，点击后自动停稳。\n");
            text.AppendLine("斩半：敌方全体受各自上限 50% 伤害，护盾抵挡。");
            text.AppendLine("轮转：我方存活队列前后反序；单人也消耗次数。");
            text.AppendLine("暗语：接下来的整个敌方回合，攻击伤害 ×2。");
            text.AppendLine("反转：每名敌人更换成其他合法意图。");
            text.AppendLine("全队每个我方回合一次，消耗 1 AP；无需选中角色。");
            if (!canSpin) text.AppendLine(reason);
            if (!string.IsNullOrEmpty(controller.WheelMessage)) text.Append(controller.WheelMessage);
            return text.ToString().TrimEnd();
        }

        private void HandleSpin()
        {
            HideTooltip();
            if (controller != null) controller.BeginWheelSpin();
            Refresh();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovering = true;
            Refresh();
        }

        public void OnPointerExit(PointerEventData eventData) { HideTooltip(); }
        private void HideTooltip() { hovering = false; if (tooltipPanel != null) tooltipPanel.gameObject.SetActive(false); }
        private void Update() { Refresh(); }
        private void OnDisable() { HideTooltip(); }
        private void OnDestroy() { if (spinButton != null) spinButton.onClick.RemoveListener(HandleSpin); }

        private static void CreateIcon(int index, RectTransform parent)
        {
            Color line = new Color(1f, .94f, .76f);
            if (index == 0)
            {
                Stroke("Blade", parent, new Vector2(1f, 3f), new Vector2(4f, 19f), -35f, line);
                Stroke("Guard", parent, new Vector2(-5f, -6f), new Vector2(13f, 3f), -35f, line);
                Stroke("Grip", parent, new Vector2(-8f, -10f), new Vector2(3f, 7f), -35f, line);
            }
            else if (index == 1)
            {
                Arrow(parent, new Vector2(0f, 5f), false, line);
                Arrow(parent, new Vector2(0f, -5f), true, line);
            }
            else if (index == 2)
            {
                Stroke("RuneDiamond", parent, Vector2.zero, new Vector2(12f, 12f), 45f, line);
                Stroke("RuneInset", parent, Vector2.zero, new Vector2(6f, 6f), 45f, new Color(.31f, .24f, .40f));
                Stroke("RuneStem", parent, Vector2.zero, new Vector2(2f, 24f), 0f, line);
                Stroke("RuneCross", parent, Vector2.zero, new Vector2(20f, 2f), 0f, line);
            }
            else
            {
                Arrow(parent, new Vector2(0f, 6f), true, line);
                Arrow(parent, new Vector2(0f, -6f), false, line);
                Stroke("LeftReturn", parent, new Vector2(-8f, -1f), new Vector2(2f, 10f), 0f, line);
                Stroke("RightReturn", parent, new Vector2(8f, 1f), new Vector2(2f, 10f), 0f, line);
            }
        }

        private static void Arrow(Transform parent, Vector2 position, bool left, Color color)
        {
            float direction = left ? -1f : 1f;
            Stroke("ArrowShaft", parent, position, new Vector2(17f, 2f), 0f, color);
            Stroke("ArrowUpper", parent, position + new Vector2(6f * direction, 2f), new Vector2(7f, 2f), -45f * direction, color);
            Stroke("ArrowLower", parent, position + new Vector2(6f * direction, -2f), new Vector2(7f, 2f), 45f * direction, color);
        }

        private static void Stroke(string name, Transform parent, Vector2 position, Vector2 size, float angle, Color color)
        {
            Image line = Panel(name, parent, color, position, size);
            line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.gameObject.layer = 5;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            if (parent.GetComponent<BattleWheelView>() != null) rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image Panel(string name, Transform parent, Color color, Vector2 position, Vector2 size)
        {
            Image image = Rect(name, parent, position, size).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Image Circle(string name, Transform parent, Color color, Vector2 position, float diameter)
        {
            Image image = Panel(name, parent, color, position, new Vector2(diameter, diameter));
            image.sprite = GetCircleSprite();
            return image;
        }

        private static Text Label(string name, Transform parent, string value, Font font, int size,
            Color color, Vector2 position, Vector2 dimensions)
        {
            Text label = Rect(name, parent, position, dimensions).gameObject.AddComponent<Text>();
            label.font = font;
            label.text = value;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = color;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        private static void AddReadableOutline(Text label)
        {
            Outline outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.10f, .14f, .15f, .95f);
            outline.effectDistance = new Vector2(1f, -1f);
        }

        private static Sprite GetCircleSprite()
        {
            if (circleSprite != null) return circleSprite;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Turn Wheel Circle", hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = new Vector2(x + .5f - size * .5f, y + .5f - size * .5f).magnitude;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(size * .5f - distance) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            circleSprite = Sprite.Create(texture, new UnityEngine.Rect(0f, 0f, size, size), new Vector2(.5f, .5f), 100f);
            circleSprite.name = "Turn Wheel Circle";
            circleSprite.hideFlags = HideFlags.HideAndDontSave;
            return circleSprite;
        }

        private static Sprite GetPointerSprite()
        {
            if (pointerSprite != null) return pointerSprite;
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Turn Wheel Pointer", hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = new Color32(255, 255, 255, Mathf.Abs(x + .5f - size * .5f) <= (y + .5f) * .5f ? (byte)255 : (byte)0);
            texture.SetPixels32(pixels);
            texture.Apply();
            pointerSprite = Sprite.Create(texture, new UnityEngine.Rect(0f, 0f, size, size), new Vector2(.5f, .5f), 100f);
            pointerSprite.name = "Turn Wheel Pointer";
            pointerSprite.hideFlags = HideFlags.HideAndDontSave;
            return pointerSprite;
        }
    }
}
