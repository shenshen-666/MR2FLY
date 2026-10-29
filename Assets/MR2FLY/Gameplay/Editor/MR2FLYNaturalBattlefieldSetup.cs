#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    public static class MR2FLYNaturalBattlefieldSetup
    {
        private const string QuestDevPath = "Assets/MR2FLY/Scenes/QuestDev.unity";
        private const string GeneratedFolder = "Assets/MR2FLY/Environment/NaturalBattlefieldV2";
        private const string ShaderSourceFolder = "Assets/MR2FLY/Environment/NaturalBattlefield";
        private const string TerrainDataPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_Terrain.asset";
        private const string RiverMeshPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_River.asset";
        private const string WaterMaterialPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_Water.mat";
        private const string DynamicGrassMaterialPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_DynamicGrass.mat";
        private const string DynamicGrassShaderPath = ShaderSourceFolder + "/MR2FLY_DynamicGrass.shader";
        private const string DynamicGrassComputePath = ShaderSourceFolder + "/MR2FLY_DynamicGrass.compute";
        private const string InnerverseRoot = "Assets/InnerverseInteractive/Ultimate Nature – Starter";
        private const string EnvironmentRootName = "Environment_NaturalBattlefield";
        private const float TerrainSize = 1400f;
        private const float TerrainHeight = 180f;
        private const int TreeCount = 6000;
        private const int DetailResolution = 512;

        private static readonly Vector2[] MainRoad =
        {
            new Vector2(-15f, -690f), new Vector2(-15f, -570f), new Vector2(-40f, -535f),
            new Vector2(-105f, -505f), new Vector2(-40f, -460f), new Vector2(50f, -370f),
            new Vector2(138f, -280f), new Vector2(157.0946f, -228.3722f), new Vector2(215.612f, -241.6278f),
            new Vector2(275f, -175f), new Vector2(180f, -80f), new Vector2(55f, 60f),
            new Vector2(-35f, 285f), new Vector2(-160f, 360f), new Vector2(-195f, 430f),
            new Vector2(-120f, 475f)
        };

        private static readonly Vector2[] WestFlankRoad =
        {
            new Vector2(-15f, -570f), new Vector2(-335f, -500f), new Vector2(-505f, -300f),
            new Vector2(-520f, -40f), new Vector2(-435f, 245f), new Vector2(-260f, 430f),
            new Vector2(-195f, 430f)
        };

        private static readonly Vector2[] EastHighlandRoad =
        {
            new Vector2(275f, -175f), new Vector2(390f, -260f), new Vector2(475f, -205f),
            new Vector2(505f, 45f), new Vector2(465f, 145f), new Vector2(430f, 250f),
            new Vector2(285f, 310f), new Vector2(55f, 60f)
        };

        private static readonly Vector2[] FordRoad =
        {
            new Vector2(50f, -370f), new Vector2(110f, -320f),
            new Vector2(132.85f, -305f), new Vector2(192.85f, -305f),
            new Vector2(310f, -310f), new Vector2(275f, -175f)
        };

        private static readonly Vector2[] RiverbankRoad = BuildRiverbankRoute();

        private static readonly Vector2[] TrenchLine =
        {
            new Vector2(-225f, 115f), new Vector2(-125f, 160f), new Vector2(-205f, 210f),
            new Vector2(-95f, 260f), new Vector2(20f, 300f), new Vector2(125f, 345f),
            new Vector2(25f, 390f), new Vector2(-75f, 395f), new Vector2(-135f, 448f)
        };

        private static readonly Vector4[] Craters =
        {
            new Vector4(-145f, -70f, 24f, 3.2f), new Vector4(-45f, 25f, 17f, 2.4f),
            new Vector4(95f, 35f, 23f, 3f), new Vector4(165f, -85f, 15f, 2f),
            new Vector4(-185f, 70f, 14f, 2f), new Vector4(30f, -155f, 20f, 2.7f),
            new Vector4(205f, 115f, 18f, 2.2f), new Vector4(-80f, 150f, 13f, 1.8f)
        };

        [MenuItem("MR2FLY/Environment/Build Natural Battlefield")]
        public static void BuildFromMenu()
        {
            Build();
        }

        [MenuItem("MR2FLY/Environment/Validate Natural Battlefield")]
        public static void ValidateFromMenu()
        {
            Validate(false);
        }

        public static string BuildFromCli()
        {
            Build();
            return "[MR2FLY] Natural battlefield build passed.";
        }

        public static string ValidateFromCli()
        {
            Validate(false);
            return "[MR2FLY] Natural battlefield validation passed.";
        }

        private static void Build()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != QuestDevPath)
                throw new InvalidOperationException("Open QuestDev before building the natural battlefield.");
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before building the natural battlefield.");

            EnsureSourceAssets();
            EnsureFolder("Assets/MR2FLY/Environment");
            EnsureFolder(GeneratedFolder);
            RemovePreviousEnvironment(scene);
            DeleteGeneratedAsset(TerrainDataPath);
            DeleteGeneratedAsset(RiverMeshPath);
            DeleteGeneratedAsset(WaterMaterialPath);
            DeleteGeneratedAsset(DynamicGrassMaterialPath);

            GameObject environment = NewSceneObject(scene, EnvironmentRootName);
            Transform terrainGroup = NewChild(environment.transform, "Terrain");
            Transform mountainsGroup = NewChild(environment.transform, "Mountains");
            Transform riverGroup = NewChild(environment.transform, "River");
            Transform roadsGroup = NewChild(environment.transform, "Roads");
            Transform forestGroup = NewChild(environment.transform, "Forest");
            Transform groundCoverGroup = NewChild(environment.transform, "GroundCover");
            Transform rocksGroup = NewChild(environment.transform, "Rocks");
            Transform battlefieldGroup = NewChild(environment.transform, "Battlefield");
            Transform lightingGroup = NewChild(environment.transform, "Lighting");

            Terrain terrain = CreateTerrain(scene, terrainGroup);
            Material water = CreateWaterMaterial();
            CreateTerrainAnchors(terrain, mountainsGroup);
            CreateRoadHierarchy(terrain, roadsGroup);
            CreateRiver(scene, terrain, riverGroup, water);
            CreateForest(scene, terrain, forestGroup);
            CreateGroundCover(scene, terrain, groundCoverGroup);
            CreateRockAreas(scene, terrain, rocksGroup);
            CreateBattlefieldCover(scene, terrain, battlefieldGroup);
            MR2FLYBattlefieldStructures.Build(scene, terrain, environment.transform, GeneratedFolder);
            MR2FLYBattlefieldRouteDetails.Build(scene, terrain, environment.transform, GeneratedFolder, TrenchLine);
            CreateMixedVegetation(scene, terrain, forestGroup);
            CreateLighting(scene, lightingGroup);
            MR2FLYBattlefieldAtmosphereSetup.Build(scene, terrain, environment.transform, GeneratedFolder);
            CreateOcclusionVolume(environment.transform);
            LinkGameplayToTerrain(terrain);

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Validate(false);
            if (!EditorSceneManager.SaveScene(scene, QuestDevPath))
                throw new InvalidOperationException("Unity could not save QuestDev.");

            FrameSceneView();
            Debug.Log("[MR2FLY] Natural battlefield V2 build passed: 1400 m Terrain, six PBR surfaces, camp/outposts/field defenses, connected routes, trench dressing, broken bridge and shallow ford, mixed vegetation, dynamic grass and URP atmosphere.");
        }

        private static Terrain CreateTerrain(Scene scene, Transform parent)
        {
            // Finish source texture reimports before creating mutable native TerrainData.
            TerrainLayer[] surfaceLayers = MR2FLYBattlefieldSurfaceSetup.Build(GeneratedFolder);
            TreePrototype[] treePrototypes = BuildTreePrototypes();
            TerrainData data = new TerrainData
            {
                name = "QuestDev Natural Battlefield Terrain",
                heightmapResolution = 2049,
                alphamapResolution = 1024,
                baseMapResolution = 1024,
                size = new Vector3(TerrainSize, TerrainHeight, TerrainSize)
            };
            AssetDatabase.CreateAsset(data, TerrainDataPath);
            data.SetHeights(0, 0, BuildHeights(data.heightmapResolution));
            data.terrainLayers = surfaceLayers;
            data.SetAlphamaps(0, 0, BuildAlphamaps(data));
            ConfigureTerrainDetails(data);
            data.treePrototypes = treePrototypes;
            data.treeInstances = BuildTrees(data);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            if (data.GetInterpolatedHeight(0.5f, 0.5f) < 2f)
                throw new InvalidOperationException("Terrain height data was not retained after generation.");

            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "Terrain_Main";
            SceneManager.MoveGameObjectToScene(terrainObject, scene);
            terrainObject.transform.SetParent(parent, true);
            terrainObject.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 7f;
            terrain.basemapDistance = 900f;
            terrain.treeDistance = 1600f;
            terrain.treeBillboardDistance = 1400f;
            terrain.treeMaximumFullLODCount = TreeCount;
            terrain.detailObjectDistance = 240f;
            terrain.detailObjectDensity = 1f;
            terrain.Flush();
            return terrain;
        }

        private static TreePrototype[] BuildTreePrototypes()
        {
            EnsureFolder(GeneratedFolder + "/Prefabs");
            TreePrototype[] prototypes = new TreePrototype[2];
            for (int index = 0; index < prototypes.Length; index++)
            {
                string name = $"UNS_Spruce_{index + 1:00}";
                GameObject source = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/" + name + ".prefab");
                GameObject copy = UnityEngine.Object.Instantiate(source);
                try
                {
                    copy.name = name + " Battlefield LOD";
                    LODGroup group = copy.GetComponent<LODGroup>();
                    LOD[] levels = group.GetLODs();
                    float[] thresholds = index == 0 ? new[] { .35f, .14f, .04f, .0035f } : new[] { .22f, .08f, .025f, .002f };
                    for (int level = 0; level < levels.Length; level++)
                        levels[level].screenRelativeTransitionHeight = thresholds[level];
                    group.SetLODs(levels);
                    group.RecalculateBounds();
                    prototypes[index] = new TreePrototype
                    {
                        prefab = PrefabUtility.SaveAsPrefabAsset(copy, GeneratedFolder + "/Prefabs/" + name + "_BattlefieldLOD.prefab")
                    };
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); }
            }
            return prototypes;
        }

        private static void CreateOcclusionVolume(Transform environment)
        {
            Transform root = environment.Find("Occlusion Volume");
            if (root == null) root = NewChild(environment, "Occlusion Volume");
            OcclusionArea area = root.GetComponent<OcclusionArea>();
            if (area == null) area = root.gameObject.AddComponent<OcclusionArea>();
            area.center = new Vector3(0f, 100f, 0f);
            area.size = new Vector3(TerrainSize, 240f, TerrainSize);
            Terrain terrain = environment.Find("Terrain/Terrain_Main").GetComponent<Terrain>();
            MarkStaticRecursive(terrain.gameObject);
        }

        private static float[,] BuildHeights(int resolution)
        {
            float[,] heights = new float[resolution, resolution];
            float campLevel = NaturalHeight(-105f, -505f);
            float northLevel = NaturalHeight(-120f, 475f);
            float eastLevel = NaturalHeight(465f, 145f);
            for (int zIndex = 0; zIndex < resolution; zIndex++)
                for (int xIndex = 0; xIndex < resolution; xIndex++)
                {
                    float x = xIndex / (float)(resolution - 1) * TerrainSize - TerrainSize * 0.5f;
                    float z = zIndex / (float)(resolution - 1) * TerrainSize - TerrainSize * 0.5f;
                    Vector2 point = new Vector2(x, z);
                    float height = NaturalHeight(x, z);
                    height = GradeRoad(point, height, MainRoad, 4.5f);
                    height = GradeRoad(point, height, WestFlankRoad, 3f);
                    height = GradeRoad(point, height, EastHighlandRoad, 3f);
                    height = GradeRoad(point, height, FordRoad, 3.5f);
                    height = GradeRoad(point, height, RiverbankRoad, 2.8f);
                    height = FlattenPad(point, height, new Vector2(-105f, -505f), new Vector2(30f, 40f), campLevel);
                    height = FlattenPad(point, height, new Vector2(-120f, 475f), new Vector2(24f, 22f), northLevel);
                    height = FlattenPad(point, height, new Vector2(465f, 145f), new Vector2(14f, 15f), eastLevel);

                    for (int index = 0; index < Craters.Length; index++)
                    {
                        Vector4 crater = Craters[index];
                        float distance = Vector2.Distance(new Vector2(x, z), new Vector2(crater.x, crater.y));
                        float depression = 1f - SmoothRange(crater.z * 0.35f, crater.z, distance);
                        height -= depression * crater.w;
                    }

                    float trenchDistance = DistanceToPath(new Vector2(x, z), TrenchLine);
                    // Leave an earthen crossing where the main road passes the trench.
                    float roadCrossing = SmoothRange(4.5f, 7f, DistanceToPath(point, MainRoad));
                    height -= (1f - SmoothRange(1.2f, 2.3f, trenchDistance)) * 2.1f * roadCrossing;

                    float riverX = RiverCenterX(z);
                    float riverWidth = RiverWidth(z);
                    float riverDistance = Mathf.Abs(x - riverX);
                    float surface = RiverSurfaceHeight(z);
                    float valley = 1f - SmoothRange(riverWidth * 0.55f, riverWidth * 2.6f, riverDistance);
                    float channel = 1f - SmoothRange(riverWidth * 0.32f, riverWidth * 0.72f, riverDistance);
                    height = Mathf.Lerp(height, Mathf.Min(height, surface + 7f), valley * 0.82f);
                    float ford = 1f - SmoothRange(6f, 12f, Mathf.Abs(z + 305f));
                    height = Mathf.Lerp(height, surface - Mathf.Lerp(2.5f, 0.45f, ford), channel);
                    // Bridge approaches meet the rotated deck, without filling the flowing channel.
                    Vector2 bridgeOffset = point - new Vector2(RiverCenterX(-235f), -235f);
                    const float bridgeAngle = 12.7635f * Mathf.Deg2Rad;
                    float across = bridgeOffset.x * Mathf.Cos(bridgeAngle) - bridgeOffset.y * Mathf.Sin(bridgeAngle);
                    float along = bridgeOffset.x * Mathf.Sin(bridgeAngle) + bridgeOffset.y * Mathf.Cos(bridgeAngle);
                    float bridgeRamp = (1f - SmoothRange(2.8f, 7f, Mathf.Abs(along))) *
                                       SmoothRange(17f, 18.7f, Mathf.Abs(across)) *
                                       (1f - SmoothRange(31f, 43f, Mathf.Abs(across)));
                    height = Mathf.Lerp(height, RiverSurfaceHeight(-235f) + 2.1f, bridgeRamp);

                    heights[zIndex, xIndex] = Mathf.Clamp01(Mathf.Clamp(height, 2f, 176f) / TerrainHeight);
                }
            return heights;
        }

        private static float NaturalHeight(float x, float z)
        {
            float broad = Mathf.PerlinNoise((x + 940f) * 0.0028f, (z + 610f) * 0.0028f);
            float detail = Mathf.PerlinNoise((x + 320f) * 0.011f, (z + 780f) * 0.011f);
            float height = 10f + broad * 6f + detail * 2.2f;
            height += Gaussian(x, z, -570f, 40f, 250f, 690f) * (64f + detail * 18f);
            height += Gaussian(x, z, 565f, 80f, 215f, 640f) * (78f + detail * 22f);
            height += Gaussian(x, z, 0f, 610f, 670f, 175f) * (92f + broad * 34f);
            float edge = SmoothRange(535f, 700f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)));
            float opening = (1f - SmoothRange(90f, 260f, Mathf.Abs(x))) * SmoothRange(-470f, -690f, z);
            height += edge * 34f * (1f - opening * 0.95f);
            float plain = 1f - SmoothRange(245f, 415f, new Vector2(x * 1.05f, z * 0.9f).magnitude);
            height = Mathf.Lerp(height, 13.5f + (broad - 0.5f) * 4f + (detail - 0.5f) * 2f, plain * 0.9f);
            height += Gaussian(x, z, -455f, 120f, 105f, 115f) * 35f;
            height += Gaussian(x, z, 465f, 145f, 95f, 105f) * 38f;
            height += Gaussian(x, z, -120f, 475f, 120f, 90f) * 42f;
            return height + Gaussian(x, z, -360f, -360f, 115f, 110f) * 27f;
        }

        private static Vector2[] BuildRiverbankRoute()
        {
            List<Vector2> route = new List<Vector2> { new Vector2(110f, -320f) };
            for (float z = -305f; z <= 415f; z += 40f)
                route.Add(new Vector2(RiverCenterX(z) - 38f, z));
            route.Add(new Vector2(110f, 430f));
            route.Add(new Vector2(-120f, 475f));
            return route.ToArray();
        }

        private static float GradeRoad(Vector2 point, float height, Vector2[] route, float halfWidth)
        {
            float nearest = float.MaxValue;
            Vector2 nearestPoint = point;
            float margin = halfWidth + 7f;
            for (int i = 0; i < route.Length - 1; i++)
            {
                if (point.x < Mathf.Min(route[i].x, route[i + 1].x) - margin ||
                    point.x > Mathf.Max(route[i].x, route[i + 1].x) + margin ||
                    point.y < Mathf.Min(route[i].y, route[i + 1].y) - margin ||
                    point.y > Mathf.Max(route[i].y, route[i + 1].y) + margin) continue;
                Vector2 delta = route[i + 1] - route[i];
                float t = Mathf.Clamp01(Vector2.Dot(point - route[i], delta) / delta.sqrMagnitude);
                Vector2 projected = route[i] + delta * t;
                float distance = Vector2.Distance(point, projected);
                if (distance >= nearest) continue;
                nearest = distance;
                nearestPoint = projected;
            }
            if (nearest >= margin) return height;
            float target = Mathf.Clamp(NaturalHeight(nearestPoint.x, nearestPoint.y), height - 1.5f, height + 1.5f);
            return Mathf.Lerp(height, target, 1f - SmoothRange(halfWidth, margin, nearest));
        }

        private static float FlattenPad(Vector2 point, float height, Vector2 center, Vector2 halfSize, float level)
        {
            Vector2 offset = point - center;
            float outside = Mathf.Max(Mathf.Abs(offset.x) - halfSize.x, Mathf.Abs(offset.y) - halfSize.y);
            return Mathf.Lerp(height, level, 1f - SmoothRange(0f, 15f, outside));
        }

        private static float[,,] BuildAlphamaps(TerrainData data)
        {
            int resolution = data.alphamapResolution;
            float[,,] maps = new float[resolution, resolution, 6];
            for (int zIndex = 0; zIndex < resolution; zIndex++)
                for (int xIndex = 0; xIndex < resolution; xIndex++)
                {
                    float nx = xIndex / (float)(resolution - 1);
                    float nz = zIndex / (float)(resolution - 1);
                    Vector2 world = new Vector2(nx * TerrainSize - TerrainSize * 0.5f,
                        nz * TerrainSize - TerrainSize * 0.5f);
                    float battlefield = 1f - SmoothRange(245f, 390f,
                        new Vector2(world.x * 1.05f, world.y * 0.9f).magnitude);
                    float variation = Mathf.PerlinNoise((world.x + 500f) * 0.015f, (world.y + 500f) * 0.015f);
                    float mainDistance = DistanceToPath(world, MainRoad);
                    float road = 1f - SmoothRange(3.3f, 5.2f, mainDistance);
                    road = Mathf.Max(road, 1f - SmoothRange(1.8f, 3f, DistanceToPath(world, WestFlankRoad)));
                    road = Mathf.Max(road, 1f - SmoothRange(1.8f, 3f, DistanceToPath(world, EastHighlandRoad)));
                    road = Mathf.Max(road, 1f - SmoothRange(2.5f, 4.5f, DistanceToPath(world, FordRoad)));
                    road = Mathf.Max(road, 1f - SmoothRange(1.8f, 3.2f, DistanceToPath(world, RiverbankRoad)));
                    float trench = 1f - SmoothRange(1.2f, 3.5f, DistanceToPath(world, TrenchLine));
                    float riverDistance = Mathf.Abs(world.x - RiverCenterX(world.y));
                    float riverBank = 1f - SmoothRange(RiverWidth(world.y) * 0.5f,
                        RiverWidth(world.y) * 1.4f, riverDistance);
                    float slope = Mathf.InverseLerp(24f, 47f, data.GetSteepness(nx, nz));
                    float eastRockField = Gaussian(world.x, world.y, 500f, 80f, 160f, 320f);
                    float forest = Gaussian(world.x, world.y, -475f, 0f, 200f, 570f) * (0.65f + variation * 0.35f);
                    forest = Mathf.Max(forest, Gaussian(world.x, world.y, -240f, 475f, 270f, 110f) * 0.75f);
                    float burnt = 0f;
                    foreach (Vector4 crater in Craters)
                    {
                        float distance = Vector2.Distance(world, new Vector2(crater.x, crater.y));
                        burnt = Mathf.Max(burnt, 1f - SmoothRange(crater.z * 0.4f, crater.z * 1.25f, distance));
                    }
                    burnt *= 0.72f + variation * 0.28f;
                    float grass = (1f - battlefield * (0.45f + variation * 0.18f)) * (1f - forest * 0.8f);
                    float dirt = 0.09f + battlefield * (0.28f + variation * 0.18f);
                    float mud = riverBank * 0.8f + battlefield * (1f - variation) * 0.12f;
                    float rock = Mathf.Max(slope * 2.5f, eastRockField * 0.65f);
                    float exposedRidge = Mathf.InverseLerp(80f, 132f, data.GetInterpolatedHeight(nx, nz));
                    rock = Mathf.Max(rock, exposedRidge * (1.3f + variation * 0.5f));
                    grass *= 1f - exposedRidge * 0.7f;
                    dirt *= 1f - exposedRidge * 0.75f;
                    forest *= 1.5f;
                    grass *= 1f - burnt * 0.9f;
                    dirt *= 1f - burnt * 0.6f;
                    float clear = Mathf.Max(road, trench);
                    grass *= 1f - clear;
                    rock *= 1f - clear;
                    forest *= 1f - clear;
                    burnt *= 1f - road;
                    dirt = Mathf.Lerp(dirt, 3f, clear);
                    float wheelRut = 1f - SmoothRange(0.22f, 0.62f, Mathf.Abs(mainDistance - 1.2f));
                    mud += trench * 0.35f + road * variation * 0.3f + wheelRut * 1.1f;
                    float total = grass + dirt + mud + rock + forest + burnt;
                    maps[zIndex, xIndex, 0] = grass / total;
                    maps[zIndex, xIndex, 1] = dirt / total;
                    maps[zIndex, xIndex, 2] = mud / total;
                    maps[zIndex, xIndex, 3] = rock / total;
                    maps[zIndex, xIndex, 4] = forest / total;
                    maps[zIndex, xIndex, 5] = burnt / total;
                }
            return maps;
        }

        private static void ConfigureTerrainDetails(TerrainData data)
        {
            data.SetDetailResolution(DetailResolution, 16);
            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = RequireAsset<Texture2D>(
                        InnerverseRoot + "/Environment/Vegetation/Grass/Textures/UNS_Grass.png"),
                    renderMode = DetailRenderMode.GrassBillboard,
                    minWidth = 0.72f,
                    maxWidth = 1.35f,
                    minHeight = 0.75f,
                    maxHeight = 1.55f,
                    noiseSpread = 0.22f,
                    healthyColor = new Color(0.64f, 0.76f, 0.48f),
                    dryColor = new Color(0.48f, 0.42f, 0.24f)
                },
                new DetailPrototype
                {
                    prototypeTexture = RequireAsset<Texture2D>(
                        InnerverseRoot + "/Environment/Vegetation/Flowers/Textures/UNS_Flower.png"),
                    renderMode = DetailRenderMode.GrassBillboard,
                    minWidth = 0.45f,
                    maxWidth = 0.82f,
                    minHeight = 0.5f,
                    maxHeight = 0.95f,
                    noiseSpread = 0.32f,
                    healthyColor = Color.white,
                    dryColor = new Color(0.82f, 0.72f, 0.58f)
                }
            };
            data.SetDetailLayer(0, 0, 0, BuildDetailMap(data, false));
            data.SetDetailLayer(0, 0, 1, BuildDetailMap(data, true));
        }

        private static int[,] BuildDetailMap(TerrainData data, bool flowers)
        {
            int[,] details = new int[DetailResolution, DetailResolution];
            for (int zIndex = 0; zIndex < DetailResolution; zIndex++)
                for (int xIndex = 0; xIndex < DetailResolution; xIndex++)
                {
                    float nx = xIndex / (float)(DetailResolution - 1);
                    float nz = zIndex / (float)(DetailResolution - 1);
                    float x = nx * TerrainSize - TerrainSize * 0.5f;
                    float z = nz * TerrainSize - TerrainSize * 0.5f;
                    Vector2 world = new Vector2(x, z);
                    float slope = data.GetSteepness(nx, nz);
                    float riverDistance = Mathf.Abs(x - RiverCenterX(z));
                    if (slope > (flowers ? 28f : 36f) || riverDistance < RiverWidth(z) * 0.72f)
                        continue;
                    if (DistanceToPath(world, MainRoad) < 13f || DistanceToPath(world, WestFlankRoad) < 9f ||
                        DistanceToPath(world, EastHighlandRoad) < 9f || DistanceToPath(world, TrenchLine) < 7f ||
                        DistanceToPath(world, FordRoad) < 6f || DistanceToPath(world, RiverbankRoad) < 4f)
                        continue;

                    float radius = new Vector2(x * 1.05f, z * 0.9f).magnitude;
                    float plainFactor = Mathf.Lerp(0.38f, 1f, SmoothRange(220f, 410f, radius));
                    float bankFactor = Mathf.Lerp(0.72f, 1.2f,
                        1f - SmoothRange(RiverWidth(z) * 1.15f, RiverWidth(z) * 3.2f, riverDistance));
                    float noise = Mathf.PerlinNoise((x + 760f) * 0.024f, (z + 690f) * 0.024f);
                    float broadNoise = Mathf.PerlinNoise((x + 240f) * 0.0065f, (z - 310f) * 0.0065f);
                    float suitability = plainFactor * bankFactor * Mathf.InverseLerp(0.22f, 0.78f, broadNoise);

                    if (flowers)
                    {
                        float patch = Mathf.PerlinNoise((x - 190f) * 0.034f, (z + 450f) * 0.034f);
                        if (radius < 275f || noise < 0.56f || patch < 0.62f)
                            continue;
                        details[zIndex, xIndex] = patch > 0.78f ? 2 : 1;
                    }
                    else
                    {
                        float density = Mathf.Lerp(3f, 12f, noise) * Mathf.Clamp01(suitability);
                        details[zIndex, xIndex] = Mathf.RoundToInt(density);
                    }
                }
            return details;
        }

        private static TreeInstance[] BuildTrees(TerrainData data)
        {
            List<TreeInstance> trees = new List<TreeInstance>(TreeCount);
            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(20261019);
            try
            {
                int attempts = 0;
                while (trees.Count < TreeCount && attempts++ < TreeCount * 100)
                {
                    float zone = UnityEngine.Random.value;
                    float x;
                    float z;
                    if (zone < 0.48f)
                    {
                        x = UnityEngine.Random.Range(-665f, -260f);
                        z = UnityEngine.Random.Range(-590f, 545f);
                    }
                    else if (zone < 0.7f)
                    {
                        x = UnityEngine.Random.Range(-345f, 365f);
                        z = UnityEngine.Random.Range(355f, 655f);
                    }
                    else if (zone < 0.86f)
                    {
                        x = UnityEngine.Random.Range(405f, 650f);
                        z = UnityEngine.Random.Range(-455f, 485f);
                    }
                    else
                    {
                        float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                        float radius = UnityEngine.Random.Range(225f, 410f);
                        x = Mathf.Cos(angle) * radius * 1.05f;
                        z = Mathf.Sin(angle) * radius * 0.9f;
                    }

                    Vector2 world = new Vector2(x, z);
                    float nx = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, x);
                    float nz = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, z);
                    float cluster = Mathf.PerlinNoise((x + 730f) * 0.009f, (z + 710f) * 0.009f);
                    if (cluster < 0.38f || data.GetSteepness(nx, nz) > 39f)
                        continue;
                    if (new Vector2(x * 1.05f, z * 0.9f).magnitude < 225f)
                        continue;
                    if (Mathf.Abs(x - RiverCenterX(z)) < RiverWidth(z) * 1.9f)
                        continue;
                    if (DistanceToPath(world, MainRoad) < 18f || DistanceToPath(world, WestFlankRoad) < 12f ||
                        DistanceToPath(world, EastHighlandRoad) < 12f || DistanceToPath(world, TrenchLine) < 6f ||
                        DistanceToPath(world, RiverbankRoad) < 6f || DistanceToPath(world, FordRoad) < 7f ||
                        Vector2.Distance(world, new Vector2(-120f, 475f)) < 35f)
                        continue;

                    float scale = UnityEngine.Random.Range(0.78f, 1.34f);
                    trees.Add(new TreeInstance
                    {
                        position = new Vector3(nx, data.GetInterpolatedHeight(nx, nz) / TerrainHeight, nz),
                        prototypeIndex = UnityEngine.Random.Range(0, 2),
                        widthScale = scale,
                        heightScale = scale * UnityEngine.Random.Range(0.9f, 1.16f),
                        rotation = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }

            if (trees.Count != TreeCount)
                throw new InvalidOperationException($"Only {trees.Count} of {TreeCount} trees could be placed.");
            return trees.ToArray();
        }

        private static void CreateTerrainAnchors(Terrain terrain, Transform parent)
        {
            CreateTerrainAnchor(terrain, parent, "North Mountain Ridge [Terrain Sculpted]", 0f, 610f);
            CreateTerrainAnchor(terrain, parent, "West Mountain Ridge [Terrain Sculpted]", -570f, 40f);
            CreateTerrainAnchor(terrain, parent, "East Rocky Ridge [Terrain Sculpted]", 565f, 80f);
        }

        private static void CreateRoadHierarchy(Terrain terrain, Transform parent)
        {
            CreateRouteMarkers(terrain, parent, "Main Road [Terrain Painted]", MainRoad);
            CreateRouteMarkers(terrain, parent, "West Flank Path [Terrain Painted]", WestFlankRoad);
            CreateRouteMarkers(terrain, parent, "East Highland Path [Terrain Painted]", EastHighlandRoad);
            CreateRouteMarkers(terrain, parent, "Shallow Ford Path [Terrain Painted]", FordRoad);
            CreateRouteMarkers(terrain, parent, "Riverbank Path [Terrain Painted]", RiverbankRoad);
        }

        private static void CreateRiver(Scene scene, Terrain terrain, Transform parent, Material waterMaterial)
        {
            Mesh mesh = BuildRiverMesh();
            AssetDatabase.CreateAsset(mesh, RiverMeshPath);
            GameObject water = new GameObject("River Surface", typeof(MeshFilter), typeof(MeshRenderer));
            SceneManager.MoveGameObjectToScene(water, scene);
            water.transform.SetParent(parent, false);
            water.GetComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = water.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = waterMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            NewChild(parent, "Water Effects [Animated Flow + Fresnel + Shore Foam]");

            Transform bankRocks = NewChild(parent, "Riverbank Rocks");
            Transform bankBoulders = NewChild(parent, "Riverbank Boulders");
            Transform submergedStones = NewChild(parent, "Submerged Stones");
            GameObject[] riverRocks = LoadNumberedPrefabs(
                InnerverseRoot + "/Environment/Rocks/River/Prefabs/UNS_Tiny_Rock_", 5);
            GameObject[] standardRocks = LoadNumberedPrefabs(
                InnerverseRoot + "/Environment/Rocks/Forest/Prefabs/UNS_Standard_Rock_", 5);
            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(31001);
            try
            {
                for (int index = 0; index < 160; index++)
                {
                    float z = UnityEngine.Random.Range(-625f, 625f);
                    float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                    float x = RiverCenterX(z) + side * UnityEngine.Random.Range(RiverWidth(z) * 0.65f, RiverWidth(z) * 1.75f);
                    PlacePrefab(scene, terrain, bankRocks, riverRocks[UnityEngine.Random.Range(0, riverRocks.Length)],
                        x, z, UnityEngine.Random.Range(1.2f, 2.8f), UnityEngine.Random.Range(0f, 360f), 0.45f);
                }
                for (int index = 0; index < 60; index++)
                {
                    float z = UnityEngine.Random.Range(-620f, 620f);
                    float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                    float x = RiverCenterX(z) + side * UnityEngine.Random.Range(
                        RiverWidth(z) * 1.05f, RiverWidth(z) * 2.4f);
                    PlacePrefab(scene, terrain, bankBoulders,
                        standardRocks[UnityEngine.Random.Range(0, standardRocks.Length)], x, z,
                        UnityEngine.Random.Range(0.75f, 1.65f), UnityEngine.Random.Range(0f, 360f), 0.5f);
                }
                for (int index = 0; index < 80; index++)
                {
                    float z = UnityEngine.Random.Range(-610f, 610f);
                    float x = RiverCenterX(z) + UnityEngine.Random.Range(-RiverWidth(z) * 0.28f,
                        RiverWidth(z) * 0.28f);
                    PlacePrefab(scene, terrain, submergedStones,
                        riverRocks[UnityEngine.Random.Range(0, riverRocks.Length)], x, z,
                        UnityEngine.Random.Range(1.1f, 2.35f), UnityEngine.Random.Range(0f, 360f), 0.22f);
                }
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }

            CreateTerrainAnchor(terrain, parent, "Shallow Ford", RiverCenterX(-305f), -305f);
        }

        private static Mesh BuildRiverMesh()
        {
            const int samples = 461;
            const int widthSegments = 6;
            int rowSize = widthSegments + 1;
            Vector3[] vertices = new Vector3[samples * rowSize];
            Vector2[] uv = new Vector2[vertices.Length];
            int[] triangles = new int[(samples - 1) * widthSegments * 6];
            for (int index = 0; index < samples; index++)
            {
                float t = index / (float)(samples - 1);
                float z = Mathf.Lerp(-690f, 690f, t);
                float x = RiverCenterX(z);
                Vector2 tangent = new Vector2(RiverCenterX(z + 1f) - RiverCenterX(z - 1f), 2f).normalized;
                Vector2 across = new Vector2(tangent.y, -tangent.x);
                float halfWidth = RiverWidth(z) * 0.5f;
                Vector2 center = new Vector2(x, z);
                float y = RiverSurfaceHeight(z) + 0.12f;
                for (int widthIndex = 0; widthIndex <= widthSegments; widthIndex++)
                {
                    float acrossT = widthIndex / (float)widthSegments;
                    Vector2 point = center + across * Mathf.Lerp(halfWidth, -halfWidth, acrossT);
                    int vertex = index * rowSize + widthIndex;
                    vertices[vertex] = new Vector3(point.x, y, point.y);
                    uv[vertex] = new Vector2(acrossT, t * 22f);
                }
                if (index == samples - 1)
                    continue;
                for (int widthIndex = 0; widthIndex < widthSegments; widthIndex++)
                {
                    int offset = (index * widthSegments + widthIndex) * 6;
                    int a = index * rowSize + widthIndex;
                    int b = a + 1;
                    int c = a + rowSize;
                    int d = c + 1;
                    triangles[offset] = a;
                    triangles[offset + 1] = b;
                    triangles[offset + 2] = c;
                    triangles[offset + 3] = b;
                    triangles[offset + 4] = d;
                    triangles[offset + 5] = c;
                }
            }

            Mesh mesh = new Mesh { name = "QuestDev Natural Battlefield River" };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(new Vector3(0f, 3f, 0f));
            mesh.bounds = bounds;
            return mesh;
        }

        private static void CreateForest(Scene scene, Terrain terrain, Transform parent)
        {
            Transform west = NewChild(parent, "West Forest");
            Transform north = NewChild(parent, "North Forest");
            Transform east = NewChild(parent, "East Forest");
            NewChild(west, $"Terrain Trees [{TreeCount} total TreeInstances]");

            GameObject[] props =
            {
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Branches/Prefabs/UNS_Branch.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Logs/Prefabs/UNS_Log.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Logs/Prefabs/UNS_Stump.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Bushes/Prefabs/UNS_Bush.prefab"),
                RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Mushrooms/Prefabs/UNS_Mushroom_Patch.prefab")
            };
            PlaceForestProps(scene, terrain, west, props, 190, -640f, -250f, -570f, 520f, 32001);
            PlaceForestProps(scene, terrain, north, props, 90, -350f, 350f, 350f, 625f, 32002);
            PlaceForestProps(scene, terrain, east, props, 70, 390f, 625f, -420f, 430f, 32003);
        }

        private static void PlaceForestProps(Scene scene, Terrain terrain, Transform parent, GameObject[] prefabs,
            int count, float minX, float maxX, float minZ, float maxZ, int seed)
        {
            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);
            try
            {
                int placed = 0;
                int attempts = 0;
                while (placed < count && attempts++ < count * 40)
                {
                    float x = UnityEngine.Random.Range(minX, maxX);
                    float z = UnityEngine.Random.Range(minZ, maxZ);
                    Vector2 point = new Vector2(x, z);
                    float nx = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, x);
                    float nz = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, z);
                    if (terrain.terrainData.GetSteepness(nx, nz) > 38f ||
                        Mathf.Abs(x - RiverCenterX(z)) < RiverWidth(z) * 1.65f ||
                        DistanceToPath(point, MainRoad) < 17f || DistanceToPath(point, WestFlankRoad) < 11f ||
                        DistanceToPath(point, EastHighlandRoad) < 11f)
                        continue;

                    GameObject source = SelectForestProp(prefabs);
                    PlacePrefab(scene, terrain, parent, source,
                        x, z, UnityEngine.Random.Range(0.78f, 1.35f), UnityEngine.Random.Range(0f, 360f), 0.15f);
                    placed++;
                }
                if (placed != count)
                    throw new InvalidOperationException($"Only {placed} of {count} forest props could be placed.");
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }
        }

        private static GameObject SelectForestProp(GameObject[] prefabs)
        {
            float roll = UnityEngine.Random.value;
            if (roll < 0.43f)
                return prefabs[3];
            if (roll < 0.63f)
                return prefabs[4];
            if (roll < 0.77f)
                return prefabs[0];
            if (roll < 0.91f)
                return prefabs[1];
            return prefabs[2];
        }

        private static void CreateGroundCover(Scene scene, Terrain terrain, Transform parent)
        {
            NewChild(parent, $"Terrain Grass Detail [{DetailResolution} x {DetailResolution} density map]");
            NewChild(parent, $"Wildflower Detail [{DetailResolution} x {DetailResolution} density map]");

            GameObject bush = RequireAsset<GameObject>(
                InnerverseRoot + "/Environment/Vegetation/Bushes/Prefabs/UNS_Bush.prefab");
            GameObject grass = RequireAsset<GameObject>(
                InnerverseRoot + "/Environment/Vegetation/Grass/Prefabs/UNS_Grass.prefab");
            GameObject flower = RequireAsset<GameObject>(
                InnerverseRoot + "/Environment/Vegetation/Flowers/Prefabs/UNS_Flower.prefab");

            Transform meadow = NewChild(parent, "Meadow Edge Clusters");
            PlaceMeadowEdgeProps(scene, terrain, meadow, bush, grass, flower, 200);
            Transform riverbank = NewChild(parent, "Riverbank Vegetation");
            PlaceRiverbankProps(scene, terrain, riverbank, bush, grass, 160);
            Transform roadside = NewChild(parent, "Roadside Vegetation");
            PlaceRoadsideProps(scene, terrain, roadside, bush, grass, flower, MainRoad, 90, 32503);
            PlaceRoadsideProps(scene, terrain, roadside, bush, grass, flower, WestFlankRoad, 55, 32504);
            PlaceRoadsideProps(scene, terrain, roadside, bush, grass, flower, EastHighlandRoad, 55, 32505);

            CreateDynamicGrass(terrain, parent);
        }

        private static void CreateDynamicGrass(Terrain terrain, Transform parent)
        {
            MR2FLYDroneController drone = UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>(
                FindObjectsInactive.Include);
            if (drone == null)
                throw new InvalidOperationException("QuestDev must retain the MR2FLY Drone before dynamic grass is created.");

            Transform root = NewChild(parent, "Dynamic Grass [GPU Procedural + Wind + Interaction]");
            MR2FLYDynamicGrassRenderer renderer = root.gameObject.AddComponent<MR2FLYDynamicGrassRenderer>();
            renderer.Configure(terrain, drone.transform, CreateDynamicGrassMaterial(),
                RequireAsset<ComputeShader>(DynamicGrassComputePath));
            EditorUtility.SetDirty(renderer);
        }

        private static void PlaceMeadowEdgeProps(Scene scene, Terrain terrain, Transform parent, GameObject bush,
            GameObject grass, GameObject flower, int count)
        {
            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(32501);
            try
            {
                int placed = 0;
                int attempts = 0;
                while (placed < count && attempts++ < count * 60)
                {
                    float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                    float radius = UnityEngine.Random.Range(215f, 520f);
                    float x = Mathf.Cos(angle) * radius * UnityEngine.Random.Range(0.88f, 1.08f);
                    float z = Mathf.Sin(angle) * radius * UnityEngine.Random.Range(0.82f, 1.1f);
                    Vector2 point = new Vector2(x, z);
                    float nx = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, x);
                    float nz = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, z);
                    if (terrain.terrainData.GetSteepness(nx, nz) > 30f ||
                        Mathf.PerlinNoise((x + 400f) * 0.018f, (z - 240f) * 0.018f) < 0.42f ||
                        Mathf.Abs(x - RiverCenterX(z)) < RiverWidth(z) * 2f ||
                        DistanceToPath(point, MainRoad) < 17f || DistanceToPath(point, WestFlankRoad) < 11f ||
                        DistanceToPath(point, EastHighlandRoad) < 11f)
                        continue;

                    float roll = UnityEngine.Random.value;
                    GameObject source = roll < 0.56f ? bush : roll < 0.83f ? grass : flower;
                    float scale = source == bush
                        ? UnityEngine.Random.Range(0.75f, 1.35f)
                        : source == grass
                            ? UnityEngine.Random.Range(1.15f, 2.2f)
                            : UnityEngine.Random.Range(0.8f, 1.35f);
                    PlacePrefab(scene, terrain, parent, source, x, z, scale,
                        UnityEngine.Random.Range(0f, 360f), 0.08f);
                    placed++;
                }
                if (placed != count)
                    throw new InvalidOperationException($"Only {placed} of {count} meadow props could be placed.");
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }
        }

        private static void PlaceRiverbankProps(Scene scene, Terrain terrain, Transform parent, GameObject bush,
            GameObject grass, int count)
        {
            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(32502);
            try
            {
                int placed = 0;
                int attempts = 0;
                while (placed < count && attempts++ < count * 50)
                {
                    float z = UnityEngine.Random.Range(-625f, 625f);
                    float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                    float x = RiverCenterX(z) + side * UnityEngine.Random.Range(
                        RiverWidth(z) * 1.35f, RiverWidth(z) * 2.7f);
                    Vector2 point = new Vector2(x, z);
                    float nx = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, x);
                    float nz = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, z);
                    if (terrain.terrainData.GetSteepness(nx, nz) > 32f || DistanceToPath(point, MainRoad) < 16f)
                        continue;

                    GameObject source = UnityEngine.Random.value < 0.66f ? bush : grass;
                    float scale = source == bush
                        ? UnityEngine.Random.Range(0.78f, 1.42f)
                        : UnityEngine.Random.Range(1.25f, 2.35f);
                    PlacePrefab(scene, terrain, parent, source, x, z, scale,
                        UnityEngine.Random.Range(0f, 360f), 0.1f);
                    placed++;
                }
                if (placed != count)
                    throw new InvalidOperationException($"Only {placed} of {count} riverbank plants could be placed.");
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }
        }

        private static void PlaceRoadsideProps(Scene scene, Terrain terrain, Transform parent, GameObject bush,
            GameObject grass, GameObject flower, Vector2[] path, int count, int seed)
        {
            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);
            try
            {
                int placed = 0;
                int attempts = 0;
                while (placed < count && attempts++ < count * 40)
                {
                    int segment = UnityEngine.Random.Range(0, path.Length - 1);
                    Vector2 tangent = (path[segment + 1] - path[segment]).normalized;
                    Vector2 side = new Vector2(-tangent.y, tangent.x) *
                                   (UnityEngine.Random.value < 0.5f ? -1f : 1f);
                    Vector2 point = Vector2.Lerp(path[segment], path[segment + 1], UnityEngine.Random.value);
                    point += side * UnityEngine.Random.Range(17f, 34f);
                    point += tangent * UnityEngine.Random.Range(-7f, 7f);

                    float nx = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, point.x);
                    float nz = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, point.y);
                    if (terrain.terrainData.GetSteepness(nx, nz) > 30f ||
                        Mathf.Abs(point.x - RiverCenterX(point.y)) < RiverWidth(point.y) * 1.3f)
                        continue;

                    float roll = UnityEngine.Random.value;
                    GameObject source = roll < 0.52f ? bush : roll < 0.86f ? grass : flower;
                    float scale = source == bush
                        ? UnityEngine.Random.Range(0.72f, 1.3f)
                        : source == grass
                            ? UnityEngine.Random.Range(1.2f, 2.3f)
                            : UnityEngine.Random.Range(0.85f, 1.4f);
                    PlacePrefab(scene, terrain, parent, source, point.x, point.y, scale,
                        UnityEngine.Random.Range(0f, 360f), 0.08f);
                    placed++;
                }
                if (placed != count)
                    throw new InvalidOperationException($"Only {placed} of {count} roadside plants could be placed.");
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }
        }

        private static void CreateRockAreas(Scene scene, Terrain terrain, Transform parent)
        {
            Transform mountainCliffs = NewChild(parent, "Mountain Cliffs");
            Transform eastRockField = NewChild(parent, "East Rock Field");
            Transform forestRockClusters = NewChild(parent, "Forest Rock Clusters");
            GameObject[] cliffs = LoadNumberedPrefabs(
                InnerverseRoot + "/Environment/Rocks/Cliffs/Prefabs/UNS_Rock_Cliff_", 5);
            GameObject[] forestRocks = LoadNumberedPrefabs(
                InnerverseRoot + "/Environment/Rocks/Forest/Prefabs/UNS_Standard_Rock_", 5);

            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(33001);
            try
            {
                for (int index = 0; index < 30; index++)
                {
                    bool north = index < 18;
                    float x = north ? UnityEngine.Random.Range(-560f, 500f) : UnityEngine.Random.Range(500f, 645f);
                    float z = north ? UnityEngine.Random.Range(485f, 640f) : UnityEngine.Random.Range(-120f, 430f);
                    PlacePrefab(scene, terrain, mountainCliffs, cliffs[UnityEngine.Random.Range(0, cliffs.Length)],
                        x, z, UnityEngine.Random.Range(1.1f, 2.4f), UnityEngine.Random.Range(0f, 360f), 1.4f);
                }
                for (int clusterIndex = 0; clusterIndex < 18; clusterIndex++)
                {
                    Vector2 center = new Vector2(UnityEngine.Random.Range(350f, 610f), UnityEngine.Random.Range(-310f, 360f));
                    Transform cluster = NewChild(eastRockField, $"Rock Cluster {clusterIndex + 1:00}");
                    int count = UnityEngine.Random.Range(3, 11);
                    for (int i = 0; i < count; i++)
                    {
                        Vector2 point = center + UnityEngine.Random.insideUnitCircle * 13f;
                        if (DistanceToPath(point, EastHighlandRoad) < 6f || Vector2.Distance(point, new Vector2(465f, 145f)) < 20f)
                            continue;
                        PlacePrefab(scene, terrain, cluster, forestRocks[UnityEngine.Random.Range(0, forestRocks.Length)],
                            point.x, point.y, UnityEngine.Random.Range(0.8f, 2.7f), UnityEngine.Random.Range(0f, 360f), 0.55f);
                    }
                }
                for (int index = 0; index < 100; index++)
                {
                    bool north = index >= 64;
                    float x = north ? UnityEngine.Random.Range(-320f, 330f) : UnityEngine.Random.Range(-645f, -285f);
                    float z = north ? UnityEngine.Random.Range(390f, 620f) : UnityEngine.Random.Range(-560f, 505f);
                    PlacePrefab(scene, terrain, forestRockClusters,
                        forestRocks[UnityEngine.Random.Range(0, forestRocks.Length)], x, z,
                        UnityEngine.Random.Range(0.7f, 2.15f), UnityEngine.Random.Range(0f, 360f), 0.4f);
                }
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }
        }

        private static void CreateMixedVegetation(Scene scene, Terrain terrain, Transform forest)
        {
            Transform trees = NewChild(forest, "Broadleaf Trees");
            Transform undergrowth = NewChild(forest, "Undergrowth Clusters");
            Transform fallen = NewChild(forest, "Fallen Trees And Stumps");
            Transform bankPlants = NewChild(GameObject.Find(EnvironmentRootName).transform.Find("River"), "Riparian Plants");
            string[] treeNames = { "tree_oak", "tree_oak_dark", "tree_detailed", "tree_detailed_dark" };
            string[] plantNames = { "plant_bushDetailed", "plant_bushLarge", "plant_flatShort", "grass_leafsLarge" };
            string[] woodNames = { "stump_old", "stump_oldTall", "stump_roundDetailed", "log_large", "log" };
            GameObject[] treePrefabs = new GameObject[treeNames.Length];
            GameObject[] plants = new GameObject[plantNames.Length];
            GameObject[] deadwood = new GameObject[woodNames.Length];
            for (int i = 0; i < treeNames.Length; i++)
                treePrefabs[i] = MR2FLYBattlefieldStructures.GetOrCreateKenneyPrefab("KenneyNature", treeNames[i], GeneratedFolder);
            for (int i = 0; i < plantNames.Length; i++)
                plants[i] = MR2FLYBattlefieldStructures.GetOrCreateKenneyPrefab("KenneyNature", plantNames[i], GeneratedFolder);
            for (int i = 0; i < woodNames.Length; i++)
                deadwood[i] = MR2FLYBattlefieldStructures.GetOrCreateKenneyPrefab("KenneyNature", woodNames[i], GeneratedFolder);
            UnityEngine.Random.State previous = UnityEngine.Random.state;
            UnityEngine.Random.InitState(421901);
            try
            {
                for (int cluster = 0; cluster < 65; cluster++)
                {
                    Vector2 center = new Vector2(UnityEngine.Random.Range(-610f, -285f), UnityEngine.Random.Range(-560f, 455f));
                    bool edge = center.x > -370f;
                    int count = edge ? 3 : 7;
                    for (int item = 0; item < count; item++)
                    {
                        Vector2 point = center + UnityEngine.Random.insideUnitCircle * 22f;
                        if (!VegetationSite(terrain, point, 35f) || DistanceToPath(point, WestFlankRoad) < 6f) continue;
                        PlaceUpright(scene, terrain, trees, treePrefabs[UnityEngine.Random.Range(0, treePrefabs.Length)],
                            point, UnityEngine.Random.Range(edge ? 5.5f : 8f, edge ? 10f : 15f), .12f);
                    }
                    for (int item = 0; item < 6; item++)
                    {
                        Vector2 point = center + UnityEngine.Random.insideUnitCircle * 18f;
                        if (!VegetationSite(terrain, point, 35f) || DistanceToPath(point, WestFlankRoad) < 4f) continue;
                        PlaceUpright(scene, terrain, undergrowth, plants[UnityEngine.Random.Range(0, plants.Length)],
                            point, UnityEngine.Random.Range(.65f, 1.9f), .04f);
                    }
                    Vector2 logPoint = center + UnityEngine.Random.insideUnitCircle * 12f;
                    if (VegetationSite(terrain, logPoint, 28f) && DistanceToPath(logPoint, WestFlankRoad) > 5f)
                        PlaceUpright(scene, terrain, fallen, deadwood[cluster % deadwood.Length], logPoint,
                            UnityEngine.Random.Range(1.3f, 4.2f), .16f);
                }
                GameObject riparian = MR2FLYBattlefieldStructures.GetOrCreateKenneyPrefab("KenneyNature", "plant_flatTall", GeneratedFolder);
                for (int cluster = 0; cluster < 44; cluster++)
                {
                    float z = UnityEngine.Random.Range(-580f, 560f);
                    float sign = cluster % 2 == 0 ? -1f : 1f;
                    for (int item = 0; item < 5; item++)
                    {
                        Vector2 point = new Vector2(RiverCenterX(z) + sign * UnityEngine.Random.Range(RiverWidth(z) * .75f, RiverWidth(z) * 1.35f),
                            z + UnityEngine.Random.Range(-7f, 7f));
                        if (!VegetationSite(terrain, point, 32f)) continue;
                        PlaceUpright(scene, terrain, bankPlants, riparian, point, UnityEngine.Random.Range(.7f, 1.45f), .04f);
                    }
                }
            }
            finally { UnityEngine.Random.state = previous; }
        }

        private static bool VegetationSite(Terrain terrain, Vector2 point, float maxSlope)
        {
            float nx = Mathf.InverseLerp(-700f, 700f, point.x);
            float nz = Mathf.InverseLerp(-700f, 700f, point.y);
            if (terrain.terrainData.GetSteepness(nx, nz) > maxSlope) return false;
            if (DistanceToPath(point, MainRoad) < 6f || DistanceToPath(point, EastHighlandRoad) < 5f ||
                DistanceToPath(point, FordRoad) < 5f || DistanceToPath(point, RiverbankRoad) < 4f ||
                DistanceToPath(point, TrenchLine) < 4f) return false;
            return TerrainY(terrain, point.x, point.y) > RiverSurfaceHeight(point.y) + .25f;
        }

        private static void PlaceUpright(Scene scene, Terrain terrain, Transform parent, GameObject prefab,
            Vector2 point, float size, float embed)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.transform.SetParent(parent, true);
            instance.transform.SetPositionAndRotation(new Vector3(point.x, TerrainY(terrain, point.x, point.y) - embed, point.y),
                Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            instance.transform.localScale = Vector3.one * size;
            LODGroup lod = instance.GetComponent<LODGroup>();
            if (lod == null)
            {
                lod = instance.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(.015f, instance.GetComponentsInChildren<Renderer>()) });
                lod.RecalculateBounds();
            }
            MarkStaticRecursive(instance);
        }

        private static void CreateBattlefieldCover(Scene scene, Terrain terrain, Transform parent)
        {
            NewChild(parent, "Central Plain [Terrain Sculpted]");
            NewChild(parent, $"Craters [{Craters.Length} Terrain Depressions]");
            NewChild(parent, "Trenches [Terrain Sculpted]");
            Transform debris = NewChild(parent, "Natural Cover And Debris");
            GameObject log = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Logs/Prefabs/UNS_Log.prefab");
            GameObject branch = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Props/Branches/Prefabs/UNS_Branch.prefab");
            GameObject[] rocks = LoadNumberedPrefabs(
                InnerverseRoot + "/Environment/Rocks/Forest/Prefabs/UNS_Standard_Rock_", 5);

            UnityEngine.Random.State oldState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(34001);
            try
            {
                for (int index = 0; index < 120; index++)
                {
                    Vector2 point = UnityEngine.Random.insideUnitCircle * 255f;
                    if (DistanceToPath(point, MainRoad) < 16f)
                    {
                        index--;
                        continue;
                    }
                    GameObject source = index % 3 == 0 ? log : index % 3 == 1 ? branch : rocks[UnityEngine.Random.Range(0, rocks.Length)];
                    PlacePrefab(scene, terrain, debris, source, point.x, point.y,
                        UnityEngine.Random.Range(0.9f, 1.8f), UnityEngine.Random.Range(0f, 360f), 0.3f);
                }
            }
            finally
            {
                UnityEngine.Random.state = oldState;
            }
        }

        private static void CreateLighting(Scene scene, Transform parent)
        {
            RenderSettings.skybox = RequireAsset<Material>(InnerverseRoot + "/Environment/Sky/Materials/UNS_Skybox_Procedural.mat");
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 0.95f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.58f, 0.66f, 0.66f);
            RenderSettings.fogDensity = 0.00125f;

            GameObject sunObject = new GameObject("Late Afternoon Sun", typeof(Light));
            SceneManager.MoveGameObjectToScene(sunObject, scene);
            sunObject.transform.SetParent(parent, false);
            sunObject.transform.rotation = Quaternion.Euler(34f, -38f, 0f);
            Light sun = sunObject.GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.18f;
            sun.color = new Color(1f, 0.93f, 0.83f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(
                InnerverseRoot + "/Demo/Lighting/Forest/UNS_Forest_Volume_Profile.asset");
            if (profile != null)
            {
                GameObject volumeObject = new GameObject("Natural Battlefield Global Volume", typeof(Volume));
                SceneManager.MoveGameObjectToScene(volumeObject, scene);
                volumeObject.transform.SetParent(parent, false);
                Volume volume = volumeObject.GetComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 1f;
                volume.sharedProfile = profile;
            }
        }

        private static void LinkGameplayToTerrain(Terrain terrain)
        {
            MR2FLYDroneController drone = UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            MR2FLYMissionController mission = UnityEngine.Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            if (drone == null || mission == null)
                throw new InvalidOperationException("QuestDev must retain the MR2FLY Drone and Mission roots.");

            Vector3 start = new Vector3(-15f, 0f, -620f);
            start.y = TerrainY(terrain, start.x, start.z) + 1.25f;
            drone.transform.SetPositionAndRotation(start, Quaternion.identity);

            SerializedObject serialized = new SerializedObject(mission);
            serialized.FindProperty("drone").objectReferenceValue = drone;
            serialized.FindProperty("campusGround").objectReferenceValue = terrain.GetComponent<TerrainCollider>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mission);
        }

        private static void Validate(bool reloadScene)
        {
            if (reloadScene)
                EditorSceneManager.OpenScene(QuestDevPath, OpenSceneMode.Single);
            List<string> errors = new List<string>();
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != QuestDevPath)
                errors.Add("QuestDev is not the active scene.");

            GameObject environment = GameObject.Find(EnvironmentRootName);
            Terrain terrain = environment?.transform.Find("Terrain/Terrain_Main")?.GetComponent<Terrain>();
            if (environment == null)
                errors.Add("Natural battlefield environment root is missing.");
            if (terrain == null)
                errors.Add("Natural battlefield Terrain is missing.");
            else
            {
                if (AssetDatabase.GetAssetPath(terrain.terrainData) != TerrainDataPath)
                    errors.Add("QuestDev is not using the independent natural battlefield TerrainData.");
                if (terrain.terrainData.size != new Vector3(TerrainSize, TerrainHeight, TerrainSize))
                    errors.Add("Natural battlefield Terrain size is incorrect.");
                if (terrain.terrainData.treeInstanceCount != TreeCount)
                    errors.Add($"Expected {TreeCount} Terrain trees, found {terrain.terrainData.treeInstanceCount}.");
                if (terrain.GetComponent<TerrainCollider>() == null)
                    errors.Add("Natural battlefield TerrainCollider is missing.");
                ValidateTerrainShape(terrain, errors);
                ValidateTerrainSurface(terrain, errors);
            }

            Transform waterTransform = environment?.transform.Find("River/River Surface");
            MeshFilter waterFilter = waterTransform?.GetComponent<MeshFilter>();
            MeshRenderer waterRenderer = waterTransform?.GetComponent<MeshRenderer>();
            if (waterFilter == null || waterFilter.sharedMesh == null)
                errors.Add("Natural battlefield river mesh is missing.");
            else
            {
                if (AssetDatabase.GetAssetPath(waterFilter.sharedMesh) != RiverMeshPath)
                    errors.Add("River Surface is not using the generated tessellated river mesh.");
                if (waterFilter.sharedMesh.vertexCount < 800)
                    errors.Add("River mesh is not sufficiently tessellated for animated waves.");
            }
            if (waterRenderer == null || waterRenderer.sharedMaterial == null)
                errors.Add("Natural battlefield river material is missing.");
            else
            {
                if (AssetDatabase.GetAssetPath(waterRenderer.sharedMaterial) != WaterMaterialPath)
                    errors.Add("River Surface is not using the generated water material.");
                if (waterRenderer.sharedMaterial.shader == null ||
                    waterRenderer.sharedMaterial.shader.name != "MR2FLY/URP/River Water")
                    errors.Add("River Surface is not using the dedicated animated URP water shader.");
            }

            MR2FLYDynamicGrassRenderer dynamicGrass = environment?.transform
                .Find("GroundCover/Dynamic Grass [GPU Procedural + Wind + Interaction]")
                ?.GetComponent<MR2FLYDynamicGrassRenderer>();
            if (dynamicGrass == null)
                errors.Add("GPU procedural dynamic grass renderer is missing.");
            else
            {
                if (dynamicGrass.AssignedTerrain != terrain)
                    errors.Add("Dynamic grass is not linked to the natural battlefield Terrain.");
                if (dynamicGrass.GrassMaterial == null ||
                    AssetDatabase.GetAssetPath(dynamicGrass.GrassMaterial) != DynamicGrassMaterialPath ||
                    dynamicGrass.GrassMaterial.shader == null ||
                    dynamicGrass.GrassMaterial.shader.name != "MR2FLY/URP/Dynamic Grass")
                    errors.Add("Dynamic grass is not using the generated URP grass material.");
                if (dynamicGrass.PlacementCompute == null ||
                    AssetDatabase.GetAssetPath(dynamicGrass.PlacementCompute) != DynamicGrassComputePath)
                    errors.Add("Dynamic grass placement Compute Shader is missing or incorrect.");
            }

            string[] requiredPaths =
            {
                "Mountains/North Mountain Ridge [Terrain Sculpted]",
                "River/River Surface",
                "River/Water Effects [Animated Flow + Fresnel + Shore Foam]",
                "River/Submerged Stones",
                "BrokenBridge",
                "Roads/Main Road [Terrain Painted]",
                "Roads/West Flank Path [Terrain Painted]",
                "Roads/East Highland Path [Terrain Painted]",
                "Forest/West Forest",
                $"GroundCover/Terrain Grass Detail [{DetailResolution} x {DetailResolution} density map]",
                $"GroundCover/Wildflower Detail [{DetailResolution} x {DetailResolution} density map]",
                "GroundCover/Meadow Edge Clusters",
                "GroundCover/Riverbank Vegetation",
                "GroundCover/Roadside Vegetation",
                "GroundCover/Dynamic Grass [GPU Procedural + Wind + Interaction]",
                "Rocks/East Rock Field",
                "Rocks/Forest Rock Clusters",
                "Battlefield/Central Plain [Terrain Sculpted]",
                "Battlefield/Trenches [Terrain Sculpted]",
                "Lighting/Late Afternoon Sun"
            };
            if (environment != null)
            {
                foreach (string path in requiredPaths)
                    if (environment.transform.Find(path) == null)
                        errors.Add($"Required hierarchy path is missing: {path}");
                MR2FLYBattlefieldStructures.Validate(environment.transform, errors);
                MR2FLYBattlefieldRouteDetails.Validate(environment.transform, errors);
                MR2FLYBattlefieldAtmosphereSetup.Validate(environment.transform, errors);
            }

            if (GameObject.Find("MR2FLY Innerverse Terrain") != null ||
                GameObject.Find("MR2FLY Innerverse Details") != null ||
                GameObject.Find("MR2FLY Forest Sun") != null ||
                GameObject.Find("MR2FLY Forest Global Volume") != null)
                errors.Add("Legacy Innerverse forest environment roots remain in QuestDev.");

            MR2FLYDroneController drone = UnityEngine.Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            MR2FLYMissionController mission = UnityEngine.Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            if (drone == null)
                errors.Add("MR2FLY Drone is missing.");
            else if (dynamicGrass != null && dynamicGrass.InteractionTarget != drone.transform)
                errors.Add("Dynamic grass interaction target is not the retained MR2FLY Drone.");
            if (mission == null)
                errors.Add("MR2FLY Mission is missing.");
            else if (terrain != null)
            {
                SerializedObject serialized = new SerializedObject(mission);
                if (serialized.FindProperty("drone").objectReferenceValue != drone)
                    errors.Add("Mission drone reference changed unexpectedly.");
                if (serialized.FindProperty("campusGround").objectReferenceValue != terrain.GetComponent<TerrainCollider>())
                    errors.Add("Mission ground is not linked to the natural battlefield TerrainCollider.");
                if (serialized.FindProperty("enemyPrefab").objectReferenceValue == null)
                    errors.Add("Mission enemy prefab reference is missing.");
            }

            int activeCameras = 0;
            foreach (Camera camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                if (camera.enabled && camera.gameObject.activeInHierarchy)
                    activeCameras++;
            if (activeCameras != 1)
                errors.Add($"Expected one active camera, found {activeCameras}.");

            foreach (GameObject root in scene.GetRootGameObjects())
                ValidateHierarchy(root, errors);

            if (errors.Count > 0)
                throw new InvalidOperationException("Natural battlefield validation failed:\n- " + string.Join("\n- ", errors));
            Debug.Log($"[MR2FLY] Natural battlefield validation passed: {TreeCount} Terrain trees, " +
                      "grass/flower detail maps, GPU procedural interactive grass, animated depth-aware river, layered ground cover, four tactical heights, drone and mission references.");
        }

        private static void ValidateTerrainShape(Terrain terrain, List<string> errors)
        {
            float center = TerrainY(terrain, 0f, 0f);
            float north = TerrainY(terrain, -120f, 475f);
            float east = TerrainY(terrain, 465f, 145f);
            float west = TerrainY(terrain, -455f, 120f);
            float riverX = RiverCenterX(0f);
            float river = TerrainY(terrain, riverX, 0f);
            float riverBank = TerrainY(terrain, riverX + RiverWidth(0f) * 1.5f, 0f);
            if (north < center + 45f)
                errors.Add("North ridge is not sufficiently higher than the central plain.");
            if (east < center + 24f || west < center + 24f)
                errors.Add("East or west tactical high ground is not sufficiently elevated.");
            if (riverBank < river + 2f)
                errors.Add("River channel is not visibly lower than its bank.");
            float fordDepth = RiverSurfaceHeight(-305f) - TerrainY(terrain, RiverCenterX(-305f), -305f);
            if (fordDepth < 0.3f || fordDepth > 0.7f)
                errors.Add($"Ford terrain water depth must be 0.3–0.7 m, found {fordDepth:F2}.");
            if (terrain.terrainData.heightmapResolution < 2049)
                errors.Add("Terrain resolution is insufficient for the 2.4 m trench floor.");
        }

        private static void ValidateTerrainSurface(Terrain terrain, List<string> errors)
        {
            TerrainData data = terrain.terrainData;
            if (data.terrainLayers.Length != 6)
            {
                errors.Add("Natural battlefield requires Grass, Dirt, Mud, Rock, ForestGround, BurntGround layers.");
                return;
            }

            float roadDirt = TerrainLayerWeight(terrain, -15f, -620f, 1);
            float nearbyGroundDirt = TerrainLayerWeight(terrain, 80f, -620f, 1);
            if (roadDirt < 0.65f || roadDirt < nearbyGroundDirt + 0.3f)
                errors.Add("Main road dirt paint is missing from the Terrain alphamap.");

            if (data.detailResolution != DetailResolution || data.detailPrototypes.Length < 2)
                errors.Add("Natural battlefield grass and flower Terrain detail layers are missing.");
            else
            {
                if (SumDetailLayer(data, 0) < 10000)
                    errors.Add("Terrain grass detail density is unexpectedly sparse.");
                if (SumDetailLayer(data, 1) < 500)
                    errors.Add("Terrain wildflower detail density is unexpectedly sparse.");
            }
        }

        private static long SumDetailLayer(TerrainData data, int layer)
        {
            int[,] details = data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, layer);
            long total = 0;
            for (int z = 0; z < details.GetLength(0); z++)
                for (int x = 0; x < details.GetLength(1); x++)
                    total += details[z, x];
            return total;
        }

        private static float TerrainLayerWeight(Terrain terrain, float x, float z, int layer)
        {
            TerrainData data = terrain.terrainData;
            Vector3 origin = terrain.transform.position;
            int alphaX = Mathf.Clamp(Mathf.RoundToInt(
                Mathf.InverseLerp(origin.x, origin.x + data.size.x, x) * (data.alphamapWidth - 1)),
                0, data.alphamapWidth - 1);
            int alphaZ = Mathf.Clamp(Mathf.RoundToInt(
                Mathf.InverseLerp(origin.z, origin.z + data.size.z, z) * (data.alphamapHeight - 1)),
                0, data.alphamapHeight - 1);
            return data.GetAlphamaps(alphaX, alphaZ, 1, 1)[0, 0, layer];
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
                        errors.Add($"{renderer.name} has a missing material.");
                    else if (material.shader == null || !material.shader.isSupported)
                        errors.Add($"{material.name} uses a missing or unsupported shader.");
                }
            foreach (Transform child in gameObject.transform)
                ValidateHierarchy(child.gameObject, errors);
        }

        private static void PlacePrefab(Scene scene, Terrain terrain, Transform parent, GameObject source,
            float x, float z, float scale, float yaw, float embed)
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(source, scene) as GameObject;
            if (instance == null)
                throw new InvalidOperationException($"Could not instantiate {source.name}.");
            instance.transform.SetParent(parent, true);
            instance.transform.position = new Vector3(x, TerrainY(terrain, x, z) - embed, z);
            float nx = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, x);
            float nz = Mathf.InverseLerp(-TerrainSize * 0.5f, TerrainSize * 0.5f, z);
            Vector3 normal = terrain.terrainData.GetInterpolatedNormal(nx, nz);
            instance.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, yaw, 0f);
            instance.transform.localScale = Vector3.one * scale;
            MarkStaticRecursive(instance);
        }

        private static void CreateRouteMarkers(Terrain terrain, Transform parent, string name, Vector2[] route)
        {
            Transform routeRoot = NewChild(parent, name);
            for (int index = 0; index < route.Length; index++)
                CreateTerrainAnchor(terrain, routeRoot, $"Waypoint {index + 1:00}", route[index].x, route[index].y);
        }

        private static Transform CreateTerrainAnchor(Terrain terrain, Transform parent, string name, float x, float z)
        {
            Transform anchor = NewChild(parent, name);
            anchor.position = new Vector3(x, TerrainY(terrain, x, z), z);
            return anchor;
        }

        private static Transform NewChild(Transform parent, string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        private static GameObject NewSceneObject(Scene scene, string name)
        {
            GameObject gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            return gameObject;
        }

        private static Material CreateWaterMaterial()
        {
            Shader shader = Shader.Find("MR2FLY/URP/River Water");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("MR2FLY URP river water shader is unavailable or unsupported.");

            Material material = new Material(shader)
            {
                name = "Natural Battlefield River Water",
                enableInstancing = true,
                renderQueue = (int)RenderQueue.Transparent
            };
            material.SetColor("_ShallowColor", new Color(0.08f, 0.62f, 0.58f, 0.74f));
            material.SetColor("_DeepColor", new Color(0.015f, 0.22f, 0.34f, 0.88f));
            material.SetColor("_FoamColor", new Color(0.92f, 0.98f, 0.93f, 0.96f));
            material.SetFloat("_WaveHeight", 0.16f);
            material.SetFloat("_WaveScale", 0.055f);
            material.SetFloat("_FlowSpeed", 0.95f);
            material.SetFloat("_FresnelPower", 3.2f);
            material.SetFloat("_DepthRange", 3.8f);
            material.SetFloat("_FoamDistance", 1.2f);
            material.SetFloat("_FoamStrength", 1f);
            material.SetFloat("_Smoothness", 0.9f);
            AssetDatabase.CreateAsset(material, WaterMaterialPath);
            return material;
        }

        private static Material CreateDynamicGrassMaterial()
        {
            Shader shader = RequireAsset<Shader>(DynamicGrassShaderPath);
            if (!shader.isSupported || shader.name != "MR2FLY/URP/Dynamic Grass")
                throw new InvalidOperationException("MR2FLY URP dynamic grass shader is unavailable or unsupported.");

            Material material = new Material(shader)
            {
                name = "Natural Battlefield Dynamic Grass",
                enableInstancing = true
            };
            AssetDatabase.CreateAsset(material, DynamicGrassMaterialPath);
            return material;
        }

        private static GameObject[] LoadNumberedPrefabs(string prefix, int count)
        {
            GameObject[] prefabs = new GameObject[count];
            for (int index = 0; index < count; index++)
                prefabs[index] = RequireAsset<GameObject>($"{prefix}{index + 1:00}.prefab");
            return prefabs;
        }

        private static void RemovePreviousEnvironment(Scene scene)
        {
            HashSet<string> removableRoots = new HashSet<string>(StringComparer.Ordinal)
            {
                EnvironmentRootName,
                "MR2FLY Innerverse Terrain",
                "MR2FLY Forest Sun",
                "MR2FLY Forest Global Volume",
                "MR2FLY Innerverse Details"
            };
            foreach (GameObject root in scene.GetRootGameObjects())
                if (removableRoots.Contains(root.name))
                    UnityEngine.Object.DestroyImmediate(root);
        }

        private static void EnsureSourceAssets()
        {
            RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Grass.terrainlayer");
            RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Dirt.terrainlayer");
            RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/UNS_Spruce_01.prefab");
            RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/UNS_Spruce_02.prefab");
            RequireAsset<Texture2D>(InnerverseRoot + "/Environment/Vegetation/Grass/Textures/UNS_Grass.png");
            RequireAsset<Texture2D>(InnerverseRoot + "/Environment/Vegetation/Flowers/Textures/UNS_Flower.png");
            RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Bushes/Prefabs/UNS_Bush.prefab");
            RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Grass/Prefabs/UNS_Grass.prefab");
            RequireAsset<GameObject>(InnerverseRoot + "/Environment/Vegetation/Flowers/Prefabs/UNS_Flower.prefab");
            RequireAsset<Shader>(DynamicGrassShaderPath);
            RequireAsset<ComputeShader>(DynamicGrassComputePath);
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

        private static void DeleteGeneratedAsset(string path)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) != null && !AssetDatabase.DeleteAsset(path))
                throw new InvalidOperationException($"Could not replace generated asset: {path}");
        }

        private static void MarkStaticRecursive(GameObject root)
        {
            StaticEditorFlags flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                      StaticEditorFlags.OccludeeStatic;
            foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(transform.gameObject, flags);
        }

        private static float TerrainY(Terrain terrain, float x, float z)
        {
            return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        }

        private static float RiverCenterX(float z)
        {
            return 225f + Mathf.Sin((z + 110f) * 0.0075f) * 72f + Mathf.Sin(z * 0.019f) * 20f;
        }

        private static float RiverWidth(float z)
        {
            return 16f + (Mathf.Sin(z * 0.012f + 1.4f) * 0.5f + 0.5f) * 5f;
        }

        private static float RiverSurfaceHeight(float z)
        {
            return Mathf.Lerp(7f, 17f, Mathf.InverseLerp(-700f, 700f, z));
        }

        private static float Gaussian(float x, float z, float centerX, float centerZ, float radiusX, float radiusZ)
        {
            float dx = (x - centerX) / radiusX;
            float dz = (z - centerZ) / radiusZ;
            return Mathf.Exp(-(dx * dx + dz * dz));
        }

        private static float SmoothRange(float start, float end, float value)
        {
            if (Mathf.Approximately(start, end))
                return value < start ? 0f : 1f;
            float t = Mathf.Clamp01((value - start) / (end - start));
            return t * t * (3f - 2f * t);
        }

        private static float DistanceToPath(Vector2 point, Vector2[] path)
        {
            float best = float.MaxValue;
            for (int index = 0; index < path.Length - 1; index++)
            {
                Vector2 start = path[index];
                Vector2 segment = path[index + 1] - start;
                float lengthSquared = segment.sqrMagnitude;
                float t = lengthSquared > 0.001f
                    ? Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared)
                    : 0f;
                best = Mathf.Min(best, (point - start - segment * t).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        private static void FrameSceneView()
        {
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView == null)
                return;
            sceneView.LookAt(new Vector3(0f, 35f, 0f), Quaternion.Euler(56f, -32f, 0f), 820f);
            sceneView.Repaint();
        }
    }
}
#endif
