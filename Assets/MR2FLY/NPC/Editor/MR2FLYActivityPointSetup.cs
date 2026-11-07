#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 以營地共用活動點取代每個 NPC 各自的職務點：
    /// 清除舊的「xxx Duty N」點、在真實營地道具旁建立活動點、指定 NPC 營地、
    /// 補齊搬運用箱子、開啟腳部 IK 並把動畫根高度烘焙進姿勢（修正浮空）。
    /// </summary>
    public static class MR2FLYActivityPointSetup
    {
        public const string Root = "MR2FLY Activity Points";
        const string Scratch = ".scratch/npc-utility-ai";
        const string Report = "Logs/NPC-UtilityAI-Setup.txt";
        static readonly string[] CampNames = { "補給營地", "北部哨站", "東部觀測區", "南入口" };
        static readonly string[] Controllers = { "Assets/MR2FLY/NPC/Generated/CampNpc.controller", "Assets/MR2FLY/NPC/Generated/ArmedSoldier/ArmedSoldier.controller" };
        static readonly Regex OldPoint = new Regex(@"(^| )Duty \d+$|^(Guard|Patrol|Logistics|Rest) Duty Points$|^Camp \d+ Conversation Position \d+$");

        struct Plan
        {
            public NpcActivity activity; public string[] keys; public int count, capacity; public float radius; public Vector2 dwell;
            public Plan(NpcActivity a, int n, int cap, float r, Vector2 d, params string[] k) { activity = a; count = n; capacity = cap; radius = r; dwell = d; keys = k; }
        }

        static readonly Plan[] Plans =
        {
            new Plan(NpcActivity.Guard, 3, 1, 0f, new Vector2(25, 45), "Watchtower", "Observation Tower", "Watchpost", "Sandbag", "Gate"),
            new Plan(NpcActivity.Work, 3, 2, 1.4f, new Vector2(12, 22), "Workbench", "Motor Pool", "Fuel", "Map Table", "Command", "Equipment", "Firewood", "Water"),
            new Plan(NpcActivity.Chat, 2, 3, 1.1f, new Vector2(14, 26), "Campfire", "Mess", "Fire", "Shelter", "Bedroll", "Tent"),
            new Plan(NpcActivity.Rest, 2, 2, 1.3f, new Vector2(15, 30), "Bedroll", "Living", "Tent", "Shelter"),
        };

        [MenuItem("MR2FLY/NPC/Apply Activity Points (Utility AI)")]
        public static void Apply()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != MR2FLYBattlefieldSetup.ScenePath)
                throw new InvalidOperationException("請先在 Edit Mode 開啟 BattlefieldMission。");
            Directory.CreateDirectory(Scratch);
            // 只保留第一次套用前的原始場景，重複套用不覆蓋。
            if (!File.Exists(Scratch + "/BattlefieldMission_pre_apply.unity"))
                EditorSceneManager.SaveScene(scene, Scratch + "/BattlefieldMission_pre_apply.unity", true);
            var report = new StringBuilder(DateTime.Now + " NPC 活動點與 Utility AI 套用\n");
            roads = null;

            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(a => CampOf(a.NpcId) >= 0).ToArray();
            if (actors.Length == 0) throw new InvalidOperationException("場景沒有營地 NPC。");

            // 1. NPC 改用營地活動點，不再引用私人職務點。
            foreach (var actor in actors)
            {
                var config = new SerializedObject(actor);
                config.FindProperty("camp").intValue = CampOf(actor.NpcId);
                config.FindProperty("dutyPoints").arraySize = 0;
                config.ApplyModifiedPropertiesWithoutUndo();
            }
            int boxes = GiveCrates(actors);
            report.AppendLine($"NPC {actors.Length} 人改用營地活動點；補上搬運箱 {boxes} 個。");

            // 2. 清除不再被引用的舊職務點。
            int removed = RemoveOldPoints(report);
            report.AppendLine($"清除舊職務點 {removed} 個。");

            // 3. 建立活動點。
            var old = GameObject.Find(Root);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(Root).transform;
            for (int camp = 0; camp < MR2FLYCampExpansionSetup.Camps.Length; camp++)
            {
                var members = actors.Where(a => CampOf(a.NpcId) == camp).ToArray();
                if (members.Length == 0) continue;
                var group = new GameObject($"Camp {camp} - {CampNames[camp]}").transform;
                group.SetParent(root, false);
                BuildCamp(camp, group, members, report);
            }

            // 4. 動畫：根高度烘焙進姿勢（跪姿、倒地不再懸空）並開啟腳部 IK。
            CreateExtraAnimations(report);
            FixAnimations(report);
            SyncCombatDefaults(report);

            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllText(Report, report.ToString());
            Debug.Log("[MR2FLY] 活動點套用完成：\n" + report);
        }

        public static int CampOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            if (id.StartsWith("camp-npc-")) return 0;
            var station = Regex.Match(id, @"^station-(\d+)-npc-");
            if (station.Success) return int.Parse(station.Groups[1].Value) + 1;
            var military = Regex.Match(id, @"^military-camp-(\d+)-");
            if (military.Success) return int.Parse(military.Groups[1].Value);
            return -1;
        }

        // ───────────────────────── 活動點配置 ─────────────────────────

        static void BuildCamp(int camp, Transform group, MR2FLYNpcDutyAgent[] members, StringBuilder report)
        {
            Vector3 anchor = members[0].transform.position;
            Vector3 center = MR2FLYCampExpansionSetup.Camps[camp];
            if (NavMesh.SamplePosition(new Vector3(center.x, Height(center), center.z), out var centerHit, 15f, Filter)) center = centerHit.position;
            else center = anchor;
            var placed = new List<MR2FLYActivitySpot>();
            var used = new HashSet<Transform>();
            var counts = new Dictionary<NpcActivity, int>();
            PlaceSetPieces(camp, center, anchor, group, placed, report);

            foreach (var plan in Plans)
            {
                var candidates = Props(center, plan.keys).Where(t => !used.Contains(t)).ToList();
                int made = 0;
                foreach (var prop in candidates)
                {
                    if (made >= plan.count) break;
                    var bounds = Bounds(prop);
                    if (placed.Any(s => s.Activity == plan.activity && Flat(s.transform.position - bounds.center) < 8f)) continue;
                    Vector3 inward = Flat(center - bounds.center) > .5f ? (center - bounds.center).normalized : Vector3.forward;
                    inward.y = 0; inward.Normalize();
                    float edge = Mathf.Max(bounds.extents.x, bounds.extents.z);
                    Vector3 desired = bounds.center + inward * (Mathf.Min(edge, 8f) + 1.3f);
                    if (!TryPlace(desired, 6f, anchor, placed, out var point)) continue;
                    var forward = plan.activity == NpcActivity.Guard ? -inward : (bounds.center - point);
                    Spot(group, plan, camp, point, forward, prop.name, placed);
                    used.Add(prop);
                    made++;
                }
                // 營地缺少相應道具時，在營地內補上通用點。
                for (int i = 0; made < plan.count && i < 24; i++)
                {
                    float angle = (i * 137.5f + (int)plan.activity * 40f) * Mathf.Deg2Rad;
                    float distance = plan.activity == NpcActivity.Guard ? 30f : 10f + i % 4 * 4f;
                    Vector3 desired = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;
                    if (placed.Any(s => s.Activity == plan.activity && Flat(s.transform.position - desired) < 8f)) continue;
                    if (!TryPlace(desired, 5f, anchor, placed, out var point)) continue;
                    var outward = point - center;
                    Spot(group, plan, camp, point, plan.activity == NpcActivity.Guard ? outward : -outward, "營地內", placed);
                    made++;
                }
                counts[plan.activity] = made;
            }

            // 巡邏：繞營地一圈。
            var patrol = new Plan(NpcActivity.Patrol, 6, 1, 0, new Vector2(2, 5));
            int legs = 0;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                Vector3 desired = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 38f;
                if (!TryPlace(desired, 12f, anchor, placed, out var point)) continue;
                Spot(group, patrol, camp, point, point - center, "營地外圍", placed);
                legs++;
            }
            counts[NpcActivity.Patrol] = legs;

            // 搬運：從物資堆把貨送到帳篷／工作區。
            var haul = new Plan(NpcActivity.Haul, 2, 2, 1.2f, new Vector2(2, 3));
            var drop = new Plan(NpcActivity.Work, 1, 2, 1.2f, new Vector2(8, 14));
            var sources = Props(center, "Supply Truck", "Supply", "Crate", "Ammunition", "Loading", "Rations", "Interior", "Motor Pool").ToList();
            var targets = Props(center, "Tent", "Shelter", "Workbench", "Motor Pool", "Command").ToList();
            int routes = 0;
            foreach (var source in sources)
            {
                if (routes >= 2) break;
                var bounds = Bounds(source);
                if (placed.Any(s => s.Activity == NpcActivity.Haul && Flat(s.transform.position - bounds.center) < 8f)) continue;
                Vector3 inward = (center - bounds.center); inward.y = 0;
                inward = inward.sqrMagnitude > .25f ? inward.normalized : Vector3.forward;
                if (!TryPlace(bounds.center + inward * (Mathf.Min(Mathf.Max(bounds.extents.x, bounds.extents.z), 8f) + 1.3f), 6f, anchor, placed, out var pickup)) continue;
                var target = targets.FirstOrDefault(t => Flat(Bounds(t).center - pickup) > 15f && Flat(Bounds(t).center - pickup) < 90f);
                Vector3 dropDesired = target != null ? Bounds(target).center + (center - Bounds(target).center).normalized * (Mathf.Min(Mathf.Max(Bounds(target).extents.x, Bounds(target).extents.z), 8f) + 1.3f)
                                                     : pickup + (center - pickup).normalized * 20f;
                if (!TryPlace(dropDesired, 8f, anchor, placed, out var dropPoint)) continue;
                var dropSpot = Spot(group, drop, camp, dropPoint, Bounds(target != null ? target : source).center - dropPoint, (target != null ? target.name : "營地內") + "（卸貨）", placed);
                var pickSpot = Spot(group, haul, camp, pickup, bounds.center - pickup, source.name + "（取貨）", placed);
                pickSpot.Configure(NpcActivity.Haul, camp, 2, 1.2f, new Vector2(2, 3), false, dropSpot);
                AddCrateStack(pickSpot.transform, 5, 45f, 0f);
                AddCrateStack(dropSpot.transform, 1, 0f, 60f);
                routes++;
            }
            // 沒有物資道具的營地：在營地內兩處之間建立通用搬運路線。
            for (int i = 0; routes == 0 && i < 12; i++)
            {
                float angle = i * 30f * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                if (!TryPlace(center + offset * 12f, 4f, anchor, placed, out var pickup)) continue;
                if (!TryPlace(center - offset * 12f, 4f, anchor, placed, out var dropPoint)) continue;
                var dropSpot = Spot(group, drop, camp, dropPoint, center - dropPoint, "營地內（卸貨）", placed);
                var pickSpot = Spot(group, haul, camp, pickup, center - pickup, "營地內（取貨）", placed);
                pickSpot.Configure(NpcActivity.Haul, camp, 2, 1.2f, new Vector2(2, 3), false, dropSpot);
                AddCrateStack(pickSpot.transform, 5, 45f, 0f);
                AddCrateStack(dropSpot.transform, 1, 0f, 60f);
                routes++;
            }
            counts[NpcActivity.Haul] = routes;

            // 訓練：營地旁找一塊至少 6m 淨空的平地。
            int train = 0;
            for (int ring = 0; ring < 6 && train == 0; ring++)
                for (int a = 0; a < 12 && train == 0; a++)
                {
                    float angle = a * 30f * Mathf.Deg2Rad;
                    Vector3 desired = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (18f + ring * 6f);
                    if (!TryPlace(desired, 2f, anchor, placed, out var point)) continue;
                    if (OnRoad(point, 6f, false)) continue;   // 訓練場不設在路上
                    if (Physics.OverlapSphere(point + Vector3.up * 1.2f, 6f, ~0, QueryTriggerInteraction.Ignore).Any(c => !(c is TerrainCollider) && c.GetComponentInParent<NavMeshAgent>() == null)) continue;
                    if (Mathf.Abs(Height(point + Vector3.right * 5) - Height(point - Vector3.right * 5)) > 1.2f) continue;
                    // 射擊線前方 16m 要淨空且不朝向營地（靶放在外側）。
                    Vector3 range = point - center; range.y = 0; range.Normalize();
                    if (Physics.SphereCast(point + Vector3.up * 1.3f, .8f, range, out _, 17f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Mathf.Abs(Height(point + range * 14f) - point.y) > 2f) continue;
                    var ground = Spot(group, new Plan(NpcActivity.Train, 1, 6, 1.6f, new Vector2(20, 35)), camp, point, point - center, "訓練場", placed);
                    ground.Configure(NpcActivity.Train, camp, 6, 1.6f, new Vector2(20, 35), true);
                    AddTargets(ground.transform);
                    train++;
                }
            counts[NpcActivity.Train] = train;

            // 武器架：放在指揮／彈藥／帳篷附近，架前留取槍位置；訓練與遇襲時人員會來這裡拿槍。
            int racks = 0;
            var rackModel = AssetDatabase.LoadAssetAtPath<GameObject>(MR2FLYNpcVarietySetup.Props + "/Models/WeaponRackFrame.fbx");
            var rifleModel = AssetDatabase.LoadAssetAtPath<GameObject>(MR2FLYNpcVarietySetup.Props + "/Models/Rifle.fbx");
            if (rackModel != null)
            {
                var anchors = Props(center, "Command", "Ammunition", "Tent", "Shelter", "Supply").Select(t => Bounds(t).center).ToList();
                anchors.Add(center + Vector3.forward * 8f);
                foreach (var anchor0 in anchors)
                {
                    if (racks > 0) break;
                    Vector3 toCenter = center - anchor0; toCenter.y = 0;
                    toCenter = toCenter.sqrMagnitude > .25f ? toCenter.normalized : Vector3.forward;
                    for (int k = 0; k < 6 && racks == 0; k++)
                    {
                        Vector3 desired = anchor0 + toCenter * (6f + k * 2f) + Vector3.Cross(Vector3.up, toCenter) * ((k % 2 == 0 ? 1 : -1) * k);
                        if (!TryPlace(desired, 3f, anchor, placed, out var rackPoint)) continue;
                        if (OnRoad(rackPoint, 1.5f, false)) continue;
                        var facing = Quaternion.LookRotation(toCenter);
                        if (Physics.OverlapBox(rackPoint + Vector3.up * .9f, new Vector3(1.0f, .8f, .6f), facing, ~0, QueryTriggerInteraction.Ignore)
                            .Any(c => !(c is TerrainCollider) && c.GetComponentInParent<MR2FLYNpcDutyAgent>() == null)) continue;
                        Vector3 access = rackPoint + toCenter * 1.4f;
                        if (!NavMesh.SamplePosition(access, out var accessHit, 1f, Filter)) continue;
                        var spotGo = Spot(group, new Plan(NpcActivity.Armory, 1, 3, 0f, new Vector2(2, 3)), camp, accessHit.position, -toCenter, "武器架", placed);
                        spotGo.Configure(NpcActivity.Armory, camp, 3, .7f, new Vector2(2, 3), true);
                        var rack = (GameObject)PrefabUtility.InstantiatePrefab(rackModel);
                        rack.name = "Weapon Rack";
                        rack.transform.SetParent(spotGo.transform, true);
                        rack.transform.SetPositionAndRotation(new Vector3(rackPoint.x, Height(rackPoint), rackPoint.z), facing);
                        var box = rack.AddComponent<BoxCollider>();
                        box.center = new Vector3(0, .62f, 0); box.size = new Vector3(1.75f, 1.24f, .8f);   // A 字槍架
                        var obstacle = rack.AddComponent<NavMeshObstacle>();
                        obstacle.shape = NavMeshObstacleShape.Box; obstacle.center = box.center; obstacle.size = box.size; obstacle.carving = true;
                        // 每個槍位放一把實體步槍：取槍時那一把會從架上消失。
                        var guns = rack.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("RackSlot_")).OrderBy(t => t.name)
                            .Select(slot =>
                            {
                                var gun = (GameObject)PrefabUtility.InstantiatePrefab(rifleModel);
                                gun.name = "Rack Rifle";
                                gun.transform.SetParent(slot, false);
                                return gun;
                            }).ToArray();
                        rack.AddComponent<MR2FLYWeaponRack>().Configure(guns);
                        racks++;
                    }
                }
            }
            counts[NpcActivity.Armory] = racks;

            report.AppendLine($"營地 {camp} {CampNames[camp]}：{members.Length} 人，活動點 {placed.Count} 個（容量 {placed.Sum(s => s.Capacity)}）— " +
                string.Join("、", counts.Select(c => c.Key + " " + c.Value)));
            if (counts[NpcActivity.Guard] == 0 || counts[NpcActivity.Chat] == 0 || counts[NpcActivity.Rest] == 0)
                report.AppendLine($"  警告：營地 {camp} 缺少部分活動種類。");
        }

        /// <summary>
        /// 在取貨／卸貨點前方 1m 放一堆實體木箱（金字塔堆：底 3、中 2、頂 1）。
        /// 取貨堆定時補貨（物資車送來），卸貨堆定時消耗（物資被拿去用）。
        /// </summary>
        static void AddCrateStack(Transform spot, int initial, float restockSeconds, float consumeSeconds)
        {
            var crate = AssetDatabase.LoadAssetAtPath<GameObject>(MR2FLYNpcVarietySetup.Props + "/Models/SupplyCrate.fbx");
            if (crate == null) return;
            var stack = new GameObject("Supply Crates").transform;
            stack.SetParent(spot, false);
            // 找一個不會壓到柱子、帳篷等物件的位置：前、左、右、後依序嘗試（同時比對碰撞與網格外框）。
            Vector3 p = spot.position + spot.forward * 1.0f;
            var nearby = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                .Where(r => Vector3.Distance(r.bounds.center, spot.position) < 12f && !(r is ParticleSystemRenderer) && r.GetComponentInParent<MR2FLYNpcDutyAgent>() == null
                            && r.GetComponentInParent<Terrain>() == null && !r.transform.IsChildOf(spot) && r.bounds.size.y > .2f).ToArray();
            foreach (var offset in new[] { spot.forward * 1.0f, spot.right * 1.3f, -spot.right * 1.3f, -spot.forward * 1.2f, spot.forward * 1.8f, spot.right * 2f, -spot.right * 2f })
            {
                Vector3 c = spot.position + offset; c.y = Height(c);
                var box = new Bounds(c + Vector3.up * .45f, new Vector3(1.7f, .9f, .6f));
                bool blocked = Physics.OverlapBox(box.center, box.extents, spot.rotation, ~0, QueryTriggerInteraction.Ignore)
                                   .Any(col => !(col is TerrainCollider) && col.GetComponentInParent<MR2FLYNpcDutyAgent>() == null)
                               || nearby.Any(r => r.bounds.Intersects(box));
                if (blocked) continue;
                p = c;
                break;
            }
            stack.SetPositionAndRotation(new Vector3(p.x, Height(p), p.z), spot.rotation);
            var slots = new List<GameObject>();
            (float x, int layer)[] layout = { (-.5f, 0), (0f, 0), (.5f, 0), (-.25f, 1), (.25f, 1), (0f, 2) };
            foreach (var (x, layer) in layout)
            {
                var box = (GameObject)PrefabUtility.InstantiatePrefab(crate);
                box.name = "Stacked Crate";
                box.transform.SetParent(stack, false);
                box.transform.localPosition = new Vector3(x, .15f + layer * .30f, 0);
                box.transform.localRotation = Quaternion.Euler(0, (layer * 37 + (int)(x * 10)) % 7 - 3, 0);   // 微微不齊
                slots.Add(box);
            }
            stack.gameObject.AddComponent<MR2FLYSupplyStack>().Configure(slots.ToArray(), initial, restockSeconds, consumeSeconds);
        }

        /// <summary>在射擊線前方 14m 立三塊木製人形靶（純視覺，無碰撞，不影響導航與掩體判斷）。</summary>
        static void AddTargets(Transform line)
        {
            const string path = "Assets/MR2FLY/NPC/Generated/TrainingTarget.mat";
            var wood = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (wood == null)
            {
                wood = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TrainingTarget" };
                wood.SetColor("_BaseColor", new Color(.55f, .42f, .27f));
                wood.SetFloat("_Smoothness", .1f);
                AssetDatabase.CreateAsset(wood, path);
            }
            var targets = new GameObject("Targets").transform;
            targets.SetParent(line, false);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 p = line.position + line.forward * 14f + line.right * i * 3f;
                p.y = Height(p);
                var target = new GameObject("Practice Target " + (i + 2)).transform;
                target.SetParent(targets, false);
                target.position = p;
                target.rotation = Quaternion.LookRotation(-line.forward);
                Part(target, "Post L", new Vector3(-.3f, .55f, 0), new Vector3(.08f, 1.1f, .08f), wood);
                Part(target, "Post R", new Vector3(.3f, .55f, 0), new Vector3(.08f, 1.1f, .08f), wood);
                Part(target, "Board", new Vector3(0, 1.25f, 0), new Vector3(.7f, .9f, .04f), wood);
                Part(target, "Head", new Vector3(0, 1.85f, 0), new Vector3(.3f, .3f, .04f), wood);
            }
        }

        static void Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        static MR2FLYActivitySpot Spot(Transform group, Plan plan, int camp, Vector3 point, Vector3 forward, string label, List<MR2FLYActivitySpot> placed)
        {
            var area = group.Find(plan.activity.ToString()) ?? new GameObject(plan.activity.ToString()).transform;
            area.SetParent(group, false);
            var go = new GameObject($"{plan.activity} {area.childCount + 1:00} - {label}");
            go.transform.SetParent(area, false);
            go.transform.position = point;
            forward.y = 0;
            if (forward.sqrMagnitude > .01f) go.transform.rotation = Quaternion.LookRotation(forward);
            var spot = go.AddComponent<MR2FLYActivitySpot>();
            spot.Configure(plan.activity, camp, plan.capacity, plan.radius, plan.dwell, plan.activity == NpcActivity.Guard);
            spot.SetAnimations(AnimationsFor(plan.activity, label));
            placed.Add(spot);
            return spot;
        }

        /// <summary>依地點（道具名稱）決定可用的動作，讓修車、加油、劈柴、整理物資各有不同。</summary>
        static string[] AnimationsFor(NpcActivity activity, string label)
        {
            bool Has(params string[] keys) => keys.Any(label.Contains);
            switch (activity)
            {
                case NpcActivity.Work:
                    if (Has("Fuel")) return new[] { "Pour", "Interact", "Work" };
                    if (Has("Firewood")) return new[] { "Chop", "Sort" };
                    if (Has("Motor Pool", "Repair", "Carro", "SOMUA", "Renault", "Hotchkiss", "Vehicle")) return new[] { "Work", "Interact", "Push" };
                    if (Has("卸貨")) return new[] { "OpenCrate", "Sort", "Interact" };
                    if (Has("Workbench", "Map Table", "Command", "Equipment")) return new[] { "Interact", "OpenCrate", "Sort" };
                    return new[] { "Dig", "Sort", "Interact", "Work" };
                case NpcActivity.Rest:
                case NpcActivity.Chat:
                    return new[] { "Rest", "Eat" };
                case NpcActivity.Guard:
                    return Has("Sandbag", "Breastwork") ? new[] { "Idle", "LeanRail" } : new string[0];
                default:
                    return new string[0];
            }
        }

        // 新增動作：狀態名稱、來源包、來源動畫、是否只加入持槍士兵控制器。
        static readonly (string state, string pack, string clip, bool armed)[] ExtraAnimations =
        {
            ("Interact", "UAL1", "Interact", false), ("Push", "UAL1", "Push_Loop", false), ("PickUp", "UAL1", "PickUp_Table", true),
            ("OpenCrate", "UAL2", "Chest_Open", false), ("Sort", "UAL2", "Farm_Harvest", false), ("Dig", "UAL2", "Farm_PlantSeed", false),
            ("Pour", "UAL2", "Farm_Watering", false), ("Chop", "UAL2", "TreeChopping_Loop", false), ("Eat", "UAL2", "Consume", false),
            ("LeanRail", "UAL2", "Idle_Rail_Loop", false), ("Nod", "UAL2", "Yes", true), ("ShakeHead", "UAL2", "Idle_No_Loop", true),
            ("Sit", "UAL1", "Sitting_Idle_Loop", true), ("SitTalk", "UAL1", "Sitting_Talking_Loop", true),
            ("GetUp", "UAL2", "LayToIdle", true),
        };

        /// <summary>從專案內的 CC0 UAL 動畫庫建立工作／生活動作，並加入 Animator 控制器。</summary>
        public static void CreateExtraAnimations(StringBuilder report)
        {
            int made = 0;
            foreach (var item in ExtraAnimations)
            {
                string path = MR2FLYNpcPrototypeSetup.Root + "/Generated/Animations/" + item.state + ".anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (clip == null)
                {
                    var source = AssetDatabase.LoadAllAssetsAtPath(MR2FLYNpcPrototypeSetup.Root + "/SourceAssets/" + item.pack + "/" + item.pack + "_Standard.fbx")
                        .OfType<AnimationClip>().Single(c => c.name == "Armature|" + item.clip);
                    clip = Object.Instantiate(source);
                    clip.name = item.state;
                    var settings = AnimationUtility.GetAnimationClipSettings(clip);
                    settings.loopTime = item.state != "GetUp";      // 起身只播一次
                    settings.loopBlendPositionY = true;
                    settings.keepOriginalPositionY = true;
                    settings.loopBlendOrientation = true;
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    AssetDatabase.CreateAsset(clip, path);
                    made++;
                }
                for (int c = 0; c < Controllers.Length; c++)
                {
                    if (c == 1 && !item.armed) continue;
                    var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controllers[c]);
                    var machine = controller.layers[0].stateMachine;
                    var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == item.state) ?? machine.AddState(item.state);
                    state.motion = clip;
                    EditorUtility.SetDirty(state);
                    EditorUtility.SetDirty(controller);
                }
            }
            AssetDatabase.SaveAssets();
            report.AppendLine($"新增工作／生活動作 {ExtraAnimations.Length} 種（本次建立 {made} 段）：修理、操作、推、開箱、整理、挖、倒油、劈柴、吃東西、倚靠、點頭、搖頭。");
        }

        /// <summary>把新加入的戰鬥參數同步成程式預設值（場景裡較早存檔的舊值會讓無人機太快被擊落）。</summary>
        static void SyncCombatDefaults(StringBuilder report)
        {
            var mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>();
            if (mission != null)
            {
                var config = new SerializedObject(mission);
                config.FindProperty("hitDamage").vector2Value = new Vector2(10, 18);
                config.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var sense in Object.FindObjectsByType<MR2FLYNpcAwareness>(FindObjectsSortMode.None))
            {
                var config = new SerializedObject(sense);
                config.FindProperty("hitChance").floatValue = .22f;
                config.ApplyModifiedPropertiesWithoutUndo();
            }
            report.AppendLine("戰鬥參數：每發傷害 10~18、步槍單發基礎命中率 0.22（約 7 發擊落）。");
        }

        static IEnumerable<Transform> Props(Vector3 center, params string[] keys)
        {
            var found = new List<Transform>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!keys.Any(k => t.name.Contains(k))) continue;
                if (t.GetComponentInParent<NavMeshAgent>() != null || t.GetComponentInParent<MR2FLYActivitySpot>() != null) continue;
                if (t.root.name == Root) continue;
                if (t.GetComponentInChildren<Renderer>() == null) continue;
                var b = Bounds(t);
                if (Flat(b.center - center) > 75f || Mathf.Max(b.size.x, b.size.z) > 30f) continue;
                found.Add(t);
            }
            // 同一物件只取最上層符合者。
            return found.Where(t => !found.Any(o => o != t && t.IsChildOf(o)))
                .OrderBy(t => keys.TakeWhile(k => !t.name.Contains(k)).Count())
                .ThenBy(t => Flat(Bounds(t).center - center));
        }

        // ───────────────────────── 軍營擺件與建築（Blender 製作） ─────────────────────────

        /// <summary>
        /// 每個營地加上：長桌長凳（可坐下用餐聊天）、野戰爐（炊事）、發電機、無線電天線台、公告欄、油桶堆、曬衣繩、木造營房。
        /// 擺件放在空地上（不壓到既有物件），有碰撞並以 NavMeshObstacle 挖空導航，人會繞過。
        /// </summary>
        static void PlaceSetPieces(int camp, Vector3 center, Vector3 anchor, Transform group, List<MR2FLYActivitySpot> placed, StringBuilder report)
        {
            var root = new GameObject("Set Pieces").transform;
            root.SetParent(group, false);
            var names = new List<string>();
            Vector3 Near(params string[] keys) => Props(center, keys).Select(t => Bounds(t).center).DefaultIfEmpty(center).First();

            if (Piece("MessTableSet", Near("Mess", "Campfire", "Fire"), 4f, 18f, new Vector3(1.1f, .45f, 1.0f), anchor, center, root,
                    new Vector3(0, .38f, 0), new Vector3(2.0f, .76f, .8f), out var table))
            {
                names.Add("長桌長凳");
                var spot = Spot(group, new Plan(NpcActivity.Chat, 1, 6, 0, new Vector2(20, 40)), camp, table.transform.position, table.transform.forward, "長桌用餐", placed);
                spot.transform.rotation = table.transform.rotation;
                spot.Configure(NpcActivity.Chat, camp, 6, 0, new Vector2(20, 40), false);
                spot.SetSeats(new[] { new Vector3(-.6f, 0, .52f), new Vector3(0, 0, .52f), new Vector3(.6f, 0, .52f), new Vector3(-.6f, 0, -.52f), new Vector3(0, 0, -.52f), new Vector3(.6f, 0, -.52f) });
                spot.SetAnimations();
                if (Piece("FieldStove", table.transform.position + table.transform.right * 4f, 1f, 10f, new Vector3(1.2f, .6f, .45f), anchor, center, root,
                        new Vector3(.5f, .45f, 0), new Vector3(2.0f, .9f, .7f), out var stove))
                {
                    names.Add("野戰爐");
                    WorkSpot(group, camp, stove, placed, "炊事", "Interact", "Pour", "Sort");
                }
            }
            if (Piece("Generator", Near("Command", "Motor Pool", "Supply"), 5f, 20f, new Vector3(.7f, .55f, .45f), anchor, center, root, null, null, out var generator))
            {
                names.Add("發電機");
                WorkSpot(group, camp, generator, placed, "發電機維修", "Work", "Interact");
            }
            if (Piece("RadioMast", Near("Command", "Tower", "Signal"), 6f, 22f, new Vector3(.5f, .5f, .5f), anchor, center, root,
                    new Vector3(.25f, .6f, -.25f), new Vector3(1.0f, 1.2f, 1.0f), out var mast))
            {
                names.Add("無線電天線台");
                WorkSpot(group, camp, mast, placed, "無線電台", "Call", "Interact");
            }
            if (Piece("NoticeBoard", center, 3f, 14f, new Vector3(.7f, .9f, .2f), anchor, center, root, null, null, out var board))
            {
                names.Add("公告欄");
                var spot = Spot(group, new Plan(NpcActivity.Chat, 1, 3, 1.2f, new Vector2(10, 18)), camp,
                    board.transform.position + board.transform.forward * 1.4f, -board.transform.forward, "公告欄", placed);
                spot.SetAnimations("Idle", "Interact");
            }
            if (Piece("FuelDrums", Near("Motor Pool", "Fuel", "Vehicle"), 4f, 18f, new Vector3(1.0f, .5f, 1.0f), anchor, center, root, null, null, out var drums))
            {
                names.Add("油桶堆");
                WorkSpot(group, camp, drums, placed, "加油", "Pour", "Interact");
            }
            if (Piece("Clothesline", Near("Living", "Tent", "Bedroll", "Shelter"), 4f, 16f, new Vector3(2.1f, .9f, .3f), anchor, center, root, Vector3.zero, Vector3.zero, out _))
                names.Add("曬衣繩");
            // 使用者決定：南入口（營地 3）只是關口，不蓋營房。
            if (camp != 3 && Piece("BarracksHut", center, 16f, 40f, new Vector3(3.3f, 1.6f, 2.6f), anchor, center, root, null, null, out _))
                names.Add("木造營房");
            report.AppendLine($"  擺件：{string.Join("、", names)}");
        }

        static void WorkSpot(Transform group, int camp, GameObject piece, List<MR2FLYActivitySpot> placed, string label, params string[] animations)
        {
            var bounds = new Bounds(piece.transform.position, Vector3.zero);
            foreach (var r in piece.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            float reach = Mathf.Max(bounds.extents.x, bounds.extents.z) * .6f + .9f;
            Vector3 front = piece.transform.position + piece.transform.forward * reach;
            if (!NavMesh.SamplePosition(front, out var hit, 2.5f, Filter)) return;
            var spot = Spot(group, new Plan(NpcActivity.Work, 1, 1, 0, new Vector2(12, 22)), camp, hit.position, piece.transform.position - hit.position, label, placed);
            spot.SetAnimations(animations);
        }

        // ───────────────────────── 道路避讓 ─────────────────────────

        static List<(Vector3 a, Vector3 b, float halfWidth)> roads;

        /// <summary>收集道路折線：地形繪製道路的控制點，以及坦克調度路線的路點。</summary>
        static List<(Vector3, Vector3, float)> Roads()
        {
            if (roads != null) return roads;
            roads = new List<(Vector3, Vector3, float)>();
            void Chain(Transform parent, float halfWidth, Func<Transform, bool> keep)
            {
                Transform previous = null;
                foreach (Transform child in parent)
                {
                    if (!keep(child)) continue;
                    if (previous != null && Flat(child.position - previous.position) < 120f) roads.Add((previous.position, child.position, halfWidth));
                    previous = child;
                }
            }
            var env = GameObject.Find("Environment_NaturalBattlefield");
            var painted = env != null ? env.transform.Find("Roads") : null;
            if (painted != null) foreach (Transform road in painted) Chain(road, 4.5f, _ => true);
            var logistics = GameObject.Find(MR2FLYMilitaryLogisticsSetup.Root);
            if (logistics != null)
                foreach (Transform route in logistics.transform)
                    if (route.name.StartsWith("Dispatch")) Chain(route, 5.5f, t => t.GetComponent<MR2FLYVehicleWaypoint>() != null);
            return roads;
        }

        /// <summary>footprint（半徑 r）是否壓到道路；strict 時也避開以泥土／泥濘為主的地表（踩出來的路）。</summary>
        static bool OnRoad(Vector3 p, float r, bool strict)
        {
            foreach (var (a, b, half) in Roads())
            {
                Vector2 p2 = new Vector2(p.x, p.z), a2 = new Vector2(a.x, a.z), b2 = new Vector2(b.x, b.z);
                Vector2 ab = b2 - a2;
                float t = ab.sqrMagnitude > .01f ? Mathf.Clamp01(Vector2.Dot(p2 - a2, ab) / ab.sqrMagnitude) : 0;
                if (Vector2.Distance(p2, a2 + ab * t) < half + r) return true;
            }
            if (!strict) return false;
            var terrain = Terrain.activeTerrain;
            var data = terrain.terrainData;
            Vector3 local = p - terrain.transform.position;
            int x = Mathf.Clamp(Mathf.RoundToInt(local.x / data.size.x * (data.alphamapWidth - 1)), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt(local.z / data.size.z * (data.alphamapHeight - 1)), 0, data.alphamapHeight - 1);
            var alpha = data.GetAlphamaps(x, z, 1, 1);
            float dirt = 0;
            for (int l = 0; l < data.alphamapLayers; l++)
            {
                string name = data.terrainLayers[l] != null ? data.terrainLayers[l].name : "";
                if (name.Contains("Dirt") || name.Contains("Mud")) dirt += alpha[0, 0, l];
            }
            return dirt > .55f;
        }

        /// <summary>在 desired 附近找一塊平坦、無遮擋、可到達、不在路上的空地擺放模型，正面朝營地中心。</summary>
        static bool Piece(string model, Vector3 desired, float minRadius, float maxRadius, Vector3 halfExtents, Vector3 anchor, Vector3 center,
            Transform root, Vector3? colliderCenter, Vector3? colliderSize, out GameObject piece)
        {
            piece = null;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MR2FLYNpcVarietySetup.Props + "/Camp/" + model + ".fbx");
            if (prefab == null) return false;
            float footprint = new Vector2(halfExtents.x, halfExtents.z).magnitude;
            for (int pass = 0; pass < 2; pass++)
            for (float r = minRadius; r <= maxRadius * (pass == 0 ? 1f : 1.5f); r += 2f)
                for (int a = 0; a < 16; a++)
                {
                    float angle = (a * 22.5f + r * 17f) * Mathf.Deg2Rad;
                    Vector3 p = desired + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * r;
                    // 第一輪連泥土路面也避開；找不到才只避開道路折線。
                    if (OnRoad(p, footprint, pass == 0)) continue;
                    Vector3 toCenter = center - p; toCenter.y = 0;
                    var rotation = Quaternion.LookRotation(toCenter.sqrMagnitude > 1 ? toCenter.normalized : Vector3.forward);
                    // 地面要平：四角高差 0.45m 內。
                    float h0 = Height(p), lowest = h0, highest = h0;
                    foreach (var corner in new[] { new Vector3(1, 0, 1), new Vector3(-1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1) })
                    {
                        float h = Height(p + rotation * Vector3.Scale(corner, halfExtents));
                        lowest = Mathf.Min(lowest, h); highest = Mathf.Max(highest, h);
                    }
                    if (highest - lowest > .45f) continue;
                    Vector3 basePoint = new Vector3(p.x, lowest, p.z);
                    if (Physics.OverlapBox(basePoint + Vector3.up * (halfExtents.y + .15f), halfExtents + new Vector3(.4f, 0, .4f), rotation, ~0, QueryTriggerInteraction.Ignore)
                        .Any(c => !(c is TerrainCollider))) continue;
                    if (Object.FindObjectsByType<MR2FLYActivitySpot>(FindObjectsSortMode.None).Any(s => Vector3.Distance(s.transform.position, basePoint) < Mathf.Max(halfExtents.x, halfExtents.z) + 2f)) continue;
                    if (!NavMesh.SamplePosition(basePoint + rotation * Vector3.forward * (halfExtents.z + 1f), out var access, 2f, Filter)) continue;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(anchor, access.position, Filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;

                    piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    piece.name = model;
                    piece.transform.SetParent(root, true);
                    piece.transform.SetPositionAndRotation(basePoint - Vector3.up * .03f, rotation);
                    var meshBounds = piece.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                    Vector3 boxCenter = colliderCenter ?? meshBounds.center, boxSize = colliderSize ?? meshBounds.size;
                    if (boxSize.sqrMagnitude > .001f)
                    {
                        var box = piece.AddComponent<BoxCollider>();
                        box.center = boxCenter; box.size = boxSize;
                        var obstacle = piece.AddComponent<NavMeshObstacle>();
                        obstacle.shape = NavMeshObstacleShape.Box; obstacle.center = boxCenter; obstacle.size = boxSize; obstacle.carving = true;
                    }
                    Physics.SyncTransforms();
                    return true;
                }
            return false;
        }

        static bool TryPlace(Vector3 desired, float search, Vector3 anchor, List<MR2FLYActivitySpot> placed, out Vector3 result)
        {
            for (int ring = 0; ring <= 6; ring++)
                for (int a = 0; a < (ring == 0 ? 1 : 10); a++)
                {
                    float angle = a * 36f * Mathf.Deg2Rad;
                    Vector3 p = desired + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * search * ring / 6f;
                    p.y = Height(p);
                    if (!NavMesh.SamplePosition(p, out var hit, 2f, Filter)) continue;
                    if (placed.Any(s => Vector3.Distance(s.transform.position, hit.position) < 3f)) continue;
                    if (Physics.OverlapCapsule(hit.position + Vector3.up * .45f, hit.position + Vector3.up * 1.5f, .35f, ~0, QueryTriggerInteraction.Ignore)
                        .Any(c => !(c is TerrainCollider) && c.GetComponentInParent<MR2FLYNpcDutyAgent>() == null)) continue;
                    var path = new NavMeshPath();
                    if (!NavMesh.CalculatePath(anchor, hit.position, Filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    result = hit.position;
                    return true;
                }
            result = default;
            return false;
        }

        // ───────────────────────── 清理與補件 ─────────────────────────

        static int RemoveOldPoints(StringBuilder report)
        {
            var candidates = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => OldPoint.IsMatch(t.name) && t.GetComponents<Component>().Length == 1 && t.GetComponentInParent<MR2FLYNpcDutyAgent>() == null).ToList();
            var doomed = new HashSet<Object>(candidates.SelectMany(t => t.GetComponentsInChildren<Transform>(true)).SelectMany(t => new Object[] { t, t.gameObject }));
            // 仍被任何元件引用的點不刪（例如任務目標或其他工具），寫入報告。
            var kept = new HashSet<Transform>();
            foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour == null) continue;
                var property = new SerializedObject(behaviour).GetIterator();
                while (property.Next(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue != null && doomed.Contains(property.objectReferenceValue))
                    {
                        var target = property.objectReferenceValue is GameObject g ? g.transform : (Transform)property.objectReferenceValue;
                        kept.Add(target);
                    }
            }
            int removed = 0;
            foreach (var t in candidates.OrderByDescending(t => t.GetComponentsInParent<Transform>(true).Length))
            {
                if (t == null) continue;
                if (kept.Any(k => k != null && k.IsChildOf(t))) { report.AppendLine("  保留仍被引用的點：" + t.name); continue; }
                removed += t.GetComponentsInChildren<Transform>(true).Length;
                Object.DestroyImmediate(t.gameObject);
            }
            var expansion = GameObject.Find("MR2FLY Camp Expansion");
            if (expansion != null && expansion.transform.childCount == 0) Object.DestroyImmediate(expansion);
            return removed;
        }

        /// <summary>沒有箱子的非守衛人員複製一個搬運箱，讓所有後勤人員都能搬貨。</summary>
        static int GiveCrates(MR2FLYNpcDutyAgent[] actors)
        {
            var template = actors.Select(a => new SerializedObject(a).FindProperty("carriedProp").objectReferenceValue as GameObject).FirstOrDefault(b => b != null);
            if (template == null) return 0;
            int made = 0;
            foreach (var actor in actors.Where(a => a.Duty != NpcDuty.Guard))
            {
                var config = new SerializedObject(actor);
                var property = config.FindProperty("carriedProp");
                if (property.objectReferenceValue != null) continue;
                var chest = actor.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == template.transform.parent.name);
                if (chest == null) continue;
                var box = Object.Instantiate(template, chest);
                box.name = template.name;
                box.transform.localPosition = template.transform.localPosition;
                box.transform.localRotation = template.transform.localRotation;
                box.transform.localScale = template.transform.localScale;
                box.SetActive(false);
                property.objectReferenceValue = box;
                config.ApplyModifiedPropertiesWithoutUndo();
                made++;
            }
            return made;
        }

        public static void FixAnimations(StringBuilder report)
        {
            var clips = new HashSet<AnimationClip>();
            foreach (var path in Controllers)
            {
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                if (controller == null) continue;
                var layers = controller.layers;
                layers[0].iKPass = true;
                controller.layers = layers;
                EditorUtility.SetDirty(controller);
                foreach (var state in controller.layers[0].stateMachine.states)
                    if (state.state.motion is AnimationClip clip) clips.Add(clip);
            }
            int baked = 0;
            foreach (var clip in clips)
            {
                if (!AssetDatabase.GetAssetPath(clip).EndsWith(".anim")) continue;
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                if (settings.loopBlendPositionY && settings.keepOriginalPositionY) continue;
                settings.loopBlendPositionY = true;      // Bake Into Pose：身體高度隨動畫，不被當成根位移丟掉
                settings.keepOriginalPositionY = true;   // Based Upon: Original
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
                baked++;
            }
            AssetDatabase.SaveAssets();
            report.AppendLine($"動畫：{baked} 段根高度烘焙進姿勢；兩個 Animator 控制器開啟 IK Pass（腳部貼地）。");
        }

        static readonly NavMeshQueryFilter Filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        static float Height(Vector3 p) => Terrain.activeTerrain.SampleHeight(p) + Terrain.activeTerrain.transform.position.y;
        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        static Bounds Bounds(Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }
    }
}
#endif
