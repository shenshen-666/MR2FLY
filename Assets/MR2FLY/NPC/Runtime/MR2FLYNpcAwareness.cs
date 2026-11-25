using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>威脅反應。Alarm＝邊跑邊喊同伴、Radio＝停下用無線電呼叫士兵／坦克。</summary>
    public enum NpcReaction { Duty, Investigate, Flee, Cover, Counterfire, Respond, Dodge, Radio, ArmUp }

    /// <summary>消息來源；可信度依序遞減。</summary>
    public enum ThreatSource { Sight, Radio, Shout, Gunfire, Hearing }

    /// <summary>
    /// NPC 的感知與威脅反應（Utility AI）。
    /// 每次思考時依「自己知道什麼」（看見／聽見／同伴喊叫／無線電／槍聲與其可信度）、
    /// 是否正暴露在無人機視線下、與威脅的距離、自己是否持槍，替每種反應評分並選出最高者：
    /// 躲避視線、撤離到安全距離、喊同伴快逃、到安全處後無線電呼叫士兵、士兵前往偵查或開火擊落、請求坦克。
    /// </summary>
    [RequireComponent(typeof(MR2FLYNpcDutyAgent))]
    public sealed class MR2FLYNpcAwareness : MonoBehaviour
    {
        [Tooltip("目視最遠距離，牆壁及地形會遮住視線。")]
        [SerializeField] private float visionDistance = 45f;
        [Tooltip("士兵向前的完整視野角度。")]
        [Range(20,180)] [SerializeField] private float visionAngle = 90f;
        [Tooltip("附近正在飛行的無人機可被聽見的距離；俯衝時聲音更大，距離加倍。")]
        [SerializeField] private float hearingDistance = 14f;
        [Tooltip("必須持續看見無人機多久才確認威脅，避免視野邊緣瞬間開火。")]
        [Min(.1f)] [SerializeField] private float sightConfirmSeconds = .6f;
        [Tooltip("沒有任何新消息多久後，認為威脅已過去並回到平時作息。")]
        [SerializeField] private float memorySeconds = 12f;
        [Tooltip("呼喊同伴的聲音傳播距離；聽到的人會跟著躲避或前來支援。")]
        [SerializeField] private float relayDistance = 42f;
        [Tooltip("非守衛是否較傾向就近躲進掩體；未勾選時較傾向先撤離。")]
        [SerializeField] private bool prefersCover;
        [Tooltip("尋找能同時遮住頭部與身體的掩體範圍，候選點必須有完整導航路徑。")]
        [Min(5f)] [SerializeField] private float coverSearchRadius = 30f;
        [Tooltip("到達安全處後，至少等待幾秒才拿起無線電呼叫（先喘口氣、確認安全）。")]
        [Min(0f)] [SerializeField] private float helpCallDelay = 1.2f;
        [Tooltip("同一人兩次無線電呼叫的最短間隔。")]
        [Min(1f)] [SerializeField] private float helpCallCooldown = 8f;
        [Tooltip("無人機俯衝到身體附近多少公尺時觸發緊急閃避；普通飛行不觸發。")]
        [Min(.5f)] [SerializeField] private float dodgeTriggerDistance = 3f;
        [Tooltip("俯衝預判秒數：依無人機目前速度推算，預計在這幾秒內會衝到身邊（觸發距離內）就提前翻滾／滑步。0＝只在貼身時才閃。")]
        [Range(0f, 2f)] [SerializeField] private float dodgeWarningSeconds = .8f;
        [Tooltip("緊急翻滾／滑步最多移動幾公尺；必須有合法且無障礙的導航路徑。")]
        [Min(.5f)] [SerializeField] private float dodgeTravelDistance = 2.2f;
        [Tooltip("緊急閃避動作播放秒數；動畫會配合此時間加速，完成後恢復原反應。")]
        [Min(.2f)] [SerializeField] private float dodgeSeconds = .65f;
        [Tooltip("兩次緊急閃避的最短間隔，避免在同一次近距俯衝中不斷翻滾。")]
        [Min(1f)] [SerializeField] private float dodgeCooldown = 3f;
        [Tooltip("非戰鬥人員認為「夠遠、安全」的距離（公尺）；到這距離外才會停下呼叫。")]
        [Min(10f)] [SerializeField] private float safeDistance = 55f;
        [Tooltip("無線電可呼叫到的士兵範圍（公尺）。")]
        [Min(20f)] [SerializeField] private float radioDistance = 260f;
        [Tooltip("士兵步槍有效射程（公尺）；超過不開火，改為接近。")]
        [Min(10f)] [SerializeField] private float fireRange = 90f;
        [Tooltip("士兵單發基礎命中率；距離與無人機速度會再降低。")]
        [Range(0f,1f)] [SerializeField] private float hitChance = .22f;
        [Tooltip("附近聽得到槍聲的距離（公尺）；聽到的人會跟著警戒。")]
        [Min(5f)] [SerializeField] private float gunfireHearing = 70f;
        [Tooltip("士兵持續交戰多少秒仍未擊落時，用無線電請求坦克支援。")]
        [Min(1f)] [SerializeField] private float armorRequestAfter = 10f;
        [Tooltip("無人機進入這個距離（公尺）就開始感到危險：優先拉開距離、躲到無人機看不到的位置；士兵也會先找掩護再反擊。")]
        [Min(5f)] [SerializeField] private float dangerDistance = 18f;
        [Tooltip("無人機近到這個距離（公尺）時完全以保命為優先，不會站在空地上開火。")]
        [Min(1f)] [SerializeField] private float panicDistance = 7f;

        private MR2FLYBattlefieldMission mission;
        private MR2FLYNpcDutyAgent duty;
        private NavMeshAgent agent;
        private Animator animator;
        private MR2FLYNpcGrounding grounding;
        private MR2FLYNpcRifleAim rifleAim;
        private float nextSense, lastContact, nextMove, nextShot, nextShout, shoutUntil;
        private float confidence, sightEvidence, nextHelp, callUntil, dodgeUntil, nextDodge, previousAcceleration;
        private float safeSince, engagedSince, nextArmorRequest, lastSeen = -99f;
        private bool coverFailed, informedArmor;
        private int incidentCalls, incidentShouts;
        private MR2FLYActivitySpot armory;
        private float armUntil, exposedSince;
        public int ArmedUp { get; private set; }
        private TextMesh alert;
        private string animationState;
        private ThreatSource source;
        private NpcReaction afterDodge;
        private Vector3 previousDronePosition, droneVelocity, velocitySample;
        private float previousDroneSampleTime;
        private bool previousStrike;

        public NpcReaction Reaction { get; private set; }
        public Vector3 LastKnownPosition { get; private set; }
        /// <summary>要看／瞄的位置：看得到就是無人機本身，否則是最後掌握的位置。</summary>
        public Vector3 ThreatPoint => HasVisualContact && mission != null ? mission.Drone.transform.position : LastKnownPosition;
        public float Confidence => Knowledge;
        public ThreatSource Source => source;
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }
        public bool HasVisualContact { get; private set; }
        public bool HasCover { get; private set; }
        public Vector3 CoverDestination { get; private set; }
        public int HelpCalls { get; private set; }
        public int SupportCallsReceived { get; private set; }
        public int ShoutsGiven { get; private set; }
        public int ShoutsHeard { get; private set; }
        public int ArmorRequests { get; private set; }
        public float VisionDistance => visionDistance;
        public float HearingDistance => hearingDistance;
        public bool IsDodging => Time.time<dodgeUntil;
        public int EmergencyDodges { get; private set; }
        public string LastDodgeAnimation { get; private set; }
        public bool IsExposed { get; private set; }
        /// <summary>無人機逼近程度：0＝不在危險距離內，1＝貼身。只有看得到或聽得到無人機時才有值。</summary>
        public float Proximity { get; private set; }
        private float nextReposition;
        private bool repositioning, repositionedOnce;

        /// <summary>給無人機光學標籤顯示的中文反應狀態。</summary>
        public string ReactionLabel
        {
            get
            {
                if (callUntil>Time.time) return "無線電呼叫";
                switch (Reaction)
                {
                    case NpcReaction.Investigate: return "查看動靜";
                    case NpcReaction.Flee: return "撤離中";
                    case NpcReaction.Cover: return IsExposed ? (Proximity>.3f ? "拉開距離" : "尋找掩蔽") : "躲藏中";
                    case NpcReaction.Counterfire: return repositioning ? "轉移射擊位置" : "開火中";
                    case NpcReaction.Respond: return "前往支援";
                    case NpcReaction.Dodge: return "緊急閃避";
                    case NpcReaction.Radio: return "無線電呼叫";
                    case NpcReaction.ArmUp: return "前往取槍";
                    default: return null;
                }
            }
        }

        /// <summary>目前對威脅的把握程度，會隨時間遞減。</summary>
        private float Knowledge => lastContact<=0 ? 0 : confidence*Mathf.Clamp01(1-(Time.time-lastContact)/(memorySeconds*traits.fearMemory));
        private NpcPersonalityTraits traits = NpcPersonalityTraits.Neutral;
        /// <summary>個性數值（沒有個性元件時為中性）。</summary>
        public NpcPersonalityTraits Personality => traits;
        private float SafeDistance => safeDistance*traits.fleeDistance;

        public void Initialize(MR2FLYBattlefieldMission owner)
        {
            mission = owner;
            duty = GetComponent<MR2FLYNpcDutyAgent>();
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            grounding = animator.GetComponent<MR2FLYNpcGrounding>();
            var personality = GetComponent<MR2FLYNpcPersonality>();
            traits = personality != null ? personality.Traits : NpcPersonalityTraits.Neutral;
            nextSense = Time.time+Random.Range(0f,0.3f);
            previousDronePosition = owner.Drone.transform.position;
        }

        private void FixedUpdate() { TryEmergencyDodge(); }

        private NpcReaction squadFavored = NpcReaction.Duty;
        private float squadBonus, squadUntil, suppressedUntil;

        /// <summary>小隊決策分派的角色：在這段時間內偏好某種反應（例如斷後的人偏好反擊、其他人偏好掩蔽）。</summary>
        public void SetSquadBias(NpcReaction favored, float bonus, float seconds)
        {
            squadFavored = favored; squadBonus = bonus; squadUntil = Time.time + seconds;
        }

        /// <summary>小隊下令執行特定行動（上車、護送目標撤往森林）：這段時間個人警覺不接管，照命令移動。</summary>
        public void Suppress(float seconds)
        {
            suppressedUntil = Time.time + seconds;
            if (Reaction != NpcReaction.Duty || duty.IsThreatened)
            {
                Reaction = NpcReaction.Duty;
                duty.SetThreatened(false);
                if (agent.isOnNavMesh) agent.ResetPath();
            }
        }

        public bool Suppressed => Time.time < suppressedUntil;

        private void Update()
        {
            if (mission == null || !mission.IsActive || duty.IsDead || duty.Suspended) return;
            if (Suppressed) return;
            if (IsDodging) return;
            if (Reaction==NpcReaction.Dodge)
            {
                agent.acceleration = previousAcceleration;
                animator.speed = 1;
                if (grounding != null) grounding.FootIkEnabled = true;
                Reaction = afterDodge;
                animationState = null;
                nextMove = 0;
            }
            TryEmergencyDodge();
            if (IsDodging) return;
            if (Time.time>=nextSense)
            {
                nextSense = Time.time+0.3f;
                Sense();
                if (Reaction!=NpcReaction.Duty || Knowledge>0) Decide();
            }
            if (Reaction==NpcReaction.Duty) return;
            if (alert != null && Camera.main != null) alert.transform.rotation = Camera.main.transform.rotation;
            if (alert != null && Time.time>shoutUntil && alert.text!="!") ShowAlert(null);
            Act();
        }

        // ───────────────────────── 感知 ─────────────────────────

        private void Sense()
        {
            HasVisualContact = false;
            IsExposed = false;
            Proximity = 0;
            if (!mission.Drone.IsFlying) { sightEvidence = 0; return; }
            Vector3 position = mission.Drone.transform.position;
            Vector3 head = transform.position+Vector3.up*1.5f;
            Vector3 delta = position-head;
            float distance = delta.magnitude;
            bool lineOfSight = distance<=visionDistance*1.5f && ClearSight(head,position);
            // 暴露：無人機與自己之間沒有遮擋（無人機看得到我），不論自己是否面向它。
            IsExposed = lineOfSight && Knowledge>.3f;
            if (!IsExposed) exposedSince = 0; else if (exposedSince<=0) exposedSince = Time.time;
            bool visible = lineOfSight && distance<=visionDistance && Vector3.Angle(transform.forward,delta)<=visionAngle*0.5f;
            // 已經知道威脅在哪時，會主動抬頭找它，視野放寬。
            if (!visible && lineOfSight && distance<=visionDistance && Knowledge>.5f) visible = true;
            sightEvidence = visible ? sightEvidence+.3f : 0;
            HasVisualContact = visible && sightEvidence>=sightConfirmSeconds/traits.alertness;
            float audible = hearingDistance*traits.alertness*(mission.Drone.IsStrikeMode ? 2f : 1f);
            if (HasVisualContact) Inform(position,1f,ThreatSource.Sight);
            else if (distance<=audible)
            {
                if (Knowledge>.3f)
                {
                    // 已經在警戒：躲起來看不到時，靠螺旋槳聲持續掌握無人機大概在哪（越近越準）
                    LastKnownPosition = position+Random.insideUnitSphere*Mathf.Min(4f,distance*.15f);
                    lastContact = Time.time;
                }
                else Inform(position+Random.insideUnitSphere*4f,.45f,ThreatSource.Hearing);
            }
            // 逼近程度：看得到或聽得到才知道；正朝自己俯衝時當作更近
            if ((HasVisualContact || distance<=audible) && Knowledge>0)
            {
                float effective = distance;
                if (mission.Drone.IsStrikeMode && droneVelocity.sqrMagnitude>4f && Vector3.Dot(droneVelocity,head-position)>0) effective *= .6f;
                float far = dangerDistance*(1f+.3f*Mathf.Max(0,traits.Fear));
                Proximity = Mathf.Clamp01(Mathf.InverseLerp(far,Mathf.Min(panicDistance,far-1f),effective));
            }
        }

        /// <summary>收到一則威脅消息；可信度較高或較新的消息會更新認知。</summary>
        private void Inform(Vector3 position,float certainty,ThreatSource from)
        {
            if (duty == null || duty.IsDead) return;
            float current = Knowledge;
            if (certainty>=current*.8f || from<=source)
            {
                LastKnownPosition = position;
                source = from;
                confidence = Mathf.Max(certainty,current);
            }
            lastContact = Time.time;
            if (from==ThreatSource.Sight) lastSeen = Time.time;
            if (!duty.IsThreatened)
            {
                duty.SetThreatened(true);
                if (agent.isOnNavMesh) agent.ResetPath();
                nextMove = 0;
                HasCover = false;
                coverFailed = false;
                informedArmor = false;
                safeSince = 0;
            }
            ShowAlert(null);
        }

        /// <summary>外部直接告知威脅（測試及舊流程使用）。</summary>
        public void ReceiveThreat(Vector3 position,bool directSight)
        {
            if (duty == null || duty.IsDead) return;
            Inform(position,directSight ? 1f : .45f,directSight ? ThreatSource.Sight : ThreatSource.Hearing);
            if (directSight) { sightEvidence = sightConfirmSeconds; nextShout = Mathf.Min(nextShout,Time.time); }
            Decide();
        }

        /// <summary>聽到同伴喊「快跑／快躲」。</summary>
        public void HearShout(Vector3 position,MR2FLYNpcAwareness from)
        {
            if (duty == null || duty.IsDead || from==this) return;
            ShoutsHeard++;
            // 聽到後下一次思考（約 0.3 秒內）才反應，像真人一樣有反應時間，也避免同幀連鎖。
            Inform(position+Random.insideUnitSphere*6f,.7f,ThreatSource.Shout);
        }

        /// <summary>聽到附近槍聲。</summary>
        public void HearGunfire(Vector3 threat)
        {
            if (duty == null || duty.IsDead || HasVisualContact) return;
            Inform(threat+Random.insideUnitSphere*10f,.5f,ThreatSource.Gunfire);
        }

        /// <summary>士兵收到無線電支援請求。</summary>
        public void ReceiveSupport(Vector3 position)
        {
            if (duty==null || duty.IsDead || IsDodging || HasVisualContact || Reaction==NpcReaction.Counterfire) return;
            SupportCallsReceived++;
            Speak(MR2FLYNpcSpeech.SupportReply);
            Inform(position,.85f,ThreatSource.Radio);
            if (mission != null && mission.IsActive) Decide();
        }

        // ───────────────────────── Utility 決策 ─────────────────────────

        private void Decide()
        {
            if (IsDodging || callUntil>Time.time) return;
            float knowledge = Knowledge;
            if (knowledge<=0.02f) { ReturnToDuty(); return; }
            TryShout();

            float distance = Vector3.Distance(transform.position,LastKnownPosition);
            bool armed = duty.IsArmed;
            bool safe = !IsExposed && (distance>=SafeDistance || (HasCover && Vector3.Distance(transform.position,CoverDestination)<1.5f && HiddenAt(transform.position,LastKnownPosition)));
            if (safe) { if (safeSince<=0) safeSince = Time.time; } else safeSince = 0;

            // 個性：fear 為 -1（勇敢）～ 0（一般）～ 1（膽小）；中性時所有倍率都是 1。
            float fear = traits.Fear;
            NpcReaction best = NpcReaction.Duty;
            float near = Proximity;   // 無人機逼近程度：越近越以保命為先
            float bestScore = (.15f+(1-knowledge)*.5f)*(1f-.35f*Mathf.Max(0,fear))*(1f-near);   // 膽小的人不急著回去工作；無人機在身邊時絕不回去工作
            void Consider(NpcReaction option,float score)
            {
                if (option==Reaction) score += .12f; // 慣性，避免來回切換
                if (option==squadFavored && score>0 && Time.time<squadUntil) score += squadBonus;   // 小隊分派的角色
                if (score>bestScore) { bestScore = score; best = option; }
            }

            // 只是聽到聲音：一般人會去查看；膽小的人直接當成危險（躲／逃），不會靠近查看。
            bool vague = source==ThreatSource.Hearing && knowledge<.6f && fear<.5f;
            Consider(NpcReaction.Investigate,vague ? .5f*Mathf.Max(0,1f-fear)*(1f-near) : 0);
            if (armed)
            {
                // 士兵：無人機遠時開火；逼近時先脫離、找掩護，等它離開危險距離再從有視線的位置反擊。
                Consider(NpcReaction.Counterfire,HasVisualContact && Vector3.Distance(transform.position,mission.Drone.transform.position)<=fireRange ? 1f-.8f*near : 0);
                Consider(NpcReaction.Respond,!HasVisualContact && !vague ? (.55f+.35f*knowledge)*(1f-near) : 0);
                float takeCover = Mathf.Max(IsExposed && !HasVisualContact ? .35f : 0,near>0 ? (.3f+1.1f*near)*(1f+.3f*fear) : 0);
                Consider(NpcReaction.Cover,takeCover);
            }
            else
            {
                // 躲了 4 秒還是暴露（例如無人機在頭頂低空盤旋）：這裡躲不住，改考慮撤離或拿槍。
                bool coverUseless = IsExposed && exposedSince>0 && Time.time-exposedSince>4f;
                // 無人機逼近時：先就近躲到它看不到的地方（空地上跑最危險），躲不住才拉開距離。
                Consider(NpcReaction.Cover,vague && near<=0 ? 0 : Mathf.Max(knowledge,near)*(IsExposed ? 1f : .6f)*(prefersCover ? 1.1f : .9f)*(coverFailed ? .3f : 1f)*(coverUseless ? .5f : 1f)*(1f+.8f*fear)*(1f+1.2f*near));
                Consider(NpcReaction.Flee,vague && near<=0 ? 0 : (Mathf.Max(knowledge,near)*(distance<SafeDistance ? .85f : .2f)*(prefersCover ? .85f : 1.05f)+(coverFailed ? .25f : 0))*(1f+.6f*fear)*(1f+.5f*near));
                // 每次事件最多呼叫兩次；已經有士兵在處理就不再重複呼叫。無人機還在附近時先別停下來講無線電。
                bool canCall = safe && near<.3f && knowledge>.4f && Time.time>=nextHelp && safeSince>0 && Time.time-safeSince>=helpCallDelay &&
                    incidentCalls<2 && !HelpOnTheWay();
                Consider(NpcReaction.Radio,canCall ? .95f : 0);
                // 附近有武器架：巡邏員很想、補給兵有點想去拿槍反擊；暴露在無人機下時先保命。
                if (armory != null && armory.Rack != null && armory.Rack.Available == 0) armory = null;   // 槍被拿光了
                if (!vague && duty.CanArmUp && (armory != null || (armory = duty.NearestArmory(150f, true)) != null))
                {
                    float eager = duty.Duty==NpcDuty.Patrol ? 1.25f : .9f;
                    float rackDistance = Vector3.Distance(transform.position,armory.transform.position);
                    Consider(NpcReaction.ArmUp,eager*(.55f+.45f*knowledge)*(IsExposed ? .85f : 1f)/(1f+rackDistance/250f)*Mathf.Max(0,1f-1.2f*fear)*(1f-near));
                }
            }

            if (best==Reaction) return;
            if (best==NpcReaction.Duty) { ReturnToDuty(); return; }
            if (best==NpcReaction.Respond) hasRespondTarget = false;
            Reaction = best;
            if (best!=NpcReaction.Counterfire) { engagedSince = 0; repositioning = false; repositionedOnce = false; }
            if (best!=NpcReaction.ArmUp) armUntil = 0;
            if (agent.isOnNavMesh && best!=NpcReaction.Radio) agent.ResetPath();
            nextMove = 0;
            animationState = null;
            if (best==NpcReaction.Radio) BeginRadioCall();
            else if (best==NpcReaction.Flee) Speak(MR2FLYNpcSpeech.Flee);
            else if (best==NpcReaction.Cover && !duty.IsArmed && Random.value<.5f) Speak(MR2FLYNpcSpeech.Hide);
        }

        /// <summary>說出情境台詞（字幕）：方位、距離以自己與威脅位置計算。</summary>
        private void Speak(string[] pool) => MR2FLYNpcSpeech.Say(duty,MR2FLYNpcSpeech.Line(pool,transform.position,LastKnownPosition,duty.Camp));

        /// <summary>無線電範圍內是否已有士兵正前往支援或交戰中。</summary>
        private bool HelpOnTheWay()
        {
            foreach (var other in mission.Roster)
            {
                if (other==null || other==duty || other.IsDead || !other.IsArmed) continue;
                var sense = other.GetComponent<MR2FLYNpcAwareness>();
                if (sense==null || (sense.Reaction!=NpcReaction.Respond && sense.Reaction!=NpcReaction.Counterfire)) continue;
                if (Vector3.Distance(other.transform.position,LastKnownPosition)<radioDistance) return true;
            }
            return false;
        }

        private void ReturnToDuty()
        {
            incidentCalls = 0; incidentShouts = 0;
            if (Reaction==NpcReaction.Duty && !duty.IsThreatened) return;
            Reaction = NpcReaction.Duty;
            confidence = 0;
            lastContact = 0;
            duty.SetThreatened(false);
            agent.speed = 1.7f;
            if (alert != null) Destroy(alert.gameObject);
            HasCover = false;
            engagedSince = 0;
        }

        // ───────────────────────── 執行 ─────────────────────────

        private void Act()
        {
            if (callUntil>0)
            {
                agent.isStopped = true;
                Play("Call");
                if (Time.time<callUntil) return;
                callUntil = 0;
                CallForSupport();
                Reaction = duty.IsArmed ? NpcReaction.Respond : NpcReaction.Cover;
                animationState = null;
                nextMove = 0;
                return;
            }

            switch (Reaction)
            {
                case NpcReaction.ArmUp: ArmUp(); break;
                case NpcReaction.Counterfire: Engage(); break;
                case NpcReaction.Cover: Hide(); break;
                case NpcReaction.Flee: Evacuate(); break;
                case NpcReaction.Respond: Respond(); break;
                case NpcReaction.Investigate: Approach(8f,1.7f,"Walk"); break;
            }
        }

        /// <summary>跑到武器架拿槍；拿到後立刻以士兵身分重新判斷（偵查或開火）。</summary>
        private void ArmUp()
        {
            if (armory==null) { Reaction = NpcReaction.Cover; return; }
            if (armUntil>0)
            {
                agent.isStopped = true;
                Play("PickUp");
                if (Time.time<armUntil) return;
                armUntil = 0;
                if (!duty.TakeRifle(armory))
                {
                    // 跑到槍架卻已經被拿光：改去躲避
                    ShowAlert("沒槍了！"); Speak(MR2FLYNpcSpeech.NoRifle);
                    shoutUntil = Time.time+1.2f;
                    armory = null;
                    Reaction = NpcReaction.Cover;
                    nextMove = 0;
                    return;
                }
                ArmedUp++;
                ShowAlert("拿到槍了！"); Speak(MR2FLYNpcSpeech.GotRifle);
                shoutUntil = Time.time+1.2f;
                animationState = null;
                Reaction = NpcReaction.Respond;
                nextMove = 0;
                Decide();
                return;
            }
            if (Time.time>=nextMove)
            {
                nextMove = Time.time+2f;
                MoveTo(armory.AccessPoint(transform.position),4.6f);
            }
            if (Vector3.Distance(transform.position,armory.transform.position)<1.8f)
            {
                armUntil = Time.time+1.2f;
                Vector3 look = armory.transform.position-transform.position; look.y = 0;
                if (look.sqrMagnitude>.01f) transform.rotation = Quaternion.LookRotation(look);
            }
            Play("Run");
        }

        /// <summary>
        /// 士兵前往支援：遠處先接近；已經在無人機附近（約 40m 內）就不再往它底下跑，
        /// 改找保持距離、看得到天空、最好旁邊有掩體的射擊位置。
        /// </summary>
        private Vector3 respondTarget;
        private bool hasRespondTarget;

        /// <summary>
        /// 支援：前往「通報當時」的位置（只靠聽到的不會一路跟著移動中的無人機跑），親眼看到才更新目的地；
        /// 失去蹤影 8 秒（無人機飛走了）就原地警戒、持槍四處搜索，不再追。
        /// </summary>
        private void Respond()
        {
            if (!hasRespondTarget || HasVisualContact) { respondTarget = LastKnownPosition; hasRespondTarget = true; }
            float distance = Vector3.Distance(transform.position,respondTarget);
            bool lost = Time.time-lastContact>8f && !HasVisualContact;
            if (Time.time>=nextMove)
            {
                nextMove = Time.time+2.5f;
                if (lost) agent.isStopped = true;
                else if (distance>40f) MoveNear(respondTarget,22f,3.4f);
                else if (TryFindFiringPosition(respondTarget,out var spot)) MoveTo(spot,3.6f);
                else agent.isStopped = true;
            }
            if (agent.velocity.sqrMagnitude>0.05f && !lost) Play("Run");
            else
            {
                Vector3 look = respondTarget-transform.position; look.y = 0;
                if (lost) transform.rotation *= Quaternion.Euler(0,Mathf.Sin(Time.time*.9f)*45f*Time.deltaTime,0);   // 警戒：持槍左右搜索
                else if (look.sqrMagnitude>.1f) transform.rotation = Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(look),120f*Time.deltaTime);
                Play("Aim");
            }
        }

        private void Engage()
        {
            Vector3 drone = mission.Drone.transform.position;
            // 確保自身安全：無人機逼近、或站在空曠處時，先跑到保持距離且靠近掩體、仍看得到無人機的位置再開火。
            if (Time.time>=nextReposition)
            {
                nextReposition = Time.time+2.5f;
                bool wantMove = Proximity>.05f || (!repositionedOnce && !NearCover(transform.position));
                if (wantMove && TryFindFiringPosition(drone,out var spot) && Vector3.Distance(spot,transform.position)>1.5f && MoveTo(spot,4.4f))
                {
                    repositioning = true;
                    repositionedOnce = true;
                }
            }
            if (repositioning)
            {
                if (agent.pathPending || agent.remainingDistance>.5f) { Play("Run"); return; }
                repositioning = false;
            }
            agent.isStopped = true;
            var look = (HasVisualContact ? drone : LastKnownPosition)-transform.position;
            look.y = 0;
            if (look.sqrMagnitude>0.1f) transform.rotation = Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(look),180f*Time.deltaTime);
            var pose = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            string shoot = duty.MapAnimation("Shoot");
            if (!pose.IsName(shoot) || pose.normalizedTime>=1f) Play("Aim");
            if (engagedSince<=0) { engagedSince = Time.time; Speak(MR2FLYNpcSpeech.OpenFire); }
            if (HasVisualContact && Time.time>=nextShot)
            {
                nextShot = Time.time+Random.Range(1.1f,1.6f);
                ShotsFired++;
                if (rifleAim==null && animator!=null) rifleAim = animator.GetComponent<MR2FLYNpcRifleAim>();
                // 從實際槍口射出（模型內建步槍取槍身最前端頂點，手持道具取道具前端）
                Vector3 muzzle = rifleAim!=null ? rifleAim.Muzzle : transform.position+Vector3.up*1.3f+transform.forward*0.4f;
                bool hit = mission.TryHitDrone(muzzle,hitChance,fireRange);
                if (hit) ShotsHit++;
                var tracer = new GameObject("NPC Rifle Tracer").AddComponent<LineRenderer>();
                tracer.sharedMaterial = mission.WarningShotMaterial;
                tracer.startWidth = 0.035f;
                tracer.endWidth = 0.012f;
                tracer.positionCount = 2;
                tracer.SetPosition(0,muzzle);
                tracer.SetPosition(1,drone+(hit ? Vector3.zero : Random.insideUnitSphere*2f));
                Destroy(tracer.gameObject,0.08f);
                animator.CrossFadeInFixedTime(shoot,0.06f);
                animationState = null;
                foreach (var other in mission.Roster)
                {
                    if (other==null || other==duty || other.IsDead) continue;
                    if (Vector3.Distance(other.transform.position,transform.position)>gunfireHearing) continue;
                    other.GetComponent<MR2FLYNpcAwareness>()?.HearGunfire(drone);
                }
            }
            // 持續交戰仍打不下來，請求坦克。
            if (engagedSince>0 && Time.time-engagedSince>armorRequestAfter && Time.time>=nextArmorRequest)
            {
                nextArmorRequest = Time.time+20f;
                if (mission.RequestArmor(LastKnownPosition)) { ArmorRequests++; ShowAlert("請求裝甲支援！"); Speak(MR2FLYNpcSpeech.ArmorCall); }
            }
        }

        private void Hide()
        {
            if (Time.time>=nextMove)
            {
                // 無人機在附近時更頻繁地依它目前的位置（看到或聽到的）重新確認：躲的地方被看到就換地方
                nextMove = Time.time+(Proximity>0 ? .6f : 1.5f);
                if (!HasCover || !HiddenAt(CoverDestination,LastKnownPosition))
                {
                    HasCover = TryFindCover(LastKnownPosition,out var cover);
                    if (HasCover) { CoverDestination = cover; MoveTo(cover,4.5f); coverFailed = false; }
                    else { coverFailed = true; MoveAway(4.5f*(1f+.15f*traits.Fear)); }
                }
            }
            Play(agent.velocity.sqrMagnitude>0.05f ? "Run" : "Crouch");
        }

        private void Evacuate()
        {
            float distance = Vector3.Distance(transform.position,LastKnownPosition);
            if (Time.time>=nextMove)
            {
                nextMove = Time.time+2.5f;
                if (distance<SafeDistance || IsExposed) MoveAway(4.8f*(1f+.15f*traits.Fear));
            }
            Play(agent.velocity.sqrMagnitude>0.05f ? "Run" : "Crouch");
        }

        private void Approach(float radius,float speed,string moving)
        {
            if (Time.time>=nextMove)
            {
                nextMove = Time.time+2.5f;
                MoveNear(LastKnownPosition,radius,speed);
            }
            if (agent.velocity.sqrMagnitude>0.05f) Play(moving);
            else
            {
                // 到了就四處張望搜索。
                transform.rotation *= Quaternion.Euler(0,Mathf.Sin(Time.time*1.3f)*60f*Time.deltaTime,0);
                Play(duty.IsArmed ? "Aim" : "Idle");
            }
        }

        /// <summary>邊跑邊喊：目擊者提醒附近還沒察覺的同伴。</summary>
        private void TryShout()
        {
            // 只有親眼看到的人才會喊；先設冷卻再廣播，避免互相喊叫連鎖。
            if (Time.time-lastSeen>2f || Time.time<nextShout) return;
            nextShout = Time.time+8f;
            bool someone = false;
            foreach (var other in mission.Roster)
            {
                if (other==null || other==duty || other.IsDead) continue;
                if (Vector3.Distance(other.transform.position,transform.position)>relayDistance) continue;
                var sense = other.GetComponent<MR2FLYNpcAwareness>();
                if (sense==null) continue;
                someone = true;
                sense.HearShout(LastKnownPosition,this);
            }
            if (!someone) return;
            ShoutsGiven++;
            ShowAlert(duty.IsArmed ? "敵機！" : "快躲起來！");
            // 第一次發現要大喊；之後同一事件只偶爾補一句「它還在…」，避免一直重複同一句
            if (incidentShouts++ == 0) Speak(duty.IsArmed ? MR2FLYNpcSpeech.SpotArmed : MR2FLYNpcSpeech.SpotUnarmed);
            else if (Random.value < .3f) Speak(MR2FLYNpcSpeech.SpotRepeat);
            shoutUntil = Time.time+1.8f;
        }

        private void BeginRadioCall()
        {
            callUntil = Time.time+1.8f;
            nextHelp = Time.time+helpCallCooldown;
            agent.isStopped = true;
            animationState = null;
            ShowAlert("呼叫支援…");
            Speak(MR2FLYNpcSpeech.RadioCall);
            shoutUntil = callUntil;
        }

        /// <summary>無線電呼叫範圍內最近的士兵（最多兩名）；找不到士兵或威脅已持續很久時請求坦克。</summary>
        private void CallForSupport()
        {
            nextHelp = Time.time+helpCallCooldown;
            incidentCalls++;
            MR2FLYNpcDutyAgent first = null, second = null;
            float firstDistance = radioDistance, secondDistance = radioDistance;
            foreach (var other in mission.Roster)
            {
                if (other==duty || other==null || other.IsDead || !other.IsArmed) continue;
                var sense = other.GetComponent<MR2FLYNpcAwareness>();
                if (sense==null || sense.Reaction==NpcReaction.Counterfire) continue;
                float distance = Vector3.Distance(other.transform.position,transform.position);
                if (distance<firstDistance) { second=first; secondDistance=firstDistance; first=other; firstDistance=distance; }
                else if (distance<secondDistance) { second=other; secondDistance=distance; }
            }
            HelpCalls++;
            if (first!=null) first.GetComponent<MR2FLYNpcAwareness>().ReceiveSupport(LastKnownPosition);
            if (second!=null) second.GetComponent<MR2FLYNpcAwareness>().ReceiveSupport(LastKnownPosition);
            if ((first==null || incidentCalls>=2) && !informedArmor && mission.RequestArmor(LastKnownPosition))
            {
                informedArmor = true;
                ArmorRequests++;
            }
        }

        // ───────────────────────── 緊急閃避 ─────────────────────────

        private void TryEmergencyDodge()
        {
            if (mission==null || !mission.IsActive || duty.IsDead) return;
            Vector3 position = mission.Drone.transform.position;
            Vector3 movement = position-previousDronePosition;
            bool striking = mission.Drone.IsFlying && mission.Drone.IsStrikeMode;
            Vector3 body = transform.position+Vector3.up*.9f;
            float along = movement.sqrMagnitude>.001f ? Mathf.Clamp01(Vector3.Dot(body-previousDronePosition,movement)/movement.sqrMagnitude) : 0;
            Vector3 nearest = previousStrike && striking ? previousDronePosition+movement*along : position;
            // 預判：用目前速度往前推，看無人機接下來是否會衝到身邊
            float sampleDt = Time.time-previousDroneSampleTime;
            if (!striking) { droneVelocity = Vector3.zero; previousDroneSampleTime = Time.time; velocitySample = position; }
            else if (sampleDt>=.015f)
            {
                if (previousStrike) droneVelocity = (position-velocitySample)/sampleDt;
                previousDroneSampleTime = Time.time; velocitySample = position;
            }
            previousDronePosition = position;
            previousStrike = striking;
            float missDistance = Vector3.Distance(body,nearest);
            if (dodgeWarningSeconds>0 && droneVelocity.sqrMagnitude>16f)
            {
                float ahead = Mathf.Clamp(Vector3.Dot(body-position,droneVelocity)/droneVelocity.sqrMagnitude,0,dodgeWarningSeconds);
                missDistance = Mathf.Min(missDistance,Vector3.Distance(body,position+droneVelocity*ahead));
            }
            if (!striking || IsDodging || Time.time<nextDodge ||
                missDistance>dodgeTriggerDistance || !agent.isOnNavMesh) return;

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
            Inform(position,1f,ThreatSource.Sight);
            afterDodge = duty.IsArmed ? NpcReaction.Counterfire : NpcReaction.Cover;
            Reaction = NpcReaction.Dodge;
            callUntil = 0;
            HasCover = false;
            dodgeUntil = Time.time+dodgeSeconds;
            nextDodge = Time.time+dodgeCooldown;
            previousAcceleration = agent.acceleration;
            agent.acceleration = 40;
            if (grounding != null) grounding.FootIkEnabled = false;
            if (route!=null)
            {
                agent.isStopped = false;
                agent.speed = dodgeTravelDistance/dodgeSeconds*1.2f;
                agent.SetPath(route);
            }
            else { agent.ResetPath(); agent.isStopped=true; }
            LastDodgeAnimation = duty.IsArmed && route!=null ? "DodgeRoll" : "DodgeSlide";
            float clipSeconds = dodgeSeconds;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
                if (clip.name==LastDodgeAnimation) { clipSeconds=clip.length; break; }
            animator.speed = clipSeconds/dodgeSeconds;
            animator.CrossFadeInFixedTime(LastDodgeAnimation,.035f);
            animationState = LastDodgeAnimation;
            EmergencyDodges++;
            Speak(MR2FLYNpcSpeech.Dodge);
        }

        // ───────────────────────── 掩體與移動 ─────────────────────────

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
                    // 偏好離威脅較遠的掩體：同樣距離時，越遠離威脅分數越好。
                    float cost = distance-Vector3.Distance(point,threat)*.3f;
                    if (distance>coverSearchRadius+5f || cost>=best || !HiddenAt(point,threat)) continue;
                    var path = new NavMeshPath();
                    if (!agent.CalculatePath(point,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                    best = cost;
                    destination = point;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        /// <summary>
        /// 士兵的射擊位置：往遠離無人機的方向找 4–14m 內、看得到無人機、與它保持距離的點，
        /// 旁邊有高於 1.2m 的掩體（帳篷、沙包、建築、車輛）者優先。
        /// </summary>
        private bool TryFindFiringPosition(Vector3 threat,out Vector3 spot)
        {
            spot = default;
            float best = float.PositiveInfinity;
            Vector3 away = transform.position-threat; away.y = 0;
            away = away.sqrMagnitude>.1f ? away.normalized : -transform.forward;
            float wanted = Mathf.Min(dangerDistance*1.2f,fireRange*.6f);
            for (int i=0;i<12;i++)
            {
                Vector3 direction = Quaternion.Euler(0,Random.Range(-80f,80f),0)*away;
                if (!mission.TryChooseGround(transform.position+direction*Random.Range(4f,14f),2.5f,out var point)) continue;
                Vector3 flat = point-threat; flat.y = 0;
                float standoff = flat.magnitude;
                float travel = Vector3.Distance(point,transform.position);
                float cost = travel*.12f+Mathf.Max(0,wanted-standoff)*.35f-(NearCover(point) ? 2f : 0);
                if (cost>=best || !ClearSight(point+Vector3.up*1.5f,threat)) continue;
                var path = new NavMeshPath();
                if (!agent.CalculatePath(point,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                best = cost;
                spot = point;
            }
            return !float.IsPositiveInfinity(best);
        }

        /// <summary>附近 2.2m 內有可依託的掩體（高度 1.2m 以上的實體，不含地形與人員）。</summary>
        private bool NearCover(Vector3 point)
        {
            foreach (var c in Physics.OverlapSphere(point+Vector3.up*.8f,2.2f,~0,QueryTriggerInteraction.Ignore))
            {
                if (c is TerrainCollider || c.GetComponentInParent<NavMeshAgent>()!=null || c.transform.IsChildOf(mission.Drone.transform)) continue;
                if (c.bounds.size.y>=1.2f) return true;
            }
            return false;
        }

        public bool HiddenAt(Vector3 point,Vector3 threat) => !ClearSight(threat,point+Vector3.up*1.5f) && !ClearSight(threat,point+Vector3.up*.8f);

        /// <summary>往遠離威脅的方向撤離，盡量挑無人機看不到的落點。</summary>
        private void MoveAway(float speed)
        {
            Vector3 away = transform.position-LastKnownPosition;
            away.y = 0;
            away = away.sqrMagnitude>.1f ? away.normalized : -transform.forward;
            Vector3 fallback = default;
            bool hasFallback = false;
            for (int i=0;i<8;i++)
            {
                Vector3 direction = Quaternion.Euler(0,Random.Range(-40f,40f),0)*away;
                Vector3 center = transform.position+direction*Random.Range(18f,26f);
                if (!mission.TryChooseGround(center,6f,out var point)) continue;
                var path = new NavMeshPath();
                if (!agent.CalculatePath(point,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                if (HiddenAt(point,LastKnownPosition)) { MoveTo(point,speed); return; }
                if (!hasFallback) { fallback = point; hasFallback = true; }
            }
            if (hasFallback) MoveTo(fallback,speed);
        }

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

        private bool ClearSight(Vector3 start,Vector3 end)
        {
            foreach (var hit in Physics.RaycastAll(start,(end-start).normalized,Vector3.Distance(start,end),~0,QueryTriggerInteraction.Ignore))
                if (hit.transform.GetComponentInParent<MR2FLYNpcDutyAgent>()==null && !hit.transform.IsChildOf(mission.Drone.transform)) return false;
            return true;
        }

        /// <summary>移除頭上的警示字（死亡時呼叫）。</summary>
        public void HideAlert()
        {
            if (alert != null) Destroy(alert.gameObject);
            alert = null;
        }

        private void ShowAlert(string text)
        {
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
            if (text!=null) { alert.text = text; alert.characterSize = .05f; }
            else if (Time.time>shoutUntil) { alert.text = "!"; alert.characterSize = .13f; }
        }

        private void Play(string state)
        {
            state = duty.MapAnimation(state);
            if (animationState==state) return;
            animationState = state;
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(state,0.15f);
        }
    }
}
