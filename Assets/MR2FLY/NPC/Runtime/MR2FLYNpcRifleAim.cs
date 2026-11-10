using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 持槍姿態：
    /// 1. 瞄準／射擊時用 Humanoid 注視 IK 讓脊椎與頭部轉向無人機（會抬頭、上半身與槍一起朝天上瞄）；
    ///    警戒中的人則只轉頭盯著無人機看或聽到的位置。
    /// 2. 控制器若有「RifleUpper」上半身圖層：走路、蹲下等腿部動作由一般 Humanoid 動畫負責，
    ///    雙手仍維持持槍姿勢；本身就是持槍動作（待機、跑步、瞄準、射擊）與倒地、閃避、起身時關閉。
    /// 放在人形 Animator 所在物件上，基礎圖層須開啟 IK Pass。
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DefaultExecutionOrder(-50)]   // 先擺好手臂，再讓 MR2FLYNpcHandProps 依手的位置對準步槍道具
    public sealed class MR2FLYNpcRifleAim : MonoBehaviour
    {
        [Tooltip("瞄準時上半身（脊椎）轉向目標的比例；越高越會整個上半身仰起來瞄。")]
        [Range(0f, 1f)] [SerializeField] private float aimBodyWeight = .8f;
        [Tooltip("瞄準時頭部轉向目標的比例。")]
        [Range(0f, 1f)] [SerializeField] private float aimHeadWeight = 1f;
        [Tooltip("警戒（未開火）時頭部盯著無人機的比例。")]
        [Range(0f, 1f)] [SerializeField] private float alertHeadWeight = .75f;
        [Tooltip("轉向限制：0＝不限制，1＝完全不轉；避免頭與脊椎扭到不自然的角度。")]
        [Range(0f, 1f)] [SerializeField] private float clampWeight = .4f;
        [Tooltip("姿勢切換的平滑速度（每秒）。")]
        [Min(.5f)] [SerializeField] private float blendSpeed = 4f;
        [Header("低持槍（Low Ready）")]
        [Tooltip("未警戒時（待機、一般走路）槍口往下壓的角度（度）；0＝維持平端。警戒後自動回到平端持槍。")]
        [Range(0f, 80f)] [SerializeField] private float lowReadyDown = 45f;
        [Tooltip("低持槍時槍口往身體左側偏的角度（度），讓槍斜放在身前。")]
        [Range(0f, 60f)] [SerializeField] private float lowReadyAcross = 35f;

        private Animator animator;
        private MR2FLYNpcDutyAgent duty;
        private MR2FLYNpcAwareness sense;
        private int upperLayer = -1;
        private float weight, body, head, upperWeight, lowReady;

        // 只有待機與一般走路使用低持槍；蹲下、瞄準、射擊等都屬於警戒動作，維持原本持槍。
        private static readonly int[] LowReadyStates =
        {
            Animator.StringToHash("Idle"), Animator.StringToHash("Walk"), Animator.StringToHash("RifleIdle"), Animator.StringToHash("RifleRun"),
        };
        private Vector3 target;

        private static readonly int[] RifleStates =
        {
            Animator.StringToHash("Idle"), Animator.StringToHash("Run"), Animator.StringToHash("Aim"), Animator.StringToHash("Shoot"),
            Animator.StringToHash("Death"), Animator.StringToHash("DodgeRoll"), Animator.StringToHash("DodgeSlide"), Animator.StringToHash("GetUp"),
        };

        private void Awake()
        {
            animator = GetComponent<Animator>();
            duty = GetComponentInParent<MR2FLYNpcDutyAgent>();
            sense = GetComponentInParent<MR2FLYNpcAwareness>();
            handProps = GetComponent<MR2FLYNpcHandProps>();
            upperLayer = animator.GetLayerIndex("RifleUpper");
            FindBakedMuzzle();
        }

        private MR2FLYNpcHandProps handProps;
        private Transform rightHand, leftHand, propRifle;
        private Vector3 bakedMuzzle;      // 模型本身內建步槍（蒙皮在右手）的槍口，右手骨骼座標
        private bool hasBakedMuzzle;
        private float propLength;

        /// <summary>
        /// 槍口世界座標（子彈曳光從這裡射出）：
        /// 手上有步槍道具時取道具最前端；模型內建步槍時取右手上離手最遠的槍身頂點；都沒有時沿右手→左手方向往前推。
        /// </summary>
        public Vector3 Muzzle
        {
            get
            {
                var gun = handProps != null ? handProps.Rifle : null;
                if (gun != null)
                {
                    if (gun != propRifle) { propRifle = gun; propLength = FrontExtent(gun); }
                    return gun.position + gun.forward * propLength;
                }
                if (rightHand == null) return transform.position + Vector3.up * 1.4f + transform.forward * .5f;
                if (hasBakedMuzzle) return rightHand.TransformPoint(bakedMuzzle);
                Vector3 barrel = leftHand != null ? leftHand.position - rightHand.position : transform.forward;
                return leftHand != null ? leftHand.position + barrel.normalized * .35f : rightHand.position + transform.forward * .6f;
            }
        }

        /// <summary>槍管指向（握把→槍口）。</summary>
        public Vector3 BarrelDirection
        {
            get
            {
                var gun = handProps != null ? handProps.Rifle : null;
                if (gun != null) return gun.forward;
                if (rightHand == null) return transform.forward;
                Vector3 d = Muzzle - rightHand.position;
                return d.sqrMagnitude > .01f ? d.normalized : transform.forward;
            }
        }

        private static float FrontExtent(Transform gun)
        {
            float front = 0;
            foreach (var r in gun.GetComponentsInChildren<MeshFilter>())
            {
                if (r.sharedMesh == null) continue;
                var b = r.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    front = Mathf.Max(front, Vector3.Dot(r.transform.TransformPoint(corner) - gun.position, gun.forward));
                }
            }
            return front;
        }

        /// <summary>模型內建步槍：在完全蒙皮到右手的頂點中找離手最遠者當槍口（至少 40cm 才算是槍）。</summary>
        private void FindBakedMuzzle()
        {
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (rightHand == null) return;
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                int bone = System.Array.IndexOf(skin.bones, rightHand);
                if (bone < 0) continue;
                var vertices = mesh.vertices;
                var weights = mesh.boneWeights;
                var bind = mesh.bindposes[bone];
                float best = 0;
                for (int i = 0; i < vertices.Length && i < weights.Length; i++)
                {
                    if (weights[i].boneIndex0 != bone || weights[i].weight0 < .99f) continue;
                    var local = bind.MultiplyPoint3x4(vertices[i]);
                    if (local.sqrMagnitude > best) { best = local.sqrMagnitude; bakedMuzzle = local; }
                }
                hasBakedMuzzle = best > 0 && Vector3.Distance(rightHand.position, rightHand.TransformPoint(bakedMuzzle)) > .4f;
                if (hasBakedMuzzle) return;
            }
        }

        private void Update()
        {
            float wantWeight = 0, wantBody = 0, wantHead = 0;
            if (duty != null && !duty.IsDead && sense != null && sense.enabled && sense.Reaction != NpcReaction.Duty && sense.Confidence > .1f)
            {
                target = sense.ThreatPoint;
                bool aiming = duty.IsArmed && (sense.Reaction == NpcReaction.Counterfire ||
                    (sense.Reaction == NpcReaction.Respond && sense.HasVisualContact));
                if (aiming) { wantWeight = 1; wantBody = aimBodyWeight; wantHead = aimHeadWeight; }
                else if (sense.Reaction != NpcReaction.Dodge) { wantWeight = alertHeadWeight; wantHead = 1; }
            }
            float step = blendSpeed * Time.deltaTime;
            weight = Mathf.MoveTowards(weight, wantWeight, step);
            body = Mathf.MoveTowards(body, wantBody, step);
            head = Mathf.MoveTowards(head, wantHead, step);

            var info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            bool dead = duty != null && duty.IsDead;
            // 未警戒（照常執勤）且手上有槍：待機、走路都把槍斜放身前、槍口朝下。
            bool alert = sense != null && sense.enabled && sense.Reaction != NpcReaction.Duty;
            bool holdsRifle = duty != null && duty.IsArmed;
            // 只套用在模型內建步槍的武裝士兵；拿道具步槍的巡邏兵維持原本動畫。
            bool propRifle = handProps != null && handProps.Rifle != null;
            bool lowered = holdsRifle && !propRifle && !dead && !alert && System.Array.IndexOf(LowReadyStates, info.shortNameHash) >= 0;
            lowReady = Mathf.MoveTowards(lowReady, lowered ? 1f : 0f, step);

            if (upperLayer < 0) return;
            bool ownRifleClip = System.Array.IndexOf(RifleStates, info.shortNameHash) >= 0;
            upperWeight = Mathf.MoveTowards(upperWeight, ownRifleClip || dead ? 0f : 1f, 6f * Time.deltaTime);
            animator.SetLayerWeight(upperLayer, upperWeight);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0) return;
            if (weight <= .001f) return;
            animator.SetLookAtWeight(weight, body, head, head, clampWeight);
            animator.SetLookAtPosition(target);
        }

        // ───── 低持槍（Low Ready）：動畫算完後直接擺手臂骨骼，雙手固定在槍上、不跟著走路擺動 ─────
        private Transform rUpper, rLower, rHand, lUpper, lLower, lHand, chest;

        private void LateUpdate()
        {
            if (lowReady <= .001f || !FindArmBones()) return;

            // 依胸腔與身體朝向算出握把（右手）與護木（左手）的位置，不依賴任何動畫片段，
            // 因此待機、走路、跑步都一樣；尺寸依手臂長度縮放以適用不同骨架。
            Vector3 fwd = transform.forward, right = transform.right, up = transform.up;
            float s = (Vector3.Distance(rUpper.position, rLower.position) + Vector3.Distance(rLower.position, rHand.position)) / .55f;
            Vector3 gripTarget = chest.position + (right * .1f + fwd * .3f - up * .06f) * s;
            Vector3 barrel = Quaternion.AngleAxis(-lowReadyAcross, up) * Quaternion.AngleAxis(lowReadyDown, right) * fwd;
            Vector3 supportTarget = gripTarget + barrel * .3f * s;

            Vector3 grip = Vector3.Lerp(rHand.position, gripTarget, lowReady);
            Vector3 support = Vector3.Lerp(lHand.position, supportTarget, lowReady);
            Reach(rUpper, rLower, rHand, grip, rUpper.position + (right * .25f - up * .35f - fwd * .1f) * s);
            Reach(lUpper, lLower, lHand, support, lUpper.position + (-right * .25f - up * .35f) * s);

            // 模型內建的步槍跟著右手轉：把右手轉到槍管對準算好的方向。道具步槍由 MR2FLYNpcHandProps 依雙手自動對準。
            if (handProps == null || handProps.Rifle == null)
            {
                Vector3 current = BarrelDirection;
                Vector3 want = Vector3.Slerp(current, barrel, lowReady);
                rHand.rotation = Quaternion.FromToRotation(current, want) * rHand.rotation;
            }
        }

        private bool FindArmBones()
        {
            if (rUpper != null) return true;
            rUpper = animator.GetBoneTransform(HumanBodyBones.RightUpperArm); rLower = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            lUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm); lLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (chest == null) chest = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (rUpper == null || rLower == null || rHand == null || lUpper == null || lLower == null || lHand == null || chest == null) { enabled = false; return false; }
            return true;
        }

        /// <summary>兩節骨骼 IK：讓手腕到達 target，手肘朝 hint 方向彎。</summary>
        private static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
        {
            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, end.position);
            Vector3 toTarget = target - upper.position;
            float c = Mathf.Clamp(toTarget.magnitude, .01f, a + b - .001f);
            Vector3 dir = toTarget.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(hint - upper.position, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();
            float along = (a * a - b * b + c * c) / (2f * c);
            float side = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 elbow = upper.position + dir * along + bend * side;
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, target - lower.position) * lower.rotation;
        }

        /// <summary>目前低持槍的程度（0＝平端，1＝完全槍口朝下），供驗證使用。</summary>
        public float LowReady => lowReady;
    }
}
