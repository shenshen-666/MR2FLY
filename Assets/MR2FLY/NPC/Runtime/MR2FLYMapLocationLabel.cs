using UnityEngine;
using UnityEngine.EventSystems;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYMapLocationLabel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Tooltip("地名進場時的跳動時間，使用不受遊戲暫停影響的秒數；滑鼠移入只放大，不再跳動。")]
        [Min(.1f)] [SerializeField] private float bounceDuration = .42f;
        [Tooltip("地名跳起的高度，單位為介面參考像素。")]
        [Min(0)] [SerializeField] private float bounceHeight = 9f;
        [Tooltip("跳動時的最大額外縮放比例；固定命中框不跟著縮放，避免滑鼠邊緣反覆觸發。")]
        [Range(0,.2f)] [SerializeField] private float bounceScale = .055f;
        [Tooltip("滑鼠停在地名上時維持的放大倍率；移開後縮回原尺寸。")]
        [Range(1,1.5f)] [SerializeField] private float hoverScale = 1.18f;
        [Tooltip("移入放大與移開縮回的反應速度，數值越大越快。")]
        [Min(1)] [SerializeField] private float hoverResponse = 14f;
        private bool hovered;
        private float hoverAmount;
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
            hoverAmount = Mathf.Lerp(hoverAmount,hovered ? 1 : 0,1-Mathf.Exp(-hoverResponse*Time.unscaledDeltaTime));
            visual.anchoredPosition = origin+Vector2.up*(jump*bounceHeight);
            visual.localScale = Vector3.one*(Mathf.Lerp(1,hoverScale,hoverAmount)+jump*bounceScale);
            group.alpha = entering ? Mathf.Clamp01(t*3) : 1;
        }

        public void OnPointerEnter(PointerEventData data)
        {
            if (visual == null) return;
            hovered = true;   // 只平滑放大，不再重播進場的上下跳動
            label.color = new Color(.9f,.75f,.21f);
            transform.SetAsLastSibling();   // 放大時蓋在其他地名上面
        }

        public void OnPointerExit(PointerEventData data)
        {
            hovered = false;
            if (label != null) label.color = new Color(.91f,.93f,.91f);
        }
    }
}
