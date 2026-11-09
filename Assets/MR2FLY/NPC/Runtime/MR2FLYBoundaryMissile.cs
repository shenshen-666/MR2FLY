using System;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 擊落擅離作戰區無人機的防空飛彈：從遠處發射、加速、比例導引追蹤，避開地形，靠近到引信距離即引爆。
    /// 尾焰與光源會閃爍；煙跡是世界座標粒子，飛彈消失後會留在空中慢慢散去。
    /// 回放時只當外觀使用（不追蹤、不引爆），由回放逐格擺放。
    /// </summary>
    public sealed class MR2FLYBoundaryMissile : MonoBehaviour
    {
        [Header("飛行")]
        [Tooltip("發射瞬間的速度（公尺／秒）。")]
        [Min(10f)] [SerializeField] private float launchSpeed = 120f;
        [Tooltip("最高速度（公尺／秒）。約 1 馬赫的近程防空飛彈。")]
        [Min(10f)] [SerializeField] private float maxSpeed = 290f;
        [Tooltip("加速度（公尺／秒²）。")]
        [Min(1f)] [SerializeField] private float acceleration = 140f;
        [Tooltip("最大轉向角速度（度／秒）。")]
        [Min(10f)] [SerializeField] private float turnRate = 150f;
        [Tooltip("近炸引信距離（公尺）：與無人機距離小於此值即引爆。")]
        [Min(.5f)] [SerializeField] private float fuseDistance = 6f;
        [Tooltip("離地面至少保持的高度（公尺），距離目標很近時才允許壓低。")]
        [Min(0f)] [SerializeField] private float terrainClearance = 18f;
        [Tooltip("最長飛行秒數；超過即在無人機旁引爆，避免追不到卡住流程。")]
        [Min(2f)] [SerializeField] private float maxFlightSeconds = 14f;

        [Header("特效")]
        [Tooltip("尾焰（閃爍縮放）。")]
        [SerializeField] private Transform flame;
        [Tooltip("尾焰照明。")]
        [SerializeField] private Light flameLight;
        [Tooltip("煙跡粒子：飛彈引爆後脫離並留在空中散去。")]
        [SerializeField] private ParticleSystem smoke;
        [Tooltip("引擎聲（3D 音源，循環）。")]
        [SerializeField] private AudioSource motor;

        [Header("中止攻擊")]
        [Tooltip("中止攻擊後掠過無人機時保持的側向距離（公尺）。")]
        [Min(10f)] [SerializeField] private float passClearance = 70f;
        [Tooltip("繞到無人機後方多遠（公尺）才在空中自毀。")]
        [Min(10f)] [SerializeField] private float behindDistance = 90f;

        private Transform target, watch;
        private float divertSide = 1f;
        private Rigidbody targetBody;
        private Action<Vector3> onHit, onSelfDestruct;
        private float speed, launchedAt, baseLight, selfDestructAt = -1f;
        private Vector3 flameScale, divertDirection;
        private bool flying;

        public bool IsFlying => flying;
        public float DistanceToTarget => target != null ? Vector3.Distance(transform.position, target.position) : 0f;
        public Vector3 Velocity => transform.forward * speed;

        private void Awake()
        {
            if (flame != null) flameScale = flame.localScale;
            if (flameLight != null) baseLight = flameLight.intensity;
        }

        /// <summary>發射：朝目標飛去，命中時以引爆位置呼叫 hit。</summary>
        public void Launch(Transform targetTransform, Action<Vector3> hit)
        {
            target = targetTransform;
            targetBody = target != null ? target.GetComponentInParent<Rigidbody>() : null;
            onHit = hit;
            speed = launchSpeed;
            launchedAt = Time.time;
            flying = true;
            if (motor != null && !motor.isPlaying) motor.Play();
        }

        private void Update()
        {
            Flicker();
            if (!flying) return;
            float dt = Time.deltaTime;
            speed = Mathf.Min(maxSpeed, speed + acceleration * dt);
            Vector3 position = transform.position;
            if (target != null)
            {
                Vector3 to = target.position - position;
                float distance = to.magnitude;
                // 前置量：預估飛彈抵達時目標的位置
                Vector3 lead = target.position + (targetBody != null ? targetBody.linearVelocity : Vector3.zero) * Mathf.Min(2f, distance / Mathf.Max(1f, speed)) * .8f;
                Vector3 desired = (lead - position).normalized;
                // 地形：離目標還遠時保持離地高度，避免一頭撞進山坡
                if (distance > 120f && Physics.Raycast(position + Vector3.up * 400f, Vector3.down, out var ground, 2000f, ~0, QueryTriggerInteraction.Ignore))
                {
                    float clearance = position.y - ground.point.y;
                    if (clearance < terrainClearance) desired = (desired + Vector3.up * Mathf.Lerp(1.2f, 0f, clearance / terrainClearance)).normalized;
                }
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(desired), turnRate * dt);
                Vector3 next = position + transform.forward * speed * dt;
                // 這一幀的移動線段若掠過引信距離即引爆（高速時避免穿過去）
                Vector3 closest = ClosestOnSegment(position, next, target.position);
                if (Vector3.Distance(closest, target.position) <= fuseDistance || Time.time - launchedAt > maxFlightSeconds)
                {
                    transform.position = closest;
                    Detonate(Vector3.Lerp(closest, target.position, .5f));
                    return;
                }
                transform.position = next;
            }
            else
            {
                // 已中止：不再追擊，從無人機側面保持距離掠過，繞到玩家後方再自毀
                bool behind = false;
                if (watch != null)
                {
                    Vector3 drone = watch.position, ahead = Vector3.ProjectOnPlane(watch.forward, Vector3.up).normalized;
                    if (ahead.sqrMagnitude < .01f) ahead = Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, ahead) * divertSide;
                    Vector3 aim = drone - ahead * behindDistance * 1.6f + side * passClearance + Vector3.up * 25f;
                    Vector3 desired = (aim - position).normalized;
                    // 太靠近無人機就往外推，絕不擦撞
                    Vector3 away = position - drone; float gap = away.magnitude;
                    if (gap < passClearance * .8f) desired = (desired + away.normalized * 1.5f).normalized;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(desired), turnRate * dt);
                    behind = Vector3.Dot(position - drone, ahead) < -behindDistance && gap > passClearance * .7f;
                }
                else if (divertDirection != Vector3.zero)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(divertDirection), turnRate * dt);
                transform.position = position + transform.forward * speed * dt;
                if (selfDestructAt > 0 && (behind || Time.time >= selfDestructAt))
                {
                    flying = false;
                    DetachSmoke();
                    var callback = onSelfDestruct; onSelfDestruct = null;
                    callback?.Invoke(transform.position);
                    Destroy(gameObject);
                }
            }
        }

        /// <summary>
        /// 中止攻擊：放棄追擊，從無人機側面保持距離掠過，繞到玩家後方（behindDistance 公尺外）在空中自毀並呼叫 selfDestruct；
        /// 最晚 seconds 秒後無論位置都自毀。
        /// </summary>
        public void Divert(Action<Vector3> selfDestruct, float seconds = 7f)
        {
            if (!flying) return;
            watch = target;
            Vector3 toTarget = target != null ? target.position - transform.position : transform.forward;
            Vector3 flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            // 從飛彈目前已偏的那一側掠過（不必橫越無人機正前方）
            Vector3 side = Vector3.Cross(Vector3.up, flat.normalized);
            if (Vector3.Dot(side, transform.forward) < 0) side = -side;
            if (watch != null)
            {
                Vector3 droneSide = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(watch.forward, Vector3.up).normalized);
                divertSide = Vector3.Dot(transform.position - watch.position, droneSide) >= 0 ? 1f : -1f;
            }
            divertDirection = (side * 1.1f + Vector3.up * .55f - flat.normalized * .25f).normalized;
            target = null; targetBody = null;
            onHit = null;
            onSelfDestruct = selfDestruct;
            selfDestructAt = Time.time + seconds;
        }

        private void Detonate(Vector3 point)
        {
            flying = false;
            DetachSmoke();
            var callback = onHit; onHit = null;
            callback?.Invoke(point);
            Destroy(gameObject);
        }

        /// <summary>煙跡留在空中：停止發射、脫離飛彈，粒子消失後自行刪除。</summary>
        public void DetachSmoke()
        {
            if (smoke == null) return;
            smoke.transform.SetParent(null, true);
            smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(smoke.gameObject, smoke.main.startLifetime.constantMax + .5f);
            smoke = null;
        }

        /// <summary>回放用：關閉追蹤與引擎聲，只保留外觀、尾焰與煙跡。</summary>
        public void UseAsReplayVisual()
        {
            flying = false;
            if (motor != null) { motor.Stop(); motor.enabled = false; }
            enabled = true;   // 仍要閃爍
        }

        private void Flicker()
        {
            float n = Mathf.PerlinNoise(Time.time * 23f, GetInstanceID() * .01f);
            if (flame != null) flame.localScale = new Vector3(flameScale.x * (.85f + .3f * n), flameScale.y * (.85f + .3f * n), flameScale.z * (.7f + .6f * n));
            if (flameLight != null) flameLight.intensity = baseLight * (.7f + .6f * n);
        }

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return a + ab * t;
        }
    }
}
