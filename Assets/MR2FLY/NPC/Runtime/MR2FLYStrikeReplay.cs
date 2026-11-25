using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 俯衝打擊回放：飛行時持續記錄最近幾秒的無人機路徑、所有人員（位置、動作、手上道具）、坦克與瞭望員。
    /// 擊中後立刻回放：撞擊點旁的現場鏡頭（避開遮擋），慢動作看無人機衝下來（不切視角）→
    /// 在回放的撞擊瞬間才發生爆炸、布偶拋飛與震倒 → 從同一位置接著慢慢繞現場 → 顯示結算。空白鍵／Esc 可跳過。
    /// </summary>
    public sealed class MR2FLYStrikeReplay : MonoBehaviour
    {
        [Tooltip("持續記錄的秒數（回放最多往前看這麼久）。")]
        [Min(2f)] [SerializeField] private float recordSeconds = 8f;
        [Tooltip("每秒記錄幾次。")]
        [Range(10, 60)] [SerializeField] private int sampleRate = 30;
        [Tooltip("回放只播撞擊前最後幾秒（現場鏡頭、慢動作）。")]
        [Min(.2f)] [SerializeField] private float slowMotionSeconds = 1.4f;
        [Tooltip("慢動作倍率（0.3 = 三成速度）。")]
        [Range(.05f, 1f)] [SerializeField] private float slowMotionScale = .3f;
        [Tooltip("爆炸後繞現場觀看的秒數。")]
        [Min(1f)] [SerializeField] private float aftermathSeconds = 5f;

        private struct Snap { public Vector3 pos; public Quaternion rot; public float visualY; public int state; public float normTime; public bool rifle; public bool carry; }
        private sealed class Frame { public float time; public Vector3 dronePos; public Quaternion droneRot; public Snap[] actors; public Vector3[] tankPos; public Quaternion[] tankRot; public bool missile; public Vector3 missilePos; public Quaternion missileRot; }
        private Transform trackedMissile;
        private float missileLaunchedAt = -1f;

        /// <summary>邊界防空飛彈發射後開始記錄它的軌跡，攔截回放會用到。</summary>
        public void TrackMissile(Transform missile) { trackedMissile = missile; missileLaunchedAt = Time.time; }

        /// <summary>飛彈中止攻擊（無人機已返回作戰區）：停止記錄並清掉已記下的軌跡，之後若再發射一枚，回放不會混入這一枚。</summary>
        public void UntrackMissile()
        {
            trackedMissile = null; missileLaunchedAt = -1f;
            foreach (var frame in frames) frame.missile = false;
        }

        private MR2FLYBattlefieldMission mission;
        private readonly List<Frame> frames = new List<Frame>();
        private MR2FLYNpcDutyAgent[] actors = new MR2FLYNpcDutyAgent[0];
        private Behaviour[] tanks = new Behaviour[0];   // 巡邏坦克與任務車輛
        private float nextSample;
        private bool playing, skip;
        private Camera replayCamera;
        private GameObject overlay;

        public bool IsPlaying => playing;
        public int RecordedFrames => frames.Count;

        public void Initialize(MR2FLYBattlefieldMission owner, Camera camera)
        {
            mission = owner;
            replayCamera = camera;
        }

        /// <summary>任務開始時決定要記錄的對象（含任務目標）。</summary>
        private readonly Dictionary<MR2FLYVehiclePatrol, bool> patrolWasOn = new Dictionary<MR2FLYVehiclePatrol, bool>();

        public void BeginRecording()
        {
            frames.Clear();
            var list = new List<MR2FLYNpcDutyAgent>();
            foreach (var npc in mission.Roster) if (npc != null) list.Add(npc);
            actors = list.ToArray();
            var vehicles = new List<Behaviour>(FindObjectsByType<MR2FLYMilitaryVehicle>(FindObjectsSortMode.None));
            foreach (var patrol in FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None))
                if (patrol.GetComponent<MR2FLYMilitaryVehicle>() == null) vehicles.Add(patrol);   // 同一台車只記一次
            tanks = vehicles.ToArray();
        }

        // ───────────────────────── 記錄 ─────────────────────────

        private void LateUpdate()
        {
            if (playing || mission == null || !mission.IsActive || Time.time < nextSample) return;
            nextSample = Time.time + 1f / sampleRate;
            var frame = new Frame { time = Time.time, dronePos = mission.Drone.transform.position, droneRot = mission.Drone.transform.rotation,
                                    actors = new Snap[actors.Length], tankPos = new Vector3[tanks.Length], tankRot = new Quaternion[tanks.Length] };
            for (int i = 0; i < actors.Length; i++)
            {
                var a = actors[i];
                if (a == null) continue;
                var animator = a.Animator;
                var info = animator.GetCurrentAnimatorStateInfo(0);
                frame.actors[i] = new Snap
                {
                    pos = a.transform.position, rot = a.transform.rotation, visualY = animator.transform.localPosition.y,
                    state = info.fullPathHash, normTime = info.normalizedTime, rifle = a.IsCarryingRifle, carry = a.IsCarrying
                };
            }
            for (int i = 0; i < tanks.Length; i++) { frame.tankPos[i] = tanks[i].transform.position; frame.tankRot[i] = tanks[i].transform.rotation; }
            if (trackedMissile != null) { frame.missile = true; frame.missilePos = trackedMissile.position; frame.missileRot = trackedMissile.rotation; }
            frames.Add(frame);
            while (frames.Count > 0 && frames[0].time < Time.time - recordSeconds) frames.RemoveAt(0);
        }

        // ───────────────────────── 回放 ─────────────────────────

        /// <summary>播放回放；撞擊瞬間呼叫 onImpact（爆炸、傷亡），結束後呼叫 onFinished（結算）。</summary>
        public void Play(Vector3 impact, Action onImpact, Action onFinished)
        {
            if (frames.Count < 4) { onImpact?.Invoke(); onFinished?.Invoke(); return; }
            StartCoroutine(PlayRoutine(impact, onImpact, onFinished));
        }

        private IEnumerator PlayRoutine(Vector3 impact, Action onImpact, Action onFinished)
        {
            playing = true; skip = false;
            // 撞擊是在物理碰撞回呼裡觸發的；那時不能 DestroyImmediate（建替身時要刪掉 VR 鏡頭），
            // 刪不掉會複製出第二個 OVRCameraRig 並中斷回放，畫面停在第一人稱。等下一幀再開始。
            yield return null;
            Freeze(true);
            var ghost = BuildGhostDrone();
            BuildOverlay();
            replayCamera.gameObject.SetActive(true);
            replayCamera.enabled = true;          // 場景裡這台簡報攝影機的元件原本是關閉的（部署／結算都只用 UI）
            if (replayCamera.farClipPlane < 1500f) replayCamera.farClipPlane = 1500f;
            // 無人機（原本的聽者）已關閉：回放期間由回放攝影機聽爆炸聲
            var listener = replayCamera.GetComponent<AudioListener>();
            if (listener == null) listener = replayCamera.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;
            float fov = replayCamera.fieldOfView;
            replayCamera.fieldOfView = 55f;

            float end = frames[frames.Count - 1].time;
            // 使用者決定：用撞擊點旁的現場鏡頭（無人機看起來比較大），只播撞擊前最後幾秒慢動作，不切視角
            float clock = Mathf.Max(frames[0].time, end - slowMotionSeconds);
            Vector3 approach = SampleDrone(Mathf.Max(frames[0].time, end - 1f)) - impact; approach.y = 0;
            approach = approach.sqrMagnitude > 1 ? approach.normalized : Vector3.forward;
            Vector3 sceneCam = ChooseSceneCam(impact, approach, end, ghost.transform);

            while (clock < end && !skip)
            {
                clock = Mathf.Min(end, clock + Step() * slowMotionScale);
                Apply(clock);
                Vector3 dronePos = SampleDrone(clock);
                ghost.transform.SetPositionAndRotation(dronePos, SampleDroneRot(clock));
                SpinRotors(ghost, slowMotionScale);
                replayCamera.transform.SetPositionAndRotation(sceneCam, Quaternion.LookRotation(Vector3.Lerp(dronePos, impact, .5f) - sceneCam));
                yield return null;
            }

            // 撞擊：回到最後一格狀態，再讓爆炸發生（布偶與震倒是即時物理）
            Apply(end);
            Destroy(ghost);
            Freeze(false);
            onImpact?.Invoke();
            float t = 0;
            Time.timeScale = skip ? 1f : slowMotionScale;
            // 爆炸後從現場鏡頭目前的位置接著慢慢繞，不跳鏡
            float angle = Mathf.Atan2(sceneCam.z - impact.z, sceneCam.x - impact.x);
            float radius = Mathf.Max(8f, new Vector2(sceneCam.x - impact.x, sceneCam.z - impact.z).magnitude), height = Mathf.Max(3f, sceneCam.y - impact.y);
            while (!skip && t < aftermathSeconds)
            {
                t += Step();
                Time.timeScale = Mathf.Lerp(slowMotionScale, 1f, Mathf.Clamp01((t - .8f) / .8f));
                float a = angle + t * .2f;
                Vector3 eye = Unblocked(impact + Vector3.up, AboveGround(impact + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (radius + t * .8f) + Vector3.up * (height + t * .5f), 2.5f), null);
                replayCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(impact + Vector3.up * .6f - eye));
                yield return null;
            }
            Time.timeScale = 1f;
            replayCamera.fieldOfView = fov;
            foreach (var other in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (other != listener && other.isActiveAndEnabled) { listener.enabled = false; break; }
            if (overlay != null) Destroy(overlay);
            playing = false;
            onFinished?.Invoke();
        }

        // ───────────────────────── 攔截回放（違反軍令被防空飛彈擊落） ─────────────────────────

        /// <summary>
        /// 攔截回放：只播命中前最後 1.6 秒，從攔截點側面慢動作看飛彈拖著煙跡追上無人機（使用者要求不要先接一段追尾鏡頭）→
        /// 空中爆炸（onImpact）→ 繞爆炸點觀看 → onFinished。missileVisual 建立回放用的飛彈外觀。
        /// </summary>
        public void PlayInterception(Vector3 impact, Func<GameObject> missileVisual, string caption, Action onImpact, Action onFinished)
        {
            if (frames.Count < 4) { onImpact?.Invoke(); onFinished?.Invoke(); return; }
            StartCoroutine(InterceptionRoutine(impact, missileVisual, caption, onImpact, onFinished));
        }

        private IEnumerator InterceptionRoutine(Vector3 impact, Func<GameObject> missileVisual, string caption, Action onImpact, Action onFinished)
        {
            playing = true; skip = false;
            Freeze(true);
            var ghost = BuildGhostDrone();
            var missile = missileVisual != null ? missileVisual() : null;
            if (missile != null) missile.SetActive(false);
            BuildOverlay(caption);
            replayCamera.gameObject.SetActive(true);
            replayCamera.enabled = true;
            if (replayCamera.farClipPlane < 1500f) replayCamera.farClipPlane = 1500f;
            var listener = replayCamera.GetComponent<AudioListener>();
            if (listener == null) listener = replayCamera.gameObject.AddComponent<AudioListener>();
            listener.enabled = true;
            float fov = replayCamera.fieldOfView;
            replayCamera.fieldOfView = 55f;

            float end = frames[frames.Count - 1].time;
            const float slowSeconds = 1.6f;
            float clock = Mathf.Max(frames[0].time, end - slowSeconds);   // 只播最後一段，單一側面視角
            // 側面慢動作鏡頭：在攔截點側方，同時看得到飛彈來向與無人機
            Vector3 approachFrom = SampleMissile(end - .4f, out _, out bool hadMissile);
            Vector3 missileDir = hadMissile ? impact - approachFrom : Vector3.forward;
            missileDir.y *= .3f;
            missileDir = missileDir.sqrMagnitude > 1e-3f ? missileDir.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, missileDir).normalized;
            Vector3 sideCam = AboveGround(impact + side * 26f - missileDir * 14f + Vector3.up * 5f, 3f);

            while (clock < end && !skip)
            {
                clock = Mathf.Min(end, clock + Step() * slowMotionScale);
                Apply(clock);
                Vector3 dronePos = SampleDrone(clock);
                ghost.transform.SetPositionAndRotation(dronePos, SampleDroneRot(clock));
                SpinRotors(ghost, slowMotionScale);
                Vector3 missilePos = SampleMissile(clock, out var missileRot, out bool hasMissile);
                if (missile != null)
                {
                    if (hasMissile && !missile.activeSelf) { missile.transform.SetPositionAndRotation(missilePos, missileRot); missile.SetActive(true); }
                    if (hasMissile) missile.transform.SetPositionAndRotation(missilePos, missileRot);
                }
                Vector3 focus = hasMissile ? Vector3.Lerp(dronePos, missilePos, .35f) : dronePos;
                replayCamera.transform.SetPositionAndRotation(sideCam, Quaternion.LookRotation(focus - sideCam));
                yield return null;
            }

            Apply(end);
            Destroy(ghost);
            if (missile != null)
            {
                var visual = missile.GetComponent<MR2FLYBoundaryMissile>();
                if (visual != null) visual.DetachSmoke();
                Destroy(missile);
            }
            Freeze(false);
            onImpact?.Invoke();
            float t = 0;
            Time.timeScale = skip ? 1f : slowMotionScale;
            Vector3 from = replayCamera.transform.position - impact;
            float height = from.y; from.y = 0;
            float angle = Mathf.Atan2(from.z, from.x), radius = from.magnitude;   // 從側面鏡頭目前的位置接著繞，不跳鏡
            while (!skip && t < aftermathSeconds)
            {
                t += Step();
                Time.timeScale = Mathf.Lerp(slowMotionScale, 1f, Mathf.Clamp01((t - .8f) / .8f));
                float a = angle + t * .3f;
                Vector3 eye = AboveGround(impact + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (radius + t * 2f) + Vector3.up * (height + t), 3f);
                replayCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(impact - Vector3.up * t * 1.2f - eye));
                yield return null;
            }
            Time.timeScale = 1f;
            replayCamera.fieldOfView = fov;
            foreach (var other in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (other != listener && other.isActiveAndEnabled) { listener.enabled = false; break; }
            if (overlay != null) Destroy(overlay);
            trackedMissile = null; missileLaunchedAt = -1f;
            playing = false;
            onFinished?.Invoke();
        }

        /// <summary>某時刻的飛彈位置；該時刻還沒發射時 has=false。</summary>
        private Vector3 SampleMissile(float time, out Quaternion rot, out bool has)
        {
            int i = FrameIndex(time); var a = frames[i]; var b = frames[Mathf.Min(i + 1, frames.Count - 1)];
            has = a.missile || b.missile;
            if (!has) { rot = Quaternion.identity; return Vector3.zero; }
            if (!a.missile) { rot = b.missileRot; return b.missilePos; }
            if (!b.missile) { rot = a.missileRot; return a.missilePos; }
            float t = b.time > a.time ? Mathf.Clamp01((time - a.time) / (b.time - a.time)) : 0f;
            rot = Quaternion.Slerp(a.missileRot, b.missileRot, t);
            return Vector3.Lerp(a.missilePos, b.missilePos, t);
        }

        private void Update()
        {
            if (!playing) return;
            if (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.escapeKey.wasPressedThisFrame)) skip = true;
            if (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame)) skip = true;   // 手把 A／Menu 跳過
        }

        /// <summary>回放期間停住所有人與坦克的自主行為，改由記錄驅動。</summary>
        private void Freeze(bool on)
        {
            foreach (var a in actors)
            {
                if (a == null || a.IsDead) continue;
                var sense = a.GetComponent<MR2FLYNpcAwareness>();
                var agent = a.GetComponent<NavMeshAgent>();
                if (on)
                {
                    a.enabled = false;
                    if (sense != null) sense.enabled = false;
                    if (agent != null && agent.enabled && agent.isOnNavMesh) { agent.isStopped = true; agent.updatePosition = false; agent.updateRotation = false; }
                    foreach (var g in a.GetComponentsInChildren<MR2FLYNpcGrounding>()) g.enabled = false;
                    a.Animator.speed = 0f;
                }
                else if (a.IsRiding) { a.Animator.speed = 1f; a.enabled = true; }   // 乘車中：貼地與警覺保持關閉
                else
                {
                    a.Animator.speed = 1f;
                    foreach (var g in a.GetComponentsInChildren<MR2FLYNpcGrounding>()) g.enabled = true;
                    if (agent != null && agent.enabled) { agent.Warp(a.transform.position); agent.updatePosition = true; agent.updateRotation = true; }
                    if (sense != null) sense.enabled = true;
                    a.enabled = true;
                }
            }
            foreach (var tank in tanks)
            {
                if (tank == null) continue;
                tank.enabled = !on;
                // 巡邏腳本在開的車：腳本與車輛元件掛在同一物件，回放時一起凍結，結束後恢復原狀（被炸毀的不恢復）
                var patrol = tank.GetComponent<MR2FLYVehiclePatrol>();
                if (patrol != null && patrol != tank)
                {
                    if (on) { patrolWasOn[patrol] = patrol.enabled; patrol.enabled = false; }
                    else if (patrolWasOn.TryGetValue(patrol, out bool was))
                        patrol.enabled = was && !(tank is MR2FLYMilitaryVehicle vehicle && vehicle.IsDestroyed);
                }
                var agent = tank.GetComponent<NavMeshAgent>();
                if (!on && agent != null && agent.enabled) agent.Warp(tank.transform.position);
            }
        }

        private void Apply(float time)
        {
            int i = FrameIndex(time);
            var a = frames[i]; var b = frames[Mathf.Min(i + 1, frames.Count - 1)];
            float t = b.time > a.time ? Mathf.Clamp01((time - a.time) / (b.time - a.time)) : 0f;
            // 車輛先就位，車上乘員是車的子物件，之後再設定世界座標才不會被車帶偏
            for (int k = 0; k < tanks.Length; k++)
                if (tanks[k] != null) tanks[k].transform.SetPositionAndRotation(Vector3.Lerp(a.tankPos[k], b.tankPos[k], t), Quaternion.Slerp(a.tankRot[k], b.tankRot[k], t));
            for (int k = 0; k < actors.Length; k++)
            {
                var npc = actors[k];
                if (npc == null || npc.IsDead) continue;
                Snap sa = a.actors[k], sb = b.actors[k];
                npc.transform.SetPositionAndRotation(Vector3.Lerp(sa.pos, sb.pos, t), Quaternion.Slerp(sa.rot, sb.rot, t));
                var visual = npc.Animator.transform;
                var lp = visual.localPosition; lp.y = Mathf.Lerp(sa.visualY, sb.visualY, t); visual.localPosition = lp;
                float norm = sa.state == sb.state ? Mathf.Lerp(sa.normTime, sb.normTime, t) : sa.normTime;
                if (sa.state != 0) npc.Animator.Play(sa.state, 0, norm);
                npc.SetReplayProps(sa.rifle, sa.carry);
            }
        }

        private int FrameIndex(float time)
        {
            int i = 0;
            while (i < frames.Count - 2 && frames[i + 1].time <= time) i++;
            return i;
        }
        private Vector3 SampleDrone(float time)
        {
            int i = FrameIndex(time); var a = frames[i]; var b = frames[Mathf.Min(i + 1, frames.Count - 1)];
            float t = b.time > a.time ? Mathf.Clamp01((time - a.time) / (b.time - a.time)) : 0f;
            return Vector3.Lerp(a.dronePos, b.dronePos, t);
        }
        private Quaternion SampleDroneRot(float time)
        {
            int i = FrameIndex(time); var a = frames[i]; var b = frames[Mathf.Min(i + 1, frames.Count - 1)];
            float t = b.time > a.time ? Mathf.Clamp01((time - a.time) / (b.time - a.time)) : 0f;
            return Quaternion.Slerp(a.droneRot, b.droneRot, t);
        }

        /// <summary>回放時鐘：每幀最多前進 1/20 秒，避免卡頓時直接跳過一大段。</summary>
        private static float Step() => Mathf.Min(Time.unscaledDeltaTime, .05f);

        /// <summary>鏡頭與被拍物之間有東西擋住時，把鏡頭拉到遮擋物前方。</summary>
        private static Vector3 Unblocked(Vector3 subject, Vector3 camera, Transform ignore)
        {
            Vector3 d = camera - subject;
            float length = d.magnitude;
            if (length < .1f) return camera;
            foreach (var hit in Physics.SphereCastAll(subject, .25f, d / length, length, ~0, QueryTriggerInteraction.Ignore))
            {
                if (ignore != null && hit.transform.IsChildOf(ignore)) continue;
                if (hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() != null || hit.collider.attachedRigidbody != null) continue;
                if (hit.distance < 1.2f) continue;
                return subject + d / length * (hit.distance - .4f);
            }
            return camera;
        }

        /// <summary>
        /// 落地慢動作的現場鏡頭：在撞擊點周圍試多個方位／距離／高度，
        /// 挑「看得到撞擊點、也看得到最後一段俯衝路徑」且最接近側面視角的位置，避免被帳篷、建築擋住。
        /// </summary>
        private Vector3 ChooseSceneCam(Vector3 impact, Vector3 approach, float end, Transform ghost)
        {
            var targets = new List<Vector3> { impact + Vector3.up * .8f, impact + Vector3.up * 2f };
            for (float s = slowMotionSeconds; s > .1f; s -= .35f) targets.Add(SampleDrone(end - s));
            Vector3 side = Vector3.Cross(Vector3.up, approach);
            Vector3 best = AboveGround(impact + side * 11f + approach * 6f + Vector3.up * 4.5f, 2.5f);
            float bestScore = float.MaxValue;
            float[] radii = { 11f, 14f, 8.5f };
            float[] heights = { 4.5f, 7f, 10f };
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                Vector3 dir = Mathf.Cos(a) * side + Mathf.Sin(a) * approach;   // a=0：正側面；a=90°：無人機來向那側
                foreach (float r in radii)
                    foreach (float h in heights)
                    {
                        Vector3 cam = AboveGround(impact + dir * r + Vector3.up * h, 2.5f);
                        if (Physics.CheckSphere(cam, .6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        int blocked = 0;
                        foreach (var target in targets) if (!ClearSight(target, cam, ghost)) blocked++;
                        if (!ClearSight(impact + Vector3.up * .8f, cam, ghost)) blocked += 4;   // 撞擊點本身最重要
                        // 偏好側面、略偏無人機來向、距離與高度適中
                        float view = Mathf.Abs(Vector3.Dot(dir, approach)) * .8f - Mathf.Max(0f, Vector3.Dot(dir, approach)) * .4f;
                        float score = blocked * 10f + view + Mathf.Abs(r - 11f) * .08f + Mathf.Abs(cam.y - impact.y - 4.5f) * .1f;
                        if (score < bestScore) { bestScore = score; best = cam; }
                    }
            }
            return best;
        }

        /// <summary>兩點之間有沒有實體遮擋（略過人員、可動剛體、回放無人機、目標附近的地面）。</summary>
        private static bool ClearSight(Vector3 target, Vector3 camera, Transform ignore)
        {
            Vector3 d = camera - target;
            float length = d.magnitude;
            if (length < .1f) return true;
            foreach (var hit in Physics.SphereCastAll(target, .35f, d / length, length, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance < 1f) continue;
                if (ignore != null && hit.transform.IsChildOf(ignore)) continue;
                if (hit.collider.GetComponentInParent<MR2FLYNpcDutyAgent>() != null || hit.collider.attachedRigidbody != null) continue;
                return false;
            }
            return true;
        }

        private static Vector3 AboveGround(Vector3 p, float clearance)
        {
            if (Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore) && p.y < hit.point.y + clearance)
                p.y = hit.point.y + clearance;
            return p;
        }

        /// <summary>回放用的無人機外觀：複製模型，只留網格。</summary>
        private GameObject BuildGhostDrone()
        {
            var drone = mission.Drone.gameObject;
            bool wasActive = drone.activeSelf;
            drone.SetActive(false);
            var ghost = Instantiate(drone);
            drone.SetActive(wasActive);
            ghost.name = "Replay Drone";
            // 複製品不需要第一人稱 VR 鏡頭：元件即使停用，啟用物件時仍會執行 Awake，複製出第二個 OVRCameraRig 而報錯，所以整組刪掉
            foreach (var c in ghost.GetComponentsInChildren<MonoBehaviour>(true))
                if (c != null && c.GetType().Name == "OVRCameraRig") DestroyImmediate(c.gameObject);
            foreach (var cam in ghost.GetComponentsInChildren<Camera>(true)) DestroyImmediate(cam.gameObject);
            foreach (var c in ghost.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is MeshFilter || c is Renderer) continue;
                if (c is Animator anim) { anim.enabled = false; continue; }
                if (c is Rigidbody body) { body.isKinematic = true; continue; }
                if (c is Collider col) { col.enabled = false; continue; }
                if (c is Behaviour behaviour) behaviour.enabled = false;
                if (c is AudioSource audio) audio.enabled = false;
            }
            ghost.SetActive(true);
            return ghost;
        }

        private static void SpinRotors(GameObject ghost, float speed)
        {
            foreach (var t in ghost.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith("Propeller")) t.Rotate(Vector3.up, 2400f * speed * Time.unscaledDeltaTime, Space.Self);
        }

        /// <summary>回放畫面：上下黑邊、左上「回放」紅點、右下跳過提示。</summary>
        private void BuildOverlay(string caption = null)
        {
            overlay = new GameObject("Replay Overlay", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var scaler = overlay.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            var font = MR2FLYFonts.Body;
            foreach (var top in new[] { true, false })
            {
                var bar = new GameObject(top ? "Top Bar" : "Bottom Bar", typeof(RectTransform), typeof(UnityEngine.UI.Image)).GetComponent<RectTransform>();
                bar.SetParent(overlay.transform, false);
                bar.anchorMin = new Vector2(0, top ? 1 : 0); bar.anchorMax = new Vector2(1, top ? 1 : 0); bar.pivot = new Vector2(.5f, top ? 1 : 0);
                bar.sizeDelta = new Vector2(0, 110); bar.anchoredPosition = Vector2.zero;
                bar.GetComponent<UnityEngine.UI.Image>().color = Color.black;
            }
            Text("● REPLAY", new Vector2(60, -40), new Vector2(0, 1), TextAnchor.MiddleLeft, 38, new Color(.92f, .2f, .16f));
            Text("SPACE 跳過", new Vector2(-60, 40), new Vector2(1, 0), TextAnchor.MiddleRight, 28, new Color(.85f, .85f, .82f));
            if (!string.IsNullOrEmpty(caption)) Text(caption, new Vector2(60, 40), new Vector2(0, 0), TextAnchor.MiddleLeft, 32, new Color(.95f, .72f, .2f));

            void Text(string value, Vector2 position, Vector2 anchor, TextAnchor align, int size, Color color)
            {
                var label = new GameObject(value, typeof(RectTransform), typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
                label.transform.SetParent(overlay.transform, false);
                label.font = font; label.fontSize = size; label.text = value; label.color = color; label.alignment = align;
                var r = label.rectTransform; r.anchorMin = r.anchorMax = r.pivot = anchor; r.anchoredPosition = position; r.sizeDelta = new Vector2(700, 60);
            }
        }
    }
}
