using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 開場過場結束後、交給玩家操控前的銜接鏡頭（參考 2026-11-26 使用者錄影）：
    ///   1. 接近：鏡頭從過場最後的位置飛到任務目標附近；
    ///   2. 確認：低空停在目標前方，標出目標並顯示任務字卡，讓玩家記住位置；
    ///   3. 返回：無人機出生時就面向目標；鏡頭看著目標沿「目標 → 無人機」的路線往後退，最後退到無人機正後方（看得到機身）；
    ///   4. 附身：由機身後方推進到無人機鏡頭，直接切成第一人稱並顯示飛行介面（不閃白、不畫光圈）。
    /// 期間不顯示任何飛行 HUD、不計時。A／Space／Esc 可跳過。
    /// </summary>
    public sealed class MR2FLYFlightHandoff : MonoBehaviour
    {
        [Tooltip("從過場結束位置飛到目標附近的秒數。")]
        [Range(.5f,6)] [SerializeField] private float approachSeconds = 2.6f;
        [Tooltip("停在目標前方讓玩家記住位置的秒數。")]
        [Range(.5f,6)] [SerializeField] private float holdSeconds = 2.2f;
        [Tooltip("返回無人機的飛行速度（公尺／秒）；實際秒數依距離計算，並限制在下面的最短與最長秒數之間。")]
        [Range(20,400)] [SerializeField] private float returnSpeed = 150f;
        [Tooltip("返回無人機最短秒數。")]
        [Range(1,10)] [SerializeField] private float returnMinSeconds = 3.5f;
        [Tooltip("返回無人機最長秒數。")]
        [Range(1,15)] [SerializeField] private float returnMaxSeconds = 7f;
        [Tooltip("由機身後方推進到第一人稱的秒數。")]
        [Range(.2f,3)] [SerializeField] private float enterSeconds = .9f;
        [Tooltip("目標鏡頭與目標的水平距離（公尺）。")]
        [Range(4,40)] [SerializeField] private float targetDistance = 11f;
        [Tooltip("目標鏡頭離地高度（公尺）。")]
        [Range(1,20)] [SerializeField] private float targetHeight = 4f;
        [Tooltip("返回途中的離地巡航高度（公尺）；兩端會逐漸降到目標鏡頭與無人機後方的高度。")]
        [Range(5,80)] [SerializeField] private float cruiseHeight = 16f;
        [Tooltip("返回終點：無人機後方距離（公尺）。")]
        [Range(1,15)] [SerializeField] private float chaseDistance = 4.5f;
        [Tooltip("返回終點：無人機上方高度（公尺）。")]
        [Range(0,8)] [SerializeField] private float chaseHeight = 1.6f;
        [Tooltip("接近與確認目標時的鏡頭視角（度）。")]
        [Range(20,90)] [SerializeField] private float targetFov = 50f;

        private static readonly Color Yellow = new Color(.96f,.78f,.18f);
        private Image fade, topBar, bottomBar;
        private RectTransform marker;
        private Text caption;
        private CanvasGroup markerGroup;
        private bool skip;
        private Terrain field;

        public bool IsPlaying { get; private set; }

        /// <summary>
        /// 播放銜接鏡頭。cam = 過場用攝影機（從它目前的位置出發）；focus = 目標位置（每幀讀取，目標會移動）；
        /// droneView = 無人機第一人稱鏡頭（播放期間應先關閉，只用它的位置與方向）；arrived = 抵達時切換到飛行。
        /// </summary>
        public IEnumerator Play(Camera cam,Func<Vector3> focus,string label,Camera droneView,Font font,Terrain battlefield,Action arrived)
        {
            IsPlaying = true; skip = false;
            field = battlefield;   // 用任務的戰場地形，不用 activeTerrain：場景裡還有遠景地形，取到它會把鏡頭抬到幾十公尺高
            BuildOverlay(font);
            Transform view = droneView.transform;
            Vector3 Target() => focus()+Vector3.up*1.3f;
            Vector3 eye = Eye(Target(),view.position);

            // 1. 接近：二次貝茲曲線，從過場位置先略升再落到目標前方；視線逐漸轉向目標
            Vector3 from = cam.transform.position;
            Quaternion fromRot = cam.transform.rotation;
            float fromFov = cam.fieldOfView;
            Vector3 lift = Vector3.Lerp(from,eye,.5f)+Vector3.up*Mathf.Min(60f,Vector3.Distance(from,eye)*.15f);
            caption.text = "接近任務目標";
            for (float t=0;t<approachSeconds && !skip;t+=Step())
            {
                float e = Smoother(t/approachSeconds);
                Vector3 p = Bezier(from,lift,eye,e);
                Quaternion look = Quaternion.LookRotation(Target()-p);
                cam.transform.SetPositionAndRotation(p,Quaternion.Slerp(fromRot,look,Mathf.SmoothStep(0,1,e*1.6f)));
                cam.fieldOfView = Mathf.Lerp(fromFov,targetFov,e);
                Mark(cam,Target(),Mathf.Clamp01((e-.6f)/.4f));
                Caption(Mathf.Clamp01(t/.4f));
                Poll(); yield return null;
            }

            // 2. 確認目標：微微推進，標出目標
            caption.text = label;
            Vector3 hold = cam.transform.position;
            for (float t=0;t<holdSeconds && !skip;t+=Step())
            {
                float u = t/holdSeconds;
                Vector3 target = Target();
                Vector3 p = hold+(target-hold).normalized*1.5f*Smoother(u);
                cam.transform.SetPositionAndRotation(p,Quaternion.LookRotation(target-p));
                Mark(cam,target,1);
                Caption(Mathf.Clamp01(t/.3f));
                Poll(); yield return null;
            }

            // 3. 返回：無人機面向目標，鏡頭看著目標沿路線往後退，最後退到無人機正後方（機身在畫面下方）
            Vector3 start = cam.transform.position;
            Quaternion rotation = cam.transform.rotation;
            Vector3 Chase() => view.position-FlatForward(view)*chaseDistance+Vector3.up*chaseHeight;
            Vector3[] path = BuildPath(start,Chase());
            float span = 0; for (int i=1;i<path.Length;i++) span += Vector3.Distance(path[i-1],path[i]);
            float returnSeconds = Mathf.Clamp(span/Mathf.Max(1,returnSpeed),returnMinSeconds,Mathf.Max(returnMinSeconds,returnMaxSeconds));
            float bars = topBar.rectTransform.sizeDelta.y;
            caption.text = "返回無人機";
            for (float t=0;t<returnSeconds && !skip;t+=Step())
            {
                float u = t/returnSeconds, e = Smoother(u);
                Vector3 p = Sample(path,e);
                // 視線一直對著目標；最後兩成換成無人機鏡頭的前方（無人機面向目標，兩者方向幾乎相同，不會轉一下）
                Vector3 lookAt = Vector3.Lerp(Target(),view.position+view.forward*40f,Mathf.SmoothStep(0,1,(u-.8f)/.2f));
                Quaternion desired = Quaternion.LookRotation(lookAt-p);
                // 指數平滑：吸收路線轉折與目標走動造成的細碎晃動
                rotation = Quaternion.Slerp(rotation,desired,1-Mathf.Exp(-6f*Step()));
                cam.transform.SetPositionAndRotation(p,rotation);
                cam.fieldOfView = Mathf.Lerp(targetFov,droneView.fieldOfView,Mathf.SmoothStep(0,1,(u-.5f)/.5f));
                SetBars(bars*(1-Mathf.SmoothStep(0,1,u/.5f)));
                Mark(cam,Target(),1-Mathf.Clamp01(u/.25f));
                Caption(u < .1f ? u/.1f : 1-Mathf.Clamp01((u-.8f)/.2f));
                Poll(); yield return null;
            }

            // 4. 附身：由機身後方推進到無人機鏡頭
            Caption(0); markerGroup.alpha = 0;
            Vector3 behind = cam.transform.position;
            Quaternion behindRot = cam.transform.rotation;
            float behindFov = cam.fieldOfView;
            for (float t=0;t<enterSeconds && !skip;t+=Step())
            {
                float e = Smoother(t/enterSeconds);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(behind,view.position,e),Quaternion.Slerp(behindRot,view.rotation,e));
                cam.fieldOfView = Mathf.Lerp(behindFov,droneView.fieldOfView,e);
                Poll(); yield return null;
            }

            if (skip)
            {
                // 跳過：快速淡黑後直接交接
                float a0 = fade.color.a;
                for (float s=0;s<.25f;s+=Step()) { fade.color = new Color(0,0,0,Mathf.Lerp(a0,1,s/.25f)); yield return null; }
                fade.color = Color.black;
            }

            // 切換到第一人稱與飛行介面；跳過時才由黑幕淡出
            SetBars(0); markerGroup.alpha = 0; caption.enabled = false;
            IsPlaying = false;
            arrived?.Invoke();
            yield return null;
            if (skip)
                for (float s=0;s<.45f;s+=Step()) { fade.color = new Color(0,0,0,1-s/.45f); yield return null; }
            Destroy(fade.canvas.gameObject);
        }

        private void Poll() { if (SkipPressed()) skip = true; }
        private void Caption(float alpha) { var c = caption.color; c.a = alpha; caption.color = c; }
        private static float Smoother(float u) { u = Mathf.Clamp01(u); return u*u*u*(u*(u*6-15)+10); }
        private static Vector3 Bezier(Vector3 a,Vector3 b,Vector3 c,float e) => (1-e)*(1-e)*a+2*(1-e)*e*b+e*e*c;
        private static Vector3 FlatForward(Transform t) { Vector3 f = t.forward; f.y = 0; return f.sqrMagnitude > .01f ? f.normalized : Vector3.forward; }

        /// <summary>
        /// 返回路線：起點到終點的直線分成多段，每點抬到「地面＋巡航高度」，兩端逐漸降回起訖點高度，
        /// 再只往上做平滑，避免沿地形起伏一頓一頓、也不會鑽進地面。
        /// </summary>
        private Vector3[] BuildPath(Vector3 a,Vector3 b)
        {
            const int N = 48;
            var ground = field;
            var pts = new Vector3[N+1];
            for (int i=0;i<=N;i++)
            {
                float u = (float)i/N;
                Vector3 p = Vector3.Lerp(a,b,u);
                if (ground != null)
                {
                    float floor = ground.SampleHeight(p)+ground.transform.position.y+cruiseHeight;
                    float blend = Mathf.SmoothStep(0,1,Mathf.Min(u,1-u)/.2f);   // 兩端 20% 逐漸回到起訖點高度
                    p.y = Mathf.Lerp(p.y,Mathf.Max(p.y,floor),blend);
                }
                pts[i] = p;
            }
            // 對稱平滑多次，讓高度變化成為平緩的弧線（地形起伏不會讓鏡頭一上一下），平滑後仍保證不低於地面＋4m
            var floorY = new float[N+1];
            for (int i=0;i<=N;i++) floorY[i] = ground != null ? ground.SampleHeight(pts[i])+ground.transform.position.y+4f : float.MinValue;
            for (int pass=0;pass<12;pass++)
            {
                var y = new float[N+1];
                for (int i=1;i<N;i++) y[i] = (pts[i-1].y+pts[i].y*2+pts[i+1].y)*.25f;
                for (int i=1;i<N;i++) pts[i].y = Mathf.Max(y[i],floorY[i]);
            }
            return pts;
        }

        /// <summary>Catmull-Rom 取樣：經過每個路線點且轉折處平滑（線性內插在點與點之間會有折角，鏡頭會頓一下）。</summary>
        private static Vector3 Sample(Vector3[] pts,float u)
        {
            float f = Mathf.Clamp01(u)*(pts.Length-1);
            int i = Mathf.Min(pts.Length-2,Mathf.FloorToInt(f));
            float t = f-i;
            Vector3 p0 = pts[Mathf.Max(0,i-1)], p1 = pts[i], p2 = pts[i+1], p3 = pts[Mathf.Min(pts.Length-1,i+2)];
            return .5f*(2*p1+(p2-p0)*t+(2*p0-5*p1+4*p2-p3)*t*t+(3*p1-p0-3*p2+p3)*t*t*t);
        }

        // 單幀最多前進 1/30 秒：卡頓的那一幀不會讓鏡頭或淡入淡出一下跳很多
        private static float Step() => Mathf.Min(Time.unscaledDeltaTime,1/30f);

        private static bool SkipPressed()
        {
            var k = Keyboard.current; var pad = Gamepad.current;
            return (k != null && (k.spaceKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame))
                   || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
        }

        /// <summary>目標鏡頭機位：站在目標往無人機的那一側（之後拉遠方向自然），視線被擋就換角度或拉高。</summary>
        private Vector3 Eye(Vector3 target,Vector3 drone)
        {
            Vector3 toward = drone-target; toward.y = 0;
            toward = toward.sqrMagnitude > .01f ? toward.normalized : Vector3.back;
            float[] angles = { 0,30,-30,60,-60,90,-90,135,-135,180 };
            foreach (float extra in new[] { 0f,6f,14f })
                foreach (float a in angles)
                {
                    Vector3 eye = target+Quaternion.Euler(0,a,0)*toward*targetDistance+Vector3.up*(targetHeight+extra);
                    var ground = field;   // 坡地上以機位正下方的地面為準，不要埋進山坡
                    if (ground != null) eye.y = Mathf.Max(eye.y,ground.SampleHeight(eye)+ground.transform.position.y+targetHeight*.6f+extra);
                    if (!Blocked(eye,target)) return eye;
                }
            return target+toward*targetDistance+Vector3.up*(targetHeight+20);
        }

        private static bool Blocked(Vector3 eye,Vector3 target)
        {
            if (Physics.CheckSphere(eye,.5f,~0,QueryTriggerInteraction.Ignore)) return true;
            Vector3 d = target-eye; float len = d.magnitude;
            foreach (var hit in Physics.RaycastAll(eye,d/len,len-1.5f,~0,QueryTriggerInteraction.Ignore))
                // 目標本身（例如坦克車體）的碰撞體不算遮擋
                if (hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() == null && hit.collider.attachedRigidbody == null
                    && (hit.point-target).sqrMagnitude > 36f) return true;
            return false;
        }

        // ───────────────────────── 畫面 ─────────────────────────

        private void BuildOverlay(Font font)
        {
            var go = new GameObject("Flight Handoff Overlay",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 55;   // 在開場過場（60）之下：過場黑幕淡出時露出本畫面
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920,1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            // 延續開場的電影黑邊，飛回無人機途中收起
            topBar = Bar(go.transform,true); bottomBar = Bar(go.transform,false); SetBars(128);
            topBar.enabled = bottomBar.enabled = !MR2FLYVR.Active;   // VR：黑邊在空間面板上只會擋住視野

            // 目標框：四角括號，跟著目標在畫面上的位置
            marker = new GameObject("Target Marker",typeof(RectTransform),typeof(CanvasGroup)).GetComponent<RectTransform>();
            marker.SetParent(go.transform,false);
            marker.anchorMin = marker.anchorMax = Vector2.zero; marker.sizeDelta = new Vector2(84,84);
            markerGroup = marker.GetComponent<CanvasGroup>(); markerGroup.alpha = 0;
            for (int x=-1;x<=1;x+=2)
                for (int y=-1;y<=1;y+=2)
                {
                    Rect(marker,new Vector2(x*36,y*42),new Vector2(14,3));
                    Rect(marker,new Vector2(x*42,y*36),new Vector2(3,14));
                }

            caption = new GameObject("Caption",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            caption.transform.SetParent(go.transform,false);
            caption.font = font; caption.fontSize = 28; caption.color = Yellow;
            caption.alignment = TextAnchor.MiddleLeft; caption.raycastTarget = false;
            caption.horizontalOverflow = HorizontalWrapMode.Overflow;
            var cr = caption.rectTransform; cr.anchorMin = cr.anchorMax = cr.pivot = Vector2.zero;
            cr.anchoredPosition = new Vector2(96,150); cr.sizeDelta = new Vector2(1200,44);   // 與開場地名字卡同位置

            fade = Rect(go.transform,Vector2.zero,Vector2.zero);
            fade.rectTransform.anchorMin = Vector2.zero; fade.rectTransform.anchorMax = Vector2.one;
            fade.rectTransform.offsetMin = fade.rectTransform.offsetMax = Vector2.zero;
            fade.color = Color.clear;
            MR2FLYVR.RegisterFade(fade);   // VR：黑幕要遮住整個視野，不是只蓋住面板
        }

        private void Mark(Camera cam,Vector3 world,float alpha)
        {
            if (MR2FLYVR.Active)
            {
                // VR：玩家自由轉頭，目標框改以「眼睛→目標」與面板的交點定位，才會疊在玩家實際看到的目標上
                bool seen = MR2FLYVR.TryProjectToCanvas(marker.GetComponentInParent<Canvas>(),world,out Vector2 onPanel);
                markerGroup.alpha = seen ? alpha : 0;
                marker.anchoredPosition = onPanel;
                return;
            }
            Vector3 v = cam.WorldToViewportPoint(world);
            markerGroup.alpha = v.z > 0 ? alpha : 0;
            var scaler = marker.parent as RectTransform;
            marker.anchoredPosition = new Vector2(v.x*scaler.rect.width,v.y*scaler.rect.height);
        }

        private void SetBars(float height)
        {
            topBar.rectTransform.sizeDelta = new Vector2(0,height);
            bottomBar.rectTransform.sizeDelta = new Vector2(0,height);
        }

        private static Image Bar(Transform parent,bool top)
        {
            var bar = Rect(parent,Vector2.zero,Vector2.zero);
            bar.color = Color.black;
            var r = bar.rectTransform;
            r.anchorMin = new Vector2(0,top ? 1 : 0); r.anchorMax = new Vector2(1,top ? 1 : 0); r.pivot = new Vector2(.5f,top ? 1 : 0);
            return bar;
        }

        private static Image Rect(Transform parent,Vector2 position,Vector2 size)
        {
            var image = new GameObject("Image",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent,false);
            image.rectTransform.anchoredPosition = position; image.rectTransform.sizeDelta = size;
            image.color = Yellow; image.raycastTarget = false;
            return image;
        }

        private void OnDisable() { IsPlaying = false; }
    }
}
