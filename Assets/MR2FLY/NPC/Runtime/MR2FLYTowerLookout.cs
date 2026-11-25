using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 哨塔上的瞭望員，有自己的作息：
    /// 掃視（舉望遠鏡）→ 休息（望遠鏡垂掛胸前、倚欄杆或肉眼張望）→ 偶爾用無線電定時回報。
    /// 發現無人機：先大喊示警，放下望遠鏡用無線電通報士兵，再舉起望遠鏡追蹤。
    /// 望遠鏡在眼前與胸前之間平滑移動，舉起時雙手以 IK 扶住。放在人形 Animator 所在物件上。
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class MR2FLYTowerLookout : MonoBehaviour
    {
        private enum Mode { Scan, Rest, RoutineCall, AlertCall, Track }

        [Tooltip("所屬營地編號。")]
        [SerializeField] private int camp;
        [Tooltip("用望遠鏡能看到無人機的最遠距離（公尺）。")]
        [Min(10f)] [SerializeField] private float spotDistance = 150f;
        [Tooltip("沒舉望遠鏡時，肉眼能看到無人機的距離（公尺）。")]
        [Min(5f)] [SerializeField] private float nakedEyeDistance = 60f;
        [Tooltip("掃視時左右轉動的角度範圍（度）。")]
        [Range(0f, 180f)] [SerializeField] private float scanArc = 70f;
        [Tooltip("每次舉望遠鏡掃視的秒數範圍。")]
        [SerializeField] private Vector2 scanSeconds = new Vector2(10f, 20f);
        [Tooltip("每次放下望遠鏡休息的秒數範圍。")]
        [SerializeField] private Vector2 restSeconds = new Vector2(6f, 14f);
        [Tooltip("休息時改為定時無線電回報的機率（0~1）。")]
        [Range(0f, 1f)] [SerializeField] private float routineCallChance = .3f;
        [Tooltip("要連續看到多久才確認是威脅（秒）。")]
        [Min(.1f)] [SerializeField] private float confirmSeconds = 1f;
        [Tooltip("喊叫能傳到的距離（公尺）。")]
        [Min(5f)] [SerializeField] private float shoutDistance = 70f;
        [Tooltip("無線電能通知到士兵的距離（公尺）。")]
        [Min(10f)] [SerializeField] private float radioDistance = 300f;
        [Tooltip("兩次示警的最短間隔（秒）。")]
        [Min(1f)] [SerializeField] private float alertCooldown = 12f;
        [Tooltip("望遠鏡舉起／放下所需秒數。")]
        [Min(.1f)] [SerializeField] private float raiseSeconds = .6f;
        [Tooltip("望遠鏡（有背帶，放下時垂掛胸前）。")]
        [SerializeField] private Transform binoculars;

        private Animator animator;
        private Transform body;
        private MR2FLYBattlefieldMission mission;
        private MR2FLYNpcHandProps hands;
        private Quaternion baseRotation;
        private Mode mode = Mode.Rest;
        private float modeUntil, seen, nextAlert, nextSense, scanPhase, raise, lastSeenTime;
        private Vector3 lookTarget, threat;
        private string animationState, restPose;
        private TextMesh label;
        private float labelUntil;
        private Vector3 eyeOffset;
        private Quaternion eyeRotation = Quaternion.identity;

        public bool IsDead { get; private set; }
        public int Alerts { get; private set; }
        public int RoutineCalls { get; private set; }
        public bool Tracking => mode == Mode.Track;
        public bool BinocularsUp => raise > .5f;
        public string ModeName => mode.ToString();

        public void Configure(int campIndex, Transform glasses, Material strapMat = null) { camp = campIndex; binoculars = glasses; strapMaterial = strapMat; }

        private void Start()
        {
            animator = GetComponent<Animator>();
            body = transform.parent != null ? transform.parent : transform;
            hands = GetComponent<MR2FLYNpcHandProps>();
            baseRotation = body.rotation;
            animator.applyRootMotion = false;
            mission = FindFirstObjectByType<MR2FLYBattlefieldMission>();
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (binoculars != null && head != null)
            {
                // 設定工具把望遠鏡擺在預設姿勢的眼前：記下相對頭骨的位置，舉起時跟著頭轉動。
                eyeOffset = head.InverseTransformPoint(binoculars.position);
                eyeRotation = Quaternion.Inverse(head.rotation) * binoculars.rotation;
                binoculars.SetParent(body, true);   // 之後由程式每幀擺放（眼前或胸前）
            }
            Enter(Random.value < .5f ? Mode.Scan : Mode.Rest);
            modeUntil = Time.time + Random.Range(1f, 8f);
        }

        private void Enter(Mode next)
        {
            mode = next;
            switch (next)
            {
                case Mode.Scan: modeUntil = Time.time + Random.Range(scanSeconds.x, scanSeconds.y); scanPhase = Random.value * 10f; break;
                case Mode.Rest:
                    modeUntil = Time.time + Random.Range(restSeconds.x, restSeconds.y);
                    restPose = animator.HasState(0, Animator.StringToHash("LeanRail")) && Random.value < .5f ? "LeanRail" : "Idle";
                    break;
                case Mode.RoutineCall: modeUntil = Time.time + Random.Range(3f, 5f); RoutineCalls++; Speak(GroundAlarm() ? MR2FLYNpcSpeech.LookoutSearching : MR2FLYNpcSpeech.LookoutRoutine); break;
                case Mode.AlertCall: modeUntil = Time.time + 2.6f; break;
                case Mode.Track: modeUntil = Time.time + 6f; break;
            }
        }

        private void Update()
        {
            if (IsDead) return;
            Sense();
            Quaternion want = baseRotation;
            switch (mode)
            {
                case Mode.Scan:
                    want = baseRotation * Quaternion.Euler(0, Mathf.Sin((Time.time + scanPhase) / 14f * Mathf.PI * 2) * scanArc * .5f, 0);
                    lookTarget = body.position + want * Vector3.forward * 30f + Vector3.up * 1.2f;
                    Play("Idle");
                    if (Time.time >= modeUntil) Enter(Random.value < routineCallChance ? Mode.RoutineCall : Mode.Rest);
                    break;
                case Mode.Rest:
                    want = baseRotation * Quaternion.Euler(0, Mathf.Sin((Time.time + scanPhase) * .2f) * 25f, 0);
                    lookTarget = body.position + want * Vector3.forward * 15f + Vector3.up * 1.0f;
                    Play(restPose);
                    if (Time.time >= modeUntil) Enter(Mode.Scan);
                    break;
                case Mode.RoutineCall:
                case Mode.AlertCall:
                    if (mode == Mode.AlertCall) want = Face(threat);
                    lookTarget = mode == Mode.AlertCall ? threat : body.position + body.forward * 10f + Vector3.up * 1.4f;
                    Play("Call");
                    if (Time.time >= modeUntil)
                    {
                        if (mode == Mode.AlertCall) Radio();
                        Enter(mode == Mode.AlertCall ? Mode.Track : Mode.Rest);
                    }
                    break;
                case Mode.Track:
                    want = Face(threat);
                    lookTarget = threat;
                    Play("Idle");
                    if (Time.time - lastSeenTime > 6f) Enter(Mode.Scan);
                    break;
            }
            body.rotation = Quaternion.RotateTowards(body.rotation, want, (mode == Mode.Track ? 120f : 30f) * Time.deltaTime);
            bool up = mode == Mode.Scan || mode == Mode.Track;
            raise = Mathf.MoveTowards(raise, up ? 1f : 0f, Time.deltaTime / raiseSeconds);
            if (label != null)
            {
                if (Time.time > labelUntil) label.text = "";
                else if (Camera.main != null) label.transform.rotation = Camera.main.transform.rotation;
            }
        }

        private Quaternion Face(Vector3 point)
        {
            Vector3 flat = point - body.position; flat.y = 0;
            return flat.sqrMagnitude > .1f ? Quaternion.LookRotation(flat) : body.rotation;
        }

        private void Sense()
        {
            var drone = mission != null && mission.IsActive ? mission.Drone : null;
            if (drone == null || !drone.IsFlying || Time.time < nextSense) return;
            nextSense = Time.time + .25f;
            Vector3 eye = body.position + Vector3.up * 1.65f;
            Vector3 delta = drone.transform.position - eye;
            bool scoped = BinocularsUp;
            float range = scoped ? spotDistance : nakedEyeDistance;
            float cone = scoped ? 40f : 70f;
            bool inView = delta.magnitude <= range && Vector3.Angle(body.forward, delta) < cone && Clear(eye, drone.transform);
            seen = inView ? seen + .25f : Mathf.Max(0, seen - .25f);
            if (!inView) return;
            threat = drone.transform.position;
            lastSeenTime = Time.time;
            if (seen >= confirmSeconds && Time.time >= nextAlert && mode != Mode.AlertCall)
            {
                nextAlert = Time.time + alertCooldown;
                Shout();
                Enter(Mode.AlertCall);
            }
            else if (mode == Mode.Scan || mode == Mode.Rest) { if (seen >= confirmSeconds) Enter(Mode.Track); }
            else if (mode == Mode.Track) modeUntil = Time.time + 6f;
        }

        private bool Clear(Vector3 eye, Transform drone)
        {
            Vector3 d = drone.position - eye;
            foreach (var hit in Physics.RaycastAll(eye, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(drone) && !hit.transform.IsChildOf(body) && hit.transform.GetComponentInParent<MR2FLYNpcDutyAgent>() == null) return false;
            return true;
        }

        /// <summary>先大喊：附近的人立刻知道。</summary>
        private void Shout()
        {
            Alerts++;
            foreach (var npc in mission.Roster)
            {
                if (npc == null || npc.IsDead) continue;
                var sense = npc.GetComponent<MR2FLYNpcAwareness>();
                if (sense != null && Vector3.Distance(npc.transform.position, body.position) <= shoutDistance) sense.HearShout(threat, null);
            }
            Say("敵機來襲！", 2.5f);
            Speak(MR2FLYNpcSpeech.LookoutSpot);
        }

        /// <summary>無線電通報：範圍內的持槍人員前來支援。</summary>
        private void Radio()
        {
            foreach (var npc in mission.Roster)
            {
                if (npc == null || npc.IsDead || !npc.IsArmed) continue;
                var sense = npc.GetComponent<MR2FLYNpcAwareness>();
                float distance = Vector3.Distance(npc.transform.position, body.position);
                if (sense != null && distance > shoutDistance && distance <= radioDistance) sense.ReceiveSupport(threat);
            }
            Say("已通報支援", 2f);
            Speak(MR2FLYNpcSpeech.LookoutRadio);
        }

        /// <summary>喊叫範圍內有地面人員正在警戒（例行回報就不能說「沒有異狀」）。</summary>
        private bool GroundAlarm()
        {
            if (mission == null || body == null) return false;
            foreach (var npc in mission.Roster)
                if (npc != null && !npc.IsDead && npc.IsThreatened && Vector3.Distance(npc.transform.position, body.position) <= shoutDistance) return true;
            return false;
        }

        /// <summary>說出情境台詞（字幕）；名字固定為「瞭望員＋姓氏」。</summary>
        private void Speak(string[] pool)
        {
            if (IsDead || body == null) return;
            MR2FLYNpcSpeech.Say(body, "瞭望員 " + MR2FLYNpcSpeech.Surname(name), MR2FLYNpcSpeech.Line(pool, body.position, threat, camp));
        }

        private void Say(string text, float seconds)
        {
            if (label == null)
            {
                label = new GameObject("Lookout Alert").AddComponent<TextMesh>();
                label.transform.SetParent(body, false);
                label.transform.localPosition = Vector3.up * 2.4f;
                label.anchor = TextAnchor.MiddleCenter; label.fontSize = 64; label.characterSize = .05f;
                label.color = new Color(1f, .3f, .08f);
            }
            label.text = text;
            labelUntil = Time.time + seconds;
        }

        private void Play(string state)
        {
            if (state == animationState || state == null) return;
            animationState = state;
            animator.CrossFadeInFixedTime(state, .25f);
        }

        /// <summary>被爆炸波及。</summary>
        public void Kill()
        {
            if (IsDead) return;
            IsDead = true;
            raise = 0;
            animator.CrossFadeInFixedTime("Death", .1f);
            if (label != null) Destroy(label.gameObject);
        }

        /// <summary>望遠鏡位置：舉起時在雙眼前，放下時以背帶垂掛胸前，中間平滑過渡。</summary>
        private void LateUpdate()
        {
            if (binoculars == null) return;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            if (head == null || chest == null) return;
            Vector3 face = body.forward;
            Vector3 upPos = head.TransformPoint(eyeOffset);
            Quaternion upRot = head.rotation * eyeRotation;
            // 垂掛在背心／彈袋外側（胸骨前 0.27m、略低於胸骨），鏡筒朝下、目鏡朝上。
            Vector3 downPos = chest.position + face * .245f - Vector3.up * .05f;
            Quaternion downRot = Quaternion.LookRotation(-Vector3.up + face * .2f, face);
            float t = Mathf.SmoothStep(0, 1, raise);
            binoculars.SetPositionAndRotation(Vector3.Lerp(downPos, upPos, t), Quaternion.Slerp(downRot, upRot, t));
            UpdateStrap(chest);
        }

        [Tooltip("望遠鏡背帶材質。")]
        [SerializeField] private Material strapMaterial;
        private LineRenderer strap;

        /// <summary>背帶：從望遠鏡兩側目鏡端繞過後頸。</summary>
        private void UpdateStrap(Transform chest)
        {
            var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            if (neck == null || IsDead) { if (strap != null) strap.enabled = false; return; }
            if (strap == null)
            {
                strap = new GameObject("Binocular Strap").AddComponent<LineRenderer>();
                strap.transform.SetParent(body, false);
                strap.positionCount = 5;
                strap.startWidth = strap.endWidth = .012f;
                strap.numCapVertices = 2;
                if (strapMaterial != null) strap.sharedMaterial = strapMaterial;
            }
            strap.enabled = true;
            Vector3 eyepiece = binoculars.position - binoculars.forward * .03f;
            Vector3 side = body.right;
            Vector3 nape = neck.position - body.forward * .07f + Vector3.up * .02f;
            strap.SetPosition(0, eyepiece + binoculars.right * .045f);
            strap.SetPosition(1, neck.position + side * .075f + body.forward * .01f);
            strap.SetPosition(2, nape);
            strap.SetPosition(3, neck.position - side * .075f + body.forward * .01f);
            strap.SetPosition(4, eyepiece - binoculars.right * .045f);
        }

        private void OnAnimatorIK(int layer)
        {
            if (IsDead) return;
            animator.SetLookAtWeight(1f, .3f, .9f, 0f, .6f);
            animator.SetLookAtPosition(lookTarget);
            float w = Mathf.SmoothStep(0, 1, raise);
            // 舉起時雙手扶住望遠鏡兩側：掌心朝內貼鏡筒、手指從上方包住。
            // 人形 IK 的手部旋轉以 T 字姿勢為基準：右手手指 +X、左手手指 -X，掌心朝 -Y。
            if (binoculars == null) return;
            Vector3 fwd = binoculars.forward, up = binoculars.up, side = binoculars.right;
            Vector3 fingers = (fwd * .5f + up * .87f).normalized;
            float scale = transform.lossyScale.x;
            foreach (var right in new[] { true, false })
            {
                float s = right ? 1f : -1f;
                var goal = right ? AvatarIKGoal.RightHand : AvatarIKGoal.LeftHand;
                var hint = right ? AvatarIKHint.RightElbow : AvatarIKHint.LeftElbow;
                // 打電話時右手交給動畫（話筒貼耳）
                float weight = mode == Mode.RoutineCall || mode == Mode.AlertCall ? (right ? 0f : w) : w;
                animator.SetIKPositionWeight(goal, weight);
                animator.SetIKRotationWeight(goal, weight);
                animator.SetIKHintPositionWeight(hint, weight);
                if (weight <= 0) continue;
                Vector3 barrel = binoculars.position + side * (s * .032f) + fwd * .03f;
                Vector3 palm = barrel + side * (s * .044f) - up * .012f;
                Vector3 wrist = palm - fingers * (.07f * scale);
                Vector3 axisX = right ? fingers : -fingers;
                Vector3 axisY = side * s;                       // 掌心朝鏡筒（內側）→ -Y 指向內側
                animator.SetIKPosition(goal, wrist);
                animator.SetIKRotation(goal, Quaternion.LookRotation(Vector3.Cross(axisX, axisY), axisY));
                animator.SetIKHintPosition(hint, binoculars.position + side * (s * .28f) - up * .32f - fwd * .05f);
            }
        }
    }
}
