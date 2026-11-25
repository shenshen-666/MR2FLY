using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>小隊遇襲時可選的整體方案。</summary>
    public enum SquadPlan { None, Press, Dash, ForestRun, Decoy, StandFight, Scatter, GrabVehicle, ShieldTarget, Hide }

    /// <summary>
    /// 任務編組的小隊決策：任何一人（或任何一台車）發現無人機就用無線電通報，
    /// 帶隊者依當下情勢替每個方案評分（無人機多近、離目的地多遠、附近有沒有森林或空車、
    /// 有多少武裝、要保護的目標在不在、成員個性），選分數最高的方案並分派角色：
    /// 有人護送目標先走、有人留下開火引開、整隊加速衝刺、駛離路線鑽進森林、搶附近空車撤離……
    /// 情勢改變時每隔幾秒重新評估；無人機消失一段時間後收隊回原路線。
    /// </summary>
    public sealed class MR2FLYSquadBrain : MonoBehaviour
    {
        [Tooltip("發現到下達決策的無線電通報時間（秒）。")]
        [Min(0f)] [SerializeField] private float radioDelay = 1.5f;
        [Tooltip("重新評估方案的間隔（秒）。")]
        [Min(.5f)] [SerializeField] private float reviewInterval = 3f;
        [Tooltip("新方案要比目前方案高出多少分才會改變（避免反覆切換）。")]
        [Range(0f, 1f)] [SerializeField] private float switchMargin = .15f;
        [Tooltip("每次評分加上的隨機變化幅度（同樣情境不一定做同樣決定）。")]
        [Range(0f, .5f)] [SerializeField] private float noise = .12f;
        [Tooltip("無人機失去蹤影多久（秒）後收隊、回到原路線。")]
        [Min(3f)] [SerializeField] private float allClearSeconds = 22f;
        [Tooltip("找森林掩蔽的最遠距離（公尺）。")]
        [Min(20f)] [SerializeField] private float forestSearchRadius = 160f;
        [Tooltip("一處至少要有幾棵樹（半徑 12m 內）才算能藏車的森林。")]
        [Min(2)] [SerializeField] private int forestDensity = 6;
        [Tooltip("搶空車的最遠距離（公尺）。")]
        [Min(10f)] [SerializeField] private float grabRadius = 80f;
        [Tooltip("通訊內容在 HUD 上顯示的秒數。")]
        [Min(1f)] [SerializeField] private float commsSeconds = 6f;

        private MR2FLYOperationDirector director;
        private MR2FLYBattlefieldMission mission;
        private bool engaged;
        private float decideAt = -1, nextReview, lastContact = -100f, commsUntil;
        private readonly Dictionary<SquadPlan, float> bias = new Dictionary<SquadPlan, float>();
        private Vector3 coverPoint;
        private MR2FLYMilitaryVehicle grabbed;
        private static List<Vector3> trees;

        public SquadPlan Plan { get; private set; }
        public string PlanLabel => Label(Plan);
        /// <summary>最近一則攔截到的敵方無線電（HUD 顯示）。</summary>
        public string Comms { get; private set; } = "";
        public bool ShowComms => Time.time < commsUntil;
        public int Decisions { get; private set; }
        /// <summary>驗證用：最後一次各方案的評分。</summary>
        public string LastScores { get; private set; } = "";
        public readonly List<SquadPlan> History = new List<SquadPlan>();

        public void Begin(MR2FLYOperationDirector owner, MR2FLYBattlefieldMission battle)
        {
            director = owner; mission = battle;
            engaged = false; decideAt = -1; Plan = SquadPlan.None; Decisions = 0; History.Clear(); grabbed = null;
            bias.Clear();
            foreach (SquadPlan p in System.Enum.GetValues(typeof(SquadPlan))) bias[p] = Random.Range(-noise, noise);   // 這支小隊的作風
            if (trees == null) CacheTrees();
        }

        /// <summary>某台車或某人發現無人機（無線電通報）。</summary>
        public void Alarm(string who)
        {
            lastContact = Time.time;
            if (engaged || decideAt >= 0) return;
            decideAt = Time.time + radioDelay;
            Say($"{who}：發現無人機！");
        }

        private void Say(string line) { Comms = line; commsUntil = Time.time + commsSeconds; }

        private void Update()
        {
            if (director == null || mission == null || !mission.IsActive || director.Completed) return;
            bool contact = Contact();
            if (contact) lastContact = Time.time;
            if (!engaged && decideAt < 0 && contact) Alarm(SpotterName());
            if (!engaged && decideAt >= 0 && Time.time >= decideAt) { engaged = true; nextReview = 0; }
            if (!engaged) return;
            if (Time.time - lastContact > allClearSeconds) { StandDown(); return; }
            if (Time.time < nextReview) return;
            nextReview = Time.time + reviewInterval;
            Review();
        }

        // ───────────────────────── 情勢 ─────────────────────────

        private IEnumerable<MR2FLYNpcDutyAgent> Alive => director.Members.Where(m => m != null && !m.IsDead);

        private bool Contact()
        {
            foreach (var v in director.Vehicles) if (v != null && !v.IsDestroyed && Time.time - v.LastContact < 1f) return true;
            foreach (var m in Alive)
            {
                if (m.IsRiding) continue;
                var a = m.GetComponent<MR2FLYNpcAwareness>();
                if (a != null && (a.HasVisualContact || a.Reaction != NpcReaction.Duty && a.Confidence > .4f)) return true;
            }
            return false;
        }

        private string SpotterName()
        {
            foreach (var v in director.Vehicles) if (v != null && Time.time - v.LastContact < 1f) return v.DisplayName;
            return "地面人員";
        }

        private struct Situation
        {
            public Vector3 key, drone;
            public float distance, near, eta, forestDistance, grabDistance, bravery, remaining;
            public bool mounted, holding, target, keyIsTank, softSkin, ammo;
            public int armed, escorts, passengers;
            public MR2FLYMilitaryVehicle keyVehicle, empty;
        }

        private Situation Assess()
        {
            var s = new Situation();
            var key = director.KeyVehicle;
            var person = director.TargetPerson;
            s.target = person != null && !person.IsDead;
            s.keyVehicle = key != null && !key.IsDestroyed && !key.Abandoned ? key : null;
            s.mounted = s.keyVehicle != null && (s.keyVehicle.IsDriving || s.keyVehicle.Diverted) && (!s.target || person.RidingVehicle == s.keyVehicle);
            s.holding = director.IsHolding;
            s.key = s.mounted ? s.keyVehicle.transform.position : s.target ? person.transform.position :
                    Alive.Select(m => m.transform.position).DefaultIfEmpty(director.CurrentPlan.StartPoint).First();
            s.drone = mission.Drone.transform.position;
            s.distance = Vector3.Distance(s.key, s.drone);
            s.near = 1f - Mathf.Clamp01((s.distance - 30f) / 150f);
            if (s.mounted)
            {
                s.remaining = s.keyVehicle.RemainingMeters;
                s.eta = s.remaining / Mathf.Max(1f, s.keyVehicle.CruiseSpeed * 1.5f);
                s.keyIsTank = s.keyVehicle.IsTracked;
                s.softSkin = !s.keyIsTank;
                s.ammo = s.keyVehicle.SecondaryBlastRadius > 0;
                s.passengers = s.keyVehicle.CrewCount - 1;
            }
            else
            {
                s.remaining = Vector3.Distance(s.key, director.CurrentPlan.EndPoint);
                s.eta = s.remaining / 2.4f;
            }
            s.escorts = director.Vehicles.Count(v => v != null && v != s.keyVehicle && !v.IsDestroyed && v.HasCrew);
            s.armed = Alive.Count(m => m.IsArmed && m != person) + director.Vehicles.Count(v => v != null && !v.IsDestroyed && v.HasGunner);
            var traits = Alive.Select(m => m.GetComponent<MR2FLYNpcAwareness>()).Where(a => a != null).Select(a => a.Personality.bravery).ToList();
            s.bravery = traits.Count > 0 ? traits.Average() : .5f;
            s.forestDistance = FindForest(s.key, s.mounted, out coverPoint) ? Vector3.Distance(s.key, coverPoint) : float.PositiveInfinity;
            s.grabDistance = float.PositiveInfinity;
            if (!s.mounted)
                foreach (var v in MR2FLYMilitaryVehicle.All)
                {
                    if (v == null || !v.IsEmpty || director.Vehicles.Contains(v)) continue;
                    float d = Vector3.Distance(v.transform.position, s.key);
                    if (d < grabRadius && d < s.grabDistance) { s.grabDistance = d; s.empty = v; }
                }
            return s;
        }

        // ───────────────────────── 評分 ─────────────────────────

        private void Review()
        {
            var s = Assess();
            var scores = new Dictionary<SquadPlan, float>();
            float forestNear = float.IsInfinity(s.forestDistance) ? 0 : Mathf.Clamp01(1f - s.forestDistance / forestSearchRadius);
            if (s.mounted)
            {
                // 快到了就衝；無人機已經貼近時衝刺也來不及
                scores[SquadPlan.Dash] = .4f + .45f * Mathf.Clamp01(1f - s.eta / 45f) + .15f * (1f - s.near);
                // 路還很長、附近有森林：離開道路躲進樹林，等無人機走了再回來
                scores[SquadPlan.ForestRun] = forestNear > 0 ? (.2f + .5f * forestNear + .25f * Mathf.Clamp01(s.eta / 60f - .3f)) * (s.keyIsTank ? .4f : 1f) : 0;
                // 有護衛車或車上兵多：留人斷後引開，目標座車先走
                scores[SquadPlan.Decoy] = s.target && (s.escorts > 0 || s.passengers >= 3) ? .3f + .25f * Mathf.Clamp01(s.armed / 4f) + .25f * s.bravery : 0;
                // 坦克或有機槍：停車反擊；要保護目標時比較不會選
                scores[SquadPlan.StandFight] = s.armed > 0 ? .15f + (s.keyIsTank ? .4f : .2f) + .35f * s.bravery * (1f - .5f * s.near) - (s.target ? .25f : 0) : 0;
                // 無人機已經壓到頭上、坐的是軟皮車（或彈藥車）：棄車四散
                scores[SquadPlan.Scatter] = .05f + .8f * s.near * s.near * (s.softSkin ? 1f : .3f) + (s.ammo ? .25f * s.near : 0) + .2f * (1f - s.bravery) * s.near;
            }
            else if (s.holding)
            {
                // 架設／觀測快完成了就硬撐做完
                scores[SquadPlan.Press] = .2f + .65f * Mathf.Clamp01(1f - director.HoldLeft / 25f);
                scores[SquadPlan.Hide] = .35f + .2f * forestNear + .2f * s.near;
                scores[SquadPlan.StandFight] = s.armed >= 2 ? .25f + .35f * s.bravery * (1f - s.near) : 0;
                scores[SquadPlan.Scatter] = .1f + .5f * s.near * (1f - s.bravery);
            }
            else
            {
                scores[SquadPlan.ShieldTarget] = s.target && s.armed >= 1 ? .4f + .2f * s.bravery + .15f * forestNear : 0;
                scores[SquadPlan.GrabVehicle] = s.empty != null ? .35f + .35f * (1f - s.grabDistance / grabRadius) + .15f * Mathf.Clamp01(s.remaining / 300f) - .3f * s.near : 0;
                scores[SquadPlan.Hide] = .3f + .3f * forestNear + .15f * s.near;
                scores[SquadPlan.StandFight] = s.armed >= 2 ? .2f + .35f * s.bravery * (1f - s.near) : 0;
                scores[SquadPlan.Scatter] = .2f + .3f * (1f - s.bravery) + .3f * s.near;
            }
            SquadPlan best = Plan; float bestScore = float.MinValue;
            foreach (var kv in scores)
            {
                if (kv.Value <= 0) continue;
                float score = kv.Value + bias[kv.Key] + Random.Range(-noise, noise) * .5f + (kv.Key == Plan ? switchMargin : 0);
                if (score > bestScore) { bestScore = score; best = kv.Key; }
            }
            LastScores = string.Join(" ", scores.Select(kv => $"{Label(kv.Key)}{kv.Value:0.00}"));
            if (best != Plan && best != SquadPlan.None) Execute(best, s);
        }

        // ───────────────────────── 執行 ─────────────────────────

        private void Execute(SquadPlan plan, Situation s)
        {
            var previous = Plan;
            Plan = plan;
            Decisions++;
            History.Add(plan);
            var person = director.TargetPerson;
            var vehicles = director.Vehicles.Where(v => v != null && !v.IsDestroyed).ToList();
            foreach (var v in vehicles) v.HoldFire = false;
            if (previous == SquadPlan.ForestRun && plan != SquadPlan.ForestRun) foreach (var v in vehicles) v.ReturnToRoute();

            switch (plan)
            {
                case SquadPlan.Dash:
                    foreach (var v in vehicles) { if (!v.IsDriving && !v.Abandoned) v.Resume(); v.Sprint(true); }
                    Say("全速通過！不要停！");
                    break;

                case SquadPlan.ForestRun:
                {
                    int i = 0;
                    foreach (var v in vehicles.Where(v => !v.Abandoned))
                    {
                        Vector3 spot = SampleVehicle(coverPoint + Quaternion.Euler(0, i++ * 70f, 0) * Vector3.forward * (i > 1 ? 10f : 0f), v);
                        var vehicle = v;
                        v.Sprint(true);
                        v.DriveTo(spot, () => { vehicle.Sprint(false); vehicle.Halt(); vehicle.HoldFire = true; });
                    }
                    Say("離開道路，進樹林隱蔽！");
                    break;
                }

                case SquadPlan.Decoy:
                {
                    var key = s.keyVehicle;
                    key.Sprint(true);
                    var escorts = vehicles.Where(v => v != key && v.HasCrew).ToList();
                    if (escorts.Count > 0)
                        foreach (var e in escorts)
                        {
                            e.Halt();
                            var riders = e.Occupants.Where(o => o != person && o.IsArmed).Skip(1).ToList();   // 駕駛留車上
                            e.DropOff(riders, true);
                            foreach (var r in riders) r.GetComponent<MR2FLYNpcAwareness>()?.SetSquadBias(NpcReaction.Counterfire, .6f, 40f);
                        }
                    else
                    {
                        var decoys = key.Occupants.Where(o => o != person && o.IsArmed).Skip(1).Take(2).ToList();
                        key.DropOff(decoys, true);
                        foreach (var r in decoys) r.GetComponent<MR2FLYNpcAwareness>()?.SetSquadBias(NpcReaction.Counterfire, .6f, 40f);
                    }
                    Say(escorts.Count > 0 ? "護衛車停下斷後，座車先走！" : "兩個人下車引開它，其他人跟我衝！");
                    break;
                }

                case SquadPlan.StandFight:
                    foreach (var v in vehicles)
                    {
                        v.Halt();
                        var riders = v.Occupants.Where(o => o != person && o.IsArmed && !o.name.Contains("driver")).ToList();
                        if (!v.IsTracked) v.DropOff(riders, true);
                        foreach (var r in riders) r.GetComponent<MR2FLYNpcAwareness>()?.SetSquadBias(NpcReaction.Counterfire, .5f, 40f);
                    }
                    foreach (var m in Alive.Where(m => !m.IsRiding))
                    {
                        var a = m.GetComponent<MR2FLYNpcAwareness>();
                        if (a == null) continue;
                        a.ReceiveThreat(s.drone, true);
                        a.SetSquadBias(m == person ? NpcReaction.Cover : NpcReaction.Counterfire, .5f, 40f);
                    }
                    Say("停車！把它打下來！");
                    break;

                case SquadPlan.Scatter:
                    foreach (var v in vehicles) if (v.HasCrew) v.DismountAll(true);
                    foreach (var m in Alive.Where(m => !m.IsRiding))
                    {
                        var a = m.GetComponent<MR2FLYNpcAwareness>();
                        if (a == null) continue;
                        a.ReceiveThreat(s.drone, true);
                        a.SetSquadBias(NpcReaction.Flee, .4f, 30f);
                    }
                    Say(s.mounted ? "棄車！散開！" : "散開！各自找掩護！");
                    break;

                case SquadPlan.GrabVehicle:
                {
                    grabbed = s.empty;
                    var crew = Alive.Where(m => !m.IsRiding).OrderBy(m => m == person ? 1 : 0).Take(grabbed.FreeSeats).ToList();
                    bool driver = true;
                    foreach (var m in crew)
                    {
                        m.GetComponent<MR2FLYNpcAwareness>()?.Suppress(25f);
                        m.SetCarrying(false);
                        grabbed.Board(m, driver);
                        driver = false;
                    }
                    director.AdoptVehicle(grabbed);
                    Say($"上那台{grabbed.DisplayName}，開車走！");
                    break;
                }

                case SquadPlan.ShieldTarget:
                {
                    Vector3 away = s.key - s.drone; away.y = 0;
                    Vector3 refuge = !float.IsInfinity(s.forestDistance) ? coverPoint : s.key + away.normalized * 60f;
                    if (person != null && !person.IsRiding)
                    {
                        person.GetComponent<MR2FLYNpcAwareness>()?.Suppress(18f);
                        person.OrderMoveTo(SampleHuman(refuge), 3.8f, "Crouch");
                    }
                    int guards = 0;
                    foreach (var m in Alive.Where(m => m != person && !m.IsRiding))
                    {
                        var a = m.GetComponent<MR2FLYNpcAwareness>();
                        if (a == null) continue;
                        if (m.IsArmed && guards++ < 2)
                        {
                            a.ReceiveThreat(s.drone, true);
                            a.SetSquadBias(NpcReaction.Counterfire, .6f, 40f);
                        }
                        else
                        {
                            a.Suppress(15f);
                            m.OrderMoveTo(SampleHuman(refuge + Random.insideUnitSphere * 6f), 3.5f, "Crouch");
                        }
                    }
                    Say("掩護長官撤進樹林！兩個人留下開火！");
                    break;
                }

                case SquadPlan.Hide:
                    foreach (var m in Alive.Where(m => !m.IsRiding))
                    {
                        var a = m.GetComponent<MR2FLYNpcAwareness>();
                        if (a == null) continue;
                        a.ReceiveThreat(s.drone, true);
                        a.SetSquadBias(NpcReaction.Cover, .5f, 30f);
                    }
                    foreach (var v in vehicles) v.HoldFire = true;
                    Say("全員隱蔽！別開火暴露位置！");
                    break;

                case SquadPlan.Press:
                    foreach (var m in Alive.Where(m => !m.IsRiding && m.HasOrder)) m.GetComponent<MR2FLYNpcAwareness>()?.Suppress(reviewInterval + .5f);
                    Say("快好了，繼續架設！");
                    break;
            }
        }

        /// <summary>無人機離開：收隊，偏離路線的車接回原路線，停下的車繼續開。</summary>
        private void StandDown()
        {
            engaged = false; decideAt = -1;
            foreach (var v in director.Vehicles)
            {
                if (v == null || v.IsDestroyed) continue;
                v.HoldFire = false;
                v.Sprint(false);
                if (v.Diverted) v.ReturnToRoute();
                else if (!v.Abandoned && v.HasCrew) v.Resume();
            }
            if (Plan != SquadPlan.None) Say("目標消失，回到原路線。");
            Plan = SquadPlan.None;
        }

        // ───────────────────────── 地點 ─────────────────────────

        private static void CacheTrees()
        {
            trees = new List<Vector3>();
            var terrain = Terrain.activeTerrain;
            if (terrain == null) return;
            var data = terrain.terrainData;
            foreach (var t in data.treeInstances) trees.Add(Vector3.Scale(t.position, data.size) + terrain.transform.position);
        }

        /// <summary>找最近、樹夠密的森林邊緣（車輛或人走得到的位置）。</summary>
        private bool FindForest(Vector3 from, bool vehicle, out Vector3 point)
        {
            point = from;
            if (trees == null || trees.Count == 0) return false;
            float best = float.MaxValue;
            var candidates = trees.Where(t => (t - from).sqrMagnitude < forestSearchRadius * forestSearchRadius).ToList();
            foreach (var tree in candidates)
            {
                int around = 0;
                foreach (var other in candidates) if ((other - tree).sqrMagnitude < 144f && ++around >= forestDensity) break;
                if (around < forestDensity) continue;
                float d = Vector3.Distance(from, tree);
                if (d >= best) continue;
                var filter = new NavMeshQueryFilter { agentTypeID = vehicle && director.KeyVehicle != null ? director.KeyVehicle.GetComponent<NavMeshAgent>().agentTypeID : 0, areaMask = NavMesh.AllAreas };
                if (!NavMesh.SamplePosition(tree, out var hit, vehicle ? 14f : 6f, filter)) continue;
                best = d; point = hit.position;
            }
            return best < float.MaxValue;
        }

        private static Vector3 SampleVehicle(Vector3 near, MR2FLYMilitaryVehicle v)
        {
            var filter = new NavMeshQueryFilter { agentTypeID = v.GetComponent<NavMeshAgent>().agentTypeID, areaMask = NavMesh.AllAreas };
            return NavMesh.SamplePosition(near, out var hit, 15f, filter) ? hit.position : near;
        }

        private static Vector3 SampleHuman(Vector3 near)
        {
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            return NavMesh.SamplePosition(near, out var hit, 10f, filter) ? hit.position : near;
        }

        public static string Label(SquadPlan plan)
        {
            switch (plan)
            {
                case SquadPlan.Press: return "堅持任務";
                case SquadPlan.Dash: return "全速衝刺";
                case SquadPlan.ForestRun: return "駛離路線躲森林";
                case SquadPlan.Decoy: return "分兵誘敵";
                case SquadPlan.StandFight: return "停車反擊";
                case SquadPlan.Scatter: return "四散逃離";
                case SquadPlan.GrabVehicle: return "搶車撤離";
                case SquadPlan.ShieldTarget: return "掩護目標撤離";
                case SquadPlan.Hide: return "就地隱蔽";
                default: return "";
            }
        }
    }
}
