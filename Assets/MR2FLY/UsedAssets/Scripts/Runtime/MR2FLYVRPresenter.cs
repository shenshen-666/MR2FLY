using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.XR;
using InputTrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

namespace MR2FLY
{
    /// <summary>
    /// 給其他腳本使用的 VR（Quest 3）查詢與登記入口。電腦版（沒有頭戴裝置）時全部不作用。
    /// </summary>
    public static class MR2FLYVR
    {
        /// <summary>目前是否以頭戴裝置遊玩（Quest 單機或 Link）。</summary>
        public static bool Active => XRSettings.isDeviceActive;

        /// <summary>飛行 HUD 是否顯示中（由飛行介面設定）；只有此時介面才固定在視野，部署等畫面仍是空間面板。</summary>
        public static bool FlightHudVisible { get; set; }

        internal static readonly List<Graphic> Fades = new List<Graphic>();
        internal static readonly Dictionary<Canvas, Vector2> HudCenters = new Dictionary<Canvas, Vector2>();

        /// <summary>登記全畫面淡入淡出用的黑幕；VR 中改由貼在眼前的黑幕呈現，才能遮住整個視野。</summary>
        public static void RegisterFade(Graphic fade)
        {
            if (fade != null && !Fades.Contains(fade)) Fades.Add(fade);
        }

        /// <summary>
        /// 飛行 HUD 中「應該對準視野正中央」的畫布座標（1920x1080 參考像素，原點為畫布中心）。
        /// 例如電腦版第一人稱畫面只佔右側欄以外的區域，準星在 (-235, 0)。
        /// </summary>
        public static void SetHudCenter(Canvas canvas, Vector2 center)
        {
            if (canvas != null) HudCenters[canvas.rootCanvas] = center;
        }

        /// <summary>
        /// 取得與 VR 飛行 HUD 對齊的投影鏡頭（不實際出畫面），用來把世界座標換算成 HUD 畫布座標。
        /// 電腦版直接回傳原本的飛行鏡頭。flightAreaWidth：第一人稱畫面在 1920 寬畫布中的寬度。
        /// </summary>
        public static Camera HudCamera(Camera eye, float flightAreaWidth)
        {
            var presenter = MR2FLYVRPresenter.Instance;
            return Active && presenter != null && eye != null ? presenter.GetHudCamera(eye, flightAreaWidth) : eye;
        }

        /// <summary>
        /// VR：把世界座標沿「眼睛→目標」投影到已轉成 3D 空間的畫布上，回傳以畫布左下角為原點的參考像素座標
        /// （與錨點在左下角的 anchoredPosition 相同）。目標在眼睛後方或畫布不在空間中時回傳 false。
        /// </summary>
        public static bool TryProjectToCanvas(Canvas canvas, Vector3 world, out Vector2 position)
        {
            position = default;
            var presenter = MR2FLYVRPresenter.Instance;
            Camera cam = presenter != null ? presenter.ActiveCamera : null;
            if (canvas == null || cam == null) return false;
            canvas = canvas.rootCanvas;
            if (canvas.renderMode != RenderMode.WorldSpace) return false;
            var rect = (RectTransform)canvas.transform;
            Vector3 eyePosition = cam.transform.position;
            var ray = new Ray(eyePosition, world - eyePosition);
            if (!new Plane(rect.forward, rect.position).Raycast(ray, out float distance)) return false;
            position = (Vector2)rect.InverseTransformPoint(ray.GetPoint(distance)) + rect.rect.size * .5f;
            return true;
        }

        /// <summary>選單面板上 1 個參考像素，在指定距離處對應的世界長度（公尺）；主選單 3D 無人機用來決定大小。</summary>
        public static float PanelWorldPerUnit(float distance)
        {
            var presenter = MR2FLYVRPresenter.Instance;
            float degrees = presenter != null ? presenter.PanelVerticalDegrees : 42f;
            return distance * 2f * Mathf.Tan(degrees * .5f * Mathf.Deg2Rad) / 1080f;
        }
    }

