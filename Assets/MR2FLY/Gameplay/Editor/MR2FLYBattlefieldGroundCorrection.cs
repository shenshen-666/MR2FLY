#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using MR2FLY.NPC.Editor;
using Object=UnityEngine.Object;

namespace MR2FLY.Editor
{
    // 使用者確認：恢復原五條泥土路，不恢復粗車隊泥帶；保留彈坑，局部修坡面戰壕。
    public static class MR2FLYBattlefieldGroundCorrection
    {
        public const string TerrainPath=MR2FLYBattlefieldNaturalization.Generated+"/MilitaryLogistics_CorrectedTerrain.asset";
        const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Static;
        static readonly string[] RoadNames={"MainRoad","WestFlankRoad","EastHighlandRoad","FordRoad","RiverbankRoad"};
        static readonly float[] Cores={3.3f,1.8f,1.8f,2.5f,1.8f};
        static readonly float[] Edges={5.2f,3,3,4.5f,3.2f};
        static Type Setup=>typeof(MR2FLYNaturalBattlefieldSetup);
        static T Field<T>(string name)=>(T)Setup.GetField(name,Flags).GetValue(null);
        static float Natural(float x,float z)=>(float)Setup.GetMethod("NaturalHeight",Flags).Invoke(null,new object[]{x,z});
        public static float NaturalSlope(Vector2 p)
        {
            float dx=(Natural(p.x+4,p.y)-Natural(p.x-4,p.y))/8,dz=(Natural(p.x,p.y+4)-Natural(p.x,p.y-4))/8;
            return Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz))*Mathf.Rad2Deg;
        }
        public static string Apply()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();var terrain=Terrain.activeTerrain;
            if(EditorApplication.isPlayingOrWillChangePlaymode || scene.path!="Assets/MR2FLY/Scenes/BattlefieldMission.unity" || terrain==null)
                throw new InvalidOperationException("只處理目前戰場Edit Mode。");
            EditorSceneManager.SaveScene(scene,".scratch/environment-naturalization/2026-10-29/BattlefieldMission_before_road_trench_correction.unity",true);
            var source=AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/MR2FLY/NPC/Generated/MilitaryLogistics/MilitaryTerrain.asset");
            var previous=AssetDatabase.LoadAssetAtPath<TerrainData>(MR2FLYBattlefieldWarDamage.WarTerrain);
            var data=AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainPath);
            if(data==null){data=Object.Instantiate(previous);AssetDatabase.CreateAsset(data,TerrainPath);}else EditorUtility.CopySerialized(previous,data);
            var roads=RoadNames.Select(Field<Vector2[]>).ToArray();var trench=Field<Vector2[]>("TrenchLine");var craters=Field<Vector4[]>("Craters");
            int size=data.heightmapResolution;var original=source.GetHeights(0,0,size,size);var heights=(float[,])original.Clone();
            int filled=0,smoothed=0;float maxFill=0,maxSmooth=0;
            bool Crater(Vector2 p)=>craters.Any(c=>Vector2.Distance(p,new Vector2(c.x,c.y))<c.z*1.45f);
            bool RiverOrBridge(Vector2 p)=>Mathf.Abs(p.x-MR2FLYMilitaryEnvironmentSetup.RiverX(p.y))<55 ||
                new[]{-305f,350f}.Any(z=>Mathf.Abs(p.y-z)<40 && Mathf.Abs(p.x-MR2FLYMilitaryEnvironmentSetup.RiverX(z))<75);
            for(int z=0;z<size;z++)for(int x=0;x<size;x++)
            {
                var p=Point(x,z,size);float distance=Distance(p,trench);
                if(distance>2.3f || Crater(p) || RiverOrBridge(p))continue;
                float fade=Smooth(9,12,NaturalSlope(p));if(fade==0)continue;
                float crossing=Smooth(4.5f,7,Distance(p,roads[0]));
                float add=(1-Smooth(1.2f,2.3f,distance))*2.1f*crossing*fade;
                heights[z,x]+=add/data.size.y;if(add>.01f)filled++;maxFill=Mathf.Max(maxFill,add);
            }
            var filledHeights=(float[,])heights.Clone();
            // 只平滑小尺度尖突；不重塑山勢、不填河、不碰彈坑或橋頭，保留低地戰壕。
            for(int pass=0;pass<3;pass++)
            {
                var next=(float[,])heights.Clone();
                for(int z=1;z<size-1;z++)for(int x=1;x<size-1;x++)
                {
                    var p=Point(x,z,size);
                    if(Crater(p)||RiverOrBridge(p)||Distance(p,trench)<5 || roads.Where((r,i)=>Distance(p,r)<Edges[i]+2).Any())continue;
                    float average=0;for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)average+=heights[z+dz,x+dx];average/=9;
                    if(Mathf.Abs(average-heights[z,x])*data.size.y<.30f)continue;
                    next[z,x]=Mathf.Clamp(Mathf.Lerp(heights[z,x],average,.55f),filledHeights[z,x]-.6f/data.size.y,filledHeights[z,x]+.6f/data.size.y);
                }
                heights=next;
            }
            for(int z=0;z<size;z++)for(int x=0;x<size;x++)
            {float change=Mathf.Abs(heights[z,x]-filledHeights[z,x])*data.size.y;if(change>.001f)smoothed++;maxSmooth=Mathf.Max(maxSmooth,change);}
            data.SetHeights(0,0,heights);terrain.terrainData=data;terrain.GetComponent<TerrainCollider>().terrainData=data;
            int alphaSize=data.alphamapResolution;
            var maps=(float[,,])Setup.GetMethod("BuildAlphamaps",Flags).Invoke(null,new object[]{data});
            var grassSource=source.GetAlphamaps(0,0,alphaSize,alphaSize);
            int roadPixels=0,transitionPixels=0;
            for(int z=0;z<alphaSize;z++)for(int x=0;x<alphaSize;x++)
            {
                var p=Point(x,z,alphaSize);float road=RoadMask(p,roads),battle=BattleMask(p);
                if(road<.001f && battle<.001f && !(Distance(p,trench)<5 && NaturalSlope(p)>9) && grassSource[z,x,0]>=.20f)
                    for(int l=0;l<6;l++)maps[z,x,l]=grassSource[z,x,l];
                // 填回的坡面戰壕不留下工整棕線，以相鄰自然地表混色恢復。
                if(Distance(p,trench)<4.5f && NaturalSlope(p)>9 && road<.001f)
                {
                    float[] earth={.42f,.14f,.03f,.15f,.26f,0};
                    float fade=Smooth(9,12,NaturalSlope(p))*(1-Smooth(2.3f,4.5f,Distance(p,trench)));
                    for(int l=0;l<6;l++)maps[z,x,l]=Mathf.Lerp(maps[z,x,l],earth[l],fade);
                }
                if(battle>.001f)
                {
                    float noise=Mathf.PerlinNoise((p.x+1000)*.025f,(p.y+1000)*.025f);
                    float[] target={.025f,.50f,.15f,.075f,.025f,.225f};
                    target[1]+=(noise-.5f)*.08f;target[5]-=(noise-.5f)*.08f;
                    for(int l=0;l<6;l++)maps[z,x,l]=Mathf.Lerp(maps[z,x,l],target[l],battle);
                    transitionPixels++;
                }
                if(road>.001f && !UnderRiver(data,p))
                {
                    float rut=Mathf.PerlinNoise((p.x+220)*.14f,(p.y+130)*.14f);
                    float[] target={.005f,.82f-rut*.05f,.12f+rut*.05f,.035f,.02f,0};
                    for(int l=0;l<6;l++)maps[z,x,l]=Mathf.Lerp(maps[z,x,l],target[l],road);
                    roadPixels++;
                }
            }
            data.SetAlphamaps(0,0,maps);
            // 恢復原路可讀性後，分別處理Terrain細節草與GPU草所依賴的控制圖。
            for(int layer=0;layer<data.detailPrototypes.Length;layer++)
            {
                int d=data.detailResolution;var detail=data.GetDetailLayer(0,0,d,d,layer);
                for(int z=0;z<d;z++)for(int x=0;x<d;x++)
                {var p=Point(x,z,d);float mask=Mathf.Max(RoadMask(p,roads),BattleMask(p));detail[z,x]=Mathf.RoundToInt(detail[z,x]*Mathf.Pow(1-mask,2));}
                data.SetDetailLayer(0,0,layer,detail);
            }
            var env=GameObject.Find("Environment_NaturalBattlefield").transform;
            var scorch=env.Find("Central War Damage - Smoke Fire Scorched Debris/Local Scorch Overlays - Terrain Grass Preserved");
            var burns=new List<Vector3>();int burnIndex=0;
            foreach(Transform child in scorch)
            {
                var vertices=child.GetComponent<MeshFilter>().sharedMesh.vertices;var center=vertices[0];
                float edge=1+Mathf.PerlinNoise(2+burnIndex,50)*.24f;
                burns.Add(new Vector3(center.x,center.z,(vertices[1].x-center.x)*4/edge));burnIndex++;
            }
            typeof(MR2FLYBattlefieldWarDamage).GetMethod("BurnGround",Flags).Invoke(null,new object[]{data,burns});
            int hidden=0;var trenches=env.Find("Trenches");
            foreach(Transform group in trenches)foreach(Transform piece in group)
            {
                var p=new Vector2(piece.position.x,piece.position.z);
                if(group.name!="RouteNodes" && NaturalSlope(p)>9){piece.gameObject.SetActive(false);hidden++;}
            }
            int movedTrees=0;var trees=data.treeInstances;
            for(int i=0;i<trees.Length;i++)
            {
                float nx=trees[i].position.x,nz=trees[i].position.z;
                float oldY=source.GetInterpolatedHeight(nx,nz),newY=data.GetInterpolatedHeight(nx,nz);
                if(Mathf.Abs(newY-oldY)<.02f)continue;
                var pos=trees[i].position;pos.y+=(newY-oldY)/data.size.y;trees[i].position=pos;movedTrees++;
            }
            data.SetTreeInstances(trees,false);data.SyncHeightmap();terrain.Flush();
            foreach(var grass in Object.FindObjectsByType<MR2FLYDynamicGrassRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))if(grass.AssignedTerrain==terrain)grass.RegenerateNow();
            EditorUtility.SetDirty(data);AssetDatabase.SaveAssetIfDirty(data);Physics.SyncTransforms();
            int baked=0;foreach(var surface in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None).Where(s=>s.isActiveAndEnabled))
            {surface.BuildNavMesh();MR2FLYBattlefieldVehicleSetup.SaveNavMesh(surface,MR2FLYBattlefieldNaturalization.Generated+"/Navigation/"+baked+"_Agent"+surface.agentTypeID+".asset");EditorUtility.SetDirty(surface);baked++;}
            float craterError=0;
            for(int z=0;z<size;z++)for(int x=0;x<size;x++)if(Crater(Point(x,z,size)))craterError=Mathf.Max(craterError,Mathf.Abs(heights[z,x]-original[z,x])*data.size.y);
            if(craterError!=0)throw new InvalidOperationException("彈坑保護區高度有變更");
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);
            string report="PASS 原五條路網恢復；不繪製粗車隊泥帶\n道路地表像素="+roadPixels+"；中央漸變像素="+transitionPixels+
                "\n坡面戰壕回填格點="+filled+"，最大回填="+maxFill.ToString("F3")+"m\n局部尖突平滑格點="+smoothed+"，最大平滑="+maxSmooth.ToString("F3")+
                "m\n停用不合理坡面戰壕擺件="+hidden+"（原物件保留可還原）\n樹木僅貼地Y更新="+movedTrees+"，數量／XZ不變\n8個彈坑保護區最大高度差="+craterError+
                "\n導航副本重烘焙="+baked+"；仍需道路採樣、坡面戰壕及PlayMode回歸。";
            File.WriteAllText("Logs/EnvironmentNaturalization-GroundCorrection.txt",report);return report;
        }
        public static bool UnderRiver(TerrainData data,Vector2 p)=>Mathf.Abs(p.x-MR2FLYMilitaryEnvironmentSetup.RiverX(p.y))<24 && data.GetInterpolatedHeight((p.x+700)/1400,(p.y+700)/1400)<Mathf.Lerp(7,17,Mathf.InverseLerp(-700,700,p.y))+.45f;
        static Vector2 Point(int x,int z,int size)=>new Vector2(x/(float)(size-1)*1400-700,z/(float)(size-1)*1400-700);
        static float BattleMask(Vector2 p)
        {
            float distance=new Vector2((p.x+65)/225,(p.y-25)/240).magnitude;
            float irregular=(Mathf.PerlinNoise((p.x+800)*.012f,(p.y+800)*.012f)-.5f)*.24f;
            return 1-Smooth(.28f,1.1f,distance+irregular);
        }
        static float RoadMask(Vector2 p,Vector2[][] roads)
        {float mask=0;for(int i=0;i<roads.Length;i++)mask=Mathf.Max(mask,1-Smooth(Cores[i],Edges[i],Distance(p,roads[i])));return mask;}
        static float Smooth(float low,float high,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(low,high,value));
        static float Distance(Vector2 p,Vector2[] points)
        {float d=float.PositiveInfinity;for(int i=1;i<points.Length;i++){var a=points[i-1];var ab=points[i]-a;if(ab.sqrMagnitude>.001f)d=Mathf.Min(d,Vector2.Distance(p,a+ab*Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude)));}return d;}
    }
}
#endif
