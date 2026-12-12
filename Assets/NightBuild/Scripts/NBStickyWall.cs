using UnityEngine;

namespace NightBuild
{
    /// Covers a wall area with hundreds of slightly crooked sticky notes (facing this object's forward).
    public class NBStickyWall : MonoBehaviour
    {
        public float width = 3f;
        public float height = 1.6f;
        public int count = 160;
        public float noteSize = 0.076f;
        public int seed = 1;
        public Material[] noteMaterials; // filled automatically if empty

        static readonly Color[] Palette =
        {
            new Color(0.95f, 0.88f, 0.35f), new Color(0.98f, 0.92f, 0.55f), new Color(0.95f, 0.55f, 0.7f),
            new Color(0.55f, 0.85f, 0.55f), new Color(0.5f, 0.75f, 0.95f), new Color(0.98f, 0.65f, 0.3f),
        };

        void Awake()
        {
            if (transform.childCount == 0) Build();
        }

        [ContextMenu("Rebuild Notes")]
        public void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            if (noteMaterials == null || noteMaterials.Length == 0)
            {
                noteMaterials = new Material[Palette.Length];
                for (int i = 0; i < Palette.Length; i++) { noteMaterials[i] = NBMat.Lit(Palette[i], 0f, 0.15f); noteMaterials[i].name = "NB_Note_" + i; }
            }
            var rnd = new System.Random(seed);
            // notes cluster in loose groups, like a real planning wall
            int clusters = Mathf.Max(3, count / 25);
            var centres = new Vector2[clusters];
            for (int i = 0; i < clusters; i++)
                centres[i] = new Vector2((float)(rnd.NextDouble() - 0.5) * width * 0.9f, (float)rnd.NextDouble() * height * 0.85f + height * 0.07f);

            for (int i = 0; i < count; i++)
            {
                Vector2 c = centres[rnd.Next(clusters)];
                float x = Mathf.Clamp(c.x + Gauss(rnd) * width * 0.12f, -width / 2f, width / 2f);
                float y = Mathf.Clamp(c.y + Gauss(rnd) * height * 0.15f, 0f, height);
                var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
                g.name = "Note" + i;
                var col = g.GetComponent<Collider>();
                if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
                var t = g.transform;
                t.SetParent(transform, false);
                // a quad faces -Z, so turn it around to face our +Z
                t.localPosition = new Vector3(x, y, 0.002f + i * 0.00008f);
                float size = noteSize * (0.9f + (float)rnd.NextDouble() * 0.25f);
                t.localRotation = Quaternion.Euler(0, 180f, (float)(rnd.NextDouble() - 0.5) * 16f);
                t.localScale = new Vector3(size, size, 1f);
                var r = g.GetComponent<Renderer>();
                r.sharedMaterial = noteMaterials[rnd.Next(noteMaterials.Length)];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.isStatic = true;
            }
        }

        static float Gauss(System.Random r)
        {
            double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Sin(2.0 * System.Math.PI * u2));
        }
    }
}
