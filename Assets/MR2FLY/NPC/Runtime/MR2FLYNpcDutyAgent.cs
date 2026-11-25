using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    public enum NpcDuty { Guard, Patrol, Logistics, Rest }

    /// <summary>
    /// NPC 的身體與平時作息。平時以 Utility AI 評分：依職業、體力、社交需求、距離與活動點空位，
    /// 從所屬營地的共用活動點中選出當下最想做的事（站哨、巡邏、搬運、工作、訓練、聊天、休息）。
    /// 遇到威脅時由 MR2FLYNpcAwareness 接手。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class MR2FLYNpcDutyAgent : MonoBehaviour
    {
        private enum Phase { Choosing, Travelling, Performing }

        [Tooltip("戰場名冊中的固定識別碼，不以名字或服裝判斷任務目標。")]
        [SerializeField] private string npcId;
        [Tooltip("職業：守衛（持槍士兵）、巡邏、補給或後勤休息人員；決定各活動的偏好。")]
        [SerializeField] private NpcDuty duty;
        [Tooltip("所屬營地編號，只使用同營地的活動點；-1 表示沒有營地，改走下方備用路點。")]
        [SerializeField] private int camp = -1;
        [Tooltip("沒有營地活動點時的備用巡迴路點（例如任務目標）；每個點必須位於人形導航區。")]
        [SerializeField] private Transform[] dutyPoints;
        [Tooltip("角色人形骨架上的 Animator，使用無 Root Motion 的重定向動畫。")]
        [SerializeField] private Animator animator;
        [Tooltip("平時步行速度，單位為公尺／秒。")]
        [Min(0.1f)] [SerializeField] private float walkSpeed = 1.7f;
        [Tooltip("備用路點模式下，每次到點停留的最短及最長秒數。")]
        [SerializeField] private Vector2 workSeconds = new Vector2(4f, 8f);
        [Tooltip("搬運時拿在手上的箱子；只有搬運途中顯示，不參與碰撞。沒有箱子的人不會選擇搬運。")]
        [SerializeField] private GameObject carriedProp;
        [Tooltip("聊天時每人輪流說話的秒數。")]
        [Min(1f)] [SerializeField] private float speakingTurnSeconds = 3f;
        [Tooltip("工作、巡邏、搬運、訓練時每秒消耗的體力（0~1）；體力越低越想休息。")]
        [Range(0f, .1f)] [SerializeField] private float energyDrain = .012f;
        [Tooltip("休息時每秒恢復的體力（0~1）。")]
        [Range(0f, .2f)] [SerializeField] private float energyRecovery = .05f;
        [Tooltip("每秒累積的孤單感（0~1）；越孤單越想去找人聊天。")]
        [Range(0f, .1f)] [SerializeField] private float socialDrain = .008f;
        [Tooltip("聊天時每秒滿足的社交需求（0~1）。")]
        [Range(0f, .2f)] [SerializeField] private float socialRecovery = .06f;
        [Tooltip("連續巡邏幾個巡邏點後重新思考要做什麼。")]
        [Min(1)] [SerializeField] private int patrolLegs = 3;

        // 職業 × 活動的偏好（列：Guard, Patrol, Logistics, Rest；欄：NpcActivity 順序）。
        private static readonly float[,] Affinity =
        {
            //  Guard Patrol Haul  Work  Train Chat  Rest
            {   1.0f, .55f,  0f,   .1f,  .7f,  .45f, .5f  },
            {   .5f,  1.0f,  .1f,  .2f,  .6f,  .45f, .5f  },
            {   0f,   .1f,   1.0f, .8f,  .15f, .5f,  .55f },
            {   0f,   .1f,   .45f, .6f,  .25f, .9f,  .9f  },
        };

        private NavMeshAgent agent;
        private int nextPoint;
        private float workUntil;
        private string animationState;
        private bool working;
        private Quaternion arrivalRotation;
        private bool threatened;
        private Phase phase;
        private MR2FLYActivitySpot spot, lastSpot;
        private NpcActivity activity;
        private bool hasActivity, carrying, delivering, pickingUp, conversing;
        private int legsWalked;
        private string variant;
        private float variantUntil;

        /// <summary>從活動點提供的動作中挑一個，每隔幾秒換另一個，避免大家都做同一個動作。</summary>
        private string Variant(string fallback, float minSeconds = 6f, float maxSeconds = 12f)
        {
            var options = spot != null ? spot.Animations : null;
            if (options == null || options.Length == 0) return fallback;
            if (variant == null || Time.time >= variantUntil)
            {
                int index = Random.Range(0, options.Length);
                if (options.Length > 1 && options[index] == variant) index = (index + 1) % options.Length;
                variant = HasState(options[index]) ? options[index] : fallback;
                variantUntil = Time.time + Random.Range(minSeconds, maxSeconds);
            }
            return variant;
        }

        private bool HasState(string state) => animator != null && animator.HasState(0, Animator.StringToHash(state));
        private float energy, social, decideAt, trainingMoveAt, aloneSince;
        private Vector3 previousPosition;
        private int movingPriority = 50;
        private MR2FLYNpcHandProps handProps;
        private bool isStationary;

        public string NpcId => npcId;
        public NpcDuty Duty => duty;
        public int Camp => camp;
        public bool IsArmed => duty == NpcDuty.Guard || IsCarryingRifle;
        /// <summary>從武器架拿了步槍（守衛本身的槍不算）。</summary>
        public bool IsCarryingRifle => handProps != null && handProps.HasRifle;
        public string MapAnimation(string state) => handProps != null ? handProps.MapState(state) : state;
        public int CompletedVisits { get; private set; }
        public bool IsWorking => working;
        public float TravelledMeters { get; private set; }
        public bool IsDead { get; private set; }
        public bool IsConversing => conversing;
        public int ConversationsStarted { get; private set; }
        public bool IsThreatened => threatened;
        public float Energy => energy;
        public float Social => social;
        public bool HasActivity => hasActivity && !threatened;
        public NpcActivity CurrentActivity => activity;
        public MR2FLYActivitySpot CurrentSpot => spot;
        public int ActivitiesCompleted { get; private set; }
        public bool IsCarrying => carrying;
        /// <summary>有可搬運的箱子道具（徒步運補任務用）。</summary>
        public bool HasCarryProp => carriedProp != null;
        public Animator Animator => animator;

        /// <summary>給無人機光學標籤顯示的中文狀態。</summary>
        public string ActivityLabel
        {
            get
            {
                if (IsDead) return "倒地";
                if (threatened) return "警戒中";
                if (conversing) return "交談中";
                if (!hasActivity) return working ? "執勤" : "移動中";
                if (phase == Phase.Travelling) return activity == NpcActivity.Haul && carrying ? "搬運中" : activity == NpcActivity.Patrol ? "巡邏中" : "移動中";
                switch (activity)
                {
                    case NpcActivity.Guard: return "站哨";
                    case NpcActivity.Patrol: return "巡邏中";
                    case NpcActivity.Haul: return "裝卸貨物";
                    case NpcActivity.Work: return "工作中";
                    case NpcActivity.Train: return IsArmed ? "射擊訓練" : "體能訓練";
                    case NpcActivity.Chat: return "等人聊天";
                    default: return "休息中";
                }
            }
        }

        public void SetThreatened(bool value)
        {
            if (value == threatened) return;
            threatened = value;
            if (value)
            {
                ReleaseSpot();
                DropCarriedCrate();
                carrying = delivering = pickingUp = conversing = false;
                hasActivity = false;
                errandActive = false;
            }
            else
            {
                phase = Phase.Choosing;
                decideAt = Time.time + Random.Range(.5f, 2f);
                working = true; workUntil = Time.time; animationState = null;
                // 任務命令中受驚：警戒解除後繼續走向命令目的地
                if (ordered && !orderArrived) MoveTo(orderPoint, orderSpeed);
            }
            if (carriedProp != null) carriedProp.SetActive(false);
        }

        public void ConfigureDeployment(string id, Transform[] points)
        {
            npcId = id;
            duty = NpcDuty.Patrol;
            camp = -1;
            dutyPoints = points;
            if (carriedProp != null) carriedProp.SetActive(false);
            carriedProp = null;
        }

        public void ConfigureDuty(string id, NpcDuty role, Transform[] points)
        {
            npcId = id;
            duty = role;
            dutyPoints = points;
        }

        public void ConfigureCamp(int campIndex) { camp = campIndex; }

        /// <summary>搬運途中受驚或倒下：箱子掉在腳邊，留在地上。</summary>
        private void DropCarriedCrate()
        {
            if (!carrying || carriedProp == null) return;
            var dropped = Instantiate(carriedProp, carriedProp.transform.position, Quaternion.Euler(0, transform.eulerAngles.y + Random.Range(-25f, 25f), 0));
            dropped.name = "Dropped Supply Crate";
            dropped.transform.localScale = carriedProp.transform.lossyScale;
            var bounds = new Bounds(dropped.transform.position, Vector3.zero);
            foreach (var r in dropped.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            dropped.transform.position = transform.position + transform.forward * .45f + Vector3.up * (dropped.transform.position.y - bounds.min.y);
            dropped.SetActive(true);
            carriedProp.SetActive(false);
            carrying = false;
            CratesDropped++;
        }

        public int CratesDropped { get; private set; }

        /// <summary>死亡。有爆炸位置時以物理布偶拋飛（沒有布偶元件時播死亡動畫）。</summary>
        public void Kill(Vector3? blast = null, float power = 8f, float radius = 15f)
        {
            if (IsDead) return;
            DropCarriedCrate();
            ReleaseSpot();
            conversing = false;
            IsDead = true;
            var sense = GetComponent<MR2FLYNpcAwareness>();
            if (sense != null) sense.HideAlert();   // 死亡後頭上不再留「敵機！」等字
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            if (carriedProp != null) carriedProp.SetActive(false);
            foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
            var ragdoll = GetComponent<MR2FLYNpcRagdoll>();
            if (blast.HasValue && ragdoll != null && ragdoll.Die(blast.Value, power, radius)) { enabled = false; return; }
            animator.speed = 1f;
            animator.CrossFadeInFixedTime("Death", 0.12f);
            enabled = false;
        }

        /// <summary>被爆炸震倒：倒地後自行起身。</summary>
        public bool KnockDown(Vector3 blast, float power, float radius)
        {
            if (IsDead) return false;
            var ragdoll = GetComponent<MR2FLYNpcRagdoll>();
            if (ragdoll == null) return false;
            DropCarriedCrate();
            StandUp();
            animationState = null;
            return ragdoll.Knockdown(blast, power, radius);
        }

        /// <summary>回放時依記錄顯示手上的步槍與箱子。</summary>
        public void SetReplayProps(bool rifle, bool crate)
        {
            if (handProps == null && animator != null) handProps = animator.GetComponent<MR2FLYNpcHandProps>();
            if (handProps != null) handProps.HasRifle = rifle;
            if (carriedProp != null && carriedProp.activeSelf != crate) carriedProp.SetActive(crate);
        }

        /// <summary>倒地（布偶）期間暫停作息與反應。</summary>
        public bool Suspended => ragdollRef != null && ragdollRef.IsRagdoll;
        private MR2FLYNpcRagdoll ragdollRef;

        private void Start()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.speed = walkSpeed;
            // 高度改由 MR2FLYNpcGrounding 依實際地面逐幀貼地，固定的 baseOffset 會讓人在坡上浮空或陷地。
            agent.baseOffset = 0;
            // 走動中的人優先權落在 30~70，彼此仍會錯開讓路；站著的人一律 5（不被推）。
            movingPriority = Mathf.Clamp(agent.avoidancePriority, 30, 70);
            agent.avoidancePriority = movingPriority;
            if (animator != null && animator.GetComponent<MR2FLYNpcGrounding>() == null) animator.gameObject.AddComponent<MR2FLYNpcGrounding>();
            if (riding != null && animator != null)   // 生成當下就坐上車：剛加的貼地要立刻關掉，否則會把模型往車底地面拉
            {
                var fit = animator.GetComponent<MR2FLYNpcGrounding>();
                fit.FootIkEnabled = false; fit.enabled = false;
            }
            // 持槍姿態：瞄準時抬頭仰身、警戒時轉頭盯無人機、走路蹲下時上半身維持持槍
            if (animator != null && animator.isHuman && animator.GetComponent<MR2FLYNpcRifleAim>() == null && animator.GetComponent<MR2FLYTowerLookout>() == null)
                animator.gameObject.AddComponent<MR2FLYNpcRifleAim>();
            handProps = animator != null ? animator.GetComponent<MR2FLYNpcHandProps>() : null;
            // 物理布偶（第一次被炸到時才真正建立骨架剛體）
            ragdollRef = GetComponent<MR2FLYNpcRagdoll>() ?? gameObject.AddComponent<MR2FLYNpcRagdoll>();
            previousPosition = transform.position;
            energy = Random.Range(.55f, 1f);
            social = Random.Range(.3f, 1f);
            if (riding == null && !agent.isOnNavMesh)   // 直接生成在車上的乘員沒有導航，下車時才恢復
            {
                Debug.LogError($"[MR2FLY] NPC {npcId} 不在合法導航區。", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            working = true;
            workUntil = Time.time + Random.Range(0f, 3f);
            decideAt = Time.time + Random.Range(0f, 2.5f);
            arrivalRotation = transform.rotation;
            phase = Phase.Choosing;
        }

        private void OnDisable() { ReleaseSpot(); }

        /// <summary>重新啟用（例如回放結束）：活動點已在停用時釋放，從頭重新選擇要做什麼。</summary>
        private void OnEnable()
        {
            if (agent == null || spot != null || IsDead) return;
            hasActivity = false;
            carrying = delivering = pickingUp = conversing = errandActive = false;
            if (carriedProp != null) carriedProp.SetActive(false);
            phase = Phase.Choosing;
            decideAt = Time.time + Random.Range(.3f, 1.5f);
            animationState = null;
        }

        private void Update()
        {
            if (Suspended) { previousPosition = transform.position; animationState = null; return; }
            if (riding != null) { previousPosition = transform.position; Play(ridePose); return; }
            TravelledMeters += Vector3.Distance(previousPosition, transform.position);
            previousPosition = transform.position;
            UpdateAvoidance();
            if (threatened) return;
            if (ordered) { RunOrder(); return; }
            if (camp >= 0 && RunRoutine()) return;
            RunFallbackRoute();
        }

        // ───────────────────────── Utility 作息 ─────────────────────────

        private bool RunRoutine()
        {
            if (errandActive) { RunErrand(); return true; }
            if (phase == Phase.Choosing)
            {
                PlayIdlePose();
                // 平時不帶槍：用完（訓練或警戒結束）先把槍放回武器架。
                if (IsCarryingRifle && duty != NpcDuty.Guard) { StartErrand(false, transform.position); if (errandActive) return true; }
                if (Time.time < decideAt) return true;
                if (!ChooseActivity())
                {
                    if (dutyPoints != null && dutyPoints.Length > 0) return false;
                    decideAt = Time.time + 3f;
                }
                return true;
            }

            UpdateNeeds();
            if (phase == Phase.Travelling)
            {
                if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + .15f) Arrive();
                else PlayMoving();
                return true;
            }

            Perform();
            return true;
        }

        private bool ChooseActivity()
        {
            MR2FLYActivitySpot best = null;
            float bestScore = 0;
            foreach (var candidate in MR2FLYActivitySpot.All)
            {
                if (candidate.Camp != camp || (!candidate.HasRoom && !candidate.IsOccupiedBy(this))) continue;
                float score = Score(candidate);
                if (score > bestScore) { bestScore = score; best = candidate; }
            }
            if (best == null) return false;
            return Begin(best);
        }

        /// <summary>單一活動點的效用分數；越高越想做。</summary>
        public float Score(MR2FLYActivitySpot candidate)
        {
            var type = candidate.Activity;
            if (type == NpcActivity.Armory) return 0;   // 武器架是取用點，不是活動
            float affinity = Affinity[(int)duty, (int)type];
            if (affinity <= 0) return 0;
            if (type == NpcActivity.Haul && (carriedProp == null || candidate.DeliverTo == null)) return 0;
            // 取貨堆沒箱子、或卸貨堆滿了：現在沒東西可搬。
            if (type == NpcActivity.Haul && ((candidate.SupplyStack != null && !candidate.SupplyStack.HasCrate) ||
                                             (candidate.DeliverTo.SupplyStack != null && !candidate.DeliverTo.SupplyStack.HasRoom))) return 0;
            // 說了要去做的事就真的去做：能做就直接選它（仍挑最近的點），不受當下體力、社交需求影響
            if (intendedActivity == type && Time.time < intendUntil) return (3f + affinity) / (1f + Vector3.Distance(transform.position, candidate.transform.position) / 60f);
            float need;
            switch (type)
            {
                case NpcActivity.Rest: need = .1f + 1.2f * (1 - energy) * (1 - energy); break;
                case NpcActivity.Chat:
                    need = .1f + Mathf.Pow(1 - social, 1.5f);
                    if (candidate.OccupantCount > 0) need += .35f;           // 有人在才聊得起來
                    break;
                case NpcActivity.Guard:
                    need = .6f * (.5f + .5f * energy);
                    if (candidate.OccupantCount == 0) need += .5f;           // 沒人站的哨位最需要補上
                    break;
                case NpcActivity.Patrol: need = .6f * (.5f + .5f * energy); break;
                case NpcActivity.Train:
                    need = .55f * energy;
                    if (candidate.OccupantCount > 0) need += .3f;            // 有人在練就跟著一起練
                    if (IsDrillTime(camp) && (duty == NpcDuty.Guard || duty == NpcDuty.Patrol)) need += .9f; // 營地操練時段
                    break;
                default: need = .6f * (.4f + .6f * energy); break;           // 搬運、工作
            }
            float distance = Vector3.Distance(transform.position, candidate.transform.position);
            float nearby = 1f / (1f + distance / 60f);
            float repeat = hasActivity && type == activity ? .6f : 1f;
            if (candidate == lastSpot) repeat *= .5f;
            return affinity * need * nearby * repeat * Random.Range(.85f, 1.15f);
        }

        private bool Begin(MR2FLYActivitySpot target)
        {
            if (!target.TryReserve(this, out var position)) return false;
            if (!MoveTo(position, walkSpeed)) { target.Release(this); return false; }
            spot = target;
            activity = target.Activity;
            bool promised = activity == intendedActivity && Time.time < intendUntil;
            if (activity == intendedActivity) intendUntil = 0;   // 已經去做了，意圖完成
            if (activity != NpcActivity.Chat) Narrate(MR2FLYNpcSpeech.StartLines(activity), promised ? 0f : .3f);   // 剛在聊天裡說過要去做的不再重複交代
            hasActivity = true;
            carrying = delivering = pickingUp = conversing = false;
            legsWalked = 0;
            working = false;
            phase = Phase.Travelling;
            // 想做射擊訓練但手上沒槍：先繞去武器架拿槍。
            if (activity == NpcActivity.Train && !IsArmed && WantsRifleTraining) StartErrand(true, position);
            return true;
        }

        // ───────────────────────── 武器架：取槍／還槍 ─────────────────────────

        private bool errandActive, errandFetch, errandHandling;
        private float errandUntil;
        private Vector3 errandResume;
        private MR2FLYActivitySpot errandRack;

        /// <summary>巡邏員一律、補給兵約一半會拿槍做射擊訓練；後勤休息人員做體能訓練。</summary>
        private bool WantsRifleTraining => (duty == NpcDuty.Patrol || (duty == NpcDuty.Logistics && (npcId.GetHashCode() & 1) == 0))
                                           && NearestArmory(200f, true) != null;

        /// <summary>此人是否會在威脅時跑去武器架拿槍（架上要還有槍）。</summary>
        public bool CanArmUp => !IsArmed && handProps != null && duty != NpcDuty.Rest;

        /// <summary>最近的武器架；requireRifle 時只找架上還有槍的。</summary>
        public MR2FLYActivitySpot NearestArmory(float maxDistance = 200f, bool requireRifle = false) =>
            MR2FLYActivitySpot.Nearest(camp, NpcActivity.Armory, transform.position, maxDistance, requireRifle);

        /// <summary>從槍架上實際取下一把步槍；架上沒槍時失敗。</summary>
        public bool TakeRifle(MR2FLYActivitySpot armory)
        {
            if (handProps == null) return false;
            var rack = armory != null ? armory.Rack : null;
            if (rack != null && !rack.TryTake(transform.position)) return false;
            handProps.HasRifle = true;
            animationState = null;
            return true;
        }

        /// <summary>把步槍放回槍架上的空槍位。</summary>
        private void ReturnRifle(MR2FLYActivitySpot armory)
        {
            if (handProps == null || !handProps.HasRifle) return;
            var rack = armory != null ? armory.Rack : null;
            if (rack != null) rack.TryReturn(transform.position);
            handProps.HasRifle = false;
            animationState = null;
        }

        private void StartErrand(bool fetch, Vector3 resume)
        {
            var rack = NearestArmory(200f, fetch);
            if (rack == null || !MoveTo(rack.AccessPoint(transform.position), fetch ? walkSpeed * 1.3f : walkSpeed)) return;
            errandActive = true;
            errandFetch = fetch;
            errandHandling = false;
            errandRack = rack;
            errandResume = resume;
            phase = fetch ? Phase.Travelling : Phase.Choosing;
        }

        private void RunErrand()
        {
            if (!errandHandling)
            {
                if (agent.pathPending || agent.remainingDistance > agent.stoppingDistance + .3f) { PlayMoving(); return; }
                errandHandling = true;
                agent.isStopped = true;
                errandUntil = Time.time + 1.6f;
                if (errandRack != null) arrivalRotation = errandRack.FacingFrom(transform.position);
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, arrivalRotation, 240f * Time.deltaTime);
            Play("PickUp");
            if (Time.time < errandUntil) return;
            // 實際從架上取下／放回一把（架上的那把會消失／出現）；被別人拿光了就空手去練體能。
            if (errandFetch) TakeRifle(errandRack); else ReturnRifle(errandRack);
            animationState = null;
            errandActive = false;
            if (errandFetch && MoveTo(errandResume, walkSpeed)) { phase = Phase.Travelling; return; }
            phase = Phase.Choosing;
            decideAt = Time.time + .5f;
        }

        private void Arrive()
        {
            agent.isStopped = true;
            working = true;
            CompletedVisits++;
            phase = Phase.Performing;
            aloneSince = Time.time;
            if (spot != null && !delivering) arrivalRotation = spot.FacingFrom(transform.position);
            if (spot != null && spot.IsSeated && spot.TryGetSeat(this, out var seat, out var seatFacing)) SitDown(seat, seatFacing);
            var dwell = spot != null ? spot.DwellSeconds : workSeconds;
            workUntil = Time.time + Random.Range(dwell.x, Mathf.Max(dwell.x, dwell.y));
            variant = null;
            if (activity == NpcActivity.Haul)
            {
                if (delivering)
                {
                    // 到卸貨點：彎腰放下（動作結束時箱子才從手上移到木箱堆）。
                    workUntil = Time.time + Random.Range(1.5f, 2.5f);
                }
                else
                {
                    pickingUp = true;
                    workUntil = Time.time + Random.Range(2f, 3.5f);
                }
            }
            else if (activity == NpcActivity.Patrol) workUntil = Time.time + Random.Range(2f, 5f);
            else if (activity == NpcActivity.Rest) Narrate(MR2FLYNpcSpeech.RestArrive, .4f);
        }

        private void Perform()
        {
            UpdateSeat();
            transform.rotation = Quaternion.RotateTowards(transform.rotation, arrivalRotation, 240f * Time.deltaTime);
            switch (activity)
            {
                case NpcActivity.Guard:
                {
                    string pose = Variant("Idle", 8f, 16f);
                    // 倚著沙包時面向前方不動；站立時左右掃視。
                    if (pose == "Idle") transform.rotation = arrivalRotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * .5f + npcId.GetHashCode()) * 35f, 0f);
                    Play(pose);
                    break;
                }
                case NpcActivity.Patrol:
                    transform.rotation = arrivalRotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * .8f) * 50f, 0f);
                    Play("Idle");
                    break;
                case NpcActivity.Haul:
                    Play(HasState("PickUp") ? "PickUp" : "Work");
                    break;
                case NpcActivity.Work:
                    Play(Variant("Work"));
                    break;
                case NpcActivity.Train:
                    PerformTraining();
                    // 操練時段沒結束前不解散。
                    if (IsDrillTime(camp) && Time.time >= workUntil - .1f && (duty == NpcDuty.Guard || duty == NpcDuty.Patrol) && energy > .25f)
                        workUntil = Time.time + 5f;
                    break;
                case NpcActivity.Chat:
                    PerformChat();
                    break;
                default:
                    Play(seated ? "Sit" : Variant("Rest", 8f, 15f));
                    break;
            }
            if (Time.time >= workUntil) Finish();
        }

        /// <summary>每個營地錯開的集體操練時段：每 150 秒中有 50 秒，士兵與巡邏員會優先到訓練場。</summary>
        public static bool IsDrillTime(int campIndex) => campIndex >= 0 && Mathf.Repeat(Time.time + campIndex * 37f, 150f) < 50f;

        private static MR2FLYBattlefieldMission missionCache;

        private void PerformTraining()
        {
            float seed = Mathf.Abs(npcId.GetHashCode() % 100) * .07f;
            if (IsArmed)
            {
                // 靶場射擊練習：站在射擊線上面向靶，瞄準與擊發交替，打出短曳光（無傷害）。
                agent.isStopped = true;
                float cycle = Mathf.Repeat(Time.time + seed, 3.2f);
                bool fire = cycle >= 2.4f;
                Play(fire ? "Shoot" : "Aim");
                if (fire && Time.time >= trainingMoveAt)
                {
                    trainingMoveAt = Time.time + 3.2f;
                    if (missionCache == null) missionCache = FindFirstObjectByType<MR2FLYBattlefieldMission>();
                    if (missionCache != null && missionCache.WarningShotMaterial != null && spot != null)
                    {
                        var tracer = new GameObject("Practice Tracer").AddComponent<LineRenderer>();
                        tracer.sharedMaterial = missionCache.WarningShotMaterial;
                        tracer.startWidth = .025f; tracer.endWidth = .008f; tracer.positionCount = 2;
                        // 從實際槍口沿槍管方向射出
                        var aim = animator != null ? animator.GetComponent<MR2FLYNpcRifleAim>() : null;
                        Vector3 muzzle = aim != null ? aim.Muzzle : transform.position + Vector3.up * 1.4f + transform.forward * .5f;
                        Vector3 barrel = aim != null ? aim.BarrelDirection : transform.forward;
                        tracer.SetPosition(0, muzzle);
                        tracer.SetPosition(1, muzzle + barrel * 14f + Random.insideUnitSphere * .3f);
                        Destroy(tracer.gameObject, .05f);
                    }
                }
                return;
            }
            // 體能訓練：每 10 秒輪替「繞場跑」與「蹲起」。
            bool laps = Mathf.Repeat(Time.time + seed, 20f) < 10f;
            if (!laps)
            {
                agent.isStopped = true;
                Play(Mathf.Repeat(Time.time + seed, 1.6f) < .8f ? "Crouch" : "Idle");
                return;
            }
            if (Time.time >= trainingMoveAt || (!agent.pathPending && agent.remainingDistance < .6f))
            {
                trainingMoveAt = Time.time + 5f;
                Vector3 center = spot != null ? spot.transform.position : transform.position;
                float angle = (Time.time * .5f + seed) % (Mathf.PI * 2);
                Vector3 lap = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 6f;
                if (NavMesh.SamplePosition(lap, out var hit, 2f, NavMesh.AllAreas)) MoveTo(hit.position, 3.2f);
            }
            if (agent.velocity.sqrMagnitude > .05f) Play("Run"); else Play("Idle");
        }

        private int lastChatTurn = -1;
        private NpcActivity intendedActivity;
        private float intendUntil;

        /// <summary>
        /// 對話中說了「我去做某事」：這句說完就結束聊天，接下來一段時間優先去做這件事（例如說要搬貨就去搬貨）。
        /// </summary>
        public void Intend(NpcActivity next, float seconds = 90f)
        {
            intendedActivity = next;
            intendUntil = Time.time + seconds;
            if (activity == NpcActivity.Chat && hasActivity) workUntil = Mathf.Min(workUntil, Time.time + speakingTurnSeconds);
        }

        /// <summary>輪到自己說話的那一輪開始時，說出話題的下一句（字幕）。</summary>
        private void SpeakChatTurn(MR2FLYNpcDutyAgent partner)
        {
            int turn = Mathf.FloorToInt(Time.time / speakingTurnSeconds);
            if (turn == lastChatTurn) return;
            lastChatTurn = turn;
            MR2FLYNpcSpeech.Chat(this, partner, spot, turn);
        }

        /// <summary>現在有多想做某件事（0＝不想或做不到）：取本營地同類活動點的最高效用分數，讓聊天話題跟著真實需求走。</summary>
        public float Desire(NpcActivity type)
        {
            float best = 0;
            foreach (var candidate in MR2FLYActivitySpot.All)
                if (candidate.Activity == type && candidate.Camp == camp && candidate.HasRoom) best = Mathf.Max(best, Score(candidate));
            return best;
        }

        private float nextNarration;

        /// <summary>邊做邊說：開始或完成一件事時偶爾講一句（同一人至少隔 15 秒）。</summary>
        private void Narrate(string[] pool, float chance)
        {
            if (threatened || Time.time < nextNarration || Random.value > chance) return;
            nextNarration = Time.time + 15f;
            MR2FLYNpcSpeech.Say(this, pool[Random.Range(0, pool.Length)]);
        }

        private void PerformChat()
        {
            MR2FLYNpcDutyAgent partner = null;
            int order = 0, count = 0;
            if (spot != null)
            {
                foreach (var other in spot.Occupants)
                {
                    if (other == null || other.IsDead || other.threatened || other.phase != Phase.Performing || other.activity != NpcActivity.Chat) continue;
                    if (other != this && partner == null) partner = other;
                    if (string.CompareOrdinal(other.npcId, npcId) < 0) order++;
                    count++;
                }
            }
            bool talking = partner != null;
            if (talking && !conversing) ConversationsStarted++;
            conversing = talking;
            if (!talking)
            {
                // 沒人來就先坐著等；等太久就去做別的事。
                Play(seated ? "Sit" : Variant("Rest", 6f, 10f));
                if (Time.time - aloneSince > 12f) workUntil = Mathf.Min(workUntil, Time.time);
                return;
            }
            aloneSince = Time.time;
            Vector3 look = partner.transform.position - transform.position; look.y = 0;
            if (look.sqrMagnitude > .01f) arrivalRotation = Quaternion.LookRotation(look);
            int speaker = Mathf.FloorToInt(Time.time / speakingTurnSeconds) % Mathf.Max(2, count);
            if (seated) { if (speaker == order) SpeakChatTurn(partner); Play(speaker == order ? "SitTalk" : "Sit"); return; }
            if (speaker == order) { SpeakChatTurn(partner); Play("Talk"); return; }
            // 聽的人偶爾點頭或搖頭回應。
            int beat = (Mathf.FloorToInt(Time.time / speakingTurnSeconds) + order * 7 + npcId.Length) % 5;
            Play(beat == 1 && HasState("Nod") ? "Nod" : beat == 3 && HasState("ShakeHead") ? "ShakeHead" : "Listen");
        }

        private void Finish()
        {
            if (activity == NpcActivity.Haul && pickingUp && spot != null && spot.DeliverTo != null)
            {
                // 從木箱堆實際拿起一箱（堆上少一箱、手上多一箱），送往卸貨點。
                pickingUp = false;
                var source = spot.SupplyStack;
                if (source == null || source.Take())
                {
                    carrying = true;
                    Narrate(MR2FLYNpcSpeech.PickUp, .5f);
                    if (carriedProp != null) carriedProp.SetActive(true);
                    var drop = spot.DeliverTo.transform.position + new Vector3(Random.Range(-1.2f, 1.2f), 0, Random.Range(-1.2f, 1.2f));
                    if (NavMesh.SamplePosition(drop, out var hit, 2f, NavMesh.AllAreas) && MoveTo(hit.position, walkSpeed * .85f))
                    {
                        delivering = true;
                        arrivalRotation = spot.DeliverTo.FacingFrom(hit.position);
                        phase = Phase.Travelling;
                        working = false;
                        return;
                    }
                    source?.Put();      // 走不過去：放回原堆
                    carrying = false;
                    if (carriedProp != null) carriedProp.SetActive(false);
                }
            }
            if (activity == NpcActivity.Haul && delivering && carrying && spot != null)
            {
                // 放下：箱子從手上移到卸貨點的木箱堆。
                spot.DeliverTo?.SupplyStack?.Put();
                Narrate(MR2FLYNpcSpeech.Deliver, .5f);
                carrying = false;
                if (carriedProp != null) carriedProp.SetActive(false);
            }
            delivering = pickingUp = false;
            if (activity == NpcActivity.Patrol && ++legsWalked < patrolLegs && ContinuePatrol()) return;
            conversing = false;
            ActivitiesCompleted++;
            lastSpot = spot;
            ReleaseSpot();
            phase = Phase.Choosing;
            decideAt = Time.time + Random.Range(.3f, 1.5f);
        }

        private bool ContinuePatrol()
        {
            MR2FLYActivitySpot next = null;
            float best = 0;
            foreach (var candidate in MR2FLYActivitySpot.All)
            {
                if (candidate == spot || candidate == lastSpot || candidate.Camp != camp || candidate.Activity != NpcActivity.Patrol || !candidate.HasRoom) continue;
                float distance = Vector3.Distance(candidate.transform.position, transform.position);
                float score = Random.Range(.6f, 1f) / (1f + distance / 40f);
                if (score > best) { best = score; next = candidate; }
            }
            if (next == null) return false;
            var previous = spot;
            if (!next.TryReserve(this, out var position)) return false;
            if (!MoveTo(position, walkSpeed)) { next.Release(this); return false; }
            lastSpot = previous;
            if (previous != null) previous.Release(this);
            spot = next;
            working = false;
            phase = Phase.Travelling;
            return true;
        }

        private void UpdateNeeds()
        {
            float dt = Time.deltaTime;
            bool resting = phase == Phase.Performing && (activity == NpcActivity.Rest || activity == NpcActivity.Chat);
            if (resting) energy = Mathf.Min(1, energy + energyRecovery * dt);
            else energy = Mathf.Max(0, energy - energyDrain * dt * (activity == NpcActivity.Train ? 1.6f : 1f));
            if (conversing) social = Mathf.Min(1, social + socialRecovery * dt);
            else social = Mathf.Max(0, social - socialDrain * dt);
        }

        /// <summary>
        /// 站著做事的人不讓路、也不被推：設為最高避讓優先且關閉自身避讓；
        /// 走動中的人優先權較低，由他們負責繞過站著的人。
        /// </summary>
        private void UpdateAvoidance()
        {
            if (agent == null || !agent.isOnNavMesh) return;
            bool stationary = agent.isStopped || (!agent.hasPath && !agent.pathPending);
            if (stationary == isStationary) return;
            isStationary = stationary;
            agent.avoidancePriority = stationary ? 5 : movingPriority;
            agent.obstacleAvoidanceType = stationary ? ObstacleAvoidanceType.NoObstacleAvoidance : ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        }

        private void ReleaseSpot()
        {
            StandUp();
            if (spot != null) spot.Release(this);
            spot = null;
        }

        // ───────────────────────── 坐下（長凳） ─────────────────────────

        private bool seated;
        private float sitProgress;
        private Vector3 sitFrom, sitTo;

        /// <summary>目前是否坐在長凳上。</summary>
        public bool IsSeated => seated;

        private void SitDown(Vector3 seat, Quaternion facing)
        {
            seated = true;
            sitProgress = 0;
            sitFrom = transform.position;
            sitTo = seat;
            arrivalRotation = facing;
            agent.isStopped = true;
            agent.updatePosition = false;   // 導航代理留在凳旁，人滑進座位
            var ground = animator != null ? animator.GetComponent<MR2FLYNpcGrounding>() : null;
            if (ground != null) ground.FootIkEnabled = false;
        }

        private void StandUp()
        {
            if (!seated) return;
            seated = false;
            if (agent != null)
            {
                transform.position = agent.nextPosition;
                agent.updatePosition = true;
            }
            var ground = animator != null ? animator.GetComponent<MR2FLYNpcGrounding>() : null;
            if (ground != null) ground.FootIkEnabled = true;
            animationState = null;
        }

        private void UpdateSeat()
        {
            if (!seated || sitProgress >= 1) return;
            sitProgress = Mathf.Min(1, sitProgress + Time.deltaTime / .6f);
            transform.position = Vector3.Lerp(sitFrom, sitTo, Mathf.SmoothStep(0, 1, sitProgress));
        }

        private bool MoveTo(Vector3 point, float speed)
        {
            var path = new NavMeshPath();
            if (!agent.isOnNavMesh || !agent.CalculatePath(point, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            agent.isStopped = false;
            agent.speed = speed;
            agent.SetPath(path);
            return true;
        }

        private void PlayMoving()
        {
            bool moving = agent.velocity.sqrMagnitude > 0.015f;
            if (carriedProp != null) carriedProp.SetActive(carrying);
            Play(moving ? (carrying ? "Carry" : agent.speed > 2.5f ? "Run" : "Walk") : "Idle");
            animator.speed = moving ? Mathf.Clamp(agent.velocity.magnitude / (agent.speed > 2.5f ? 3.2f : walkSpeed), 0.6f, 1.2f) : 1f;
        }

        private void PlayIdlePose() { Play(duty == NpcDuty.Rest && energy < .4f ? "Rest" : "Idle"); }

        private void Play(string state)
        {
            state = MapAnimation(state);
            // 控制器沒有這個動作時改用待機（持槍士兵控制器沒有 Talk／Listen 等生活動作），避免 Animator 一直報警告。
            if (!HasState(state)) state = HasState(MapAnimation("Idle")) ? MapAnimation("Idle") : "Idle";
            if (state == animationState) return;
            animator.CrossFadeInFixedTime(state, 0.22f);
            animator.speed = 1f;
            animationState = state;
        }

        // ───────────────────────── 任務命令與乘車（由 MR2FLYOperationDirector 下令） ─────────────────────────

        private bool ordered, orderArrived;
        private Vector3 orderPoint;
        private float orderSpeed;
        private string orderPose = "Idle";
        private MR2FLYMilitaryVehicle riding;
        private string ridePose = "Sit";

        /// <summary>有任務命令時不跑營地作息，只執行命令（受威脅時仍由 MR2FLYNpcAwareness 接手）。</summary>
        public bool HasOrder => ordered;
        public bool OrderArrived => ordered && orderArrived;
        public bool IsRiding => riding != null;
        public MR2FLYMilitaryVehicle RidingVehicle => riding;

        /// <summary>命令走到某點，到達後播放指定動作停留；回傳 false 表示走不到。</summary>
        public bool OrderMoveTo(Vector3 point, float speed, string poseOnArrival = "Idle")
        {
            if (IsDead || riding != null) return false;
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            ReleaseSpot();
            hasActivity = false; errandActive = false;
            ordered = true;
            orderArrived = false;
            orderPoint = point;
            orderSpeed = speed;
            orderPose = poseOnArrival;
            if (threatened) return true;   // 警戒解除後再出發
            if (MoveTo(point, speed)) return true;
            orderArrived = true;           // 走不到就原地執行
            return false;
        }

        /// <summary>原地執行命令動作（例如架設迫擊砲時的 Work）。</summary>
        public void OrderHold(string pose)
        {
            ordered = true; orderArrived = true; orderPose = pose; orderPoint = transform.position;
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
        }

        /// <summary>解除命令，回到一般行為（沒有營地的人原地待命）。</summary>
        public void ClearOrder() { ordered = false; }

        /// <summary>命令中拿著補給箱（徒步運補）；受驚時箱子會掉在地上。</summary>
        public void SetCarrying(bool value)
        {
            carrying = value && carriedProp != null;
            if (carriedProp != null) carriedProp.SetActive(carrying);
        }

        private void RunOrder()
        {
            if (!orderArrived)
            {
                if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + .35f)
                {
                    orderArrived = true;
                    agent.isStopped = true;
                }
                else { PlayMoving(); return; }
            }
            if (carriedProp != null) carriedProp.SetActive(carrying);
            Play(orderPose);
        }

        /// <summary>
        /// 坐上車輛座位：關閉導航、警覺與貼地，掛在座位節點下隨車移動。
        /// localOffset 是角色根節點相對座面的位移（坐姿動畫的臀部比根節點高）。
        /// </summary>
        public void EnterVehicle(MR2FLYMilitaryVehicle vehicle, Transform seat, Quaternion localFacing, Vector3 localOffset, string pose)
        {
            if (IsDead) return;
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            ReleaseSpot();
            DropCarriedCrate();
            SetCarrying(false);
            ordered = false; hasActivity = false; errandActive = false;
            if (threatened) threatened = false;
            riding = vehicle;
            ridePose = pose;
            if (agent.isOnNavMesh) agent.ResetPath();
            agent.enabled = false;
            var sense = GetComponent<MR2FLYNpcAwareness>();
            if (sense != null) { sense.HideAlert(); sense.enabled = false; }
            // 剛生成就上車（例如指定目標）時 Start 還沒跑、animator 尚未指派：直接找模型，否則貼地會一直把模型往地面拉
            var model = animator != null ? animator : GetComponentInChildren<Animator>();
            var ground = model != null ? model.GetComponent<MR2FLYNpcGrounding>() : null;
            if (ground != null) { ground.FootIkEnabled = false; ground.enabled = false; }
            transform.SetParent(seat, false);
            transform.localPosition = localOffset;
            transform.localRotation = localFacing;
            animationState = null;
            Play(pose);
        }

        /// <summary>座位上的動作（例如機槍手由瞄準切換成射擊）。</summary>
        public void SetRidePose(string pose) { ridePose = pose; }

        /// <summary>下車：放到地面下車點，恢復導航、貼地與警覺。</summary>
        public void ExitVehicle(Vector3 ground, Quaternion facing)
        {
            if (riding == null) return;
            riding = null;
            transform.SetParent(null, true);
            if (NavMesh.SamplePosition(ground, out var hit, 4f, NavMesh.AllAreas)) ground = hit.position;
            transform.SetPositionAndRotation(ground, facing);
            agent.enabled = true;
            agent.Warp(ground);
            agent.updatePosition = true;
            agent.isStopped = false;
            previousPosition = transform.position;
            var groundFit = animator != null ? animator.GetComponent<MR2FLYNpcGrounding>() : null;
            if (groundFit != null) { groundFit.enabled = true; groundFit.FootIkEnabled = true; }
            var sense = GetComponent<MR2FLYNpcAwareness>();
            if (sense != null) sense.enabled = true;
            animationState = null;
            ordered = false;
            OrderHold("Idle");
        }

        /// <summary>車輛被摧毀：乘員當場死亡（從座位位置以布偶拋出）。</summary>
        public void KillInVehicle(Vector3 blast, float power, float radius)
        {
            if (IsDead) return;
            if (riding != null)
            {
                riding = null;
                transform.SetParent(null, true);
                var groundFit = animator != null ? animator.GetComponent<MR2FLYNpcGrounding>() : null;
                if (groundFit != null) groundFit.enabled = true;
            }
            Kill(blast, power, radius);
        }

        // ───────────────────────── 備用路點（沒有營地者，例如任務目標） ─────────────────────────

        private void RunFallbackRoute()
        {
            if (dutyPoints == null || dutyPoints.Length == 0) { PlayIdlePose(); return; }
            if (working)
            {
                if (duty == NpcDuty.Guard)
                    transform.rotation = arrivalRotation * Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.5f) * 35f, 0f);
                if (Time.time >= workUntil) MoveToNextPoint();
            }
            else if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.12f)
            {
                agent.isStopped = true;
                working = true;
                CompletedVisits++;
                arrivalRotation = transform.rotation;
                workUntil = Time.time + Random.Range(workSeconds.x, Mathf.Max(workSeconds.x, workSeconds.y));
            }

            bool moving = !working && agent.velocity.sqrMagnitude > 0.015f;
            string state = moving ? (duty == NpcDuty.Logistics ? "Carry" : "Walk")
                : working && duty == NpcDuty.Logistics ? "Work"
                : working && duty == NpcDuty.Rest ? "Rest" : "Idle";
            Play(state);
            animator.speed = moving ? Mathf.Clamp(agent.velocity.magnitude / walkSpeed, 0.6f, 1.2f) : 1f;
            if (carriedProp != null) carriedProp.SetActive(moving);
        }

        private void MoveToNextPoint()
        {
            Vector3 destination = dutyPoints[nextPoint].position;
            nextPoint = (nextPoint + 1) % dutyPoints.Length;
            if (!MoveTo(destination, walkSpeed))
            {
                Debug.LogWarning($"[MR2FLY] NPC {npcId} 的職務點不可達，稍後檢查下一點。", this);
                workUntil = Time.time + 3f;
                return;
            }
            working = false;
        }
    }
}
