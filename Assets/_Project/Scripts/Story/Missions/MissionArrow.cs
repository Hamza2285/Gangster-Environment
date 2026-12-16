using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// A big pink arrow hovering over something the player should get into (the mission boat): it pops in with a little
    /// overshoot, then bobs and turns slowly over its target. Visual only, built at run time (no prefab): a shaft and a
    /// downward cone, lit pink with a glow so it reads at night too. The material comes from Resources/MissionArrow (so it is
    /// in builds), with a plain URP Lit fallback.
    /// </summary>
    [DisallowMultipleComponent]
    public class MissionArrow : MonoBehaviour
    {
        private const string MaterialPath = "MissionArrow";
        private static readonly Color Pink = new Color(1f, 0.22f, 0.68f);

        [SerializeField, Min(0f)] private float bobHeight = 0.35f;
        [SerializeField, Min(0f)] private float bobSpeed = 3.2f;
        [SerializeField] private float spinSpeed = 90f;
        [SerializeField, Min(0.05f)] private float popSeconds = 0.4f;

        private Transform target;
        private float height;
        private float shownAt;
        private Transform visual;

        /// <summary>Puts an arrow over <paramref name="follow"/>, <paramref name="aboveTop"/> metres over the top of its renderers.</summary>
        public static MissionArrow Show(Transform follow, float aboveTop = 1.2f, float size = 1f)
        {
            var go = new GameObject("Mission Arrow");
            var arrow = go.AddComponent<MissionArrow>();
            arrow.target = follow;
            float top = follow.position.y + 2f;
            bool any = false;
            Bounds b = default;
            foreach (Renderer r in follow.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (any) top = b.max.y;
            arrow.height = top - follow.position.y + aboveTop;
            arrow.Build(size);
            arrow.shownAt = Time.time;
            arrow.LateUpdate();
            return arrow;
        }

        private void Build(float size)
        {
            var holder = new GameObject("Arrow Visual");
            holder.transform.SetParent(transform, false);
            visual = holder.transform;
            holder.AddComponent<MeshFilter>().sharedMesh = BuildMesh(size);
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Material material = Resources.Load<Material>(MaterialPath);
            if (material == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                material = new Material(lit != null ? lit : Shader.Find("Standard")) { color = Pink };
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Pink * 0.6f);
            }
            renderer.sharedMaterial = material;
            visual.localScale = Vector3.zero;
        }

        private void LateUpdate()
        {
            if (target == null) { Destroy(gameObject); return; }
            float t = Time.time - shownAt;
            transform.position = target.position + Vector3.up * (height + Mathf.Sin(t * bobSpeed) * bobHeight);
            transform.rotation = Quaternion.Euler(0f, t * spinSpeed, 0f);
            // Pop in: up past full size and settle back.
            float k = Mathf.Clamp01(t / popSeconds);
            float scale = k < 1f ? Mathf.Sin(k * Mathf.PI * 0.75f) / Mathf.Sin(Mathf.PI * 0.75f) * (1f + 0.25f * Mathf.Sin(k * Mathf.PI)) : 1f;
            visual.localScale = Vector3.one * Mathf.Max(0f, scale);
        }

        // A shaft on top of a cone pointing down, tip at the origin.
        private static Mesh BuildMesh(float size)
        {
            const int sides = 24;
            float coneRadius = 0.62f * size, coneHeight = 0.85f * size;
            float shaftRadius = 0.26f * size, shaftHeight = 0.95f * size;
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();

            // Cone sides (own vertices per side for flat-ish shading), tip at 0, base ring at coneHeight.
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                int v = vertices.Count;
                vertices.Add(Vector3.zero);
                vertices.Add(new Vector3(Mathf.Cos(a1) * coneRadius, coneHeight, Mathf.Sin(a1) * coneRadius));
                vertices.Add(new Vector3(Mathf.Cos(a0) * coneRadius, coneHeight, Mathf.Sin(a0) * coneRadius));
                triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
            }
            // Cone base (facing up) around the shaft.
            Disc(vertices, triangles, coneHeight, coneRadius, sides, true);
            // Shaft sides.
            float y0 = coneHeight, y1 = coneHeight + shaftHeight;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                int v = vertices.Count;
                vertices.Add(new Vector3(Mathf.Cos(a0) * shaftRadius, y0, Mathf.Sin(a0) * shaftRadius));
                vertices.Add(new Vector3(Mathf.Cos(a1) * shaftRadius, y0, Mathf.Sin(a1) * shaftRadius));
                vertices.Add(new Vector3(Mathf.Cos(a1) * shaftRadius, y1, Mathf.Sin(a1) * shaftRadius));
                vertices.Add(new Vector3(Mathf.Cos(a0) * shaftRadius, y1, Mathf.Sin(a0) * shaftRadius));
                triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 1);
                triangles.Add(v); triangles.Add(v + 3); triangles.Add(v + 2);
            }
            // Shaft top.
            Disc(vertices, triangles, y1, shaftRadius, sides, true);

            var mesh = new Mesh { name = "Mission Arrow" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Disc(System.Collections.Generic.List<Vector3> vertices, System.Collections.Generic.List<int> triangles, float y, float radius, int sides, bool up)
        {
            int centre = vertices.Count;
            vertices.Add(new Vector3(0f, y, 0f));
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                vertices.Add(new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius));
            }
            for (int i = 0; i < sides; i++)
            {
                if (up) { triangles.Add(centre); triangles.Add(centre + i + 2); triangles.Add(centre + i + 1); }
                else { triangles.Add(centre); triangles.Add(centre + i + 1); triangles.Add(centre + i + 2); }
            }
        }
    }
}
