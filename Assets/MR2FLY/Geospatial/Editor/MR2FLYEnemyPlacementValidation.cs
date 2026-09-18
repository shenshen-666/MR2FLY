#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CesiumForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MR2FLY.Geospatial.Editor
{
    // 使用正式場景與可重現碰撞幾何，避免以網路圖磚的載入時序決定測試成敗。
    public static class MR2FLYEnemyPlacementValidation
    {
        private const string RequestedKey = "MR2FLY.EnemyPlacementValidation";
        private static double startTime;
        private static bool finished;
        private static bool passed;
        private static bool introStarted;
        private static MR2FLYGlobalScenarioFlowController introFlow;
        private static MR2FLYMissionController introMission;
        private static MR2FLYDroneController introDrone;
        private static GameObject introEnemy;
        private static Transform introView;
        private static Camera introCamera;
        private static Vector3 fixedDronePosition;
        private static Vector3 fixedEnemyPosition;
        private static Vector3 expectedDockLocalPosition;
        private static Quaternion expectedDockLocalRotation;
        private static int originalCullingMask;
        private static float introStartedAt;
        private static float holdStartedAt;
        private static Vector3 holdPosition;
        private static bool returnObserved;
        private static bool dockObserved;
        private static Vector3 previousViewPosition;
        private static readonly System.Text.StringBuilder validationLog = new System.Text.StringBuilder();

        [MenuItem("MR2FLY/Map/Validate Enemy Placement Play Mode")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before validation.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            MR2FLYGlobalScenarioSetup.ValidateGlobalTrainingScene();
            Check(Object.FindFirstObjectByType<MR2FLYEnemyPlacementEditor>() != null, "Scene has placement editor");
            // 不保存測試期間的停用狀態；離開 Play Mode 後重新載入原場景。
            Object.FindFirstObjectByType<MR2FLYMapSelectionPanel>().enabled = false;
            Object.FindFirstObjectByType<CesiumGeoreference>().gameObject.SetActive(false);
            SessionState.SetBool(RequestedKey, true);
            Subscribe();
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void Resume()
        {
            if (SessionState.GetBool(RequestedKey, false)) Subscribe();
        }

        private static void Subscribe()
        {
            EditorApplication.playModeStateChanged -= StateChanged;
            EditorApplication.playModeStateChanged += StateChanged;
            if (EditorApplication.isPlaying) BeginPoll();
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode) BeginPoll();
            if (state != PlayModeStateChange.EnteredEditMode) return;
            SessionState.SetBool(RequestedKey, false);
            EditorApplication.playModeStateChanged -= StateChanged;
            EditorSceneManager.OpenScene("Assets/MR2FLY/Scenes/CesiumPreview.unity");
            if (Application.isBatchMode) EditorApplication.Exit(passed ? 0 : 1);
        }

        private static void BeginPoll()
        {
            startTime = EditorApplication.timeSinceStartup;
            finished = false;
            passed = false;
            introStarted = false;
            holdStartedAt = -1f;
            returnObserved = false;
            dockObserved = false;
            validationLog.Clear();
            Application.logMessageReceived -= RecordLog;
            Application.logMessageReceived += RecordLog;
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || finished || EditorApplication.timeSinceStartup - startTime < 2)
                return;
            try
            {
                if (!introStarted)
                {
                    ValidateRuntime();
                    introStarted = true;
                    return;
                }
                if (!ValidateIntroduction()) return;
                passed = true;
                Debug.Log("[MR2FLY] ENEMY PLACEMENT PLAY MODE VALIDATION PASSED");
            }
            catch (Exception error) { Debug.LogException(error); }
            finished = true;
            EditorApplication.update -= Poll;
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/EnemyPlacement-Introduction-Result.txt", passed ? "PASS" : "FAIL - see EnemyPlacement-Introduction.log");
            File.WriteAllText("Logs/EnemyPlacement-Introduction.log", validationLog.ToString());
            Application.logMessageReceived -= RecordLog;
            EditorApplication.isPlaying = false;
        }

        private static void RecordLog(string message, string stack, LogType type)
        {
            if (message.StartsWith("[MR2FLY]") || stack.Contains("MR2FLYEnemyPlacementValidation"))
                validationLog.AppendLine(message);
        }

        private static void ValidateRuntime()
        {
            MR2FLYGlobalScenarioFlowController flow = Object.FindFirstObjectByType<MR2FLYGlobalScenarioFlowController>();
            MR2FLYEnemyPlacementEditor editor = flow.GetComponent<MR2FLYEnemyPlacementEditor>();
            MR2FLYDroneController drone = Object.FindFirstObjectByType<MR2FLYDroneController>();
            MR2FLYMissionController mission = Object.FindFirstObjectByType<MR2FLYMissionController>();
            Camera camera = drone.transform.Find("FPSView/OVRCameraRig/TrackingSpace/CenterEyeAnchor").GetComponent<Camera>();
            Check(!mission.RoundIsActive && !drone.enabled, "Editing does not start flight or mission");
            EventSystem events = EventSystem.current;
            if (events == null)
                events = new GameObject("配置測試 EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).GetComponent<EventSystem>();

            GameObject tilesRoot = new GameObject("配置測試表面");
            tilesRoot.SetActive(false);
            Cesium3DTileset tiles = tilesRoot.AddComponent<Cesium3DTileset>();
            tiles.enabled = false;
            tilesRoot.SetActive(true);
            GameObject ground = Cube("測試地面", tilesRoot.transform, new Vector3(0f, -0.5f, 0f), new Vector3(800f, 1f, 800f));
            GameObject wall = Cube("遮擋牆", tilesRoot.transform, new Vector3(0f, 3f, 0f), new Vector3(8f, 6f, 1f));
            Set(flow, "photorealisticTiles", tiles);
            Set(flow, "selection", new MR2FLYMapSelection(120.2, 23.0, 500f, "配置測試"));
            FieldInfo state = Field(flow, "state");
            state.SetValue(flow, Enum.Parse(state.FieldType, "PlacingEnemy"));

            MR2FLYEnemyDefinition original = AssetDatabase.LoadAssetAtPath<MR2FLYEnemyDefinition>(
                "Assets/MR2FLY/Gameplay/Prefabs/MR2FLY_SurvivalistDefinition.asset");
            Check(original != null && original.Prefab == mission.DefaultEnemyPrefab, "Default type references the existing enemy");
            GameObject alternate = new GameObject("第二種類測試模型");
            alternate.SetActive(false);
            Cube("替代外觀", alternate.transform, Vector3.up, new Vector3(1f, 2f, 1f));
            alternate.AddComponent<MR2FLYEnemySoldier>();
            alternate.SetActive(true);
            alternate.transform.position = new Vector3(1000f, 0f, 1000f);
            MR2FLYEnemyDefinition alternative = ScriptableObject.CreateInstance<MR2FLYEnemyDefinition>();
            Set(alternative, "displayName", "第二種類測試");
            Set(alternative, "prefab", alternate);
            Set(editor, "enemyTypes", new[] { original, null, alternative });

            drone.ResetForRound(new Vector3(0f, 8f, -12f), Quaternion.Euler(28f, 0f, 0f));
            Invoke(editor, "BeginEditing", flow, drone, camera, 500f, mission.DefaultEnemyPrefab);
            Check(!events.sendNavigationEvents, "Enter does not also submit a selected UI button");
            Physics.SyncTransforms();
            // 測試同一個回呼內立即點擊；先完成 Canvas 版面，對齊玩家下一幀看到的範圍。
            Canvas.ForceUpdateCanvases();
            Check(!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)Field(editor, "panelRect").GetValue(editor),
                new Vector2(Screen.width / 2f, Screen.height / 2f), camera), "Mouse look test starts outside placement panel");

            Mouse mouse = InputSystem.AddDevice<Mouse>();
            InputSettings.EditorInputBehaviorInPlayMode inputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            try
            {
                UpdateGameInput();
                InputState.Change(mouse, new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) }
                    .WithButton(MouseButton.Right), InputState.currentUpdateType);
                mouse.MakeCurrent();
                Check(mouse.rightButton.isPressed, "Virtual mouse state reaches game input");
                Invoke(editor, "UpdateDesktopInput");
                Check(!(bool)Field(editor, "looking").GetValue(editor), "Right mouse no longer controls view");
                UpdateGameInput();
                InputState.Change(mouse, new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) }
                    .WithButton(MouseButton.Middle), InputState.currentUpdateType);
                mouse.MakeCurrent();
                Invoke(editor, "UpdateDesktopInput");
                Check((bool)Field(editor, "looking").GetValue(editor),
                    $"Middle mouse controls view (pressed={mouse.middleButton.isPressed}, edge={mouse.middleButton.wasPressedThisFrame})");
                UpdateGameInput();
                InputState.Change(mouse, new MouseState(), InputState.currentUpdateType);
                Invoke(editor, "UpdateDesktopInput");
                Check(!(bool)Field(editor, "looking").GetValue(editor), "Releasing middle mouse releases view");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.editorInputBehaviorInPlayMode = inputBehavior;
            }
            Invoke(flow, "ConfirmEnemyPlacement");
            Check(!mission.RoundIsActive, "Cannot start with no enemy");
            Check(!(bool)Invoke(editor, "TryPlace", new Ray(new Vector3(0f, 2f, -8f), new Vector3(0f, -0.1f, 1f))),
                "Wall blocks a floor behind it");
            Check(!(bool)Invoke(editor, "TryPlace", new Ray(new Vector3(300f, 8f, 0f), Vector3.down)), "Out of bounds is rejected");
            wall.SetActive(false);
            Physics.SyncTransforms();
            Check((bool)Invoke(editor, "TryPlace", new Ray(new Vector3(0f, 8f, 0f), Vector3.down)), "Flat loaded surface accepts placement");
            Vector3 placed = editor.EnemyPosition;
            Click(editor, "向右旋轉");
            Check(Quaternion.Angle(editor.EnemyRotation, Quaternion.Euler(0f, 15f, 0f)) < 0.01f, "Rotate button changes yaw");
            Click(editor, "下一種類");
            Check(editor.SelectedPrefab == alternate && Vector3.Distance(editor.EnemyPosition, placed) < 0.001f,
                "Type switch skips nulls and preserves position");
            GameObject preview = (GameObject)Field(editor, "previewRoot").GetValue(editor);
            Check(preview.GetComponentsInChildren<Behaviour>(true).All(item => !item.enabled), "Preview behaviour is paused");
            Check(preview.GetComponentsInChildren<Collider>(true).All(item => !item.enabled), "Preview cannot block placement rays");
            Check(preview.transform.GetChild(0).localPosition == Vector3.zero, "Prefab source offset is not copied into preview pose");
            Click(editor, "刪除敵人");
            Invoke(flow, "ConfirmEnemyPlacement");
            Check(!editor.HasPlacement && !mission.RoundIsActive, "Delete clears placement and prevents start");
            Check((bool)Invoke(editor, "TryPlace", new Ray(new Vector3(3f, 8f, 5f), Vector3.down)), "Can place again after deleting");
            ground.SetActive(false);
            Physics.SyncTransforms();
            Invoke(flow, "ConfirmEnemyPlacement");
            Check(!mission.RoundIsActive && editor.HasPlacement, "Unloaded surface blocks start without losing edit state");
            ground.SetActive(true);
            Physics.SyncTransforms();

            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Vector3 before = drone.transform.position;
                UpdateGameInput();
                InputState.Change(keyboard, new KeyboardState(Key.W, Key.Space), InputState.currentUpdateType);
                keyboard.MakeCurrent();
                Invoke(editor, "UpdateDesktopInput");
                Check(Vector3.Distance(before, drone.transform.position) > 0.001f, "WASD and elevation move the editor camera");
                Check(!drone.IsFlying && !drone.enabled, "Editor movement leaves drone gameplay paused");
                UpdateGameInput();
                InputState.Change(keyboard, new KeyboardState(), InputState.currentUpdateType);
                before = drone.transform.position;
                Invoke(editor, "UpdateDesktopInput");
                Check(Vector3.Distance(before, drone.transform.position) < 0.001f, "Releasing movement stops camera");
                Invoke(editor, "SetViewPosition", new Vector3(249f, 8f, 0f));
                Invoke(editor, "MoveView", Vector3.right, 1000f, false);
                Check(drone.transform.position.x <= 249.001f, "Camera stays within selected map area");
            }
            finally { InputSystem.RemoveDevice(keyboard); }

            Click(editor, "上一種類");
            Click(editor, "返回概覽");
            Check(Vector3.Distance(drone.transform.position, new Vector3(0f, 8f, -12f)) < 0.001f,
                "Overview restores view position without changing enemy placement");
            Check(editor.HasPlacement, "Overview retains enemy");
            Check((bool)Invoke(editor, "TryPlace", new Ray(new Vector3(0f, 8f, 0f), Vector3.down)), "Final original enemy placement");
            Canvas.ForceUpdateCanvases();
            ValidateLayout(editor);
            Capture(camera);

            Click(editor, "下一種類");
            Vector3 expectedPosition = editor.EnemyPosition;
            Quaternion expectedRotation = editor.EnemyRotation;
            expectedDockLocalPosition = drone.transform.Find("FPSView").localPosition;
            expectedDockLocalRotation = (Quaternion)Field(drone, "viewPivotStartRotation").GetValue(drone);
            originalCullingMask = camera.cullingMask;
            introStartedAt = Time.realtimeSinceStartup;
            Click(editor, "開始任務");
            GameObject spawned = (GameObject)Field(mission, "enemyObject").GetValue(mission);
            Check(!mission.RoundIsActive && !drone.enabled, "Intro keeps mission and drone controls paused");
            Check(spawned != null && spawned.name.Contains(alternate.name), "Mission spawns selected prefab instead of default");
            Check(Vector3.Distance(spawned.transform.position, expectedPosition) < 0.001f &&
                Quaternion.Angle(spawned.transform.rotation, expectedRotation) < 0.01f, "Mission preserves preview position and heading");
            Check(Object.FindObjectsByType<MR2FLYCheckpointRing>(FindObjectsSortMode.None).Length == 10, "Existing ten checkpoint route is preserved");
            Check(events.sendNavigationEvents && !((GameObject)Field(editor, "uiRoot").GetValue(editor)).activeSelf,
                "UI input and placement cleanup finish after success");
            Check(Field(editor, "previewRoot").GetValue(editor) == null, "No preview remains in mission");
            introFlow = flow;
            introMission = mission;
            introDrone = drone;
            introEnemy = spawned;
            introView = drone.transform.Find("FPSView");
            introCamera = camera;
            fixedDronePosition = drone.transform.position;
            fixedEnemyPosition = spawned.transform.position;
            previousViewPosition = introView.position;
            Check((float)Field(mission, "roundStartTime").GetValue(mission) == 0f, "Intro does not start timer");
            Check((camera.cullingMask & (1 << LayerMask.NameToLayer("DroneBody"))) != 0, "Intro camera can see drone body");
            Invoke(flow, "ConfirmEnemyPlacement");
            Check((GameObject)Field(mission, "enemyObject").GetValue(mission) == spawned, "Repeated Start cannot regenerate mission during intro");
            Object.Destroy(alternate);
            Object.Destroy(alternative);
        }

        private static bool ValidateIntroduction()
        {
            if (Time.realtimeSinceStartup - introStartedAt > 30f)
                throw new InvalidOperationException("Intro failed to hand over within 30 seconds.");
            if (!introMission.RoundIsActive)
            {
                if (introDrone.enabled || introDrone.IsFlying || introDrone.IsStrikeMode ||
                    Vector3.Distance(introDrone.transform.position, fixedDronePosition) > 0.001f ||
                    Vector3.Distance(introEnemy.transform.position, fixedEnemyPosition) > 0.001f)
                    throw new InvalidOperationException("Gameplay moved before the intro completed.");
                introMission.RegisterDetection();
                introMission.TryPassCheckpoint(introMission.Checkpoints[0]);
                string status = ((Text)Field(introFlow, "statusText").GetValue(introFlow)).text;
                if (status.StartsWith("記住"))
                {
                    if (holdStartedAt < 0f)
                    {
                        holdStartedAt = Time.realtimeSinceStartup;
                        holdPosition = introView.position;
                        Check(Vector3.Distance(holdPosition, fixedEnemyPosition) < 10f, "Camera arrives near enemy");
                        Capture(introCamera, "Logs/EnemyIntro-NearEnemy.png");
                    }
                    CheckQuiet(Vector3.Distance(introView.position, holdPosition) < 0.01f, "Camera drifted during enemy hold.");
                }
                else if (status.StartsWith("沿光圈") && !returnObserved)
                {
                    returnObserved = true;
                    Check(holdStartedAt >= 0f && Time.realtimeSinceStartup - holdStartedAt >= 2.9f, "Enemy observation holds for three seconds");
                }
                else if (returnObserved && !dockObserved && !((GameObject)Field(introFlow, "overlayRoot").GetValue(introFlow)).activeSelf)
                {
                    dockObserved = true;
                    Check(Vector3.Distance(introView.position, fixedDronePosition) < 6f, "Return arrives outside drone before docking");
                    Capture(introCamera, "Logs/EnemyIntro-BeforeDock.png");
                }
                previousViewPosition = introView.position;
                return false;
            }
            Check(returnObserved && dockObserved, "Full approach, hold, return and dock sequence completed");
            Check(introDrone.enabled, "Controls unlock after docking");
            Check(introView.parent == introDrone.transform && Vector3.Distance(introView.localPosition, expectedDockLocalPosition) < 0.001f,
                "Camera docks exactly at original FPSView position");
            Check(Quaternion.Angle(introView.localRotation, expectedDockLocalRotation) < 0.01f, "Camera docks at gameplay orientation");
            Check(Vector3.Distance(previousViewPosition, introView.position) < 0.2f, "No position jump at handover");
            Check(introCamera.cullingMask == originalCullingMask, "First-person body visibility is restored");
            Check((int)Field(introMission, "detections").GetValue(introMission) == 0 &&
                (int)Field(introMission, "completedCheckpoints").GetValue(introMission) == 0, "Intro cannot detect enemy or score checkpoints");
            Check(Time.time - (float)Field(introMission, "roundStartTime").GetValue(introMission) < 0.25f,
                "Timer starts at handover and excludes intro duration");
            Check(!introMission.ActivatePreparedRound(), "Repeated activation cannot reset timer");
            Capture(introCamera, "Logs/EnemyIntro-FirstPerson.png");
            return true;
        }

        private static void CheckQuiet(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void UpdateGameInput()
        {
            // 沿用專案的遊戲輸入時序；Change 也明確使用此階段，避免失焦時寫入 Editor 緩衝區。
            InputUpdateType updateType = InputSystem.settings.updateMode == InputSettings.UpdateMode.ProcessEventsInFixedUpdate
                ? InputUpdateType.Fixed : InputUpdateType.Dynamic;
            typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic,
                null, new[] { typeof(InputUpdateType) }, null).Invoke(null, new object[] { updateType });
        }

        private static void ValidateLayout(MR2FLYEnemyPlacementEditor editor)
        {
            foreach (Text text in editor.GetComponentsInChildren<Text>())
                Check(text.preferredHeight <= text.rectTransform.rect.height + 1f, "Text fits: " + text.name);
            Debug.Log("[MR2FLY] PLACEMENT UI LAYOUT PASSED");
        }

        private static void Capture(Camera camera, string path = "Logs/EnemyPlacement-Preview.png")
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            RenderTexture target = RenderTexture.GetTemporary(1920, 1080, 24);
            RenderTexture previous = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = previous;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
        }

        private static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 scale)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = position;
            cube.transform.localScale = scale;
            return cube;
        }

        private static void Click(MR2FLYEnemyPlacementEditor editor, string name)
        {
            Button button = editor.GetComponentsInChildren<Button>(true).Single(item => item.name == name);
            Check(button.interactable, "Button enabled: " + name);
            button.onClick.Invoke();
        }

        private static FieldInfo Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        private static void Set(object target, string name, object value) => Field(target, name).SetValue(target, value);
        private static object Invoke(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Placement validation failed: " + message);
            Debug.Log("[MR2FLY] Placement PASS: " + message);
        }
    }
}
#endif
