#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using CesiumForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.UI;

namespace MR2FLY.Geospatial.Editor
{
    public static class MR2FLYGlobalScenarioSetup
    {
        private const string PreviewScenePath = "Assets/MR2FLY/Scenes/CesiumPreview.unity";
        private const string ResultScenePath = "Assets/MR2FLY/Scenes/MR2FLY_Result.unity";
        private const string FlowRootName = "MR2FLY Global Scenario";
        private const long GooglePhotorealisticAssetId = 2275207;
        private const string SmokeRequestedKey = "MR2FLY.GlobalScenarioSmokeRequested";
        private const string SmokeResultKey = "MR2FLY.GlobalScenarioSmokeResult";
        private static double smokeStartTime;
        private static bool smokeIsFinishing;
        private static bool smokeExitQueued;

        [MenuItem("MR2FLY/Map/Create Global 2D To 3D Training Flow")]
        public static void CreateGlobalTrainingScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before rebuilding the global training scene.");

            CesiumSTUSTPreviewGenerator.CreatePreview();
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != PreviewScenePath)
                throw new InvalidOperationException("Cesium preview creation did not open the expected scene.");

            CesiumGeoreference georeference =
                UnityEngine.Object.FindFirstObjectByType<CesiumGeoreference>(FindObjectsInactive.Include);
            MR2FLYDroneController drone =
                UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            MR2FLYMissionController mission =
                UnityEngine.Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            if (georeference == null || drone == null || mission == null || campus == null)
                throw new InvalidOperationException(
                    "The preview must contain Cesium Georeference, the current Drone, Mission, and generated campus.");

            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            if (google == null)
            {
                GameObject googleObject = new GameObject("Google Photorealistic 3D Tiles");
                googleObject.transform.SetParent(georeference.transform, false);
                google = googleObject.AddComponent<Cesium3DTileset>();
            }
            google.tilesetSource = CesiumDataSource.FromCesiumIon;
            google.ionAssetID = GooglePhotorealisticAssetId;
            google.maximumScreenSpaceError = 32f;
            google.maximumCachedBytes = 256L * 1024L * 1024L;
            google.preloadSiblings = false;
            google.createPhysicsMeshes = true;
            google.showCreditsOnScreen = true;
            google.gameObject.SetActive(true);

            Cesium3DTileset terrain = FindTileset(1);
            if (terrain != null)
                terrain.gameObject.SetActive(false);
            campus.SetActive(false);

            SerializedObject serializedMission = new SerializedObject(mission);
            serializedMission.FindProperty("campusGround").objectReferenceValue = null;
            serializedMission.FindProperty("beginRoundOnStart").boolValue = false;
            serializedMission.ApplyModifiedPropertiesWithoutUndo();

            GameObject existingFlow = GameObject.Find(FlowRootName);
            if (existingFlow != null)
                UnityEngine.Object.DestroyImmediate(existingFlow);
            GameObject flowRoot = new GameObject(FlowRootName);
            MR2FLYMapSelectionPanel mapPanel = flowRoot.AddComponent<MR2FLYMapSelectionPanel>();
            MR2FLYGlobalScenarioFlowController flow = flowRoot.AddComponent<MR2FLYGlobalScenarioFlowController>();
            MR2FLYEnemyPlacementEditor placement = flowRoot.AddComponent<MR2FLYEnemyPlacementEditor>();
            SerializedObject serializedPlacement = new SerializedObject(placement);
            SerializedProperty types = serializedPlacement.FindProperty("enemyTypes");
            types.arraySize = 1;
            types.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<MR2FLYEnemyDefinition>(
                "Assets/MR2FLY/Gameplay/Prefabs/MR2FLY_SurvivalistDefinition.asset");
            serializedPlacement.ApplyModifiedPropertiesWithoutUndo();
            SerializedObject serializedFlow = new SerializedObject(flow);
            serializedFlow.FindProperty("mapSelectionPanel").objectReferenceValue = mapPanel;
            serializedFlow.FindProperty("georeference").objectReferenceValue = georeference;
            serializedFlow.FindProperty("photorealisticTiles").objectReferenceValue = google;
            serializedFlow.FindProperty("mission").objectReferenceValue = mission;
            serializedFlow.FindProperty("drone").objectReferenceValue = drone;
            serializedFlow.FindProperty("fixedCampusRoot").objectReferenceValue = campus;
            serializedFlow.ApplyModifiedPropertiesWithoutUndo();

            if (!File.Exists(ResultScenePath))
                throw new FileNotFoundException("Rebuild the MR2FLY result scene before creating the global flow.", ResultScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(PreviewScenePath, true),
                new EditorBuildSettingsScene(ResultScenePath, true)
            };
            PlayerSettings.Android.forceInternetPermission = true;

