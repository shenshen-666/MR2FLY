using UnityEngine;
using UnityEngine.AI;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 載具之間的硬性防穿模與僵持讓道。
    /// 車輛都是運動學移動（導航代理推位置），導航的 RVO 避讓把車當成圓形，長車身的前後端會互相穿過，
    /// 迎面或交叉時也可能互相頂住不動。這裡以水平的「車身矩形」（含保險桿與車體，履帶車不含砲管）檢查：
    ///   1. 下一步會讓兩台車身重疊（或重疊得更深）就不走這一步；正在分開的移動一律放行。
    ///   2. 被擋超過一段時間，由「讓道優先權」較低的一方（或撞上停放車的一方）往側邊找路讓開。
    /// </summary>
    public static class MR2FLYVehicleTraffic
    {
        /// <summary>車身之間至少保留的間隙（公尺）。</summary>
        public const float Gap = .6f;
        /// <summary>被擋住多久後開始讓道（秒）。</summary>
        public const float YieldAfter = 1.5f;

        private struct Box { public Vector3 c, f, r; public float l, w; }

        private static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

        private static Box BoxOf(MR2FLYMilitaryVehicle v, Vector3 position, Vector3 forward, float grow)
        {
            Vector3 f = Flat(forward);
            Vector3 c = position + f * v.BodyCenterZ; c.y = 0;
            return new Box { c = c, f = f, r = new Vector3(f.z, 0, -f.x), l = v.BodyHalfLength + grow, w = v.BodyHalfWidth + grow };
        }

        private static float Radius(Box a, Vector3 axis) => a.l * Mathf.Abs(Vector3.Dot(a.f, axis)) + a.w * Mathf.Abs(Vector3.Dot(a.r, axis));

        /// <summary>兩個矩形在分離軸上的最小重疊量（&gt;0 表示重疊；越大越深）。</summary>
        private static float Penetration(Box a, Box b)
        {
            float pen = float.MaxValue;
            Vector3 d = b.c - a.c;
            foreach (var axis in new[] { a.f, a.r, b.f, b.r })
                pen = Mathf.Min(pen, Radius(a, axis) + Radius(b, axis) - Mathf.Abs(Vector3.Dot(d, axis)));
            return pen;
        }

        /// <summary>self 移到 position（車頭朝 forward）會撞進其他載具：回傳擋路的車。正在分開的移動不算。</summary>
        public static bool Blocks(MR2FLYMilitaryVehicle self, Vector3 position, Vector3 forward, out MR2FLYMilitaryVehicle blocker)
        {
            blocker = null;
            if (self == null) return false;
            var next = BoxOf(self, position, forward, Gap);
            var now = BoxOf(self, self.transform.position, self.transform.forward, Gap);
            float worst = 0;
            foreach (var other in MR2FLYMilitaryVehicle.All)
            {
                if (other == null || other == self || other.IsDestroyed || !other.isActiveAndEnabled) continue;
                Vector3 d = other.transform.position - position; d.y = 0;
                float reach = self.BodyHalfLength + other.BodyHalfLength + Gap + 4f;
                if (d.sqrMagnitude > reach * reach) continue;
                var box = BoxOf(other, other.transform.position, other.transform.forward, 0);
                float after = Penetration(next, box);
                if (after <= 0) continue;
                if (after < Penetration(now, box) - 1e-3f) continue;   // 已經擠在一起但正在分開：放行，讓它們自己解開
                if (after > worst) { worst = after; blocker = other; }
            }
            return blocker != null;
        }

        /// <summary>
        /// 兩車僵持時由誰讓：撞上停著不動（優先權 0）的車一定是自己繞開；
        /// 否則優先權低的讓（加速逃離 &gt; 任務行駛 &gt; 巡邏 &gt; 停放），同級以物件編號決定，保證只有一方讓。
        /// </summary>
        public static bool ShouldYield(MR2FLYMilitaryVehicle self, MR2FLYMilitaryVehicle other)
        {
            if (other == null) return false;
            int a = self.TrafficPriority, b = other.TrafficPriority;
            if (b <= 0) return true;
            return a != b ? a < b : self.GetInstanceID() < other.GetInstanceID();
        }

        /// <summary>往側邊（左右 60°～130°，10～18m）找一個導航到得了、附近沒有其他車的讓道點。</summary>
        public static bool SideSpot(MR2FLYMilitaryVehicle self, NavMeshAgent agent, Vector3 forward, out Vector3 spot)
        {
            spot = default;
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return false;
            Vector3 f = Flat(forward);
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            var path = new NavMeshPath();
            foreach (float distance in new[] { 10f, 14f, 18f })
                foreach (float angle in new[] { 60f, -60f, 90f, -90f, 130f, -130f })
                {
                    Vector3 candidate = self.transform.position + Quaternion.Euler(0, angle, 0) * f * distance;
                    if (!NavMesh.SamplePosition(candidate, out var hit, 4f, filter)) continue;
                    if (Blocks(self, hit.position, Quaternion.Euler(0, angle, 0) * f, out _)) continue;
                    if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    spot = hit.position;
                    return true;
                }
            return false;
        }
    }
}
