#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    // 只修改本輪獨立環境資產，保留原地形高度、使用者編輯與既有人車行為。
    public static class MR2FLYBattlefieldNaturalization
    {
        public const string Generated = "Assets/MR2FLY/Environment/BattlefieldNaturalization";
        const string TerrainPath = Generated + "/MilitaryLogistics_NaturalTerrain.asset";
        const string OriginalTerrain = "Assets/MR2FLY/NPC/Generated/MilitaryLogistics/MilitaryTerrain.asset";
        const string ScenePath = "Assets/MR2FLY/Scenes/BattlefieldMission.unity";
        const string Work = ".scratch/environment-naturalization/2026-10-29";

        sealed class Road
        {
            public string name;
            public Vector2[] points;
            public float core, shoulder;
            public bool convoy;
        }

        public static string ApplyRoadSurface()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("請先取得共享 Editor 操作權，並在 Edit Mode 開啟 BattlefieldMission。");
            Terrain terrain = Terrain.activeTerrain;
            if (terrain == null || Vector3.Distance(terrain.transform.position, new Vector3(-700, 0, -700)) > .01f ||
                Vector3.Distance(terrain.terrainData.size, new Vector3(1400, 180, 1400)) > .01f)
                throw new InvalidOperationException("本工具只處理目前1400公尺戰場，不猜測其他地形的座標。");

            Directory.CreateDirectory(Work);
            string stamp = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("yyyyMMdd_HHmmss");
            if (!EditorSceneManager.SaveScene(scene, Work + "/BattlefieldMission_before_roads_" + stamp + ".unity", true))
                throw new IOException("未成功保存包含既有未保存編輯的環境前副本。");

            // 原 MilitaryTerrain 與共享 V2 資料只讀；每次套用都從同一基線產生本輪副本。
            TerrainData source = AssetDatabase.LoadAssetAtPath<TerrainData>(OriginalTerrain);
            if (source == null) throw new FileNotFoundException(OriginalTerrain);
            float[,] beforeHeights = source.GetHeights(0, 0, source.heightmapResolution, source.heightmapResolution);
            List<Road> roads = ReadRoads();
            EnsureFolder(Generated);
            EnsureFolder(Generated + "/TerrainLayers");
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
            if (data == null)
            {
                data = UnityEngine.Object.Instantiate(source);
                data.name = "Battlefield Natural Ground - Height Preserved";
                AssetDatabase.CreateAsset(data, TerrainPath);
            }
            else EditorUtility.CopySerialized(source, data);

            TerrainLayer[] layers = new TerrainLayer[source.terrainLayers.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                string path = Generated + "/TerrainLayers/" + i + "_" + source.terrainLayers[i].name + ".terrainlayer";
                TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (layer == null)
                {
                    layer = UnityEngine.Object.Instantiate(source.terrainLayers[i]);
                    AssetDatabase.CreateAsset(layer, path);
                }
                else EditorUtility.CopySerialized(source.terrainLayers[i], layer);
                // 只調整本輪圖層；不覆寫原貼圖、來源材質或其他場景的顏色。
                // 使用者要求保留原草綠色地塊；草層沿用原色，不重新調色。
                if (i == 1) layer.diffuseRemapMax = new Vector4(.92f, .89f, .79f, 1);
                if (i == 2) layer.diffuseRemapMax = new Vector4(.84f, .85f, .78f, 1);
                if (i == 4) layer.diffuseRemapMax = new Vector4(.92f, .93f, .86f, 1);
                layer.smoothness = i == 2 ? .18f : .08f;
                EditorUtility.SetDirty(layer);
                layers[i] = layer;
            }
            data.terrainLayers = layers;

            // 重用既有地形的地表規則，恢復尚未被粗泥帶覆蓋前的草、林地、岩地與壕溝。
            // 不重建或削平 heightmap，也不移動道路標記、營地、橋、車隊路點。
            MethodInfo builder = typeof(MR2FLYNaturalBattlefieldSetup).GetMethod("BuildAlphamaps", BindingFlags.NonPublic | BindingFlags.Static);
            float[,,] maps = (float[,,])builder.Invoke(null, new object[] { data });
            int resolution = data.alphamapResolution;
            float[,] wear = new float[resolution, resolution];
            float[,] ruts = new float[resolution, resolution];
            float[,] median = new float[resolution, resolution];
            foreach (Road road in roads) Rasterize(road, wear, ruts, median);

            float[,,] oldMaps = source.GetAlphamaps(0, 0, resolution, resolution);
            int oldPureDirt = 0, newPureDirt = 0, affected = 0;
            float maxSumError = 0;
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    if (oldMaps[z, x, 1] > .99f) oldPureDirt++;
                    float wx = x / (float)(resolution - 1) * 1400 - 700;
                    float wz = z / (float)(resolution - 1) * 1400 - 700;
                    float meadow = Mathf.Exp(-Mathf.Pow((wx + 110) / 310, 2) - Mathf.Pow((wz + 15) / 330, 2));
                    if (maps[z, x, 3] < .35f && maps[z, x, 5] < .15f && maps[z, x, 2] < .45f)
                        maps[z, x, 0] += meadow * .38f * (1 - wear[z, x]);
                    Normalize(maps, z, x);

                    float strength = wear[z, x];
                    if (strength > .001f)
                    {
                        float water = Mathf.Lerp(7, 17, Mathf.InverseLerp(-700, 700, wz));
                        if (data.GetInterpolatedHeight(x / (float)(resolution - 1), z / (float)(resolution - 1)) > water + .45f)
                        {
                            float rut = ruts[z, x];
                            float centerGrass = median[z, x];
                            float[] target = { .10f + centerGrass * .17f, .59f - rut * .20f, .11f + rut * .35f, .08f, .04f, 0 };
                            float total = target.Sum();
                            for (int layer = 0; layer < 6; layer++)
                                maps[z, x, layer] = Mathf.Lerp(maps[z, x, layer], target[layer] / total, strength);
                        }
                    }
                    // 原草層權重至少20%的區塊完整沿用，不把既有草地重畫成泥土。
                    if (oldMaps[z, x, 0] >= .20f)
                        for (int layer = 0; layer < 6; layer++) maps[z, x, layer] = oldMaps[z, x, layer];
                    Normalize(maps, z, x);
                    float sum = 0;
                    for (int layer = 0; layer < 6; layer++) sum += maps[z, x, layer];
                    maxSumError = Mathf.Max(maxSumError, Mathf.Abs(1 - sum));
                    if (maps[z, x, 1] > .99f) newPureDirt++;
                    if (Mathf.Abs(maps[z, x, 1] - oldMaps[z, x, 1]) > .05f) affected++;
                }

            data.SetAlphamaps(0, 0, maps);
            float[,] afterHeights = data.GetHeights(0, 0, data.heightmapResolution, data.heightmapResolution);
            float maxHeightDifference = 0;
            for (int z = 0; z < data.heightmapResolution; z++)
                for (int x = 0; x < data.heightmapResolution; x++)
                    maxHeightDifference = Mathf.Max(maxHeightDifference, Mathf.Abs(beforeHeights[z, x] - afterHeights[z, x]));
            if (maxHeightDifference != 0 || data.treeInstanceCount != source.treeInstanceCount)
                throw new InvalidOperationException("地形高度或既有Terrain樹數量不同，停止套用。");

            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            AssetDatabase.SaveAssets();
            terrain.terrainData = data;
            terrain.GetComponent<TerrainCollider>().terrainData = data;
            foreach (var grass in UnityEngine.Object.FindObjectsByType<MR2FLYDynamicGrassRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (grass.AssignedTerrain == terrain) grass.RegenerateNow();
            EditorUtility.SetDirty(terrain);
            EditorUtility.SetDirty(terrain.GetComponent<TerrainCollider>());
            EditorSceneManager.MarkSceneDirty(scene);
            string report = "PASS 本輪獨立Terrain地表已產生，場景尚待目視後保存\n" +
                "高度逐點最大差=" + maxHeightDifference + "\n既有Terrain樹=" + data.treeInstanceCount +
                "\n原純泥土像素=" + oldPureDirt + "\n新純泥土像素=" + newPureDirt +
                "\nDirt變化超過.05像素=" + affected + "\n權重總和最大誤差=" + maxSumError +
                "\n路線=" + string.Join("；", roads.Select(r => r.name)) +
                "\n只改地表；既有橋／導航／NPC／車隊路點未改。\n";
            File.WriteAllText("Logs/EnvironmentNaturalization-RoadSurface.txt", report);
            File.WriteAllText(Work + "/road-bounds.json", Newtonsoft.Json.JsonConvert.SerializeObject(roads.Select(r => new
            {
                name = r.name, convoy = r.convoy, coreHalfWidth = r.core, outerHalfWidth = r.shoulder,
                minX = r.points.Min(p => p.x) - r.shoulder - 2,
                maxX = r.points.Max(p => p.x) + r.shoulder + 2,
                minZ = r.points.Min(p => p.y) - r.shoulder - 2,
                maxZ = r.points.Max(p => p.y) + r.shoulder + 2
            }), Newtonsoft.Json.Formatting.Indented));
            return report;
        }

        public static string RestoreOriginalGrassAreas()
        {
            Scene scene = SceneManager.GetActiveScene();
            Terrain terrain = Terrain.activeTerrain;
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath || terrain == null ||
                AssetDatabase.GetAssetPath(terrain.terrainData) != TerrainPath)
                throw new InvalidOperationException("請在本輪戰場的 Edit Mode 保留原草地，不處理其他Terrain。");
            TerrainData source = AssetDatabase.LoadAssetAtPath<TerrainData>(OriginalTerrain);
            TerrainData data = terrain.terrainData;
            int resolution = data.alphamapResolution;
            float[,,] before = source.GetAlphamaps(0, 0, resolution, resolution);
            float[,,] maps = data.GetAlphamaps(0, 0, resolution, resolution);
            int preserved = 0;
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                    if (before[z, x, 0] >= .20f)
                    {
                        for (int layer = 0; layer < maps.GetLength(2); layer++) maps[z, x, layer] = before[z, x, layer];
                        preserved++;
                    }
            EditorUtility.CopySerialized(source.terrainLayers[0], data.terrainLayers[0]);
            EditorUtility.SetDirty(data.terrainLayers[0]);
            data.SetAlphamaps(0, 0, maps);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            float[,,] actual = data.GetAlphamaps(0, 0, resolution, resolution);
            float maximumError = 0;
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                    if (before[z, x, 0] >= .20f)
                        for (int layer = 0; layer < maps.GetLength(2); layer++)
                            maximumError = Mathf.Max(maximumError, Mathf.Abs(actual[z, x, layer] - before[z, x, layer]));
            foreach (var grass in UnityEngine.Object.FindObjectsByType<MR2FLYDynamicGrassRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (grass.AssignedTerrain == terrain) grass.RegenerateNow();
            EditorSceneManager.MarkSceneDirty(scene);
            string report = "PASS 保留原草綠色地塊\n基準=修改前MilitaryTerrain\n原草權重至少20%的像素=" + preserved +
                "\n這些區塊六層權重最大差=" + maximumError + "\n草層顏色與貼圖沿用原設定；高度、樹與導航未改。\n";
            File.WriteAllText("Logs/EnvironmentNaturalization-GrassPreservation.txt", report);
            return report;
        }

        public static string ApplyDressing()
        {
            Scene scene = SceneManager.GetActiveScene();
            Terrain terrain = Terrain.activeTerrain;
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath || terrain == null ||
                AssetDatabase.GetAssetPath(terrain.terrainData) != TerrainPath)
                throw new InvalidOperationException("請先在已釋放的Editor套用本輪獨立地表，不能改其他場景或原Terrain。");
            Transform environment = GameObject.Find("Environment_NaturalBattlefield").transform;
            Transform previous = environment.Find("Naturalization - Forest Edges Riverbanks Camps");
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            Transform root = new GameObject("Naturalization - Forest Edges Riverbanks Camps").transform;
            root.SetParent(environment, false);
            Transform forest = Child(root, "Forest Understory Clumps");
            Transform shore = Child(root, "Riverbank Stone and Vegetation");
            Transform roadside = Child(root, "Roadside Broken Edges");
            Transform camps = Child(root, "Four Camp Peripheral Details");
            var random = new System.Random(20261029);
            List<Road> roads = ReadRoads();
            var dutyRoutes = new List<Vector2[]>();
            var actors = UnityEngine.Object.FindObjectsByType<MR2FLY.NPC.MR2FLYNpcDutyAgent>(FindObjectsSortMode.None);
            foreach (var actor in actors)
            {
                SerializedProperty points = new SerializedObject(actor).FindProperty("dutyPoints");
                dutyRoutes.Add(Enumerable.Range(0, points.arraySize).Select(i => (Transform)points.GetArrayElementAtIndex(i).objectReferenceValue)
                    .Where(t => t != null).Select(t => new Vector2(t.position.x, t.position.z)).ToArray());
            }
            string nature = "Assets/InnerverseInteractive/Ultimate Nature – Starter/Environment/";
            GameObject bush = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MR2FLY/Environment/NaturalProps/Prefabs/Bush_01.prefab");
            GameObject grass = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MR2FLY/Environment/NaturalProps/Prefabs/Grass_01.prefab");
            GameObject rock = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MR2FLY/Environment/NaturalProps/Prefabs/Rock_03.prefab");
            Vector2[] patches = { new Vector2(-490, -315), new Vector2(-525, -40), new Vector2(-430, 250),
                new Vector2(-265, 450), new Vector2(80, 520), new Vector2(530, -475), new Vector2(590, -105), new Vector2(580, 330) };
            TerrainData data = terrain.terrainData;
            TerrainData original = AssetDatabase.LoadAssetAtPath<TerrainData>(OriginalTerrain);
            var trees = new List<TreeInstance>(original.treeInstances);
            var treePositions = trees.Select(t => new Vector2(t.position.x * 1400 - 700, t.position.z * 1400 - 700)).ToList();
            int addedTrees = 0;
            for (int attempt = 0; attempt < 16000 && addedTrees < 1200; attempt++)
            {
                Vector2 patch = patches[attempt % patches.Length];
                float angle = Range(random, 0, Mathf.PI * 2), radius = Mathf.Sqrt(Range(random, 0, 1));
                Vector2 p = patch + new Vector2(Mathf.Cos(angle) * 66, Mathf.Sin(angle) * 92) * radius;
                if (!SafePoint(terrain, p, roads, dutyRoutes, true) || treePositions.Any(t => (t - p).sqrMagnitude < 9)) continue;
                trees.Add(new TreeInstance
                {
                    position = new Vector3((p.x + 700) / 1400, terrain.SampleHeight(new Vector3(p.x, 0, p.y)) / 180, (p.y + 700) / 1400),
                    prototypeIndex = addedTrees % data.treePrototypes.Length,
                    widthScale = Range(random, .72f, 1.16f), heightScale = Range(random, .80f, 1.28f),
                    rotation = Range(random, 0, Mathf.PI * 2), color = Color.white, lightmapColor = Color.white
                });
                treePositions.Add(p);
                addedTrees++;
            }
            data.treeInstances = trees.ToArray();
            int understory = 0, riverProps = 0, roadsideProps = 0, campProps = 0;
            for (int attempt = 0; attempt < 5000 && understory < 360; attempt++)
            {
                Vector2 patch = patches[attempt % patches.Length];
                Vector2 p = patch + new Vector2(Range(random, -82, 82), Range(random, -108, 108));
                if (!SafePoint(terrain, p, roads, dutyRoutes, false)) continue;
                Place(understory % 3 == 0 ? bush : grass, forest, terrain, p, Range(random, .7f, 1.7f), random, true);
                understory++;
            }
            for (int attempt = 0; attempt < 6000 && riverProps < 144; attempt++)
            {
                float z = Range(random, -635, 630), sign = random.Next(2) == 0 ? -1 : 1;
                float width = 16 + (Mathf.Sin(z * .012f + 1.4f) * .5f + .5f) * 5;
                Vector2 p = new Vector2(MR2FLY.NPC.Editor.MR2FLYMilitaryEnvironmentSetup.RiverX(z) + sign * Range(random, width * .65f, width * 1.6f), z);
                if (!SafePoint(terrain, p, roads, dutyRoutes, false) || NearBridge(p, 65)) continue;
                float y = terrain.SampleHeight(new Vector3(p.x, 0, p.y));
                float water = Mathf.Lerp(7, 17, Mathf.InverseLerp(-700, 700, z));
                if (y < water + .25f || y > water + 8) continue;
                bool stone = riverProps % 3 == 0;
                Place(stone ? rock : riverProps % 2 == 0 ? bush : grass, shore, terrain, p,
                    Range(random, stone ? .65f : .6f, stone ? 1.65f : 1.5f), random, !stone);
                riverProps++;
            }
            for (int attempt = 0; attempt < 5000 && roadsideProps < 180; attempt++)
            {
                Road road = roads[random.Next(roads.Count)];
                int segment = random.Next(1, road.points.Length);
                Vector2 direction = (road.points[segment] - road.points[segment - 1]).normalized;
                if (direction.sqrMagnitude < .1f) continue;
                Vector2 side = new Vector2(-direction.y, direction.x) * (random.Next(2) == 0 ? -1 : 1);
                Vector2 p = Vector2.Lerp(road.points[segment - 1], road.points[segment], Range(random, 0, 1)) +
                    side * Range(random, road.shoulder + .8f, road.shoulder + 6.5f);
                if (!SafePoint(terrain, p, roads, dutyRoutes, false) || NearBridge(p, 45)) continue;
                Place(roadsideProps % 4 == 0 ? bush : grass, roadside, terrain, p, Range(random, .45f, 1.15f), random, true);
                roadsideProps++;
            }
            string[] models = { "barrel", "barrel-open", "chest", "bedroll-packed", "resource-planks" };
            for (int camp = 0; camp < 4; camp++)
            {
                Transform group = Child(camps, "Camp " + camp + " - Peripheral Supplies");
                Vector3 center = MR2FLY.NPC.Editor.MR2FLYCampExpansionSetup.Camps[camp];
                int placed = 0;
                for (int attempt = 0; attempt < 700 && placed < 12; attempt++)
                {
                    float angle = Range(random, 0, Mathf.PI * 2), radius = Range(random, 28, 68);
                    Vector2 p = new Vector2(center.x + Mathf.Cos(angle) * radius, center.z + Mathf.Sin(angle) * radius);
                    if (!SafePoint(terrain, p, roads, dutyRoutes, false)) continue;
                    float nx = (p.x + 700) / 1400, nz = (p.y + 700) / 1400;
                    if (data.GetSteepness(nx, nz) > 11) continue;
                    GameObject model = MR2FLYBattlefieldStructures.GetOrCreateKenneyPrefab("KenneySurvival", models[placed % models.Length], Generated);
                    Place(model, group, terrain, p, Range(random, .85f, 1.65f), random, false);
                    placed++; campProps++;
                }
            }
            // 沿用既有動態河水，只在獨立材質降低螢光青色與整條白色泡沫的反差。
            const string sourceWater = "Assets/MR2FLY/Environment/NaturalBattlefieldV2/QuestDev_NaturalBattlefield_Water.mat";
            string waterPath = Generated + "/NaturalRiverWater.mat";
            Material waterMaterial = AssetDatabase.LoadAssetAtPath<Material>(waterPath);
            if (waterMaterial == null)
            {
                waterMaterial = new Material(AssetDatabase.LoadAssetAtPath<Material>(sourceWater));
                AssetDatabase.CreateAsset(waterMaterial, waterPath);
            }
            waterMaterial.SetColor("_ShallowColor", new Color(.16f, .32f, .30f, .80f));
            waterMaterial.SetColor("_DeepColor", new Color(.035f, .14f, .18f, .91f));
            waterMaterial.SetColor("_FoamColor", new Color(.72f, .80f, .73f, .73f));
            waterMaterial.SetFloat("_FoamStrength", .32f);
            waterMaterial.SetFloat("_FoamDistance", .55f);
            waterMaterial.SetFloat("_Smoothness", .76f);
            waterMaterial.SetFloat("_WaveHeight", .11f);
            waterMaterial.SetFloat("_FlowSpeed", .62f);
            EditorUtility.SetDirty(waterMaterial);
            foreach (Renderer renderer in environment.Find("River").GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null && materials[i].shader.name == "MR2FLY/URP/River Water")
                    { materials[i] = waterMaterial; changed = true; }
                if (changed) { renderer.sharedMaterials = materials; EditorUtility.SetDirty(renderer); }
            }
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);
            terrain.Flush();
            Physics.SyncTransforms();
            // 新樹與營地硬物件必須反映到導航；只保存到本輪資料夾，不覆寫原導航資產。
            EnsureFolder(Generated + "/Navigation");
            int surfaces = 0;
            foreach (var surface in UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None).Where(s => s.isActiveAndEnabled))
            {
                surface.BuildNavMesh();
                string path = Generated + "/Navigation/" + surfaces + "_Agent" + surface.agentTypeID + ".asset";
                MR2FLY.NPC.Editor.MR2FLYBattlefieldVehicleSetup.SaveNavMesh(surface, path);
                EditorUtility.SetDirty(surface);
                surfaces++;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            string report = "環境裝飾已產生，待導航回歸與目視驗證\n原Terrain樹=" + original.treeInstanceCount +
                "\n新增群落樹=" + addedTrees + "\n林下植被=" + understory + "\n河岸物件=" + riverProps +
                "\n路肩草叢=" + roadsideProps + "\n四營地周邊物件=" + campProps + "\n重烘焙導航Surface=" + surfaces +
                "\n不移動營地、橋、NPC身份、車隊路點；低矮草叢無硬碰撞，碎石與營地物件按實體碰撞烘焙。\n";
            File.WriteAllText("Logs/EnvironmentNaturalization-Dressing.txt", report);
            return report;
        }

        public static string ValidateNavigation()
        {
            if (SceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("只驗證 BattlefieldMission。");
            var rows = new List<string>();
            var actors = UnityEngine.Object.FindObjectsByType<MR2FLY.NPC.MR2FLYNpcDutyAgent>(FindObjectsSortMode.None)
                .Where(a => a.NpcId != "designated-target").ToArray();
            if (actors.Length != 48 || actors.Select(a => a.NpcId).Distinct().Count() != 48)
                throw new InvalidOperationException("48名固定NPC身份數量不符。");
            rows.Add("PASS 48名固定NPC身份保留");
            int segments = 0;
            foreach (var actor in actors)
            {
                SerializedProperty points = new SerializedObject(actor).FindProperty("dutyPoints");
                Transform[] route = Enumerable.Range(0, points.arraySize).Select(i =>
                    (Transform)points.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                segments += CheckRoute(actor.name, actor.GetComponent<NavMeshAgent>().agentTypeID, route);
            }
            var cars = UnityEngine.Object.FindObjectsByType<MR2FLY.NPC.MR2FLYVehiclePatrol>(FindObjectsSortMode.None);
            if (cars.Length != 8) throw new InvalidOperationException("行駛車輛不是8台。");
            foreach (var car in cars)
            {
                SerializedProperty points = new SerializedObject(car).FindProperty("route");
                Transform[] route = Enumerable.Range(0, points.arraySize).Select(i =>
                    (Transform)points.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
                segments += CheckRoute(car.name, car.GetComponent<NavMeshAgent>().agentTypeID, route);
            }
            rows.Add("PASS 8台車與48人完整路點連通，路段數=" + segments);
            var bridges = UnityEngine.Object.FindObjectsByType<MR2FLY.NPC.MR2FLYBridgeTraffic>(FindObjectsSortMode.None);
            if (bridges.Length != 2) throw new InvalidOperationException("南北短橋數量不同。");
            foreach (var bridge in bridges)
            {
                BoxCollider deck = bridge.transform.Find("Continuous timber deck collider").GetComponent<BoxCollider>();
                if (Mathf.Abs(deck.size.x - 36) > .001f || Mathf.Abs(deck.size.z - 8.7f) > .001f)
                    throw new InvalidOperationException("橋面尺寸不同：" + bridge.name);
                rows.Add("PASS 橋面36×8.7m保留：" + bridge.name);
            }
            TerrainData current = Terrain.activeTerrain.terrainData;
            TerrainData original = AssetDatabase.LoadAssetAtPath<TerrainData>(OriginalTerrain);
            bool corrected=AssetDatabase.GetAssetPath(current)==MR2FLYBattlefieldGroundCorrection.TerrainPath;
            var originalTrees=original.treeInstances;var currentTrees=current.treeInstances;
            bool treesPreserved=currentTrees.Length>=originalTrees.Length;
            for(int i=0;i<originalTrees.Length && treesPreserved;i++)
            {
                var expected=originalTrees[i];
                if(corrected)
                {
                    float delta=current.GetInterpolatedHeight(expected.position.x,expected.position.z)-original.GetInterpolatedHeight(expected.position.x,expected.position.z);
                    if(Mathf.Abs(delta)>=.02f){var p=expected.position;p.y+=delta/current.size.y;expected.position=p;}
                }
                treesPreserved=expected.Equals(currentTrees[i]);
            }
            if ((!corrected && AssetDatabase.GetAssetPath(current) != TerrainPath && AssetDatabase.GetAssetPath(current) != MR2FLYBattlefieldWarDamage.WarTerrain) || !treesPreserved)
                throw new InvalidOperationException("獨立地形或原有Terrain樹資料不同。");
            rows.Add("PASS 原有6000棵樹保留；"+(corrected?"只允許因局部地形修正貼地更新Y，XZ與其他屬性不變；":"逐筆完全一致；")+"新增=" + (current.treeInstanceCount - original.treeInstanceCount));
            string report = string.Join("\n", rows) + "\nPASS 編輯期導航驗證；仍需實際車隊往返、過橋、停讓與聊天回歸。\n";
            File.WriteAllText("Logs/EnvironmentNaturalization-Navigation.txt", report);
            return report;
        }

        static int CheckRoute(string name, int type, Transform[] route)
        {
            if (route.Length == 0 || route.Any(t => t == null)) throw new InvalidOperationException("路點缺漏：" + name);
            var filter = new NavMeshQueryFilter { agentTypeID = type, areaMask = NavMesh.AllAreas };
            for (int i = 0; i < route.Length; i++)
            {
                if (!NavMesh.SamplePosition(route[i].position, out var start, 3, filter) ||
                    !NavMesh.SamplePosition(route[(i + 1) % route.Length].position, out var end, 3, filter))
                    throw new InvalidOperationException("路點沒有對應導航：" + name + "/" + i);
                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(start.position, end.position, filter, path) || path.status != NavMeshPathStatus.PathComplete)
                    throw new InvalidOperationException("路段不連通：" + name + "/" + i);
            }
            return route.Length;
        }

        static bool SafePoint(Terrain terrain, Vector2 p, List<Road> roads, List<Vector2[]> duties, bool tree)
        {
            if (Mathf.Abs(p.x) > 655 || Mathf.Abs(p.y) > 655 || NearBridge(p, tree ? 75 : 28)) return false;
            float nx = (p.x + 700) / 1400, nz = (p.y + 700) / 1400;
            if (terrain.terrainData.GetSteepness(nx, nz) > (tree ? 28 : 30)) return false;
            float water = Mathf.Lerp(7, 17, Mathf.InverseLerp(-700, 700, p.y));
            Vector3 position = new Vector3(p.x, terrain.SampleHeight(new Vector3(p.x, 0, p.y)), p.y);
            if (position.y < water + .25f) return false;
            foreach (Road road in roads)
                if (Distance(p, road.points) < road.shoulder + (tree ? 4 : .45f)) return false;
            if (tree && MR2FLY.NPC.Editor.MR2FLYCampExpansionSetup.Camps.Any(c => Vector2.Distance(p, new Vector2(c.x, c.z)) < 82)) return false;
            foreach (Vector2[] duty in duties)
                if (duty.Length > 0 && Distance(p, duty) < (tree ? 7 : 3.5f)) return false;
            foreach (Collider collider in Physics.OverlapSphere(position + Vector3.up * 1.4f, tree ? 2.5f : 1.1f, ~0, QueryTriggerInteraction.Ignore))
                if (!(collider is TerrainCollider)) return false;
            return true;
        }

        static bool NearBridge(Vector2 p, float radius) => new[] { -305f, 350f }.Any(z =>
            Vector2.Distance(p, new Vector2(MR2FLY.NPC.Editor.MR2FLYMilitaryEnvironmentSetup.RiverX(z), z)) < radius);
        static float Distance(Vector2 p, Vector2[] points)
        {
            float distance = Vector2.Distance(p, points[0]);
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 segment = points[i] - points[i - 1];
                if (segment.sqrMagnitude < .001f) continue;
                distance = Mathf.Min(distance, Vector2.Distance(p, points[i - 1] + segment * Mathf.Clamp01(Vector2.Dot(p - points[i - 1], segment) / segment.sqrMagnitude)));
            }
            return distance;
        }
        static float Range(System.Random random, float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
        static Transform Child(Transform parent, string name)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }
        static void Place(GameObject source, Transform parent, Terrain terrain, Vector2 p, float size, System.Random random, bool soft)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(source);
            go.transform.SetParent(parent, false);
            go.name = source.name + " Natural Detail " + parent.childCount;
            go.transform.rotation = Quaternion.Euler(0, Range(random, 0, 360), 0);
            Bounds bounds = MR2FLY.NPC.Editor.MR2FLYMilitaryFleetSetup.BoundsOf(go);
            go.transform.localScale *= size / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            bounds = MR2FLY.NPC.Editor.MR2FLYMilitaryFleetSetup.BoundsOf(go);
            go.transform.position += new Vector3(p.x - bounds.center.x, terrain.SampleHeight(new Vector3(p.x, 0, p.y)) - bounds.min.y - (soft ? .035f : .015f), p.y - bounds.center.z);
            if (soft)
                foreach (Collider collider in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
            else if (go.GetComponentsInChildren<Collider>(true).Length == 0)
            {
                bounds = MR2FLY.NPC.Editor.MR2FLYMilitaryFleetSetup.BoundsOf(go);
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(bounds.center);
                box.size = Vector3.Scale(bounds.size, new Vector3(1 / go.transform.lossyScale.x, 1 / go.transform.lossyScale.y, 1 / go.transform.lossyScale.z));
            }
            if (!soft)
            {
                NavMeshModifier modifier = go.AddComponent<NavMeshModifier>();
                modifier.overrideArea = true;
                modifier.area = 1;
            }
        }

        static List<Road> ReadRoads()
        {
            var result = new List<Road>();
            Transform group = GameObject.Find("Environment_NaturalBattlefield").transform.Find("Roads");
            foreach (Transform route in group)
            {
                Vector2[] points = route.Cast<Transform>().Select(p => new Vector2(p.position.x, p.position.z)).ToArray();
                if (points.Length < 2) continue;
                bool main = route.name.StartsWith("Main Road");
                result.Add(new Road { name = route.name, points = RoundCorners(points), core = main ? 3.1f : 1.9f, shoulder = main ? 5.8f : 3.9f });
            }
            int index = 0;
            foreach (Vector2[] plan in MR2FLY.NPC.Editor.MR2FLYMilitaryEnvironmentSetup.RoadPlans)
                result.Add(new Road { name = "Convoy corridor " + (++index), points = RoundCorners(plan), core = 4.2f, shoulder = 9.4f, convoy = true });
            return result;
        }

        static Vector2[] RoundCorners(Vector2[] points)
        {
            var rounded = new List<Vector2> { points[0] };
            for (int i = 1; i < points.Length - 1; i++)
            {
                Vector2 a = points[i - 1], b = points[i], c = points[i + 1];
                bool bridge = new[] { -305f, 350f }.Any(z => Mathf.Abs(b.y - z) < 18 &&
                    Mathf.Abs(b.x - MR2FLY.NPC.Editor.MR2FLYMilitaryEnvironmentSetup.RiverX(z)) < 80);
                float cut = bridge ? 0 : Mathf.Min(6f, Vector2.Distance(a, b) * .18f, Vector2.Distance(b, c) * .18f);
                Vector2 enter = b - (b - a).normalized * cut, exit = b + (c - b).normalized * cut;
                for (int step = 0; step <= 6; step++)
                {
                    float t = step / 6f;
                    rounded.Add((1 - t) * (1 - t) * enter + 2 * (1 - t) * t * b + t * t * exit);
                }
            }
            rounded.Add(points[points.Length - 1]);
            return rounded.ToArray();
        }

        static void Rasterize(Road road, float[,] wear, float[,] ruts, float[,] median)
        {
            int size = wear.GetLength(0);
            float pixel = 1400f / (size - 1);
            float radius = road.shoulder * 1.18f + 1;
            for (int segment = 1; segment < road.points.Length; segment++)
            {
                Vector2 a = road.points[segment - 1], b = road.points[segment], vector = b - a;
                if (vector.sqrMagnitude < .001f) continue;
                Vector2 side = new Vector2(-vector.y, vector.x).normalized;
                int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, b.x) - radius + 700) / pixel), 0, size - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.x, b.x) + radius + 700) / pixel), 0, size - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.y, b.y) - radius + 700) / pixel), 0, size - 1);
                int z1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(a.y, b.y) + radius + 700) / pixel), 0, size - 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Vector2 p = new Vector2(x * pixel - 700, z * pixel - 700);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, vector) / vector.sqrMagnitude);
                        Vector2 offset = p - (a + vector * t);
                        float distance = offset.magnitude;
                        if (distance > radius) continue;
                        float noise = Mathf.PerlinNoise((p.x + 836) * .065f, (p.y - 413) * .065f);
                        float width = Mathf.Lerp(.86f, 1.15f, noise);
                        float edge = 1 - Smooth(road.core * width, road.shoulder * width, distance);
                        edge *= Mathf.Lerp(.78f, .98f, noise);
                        float across = Mathf.Abs(Vector2.Dot(offset, side));
                        float rut = 1 - Smooth(.28f, .88f, Mathf.Abs(across - (road.convoy ? 2.1f : 1.25f)));
                        if (road.convoy) rut = Mathf.Max(rut, 1 - Smooth(.28f, .88f, Mathf.Abs(across - 6.8f)));
                        rut *= edge * Mathf.Lerp(.45f, 1, noise);
                        wear[z, x] = Mathf.Max(wear[z, x], edge);
                        ruts[z, x] = Mathf.Max(ruts[z, x], rut);
                        median[z, x] = Mathf.Max(median[z, x], (1 - Smooth(.25f, 1.15f, across)) * edge * noise);
                    }
            }
        }

        static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));
        static void Normalize(float[,,] maps, int z, int x)
        {
            float total = 0;
            for (int i = 0; i < 6; i++) total += maps[z, x, i];
            for (int i = 0; i < 6; i++) maps[z, x, i] /= total;
        }
        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
#endif
