#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MR2FLY.Editor
{
    /// <summary>為自然戰場補上集中配置的營地、野戰工事與戰損物，不改動無人機功能。</summary>
    public static class MR2FLYBattlefieldStructures
    {
        private const string SourceRoot = "Assets/MR2FLY/Environment/SourceAssets/";
        private const string LitPath = "Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader";
        private static readonly string[] LandmarkPaths =
        {
            "SupplyCamp", "SouthEntrance", "NorthOutpost", "ObservationPost",
            "DefensivePositions/Sandbags", "DefensivePositions/WoodenWalls", "DefensivePositions/Bunkers",
            "Battlefield/Debris", "Battlefield/Barricades", "Forest/AbandonedSupplies"
        };

        public static void Build(Scene scene, Terrain terrain, Transform environment, string generatedFolder)
        {
            if (!scene.IsValid() || terrain == null || environment == null)
                throw new ArgumentException("建立戰場工事需要有效場景、Terrain 與環境根節點。");
            EnsureFolders(generatedFolder);
            Builder builder = new Builder(scene, terrain, environment, generatedFolder);
            builder.Build();
            AssetDatabase.SaveAssets();
        }

        /// <summary>回傳底部為零、XZ 置中、最長邊為一公尺的可重用 URP Prefab。</summary>
        public static GameObject GetOrCreateKenneyPrefab(string kit, string model, string generatedFolder)
        {
            EnsureFolders(generatedFolder);
            string path = generatedFolder + "/Prefabs/" + kit + "_" + model + ".prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null)
            {
                if (kit == "KenneyNature")
                    foreach (Renderer renderer in existing.GetComponentsInChildren<Renderer>(true))
                        foreach (Material material in renderer.sharedMaterials)
                        {
                            material.SetColor("_BaseColor", NaturalFoliageColor(model, material.name));
                            EditorUtility.SetDirty(material);
                        }
                return existing;
            }
            string sourcePath = SourceRoot + kit + "/Models/" + model + ".fbx";
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null)
                throw new FileNotFoundException("缺少已授權的 Kenney 來源模型。", sourcePath);
            GameObject root = new GameObject(kit + " " + model);
            try
            {
                GameObject visual = UnityEngine.Object.Instantiate(source, root.transform);
                visual.name = model;
                foreach (Collider collider in visual.GetComponentsInChildren<Collider>(true))
                    UnityEngine.Object.DestroyImmediate(collider);
                foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int index = 0; index < materials.Length; index++)
                        materials[index] = SourceMaterial(kit, model, materials[index], generatedFolder);
                    renderer.sharedMaterials = materials;
                }
                Bounds bounds = RendererBounds(root);
                float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (size < 0.0001f)
                    throw new InvalidOperationException("來源模型沒有有效的 Renderer bounds：" + sourcePath);
                visual.transform.localScale /= size;
                bounds = RendererBounds(root);
                visual.transform.localPosition -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                bool foliage = kit == "KenneyNature" || model.StartsWith("tree-", StringComparison.Ordinal);
                if (!foliage && !model.StartsWith("debris-", StringComparison.Ordinal) && !model.StartsWith("bedroll", StringComparison.Ordinal))
                {
                    bounds = RendererBounds(root);
                    BoxCollider collider = root.AddComponent<BoxCollider>();
                    collider.center = bounds.center;
                    collider.size = bounds.size;
                }
                return SavePrefab(root, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        public static void Validate(Transform environment, List<string> errors)
        {
            if (environment == null)
            {
                errors.Add("自然戰場環境根節點不存在。");
                return;
            }
            foreach (string path in LandmarkPaths)
            {
                Transform landmark = environment.Find(path);
                if (landmark == null || landmark.GetComponentsInChildren<Renderer>(true).Length == 0)
                    errors.Add("戰場地標缺少可見模型：" + path);
            }
            Transform camp = environment.Find("SupplyCamp");
            int tents = 0;
            int commands = 0;
            if (camp != null)
                foreach (Transform child in camp)
                {
                    if (child.name.StartsWith("Tent ", StringComparison.Ordinal)) tents++;
                    if (child.name == "Command Tent") commands++;
                }
            if (tents != 5 || commands != 1)
                errors.Add($"補給營地應有 5 座普通帳篷及 1 座指揮帳篷，目前為 {tents}/{commands}。");
            foreach (string path in LandmarkPaths)
            {
                Transform landmark = environment.Find(path);
                if (landmark == null) continue;
                foreach (Renderer renderer in landmark.GetComponentsInChildren<Renderer>(true))
                {
                    if (!PrefabUtility.IsPartOfPrefabInstance(renderer))
                        errors.Add("戰場重複道具未連結 Prefab：" + renderer.name);
                    foreach (Material material in renderer.sharedMaterials)
                        if (material == null || material.shader == null ||
                            material.shader.name != "Universal Render Pipeline/Lit" || !material.enableInstancing)
                            errors.Add("工事材質不是有效的 URP Instancing 材質：" + renderer.name);
                }
            }
            Transform south = environment.Find("SouthEntrance");
            if (south != null)
                foreach (Collider collider in south.GetComponentsInChildren<Collider>(true))
                    if (collider.bounds.min.x < -11f && collider.bounds.max.x > -19f &&
                        collider.bounds.min.z < -632f && collider.bounds.max.z > -648f)
                        errors.Add("南入口八公尺通道遭到工事碰撞遮擋：" + collider.name);
            foreach (string path in new[] { "SouthEntrance", "NorthOutpost", "ObservationPost" })
            {
                Transform landmark = environment.Find(path);
                if (landmark != null && landmark.GetComponentsInChildren<Collider>(true).Length == 0)
                    errors.Add("可飛近的戰術地標沒有碰撞：" + path);
            }
        }

        private sealed class Builder
        {
            private readonly Scene scene;
            private readonly Terrain terrain;
            private readonly Transform environment;
            private readonly string folder;
            private readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
            private readonly Material wood, canvas, sand, metal, dark, banner;

            public Builder(Scene scene, Terrain terrain, Transform environment, string folder)
            {
                this.scene = scene;
                this.terrain = terrain;
                this.environment = environment;
                this.folder = folder;
                wood = MaterialAsset(folder, "Structures_WeatheredWood", new Color(0.25f, 0.20f, 0.135f));
                canvas = MaterialAsset(folder, "Structures_OliveCanvas", new Color(0.34f, 0.345f, 0.23f));
                sand = MaterialAsset(folder, "Structures_Burlap", new Color(0.46f, 0.405f, 0.28f));
                canvas.SetFloat("_Cull", 0f);
                canvas.doubleSidedGI = true;
                metal = MaterialAsset(folder, "Structures_FieldMetal", new Color(0.22f, 0.25f, 0.20f), 0.25f);
                dark = MaterialAsset(folder, "Structures_Charred", new Color(0.095f, 0.085f, 0.065f));
                banner = MaterialAsset(folder, "Structures_MutedFlag", new Color(0.32f, 0.12f, 0.075f));
            }

            public void Build()
            {
                prefabs["tower"] = Tower();
                prefabs["sandbag"] = Sandbag();
                prefabs["wall"] = SandbagWall();
                prefabs["fence"] = WoodenWall();
                prefabs["bunker"] = Bunker();
                prefabs["flag"] = Flag();
                prefabs["tent"] = Tent(false);
                prefabs["command"] = Tent(true);
                prefabs["barricade"] = Barricade();
                Camp();
                Entrance();
                Outposts();
                Defenses();
                Damage();
                ForestSupplies();
            }

            private void Camp()
            {
                Transform camp = ReplaceGroup(environment, "SupplyCamp");
                Vector2[] positions = { new Vector2(-130,-530), new Vector2(-113,-535), new Vector2(-143,-510),
                    new Vector2(-137,-490), new Vector2(-103,-485) };
                float[] rotations = { 20f, -12f, 85f, 110f, 175f };
                for (int index = 0; index < positions.Length; index++)
                {
                    Vector2 p = positions[index];
                    Place(camp, "tent", $"Tent {index+1:00}", p.x, p.y, rotations[index]);
                    Source(camp, "bedroll-frame", $"Bedroll {index+1:00}", p.x + 1.4f, p.y - 1f, 2.05f, rotations[index]);
                }
                Place(camp, "command", "Command Tent", -109f, -461f, 172f);
                Place(camp, "flag", "Camp Flag", -97f, -467f, 25f);
                SupplyStack(camp, -81f, -512f, 7);
                Source(camp, "workbench", "Supply Workbench", -87f, -494f, 2.1f, 80f);
                Source(camp, "resource-wood", "Firewood Stack", -128f, -475f, 2.2f, 20f);
                Source(camp, "campfire-pit", "Campfire Pit", -116f, -501f, 2.2f, 0f);
                Source(camp, "bucket", "Camp Water Bucket", -119f, -500f, 0.5f, 45f);
                Source(camp, "barrel", "Water Barrel", -85f, -491f, 1.05f, 0f);
                Source(camp, "box-open", "Open Rations Box", -91f, -496f, 0.9f, 12f);
                Vehicle(camp, "Supply Truck", -77f, -531f, 165f, false);
                Place(camp, "fence", "Camp Windbreak 01", -152f, -500f, 0f);
                Place(camp, "fence", "Camp Windbreak 02", -151f, -508f, 0f);
                Place(camp, "wall", "Camp Sandbag Position", -143f, -538f, 18f);
            }

            private void Entrance()
            {
                Transform south = ReplaceGroup(environment, "SouthEntrance");
                Place(south, "tower", "West Gate Watchtower", -30f, -640f, 0f);
                Place(south, "tower", "East Gate Watchtower", 1f, -640f, 180f);
                Place(south, "flag", "West Gate Flag", -24f, -640f, 0f);
                Place(south, "flag", "East Gate Flag", -5f, -640f, 0f);
                Place(south, "wall", "West Gate Sandbags", -27f, -649f, 0f);
                Place(south, "wall", "East Gate Sandbags", -3f, -649f, 0f);
                Place(south, "fence", "West Gate Fence", -38f, -640f, 90f);
                Place(south, "fence", "East Gate Fence", 9f, -640f, 90f);
                // 路心 x=-15；x=-19 至 -11 不放任何門板、橫桿或碰撞。
            }

            private void Outposts()
            {
                Transform north = ReplaceGroup(environment, "NorthOutpost");
                Place(north, "tower", "North Observation Tower", -120f, 475f, 180f);
                Place(north, "bunker", "North Timber Shelter", -139f, 467f, 180f);
                Place(north, "wall", "North Forward Sandbags", -125f, 457f, 12f);
                Place(north, "wall", "North Flank Sandbags", -106f, 470f, 95f);
                Place(north, "flag", "North Signal Flag", -111f, 479f, 0f);
                for (int index=0; index<4; index++)
                    Place(north, "fence", $"North Palisade {index+1:00}", -149f+index*7.4f, 489f, 90f);
                SupplyStack(north, -143f, 478f, 4);
                Transform east = ReplaceGroup(environment, "ObservationPost");
                Place(east, "tower", "East Valley Observation Tower", 465f, 145f, -90f);
                Place(east, "flag", "East Signal Flag", 473f, 147f, 0f);
                Place(east, "wall", "East Ridge Sandbags", 455f, 143f, 90f);
                Place(east, "fence", "East Rear Fence", 474f, 155f, 0f);
                Source(east, "box-large", "Observation Equipment Crate", 470f, 150f, 1.1f, 10f);
                Source(east, "bedroll-packed", "Observer Bedroll", 471f, 152f, 0.9f, -12f);
            }

            private void Defenses()
            {
                Transform root = ReplaceGroup(environment, "DefensivePositions");
                Transform bags = Child(root, "Sandbags");
                Transform walls = Child(root, "WoodenWalls");
                Transform shelters = Child(root, "Bunkers");
                Vector3[] points = { new Vector3(-230,15,125), new Vector3(-194,25,196), new Vector3(-102,25,265),
                    new Vector3(26,20,316), new Vector3(130,15,350), new Vector3(165,110,-222),
                    new Vector3(218,-70,-252), new Vector3(-152,0,441) };
                for (int index=0; index<points.Length; index++)
                {
                    Vector3 p=points[index];
                    Place(bags,"wall",$"Field Sandbag Position {index+1:00}",p.x,p.z,p.y);
                    if (index%2==0)
                        Place(bags,"wall",$"Field Sandbag Return {index+1:00}",p.x-4.5f,p.z+3.5f,p.y+80f);
                }
                Place(walls,"fence","North Trench Timber 01",-181f,223f,75f);
                Place(walls,"fence","North Trench Timber 02",-174f,225f,75f);
                Place(walls,"fence","West Approach Timber",-255f,-165f,18f);
                Place(walls,"fence","Bridgehead Timber",156f,-247f,5f);
                Place(shelters,"bunker","North Trench Timber Bunker",-163f,239f,195f);
                Place(shelters,"bunker","West Perimeter Timber Bunker",-268f,70f,105f);
                Place(shelters,"bunker","West Bridgehead Shelter",144f,-214f,100f);
                Place(shelters,"bunker","Eastern Bridgehead Shelter",222f,-267f,-75f);
            }

            private void Damage()
            {
                Transform battlefield = environment.Find("Battlefield") ?? Child(environment,"Battlefield");
                Transform debris = ReplaceGroup(battlefield,"Debris");
                Transform barricades = ReplaceGroup(battlefield,"Barricades");
                Vector2[] centers = { new Vector2(-208f,-94f), new Vector2(135f,-147f),
                    new Vector2(180f,143f), new Vector2(-127f,205f) };
                string[] parts = { "debris-door", "debris-bumper", "debris-plate-a", "debris-tire", "debris-drivetrain" };
                for (int index=0; index<centers.Length; index++)
                {
                    Vector2 center=centers[index];
                    Transform cluster = Child(debris,$"Wreck Cluster {index+1:00}");
                    if(index<3) Vehicle(cluster,$"Burnt Supply Vehicle {index+1:00}",center.x,center.y,35f+index*82f,true);
                    for(int part=0;part<parts.Length;part++)
                    {
                        float angle=(part*127f+index*43f)*Mathf.Deg2Rad;
                        float radius=3.8f+part*1.3f;
                        GameObject model=GetOrCreateKenneyPrefab("KenneyCar",parts[part],folder);
                        PlaceAsset(cluster,model,$"Scattered {parts[part]}",center.x+Mathf.Cos(angle)*radius,
                            center.y+Mathf.Sin(angle)*radius,part==3?0.85f:1.2f,part*61f+index*17f,0f,dark);
                    }
                    Source(cluster,"resource-planks","Broken Timber Pile",center.x-5f,center.y-4f,2.3f,23f+index*31f);
                    Source(cluster,"box-open","Abandoned Supply Crate",center.x+6f,center.y+3f,1.1f,52f);
                    Place(barricades,"barricade",$"Damaged Field Barricade {index+1:00}",center.x-8f,center.y+6f,20f+index*47f);
                }
            }

            private void ForestSupplies()
            {
                Transform forest = environment.Find("Forest") ?? Child(environment,"Forest");
                Transform supplies = ReplaceGroup(forest,"AbandonedSupplies");
                SupplyStack(supplies,-425f,-286f,3);
                SupplyStack(supplies,-449f,186f,2);
                Source(supplies,"resource-wood","Forest Cut Logs",-430f,-277f,2.6f,22f);
            }

            private void SupplyStack(Transform group,float x,float z,int count)
            {
                for(int index=0;index<count;index++)
                    Source(group,index%4==3?"barrel":"box-large",$"Supply {index+1:00}",
                        x+(index%3)*1.45f,z+(index/3)*1.5f,index%4==3?1.05f:1.15f,index*17f);
                Source(group,"box", "Stacked Small Crate",x+1.45f,z,0.68f,10f,1.15f);
            }

            private void Vehicle(Transform parent,string name,float x,float z,float yaw,bool wreck)
            {
                GameObject truck=GetOrCreateKenneyPrefab("KenneyCar","truck-flat",folder);
                GameObject instance=PlaceAsset(parent,truck,name,x,z,6.4f,yaw,0.35f,wreck?dark:metal);
                if(wreck) instance.transform.rotation=Quaternion.Euler(3f,yaw,7f);
                // Kenney 車體與車輪分開提供；使用相同貨車輪胎模型補齊四輪。
                GameObject wheel=GetOrCreateKenneyPrefab("KenneyCar","wheel-truck",folder);
                Transform wheelGroup=Child(parent,name+" Wheels");
                Vector3[] offsets={new Vector3(-1.05f,0f,-1.7f),new Vector3(1.05f,0f,-1.7f),
                    new Vector3(-1.05f,0f,1.65f),new Vector3(1.05f,0f,1.65f)};
                for(int index=0;index<offsets.Length;index++)
                {
                    if(wreck && index==1) continue;
                    Vector3 offset=offsets[index];
                    Vector3 point=instance.transform.position+Quaternion.Euler(0f,yaw,0f)*offset;
                    PlaceAsset(wheelGroup,wheel,"Truck Wheel",point.x,point.z,0.95f,yaw,0f,dark);
                }
            }

            private GameObject Source(Transform parent,string model,string name,float x,float z,float size,float yaw,float lift=0f)
            {
                return PlaceAsset(parent,GetOrCreateKenneyPrefab("KenneySurvival",model,folder),name,x,z,size,yaw,lift);
            }

            private GameObject Place(Transform parent,string key,string name,float x,float z,float yaw)
            {
                return PlaceAsset(parent,prefabs[key],name,x,z,1f,yaw);
            }

            private GameObject PlaceAsset(Transform parent,GameObject prefab,string name,float x,float z,float scale,float yaw,
                float lift=0f,Material materialOverride=null)
            {
                GameObject instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                instance.name=name;
                instance.transform.SetParent(parent,false);
                instance.transform.position=new Vector3(x,terrain.SampleHeight(new Vector3(x,0f,z))+terrain.transform.position.y+lift,z);
                instance.transform.rotation=Quaternion.Euler(0f,yaw,0f);
                instance.transform.localScale=Vector3.one*scale;
                if(materialOverride!=null)
                    foreach(Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                    {
                        Material[] materials=renderer.sharedMaterials;
                        for(int index=0;index<materials.Length;index++) materials[index]=materialOverride;
                        renderer.sharedMaterials=materials;
                    }
                return instance;
            }

            private GameObject Tower()
            {
                GameObject root=new GameObject("Field Timber Watchtower");
                for(int x=-1;x<=1;x+=2)
                    for(int z=-1;z<=1;z+=2)
                        Part(root,"Tower Post",PrimitiveType.Cube,new Vector3(x*1.9f,2.55f,z*1.9f),new Vector3(.3f,6.5f,.3f),wood);
                Part(root,"Raised Observation Deck",PrimitiveType.Cube,new Vector3(0,5.55f,0),new Vector3(4.4f,.28f,4.4f),wood);
                for(int side=-1;side<=1;side+=2)
                {
                    Beam(root,"Cross Brace",new Vector3(-1.9f,.6f,side*1.9f),new Vector3(1.9f,4.95f,side*1.9f),.18f,wood);
                    Beam(root,"Cross Brace",new Vector3(side*1.9f,.6f,-1.9f),new Vector3(side*1.9f,4.95f,1.9f),.18f,wood);
                    Part(root,"Side Guardrail",PrimitiveType.Cube,new Vector3(side*2.05f,6.6f,0),new Vector3(.16f,.18f,4.2f),wood);
                    Part(root,"Rear Guardrail",PrimitiveType.Cube,new Vector3(0,6.6f,side*2.05f),new Vector3(4.2f,.18f,.16f),wood);
                    for(int z=-1;z<=1;z+=2)
                        Part(root,"Rail Upright",PrimitiveType.Cube,new Vector3(side*2.05f,6.1f,z*2.05f),new Vector3(.16f,1.25f,.16f),wood);
                    Beam(root,"Ladder Rail",new Vector3(side*.55f,0f,-3.1f),new Vector3(side*.55f,5.8f,-2.0f),.12f,wood);
                }
                // 梯子一側改成開口扶欄，不使用橫跨入口的碰撞桿。
                Transform front=root.transform.Find("Rear Guardrail");
                if(front!=null) UnityEngine.Object.DestroyImmediate(front.gameObject);
                for(int side=-1;side<=1;side+=2)
                    Part(root,"Ladder Opening Rail",PrimitiveType.Cube,new Vector3(side*1.45f,6.6f,-2.05f),new Vector3(1.2f,.18f,.16f),wood);
                for(int step=0;step<17;step++)
                    Part(root,"Ladder Rung",PrimitiveType.Cube,new Vector3(0,.3f+step*.32f,-3.04f+step*.062f),new Vector3(1.15f,.10f,.12f),wood);
                Part(root,"Canvas Sun Shelter",PrimitiveType.Cube,new Vector3(0,7.55f,0),new Vector3(4.8f,.12f,4.8f),canvas,false);
                for(int x=-1;x<=1;x+=2)
                    for(int z=-1;z<=1;z+=2)
                        Part(root,"Shelter Roof Post",PrimitiveType.Cube,new Vector3(x*2.05f,7f,z*2.05f),new Vector3(.12f,1.1f,.12f),wood);
                return Finish(root,"FieldWatchtower");
            }

            private GameObject Sandbag()
            {
                GameObject root=new GameObject("Individual Burlap Sandbag");
                string meshPath=folder+"/Meshes/LowPolyRoundedSandbag.asset";
                Mesh mesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if(mesh==null)
                {
                    mesh=RoundedBagMesh();
                    AssetDatabase.CreateAsset(mesh,meshPath);
                }
                GameObject bag=new GameObject("Rounded Sandbag",typeof(MeshFilter),typeof(MeshRenderer));
                bag.transform.SetParent(root.transform,false);
                bag.transform.localPosition=new Vector3(0,.19f,0);
                bag.GetComponent<MeshFilter>().sharedMesh=mesh;
                bag.GetComponent<MeshRenderer>().sharedMaterial=sand;
                BoxCollider collider=root.AddComponent<BoxCollider>();
                collider.center=new Vector3(0,.19f,0); collider.size=new Vector3(1.05f,.36f,.5f);
                return Finish(root,"Sandbag");
            }

            private GameObject SandbagWall()
            {
                GameObject root=new GameObject("Three Course Sandbag Wall");
                for(int row=0;row<3;row++)
                    for(int column=0;column<7;column++)
                    {
                        GameObject bag=(GameObject)PrefabUtility.InstantiatePrefab(prefabs["sandbag"],root.transform);
                        bag.name=$"Sandbag {row+1}-{column+1}";
                        bag.transform.localPosition=new Vector3((column-3)*1.01f+(row%2)*.42f,row*.32f,0f);
                        bag.transform.localRotation=Quaternion.Euler(0,(column%3-1)*3f,0);
                    }
                return Finish(root,"SandbagWall");
            }

            private GameObject WoodenWall()
            {
                GameObject root=new GameObject("Weathered Field Timber Wall");
                for(int index=0;index<11;index++)
                    Part(root,"Vertical Timber",PrimitiveType.Cube,new Vector3(0,.82f,index*.7f-3.5f),
                        new Vector3(.24f,1.5f+(index%3)*.12f,.3f),wood);
                Part(root,"Lower Cross Rail",PrimitiveType.Cube,new Vector3(0,.5f,0),new Vector3(.22f,.18f,7.6f),wood);
                Part(root,"Upper Cross Rail",PrimitiveType.Cube,new Vector3(0,1.3f,0),new Vector3(.22f,.18f,7.6f),wood);
                Beam(root,"Diagonal Brace",new Vector3(.16f,.35f,-3.4f),new Vector3(.16f,1.45f,3.4f),.15f,wood);
                return Finish(root,"WoodenFieldWall");
            }

            private GameObject Bunker()
            {
                GameObject root=new GameObject("Open Front Timber Field Shelter");
                Part(root,"Shelter Deck",PrimitiveType.Cube,new Vector3(0,.12f,0),new Vector3(5.3f,.24f,3.6f),wood);
                for(int side=-1;side<=1;side+=2)
                {
                    Part(root,"Side Earth Bank",PrimitiveType.Sphere,new Vector3(side*2.7f,.7f,.1f),new Vector3(1.65f,1.6f,5f),sand);
                    for(int z=-1;z<=1;z+=2)
                        Part(root,"Roof Support",PrimitiveType.Cube,new Vector3(side*2.2f,1.2f,z*1.45f),new Vector3(.32f,2.4f,.32f),wood);
                }
                Part(root,"Rear Earth Bank",PrimitiveType.Sphere,new Vector3(0,.65f,2f),new Vector3(6.6f,1.55f,1.8f),sand);
                for(int index=0;index<12;index++)
                    Part(root,"Roof Timber",PrimitiveType.Cube,new Vector3((index-5.5f)*.46f,2.25f,0),new Vector3(.43f,.26f,4.05f),wood);
                Part(root,"Earth Covered Roof",PrimitiveType.Cube,new Vector3(0,2.5f,.15f),new Vector3(5.75f,.28f,3.8f),sand);
                for(int side=-1;side<=1;side+=2)
                    Part(root,"Front Sandbag Breastwork",PrimitiveType.Sphere,new Vector3(side*1.6f,.55f,-1.8f),new Vector3(2.1f,1.05f,.85f),sand);
                return Finish(root,"TimberFieldShelter");
            }

            private GameObject Flag()
            {
                GameObject root=new GameObject("Field Signal Flag");
                Part(root,"Wood Flagpole",PrimitiveType.Cylinder,new Vector3(0,3,0),new Vector3(.11f,3,.11f),wood);
                Part(root,"Weighted Pole Foot",PrimitiveType.Sphere,new Vector3(0,.18f,0),new Vector3(.7f,.36f,.7f),sand);
                Part(root,"Canvas Banner",PrimitiveType.Cube,new Vector3(.84f,5.25f,0),new Vector3(1.65f,.95f,.035f),banner,false);
                return Finish(root,"FieldSignalFlag");
            }

            private GameObject Tent(bool command)
            {
                GameObject root=new GameObject(command?"Command Canvas Tent":"Supply Canvas Tent");
                GameObject source=GetOrCreateKenneyPrefab("KenneySurvival","tent-canvas",folder);
                GameObject cloth=(GameObject)PrefabUtility.InstantiatePrefab(source,root.transform);
                cloth.name="Kenney Canvas";
                float size=command?9f:6.4f;
                cloth.transform.localScale=Vector3.one*size;
                foreach(Renderer renderer in cloth.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial=command?sand:canvas;
                // 帳篷不以整體 BoxCollider 封住入口；布料本身使用靜態 MeshCollider。
                foreach(Collider collider in cloth.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(collider);
                foreach(MeshFilter filter in cloth.GetComponentsInChildren<MeshFilter>())
                    if(filter.sharedMesh!=null) filter.gameObject.AddComponent<MeshCollider>().sharedMesh=filter.sharedMesh;
                Bounds bounds=RendererBounds(root);
                float halfWidth=bounds.extents.x;
                float halfLength=bounds.extents.z;
                for(int side=-1;side<=1;side+=2)
                {
                    Part(root,"Tent Ridge Pole",PrimitiveType.Cylinder,new Vector3(0,bounds.size.y*.5f,side*halfLength),
                        new Vector3(.105f,bounds.size.y*.5f,.105f),wood);
                    for(int flank=-1;flank<=1;flank+=2)
                    {
                        Vector3 peg=new Vector3(flank*(halfWidth+1.3f),.03f,side*(halfLength+.4f));
                        Beam(root,"Tension Rope",new Vector3(flank*halfWidth,bounds.size.y*.45f,side*halfLength*.8f),peg,.022f,sand,false);
                        Part(root,"Tent Peg",PrimitiveType.Cylinder,peg+Vector3.up*.13f,new Vector3(.06f,.2f,.06f),wood,false);
                    }
                }
                return Finish(root,command?"CommandTent":"SupplyTent");
            }

            private GameObject Barricade()
            {
                GameObject root=new GameObject("Field Timber Barricade");
                for(int index=0;index<3;index++)
                {
                    float x=(index-1)*1.6f;
                    Beam(root,"Crossed Timber",new Vector3(x-.75f,0,-.65f),new Vector3(x+.75f,1.65f,.65f),.24f,wood);
                    Beam(root,"Crossed Timber",new Vector3(x+.75f,0,-.65f),new Vector3(x-.75f,1.65f,.65f),.24f,wood);
                }
                Beam(root,"Long Connecting Timber",new Vector3(-2.7f,.9f,0),new Vector3(2.7f,.9f,0),.2f,wood);
                return Finish(root,"FieldBarricade");
            }

            private GameObject Finish(GameObject root,string name)
            {
                try { return SavePrefab(root,folder+"/Prefabs/"+name+".prefab"); }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
        }

        private static GameObject Part(GameObject parent,string name,PrimitiveType type,Vector3 position,Vector3 size,
            Material material,bool collision=true)
        {
            GameObject part=GameObject.CreatePrimitive(type);
            part.name=name;
            part.transform.SetParent(parent.transform,false);
            part.transform.localPosition=position;
            part.transform.localScale=size;
            part.GetComponent<Renderer>().sharedMaterial=material;
            if(!collision) UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            return part;
        }

        private static void Beam(GameObject parent,string name,Vector3 start,Vector3 end,float thickness,Material material,
            bool collision=true)
        {
            GameObject beam=Part(parent,name,PrimitiveType.Cube,(start+end)*.5f,
                new Vector3(thickness,Vector3.Distance(start,end),thickness),material,collision);
            beam.transform.localRotation=Quaternion.FromToRotation(Vector3.up,end-start);
        }

        private static Material SourceMaterial(string kit,string model,Material original,string folder)
        {
            Color tint=kit=="KenneyCar"?new Color(.32f,.35f,.27f):new Color(.46f,.40f,.29f);
            if(model.StartsWith("barrel",StringComparison.Ordinal)) tint=new Color(.31f,.33f,.25f);
            if(model.StartsWith("bedroll",StringComparison.Ordinal)) tint=new Color(.34f,.35f,.25f);
            if(model.StartsWith("campfire",StringComparison.Ordinal)) tint=new Color(.26f,.24f,.21f);
            bool foliage=kit=="KenneyNature" || model.StartsWith("tree-",StringComparison.Ordinal);
            if(foliage)
            {
                Color sourceColor=Color.white;
                if(original!=null && original.HasProperty("_BaseColor")) sourceColor=original.GetColor("_BaseColor");
                else if(original!=null && original.HasProperty("_Color")) sourceColor=original.GetColor("_Color");
                tint=sourceColor*new Color(.79f,.83f,.73f,1f);
                tint.a=1f;
                if(kit=="KenneyNature")
                    tint=NaturalFoliageColor(model, original!=null?original.name:string.Empty);
            }
            string originalName=original!=null?original.name:"Default";
            foreach(char invalid in Path.GetInvalidFileNameChars()) originalName=originalName.Replace(invalid,'_');
            Material material=MaterialAsset(folder,kit+"_"+model+"_"+originalName,tint);
            if(foliage)
            {
                Texture texture=null;
                if(original!=null && original.HasProperty("_BaseMap")) texture=original.GetTexture("_BaseMap");
                if(texture==null && original!=null && original.HasProperty("_MainTex")) texture=original.GetTexture("_MainTex");
                string textureFolder=SourceRoot+kit+"/Models/Textures";
                if(texture==null && AssetDatabase.IsValidFolder(textureFolder))
                    foreach(string guid in AssetDatabase.FindAssets("t:Texture2D",new[]{textureFolder}))
                    {
                        string path=AssetDatabase.GUIDToAssetPath(guid);
                        if(path.IndexOf("colormap",StringComparison.OrdinalIgnoreCase)>=0)
                        { texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path); break; }
                    }
                material.SetTexture("_BaseMap",texture);
                EditorUtility.SetDirty(material);
            }
            return material;
        }

        private static Color NaturalFoliageColor(string model,string materialName)
        {
            string part=materialName.ToLowerInvariant();
            bool leaves=part.Contains("leaf") || part.Contains("grass") || part.Contains("plant");
            Color tint=leaves?new Color(.25f,.36f,.13f,1f):new Color(.30f,.235f,.155f,1f);
            return model.Contains("dark")?tint*new Color(.78f,.86f,.78f,1f):tint;
        }

        private static Material MaterialAsset(string folder,string name,Color color,float metallic=0f)
        {
            string path=folder+"/Materials/"+name+".mat";
            Material material=AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader=AssetDatabase.LoadAssetAtPath<Shader>(LitPath);
            if(shader==null) throw new FileNotFoundException("需要專案既有 URP Lit Shader。",LitPath);
            if(material==null)
            {
                material=new Material(shader){name=name};
                AssetDatabase.CreateAsset(material,path);
            }
            material.shader=shader;
            material.enableInstancing=true;
            material.SetColor("_BaseColor",color);
            material.SetFloat("_Metallic",metallic);
            material.SetFloat("_Smoothness",.12f);
            if(name=="Structures_WeatheredWood")
            {
                material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(
                    "Assets/JMO Assets/WarFX/Demo/Assets/WFX_Demo_T_Wood.tga"));
                material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(
                    "Assets/JMO Assets/WarFX/Demo/Assets/WFX_Demo_T_Wood Normal.tga"));
                material.SetFloat("_BumpScale",.4f);
                material.EnableKeyword("_NORMALMAP");
                material.SetColor("_BaseColor",new Color(.58f,.54f,.43f));
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject SavePrefab(GameObject root,string path)
        {
            foreach(Transform child in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(child.gameObject,StaticEditorFlags.BatchingStatic|
                    StaticEditorFlags.OccluderStatic|StaticEditorFlags.OccludeeStatic);
            GameObject saved=PrefabUtility.SaveAsPrefabAsset(root,path);
            if(saved==null) throw new InvalidOperationException("無法建立戰場 Prefab："+path);
            return saved;
        }

        private static Bounds RendererBounds(GameObject root)
        {
            Renderer[] renderers=root.GetComponentsInChildren<Renderer>(true);
            if(renderers.Length==0) throw new InvalidOperationException("模型沒有 Renderer："+root.name);
            Bounds bounds=renderers[0].bounds;
            for(int index=1;index<renderers.Length;index++) bounds.Encapsulate(renderers[index].bounds);
            return bounds;
        }

        private static Mesh RoundedBagMesh()
        {
            const int rings=6, segments=12;
            Vector3[] vertices=new Vector3[(rings+1)*(segments+1)];
            Vector2[] uv=new Vector2[vertices.Length];
            List<int> triangles=new List<int>(rings*segments*6);
            for(int ring=0;ring<=rings;ring++)
                for(int segment=0;segment<=segments;segment++)
                {
                    float latitude=(ring/(float)rings-.5f)*Mathf.PI;
                    float longitude=segment/(float)segments*Mathf.PI*2f;
                    int vertex=ring*(segments+1)+segment;
                    float radius=Mathf.Cos(latitude);
                    vertices[vertex]=new Vector3(Mathf.Cos(longitude)*radius*.56f,Mathf.Sin(latitude)*.19f,
                        Mathf.Sin(longitude)*radius*.27f);
                    uv[vertex]=new Vector2(segment/(float)segments,ring/(float)rings);
                    if(ring==rings || segment==segments) continue;
                    int next=vertex+segments+1;
                    triangles.Add(vertex); triangles.Add(next); triangles.Add(vertex+1);
                    triangles.Add(vertex+1); triangles.Add(next); triangles.Add(next+1);
                }
            Mesh mesh=new Mesh{name="Low Poly Rounded Burlap Sandbag",vertices=vertices,uv=uv};
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform ReplaceGroup(Transform parent,string name)
        {
            Transform old=parent.Find(name);
            if(old!=null) UnityEngine.Object.DestroyImmediate(old.gameObject);
            return Child(parent,name);
        }

        private static Transform Child(Transform parent,string name)
        {
            GameObject child=new GameObject(name);
            child.transform.SetParent(parent,false);
            return child.transform;
        }

        private static void EnsureFolders(string folder)
        {
            string path="Assets";
            string[] segments=folder.Replace('\\','/').Split('/');
            if(segments.Length==0 || segments[0]!="Assets") throw new ArgumentException("生成資料夾必須位於 Assets。");
            for(int index=1;index<segments.Length;index++)
            {
                if(!AssetDatabase.IsValidFolder(path+"/"+segments[index])) AssetDatabase.CreateFolder(path,segments[index]);
                path+="/"+segments[index];
            }
            foreach(string child in new[]{"Prefabs","Materials","Meshes"})
                if(!AssetDatabase.IsValidFolder(folder+"/"+child)) AssetDatabase.CreateFolder(folder,child);
        }
    }
}
#endif
