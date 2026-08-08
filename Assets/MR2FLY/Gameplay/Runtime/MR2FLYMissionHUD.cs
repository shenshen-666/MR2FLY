using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MR2FLY
{
    public sealed class MR2FLYMissionHUD : MonoBehaviour
    {
        private Text liveText;
        private RectTransform crosshairRect;
        private Image fadeImage;

        public void Build(Transform cameraTransform)
        {
            Camera targetCamera = cameraTransform.GetComponent<Camera>();
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = targetCamera;
            canvas.planeDistance = targetCamera != null ? Mathf.Max(0.25f, targetCamera.nearClipPlane + 0.1f) : 0.5f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Font font = CreateChineseFont();
            liveText = CreateText("任務狀態", transform, font, 40, TextAnchor.UpperLeft);
            RectTransform liveRect = liveText.rectTransform;
            liveRect.anchorMin = new Vector2(0f, 1f);
            liveRect.anchorMax = new Vector2(0f, 1f);
            liveRect.pivot = new Vector2(0f, 1f);
            liveRect.anchoredPosition = new Vector2(24f, -20f);
            liveRect.sizeDelta = new Vector2(600f, 190f);

            Text crosshair = CreateText("瞄準參考", transform, font, 30, TextAnchor.MiddleCenter);
            crosshair.text = "+";
            crosshair.color = new Color(1f, 1f, 1f, 0.78f);
            crosshairRect = crosshair.rectTransform;
            crosshairRect.anchorMin = crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
            crosshairRect.sizeDelta = new Vector2(50f, 50f);

            fadeImage = new GameObject("淡入黑畫面", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fadeImage.transform.SetParent(transform, false);
            fadeImage.rectTransform.anchorMin = Vector2.zero;
            fadeImage.rectTransform.anchorMax = Vector2.one;
            fadeImage.rectTransform.offsetMin = Vector2.zero;
            fadeImage.rectTransform.offsetMax = Vector2.zero;
            fadeImage.color = Color.clear;
            fadeImage.raycastTarget = false;
        }

        public void SetLive(float elapsedSeconds, int completed, int total, int score)
        {
            if (liveText != null)
                liveText.text = $"時間  {elapsedSeconds:0.0} 秒\n航線  {completed}/{total}\n分數  {score}";
        }

        public void SetAimOffset(Vector2 normalizedOffset, float radiusPixels)
        {
            if (crosshairRect != null)
                crosshairRect.anchoredPosition = Vector2.ClampMagnitude(normalizedOffset, 1f) * Mathf.Max(0f, radiusPixels);
        }

        public void FadeToScene(float delay, float duration, string sceneName)
        {
            StartCoroutine(FadeThenLoadScene(delay, duration, sceneName));
        }

        public void ResetFade()
        {
            StopAllCoroutines();
            if (fadeImage != null)
                fadeImage.color = Color.clear;
        }

        private IEnumerator FadeThenLoadScene(float delay, float duration, string sceneName)
        {
            fadeImage.transform.SetAsLastSibling();
            if (delay > 0f)
                yield return new WaitForSecondsRealtime(delay);

            float elapsed = 0f;
            duration = Mathf.Max(0.01f, duration);
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                fadeImage.color = new Color(0f, 0f, 0f, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }

            fadeImage.color = Color.black;
            SceneManager.LoadScene(sceneName);
        }

        internal static Font CreateChineseFont()
        {
            return Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans CJK TC", "Noto Sans CJK", "Arial Unicode MS" }, 32)
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        internal static Text CreateText(string objectName, Transform parent, Font font, int fontSize, TextAnchor anchor)
        {
            GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(Text), typeof(Outline));
            textObject.transform.SetParent(parent, false);
            Text text = textObject.GetComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            Outline outline = textObject.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }
    }
}
