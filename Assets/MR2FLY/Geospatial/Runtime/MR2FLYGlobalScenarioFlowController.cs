using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using CesiumForUnity;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.UI;
using UnityEngine.XR;

namespace MR2FLY.Geospatial
{
    public sealed class MR2FLYGlobalScenarioFlowController : MonoBehaviour
    {
        private enum FlowState
        {
            SelectingMap,
            LoadingScene,
            PlacingEnemy,
            IntroducingMission,
            Mission
        }

        [Header("流程參考")]
        [Tooltip("負責 Google 2D 圖磚、地名搜尋與範圍選擇的面板。")]
        [SerializeField] private MR2FLYMapSelectionPanel mapSelectionPanel;
        [Tooltip("場景使用的 Cesium 地理原點；選區確認後會移到玩家選定的經緯度。")]
        [SerializeField] private CesiumGeoreference georeference;
        [Tooltip("Cesium ion 資產 2275207，也就是 Google Photorealistic 3D Tiles。")]
        [SerializeField] private Cesium3DTileset photorealisticTiles;
        [Tooltip("既有單關任務控制器；全球流程只改由玩家選點後啟動，不修改攻擊與計分規則。")]
        [SerializeField] private MR2FLYMissionController mission;
        [Tooltip("既有無人機控制器；地圖及敵人配置期間暫停，任務開始後恢復原功能。")]
        [SerializeField] private MR2FLYDroneController drone;
        [Tooltip("南臺科大離線模型根物件；全球場景會停用它，避免每個地點都疊上同一座校園。")]
        [SerializeField] private GameObject fixedCampusRoot;
        [Header("3D 載入")]
        [Tooltip("Cesium 載入進度達到此百分比後開放敵人放置；逾時仍可進入並繼續串流。")]
        [Range(10f, 100f)] [SerializeField] private float requiredLoadProgress = 85f;
        [Tooltip("等待高度取樣與初始 3D 圖磚的最長秒數。網路較慢時仍會在背景繼續載入。")]
        [SerializeField] private float maximumLoadWaitSeconds = 35f;
        [Header("敵人配置視角")]
        [Tooltip("配置敵人時相機高度的上限，單位為公尺；小選區會自動降低高度。只影響配置視角，不修改飛行參數。")]
        [SerializeField] private float overviewHeight = 260f;
        [Tooltip("配置敵人時相機距離選區中心的水平距離上限，單位為公尺；相機會保持在選區內。")]
        [SerializeField] private float overviewDistance = 300f;
        [Tooltip("無人機停放時，根節點高於 3D 地面的距離，單位為公尺；用來讓腳架接觸地面，不是按 T 後的自動升空高度。")]
        [Min(0f)] [SerializeField] private float droneStartHeight = 1.25f;

        [Header("開始前鏡頭引導")]
        [Tooltip("按開始後，鏡頭由配置視角移近敵人的秒數。")]
        [Min(0.1f)] [SerializeField] private float introApproachSeconds = 2.5f;
        [Tooltip("鏡頭到達敵人附近後停留的秒數，讓玩家記住敵人位置。")]
        [Min(0f)] [SerializeField] private float introEnemyHoldSeconds = 3f;
        [Tooltip("從敵人附近大致沿光圈路徑退回無人機的秒數，不包含最後附身。")]
        [Min(0.1f)] [SerializeField] private float introReturnSeconds = 8f;
        [Tooltip("最後由無人機外部緩緩進入第一人稱視角的秒數；完成後才開放操作與計時。")]
        [Min(0.1f)] [SerializeField] private float introDockSeconds = 1.25f;
        [Tooltip("介紹敵人時，鏡頭與敵人之間的水平距離，單位公尺。")]
        [Min(2f)] [SerializeField] private float introEnemyDistance = 6f;
        [Tooltip("介紹敵人時，鏡頭高於敵人腳底的公尺數。")]
        [Min(1f)] [SerializeField] private float introEnemyHeight = 3f;

        private FlowState state = FlowState.SelectingMap;
        private MR2FLYMapSelection selection;
        private Camera placementCamera;
        private MR2FLYEnemyPlacementEditor placementEditor;
        private GameObject overlayRoot;
        private GameObject selectionClipRoot;
        private CesiumCartographicPolygon selectionPolygon;
        private CesiumPolygonRasterOverlay selectionClipOverlay;
        private Text statusText;
        private Transform introView;
        private Vector3 introDockLocalPosition;
        private Quaternion introDockLocalRotation;
        private Camera[] introCameras;
        private int[] introCullingMasks;
        private Coroutine introRoutine;

