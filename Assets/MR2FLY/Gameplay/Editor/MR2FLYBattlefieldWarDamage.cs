#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using MR2FLY.NPC.Editor;
using Object = UnityEngine.Object;

namespace MR2FLY.Editor
{
    // 只編排中央交戰區；不改Terrain高度／草地混色、AI行為、任務或共享素材。
    public static class MR2FLYBattlefieldWarDamage
    {
        const string Folder = MR2FLYBattlefieldNaturalization.Generated + "/WarDamage";
        const string RootName = "Central War Damage - Smoke Fire Scorched Debris";
        const string ScenePath = "Assets/MR2FLY/Scenes/BattlefieldMission.unity";
        const string GrassTerrain = MR2FLYBattlefieldNaturalization.Generated + "/MilitaryLogistics_NaturalTerrain.asset";
        public const string WarTerrain = Folder + "/MilitaryLogistics_WarzoneTerrain.asset";
        static readonly Vector2[] Sites =
        {
            new Vector2(-220,-120), new Vector2(-90,-30), new Vector2(35,60),
            new Vector2(-170,120), new Vector2(-35,215), new Vector2(90,-170),
            new Vector2(-270,245), new Vector2(65,245), new Vector2(-310,-10),
            new Vector2(-120,-235), new Vector2(0,-120), new Vector2(-235,40)
        };

