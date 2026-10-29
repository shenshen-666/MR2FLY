#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    [InitializeOnLoad]
    public static class MR2FLYCampExpansionValidation
    {
        const string Request = "MR2FLY.CampExpansion.Proof";
        const string Report = "Logs/NPC-Camp-Expansion-PlayMode.txt";
        static MR2FLYBattlefieldMission mission;
        static MR2FLYVehiclePatrol[] tanks;
        static MR2FLYNpcDutyAgent[] guards;
        static MR2FLYNpcDutyAgent worker;
        static Keyboard keyboard;
        static int phase,shots;
        static float until;
        static float coverDeadline;
        static double opened;
        static bool background;
        static GameObject wall;
        static Vector3 ground,threat;
        static Quaternion wheelRotation;
        static Transform wheel;
        static int takeoffFrame = -1;

        static MR2FLYCampExpansionValidation()
        {
            EditorApplication.playModeStateChanged += state=>
            {
                if (!SessionState.GetBool(Request,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    phase = -1;
                    opened = EditorApplication.timeSinceStartup;
                    background = Application.runInBackground;
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(Request,false);
                    EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
                }
            };
        }

        [MenuItem("MR2FLY/NPC/Validate Expanded Camps and Reactions")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 BattlefieldMission。");
            File.WriteAllText(Report,DateTime.Now+" 人口／坦克／感知／掩體／求援驗證\n");
            SessionState.SetBool(Request,true);
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>180) throw new Exception("營地擴充測試逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (takeoffFrame>=0 && Time.frameCount>=takeoffFrame)
                {
                    InputState.Change(keyboard,new KeyboardState(Key.T),InputUpdateType.Dynamic);
                    takeoffFrame = -1;
                }
                if (phase==-1)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    Check(mission.Roster.Count==32,"固定名冊 32 人");
                    Check(mission.Roster.All(n=>n.GetComponentInChildren<Animator>().runtimeAnimatorController!=null),"全員保留有效動畫控制器引用");
                    for (int camp=0;camp<4;camp++)
                    {
                        string prefix = camp==0 ? "camp-npc-" : "station-"+(camp-1)+"-npc-";
                        var members = mission.Roster.Where(n=>n.NpcId.StartsWith(prefix)).ToArray();
                        Check(members.Length==8 && members.GroupBy(n=>n.Duty).All(g=>g.Count()==2),"營地 "+camp+" 八人、四職務各兩人");
                    }
                    Check(mission.Roster.All(n=>n.GetComponent<MR2FLYNpcAwareness>().VisionDistance==45 && n.GetComponent<MR2FLYNpcAwareness>().HearingDistance==14),"全部固定 NPC 使用 45m 目視／14m 聽覺");
                    tanks = Object.FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None);
                    Check(tanks.Length==4,"四台巡邏坦克載入");
                    Check(GameObject.Find("Parked Tanks").transform.childCount==4,"四台停放坦克載入");
                    Check(tanks.All(t=>t.GetComponent<NavMeshAgent>().agentTypeID!=0 && t.GetComponent<NavMeshAgent>().isOnNavMesh),"坦克使用獨立寬車體導航並成功附著");
                    Check(NavMesh.GetSettingsByID(tanks[0].GetComponent<NavMeshAgent>().agentTypeID).agentRadius>=2.59f,"車體導航烘焙半徑至少 2.6m");
                    Check(tanks.SelectMany(t=>t.GetComponentsInChildren<Renderer>()).All(r=>r.sharedMaterial!=null && r.sharedMaterial.shader.name=="Universal Render Pipeline/Lit" && r.sharedMaterial.GetTexture("_BaseMap")!=null),"坦克全部使用有貼圖的 URP 材質");
                    var effects = GameObject.Find("Battlefield Damage Expansion");
                    Check(effects!=null && effects.transform.childCount==24,"新增 12 處大型煙火地點");
                    var particles = effects.GetComponentsInChildren<ParticleSystem>();
                    Check(particles.All(p=>p.main.loop && p.main.maxParticles<=192),"新增煙火循環播放且每系統有粒子上限");
                    Check(Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Sum(p=>p.main.maxParticles)<15000,"全場景粒子預算小於 15000");
                    mission.SelectAppearance(0);
                    mission.SelectRegion(new Vector2(.42f,.15f));
                    Check(mission.BeginMission() && mission.Roster.Count==33,"部署後為 32 名常駐加一名目標");
                    guards = mission.Roster.Where(n=>n.Duty==NpcDuty.Guard).OrderBy(n=>n.NpcId).ToArray();
                    wheel = tanks[0].GetComponentsInChildren<MeshFilter>().First(m=>m.transform.parent.name.Contains("_Wheels_")).transform;
                    wheelRotation = wheel.localRotation;
                    until = Time.time+30;
                    phase = 0;
                    return;
                }
                if (Time.time<until) return;
                if (phase==0)
                {
                    Check(mission.Roster.All(n=>n.GetComponent<NavMeshAgent>().isOnNavMesh),"33 名 NPC 持續在合法人形導航區");
                    Check(mission.Roster.Count(n=>n.TravelledMeters>1)>=29,"至少 29 人在真實模擬中移動");
                    foreach (var tank in tanks)
                    {
                        Check(tank.TravelledMeters>3 && tank.GetComponent<NavMeshAgent>().isOnNavMesh,tank.name+" 實際巡邏 "+tank.TravelledMeters.ToString("F1")+"m");
                        float floor = Terrain.activeTerrain.SampleHeight(tank.transform.position)+Terrain.activeTerrain.transform.position.y;
                        File.AppendAllText(Report,tank.name+" 車體根節點離地="+(tank.transform.position.y-floor).ToString("F2")+"m\n");
                        Check(Mathf.Abs(tank.transform.position.y-floor)<.2f,tank.name+" 車體隨地形貼地");
                    }
                    Check(Quaternion.Angle(wheelRotation,wheel.localRotation)>2,"實際移動帶動坦克車輪");
                    Capture("NPC-Expansion-TankPatrol",tanks[0].transform.position+new Vector3(-11,7,12),tanks[0].transform.position+Vector3.up*1.5f);
                    var camp = Ground(MR2FLYCampExpansionSetup.Camps[0]);
                    Capture("NPC-Expansion-CampAndSmoke",camp+new Vector3(-85,45,-95),camp+Vector3.up*7);
                    ground = Ground(new Vector3(-350,0,-300));
                    Warp(guards[0],ground);
                    guards[0].transform.rotation = Quaternion.identity;
                    Fly(ground+new Vector3(0,4,60));
                    until = Time.time+3;
                    phase = 1;
                    return;
                }
                if (phase==1)
                {
                    var sense = guards[0].GetComponent<MR2FLYNpcAwareness>();
                    Check(mission.Drone.IsFlying,"原有 T 起飛流程實際運作");
                    Check(!sense.HasVisualContact && sense.Reaction==NpcReaction.Duty && sense.ShotsFired==0,"前方 60m 無人機不觸發遠距警戒");
                    Fly(ground+new Vector3(0,4,30));
                    until = Time.time+.15f;
                    phase = 2;
                    return;
                }
                if (phase==2)
                {
                    Check(guards[0].GetComponent<MR2FLYNpcAwareness>().ShotsFired==0,"進入視野後不會瞬間開火");
                    until = Time.time+1.4f;
                    phase = 3;
                    return;
                }
                if (phase==3)
                {
                    var sense = guards[0].GetComponent<MR2FLYNpcAwareness>();
                    File.AppendAllText(Report,"近距狀態：fly="+mission.Drone.IsFlying+" distance="+Vector3.Distance(mission.Drone.transform.position,guards[0].transform.position)+" visual="+sense.HasVisualContact+" reaction="+sense.Reaction+" shots="+sense.ShotsFired+"\n");
                    Check(sense.HasVisualContact && sense.Reaction==NpcReaction.Counterfire && sense.ShotsFired>0,"30m 持續目視後才確認並反擊");
                    wall = Wall(ground+new Vector3(0,5,15),new Vector3(14,10,2));
                    shots = sense.ShotsFired;
                    until = Time.time+1.2f;
                    phase = 4;
                    return;
                }
                if (phase==4)
                {
                    var sense = guards[0].GetComponent<MR2FLYNpcAwareness>();
                    Check(!sense.HasVisualContact && sense.ShotsFired==shots,"牆壁遮住無人機後不會繼續反擊");
                    Object.Destroy(wall);
                    Vector3 hearingGround = Ground(new Vector3(-350,0,-350));
                    Warp(guards[1],hearingGround);
                    guards[1].transform.rotation = Quaternion.identity;
                    Fly(hearingGround+new Vector3(0,3,-10));
                    until = Time.time+.65f;
                    phase = 5;
                    return;
                }
                if (phase==5)
                {
                    var sense = guards[1].GetComponent<MR2FLYNpcAwareness>();
                    File.AppendAllText(Report,"聽覺初始反應：fly="+mission.Drone.IsFlying+" visual="+sense.HasVisualContact+" reaction="+sense.Reaction+" shots="+sense.ShotsFired+"\n");
                    Check(!sense.HasVisualContact && sense.Reaction==NpcReaction.Investigate && sense.ShotsFired==0,"背後 10m 聲音只觸發調查，不透視開火");
                    ground = Ground(new Vector3(-350,0,-400));
                    worker = mission.Roster.First(n=>n.Duty==NpcDuty.Logistics);
                    Warp(worker,ground);
                    worker.transform.rotation = Quaternion.identity;
                    Warp(guards[2],Ground(ground+Vector3.right*20));
                    guards[2].transform.rotation = Quaternion.Euler(0,90,0);
                    wall = Wall(Ground(ground+new Vector3(10,0,10))+Vector3.up*5,new Vector3(8,10,8));
                    threat = ground+new Vector3(0,6,20);
                    Fly(threat);
                    until = Time.time+3.5f;
                    phase = 6;
                    return;
                }
                if (phase==6)
                {
                    var witness = worker.GetComponent<MR2FLYNpcAwareness>();
                    var helper = guards[2].GetComponent<MR2FLYNpcAwareness>();
                    Check(witness.HelpCalls>0 && helper.SupportCallsReceived>0,"目擊者呼叫附近守衛，守衛實際收到求援");
                    Check(helper.ShotsFired==0,"僅收到求援且視線受阻的守衛不直接開火");
                    Check(witness.HasCover && witness.HiddenAt(witness.CoverDestination,threat),"找到頭部及身體均被遮住的合法掩體點");
                    coverDeadline = Time.time+12;
                    until = 0;
                    phase = 7;
                    return;
                }
                if (phase==7)
                {
                    var sense = worker.GetComponent<MR2FLYNpcAwareness>();
                    bool hidden = sense.HasCover && sense.HiddenAt(worker.transform.position,threat);
                    var pose = worker.GetComponentInChildren<Animator>();
                    bool crouching = pose.GetCurrentAnimatorStateInfo(0).IsName("Crouch") && worker.GetComponent<NavMeshAgent>().velocity.sqrMagnitude<.05f;
                    if ((!hidden || !crouching) && Time.time<coverDeadline) return;
                    File.AppendAllText(Report,"掩體到達：reaction="+sense.Reaction+" destination="+sense.CoverDestination+" position="+worker.transform.position+" distance="+Vector3.Distance(worker.transform.position,sense.CoverDestination)+"\n");
                    Check(hidden,"NPC 實際走到無人機視線外，求援後仍繼續躲避");
                    Check(crouching,"抵達掩體後實際播放蹲伏動畫");
                    Capture("NPC-Expansion-CoverFromThreat",threat+Vector3.up*2,worker.transform.position+Vector3.up);
                    Capture("NPC-Expansion-CrouchCloseup",worker.transform.position+new Vector3(3.5f,1.5f,-4),worker.transform.position+Vector3.up*.8f);
                    mission.Drone.StopForRoundEnd();
                    until = Time.time+13;
                    phase = 8;
                    return;
                }
                Check(worker.GetComponent<MR2FLYNpcAwareness>().Reaction==NpcReaction.Duty,"威脅消失後恢復原職務");
                File.AppendAllText(Report,"PASS\n");
                Finish();
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL: "+error+"\n");
                Debug.LogException(error);
                Finish();
            }
        }

        static Vector3 Ground(Vector3 point)
        {
            point.y = Terrain.activeTerrain.SampleHeight(point)+Terrain.activeTerrain.transform.position.y;
            if (!NavMesh.SamplePosition(point,out var hit,8,new NavMeshQueryFilter {agentTypeID=0,areaMask=NavMesh.AllAreas})) throw new Exception("測試點沒有合法導航。");
            return hit.position;
        }
        static void Warp(MR2FLYNpcDutyAgent actor,Vector3 point)
        {
            actor.GetComponent<NavMeshAgent>().ResetPath();
            Check(actor.GetComponent<NavMeshAgent>().Warp(point),"測試人物合法放置："+actor.NpcId);
            actor.SetThreatened(true);
        }
        static void Fly(Vector3 point)
        {
            mission.Drone.ResetForRound(point,Quaternion.identity);
            if (keyboard==null) keyboard = InputSystem.AddDevice<Keyboard>("Camp Expansion Validation Keyboard");
            InputState.Change(keyboard,new KeyboardState(),InputUpdateType.Dynamic);
            // 無人機沿用按鍵上升沿；放開兩個實際遊戲幀後再按下，不改無人機程式。
            takeoffFrame = Time.frameCount+2;
        }
        static GameObject Wall(Vector3 center,Vector3 size)
        {
            var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.name = "Validation Temporary Cover";
            obstacle.transform.position = center;
            obstacle.transform.localScale = size;
            var carving = obstacle.AddComponent<NavMeshObstacle>();
            carving.shape = NavMeshObstacleShape.Box;
            carving.size = Vector3.one;
            carving.carving = true;
            Physics.SyncTransforms();
            return obstacle;
        }
        static void Capture(string name,Vector3 position,Vector3 lookAt)
        {
            var camera = new GameObject("Validation Evidence Camera",typeof(Camera)).GetComponent<Camera>();
            camera.transform.position = position;
            camera.transform.LookAt(lookAt);
            camera.fieldOfView = 55;
            camera.farClipPlane = 1500;
            MR2FLYBattlefieldSetup.Capture(camera,"Logs/"+name+".png",1440,900);
            Object.Destroy(camera.gameObject);
        }
        static void Check(bool condition,string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report,"通過："+text+"\n");
        }
        static void Finish()
        {
            if (keyboard!=null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            Application.runInBackground = background;
            EditorApplication.update -= Poll;
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