        private void Awake()
        {
            ResolveReferences();
            if (mapSelectionPanel != null)
                mapSelectionPanel.SelectionConfirmed += HandleSelectionConfirmed;
        }

        private void Start()
        {
            if (!ValidateReferences())
            {
                enabled = false;
                return;
            }

            if (fixedCampusRoot != null)
                fixedCampusRoot.SetActive(false);
            photorealisticTiles.gameObject.SetActive(true);
            photorealisticTiles.createPhysicsMeshes = true;
            photorealisticTiles.showCreditsOnScreen = true;
            drone.StopForRoundEnd();
            drone.enabled = false;
            placementCamera = FindGameplayCamera();
            placementEditor = GetComponent<MR2FLYEnemyPlacementEditor>() ?? gameObject.AddComponent<MR2FLYEnemyPlacementEditor>();
            BuildStatusOverlay();
            SetStatusOverlay(false, "");
        }

        private void OnDestroy()
        {
            if (mapSelectionPanel != null)
                mapSelectionPanel.SelectionConfirmed -= HandleSelectionConfirmed;
        }

        private void HandleSelectionConfirmed(MR2FLYMapSelection selectedArea)
        {
            if (state != FlowState.SelectingMap)
                return;
            selection = selectedArea;
            StartCoroutine(LoadSelectedScene());
        }

        private IEnumerator LoadSelectedScene()
        {
            state = FlowState.LoadingScene;
            SetStatusOverlay(true,
                $"正在載入 {selection.Label}\n{selection.SizeMeters:0} × {selection.SizeMeters:0} 公尺寫實 3D 場景...");
            ConfigureOverviewPose();

            georeference.SetOriginLongitudeLatitudeHeight(selection.Longitude, selection.Latitude, 0.0);
            ConfigureSelectionClip();
            photorealisticTiles.RecreateTileset();

            Task<CesiumSampleHeightResult> heightTask = photorealisticTiles.SampleHeightMostDetailed(
                new double3(selection.Longitude, selection.Latitude, 0.0));
            float heightStart = Time.realtimeSinceStartup;
            while (!heightTask.IsCompleted &&
                   Time.realtimeSinceStartup - heightStart < maximumLoadWaitSeconds)
                yield return null;

            if (heightTask.IsCompletedSuccessfully)
            {
                CesiumSampleHeightResult result = heightTask.Result;
                if (result != null && result.sampleSuccess != null && result.sampleSuccess.Length > 0 &&
                    result.sampleSuccess[0] && result.longitudeLatitudeHeightPositions != null &&
                    result.longitudeLatitudeHeightPositions.Length > 0)
                {
                    double height = result.longitudeLatitudeHeightPositions[0].z;
                    if (!double.IsNaN(height) && !double.IsInfinity(height))
                    {
                        georeference.SetOriginLongitudeLatitudeHeight(
                            selection.Longitude, selection.Latitude, height);
                        photorealisticTiles.RecreateTileset();
                    }
                }
            }
            else if (heightTask.IsFaulted)
            {
                Debug.LogWarning("[MR2FLY] Cesium height sampling failed; using zero ellipsoid height for the selected origin.");
            }

            float loadStart = Time.realtimeSinceStartup;
            float progress = 0f;
            while (Time.realtimeSinceStartup - loadStart < maximumLoadWaitSeconds)
            {
                progress = photorealisticTiles.ComputeLoadProgress();
                SetStatusOverlay(true,
                    $"正在串流 Google 寫實 3D... {progress:0}%\n載入完成後請在平坦表面放置敵人。");
                if (progress >= requiredLoadProgress)
                    break;
                yield return null;
            }

            Physics.SyncTransforms();
            state = FlowState.PlacingEnemy;
            SetStatusOverlay(false, "");
            placementEditor.BeginEditing(this, drone, placementCamera, selection.SizeMeters, mission.DefaultEnemyPrefab);
        }