    /// <summary>
    /// Quest 3／VR 的畫面呈現（電腦版不作用）：
    /// 1. 非飛行階段（開場過場、主選單、部署、回放、結算）：玩家「站在」遊戲運鏡攝影機的位置，以頭部追蹤自由觀看 3D 場景；
    ///    只在切鏡頭時重新對準朝向，不讓畫面自己旋轉，降低暈眩。
    /// 2. 所有 Screen Space 介面自動轉成 3D 空間面板：選單固定在玩家前方；飛行 HUD 像 FPV 眼鏡 OSD 一樣固定在視野中。
    /// 3. 全畫面黑幕改成貼在眼前的黑幕，才能遮住整個視野。
    /// 不需要手動放進場景；若想保存調整後的數值，可把本元件放進場景，啟動時會優先使用場景中的那一個。
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class MR2FLYVRPresenter : MonoBehaviour
    {
        private const int UILayer = 5;
        private const float RefWidth = 1920f, RefHeight = 1080f;

        [Header("飛行 HUD（FPV 眼鏡式，固定在視野）")]
        [Tooltip("飛行 HUD 平面與眼睛的距離（公尺）。1.5–2.5 公尺雙眼對焦最輕鬆；太近會鬥雞眼、太遠和場景深度差太多。")]
        [Range(1f, 4f)] [SerializeField] private float hudDistance = 2f;
        [Tooltip("飛行 HUD 的 1080 參考像素高度在視野中佔幾度。越大字越清楚但元件越靠視野邊緣；36 度時第一人稱區域左右約 ±24 度，轉眼即可看到。")]
        [Range(20f, 60f)] [SerializeField] private float hudVerticalDegrees = 36f;

        [Header("選單面板（固定在空間中）")]
        [Tooltip("選單、部署地圖、結算等面板與眼睛的距離（公尺）。")]
        [Range(1.2f, 5f)] [SerializeField] private float panelDistance = 2.5f;
        [Tooltip("面板 1080 參考像素高度在視野中佔幾度。越大字越清楚，但看面板邊緣時需要轉頭。")]
        [Range(20f, 70f)] [SerializeField] private float panelVerticalDegrees = 42f;
        [Tooltip("面板中心比視線水平低幾度；略低於視線時脖子最不累。")]
        [Range(0f, 20f)] [SerializeField] private float panelDropDegrees = 6f;

        [Header("背景畫布")]
        [Tooltip("原本是 Screen Space Camera、平面距離大於此值（公尺）的畫布，視為遠方背景牆（例如主選單背景與全息地球），不會蓋在 3D 物件前面。")]
        [Min(1f)] [SerializeField] private float backdropMinDistance = 10f;
        [Tooltip("背景牆的 1080 參考像素高度在視野中佔幾度；要比面板大，才能把背景鋪滿視野。")]
        [Range(30f, 120f)] [SerializeField] private float backdropVerticalDegrees = 75f;

        [Header("過場鏡頭跟隨")]
        [Tooltip("運鏡攝影機單幀移動超過此距離（公尺）就視為切鏡頭，玩家會被重新放到新鏡頭位置並對準鏡頭方向。")]
        [Min(.5f)] [SerializeField] private float cutDistance = 4f;
        [Tooltip("運鏡攝影機單幀轉向超過此角度（度）就視為切鏡頭。")]
        [Range(5f, 90f)] [SerializeField] private float cutAngle = 25f;
        [Tooltip("同一個鏡頭內，攝影機慢慢轉向而累積偏離玩家朝向超過此角度時，瞬間重新對準一次（避免主體跑出視野）；0 = 只在切鏡頭時對準。")]
        [Range(0f, 180f)] [SerializeField] private float realignAngle = 70f;
        [Tooltip("Quest 單機上，運鏡畫面是否保留後製（調色、泛光）。關閉可省下可觀的 GPU 時間，較容易維持 90 FPS。")]
        [SerializeField] private bool postProcessingOnQuest;
        [Tooltip("VR 運鏡畫面的最遠可視距離（公尺）。開場過場原本拉到 3000 公尺會一次載入、繪製整張地圖，Quest 記憶體與效能吃不消；越小越省，但遠景會被霧或天空取代。")]
        [Range(300f, 3000f)] [SerializeField] private float vrMaxFarClip = 900f;

        [Header("空間介面")]
        [Tooltip("VR 中隱藏介面上「鋪滿整個畫面」的底圖（純色背景、暗角、掃描線、顆粒、全黑底等），讓選項浮在當下的 3D 場景前，而不是貼在一整塊黑板上。")]
        [SerializeField] private bool hideFullScreenBackdrops = true;
        [Tooltip("底圖寬、高都超過參考畫面（1920x1080）這個比例，才視為鋪滿整個畫面的底圖。")]
        [Range(.5f, 1f)] [SerializeField] private float fullScreenRatio = .85f;

        [Header("其他")]
        [Tooltip("多久重新掃描一次新出現的介面畫布（秒）。")]
        [Range(.1f, 2f)] [SerializeField] private float canvasScanInterval = .5f;
        [Tooltip("非飛行階段、沒有運鏡攝影機時的背景顏色。")]
        [SerializeField] private Color voidColor = new Color(.035f, .05f, .06f, 1f);

        public static MR2FLYVRPresenter Instance { get; private set; }
        public float PanelVerticalDegrees => panelVerticalDegrees;
        /// <summary>目前實際出畫面、跟著頭部的鏡頭（飛行時是無人機的 CenterEyeAnchor，其餘時候是 VR 呈現鏡頭）。</summary>
        public Camera ActiveCamera => mode == Mode.Flight ? eye : viewCam;

        private enum Mode { None, Present, Flight, Void }

        private sealed class Tracked
        {
            public Canvas canvas;
            public Transform originalParent;
            public bool hadParent, backdrop;
            public float planeDistance;
        }

        private readonly Dictionary<Canvas, Tracked> tracked = new Dictionary<Canvas, Tracked>();
        private readonly List<Tracked> ordered = new List<Tracked>();
        private readonly List<Graphic> graphicBuffer = new List<Graphic>();
        private readonly HashSet<Camera> suppressed = new HashSet<Camera>();
        // URP 的 UniversalAdditionalCameraData.Start() 會把「啟動時是 Overlay」的鏡頭清除旗標強制改成 Nothing，
        // 所以改類型前先記住原本的清除旗標，複製設定與改回 Base 時用它還原（否則天空不清除，會殘留上一幀畫面）
        private static readonly Dictionary<Camera, CameraClearFlags> originalClear = new Dictionary<Camera, CameraClearFlags>();
        private Camera[] cameraBuffer = new Camera[16];

        private Transform origin, panelAnchor;
        private Camera viewCam, hudCam;
        private RenderTexture hudTarget;
        private Canvas fadeCanvas;
        private Image fadeImage;
        private Material onTopMaterial, fadeMaterial;
        private MR2FLYDroneController drone;
        private Camera eye;
        private Mode mode;
        private bool paused, hudVisible;
        private float nextScan;
        private Camera lastPresent;
        private Vector3 lastCamPos, headOffset;
        private Quaternion lastCamRot;
        private float alignedYaw;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            MR2FLYQuestGamepad.Install();
            if (FindFirstObjectByType<MR2FLYVRPresenter>() == null)
                new GameObject("MR2FLY VR Presenter").AddComponent<MR2FLYVRPresenter>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            var shader = Resources.Load<Shader>("MR2FLY/VR/UIOnTop");
            if (shader == null) { Debug.LogError("[MR2FLY] 找不到 VR 介面著色器 MR2FLY/VR/UIOnTop。"); return; }
            onTopMaterial = new Material(shader) { name = "MR2FLY VR UI On Top", renderQueue = 4000 };
            // 黑幕先畫、介面後畫：開場標題等原本就疊在黑畫面上的文字，在 VR 中仍看得到
            fadeMaterial = new Material(shader) { name = "MR2FLY VR Fade", renderQueue = 3990 };
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (onTopMaterial != null) Destroy(onTopMaterial);
            if (fadeMaterial != null) Destroy(fadeMaterial);
            if (hudTarget != null) Destroy(hudTarget);
        }

