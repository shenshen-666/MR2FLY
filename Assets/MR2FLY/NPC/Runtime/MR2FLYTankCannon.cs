using System.Collections.Generic;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 坦克主砲：車上有乘員且進入警戒時，砲塔與砲管轉向無人機的「預判位置」開火。
    /// 砲彈不追蹤，以初速＋重力的彈道飛行；掠過無人機引信半徑內就近炸（距離越近傷害越大），
    /// 打到地面或物體就落地爆炸。砲彈帶曳光，玩家看得到可以閃避。
    /// </summary>
    [RequireComponent(typeof(MR2FLYMilitaryVehicle))]
    public sealed class MR2FLYTankCannon : MonoBehaviour
    {
        [Header("砲塔")]
        [Tooltip("水平旋轉的砲塔；留空時自動找名稱結尾為 _Turret 的子物件。")]
        [SerializeField] private Transform turret;
        [Tooltip("俯仰的砲盾或砲管；留空時自動找 _Mantlet，沒有再找 _Gun。")]
        [SerializeField] private Transform elevation;
        [Tooltip("砲口位置；留空時自動找名稱結尾為 _Muzzle 的子物件。")]
        [SerializeField] private Transform muzzle;
        [Tooltip("砲塔水平旋轉速度（度／秒）。")]
        [Min(1f)] [SerializeField] private float traverseSpeed = 22f;
        [Tooltip("砲管俯仰速度（度／秒）。")]
        [Min(1f)] [SerializeField] private float elevationSpeed = 12f;
        [Tooltip("砲管最大仰角（度）；無人機在更高的角度時打不到。")]
        [Range(5f, 70f)] [SerializeField] private float maxElevation = 35f;
        [Tooltip("砲管最大俯角（度）。")]
        [Range(0f, 20f)] [SerializeField] private float maxDepression = 8f;

        [Header("射擊")]
        [Tooltip("主砲交戰距離（公尺）。")]
        [Min(20f)] [SerializeField] private float range = 380f;
        [Tooltip("砲口初速（公尺／秒）；越慢越容易看見閃避。")]
        [Min(50f)] [SerializeField] private float muzzleVelocity = 320f;
        [Tooltip("裝填時間（秒）。")]
        [Min(.5f)] [SerializeField] private float reloadSeconds = 8f;
        [Tooltip("瞄準到位後還要穩定多久才擊發（秒）。")]
        [Min(0f)] [SerializeField] private float settleSeconds = 1f;
        [Tooltip("砲口對準誤差在此角度內才擊發（度）。")]
        [Range(.5f, 10f)] [SerializeField] private float fireTolerance = 2.5f;
        [Tooltip("射擊散布（度，標準差概略值）。")]
        [Range(0f, 5f)] [SerializeField] private float spread = 1.1f;
        [Tooltip("近炸引信半徑（公尺）：砲彈掠過無人機此距離內就爆炸。")]
        [Min(.5f)] [SerializeField] private float fuzeRadius = 6f;
        [Tooltip("近炸傷害（無人機耐久點數）：引信半徑邊緣到正中央。")]
        [SerializeField] private Vector2 blastDamage = new Vector2(20f, 80f);
        [Tooltip("砲彈最長飛行秒數，逾時空炸。")]
        [Min(.5f)] [SerializeField] private float shellLifetime = 3.5f;

        [Header("效果")]
        [Tooltip("曳光／砲口火光材質；留空時沿用任務的警告曳光材質。")]
        [SerializeField] private Material tracerMaterial;
        [Tooltip("主砲音量。")]
        [Range(0f, 1f)] [SerializeField] private float volume = 1f;

        private MR2FLYMilitaryVehicle vehicle;
        private MR2FLYBattlefieldMission mission;
        private Quaternion turretRest, elevationRest;
        private float yaw, pitch, nextShot, alignedSince = -1f;
        private bool ready;

        public Transform Turret => turret;
        private readonly List<Transform> coaxGuns = new List<Transform>(), hullGuns = new List<Transform>();
        public bool HasMachineGun => coaxGuns.Count + hullGuns.Count > 0;
        private float aimError = 180f;

        /// <summary>
        /// 有沒有機槍能打到 target：同軸機槍要砲塔與砲管已對準（誤差 5° 內）；車身機槍只能打車頭前方 ±20°、仰角 15° 以下。
        /// 模型上沒有機槍槍口的坦克一律不能射子彈。
        /// </summary>
        public bool TryMachineGun(Vector3 target, out Vector3 origin)
        {
            origin = Vector3.zero;
            if (!ready) return false;
            foreach (var mg in coaxGuns)
            {
                if (aimError > 5f) break;
                origin = mg.position;
                return true;
            }
            foreach (var mg in hullGuns)
            {
                Vector3 to = target - mg.position;
                Vector3 local = Quaternion.Inverse(transform.rotation) * to;
                float yawOff = Mathf.Abs(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg);
                float pitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                if (yawOff > 20f || pitch > 15f || pitch < -10f) continue;
                origin = mg.position;
                return true;
            }
            return false;
        }
        public int ShotsFired { get; private set; }

        private void Start()
        {
            vehicle = GetComponent<MR2FLYMilitaryVehicle>();
            mission = FindFirstObjectByType<MR2FLYBattlefieldMission>();
            if (turret == null) turret = FindSuffix("_Turret");
            if (elevation == null) elevation = FindSuffix("_Mantlet") ?? FindSuffix("_Gun");
            if (muzzle == null) muzzle = FindSuffix("_Muzzle");
            if (turret == null) { enabled = false; return; }
            // 模型的砲管、砲盾、砲口不一定掛在砲塔底下：掛上去才會跟著砲塔轉
            foreach (var part in new[] { elevation, FindSuffix("_Gun"), muzzle })
                if (part != null && !part.IsChildOf(turret)) part.SetParent(turret, true);
            if (elevation != null && FindSuffix("_Gun") is Transform gun && gun != elevation && !gun.IsChildOf(elevation)) gun.SetParent(elevation, true);
            if (muzzle != null && elevation != null && !muzzle.IsChildOf(elevation)) muzzle.SetParent(elevation, true);
            // 機槍槍口：離砲盾 3m 內的是同軸機槍（跟著砲管轉），其餘是車身機槍（固定朝前）
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.Contains("_Muzzle_MG")) continue;
                Transform pivot = elevation != null ? elevation : turret;
                if (Vector3.Distance(t.position, pivot.position) < 3f) { if (!t.IsChildOf(pivot)) t.SetParent(pivot, true); coaxGuns.Add(t); }
                else hullGuns.Add(t);
            }
            turretRest = Quaternion.Inverse(transform.rotation) * turret.rotation;
            if (elevation != null) elevationRest = Quaternion.Inverse(turret.rotation) * elevation.rotation;
            nextShot = Time.time + Random.Range(2f, reloadSeconds);
            ready = true;
        }

        private Transform FindSuffix(string suffix)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(suffix)) return t;
            return null;
        }

        private void Update()
        {
            if (!ready || vehicle.IsDestroyed) return;
            // 自己的乘員親眼看到才轉砲塔交戰（無線電通報只會讓他們開始找）
            bool engage = mission != null && mission.IsActive && vehicle.IsAlerted && vehicle.HasVisual && !vehicle.HoldFire && vehicle.HasCrew &&
                          mission.Drone != null && mission.Drone.isActiveAndEnabled && mission.Drone.IsFlying;
            float wantYaw = 0, wantPitch = 0;
            Vector3 aimPoint = Vector3.zero;
            bool inRange = false;
            if (engage)
            {
                Vector3 origin = muzzle != null ? muzzle.position : turret.position + Vector3.up;
                aimPoint = Predict(origin);
                Vector3 local = Quaternion.Inverse(transform.rotation) * (aimPoint - origin);
                wantYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                wantPitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                inRange = Vector3.Distance(origin, mission.Drone.transform.position) <= range;
            }
            yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, traverseSpeed * Time.deltaTime);
            float clampedPitch = Mathf.Clamp(wantPitch, -maxDepression, maxElevation);
            pitch = Mathf.MoveTowards(pitch, engage ? clampedPitch : 0, elevationSpeed * Time.deltaTime);
            Pose();
            if (engage)
            {
                // 同軸機槍直接瞄無人機（不需砲彈的提前量）：用目前砲管方向與無人機方向的夾角
                Vector3 origin = muzzle != null ? muzzle.position : turret.position;
                Vector3 barrel = transform.rotation * Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * Vector3.forward;
                aimError = Vector3.Angle(barrel, mission.Drone.transform.position - origin);
            }
            else aimError = 180f;
            if (!engage || !inRange) { alignedSince = -1; return; }
            bool aligned = Mathf.Abs(Mathf.DeltaAngle(yaw, wantYaw)) < fireTolerance && Mathf.Abs(pitch - wantPitch) < fireTolerance;
            if (!aligned) { alignedSince = -1; return; }
            if (alignedSince < 0) alignedSince = Time.time;
            if (Time.time < nextShot || Time.time - alignedSince < settleSeconds) return;
            if (!ClearShot()) return;
            Fire();
        }

        private void Pose()
        {
            turret.rotation = transform.rotation * Quaternion.AngleAxis(yaw, Vector3.up) * turretRest;
            if (elevation == null) return;
            Vector3 right = transform.rotation * Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.right;
            elevation.rotation = Quaternion.AngleAxis(-pitch, right) * turret.rotation * elevationRest;
        }

        /// <summary>預判無人機位置：考慮砲彈飛行時間內無人機的位移，以及重力造成的落差。</summary>
        private Vector3 Predict(Vector3 origin)
        {
            Vector3 target = mission.Drone.transform.position;
            Vector3 velocity = mission.DroneVelocity;
            Vector3 aim = target;
            for (int i = 0; i < 3; i++)
            {
                float t = Vector3.Distance(origin, aim) / muzzleVelocity;
                aim = target + velocity * t - Physics.gravity * (.5f * t * t);
            }
            return aim;
        }

        private bool ClearShot()
        {
            Vector3 origin = muzzle != null ? muzzle.position : turret.position + Vector3.up;
            Vector3 to = mission.Drone.transform.position - origin;
            foreach (var hit in Physics.RaycastAll(origin, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.transform.IsChildOf(mission.Drone.transform)) continue;
                if (hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() != null) continue;
                return false;
            }
            return true;
        }

        private void Fire()
        {
            nextShot = Time.time + reloadSeconds;
            ShotsFired++;
            Vector3 origin = muzzle != null ? muzzle.position : turret.position + Vector3.up;
            Vector3 barrel = transform.rotation * Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * Vector3.forward;
            barrel = Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0) * barrel;
            MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Cannon, origin, volume, 600f);
            mission.SpawnBlastEffect(origin + barrel * 1.5f, .25f);
            var shell = new GameObject("Tank Shell").AddComponent<Shell>();
            shell.Launch(this, origin + barrel * 1.2f, barrel * muzzleVelocity, tracerMaterial != null ? tracerMaterial : mission.WarningShotMaterial);
        }

        private void Detonate(Vector3 at, bool nearDrone)
        {
            MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.ShellBurst, at, 1f, 500f);
            mission.SpawnBlastEffect(at, nearDrone ? .5f : .4f);
            if (nearDrone) mission.BlastDrone(at, fuzeRadius, blastDamage, transform.position);
        }

        /// <summary>砲彈：逐幀以彈道積分，沿途檢查撞擊與近炸。</summary>
        private sealed class Shell : MonoBehaviour
        {
            private MR2FLYTankCannon owner;
            private Vector3 velocity;
            private float born;
            private TrailRenderer trail;

            public void Launch(MR2FLYTankCannon from, Vector3 position, Vector3 v, Material material)
            {
                owner = from; velocity = v; born = Time.time;
                transform.position = position;
                trail = gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = material;
                trail.time = .25f; trail.startWidth = .35f; trail.endWidth = .05f;
                trail.startColor = new Color(1f, .85f, .5f, 1f); trail.endColor = new Color(1f, .5f, .2f, 0f);
            }

            private void Update()
            {
                if (owner == null || owner.mission == null) { Destroy(gameObject); return; }
                float dt = Time.deltaTime;
                Vector3 from = transform.position;
                velocity += Physics.gravity * dt;
                Vector3 to = from + velocity * dt;
                var drone = owner.mission.Drone;
                if (drone != null && drone.isActiveAndEnabled && drone.IsFlying)
                {
                    // 線段與無人機的最近點：掠過引信半徑內就近炸
                    Vector3 segment = to - from, d = drone.transform.position - from;
                    float t = Mathf.Clamp01(Vector3.Dot(d, segment) / Mathf.Max(segment.sqrMagnitude, 1e-4f));
                    Vector3 closest = from + segment * t;
                    if (Vector3.Distance(closest, drone.transform.position) <= owner.fuzeRadius) { owner.Detonate(closest, true); Destroy(gameObject); return; }
                }
                Vector3 step = to - from;
                foreach (var hit in Physics.RaycastAll(from, step.normalized, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform.IsChildOf(owner.transform)) continue;
                    owner.Detonate(hit.point, false);
                    Destroy(gameObject);
                    return;
                }
                transform.position = to;
                if (Time.time - born > owner.shellLifetime) { owner.Detonate(to, false); Destroy(gameObject); }
            }
        }
    }
}
