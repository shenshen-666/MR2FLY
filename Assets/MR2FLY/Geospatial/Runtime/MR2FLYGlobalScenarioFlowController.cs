using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using CesiumForUnity;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Splines;
using UnityEngine.UI;
using UnityEngine.XR;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace MR2FLY.Geospatial
{
    public sealed class MR2FLYGlobalScenarioFlowController : MonoBehaviour
    {
        private enum FlowState
        {
            SelectingMap,
            LoadingScene,
            PlacingEnemy,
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
        [Tooltip("任務開始時無人機離 3D 表面的高度，單位為公尺。")]
        [SerializeField] private float droneStartHeight = 12f;

        private FlowState state = FlowState.SelectingMap;
        private MR2FLYMapSelection selection;
        private Camera placementCamera;
        private GameObject placementMarker;
        private Vector3 enemyPosition;
        private GameObject overlayRoot;
        private GameObject selectionClipRoot;
        private CesiumCartographicPolygon selectionPolygon;
        private CesiumPolygonRasterOverlay selectionClipOverlay;
        private Text statusText;
        private bool lastQuestTrigger;
        private bool lastQuestPrimary;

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
            BuildStatusOverlay();
            SetStatusOverlay(false, "");
        }

        private void OnDestroy()
        {
            if (mapSelectionPanel != null)
                mapSelectionPanel.SelectionConfirmed -= HandleSelectionConfirmed;
        }

        private void Update()
        {
            if (state != FlowState.PlacingEnemy)
                return;

            bool questTrigger = ReadButton(XRNode.RightHand, XRCommonUsages.triggerButton);
            bool questPrimary = ReadButton(XRNode.RightHand, XRCommonUsages.primaryButton);
            bool desktopPlace = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            bool desktopConfirm = Keyboard.current != null &&
                                  (Keyboard.current.enterKey.wasPressedThisFrame ||
                                   Keyboard.current.numpadEnterKey.wasPressedThisFrame);

            if (desktopPlace || (questTrigger && !lastQuestTrigger))
                TryPlaceEnemy();
            if (desktopConfirm || (questPrimary && !lastQuestPrimary))
                ConfirmEnemyPlacement();

            lastQuestTrigger = questTrigger;
            lastQuestPrimary = questPrimary;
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
            lastQuestTrigger = ReadButton(XRNode.RightHand, XRCommonUsages.triggerButton);
            lastQuestPrimary = ReadButton(XRNode.RightHand, XRCommonUsages.primaryButton);
            SetStatusOverlay(true,
                "敵人配置\nPC：在場景平坦處按左鍵放置，Enter 開始。\nQuest：以頭部中央瞄準，右扳機放置，A 鍵開始。");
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
        private void TryPlaceEnemy()
        {
            if (placementCamera == null)
                placementCamera = FindGameplayCamera();
            if (placementCamera == null)
            {
                SetStatusOverlay(true, "找不到配置用 Camera，無法放置敵人。");
                return;
            }

            Ray ray = Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive
                ? new Ray(placementCamera.transform.position, placementCamera.transform.forward)
                : placementCamera.ScreenPointToRay(Mouse.current != null
                    ? Mouse.current.position.ReadValue()
                    : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));

            if (!TryTilesetHit(ray, out RaycastHit hit))
            {
                SetStatusOverlay(true, "此方向尚未載入可碰撞的 Google 3D 表面；請稍候或改選其他平坦位置。");
                return;
            }

            float halfSize = selection.SizeMeters * 0.5f;
            if (Mathf.Abs(hit.point.x) > halfSize || Mathf.Abs(hit.point.z) > halfSize)
            {
                SetStatusOverlay(true, "該位置超出 2D 地圖選定範圍，請在綠色選區對應的中心範圍內放置。");
                return;
            }

            enemyPosition = hit.point;
            CreateOrMoveMarker(enemyPosition, hit.normal);
            SetStatusOverlay(true,
                $"敵人已放置：({enemyPosition.x:0.0}, {enemyPosition.y:0.0}, {enemyPosition.z:0.0})\nPC 按 Enter；Quest 按 A 開始任務。");
        }

        private void ConfirmEnemyPlacement()
        {
            if (placementMarker == null)
            {
                SetStatusOverlay(true, "請先在寫實 3D 表面放置敵人。");
                return;
            }

            Vector3 horizontalEnemy = Vector3.ProjectOnPlane(enemyPosition, Vector3.up);
            Vector3 awayFromEnemy = horizontalEnemy.sqrMagnitude > 100f
                ? -horizontalEnemy.normalized
                : new Vector3(-1f, 0f, -1f).normalized;
            float startDistance = Mathf.Clamp(selection.SizeMeters * 0.42f, 80f, 420f);
            Vector3 startHorizontal = awayFromEnemy * startDistance;
            Vector3 dronePosition = new Vector3(startHorizontal.x, enemyPosition.y, startHorizontal.z);
            Ray startRay = new Ray(new Vector3(startHorizontal.x, overviewHeight + 600f, startHorizontal.z), Vector3.down);
            if (TryTilesetHit(startRay, out RaycastHit groundHit))
                dronePosition = groundHit.point;
            dronePosition += Vector3.up * droneStartHeight;

            Destroy(placementMarker);
            placementMarker = null;
            drone.enabled = true;
            if (!mission.StartConfiguredRound(dronePosition, enemyPosition))
            {
                drone.enabled = false;
                SetStatusOverlay(true, "任務啟動失敗；請檢查 Mission 與 Drone 場景參考。");
                return;
            }

            state = FlowState.Mission;
            SetStatusOverlay(false, "");
            Debug.Log(
                $"[MR2FLY] Global scenario started at {selection.Latitude:F6}, {selection.Longitude:F6}; selected area {selection.SizeMeters:0}m.");
        }

        private bool TryTilesetHit(Ray ray, out RaycastHit result)
        {
            RaycastHit[] hits = Physics.RaycastAll(ray, 2500f, ~0, QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            result = default;
            foreach (RaycastHit hit in hits)
            {
                Cesium3DTileset owner = hit.collider.GetComponentInParent<Cesium3DTileset>();
                if (owner != photorealisticTiles || hit.distance >= closestDistance || hit.normal.y < 0.25f)
                    continue;
                closestDistance = hit.distance;
                result = hit;
            }
            return closestDistance < float.MaxValue;
        }

        private void ConfigureOverviewPose()
        {
            float halfSize = selection.SizeMeters * 0.5f;
            float distance = Mathf.Min(overviewDistance, Mathf.Max(60f, halfSize * 0.85f));
            float height = Mathf.Min(overviewHeight, Mathf.Max(90f, halfSize * 0.9f));
            Vector3 position = new Vector3(0f, height, -distance);
            Quaternion rotation = Quaternion.LookRotation(-position.normalized, Vector3.up);
            drone.ResetForRound(position, rotation);
            drone.enabled = false;
            placementCamera = FindGameplayCamera();
        }

        private void CreateOrMoveMarker(Vector3 position, Vector3 normal)
        {
            if (placementMarker == null)
            {
                placementMarker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                placementMarker.name = "敵人放置標記";
                Collider markerCollider = placementMarker.GetComponent<Collider>();
                if (markerCollider != null)
                {
                    markerCollider.enabled = false;
                    Destroy(markerCollider);
                }

                Renderer renderer = placementMarker.GetComponent<Renderer>();
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (renderer != null && shader != null)
                {
                    Material material = new Material(shader);
                    if (material.HasProperty("_BaseColor"))
                        material.SetColor("_BaseColor", new Color(1f, 0.12f, 0.05f, 0.9f));
                    else
                        material.color = new Color(1f, 0.12f, 0.05f, 0.9f);
                    renderer.material = material;
                }
                placementMarker.transform.localScale = new Vector3(1.2f, 2.2f, 1.2f);
            }

            placementMarker.transform.position = position + normal.normalized * 2.2f;
            placementMarker.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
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

        private static bool ReadButton(XRNode node, InputFeatureUsage<bool> usage)
        {
            UnityEngine.XR.InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid && device.TryGetFeatureValue(usage, out bool pressed) && pressed;
        }
    }
}
