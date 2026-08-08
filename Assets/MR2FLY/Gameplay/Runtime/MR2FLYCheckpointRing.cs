using UnityEngine;
using UnityEngine.Rendering;

namespace MR2FLY
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider))]
    public sealed class MR2FLYCheckpointRing : MonoBehaviour
    {
        private const int Segments = 48;
        private const int TubeSides = 8;

        private MR2FLYMissionController mission;
        private MeshRenderer meshRenderer;
        private BoxCollider trigger;
        private Material material;
        private float innerRadius;

        public int Index { get; private set; }

        public void Configure(MR2FLYMissionController owner, int index, float diameter)
        {
            mission = owner;
            Index = index;
            float radius = Mathf.Max(1f, diameter * 0.5f);
            float tubeRadius = Mathf.Clamp(diameter * 0.055f, 0.12f, 0.45f);
            innerRadius = radius - tubeRadius * 1.4f;

            GetComponent<MeshFilter>().sharedMesh = BuildTorus(radius, tubeRadius);
            meshRenderer = GetComponent<MeshRenderer>();
            material = CreateTransparentMaterial();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            trigger = GetComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(diameter, diameter, Mathf.Max(1.2f, tubeRadius * 5f));
            SetState(index == 0, false);
        }

        public void SetState(bool expected, bool completed)
        {
            if (material == null)
                return;

            Color color = completed
                ? new Color(0.35f, 0.4f, 0.45f, 0.1f)
                : expected
                    ? new Color(0.2f, 1f, 0.35f, 0.82f)
                    : new Color(0.1f, 0.65f, 1f, 0.32f);
            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            trigger.enabled = !completed;
        }

        private void OnTriggerEnter(Collider other)
        {
            MR2FLYDroneController drone = other.GetComponentInParent<MR2FLYDroneController>();
            if (drone == null || mission == null)
                return;

            Vector3 local = transform.InverseTransformPoint(drone.transform.position);
            float radialDistance = new Vector2(local.x, local.y).magnitude;
            if (radialDistance <= innerRadius)
                mission.TryPassCheckpoint(this);
        }

        private static Mesh BuildTorus(float radius, float tubeRadius)
        {
            Vector3[] vertices = new Vector3[Segments * TubeSides];
            Vector3[] normals = new Vector3[vertices.Length];
            int[] triangles = new int[Segments * TubeSides * 6];

            for (int segment = 0; segment < Segments; segment++)
            {
                float angle = segment * Mathf.PI * 2f / Segments;
                Vector3 radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 center = radial * radius;
                for (int side = 0; side < TubeSides; side++)
                {
                    float tubeAngle = side * Mathf.PI * 2f / TubeSides;
                    Vector3 normal = radial * Mathf.Cos(tubeAngle) + Vector3.forward * Mathf.Sin(tubeAngle);
                    int vertex = segment * TubeSides + side;
                    vertices[vertex] = center + normal * tubeRadius;
                    normals[vertex] = normal;
                }
            }

            int triangle = 0;
            for (int segment = 0; segment < Segments; segment++)
            {
                int nextSegment = (segment + 1) % Segments;
                for (int side = 0; side < TubeSides; side++)
                {
                    int nextSide = (side + 1) % TubeSides;
                    int a = segment * TubeSides + side;
                    int b = nextSegment * TubeSides + side;
                    int c = nextSegment * TubeSides + nextSide;
                    int d = segment * TubeSides + nextSide;
                    triangles[triangle++] = a;
                    triangles[triangle++] = c;
                    triangles[triangle++] = b;
                    triangles[triangle++] = a;
                    triangles[triangle++] = d;
                    triangles[triangle++] = c;
                }
            }

            Mesh mesh = new Mesh { name = "MR2FLY Checkpoint Ring" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateTransparentMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material result = new Material(shader) { name = "MR2FLY Ring Runtime Material" };
            result.SetFloat("_Surface", 1f);
            result.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            result.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            result.SetFloat("_ZWrite", 0f);
            result.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            result.renderQueue = (int)RenderQueue.Transparent;
            return result;
        }
    }
}
