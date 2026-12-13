using UnityEngine;
using System.Collections.Generic;

namespace NightBuild
{
    /// Small status LEDs on UNIT-7's boards: each LED material blinks on its own rhythm (green heartbeat, blue data flicker, red fault).
    public class NBBlinkLEDs : MonoBehaviour
    {
        readonly List<(Material m, Color e, int kind)> leds = new List<(Material, Color, int)>();

        void Start()
        {
            var seen = new HashSet<Material>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.materials;   // per-instance copies, so other robots/scenes are untouched
                for (int i = 0; i < ms.Length; i++)
                {
                    var m = ms[i]; if (m == null || seen.Contains(m)) continue;
                    string n = m.name.ToLowerInvariant();
                    if (!n.Contains("led") || !m.HasProperty("_EmissionColor")) continue;
                    seen.Add(m);
                    leds.Add((m, m.GetColor("_EmissionColor") * 0.35f, n.Contains("green") ? 0 : n.Contains("blue") ? 1 : 2));
                }
            }
        }

        void Update()
        {
            float t = Time.time;
            foreach (var (m, e, kind) in leds)
            {
                float k;
                if (kind == 0) k = Mathf.Repeat(t, 1.4f) < 0.12f || Mathf.Repeat(t - 0.25f, 1.4f) < 0.1f ? 1.4f : 0.35f;     // heartbeat
                else if (kind == 1) k = Mathf.PerlinNoise(t * 9f, 3.3f) > 0.5f ? 1.3f : 0.15f;                                 // data flicker
                else k = Mathf.Repeat(t, 0.9f) < 0.45f ? 1.2f : 0.08f;                                                        // fault blink
                m.SetColor("_EmissionColor", e * k);
            }
        }
    }
}
