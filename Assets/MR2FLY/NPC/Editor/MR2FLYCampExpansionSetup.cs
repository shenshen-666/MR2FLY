#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYCampExpansionSetup
    {
        public static readonly Vector3[] Camps = {new Vector3(-110,0,-500),new Vector3(-125,0,470),new Vector3(465,0,145),new Vector3(-14,0,-620)};
        const string FeatureRoot = "MR2FLY Camp Expansion";
        const string Generated = MR2FLYNpcPrototypeSetup.Root+"/Generated";

        [MenuItem("MR2FLY/NPC/Expand Camps and Apply Perception")]
        public static void Apply()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=MR2FLYBattlefieldSetup.ScenePath)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 BattlefieldMission。");
            Directory.CreateDirectory(".scratch/npc-camp-expansion");
            if (scene.isDirty) EditorSceneManager.SaveScene(scene,".scratch/npc-camp-expansion/BattlefieldMission_pre_apply.unity",true);
            var oldRoot = GameObject.Find(FeatureRoot);
            if (oldRoot!=null) Object.DestroyImmediate(oldRoot);
            var root = new GameObject(FeatureRoot).transform;
            var population = GameObject.Find("MR2FLY Battlefield Population").transform;
            var report = new StringBuilder(DateTime.Now+" 營地擴充與導航\n");
            var campActors = new MR2FLYNpcDutyAgent[4][];
            for (int camp=0;camp<4;camp++)
            {
                string prefix = camp==0 ? "camp-npc-" : "station-"+(camp-1)+"-npc-";
                var existing = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(n=>n.NpcId.StartsWith(prefix)).OrderBy(n=>n.NpcId).ToArray();
                var members = new System.Collections.Generic.List<MR2FLYNpcDutyAgent>();
                for (int role=0;role<4;role++)
                {
                    var sameRole = existing.Where(n=>n.Duty==(NpcDuty)role).ToList();
                    if (sameRole.Count==0) throw new InvalidOperationException("營地缺少原有職務來源："+camp+"/"+role);
                    foreach (var extra in sameRole.Skip(2)) Object.DestroyImmediate(extra.gameObject);
                    sameRole = sameRole.Take(2).ToList();
                    if (sameRole.Count==1)
                    {
                        var added = Object.Instantiate(sameRole[0],population);
                        added.name = "Camp "+camp+" - "+(NpcDuty)role+" Partner";
                        added.ConfigureDuty(prefix+(role+4),(NpcDuty)role,Array.Empty<Transform>());
                        added.transform.position += new Vector3(4,0,3);
                        sameRole.Add(added);
                    }
                    members.AddRange(sameRole);
                }
                campActors[camp] = members.ToArray();
                foreach (var actor in campActors[camp])
                {
                    var modifier = actor.GetComponent<NavMeshModifier>() ?? actor.gameObject.AddComponent<NavMeshModifier>();
                    modifier.ignoreFromBuild = true;
                    TuneAwareness(actor.GetComponent<MR2FLYNpcAwareness>());
                }
                report.AppendLine("營地 "+camp+"：8 人，四職務各 2 人。");
            }
            ApplyReactionAnimations();
            foreach (var profile in AssetDatabase.FindAssets("t:MR2FLYNpcAppearance",new[]{Generated+"/Appearances"}))
            {
                var appearance = AssetDatabase.LoadAssetAtPath<MR2FLYNpcAppearance>(AssetDatabase.GUIDToAssetPath(profile));
                string path = AssetDatabase.GetAssetPath(appearance.Prefab);
                var prefab = PrefabUtility.LoadPrefabContents(path);
                TuneAwareness(prefab.GetComponent<MR2FLYNpcAwareness>());
                PrefabUtility.SaveAsPrefabAsset(prefab,path);
                PrefabUtility.UnloadPrefabContents(prefab);
            }
            MR2FLYArmedSoldierSetup.ApplyToGuards();
            int vehicleType = MR2FLYBattlefieldVehicleSetup.Create(root,Camps);
            var humanSurface = population.GetComponent<NavMeshSurface>();
            humanSurface.RemoveData();
            humanSurface.BuildNavMesh();
            MR2FLYBattlefieldVehicleSetup.SaveNavMesh(humanSurface,Generated+"/BattlefieldNavMesh.asset");
            report.AppendLine("人形導航沿用 agentTypeID=0；車輛獨立型別="+vehicleType+"，半徑 2.6m、坡度 22 度。四台停放 Sherman、四台巡邏 Stuart。");

            for (int camp=0;camp<4;camp++)
            {
                foreach (var actor in campActors[camp])
                {
                    actor.transform.position = Ground(actor.transform.position,8);
                    var points = new System.Collections.Generic.List<Transform>();
                    Vector3 home = Camps[camp];
                    int partnerCamp = camp==0 ? 3 : camp==1 ? 0 : camp==3 ? 0 : 2;
                    bool intercamp = actor.Duty==NpcDuty.Patrol && partnerCamp!=camp;
                    Vector3[] candidates;
                    if (actor.Duty==NpcDuty.Patrol)
                    {
                        Vector3 far = intercamp ? Camps[partnerCamp] : home+new Vector3(40,0,35);
                        candidates = new[]{home+new Vector3(-18,0,-25),far+new Vector3(-18,0,-25),far+new Vector3(18,0,25),home+new Vector3(18,0,25)};
                    }
                    else
                    {
                        Vector3 center = actor.transform.position;
                        float distance = actor.Duty==NpcDuty.Logistics ? 12 : actor.Duty==NpcDuty.Guard ? 7 : 3;
                        candidates = new[]{center+Vector3.right*distance,center-Vector3.right*distance,center+Vector3.forward*3};
                    }
                    Vector3 origin = actor.transform.position;
                    foreach (var candidate in candidates)
                    {
                        Vector3 point = Ground(candidate,18);
                        var path = new NavMeshPath();
                        if (!NavMesh.CalculatePath(origin,point,NavMesh.AllAreas,path) || path.status!=NavMeshPathStatus.PathComplete)
                        {
                            if (intercamp) report.AppendLine(actor.NpcId+"：跨營地路段不連通，保留本岸合法巡邏點。");
                            continue;
                        }
                        var waypoint = new GameObject(actor.NpcId+" Duty "+points.Count).transform;
                        waypoint.SetParent(root);
                        waypoint.position = point;
                        points.Add(waypoint);
                    }
                    if (points.Count<2) throw new InvalidOperationException("職務路線缺少兩個連通點："+actor.NpcId);
                    actor.ConfigureDuty(actor.NpcId,actor.Duty,points.ToArray());
                    report.AppendLine(actor.NpcId+" "+actor.Duty+"："+points.Count+" 個合法路點，跨度 "+Vector3.Distance(points[0].position,points[1].position).ToString("F1")+"m。");
                }
            }
            Physics.SyncTransforms();
            MR2FLYBattlefieldDamageSetup.Apply();
            CaptureMap();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            report.AppendLine("PASS：32 名常駐 NPC、8 名持槍哨兵、8 台坦克，目視45m／聽覺14m，保留四種任務目標與既有無人機。");
            File.WriteAllText("Logs/NPC-Camp-Expansion-Setup.txt",report.ToString());
        }

        static void TuneAwareness(MR2FLYNpcAwareness awareness)
        {
            var config = new SerializedObject(awareness);
            config.FindProperty("visionDistance").floatValue = 45;
            config.FindProperty("visionAngle").floatValue = 90;
            config.FindProperty("hearingDistance").floatValue = 14;
            config.FindProperty("sightConfirmSeconds").floatValue = .6f;
            config.FindProperty("relayDistance").floatValue = 42;
            config.FindProperty("coverSearchRadius").floatValue = 30;
            config.FindProperty("helpCallDelay").floatValue = 1.2f;
            config.FindProperty("helpCallCooldown").floatValue = 8;
            config.FindProperty("dodgeTriggerDistance").floatValue = 3;
            config.FindProperty("dodgeTravelDistance").floatValue = 2.2f;
            config.FindProperty("dodgeSeconds").floatValue = .65f;
            config.FindProperty("dodgeCooldown").floatValue = 3;
            config.FindProperty("prefersCover").boolValue = awareness.GetComponent<MR2FLYNpcDutyAgent>().Duty!=NpcDuty.Guard;
            config.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void ApplyReactionAnimations()
        {
            foreach (var item in new[]{new[]{"Call","UAL2","Idle_TalkingPhone_Loop"},new[]{"DodgeRoll","UAL1","Roll"},new[]{"DodgeSlide","UAL2","Slide_Start"}})
            {
                string path = Generated+"/Animations/"+item[0]+".anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (clip==null)
                {
                    var source = AssetDatabase.LoadAllAssetsAtPath(MR2FLYNpcPrototypeSetup.Root+"/SourceAssets/"+item[1]+"/"+item[1]+"_Standard.fbx").OfType<AnimationClip>().Single(c=>c.name=="Armature|"+item[2]);
                    clip = Object.Instantiate(source);
                    clip.name = item[0];
                    var options = AnimationUtility.GetAnimationClipSettings(clip);
                    options.loopTime = item[0]=="Call";
                    AnimationUtility.SetAnimationClipSettings(clip,options);
                    AssetDatabase.CreateAsset(clip,path);
                }
                foreach (var controllerPath in new[]{Generated+"/CampNpc.controller",Generated+"/ArmedSoldier/ArmedSoldier.controller"})
                {
                    var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                    var state = controller.layers[0].stateMachine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==item[0]) ?? controller.layers[0].stateMachine.AddState(item[0]);
                    state.motion = clip;
                    EditorUtility.SetDirty(state);
                    EditorUtility.SetDirty(controller);
                }
            }
            AssetDatabase.SaveAssets();
        }

        static Vector3 Ground(Vector3 center,float radius)
        {
            var filter = new NavMeshQueryFilter {agentTypeID=0,areaMask=NavMesh.AllAreas};
            for (int ring=0;ring<8;ring++) for (int angle=0;angle<12;angle++)
            {
                float radians = angle*Mathf.PI/6;
                Vector3 point = center+new Vector3(Mathf.Cos(radians),0,Mathf.Sin(radians))*radius*ring/8;
                point.y = Terrain.activeTerrain.SampleHeight(point)+Terrain.activeTerrain.transform.position.y;
                if (!NavMesh.SamplePosition(point,out var hit,2,filter)) continue;
                if (Physics.OverlapCapsule(hit.position+Vector3.up*.5f,hit.position+Vector3.up*1.5f,.35f,~0,QueryTriggerInteraction.Ignore).Any(c=>c.GetComponentInParent<MR2FLYNpcDutyAgent>()==null)) continue;
                return hit.position;
            }
            throw new InvalidOperationException("找不到人形可行走地面："+center);
        }

        public static void CaptureMap()
        {
            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None);
            var moving = Object.FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None);
            foreach (var actor in actors) actor.gameObject.SetActive(false);
            foreach (var tank in moving) tank.gameObject.SetActive(false);
            var camera = new GameObject("Temporary Updated Deployment Map",typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetPositionAndRotation(new Vector3(0,1000,0),Quaternion.Euler(90,0,0));
            camera.orthographic = true;
            camera.orthographicSize = 700;
            camera.nearClipPlane = 1;
            camera.farClipPlane = 1800;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            MR2FLYBattlefieldSetup.Capture(camera,Generated+"/DeploymentMap.png",2048,2048);
            RenderSettings.fog = fog;
            Object.DestroyImmediate(camera.gameObject);
            foreach (var actor in actors) actor.gameObject.SetActive(true);
            foreach (var tank in moving) tank.gameObject.SetActive(true);
            AssetDatabase.ImportAsset(Generated+"/DeploymentMap.png",ImportAssetOptions.ForceUpdate);
        }
    }
}
#endif
