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
using UnityEngine.AI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// AI 外貌辨識可行性測試：用目標外觀 Prefab 從多個空拍角度建立參考圖庫（任務簡報資料），
    /// 再從無人機視角拍攝目標與其他人員，經 YOLO 框選、OSNet 算外觀特徵，比較與參考圖庫的相似度。
    /// 場景資料只用於擺放鏡頭與對答案。
    /// </summary>
    [InitializeOnLoad]
    public static class MR2FLYReidFeasibility
    {
        const string RequestKey = "MR2FLY.ReidFeasibility";
        const string Report = "Logs/AI-Reid-Feasibility.txt";
        const int Shot = 640;
        static MR2FLYBattlefieldMission mission;
        static MR2FLYPoseDetector detector;
        static MR2FLYReidEncoder encoder;
        static GameObject double_;
        static double opened;
        static int phase;
        static float phaseTime;

        static MR2FLYReidFeasibility()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0;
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

        [MenuItem("MR2FLY/AI/Run Appearance (ReID) Feasibility Test")]
        public static void Run() => Start(false);
        public static void RunAndExit() => Start(true);

        static void Start(bool exit)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先停止 Play Mode。");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report,"AI 外貌辨識可行性測試（YOLOv8n-pose 框選 + OSNet 外觀特徵）\n");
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
                if (EditorApplication.timeSinceStartup-opened>300) throw new Exception("測試逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                if (phase==0)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    mission.SelectAppearance(0);
                    var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                    var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                    ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                    if (!mission.BeginMission()) throw new Exception("無法進入飛行。");
                    detector = new MR2FLYPoseDetector(Resources.Load<ModelAsset>("MR2FLY/AI/yolov8n-pose"));
                    encoder = new MR2FLYReidEncoder(Resources.Load<ModelAsset>("MR2FLY/AI/osnet"));
                    // 參考圖庫：在遠離營區處放一個目標外觀的分身（簡報資料），讓它播放待機動畫。
                    var appearance = mission.Appearances[0];
                    Vector3 spot = mission.Target.transform.position+new Vector3(260,0,260);
                    spot.y = Terrain.activeTerrains.Select(t=>t.SampleHeight(spot)+t.transform.position.y).Max();
                    double_ = Object.Instantiate(appearance.Prefab,spot,Quaternion.identity);
                    double_.name = "ReID Reference Double";
                    phaseTime = Time.time; phase = 1; return;
                }
                if (phase==1 && Time.time-phaseTime>1.5f) { Measure(); Finish(); }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                Finish();
            }
        }

        static void Measure()
        {
            var sb = new StringBuilder();
            var cam = new GameObject("ReID Shot Camera").AddComponent<Camera>();
            cam.CopyFrom(mission.Drone.GetComponentInChildren<Camera>());
            cam.enabled = false; cam.fieldOfView = 12; cam.aspect = 1;
            var rt = new RenderTexture(Shot,Shot,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;

            // 參考圖庫：8 個方位、空拍俯角 35°、距離 25 公尺。
            var gallery = new List<float[]>();
            var galleryColor = new List<float[]>();
            for (int i=0;i<8;i++)
            {
                var e = Capture(cam,rt,double_.transform,i*45f,25f,35f,i==0 ? "Logs/AI-Reid-Gallery.png" : null);
                if (e!=null) { gallery.Add(e); galleryColor.Add(lastColor); }
            }
            sb.AppendLine($"參考圖庫：{gallery.Count}/8 個角度框到人形；顏色樣本 {galleryColor.Count}");
            double_.SetActive(false);
            if (gallery.Count==0) throw new Exception("參考圖庫沒有框到任何人形。");

            // 實戰：目標與最近的 14 名其他人員，各從 3 個方位（25m）與 1 個遠距（45m）拍攝。
            var target = mission.Target;
            var others = mission.Roster.Where(n=>n!=target && !n.IsDead)
                .OrderBy(n=>Vector3.Distance(n.transform.position,target.transform.position)).Take(14).ToList();
            var results = new List<(string name,bool isTarget,float gal,float por)>();
            foreach (var npc in new[]{target}.Concat(others))
            {
                foreach (var (yaw,dist) in new[]{(20f,25f),(140f,25f),(260f,25f),(80f,45f)})
                {
                    var e = Capture(cam,rt,npc.transform,yaw,dist,35f,npc==target && yaw==20f ? "Logs/AI-Reid-Target.png" : null);
                    if (e==null) continue;
                    float gal = gallery.Max(g=>MR2FLYReidEncoder.Similarity(g,e));
                    float por = galleryColor.Max(g=>MR2FLYReidEncoder.ColorSimilarity(g,lastColor));
                    results.Add((npc.name+$" @{yaw:0}°/{dist:0}m",npc==target,gal,por));
                }
            }

            sb.AppendLine("\n依「與參考圖庫最高相似度」排序（★ = 任務目標）：");
            foreach (var r in results.OrderByDescending(r=>r.gal))
                sb.AppendLine($"  {(r.isTarget?"★":" ")} 圖庫 {r.gal:0.000}  顏色 {r.por:0.000}  合計 {r.gal+r.por:0.000}  {r.name}");
            var t = results.Where(r=>r.isTarget).ToList(); var o = results.Where(r=>!r.isTarget).ToList();
            if (t.Count>0 && o.Count>0)
            {
                float tMin = t.Min(r=>r.gal), oMax = o.Max(r=>r.gal);
                sb.AppendLine($"\n目標拍攝 {t.Count} 次：圖庫相似度 最低 {tMin:0.000} 平均 {t.Average(r=>r.gal):0.000}");
                sb.AppendLine($"其他人 {o.Count} 次：圖庫相似度 最高 {oMax:0.000} 平均 {o.Average(r=>r.gal):0.000}");
                sb.AppendLine(tMin>oMax ? $"結論：可完全分開（間隔 {tMin-oMax:0.000}）" :
                    $"結論：有重疊；高於目標最低值的其他人拍攝 {o.Count(r=>r.gal>=tMin)} 次");
                sb.AppendLine($"衣服顏色：目標 最低 {t.Min(r=>r.por):0.000} 平均 {t.Average(r=>r.por):0.000}；其他人 最高 {o.Max(r=>r.por):0.000} 平均 {o.Average(r=>r.por):0.000}");
                float tc = t.Min(r=>r.gal+r.por), oc = o.Max(r=>r.gal+r.por);
                sb.AppendLine($"外觀＋顏色合計：目標最低 {tc:0.000}，其他人最高 {oc:0.000} → {(tc>oc ? "可完全分開" : "仍有重疊")}");
            }
            File.AppendAllText(Report,sb.ToString());
            Object.Destroy(cam.gameObject); rt.Release();
        }

        /// <summary>從指定方位與距離拍一張 640 影像，YOLO 找出包含該人胸口的人形框，再算外觀特徵。</summary>
        static float[] lastColor;
        static float[] Capture(Camera cam,RenderTexture rt,Transform who,float yaw,float dist,float pitch,string save)
        {
            Vector3 chest = who.position+Vector3.up*1.1f;
            Vector3 dir = Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
            cam.transform.position = chest-dir*dist;
            cam.transform.rotation = Quaternion.LookRotation(dir);
            cam.Render();
            var tex = new Texture2D(Shot,Shot,TextureFormat.RGBA32,false);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0,0,Shot,Shot),0,0); tex.Apply(); RenderTexture.active = null;
            var found = detector.Detect(tex,.3f);
            Vector3 s = cam.WorldToScreenPoint(chest);
            Vector2 p = new Vector2(s.x,Shot-s.y);
            var hit = found.Where(d=>d.box.Contains(p)).OrderByDescending(d=>d.confidence).FirstOrDefault();
            float[] e = null;
            if (hit.keypoints!=null)
            {
                e = encoder.Embed(rt,hit.box,out lastColor);
                if (save!=null)
                {
                    // 檢查 GPU 非同步讀回與同步讀回的上下方向是否一致（遊戲中用非同步）。
                    var req = UnityEngine.Rendering.AsyncGPUReadback.Request(encoder.LastCrop,0,TextureFormat.RGBA32); req.WaitForCompletion();
                    var asyncColor = MR2FLYReidEncoder.ColorSignature(req.GetData<Color32>().ToArray(),true);
                    File.AppendAllText(Report,$"讀回方向檢查（{save}）：非同步與同步顏色相似度 {MR2FLYReidEncoder.ColorSimilarity(asyncColor,lastColor):0.000}（1 = 一致）\n");
                }
                if (save!=null)
                {
                    var c = encoder.LastCrop; var ct = new Texture2D(c.width,c.height,TextureFormat.RGBA32,false);
                    RenderTexture.active = c; ct.ReadPixels(new Rect(0,0,c.width,c.height),0,0); ct.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(save,ct.EncodeToPNG()); Object.DestroyImmediate(ct);
                }
            }
            Object.DestroyImmediate(tex);
            return e;
        }

        static void Finish()
        {
            EditorApplication.update -= Poll;
            detector?.Dispose(); detector = null;
            encoder?.Dispose(); encoder = null;
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
