using UnityEngine;

namespace MR2FLY
{
    public sealed class MR2FLYEnemySoldier : MonoBehaviour
    {
        private enum EnemyState
        {
            Idle,
            Patrol,
            Flee
        }

        private MR2FLYMissionController mission;
        private Transform drone;
        private Collider ground;
        private Animator animator;
        private Transform alertMark;
        private EnemyState state;
        private Vector3 moveDirection;
        private Vector3 patrolTarget;
        private float walkSpeed;
        private float runSpeed;
        private float patrolRadius;
        private float visionDistance;
        private float visionAngle;
        private float fleeDistance;
        private float detectionCooldown;
        private float stateTimer;
        private float fleeTravelled;
        private float nextDetectionTime;
        private float alertUntil;
        private bool hadVisualContact;

        public bool IsDead { get; private set; }

        public void Configure(
            MR2FLYMissionController owner,
            Transform droneTarget,
            Collider campusGround,
            float patrolWalkSpeed,
            float escapeRunSpeed,
            float patrolRange,
            float sightDistance,
            float sightAngle,
            float escapeDistance,
            float sightCooldown,
            float alertScale = 1.6f)
        {
            mission = owner;
            drone = droneTarget;
            ground = campusGround;
            walkSpeed = patrolWalkSpeed;
            runSpeed = escapeRunSpeed;
            patrolRadius = patrolRange;
            visionDistance = sightDistance;
            visionAngle = sightAngle;
            fleeDistance = escapeDistance;
            detectionCooldown = sightCooldown;
            animator = GetComponentInChildren<Animator>();
            EnsureCollisionBody();
            CreateAlertMark(alertScale);
            EnterIdle();
        }

        private void Update()
        {
            if (IsDead || mission == null || !mission.RoundIsActive)
                return;

            UpdateVision();
            switch (state)
            {
                case EnemyState.Idle:
                    stateTimer -= Time.deltaTime;
                    SetAnimationSpeed(0f);
                    if (stateTimer <= 0f)
                        ChoosePatrolTarget();
                    break;
                case EnemyState.Patrol:
                    if (MoveTowards(patrolTarget, walkSpeed))
                        EnterIdle();
                    break;
                case EnemyState.Flee:
                    UpdateFlee();
                    break;
            }
        }

        private void LateUpdate()
        {
            if (alertMark == null)
                return;

            alertMark.gameObject.SetActive(Time.time < alertUntil && !IsDead);
            Camera camera = Camera.main;
            if (alertMark.gameObject.activeSelf && camera != null)
                alertMark.rotation = Quaternion.LookRotation(alertMark.position - camera.transform.position, Vector3.up);
        }

        public void Kill()
        {
            IsDead = true;
            SetAnimationSpeed(0f);
            if (alertMark != null)
                alertMark.gameObject.SetActive(false);
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
                renderer.enabled = false;
            foreach (Collider collider in GetComponentsInChildren<Collider>())
                collider.enabled = false;
        }

        private void UpdateVision()
        {
            bool seesDrone = CanSeeDrone();
            if (seesDrone && !hadVisualContact && Time.time >= nextDetectionTime)
            {
                hadVisualContact = true;
                nextDetectionTime = Time.time + detectionCooldown;
                alertUntil = Time.time + 2.5f;
                mission.RegisterDetection();
                BeginFlee();
            }
            else if (!seesDrone)
            {
                hadVisualContact = false;
            }
        }

        private bool CanSeeDrone()
        {
            if (drone == null)
                return false;

            Vector3 eye = transform.position + Vector3.up * 1.6f;
            Vector3 toDrone = drone.position - eye;
            if (toDrone.sqrMagnitude > visionDistance * visionDistance)
                return false;

            Vector3 flatDirection = Vector3.ProjectOnPlane(toDrone, Vector3.up);
            if (flatDirection.sqrMagnitude < 0.001f || Vector3.Angle(transform.forward, flatDirection) > visionAngle * 0.5f)
                return false;

            RaycastHit[] hits = Physics.RaycastAll(eye, toDrone.normalized, toDrone.magnitude, ~0, QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            Collider closest = null;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.distance >= closestDistance)
                    continue;
                closestDistance = hit.distance;
                closest = hit.collider;
            }
            return closest != null && closest.GetComponentInParent<MR2FLYDroneController>() != null;
        }

        private void BeginFlee()
        {
            Vector3 away = Vector3.ProjectOnPlane(transform.position - drone.position, Vector3.up).normalized;
            if (away.sqrMagnitude < 0.01f)
                away = transform.forward;
            moveDirection = Quaternion.Euler(0f, Random.Range(-55f, 55f), 0f) * away;
            fleeTravelled = 0f;
            state = EnemyState.Flee;
        }

