using UnityEngine;

namespace NightBuild
{
    /// Friends' photos pinned among the sticky notes near the lamp, like printed snapshots with a strip of tape.
    public static class NBEasterPhotos
    {
        public static void Place()
        {
            var root = new GameObject("EasterPhotos").transform;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var tape = new Material(lit); tape.SetColor("_BaseColor", new Color(0.92f, 0.9f, 0.82f, 1f)); tape.SetFloat("_Smoothness", 0.35f);
            // (position, wall facing into the room, tilt)
            var spots = new (Vector3 p, Vector3 n, float tilt)[]
            {
                (new Vector3(-1.15f, 1.55f, 2.966f), Vector3.back, -6f),
                (new Vector3(-0.75f, 1.22f, 2.966f), Vector3.back, 4f),
                (new Vector3(-0.25f, 1.68f, 2.966f), Vector3.back, -3f),
                (new Vector3(0.35f, 1.3f, 2.966f), Vector3.back, 7f),
                (new Vector3(-1.6f, 1.75f, 2.966f), Vector3.back, 5f),
                (new Vector3(0.05f, 1.15f, 2.966f), Vector3.back, -5f),
            };
            for (int i = 0; i < spots.Length; i++)
            {
                var tex = Resources.Load<Texture2D>("Easter/friend_" + (i + 1));
                if (tex == null) continue;
                var s = spots[i];
                var g = new GameObject("Photo_" + (i + 1)).transform; g.SetParent(root, false);
                g.position = s.p;
                g.rotation = Quaternion.LookRotation(-s.n, Vector3.up) * Quaternion.Euler(0, 0, s.tilt);
                float aspect = tex.width / (float)tex.height;
                float h = aspect > 1f ? 0.13f / aspect : 0.13f, w = h * aspect;
                // white print border
                var border = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(border.GetComponent<Collider>());
                border.transform.SetParent(g, false); border.transform.localScale = new Vector3(w + 0.012f, h + 0.012f, 1f);
                var bm = new Material(lit); bm.SetColor("_BaseColor", new Color(0.88f, 0.87f, 0.84f)); bm.SetFloat("_Smoothness", 0.25f);
                border.GetComponent<Renderer>().sharedMaterial = bm;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(g, false); q.transform.localPosition = new Vector3(0, 0, -0.0015f); q.transform.localScale = new Vector3(w, h, 1f);
                var m = new Material(lit); m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", new Color(0.82f, 0.8f, 0.78f)); m.SetFloat("_Smoothness", 0.3f);
                q.GetComponent<Renderer>().sharedMaterial = m;
                var t = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(t.GetComponent<Collider>());
                t.transform.SetParent(g, false); t.transform.localPosition = new Vector3(0, h * 0.5f, -0.003f);
                t.transform.localRotation = Quaternion.Euler(0, 0, Random.Range(-8f, 8f)); t.transform.localScale = new Vector3(0.045f, 0.016f, 1f);
                t.GetComponent<Renderer>().sharedMaterial = tape;
            }
        }
    }
}
