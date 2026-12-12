using UnityEngine;

namespace NightBuild
{
    /// Tension by contrast: a sub-bass swell (felt more than heard) and a faint high whine that rise slowly
    /// toward a beat and then cut, plus "dead air" — the room tone and lamp buzz drop out just before a reveal.
    public class NBTension : MonoBehaviour
    {
        public static NBTension Instance { get; private set; }
        AudioSource sub, whine;
        float level, target, rate = 0.05f;

        public static NBTension Get()
        {
            if (Instance == null) Instance = new GameObject("NBTension").AddComponent<NBTension>();
            return Instance;
        }

        void Awake()
        {
            Instance = this;
            sub = Loop(MakeSub()); whine = Loop(MakeWhine());
        }

        AudioSource Loop(AudioClip c)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = c; s.loop = true; s.volume = 0f; s.spatialBlend = 0f; s.Play();
            return s;
        }

        /// Rise to full over `seconds`.
        public void Build(float seconds, float to = 1f) { target = to; rate = Mathf.Max(0.01f, (to - level) / Mathf.Max(0.1f, seconds)); }
        /// Cut it dead (the hit, or the silence, takes over).
        public void Cut() { target = 0f; level = 0f; rate = 1f; }
        /// Fade away slowly.
        public void Release(float seconds = 3f) { target = 0f; rate = Mathf.Max(0.01f, level / Mathf.Max(0.1f, seconds)); }

        /// Room tone and lamp buzz out for `seconds` (the ear notices the silence), then back.
        public static void DeadAir(float seconds)
        {
            var n = NBNightManager.Instance; if (n == null) return;
            n.DuckTarget = 0f; n.CancelInvoke("Unduck"); n.Invoke("Unduck", seconds);
        }

        void Update()
        {
            level = Mathf.MoveTowards(level, target, rate * Time.deltaTime);
            float k = level * level;   // perceived loudness rises late
            float v = NBMenu.VoiceVolume > 0f ? 1f : 1f;
            sub.volume = k * 0.55f * v;
            whine.volume = k * 0.05f * v;
        }

        static AudioClip MakeSub()
        {
            const int R = 44100; const float L = 8f; int n = (int)(R * L);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)R;
                // 32 Hz and 33.25 Hz beat slowly against each other; a faint 64 Hz overtone so small speakers hear something
                d[i] = (Mathf.Sin(2 * Mathf.PI * 32f * t) * 0.6f + Mathf.Sin(2 * Mathf.PI * 33.25f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 64f * t) * 0.18f) * 0.8f;
            }
            var c = AudioClip.Create("nb_sub", n, 1, R, false); c.SetData(d, 0); return c;
        }

        static AudioClip MakeWhine()
        {
            const int R = 44100; const float L = 8f; int n = (int)(R * L);
            var d = new float[n]; float ph1 = 0f, ph2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)R;
                // two close, string-like high tones with a slow vibrato (whole cycles in 8 s, so it loops)
                float vib = Mathf.Sin(2 * Mathf.PI * 0.375f * t) * 4f;
                ph1 += (2637f + vib) / R; ph2 += (2650.5f - vib) / R;
                float s = Mathf.Sin(2 * Mathf.PI * ph1) + Mathf.Sin(2 * Mathf.PI * ph2) * 0.7f;
                s += Mathf.Sin(2 * Mathf.PI * ph1 * 0.5f) * 0.3f;
                d[i] = s * 0.35f;
            }
            var c = AudioClip.Create("nb_whine", n, 1, R, false); c.SetData(d, 0); return c;
        }
    }
}
