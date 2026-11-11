#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
    /// 任務目標辨識器訓練：
    /// 1. 在營區多個地點放四種目標外觀的分身，從不同方位、距離、俯角、姿勢以無人機視角拍攝（正例）；
    ///    場上其他人員也從多個角度拍攝（反例）。每張都經 YOLO 框選，取 OSNet 外觀特徵＋衣服顏色。
    /// 2. 對每種外觀訓練一個邏輯迴歸辨識器（一對其餘），先保留 25% 地點與人員做測驗，再用全部資料訓練最終版。
    /// 3. 權重存成 Resources/MR2FLY/AI/target-classifier.json，遊戲中 MR2FLYAiVision 讀取使用。
    /// 報告：Logs/AI-Target-Training.txt。
    /// </summary>
    [InitializeOnLoad]
    public static class MR2FLYTargetClassifierTrainer
    {
        const string RequestKey = "MR2FLY.TargetClassifierTrainer";
        const string Report = "Logs/AI-Target-Training.txt";
        const string Output = "Assets/MR2FLY/NPC/Resources/MR2FLY/AI/target-classifier.json";
        const int Shot = 640, Spots = 12;
        static readonly float[] Distances = { 22f, 38f };
        static readonly float[] Pitches = { 30f, 45f };
        static readonly string[] Poses = { "Idle", "Walk" };

        struct Sample { public float[] x; public int label; public int group; }   // label：外觀索引，-1 為其他人員；group 用來分訓練／測驗

        static MR2FLYBattlefieldMission mission;
        static MR2FLYPoseDetector detector;
        static MR2FLYReidEncoder encoder;
        static readonly List<Sample> samples = new();
        static double opened;
        static int phase, index;
        static float wait;
        static List<Vector3> spots;
        static List<MR2FLYNpcDutyAgent> people;
        static GameObject model;
        static Camera cam;
        static RenderTexture rt;
        static Texture2D tex;

        static MR2FLYTargetClassifierTrainer()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0; index = 0; samples.Clear();
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(RequestKey,false);
                    AssetDatabase.ImportAsset(Output);
                    if (SessionState.GetBool(RequestKey+".Exit",false)) EditorApplication.Exit(0);
                }
            };
        }

        [MenuItem("MR2FLY/AI/Train Target Classifier")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先停止 Play Mode。");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report,"任務目標辨識器訓練\n");
            SessionState.SetBool(RequestKey,true);
            EditorApplication.isPlaying = true;
        }
        public static void RunAndExit() { SessionState.SetBool(RequestKey+".Exit",true); Run(); }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>1500) throw new Exception("逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                switch (phase)
                {
                    case 0: Setup(); phase = 1; return;
                    case 1:   // 每個地點 × 每種外觀：放分身、等姿勢穩定、拍一輪
                    {
                        if (index>=Spots*mission.Appearances.Length*Poses.Length) { index = 0; phase = 2; return; }
                        if (model==null)
                        {
                            int spot = index%Spots, look = index/Spots%mission.Appearances.Length, pose = index/(Spots*mission.Appearances.Length);
                            model = Object.Instantiate(mission.Appearances[look].Prefab,spots[spot],Quaternion.Euler(0,spot*37f,0));
                            foreach (var c in model.GetComponentsInChildren<Collider>()) c.enabled = false;
                            var animator = model.GetComponentInChildren<Animator>();
                            if (animator!=null && animator.HasState(0,Animator.StringToHash(Poses[pose]))) animator.Play(Poses[pose],0,UnityEngine.Random.value);
                            wait = Time.time+.4f; return;
                        }
                        if (Time.time<wait) return;
                        int s = index%Spots, l = index/Spots%mission.Appearances.Length;
                        CaptureAll(model.transform,l,s);
                        Object.Destroy(model); model = null; index++;
                        return;
                    }
                    case 2:   // 場上其他人員（反例），拍攝時暫停其動作避免移出畫面
                    {
                        if (index>=people.Count) { phase = 3; return; }
                        var npc = people[index];
                        CaptureAll(npc.transform,-1,100+index);
                        index++; return;
                    }
                    case 3:
                        Train();
                        Finish(); return;
                }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                Finish();
            }
        }

        static void Setup()
        {
            mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
            mission.SelectAppearance(0);
            var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
            var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
            ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
            if (!mission.BeginMission()) throw new Exception("無法進入飛行。");
            detector = new MR2FLYPoseDetector(Resources.Load<ModelAsset>("MR2FLY/AI/yolov8n-pose"));
            encoder = new MR2FLYReidEncoder(Resources.Load<ModelAsset>("MR2FLY/AI/osnet"));
            cam = new GameObject("Training Camera").AddComponent<Camera>();
            cam.CopyFrom(mission.Drone.GetComponentInChildren<Camera>());
            cam.enabled = false; cam.fieldOfView = 12; cam.aspect = 1;
            MR2FLYAiVision.Lighten(cam);   // 與遊戲中 AI 感測鏡頭相同的畫面設定
            rt = new RenderTexture(Shot,Shot,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            tex = new Texture2D(Shot,Shot,TextureFormat.RGBA32,false);
            cam.targetTexture = rt;

            // 分身地點：取場上人員站的位置旁 4 公尺（真實的營區光線、地面與背景）。
            var all = mission.Roster.Where(n=>!n.IsDead).ToList();
            var rng = new System.Random(7);
            spots = all.OrderBy(_=>rng.Next()).Take(Spots).Select(n=>n.transform.position+Quaternion.Euler(0,rng.Next(360),0)*Vector3.forward*4f).ToList();
            for (int i=0;i<spots.Count;i++)
            {
                var p = spots[i];
                if (UnityEngine.AI.NavMesh.SamplePosition(p,out var hit,4f,UnityEngine.AI.NavMesh.AllAreas)) spots[i] = hit.position;
            }
            // 反例：不含任務目標本人（目標穿的就是外觀 0）。
            people = all.Where(n=>n!=mission.Target).ToList();
            File.AppendAllText(Report,$"外觀 {mission.Appearances.Length} 種：{string.Join("、",mission.Appearances.Select(a=>a.DisplayName))}；分身地點 {Spots} 個；其他人員 {people.Count} 名\n");
        }

        // 8 方位 × 2 距離 × 2 俯角。
        static void CaptureAll(Transform who,int label,int group)
        {
            for (int yaw=0;yaw<360;yaw+=45)
            foreach (float dist in Distances)
            foreach (float pitch in Pitches)
            {
                Vector3 chest = who.position+Vector3.up*1.1f;
                Vector3 dir = Quaternion.Euler(pitch,yaw+group*13,0)*Vector3.forward;
                cam.transform.SetPositionAndRotation(chest-dir*dist,Quaternion.LookRotation(dir));
                cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0,0,Shot,Shot),0,0); tex.Apply(); RenderTexture.active = null;
                var found = detector.Detect(tex,.3f);
                Vector3 s = cam.WorldToScreenPoint(chest);
                Vector2 p = new Vector2(s.x,Shot-s.y);
                var hit = found.Where(d=>d.box.Contains(p)).OrderByDescending(d=>d.confidence).FirstOrDefault();
                if (hit.keypoints==null) continue;
                var e = encoder.Embed(rt,hit.box,out var color);
                samples.Add(new Sample { x = e.Concat(color).ToArray(), label = label, group = group });
            }
        }

        // ───── 訓練：每種外觀一個邏輯迴歸（一對其餘），特徵先標準化 ─────
        static void Train()
        {
            int classes = mission.Appearances.Length, dim = samples[0].x.Length;
            var sb = new StringBuilder();
            sb.AppendLine($"樣本：{samples.Count}（" + string.Join("、",Enumerable.Range(0,classes).Select(c=>$"{mission.Appearances[c].DisplayName} {samples.Count(s=>s.label==c)}")) + $"、其他人員 {samples.Count(s=>s.label<0)}）");

            // 測驗：保留 25% 的分身地點與 25% 的人員，模型訓練時完全沒看過。
            bool Held(Sample s) => s.group<100 ? s.group%4==3 : (s.group-100)%4==3;
            var train = samples.Where(s=>!Held(s)).ToList(); var test = samples.Where(Held).ToList();
            var (mean,std) = Stats(train,dim);
            var model = Fit(train,classes,dim,mean,std);
            sb.AppendLine($"\n[測驗：沒看過的地點與人員，訓練 {train.Count}、測驗 {test.Count}]");
            Evaluate(test,model,classes,mean,std,sb);

            // 最終版用全部資料。
            var (fm,fs) = Stats(samples,dim);
            var final = Fit(samples,classes,dim,fm,fs);
            sb.AppendLine("\n[最終版（全部資料）在訓練資料上]");
            Evaluate(samples,final,classes,fm,fs,sb);
            File.AppendAllText(Report,sb.ToString());

            var json = new StringBuilder("{\"classes\":"+classes+",\"names\":[");
            json.Append(string.Join(",",mission.Appearances.Select(a=>"\""+a.name+"\"")));
            json.Append("],\"mean\":[").Append(Join(fm)).Append("],\"std\":[").Append(Join(fs)).Append("],\"weights\":[");
            json.Append(string.Join(",",final.Select(Join))).Append("]}");   // 權重攤平：每類 (特徵數+1) 個，最後一個是偏差
            File.WriteAllText(Output,json.ToString());
            File.AppendAllText(Report,$"\n已存檔：{Output}\n");
        }

        static string Join(float[] v) => string.Join(",",v.Select(x=>x.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));

        static (float[],float[]) Stats(List<Sample> data,int dim)
        {
            var mean = new float[dim]; var std = new float[dim];
            foreach (var s in data) for (int i=0;i<dim;i++) mean[i] += s.x[i];
            for (int i=0;i<dim;i++) mean[i] /= data.Count;
            foreach (var s in data) for (int i=0;i<dim;i++) { float d = s.x[i]-mean[i]; std[i] += d*d; }
            for (int i=0;i<dim;i++) std[i] = Mathf.Sqrt(std[i]/data.Count)+1e-4f;
            return (mean,std);
        }

        // 權重最後一格為偏差。正反例數量差很多，以類別權重平衡；L2 正規化避免過度擬合。
        static float[][] Fit(List<Sample> data,int classes,int dim,float[] mean,float[] std)
        {
            var x = data.Select(s=>{ var v = new float[dim]; for (int i=0;i<dim;i++) v[i] = (s.x[i]-mean[i])/std[i]; return v; }).ToList();
            var models = new float[classes][];
            for (int c=0;c<classes;c++)
            {
                var w = new float[dim+1];
                int pos = data.Count(s=>s.label==c), neg = data.Count-pos;
                float wp = .5f/Mathf.Max(1,pos), wn = .5f/Mathf.Max(1,neg);
                const float lr = .5f, l2 = .01f;
                for (int epoch=0;epoch<400;epoch++)
                {
                    var g = new float[dim+1];
                    for (int n=0;n<x.Count;n++)
                    {
                        bool y = data[n].label==c;
                        float p = Sigmoid(Dot(w,x[n]));
                        float err = (p-(y?1:0))*(y?wp:wn);
                        for (int i=0;i<dim;i++) g[i] += err*x[n][i];
                        g[dim] += err;
                    }
                    for (int i=0;i<dim;i++) w[i] -= lr*(g[i]+l2*w[i]);
                    w[dim] -= lr*g[dim];
                }
                models[c] = w;
            }
            return models;
        }

        static float Dot(float[] w,float[] x) { float s = w[x.Length]; for (int i=0;i<x.Length;i++) s += w[i]*x[i]; return s; }
        static float Sigmoid(float z) => 1f/(1f+Mathf.Exp(-z));

        static void Evaluate(List<Sample> data,float[][] model,int classes,float[] mean,float[] std,StringBuilder sb)
        {
            for (int c=0;c<classes;c++)
            {
                var probs = data.Select(s=>{ var v = new float[mean.Length]; for (int i=0;i<v.Length;i++) v[i] = (s.x[i]-mean[i])/std[i]; return (s.label,p:Sigmoid(Dot(model[c],v))); }).ToList();
                var pos = probs.Where(p=>p.label==c).ToList(); var others = probs.Where(p=>p.label>=0 && p.label!=c).ToList(); var people = probs.Where(p=>p.label<0).ToList();
                float Rate(IEnumerable<(int label,float p)> set,float t) { var l = set.ToList(); return l.Count==0 ? 0 : 100f*l.Count(p=>p.p>=t)/l.Count; }
                sb.AppendLine($"  {mission.Appearances[c].DisplayName}：認出 {Rate(pos,.5f):0}%（{pos.Count} 張）｜其他外觀誤認 {Rate(others,.5f):0.0}%｜其他人員誤認 {Rate(people,.5f):0.0}%（{people.Count} 張）；門檻 0.8 時 認出 {Rate(pos,.8f):0}%、人員誤認 {Rate(people,.8f):0.0}%");
            }
        }

        static void Finish()
        {
            EditorApplication.update -= Poll;
            detector?.Dispose(); detector = null;
            encoder?.Dispose(); encoder = null;
            if (rt!=null) rt.Release();
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