        private void OnDisable()
        {
            if (introRoutine != null)
            {
                StopCoroutine(introRoutine);
                introRoutine = null;
                RestoreIntroView();
            }
        }
        private void ConfigureSelectionClip()
        {
            if (selectionClipRoot == null)
            {
                selectionClipRoot = new GameObject("玩家選區 3D 裁切");
                selectionClipRoot.SetActive(false);
                selectionClipRoot.transform.SetParent(georeference.transform, false);
                selectionClipRoot.AddComponent<SplineContainer>();
                selectionClipRoot.AddComponent<CesiumGlobeAnchor>();
                selectionPolygon = selectionClipRoot.AddComponent<CesiumCartographicPolygon>();

                selectionClipOverlay =
                    photorealisticTiles.gameObject.AddComponent<CesiumPolygonRasterOverlay>();
                selectionClipOverlay.enabled = false;
            }

            selectionClipRoot.SetActive(false);
            selectionClipRoot.transform.localPosition = Vector3.zero;
            selectionClipRoot.transform.localRotation = Quaternion.identity;
            selectionClipRoot.transform.localScale = Vector3.one;

            SplineContainer splineContainer = selectionClipRoot.GetComponent<SplineContainer>();
            IReadOnlyList<Spline> existingSplines = splineContainer.Splines;
            for (int index = existingSplines.Count - 1; index >= 0; index--)
                splineContainer.RemoveSpline(existingSplines[index]);

            float halfSize = selection.SizeMeters * 0.5f;
            Spline selectionSpline = new Spline
            {
                Knots = new[]
                {
                    new BezierKnot(new float3(-halfSize, 0f, -halfSize)),
                    new BezierKnot(new float3(halfSize, 0f, -halfSize)),
                    new BezierKnot(new float3(halfSize, 0f, halfSize)),
                    new BezierKnot(new float3(-halfSize, 0f, halfSize))
                },
                Closed = true
            };
            selectionSpline.SetTangentMode(TangentMode.Linear);
            splineContainer.AddSpline(selectionSpline);
            selectionClipRoot.SetActive(true);

            selectionClipOverlay.enabled = false;
            selectionClipOverlay.materialKey = "Clipping";
            selectionClipOverlay.polygons = new List<CesiumCartographicPolygon> { selectionPolygon };
            selectionClipOverlay.invertSelection = true;
            selectionClipOverlay.excludeSelectedTiles = true;
            selectionClipOverlay.enabled = true;

            Debug.Log(
                $"[MR2FLY] Cesium selection clip centered at {selection.Latitude:F6}, {selection.Longitude:F6}; " +
                $"visible area {selection.SizeMeters:0}m x {selection.SizeMeters:0}m.");
        }
        internal void ConfirmEnemyPlacement()
        {
            if (state != FlowState.PlacingEnemy || !placementEditor.ValidatePlacement())
                return;

            Vector3 enemyPosition = placementEditor.EnemyPosition;
            Vector3 horizontalEnemy = Vector3.ProjectOnPlane(enemyPosition, Vector3.up);
            Vector3 awayFromEnemy = horizontalEnemy.sqrMagnitude > 100f
                ? -horizontalEnemy.normalized
                : new Vector3(-1f, 0f, -1f).normalized;
            float startDistance = Mathf.Clamp(selection.SizeMeters * 0.42f, 80f, 420f);
            Vector3 startHorizontal = awayFromEnemy * startDistance;
            Ray startRay = new Ray(new Vector3(startHorizontal.x, overviewHeight + 600f, startHorizontal.z), Vector3.down);
            if (!TryTilesetHit(startRay, out RaycastHit groundHit))
            {
                placementEditor.ShowMessage("無人機出生點的 3D 地表尚未載入，請稍候後再按一次開始。");
                return;
            }
            Vector3 dronePosition = groundHit.point + Vector3.up * droneStartHeight;

            Transform view = drone.transform.Find("FPSView");
            if (view == null)
            {
                placementEditor.ShowMessage("找不到 FPSView，無法播放開始前的鏡頭引導。");
                return;
            }
            Vector3 editingPosition = view.position;
            Quaternion editingRotation = view.rotation;
            if (!mission.PrepareConfiguredRound(dronePosition, enemyPosition,
                    placementEditor.SelectedPrefab, placementEditor.EnemyRotation))
            {
                placementEditor.ShowMessage("任務啟動失敗；請檢查 Mission 與 Drone 場景參考。");
                return;
            }

            placementEditor.EndEditing();
            state = FlowState.IntroducingMission;
            introView = view;
            introDockLocalPosition = view.localPosition;
            // XR 保留開始前的世界朝向，整段只平移 Rig，絕不寫入眼睛追蹤姿態。
            introDockLocalRotation = IsXR
                ? Quaternion.Inverse(view.parent.rotation) * editingRotation : view.localRotation;
            introCameras = view.GetComponentsInChildren<Camera>(true);
            introCullingMasks = new int[introCameras.Length];
            int bodyLayer = LayerMask.NameToLayer("DroneBody");
            for (int index = 0; index < introCameras.Length; index++)
            {
                introCullingMasks[index] = introCameras[index].cullingMask;
                if (bodyLayer >= 0)
                    introCameras[index].cullingMask |= 1 << bodyLayer;
            }
            view.SetPositionAndRotation(editingPosition, editingRotation);
            introRoutine = StartCoroutine(PlayMissionIntroduction(enemyPosition));
        }

