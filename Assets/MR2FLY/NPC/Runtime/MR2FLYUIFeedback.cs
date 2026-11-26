using UnityEngine;
using UnityEngine.EventSystems;

namespace MR2FLY.NPC
{
    /// <summary>介面元件的基本互動回饋：滑鼠移入放大＋高亮、按下縮小、點擊與移入音效、選取閃光。</summary>
    public sealed class MR2FLYUIFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        [Tooltip("滑鼠移入時的放大比例。")]
        [Range(1,1.1f)] [SerializeField] private float hoverScale = 1.015f;
        [Tooltip("按下時的縮小比例。")]
        [Range(.85f,1)] [SerializeField] private float pressScale = .975f;
        [Tooltip("縮放與高亮的反應速度，數值越大越快到位。")]
        [Min(1)] [SerializeField] private float response = 20f;
        [Tooltip("滑鼠移入時高亮層的不透明度。")]
        [Range(0,.3f)] [SerializeField] private float hoverAlpha = .06f;
        [Tooltip("選取閃光的起始不透明度，之後淡回移入高亮。")]
        [Range(0,.6f)] [SerializeField] private float flashAlpha = .22f;
        [Tooltip("點擊時播放的音效種類。")]
        [SerializeField] private MR2FLYUISound.Cue clickCue = MR2FLYUISound.Cue.Select;
        [Tooltip("滑鼠移入時播放的音效種類。")]
        [SerializeField] private MR2FLYUISound.Cue hoverCue = MR2FLYUISound.Cue.Hover;

        private UnityEngine.UI.Graphic highlight;
        private UnityEngine.UI.Selectable selectable;
        private bool hovered, pressed, pressedInteractable = true;
        private float glow;

        public void Initialize(UnityEngine.UI.Graphic highlightLayer,MR2FLYUISound.Cue cue,MR2FLYUISound.Cue hover = MR2FLYUISound.Cue.Hover)
        {
            highlight = highlightLayer; clickCue = cue; hoverCue = hover;
            selectable = GetComponent<UnityEngine.UI.Selectable>();
            if (highlight != null) SetGlow(0);
        }

        private bool Interactable => selectable == null || selectable.IsInteractable();

        /// <summary>選取成功時的短暫閃光。</summary>
        public void Flash() { glow = flashAlpha; SetGlow(glow); }

        public void OnPointerEnter(PointerEventData data)
        {
            hovered = true;
            if (Interactable) MR2FLYUISound.Play(hoverCue);
        }
        public void OnPointerExit(PointerEventData data) { hovered = pressed = false; }
        // 按下當下記錄能否互動：按鈕的 onClick 可能先執行並關閉面板（CanvasGroup 變成不可互動），
        // 放開時才判斷會誤判成「停用的按鈕」而播放拒絕音（「完成」按鈕的聲音因此和「恢復預設」不同）
        public void OnPointerDown(PointerEventData data) { pressed = true; pressedInteractable = Interactable; }
        public void OnPointerUp(PointerEventData data) { pressed = false; }
        public void OnPointerClick(PointerEventData data)
        {
            MR2FLYUISound.Play(pressedInteractable ? clickCue : MR2FLYUISound.Cue.Deny);
        }

        private void OnDisable()
        {
            hovered = pressed = false; glow = 0;
            transform.localScale = Vector3.one; SetGlow(0);
        }

        private void Update()
        {
            bool live = Interactable;
            float blend = 1-Mathf.Exp(-response*Time.unscaledDeltaTime);
            float scale = !live ? 1 : pressed ? pressScale : hovered ? hoverScale : 1;
            transform.localScale = Vector3.one*Mathf.Lerp(transform.localScale.x,scale,blend);
            glow = Mathf.Lerp(glow,live && hovered ? hoverAlpha : 0,blend*.5f);
            SetGlow(glow);
        }

