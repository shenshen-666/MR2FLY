using UnityEngine;
using UnityEngine.UI;
using static MR2FLY.NPC.MR2FLYMenuKit;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 飛行畫面右側欄的兩個第三人稱監看畫面：
    ///   CAM 01 追蹤視角：跟在無人機後上方，看清楚機體動作；
    ///   CAM 02 戰術俯瞰：高空斜俯，同時框住無人機與任務目標，記錄整場行動。
    /// 兩台攝影機不常駐渲染，以較低的更新率輪流 Render 到小尺寸貼圖，降低畫面負擔。
    /// </summary>
    public sealed class MR2FLYDroneFeeds : MonoBehaviour
    {
        [Header("畫質與效能")]
        [Tooltip("每個監看畫面每秒更新幾次；越高越流暢但越耗效能。")]
        [Range(5,60)] [SerializeField] private float framesPerSecond = 15f;
        [Tooltip("監看畫面貼圖寬度（像素，高度依 16:9）；越大越清楚但越耗效能。")]
        [Range(256,1280)] [SerializeField] private int textureWidth = 640;
        [Tooltip("監看畫面是否渲染陰影；開啟較立體但較耗效能。")]
        [SerializeField] private bool shadows = false;
        [Header("CAM 01 追蹤視角")]
        [Tooltip("追蹤鏡頭在無人機後方的距離（公尺）。")]
        [Range(1.5f,40)] [SerializeField] private float chaseDistance = 2.6f;
        [Tooltip("追蹤鏡頭高於無人機的高度（公尺）。")]
        [Range(0,20)] [SerializeField] private float chaseHeight = 1f;
        [Tooltip("追蹤鏡頭的跟隨平滑時間（秒）；越大越平穩、越落後。")]
        [Range(.02f,1)] [SerializeField] private float chaseSmoothing = .22f;
        [Tooltip("追蹤鏡頭視角（度）。")]
        [Range(20,90)] [SerializeField] private float chaseFov = 50f;
        [Header("CAM 02 戰術俯瞰")]
        [Tooltip("俯瞰鏡頭與畫面中心的最近／最遠距離（公尺）；依無人機與目標的距離自動拉遠，讓兩者都在畫面內。")]
        [SerializeField] private Vector2 overwatchDistance = new Vector2(90,1400);
        [Tooltip("俯瞰鏡頭的俯角（度）。")]
        [Range(20,89)] [SerializeField] private float overwatchPitch = 52f;
        [Tooltip("俯瞰鏡頭左右擺動幅度（度）；鏡頭基本上與「無人機—目標」連線垂直，讓兩者橫向排開。")]
        [Range(0,60)] [SerializeField] private float overwatchSway = 18f;
        [Tooltip("俯瞰畫面是否關閉距離霧；遠距拍攝時開霧會整片泛白。")]
        [SerializeField] private bool overwatchWithoutFog = true;
        [Tooltip("俯瞰鏡頭視角（度）。")]
        [Range(20,90)] [SerializeField] private float overwatchFov = 42f;
        [Header("效能")]
        [Tooltip("追蹤畫面渲染時使用的 LOD 偏移（數值越小越早換成低面數模型）；監看畫面很小，不需要主畫面的細節。")]
        [Range(.1f,2)] [SerializeField] private float chaseLodBias = .6f;
        [Tooltip("俯瞰畫面渲染時使用的 LOD 偏移；遠距俯瞰看得到整張地圖，壓低可大幅減少繪製量。")]
        [Range(.05f,2)] [SerializeField] private float overwatchLodBias = .15f;
        [Tooltip("追蹤畫面的最遠可視距離（公尺）。")]
        [Range(100,2500)] [SerializeField] private float chaseFarClip = 450f;

        private sealed class Feed
        {
            public Camera camera;
            public RenderTexture texture;
            public RawImage image;
            public Text readout, offline;
            public RectTransform droneMarker, targetMarker;
            public Image rec;
            public Vector3 velocity;
            public bool placed;
        }

        private MR2FLYBattlefieldMission mission;
        private Camera view;
        private Feed chase, overwatch;
        private float nextRender, orbitYaw, lastSpeedTime;
        private bool turn, running;
        private Vector3 lastDronePosition, chaseForward = Vector3.forward;
        private float speed;

        public const float FeedWidth = 430, FeedHeight = 242;

        /// <summary>在側欄 parent 中建立兩個監看面板；top 為第一個面板的上緣（parent 的中心座標）。</summary>
        public void Build(Transform parent,float top,MR2FLYBattlefieldMission owner)
        {
            mission = owner;
            chase = BuildPanel(parent,top,"01","追蹤視角",false);
            overwatch = BuildPanel(parent,top-FeedHeight-30-26,"02","戰術俯瞰",true);
        }

        private Feed BuildPanel(Transform parent,float top,string code,string title,bool showDrone)
        {
            var feed = new Feed();
            float left = -FeedWidth*.5f;
            // 標題列：CAM 編號、名稱，右側「第三人稱」標籤與閃爍的錄影燈
            float headerY = top-15;
            var codeText = Label("CAM "+code,parent,new Vector2(left+40,headerY),new Vector2(80,26),15,MR2FLYFonts.Mono);
            codeText.color = Yellow;
            Label(title,parent,new Vector2(left+76+90,headerY),new Vector2(180,30),20,MR2FLYFonts.Heading);
            var tag = Frame("Third Person Tag",parent,new Vector2(FeedWidth*.5f-62,headerY),new Vector2(96,24),Alpha(Signal,.14f),Alpha(Signal,.7f));
            Label("第三人稱",tag.transform,Vector2.zero,new Vector2(96,24),14,MR2FLYFonts.Heading,TextAnchor.MiddleCenter).color = Signal;
            feed.rec = MR2FLYMenuKit.Panel("Rec",parent,new Vector2(FeedWidth*.5f-122,headerY),new Vector2(9,9),Red);

            // 畫面
            float imageY = top-30-FeedHeight*.5f;
            var frame = Frame("Feed Frame",parent,new Vector2(0,imageY),new Vector2(FeedWidth+6,FeedHeight+6),Color.black,Line);
            feed.image = new GameObject("Feed "+code,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            feed.image.transform.SetParent(parent,false);
            Place(feed.image.rectTransform,new Vector2(0,imageY),new Vector2(FeedWidth,FeedHeight));
            feed.image.raycastTarget = false;
            feed.image.color = Color.white;
            Corners(feed.image.transform,new Vector2(FeedWidth,FeedHeight),Alpha(White,.7f),14);
            feed.offline = Label("監看畫面已關閉\n設定 › 一般",feed.image.transform,Vector2.zero,new Vector2(FeedWidth,80),18,MR2FLYFonts.Body,TextAnchor.MiddleCenter);
            feed.offline.color = Muted;
            feed.offline.gameObject.SetActive(false);
            // 畫面上的標記：無人機（黃色菱形）與任務目標（紅色方框）
            if (showDrone) feed.droneMarker = Marker(feed.image.transform,"UAV",Yellow,true);
            feed.targetMarker = Marker(feed.image.transform,"目標",Red,false);
            // 左下讀數（深色底條，在亮色地面上也看得清楚）
            var strip = MR2FLYMenuKit.Panel("Readout Strip",feed.image.transform,new Vector2(0,-FeedHeight*.5f+13),new Vector2(FeedWidth,26),new Color(0,0,0,.55f));
            feed.readout = Label("",strip.transform,new Vector2(0,0),new Vector2(FeedWidth-20,26),14,MR2FLYFonts.Body);
            feed.readout.color = White;
            feed.texture = new RenderTexture(textureWidth,Mathf.RoundToInt(textureWidth*9f/16f),24) { name = "Feed "+code, antiAliasing = 1 };
            feed.image.texture = feed.texture;

            var cameraObject = new GameObject("Third Person Cam "+code,typeof(Camera));
            feed.camera = cameraObject.GetComponent<Camera>();
            feed.camera.enabled = false;
            feed.camera.targetTexture = feed.texture;
            feed.camera.allowHDR = false; feed.camera.allowMSAA = false;
            feed.camera.nearClipPlane = .3f; feed.camera.farClipPlane = 2500;
            feed.camera.cullingMask = ~(1<<5);   // 不拍介面圖層
            var data = cameraObject.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (data == null) data = cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false; data.renderShadows = shadows;
            cameraObject.SetActive(false);
            return feed;
        }

        private static RectTransform Marker(Transform parent,string text,Color tint,bool diamond)
        {
            var root = Root("Marker "+text,parent,Vector2.zero,new Vector2(18,18));
            var box = Frame("Shape",root,Vector2.zero,new Vector2(16,16),Color.clear,tint,2);
            if (diamond) box.rectTransform.localRotation = Quaternion.Euler(0,0,45);
            var label = Label(text,root,new Vector2(0,18),new Vector2(60,20),13,MR2FLYFonts.Heading,TextAnchor.MiddleCenter);
            label.color = tint;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0,0,0,.9f); outline.effectDistance = new Vector2(1,-1);
            root.gameObject.SetActive(false);
            return root;
        }

        public void Begin(Camera flightCamera)
        {
            view = flightCamera;
            chase.camera.farClipPlane = chaseFarClip;
            running = true;
            chase.placed = overwatch.placed = false;
            lastDronePosition = mission.Drone.transform.position;
            orbitYaw = Random.Range(0,360f);
            foreach (var feed in new[] { chase, overwatch })
            {
                feed.camera.gameObject.SetActive(true);
                feed.camera.fieldOfView = feed == chase ? chaseFov : overwatchFov;
                feed.camera.clearFlags = view.clearFlags; feed.camera.backgroundColor = view.backgroundColor;
            }
        }

        public void End()
        {
            running = false;
            if (chase == null) return;
            chase.camera.gameObject.SetActive(false);
            overwatch.camera.gameObject.SetActive(false);
        }

        /// <summary>每幀由 MR2FLYBattlefieldUI 呼叫：移動鏡頭、更新標記與讀數，到時間就渲染其中一個畫面。</summary>
        public void Tick()
        {
            if (!running || mission == null || mission.Drone == null) return;
            bool on = MR2FLYGameSettings.ThirdPersonFeeds;
            foreach (var feed in new[] { chase, overwatch })
            {
                feed.offline.gameObject.SetActive(!on);
                feed.image.color = on ? Color.white : new Color(.12f,.14f,.15f,1);
                feed.rec.enabled = on && Mathf.Repeat(Time.unscaledTime,1.2f)<.7f;
            }
            if (!on || Time.timeScale <= 0) return;

            var drone = mission.Drone.transform;
            float dt = Time.deltaTime;
            if (Time.time-lastSpeedTime > .25f)
            {
                speed = Vector3.Distance(drone.position,lastDronePosition)/Mathf.Max(.001f,Time.time-lastSpeedTime);
                lastDronePosition = drone.position; lastSpeedTime = Time.time;
            }
            MoveChase(drone.position,dt);
            Vector3 target = mission.Director != null ? mission.Director.FocusPoint : drone.position;
            bool hasTarget = target != Vector3.zero;
            MoveOverwatch(drone.position,hasTarget ? target : drone.position,dt);

            float agl = drone.position.y-Ground(drone.position);
            chase.readout.text = $"高度 {Mathf.Max(0,agl):0} m　　速度 {speed*3.6f:0} km/h";
            overwatch.readout.text = hasTarget ? $"無人機 → 目標 {Vector3.Distance(drone.position,target):0} m" : "搜索中";
            Mark(chase,drone.position,hasTarget,target);
            Mark(overwatch,drone.position,hasTarget,target);

            // 兩台輪流渲染：總更新率 = 每台 framesPerSecond × 2
            if (Time.unscaledTime >= nextRender)
            {
                nextRender = Time.unscaledTime+.5f/framesPerSecond;
                var feed = turn ? overwatch : chase;
                bool fog = RenderSettings.fog;
                float lodBias = QualitySettings.lodBias;
                if (feed == overwatch && overwatchWithoutFog) RenderSettings.fog = false;   // 只在這次渲染關霧，立即還原
                // 監看畫面只有 430x242：渲染當下改用較低的 LOD 偏移（較早換低面數／剔除小物件），渲染完立即還原
                QualitySettings.lodBias = feed == overwatch ? overwatchLodBias : chaseLodBias;
                feed.camera.Render();
                QualitySettings.lodBias = lodBias;
                RenderSettings.fog = fog;
                turn = !turn;
            }
        }

        private void MoveChase(Vector3 drone,float dt)
        {
            var t = chase.camera.transform;
            Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward,Vector3.up);
            if (forward.sqrMagnitude > .01f) chaseForward = forward.normalized;
            Vector3 desired = drone-chaseForward*chaseDistance+Vector3.up*chaseHeight;
            desired.y = Mathf.Max(desired.y,Ground(desired)+1.5f);   // 不鑽進地面
            t.position = chase.placed ? Vector3.SmoothDamp(t.position,desired,ref chase.velocity,chaseSmoothing,Mathf.Infinity,dt) : desired;
            chase.placed = true;
            t.rotation = Quaternion.LookRotation(drone+chaseForward*1.5f-t.position,Vector3.up);
        }

        private void MoveOverwatch(Vector3 drone,Vector3 target,float dt)
        {
            var t = overwatch.camera.transform;
            orbitYaw += dt;
            Vector3 center = (drone+target)*.5f;
            Vector3 line = new Vector3(target.x-drone.x,0,target.z-drone.z);
            float span = line.magnitude;
            // 鏡頭方向與連線垂直（兩者在畫面中左右排開），再小幅左右擺動增加動態
            float lineYaw = span > 1 ? Mathf.Atan2(line.x,line.z)*Mathf.Rad2Deg : orbitYaw*10;
            float yaw = lineYaw+90+Mathf.Sin(orbitYaw*.25f)*overwatchSway;
            float halfHorizontal = Mathf.Atan(Mathf.Tan(overwatch.camera.fieldOfView*.5f*Mathf.Deg2Rad)*overwatch.camera.aspect);
            float distance = Mathf.Clamp((span*.5f+90)/Mathf.Tan(halfHorizontal),overwatchDistance.x,overwatchDistance.y);
            Vector3 direction = Quaternion.Euler(overwatchPitch,yaw,0)*Vector3.forward;
            Vector3 desired = center-direction*distance;
            desired.y = Mathf.Max(desired.y,Ground(desired)+20f);
            bool placed = overwatch.placed;
            t.position = placed ? Vector3.SmoothDamp(t.position,desired,ref overwatch.velocity,.6f,Mathf.Infinity,dt) : desired;
            overwatch.placed = true;
            overwatch.camera.farClipPlane = distance*1.8f+300f;   // 只看到畫面範圍附近，遠方山脈外的物件不用剔除計算
            t.rotation = Quaternion.Slerp(t.rotation,Quaternion.LookRotation(center-t.position,Vector3.up),placed ? 1-Mathf.Exp(-4*dt) : 1);
        }

        private void Mark(Feed feed,Vector3 drone,bool hasTarget,Vector3 target)
        {
            if (feed.droneMarker != null) PlaceMarker(feed,feed.droneMarker,drone+Vector3.up*.5f);
            if (hasTarget) PlaceMarker(feed,feed.targetMarker,target+Vector3.up*1.8f);
            else feed.targetMarker.gameObject.SetActive(false);
        }

        private static void PlaceMarker(Feed feed,RectTransform marker,Vector3 world)
        {
            Vector3 v = feed.camera.WorldToViewportPoint(world);
            bool show = v.z > 0 && v.x > .02f && v.x < .98f && v.y > .12f && v.y < .95f;   // 下緣讓出讀數條
            marker.gameObject.SetActive(show);
            if (show) marker.anchoredPosition = new Vector2((v.x-.5f)*FeedWidth,(v.y-.5f)*FeedHeight);
        }

        private float Ground(Vector3 p)
        {
            var terrain = mission.BattlefieldTerrain;
            return terrain != null ? terrain.SampleHeight(p)+terrain.transform.position.y : 0;
        }

        private void OnDestroy()
        {
            foreach (var feed in new[] { chase, overwatch })
            {
                if (feed == null) continue;
                if (feed.camera != null) Destroy(feed.camera.gameObject);
                if (feed.texture != null) feed.texture.Release();
            }
        }
    }
}
