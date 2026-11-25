using System.Collections.Generic;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 地形樹木的查詢工具：視線是否被樹冠擋住、附近的樹。
    /// 地形樹不一定有碰撞體，物理射線會直接穿過森林，所以另外用樹的位置判斷遮蔽。
    /// 以 5 公尺網格分桶，查詢只看線段經過的格子。
    /// </summary>
    public static class MR2FLYTreeCover
    {
        private const float Cell = 5f;
        /// <summary>樹冠半徑（公尺）：視線離樹幹這麼近就算被枝葉擋住。</summary>
        public const float CanopyRadius = 2.2f;
        /// <summary>樹冠高度（公尺）：視線在地面上方這個高度以下穿過樹的位置才會被擋。</summary>
        public const float CanopyHeight = 11f;

        private static Dictionary<Vector2Int, List<Vector3>> grid;
        private static List<Vector3> all;
        private static Terrain cachedTerrain;

        public static IReadOnlyList<Vector3> Trees { get { Build(); return all; } }

        private static void Build()
        {
            var terrain = Terrain.activeTerrain;
            if (grid != null && cachedTerrain == terrain) return;
            cachedTerrain = terrain;
            grid = new Dictionary<Vector2Int, List<Vector3>>();
            all = new List<Vector3>();
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                var data = t.terrainData;
                if (data == null) continue;
                foreach (var tree in data.treeInstances)
                {
                    Vector3 p = Vector3.Scale(tree.position, data.size) + t.transform.position;
                    all.Add(p);
                    var key = Key(p);
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Vector3>();
                    list.Add(p);
                }
            }
        }

        private static Vector2Int Key(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));

        /// <summary>from→to 的視線在樹冠高度以下經過任何一棵樹的樹冠。</summary>
        public static bool Blocks(Vector3 from, Vector3 to)
        {
            Build();
            if (grid.Count == 0) return false;
            Vector3 d = to - from;
            float length = new Vector2(d.x, d.z).magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2f));
            for (int i = 1; i < steps; i++)
            {
                Vector3 p = from + d * (i / (float)steps);
                var key = Key(p);
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (!grid.TryGetValue(new Vector2Int(key.x + x, key.y + z), out var list)) continue;
                        foreach (var tree in list)
                        {
                            if (p.y > tree.y + CanopyHeight || p.y < tree.y) continue;
                            if (new Vector2(p.x - tree.x, p.z - tree.z).sqrMagnitude < CanopyRadius * CanopyRadius) return true;
                        }
                    }
            }
            return false;
        }

        /// <summary>點附近 radius 內的樹木數量。</summary>
        public static int Count(Vector3 p, float radius)
        {
            Build();
            int n = 0, r = Mathf.CeilToInt(radius / Cell);
            var key = Key(p);
            for (int x = -r; x <= r; x++)
                for (int z = -r; z <= r; z++)
                    if (grid.TryGetValue(new Vector2Int(key.x + x, key.y + z), out var list))
                        foreach (var tree in list)
                            if (new Vector2(p.x - tree.x, p.z - tree.z).sqrMagnitude < radius * radius) n++;
            return n;
        }
    }
}