        public static string Apply()
        {
            Scene scene = SceneManager.GetActiveScene();
            Terrain terrain = Terrain.activeTerrain;
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath || terrain == null ||
                (AssetDatabase.GetAssetPath(terrain.terrainData) != GrassTerrain && AssetDatabase.GetAssetPath(terrain.terrainData) != WarTerrain))
                throw new InvalidOperationException("只允許在本輪戰場的Edit Mode編排中央戰損。");
            Shader smokeShader = Shader.Find("Mirza Beig/GPU Fog (URP)");
            if (smokeShader == null || ShaderUtil.GetShaderMessages(smokeShader).Any(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error))
                throw new InvalidOperationException("開源URP煙霧Shader尚未通過編譯。");
            const string backup = ".scratch/environment-naturalization/2026-10-29/BattlefieldMission_before_war_damage_clean.unity";
            if (!File.Exists(backup)) EditorSceneManager.SaveScene(scene, backup, true);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder(MR2FLYBattlefieldNaturalization.Generated, "WarDamage");
            // 戰火地表獨立成第三份；完整保草版Terrain不被覆寫，重跑也不累積燒灼。
            var grassData=AssetDatabase.LoadAssetAtPath<TerrainData>(GrassTerrain);
            var warData=AssetDatabase.LoadAssetAtPath<TerrainData>(WarTerrain);
            if(warData==null){warData=Object.Instantiate(grassData);AssetDatabase.CreateAsset(warData,WarTerrain);}
            else EditorUtility.CopySerialized(grassData,warData);
            terrain.terrainData=warData;terrain.GetComponent<TerrainCollider>().terrainData=warData;
            Transform environment = GameObject.Find("Environment_NaturalBattlefield").transform;
            Transform previous = environment.Find(RootName);
            if (previous != null) Object.DestroyImmediate(previous.gameObject);
            Transform root = Child(environment, RootName);
            Transform old = environment.Find("BattlefieldVFX");
            foreach (string name in new[] { "Smoke", "Fire" })
                if (old != null && old.Find(name) != null) old.Find(name).gameObject.SetActive(false);
            // 另一輪舊擴充的山坡／營地煙火也停用；只碰無碰撞的粒子根，不移除布景。
            foreach(var group in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(t=>t.gameObject.scene==scene && t.name=="Battlefield Damage Expansion"))
                foreach(Transform effect in group)
                    if((effect.name.StartsWith("Burning Wreckage") || effect.name.StartsWith("Heavy Smoke")) &&
                        effect.GetComponentsInChildren<ParticleSystem>(true).Length>0 && effect.GetComponentsInChildren<Collider>(true).Length==0)
                        effect.gameObject.SetActive(false);
            Transform fires = Child(root, "Localized Burning Wreckage");
            Transform plumes = Child(root, "Wind Driven Smoke Columns");
            Transform haze = Child(root, "Low Drifting Residual Smoke");
            Transform wrecks = Child(root, "Charred Fragments - Physical Colliders");
            Transform scorches = Child(root, "Local Scorch Overlays - Terrain Grass Preserved");
            var roadMethod = typeof(MR2FLYBattlefieldNaturalization).GetMethod("ReadRoads", BindingFlags.NonPublic | BindingFlags.Static);
            var roads = ((IEnumerable)roadMethod.Invoke(null, null)).Cast<object>()
                .Select(r => (Vector2[])r.GetType().GetField("points").GetValue(r)).ToArray();
            var random = new System.Random(291026);
            Material blackSmoke = SmokeMaterial("Dark Burning Smoke", smokeShader, new Color(.12f,.125f,.13f,1));
            Material graySmoke = SmokeMaterial("Residual Gray Smoke", smokeShader, new Color(.31f,.32f,.32f,1));
            Material scorch = TransparentMaterial("Soft Charred Ground", new Color(.035f,.025f,.018f,.92f));
            var fireMaterials = new Dictionary<string, Material>();
            var charMaterials = new Dictionary<string, Material>();
            var rows = new List<string>();
            var burnAreas=new List<Vector3>();
            int fragments = 0, fireSystems = 0;
            for (int i = 0; i < Sites.Length; i++)
            {
                Vector2 p = ClearSite(Sites[i], roads, terrain);
                bool major = i < 8;
                float radius = major ? Range(random, 7f, 11f) : Range(random, 3.5f, 5.5f);
                Scorch(scorches, terrain, p, radius, i, scorch, random);
                burnAreas.Add(new Vector3(p.x,p.y,radius));
                Transform site = Child(fires, (major ? "Burning wreck " : "Smouldering debris ") + (i + 1).ToString("00"));
                site.position = Ground(terrain, p) + Vector3.up * .12f;
                float scale = major ? Range(random, 1.8f, 3.0f) : Range(random, .65f, 1.15f);
                fireSystems += Fire(site, major, scale, i, fireMaterials);
                if(i==0 || i==2 || i==4)site.GetChild(0).localPosition=new Vector3(-2.7f,.6f,0);
                Smoke(plumes, "Smoke column " + (i + 1).ToString("00"), Ground(terrain,p) + Vector3.up * (major ? 2.4f : .7f),
                    major ? blackSmoke : graySmoke, i, major, false);
                for (int j = 0; j < (major ? 5 : 3); j++)
                {
                    Vector2 offset = new Vector2(Range(random,-radius*.55f,radius*.55f), Range(random,-radius*.55f,radius*.55f));
                    Debris(wrecks, terrain, p + offset, i*5+j, random, charMaterials);
                    fragments++;
                }
                if(i==0 || i==2 || i==4) Wreck(wrecks,terrain,p,i,charMaterials);
                if (i == 1 || i == 3 || i == 6)
                {
                    var light = Child(site,"Local warm fire light").gameObject.AddComponent<Light>();
                    light.type = LightType.Point; light.color = new Color(1,.29f,.055f); light.intensity = 2.4f;
                    light.range = 11f; light.shadows = LightShadows.None; light.transform.localPosition = Vector3.up * 1.3f;
                }
                rows.Add("火點"+(i+1)+" 中心="+p+" 局部焦黑半徑="+radius.ToString("F1")+"m");
            }
            for (int i=0;i<3;i++)
            {
                Vector2 p=Sites[i*3+1]+new Vector2(18,-16);
                Smoke(haze,"Low residual smoke "+(i+1),Ground(terrain,p)+Vector3.up*1.2f,graySmoke,70+i,false,true);
            }
            int burnedPixels=BurnGround(warData,burnAreas);
            EditorUtility.SetDirty(warData);AssetDatabase.SaveAssetIfDirty(warData);
            foreach(var grass in Object.FindObjectsByType<MR2FLYDynamicGrassRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(grass.AssignedTerrain==terrain)grass.RegenerateNow();
            Physics.SyncTransforms();
            int baked = 0;
            foreach (var surface in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None).Where(s=>s.isActiveAndEnabled))
            {
                surface.BuildNavMesh();
                MR2FLYBattlefieldVehicleSetup.SaveNavMesh(surface, MR2FLYBattlefieldNaturalization.Generated + "/Navigation/"+baked+"_Agent"+surface.agentTypeID+".asset");
                EditorUtility.SetDirty(surface); baked++;
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            string report="PASS 中央戰損布置已套用，待實際畫面與回歸\n12處局部火堆／殘骸、12道主次煙柱、3層低處漂煙\n粒子火系統="+fireSystems+
                "\n焦黑實體碎片="+fragments+"；新增靜態燒毀車體=3（原17台功能車不動）\n局部燒灼像素="+burnedPixels+
                "／"+(warData.alphamapResolution*warData.alphamapResolution)+"，其餘保草版混色不變。\n導航副本重烘焙="+baked+
                "\n舊Smoke／Fire群組停用保留；Dust未改。\nTerrain高度、完整保草副本、原森林營地與人車路點不改。\n"+string.Join("\n",rows);
            File.WriteAllText("Logs/EnvironmentNaturalization-WarDamage.txt",report);
            return report;
        }