        private void LateUpdate()
        {
            if (!MR2FLYVR.Active || onTopMaterial == null) return;
            EnsureRig();
            ResolveDrone();
            suppressed.RemoveWhere(c => c == null);
            if (originalClear.Count > 32) { var keys = new List<Camera>(originalClear.Keys); foreach (var k in keys) if (k == null) originalClear.Remove(k); }

            Camera present = PickPresentationCamera();
            Mode newMode = present != null ? Mode.Present
                : eye != null && eye.gameObject.activeInHierarchy ? Mode.Flight : Mode.Void;
            bool newPaused = Time.timeScale <= 0f;
            bool newHud = MR2FLYVR.FlightHudVisible;
            bool recalibrate = newMode != mode || newPaused != paused || newHud != hudVisible;
            hudVisible = newHud;
            mode = newMode;
            paused = newPaused;

            switch (mode)
            {
                case Mode.Present:
                    SetBase(eye, false);
                    viewCam.enabled = true;
                    CopyCamera(present);
                    recalibrate |= FollowPresentationCamera(present, recalibrate);
                    break;
                case Mode.Flight:
                    viewCam.enabled = false;
                    SetBase(eye, true);
                    eye.enabled = true;            // 飛行時只有這台跟頭的鏡頭出畫面，被停用就會整個黑掉
                    eye.rect = new Rect(0, 0, 1, 1); // 電腦版右側欄會縮小畫面，VR 必須維持全視野
                    lastPresent = null;
                    break;
                default:
                    SetBase(eye, false);
                    viewCam.enabled = true;
                    viewCam.clearFlags = CameraClearFlags.SolidColor;
                    viewCam.backgroundColor = voidColor;
                    viewCam.cullingMask = 1 << UILayer;
                    lastPresent = null;
                    break;
            }

            if (recalibrate) PlacePanelAnchor();
            if (recalibrate || Time.unscaledTime >= nextScan) ScanCanvases();
            LayoutCanvases();
            UpdateFade();
        }

