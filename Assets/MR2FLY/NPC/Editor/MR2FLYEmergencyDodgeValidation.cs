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
    public static class MR2FLYEmergencyDodgeValidation
    {
        const string Request = "MR2FLY.EmergencyDodge.Proof";
        const string Report = "Logs/NPC-Emergency-Dodge-PlayMode.txt";
        static int phase;
        static float until;
        static double opened;
        static MR2FLYBattlefieldMission mission;
        static MR2FLYNpcDutyAgent guard,worker;
        static Keyboard keyboard;
        static bool background;
        static Vector3 origin;
        static int takeoffFrame = -1;

        static MR2FLYEmergencyDodgeValidation()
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
        [MenuItem("MR2FLY/NPC/Validate Three Meter Emergency Dodge")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play Mode。");
            File.WriteAllText(Report,DateTime.Now+" 三公尺俯衝緊急閃避驗證\n");
            SessionState.SetBool(Request,true);
            EditorApplication.isPlaying = true;
        }
        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>100) throw new Exception("緊急閃避測試逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (takeoffFrame>=0 && Time.frameCount>=takeoffFrame)
                {
                    InputState.Change(keyboard,new KeyboardState(Key.T),InputUpdateType.Dynamic);
                    takeoffFrame = -1;
                }
                if (Time.time<until) return;
                if (phase==-1)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    mission.SelectRegion(new Vector2(.42f,.15f));
                    Check(mission.BeginMission(),"測試任務正常部署");
                    guard = mission.Roster.First(n=>n.Duty==NpcDuty.Guard);
                    worker = mission.Roster.First(n=>n.Duty==NpcDuty.Logistics);
                    Check(guard.GetComponentInChildren<Animator>().runtimeAnimatorController!=null && worker.GetComponentInChildren<Animator>().runtimeAnimatorController!=null,"兩種人物皆保留動畫控制器引用");
                    Place(guard,new Vector3(-350,0,-300));
                    Place(worker,new Vector3(-370,0,-320));
                    mission.Drone.ResetForRound(guard.transform.position+new Vector3(0,3,8),Quaternion.identity);
                    keyboard = InputSystem.AddDevice<Keyboard>("Emergency Dodge Validation Keyboard");
                    InputState.Change(keyboard,new KeyboardState(),InputUpdateType.Dynamic);
                    takeoffFrame = Time.frameCount+2;
                    until = Time.time+2;
                    phase = 0;
                    return;
                }
                if (phase==0)
                {
                    Check(mission.Drone.IsFlying,"使用原有 T 起飛後進行距離測試");
                    if (!mission.Drone.BeginStrike(38.8889f,35,2.4f,45,.01f,1.8f)) { until=Time.time+.2f; return; }
                    mission.Drone.EndStrike();
                    // 固定測試平台，只控制距離／俯衝旗標，避免真實碰撞提前結束觀察。
                    mission.enabled = false;
                    mission.Drone.enabled = false;
                    var body = mission.Drone.GetComponent<Rigidbody>();
                    body.isKinematic = true;
                    body.detectCollisions = false;
                    Near(guard,2.8f);
                    until = Time.time+.25f;
                    phase = 1;
                    return;
                }
                var alert = guard.GetComponent<MR2FLYNpcAwareness>();
                if (phase==1)
                {
                    Check(alert.EmergencyDodges==0,"普通飛行接近 2.8m 不觸發俯衝閃避");
                    Near(guard,4.5f);
                    until = Time.time+.15f;
                    phase = 2;
                    return;
                }
                if (phase==2)
                {
                    Check(mission.Drone.BeginStrike(38.8889f,35,2.4f,45,.01f,1.8f),"原控制器已完成起飛並接受俯衝模式");
                    until = Time.time+.2f;
                    phase = 3;
                    return;
                }
                if (phase==3)
                {
                    Check(alert.EmergencyDodges==0,"俯衝模式但距離 4.5m 時不提前翻滾");
                    origin = guard.transform.position;
                    Near(guard,2.8f);
                    until = Time.time+.16f;
                    phase = 4;
                    return;
                }
                if (phase==4)
                {
                    File.AppendAllText(Report,"急閃狀態：active="+mission.IsActive+" flying="+mission.Drone.IsFlying+" strike="+mission.Drone.IsStrikeMode+" distance="+Vector3.Distance(guard.transform.position+Vector3.up*.9f,mission.Drone.transform.position)+" count="+alert.EmergencyDodges+" dodging="+alert.IsDodging+"\n");
                    Check(alert.EmergencyDodges==1 && alert.IsDodging,"俯衝進入 3m 後立即觸發緊急閃避");
                    Check(alert.LastDodgeAnimation=="DodgeRoll" && guard.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("DodgeRoll"),"持槍守衛實際播放翻滾動畫");
                    float distance = Vector3.Distance(origin,guard.transform.position);
                    Check(distance>.05f && distance<2.8f && guard.GetComponent<NavMeshAgent>().isOnNavMesh,"翻滾沿合法路線移動，沒有瞬移");
                    Capture(guard,"NPC-Emergency-Dodge-Roll");
                    until = Time.time+.2f;
                    phase = 5;
                    return;
                }
                if (phase==5)
                {
                    Check(alert.EmergencyDodges==1,"同一次近距俯衝不連續觸發翻滾");
                    Near(worker,2.8f);
                    until = Time.time+.16f;
                    phase = 6;
                    return;
                }
                if (phase==6)
                {
                    var reaction = worker.GetComponent<MR2FLYNpcAwareness>();
                    Check(reaction.EmergencyDodges==1 && reaction.IsDodging,"非武裝 NPC 同樣能在三公尺內急閃");
                    Check(reaction.LastDodgeAnimation=="DodgeSlide" && worker.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName("DodgeSlide"),"非武裝 NPC 實際播放低身滑步動畫");
                    Capture(worker,"NPC-Emergency-Dodge-Slide");
                    mission.ResolveImpact(worker.transform.position);
                    Check(worker.IsDead && mission.CollateralKills>=1,"閃避中仍照原爆炸範圍受傷，沒有無敵判定");
                    File.AppendAllText(Report,"PASS\n");
                    Finish();
                }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL: "+error+"\n");
                Debug.LogException(error);
                Finish();
            }
        }
        static void Place(MR2FLYNpcDutyAgent actor,Vector3 point)
        {
            point.y = Terrain.activeTerrain.SampleHeight(point)+Terrain.activeTerrain.transform.position.y;
            if (!NavMesh.SamplePosition(point,out var hit,5,new NavMeshQueryFilter {agentTypeID=0,areaMask=NavMesh.AllAreas})) throw new Exception("缺少測試地面。");
            actor.GetComponent<NavMeshAgent>().ResetPath();
            actor.GetComponent<NavMeshAgent>().Warp(hit.position);
            actor.SetThreatened(true);
            actor.transform.rotation = Quaternion.identity;
        }
        static void Near(MR2FLYNpcDutyAgent actor,float meters)
        {
            Vector3 point = actor.transform.position+Vector3.up*.9f+Vector3.forward*meters;
            mission.Drone.transform.position = point;
            mission.Drone.GetComponent<Rigidbody>().position = point;
            Physics.SyncTransforms();
        }
        static void Capture(MR2FLYNpcDutyAgent actor,string name)
        {
            var camera = new GameObject("Dodge Evidence Camera",typeof(Camera)).GetComponent<Camera>();
            camera.transform.position = actor.transform.position+new Vector3(3,1.8f,-4);
            camera.transform.LookAt(actor.transform.position+Vector3.up*.8f);
            camera.fieldOfView = 42;
            MR2FLYBattlefieldSetup.Capture(camera,"Logs/"+name+".png",1000,800);
            Object.Destroy(camera.gameObject);
        }
        static void Check(bool condition,string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            File.AppendAllText(Report,"通過："+message+"\n");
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
