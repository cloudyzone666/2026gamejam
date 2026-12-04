using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>One stable view per unit. Dragging commits a position change only on release.</summary>
    public sealed class CharacterCardView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private Image cardBackground;
        [SerializeField] private Image borderImage;
        [SerializeField] private Button cardButton;
        [SerializeField] private Text nameText;
        [SerializeField] private Text mirroredNameText;
        [SerializeField] private Text orderText;
        [SerializeField] private Text healthText;
        [SerializeField] private Text armorText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text intentText;
        [SerializeField] private Text distanceText;
        [SerializeField] private Image healthFill;
        [SerializeField] private Image armorTrack;
        [SerializeField] private Image armorFill;
        [SerializeField] private Image portraitImage;
        [SerializeField] private RectTransform visualRoot;
        [SerializeField] private Text topProfessionText;
        [SerializeField] private Text bottomProfessionText;

        private BattleUnitState unit;
        private UnityAction<BattleUnitState> onClicked;
        private BattleView view;
        private RectTransform dragGhost;
        private CanvasGroup sourceGroup;
        private Coroutine rotationRoutine;
        private Coroutine hitRoutine;
        private Coroutine defeatDissolveRoutine;
        private Color baseColor;
        private int lastHealth;
        private int lastArmor;
        private int lastMaxHealth;
        private int lastMaxArmor;
        private bool lastBack;
        private bool lastPoseRotated;
        private bool valuesInitialized;
        private bool poseInitialized;
        private bool lastRotated;
        private float suppressClickUntil;
        private CardFormationLayout formation;
        private bool defeatDissolveActive;
        private float defeatDissolveProgress;
        private Vector2 beforeDissolvePosition;
        private float beforeDissolveAlpha;
        private bool beforeDissolveRaycasts;
        private bool beforeDissolveInteractable;
        private Outline mirrorStatusOutline;
        private Outline intentOutline;

        public BattleUnitState Unit => unit;
        public bool IsDragging => dragGhost != null;
        public bool IsDefeatDissolving => defeatDissolveRoutine != null;

        public void Initialize(BattleView battleView) { view = battleView; }

        public void SetFormation(CardFormationLayout owner) { formation = owner; }

        public void RefreshPresentationWidth() { UpdateVisualWidth(); }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (formation != null && unit != null && unit.IsAlive) formation.SetHovered(this, true);
            if (view != null && view.InfoPanel != null && unit != null && !unit.IsEnemy && unit.IsAlive && !IsDragging)
                view.InfoPanel.PreviewCharacter(unit, this, eventData.position);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (formation != null) formation.SetHovered(this, false);
            if (view != null && view.InfoPanel != null) view.InfoPanel.HidePreview(this);
        }

        public void Bind(BattleUnitState battleUnit, UnityAction<BattleUnitState> clickCallback, Font font)
        {
            ClearBinding();
            unit = battleUnit;
            onClicked = clickCallback;
            foreach (Text text in GetComponentsInChildren<Text>(true)) text.font = font;
            // A sprite-free Image renders a plain rectangle behind the existing artwork.
            cardBackground.sprite = null;
            cardBackground.type = Image.Type.Simple;
            cardButton.onClick.AddListener(HandleClicked);
        }

        public void Refresh(bool isSelected, bool isTarget, bool canClick,
            bool isActiveEnemy, int order, int distance)
        {
            if (unit == null) return;
            cardButton.interactable = canClick && unit.IsAlive;
            baseColor = Color.white;
            if (hitRoutine == null) cardBackground.color = baseColor;
            UpdateDamageFeedback();
            UpdateVisualWidth();
            UpdatePortrait();
            borderImage.enabled = isSelected || isTarget || isActiveEnemy;
            borderImage.color = isActiveEnemy ? new Color(1f, 0.40f, 0.32f, 1f) : BattleUiFactory.Gold;
            HideSecondaryInformation();
            SetActive(healthText, true);
            SetActive(healthFill, true);
            UpdateShieldBar();
            if (visualRoot != null)
            {
                string[] decorations = { "PortraitFrame", "Blade", "Hilt" };
                foreach (string decorationName in decorations)
                {
                    Transform decoration = visualRoot.Find(decorationName);
                    if (decoration != null) decoration.gameObject.SetActive(!unit.IsEnemy && unit.Portrait == null);
                }
            }
            if (healthFill != null && healthFill.transform.parent != null)
            {
                Transform track = healthFill.transform.parent.Find("HealthTrack");
                if (track != null) track.gameObject.SetActive(true);
            }
            if (healthText != null) healthText.text = $"生命 {unit.CurrentHealth} / {unit.MaxHealth}";
            if (healthFill != null)
            {
                healthFill.fillAmount = unit.MaxHealth > 0 ? Mathf.Clamp01((float)unit.CurrentHealth / unit.MaxHealth) : 0f;
                healthFill.color = new Color(0.85f, 0.29f, 0.33f, 1f);
            }
            SetActive(intentText, unit.IsEnemy);
            if (unit.IsEnemy)
            {
                string description = view != null && view.Controller != null ? view.Controller.DescribeEnemyIntent(unit) : unit.NextIntentDescription;
                intentText.text = (isActiveEnemy ? "行动中 · " : "") + $"意图：{description}"
                    + (unit.HasVulnerability ? "\n破绽：下次伤害行动 +4" : "");
                intentText.color = new Color(1f, .94f, .78f, 1f);
                if (intentOutline == null)
                {
                    intentOutline = intentText.GetComponent<Outline>();
                    if (intentOutline == null) intentOutline = intentText.gameObject.AddComponent<Outline>();
                    intentOutline.effectColor = new Color(.08f, .09f, .13f, 1f);
                    intentOutline.effectDistance = new Vector2(1f, -1f);
                }
                intentOutline.enabled = true;
                intentText.resizeTextForBestFit = true;
                intentText.resizeTextMinSize = 10;
                intentText.resizeTextMaxSize = 16;
                intentText.horizontalOverflow = HorizontalWrapMode.Wrap;
                intentText.verticalOverflow = VerticalWrapMode.Overflow;
            }
            else
            {
                UpdatePose();
                if (unit.HasMirrorReflection && statusText != null)
                {
                    SetActive(statusText, true);
                    statusText.text = $"镜反 · 上限 {unit.MirrorReflectionLimit}";
                    statusText.color = new Color(.91f, .83f, 1f, 1f);
                    if (mirrorStatusOutline == null)
                    {
                        mirrorStatusOutline = statusText.gameObject.AddComponent<Outline>();
                        mirrorStatusOutline.effectColor = new Color(.10f, .14f, .15f, .95f);
                        mirrorStatusOutline.effectDistance = new Vector2(1f, -1f);
                    }
                    mirrorStatusOutline.enabled = true;
                }
            }
        }

        private void HideSecondaryInformation()
        {
            // Keep these authored objects and bindings available, but only expose combat bars and intent.
            SetActive(nameText, false);
            SetActive(mirroredNameText, false);
            SetActive(orderText, false);
            SetActive(distanceText, false);
            SetActive(statusText, false);
            if (mirrorStatusOutline != null) mirrorStatusOutline.enabled = false;
            SetActive(topProfessionText, false);
            SetActive(bottomProfessionText, false);
            if (visualRoot == null) return;
            SetActive(visualRoot.Find("UpperTextBacking"), false);
            SetActive(visualRoot.Find("LowerTextBacking"), false);
        }

        private void UpdateShieldBar()
        {
            // ShieldBar is a sibling of visualRoot, so the card's 180-degree turn
            // never turns its frame, left-to-right fill, or readable value.
            SetActive(armorTrack, true);
            SetActive(armorFill, true);
            SetActive(armorText, true);
            if (armorText != null) armorText.text = $"护盾 {unit.CurrentArmor}";
            if (armorFill == null) return;
            armorFill.type = Image.Type.Filled;
            armorFill.fillMethod = Image.FillMethod.Horizontal;
            armorFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            int shieldScale = Mathf.Max(unit.Defense, unit.CurrentArmor);
            armorFill.fillAmount = shieldScale > 0 ? Mathf.Clamp01((float)unit.CurrentArmor / shieldScale) : 0f;
            armorFill.color = new Color(0.30f, 0.64f, 0.91f, 1f);
            armorFill.raycastTarget = false;
        }

        private void UpdatePortrait()
        {
            if (portraitImage == null) return;
            bool hasPortrait = unit.Portrait != null;
            portraitImage.gameObject.SetActive(hasPortrait);
            portraitImage.sprite = unit.Portrait;
            portraitImage.preserveAspect = true;
            portraitImage.raycastTarget = false;
            portraitImage.color = unit.IsBack ? new Color(0.78f, 0.66f, 0.92f, 1f) : Color.white;
            RectTransform portraitRect = portraitImage.rectTransform;
            portraitRect.anchoredPosition = unit.IsEnemy ? new Vector2(0f, 15f) : Vector2.zero;
            portraitRect.sizeDelta = unit.IsEnemy ? new Vector2(124f, 112f) : new Vector2(124f, 204f);
        }

        private void UpdateVisualWidth()
        {
            if (visualRoot == null) return;
            float width = ((RectTransform)transform).rect.width;
            visualRoot.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            cardBackground.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 2f);
            borderImage.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width + 4f);
            Text[] cardTexts = { nameText, mirroredNameText, topProfessionText, bottomProfessionText, healthText, armorText };
            foreach (Text text in cardTexts)
                if (text != null) text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 8f);
            // Health and shield UI are siblings of CardVisual and stay upright when the artwork turns.
            if (healthFill != null)
            {
                healthFill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 12f);
                RectTransform track = healthFill.transform.parent.Find("HealthTrack") as RectTransform;
                if (track != null) track.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 8f);
            }
            if (armorTrack != null)
            {
                RectTransform shieldBar = armorTrack.rectTransform.parent as RectTransform;
                if (shieldBar != null && shieldBar.parent == transform)
                    shieldBar.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 8f);
            }
        }

        private void UpdateDamageFeedback()
        {
            bool sameLimitsAndPose = valuesInitialized && lastMaxHealth == unit.MaxHealth && lastMaxArmor == unit.MaxArmor
                && lastBack == unit.IsBack && lastPoseRotated == unit.IsRotated;
            int loss = sameLimitsAndPose ? Mathf.Max(0, lastHealth - unit.CurrentHealth) + Mathf.Max(0, lastArmor - unit.CurrentArmor) : 0;
            lastHealth = unit.CurrentHealth;
            lastArmor = unit.CurrentArmor;
            lastMaxHealth = unit.MaxHealth;
            lastMaxArmor = unit.MaxArmor;
            lastBack = unit.IsBack;
            lastPoseRotated = unit.IsRotated;
            valuesInitialized = true;
            if (loss <= 0 || !isActiveAndEnabled || defeatDissolveActive) return;
            StopHitFeedback();
            hitRoutine = StartCoroutine(ShowHitFeedback());
        }

        private IEnumerator ShowHitFeedback()
        {
            float elapsed = 0f;
            while (elapsed < 0.45f)
            {
                elapsed += Time.unscaledDeltaTime;
                cardBackground.color = elapsed < 0.15f ? new Color(0.85f, 0.15f, 0.18f, 1f) : baseColor;
                yield return null;
            }
            StopHitFeedback();
        }

        private void StopHitFeedback()
        {
            if (hitRoutine != null) StopCoroutine(hitRoutine);
            hitRoutine = null;
            if (cardBackground != null) cardBackground.color = baseColor;
        }

        private void UpdatePose()
        {
            if (visualRoot == null) return;
            bool rotated = unit.IsRotated;
            float targetAngle = rotated ? 180f : 0f;
            if (!poseInitialized)
            {
                visualRoot.localEulerAngles = new Vector3(0f, 0f, targetAngle);
                poseInitialized = true;
            }
            else if (lastRotated != rotated && isActiveAndEnabled)
            {
                if (rotationRoutine != null) StopCoroutine(rotationRoutine);
                rotationRoutine = StartCoroutine(RotateVisual(targetAngle));
            }
            lastRotated = rotated;
        }

        private IEnumerator RotateVisual(float targetAngle)
        {
            float initial = visualRoot.localEulerAngles.z;
            float elapsed = 0f;
            while (elapsed < 0.22f)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.22f));
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(initial, targetAngle, t));
                yield return null;
            }
            visualRoot.localRotation = Quaternion.Euler(0f, 0f, targetAngle);
            rotationRoutine = null;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || view == null || unit == null || unit.IsEnemy
                || !view.CanReorderCards || !unit.IsAlive || view.IsDraggingEquipment) return;
            if (view.InfoPanel != null) view.InfoPanel.CloseTooltip();
            GameObject ghostObject = Instantiate(gameObject, view.DragLayer, false);
            CharacterCardView ghostView = ghostObject.GetComponent<CharacterCardView>();
            ghostView.ClearBinding();
            ghostView.enabled = false;
            CardPresentation ghostPresentation = ghostObject.GetComponent<CardPresentation>();
            if (ghostPresentation != null) ghostPresentation.SetInteractionEnabled(false);
            dragGhost = (RectTransform)ghostObject.transform;
            dragGhost.sizeDelta = ((RectTransform)transform).rect.size;
            CanvasGroup group = ghostObject.GetComponent<CanvasGroup>();
            if (group == null) group = ghostObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0.80f;
            if (sourceGroup == null) sourceGroup = gameObject.GetComponent<CanvasGroup>();
            if (sourceGroup == null) sourceGroup = gameObject.AddComponent<CanvasGroup>();
            sourceGroup.alpha = 0.4f;
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragGhost == null) return;
            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(view.DragLayer,
                eventData.position, eventData.pressEventCamera, out local)) dragGhost.localPosition = local;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragGhost == null) return;
            BattleUnitState draggedUnit = unit;
            CancelDrag();
            suppressClickUntil = Time.unscaledTime + 0.15f;
            view.CommitCardReorder(draggedUnit, eventData.position);
        }

        public void CancelDrag()
        {
            if (dragGhost != null) Destroy(dragGhost.gameObject);
            dragGhost = null;
            if (sourceGroup != null) sourceGroup.alpha = defeatDissolveActive ? 1f - defeatDissolveProgress : 1f;
        }

        /// <summary>Allies rise; enemies retain their original drifting fade.</summary>
        public void BeginDefeatDissolve(System.Func<bool> isPaused)
        {
            if (unit == null || unit.IsAlive || !isActiveAndEnabled || IsDefeatDissolving) return;
            CancelDrag();
            SetDefeatDissolve(0f);
            if (view != null && view.InfoPanel != null)
            {
                view.InfoPanel.HidePreview(this);
                BookTooltipTarget target = GetComponent<BookTooltipTarget>();
                if (target != null) view.InfoPanel.HidePreview(target);
            }
            defeatDissolveRoutine = StartCoroutine(DissolveAfterDefeat(isPaused));
        }

        private IEnumerator DissolveAfterDefeat(System.Func<bool> isPaused)
        {
            const float duration = 0.85f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (isPaused == null || !isPaused())
                {
                    elapsed = Mathf.Min(duration, elapsed + Time.unscaledDeltaTime);
                    SetDefeatDissolve(Mathf.SmoothStep(0f, 1f, elapsed / duration));
                }
                yield return null;
            }
            while (isPaused != null && isPaused()) yield return null;
            defeatDissolveRoutine = null;
            gameObject.SetActive(false);
        }

        /// <summary>The owning BattleView drives this directly for the final victory disappearance.</summary>
        public void SetDefeatDissolve(float progress)
        {
            if (sourceGroup == null) sourceGroup = GetComponent<CanvasGroup>();
            if (sourceGroup == null) sourceGroup = gameObject.AddComponent<CanvasGroup>();
            if (!defeatDissolveActive)
            {
                defeatDissolveActive = true;
                beforeDissolvePosition = ((RectTransform)transform).anchoredPosition;
                beforeDissolveAlpha = sourceGroup.alpha;
                beforeDissolveRaycasts = sourceGroup.blocksRaycasts;
                beforeDissolveInteractable = sourceGroup.interactable;
                StopHitFeedback();
                if (rotationRoutine != null) StopCoroutine(rotationRoutine);
                rotationRoutine = null;
            }
            defeatDissolveProgress = Mathf.Clamp01(progress);
            sourceGroup.alpha = beforeDissolveAlpha * (1f - defeatDissolveProgress);
            sourceGroup.blocksRaycasts = false;
            sourceGroup.interactable = false;
            ((RectTransform)transform).anchoredPosition = beforeDissolvePosition
                + (unit != null && unit.IsEnemy ? new Vector2(22f, 12f) : Vector2.up * 64f) * defeatDissolveProgress;
            CardPresentation presentation = GetComponent<CardPresentation>();
            if (presentation != null) presentation.SetInteractionEnabled(false);
        }

        public void ResetDefeatDissolve()
        {
            if (defeatDissolveRoutine != null) StopCoroutine(defeatDissolveRoutine);
            defeatDissolveRoutine = null;
            if (!defeatDissolveActive) return;
            defeatDissolveActive = false;
            defeatDissolveProgress = 0f;
            ((RectTransform)transform).anchoredPosition = beforeDissolvePosition;
            if (sourceGroup != null)
            {
                sourceGroup.alpha = beforeDissolveAlpha;
                sourceGroup.blocksRaycasts = beforeDissolveRaycasts;
                sourceGroup.interactable = beforeDissolveInteractable;
            }
            CardPresentation presentation = GetComponent<CardPresentation>();
            if (presentation != null) presentation.SetInteractionEnabled(true);
        }

        public void ClearBinding()
        {
            ResetDefeatDissolve();
            CancelDrag();
            if (rotationRoutine != null) StopCoroutine(rotationRoutine);
            rotationRoutine = null;
            poseInitialized = false;
            valuesInitialized = false;
            StopHitFeedback();
            if (cardButton != null)
            {
                cardButton.onClick.RemoveListener(HandleClicked);
                cardButton.interactable = false;
            }
            unit = null;
            onClicked = null;
        }

        private static void SetActive(Component component, bool active)
        {
            if (component != null) component.gameObject.SetActive(active);
        }

        private void HandleClicked()
        {
            if (Time.unscaledTime < suppressClickUntil) return;
            if (unit != null && unit.IsAlive && cardButton.interactable)
            {
                if (formation != null) formation.Pin(this);
                onClicked?.Invoke(unit);
            }
        }

        private void OnDisable()
        {
            if (formation != null) formation.SetHovered(this, false);
            ResetDefeatDissolve();
            CancelDrag();
            StopHitFeedback();
        }
        private void OnDestroy() { ClearBinding(); }
    }
}
