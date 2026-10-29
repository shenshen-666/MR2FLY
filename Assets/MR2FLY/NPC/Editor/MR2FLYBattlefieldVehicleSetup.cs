#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYBattlefieldVehicleSetup
    {
        public const string Generated = MR2FLYNpcPrototypeSetup.Root+"/Generated/Vehicles";
        const string Source = "Assets/WW2 Armed Forces Demo";
        const string AgentName = "MR2FLY Tracked Vehicle";

        public static int Create(Transform parent,Vector3[] camps)
        {
            Directory.CreateDirectory(Generated);
            AssetDatabase.Refresh();
            int vehicleType = VehicleAgentType();
            var parkedRoot = new GameObject("Parked Tanks").transform;
            var patrolRoot = new GameObject("Patrolling Tanks").transform;
            parkedRoot.SetParent(parent,false);
            patrolRoot.SetParent(parent,false);
            for (int i=0;i<camps.Length;i++)
            {
                var parked = Visual("M4A3(75)_Sherman",parkedRoot);
                parked.name = "Camp "+i+" - Parked Sherman";
                parked.transform.position = EmptyGround(camps[i]+new Vector3(-24,0,10),22,parked.GetComponent<BoxCollider>().size);
                var area = parked.AddComponent<NavMeshModifier>();
                area.overrideArea = true;
                area.area = 1;

                var patrol = Visual("M5A1_Stuart",patrolRoot);
                patrol.name = "Camp "+i+" - Stuart Patrol";
                patrol.transform.position = EmptyGround(camps[i]+new Vector3(58,0,0),30,patrol.GetComponent<BoxCollider>().size);
                patrol.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
                var agent = patrol.AddComponent<NavMeshAgent>();
                agent.agentTypeID = vehicleType;
                agent.radius = 2.6f;
                agent.height = 3.4f;
                agent.baseOffset = 0;
                agent.speed = 3;
                agent.acceleration = 1.5f;
                agent.angularSpeed = 35;
                agent.stoppingDistance = 2;
                agent.avoidancePriority = 10+i;
                agent.enabled = false;
            }
            Physics.SyncTransforms();
            var surface = new GameObject("Vehicle Navigation").AddComponent<NavMeshSurface>();
            surface.transform.SetParent(parent,false);
            surface.agentTypeID = vehicleType;
            surface.collectObjects = CollectObjects.Volume;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.center = new Vector3(0,100,0);
            surface.size = new Vector3(1400,400,1400);
            surface.overrideVoxelSize = true;
            surface.voxelSize = .65f;
            surface.BuildNavMesh();
            SaveNavMesh(surface,Generated+"/VehicleNavMesh.asset");

            var filter = new NavMeshQueryFilter {agentTypeID=vehicleType,areaMask=NavMesh.AllAreas};
            foreach (var agent in patrolRoot.GetComponentsInChildren<NavMeshAgent>())
            {
                var routePositions = FindRoute(agent.transform.position,filter);
                if (routePositions.Length<3) throw new InvalidOperationException("坦克缺少至少三個連通巡邏點："+agent.name);
                agent.transform.position = routePositions[0];
                var routeRoot = new GameObject(agent.name+" Route").transform;
                routeRoot.SetParent(parent,false);
                var points = new System.Collections.Generic.List<Transform>();
                foreach (var position in routePositions)
                {
                    var point = new GameObject("Vehicle Patrol "+points.Count).transform;
                    point.SetParent(routeRoot);
                    point.position = position;
                    points.Add(point);
                }
                var patrol = agent.gameObject.AddComponent<MR2FLYVehiclePatrol>();
                var settings = new SerializedObject(patrol);
                SetArray(settings.FindProperty("route"),points.Cast<Object>().ToArray());
                SetArray(settings.FindProperty("wheels"),agent.GetComponentsInChildren<MeshFilter>().Where(m=>m.transform.parent.name.Contains("_Wheels_")).Select(m=>(Object)m.transform).ToArray());
                SetArray(settings.FindProperty("tracks"),agent.GetComponentsInChildren<Renderer>().Where(r=>r.name.Contains("_Track_")).Cast<Object>().ToArray());
                settings.ApplyModifiedPropertiesWithoutUndo();
                agent.enabled = true;
            }
            AssetDatabase.SaveAssets();
            return vehicleType;
        }

        static Vector3[] FindRoute(Vector3 center,NavMeshQueryFilter filter)
        {
            var candidates = new System.Collections.Generic.List<Vector3>();
            for (int ring=0;ring<5;ring++) for (int angle=0;angle<12;angle++)
            {
                float radians = angle*Mathf.PI/6;
                Vector3 point = center+new Vector3(Mathf.Cos(radians),0,Mathf.Sin(radians))*ring*16;
                point.y = Terrain.activeTerrain.SampleHeight(point)+Terrain.activeTerrain.transform.position.y;
                if (!NavMesh.SamplePosition(point,out var hit,8,filter) || candidates.Any(p=>Vector3.Distance(p,hit.position)<10)) continue;
                candidates.Add(hit.position);
            }
            foreach (var origin in candidates.OrderBy(p=>Vector3.Distance(p,center)))
            {
                var connected = new System.Collections.Generic.List<Vector3> {origin};
                foreach (var point in candidates.OrderBy(p=>Vector3.Distance(p,origin)))
                {
                    if (Vector3.Distance(origin,point)<12) continue;
                    var path = new NavMeshPath();
                    if (NavMesh.CalculatePath(origin,point,filter,path) && path.status==NavMeshPathStatus.PathComplete) connected.Add(point);
                    if (connected.Count>=4) return connected.ToArray();
                }
                if (connected.Count>=3) return connected.ToArray();
            }
            return Array.Empty<Vector3>();
        }

        static GameObject Visual(string name,Transform parent)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/Models/"+name+".fbx");
            if (model==null) throw new InvalidOperationException("缺少已指定的 WW2 模型："+name);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
            visual.transform.SetParent(parent,false);
            var body = AssetDatabase.LoadAssetAtPath<Material>(Source+"/Materials/Tanks/"+name+".mat");
            var track = AssetDatabase.LoadAssetAtPath<Material>(Source+"/Materials/Track/Track.mat");
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = renderer.name.Contains("_Track_") ? track : body;
            var renderers = visual.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            var collider = visual.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            return visual;
        }

        static Vector3 EmptyGround(Vector3 center,float radius,Vector3 size)
        {
            var terrain = Terrain.activeTerrain;
            for (int ring=0;ring<8;ring++) for (int angle=0;angle<12;angle++)
            {
                float radians = angle*Mathf.PI/6;
                Vector3 point = center+new Vector3(Mathf.Cos(radians),0,Mathf.Sin(radians))*ring*radius/8;
                point.y = terrain.SampleHeight(point)+terrain.transform.position.y+.1f;
                var local = point-terrain.transform.position;
                if (Vector3.Angle(Vector3.up,terrain.terrainData.GetInterpolatedNormal(local.x/terrain.terrainData.size.x,local.z/terrain.terrainData.size.z))>16) continue;
                var occupied = Physics.OverlapBox(point+Vector3.up*(size.y*.5f+.1f),new Vector3(size.x*.55f,size.y*.5f,size.z*.55f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
                if (occupied.Any(c=>!(c is TerrainCollider) && c.GetComponentInParent<MR2FLYNpcDutyAgent>()==null)) continue;
                return point;
            }
            throw new InvalidOperationException("營地旁找不到安全停車空地："+center);
        }

        static int VehicleAgentType()
        {
            for (int i=0;i<NavMesh.GetSettingsCount();i++)
            {
                int id = NavMesh.GetSettingsByIndex(i).agentTypeID;
                if (NavMesh.GetSettingsNameFromID(id)==AgentName) return id;
            }
            int created = NavMesh.CreateSettings().agentTypeID;
            var asset = Unsupported.GetSerializedAssetInterfaceSingleton("NavMeshProjectSettings");
            var settings = new SerializedObject(asset);
            var types = settings.FindProperty("m_Settings");
            var names = settings.FindProperty("m_SettingNames");
            for (int i=0;i<types.arraySize;i++)
            {
                var type = types.GetArrayElementAtIndex(i);
                if (type.FindPropertyRelative("agentTypeID").intValue!=created) continue;
                type.FindPropertyRelative("agentRadius").floatValue = 2.6f;
                type.FindPropertyRelative("agentHeight").floatValue = 3.4f;
                type.FindPropertyRelative("agentSlope").floatValue = 22f;
                type.FindPropertyRelative("agentClimb").floatValue = .4f;
                names.GetArrayElementAtIndex(i).stringValue = AgentName;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            if (!Mathf.Approximately(NavMesh.GetSettingsByID(created).agentRadius,2.6f)) throw new InvalidOperationException("車輛導航半徑未套用。");
            return created;
        }

        public static void SaveNavMesh(NavMeshSurface surface,string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if (existing!=null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData,path);
        }
        static void SetArray(SerializedProperty property,Object[] values)
        {
            property.arraySize = values.Length;
            for (int i=0;i<values.Length;i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
#endif
