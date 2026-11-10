using System.Collections.Generic;
using Unity.InferenceEngine;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>AI 視覺追蹤到的一個人形。所有資料都來自影像像素、無人機自身姿態與地形高度圖。</summary>
    public sealed class AiVisionTrack
    {
        public int id;
        public string code;
        /// <summary>由框底部中心投射到地形得到的腳下位置估計。</summary>
        public Vector3 ground;
        public Vector3 velocity, samplePos;
        public float sampleTime = -1;
        /// <summary>AI 依外貌判定為任務目標（外觀相似度平均達門檻）。</summary>
        public bool isTarget;
        /// <summary>與目標參考圖庫的外觀相似度：累計值與次數（取平均，較舊的觀測會逐漸淡出）。</summary>
        public float similaritySum;
        public int similarityCount;
        public float Similarity => similarityCount > 0 ? similaritySum / similarityCount : 0f;
        public float seenAt;
        public int batch;
        /// <summary>依估計速度推算目前的腳下位置（偵測有延遲，移動中的人會落後）。</summary>
        public Vector3 Predict(float time) => ground+velocity*Mathf.Clamp(time-seenAt,0f,1.5f);
        /// <summary>人形框在畫面上的大小（螢幕像素）。</summary>
        public Vector2 screenSize;
        public float confidence, lastSeen, distance;
        public int hits;
        /// <summary>由框高與無人機姿態估計的身高（公尺）。</summary>
        public float height;
        /// <summary>最近一次偵測的 COCO 17 點骨架（感測影像像素，z 為可見度）。</summary>
        public Vector3[] keypoints;
        public string posture = "判讀中", pendingPosture;
        public bool Moving;
        public bool Confirmed;
    }

    /// <summary>
    /// 無人機 AI 視覺：以一台與飛行鏡頭同軸、視角較窄的感測鏡頭拍攝中央掃描圈，
    /// 交給 YOLOv8n-pose 模型找出人形與骨架，再追蹤其位置、移動與姿勢；並以 OSNet 比對外貌，認出任務目標。
    /// 不讀取任何人物物件、Tag 或名單；只使用影像、無人機自身姿態與地形高度。
    /// </summary>
    public sealed class MR2FLYAiVision : MonoBehaviour
    {
        [Tooltip("畫面中央掃描圈半徑（1080p 畫布像素）；感測鏡頭只拍這個範圍。")]
        [Range(40,400)] [SerializeField] private float scanRadius = 150f;
        [Tooltip("感測影像解析度（像素）。越高看得越遠，但每輪要推論的 640 區塊越多（1024 = 2x2 區塊、約 3.4 倍放大）。")]
        [Range(640,1600)] [SerializeField] private int sensorResolution = 1024;
        [Tooltip("每隔多少秒送一個 640 區塊給 AI 推論；一輪 4 個區塊。")]
        [Range(.02f,1f)] [SerializeField] private float inferenceInterval = .05f;
        [Tooltip("人形偵測的最低信心值（0–1）；越低越容易框到人，也越容易誤報。")]
        [Range(.1f,.9f)] [SerializeField] private float minConfidence = .4f;
        [Tooltip("同一個人需連續被偵測到幾次才確認並顯示名牌。")]
        [Range(1,10)] [SerializeField] private int confirmHits = 3;
        [Tooltip("人形多久沒被偵測到就移除追蹤（秒，另外自動加上一整輪區塊掃描的時間）。")]
        [Min(.1f)] [SerializeField] private float releaseDelay = .6f;
        [Tooltip("兩次偵測的腳下位置相距多少公尺以內視為同一人。")]
        [Min(.2f)] [SerializeField] private float matchDistance = 1.6f;
        [Tooltip("水平速度超過多少公尺/秒判定為移動中。")]
        [Min(.1f)] [SerializeField] private float movingSpeed = .6f;
        [Tooltip("骨架關鍵點的最低可見度，低於此值的點不用來判斷姿勢。")]
        [Range(.1f,.9f)] [SerializeField] private float keypointConfidence = .4f;
        [Tooltip("人形框高度低於同位置站立者的多少比例時判定為蹲姿。")]
        [Range(.4f,.95f)] [SerializeField] private float crouchRatio = .88f;
        [Tooltip("兩手腕水平間距小於肩寬的多少倍時判定為持槍（握槍時雙手靠攏約 0.6，自然垂手約 1.5）。")]
        [Range(.3f,1.5f)] [SerializeField] private float holdWristSpread = 1f;
        [Header("外貌辨識（任務目標）")]
        [Tooltip("與目標參考圖庫的平均外觀相似度達到多少即判定為任務目標（可行性測試：目標約 0.91，最像的其他人約 0.86）。")]
        [Range(.5f,.99f)] [SerializeField] private float targetSimilarity = .89f;
        [Tooltip("至少累積幾次外觀比對才下判斷（看越多次越準）。")]
        [Range(1,10)] [SerializeField] private int targetMinSamples = 3;
        [Tooltip("人形框在感測影像中至少多高（像素）才做外觀比對；太小時細節不足容易誤判。")]
        [Range(16,200)] [SerializeField] private float reidMinHeight = 40f;
        [Tooltip("參考圖庫的拍攝距離（公尺）與俯角（度），模擬無人機空拍視角。")]
        [SerializeField] private Vector2 galleryDistancePitch = new Vector2(25f,35f);

        private const float StandingHeight = 1.75f;
        private const int SimilarityWindow = 8;
        private MR2FLYReidEncoder encoder;
        private readonly List<float[]> gallery = new List<float[]>();
        private bool buildingGallery;

        /// <summary>目標參考圖庫已建立的外觀特徵數（供驗證使用）。</summary>
        public int GalleryCount => gallery.Count;
        /// <summary>參考圖庫是否建立完成（建立期間暫停掃描）。</summary>
        public bool GalleryReady => !buildingGallery;

        private const int Tile = MR2FLYPoseDetector.InputSize;
        private int SensorSize => sensorResolution;
        private MR2FLYPoseDetector detector;
        private Camera view, sensor;
        private RenderTexture sensorImage, tileImage;
        private int tileIndex;
        private Vector2 pendingTile;
        private float nextShot;
        private int nextId;
        private Vector3 shotPosition;
        private Quaternion shotRotation;
        private float shotTanHalf, shotScreenPerSensor, shotTime, cycleTime = .3f;
        private int batchId;
        private readonly List<AiVisionTrack> tracks = new List<AiVisionTrack>();

        /// <summary>目前追蹤中的人形（含尚未確認者）。</summary>
        public IReadOnlyList<AiVisionTrack> Tracks => tracks;
        /// <summary>1080p 畫布上的掃描圈半徑，等於感測鏡頭的拍攝範圍。</summary>
        public float SensorRadius => scanRadius;
        /// <summary>最近一次推論後偵測到的人形框數（供驗證使用）。</summary>
        public int LastDetectionCount { get; private set; }
        /// <summary>最近一次的感測影像（供驗證截圖）。</summary>
        public RenderTexture SensorImage => sensorImage;

        /// <param name="targetAppearance">簡報中的目標外觀；用來建立外貌參考圖庫。</param>
        public void Begin(Camera flightCamera,MR2FLYNpcAppearance targetAppearance)
        {
            view = flightCamera;
            tracks.Clear();
            if (encoder == null) encoder = new MR2FLYReidEncoder(Resources.Load<ModelAsset>("MR2FLY/AI/osnet"),
                SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.CPU);
            if (detector == null)
            {
                var model = Resources.Load<ModelAsset>("MR2FLY/AI/yolov8n-pose");
                detector = new MR2FLYPoseDetector(model,SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.CPU);
            }
            if (sensorImage == null)
            {
                sensorImage = new RenderTexture(SensorSize,SensorSize,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB) { name = "AI Sensor Image" };
                tileImage = new RenderTexture(Tile,Tile,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB) { name = "AI Sensor Tile" };
            }
            tileIndex = 0;
            if (sensor == null)
            {
                sensor = new GameObject("AI Sensor Camera").AddComponent<Camera>();
                sensor.enabled = false;
            }
            sensor.transform.SetParent(view.transform,false);
            StopAllCoroutines();
            StartCoroutine(BuildGallery(targetAppearance));
        }

        /// <summary>
        /// 目標外貌參考圖庫：把簡報中的目標外觀在地圖角落放一個分身，從 8 個方位以空拍視角拍攝，
        /// 經同一套 YOLO 框選與 OSNet 算出外觀特徵後移除分身。相當於任務簡報給的目標影像。
        /// </summary>
        private System.Collections.IEnumerator BuildGallery(MR2FLYNpcAppearance appearance)
        {
            gallery.Clear();
            if (appearance == null || appearance.Prefab == null || Terrain.activeTerrain == null) yield break;
            buildingGallery = true;
            while (detector.Busy) { detector.TryCollect(out _); yield return null; }
            var terrain = Terrain.activeTerrain;
            Vector3 spot = terrain.transform.position+new Vector3(12,0,12);
            spot.y = terrain.SampleHeight(spot)+terrain.transform.position.y;
            var model = Instantiate(appearance.Prefab,spot,Quaternion.identity);
            model.name = "AI Reference Double";
            foreach (var c in model.GetComponentsInChildren<Collider>()) c.enabled = false;
            yield return new WaitForSeconds(.6f);   // 讓待機動畫進入穩定姿勢

            var cam = new GameObject("AI Reference Camera").AddComponent<Camera>();
            cam.CopyFrom(view); cam.enabled = false; cam.fieldOfView = 12; cam.aspect = 1;
            var rt = new RenderTexture(Tile,Tile,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var tex = new Texture2D(Tile,Tile,TextureFormat.RGBA32,false);
            cam.targetTexture = rt;
            Vector3 chest = spot+Vector3.up*1.1f;
            for (int i=0;i<8;i++)
            {
                Vector3 dir = Quaternion.Euler(galleryDistancePitch.y,i*45f,0)*Vector3.forward;
                cam.transform.SetPositionAndRotation(chest-dir*galleryDistancePitch.x,Quaternion.LookRotation(dir));
                cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0,0,Tile,Tile),0,0); tex.Apply(); RenderTexture.active = null;
                var found = detector.Detect(tex,.3f);
                if (found.Count>0)
                {
                    var best = found[0];
                    foreach (var d in found) if (Vector2.Distance(d.box.center,Vector2.one*Tile*.5f)<Vector2.Distance(best.box.center,Vector2.one*Tile*.5f)) best = d;
                    gallery.Add(encoder.Embed(rt,best.box));
                }
                yield return null;
            }
            Destroy(tex); rt.Release(); Destroy(cam.gameObject); Destroy(model);
            buildingGallery = false;
        }

        // 在偵測框上做一次外觀比對，累積到該追蹤（只保留最近幾次的平均）。
        private void CompareAppearance(AiVisionTrack track,Rect box)
        {
            var e = encoder.Embed(sensorImage,box);
            float best = -1;
            foreach (var g in gallery) best = Mathf.Max(best,MR2FLYReidEncoder.Similarity(g,e));
            if (track.similarityCount>=SimilarityWindow)
            {
                track.similaritySum *= (SimilarityWindow-1f)/SimilarityWindow;
                track.similarityCount = SimilarityWindow-1;
            }
            track.similaritySum += best; track.similarityCount++;
            // 判定有遲滯，避免在門檻附近閃爍。
            float threshold = track.isTarget ? targetSimilarity-.02f : targetSimilarity;
            track.isTarget = track.similarityCount>=targetMinSamples && track.Similarity>=threshold;
        }

        /// <param name="canvasScale">畫布縮放（1080p 畫布像素轉螢幕像素）。</param>
        public void Tick(float canvasScale)
        {
            if (view == null || detector == null) return;
            if (detector.TryCollect(out var found,minConfidence)) Integrate(found);
            if (!buildingGallery && !detector.Busy && Time.time>=nextShot)
            {
                nextShot = Time.time+inferenceInterval;
                if (tileIndex == 0) Shoot(canvasScale);
                ScheduleTile(tileIndex);
                tileIndex = (tileIndex+1)%4;
            }
            Expire();
        }

        // 感測影像切成 2x2 個 640 區塊（彼此重疊），輪流送進模型；區塊座標為影像左上原點。
        private void ScheduleTile(int index)
        {
            float step = SensorSize-Tile;
            pendingTile = new Vector2(index%2*step,index/2*step);
            float s = (float)Tile/SensorSize;
            Graphics.Blit(sensorImage,tileImage,new Vector2(s,s),new Vector2(pendingTile.x/SensorSize,(SensorSize-pendingTile.y-Tile)/SensorSize));
            detector.Schedule(tileImage);
        }

        // 感測鏡頭與飛行鏡頭同位置同方向，只把視角縮到掃描圈大小。
        private void Shoot(float canvasScale)
        {
            sensor.CopyFrom(view);
            sensor.transform.SetPositionAndRotation(view.transform.position,view.transform.rotation);
            float circleScreen = scanRadius*2f*canvasScale;                   // 掃描圈直徑（螢幕像素）
            float viewTanHalf = Mathf.Tan(view.fieldOfView*.5f*Mathf.Deg2Rad);
            shotTanHalf = viewTanHalf*circleScreen/Screen.height;
            sensor.fieldOfView = 2f*Mathf.Atan(shotTanHalf)*Mathf.Rad2Deg;
            sensor.aspect = 1;
            sensor.targetTexture = sensorImage;
            sensor.enabled = false;
            sensor.Render();
            shotPosition = view.transform.position; shotRotation = view.transform.rotation;
            shotScreenPerSensor = circleScreen/SensorSize;
            if (shotTime>0) cycleTime = Mathf.Lerp(cycleTime,Time.time-shotTime,.5f);
            shotTime = Time.time;
        }

        private void Integrate(List<PoseDetection> found)
        {
            LastDetectionCount = found.Count;
            // 偵測結果反映的是拍攝當下的畫面，時間以拍攝時刻計算。
            float now = shotTime;
            int batch = ++batchId;
            foreach (var raw in found)
            {
                var d = ToSensor(raw);
                if (!GroundPoint(new Vector2(d.box.center.x,d.box.yMax),out Vector3 ground)) continue;
                AiVisionTrack best = null; float bestDistance = matchDistance;
                foreach (var t in tracks)
                {
                    if (t.batch==batch) continue;
                    Vector3 predicted = t.Predict(now);
                    float gap = Vector2.Distance(new Vector2(predicted.x,predicted.z),new Vector2(ground.x,ground.z));
                    if (gap<bestDistance) { bestDistance = gap; best = t; }
                }
                if (best == null)
                {
                    best = new AiVisionTrack { id = ++nextId, ground = ground, lastSeen = now };
                    best.code = ((best.id*37+13)%90+10).ToString("00");
                    tracks.Add(best);
                }
                // 速度每 0.3 秒以上取樣一次（同一人可能在相鄰區塊連續被偵測，間隔太短會放大抖動）。
                if (best.sampleTime<0) { best.samplePos = ground; best.sampleTime = now; }
                else if (now-best.sampleTime>=.3f)
                {
                    Vector3 v = (ground-best.samplePos)/(now-best.sampleTime); v.y = 0;
                    best.velocity = Vector3.Lerp(best.velocity,v,.5f);
                    best.samplePos = ground; best.sampleTime = now;
                }
                best.ground = ground;
                best.lastSeen = Mathf.Max(best.lastSeen,now);
                best.seenAt = now;
                best.batch = batch;
                best.hits++;
                best.confidence = d.confidence;
                best.screenSize = d.box.size*shotScreenPerSensor;
                best.distance = Vector3.Distance(shotPosition,ground+Vector3.up*1f);
                best.Moving = best.velocity.magnitude>movingSpeed;
                best.keypoints = d.keypoints;
                // 依無人機自身姿態算出「站立的人在此處應有多高」，與實際框高比較，得出身高與蹲姿。
                float expected = SensorY(ground)-SensorY(ground+Vector3.up*StandingHeight);
                float ratio = expected>1f ? d.box.height/expected : 1f;
                best.height = best.hits<=1 ? ratio*StandingHeight : Mathf.Lerp(best.height,ratio*StandingHeight,.3f);
                UpdatePosture(best,Classify(d.keypoints,ratio));
                if (best.hits>=confirmHits) best.Confirmed = true;
                // 每批只做一次外觀比對（同步推論較耗時），優先比對過最少次的人。
                if (gallery.Count>0 && best.Confirmed && d.box.height>=reidMinHeight &&
                    (reidTrack == null || best.similarityCount<reidTrack.similarityCount)) { reidTrack = best; reidBox = d.box; }
            }
            if (reidTrack != null) CompareAppearance(reidTrack,reidBox);
            reidTrack = null;
        }

        private AiVisionTrack reidTrack;
        private Rect reidBox;

        // 區塊座標轉回整張感測影像座標。
        private PoseDetection ToSensor(PoseDetection d)
        {
            d.box.position += pendingTile;
            var k = new Vector3[d.keypoints.Length];
            for (int i=0;i<k.Length;i++) k[i] = d.keypoints[i]+(Vector3)pendingTile;
            d.keypoints = k;
            return d;
        }

        private void Expire()
        {
            float now = Time.time;
            // 一個人可能只出現在其中一個區塊，兩次偵測之間至少隔一整輪掃描；幀率低時一輪會變長。
            tracks.RemoveAll(t=>now-t.lastSeen>releaseDelay+cycleTime);
        }

        // 姿勢需連續兩次判讀一致才更新，避免單張影像誤判造成閃爍。
        private static void UpdatePosture(AiVisionTrack track,string label)
        {
            if (label == null) return;
            if (label==track.posture) { track.pendingPosture = null; return; }
            if (label==track.pendingPosture || track.posture=="判讀中") { track.posture = label; track.pendingPosture = null; }
            else track.pendingPosture = label;
        }

        // 由 COCO 17 點骨架判斷姿勢（影像座標，y 向下）。
        private string Classify(Vector3[] k,float heightRatio)
        {
            bool Seen(int i) => k[i].z>=keypointConfidence;
            Vector2? Mid(int a,int b)
            {
                if (Seen(a) && Seen(b)) return ((Vector2)k[a]+(Vector2)k[b])*.5f;
                if (Seen(a)) return k[a]; if (Seen(b)) return k[b];
                return null;
            }
            // 人形明顯比同位置站立的人矮：蹲姿（從斜上方看時骨架比例會被壓縮，改用實際高度比較）。
            if (heightRatio<crouchRatio) return "蹲姿";
            var shoulder = Mid(5,6); var hip = Mid(11,12);
            if (shoulder == null || hip == null) return "站立";
            float torso = Mathf.Max(2f,hip.Value.y-shoulder.Value.y);
            // 雙手在身前靠攏（握槍）：兩手腕間距明顯小於肩寬；自然垂手時手腕在肩寬外側。
            if (!Seen(9) || !Seen(10) || !Seen(5) || !Seen(6)) return "站立";
            float shoulders = Mathf.Max(Mathf.Abs(k[5].x-k[6].x),torso*.3f);
            float spread = Mathf.Abs(k[9].x-k[10].x)/shoulders;
            float lift = Mathf.Min(k[9].y,k[10].y)-shoulder.Value.y;
            return spread<holdWristSpread && lift<torso*1.1f ? "持槍" : "站立";
        }

        // 世界座標在拍攝當下感測影像中的 y 像素（左上原點）。
        private float SensorY(Vector3 world)
        {
            Vector3 local = Quaternion.Inverse(shotRotation)*(world-shotPosition);
            return (1f-local.y/Mathf.Max(.01f,local.z)/shotTanHalf)*SensorSize*.5f;
        }

        // 把感測影像上的像素沿拍攝當下的視線投射到地形上（地形高度圖屬於任務地圖資料）。
        private bool GroundPoint(Vector2 pixel,out Vector3 point)
        {
            point = default;
            float x = (pixel.x/SensorSize*2f-1f)*shotTanHalf;
            float y = (1f-pixel.y/SensorSize*2f)*shotTanHalf;
            var ray = new Ray(shotPosition,shotRotation*new Vector3(x,y,1).normalized);
            float best = float.MaxValue;
            foreach (var terrain in Terrain.activeTerrains)
            {
                var collider = terrain != null ? terrain.GetComponent<TerrainCollider>() : null;
                if (collider != null && collider.Raycast(ray,out var hit,2000f) && hit.distance<best) { best = hit.distance; point = hit.point; }
            }
            return best<float.MaxValue;
        }

        private void OnDestroy()
        {
            detector?.Dispose();
            if (sensorImage != null) sensorImage.Release();
            if (tileImage != null) tileImage.Release();
            encoder?.Dispose();
        }
    }
}
