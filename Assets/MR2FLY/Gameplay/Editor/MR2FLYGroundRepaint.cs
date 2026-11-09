#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MR2FLY.Gameplay.Editor
{
    /// <summary>
    /// 地表重塗：主地形與外圍 8 塊地形使用同一組真實地表材質（Poly Haven CC0 實景掃描）與同一套分佈規則，
    /// 消除拼接痕跡。規則：樹冠下是林地落葉層、陡坡是岩石、其餘是草地並以大尺度雜訊混入苔草碎石。
    /// 主地形上刻意畫的道路／車轍（層 1）、河岸泥（層 2）、戰損焦土（層 5）原位保留，只換成新材質；高度與樹木不動。
    /// </summary>
    public static partial class MR2FLYOuterLandscapeSetup
    {
        const string GroundFolder = "Assets/MR2FLY/Environment/GroundMaterials";
        const string PolyHavenFolder = "Assets/MR2FLY/Environment/SourceAssets/PolyHaven";
        const string RepaintBackup = ".scratch/boundary/TerrainData-before-repaint.asset";

        // 圖層槽位（沿用原本 0～5 的意義，新增 6）：0 草地、1 泥土道路、2 河岸泥、3 岩石、4 林地、5 焦土（沿用原圖層）、6 苔草碎石
        struct LayerSpec
        {
            public string name, id, diffuse, normal; public float tile, smoothness, normalScale; public Vector4 tint;
            public LayerSpec(string name, string id, string diffuse, string normal, float tile, Vector4 tint, float smoothness, float normalScale)
            { this.name = name; this.id = id; this.diffuse = diffuse; this.normal = normal; this.tile = tile; this.tint = tint; this.smoothness = smoothness; this.normalScale = normalScale; }
        }

        // 拼貼尺寸約為實景尺寸的 2 倍：無人機多半從高處看，太小會看到重複花紋
        static readonly LayerSpec?[] Specs =
        {
            new LayerSpec("0_Grass Ground", "grass_ground", "grass_ground_diff_2k.jpg", "grass_ground_nor_gl_2k.jpg", 5.5f, new Vector4(.86f, 1.04f, .78f, 1), .06f, .6f),
            // 原圖偏深紅褐：提亮並壓低紅色，接近乾泥土路
            new LayerSpec("1_Dirt Road Muddy Tracks", "muddy_tracks", "muddy_tracks_diff_2k.jpg", "muddy_tracks_nor_gl_2k.jpg", 4.5f, new Vector4(1.12f, 1.28f, 1.38f, 1), .12f, .75f),
            new LayerSpec("2_Mud Riverbank Leaves", "brown_mud_leaves_01", "brown_mud_leaves_01_diff_2k.jpg", "brown_mud_leaves_01_nor_gl_2k.jpg", 3f, new Vector4(.9f, .9f, .86f, 1), .22f, .6f),
            new LayerSpec("3_Rock Ground", "rocks_ground_02", "rocks_ground_02_col_2k.jpg", "rocks_ground_02_nor_gl_2k.jpg", 9f, new Vector4(1f, 1f, 1f, 1), .08f, .9f),
            new LayerSpec("4_Forest Floor", "forest_floor", "forest_floor_diff_2k.jpg", "forest_floor_nor_gl_2k.jpg", 4.5f, new Vector4(.56f, .6f, .56f, 1), .06f, .6f),
            null,   // 5：沿用原本的焦土圖層（戰損用）
            new LayerSpec("6_Meadow Moss Aerial", "aerial_grass_rock", "aerial_grass_rock_diff_2k.jpg", "aerial_grass_rock_nor_gl_2k.jpg", 31f, new Vector4(.95f, .97f, .9f, 1), .06f, .5f),
        };

        static float[,] canopy;       // 每 2m 一格的樹冠覆蓋（0～1），範圍涵蓋主地形與外圍
        const float CanopyCell = 2f;
        static Vector2 canopyOrigin;

        static TerrainLayer[] BuildLayers(StringBuilder report)
        {
            Directory.CreateDirectory(GroundFolder);
            var burnt = data.terrainLayers.Length > 5 ? data.terrainLayers[5] : null;
            var result = new TerrainLayer[Specs.Length];
            for (int i = 0; i < Specs.Length; i++)
            {
                if (Specs[i] == null) { result[i] = burnt; continue; }
                var spec = Specs[i].Value;
                string dir = $"{PolyHavenFolder}/{spec.id}";
                var diffuse = ImportTexture($"{dir}/{spec.diffuse}", false);
                var normal = ImportTexture($"{dir}/{spec.normal}", true);
                string path = $"{GroundFolder}/{spec.name}.terrainlayer";
                var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                if (layer == null) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, path); }
                layer.diffuseTexture = diffuse;
                layer.normalMapTexture = normal;
                layer.normalScale = spec.normalScale;
                layer.tileSize = new Vector2(spec.tile, spec.tile);
                layer.tileOffset = Vector2.zero;
                layer.diffuseRemapMin = Vector4.zero;
                layer.diffuseRemapMax = spec.tint;
                layer.smoothness = spec.smoothness;
                layer.metallic = 0;
                EditorUtility.SetDirty(layer);
                result[i] = layer;
            }
            AssetDatabase.SaveAssets();
            report.AppendLine("地表材質（Poly Haven CC0）：" + string.Join("、", Specs.Where(s => s != null).Select(s => $"{s.Value.id}（{s.Value.tile}m）")) + "；焦土沿用原圖層。");
            return result;
        }

        static Texture2D ImportTexture(string path, bool normalMap)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer == null) throw new FileNotFoundException("找不到地表貼圖：" + path);
            bool changed = false;
            void Set<T>(T current, T wanted, Action<T> apply) { if (!EqualityComparer<T>.Default.Equals(current, wanted)) { apply(wanted); changed = true; } }
            Set(importer.textureType, normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default, v => importer.textureType = v);
            Set(importer.sRGBTexture, !normalMap, v => importer.sRGBTexture = v);
            Set(importer.maxTextureSize, 2048, v => importer.maxTextureSize = v);
            Set(importer.mipmapEnabled, true, v => importer.mipmapEnabled = v);
            Set(importer.anisoLevel, 4, v => importer.anisoLevel = v);
            Set(importer.wrapMode, TextureWrapMode.Repeat, v => importer.wrapMode = v);
            if (changed) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ───────── 樹冠 ─────────

        static void BuildCanopy(IEnumerable<Terrain> terrains)
        {
            float extent = side * 1.5f;
            canopyOrigin = new Vector2(origin.x + side * .5f - extent, origin.z + side * .5f - extent);
            int n = Mathf.CeilToInt(extent * 2 / CanopyCell);
            var count = new float[n, n];
            foreach (var t in terrains)
            {
                var d = t.terrainData; var o = t.transform.position;
                // 樹木層也放了灌木、草、花：只有雲杉算樹冠
                var isTree = d.treePrototypes.Select(p => (p.prefab != null ? p.prefab.name : "").Contains("Spruce")).ToArray();
                foreach (var tree in d.treeInstances)
                {
                    if (tree.prototypeIndex >= isTree.Length || !isTree[tree.prototypeIndex]) continue;
                    float x = o.x + tree.position.x * d.size.x, z = o.z + tree.position.z * d.size.z;
                    int cx = Mathf.FloorToInt((x - canopyOrigin.x) / CanopyCell), cz = Mathf.FloorToInt((z - canopyOrigin.y) / CanopyCell);
                    if (cx >= 0 && cz >= 0 && cx < n && cz < n) count[cz, cx] += tree.widthScale;
                }
            }
            // 兩次方框模糊（半徑 3 格≈樹冠 6m），換算成覆蓋率
            canopy = Blur(Blur(count, 3), 3);
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) canopy[z, x] = Mathf.Clamp01(canopy[z, x] * 9f);
        }

        static float[,] Blur(float[,] src, int r)
        {
            int n = src.GetLength(0); var tmp = new float[n, n]; var dst = new float[n, n];
            for (int z = 0; z < n; z++) { float s = 0; for (int x = -r; x <= r; x++) s += src[z, Mathf.Clamp(x, 0, n - 1)]; for (int x = 0; x < n; x++) { tmp[z, x] = s / (2 * r + 1); s += src[z, Mathf.Min(x + r + 1, n - 1)] - src[z, Mathf.Max(x - r, 0)]; } }
            for (int x = 0; x < n; x++) { float s = 0; for (int z = -r; z <= r; z++) s += tmp[Mathf.Clamp(z, 0, n - 1), x]; for (int z = 0; z < n; z++) { dst[z, x] = s / (2 * r + 1); s += tmp[Mathf.Min(z + r + 1, n - 1), x] - tmp[Mathf.Max(z - r, 0), x]; } }
            return dst;
        }

        static float Canopy(float x, float z)
        {
            int n = canopy.GetLength(0);
            float fx = (x - canopyOrigin.x) / CanopyCell - .5f, fz = (z - canopyOrigin.y) / CanopyCell - .5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, n - 2), z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, n - 2);
            float tx = Mathf.Clamp01(fx - x0), tz = Mathf.Clamp01(fz - z0);
            return Mathf.Lerp(Mathf.Lerp(canopy[z0, x0], canopy[z0, x0 + 1], tx), Mathf.Lerp(canopy[z0 + 1, x0], canopy[z0 + 1, x0 + 1], tx), tz);
        }

        // ───────── 共用分佈規則 ─────────

        /// <summary>自然地表權重（槽位 0 草、3 岩、4 林地、6 苔草碎石），主地形與外圍完全相同。</summary>
        static void Natural(float x, float z, Vector3 normal, float[] w)
        {
            // 河岸：河道兩側 14m 內不畫岩石（陡岸原本被塗成黑色石牆），改成濕泥＋草，越靠水越泥
            float bank = RiverBank(x, z);
            float rock = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.86f, .64f, normal.y)) * (1 - bank);
            float forest = Mathf.SmoothStep(0, 1, Canopy(x, z)) * (1 - rock) * (1 - bank * .7f);
            // 苔草碎石用兩種尺度的雜訊混入草地，打散草地貼圖在遠處的重複方格紋
            float patches = Fbm(x / 140f + 7, z / 140f - 3, 3) * .7f + Fbm(x / 33f - 17, z / 33f + 5, 2) * .3f;
            float meadow = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.4f, .66f, patches)) * .75f * (1 - rock) * (1 - forest) * (1 - bank);
            float mud = bank * Mathf.Lerp(.35f, .8f, Mathf.InverseLerp(.95f, .6f, normal.y));
            Array.Clear(w, 0, w.Length);
            w[3] = rock; w[4] = forest; w[6] = meadow; w[2] = mud;
            w[0] = Mathf.Max(0, 1 - rock - forest - meadow - mud);
        }

        // ───────── 峽谷修整（使用者 2026-11-09 同意修改主地形高度） ─────────

        const float ValleySlope = .78f;        // 約 38 度
        const float GorgeCrestSoftness = 12f;  // 谷坡與原台地交界的圓滑程度（m）：越大稜線越圓、不會有一條刀切線
        const string ReshapeBackup = ".scratch/boundary/TerrainData-before-gorge.asset";

        [MenuItem("MR2FLY/Environment/Reshape Edge Gorges (邊界峽谷修成河谷)")]
        public static void ReshapeGorgesMenu() => Debug.Log(ReshapeGorges());

        /// <summary>
        /// 南北兩端的河流峽谷：離地圖邊界 150m 內，把近乎垂直的岩壁修成約 38 度的 V 形河谷。
        /// 只會降低高度（不會填高），河床與水面不動；150m 往內逐漸淡出，回到原地形。重跑結果相同。
        /// </summary>
        public static string ReshapeGorges()
        {
            var t = GameObject.Find("Terrain_Main")?.GetComponent<Terrain>() ?? Terrain.activeTerrain;
            var d = t.terrainData; var o = t.transform.position; float size = d.size.x;
            string assetPath = AssetDatabase.GetAssetPath(d);
            if (!File.Exists(ReshapeBackup) && !string.IsNullOrEmpty(assetPath)) { Directory.CreateDirectory(Path.GetDirectoryName(ReshapeBackup)); File.Copy(assetPath, ReshapeBackup); }
            int res = d.heightmapResolution;
            // 先還原修整前的高度（只降低、不填高的修整若換了中心線，舊的切痕會殘留）
            string restored = "";
            if (File.Exists(ReshapeBackup))
            {
                const string tmp = "Assets/MR2FLY/Environment/OuterLandscape/__GorgeBackupTmp.asset";
                File.Copy(ReshapeBackup, tmp, true); AssetDatabase.ImportAsset(tmp);
                var backup = AssetDatabase.LoadAssetAtPath<TerrainData>(tmp);
                if (backup != null && backup.heightmapResolution == res) { d.SetHeights(0, 0, backup.GetHeights(0, 0, res, res)); restored = "（先由備份還原修整前高度）"; }
                AssetDatabase.DeleteAsset(tmp);
            }
            Prepare();   // 河谷中心線（與外圍河谷、河流出口共用）
            var heights = d.GetHeights(0, 0, res, res);
            const float band = 150f;
            int changed = 0; float maxLower = 0;
            foreach (var g in gorges)
            {
                float edgeZ = g.mouth.y;
                for (int iz = 0; iz < res; iz++)
                {
                    float z = o.z + iz / (float)(res - 1) * size;
                    float inward = Mathf.Abs(z - edgeZ);
                    if (inward > band) continue;
                    float w = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(60f, band, inward));
                    for (int ix = 0; ix < res; ix++)
                    {
                        float x = o.x + ix / (float)(res - 1) * size;
                        if (!g.Query(x, z, out float u, out float perp, out _) || perp > 420f) continue;
                        float h = heights[iz, ix] * d.size.y + o.y;
                        float target = g.Water(u) - 1.2f + ValleySlope * Mathf.Max(0, perp - g.Half(u) - 3f);
                        if (target >= h + GorgeCrestSoftness) continue;
                        float nh = Mathf.Lerp(h, SmoothMin(h, target, GorgeCrestSoftness), w);
                        if (h - nh > .01f) { changed++; maxLower = Mathf.Max(maxLower, h - nh); }
                        heights[iz, ix] = (nh - o.y) / d.size.y;
                    }
                }
            }
            d.SetHeights(0, 0, heights);
            d.SetTreeInstances(d.treeInstances, true);   // 樹木貼回新地面
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssetIfDirty(d);
            return $"峽谷修整{restored}：{changed} 個高度點降低，最多 {maxLower:F1}m；坡度約 38 度；原檔備份 {ReshapeBackup}\n";
        }

        /// <summary>河岸濕泥帶（貼在地形上的半透明網格）重新貼回目前的地面高度；峽谷修整後原本會浮在空中。</summary>
        public static string DrapeWetBanks()
        {
            var t = GameObject.Find("Terrain_Main")?.GetComponent<Terrain>() ?? Terrain.activeTerrain;
            var bank = GameObject.Find("River")?.transform.Find("River Wet Banks")?.GetComponent<MeshFilter>();
            if (bank == null || bank.sharedMesh == null) return "找不到 River Wet Banks。";
            var source = bank.sharedMesh;
            string path = "Assets/MR2FLY/Environment/OuterLandscape/RiverWetBanks_Draped.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null || source != mesh;
            if (mesh == null) { mesh = UnityEngine.Object.Instantiate(source); mesh.name = "RiverWetBanks_Draped"; AssetDatabase.CreateAsset(mesh, path); }
            else if (source != mesh) EditorUtility.CopySerialized(source, mesh);
            var verts = mesh.vertices; int moved = 0; float max = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                var w = bank.transform.TransformPoint(verts[i]);
                float ground = t.SampleHeight(w) + t.transform.position.y + .04f;
                if (Mathf.Abs(ground - w.y) > .02f) { moved++; max = Mathf.Max(max, Mathf.Abs(ground - w.y)); }
                w.y = ground;
                verts[i] = bank.transform.InverseTransformPoint(w);
            }
            mesh.vertices = verts; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh); AssetDatabase.SaveAssets();
            bank.sharedMesh = mesh;
            EditorUtility.SetDirty(bank);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(bank.gameObject.scene);
            return $"河岸濕泥帶重新貼地：{moved}/{verts.Length} 個頂點移動，最多 {max:F1}m（網格另存 {path}）";
        }

        // ───────── 河道距離 ─────────

        static float[,] riverDist;          // 每 4m 一格：到河面邊緣的水平距離（河面上為 0），只算河道附近
        static Vector2 riverOrigin;
        const float RiverCell = 4f;

        /// <summary>0～1：河岸程度（河面邊緣 2m 內＝1，14m 外＝0）。</summary>
        static float RiverBank(float x, float z)
        {
            if (riverDist == null) return 0;
            int cx = Mathf.FloorToInt((x - riverOrigin.x) / RiverCell), cz = Mathf.FloorToInt((z - riverOrigin.y) / RiverCell);
            if (cx < 0 || cz < 0 || cx >= riverDist.GetLength(1) || cz >= riverDist.GetLength(0)) return 0;
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(14f, 2f, riverDist[cz, cx]));
        }

        /// <summary>從河面與河流出口網格取出每一個橫斷面（中心、半寬），建立河道附近的距離格。</summary>
        static void BuildRiverDistance()
        {
            var sections = new List<(Vector2 c, float half)>();
            foreach (var filter in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (filter.sharedMesh == null) continue;
                string n = filter.name;
                if (n != "River Surface" && !n.StartsWith("River Exit")) continue;
                var mesh = filter.sharedMesh; var uv = mesh.uv; var v = mesh.vertices;
                foreach (var row in Enumerable.Range(0, v.Length).GroupBy(i => Mathf.Round(uv[i].y * 1000f)))
                {
                    var pts = row.Select(i => filter.transform.TransformPoint(v[i])).ToList();
                    if (pts.Count < 2) continue;
                    var c = new Vector2(pts.Average(p => p.x), pts.Average(p => p.z));
                    float half = pts.Max(p => Vector2.Distance(new Vector2(p.x, p.z), c));
                    sections.Add((c, half));
                }
            }
            if (sections.Count == 0) { riverDist = null; return; }
            float minX = sections.Min(s => s.c.x) - 40, maxX = sections.Max(s => s.c.x) + 40, minZ = sections.Min(s => s.c.y) - 40, maxZ = sections.Max(s => s.c.y) + 40;
            riverOrigin = new Vector2(minX, minZ);
            int w = Mathf.CeilToInt((maxX - minX) / RiverCell), h = Mathf.CeilToInt((maxZ - minZ) / RiverCell);
            riverDist = new float[h, w];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    var p = new Vector2(minX + (i + .5f) * RiverCell, minZ + (j + .5f) * RiverCell);
                    float best = float.MaxValue;
                    foreach (var s in sections) { float d = Vector2.Distance(p, s.c) - s.half; if (d < best) best = d; }
                    riverDist[j, i] = Mathf.Max(0, best);
                }
        }

        /// <summary>自然權重佔「刻意畫的層」以外的份額；刻意層（1 道路、2 河岸泥、5 焦土）照原值。</summary>
        static void Compose(float[] w, float road, float mud, float burnt, float x = 0, float z = 0)
        {
            // 道路邊緣以細雜訊打散，不是整齊的直條；路中心（權重高處）不受影響
            if (road > .01f)
            {
                float edge = Mathf.Lerp(.55f, 1.25f, Fbm(x / 5f + 3, z / 5f - 8, 2));
                road = Mathf.Clamp01(road * Mathf.Lerp(edge, 1f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, .55f, road))));
            }
            float keep = Mathf.Clamp01(road + mud + burnt);
            for (int l = 0; l < w.Length; l++) w[l] *= 1 - keep;
            w[1] += road; w[2] += mud; w[5] += burnt;
            float sum = w.Sum();
            if (sum > 1e-5f) for (int l = 0; l < w.Length; l++) w[l] /= sum; else w[0] = 1;
        }

        const string IntentionalPath = GroundFolder + "/MainTerrain_IntentionalLayers.bytes";

        /// <summary>
        /// 主地形上刻意畫的層（道路、河岸泥、焦土），第一次執行時從現有塗層取出並存檔；之後重跑都讀這份原始資料，
        /// 道路邊緣雜訊不會一次次疊加。
        /// </summary>
        static float[,,] IntentionalLayers(int res)
        {
            var result = new float[res, res, 3];
            if (File.Exists(IntentionalPath))
            {
                var bytes = File.ReadAllBytes(IntentionalPath);
                if (bytes.Length == res * res * 3 * 4) { Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length); return result; }
            }
            var old = data.GetAlphamaps(0, 0, res, res);
            bool hasBurnt = old.GetLength(2) > 5;
            for (int i = 0; i < res; i++)
                for (int j = 0; j < res; j++) { result[i, j, 0] = old[i, j, 1]; result[i, j, 1] = old[i, j, 2]; result[i, j, 2] = hasBurnt ? old[i, j, 5] : 0; }
            var save = new byte[res * res * 3 * 4];
            Buffer.BlockCopy(result, 0, save, 0, save.Length);
            Directory.CreateDirectory(GroundFolder);
            File.WriteAllBytes(IntentionalPath, save);
            return result;
        }

        /// <summary>主地形重塗：只換地表塗層，高度、樹木、碰撞完全不動；先備份原 TerrainData。</summary>
        static string RepaintMain(TerrainLayer[] layers)
        {
            string assetPath = AssetDatabase.GetAssetPath(data);
            if (!File.Exists(RepaintBackup) && !string.IsNullOrEmpty(assetPath)) { Directory.CreateDirectory(Path.GetDirectoryName(RepaintBackup)); File.Copy(assetPath, RepaintBackup); }
            int res = data.alphamapResolution;
            var intentional = IntentionalLayers(res);
            var heightsBefore = data.GetHeights(0, 0, data.heightmapResolution, data.heightmapResolution);
            int treesBefore = data.treeInstanceCount;

            data.terrainLayers = layers;
            var maps = new float[res, res, layers.Length];
            var w = new float[layers.Length];
            double road = 0, mud = 0, burnt = 0, forest = 0, rock = 0, meadow = 0, grass = 0;
            for (int i = 0; i < res; i++)
                for (int j = 0; j < res; j++)
                {
                    float u = j / (float)(res - 1), v = i / (float)(res - 1);
                    float x = origin.x + u * side, z = origin.z + v * side;
                    Natural(x, z, data.GetInterpolatedNormal(u, v), w);
                    Compose(w, intentional[i, j, 0], intentional[i, j, 1], intentional[i, j, 2], x, z);
                    for (int l = 0; l < w.Length; l++) maps[i, j, l] = w[l];
                    grass += w[0]; road += w[1]; mud += w[2]; rock += w[3]; forest += w[4]; burnt += w[5]; meadow += w[6];
                }
            int specks = Despeckle(maps);
            data.SetAlphamaps(0, 0, maps);
            alpha = maps;
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssetIfDirty(data);

            var heightsAfter = data.GetHeights(0, 0, data.heightmapResolution, data.heightmapResolution);
            float maxDiff = 0;
            for (int i = 0; i < heightsAfter.GetLength(0); i++) for (int j = 0; j < heightsAfter.GetLength(1); j++) maxDiff = Mathf.Max(maxDiff, Mathf.Abs(heightsAfter[i, j] - heightsBefore[i, j]));
            if (maxDiff > 0 || data.treeInstanceCount != treesBefore) throw new InvalidOperationException("主地形高度或樹木數量改變，停止重塗。");
            double total = (double)res * res;
            return $"主地形重塗（{layers.Length} 層、{res}×{res}）：草 {grass / total:P0}、苔草碎石 {meadow / total:P0}、林地 {forest / total:P0}、岩石 {rock / total:P0}、" +
                   $"道路 {road / total:P1}、河岸泥 {mud / total:P1}、焦土 {burnt / total:P1}；孤立斑點融入周圍 {specks} 格；高度最大差 {maxDiff}、樹 {treesBefore} 棵不變；原檔備份 {RepaintBackup}\n";
        }

        /// <summary>
        /// 孤立斑點：單獨一格與四周不同的塗層，經雙線性內插會在地面上變成一塊邊緣銳利的菱形貼圖（使用者回報「這甚麼鬼」）。
        /// 每層的權重不超過外圈 16 格（5×5 的外圈）平均的 2.5 倍＋0.05；多出的部分改成周圍的組成。連成一片的區域不受影響。
        /// </summary>
        static int Despeckle(float[,,] maps)
        {
            int h = maps.GetLength(0), wdt = maps.GetLength(1), L = maps.GetLength(2), fixedCount = 0;
            var src = (float[,,])maps.Clone();
            var avg = new float[L];
            for (int i = 0; i < h; i++)
                for (int j = 0; j < wdt; j++)
                {
                    int n = 0; Array.Clear(avg, 0, L);
                    for (int di = -2; di <= 2; di++) for (int dj = -2; dj <= 2; dj++)   // 5×5：兩三格連在一起的小斑點也算
                        {
                            if (Mathf.Abs(di) <= 1 && Mathf.Abs(dj) <= 1) continue;   // 只看外圈，避免相鄰斑點互相撐住
                            int y = i + di, x = j + dj; if (y < 0 || x < 0 || y >= h || x >= wdt) continue;
                            for (int l = 0; l < L; l++) avg[l] += src[y, x, l];
                            n++;
                        }
                    for (int l = 0; l < L; l++) avg[l] /= Mathf.Max(1, n);
                    float removed = 0;
                    for (int l = 0; l < L; l++)
                    {
                        float cap = avg[l] * 2.5f + .05f;
                        if (src[i, j, l] > cap) { removed += src[i, j, l] - cap; maps[i, j, l] = cap; }
                    }
                    if (removed < .1f) { if (removed > 0) for (int l = 0; l < L; l++) maps[i, j, l] = src[i, j, l]; continue; }   // 小差異保留原值，只處理明顯的斑點
                    float sum = 0; for (int l = 0; l < L; l++) sum += avg[l];
                    for (int l = 0; l < L; l++) maps[i, j, l] += removed * (sum > 0 ? avg[l] / sum : (l == 0 ? 1 : 0));
                    fixedCount++;
                }
            return fixedCount;
        }

        /// <summary>
        /// 接縫裙邊：主地形（2049）與外圍（1025）高度解析不同，遠處細節層級切換時接縫偶爾裂開幾個像素看到天空。
        /// 沿邊界放一圈從地面往下 6m 的垂直窄帶（草地貼圖、偏暗），裂縫處只會看到地面顏色。
        /// </summary>
        static void BuildSeamSkirt(Transform root)
        {
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            int n = Mathf.CeilToInt(side * 4 / 2f);
            for (int k = 0; k <= n; k++)
            {
                float s = Mathf.Min(k * 2f, side * 4);
                var p = PerimeterPoint(s);
                // PerimeterPoint 往內縮 0.5m；裙邊放在邊界線上
                p.x = Mathf.Abs(p.x - origin.x) < 1f ? origin.x : Mathf.Abs(p.x - origin.x - side) < 1f ? origin.x + side : p.x;
                p.y = Mathf.Abs(p.y - origin.z) < 1f ? origin.z : Mathf.Abs(p.y - origin.z - side) < 1f ? origin.z + side : p.y;
                float h = TerrainHeight(p.x, p.y);
                verts.Add(new Vector3(p.x, h - .05f, p.y)); verts.Add(new Vector3(p.x, h - 6f, p.y));
                uvs.Add(new Vector2(s / 5.5f, 0)); uvs.Add(new Vector2(s / 5.5f, 1.1f));
                if (k == 0) continue;
                int a = (k - 1) * 2, b = k * 2;
                tris.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1, a, a + 1, b, b, a + 1, b + 1 });   // 雙面
            }
            var mesh = new Mesh { name = "SeamSkirt" };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string meshPath = Folder + "/SeamSkirt.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); EditorUtility.SetDirty(existing); } else AssetDatabase.CreateAsset(mesh, meshPath);
            string matPath = Folder + "/SeamSkirt.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, matPath); }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{PolyHavenFolder}/grass_ground/grass_ground_diff_2k.jpg"));
            material.SetColor("_BaseColor", new Color(.8f, .82f, .68f));
            material.SetFloat("_Smoothness", 0);
            EditorUtility.SetDirty(material);
            var go = new GameObject("Seam Skirt");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>外圍地塊塗層：同一套自然規則；邊界外延續主地形邊緣的道路（漸淡 300m）、河岸泥與焦土（漸淡 30m），河谷底鋪河岸泥。</summary>
        static void PaintTile(Terrain tile)
        {
            var tileData = tile.terrainData; var o = tile.transform.position;
            int res = tileData.alphamapResolution, layers = tileData.terrainLayers.Length;
            var maps = new float[res, res, layers];
            var w = new float[layers];
            int mainRes = alpha.GetLength(0);
            for (int i = 0; i < res; i++)
                for (int j = 0; j < res; j++)
                {
                    float u = j / (float)(res - 1), v = i / (float)(res - 1);
                    float x = o.x + u * side, z = o.z + v * side;
                    var s = Evaluate(x, z);
                    int ax = Mathf.Clamp(Mathf.RoundToInt((s.edge.x - origin.x) / side * (mainRes - 1)), 0, mainRes - 1);
                    int az = Mathf.Clamp(Mathf.RoundToInt((s.edge.y - origin.z) / side * (mainRes - 1)), 0, mainRes - 1);
                    float road = alpha[az, ax, 1] * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(60f, 300f, s.distance));
                    float mud = Mathf.Max(alpha[az, ax, 2] * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(5f, 30f, s.distance)), Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, .95f, s.valley)) * .8f);
                    float burnt = alpha[az, ax, 5] * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(5f, 30f, s.distance));
                    Natural(x, z, tileData.GetInterpolatedNormal(u, v), w);
                    Compose(w, road, mud, burnt, x, z);
                    for (int l = 0; l < layers; l++) maps[i, j, l] = w[l];
                }
            Despeckle(maps);
            tileData.SetAlphamaps(0, 0, maps);
            EditorUtility.SetDirty(tileData);
        }
    }
}
#endif
