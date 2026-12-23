using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace MR2FLY
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class MR2FLYDroneController : MonoBehaviour
    {
        private const RigidbodyConstraints FlightConstraints = RigidbodyConstraints.FreezeRotation;
        private const RigidbodyConstraints GroundedConstraints = FlightConstraints | RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
        [Header("飛行控制")]
        [Tooltip("一般飛行的水平最高速度；目前為每小時 100 公里（每秒 27.78 公尺）。WASD、手把左搖桿、Quest 左手拇指搖桿都會使用。")]
        [SerializeField] private float horizontalSpeed = 27.7778f;
        [Tooltip("一般飛行的上升與下降速度；目前為每秒 10 公尺。降落仍使用獨立的降落速度。")]
        [SerializeField] private float verticalSpeed = 10f;
        [Tooltip("降落時的下降速度。")]
        [SerializeField] private float landingSpeed = 1.2f;
        [Header("飛行物理（慣性）")]
        [Tooltip("物理上機身可傾斜的最大角度，決定水平推力上限：加速度 = 9.81 × tan(角度)。55 度約 14 m/s²；加速、煞車、轉彎共用這份推力，所以轉彎時前進推力會被分走而自然減速，調頭必須先煞停再反向加速。")]
        [Range(10f, 70f)] [SerializeField] private float maxBankAngle = 55f;
        [Tooltip("放開移動搖桿時主動煞車力占推力上限的比例；越低越會靠慣性滑行，1 = 和反向推桿一樣急停。")]
        [Range(0f, 1f)] [SerializeField] private float releaseBrakeRatio = 0.35f;
        [Tooltip("空氣阻力係數（與速度平方成正比，單位 1/公尺）。0.008 在時速 100 公里時約產生 6.2 m/s² 減速；越高滑行距離越短。")]
        [Min(0f)] [SerializeField] private float dragCoefficient = 0.008f;
        [Tooltip("上升與下降速度每秒最多改變多少公尺，模擬馬達推力增減需要時間。")]
        [Min(0.1f)] [SerializeField] private float verticalAcceleration = 12f;
        [Header("自動起飛")]
        [Tooltip("按下 T、Quest 左手主要按鍵或一般手把南側按鍵後，無人機相對於停放位置自動升起的高度，單位為公尺。")]
        [Min(0.1f)] [SerializeField] private float takeoffHeight = 1.5f;
        [Tooltip("自動起飛階段的垂直速度，單位為每秒公尺；抵達設定高度後才開放一般飛行控制。")]
        [Min(0.1f)] [SerializeField] private float takeoffSpeed = 2f;
        [Header("視線導向")]
        [Tooltip("電腦版滑鼠控制視線的靈敏度。Quest 3 使用頭部方向，不使用此數值。")]
        [SerializeField] private float mouseSensitivity = 0.08f;
        [Tooltip("電腦版滑鼠可抬頭或低頭的最大角度。")]
        [Range(30f, 85f)] [SerializeField] private float maximumLookPitch = 75f;
        [Tooltip("VR（Quest 3）右搖桿左右撥一下時，視角與航向瞬間轉動的角度；0 = 關閉快速轉向。頭部轉向仍是主要的轉向方式，這個只用來在坐著玩時大幅調頭。")]
        [Range(0f, 90f)] [SerializeField] private float snapTurnDegrees = 30f;
        [Header("穩定與外觀")]
        [Tooltip("只用於視覺傾斜的模型根節點，不要指定真正的 Rigidbody 根物件。")]
        [SerializeField] private Transform bodyVisual;
        [Tooltip("移動時模型最多視覺傾斜幾度；目前為 18 度，只增加 FPV 靈活感，不影響 Rigidbody 或第一人稱攝影機。")]
        [SerializeField] private float maxTiltDegrees = 18f;
        [Tooltip("重心垂直偏移。負值較穩。")]
        [SerializeField] private float centerOfMassYOffset = -0.15f;

        [Header("槳葉")]
        [Tooltip("要旋轉的槳葉 Transform。")]
        [SerializeField] private Transform[] rotors;
        [Tooltip("槳葉最高轉速，單位是每秒角度。")]
        [SerializeField] private float rotorDegreesPerSecond = 2200f;
        [Tooltip("降落後槳葉減速速度，數值越低越有慣性。")]
        [SerializeField] private float rotorSlowdown = 1600f;

        [Header("音效")]
        [Tooltip("循環播放飛行聲的 AudioSource。")]
        [SerializeField] private AudioSource flightSource;
        [Tooltip("飛行時播放的槳葉或馬達循環音效。")]
        [SerializeField] private AudioClip flightClip;
        [Tooltip("碰撞時播放的音效。")]
        [SerializeField] private AudioClip impactClip;
        [Tooltip("飛行聲最大音量（槳葉滿轉時）；目前 0.5，懸停約為其 35%。")]
        [SerializeField] private float maxFlightVolume = 0.5f;
        [Tooltip("槳葉剛起轉時飛行聲的音高倍率；轉速越低越低沉。懸停（約 35% 轉速）時約為原音高 1.0。")]
        [Range(0.5f, 1.5f)] [SerializeField] private float minFlightPitch = 0.85f;
        [Tooltip("槳葉滿轉（俯衝）時飛行聲的音高倍率；音高隨實際槳葉轉速上升，模擬馬達轉速變化。")]
        [Range(0.5f, 2f)] [SerializeField] private float maxFlightPitch = 1.3f;
        [Tooltip("碰撞音效最低觸發速度，避免落地時一直卡卡作響。")]
        [SerializeField] private float impactVelocityThreshold = 2.5f;

        private Rigidbody body;
        private bool flying;
        private bool landing;
        private bool takingOff;
        private float takeoffTargetY;
        private float throttle;
        private float rotorSpeed;
        private float rotorAngle;
        private float nextImpactTime;
        private bool lastTakeoff;
        private bool lastLand;
        private Quaternion[] rotorStartRotations;
        private bool strikeMode;
        private float strikeSpeed;
        private float strikeAcceleration;
        private float strikeTurnResponsiveness;
        private float strikeSteeringLimitDegrees;
        private float strikeAimMouseSensitivity;
        private float strikeAimReturnSpeed;
        private Vector2 strikeAimOffset;
        private Vector3 strikeDirection;
        private Transform viewPivot;
        private Camera movementCamera;
        private Quaternion viewPivotStartRotation;
        private float mouseYaw;
        private float mousePitch;
        private bool snapTurnArmed = true;

        private float MaxHorizontalAcceleration => 9.81f * Mathf.Tan(maxBankAngle * Mathf.Deg2Rad);

        public bool IsFlying => flying;
        public bool IsStrikeMode => strikeMode;
        /// <summary>機身外觀模型根節點（主選單複製一份展示用）。</summary>
        public Transform BodyVisual => bodyVisual;
        /// <summary>槳葉 Transform（主選單展示模型依相對路徑找對應槳葉來旋轉）。</summary>
        public Transform[] Rotors => rotors;
        public Vector2 StrikeAimOffset => strikeAimOffset;
        /// <summary>實際負責出畫面的第一人稱鏡頭（OVR 骨架的 CenterEyeAnchor）；俯衝方向也以它為準，飛行介面縮小畫面時要套在這台。</summary>
        public Camera ViewCamera { get { if (movementCamera == null) ResolveViewReferences(); return movementCamera; } }
        public event System.Action<Vector3> StrikeImpact;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            // 不用 Rigidbody 阻尼：一般飛行自算空氣阻力，俯衝速度也才能真正達到設定值
            body.linearDamping = 0f;
            body.angularDamping = 6f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints = GroundedConstraints;
            body.centerOfMass = new Vector3(0f, centerOfMassYOffset, 0f);

            if (flightSource == null)
                flightSource = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();

            if (flightClip != null)
                flightSource.clip = flightClip;
            else
                flightClip = flightSource.clip;
            flightSource.loop = true;
            flightSource.playOnAwake = false;
            flightSource.volume = 0f;
            flightSource.spatialBlend = 0f;

            rotors ??= System.Array.Empty<Transform>();
            CacheRotorStartRotations();
            ResolveViewReferences();
        }

        private void Start()
        {
            ReadButtons(out lastTakeoff, out lastLand);
        }

        private void Update()
        {
            UpdateSnapTurn();
            UpdateMouseLook();
            ReadButtons(out bool takeoff, out bool land);
            if (takeoff && !lastTakeoff)
                StartFlight();
            if (land && !lastLand)
            {
                takingOff = false;
                landing = flying;
            }
            lastTakeoff = takeoff;
            lastLand = land;

            UpdateRotorsAndAudio();
        }

        private void FixedUpdate()
        {
            if (strikeMode)
            {
                UpdateStrike();
                return;
            }

            if (takingOff)
            {
                UpdateTakeoff();
                return;
            }

            Vector2 move = ReadMove();
            float vertical = ReadVertical();

            if (landing)
            {
                move *= 0.2f;
                vertical = -1f;
            }

            if (!flying)
            {
                throttle = 0f;
                if (bodyVisual != null)
                    bodyVisual.localRotation = Quaternion.Slerp(bodyVisual.localRotation, Quaternion.identity, 10f * Time.fixedDeltaTime);
                return;
            }

            body.useGravity = false;
            Vector3 viewForward = GetViewForward();
            Vector3 viewRight = GetViewRight(viewForward);
            Vector3 flightDirection = Vector3.ClampMagnitude(viewForward * move.y + viewRight * move.x, 1f);
            if (landing)
                flightDirection = Vector3.ProjectOnPlane(flightDirection, Vector3.up) * 0.2f;
            Vector3 targetVelocity = flightDirection * horizontalSpeed
                + Vector3.up * vertical * (landing ? landingSpeed : verticalSpeed);

            // 慣性飛行：先扣空氣阻力，再用有限推力把速度推向目標。
            // 水平推力（傾斜機身產生）是加速、煞車、轉彎共用的同一份上限，
            // 所以急轉時前進推力被分走會減速，調頭要先煞停再反向加速。
            float dt = Time.fixedDeltaTime;
            Vector3 velocity = body.linearVelocity;
            velocity -= dragCoefficient * velocity.magnitude * dt * velocity;
            Vector3 delta = targetVelocity - velocity;
            float maxHorizontal = MaxHorizontalAcceleration;
            float horizontalBudget = maxHorizontal * (move.sqrMagnitude < 0.01f ? releaseBrakeRatio : 1f);
            Vector3 horizontalAccel = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(delta, Vector3.up) / dt, horizontalBudget);
            float verticalAccel = Mathf.Clamp(delta.y / dt, -verticalAcceleration, verticalAcceleration);
            body.linearVelocity = velocity + (horizontalAccel + Vector3.up * verticalAccel) * dt;
            body.angularVelocity = Vector3.zero;

            // 機身外觀傾斜依實際水平推力方向：加速低頭、煞車抬頭、轉彎側傾
            Vector2 tilt = new Vector2(
                Vector3.Dot(horizontalAccel, viewRight),
                Vector3.Dot(horizontalAccel, Vector3.Cross(viewRight, Vector3.up))) / maxHorizontal;
            UpdateBodyVisual(tilt, viewForward);

            throttle = Mathf.Clamp01(0.35f + Mathf.Max(0f, vertical) * 0.45f + tilt.magnitude * 0.2f);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (strikeMode)
            {
                strikeMode = false;
                strikeAimOffset = Vector2.zero;
                Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
                StrikeImpact?.Invoke(point);
                return;
            }

            if (impactClip == null || flightSource == null || Time.time < nextImpactTime)
                return;

            if (collision.relativeVelocity.magnitude < impactVelocityThreshold)
                return;

            nextImpactTime = Time.time + 0.3f;
            flightSource.PlayOneShot(impactClip, 0.75f);
        }

        private void OnCollisionStay(Collision collision)
        {
            for (int i = 0; (landing || !flying) && i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > 0.5f)
                    StopFlight();
        }

        private void StartFlight()
        {
            if (flying)
            {
                landing = false;
                return;
            }

            body.isKinematic = false;
            body.useGravity = false;
            body.constraints = FlightConstraints;
            flying = true;
            landing = false;
            takeoffTargetY = body.position.y + Mathf.Max(0f, takeoffHeight);
            takingOff = takeoffTargetY > body.position.y;
            throttle = takingOff ? 0.75f : 0.35f;
            if (Application.platform != RuntimePlatform.Android)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void StopFlight()
        {
            flying = false;
            landing = false;
            takingOff = false;
            strikeMode = false;
            strikeAimOffset = Vector2.zero;
            throttle = 0f;
            body.constraints = GroundedConstraints;
            body.useGravity = false;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
        }

        public bool BeginStrike(float speed, float acceleration, float turnResponsiveness, float steeringLimitDegrees,
            float aimMouseSensitivity, float aimReturnSpeed)
        {
            if (!flying || takingOff)
                return false;

            landing = false;
            strikeMode = true;
            strikeSpeed = Mathf.Max(1f, speed);
            strikeAcceleration = Mathf.Max(1f, acceleration);
            strikeTurnResponsiveness = Mathf.Max(0.1f, turnResponsiveness);
            strikeSteeringLimitDegrees = Mathf.Clamp(steeringLimitDegrees, 5f, 90f);
            strikeAimMouseSensitivity = Mathf.Max(0.0001f, aimMouseSensitivity);
            strikeAimReturnSpeed = Mathf.Max(0.01f, aimReturnSpeed);
            strikeAimOffset = Vector2.zero;
            strikeDirection = GetViewForward();
            throttle = 1f;
            return true;
        }

        public void EndStrike()
        {
            if (!strikeMode)
                return;

            strikeMode = false;
            strikeAimOffset = Vector2.zero;
            SyncMouseLookToCurrentView();
        }

        public void ResetForRound(Vector3 position, Quaternion rotation)
        {
            StopFlight();
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            rotorSpeed = 0f;
            rotorAngle = 0f;
            mouseYaw = 0f;
            mousePitch = 0f;
            if (viewPivot != null)
                viewPivot.localRotation = viewPivotStartRotation;
            if (bodyVisual != null)
                bodyVisual.localRotation = Quaternion.identity;
            for (int i = 0; i < rotors.Length; i++)
                if (rotors[i] != null)
                    rotors[i].localRotation = rotorStartRotations[i];
            UpdateRotorsAndAudio();
        }

        public void StopForRoundEnd()
        {
            StopFlight();
        }

        private void UpdateStrike()
        {
            Vector3 desiredDirection = GetStrikeAimDirection();
            float turnBlend = 1f - Mathf.Exp(-strikeTurnResponsiveness * Time.fixedDeltaTime);
            strikeDirection = Vector3.Slerp(strikeDirection, desiredDirection, turnBlend).normalized;
            Vector3 targetVelocity = strikeDirection * strikeSpeed;
            body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, targetVelocity, strikeAcceleration * Time.fixedDeltaTime);
            body.angularVelocity = Vector3.zero;
            UpdateBodyVisual(Vector2.up, strikeDirection);
            FollowStrikeCamera();
            throttle = 1f;
        }

        private void UpdateTakeoff()
        {
            float remainingHeight = takeoffTargetY - body.position.y;
            if (remainingHeight <= 0.01f)
            {
                Vector3 position = body.position;
                position.y = takeoffTargetY;
                body.position = position;
                body.linearVelocity = Vector3.zero;
                takingOff = false;
                throttle = 0.35f;
                return;
            }

            float climbSpeed = Mathf.Min(Mathf.Max(0.1f, takeoffSpeed), remainingHeight / Time.fixedDeltaTime);
            body.useGravity = false;
            body.linearVelocity = Vector3.up * climbSpeed;
            body.angularVelocity = Vector3.zero;
            if (bodyVisual != null)
                bodyVisual.localRotation = Quaternion.Slerp(bodyVisual.localRotation, Quaternion.identity, 10f * Time.fixedDeltaTime);
            throttle = 0.75f;
        }

        private void UpdateRotorsAndAudio()
        {
            float targetRotor = flying ? throttle * rotorDegreesPerSecond : 0f;
            float change = (targetRotor > rotorSpeed ? rotorDegreesPerSecond * 3f : rotorSlowdown) * Time.deltaTime;
            rotorSpeed = Mathf.MoveTowards(rotorSpeed, targetRotor, change);
            rotorAngle += rotorSpeed * Time.deltaTime;

            for (int i = 0; i < rotors.Length; i++)
                if (rotors[i] != null)
                    rotors[i].localRotation = Quaternion.AngleAxis((i % 2 == 0 ? 1f : -1f) * rotorAngle, Vector3.up) * rotorStartRotations[i];

            if (flightSource == null)
                return;

            float audio01 = Mathf.Clamp01(rotorSpeed / Mathf.Max(1f, rotorDegreesPerSecond));
            flightSource.volume = Mathf.MoveTowards(flightSource.volume, audio01 * maxFlightVolume, 4f * Time.deltaTime);
            flightSource.pitch = Mathf.Lerp(minFlightPitch, maxFlightPitch, audio01);
            if (flightSource.clip != null && flightSource.volume > 0.01f && !flightSource.isPlaying)
                flightSource.Play();
            if (flightSource.volume <= 0.01f && flightSource.isPlaying)
                flightSource.Stop();
        }

        private void ResolveViewReferences()
        {
            viewPivot = transform.Find("FPSView");
            if (viewPivot != null)
                viewPivotStartRotation = viewPivot.localRotation;

            Transform centerEye = transform.Find("FPSView/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            movementCamera = centerEye != null ? centerEye.GetComponent<Camera>() : Camera.main;
            if (movementCamera == null)
                movementCamera = GetComponentInChildren<Camera>(true);
        }

        private void UpdateMouseLook()
        {
            // VR 由頭部直接控制視角與航向（俯衝時也一樣），不使用滑鼠／右搖桿平滑轉動視角，以免加重暈眩
            if (Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive || viewPivot == null || Mouse.current == null)
                return;
            // 暫停選單開啟中（時間停止）：不轉視角、點選單按鈕也不會重新鎖定游標
            if (Time.timeScale <= 0f)
                return;

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            if (!flying)
                return;
            // 手把右搖桿：不需鎖定游標，靈敏度與反轉由設定決定（每秒約 140 度 × 倍率）
            Vector2 stick = MR2FLYControls.Look.ReadValue<Vector2>();
            if (MR2FLYControls.PadInvertY) stick.y = -stick.y;
            if (stick.sqrMagnitude > 0.0001f)
            {
                if (strikeMode)
                {
                    // 俯衝中搖桿直接推動準星（1.6 = 推到底約 0.6 秒到瞄準極限），回正仍由 UpdateStrikeAim 處理
                    strikeAimOffset = Vector2.ClampMagnitude(strikeAimOffset + stick * (1.6f + strikeAimReturnSpeed) * Time.deltaTime, 1f);
                }
                else
                {
                    Vector2 turn = stick * (140f * MR2FLYControls.PadSensitivity * Time.deltaTime);
                    mouseYaw += turn.x;
                    mousePitch = Mathf.Clamp(mousePitch - turn.y, -maximumLookPitch, maximumLookPitch);
                    viewPivot.localRotation = viewPivotStartRotation * Quaternion.Euler(mousePitch, mouseYaw, 0f);
                }
            }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (strikeMode)
                    UpdateStrikeAim(Vector2.zero);
                if (Mouse.current.leftButton.wasPressedThisFrame)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
                return;
            }

            // 滑鼠靈敏度倍率與反轉 Y 軸來自設定（MR2FLYControls）
            Vector2 mouseDelta = Mouse.current.delta.ReadValue() * MR2FLYControls.MouseSensitivity;
            if (MR2FLYControls.MouseInvertY) mouseDelta.y = -mouseDelta.y;
            if (strikeMode)
            {
                UpdateStrikeAim(mouseDelta);
                return;
            }

            mouseDelta *= mouseSensitivity;
            mouseYaw += mouseDelta.x;
            mousePitch = Mathf.Clamp(mousePitch - mouseDelta.y, -maximumLookPitch, maximumLookPitch);
            viewPivot.localRotation = viewPivotStartRotation * Quaternion.Euler(mousePitch, mouseYaw, 0f);
        }

        /// <summary>
        /// VR 快速轉向：右搖桿（Quest 由虛擬手把橋接）左右撥過 0.75 時，整個追蹤空間瞬間轉 snapTurnDegrees，
        /// 回到 0.35 以下才能再轉。瞬間轉向不產生連續旋轉的視覺流動，是 VR 標準的舒適做法。
        /// 航向一律沿頭部（CenterEyeAnchor）方向，所以轉向後飛行與俯衝方向自然跟著改變。
        /// </summary>
        private void UpdateSnapTurn()
        {
            if (!XRSettings.isDeviceActive || viewPivot == null || snapTurnDegrees <= 0f || !flying || Time.timeScale <= 0f)
                return;
            float x = MR2FLYControls.Look.ReadValue<Vector2>().x;
            if (snapTurnArmed && Mathf.Abs(x) > 0.75f)
            {
                snapTurnArmed = false;
                mouseYaw += Mathf.Sign(x) * snapTurnDegrees;
                viewPivot.localRotation = viewPivotStartRotation * Quaternion.Euler(0f, mouseYaw, 0f);
            }
            else if (Mathf.Abs(x) < 0.35f)
            {
                snapTurnArmed = true;
            }
        }

        private void UpdateStrikeAim(Vector2 mouseDelta)
        {
            strikeAimOffset = Vector2.ClampMagnitude(
                strikeAimOffset + mouseDelta * strikeAimMouseSensitivity,
                1f);
            strikeAimOffset = Vector2.MoveTowards(strikeAimOffset, Vector2.zero, strikeAimReturnSpeed * Time.deltaTime);
        }

        private Vector3 GetStrikeAimDirection()
        {
            if (movementCamera == null)
                ResolveViewReferences();

            float angle = strikeSteeringLimitDegrees * Mathf.Deg2Rad;
            Vector3 localDirection = new Vector3(
                Mathf.Tan(strikeAimOffset.x * angle),
                Mathf.Tan(strikeAimOffset.y * angle),
                1f).normalized;
            Transform reference = movementCamera != null ? movementCamera.transform : viewPivot;
            return reference != null ? reference.TransformDirection(localDirection).normalized : transform.forward;
        }

        private void FollowStrikeCamera()
        {
            if (Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive || viewPivot == null)
                return;

            Vector3 up = Mathf.Abs(Vector3.Dot(strikeDirection, Vector3.up)) > 0.99f
                ? transform.forward
                : Vector3.up;
            viewPivot.rotation = Quaternion.LookRotation(strikeDirection, up);
        }

        private void SyncMouseLookToCurrentView()
        {
            if (Application.platform == RuntimePlatform.Android || XRSettings.isDeviceActive || viewPivot == null)
                return;

            Vector3 angles = (Quaternion.Inverse(viewPivotStartRotation) * viewPivot.localRotation).eulerAngles;
            mousePitch = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), -maximumLookPitch, maximumLookPitch);
            mouseYaw = Mathf.DeltaAngle(0f, angles.y);
            viewPivot.localRotation = viewPivotStartRotation * Quaternion.Euler(mousePitch, mouseYaw, 0f);
        }

        private Vector3 GetViewForward()
        {
            if (movementCamera == null)
                ResolveViewReferences();
            Vector3 forward = movementCamera != null ? movementCamera.transform.forward
                : viewPivot != null ? viewPivot.forward : transform.forward;
            return forward.sqrMagnitude > 0.001f ? forward.normalized : transform.forward;
        }

        private Vector3 GetViewRight(Vector3 viewForward)
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(viewForward, Vector3.up);
            return flatForward.sqrMagnitude > 0.001f
                ? Vector3.Cross(Vector3.up, flatForward.normalized)
                : transform.right;
        }

        private void UpdateBodyVisual(Vector2 move, Vector3 facingDirection)
        {
            if (bodyVisual == null)
                return;

            Vector3 flatFacing = Vector3.ProjectOnPlane(facingDirection, Vector3.up);
            float localYaw = flatFacing.sqrMagnitude > 0.001f
                ? Vector3.SignedAngle(transform.forward, flatFacing, Vector3.up)
                : 0f;
            Quaternion target = Quaternion.Euler(
                move.y * maxTiltDegrees,
                localYaw,
                -move.x * maxTiltDegrees);
            bodyVisual.localRotation = Quaternion.Slerp(bodyVisual.localRotation, target, 10f * Time.fixedDeltaTime);
        }

        private Vector2 ReadMove()
        {
            // 鍵盤 WASD 與手把左搖桿（可在設定中重新綁定）；Quest Touch 由 MR2FLYQuestGamepad 轉成手把輸入
            return Vector2.ClampMagnitude(MR2FLYControls.Move.ReadValue<Vector2>(), 1f);
        }

        private float ReadVertical()
        {
            float up = MR2FLYControls.Ascend.IsPressed() ? 1f : 0f;
            float down = MR2FLYControls.Descend.IsPressed() ? 1f : 0f;
            return up - down;
        }

        private void ReadButtons(out bool takeoff, out bool land)
        {
            takeoff = MR2FLYControls.Takeoff.IsPressed();
            land = MR2FLYControls.Land.IsPressed();
        }

        private void CacheRotorStartRotations()
        {
            rotorStartRotations = new Quaternion[rotors.Length];
            for (int i = 0; i < rotors.Length; i++)
                rotorStartRotations[i] = rotors[i] != null ? rotors[i].localRotation : Quaternion.identity;
        }
    }
}
