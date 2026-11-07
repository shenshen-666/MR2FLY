#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MR2FLY.Environment.Editor
{
    /// <summary>
    /// 河流寫實化：產生可平鋪的水面法線（大波、細紋）與泡沫雜訊，套到河水材質，
    /// 並沿兩岸建立「濕泥帶」網格（貼地、往外淡出），讓水與草地之間有自然過渡。不修改地形資料。
    /// </summary>
    public static class MR2FLYRiverRealismSetup
    {
        const string Folder = "Assets/MR2FLY/Environment/NaturalBattlefield/Water";

        [MenuItem("MR2FLY/Environment/Apply Realistic River")]
        public static void Apply()
        {
            Directory.CreateDirectory(Folder);
            var large = NormalTexture("RiverNormal_Large", 512, 4, 6, 1.2f, 11);
            var fine = NormalTexture("RiverNormal_Fine", 512, 8, 6, 1.6f, 23);
            var foam = FoamTexture("RiverFoam_Noise", 256, 31);

            var river = GameObject.Find("Environment_NaturalBattlefield").transform.Find("River/River Surface");
            var renderer = river.GetComponent<MeshRenderer>();
            var material = renderer.sharedMaterial;
            material.SetTexture("_NormalA", large);
            material.SetTexture("_NormalB", fine);
            material.SetTexture("_FoamTex", foam);
            material.SetVector("_RiverScale", new Vector4(17, 63, 0, 0));
            material.SetFloat("_FlowSpeed", .8f);
            material.SetVector("_NormalTiling", new Vector4(7, 2.2f, 0, 0));
            material.SetFloat("_NormalStrength", .75f);
            material.SetFloat("_WaveHeight", .03f);
            material.SetColor("_ScatterColor", new Color(.16f, .24f, .17f));
            material.SetColor("_ShallowTint", new Color(.70f, .72f, .58f));
            material.SetVector("_Absorption", new Vector4(.55f, .26f, .22f, 0));
            material.SetFloat("_Turbidity", .45f);
            material.SetFloat("_RefractionStrength", .045f);
            material.SetFloat("_Smoothness", .93f);
            material.SetFloat("_ReflectionStrength", 1f);
            material.SetFloat("_FoamDistance", .35f);
            material.SetFloat("_FoamStrength", .55f);
            material.SetFloat("_EdgeFade", .25f);
            EditorUtility.SetDirty(material);

            BuildWetBanks(river);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[MR2FLY] 河流寫實化完成");
        }

        // ───────────────────────── 程序貼圖 ─────────────────────────

        static float[,] Fbm(int size, int baseCells, int octaves, int seed)
        {
            var random = new System.Random(seed);
            var h = new float[size, size];
            float amplitude = 1, total = 0;
            for (int o = 0; o < octaves; o++)
            {
                int cells = baseCells << o;
                var grid = new float[cells, cells];
                for (int y = 0; y < cells; y++) for (int x = 0; x < cells; x++) grid[x, y] = (float)random.NextDouble();
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float fx = (float)x / size * cells, fy = (float)y / size * cells;
                        int x0 = (int)fx, y0 = (int)fy; float tx = fx - x0, ty = fy - y0;
                        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
                        float a = grid[x0 % cells, y0 % cells], b = grid[(x0 + 1) % cells, y0 % cells];
                        float c = grid[x0 % cells, (y0 + 1) % cells], d = grid[(x0 + 1) % cells, (y0 + 1) % cells];
                        h[x, y] += Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty) * amplitude;
                    }
                total += amplitude;
                amplitude *= .5f;
            }
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) h[x, y] /= total;
            return h;
        }

        /// <summary>水面法線：fBm 起伏，沿流向（v）拉長，像被水流拖曳的波紋。</summary>
        static Texture2D NormalTexture(string name, int size, int cells, int octaves, float strength, int seed)
        {
            string path = Folder + "/" + name + ".png";
            var h = Fbm(size, cells, octaves, seed);
            // 沿 v 方向平滑（拉長）
            var s = new float[size, size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0;
                    for (int k = -3; k <= 3; k++) sum += h[x, (y + k + size) % size];
                    s[x, y] = sum / 7f;
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float scale = strength * size / 64f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (s[(x + 1) % size, y] - s[(x + size - 1) % size, y]) * scale;
                    float dy = (s[x, (y + 1) % size] - s[x, (y + size - 1) % size]) * scale;
                    var n = new Vector3(-dx, -dy, 1).normalized;
                    texture.SetPixel(x, y, new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1));
                }
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D FoamTexture(string name, int size, int seed)
        {
            string path = Folder + "/" + name + ".png";
            var h = Fbm(size, 8, 5, seed);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = Mathf.SmoothStep(.35f, .75f, h[x, y]);
                    texture.SetPixel(x, y, new Color(v, v, v, 1));
                }
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ───────────────────────── 兩岸濕泥帶 ─────────────────────────

        /// <summary>
        /// 由河面網格每一排的兩端點，往岸上延伸 3.5m、往水下延伸 1.5m 建帶狀網格，貼合地形高度；
        /// 頂點色 alpha：水邊 1 → 岸上 0，交給 Wet Bank shader 畫濕泥並淡出到草地。
        /// </summary>
        static void BuildWetBanks(Transform river)
        {
            var old = river.parent.Find("River Wet Banks");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var mesh = river.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            var uv = mesh.uv;
            // 每排同一個 uv.y；找出每排最左（uv.x=0）與最右（uv.x=1）的頂點
            var rows = Enumerable.Range(0, v.Length).GroupBy(i => Mathf.RoundToInt(uv[i].y * 1000))
                .OrderBy(g => g.Key).Select(g => (left: g.OrderBy(i => uv[i].x).First(), right: g.OrderBy(i => uv[i].x).Last())).ToArray();
            var terrain = Terrain.activeTerrain;
            float Ground(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;
            float[] across = { -1.5f, -.6f, 0f, .5f, 1.1f, 1.8f };            // 公尺：負值在水下、正值在岸上
            float[] alpha = { .9f, 1f, 1f, .85f, .45f, 0f };
            const float wetHeight = .8f;                                        // 只畫水位以上 0.8m 內（陡岸不往上爬）
            var verts = new System.Collections.Generic.List<Vector3>();
            var colors = new System.Collections.Generic.List<Color>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();
            float along = 0;
            Vector3 previous = Vector3.zero;
            foreach (int side in new[] { 0, 1 })
            {
                along = 0;
                int start = verts.Count;
                for (int r = 0; r < rows.Length; r++)
                {
                    var edge = river.TransformPoint(v[side == 0 ? rows[r].left : rows[r].right]);
                    var other = river.TransformPoint(v[side == 0 ? rows[r].right : rows[r].left]);
                    Vector3 outward = edge - other; outward.y = 0; outward.Normalize();
                    if (r > 0) along += Vector3.Distance(edge, previous);
                    previous = edge;
                    for (int k = 0; k < across.Length; k++)
                    {
                        var p = edge + outward * across[k];
                        float ground = Ground(p);
                        p.y = across[k] < 0 ? Mathf.Min(ground, edge.y - .05f) + .02f : ground + .025f;
                        verts.Add(p);
                        float above = p.y - edge.y;
                        colors.Add(new Color(1, 1, 1, alpha[k] * Mathf.Clamp01(1f - above / wetHeight)));
                        uvs.Add(new Vector2(across[k], along));
                    }
                }
                int width = across.Length;
                for (int r = 0; r < rows.Length - 1; r++)
                    for (int k = 0; k < width - 1; k++)
                    {
                        int a = start + r * width + k, b = a + 1, c = a + width, d = c + 1;
                        if (side == 0) { tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d); }
                        else { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
                    }
            }
            var bank = new Mesh { name = "River Wet Banks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            bank.SetVertices(verts); bank.SetColors(colors); bank.SetUVs(0, uvs); bank.SetTriangles(tris, 0);
            bank.RecalculateNormals(); bank.RecalculateBounds();
            AssetDatabase.CreateAsset(bank, Folder + "/RiverWetBanks.asset");

            var go = new GameObject("River Wet Banks");
            go.transform.SetParent(river.parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = bank;
            var mr = go.AddComponent<MeshRenderer>();
            string matPath = Folder + "/RiverWetBank.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("MR2FLY/URP/Wet Bank")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.SetTexture("_NoiseTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/RiverFoam_Noise.png"));
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
#endif
