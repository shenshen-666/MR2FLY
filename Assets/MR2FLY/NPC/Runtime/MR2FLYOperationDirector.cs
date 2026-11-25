using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 任務作戰導演：每局從 10 種任務隨機抽 4 種給玩家選；選定後在調度道路上生成敵方車輛與人員，
    /// 依任務流程推進（集合、上車、行駛、下車、架設、觀測），敵方完成任務即通知任務失敗。
    /// </summary>
    public sealed class MR2FLYOperationDirector : MonoBehaviour
    {
        [Header("任務")]
        [Tooltip("全部任務（預設 10 種）；每局隨機抽出下方數量顯示在部署畫面。")]
        [SerializeField] private MR2FLYOperation[] operations = MR2FLYOperationCatalog.Defaults();
        [Tooltip("部署畫面一次顯示的任務數。")]
        [Range(1, 10)] [SerializeField] private int offeredCount = 4;

        [Header("車輛 Prefab")]
        [Tooltip("輕型戰術車（車頂機槍塔）。")]
        [SerializeField] private MR2FLYMilitaryVehicle lightTacticalPrefab;
        [Tooltip("帆布運兵卡車。")]
        [SerializeField] private MR2FLYMilitaryVehicle troopTruckPrefab;
        [Tooltip("平頭迷彩貨卡。")]
        [SerializeField] private MR2FLYMilitaryVehicle cargoTruckPrefab;
        [Tooltip("坦克。")]
        [SerializeField] private MR2FLYMilitaryVehicle tankPrefab;
        [Tooltip("迫擊砲（任務 8 的摧毀目標）。")]
        [SerializeField] private GameObject mortarPrefab;
        [Tooltip("彈藥車後斗堆放的彈藥箱外觀（可留空）。")]
        [SerializeField] private GameObject ammoCratePrefab;

        [Header("卡片圖片")]
        [Tooltip("依車型（輕型戰術車、運兵卡車、貨卡、坦克）的卡片縮圖。")]
        [SerializeField] private Texture2D[] vehicleThumbnails = new Texture2D[4];
        [Tooltip("迫擊砲卡片縮圖。")]
        [SerializeField] private Texture2D mortarThumbnail;

        [Header("編組與節奏")]
        [Tooltip("車隊前後車保持的距離（公尺）。")]
        [Min(8f)] [SerializeField] private float convoySpacing = 22f;
        [Tooltip("集合點與卡車的距離（公尺）。")]
        [Min(5f)] [SerializeField] private float musterDistance = 28f;
        [Tooltip("人物從多遠處步行到上車點（公尺）。")]
        [Min(10f)] [SerializeField] private float pickupWalkDistance = 60f;
        [Tooltip("集合上車最長等待秒數；逾時就帶著已上車的人出發。")]
        [Min(5f)] [SerializeField] private float boardingTimeout = 70f;
        [Tooltip("架設點、觀測點離道路的最遠距離（公尺）。")]
        [Min(5f)] [SerializeField] private float setupSearchRadius = 60f;
        [Tooltip("迫擊砲被摧毀的撞擊距離（公尺）。")]
        [Min(.5f)] [SerializeField] private float mortarKillRadius = 6f;
        [Tooltip("目標徒步抵達目的地多近算完成任務（公尺）。")]
        [Min(2f)] [SerializeField] private float arrivalRadius = 14f;
        [Tooltip("主要目標以外每擊殺一名敵兵的加分（附帶戰果）。")]
        [Min(0)] [SerializeField] private int escortBonus = 10;

        public struct Plan
        {
            public MR2FLYOperation op;
            public Transform[] route;
            public int start, end;
            public Vector3[] Points;
            public Vector3 StartPoint => Points[0];
            public Vector3 EndPoint => Points[Points.Length - 1];
        }

        private MR2FLYBattlefieldMission mission;
        private readonly List<MR2FLYMilitaryVehicle> vehicles = new List<MR2FLYMilitaryVehicle>();
        private readonly List<MR2FLYNpcDutyAgent> members = new List<MR2FLYNpcDutyAgent>();
        private readonly List<MR2FLYNpcDutyAgent> footUnits = new List<MR2FLYNpcDutyAgent>();
        private Plan plan;
        private MR2FLYMilitaryVehicle objectiveVehicle, targetVehicle;
        private GameObject mortar;
        private float holdLeft;
        private MR2FLYSquadBrain brain;
        private float totalMeters;
        private bool started;

        public MR2FLYOperation[] Operations => operations;
        public MR2FLYOperation[] Offered { get; private set; } = new MR2FLYOperation[0];
        public MR2FLYOperation Current => plan.op;
        public Plan CurrentPlan => plan;
        public MR2FLYNpcDutyAgent TargetPerson { get; private set; }
        public MR2FLYNpcAppearance TargetAppearance { get; private set; }
        public IReadOnlyList<MR2FLYNpcDutyAgent> Members => members;
        public IReadOnlyList<MR2FLYMilitaryVehicle> Vehicles => vehicles;
        public int EscortBonus => escortBonus;
        public IReadOnlyList<MR2FLYNpcDutyAgent> FootUnits => footUnits;
        /// <summary>正在架設／觀測倒數。</summary>
        public bool IsHolding { get; private set; }
        public float HoldLeft => holdLeft;
        public MR2FLYSquadBrain Brain => brain;
        /// <summary>HUD 顯示：攔截到的敵方無線電優先，其次是目前階段＋小隊方案。</summary>
        public string StatusText
        {
            get
            {
                if (brain != null && brain.ShowComms && !Completed) return $"截獲通訊「{brain.Comms}」";
                if (brain != null && brain.Plan != SquadPlan.None && !Completed) return $"{Phase}　｜　{brain.PlanLabel}";
                return Phase;
            }
        }
        public bool Completed { get; private set; }
        public string Phase { get; private set; } = "";
        /// <summary>敵方任務進度 0~1（HUD 進度條）。</summary>
        public float Progress { get; private set; }
        /// <summary>敵方完成任務（呼叫一次）。</summary>
        public event Action<string, Vector3> OperationCompleted;

        // ───────────────────────── 抽卡與路線 ─────────────────────────

        private readonly Dictionary<MR2FLYOperation, MR2FLYNpcAppearance> targetLooks = new Dictionary<MR2FLYOperation, MR2FLYNpcAppearance>();

        /// <summary>本局抽出要提供的任務；人物目標任務在此就決定目標外貌（卡片顯示真實照片）。</summary>
        public void Shuffle(MR2FLYBattlefieldMission owner, MR2FLYNpcAppearance[] appearances)
        {
            mission = owner;
            targetLooks.Clear();
            var pool = operations.Where(o => o != null).OrderBy(_ => UnityEngine.Random.value).ToList();
            var offered = new List<MR2FLYOperation>();
            foreach (var op in pool)
            {
                if (offered.Count >= offeredCount) break;
                if (TryPlan(op, out _))
                {
                    offered.Add(op);
                    if (op.HasTargetPerson && appearances != null && appearances.Length > 0)
                        targetLooks[op] = appearances[UnityEngine.Random.Range(0, appearances.Length)];
                }
                else Debug.LogWarning($"[MR2FLY] 任務「{op.title}」找不到調度路線，本局不提供。", this);
            }
            Offered = offered.ToArray();
        }

        /// <summary>驗證工具用：只提供指定的一種任務。</summary>
        public void DebugOffer(MR2FLYOperation op, MR2FLYNpcAppearance look)
        {
            Offered = new[] { op };
            targetLooks.Clear();
            if (op.HasTargetPerson && look != null) targetLooks[op] = look;
        }

        /// <summary>卡片縮圖：人物目標用外貌照片，其餘用車輛或迫擊砲縮圖。</summary>
        public Texture Thumbnail(MR2FLYOperation op)
        {
            targetLooks.TryGetValue(op, out var portrait);
            if (op.objective == OperationObjective.Mortar) return mortarThumbnail;
            if (op.objective == OperationObjective.Person && portrait != null) return portrait.Portrait;
            var spec = op.vehicles.FirstOrDefault(v => v.isObjective);
            if (op.vehicles.Length == 0) return portrait != null ? portrait.Portrait : null;
            if (!op.vehicles.Any(v => v.isObjective)) spec = op.vehicles[0];
            int index = (int)spec.kind;
            return vehicleThumbnails != null && index < vehicleThumbnails.Length ? vehicleThumbnails[index] : null;
        }

        public bool TryPlan(MR2FLYOperation op, out Plan result)
        {
            result = default;
            if (mission == null) mission = GetComponent<MR2FLYBattlefieldMission>();
            var landmarks = mission.MapLandmarks;
            int Nearest(Vector3 p)
            {
                int best = 0; float d = float.MaxValue;
                for (int i = 0; i < landmarks.Length; i++)
                {
                    float x = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(landmarks[i].position.x, landmarks[i].position.z));
                    if (x < d) { d = x; best = i; }
                }
                return best;
            }
            foreach (var group in RouteGroups())
            {
                int k = group.Length / 2;
                for (int half = 0; half < 2; half++)
                {
                    int a = half * k, b = half * k + k - 1;
                    if (Nearest(group[a].position) != op.from || Nearest(group[b].position) != op.to) continue;
                    int start = a + Mathf.RoundToInt(Mathf.Clamp01(op.routeSpan.x) * (k - 1));
                    int end = a + Mathf.RoundToInt(Mathf.Clamp01(op.routeSpan.y <= 0 ? 1 : op.routeSpan.y) * (k - 1));
                    if (end - start < 2) continue;
                    var points = new Vector3[end - start + 1];
                    for (int i = start; i <= end; i++) points[i - start] = group[i].position;
                    result = new Plan { op = op, route = group, start = start, end = end, Points = points };
                    return true;
                }
            }
            return false;
        }

        /// <summary>場景裡四組營地調度路線（每組前半段 A→B、後半段 B→A）。</summary>
        private static IEnumerable<Transform[]> RouteGroups()
        {
            var parents = new HashSet<Transform>();
            foreach (var w in FindObjectsByType<MR2FLYVehicleWaypoint>(FindObjectsSortMode.None))
                if (w.transform.parent != null && w.transform.parent.name.StartsWith("Dispatch")) parents.Add(w.transform.parent);
            foreach (var p in parents.OrderBy(p => p.name))
            {
                var list = new List<Transform>();
                foreach (Transform child in p) if (child.GetComponent<MR2FLYVehicleWaypoint>() != null) list.Add(child);
                if (list.Count >= 6) yield return list.ToArray();
            }
        }

        // ───────────────────────── 部署 ─────────────────────────

        /// <summary>生成任務編組（尚未開始行動）。回傳加入名冊的人員。</summary>
        public bool Deploy(MR2FLYOperation op, out string error)
        {
            error = null;
            if (!TryPlan(op, out plan)) { error = "找不到任務路線"; return false; }
            var armed = Templates(n => n.Duty == NpcDuty.Guard);
            var workers = Templates(n => n.Duty == NpcDuty.Logistics && n.HasCarryProp);
            if (armed.Count == 0) { error = "場景缺少士兵範本"; return false; }
            if (workers.Count == 0) workers = armed;

            targetLooks.TryGetValue(op, out var look);
            TargetAppearance = look;

            // 車輛：沿路線開頭排成車隊；營地交接點常有巡邏坦克停著，出發位置被占用就沿路線往前挪
            int shift = ClearStart(op.vehicles.Length);
            if (shift > 0)
            {
                plan.start += shift;
                plan.Points = plan.Points.Skip(shift).ToArray();
            }
            Vector3 forward = Flat(plan.Points[1] - plan.Points[0]);
            for (int i = 0; i < op.vehicles.Length; i++)
            {
                var spec = op.vehicles[i];
                var prefab = PrefabFor(spec.kind);
                if (prefab == null) { error = "缺少車輛 Prefab：" + spec.kind; return false; }
                Vector3 desired = plan.Points[0] - forward * (i * convoySpacing);
                var filter = new NavMeshQueryFilter { agentTypeID = prefab.GetComponent<NavMeshAgent>().agentTypeID, areaMask = NavMesh.AllAreas };
                if (!NavMesh.SamplePosition(desired, out var hit, 20f, filter) &&
                    !NavMesh.SamplePosition(plan.Points[0], out hit, 30f, filter)) { error = "出發點沒有車輛道路"; return false; }
                var vehicle = Instantiate(prefab, hit.position, Quaternion.LookRotation(forward));
                vehicle.name = $"Operation {op.codename} - {spec.kind} {i + 1}";
                vehicle.GetComponent<NavMeshAgent>().avoidancePriority = 5 + i;   // 任務車輛優先，其他車要讓
                vehicle.Initialize(mission);
                if (spec.ammoBlastRadius > 0) vehicle.SecondaryBlastRadius = spec.ammoBlastRadius;
                if (i > 0) vehicle.Leader = vehicles[i - 1];
                vehicle.LeaderSpacing = convoySpacing * .8f;
                vehicle.Alerted += OnVehicleAlerted;
                vehicles.Add(vehicle);
                if (spec.isObjective) objectiveVehicle = vehicle;
                if (spec.carriesTarget) targetVehicle = vehicle;
                if (spec.ammoBlastRadius > 0 && ammoCratePrefab != null) LoadCrates(vehicle);

                // 乘員：駕駛、機槍手、乘客（流程需要上車的人另外生成）
                bool boardsLater = op.flow == OperationFlow.MusterThenDrive || op.flow == OperationFlow.WalkThenPickup;
                vehicle.Seat(Spawn(armed, vehicle.transform.position, NpcDuty.Guard, "driver"), driver: true);
                if (spec.gunner && spec.kind == OperationVehicleKind.LightTactical) vehicle.Seat(Spawn(armed, vehicle.transform.position, NpcDuty.Guard, "gunner"), gunner: true);
                if (!boardsLater)
                {
                    for (int p = 0; p < spec.passengers; p++) vehicle.Seat(Spawn(armed, vehicle.transform.position, NpcDuty.Guard, "passenger"));
                    if (spec.carriesTarget && TargetAppearance != null) vehicle.Seat(SpawnTarget(vehicle.transform.position));
                }
                if (op.flow == OperationFlow.DriveThenSetup && mortarPrefab != null && mortar == null)
                {
                    mortar = Instantiate(mortarPrefab, vehicle.transform.TransformPoint(new Vector3(0, 1.5f, -1.2f)), vehicle.transform.rotation, vehicle.transform);
                    mortar.name = "Operation Mortar (in truck bed)";
                }
            }

            // 徒步人員
            bool escort = op.flow == OperationFlow.Convoy && op.footSoldiers > 0;   // 步兵徒步跟隨領車
            if (op.flow == OperationFlow.MusterThenDrive || op.flow == OperationFlow.WalkThenPickup || op.flow == OperationFlow.FootMarch || escort)
            {
                Vector3 origin = FootOrigin(op);
                bool porters = op.flow == OperationFlow.FootMarch;
                if (op.targetOnFoot && TargetAppearance != null) footUnits.Add(SpawnTarget(Scatter(origin, 3f)));
                for (int i = 0; i < op.footSoldiers; i++)
                {
                    var npc = Spawn(porters ? workers : armed, Scatter(origin, 5f), porters ? NpcDuty.Logistics : NpcDuty.Guard, porters ? "porter" : "soldier");
                    if (op.timidFootSoldiers) Personality(npc, NpcPersonalityTraits.Timid, "膽小");
                    footUnits.Add(npc);
                }
            }
            if (op.HasTargetPerson && TargetPerson == null) { error = "無法生成指定目標"; return false; }
            totalMeters = 0;
            for (int i = 1; i < plan.Points.Length; i++) totalMeters += Vector3.Distance(plan.Points[i - 1], plan.Points[i]);
            Phase = "待命";
            return true;
        }

        /// <summary>開場有巡邏腳本在開的車：各坐一名駕駛（封閉車廂看不到），被炸毀時一起陣亡、算戰果。</summary>
        public void CrewPatrolVehicles()
        {
            if (mission == null) mission = GetComponent<MR2FLYBattlefieldMission>();
            var armed = Templates(n => n.Duty == NpcDuty.Guard);
            if (armed.Count == 0) return;
            int index = 0;
            foreach (var patrol in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None))
            {
                var vehicle = patrol.GetComponent<MR2FLYMilitaryVehicle>();
                if (!patrol.enabled || vehicle == null || vehicle.HasCrew) continue;
                vehicle.Initialize(mission);
                var template = armed[UnityEngine.Random.Range(0, armed.Count)];
                var go = Instantiate(template.gameObject, vehicle.transform.position, vehicle.transform.rotation);
                go.name = $"Patrol Crew {index++} - {patrol.name}";
                var npc = go.GetComponent<MR2FLYNpcDutyAgent>();
                npc.ConfigureDuty(go.name.ToLowerInvariant().Replace(' ', '-'), NpcDuty.Guard, new Transform[0]);
                npc.ConfigureCamp(-1);
                vehicle.Seat(npc, driver: true);
            }
        }

        /// <summary>從路線第幾點出發，整個車隊的生成位置 12m 內都沒有其他車輛（巡邏車、停放的空車）。</summary>
        private int ClearStart(int count)
        {
            var patrols = MR2FLYMilitaryVehicle.All.Where(v => v != null && !vehicles.Contains(v)).ToList();
            for (int k = 0; k < Mathf.Min(6, plan.Points.Length - 3); k++)
            {
                Vector3 forward = Flat(plan.Points[k + 1] - plan.Points[k]);
                bool clear = true;
                for (int i = 0; i < count && clear; i++)
                {
                    Vector3 spot = plan.Points[k] - forward * (i * convoySpacing);
                    foreach (var tank in patrols)
                        if (Vector2.Distance(new Vector2(tank.transform.position.x, tank.transform.position.z), new Vector2(spot.x, spot.z)) < 12f) { clear = false; break; }
                }
                if (clear) return k;
            }
            return 0;
        }

        private void LoadCrates(MR2FLYMilitaryVehicle truck)
        {
            for (int i = 0; i < 6; i++)
            {
                var crate = Instantiate(ammoCratePrefab, truck.transform);
                crate.name = "Ammo Crate";
                crate.transform.localPosition = new Vector3((i % 2 - .5f) * .9f, 1.5f + (i / 4) * .5f, -.6f + (i / 2 % 2) * 1.1f + (i / 4) * .4f);
                crate.transform.localRotation = Quaternion.Euler(0, UnityEngine.Random.Range(-6f, 6f), 0);
                foreach (var c in crate.GetComponentsInChildren<Collider>()) c.enabled = false;
            }
        }

        private Vector3 FootOrigin(MR2FLYOperation op)
        {
            Vector3 start = plan.Points[0];
            if (op.flow == OperationFlow.FootMarch) return GroundPoint(start, 10f);
            if (op.flow == OperationFlow.Convoy) return GroundPoint(start - Flat(plan.Points[1] - start) * 14f, 10f);   // 車隊後方
            float distance = op.flow == OperationFlow.MusterThenDrive ? musterDistance : pickupWalkDistance;
            // 往出發營地中心的方向（人從營區走出來）
            Vector3 camp = mission.MapLandmarks[op.from].position;
            Vector3 toward = Flat(camp - start);
            if (toward.sqrMagnitude < .01f) toward = -Flat(plan.Points[1] - start);
            for (int i = 0; i < 12; i++)
            {
                Vector3 dir = Quaternion.Euler(0, (i % 2 == 0 ? 1 : -1) * i * 15f, 0) * toward;
                Vector3 p = GroundPoint(start + dir * distance, 6f);
                if (Reachable(p, start)) return p;
            }
            return GroundPoint(start, 12f);
        }

        private List<MR2FLYNpcDutyAgent> templateCache;
        private List<MR2FLYNpcDutyAgent> Templates(Func<MR2FLYNpcDutyAgent, bool> match)
        {
            if (templateCache == null)
                templateCache = FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(n => n.Camp >= 0 && !n.IsDead && n.Animator != null).ToList();
            return templateCache.Where(match).ToList();
        }

        private MR2FLYNpcDutyAgent Spawn(List<MR2FLYNpcDutyAgent> templates, Vector3 near, NpcDuty duty, string role)
        {
            var template = templates[UnityEngine.Random.Range(0, templates.Count)];
            Vector3 position = GroundPoint(near, 6f);
            var go = Instantiate(template.gameObject, position, Quaternion.Euler(0, UnityEngine.Random.Range(0, 360f), 0));
            var npc = go.GetComponent<MR2FLYNpcDutyAgent>();
            string id = $"op-{plan.op.codename.ToLowerInvariant().Replace(' ', '-')}-{role}-{members.Count}";
            go.name = $"Operation {plan.op.codename} - {role} {members.Count}";
            npc.ConfigureDuty(id, duty, new Transform[0]);
            npc.ConfigureCamp(-1);
            members.Add(npc);
            return npc;
        }

        private MR2FLYNpcDutyAgent SpawnTarget(Vector3 near)
        {
            var go = Instantiate(TargetAppearance.Prefab, GroundPoint(near, 6f), Quaternion.Euler(0, UnityEngine.Random.Range(0, 360f), 0));
            var npc = go.GetComponent<MR2FLYNpcDutyAgent>();
            go.name = "Designated Target - " + TargetAppearance.DisplayName;
            npc.ConfigureDeployment("designated-target", new Transform[0]);
            Personality(npc, NpcPersonalityTraits.Timid, "膽小");
            TargetPerson = npc;
            members.Add(npc);
            return npc;
        }

        private static void Personality(MR2FLYNpcDutyAgent npc, NpcPersonalityTraits traits, string label)
        {
            var p = npc.GetComponent<MR2FLYNpcPersonality>() ?? npc.gameObject.AddComponent<MR2FLYNpcPersonality>();
            p.Configure(traits, label);
        }

        private MR2FLYMilitaryVehicle PrefabFor(OperationVehicleKind kind)
        {
            switch (kind)
            {
                case OperationVehicleKind.LightTactical: return lightTacticalPrefab;
                case OperationVehicleKind.TroopTruck: return troopTruckPrefab;
                case OperationVehicleKind.CargoTruck: return cargoTruckPrefab;
                default: return tankPrefab;
            }
        }

        // ───────────────────────── 流程 ─────────────────────────

        /// <summary>無人機起飛時開始行動。</summary>
        public void Begin()
        {
            if (started) return;
            started = true;
            brain = (TryGetComponent<MR2FLYSquadBrain>(out var existing) ? existing : gameObject.AddComponent<MR2FLYSquadBrain>());
            brain.Begin(this, mission);
            switch (plan.op.flow)
            {
                case OperationFlow.Convoy: StartCoroutine(ConvoyFlow()); break;
                case OperationFlow.MusterThenDrive: StartCoroutine(MusterFlow()); break;
                case OperationFlow.WalkThenPickup: StartCoroutine(PickupFlow()); break;
                case OperationFlow.DriveThenSetup: StartCoroutine(SetupFlow()); break;
                case OperationFlow.FootMarch: StartCoroutine(MarchFlow()); break;
                case OperationFlow.DriveThenObserve: StartCoroutine(ObserveFlow()); break;
            }
            StartCoroutine(StragglerWatch());
            StartCoroutine(KeepRouteClear());
        }

        /// <summary>
        /// 巡邏坦克知道這次任務路線重要：任務車輛接近時（自己在任務車前方 70m 內），
        /// 開到遠離任務路線的路邊停下讓道，等任務車都過去再回到巡邏路線。
        /// </summary>
        private IEnumerator KeepRouteClear()
        {
            var wait = new WaitForSeconds(.5f);
            var clearSince = new Dictionary<MR2FLYVehiclePatrol, float>();
            while (!Completed)
            {
                yield return wait;
                if (mission == null || !mission.IsActive) continue;
                var bridges = FindObjectsByType<MR2FLYBridgeTraffic>(FindObjectsSortMode.None);
                foreach (var patrol in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None))
                {
                    if (!patrol.enabled || patrol.IsIntercepting) continue;
                    // 已經在單線橋上（握有通行權）：先過完橋，停在橋上讓道會把橋堵死
                    if (!patrol.IsYielding && bridges.Any(b => b.Occupant == patrol)) continue;
                    bool threat = false;
                    foreach (var v in vehicles)
                    {
                        if (v == null || v.IsDestroyed || v.Abandoned || !v.IsDriving) continue;
                        Vector3 to = patrol.transform.position - v.transform.position; to.y = 0;
                        if (to.magnitude < 70f && Vector3.Dot(v.transform.forward, to) > -8f) { threat = true; break; }
                    }
                    if (threat)
                    {
                        clearSince.Remove(patrol);
                        if (!patrol.IsYielding) patrol.PullOver(RoadsideSpot(patrol));
                    }
                    else if (patrol.IsYielding)
                    {
                        if (!clearSince.ContainsKey(patrol)) clearSince[patrol] = Time.time;
                        else if (Time.time - clearSince[patrol] > 3f) { patrol.ResumePatrol(); clearSince.Remove(patrol); }
                    }
                }
            }
            foreach (var patrol in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None)) patrol.ResumePatrol();
        }

        /// <summary>坦克兩側找一個離任務路線最遠（至少 12m）、車輛導航可到的路邊位置；找不到就原地。</summary>
        private Vector3 RoadsideSpot(MR2FLYVehiclePatrol patrol)
        {
            var agent = patrol.GetComponent<NavMeshAgent>();
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = NavMesh.AllAreas };
            Vector3 best = patrol.transform.position; float bestClearance = RouteClearance(best);
            Vector3 right = Vector3.Cross(Vector3.up, Flat(patrol.transform.forward));
            foreach (float side in new[] { 1f, -1f })
                foreach (float reach in new[] { 12f, 18f, 25f })
                    foreach (float along in new[] { 0f, 10f, -10f })
                    {
                        Vector3 p = patrol.transform.position + right * side * reach + patrol.transform.forward * along;
                        if (!NavMesh.SamplePosition(p, out var hit, 5f, filter)) continue;
                        if (MR2FLYTreeCover.Count(hit.position, 8f) > 0) continue;   // 讓道停車處不能有樹（坦克會開進樹裡）
                        float clearance = RouteClearance(hit.position);
                        if (clearance > bestClearance + 2f) { bestClearance = clearance; best = hit.position; }
                    }
            return best;
        }

        /// <summary>點到任務路線折線的水平距離。</summary>
        private float RouteClearance(Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 1; i < plan.Points.Length; i++)
            {
                Vector3 a = plan.Points[i - 1], b = plan.Points[i];
                Vector2 ap = new Vector2(p.x - a.x, p.z - a.z), ab = new Vector2(b.x - a.x, b.z - a.z);
                float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, .01f));
                best = Mathf.Min(best, (ap - ab * t).magnitude);
            }
            return best;
        }

        private void DriveAll(Action<MR2FLYMilitaryVehicle> onArrive)
        {
            for (int i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                v.Drive(plan.route, plan.start, plan.end, () => onArrive(v));
            }
        }

        public MR2FLYMilitaryVehicle KeyVehicle => targetVehicle != null ? targetVehicle : objectiveVehicle != null ? objectiveVehicle : vehicles.FirstOrDefault();

        private IEnumerator ConvoyFlow()
        {
            Phase = "車隊行駛中";
            DriveAll(v => { if (v == KeyVehicle && TargetStillAboard(v)) Complete(v.transform.position); });
            if (footUnits.Count > 0) yield return InfantryEscort(vehicles[0]);
        }

        [Header("徒步護衛")]
        [Tooltip("步兵徒步跟隨時，車輛的限速（公里／小時）；步兵約以 2.6 m/s 跟上。")]
        [Min(3f)] [SerializeField] private float escortSpeedKph = 8f;
        [Tooltip("步兵落後自己位置超過此距離（公尺），車輛停下等候。")]
        [Min(5f)] [SerializeField] private float escortWaitDistance = 20f;
        [Tooltip("步兵在車後方的起始距離（公尺）；之後每兩人一排、排距 3.5 公尺。")]
        [Min(4f)] [SerializeField] private float escortTrail = 9f;

        /// <summary>
        /// 步兵班徒步跟在車後兩側（車身擋住正面）：車輛降到步行速度，有人落後就停車等；
        /// 遇襲時由小隊決策接手（士兵個人警覺會反擊或找掩護），警戒解除後再回到隊形。
        /// </summary>
        private IEnumerator InfantryEscort(MR2FLYMilitaryVehicle lead)
        {
            Phase = "坦克與步兵移防中";
            lead.SpeedCapKph = escortSpeedKph;
            bool waiting = false;
            var wait = new WaitForSeconds(.6f);
            while (!Completed && lead != null && !lead.IsDestroyed)
            {
                // 遇襲時交給小隊決策（停車反擊、衝刺等），這裡不搶著停車或開車
                if (brain != null && brain.Plan != SquadPlan.None) { waiting = false; yield return wait; continue; }
                Vector3 back = -Flat(lead.transform.forward), right = Vector3.Cross(Vector3.up, -back);
                int slot = 0; float worst = 0;
                foreach (var npc in footUnits)
                {
                    if (npc == null || npc.IsDead || npc.IsRiding) continue;
                    var sense = npc.GetComponent<MR2FLYNpcAwareness>();
                    if (npc.IsThreatened || sense != null && sense.Suppressed) { slot++; continue; }
                    Vector3 follow = lead.transform.position + back * (escortTrail + slot / 2 * 3.5f) + right * (slot % 2 == 0 ? 2.4f : -2.4f);
                    slot++;
                    float gap = Vector3.Distance(npc.transform.position, follow);
                    worst = Mathf.Max(worst, gap);
                    if (!npc.HasOrder || gap > 2f) npc.OrderMoveTo(GroundPoint(follow, 3f), gap > 8f ? 3.2f : 2.4f, "Aim");
                }
                bool sprinting = lead.IsSprinting;          // 小隊決策要坦克衝刺時不等人
                if (!waiting && !sprinting && worst > escortWaitDistance) { waiting = true; lead.Halt(); }
                else if (waiting && (sprinting || worst < escortWaitDistance * .5f)) { waiting = false; lead.Resume(); }
                yield return wait;
            }
        }

        private bool TargetStillAboard(MR2FLYMilitaryVehicle v)
        {
            if (v.IsDestroyed) return false;
            if (plan.op.objective == OperationObjective.Vehicle) return true;
            if (plan.op.objective == OperationObjective.Mortar) return true;
            return TargetPerson != null && !TargetPerson.IsDead && TargetPerson.RidingVehicle == v;
        }

        private IEnumerator MusterFlow()
        {
            var truck = vehicles[0];
            Phase = "集合簡報";
            foreach (var npc in footUnits) npc.OrderHold("Idle");
            yield return new WaitForSeconds(8f);
            Phase = "集合上車";
            foreach (var npc in footUnits)
            {
                if (npc == null || npc.IsDead) continue;
                truck.Board(npc);
                yield return new WaitForSeconds(.6f);
            }
            float deadline = Time.time + boardingTimeout;
            while (!truck.BoardingComplete && Time.time < deadline && !truck.IsAlerted) yield return null;
            if (truck.IsDestroyed) yield break;
            if (TargetPerson != null && !TargetPerson.IsRiding) targetVehicle = null; else targetVehicle = truck;
            Phase = "車隊行駛中";
            DriveAll(v => { if (TargetPerson != null && TargetPerson.RidingVehicle == v) Complete(v.transform.position); });
        }

        private IEnumerator PickupFlow()
        {
            var car = vehicles[0];
            Phase = "步行前往上車點";
            yield return new WaitForSeconds(1.5f);
            foreach (var npc in footUnits)
            {
                if (npc == null || npc.IsDead) continue;
                car.Board(npc);
                yield return new WaitForSeconds(.8f);
            }
            float deadline = Time.time + boardingTimeout * 2f;
            while (Time.time < deadline && !car.IsDestroyed)
            {
                bool targetAboard = TargetPerson == null || TargetPerson.IsDead || TargetPerson.IsRiding;
                if (targetAboard && (car.BoardingComplete || car.IsAlerted)) break;
                Phase = TargetPerson != null && !TargetPerson.IsRiding ? "步行前往上車點" : "上車中";
                yield return null;
            }
            if (car.IsDestroyed) yield break;
            targetVehicle = TargetPerson != null && TargetPerson.RidingVehicle == car ? car : null;
            Phase = "座車行駛中";
            DriveAll(v => { if (v == car && TargetStillAboard(v)) Complete(v.transform.position); });
        }

        private IEnumerator SetupFlow()
        {
            var truck = vehicles[0];
            Phase = "前往射擊陣地";
            bool arrived = false;
            truck.Drive(plan.route, plan.start, plan.end, () => arrived = true);
            while (!arrived) { if (truck.IsDestroyed || truck.Abandoned) yield break; yield return null; }
            Phase = "下車";
            truck.DismountAll(false, keepCrew: true);
            yield return new WaitForSeconds(3.5f);
            Vector3 site = FindSite(truck.transform.position, false);
            if (mortar != null)
            {
                mortar.transform.SetParent(null, true);
                mortar.transform.SetPositionAndRotation(site, Quaternion.LookRotation(Flat(mission.MapLandmarks[plan.op.to].position - site)));
                mortar.name = "Operation Mortar";
            }
            var crew = members.Where(m => m != null && !m.IsDead && !m.IsRiding).ToList();
            for (int i = 0; i < crew.Count; i++)
                crew[i].OrderMoveTo(GroundPoint(site + Quaternion.Euler(0, i * 110f, 0) * Vector3.forward * 1.6f, 2f), 2.8f, i == 0 ? "Work" : "Crouch");
            yield return HoldCountdown(site, crew, "架設迫擊砲");
            if (Completed) yield break;
            MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.MachineGun, site, 1f, 400f);
        }

        private IEnumerator ObserveFlow()
        {
            var car = vehicles[0];
            Phase = "前往下車點";
            bool arrived = false;
            car.Drive(plan.route, plan.start, plan.end, () => arrived = true);
            while (!arrived) { if (car.IsDestroyed || car.Abandoned) yield break; yield return null; }
            Phase = "下車登上高地";
            car.DismountAll(false, keepCrew: true);
            yield return new WaitForSeconds(3f);
            Vector3 post = FindSite(car.transform.position, true);
            var team = members.Where(m => m != null && !m.IsDead && !m.IsRiding).ToList();
            for (int i = 0; i < team.Count; i++)
                team[i].OrderMoveTo(GroundPoint(post + Quaternion.Euler(0, i * 120f, 0) * Vector3.forward * 2f, 2f), 2.2f, team[i] == TargetPerson ? "Crouch" : "Aim");
            yield return HoldCountdown(post, team, "建立觀測哨");
        }

        /// <summary>到點後倒數；有人到位且未受驚時才計時。</summary>
        private IEnumerator HoldCountdown(Vector3 site, List<MR2FLYNpcDutyAgent> crew, string label)
        {
            holdLeft = plan.op.holdSeconds;
            Phase = label + "（就位中）";
            IsHolding = true;
            while (holdLeft > 0)
            {
                bool working = crew.Any(n => n != null && !n.IsDead && !n.IsThreatened && n.OrderArrived && Vector3.Distance(n.transform.position, site) < 6f);
                if (plan.op.objective == OperationObjective.Person && (TargetPerson == null || TargetPerson.IsDead)) yield break;
                if (mortar == null && plan.op.objective == OperationObjective.Mortar) yield break;
                if (working) holdLeft -= Time.deltaTime;
                bool hiding = crew.Any(n => n != null && !n.IsDead && n.IsThreatened);
                Phase = working ? $"{label}　{Mathf.CeilToInt(holdLeft)} 秒" : label + (hiding ? "（暫停：人員躲避中）" : "（就位中）");
                Progress = 1 - holdLeft / Mathf.Max(1, plan.op.holdSeconds);
                yield return null;
            }
            IsHolding = false;
            Complete(site);
        }

        private IEnumerator MarchFlow()
        {
            Phase = "徒步運補中";
            var leader = TargetPerson != null ? TargetPerson : footUnits.FirstOrDefault();
            foreach (var npc in footUnits) if (npc != leader) npc.SetCarrying(true);
            int index = 1;
            while (!Completed)
            {
                if (leader == null || leader.IsDead) yield break;
                if (!leader.IsThreatened && (!leader.HasOrder || leader.OrderArrived))
                {
                    if (index >= plan.Points.Length) { Complete(leader.transform.position); yield break; }
                    leader.OrderMoveTo(GroundPoint(plan.Points[index++], 8f), 1.5f);
                }
                int slot = 0;
                foreach (var npc in footUnits)
                {
                    if (npc == leader || npc == null || npc.IsDead || npc.IsThreatened) continue;
                    Vector3 back = -leader.transform.forward;
                    Vector3 follow = leader.transform.position + back * (2.2f + slot * 1.8f) + leader.transform.right * (slot % 2 == 0 ? .6f : -.6f);
                    slot++;
                    if (!npc.HasOrder || Vector3.Distance(npc.transform.position, follow) > 2.5f) npc.OrderMoveTo(GroundPoint(follow, 3f), 1.75f, "Idle");
                }
                yield return new WaitForSeconds(.8f);
            }
        }

        /// <summary>棄車或四散後：警戒解除的人重新徒步前往目的地；目標走到即完成任務。</summary>
        private IEnumerator StragglerWatch()
        {
            var wait = new WaitForSeconds(1f);
            Vector3 destination = plan.EndPoint;
            while (!Completed)
            {
                yield return wait;
                if (mission == null || !mission.IsActive) continue;
                UpdateProgress();
                if (TargetPerson == null || TargetPerson.IsDead || TargetPerson.IsRiding) continue;
                bool stranded = targetVehicle != null && (targetVehicle.IsDestroyed || targetVehicle.Abandoned);
                if (!stranded) continue;
                if (Vector3.Distance(TargetPerson.transform.position, destination) < arrivalRadius) { Complete(TargetPerson.transform.position); yield break; }
                if (!TargetPerson.IsThreatened && (!TargetPerson.HasOrder || TargetPerson.OrderArrived))
                {
                    Phase = "目標徒步前往目的地";
                    TargetPerson.OrderMoveTo(GroundPoint(destination, 10f), 2.4f);
                }
            }
        }

        private void UpdateProgress()
        {
            var key = KeyVehicle;
            if (key != null && key.Diverted && !key.IsDestroyed) Phase = "偏離路線隱蔽中";
            else if (key != null && key.IsDriving && totalMeters > 1f)
            {
                Progress = Mathf.Clamp01(1 - key.RemainingMeters / totalMeters);
                string moving = key.IsSprinting ? "加速逃離中" : plan.op.flow == OperationFlow.Convoy ? "車隊行駛中" : "行駛中";
                Phase = $"{moving}　剩餘 {Mathf.RoundToInt(key.RemainingMeters)} m";
            }
            else if (key != null && key.Abandoned && !Phase.StartsWith("目標")) Phase = "棄車四散";
        }

        private void OnVehicleAlerted(MR2FLYMilitaryVehicle source)
        {
            // 無線電：通報小隊（開會決定方案），同一任務的其他車輛稍後也進入警戒
            if (brain != null) brain.Alarm(source.DisplayName);
            StartCoroutine(RadioAlert(source));
        }

        /// <summary>小隊搶來的空車：等駕駛上車後接上任務路線開往目的地；目標在車上抵達即完成任務。</summary>
        public void AdoptVehicle(MR2FLYMilitaryVehicle vehicle)
        {
            if (vehicle == null || vehicles.Contains(vehicle)) return;
            vehicle.Initialize(mission);
            vehicle.Alerted += OnVehicleAlerted;
            vehicles.Add(vehicle);
            StartCoroutine(GrabbedDrive(vehicle));
        }

        private IEnumerator GrabbedDrive(MR2FLYMilitaryVehicle vehicle)
        {
            float deadline = Time.time + 25f;
            while (Time.time < deadline && !vehicle.IsDestroyed && !(vehicle.BoardingComplete && vehicle.HasCrew)) yield return null;
            if (vehicle.IsDestroyed || !vehicle.HasCrew) yield break;
            if (TargetPerson != null && !TargetPerson.IsDead && TargetPerson.RidingVehicle == vehicle) targetVehicle = vehicle;
            int index = plan.start; float best = float.MaxValue;
            for (int i = plan.start; i <= plan.end; i++)
            {
                float d = Vector3.Distance(plan.route[i].position, vehicle.transform.position);
                if (d < best) { best = d; index = i; }
            }
            Phase = "搶車撤離";
            vehicle.Sprint(true);
            vehicle.Drive(plan.route, index, plan.end, () => { if (vehicle == KeyVehicle && TargetStillAboard(vehicle)) Complete(vehicle.transform.position); });
        }

        private IEnumerator RadioAlert(MR2FLYMilitaryVehicle source)
        {
            yield return new WaitForSeconds(1.5f);
            foreach (var v in vehicles) if (v != source) v.Alert(false);
        }

        private void Complete(Vector3 at)
        {
            if (Completed || mission == null || !mission.IsActive) return;
            Completed = true;
            Progress = 1;
            Phase = "敵方完成任務";
            OperationCompleted?.Invoke(plan.op.failureText, at);
        }

        // ───────────────────────── 撞擊判定 ─────────────────────────

        /// <summary>這次撞擊會摧毀的載具：場上所有車輛（任務車、巡邏坦克、停放的空車），無人機直接撞上車體一定炸毀。</summary>
        public List<MR2FLYMilitaryVehicle> VehiclesDestroyedBy(Vector3 impact)
        {
            var destroyed = MR2FLYMilitaryVehicle.All.Where(v => v != null && v.WouldBeDestroyed(impact)).ToList();
            // 彈藥殉爆波及附近車輛
            foreach (var v in destroyed.ToArray())
                if (v.SecondaryBlastRadius > 0)
                    foreach (var other in MR2FLYMilitaryVehicle.All)
                        if (other != null && !destroyed.Contains(other) && Vector3.Distance(other.transform.position, v.transform.position) < v.SecondaryBlastRadius * .5f) destroyed.Add(other);
            return destroyed;
        }

        public bool MortarDestroyedBy(Vector3 impact, List<MR2FLYMilitaryVehicle> destroyed)
        {
            if (mortar == null) return false;
            var carrier = mortar.GetComponentInParent<MR2FLYMilitaryVehicle>();
            if (carrier != null && destroyed.Contains(carrier)) return true;
            return Vector3.Distance(mortar.transform.position, impact) <= mortarKillRadius;
        }

        public bool ObjectiveMet(Vector3 impact, ICollection<MR2FLYNpcDutyAgent> killed, List<MR2FLYMilitaryVehicle> destroyed)
        {
            switch (plan.op.objective)
            {
                case OperationObjective.Person: return TargetPerson != null && killed.Contains(TargetPerson);
                case OperationObjective.Vehicle: return objectiveVehicle != null && destroyed.Contains(objectiveVehicle);
                default: return MortarDestroyedBy(impact, destroyed);
            }
        }

        public void DestroyMortar(Vector3 blast)
        {
            if (mortar == null) return;
            mortar.transform.SetParent(null, true);
            var body = mortar.AddComponent<Rigidbody>();
            mortar.AddComponent<BoxCollider>();
            body.AddForce((Vector3.up * 6f + (mortar.transform.position - blast).normalized * 4f), ForceMode.VelocityChange);
            body.AddTorque(UnityEngine.Random.insideUnitSphere * 8f, ForceMode.VelocityChange);
            mortar = null;
        }

        public bool IsMember(MR2FLYNpcDutyAgent npc) => members.Contains(npc);

        /// <summary>HUD 用的焦點位置（目標人物、目標車輛或迫擊砲）。</summary>
        public Vector3 FocusPoint
        {
            get
            {
                if (plan.op == null) return Vector3.zero;
                if (plan.op.objective == OperationObjective.Person && TargetPerson != null) return TargetPerson.transform.position;
                if (plan.op.objective == OperationObjective.Vehicle && objectiveVehicle != null) return objectiveVehicle.transform.position;
                if (mortar != null) return mortar.transform.position;
                return KeyVehicle != null ? KeyVehicle.transform.position : plan.StartPoint;
            }
        }

        // ───────────────────────── 地點工具 ─────────────────────────

        private Vector3 FindSite(Vector3 near, bool highGround)
        {
            var terrain = mission.BattlefieldTerrain;
            Vector3 best = near; float bestScore = float.MinValue;
            for (int i = 0; i < 40; i++)
            {
                Vector2 o = UnityEngine.Random.insideUnitCircle * setupSearchRadius;
                Vector3 p = near + new Vector3(o.x, 0, o.y);
                p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
                if (!NavMesh.SamplePosition(p, out var hit, 2f, new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas })) continue;
                if (!Reachable(near, hit.position)) continue;
                float d = Vector3.Distance(hit.position, near);
                if (d < 10f) continue;
                float score = highGround ? hit.position.y - d * .02f : -Mathf.Abs(d - 18f);
                if (score > bestScore) { bestScore = score; best = hit.position; }
            }
            return best;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        private static Vector3 Scatter(Vector3 center, float radius)
        {
            Vector2 o = UnityEngine.Random.insideUnitCircle * radius;
            return center + new Vector3(o.x, 0, o.y);
        }

        private static Vector3 GroundPoint(Vector3 near, float radius)
        {
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            if (NavMesh.SamplePosition(near, out var hit, radius, filter)) return hit.position;
            if (NavMesh.SamplePosition(near, out hit, radius * 4f, filter)) return hit.position;
            return near;
        }

        private static bool Reachable(Vector3 a, Vector3 b)
        {
            var path = new NavMeshPath();
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            return NavMesh.SamplePosition(a, out var ha, 3f, filter) && NavMesh.SamplePosition(b, out var hb, 3f, filter) &&
                   NavMesh.CalculatePath(ha.position, hb.position, filter, path) && path.status == NavMeshPathStatus.PathComplete;
        }
    }
}
