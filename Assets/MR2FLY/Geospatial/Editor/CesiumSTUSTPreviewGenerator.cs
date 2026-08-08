#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CesiumForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MR2FLY.Geospatial.Editor
{
    public static class CesiumSTUSTPreviewGenerator
    {
        public const string PreviewScenePath = "Assets/MR2FLY/Scenes/CesiumPreview.unity";

        private const string CesiumRootName = "CesiumGeoreference - STUST";
        private const string TerrainName = "Cesium World Terrain + Bing Aerial";
        private const string GoogleTilesName = "Google Photorealistic 3D Tiles";
        private const string VegetationName = "Simple Vegetation";
        private const string PreviewFolder = "Assets/MR2FLY/Geospatial/CesiumPreview";
        private const string MaterialFolder = PreviewFolder + "/Materials";
        private const double EstimatedCampusEllipsoidHeightMeters = 30.0;
        private const long GooglePhotorealisticAssetId = 2275207;
        private const int MaximumTreeCount = 48;

        [MenuItem("MR2FLY/Map/Create Cesium STUST Preview")]
        public static void CreatePreview()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Scene scene = EditorSceneManager.OpenScene(STUSTCampusSceneGenerator.ScenePath, OpenSceneMode.Single);
            if (!EditorSceneManager.SaveScene(scene, PreviewScenePath))
                throw new InvalidOperationException("Could not create the Cesium preview scene.");

            STUSTCampusData data = STUSTCampusSceneGenerator.LoadData();
            STUSTCampusSceneGenerator.ValidateData(data);

            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            if (campus == null)
                throw new InvalidOperationException("Generate the STUST campus before creating the Cesium preview.");

            GameObject existingCesiumRoot = GameObject.Find(CesiumRootName);
            if (existingCesiumRoot != null)
                UnityEngine.Object.DestroyImmediate(existingCesiumRoot);

            GameObject cesiumRootObject = new GameObject(CesiumRootName);
            CesiumGeoreference georeference = cesiumRootObject.AddComponent<CesiumGeoreference>();
            georeference.scale = 1.0;
            georeference.SetOriginLongitudeLatitudeHeight(
                data.originLongitude,
                data.originLatitude,
                EstimatedCampusEllipsoidHeightMeters);

            campus.transform.SetParent(cesiumRootObject.transform, false);
            DisableFallbackGroundRendering(campus);
            CreateTerrain(cesiumRootObject.transform);
            CreateVegetation(campus.transform);
            PlayerSettings.Android.forceInternetPermission = true;

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, PreviewScenePath);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = campus;

            ValidatePreview();
            Debug.Log("[MR2FLY] Cesium STUST preview created. Connect Cesium ion to stream World Terrain and Bing aerial imagery.");
        }

        [MenuItem("MR2FLY/Map/Validate Cesium STUST Preview")]
        public static void ValidatePreviewMenu()
        {
            if (SceneManager.GetActiveScene().path != PreviewScenePath)
                EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);

            ValidatePreview();
            Debug.Log("[MR2FLY] CESIUM STUST PREVIEW VALIDATION PASSED");
        }

        [MenuItem("MR2FLY/Map/Align Cesium Preview to Terrain")]
        public static async void AlignPreviewToTerrain()
        {
            try
            {
                if (SceneManager.GetActiveScene().path != PreviewScenePath)
                    EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);

                STUSTCampusData data = STUSTCampusSceneGenerator.LoadData();
                CesiumGeoreference georeference = UnityEngine.Object.FindFirstObjectByType<CesiumGeoreference>();
                Cesium3DTileset terrain = UnityEngine.Object.FindFirstObjectByType<Cesium3DTileset>();
                if (georeference == null || terrain == null)
                    throw new InvalidOperationException("The Cesium preview georeference or terrain is missing.");

                CesiumSampleHeightResult result = await terrain.SampleHeightMostDetailed(
                    new double3(data.originLongitude, data.originLatitude, 0.0));
                if (result == null || result.sampleSuccess == null || result.sampleSuccess.Length != 1 || !result.sampleSuccess[0])
                    throw new InvalidOperationException("Cesium World Terrain could not sample the STUST campus height.");

                double sampledHeight = result.longitudeLatitudeHeightPositions[0].z;
                georeference.SetOriginLongitudeLatitudeHeight(
                    data.originLongitude,
                    data.originLatitude,
                    sampledHeight);

                Scene scene = SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, PreviewScenePath);
                Debug.Log($"[MR2FLY] Cesium preview aligned to terrain height {sampledHeight:F2}m above the WGS84 ellipsoid.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        [MenuItem("MR2FLY/Map/Use Google Photorealistic Hybrid")]
        public static void UseGooglePhotorealisticHybrid()
        {
            EnsurePreviewSceneOpen();
            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            Cesium3DTileset terrain = FindTileset(1);
            if (campus == null || google == null || terrain == null)
                throw new InvalidOperationException("Add Google Photorealistic 3D Tiles before enabling hybrid mode.");

            SetCampusRenderers(campus, false);
            terrain.gameObject.SetActive(false);
            google.gameObject.SetActive(true);
            google.maximumScreenSpaceError = 32f;
            google.maximumCachedBytes = 256L * 1024L * 1024L;
            google.preloadSiblings = false;
            google.createPhysicsMeshes = false;
            google.showCreditsOnScreen = true;

            SaveActivePreviewScene();
            ValidatePhotorealisticHybrid();
            Debug.Log("[MR2FLY] Google photorealistic hybrid enabled. Generated campus meshes remain as collision-only geometry.");
        }

        [MenuItem("MR2FLY/Map/Use Generated Preview Visuals")]
        public static void UseGeneratedPreviewVisuals()
        {
            EnsurePreviewSceneOpen();
            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            Cesium3DTileset terrain = FindTileset(1);
            if (campus == null || terrain == null)
                throw new InvalidOperationException("The Cesium preview campus or terrain is missing.");

            SetCampusRenderers(campus, true);
            DisableFallbackGroundRendering(campus);
            terrain.gameObject.SetActive(true);
            if (google != null)
                google.gameObject.SetActive(false);

            SaveActivePreviewScene();
            Debug.Log("[MR2FLY] Generated preview visuals enabled.");
        }

        [MenuItem("MR2FLY/Map/Use Google Ground + Campus Models")]
        public static void UseGoogleGroundWithCampusModels()
        {
            EnsurePreviewSceneOpen();
            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            Cesium3DTileset terrain = FindTileset(1);
            if (campus == null || google == null || terrain == null)
                throw new InvalidOperationException("Add Google Photorealistic 3D Tiles before enabling the campus overlay.");

            SetCampusRenderers(campus, true);
            DisableFallbackGroundRendering(campus);
            terrain.gameObject.SetActive(false);
            google.gameObject.SetActive(true);
            google.maximumScreenSpaceError = 32f;
            google.maximumCachedBytes = 256L * 1024L * 1024L;
            google.preloadSiblings = false;
            google.createPhysicsMeshes = false;
            google.showCreditsOnScreen = true;

            SaveActivePreviewScene();
            ValidateGoogleCampusOverlay();
            Debug.Log("[MR2FLY] Google ground and generated campus models enabled.");
        }

        [MenuItem("MR2FLY/Map/Validate Google Photorealistic Hybrid")]
        public static void ValidatePhotorealisticHybridMenu()
        {
            EnsurePreviewSceneOpen();
            ValidatePhotorealisticHybrid();
            Debug.Log("[MR2FLY] GOOGLE PHOTOREALISTIC HYBRID VALIDATION PASSED");
        }

        [MenuItem("MR2FLY/Map/Validate Google Campus Overlay")]
        public static void ValidateGoogleCampusOverlayMenu()
        {
            EnsurePreviewSceneOpen();
            ValidateGoogleCampusOverlay();
            Debug.Log("[MR2FLY] GOOGLE CAMPUS OVERLAY VALIDATION PASSED");
        }

        private static void CreateTerrain(Transform parent)
        {
            GameObject terrainObject = new GameObject(TerrainName);
            terrainObject.transform.SetParent(parent, false);

            Cesium3DTileset terrain = terrainObject.AddComponent<Cesium3DTileset>();
            terrain.tilesetSource = CesiumDataSource.FromCesiumIon;
            terrain.ionAssetID = 1;
            terrain.maximumScreenSpaceError = 32f;
            terrain.maximumCachedBytes = 256L * 1024L * 1024L;
            terrain.preloadSiblings = false;
            terrain.createPhysicsMeshes = true;
            terrain.showCreditsOnScreen = true;

            CesiumIonRasterOverlay aerial = terrainObject.AddComponent<CesiumIonRasterOverlay>();
            aerial.ionAssetID = 2;
        }

        private static void DisableFallbackGroundRendering(GameObject campus)
        {
            Transform ground = campus.transform.Find("Campus Ground (1 unit = 1 meter)");
            MeshRenderer renderer = ground != null ? ground.GetComponent<MeshRenderer>() : null;
            if (renderer != null)
                renderer.enabled = false;
        }

        private static void CreateVegetation(Transform campus)
        {
            Transform existing = campus.Find(VegetationName);
            if (existing != null)
                UnityEngine.Object.DestroyImmediate(existing.gameObject);

            Transform ground = campus.Find("Campus Ground (1 unit = 1 meter)");
            MeshFilter groundFilter = ground != null ? ground.GetComponent<MeshFilter>() : null;
            Transform buildings = campus.Find("Buildings");
            if (groundFilter == null || groundFilter.sharedMesh == null || buildings == null)
                throw new InvalidOperationException("Campus ground or buildings are missing.");

            EnsureFolder(PreviewFolder);
            EnsureFolder(MaterialFolder);
            Material bark = GetOrCreateMaterial(MaterialFolder + "/Tree Bark.mat", new Color(0.24f, 0.13f, 0.06f));
            Material leaves = GetOrCreateMaterial(MaterialFolder + "/Tree Leaves.mat", new Color(0.16f, 0.38f, 0.13f));

            GameObject vegetation = new GameObject(VegetationName);
            vegetation.transform.SetParent(campus, false);

            List<Vector2> boundary = groundFilter.sharedMesh.vertices
                .Select(vertex => new Vector2(vertex.x, vertex.z))
                .ToList();
            Bounds bounds = groundFilter.sharedMesh.bounds;
            List<Bounds> buildingBounds = buildings.Cast<Transform>()
                .Select(building => building.GetComponent<Renderer>())
                .Where(renderer => renderer != null)
                .Select(renderer => renderer.bounds)
                .ToList();

            System.Random random = new System.Random(6322938);
            int treeCount = 0;
            for (float z = bounds.min.z + 14f; z <= bounds.max.z - 14f && treeCount < MaximumTreeCount; z += 24f)
            {
                for (float x = bounds.min.x + 14f; x <= bounds.max.x - 14f && treeCount < MaximumTreeCount; x += 24f)
                {
                    Vector2 jittered = new Vector2(
                        x + (float)(random.NextDouble() * 8.0 - 4.0),
                        z + (float)(random.NextDouble() * 8.0 - 4.0));
                    if (!PointInPolygon(jittered, boundary) || IsNearBuilding(jittered, buildingBounds, 8f))
                        continue;

                    float height = 4.5f + (float)random.NextDouble() * 2.5f;
                    CreateTree(vegetation.transform, jittered, height, bark, leaves, treeCount + 1);
                    treeCount++;
                }
            }

            if (treeCount == 0)
                throw new InvalidOperationException("No valid tree positions were found inside the campus.");
        }

        private static void CreateTree(Transform parent, Vector2 position, float height, Material bark, Material leaves, int index)
        {
            GameObject tree = new GameObject($"Tree {index:00}");
            tree.transform.SetParent(parent, false);
            tree.transform.localPosition = new Vector3(position.x, 0f, position.y);

            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(tree.transform, false);
            trunk.transform.localPosition = new Vector3(0f, height * 0.32f, 0f);
            trunk.transform.localScale = new Vector3(0.32f, height * 0.32f, 0.32f);
            trunk.GetComponent<MeshRenderer>().sharedMaterial = bark;
            UnityEngine.Object.DestroyImmediate(trunk.GetComponent<Collider>());

            GameObject crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crown.name = "Crown";
            crown.transform.SetParent(tree.transform, false);
            crown.transform.localPosition = new Vector3(0f, height * 0.72f, 0f);
            crown.transform.localScale = new Vector3(height * 0.55f, height * 0.62f, height * 0.55f);
            crown.GetComponent<MeshRenderer>().sharedMaterial = leaves;
            UnityEngine.Object.DestroyImmediate(crown.GetComponent<Collider>());

            GameObjectUtility.SetStaticEditorFlags(trunk, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            GameObjectUtility.SetStaticEditorFlags(crown, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        private static bool IsNearBuilding(Vector2 point, IEnumerable<Bounds> buildingBounds, float clearance)
        {
            foreach (Bounds bounds in buildingBounds)
            {
                if (point.x >= bounds.min.x - clearance && point.x <= bounds.max.x + clearance &&
                    point.y >= bounds.min.z - clearance && point.y <= bounds.max.z + clearance)
                    return true;
            }
            return false;
        }

        private static bool PointInPolygon(Vector2 point, IReadOnlyList<Vector2> polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static Material GetOrCreateMaterial(string path, Color color)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null)
                throw new InvalidOperationException("No compatible lit shader was found.");

            material = new Material(shader) { enableInstancing = true };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            else
                material.color = color;
            material.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static void ValidatePreview()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != PreviewScenePath)
                throw new InvalidOperationException("The active scene is not the Cesium preview.");

            STUSTCampusData data = STUSTCampusSceneGenerator.LoadData();
            CesiumGeoreference georeference = UnityEngine.Object.FindFirstObjectByType<CesiumGeoreference>();
            if (georeference == null ||
                Math.Abs(georeference.longitude - data.originLongitude) > 0.0000001 ||
                Math.Abs(georeference.latitude - data.originLatitude) > 0.0000001)
                throw new InvalidOperationException("The Cesium georeference is not aligned to the STUST origin.");

            Cesium3DTileset terrain = FindTileset(1);
            CesiumIonRasterOverlay aerial = terrain != null ? terrain.GetComponent<CesiumIonRasterOverlay>() : null;
            if (terrain == null || terrain.ionAssetID != 1 || aerial == null || aerial.ionAssetID != 2)
                throw new InvalidOperationException("Cesium World Terrain or aerial imagery is not configured.");

            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            Transform buildings = campus != null ? campus.transform.Find("Buildings") : null;
            Transform vegetation = campus != null ? campus.transform.Find(VegetationName) : null;
            if (campus == null || campus.transform.parent != georeference.transform)
                throw new InvalidOperationException("The STUST campus is not parented to the Cesium georeference.");
            if (buildings == null || buildings.childCount != 30)
                throw new InvalidOperationException("The Cesium preview must preserve the 30 included campus buildings.");
            ValidateBuildingAdjustments(buildings);
            if (vegetation == null || vegetation.childCount == 0)
                throw new InvalidOperationException("Simple campus vegetation is missing.");

            Transform ground = campus.transform.Find("Campus Ground (1 unit = 1 meter)");
            MeshRenderer groundRenderer = ground != null ? ground.GetComponent<MeshRenderer>() : null;
            MeshCollider groundCollider = ground != null ? ground.GetComponent<MeshCollider>() : null;
            if (groundRenderer == null || groundRenderer.enabled || groundCollider == null || groundCollider.sharedMesh == null)
                throw new InvalidOperationException("The fallback ground must keep collision while allowing Cesium imagery to remain visible.");
            if (!PlayerSettings.Android.forceInternetPermission)
                throw new InvalidOperationException("Android Internet Access must be set to Require for Cesium streaming.");
        }

        private static void ValidatePhotorealisticHybrid()
        {
            ValidatePreview();
            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            Transform buildings = campus != null ? campus.transform.Find("Buildings") : null;
            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            Cesium3DTileset terrain = FindTileset(1);
            if (campus == null || buildings == null || google == null || terrain == null)
                throw new InvalidOperationException("Photorealistic hybrid objects are missing.");
            if (!google.gameObject.activeSelf || google.ionAssetID != GooglePhotorealisticAssetId)
                throw new InvalidOperationException("Google Photorealistic 3D Tiles is not active.");
            if (terrain.gameObject.activeSelf)
                throw new InvalidOperationException("Bing imagery must be disabled while Google Photorealistic 3D Tiles is active.");
            if (campus.GetComponentsInChildren<MeshRenderer>(true).Any(renderer => renderer.enabled))
                throw new InvalidOperationException("Generated campus renderers must be hidden in hybrid mode.");
            if (buildings.GetComponentsInChildren<MeshCollider>(true).Length != 30)
                throw new InvalidOperationException("The 30 adjusted building colliders were not preserved.");
            if (google.createPhysicsMeshes)
                throw new InvalidOperationException("Google visual tiles should not duplicate the adjusted campus collision meshes.");
        }

        private static void ValidateGoogleCampusOverlay()
        {
            ValidatePreview();
            GameObject campus = GameObject.Find(STUSTCampusSceneGenerator.GeneratedRootName);
            Transform buildings = campus != null ? campus.transform.Find("Buildings") : null;
            Transform vegetation = campus != null ? campus.transform.Find(VegetationName) : null;
            Transform ground = campus != null ? campus.transform.Find("Campus Ground (1 unit = 1 meter)") : null;
            Cesium3DTileset google = FindTileset(GooglePhotorealisticAssetId);
            Cesium3DTileset terrain = FindTileset(1);
            if (campus == null || buildings == null || vegetation == null || ground == null || google == null || terrain == null)
                throw new InvalidOperationException("Google campus overlay objects are missing.");
            if (!google.gameObject.activeSelf || google.ionAssetID != GooglePhotorealisticAssetId)
                throw new InvalidOperationException("Google Photorealistic 3D Tiles is not active.");
            if (terrain.gameObject.activeSelf)
                throw new InvalidOperationException("Bing imagery must be disabled while Google Photorealistic 3D Tiles is active.");

            MeshRenderer[] buildingRenderers = buildings.GetComponentsInChildren<MeshRenderer>(true);
            if (buildingRenderers.Length != 30 || buildingRenderers.Any(renderer => !renderer.enabled))
                throw new InvalidOperationException("All 30 adjusted campus buildings must be visible.");
            if (buildingRenderers.Any(renderer =>
                    renderer.sharedMaterials.Length == 0 ||
                    renderer.sharedMaterials.Any(material => material == null) ||
                    !renderer.sharedMaterials.Any(material => material.mainTexture != null)))
                throw new InvalidOperationException("Campus buildings must keep their simple textured materials.");
            if (buildings.GetComponentsInChildren<MeshCollider>(true).Length != 30)
                throw new InvalidOperationException("The 30 adjusted building colliders were not preserved.");

            MeshRenderer groundRenderer = ground.GetComponent<MeshRenderer>();
            if (groundRenderer == null || groundRenderer.enabled)
                throw new InvalidOperationException("The fallback ground must remain hidden so Google imagery stays visible.");
            if (vegetation.GetComponentsInChildren<MeshRenderer>(true).Any(renderer => !renderer.enabled))
                throw new InvalidOperationException("Simple campus vegetation must remain visible.");
            if (google.createPhysicsMeshes || !google.showCreditsOnScreen)
                throw new InvalidOperationException("Google tiles must remain visual-only with credits visible.");
        }

        private static Cesium3DTileset FindTileset(long ionAssetId)
        {
            return UnityEngine.Object.FindObjectsByType<Cesium3DTileset>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None)
                .FirstOrDefault(tileset => tileset.ionAssetID == ionAssetId);
        }

        private static void SetCampusRenderers(GameObject campus, bool enabled)
        {
            foreach (MeshRenderer renderer in campus.GetComponentsInChildren<MeshRenderer>(true))
                renderer.enabled = enabled;
        }

        private static void EnsurePreviewSceneOpen()
        {
            if (SceneManager.GetActiveScene().path != PreviewScenePath)
                EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);
        }

        private static void SaveActivePreviewScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, PreviewScenePath);
        }

        private static void ValidateBuildingAdjustments(Transform buildings)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(STUSTCampusSceneGenerator.OverridesPath);
            STUSTCampusTransformOverrides overrides = asset != null
                ? JsonUtility.FromJson<STUSTCampusTransformOverrides>(asset.text)
                : null;
            if (overrides == null || overrides.buildings == null)
                throw new InvalidDataException("STUST building transform overrides are missing.");

            Dictionary<long, CampusBuildingTransformOverride> expectedById =
                overrides.buildings.ToDictionary(item => item.osmId);
            HashSet<long> generatedIds = new HashSet<long>();
            foreach (Transform building in buildings)
            {
                MeshFilter filter = building.GetComponent<MeshFilter>();
                string meshPath = filter != null ? AssetDatabase.GetAssetPath(filter.sharedMesh) : string.Empty;
                string fileName = Path.GetFileNameWithoutExtension(meshPath);
                int separator = fileName.LastIndexOf('-');
                if (separator < 0 || !long.TryParse(fileName.Substring(separator + 1), out long osmId))
                    throw new InvalidDataException($"Could not identify Cesium preview building {building.name}.");

                generatedIds.Add(osmId);
                if (!expectedById.TryGetValue(osmId, out CampusBuildingTransformOverride expected))
                    continue;
                if ((building.localPosition - expected.localPosition).sqrMagnitude > 0.000001f ||
                    Quaternion.Angle(building.localRotation, expected.localRotation) > 0.001f ||
                    (building.localScale - expected.localScale).sqrMagnitude > 0.000001f)
                    throw new InvalidOperationException($"The saved adjustment was not preserved for {building.name}.");
            }

            if (overrides.excludedOsmIds != null && overrides.excludedOsmIds.Any(generatedIds.Contains))
                throw new InvalidOperationException("An excluded building was copied into the Cesium preview.");
        }
    }
}
#endif
