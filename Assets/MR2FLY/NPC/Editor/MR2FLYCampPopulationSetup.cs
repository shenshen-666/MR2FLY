#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 營地人口：每營再加 3 人（補給、後勤、巡邏），以及哨塔上拿望遠鏡的瞭望員。
    /// 完整重建順序：Add Extra People → Apply Outfit Variety → Apply Activity Points → Add Tower Lookouts。
    /// </summary>
    public static class MR2FLYCampPopulationSetup
    {
        const string LookoutRoot = "MR2FLY Tower Lookouts";
        static readonly NpcDuty[] ExtraRoles = { NpcDuty.Logistics, NpcDuty.Rest, NpcDuty.Patrol };

        [MenuItem("MR2FLY/NPC/Rebuild Camp Population (Extras, Outfits, Points, Lookouts)")]
        public static void RebuildAll()
        {
            AddExtraPeople();
            MR2FLYNpcVarietySetup.Apply();
            MR2FLYActivityPointSetup.Apply();
            AddTowerLookouts();
        }

        public static void AddExtraPeople()
        {
            var report = new StringBuilder(DateTime.Now + " 營地增員\n");
            foreach (var old in Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(a => a.NpcId.Contains("-x")).ToArray())
                Object.DestroyImmediate(old.gameObject);
            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(a => MR2FLYActivityPointSetup.CampOf(a.NpcId) >= 0).ToArray();
            var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
            for (int camp = 0; camp < MR2FLYCampExpansionSetup.Camps.Length; camp++)
            {
                var members = actors.Where(a => MR2FLYActivityPointSetup.CampOf(a.NpcId) == camp).ToArray();
                if (members.Length == 0) continue;
                Vector3 center = members.Aggregate(Vector3.zero, (s, a) => s + a.transform.position) / members.Length;
                for (int k = 0; k < ExtraRoles.Length; k++)
                {
                    var template = members.FirstOrDefault(a => a.Duty == ExtraRoles[k]) ?? members.First(a => a.Duty != NpcDuty.Guard);
                    var clone = Object.Instantiate(template, template.transform.parent);
                    string id = $"military-camp-{camp}-x{k}";
                    clone.name = $"Camp {camp} - Extra {ExtraRoles[k]}";
                    clone.ConfigureDuty(id, ExtraRoles[k], Array.Empty<Transform>());
                    var config = new SerializedObject(clone);
                    config.FindProperty("camp").intValue = camp;
                    config.ApplyModifiedPropertiesWithoutUndo();
                    var agent = clone.GetComponent<NavMeshAgent>();
                    agent.enabled = false;
                    for (int tries = 0; tries < 40; tries++)
                    {
                        Vector2 r = UnityEngine.Random.insideUnitCircle * (6f + tries * .5f);
                        if (!NavMesh.SamplePosition(center + new Vector3(r.x, 0, r.y), out var hit, 3f, filter)) continue;
                        if (Physics.CheckCapsule(hit.position + Vector3.up * .5f, hit.position + Vector3.up * 1.5f, .4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        clone.transform.position = hit.position;
                        break;
                    }
                    clone.transform.rotation = Quaternion.Euler(0, UnityEngine.Random.Range(0, 360f), 0);
                    agent.enabled = true;
                    report.AppendLine($"營地 {camp}：新增 {id}（{ExtraRoles[k]}）");
                }
            }
            Save(report, "Logs/NPC-Camp-Extras.txt");
        }

        [MenuItem("MR2FLY/NPC/Add Tower Lookouts")]
        public static void AddTowerLookouts()
        {
            var report = new StringBuilder(DateTime.Now + " 哨塔瞭望員\n");
            var old = GameObject.Find(LookoutRoot);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(LookoutRoot).transform;
            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None)
                .Where(a => a.Duty != NpcDuty.Guard && MR2FLYActivityPointSetup.CampOf(a.NpcId) >= 0).OrderBy(a => a.NpcId).ToArray();
            var binoculars = AssetDatabase.LoadAssetAtPath<GameObject>(MR2FLYNpcVarietySetup.Props + "/Models/Binoculars.fbx");
            var camps = MR2FLYCampExpansionSetup.Camps;
            int made = 0;
            foreach (var tower in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                         .Where(t => (t.name.Contains("Watchtower") || t.name.Contains("Observation Tower")) && t.parent != null && !t.parent.name.Contains("Tower"))
                         .OrderBy(t => t.name))
            {
                var deck = tower.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.name.Contains("Observation Deck"));
                if (deck == null) continue;
                var bounds = deck.bounds;
                int camp = Enumerable.Range(0, camps.Length).OrderBy(c => Vector2.Distance(new Vector2(camps[c].x, camps[c].z), new Vector2(bounds.center.x, bounds.center.z))).First();
                Vector3 outward = new Vector3(bounds.center.x - camps[camp].x, 0, bounds.center.z - camps[camp].z);
                outward = outward.sqrMagnitude > 1 ? outward.normalized : Vector3.forward;
                int count = tower.name.Contains("Observation Tower") ? 2 : 1;
                for (int k = 0; k < count; k++)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, outward) * (count == 1 ? 0 : (k == 0 ? -.8f : .8f));
                    Vector3 p = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) + side + outward * .5f;
                    var source = actors[(made * 5 + 3) % actors.Length];
                    var guard = Object.Instantiate(source.gameObject, root);
                    guard.name = $"Lookout - {tower.name} {k + 1}";
                    // 瞭望員不走動：拿掉導航與作息，只保留外觀與動畫。
                    // 依相依順序反向移除（Awareness 依賴 DutyAgent，DutyAgent 依賴 NavMeshAgent）。
                    foreach (var c in guard.GetComponents<MonoBehaviour>().Reverse()) Object.DestroyImmediate(c);
                    Object.DestroyImmediate(guard.GetComponent<NavMeshModifier>());
                    Object.DestroyImmediate(guard.GetComponent<NavMeshAgent>());
                    var animator = guard.GetComponentInChildren<Animator>();
                    foreach (var c in animator.GetComponents<MonoBehaviour>().Reverse()) Object.DestroyImmediate(c);
                    guard.transform.SetPositionAndRotation(p, Quaternion.LookRotation(outward * (k == 1 ? 1 : 1) + side * .3f));
                    // 望遠鏡掛在頭骨，位置在眼前
                    Transform glasses = null;
                    if (binoculars != null)
                    {
                        var head = animator.GetBoneTransform(HumanBodyBones.Head);
                        var item = (GameObject)PrefabUtility.InstantiatePrefab(binoculars);
                        item.name = "Accessory Binoculars";
                        item.transform.SetPositionAndRotation(guard.transform.TransformPoint(new Vector3(0, 1.665f, .15f)), guard.transform.rotation);
                        item.transform.SetParent(head, true);
                        glasses = item.transform;
                    }
                    var lookout = animator.gameObject.AddComponent<MR2FLYTowerLookout>();
                    lookout.Configure(camp, glasses, AssetDatabase.LoadAssetAtPath<Material>(MR2FLYNpcVarietySetup.Props + "/Materials/Leather.mat"));
                    // 無線電通報時手上要有話筒：沿用共用的動作道具表。
                    var props = animator.gameObject.AddComponent<MR2FLYNpcHandProps>();
                    props.Configure(AssetDatabase.LoadAssetAtPath<MR2FLYNpcPropSet>(MR2FLYNpcVarietySetup.Props + "/NpcPropSet.asset"));
                    made++;
                    report.AppendLine($"{tower.name}（營地 {camp}）：瞭望員 {k + 1}，平台高 {bounds.max.y:F2}");
                }
            }
            report.AppendLine($"共 {made} 名瞭望員。");
            Save(report, "Logs/NPC-Tower-Lookouts.txt");
        }

        static void Save(StringBuilder report, string log)
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(log, report.ToString());
            Debug.Log("[MR2FLY] " + report);
        }
    }
}
#endif
