using System.Collections.Generic;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 載具被炸毀的共用效果：車身燒黑、指定零件（車輪、車門、砲塔…）脫離車體以物理飛散、
    /// 噴出數塊車殼碎片、殘骸起火與零件撞擊聲。飛散物落地靜止後移除剛體以節省效能。
    /// </summary>
    public static class MR2FLYVehicleWreck
    {
        /// <summary>炸毀 root：parts 為要脫離飛散的零件（含其子物件）；debrisCount 為額外碎片數。</summary>
        public static void Blow(Transform root, Vector3 blast, float power, IEnumerable<Transform> parts, GameObject fire, float darkness, int debrisCount)
        {
            var properties = new MaterialPropertyBlock();
            Material shell = null;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<MR2FLYNpcDutyAgent>() != null) continue;
                var material = r.sharedMaterial;
                if (shell == null && material != null) shell = material;
                r.GetPropertyBlock(properties);
                Color baseColor = material != null && material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.gray;
                properties.SetColor("_BaseColor", baseColor * darkness);
                r.SetPropertyBlock(properties);
            }

            Bounds bounds = new Bounds(root.position + Vector3.up, Vector3.one * 2);
            bool first = true;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.GetComponentInParent<MR2FLYNpcDutyAgent>() != null) continue;
                if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
            }

            float scale = Mathf.Clamp(power / 8f, .6f, 1.8f);
            foreach (var part in parts)
            {
                if (part == null || !part.IsChildOf(root) || part == root) continue;
                Launch(part, blast, scale, false);
            }

            for (int i = 0; i < debrisCount; i++)
            {
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "Wreck Debris";
                Object.Destroy(chunk.GetComponent<Collider>());
                Vector3 p = new Vector3(Random.Range(bounds.min.x, bounds.max.x), Random.Range(bounds.center.y, bounds.max.y), Random.Range(bounds.min.z, bounds.max.z));
                chunk.transform.SetPositionAndRotation(p, Random.rotation);
                chunk.transform.localScale = new Vector3(Random.Range(.2f, .7f), Random.Range(.04f, .12f), Random.Range(.2f, .6f));
                var renderer = chunk.GetComponent<Renderer>();
                if (shell != null) renderer.sharedMaterial = shell;
                renderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", (shell != null && shell.HasProperty("_BaseColor") ? shell.GetColor("_BaseColor") : Color.gray) * darkness);
                renderer.SetPropertyBlock(properties);
                Launch(chunk.transform, blast, scale * 1.3f, true);
            }

            if (fire != null)
            {
                var flames = Object.Instantiate(fire, bounds.center + Vector3.up * bounds.extents.y * .3f, Quaternion.identity, root);
                foreach (var ps in flames.GetComponentsInChildren<ParticleSystem>()) { var main = ps.main; main.loop = true; ps.Play(); }
            }
            MR2FLYVehicleAudio.PlayAt(MR2FLYVehicleAudio.Debris, bounds.center, .9f, 220f);
        }

        private static void Launch(Transform part, Vector3 blast, float scale, bool debris)
        {
            Bounds local = new Bounds();
            bool any = false;
            foreach (var mf in part.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                    Vector3 inPart = part.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { local = new Bounds(inPart, Vector3.zero); any = true; } else local.Encapsulate(inPart);
                }
            }
            if (!any) local = new Bounds(Vector3.zero, Vector3.one * .5f);

            part.SetParent(null, true);
            if (!debris)
            {
                var box = part.gameObject.AddComponent<BoxCollider>();
                box.center = local.center;
                box.size = Vector3.Max(local.size, Vector3.one * .1f);
            }
            else part.gameObject.AddComponent<BoxCollider>();
            var body = part.gameObject.AddComponent<Rigidbody>();
            Vector3 size = Vector3.Scale(local.size, part.lossyScale);
            body.mass = Mathf.Clamp(size.x * size.y * size.z * 600f, 8f, 900f);
            Vector3 away = part.position - blast; away.y = 0;
            away = away.sqrMagnitude > .01f ? away.normalized : Random.insideUnitSphere;
            float up = debris ? Random.Range(8f, 16f) : Random.Range(5f, 11f);
            body.linearVelocity = (away * Random.Range(3f, 9f) + Vector3.up * up + Random.insideUnitSphere * 2f) * scale;
            body.angularVelocity = Random.insideUnitSphere * (debris ? 14f : 7f);
            part.gameObject.AddComponent<Settle>();
        }

        /// <summary>飛散物落地停住（或 12 秒後）就移除剛體與碰撞，留下靜態殘骸。</summary>
        private sealed class Settle : MonoBehaviour
        {
            private float born;
            private void Start() { born = Time.time; }
            private void Update()
            {
                var body = GetComponent<Rigidbody>();
                if (body == null) { Destroy(this); return; }
                if (Time.time - born < 1.5f) return;
                if (!body.IsSleeping() && body.linearVelocity.sqrMagnitude > .05f && Time.time - born < 12f) return;
                Destroy(body);
                Destroy(GetComponent<Collider>());
                Destroy(this);
            }
        }
    }
}