        private void SetGlow(float alpha)
        {
            if (highlight == null) return;
            var c = highlight.color; c.a = alpha; highlight.color = c;
        }
    }

    /// <summary>程式產生的介面音效（不需額外音檔）：移入、選取、確認、拒絕。</summary>
    public static class MR2FLYUISound
    {
        public enum Cue { Hover, Select, Confirm, Deny, CardHover }
        private static AudioSource source;
        private static AudioClip[] clips;
        /// <summary>介面音效總音量（0–1），由 MR2FLYBattlefieldUI 設定。</summary>
        public static float Volume = .35f;

        public static void Attach(GameObject host)
        {
            if (!host.TryGetComponent(out source)) source = host.AddComponent<AudioSource>();
            source.playOnAwake = false; source.spatialBlend = 0; source.ignoreListenerPause = true;
            source.priority = 0;   // 最高優先：場上車輛引擎等聲源再多也不會擠掉介面音效
            if (clips == null)
                clips = new[]
                {
                    Tone("UI Hover",.025f,t=>Mathf.Sin(t*2*Mathf.PI*2400)*Mathf.Exp(-t*160)*.35f),
                    Tone("UI Select",.09f,t=>Mathf.Sin(t*2*Mathf.PI*(t<.04f ? 880 : 1320))*Mathf.Exp(-t*30)*.5f),
                    Tone("UI Confirm",.09f,t=>Mathf.Sin(t*2*Mathf.PI*(t<.04f ? 880 : 1320))*Mathf.Exp(-t*30)*.5f),   // 與選取音相同：所有按鈕按下都是同一個聲音
                    Tone("UI Deny",.16f,t=>Mathf.Sign(Mathf.Sin(t*2*Mathf.PI*170))*Mathf.Exp(-t*14)*.22f),
                    Tone("UI Card Hover",.025f,t=>Mathf.Sin(t*2*Mathf.PI*2400)*Mathf.Exp(-t*160)*.35f),
                };
            // 按鈕按下音效：有放入實錄音檔就取代程式合成的選取／確認音
            var press = Resources.Load<AudioClip>(PressClipPath);
            if (press != null) clips[(int)Cue.Select] = clips[(int)Cue.Confirm] = press;
            // 目標外貌卡片的滑鼠移入音效：有實錄音檔就取代（其他按鈕維持原本的移入音）
            var hover = Resources.Load<AudioClip>(HoverClipPath);
            if (hover != null) clips[(int)Cue.CardHover] = hover;
        }

        /// <summary>目標卡片滑鼠移入音效的 Resources 路徑（Freesound #677861 "UI Button Click" by el_boss，CC0；已去除 MP3 前置靜音）。</summary>
        public const string HoverClipPath = "MR2FLY/UI/Sounds/UIHover";

        /// <summary>按鈕按下音效的 Resources 路徑（Freesound #635915 "Button Push" by earth_cord，CC0）。</summary>
        public const string PressClipPath = "MR2FLY/UI/Sounds/ButtonPush";

        private static float hoverMutedUntil;

        /// <summary>接下來 seconds 秒內不播放移入音效（面板關閉時，游標正好落在後方按鈕上會多響一聲）。</summary>
        public static void MuteHover(float seconds) => hoverMutedUntil = Time.unscaledTime+seconds;

        public static void Play(Cue cue)
        {
            if ((cue == Cue.Hover || cue == Cue.CardHover) && Time.unscaledTime < hoverMutedUntil) return;
            if (source == null || clips == null || Volume*MR2FLYGameSettings.InterfaceVolume <= 0) return;
            source.PlayOneShot(clips[(int)cue],Volume*MR2FLYGameSettings.InterfaceVolume);   // 乘上玩家設定的介面音效音量
        }

        private static AudioClip Tone(string name,float seconds,System.Func<float,float> wave)
        {
            const int rate = 44100;
            var data = new float[Mathf.CeilToInt(seconds*rate)];
            for (int i=0;i<data.Length;i++) data[i] = wave((float)i/rate);
            var clip = AudioClip.Create(name,data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }
    }
}
