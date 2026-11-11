#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 畫面成本實驗：飛行鏡頭以 2560x1600 渲染到離屏貼圖（每幀強制等 GPU 完成），
    /// 逐項關閉一種畫面效果量測每幀時間，找出最耗效能的項目。結束後全部還原。報告：Logs/Render-Cost.txt。
    /// </summary>
    [InitializeOnLoad]
    public static class MR2FLYRenderCostProbe
    {
        const string RequestKey = "MR2FLY.RenderCostProbe";
        const string Report = "Logs/Render-Cost.txt";
        const int W = 2560, H = 1600;
        static MR2FLYBattlefieldMission mission;
        static double opened;
        static int phase, step;
        static float stepStart;
        static readonly List<float> frames = new();
        static List<(string name,Action off,Action on)> tests;
        static RenderTexture big;
        static Texture2D pixel;
        static Camera cam;
        static float baseline;
        static readonly List<Action> restore = new();

        static MR2FLYRenderCostProbe()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(RequestKey,false)) return;
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    opened = EditorApplication.timeSinceStartup; phase = 0; step = -1; frames.Clear();
                    Application.runInBackground = true;
                    EditorApplication.update += Poll;
                }
                if (state==PlayModeStateChange.ExitingPlayMode) RestoreAll();
                if (state==PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(RequestKey,false);
                    if (SessionState.GetBool(RequestKey+".Exit",false)) EditorApplication.Exit(0);
                }
            };
        }

        [MenuItem("MR2FLY/AI/Measure Render Cost (2560x1600)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先停止 Play Mode。");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=MR2FLYBattlefieldSetup.ScenePath)
                EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report,$"畫面成本實驗（飛行鏡頭 {W}x{H}，每項量測 2.5 秒）\n");
            SessionState.SetBool(RequestKey,true);
            EditorApplication.isPlaying = true;
        }
        public static void RunAndExit() { SessionState.SetBool(RequestKey+".Exit",true); Run(); }

        static void RestoreAll()
        {
            foreach (var r in restore) { try { r(); } catch { } }
            restore.Clear();
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                if (EditorApplication.timeSinceStartup-opened>240) throw new Exception("逾時。");
                if (EditorApplication.timeSinceStartup-opened<3) return;
                var optics = Object.FindFirstObjectByType<MR2FLYDroneOptics>();
                if (phase==0)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    mission.SelectAppearance(0);
                    var map = Object.FindFirstObjectByType<MR2FLYNpcDeploymentMap>();
                    var point = RectTransformUtility.WorldToScreenPoint(null,map.transform.TransformPoint(new Vector3(-66,-300,0)));
                    ExecuteEvents.Execute(map.gameObject,new PointerEventData(EventSystem.current){position=point},ExecuteEvents.pointerClickHandler);
                    mission.BeginMission();
                    phase = 1; return;
                }
                if (phase==1)
                {
                    var lens = GameObject.Find("Drone Lens");
                    if (lens==null || !lens.activeInHierarchy || !optics.Vision.Ready) return;
                    var body = mission.Drone.GetComponent<Rigidbody>(); body.isKinematic = true;
                    var c = mission.Target.transform.position;
                    mission.Drone.transform.position = c+new Vector3(0,30,-35);
                    cam = mission.Drone.GetComponentInChildren<Camera>();
                    cam.transform.rotation = Quaternion.LookRotation(c-cam.transform.position);
                    big = new RenderTexture(W,H,24,RenderTextureFormat.DefaultHDR);
                    pixel = new Texture2D(1,1,TextureFormat.RGBA32,false);
                    cam.targetTexture = big;
                    restore.Add(()=>{ if (cam!=null) cam.targetTexture = null; });
                    BuildTests(optics);
                    stepStart = Time.realtimeSinceStartup; phase = 2; return;
                }
                if (phase==2)
                {
                    // 讀回 1 個像素，強制等 GPU 把這一幀畫完，幀時間才包含 GPU 成本。
                    RenderTexture.active = big; pixel.ReadPixels(new Rect(0,0,1,1),0,0); RenderTexture.active = null;
                    float elapsed = Time.realtimeSinceStartup-stepStart;
                    if (elapsed>.7f) frames.Add(Time.unscaledDeltaTime*1000f);   // 前 0.7 秒讓設定生效
                    if (elapsed<3.2f) return;
                    float avg = frames.Average(), worst = frames.Max();
                    if (step<0) { baseline = avg; File.AppendAllText(Report,$"基準（全部開啟）：{avg:0.0} ms（{1000/avg:0} fps），最慢 {worst:0} ms\n\n關閉單一項目後省下的時間：\n"); }
                    else
                    {
                        File.AppendAllText(Report,$"  {tests[step].name,-28} {avg,6:0.0} ms  省 {baseline-avg,5:0.0} ms（{(baseline-avg)/baseline*100,3:0}%）\n");
                        tests[step].on();
                    }
                    step++;
                    if (step>=tests.Count) { RestoreAll(); EditorApplication.update -= Poll; EditorApplication.isPlaying = false; return; }
                    tests[step].off();
                    frames.Clear(); stepStart = Time.realtimeSinceStartup;
                }
            }
            catch (Exception error)
            {
                File.AppendAllText(Report,"FAIL："+error.Message+"\n"+error.StackTrace+"\n");
                RestoreAll(); EditorApplication.update -= Poll; EditorApplication.isPlaying = false;
            }
        }

        static void BuildTests(MR2FLYDroneOptics optics)
        {
            var asset = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var data = cam.GetUniversalAdditionalCameraData();
            var rendererData = ((ScriptableRendererData[])typeof(UniversalRenderPipelineAsset)
                .GetField("m_RendererDataList",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(asset))[0];
            var ssao = rendererData.rendererFeatures.FirstOrDefault(f=>f!=null && f.name.Contains("AmbientOcclusion"));
            var terrains = Terrain.activeTerrains;
            var npcRenderers = mission.Roster.SelectMany(n=>n.GetComponentsInChildren<Renderer>()).Where(r=>r.enabled).ToArray();
            var particles = Object.FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None).Where(r=>r.enabled).ToArray();
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.enabled).ToArray();
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l=>l.enabled && l.type!=LightType.Directional).ToArray();

            bool post = data.renderPostProcessing, shadows = data.renderShadows, hdr = asset.supportsHDR;
            bool opaque = asset.supportsCameraOpaqueTexture, depth = asset.supportsCameraDepthTexture;
            float scale = asset.renderScale, shadowDistance = asset.shadowDistance; int cascades = asset.shadowCascadeCount;
            var detail = terrains.Select(t=>t.detailObjectDistance).ToArray();
            var trees = terrains.Select(t=>t.treeDistance).ToArray();
            bool ssaoOn = ssao!=null && ssao.isActive;
            // 無論中途發生什麼事，離開 Play 模式前把資產設定全部還原（執行期改 URP 資產會寫回檔案）。
            restore.Add(()=>
            {
                asset.supportsHDR = hdr; asset.supportsCameraOpaqueTexture = opaque; asset.supportsCameraDepthTexture = depth;
                asset.renderScale = scale; asset.shadowDistance = shadowDistance; asset.shadowCascadeCount = cascades;
                if (ssao!=null) ssao.SetActive(ssaoOn);
            });

            File.AppendAllText(Report,$"目前設定：後製 {post}、陰影 {shadows}（距離 {shadowDistance}、{cascades} 層）、SSAO {ssaoOn}、HDR {hdr}、不透明貼圖 {opaque}、深度貼圖 {depth}、渲染比例 {scale}\n"+
                $"場景：人物 Renderer {npcRenderers.Length}、粒子 {particles.Length}、點光/聚光 {lights.Length}、地形 {terrains.Length} 塊（草距離 {detail.FirstOrDefault():0}、樹距離 {trees.FirstOrDefault():0}）\n\n");

            tests = new List<(string,Action,Action)>
            {
                ("AI 掃描暫停", ()=>optics.Vision.Paused = true, ()=>optics.Vision.Paused = false),
                ("SSAO 環境遮蔽關閉", ()=>ssao?.SetActive(false), ()=>ssao?.SetActive(ssaoOn)),
                ("後製（Bloom 等）關閉", ()=>data.renderPostProcessing = false, ()=>data.renderPostProcessing = post),
                ("陰影關閉", ()=>data.renderShadows = false, ()=>data.renderShadows = shadows),
                ("陰影 4 層→2 層", ()=>asset.shadowCascadeCount = 2, ()=>asset.shadowCascadeCount = cascades),
                ("HDR 關閉", ()=>asset.supportsHDR = false, ()=>asset.supportsHDR = hdr),
                ("不透明／深度貼圖關閉", ()=>{ asset.supportsCameraOpaqueTexture = false; asset.supportsCameraDepthTexture = false; },
                                       ()=>{ asset.supportsCameraOpaqueTexture = opaque; asset.supportsCameraDepthTexture = depth; }),
                ("渲染比例 0.75", ()=>asset.renderScale = .75f, ()=>asset.renderScale = scale),
                ("渲染比例 0.5", ()=>asset.renderScale = .5f, ()=>asset.renderScale = scale),
                ("地形草叢關閉", ()=>{ foreach (var t in terrains) t.detailObjectDistance = 0; }, ()=>{ for (int i=0;i<terrains.Length;i++) terrains[i].detailObjectDistance = detail[i]; }),
                ("地形樹木關閉", ()=>{ foreach (var t in terrains) t.treeDistance = 0; }, ()=>{ for (int i=0;i<terrains.Length;i++) terrains[i].treeDistance = trees[i]; }),
                ("地形整個不畫", ()=>{ foreach (var t in terrains) t.drawHeightmap = t.drawTreesAndFoliage = false; }, ()=>{ foreach (var t in terrains) t.drawHeightmap = t.drawTreesAndFoliage = true; }),
                ("人物全部隱藏", ()=>{ foreach (var r in npcRenderers) r.enabled = false; }, ()=>{ foreach (var r in npcRenderers) if (r!=null) r.enabled = true; }),
                ("粒子（煙火）隱藏", ()=>{ foreach (var r in particles) r.enabled = false; }, ()=>{ foreach (var r in particles) if (r!=null) r.enabled = true; }),
                ("點光／聚光關閉", ()=>{ foreach (var l in lights) l.enabled = false; }, ()=>{ foreach (var l in lights) if (l!=null) l.enabled = true; }),
                ("UI 全部隱藏", ()=>{ foreach (var c in canvases) c.enabled = false; }, ()=>{ foreach (var c in canvases) if (c!=null) c.enabled = true; }),
                ("人物腳本全部停用（CPU）", ()=>{ foreach (var n in mission.Roster) foreach (var b in n.GetComponentsInChildren<Behaviour>()) b.enabled = false; },
                                           ()=>{ }),
            };
        }
    }
}
#endif
