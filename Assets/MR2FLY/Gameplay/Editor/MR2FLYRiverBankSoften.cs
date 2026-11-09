#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MR2FLY.Gameplay.Editor
{
    /// <summary>
    /// 河岸修成緩坡（使用者 2026-11-09 同意改主地形高度）：原本的河道是兩岸近垂直的壕溝，背光那一側在低角度太陽下幾乎全黑、
    /// 邊緣呈鋸齒。從目前水面與岸壁的交界往外，把高出的岸壁削成約 32 度的緩坡，岸頂以圓滑過渡接回原地面。
    /// 只降低、不填高；河床、水面不動；橋樑、踏石、營地設施等人造物周圍不削；地圖邊界 150m 內（已由峽谷修整處理）不動。
    /// 每次執行都先由備份還原，重跑結果相同；岸上的自製自然素材跟著地面下移，樹木貼回地面。
    /// </summary>
    public static partial class MR2FLYOuterLandscapeSetup
    {
        const float BankSlope = .62f;          // 約 32 度
        const float BankCrestSoftness = 3f;    // 岸頂圓滑程度（m）
        const string BankBackup = ".scratch/boundary/TerrainData-before-banks.asset";

        [MenuItem("MR2FLY/Environment/Soften River Banks (河岸修成緩坡)")]
        public static void SoftenRiverBanksMenu() => Debug.Log(SoftenRiverBanks());

        struct BankSection { public Vector2 c, side; public float water, half, edgeL, edgeR; }

        public static string SoftenRiverBanks()
        {
            var report = new StringBuilder();
            var t = GameObject.Find("Terrain_Main")?.GetComponent<Terrain>() ?? Terrain.activeTerrain;
            var d = t.terrainData; var o = t.transform.position; float size = d.size.x, sy = d.size.y;
            int res = d.heightmapResolution; float cell = size / (res - 1);
            string assetPath = AssetDatabase.GetAssetPath(d);
            var current = d.GetHeights(0, 0, res, res);
            // 還原修整前高度（第一次執行時建立備份）
            if (!File.Exists(BankBackup)) { Directory.CreateDirectory(Path.GetDirectoryName(BankBackup)); File.Copy(assetPath, BankBackup); }
            float[,] original = current;
            {
                const string tmp = "Assets/MR2FLY/Environment/OuterLandscape/__BankBackupTmp.asset";
                File.Copy(BankBackup, tmp, true); AssetDatabase.ImportAsset(tmp);
                var backup = AssetDatabase.LoadAssetAtPath<TerrainData>(tmp);
                if (backup != null && backup.heightmapResolution == res) original = backup.GetHeights(0, 0, res, res);
                AssetDatabase.DeleteAsset(tmp);
            }
            float Sample(float[,] h, float x, float z)
            {
                float fx = Mathf.Clamp((x - o.x) / cell, 0, res - 1.001f), fz = Mathf.Clamp((z - o.z) / cell, 0, res - 1.001f);
                int ix = (int)fx, iz = (int)fz; float ax = fx - ix, az = fz - iz;
                float a = Mathf.Lerp(h[iz, ix], h[iz, ix + 1], ax), b = Mathf.Lerp(h[iz + 1, ix], h[iz + 1, ix + 1], ax);
                return Mathf.Lerp(a, b, az) * sy + o.y;
            }

            // 河面斷面（沿河順序），水面用目前（已抬高）的河面
            var surf = GameObject.Find("River")?.transform.Find("River Surface");
            if (surf == null) return "找不到 River Surface。";
            var mesh = surf.GetComponent<MeshFilter>().sharedMesh; var v = mesh.vertices; var uv = mesh.uv;
            var raw = Enumerable.Range(0, v.Length).GroupBy(i => Mathf.Round(uv[i].y * 1000f)).Select(g =>
            {
                var pts = g.Select(i => surf.TransformPoint(v[i])).ToList();
                var c = new Vector2(pts.Average(p => p.x), pts.Average(p => p.z));
                return (c, water: pts.Average(p => p.y), half: pts.Max(p => Vector2.Distance(new Vector2(p.x, p.z), c)), along: uv[g.First()].y);
            }).OrderBy(s => s.along).ToList();
            int n = raw.Count;
            var secs = new BankSection[n];
            for (int k = 0; k < n; k++)
            {
                var dir = (raw[Mathf.Min(n - 1, k + 2)].c - raw[Mathf.Max(0, k - 2)].c).normalized;
                var side = new Vector2(dir.y, -dir.x);
                float Edge(float sgn)
                {
                    for (float dd = 0; dd <= raw[k].half + 15f; dd += .25f)
                    {
                        var p = raw[k].c + side * sgn * dd;
                        if (Sample(original, p.x, p.y) >= raw[k].water) return dd;
                    }
                    return raw[k].half;
                }
                secs[k] = new BankSection { c = raw[k].c, side = side, water = raw[k].water, half = raw[k].half, edgeL = Edge(-1), edgeR = Edge(1) };
            }
            // 斷面空間索引（8m 格）
            var grid = new Dictionary<Vector2Int, List<int>>();
            Vector2Int Cell(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x / 8f), Mathf.FloorToInt(p.y / 8f));
            for (int k = 0; k < n; k++) { var key = Cell(secs[k].c); if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>(); l.Add(k); }
            var nearCells = new HashSet<Vector2Int>();
            foreach (var key in grid.Keys) for (int dx = -7; dx <= 7; dx++) for (int dz = -7; dz <= 7; dz++) nearCells.Add(key + new Vector2Int(dx, dz));

            // 要保護的人造物（橋、踏石、營地設施、車輛等）：周圍不削
            var protect = new List<(Vector2 c, float r)>();
            var movable = new List<Transform>();
            var outer = GameObject.Find(ObjectName)?.transform;
            var river = GameObject.Find("River")?.transform;
            bool NearRiver(Vector2 p, float range)
            {
                var c0 = Cell(p);
                for (int dx = -6; dx <= 6; dx++) for (int dz = -6; dz <= 6; dz++)
                        if (grid.TryGetValue(c0 + new Vector2Int(dx, dz), out var l) && l.Any(k => Vector2.Distance(secs[k].c, p) < range)) return true;
                return false;
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
                if (outer != null && r.transform.IsChildOf(outer)) continue;
                if (river != null && (r.transform == river.Find("River Surface") || r.transform == river.Find("River Wet Banks"))) continue;
                var b = r.bounds; var c2 = new Vector2(b.center.x, b.center.z);
                if (b.size.x > 80 || b.size.z > 80 || !NearRiver(c2, 60f)) continue;
                string src = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(r.gameObject) ?? "";
                if (src.Contains("/NaturalProps/"))
                {
                    var root = PrefabUtility.GetNearestPrefabInstanceRoot(r.gameObject).transform;
                    if (!movable.Contains(root)) movable.Add(root);
                    continue;
                }
                float ground = Sample(current, b.center.x, b.center.z);
                if (b.min.y > ground + 2.5f) continue;   // 懸空的（燈、旗、鳥）不影響
                protect.Add((c2, Mathf.Max(b.extents.x, b.extents.z) + 3f));
            }
            var pgrid = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < protect.Count; i++)
            {
                var p = protect[i]; int rr = Mathf.CeilToInt((p.r + 6f) / 8f); var c0 = Cell(p.c);
                for (int dx = -rr; dx <= rr; dx++) for (int dz = -rr; dz <= rr; dz++) { var key = c0 + new Vector2Int(dx, dz); if (!pgrid.TryGetValue(key, out var l)) pgrid[key] = l = new List<int>(); l.Add(i); }
            }

            var heights = (float[,])original.Clone();
            int changed = 0; float maxCut = 0;
            for (int iz = 0; iz < res; iz++)
            {
                float z = o.z + iz * cell;
                for (int ix = 0; ix < res; ix++)
                {
                    float x = o.x + ix * cell; var p = new Vector2(x, z);
                    float edgeDist = Mathf.Min(x - o.x, o.x + size - x, z - o.z, o.z + size - z);
                    if (edgeDist < 150f) continue;
                    var c0 = Cell(p);
                    if (!nearCells.Contains(c0)) continue;
                    // 最近斷面
                    int best = -1; float bd = 52f;
                    for (int dx = -6; dx <= 6; dx++) for (int dz = -6; dz <= 6; dz++)
                            if (grid.TryGetValue(c0 + new Vector2Int(dx, dz), out var l)) foreach (int k in l) { float dd = Vector2.Distance(secs[k].c, p); if (dd < bd) { bd = dd; best = k; } }
                    if (best < 0) continue;
                    // 在相鄰兩段中投影，內插水面、岸壁位置與橫向軸
                    int a = best, b2 = best;
                    float tt = 0;
                    {
                        int prev = Mathf.Max(0, best - 1), next = Mathf.Min(n - 1, best + 1);
                        float Proj(int i0, int i1) { var seg = secs[i1].c - secs[i0].c; return seg.sqrMagnitude < 1e-4f ? 0 : Mathf.Clamp01(Vector2.Dot(p - secs[i0].c, seg) / seg.sqrMagnitude); }
                        float t1 = Proj(best, next), t0 = Proj(prev, best);
                        float d1 = Vector2.Distance(p, Vector2.Lerp(secs[best].c, secs[next].c, t1)), d0 = Vector2.Distance(p, Vector2.Lerp(secs[prev].c, secs[best].c, t0));
                        if (d1 <= d0) { a = best; b2 = next; tt = t1; } else { a = prev; b2 = best; tt = t0; }
                    }
                    var A = secs[a]; var B = secs[b2];
                    var center = Vector2.Lerp(A.c, B.c, tt); var side = Vector2.Lerp(A.side, B.side, tt).normalized;
                    float water = Mathf.Lerp(A.water, B.water, tt);
                    float lat = Vector2.Dot(p - center, side), dist = Mathf.Abs(lat);
                    float edge = lat < 0 ? Mathf.Lerp(A.edgeL, B.edgeL, tt) : Mathf.Lerp(A.edgeR, B.edgeR, tt);
                    if (dist < edge - .5f || dist > 48f) continue;
                    float h = original[iz, ix] * sy + o.y;
                    float target = water + BankSlope * (dist - (edge - .5f));
                    if (target >= h + BankCrestSoftness) continue;
                    // 保護區：人造物周圍 3m＋6m 漸變
                    float w = 1f;
                    if (pgrid.TryGetValue(c0, out var pl)) foreach (int i in pl) w = Mathf.Min(w, Mathf.SmoothStep(0, 1, (Vector2.Distance(p, protect[i].c) - protect[i].r) / 6f));
                    w *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(150f, 200f, edgeDist));
                    if (w <= 0) continue;
                    float cut = SmoothMin(h, target, BankCrestSoftness);
                    // 只處理河邊的壕溝壁：離水邊越遠允許削的深度越小（14m 內不限，之後到 40m 漸減為 0），河邊緊鄰山坡時不會把整片山削掉、也不會在外緣留下斷層
                    float allowed = Mathf.Lerp(30f, 0f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(14f, 40f, dist - edge)));
                    cut = Mathf.Max(cut, h - allowed);
                    float nh = Mathf.Min(h, Mathf.Lerp(h, cut, w));
                    if (h - nh > .01f) { changed++; maxCut = Mathf.Max(maxCut, h - nh); heights[iz, ix] = (nh - o.y) / sy; }
                }
            }
            d.SetHeights(0, 0, heights);
            // 岸上的自製自然素材隨地面下移（以這次執行前的地面為準，重跑不會重複下移）
            int moved = 0;
            foreach (var m in movable)
            {
                var pos = m.position;
                float before = Sample(current, pos.x, pos.z), after = Sample(heights, pos.x, pos.z);
                if (Mathf.Abs(after - before) < .03f) continue;
                Undo.RecordObject(m, "soften banks"); m.position = pos + Vector3.up * (after - before); moved++;
            }
            d.SetTreeInstances(d.treeInstances, true);
            EditorUtility.SetDirty(d); AssetDatabase.SaveAssetIfDirty(d);
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            report.AppendLine($"河岸緩坡：{n} 個河面斷面；削低 {changed} 個高度點，最多 {maxCut:F1}m；約 {Mathf.Atan(BankSlope) * Mathf.Rad2Deg:F0} 度；保護人造物 {protect.Count} 處；自然素材下移 {moved} 個；備份 {BankBackup}");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/FlightBoundary-2026-11-08/river-banks.txt", report.ToString());
            return report.ToString();
        }
    }
}
#endif
