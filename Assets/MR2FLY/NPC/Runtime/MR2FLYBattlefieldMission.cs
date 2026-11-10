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
        [Tooltip("可選目標外貌；新增外貌資料及 Prefab 後加入此清單。")]
        [SerializeField] private MR2FLYNpcAppearance[] appearances;
        [Tooltip("反擊示意曳光線材質；目前僅表現警戒與反擊，不造成無人機受損。")]
        [SerializeField] private Material warningShotMaterial;
        [Tooltip("玩家點選位置周圍的隨機部署半徑，單位為公尺。")]
        [Min(10f)] [SerializeField] private float deploymentRadius = 85f;
        [Tooltip("無人機與目標的最短水平出生距離，避免直接看到目標。")]
        [Min(50f)] [SerializeField] private float minimumDroneDistance = 250f;
        [Tooltip("沿用既有任務的爆炸判定半徑；範圍內逐一檢查所有 NPC。")]
        [Min(0.1f)] [SerializeField] private float explosionRadius = 15f;
        [Tooltip("擊殺指定目標的分數；目標擊殺即成功，誤殺另外扣分。")]
        [SerializeField] private int targetScore = 100;
        [Tooltip("每名非指定目標死亡所扣的分數。")]
        [Min(0)] [SerializeField] private int collateralPenalty = 30;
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
        [Tooltip("指定目標的個性；預設膽小：一點動靜就躲、逃得遠、很久才敢出來，不會主動查看。")]
        [SerializeField] private NpcPersonalityTraits targetPersonality = NpcPersonalityTraits.Timid;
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
        [Tooltip("開場配樂；鏡頭時間依此長度自動縮放。")]
        [SerializeField] private AudioClip introMusic;
        [Tooltip("開場配樂音量；過場播放中調整會立即生效。")]
        [Range(0,1)] [SerializeField] private float introMusicVolume = .7f;
        [Tooltip("標題上方小字。")]
        [SerializeField] private string introTitleKicker = "OPERATION";
        [Tooltip("主標；其中的「2」為琥珀色。")]
        [SerializeField] private string introTitleMain = "MR2FLY";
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
        public float IntroMusicVolume => introMusicVolume;
        public float IntroExposure => introExposure;
        public float IntroGrain => introGrain;
        private Vector3? resultFocus;   // 結算畫面背景：鏡頭繞此點緩慢旋轉

        private readonly List<MR2FLYNpcDutyAgent> roster = new List<MR2FLYNpcDutyAgent>();
        private MR2FLYBattlefieldUI ui;
        private Vector3 selectedCenter;
        private int appearanceIndex;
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
        public bool TargetKilled { get; private set; }
        public int CollateralKills { get; private set; }
        public int Score => (TargetKilled ? targetScore : 0) - CollateralKills * collateralPenalty;
        public MR2FLYNpcDutyAgent Target { get; private set; }
        public IReadOnlyList<MR2FLYNpcDutyAgent> Roster => roster;
        public MR2FLYDroneController Drone => drone;
        public MR2FLYNpcAppearance[] Appearances => appearances;
        /// <summary>簡報中選定的目標外觀（無人機 AI 以它建立外貌參考圖庫）。</summary>
        public MR2FLYNpcAppearance SelectedAppearance => appearances != null && appearanceIndex >= 0 && appearanceIndex < appearances.Length ? appearances[appearanceIndex] : null;
        public float DeploymentRadius => deploymentRadius;
        public Vector2 DeploymentMapSize => new Vector2(terrain.terrainData.size.x,terrain.terrainData.size.z);
        public int TargetScore => targetScore;
        public int CollateralPenalty => collateralPenalty;
        public Vector3 SelectedCenter => selectedCenter;
        public Material WarningShotMaterial => warningShotMaterial;

        private void Start()
        {
            roster.AddRange(FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None));
            drone.gameObject.SetActive(false);
            briefingCamera.gameObject.SetActive(true);
            drone.StrikeImpact += ResolveImpact;
            ui = gameObject.AddComponent<MR2FLYBattlefieldUI>();
            ui.Build(this,deploymentMap,appearances);
            replay = gameObject.AddComponent<MR2FLYStrikeReplay>();
            replay.Initialize(this,briefingCamera);
            boundary = GetComponent<MR2FLYFlightBoundary>();
            if (boundary != null) boundary.SetArea(terrain);
            SelectAppearance(0);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnDestroy() { if (drone != null) drone.StrikeImpact -= ResolveImpact; }

        private void Update()
        {
            if (HasResult && resultFocus.HasValue && (replay == null || !replay.IsPlaying)) OrbitResultCamera();
            if (!IsActive) return;
            bool strike = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
            if (strike && !drone.IsStrikeMode)
                drone.BeginStrike(strikeSpeed,strikeAcceleration,strikeTurnResponsiveness,strikeSteeringLimitDegrees,
                    strikeAimMouseSensitivity,strikeAimReturnSpeed);
            else if (!strike && drone.IsStrikeMode) drone.EndStrike();
            ui.SetFlight(Time.time-startedAt,drone.StrikeAimOffset);
        }

        public void SelectAppearance(int index)
        {
            if (IsActive || HasResult || index < 0 || index >= appearances.Length) return;
            appearanceIndex = index;
            ui.ShowAppearance(index,appearances[index]);
        }

        public void SelectRegion(Vector2 uv)
        {
            if (IsActive || HasResult) return;
            uv = new Vector2(Mathf.Clamp01(uv.x),Mathf.Clamp01(uv.y));
            selectedCenter = terrain.transform.position + new Vector3(uv.x*terrain.terrainData.size.x,0,uv.y*terrain.terrainData.size.z);
            selectedCenter.y = Height(selectedCenter);
            regionSelected = TryChooseGround(selectedCenter,deploymentRadius,out _);
            ui.ShowRegion(uv,regionSelected,regionSelected ? "區域已標定" : "無可部署地面 · 重新標定");
        }

        public bool BeginMission()
        {
            if (IsActive || HasResult || introRunning || !regionSelected) return false;
            var points = new List<Transform>();
            GameObject route = null;
            Vector3 spawn = default, dronePosition = default;
            for (int attempt=0;attempt<8;attempt++)
            {
                if (!TryChooseGround(selectedCenter,deploymentRadius,out spawn)) break;
                // 目標不放在飛行範圍警告帶內：玩家不必越界也能接近目標
                if (boundary != null && boundary.EdgeDistance(spawn) < boundary.SafeMargin+20f) { if (attempt == 7) break; continue; }
                route = new GameObject("Target Autonomous Route");
                route.transform.SetParent(transform);
                for (int i=0;i<4;i++)
                {
                    if (!TryChooseGround(spawn,35f,out var point)) continue;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(spawn,point,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                    var waypoint = new GameObject("Target Duty " + i).transform;
                    waypoint.SetParent(route.transform);
                    waypoint.position = point;
                    points.Add(waypoint);
                }
                if (points.Count>=2 && TryDroneSpawn(spawn,out dronePosition)) break;
                Destroy(route);
                route = null;
                points.Clear();
            }
            if (route==null)
            {
                ui.SetMessage("無法建立路線 · 重新標定",true);
                return false;
            }
            Target = Instantiate(appearances[appearanceIndex].Prefab,spawn,Quaternion.Euler(0,Random.Range(0,360f),0)).GetComponent<MR2FLYNpcDutyAgent>();
            Target.name = "Designated Target - " + appearances[appearanceIndex].DisplayName;
            Target.ConfigureDeployment("designated-target",points.ToArray());
            var personality = Target.GetComponent<MR2FLYNpcPersonality>() ?? Target.gameObject.AddComponent<MR2FLYNpcPersonality>();
            personality.Configure(targetPersonality,"膽小");
            roster.Add(Target);
            if (playIntroCinematic)
            {
                introRunning = true;
                ui.HidePlanning();
                var intro = GetComponent<MR2FLYIntroCinematic>();
                if (intro == null) intro = gameObject.AddComponent<MR2FLYIntroCinematic>();
                intro.Initialize(this,briefingCamera,terrain,introMusic,introMusicVolume,
                    new[] { introTitleKicker, introTitleMain, introTitleSecondLine },
                    introDisplayFont != null ? introDisplayFont : MR2FLYFonts.Display,
                    introBodyFont != null ? introBodyFont : MR2FLYMissionHUD.CreateChineseFont());
                StartCoroutine(intro.Play(() => { introRunning = false; StartFlight(dronePosition); }));
            }
            else StartFlight(dronePosition);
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

        private void StartFlight(Vector3 dronePosition)
        {
            drone.gameObject.SetActive(true);
            drone.ResetForRound(dronePosition,Quaternion.Euler(0,Random.Range(0,360f),0));
            PlaceDroneOnGround();
            briefingCamera.gameObject.SetActive(false);
            startedAt = Time.time;
            IsActive = true;
            droneHealth = droneHitPoints;
            droneBody = drone.GetComponent<Rigidbody>();
            ui.EnterFlight(appearances[appearanceIndex]);
            replay.BeginRecording();
            if (boundary != null) boundary.Begin(this,terrain,ui.FlightRoot,ui.UIFont);
            ui.SetDroneHealth(1,false);
            foreach (var npc in roster) npc.GetComponent<MR2FLYNpcAwareness>()?.Initialize(this);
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

        private bool TryDroneSpawn(Vector3 target,out Vector3 position)
        {
            for (int i=0;i<100;i++)
            {
                Vector3 min = terrain.transform.position;
                // 出生點離地圖邊界要比飛行範圍警告距離更遠，避免一起飛就收到返回警告
                float margin = boundary != null ? boundary.SafeMargin+40f : 20f;
                var p = min+new Vector3(Random.Range(margin,terrain.terrainData.size.x-margin),0,Random.Range(margin,terrain.terrainData.size.z-margin));
                if (Vector2.Distance(new Vector2(p.x,p.z),new Vector2(target.x,target.z))<minimumDroneDistance) continue;
                p.y = Height(p)+.2f;
                if (!NavMesh.SamplePosition(p,out var ground,2f,NavMesh.AllAreas)) continue;
                p = ground.position+Vector3.up*2f;
                if (Physics.CheckSphere(p,1.5f,~0,QueryTriggerInteraction.Ignore)) continue;
                position = p;
                return true;
            }
            position = default;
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
            foreach (var npc in roster)
            {
                if (npc == null || npc.IsDead) continue;
                float distance = Vector3.Distance(npc.transform.position,position);
                if (distance<=explosionRadius)
                {
                    killed.Add(npc);
                    if (npc==Target) TargetKilled = true;
                    else CollateralKills++;
                }
                else if (distance<=explosionRadius*knockdownRange) knocked.Add(npc);
            }
            var lookouts = new List<MR2FLYTowerLookout>();
            foreach (var lookout in FindObjectsByType<MR2FLYTowerLookout>(FindObjectsSortMode.None))
            {
                if (lookout.IsDead || Vector3.Distance(lookout.transform.position,position)>explosionRadius) continue;
                lookouts.Add(lookout);
                CollateralKills++;      // 哨塔瞭望員也算在人員傷亡內
            }
            IsActive = false;
            HasResult = true;
            drone.StopForRoundEnd();
            drone.gameObject.SetActive(false);
            briefingCamera.gameObject.SetActive(true);
            ui.HideFlight();
            PlayExplosion2D(explosionVolume);   // 撞擊當下就聽得到爆炸；回放到撞擊時刻會再播一次現場聲
            replay.Play(position,() => ApplyBlast(position,killed,knocked,lookouts),() =>
            {
                BeginResultBackdrop(position);
                ui.ShowResult(TargetKilled,CollateralKills,Score,elapsed);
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
            ui.ShowResult(false,CollateralKills,Score,Time.time-startedAt,"DRONE SHOT DOWN");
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
                    ui.ShowResult(false,CollateralKills,Score,elapsed,reason);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                });
        }

        public void Restart()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(SceneManager.GetActiveScene().path,new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
#endif
        }
    }
}
