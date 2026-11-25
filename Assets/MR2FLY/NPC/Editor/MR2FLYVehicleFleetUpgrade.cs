#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 把場景所有載具升級成「NPC 可以上車開走、可以被炸毀」的車輛：
    /// 8 台調度坦克：每組車隊的領車保留巡邏（開場由一名隱藏駕駛開），護衛車停進營區成為空車；
    /// 營區車場 9 台停放坦克加上車輛元件；每個營區另外停放一台新的軍用車。全部坦克裝上主砲。
    /// </summary>
    public static class MR2FLYVehicleFleetUpgrade
    {
        const string WreckFire = "Assets/JMO Assets/WarFX/_Effects/Fire/Black Smoke/WFX_GazFireBig (Black Smoke).prefab";

        public static void Apply(int vehicleType, MR2FLYMilitaryVehicle[] parkedPrefabs)
        {
            var fire = AssetDatabase.LoadAssetAtPath<GameObject>(WreckFire);
            var patrols = Object.FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(p => p.transform.parent != null ? p.transform.parent.name : "").ThenBy(p => p.transform.GetSiblingIndex()).ToArray();
            if (patrols.Length != 8) throw new InvalidOperationException("預期 8 台調度坦克，實際 " + patrols.Length);
            Physics.SyncTransforms();
            var pool = GameObject.Find("Motor Pools - 9 Parked Types");
            var yards = MotorPools(pool);
            for (int i = 0; i < patrols.Length; i++)
            {
                var patrol = patrols[i];
                bool lead = patrol.name.Contains("Lead");
                var vehicle = Tank(patrol.gameObject, patrol, fire);
                var agent = patrol.GetComponent<NavMeshAgent>();
                var obstacle = Obstacle(patrol.gameObject);
                patrol.enabled = lead;
                agent.enabled = lead;
                agent.avoidancePriority = 60;      // 巡邏坦克避讓任務車輛
                obstacle.enabled = !lead;
                if (!lead)
                {
                    // 護衛車停進最近營區的車場（停在路上會擋住車隊）
                    Vector3 yard = yards.OrderBy(c => Flat(c - patrol.transform.position)).First();
                    Vector3 spot = Parking(yard, vehicle.gameObject);
                    patrol.transform.SetPositionAndRotation(spot, Quaternion.Euler(0, UnityEngine.Random.Range(0, 360f), 0));
                    patrol.name = patrol.name.Replace("Escort", "Parked");
                    Physics.SyncTransforms();
                }
            }

            // 營區車場的停放坦克：原本以導航修飾器把地面挖空（開走後會留下走不進去的空地），
            // 改成烘焙時忽略、執行時用 NavMeshObstacle 動態挖洞（開走就恢復）
            if (pool != null)
                foreach (Transform child in pool.transform)
                {
                    var modifier = child.GetComponent<NavMeshModifier>();
                    if (modifier != null) { modifier.overrideArea = false; modifier.ignoreFromBuild = true; }
                    Obstacle(child.gameObject).enabled = true;
                    var agent = child.TryGetComponent<NavMeshAgent>(out var existingAgent) ? existingAgent : child.gameObject.AddComponent<NavMeshAgent>();
                    agent.agentTypeID = vehicleType; agent.radius = MR2FLYMilitaryFleetSetup.VehicleRadius; agent.height = 7; agent.baseOffset = 0;
                    agent.speed = 22 / 3.6f; agent.acceleration = 1.8f; agent.stoppingDistance = 1.5f; agent.avoidancePriority = 30;
                    agent.enabled = false;
                    Tank(child.gameObject, null, fire);
                }

            // 每個營區車場旁停 trucksPerCamp 台軍車（空車，遇襲小隊可以搶來開）
            var root = GameObject.Find("Parked Military Vehicles") ?? new GameObject("Parked Military Vehicles");
            foreach (Transform old in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(old.gameObject);
            Physics.SyncTransforms();
            for (int camp = 0; camp < yards.Length; camp++)
                for (int k = 0; k < trucksPerCamp; k++)
                {
                    var prefab = parkedPrefabs[k % parkedPrefabs.Length];
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, root.transform);
                    go.transform.rotation = Quaternion.Euler(0, 40 + camp * 75 + k * 12, 0);
                    Vector3 spot = Parking(yards[camp], go);
                    go.transform.position = spot;
                    go.name = $"Camp {camp} Parked {k + 1} - {prefab.DisplayName}";
                    go.GetComponent<NavMeshAgent>().enabled = false;
                    go.GetComponent<NavMeshAgent>().avoidancePriority = 60;
                    Obstacle(go).enabled = true;
                    Physics.SyncTransforms();
                }

            // 停車位置變了、車場坦克改用動態挖洞：重新烘焙場景的導航網格
            // 車輛導航另外把每棵樹當障礙物（地形樹沒有可烘焙的碰撞體，坦克會直接穿過樹）；人的導航不受影響
            int removed = ClearTreesOnRoads();
            GameObject treeBlockers = null;
            foreach (var surface in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None).OrderBy(x => x.agentTypeID == vehicleType ? 1 : 0))
            {
                if (surface.agentTypeID == vehicleType && treeBlockers == null) treeBlockers = TreeBlockers();
                string path = surface.navMeshData != null ? AssetDatabase.GetAssetPath(surface.navMeshData) : null;
                surface.BuildNavMesh();
                if (!string.IsNullOrEmpty(path)) MR2FLYBattlefieldVehicleSetup.SaveNavMesh(surface, path);
                Debug.Log($"[MR2FLY] 重新烘焙導航：{surface.name} → {path}");
            }
            if (treeBlockers != null) Object.DestroyImmediate(treeBlockers);
            Debug.Log($"[MR2FLY] 移除道路 11m 內的樹 {removed} 棵；車輛導航已避開樹木。");
        }

        /// <summary>戰場地形上離道路中心線 11m 內的樹移除：路中間與路肩的樹會被 12m 長的坦克車身擦過。</summary>
        static int ClearTreesOnRoads()
        {
            var terrain = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Terrain_Main");
            if (terrain == null) return 0;
            var data = terrain.terrainData;
            var kept = new System.Collections.Generic.List<TreeInstance>();
            int removed = 0;
            foreach (var tree in data.treeInstances)
            {
                Vector3 p = Vector3.Scale(tree.position, data.size) + terrain.transform.position;
                if (MR2FLYMilitaryEnvironmentSetup.RoadDistance(p) < 11f) { removed++; continue; }
                kept.Add(tree);
            }
            if (removed > 0) { data.treeInstances = kept.ToArray(); EditorUtility.SetDirty(data); AssetDatabase.SaveAssets(); }
            return removed;
        }

        /// <summary>烘焙車輛導航用的暫時樹幹障礙（每棵樹一個方柱，烘焙後刪除）。</summary>
        static GameObject TreeBlockers()
        {
            var root = new GameObject("Temporary Tree Blockers");
            foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                var data = terrain.terrainData;
                foreach (var tree in data.treeInstances)
                {
                    Vector3 p = Vector3.Scale(tree.position, data.size) + terrain.transform.position;
                    var box = new GameObject("Tree").AddComponent<BoxCollider>();
                    box.transform.SetParent(root.transform, false);
                    box.transform.position = p + Vector3.up * 3f;
                    // 2.2m 見方：導航再加上大車半徑，車身中心離樹約 4.7m（再大會把林間窄路整條堵死）
                    float trunk = 2.2f;
                    box.size = new Vector3(trunk, 6f, trunk);
                }
            }
            Physics.SyncTransforms();
            Debug.Log($"[MR2FLY] 暫時樹木障礙 {root.transform.childCount} 個");
            return root;
        }

        /// <summary>每個營區停一台的數量（輕型戰術車、運兵卡車、貨卡輪流）。</summary>
        const int trucksPerCamp = 3;

        /// <summary>各營區車場中心（以車場停放坦克的平均位置；沒有車場時用營區中心）。</summary>
        static Vector3[] MotorPools(GameObject pool)
        {
            var camps = MR2FLYCampExpansionSetup.Camps;
            var result = new Vector3[camps.Length];
            for (int c = 0; c < camps.Length; c++)
            {
                var tanks = pool == null ? new Transform[0] : pool.transform.Cast<Transform>().Where(t => t.name.StartsWith($"Camp {c} ")).ToArray();
                result[c] = tanks.Length > 0 ? tanks.Aggregate(Vector3.zero, (sum, t) => sum + t.position) / tanks.Length : camps[c];
            }
            return result;
        }

        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }

        /// <summary>坦克：加上車輛元件（履帶、封閉車廂、座位與下車點）與主砲。</summary>
        static MR2FLYMilitaryVehicle Tank(GameObject go, MR2FLYVehiclePatrol patrol, GameObject fire)
        {
            var vehicle = go.TryGetComponent<MR2FLYMilitaryVehicle>(out var existing) ? existing : go.AddComponent<MR2FLYMilitaryVehicle>();
            if (go.GetComponent<MR2FLYTankCannon>() == null) go.AddComponent<MR2FLYTankCannon>();
            var box = go.GetComponent<BoxCollider>();
            var bounds = MR2FLYMilitaryFleetSetup.BoundsOf(go);
            foreach (var name in new[] { "Seats", "Exits" }) { var old = go.transform.Find(name); if (old != null) Object.DestroyImmediate(old.gameObject); }
            var seatRoot = new GameObject("Seats").transform; seatRoot.SetParent(go.transform, false);
            var exitRoot = new GameObject("Exits").transform; exitRoot.SetParent(go.transform, false);
            Vector3 center = go.transform.InverseTransformPoint(bounds.center);
            var seats = new[] { "Seat_Driver", "Seat_Commander", "Seat_Loader" }.Select((n, i) =>
            {
                var t = new GameObject(n).transform; t.SetParent(seatRoot, false);
                t.localPosition = new Vector3(center.x + (i - 1) * .5f, bounds.size.y * .45f, center.z + (1 - i) * .6f);
                return t;
            }).ToArray();
            float half = box != null ? box.size.x * .5f : bounds.extents.x;
            var exits = new[] { -1, 1 }.Select(side =>
            {
                var t = new GameObject(side < 0 ? "Exit_L" : "Exit_R").transform; t.SetParent(exitRoot, false);
                t.localPosition = new Vector3(center.x + side * (half + 1.2f), 0, center.z);
                return t;
            }).ToArray();

            var so = new SerializedObject(vehicle);
            so.FindProperty("displayName").stringValue = "坦克";
            so.FindProperty("tracked").boolValue = true;
            so.FindProperty("cruiseSpeedKph").floatValue = 22;
            so.FindProperty("sprintMultiplier").floatValue = 1.25f;
            so.FindProperty("turnSpeed").floatValue = 28;
            so.FindProperty("destroyRadius").floatValue = 3.5f;
            so.FindProperty("hideOccupants").boolValue = true;
            so.FindProperty("hitChance").floatValue = .2f;
            so.FindProperty("fireRange").floatValue = 120;
            so.FindProperty("engineMaxDistance").floatValue = 50;
            // 感知以元件預設為準（舊場景序列化的是較遠的舊值）
            so.FindProperty("detectionRange").floatValue = 75;
            so.FindProperty("hearingRange").floatValue = 18;
            so.FindProperty("openTop").boolValue = false;
            Transform[] wheels;
            Renderer[] tracks;
            if (patrol != null)
            {
                var p = new SerializedObject(patrol);
                var w = p.FindProperty("wheels"); wheels = Enumerable.Range(0, w.arraySize).Select(i => w.GetArrayElementAtIndex(i).objectReferenceValue as Transform).Where(t => t != null).ToArray();
                var t = p.FindProperty("tracks"); tracks = Enumerable.Range(0, t.arraySize).Select(i => t.GetArrayElementAtIndex(i).objectReferenceValue as Renderer).Where(r => r != null).ToArray();
            }
            else
            {
                wheels = go.GetComponentsInChildren<MeshFilter>().Select(m => m.transform).Where(t => t.name.Contains("_Wheel") || t.name.Contains("_Roller") || t.name.Contains("_Sprocket") || t.name.Contains("_Idler")).ToArray();
                tracks = go.GetComponentsInChildren<Renderer>().Where(r => r.name.Contains("_Track_")).ToArray();
            }
            SetArray(so.FindProperty("wheels"), wheels);
            SetArray(so.FindProperty("tracks"), tracks);
            SetArray(so.FindProperty("seats"), seats);
            SetArray(so.FindProperty("exits"), exits);
            so.FindProperty("wreckFire").objectReferenceValue = fire;
            so.ApplyModifiedPropertiesWithoutUndo();
            return vehicle;
        }

        static NavMeshObstacle Obstacle(GameObject go)
        {
            var obstacle = go.TryGetComponent<NavMeshObstacle>(out var existing) ? existing : go.AddComponent<NavMeshObstacle>();
            var box = go.GetComponent<BoxCollider>();
            obstacle.shape = NavMeshObstacleShape.Box;
            if (box != null) { obstacle.center = box.center; obstacle.size = box.size; }
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;
            return obstacle;
        }

        /// <summary>
        /// 車場附近平坦、離道路 14m 以上（停放車挖開的導航含大車半徑，太近會擋住車道）、沒有其他物體的停車位。
        /// 高度用往下打到戰場地形碰撞體取得：場景有多塊地形，不能用 Terrain.activeTerrain。
        /// </summary>
        static Vector3 Parking(Vector3 center, GameObject self)
        {
            float half = MR2FLYMilitaryFleetSetup.BoundsOf(self).extents.magnitude * .75f + 1.5f;
            int steep = 0, road = 0, blocked = 0, noGround = 0;
            for (int ring = 1; ring < 17; ring++)
                for (int a = 0; a < 16; a++)
                {
                    Vector3 p = center + new Vector3(Mathf.Cos(a * Mathf.PI / 8), 0, Mathf.Sin(a * Mathf.PI / 8)) * ring * 5;
                    if (!Ground(p, out var hit)) { noGround++; continue; }
                    p.y = hit.point.y;
                    if (Vector3.Angle(hit.normal, Vector3.up) > 12) { steep++; continue; }
                    float roadDistance = MR2FLYMilitaryEnvironmentSetup.RoadDistance(p);
                    if (roadDistance < 14) { road++; continue; }
                    var hits = Physics.OverlapBox(p + Vector3.up * 3, new Vector3(half, 2.8f, half), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    if (hits.Any(c => !(c is TerrainCollider) && !c.transform.IsChildOf(self.transform) && c.GetComponentInParent<MR2FLYNpcDutyAgent>() == null)) { blocked++; continue; }
                    return p;
                }
            throw new InvalidOperationException($"營地附近找不到停車位：{center}（太陡 {steep}、離路太近 {road}、有障礙 {blocked}、沒有地面 {noGround}）");
        }

        /// <summary>從高空往下打，取最高的地形碰撞點。</summary>
        static bool Ground(Vector3 p, out RaycastHit ground)
        {
            ground = default;
            bool found = false;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 1500f, p.z), Vector3.down, 3000f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider is TerrainCollider && (!found || hit.point.y > ground.point.y)) { ground = hit; found = true; }
            return found;
        }

        static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
#endif
