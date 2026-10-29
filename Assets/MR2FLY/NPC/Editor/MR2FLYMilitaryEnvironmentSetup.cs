#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Unity.AI.Navigation;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYMilitaryEnvironmentSetup
    {
        public const string Generated="Assets/MR2FLY/NPC/Generated/MilitaryLogistics";
        public const float BridgeHalfLength=18f;
        public const float BridgeWidth=9.5f;
        public static readonly Vector2[][] RoadPlans = {
            new[]{new Vector2(-50,-500),new Vector2(-40,-460),new Vector2(50,-370),new Vector2(90,-250),new Vector2(55,60),new Vector2(-35,285),new Vector2(-160,300)},
            new[]{new Vector2(-160,300),new Vector2(-35,285),new Vector2(90,310),new Vector2(RiverX(350)-36,350),new Vector2(RiverX(350)+36,350),new Vector2(285,310),new Vector2(430,250),new Vector2(500,300),new Vector2(550,260),new Vector2(550,145),new Vector2(525,145)},
            new[]{new Vector2(46,-620),new Vector2(50,-370),new Vector2(110,-320),new Vector2(RiverX(-305)-36,-305),new Vector2(RiverX(-305)+36,-305),new Vector2(310,-310),new Vector2(390,-260),new Vector2(475,-205),new Vector2(505,45),new Vector2(550,45),new Vector2(550,145),new Vector2(525,145)},
            new[]{new Vector2(-50,-500),new Vector2(-15,-570),new Vector2(46,-620)}
        };
        public static float RiverX(float z) => 225+Mathf.Sin((z+110)*.0075f)*72+Mathf.Sin(z*.019f)*20;
        public static bool BridgeZone(Vector3 p) => new[]{350f,-305f}.Any(z=>Mathf.Abs(p.z-z)<12 && Mathf.Abs(p.x-RiverX(z))<42);
        public static float RoadDistance(Vector3 p)
        {
            Vector2 q=new Vector2(p.x,p.z);float best=float.MaxValue;
            foreach(var road in RoadPlans) for(int i=1;i<road.Length;i++) {
                Vector2 a=road[i-1],d=road[i]-a;
                best=Mathf.Min(best,Vector2.Distance(q,a+d*Mathf.Clamp01(Vector2.Dot(q-a,d)/d.sqrMagnitude)));
            }
            return best;
        }
        public static Vector3[][] Apply(Transform root)
        {
            Directory.CreateDirectory(Generated);
            var terrain=Terrain.activeTerrain;
            const string original="Assets/MR2FLY/Environment/NaturalBattlefieldV2/QuestDev_NaturalBattlefield_Terrain.asset";
            string path=Generated+"/MilitaryTerrain.asset";
            var data=AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            if(data==null) {AssetDatabase.CopyAsset(original,path);data=AssetDatabase.LoadAssetAtPath<TerrainData>(path);}
            else EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<TerrainData>(original),data);
            terrain.terrainData=data;
            terrain.GetComponent<TerrainCollider>().terrainData=data;
            // 保留原始地形、道路貼圖和六千棵 Terrain 樹，不為車隊額外整出寬路。
            ReplaceTrees(terrain);
            foreach(var c in Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None))if(c.name.StartsWith("Ford Stone") && Mathf.Abs(c.transform.position.z+305)<8) {
                var p=c.transform.position;p.z-=18;p.y=terrain.SampleHeight(p)+.1f;c.transform.position=p;
            }
            CreateBridge(root,terrain,350,"North Supply Bridge");
            CreateBridge(root,terrain,-305,"South Supply Bridge");
            foreach(var volume in Object.FindObjectsByType<NavMeshModifierVolume>(FindObjectsSortMode.None)) {
                if(!volume.name.StartsWith("River Exclusion"))continue;
                float z=volume.transform.position.z;
                if(Mathf.Abs(z-350)>=24 && Mathf.Abs(z+305)>=24)continue;
                float top=Mathf.Lerp(7,17,Mathf.InverseLerp(-700,700,z))+1;
                volume.transform.position=new Vector3(volume.transform.position.x,(top-20)*.5f,z);
                volume.size=new Vector3(54,top+20,24);
            }
            EditorUtility.SetDirty(data);AssetDatabase.SaveAssets();Physics.SyncTransforms();
            return RoadPlans.Select(plan=>SampleRoad(plan,terrain)).ToArray();
        }
        static Vector3[] SampleRoad(Vector2[] plan,Terrain terrain)
        {
            var points=new List<Vector3>();
            for(int segment=1;segment<plan.Length;segment++) {
                int count=Mathf.CeilToInt(Vector2.Distance(plan[segment-1],plan[segment])/4);
                for(int i=segment==1?0:1;i<=count;i++) {
                    Vector2 p=Vector2.Lerp(plan[segment-1],plan[segment],i/(float)count);
                    float y=terrain.SampleHeight(new Vector3(p.x,0,p.y));
                    foreach(float z in new[]{350f,-305f})if(Mathf.Abs(p.y-z)<.1f && Mathf.Abs(p.x-RiverX(z))<=BridgeHalfLength)y=DeckHeight(terrain,p.x,z);
                    points.Add(new Vector3(p.x,y,p.y));
                }
            }
            return points.ToArray();
        }
        static float DeckHeight(Terrain terrain,float x,float z)
        {
            float left=RiverX(z)-BridgeHalfLength,right=RiverX(z)+BridgeHalfLength;
            return Mathf.Lerp(terrain.SampleHeight(new Vector3(left,0,z)),terrain.SampleHeight(new Vector3(right,0,z)),Mathf.InverseLerp(left,right,x))+.12f;
        }
        static void ReplaceTrees(Terrain terrain)
        {
            var environment=GameObject.Find("Environment_NaturalBattlefield");
            var roots=environment.GetComponentsInChildren<Transform>(true).Where(t=>PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)).ToArray();
            string folder="Assets/MR2FLY/Environment/NaturalBattlefieldV2/Prefabs/";
            var trees=new[]{AssetDatabase.LoadAssetAtPath<GameObject>(folder+"UNS_Spruce_01_BattlefieldLOD.prefab"),AssetDatabase.LoadAssetAtPath<GameObject>(folder+"UNS_Spruce_02_BattlefieldLOD.prefab")};
            var stump=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/InnerverseInteractive/Ultimate Nature – Starter/Environment/Props/Logs/Prefabs/UNS_Stump.prefab");
            int replaced=0;
            foreach(var item in roots) {
                if(item==null)continue;
                if(item.name.StartsWith("Matched Spruce") || item.name.StartsWith("Matched Stump"))item.position=new Vector3(item.position.x,terrain.SampleHeight(item.position),item.position.z);
                string path=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(item.gameObject);
                bool tree=path.Contains("KenneyNature_tree_"),oldStump=path.Contains("KenneyNature_stump_old");
                if(!tree && !oldStump)continue;
                var clone=(GameObject)PrefabUtility.InstantiatePrefab(oldStump?stump:trees[replaced%2]);clone.transform.SetParent(item.parent,false);
                clone.name=tree?"Matched Spruce "+replaced:"Matched Stump "+replaced;
                clone.transform.position=new Vector3(item.position.x,terrain.SampleHeight(item.position),item.position.z);
                clone.transform.rotation=Quaternion.Euler(0,replaced*137.5f,0);clone.transform.localScale=Vector3.one*(tree?.85f+(replaced%7)*.08f:1f);
                foreach(var c in clone.GetComponentsInChildren<Collider>()){var m=c.GetComponent<NavMeshModifier>()??c.gameObject.AddComponent<NavMeshModifier>();m.overrideArea=true;m.area=1;}
                Object.DestroyImmediate(item.gameObject);replaced++;
            }
            File.WriteAllText("Logs/NPC-Military-Trees.txt","本次替換方塊樹／樹樁="+replaced+"；無額外道路清林；Terrain 針葉樹="+terrain.terrainData.treeInstanceCount);
        }
        static void CreateBridge(Transform root,Terrain terrain,float z,string name)
        {
            float center=RiverX(z),left=DeckHeight(terrain,center-BridgeHalfLength,z),right=DeckHeight(terrain,center+BridgeHalfLength,z);
            var bridge=new GameObject(name).transform;bridge.SetParent(root,false);bridge.position=new Vector3(center,(left+right)*.5f,z);
            bridge.rotation=Quaternion.Euler(0,0,Mathf.Atan2(right-left,BridgeHalfLength*2)*Mathf.Rad2Deg);
            var traffic=bridge.gameObject.AddComponent<MR2FLYBridgeTraffic>();traffic.halfLength=BridgeHalfLength;traffic.width=BridgeWidth;
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/EmaceArt/Roadside Tales Bridges/Meshes/EA03_Prop_Pier_01b.fbx");
            var material=AssetDatabase.LoadAssetAtPath<Material>(Generated+"/BridgeTimber.mat");
            material.SetColor("_BaseColor",new Color(.66f,.65f,.60f));EditorUtility.SetDirty(material);
            var support=AssetDatabase.LoadAssetAtPath<Material>(Generated+"/BridgeStructuralTimber.mat");
            if(support==null){support=new Material(Shader.Find("Universal Render Pipeline/Lit"));support.color=new Color(.17f,.115f,.07f);support.SetFloat("_Smoothness",.08f);AssetDatabase.CreateAsset(support,Generated+"/BridgeStructuralTimber.mat");}
            for(int i=0;i<4;i++) {
                var visual=(GameObject)PrefabUtility.InstantiatePrefab(source);
                var bounds=MR2FLYMilitaryFleetSetup.BoundsOf(visual);
                visual.transform.SetParent(bridge,false);
                var scale=new Vector3(9.05f/bounds.size.x,1,BridgeWidth/bounds.size.z);
                visual.transform.localScale=scale;
                visual.transform.localPosition=new Vector3(-13.5f+i*9,0,0)-Vector3.Scale(new Vector3(bounds.center.x,1.69f,bounds.center.z),scale);
                foreach(var r in visual.GetComponentsInChildren<Renderer>())r.sharedMaterial=material;
                visual.AddComponent<NavMeshModifier>().ignoreFromBuild=true;
            }
            // 模組原有殘缺板縫下補連續承重板，並以落至河床的木樁把橋體接地。
            for(int i=0;i<24;i++)Timber(bridge,"Timber subdeck board",new Vector3(-17.25f+i*1.5f,-.19f,0),new Vector3(1.48f,.18f,8.7f),support);
            foreach(float side in new[]{-3.5f,0f,3.5f})Timber(bridge,"Longitudinal timber girder",new Vector3(0,-.55f,side),new Vector3(36,.65f,.4f),support);
            foreach(float x in new[]{-11f,0f,11f})foreach(float side in new[]{-3.5f,3.5f}) {
                Vector3 top=bridge.TransformPoint(new Vector3(x,-.6f,side));float bottom=terrain.SampleHeight(top)-.5f;
                var pile=Timber(root,"Riverbed timber pile",new Vector3(top.x,(top.y+bottom)*.5f,top.z),new Vector3(.65f,top.y-bottom,.65f),support);
                pile.transform.SetParent(bridge,true);
            }
            var deck=new GameObject("Continuous timber deck collider");deck.transform.SetParent(bridge,false);deck.transform.localPosition=Vector3.down*.16f;
            var box=deck.AddComponent<BoxCollider>();box.size=new Vector3(36,.32f,8.7f);
            var walk=deck.AddComponent<NavMeshModifier>();walk.overrideArea=true;walk.area=0;
            foreach(float side in new[]{-1f,1f}) {
                var rail=new GameObject("Timber railing collision");rail.transform.SetParent(bridge,false);rail.transform.localPosition=new Vector3(0,.6f,side*4.65f);
                var collider=rail.AddComponent<BoxCollider>();collider.size=new Vector3(36,1.2f,.25f);
                var block=rail.AddComponent<NavMeshModifier>();block.overrideArea=true;block.area=1;
            }
        }
        static GameObject Timber(Transform parent,string name,Vector3 position,Vector3 size,Material material)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;
            Object.DestroyImmediate(go.GetComponent<Collider>());go.AddComponent<NavMeshModifier>().ignoreFromBuild=true;return go;
        }
    }
}
#endif


