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
        private const string GeneratedFolder = "Assets/MR2FLY/Environment/NaturalBattlefield";
        private const string TerrainDataPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_Terrain.asset";
        private const string RiverMeshPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_River.asset";
        private const string WoodMaterialPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_Wood.mat";
        private const string WaterMaterialPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_Water.mat";
        private const string DynamicGrassMaterialPath = GeneratedFolder + "/QuestDev_NaturalBattlefield_DynamicGrass.mat";
        private const string DynamicGrassShaderPath = GeneratedFolder + "/MR2FLY_DynamicGrass.shader";
        private const string DynamicGrassComputePath = GeneratedFolder + "/MR2FLY_DynamicGrass.compute";
        private const string InnerverseRoot = "Assets/InnerverseInteractive/Ultimate Nature – Starter";
        private const string EnvironmentRootName = "Environment_NaturalBattlefield";
        private const float TerrainSize = 1400f;
        private const float TerrainHeight = 180f;
        private const int TreeCount = 2600;
        private const int DetailResolution = 512;

        private static readonly Vector2[] MainRoad =
        {
            new Vector2(-15f, -690f), new Vector2(-5f, -525f), new Vector2(75f, -370f),
            new Vector2(205f, -235f), new Vector2(135f, -90f), new Vector2(30f, 80f),
            new Vector2(-35f, 285f), new Vector2(-105f, 475f)
        };

        private static readonly Vector2[] WestFlankRoad =
        {
            new Vector2(-70f, -620f), new Vector2(-335f, -500f), new Vector2(-505f, -300f),
            new Vector2(-520f, -40f), new Vector2(-435f, 245f), new Vector2(-260f, 430f)
        };

        private static readonly Vector2[] EastHighlandRoad =
        {
            new Vector2(285f, -600f), new Vector2(390f, -420f), new Vector2(475f, -205f),
            new Vector2(505f, 45f), new Vector2(465f, 245f), new Vector2(355f, 405f)
        };

        private static readonly Vector2[] TrenchLine =
        {
            new Vector2(-225f, 115f), new Vector2(-125f, 160f), new Vector2(-205f, 210f),
            new Vector2(-95f, 260f), new Vector2(20f, 300f), new Vector2(125f, 345f)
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
            DeleteGeneratedAsset(WoodMaterialPath);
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
            Transform highGroundGroup = NewChild(environment.transform, "TacticalHighGround");
            Transform lightingGroup = NewChild(environment.transform, "Lighting");

            Terrain terrain = CreateTerrain(scene, terrainGroup);
            Material wood = CreateWoodMaterial();
            Material water = CreateWaterMaterial();
            CreateTerrainAnchors(terrain, mountainsGroup);
            CreateRoadHierarchy(terrain, roadsGroup);
            CreateRiver(scene, terrain, riverGroup, water, wood);
            CreateForest(scene, terrain, forestGroup);
            CreateGroundCover(scene, terrain, groundCoverGroup);
            CreateRockAreas(scene, terrain, rocksGroup);
            CreateBattlefieldCover(scene, terrain, battlefieldGroup);
            CreateTacticalHighGround(scene, terrain, highGroundGroup, wood);
            CreateLighting(scene, lightingGroup);
            LinkGameplayToTerrain(terrain);

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, QuestDevPath))
                throw new InvalidOperationException("Unity could not save QuestDev.");

            Validate(false);
            FrameSceneView();
            Debug.Log("[MR2FLY] Natural battlefield polish build passed: preserved 1400 m Terrain layout, added denser forest layers, GPU procedural interactive grass, riverbank dressing and animated URP river water.");
        }

        private static Terrain CreateTerrain(Scene scene, Transform parent)
        {
            TerrainData data = new TerrainData
            {
                name = "QuestDev Natural Battlefield Terrain",
                heightmapResolution = 513,
                alphamapResolution = 512,
                baseMapResolution = 1024,
                size = new Vector3(TerrainSize, TerrainHeight, TerrainSize)
            };
            AssetDatabase.CreateAsset(data, TerrainDataPath);
            data.SetHeights(0, 0, BuildHeights(data.heightmapResolution));
            data.terrainLayers = new[]
            {
                RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Grass.terrainlayer"),
                RequireAsset<TerrainLayer>(InnerverseRoot + "/Environment/Terrain/Layers/UNS_Dirt.terrainlayer")
            };
            data.SetAlphamaps(0, 0, BuildAlphamaps(data));
            ConfigureTerrainDetails(data);
            data.treePrototypes = new[]
            {
                new TreePrototype { prefab = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/UNS_Spruce_01.prefab") },
                new TreePrototype { prefab = RequireAsset<GameObject>(InnerverseRoot + "/Environment/Trees/Fir/Prefabs/UNS_Spruce_02.prefab") }
            };
            data.treeInstances = BuildTrees(data);
            EditorUtility.SetDirty(data);

            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.name = "Terrain_Main";
            SceneManager.MoveGameObjectToScene(terrainObject, scene);
            terrainObject.transform.SetParent(parent, true);
            terrainObject.transform.position = new Vector3(-TerrainSize * 0.5f, 0f, -TerrainSize * 0.5f);
            Terrain terrain = terrainObject.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 7f;
            terrain.basemapDistance = 900f;
            terrain.treeDistance = 1200f;
            terrain.treeBillboardDistance = 320f;
            terrain.detailObjectDistance = 240f;
            terrain.detailObjectDensity = 1f;
            terrain.Flush();
            return terrain;
        }

        private static float[,] BuildHeights(int resolution)
        {
            float[,] heights = new float[resolution, resolution];
            for (int zIndex = 0; zIndex < resolution; zIndex++)
                for (int xIndex = 0; xIndex < resolution; xIndex++)
                {
                    float x = xIndex / (float)(resolution - 1) * TerrainSize - TerrainSize * 0.5f;
                    float z = zIndex / (float)(resolution - 1) * TerrainSize - TerrainSize * 0.5f;
                    float broadNoise = Mathf.PerlinNoise((x + 940f) * 0.0028f, (z + 610f) * 0.0028f);
                    float detailNoise = Mathf.PerlinNoise((x + 320f) * 0.011f, (z + 780f) * 0.011f);
                    float height = 10f + broadNoise * 6f + detailNoise * 2.2f;

                    float westRidge = Gaussian(x, z, -570f, 40f, 250f, 690f);
                    float eastRidge = Gaussian(x, z, 565f, 80f, 215f, 640f);
                    float northRidge = Gaussian(x, z, 0f, 610f, 670f, 175f);
                    height += westRidge * (64f + detailNoise * 18f);
                    height += eastRidge * (78f + detailNoise * 22f);
                    height += northRidge * (92f + broadNoise * 34f);

                    float edge = SmoothRange(535f, 700f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)));
                    float southOpening = (1f - SmoothRange(90f, 260f, Mathf.Abs(x))) *
                                         SmoothRange(-470f, -690f, z);
                    height += edge * 34f * (1f - southOpening * 0.95f);

                    float centralDistance = new Vector2(x * 1.05f, z * 0.9f).magnitude;
                    float centralPlain = 1f - SmoothRange(245f, 415f, centralDistance);
                    float centralTarget = 13.5f + (broadNoise - 0.5f) * 4f + (detailNoise - 0.5f) * 2f;
                    height = Mathf.Lerp(height, centralTarget, centralPlain * 0.9f);

                    height += Gaussian(x, z, -455f, 120f, 105f, 115f) * 35f;
                    height += Gaussian(x, z, 465f, 145f, 95f, 105f) * 38f;
                    height += Gaussian(x, z, -120f, 475f, 120f, 90f) * 42f;
                    height += Gaussian(x, z, -360f, -360f, 115f, 110f) * 27f;

                    for (int index = 0; index < Craters.Length; index++)
                    {
                        Vector4 crater = Craters[index];
                        float distance = Vector2.Distance(new Vector2(x, z), new Vector2(crater.x, crater.y));
                        float depression = 1f - SmoothRange(crater.z * 0.35f, crater.z, distance);
                        height -= depression * crater.w;
                    }

                    float trenchDistance = DistanceToPath(new Vector2(x, z), TrenchLine);
                    height -= (1f - SmoothRange(3.5f, 9f, trenchDistance)) * 2.1f;

                    float riverX = RiverCenterX(z);
                    float riverWidth = RiverWidth(z);
                    float riverDistance = Mathf.Abs(x - riverX);
                    float surface = RiverSurfaceHeight(z);
                    float valley = 1f - SmoothRange(riverWidth * 0.55f, riverWidth * 2.6f, riverDistance);
                    float channel = 1f - SmoothRange(riverWidth * 0.32f, riverWidth * 0.72f, riverDistance);
                    height = Mathf.Lerp(height, Mathf.Min(height, surface + 7f), valley * 0.82f);
                    height = Mathf.Lerp(height, surface - 2.5f, channel);

                    heights[zIndex, xIndex] = Mathf.Clamp01(Mathf.Clamp(height, 2f, 176f) / TerrainHeight);
                }
            return heights;
        }

        private static float[,,] BuildAlphamaps(TerrainData data)
        {
            int resolution = data.alphamapResolution;
            float[,,] maps = new float[resolution, resolution, 2];
            for (int zIndex = 0; zIndex < resolution; zIndex++)
                for (int xIndex = 0; xIndex < resolution; xIndex++)
                {
                    float nx = xIndex / (float)(resolution - 1);
                    float nz = zIndex / (float)(resolution - 1);
                    Vector2 world = new Vector2(nx * TerrainSize - TerrainSize * 0.5f,
                        nz * TerrainSize - TerrainSize * 0.5f);
                    float battlefield = 1f - SmoothRange(245f, 390f,
                        new Vector2(world.x * 1.05f, world.y * 0.9f).magnitude);
                    float mainRoad = 1f - SmoothRange(6f, 15f, DistanceToPath(world, MainRoad));
                    float westRoad = 1f - SmoothRange(3.5f, 10f, DistanceToPath(world, WestFlankRoad));
                    float eastRoad = 1f - SmoothRange(3.5f, 10f, DistanceToPath(world, EastHighlandRoad));
                    float trench = 1f - SmoothRange(3f, 10f, DistanceToPath(world, TrenchLine));
                    float riverBank = 1f - SmoothRange(RiverWidth(world.y) * 0.55f,
                        RiverWidth(world.y) * 1.9f, Mathf.Abs(world.x - RiverCenterX(world.y)));
                    float slope = Mathf.InverseLerp(22f, 46f, data.GetSteepness(nx, nz));
                    float eastRockField = Gaussian(world.x, world.y, 475f, 80f, 210f, 340f);
                    float variation = Mathf.PerlinNoise((world.x + 500f) * 0.015f, (world.y + 500f) * 0.015f);
                    float dirt = Mathf.Max(mainRoad, Mathf.Max(westRoad, eastRoad));
                    dirt = Mathf.Max(dirt, battlefield * Mathf.Lerp(0.56f, 0.82f, variation));
                    dirt = Mathf.Max(dirt, trench * 0.92f);
                    dirt = Mathf.Max(dirt, riverBank * 0.72f);
                    dirt = Mathf.Max(dirt, slope * 0.8f);
                    dirt = Mathf.Max(dirt, eastRockField * 0.7f);
                    dirt = Mathf.Clamp01(0.08f + dirt * 0.92f);
                    maps[zIndex, xIndex, 0] = 1f - dirt;
                    maps[zIndex, xIndex, 1] = dirt;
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
                        DistanceToPath(world, EastHighlandRoad) < 9f || DistanceToPath(world, TrenchLine) < 7f)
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
                        DistanceToPath(world, EastHighlandRoad) < 12f)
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
        }

        private static void CreateRiver(Scene scene, Terrain terrain, Transform parent, Material waterMaterial,
            Material wood)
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

            Transform crossing = NewChild(parent, "Broken Bridge And Ford");
            float crossingZ = -235f;
            float crossingX = RiverCenterX(crossingZ);
            crossing.position = new Vector3(crossingX, RiverSurfaceHeight(crossingZ), crossingZ);
            CreateBridgeRemnants(scene, crossing, wood);
            CreateTerrainAnchor(terrain, parent, "Shallow Ford", RiverCenterX(-305f), -305f);
        }

        private static Mesh BuildRiverMesh()
        {
            const int samples = 121;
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
                for (int index = 0; index < 65; index++)
                {
                    float x = UnityEngine.Random.Range(330f, 610f);
                    float z = UnityEngine.Random.Range(-310f, 360f);
                    PlacePrefab(scene, terrain, eastRockField, forestRocks[UnityEngine.Random.Range(0, forestRocks.Length)],
                        x, z, UnityEngine.Random.Range(1.15f, 2.9f), UnityEngine.Random.Range(0f, 360f), 0.55f);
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

        private static void CreateTacticalHighGround(Scene scene, Terrain terrain, Transform parent, Material wood)
        {
            CreateObservationPlatform(scene, terrain, parent, wood, "North Ridge Outpost", -120f, 475f);
            CreateObservationPlatform(scene, terrain, parent, wood, "East Observation Height", 465f, 145f);
            CreateObservationPlatform(scene, terrain, parent, wood, "West Forest Overlook", -455f, 120f);
            CreateObservationPlatform(scene, terrain, parent, wood, "Southwest Ridge Position", -360f, -360f);
        }

        private static void CreateObservationPlatform(Scene scene, Terrain terrain, Transform parent, Material material,
            string name, float x, float z)
        {
            Transform root = NewChild(parent, name);
            root.position = new Vector3(x, TerrainY(terrain, x, z), z);
            CreatePrimitive(scene, root, "Platform", PrimitiveType.Cube, new Vector3(0f, 0.35f, 0f),
                new Vector3(5.5f, 0.55f, 5.5f), material);
            for (int index = 0; index < 4; index++)
            {
                float localX = index % 2 == 0 ? -2.2f : 2.2f;
                float localZ = index < 2 ? -2.2f : 2.2f;
                CreatePrimitive(scene, root, $"Support {index + 1:00}", PrimitiveType.Cube,
                    new Vector3(localX, 2.2f, localZ), new Vector3(0.28f, 4.2f, 0.28f), material);
            }
            CreatePrimitive(scene, root, "Lookout Rail", PrimitiveType.Cube, new Vector3(0f, 1.45f, 2.45f),
                new Vector3(5.2f, 0.25f, 0.25f), material);
        }

        private static void CreateBridgeRemnants(Scene scene, Transform parent, Material material)
        {
            CreatePrimitive(scene, parent, "West Deck Remnant", PrimitiveType.Cube,
                new Vector3(-8.2f, 0.45f, 0f), new Vector3(7.2f, 0.45f, 4.2f), material);
            CreatePrimitive(scene, parent, "East Deck Remnant", PrimitiveType.Cube,
                new Vector3(8.2f, 0.45f, 0f), new Vector3(7.2f, 0.45f, 4.2f), material);
            CreatePrimitive(scene, parent, "Broken Beam West", PrimitiveType.Cube,
                new Vector3(-3.8f, 1.1f, 1.5f), new Vector3(5.2f, 0.3f, 0.35f), material,
                Quaternion.Euler(0f, 0f, 18f));
            CreatePrimitive(scene, parent, "Broken Beam East", PrimitiveType.Cube,
                new Vector3(3.8f, 0.9f, -1.4f), new Vector3(4.7f, 0.3f, 0.35f), material,
                Quaternion.Euler(0f, 0f, -14f));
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
                "River/Broken Bridge And Ford",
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
                "TacticalHighGround/North Ridge Outpost",
                "TacticalHighGround/East Observation Height",
                "TacticalHighGround/West Forest Overlook",
                "TacticalHighGround/Southwest Ridge Position",
                "Lighting/Late Afternoon Sun"
            };
            if (environment != null)
                foreach (string path in requiredPaths)
                    if (environment.transform.Find(path) == null)
                        errors.Add($"Required hierarchy path is missing: {path}");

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
        }

        private static void ValidateTerrainSurface(Terrain terrain, List<string> errors)
        {
            TerrainData data = terrain.terrainData;
            if (data.terrainLayers.Length < 2)
            {
                errors.Add("Natural battlefield requires grass and dirt Terrain layers.");
                return;
            }

            float roadDirt = TerrainLayerWeight(terrain, -15f, -620f, 1);
            float nearbyGroundDirt = TerrainLayerWeight(terrain, 80f, -620f, 1);
            if (roadDirt < 0.7f || roadDirt < nearbyGroundDirt + 0.35f)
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

        private static void CreatePrimitive(Scene scene, Transform parent, string name, PrimitiveType type,
            Vector3 localPosition, Vector3 localScale, Material material, Quaternion? localRotation = null)
        {
            GameObject instance = GameObject.CreatePrimitive(type);
            instance.name = name;
            SceneManager.MoveGameObjectToScene(instance, scene);
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = localPosition;
            instance.transform.localRotation = localRotation ?? Quaternion.identity;
            instance.transform.localScale = localScale;
            Renderer renderer = instance.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = material;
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

        private static Material CreateWoodMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP Lit shader is unavailable.");
            Material material = new Material(shader) { name = "Natural Battlefield Wood", enableInstancing = true };
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.24f, 0.14f, 0.075f, 1f));
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.12f);
            AssetDatabase.CreateAsset(material, WoodMaterialPath);
            return material;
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
            return 19f + (Mathf.Sin(z * 0.012f + 1.4f) * 0.5f + 0.5f) * 9f;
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
                best = Mathf.Min(best, Vector2.Distance(point, start + segment * t));
            }
            return best;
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