        private void UpdateFlee()
        {
            if (ObstacleAhead(moveDirection))
                moveDirection = Quaternion.Euler(0f, Random.Range(70f, 150f) * (Random.value < 0.5f ? -1f : 1f), 0f) * moveDirection;

            Vector3 before = transform.position;
            MoveInDirection(moveDirection, runSpeed);
            fleeTravelled += Vector3.Distance(before, transform.position);
            if (fleeTravelled >= fleeDistance)
                EnterIdle();
        }

        private bool MoveTowards(Vector3 target, float speed)
        {
            Vector3 direction = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (direction.sqrMagnitude < 1f)
                return true;
            direction.Normalize();
            if (ObstacleAhead(direction))
            {
                EnterIdle();
                return true;
            }
            MoveInDirection(direction, speed);
            return false;
        }

        private void MoveInDirection(Vector3 direction, float speed)
        {
            Vector3 candidate = transform.position + direction * speed * Time.deltaTime;
            if (!TryGround(candidate, out Vector3 grounded))
                return;

            transform.position = grounded;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction, Vector3.up), 9f * Time.deltaTime);
            SetAnimationSpeed(speed / Mathf.Max(0.01f, runSpeed));
        }

        private bool ObstacleAhead(Vector3 direction)
        {
            RaycastHit[] hits = Physics.SphereCastAll(
                transform.position + Vector3.up * 0.9f,
                0.35f,
                direction,
                1.2f,
                ~0,
                QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
                if (!hit.collider.transform.IsChildOf(transform) &&
                    hit.collider.GetComponentInParent<MR2FLYDroneController>() == null &&
                    hit.collider != ground &&
                    (ground != null || Mathf.Abs(hit.normal.y) < 0.65f))
                    return true;
            return false;
        }

        private void ChoosePatrolTarget()
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * patrolRadius;
                Vector3 candidate = transform.position + new Vector3(offset.x, 0f, offset.y);
                if (TryGround(candidate, out patrolTarget))
                {
                    state = EnemyState.Patrol;
                    return;
                }
            }
            EnterIdle();
        }

        private bool TryGround(Vector3 position, out Vector3 result)
        {
            result = position;
            Vector3 origin = ground != null
                ? new Vector3(position.x, ground.bounds.max.y + 40f, position.z)
                : position + Vector3.up * 4f;
            float distance = ground != null ? ground.bounds.size.y + 100f : 12f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, distance, ~0, QueryTriggerInteraction.Ignore);
            float closestDistance = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                if ((ground != null && hit.collider != ground) ||
                    hit.collider.transform.IsChildOf(transform) ||
                    hit.collider.GetComponentInParent<MR2FLYDroneController>() != null ||
                    hit.distance >= closestDistance ||
                    hit.normal.y < 0.45f)
                    continue;
                closestDistance = hit.distance;
                result = hit.point;
            }
            return closestDistance < float.MaxValue;
        }

        private void EnterIdle()
        {
            state = EnemyState.Idle;
            stateTimer = Random.Range(1.5f, 4f);
            SetAnimationSpeed(0f);
        }

        private void CreateAlertMark(float scale)
        {
            scale = Mathf.Max(0.1f, scale);
            GameObject mark = new GameObject("Enemy Alert Mark");
            mark.transform.SetParent(transform, false);
            mark.transform.localPosition = new Vector3(0f, 2f + 0.35f * scale, 0f);
            mark.transform.localScale = Vector3.one * scale;
            TextMesh text = mark.AddComponent<TextMesh>();
            text.text = "!";
            text.fontSize = 96;
            text.characterSize = 0.035f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(1f, 0.1f, 0.05f, 1f);
            alertMark = mark.transform;
            mark.SetActive(false);
        }

        private void EnsureCollisionBody()
        {
            if (GetComponentInChildren<Collider>() != null)
                return;

            CapsuleCollider collisionBody = gameObject.AddComponent<CapsuleCollider>();
            collisionBody.center = new Vector3(0f, 1f, 0f);
            collisionBody.height = 2f;
            collisionBody.radius = 0.35f;
        }

        private void SetAnimationSpeed(float value)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
                return;

            for (int i = 0; i < animator.parameters.Length; i++)
                if (animator.parameters[i].type == AnimatorControllerParameterType.Float &&
                    animator.parameters[i].nameHash == Animator.StringToHash("Speed"))
                {
                    animator.SetFloat("Speed", value);
                    return;
                }
        }
    }
}
