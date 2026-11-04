using UnityEngine;
using UnityEngine.Rendering;

namespace MR2FLY
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class MR2FLYDynamicGrassRenderer : MonoBehaviour
    {
        private const int GrassDataStride = sizeof(float) * 8;
        private const int IndirectArgumentCount = 5;
        private const int BladeSegments = 4;
        private const int BladesPerClump = 5;

        [Header("必要引用")]
        [SerializeField, Tooltip("提供高度圖與草地／泥地控制圖的 Unity Terrain。")]
        private Terrain terrain;

        [SerializeField, Tooltip("靠近地表時會把草推彎的物件；QuestDev 會指定現有無人機根物件。")]
        private Transform interactionTarget;

        [SerializeField, Tooltip("使用 MR2FLY 程序化動態草 Shader 的材質。")]
        private Material grassMaterial;

        [SerializeField, Tooltip("在 GPU 上依 Terrain 高度與地表權重產生草葉位置的 Compute Shader。")]
        private ComputeShader placementCompute;

        [Header("覆蓋與效能")]
        [SerializeField, Min(0.35f), Tooltip("相鄰候選草簇的公尺間距，每簇含五片細草；越小越密，也會增加 GPU 負擔。")]
        private float spacing = 0.68f;

        [SerializeField, Min(20f), Tooltip("以遊戲相機為中心的草地渲染半徑（公尺）。")]
        private float drawDistance = 185f;

        [SerializeField, Min(5f), Tooltip("此距離內維持完整密度，外側會平順降低密度。")]
        private float fullDensityDistance = 75f;

        [SerializeField, Range(0f, 0.95f), Tooltip("Terrain 草地層權重低於此值時不生成草，用來排除道路、河床與大面積泥地。")]
        private float minimumGrassWeight = 0.12f;

        [SerializeField, Range(0f, 70f), Tooltip("允許生成草的最大地表坡度；較陡的岩壁與山壁會保持裸露。")]
        private float maximumSlope = 38f;

        [SerializeField, Range(50000, 600000), InspectorName("最大草簇數"), Tooltip("GPU 生長點緩衝區上限，每點含五片細草；只限制密度，不會建立同等數量的 GameObject。")]
        private int maximumBladeCount = 350000;

        [SerializeField, Min(0.5f), Tooltip("相機移動超過此距離才重新計算草葉位置；風與互動仍每幀更新。")]
        private float regenerationDistance = 5f;

        [SerializeField, Tooltip("在非 Play Mode 的 Game View 也顯示草，方便編排與目視檢查。")]
        private bool drawInEditMode = true;

        [SerializeField, Tooltip("局部瓦礫裸地，最多16區。X/Y為世界X/Z中心；Z/W為橢圓X/Z半徑（公尺），外圈自然保留少量草。空陣列不改原草地。")]
        private Vector4[] rubbleClearings = new Vector4[0];

        private readonly Vector4[] clearingBuffer = new Vector4[16];

        [System.Serializable]
        public struct FootTrail
        {
            [Tooltip("小徑起點的世界X/Z座標（公尺）。")]
            public Vector2 start;

            [Tooltip("小徑終點的世界X/Z座標（公尺）。")]
            public Vector2 end;

            [Min(0.2f), Tooltip("小徑半寬（公尺）。中央最稀疏，往兩側邊緣漸回原草量。")]
            public float halfWidth;

            [Range(0f, 1f), Tooltip("小徑中央保留的草量比例。0=完全裸地；0.3左右像長期踩踏。")]
            public float keepRatio;
        }

        [SerializeField, Tooltip("踩踏小徑與工作區踏平帶，最多24段。只讓草變稀疏，不改地形與貼圖；空陣列不改原草地。")]
        private FootTrail[] footTrails = new FootTrail[0];

        private readonly Vector4[] trailBuffer = new Vector4[24];
        private readonly Vector4[] trailShapeBuffer = new Vector4[24];

        [Header("草葉外觀")]
        [SerializeField, Min(0.1f), Tooltip("單片程序化草葉的平均高度（公尺）。")]
        private float bladeHeight = 0.86f;

        [SerializeField, Min(0.01f), Tooltip("單片程序化草葉根部的平均寬度（公尺）。")]
        private float bladeWidth = 0.052f;

        [SerializeField, Range(0f, 0.8f), Tooltip("草葉高度與寬度的隨機差異，避免草地像規則網格。")]
        private float bladeVariation = 0.34f;

        [SerializeField, Tooltip("草葉靠近地面的顏色。")]
        private Color bottomColor = new Color(0.12f, 0.28f, 0.055f, 1f);

        [SerializeField, Tooltip("草葉尖端的顏色。")]
        private Color topColor = new Color(0.38f, 0.62f, 0.16f, 1f);

        [SerializeField, Tooltip("草地較乾燥區域混入的自然枯黃色。")]
        private Color dryColor = new Color(0.48f, 0.43f, 0.16f, 1f);

        [Header("風場")]
        [SerializeField, Tooltip("世界 XZ 平面上的主要風向。")]
        private Vector2 windDirection = new Vector2(0.82f, 0.42f);

        [SerializeField, Min(0f), Tooltip("風場往前移動的速度。")]
        private float windSpeed = 0.72f;

        [SerializeField, Range(0f, 2f), Tooltip("草葉隨陣風彎曲的幅度。")]
        private float windStrength = 0.46f;

        [Header("穿越互動")]
        [SerializeField, Min(0.1f), Tooltip("互動目標周圍會推開草葉的水平半徑（公尺）。")]
        private float interactionRadius = 4.2f;

        [SerializeField, Min(0.1f), Tooltip("互動目標高於地面超過此距離後不再壓草，避免高空飛行影響地表。")]
        private float interactionHeight = 3.2f;

        [SerializeField, Range(0f, 5f), Tooltip("互動目標穿過草地時的推彎強度。")]
        private float interactionStrength = 1.65f;

        private ComputeBuffer grassDataBuffer;
        private ComputeBuffer indirectArgumentsBuffer;
        private MaterialPropertyBlock propertyBlock;
        private Mesh bladeMesh;
        private Camera renderCamera;
        private int placementKernel = -1;
        private Vector3 lastGenerationCameraPosition;
        private bool generationRequired = true;

        public Terrain AssignedTerrain => terrain;
        public Transform InteractionTarget => interactionTarget;
        public Material GrassMaterial => grassMaterial;
        public ComputeShader PlacementCompute => placementCompute;
        public bool IsReady => grassDataBuffer != null && indirectArgumentsBuffer != null && bladeMesh != null;

        public void Configure(Terrain assignedTerrain, Transform assignedInteractionTarget, Material assignedMaterial,
            ComputeShader assignedCompute)
        {
            terrain = assignedTerrain;
            interactionTarget = assignedInteractionTarget;
            grassMaterial = assignedMaterial;
            placementCompute = assignedCompute;
            generationRequired = true;
        }

        public void RegenerateNow()
        {
            generationRequired = true;
        }

        public int ReadVisibleBladeCount()
        {
            if (indirectArgumentsBuffer == null)
                return 0;
            uint[] arguments = new uint[IndirectArgumentCount];
            indirectArgumentsBuffer.GetData(arguments);
            return (int)arguments[1] * BladesPerClump;
        }

        private void OnEnable()
        {
            generationRequired = true;
        }

        private void OnDisable()
        {
            ReleaseResources();
        }

        private void OnDestroy()
        {
            ReleaseResources();
        }

        private void OnValidate()
        {
            spacing = Mathf.Max(0.35f, spacing);
            drawDistance = Mathf.Max(20f, drawDistance);
            fullDensityDistance = Mathf.Clamp(fullDensityDistance, 5f, drawDistance - 1f);
            maximumBladeCount = Mathf.Clamp(maximumBladeCount, 50000, 600000);
            regenerationDistance = Mathf.Max(0.5f, regenerationDistance);
            bladeHeight = Mathf.Max(0.1f, bladeHeight);
            bladeWidth = Mathf.Max(0.01f, bladeWidth);
            interactionRadius = Mathf.Max(0.1f, interactionRadius);
            interactionHeight = Mathf.Max(0.1f, interactionHeight);
            generationRequired = true;
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying && !drawInEditMode)
                return;
            if (!SystemInfo.supportsComputeShaders || terrain == null || terrain.terrainData == null ||
                grassMaterial == null || placementCompute == null)
                return;

            renderCamera = ResolveRenderCamera();
            if (renderCamera == null)
                return;

            EnsureResources();
            if (!IsReady)
                return;

            Vector3 cameraPosition = renderCamera.transform.position;
            if (generationRequired ||
                Vector2.Distance(new Vector2(cameraPosition.x, cameraPosition.z),
                    new Vector2(lastGenerationCameraPosition.x, lastGenerationCameraPosition.z)) >= regenerationDistance)
                GenerateGrass(cameraPosition);

            DrawGrass(cameraPosition);
        }

        private Camera ResolveRenderCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.enabled && main.gameObject.activeInHierarchy)
                return main;

            Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (Camera candidate in cameras)
                if (candidate.enabled)
                    return candidate;
            return null;
        }

        private void EnsureResources()
        {
            if (placementKernel < 0)
                placementKernel = placementCompute.FindKernel("GenerateGrass");
            if (bladeMesh == null)
                bladeMesh = CreateBladeMesh();
            if (propertyBlock == null)
                propertyBlock = new MaterialPropertyBlock();
            if (grassDataBuffer == null || grassDataBuffer.count != maximumBladeCount)
            {
                grassDataBuffer?.Release();
                grassDataBuffer = new ComputeBuffer(maximumBladeCount, GrassDataStride, ComputeBufferType.Append);
                generationRequired = true;
            }
            if (indirectArgumentsBuffer == null)
            {
                indirectArgumentsBuffer = new ComputeBuffer(1, sizeof(uint) * IndirectArgumentCount,
                    ComputeBufferType.IndirectArguments);
                generationRequired = true;
            }
        }

        private void GenerateGrass(Vector3 cameraPosition)
        {
            TerrainData terrainData = terrain.terrainData;
            Texture heightmap = terrainData.heightmapTexture;
            Texture controlMap = terrainData.alphamapTextureCount > 0 ? terrainData.GetAlphamapTexture(0) : null;
            if (heightmap == null || controlMap == null)
                return;

            int gridSize = Mathf.CeilToInt(drawDistance * 2f / spacing) + 1;
            int candidateCount = gridSize * gridSize;
            int thinning = Mathf.Max(1, Mathf.CeilToInt(candidateCount / (float)maximumBladeCount));
            Vector2Int centerCell = new Vector2Int(
                Mathf.FloorToInt(cameraPosition.x / spacing),
                Mathf.FloorToInt(cameraPosition.z / spacing));
            Vector2Int gridMinimum = centerCell - new Vector2Int(gridSize / 2, gridSize / 2);

            grassDataBuffer.SetCounterValue(0);
            placementCompute.SetTexture(placementKernel, "_Heightmap", heightmap);
            placementCompute.SetTexture(placementKernel, "_ControlMap", controlMap);
            placementCompute.SetBuffer(placementKernel, "_GrassData", grassDataBuffer);
            placementCompute.SetVector("_TerrainPosition", terrain.transform.position);
            placementCompute.SetVector("_TerrainSize", terrainData.size);
            placementCompute.SetVector("_HeightmapTexelSize",
                new Vector4(1f / heightmap.width, 1f / heightmap.height, heightmap.width, heightmap.height));
            placementCompute.SetVector("_CameraPosition", cameraPosition);
            placementCompute.SetFloat("_Spacing", spacing);
            placementCompute.SetFloat("_DrawDistance", drawDistance);
            placementCompute.SetFloat("_FullDensityDistance", Mathf.Min(fullDensityDistance, drawDistance - 1f));
            placementCompute.SetFloat("_MinimumGrassWeight", minimumGrassWeight);
            placementCompute.SetFloat("_MinimumNormalY", Mathf.Cos(maximumSlope * Mathf.Deg2Rad));
            placementCompute.SetInts("_GridMinimum", gridMinimum.x, gridMinimum.y);
            placementCompute.SetInts("_GridSize", gridSize, gridSize);
            placementCompute.SetInt("_Thinning", thinning);
            int clearingCount = Mathf.Min(rubbleClearings.Length, clearingBuffer.Length);
            for (int i = 0; i < clearingCount; i++)
                clearingBuffer[i] = rubbleClearings[i];
            placementCompute.SetInt("_ClearingCount", clearingCount);
            placementCompute.SetVectorArray("_Clearings", clearingBuffer);
            int trailCount = Mathf.Min(footTrails.Length, trailBuffer.Length);
            for (int i = 0; i < trailCount; i++)
            {
                FootTrail trail = footTrails[i];
                trailBuffer[i] = new Vector4(trail.start.x, trail.start.y, trail.end.x, trail.end.y);
                trailShapeBuffer[i] = new Vector4(Mathf.Max(0.2f, trail.halfWidth), Mathf.Clamp01(trail.keepRatio), 0f, 0f);
            }
            placementCompute.SetInt("_TrailCount", trailCount);
            placementCompute.SetVectorArray("_Trails", trailBuffer);
            placementCompute.SetVectorArray("_TrailShapes", trailShapeBuffer);
            placementCompute.Dispatch(placementKernel, Mathf.CeilToInt(gridSize / 8f),
                Mathf.CeilToInt(gridSize / 8f), 1);

            uint[] arguments =
            {
                bladeMesh.GetIndexCount(0), 0u, bladeMesh.GetIndexStart(0), bladeMesh.GetBaseVertex(0), 0u
            };
            indirectArgumentsBuffer.SetData(arguments);
            ComputeBuffer.CopyCount(grassDataBuffer, indirectArgumentsBuffer, sizeof(uint));
            lastGenerationCameraPosition = cameraPosition;
            generationRequired = false;
        }

        private void DrawGrass(Vector3 cameraPosition)
        {
            Vector2 normalizedWind = windDirection.sqrMagnitude > 0.0001f ? windDirection.normalized : Vector2.right;
            Vector3 interactionPosition = interactionTarget != null
                ? interactionTarget.position
                : cameraPosition;

            propertyBlock.Clear();
            propertyBlock.SetBuffer("_GrassData", grassDataBuffer);
            propertyBlock.SetFloat("_BladeHeight", bladeHeight);
            propertyBlock.SetFloat("_BladeWidth", bladeWidth);
            propertyBlock.SetFloat("_BladeVariation", bladeVariation);
            propertyBlock.SetColor("_BottomColor", bottomColor);
            propertyBlock.SetColor("_TopColor", topColor);
            propertyBlock.SetColor("_DryColor", dryColor);
            propertyBlock.SetVector("_WindDirection", new Vector4(normalizedWind.x, normalizedWind.y, 0f, 0f));
            propertyBlock.SetFloat("_WindSpeed", windSpeed);
            propertyBlock.SetFloat("_WindStrength", windStrength);
            propertyBlock.SetVector("_InteractionPosition", interactionPosition);
            propertyBlock.SetFloat("_InteractionRadius", interactionRadius);
            propertyBlock.SetFloat("_InteractionHeight", interactionHeight);
            propertyBlock.SetFloat("_InteractionStrength", interactionStrength);

            Vector3 boundsCenter = new Vector3(cameraPosition.x,
                terrain.transform.position.y + terrain.terrainData.size.y * 0.5f, cameraPosition.z);
            Bounds drawBounds = new Bounds(boundsCenter,
                new Vector3(drawDistance * 2f + 8f, terrain.terrainData.size.y + bladeHeight * 3f + 8f,
                    drawDistance * 2f + 8f));

            Graphics.DrawMeshInstancedIndirect(bladeMesh, 0, grassMaterial, drawBounds,
                indirectArgumentsBuffer, 0, propertyBlock, ShadowCastingMode.Off, true, gameObject.layer,
                renderCamera, LightProbeUsage.Off);
        }

        private static Mesh CreateBladeMesh()
        {
            const int planes = BladesPerClump * 2;
            int verticesPerPlane = (BladeSegments + 1) * 2;
            Vector3[] vertices = new Vector3[planes * verticesPerPlane];
            Vector2[] uvs = new Vector2[vertices.Length];
            Vector2[] rootOffsets = new Vector2[vertices.Length];
            Color[] bladeSeeds = new Color[vertices.Length];
            int[] triangles = new int[planes * BladeSegments * 6];

            for (int plane = 0; plane < planes; plane++)
            {
                int vertexOffset = plane * verticesPerPlane;
                int triangleOffset = plane * BladeSegments * 6;
                int blade = plane / 2;
                float angle = blade * 2.399963f;
                float radius = blade == 0 ? 0f : 0.12f + blade * 0.047f;
                Vector2 rootOffset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                for (int segment = 0; segment <= BladeSegments; segment++)
                {
                    float t = segment / (float)BladeSegments;
                    Vector3 side = plane % 2 == 0 ? Vector3.right : Vector3.forward;
                    vertices[vertexOffset + segment * 2] = -side * 0.5f + Vector3.up * t;
                    vertices[vertexOffset + segment * 2 + 1] = side * 0.5f + Vector3.up * t;
                    uvs[vertexOffset + segment * 2] = new Vector2(0f, t);
                    uvs[vertexOffset + segment * 2 + 1] = new Vector2(1f, t);
                    rootOffsets[vertexOffset + segment * 2] = rootOffset;
                    rootOffsets[vertexOffset + segment * 2 + 1] = rootOffset;
                    bladeSeeds[vertexOffset + segment * 2] = new Color(blade * 0.197f, 0f, 0f, 1f);
                    bladeSeeds[vertexOffset + segment * 2 + 1] = new Color(blade * 0.197f, 0f, 0f, 1f);
                }

                for (int segment = 0; segment < BladeSegments; segment++)
                {
                    int bottom = vertexOffset + segment * 2;
                    int top = bottom + 2;
                    int index = triangleOffset + segment * 6;
                    triangles[index] = bottom;
                    triangles[index + 1] = top;
                    triangles[index + 2] = bottom + 1;
                    triangles[index + 3] = bottom + 1;
                    triangles[index + 4] = top;
                    triangles[index + 5] = top + 1;
                }
            }

            Mesh mesh = new Mesh
            {
                name = "MR2FLY Procedural Crossed Grass Blade",
                hideFlags = HideFlags.HideAndDontSave
            };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.uv2 = rootOffsets;
            mesh.colors = bladeSeeds;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.up * 0.5f, new Vector3(2f, 2f, 2f));
            return mesh;
        }

        private void ReleaseResources()
        {
            grassDataBuffer?.Release();
            grassDataBuffer = null;
            indirectArgumentsBuffer?.Release();
            indirectArgumentsBuffer = null;
            placementKernel = -1;
            propertyBlock = null;

            if (bladeMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(bladeMesh);
                else
                    DestroyImmediate(bladeMesh);
                bladeMesh = null;
            }
        }
    }
}
