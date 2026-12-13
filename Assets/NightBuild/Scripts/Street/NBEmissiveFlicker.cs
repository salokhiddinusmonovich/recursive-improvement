using UnityEngine;

namespace NightBuild
{
    /// Flickers one emissive material slot on a renderer (a TV through a window, an aviation light on the chimney).
    public class NBEmissiveFlicker : MonoBehaviour
    {
        public enum Kind { TV, Blink }
        public Kind kind = Kind.TV;
        public int materialIndex;
        public Color color = new Color(0.35f, 0.5f, 0.9f);
        public float intensity = 1f;
        public Light linkedLight;
        Material mat; float seed, lightBase;

        void Start()
        {
            var r = GetComponent<Renderer>();
            if (r == null) { enabled = false; return; }
            var ms = r.materials;   // instance just this renderer's copy
            if (materialIndex >= ms.Length) { enabled = false; return; }
            mat = ms[materialIndex];
            seed = Random.value * 50f;
            if (linkedLight != null) lightBase = linkedLight.intensity;
        }

        void Update()
        {
            if (mat == null) return;
            float k;
            if (kind == Kind.TV)
            {
                // TV light: cuts every couple of seconds, brightness jitter, slight colour shift
                float cut = Mathf.Floor(Time.time / 1.7f + seed);
                float baseK = 0.55f + 0.45f * Mathf.Repeat(Mathf.Sin(cut * 12.9898f) * 43758.5453f, 1f);
                k = baseK * (0.85f + 0.15f * Mathf.PerlinNoise(seed, Time.time * 9f));
            }
            else
            {
                // a bad contact: mostly on, slow sags, a brief dropout now and then (no regular blinking)
                k = Mathf.Lerp(0.45f, 1f, Mathf.PerlinNoise(seed, Time.time * 0.5f));
                if (Mathf.PerlinNoise(seed + 17f, Time.time * 1.6f) > 0.8f) k = 0.05f;
            }
            mat.SetColor("_EmissionColor", color * intensity * k);
            if (linkedLight != null) linkedLight.intensity = lightBase * k;
        }
    }
}
