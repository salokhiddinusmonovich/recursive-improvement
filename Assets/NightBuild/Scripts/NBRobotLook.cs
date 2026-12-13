using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Readability of UNIT-7 at range: thin wire/cable meshes alias into a black scribble beyond ~8 m, so they switch off
    /// there (the frame and the mask stay); the red lens/LED emission is pushed so the face reads at 10-15 m.
    public class NBRobotLook : MonoBehaviour
    {
        public float cableFar = 8f, ledBoost = 2.2f;
        readonly List<Renderer> cables = new List<Renderer>();
        float t;

        void Start()
        {
            int leds = 0;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; if (ms == null || ms.Length == 0) continue;
                bool allCable = true, anyLed = false;
                foreach (var m in ms)
                {
                    string n = m != null ? m.name.ToLowerInvariant() : "";
                    if (!(n.Contains("wire") || n.Contains("cable"))) allCable = false;
                    if (n.Contains("led") && !n.Contains("blue") && !n.Contains("green")) anyLed = true;
                }
                if (allCable) cables.Add(r);
                if (anyLed)
                {
                    var inst = r.materials;   // per-robot copies
                    foreach (var m in inst)
                        if (m != null && m.name.ToLowerInvariant().Contains("led") && m.HasProperty("_EmissionColor"))
                        { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * ledBoost); leds++; }
                }
            }
            // the lens: a thin red emissive ring in front of each eye (the atlas emission would light the whole body)
            int rings = 0;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                // ONE lens: the model's EyeL (the right socket is empty by design); never the procedural body's eye joints
                if (t.name != "EyeL" || t.parent == null || FindUp(t, "UNIT7_Model") == null || rings > 0) continue;
                var er = t.GetComponentInChildren<Renderer>(true);
                Vector3 c = er != null ? er.bounds.center : t.position;
                float ext = 0.017f;   // the lens rim (LENS_R 0.0215 in the model)
                Vector3 fwd = transform.forward;
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(ring.GetComponent<Collider>());
                ring.name = "LensRing";
                ring.transform.position = c + fwd * ext * 0.9f;
                ring.transform.rotation = Quaternion.FromToRotation(Vector3.up, fwd);
                ring.transform.localScale = new Vector3(ext * 2f, 0.0012f, ext * 2f);   // cylinder: diameter = scale
                ring.transform.SetParent(t, true);   // scales in with the eye at install
                var m = NBMat.Lit(new Color(0.08f, 0.0f, 0.0f), 0f, 0.6f);
                NBMat.SetEmission(m, new Color(0.7f, 0.02f, 0.01f) * 1.4f);   // dark red, not pink
                var rr = ring.GetComponent<Renderer>(); rr.sharedMaterial = m; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rings++; Debug.Log($"NBROBOTLOOK lens ring on {t.name} renderer={(er != null ? er.name : "none")} bone={t.position} ring={ring.transform.position}");
            }
            Debug.Log($"NBROBOTLOOK cables={cables.Count} leds={leds} lensRings={rings}");
        }

        void LateUpdate()
        {
            t -= Time.unscaledDeltaTime; if (t > 0f) return; t = 0.2f;
            var cam = Camera.main; if (cam == null || cables.Count == 0) return;
            float far = cableFar * (NBPerf.Tier >= 3 ? 1.5f : 1f);
            bool near = (cam.transform.position - transform.position).sqrMagnitude < far * far;
            foreach (var r in cables) if (r != null && r.enabled != near) r.enabled = near;
        }
        static Transform FindUp(Transform t, string n) { for (var x = t; x != null; x = x.parent) if (x.name == n) return x; return null; }
    }
}
