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
    /// 自製天然素材（Blender 5.2 用 MCP 製作的低面數模型＋真實貼圖）：石頭、岩壁、倒木、樹樁、樹枝、灌木、草叢、野花、蘑菇，各 5 種。
    /// 建立材質與 Prefab，並把場景裡原本的 Ultimate Nature Starter／Kenney 天然素材逐一換掉：
    /// 位置與朝向沿用、大小對齊原物件、重新貼地（峽谷修整後浮空的也一併處理）。
    /// </summary>
    public static class MR2FLYNaturalPropsSetup
    {
        public const string Root = "Assets/MR2FLY/Environment/NaturalProps";
        const string PolyHaven = "Assets/MR2FLY/Environment/SourceAssets/PolyHaven";
        const string Inner = "Assets/InnerverseInteractive/Ultimate Nature – Starter/Environment";
        const string Kenney = "Assets/MR2FLY/Environment/NaturalBattlefieldV2/Prefabs";

        public enum Kind { Rock, Cliff, Log, Stump, Branch, Bush, Grass, Flowers, Mushrooms }

        /// <summary>舊素材 → 新種類。</summary>
        public static readonly Dictionary<string, Kind> Replace = new Dictionary<string, Kind>
        {
            [$"{Inner}/Rocks/Forest/Prefabs/UNS_Standard_Rock_01.prefab"] = Kind.Rock, [$"{Inner}/Rocks/Forest/Prefabs/UNS_Standard_Rock_02.prefab"] = Kind.Rock,
            [$"{Inner}/Rocks/Forest/Prefabs/UNS_Standard_Rock_03.prefab"] = Kind.Rock, [$"{Inner}/Rocks/Forest/Prefabs/UNS_Standard_Rock_04.prefab"] = Kind.Rock,
            [$"{Inner}/Rocks/Forest/Prefabs/UNS_Standard_Rock_05.prefab"] = Kind.Rock,
            [$"{Inner}/Rocks/River/Prefabs/UNS_Tiny_Rock_01.prefab"] = Kind.Rock, [$"{Inner}/Rocks/River/Prefabs/UNS_Tiny_Rock_02.prefab"] = Kind.Rock,
            [$"{Inner}/Rocks/River/Prefabs/UNS_Tiny_Rock_03.prefab"] = Kind.Rock, [$"{Inner}/Rocks/River/Prefabs/UNS_Tiny_Rock_04.prefab"] = Kind.Rock,
            [$"{Inner}/Rocks/River/Prefabs/UNS_Tiny_Rock_05.prefab"] = Kind.Rock,
            [$"{Inner}/Rocks/Cliffs/Prefabs/UNS_Rock_Cliff_01.prefab"] = Kind.Cliff, [$"{Inner}/Rocks/Cliffs/Prefabs/UNS_Rock_Cliff_02.prefab"] = Kind.Cliff,
            [$"{Inner}/Rocks/Cliffs/Prefabs/UNS_Rock_Cliff_03.prefab"] = Kind.Cliff, [$"{Inner}/Rocks/Cliffs/Prefabs/UNS_Rock_Cliff_04.prefab"] = Kind.Cliff,
            [$"{Inner}/Rocks/Cliffs/Prefabs/UNS_Rock_Cliff_05.prefab"] = Kind.Cliff,
            [$"{Inner}/Props/Logs/Prefabs/UNS_Log.prefab"] = Kind.Log, [$"{Inner}/Props/Logs/Prefabs/UNS_Stump.prefab"] = Kind.Stump,
            [$"{Inner}/Props/Branches/Prefabs/UNS_Branch.prefab"] = Kind.Branch,
            [$"{Inner}/Vegetation/Bushes/Prefabs/UNS_Bush.prefab"] = Kind.Bush, [$"{Inner}/Vegetation/Grass/Prefabs/UNS_Grass.prefab"] = Kind.Grass,
            [$"{Inner}/Vegetation/Flowers/Prefabs/UNS_Flower.prefab"] = Kind.Flowers, [$"{Inner}/Vegetation/Mushrooms/Prefabs/UNS_Mushroom_Patch.prefab"] = Kind.Mushrooms,
            [$"{Kenney}/KenneyNature_log.prefab"] = Kind.Log, [$"{Kenney}/KenneyNature_log_large.prefab"] = Kind.Log,
            [$"{Kenney}/KenneyNature_stump_old.prefab"] = Kind.Stump, [$"{Kenney}/KenneyNature_stump_oldTall.prefab"] = Kind.Stump,
        };

        static string ModelName(Kind k) => k == Kind.Flowers ? "Flowers" : k == Kind.Mushrooms ? "Mushrooms" : k.ToString();
        public static string PrefabPath(Kind k, int i) => $"{Root}/Prefabs/{ModelName(k)}_{i + 1:00}.prefab";

        // ───────── 材質 ─────────

        struct MatSpec { public string name, diffuse, normal; public Color tint; public float smooth; public bool cutout, triplanar; }
        static readonly MatSpec[] Mats =
        {
            new MatSpec { name = "M_Rock", diffuse = $"{PolyHaven}/rock_boulder_dry/rock_boulder_dry_diff_2k.jpg", normal = $"{PolyHaven}/rock_boulder_dry/rock_boulder_dry_nor_gl_2k.jpg", tint = new Color(.62f, .61f, .58f), smooth = .12f, triplanar = true },
            new MatSpec { name = "M_LichenRock", diffuse = $"{PolyHaven}/lichen_rock/lichen_rock_diff_2k.jpg", normal = $"{PolyHaven}/lichen_rock/lichen_rock_nor_gl_2k.jpg", tint = new Color(.66f, .72f, .7f), smooth = .1f, triplanar = true },
            new MatSpec { name = "M_Bark", diffuse = $"{PolyHaven}/pine_bark/pine_bark_diff_2k.jpg", normal = $"{PolyHaven}/pine_bark/pine_bark_nor_gl_2k.jpg", tint = new Color(.6f, .56f, .54f), smooth = .08f },
            new MatSpec { name = "M_BarkDark", diffuse = $"{PolyHaven}/bark_brown_02/bark_brown_02_diff_2k.jpg", normal = $"{PolyHaven}/bark_brown_02/bark_brown_02_nor_gl_2k.jpg", tint = new Color(.66f, .64f, .62f), smooth = .06f },
            new MatSpec { name = "M_BarkCharred", diffuse = $"{PolyHaven}/bark_brown_02/bark_brown_02_diff_2k.jpg", normal = $"{PolyHaven}/bark_brown_02/bark_brown_02_nor_gl_2k.jpg", tint = new Color(.2f, .18f, .16f), smooth = .05f },
            new MatSpec { name = "M_WoodEnd", diffuse = $"{Root}/Textures/WoodEnd_Rings.png", tint = new Color(.78f, .75f, .7f), smooth = .1f },
            new MatSpec { name = "M_WoodEndCharred", diffuse = $"{Root}/Textures/WoodEnd_Rings.png", tint = new Color(.16f, .14f, .12f), smooth = .05f },
            new MatSpec { name = "M_Leaves", diffuse = $"{Root}/Textures/Leaves_Atlas.png", tint = new Color(.82f, .86f, .78f), smooth = .18f, cutout = true },
            new MatSpec { name = "M_Grass", diffuse = $"{Root}/Textures/Grass_Atlas.png", tint = new Color(.88f, .9f, .84f), smooth = .1f, cutout = true },
            new MatSpec { name = "M_Flowers", diffuse = $"{Root}/Textures/Flowers_Atlas.png", tint = Color.white, smooth = .1f, cutout = true },
            new MatSpec { name = "M_MushroomCapBrown", tint = new Color(.4f, .25f, .14f), smooth = .35f },
            new MatSpec { name = "M_MushroomCapRed", tint = new Color(.58f, .16f, .08f), smooth = .45f },
            new MatSpec { name = "M_MushroomCapPale", tint = new Color(.8f, .74f, .62f), smooth = .3f },
            new MatSpec { name = "M_MushroomStem", tint = new Color(.84f, .8f, .7f), smooth = .2f },
        };

        static Dictionary<string, Material> BuildMaterials()
        {
            Directory.CreateDirectory($"{Root}/Materials");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var result = new Dictionary<string, Material>();
            foreach (var spec in Mats)
            {
                string path = $"{Root}/Materials/{spec.name}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                m.shader = spec.triplanar ? AssetDatabase.LoadAssetAtPath<Shader>($"{Root}/MR2FLY_TriplanarRock.shader") : shader;
                if (spec.diffuse != null) m.SetTexture("_BaseMap", Texture(spec.diffuse, false, spec.cutout));
                if (spec.normal != null) { m.SetTexture("_BumpMap", Texture(spec.normal, true, false)); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", .9f); }
                m.SetColor("_BaseColor", spec.tint);
                m.SetFloat("_Smoothness", spec.smooth);
                if (spec.triplanar) { m.SetFloat("_Tiling", 2.6f); m.SetFloat("_MossAmount", spec.name == "M_LichenRock" ? .45f : .3f); m.SetColor("_MossColor", new Color(.30f, .34f, .20f)); }
                m.SetFloat("_Metallic", 0);
                if (spec.cutout)
                {
                    m.SetFloat("_AlphaClip", 1); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cutoff", .42f);
                    m.SetFloat("_Cull", (float)CullMode.Off);   // 雙面
                    m.renderQueue = (int)RenderQueue.AlphaTest;
                }
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                result[spec.name] = m;
            }
            AssetDatabase.SaveAssets();
            return result;
        }

        static Texture2D Texture(string path, bool normal, bool alpha)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
            bool changed = false;
            void Set<T>(T now, T want, Action<T> apply) { if (!EqualityComparer<T>.Default.Equals(now, want)) { apply(want); changed = true; } }
            Set(importer.textureType, normal ? TextureImporterType.NormalMap : TextureImporterType.Default, v => importer.textureType = v);
            Set(importer.maxTextureSize, normal ? 1024 : (alpha ? 1024 : 2048), v => importer.maxTextureSize = v);
            Set(importer.anisoLevel, 4, v => importer.anisoLevel = v);
            if (alpha) { Set(importer.alphaIsTransparency, true, v => importer.alphaIsTransparency = v); Set(importer.mipMapsPreserveCoverage, true, v => importer.mipMapsPreserveCoverage = v); Set(importer.alphaTestReferenceValue, .42f, v => importer.alphaTestReferenceValue = v); }
            if (changed) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ───────── Prefab ─────────

        static string BuildPrefabs(Dictionary<string, Material> mats)
        {
            Directory.CreateDirectory($"{Root}/Prefabs");
            var report = new StringBuilder();
            foreach (Kind k in Enum.GetValues(typeof(Kind)))
                for (int i = 0; i < 5; i++)
                {
                    string model = $"{Root}/Models/{ModelName(k)}_{i + 1:00}.fbx";
                    var importer = (ModelImporter)AssetImporter.GetAtPath(model) ?? throw new FileNotFoundException(model);
                    importer.importNormals = ModelImporterNormals.Import;
                    importer.importAnimation = false; importer.animationType = ModelImporterAnimationType.None;
                    importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                    importer.addCollider = false;
                    foreach (var pair in mats) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
                    importer.SaveAndReimport();
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>(model);
                    var root = new GameObject($"{ModelName(k)}_{i + 1:00}");
                    var body = (GameObject)PrefabUtility.InstantiatePrefab(source);
                    body.transform.SetParent(root.transform, false);
                    var renderers = root.GetComponentsInChildren<Renderer>();
                    bool foliage = k == Kind.Bush || k == Kind.Grass || k == Kind.Flowers;
                    foreach (var r in renderers)
                    {
                        r.shadowCastingMode = k == Kind.Grass || k == Kind.Flowers || k == Kind.Mushrooms || k == Kind.Branch ? ShadowCastingMode.Off : ShadowCastingMode.On;
                        r.lightProbeUsage = LightProbeUsage.BlendProbes;
                        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                    // 遠處自動隱藏（依物件大小決定），樹木以外的天然小物不需要畫到很遠
                    float cull = k switch { Kind.Cliff => .004f, Kind.Rock => .012f, Kind.Log => .014f, Kind.Stump => .016f, Kind.Bush => .014f, Kind.Branch => .02f, _ => .03f };
                    var lod = root.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(cull, renderers) });
                    lod.fadeMode = foliage ? LODFadeMode.CrossFade : LODFadeMode.None;
                    lod.RecalculateBounds();
                    if (k == Kind.Rock || k == Kind.Cliff || k == Kind.Log || k == Kind.Stump)
                        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                        {
                            var col = mf.gameObject.AddComponent<MeshCollider>();
                            col.sharedMesh = mf.sharedMesh; col.convex = k != Kind.Cliff;
                        }
                    GameObjectUtility.SetStaticEditorFlags(root, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                    foreach (Transform t in root.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
                    int tris = root.GetComponentsInChildren<MeshFilter>().Sum(m => m.sharedMesh != null ? m.sharedMesh.triangles.Length / 3 : 0);
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(k, i));
                    Object.DestroyImmediate(root);
                    report.Append($"{ModelName(k)}_{i + 1:00}（{tris} 三角形） ");
                }
            return report.ToString();
        }

        // ───────── 場景替換 ─────────

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static float Ground(Vector3 p, out Vector3 normal)
        {
            normal = Vector3.up;
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 400f, Vector3.down, 1200f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (hit.collider is TerrainCollider) { normal = hit.normal; return hit.point.y; }
            var t = Terrain.activeTerrain; return t.SampleHeight(p) + t.transform.position.y;
        }

        /// <summary>
        /// 植物類改用真實尺寸：舊素材的外框把草叢、蘑菇算得太大（草叢 3～4m、蘑菇 1m）。
        /// 草叢 0.6～1.3m、野花 0.5～0.7m、灌木最高 2.6m、蘑菇叢約 0.3m；底部維持貼地。
        /// </summary>
        public static string RescaleFoliage()
        {
            var report = new StringBuilder(); int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
                string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) ?? "";
                if (!path.StartsWith($"{Root}/Prefabs/")) continue;
                string file = Path.GetFileNameWithoutExtension(path);
                var b = RendererBounds(t.gameObject); float baseY = b.min.y; float h = b.size.y / Mathf.Max(.001f, t.localScale.y);
                float rnd = Mathf.Abs(Mathf.Sin(t.position.x * 12.9898f + t.position.z * 78.233f)) % 1f;
                float target;
                if (file.StartsWith("Grass_")) target = Mathf.Lerp(.6f, 1.3f, rnd);
                else if (file.StartsWith("Flowers_")) target = Mathf.Lerp(.5f, .7f, rnd);
                else if (file.StartsWith("Mushrooms_")) target = Mathf.Lerp(.22f, .38f, rnd);
                else if (file.StartsWith("Bush_")) { float now = b.size.y; target = Mathf.Min(now, Mathf.Lerp(1.6f, 2.6f, rnd)); }
                else continue;
                float s = target / Mathf.Max(.001f, h);
                Undo.RecordObject(t, "rescale foliage");
                t.localScale = Vector3.one * s;
                Physics.SyncTransforms();
                var nb = RendererBounds(t.gameObject);
                t.position += Vector3.up * (baseY - nb.min.y);
                n++;
            }
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            return $"植物類改為真實尺寸：{n} 個";
        }

        [MenuItem("MR2FLY/Environment/Replace Natural Props (自製天然素材替換)")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請在 Edit Mode 執行。");
            var report = new StringBuilder($"{DateTime.Now} 自製天然素材替換\n");
            var mats = BuildMaterials();
            report.AppendLine("Prefab：" + BuildPrefabs(mats));
            var prefabs = Enum.GetValues(typeof(Kind)).Cast<Kind>().ToDictionary(k => k, k => Enumerable.Range(0, 5).Select(i => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(k, i))).ToArray());
            var sizes = prefabs.ToDictionary(p => p.Key, p => p.Value.Select(g => { var i = (GameObject)PrefabUtility.InstantiatePrefab(g); var b = RendererBounds(i); Object.DestroyImmediate(i); return b.size; }).ToArray());

            var roots = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject) && Replace.ContainsKey(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject) ?? ""))
                .Select(t => t.gameObject).ToList();
            // 早期腳本直接複製出來的一般物件（不是 Prefab 實例）：依名稱對應到同一張表
            string ByName(string n) => Replace.Keys.FirstOrDefault(k => n.StartsWith(Path.GetFileNameWithoutExtension(k).TrimEnd('0', '1', '2', '3', '4', '5')));
            var loose = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => !PrefabUtility.IsPartOfAnyPrefab(t.gameObject) && t.GetComponent<LODGroup>() != null && ByName(t.name) != null && !t.name.Contains("Spruce"))
                .Select(t => t.gameObject).ToList();
            var looseSource = loose.ToDictionary(g => g, g => ByName(g.name));
            roots.AddRange(loose);
            var counts = new Dictionary<Kind, int>(); int regrounded = 0, charred = 0;
            Physics.SyncTransforms();
            foreach (var old in roots)
            {
                string oldPath = looseSource.TryGetValue(old, out var byName) ? byName : PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(old);
                var kind = Replace[oldPath];
                var ob = RendererBounds(old);
                var pos = old.transform.position;
                int variant = Mathf.Abs((Mathf.RoundToInt(pos.x * 7.3f) * 73856093) ^ (Mathf.RoundToInt(pos.z * 3.1f) * 19349663) ^ old.name.GetHashCode()) % 5;
                var size = sizes[kind][variant];
                // 大小：三軸平均比例，比例不變，不壓扁貼圖
                float scale = (ob.size.x + ob.size.y + ob.size.z) / Mathf.Max(.01f, size.x + size.y + size.z);
                scale = Mathf.Clamp(scale, .25f, 8f);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[kind][variant], old.transform.parent);
                go.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
                go.name = old.name.Replace(Path.GetFileNameWithoutExtension(oldPath), go.name);
                go.SetActive(old.activeSelf);
                float yaw = old.transform.eulerAngles.y + variant * 37f;
                // 貼地：原本離地面 1m 內的維持原基準高度，懸空的（峽谷修整後）改貼到現在的地面
                float ground = Ground(pos, out var normal);
                float baseY = ob.min.y;
                if (baseY - ground > 1f || baseY < ground - 3f) { baseY = ground; regrounded++; }
                var rot = Quaternion.Euler(0, yaw, 0);
                if (kind == Kind.Log || kind == Kind.Branch || kind == Kind.Stump || kind == Kind.Rock)
                    rot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), kind == Kind.Rock ? .5f : .85f) * rot;   // 沿坡面躺
                go.transform.SetPositionAndRotation(new Vector3(pos.x, 0, pos.z), rot);
                go.transform.localScale = Vector3.one * scale * (old.transform.lossyScale.x > 0 ? 1 : 1);
                Physics.SyncTransforms();
                var nb = RendererBounds(go);
                float sink = kind switch { Kind.Rock => .14f, Kind.Cliff => .1f, Kind.Stump => .06f, Kind.Log => .1f, Kind.Branch => .15f, _ => .02f } * nb.size.y;
                go.transform.position += Vector3.up * (baseY - nb.min.y - sink);
                // 炸毀殘骸：焦黑材質；物理／導航元件沿用
                bool wasCharred = old.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterials.Any(m => m != null && m.name.StartsWith("Charred")));
                if (wasCharred)
                {
                    foreach (var r in go.GetComponentsInChildren<Renderer>())
                        r.sharedMaterials = r.sharedMaterials.Select(m => m == mats["M_Bark"] || m == mats["M_BarkDark"] ? mats["M_BarkCharred"] : m == mats["M_WoodEnd"] ? mats["M_WoodEndCharred"] : m).ToArray();
                    charred++;
                }
                foreach (var c in old.GetComponents<Component>())
                {
                    if (c is Transform || c is LODGroup) continue;
                    if (c is Unity.AI.Navigation.NavMeshModifier || c is Rigidbody)
                    {
                        var copy = go.GetComponent(c.GetType()) ?? go.AddComponent(c.GetType());
                        EditorUtility.CopySerialized(c, copy);
                    }
                }
                Undo.RegisterCreatedObjectUndo(go, "replace natural prop");
                Undo.DestroyObjectImmediate(old);
                counts.TryGetValue(kind, out int n); counts[kind] = n + 1;
            }
            report.AppendLine("替換：" + string.Join("、", counts.Select(c => $"{c.Key} {c.Value}")) + $"；重新貼地 {regrounded}；焦黑殘骸 {charred}");
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/NaturalProps-Replace.txt", report.ToString());
            return report.ToString();
        }
    }
}
#endif
