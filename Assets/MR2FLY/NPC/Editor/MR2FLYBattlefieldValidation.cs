#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    [InitializeOnLoad]
    public static class MR2FLYBattlefieldValidation
    {
        const string RequestKey = "MR2FLY.Battlefield.Proof";
        const string Report = "Logs/NPC-Battlefield-PlayMode.txt";
        static MR2FLYBattlefieldMission mission;
        static Keyboard keyboard;
        static double opened;
        static float phaseTime;
        static int phase;
        static int scenario;
        static int shots;
        static float shootProgress;
        static bool background;
        static MR2FLYNpcDutyAgent guard;
        static GameObject wall;

        static MR2FLYBattlefieldValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup;
                    phase = 0;
                    scenario = SessionState.GetInt(RequestKey+".Case",0);
                    background = Application.runInBackground;
                    Application.runInBackground = true;
                    mission = null;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
                    if (SessionState.GetBool(RequestKey+".Failed",false) || scenario>=2)
                    {
                        SessionState.SetBool(RequestKey,false);
                        if (!SessionState.GetBool(RequestKey+".Failed",false)) File.AppendAllText(Report,"PASS\n");
                    }
                    else
                    {
                        SessionState.SetInt(RequestKey+".Case",scenario+1);
                        EditorApplication.delayCall += ()=>EditorApplication.isPlaying=true;
                    }
                }
            };
        }

        [MenuItem("MR2FLY/NPC/Validate Battlefield Mission Play Mode")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 BattlefieldMission。");
            File.WriteAllText(Report,"PC 戰場部署／局部反應／擊殺結算驗證\n");
            SessionState.SetBool(RequestKey,true);
            SessionState.SetBool(RequestKey+".Failed",false);
            SessionState.SetInt(RequestKey+".Case",0);
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>160) throw new Exception("遊戲模擬逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (phase==0)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    Check(mission!=null && mission.Roster.Count==48,"固定人口 48 人已載入");
                    Check(mission.Roster.Select(n=>n.NpcId).Distinct().Count()==48,"全部 NPC 身份唯一");
                    Check(mission.Roster.Select(n=>n.Duty).Distinct().Count()==4,"四種職務皆存在");
                    var armed = mission.Roster.Where(n=>n.Duty==NpcDuty.Guard).Select(n=>n.GetComponentInChildren<Animator>()).ToArray();
                    Check(armed.Length==12 && armed.All(a=>a.isHuman && a.GetBoneTransform(HumanBodyBones.Head).name=="Bip001 Head"),"十二名持槍哨兵保留有效新士兵骨架");
                    Check(mission.Appearances.All(p=>p.Prefab.GetComponentInChildren<Animator>().avatar.name.Contains("Survivalist")),"四種任務目標仍保留 Survivalist 外貌差異");
                    Check(!mission.Drone.gameObject.activeSelf,"部署前無人機未啟用");
                    Check(!mission.BeginMission(),"未選部署區域禁止開始");
                    Check(Object.FindFirstObjectByType<MR2FLYMissionController>()==null && Object.FindObjectsByType<MR2FLYCheckpointRing>(FindObjectsSortMode.None).Length==0,"舊任務與透露目標的光圈未執行");
                    Check(mission.Appearances.Length==4 && mission.Appearances.All(p=>p.Prefab!=null && p.Portrait!=null && p.VisualTraits.Contains("＋")),"四組外貌均有 Prefab、實際照片與兩項特徵");
                    mission.SelectAppearance(scenario);
                    if (scenario==0)
                    {
                        var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                        File.WriteAllBytes("Logs/NPC-Battlefield-Deployment.png",screenshot.EncodeToPNG());
                        Object.Destroy(screenshot);
                    }
                    var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                    var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                    ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                    Check(mission.BeginMission(),"透過地圖點擊選區後能部署並開始");
                    Check(!mission.BeginMission(),"連按開始不會重複生成目標");
                    Check(mission.Roster.Count==49 && mission.Target.GetComponent<NavMeshAgent>().isOnNavMesh,"生成獨立目標並加入 NPC 名冊");
                    Check(Vector2.Distance(new Vector2(mission.Target.transform.position.x,mission.Target.transform.position.z),new Vector2(mission.SelectedCenter.x,mission.SelectedCenter.z))<=mission.DeploymentRadius,"目標隨機生成在選定區域內");
                    Check(Vector3.Distance(mission.Drone.transform.position,mission.Target.transform.position)>250f,"無人機隨機出生且遠離目標");
                    Check(mission.Drone.gameObject.activeSelf && !GameObject.Find("NPC Prototype Camera"),"直接交接無人機視角，沒有展示目標鏡頭");
                    phaseTime = Time.time;
                    phase = 1;
                    return;
                }
                if (phase==1 && Time.time-phaseTime> (scenario==0 ? 24f : 5f))
                {
                    Check(mission.Target.TravelledMeters>0.2f,"部署目標已自行活動");
                    Check(mission.Roster.All(n=>n.GetComponent<NavMeshAgent>().isOnNavMesh),"所有 NPC 均位於導航區");
                    if (scenario==0)
                    {
                        Check(mission.Roster.Count(n=>n.Duty!=NpcDuty.Rest && n.TravelledMeters>1f)>=33,"至少 33 名非休息人員在真實模擬中移動超過一公尺");
                        Check(mission.Roster.Count(n=>n.ConversationsStarted>0)>=8,"各營地雙人交談已實際開始");
                        foreach (var actor in mission.Roster.Where(n=>n.GetComponent<NavMeshAgent>().velocity.magnitude>0.5f).Take(4))
                            File.AppendAllText(Report,"人物移動朝向："+actor.NpcId+" dot="+Vector3.Dot(actor.GetComponentInChildren<Animator>().bodyRotation*Vector3.forward,actor.GetComponent<NavMeshAgent>().velocity.normalized)+"\n");
                        ScreenCapture.CaptureScreenshot("Logs/NPC-Battlefield-Flight.png");
                        guard = mission.Roster.First(n=>n.Duty==NpcDuty.Guard);
                        Vector3 ground = Ground(new Vector3(-350,0,-300));
                        Warp(guard,ground);
                        guard.transform.rotation = Quaternion.identity;
                        mission.Drone.ResetForRound(ground+new Vector3(0,1.6f,12f),Quaternion.identity);
                        keyboard = InputSystem.AddDevice<Keyboard>("Battlefield Validation Keyboard");
                        InputState.Change(keyboard,new KeyboardState(Key.T),InputUpdateType.Dynamic);
                        shootProgress = 0;
                        phaseTime = Time.time;
                        phase = 2;
                    }
                    else if (scenario==1) TestWrongOnly();
                    else
                    {
                        Vector3 ground = Ground(new Vector3(-420,0,-320));
                        Warp(mission.Target,ground);
                        mission.Target.GetComponent<MR2FLYNpcAwareness>().enabled = false;
                        mission.Drone.ResetForRound(ground+Vector3.up*7f,Quaternion.identity);
                        keyboard = InputSystem.AddDevice<Keyboard>("Battlefield Collision Keyboard");
                        InputState.Change(keyboard,new KeyboardState(Key.T),InputUpdateType.Dynamic);
                        phaseTime = Time.time;
                        phase = 6;
                    }
                    return;
                }
                if (phase==2)
                {
                    var pose = guard.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0);
                    if (pose.IsName("Shoot")) shootProgress = Mathf.Max(shootProgress,pose.normalizedTime);
                }
                if (phase==2 && Time.time-phaseTime>2.5f)
                {
                    if (shootProgress<=.35f && Time.time-phaseTime<4.5f) return;
                    InputState.Change(keyboard,new KeyboardState(),InputUpdateType.Dynamic);
                    Check(mission.Drone.IsFlying,"原有 T 起飛輸入實際生效");
                    var awareness = guard.GetComponent<MR2FLYNpcAwareness>();
                    Check(awareness.HasVisualContact && awareness.Reaction==NpcReaction.Counterfire && awareness.ShotsFired>0,"守衛目視飛行無人機後實際反擊");
                    File.AppendAllText(Report,"實際射擊動畫進度："+shootProgress+"\n");
                    Check(shootProgress>.35f,"反擊時射擊動畫實際播放，沒有立刻被待機覆蓋");
                    wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.name = "Validation Occlusion Wall";
                    wall.transform.position = guard.transform.position+new Vector3(0,4,6);
                    wall.transform.localScale = new Vector3(12,8,1);
                    shots = awareness.ShotsFired;
                    phaseTime = Time.time;
                    phase = 3;
                    return;
                }
                if (phase==3 && Time.time-phaseTime>1.2f)
                {
                    var awareness = guard.GetComponent<MR2FLYNpcAwareness>();
                    Check(!awareness.HasVisualContact && awareness.ShotsFired==shots,"牆壁阻斷目視，守衛停止射擊");
                    mission.Drone.StopForRoundEnd();
                    Object.Destroy(wall);
                    var worker = mission.Roster.First(n=>n.Duty==NpcDuty.Logistics).GetComponent<MR2FLYNpcAwareness>();
                    worker.ReceiveThreat(worker.transform.position+Vector3.forward*10,true);
                    Check(worker.Reaction==NpcReaction.Cover || worker.Reaction==NpcReaction.Flee,"補給兵對直接威脅選擇掩蔽或撤離");
                    phaseTime = Time.time;
                    phase = 4;
                    return;
                }
                if (phase==4 && Time.time-phaseTime>13f)
                {
                    Check(guard.GetComponent<MR2FLYNpcAwareness>().Reaction==NpcReaction.Duty,"失去聲音與目視線索後返回原職務");
                    var target = mission.Target;
                    var nearby = mission.Roster.Where(n=>n!=target).Take(2).ToArray();
                    Warp(nearby[0],target.transform.position+Vector3.right);
                    Warp(nearby[1],target.transform.position-Vector3.right);
                    int expected = mission.Roster.Count(n=>n!=target && Vector3.Distance(n.transform.position,target.transform.position)<=BlastRadius());
                    mission.ResolveImpact(target.transform.position);
                    Check(mission.TargetKilled && target.IsDead && mission.CollateralKills==expected && expected>=2,"同一爆炸逐一擊殺目標與至少兩名旁人");
                    Check(mission.Score==100-30*expected,"目標成功，附帶傷亡逐人扣分");
                    mission.ResolveImpact(target.transform.position);
                    Check(mission.CollateralKills==expected,"重複撞擊事件不會重複結算");
                    ScreenCapture.CaptureScreenshot("Logs/NPC-Battlefield-Result.png");
                    Finish();
                    return;
                }
                if (phase==6 && Time.time-phaseTime>1.6f)
                {
                    Check(mission.Drone.IsFlying,"碰撞案例已完成原有起飛流程");
                    mission.Drone.GetComponent<Rigidbody>().rotation = Quaternion.Euler(85,0,0);
                    InputState.Change(keyboard,new KeyboardState(Key.LeftShift),InputUpdateType.Dynamic);
                    phaseTime = Time.time;
                    phase = 7;
                    return;
                }
                if (phase==7)
                {
                    if (!mission.HasResult && Time.time-phaseTime<8f) return;
                    Check(mission.HasResult && mission.TargetKilled,"實際 Shift 俯衝碰撞地面，StrikeImpact 接入新結算並擊殺目標");
                    Check(mission.CollateralKills==0 && mission.Score==100,"只有指定目標死亡時得到完整目標分數");
                    mission.Restart();
                    phaseTime = Time.time;
                    phase = 8;
                    return;
                }
                if (phase==8)
                {
                    var restarted = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    if (restarted==null || restarted.Roster.Count==0) return;
                    Check(!restarted.IsActive && !restarted.HasResult && restarted.Roster.Count==48,"Editor 重新部署能回到初始規劃畫面");
                    Finish();
                }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL: "+error+"\n");
                SessionState.SetBool(RequestKey+".Failed",true);
                Debug.LogException(error);
                Finish();
            }
        }

        static void TestWrongOnly()
        {
            Warp(mission.Target,Ground(new Vector3(-460,0,-260)));
            var other = mission.Roster.First(n=>n!=mission.Target);
            Warp(other,Ground(new Vector3(-460,0,-310)));
            mission.ResolveImpact(other.transform.position);
            Check(!mission.TargetKilled && !mission.Target.IsDead && mission.CollateralKills>=1 && mission.Score<0,"只誤殺而目標存活時，任務不成功且扣分");
            Finish();
        }
        static float BlastRadius() => new SerializedObject(mission).FindProperty("explosionRadius").floatValue;
        static Vector3 Ground(Vector3 point)
        {
            point.y = Terrain.activeTerrain.SampleHeight(point)+.1f;
            if (!NavMesh.SamplePosition(point,out var hit,5,NavMesh.AllAreas)) throw new Exception("測試位置缺少導航區。");
            return hit.position;
        }
        static void Warp(MR2FLYNpcDutyAgent npc,Vector3 point)
        {
            var agent = npc.GetComponent<NavMeshAgent>();
            agent.ResetPath();
            Check(agent.Warp(Ground(point)),"測試人物能放置於合法導航地面");
        }
        static void Check(bool condition,string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report,"案例 "+scenario+" 通過："+text+"\n");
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
