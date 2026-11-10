#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 任務目標改用 Quantum 寫實角色（Blender 減面後的 QuantumTarget.fbx），做出四種從空中可辨認的外貌：
    /// 以「鴨舌帽有無」「防彈背心有無」「襯衫／長褲顏色」組合區分。
    /// 貼圖放在 Quantum/Textures（從 Fab 下載的 PBR 貼圖）；沒有貼圖時先用接近原色的純色材質。
    /// 只改 Target0~3 的外貌 Prefab、外貌設定與照片，不動場景。
    /// </summary>
    public static class MR2FLYQuantumTargetSetup
    {
        const string Root = "Assets/MR2FLY/NPC/Quantum";
        const string Model = Root + "/QuantumTarget.fbx";
        const string Textures = Root + "/Textures";
        const string Materials = Root + "/Materials";
        const string Appearances = "Assets/MR2FLY/NPC/Generated/Appearances";
        const string Controller = "Assets/MR2FLY/NPC/Generated/CampNpc.controller";

        /// <summary>材質名稱 → 貼圖關鍵字、沒有貼圖時的底色。</summary>
        static readonly (string material, string key, Color fallback)[] Parts =
        {
            ("M_Bulletproof_Light", "Bulletproof", new Color(.55f, .50f, .40f)),
            ("M_Cap", "Cap", new Color(.58f, .52f, .42f)),
            ("M_Drops_Tactical", "Drops", new Color(.30f, .33f, .24f)),
            ("M_Eyeball", "Eyeball", new Color(.35f, .26f, .20f)),
            ("M_Sclera", "Sclera", new Color(.92f, .90f, .88f)),
            ("M_Eyelashesh", "Eyelashesh", new Color(.08f, .06f, .05f)),
            ("M_Head", "T_Head_", new Color(.74f, .58f, .48f)),
            ("M_Quantum_Head", "T_Head_", new Color(.74f, .58f, .48f)),
            ("M_Quantum_Arms", "Quantum_Basemesh_Arms", new Color(.74f, .58f, .48f)),
            ("M_Quantum_Body", "T_Body_", new Color(.74f, .58f, .48f)),
            ("M_Holster_Hard", "Holster", new Color(.10f, .10f, .10f)),
            ("M_Pistol", "Pistol_", new Color(.08f, .08f, .08f)),
            ("M_Jeans", "Jeans", new Color(.24f, .31f, .44f)),
            ("M_Shirt_RolledUp", "Shirt_RolledUp", new Color(.20f, .27f, .38f)),
            ("M_Patches", "Patches", new Color(.40f, .40f, .38f)),
        };

        /// <summary>四種目標：名稱、特徵、戴帽、背心、腿掛槍套、腰包、襯衫色、長褲色（null＝原色）。</summary>
        static readonly (string name, string traits, bool cap, bool vest, bool holster, bool pouch, Color? shirt, Color? pants)[] Variants =
        {
            ("鴨舌帽背心兵", "米色鴨舌帽 ＋ 米色防彈背心 ＋ 藍色牛仔褲", true, true, true, true, null, new Color(.17f, .23f, .36f)),
            ("無帽背心兵", "無帽短髮 ＋ 防彈背心 ＋ 卡其色長褲", false, true, false, true, new Color(.33f, .36f, .24f), new Color(.46f, .41f, .30f)),
            ("鴨舌帽便衣", "米色鴨舌帽 ＋ 藍色捲袖襯衫（無背心）＋ 米色長褲 ＋ 腿掛槍套", true, false, true, false, null, null),
            ("無帽便衣", "無帽短髮 ＋ 深灰襯衫（無背心）＋ 黑色長褲", false, false, false, false, new Color(.22f, .22f, .23f), new Color(.12f, .12f, .13f)),
        };

        [MenuItem("MR2FLY/NPC/Build Quantum Mission Targets (4 Appearances)")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請在 Edit Mode 執行。");
            Directory.CreateDirectory(Materials);
            AssetDatabase.Refresh();
            var report = new StringBuilder();
            var baseMaterials = Parts.ToDictionary(p => p.material, p => BuildMaterial(p.material, p.key, p.fallback, null, report));
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            for (int i = 0; i < Variants.Length; i++)
            {
                var v = Variants[i];
                var prefabPath = $"{Appearances}/Target{i}.prefab";
                var target = PrefabUtility.LoadPrefabContents(prefabPath);
                var duty = target.GetComponent<MR2FLYNpcDutyAgent>();
                var old = target.transform.Find("Visual");
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                visual.name = "Visual";
                visual.transform.SetParent(target.transform, false);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one * .97f;   // 約 1.78m，與營區其他人身高一致
                var animator = visual.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                foreach (var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    string n = renderer.name;
                    bool show = n switch
                    {
                        "Cap" or "SKM_Patch_Flag_Cap" => v.cap,
                        "Bulletproof" or "SKM_Patch_Back" => v.vest,
                        "Holster_Hard" or "Pistol_Leg" => v.holster,
                        "Drops_1" => v.pouch,
                        _ => true,
                    };
                    renderer.gameObject.SetActive(show);
                    renderer.updateWhenOffscreen = false;
                    var mats = renderer.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        string key = mats[m] != null && mats[m].name.StartsWith("M_") ? mats[m].name : MaterialNameFor(n, m);
                        if (!baseMaterials.TryGetValue(key, out var mat)) continue;
                        if (key == "M_Shirt_RolledUp" && v.shirt.HasValue) mat = Recolored(key, v.shirt.Value, i, report);
                        if (key == "M_Jeans" && v.pants.HasValue) mat = Recolored(key, v.pants.Value, i, report);
                        mats[m] = mat;
                    }
                    renderer.sharedMaterials = mats;
                }
                var settings = new SerializedObject(duty);
                settings.FindProperty("animator").objectReferenceValue = animator;
                settings.FindProperty("carriedProp").objectReferenceValue = null;
                settings.ApplyModifiedPropertiesWithoutUndo();
                if (old != null) Object.DestroyImmediate(old.gameObject);
                PrefabUtility.SaveAsPrefabAsset(target, prefabPath);
                PrefabUtility.UnloadPrefabContents(target);

                var profile = AssetDatabase.LoadAssetAtPath<MR2FLYNpcAppearance>($"{Appearances}/Target{i}.asset");
                var config = new SerializedObject(profile);
                config.FindProperty("displayName").stringValue = v.name;
                config.FindProperty("visualTraits").stringValue = v.traits;
                config.ApplyModifiedPropertiesWithoutUndo();
                report.AppendLine($"Target{i}「{v.name}」：{v.traits}");
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/NPC-QuantumTargets.txt", DateTime.Now + " PASS\n" + report);
            Debug.Log("[MR2FLY] Quantum 任務目標完成\n" + report);
        }

        /// <summary>FBX 未匯入材質時，依網格名稱推回原材質名稱。</summary>
        static string MaterialNameFor(string mesh, int slot) => mesh switch
        {
            "Bulletproof" => "M_Bulletproof_Light",
            "Cap" => "M_Cap",
            "Drops_1" => "M_Drops_Tactical",
            "Eye" => slot == 0 ? "M_Eyeball" : "M_Sclera",
            "Eyelashes" => "M_Eyelashesh",
            "HeadMesh" => "M_Head",
            "Holster_Hard" => "M_Holster_Hard",
            "Jeans_Tactic" => "M_Jeans",
            "Pistol_Leg" => "M_Pistol",
            "Quantum_Arms" => slot == 0 ? "M_Quantum_Head" : slot == 1 ? "M_Quantum_Arms" : "M_Quantum_Body",
            "Shirt_RolledUp" => "M_Shirt_RolledUp",
            "SKM_Patch_Back" or "SKM_Patch_Flag_Cap" => "M_Patches",
            _ => "",
        };

        static Texture2D Find(string key, string kind)
        {
            if (!AssetDatabase.IsValidFolder(Textures)) return null;
            var guid = AssetDatabase.FindAssets("t:Texture2D", new[] { Textures })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).Contains(key) && Path.GetFileName(p).Contains(kind))
                .OrderBy(p => p.Length).FirstOrDefault();
            return guid != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(guid) : null;
        }

        static Material BuildMaterial(string name, string key, Color fallback, Texture2D overrideBase, StringBuilder report)
        {
            string path = $"{Materials}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            var baseMap = overrideBase != null ? overrideBase : Find(key, "BaseColor");
            var normal = Find(key, "Unity_Normal");
            var metal = Find(key, "MetallicSmoothness");
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", baseMap != null ? Color.white : fallback);
            if (normal != null)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal));
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; importer.SaveAndReimport(); }
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (metal != null)
            {
                // 金屬／光滑度是資料貼圖，不做 sRGB 轉換
                var metalImporter = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(metal));
                if (metalImporter.sRGBTexture) { metalImporter.sRGBTexture = false; metalImporter.SaveAndReimport(); }
                mat.SetTexture("_MetallicGlossMap", metal);
                mat.SetFloat("_Smoothness", 1f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else { mat.SetFloat("_Metallic", 0f); mat.SetFloat("_Smoothness", .25f); }
            // 睫毛需要透明裁切
            if (name == "M_Eyelashesh") { mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", .4f); mat.EnableKeyword("_ALPHATEST_ON"); }
            EditorUtility.SetDirty(mat);
            if (overrideBase == null) report.AppendLine($"材質 {name}：{(baseMap != null ? "貼圖" : "純色（尚無貼圖）")}");
            return mat;
        }

        /// <summary>改衣服顏色：有貼圖時保留布料明暗細節、只換色相；沒有貼圖時直接用新底色。</summary>
        static Material Recolored(string source, Color color, int variant, StringBuilder report)
        {
            var part = Parts.First(p => p.material == source);
            string name = $"{source}_T{variant}";
            var baseMap = Find(part.key, "BaseColor");
            Texture2D recolor = null;
            if (baseMap != null)
            {
                string src = AssetDatabase.GetAssetPath(baseMap);
                string dst = $"{Materials}/{name}_BaseColor.png";
                var tex = new Texture2D(2, 2);
                tex.LoadImage(File.ReadAllBytes(src));
                var pixels = tex.GetPixels32();
                // 長褲貼圖上方 28% 是鞋子、皮帶與金屬扣（UV 由下往上排），保持原色只換褲子布料
                int keepFromRow = source == "M_Jeans" ? Mathf.RoundToInt(tex.height * .715f) : tex.height;
                bool Recolor(int i) => i / tex.width < keepFromRow;
                float mean = 0; int counted = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (!Recolor(i)) continue;
                    mean += (pixels[i].r * .299f + pixels[i].g * .587f + pixels[i].b * .114f) / 255f;
                    counted++;
                }
                mean /= Mathf.Max(1, counted);
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (!Recolor(i)) continue;
                    float l = (pixels[i].r * .299f + pixels[i].g * .587f + pixels[i].b * .114f) / 255f;
                    float k = Mathf.Clamp(l / Mathf.Max(.05f, mean), 0f, 2.2f);   // 以平均亮度為基準，保留縫線、皺褶的明暗
                    var c = color * k;
                    pixels[i] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), pixels[i].a / 255f);
                }
                tex.SetPixels32(pixels);
                File.WriteAllBytes(dst, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
                recolor = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            }
            var mat = BuildMaterial(name, part.key, color, recolor, report);
            if (recolor == null) mat.SetColor("_BaseColor", color);
            return mat;
        }

        /// <summary>
        /// 部署畫面的目標照片：在 Play Mode 生成四種外貌、讓待機動作實際播放約 1 秒後拍照
        /// （Edit Mode 取樣 Humanoid 動作對這副 UE 骨架不可靠，會背對鏡頭、姿勢錯誤）。鏡頭參數與舊流程相同。
        /// </summary>
        [MenuItem("MR2FLY/NPC/Capture Quantum Target Portraits (Play Mode)")]
        public static void CapturePortraits()
        {
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("請先進入 Play Mode：照片要用實際播放中的待機動作。");
            var shots = new (GameObject actor, string png)[Variants.Length];
            for (int i = 0; i < Variants.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Appearances}/Target{i}.prefab");
                var actor = Object.Instantiate(prefab.transform.Find("Visual").gameObject, new Vector3(i * 20f, 250f, 0f), Quaternion.identity);
                foreach (var part in actor.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = 31;
                actor.GetComponent<Animator>().Play("Idle", 0, .4f);   // 控制器預設狀態不是待機，明確指定
                shots[i] = (actor, $"{Appearances}/Target{i}.png");
            }
            double at = EditorApplication.timeSinceStartup + 1.2;
            void Tick()
            {
                if (EditorApplication.timeSinceStartup < at) return;
                EditorApplication.update -= Tick;
                var camera = new GameObject("Temporary Portrait Camera", typeof(Camera)).GetComponent<Camera>();
                camera.fieldOfView = 28;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.13f, .17f, .19f);
                camera.cullingMask = 1 << 31;
                var light = new GameObject("Temporary Portrait Light", typeof(Light)).GetComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                light.transform.rotation = Quaternion.Euler(35, -140, 0);
                light.cullingMask = 1 << 31;
                var rt = new RenderTexture(420, 560, 24);
                camera.targetTexture = rt;
                foreach (var (actor, png) in shots)
                {
                    foreach (var other in shots) other.actor.SetActive(other.actor == actor);
                    camera.transform.position = actor.transform.position + new Vector3(3.4f, 1.7f, 2.8f);
                    camera.transform.LookAt(actor.transform.position + Vector3.up * .98f);
                    camera.Render();
                    RenderTexture.active = rt;
                    var image = new Texture2D(420, 560, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0, 0, 420, 560), 0, 0);
                    image.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(png, image.EncodeToPNG());
                    Object.DestroyImmediate(image);
                }
                camera.targetTexture = null;
                Object.Destroy(rt);
                Object.Destroy(camera.gameObject);
                Object.Destroy(light.gameObject);
                foreach (var shot in shots) Object.Destroy(shot.actor);
                foreach (var shot in shots) AssetDatabase.ImportAsset(shot.png, ImportAssetOptions.ForceSynchronousImport);
                Debug.Log("[MR2FLY] Quantum 任務目標照片已更新（4 張）");
            }
            EditorApplication.update += Tick;
        }
    }
}
#endif
