#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MR2FLY.Gameplay.Editor
{
    /// <summary>
    /// 地圖外圍遠景：在主地形（受保護、不修改高度與塗層）四周接 8 塊鄰接 Terrain，
    /// 使用同一個地形材質、同一組塗層與同兩種雲杉，地面材質與樹林和主地形一致。
    /// 接縫列直接複製主地形邊緣高度；往外漸變成起伏山丘與山脈，讓玩家看不到地圖外的空白。
    /// 河流從北、南兩端的峽谷穿出：峽谷底保持原高度，河面網格延伸到霧裡。
    /// 外圍只供觀看與擋住飛行，不放 NPC、不參與導航；遠處交給霧與天空盒接上。
    /// </summary>
    public static partial class MR2FLYOuterLandscapeSetup
    {
        const string Folder = "Assets/MR2FLY/Environment/OuterLandscape";
        public const string ObjectName = "Outer Landscape - Scenery Only";
        const string Report = "Logs/OuterLandscape-Setup.txt";
        const int HeightRes = 1025;          // 主地形 2049：外圍每格對齊主地形每 2 格
        const int AlphaRes = 512;
        const float TileHeight = 600f;
        const float RiverExitLength = 1150f;

        static Terrain terrain;
        static TerrainData data;
        static Vector3 origin;
        static float side;
        static float[] perimeter;     // 沿邊界每 2m 的高度
        static double[] prefix;
        static float[] treeDensity;   // 沿邊界每 2m：主地形邊緣 80m 內每平方公尺的樹數（平滑後）
        static float[,,] alpha;
        static Color outerAverage;

        // 遠方霧氣：線性霧在無人機攝影機遠裁切面（1000m）前完全遮蔽，天空盒下半球改成霧色，
        // 遠處地形淡入霧中後直接接到同色的天際，不會露出空白。MR2FLYBattlefieldAtmosphereSetup 也使用這組數值。
        public const float FogStart = 220f, FogEnd = 960f;
        public static readonly Color FogColor = new Color(0.62f, 0.67f, 0.70f);

        [MenuItem("MR2FLY/Environment/Build Outer Landscape (地圖外圍遠景)")]
        public static void BuildMenu() => Debug.Log(Build());

        [MenuItem("MR2FLY/Environment/Apply Distance Haze (遠方霧氣)")]
        public static void ApplyHazeMenu() => Debug.Log(ApplyHaze());

        public static string ApplyHaze()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
            RenderSettings.fogColor = FogColor;
            var sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty("_GroundColor")) { sky.SetColor("_GroundColor", FogColor); EditorUtility.SetDirty(sky); }
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            return $"線性霧 {FogStart}～{FogEnd}m，霧色＝天空盒地面色 {FogColor}";
        }

        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請在 Edit Mode 執行。");
            Prepare();
            Directory.CreateDirectory(Folder);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var parentEnv = GameObject.Find("Environment_NaturalBattlefield")?.transform;
            var old = parentEnv != null ? parentEnv.Find(ObjectName) : GameObject.Find(ObjectName)?.transform;
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject(ObjectName).transform;
            if (parentEnv != null) root.SetParent(parentEnv, false);

            var report = new StringBuilder($"{DateTime.Now} 地圖外圍遠景（8 塊鄰接 Terrain，各 {side}m、高度解析 {HeightRes}、塗層解析 {AlphaRes}）\n" +
                $"主地形外圈 200m 平均塗層：草 {outerAverage.r:P0}、岩 {outerAverage.g:P0}、林地 {outerAverage.b:P0}、泥土 {outerAverage.a:P0}\n" +
                $"峽谷口 {gorges.Count} 處：{string.Join("、", gorges.Select(g => { var p = g.Point(0); return $"({p.x:F0},{p.y:F0}) 谷底 {g.Water(0) - 1.2f:F1}m 半寬 {g.Half(0):F0}m 河流盡頭流向偏 {Mathf.Atan((g.Center(g.uEnd) - g.Center(g.uEnd - 10)) / 10f) * Mathf.Rad2Deg:F0}°"; }))}\n");
            var layers = BuildLayers(report);
            BuildRiverExits(root, report);   // 先建河流出口：河岸塗層要用到河道位置
            var tiles = new Dictionary<Vector2Int, Terrain> { [Vector2Int.zero] = terrain };
            int totalTrees = 0;
            for (int iz = -1; iz <= 1; iz++)
                for (int ix = -1; ix <= 1; ix++)
                {
                    if (ix == 0 && iz == 0) continue;
                    var tile = BuildTile(ix, iz, root, layers, out int trees);
                    tiles[new Vector2Int(ix, iz)] = tile;
                    totalTrees += trees;
                    report.AppendLine($"  地塊 ({ix:+0;-0;0},{iz:+0;-0;0})：樹 {trees} 棵");
                }
            // 地表塗層：主地形與外圍套用同一套規則（樹冠下林地、陡坡岩石、草地變化），刻意畫的道路／河岸泥／焦土保留
            BuildCanopy(tiles.Values);
            BuildRiverDistance();
            report.Append(RepaintMain(layers));
            foreach (var pair in tiles) if (pair.Key != Vector2Int.zero) PaintTile(pair.Value);
            // 接縫裙邊已停用：與主地形相接的地塊改用相同高度解析後接縫一對一，裙邊反而會在遠處露出黑邊
            foreach (var pair in tiles)
            {
                // 只連同解析度的鄰居（角落 1025 與邊塊 2049 不能互連，Unity 會一直警告並自動斷開）；角落接縫在霧中，看不出差異
                Terrain Get(int dx, int dz) => tiles.TryGetValue(pair.Key + new Vector2Int(dx, dz), out var t) && t.terrainData.heightmapResolution == pair.Value.terrainData.heightmapResolution ? t : null;
                bool corner = pair.Key.x != 0 && pair.Key.y != 0;
                pair.Value.allowAutoConnect = !corner;   // 主地形與四塊邊塊同解析度：執行時自動互連
                if (corner) pair.Value.groupingID = terrain.groupingID + 9001;
                pair.Value.SetNeighbors(Get(-1, 0), Get(0, 1), Get(1, 0), Get(0, -1));
            }
            report.AppendLine($"外圍樹木共 {totalTrees} 棵（同兩種雲杉，GPU instancing＋遠處看板）。");
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report, report.ToString());
            return report.ToString();
        }

        static void Prepare()
        {
            terrain = GameObject.Find("Terrain_Main")?.GetComponent<Terrain>() ?? Terrain.activeTerrain;
            data = terrain.terrainData; origin = terrain.transform.position; side = data.size.x;
            if (Mathf.Abs(data.size.x - data.size.z) > .1f || data.heightmapResolution != HeightRes * 2 - 1)
                throw new InvalidOperationException("主地形必須是正方形且高度解析為 2049。");
            alpha = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            SamplePerimeter();
            FindGorges();
            SampleTreeDensity();
            outerAverage = OuterBandAverage(200f);
        }

        // ───────── 地塊 ─────────

        static Terrain BuildTile(int ix, int iz, Transform root, TerrainLayer[] layers, out int treeCount)
        {
            string name = $"OuterTerrain_{(ix < 0 ? "W" : ix > 0 ? "E" : "")}{(iz < 0 ? "S" : iz > 0 ? "N" : "")}";
            string path = $"{Folder}/{name}.asset";
            var tileData = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if (tileData == null) { tileData = new TerrainData(); AssetDatabase.CreateAsset(tileData, path); }
            // 與主地形相接的四塊用與主地形相同的 2049，接縫頂點一對一，不會露縫；四個角落只接外圍，用 1025
            int res = (ix == 0 || iz == 0) ? data.heightmapResolution : HeightRes;
            tileData.heightmapResolution = res;
            tileData.alphamapResolution = (ix == 0 || iz == 0) ? data.alphamapResolution : AlphaRes;   // 與主地形相接的四塊用相同塗層密度，接縫兩側貼圖細緻度一致
            tileData.baseMapResolution = 512;
            tileData.SetDetailResolution(32, 16);
            tileData.size = new Vector3(side, TileHeight, side);
            tileData.terrainLayers = layers;
            tileData.treePrototypes = data.treePrototypes;
            var tileOrigin = origin + new Vector3(ix * side, 0, iz * side);
            float step = side / (res - 1);

            // 高度：與主地形相接的那條邊直接用主地形頂點，其餘用外圍高度函數
            var heights = new float[res, res];
            for (int i = 0; i < res; i++)
                for (int j = 0; j < res; j++)
                {
                    float x = tileOrigin.x + j * step, z = tileOrigin.z + i * step;
                    float h = SharedEdgeHeight(x, z, out bool shared) ;
                    if (!shared) h = Evaluate(x, z).height;
                    heights[i, j] = Mathf.Clamp01((h - tileOrigin.y) / TileHeight);
                }
            tileData.SetHeights(0, 0, heights);

            treeCount = PlantTrees(tileData, tileOrigin, ix * 1000 + iz);
            EditorUtility.SetDirty(tileData);

            var go = Terrain.CreateTerrainGameObject(tileData);
            go.name = $"Outer Terrain ({ix:+0;-0;0},{iz:+0;-0;0})";
            go.transform.SetParent(root, false);
            go.transform.position = tileOrigin;
            go.layer = terrain.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(terrain.gameObject));
            var t = go.GetComponent<Terrain>();
            t.materialTemplate = terrain.materialTemplate;
            t.drawInstanced = true;
            t.groupingID = terrain.groupingID;
            t.allowAutoConnect = true;
            t.heightmapPixelError = terrain.heightmapPixelError;   // 與主地形相同，接縫兩側細節層級一致
            t.basemapDistance = terrain.basemapDistance;   // 與主地形同距離切換遠景合成貼圖，顏色才一致
            t.treeDistance = 1000;
            t.treeBillboardDistance = 220;
            t.treeCrossFadeLength = 40;
            t.treeMaximumFullLODCount = 60;
            t.detailObjectDistance = 0;
            t.drawTreesAndFoliage = true;
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return t;
        }

        /// <summary>與主地形共用的邊：回傳主地形同一頂點的高度。</summary>
        static float SharedEdgeHeight(float x, float z, out bool shared)
        {
            const float eps = .01f;
            float minX = origin.x, maxX = origin.x + side, minZ = origin.z, maxZ = origin.z + side;
            bool onX = (Mathf.Abs(x - minX) < eps || Mathf.Abs(x - maxX) < eps) && z >= minZ - eps && z <= maxZ + eps;
            bool onZ = (Mathf.Abs(z - minZ) < eps || Mathf.Abs(z - maxZ) < eps) && x >= minX - eps && x <= maxX + eps;
            shared = onX || onZ;
            if (!shared) return 0;
            int res = data.heightmapResolution;
            int hx = Mathf.Clamp(Mathf.RoundToInt((x - minX) / side * (res - 1)), 0, res - 1);
            int hz = Mathf.Clamp(Mathf.RoundToInt((z - minZ) / side * (res - 1)), 0, res - 1);
            return data.GetHeight(hx, hz) + origin.y;
        }

        // ───────── 樹木 ─────────

        static void SampleTreeDensity()
        {
            int n = perimeter.Length;
            var counts = new float[n];
            var isTree = data.treePrototypes.Select(p => (p.prefab != null ? p.prefab.name : "").Contains("Spruce")).ToArray();   // 只算雲杉（樹木層也有灌木、草、花）
            foreach (var tree in data.treeInstances)
            {
                if (tree.prototypeIndex >= isTree.Length || !isTree[tree.prototypeIndex]) continue;
                var p = new Vector2(origin.x + tree.position.x * side, origin.z + tree.position.z * side);
                float inside = Mathf.Min(p.x - origin.x, origin.x + side - p.x, p.y - origin.z, origin.z + side - p.y);
                if (inside > 80f) continue;
                var e = new Vector2(Mathf.Clamp(p.x, origin.x, origin.x + side), Mathf.Clamp(p.y, origin.z, origin.z + side));
                if (inside == p.x - origin.x) e.x = origin.x; else if (inside == origin.x + side - p.x) e.x = origin.x + side;
                else if (inside == p.y - origin.z) e.y = origin.z; else e.y = origin.z + side;
                counts[((Mathf.RoundToInt(PerimeterParam(e) / 2f)) % n + n) % n]++;
            }
            // 每 2m 一格 → 以 ±40m 視窗平滑，換算成每平方公尺（80m 深）
            treeDensity = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0; for (int k = -20; k <= 20; k++) sum += counts[((i + k) % n + n) % n];
                treeDensity[i] = sum / (82f * 80f);
            }
        }

        static int PlantTrees(TerrainData tileData, Vector3 tileOrigin, int seed)
        {
            var random = new System.Random(7919 + seed);
            var trees = new List<TreeInstance>();
            // 主地形樹木層同時有雲杉、灌木、草、花；外圍只種雲杉
            var spruce = Enumerable.Range(0, tileData.treePrototypes.Length).Where(i => (tileData.treePrototypes[i].prefab?.name ?? "").Contains("Spruce")).ToArray();
            if (spruce.Length == 0) spruce = Enumerable.Range(0, tileData.treePrototypes.Length).ToArray();
            const float cell = 9f;
            int cells = Mathf.FloorToInt(side / cell);
            for (int a = 0; a < cells; a++)
                for (int b = 0; b < cells; b++)
                {
                    float x = tileOrigin.x + (a + (float)random.NextDouble()) * cell, z = tileOrigin.z + (b + (float)random.NextDouble()) * cell;
                    var s = Evaluate(x, z);
                    if (s.distance < 3f || s.valley > .3f) continue;
                    float u = (x - tileOrigin.x) / side, v = (z - tileOrigin.z) / side;
                    if (tileData.GetInterpolatedNormal(u, v).y < .8f) continue;
                    float edge = treeDensity[((Mathf.RoundToInt(PerimeterParam(s.edge) / 2f)) % treeDensity.Length + treeDensity.Length) % treeDensity.Length];
                    // 邊界附近延續主地形同一段邊緣的樹林密度；往外以林地塗層表示成片樹林，霧裡逐漸稀疏
                    float nearEdge = edge * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(40f, 260f, s.distance));
                    float forest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.46f, .62f, Fbm(x / 320f + 51, z / 320f + 13, 3)))
                                   * .0045f * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(500f, 950f, s.distance));
                    float chance = Mathf.Clamp((nearEdge + forest) * cell * cell, 0, .9f);
                    if (random.NextDouble() > chance) continue;
                    float scale = Mathf.Lerp(.71f, 1.55f, (float)random.NextDouble());
                    trees.Add(new TreeInstance
                    {
                        position = new Vector3(u, 0, v), prototypeIndex = spruce[random.Next(0, spruce.Length)],
                        heightScale = scale, widthScale = scale * Mathf.Lerp(.9f, 1.1f, (float)random.NextDouble()),
                        rotation = (float)random.NextDouble() * Mathf.PI * 2, color = Color.white, lightmapColor = Color.white
                    });
                }
            tileData.SetTreeInstances(trees.ToArray(), true);
            return trees.Count;
        }

        // ───────── 高度函數 ─────────

        static float TerrainHeight(float x, float z) => terrain.SampleHeight(new Vector3(x, 0, z)) + origin.y;

        static void SamplePerimeter()
        {
            int n = Mathf.CeilToInt(side * 4 / 2f);
            perimeter = new float[n];
            prefix = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                var p = PerimeterPoint(i * 2f);
                perimeter[i] = TerrainHeight(p.x, p.y);
                prefix[i + 1] = prefix[i] + perimeter[i];
            }
        }

        /// <summary>沿邊界的弧長 s（南邊由西往東、東邊由南往北、北邊由東往西、西邊由北往南）對應的世界 xz，往內縮 0.5m 取樣。</summary>
        static Vector2 PerimeterPoint(float s)
        {
            float inset = .5f;
            s = Mathf.Repeat(s, side * 4);
            float minX = origin.x + inset, maxX = origin.x + side - inset, minZ = origin.z + inset, maxZ = origin.z + side - inset;
            if (s < side) return new Vector2(Mathf.Lerp(minX, maxX, s / side), minZ);
            if (s < side * 2) return new Vector2(maxX, Mathf.Lerp(minZ, maxZ, (s - side) / side));
            if (s < side * 3) return new Vector2(Mathf.Lerp(maxX, minX, (s - side * 2) / side), maxZ);
            return new Vector2(minX, Mathf.Lerp(maxZ, minZ, (s - side * 3) / side));
        }

        static float PerimeterParam(Vector2 e)
        {
            float u = e.x - origin.x, v = e.y - origin.z;
            if (v <= .01f) return u;
            if (u >= side - .01f) return side + v;
            if (v >= side - .01f) return side * 2 + (side - u);
            return side * 3 + (side - v);
        }

        static float PerimeterAverage(float s, float window)
        {
            int n = perimeter.Length;
            int a = Mathf.FloorToInt((s - window) / 2f), b = Mathf.CeilToInt((s + window) / 2f);
            double sum = 0; int count = b - a + 1;
            for (int k = a; k <= b;)
            {
                int i = ((k % n) + n) % n;
                int run = Mathf.Min(b - k + 1, n - i);
                sum += prefix[i + run] - prefix[i];
                k += run;
            }
            return (float)(sum / count);
        }

        static float Fbm(float x, float z, int octaves = 4)
        {
            float sum = 0, amp = .5f, freq = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Mathf.PerlinNoise(x * freq + 37.1f * i, z * freq - 91.7f * i);
                norm += amp; amp *= .5f; freq *= 2.03f;
            }
            return sum / norm;
        }

        struct Sample { public float height, valley, distance; public Vector2 edge; }

        /// <summary>外圍任一點（主地形以外）的高度與峽谷程度。</summary>
        static Sample Evaluate(float x, float z)
        {
            float minX = origin.x, maxX = origin.x + side, minZ = origin.z, maxZ = origin.z + side;
            var e = new Vector2(Mathf.Clamp(x, minX, maxX), Mathf.Clamp(z, minZ, maxZ));
            float d = Vector2.Distance(e, new Vector2(x, z));
            float s = PerimeterParam(e);
            float he = PerimeterAverage(s, 1.5f);
            // 河谷附近：邊緣剖面沿河谷方向（而非垂直邊界）延伸，主地形的峽谷凹槽才會跟著斜出去的河谷走，不會在旁邊多出一條直溝
            foreach (var g in gorges)
            {
                if (!g.Query(x, z, out float gu, out float gperp, out float glat) || gu <= 0 || gperp > 260f) continue;
                var edgePoint = g.mouth + g.tangent * (g.Center(0) + glat);
                float heDiag = PerimeterAverage(PerimeterParam(new Vector2(Mathf.Clamp(edgePoint.x, minX, maxX), Mathf.Clamp(edgePoint.y, minZ, maxZ))), 1.5f);
                he = Mathf.Lerp(he, heDiag, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(150f, 260f, gperp)));
            }
            float baseHeight = Mathf.Lerp(he, PerimeterAverage(s, 20f + d * .45f), Mathf.SmoothStep(0, 1, d / 350f));
            float mountain = (120f + 170f * Fbm(x / 900f, z / 900f, 3)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(150f, 820f, d));   // 邊界外 150m 內先延續原地勢，接縫處不會突然轉成上坡
            float detail = 22f * (Fbm(x / 170f, z / 170f) - .5f) * Mathf.SmoothStep(0, 1, d / 220f)
                         + 6f * (Fbm(x / 45f, z / 45f, 3) - .5f) * Mathf.SmoothStep(0, 1, d / 120f);
            float h = baseHeight + mountain + detail;
            // 河谷：從峽谷口往外逐漸變寬的 V 形谷，谷底維持水面下的河床高度；接縫 60m 內仍貼齊主地形
            float valley = 0;
            foreach (var g in gorges)
            {
                if (!g.Query(x, z, out float outward, out float perp, out float lateral) || outward <= 0) continue;
                // 與主地形峽谷修整（ReshapeGorges）完全相同的 V 形剖面：水面下 1.2m 的河床、河面半寬＋3m 後以約 38 度上升；
                // 150m 後才慢慢變寬並加入山坡起伏
                float widen = Mathf.Max(0, outward - 150f) * .05f;
                float beyond = perp - (g.Half(outward) + 3f + widen);
                if (beyond > 320f) continue;
                float carved = g.Water(outward) - 1.2f + ValleySlope * Mathf.Max(0, beyond) + detail * Mathf.Clamp01(beyond / 30f) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(150f, 400f, outward));
                float shaped = SmoothMin(h, carved, GorgeCrestSoftness);
                valley = Mathf.Max(valley, 1 - Mathf.Clamp01(beyond / 25f));   // 河道與河岸低處一律算河谷（不種樹）
                // 接縫 40m 內從主地形邊緣的實際剖面（上面已沿河谷方向延伸）過渡，兩邊高度一致、不斷層
                float final = Mathf.Lerp(he, shaped, Mathf.SmoothStep(0, 1, outward / 40f));
                if (final < h - .01f || outward < 40f)
                {
                    valley = Mathf.Max(valley, Mathf.Clamp01((h - carved) / 25f));
                    h = outward < 40f ? final : Mathf.Min(h, final);
                }
            }
            return new Sample { height = h, valley = valley, distance = d, edge = e };
        }

        /// <summary>
        /// 一條河谷的中心線。以「離地圖邊界往外的距離 u」為參數（主地形內為負），每 1m 一筆：
        /// 主地形內直接取河面網格的斷面；河面盡頭之後沿河流原本的流向繼續，再慢慢轉向（擋住直通地平線的視線）。
        /// 主地形邊界帶的河谷修整、外圍地塊的河谷與河流出口網格全都用這一條線，三者才會對齊。
        /// </summary>
        sealed class Gorge
        {
            public float s, turn, uEnd, uMin, endV, dvds;
            public Vector2 mouth, normal, tangent;   // mouth＝(0, 邊界 z)；tangent＝橫向軸
            public float[] center, half, water, cosA, arc;
            float At(float[] a, float u) { float f = Mathf.Clamp(u - uMin, 0, a.Length - 1.001f); int i = (int)f; return Mathf.Lerp(a[i], a[i + 1], f - i); }
            public float uMax => uMin + center.Length - 1;
            public float Center(float u) => At(center, u);
            public float Half(float u) => At(half, u);
            public float Water(float u) => At(water, u);
            public float V(float u) => endV + dvds * (At(arc, u) - At(arc, uEnd));
            public Vector2 Point(float u) => mouth + normal * u + tangent * Center(u);
            /// <summary>點到中心線的垂直距離；u 超出範圍回傳 false。</summary>
            public bool Query(float x, float z, out float u, out float perp, out float lateral)
            {
                var p = new Vector2(x, z) - mouth; u = Vector2.Dot(p, normal);
                if (u < uMin || u > uMax) { perp = lateral = 1e9f; return false; }
                lateral = Vector2.Dot(p, tangent) - Center(u);
                perp = Mathf.Abs(lateral) * At(cosA, u);
                return true;
            }
        }
        static List<Gorge> gorges = new List<Gorge>();
        const float GorgeLength = 1500f;

        static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(.5f + .5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1 - h);
        }

        /// <summary>
        /// 河流出入口：直接取河面網格在南北兩端的最後一個斷面（中心、半寬、水面高、UV），
        /// 與主地形峽谷修整用的是同一份資料，外圍河谷與河面才會和主地形對齊。
        /// </summary>
        static void FindGorges()
        {
            gorges = new List<Gorge>();
            var surface = GameObject.Find("River")?.transform.Find("River Surface")?.GetComponent<MeshFilter>();
            if (surface == null || surface.sharedMesh == null) return;
            var mesh = surface.sharedMesh; var uv = mesh.uv; var v = mesh.vertices;
            var sections = Enumerable.Range(0, v.Length).GroupBy(i => Mathf.Round(uv[i].y * 1000f)).Select(gr =>
            {
                var pts = gr.Select(i => surface.transform.TransformPoint(v[i])).ToList();
                var c = new Vector2(pts.Average(p => p.x), pts.Average(p => p.z));
                return (c, half: pts.Max(p => Vector2.Distance(new Vector2(p.x, p.z), c)), water: pts.Average(p => p.y), vy: uv[gr.First()].y);
            }).ToList();
            foreach (int dir in new[] { -1, 1 })
            {
                Vector2 normal = dir < 0 ? Vector2.down : Vector2.up, tangent = new Vector2(normal.y, -normal.x);
                float edgeZ = dir < 0 ? origin.z : origin.z + side;
                var mouth = new Vector2(0, edgeZ);
                // 靠近此邊界 260m 內的斷面，依 u 排序（河面每 3m 一個斷面，接近南北兩端時沿 z 單調）
                var near = sections.Select(sc => (sc, u: Vector2.Dot(sc.c - mouth, normal))).Where(q => q.u > -260f && q.u < 1f).OrderBy(q => q.u).ToList();
                if (near.Count < 4) continue;
                var end = near[near.Count - 1];
                var back = near.LastOrDefault(q => q.u < end.u - 14f); if (back.sc.c == default) back = near[0];
                var d0 = (end.sc.c - back.sc.c).normalized;
                float a0 = Mathf.Clamp(Mathf.Atan2(Vector2.Dot(d0, tangent), Vector2.Dot(d0, normal)), -.87f, .87f);   // 河流盡頭的流向（相對邊界法線，最多 50 度）
                float dwdu = Mathf.Clamp((end.sc.water - back.sc.water) / (end.u - back.u), -.012f, .012f);
                float dvds = (end.sc.vy - back.sc.vy) / Mathf.Max(.5f, Vector2.Distance(end.sc.c, back.sc.c));
                // 轉彎方向：往外圍較低的一側
                var crossing = end.sc.c + d0 * (-end.u / Mathf.Max(.3f, Vector2.Dot(d0, normal)));
                float s = PerimeterParam(new Vector2(Mathf.Clamp(crossing.x, origin.x, origin.x + side), edgeZ));
                float leftAvg = PerimeterAverage(s - 200f, 120f), rightAvg = PerimeterAverage(s + 200f, 120f);
                float turn = Mathf.Sign(Vector2.Dot(PerimeterPoint(s + 200f) - crossing, tangent)) * (rightAvg < leftAvg ? 1 : -1);

                var g = new Gorge { s = s, turn = turn, uEnd = end.u, uMin = Mathf.Ceil(near[0].u), endV = end.sc.vy, dvds = dvds, mouth = mouth, normal = normal, tangent = tangent };
                int n = Mathf.CeilToInt(GorgeLength - g.uMin) + 1;
                g.center = new float[n]; g.half = new float[n]; g.water = new float[n]; g.cosA = new float[n]; g.arc = new float[n];
                float endLat = Vector2.Dot(end.sc.c - mouth, tangent), lat = endLat;
                int k = 0;
                for (int i = 0; i < n; i++)
                {
                    float u = g.uMin + i;
                    if (u <= end.u)
                    {
                        while (k < near.Count - 2 && near[k + 1].u < u) k++;
                        var A = near[k]; var B = near[k + 1];
                        float f = Mathf.Clamp01((u - A.u) / Mathf.Max(.01f, B.u - A.u));
                        g.center[i] = Mathf.Lerp(Vector2.Dot(A.sc.c - mouth, tangent), Vector2.Dot(B.sc.c - mouth, tangent), f);
                        g.half[i] = Mathf.Lerp(A.sc.half, B.sc.half, f);
                        g.water[i] = Mathf.Lerp(A.sc.water, B.sc.water, f);
                    }
                    else
                    {
                        // 河面盡頭之後：先沿原流向，420m 內回正，150～900m 再往低處轉約 22 度，加一點自然擺動
                        float du = u - end.u;
                        float a = a0 * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(40f, 420f, du)))
                                + turn * .38f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(150f, 900f, du))
                                + .12f * (Fbm(du / 220f + s * .01f, 5.7f, 2) - .5f) * Mathf.SmoothStep(0, 1, du / 150f);
                        lat += Mathf.Tan(a) * (i > 0 && g.uMin + i - 1 >= end.u ? 1f : du);
                        g.center[i] = lat;
                        g.half[i] = end.sc.half;
                        g.water[i] = end.sc.water + Mathf.Clamp(dwdu * du, -8f, 8f);
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    float slope = (g.center[Mathf.Min(n - 1, i + 1)] - g.center[Mathf.Max(0, i - 1)]) / (Mathf.Min(n - 1, i + 1) - Mathf.Max(0, i - 1));
                    g.cosA[i] = 1f / Mathf.Sqrt(1 + slope * slope);
                    if (i > 0) g.arc[i] = g.arc[i - 1] + Mathf.Sqrt(1 + slope * slope);
                }
                gorges.Add(g);
            }
        }

        /// <summary>主地形外圈（離邊界 band 公尺內）的平均塗層，RGBA = 草、岩、林地、泥土（泥、焦土併入泥土）。</summary>
        static Color OuterBandAverage(float band)
        {
            int w = data.alphamapWidth, h = data.alphamapHeight; var sum = new Color(0, 0, 0, 0); int n = 0;
            int bx = Mathf.CeilToInt(band / side * w), bz = Mathf.CeilToInt(band / side * h);
            for (int z = 0; z < h; z += 2)
                for (int x = 0; x < w; x += 2)
                {
                    if (x > bx && x < w - bx && z > bz && z < h - bz) continue;
                    sum += new Color(alpha[z, x, 0], alpha[z, x, 3], alpha[z, x, 4], alpha[z, x, 1] + alpha[z, x, 2] + alpha[z, x, 5]);
                    n++;
                }
            return n > 0 ? sum / n : new Color(.6f, .1f, .2f, .1f);
        }

        // ───────── 河流出口 ─────────

        /// <summary>把河面網格在南、北兩端的最後一個斷面沿垂直邊界方向延伸到霧裡，UV 連續、流向不變。</summary>
        static void BuildRiverExits(Transform parent, StringBuilder report)
        {
            var surface = GameObject.Find("River")?.transform.Find("River Surface");
            var filter = surface != null ? surface.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) { report.AppendLine("找不到 River Surface，略過河流出口。"); return; }
            var mesh = filter.sharedMesh;
            var world = mesh.vertices.Select(v => surface.TransformPoint(v)).ToArray();
            var uv = mesh.uv;
            var material = surface.GetComponent<Renderer>().sharedMaterial;
            foreach (int direction in new[] { -1, 1 })
            {
                // 河面網格是一列列橫跨河道的斷面（uv.y 相同）；取最靠近此邊界的那一列。
                var all = Enumerable.Range(0, world.Length).ToList();
                int endVertex = direction < 0 ? all.OrderBy(i => world[i].z).First() : all.OrderByDescending(i => world[i].z).First();
                float endV = uv[endVertex].y;
                var end = all.Where(i => Mathf.Abs(uv[i].y - endV) < 1e-3f).OrderBy(i => uv[i].x).ToList();
                if (end.Count < 2) { report.AppendLine($"河流{(direction < 0 ? "南" : "北")}端斷面點不足，略過。"); continue; }
                // 沿流向的 UV 變化率（每公尺 z）：比較端點斷面與往內約 0.3 個 UV 的斷面重心
                float inward = endV + (endV < uv.Average(u => u.y) ? .3f : -.3f);
                var inner = all.Where(i => Mathf.Abs(uv[i].y - inward) < .03f).ToList();
                float endZ = end.Average(i => world[i].z), innerZ = inner.Count > 0 ? inner.Average(i => world[i].z) : endZ;
                float innerV = inner.Count > 0 ? inner.Average(i => uv[i].y) : endV;
                float dvdz = Mathf.Abs(endZ - innerZ) > .5f ? (endV - innerV) / (endZ - innerZ) : 0;
                var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
                int across = end.Count;
                // 沿河谷中心線（與外圍河谷同一條轉彎線、同一個半寬）往外延伸；第一列直接用河面最後一列頂點，接得天衣無縫
                var endCenter = new Vector2(end.Average(i => world[i].x), end.Average(i => world[i].z));
                var gorge = gorges.FirstOrDefault(g => Mathf.Sign(g.normal.y) == direction);
                if (gorge == null) continue;
                float tEnd = gorge.uEnd;
                var firstX = new Vector2(world[end[0]].x, world[end[0]].z) - endCenter;
                float sideSign = Mathf.Sign(Vector2.Dot(firstX, gorge.tangent));   // uv.x=0 那一岸在中心線的哪一側
                var stations = new List<float> { tEnd };
                for (float t = tEnd + 3f; t < tEnd + 60f; t += 3f) stations.Add(t);
                for (float t = tEnd + 60f; t <= RiverExitLength; t += 12f) stations.Add(t);
                for (int k = 0; k < stations.Count; k++)
                {
                    float t = stations[k];
                    if (k == 0)
                        foreach (int i in end) { verts.Add(parent.InverseTransformPoint(world[i])); uvs.Add(uv[i]); }
                    else
                    {
                        // 沿同一條河谷中心線：先順著河流原本的流向，再慢慢轉彎；水面高度延續原河面的坡降
                        var c = gorge.Point(t); var dir = (gorge.Point(t + 1f) - gorge.Point(t - 1f)).normalized; var acrossDir = new Vector2(dir.y, -dir.x);
                        if (Vector2.Dot(acrossDir, gorge.tangent) < 0) acrossDir = -acrossDir;
                        float half = gorge.Half(t) + 1.2f * Mathf.SmoothStep(0, 1, (t - tEnd) / 30f);
                        for (int j = 0; j < across; j++)
                        {
                            float a = j / (float)(across - 1);
                            var p = c + acrossDir * (sideSign * (1 - 2 * a) * half);
                            verts.Add(parent.InverseTransformPoint(new Vector3(p.x, gorge.Water(t), p.y)));
                            uvs.Add(new Vector2(uv[end[j]].x, gorge.V(t)));
                        }
                    }
                    if (k == 0) continue;
                    int row = k * across, prev = (k - 1) * across;
                    for (int j = 0; j < across - 1; j++)
                    {
                        int a = prev + j, b = prev + j + 1, c = row + j, d = row + j + 1;
                        AddUp(verts, tris, a, c, b); AddUp(verts, tris, b, c, d);
                    }
                }
                // 直接改寫既有網格資產（CopySerialized 不會重新上傳 GPU 頂點，畫面會殘留舊網格只畫出一角）
                string meshName = direction < 0 ? "RiverExitSouth" : "RiverExitNorth";
                string path = Folder + "/" + meshName + ".asset";
                var exit = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool isNew = exit == null;
                if (isNew) exit = new Mesh { name = meshName };
                exit.Clear();
                exit.SetVertices(verts); exit.SetUVs(0, uvs); exit.SetTriangles(tris, 0);
                exit.RecalculateNormals(); exit.RecalculateBounds(); exit.UploadMeshData(false);
                if (isNew) AssetDatabase.CreateAsset(exit, path); else EditorUtility.SetDirty(exit);
                var go = new GameObject(direction < 0 ? "River Exit - South" : "River Exit - North");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off;
                report.AppendLine($"河流{(direction < 0 ? "南" : "北")}端：斷面 {across} 點、水面高 {world[end[0]].y:F2}m、往外延伸 {RiverExitLength}m。");
            }
        }

        static void AddUp(List<Vector3> v, List<int> t, int a, int b, int c)
        {
            if (Vector3.Cross(v[b] - v[a], v[c] - v[a]).y < 0) { t.Add(a); t.Add(c); t.Add(b); }
            else { t.Add(a); t.Add(b); t.Add(c); }
        }
    }
}
#endif
