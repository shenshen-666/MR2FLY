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

        private void Start()
        {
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
            RaycastHit? ground = null;
            foreach (var hit in Physics.RaycastAll(nextPosition+Vector3.up*12f,Vector3.down,30f,~0,QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<NavMeshAgent>()!=null) continue;
                var surface = hit.collider.GetComponent<Unity.AI.Navigation.NavMeshModifier>();
                if (!(hit.collider is TerrainCollider) && (surface==null || !surface.overrideArea || surface.area!=0)) continue;
                if (!ground.HasValue || hit.distance<ground.Value.distance) ground=hit;
            }
            if (ground.HasValue) nextPosition.y = ground.Value.point.y;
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

            if (waiting)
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
            if (!agent.pathPending && agent.remainingDistance<=arrivalDistance)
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
            bool closeToLeader = convoyLeader!=null && Vector3.Distance(transform.position,convoyLeader.transform.position)<convoySpacing && Vector3.Dot(transform.forward,convoyLeader.transform.forward)>.3f && Vector3.Dot(transform.forward,convoyLeader.transform.position-transform.position)>0;
            Vector3 direction = agent.steeringTarget-transform.position;
            direction.y = 0;
            if (direction.sqrMagnitude<.02f) return;
            float angle = Vector3.Angle(transform.forward,direction);
            agent.isStopped = personAhead || closeToLeader || angle>55f;
            float speed = destination!=null ? Mathf.Min(patrolSpeed,destination.speedLimitKph/3.6f) : patrolSpeed;
            agent.speed = speed*Mathf.Lerp(.3f,1f,Mathf.InverseLerp(70,12,angle));
            Vector3 normal = ground.HasValue ? ground.Value.normal : Vector3.up;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(Vector3.ProjectOnPlane(direction,normal),normal),turnSpeed*Time.deltaTime);
        }
    }
}