            EditorUtility.SetDirty(mission);
            EditorUtility.SetDirty(flowRoot);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, PreviewScenePath);
            AssetDatabase.SaveAssets();
            ValidateGlobalTrainingScene();
            Selection.activeGameObject = flowRoot;
            Debug.Log("[MR2FLY] GLOBAL 2D TO 3D TRAINING FLOW CREATED");
        }

        [MenuItem("MR2FLY/Map/Validate Global 2D To 3D Training Flow")]
        public static void ValidateGlobalTrainingScene()
        {
            if (SceneManager.GetActiveScene().path != PreviewScenePath)
                EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);

            MR2FLYGlobalScenarioFlowController flow =
                UnityEngine.Object.FindFirstObjectByType<MR2FLYGlobalScenarioFlowController>(FindObjectsInactive.Include);
            MR2FLYMapSelectionPanel map =
                UnityEngine.Object.FindFirstObjectByType<MR2FLYMapSelectionPanel>(FindObjectsInactive.Include);
            MR2FLYMissionController mission =
                UnityEngine.Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            MR2FLYDroneController drone =
                UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            GameObject campus = FindInactiveRoot(STUSTCampusSceneGenerator.GeneratedRootName);
            if (flow == null || map == null || mission == null || drone == null)
                throw new InvalidOperationException("Global flow, map selection, mission, or drone is missing.");
            if (google == null || !google.gameObject.activeSelf || !google.createPhysicsMeshes ||
                !google.showCreditsOnScreen)
                throw new InvalidOperationException("Google Photorealistic 3D Tiles must be active with physics and credits.");
            if (campus == null)
                throw new InvalidOperationException("The fixed STUST campus must remain available for the global flow.");

            string[] enabledScenes = EditorBuildSettings.scenes
                .Where(item => item.enabled)
                .Select(item => item.path)
                .ToArray();
            if (enabledScenes.Length != 2 ||
                enabledScenes[0] != PreviewScenePath ||
                enabledScenes[1] != ResultScenePath)
                throw new InvalidOperationException("Build Settings must contain CesiumPreview followed by MR2FLY_Result.");
            if (!PlayerSettings.Android.forceInternetPermission)
                throw new InvalidOperationException("Android Internet permission is required for streamed maps.");

            Debug.Log("[MR2FLY] GLOBAL 2D TO 3D TRAINING FLOW VALIDATION PASSED");
        }

        [MenuItem("MR2FLY/Map/Run Global Flow Play Mode Smoke Test")]
        public static void RunPlayModeSmokeTest()
        {
            ValidateGlobalTrainingScene();
            SessionState.SetBool(SmokeRequestedKey, true);
            SessionState.SetBool(SmokeResultKey, false);
            smokeIsFinishing = false;
            smokeExitQueued = false;
            SubscribeSmokeTest();
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void RestoreSmokeTestAfterReload()
        {
            if (SessionState.GetBool(SmokeRequestedKey, false))
                SubscribeSmokeTest();
        }

        private static void SubscribeSmokeTest()
        {
            EditorApplication.playModeStateChanged -= HandleSmokePlayModeState;
            EditorApplication.playModeStateChanged += HandleSmokePlayModeState;
            if (EditorApplication.isPlaying)
                BeginSmokePolling();
        }

        private static void HandleSmokePlayModeState(PlayModeStateChange change)
        {
            if (!SessionState.GetBool(SmokeRequestedKey, false))
                return;

            if (change == PlayModeStateChange.EnteredPlayMode)
                BeginSmokePolling();
            else if (change == PlayModeStateChange.EnteredEditMode)
                FinishSmokeTest();
        }

        private static void BeginSmokePolling()
        {
            smokeStartTime = EditorApplication.timeSinceStartup;
            smokeIsFinishing = false;
            EditorApplication.update -= PollSmokeTest;
            EditorApplication.update += PollSmokeTest;
        }

        private static void PollSmokeTest()
        {
            if (!EditorApplication.isPlaying || smokeIsFinishing ||
                EditorApplication.timeSinceStartup - smokeStartTime < 2.0)
                return;

            smokeIsFinishing = true;
            EditorApplication.update -= PollSmokeTest;
            bool passed = false;
            try
            {
                MR2FLYGlobalScenarioFlowController flow =
                    UnityEngine.Object.FindFirstObjectByType<MR2FLYGlobalScenarioFlowController>();
                MR2FLYMapSelectionPanel map =
                    UnityEngine.Object.FindFirstObjectByType<MR2FLYMapSelectionPanel>();
                MR2FLYMissionController mission =
                    UnityEngine.Object.FindFirstObjectByType<MR2FLYMissionController>();
                MR2FLYDroneController drone =
                    UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>();
                GameObject campus = FindInactiveRoot(STUSTCampusSceneGenerator.GeneratedRootName);
                if (flow == null || map == null || mission == null || drone == null)
                    throw new InvalidOperationException("Runtime global flow objects were not created.");
                if (map.GetComponentInChildren<Canvas>() == null)
                    throw new InvalidOperationException("The runtime 2D map UI was not built.");
                if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
                    throw new InvalidOperationException("The runtime map UI EventSystem was not built.");

                RectTransform viewport = FindNamedComponent<RectTransform>(map, "地圖視窗");
                RectTransform selectionOutline = FindNamedComponent<RectTransform>(map, "選取範圍");
                RectTransform centerReticle = FindNamedComponent<RectTransform>(map, "中心準星");
                if (viewport == null || !Mathf.Approximately(viewport.sizeDelta.x, viewport.sizeDelta.y))
                    throw new InvalidOperationException("The 2D map viewport is not 1:1.");
                if (selectionOutline == null || centerReticle == null ||
                    selectionOutline.anchoredPosition.sqrMagnitude > 0.001f ||
                    centerReticle.anchoredPosition.sqrMagnitude > 0.001f)
                    throw new InvalidOperationException("The selection outline and center reticle are not concentric.");

                InputField search = FindNamedComponent<InputField>(map, "地名輸入");
                InputField latitude = FindNamedComponent<InputField>(map, "緯度輸入");
                InputField longitude = FindNamedComponent<InputField>(map, "經度輸入");
                InputField size = FindNamedComponent<InputField>(map, "範圍輸入");
                Button apply = FindNamedComponent<Button>(map, "套用座標與範圍");
                Button load = FindNamedComponent<Button>(map, "載入選區 3D");
                if (search == null || latitude == null || longitude == null || size == null ||
                    apply == null || load == null)
                    throw new InvalidOperationException("The searchable and editable map fields were not built.");

                search.text = "南臺科技大學";
                if (search.text != "南臺科技大學")
                    throw new InvalidOperationException("The place input did not preserve Chinese text.");
                latitude.text = "25.033964";
                longitude.text = "121.564468";
                size.text = "500";
                apply.onClick.Invoke();

                MR2FLYMapSelection appliedSelection = map.CurrentSelection;
                if (Math.Abs(appliedSelection.Latitude - 25.033964) > 0.000001 ||
                    Math.Abs(appliedSelection.Longitude - 121.564468) > 0.000001 ||
                    Math.Abs(appliedSelection.SizeMeters - 500f) > 0.01f)
                    throw new InvalidOperationException("Editable center coordinates or selection size were not applied.");

                load.onClick.Invoke();
                Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
                CesiumPolygonRasterOverlay clipOverlay =
                    google != null ? google.GetComponent<CesiumPolygonRasterOverlay>() : null;
                if (clipOverlay == null || !clipOverlay.invertSelection || !clipOverlay.excludeSelectedTiles ||
                    clipOverlay.polygons == null || clipOverlay.polygons.Count != 1)
                    throw new InvalidOperationException("The selected-area Cesium clipping overlay was not configured.");

                SplineContainer clipSpline = clipOverlay.polygons[0].GetComponent<SplineContainer>();
                BezierKnot[] knots = clipSpline != null && clipSpline.Splines.Count == 1
                    ? clipSpline.Splines[0].ToArray()
                    : Array.Empty<BezierKnot>();
                float expectedHalfSize = appliedSelection.SizeMeters * 0.5f;
                if (knots.Length != 4 || knots.Any(knot =>
                        Mathf.Abs(Mathf.Abs(knot.Position.x) - expectedHalfSize) > 0.01f ||
                        Mathf.Abs(Mathf.Abs(knot.Position.z) - expectedHalfSize) > 0.01f))
                    throw new InvalidOperationException("The Cesium clipping spline does not match the selected square size.");
                if (mission.RoundIsActive)
                    throw new InvalidOperationException("Mission started before the player selected and placed an enemy.");
                if (drone.enabled)
                    throw new InvalidOperationException("Drone controls were not paused during map selection.");
                if (campus == null || campus.activeSelf)
                    throw new InvalidOperationException("The fixed STUST campus became active in the global flow.");
                passed = true;
                Debug.Log("[MR2FLY] GLOBAL FLOW PLAY MODE SMOKE TEST PASSED");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            SessionState.SetBool(SmokeResultKey, passed);
            EditorApplication.isPlaying = false;
        }

        private static void FinishSmokeTest()
        {
            if (smokeExitQueued)
                return;
            smokeExitQueued = true;
            EditorApplication.update -= PollSmokeTest;
            EditorApplication.playModeStateChanged -= HandleSmokePlayModeState;
            bool passed = SessionState.GetBool(SmokeResultKey, false);
            SessionState.SetBool(SmokeRequestedKey, false);
            if (Application.isBatchMode)
                EditorApplication.Exit(passed ? 0 : 1);
        }

        private static T FindNamedComponent<T>(Component root, string objectName) where T : Component
        {
            return root.GetComponentsInChildren<T>(true)
                .FirstOrDefault(item => item.name == objectName);
        }
        private static Cesium3DTileset FindTileset(long assetId)
        {
            return UnityEngine.Object.FindObjectsByType<Cesium3DTileset>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(item => item.ionAssetID == assetId);
        }

        private static GameObject FindInactiveRoot(string objectName)
        {
            Scene scene = SceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
                foreach (Transform candidate in transforms)
                    if (candidate.name == objectName)
                        return candidate.gameObject;
            }
            return null;
        }
    }
}
#endif
