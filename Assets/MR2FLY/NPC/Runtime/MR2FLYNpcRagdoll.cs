using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 物理布偶反應（爆炸）：
    /// · 炸死：關閉動畫，11 段剛體＋關節由爆炸衝擊拋飛，靜止後凍結省效能。
    /// · 被震倒（爆炸外圈）：倒地數秒，再從布偶姿勢平滑混合到「起身」動畫，然後恢復反應。
    /// 布偶在第一次需要時才建立，平常沒有任何物理成本。掛在 NPC 根物件上。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MR2FLYNpcRagdoll : MonoBehaviour
    {
        [Tooltip("全身質量（公斤），依身體部位比例分配。")]
        [Min(20f)] [SerializeField] private float totalMass = 75f;
        [Tooltip("被震倒後至少躺幾秒才起身。")]
        [Min(.5f)] [SerializeField] private float knockdownSeconds = 2.2f;
        [Tooltip("從布偶姿勢混合到起身動畫的秒數。")]
        [Min(.05f)] [SerializeField] private float getUpBlendSeconds = .5f;
        [Tooltip("起身動畫（Animator 狀態）播放秒數。")]
        [Min(.2f)] [SerializeField] private float getUpSeconds = 1.6f;
        [Tooltip("死亡後幾秒把布偶凍結（不再做物理計算）。")]
        [Min(1f)] [SerializeField] private float freezeAfterSeconds = 7f;

        private struct Part { public Transform bone; public Rigidbody body; public Collider collider; public float mass; }
        private readonly List<Part> parts = new List<Part>();
        private Animator animator;
        private Transform pelvis, head, chest, thighL, thighR;
        private bool built;
        private Transform[] poseBones;
        private Quaternion[] snapshot;
        private Vector3 pelvisSnapshot;
        private float blendStart = -1;

        public bool IsRagdoll { get; private set; }
        public bool IsKnockedDown { get; private set; }
        public int Knockdowns { get; private set; }

        private void Awake() { animator = GetComponentInChildren<Animator>(); }

        // ───────────────────────── 建立布偶 ─────────────────────────

        private bool Build()
        {
            if (built) return parts.Count > 0;
            built = true;
            if (animator == null || !animator.isHuman) return false;
            Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
            var spine = B(HumanBodyBones.Spine);
            pelvis = spine != null ? spine.parent : B(HumanBodyBones.Hips);       // Survivalist 的 Hips 對應到地面 root，真正骨盆是 spine 的父骨
            chest = B(HumanBodyBones.Chest) ?? spine;
            head = B(HumanBodyBones.Head);
            thighL = B(HumanBodyBones.LeftUpperLeg); thighR = B(HumanBodyBones.RightUpperLeg);
            if (pelvis == null || chest == null || head == null || thighL == null || thighR == null) return false;
            float scale = transform.lossyScale.y;

            var pelvisPart = Add(pelvis, null, .16f, Capsule(pelvis, thighL, thighR, .14f));
            var chestPart = Add(chest, pelvisPart, .26f, CapsuleBetween(chest, head, .15f, .8f));
            Add(head, chestPart, .08f, SphereAt(head, .11f));
            foreach (var side in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
                                         (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand) })
            {
                var upper = B(side.Item1); var lower = B(side.Item2); var hand = B(side.Item3);
                if (upper == null || lower == null || hand == null) continue;
                var u = Add(upper, chestPart, .035f, CapsuleBetween(upper, lower, .055f, 1f));
                Add(lower, u, .03f, CapsuleBetween(lower, hand, .05f, 1.25f));
            }
            foreach (var side in new[] { (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
                                         (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot) })
            {
                var upper = B(side.Item1); var lower = B(side.Item2); var foot = B(side.Item3);
                if (upper == null || lower == null || foot == null) continue;
                var u = Add(upper, pelvisPart, .11f, CapsuleBetween(upper, lower, .08f, 1f));
                Add(lower, u, .06f, CapsuleBetween(lower, foot, .065f, 1.15f));
            }
            // 布偶各段之間不互撞，也不撞自己的配件
            foreach (var a in parts) foreach (var b in parts) if (a.collider != b.collider) Physics.IgnoreCollision(a.collider, b.collider);
            poseBones = animator.GetComponentsInChildren<Transform>();
            snapshot = new Quaternion[poseBones.Length];
            SetPhysics(false);
            return true;

            // 以骨頭局部空間建立膠囊：沿兩骨連線方向
            Collider CapsuleBetween(Transform from, Transform to, float radius, float lengthScale)
            {
                var c = from.gameObject.AddComponent<CapsuleCollider>();
                Vector3 local = from.InverseTransformPoint(to.position) * lengthScale;
                int axis = Mathf.Abs(local.x) > Mathf.Abs(local.y) ? (Mathf.Abs(local.x) > Mathf.Abs(local.z) ? 0 : 2) : (Mathf.Abs(local.y) > Mathf.Abs(local.z) ? 1 : 2);
                c.direction = axis;
                c.center = local * .5f;
                c.radius = radius / Mathf.Max(.01f, scale);
                c.height = Mathf.Max(local.magnitude + c.radius * 2f, c.radius * 2.1f);
                return c;
            }
            Collider Capsule(Transform at, Transform l, Transform r, float radius)
            {
                var c = at.gameObject.AddComponent<BoxCollider>();
                Vector3 a = at.InverseTransformPoint(l.position), b = at.InverseTransformPoint(r.position);
                c.center = (a + b) * .5f;
                Vector3 size = new Vector3(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.z - b.z));
                float t = radius * 2f / Mathf.Max(.01f, scale);
                c.size = new Vector3(Mathf.Max(size.x, t), Mathf.Max(size.y, t), Mathf.Max(size.z, t));
                return c;
            }
            Collider SphereAt(Transform at, float radius)
            {
                var c = at.gameObject.AddComponent<SphereCollider>();
                c.radius = radius / Mathf.Max(.01f, scale);
                c.center = at.InverseTransformDirection(Vector3.up) * c.radius * .6f;
                return c;
            }
        }

        private Rigidbody Add(Transform bone, Rigidbody parent, float massFraction, Collider collider)
        {
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.mass = totalMass * massFraction;
            body.linearDamping = .05f;
            body.angularDamping = .6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (parent != null)
            {
                var joint = bone.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parent;
                joint.enableProjection = true;
                joint.lowTwistLimit = new SoftJointLimit { limit = -30f };
                joint.highTwistLimit = new SoftJointLimit { limit = 30f };
                joint.swing1Limit = new SoftJointLimit { limit = 50f };
                joint.swing2Limit = new SoftJointLimit { limit = 40f };
            }
            parts.Add(new Part { bone = bone, body = body, collider = collider, mass = body.mass });
            return body;
        }

        private void SetPhysics(bool on)
        {
            foreach (var p in parts)
            {
                p.body.isKinematic = !on;
                p.body.detectCollisions = on;
                p.collider.enabled = on;
            }
            // 停用再啟用碰撞器會清掉忽略設定，每次啟用都重設：布偶各段之間不互撞
            if (on) foreach (var a in parts) foreach (var b in parts) if (a.collider != b.collider) Physics.IgnoreCollision(a.collider, b.collider);
        }

        // ───────────────────────── 觸發 ─────────────────────────

        /// <summary>炸死：拋飛後不再起身。</summary>
        public bool Die(Vector3 blast, float power, float radius)
        {
            if (!Activate(blast, power, radius)) return false;
            StartCoroutine(FreezeLater());
            return true;
        }

        /// <summary>被震倒：倒地一段時間後起身，期間暫停作息與反應。</summary>
        public bool Knockdown(Vector3 blast, float power, float radius)
        {
            if (IsRagdoll || !Activate(blast, power, radius)) return false;
            IsKnockedDown = true;
            Knockdowns++;
            StartCoroutine(GetUpRoutine());
            return true;
        }

        private bool Activate(Vector3 blast, float power, float radius)
        {
            if (!Build()) return false;
            var agent = GetComponent<NavMeshAgent>();
            Vector3 carry = agent != null && agent.enabled ? agent.velocity : Vector3.zero;
            if (agent != null && agent.enabled && agent.isOnNavMesh) { agent.isStopped = true; agent.updatePosition = false; agent.updateRotation = false; }
            foreach (var g in GetComponentsInChildren<MR2FLYNpcGrounding>()) g.enabled = false;
            animator.enabled = false;
            IsRagdoll = true;
            SetPhysics(true);
            foreach (var p in parts)
            {
                p.body.linearVelocity = carry;
                p.body.AddExplosionForce(power, blast, radius, 1.1f, ForceMode.VelocityChange);
                p.body.AddTorque(Random.insideUnitSphere * power * .4f, ForceMode.VelocityChange);
            }
            return true;
        }

        private IEnumerator FreezeLater()
        {
            yield return new WaitForSeconds(freezeAfterSeconds);
            float wait = 0;
            while (wait < 6f && parts.Exists(p => p.body.linearVelocity.sqrMagnitude > .04f)) { wait += .5f; yield return new WaitForSeconds(.5f); }
            SetPhysics(false);    // 屍體定格在最後姿勢
        }

        private IEnumerator GetUpRoutine()
        {
            yield return new WaitForSeconds(knockdownSeconds);
            float wait = 0;
            var pelvisBody = parts[0].body;
            while (wait < 3f && pelvisBody.linearVelocity.sqrMagnitude > .09f) { wait += .2f; yield return new WaitForSeconds(.2f); }

            // 記下布偶姿勢
            for (int i = 0; i < poseBones.Length; i++) snapshot[i] = poseBones[i].localRotation;
            pelvisSnapshot = pelvis.position;

            // 角色根移到骨盆落點；起身動畫的起始是仰躺、頭朝角色後方 → 以頭的方向決定朝向
            Vector3 headDir = head.position - pelvis.position; headDir.y = 0;
            Vector3 ground = pelvis.position;
            if (Physics.Raycast(pelvis.position + Vector3.up, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) ground.y = hit.point.y;
            else ground.y = transform.position.y;
            SetPhysics(false);
            transform.SetPositionAndRotation(new Vector3(pelvis.position.x, ground.y, pelvis.position.z),
                headDir.sqrMagnitude > .01f ? Quaternion.LookRotation(-headDir.normalized) : transform.rotation);
            // 根移動會帶動骨架：把骨盆與各骨頭放回布偶姿勢，再交給混合
            pelvis.position = pelvisSnapshot;
            for (int i = 0; i < poseBones.Length; i++) poseBones[i].localRotation = snapshot[i];
            animator.enabled = true;
            animator.Play(animator.HasState(0, Animator.StringToHash("GetUp")) ? "GetUp" : "Idle", 0, 0);
            blendStart = Time.time;
            yield return new WaitForSeconds(getUpSeconds);

            blendStart = -1;
            var agent = GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled)
            {
                agent.Warp(transform.position);
                agent.updatePosition = true; agent.updateRotation = true;
            }
            foreach (var g in GetComponentsInChildren<MR2FLYNpcGrounding>(true)) g.enabled = true;
            IsRagdoll = false;
            IsKnockedDown = false;
        }

        /// <summary>動畫更新後，把骨頭從布偶姿勢平滑混合到起身動畫。</summary>
        private void LateUpdate()
        {
            if (blendStart < 0) return;
            float t = Mathf.Clamp01((Time.time - blendStart) / getUpBlendSeconds);
            if (t >= 1f) return;
            float w = 1f - Mathf.SmoothStep(0, 1, t);
            for (int i = 0; i < poseBones.Length; i++)
                poseBones[i].localRotation = Quaternion.Slerp(poseBones[i].localRotation, snapshot[i], w);
            pelvis.position = Vector3.Lerp(pelvis.position, pelvisSnapshot, w);
        }
    }
}
