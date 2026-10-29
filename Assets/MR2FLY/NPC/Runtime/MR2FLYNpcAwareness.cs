using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    public enum NpcReaction { Duty, Investigate, Flee, Cover, Counterfire, Respond, Dodge }

    [RequireComponent(typeof(MR2FLYNpcDutyAgent))]
    public sealed class MR2FLYNpcAwareness : MonoBehaviour
    {
        [Tooltip("目視最遠距離，牆壁及地形會遮住視線。")]
        [SerializeField] private float visionDistance = 45f;
        [Tooltip("士兵向前的完整視野角度。")]
        [Range(20,180)] [SerializeField] private float visionAngle = 90f;
        [Tooltip("附近正在飛行的無人機可被聽見的距離；聽見時只前往調查。")]
        [SerializeField] private float hearingDistance = 14f;
        [Tooltip("必須持續看見無人機多久才確認威脅，避免視野邊緣瞬間開火。")]
        [Min(.1f)] [SerializeField] private float sightConfirmSeconds = .6f;
        [Tooltip("失去目視、聲音及同伴消息多久後恢復職務。")]
        [SerializeField] private float memorySeconds = 12f;
        [Tooltip("直接目擊後，可向此距離內的同伴通報；不會全地圖同步。")]
        [SerializeField] private float relayDistance = 42f;
        [Tooltip("非守衛是否優先進入掩體反應；未勾選時先撤離，途中仍嘗試利用遮蔽物。")]
        [SerializeField] private bool prefersCover;
        [Tooltip("尋找能同時遮住頭部與身體的掩體範圍，候選點必須有完整導航路徑。")]
        [Min(5f)] [SerializeField] private float coverSearchRadius = 30f;
        [Tooltip("確認目擊後多久呼叫附近最多兩名守衛前來支援。")]
        [Min(0f)] [SerializeField] private float helpCallDelay = 1.2f;
        [Tooltip("同一人兩次求援的最短間隔，避免每次感知都通知全部同伴。")]
        [Min(1f)] [SerializeField] private float helpCallCooldown = 8f;
        [Tooltip("無人機俯衝到身體附近多少公尺時觸發緊急閃避；普通飛行不觸發。")]
        [Min(.5f)] [SerializeField] private float dodgeTriggerDistance = 3f;
        [Tooltip("緊急翻滾／滑步最多移動幾公尺；必須有合法且無障礙的導航路徑。")]
        [Min(.5f)] [SerializeField] private float dodgeTravelDistance = 2.2f;
        [Tooltip("緊急閃避動作播放秒數；動畫會配合此時間加速，完成後恢復原反應。")]
        [Min(.2f)] [SerializeField] private float dodgeSeconds = .65f;
        [Tooltip("兩次緊急閃避的最短間隔，避免在同一次近距俯衝中不斷翻滾。")]
        [Min(1f)] [SerializeField] private float dodgeCooldown = 3f;
        private MR2FLYBattlefieldMission mission;
        private MR2FLYNpcDutyAgent duty;
        private NavMeshAgent agent;
        private Animator animator;
        private float nextSense;
        private float lastContact;
        private float nextMove;
        private float nextShot;
        private TextMesh alert;
        private string animationState;
        private float sightEvidence;
        private float nextHelp;
        private float pendingHelp;
        private float callUntil;
        private float dodgeUntil;
        private float nextDodge;
        private float previousAcceleration;
        private NpcReaction afterDodge;
        private Vector3 previousDronePosition;
        private bool previousStrike;
        public NpcReaction Reaction { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }
        public int ShotsFired { get; private set; }
        public bool HasVisualContact { get; private set; }
        public bool HasCover { get; private set; }
        public Vector3 CoverDestination { get; private set; }
        public int HelpCalls { get; private set; }
        public int SupportCallsReceived { get; private set; }
        public float VisionDistance => visionDistance;
        public float HearingDistance => hearingDistance;
        public bool IsDodging => Time.time<dodgeUntil;
        public int EmergencyDodges { get; private set; }
        public string LastDodgeAnimation { get; private set; }

        public void Initialize(MR2FLYBattlefieldMission owner)
        {
            mission = owner;
            duty = GetComponent<MR2FLYNpcDutyAgent>();
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            nextSense = Time.time+Random.Range(0f,0.3f);
            previousDronePosition = owner.Drone.transform.position;
        }

        private void FixedUpdate() { TryEmergencyDodge(); }

        private void Update()
        {
            if (mission == null || !mission.IsActive || duty.IsDead) return;
            if (IsDodging) return;
            if (Reaction==NpcReaction.Dodge)
            {
                agent.acceleration = previousAcceleration;
                animator.speed = 1;
                Reaction = afterDodge;
                animationState = null;
                nextMove = 0;
            }
            TryEmergencyDodge();
            if (IsDodging) return;
            if (Time.time>=nextSense)
            {
                nextSense = Time.time+0.3f;
                HasVisualContact = false;
                if (mission.Drone.IsFlying)
                {
                    Vector3 position = mission.Drone.transform.position;
                    Vector3 delta = position-(transform.position+Vector3.up*1.5f);
                    bool visible = delta.magnitude<=visionDistance && Vector3.Angle(transform.forward,delta)<=visionAngle*0.5f && ClearSight(position);
                    if (visible)
                    {
                        sightEvidence += .3f;
                    }
                    else sightEvidence = 0;
                    HasVisualContact = visible && sightEvidence>=sightConfirmSeconds;
                    if (HasVisualContact)
                    {
                        ReceiveThreat(position,true);
                    }
                    else if (delta.magnitude<=hearingDistance && (Reaction==NpcReaction.Duty || Reaction==NpcReaction.Investigate))
                        ReceiveThreat(position+Random.insideUnitSphere*4f,false);
                }
                else sightEvidence = 0;
            }
            if (Reaction==NpcReaction.Duty) return;
            if (pendingHelp>0 && Time.time>=pendingHelp) { pendingHelp=0; CallForSupport(); }
            if (Time.time-lastContact>memorySeconds)
            {
                Reaction = NpcReaction.Duty;
                duty.SetThreatened(false);
                agent.speed = 1.7f;
                if (alert != null) Destroy(alert.gameObject);
                HasCover = false;
                return;
            }
            if (alert != null && Camera.main != null) alert.transform.rotation = Camera.main.transform.rotation;
            if (callUntil>0)
            {
                if (Time.time<callUntil) return;
                callUntil = 0;
                if (agent.hasPath) agent.isStopped = false;
                animationState = null;
            }
            if (Reaction==NpcReaction.Counterfire)
            {
                agent.isStopped = true;
                var look = LastKnownPosition-transform.position;
                look.y = 0;
                if (look.sqrMagnitude>0.1f) transform.rotation = Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(look),180f*Time.deltaTime);
                var pose = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
                if (!pose.IsName("Shoot") || pose.normalizedTime>=1f) Play("Aim");
                if (HasVisualContact && Time.time>=nextShot)
                {
                    nextShot = Time.time+1.4f;
                    ShotsFired++;
                    var tracer = new GameObject("NPC Warning Shot").AddComponent<LineRenderer>();
                    tracer.sharedMaterial = mission.WarningShotMaterial;
                    tracer.startWidth = 0.035f;
                    tracer.endWidth = 0.012f;
                    tracer.positionCount = 2;
                    tracer.SetPosition(0,transform.position+Vector3.up*1.3f+transform.forward*0.4f);
                    tracer.SetPosition(1,LastKnownPosition+Random.insideUnitSphere*2f);
                    Destroy(tracer.gameObject,0.08f);
                    animator.CrossFadeInFixedTime("Shoot",0.06f);
                    animationState = null;
                }
            }
            else
            {
                if (Time.time>=nextMove)
                {
                    nextMove = Time.time+2.5f;
                    if (Reaction==NpcReaction.Cover || Reaction==NpcReaction.Flee)
                    {
                        if (!HasCover || !HiddenAt(CoverDestination,LastKnownPosition))
                        {
                            HasCover = TryFindCover(LastKnownPosition,out var cover);
                            if (HasCover) { CoverDestination = cover; MoveTo(cover,4.5f); }
                            else MoveNear(transform.position+(transform.position-LastKnownPosition).normalized*22f,10f,4.5f);
                        }
                    }
                    else MoveNear(LastKnownPosition,Reaction==NpcReaction.Respond ? 5f : 8f,Reaction==NpcReaction.Respond ? 3.2f : 1.7f);
                }
                Play(agent.velocity.sqrMagnitude>0.05f ? (Reaction==NpcReaction.Investigate ? "Walk" : "Run") : "Crouch");
            }
        }

        private void TryEmergencyDodge()
        {
            if (mission==null || !mission.IsActive || duty.IsDead) return;
            Vector3 position = mission.Drone.transform.position;
            Vector3 movement = position-previousDronePosition;
            bool striking = mission.Drone.IsFlying && mission.Drone.IsStrikeMode;
            Vector3 body = transform.position+Vector3.up*.9f;
            float along = movement.sqrMagnitude>.001f ? Mathf.Clamp01(Vector3.Dot(body-previousDronePosition,movement)/movement.sqrMagnitude) : 0;
            Vector3 nearest = previousStrike && striking ? previousDronePosition+movement*along : position;
            previousDronePosition = position;
            previousStrike = striking;
            if (!striking || IsDodging || Time.time<nextDodge ||
                Vector3.Distance(body,nearest)>dodgeTriggerDistance || !agent.isOnNavMesh) return;

            Vector3 incoming = position-transform.position;
            incoming.y = 0;
            Vector3 side = incoming.sqrMagnitude>.05f ? Vector3.Cross(Vector3.up,incoming.normalized) : transform.right;
            if (Random.value<.5f) side = -side;
            NavMeshPath route = null;
            for (int option=0;option<2;option++)
            {
                Vector3 direction = option==0 ? side : -side;
                var filter = new NavMeshQueryFilter {agentTypeID=agent.agentTypeID,areaMask=agent.areaMask};
                if (!NavMesh.SamplePosition(transform.position+direction*dodgeTravelDistance,out var hit,1,filter)) continue;
                bool blocked = false;
                foreach (var collision in Physics.CapsuleCastAll(transform.position+Vector3.up*.5f,transform.position+Vector3.up*1.4f,.3f,
                    direction,dodgeTravelDistance,~0,QueryTriggerInteraction.Ignore))
                    if (!collision.transform.IsChildOf(transform) && !collision.transform.IsChildOf(mission.Drone.transform)) { blocked=true; break; }
                if (blocked) continue;
                var candidate = new NavMeshPath();
                if (!agent.CalculatePath(hit.position,candidate) || candidate.status!=NavMeshPathStatus.PathComplete) continue;
                float length = 0;
                for (int i=1;i<candidate.corners.Length;i++) length += Vector3.Distance(candidate.corners[i-1],candidate.corners[i]);
                if (length>dodgeTravelDistance*1.5f) continue;
                route = candidate;
                transform.rotation = Quaternion.LookRotation(direction);
                break;
            }
            ReceiveThreat(position,true);
            afterDodge = duty.Duty==NpcDuty.Guard ? NpcReaction.Counterfire : NpcReaction.Cover;
            Reaction = NpcReaction.Dodge;
            HasCover = false;
            dodgeUntil = Time.time+dodgeSeconds;
            nextDodge = Time.time+dodgeCooldown;
            previousAcceleration = agent.acceleration;
            agent.acceleration = 40;
            if (route!=null)
            {
                agent.isStopped = false;
                agent.speed = dodgeTravelDistance/dodgeSeconds*1.2f;
                agent.SetPath(route);
            }
            else { agent.ResetPath(); agent.isStopped=true; }
            LastDodgeAnimation = duty.Duty==NpcDuty.Guard && route!=null ? "DodgeRoll" : "DodgeSlide";
            float clipSeconds = dodgeSeconds;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name==LastDodgeAnimation) { clipSeconds=clip.length; break; }
            animator.speed = clipSeconds/dodgeSeconds;
            animator.CrossFadeInFixedTime(LastDodgeAnimation,.035f);
            animationState = LastDodgeAnimation;
            EmergencyDodges++;
        }

        public void ReceiveThreat(Vector3 position,bool directSight)
        {
            if (duty == null || duty.IsDead) return;
            LastKnownPosition = position;
            lastContact = Time.time;
            if (directSight && pendingHelp<=0 && Time.time>=nextHelp) pendingHelp = Time.time+helpCallDelay;
            NpcReaction response = directSight ? duty.Duty==NpcDuty.Guard ? NpcReaction.Counterfire
                : duty.Duty==NpcDuty.Patrol || prefersCover ? NpcReaction.Cover : NpcReaction.Flee
                : Reaction==NpcReaction.Duty ? NpcReaction.Investigate : Reaction;
            if (Reaction!=response)
            {
                Reaction = response;
                duty.SetThreatened(true);
                if (agent.isOnNavMesh) agent.ResetPath();
                nextMove = 0;
                animationState = null;
                HasCover = false;
            }
            if (alert==null)
            {
                alert = new GameObject("Local Alert").AddComponent<TextMesh>();
                alert.transform.SetParent(transform,false);
                alert.transform.localPosition = Vector3.up*2.5f;
                alert.text = "!";
                alert.fontSize = 64;
                alert.characterSize = 0.13f;
                alert.anchor = TextAnchor.MiddleCenter;
                alert.color = new Color(1f,0.3f,0.08f);
            }
        }

        private void CallForSupport()
        {
            nextHelp = Time.time+helpCallCooldown;
            MR2FLYNpcDutyAgent first = null, second = null;
            float firstDistance = relayDistance, secondDistance = relayDistance;
            foreach (var other in mission.Roster)
            {
                if (other==duty || other.IsDead || other.Duty!=NpcDuty.Guard) continue;
                float distance = Vector3.Distance(other.transform.position,transform.position);
                if (distance<firstDistance) { second=first; secondDistance=firstDistance; first=other; firstDistance=distance; }
                else if (distance<secondDistance) { second=other; secondDistance=distance; }
            }
            if (first==null) return;
            HelpCalls++;
            if (duty.Duty!=NpcDuty.Guard)
            {
                callUntil = Time.time+.9f;
                agent.isStopped = true;
                Play("Call");
            }
            first.GetComponent<MR2FLYNpcAwareness>().ReceiveSupport(LastKnownPosition);
            if (second!=null) second.GetComponent<MR2FLYNpcAwareness>().ReceiveSupport(LastKnownPosition);
        }

        private void ReceiveSupport(Vector3 position)
        {
            if (duty==null || duty.IsDead || IsDodging || HasVisualContact || Reaction==NpcReaction.Counterfire) return;
            SupportCallsReceived++;
            LastKnownPosition = position;
            lastContact = Time.time;
            Reaction = NpcReaction.Respond;
            duty.SetThreatened(true);
            nextMove = 0;
            HasCover = false;
            animationState = null;
        }

        public bool TryFindCover(Vector3 threat,out Vector3 destination)
        {
            destination = default;
            float best = float.PositiveInfinity;
            foreach (var obstacle in Physics.OverlapSphere(transform.position,coverSearchRadius,~0,QueryTriggerInteraction.Ignore))
            {
                if (obstacle is TerrainCollider || obstacle.GetComponentInParent<NavMeshAgent>()!=null || obstacle.transform.IsChildOf(mission.Drone.transform)) continue;
                var bounds = obstacle.bounds;
                if (bounds.size.y<1.4f) continue;
                Vector3 away = bounds.center-threat;
                away.y = 0;
                if (away.sqrMagnitude<.1f) continue;
                away.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up,away);
                float edge = new Vector2(bounds.extents.x,bounds.extents.z).magnitude+1f;
                for (int i=-1;i<=1;i++)
                {
                    Vector3 center = bounds.center+away*edge+side*i*1.7f;
                    if (!mission.TryChooseGround(center,2f,out var point)) continue;
                    float distance = Vector3.Distance(point,transform.position);
                    if (distance>coverSearchRadius+5f || distance>=best || !HiddenAt(point,threat)) continue;
                    var path = new NavMeshPath();
                    if (!agent.CalculatePath(point,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                    best = distance;
                    destination = point;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        public bool HiddenAt(Vector3 point,Vector3 threat) => !ClearSight(threat,point+Vector3.up*1.5f) && !ClearSight(threat,point+Vector3.up*.8f);

        private bool MoveTo(Vector3 point,float speed)
        {
            var path = new NavMeshPath();
            if (!agent.CalculatePath(point,path) || path.status!=NavMeshPathStatus.PathComplete) return false;
            agent.isStopped = false;
            agent.speed = speed;
            agent.SetPath(path);
            return true;
        }
        private void MoveNear(Vector3 center,float radius,float speed)
        {
            for (int i=0;i<8;i++)
                if (mission.TryChooseGround(center,radius,out var point) && MoveTo(point,speed)) return;
        }

        private bool ClearSight(Vector3 position) => ClearSight(transform.position+Vector3.up*1.5f,position);
        private bool ClearSight(Vector3 start,Vector3 end)
        {
            foreach (var hit in Physics.RaycastAll(start,(end-start).normalized,Vector3.Distance(start,end),~0,QueryTriggerInteraction.Ignore))
                if (hit.transform.GetComponentInParent<MR2FLYNpcDutyAgent>()==null && !hit.transform.IsChildOf(mission.Drone.transform)) return false;
            return true;
        }
        private void Play(string state)
        {
            if (animationState==state) return;
            animationState = state;
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(state,0.15f);
        }
    }
}
