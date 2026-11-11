#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 效能比較：進入飛行後對著營區，量測 AI 掃描開啟與暫停時的每幀時間（含卡頓尖峰），
    /// 並列出 AI 在主執行緒上各步驟的耗時。報告：Logs/AI-Perf.txt。
    /// </summary>
    [InitializeOnLoad]
    public static class MR2FLYAiPerfProbe
    {
        const string RequestKey = "MR2FLY.AiPerfProbe";
        const string Report = "Logs/AI-Perf.txt";
        static MR2FLYBattlefieldMission mission;
        static double opened;
        static int phase;
        static float phaseTime;
        static readonly List<float> frames = new();

        static MR2FLYAiPerfProbe()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0; frames.Clear();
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

        [MenuItem("MR2FLY/AI/Measure AI Frame Cost")]
        public static void RunAndExit() { SessionState.SetBool(RequestKey+".Exit",true); Run(); }

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先停止 Play Mode。");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report,"AI 掃描效能比較\n");
            SessionState.SetBool(RequestKey,true);
            EditorApplication.isPlaying = true;
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>120) throw new Exception("逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                var optics = Object.FindFirstObjectByType<MR2FLYDroneOptics>();
                switch (phase)
                {
                    case 0:
                    {
                        mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                        mission.SelectAppearance(0);
                        var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                        var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                        ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                        mission.BeginMission();
                        phase = 1; return;
                    }
                    case 1:
                    {
                        var lens = GameObject.Find("Drone Lens");
                        if (lens==null || !lens.activeInHierarchy || !optics.Vision.Ready) return;
                        // 對著營區中心、離地 30 公尺斜看，畫面內有多名人員。
                        var body = mission.Drone.GetComponent<Rigidbody>(); body.isKinematic = true;
                        var c = mission.Target.transform.position;
                        mission.Drone.transform.position = c+new Vector3(0,30,-35);
                        var cam = mission.Drone.GetComponentInChildren<Camera>();
                        cam.transform.rotation = Quaternion.LookRotation(c-cam.transform.position);
                        phaseTime = Time.realtimeSinceStartup; phase = 2; return;
                    }
                    case 2:   // 暖機
                        if (Time.realtimeSinceStartup-phaseTime<2) return;
                        Reset(optics); phase = 3; return;
                    case 3:
                        frames.Add(Time.unscaledDeltaTime*1000f);
                        if (Time.realtimeSinceStartup-phaseTime<6) return;
                        Write("AI 開啟",optics,true);
                        optics.Vision.Paused = true; Reset(optics); phase = 4; return;
                    case 4:
                        frames.Add(Time.unscaledDeltaTime*1000f);
                        if (Time.realtimeSinceStartup-phaseTime<6) return;
                        Write("AI 暫停",optics,false);
                        optics.Vision.Paused = false;
                        EditorApplication.update -= Poll; EditorApplication.isPlaying = false; return;
                }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                EditorApplication.update -= Poll; EditorApplication.isPlaying = false;
            }
        }

        static void Reset(MR2FLYDroneOptics optics)
        {
            frames.Clear(); phaseTime = Time.realtimeSinceStartup;
            var t = optics.Vision.Timing; for (int i=0;i<3;i++) for (int j=0;j<3;j++) t[i,j] = 0;
        }

        static void Write(string label,MR2FLYDroneOptics optics,bool timing)
        {
            var sorted = frames.Skip(1).OrderBy(f=>f).ToList();
            float P(float q) => sorted[Mathf.Clamp((int)(q*(sorted.Count-1)),0,sorted.Count-1)];
            var sb = new StringBuilder();
            sb.AppendLine($"[{label}] {sorted.Count} 幀：平均 {sorted.Average():0.0} ms（{1000/sorted.Average():0} fps），中位 {P(.5f):0.0}，95% {P(.95f):0.0}，99% {P(.99f):0.0}，最大 {sorted.Last():0.0}；超過 50ms 的幀 {sorted.Count(f=>f>50)} 個");
            if (timing)
            {
                var t = optics.Vision.Timing; string[] names = { "取回＋追蹤＋外貌比對", "感測影像渲染", "送出推論" };
                for (int i=0;i<3;i++) if (t[i,2]>0) sb.AppendLine($"  {names[i]}：{t[i,2]:0} 次，平均 {t[i,0]/t[i,2]:0.0} ms，最大 {t[i,1]:0.0} ms");
            }
            File.AppendAllText(Report,sb.ToString());
        }
    }
}
#endif
