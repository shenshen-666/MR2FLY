using UnityEngine;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 無人機受擊回饋：畫面邊緣紅閃、射擊來源方向指示、鏡頭震動、金屬撞擊音效，
    /// 以及低耐久時持續的紅色脈動、警告字樣與警報嗶聲。由 MR2FLYBattlefieldUI 建立與驅動。
    /// </summary>
    public sealed class MR2FLYDroneDamageFeedback : MonoBehaviour
    {
        [Tooltip("每次被擊中時畫面邊緣紅閃的秒數。")]
        [Min(.05f)] [SerializeField] private float flashSeconds = .45f;
        [Tooltip("被擊中時紅閃的最大不透明度（0~1）。")]
        [Range(0f, 1f)] [SerializeField] private float flashStrength = .75f;
        [Tooltip("被擊中時鏡頭震動的幅度（公尺）。")]
        [Range(0f, .3f)] [SerializeField] private float shakeStrength = .06f;
        [Tooltip("鏡頭震動持續秒數。")]
        [Min(.05f)] [SerializeField] private float shakeSeconds = .35f;
        [Tooltip("射擊來源方向箭頭顯示秒數。")]
        [Min(.2f)] [SerializeField] private float indicatorSeconds = 1.6f;
        [Tooltip("受擊音效音量。")]
        [Range(0f, 1f)] [SerializeField] private float hitVolume = .8f;
        [Tooltip("機體完整度低於此比例時，持續顯示紅色脈動、警告字樣並發出警報。")]
        [Range(0f, 1f)] [SerializeField] private float criticalHull = .35f;
        [Tooltip("低耐久警報嗶聲音量。")]
        [Range(0f, 1f)] [SerializeField] private float alarmVolume = .25f;

        private static readonly Color HitRed = new Color(.85f, .08f, .06f, 1);
        private RawImage vignette;
        private RectTransform indicatorPivot;
        private Text indicator, warning;
        private AudioSource sound;
        private AudioClip impactClip, alarmClip;
        private AudioClip[] impactClips;
        private int lastImpact = -1;
        private Camera view;
        private Vector3 viewBase;
        private Vector3 shooter;
        private float hull = 1, flashUntil, shakeUntil, indicatorUntil, nextAlarm;
        private bool active;

        public int HitsShown { get; private set; }

        public void Build(Transform flightRoot, Font font)
        {
            var vignetteRect = new GameObject("Damage Vignette", typeof(RectTransform), typeof(RawImage)).GetComponent<RectTransform>();
            vignetteRect.SetParent(flightRoot, false);
            vignetteRect.SetAsFirstSibling();
            vignetteRect.anchorMin = Vector2.zero; vignetteRect.anchorMax = Vector2.one; vignetteRect.offsetMin = vignetteRect.offsetMax = Vector2.zero;
            vignette = vignetteRect.GetComponent<RawImage>();
            vignette.texture = VignetteTexture();
            vignette.color = Clear(HitRed);
            vignette.raycastTarget = false;

            indicatorPivot = new GameObject("Hit Direction", typeof(RectTransform)).GetComponent<RectTransform>();
            indicatorPivot.SetParent(flightRoot, false);
            indicatorPivot.sizeDelta = Vector2.zero;
            indicator = Text("▲", indicatorPivot, new Vector2(0, 250), new Vector2(120, 90), 72, font);
            indicator.color = Clear(HitRed);

            warning = Text("機體受損", flightRoot, new Vector2(0, -150), new Vector2(700, 70), 46, font);
            warning.fontStyle = FontStyle.Bold;
            var outline = warning.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, .85f);
            outline.effectDistance = new Vector2(2, -2);
            warning.color = Clear(HitRed);

            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0;
            // 受擊音效：Resources/MR2FLY/DroneHit 裡預先做好的多種變化（子彈脆響＋機殼共鳴＋碎片），找不到才用程式合成
            impactClips = Resources.LoadAll<AudioClip>("MR2FLY/DroneHit");
            impactClip = ImpactClip();
            alarmClip = AlarmClip();
        }

        public void Begin(Camera flightCamera)
        {
            view = flightCamera;
            viewBase = view != null ? view.transform.localPosition : Vector3.zero;
            hull = 1;
            flashUntil = shakeUntil = indicatorUntil = 0;
            active = true;
        }

        public void End()
        {
            if (view != null && active) view.transform.localPosition = viewBase;
            active = false;
            if (vignette != null) vignette.color = Clear(HitRed);
            if (indicator != null) indicator.color = Clear(HitRed);
            if (warning != null) warning.color = Clear(HitRed);
        }

        public void SetHull(float fraction) { hull = Mathf.Clamp01(fraction); }

        /// <summary>被擊中：紅閃、震動、音效，並指出射擊來源方向。</summary>
        public void Hit(float fraction, Vector3 from)
        {
            hull = Mathf.Clamp01(fraction);
            shooter = from;
            flashUntil = Time.time + flashSeconds;
            shakeUntil = Time.time + shakeSeconds;
            indicatorUntil = Time.time + indicatorSeconds;
            HitsShown++;
            if (sound != null)
            {
                // 隨機挑一種，避免連續兩發完全一樣
                AudioClip clip = impactClip;
                if (impactClips != null && impactClips.Length > 0)
                {
                    int pick = Random.Range(0, impactClips.Length);
                    if (impactClips.Length > 1 && pick == lastImpact) pick = (pick + 1) % impactClips.Length;
                    lastImpact = pick; clip = impactClips[pick];
                }
                sound.pitch = Random.Range(.94f, 1.08f);
                if (clip != null) sound.PlayOneShot(clip, hitVolume);
            }
        }

        private void LateUpdate()
        {
            if (!active) return;
            bool critical = hull < criticalHull;
            float flash = Time.time < flashUntil ? (flashUntil - Time.time) / flashSeconds * flashStrength : 0;
            float pulse = critical ? (.18f + .14f * Mathf.Sin(Time.time * 6f)) * (1 - hull / Mathf.Max(.01f, criticalHull) * .5f) : 0;
            vignette.color = new Color(HitRed.r, HitRed.g, HitRed.b, Mathf.Max(flash, pulse));

            if (Time.time < indicatorUntil && view != null)
            {
                Vector3 local = view.transform.InverseTransformDirection(shooter - view.transform.position);
                float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                indicatorPivot.localRotation = Quaternion.Euler(0, 0, -angle);
                indicator.color = new Color(HitRed.r, HitRed.g, HitRed.b, Mathf.Clamp01((indicatorUntil - Time.time) / indicatorSeconds * 1.5f));
            }
            else indicator.color = Clear(HitRed);

            warning.color = critical ? new Color(HitRed.r, HitRed.g, HitRed.b, Mathf.Repeat(Time.time * 2f, 1) < .6f ? 1 : .15f) : Clear(HitRed);
            if (critical && Time.time >= nextAlarm && sound != null)
            {
                nextAlarm = Time.time + Mathf.Lerp(.35f, .9f, hull / Mathf.Max(.01f, criticalHull));
                sound.PlayOneShot(alarmClip, alarmVolume);
            }

            if (view != null)
            {
                float shake = Time.time < shakeUntil ? (shakeUntil - Time.time) / shakeSeconds : 0;
                view.transform.localPosition = viewBase + (shake > 0 ? Random.insideUnitSphere * shakeStrength * shake : Vector3.zero);
            }
        }

        private void OnDisable() { End(); }

        private static Color Clear(Color c) => new Color(c.r, c.g, c.b, 0);

        private static Text Text(string value, Transform parent, Vector2 position, Vector2 size, int fontSize, Font font)
        {
            var label = new GameObject(value, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = font; label.fontSize = fontSize; label.text = value;
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
            return label;
        }

        private static Texture2D VignetteTexture()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Damage Vignette" };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2 - 1, dy = (y + .5f) / size * 2 - 1;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    pixels[y * size + x] = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.38f, 1f, r)));
                }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>程序產生的金屬撞擊聲：噪聲爆破＋高頻金屬鳴響＋低頻悶響。</summary>
        private static AudioClip ImpactClip()
        {
            const int rate = 44100;
            int length = (int)(rate * .25f);
            var data = new float[length];
            var random = new System.Random(7);
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / rate;
                float noise = (float)(random.NextDouble() * 2 - 1) * Mathf.Exp(-t * 38);
                float ring = Mathf.Sin(2 * Mathf.PI * 1850 * t) * Mathf.Exp(-t * 16) * .35f;
                float thud = Mathf.Sin(2 * Mathf.PI * 140 * t) * Mathf.Exp(-t * 14) * .6f;
                data[i] = Mathf.Clamp((noise * .7f + ring + thud) * .9f, -1, 1);
            }
            var clip = AudioClip.Create("Drone Hit", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip AlarmClip()
        {
            const int rate = 44100;
            int length = (int)(rate * .12f);
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / rate;
                float envelope = Mathf.Min(1, t * 200) * Mathf.Min(1, (.12f - t) * 200);
                data[i] = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 1100 * t)) * .35f * envelope;
            }
            var clip = AudioClip.Create("Drone Alarm", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