        static Vector2 ClearSite(Vector2 original, Vector2[][] roads, Terrain terrain)
        {
            for(int attempt=0;attempt<80;attempt++)
            {
                float angle=attempt*2.39996f, radius=attempt==0?0:4+Mathf.Sqrt(attempt)*5;
                Vector2 p=original+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                if(roads.Any(r=>Distance(p,r)<25) || MR2FLYCampExpansionSetup.Camps.Any(c=>Vector2.Distance(p,new Vector2(c.x,c.z))<110))continue;
                if(terrain.terrainData.GetSteepness((p.x+700)/1400,(p.y+700)/1400)>20)continue;
                return p;
            }
            throw new InvalidOperationException("火點找不到避開道路與營地的位置："+original);
        }

        static Material SmokeMaterial(string name,Shader shader,Color tint)
        {
            Material m=LoadMaterial(name,shader); m.SetColor("_Albedo",tint);
            m.SetFloat("_SimpleNoiseScale",5);m.SetFloat("_SimplexNoiseScale",3.6f);m.SetFloat("_VoronoiScale",4);
            m.SetFloat("_SimpleNoiseAmount",.22f);m.SetFloat("_SimplexNoiseAmount",.55f);m.SetFloat("_VoronoiNoiseAmount",.35f);
            m.SetFloat("_CombinedNoiseRemap",.10f);m.SetFloat("_SurfaceDepthFade",2.8f);
            m.SetFloat("_CameraDepthFadeRange",3.5f);m.SetFloat("_CameraDepthFadeOffset",.2f);
            m.SetVector("_SimpleNoiseAnimation",new Vector4(.018f,.025f,0,0));
            m.SetVector("_SimplexNoiseAnimation",new Vector4(.01f,.025f,.10f,0));
            m.SetVector("_VoronoiNoiseAnimation",new Vector4(.008f,.015f,.12f,0));
            m.SetShaderPassEnabled("ShadowCaster",false);m.SetShaderPassEnabled("DepthOnly",false);EditorUtility.SetDirty(m);return m;
        }
        static void Smoke(Transform parent,string name,Vector3 position,Material material,int index,bool major,bool low)
        {
            Transform t=Child(parent,name);t.position=position;var ps=t.gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=true;main.prewarm=true;main.startDelay=0;
            main.simulationSpace=ParticleSystemSimulationSpace.World;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            main.startLifetime=new ParticleSystem.MinMaxCurve(low?17:major?16:10,low?25:major?24:17);
            main.startSpeed=0;main.startSize=new ParticleSystem.MinMaxCurve(low?13:major?5:3,low?22:major?9:5);
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);main.startColor=Color.white;
            main.maxParticles=low?32:major?80:44;
            ps.useAutoRandomSeed=false;ps.randomSeed=(uint)(80029+index*91);
            var emission=ps.emission;emission.rateOverTime=low?.65f:major?2.8f:1.6f;
            var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Circle;shape.radius=low?18:major?2.3f:1.2f;
            shape.rotation=new Vector3(90,0,0);
            var velocity=ps.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.World;
            velocity.x=new ParticleSystem.MinMaxCurve(.65f,1.15f);velocity.z=new ParticleSystem.MinMaxCurve(.18f,.4f);
            velocity.y=new ParticleSystem.MinMaxCurve(low?.05f:major?1.35f:.6f,low?.14f:major?2.1f:1.1f);
            var noise=ps.noise;noise.enabled=true;noise.strength=low?.22f:.42f;noise.frequency=.09f;noise.scrollSpeed=.15f;
            var size=ps.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.65f,1,low?1.7f:3.2f));
            var colors=ps.colorOverLifetime;colors.enabled=true;var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(new Color(.55f,.52f,.48f),0),new GradientColorKey(Color.white,.65f)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(low?.22f:.82f,.10f),new GradientAlphaKey(low?.13f:.58f,.55f),new GradientAlphaKey(0,1)});
            colors.color=gradient;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.sortMode=ParticleSystemSortMode.Distance;renderer.maxParticleSize=1;
            renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>{ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Normal,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV,ParticleSystemVertexStream.StableRandomX});
        }
        static int Fire(Transform parent,bool major,float scale,int index,Dictionary<string,Material> materials)
        {
            string file=major?"WFX_Fire Natural Broad (No Smoke)":"WFX_Fire Natural (No Smoke)";
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/JMO Assets/WarFX/_Effects/Fire/No Smoke/"+file+".prefab");
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.transform.SetParent(parent,false);go.transform.localScale*=scale;
            foreach(var b in go.GetComponentsInChildren<MonoBehaviour>(true))if(b!=null)Object.DestroyImmediate(b);
            foreach(var l in go.GetComponentsInChildren<Light>(true))Object.DestroyImmediate(l);
            foreach(var a in go.GetComponentsInChildren<AudioSource>(true))Object.DestroyImmediate(a);
            int count=0;
            var converter=typeof(MR2FLYBattlefieldAtmosphereSetup).GetMethod("ConvertParticleMaterial",BindingFlags.NonPublic|BindingFlags.Static);
            foreach(var p in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=p.main;
                bool spark=p.name.IndexOf("spark",StringComparison.OrdinalIgnoreCase)>=0;
                main.loop=true;main.playOnAwake=true;main.prewarm=true;main.startDelay=0;
                main.stopAction=ParticleSystemStopAction.None;main.maxParticles=spark?32:88;
                main.simulationSpace=ParticleSystemSimulationSpace.Local;
                var emission=p.emission;emission.SetBursts(Array.Empty<ParticleSystem.Burst>());emission.rateOverTime=spark?4:major?22:12;
                var collision=p.collision;collision.enabled=false;
                p.useAutoRandomSeed=false;p.randomSeed=(uint)(96001+index*30+count);
                var renderer=p.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterials=renderer.sharedMaterials.Where(m=>m!=null).Select(m=>(Material)converter.Invoke(null,new object[]{m,true,Folder,materials})).ToArray();
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                count++;
            }
            return count;
        }
        static void Debris(Transform parent,Terrain terrain,Vector2 p,int index,System.Random random,Dictionary<string,Material> materials)
        {
            string[] names={"Assets/MR2FLY/Environment/NaturalProps/Prefabs/Log_02","Assets/MR2FLY/Environment/NaturalProps/Prefabs/Log_04","KenneyCar_debris-door","KenneyCar_debris-bumper","KenneyCar_debris-plate-a"};   // 圓木改用自製天然素材
            string pick=names[index%names.Length];var source=AssetDatabase.LoadAssetAtPath<GameObject>((pick.StartsWith("Assets/")?pick:"Assets/MR2FLY/Environment/NaturalBattlefieldV2/Prefabs/"+pick)+".prefab");
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.name="Charred fragment "+(index+1);go.transform.SetParent(parent,false);
            go.transform.rotation=Quaternion.Euler(Range(random,-18,18),Range(random,0,360),Range(random,-16,16));
            Bounds b=MR2FLYMilitaryFleetSetup.BoundsOf(go);go.transform.localScale*=Range(random,1.4f,4.2f)/Mathf.Max(b.size.x,b.size.y,b.size.z);
            b=MR2FLYMilitaryFleetSetup.BoundsOf(go);go.transform.position+=new Vector3(p.x-b.center.x,Ground(terrain,p).y-b.min.y-.05f,p.y-b.center.z);
            CharredRenderers(go,materials);
            if(go.GetComponentsInChildren<Collider>().Length==0)
            {
                b=MR2FLYMilitaryFleetSetup.BoundsOf(go);var box=go.AddComponent<BoxCollider>();box.center=go.transform.InverseTransformPoint(b.center);
                box.size=Vector3.Scale(b.size,new Vector3(1/go.transform.lossyScale.x,1/go.transform.lossyScale.y,1/go.transform.lossyScale.z));
            }
            var modifier=go.GetComponent<NavMeshModifier>()??go.AddComponent<NavMeshModifier>();modifier.overrideArea=true;modifier.area=1;
        }
        static void CharredRenderers(GameObject go,Dictionary<string,Material> materials)
        {
            foreach(var renderer in go.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials=renderer.sharedMaterials.Select(sourceMaterial=>
                {
                    string key=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sourceMaterial));
                    if(!materials.TryGetValue(key,out var m))
                    {
                        string path=Folder+"/Charred_"+key+".mat";m=AssetDatabase.LoadAssetAtPath<Material>(path);
                        if(m==null){m=new Material(sourceMaterial);AssetDatabase.CreateAsset(m,path);}
                        m.SetColor("_BaseColor",new Color(.34f,.30f,.26f));m.SetFloat("_Smoothness",.06f);EditorUtility.SetDirty(m);materials.Add(key,m);
                    }
                    return m;
                }).ToArray();
        }
        static void Wreck(Transform parent,Terrain terrain,Vector2 p,int index,Dictionary<string,Material> materials)
        {
            string model=index==0?"T_28_85":index==2?"Ha_Go":"Hotchkiss_H35";
            var factory=typeof(MR2FLYMilitaryFleetSetup).GetMethod("Visual",BindingFlags.NonPublic|BindingFlags.Static);
            var go=(GameObject)factory.Invoke(null,new object[]{model,parent});go.name="Static burned wreck - "+model;
            go.transform.rotation=Quaternion.Euler(index==2?9:-5,index*41+23,index==0?14:-8);
            Bounds b=MR2FLYMilitaryFleetSetup.BoundsOf(go);
            go.transform.position+=new Vector3(p.x-b.center.x,Ground(terrain,p).y-b.min.y-.6f,p.y-b.center.z);
            CharredRenderers(go,materials);var modifier=go.AddComponent<NavMeshModifier>();modifier.overrideArea=true;modifier.area=1;
        }
        static int BurnGround(TerrainData data,List<Vector3> areas)
        {
            int size=data.alphamapResolution,count=0;var maps=data.GetAlphamaps(0,0,size,size);
            for(int z=0;z<size;z++)for(int x=0;x<size;x++)
            {
                float wx=x/(float)(size-1)*1400-700,wz=z/(float)(size-1)*1400-700,mask=0;
                foreach(var area in areas)
                {
                    float dx=(wx-area.x)/area.z,dz=(wz-area.y)/(area.z*.72f);
                    float distance=Mathf.Sqrt(dx*dx+dz*dz);
                    mask=Mathf.Max(mask,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.48f,1,distance)));
                }
                if(mask<.001f)continue;
                float[] burnt={0,.08f,.12f,.05f,0,.75f};
                for(int layer=0;layer<6;layer++)maps[z,x,layer]=Mathf.Lerp(maps[z,x,layer],burnt[layer],mask);
                count++;
            }
            data.SetAlphamaps(0,0,maps);
            // Terrain細節草是另一份密度圖，也只清火點腳下，否則底下仍會冒出完整綠草。
            int detailSize=data.detailResolution;
            for(int layer=0;layer<data.detailPrototypes.Length;layer++)
            {
                int[,] details=data.GetDetailLayer(0,0,detailSize,detailSize,layer);
                for(int z=0;z<detailSize;z++)for(int x=0;x<detailSize;x++)
                {
                    float wx=x/(float)(detailSize-1)*1400-700,wz=z/(float)(detailSize-1)*1400-700;
                    foreach(var area in areas)
                    {
                        float dx=(wx-area.x)/area.z,dz=(wz-area.y)/(area.z*.72f);
                        if(dx*dx+dz*dz<.74f*.74f){details[z,x]=0;break;}
                    }
                }
                data.SetDetailLayer(0,0,layer,details);
            }
            return count;
        }
        static void Scorch(Transform parent,Terrain terrain,Vector2 p,float radius,int index,Material material,System.Random random)
        {
            const int segments=48,rings=4;var vertices=new Vector3[1+segments*rings];var colors=new Color[vertices.Length];var tris=new List<int>();
            vertices[0]=Ground(terrain,p)+Vector3.up*.045f;colors[0]=Color.white;
            for(int ring=0;ring<rings;ring++)for(int j=0;j<segments;j++)
            {
                float angle=j*Mathf.PI*2/segments,r=(ring+1)/(float)rings;
                float edge=1+Mathf.PerlinNoise(Mathf.Cos(angle)*2+index,Mathf.Sin(angle)*2+50)*.24f;
                Vector2 point=p+new Vector2(Mathf.Cos(angle)*radius*r*edge,Mathf.Sin(angle)*radius*r*.72f*edge);
                int v=1+ring*segments+j;vertices[v]=Ground(terrain,point)+Vector3.up*.045f;
                colors[v]=new Color(1,1,1,ring==3?0:ring==2?.35f:.86f);
                int next=1+ring*segments+(j+1)%segments;
                if(ring==0){tris.Add(0);tris.Add(next);tris.Add(v);}else
                {int prev=v-segments,prevNext=next-segments;tris.Add(prev);tris.Add(next);tris.Add(v);tris.Add(prev);tris.Add(prevNext);tris.Add(next);}
            }
            var mesh=new Mesh{name="Soft irregular scorch "+index};mesh.vertices=vertices;mesh.colors=colors;mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            string path=Folder+"/Scorch_"+index+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(old==null)AssetDatabase.CreateAsset(mesh,path);else{EditorUtility.CopySerialized(mesh,old);Object.DestroyImmediate(mesh);mesh=old;EditorUtility.SetDirty(mesh);}
            var t=Child(parent,"Local burnt ground "+(index+1));t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=t.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
        }
        static Material TransparentMaterial(string name,Color color)
        {
            Material m=LoadMaterial(name,Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetColor("_BaseColor",color);m.SetFloat("_Surface",1);m.SetFloat("_Blend",0);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=(int)RenderQueue.Transparent;EditorUtility.SetDirty(m);return m;
        }
        static Material LoadMaterial(string name,Shader shader)
        {
            string path=Folder+"/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m==null){m=new Material(shader){name=name};AssetDatabase.CreateAsset(m,path);}m.shader=shader;return m;
        }
        static Transform Child(Transform parent,string name){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static Vector3 Ground(Terrain terrain,Vector2 p){var v=new Vector3(p.x,0,p.y);v.y=terrain.SampleHeight(v)+terrain.transform.position.y;return v;}
        static float Range(System.Random random,float low,float high)=>Mathf.Lerp(low,high,(float)random.NextDouble());
        static float Distance(Vector2 p,Vector2[] points)
        {
            float d=float.PositiveInfinity;
            for(int i=1;i<points.Length;i++){Vector2 ab=points[i]-points[i-1];if(ab.sqrMagnitude<.001f)continue;d=Mathf.Min(d,Vector2.Distance(p,points[i-1]+ab*Mathf.Clamp01(Vector2.Dot(p-points[i-1],ab)/ab.sqrMagnitude)));}return d;
        }
    }
}
#endif
