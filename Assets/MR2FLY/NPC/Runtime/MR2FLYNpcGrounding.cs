using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 讓人物真正踩在地面上：
    /// 1. 導航網格在坡面、路面會比實際地形高或低，逐幀以射線找出腳下真實地面並修正模型高度。
    /// 2. 近距離時以腳部 IK 讓雙腳貼合斜坡，並放低骨盆避免一腳懸空。
    /// 放在人形 Animator 所在的物件上（OnAnimatorIK 需要），Animator 控制器的圖層須開啟 IK Pass。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class MR2FLYNpcGrounding : MonoBehaviour
    {
        [Tooltip("模型高度修正的最大幅度（公尺）：導航網格與真實地面在陡坡上的落差。")]
        [Min(.1f)] [SerializeField] private float maxCorrection = 1.5f;
        [Tooltip("高度修正的平滑速度；越大越快貼地。")]
        [Min(1f)] [SerializeField] private float followSpeed = 14f;
        [Tooltip("攝影機在此距離內才啟用腳部 IK，節省遠處人物的運算。")]
        [Min(0f)] [SerializeField] private float footIkDistance = 45f;
        [Tooltip("腳踝骨到鞋底的高度（公尺）。")]
        [Min(0f)] [SerializeField] private float ankleHeight = .09f;
        [Tooltip("腳抬高超過此高度（公尺）視為擺動中的腳，不貼地。")]
        [Min(.05f)] [SerializeField] private float plantedLift = .25f;

        private const int DroneLayer = 6;
        private static readonly RaycastHit[] hits = new RaycastHit[12];
        private Animator animator;
        private Transform body;
        private float baseLocalY;
        private float offset;
        private float pelvis;
        private bool footIk;

        /// <summary>死亡、翻滾等全身動作時關閉腳部 IK。</summary>
        public bool FootIkEnabled { get; set; } = true;
        public float CurrentOffset => offset;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            body = transform.parent != null ? transform.parent : transform;
            baseLocalY = body != transform ? transform.localPosition.y : 0;
        }

        private void LateUpdate()
        {
            if (body == transform) return;
            float target = offset;
            // 從頭頂高度往下找：陡坡上導航網格可能比真實地面低超過 1 公尺，從膝蓋高度打下去會打不到地面
            if (TryGround(body.position, body.position.y + 2f, out var ground, out _))
            {
                // 坡上兩腳一前一後：取身體前後各 0.25m 的地面最高點，上坡那隻腳才不會插進坡裡（沒有腳部 IK 時特別明顯）
                Vector3 step = body.forward * .25f;
                if (TryGround(body.position + step, body.position.y + 2f, out float ahead, out _)) ground = Mathf.Max(ground, ahead);
                if (TryGround(body.position - step, body.position.y + 2f, out float behind, out _)) ground = Mathf.Max(ground, behind);
                float correction = ground - body.position.y;
                target = Mathf.Clamp(correction, -maxCorrection, maxCorrection);   // 超過上限也修正到上限，不放棄（否則會整個陷進坡裡）
            }
            offset = Mathf.Lerp(offset, target, 1 - Mathf.Exp(-followSpeed * Time.deltaTime));
            var local = transform.localPosition;
            local.y = baseLocalY + offset;
            transform.localPosition = local;

            var view = Camera.main;
            footIk = FootIkEnabled && view != null && (view.transform.position - body.position).sqrMagnitude < footIkDistance * footIkDistance;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (!footIk || !animator.isHuman)
            {
                pelvis = 0;
                return;
            }
            float groundY = body.position.y + offset;
            Vector3 left = animator.GetIKPosition(AvatarIKGoal.LeftFoot), right = animator.GetIKPosition(AvatarIKGoal.RightFoot);
            Quaternion leftRotation = animator.GetIKRotation(AvatarIKGoal.LeftFoot), rightRotation = animator.GetIKRotation(AvatarIKGoal.RightFoot);
            Foot(left, groundY, out float leftDelta, out float leftWeight, out Vector3 leftNormal);
            Foot(right, groundY, out float rightDelta, out float rightWeight, out Vector3 rightNormal);

            // 放低骨盆讓較低的那隻腳踩得到；不抬高骨盆，避免整個人被頂起。
            float lower = Mathf.Min(0, Mathf.Min(leftWeight > .5f ? leftDelta : 0, rightWeight > .5f ? rightDelta : 0));
            pelvis = Mathf.Lerp(pelvis, lower, 1 - Mathf.Exp(-10 * Time.deltaTime));
            animator.bodyPosition += Vector3.up * pelvis;

            // IK 目標是世界座標：腳維持動畫中離自己腳下地面的高度。
            Apply(AvatarIKGoal.LeftFoot, left + Vector3.up * leftDelta, leftRotation, leftWeight, leftNormal);
            Apply(AvatarIKGoal.RightFoot, right + Vector3.up * rightDelta, rightRotation, rightWeight, rightNormal);
        }

        private void Foot(Vector3 foot, float groundY, out float delta, out float weight, out Vector3 normal)
        {
            float lift = foot.y - ankleHeight - groundY;
            weight = 1 - Mathf.Clamp01(lift / plantedLift);
            delta = 0;
            normal = Vector3.up;
            if (weight <= 0) return;
            if (!TryGround(foot, foot.y + .5f, out var surface, out normal)) { weight = 0; return; }
            delta = surface - groundY;
            if (Mathf.Abs(delta) > .5f) { weight = 0; delta = 0; }
        }

        private void Apply(AvatarIKGoal goal, Vector3 position, Quaternion rotation, float weight, Vector3 normal)
        {
            animator.SetIKPositionWeight(goal, weight);
            animator.SetIKRotationWeight(goal, weight * .7f);
            if (weight <= 0) return;
            animator.SetIKPosition(goal, position);
            animator.SetIKRotation(goal, Quaternion.FromToRotation(Vector3.up, normal) * rotation);
        }

        /// <summary>從指定高度往下找最高的可站立表面（地形或靜態物），排除人物、車輛與無人機。</summary>
        private bool TryGround(Vector3 position, float fromY, out float height, out Vector3 normal)
        {
            height = 0;
            normal = Vector3.up;
            var origin = new Vector3(position.x, fromY, position.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, fromY - position.y + 3f, ~(1 << DroneLayer), QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider;
                if (collider.transform.IsChildOf(body) || collider.GetComponentInParent<NavMeshAgent>() != null) continue;
                float y = MR2FLYMilitaryVehicle.GroundHeight(hits[i]);   // 地形樹碰撞體不算地面
                if (found && y <= height) continue;
                height = y;
                normal = hits[i].normal;
                found = true;
            }
            return found;
        }
    }
}
