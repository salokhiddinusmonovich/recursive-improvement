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
            Debug.Log($"NBROBOTLOOK cables={cables.Count} leds={leds}");
        }

        void LateUpdate()
        {
            t -= Time.unscaledDeltaTime; if (t > 0f) return; t = 0.2f;
            var cam = Camera.main; if (cam == null || cables.Count == 0) return;
            float far = cableFar * (NBPerf.Tier >= 3 ? 1.5f : 1f);
            bool near = (cam.transform.position - transform.position).sqrMagnitude < far * far;
            foreach (var r in cables) if (r != null && r.enabled != near) r.enabled = near;
        }
    }
}
