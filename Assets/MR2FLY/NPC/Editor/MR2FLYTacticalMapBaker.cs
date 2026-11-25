#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    /// <summary>
    /// 從目前開啟的戰場場景烘焙部署畫面用的戰術地圖：
    /// 依地形實際範圍俯拍 → 降飽和軍規調色 → 地形陰影 → 等高線 → 河道（取自河面網格）。
    /// 輸出位置與地形 1:1 對齊（左下角 = 地形左下角），部署 UI 直接讀取。
    /// </summary>
    public static class MR2FLYTacticalMapBaker
    {
        const string Output = "Assets/MR2FLY/NPC/Resources/MR2FLY/UI/DeploymentTacticalMap.png";
        const string MinimapOutput = "Assets/MR2FLY/NPC/Resources/MR2FLY/UI/FlightMinimap.png";
        const int Resolution = 2048;
        const int MinimapBlock = 4;   // 小地圖解析度 = 戰術地圖 / 4，只留色塊
        const float MinorContour = 5f, MajorContour = 25f;
        const float SceneColor = .9f;    // 1 = 完全保留場景色彩，0 = 灰階
        const float Brightness = 1.08f;  // 整體亮度倍率
        const float OliveTint = .08f;    // 戰術橄欖色調的混入比例
        const float MajorWidth = 1.6f, MajorAlpha = .7f;   // 主等高線（每 25 m）半寬（像素）與不透明度
        const float MinorWidth = .9f, MinorAlpha = .35f;   // 次等高線（每 5 m）
        static readonly Color Water = new Color(.15f,.25f,.29f);
        static readonly Color WaterEdge = new Color(.48f,.64f,.68f);
        static readonly Color ContourInk = new Color(.86f,.88f,.80f);
        static readonly Color Olive = new Color(.19f,.23f,.18f);

        [MenuItem("MR2FLY/UI/重新烘焙戰術地圖")]
        public static void Bake()
        {
            var mission = Object.FindFirstObjectByType<MR2FLYBattlefieldMission>(FindObjectsInactive.Include);
            var terrain = mission != null ? mission.BattlefieldTerrain : Terrain.activeTerrain;
            if (terrain == null) { Debug.LogError("[戰術地圖] 找不到戰場地形，請先開啟 BattlefieldMission 場景。"); return; }
            Vector3 origin = terrain.GetPosition(), size = terrain.terrainData.size;
            int width = Resolution, height = Mathf.RoundToInt(Resolution*size.z/size.x);

            var pixels = Capture(origin,size,width,height);
            var heights = SampleHeights(terrain,width,height);
            var water = RiverMask(origin,size,width,height);
            float metersPerPixel = size.x/width;
            var light = new Vector3(-.5f,.75f,.45f).normalized;   // 西北方高角度光

            var output = new Color[width*height];
            var flat = new Color[width*height];   // 飛行小地圖用：只有場景色塊，不畫等高線與地形陰影
            for (int y=0;y<height;y++)
                for (int x=0;x<width;x++)
                {
                    int i = y*width+x;
                    if (water[i])
                    {
                        bool edge = x>0 && x<width-1 && y>0 && y<height-1 && (!water[i-1] || !water[i+1] || !water[i-width] || !water[i+width]);
                        output[i] = edge ? WaterEdge : Water;
                        flat[i] = Water;
                        continue;
                    }
                    Color source = pixels[i];
                    float luminance = source.r*.299f+source.g*.587f+source.b*.114f;
                    // 保留場景原色（草地、道路、林地、岩石），只略降飽和並加一點戰術橄欖色調
                    Color graded = Color.Lerp(new Color(luminance,luminance,luminance),source,SceneColor)*Brightness;
                    graded = Color.Lerp(graded,Olive,OliveTint);
                    flat[i] = new Color(graded.r,graded.g,graded.b,1);

                    float h = heights[i];
                    float dx = (heights[y*width+Mathf.Min(width-1,x+1)]-heights[y*width+Mathf.Max(0,x-1)])*.5f;
                    float dz = (heights[Mathf.Min(height-1,y+1)*width+x]-heights[Mathf.Max(0,y-1)*width+x])*.5f;
                    var normal = new Vector3(-dx/metersPerPixel,1,-dz/metersPerPixel).normalized;
                    float shade = Mathf.Clamp(1+(Vector3.Dot(normal,light)-light.y)*1.4f,.6f,1.3f);
                    graded *= shade;

                    float slope = Mathf.Max(1e-4f,Mathf.Sqrt(dx*dx+dz*dz));   // 每像素高差
                    float major = ContourDistance(h,MajorContour,slope), minor = ContourDistance(h,MinorContour,slope);
                    if (major<MajorWidth) graded = Color.Lerp(graded,ContourInk,MajorAlpha*(1-major/MajorWidth));
                    else if (minor<MinorWidth) graded = Color.Lerp(graded,ContourInk,MinorAlpha*(1-minor/MinorWidth));
                    graded.a = 1;
                    output[i] = graded;
                }

            var texture = new Texture2D(width,height,TextureFormat.RGB24,false);
            texture.SetPixels(output); texture.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllBytes(Output,texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(Output,ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(Output);
            importer.maxTextureSize = 2048; importer.mipmapEnabled = false; importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            SaveMinimap(flat,width,height);
            Debug.Log($"[戰術地圖] 已輸出 {Output}（{width}×{height}，地形範圍 X {origin.x:0}~{origin.x+size.x:0}、Z {origin.z:0}~{origin.z+size.z:0}，河道像素 {Count(water)}）");
        }

        // 飛行小地圖：每 MinimapBlock×MinimapBlock 像素取平均，得到柔和的場景色塊
        static void SaveMinimap(Color[] flat,int width,int height)
        {
            int w = width/MinimapBlock, h = height/MinimapBlock;
            var texture = new Texture2D(w,h,TextureFormat.RGB24,false);
            var blocks = new Color[w*h];
            for (int y=0;y<h;y++)
                for (int x=0;x<w;x++)
                {
                    Color sum = Color.clear;
                    for (int by=0;by<MinimapBlock;by++)
                        for (int bx=0;bx<MinimapBlock;bx++) sum += flat[(y*MinimapBlock+by)*width+x*MinimapBlock+bx];
                    sum /= MinimapBlock*MinimapBlock; sum.a = 1;
                    blocks[y*w+x] = sum;
                }
            texture.SetPixels(blocks); texture.Apply();
            File.WriteAllBytes(MinimapOutput,texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(MinimapOutput,ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(MinimapOutput);
            importer.mipmapEnabled = false; importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }

        // 等高線距離（像素）：高度到最近等高面的距離除以每像素高差
        static float ContourDistance(float h,float interval,float slope)
        {
            float f = Mathf.Repeat(h,interval);
            return Mathf.Min(f,interval-f)/slope;
        }

        static Color[] Capture(Vector3 origin,Vector3 size,int width,int height)
        {
            var actors = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None);
            var vehicles = Object.FindObjectsByType<MR2FLYVehiclePatrol>(FindObjectsSortMode.None);
            foreach (var actor in actors) actor.gameObject.SetActive(false);
            foreach (var vehicle in vehicles) vehicle.gameObject.SetActive(false);
            var camera = new GameObject("Temporary Tactical Map Capture",typeof(Camera)).GetComponent<Camera>();
            bool fog = RenderSettings.fog;
            var target = RenderTexture.GetTemporary(width,height,24);
            var previous = RenderTexture.active;
            try
            {
                RenderSettings.fog = false;
                camera.transform.SetPositionAndRotation(origin+new Vector3(size.x*.5f,size.y+800,size.z*.5f),Quaternion.Euler(90,0,0));
                camera.orthographic = true;
                camera.orthographicSize = size.z*.5f;
                camera.aspect = size.x/size.z;
                camera.nearClipPlane = 1; camera.farClipPlane = size.y+1600;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(width,height,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply();
                var pixels = image.GetPixels();
                Object.DestroyImmediate(image);
                return pixels;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                RenderSettings.fog = fog;
                Object.DestroyImmediate(camera.gameObject);
                foreach (var actor in actors) actor.gameObject.SetActive(true);
                foreach (var vehicle in vehicles) vehicle.gameObject.SetActive(true);
            }
        }

        static float[] SampleHeights(Terrain terrain,int width,int height)
        {
            var data = terrain.terrainData;
            var heights = new float[width*height];
            for (int y=0;y<height;y++)
                for (int x=0;x<width;x++)
                    heights[y*width+x] = data.GetInterpolatedHeight((x+.5f)/width,(y+.5f)/height);
            return heights;
        }

        // 以河面網格的三角形在 XZ 平面上填色，得到精確河道
        static bool[] RiverMask(Vector3 origin,Vector3 size,int width,int height)
        {
            var mask = new bool[width*height];
            var environment = GameObject.Find("Environment_NaturalBattlefield");
            var surface = environment != null ? environment.transform.Find("River/River Surface") : null;
            var filter = surface != null ? surface.GetComponent<MeshFilter>() : null;
            if (filter == null || filter.sharedMesh == null) { Debug.LogWarning("[戰術地圖] 找不到 River Surface 網格，河道沿用俯拍顏色。"); return mask; }
            var mesh = filter.sharedMesh;
            var vertices = mesh.vertices;
            var points = new Vector2[vertices.Length];
            for (int i=0;i<vertices.Length;i++)
            {
                Vector3 world = surface.TransformPoint(vertices[i]);
                points[i] = new Vector2((world.x-origin.x)/size.x*width,(world.z-origin.z)/size.z*height);
            }
            var triangles = mesh.triangles;
            for (int t=0;t<triangles.Length;t+=3)
                Fill(mask,width,height,points[triangles[t]],points[triangles[t+1]],points[triangles[t+2]]);
            return mask;
        }

        static void Fill(bool[] mask,int width,int height,Vector2 a,Vector2 b,Vector2 c)
        {
            int minX = Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));
            int maxX = Mathf.Min(width-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
            int minY = Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));
            int maxY = Mathf.Min(height-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
            float area = Edge(a,b,c);
            if (Mathf.Abs(area)<1e-6f) return;
            for (int y=minY;y<=maxY;y++)
                for (int x=minX;x<=maxX;x++)
                {
                    var p = new Vector2(x+.5f,y+.5f);
                    float w0 = Edge(b,c,p)/area, w1 = Edge(c,a,p)/area, w2 = Edge(a,b,p)/area;
                    if (w0>=0 && w1>=0 && w2>=0) mask[y*width+x] = true;
                }
        }

        static float Edge(Vector2 a,Vector2 b,Vector2 p) => (b.x-a.x)*(p.y-a.y)-(b.y-a.y)*(p.x-a.x);

        static int Count(bool[] mask) { int n = 0; foreach (bool m in mask) if (m) n++; return n; }
    }
}
#endif
