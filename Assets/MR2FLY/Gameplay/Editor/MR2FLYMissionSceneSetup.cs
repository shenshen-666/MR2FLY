#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    internal static class MR2FLYMissionSceneSetup
    {
        private const string ScenePath = "Assets/MR2FLY/Scenes/QuestDev.unity";
        private const string ResultScenePath = "Assets/MR2FLY/Scenes/MR2FLY_Result.unity";
        private const string ExplosionPrefabPath = "Assets/JMO Assets/WarFX/_Effects (Mobile)/Explosions/WFXMR_Nuke.prefab";
        private const string ExplosionClipPath = "Assets/MR2FLY/Gameplay/Audio/Explosion_Nuke.mp3";
        private const string SurvivalistSourcePath = "Assets/Survivalist/Prefab/Survivalist (1).prefab";
        private const string EnemyPrefabFolder = "Assets/MR2FLY/Gameplay/Prefabs";
        private const string EnemyPrefabPath = EnemyPrefabFolder + "/MR2FLY_SurvivalistEnemy.prefab";

        [MenuItem("MR2FLY/Mission/Install Gameplay Into QuestDev")]
        public static void InstallGameplay()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            MR2FLYDroneController drone = Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            GameObject groundObject = GameObject.Find("Campus Ground (1 unit = 1 meter)");
            Collider ground = groundObject != null ? groundObject.GetComponent<Collider>() : null;
            if (ground == null)
            {
                float largestArea = 0f;
                foreach (TerrainCollider terrainCollider in Object.FindObjectsByType<TerrainCollider>(
                             FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    float area = terrainCollider.bounds.size.x * terrainCollider.bounds.size.z;
                    if (terrainCollider.enabled && area > largestArea)
                    {
                        ground = terrainCollider;
                        largestArea = area;
                    }
                }
            }
            if (drone == null || ground == null)
                throw new System.InvalidOperationException(
                    "QuestDev must contain the MR2FLY drone and either Campus Ground or an enabled TerrainCollider before installing gameplay.");

            GameObject missionObject = GameObject.Find("MR2FLY Mission");
            if (missionObject == null)
                missionObject = new GameObject("MR2FLY Mission");
            MR2FLYMissionController mission = missionObject.GetComponent<MR2FLYMissionController>() ?? missionObject.AddComponent<MR2FLYMissionController>();

            SerializedObject serializedMission = new SerializedObject(mission);
            serializedMission.FindProperty("drone").objectReferenceValue = drone;
            serializedMission.FindProperty("campusGround").objectReferenceValue = ground;
            serializedMission.FindProperty("explosionPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(ExplosionPrefabPath);
            serializedMission.FindProperty("explosionClip").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AudioClip>(ExplosionClipPath);
            serializedMission.FindProperty("checkpointScoreClip").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/MR2FLY/Gameplay/Audio/Checkpoint_Pass.wav");
            serializedMission.FindProperty("strikeSpeed").floatValue = 38.8889f;
            serializedMission.FindProperty("strikeAcceleration").floatValue = 35f;
            serializedMission.FindProperty("strikeTurnResponsiveness").floatValue = 2.4f;
            serializedMission.FindProperty("strikeSteeringLimitDegrees").floatValue = 45f;
            serializedMission.FindProperty("strikeAimMouseSensitivity").floatValue = 0.01f;
            serializedMission.FindProperty("strikeAimReturnSpeed").floatValue = 1.8f;
            serializedMission.FindProperty("strikeCrosshairRadiusPixels").floatValue = 180f;
            serializedMission.FindProperty("resultFadeDelay").floatValue = 1.1f;
            serializedMission.FindProperty("resultSceneName").stringValue = "MR2FLY_Result";
            serializedMission.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(missionObject);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[MR2FLY] Mission gameplay installed into QuestDev with JMO Nuke and explosion audio.");
        }

        [MenuItem("MR2FLY/Mission/Rebuild Result Scene")]
        public static void RebuildResultScene()
        {
            Scene currentScene = SceneManager.GetActiveScene();
            if (currentScene.isDirty)
                throw new System.InvalidOperationException("Save the current scene before rebuilding the result scene.");
            string previousScenePath = currentScene.path;

            Scene resultScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("MR2FLY Result Screen").AddComponent<MR2FLYResultScreen>();
            EditorSceneManager.SaveScene(resultScene, ResultScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(ResultScenePath, true)
            };

            if (!string.IsNullOrEmpty(previousScenePath) && previousScenePath != ResultScenePath)
                EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
            AssetDatabase.SaveAssets();
            Debug.Log("[MR2FLY] Result scene rebuilt and placed second in Scene List.");
        }

        [MenuItem("MR2FLY/Mission/Apply Survivalist Enemy")]
        public static void ApplySurvivalistEnemy()
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivalistSourcePath);
            if (source == null)
                throw new System.IO.FileNotFoundException("Survivalist (1) prefab was not found.", SurvivalistSourcePath);

            if (!AssetDatabase.IsValidFolder(EnemyPrefabFolder))
                AssetDatabase.CreateFolder("Assets/MR2FLY/Gameplay", "Prefabs");

            GameObject root = PrefabUtility.LoadPrefabContents(SurvivalistSourcePath);
            int remappedMaterials = 0;
            try
            {
                root.name = "MR2FLY Survivalist Enemy";
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.name.IndexOf("FPS", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        renderer.gameObject.SetActive(false);
                        continue;
                    }

                    Material[] materials = renderer.sharedMaterials;
                    for (int index = 0; index < materials.Length; index++)
                    {
                        Material material = materials[index];
                        if (material == null)
                            continue;
                        string materialName = material.name.StartsWith("URP_", System.StringComparison.Ordinal)
                            ? material.name.Substring(4)
                            : material.name;
                        Material urpMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                            $"Assets/Survivalist/Materials URP/URP_{materialName}.mat");
                        if (urpMaterial == null)
                        {
                            Debug.LogWarning($"[MR2FLY] No matching URP material for {material.name}; original material kept.");
                            continue;
                        }
                        materials[index] = urpMaterial;
                        remappedMaterials++;
                    }
                    renderer.sharedMaterials = materials;
                }

                Animator animator = root.GetComponent<Animator>();
                if (animator != null)
                    animator.applyRootMotion = false;
                PrefabUtility.SaveAsPrefabAsset(root, EnemyPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(EnemyPrefabPath);
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            MR2FLYMissionController mission = Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            if (mission == null)
                throw new System.InvalidOperationException("QuestDev does not contain MR2FLY Mission.");

            SerializedObject serializedMission = new SerializedObject(mission);
            serializedMission.FindProperty("enemyPrefab").objectReferenceValue = enemyPrefab;
            serializedMission.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mission);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[MR2FLY] Survivalist enemy applied with {remappedMaterials} URP material slots. FPS-only meshes disabled.");
        }
    }
}
#endif
