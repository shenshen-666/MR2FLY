#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC.Validation
{
    // 僅開發建置且明確指定 -npc-smoke 時啟用，不進入一般玩家流程。
    public sealed class MR2FLYBattlefieldPlayerProbe : MonoBehaviour
    {
        [Serializable] private sealed class Result
        {
            public string status;
            public string device;
            public string graphics;
            public string resolution;
            public int npcCount;
            public int frames;
            public float seconds;
            public float averageFps;
            public float p95FrameMs;
            public float managedAndNativeMb;
            public float maxVehicleKph;
            public string note;
        }
        private readonly List<float> frameTimes = new List<float>();
        private readonly Dictionary<MR2FLYVehiclePatrol,Vector3> lastVehiclePositions = new Dictionary<MR2FLYVehiclePatrol,Vector3>();
        private MR2FLYBattlefieldMission mission;
        private readonly Result result = new Result();
        private int phase;
        private double started;
        private double phaseStart;
        private bool finished;
        private string evidence = "Windows Player 實際執行驗證\n";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            if (Environment.GetCommandLineArgs().Contains("-npc-smoke")) new GameObject("NPC Player Verification").AddComponent<MR2FLYBattlefieldPlayerProbe>();
        }
        private void Start()
        {
            Directory.CreateDirectory("Logs");
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            started = Time.realtimeSinceStartupAsDouble;
            result.device = SystemInfo.processorType;
            result.graphics = SystemInfo.graphicsDeviceName;
            result.resolution = Screen.width+"x"+Screen.height;
        }
        private void Update()
        {
            if (finished) return;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (now-started>100) throw new Exception("Windows Player 驗證逾時。");
                if (phase==0 && now-started>3)
                {
                    mission = FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    Require(mission!=null && mission.Roster.Count==48,"Player 正常載入部署畫面及 48 名 NPC");
                    Require(mission.Roster.All(n=>n.GetComponentInChildren<Animator>().runtimeAnimatorController!=null),"Player 全員保留有效動畫控制器引用");
                    var armed = mission.Roster.Where(n=>n.Duty==NpcDuty.Guard).Select(n=>n.GetComponentInChildren<Animator>()).ToArray();
                    Require(armed.Length==12 && armed.All(a=>a.isHuman && a.GetBoneTransform(HumanBodyBones.Head).name=="Bip001 Head"),"Player 載入十二名有效 Humanoid 持槍哨兵");
                    Require(FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None).Length==8,"Player 載入四組雙車調度車隊");
                    Require(FindObjectsByType<MR2FLYBridgeTraffic>(FindObjectsSortMode.None).Length==2,"Player 載入南北兩座單線短橋");
                    Canvas.ForceUpdateCanvases();
                    foreach (var text in FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None))
                    {
                        var corners = new Vector3[4];
                        text.rectTransform.GetWorldCorners(corners);
                        Require(corners.All(c=>c.x>=-1 && c.x<=Screen.width+1 && c.y>=-1 && c.y<=Screen.height+1),"UI 位於畫面內："+text.name);
                    }
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/NPC-PCPlayer-Deployment.png"));
                    phase = 1;
                    phaseStart = now;
                }
                else if (phase==1 && now-phaseStart>1)
                {
                    mission.SelectAppearance(3);
                    mission.SelectRegion(new Vector2(.42f,.15f));
                    Require(mission.BeginMission(),"Player 可部署目標並交接無人機");
                    phase = 2;
                    phaseStart = now;
                }
                else if (phase==2)
                {
                    frameTimes.Add(Time.unscaledDeltaTime);
                    foreach (var tank in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None))
                    {
                        if (lastVehiclePositions.TryGetValue(tank,out var previous))
                        {
                            Vector3 movement = tank.transform.position-previous;
                            result.maxVehicleKph = Mathf.Max(result.maxVehicleKph,new Vector2(movement.x,movement.z).magnitude/Mathf.Max(.0001f,Time.deltaTime)*3.6f);
                        }
                        lastVehiclePositions[tank] = tank.transform.position;
                    }
                    if (now-phaseStart<30) return;
                    result.frames = frameTimes.Count;
                    result.seconds = (float)(now-phaseStart);
                    result.averageFps = frameTimes.Count/result.seconds;
                    frameTimes.Sort();
                    result.p95FrameMs = frameTimes[Mathf.Min(frameTimes.Count-1,Mathf.FloorToInt(frameTimes.Count*.95f))]*1000;
                    result.npcCount = mission.Roster.Count;
                    result.managedAndNativeMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/1048576f;
                    Require(result.frames>60 && result.npcCount==49,"49 名 NPC 的 Player 模擬持續前進 30 秒");
                    foreach (var tank in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None))
                    {
                        var agent = tank.GetComponent<NavMeshAgent>();
                        evidence += tank.name+"：巡邏啟用="+tank.enabled+"，導航="+agent.isOnNavMesh+"，行駛="+tank.TravelledMeters.ToString("F2")+"m，等待="+tank.IsWaiting+"，位置="+tank.transform.position+"\n";
                    }
                    Require(FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None).All(t=>t.TravelledMeters>3f && t.GetComponent<NavMeshAgent>().isOnNavMesh),"Player 八台坦克在寬車體導航區實際調度");
                    Require(result.maxVehicleKph>1f && result.maxVehicleKph<=23f,"Player 一倍速車體實際位移符合限速，最高="+result.maxVehicleKph.ToString("F2")+"km/h");
                    Require(mission.Roster.Count(n=>n.ConversationsStarted>0)>=8,"Player 四營地雙人交談已實際開始");
                    Require(mission.Roster.All(n=>n.GetComponent<NavMeshAgent>().isOnNavMesh),"所有 NPC 保持在導航區");
                    Require(mission.Target.TravelledMeters>1f,"目標在 Player 中實際行走");
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/NPC-PCPlayer-Flight.png"));
                    phase = 3;
                    phaseStart = now;
                }
                else if (phase==3 && now-phaseStart>1)
                {
                    var other = mission.Roster.First(n=>n!=mission.Target);
                    Require(other.GetComponent<NavMeshAgent>().Warp(mission.Target.transform.position+Vector3.right),"Player 測試旁人已放入爆炸範圍");
                    mission.ResolveImpact(mission.Target.transform.position);
                    Require(mission.TargetKilled && mission.CollateralKills>=1 && mission.Score==100-30*mission.CollateralKills,"Player 指定目標成功且逐人扣除誤殺分數");
                    phase = 6;
                    phaseStart = now;
                }
                else if (phase==6 && now-phaseStart>.6)
                {
                    // 等動態中文字型及 Canvas 完成更新，再取穩定的結算畫面。
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/NPC-PCPlayer-Result.png"));
                    phase = 4;
                    phaseStart = now;
                }
                else if (phase==4 && now-phaseStart>1)
                {
                    mission.Restart();
                    phase = 5;
                    phaseStart = now;
                }
                else if (phase==5 && now-phaseStart>3)
                {
                    mission = FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    Require(mission!=null && !mission.IsActive && !mission.HasResult && mission.Roster.Count==48,"重新部署成功回到乾淨的規劃畫面");
                    Finish(true);
                }
            }
            catch (Exception error)
            {
                evidence += "失敗："+error+"\n";
                Finish(false);
            }
        }
        private void Require(bool condition,string text)
        {
            if (!condition) throw new InvalidOperationException(text);
            evidence += "通過："+text+"\n";
        }
        private void Finish(bool passed)
        {
            finished = true;
            if (passed && new[]{"Deployment","Flight","Result"}.Any(name=>!File.Exists(Path.GetFullPath("Logs/NPC-PCPlayer-"+name+".png"))))
            {
                passed = false;
                evidence += "失敗：獨立遊戲截圖尚未成功保存。\n";
            }
            result.status = passed ? "PASS" : "FAIL";
            result.note = "單機開發建置、靜態出生點視角，49 人、8 台調度坦克及大型煙火模擬 30 秒；不是完整車隊往返、戰鬥尖峰或 Quest 效能驗收。Editor 與其他應用同時運行。";
            File.WriteAllText("Logs/NPC-PCPlayer-Probe.json",JsonUtility.ToJson(result,true));
            File.WriteAllText("Logs/NPC-PCPlayer-Probe.txt",evidence+result.status+"\n");
            Application.Quit(passed ? 0 : 1);
        }
    }
}
#endif