        // ───────────────────────────── 鏡頭 ─────────────────────────────

        private void EnsureRig()
        {
            if (origin != null) return;
            MR2FLYVR.FlightHudVisible = false;   // 新場景（含重新部署重載）一律從非飛行狀態開始
            origin = new GameObject("VR Presentation Origin").transform;
            var camObject = new GameObject("VR Presentation Camera", typeof(Camera));
            camObject.transform.SetParent(origin, false);
            viewCam = camObject.GetComponent<Camera>();
            viewCam.stereoTargetEye = StereoTargetEyeMask.Both;
            viewCam.depth = 100;
            viewCam.nearClipPlane = .05f;
            viewCam.enabled = false;
            var pose = camObject.AddComponent<InputTrackedPoseDriver>();
            pose.trackingType = InputTrackedPoseDriver.TrackingType.RotationAndPosition;
            pose.ignoreTrackingState = true;
            pose.positionInput = new InputActionProperty(new InputAction("VR Head Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            pose.rotationInput = new InputActionProperty(new InputAction("VR Head Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            gameObject.AddComponent<MR2FLYVRControllers>();
            panelAnchor = new GameObject("VR Panel Anchor").transform;
            panelAnchor.SetParent(origin, false);
            lastPresent = null;
            mode = Mode.None;
        }

        private void ResolveDrone()
        {
            if (drone == null) drone = FindFirstObjectByType<MR2FLYDroneController>();
            eye = drone != null ? drone.ViewCamera : null;
        }

        private Camera PickPresentationCamera()
        {
            if (cameraBuffer.Length < Camera.allCamerasCount) cameraBuffer = new Camera[Camera.allCamerasCount * 2];
            int count = Camera.GetAllCameras(cameraBuffer);
            Camera best = null;
            for (int i = 0; i < count; i++)
            {
                var cam = cameraBuffer[i];
                cameraBuffer[i] = null;
                if (cam == viewCam || cam == hudCam || cam.targetTexture != null || cam.cameraType != CameraType.Game) continue;
                if (drone != null && cam.transform.IsChildOf(drone.transform)) continue;
                var data = cam.GetUniversalAdditionalCameraData();
                if (data.renderType != CameraRenderType.Base && !suppressed.Contains(cam)) continue;
                // 遊戲的運鏡攝影機一律不直接出畫面（不跟頭會非常暈），改由 VR 鏡頭站到深度最高那台的位置去看。
                // 用「改成 Overlay 類型」停止它出畫面（不在任何堆疊中的 Overlay 鏡頭不會渲染），
                // 不動 enabled，遊戲本身開關鏡頭的邏輯完全不受影響。
                if (suppressed.Add(cam)) { Remember(cam); data.renderType = CameraRenderType.Overlay; }
                if (best == null || cam.depth > best.depth) best = cam;
            }
            return best;
        }

        private static void SetBase(Camera cam, bool render)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            var type = render ? CameraRenderType.Base : CameraRenderType.Overlay;
            if (data.renderType != type)
            {
                if (!render) Remember(cam);
                data.renderType = type;
            }
            if (render && originalClear.TryGetValue(cam, out var clear) && cam.clearFlags != clear) cam.clearFlags = clear;
        }

        private static void Remember(Camera cam)
        {
            if (!originalClear.ContainsKey(cam)) originalClear[cam] = cam.clearFlags;
        }

        /// <summary>鏡頭目前的清除方式；被 URP 改成 Nothing 時改用記住的原值（遊戲之後自行改的設定優先）。</summary>
        private static CameraClearFlags ClearFlagsOf(Camera cam)
            => cam.clearFlags != CameraClearFlags.Nothing ? cam.clearFlags
                : originalClear.TryGetValue(cam, out var clear) ? clear : CameraClearFlags.Skybox;

        private void CopyCamera(Camera source)
        {
            viewCam.clearFlags = ClearFlagsOf(source);
            viewCam.backgroundColor = source.backgroundColor;
            viewCam.cullingMask = source.cullingMask | (1 << UILayer);
            viewCam.farClipPlane = Mathf.Min(source.farClipPlane, vrMaxFarClip);
            viewCam.nearClipPlane = Mathf.Clamp(source.nearClipPlane, .03f, .1f);
            bool quest = Application.platform == RuntimePlatform.Android;
            viewCam.allowHDR = !quest && source.allowHDR;
            var from = source.GetUniversalAdditionalCameraData();
            var to = viewCam.GetUniversalAdditionalCameraData();
            to.renderPostProcessing = from.renderPostProcessing && (!quest || postProcessingOnQuest);
            to.renderShadows = from.renderShadows;
            to.volumeLayerMask = from.volumeLayerMask;
            to.antialiasing = AntialiasingMode.None;
        }

        /// <summary>玩家跟著運鏡攝影機移動；朝向只在切鏡頭時對準，平常由頭部自由轉動。回傳是否重新對準。</summary>
        private bool FollowPresentationCamera(Camera present, bool force)
        {
            Transform t = present.transform;
            Vector3 pos = t.position;
            Quaternion rot = t.rotation;
            float camYaw = Yaw(t.forward);
            bool cut = force || present != lastPresent
                || (pos - lastCamPos).sqrMagnitude > cutDistance * cutDistance
                || Quaternion.Angle(rot, lastCamRot) > cutAngle
                || (realignAngle > 0f && Mathf.Abs(Mathf.DeltaAngle(camYaw, alignedYaw)) > realignAngle);
            if (cut)
            {
                Transform head = viewCam.transform;
                float headYaw = Yaw(head.localRotation * Vector3.forward);
                origin.rotation = Quaternion.Euler(0f, camYaw - headYaw, 0f);
                headOffset = head.localPosition;   // 這一刻的頭部位置對準鏡頭位置；之後頭部的移動照常反映（保留視差）
                alignedYaw = camYaw;
            }
            origin.position = pos - origin.rotation * headOffset;
            lastPresent = present;
            lastCamPos = pos;
            lastCamRot = rot;
            return cut;
        }

        private static float Yaw(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 1e-6f ? Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg : 0f;
        }

        /// <summary>選單面板放在玩家目前朝向的正前方略低處，之後固定在空間中（不跟頭）。</summary>
        private void PlacePanelAnchor()
        {
            Transform head = mode == Mode.Flight && eye != null ? eye.transform : viewCam.transform;
            Transform space = head.parent != null ? head.parent : origin;
            panelAnchor.SetParent(space, false);
            Vector3 dir = Quaternion.Euler(panelDropDegrees, Yaw(head.localRotation * Vector3.forward), 0f) * Vector3.forward;
            panelAnchor.localPosition = head.localPosition + dir * panelDistance;
            panelAnchor.localRotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        public Camera GetHudCamera(Camera flightEye, float flightAreaWidth)
        {
            if (hudCam == null)
            {
                hudCam = new GameObject("VR HUD Projection", typeof(Camera)).GetComponent<Camera>();
                hudCam.enabled = false;   // 只拿來做座標換算，從不出畫面
                hudTarget = new RenderTexture((int)RefWidth, (int)RefHeight, 0) { name = "VR HUD Projection Size" };
                hudCam.targetTexture = hudTarget;   // 讓 pixelRect 固定是 1920x1080，與 HUD 畫布參考像素一致
            }
            hudCam.transform.SetParent(flightEye.transform, false);
            hudCam.transform.localPosition = Vector3.zero;
            hudCam.transform.localRotation = Quaternion.identity;
            hudCam.fieldOfView = hudVerticalDegrees;
            hudCam.rect = new Rect(0f, 0f, Mathf.Clamp01(flightAreaWidth / RefWidth), 1f);
            hudCam.cullingMask = flightEye.cullingMask;
            hudCam.nearClipPlane = flightEye.nearClipPlane;
            hudCam.farClipPlane = flightEye.farClipPlane;
            hudCam.clearFlags = flightEye.clearFlags;
            hudCam.backgroundColor = flightEye.backgroundColor;
            return hudCam;
        }

        // ───────────────────────────── 介面畫布 ─────────────────────────────

        private void ScanCanvases()
        {
            nextScan = Time.unscaledTime + canvasScanInterval;
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas == fadeCanvas || !canvas.isRootCanvas || tracked.ContainsKey(canvas)) continue;
                if (canvas.renderMode == RenderMode.WorldSpace) continue;   // 原本就在 3D 空間的（例如人員頭上的標籤）不處理
                var t = new Tracked
                {
                    canvas = canvas,
                    originalParent = canvas.transform.parent,
                    hadParent = canvas.transform.parent != null,
                    backdrop = canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.planeDistance >= backdropMinDistance,
                    planeDistance = canvas.planeDistance,
                };
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = null;
                var rect = (RectTransform)canvas.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = new Vector2(RefWidth, RefHeight);
                tracked.Add(canvas, t);
            }

            ordered.Clear();
            var dead = new List<Canvas>();
            foreach (var pair in tracked)
            {
                var t = pair.Value;
                if (t.canvas == null) { dead.Add(pair.Key); continue; }
                if (t.hadParent && t.originalParent == null) { Destroy(t.canvas.gameObject); dead.Add(pair.Key); continue; }
                ordered.Add(t);
                PrepareGraphics(t);
            }
            foreach (var canvas in dead) { tracked.Remove(canvas); MR2FLYVR.HudCenters.Remove(canvas); }
            ordered.Sort((a, b) => a.canvas.sortingOrder.CompareTo(b.canvas.sortingOrder));
        }

