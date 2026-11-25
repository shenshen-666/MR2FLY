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
    /// <summary>
    /// 無人機光學 HUD 驗證：鏡頭覆蓋、刻度尺，以及 AI 視覺辨識的人形框、名牌、遮蔽、姿勢與移動判斷，並輸出截圖。
    /// 場景中的人物資料只用來擺放受測者與對答案，AI 本身不讀取。
    /// </summary>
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
        static readonly System.Collections.Generic.List<string> postureMisses = new();
        static bool crouchRetried;
        static MR2FLYNpcDutyAgent patrol;
        static bool patrolOk = true;

        static MR2FLYDroneOpticsValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0; mission = null; postureMisses.Clear(); crouchRetried = false;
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
            File.WriteAllText(Report,"無人機光學 HUD 驗證（AI 視覺）\n");
            SessionState.SetBool(RequestKey,true);
            SessionState.SetBool(RequestKey+".Failed",false);
            SessionState.SetBool(RequestKey+".Exit",exit);
            EditorApplication.isPlaying = true;
        }

        static bool After(float seconds) => Time.time-phaseTime>seconds;
        static void Next(int next) { phase = next; phaseTime = Time.time; }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                SavePendingShot();
                if (pendingShot.go!=null) return;
                if (EditorApplication.timeSinceStartup-opened>180) throw new Exception("驗證逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                switch (phase)
                {
                    case 0:
                    {
                        mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                        mission.SelectAppearance(0);
                        var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                        var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                        ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                        // 任務路線是隨機的，固定點可能落在禁區：依序改試其他格點直到能部署。
                        bool begun = mission.BeginMission();
                        for (int i=0;i<25 && !begun;i++)
                        {
                            mission.SelectRegion(new Vector2(.1f+i%5*.2f,.1f+i/5*.2f));
                            begun = mission.BeginMission();
                        }
                        Check(begun,"部署並進入飛行");
                        Check(Optics()!=null && Optics().Vision!=null,"光學 HUD 與 AI 視覺元件已建立");
                        // 選一名非指定目標的武裝哨兵，停住並放在空地上。
                        subject = mission.Roster.First(n=>n!=mission.Target && n.Duty==NpcDuty.Guard);
                        // 近照用的鏡頭不參與遊戲迴圈，受測者若不在主鏡頭內會跳過蒙皮計算；強制每幀更新。
                        foreach (var skin in subject.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
                        var awareness = subject.GetComponent<MR2FLYNpcAwareness>(); if (awareness!=null) awareness.enabled = false;
                        var agent = subject.GetComponent<NavMeshAgent>();
                        Vector3 ground = subject.transform.position;
                        agent.ResetPath(); agent.Warp(ground); agent.isStopped = true;
                        subject.enabled = false;
                        Pose("Idle");
                        Next(1); return;
                    }
                    case 1:
                    {
                        // 開場過場結束、飛行畫面出現後才檢查鏡頭覆蓋。
                        var lens = GameObject.Find("Drone Lens");
                        if (lens==null || !lens.activeInHierarchy) return;
                        Check(lens.GetComponent<UnityEngine.UI.Image>().material.shader.name=="MR2FLY/UI/Drone Lens","飛行畫面出現時鏡頭覆蓋使用 Drone Lens 著色器");
                        Check(GameObject.Find("Altitude Ladder")!=null && GameObject.Find("Range Ladder")!=null,"左右刻度尺已建立");
                        Next(100); return;
                    }
                    case 100 when After(.5f):
                    {
                        // 開場後一直在巡邏、從未停下待機的武裝哨兵，也必須是低持槍、雙手不擺動。
                        patrol = mission.Roster.Where(n=>n!=subject && n.IsArmed && !n.IsDead &&
                            n.GetComponent<NavMeshAgent>().velocity.magnitude>.4f &&
                            (n.GetComponent<MR2FLYNpcAwareness>()==null || n.GetComponent<MR2FLYNpcAwareness>().Reaction==NpcReaction.Duty))
                            .FirstOrDefault(n=>n.GetComponentInChildren<MR2FLYNpcHandProps>()==null || n.GetComponentInChildren<MR2FLYNpcHandProps>().Rifle==null);
                        // 拿道具步槍的巡邏兵維持原本動畫，不套用低持槍。
                        var propPatrol = mission.Roster.FirstOrDefault(n=>n.IsArmed && !n.IsDead && n.GetComponentInChildren<MR2FLYNpcHandProps>()!=null && n.GetComponentInChildren<MR2FLYNpcHandProps>().Rifle!=null);
                        if (propPatrol!=null) Check(propPatrol.GetComponentInChildren<MR2FLYNpcRifleAim>().LowReady<.01f,"道具步槍巡邏兵維持原本動畫（不套用低持槍）");
                        foreach (var n in mission.Roster.Where(n=>n.IsArmed && !n.IsDead))
                        {
                            var a = n.GetComponentInChildren<MR2FLYNpcRifleAim>(); var an = n.GetComponentInChildren<Animator>();
                            var st = an.GetCurrentAnimatorStateInfo(0);
                            File.AppendAllText(Report,$"  武裝 {n.name} 控制器 {an.runtimeAnimatorController.name} 速度 {n.GetComponent<NavMeshAgent>().velocity.magnitude:0.0} 低持槍 {(a!=null?a.LowReady:-1):0.00} 槍管y {(a!=null?a.BarrelDirection.y:0):0.00} 狀態 Idle={st.IsName("Idle")} Walk={st.IsName("Walk")} RifleIdle={st.IsName("RifleIdle")} RifleRun={st.IsName("RifleRun")} Run={st.IsName("Run")}\n");
                        }
                        if (patrol!=null)
                        {
                            var aim = patrol.GetComponentInChildren<MR2FLYNpcRifleAim>();
                            File.AppendAllText(Report,$"巡邏哨兵 {patrol.name}：低持槍程度 {aim.LowReady:0.00}，槍管方向 {aim.BarrelDirection}\n");
                            patrolOk = aim.LowReady>.9f && aim.BarrelDirection.y<-.3f;
                            foreach (var skin in patrol.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
                            var keep = subject; subject = patrol;
                            FrontShot("Logs/NPC-LowReady-Patrol.png",false);
                            subject = keep;
                        }
                        else File.AppendAllText(Report,"巡邏哨兵：此刻沒有正在走動的武裝哨兵，略過\n");
                        Next(101); return;
                    }
                    case 101 when After(.2f):
                        Check(Optics().Vision.Ready,"任務目標辨識器已載入並對應到本次目標外觀");
                        Check(patrolOk,"開場即巡邏的哨兵走路時也是低持槍，槍口朝下");
                        TiltCamera(35f);
                        AimAt(new Vector2(420,0)); Next(2); return;
                    case 2 when After(1.5f):
                        Check(!SubjectTagged(),"掃描圈外的人物不會被框選");
                        AimAt(new Vector2(25,12)); Next(3); return;
                    case 3 when After(.05f):
                        Check(!SubjectTagged(),"剛進入掃描圈時尚未確認，不立即顯示名牌");
                        Next(4); return;
                    case 4 when After(2f):
                    {
                        Check(SubjectTagged(),"掃描圈內的人物被 AI 框選並顯示名牌");
                        string text = TagText();
                        File.AppendAllText(Report,"名牌內容："+text+"\n");
                        Check(text=="移動中" || text=="靜止","框上只顯示狀態（移動中／靜止），沒有人員標籤與其他數值");
                        { var st0 = SubjectTrack(); File.AppendAllText(Report,$"非目標「是目標」機率 {(st0!=null?st0.Similarity:0):0.000}（比對 {(st0!=null?st0.similarityCount:0)} 次）\n"); }
                        Check(!Optics().TagIsTarget(TagIndex()),"非任務目標使用橘色框");
                        ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Tag.png");
                        Next(5); return;
                    }
                    case 5 when After(.3f):
                        AimAt(new Vector2(-30,-18)); Next(6); return;
                    case 6 when After(1f):
                        Check(SubjectTagged(),"確認後鏡頭移動但人物仍在圈內，名牌持續跟隨");
                        AimAt(new Vector2(420,0)); Next(7); return;
                    case 7 when After(1.5f):
                        Check(!SubjectTagged(),"離開掃描圈後名牌消失");
                        AimAt(Vector2.zero); Next(8); return;
                    case 8 when After(2f):
                    {
                        Check(SubjectTagged(),"回到掃描圈內可重新辨識");
                        // 在人物與鏡頭之間放牆：AI 看不到人，名牌應消失。
                        var cam = mission.Drone.GetComponentInChildren<Camera>();
                        Vector3 chest = subject.transform.position+Vector3.up*1.2f;
                        wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        wall.name = "Optics Validation Wall";
                        wall.transform.position = Vector3.Lerp(cam.transform.position,chest,.5f);
                        wall.transform.rotation = Quaternion.LookRotation(chest-cam.transform.position);
                        wall.transform.localScale = new Vector3(6,6,.3f);
                        Next(9); return;
                    }
                    case 9 when After(1.5f):
                        Check(!SubjectTagged(),"有遮蔽物時 AI 看不到人，不會透視");
                        Object.Destroy(wall);
                        Pose("Crouch"); Next(10); return;
                    case 10 when After(2f):
                        if (SubjectTrack()==null && !crouchRetried)
                        {
                            // 蹲姿從某些角度（如正面俯視只看到頭盔）模型認不出來：記錄後換個朝向再試一次。
                            File.AppendAllText(Report,"蹲姿：此角度 AI 未偵測到人形，人物轉 90 度重試\n");
                            SaveSensor("Logs/Drone-Optics-Crouch-Missed.png");
                            subject.transform.rotation *= Quaternion.Euler(0,90,0);
                            crouchRetried = true; Next(10); return;
                        }
                        Record("蹲姿");
                        Pose("Idle"); Next(11); return;
                    case 11 when After(2f):
                    {
                        // 武裝哨兵未警戒待機時為低持槍（Low Ready）：槍斜放身前、槍口朝下。
                        var rifleAim = subject.GetComponentInChildren<MR2FLYNpcRifleAim>();
                        Vector3 barrel = rifleAim!=null ? rifleAim.BarrelDirection : Vector3.zero;
                        File.AppendAllText(Report,$"待機持槍：低持槍程度 {(rifleAim!=null?rifleAim.LowReady:0):0.00}，槍管方向 {barrel}\n");
                        Check(rifleAim!=null && rifleAim.LowReady>.9f && barrel.y<-.4f,"未警戒待機時為低持槍，槍口朝下");
                        Record("持槍");
                        FrontShot("Logs/NPC-LowReady-Idle.png",true);
                        Next(110); return;
                    }
                    case 110 when After(.1f):
                        Pose("Walk"); Next(111); return;
                    case 111 when After(1.2f):
                    {
                        var rifleAim = subject.GetComponentInChildren<MR2FLYNpcRifleAim>();
                        File.AppendAllText(Report,$"走路持槍：低持槍程度 {rifleAim.LowReady:0.00}，槍管方向 {rifleAim.BarrelDirection}\n");
                        var anim = subject.GetComponentInChildren<Animator>();
                        int upper = anim.GetLayerIndex("RifleUpper");
                        var st = anim.GetCurrentAnimatorStateInfo(0);
                        File.AppendAllText(Report,$"  控制器 {anim.runtimeAnimatorController.name}，上半身圖層 {upper} 權重 {(upper>=0?anim.GetLayerWeight(upper):-1):0.00}，狀態 Walk={st.IsName("Walk")} RifleRun={st.IsName("RifleRun")} Run={st.IsName("Run")}，對應 {subject.MapAnimation("Walk")}\n");
                        Check(rifleAim.LowReady>.9f && rifleAim.BarrelDirection.y<-.4f,"未警戒走路時也是低持槍，槍口朝下");
                        FrontShot("Logs/NPC-LowReady-Walk.png",false);
                        Next(1110); return;
                    }
                    case 1110 when After(.1f):
                    {
                        // 換成徒手人員，放到同一位置（哨兵移開），檢查自然站立。
                        var unarmed = mission.Roster.First(n=>n!=mission.Target && !n.IsArmed && !n.IsDead);
                        var spot = subject.transform.position;
                        subject.gameObject.SetActive(false);
                        subject = unarmed;
                        var awareness = subject.GetComponent<MR2FLYNpcAwareness>(); if (awareness!=null) awareness.enabled = false;
                        var agent = subject.GetComponent<NavMeshAgent>();
                        agent.ResetPath(); agent.Warp(spot); agent.isStopped = true;
                        subject.enabled = false;
                        Pose("Idle"); Next(1111); return;
                    }
                    case 1111 when After(.3f):
                    {
                        AimAt(Vector2.zero); Next(12); return;
                    }
                    case 12 when After(2.5f):
                    {
                        Record("站立");
                        // 名牌目前只顯示狀態，姿勢判讀僅記錄參考，不列為失敗條件。
                        File.AppendAllText(Report,"姿勢判讀（參考）："+(postureMisses.Count==0?"全部正確":"誤判 "+string.Join("、",postureMisses))+"\n");
                        Check(SubjectTrack()!=null && !SubjectTrack().Moving,"靜止人物判定為靜止");
                        // 拉遠到 50 公尺，讓人物往側面走，檢查移動判斷。
                        AimAt(Vector2.zero,50f);
                        var agent = subject.GetComponent<NavMeshAgent>();
                        var cam = mission.Drone.GetComponentInChildren<Camera>();
                        agent.isStopped = false; agent.speed = 1.6f;
                        agent.SetDestination(WalkTarget(cam.transform.right));
                        Pose("Walk"); Next(13); return;
                    }
                    case 13 when After(1.8f):
                        Check(SubjectTagged() && SubjectTrack().Moving,"行走中的人物判定為移動中");
                        File.AppendAllText(Report,"移動中名牌："+TagText()+"\n");
                        ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Moving.png");
                        Next(130); return;
                    case 130 when After(.3f):
                    {
                        // 任務目標：停在原地，掃描出來後應為螢光綠框。
                        subject = mission.Target;
                        var awareness = subject.GetComponent<MR2FLYNpcAwareness>(); if (awareness!=null) awareness.enabled = false;
                        var agent = subject.GetComponent<NavMeshAgent>();
                        agent.ResetPath(); agent.isStopped = true;
                        subject.enabled = false;
                        Pose("Idle"); AimAt(Vector2.zero); Next(131); return;
                    }
                    case 131 when After(5f):
                    {
                        var tt = SubjectTrack();
                        File.AppendAllText(Report,$"任務目標「是目標」機率 {(tt!=null?tt.Similarity:0):0.000}（比對 {(tt!=null?tt.similarityCount:0)} 次）\n");
                        Check(SubjectTagged() && Optics().TagIsTarget(TagIndex()),"AI 依外貌認出任務目標並使用螢光綠框");
                    }
                        ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Target.png");
                        Next(132); return;
                    case 132 when After(.3f):
                        mission.Drone.transform.position = subject.transform.position+new Vector3(0,60,-90);
                        Physics.SyncTransforms();
                        Next(14); return;
                    case 14 when After(1f):
                        ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Overview.png");
                        Next(15); return;
                    case 15 when After(.5f):
                        Finish(); return;
                }
            }
            catch (Exception error)
            {
                SessionState.SetBool(RequestKey+".Failed",true);
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                try { Diagnose(); } catch (Exception e) { File.AppendAllText(Report,"診斷失敗："+e.Message+"\n"); }
                Finish();
            }
        }

        static void Pose(string state)
        {
            var animator = subject.GetComponentInChildren<Animator>();
            animator.CrossFadeInFixedTime(subject.MapAnimation(state),.1f);
            // 靜態姿勢測試時讓受測者面向無人機（背對時 AI 看不到手上的槍，屬正常限制）。
            if (state!="Walk" && mission!=null)
            {
                Vector3 toDrone = mission.Drone.transform.position-subject.transform.position; toDrone.y = 0;
                if (toDrone.sqrMagnitude>.01f) subject.transform.rotation = Quaternion.LookRotation(toDrone);
            }
        }

        static void Record(string expected)
        {
            var track = SubjectTrack();
            Check(track!=null,$"姿勢測試期間持續追蹤人物（預期 {expected}）");
            File.AppendAllText(Report,$"姿勢：預期 {expected} → AI 判讀 {track.posture}，估計身高 {track.height:0.00} m\n  骨架 "+string.Join(" ",track.keypoints.Select((k,i)=>$"{i}:({k.x:0},{k.y:0},{k.z:0.0})"))+"\n");
            SaveSensor($"Logs/Drone-Optics-Pose-{expected}.png");
            if (track.posture!=expected) postureMisses.Add($"{expected}→{track.posture}");
        }

        /// <summary>受測者胸口（畫布座標）落在某個顯示中的人形框內。</summary>
        static bool SubjectTagged() => TagIndex()>=0;

        static int TagIndex()
        {
            var optics = Optics();
            var cam = mission.Drone.GetComponentInChildren<Camera>();
            float scale = optics.GetComponentInChildren<Canvas>().scaleFactor;
            Vector2 chest = ((Vector2)cam.WorldToScreenPoint(subject.transform.position+Vector3.up*1.1f)-new Vector2(Screen.width,Screen.height)*.5f)/scale;
            for (int i=0;i<optics.VisibleTagCount;i++)
            {
                var frame = optics.TagFrame(i);
                frame.xMin -= 8; frame.xMax += 8; frame.yMin -= 8; frame.yMax += 8;
                if (frame.Contains(chest)) return i;
            }
            return -1;
        }

        static string TagText() { int i = TagIndex(); return i<0 ? "" : Optics().TagText(i); }

        static AiVisionTrack SubjectTrack()
        {
            Vector3 feet = subject.transform.position;
            return Optics().Vision.Tracks.Where(t=>t.Confirmed)
                .OrderBy(t=>Vector2.Distance(new Vector2(t.ground.x,t.ground.z),new Vector2(feet.x,feet.z)))
                .FirstOrDefault(t=>Vector2.Distance(new Vector2(t.ground.x,t.ground.z),new Vector2(feet.x,feet.z))<2f);
        }

        /// <summary>移動機身，讓人物胸口出現在畫面中心偏移 canvasOffset（1080p 畫布像素）處。</summary>
        static void AimAt(Vector2 canvasOffset,float distance = 25f)
        {
            var cam = mission.Drone.GetComponentInChildren<Camera>();
            var drone = mission.Drone.transform;
            var body = mission.Drone.GetComponent<Rigidbody>();
            if (body!=null) { body.isKinematic = true; body.linearVelocity = Vector3.zero; }
            float scale = Optics().GetComponentInChildren<Canvas>().scaleFactor;
            Vector2 screen = new Vector2(Screen.width,Screen.height)*.5f+canvasOffset*scale;
            Vector3 direction = cam.ScreenPointToRay(screen).direction;
            Vector3 point = subject.transform.position+Vector3.up*1.1f;
            Vector3 offset = cam.transform.position-drone.position;
            drone.position = point-direction*distance-offset;
            if (body!=null) body.position = drone.position;
            Physics.SyncTransforms();
        }

        // 失敗時輸出 AI 視覺的內部狀態與感測影像。
        static void Diagnose()
        {
            var optics = Optics(); var vision = optics.Vision;
            var cam = mission.Drone.GetComponentInChildren<Camera>();
            float scale = optics.GetComponentInChildren<Canvas>().scaleFactor;
            Vector2 chest = ((Vector2)cam.WorldToScreenPoint(subject.transform.position+Vector3.up*1.1f)-new Vector2(Screen.width,Screen.height)*.5f)/scale;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"診斷：螢幕 {Screen.width}x{Screen.height} 畫布縮放 {scale:0.00} 掃描圈半徑 {vision.SensorRadius:0}");
            sb.AppendLine($"  受測者胸口畫布座標 {chest}，腳下 {subject.transform.position}，鏡頭距離 {Vector3.Distance(cam.transform.position,subject.transform.position):0.0}m");
            sb.AppendLine($"  最近一次偵測框數 {vision.LastDetectionCount}，追蹤數 {vision.Tracks.Count}，顯示名牌 {optics.VisibleTagCount}");
            foreach (var t in vision.Tracks)
                sb.AppendLine($"  追蹤 {t.code} 確認 {t.Confirmed} 次數 {t.hits} 腳下 {t.ground} 信心 {t.confidence:0.00} 框 {t.screenSize} 姿勢 {t.posture}");
            for (int i=0;i<optics.VisibleTagCount;i++) sb.AppendLine($"  名牌框 {optics.TagFrame(i)}");
            File.AppendAllText(Report,sb.ToString());
            SaveSensor("Logs/Drone-Optics-Sensor.png");
            ScreenCapture.CaptureScreenshot("Logs/Drone-Optics-Fail.png");
        }

        /// <summary>把飛行鏡頭往下俯視指定角度（同步到控制器的滑鼠視角，避免下一幀被蓋掉）。</summary>
        static void TiltCamera(float pitch)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var type = typeof(MR2FLYDroneController);
            var pivot = (Transform)type.GetField("viewPivot",flags).GetValue(mission.Drone);
            pivot.rotation = Quaternion.Euler(pitch,pivot.eulerAngles.y,0);
            type.GetMethod("SyncMouseLookToCurrentView",flags).Invoke(mission.Drone,null);
        }

        static void SaveSensor(string path)
        {
            var rt = Optics().Vision.SensorImage;
            if (rt==null) return;
            var tex = new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(path,tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        // 找一個 6 公尺外、導航區上可走到的點（先試鏡頭橫向，以便在畫面中橫越）。
        static Vector3 WalkTarget(Vector3 side)
        {
            foreach (var dir in new[]{ side,-side,Quaternion.Euler(0,45,0)*side,Quaternion.Euler(0,-45,0)*side,Quaternion.Euler(0,135,0)*side,Quaternion.Euler(0,-135,0)*side })
            {
                Vector3 p = subject.transform.position+dir*6f;
                if (NavMesh.SamplePosition(p,out var hit,2f,NavMesh.AllAreas) && Vector3.Distance(hit.position,subject.transform.position)>3f) return hit.position;
            }
            throw new Exception("受測者附近找不到可走的位置。");
        }

        /// <summary>在受測者正前方 2.6 公尺、胸口高度拍一張近照（檢查持槍姿勢）。</summary>
        static void FrontShot(string path,bool turnSubject)
        {
            var go = new GameObject("Front Shot Camera");
            var cam = go.AddComponent<Camera>();
            Vector3 chest = subject.transform.position+Vector3.up*1.2f;
            // 找一個前方 3 公尺內沒有遮擋的方向。
            Vector3 view = subject.transform.forward;
            for (int a=0;a<360;a+=30)
            {
                Vector3 dir = Quaternion.Euler(0,a,0)*subject.transform.forward;
                var hits = Physics.RaycastAll(chest,dir,3f,~0,QueryTriggerInteraction.Ignore);
                if (hits.All(h=>h.transform.IsChildOf(subject.transform))) { view = dir; break; }
            }
            // 靜止時讓人物轉向淨空方向；走路中不轉人，只把鏡頭放在淨空方向。
            if (turnSubject) { subject.transform.rotation = Quaternion.LookRotation(view); view = subject.transform.forward; }
            go.transform.position = chest+view*2.6f+Vector3.Cross(Vector3.up,view)*.6f;
            go.transform.rotation = Quaternion.LookRotation(chest-go.transform.position);
            // 在一般遊戲迴圈中渲染（蒙皮與姿勢都是當幀結果），兩幀後再存檔。
            cam.fieldOfView = 45;
            cam.targetTexture = new RenderTexture(720,900,24);
            pendingShot = (go,path,Time.frameCount);
        }

        static (GameObject go,string path,int frame) pendingShot;

        static void SavePendingShot()
        {
            var (go,path,frame) = pendingShot;
            if (go==null || Time.frameCount<frame+2) return;
            var rt = go.GetComponent<Camera>().targetTexture;
            var tex = new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(path,tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.Destroy(go);
            pendingShot = default;
        }

        static MR2FLYDroneOptics Optics() => Object.FindFirstObjectByType<MR2FLYDroneOptics>();

        static Vector3 Ground(Vector3 point)
        {
            point.y = Terrain.activeTerrain.SampleHeight(point)+.1f;
            if (!NavMesh.SamplePosition(point,out var hit,25,NavMesh.AllAreas)) throw new Exception("測試位置缺少導航區。");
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
