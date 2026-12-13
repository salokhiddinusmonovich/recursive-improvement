using UnityEngine;

namespace NightBuild
{
    /// Turns fog cards to face the camera around Y (cheap: a few dozen transforms) and fades them when close.
    public class NBFogCards : MonoBehaviour
    {
        public float fadeNear = 4f, fadeFar = 9f;
        public bool fade = true;   // false: only turn to the camera (the alpha belongs to someone else, e.g. a lamp)
        Transform[] cards; Renderer[] rends; MaterialPropertyBlock mpb; float baseA;
        static readonly int BaseId = Shader.PropertyToID("_BaseColor");
        Color baseC;

        void Start()
        {
            int n = transform.childCount;
            cards = new Transform[n]; rends = new Renderer[n];
            for (int i = 0; i < n; i++) { cards[i] = transform.GetChild(i); rends[i] = cards[i].GetComponent<Renderer>(); }
            mpb = new MaterialPropertyBlock();
            if (n > 0 && rends[0] != null && rends[0].sharedMaterial != null) baseC = rends[0].sharedMaterial.GetColor(BaseId);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || cards == null) return;
            Vector3 cp = cam.transform.position;
            for (int i = 0; i < cards.Length; i++)
            {
                var t = cards[i];
                Vector3 d = t.position - cp; d.y = 0f;
                float dist = d.magnitude;
                if (dist > 0.01f) t.rotation = Quaternion.LookRotation(d / dist, Vector3.up);
                if (fade && rends[i] != null)
                {
                    float k = Mathf.Clamp01((dist - fadeNear) / (fadeFar - fadeNear));
                    rends[i].GetPropertyBlock(mpb);
                    var c = baseC; c.a *= k;
                    mpb.SetColor(BaseId, c);
                    rends[i].SetPropertyBlock(mpb);
                }
            }
        }
    }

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
            else k = Mathf.Repeat(Time.time + seed, 1.6f) < 0.5f ? 1f : 0.05f;
            mat.SetColor("_EmissionColor", color * intensity * k);
            if (linkedLight != null) linkedLight.intensity = lightBase * k;
        }
    }

    /// Keeps a drizzle particle box around the camera.
    public class NBFollowCamera : MonoBehaviour
    {
        public Vector3 offset = new Vector3(0, 6f, 0);
        void LateUpdate() { var c = Camera.main; if (c != null) transform.position = c.transform.position + offset; }
    }
}
