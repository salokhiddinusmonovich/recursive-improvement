using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Printed / painted signs as textured cards (Resources/Signs, baked by Tools/signs/make_runtime_signs.py).
    /// Replaces floating TextMesh text: the words are IN the texture, the card sits on a real surface.
    public static class NBSign
    {
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

        public static Material Mat(string tex, bool cutout, float smooth = 0.12f, float metal = 0f)
        {
            string key = tex + (cutout ? "_c" : "");
            if (mats.TryGetValue(key, out var m) && m != null) return m;
            var t = Resources.Load<Texture2D>("Signs/" + tex);
            if (t == null) { Debug.LogWarning("NBSIGN missing texture " + tex); return null; }
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Sign_" + tex };
            m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", new Color(0.85f, 0.83f, 0.8f)); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (cutout) { m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.35f); m.EnableKeyword("_ALPHATEST_ON"); }
            mats[key] = m; return m;
        }

        /// A card at pos, readable when looking along `forward` (same convention as TextMesh / Quad).
        public static GameObject Card(string name, string tex, Vector3 pos, Quaternion rot, Vector2 size, bool cutout = false, Transform parent = null)
        {
            var m = Mat(tex, cutout); if (m == null) return null;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>());
            q.name = name; if (parent != null) q.transform.SetParent(parent, true);
            q.transform.SetPositionAndRotation(pos, rot); q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var mr = q.GetComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return q;
        }

        /// Finds the wall behind `approx` (looking along `forward`) and puts the card flush on it, 3 mm off.
        /// With a backing plate (a thin box) when plate > 0. Returns null if no wall within 2.5 m.
        public static GameObject OnWall(string name, string tex, Vector3 approx, Vector3 forward, Vector2 size, bool cutout = false, float plate = 0f, Color plateColor = default)
        {
            forward.y = 0f; forward.Normalize();
            if (!Physics.Raycast(approx - forward * 1.2f, forward, out var h, 2.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return null;
            var rot = Quaternion.LookRotation(-h.normal, Vector3.up);
            Vector3 at = h.point + h.normal * (0.003f + plate);
            if (plate > 0f)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(b.GetComponent<Collider>()); b.name = name + "_Plate";
                b.transform.SetPositionAndRotation(h.point + h.normal * (plate * 0.5f), rot); b.transform.localScale = new Vector3(size.x + 0.04f, size.y + 0.04f, plate);
                var bm = new Material(Shader.Find("Universal Render Pipeline/Lit")); bm.SetColor("_BaseColor", plateColor == default ? new Color(0.2f, 0.22f, 0.2f) : plateColor); bm.SetFloat("_Smoothness", 0.25f); bm.SetFloat("_Metallic", 0.4f);
                b.GetComponent<MeshRenderer>().sharedMaterial = bm;
            }
            return Card(name, tex, at, rot, size, cutout);
        }
    }
}
