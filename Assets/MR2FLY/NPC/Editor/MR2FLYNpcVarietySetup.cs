#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 人物多樣性與道具：
    /// 1. Blender 道具（Generated/Props/Models）套上 URP 材質；
    /// 2. 建立動作道具對照表（吃東西拿飯盒、劈柴拿斧頭、推車…）與持槍動作；
    /// 3. 一般 NPC 換上不同頭盔／毛帽／眼鏡／圍巾／無線電背包／睡袋卷／水壺、背心、衣褲靴顏色與膚色。
    ///    指定目標的特徵是「野戰帽」：一般人不戴野戰帽，沒戴帽的人也不背大背包，避免與目標混淆。
    /// </summary>
    public static class MR2FLYNpcVarietySetup
    {
        public const string Props = "Assets/MR2FLY/NPC/Generated/Props";
        const string Survivalist = "Assets/Survivalist/Materials URP/URP_";
        const string Report = "Logs/NPC-Variety-Setup.txt";

        // 顏色取自 Survivalist 布料貼圖的平均色（Vest／Backpack／Pants／Boots／Shirt），粗糙度對齊其 0.93~1.0（幾乎不反光）。
        // detail：0 無、1 布紋法線、2 漆面細紋法線。
        static Color Hex(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out var c); return c; }
        static readonly Dictionary<string, (Color color, float metal, float smooth, int detail)> Palette = new Dictionary<string, (Color, float, float, int)>
        {
            {"Olive",(Hex("4A4B30"),0,.10f,2)}, {"OliveDark",(Hex("34361F"),0,.08f,2)}, {"Sand",(Hex("6F6130"),0,.08f,2)},
            {"Wood",(Hex("4A3320"),0,.05f,0)}, {"WoodLight",(Hex("6E5638"),0,.05f,0)}, {"SteelDark",(Hex("1E1E1C"),.6f,.25f,2)},
            {"Steel",(Hex("5E5E5A"),.7f,.3f,2)}, {"Canvas",(Hex("453A20"),0,.03f,1)}, {"Leather",(Hex("27221A"),0,.12f,1)},
            {"Tin",(Hex("6C6D68"),.6f,.28f,2)}, {"Food",(Hex("5A3D1C"),0,.3f,0)}, {"Rubber",(Hex("101010"),0,.08f,0)},
            {"RedPaint",(Hex("4A1A14"),0,.1f,2)}, {"Paper",(Hex("B8B19C"),0,.02f,0)}, {"KnitGrey",(Hex("2D2D2C"),0,.0f,1)},
            {"Lens",(Hex("0C1012"),.3f,.85f,0)}, {"Scarf",(Hex("4A452C"),0,.0f,1)}, {"Blanket",(Hex("342E1F"),0,.0f,1)},
            {"KnitBlack",(Hex("161616"),0,.0f,1)}, {"KnitOlive",(Hex("3D3C19"),0,.0f,1)}, {"ScarfGrey",(Hex("47463F"),0,.0f,1)},
        };

        /// <summary>程序產生可平鋪的法線貼圖：布紋（經緯交織＋雜訊）或漆面細紋。</summary>
        static Texture2D DetailNormal(string name, bool fabric)
        {
            string path = Props + "/Materials/" + name + ".png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            const int size = 256;
            var height = new float[size, size];
            var random = new System.Random(fabric ? 11 : 23);
            var noise = new float[16, 16];
            for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) noise[x, y] = (float)random.NextDouble();
            float Noise(float u, float v)
            {
                float fx = u * 16, fy = v * 16; int x0 = (int)fx, y0 = (int)fy; float tx = fx - x0, ty = fy - y0;
                float a = noise[x0 % 16, y0 % 16], b = noise[(x0 + 1) % 16, y0 % 16], c = noise[x0 % 16, (y0 + 1) % 16], d = noise[(x0 + 1) % 16, (y0 + 1) % 16];
                return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
            }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    float h = Noise(u, v) * .5f + Noise(u * 4 % 1, v * 4 % 1) * .25f;
                    if (fabric)
                    {
                        float warp = Mathf.Sin(u * Mathf.PI * 2 * 32), weft = Mathf.Sin(v * Mathf.PI * 2 * 32);
                        h += (((x / 4 + y / 4) % 2 == 0) ? warp : weft) * .35f;
                    }
                    height[x, y] = h;
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float strength = fabric ? 2.5f : 1.2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (height[(x + 1) % size, y] - height[(x + size - 1) % size, y]) * strength;
                    float dy = (height[x, (y + 1) % size] - height[x, (y + size - 1) % size]) * strength;
                    var n = new Vector3(-dx, -dy, 1).normalized;
                    texture.SetPixel(x, y, new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1));
                }
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        [MenuItem("MR2FLY/NPC/Apply Outfit Variety and Props")]
        public static void Apply()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != MR2FLYBattlefieldSetup.ScenePath)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 BattlefieldMission。");
            var report = new StringBuilder(DateTime.Now + " NPC 服裝多樣性與道具\n");
            var materials = BuildMaterials();
            ConfigureModels(materials, report);
            var set = BuildPropSet(report);
            AddRifleStates(report);
            var skins = BuildSkinTones();

            int dressed = 0;
            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None)
                .Where(a => MR2FLYActivityPointSetup.CampOf(a.NpcId) >= 0).OrderBy(a => a.NpcId).ToArray();
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                if (actor.Duty == NpcDuty.Guard || actor.Animator == null) continue;   // 持槍守衛是另一套模型
                var hand = actor.Animator.GetComponent<MR2FLYNpcHandProps>() ?? actor.Animator.gameObject.AddComponent<MR2FLYNpcHandProps>();
                hand.Configure(set);
                EditorUtility.SetDirty(hand);
                UpgradeCarriedCrate(actor);
                Dress(actor, i, skins, report);
                dressed++;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            report.AppendLine($"一般 NPC {dressed} 人換裝並加上手持道具。");
            File.WriteAllText(Report, report.ToString());
            Debug.Log("[MR2FLY] " + report);
        }

        // ───────────────────────── 材質與模型 ─────────────────────────

        static Dictionary<string, Material> BuildMaterials()
        {
            Directory.CreateDirectory(Props + "/Materials");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var result = new Dictionary<string, Material>();
            var fabric = DetailNormal("FabricWeave_Normal", true);
            var paint = DetailNormal("PaintGrain_Normal", false);
            foreach (var pair in Palette)
            {
                string path = Props + "/Materials/" + pair.Key + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) { material = new Material(shader) { name = pair.Key }; AssetDatabase.CreateAsset(material, path); }
                material.SetColor("_BaseColor", pair.Value.color);
                material.SetFloat("_Metallic", pair.Value.metal);
                material.SetFloat("_Smoothness", pair.Value.smooth);
                material.SetFloat("_SpecularHighlights", pair.Value.smooth < .15f ? 0f : 1f);
                material.SetFloat("_EnvironmentReflections", pair.Value.smooth < .15f ? 0f : 1f);
                if (pair.Value.smooth < .15f) { material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
                else { material.DisableKeyword("_SPECULARHIGHLIGHTS_OFF"); material.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
                var normal = pair.Value.detail == 1 ? fabric : pair.Value.detail == 2 ? paint : null;
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", pair.Value.detail == 1 ? .8f : .35f);
                if (normal != null) material.EnableKeyword("_NORMALMAP"); else material.DisableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(material);
                result[pair.Key] = material;
            }
            return result;
        }

        static void ConfigureModels(Dictionary<string, Material> materials, StringBuilder report)
        {
            int count = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Props + "/Models", Props + "/Camp" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                importer.importCameras = importer.importLights = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (var material in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Distinct().ToArray())
                    if (materials.TryGetValue(material, out var mapped))
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material), mapped);
                importer.SaveAndReimport();
                count++;
            }
            report.AppendLine($"Blender 道具模型 {count} 個套用 URP 材質。");
        }

        static GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Props + "/Models/" + name + ".fbx");

        // ───────────────────────── 動作道具對照表 ─────────────────────────

        public static MR2FLYNpcPropSet BuildPropSet(StringBuilder report)
        {
            string path = Props + "/NpcPropSet.asset";
            var set = AssetDatabase.LoadAssetAtPath<MR2FLYNpcPropSet>(path);
            if (set == null) { set = ScriptableObject.CreateInstance<MR2FLYNpcPropSet>(); AssetDatabase.CreateAsset(set, path); }
            MR2FLYNpcPropSet.Entry E(string model, NpcPropMount mount, NpcGripFrame frame, Vector3 position, Vector3 rotation, params string[] states) =>
                new MR2FLYNpcPropSet.Entry { prefab = Model(model), mount = mount, frame = frame, position = position, rotation = rotation, states = states, scale = 1 };
            set.entries = new[]
            {
                E("MessTin", NpcPropMount.LeftHand, NpcGripFrame.Palm, new Vector3(0, .01f, -.06f), new Vector3(0, 180, 0), "Eat"),
                E("Spoon", NpcPropMount.RightHand, NpcGripFrame.Fist, Vector3.zero, Vector3.zero, "Eat"),
                E("Axe", NpcPropMount.RightHand, NpcGripFrame.Fist, new Vector3(0, -.1f, 0), Vector3.zero, "Chop"),
                E("EntrenchingTool", NpcPropMount.RightHand, NpcGripFrame.Fist, Vector3.zero, Vector3.zero, "Dig"),
                E("Jerrycan", NpcPropMount.RightHand, NpcGripFrame.Fist, Vector3.zero, new Vector3(-90, 0, 0), "Pour"),
                E("Wrench", NpcPropMount.RightHand, NpcGripFrame.Fist, Vector3.zero, Vector3.zero, "Work"),
                E("Clipboard", NpcPropMount.LeftHand, NpcGripFrame.Fist, Vector3.zero, Vector3.zero, "Interact", "Sort"),
                E("RadioHandset", NpcPropMount.RightHand, NpcGripFrame.Fist, Vector3.zero, Vector3.zero, "Call"),
                E("SupplyTrolley", NpcPropMount.Body, NpcGripFrame.Fist, new Vector3(0, 0, .5f), Vector3.zero, "Push"),
            };
            set.rifle = E("Rifle", NpcPropMount.RightHand, NpcGripFrame.PistolGrip, Vector3.zero, Vector3.zero);
            EditorUtility.SetDirty(set);
            report.AppendLine($"動作道具 {set.entries.Length} 組：飯盒＋湯匙、斧頭、工兵鏟、油桶、扳手、文件夾、無線電話筒、物資推車；持槍步槍。");
            return set;
        }

        static void AddRifleStates(StringBuilder report)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/MR2FLY/NPC/Generated/CampNpc.controller");
            var machine = controller.layers[0].stateMachine;
            foreach (var (state, clipName) in new[] { ("RifleIdle", "Combat_idle"), ("RifleRun", "Combat_run"), ("RifleAim", "Combat_idle"), ("RifleShoot", "Combat_shoot") })
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(MR2FLYArmedSoldierSetup.Generated + "/" + clipName + ".anim");
                if (clip == null) continue;
                var node = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == state) ?? machine.AddState(state);
                node.motion = clip;
                EditorUtility.SetDirty(node);
            }
            EditorUtility.SetDirty(controller);
            report.AppendLine("一般人員控制器加入持槍待機／跑步／瞄準／射擊動作（取自持槍士兵動畫）。");
        }

        // ───────────────────────── 膚色與服裝 ─────────────────────────

        static Material[][] BuildSkinTones()
        {
            var tones = new[] { Color.white, new Color(.82f, .72f, .64f), new Color(.62f, .49f, .40f) };
            var result = new Material[tones.Length][];
            for (int t = 0; t < tones.Length; t++)
            {
                result[t] = new Material[2];
                int index = 0;
                foreach (var source in new[] { "Head1", "Hands1_Skin1" })
                {
                    var original = AssetDatabase.LoadAssetAtPath<Material>(Survivalist + source + ".mat");
                    if (t == 0) { result[t][index++] = original; continue; }
                    string path = Props + "/Materials/Skin" + t + "_" + source + ".mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material == null) { material = new Material(original); AssetDatabase.CreateAsset(material, path); }
                    material.CopyPropertiesFromMaterial(original);
                    material.SetColor("_BaseColor", original.GetColor("_BaseColor") * tones[t]);
                    EditorUtility.SetDirty(material);
                    result[t][index++] = material;
                }
            }
            return result;
        }

        /// <summary>搬運時手上的方塊換成與木箱堆相同的補給木箱模型（沿用原本的位置與朝向）。</summary>
        static void UpgradeCarriedCrate(MR2FLYNpcDutyAgent actor)
        {
            var property = new SerializedObject(actor).FindProperty("carriedProp");
            var holder = property.objectReferenceValue as GameObject;
            var crate = AssetDatabase.LoadAssetAtPath<GameObject>(Props + "/Models/SupplyCrate.fbx");
            if (holder == null || crate == null || holder.transform.Find("Crate Model") != null) return;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(crate);
            model.name = "Crate Model";
            model.transform.SetParent(holder.transform, false);
            var s = holder.transform.localScale;    // 原方塊是單位立方體縮放；子物件抵銷後用模型真實大小
            model.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            var cube = holder.GetComponent<MeshRenderer>();
            if (cube != null) cube.enabled = false;
            var collider = holder.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);
        }

        static Material Survival(string name) => AssetDatabase.LoadAssetAtPath<Material>(Survivalist + name + ".mat");

        static void Dress(MR2FLYNpcDutyAgent actor, int i, Material[][] skins, StringBuilder report)
        {
            var visual = actor.Animator.gameObject;
            var root = actor.transform;
            // 先移除上一次套用的配件，讓工具可以重複執行。
            foreach (var old in visual.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Accessory ")).ToArray())
                if (old != null) Object.DestroyImmediate(old.gameObject);

            int head = i % 4;                        // 0 無帽、1 橄欖鋼盔、2 沙色鋼盔、3 毛帽
            int back = head == 0 ? new[] { 0, 2, 3 }[(i / 4) % 3] : (i / 4) % 4;   // 0 無、1 背包、2 無線電、3 睡袋卷
            int vest = (i / 2) % 3;                  // 0 無、1 背心、2 背心＋彈袋
            bool glasses = i % 7 == 3, scarf = i % 5 == 1 || i % 5 == 4, canteen = i % 3 != 0, gloves = i % 2 == 1;
            int tone = (i * 7 + 1) % 3;

            foreach (var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                switch (renderer.name)
                {
                    case "SK_Military_Cap1": renderer.gameObject.SetActive(false); break;
                    case "SK_Military_Backpack1":
                        renderer.gameObject.SetActive(back == 1);
                        renderer.sharedMaterial = Survival("Backpack1_Skin" + (1 + i % 4)); break;
                    case "SK_Military_Backpack1_vest": renderer.gameObject.SetActive(false); break;
                    case "SK_Military_Vest1":
                        renderer.gameObject.SetActive(vest == 1);
                        renderer.sharedMaterial = Survival("Vest1_Skin" + (1 + (i / 3) % 3)); break;
                    case "SK_Military_Vest1_4":
                        renderer.gameObject.SetActive(vest == 2);
                        renderer.sharedMaterials = new[] { Survival("Vest1_Skin" + (1 + (i / 3) % 3)), Survival("Pouches1_Skin" + (1 + i % 3)) }; break;
                    case "SK_Military_Shirt3": renderer.sharedMaterial = Survival("Shirt3_Skin" + (1 + (i / 2) % 3)); break;
                    case "SK_Military_Pants2": renderer.sharedMaterial = Survival("Pants2_Skin" + (2 + (i / 5) % 2)); break;   // Skin1 是藍色牛仔褲，不用
                    case "SK_Military_Boots3": renderer.sharedMaterial = Survival("Boots3_Skin" + (1 + i % 3)); break;
                    case "SK_Military_Head1": renderer.sharedMaterials = new[] { skins[tone][0], renderer.sharedMaterials.Length > 1 ? renderer.sharedMaterials[1] : Survival("Eyes1") }; break;
                    case "SK_Military_Male_Arms1": renderer.gameObject.SetActive(!gloves); renderer.sharedMaterial = skins[tone][1]; break;
                    case "SK_Military_Male_Arms1_Gloves1":
                        renderer.gameObject.SetActive(gloves);
                        renderer.sharedMaterials = new[] { Survival("Gloves1_Skin" + (1 + i % 2)), skins[tone][1] }; break;
                }
                EditorUtility.SetDirty(renderer);
            }

            var animator = actor.Animator;
            // 配件在 Blender 依 Survivalist 實際頭部／軀幹網格貼合建模（角色座標），掛點偏移為 0。
            // 背負物以背心外側為準；沒穿背心時往身體靠 3.3cm（襯衫背面比背心薄）。
            var back0 = vest == 0 ? new Vector3(0, 0, .033f) : Vector3.zero;
            if (head == 1) Attach(animator, HumanBodyBones.Head, "HelmetOlive", root, Vector3.zero, Vector3.zero, 1f);
            if (head == 2) Attach(animator, HumanBodyBones.Head, "HelmetSand", root, Vector3.zero, Vector3.zero, 1f);
            if (head == 3)
            {
                var beanie = Attach(animator, HumanBodyBones.Head, "Beanie", root, Vector3.zero, Vector3.zero, 1f);
                Recolor(beanie, i % 2 == 0 ? "KnitBlack" : "KnitOlive");
            }
            if (glasses) Attach(animator, HumanBodyBones.Head, "Glasses", root, Vector3.zero, Vector3.zero, 1f);
            if (scarf)
            {
                var wrap = Attach(animator, HumanBodyBones.Neck, "Scarf", root, Vector3.zero, Vector3.zero, 1f);
                if (i % 2 == 0) Recolor(wrap, "ScarfGrey");
            }
            if (back == 2) Attach(animator, HumanBodyBones.UpperChest, "RadioPack", root, back0, Vector3.zero, 1f);
            if (back == 3) Attach(animator, HumanBodyBones.Spine, "Bedroll", root, back0, Vector3.zero, 1f);
            // 長彈袋背心（Vest1_4）下緣蓋到腰帶，不再加腰帶水壺以免穿插。
            if (canteen && vest != 2) Attach(animator, HumanBodyBones.Spine, "CanteenKit", root, Vector3.zero, Vector3.zero, 1f);
        }

        /// <summary>以角色根座標（站立預設姿勢）擺好配件後掛到骨頭上，跟著身體動。</summary>
        static GameObject Attach(Animator animator, HumanBodyBones bone, string model, Transform root, Vector3 local, Vector3 euler, float scale)
        {
            var parent = animator.GetBoneTransform(bone) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            var prefab = Model(model);
            if (parent == null || prefab == null) return null;
            var item = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            item.name = "Accessory " + model;
            item.transform.SetPositionAndRotation(root.TransformPoint(local), root.rotation * Quaternion.Euler(euler));
            item.transform.localScale = Vector3.one * scale;
            item.transform.SetParent(parent, true);
            foreach (var collider in item.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(collider);
            return item;
        }

        static void Recolor(GameObject item, string material)
        {
            if (item == null) return;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Props + "/Materials/" + material + ".mat");
            foreach (var renderer in item.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m != null && (m.name.StartsWith("Knit") || m.name.StartsWith("Scarf")) ? mat : m).ToArray();
        }
    }
}
#endif
