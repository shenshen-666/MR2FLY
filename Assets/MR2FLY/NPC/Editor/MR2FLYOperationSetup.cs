#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 任務作戰建置：Blender 車輛 FBX → URP 材質 → 可行駛的車輛 Prefab（座位、車門、車輪、機槍塔）、
    /// WW2 坦克 Prefab、迫擊砲與彈藥箱、卡片縮圖，最後把任務導演接到戰場場景。
    /// </summary>
    public static class MR2FLYOperationSetup
    {
        const string Models = "Assets/MR2FLY/NPC/Vehicles/Models";
        const string Output = "Assets/MR2FLY/NPC/Vehicles";
        const string Materials = Output + "/Materials";
        const string Prefabs = Output + "/Prefabs";
        const string Thumbs = Output + "/Thumbnails";
        const string WreckFire = "Assets/JMO Assets/WarFX/_Effects/Fire/Black Smoke/WFX_GazFireBig (Black Smoke).prefab";
        const string Crate = "Assets/MR2FLY/NPC/Generated/Props/Models/SupplyCrate.fbx";
        const string TankModel = "M4A3(75)_Sherman";

        static readonly (string slot, Color color, float smooth, float metal)[] Palette =
        {
            ("Olive", new Color(.30f, .33f, .19f), .25f, .1f), ("OliveDark", new Color(.15f, .16f, .10f), .2f, .2f),
            ("Canvas", new Color(.31f, .33f, .21f), .05f, 0), ("Rubber", new Color(.05f, .05f, .05f), .15f, 0),
            ("Steel", new Color(.45f, .45f, .45f), .45f, .8f), ("SteelDark", new Color(.09f, .09f, .09f), .35f, .7f),
            ("Glass", new Color(.06f, .09f, .1f), .92f, .3f), ("Light", new Color(.95f, .92f, .8f), .9f, 0),
            ("RedLight", new Color(.65f, .07f, .04f), .8f, 0), ("Wood", new Color(.36f, .25f, .14f), .15f, 0),
            ("Camo", Color.white, .2f, .05f), ("Amber", new Color(.85f, .48f, .06f), .8f, 0),
        };

        [MenuItem("MR2FLY/Operations/Build Vehicles And Wire Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play Mode。");
            foreach (var folder in new[] { Materials, Prefabs, Thumbs }) Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            ConfigureImports();
            var scene = EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            int vehicleType = VehicleAgentType();
            var ltv = BuildVehicle("MR2FLY_LTV", "輕型戰術車", vehicleType, 45, 7f, false);
            var troop = BuildVehicle("MR2FLY_TroopTruck", "帆布運兵卡車", vehicleType, 36, 8f, false);
            var cargo = BuildVehicle("MR2FLY_CargoTruck", "迷彩貨卡", vehicleType, 38, 8f, false);
            var tank = BuildTank(vehicleType);
            // 貨卡後斗開放：坐後斗的人看得到天空與後方（運兵卡車有帆布棚、坦克封閉，看不到）
            var openBed = new SerializedObject(cargo);
            openBed.FindProperty("openTop").boolValue = true;
            openBed.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cargo);
            var mortar = BuildStatic("MR2FLY_Mortar", "OperationMortar");
            var crate = BuildCrate();
            var thumbs = new[] { Thumbnail(ltv.gameObject, "LTV"), Thumbnail(troop.gameObject, "TroopTruck"), Thumbnail(cargo.gameObject, "CargoTruck"), Thumbnail(tank.gameObject, "Tank") };
            var mortarThumb = Thumbnail(mortar, "Mortar", 3f);

            var mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
            if (mission == null) throw new InvalidOperationException("場景缺少 MR2FLYBattlefieldMission。");
            var director = mission.GetComponent<MR2FLYOperationDirector>() ?? mission.gameObject.AddComponent<MR2FLYOperationDirector>();
            // 任務設定以程式預設值為準（含新加的欄位，例如裝甲調度的徒步步兵）
            typeof(MR2FLYOperationDirector).GetField("operations", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(director, MR2FLYOperationCatalog.Defaults());
            EditorUtility.SetDirty(director);
            var so = new SerializedObject(director);
            so.FindProperty("lightTacticalPrefab").objectReferenceValue = ltv;
            so.FindProperty("troopTruckPrefab").objectReferenceValue = troop;
            so.FindProperty("cargoTruckPrefab").objectReferenceValue = cargo;
            so.FindProperty("tankPrefab").objectReferenceValue = tank;
            so.FindProperty("mortarPrefab").objectReferenceValue = mortar;
            so.FindProperty("ammoCratePrefab").objectReferenceValue = crate;
            var list = so.FindProperty("vehicleThumbnails");
            list.arraySize = thumbs.Length;
            for (int i = 0; i < thumbs.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = thumbs[i];
            so.FindProperty("mortarThumbnail").objectReferenceValue = mortarThumb;
            so.ApplyModifiedPropertiesWithoutUndo();
            var missionSo = new SerializedObject(mission);
            missionSo.FindProperty("director").objectReferenceValue = director;
            missionSo.ApplyModifiedPropertiesWithoutUndo();
            MR2FLYVehicleFleetUpgrade.Apply(vehicleType, new[] { ltv, troop, cargo, ltv });
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[MR2FLY] 任務作戰建置完成：4 種車輛 Prefab、迫擊砲、彈藥箱、5 張縮圖，已接到 BattlefieldMission。");
        }

        /// <summary>批次模式入口：建置後結束 Unity。</summary>
        public static void BuildAndExit()
        {
            try { Build(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static void ConfigureImports()
        {
            foreach (var name in new[] { "MR2FLY_LTV", "MR2FLY_TroopTruck", "MR2FLY_CargoTruck", "MR2FLY_Mortar" })
            {
                string path = $"{Models}/{name}.fbx";
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null) throw new InvalidOperationException("找不到車輛模型 " + path);
                importer.globalScale = 1;
                importer.useFileScale = true;
                importer.importAnimation = false;
                importer.animationType = ModelImporterAnimationType.None;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }

        const int TextureSize = 1024;   // 車漆貼圖解析度（方盒投影 UV 每 2 公尺一個循環 → 約 2mm／像素）

        static Material Mat(string slot)
        {
            string path = $"{Materials}/Vehicle_{slot}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            var entry = Palette.FirstOrDefault(p => p.slot == slot);
            if (entry.slot == null) entry = Palette[0];
            if (created) m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetFloat("_Smoothness", entry.smooth);
            m.SetFloat("_Metallic", entry.metal);
            // 車漆與帆布：有細節的底色貼圖＋法線貼圖；其他（玻璃、燈、橡膠）用純色
            Texture2D albedo = null;
            switch (slot)
            {
                case "Camo": albedo = Paint("WoodlandCamo", true, entry.color, .55f); break;
                case "Olive": albedo = Paint("PaintOlive", false, entry.color, .5f); break;
                case "OliveDark": albedo = Paint("PaintOliveDark", false, entry.color, .6f); break;
                case "Canvas": albedo = Canvas(entry.color); break;
                case "Rubber": albedo = Paint("Rubber", false, entry.color, .3f); break;
            }
            if (albedo != null)
            {
                m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_BaseMap", albedo);
                m.SetTexture("_BumpMap", slot == "Canvas" ? CanvasNormal() : PaintNormal());
                m.SetFloat("_BumpScale", slot == "Canvas" ? .8f : .35f);
                m.EnableKeyword("_NORMALMAP");
            }
            else m.SetColor("_BaseColor", entry.color);
            if (slot == "Light" || slot == "RedLight" || slot == "Amber")
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", entry.color * (slot == "Light" ? .6f : .4f));
            }
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            return m;
        }

        // ───────── 程式產生的車漆細節貼圖（皆可無縫平鋪） ─────────

        /// <summary>環面取樣的分形雜訊：x、y 都會無縫循環。</summary>
        static float Fbm(float x, float y, float freq, int octaves, float seed)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                float a = x * Mathf.PI * 2, b = y * Mathf.PI * 2, f = freq * (1 << o);
                float n = Mathf.PerlinNoise(seed + Mathf.Cos(a) * f + o * 17.3f, seed + Mathf.Sin(a) * f + Mathf.Cos(b) * f * .9f) * .5f +
                          Mathf.PerlinNoise(seed * 1.7f + Mathf.Sin(b) * f + o * 9.1f, seed + Mathf.Cos(b) * f + Mathf.Sin(a) * f * .8f) * .5f;
                sum += n * amp; norm += amp; amp *= .5f;
            }
            return sum / norm;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked { int h = x * 374761393 + y * 668265263 + seed * 982451653; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; }
        }

        /// <summary>
        /// 車漆底色：camo＝四色林地迷彩（綠、褐、黑、沙，色塊邊緣有不規則鋸齒），
        /// 否則為單色軍綠；兩者都加上漆面濃淡、細小斑點、邊緣磨損露出的底漆與塵土。
        /// </summary>
        static Texture2D Paint(string name, bool camo, Color baseColor, float grime)
        {
            string path = $"{Materials}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            int size = TextureSize;
            var pixels = new Color[size * size];
            Color green = new Color(.30f, .35f, .20f), brown = new Color(.35f, .26f, .16f), black = new Color(.10f, .11f, .08f), sand = new Color(.52f, .48f, .34f);
            Color dust = new Color(.55f, .50f, .40f), primer = new Color(.24f, .23f, .2f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    Color c = baseColor;
                    if (camo)
                    {
                        // 色塊邊界加高頻擾動，做出噴漆的不規則邊緣
                        float edge = (Fbm(u, v, 18f, 2, 5) - .5f) * .08f;
                        c = green;
                        if (Fbm(u, v, 1.4f, 3, 11) + edge > .54f) c = brown;
                        if (Fbm(u, v, 1.9f, 3, 37) + edge > .58f) c = black;
                        if (Fbm(u, v, 2.4f, 3, 73) + edge > .62f) c = sand;
                    }
                    // 漆面濃淡（大範圍）＋細紋理（小範圍）
                    float mottle = (Fbm(u, v, 3f, 4, 101) - .5f) * .22f + (Fbm(u, v, 40f, 2, 203) - .5f) * .08f;
                    c *= 1 + mottle;
                    // 塵土：低頻遮罩
                    float dirt = Mathf.SmoothStep(.45f, .75f, Fbm(u, v, 2.2f, 4, 301)) * grime * .45f;
                    c = Color.Lerp(c, dust, dirt);
                    // 磨損：少量露出底漆的刮痕斑點
                    float wear = Fbm(u, v, 12f, 3, 401);
                    if (wear > .68f) c = Color.Lerp(c, primer, Mathf.InverseLerp(.68f, .78f, wear) * .7f);
                    // 細斑點
                    float speck = Hash(x, y, 7);
                    if (speck > .993f) c *= .7f; else if (speck < .006f) c = Color.Lerp(c, dust, .5f);
                    c.a = 1;
                    pixels[y * size + x] = c;
                }
            return SaveTexture(path, size, pixels, true);
        }

        /// <summary>帆布：經緯交織紋＋褪色與水漬。</summary>
        static Texture2D Canvas(Color baseColor)
        {
            string path = $"{Materials}/CanvasWeave.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            int size = TextureSize;
            var pixels = new Color[size * size];
            const float threads = 256;   // 每個循環 256 條線 → 約 8mm 一條
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    float warp = Mathf.Abs(Mathf.Sin(u * threads * Mathf.PI)), weft = Mathf.Abs(Mathf.Sin(v * threads * Mathf.PI));
                    bool over = ((int)(u * threads) + (int)(v * threads)) % 2 == 0;
                    float weave = .88f + .12f * (over ? warp : weft);
                    float fade = (Fbm(u, v, 2.5f, 4, 501) - .5f) * .25f;
                    float stain = Mathf.SmoothStep(.6f, .8f, Fbm(u, v, 4f, 3, 601)) * .18f;
                    Color c = baseColor * (weave + fade) * (1 - stain);
                    c.a = 1;
                    pixels[y * size + x] = c;
                }
            return SaveTexture(path, size, pixels, true);
        }

        static Texture2D PaintNormal() => Normal("PaintNormal", (u, v) => Fbm(u, v, 30f, 3, 701) * .6f + Fbm(u, v, 6f, 3, 801) * .4f, 2f);

        static Texture2D CanvasNormal() => Normal("CanvasNormal", (u, v) =>
        {
            bool over = ((int)(u * 256) + (int)(v * 256)) % 2 == 0;
            return (over ? Mathf.Abs(Mathf.Sin(u * 256 * Mathf.PI)) : Mathf.Abs(Mathf.Sin(v * 256 * Mathf.PI))) * .5f + Fbm(u, v, 3f, 3, 901) * .5f;
        }, 4f);

        static Texture2D Normal(string name, Func<float, float, float> height, float strength)
        {
            string path = $"{Materials}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            int size = TextureSize;
            var h = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++) h[y * size + x] = height((float)x / size, (float)y / size);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (h[y * size + (x + 1) % size] - h[y * size + (x - 1 + size) % size]) * strength;
                    float dy = (h[((y + 1) % size) * size + x] - h[((y - 1 + size) % size) * size + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1).normalized;
                    pixels[y * size + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1);
                }
            var texture = SaveTexture(path, size, pixels, false);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D SaveTexture(string path, int size, Color[] pixels, bool srgb)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false, !srgb);
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = srgb;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 4;
            importer.maxTextureSize = size;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void ApplyMaterials(GameObject root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string slot = mats[i] != null ? mats[i].name.Replace(" (Instance)", "") : "Olive";
                    mats[i] = Mat(Palette.Any(p => p.slot == slot) ? slot : "Olive");
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        static int VehicleAgentType()
        {
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                int id = NavMesh.GetSettingsByIndex(i).agentTypeID;
                if (NavMesh.GetSettingsNameFromID(id) == "MR2FLY Large Convoy") return id;
            }
            throw new InvalidOperationException("找不到大車導航代理類型 MR2FLY Large Convoy。");
        }

        static MR2FLYMilitaryVehicle BuildVehicle(string model, string displayName, int agentType, float cruiseKph, float destroyRadius, bool tracked)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{model}.fbx");
            var root = new GameObject(model);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(source);
            visual.transform.SetParent(root.transform, false);
            visual.name = "Visual";
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            ApplyMaterials(visual);
            foreach (var t in visual.GetComponentsInChildren<Transform>())
                Debug.Log($"[MR2FLY] {model} 節點 {t.name} 位置 {t.localPosition} 旋轉 {t.localEulerAngles} 縮放 {t.localScale}");
            Transform Find(string n) => visual.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == n);
            Transform[] All(string prefix) => visual.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith(prefix)).ToArray();

            // 座位與下車點重建成乾淨的節點（不受 FBX 節點縮放、旋轉影響）；機槍手座位掛在機槍塔下隨塔轉動
            var seatRoot = new GameObject("Seats").transform; seatRoot.SetParent(root.transform, false);
            var exitRoot = new GameObject("Exits").transform; exitRoot.SetParent(root.transform, false);
            // 機槍塔與槍身：FBX 子節點會帶軸轉換旋轉，包一層與車體同向的乾淨轉軸（+Z 朝前、+X 為俯仰軸）
            var turret = Pivot(Find("Turret"), root.transform);
            var gunPivot = Pivot(Find("Gun"), root.transform);
            if (gunPivot != null && turret != null) gunPivot.SetParent(turret, true);
            var seats = All("Seat_").Select(src =>
            {
                var t = new GameObject(src.name).transform;
                t.SetParent(src.name.Contains("Gunner") && turret != null ? turret : seatRoot, true);
                t.position = src.position; t.rotation = root.transform.rotation;
                Vector3 parentScale = t.parent.lossyScale;   // 座位必須是 1:1 縮放，否則坐上去的人會被放大縮小
                t.localScale = new Vector3(1 / parentScale.x, 1 / parentScale.y, 1 / parentScale.z);
                Object.DestroyImmediate(src.gameObject);
                return t;
            }).ToArray();
            var exits = All("Exit_").Select(src =>
            {
                var t = new GameObject(src.name).transform;
                t.SetParent(exitRoot, false); t.position = src.position;
                Object.DestroyImmediate(src.gameObject);
                return t;
            }).ToArray();

            var bounds = Bounds(root);
            var box = root.AddComponent<BoxCollider>();
            box.center = root.transform.InverseTransformPoint(bounds.center); box.size = bounds.size;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.agentTypeID = agentType; agent.radius = Mathf.Max(bounds.extents.x, 1.4f); agent.height = bounds.size.y;
            agent.speed = cruiseKph / 3.6f; agent.acceleration = 3; agent.angularSpeed = 60; agent.stoppingDistance = 1.5f;
            agent.baseOffset = 0; agent.avoidancePriority = 20; agent.autoBraking = true;
            root.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
            var vehicle = root.AddComponent<MR2FLYMilitaryVehicle>();
            var so = new SerializedObject(vehicle);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("tracked").boolValue = tracked;
            so.FindProperty("cruiseSpeedKph").floatValue = cruiseKph;
            so.FindProperty("destroyRadius").floatValue = destroyRadius;
            SetArray(so.FindProperty("wheels"), All("Wheel_"));
            SetArray(so.FindProperty("doors"), All("Door_"));
            so.FindProperty("tailgate").objectReferenceValue = Find("Tailgate");
            so.FindProperty("turret").objectReferenceValue = turret;
            so.FindProperty("gun").objectReferenceValue = gunPivot;
            SetArray(so.FindProperty("seats"), seats);
            SetArray(so.FindProperty("exits"), exits);
            so.FindProperty("wreckFire").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(WreckFire);
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root, model).GetComponent<MR2FLYMilitaryVehicle>();
        }

        static MR2FLYMilitaryVehicle BuildTank(int agentType)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/WW2 Armed Forces Demo/Models/{TankModel}.fbx");
            if (source == null) throw new InvalidOperationException("缺少坦克模型 " + TankModel);
            var root = new GameObject("MR2FLY_OperationTank");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(source);
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * 2;   // 與既有巡邏坦克相同尺寸
            Material body = AssetDatabase.LoadAssetAtPath<Material>($"{MR2FLYMilitaryEnvironmentSetup.Generated}/Vehicle_{TankModel}.mat");
            Material track = AssetDatabase.LoadAssetAtPath<Material>($"{MR2FLYMilitaryEnvironmentSetup.Generated}/Vehicle_Track.mat");
            foreach (var r in visual.GetComponentsInChildren<Renderer>()) r.sharedMaterial = r.name.Contains("_Track_") ? track : body;
            var bounds = Bounds(root);
            visual.transform.localPosition -= Vector3.up * bounds.min.y;
            bounds = Bounds(root);
            var seatRoot = new GameObject("Seats").transform; seatRoot.SetParent(root.transform, false);
            var exitRoot = new GameObject("Exits").transform; exitRoot.SetParent(root.transform, false);
            var seats = new[] { "Seat_Driver", "Seat_Commander", "Seat_Loader" }.Select((n, i) =>
            {
                var t = new GameObject(n).transform; t.SetParent(seatRoot, false);
                t.localPosition = new Vector3((i - 1) * .5f, bounds.size.y * .45f, (1 - i) * .6f);
                return t;
            }).ToArray();
            var exits = new[] { -1, 1 }.Select(side =>
            {
                var t = new GameObject(side < 0 ? "Exit_L" : "Exit_R").transform; t.SetParent(exitRoot, false);
                t.localPosition = new Vector3(side * (bounds.extents.x + 1.2f), 0, 0);
                return t;
            }).ToArray();
            var box = root.AddComponent<BoxCollider>();
            box.center = root.transform.InverseTransformPoint(bounds.center); box.size = bounds.size;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.agentTypeID = agentType; agent.radius = MR2FLYMilitaryFleetSetup.VehicleRadius; agent.height = 7;
            agent.speed = 24 / 3.6f; agent.acceleration = 1.8f; agent.stoppingDistance = 1.5f; agent.avoidancePriority = 15;
            root.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;
            var vehicle = root.AddComponent<MR2FLYMilitaryVehicle>();
            root.AddComponent<MR2FLYTankCannon>();
            var so = new SerializedObject(vehicle);
            so.FindProperty("displayName").stringValue = "坦克";
            so.FindProperty("tracked").boolValue = true;
            so.FindProperty("cruiseSpeedKph").floatValue = 24;
            so.FindProperty("sprintMultiplier").floatValue = 1.25f;
            so.FindProperty("turnSpeed").floatValue = 30;
            so.FindProperty("destroyRadius").floatValue = 3.5f;
            so.FindProperty("hideOccupants").boolValue = true;
            so.FindProperty("hitChance").floatValue = .2f;
            so.FindProperty("fireRange").floatValue = 120;
            SetArray(so.FindProperty("wheels"), visual.GetComponentsInChildren<MeshFilter>().Where(m => m.transform.parent != null && m.transform.parent.name.Contains("_Wheels_")).Select(m => m.transform).ToArray());
            SetArray(so.FindProperty("tracks"), visual.GetComponentsInChildren<Renderer>().Where(r => r.name.Contains("_Track_")).ToArray());
            SetArray(so.FindProperty("seats"), seats);
            SetArray(so.FindProperty("exits"), exits);
            so.FindProperty("wreckFire").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(WreckFire);
            so.ApplyModifiedPropertiesWithoutUndo();
            return Save(root, "MR2FLY_OperationTank").GetComponent<MR2FLYMilitaryVehicle>();
        }

        static GameObject BuildStatic(string model, string name)
        {
            var root = new GameObject(name);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{model}.fbx"));
            visual.transform.SetParent(root.transform, false);
            ApplyMaterials(visual);
            return Save(root, name);
        }

        static GameObject BuildCrate()
        {
            var root = new GameObject("OperationAmmoCrate");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Crate);
            if (model != null)
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.transform.SetParent(root.transform, false);
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                foreach (var r in visual.GetComponentsInChildren<Renderer>()) r.sharedMaterial = Mat("OliveDark");
                foreach (var c in visual.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            }
            else
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(root.transform, false);
                cube.transform.localScale = new Vector3(.7f, .4f, .45f);
                cube.GetComponent<Renderer>().sharedMaterial = Mat("OliveDark");
                Object.DestroyImmediate(cube.GetComponent<Collider>());
            }
            return Save(root, "OperationAmmoCrate");
        }

        /// <summary>在零件的轉軸位置建立與車體同向的節點，零件掛到其下（保持外觀不動）。</summary>
        static Transform Pivot(Transform part, Transform vehicle)
        {
            if (part == null) return null;
            var pivot = new GameObject(part.name + "Pivot").transform;
            pivot.SetParent(part.parent, false);
            pivot.SetPositionAndRotation(part.position, vehicle.rotation);
            part.SetParent(pivot, true);
            return pivot;
        }

        static GameObject Save(GameObject root, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{Prefabs}/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Bounds Bounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        /// <summary>以 PreviewRenderUtility 拍攝 Prefab 的卡片縮圖（3/4 前側視角，深色背景）。</summary>
        static Texture2D Thumbnail(GameObject prefab, string name, float distanceScale = 1.25f)
        {
            string path = $"{Thumbs}/{name}.png";
            var preview = new PreviewRenderUtility();
            try
            {
                var instance = preview.InstantiatePrefabInScene(prefab);
                var bounds = Bounds(instance);
                float radius = bounds.extents.magnitude * distanceScale;
                var cam = preview.camera;
                cam.fieldOfView = 30;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.09f, .12f, .135f, 1);
                Vector3 dir = new Vector3(-.75f, .45f, 1f).normalized;
                cam.transform.position = bounds.center + dir * radius / Mathf.Sin(cam.fieldOfView * .5f * Mathf.Deg2Rad) * .55f;
                cam.transform.LookAt(bounds.center);
                cam.nearClipPlane = .1f; cam.farClipPlane = 200;
                preview.lights[0].intensity = 1.3f;
                preview.lights[0].transform.rotation = Quaternion.Euler(40, -30, 0);
                preview.lights[1].intensity = .7f;
                preview.ambientColor = new Color(.35f, .37f, .36f);
                preview.BeginStaticPreview(new Rect(0, 0, 208, 216));
                preview.Render(true);
                var texture = preview.EndStaticPreview();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
            }
            finally { preview.Cleanup(); }
            AssetDatabase.ImportAsset(path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
