using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace MR2FLY
{
    public sealed class MR2FLYMissionController : MonoBehaviour
    {
        private const int CheckpointCount = 10;
        private const int CheckpointScore = 10;
        private const int TargetScore = 50;
        private const int DetectionPenalty = 10;

        [Header("場景參考")]
        [Tooltip("目前由玩家操控的無人機控制器。")]
        [SerializeField] private MR2FLYDroneController drone;
        [Tooltip("正式敵人士兵 Prefab。匯入 Survivalist 後拖到此欄；留空會使用開發用替身。")]
        [SerializeField] private GameObject enemyPrefab;
        [Tooltip("校園地面碰撞器，用來尋找合法出生點及讓敵人貼地移動。")]
        [SerializeField] private Collider campusGround;
        [Tooltip("啟用時會在場景開始後立即使用校園地面隨機生成一局；全球地圖流程會關閉此項，等玩家放置敵人後再開始。")]
        [SerializeField] private bool beginRoundOnStart = true;

        [Header("隨機出生")]
        [Tooltip("無人機與敵人的期望最短出生距離，單位為公尺。")]
        [SerializeField] private float minimumSpawnDistance = 500f;
        [Tooltip("無人機與敵人的期望最遠出生距離，單位為公尺；超過地圖大小時會採用地圖內最遠合法距離。")]
        [SerializeField] private float maximumSpawnDistance = 1000f;
        [Tooltip("出生點與建築物至少保留的水平空間，避免一開始就卡進牆面。")]
        [SerializeField] private float spawnClearance = 6f;

        [Header("航線光圈")]
        [Tooltip("每個中空光圈的直徑，單位為公尺。光圈數量固定為十個。")]
        [SerializeField] private float checkpointDiameter = 5f;
        [Tooltip("光圈相對地面的最低高度，單位為公尺。")]
        [SerializeField] private float minimumCheckpointHeight = 8f;
        [Tooltip("光圈相對地面的最高高度，單位為公尺。")]
        [SerializeField] private float maximumCheckpointHeight = 28f;
        [Tooltip("光圈可偏離無人機至敵人直線的最大水平距離，數值越大路線變化越多。")]
        [SerializeField] private float routeSideOffset = 55f;

        [Header("敵人行為")]
        [Tooltip("敵人一般巡邏速度，單位為每秒公尺。")]
        [SerializeField] private float enemyWalkSpeed = 2f;
        [Tooltip("敵人發現無人機後的逃跑速度，單位為每秒公尺。")]
        [SerializeField] private float enemyRunSpeed = 7f;
        [Tooltip("敵人每次選擇巡邏點的最大半徑，單位為公尺。")]
        [SerializeField] private float enemyPatrolRadius = 30f;
        [Tooltip("敵人可看見無人機的最遠距離，單位為公尺。建築物會遮擋視線。")]
        [SerializeField] private float enemyVisionDistance = 90f;
        [Tooltip("敵人水平視野角度。無人機進入此角度且沒有被建築遮擋才會被發現。")]
        [Range(10f, 180f)] [SerializeField] private float enemyVisionAngle = 100f;
        [Tooltip("敵人被驚動後預計逃跑的總距離，單位為公尺。")]
        [SerializeField] private float enemyFleeDistance = 100f;
        [Tooltip("同一次持續目視不會重複扣分；失去視線後至少等待此秒數才能再次計為被發現。")]
        [SerializeField] private float detectionCooldown = 4f;

        [Header("俯衝與爆炸")]
        [Tooltip("按下 Left Shift 或 Quest 右手食指扳機後的攻擊飛行速度；啟動方向取自滑鼠或頭部視線，但不鎖定敵人。")]
        [SerializeField] private float strikeSpeed = 35f;
        [Tooltip("進入攻擊狀態後加速到目標速度的快慢，單位為每秒速度變化；數值越低越柔和。")]
        [SerializeField] private float strikeAcceleration = 18f;
        [Tooltip("攻擊飛行方向追隨準心所指方向的速度；數值越高越靈敏，數值越低越有高速慣性。")]
        [SerializeField] private float strikeTurnResponsiveness = 1.2f;
        [Tooltip("攻擊準心拉到最外圈時，相對畫面中央最多能要求多少度的轉向。")]
        [Range(5f, 90f)] [SerializeField] private float strikeSteeringLimitDegrees = 30f;
        [Tooltip("攻擊狀態下滑鼠拉動準心的靈敏度；數值越高，相同滑鼠位移會把準心拉得越遠。Quest 頭部追蹤不使用此數值。")]
        [SerializeField] private float strikeAimMouseSensitivity = 0.008f;
        [Tooltip("停止移動滑鼠後，準心自動回到畫面中央的速度；數值越高回正越快。")]
        [SerializeField] private float strikeAimReturnSpeed = 1.4f;
        [Tooltip("攻擊準心能離開畫面中央的最大顯示距離，單位為 UI 像素。")]
        [SerializeField] private float strikeCrosshairRadiusPixels = 180f;
        [Tooltip("爆炸可擊殺敵人的半徑，單位為公尺。")]
        [SerializeField] private float explosionRadius = 15f;
        [Tooltip("攻擊狀態撞擊時生成的爆炸特效 Prefab；目前使用 JMO WarFX Mobile 的 WFXMR_Nuke。留空會改用程式化備援特效。")]
        [SerializeField] private GameObject explosionPrefab;
        [Tooltip("爆炸特效的整體尺寸倍率。數值過大會遮滿第一人稱視野。")]
        [SerializeField] private float explosionEffectScale = 0.8f;
        [Tooltip("爆炸特效最久保留時間，單位為秒；JMO 自動銷毀完成時可能更早移除。")]
        [SerializeField] private float explosionEffectLifetime = 4.5f;
        [Tooltip("無人機爆炸時播放的音效。")]
        [SerializeField] private AudioClip explosionClip;
        [Tooltip("爆炸音效音量。")]
        [Range(0f, 1f)] [SerializeField] private float explosionVolume = 1f;
        [Tooltip("爆炸出現後，等待多久才開始淡入黑畫面，單位為秒。")]
        [SerializeField] private float resultFadeDelay = 1.1f;
        [Tooltip("畫面從遊戲淡入全黑所需時間，單位為秒。")]
        [SerializeField] private float resultFadeDuration = 0.65f;
        [Tooltip("淡入全黑後載入的結算場景名稱；此場景必須排在 Scene List 的第二項。")]
        [SerializeField] private string resultSceneName = "MR2FLY_Result";

        private readonly List<MR2FLYCheckpointRing> checkpoints = new List<MR2FLYCheckpointRing>(CheckpointCount);
        private MR2FLYEnemySoldier enemy;
        private GameObject enemyObject;
        private MR2FLYMissionHUD hud;
        private Renderer[] droneRenderers;
        private Collider[] droneColliders;
        private float roundStartTime;
        private float roundEndTime;
        private int completedCheckpoints;
        private int detections;
        private bool lastQuestTrigger;
        private bool initialized;

        public bool RoundIsActive { get; private set; }

        private void Start()
        {
            if (!InitializeMission())
            {
                enabled = false;
                return;
            }

            if (beginRoundOnStart)
            {
                if (campusGround == null)
                {
                    Debug.LogError("[MR2FLY] Automatic mission start requires the Campus Ground collider.", this);
                    enabled = false;
                    return;
                }
                BeginRound();
            }
        }

        private void OnDestroy()
        {
            if (drone != null)
                drone.StrikeImpact -= Explode;
        }

        private void Update()
        {
            bool questTrigger = ReadQuestTrigger();
            bool triggerPressed = questTrigger && !lastQuestTrigger;
            lastQuestTrigger = questTrigger;

            bool keyboardStrike = Keyboard.current != null && Keyboard.current[Key.LeftShift].wasPressedThisFrame;
            if (RoundIsActive)
            {
                if (keyboardStrike || triggerPressed)
                    drone.BeginStrike(strikeSpeed, strikeAcceleration, strikeTurnResponsiveness, strikeSteeringLimitDegrees,
                        strikeAimMouseSensitivity, strikeAimReturnSpeed);
                hud?.SetLive(Time.time - roundStartTime, completedCheckpoints, CheckpointCount, CurrentScore());
            }

            hud?.SetAimOffset(drone != null && drone.IsStrikeMode ? drone.StrikeAimOffset : Vector2.zero,
                strikeCrosshairRadiusPixels);
        }

        public void TryPassCheckpoint(MR2FLYCheckpointRing checkpoint)
        {
            if (!RoundIsActive || checkpoint == null || checkpoint.Index != completedCheckpoints)
                return;

            completedCheckpoints++;
            UpdateCheckpointStates();
        }

        public void RegisterDetection()
        {
            if (RoundIsActive)
                detections++;
        }

        public bool StartConfiguredRound(Vector3 dronePosition, Vector3 enemyPosition)
        {
            if (!InitializeMission())
                return false;

            Vector3 lookDirection = Vector3.ProjectOnPlane(enemyPosition - dronePosition, Vector3.up);
            Quaternion droneRotation = lookDirection.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(lookDirection, Vector3.up)
                : Quaternion.identity;
            StartRound(dronePosition, droneRotation, enemyPosition, lookDirection,
                HorizontalDistance(dronePosition, enemyPosition));
            return true;
        }

        private void BeginRound()
        {
            ChooseSpawnPair(out Vector3 dronePosition, out Vector3 enemyPosition, out float actualDistance);
            Vector3 lookDirection = Vector3.ProjectOnPlane(enemyPosition - dronePosition, Vector3.up);
            Quaternion droneRotation = lookDirection.sqrMagnitude > 0.01f
                ? Quaternion.LookRotation(lookDirection, Vector3.up)
                : Quaternion.identity;
            StartRound(dronePosition + Vector3.up * 1.25f, droneRotation, enemyPosition, lookDirection, actualDistance);
        }

        private void StartRound(Vector3 dronePosition, Quaternion droneRotation, Vector3 enemyPosition,
            Vector3 lookDirection, float actualDistance)
        {
            ClearGeneratedObjects();
            SetDroneVisible(true);
            drone.ResetForRound(dronePosition, droneRotation);

            enemyObject = enemyPrefab != null
                ? Instantiate(enemyPrefab, enemyPosition, Quaternion.LookRotation(-lookDirection, Vector3.up))
                : CreatePlaceholderEnemy(enemyPosition, -lookDirection);
            enemyObject.name = enemyPrefab != null ? "MR2FLY Enemy - Survivalist" : "MR2FLY Enemy - Placeholder";
            enemy = enemyObject.GetComponent<MR2FLYEnemySoldier>() ?? enemyObject.AddComponent<MR2FLYEnemySoldier>();
            enemy.Configure(this, drone.transform, campusGround, enemyWalkSpeed, enemyRunSpeed, enemyPatrolRadius,
                enemyVisionDistance, enemyVisionAngle, enemyFleeDistance, detectionCooldown);

            GenerateRoute(drone.transform.position, enemyPosition);
            completedCheckpoints = 0;
            detections = 0;
            roundStartTime = Time.time;
            roundEndTime = 0f;
            RoundIsActive = true;
            hud?.ResetFade();
            if (hud != null)
                hud.gameObject.SetActive(true);
            UpdateCheckpointStates();
            Debug.Log($"[MR2FLY] Round started. Spawn distance: {actualDistance:0.0} m; checkpoints: {CheckpointCount}.");
        }

        private void Explode(Vector3 position)
        {
            if (!RoundIsActive)
                return;

            RoundIsActive = false;
            roundEndTime = Time.time;
            drone.StopForRoundEnd();
            bool enemyKilled = enemy != null && !enemy.IsDead && Vector3.Distance(position, enemy.transform.position) <= explosionRadius;
            if (enemyKilled)
                enemy.Kill();

            SpawnExplosion(position);
            SetDroneVisible(false);
            int routeScore = completedCheckpoints * CheckpointScore;
            int penalty = detections * DetectionPenalty;
            int total = routeScore + (enemyKilled ? TargetScore : 0) - penalty;
            MR2FLYRoundResult.Set(roundEndTime - roundStartTime, completedCheckpoints, routeScore,
                enemyKilled, detections, penalty, total);
            if (hud != null)
                hud.FadeToScene(resultFadeDelay, resultFadeDuration, resultSceneName);
        }

        private int CurrentScore()
        {
            return completedCheckpoints * CheckpointScore - detections * DetectionPenalty;
        }

        private void ResolveSceneReferences()
        {
            if (drone == null)
                drone = FindFirstObjectByType<MR2FLYDroneController>();
            if (campusGround == null)
            {
                GameObject groundObject = GameObject.Find("Campus Ground (1 unit = 1 meter)");
                if (groundObject != null)
                    campusGround = groundObject.GetComponent<Collider>();
            }
        }


        private bool InitializeMission()
        {
            if (initialized)
                return drone != null;

            ResolveSceneReferences();
            if (drone == null)
            {
                Debug.LogError("[MR2FLY] Mission requires a drone controller.", this);
                return false;
            }

            droneRenderers = drone.GetComponentsInChildren<Renderer>(true);
            droneColliders = drone.GetComponentsInChildren<Collider>(true);
            drone.StrikeImpact += Explode;
            BuildHUD();
            if (hud != null)
                hud.gameObject.SetActive(false);
            initialized = true;
            return true;
        }
        private void BuildHUD()
        {
            Camera targetCamera = Camera.main;
            if (targetCamera == null)
            {
                foreach (Camera candidate in FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (candidate.enabled)
                    {
                        targetCamera = candidate;
                        break;
                    }
            }
            if (targetCamera == null)
                return;

            GameObject hudObject = new GameObject("MR2FLY Mission HUD", typeof(RectTransform));
            hud = hudObject.AddComponent<MR2FLYMissionHUD>();
            hud.Build(targetCamera.transform);
        }

        private void ChooseSpawnPair(out Vector3 dronePoint, out Vector3 enemyPoint, out float actualDistance)
        {
            List<Vector3> points = new List<Vector3>(80);
            for (int attempt = 0; attempt < 320 && points.Count < 80; attempt++)
                if (TryRandomGroundPoint(spawnClearance, out Vector3 point))
                    points.Add(point);

            if (points.Count < 2)
            {
                dronePoint = campusGround.bounds.center;
                enemyPoint = dronePoint + Vector3.forward * 20f;
                actualDistance = 20f;
                Debug.LogWarning("[MR2FLY] Could not find enough clear spawn points; using a short fallback pair.");
                return;
            }

            int chosenA = 0;
            int chosenB = 1;
            int validPairs = 0;
            float farthestDistance = 0f;
            int farthestA = 0;
            int farthestB = 1;
            for (int a = 0; a < points.Count - 1; a++)
                for (int b = a + 1; b < points.Count; b++)
                {
                    float distance = HorizontalDistance(points[a], points[b]);
                    if (distance > farthestDistance)
                    {
                        farthestDistance = distance;
                        farthestA = a;
                        farthestB = b;
                    }
                    if (distance < minimumSpawnDistance || distance > maximumSpawnDistance)
                        continue;
                    validPairs++;
                    if (Random.Range(0, validPairs) == 0)
                    {
                        chosenA = a;
                        chosenB = b;
                    }
                }

            if (validPairs == 0)
            {
                chosenA = farthestA;
                chosenB = farthestB;
                Debug.LogWarning($"[MR2FLY] Requested {minimumSpawnDistance:0}-{maximumSpawnDistance:0} m spawn range is not available; using farthest clear pair at {farthestDistance:0.0} m.");
            }

            if (Random.value < 0.5f)
                (chosenA, chosenB) = (chosenB, chosenA);
            dronePoint = points[chosenA];
            enemyPoint = points[chosenB];
            actualDistance = HorizontalDistance(dronePoint, enemyPoint);
        }

        private bool TryRandomGroundPoint(float clearance, out Vector3 result)
        {
            Bounds bounds = campusGround.bounds;
            Vector3 origin = new Vector3(
                Random.Range(bounds.min.x, bounds.max.x),
                bounds.max.y + 60f,
                Random.Range(bounds.min.z, bounds.max.z));
            if (!TryCampusGroundHit(origin, out RaycastHit groundHit))
            {
                result = default;
                return false;
            }

            Collider[] overlaps = Physics.OverlapSphere(groundHit.point + Vector3.up, clearance, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider overlap in overlaps)
                if (overlap != campusGround && overlap.GetComponentInParent<MR2FLYDroneController>() == null)
                {
                    result = default;
                    return false;
                }
            result = groundHit.point;
            return true;
        }

        private bool TryCampusGroundHit(Vector3 origin, out RaycastHit result)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, campusGround.bounds.size.y + 140f, ~0, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
                if (hit.collider == campusGround)
                {
                    result = hit;
                    return true;
                }
            result = default;
            return false;
        }

        private void GenerateRoute(Vector3 start, Vector3 end)
        {
            Vector3 flatRoute = Vector3.ProjectOnPlane(end - start, Vector3.up);
            Vector3 side = flatRoute.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, flatRoute.normalized) : Vector3.right;
            List<Vector3> positions = new List<Vector3>(CheckpointCount);
            Vector3 previous = start;

            for (int index = 0; index < CheckpointCount; index++)
            {
                float t = (index + 1f) / (CheckpointCount + 1f);
                Vector3 basePoint = Vector3.Lerp(start, end, t);
                Vector3 chosen = basePoint + Vector3.up * maximumCheckpointHeight;
                for (int attempt = 0; attempt < 24; attempt++)
                {
                    float sideOffset = Random.Range(-routeSideOffset, routeSideOffset) * Mathf.Sin(Mathf.PI * t);
                    Vector3 horizontal = basePoint + side * sideOffset;
                    float rayHeight = campusGround != null
                        ? campusGround.bounds.max.y + 60f
                        : Mathf.Max(start.y, end.y) + 400f;
                    Vector3 rayOrigin = new Vector3(horizontal.x, rayHeight, horizontal.z);
                    if (!TryRouteGroundHit(rayOrigin, out RaycastHit groundHit))
                        continue;
                    Vector3 candidate = groundHit.point + Vector3.up * Random.Range(minimumCheckpointHeight, maximumCheckpointHeight);
                    if (IsAirClear(candidate, checkpointDiameter * 0.52f) && IsSegmentClear(previous, candidate))
                    {
                        chosen = candidate;
                        break;
                    }
                }
                positions.Add(chosen);
                previous = chosen;
            }

            for (int index = 0; index < positions.Count; index++)
            {
                Vector3 next = index + 1 < positions.Count ? positions[index + 1] : end + Vector3.up;
                Vector3 direction = next - (index > 0 ? positions[index - 1] : start);
                if (direction.sqrMagnitude < 0.01f)
                    direction = Vector3.forward;
                GameObject ringObject = new GameObject($"Checkpoint {index + 1:00}");
                ringObject.transform.SetParent(transform, false);
                ringObject.transform.SetPositionAndRotation(positions[index], Quaternion.LookRotation(direction.normalized, Vector3.up));
                MR2FLYCheckpointRing ring = ringObject.AddComponent<MR2FLYCheckpointRing>();
                ring.Configure(this, index, checkpointDiameter);
                checkpoints.Add(ring);
            }
        }

        private bool TryRouteGroundHit(Vector3 origin, out RaycastHit result)
        {
            if (campusGround != null)
                return TryCampusGroundHit(origin, out result);

            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 1000f, ~0, QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            result = default;
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance >= closestDistance ||
                    hit.collider.GetComponentInParent<MR2FLYDroneController>() != null ||
                    hit.collider.GetComponentInParent<MR2FLYEnemySoldier>() != null ||
                    hit.collider.GetComponentInParent<MR2FLYCheckpointRing>() != null)
                    continue;
                closestDistance = hit.distance;
                result = hit;
            }
            return closestDistance < float.MaxValue;
        }

        private bool IsAirClear(Vector3 position, float radius)
        {
            foreach (Collider overlap in Physics.OverlapSphere(position, radius, ~0, QueryTriggerInteraction.Ignore))
                if (overlap != campusGround && overlap.GetComponentInParent<MR2FLYDroneController>() == null)
                    return false;
            return true;
        }

        private bool IsSegmentClear(Vector3 from, Vector3 to)
        {
            Vector3 direction = to - from;
            float distance = direction.magnitude;
            if (distance < 0.01f)
                return true;
            foreach (RaycastHit hit in Physics.SphereCastAll(from, 0.45f, direction / distance, distance, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider != campusGround &&
                    hit.collider.GetComponentInParent<MR2FLYDroneController>() == null &&
                    hit.collider.GetComponentInParent<MR2FLYCheckpointRing>() == null)
                    return false;
            return true;
        }

        private void UpdateCheckpointStates()
        {
            for (int index = 0; index < checkpoints.Count; index++)
                checkpoints[index].SetState(index == completedCheckpoints, index < completedCheckpoints);
        }

        private void ClearGeneratedObjects()
        {
            foreach (MR2FLYCheckpointRing checkpoint in checkpoints)
                if (checkpoint != null)
                {
                    checkpoint.gameObject.SetActive(false);
                    Destroy(checkpoint.gameObject);
                }
            checkpoints.Clear();
            if (enemyObject != null)
            {
                enemyObject.SetActive(false);
                Destroy(enemyObject);
            }
            enemy = null;
            enemyObject = null;
        }

        private void SetDroneVisible(bool visible)
        {
            if (droneRenderers != null)
                foreach (Renderer renderer in droneRenderers)
                    if (renderer != null)
                        renderer.enabled = visible;
            if (droneColliders != null)
                foreach (Collider collider in droneColliders)
                    if (collider != null)
                        collider.enabled = visible;
        }

        private static GameObject CreatePlaceholderEnemy(Vector3 position, Vector3 forward)
        {
            GameObject root = new GameObject("Enemy Placeholder (Replace With Survivalist)");
            root.transform.SetPositionAndRotation(position, forward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity);
            CapsuleCollider rootCollider = root.AddComponent<CapsuleCollider>();
            rootCollider.center = new Vector3(0f, 1f, 0f);
            rootCollider.height = 2f;
            rootCollider.radius = 0.35f;

            Material material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            material.color = new Color(0.18f, 0.28f, 0.12f);
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Placeholder Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 1f, 0f);
            body.transform.localScale = new Vector3(0.55f, 0.8f, 0.55f);
            body.GetComponent<Renderer>().sharedMaterial = material;
            body.GetComponent<Collider>().enabled = false;

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Placeholder Head";
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.95f, 0f);
            head.transform.localScale = Vector3.one * 0.42f;
            head.GetComponent<Renderer>().sharedMaterial = material;
            head.GetComponent<Collider>().enabled = false;
            return root;
        }

        private void SpawnExplosion(Vector3 position)
        {
            PlayExplosionAudio();
            if (explosionPrefab != null)
            {
                GameObject jmoEffect = Instantiate(explosionPrefab, position + Vector3.up * 0.25f, Quaternion.identity);
                jmoEffect.name = "MR2FLY Explosion - JMO Mobile Nuke";
                jmoEffect.transform.localScale *= Mathf.Max(0.05f, explosionEffectScale);
                ParticleSystem rootParticles = jmoEffect.GetComponent<ParticleSystem>();
                if (rootParticles != null)
                {
                    rootParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    rootParticles.Play(true);
                }
                Light jmoFlash = jmoEffect.AddComponent<Light>();
                jmoFlash.type = LightType.Point;
                jmoFlash.color = new Color(1f, 0.38f, 0.08f);
                jmoFlash.range = Mathf.Max(8f, explosionRadius * 1.2f);
                jmoFlash.intensity = 9f;
                StartCoroutine(FadeExplosionLight(jmoFlash));
                Destroy(jmoEffect, Mathf.Max(1f, explosionEffectLifetime));
                return;
            }

            GameObject effect = new GameObject("MR2FLY Explosion");
            effect.transform.position = position;
            ParticleSystem fire = effect.AddComponent<ParticleSystem>();
            fire.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = fire.main;
            main.duration = 0.7f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 2.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.02f), new Color(1f, 0.85f, 0.15f));
            main.maxParticles = 90;
            ParticleSystem.EmissionModule emission = fire.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 90) });
            ParticleSystem.ShapeModule shape = fire.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1f;

            ParticleSystem smoke = new GameObject("Smoke", typeof(ParticleSystem)).GetComponent<ParticleSystem>();
            smoke.transform.SetParent(effect.transform, false);
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule smokeMain = smoke.main;
            smokeMain.duration = 0.8f;
            smokeMain.loop = false;
            smokeMain.playOnAwake = false;
            smokeMain.simulationSpace = ParticleSystemSimulationSpace.World;
            smokeMain.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            smokeMain.startSpeed = new ParticleSystem.MinMaxCurve(2f, 7f);
            smokeMain.startSize = new ParticleSystem.MinMaxCurve(1f, 3.5f);
            smokeMain.startColor = new ParticleSystem.MinMaxGradient(new Color(0.16f, 0.16f, 0.16f, 0.8f), new Color(0.42f, 0.42f, 0.42f, 0.35f));
            smokeMain.maxParticles = 55;
            ParticleSystem.EmissionModule smokeEmission = smoke.emission;
            smokeEmission.rateOverTime = 0f;
            smokeEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 55) });
            ParticleSystem.ShapeModule smokeShape = smoke.shape;
            smokeShape.shapeType = ParticleSystemShapeType.Sphere;
            smokeShape.radius = 1.3f;

            Texture2D particleTexture = CreateSoftParticleTexture();
            Material particleMaterial = CreateParticleMaterial(particleTexture);
            if (particleMaterial != null)
            {
                fire.GetComponent<ParticleSystemRenderer>().sharedMaterial = particleMaterial;
                smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial = particleMaterial;
            }

            Light flash = effect.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(1f, 0.38f, 0.08f);
            flash.range = Mathf.Max(8f, explosionRadius * 1.2f);
            flash.intensity = 9f;
            fire.Play();
            smoke.Play();
            StartCoroutine(FadeExplosionLight(flash));
            if (particleMaterial != null)
                Destroy(particleMaterial, 3f);
            Destroy(particleTexture, 3f);
            Destroy(effect, 3f);
        }

        private void PlayExplosionAudio()
        {
            if (explosionClip == null)
                return;

            GameObject audioObject = new GameObject("MR2FLY Explosion Audio");
            DontDestroyOnLoad(audioObject);
            AudioSource source = audioObject.AddComponent<AudioSource>();
            source.clip = explosionClip;
            source.volume = explosionVolume;
            source.spatialBlend = 0f;
            source.playOnAwake = false;
            source.Play();
            Destroy(audioObject, Mathf.Max(1f, explosionClip.length + 0.25f));
        }

        private static Material CreateParticleMaterial(Texture2D texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (shader == null)
                return null;
            Material material = new Material(shader);
            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);
            if (material.HasProperty("_Surface"))
                material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_SrcBlend"))
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend"))
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private static Texture2D CreateSoftParticleTexture()
        {
            const int size = 32;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "MR2FLY Soft Particle",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), Vector2.one * (size - 1) * 0.5f) / (size * 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - distance));
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static IEnumerator FadeExplosionLight(Light flash)
        {
            const float lifetime = 0.3f;
            float elapsed = 0f;
            while (flash != null && elapsed < lifetime)
            {
                elapsed += Time.unscaledDeltaTime;
                flash.intensity = Mathf.Lerp(9f, 0f, elapsed / lifetime);
                yield return null;
            }
            if (flash != null)
                flash.enabled = false;
        }

        private static bool ReadQuestTrigger()
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            return device.TryGetFeatureValue(XRCommonUsages.triggerButton, out bool pressed) && pressed;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        }
    }
}
