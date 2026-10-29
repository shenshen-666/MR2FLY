using UnityEngine;

namespace MR2FLY.NPC
{
    public sealed class MR2FLYVehicleWaypoint : MonoBehaviour
    {
        [Tooltip("通往此路點的路段限速，單位為公里／小時；營地內與橋面使用較低速度。")]
        [Min(1f)] public float speedLimitKph = 22f;
        [Tooltip("抵達此處後停留幾秒進行營地交接；一般道路節點填 0，車輛會連續行駛。")]
        [Min(0f)] public float dwellSeconds;
        [Tooltip("通往此路點需要預約的單線橋；留空表示一般道路。車輛會在進橋前依序等待。")]
        public MR2FLYBridgeTraffic bridge;
    }
}
