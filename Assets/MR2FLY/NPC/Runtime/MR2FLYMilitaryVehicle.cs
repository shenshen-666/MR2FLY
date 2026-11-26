using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 任務用軍用車輛：沿調度路點行駛（共用大車導航與單線橋排隊）、座位與上下車、車門／尾門／車輪／機槍塔動畫、
    /// 程式合成的引擎與車門音效、乘員偵測無人機（反應交給小隊決策），以及被炸毀後零件飛散的殘骸。
    /// 輪型車以自行車模型行駛：方向盤轉前輪、沿弧線轉彎，不會原地自轉；履帶車（坦克）可原地轉向。
    /// 停放中的車以 NavMeshObstacle 挖開導航，有人上車開走時才切換成導航代理。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class MR2FLYMilitaryVehicle : MonoBehaviour
    {
        [Header("車型")]
        [Tooltip("地圖與 HUD 上顯示的車型名稱。")]
        [SerializeField] private string displayName = "軍用卡車";
        [Tooltip("履帶車（坦克）：使用低沉引擎聲、捲動履帶貼圖、不轉前輪。")]
        [SerializeField] private bool tracked;

        [Header("行駛")]
        [Tooltip("一般巡航速度（公里／小時）；路段限速較低時取較低值。")]
        [Min(1f)] [SerializeField] private float cruiseSpeedKph = 36f;
        [Tooltip("加速逃離時的速度倍率（不受一般路段限速，橋上仍限速）。")]
        [Min(1f)] [SerializeField] private float sprintMultiplier = 1.7f;
        [Tooltip("履帶車原地／行進轉向時車身每秒最多轉動角度。輪型車不使用（由前輪角與軸距決定）。")]
        [Min(1f)] [SerializeField] private float turnSpeed = 50f;
        [Tooltip("輪型車前輪最大轉向角度（度）；與軸距一起決定最小迴轉半徑。")]
        [Range(5f, 45f)] [SerializeField] private float maxSteerAngle = 30f;
        [Tooltip("方向盤帶動前輪轉向的速度（度／秒）。")]
        [Min(5f)] [SerializeField] private float steerRate = 45f;
        [Tooltip("前後軸距（公尺）；0 表示依前後車輪位置自動計算。")]
        [Min(0f)] [SerializeField] private float wheelbase;
        [Tooltip("離開停車位（尚未上導航網格）時的低速（公尺／秒）。")]
        [Min(.5f)] [SerializeField] private float parkingSpeed = 2f;

        [Header("活動零件")]
        [Tooltip("車輪；名稱含 FL／FR 的視為前輪（會轉向）。依行進距離旋轉。")]
        [SerializeField] private Transform[] wheels = new Transform[0];
        [Tooltip("履帶 Renderer；只捲動貼圖。")]
        [SerializeField] private Renderer[] tracks = new Renderer[0];
        [Tooltip("車門（轉軸在鉸鏈處、垂直轉動）。")]
        [SerializeField] private Transform[] doors = new Transform[0];
        [Tooltip("車門打開的角度（度）。")]
        [Range(10f, 110f)] [SerializeField] private float doorOpenAngle = 70f;
        [Tooltip("尾門（轉軸在下緣、向下翻開）；後斗乘員由此上下車。")]
        [SerializeField] private Transform tailgate;
        [Tooltip("尾門翻開角度（度）。")]
        [Range(10f, 180f)] [SerializeField] private float tailgateOpenAngle = 95f;
        [Tooltip("車門與尾門開關所需秒數。")]
        [Min(.05f)] [SerializeField] private float doorSeconds = .45f;
        [Tooltip("機槍塔（水平旋轉）；沒有就留空。")]
        [SerializeField] private Transform turret;
        [Tooltip("槍身（俯仰）；是機槍塔的子物件。")]
        [SerializeField] private Transform gun;
        [Tooltip("槍口位置；留空時使用槍身前方 1.1m。")]
        [SerializeField] private Transform muzzle;

        [Header("座位")]
        [Tooltip("座位（名稱 Driver、Front、Rear*、Gunner、BenchL*、BenchR*）；位置是座面中央。")]
        [SerializeField] private Transform[] seats = new Transform[0];
        [Tooltip("下車點（地面）；車廂座位從最近的側門下車，後斗長凳從 Rear 下車。")]
        [SerializeField] private Transform[] exits = new Transform[0];
        [Tooltip("坐姿時角色根節點相對座面的位移（車體座標）：坐姿動畫的臀部高於根節點。")]
        [SerializeField] private Vector3 seatedOffset = new Vector3(0, -.47f, .08f);
        [Tooltip("站姿座位（機槍手）根節點相對座位點的位移。")]
        [SerializeField] private Vector3 standingOffset = Vector3.zero;
        [Tooltip("坐下後臀部骨骼要在座面上方多高（公尺）；不同角色比例不同，坐下後依實際骨骼位置自動對齊。")]
        [Range(0f, .3f)] [SerializeField] private float hipsAboveSeat = .12f;
        [Tooltip("封閉車廂（坦克）：乘員坐進去後不顯示，下車時才出現。")]
        [SerializeField] private bool hideOccupants;

        [Header("偵測與反應")]
        [Tooltip("乘員目視發現無人機的最遠距離（公尺）：小型無人機在天空中很難看見，越遠要盯越久才認得出來。")]
        [Min(10f)] [SerializeField] private float detectionRange = 75f;
        [Tooltip("駕駛與車廂乘員的視野半角（度）：只看得到前方與兩側。機槍手與敞篷車可環視。")]
        [Range(20f, 180f)] [SerializeField] private float viewHalfAngle = 70f;
        [Tooltip("敞篷（機槍手、開放後斗）：乘員看得到上方與後方。封閉車廂（帆布棚、坦克）看不到高仰角的天空。")]
        [SerializeField] private bool openTop;
        [Tooltip("封閉車廂往上看得到的最大仰角（度）；無人機在更高處時被車頂擋住。")]
        [Range(5f, 60f)] [SerializeField] private float cabMaxElevation = 25f;
        [Tooltip("近距離持續看到多少秒才確認是無人機（距離越遠需要越久，最遠處約三倍）。")]
        [Min(.1f)] [SerializeField] private float confirmSeconds = 1.2f;
        [Tooltip("引擎運轉中聽得到無人機的距離（公尺）；停車時加倍，無人機俯衝時再加倍。")]
        [Min(5f)] [SerializeField] private float hearingRange = 18f;
        [Tooltip("發現到採取行動的反應時間（秒）。")]
        [Min(0f)] [SerializeField] private float reactionDelay = 1.2f;

        [Header("機槍")]
        [Tooltip("機槍有效射程（公尺）。")]
        [Min(10f)] [SerializeField] private float fireRange = 110f;
        [Tooltip("每次點放間隔（秒）。")]
        [Min(.1f)] [SerializeField] private float fireInterval = .6f;
        [Tooltip("近距離靜止目標的單發基礎命中率；距離與無人機速度會再降低。")]
        [Range(0f, 1f)] [SerializeField] private float hitChance = .18f;
        [Tooltip("機槍塔水平轉速（度／秒）。")]
        [Min(10f)] [SerializeField] private float turretSpeed = 120f;

        [Header("裝甲與殘骸")]
        [Tooltip("撞擊點在車體中心此距離內才會摧毀車輛（公尺）；坦克較小、卡車較大。")]
        [Min(.5f)] [SerializeField] private float destroyRadius = 7f;
        [Tooltip("殉爆半徑（公尺）：彈藥車被摧毀時，範圍內的人一併死亡；0 表示沒有殉爆。")]
        [Min(0f)] [SerializeField] private float secondaryBlastRadius;
        [Tooltip("殘骸持續燃燒的特效 Prefab（循環黑煙火焰）。")]
        [SerializeField] private GameObject wreckFire;
        [Tooltip("被摧毀後車身顏色的倍率（燒焦變黑）。")]
        [Range(0f, 1f)] [SerializeField] private float wreckDarkness = .22f;

        [Header("音效")]
        [Tooltip("引擎聲音量。")]
        [Range(0f, 1f)] [SerializeField] private float engineVolume = .55f;
        [Tooltip("車輛聲音（引擎、車門、煞車、喇叭）聽得到的最遠距離（公尺）。")]
        [Min(10f)] [SerializeField] private float engineMaxDistance = 50f;
        [Tooltip("車門、尾門音效音量。")]
        [Range(0f, 1f)] [SerializeField] private float doorVolume = .7f;
        [Tooltip("機槍音效音量。")]
        [Range(0f, 1f)] [SerializeField] private float gunVolume = .8f;

        [Header("殘骸")]
        [Tooltip("爆炸時額外噴出的車殼碎片數量（Quest 效能考量不宜太多）。")]
        [Range(0, 20)] [SerializeField] private int debrisCount = 8;
        [Tooltip("爆炸時最多飛散幾個車輪（坦克負重輪很多，只取一部分）。")]
        [Range(0, 12)] [SerializeField] private int flyingWheels = 4;

        private sealed class SeatSlot
        {
            public Transform point;
            public MR2FLYNpcDutyAgent occupant, reserved;
            public bool gunner, bench, cab;
            public Transform exit;
            public Transform door;
        }

        private readonly List<SeatSlot> seatList = new List<SeatSlot>();
        private readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
        private readonly Dictionary<Transform, float> openAmount = new Dictionary<Transform, float>();
        private readonly Dictionary<Transform, float> openTarget = new Dictionary<Transform, float>();
        private readonly Dictionary<Transform, float> openSign = new Dictionary<Transform, float>();
        private readonly List<(MR2FLYNpcDutyAgent npc, SeatSlot seat)> boarding = new List<(MR2FLYNpcDutyAgent, SeatSlot)>();
        private NavMeshAgent agent;
        private AudioSource engineSource;
        private MaterialPropertyBlock properties;
        private Vector3 previousPosition;
        private float wheelSpin, steer, trackOffset;
        private float halfLength = 2.4f, halfWidth = 1.1f, footprintCenterZ;
        private Transform[] route;
        private int routeIndex, routeEnd;
        private MR2FLYVehicleWaypoint leg;
        private bool driving, halted;
        private Action arrived;
        private MR2FLYBattlefieldMission mission;
        private float alertAt = -1f, nextSense, nextBurst;
        private bool initialized;

        public string DisplayName => displayName;
        public bool IsDestroyed { get; private set; }
        public bool IsDriving => driving && !halted;
        public bool IsAlerted { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsFiring { get; private set; }
        public bool Abandoned { get; private set; }
        /// <summary>小隊決策要求暫停射擊（例如躲藏時不暴露位置）。</summary>
        public bool HoldFire { get; set; }
        /// <summary>場上所有載具（含停放的空車）。</summary>
        public static readonly List<MR2FLYMilitaryVehicle> All = new List<MR2FLYMilitaryVehicle>();
        public bool IsTracked => tracked;
        /// <summary>正在偏離原路線（開往掩蔽處等）。</summary>
        public bool Diverted => savedRoute != null;
        /// <summary>停放中、沒有人的空車（可以被搶來開）。</summary>
        public bool IsEmpty { get { foreach (var s in seatList) if (s.occupant != null || s.reserved != null) return false; return !IsDestroyed; } }
        public float CruiseSpeed => cruiseSpeedKph / 3.6f;
        /// <summary>步兵徒步跟隨時的限速（公里／小時，0＝不限）；加速逃離時不受此限。</summary>
        public float SpeedCapKph { get; set; }
        /// <summary>車隊前車；與前車太近時停下等候。領車為 null。</summary>
        public MR2FLYMilitaryVehicle Leader { get; set; }
        /// <summary>與前車保持的最小距離（公尺）。</summary>
        public float LeaderSpacing { get; set; } = 18f;
        public float DestroyRadius => destroyRadius;
        public float SecondaryBlastRadius { get => secondaryBlastRadius; set => secondaryBlastRadius = value; }
        public int Bursts { get; private set; }
        public float TravelledMeters { get; private set; }
        public bool BoardingComplete => boarding.Count == 0;
        /// <summary>車身水平半長（公尺，車體座標 z；履帶車不含砲管）：載具之間防穿模用。</summary>
        public float BodyHalfLength { get; private set; } = 2.6f;
        /// <summary>車身水平半寬（公尺）。</summary>
        public float BodyHalfWidth { get; private set; } = 1.2f;
        /// <summary>車身中心相對車體原點的前後偏移（公尺）。</summary>
        public float BodyCenterZ { get; private set; }
        /// <summary>僵持時的讓道優先權：加速逃離 3、任務行駛 2、巡邏 1、停放 0（低的讓）。</summary>
        public int TrafficPriority => IsDestroyed ? -1 : IsSprinting ? 3 : driving && !halted ? 2 : ExternallyDriven ? 1 : 0;
        /// <summary>發現無人機（含無線電通報）。</summary>
        public event Action<MR2FLYMilitaryVehicle> Alerted;

        public IEnumerable<MR2FLYNpcDutyAgent> Occupants
        {
            get { foreach (var s in seatList) if (s.occupant != null) yield return s.occupant; }
        }

        /// <summary>剩餘路程（公尺，沿路點估算）。</summary>
        public float RemainingMeters
        {
            get
            {
                if (route == null || !driving) return 0;
                float total = Vector3.Distance(transform.position, route[Mathf.Min(routeIndex, routeEnd)].position);
                for (int i = routeIndex; i < routeEnd; i++) total += Vector3.Distance(route[i].position, route[i + 1].position);
                return total;
            }
        }

        private void Awake() { Setup(); }

        /// <summary>履帶／車輪著地範圍（車體座標）；沒有時為空。</summary>
        public Bounds FootprintLocal { get; private set; }

        /// <summary>一組 Renderer 在 root 座標下的外框（用網格頂點外框的 8 角換算）。</summary>
        public static bool Footprint(Transform root, IEnumerable<Renderer> renderers, out Bounds result)
        {
            result = new Bounds();
            bool any = false;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                Bounds b = r is SkinnedMeshRenderer skin ? skin.localBounds : r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds();
                if (b.size == Vector3.zero) continue;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 local = root.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { result = new Bounds(local, Vector3.zero); any = true; } else result.Encapsulate(local);
                }
            }
            return any;
        }

        private readonly List<(MR2FLYNpcDutyAgent npc, SeatSlot seat, float until)> settling = new List<(MR2FLYNpcDutyAgent, SeatSlot, float)>();

        /// <summary>
        /// 坐著的人依實際臀部骨骼位置對齊座面：臀部在座面上方 hipsAboveSeat、水平落在座位點上。
        /// 固定位移對不同角色（目標人物模型比例不同）會陷進座椅或車斗，所以坐著期間持續修正（每幀最多 5 公分）。
        /// </summary>
        private void LateUpdate()
        {
            for (int i = settling.Count - 1; i >= 0; i--)
            {
                var (npc, seat, until) = settling[i];
                if (npc == null || npc.IsDead || seat.occupant != npc) { settling.RemoveAt(i); continue; }
                var animator = npc.Animator;
                if (animator == null) continue;                 // 剛生成、還沒初始化：下一幀再對齊
                if (!animator.isHuman) { settling.RemoveAt(i); continue; }
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips == null) { settling.RemoveAt(i); continue; }
                Vector3 local = seat.point.InverseTransformPoint(hips.position);
                Vector3 correction = new Vector3(-local.x, hipsAboveSeat - local.y, -local.z);
                npc.transform.position += Vector3.ClampMagnitude(seat.point.TransformVector(correction), .05f);
            }
        }
        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            // Play 中重新編譯（熱重載）後，不可序列化的欄位會被清空且 Awake 不會再跑：補回，避免每幀報錯
            if (initialized && properties == null) properties = new MaterialPropertyBlock();
            if (initialized && rest.Count == 0) RecordRestPoses();
        }

        /// <summary>停放的車：開場依車底地形擬合高度與傾斜，貼在坡面上而不是水平插進坡裡或浮空。</summary>
        private void Start()
        {
            if (driving || ExternallyDriven || IsDestroyed) return;
            if (!FitGround(transform.position, out float y, out Vector3 normal)) return;
            transform.SetPositionAndRotation(new Vector3(transform.position.x, y, transform.position.z), OnSlope(Flat(transform.forward), normal));
            previousPosition = transform.position;
        }
        private void OnDestroy() { All.Remove(this); if (divertPoint != null) Destroy(divertPoint.gameObject); }

        /// <summary>記錄車輪、車門、尾門、砲塔的初始姿態（動畫以此為基準）。</summary>
        private void RecordRestPoses()
        {
            foreach (var t in wheels) if (t != null) rest[t] = t.localRotation;
            foreach (var t in doors) if (t != null) { rest[t] = t.localRotation; openAmount[t] = 0; openTarget[t] = 0; openSign[t] = OpenSign(t, Vector3.up); }
            if (tailgate != null) { rest[tailgate] = tailgate.localRotation; openAmount[tailgate] = 0; openTarget[tailgate] = 0; openSign[tailgate] = OpenSign(tailgate, Vector3.right); }
            if (turret != null) rest[turret] = turret.localRotation;
            if (gun != null) rest[gun] = gun.localRotation;
        }

        private void Setup()
        {
            if (initialized) return;
            initialized = true;
            agent = GetComponent<NavMeshAgent>();
            obstacle = GetComponent<NavMeshObstacle>();
            patrol = GetComponent<MR2FLYVehiclePatrol>();
            agent.updatePosition = false;
            agent.updateRotation = false;
            agent.baseOffset = 0;
            properties = new MaterialPropertyBlock();
            var box = GetComponent<BoxCollider>();
            if (box != null)
            {
                Vector3 s = Vector3.Scale(box.size, transform.lossyScale);
                halfLength = s.z * .5f * .85f; halfWidth = s.x * .5f * .85f; footprintCenterZ = box.center.z * transform.lossyScale.z;
                BodyHalfLength = s.z * .5f; BodyHalfWidth = s.x * .5f; BodyCenterZ = footprintCenterZ;
            }
            // 貼地範圍用履帶／車輪實際著地的範圍（碰撞盒含砲管、保險桿，會量到車外的坡面）
            var contact = new List<Renderer>(tracks);
            foreach (var w in wheels) if (w != null) contact.AddRange(w.GetComponentsInChildren<Renderer>());
            if (Footprint(transform, contact, out Bounds feet))
            {
                halfLength = feet.extents.z * .85f; halfWidth = feet.extents.x * .85f; footprintCenterZ = feet.center.z;
                FootprintLocal = feet;
                // 履帶車的碰撞盒含長砲管（虎式長到 17m），車身改用履帶範圍＋前後擋泥板
                if (tracked) { BodyHalfLength = feet.extents.z + .5f; BodyHalfWidth = feet.extents.x + .3f; BodyCenterZ = feet.center.z; }
            }
            RecordRestPoses();
            foreach (var point in seats)
            {
                if (point == null) continue;
                string n = point.name;
                var seat = new SeatSlot { point = point, gunner = n.Contains("Gunner"), bench = n.Contains("Bench") };
                seat.cab = !seat.gunner && !seat.bench;
                seat.exit = NearestExit(point, seat.bench);
                seat.door = seat.cab ? NearestDoor(point) : null;
                seatList.Add(seat);
            }
            engineSource = gameObject.AddComponent<AudioSource>();
            engineSource.clip = tracked ? MR2FLYVehicleAudio.TankEngine : MR2FLYVehicleAudio.Engine;
            engineSource.loop = true; engineSource.spatialBlend = 1; engineSource.rolloffMode = AudioRolloffMode.Linear;
            engineSource.minDistance = 10; engineSource.maxDistance = engineMaxDistance; engineSource.dopplerLevel = 0;
            engineSource.volume = 0;            // 有人在車上才發動（UpdateEngine 才開始播放）
            engineSource.priority = 200;        // 優先權低於介面音效：同時發聲數有上限（32），不可擠掉介面音效
            if (wheelbase <= 0)
            {
                float front = float.MinValue, rear = float.MaxValue;
                foreach (var w in wheels)
                {
                    if (w == null) continue;
                    float z = transform.InverseTransformPoint(w.position).z;
                    front = Mathf.Max(front, z); rear = Mathf.Min(rear, z);
                }
                wheelbase = front > rear + .5f ? front - rear : halfLength * 1.2f;
            }
            previousPosition = transform.position;
        }

        /// <summary>開門方向：讓門板中心往車外（或往下）移動的那一邊。</summary>
        private float OpenSign(Transform hinge, Vector3 axis)
        {
            var renderer = hinge.GetComponentInChildren<Renderer>();
            if (renderer == null) return 1;
            Vector3 center = transform.InverseTransformPoint(renderer.bounds.center), pivot = transform.InverseTransformPoint(hinge.position);
            Vector3 offset = center - pivot;
            Vector3 localAxis = transform.InverseTransformDirection(hinge.TransformDirection(axis));
            Vector3 rotated = Quaternion.AngleAxis(45, localAxis) * offset;
            if (axis == Vector3.up) return Mathf.Abs(rotated.x + pivot.x) > Mathf.Abs(offset.x + pivot.x) ? 1 : -1;
            return rotated.y < offset.y ? 1 : -1;
        }

        private Transform NearestExit(Transform seat, bool bench)
        {
            Transform best = null;
            float bestDistance = float.MaxValue;
            foreach (var exit in exits)
            {
                if (exit == null) continue;
                bool rear = exit.name.Contains("Rear");
                if (bench != rear && HasRearExit()) continue;
                Vector3 a = transform.InverseTransformPoint(seat.position), b = transform.InverseTransformPoint(exit.position);
                float d = new Vector2(a.x - b.x, a.z - b.z).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = exit; }
            }
            return best != null ? best : transform;
        }

        private bool HasRearExit() { foreach (var e in exits) if (e != null && e.name.Contains("Rear")) return true; return false; }

        private Transform NearestDoor(Transform seat)
        {
            Transform best = null;
            float bestDistance = 2.5f;
            foreach (var door in doors)
            {
                if (door == null) continue;
                float d = Vector3.Distance(door.position, seat.position);
                if (d < bestDistance) { bestDistance = d; best = door; }
            }
            return best;
        }

        // ───────────────────────── 乘員 ─────────────────────────

        public int FreeSeats { get { int n = 0; foreach (var s in seatList) if (s.occupant == null && s.reserved == null) n++; return n; } }

        private SeatSlot FindSeat(bool driver, bool gunner)
        {
            SeatSlot fallback = null;
            foreach (var s in seatList)
            {
                if (s.occupant != null || s.reserved != null) continue;
                bool isDriver = s.point.name.Contains("Driver");
                if (driver && isDriver) return s;
                if (gunner && s.gunner) return s;
                if (!driver && !gunner && !isDriver && !s.gunner) return s;
                if (fallback == null && !isDriver) fallback = s;
            }
            return (driver || gunner) ? null : fallback;
        }

        /// <summary>直接坐進座位（任務開始時已在車上）。role：driver、gunner 或一般乘客。</summary>
        public bool Seat(MR2FLYNpcDutyAgent npc, bool driver = false, bool gunner = false)
        {
            Setup();
            var seat = FindSeat(driver, gunner) ?? FindSeat(false, false);
            if (seat == null) return false;
            Place(npc, seat);
            return true;
        }

        /// <summary>命令此人走到下車點，到了再開門上車。</summary>
        public bool Board(MR2FLYNpcDutyAgent npc, bool driver = false, bool gunner = false)
        {
            Setup();
            var seat = FindSeat(driver, gunner) ?? FindSeat(false, false);
            if (seat == null) return false;
            seat.reserved = npc;
            boarding.Add((npc, seat));
            npc.OrderMoveTo(seat.exit.position, 2.6f);
            return true;
        }

        private void Place(MR2FLYNpcDutyAgent npc, SeatSlot seat)
        {
            seat.reserved = null;
            seat.occupant = npc;
            Vector3 facingDir = transform.forward;
            if (seat.bench) facingDir = transform.right * -Mathf.Sign(transform.InverseTransformPoint(seat.point.position).x);
            Quaternion worldFacing = Quaternion.LookRotation(facingDir, transform.up);
            Vector3 offset = worldFacing * (seat.gunner ? standingOffset : seatedOffset);
            Vector3 local = seat.point.InverseTransformVector(offset);
            npc.EnterVehicle(this, seat.point, Quaternion.Inverse(seat.point.rotation) * worldFacing, local, seat.gunner ? "Aim" : "Sit");
            if (hideOccupants) SetVisible(npc, false);
            if (!seat.gunner) { npc.SetRidePose("Sit"); settling.Add((npc, seat, Time.time + 1.5f)); }
        }

        private void UpdateBoarding()
        {
            for (int i = boarding.Count - 1; i >= 0; i--)
            {
                var (npc, seat) = boarding[i];
                if (npc == null || npc.IsDead || npc.IsThreatened && IsAlerted)
                {
                    seat.reserved = null;
                    boarding.RemoveAt(i);
                    continue;
                }
                if (npc.IsThreatened) continue;
                if (!npc.OrderArrived && Vector3.Distance(npc.transform.position, seat.exit.position) > 1.6f) continue;
                Open(seat.door != null ? seat.door : seat.bench ? tailgate : null, 1.2f);
                Place(npc, seat);
                boarding.RemoveAt(i);
            }
        }

        /// <summary>全員下車。panic：急停、快速依序跳車，下車後交給個人警覺反應（逃跑、掩蔽、反擊）。</summary>
        public void DismountAll(bool panic, bool keepCrew = false)
        {
            if (IsDestroyed) return;
            Halt();
            if (panic) { Abandoned = !keepCrew; MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Brake, transform.position, .6f, engineMaxDistance); }
            StartCoroutine(DismountRoutine(panic, keepCrew));
        }

        private IEnumerator DismountRoutine(bool panic, bool keepCrew)
        {
            // 等車停穩（急停約 0.6 秒）
            yield return new WaitForSeconds(panic ? .6f : 1f);
            if (IsDestroyed) yield break;
            int order = 0;
            foreach (var seat in seatList)
            {
                if (seat.occupant == null) continue;
                if (keepCrew && (seat.gunner || seat.point.name.Contains("Driver"))) continue;
                var npc = seat.occupant;
                seat.occupant = null;
                Open(seat.door != null ? seat.door : seat.bench ? tailgate : null, 2f);
                yield return new WaitForSeconds(panic ? .18f : .45f);
                if (IsDestroyed || npc == null || npc.IsDead) continue;
                Vector3 side = Quaternion.Euler(0, (order++ % 5 - 2) * 18f, 0) * (seat.exit.position - transform.position);
                side.y = 0;
                Vector3 ground = seat.exit.position + side.normalized * (.4f + order * .25f);
                npc.ExitVehicle(ground, Quaternion.LookRotation(side.sqrMagnitude > .01f ? side : transform.forward));
                if (hideOccupants) SetVisible(npc, true);
                if (panic && mission != null) npc.GetComponent<MR2FLYNpcAwareness>()?.ReceiveThreat(mission.Drone.transform.position, true);
            }
        }

        /// <summary>只讓指定的人下車（其餘留在車上），例如分兵誘敵時放下斷後的士兵。</summary>
        public void DropOff(IEnumerable<MR2FLYNpcDutyAgent> who, bool panic)
        {
            if (IsDestroyed) return;
            var set = new HashSet<MR2FLYNpcDutyAgent>(who);
            if (set.Count == 0) return;
            StartCoroutine(DropOffRoutine(set, panic));
        }

        private IEnumerator DropOffRoutine(HashSet<MR2FLYNpcDutyAgent> who, bool panic)
        {
            bool wasHalted = halted;
            Halt();
            yield return new WaitForSeconds(.7f);
            int order = 0;
            foreach (var seat in seatList)
            {
                if (seat.occupant == null || !who.Contains(seat.occupant)) continue;
                var npc = seat.occupant;
                seat.occupant = null;
                Open(seat.door != null ? seat.door : seat.bench ? tailgate : null, 1.5f);
                yield return new WaitForSeconds(.2f);
                if (IsDestroyed || npc == null || npc.IsDead) continue;
                Vector3 side = seat.exit.position - transform.position; side.y = 0;
                npc.ExitVehicle(seat.exit.position + side.normalized * (.4f + order++ * .3f), Quaternion.LookRotation(side.sqrMagnitude > .01f ? side : transform.forward));
                if (hideOccupants) SetVisible(npc, true);
                if (panic && mission != null) npc.GetComponent<MR2FLYNpcAwareness>()?.ReceiveThreat(mission.Drone.transform.position, true);
            }
            yield return new WaitForSeconds(.4f);
            if (!wasHalted && !IsDestroyed && !Abandoned) Resume();
        }

        public int CrewCount { get { int n = 0; foreach (var s in seatList) if (s.occupant != null && !s.occupant.IsDead) n++; return n; } }
        public bool HasGunner => GunnerSeat != null || tracked && HasCrew;

        private static void SetVisible(MR2FLYNpcDutyAgent npc, bool visible)
        {
            foreach (var r in npc.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        // ───────────────────────── 行駛 ─────────────────────────

        /// <summary>沿路點 from→to（含）行駛；抵達最後一點時呼叫 onArrived。</summary>
        public void Drive(Transform[] waypoints, int from, int to, Action onArrived)
        {
            Setup();
            route = waypoints; routeIndex = from; routeEnd = to; arrived = onArrived;
            driving = true; halted = false; leg = null; Abandoned = false;
            if (obstacle != null && obstacle.enabled) obstacle.enabled = false;
            if (!agent.enabled)
            {
                // 停放的車：自己所在位置被挖空（或不在路面上），先低速開到最近的路面再接上導航
                if (NavMesh.SamplePosition(transform.position, out var here, 1.2f, Filter)) { agent.enabled = true; agent.Warp(here.position); }
                else { leavingParking = true; return; }
            }
            else if (agent.isOnNavMesh) { agent.Warp(transform.position); agent.ResetPath(); }
            NextLeg();
        }

        private NavMeshQueryFilter Filter => new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask == 0 ? NavMesh.AllAreas : agent.areaMask };

        private Transform[] savedRoute;
        private int savedIndex, savedEnd;
        private Action savedArrived;
        private Transform divertPoint;

        /// <summary>偏離原路線開往某處（例如森林掩蔽）；記住原路線，之後可用 ReturnToRoute 接回。</summary>
        public void DriveTo(Vector3 point, Action onArrived)
        {
            if (IsDestroyed) return;
            if (savedRoute == null && route != null && driving)
            {
                savedRoute = route; savedIndex = routeIndex; savedEnd = routeEnd; savedArrived = arrived;
            }
            if (divertPoint == null) divertPoint = new GameObject(name + " Divert Point").transform;
            divertPoint.position = point;
            Drive(new[] { divertPoint }, 0, 0, onArrived);
        }

        /// <summary>從偏離處接回原路線最近的路點，沿原路線繼續（抵達時仍呼叫原本的回呼）。</summary>
        public bool ReturnToRoute()
        {
            if (savedRoute == null || IsDestroyed) return false;
            int best = savedIndex; float bestDistance = float.MaxValue;
            for (int i = savedIndex; i <= savedEnd; i++)
            {
                float d = Vector3.Distance(transform.position, savedRoute[i].position);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            var r = savedRoute; var done = savedArrived; int end = savedEnd;
            savedRoute = null;
            Drive(r, best, end, done);
            return true;
        }

        /// <summary>加速逃離（不受一般路段限速，橋上仍限速）。</summary>
        public void Sprint(bool on)
        {
            if (on && !IsSprinting && driving) MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Horn, transform.position, .4f, engineMaxDistance);
            IsSprinting = on;
        }

        public void Halt()
        {
            halted = true;
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
        }

        public void Resume()
        {
            if (IsDestroyed || Abandoned || !driving) return;
            halted = false;
            NextLeg();
        }

        public void Initialize(MR2FLYBattlefieldMission owner) { mission = owner; }

        private bool waitingBridge, detouring;
        private Vector3 stuckFrom;
        private float stuckSince, nextLegRetry;
        public int Detours { get; private set; }
        /// <summary>驗證工具用：目前的行駛狀態摘要。</summary>
        public string DebugState { get; private set; } = "";

        private bool NextLeg()
        {
            if (route == null || routeIndex > routeEnd || !agent.enabled || !agent.isOnNavMesh) return false;
            detouring = false;
            leg = route[routeIndex].GetComponent<MR2FLYVehicleWaypoint>();
            if (leg != null && leg.bridge != null && !leg.bridge.RequestPassage(this))
            {
                // 單線橋有車：停在橋頭等，不清掉目前路徑以外的狀態，稍後重試
                waitingBridge = true;
                agent.isStopped = true;
                agent.ResetPath();
                return false;
            }
            waitingBridge = false;
            var path = new NavMeshPath();
            if (!agent.CalculatePath(route[routeIndex].position, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                // 這個路點暫時到不了（例如被停著的車擋住）：直接接下一點
                if (routeIndex < routeEnd) { routeIndex++; return NextLeg(); }
                return false;
            }
            // 導航路徑比直線長很多（路點貼在導航邊緣、必須繞一大圈才到得了）：跳過這個路點，橋上路點除外
            float length = 0;
            for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            float straight = Vector3.Distance(transform.position, route[routeIndex].position);
            if (routeIndex < routeEnd && (leg == null || leg.bridge == null) && length > straight * 2.5f + 30f)
            {
                routeIndex++;
                return NextLeg();
            }
            agent.autoBraking = routeIndex == routeEnd;
            agent.isStopped = false;
            SetPath(path);
            return true;
        }

        /// <summary>
        /// 卡住處理：5 秒內幾乎沒前進（迎面車輛僵持、被停放的車擋路），
        /// 往前方左右各角度找一個可到達、旁邊沒有車的繞行點，開過去後再接回原路線。
        /// </summary>
        private void CheckStuck()
        {
            if (!driving || halted || waitingBridge || Abandoned)
            {
                stuckFrom = transform.position; stuckSince = Time.time;
                return;
            }
            if (Vector3.Distance(transform.position, stuckFrom) > 1.5f) { stuckFrom = transform.position; stuckSince = Time.time; return; }
            if (Time.time - stuckSince < 5f) return;
            stuckFrom = transform.position; stuckSince = Time.time;
            Vector3 goal = route[Mathf.Min(routeIndex, routeEnd)].position - transform.position; goal.y = 0;
            // 已經在路點附近卻停住：當作到點，直接接下一點
            if (goal.magnitude < 10f && routeIndex < routeEnd && (leg == null || leg.bridge == null)) { routeIndex++; NextLeg(); return; }
            if (goal.magnitude < 14f && routeIndex == routeEnd) { Arrive(); return; }   // 終點被停放的車或人擋住：停在旁邊就算到了
            Vector3 forward = goal.sqrMagnitude > 1 ? goal.normalized : transform.forward;
            var path = new NavMeshPath();
            foreach (float angle in new[] { 40f, -40f, 70f, -70f, 100f, -100f, 150f, -150f })
            {
                foreach (float distance in new[] { 12f, 20f })
                {
                    Vector3 candidate = transform.position + Quaternion.Euler(0, angle, 0) * forward * distance;
                    if (!NavMesh.SamplePosition(candidate, out var hit, 4f, new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask })) continue;
                    bool blocked = false;
                    foreach (var other in Physics.OverlapSphere(hit.position + Vector3.up, 5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        var otherAgent = other.GetComponentInParent<NavMeshAgent>();
                        if (otherAgent != null && otherAgent != agent && otherAgent.agentTypeID == agent.agentTypeID) { blocked = true; break; }
                    }
                    if (blocked || !agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    agent.isStopped = false;
                    agent.autoBraking = false;
                    SetPath(path);
                    detouring = true;
                    Detours++;
                    return;
                }
            }
        }

        private float SpeedLimit()
        {
            float cruise = cruiseSpeedKph / 3.6f;
            bool bridge = leg != null && leg.bridge != null;
            if (IsSprinting) return bridge ? Mathf.Min(cruise * sprintMultiplier, 16f / 3.6f) : cruise * sprintMultiplier;
            if (SpeedCapKph > 0) cruise = Mathf.Min(cruise, SpeedCapKph / 3.6f);
            // 調度路點的 22 km/h 是給坦克車隊的一般路段限速：任務車在一般路段用自己的巡航速度，只在營區與橋上降速
            if (leg == null || leg.speedLimitKph >= 20f) return cruise;
            return Mathf.Min(cruise, Mathf.Max(leg.speedLimitKph, 14f) / 3.6f);
        }

        private float speed;               // 輪型車目前車速（公尺／秒；負值為倒車）
        private Vector3 heading;           // 輪型車水平航向（獨立保存，不從貼地後的車身反推）
        private float reversingFor;        // 連續倒車秒數
        private bool leavingParking;
        private NavMeshObstacle obstacle;
        private MR2FLYVehiclePatrol patrol;
        /// <summary>由巡邏腳本駕駛（開場就有駕駛在巡邏的坦克）。</summary>
        private bool ExternallyDriven => patrol != null && patrol.enabled;

        private void SetPath(NavMeshPath path) => agent.SetPath(path);

        private void Update()
        {
            if (IsDestroyed) return;
            UpdateBoarding();
            AnimateOpenings();
            Sense();
            UpdateGunner();
            if (ExternallyDriven) { FollowExternalMotion(); return; }
            if (leavingParking) { LeaveParking(); return; }
            if (!agent.enabled || !agent.isOnNavMesh) { UpdateEngine(0); return; }

            if (driving && !halted)
            {
                CheckStuck();
                if (waitingBridge || (!agent.hasPath && !agent.pathPending))
                {
                    if (Time.time >= nextLegRetry) { nextLegRetry = Time.time + .5f; NextLeg(); }
                }
                else if (detouring && !agent.pathPending && agent.remainingDistance <= agent.radius + 1.5f) NextLeg();
                else if (!detouring && !agent.pathPending && LegDistance() <= (routeIndex == routeEnd ? agent.stoppingDistance + .5f : Mathf.Max(agent.radius * .7f + 1.5f, 6f)))
                {
                    routeIndex++;
                    if (routeIndex > routeEnd) Arrive();
                    else NextLeg();
                }
            }

            if (tracked) MoveTracked(); else MoveWheeled();
        }

        /// <summary>到目前路點的距離：導航剩餘距離與水平直線距離取小（路徑轉角多時 remainingDistance 會是無限大）。</summary>
        private float LegDistance()
        {
            Vector3 d = route[Mathf.Min(routeIndex, routeEnd)].position - transform.position; d.y = 0;
            return Mathf.Min(agent.remainingDistance, d.magnitude);
        }

        private void Arrive()
        {
            routeIndex = routeEnd + 1;
            driving = false;
            speed = 0;
            agent.isStopped = true;
            MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Brake, transform.position, .45f, engineMaxDistance);
            var done = arrived; arrived = null;
            done?.Invoke();
        }

        private bool PersonAhead()
        {
            foreach (var hit in Physics.OverlapSphere(transform.position + transform.forward * (halfLength + 2f) + Vector3.up, 1.6f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.GetComponentInParent<MR2FLYNpcDutyAgent>() != null && !hit.transform.IsChildOf(transform)) return true;
            return false;
        }

        private bool CloseToLeader() => Leader != null && !Leader.IsDestroyed && !IsSprinting &&
            Vector3.Distance(transform.position, Leader.transform.position) < LeaderSpacing &&
            Vector3.Dot(transform.forward, Leader.transform.position - transform.position) > 0;

        /// <summary>履帶車：沿導航代理移動，可原地轉向（大角度時先停下轉正）。</summary>
        private void MoveTracked()
        {
            Vector3 next = agent.nextPosition;
            Vector3 horizontal = new Vector3(next.x - previousPosition.x, 0, next.z - previousPosition.z);
            float maximum = agent.isStopped || halted ? 0 : SpeedLimit() * Time.deltaTime;
            if (horizontal.magnitude > maximum)
            {
                horizontal = horizontal.sqrMagnitude > 0 ? horizontal.normalized * maximum : Vector3.zero;
                next.x = previousPosition.x + horizontal.x;
                next.z = previousPosition.z + horizontal.z;
                agent.nextPosition = next;
            }
            next = GuardTraffic(previousPosition, next, Flat(transform.forward));
            bool hasGround = FitGround(next, out float groundY, out Vector3 groundNormal);
            if (hasGround) next.y = groundY;
            // 俯仰側傾每幀都貼合坡面（停車時也一樣）；航向在下面依行進方向轉
            transform.SetPositionAndRotation(next, OnSlope(Flat(transform.forward), hasGround ? groundNormal : Vector3.up));
            Vector3 movement = transform.position - previousPosition;
            previousPosition = transform.position;
            float distance = movement.magnitude;
            TravelledMeters += distance;
            float signed = distance * Mathf.Sign(Vector3.Dot(movement, transform.forward));

            Vector3 direction = agent.steeringTarget - transform.position;
            direction.y = 0;
            float targetSteer = 0;
            if (direction.sqrMagnitude > .02f && !halted && driving)
            {
                float angle = Vector3.SignedAngle(transform.forward, direction, Vector3.up);
                bool personAhead = false;
                if (!IsSprinting)
                    foreach (var hit in Physics.OverlapSphere(transform.position + transform.forward * (halfLength + 2f) + Vector3.up, 1.6f, ~0, QueryTriggerInteraction.Ignore))
                        if (hit.GetComponentInParent<MR2FLYNpcDutyAgent>() != null && !hit.transform.IsChildOf(transform)) { personAhead = true; break; }
                bool closeToLeader = Leader != null && !Leader.IsDestroyed && !IsSprinting &&
                    Vector3.Distance(transform.position, Leader.transform.position) < LeaderSpacing &&
                    Vector3.Dot(transform.forward, Leader.transform.position - transform.position) > 0;
                agent.isStopped = personAhead || closeToLeader || Mathf.Abs(angle) > 60f;
                DebugState = $"wp {routeIndex}/{routeEnd} 剩 {agent.remainingDistance:0.0} 角 {angle:0} 人 {personAhead} 前車 {closeToLeader} 等橋 {waitingBridge} 繞 {detouring} 速 {agent.speed:0.0} 路徑 {agent.pathStatus} 角點 {agent.path.corners.Length}";
                agent.speed = SpeedLimit() * Mathf.Lerp(.3f, 1f, Mathf.InverseLerp(70, 12, Mathf.Abs(angle)));
                agent.acceleration = IsSprinting ? 6f : 3f;
                Vector3 normal = hasGround ? groundNormal : Vector3.up;
                // 航向受轉速限制，俯仰側傾直接貼合坡面（坡度突變時車頭才不會插進坡裡）
                transform.rotation = OnSlope(Vector3.RotateTowards(Flat(transform.forward), direction.normalized, turnSpeed * Mathf.Deg2Rad * Time.deltaTime, 0), normal);
                targetSteer = Mathf.Clamp(angle, -maxSteerAngle, maxSteerAngle);
            }
            AnimateWheels(signed, targetSteer);
            UpdateEngine(Time.deltaTime > 0 ? distance / Time.deltaTime : 0);
        }

        /// <summary>
        /// 輪型車：導航代理決定沿路面往哪裡走（窄路、髮夾彎都過得去），車身航向則照自行車模型跟隨行進方向：
        /// 每走 d 公尺最多轉 d ÷ 最小迴轉半徑（弧度），所以一定要移動才轉得了彎，不會原地自轉；
        /// 行進方向在車身後方時就是倒車，車尾跟著行進方向轉（倒車迴轉）。前輪角由實際曲率換算。
        /// </summary>
        private void MoveWheeled()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            Vector3 position = transform.position;
            Vector3 fwd = Heading();
            bool moving = driving && !halted && !waitingBridge && agent.hasPath;
            bool personAhead = moving && !IsSprinting && PersonAhead();
            bool closeToLeader = moving && CloseToLeader();
            Vector3 toCorner = agent.steeringTarget - position; toCorner.y = 0;
            float alpha = toCorner.sqrMagnitude > .04f ? Vector3.SignedAngle(fwd, toCorner, Vector3.up) : 0;
            // 只依「路徑本身轉多急」減速（目前行進方向 vs 下一個轉角方向），不依車身是否對準，避免越慢越轉不過來
            Vector3 travel = agent.velocity; travel.y = 0;
            float bend = travel.sqrMagnitude > .25f && toCorner.sqrMagnitude > .04f ? Vector3.Angle(travel, toCorner) : 0;
            float corner = Mathf.Lerp(1f, .45f, Mathf.InverseLerp(20f, 90f, bend));
            agent.isStopped = !moving || personAhead || closeToLeader;
            // 倒車限速；煞車要夠力，否則高速時會衝過路點再倒車回來
            agent.speed = reversingFor > 0 ? Mathf.Min(3f, SpeedLimit()) : SpeedLimit() * corner;
            agent.acceleration = IsSprinting ? 9f : 7f;
            agent.angularSpeed = 0;

            Vector3 next = agent.nextPosition;
            Vector3 step = new Vector3(next.x - position.x, 0, next.z - position.z);
            float maximum = agent.isStopped ? 0 : SpeedLimit() * dt;
            if (step.magnitude > maximum)
            {
                step = step.sqrMagnitude > 0 ? step.normalized * maximum : Vector3.zero;
                next.x = position.x + step.x; next.z = position.z + step.z;
                agent.nextPosition = next;
            }
            next = GuardTraffic(position, next, fwd);
            step = new Vector3(next.x - position.x, 0, next.z - position.z);
            float distance = step.magnitude;
            bool backwards = distance > 1e-4f && Vector3.Dot(step, fwd) < -.2f * distance;
            reversingFor = backwards ? reversingFor + dt : 0;
            // 短暫倒車：車尾跟著行進方向（倒車迴轉）；倒了 4 秒還在倒：邊退邊把車頭轉向行進方向，不會一路倒著開
            bool reversing = backwards && reversingFor < 4f;
            if (distance > 1e-4f)
            {
                Vector3 want = reversing ? -step.normalized : step.normalized;
                float turnRadius = wheelbase / Mathf.Tan(maxSteerAngle * Mathf.Deg2Rad);
                float maxTurn = distance / Mathf.Max(.5f, turnRadius) * Mathf.Rad2Deg;
                float signedTurn = Mathf.Clamp(Vector3.SignedAngle(fwd, want, Vector3.up), -maxTurn, maxTurn);
                heading = Quaternion.AngleAxis(signedTurn, Vector3.up) * fwd;
                // 前輪角＝實際曲率換算（倒車時方向盤反打）
                float curvature = signedTurn * Mathf.Deg2Rad / distance;
                float wheelAngle = Mathf.Atan(wheelbase * curvature) * Mathf.Rad2Deg * (reversing ? -1f : 1f);
                steer = Mathf.MoveTowards(steer, Mathf.Clamp(wheelAngle, -maxSteerAngle, maxSteerAngle), steerRate * dt);
            }
            speed = distance / dt * (reversing ? -1f : 1f);
            bool hasGround = FitGround(next, out float groundY, out Vector3 groundNormal);
            if (hasGround) next.y = groundY;
            Vector3 normal = hasGround ? groundNormal : Vector3.up;
            transform.SetPositionAndRotation(next, OnSlope(heading, normal));
            previousPosition = transform.position;
            TravelledMeters += distance;
            DebugState = $"wp {routeIndex}/{routeEnd} 剩 {agent.remainingDistance:0.0} 角 {alpha:0} 輪 {steer:0} 速 {speed:0.0} 倒車 {reversing} 人 {personAhead} 前車 {closeToLeader} 等橋 {waitingBridge} 繞 {detouring}";
            AnimateWheels(distance * Mathf.Sign(speed == 0 ? 1 : speed), steer);
            UpdateEngine(Mathf.Abs(speed));
        }

        /// <summary>停放的車：低速開往最近的路面（輪型車照樣只能靠前輪轉向／倒車），上了路面才交給導航。</summary>
        private void LeaveParking()
        {
            if (NavMesh.SamplePosition(transform.position, out var here, 1.2f, Filter))
            {
                leavingParking = false;
                agent.enabled = true;
                agent.Warp(here.position);
                previousPosition = transform.position;
                NextLeg();
                return;
            }
            if (!NavMesh.SamplePosition(transform.position, out var exit, 30f, Filter)) { UpdateEngine(0); return; }
            float dt = Time.deltaTime;
            Vector3 fwd = Heading();
            Vector3 to = exit.position - transform.position; to.y = 0;
            float alpha = Vector3.SignedAngle(fwd, to, Vector3.up);
            Vector3 newForward = fwd;
            float move;
            if (tracked)
            {
                newForward = Vector3.RotateTowards(fwd, to.normalized, turnSpeed * Mathf.Deg2Rad * dt, 0);
                move = Mathf.Abs(alpha) < 30f ? parkingSpeed : 0;
            }
            else
            {
                bool back = Mathf.Abs(alpha) > 100f;
                steer = Mathf.MoveTowards(steer, Mathf.Clamp(back ? -Mathf.Sign(alpha) * maxSteerAngle : alpha, -maxSteerAngle, maxSteerAngle), steerRate * dt);
                move = back ? -parkingSpeed : parkingSpeed;
                newForward = Quaternion.AngleAxis(move / Mathf.Max(.5f, wheelbase) * Mathf.Tan(steer * Mathf.Deg2Rad) * Mathf.Rad2Deg * dt, Vector3.up) * fwd;
            }
            Vector3 next = transform.position + newForward * move * dt;
            if (MR2FLYVehicleTraffic.Blocks(this, next, newForward, out _)) { UpdateEngine(0); return; }   // 旁邊停的車還沒讓開：等
            heading = newForward;
            bool hasGround = FitGround(next, out float groundY, out Vector3 normal);
            if (hasGround) next.y = groundY; else normal = Vector3.up;
            transform.SetPositionAndRotation(next, OnSlope(newForward, normal));
            Vector3 movement = transform.position - previousPosition;
            previousPosition = transform.position;
            AnimateWheels(movement.magnitude * Mathf.Sign(move), steer);
            UpdateEngine(Mathf.Abs(move));
        }

        private float trafficSince = -1f;
        /// <summary>被其他載具擋住的次數（驗證用）。</summary>
        public int TrafficYields { get; private set; }

        /// <summary>
        /// 載具間防穿模：這一步會撞進其他車就留在原地（導航代理也拉回來）；
        /// 被擋超過 <see cref="MR2FLYVehicleTraffic.YieldAfter"/> 秒且該由自己讓，就往側邊繞開再接回原路線。
        /// </summary>
        private Vector3 GuardTraffic(Vector3 current, Vector3 next, Vector3 forward)
        {
            Vector3 delta = next - current; delta.y = 0;
            if (delta.sqrMagnitude < 1e-8f || !MR2FLYVehicleTraffic.Blocks(this, next, forward, out var blocker))
            {
                if (delta.sqrMagnitude > 1e-6f) trafficSince = -1f;
                return next;
            }
            next.x = current.x; next.z = current.z;
            if (agent.enabled && agent.isOnNavMesh) { agent.nextPosition = next; agent.velocity = Vector3.zero; }
            if (trafficSince < 0) trafficSince = Time.time;
            if (Time.time - trafficSince > MR2FLYVehicleTraffic.YieldAfter && driving && !halted && MR2FLYVehicleTraffic.ShouldYield(this, blocker))
            {
                trafficSince = Time.time;   // 讓道失敗也等一段時間再試，不要每幀計算路徑
                if (MR2FLYVehicleTraffic.SideSpot(this, agent, forward, out var spot))
                {
                    var path = new NavMeshPath();
                    if (agent.CalculatePath(spot, path))
                    {
                        agent.isStopped = false;
                        agent.autoBraking = false;
                        SetPath(path);
                        detouring = true;   // 到了繞行點會自動 NextLeg 接回原路線
                        Detours++; TrafficYields++;
                    }
                }
            }
            return next;
        }

        /// <summary>巡邏腳本在開車：只跟著位移更新引擎聲。</summary>
        private void FollowExternalMotion()
        {
            Vector3 movement = transform.position - previousPosition;
            previousPosition = transform.position;
            UpdateEngine(Time.deltaTime > 0 ? movement.magnitude / Time.deltaTime : 0);
        }

        /// <summary>保存的航向；車身被外力轉過（生成、爆炸彈跳、回放）時才重新取車身方向。</summary>
        private Vector3 Heading()
        {
            Vector3 body = Flat(transform.forward);
            if (heading.sqrMagnitude < .5f || Vector3.Angle(heading, body) > 20f) heading = body;
            return heading;
        }

        /// <summary>貼坡面的車身姿態，水平航向保持不變（直接投影到坡面會讓航向偏掉）。</summary>
        private static Quaternion OnSlope(Vector3 flatHeading, Vector3 normal)
        {
            Vector3 forward = flatHeading - Vector3.up * (Vector3.Dot(normal, flatHeading) / Mathf.Max(normal.y, .3f));
            return Quaternion.LookRotation(forward, normal);
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        private void AnimateWheels(float signedDistance, float targetSteer)
        {
            steer = Mathf.MoveTowards(steer, targetSteer, 60f * Time.deltaTime);
            bool frontSpun = false;
            foreach (var wheel in wheels)
            {
                if (wheel == null) continue;
                var mesh = wheel.GetComponentInChildren<MeshFilter>();
                float diameter = mesh != null ? mesh.sharedMesh.bounds.size.y * wheel.lossyScale.y : 1f;
                float spin = signedDistance / (Mathf.PI * Mathf.Max(.2f, diameter)) * 360f;
                bool front = !tracked && (wheel.name.Contains("FL") || wheel.name.Contains("FR"));
                if (front)
                {
                    if (!frontSpun) { wheelSpin = Mathf.Repeat(wheelSpin + spin, 360f); frontSpun = true; }
                    wheel.localRotation = rest[wheel] * Quaternion.AngleAxis(steer, Vector3.up) * Quaternion.AngleAxis(wheelSpin, Vector3.right);
                }
                else wheel.Rotate(Vector3.right, spin, Space.Self);
            }
            if (tracks.Length == 0) return;
            trackOffset = Mathf.Repeat(trackOffset + signedDistance * .22f, 1f);
            foreach (var track in tracks)
            {
                if (track == null || track.sharedMaterial == null) continue;
                var material = track.sharedMaterial;
                Vector2 scale = material.GetTextureScale("_BaseMap"), offset = material.GetTextureOffset("_BaseMap");
                track.GetPropertyBlock(properties);
                properties.SetVector("_BaseMap_ST", new Vector4(scale.x, scale.y, offset.x + trackOffset, offset.y));
                track.SetPropertyBlock(properties);
            }
        }

        private void UpdateEngine(float speed)
        {
            if (engineSource == null) return;
            bool running = HasCrew;
            float load = Mathf.Clamp01(speed / (cruiseSpeedKph / 3.6f * sprintMultiplier));
            float pitch = (tracked ? .75f : .85f) + load * (tracked ? .45f : .75f);
            engineSource.pitch = Mathf.MoveTowards(engineSource.pitch, pitch, Time.deltaTime * .8f);
            engineSource.volume = Mathf.MoveTowards(engineSource.volume, running ? engineVolume * (.55f + .45f * load) : 0, Time.deltaTime);
            if (running && !engineSource.isPlaying) engineSource.Play();
            else if (!running && engineSource.isPlaying && engineSource.volume <= 0) engineSource.Stop();
        }

        // ───────────────────────── 車門 ─────────────────────────

        /// <summary>打開車門或尾門，seconds 秒後自動關上。</summary>
        public void Open(Transform part, float seconds)
        {
            if (part == null || !openTarget.ContainsKey(part)) return;
            if (openTarget[part] < 1) MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Door, part.position, doorVolume * .7f, engineMaxDistance);
            openTarget[part] = 1;
            StartCoroutine(CloseLater(part, seconds));
        }

        private IEnumerator CloseLater(Transform part, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (IsDestroyed || part == tailgate && Abandoned) yield break;
            if (openTarget[part] > 0) MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Door, part.position, doorVolume, engineMaxDistance);
            openTarget[part] = 0;
        }

        private void AnimateOpenings()
        {
            foreach (var part in openTarget.Keys)
            {
                float amount = Mathf.MoveTowards(openAmount[part], openTarget[part], Time.deltaTime / doorSeconds);
                if (Mathf.Approximately(amount, openAmount[part])) continue;
                openAmount[part] = amount;
                float eased = Mathf.SmoothStep(0, 1, amount);
                bool gate = part == tailgate;
                part.localRotation = rest[part] * Quaternion.AngleAxis(openSign[part] * eased * (gate ? tailgateOpenAngle : doorOpenAngle), gate ? Vector3.right : Vector3.up);
            }
        }

        // ───────────────────────── 偵測與反應 ─────────────────────────

        public bool HasCrew { get { foreach (var s in seatList) if (s.occupant != null && !s.occupant.IsDead) return true; return false; } }

        private float sightEvidence, lastSeen = -100f;
        /// <summary>乘員自己親眼看到無人機（最近 2 秒內）；開火一定要自己看得到。</summary>
        public bool HasVisual => Time.time - lastSeen < 2f;
        public bool OpenTop => openTop || GunnerSeat != null;
        /// <summary>乘員最後一次親眼看到無人機的位置與時間。</summary>
        public Vector3 LastSeenPosition { get; private set; }
        public float LastSeenTime => lastSeen;

        /// <summary>
        /// 乘員感知：視線要在視野內（車廂只看前方兩側、封閉車頂看不到高空）、不被地形物體或樹冠擋住，
        /// 而且要持續看到一段時間才確認（越遠越久）；引擎聲中只聽得到很近的無人機。
        /// </summary>
        private void Sense()
        {
            if (mission == null || !mission.IsActive || Time.time < nextSense || !HasCrew) return;
            nextSense = Time.time + .3f;
            var drone = mission.Drone;
            if (drone == null || !drone.isActiveAndEnabled || !drone.IsFlying) { sightEvidence = 0; return; }
            Vector3 eye = transform.position + transform.up * 2.4f;
            Vector3 to = drone.transform.position - eye;
            float distance = to.magnitude;
            Vector3 flat = new Vector3(to.x, 0, to.z);
            float elevation = Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg;
            bool lookout = OpenTop;
            bool inView = lookout || Vector3.Angle(Flat(transform.forward), flat) <= viewHalfAngle;
            if (!lookout && elevation > cabMaxElevation) inView = false;
            bool visible = distance <= detectionRange && inView && ClearSight(eye, drone.transform.position) && !MR2FLYTreeCover.Blocks(eye, drone.transform.position);
            // 越遠越難認出（最遠處要盯三倍時間）；俯衝中體積變大、聲音變大，較快發現
            float need = confirmSeconds * Mathf.Lerp(1f, 3f, distance / detectionRange) * (drone.IsStrikeMode ? .5f : 1f);
            sightEvidence = visible ? sightEvidence + .3f : Mathf.Max(0, sightEvidence - .6f);
            bool seen = visible && sightEvidence >= need;
            if (seen) { lastSeen = Time.time; LastSeenPosition = drone.transform.position; }
            bool moving = IsDriving || ExternallyDriven;
            bool heard = distance <= hearingRange * (moving ? 1f : 2f) * (drone.IsStrikeMode ? 2f : 1f);
            if (seen || heard) LastContact = Time.time;
            if (!IsAlerted)
            {
                if (!seen && !heard) { alertAt = -1; return; }
                if (alertAt < 0) alertAt = Time.time + reactionDelay;
                if (Time.time >= alertAt) Alert(true);
            }
        }

        /// <summary>乘員最後一次看到或聽到無人機的時間。</summary>
        public float LastContact { get; private set; } = -100f;

        /// <summary>進入警戒（機槍手與主砲可以開火）；spotted＝自己發現，會觸發 Alerted 讓小隊開會決定怎麼應對。</summary>
        public void Alert(bool spotted)
        {
            if (IsAlerted || IsDestroyed) return;
            IsAlerted = true;
            if (spotted) Alerted?.Invoke(this);
        }

        private bool ClearSight(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            foreach (var hit in Physics.RaycastAll(from, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(mission.Drone.transform)) continue;
                if (hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() != null) continue;
                return false;
            }
            return true;
        }

        private SeatSlot GunnerSeat { get { foreach (var s in seatList) if (s.gunner && s.occupant != null && !s.occupant.IsDead) return s; return null; } }

        private void UpdateGunner()
        {
            IsFiring = false;
            if (!IsAlerted || HoldFire || mission == null || !mission.IsActive) return;
            var drone = mission.Drone;
            if (!drone.isActiveAndEnabled || !drone.IsFlying) return;
            if (tracked) { TankMachineGun(drone); return; }
            var gunnerSeat = GunnerSeat;
            if (gunnerSeat == null) return;
            Vector3 origin = muzzle != null ? muzzle.position : gun != null ? gun.position + gun.forward * 1.1f : transform.position + transform.up * 3.2f;
            Vector3 aim = drone.transform.position - origin;
            if (turret != null)
            {
                float yaw = Vector3.SignedAngle(transform.forward, Vector3.ProjectOnPlane(aim, transform.up), transform.up);
                Quaternion target = rest[turret] * Quaternion.AngleAxis(yaw, Vector3.up);
                turret.localRotation = Quaternion.RotateTowards(turret.localRotation, target, turretSpeed * Time.deltaTime);
            }
            if (gun != null)
            {
                float pitch = Mathf.Clamp(Vector3.Angle(Vector3.ProjectOnPlane(aim, transform.up), aim) * Mathf.Sign(Vector3.Dot(aim, transform.up)), -10f, 70f);
                gun.localRotation = Quaternion.RotateTowards(gun.localRotation, rest[gun] * Quaternion.AngleAxis(-pitch, Vector3.right), 90f * Time.deltaTime);
            }
            float distance = aim.magnitude;
            gunnerSeat.occupant.SetRidePose(distance <= fireRange && HasVisual ? "Shoot" : "Aim");
            if (!HasVisual || distance > fireRange || Time.time < nextBurst) return;   // 自己沒看到就不開火
            Vector3 barrel = gun != null ? gun.forward : aim.normalized;
            if (turret != null && Vector3.Angle(barrel, aim) > 12f) return;   // 還沒轉到位
            if (!ClearSight(origin, drone.transform.position)) return;
            Burst(origin, drone);
        }

        /// <summary>坦克機槍：模型上有同軸機槍（砲塔對準才射）或車身機槍（只能射前方低仰角）才開火；沒有機槍的坦克不射子彈。</summary>
        private void TankMachineGun(MR2FLYDroneController drone)
        {
            var cannon = GetComponent<MR2FLYTankCannon>();
            if (cannon == null || !HasVisual || Time.time < nextBurst) return;
            if (Vector3.Distance(transform.position, drone.transform.position) > fireRange) return;
            if (!cannon.TryMachineGun(drone.transform.position, out Vector3 origin)) return;
            if (!ClearSight(origin, drone.transform.position)) return;
            Burst(origin, drone);
        }

        private void Burst(Vector3 origin, MR2FLYDroneController drone)
        {
            nextBurst = Time.time + fireInterval;
            IsFiring = true;
            Bursts++;
            bool hit = mission.TryHitDrone(origin, hitChance, fireRange);
            MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.MachineGun, origin, gunVolume, 220f);
            var tracer = new GameObject("Vehicle MG Tracer").AddComponent<LineRenderer>();
            tracer.sharedMaterial = mission.WarningShotMaterial;
            tracer.startWidth = .06f; tracer.endWidth = .015f; tracer.positionCount = 2;
            tracer.SetPosition(0, origin);
            tracer.SetPosition(1, drone.transform.position + (hit ? Vector3.zero : UnityEngine.Random.insideUnitSphere * 3f));
            Destroy(tracer.gameObject, .06f);
        }

        // ───────────────────────── 摧毀 ─────────────────────────

        /// <summary>撞擊點是否會摧毀此車（以車體外框最近點計算）。</summary>
        public bool WouldBeDestroyed(Vector3 impact)
        {
            if (IsDestroyed) return false;
            var box = GetComponent<BoxCollider>();
            Vector3 closest = box != null && box.enabled ? box.ClosestPoint(impact) : transform.position;
            return Vector3.Distance(closest, impact) <= Mathf.Max(1.5f, destroyRadius * .35f) || Vector3.Distance(transform.position, impact) <= destroyRadius;
        }

        /// <summary>乘員是否在撞擊時陣亡：車被摧毀，或坐在無遮蔽座位（後斗、機槍手）且在爆炸半徑內。</summary>
        public bool OccupantDies(MR2FLYNpcDutyAgent npc, Vector3 impact, float explosionRadius, bool vehicleDestroyed)
        {
            if (vehicleDestroyed) return true;
            foreach (var s in seatList)
                if (s.occupant == npc) return !tracked && !s.cab && Vector3.Distance(npc.transform.position, impact) <= explosionRadius;
            return false;
        }

        /// <summary>實際炸毀：爆炸、燒焦、殘骸起火、乘員死亡、機槍塔被掀飛。</summary>
        public void Explode(Vector3 blast, float power)
        {
            if (IsDestroyed) return;
            IsDestroyed = true;
            driving = false;
            StopAllCoroutines();
            leavingParking = false;
            foreach (var bridge in FindObjectsByType<MR2FLYBridgeTraffic>(FindObjectsSortMode.None)) bridge.Release(this);
            if (agent.enabled && agent.isOnNavMesh) agent.isStopped = true;
            agent.enabled = false;
            if (patrol != null) patrol.enabled = false;
            if (obstacle != null) obstacle.enabled = true;     // 殘骸留在原地擋路
            if (engineSource != null) engineSource.Stop();
            var cannon = GetComponent<MR2FLYTankCannon>();
            if (cannon != null) cannon.enabled = false;
            foreach (var seat in seatList)
            {
                if (seat.occupant != null)
                {
                    if (hideOccupants) SetVisible(seat.occupant, true);
                    seat.occupant.KillInVehicle(blast, power * 1.2f, destroyRadius * 2f);
                }
                seat.occupant = null;
            }
            // 零件飛散：機槍塔／主砲塔、部分車輪、車門、尾門
            var parts = new List<Transform>();
            if (turret != null) parts.Add(turret);
            if (cannon != null && cannon.Turret != null) parts.Add(cannon.Turret);
            var spare = new List<Transform>(wheels);
            for (int i = 0; i < flyingWheels && spare.Count > 0; i++)
            {
                int k = UnityEngine.Random.Range(0, spare.Count);
                parts.Add(spare[k]); spare.RemoveAt(k);
            }
            foreach (var door in doors) if (door != null && UnityEngine.Random.value < .6f) parts.Add(door);
            if (tailgate != null && UnityEngine.Random.value < .5f) parts.Add(tailgate);
            MR2FLYVehicleWreck.Blow(transform, blast, power, parts, wreckFire, wreckDarkness, debrisCount);
            StartCoroutine(BlastHop(blast));
        }

        private IEnumerator BlastHop(Vector3 blast)
        {
            Vector3 start = transform.position;
            Quaternion startRotation = transform.rotation;
            Vector3 away = transform.position - blast; away.y = 0;
            Vector3 axis = Vector3.Cross(Vector3.up, away.sqrMagnitude > .01f ? away.normalized : transform.forward);
            for (float t = 0; t < .9f; t += Time.deltaTime)
            {
                float k = t / .9f;
                float lift = Mathf.Sin(k * Mathf.PI) * 1.1f;
                float tilt = Mathf.Sin(k * Mathf.PI) * 14f;
                transform.SetPositionAndRotation(start + Vector3.up * lift, Quaternion.AngleAxis(tilt, axis) * startRotation);
                yield return null;
            }
            transform.SetPositionAndRotation(start, Quaternion.AngleAxis(3f, axis) * startRotation);
        }

        // ───────────────────────── 貼地（與坦克巡邏相同） ─────────────────────────

        private bool SurfaceAt(Vector3 p, out float y, out Vector3 normal)
        {
            RaycastHit? ground = null;
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 12f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<NavMeshAgent>() != null || hit.transform.IsChildOf(transform)) continue;
                var surface = hit.collider.GetComponent<Unity.AI.Navigation.NavMeshModifier>();
                if (!(hit.collider is TerrainCollider) && (surface == null || !surface.overrideArea || surface.area != 0)) continue;
                if (!ground.HasValue || hit.distance < ground.Value.distance) ground = hit;
            }
            y = ground.HasValue ? GroundHeight(ground.Value) : 0;
            normal = ground.HasValue ? ground.Value.normal : Vector3.up;
            return ground.HasValue;
        }

        /// <summary>命中地形時取地形本身的高度：地形樹的碰撞體也回報為 TerrainCollider，打到樹幹會被當成地面。</summary>
        public static float GroundHeight(RaycastHit hit)
        {
            if (hit.collider is TerrainCollider && hit.collider.TryGetComponent<Terrain>(out var terrain))
                return terrain.SampleHeight(hit.point) + terrain.transform.position.y;
            return hit.point.y;
        }

        /// <summary>
        /// 車底貼地：沿車身全長取 5 排、全寬取 3 列量地面（坡面彎曲處 3 排會漏掉中間隆起），以前後、左右擬合坡面決定俯仰側傾，
        /// 再把車抬到沒有任何一點陷進地面（坡頂、坑洞處也不會讓車底插進土裡）。
        /// </summary>
        private bool FitGround(Vector3 p, out float y, out Vector3 normal)
        {
            if (!SurfaceAt(p, out float center, out normal)) { y = 0; return false; }
            Vector3 fwd = Flat(transform.forward);
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 mid = p + fwd * footprintCenterZ;
            float H(Vector3 q) => SurfaceAt(q, out float h, out _) ? h : center;
            float length = halfLength / .85f, width = halfWidth / .85f;   // 量到車體外緣
            var samples = new Vector3[15];
            for (int i = 0; i < 5; i++)
                for (int k = 0; k < 3; k++)
                {
                    Vector3 q = mid + fwd * (length * (i - 2) * .5f) + right * (width * (k - 1));
                    q.y = H(q);
                    samples[i * 3 + k] = q;
                }
            Vector3 front = (samples[12] + samples[13] + samples[14]) / 3f, back = (samples[0] + samples[1] + samples[2]) / 3f;
            Vector3 r = (samples[2] + samples[8] + samples[14]) / 3f, l = (samples[0] + samples[6] + samples[12]) / 3f;
            Vector3 fitted = Vector3.Cross(front - back, r - l).normalized;
            if (fitted.y < 0) fitted = -fitted;
            if (fitted.y > .5f) normal = fitted;
            y = (front.y + back.y) * .5f;
            foreach (var q in samples)
            {
                Vector3 offset = q - p; offset.y = 0;
                float planeAt = y - (normal.x * offset.x + normal.z * offset.z) / Mathf.Max(normal.y, .5f);
                if (q.y > planeAt) y += q.y - planeAt;
            }
            return true;
        }
    }
}
