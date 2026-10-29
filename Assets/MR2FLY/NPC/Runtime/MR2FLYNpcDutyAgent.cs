using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    public enum NpcDuty { Guard, Patrol, Logistics, Rest }

    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class MR2FLYNpcDutyAgent : MonoBehaviour
    {
        [Tooltip("戰場名冊中的固定識別碼，不以名字或服裝判斷任務目標。")]
        [SerializeField] private string npcId;
        [Tooltip("目前執勤種類：守衛、巡邏、補給或休息。")]
        [SerializeField] private NpcDuty duty;
        [Tooltip("按順序巡迴的職務點；每個點必須位於已烘焙的人形導航區。")]
        [SerializeField] private Transform[] dutyPoints;
        [Tooltip("角色人形骨架上的 Animator，使用無 Root Motion 的重定向動畫。")]
        [SerializeField] private Animator animator;
        [Tooltip("執勤步行速度，單位為公尺／秒。")]
        [Min(0.1f)] [SerializeField] private float walkSpeed = 1.7f;
        [Tooltip("每次到達職務點後停留的最短及最長秒數，角色會錯開開始時間。")]
        [SerializeField] private Vector2 workSeconds = new Vector2(4f, 8f);
        [Tooltip("補給兵搬運的箱子；只有移動時顯示，不參與碰撞。")]
        [SerializeField] private GameObject carriedProp;
        [Tooltip("休息時可互相交談的同伴；兩人互相指定並在附近停下時才開始。留空不交談。")]
        [SerializeField] private MR2FLYNpcDutyAgent conversationPartner;
        [Tooltip("每次雙人交談持續幾秒；兩人會輪流說話及聆聽。")]
        [Min(3f)] [SerializeField] private float conversationSeconds = 10f;
        [Tooltip("結束或被威脅打斷後，至少等待幾秒才可再開始交談。")]
        [Min(1f)] [SerializeField] private float conversationCooldown = 18f;
        [Tooltip("雙方距離小於此值才開始交談，單位為公尺。")]
        [Min(1f)] [SerializeField] private float conversationDistance = 3f;

        private NavMeshAgent agent;
        private int nextPoint;
        private float workUntil;
        private string animationState;
        private bool working;
        private Quaternion arrivalRotation;
        private bool threatened;
        private float conversationUntil,conversationStarted,nextConversation;

        public string NpcId => npcId;
        public NpcDuty Duty => duty;
        public int CompletedVisits { get; private set; }
        public bool IsWorking => working;
        public float TravelledMeters { get; private set; }
        public bool IsDead { get; private set; }
        public bool IsConversing => conversationUntil>0;
        public int ConversationsStarted { get; private set; }
        public MR2FLYNpcDutyAgent ConversationPartner => conversationPartner;
        private Vector3 previousPosition;

        public void SetThreatened(bool value)
        {
            if (value) StopConversation();
            threatened = value;
            if (!value) { working = true; workUntil = Time.time; animationState = null; }
            if (carriedProp != null) carriedProp.SetActive(false);
        }

        public void ConfigureDeployment(string id, Transform[] points)
        {
            npcId = id;
            duty = NpcDuty.Patrol;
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

        public void Kill()
        {
            if (IsDead) return;
            StopConversation();
            IsDead = true;
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            if (carriedProp != null) carriedProp.SetActive(false);
            animator.speed = 1f;
            animator.CrossFadeInFixedTime("Death",0.12f);
            foreach(var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
            enabled = false;
        }

        private void Start()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.speed = walkSpeed;
            previousPosition = transform.position;
            if (!agent.isOnNavMesh || dutyPoints == null || dutyPoints.Length == 0)
            {
                Debug.LogError($"[MR2FLY] NPC {npcId} 缺少合法導航區或職務點。", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            working = true;
            workUntil = Time.time + Random.Range(0f, 3f);
            arrivalRotation = transform.rotation;
        }

        private void Update()
        {
            TravelledMeters += Vector3.Distance(previousPosition, transform.position);
            previousPosition = transform.position;
            if (threatened) return;
            TryStartConversation();
            if (conversationUntil>0)
            {
                if (Time.time>=conversationUntil || conversationPartner==null || conversationPartner.IsDead ||
                    conversationPartner.threatened || Vector3.Distance(transform.position,conversationPartner.transform.position)>conversationDistance+1)
                    StopConversation();
                else
                {
                    agent.isStopped = true;
                    Vector3 direction = conversationPartner.transform.position-transform.position; direction.y=0;
                    if (direction.sqrMagnitude>.01f) transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(direction),180f*Time.deltaTime);
                    int speaker=string.CompareOrdinal(npcId,conversationPartner.npcId)<0 ? 0 : 1;
                    string pose=((Mathf.FloorToInt((Time.time-conversationStarted)/3f)+speaker)%2)==0 ? "Talk" : "Listen";
                    if (animationState!=pose) { animator.CrossFadeInFixedTime(pose,.2f); animationState=pose; }
                    animator.speed=1;
                    return;
                }
            }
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
            if (state != animationState)
            {
                animator.CrossFadeInFixedTime(state, 0.22f);
                animationState = state;
            }
            animator.speed = moving ? Mathf.Clamp(agent.velocity.magnitude / walkSpeed, 0.6f, 1.2f) : 1f;
            if (carriedProp != null) carriedProp.SetActive(moving);
        }

        private void MoveToNextPoint()
        {
            var path = new NavMeshPath();
            Vector3 destination = dutyPoints[nextPoint].position;
            nextPoint = (nextPoint + 1) % dutyPoints.Length;
            if (!agent.CalculatePath(destination, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                Debug.LogWarning($"[MR2FLY] NPC {npcId} 的職務點不可達，稍後檢查下一點。", this);
                workUntil = Time.time + 3f;
                return;
            }
            agent.isStopped = false;
            agent.SetPath(path);
            working = false;
        }

        private void TryStartConversation()
        {
            var other=conversationPartner;
            if (duty!=NpcDuty.Rest || IsConversing || Time.time<nextConversation || !working || other==null ||
                string.CompareOrdinal(npcId,other.npcId)>=0 || other.conversationPartner!=this || other.IsDead || other.threatened ||
                other.IsConversing || !other.working || other.agent==null || Time.time<other.nextConversation ||
                Vector3.Distance(transform.position,other.transform.position)>conversationDistance) return;
            Vector3 delta=other.transform.position-transform.position;
            foreach(var hit in Physics.RaycastAll(transform.position+Vector3.up*1.4f,delta.normalized,delta.magnitude,~0,QueryTriggerInteraction.Ignore))
                if(hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>()==null) return;
            conversationStarted=other.conversationStarted=Time.time;
            conversationUntil=other.conversationUntil=Time.time+conversationSeconds;
            ConversationsStarted++; other.ConversationsStarted++;
            agent.isStopped=true;other.agent.isStopped=true;
        }

        private void StopConversation()
        {
            if (conversationUntil<=0) return;
            conversationUntil=0;nextConversation=Time.time+conversationCooldown;
            working=true;workUntil=Time.time+.5f;animationState=null;
            if (conversationPartner!=null) conversationPartner.StopConversation();
        }
    }
}
