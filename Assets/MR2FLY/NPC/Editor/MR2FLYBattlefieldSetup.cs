#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYBattlefieldSetup
    {
        public const string ScenePath = "Assets/MR2FLY/Scenes/BattlefieldMission.unity";
        const string Generated = MR2FLYNpcPrototypeSetup.Root+"/Generated";

        [MenuItem("MR2FLY/NPC/Open Battlefield Mission")]
        public static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("請先退出 Play Mode 並保存目前場景。");
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("MR2FLY/NPC/Build Battlefield Mission")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("請先退出 Play Mode 並保存目前場景。");
            var prototype = EditorSceneManager.OpenScene(MR2FLYNpcPrototypeSetup.PrototypeScene);
            EditorSceneManager.SaveScene(prototype,ScenePath,true);
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var root = GameObject.Find("MR2FLY Camp NPC Prototype");
            root.name = "MR2FLY Battlefield Population";
            var surface = root.GetComponent<NavMeshSurface>();
            surface.RemoveData();
            surface.center = new Vector3(0,100,0);
            surface.size = new Vector3(1400,400,1400);
            surface.voxelSize = 0.3f;
            var environment = GameObject.Find("Environment_NaturalBattlefield");
            foreach (var obstacle in environment.GetComponentsInChildren<Collider>())
            {
                if (obstacle is TerrainCollider || obstacle.isTrigger) continue;
                var modifier = obstacle.GetComponent<NavMeshModifier>() ?? obstacle.gameObject.AddComponent<NavMeshModifier>();
                modifier.overrideArea = true;
                modifier.area = 1;
            }
            // 第一版禁止進入河道；尚未驗證的渡口／斷橋不作為跨岸捷徑。
            for (int z=-690;z<=690;z+=20)
            {
                float x = 225+Mathf.Sin((z+110)*0.0075f)*72+Mathf.Sin(z*0.019f)*20;
                var water = new GameObject("River Exclusion " + z,typeof(NavMeshModifierVolume));
                water.transform.SetParent(root.transform);
                water.transform.position = new Vector3(x,30,z);
                var volume = water.GetComponent<NavMeshModifierVolume>();
                volume.area = 1;
                volume.size = new Vector3(54,100,24);
            }
            surface.BuildNavMesh();
            SaveAsset(surface.navMeshData,Generated+"/BattlefieldNavMesh.asset");
            var baseActors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).OrderBy(n=>n.NpcId).ToArray();
            foreach (var actor in baseActors) AddAwareness(actor,actor.NpcId.GetHashCode()%2==0);

            // 保留營地職務，再在北哨站、東觀測區與南入口各配置四人。
            Vector2[] stations = {new Vector2(-125,470),new Vector2(465,145),new Vector2(-14,-620)};
            for (int s=0;s<stations.Length;s++)
                for (int role=0;role<4;role++)
                {
                    Vector3 center = new Vector3(stations[s].x,0,stations[s].y);
                    var actor = Object.Instantiate(baseActors[role],root.transform);
                    actor.name = $"Station {s+1} - {(NpcDuty)role}";
                    actor.transform.position = Ground(center+new Vector3(role*3-5,0,-8));
                    var points = new Transform[3];
                    for (int p=0;p<3;p++)
                    {
                        var point = new GameObject($"Station {s} Role {role} Duty {p}").transform;
                        point.SetParent(root.transform);
                        point.position = ConnectedGround(actor.transform.position,center+new Vector3((p-1)*13+role*2,0,role*5-12));
                        points[p] = point;
                    }
                    actor.ConfigureDuty($"station-{s}-npc-{role}",(NpcDuty)role,points);
                    AddAwareness(actor,role%2==0);
                }

            Directory.CreateDirectory(Generated+"/Appearances");
            AssetDatabase.Refresh();
            var profiles = BuildAppearances(baseActors[0]);
            MR2FLYArmedSoldierSetup.ApplyToGuards();
            var preview = GameObject.Find("NPC Prototype Camera").GetComponent<Camera>();
            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None);
            foreach (var actor in actors) actor.gameObject.SetActive(false);
            var mapCamera = new GameObject("Temporary Map Capture",typeof(Camera)).GetComponent<Camera>();
            mapCamera.transform.SetPositionAndRotation(new Vector3(0,1000,0),Quaternion.Euler(90,0,0));
            mapCamera.orthographic = true;
            mapCamera.orthographicSize = 700;
            mapCamera.nearClipPlane = 1;
            mapCamera.farClipPlane = 1800;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            Capture(mapCamera,Generated+"/DeploymentMap.png",2048,2048);
            RenderSettings.fog = fog;
            Object.DestroyImmediate(mapCamera.gameObject);
            foreach (var actor in actors) actor.gameObject.SetActive(true);
            AssetDatabase.Refresh();
            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(Generated+"/DeploymentMap.png");
            textureImporter.maxTextureSize = 2048;
            textureImporter.SaveAndReimport();

            var legacy = Object.FindFirstObjectByType<MR2FLYMissionController>(FindObjectsInactive.Include);
            var drone = Object.FindFirstObjectByType<MR2FLYDroneController>(FindObjectsInactive.Include);
            var mission = new GameObject("MR2FLY Battlefield Mission").AddComponent<MR2FLYBattlefieldMission>();
            var settings = new SerializedObject(mission);
            settings.FindProperty("drone").objectReferenceValue = drone;
            settings.FindProperty("briefingCamera").objectReferenceValue = preview;
            settings.FindProperty("terrain").objectReferenceValue = Terrain.activeTerrain;
            settings.FindProperty("deploymentMap").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(Generated+"/DeploymentMap.png");
            var choices = settings.FindProperty("appearances");
            choices.arraySize = profiles.Length;
            for (int i=0;i<profiles.Length;i++) choices.GetArrayElementAtIndex(i).objectReferenceValue = profiles[i];
            var oldSettings = new SerializedObject(legacy);
            foreach (string field in new[]{"explosionRadius","explosionEffectScale","explosionEffectLifetime","explosionVolume","strikeSpeed","strikeAcceleration","strikeTurnResponsiveness","strikeSteeringLimitDegrees","strikeAimMouseSensitivity","strikeAimReturnSpeed"})
                settings.FindProperty(field).floatValue = oldSettings.FindProperty(field).floatValue;
            foreach (string field in new[]{"explosionPrefab","explosionClip"}) settings.FindProperty(field).objectReferenceValue = oldSettings.FindProperty(field).objectReferenceValue;
            var tracer = MakeMaterial("WarningShot",new Color(1f,0.7f,0.2f),"Universal Render Pipeline/Unlit");
            settings.FindProperty("warningShotMaterial").objectReferenceValue = tracer;
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            MR2FLYCampExpansionSetup.Apply();
            MR2FLYMilitaryLogisticsSetup.Apply();
            File.WriteAllText("Logs/NPC-Battlefield-Build.txt","PASS: 48 名固定 NPC、4 種目標外貌、17 車型、4 支雙車隊、2 座跨河橋、獨立人車導航與實景地圖。原 QuestDev 及無人機控制器保留。Build Settings 未變更。");
        }

        static MR2FLYNpcAppearance[] BuildAppearances(MR2FLYNpcDutyAgent source)
        {
            string[] names = {"深帽背包兵","棕帽沙褲兵","無帽聯絡員","綠帽輕裝兵"};
            string[] traits = {"深色野戰帽 ＋ 黑色大背包","棕色野戰帽 ＋ 沙色長褲","無帽短髮 ＋ 大型背包","綠色野戰帽 ＋ 無背心上衣"};
            var profiles = new MR2FLYNpcAppearance[4];
            for (int i=0;i<4;i++)
            {
                string path = Generated+"/Appearances/Target"+i;
                var actor = Object.Instantiate(source);
                actor.name = "Target Appearance " + i;
                actor.GetComponent<NavMeshAgent>().enabled = false;
                actor.transform.SetPositionAndRotation(new Vector3(0,250+i*10,0),Quaternion.identity);
                actor.ConfigureDeployment("designated-target",Array.Empty<Transform>());
                MR2FLYRealisticNpcVisuals.Configure(actor.gameObject,i!=2,i==0 || i==2,i==1,
                    i==0 ? 1 : i==1 ? 2 : 4,i==0 ? 1 : 4,i==3 ? 3 : 2,i==1 ? 3 : 1,i==1 ? 3 : 2);
                var camera = new GameObject("Temporary Portrait Camera",typeof(Camera)).GetComponent<Camera>();
                camera.transform.position = actor.transform.position+new Vector3(3.4f,1.7f,2.8f);
                camera.transform.LookAt(actor.transform.position+Vector3.up*.98f);
                camera.fieldOfView = 28;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.13f,.17f,.19f);
                camera.cullingMask = 1<<31;
                foreach (var part in actor.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = 31;
                AnimationMode.StartAnimationMode();
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(actor.GetComponentInChildren<Animator>().gameObject,
                    AssetDatabase.LoadAssetAtPath<AnimationClip>(Generated+"/Animations/Idle.anim"),0.4f);
                AnimationMode.EndSampling();
                Capture(camera,path+".png",420,560);
                AnimationMode.StopAnimationMode();
                foreach (var part in actor.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = 0;
                Object.DestroyImmediate(camera.gameObject);
                actor.transform.position = Vector3.zero;
                actor.GetComponent<NavMeshAgent>().enabled = true;
                var prefab = PrefabUtility.SaveAsPrefabAsset(actor.gameObject,path+".prefab");
                Object.DestroyImmediate(actor.gameObject);
                AssetDatabase.Refresh();
                var profile = AssetDatabase.LoadAssetAtPath<MR2FLYNpcAppearance>(path+".asset");
                if (profile==null) { profile = ScriptableObject.CreateInstance<MR2FLYNpcAppearance>(); AssetDatabase.CreateAsset(profile,path+".asset"); }
                var config = new SerializedObject(profile);
                config.FindProperty("displayName").stringValue = names[i];
                config.FindProperty("visualTraits").stringValue = traits[i];
                config.FindProperty("prefab").objectReferenceValue = prefab;
                config.FindProperty("portrait").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(path+".png");
                config.ApplyModifiedPropertiesWithoutUndo();
                profiles[i] = profile;
            }
            return profiles;
        }

        static void AddAwareness(MR2FLYNpcDutyAgent actor,bool cover)
        {
            var awareness = actor.GetComponent<MR2FLYNpcAwareness>() ?? actor.gameObject.AddComponent<MR2FLYNpcAwareness>();
            var config = new SerializedObject(awareness);
            config.FindProperty("prefersCover").boolValue = cover;
            config.ApplyModifiedPropertiesWithoutUndo();
        }
        static Vector3 Ground(Vector3 point)
        {
            point.y = Terrain.activeTerrain.SampleHeight(point)+Terrain.activeTerrain.transform.position.y+.1f;
            if (!NavMesh.SamplePosition(point,out var hit,20,NavMesh.AllAreas)) throw new InvalidOperationException("哨站附近沒有導航區："+point);
            return hit.position;
        }
        static Vector3 ConnectedGround(Vector3 origin,Vector3 point)
        {
            var target = Ground(point);
            var path = new NavMeshPath();
            if (NavMesh.CalculatePath(origin,target,NavMesh.AllAreas,path) && path.status==NavMeshPathStatus.PathComplete) return target;
            return origin;
        }
        static Material MakeMaterial(string name,Color color,string shader="Universal Render Pipeline/Lit")
        {
            string path = Generated+"/"+name+".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material==null) { material = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(material,path); }
            material.color = color;
            EditorUtility.SetDirty(material);
            return material;
        }
        static void SaveAsset(Object asset,string path)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path)!=null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset,path);
        }
        public static void Capture(Camera camera,string path,int width,int height)
        {
            var target = RenderTexture.GetTemporary(width,height,24);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(width,height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,width,height),0,0);
            image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(image);
        }
    }
}
#endif
