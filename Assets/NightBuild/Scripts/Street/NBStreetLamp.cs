using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// One street light: the real light, the glowing lens, the fake light cone and its buzz.
    /// Steady, flickering (Perlin dips) or dead; can be killed with a flicker-out by the street script.
    public class NBStreetLamp : MonoBehaviour
    {
        public enum Mode { Steady, Flicker, Dead }

        public Light lightSrc;
        public Renderer[] lens;          // emissive parts (MaterialPropertyBlock drives _EmissionColor)
        public Renderer beam;            // fake cone/halo (transparent, additive)
        public Renderer[] beams;         // more fog glow cards (big halo, light cone) faded with the lamp
        public AudioSource buzz;
        public Mode mode = Mode.Steady;
        public Color emission = new Color(1f, 0.55f, 0.18f) * 3f;
        public float flickerRate = 1f;
        [Tooltip("Shadows allowed on this lamp when it is one of the nearest (NBStreetGame picks them).")]
        public bool shadowCandidate = true;

        public bool IsDead => mode == Mode.Dead && level <= 0.001f;
        public float Level => level;

        float baseIntensity, beamAlpha = -1f, level = 1f, seed, buzzVol, nextCrackle;
        MaterialPropertyBlock mpb;
        Color beamColor; Color[] beamsColor;
        Coroutine killing;
        static readonly int EmId = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseId = Shader.PropertyToID("_BaseColor");

        /// set by NBStreetPerf: a far lamp keeps its glowing lens and halo but no realtime light
        [System.NonSerialized] public bool perfOff;

        void Awake()
        {
            mpb = new MaterialPropertyBlock();
            seed = Random.value * 100f;
            if (lightSrc != null) baseIntensity = lightSrc.intensity;
            if (beam != null && beam.sharedMaterial != null && beam.sharedMaterial.HasProperty(BaseId))
            { beamColor = beam.sharedMaterial.GetColor(BaseId); beamAlpha = beamColor.a; }
            if (beams != null)
            {
                beamsColor = new Color[beams.Length];
                for (int i = 0; i < beams.Length; i++) if (beams[i] != null && beams[i].sharedMaterial != null) beamsColor[i] = beams[i].sharedMaterial.GetColor(BaseId);
            }
            if (buzz != null) buzzVol = buzz.volume;
            if (mode == Mode.Dead) { level = 0f; }
            Apply(level);
        }

        void Update()
        {
            if (killing != null) return;
            switch (mode)
            {
                case Mode.Steady:
                    // sodium lamps are never perfectly still: a very slow, tiny breathing
                    Apply(0.96f + 0.04f * Mathf.PerlinNoise(seed, Time.time * 0.6f));
                    break;
                case Mode.Flicker:
                {
                    // a failing sodium tube: slow, irregular dips and now and then a brief dropout — never a strobe
                    float t = Time.time * flickerRate;
                    float dip = Mathf.PerlinNoise(seed, t * 0.55f);
                    float v = Mathf.Lerp(0.3f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.6f, dip)));
                    if (Mathf.PerlinNoise(seed + 31f, t * 1.7f) > 0.83f) v = 0.04f;              // short dropouts
                    if (v < 0.5f && level >= 0.5f && Time.time > nextCrackle && buzz != null && NBStreetAudio.Instance != null)
                    {
                        var c = NBStreetAudio.Instance.RandomFlicker();
                        if (c != null) buzz.PlayOneShot(c, 0.6f);
                        nextCrackle = Time.time + Random.Range(0.8f, 2.5f);
                    }
                    Apply(Mathf.Lerp(level, v, Time.deltaTime * 9f));
                    break;
                }
                case Mode.Dead:
                    Apply(0f);
                    break;
            }
        }

        public void Apply(float k)
        {
            level = k;
            if (lightSrc != null)
            {
                lightSrc.intensity = baseIntensity * k;
                lightSrc.enabled = k > 0.01f && !perfOff;
            }
            if (lens != null)
            {
                foreach (var r in lens)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor(EmId, emission * Mathf.Max(0.002f, k));
                    r.SetPropertyBlock(mpb);
                }
            }
            if (beam != null && beamAlpha >= 0f)
            {
                beam.enabled = k > 0.02f;
                beam.GetPropertyBlock(mpb);
                var c = beamColor; c.a = beamAlpha * k;
                mpb.SetColor(BaseId, c);
                beam.SetPropertyBlock(mpb);
            }
            if (beams != null && beamsColor != null)
                for (int i = 0; i < beams.Length; i++)
                {
                    var r = beams[i]; if (r == null) continue;
                    r.enabled = k > 0.02f;
                    r.GetPropertyBlock(mpb);
                    var c = beamsColor[i]; c.a *= k;
                    mpb.SetColor(BaseId, c);
                    r.SetPropertyBlock(mpb);
                }
            if (buzz != null) buzz.volume = buzzVol * Mathf.Clamp01(k * 1.2f);
        }

        /// Flickers for 'seconds', then goes dark for good (with a pop of the buzz).
        public void Kill(float seconds = 1.2f, AudioClip pop = null)
        {
            if (mode == Mode.Dead) return;
            if (killing != null) StopCoroutine(killing);
            killing = StartCoroutine(KillRoutine(seconds, pop));
        }

        IEnumerator KillRoutine(float seconds, AudioClip pop)
        {
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                // it gives up: a sag, a couple of slow stutters, out (no fast blinking)
                float n = Mathf.PerlinNoise(seed, Time.time * 3.5f);
                float fade = 1f - t / seconds;
                if (n < 0.4f && Time.time > nextCrackle && buzz != null && NBStreetAudio.Instance != null) { var c = NBStreetAudio.Instance.RandomFlicker(); if (c != null) buzz.PlayOneShot(c, 0.7f); nextCrackle = Time.time + 0.5f; }
                float target = n > 0.4f ? fade : fade * 0.15f;
                Apply(Mathf.Lerp(level, target, Time.deltaTime * 14f));
                yield return null;
            }
            if (pop != null && buzz != null) buzz.PlayOneShot(pop, 0.9f);
            mode = Mode.Dead;
            Apply(0f);
            if (buzz != null) buzz.Stop();
            killing = null;
        }

        /// Lights back on (not used in v1 but handy for retries).
        public void Revive() { if (killing != null) StopCoroutine(killing); killing = null; mode = Mode.Steady; if (buzz != null && !buzz.isPlaying && buzz.clip != null) buzz.Play(); Apply(1f); }
    }
}
