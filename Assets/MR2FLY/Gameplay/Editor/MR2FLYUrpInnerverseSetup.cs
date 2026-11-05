#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    public static class MR2FLYUrpInnerverseSetup
    {
        private const string QuestDevPath = "Assets/MR2FLY/Scenes/QuestDev.unity";
        private const string ResultScenePath = "Assets/MR2FLY/Scenes/MR2FLY_Result.unity";
        private const string GeneratedFolder = "Assets/MR2FLY/Environment/Innerverse";
        private const string TerrainDataPath = GeneratedFolder + "/QuestDev_Innerverse_Terrain.asset";
        private const string InnerverseRoot = "Assets/InnerverseInteractive/Ultimate Nature – Starter";
        private const string DronePrefabPath = "Assets/MR2FLY/UsedAssets/ReconDrone/Prefabs/_Drone [Quad].prefab";
        private const string EnemyPrefabPath = "Assets/MR2FLY/Gameplay/Prefabs/MR2FLY_SurvivalistEnemy.prefab";
        private const string ExplosionPrefabPath = "Assets/JMO Assets/WarFX/_Effects (Mobile)/Explosions/WFXMR_Nuke.prefab";
        private const string ExplosionClipPath = "Assets/MR2FLY/Gameplay/Audio/Explosion_Nuke.mp3";
        private const string CheckpointClipPath = "Assets/MR2FLY/Gameplay/Audio/Checkpoint_Pass.wav";
        private const float TerrainSize = 1200f;
        private const float TerrainHeight = 80f;
        private const int TreeCount = 700;
        private static readonly Vector2 PondCenter = new Vector2(250f, -220f);

        [MenuItem("MR2FLY/Environment/Build URP Innerverse Forest")]
        public static void BuildFromMenu()
        {
            Build();
        }

        [MenuItem("MR2FLY/Environment/Validate URP Innerverse Forest")]
        public static void ValidateFromMenu()
        {
            Validate(true);
        }

        public static void ApplyFromCommandLine()
        {
            Build();
        }

        public static void ValidateFromCommandLine()
        {
            Validate(true);
        }

        public static void BuildWindowsFromCommandLine()
        {
            Validate(true);
            string outputDirectory = Path.GetFullPath("Builds/Windows/MR2FLY-URP-Development");
            Directory.CreateDirectory(outputDirectory);
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { QuestDevPath, ResultScenePath },
                locationPathName = Path.Combine(outputDirectory, "MR2FLY.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Windows build failed: {report.summary.result}");
            Debug.Log($"[MR2FLY] URP Windows build passed: {report.summary.totalSize} bytes.");
        }

        private static void Build()
        {
            EnsureNoDirtyScenes();
            EnsureSourceAssets();
            EnsureFolder("Assets/MR2FLY/Environment");
            EnsureFolder(GeneratedFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Terrain terrain = CreateTerrain(scene);
            CreateLighting(scene);
            CreateForestDetails(scene, terrain);
            MR2FLYDroneController drone = CreateDrone(scene, terrain);
            CreateMission(scene, terrain, drone);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, QuestDevPath))
                throw new InvalidOperationException("Unity could not save QuestDev.");

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(QuestDevPath, true),
                new EditorBuildSettingsScene(ResultScenePath, true)
            };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Validate(false);
            Debug.Log("[MR2FLY] QuestDev URP Innerverse forest build passed.");
        }

        private static Terrain CreateTerrain(Scene scene)
        {
            if (AssetDatabase.LoadMainAssetAtPath(TerrainDataPath) != null &&
                !AssetDatabase.DeleteAsset(TerrainDataPath))
                throw new InvalidOperationException("Existing generated TerrainData could not be replaced.");

            TerrainData data = new TerrainData
            {
                name = "QuestDev Innerverse Terrain",
                heightmapResolution = 513,
                alphamapResolution = 256,
                baseMapResolution = 1024,
                size = new Vector3(TerrainSize, TerrainHeight, TerrainSize)
            };
            data.SetHeights(0, 0, BuildHeights(data.heightmapResolution));
            data.terrainLayers = new[]
            {
                RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Grass.terrainlayer"),
                RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Dirt.terrainlayer")
            };
            data.SetAlphamaps(0, 0, BuildAlphamaps(data));
            data.treePrototypes = new[]
            {
                new TreePrototype { prefab = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/UNS_Spruce_01.prefab") },
                new TreePrototype { prefab = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/UNS_Spruce_02.prefab") }
            };
            data.treeInstances = BuildTrees(data);
            AssetDatabase.CreateAsset(data, TerrainDataPath);

            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "MR2FLY Innerverse Terrain";
            SceneManager.MoveGameObjectToScene(terrainObject, scene);
            terrainObject.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 1000f;
            terrain.treeDistance = 800f;
            terrain.treeBillboardDistance = 180f;
            terrain.detailObjectDistance = 150f;
            terrain.Flush();
            return terrain;
        }

        private static float[,] BuildHeights(int resolution)
        {
            float[,] heights = new float[resolution, resolution];
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    float nx = x / (float)(resolution - 1);
                    float nz = z / (float)(resolution - 1);
                    float worldX = nx * TerrainSize - TerrainSize * 0.5f;
                    float worldZ = nz * TerrainSize - TerrainSize * 0.5f;
                    float broad = Mathf.PerlinNoise(nx * 3.2f + 11.7f, nz * 3.2f + 7.9f);
                    float detail = Mathf.PerlinNoise(nx * 11f + 31.4f, nz * 11f + 19.2f);
                    float edge = Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(TerrainSize * 0.32f, TerrainSize * 0.7f,
                            new Vector2(worldX, worldZ).magnitude));
                    float worldHeight = 4f + broad * 12f + detail * 4f + edge * 18f;

                    float clearing = 1f - Mathf.SmoothStep(65f, 125f,
                        new Vector2(worldX, worldZ).magnitude);
                    worldHeight = Mathf.Lerp(worldHeight, 5f, clearing);

                    float pondDistance = Vector2.Distance(new Vector2(worldX, worldZ), PondCenter);
                    float pond = 1f - Mathf.SmoothStep(55f, 95f, pondDistance);
                    worldHeight = Mathf.Lerp(worldHeight, 1.8f, pond);
                    heights[z, x] = Mathf.Clamp01(worldHeight / TerrainHeight);
                }
            return heights;
        }

        private static float[,,] BuildAlphamaps(TerrainData data)
        {
            int resolution = data.alphamapResolution;
            float[,,] maps = new float[resolution, resolution, 2];
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    float nx = x / (float)(resolution - 1);
                    float nz = z / (float)(resolution - 1);
                    Vector2 world = new Vector2(nx * TerrainSize - TerrainSize * 0.5f,
                        nz * TerrainSize - TerrainSize * 0.5f);
                    float clearing = 1f - Mathf.SmoothStep(70f, 125f, world.magnitude);
                    float pondDistance = Vector2.Distance(world, PondCenter);
                    float shore = 1f - Mathf.Clamp01(Mathf.Abs(pondDistance - 72f) / 28f);
                    float slope = Mathf.InverseLerp(20f, 45f, data.GetSteepness(nx, nz));
                    float dirt = Mathf.Clamp01(Mathf.Max(clearing, Mathf.Max(shore * 0.8f, slope * 0.75f)));
                    maps[z, x, 0] = 1f - dirt;
                    maps[z, x, 1] = dirt;
                }
            return maps;
        }

        private static TreeInstance[] BuildTrees(TerrainData data)
        {
            List<TreeInstance> trees = new List<TreeInstance>(TreeCount);
            UnityEngine.Random.State state = UnityEngine.Random.state;
            UnityEngine.Random.InitState(20261018);
            int attempts = 0;
            while (trees.Count < TreeCount && attempts++ < TreeCount * 30)
            {
                float nx = UnityEngine.Random.Range(0.025f, 0.975f);
                float nz = UnityEngine.Random.Range(0.025f, 0.975f);
                Vector2 world = new Vector2(nx * TerrainSize - TerrainSize * 0.5f,
                    nz * TerrainSize - TerrainSize * 0.5f);
                if (world.magnitude < 135f || Vector2.Distance(world, PondCenter) < 115f)
                    continue;
                if (data.GetSteepness(nx, nz) > 32f)
                    continue;

                float scale = UnityEngine.Random.Range(0.82f, 1.28f);
                trees.Add(new TreeInstance
                {
                    position = new Vector3(nx, data.GetInterpolatedHeight(nx, nz) / TerrainHeight, nz),
                    prototypeIndex = UnityEngine.Random.Range(0, 2),
                    widthScale = scale,
                    heightScale = scale * UnityEngine.Random.Range(0.92f, 1.12f),
                    rotation = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    color = Color.white,
                    lightmapColor = Color.white
                });
            }
            UnityEngine.Random.state = state;
            if (trees.Count != TreeCount)
                throw new InvalidOperationException($"Only {trees.Count} of {TreeCount} trees could be placed.");
            return trees.ToArray();
        }

        private static void CreateLighting(Scene scene)
        {
            RenderSettings.skybox = RequireAsset<Material>(InnerverseRoot + "/Environment/Sky/Materials/UNS_Skybox_Procedural.mat");
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.62f, 0.72f, 0.7f);
            RenderSettings.fogDensity = 0.0015f;

            GameObject sunObject = new GameObject("MR2FLY Forest Sun", typeof(Light));
            SceneManager.MoveGameObjectToScene(sunObject, scene);
            sunObject.transform.rotation = Quaternion.Euler(42f, -32f, 0f);
            Light sun = sunObject.GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.15f;
            sun.color = new Color(1f, 0.94f, 0.83f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(
                InnerverseRoot + "/Demo/Lighting/Forest/UNS_Forest_Volume_Profile.asset");
            if (profile != null)
            {
                GameObject volumeObject = new GameObject("MR2FLY Forest Global Volume", typeof(Volume));
                SceneManager.MoveGameObjectToScene(volumeObject, scene);
                Volume volume = volumeObject.GetComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 1f;
                volume.sharedProfile = profile;
            }
        }

        private static void CreateForestDetails(Scene scene, Terrain terrain)
        {
            GameObject root = new GameObject("MR2FLY Innerverse Details");
            SceneManager.MoveGameObjectToScene(root, scene);

            string rockRoot = InnerverseRoot + "/Environment/Rocks/Forest/Prefabs/";
            GameObject[] rocks =
            {
                RequireAsset<GameObject>(rockRoot + "UNS_Standard_Rock_01.prefab"),
                RequireAsset<GameObject>(rockRoot + "UNS_Standard_Rock_02.prefab"),
                RequireAsset<GameObject>(rockRoot + "UNS_Standard_Rock_03.prefab"),
                RequireAsset<GameObject>(rockRoot + "UNS_Standard_Rock_04.prefab"),
                RequireAsset<GameObject>(rockRoot + "UNS_Standard_Rock_05.prefab")
            };
            PlacePrefabs(scene, terrain, root.transform, rocks, 58, 135f, 540f, 0.8f, 2.2f, 28101);

            GameObject[] naturalProps =
            {
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Branches/Prefabs/UNS_Branch.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Logs/Prefabs/UNS_Log.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Logs/Prefabs/UNS_Stump.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Bushes/Prefabs/UNS_Bush.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Mushrooms/Prefabs/UNS_Mushroom_Patch.prefab")
            };
            PlacePrefabs(scene, terrain, root.transform, naturalProps, 72, 120f, 520f, 0.75f, 1.35f, 28102);
            CreateWater(scene, terrain, root.transform);
        }

        private static void PlacePrefabs(Scene scene, Terrain terrain, Transform parent, GameObject[] prefabs,
            int count, float minimumRadius, float maximumRadius, float minimumScale, float maximumScale, int seed)
        {
            UnityEngine.Random.State state = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);
            int placed = 0;
            int attempts = 0;
            while (placed < count && attempts++ < count * 30)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float radius = Mathf.Sqrt(UnityEngine.Random.Range(minimumRadius * minimumRadius,
                    maximumRadius * maximumRadius));
                Vector3 position = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (Vector2.Distance(new Vector2(position.x, position.z), PondCenter) < 105f)
                    continue;
                position.y = terrain.SampleHeight(position) + terrain.transform.position.y;

                GameObject source = prefabs[UnityEngine.Random.Range(0, prefabs.Length)];
                GameObject instance = PrefabUtility.InstantiatePrefab(source, scene) as GameObject;
                if (instance == null)
                    throw new InvalidOperationException($"Could not instantiate {source.name}.");
                instance.transform.SetParent(parent, true);
                instance.transform.SetPositionAndRotation(position,
                    Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
                float scale = UnityEngine.Random.Range(minimumScale, maximumScale);
                instance.transform.localScale = Vector3.one * scale;
                placed++;
            }
            UnityEngine.Random.state = state;
            if (placed != count)
                throw new InvalidOperationException($"Only {placed} of {count} forest props could be placed.");
        }

        private static void CreateWater(Scene scene, Terrain terrain, Transform parent)
        {
            GameObject source = RequireAsset<GameObject>(
                InnerverseRoot + "/Environment/Water/Prefabs/UNS_Water_Flat.prefab");
            GameObject water = PrefabUtility.InstantiatePrefab(source, scene) as GameObject;
            if (water == null)
                throw new InvalidOperationException("Innerverse water could not be instantiated.");
            water.name = "MR2FLY Innerverse Pond";
            water.transform.SetParent(parent, true);
            water.transform.position = new Vector3(PondCenter.x, 3.1f, PondCenter.y);
            Bounds bounds = CalculateRendererBounds(water);
            float horizontalSize = Mathf.Max(bounds.size.x, bounds.size.z);
            if (horizontalSize > 0.01f)
                water.transform.localScale *= 135f / horizontalSize;
        }

        private static MR2FLYDroneController CreateDrone(Scene scene, Terrain terrain)
        {
            GameObject source = RequireAsset<GameObject>(DronePrefabPath);
            GameObject droneObject = PrefabUtility.InstantiatePrefab(source, scene) as GameObject;
            if (droneObject == null)
                throw new InvalidOperationException("MR2FLY Drone prefab could not be instantiated.");
            droneObject.name = "MR2FLY Drone";
            Vector3 position = new Vector3(0f, 0f, -18f);
            position.y = terrain.SampleHeight(position) + terrain.transform.position.y + 1.25f;
            droneObject.transform.SetPositionAndRotation(position, Quaternion.identity);
            MR2FLYDroneController drone = droneObject.GetComponent<MR2FLYDroneController>();
            if (drone == null)
                throw new InvalidOperationException("MR2FLY Drone prefab does not contain MR2FLYDroneController.");
            return drone;
        }

        private static void CreateMission(Scene scene, Terrain terrain, MR2FLYDroneController drone)
        {
            TerrainCollider ground = terrain.GetComponent<TerrainCollider>();
            if (ground == null)
                throw new InvalidOperationException("Generated terrain has no TerrainCollider.");

            GameObject missionObject = new GameObject("MR2FLY Mission", typeof(MR2FLYMissionController));
            SceneManager.MoveGameObjectToScene(missionObject, scene);
            MR2FLYMissionController mission = missionObject.GetComponent<MR2FLYMissionController>();
            SerializedObject serialized = new SerializedObject(mission);
            serialized.FindProperty("drone").objectReferenceValue = drone;
            serialized.FindProperty("enemyPrefab").objectReferenceValue = RequireAsset<GameObject>(EnemyPrefabPath);
            serialized.FindProperty("campusGround").objectReferenceValue = ground;
            serialized.FindProperty("beginRoundOnStart").boolValue = true;
            serialized.FindProperty("minimumSpawnDistance").floatValue = 140f;
            serialized.FindProperty("maximumSpawnDistance").floatValue = 420f;
            serialized.FindProperty("routeSideOffset").floatValue = 55f;
            serialized.FindProperty("explosionPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(ExplosionPrefabPath);
            serialized.FindProperty("explosionClip").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AudioClip>(ExplosionClipPath);
            serialized.FindProperty("checkpointScoreClip").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<AudioClip>(CheckpointClipPath);
            serialized.FindProperty("resultSceneName").stringValue = "MR2FLY_Result";
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Validate(bool openScene)
        {
            List<string> errors = new List<string>();
            if (openScene)
                EditorSceneManager.OpenScene(QuestDevPath, OpenSceneMode.Single);

            RenderPipelineAsset defaultPipeline = GraphicsSettings.defaultRenderPipeline;
            if (defaultPipeline == null || !defaultPipeline.GetType().Name.Contains("UniversalRenderPipelineAsset"))
                errors.Add("Graphics default pipeline is not URP.");
            for (int index = 0; index < QualitySettings.names.Length; index++)
            {
                RenderPipelineAsset pipeline = QualitySettings.GetRenderPipelineAssetAt(index);
                if (pipeline == null || !pipeline.GetType().Name.Contains("UniversalRenderPipelineAsset"))
                    errors.Add($"Quality level {QualitySettings.names[index]} is not URP.");
            }

            Terrain terrain = GameObject.Find("MR2FLY Innerverse Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
                errors.Add("Generated Innerverse terrain is missing.");
            else
            {
                if (AssetDatabase.GetAssetPath(terrain.terrainData) != TerrainDataPath)
                    errors.Add("QuestDev is not using the generated compatible TerrainData.");
                if (terrain.GetComponent<TerrainCollider>() == null)
                    errors.Add("Generated terrain collider is missing.");
                if (terrain.terrainData.treeInstanceCount != TreeCount)
                    errors.Add($"Expected {TreeCount} trees, found {terrain.terrainData.treeInstanceCount}.");
            }

            MR2FLYDroneController drone = UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            MR2FLYMissionController mission = UnityEngine.Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            if (drone == null)
                errors.Add("MR2FLY Drone is missing.");
            if (mission == null)
                errors.Add("MR2FLY Mission is missing.");
            else if (terrain != null)
            {
                SerializedObject serialized = new SerializedObject(mission);
                if (serialized.FindProperty("drone").objectReferenceValue != drone)
                    errors.Add("Mission drone reference is invalid.");
                if (serialized.FindProperty("campusGround").objectReferenceValue != terrain.GetComponent<TerrainCollider>())
                    errors.Add("Mission ground reference is invalid.");
                if (serialized.FindProperty("enemyPrefab").objectReferenceValue == null)
                    errors.Add("Mission URP enemy reference is missing.");
            }

            GameObject details = GameObject.Find("MR2FLY Innerverse Details");
            if (details == null || details.transform.childCount < 131)
                errors.Add("Innerverse rock, vegetation or water details are incomplete.");

            int activeCameras = 0;
            foreach (Camera camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                if (camera.enabled && camera.gameObject.activeInHierarchy)
                    activeCameras++;
            if (activeCameras != 1)
                errors.Add($"Expected one active camera, found {activeCameras}.");

            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                ValidateHierarchy(root, errors);

            string sceneText = File.ReadAllText(QuestDevPath);
            if (sceneText.Contains("HighDefinition", StringComparison.Ordinal) ||
                sceneText.Contains("HDRenderPipeline", StringComparison.Ordinal))
                errors.Add("QuestDev still contains HDRP serialized data.");

            EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
            if (buildScenes.Length < 2 || buildScenes[0].path != QuestDevPath ||
                buildScenes[1].path != ResultScenePath || !buildScenes[0].enabled || !buildScenes[1].enabled)
                errors.Add("Build Settings must contain QuestDev then MR2FLY_Result.");

            if (errors.Count > 0)
                throw new InvalidOperationException("URP Innerverse validation failed:\n- " + string.Join("\n- ", errors));
            Debug.Log($"[MR2FLY] URP Innerverse validation passed: {TreeCount} trees, " +
                      $"{details.transform.childCount - 1} land props, one pond, drone and mission references.");
        }

        private static void ValidateHierarchy(GameObject gameObject, List<string> errors)
        {
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(gameObject);
            if (missing > 0)
                errors.Add($"{gameObject.name} has {missing} missing scripts.");
            foreach (Renderer renderer in gameObject.GetComponents<Renderer>())
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null)
                    {
                        errors.Add($"{renderer.name} has a missing material.");
                        continue;
                    }
                    if (material.shader == null || !material.shader.isSupported)
                        errors.Add($"{material.name} uses a missing or unsupported shader.");
                    else if (material.shader.name.StartsWith("HDRP/", StringComparison.Ordinal))
                        errors.Add($"{material.name} still uses an HDRP shader.");
                }
            foreach (Transform child in gameObject.transform)
                ValidateHierarchy(child.gameObject, errors);
        }

        private static Bounds CalculateRendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(root.transform.position, Vector3.zero);
            Bounds bounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; index++)
                bounds.Encapsulate(renderers[index].bounds);
            return bounds;
        }

        private static void EnsureSourceAssets()
        {
            RequireAsset<GameObject>(DronePrefabPath);
            RequireAsset<GameObject>(EnemyPrefabPath);
            RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Grass.terrainlayer");
            RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Dirt.terrainlayer");
            if (!File.Exists(ResultScenePath))
                throw new FileNotFoundException("MR2FLY result scene is missing.", ResultScenePath);
        }

        private static T RequireAsset<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
                throw new FileNotFoundException($"Required {typeof(T).Name} asset was not found.", path);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || !AssetDatabase.IsValidFolder(parent))
                throw new DirectoryNotFoundException($"Parent folder does not exist: {parent}");
            AssetDatabase.CreateFolder(parent, name);
        }

        private static void EnsureNoDirtyScenes()
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
                if (SceneManager.GetSceneAt(index).isDirty)
                    throw new InvalidOperationException("Save all open scenes before rebuilding QuestDev.");
        }
    }
}
#endif
