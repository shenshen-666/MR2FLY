#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// AI 視覺可行性測試：無人機從不同高度與距離拍攝營區，把影像像素交給 YOLOv8n-pose，
    /// 再用場景資料（僅作為對答案）統計偵測率、誤報與推論時間，並輸出標註截圖。
    /// 比較「整個畫面縮成 640」與「中央 640x640 感測影像以 1、2、4 倍放大」。
    /// </summary>
    [InitializeOnLoad]
    public static class MR2FLYAiVisionFeasibility
    {
        const string RequestKey = "MR2FLY.AiVisionFeasibility";
        const string Report = "Logs/AI-Vision-Feasibility.txt";
        const string ModelPath = "Assets/MR2FLY/NPC/Resources/MR2FLY/AI/yolov8n-pose.onnx";
        const int ScreenH = 1080;
        // 高度、水平距離（公尺）。
        static readonly Vector2[] Shots = { new(6,15), new(15,30), new(30,50), new(50,80), new(80,120), new(120,160) };
        // 0 代表整個 1920x1080 畫面縮成 640；其餘為中央感測影像相對螢幕像素的放大倍率。
        static readonly float[] Mags = { 0, 1, 2, 4 };
        static readonly float[] DistBins = { 25, 50, 80, 120, 180, 9999 };

        static MR2FLYBattlefieldMission mission;
        static MR2FLYPoseDetector detector;
        static double opened;
        static int phase, shot, subjectIndex;
        static List<MR2FLYNpcDutyAgent> subjects;
        static readonly Dictionary<(float mag,int bin),int[]> totals = new();
        static readonly Dictionary<float,int> falseAlarms = new();
        static readonly Dictionary<float,List<double>> timings = new();

        static MR2FLYAiVisionFeasibility()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0; shot = 0; subjectIndex = 0;
                    totals.Clear(); falseAlarms.Clear(); timings.Clear();
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(RequestKey,false);
                    if (SessionState.GetBool(RequestKey+".Exit",false)) EditorApplication.Exit(0);
                }
            };
        }

        [MenuItem("MR2FLY/AI/Run Vision Feasibility Test")]
        public static void Run() => Start(false);
        public static void RunAndExit() => Start(true);

        static void Start(bool exit)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先停止 Play Mode。");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report,"AI 視覺可行性測試（YOLOv8n-pose，只看影像像素）\n");
            SessionState.SetBool(RequestKey,true);
            SessionState.SetBool(RequestKey+".Exit",exit);
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>900) throw new Exception("測試逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (phase==0)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    mission.SelectAppearance(0);
                    var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                    var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                    ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                    if (!mission.BeginMission()) throw new Exception("無法進入飛行。");
                    var body = mission.Drone.GetComponent<Rigidbody>();
                    if (body!=null) { body.isKinematic = true; body.linearVelocity = Vector3.zero; }
                    var alive = mission.Roster.Where(n=>!n.IsDead).ToList();
                    // 取三個分散的人物當拍攝中心，涵蓋不同營區。
                    subjects = new List<MR2FLYNpcDutyAgent>{ alive[0], alive[alive.Count/3], alive[alive.Count*2/3] };
                    detector = new MR2FLYPoseDetector(AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath));
                    var cam = mission.Drone.GetComponentInChildren<Camera>();
                    File.AppendAllText(Report,$"人物總數 {alive.Count}，飛行鏡頭垂直視角 {cam.fieldOfView:0.0}°，螢幕 1920x1080\n\n");
                    phase = 1; return;
                }
                if (phase==1)
                {
                    Capture(subjects[subjectIndex],Shots[shot]);
                    if (++shot>=Shots.Length) { shot = 0; subjectIndex++; }
                    if (subjectIndex>=subjects.Count) { Summary(); Finish(); }
                }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                Finish();
            }
        }

        static void Capture(MR2FLYNpcDutyAgent subject,Vector2 shotSetup)
        {
            var cam = mission.Drone.GetComponentInChildren<Camera>();
            Vector3 target = subject.transform.position+Vector3.up*1f;
            float yaw = subjectIndex*120f+shot*25f;
            cam.transform.position = target+Quaternion.Euler(0,yaw,0)*Vector3.back*shotSetup.y+Vector3.up*shotSetup.x;
            cam.transform.rotation = Quaternion.LookRotation(target-cam.transform.position);
            Physics.SyncTransforms();
            float baseFov = cam.fieldOfView;
            foreach (float mag in Mags)
            {
                int w = mag==0 ? 1920 : 640, h = mag==0 ? 1080 : 640;
                if (mag>0) cam.fieldOfView = 2f*Mathf.Atan(Mathf.Tan(baseFov*.5f*Mathf.Deg2Rad)*(640f/ScreenH)/mag)*Mathf.Rad2Deg;
                // 螢幕上 1 像素對應影像中的像素數（整畫面縮放時為 640/1920）。
                float toModel = mag==0 ? 640f/1920f : mag;
                Shoot(cam,w,h,mag,toModel,shotSetup);
                cam.fieldOfView = baseFov;
            }
        }

        static void Shoot(Camera cam,int w,int h,float mag,float toModel,Vector2 shotSetup)
        {
            var rt = RenderTexture.GetTemporary(w,h,24);
            var old = cam.targetTexture;
            cam.targetTexture = rt; cam.Render();
            var frame = new Texture2D(w,h,TextureFormat.RGBA32,false);
            RenderTexture.active = rt; frame.ReadPixels(new Rect(0,0,w,h),0,0); frame.Apply(); RenderTexture.active = null;

            detector.Detect(frame); // 暖機
            var watch = Stopwatch.StartNew();
            var found = detector.Detect(frame);
            double ms = watch.Elapsed.TotalMilliseconds;
            if (!timings.ContainsKey(mag)) timings[mag] = new List<double>();
            timings[mag].Add(ms);

            // 場景資料只用來對答案：哪些人實際出現在影像上且沒被遮住。
            var truth = new List<(Vector2 chest,float screenPx,float dist)>();
            foreach (var npc in mission.Roster)
            {
                if (npc.IsDead) continue;
                Vector3 feet = npc.transform.position, chest = feet+Vector3.up*1.2f, head = feet+Vector3.up*1.75f;
                Vector3 sc = cam.WorldToScreenPoint(chest), sf = cam.WorldToScreenPoint(feet), sh = cam.WorldToScreenPoint(head);
                if (sc.z<=0 || sc.x<0 || sc.x>w || sc.y<0 || sc.y>h) continue;
                if (!Visible(cam.transform.position,chest,npc.transform)) continue;
                float imagePx = Mathf.Abs(sh.y-sf.y);
                float screenPx = mag==0 ? imagePx : imagePx/mag;
                truth.Add((new Vector2(sc.x,h-sc.y),screenPx,Vector3.Distance(cam.transform.position,chest)));
            }
            cam.targetTexture = old; RenderTexture.ReleaseTemporary(rt);

            var hitTruth = new bool[truth.Count];
            var matched = new bool[found.Count];
            for (int i=0;i<found.Count;i++)
            for (int t=0;t<truth.Count;t++)
                if (!hitTruth[t] && found[i].box.Contains(truth[t].chest)) { hitTruth[t] = matched[i] = true; break; }

            string label = mag==0 ? "整畫面" : $"中央x{mag:0}";
            var sb = new StringBuilder();
            sb.AppendLine($"[S{subjectIndex} 高 {shotSetup.x:0}m 水平 {shotSetup.y:0}m {label}] 推論 {ms:0.0} ms，可見 {truth.Count}，偵測 {hitTruth.Count(b=>b)}，誤報 {matched.Count(b=>!b)}");
            for (int t=0;t<truth.Count;t++)
                sb.AppendLine($"    {(hitTruth[t]?"✓":"✗")} 距離 {truth[t].dist:0}m，螢幕人形高 {truth[t].screenPx:0}px，模型輸入約 {truth[t].screenPx*toModel:0}px");
            File.AppendAllText(Report,sb.ToString());

            for (int t=0;t<truth.Count;t++)
            {
                int bin = Array.FindIndex(DistBins,b=>truth[t].dist<b);
                if (!totals.ContainsKey((mag,bin))) totals[(mag,bin)] = new int[2];
                totals[(mag,bin)][0]++; if (hitTruth[t]) totals[(mag,bin)][1]++;
            }
            falseAlarms[mag] = (falseAlarms.TryGetValue(mag,out var f)?f:0)+matched.Count(b=>!b);

            if (subjectIndex==2 || mag>=2)
            {
                for (int i=0;i<found.Count;i++) DrawDetection(frame,found[i],matched[i]?Color.green:Color.red);
                for (int t=0;t<truth.Count;t++) DrawCross(frame,truth[t].chest,hitTruth[t]?Color.cyan:Color.yellow);
                frame.Apply();
                File.WriteAllBytes($"Logs/AI-Vision-S{subjectIndex}-H{shotSetup.x:0}-{(mag==0?"full":"x"+mag)}.png",frame.EncodeToPNG());
            }
            Object.DestroyImmediate(frame);
        }

        static bool Visible(Vector3 from,Vector3 to,Transform npc)
        {
            var hits = Physics.RaycastAll(from,(to-from).normalized,Vector3.Distance(from,to)-.3f,~0,QueryTriggerInteraction.Ignore);
            return hits.All(h=>h.transform.IsChildOf(npc) || h.transform.IsChildOf(mission.Drone.transform));
        }

        static void Summary()
        {
            var sb = new StringBuilder("\n=== 偵測率（依距離）===\n");
            string[] names = { "<25m","25-50m","50-80m","80-120m","120-180m",">180m" };
            foreach (float mag in Mags)
            {
                sb.Append(mag==0 ? "整畫面  " : $"中央x{mag:0}  ");
                for (int b=0;b<DistBins.Length;b++)
                    if (totals.TryGetValue((mag,b),out var v)) sb.Append($"{names[b]} {v[1]}/{v[0]}  ");
                sb.AppendLine($"誤報 {(falseAlarms.TryGetValue(mag,out var f)?f:0)}，平均推論 {timings[mag].Average():0.0} ms");
            }
            File.AppendAllText(Report,sb.ToString());
        }

        // 影像座標左上原點，Texture2D 左下原點。
        static void DrawDetection(Texture2D tex,PoseDetection d,Color color)
        {
            var b = d.box;
            for (int k=0;k<3;k++)
            {
                Line(tex,b.xMin-k,b.yMin-k,b.xMax+k,b.yMin-k,color); Line(tex,b.xMin-k,b.yMax+k,b.xMax+k,b.yMax+k,color);
                Line(tex,b.xMin-k,b.yMin-k,b.xMin-k,b.yMax+k,color); Line(tex,b.xMax+k,b.yMin-k,b.xMax+k,b.yMax+k,color);
            }
            foreach (var p in d.keypoints) if (p.z>.5f) Dot(tex,p.x,p.y,Color.magenta);
        }

        static void DrawCross(Texture2D tex,Vector2 p,Color color)
        {
            for (int k=-8;k<=8;k++) { Dot(tex,p.x+k,p.y,color,1); Dot(tex,p.x,p.y+k,color,1); }
        }

        static void Line(Texture2D tex,float x0,float y0,float x1,float y1,Color color)
        {
            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1-x0),Mathf.Abs(y1-y0)))+1;
            for (int i=0;i<=n;i++) Dot(tex,Mathf.Lerp(x0,x1,(float)i/n),Mathf.Lerp(y0,y1,(float)i/n),color,0);
        }

        static void Dot(Texture2D tex,float x,float y,Color color,int r = 2)
        {
            for (int dx=-r;dx<=r;dx++) for (int dy=-r;dy<=r;dy++)
            {
                int px = Mathf.RoundToInt(x)+dx, py = tex.height-1-Mathf.RoundToInt(y)+dy;
                if (px>=0 && py>=0 && px<tex.width && py<tex.height) tex.SetPixel(px,py,color);
            }
        }

        static void Finish()
        {
            EditorApplication.update -= Poll;
            detector?.Dispose(); detector = null;
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
