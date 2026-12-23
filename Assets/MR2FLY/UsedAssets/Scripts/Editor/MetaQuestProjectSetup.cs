#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace MR2FLY.Editor
{
    /// <summary>
    /// Reproducible Meta Quest project baseline matching the project's Meta XR SDK stack.
    /// It creates package-owned rigs and never copies scene objects from another project.
    /// </summary>
    internal static class MetaQuestProjectSetup
    {
        private const string MarkerPath = "ProjectSettings/MR2FLYMetaXRSetup.json";
        private const string ScenePath = "Assets/MR2FLY/Scenes/QuestDev.unity";
        private const string QuestBuildScenePath = "Assets/MR2FLY/Scenes/BattlefieldMission.unity";   // 與電腦版相同的正式遊戲場景
        private const string ResultScenePath = "Assets/MR2FLY/Scenes/MR2FLY_Result.unity";
        // APK 直接輸出到桌面的 MR2FLY-APK 資料夾（使用者要求，方便拷貝與安裝到 Quest）
        private static readonly string BuildPath = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory), "MR2FLY-APK", "MR2FLY-Development.apk");
        private static bool s_Queued;

        [MenuItem("MR2FLY/Meta Quest 3/Apply Project Setup")]
        public static void ApplyProjectSetup()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                QueueSetup();
                return;
            }

            ConfigurePlayer();

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.Log("[MR2FLY] Switching to Android. Meta Quest setup will resume after reload.");
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                return;
            }

            ConfigureOpenXR();
            ConfigureMetaFeatures();
            EnsureDevelopmentSceneExists();
            ConfigureQuestBuildSceneIfAvailable();

            try
            {
                File.WriteAllText(
                    MarkerPath,
                    JsonUtility.ToJson(new SetupMarker
                    {
                        unityVersion = Application.unityVersion,
                        metaXrSdkVersion = "83.0.1",
                        configuredAtUtc = DateTime.UtcNow.ToString("O")
                    }, true));
            }
            catch (IOException e) when (File.Exists(MarkerPath))
            {
                // 標記檔只記錄設定時間；被其他程式鎖住（Win32 1224）時沿用舊檔，不中斷建置
                Debug.LogWarning("[MR2FLY] Setup marker is locked, keeping the existing one: " + e.Message);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MR2FLY] Meta XR SDK Quest 3 setup completed.");
        }

        [MenuItem("MR2FLY/Meta Quest 3/Build Development APK")]
        public static void BuildDevelopmentApk()
        {
            ApplyProjectSetup();
            if (!File.Exists(MarkerPath) || EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.LogWarning("[MR2FLY] Setup is still running. Build again after Unity finishes importing.");
                return;
            }

            ConfigureQuestBuildSceneIfAvailable();
            ValidateQuestBuildConfiguration();

            Directory.CreateDirectory(Path.GetDirectoryName(BuildPath) ?? "Builds/Android");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { QuestBuildScenePath, ResultScenePath },
                locationPathName = BuildPath,
                target = BuildTarget.Android,
                options = BuildOptions.Development | BuildOptions.AllowDebugging
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
                Debug.Log($"[MR2FLY] Development APK created: {BuildPath}");
            else
                Debug.LogError($"[MR2FLY] Android build failed: {report.summary.result}");
        }

        [MenuItem("MR2FLY/Meta Quest 3/Validate Quest Build Configuration")]
        public static void ValidateQuestBuildConfiguration()
        {
            if (!File.Exists(QuestBuildScenePath))
                throw new FileNotFoundException("Create the battlefield mission scene before building for Quest 3.", QuestBuildScenePath);
            if (!File.Exists(ResultScenePath))
                throw new FileNotFoundException("Rebuild the result scene before building for Quest 3.", ResultScenePath);

            string[] enabledScenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (enabledScenes.Length != 2 ||
                enabledScenes[0] != QuestBuildScenePath ||
                enabledScenes[1] != ResultScenePath)
                throw new InvalidOperationException("Quest builds must contain BattlefieldMission followed by MR2FLY_Result.");

            Debug.Log("[MR2FLY] QUEST BUILD CONFIGURATION VALIDATION PASSED");
        }

        private static void QueueSetup()
        {
            if (s_Queued)
                return;

            s_Queued = true;
            EditorApplication.delayCall += () =>
            {
                s_Queued = false;
                ApplyProjectSetup();
            };
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "MR2FLY";
            PlayerSettings.productName = "MR2FLY";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.mr2fly.game");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = false;
            QualitySettings.vSyncCount = 0;

            var defines = new HashSet<string>(
                PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)
                    .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            defines.Add("USE_INPUT_SYSTEM_POSE_CONTROL");
            defines.Add("USE_STICK_CONTROL_THUMBSTICKS");
            defines.Add("OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING");
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, string.Join(";", defines));
        }

        private static void ConfigureOpenXR()
        {
            XRGeneralSettingsPerBuildTarget perBuildTarget = GetOrCreateXrSettings();
            ConfigureLoader(perBuildTarget, BuildTargetGroup.Android);
            ConfigureLoader(perBuildTarget, BuildTargetGroup.Standalone);

            ConfigureFeaturesForTarget(BuildTargetGroup.Android, includeMetaOptimizations: true);
            ConfigureFeaturesForTarget(BuildTargetGroup.Standalone, includeMetaOptimizations: false);
        }

        private static void ConfigureLoader(
            XRGeneralSettingsPerBuildTarget perBuildTarget,
            BuildTargetGroup targetGroup)
        {
            if (!perBuildTarget.HasSettingsForBuildTarget(targetGroup))
                perBuildTarget.CreateDefaultSettingsForBuildTarget(targetGroup);
            if (!perBuildTarget.HasManagerSettingsForBuildTarget(targetGroup))
                perBuildTarget.CreateDefaultManagerSettingsForBuildTarget(targetGroup);

            XRManagerSettings manager = perBuildTarget.ManagerSettingsForBuildTarget(targetGroup);
            XRPackageMetadataStore.AssignLoader(
                manager,
                "UnityEngine.XR.OpenXR.OpenXRLoader",
                targetGroup);

            XRGeneralSettings general = perBuildTarget.SettingsForBuildTarget(targetGroup);
            general.InitManagerOnStart = true;
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
        }

        private static void ConfigureFeaturesForTarget(
            BuildTargetGroup targetGroup,
            bool includeMetaOptimizations)
        {
            OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(targetGroup);
            if (settings == null)
                throw new InvalidOperationException($"OpenXR settings were not created for {targetGroup}.");

            string[] controllerFeatures =
            {
                "MetaXRFeature",
                "OculusTouchControllerProfile",
                "MetaQuestTouchPlusControllerProfile"
            };
            string[] metaOptimizations =
            {
                "MetaXRFoveationFeature",
                "MetaXRSubsampledLayout"
            };
            string[] alternateQuestProviders =
            {
                "MetaQuestFeature",
                "OculusQuestFeature"
            };

            foreach (OpenXRFeature feature in settings.GetFeatures<OpenXRFeature>())
            {
                string featureName = feature.GetType().Name;
                if (controllerFeatures.Contains(featureName) ||
                    (includeMetaOptimizations && metaOptimizations.Contains(featureName)))
                {
                    feature.enabled = true;
                }
                else if (alternateQuestProviders.Contains(featureName))
                {
                    feature.enabled = false;
                }

                EditorUtility.SetDirty(feature);
            }

            EditorUtility.SetDirty(settings);
        }

        private static void ConfigureMetaFeatures()
        {
            OVRProjectConfig config = OVRProjectConfig.CachedProjectConfig;
            config.targetDeviceTypes = new List<OVRProjectConfig.DeviceType>
            {
                OVRProjectConfig.DeviceType.Quest2,
                OVRProjectConfig.DeviceType.QuestPro,
                OVRProjectConfig.DeviceType.Quest3,
                OVRProjectConfig.DeviceType.Quest3S
            };
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
            config.handTrackingVersion = OVRProjectConfig.HandTrackingVersion.V2;
            config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
            config.bodyTrackingSupport = OVRProjectConfig.FeatureSupport.Supported;
            config.eyeTrackingSupport = OVRProjectConfig.FeatureSupport.Supported;
            config.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Supported;
            config.isPassthroughCameraAccessEnabled = true;
            config.systemLoadingScreenBackground =
                OVRProjectConfig.SystemLoadingScreenBackground.ContextualPassthrough;
            EditorUtility.SetDirty(config);
        }

        private static XRGeneralSettingsPerBuildTarget GetOrCreateXrSettings()
        {
            if (EditorBuildSettings.TryGetConfigObject(
                    XRGeneralSettings.k_SettingsKey,
                    out XRGeneralSettingsPerBuildTarget settings) && settings != null)
            {
                return settings;
            }

            const string xrFolder = "Assets/XR";
            if (!AssetDatabase.IsValidFolder(xrFolder))
                AssetDatabase.CreateFolder("Assets", "XR");

            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings, xrFolder + "/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            AssetDatabase.SaveAssets();
            return settings;
        }

        private static void EnsureDevelopmentSceneExists()
        {
            if (!File.Exists(ScenePath))
                CreateDevelopmentScene();
        }

        private static void ConfigureQuestBuildSceneIfAvailable()
        {
            if (!File.Exists(QuestBuildScenePath) || !File.Exists(ResultScenePath))
                return;

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(QuestBuildScenePath, true),
                new EditorBuildSettingsScene(ResultScenePath, true)
            };
        }

        private static void CreateDevelopmentScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath) ?? "Assets/MR2FLY/Scenes");
            AssetDatabase.Refresh();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateMetaInteractionRig();

            var lightObject = new GameObject("Sun");
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightObject.transform.rotation = Quaternion.Euler(45f, -30f, 0f);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(4f, 1f, 4f);

            GameObject referenceCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            referenceCube.name = "Reference Cube";
            referenceCube.transform.position = new Vector3(0f, 1.25f, 1.5f);

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static void CreateMetaInteractionRig()
        {
            const string wizardTypeName =
                "Oculus.Interaction.OVR.Editor.QuickActions.OVRComprehensiveRigWizard, Oculus.Interaction.OVR.Editor";
            Type wizardType = Type.GetType(wizardTypeName);
            if (wizardType == null)
                throw new InvalidOperationException("Meta OVR Comprehensive Rig Wizard was not found.");

            ScriptableObject wizard = ScriptableObject.CreateInstance(wizardType);
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            wizardType.GetMethod("CreateMissingCameraRig", flags)?.Invoke(wizard, null);
            wizardType.GetMethod("InjectOptionalGenerateAsEditableCopy", flags)?.Invoke(wizard, new object[] { false });
            object rig = wizardType.GetMethod("CreateInteractionRig", flags)?.Invoke(wizard, null);
            UnityEngine.Object.DestroyImmediate(wizard);

            if (rig == null)
                throw new InvalidOperationException("Meta OVR interaction rig could not be created.");
        }

        [Serializable]
        private sealed class SetupMarker
        {
            public string unityVersion;
            public string metaXrSdkVersion;
            public string configuredAtUtc;
        }
    }
}
#endif
