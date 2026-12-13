using UnityEngine;

namespace NightBuild
{
    /// Blinks (or glitches) a "_Color" on unlit far materials: aviation lights, a dead LED billboard. Some never light.
    public class NBBlinkColor : MonoBehaviour
    {
        public Color on = new Color(1f, 0.08f, 0.04f), off = new Color(0.05f, 0.01f, 0.01f);
        public float period = 1.6f, duty = 0.35f, phase;
        public bool glitch;
        Renderer r; MaterialPropertyBlock mpb; static readonly int Id = Shader.PropertyToID("_Color");
        void Start() { r = GetComponent<Renderer>(); mpb = new MaterialPropertyBlock(); }
        void Update()
        {
            if (r == null) return;
            bool lit = glitch ? Mathf.PerlinNoise(Time.time * 7f, phase) > 0.55f && Mathf.Repeat(Time.time + phase, 5f) > 1.2f
                              : Mathf.Repeat(Time.time / period + phase, 1f) < duty;
            r.GetPropertyBlock(mpb); mpb.SetColor(Id, lit ? on : off); r.SetPropertyBlock(mpb);
        }
    }
}
