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
            SelectAppearance(0);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnDestroy() { if (drone != null) drone.StrikeImpact -= ResolveImpact; }

        private void Update()
        {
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
            ui.ShowRegion(uv,regionSelected,regionSelected ? "部署區域已選定。目標會在區域內隨機出現，並自行活動。" : "此處缺少可部署的地面，請選擇其他區域。");
        }

        public bool BeginMission()
        {
            if (IsActive || HasResult || !regionSelected) return false;
            var points = new List<Transform>();
            GameObject route = null;
            Vector3 spawn = default, dronePosition = default;
            for (int attempt=0;attempt<8;attempt++)
            {
                if (!TryChooseGround(selectedCenter,deploymentRadius,out spawn)) break;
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
                ui.SetMessage("這個區域暫時無法建立完整路線，請改選附近地面。");
                return false;
            }
            Target = Instantiate(appearances[appearanceIndex].Prefab,spawn,Quaternion.Euler(0,Random.Range(0,360f),0)).GetComponent<MR2FLYNpcDutyAgent>();
            Target.name = "Designated Target - " + appearances[appearanceIndex].DisplayName;
            Target.ConfigureDeployment("designated-target",points.ToArray());
            var personality = Target.GetComponent<MR2FLYNpcPersonality>() ?? Target.gameObject.AddComponent<MR2FLYNpcPersonality>();
            personality.Configure(targetPersonality,"膽小");
            roster.Add(Target);
            drone.gameObject.SetActive(true);
            drone.ResetForRound(dronePosition,Quaternion.Euler(0,Random.Range(0,360f),0));
            briefingCamera.gameObject.SetActive(false);
            startedAt = Time.time;
            IsActive = true;
            droneHealth = droneHitPoints;
            droneBody = drone.GetComponent<Rigidbody>();
            ui.EnterFlight(appearances[appearanceIndex]);
            replay.BeginRecording();
            ui.SetDroneHealth(1,false);
            foreach (var npc in roster) npc.GetComponent<MR2FLYNpcAwareness>()?.Initialize(this);
            return true;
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
                var p = min+new Vector3(Random.Range(20,terrain.terrainData.size.x-20),0,Random.Range(20,terrain.terrainData.size.z-20));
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
            replay.Play(position,() => ApplyBlast(position,killed,knocked,lookouts),() =>
            {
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
            if (explosionClip != null) AudioSource.PlayClipAtPoint(explosionClip,briefingCamera.transform.position,explosionVolume*.6f);
            ui.ShowResult(false,CollateralKills,Score,Time.time-startedAt,"無人機遭敵方火力擊落");
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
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