        /// <summary>介面改用「永遠在最上層」的材質（背景牆除外），並放到 UI 圖層讓 VR 鏡頭看得到。</summary>
        private void PrepareGraphics(Tracked t)
        {
            t.canvas.GetComponentsInChildren(true, graphicBuffer);
            foreach (var g in graphicBuffer)
            {
                g.gameObject.layer = UILayer;
                if (t.backdrop) continue;
                // 鋪滿畫面的底圖與已登記的黑幕不畫（黑幕改由眼前的 VR 黑幕呈現，否則會在空間中留下一塊黑板）。
                // 用 CanvasRenderer 的透明度隱藏：不影響遊戲程式讀寫 color，也不影響黑幕的淡入淡出判斷
                if ((hideFullScreenBackdrops && IsFullScreenBackdrop(t.canvas, g)) || MR2FLYVR.Fades.Contains(g))
                {
                    g.canvasRenderer.SetAlpha(0f);
                    continue;
                }
                var material = g.material;
                if (material == g.defaultMaterial || (material != null && material.shader != null && material.shader.name == "UI/Default"))
                    g.material = onTopMaterial;
            }
            graphicBuffer.Clear();
            t.canvas.gameObject.layer = UILayer;
        }

        private readonly Vector3[] corners = new Vector3[4];

