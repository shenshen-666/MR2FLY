#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 任務作戰 Play Mode 驗證：
    /// 1. 10 種任務逐一部署、快轉，確認車輛行駛／上下車／架設流程推進，敵方完成任務時結算為失敗。
    /// 2. 撞擊判定：運兵車上的指揮官、彈藥車（殉爆）、坦克（直接命中）。
    /// 3. 反應：車輛警戒加速、逼近棄車（乘員下車並交給個人警覺）。
    /// 4. 拍攝車輛特寫到 Logs/Operations-2026-11-24/。
    /// 報告：Logs/Operations-Validation.txt。
    /// </summary>
    [InitializeOnLoad]
    public static class MR2FLYOperationValidation
    {
        const string Request = "MR2FLY.Operations.Validate";
        const string Report = "Logs/Operations-Validation.txt";
        const string Shots = "Logs/Operations-2026-11-24";
        const float TimeScale = 8f;

        enum Kind { Complete, Strike, React, ReactClose, ReactFoot, ReactHold, Cannon, Crash, Perception }
        struct Case { public int op; public Kind kind; public float strikeAt; public float limit; }

        static readonly List<Case> cases = new List<Case>();
        static int index = -1, failures, errors;
        static float started;
        static bool deployed, acted;
        static MR2FLYBattlefieldMission mission;
        static readonly HashSet<string> phases = new HashSet<string>();
        static float maxProgress;
        static bool exitWhenDone;
        static double opened;

        static MR2FLYOperationValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Request, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    BuildCases();
                    index = -1; failures = 0; errors = 0;
                    Application.runInBackground = true;
                    Application.logMessageReceived += OnLog;
                    EditorApplication.update += Poll;
                    Next();
                }
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    SessionState.SetBool(Request, false);
                    Application.logMessageReceived -= OnLog;
                    EditorApplication.update -= Poll;
                    if (SessionState.GetBool(Request + ".Exit", false)) EditorApplication.Exit(failures == 0 ? 0 : 1);
                }
            };
        }

        [MenuItem("MR2FLY/Operations/Validate All Operations (Play Mode)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play Mode。");
            Directory.CreateDirectory(Shots);
            File.WriteAllText(Report, DateTime.Now + " 任務作戰 Play Mode 驗證\n");
            EditorSceneManager.OpenScene(MR2FLYBattlefieldSetup.ScenePath);
            SessionState.SetBool(Request, true);
            EditorApplication.isPlaying = true;
        }

        /// <summary>命令列入口（非 batchmode，才能進 Play Mode 並拍照）：驗證完自動關閉 Unity。</summary>
        public static void RunAndExit()
        {
            SessionState.SetBool(Request + ".Exit", true);
            Run();
        }

        static void BuildCases()
        {
            cases.Clear();
            string only = System.Environment.GetEnvironmentVariable("MR2FLY_OPS_ONLY");   // 例：「1,3」只跑這幾種任務的完成流程
            if (!string.IsNullOrEmpty(only))
            {
                foreach (var n in only.Split(',')) cases.Add(new Case { op = int.Parse(n) - 1, kind = Kind.Complete, limit = 330 });
                return;
            }
            for (int i = 0; i < 10; i++) cases.Add(new Case { op = i, kind = Kind.Complete, limit = i == 8 ? 520 : 330 });
            cases.Add(new Case { op = 0, kind = Kind.Strike, strikeAt = 25, limit = 120 });   // 運兵車上的指揮官
            cases.Add(new Case { op = 2, kind = Kind.Strike, strikeAt = 25, limit = 120 });   // 彈藥車殉爆
            cases.Add(new Case { op = 4, kind = Kind.Strike, strikeAt = 25, limit = 120 });   // 坦克
            cases.Add(new Case { op = 0, kind = Kind.React, strikeAt = 20, limit = 90 });       // 車上小隊：無人機在遠處
            cases.Add(new Case { op = 1, kind = Kind.ReactClose, strikeAt = 20, limit = 90 });  // 車上小隊：無人機壓到頭上
            cases.Add(new Case { op = 5, kind = Kind.ReactFoot, strikeAt = 3, limit = 90 });    // 徒步信差與護衛
            cases.Add(new Case { op = 8, kind = Kind.ReactFoot, strikeAt = 6, limit = 90 });    // 徒步運補隊
            cases.Add(new Case { op = 7, kind = Kind.ReactHold, strikeAt = 0, limit = 400 });   // 架設迫擊砲中
            cases.Add(new Case { op = 0, kind = Kind.Cannon, strikeAt = 3, limit = 60 });       // 巡邏坦克主砲
            cases.Add(new Case { op = 0, kind = Kind.Crash, strikeAt = 3, limit = 90 });        // 無人機撞上停放的空車
            cases.Add(new Case { op = 0, kind = Kind.Perception, strikeAt = 8, limit = 90 });   // 車上乘員的視野與發現距離
        }

        static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error)
            {
                errors++;
                Write($"  ! {type}: {message.Split('\n')[0]}");
            }
        }

        static void Write(string line) { File.AppendAllText(Report, line + "\n"); Debug.Log("[OperationValidation] " + line); }

        static void Check(bool ok, string label)
        {
            if (!ok) failures++;
            Write($"  {(ok ? "PASS" : "FAIL")} {label}");
        }

        static void Next()
        {
            index++;
            Time.timeScale = 1;
            if (index >= cases.Count)
            {
                Write($"完成：失敗 {failures} 項、錯誤訊息 {errors} 則");
                EditorApplication.isPlaying = false;
                return;
            }
            deployed = acted = false;
            nextTrace = 0;
            minRadius = float.MaxValue; spins = 0; steerVehicle = null; holdForced = false;
            vehicleSink = npcSink = 0; vehicleSamples = vehicleDeep = npcSamples = npcDeep = 0; groundFrame = 0; sinkWhere = ""; treeHits.Clear(); treeWhere = ""; treeRoad.Clear();
            phases.Clear(); maxProgress = 0;
            opened = EditorApplication.timeSinceStartup;
            if (index > 0) Object.FindFirstObjectByType<MR2FLYBattlefieldMission>().Restart();
        }

        static void Poll()
        {
            if (!EditorApplication.isPlaying || index < 0 || index >= cases.Count) return;
            EditorApplication.QueuePlayerLoopUpdate();
            try
            {
                var c = cases[index];
                if (EditorApplication.timeSinceStartup - opened < 2.5) return;
                if (!deployed)
                {
                    mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    if (mission == null || mission.Director == null || Time.timeSinceLevelLoad < 1f) return;
                    Deploy(c);
                    return;
                }
                if (EditorApplication.timeSinceStartup - opened > 240) throw new Exception("單項驗證逾時（實際時間 240 秒）");
                var d = mission.Director;
                if (!string.IsNullOrEmpty(d.Phase)) phases.Add(System.Text.RegularExpressions.Regex.Replace(d.Phase, @"[0-9]+", "#"));
                maxProgress = Mathf.Max(maxProgress, d.Progress);
                float t = Time.time - started;
                if (c.kind == Kind.Complete) PollComplete(c, d, t);
                else if (c.kind == Kind.Strike) PollStrike(c, d, t);
                else if (c.kind == Kind.Cannon) PollCannon(c, d, t);
                else if (c.kind == Kind.Crash) PollCrash(c, d, t);
                else if (c.kind == Kind.Perception) PollPerception(c, d, t);
                else PollReact(c, d, t);
            }
            catch (Exception e)
            {
                failures++;
                Write("  FAIL 例外：" + e.Message);
                Next();
            }
        }

        static void Deploy(Case c)
        {
            var d = mission.Director;
            var op = d.Operations[c.op];
            var looks = (MR2FLYNpcAppearance[])typeof(MR2FLYBattlefieldMission).GetField("appearances", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mission);
            typeof(MR2FLYBattlefieldMission).GetField("playIntroCinematic", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(mission, false);
            d.DebugOffer(op, looks[c.op % looks.Length]);
            mission.SelectOperation(0);
            Write($"[{index + 1}/{cases.Count}] {op.title}（{op.codename}）— {c.kind}");
            // 找一個合格的起飛點
            bool launched = false;
            for (int gx = 1; gx < 10 && !launched; gx++)
                for (int gy = 1; gy < 10 && !launched; gy++)
                {
                    mission.SelectRegion(new Vector2(gx / 10f, gy / 10f));
                    launched = mission.BeginMission();
                }
            Check(launched, "選定起飛點並部署");
            if (!launched) { Next(); return; }
            deployed = true;
            started = Time.time;
            Time.timeScale = c.kind == Kind.Complete ? TimeScale : 3f;
            Check(d.Members.Count > 0 && d.Members.All(m => m != null), $"生成任務編組 {d.Members.Count} 人、車輛 {d.Vehicles.Count} 台");
            if (op.HasTargetPerson) Check(d.TargetPerson != null, "生成指定目標：" + (d.TargetAppearance != null ? d.TargetAppearance.DisplayName : "?"));
            if (index == 0)
            {
                // 場景所有載具都要貼在地面上（不可懸空）
                var floating = new List<string>();
                foreach (var v in MR2FLYMilitaryVehicle.All)
                {
                    if (v == null) continue;
                    float ground = float.MinValue;
                    foreach (var hit in Physics.RaycastAll(v.transform.position + Vector3.up * 400f, Vector3.down, 800f, ~0, QueryTriggerInteraction.Ignore))
                        if (hit.collider is TerrainCollider) ground = Mathf.Max(ground, hit.point.y);
                    float gap = v.transform.position.y - ground;
                    if (Mathf.Abs(gap) > 1.5f) floating.Add($"{v.name}（離地 {gap:0.0} m）");
                }
                Check(floating.Count == 0, $"場景 {MR2FLYMilitaryVehicle.All.Count} 台載具都在地面上" + (floating.Count > 0 ? "：" + string.Join("、", floating) : ""));
                int playing = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None).Count(x => x.isPlaying);
                Check(playing < 32, $"同時播放中的聲源 {playing} 個（上限 32，超過會擠掉介面音效）");
                int pool = MR2FLYMilitaryVehicle.All.Count(v => v != null && v.transform.parent != null && v.transform.parent.name.StartsWith("Motor Pools") && v.GetComponent<UnityEngine.AI.NavMeshObstacle>() != null);
                Check(pool == 9, $"車場坦克改用動態挖洞（{pool}/9）");
            }
            int riders = d.Members.Count(m => m.IsRiding);
            Write($"  部署時已在車上 {riders} 人");
        }

        static float nextTrace;
        static void PollComplete(Case c, MR2FLYOperationDirector d, float t)
        {
            if (System.Environment.GetEnvironmentVariable("MR2FLY_OPS_ONLY") != null && t >= nextTrace && d.Vehicles.Count > 0)
            {
                nextTrace = t + 4f;
                var v = d.Vehicles[0];
                Write($"  t={t:0} 位置 {v.transform.position} {v.DebugState}");
            }
            if (!acted && t > 12f)
            {
                acted = true;
                Shot(d, c.op, "early");
                MeasureSeats(d, c.op);
            }
            MeasureSteering(d);
            MeasureGround(d);
            if (mission.HasResult)
            {
                Check(mission.OperationFailed && !mission.TargetKilled, $"敵方完成任務 → 任務失敗結算（{t:0} 秒）");
                if (d.Current.flow == OperationFlow.Convoy && d.FootUnits.Count > 0 && d.Vehicles.Count > 0)
                {
                    var alive = d.FootUnits.Where(m => m != null && !m.IsDead).ToList();
                    float far = alive.Count > 0 ? alive.Max(m => Vector3.Distance(m.transform.position, d.Vehicles[0].transform.position)) : 999;
                    Check(alive.Count == d.FootUnits.Count && far < 30f, $"步兵徒步跟隨坦克抵達（{alive.Count} 人，最遠離坦克 {far:0} m）");
                }
                Check(vehicleSink < .35f && npcSink < .25f,
                    $"斜坡貼地：車底最深陷入 {vehicleSink:0.00} m（超過 0.15m 的取樣 {Pct(vehicleDeep, vehicleSamples)}）、人腳最深陷入 {npcSink:0.00} m（超過 0.1m {Pct(npcDeep, npcSamples)}）{sinkWhere}");
                Check(treeHits.Count == 0, $"行駛中的車沒有穿過樹（穿過 {treeHits.Count} 棵{(treeHits.Count > 0 ? "，例：" + treeWhere + "，離道路中心 " + string.Join("/", treeRoad.Select(x => x.ToString("0.0"))) + " m" : "")}）");
                if (steerVehicle != null)
                    Check(spins == 0 && minRadius >= SteerLimit(steerVehicle) * .8f,
                        $"{steerVehicle.DisplayName} 前輪轉向：最小迴轉半徑 {minRadius:0.0} m（理論下限 {SteerLimit(steerVehicle):0.0} m）、原地自轉 {spins} 次");
                Write($"  階段：{string.Join(" → ", phases)}");
                foreach (var v in d.Vehicles) Write($"  車輛 {v.DisplayName} 行駛 {v.TravelledMeters:0} m");
                Shot(d, c.op, "end");
                Next();
                return;
            }
            if (t > c.limit)
            {
                Check(false, $"{c.limit} 秒內敵方未完成任務（最高進度 {maxProgress:P0}）");
                Write($"  階段：{string.Join(" → ", phases)}");
                foreach (var v in d.Vehicles) Write($"  車輛 {v.DisplayName} 行駛 {v.TravelledMeters:0} m 剩餘 {v.RemainingMeters:0} m 繞行 {v.Detours} 次 位置 {v.transform.position}");
                foreach (var m in d.Members.Take(6)) Write($"  人員 {m.name} 位置 {m.transform.position} 乘車={m.IsRiding} 命令到達={m.OrderArrived} 警戒={m.IsThreatened} 死亡={m.IsDead}");
                Shot(d, c.op, "timeout");
                Next();
            }
        }

        static void PollStrike(Case c, MR2FLYOperationDirector d, float t)
        {
            if (!acted && t > c.strikeAt)
            {
                acted = true;
                Shot(d, c.op, "before-strike");
                Vector3 impact = d.FocusPoint;
                var key = d.Vehicles.FirstOrDefault(v => v.WouldBeDestroyed(impact));
                Write($"  撞擊點 {impact}（車輛 {(key != null ? key.DisplayName : "無")}）");
                mission.ResolveImpact(impact);
                Check(mission.TargetKilled, "直接命中完成主要目標");
                Write($"  分數 {mission.Score}　敵兵陣亡 {mission.EnemyKills}");
                if (c.op == 2) Check(mission.EnemyKills >= 1 || d.Vehicles.Count(v => v.WouldBeDestroyed(impact)) >= 1, "彈藥車殉爆波及");
            }
            if (acted && mission.HasResult && !mission.Replay.IsPlaying)
            {
                Check(d.Vehicles.Any(v => v.IsDestroyed) || c.op == 0, "回放後車輛呈現被摧毀殘骸");
                Shot(d, c.op, "wreck", true);
                Next();
            }
            else if (t > c.limit) { Check(false, "撞擊流程逾時"); Next(); }
        }

        /// <summary>乘員坐姿：臀部骨骼相對座面高度、雙腳相對座面高度、臀部在座面前後的位置（座位座標）。</summary>
        static void MeasureSeats(MR2FLYOperationDirector d, int op)
        {
            foreach (var v in d.Vehicles)
            {
                if (v == null || v.IsTracked) continue;
                var lines = new List<string>();
                foreach (var npc in v.Occupants)
                {
                    var seat = npc.transform.parent;
                    var animator = npc.Animator;
                    if (seat == null || animator == null || !animator.isHuman) continue;
                    Vector3 hips = seat.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.Hips).position);
                    float foot = Mathf.Min(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position.y, animator.GetBoneTransform(HumanBodyBones.RightFoot).position.y) - seat.position.y;
                    Vector3 knee = seat.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position);
                    var info = animator.GetCurrentAnimatorClipInfo(0);
                    lines.Add($"{seat.name}:臀{hips.y:0.00}/前{hips.z:0.00} 膝{knee.y:0.00} 腳{foot:0.00} [{(info.Length > 0 ? info[0].clip.name : "?")}]");
                }
                if (lines.Count > 0) Write($"  坐姿 {v.DisplayName}：{string.Join("  ", lines.Take(4))}");
                if (lines.Count > 0) SeatShot(v, op);
            }
        }

        /// <summary>從車側、座位高度拍乘員特寫。</summary>
        static void SeatShot(MR2FLYMilitaryVehicle v, int op)
        {
            var go = new GameObject("Seat Camera");
            var cam = go.AddComponent<Camera>();
            Vector3 center = v.transform.position + v.transform.up * 2.2f;
            go.transform.position = center + v.transform.right * 6f + v.transform.up * 1.2f - v.transform.forward * 1.5f;
            go.transform.LookAt(center - v.transform.forward * 1.2f);
            cam.fieldOfView = 50;
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            File.WriteAllBytes($"{Shots}/op{op + 1:00}-seats-{v.name.GetHashCode() & 0xff}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }

        static float vehicleSink, npcSink;
        static readonly HashSet<Vector3> treeHits = new HashSet<Vector3>();
        static string treeWhere = "";
        static readonly List<float> treeRoad = new List<float>();
        static int vehicleSamples, vehicleDeep, npcSamples, npcDeep, groundFrame;
        static string sinkWhere = "";
        static string Pct(int a, int b) => b == 0 ? "0%" : $"{100f * a / b:0.0}%";

        /// <summary>除錯：陷入點的側面、俯視截圖與射線命中清單（設環境變數 MR2FLY_SINK_SHOT 才啟用）。</summary>
        static void DebugSink(MR2FLYMilitaryVehicle v, Vector3 w)
        {
            var hits = Physics.RaycastAll(w + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance)
                .Select(h => $"{h.collider.name}({h.collider.GetType().Name})@{h.point.y:0.00}/地形高{MR2FLYMilitaryVehicle.GroundHeight(h):0.00}");
            Write($"  陷入除錯 {v.name} 中心 {v.transform.position} 傾角 {Vector3.Angle(v.transform.up, Vector3.up):0} 取樣本地 {v.transform.InverseTransformPoint(w)} 射線 {string.Join("、", hits)}");
            var go = new GameObject("Sink Camera");
            var cam = go.AddComponent<Camera>();
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt; cam.fieldOfView = 55;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            foreach (var (tag, pos) in new[] { ("side", w - v.transform.right * 14f + Vector3.up * 4f), ("front", w + v.transform.forward * 14f + Vector3.up * 3f) })
            {
                go.transform.position = pos; go.transform.LookAt(v.transform.position + Vector3.up);
                cam.Render(); RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                File.WriteAllBytes($"{Shots}/sink-{tag}-{v.name.Replace(' ', '_')}.png", tex.EncodeToPNG());
            }
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }

        static bool TerrainHeight(Vector3 p, out float y)
        {
            y = float.MinValue;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, p.y + 30f, p.z), Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider is TerrainCollider) y = Mathf.Max(y, MR2FLYMilitaryVehicle.GroundHeight(hit));
            return y > float.MinValue;
        }

        /// <summary>行駛中的車（任務車、巡邏坦克）車底 3×5 點、走路中的人雙腳，量陷進地形多深。</summary>
        static void MeasureGround(MR2FLYOperationDirector d)
        {
            if (++groundFrame % 4 != 0) return;
            foreach (var v in MR2FLYMilitaryVehicle.All)
            {
                if (v == null || v.IsDestroyed) continue;
                var patrol = v.GetComponent<MR2FLYVehiclePatrol>();
                if (!v.IsDriving && !(patrol != null && patrol.enabled)) continue;
                var feet = v.FootprintLocal;          // 履帶／車輪著地範圍
                if (feet.size == Vector3.zero) continue;
                // 車身範圍內有樹幹＝穿樹
                foreach (var tree in MR2FLYTreeCover.Trees)
                {
                    if ((tree - v.transform.position).sqrMagnitude > 100f) continue;
                    Vector3 local = v.transform.InverseTransformPoint(tree);
                    if (Mathf.Abs(local.x - feet.center.x) < feet.extents.x * .9f && Mathf.Abs(local.z - feet.center.z) < feet.extents.z * .9f && !treeHits.Contains(tree))
                    { treeHits.Add(tree); treeWhere = $"{v.name} @ {tree}"; treeRoad.Add(MR2FLYMilitaryEnvironmentSetup.RoadDistance(tree)); }
                }
                for (int x = -1; x <= 1; x++)
                    for (int z = -2; z <= 2; z++)
                    {
                        Vector3 local = new Vector3(feet.center.x + x * feet.extents.x * .9f, feet.min.y, feet.center.z + z * feet.extents.z * .45f);
                        Vector3 w = v.transform.TransformPoint(local);
                        if (!TerrainHeight(w, out float g)) continue;
                        float sink = g - w.y;
                        if (sink > 3f) continue;           // 橋下、隧道
                        vehicleSamples++;
                        if (sink > .15f) vehicleDeep++;
                        if (sink > vehicleSink)
                        {
                            vehicleSink = sink;
                            sinkWhere = $"（車 {v.name} @ {w}）";
                            if (System.Environment.GetEnvironmentVariable("MR2FLY_SINK_SHOT") is string shotAt && sink > float.Parse(shotAt)) DebugSink(v, w);
                        }
                    }
            }
            foreach (var npc in d.Members.Concat(mission.Roster.Take(40)))
            {
                if (npc == null || npc.IsDead || npc.IsRiding || npc.Animator == null || !npc.Animator.isHuman) continue;
                foreach (var bone in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                {
                    var foot = npc.Animator.GetBoneTransform(bone);
                    if (foot == null || !TerrainHeight(foot.position, out float g)) continue;
                    float sink = g - (foot.position.y - .09f);
                    if (sink > 2f) continue;
                    npcSamples++;
                    if (sink > .1f) npcDeep++;
                    npcSink = Mathf.Max(npcSink, sink);
                }
            }
        }

        static int perceptionStage;
        static float stageAt;

        /// <summary>
        /// 運兵車行駛中：無人機在前方 140m 高空（太遠、仰角高、封閉車廂）→ 不該發現；
        /// 正後方 45m（車廂看不到後方、引擎聲蓋過）→ 不該目視；前方 45m 低仰角 → 數秒內發現。
        /// </summary>
        static void PollPerception(Case c, MR2FLYOperationDirector d, float t)
        {
            var truck = d.Vehicles[0];
            Vector3 f = truck.transform.forward; f.y = 0; f.Normalize();
            if (t < c.strikeAt) { perceptionStage = 0; return; }
            if (perceptionStage == 0) { perceptionStage = 1; stageAt = t; }
            float since = t - stageAt;
            Vector3 eye = truck.transform.position + Vector3.up * 2.4f;
            if (perceptionStage == 1)
            {
                HoldDrone(eye + f * 140f + Vector3.up * 60f);
                if (since > 8f)
                {
                    Check(!truck.HasVisual && !truck.IsAlerted, $"前方 140m、高 60m：乘員沒發現（看見={truck.HasVisual} 警戒={truck.IsAlerted}）");
                    perceptionStage = 2; stageAt = t;
                }
            }
            else if (perceptionStage == 2)
            {
                HoldDrone(eye - f * 45f + Vector3.up * 8f);
                if (since > 8f)
                {
                    Check(!truck.HasVisual, $"正後方 45m：封閉車廂看不到（看見={truck.HasVisual}）");
                    perceptionStage = 3; stageAt = t;
                }
            }
            else if (perceptionStage == 3)
            {
                HoldDrone(eye + f * 45f + Vector3.up * 10f);
                if (truck.HasVisual) { Check(true, $"前方 45m 低仰角：{since:0.0} 秒後發現"); Next(); return; }
                if (since > 10f) { Check(false, "前方 45m 低仰角 10 秒內沒發現"); Next(); }
            }
        }

        static MR2FLYMilitaryVehicle steerVehicle;
        static Vector3 steerPosition, steerForward;
        static float minRadius;
        static int spins;
        static bool holdForced;

        static float SteerLimit(MR2FLYMilitaryVehicle v)
        {
            var so = new SerializedObject(v);
            float wheelbase = so.FindProperty("wheelbase").floatValue;
            if (wheelbase <= 0) wheelbase = 3.2f;
            return wheelbase / Mathf.Tan(so.FindProperty("maxSteerAngle").floatValue * Mathf.Deg2Rad);
        }

        /// <summary>每幀量輪型車：轉向角變化 ÷ 行進距離 = 曲率；不前進卻轉向就是原地自轉。</summary>
        static Vector3 lastFramePosition;
        static float pathSinceSample;

        /// <summary>每幀量輪型車：航向變化 ÷ 實際行駛路程（逐幀累加，倒車再前進也算）＝曲率；沒移動卻轉向就是原地自轉。</summary>
        static void MeasureSteering(MR2FLYOperationDirector d)
        {
            var v = d.Vehicles.FirstOrDefault(x => x != null && !x.IsTracked && !x.IsDestroyed);
            if (v == null) return;
            if (steerVehicle != v) { steerVehicle = v; steerForward = Flat(v.transform.forward); lastFramePosition = v.transform.position; pathSinceSample = 0; return; }
            Vector3 step = v.transform.position - lastFramePosition; step.y = 0;
            pathSinceSample += step.magnitude;
            lastFramePosition = v.transform.position;
            Vector3 f = Flat(v.transform.forward);
            float yaw = Vector3.Angle(steerForward, f);
            if (yaw < .5f) return;
            if (pathSinceSample < .05f && yaw > 2f) spins++;
            else if (pathSinceSample >= .05f) minRadius = Mathf.Min(minRadius, pathSinceSample / (yaw * Mathf.Deg2Rad));
            steerForward = f; pathSinceSample = 0;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.normalized; }

        /// <summary>讓無人機「在飛」並停在指定位置（驗證用：設為飛行狀態、剛體改運動學）。</summary>
        static void HoldDrone(Vector3 position)
        {
            var drone = mission.Drone;
            typeof(MR2FLYDroneController).GetField("flying", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(drone, true);
            var body = drone.GetComponent<Rigidbody>();
            if (body != null) body.isKinematic = true;
            drone.transform.position = position;
        }

        static MR2FLYMilitaryVehicle cannonTank;

        static void PollCannon(Case c, MR2FLYOperationDirector d, float t)
        {
            if (cannonTank == null || !acted) cannonTank = MR2FLYMilitaryVehicle.All.FirstOrDefault(v => v != null && v.IsTracked && v.GetComponent<MR2FLYVehiclePatrol>() is MR2FLYVehiclePatrol p && p.enabled);
            var tank = cannonTank;
            if (tank == null) { Check(false, "找不到有駕駛在巡邏的坦克"); Next(); return; }
            var cannon = tank.GetComponent<MR2FLYTankCannon>();
            HoldDrone(tank.transform.position + tank.transform.forward * 60f + Vector3.up * 15f);   // 乘員看得到的距離與仰角
            if (!acted && t > c.strikeAt)
            {
                acted = true;
                Check(tank.HasCrew, $"巡邏坦克 {tank.name} 車內有駕駛");
                Check(!d.Vehicles.Contains(tank), "巡邏坦克不屬於任務編組");
                tank.Alert(true);
            }
            if (acted && mission.HasResult)
            {
                Check(cannon != null && cannon.ShotsFired > 0, $"主砲開火 {cannon?.ShotsFired} 發、擊落無人機（命中 {mission.DroneHits} 次，機槍點放 {tank.Bursts} 次，模型{(cannon != null && cannon.HasMachineGun ? "有" : "沒有")}機槍）");
                Next();
                return;
            }
            if (acted && cannon != null && cannon.ShotsFired > 0 && t > c.strikeAt + 6)
            {
                Check(true, $"主砲轉向並開火 {cannon.ShotsFired} 發（無人機被擊中 {mission.DroneHits} 次）");
                Check(cannon.HasMachineGun || tank.Bursts == 0, $"機槍：模型{(cannon.HasMachineGun ? "有" : "沒有")}機槍，點放 {tank.Bursts} 次");
                var noMg = MR2FLYMilitaryVehicle.All.Select(v => v != null ? v.GetComponent<MR2FLYTankCannon>() : null).Where(x => x != null && !x.HasMachineGun).Select(x => x.name).ToList();
                Write($"  沒有機槍的坦克：{(noMg.Count > 0 ? string.Join("、", noMg) : "無")}");
                Shot(d, c.op, "cannon", true);
                Next();
                return;
            }
            if (t > c.limit) { Check(false, $"主砲未開火（砲塔 {(cannon != null && cannon.Turret != null ? cannon.Turret.name : "無")}）"); Next(); }
        }

        static void PollCrash(Case c, MR2FLYOperationDirector d, float t)
        {
            if (!acted && t > c.strikeAt)
            {
                acted = true;
                var parked = MR2FLYMilitaryVehicle.All.FirstOrDefault(v => v != null && v.IsEmpty && !v.IsTracked && !d.Vehicles.Contains(v));
                if (parked == null) { Check(false, "場景沒有停放的空軍車"); Next(); return; }
                crashTarget = parked;
                crashParts = parked.GetComponentsInChildren<Transform>().Length;
                Vector3 impact = parked.GetComponent<BoxCollider>().ClosestPoint(parked.transform.position + Vector3.up * 6f);
                Write($"  無人機撞上停放的 {parked.name}");
                mission.ResolveImpact(impact);
            }
            if (acted && mission.HasResult && !mission.Replay.IsPlaying)
            {
                int remaining = crashTarget.GetComponentsInChildren<Transform>().Length;
                Check(crashTarget.IsDestroyed, "非任務車輛被撞也會爆炸摧毀");
                Check(remaining < crashParts, $"零件脫離飛散（車體子物件 {crashParts} → {remaining}）");
                Shot(d, c.op, "crash-wreck", true);
                Next();
            }
            else if (t > c.limit) { Check(false, "撞車流程逾時"); Next(); }
        }

        static MR2FLYMilitaryVehicle crashTarget;
        static int crashParts;

        static void PollReact(Case c, MR2FLYOperationDirector d, float t)
        {
            var brain = d.Brain;
            if (brain == null) return;
            if (c.kind == Kind.ReactHold)
            {
                if (!d.IsHolding) return;
                if (!holdForced) { holdForced = true; started = Time.time - 0f; t = 0; Time.timeScale = 3f; }
            }
            if (!acted && t > c.strikeAt)
            {
                acted = true;
                Vector3 key = d.FocusPoint;
                if (c.kind == Kind.ReactClose) HoldDrone(key + Vector3.up * 25f + Vector3.forward * 10f);
                else if (c.kind == Kind.React) HoldDrone(key + Vector3.up * 60f + Vector3.forward * 170f);
                else HoldDrone(key + Vector3.up * 40f + Vector3.forward * 60f);
                if (d.Vehicles.Count > 0 && d.Vehicles[0] != null && !d.Vehicles[0].IsDestroyed) d.Vehicles[0].Alert(true);
                brain.Alarm("驗證");
                reactAt = t;
            }
            if (acted && c.kind != Kind.React) HoldDrone(mission.Drone.transform.position);   // 讓無人機停在原地（持續被看見）
            if (acted && t > reactAt + 12)
            {
                Check(brain.Decisions >= 1, $"小隊通報後決策：{string.Join(" → ", brain.History.Select(MR2FLYSquadBrain.Label))}");
                Write($"  評分 {brain.LastScores}");
                Write($"  最後通訊「{brain.Comms}」 HUD：{d.StatusText}");
                int riding = d.Members.Count(m => !m.IsDead && m.IsRiding), threatened = d.Members.Count(m => !m.IsDead && m.IsThreatened);
                var v = d.Vehicles.FirstOrDefault(x => x != null);
                Write($"  乘車 {riding} 人、警戒 {threatened} 人；領車 加速={v?.IsSprinting} 棄車={v?.Abandoned} 偏離={v?.Diverted} 停火={v?.HoldFire}");
                Check(Executed(brain.Plan, d), $"方案「{brain.PlanLabel}」已實際執行");
                Shot(d, c.op, "react-" + c.kind.ToString().ToLowerInvariant(), true);
                Next();
            }
            else if (t > c.limit) { Check(false, "小隊沒有做出決策"); Next(); }
        }

        static float reactAt;

        /// <summary>方案是否真的造成可觀察的行為。</summary>
        static bool Executed(SquadPlan plan, MR2FLYOperationDirector d)
        {
            var vehicles = d.Vehicles.Where(v => v != null && !v.IsDestroyed).ToList();
            var foot = d.Members.Where(m => m != null && !m.IsDead && !m.IsRiding).ToList();
            switch (plan)
            {
                case SquadPlan.Dash: return vehicles.Any(v => v.IsSprinting);
                case SquadPlan.ForestRun: return vehicles.Any(v => v.Diverted || v.HoldFire);
                case SquadPlan.Decoy: return foot.Count > 0 && vehicles.Any(v => v.IsSprinting);
                case SquadPlan.StandFight: return vehicles.All(v => !v.IsDriving) || foot.Any(m => m.GetComponent<MR2FLYNpcAwareness>()?.Reaction == NpcReaction.Counterfire);
                case SquadPlan.Scatter: return vehicles.All(v => v.Abandoned || !v.HasCrew) || foot.Any(m => m.IsThreatened);
                case SquadPlan.GrabVehicle: return d.Vehicles.Count > d.Current.vehicles.Length;
                case SquadPlan.ShieldTarget: return d.TargetPerson != null && (d.TargetPerson.HasOrder || d.TargetPerson.IsDead);
                case SquadPlan.Hide: return foot.Any(m => m.IsThreatened);
                case SquadPlan.Press: return true;
                default: return false;
            }
        }

        /// <summary>以臨時攝影機從斜上方拍攝任務焦點。</summary>
        static void Shot(MR2FLYOperationDirector d, int op, string tag, bool wide = false)
        {
            var go = new GameObject("Validation Camera");
            var cam = go.AddComponent<Camera>();
            Vector3 focus = d.Vehicles.Count > 0 && d.Vehicles[0] != null ? d.Vehicles[0].transform.position : d.FocusPoint;
            if (op == 7 && d.Current.flow == OperationFlow.DriveThenSetup) focus = d.FocusPoint;
            Vector3 forward = d.Vehicles.Count > 0 && d.Vehicles[0] != null ? d.Vehicles[0].transform.forward : Vector3.forward;
            float dist = wide ? 26 : 14;
            go.transform.position = focus + forward * dist * .7f + Vector3.Cross(Vector3.up, forward) * dist * .6f + Vector3.up * dist * .45f;
            go.transform.LookAt(focus + Vector3.up * 1.2f);
            cam.fieldOfView = 45;
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"{Shots}/op{op + 1:00}-{tag}.png", tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
        }
    }
}
#endif
