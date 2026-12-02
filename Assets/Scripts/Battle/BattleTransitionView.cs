using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace CardCards.Battle
{
    /// <summary>Presentation only: a brief banner, followed by enemy fading on victory.</summary>
    [DisallowMultipleComponent]
    public sealed class BattleTransitionView : MonoBehaviour
    {
        private const float TurnDuration = 0.9f;
        private const float ResultDuration = 1.2f;
        private const float DissolveDuration = 0.85f;

        private CanvasGroup bannerGroup;
        private RectTransform band;
        private RectTransform titleRect;
        private Text title;
        private Text subtitle;
        private Image upperRule;
        private Image lowerRule;
        private Func<bool> isPaused;
        private Action<float> dissolveEnemies;
        private Action<BattlePhase> onCompleted;
        private Coroutine routine;
        private BattlePhase presentedPhase;

        public bool IsPlaying { get; private set; }
        public bool IsResultPlaying => IsPlaying &&
            (presentedPhase == BattlePhase.Victory || presentedPhase == BattlePhase.Defeat);

        public void Initialize(Font font, Func<bool> paused, Action<BattlePhase> completed)
        {
            isPaused = paused;
            onCompleted = completed;
            if (bannerGroup != null) return;

            RectTransform root = (RectTransform)transform;
            BattleUiFactory.Stretch(root);
            bannerGroup = gameObject.AddComponent<CanvasGroup>();
            bannerGroup.blocksRaycasts = false;
            bannerGroup.interactable = false;

            Image veil = BattleUiFactory.Image("Veil", root, new Color(0.015f, 0.015f, 0.025f, 0.22f));
            BattleUiFactory.Stretch(veil.rectTransform);
            Image backing = BattleUiFactory.Image("DarkRibbon", root, new Color(0.025f, 0.027f, 0.037f, 0.96f));
            band = backing.rectTransform;
            band.anchorMin = new Vector2(0f, 0.5f);
            band.anchorMax = new Vector2(1f, 0.5f);
            band.pivot = new Vector2(0.5f, 0.5f);
            band.anchoredPosition = Vector2.zero;
            band.sizeDelta = new Vector2(0f, 142f);

            upperRule = Rule("UpperGoldRule", 67f);
            lowerRule = Rule("LowerGoldRule", -67f);
            Ornament("LeftDiamond", new Vector2(-272f, 1f));
            Ornament("RightDiamond", new Vector2(272f, 1f));

            title = BattleUiFactory.Text("BannerTitle", band, font, 48);
            title.fontStyle = FontStyle.Bold;
            title.color = BattleUiFactory.Gold;
            titleRect = title.rectTransform;
            Center(titleRect, new Vector2(0f, 13f), new Vector2(680f, 76f));
            Shadow shadow = title.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(2f, -3f);
            subtitle = BattleUiFactory.Text("BannerSubtitle", band, font, 18);
            subtitle.color = new Color(0.77f, 0.72f, 0.60f, 1f);
            Center(subtitle.rectTransform, new Vector2(0f, -37f), new Vector2(720f, 30f));
            HideBanner();
        }

        public void PlayTurn(BattlePhase phase, int turnNumber)
        {
            Begin(phase, phase == BattlePhase.PlayerTurn ? "我方回合" : "敌方回合", $"第 {turnNumber} 回合");
            routine = StartCoroutine(Play(false));
        }

        public void PlayResult(BattlePhase phase, Action<float> dissolve)
        {
            Begin(phase, phase == BattlePhase.Victory ? "战斗胜利" : "战斗失败",
                phase == BattlePhase.Victory ? "敌方已全部倒下" : "我方已全部倒下");
            dissolveEnemies = dissolve;
            routine = StartCoroutine(Play(true));
        }

        private void Begin(BattlePhase phase, string label, string detail)
        {
            Cancel();
            presentedPhase = phase;
            IsPlaying = true;
            title.text = label;
            subtitle.text = detail;
            Color accent = phase == BattlePhase.Defeat
                ? new Color(0.88f, 0.52f, 0.42f, 1f) : BattleUiFactory.Gold;
            title.color = accent;
            upperRule.color = lowerRule.color = new Color(accent.r, accent.g, accent.b, 0.72f);
            bannerGroup.alpha = 0f;
            band.localScale = Vector3.one;
        }

        private IEnumerator Play(bool result)
        {
            float duration = result ? ResultDuration : TurnDuration;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (!Paused)
                {
                    elapsed = Mathf.Min(duration, elapsed + Time.unscaledDeltaTime);
                    float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.17f));
                    float leave = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((duration - elapsed) / 0.22f));
                    bannerGroup.alpha = Mathf.Min(enter, leave);
                    titleRect.anchoredPosition = new Vector2(Mathf.Lerp(22f, -12f, elapsed / duration), 13f);
                    band.localScale = new Vector3(Mathf.Lerp(0.96f, 1f, enter), 1f, 1f);
                }
                yield return null;
            }
            // A menu can open on the exact final frame; do not advance the presentation stage behind it.
            while (Paused) yield return null;
            HideBanner();
            if (presentedPhase == BattlePhase.Victory)
            {
                elapsed = 0f;
                while (elapsed < DissolveDuration)
                {
                    if (!Paused)
                    {
                        elapsed = Mathf.Min(DissolveDuration, elapsed + Time.unscaledDeltaTime);
                        dissolveEnemies?.Invoke(Mathf.SmoothStep(0f, 1f, elapsed / DissolveDuration));
                    }
                    yield return null;
                }
            }
            while (Paused) yield return null;
            Complete();
        }

        private bool Paused => isPaused != null && isPaused();

        private void Complete()
        {
            routine = null;
            IsPlaying = false;
            dissolveEnemies = null;
            HideBanner();
            onCompleted?.Invoke(presentedPhase);
        }

        public void Cancel()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            IsPlaying = false;
            dissolveEnemies = null;
            HideBanner();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void CompleteForVerification()
        {
            if (!IsPlaying) return;
            if (routine != null) StopCoroutine(routine);
            if (presentedPhase == BattlePhase.Victory) dissolveEnemies?.Invoke(1f);
            Complete();
        }
#endif

        private void HideBanner()
        {
            if (bannerGroup != null) bannerGroup.alpha = 0f;
        }

        private Image Rule(string name, float y)
        {
            Image image = BattleUiFactory.Image(name, band, new Color(0.89f, 0.72f, 0.36f, 0.72f));
            RectTransform rect = image.rectTransform;
            rect.anchorMin = new Vector2(0.10f, 0.5f);
            rect.anchorMax = new Vector2(0.90f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(0f, 1.5f);
            return image;
        }

        private void Ornament(string name, Vector2 position)
        {
            Image image = BattleUiFactory.Image(name, band, BattleUiFactory.Gold);
            Center(image.rectTransform, position, new Vector2(8f, 8f));
            image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        private static void Center(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private void OnDisable() { Cancel(); }
    }
}
