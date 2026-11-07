using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>NPC 平時可選擇的活動種類；由活動點提供，NPC 依當下需求自行評分選擇。</summary>
    public enum NpcActivity { Guard, Patrol, Haul, Work, Train, Chat, Rest, Armory }

    /// <summary>
    /// 營地裡的共用活動點（Smart Object）。點位屬於地點而不屬於某個人：
    /// 例如補給箱堆、工作台、營火、訓練場、哨位。NPC 預約空位後前往，用完釋放。
    /// </summary>
    public sealed class MR2FLYActivitySpot : MonoBehaviour
    {
        private static readonly List<MR2FLYActivitySpot> registry = new List<MR2FLYActivitySpot>();
        public static IReadOnlyList<MR2FLYActivitySpot> All => registry;

        [Tooltip("此地點提供的活動：站哨、巡邏、搬運、工作、訓練、聊天或休息。")]
        [SerializeField] private NpcActivity activity;
        [Tooltip("所屬營地編號；NPC 只會選擇自己營地的活動點。")]
        [SerializeField] private int camp;
        [Tooltip("同時可容納的人數；額滿時其他 NPC 會改選別處。")]
        [Min(1)] [SerializeField] private int capacity = 1;
        [Tooltip("多人時的站位圈半徑（公尺）；聊天、休息會圍成一圈面向中心。")]
        [Min(0f)] [SerializeField] private float slotRadius = 1.2f;
        [Tooltip("到達後停留的最短與最長秒數。")]
        [SerializeField] private Vector2 dwellSeconds = new Vector2(8f, 16f);
        [Tooltip("搬運起點專用：把貨物送往的卸貨點；其他活動留空。")]
        [SerializeField] private MR2FLYActivitySpot deliverTo;
        [Tooltip("勾選時面向此物件的前方（例如哨位朝外、靶場朝靶）；未勾選時多人面向圈中心。")]
        [SerializeField] private bool faceForward;
        [Tooltip("在此處可用的動作（Animator 狀態名稱），NPC 會隨機選用並每隔幾秒換一個；留空使用該活動的預設動作。")]
        [SerializeField] private string[] animations = new string[0];
        [Tooltip("座位（相對此點的位置，例如長凳上的位置）；有座位時 NPC 走到旁邊後坐下，面向此點中心。")]
        [SerializeField] private Vector3[] seats = new Vector3[0];

        private readonly List<MR2FLYNpcDutyAgent> occupants = new List<MR2FLYNpcDutyAgent>();
        private readonly List<int> occupantSlots = new List<int>();
        private Vector3[] slots;

        public NpcActivity Activity => activity;
        public int Camp => camp;
        public int Capacity => capacity;
        public Vector2 DwellSeconds => dwellSeconds;
        public MR2FLYActivitySpot DeliverTo => deliverTo;
        public bool FaceForward => faceForward;
        public int OccupantCount => occupants.Count;
        public IReadOnlyList<MR2FLYNpcDutyAgent> Occupants => occupants;
        public bool HasRoom => occupants.Count < capacity;
        public string[] Animations => animations;

        public void SetAnimations(params string[] states) { animations = states ?? new string[0]; }
        public bool IsSeated => seats != null && seats.Length > 0;

        private MR2FLYSupplyStack stack; private bool stackLooked;
        private MR2FLYWeaponRack rack; private bool rackLooked;
        /// <summary>此處的實體木箱堆（取貨／卸貨點才有）。</summary>
        public MR2FLYSupplyStack SupplyStack { get { if (!stackLooked) { stack = GetComponentInChildren<MR2FLYSupplyStack>(); stackLooked = true; } return stack; } }
        /// <summary>此處的槍架（武器架點才有）。</summary>
        public MR2FLYWeaponRack Rack { get { if (!rackLooked) { rack = GetComponentInChildren<MR2FLYWeaponRack>(); rackLooked = true; } return rack; } }

        public void SetSeats(Vector3[] localSeats)
        {
            seats = localSeats ?? new Vector3[0];
            capacity = Mathf.Max(1, seats.Length);
            slots = null;
        }

        /// <summary>此人預約的座位：世界座標與坐下後面向（朝桌子中心）。</summary>
        public bool TryGetSeat(MR2FLYNpcDutyAgent npc, out Vector3 seat, out Quaternion facing)
        {
            seat = default; facing = Quaternion.identity;
            int index = occupants.IndexOf(npc);
            if (!IsSeated || index < 0) return false;
            int slot = Mathf.Clamp(occupantSlots[index], 0, seats.Length - 1);
            seat = transform.TransformPoint(seats[slot]);
            Vector3 look = Vector3.ProjectOnPlane(transform.TransformDirection(new Vector3(0, 0, -Mathf.Sign(seats[slot].z))), Vector3.up);
            facing = look.sqrMagnitude > .001f ? Quaternion.LookRotation(look) : transform.rotation;
            return true;
        }

        public void Configure(NpcActivity type, int campIndex, int size, float radius, Vector2 dwell, bool forward, MR2FLYActivitySpot delivery = null)
        {
            activity = type; camp = campIndex; capacity = Mathf.Max(1, size); slotRadius = radius;
            dwellSeconds = dwell; faceForward = forward; deliverTo = delivery; slots = null;
        }

        private void OnEnable() { if (!registry.Contains(this)) registry.Add(this); }
        private void OnDisable() { registry.Remove(this); occupants.Clear(); occupantSlots.Clear(); }

        /// <summary>預約一個空位，回傳該位置；額滿時回傳 false。</summary>
        public bool TryReserve(MR2FLYNpcDutyAgent npc, out Vector3 position)
        {
            position = transform.position;
            int index = occupants.IndexOf(npc);
            if (index >= 0) { position = Slot(occupantSlots[index]); return true; }
            if (!HasRoom) return false;
            int free = 0;
            while (occupantSlots.Contains(free)) free++;
            occupants.Add(npc);
            occupantSlots.Add(free);
            position = Slot(free);
            return true;
        }

        public void Release(MR2FLYNpcDutyAgent npc)
        {
            int index = occupants.IndexOf(npc);
            if (index < 0) return;
            occupants.RemoveAt(index);
            occupantSlots.RemoveAt(index);
        }

        public bool IsOccupiedBy(MR2FLYNpcDutyAgent npc) => occupants.Contains(npc);

        /// <summary>找出指定營地內最近的某類活動點（例如武器架）；沒有時回傳 null。</summary>
        public static MR2FLYActivitySpot Nearest(int campIndex, NpcActivity type, Vector3 position, float maxDistance = float.PositiveInfinity, bool requireRifle = false)
        {
            MR2FLYActivitySpot best = null;
            float bestDistance = maxDistance;
            foreach (var spot in registry)
            {
                if (spot.camp != campIndex || spot.activity != type) continue;
                if (type == NpcActivity.Armory && requireRifle && (spot.Rack == null || spot.Rack.Available == 0)) continue;
                float distance = Vector3.Distance(spot.transform.position, position);
                if (distance < bestDistance) { bestDistance = distance; best = spot; }
            }
            return best;
        }

        /// <summary>武器架等「取用點」的取用位置：站在點前方隨機一小段距離，不佔名額。</summary>
        public Vector3 AccessPoint(Vector3 from)
        {
            Vector3 offset = transform.right * Random.Range(-.6f, .6f);
            Vector3 point = transform.position + offset;
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            return NavMesh.SamplePosition(point, out var hit, 1.5f, filter) ? hit.position : transform.position;
        }

        /// <summary>到達後應面向的方向。</summary>
        public Quaternion FacingFrom(Vector3 position)
        {
            Vector3 look = faceForward || capacity == 1 ? transform.forward : transform.position - position;
            look.y = 0;
            return look.sqrMagnitude > .001f ? Quaternion.LookRotation(look) : transform.rotation;
        }

        private Vector3 Slot(int index)
        {
            if (slots == null) BuildSlots();
            return slots[Mathf.Clamp(index, 0, slots.Length - 1)];
        }

        private void BuildSlots()
        {
            slots = new Vector3[capacity];
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            if (IsSeated)
            {
                // 座位旁（往桌外 0.55m）的可走位置；人走到這裡再滑進座位坐下。
                for (int i = 0; i < capacity; i++)
                {
                    Vector3 seat = seats[Mathf.Min(i, seats.Length - 1)];
                    Vector3 approach = transform.TransformPoint(seat + new Vector3(0, 0, Mathf.Sign(seat.z) * .55f));
                    slots[i] = NavMesh.SamplePosition(approach, out var near, 1.5f, filter) ? near.position : approach;
                }
                return;
            }
            for (int i = 0; i < capacity; i++)
            {
                Vector3 offset = Vector3.zero;
                if (capacity > 1 && slotRadius > 0)
                {
                    if (faceForward) offset = transform.right * ((i - (capacity - 1) * .5f) * slotRadius);
                    else
                    {
                        float angle = i * Mathf.PI * 2 / capacity;
                        offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * slotRadius;
                    }
                }
                Vector3 point = transform.position + offset;
                slots[i] = NavMesh.SamplePosition(point, out var hit, 1.5f, filter) ? hit.position : transform.position;
            }
        }

        private static readonly Color[] gizmoColors =
        {
            new Color(.9f,.25f,.2f), new Color(.95f,.6f,.15f), new Color(.85f,.75f,.2f), new Color(.6f,.45f,.3f),
            new Color(.3f,.6f,.95f), new Color(.4f,.85f,.4f), new Color(.6f,.5f,.9f), new Color(.2f,.2f,.2f)
        };

        private void OnDrawGizmos()
        {
            Gizmos.color = gizmoColors[(int)activity];
            Gizmos.DrawWireSphere(transform.position + Vector3.up * .1f, Mathf.Max(.4f, slotRadius));
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 2f);
            if (faceForward) Gizmos.DrawLine(transform.position + Vector3.up, transform.position + Vector3.up + transform.forward);
            if (deliverTo != null) Gizmos.DrawLine(transform.position + Vector3.up * 2f, deliverTo.transform.position + Vector3.up * 2f);
        }
    }
}
