using UnityEngine;

namespace NightBuild
{
    /// Wind-driven sway / swing on one local axis (hanging lamps, a swing, a porch door, loose sheet metal, a fluttering
    /// poster corner, laundry). Sine + slow Perlin gusts. Optional creak at the end of each swing.
    public class NBWindSway : MonoBehaviour
    {
        public Vector3 axis = Vector3.right;
        public float amplitude = 6f;          // degrees
        public float period = 2.6f;           // seconds per full swing
        public float gust = 0.6f;             // how much the wind modulates it (0..1)
        public float jitter = 0f;             // fast flutter on top (posters, sheets)
        public AudioClip creak; public float creakVolume = 0.5f;
        Quaternion rest; float seed, lastSign; AudioSource src;

        void Start()
        {
            rest = transform.localRotation; seed = Random.value * 50f;
            if (creak != null) { src = gameObject.AddComponent<AudioSource>(); src.spatialBlend = 1f; src.minDistance = 1f; src.maxDistance = 18f; src.rolloffMode = AudioRolloffMode.Linear; src.playOnAwake = false; src.dopplerLevel = 0f; }
        }

        void Update()
        {
            float t = Time.time;
            float w = Mathf.Lerp(1f, Mathf.PerlinNoise(seed, t * 0.12f) * 1.8f, gust);
            float s = Mathf.Sin((t + seed) * Mathf.PI * 2f / period);
            float a = amplitude * w * s + (jitter > 0f ? (Mathf.PerlinNoise(seed + 3f, t * 6f) - 0.5f) * jitter * w : 0f);
            transform.localRotation = rest * Quaternion.AngleAxis(a, axis);
            if (src != null && Mathf.Sign(s) != lastSign && Mathf.Abs(a) > amplitude * 0.5f && !src.isPlaying) src.PlayOneShot(creak, creakVolume * w);
            lastSign = Mathf.Sign(s);
        }
    }
}