        private bool IsXR => Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive;

        private IEnumerator PlayMissionIntroduction(Vector3 enemyPosition)
        {
            Vector3 target = enemyPosition + Vector3.up * 1.2f;
            Vector3 dockPosition = introView.parent.TransformPoint(introDockLocalPosition);
            Quaternion dockRotation = introView.parent.rotation * introDockLocalRotation;
            Vector3 toDrone = Vector3.ProjectOnPlane(dockPosition - enemyPosition, Vector3.up).normalized;
            if (toDrone.sqrMagnitude < 0.01f) toDrone = Vector3.back;
            Vector3 observation = FindEnemyObservationPosition(enemyPosition, toDrone);

            SetStatusOverlay(true, "正在靠近敵人位置\n鏡頭引導期間暫停操作與計時");
            yield return TravelIntroPath(new List<Vector3> { introView.position, observation },
                introApproachSeconds, target, null);
            SetStatusOverlay(true, "記住敵人所在位置\n稍後將沿光圈路徑返回無人機");
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, introEnemyHoldSeconds));

            List<Vector3> route = new List<Vector3> { introView.position };
            for (int index = mission.Checkpoints.Count - 1; index >= 0; index--)
                route.Add(mission.Checkpoints[index].transform.position);
            Vector3 dockApproach = dockPosition - dockRotation * Vector3.forward * 3f + Vector3.up * 1.5f;
            route.Add(dockApproach);
            SetStatusOverlay(true, "沿光圈路徑返回無人機\n回到第一人稱後即可操控");
            yield return TravelIntroPath(route, introReturnSeconds, target, dockRotation);

