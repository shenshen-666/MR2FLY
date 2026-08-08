#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MR2FLY.Geospatial.Editor
{
    [Serializable]
    public sealed class GeoPointData
    {
        public double latitude;
        public double longitude;
    }

    [Serializable]
    public sealed class CampusBuildingData
    {
        public string osmType;
        public long osmId;
        public string name;
        public float heightMeters;
        public string heightSource;
        public float levels;
        public GeoPointData[] footprint;
    }

    [Serializable]
    public sealed class STUSTCampusData
    {
        public int schemaVersion;
        public string locationName;
        public long osmRelationId;
        public string source;
        public string sourceUrl;
        public string license;
        public string retrievedUtc;
        public double originLatitude;
        public double originLongitude;
        public double southLatitude;
        public double westLongitude;
        public double northLatitude;
        public double eastLongitude;
        public GeoPointData[] boundary;
        public CampusBuildingData[] buildings;
    }

    [Serializable]
    public sealed class CampusBuildingTransformOverride
    {
        public long osmId;
        public Vector3 localPosition;
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 localScale = Vector3.one;
    }

    [Serializable]
    public sealed class STUSTCampusTransformOverrides
    {
        public int schemaVersion = 1;
        public string locationName = "南臺科技大學";
        public string capturedUtc;
        public long[] excludedOsmIds = Array.Empty<long>();
        public CampusBuildingTransformOverride[] buildings = Array.Empty<CampusBuildingTransformOverride>();
    }

    public static class STUSTCampusSceneGenerator
    {
        public const string ScenePath = "Assets/MR2FLY/Scenes/QuestDev.unity";
        public const string DataPath = "Assets/MR2FLY/Geospatial/Data/STUSTCampus.json";
        public const string OverridesPath = "Assets/MR2FLY/Geospatial/Data/STUSTCampusOverrides.json";
        public const string GeneratedRootName = "MR2FLY Generated STUST Campus";

        private const string GeneratedFolder = "Assets/MR2FLY/Geospatial/Generated";
        private const string MeshFolder = GeneratedFolder + "/Meshes";
        private const string MaterialFolder = GeneratedFolder + "/Materials";
        private const float GroundY = 0f;

        [MenuItem("MR2FLY/Map/Rebuild STUST Campus")]
        public static void RebuildCampusScene()
        {
            MR2FLY.Editor.DroneSimulatorSceneSetup.CreateBasicDroneSimulatorScene();
            Scene scene = SceneManager.GetActiveScene();
            STUSTCampusData data = LoadData();
            ValidateData(data);
            STUSTCampusTransformOverrides overrides = LoadTransformOverrides();
            BuildCampus(scene, data, overrides);
            int generatedCount = data.buildings.Count(building => !overrides.excludedOsmIds.Contains(building.osmId));
            Debug.Log($"[MR2FLY] {data.locationName} generated: {generatedCount} buildings, 1 Unity unit = 1 meter.");
        }

        [MenuItem("MR2FLY/Map/Validate STUST Campus Data")]
        public static void ValidateCampusDataMenu()
        {
            STUSTCampusData data = LoadData();
            ValidateData(data);
            Vector2 size = GetCampusSizeMeters(data);
            Debug.Log($"[MR2FLY] STUST data valid: {data.buildings.Length} buildings, {size.x:F1}m × {size.y:F1}m.");
        }

        [MenuItem("MR2FLY/Map/Save Building Adjustments")]
        public static void SaveBuildingAdjustments()
        {
            GameObject root = GameObject.Find(GeneratedRootName);
            Transform buildingsRoot = root != null ? root.transform.Find("Buildings") : null;
            if (buildingsRoot == null)
                throw new InvalidOperationException("Generate the STUST campus before saving building adjustments.");

            List<CampusBuildingTransformOverride> adjustments = new List<CampusBuildingTransformOverride>();
            for (int i = 0; i < buildingsRoot.childCount; i++)
            {
                Transform building = buildingsRoot.GetChild(i);
                if (IsIdentityTransform(building))
                    continue;

                MeshFilter filter = building.GetComponent<MeshFilter>();
                string meshPath = filter != null ? AssetDatabase.GetAssetPath(filter.sharedMesh) : string.Empty;
                string fileName = Path.GetFileNameWithoutExtension(meshPath);
                int separator = fileName.LastIndexOf('-');
                if (separator < 0 || !long.TryParse(fileName.Substring(separator + 1), out long osmId))
                    throw new InvalidDataException($"Could not identify adjusted building {building.name}.");

                adjustments.Add(new CampusBuildingTransformOverride
                {
                    osmId = osmId,
                    localPosition = building.localPosition,
                    localRotation = building.localRotation,
                    localScale = building.localScale
                });
            }

            STUSTCampusTransformOverrides existingOverrides = LoadTransformOverrides();
            STUSTCampusTransformOverrides overrides = new STUSTCampusTransformOverrides
            {
                capturedUtc = DateTime.UtcNow.ToString("O"),
                excludedOsmIds = existingOverrides.excludedOsmIds,
                buildings = adjustments.OrderBy(item => item.osmId).ToArray()
            };
            File.WriteAllText(OverridesPath, JsonUtility.ToJson(overrides, true));
            AssetDatabase.ImportAsset(OverridesPath, ImportAssetOptions.ForceUpdate);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
            Debug.Log($"[MR2FLY] Saved {overrides.buildings.Length} STUST building transform adjustments.");
        }

        [MenuItem("MR2FLY/Map/Validate Generated STUST Scene")]
        public static void ValidateGeneratedSceneMenu()
        {
            STUSTCampusData data = LoadData();
            ValidateData(data);
            ValidateGeneratedScene(data);
            Debug.Log("[MR2FLY] STUST GENERATED SCENE VALIDATION PASSED");
        }

        /// <summary>Batch-mode entry point used by the project verification command.</summary>
        public static void RunValidationBatch()
        {
            STUSTCampusData data = LoadData();
            ValidateData(data);
            RebuildCampusScene();

            ValidateGeneratedScene(data);

            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath || !EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Generated campus scene could not be saved.");

            Debug.Log("[MR2FLY] STUST CAMPUS VALIDATION PASSED");
        }

        private static void ValidateGeneratedScene(STUSTCampusData data)
        {
            STUSTCampusTransformOverrides overrides = LoadTransformOverrides();
            HashSet<long> excludedIds = new HashSet<long>(overrides.excludedOsmIds);
            Dictionary<long, CampusBuildingData> dataById = data.buildings.ToDictionary(building => building.osmId);
            foreach (long excludedId in excludedIds)
                if (!dataById.ContainsKey(excludedId))
                    throw new InvalidDataException($"Excluded OSM building {excludedId} does not exist in the campus data.");
            int expectedBuildingCount = data.buildings.Length - excludedIds.Count;

            GameObject root = GameObject.Find(GeneratedRootName);
            if (root == null)
                throw new InvalidOperationException("Generated campus root is missing.");
            if (root.GetComponent<MR2FLY.Geospatial.OSMAttributionLabel>() == null)
                throw new InvalidOperationException("OpenStreetMap attribution is missing.");

            Transform buildingsRoot = root.transform.Find("Buildings");
            if (buildingsRoot == null || buildingsRoot.childCount != expectedBuildingCount)
                throw new InvalidOperationException("Generated building count does not match the included campus data.");
            if (buildingsRoot.GetComponentsInChildren<MeshFilter>(true).Length != expectedBuildingCount)
                throw new InvalidOperationException("One or more generated building meshes are missing.");
            if (root.GetComponentsInChildren<MeshCollider>(true).Length != expectedBuildingCount + 1)
                throw new InvalidOperationException("Ground or building collision meshes are missing.");

            foreach (Transform building in buildingsRoot)
            {
                long osmId = GetBuildingOsmId(building);
                if (excludedIds.Contains(osmId))
                    throw new InvalidOperationException($"Excluded building {building.name} was generated.");
                CampusBuildingData buildingData = dataById[osmId];
                Mesh mesh = building.GetComponent<MeshFilter>().sharedMesh;
                if (mesh == null || mesh.subMeshCount != 2 || mesh.vertexCount < buildingData.footprint.Length * 5)
                    throw new InvalidOperationException($"Generated mesh is invalid for {buildingData.name}.");
                if (Mathf.Abs(mesh.bounds.max.y - buildingData.heightMeters) > 0.01f)
                    throw new InvalidOperationException($"Generated height is invalid for {buildingData.name}.");
            }

            GameObject floor = GameObject.Find("Floor");
            if (floor != null && floor.activeSelf)
                throw new InvalidOperationException("The old prototype floor should be disabled.");
            if (GameObject.Find("MR2FLY Drone") == null)
                throw new InvalidOperationException("Drone is missing from the generated campus scene.");
            if (AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }).Length != expectedBuildingCount + 1)
                throw new InvalidOperationException("Generated mesh assets were not all saved.");
            if (AssetDatabase.FindAssets("t:Material", new[] { MaterialFolder }).Length != 5)
                throw new InvalidOperationException("Generated material assets were not all saved.");
            if (AssetDatabase.FindAssets("t:Texture2D", new[] { MaterialFolder }).Length != 5)
                throw new InvalidOperationException("Generated texture assets were not all saved.");

            Dictionary<long, CampusBuildingTransformOverride> overridesById = overrides.buildings.ToDictionary(item => item.osmId);
            foreach (Transform building in buildingsRoot)
            {
                long osmId = GetBuildingOsmId(building);
                if (!overridesById.TryGetValue(osmId, out CampusBuildingTransformOverride expected))
                    continue;
                if ((building.localPosition - expected.localPosition).sqrMagnitude > 0.000001f ||
                    Quaternion.Angle(building.localRotation, expected.localRotation) > 0.001f ||
                    (building.localScale - expected.localScale).sqrMagnitude > 0.000001f)
                    throw new InvalidOperationException($"Saved transform adjustment was not applied to {building.name}.");
            }
        }

        public static STUSTCampusData LoadData()
        {
            TextAsset dataAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
            if (dataAsset == null)
                throw new FileNotFoundException("STUST offline map data was not found.", DataPath);

            STUSTCampusData data = JsonUtility.FromJson<STUSTCampusData>(dataAsset.text);
            if (data == null)
                throw new InvalidDataException("STUST offline map data is not valid JSON.");
            return data;
        }

        public static void ValidateData(STUSTCampusData data)
        {
            if (data.schemaVersion != 1)
                throw new InvalidDataException($"Unsupported campus schema version {data.schemaVersion}.");
            if (data.osmRelationId != 6322938)
                throw new InvalidDataException("The offline data is not the STUST campus relation.");
            if (data.boundary == null || data.boundary.Length < 3)
                throw new InvalidDataException("Campus boundary requires at least three points.");
            if (data.buildings == null || data.buildings.Length != 33)
                throw new InvalidDataException("The first STUST dataset must contain exactly 33 buildings.");

            HashSet<long> ids = new HashSet<long>();
            foreach (CampusBuildingData building in data.buildings)
            {
                if (!ids.Add(building.osmId))
                    throw new InvalidDataException($"Duplicate OSM building id {building.osmId}.");
                if (string.IsNullOrWhiteSpace(building.name))
                    throw new InvalidDataException($"Building {building.osmId} has no name.");
                if (building.heightMeters <= 0f)
                    throw new InvalidDataException($"Building {building.name} has an invalid height.");
                if (building.footprint == null || building.footprint.Length < 3)
                    throw new InvalidDataException($"Building {building.name} has an invalid footprint.");

                List<Vector2> footprint = ToLocalPolygon(building.footprint, data);
                int[] triangles = Triangulate(footprint);
                if (triangles.Length != (footprint.Count - 2) * 3)
                    throw new InvalidDataException($"Building {building.name} could not be triangulated.");
            }

            Vector2 size = GetCampusSizeMeters(data);
            if (size.x < 450f || size.x > 550f || size.y < 500f || size.y > 650f)
                throw new InvalidDataException($"Unexpected campus size {size.x:F1}m × {size.y:F1}m.");
        }

        public static Vector3 ToLocalPosition(GeoPointData point, STUSTCampusData data)
        {
            const double earthRadiusMeters = 6378137.0;
            double radians = Math.PI / 180.0;
            double originLatitudeRadians = data.originLatitude * radians;
            double x = (point.longitude - data.originLongitude) * radians * earthRadiusMeters * Math.Cos(originLatitudeRadians);
            double z = (point.latitude - data.originLatitude) * radians * earthRadiusMeters;
            return new Vector3((float)x, GroundY, (float)z);
        }

        public static Vector2 GetCampusSizeMeters(STUSTCampusData data)
        {
            List<Vector2> boundary = ToLocalPolygon(data.boundary, data);
            float minX = boundary.Min(point => point.x);
            float maxX = boundary.Max(point => point.x);
            float minY = boundary.Min(point => point.y);
            float maxY = boundary.Max(point => point.y);
            return new Vector2(maxX - minX, maxY - minY);
        }

        public static Mesh CreateBuildingMesh(IReadOnlyList<Vector2> footprint, float height)
        {
            if (footprint == null || footprint.Count < 3)
                throw new ArgumentException("A building footprint needs at least three points.", nameof(footprint));
            if (height <= 0f)
                throw new ArgumentOutOfRangeException(nameof(height));

            List<Vector3> vertices = new List<Vector3>(footprint.Count * 5);
            List<Vector2> uvs = new List<Vector2>(footprint.Count * 5);
            List<int> wallTriangles = new List<int>(footprint.Count * 6);
            bool counterClockwise = SignedArea(footprint) > 0f;

            for (int i = 0; i < footprint.Count; i++)
            {
                Vector2 a = footprint[i];
                Vector2 b = footprint[(i + 1) % footprint.Count];
                float width = Vector2.Distance(a, b);
                int offset = vertices.Count;
                vertices.Add(new Vector3(a.x, GroundY, a.y));
                vertices.Add(new Vector3(b.x, GroundY, b.y));
                vertices.Add(new Vector3(b.x, height, b.y));
                vertices.Add(new Vector3(a.x, height, a.y));
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(width / 4f, 0f));
                uvs.Add(new Vector2(width / 4f, height / 3f));
                uvs.Add(new Vector2(0f, height / 3f));

                if (counterClockwise)
                {
                    wallTriangles.AddRange(new[] { offset, offset + 2, offset + 1, offset, offset + 3, offset + 2 });
                }
                else
                {
                    wallTriangles.AddRange(new[] { offset, offset + 1, offset + 2, offset, offset + 2, offset + 3 });
                }
            }

            int roofOffset = vertices.Count;
            foreach (Vector2 point in footprint)
            {
                vertices.Add(new Vector3(point.x, height, point.y));
                uvs.Add(point / 5f);
            }

            int[] roofSource = Triangulate(footprint);
            List<int> roofTriangles = new List<int>(roofSource.Length);
            for (int i = 0; i < roofSource.Length; i += 3)
            {
                roofTriangles.Add(roofOffset + roofSource[i]);
                roofTriangles.Add(roofOffset + roofSource[i + 2]);
                roofTriangles.Add(roofOffset + roofSource[i + 1]);
            }

            Mesh mesh = new Mesh { name = "Generated Building" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(wallTriangles, 0);
            mesh.SetTriangles(roofTriangles, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static int[] Triangulate(IReadOnlyList<Vector2> polygon)
        {
            int count = polygon == null ? 0 : polygon.Count;
            if (count < 3)
                return Array.Empty<int>();

            int[] vertices = new int[count];
            if (SignedArea(polygon) > 0f)
            {
                for (int i = 0; i < count; i++) vertices[i] = i;
            }
            else
            {
                for (int i = 0; i < count; i++) vertices[i] = count - 1 - i;
            }

            List<int> result = new List<int>((count - 2) * 3);
            int remaining = count;
            int guard = remaining * remaining;
            int current = remaining - 1;
            while (remaining > 2)
            {
                if (guard-- <= 0)
                    return Array.Empty<int>();

                int previous = current;
                if (previous >= remaining) previous = 0;
                current = previous + 1;
                if (current >= remaining) current = 0;
                int next = current + 1;
                if (next >= remaining) next = 0;

                int a = vertices[previous];
                int b = vertices[current];
                int c = vertices[next];
                if (!CanClip(polygon, vertices, remaining, previous, current, next))
                    continue;

                result.Add(a);
                result.Add(b);
                result.Add(c);
                for (int i = current; i < remaining - 1; i++) vertices[i] = vertices[i + 1];
                remaining--;
                guard = remaining * remaining;
            }
            return result.ToArray();
        }

        private static void BuildCampus(Scene scene, STUSTCampusData data, STUSTCampusTransformOverrides overrides)
        {
            GameObject existing = GameObject.Find(GeneratedRootName);
            if (existing != null)
                UnityEngine.Object.DestroyImmediate(existing);

            GameObject oldFloor = GameObject.Find("Floor");
            if (oldFloor != null)
                oldFloor.SetActive(false);

            RecreateGeneratedAssets();
            Material groundMaterial = CreateGroundMaterial();
            Material[] wallMaterials =
            {
                CreateWallMaterial("Wall Warm", new Color(0.72f, 0.62f, 0.50f)),
                CreateWallMaterial("Wall Light", new Color(0.78f, 0.78f, 0.72f)),
                CreateWallMaterial("Wall Brick", new Color(0.60f, 0.42f, 0.34f))
            };
            Material roofMaterial = CreateRoofMaterial();

            GameObject root = new GameObject(GeneratedRootName);
            root.AddComponent<MR2FLY.Geospatial.OSMAttributionLabel>();
            GameObject ground = CreateGround(data, groundMaterial, root.transform);
            GameObject buildingsRoot = new GameObject("Buildings");
            buildingsRoot.transform.SetParent(root.transform, false);

            Dictionary<long, CampusBuildingTransformOverride> overridesById = overrides.buildings.ToDictionary(item => item.osmId);
            HashSet<long> excludedIds = new HashSet<long>(overrides.excludedOsmIds);

            List<List<Vector2>> buildingPolygons = new List<List<Vector2>>(data.buildings.Length);
            for (int i = 0; i < data.buildings.Length; i++)
            {
                CampusBuildingData building = data.buildings[i];
                if (excludedIds.Contains(building.osmId))
                    continue;
                List<Vector2> footprint = ToLocalPolygon(building.footprint, data);
                GameObject buildingObject = CreateBuilding(building, footprint, wallMaterials[i % wallMaterials.Length], roofMaterial, buildingsRoot.transform, i);
                if (overridesById.TryGetValue(building.osmId, out CampusBuildingTransformOverride transformOverride))
                    ApplyTransformOverride(buildingObject.transform, transformOverride);
                buildingPolygons.Add(footprint.Select(point =>
                {
                    Vector3 transformed = buildingObject.transform.TransformPoint(new Vector3(point.x, GroundY, point.y));
                    return new Vector2(transformed.x, transformed.z);
                }).ToList());
            }

            List<Vector2> campusBoundary = ToLocalPolygon(data.boundary, data);
            Vector3 spawn = FindOpenSpawn(campusBoundary, buildingPolygons);
            GameObject drone = GameObject.Find("MR2FLY Drone");
            if (drone != null)
                drone.transform.SetPositionAndRotation(spawn, Quaternion.identity);

            Selection.activeGameObject = ground;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        private static GameObject CreateGround(STUSTCampusData data, Material material, Transform parent)
        {
            List<Vector2> polygon = ToLocalPolygon(data.boundary, data);
            int[] sourceTriangles = Triangulate(polygon);
            if (sourceTriangles.Length == 0)
                throw new InvalidDataException("Campus boundary could not be triangulated.");

            Vector3[] vertices = polygon.Select(point => new Vector3(point.x, GroundY, point.y)).ToArray();
            Vector2[] uvs = polygon.Select(point => point / 8f).ToArray();
            int[] triangles = new int[sourceTriangles.Length];
            for (int i = 0; i < sourceTriangles.Length; i += 3)
            {
                triangles[i] = sourceTriangles[i];
                triangles[i + 1] = sourceTriangles[i + 2];
                triangles[i + 2] = sourceTriangles[i + 1];
            }

            Mesh mesh = new Mesh { name = "STUST Campus Ground" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, MeshFolder + "/Campus Ground.asset");

            GameObject ground = new GameObject("Campus Ground (1 unit = 1 meter)", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            ground.transform.SetParent(parent, false);
            ground.GetComponent<MeshFilter>().sharedMesh = mesh;
            ground.GetComponent<MeshRenderer>().sharedMaterial = material;
            ground.GetComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return ground;
        }

        private static GameObject CreateBuilding(CampusBuildingData data, List<Vector2> footprint, Material wall, Material roof, Transform parent, int index)
        {
            Mesh mesh = CreateBuildingMesh(footprint, data.heightMeters);
            mesh.name = data.name;
            string meshPath = $"{MeshFolder}/{index:00}-{data.osmId}.asset";
            AssetDatabase.CreateAsset(mesh, meshPath);

            GameObject building = new GameObject($"{index + 1:00} {data.name}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            building.transform.SetParent(parent, false);
            building.GetComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = building.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { wall, roof };
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            building.GetComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(building, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            return building;
        }

        private static STUSTCampusTransformOverrides LoadTransformOverrides()
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(OverridesPath);
            if (asset == null)
                return new STUSTCampusTransformOverrides();
            STUSTCampusTransformOverrides overrides = JsonUtility.FromJson<STUSTCampusTransformOverrides>(asset.text);
            if (overrides == null || overrides.schemaVersion != 1 || overrides.buildings == null)
                throw new InvalidDataException("STUST building transform overrides are invalid.");
            overrides.excludedOsmIds ??= Array.Empty<long>();
            if (overrides.excludedOsmIds.Distinct().Count() != overrides.excludedOsmIds.Length)
                throw new InvalidDataException("STUST excluded building ids contain duplicates.");
            return overrides;
        }

        private static void ApplyTransformOverride(Transform target, CampusBuildingTransformOverride transformOverride)
        {
            target.localPosition = transformOverride.localPosition;
            target.localRotation = transformOverride.localRotation;
            target.localScale = transformOverride.localScale;
        }

        private static bool IsIdentityTransform(Transform transform)
        {
            return transform.localPosition.sqrMagnitude <= 0.000001f &&
                   Quaternion.Angle(transform.localRotation, Quaternion.identity) <= 0.001f &&
                   (transform.localScale - Vector3.one).sqrMagnitude <= 0.000001f;
        }

        private static long GetBuildingOsmId(Transform building)
        {
            MeshFilter filter = building.GetComponent<MeshFilter>();
            string fileName = Path.GetFileNameWithoutExtension(filter != null ? AssetDatabase.GetAssetPath(filter.sharedMesh) : string.Empty);
            int separator = fileName.LastIndexOf('-');
            if (separator < 0 || !long.TryParse(fileName.Substring(separator + 1), out long osmId))
                throw new InvalidDataException($"Could not identify building {building.name}.");
            return osmId;
        }

        private static List<Vector2> ToLocalPolygon(IEnumerable<GeoPointData> points, STUSTCampusData data)
        {
            return points.Select(point =>
            {
                Vector3 local = ToLocalPosition(point, data);
                return new Vector2(local.x, local.z);
            }).ToList();
        }

        private static Vector3 FindOpenSpawn(IReadOnlyList<Vector2> boundary, IReadOnlyList<List<Vector2>> buildings)
        {
            float minX = boundary.Min(point => point.x);
            float maxX = boundary.Max(point => point.x);
            float minY = boundary.Min(point => point.y);
            float maxY = boundary.Max(point => point.y);
            List<Vector2> candidates = new List<Vector2>();
            for (float z = minY + 10f; z <= maxY - 10f; z += 10f)
                for (float x = minX + 10f; x <= maxX - 10f; x += 10f)
                    candidates.Add(new Vector2(x, z));

            foreach (Vector2 candidate in candidates.OrderBy(point => point.sqrMagnitude))
            {
                if (!PointInPolygon(candidate, boundary))
                    continue;
                if (buildings.All(building => !PointInPolygon(candidate, building) && DistanceToEdges(candidate, building) >= 6f))
                    return new Vector3(candidate.x, 1.25f, candidate.y);
            }
            throw new InvalidOperationException("No clear drone spawn point was found inside the campus.");
        }

        private static float DistanceToEdges(Vector2 point, IReadOnlyList<Vector2> polygon)
        {
            float distance = float.MaxValue;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                Vector2 edge = b - a;
                float denominator = edge.sqrMagnitude;
                float t = denominator <= Mathf.Epsilon ? 0f : Mathf.Clamp01(Vector2.Dot(point - a, edge) / denominator);
                distance = Mathf.Min(distance, Vector2.Distance(point, a + edge * t));
            }
            return distance;
        }

        private static bool PointInPolygon(Vector2 point, IReadOnlyList<Vector2> polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y) && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static float SignedArea(IReadOnlyList<Vector2> polygon)
        {
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Count];
                area += a.x * b.y - b.x * a.y;
            }
            return area * 0.5f;
        }

        private static bool CanClip(IReadOnlyList<Vector2> polygon, int[] vertices, int count, int previous, int current, int next)
        {
            Vector2 a = polygon[vertices[previous]];
            Vector2 b = polygon[vertices[current]];
            Vector2 c = polygon[vertices[next]];
            if ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) <= Mathf.Epsilon)
                return false;

            for (int i = 0; i < count; i++)
            {
                if (i == previous || i == current || i == next)
                    continue;
                if (PointInTriangle(polygon[vertices[i]], a, b, c))
                    return false;
            }
            return true;
        }

        private static bool PointInTriangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
        {
            float ab = Cross(b - a, point - a);
            float bc = Cross(c - b, point - b);
            float ca = Cross(a - c, point - c);
            return ab >= -Mathf.Epsilon && bc >= -Mathf.Epsilon && ca >= -Mathf.Epsilon;
        }

        private static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }

        private static void RecreateGeneratedAssets()
        {
            if (AssetDatabase.IsValidFolder(GeneratedFolder))
                AssetDatabase.DeleteAsset(GeneratedFolder);
            EnsureFolder(GeneratedFolder);
            EnsureFolder(MeshFolder);
            EnsureFolder(MaterialFolder);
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

        private static Material CreateGroundMaterial()
        {
            Texture2D texture = CreateTexture("Ground Texture", 32, (x, y) =>
            {
                bool pathLine = x % 8 == 0 || y % 8 == 0;
                return pathLine ? new Color(0.34f, 0.37f, 0.30f) : new Color(0.42f, 0.48f, 0.34f);
            });
            return CreateMaterial("Campus Ground", texture, Color.white);
        }

        private static Material CreateWallMaterial(string name, Color tint)
        {
            Texture2D texture = CreateTexture(name + " Texture", 32, (x, y) =>
            {
                bool seam = y % 8 == 0;
                bool window = x % 8 >= 2 && x % 8 <= 5 && y % 8 >= 2 && y % 8 <= 5;
                if (seam) return Color.Lerp(tint, Color.black, 0.12f);
                if (window) return new Color(0.20f, 0.30f, 0.36f);
                return tint;
            });
            return CreateMaterial(name, texture, Color.white);
        }

        private static Material CreateRoofMaterial()
        {
            Texture2D texture = CreateTexture("Roof Texture", 32, (x, y) =>
                (x / 4 + y / 4) % 2 == 0 ? new Color(0.38f, 0.39f, 0.40f) : new Color(0.32f, 0.33f, 0.34f));
            return CreateMaterial("Building Roof", texture, Color.white);
        }

        private static Texture2D CreateTexture(string name, int size, Func<int, int, Color> pixel)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            Color[] colors = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    colors[y * size + x] = pixel(x, y);
            texture.SetPixels(colors);
            texture.Apply(true, false);
            AssetDatabase.CreateAsset(texture, $"{MaterialFolder}/{SanitizeFileName(name)}.asset");
            return texture;
        }

        private static Material CreateMaterial(string name, Texture texture, Color tint)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (shader == null)
                throw new InvalidOperationException("No supported lit shader was found.");
            Material material = new Material(shader) { name = name, color = tint, mainTexture = texture };
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
            AssetDatabase.CreateAsset(material, $"{MaterialFolder}/{SanitizeFileName(name)}.mat");
            return material;
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, '-');
            return name;
        }
    }
}
#endif
