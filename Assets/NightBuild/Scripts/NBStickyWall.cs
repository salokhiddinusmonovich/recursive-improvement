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
        public Material inkMaterial;     // scribble strokes, filled automatically
        [Range(0f, 1f)] public float scribbleChance = 0.3f;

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
            if (inkMaterial == null) { inkMaterial = NBMat.Lit(new Color(0.06f, 0.06f, 0.08f), 0f, 0.1f); inkMaterial.name = "NB_NoteInk"; }
            var rnd = new System.Random(seed);
            // notes sit in tight blocks (rows and columns with small gaps), like a real planning wall,
            // plus a few strays between blocks
            float gap = noteSize * 0.12f;
            float pitch = noteSize + gap;
            int placed = 0, guard = 0;
            while (placed < count && guard++ < 400)
            {
                int cols = 2 + rnd.Next(6), rows = 2 + rnd.Next(5);
                float bw = cols * pitch, bh = rows * pitch;
                float cx = (float)(rnd.NextDouble() - 0.5) * Mathf.Max(0f, width - bw);
                float cy = bh / 2f + (float)rnd.NextDouble() * Mathf.Max(0f, height - bh);
                float blockTilt = (float)(rnd.NextDouble() - 0.5) * 3f;
                for (int r = 0; r < rows && placed < count; r++)
                    for (int c = 0; c < cols && placed < count; c++)
                    {
                        if (rnd.NextDouble() < 0.12) continue; // holes in the grid
                        float x = cx - bw / 2f + (c + 0.5f) * pitch + Gauss(rnd) * gap * 0.35f;
                        float y = cy + bh / 2f - (r + 0.5f) * pitch + Gauss(rnd) * gap * 0.35f;
                        Note(placed++, x, y, blockTilt + (float)(rnd.NextDouble() - 0.5) * 6f, rnd);
                    }
                // a couple of strays near the block
                for (int k = 0; k < 2 && placed < count; k++)
                    Note(placed++, Mathf.Clamp(cx + Gauss(rnd) * bw, -width / 2f, width / 2f),
                        Mathf.Clamp(cy + Gauss(rnd) * bh, 0f, height), (float)(rnd.NextDouble() - 0.5) * 18f, rnd);
            }
        }

        void Note(int i, float x, float y, float tilt, System.Random rnd)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
            g.name = "Note" + i;
            var col = g.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
            var t = g.transform;
            t.SetParent(transform, false);
            // a quad faces -Z, so turn it around to face our +Z
            t.localPosition = new Vector3(x, y, 0.002f + i * 0.00002f);
            float size = noteSize * (0.95f + (float)rnd.NextDouble() * 0.1f);
            t.localRotation = Quaternion.Euler(0, 180f, tilt);
            t.localScale = new Vector3(size, size, 1f);
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = noteMaterials[rnd.Next(noteMaterials.Length)];
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            g.isStatic = true;

            // handwriting: a few thin dark strokes on some notes
            if (rnd.NextDouble() < scribbleChance)
            {
                int lines = 1 + rnd.Next(4);
                for (int l = 0; l < lines; l++)
                {
                    var s = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    s.name = "Ink";
                    var sc = s.GetComponent<Collider>();
                    if (Application.isPlaying) Destroy(sc); else DestroyImmediate(sc);
                    var st = s.transform;
                    st.SetParent(t, false);
                    float len = 0.35f + (float)rnd.NextDouble() * 0.45f;
                    st.localPosition = new Vector3((float)(rnd.NextDouble() - 0.5) * (0.8f - len) - 0.05f, 0.28f - l * 0.17f, -0.0008f);
                    st.localRotation = Quaternion.Euler(0, 0, (float)(rnd.NextDouble() - 0.5) * 6f);
                    st.localScale = new Vector3(len, 0.035f, 1f);
                    var sr = s.GetComponent<Renderer>();
                    sr.sharedMaterial = inkMaterial;
                    sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    s.isStatic = true;
                }
            }
        }

        static float Gauss(System.Random r)
        {
            double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Sin(2.0 * System.Math.PI * u2));
        }
    }
}
