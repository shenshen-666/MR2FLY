#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using MR2FLY.NPC;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.Gameplay.Editor
{
    /// <summary>
    /// 飛行範圍與防空飛彈：建立飛彈 Prefab（Blender 製作的 BoundaryMissile.fbx＋WarFX 尾焰／煙跡＋火光＋引擎聲），
    /// 在任務物件加上 MR2FLYFlightBoundary 並接上無線電語音、警報、爆炸特效。
    /// </summary>
    public static class MR2FLYFlightBoundarySetup
    {
        const string ModelPath = "Assets/MR2FLY/Gameplay/Models/BoundaryMissile.fbx";
        const string PrefabPath = "Assets/MR2FLY/Gameplay/Prefabs/BoundaryMissile.prefab";
        const string Audio = MR2FLYBoundaryAudioBaker.Output;
        const string FlameMaterial = "Assets/JMO Assets/WarFX/Desktop/Materials/Flames/WFX_M_FlameSmall Add.mat";
        const string GlowMaterial = "Assets/JMO Assets/WarFX/Desktop/Materials/Misc/WFX_M_GlowCircle Add.mat";
        const string SmokeMaterial = "Assets/JMO Assets/WarFX/Desktop/Materials/Smoke/WFX_M_SmokeGrenade AB.mat";
        const string AirburstPrefab = "Assets/JMO Assets/WarFX/_Effects/Explosions/WFX_Explosion.prefab";
        const string AirburstSmokePrefab = "Assets/JMO Assets/WarFX/_Effects/Explosions/WFX_ExplosiveSmoke Big.prefab";

        [MenuItem("MR2FLY/Gameplay/Apply Flight Boundary (飛行範圍與防空飛彈)")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請在 Edit Mode 執行。");
            var report = new StringBuilder();
            var prefab = BuildMissilePrefab(report);
            var mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>(FindObjectsInactive.Include);
            if (mission == null) throw new InvalidOperationException("場景中找不到 MR2FLYBattlefieldMission。");
            var boundary = mission.GetComponent<MR2FLYFlightBoundary>() ?? Undo.AddComponent<MR2FLYFlightBoundary>(mission.gameObject);
            var so = new SerializedObject(boundary);
            void Ref(string field, Object value) { so.FindProperty(field).objectReferenceValue = value; if (value == null) report.AppendLine($"  警告：{field} 沒有素材"); }
            AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Audio}/{name}.wav");
            Ref("missilePrefab", prefab.GetComponent<MR2FLYBoundaryMissile>());
            Ref("airburstPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(AirburstPrefab));
            Ref("airburstSmokePrefab", AssetDatabase.LoadAssetAtPath<GameObject>(AirburstSmokePrefab));
            Ref("radioWarning", Clip("radio_warning_1"));
            Ref("radioWarningAgain", Clip("radio_warning_2"));
            Ref("radioFinal", Clip("radio_final"));
            Ref("radioLaunch", Clip("radio_launch"));
            Ref("radioReturn", Clip("radio_return"));
            Ref("radioDiverted", Clip("radio_diverted"));
            // 英文語音（ElevenLabs，老練軍官的嚴厲警告口吻）：字幕英文在上、中文翻譯在下
            // 使用者要求：字幕不標註說話者（不加 COMMAND:／指揮所：）
            void Sub(string field, string english, string chinese) => so.FindProperty(field).stringValue = $"{english}\n{chinese}";
            // 「|」分段：第 n 段英文與第 n 段中文同時顯示，依序切換，避免一行太長超出畫面
            Sub("subtitleWarning", "Raven One, Command. Warning.|You are approaching the edge of the operational area.|Turn back. Now.", "渡鴉一號，警告。|你正在接近作戰區邊界。|立即掉頭！");
            Sub("subtitleWarningAgain", "Raven One! You have left the operational area.|Return immediately. That is a direct order!", "渡鴉一號！你已離開作戰區域。|立即返回，這是直接命令！");
            Sub("subtitleFinal", "Final warning, Raven One.|Turn back now, or you will be shot down for disobeying orders.", "最後警告，渡鴉一號。|立即掉頭，否則將以違抗軍令擊落。");
            Sub("subtitleLaunch", "Raven One has disobeyed a direct order.|Air defense, you are cleared to engage.", "渡鴉一號違抗直接命令。|防空單位，准許擊落。");
            Sub("subtitleReturn", "Copy, Raven One.|You are back inside the operational area. Resume your mission.", "收到，渡鴉一號。|你已返回作戰區域，繼續執行任務。");
            Sub("subtitleDiverted", "Raven One, Command. Missile aborted.|You made it back.|Hear me clearly: leave the operational area again,|and you will be shot down. No warning.", "渡鴉一號，飛彈已中止。|你及時回來了。|聽清楚：再離開作戰區一次，|直接擊落，不會再有警告。");
            so.FindProperty("alarmLoop").objectReferenceValue = null;   // 兩音交替警報像救護車，使用者要求移除
            // 作戰區＝部署畫面的戰場地圖：飛出地圖邊界才警告，回到邊界內 30m 解除（原本邊界內 90m 就警告，南入口附近常誤觸）
            so.FindProperty("warningMargin").floatValue = 0f;
            so.FindProperty("safeMargin").floatValue = 30f;
            so.FindProperty("divertSelfDestructSeconds").floatValue = 7f;   // 中止的飛彈繞到玩家後方才自毀，7 秒為上限
            so.FindProperty("radioVolume").floatValue = .55f;
            so.FindProperty("alarmVolume").floatValue = .16f;
            so.FindProperty("explosionVolume").floatValue = .7f;
            Ref("missileWarningLoop", Clip("missile_warning"));
            // 爆炸聲：使用者下載的 Freesound CC0 錄音（G33-10-Missile Explosion）放進來後優先使用，否則沿用任務爆炸聲
            var real = AssetDatabase.FindAssets("Missile Explosion t:AudioClip", new[] { "Assets/MR2FLY/Gameplay/Audio" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).FirstOrDefault();
            var missionExplosion = new SerializedObject(mission).FindProperty("explosionClip").objectReferenceValue as AudioClip;
            Ref("explosionClip", real != null ? real : missionExplosion);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(boundary);
            EditorSceneManager.MarkSceneDirty(mission.gameObject.scene);
            report.AppendLine($"任務物件「{mission.name}」已加上飛行範圍元件；爆炸聲：{AssetDatabase.GetAssetPath(real != null ? real : missionExplosion)}");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/FlightBoundary-Setup.txt", report.ToString());
            return report.ToString();
        }

        static GameObject BuildMissilePrefab(StringBuilder report)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) ?? throw new FileNotFoundException(ModelPath);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var root = new GameObject("BoundaryMissile");
            try
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
                body.name = "Model";
                body.transform.SetParent(root.transform, false);
                // 找出機頭方向：最長軸兩端中，端點收成一點（半徑≈0）的那一端是彈頭
                var mesh = body.GetComponentInChildren<MeshFilter>().sharedMesh;
                var meshTransform = body.GetComponentInChildren<MeshFilter>().transform;
                var verts = mesh.vertices.Select(v => root.transform.InverseTransformPoint(meshTransform.TransformPoint(v))).ToArray();
                var size = new Bounds(verts[0], Vector3.zero); foreach (var v in verts) size.Encapsulate(v);
                int axis = size.size.x >= size.size.y && size.size.x >= size.size.z ? 0 : size.size.y >= size.size.z ? 1 : 2;
                float Radial(Vector3 v) { var c = v; c[axis] = 0; var center = size.center; center[axis] = 0; return (c - center).magnitude; }
                float maxEnd = verts.Max(v => v[axis]), minEnd = verts.Min(v => v[axis]);
                float rMax = verts.Where(v => v[axis] > maxEnd - .02f).Max(Radial), rMin = verts.Where(v => v[axis] < minEnd + .02f).Max(Radial);
                Vector3 nose = Vector3.zero; nose[axis] = rMax < rMin ? 1 : -1;
                body.transform.localRotation = Quaternion.FromToRotation(nose, Vector3.forward);
                float length = size.size[axis];
                body.transform.localPosition = -(body.transform.localRotation * size.center);
                report.AppendLine($"飛彈模型：長 {length:F2}m，原始機頭軸 {"XYZ"[axis]}{(nose[axis] > 0 ? "+" : "-")}，已轉成 +Z。");
                foreach (var c in body.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                foreach (var r in body.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                float tail = -length * .5f;
                // 尾焰：拉長的加亮火焰粒子（在飛彈本地座標，跟著飛彈轉向）
                var flame = new GameObject("Exhaust Flame").transform;
                flame.SetParent(root.transform, false);
                flame.localPosition = new Vector3(0, 0, tail - .15f);
                flame.localRotation = Quaternion.LookRotation(Vector3.back);
                var flameParticles = flame.gameObject.AddComponent<ParticleSystem>();
                ConfigureFlame(flameParticles);
                var glow = new GameObject("Exhaust Glow").AddComponent<ParticleSystem>();
                glow.transform.SetParent(flame, false);
                ConfigureGlow(glow);
                var light = new GameObject("Exhaust Light").AddComponent<Light>();
                light.transform.SetParent(root.transform, false);
                light.transform.localPosition = new Vector3(0, 0, tail - .6f);
                light.type = LightType.Point; light.color = new Color(1f, .62f, .28f); light.intensity = 6f; light.range = 28f; light.shadows = LightShadows.None;
                // 煙跡：世界座標粒子，依飛行距離噴出，飛彈引爆後脫離並在空中散去
                var smoke = new GameObject("Smoke Trail").AddComponent<ParticleSystem>();
                smoke.transform.SetParent(root.transform, false);
                smoke.transform.localPosition = new Vector3(0, 0, tail - .5f);
                ConfigureSmoke(smoke);
                // 引擎聲：3D、都卜勒，近處轟鳴、遠處仍聽得到
                var motor = root.AddComponent<AudioSource>();
                motor.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Audio}/missile_motor.wav");
                motor.loop = true; motor.playOnAwake = false; motor.spatialBlend = 1f; motor.dopplerLevel = 1.2f;
                motor.rolloffMode = AudioRolloffMode.Logarithmic; motor.minDistance = 70f;   // 使用者：飛行聲再大一點（40→70m，遠處約 +5dB） motor.maxDistance = 1500f; motor.volume = 1f;

                var missile = root.AddComponent<MR2FLYBoundaryMissile>();
                var so = new SerializedObject(missile);
                so.FindProperty("flame").objectReferenceValue = flame;
                so.FindProperty("flameLight").objectReferenceValue = light;
                so.FindProperty("smoke").objectReferenceValue = smoke;
                so.FindProperty("motor").objectReferenceValue = motor;
                so.ApplyModifiedPropertiesWithoutUndo();
                var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                report.AppendLine($"飛彈 Prefab：{PrefabPath}（尾焰、火光、煙跡、引擎聲）");
                return saved;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void ConfigureFlame(ParticleSystem ps)
        {
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.05f, .09f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(.45f, .8f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, .85f, .55f, 1f), new Color(1f, .5f, .2f, 1f));
            main.maxParticles = 80;
            var emission = ps.emission; emission.rateOverTime = 160;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 4; shape.radius = .05f;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, .3f));
            var color = ps.colorOverLifetime; color.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1, .4f, .1f), 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            color.color = g;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(FlameMaterial);
            renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.velocityScale = .06f; renderer.lengthScale = 2.2f;
        }

        static void ConfigureGlow(ParticleSystem ps)
        {
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = .12f; main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 2.8f);
            main.startColor = new Color(1f, .6f, .3f, .55f); main.maxParticles = 10;
            var emission = ps.emission; emission.rateOverTime = 40;
            var shape = ps.shape; shape.enabled = false;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(GlowMaterial);
        }

        static void ConfigureSmoke(ParticleSystem ps)
        {
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 6.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, 1f);
            main.startSize = new ParticleSystem.MinMaxCurve(.8f, 1.4f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.82f, .8f, .76f, .55f), new Color(.7f, .68f, .65f, .45f));
            main.maxParticles = 1400;
            var emission = ps.emission; emission.rateOverTime = 0; emission.rateOverDistance = 1.6f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .15f;
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(5.5f, AnimationCurve.EaseInOut(0, .25f, 1, 1f));
            var color = ps.colorOverLifetime; color.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(new Color(1, .9f, .8f), 0), new GradientColorKey(Color.white, .15f), new GradientColorKey(new Color(.85f, .85f, .85f), 1) },
                                              new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(.6f, .3f), new GradientAlphaKey(0, 1) });
            color.color = g;
            var noise = ps.noise; noise.enabled = true; noise.strength = .6f; noise.frequency = .3f;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SmokeMaterial);
            renderer.sortMode = ParticleSystemSortMode.Distance;
        }
    }
}
#endif
