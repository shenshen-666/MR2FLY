#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>無人機光學 HUD 驗證：鏡頭覆蓋、刻度尺、瞄準掃描名牌與遮蔽判定，並輸出截圖。</summary>
    [InitializeOnLoad]
    public static class MR2FLYDroneOpticsValidation
    {
        const string RequestKey = "MR2FLY.DroneOpticsValidation";
        const string Report = "Logs/Drone-Optics-PlayMode.txt";
        static MR2FLYBattlefieldMission mission;
        static MR2FLYNpcDutyAgent subject;
        static GameObject wall;
        static double opened;
        static float phaseTime;
        static int phase;

        static MR2FLYDroneOpticsValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0; mission = null;
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(RequestKey,false);
                    bool failed = SessionState.GetBool(RequestKey+".Failed",false);
                    if (!failed) File.AppendAllText(Report,"PASS\n");
                    if (SessionState.GetBool(RequestKey+".Exit",false)) EditorApplication.Exit(failed ? 1 : 0);
                }
            };
        }

        [MenuItem("MR2FLY/NPC/Validate Drone Optics HUD")]
        public static void Run() => Start(false);
        /// <summary>命令列入口：完成後自動關閉 Editor。</summary>
        public static void RunAndExit() => Start(true);

        static void Start(bool exit)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先停止 Play Mode。");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report,"無人機光學 HUD 驗證\n");
            SessionState.SetBool(RequestKey,true);
            SessionState.SetBool(RequestKey+".Failed",false);
            SessionState.SetBool(RequestKey+".Exit",exit);
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>90) throw new Exception("驗證逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (phase==0)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    mission.SelectAppearance(0);
                    var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                    var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                    ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                    Check(mission.BeginMission(),"部署並進入飛行");
                    var optics = Object.FindFirstObjectByType<MR2FLYDroneOptics>();
                    Check(optics!=null,"光學 HUD 元件已建立");
                    var lens = GameObject.Find("Drone Lens");
                    Check(lens!=null && lens.activeInHierarchy && lens.GetComponent<UnityEngine.UI.Image>().material.shader.name=="MR2FLY/UI/Drone Lens","鏡頭覆蓋使用 Drone Lens 著色器且顯示中");
                    Check(GameObject.Find("Altitude Ladder")!=null && GameObject.Find("Range Ladder")!=null,"左右刻度尺已建立");
                    // 選一名非指定目標的哨兵，停住並放在無人機正前方。
                    subject = mission.Roster.First(n=>n!=mission.Target && n.Duty==NpcDuty.Guard);
                    var awareness = subject.GetComponent<MR2FLYNpcAwareness>(); if (awareness!=null) awareness.enabled = false;
                    var agent = subject.GetComponent<NavMeshAgent>();
                    Vector3 ground = Ground(new Vector3(-350,0,-300));
                    agent.ResetPath(); agent.Warp(ground); agent.isStopped = true;
                    subject.enabled = false;
                    var cam = mission.Drone.GetComponentInChildren<Camera>();
                    mission.Drone.ResetForRound(ground+new Vector3(0,3f,-18f),Quaternion.identity);
                    phaseTime = Time.time; phase = 1; return;
                }
                if (phase==1 && Time.time-phaseTime>.3f)
                {
                    // 先放在圓環外，確保掃描進度從零開始。
                    AimAt(new Vector2(420,0));
                    phaseTime = Time.time; phase = 11; return;
                }
                if (phase==11 && Time.time-phaseTime>1f)
                {
                    Check(!Optics().IsLocked(subject),"圓環外的人物不會被掃描");
                    // 人物放在圓環內但偏離中心（舊版 70 像素瞄準範圍之外）。
                    AimAt(new Vector2(110,40));
                    phaseTime = Time.time; phase = 2; return;
                }
                if (phase==2 && Time.time-phaseTime>.2f && Time.time-phaseTime<.4f)
                {
                    Check(!Optics().IsLocked(subject),"未達停留時間前不顯示名牌");
                    phase = 3; return;
                }
                if (phase==3 && Time.time-phaseTime>1.2f)
                {
                    Check(Optics().IsLocked(subject) && Optics().VisibleTagCount>=1,"圓環內偏離中心的人物也能掃出名牌");
                    var scanTag = Optics().GetComponentsInChildren<Transform>().First(t=>t.name=="Scan Tag");
                    var texts = scanTag.GetComponentsInChildren<UnityEngine.UI.Text>().Select(t=>t.text).ToArray();
                    string all = string.Join(" | ",texts);
                    File.AppendAllText(Report,"名牌內容："+all+"\n");
                    Check(texts.Any(t=>t.StartsWith("人員 ")) && all.Contains("距離") && all.Contains("身高") && all.Contains("狀態"),"名牌含代號、距離、身高與狀態");
                    Check(mission.Appearances.All(a=>!all.Contains(a.DisplayName)) && !all.Contains("目標"),"名牌不透露外貌名稱或是否為目標");
                    ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Tag.png");
                    phaseTime = Time.time; phase = 31; return;
                }
                if (phase==31 && Time.time-phaseTime>.3f)
                {
                    AimAt(new Vector2(-120,-60));
                    phaseTime = Time.time; phase = 32; return;
                }
                if (phase==32 && Time.time-phaseTime>1f)
                {
                    Check(Optics().IsLocked(subject),"掃出後在圓環內移動，名牌持續顯示");
                    AimAt(new Vector2(420,0));
                    phaseTime = Time.time; phase = 33; return;
                }
                if (phase==33 && Time.time-phaseTime>1.2f)
                {
                    Check(!Optics().IsLocked(subject),"離開圓環後名牌消失");
                    AimAt(Vector2.zero);
                    phaseTime = Time.time; phase = 34; return;
                }
                if (phase==34 && Time.time-phaseTime>1.2f)
                {
                    Check(Optics().IsLocked(subject),"回到圓環內可重新掃描");
                    // 在人物與鏡頭之間放牆，名牌應在保留時間後消失。
                    var cam = mission.Drone.GetComponentInChildren<Camera>();
                    Vector3 chest = subject.transform.position+Vector3.up*1.2f;
                    wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wall.name = "Optics Validation Wall";
                    wall.transform.position = Vector3.Lerp(cam.transform.position,chest,.5f);
                    wall.transform.rotation = Quaternion.LookRotation(chest-cam.transform.position);
                    wall.transform.localScale = new Vector3(4,4,.3f);
                    Physics.SyncTransforms();
                    phaseTime = Time.time; phase = 4; return;
                }
                if (phase==4 && Time.time-phaseTime>1.2f)
                {
                    Check(!Optics().IsLocked(subject),"有遮蔽物時無法掃描（不透視）");
                    Object.Destroy(wall);
                    // 高空俯視截圖，檢查刻度尺與鏡框。
                    mission.Drone.transform.position = subject.transform.position+new Vector3(0,60,-90);
                    Physics.SyncTransforms();
                    phaseTime = Time.time; phase = 5; return;
                }
                if (phase==5 && Time.time-phaseTime>1f)
                {
                    ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Overview.png");
                    phaseTime = Time.time; phase = 6; return;
                }
                if (phase==6 && Time.time-phaseTime>.5f) Finish();
            }
            catch (Exception error)
            {
                SessionState.SetBool(RequestKey+".Failed",true);
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                Finish();
            }
        }

        /// <summary>移動機身，讓人物胸口出現在畫面中心偏移 canvasOffset（1080p 畫布像素）處、距離 18 公尺。</summary>
        static void AimAt(Vector2 canvasOffset)
        {
            var cam = mission.Drone.GetComponentInChildren<Camera>();
            var drone = mission.Drone.transform;
            var body = mission.Drone.GetComponent<Rigidbody>();
            if (body!=null) { body.isKinematic = true; body.linearVelocity = Vector3.zero; }
            float scale = Optics().GetComponentInChildren<Canvas>().scaleFactor;
            Vector2 screen = new Vector2(Screen.width,Screen.height)*.5f+canvasOffset*scale;
            Vector3 direction = cam.ScreenPointToRay(screen).direction;
            Vector3 point = subject.transform.position+Vector3.up*1.2f;
            Vector3 offset = cam.transform.position-drone.position;
            drone.position = point-direction*18f-offset;
            if (body!=null) body.position = drone.position;
            Physics.SyncTransforms();
            var s = cam.WorldToScreenPoint(point);
            File.AppendAllText(Report,$"人物胸口畫面座標：{s.x:0},{s.y:0}（畫面 {Screen.width}x{Screen.height}，目標偏移 {canvasOffset}）\n");
        }

        static MR2FLYDroneOptics Optics() => Object.FindFirstObjectByType<MR2FLYDroneOptics>();

        static Vector3 Ground(Vector3 point)
        {
            point.y = Terrain.activeTerrain.SampleHeight(point)+.1f;
            if (!NavMesh.SamplePosition(point,out var hit,5,NavMesh.AllAreas)) throw new Exception("測試位置缺少導航區。");
            return hit.position;
        }

        static void Check(bool condition,string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            File.AppendAllText(Report,"通過："+text+"\n");
        }

        static void Finish()
        {
            EditorApplication.update -= Poll;
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
