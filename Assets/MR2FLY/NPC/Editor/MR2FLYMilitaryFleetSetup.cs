#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYMilitaryFleetSetup
    {
        public const float VehicleRadius=3.6f;
        const string Source="Assets/WW2 Armed Forces Demo";
        const string Generated=MR2FLYMilitaryEnvironmentSetup.Generated;
        public static readonly string[] Models={"M5A1_Stuart","M4A3(75)_Sherman","Cromwell_IV","Matilda_II","T_34_76(1942)","Panzer_VI_E","Carro_Armato_M13_40","Chi_Ha","T_28_85","KV_2(1940)","SOMUA_S35","Renault_ZB","Ha_Go","Vickers_Mk_E_Type_B","Carro_Armato_L6_40","Hotchkiss_H35","Panzer_II_F"};
        public static int Create(Transform root)
        {
            foreach(var tank in Object.FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None)) tank.GetComponent<NavMeshAgent>().enabled=false;
            var old=GameObject.Find("MR2FLY Camp Expansion");
            if(old!=null) foreach(Transform child in old.transform.Cast<Transform>().ToArray()) if(child.name=="Parked Tanks" || child.name=="Patrolling Tanks" || child.name=="Vehicle Navigation" || child.name.EndsWith("Stuart Patrol Route")) Object.DestroyImmediate(child.gameObject);
            int vehicleType=CreateType();
            var parked=new GameObject("Motor Pools - 9 Parked Types").transform;parked.SetParent(root,false);
            for(int i=8;i<Models.Length;i++) {
                int camp=(i-8)%4,index=(i-8)/4;
                var go=Visual(Models[i],parked);go.name="Camp "+camp+" Motor Pool - "+Models[i];
                var center=MR2FLYCampExpansionSetup.Camps[camp];
                if(camp==1)center=new Vector3(-130,0,280);
                go.transform.position=Parking(center+new Vector3(-55-index*18,0,-35+index*18));
                var terrain=Terrain.activeTerrain;var local=go.transform.position-terrain.transform.position;
                Vector3 normal=terrain.terrainData.GetInterpolatedNormal(local.x/terrain.terrainData.size.x,local.z/terrain.terrainData.size.z);
                go.transform.rotation=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,35+camp*40,0);
                var modifier=go.AddComponent<NavMeshModifier>();modifier.overrideArea=true;modifier.area=1;
                Physics.SyncTransforms();
            }
            var fleet=new GameObject("Four Dispatch Convoys").transform;fleet.SetParent(root,false);
            for(int i=0;i<8;i++) {
                var go=Visual(Models[i],fleet);go.name="Convoy "+(i/2+1)+" - "+(i%2==0?"Lead ":"Escort ")+Models[i];
                go.AddComponent<NavMeshModifier>().ignoreFromBuild=true;
                var agent=go.AddComponent<NavMeshAgent>();agent.enabled=false;agent.agentTypeID=vehicleType;agent.radius=VehicleRadius;agent.height=7;agent.baseOffset=0;agent.acceleration=1.8f;agent.speed=22/3.6f;agent.stoppingDistance=1;agent.avoidancePriority=10+i;
                go.AddComponent<MR2FLYVehiclePatrol>();
            }
            var surface=new GameObject("Large Vehicle Navigation").AddComponent<NavMeshSurface>();surface.transform.SetParent(root,false);surface.agentTypeID=vehicleType;surface.collectObjects=CollectObjects.Volume;surface.useGeometry=NavMeshCollectGeometry.PhysicsColliders;surface.center=new Vector3(0,100,0);surface.size=new Vector3(1400,400,1400);surface.overrideVoxelSize=true;surface.voxelSize=.4f;
            Physics.SyncTransforms();surface.BuildNavMesh();MR2FLYBattlefieldVehicleSetup.SaveNavMesh(surface,Generated+"/LargeVehicleNavMesh.asset");
            return vehicleType;
        }
        public static void AssignRoutes(Transform root,Vector3[][] roads,int type)
        {
            var tanks=root.GetComponentsInChildren<MR2FLYVehiclePatrol>().OrderBy(t=>t.transform.GetSiblingIndex()).ToArray();
            var filter=new NavMeshQueryFilter{agentTypeID=type,areaMask=NavMesh.AllAreas};
            int[] roadIndices={0,1,2,3};string[] names={"補給營地 ↔ 北部哨站","北部哨站 ↔ 東部觀測區","東部觀測區 ↔ 南入口","南入口 ↔ 補給營地"};
            for(int convoy=0;convoy<4;convoy++) {
                var samples=roads[roadIndices[convoy]];if(convoy>=2)samples=samples.Reverse().ToArray();
                var selected=new List<Vector3>();
                for(int j=0;j<samples.Length;j+=5) selected.Add(samples[j]);
                if(Vector3.Distance(selected.Last(),samples.Last())>3) selected.Add(samples.Last());
                var points=new List<Transform>();var group=new GameObject("Dispatch "+(convoy+1)+" "+names[convoy]).transform;group.SetParent(root,false);
                for(int j=0;j<selected.Count;j++) {
                    Vector3 tangent=selected[Mathf.Min(j+1,selected.Count-1)]-selected[Mathf.Max(0,j-1)];tangent.y=0;
                    Vector3 right=Vector3.Cross(Vector3.up,tangent.normalized)*(MR2FLYMilitaryEnvironmentSetup.BridgeZone(selected[j])?0:4.5f);
                    points.Add(Point(group,selected[j]+right,j==selected.Count-1,filter));
                }
                for(int j=selected.Count-1;j>=0;j--) {
                    Vector3 tangent=selected[Mathf.Max(0,j-1)]-selected[Mathf.Min(j+1,selected.Count-1)];tangent.y=0;
                    Vector3 right=Vector3.Cross(Vector3.up,tangent.normalized)*(MR2FLYMilitaryEnvironmentSetup.BridgeZone(selected[j])?0:4.5f);
                    points.Add(Point(group,selected[j]+right,j==0,filter));
                }
                for(int member=0;member<2;member++) {
                    var patrol=tanks[convoy*2+member];var agent=patrol.GetComponent<NavMeshAgent>();
                    Vector3 direction=(points[1].position-points[0].position).normalized;
                    Vector3 desired=points[0].position+direction*(member==0?40:0);
                    if(!NavMesh.SamplePosition(desired,out var spawn,30,filter))throw new InvalidOperationException("車隊出生點不可達："+patrol.name);
                    patrol.transform.SetPositionAndRotation(spawn.position,Quaternion.LookRotation(direction));
                    var config=new SerializedObject(patrol);SetArray(config.FindProperty("route"),points.Cast<Object>().ToArray());
                    config.FindProperty("patrolSpeed").floatValue=22/3.6f;config.FindProperty("turnSpeed").floatValue=28;
                    int first=member==0?3:1;
                    config.FindProperty("firstDestination").intValue=first;config.FindProperty("departureDelay").floatValue=convoy*8+member*5;
                    config.FindProperty("convoyLeader").objectReferenceValue=member==0?null:tanks[convoy*2];config.FindProperty("convoySpacing").floatValue=32;
                    SetArray(config.FindProperty("wheels"),patrol.GetComponentsInChildren<MeshFilter>().Where(m=>m.transform.parent!=null && m.transform.parent.name.Contains("_Wheels_")).Select(m=>(Object)m.transform).ToArray());
                    SetArray(config.FindProperty("tracks"),patrol.GetComponentsInChildren<Renderer>().Where(r=>r.name.Contains("_Track_")).Cast<Object>().ToArray());
                    config.ApplyModifiedPropertiesWithoutUndo();agent.enabled=true;
                    var path=new NavMeshPath();
                    for(int j=0;j<points.Count;j++)if(!NavMesh.CalculatePath(points[j].position,points[(j+1)%points.Count].position,filter,path) || path.status!=NavMeshPathStatus.PathComplete)throw new InvalidOperationException("車隊路段不連通："+patrol.name+" "+points[j].position+" -> "+points[(j+1)%points.Count].position+" status="+path.status);
                    if(!NavMesh.CalculatePath(spawn.position,points[first].position,filter,path) || path.status!=NavMeshPathStatus.PathComplete)throw new InvalidOperationException("車隊出生點無法接入首段路線："+patrol.name);
                }
            }
        }
        static Transform Point(Transform parent,Vector3 candidate,bool camp,NavMeshQueryFilter filter)
        {
            if(!NavMesh.SamplePosition(candidate,out var hit,25,filter))throw new InvalidOperationException("調度路點缺少車輛導航："+candidate);
            if(parent.childCount>0) {
                var previous=parent.GetChild(parent.childCount-1).position;var path=new NavMeshPath();
                bool Connected(Vector3 p)=>NavMesh.CalculatePath(previous,p,filter,path) && path.status==NavMeshPathStatus.PathComplete;
                if(!Connected(hit.position)) {
                    bool found=false;
                    for(int ring=1;ring<=6 && !found;ring++)for(int angle=0;angle<12 && !found;angle++) {
                        var offset=new Vector3(Mathf.Cos(angle*Mathf.PI/6),0,Mathf.Sin(angle*Mathf.PI/6))*ring*4;
                        var probe=candidate+offset;probe.y=Terrain.activeTerrain.SampleHeight(probe);
                        if(NavMesh.SamplePosition(probe,out var alternative,3,filter) && Connected(alternative.position)){hit=alternative;found=true;}
                    }
                    if(!found)throw new InvalidOperationException("調度路點周圍沒有連通的大車地面："+candidate);
                }
            }
            var go=new GameObject(camp?"Camp Handover 24s":"Transit");go.transform.SetParent(parent,false);go.transform.position=hit.position;
            var waypoint=go.AddComponent<MR2FLYVehicleWaypoint>();waypoint.dwellSeconds=camp?24:0;
            bool nearCamp=MR2FLYCampExpansionSetup.Camps.Any(c=>Vector2.Distance(new Vector2(c.x,c.z),new Vector2(candidate.x,candidate.z))<100);
            waypoint.speedLimitKph=camp || nearCamp ? 8 : MR2FLYMilitaryEnvironmentSetup.BridgeZone(candidate)?12:22;
            if(MR2FLYMilitaryEnvironmentSetup.BridgeZone(candidate))waypoint.bridge=Object.FindObjectsByType<MR2FLYBridgeTraffic>(FindObjectsSortMode.None).OrderBy(b=>Vector3.Distance(b.transform.position,candidate)).First();
            return go.transform;
        }
        static int CreateType()
        {
            const string name="MR2FLY Large Convoy";int id=-1;
            for(int i=0;i<NavMesh.GetSettingsCount();i++){int candidate=NavMesh.GetSettingsByIndex(i).agentTypeID;if(NavMesh.GetSettingsNameFromID(candidate)==name)id=candidate;}
            if(id==-1)id=NavMesh.CreateSettings().agentTypeID;
            var asset=Unsupported.GetSerializedAssetInterfaceSingleton("NavMeshProjectSettings");var data=new SerializedObject(asset);var settings=data.FindProperty("m_Settings");
            for(int i=0;i<settings.arraySize;i++){var s=settings.GetArrayElementAtIndex(i);if(s.FindPropertyRelative("agentTypeID").intValue!=id)continue;s.FindPropertyRelative("agentRadius").floatValue=VehicleRadius;s.FindPropertyRelative("agentHeight").floatValue=7;s.FindPropertyRelative("agentSlope").floatValue=30;s.FindPropertyRelative("agentClimb").floatValue=.8f;data.FindProperty("m_SettingNames").GetArrayElementAtIndex(i).stringValue=name;}
            data.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(asset);AssetDatabase.SaveAssets();return id;
        }
        static GameObject Visual(string model,Transform parent)
        {
            var root=new GameObject(model);root.transform.SetParent(parent,false);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/Models/"+model+".fbx");if(source==null)throw new InvalidOperationException("缺少車型 "+model);
            var visual=(GameObject)PrefabUtility.InstantiatePrefab(source);visual.transform.SetParent(root.transform,false);visual.transform.localScale=Vector3.one*2;
            Material body=Material(model),track=Material("Track");
            foreach(var r in visual.GetComponentsInChildren<Renderer>())r.sharedMaterial=r.name.Contains("_Track_")?track:body;
            Bounds bounds=BoundsOf(root);visual.transform.localPosition-=Vector3.up*bounds.min.y;bounds=BoundsOf(root);
            var collider=root.AddComponent<BoxCollider>();collider.center=bounds.center;collider.size=bounds.size;return root;
        }
        public static Bounds BoundsOf(GameObject root){var renderers=root.GetComponentsInChildren<Renderer>();var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);return b;}
        static Material Material(string model)
        {
            string path=Generated+"/Vehicle_"+model+".mat";var result=AssetDatabase.LoadAssetAtPath<Material>(path);if(result!=null)return result;
            string sourcePath=model=="Track"?Source+"/Materials/Track/Track.mat":Source+"/Materials/Tanks/"+model+".mat";
            var source=AssetDatabase.LoadAssetAtPath<Material>(sourcePath);if(source==null)throw new InvalidOperationException("缺少車身材質 "+model);
            result=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            bool urp=source.HasProperty("_BaseMap");result.SetTexture("_BaseMap",source.GetTexture(urp?"_BaseMap":"_MainTex"));
            foreach(string property in new[]{"_BumpMap","_MetallicGlossMap","_OcclusionMap"})if(source.HasProperty(property))result.SetTexture(property,source.GetTexture(property));
            if(result.GetTexture("_BumpMap")!=null)result.EnableKeyword("_NORMALMAP");if(result.GetTexture("_MetallicGlossMap")!=null)result.EnableKeyword("_METALLICSPECGLOSSMAP");if(result.GetTexture("_OcclusionMap")!=null)result.EnableKeyword("_OCCLUSIONMAP");
            result.SetFloat("_Smoothness",.28f);AssetDatabase.CreateAsset(result,path);return result;
        }
        static Vector3 Parking(Vector3 center)
        {
            var terrain=Terrain.activeTerrain;
            for(int ring=0;ring<20;ring++)for(int a=0;a<12;a++){
                Vector3 p=center+new Vector3(Mathf.Cos(a*Mathf.PI/6),0,Mathf.Sin(a*Mathf.PI/6))*ring*9;p.y=terrain.SampleHeight(p);
                var local=p-terrain.transform.position;
                if(terrain.terrainData.GetSteepness(local.x/terrain.terrainData.size.x,local.z/terrain.terrainData.size.z)>12)continue;
                if(MR2FLYMilitaryEnvironmentSetup.RoadDistance(p)<12)continue;
                var hits=Physics.OverlapBox(p+Vector3.up*3,new Vector3(7,2.8f,11),Quaternion.identity,~0,QueryTriggerInteraction.Ignore);
                if(hits.Any(c=>!(c is TerrainCollider) && c.GetComponentInParent<MR2FLYNpcDutyAgent>()==null))continue;return p;
            }
            throw new InvalidOperationException("營地缺少大型車安全停車空地："+center);
        }
        static void SetArray(SerializedProperty p,Object[] values){p.arraySize=values.Length;for(int i=0;i<values.Length;i++)p.GetArrayElementAtIndex(i).objectReferenceValue=values[i];}
    }
}
#endif