        private bool IsFullScreenBackdrop(Canvas canvas, Graphic g)
        {
            if (!(g is Image || g is RawImage) || g.GetComponent<Mask>() != null) return false;   // 遮罩底圖不能隱藏，否則子物件一起消失
            g.rectTransform.GetWorldCorners(corners);
            Transform root = canvas.transform;
            Vector3 size = root.InverseTransformPoint(corners[2]) - root.InverseTransformPoint(corners[0]);
            return Mathf.Abs(size.x) >= RefWidth * fullScreenRatio && Mathf.Abs(size.y) >= RefHeight * fullScreenRatio;
        }

        private void LayoutCanvases()
        {
            bool headLocked = mode == Mode.Flight && !paused && eye != null
                && (MR2FLYVR.FlightHudVisible || (drone != null && drone.IsFlying));
            float hudUnit = 2f * hudDistance * Mathf.Tan(hudVerticalDegrees * .5f * Mathf.Deg2Rad) / RefHeight;
            float panelUnit = 2f * panelDistance * Mathf.Tan(panelVerticalDegrees * .5f * Mathf.Deg2Rad) / RefHeight;
            int rank = 0;
            foreach (var t in ordered)
            {
                if (t.canvas == null) continue;
                var tr = t.canvas.transform;
                rank++;
                if (t.backdrop)
                {
                    Place(tr, panelAnchor, new Vector3(0f, 0f, t.planeDistance - panelDistance),
                        2f * t.planeDistance * Mathf.Tan(backdropVerticalDegrees * .5f * Mathf.Deg2Rad) / RefHeight);
                }
                else if (headLocked)
                {
                    MR2FLYVR.HudCenters.TryGetValue(t.canvas, out Vector2 center);
                    Place(tr, eye.transform, new Vector3(-center.x * hudUnit, -center.y * hudUnit, hudDistance - rank * .002f), hudUnit);
                }
                else
                {
                    Place(tr, panelAnchor, new Vector3(0f, 0f, -rank * .002f), panelUnit);
                }
            }
        }

