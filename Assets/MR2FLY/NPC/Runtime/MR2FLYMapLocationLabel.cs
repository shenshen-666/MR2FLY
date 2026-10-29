using UnityEngine;
using UnityEngine.EventSystems;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYMapLocationLabel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Tooltip("地名出現及滑鼠移入時的跳動時間，使用不受遊戲暫停影響的秒數。")]
        [Min(.1f)] [SerializeField] private float bounceDuration = .42f;
        [Tooltip("地名跳起的高度，單位為介面參考像素。")]
        [Min(0)] [SerializeField] private float bounceHeight = 9f;
        [Tooltip("跳動時的最大額外縮放比例；固定命中框不跟著縮放，避免滑鼠邊緣反覆觸發。")]
        [Range(0,.2f)] [SerializeField] private float bounceScale = .055f;
        private RectTransform visual;
        private CanvasGroup group;
        private UnityEngine.UI.Text label;
        private Vector2 origin;
        private float started;
        private bool entering;

        public void Initialize(RectTransform content,UnityEngine.UI.Text text,float delay)
        {
            visual = content;
            origin = content.anchoredPosition;
            label = text;
            group = content.gameObject.AddComponent<CanvasGroup>();
            entering = true;
            started = Time.unscaledTime+delay;
            group.alpha = 0;
        }

        private void OnEnable()
        {
            if (visual == null) return;
            entering = true;
            started = Time.unscaledTime;
        }

        private void Update()
        {
            if (visual == null) return;
            float t = Mathf.Clamp01((Time.unscaledTime-started)/bounceDuration);
            float jump = Mathf.Sin(t*Mathf.PI);
            visual.anchoredPosition = origin+Vector2.up*(jump*bounceHeight);
            visual.localScale = Vector3.one*(1+jump*bounceScale);
            group.alpha = entering ? Mathf.Clamp01(t*3) : 1;
        }

        public void OnPointerEnter(PointerEventData data)
        {
            if (visual == null) return;
            started = Time.unscaledTime;
            entering = false;
            label.color = new Color(.9f,.75f,.21f);
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (label != null) label.color = new Color(.91f,.93f,.91f);
        }
    }
}
