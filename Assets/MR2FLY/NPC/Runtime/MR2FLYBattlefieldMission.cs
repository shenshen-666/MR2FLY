using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYBattlefieldMission : MonoBehaviour
    {
        [Tooltip("沿用原場景的無人機；部署完成後才啟用，不修改它的飛行設定。")]
        [SerializeField] private MR2FLYDroneController drone;
        [Tooltip("部署及結算時使用的獨立場景攝影機。")]
        [SerializeField] private Camera briefingCamera;
        [Tooltip("現有戰場地形，俯視地圖和世界座標必須使用同一範圍。")]
        [SerializeField] private Terrain terrain;
        [Tooltip("從本場景實際拍攝的俯視地圖，左下角對應地形左下角。")]
        [SerializeField] private Texture2D deploymentMap;
        [Tooltip("任務作戰導演（10 種任務、車輛與人員生成）；留空時自動加在同一物件上。")]
        [SerializeField] private MR2FLYOperationDirector director;
        [Tooltip("可選目標外貌；人物目標任務會隨機挑一種，新增外貌資料及 Prefab 後加入此清單。")]
        [SerializeField] private MR2FLYNpcAppearance[] appearances;
        [Tooltip("反擊示意曳光線材質；目前僅表現警戒與反擊，不造成無人機受損。")]
        [SerializeField] private Material warningShotMaterial;
        [Tooltip("玩家點選位置周圍的隨機部署半徑，單位為公尺。")]
        [Min(10f)] [SerializeField] private float deploymentRadius = 85f;
        [Tooltip("起飛點與敵方路線任一點的最短距離（公尺）。")]
        [Min(0f)] [SerializeField] private float launchRouteClearance = 120f;
        [Tooltip("起飛點附近找可起飛地面的搜尋半徑（公尺）。")]
        [Min(1f)] [SerializeField] private float launchSearchRadius = 25f;
        [Tooltip("無人機起飛點與敵方出發點的最短水平距離，避免一起飛就被發現。")]
        [Min(50f)] [SerializeField] private float minimumDroneDistance = 250f;
        [Tooltip("沿用既有任務的爆炸判定半徑；範圍內逐一檢查所有 NPC。")]
        [Min(0.1f)] [SerializeField] private float explosionRadius = 15f;
        [Tooltip("完成主要目標（擊斃指定人物或摧毀指定物件）的分數；其他擊殺另計戰果加分。")]
        [SerializeField] private int targetScore = 100;
        [Tooltip("沿用原任務的爆炸特效 Prefab。")]
        [SerializeField] private GameObject explosionPrefab;
        [Tooltip("沿用原任務的爆炸特效尺寸倍率。")]
        [SerializeField] private float explosionEffectScale = 0.8f;
        [Tooltip("沿用原任務的爆炸特效存活秒數。")]
        [SerializeField] private float explosionEffectLifetime = 4.5f;
        [Tooltip("沿用原任務的爆炸音效。")]
        [SerializeField] private AudioClip explosionClip;
        [Tooltip("沿用原任務的爆炸音量。")]
        [Range(0,1)] [SerializeField] private float explosionVolume = 0.7f;
        [Tooltip("沿用原任務的俯衝速度。")]
        [SerializeField] private float strikeSpeed = 38.8889f;
        [Tooltip("沿用原任務的俯衝加速度。")]
        [SerializeField] private float strikeAcceleration = 35f;
        [Tooltip("沿用原任務的俯衝轉向反應速度。")]
        [SerializeField] private float strikeTurnResponsiveness = 2.4f;
        [Tooltip("沿用原任務的俯衝轉向角度上限。")]
        [SerializeField] private float strikeSteeringLimitDegrees = 45f;
        [Tooltip("沿用原任務的俯衝滑鼠靈敏度。")]
        [SerializeField] private float strikeAimMouseSensitivity = 0.01f;
        [Tooltip("沿用原任務的俯衝準心回正速度。")]
        [SerializeField] private float strikeAimReturnSpeed = 1.8f;
        [Tooltip("爆炸衝擊強度（速度變化 m/s）；炸死範圍內的人依距離被拋飛。")]
        [Min(0f)] [SerializeField] private float blastPower = 8f;
        [Tooltip("震倒範圍：爆炸半徑的幾倍內、但沒被炸死的人會被震倒後自行起身。")]
        [Min(1f)] [SerializeField] private float knockdownRange = 1.8f;
        [Tooltip("士兵與坦克是否能擊落無人機；關閉時射擊只作警示。")]
        [SerializeField] private bool droneCanBeShotDown = true;
        [Tooltip("無人機機體耐久；每次被擊中扣除下方傷害，歸零即任務失敗。")]
        [Min(1f)] [SerializeField] private float droneHitPoints = 100f;
        [Tooltip("每發命中造成的最小與最大傷害。")]
        [SerializeField] private Vector2 hitDamage = new Vector2(10f, 18f);
        [Tooltip("無人機速度達到此值（公尺／秒）時命中率減半；高速飛行較難被打中。")]
        [Min(1f)] [SerializeField] private float evasionSpeed = 14f;

        [System.Serializable]
        public struct MapLandmark
        {
            [Tooltip("部署地圖上顯示的地名。")]
            public string name;
            [Tooltip("地點的世界座標（只用 X、Z）；預設值取自營地擴建設定的四個營地中心。")]
            public Vector3 position;
        }
        [Header("部署地圖")]
        [Tooltip("部署地圖上標示的地點，依世界座標換算到地圖上的位置。")]
        [SerializeField] private MapLandmark[] mapLandmarks =
        {
            new MapLandmark { name = "北部哨站", position = new Vector3(-125,0,470) },
            new MapLandmark { name = "東部觀測區", position = new Vector3(465,0,145) },
            new MapLandmark { name = "補給營地", position = new Vector3(-110,0,-500) },
            new MapLandmark { name = "南部入口", position = new Vector3(-14,0,-620) },
        };
        public MapLandmark[] MapLandmarks => mapLandmarks;
        /// <summary>世界座標換算成部署地圖 UV（左下角 = 地形左下角）。</summary>
        public Vector2 WorldToMapUv(Vector3 world)
        {
            Vector3 local = world-terrain.GetPosition();
            return new Vector2(local.x/terrain.terrainData.size.x,local.z/terrain.terrainData.size.z);
        }

        [Header("開場過場")]
        [Tooltip("部署完成後先播放開場過場，再進入飛行。")]
        [SerializeField] private bool playIntroCinematic = true;
        [Tooltip("過場結束後先帶到本次任務目標，再拉遠飛回無人機、切入第一人稱（附身的感覺）。")]
        [SerializeField] private bool playFlightHandoff = true;
        [Tooltip("遊戲世界聲音恢復時（開始操控、離開暫停、回放）由靜音淡入的秒數，避免突然冒出一聲車輛引擎聲。")]
        [Range(0,3)] [SerializeField] private float worldAudioFadeSeconds = 1f;
        [Tooltip("開場配樂；鏡頭時間依此長度自動縮放。")]
        [SerializeField] private AudioClip introMusic;
        [Tooltip("開場配樂音量；過場播放中調整會立即生效。")]
        [Range(0,1)] [SerializeField] private float introMusicVolume = .7f;
        [Tooltip("標題上方小字。")]
        [SerializeField] private string introTitleKicker = "OPERATION";
        [Tooltip("主標（遊戲名稱 Operation: Rotor 的 ROTOR）。")]
        [SerializeField] private string introTitleMain = "ROTOR";
        [Tooltip("主標中以琥珀色強調的字母位置（從 0 起算；ROTOR 的 2 = 中間的 T）；-1 為不強調。")]
        [Min(-1)] [SerializeField] private int introTitleAccent = 2;
        [Tooltip("主標下方副標（等寬小字、兩側細線）。")]
        [SerializeField] private string introTitleSecondLine = "WARFARE";
        [Tooltip("主標字型（空白時使用 Big Shoulders Stencil）。")]
        [SerializeField] private Font introDisplayFont;
        [Tooltip("小字與地名字型（空白時使用思源黑體）。")]
        [SerializeField] private Font introBodyFont;
        [Tooltip("過場畫面曝光（EV）；播放中調整立即生效。")]
        [Range(-3,3)] [SerializeField] private float introExposure = -1f;
        [Tooltip("過場底片顆粒強度；播放中調整立即生效。")]
        [Range(0,1)] [SerializeField] private float introGrain = .26f;
        private bool introRunning;
        /// <summary>開場配樂音量；過場每一幀讀取，播放中在 Inspector 調整會立即生效。</summary>
        public float IntroMusicVolume => introMusicVolume*MR2FLYGameSettings.MusicVolume;
        public float IntroExposure => introExposure;
        public float IntroGrain => introGrain;
        private Vector3? resultFocus;   // 結算畫面背景：鏡頭繞此點緩慢旋轉

        private readonly List<MR2FLYNpcDutyAgent> roster = new List<MR2FLYNpcDutyAgent>();
        private MR2FLYBattlefieldUI ui;
        private Vector3 selectedCenter;
        private int operationIndex;
        private bool regionSelected;
        private float startedAt;
        private float droneHealth;
        private MR2FLYStrikeReplay replay;
        public MR2FLYStrikeReplay Replay => replay;
        private Rigidbody droneBody;
        public bool IsActive { get; private set; }
        public bool HasResult { get; private set; }
        public bool DroneShotDown { get; private set; }
        /// <summary>無人機擅離作戰區、違反軍令被防空飛彈擊落。</summary>
        public bool OrderViolation { get; private set; }
        public Terrain BattlefieldTerrain => terrain;
        private MR2FLYFlightBoundary boundary;
        public float DroneHealthFraction => droneHealth/droneHitPoints;
        public int DroneHits { get; private set; }
        public int ArmorRequests { get; private set; }
        /// <summary>主要目標已完成（人物擊斃、車輛或迫擊砲摧毀）。</summary>
        public bool TargetKilled { get; private set; }
        /// <summary>主要目標以外的敵兵陣亡數（含營區人員與坦克乘員，附帶戰果加分）。</summary>
        public int EnemyKills { get; private set; }
        /// <summary>敵方完成任務（任務失敗）。</summary>
        public bool OperationFailed { get; private set; }
        public int Score => (TargetKilled ? targetScore : 0) + EnemyKills * (director != null ? director.EscortBonus : 0);
        public MR2FLYOperationDirector Director => director;
        public MR2FLYOperation SelectedOperation => director != null && operationIndex >= 0 && operationIndex < director.Offered.Length ? director.Offered[operationIndex] : null;
        public MR2FLYNpcDutyAgent Target { get; private set; }
        public IReadOnlyList<MR2FLYNpcDutyAgent> Roster => roster;
        public MR2FLYDroneController Drone => drone;
        public MR2FLYNpcAppearance[] Appearances => appearances;
        /// <summary>簡報中選定的目標外觀（無人機 AI 以它建立外貌參考圖庫）。</summary>
        public MR2FLYNpcAppearance SelectedAppearance => director != null ? director.TargetAppearance : null;
        public float DeploymentRadius => deploymentRadius;
        public Vector2 DeploymentMapSize => new Vector2(terrain.terrainData.size.x,terrain.terrainData.size.z);
        public int TargetScore => targetScore;
        public Vector3 SelectedCenter => selectedCenter;
        public Material WarningShotMaterial => warningShotMaterial;
        public Camera BriefingCamera => briefingCamera;
        /// <summary>起飛點已標定且有效。</summary>
        public bool RegionSelected => regionSelected;
        public MR2FLYBattlefieldUI UI => ui;
        private MR2FLYMainMenu menu;

        private void Start()
        {
            director.CrewPatrolVehicles();     // 開場就在巡邏的坦克：裡面坐一名駕駛（隱藏）
            roster.AddRange(FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None));
            drone.gameObject.SetActive(false);
            briefingCamera.gameObject.SetActive(true);
            drone.StrikeImpact += ResolveImpact;
            if (director == null) director = GetComponent<MR2FLYOperationDirector>();
            if (director == null) director = gameObject.AddComponent<MR2FLYOperationDirector>();
            director.Shuffle(this,appearances);
            director.OperationCompleted += ResolveOperationComplete;
            ui = gameObject.AddComponent<MR2FLYBattlefieldUI>();
            ui.Build(this,deploymentMap,director);
            replay = gameObject.AddComponent<MR2FLYStrikeReplay>();
            replay.Initialize(this,briefingCamera);
            boundary = GetComponent<MR2FLYFlightBoundary>();
            if (boundary != null) boundary.SetArea(terrain);
            SelectOperation(0);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            // 重新載入場景時確保沒有殘留暫停狀態，並套用玩家設定（音量、AI 辨識）
            Time.timeScale = 1;
            AudioListener.pause = false;
            MR2FLYGameSettings.Apply();
            gameObject.AddComponent<MR2FLYPauseMenu>().Initialize(this);
            menu = gameObject.AddComponent<MR2FLYMainMenu>();
            menu.Initialize(this);
            if (MR2FLYMainMenu.SkipNextMenu) { MR2FLYMainMenu.SkipNextMenu = false; ShowDeployment(); }
            else menu.Show(true);
        }

        /// <summary>主選單「任務部署」：顯示部署畫面（選任務、標定起飛點）。</summary>
        public void ShowDeployment()
        {
            briefingCamera.gameObject.SetActive(true);
            ui.ShowPlanning();
        }

        /// <summary>部署畫面返回主選單（保留已選任務與起飛點）。</summary>
        public void BackToMenu()
        {
            if (IsActive || HasResult || introRunning) return;
            ui.HidePlanning();
            menu.Show(false);
        }

        /// <summary>
        /// 主選單「開始訓練」：沿用部署畫面的任務與起飛點直接出擊；尚未標定時自動找一個安全起飛點，
        /// 目前任務無法部署時依序改試其他任務。失敗時回傳原因。
        /// </summary>
        public bool QuickStart(out string problem)
        {
            problem = null;
            if (IsActive || HasResult || introRunning) { problem = "任務進行中"; return false; }
            int first = operationIndex;
            for (int n=0;n<director.Offered.Length;n++)
            {
                int index = (first+n)%director.Offered.Length;
                if (index != operationIndex) { regionSelected = false; SelectOperation(index); }
                if (!regionSelected && !AutoSelectLaunch()) { problem = "找不到安全的起飛點"; continue; }
                briefingCamera.gameObject.SetActive(true);
                if (BeginMission()) return true;
                problem = "目前任務無法部署";
            }
            return false;
        }

        /// <summary>在地圖上隨機找一個符合所有部署條件的起飛點並標定。</summary>
        /// <summary>目前選擇的任務索引（部署畫面手把切換任務用）。</summary>
        public int OperationIndex => operationIndex;
        /// <summary>部署畫面：自動找一個安全的起飛點並標定（手把 X）。</summary>
        public bool AutoSelectLaunchPoint() => !IsActive && !HasResult && !introRunning && AutoSelectLaunch();

        private bool AutoSelectLaunch()
        {
            for (int i=0;i<160;i++)
            {
                var uv = new Vector2(Random.Range(.08f,.92f),Random.Range(.08f,.92f));
                if (RegionProblem(uv,out _) != null) continue;
                SelectRegion(uv);
                if (regionSelected) return true;
            }
            return false;
        }

        /// <summary>返回主選單：重新載入場景（任務、人員與車輛全部重置）。</summary>
        public void ReturnToMainMenu()
        {
            MR2FLYMainMenu.SkipNextMenu = false;
            Reload();
        }

        private void OnDestroy() { if (drone != null) drone.StrikeImpact -= ResolveImpact; }

        private void Update()
        {
            if (HasResult && resultFocus.HasValue && (replay == null || !replay.IsPlaying)) OrbitResultCamera();
            // 結算畫面的手把操作：A 重新部署、B 返回主選單
            var pad = Gamepad.current;
            if (HasResult && ui.ResultVisible && pad != null)
            {
                if (pad.buttonSouth.wasPressedThisFrame) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Confirm); Restart(); return; }
                if (pad.buttonEast.wasPressedThisFrame) { MR2FLYUISound.Play(MR2FLYUISound.Cue.Select); ReturnToMainMenu(); return; }
            }
            if (!IsActive) return;
            bool strike = MR2FLYControls.Strike.IsPressed();   // 預設 Left Shift／手把 RT，可在設定中重新綁定
            if (strike && !drone.IsStrikeMode)
                drone.BeginStrike(strikeSpeed,strikeAcceleration,strikeTurnResponsiveness,strikeSteeringLimitDegrees,
                    strikeAimMouseSensitivity,strikeAimReturnSpeed);
            else if (!strike && drone.IsStrikeMode) drone.EndStrike();
            ui.SetFlight(Time.time-startedAt,drone.StrikeAimOffset);
            ui.SetOperationStatus(director.StatusText,director.Progress);
        }

        /// <summary>
        /// 遊戲世界的聲音（車輛、人員、槍砲、無人機）只在操控無人機（未暫停）與回放時聽得到；
        /// 主選單、部署、開場過場、結算期間以 AudioListener.pause 靜音。
        /// 介面音效、選單音樂、開場配樂與結算爆炸聲設定 ignoreListenerPause，不受影響。
        /// </summary>
        private void LateUpdate()
        {
            bool world = (IsActive && Time.timeScale > 0) || (replay != null && replay.IsPlaying);
            if (AudioListener.pause == world)
            {
                AudioListener.pause = !world;
                if (world) worldAudio = 0;   // 恢復時由靜音淡入：聆聽者剛從過場鏡頭換到無人機，第一瞬間的音量與都卜勒會很突兀
            }
            if (worldAudio < 1)
            {
                worldAudio = worldAudioFadeSeconds <= 0 ? 1 : Mathf.MoveTowards(worldAudio,1,Mathf.Min(Time.unscaledDeltaTime,1/30f)/worldAudioFadeSeconds);
                AudioListener.volume = MR2FLYGameSettings.MasterVolume*worldAudio*worldAudio;
            }
        }

        private float worldAudio = 1;

        /// <summary>選擇本局提供的第 index 個任務；地圖改顯示該任務的敵方路線。</summary>
        public void SelectOperation(int index)
        {
            if (IsActive || HasResult || introRunning || index < 0 || index >= director.Offered.Length) return;
            operationIndex = index;
            director.TryPlan(director.Offered[index],out var plan);
            ui.ShowOperation(index,director.Offered[index],plan);
            if (regionSelected) SelectRegion(WorldToMapUv(selectedCenter));   // 換任務後重新檢查起飛點距離
        }

        /// <summary>舊驗證工具使用的名稱，現在等同選任務。</summary>
        public void SelectAppearance(int index) => SelectOperation(index);

        /// <summary>在地圖上點選無人機起飛點：要有可起飛的地面，且離敵方出發點與路線夠遠。</summary>
        public void SelectRegion(Vector2 uv)
        {
            if (IsActive || HasResult) return;
            uv = new Vector2(Mathf.Clamp01(uv.x),Mathf.Clamp01(uv.y));
            string problem = RegionProblem(uv,out selectedCenter);
            regionSelected = problem == null;
            ui.ShowRegion(uv,regionSelected,regionSelected ? "起飛點已標定" : problem+" · 重新標定");
        }

        /// <summary>檢查地圖 UV 位置能否當起飛點；可以時回傳 null，否則回傳原因。</summary>
        private string RegionProblem(Vector2 uv,out Vector3 center)
        {
            center = terrain.transform.position + new Vector3(uv.x*terrain.terrainData.size.x,0,uv.y*terrain.terrainData.size.z);
            center.y = Height(center);
            string problem = null;
            var op = SelectedOperation;
            if (op != null && director.TryPlan(op,out var plan))
            {
                float nearest = float.MaxValue;
                Vector2 launch = new Vector2(center.x,center.z);
                foreach (var point in plan.Points) nearest = Mathf.Min(nearest,Vector2.Distance(new Vector2(point.x,point.z),launch));
                if (Vector2.Distance(new Vector2(plan.StartPoint.x,plan.StartPoint.z),launch)<minimumDroneDistance)
                    problem = $"離敵方出發點太近（需 {Mathf.RoundToInt(minimumDroneDistance)} m 以上）";
                else if (nearest<launchRouteClearance) problem = $"離敵方路線太近（需 {Mathf.RoundToInt(launchRouteClearance)} m 以上）";
            }
            if (problem == null && boundary != null && boundary.EdgeDistance(center)<boundary.SafeMargin+40f) problem = "太靠近作戰區邊界";
            if (problem == null && !TryLaunchPoint(center,out _)) problem = "沒有可起飛的地面";
            return problem;
        }

        private bool TryLaunchPoint(Vector3 center,out Vector3 position)
        {
            for (int i=0;i<40;i++)
            {
                Vector2 offset = i==0 ? Vector2.zero : Random.insideUnitCircle*launchSearchRadius;
                var p = center+new Vector3(offset.x,0,offset.y);
                p.y = Height(p)+.2f;
                if (!NavMesh.SamplePosition(p,out var ground,3f,NavMesh.AllAreas)) continue;
                p = ground.position+Vector3.up*2f;
                if (Physics.CheckSphere(p,1.5f,~0,QueryTriggerInteraction.Ignore)) continue;
                position = p;
                return true;
            }
            position = default;
            return false;
        }

        public bool BeginMission()
        {
            if (IsActive || HasResult || introRunning || !regionSelected || SelectedOperation == null) return false;
            if (!TryLaunchPoint(selectedCenter,out var dronePosition)) { ui.SetMessage("沒有可起飛的地面 · 重新標定",true); return false; }
            if (!director.Deploy(SelectedOperation,out string error))
            {
                ui.SetMessage(error+" · 請選擇其他任務",true);
                return false;
            }
            Target = director.TargetPerson;
            roster.AddRange(director.Members);
            if (playIntroCinematic)
            {
                introRunning = true;
                var intro = GetComponent<MR2FLYIntroCinematic>();
                if (intro == null) intro = gameObject.AddComponent<MR2FLYIntroCinematic>();
                intro.Initialize(this,briefingCamera,terrain,introMusic,introMusicVolume,
                    new[] { introTitleKicker, introTitleMain, introTitleSecondLine },
                    introDisplayFont != null ? introDisplayFont : MR2FLYFonts.Display,
                    introBodyFont != null ? introBodyFont : MR2FLYMissionHUD.CreateChineseFont(),introTitleAccent);
                // 從部署畫面按「部署」：先把部署畫面淡成黑再收起；從主選單快速出擊時畫面已是黑的
                bool fromDeployment = ui.PlanningVisible;
                StartCoroutine(intro.Play(() => StartHandoff(dronePosition),() => ui.HidePlanning(),fromDeployment));
            }
            else
            {
                ui.HidePlanning();
                StartHandoff(dronePosition);
            }
            return true;
        }

        /// <summary>
        /// 無人機起飛前是固定不動的，出生點原本在地面上方 2m 會懸在半空。
        /// 這裡以機體碰撞體（沒有就用模型）的最低點貼齊正下方的地面或物件頂面，按 T 從地面起飛。
        /// </summary>
        private void PlaceDroneOnGround()
        {
            var t = drone.transform;
            Physics.SyncTransforms();   // 剛搬過位置，碰撞體外框要先同步
            float bottom = float.MaxValue;
            foreach (var c in drone.GetComponentsInChildren<Collider>())
                if (c.enabled && !c.isTrigger) bottom = Mathf.Min(bottom,c.bounds.min.y);
            if (bottom == float.MaxValue)
                foreach (var r in drone.GetComponentsInChildren<Renderer>())
                    if (r.enabled && !(r is ParticleSystemRenderer)) bottom = Mathf.Min(bottom,r.bounds.min.y);
            if (bottom == float.MaxValue) return;
            float groundY = Height(t.position);
            foreach (var hit in Physics.RaycastAll(t.position+Vector3.up*3f,Vector3.down,8f,~0,QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(t) && hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() == null)
                    groundY = Mathf.Max(groundY,hit.point.y);
            drone.ResetForRound(t.position+Vector3.up*(groundY+.02f-bottom),t.rotation);
        }

        /// <summary>
        /// 無人機就位後播放銜接鏡頭（目標 → 拉遠飛回無人機），抵達才開始飛行。
        /// 銜接期間無人機鏡頭、聆聽者與控制都先關閉，飛行介面也不顯示。
        /// </summary>
        private void StartHandoff(Vector3 dronePosition)
        {
            introRunning = true;
            drone.gameObject.SetActive(true);
            // 無人機一開始就面向任務目標：銜接鏡頭由目標往後退回機身時不用轉身，玩家一接手就知道目標在前方
            Vector3 focus = director.FocusPoint;
            Vector3 toward = focus-dronePosition; toward.y = 0;
            float yaw = focus != Vector3.zero && toward.sqrMagnitude > 1 ? Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg : Random.Range(0,360f);
            drone.ResetForRound(dronePosition,Quaternion.Euler(0,yaw,0));
            PlaceDroneOnGround();
            var view = drone.ViewCamera;   // 與飛行介面相同的鏡頭（取它的位置與方向）
            if (!playFlightHandoff || view == null || focus == Vector3.zero)
            {
                introRunning = false;
                StartFlight();
                return;
            }
            var listeners = drone.GetComponentsInChildren<AudioListener>();   // 只關閉原本啟用的，抵達時再打開
            // 無人機上可能有多台鏡頭（VR 眼睛錨點），全部先關，否則會蓋掉銜接鏡頭的畫面
            var eyes = System.Array.FindAll(drone.GetComponentsInChildren<Camera>(),c => c.enabled);
            foreach (var c in eyes) c.enabled = false;
            drone.enabled = false;
            foreach (var l in listeners) l.enabled = false;
            briefingCamera.gameObject.SetActive(true);
            var op = SelectedOperation;
            string label = "任務目標　｜　"+(op != null && !string.IsNullOrEmpty(op.objectiveText) ? op.objectiveText : op != null ? op.title : "目標");
            var handoff = GetComponent<MR2FLYFlightHandoff>();
            if (handoff == null) handoff = gameObject.AddComponent<MR2FLYFlightHandoff>();
            StartCoroutine(handoff.Play(briefingCamera,() => director.FocusPoint,label,view,
                introBodyFont != null ? introBodyFont : MR2FLYMissionHUD.CreateChineseFont(),terrain,() =>
            {
                foreach (var c in eyes) c.enabled = true;
                drone.enabled = true;
                foreach (var l in listeners) l.enabled = true;
                introRunning = false;
                StartFlight();
            }));
        }

        private void StartFlight()
        {
            drone.gameObject.SetActive(true);
            briefingCamera.gameObject.SetActive(false);
            startedAt = Time.time;
            IsActive = true;
            droneHealth = droneHitPoints;
            droneBody = drone.GetComponent<Rigidbody>();
            ui.EnterFlight(SelectedOperation,director.Thumbnail(SelectedOperation),director.TargetAppearance);
            replay.BeginRecording();
            if (boundary != null) boundary.Begin(this,terrain,ui.FlightRoot,ui.UIFont);
            ui.SetDroneHealth(1,false);
            foreach (var npc in roster) npc.GetComponent<MR2FLYNpcAwareness>()?.Initialize(this);
            director.Begin();
        }

        public bool TryChooseGround(Vector3 center,float radius,out Vector3 result)
        {
            Vector3 min = terrain.transform.position;
            Vector3 max = min+terrain.terrainData.size;
            for (int i=0;i<80;i++)
            {
                Vector2 offset = Random.insideUnitCircle*radius;
                var p = center+new Vector3(offset.x,0,offset.y);
                if (p.x<min.x+3 || p.x>max.x-3 || p.z<min.z+3 || p.z>max.z-3) continue;
                p.y = Height(p)+0.2f;
                if (!NavMesh.SamplePosition(p,out var hit,2f,NavMesh.AllAreas)) continue;
                if (Vector2.Distance(new Vector2(hit.position.x,hit.position.z),new Vector2(center.x,center.z))>radius) continue;
                if (Physics.CheckCapsule(hit.position+Vector3.up*0.5f,hit.position+Vector3.up*1.5f,0.35f,~0,QueryTriggerInteraction.Ignore)) continue;
                result = hit.position;
                return true;
            }
            result = default;
            return false;
        }

        private float Height(Vector3 p) => terrain.SampleHeight(p)+terrain.transform.position.y;

        public void ResolveImpact(Vector3 position)
        {
            if (!IsActive) return;
            float elapsed = Time.time-startedAt;
            // 撞擊瞬間就決定傷亡與分數（回放不會改變結果），物理效果留到回放的撞擊時刻才發生
            var killed = new List<MR2FLYNpcDutyAgent>();
            var knocked = new List<MR2FLYNpcDutyAgent>();
            var destroyed = director.VehiclesDestroyedBy(position);
            foreach (var npc in roster)
            {
                if (npc == null || npc.IsDead) continue;
                float distance = Vector3.Distance(npc.transform.position,position);
                bool dies;
                if (npc.IsRiding) dies = npc.RidingVehicle.OccupantDies(npc,position,explosionRadius,destroyed.Contains(npc.RidingVehicle));
                else
                {
                    dies = distance<=explosionRadius;
                    // 彈藥車殉爆：殉爆半徑內的人一併陣亡
                    foreach (var v in destroyed) if (v.SecondaryBlastRadius>0 && Vector3.Distance(npc.transform.position,v.transform.position)<=v.SecondaryBlastRadius) dies = true;
                }
                if (dies)
                {
                    killed.Add(npc);
                    if (npc == Target) continue;          // 目標計入主要目標分數
                    EnemyKills++;          // 場上幾乎都是敵方：一律算戰果，不再扣分
                }
                else if (!npc.IsRiding && distance<=explosionRadius*knockdownRange) knocked.Add(npc);
            }
            TargetKilled = director.ObjectiveMet(position,killed,destroyed);
            bool mortarHit = director.MortarDestroyedBy(position,destroyed);
            var lookouts = new List<MR2FLYTowerLookout>();
            foreach (var lookout in FindObjectsByType<MR2FLYTowerLookout>(FindObjectsSortMode.None))
            {
                if (lookout.IsDead || Vector3.Distance(lookout.transform.position,position)>explosionRadius) continue;
                lookouts.Add(lookout);
                EnemyKills++;           // 哨塔瞭望員也算戰果
            }
            IsActive = false;
            HasResult = true;
            drone.StopForRoundEnd();
            drone.gameObject.SetActive(false);
            briefingCamera.gameObject.SetActive(true);
            ui.HideFlight();
            PlayExplosion2D(explosionVolume);   // 撞擊當下就聽得到爆炸；回放到撞擊時刻會再播一次現場聲
            replay.Play(position,() =>
            {
                foreach (var v in destroyed) v.Explode(position,blastPower);
                if (mortarHit) director.DestroyMortar(position);
                ApplyBlast(position,killed,knocked,lookouts);
            },() =>
            {
                BeginResultBackdrop(position);
                ui.ShowResult(TargetKilled,EnemyKills,Score,elapsed,TargetKilled ? null : "目標未清除　敵方任務仍在進行");
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            });
        }

        /// <summary>爆炸的實際效果：特效、聲音、炸死者布偶拋飛、外圈震倒、瞭望員倒下。</summary>
        private void ApplyBlast(Vector3 position,List<MR2FLYNpcDutyAgent> killed,List<MR2FLYNpcDutyAgent> knocked,List<MR2FLYTowerLookout> lookouts)
        {
            if (explosionPrefab != null)
            {
                var effect = Instantiate(explosionPrefab,position+Vector3.up*0.25f,Quaternion.identity);
                effect.transform.localScale *= explosionEffectScale;
                Destroy(effect,explosionEffectLifetime);
            }
            if (explosionClip != null) AudioSource.PlayClipAtPoint(explosionClip,briefingCamera.transform.position,explosionVolume);
            foreach (var npc in killed) npc.Kill(position,blastPower,explosionRadius*1.2f);
            foreach (var npc in knocked) npc.KnockDown(position,blastPower*.55f,explosionRadius*knockdownRange);
            foreach (var lookout in lookouts) lookout.Kill();
        }

        /// <summary>
        /// 一發射擊是否命中無人機：距離越遠、無人機飛得越快越難命中。命中時扣耐久，歸零即擊落。
        /// </summary>
        /// <summary>無人機目前速度（主砲預判用）。</summary>
        public Vector3 DroneVelocity => droneBody != null ? droneBody.linearVelocity : Vector3.zero;

        /// <summary>砲彈近炸：無人機在 radius 內受到傷害，越接近爆心越重（damage.x 邊緣～damage.y 正中）。</summary>
        public bool BlastDrone(Vector3 at,float radius,Vector2 damage,Vector3 shooter)
        {
            if (!IsActive || !drone.IsFlying) return false;
            float distance = Vector3.Distance(at,drone.transform.position);
            if (distance>radius) return false;
            DroneHits++;
            if (!droneCanBeShotDown) return true;
            droneHealth -= Mathf.Lerp(damage.y,damage.x,distance/radius);
            ui.DroneHit(Mathf.Max(0,DroneHealthFraction),shooter);
            if (droneHealth<=0) ResolveShotDown();
            return true;
        }

        /// <summary>小型爆炸特效（砲口火光、砲彈爆炸），沿用任務的爆炸 Prefab 縮小。</summary>
        public void SpawnBlastEffect(Vector3 position,float scale)
        {
            if (explosionPrefab == null) return;
            var effect = Instantiate(explosionPrefab,position,Quaternion.identity);
            effect.transform.localScale *= explosionEffectScale*scale;
            Destroy(effect,explosionEffectLifetime);
        }

        public bool TryHitDrone(Vector3 shooter,float baseChance,float maxRange)
        {
            if (!IsActive || !drone.IsFlying) return false;
            float distance = Vector3.Distance(shooter,drone.transform.position);
            if (distance>maxRange) return false;
            float speed = droneBody != null ? droneBody.linearVelocity.magnitude : 0;
            float chance = baseChance*(1-distance/maxRange)/(1+speed/evasionSpeed);
            if (Random.value>chance) return false;
            DroneHits++;
            if (!droneCanBeShotDown) return true;
            droneHealth -= Random.Range(hitDamage.x,Mathf.Max(hitDamage.x,hitDamage.y));
            ui.DroneHit(Mathf.Max(0,DroneHealthFraction),shooter);
            if (droneHealth<=0) ResolveShotDown();
            return true;
        }

        /// <summary>派出距離最近、可調動的坦克前往攔截；成功派遣回傳 true。</summary>
        public bool RequestArmor(Vector3 position)
        {
            if (!IsActive) return false;
            MR2FLYVehiclePatrol best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var tank in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None))
            {
                if (tank.IsIntercepting) return false; // 已有坦克在路上
                float distance = Vector3.Distance(tank.transform.position,position);
                if (distance<bestDistance && tank.CanIntercept) { best = tank; bestDistance = distance; }
            }
            if (best==null || !best.BeginIntercept(this,position)) return false;
            ArmorRequests++;
            return true;
        }

        /// <summary>
        /// 不受攝影機位置影響的爆炸聲（2D）。原本用 PlayClipAtPoint 放在簡報攝影機的舊位置，
        /// 攝影機接著被搬到現場後聲源留在遠處，撞擊當下幾乎聽不到。
        /// </summary>
        private void PlayExplosion2D(float volume) => PlayExplosion2D(explosionClip,volume);

        private void PlayExplosion2D(AudioClip clip,float volume)
        {
            if (clip == null) return;
            var go = new GameObject("Explosion Sound");
            var source = go.AddComponent<AudioSource>();
            source.clip = clip; source.spatialBlend = 0; source.volume = volume; source.playOnAwake = false;
            source.ignoreListenerPause = true;   // 撞擊／擊落當下的爆炸聲在結算畫面也要聽得到
            source.Play();
            Destroy(go,clip.length+.2f);
            // 無人機（原本的聽者）此時已關閉，確保簡報攝影機有聽者
            var listener = briefingCamera.GetComponent<AudioListener>();
            if (listener == null) listener = briefingCamera.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;
        }

        /// <summary>結算畫面背景：簡報攝影機對著爆炸點，結算期間緩慢繞行，半透明面板後透出現場。</summary>
        private void BeginResultBackdrop(Vector3 focus)
        {
            resultFocus = focus;
            briefingCamera.gameObject.SetActive(true);
            briefingCamera.enabled = true;
            var t = briefingCamera.transform;
            Vector3 offset = t.position-focus;
            if (offset.magnitude < 12f || offset.magnitude > 60f)
            {
                Vector3 flat = new Vector3(offset.x,0,offset.z);
                flat = flat.sqrMagnitude > .01f ? flat.normalized : Vector3.back;
                t.position = focus+flat*22f+Vector3.up*12f;
            }
            if (t.position.y < Height(t.position)+3f) t.position = new Vector3(t.position.x,Height(t.position)+3f,t.position.z);
            t.rotation = Quaternion.LookRotation(focus+Vector3.up-t.position);
        }

        private void OrbitResultCamera()
        {
            var t = briefingCamera.transform;
            Vector3 focus = resultFocus.Value;
            t.RotateAround(focus,Vector3.up,4f*Time.unscaledDeltaTime);
            t.rotation = Quaternion.LookRotation(focus+Vector3.up-t.position);
        }

        private void ResolveShotDown()
        {
            if (!IsActive) return;
            IsActive = false;
            HasResult = true;
            DroneShotDown = true;
            Vector3 position = drone.transform.position;
            var view = drone.GetComponentInChildren<Camera>();
            if (view != null) briefingCamera.transform.SetPositionAndRotation(view.transform.position-view.transform.forward*6+Vector3.up*3,Quaternion.LookRotation(position-(view.transform.position-view.transform.forward*6+Vector3.up*3)));
            drone.StopForRoundEnd();
            drone.gameObject.SetActive(false);
            briefingCamera.gameObject.SetActive(true);
            if (explosionPrefab != null)
            {
                var effect = Instantiate(explosionPrefab,position,Quaternion.identity);
                effect.transform.localScale *= explosionEffectScale*.5f;
                Destroy(effect,explosionEffectLifetime);
            }
            PlayExplosion2D(explosionVolume*.6f);
            BeginResultBackdrop(position);
            ui.ShowResult(false,EnemyKills,Score,Time.time-startedAt,"DRONE SHOT DOWN");
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 違反軍令：無人機擅離作戰區，被防空飛彈在空中擊毀。立刻聽到爆炸聲，接著播放攔截回放，
        /// 回放的命中瞬間才出現空中爆炸，最後顯示「任務失敗　違反軍令」結算。
        /// </summary>
        public void ResolveBoundaryViolation(Vector3 position,MR2FLYFlightBoundary source)
        {
            if (!IsActive) return;
            float elapsed = Time.time-startedAt;
            IsActive = false;
            HasResult = true;
            DroneShotDown = true;
            OrderViolation = true;
            drone.StopForRoundEnd();
            drone.gameObject.SetActive(false);
            briefingCamera.gameObject.SetActive(true);
            ui.HideFlight();
            PlayExplosion2D(source != null && source.ExplosionClip != null ? source.ExplosionClip : explosionClip,
                            source != null ? source.ExplosionVolume*.8f : explosionVolume);
            const string reason = "違反軍令　擅離作戰區域　無人機遭防空飛彈擊毀";
            replay.PlayInterception(position,source != null ? source.CreateMissileVisual : null,reason,
                () => { if (source != null) source.SpawnAirburst(position); },
                () =>
                {
                    BeginResultBackdrop(position);
                    ui.ShowResult(false,EnemyKills,Score,elapsed,reason);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                });
        }

        /// <summary>敵方完成任務（抵達、架設完成、觀測回報）：任務失敗，鏡頭帶到現場。</summary>
        private void ResolveOperationComplete(string reason,Vector3 position)
        {
            if (!IsActive) return;
            float elapsed = Time.time-startedAt;
            IsActive = false;
            HasResult = true;
            OperationFailed = true;
            drone.StopForRoundEnd();
            drone.gameObject.SetActive(false);
            ui.HideFlight();
            briefingCamera.gameObject.SetActive(true);
            briefingCamera.enabled = true;
            var listener = briefingCamera.GetComponent<AudioListener>();
            if (listener == null) listener = briefingCamera.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;
            briefingCamera.transform.position = position+new Vector3(18,12,-18);
            BeginResultBackdrop(position);
            ui.ShowResult(false,EnemyKills,Score,elapsed,"任務失敗　"+reason);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>結算或暫停選單的「重新部署」：重新載入場景後直接進入部署畫面（略過主選單）。</summary>
        public void Restart()
        {
            MR2FLYMainMenu.SkipNextMenu = true;
            Reload();
        }

        private void Reload()
        {
            Time.timeScale = 1;
            AudioListener.pause = false;
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(SceneManager.GetActiveScene().path,new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
#endif
        }
    }
}