        private static void Place(Transform canvas, Transform parent, Vector3 localPosition, float scale)
        {
            if (canvas.parent != parent) canvas.SetParent(parent, false);
            canvas.localPosition = localPosition;
            canvas.localRotation = Quaternion.identity;
            canvas.localScale = new Vector3(scale, scale, scale);
        }

        // ───────────────────────────── 淡入淡出 ─────────────────────────────

        private void UpdateFade()
        {
            Color color = Color.black;
            float alpha = 0f;
            for (int i = MR2FLYVR.Fades.Count - 1; i >= 0; i--)
            {
                var g = MR2FLYVR.Fades[i];
                if (g == null) { MR2FLYVR.Fades.RemoveAt(i); continue; }
                if (!g.isActiveAndEnabled) continue;
                float a = g.color.a * g.canvasRenderer.GetInheritedAlpha();
                if (a > alpha) { alpha = a; color = g.color; }
            }

            Camera active = mode == Mode.Flight ? eye : viewCam;
            if (fadeCanvas == null)
            {
                fadeCanvas = new GameObject("VR Fade", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
                fadeCanvas.renderMode = RenderMode.WorldSpace;
                fadeCanvas.sortingOrder = short.MaxValue;
                fadeCanvas.gameObject.layer = UILayer;
                ((RectTransform)fadeCanvas.transform).sizeDelta = new Vector2(100f, 100f);
                fadeImage = new GameObject("Fade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                fadeImage.gameObject.layer = UILayer;
                fadeImage.transform.SetParent(fadeCanvas.transform, false);
                var r = fadeImage.rectTransform;
                r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                fadeImage.raycastTarget = false;
                fadeImage.material = fadeMaterial;
            }
            fadeCanvas.gameObject.SetActive(alpha > .001f && active != null);
            if (!fadeCanvas.gameObject.activeSelf) return;
            Place(fadeCanvas.transform, active.transform, new Vector3(0f, 0f, .15f), .01f);   // 100x100 單位 × 0.01 = 1 公尺見方，距眼 15 公分，遠超出視野
            color.a = alpha;
            fadeImage.color = color;
        }
    }
}
