using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class MR2FLYVehiclePatrol : MonoBehaviour
    {
        [Tooltip("按順序巡邏的世界路點；使用獨立寬車體導航，不直接穿越障礙或河道。")]
        [SerializeField] private Transform[] route;
        [Tooltip("車輛巡邏最高速度，單位為公尺／秒。")]
        [Min(.1f)] [SerializeField] private float patrolSpeed = 3f;
        [Tooltip("車身每秒最多轉動角度；急彎時會主動減速。")]
        [Min(1f)] [SerializeField] private float turnSpeed = 35f;
        [Tooltip("到達每個巡邏點後停留幾秒，再繼續下一段。")]
        [Min(0f)] [SerializeField] private float waitSeconds = 2f;
        [Tooltip("有獨立樞紐的車輪，用實際行進距離帶動旋轉。")]
        [SerializeField] private Transform[] wheels;
        [Tooltip("只對履帶 Renderer 捲動貼圖，其他車身材質不會移動。")]
        [SerializeField] private Renderer[] tracks;
        [Tooltip("同一車隊的前車；保持車距後沿相同營地調度路線行駛。領車留空。")]
        [SerializeField] private MR2FLYVehiclePatrol convoyLeader;
        [Tooltip("與前車保持的最小中心距離，需配合放大車體的實際長度。")]
        [Min(5f)] [SerializeField] private float convoySpacing = 30f;
        [Tooltip("場景載入後的出發延遲，讓不同車隊及前後車錯開離營。")]
        [Min(0f)] [SerializeField] private float departureDelay;
        [Tooltip("首次出發的目標路點索引；0 表示從第一點開始。")]
        [Min(0)] [SerializeField] private int firstDestination;
        [Tooltip("接獲攔截請求後，停在距離無人機最後位置多少公尺處開火。")]
        [Min(5f)] [SerializeField] private float interceptStandoff = 30f;
        [Tooltip("車載機槍有效射程，單位公尺。")]
        [Min(10f)] [SerializeField] private float interceptFireRange = 120f;
        [Tooltip("機槍每次點放的間隔秒數。")]
        [Min(.1f)] [SerializeField] private float interceptFireInterval = .5f;
        [Tooltip("近距離靜止目標的單發基礎命中率；距離與無人機速度會再降低。")]
        [Range(0f, 1f)] [SerializeField] private float interceptHitChance = .2f;
        [Tooltip("攔截任務最長持續秒數；逾時或失去目標後回到原巡邏路線。")]
        [Min(5f)] [SerializeField] private float interceptSeconds = 45f;
        [Tooltip("只接受此距離內的攔截請求，單位公尺。")]
        [Min(10f)] [SerializeField] private float interceptRadius = 450f;
        private MR2FLYBattlefieldMission interceptMission;
        private Vector3 interceptPoint;
        private float interceptUntil, nextRetarget, nextBurst;
        private NavMeshAgent agent;
        private int nextPoint;
        private float waitUntil;
        private bool waiting;
        private Vector3 previousPosition;
        private float trackOffset;
        private MaterialPropertyBlock properties;
        private MR2FLYVehicleWaypoint destination;
        public float TravelledMeters { get; private set; }
        public int VisitedPoints { get; private set; }
        public int CampArrivals { get; private set; }
        public bool IsWaiting => waiting;
        public string Destination => route==null || route.Length==0 ? "" : route[(nextPoint+route.Length-1)%route.Length].name;
        public bool IsIntercepting => interceptMission!=null;
        public int InterceptBursts { get; private set; }
        /// <summary>不在橋上、沒有其他任務且導航正常時才可抽調。</summary>
        public bool CanIntercept => enabled && agent!=null && agent.isOnNavMesh && interceptMission==null &&
            (destination==null || destination.bridge==null); // 排隊過橋或在橋上的車不抽調，避免卡住橋梁排隊

        private Vector3? yieldSpot;
        /// <summary>正在路邊讓道給任務車隊。</summary>
        public bool IsYielding => yieldSpot.HasValue;

        /// <summary>開到路邊 spot 停下讓道（任務車隊要通過）；到不了就原地停車。</summary>
        public void PullOver(Vector3 spot)
        {
            if (!enabled || agent==null || !agent.isOnNavMesh || interceptMission!=null) return;
            ReleaseBridges();
            var path = new NavMeshPath();
            yieldSpot = spot;
            waiting = false;
            if (agent.CalculatePath(spot,path) && path.status==NavMeshPathStatus.PathComplete)
            {
                agent.autoBraking = true;
                agent.isStopped = false;
                agent.SetPath(path);
            }
            else { agent.ResetPath(); agent.isStopped = true; }
        }

        private void ReleaseBridges()
        {
            foreach (var bridge in FindObjectsByType<MR2FLYBridgeTraffic>(FindObjectsSortMode.None)) bridge.Release(this);
        }

        /// <summary>車隊過去了：回到巡邏路線（重新開往下一個巡邏點）。</summary>
        public void ResumePatrol()
        {
            if (!yieldSpot.HasValue) return;
            yieldSpot = null;
            waiting = true;
            waitUntil = Time.time+1f;
        }

        public bool BeginIntercept(MR2FLYBattlefieldMission mission,Vector3 position)
        {
            if (!CanIntercept || Vector3.Distance(transform.position,position)>interceptRadius) return false;
            yieldSpot = null;
            ReleaseBridges();
            interceptMission = mission;
            interceptUntil = Time.time+interceptSeconds;
            if (!Retarget(position)) { interceptMission = null; return false; }
            waiting = false;
            destination = null;
            return true;
        }

        private bool Retarget(Vector3 threat)
        {
            nextRetarget = Time.time+3f;
            Vector3 away = transform.position-threat; away.y = 0;
            away = away.sqrMagnitude>1 ? away.normalized : -transform.forward;
            var filter = new NavMeshQueryFilter{agentTypeID=agent.agentTypeID,areaMask=agent.areaMask};
            var terrain = Terrain.activeTerrain;
            for (int i=0;i<12;i++)
            {
                // 無人機在空中：先把候選點投影回地面再找車輛導航區。
                float standoff = interceptStandoff*(i<6 ? 1f : 1.6f);
                Vector3 candidate = threat+Quaternion.Euler(0,(i%6-2.5f)*25f,0)*away*standoff;
                if (terrain!=null) candidate.y = terrain.SampleHeight(candidate)+terrain.transform.position.y;
                if (!NavMesh.SamplePosition(candidate,out var hit,15f,filter)) continue;
                var path = new NavMeshPath();
                if (!agent.CalculatePath(hit.position,path) || path.status!=NavMeshPathStatus.PathComplete) continue;
                interceptPoint = hit.position;
                agent.isStopped = false;
                agent.autoBraking = true;
                agent.SetPath(path);
                return true;
            }
            return false;
        }

        private void EndIntercept()
        {
            interceptMission = null;
            waiting = true;
            waitUntil = Time.time+2f;
            agent.ResetPath();
        }

        private void UpdateIntercept()
        {
            var drone = interceptMission.Drone;
            if (!interceptMission.IsActive || Time.time>interceptUntil) { EndIntercept(); return; }
            Vector3 turret = transform.position+Vector3.up*3.2f;
            bool flying = drone.isActiveAndEnabled && drone.IsFlying;
            float distance = flying ? Vector3.Distance(turret,drone.transform.position) : float.PositiveInfinity;
            if (flying && Time.time>=nextRetarget && distance>interceptStandoff*1.3f && distance<interceptRadius) Retarget(drone.transform.position);
            if (!flying || distance>interceptFireRange || Time.time<nextBurst) return;
            Vector3 aim = drone.transform.position-turret;
            foreach (var hit in Physics.RaycastAll(turret,aim.normalized,distance,~0,QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform) && !hit.transform.IsChildOf(drone.transform)) return; // 視線被擋
            nextBurst = Time.time+interceptFireInterval;
            InterceptBursts++;
            interceptUntil = Mathf.Max(interceptUntil,Time.time+10f);
            bool hitDrone = interceptMission.TryHitDrone(turret,interceptHitChance,interceptFireRange);
            var tracer = new GameObject("Tank MG Tracer").AddComponent<LineRenderer>();
            tracer.sharedMaterial = interceptMission.WarningShotMaterial;
            tracer.startWidth = .05f; tracer.endWidth = .015f; tracer.positionCount = 2;
            tracer.SetPosition(0,turret+aim.normalized*2.5f);
            tracer.SetPosition(1,drone.transform.position+(hitDrone ? Vector3.zero : Random.insideUnitSphere*3f));
            Destroy(tracer.gameObject,.06f);
        }

        private float halfLength = 2.5f, halfWidth = 1.2f, footprintCenterZ;

        /// <summary>腳下實體表面高度（Terrain 或標記為可行走的橋面），忽略其他車輛。</summary>
        private bool SurfaceAt(Vector3 p,out float y,out Vector3 normal)
        {
            RaycastHit? ground = null;
            foreach (var hit in Physics.RaycastAll(p+Vector3.up*12f,Vector3.down,30f,~0,QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<NavMeshAgent>()!=null) continue;
                var surface = hit.collider.GetComponent<Unity.AI.Navigation.NavMeshModifier>();
                if (!(hit.collider is TerrainCollider) && (surface==null || !surface.overrideArea || surface.area!=0)) continue;
                if (!ground.HasValue || hit.distance<ground.Value.distance) ground=hit;
            }
            y = ground.HasValue ? ground.Value.point.y : 0;
            normal = ground.HasValue ? ground.Value.normal : Vector3.up;
            return ground.HasValue;
        }

        /// <summary>四角加中心量地面，回傳車體樞紐（履帶底）應在的高度與擬合坡面的法線。</summary>
        private bool FitGround(Vector3 p,out float y,out Vector3 normal)
        {
            if (!SurfaceAt(p,out float center,out normal)) { y = 0; return false; }
            Vector3 fwd = transform.forward; fwd.y = 0; fwd = fwd.sqrMagnitude>1e-4f ? fwd.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up,fwd);
            Vector3 mid = p+fwd*footprintCenterZ;
            float H(Vector3 q) => SurfaceAt(q,out float h,out _) ? h : center;
            Vector3 front = mid+fwd*halfLength, back = mid-fwd*halfLength, r = mid+right*halfWidth, l = mid-right*halfWidth;
            front.y = H(front); back.y = H(back); r.y = H(r); l.y = H(l);
            Vector3 fitted = Vector3.Cross(front-back,r-l).normalized;
            if (fitted.y<0) fitted = -fitted;
            if (fitted.y>.5f) normal = fitted;
            // 以擬合坡面放樞紐，再檢查四角與中心，任何一點低於地面就整台抬高
            float planeY = (front.y+back.y+r.y+l.y)*.25f;
            y = planeY;
            foreach (var q in new[] { front,back,r,l,new Vector3(p.x,center,p.z) })
            {
                Vector3 offset = q-p; offset.y = 0;
                float planeAt = y-(normal.x*offset.x+normal.z*offset.z)/Mathf.Max(normal.y,.5f);
                if (q.y>planeAt) y += q.y-planeAt;
            }
            return true;
        }

        private void Start()
        {
            var box = GetComponent<BoxCollider>();
            if (box != null)
            {
                Vector3 s = Vector3.Scale(box.size,transform.lossyScale);
                halfLength = s.z*.5f*.85f; halfWidth = s.x*.5f*.85f; footprintCenterZ = box.center.z*transform.lossyScale.z;
            }
            agent = GetComponent<NavMeshAgent>();
            agent.updateRotation = false;
            agent.updatePosition = false;
            agent.baseOffset = 0;
            previousPosition = transform.position;
            properties = new MaterialPropertyBlock();
            waiting = true;
            waitUntil = Time.time+departureDelay;
            nextPoint = route==null || route.Length==0 ? 0 : firstDestination%route.Length;
            if (!agent.isOnNavMesh || route==null || route.Length<2)
            {
                Debug.LogError("[MR2FLY] 坦克缺少可通行車輛導航或巡邏路線。",this);
                enabled = false;
            }
        }

        private void Update()
        {
            // 以腳下實體表面貼地，橋面高於河床，不能一律拉回 Terrain 高度。
            Vector3 nextPosition = agent.nextPosition;
            // 避免窄路避讓或導航重新投影瞬間推移車體；畫面位移也必須遵守路段限速。
            Vector3 horizontal = new Vector3(nextPosition.x-previousPosition.x,0,nextPosition.z-previousPosition.z);
            float limit = destination!=null ? Mathf.Min(patrolSpeed,destination.speedLimitKph/3.6f) : patrolSpeed;
            float maximum = agent.isStopped ? 0 : limit*Time.deltaTime;
            if (horizontal.magnitude>maximum)
            {
                horizontal = horizontal.normalized*maximum;
                nextPosition.x = previousPosition.x+horizontal.x;
                nextPosition.z = previousPosition.z+horizontal.z;
                agent.nextPosition = nextPosition;
            }
            // 車身前後左右四點量地面：以四點擬合坡面決定俯仰／側傾，並把車身抬到沒有任何一角陷進地面。
            // 原本只量車體中心一點，在凹凸坡面上車頭或車尾會插進土裡。
            bool hasGround = FitGround(nextPosition,out float groundY,out Vector3 groundNormal);
            if (hasGround) nextPosition.y = groundY;
            transform.position = nextPosition;
            Vector3 movement = transform.position-previousPosition;
            previousPosition = transform.position;
            float distance = movement.magnitude;
            TravelledMeters += distance;
            float signedDistance = distance*Mathf.Sign(Vector3.Dot(movement,transform.forward));
            foreach (var wheel in wheels)
            {
                var mesh = wheel.GetComponent<MeshFilter>().sharedMesh;
                float diameter = mesh.bounds.size.y*wheel.lossyScale.y;
                if (diameter>.01f) wheel.Rotate(Vector3.right,signedDistance/(Mathf.PI*diameter)*360,Space.Self);
            }
            trackOffset = Mathf.Repeat(trackOffset+signedDistance*.22f,1f);
            foreach (var track in tracks)
            {
                var material = track.sharedMaterial;
                Vector2 scale = material.GetTextureScale("_BaseMap");
                Vector2 offset = material.GetTextureOffset("_BaseMap");
                track.GetPropertyBlock(properties);
                properties.SetVector("_BaseMap_ST",new Vector4(scale.x,scale.y,offset.x+trackOffset,offset.y));
                track.SetPropertyBlock(properties);
            }

            if (interceptMission!=null)
            {
                UpdateIntercept();
                if (interceptMission==null) return;
                if (!agent.pathPending && agent.remainingDistance<=agent.stoppingDistance+2f) agent.isStopped = true;
            }
            else if (yieldSpot.HasValue)
            {
                // 讓道：到了路邊就停著等
                if (!agent.hasPath || !agent.pathPending && agent.remainingDistance<=agent.stoppingDistance+2f) { agent.isStopped = true; return; }
            }
            else if (waiting)
            {
                if (Time.time<waitUntil) return;
                destination = route[nextPoint].GetComponent<MR2FLYVehicleWaypoint>();
                if (destination!=null && destination.bridge!=null && !destination.bridge.RequestPassage(this))
                {
                    agent.isStopped = true;
                    return;
                }
                var path = new NavMeshPath();
                if (!agent.CalculatePath(route[nextPoint].position,path) || path.status!=NavMeshPathStatus.PathComplete)
                {
                    waitUntil = Time.time+3f;
                    return;
                }
                agent.autoBraking = destination==null || destination.dwellSeconds>0;
                nextPoint = (nextPoint+1)%route.Length;
                agent.isStopped = false;
                agent.SetPath(path);
                waiting = false;
            }
            float arrivalDistance = destination!=null && destination.dwellSeconds<=0 ? agent.radius*.7f+1f : agent.stoppingDistance+.3f;
            if (interceptMission==null && !yieldSpot.HasValue && !agent.pathPending && agent.remainingDistance<=arrivalDistance)
            {
                waiting = true;
                float dwell = destination!=null ? destination.dwellSeconds : waitSeconds;
                agent.isStopped = dwell>0;
                waitUntil = Time.time+dwell;
                if (dwell>5f) CampArrivals++;
                VisitedPoints++;
                return;
            }
            bool personAhead = false;
            foreach (var hit in Physics.OverlapSphere(transform.position+transform.forward*(agent.radius+2f)+Vector3.up,agent.radius*.65f,~0,QueryTriggerInteraction.Ignore))
                if (hit.GetComponentInParent<MR2FLYNpcDutyAgent>()!=null) { personAhead=true; break; }
            bool closeToLeader = interceptMission==null && convoyLeader!=null &&Vector3.Distance(transform.position,convoyLeader.transform.position)<convoySpacing && Vector3.Dot(transform.forward,convoyLeader.transform.forward)>.3f && Vector3.Dot(transform.forward,convoyLeader.transform.position-transform.position)>0;
            Vector3 direction = agent.steeringTarget-transform.position;
            direction.y = 0;
            if (direction.sqrMagnitude<.02f) return;
            float angle = Vector3.Angle(transform.forward,direction);
            bool holding = interceptMission!=null && !agent.pathPending && agent.remainingDistance<=agent.stoppingDistance+2f;
            agent.isStopped = personAhead || closeToLeader || angle>55f || holding;
            float speed = destination!=null ? Mathf.Min(patrolSpeed,destination.speedLimitKph/3.6f) : patrolSpeed;
            agent.speed = speed*Mathf.Lerp(.3f,1f,Mathf.InverseLerp(70,12,angle));
            Vector3 normal = hasGround ? groundNormal : Vector3.up;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(Vector3.ProjectOnPlane(direction,normal),normal),turnSpeed*Time.deltaTime);
        }
    }
}