            SetStatusOverlay(false, "");
            yield return TravelIntroPath(new List<Vector3> { introView.position, dockPosition },
                introDockSeconds, target, dockRotation, true);
            RestoreIntroView();
            introRoutine = null;
            if (mission.ActivatePreparedRound())
            {
                drone.enabled = true;
                state = FlowState.Mission;
            }
            Debug.Log(
                $"[MR2FLY] Global scenario started at {selection.Latitude:F6}, {selection.Longitude:F6}; selected area {selection.SizeMeters:0}m.");
        }

        private Vector3 FindEnemyObservationPosition(Vector3 enemyPosition, Vector3 towardDrone)
        {
            Vector3 target = enemyPosition + Vector3.up * 1.2f;
            for (int index = 0; index < 8; index++)
            {
                Vector3 direction = Quaternion.Euler(0f, index * 45f, 0f) * towardDrone;
                Vector3 candidate = enemyPosition + direction * Mathf.Max(2f, introEnemyDistance)
                    + Vector3.up * Mathf.Max(1f, introEnemyHeight);
                Vector3 delta = candidate - target;
                bool blocked = false;
                foreach (RaycastHit hit in Physics.SphereCastAll(target, 0.3f, delta.normalized, delta.magnitude,
                             ~0, QueryTriggerInteraction.Ignore))
                    if (IsTilesetCollider(hit.collider)) { blocked = true; break; }
                if (!blocked) return candidate;
            }
            return enemyPosition + Vector3.up * Mathf.Max(6f, introEnemyHeight);
        }

        private IEnumerator TravelIntroPath(List<Vector3> points, float seconds, Vector3 target,
            Quaternion? finalRotation, bool docking = false)
        {
            List<Vector3> samples = BuildIntroSamples(points, !docking);
            float[] lengths = new float[samples.Count];
            for (int index = 1; index < samples.Count; index++)
                lengths[index] = lengths[index - 1] + Vector3.Distance(samples[index - 1], samples[index]);
            float duration = Mathf.Max(0.1f, seconds);
            float elapsed = 0f;
            int segment = 1;
            Quaternion initialRotation = introView.rotation;
            while (elapsed < duration)
            {
                elapsed = Mathf.Min(duration, elapsed + Mathf.Min(Time.unscaledDeltaTime, 0.05f));
                float t = elapsed / duration;
                float eased = Mathf.SmoothStep(0f, 1f, t);
                float distance = lengths[lengths.Length - 1] * eased;
                while (segment < samples.Count - 1 && distance > lengths[segment]) segment++;
                float segmentLength = lengths[segment] - lengths[segment - 1];
                introView.position = Vector3.Lerp(samples[segment - 1], samples[segment],
                    segmentLength > 0.0001f ? (distance - lengths[segment - 1]) / segmentLength : 1f);
                if (!IsXR)
                {
                    Vector3 direction = target - introView.position;
                    Quaternion look = direction.sqrMagnitude > 0.01f
                        ? Quaternion.LookRotation(direction, Vector3.up) : initialRotation;
                    Quaternion rotation = docking
                        ? Quaternion.Slerp(initialRotation, finalRotation ?? initialRotation, eased)
                        : Quaternion.Slerp(initialRotation, look, Mathf.SmoothStep(0f, 1f, t * 3f));
                    if (finalRotation.HasValue && !docking)
                        rotation = Quaternion.Slerp(rotation, finalRotation.Value,
                            Mathf.SmoothStep(0f, 1f, (t - 0.7f) / 0.3f));
                    introView.rotation = rotation;
                }
                if (docking && Vector3.Distance(introView.position, points[points.Count - 1]) < 0.45f)
                    RestoreIntroCulling();
                yield return null;
            }
        }

        private List<Vector3> BuildIntroSamples(List<Vector3> points, bool keepAboveSurface)
        {
            List<Vector3> samples = new List<Vector3> { points[0] };
            float rayHeight = points[0].y + 500f;
            foreach (Vector3 point in points) rayHeight = Mathf.Max(rayHeight, point.y + 500f);
            for (int index = 0; index < points.Count - 1; index++)
            {
                Vector3 p0 = points[Mathf.Max(0, index - 1)];
                Vector3 p1 = points[index];
                Vector3 p2 = points[index + 1];
                Vector3 p3 = points[Mathf.Min(points.Count - 1, index + 2)];
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(p1, p2) / 5f), 8, 128);
                for (int step = 1; step <= steps; step++)
                {
                    float t = (float)step / steps;
                    Vector3 point = 0.5f * (2f * p1 + (-p0 + p2) * t
                        + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
                        + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);
                    bool endpoint = index == points.Count - 2 && step == steps;
                    if (keepAboveSurface && !endpoint && TryTilesetHit(
                            new Ray(new Vector3(point.x, rayHeight, point.z), Vector3.down), out RaycastHit hit))
                        point.y = Mathf.Max(point.y, hit.point.y + 2f);
                    samples.Add(point);
                }
            }
            return samples;
        }

        private void RestoreIntroCulling()
        {
            if (introCameras == null) return;
            for (int index = 0; index < introCameras.Length; index++)
                if (introCameras[index] != null) introCameras[index].cullingMask = introCullingMasks[index];
        }

        private void RestoreIntroView()
        {
            if (introView != null)
                introView.SetLocalPositionAndRotation(introDockLocalPosition, introDockLocalRotation);
            RestoreIntroCulling();
            introView = null;
            introCameras = null;
            introCullingMasks = null;
        }
        internal bool TryTilesetHit(Ray ray, out RaycastHit result)
        {
            RaycastHit[] hits = Physics.RaycastAll(ray, 2500f, ~0, QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            result = default;
            foreach (RaycastHit hit in hits)
            {
                Cesium3DTileset owner = hit.collider.GetComponentInParent<Cesium3DTileset>();
                if (owner != photorealisticTiles || hit.distance >= closestDistance)
                    continue;
                closestDistance = hit.distance;
                result = hit;
            }
            return closestDistance < float.MaxValue && result.normal.y >= 0.65f;
        }

        private void ConfigureOverviewPose()
        {
            float halfSize = selection.SizeMeters * 0.5f;
            float distance = Mathf.Min(overviewDistance, Mathf.Max(60f, halfSize * 0.85f));
            float height = Mathf.Min(overviewHeight, Mathf.Max(90f, halfSize * 0.9f));
            Vector3 position = new Vector3(0f, height, -distance);
            Quaternion rotation = Quaternion.LookRotation(-position.normalized, Vector3.up);
            if (Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive)
                rotation = Quaternion.identity;
            drone.ResetForRound(position, rotation);
            drone.enabled = false;
            placementCamera = FindGameplayCamera();
        }

        internal bool IsTilesetCollider(Collider collider)
        {
            return collider.GetComponentInParent<Cesium3DTileset>() == photorealisticTiles;
        }
        private void ResolveReferences()
        {
            mapSelectionPanel ??= GetComponent<MR2FLYMapSelectionPanel>();
            georeference ??= FindFirstObjectByType<CesiumGeoreference>(FindObjectsInactive.Include);
            mission ??= FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            drone ??= FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            if (photorealisticTiles == null)
            {
                foreach (Cesium3DTileset tileset in FindObjectsByType<Cesium3DTileset>(
                             FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (tileset.ionAssetID == 2275207)
                    {
                        photorealisticTiles = tileset;
                        break;
                    }
            }
            if (fixedCampusRoot == null)
                fixedCampusRoot = GameObject.Find("MR2FLY Generated STUST Campus");
        }

        private bool ValidateReferences()
        {
            if (mapSelectionPanel != null && georeference != null && photorealisticTiles != null &&
                mission != null && drone != null)
                return true;

            Debug.LogError(
                "[MR2FLY] Global scenario flow requires Map Selection, Cesium Georeference, Google Photorealistic tiles, Mission, and Drone references.",
                this);
            return false;
        }

        private Camera FindGameplayCamera()
        {
            Transform centerEye = drone != null
                ? drone.transform.Find("FPSView/OVRCameraRig/TrackingSpace/CenterEyeAnchor")
                : null;
            Camera camera = centerEye != null ? centerEye.GetComponent<Camera>() : Camera.main;
            return camera != null ? camera : FindFirstObjectByType<Camera>(FindObjectsInactive.Include);
        }

        private void BuildStatusOverlay()
        {
            Camera targetCamera = placementCamera != null ? placementCamera : Camera.main;
            overlayRoot = new GameObject("全球場景流程狀態", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlayRoot.transform.SetParent(transform, false);
            Canvas canvas = overlayRoot.GetComponent<Canvas>();
            canvas.renderMode = targetCamera != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = targetCamera;
            canvas.planeDistance = targetCamera != null ? Mathf.Max(0.25f, targetCamera.nearClipPlane + 0.06f) : 0.5f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 32100;
            CanvasScaler scaler = overlayRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panel = new GameObject("狀態底板", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(overlayRoot.transform, false);
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.anchoredPosition = new Vector2(0f, -25f);
            panelRect.sizeDelta = new Vector2(1240f, 150f);
            panel.GetComponent<Image>().color = new Color(0.02f, 0.035f, 0.05f, 0.9f);
            panel.GetComponent<Image>().raycastTarget = false;

            statusText = MR2FLY.MR2FLYMissionHUD.CreateText(
                "流程說明", panelRect, MR2FLY.MR2FLYMissionHUD.CreateChineseFont(), 31, TextAnchor.MiddleCenter);
            statusText.rectTransform.anchorMin = Vector2.zero;
            statusText.rectTransform.anchorMax = Vector2.one;
            statusText.rectTransform.offsetMin = new Vector2(24f, 12f);
            statusText.rectTransform.offsetMax = new Vector2(-24f, -12f);
        }

        private void SetStatusOverlay(bool visible, string message)
        {
            if (overlayRoot != null)
                overlayRoot.SetActive(visible);
            if (statusText != null)
                statusText.text = message;
        }

    }
}
