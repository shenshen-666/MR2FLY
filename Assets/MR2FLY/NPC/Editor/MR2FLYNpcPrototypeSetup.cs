#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYNpcPrototypeSetup
    {
        public const string Root = "Assets/MR2FLY/NPC";
        public const string PrototypeScene = "Assets/MR2FLY/Scenes/QuestDev_NPCPrototype.unity";
        const string Generated = Root + "/Generated";

        [MenuItem("MR2FLY/NPC/Inspect Military Character and CC0 Animations")]
        public static void ImportCharacters()
        {
            var report = new System.Text.StringBuilder();
            foreach (string path in new[] {
                "Assets/Survivalist/Basemesh/SK_Military_Survivalist.fbx",
                Root + "/SourceAssets/UAL1/UAL1_Standard.fbx",
                Root + "/SourceAssets/UAL2/UAL2_Standard.fbx" })
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (importer == null) throw new InvalidOperationException("尚未匯入：" + path);
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.SaveAndReimport();
                }
                var assets = AssetDatabase.LoadAllAssetsAtPath(path);
                var avatar = assets.OfType<Avatar>().FirstOrDefault();
                var model = assets.OfType<GameObject>().First();
                report.AppendLine(path + ": avatar=" + (avatar != null && avatar.isValid && avatar.isHuman));
                report.AppendLine("bones=" + string.Join(",", model.GetComponentsInChildren<Transform>().Select(t => t.name)));
                report.AppendLine("clips=" + string.Join(",", assets.OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).Select(c => c.name)));
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/NPC-Stage1-Import.txt", report.ToString());
            Debug.Log("[MR2FLY] NPC 素材骨架盤點完成。");
        }

        [MenuItem("MR2FLY/NPC/Build Camp NPC Prototype")]
        public static void BuildPrototype()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("請先退出 Play Mode 並保存原場景。");
            if (File.Exists(PrototypeScene) && SceneManager.GetActiveScene().path != PrototypeScene)
                throw new InvalidOperationException("NPC 驗證場景已存在，請先開啟它再明確重建。");
            var source = EditorSceneManager.OpenScene("Assets/MR2FLY/Scenes/QuestDev.unity");
            EditorSceneManager.SaveScene(source, PrototypeScene, true);
            var scene = EditorSceneManager.OpenScene(PrototypeScene);
            Directory.CreateDirectory(Generated + "/Animations");
            AssetDatabase.Refresh();

            // 驗證場景以獨立相機觀看 NPC，原本 QuestDev 的無人機／任務及 Build Settings 不動。
            Object.FindFirstObjectByType<MR2FLYMissionController>().gameObject.SetActive(false);
            Object.FindFirstObjectByType<MR2FLYDroneController>().gameObject.SetActive(false);
            var root = new GameObject("MR2FLY Camp NPC Prototype");
            var surface = root.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Volume;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.center = new Vector3(-110f, 70f, -490f);
            surface.size = new Vector3(200f, 200f, 220f);
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.15f;
            var campBounds = new Bounds(surface.center,surface.size);
            var environment = GameObject.Find("Environment_NaturalBattlefield");
            foreach (var obstacle in environment.GetComponentsInChildren<Collider>())
            {
                if (obstacle is TerrainCollider || obstacle.isTrigger || !campBounds.Intersects(obstacle.bounds)) continue;
                var modifier = obstacle.GetComponent<NavMeshModifier>();
                if (modifier == null) modifier = obstacle.gameObject.AddComponent<NavMeshModifier>();
                modifier.overrideArea = true;
                modifier.area = 1; // 貨箱、沙包與帳篷等道具不可作為步行表面。
            }
            surface.BuildNavMesh();
            if (surface.navMeshData == null) throw new InvalidOperationException("營地導航烘焙失敗。");
            SaveAsset(surface.navMeshData, Generated + "/CampNavMesh.asset");

            var controller = BuildController();
            Material pack = Material("TanPack", new Color(0.38f, 0.29f, 0.16f));
            var routes = new Transform[4][];
            Vector2[][] positions = {
                new[] { new Vector2(-124,-547), new Vector2(-119,-545), new Vector2(-114,-547) },
                new[] { new Vector2(-153,-548), new Vector2(-69,-544), new Vector2(-70,-451), new Vector2(-155,-453) },
                new[] { new Vector2(-81,-518), new Vector2(-92,-493) },
                new[] { new Vector2(-116,-504), new Vector2(-121,-504) }
            };
            for (int role = 0; role < 4; role++)
            {
                var route = new GameObject(((NpcDuty)role) + " Duty Points");
                route.transform.SetParent(root.transform);
                routes[role] = positions[role].Select((p, index) =>
                {
                    var point = new GameObject("Point " + (index + 1));
                    point.transform.SetParent(route.transform);
                    point.transform.position = GroundPoint(p.x, p.y);
                    return point.transform;
                }).ToArray();
                for (int index = 0; index < routes[role].Length; index++)
                    RequirePath(routes[role][index].position, routes[role][(index + 1) % routes[role].Length].position);
            }

            for (int index = 0; index < 12; index++)
            {
                int role = index % 4;
                var npc = new GameObject($"NPC {index + 1:00} - {(NpcDuty)role}");
                npc.transform.SetParent(root.transform);
                Vector3 initial = routes[role][index % routes[role].Length].position + new Vector3((index / 4 - 1) * 1.7f, 0f, 1.7f);
                npc.transform.position = GroundPoint(initial.x, initial.z);
                var visual = MR2FLYRealisticNpcVisuals.Create(npc.transform,(NpcDuty)role);
                var animator = visual.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var chest = visual.GetComponentsInChildren<Transform>().First(t => t.name == "spine_02");
                var box = Gear(chest, "Supply Crate", PrimitiveType.Cube, new Vector3(0f,-0.18f,0.43f), new Vector3(0.4f,0.3f,0.3f), pack);
                box.SetActive(false);
                var agent = npc.AddComponent<NavMeshAgent>();
                agent.radius = 0.35f;
                agent.height = 1.8f;
                agent.stoppingDistance = 0.45f;
                agent.acceleration = 6f;
                agent.angularSpeed = 180f;
                agent.avoidancePriority = 25 + index * 3;
                var collider = npc.AddComponent<CapsuleCollider>();
                collider.center = Vector3.up * 0.9f;
                collider.height = 1.8f;
                collider.radius = 0.3f;
                var duty = npc.AddComponent<MR2FLYNpcDutyAgent>();
                var config = new SerializedObject(duty);
                config.FindProperty("npcId").stringValue = "camp-npc-" + index.ToString("00");
                config.FindProperty("duty").enumValueIndex = role;
                config.FindProperty("animator").objectReferenceValue = animator;
                config.FindProperty("carriedProp").objectReferenceValue = role == 2 ? box : null;
                var assignedPoints = routes[role].Select((shared, slot) =>
                {
                    var point = new GameObject("Assigned Duty " + slot);
                    point.transform.SetParent(root.transform);
                    Vector3 position = shared.position + Vector3.right * ((index / 4 - 1) * 1.5f);
                    point.transform.position = GroundPoint(position.x,position.z);
                    RequirePath(npc.transform.position,point.transform.position);
                    return point.transform;
                }).ToArray();
                var points = config.FindProperty("dutyPoints");
                points.arraySize = routes[role].Length;
                for (int p = 0; p < points.arraySize; p++) points.GetArrayElementAtIndex(p).objectReferenceValue = assignedPoints[p];
                config.FindProperty("workSeconds").vector2Value = role == 3 ? new Vector2(12,20) : new Vector2(4,8);
                config.ApplyModifiedPropertiesWithoutUndo();
                RequirePath(npc.transform.position, routes[role][0].position);
            }
            var preview = new GameObject("NPC Prototype Camera", typeof(Camera), typeof(AudioListener));
            preview.tag = "MainCamera";
            preview.transform.SetParent(root.transform);
            preview.transform.position = GroundPoint(-112f,-540f) + Vector3.up * 4f;
            preview.transform.rotation = Quaternion.LookRotation(GroundPoint(-110f,-507f) + Vector3.up - preview.transform.position);
            preview.GetComponent<Camera>().fieldOfView = 50f;
            preview.GetComponent<Camera>().farClipPlane = 1800f;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/NPC-Stage1-Build.txt", "PASS: 12 名 NPC、4 類職務、營地導航、Humanoid 動畫。原 QuestDev 與 Build Settings 未修改。");
        }

        static AnimatorController BuildController()
        {
            string path = Generated + "/CampNpc.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var item in new[] {
                new[] { "Idle", "UAL1", "Idle_Loop" }, new[] { "Walk", "UAL1", "Walk_Loop" },
                new[] { "Carry", "UAL2", "Walk_Carry_Loop" }, new[] { "Work", "UAL1", "Fixing_Kneeling" },
                new[] { "Rest", "UAL2", "Idle_FoldArms_Loop" }, new[] { "Death", "UAL1", "Death01" },
                new[] { "Run", "UAL1", "Sprint_Loop" }, new[] { "Crouch", "UAL1", "Crouch_Idle_Loop" },
                new[] { "Aim", "UAL1", "Pistol_Aim_Neutral" }, new[] { "Shoot", "UAL1", "Pistol_Shoot" },
                new[] { "Call", "UAL2", "Idle_TalkingPhone_Loop" }, new[] { "DodgeRoll", "UAL1", "Roll" },
                new[] { "DodgeSlide", "UAL2", "Slide_Start" } })
            {
                var original = AssetDatabase.LoadAllAssetsAtPath(Root + "/SourceAssets/" + item[1] + "/" + item[1] + "_Standard.fbx")
                    .OfType<AnimationClip>().Single(c => c.name == "Armature|" + item[2]);
                var clip = Object.Instantiate(original);
                clip.name = item[0];
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = item[0] != "Death" && item[0] != "Shoot" && item[0] != "DodgeRoll" && item[0] != "DodgeSlide";
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                SaveAsset(clip, Generated + "/Animations/" + item[0] + ".anim");
                var state = controller.layers[0].stateMachine.AddState(item[0]);
                state.motion = clip;
                if (item[0] == "Idle") controller.layers[0].stateMachine.defaultState = state;
            }
            return controller;
        }

        static Vector3 GroundPoint(float x, float z)
        {
            var terrain = Terrain.activeTerrain;
            Vector3 point = new Vector3(x, terrain.SampleHeight(new Vector3(x,0,z)) + terrain.transform.position.y + 0.1f, z);
            if (!NavMesh.SamplePosition(point, out var hit, 3f, NavMesh.AllAreas))
                throw new InvalidOperationException($"職務點不在導航區：{point}");
            return hit.position;
        }
        static void RequirePath(Vector3 from, Vector3 to)
        {
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from,to,NavMesh.AllAreas,path) || path.status != NavMeshPathStatus.PathComplete)
                throw new InvalidOperationException($"職務點之間無完整路徑：{from} → {to}");
        }
        static Material Material(string name, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Generated + "/" + name + ".mat");
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); SaveAsset(material, Generated + "/" + name + ".mat"); }
            material.color = color;
            EditorUtility.SetDirty(material);
            return material;
        }
        static GameObject Gear(Transform parent, string name, PrimitiveType primitive, Vector3 offset, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(primitive);
            obj.name = name;
            obj.transform.SetParent(parent,false);
            // 配件以公尺建模，不能繼承 FBX 骨架單位轉換與人物身高正規化的倍率。
            obj.transform.SetPositionAndRotation(parent.position + offset,Quaternion.identity);
            Vector3 inherited = parent.lossyScale;
            obj.transform.localScale = new Vector3(scale.x / inherited.x,scale.y / inherited.y,scale.z / inherited.z);
            obj.GetComponent<Renderer>().sharedMaterial = material;
            Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }
        static void SaveAsset(Object asset, string path)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset,path);
        }
    }
}
#endif
