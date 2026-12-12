using UnityEngine;

namespace NightBuild
{
    public enum NBSting { Hit, Riser, Drop, Whoosh, Shriek, Reveal }

    /// Procedural sounds for the new events, plus music stingers and a tension drone
    /// whose volume follows the director's tension. All generated once at start (no files).
    public class NBStingers : MonoBehaviour
    {
        public static NBStingers Instance { get; private set; }

        public AudioClip hit, riser, drop, whoosh, shriek, reveal, drone;
        public AudioClip doorKnock, doorBang, doorCreak, lockClick, handleRattle;
        public AudioClip fuseClunk, sparks, flashPop, shutter, paper, gasp, breathOut, breathIn;
        public AudioClip metalStep, typing, phoneBuzz, clank, laugh;

        AudioSource sting, droneSrc, droneSrc2;
        public float DroneTarget { get; set; }

        void Awake()
        {
            Instance = this;
            hit = NBSfx.Hit(); riser = NBSfx.Riser(); drop = NBSfx.Drop(); whoosh = NBSfx.Whoosh();
            shriek = NBSfx.Shriek(); reveal = NBSfx.Reveal(); drone = NBSfx.Drone();
            doorKnock = NBSfx.Knock(3, 0.28f); doorBang = NBSfx.Bang(); doorCreak = NBSfx.Creak();
            lockClick = NBSfx.LockClick(); handleRattle = NBSfx.Rattle();
            fuseClunk = NBSfx.Clunk(); sparks = NBSfx.Sparks(); flashPop = NBSfx.FlashPop(); shutter = NBSfx.Shutter();
            paper = NBSfx.Paper(); gasp = NBSfx.Gasp(); breathOut = NBSfx.Breath(false); breathIn = NBSfx.Breath(true);
            metalStep = NBSfx.MetalStep(); typing = NBSfx.Typing(); phoneBuzz = NBSfx.PhoneBuzz(); clank = NBSfx.Clank();
            laugh = NBSfx.MechLaugh();

            sting = gameObject.AddComponent<AudioSource>();
            sting.spatialBlend = 0f;
            droneSrc = Loop(drone, 1f);
            droneSrc2 = Loop(drone, 0.5f); // an octave down, for the deep end
        }

        AudioSource Loop(AudioClip c, float pitch)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = c; s.loop = true; s.volume = 0f; s.pitch = pitch; s.spatialBlend = 0f; s.Play();
            return s;
        }

        void Update()
        {
            float target = DroneTarget;
            var n = NBNightManager.Instance;
            if (n != null && n.State != NBNightManager.GameState.Playing) target = 0f;
            droneSrc.volume = Mathf.MoveTowards(droneSrc.volume, target * 0.22f, Time.deltaTime * 0.15f);
            droneSrc2.volume = Mathf.MoveTowards(droneSrc2.volume, Mathf.Max(0f, target - 0.5f) * 0.4f, Time.deltaTime * 0.15f);
        }

        public void Play(NBSting s, float volume = 1f)
        {
            AudioClip c = null;
            switch (s)
            {
                case NBSting.Hit: c = hit; break;
                case NBSting.Riser: c = riser; break;
                case NBSting.Drop: c = drop; break;
                case NBSting.Whoosh: c = whoosh; break;
                case NBSting.Shriek: c = shriek; break;
                case NBSting.Reveal: c = reveal; break;
            }
            if (c != null) sting.PlayOneShot(c, volume);
        }

        public void Ui(AudioClip c, float volume = 1f) { if (c != null) sting.PlayOneShot(c, volume); }

        /// One-shot 3D sound with custom range (PlayClipAtPoint can't set it).
        public static AudioSource At(AudioClip c, Vector3 pos, float volume = 1f, float maxDist = 12f, float pitch = 1f)
        {
            if (c == null) return null;
            var g = new GameObject("sfx_" + c.name);
            g.transform.position = pos;
            var s = g.AddComponent<AudioSource>();
            s.clip = c; s.volume = volume; s.pitch = pitch; s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 0.4f; s.maxDistance = maxDist; s.dopplerLevel = 0f;
            s.Play();
            Destroy(g, c.length / Mathf.Max(0.1f, pitch) + 0.1f);
            return s;
        }
    }

    /// The generators. Same style as NBAudio: math in, AudioClip out.
    public static class NBSfx
    {
        const int Rate = 44100;
        static System.Random rng = new System.Random(1337);
        static float N() { return (float)(rng.NextDouble() * 2.0 - 1.0); }
        static float Sin(float f, float t) { return Mathf.Sin(2f * Mathf.PI * f * t); }

        static AudioClip Make(string name, float seconds, System.Func<float, float> f)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) { data[i] = f(i / (float)Rate); peak = Mathf.Max(peak, Mathf.Abs(data[i])); }
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ---------- music stingers ----------

        /// Orchestral-ish "stab": low boom + dissonant cluster + noise burst.
        public static AudioClip Hit()
        {
            float[] fr = { 55f, 58.3f, 110f, 116.5f, 155.6f, 233f };
            return Make("st_hit", 2.6f, t =>
            {
                float s = 0f;
                foreach (var f in fr) s += Mathf.Repeat(f * t + Mathf.Sin(t * 3f) * 0.02f, 1f) * 2f - 1f;
                s *= 0.18f * Mathf.Exp(-t * 1.6f);
                float boom = Sin(42f * Mathf.Exp(-t * 0.6f), t) * Mathf.Exp(-t * 2.5f) * 1.2f;
                float burst = N() * Mathf.Exp(-t * 12f) * 0.8f;
                return (float)System.Math.Tanh((s + boom + burst) * 1.6f);
            });
        }

        /// Rising pitch + swelling noise, ends abruptly (put a hit right after it).
        public static AudioClip Riser()
        {
            float p1 = 0f, p2 = 0f, lp = 0f;
            const float L = 3.2f;
            return Make("st_riser", L, t =>
            {
                float k = t / L;
                float f = Mathf.Lerp(80f, 900f, k * k);
                p1 += f / Rate; p2 += f * 1.06f / Rate;
                lp += (N() - lp) * Mathf.Lerp(0.02f, 0.6f, k);
                float s = (Mathf.Repeat(p1, 1f) - 0.5f) + (Mathf.Repeat(p2, 1f) - 0.5f) + lp * 0.8f;
                return s * k * k * (t < L - 0.02f ? 1f : 0f);
            });
        }

        /// Sub drop: a falling sine you feel more than hear.
        public static AudioClip Drop()
        {
            float p = 0f;
            return Make("st_drop", 2.5f, t =>
            {
                p += Mathf.Lerp(90f, 24f, t / 2.5f) / Rate;
                return Mathf.Sin(2f * Mathf.PI * p) * Mathf.Clamp01(t * 30f) * (1f - t / 2.5f);
            });
        }

        public static AudioClip Whoosh()
        {
            float lp = 0f;
            return Make("st_whoosh", 1.1f, t =>
            {
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.1f));
                lp += (N() - lp) * (0.05f + env * 0.4f);
                return lp * env * env;
            });
        }

        /// Violin-like screech cluster (bowed metal).
        public static AudioClip Shriek()
        {
            float[] fr = { 1240f, 1310f, 1395f, 1480f };
            float[] ph = new float[4];
            return Make("st_shriek", 1.6f, t =>
            {
                float s = 0f;
                for (int i = 0; i < 4; i++)
                {
                    ph[i] += fr[i] * (1f + 0.012f * Mathf.Sin(t * (31f + i * 7f))) / Rate;
                    s += Mathf.Repeat(ph[i], 1f) * 2f - 1f;
                }
                float env = Mathf.Clamp01(t * 25f) * Mathf.Exp(-t * 1.8f);
                return (s * 0.3f + N() * 0.15f) * env;
            });
        }

        /// Soft reverse-cymbal swell + bell, for "you found something".
        public static AudioClip Reveal()
        {
            return Make("st_reveal", 2.4f, t =>
            {
                float swell = t < 1.2f ? N() * (t / 1.2f) * (t / 1.2f) * 0.5f : 0f;
                float bt = t - 1.2f;
                float bell = bt > 0f ? (Sin(659f, bt) + Sin(1318f * 1.003f, bt) * 0.4f + Sin(987f, bt) * 0.5f) * Mathf.Exp(-bt * 2.2f) : 0f;
                return swell + bell * 0.6f;
            });
        }

        /// 8 s seamless dissonant drone (loops).
        public static AudioClip Drone()
        {
            const float L = 8f;
            float lp = 0f;
            return Make("st_drone", L, t =>
            {
                // whole cycles in 8 s: frequencies are multiples of 1/8 Hz
                float s = Sin(55f, t) * 0.5f + Sin(58.25f, t) * 0.4f + Sin(82.5f, t) * 0.25f + Sin(116.5f, t) * 0.15f;
                s *= 0.75f + 0.25f * Sin(0.25f, t);
                lp = lp * 0.999f + N() * 0.001f;
                return s + lp * 4f;
            });
        }

        // ---------- foley ----------

        public static AudioClip Knock(int count, float gap)
        {
            return Make("sf_knock", count * gap + 0.4f, t =>
            {
                float v = 0f;
                for (int i = 0; i < count; i++)
                {
                    float d = t - i * gap - Random.Range(0f, 0.01f);
                    if (d > 0f) v += (Sin(95f, d) * 1.2f + Sin(190f, d) * 0.4f + N() * 0.5f) * Mathf.Exp(-d * 28f);
                }
                return v;
            });
        }

        public static AudioClip Bang()
        {
            return Make("sf_bang", 1.2f, t =>
            {
                float v = (Sin(60f, t) * 1.3f + Sin(131f, t) * 0.5f + N()) * Mathf.Exp(-t * 9f);
                v += Sin(420f, t) * Mathf.Exp(-t * 4f) * 0.2f; // door panel ringing
                return (float)System.Math.Tanh(v * 2f);
            });
        }

        public static AudioClip Creak()
        {
            float p = 0f;
            return Make("sf_creak", 2.2f, t =>
            {
                float f = 180f + 140f * Mathf.PerlinNoise(t * 2.5f, 0.5f) + 30f * Mathf.Sin(t * 9f);
                p += f / Rate;
                float stick = Mathf.Repeat(p, 1f) < 0.12f ? 1f : -0.15f; // stick-slip pulses
                float env = Mathf.Clamp01(t * 6f) * Mathf.Clamp01((2.2f - t) * 3f);
                return (stick + N() * 0.2f) * env * (0.5f + 0.5f * Mathf.PerlinNoise(t * 7f, 2f));
            });
        }

        public static AudioClip LockClick()
        {
            return Make("sf_lock", 0.35f, t =>
            {
                float a = (N() * 0.6f + Sin(2600f, t)) * Mathf.Exp(-t * 90f);
                float d = t - 0.13f;
                float b = d > 0f ? (N() * 0.7f + Sin(1800f, d) + Sin(300f, d) * 0.6f) * Mathf.Exp(-d * 60f) : 0f;
                return a + b;
            });
        }

        public static AudioClip Rattle()
        {
            return Make("sf_rattle", 1.3f, t =>
            {
                float pulse = Mathf.Max(0f, Mathf.Sin(t * 2f * Mathf.PI * 9f));
                pulse = pulse > 0.92f ? 1f : 0f;
                return (N() * 0.6f + Sin(1400f, t) * 0.4f + Sin(220f, t) * 0.3f) * pulse * Mathf.Clamp01((1.3f - t) * 3f);
            });
        }

        public static AudioClip Clunk()
        {
            return Make("sf_clunk", 0.8f, t => (Sin(70f, t) + Sin(140f, t) * 0.5f + N() * 0.6f * Mathf.Exp(-t * 40f)) * Mathf.Exp(-t * 9f));
        }

        public static AudioClip Sparks()
        {
            return Make("sf_sparks", 1.2f, t =>
            {
                float crackle = Random.value < 0.02f + 0.1f * Mathf.Exp(-t * 4f) ? N() * 3f : 0f;
                return (crackle + N() * 0.15f) * Mathf.Clamp01((1.2f - t) * 2f);
            });
        }

        public static AudioClip FlashPop()
        {
            // capacitor whine up, then pop
            float p = 0f;
            return Make("sf_flash", 0.7f, t =>
            {
                if (t < 0.45f) { p += Mathf.Lerp(3000f, 9000f, t / 0.45f) / Rate; return Mathf.Sin(2 * Mathf.PI * p) * 0.08f; }
                float d = t - 0.45f;
                return (N() + Sin(120f, d)) * Mathf.Exp(-d * 30f);
            });
        }

        public static AudioClip Shutter()
        {
            return Make("sf_shutter", 0.25f, t =>
            {
                float a = N() * Mathf.Exp(-t * 120f);
                float d = t - 0.09f;
                float b = d > 0f ? N() * Mathf.Exp(-d * 90f) * 0.8f : 0f;
                return a + b;
            });
        }

        public static AudioClip Paper()
        {
            float lp = 0f;
            return Make("sf_paper", 0.7f, t =>
            {
                lp += (N() - lp) * 0.5f;
                float crinkle = Mathf.PerlinNoise(t * 60f, 1f);
                return lp * crinkle * crinkle * Mathf.Clamp01((0.7f - t) * 4f);
            });
        }

        public static AudioClip Gasp()
        {
            float lp = 0f;
            return Make("sf_gasp", 1.1f, t =>
            {
                lp += (N() - lp) * 0.3f;
                float env = t < 0.25f ? t / 0.25f : Mathf.Exp(-(t - 0.25f) * 3f);
                float voice = Sin(220f + 60f * t, t) * 0.08f;
                return (lp + voice) * env;
            });
        }

        public static AudioClip Breath(bool inhale)
        {
            float lp = 0f;
            return Make(inhale ? "sf_breath_in" : "sf_breath_out", 1.4f, t =>
            {
                lp += (N() - lp) * (inhale ? 0.25f : 0.15f);
                float env = Mathf.Sin(Mathf.PI * t / 1.4f);
                return lp * env * env;
            });
        }

        public static AudioClip MetalStep()
        {
            return Make("sf_mstep", 0.35f, t => (Sin(110f, t) * 0.8f + Sin(780f, t) * 0.25f + Sin(1650f, t) * 0.12f + N() * 0.5f * Mathf.Exp(-t * 60f)) * Mathf.Exp(-t * 16f));
        }

        public static AudioClip Typing()
        {
            float[] hits = new float[22];
            for (int i = 0; i < hits.Length; i++) hits[i] = i * 0.09f + (float)rng.NextDouble() * 0.04f;
            return Make("sf_typing", 2.2f, t =>
            {
                float v = 0f;
                foreach (var h in hits) { float d = t - h; if (d > 0f && d < 0.05f) v += N() * Mathf.Exp(-d * 200f); }
                return v;
            });
        }

        /// Old bell phone: two short rings, a pause (loops, 4 s).
        public static AudioClip PhoneRing()
        {
            return Make("sf_ring", 4f, t =>
            {
                bool on = t < 0.4f || (t > 0.6f && t < 1.0f);
                if (!on) return 0f;
                float strike = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 20f * t)); // the hammer, 20 Hz
                return (Sin(1100f, t) + Sin(1480f, t) * 0.7f) * (0.6f + 0.4f * strike) * 0.5f;
            });
        }

        /// Seamless 6 s loop: AM static with a faint, warbling old song under it.
        public static AudioClip RadioLoop()
        {
            const float L = 6f;
            float lp = 0f;
            float[] mel = { 392f, 440f, 349.2f, 329.6f, 392f, 293.7f };
            return Make("sf_radio", L, t =>
            {
                lp += (N() - lp) * 0.3f;
                float note = mel[(int)(t / 1f) % mel.Length];
                float wob = 1f + 0.006f * Mathf.Sin(t * 2f * Mathf.PI * 0.5f);
                float music = (Sin(note * wob, t) * 0.5f + Sin(note * 2f * wob, t) * 0.15f + Sin(note * 0.5f, t) * 0.25f) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 4f * t));
                float fade = Mathf.Clamp01(Mathf.Repeat(t, 1f) * 20f) * Mathf.Clamp01((1f - Mathf.Repeat(t, 1f)) * 6f);
                float crackle = Random.value < 0.002f ? N() * 2f : 0f;
                return lp * 0.5f + music * fade * 0.35f + crackle;
            });
        }

        /// Dozens of servos waking up, layered (the epilogue).
        public static AudioClip ManyServos()
        {
            float[] ph = new float[12];
            return Make("sf_many_servos", 5f, t =>
            {
                float s = 0f;
                for (int i = 0; i < 12; i++)
                {
                    float start = i * 0.35f;
                    if (t < start) continue;
                    float d = t - start;
                    float f = 240f + i * 37f + 400f * Mathf.PingPong(d * (1.3f + i * 0.1f), 1f);
                    ph[i] += f / Rate;
                    s += (Mathf.Repeat(ph[i], 1f) * 2f - 1f) * Mathf.Clamp01(d * 4f) * Mathf.Exp(-d * 0.5f) * 0.15f;
                }
                return s * Mathf.Clamp01((5f - t) * 2f);
            });
        }

        public static AudioClip PhoneBuzz()
        {
            return Make("sf_phone", 1.4f, t =>
            {
                bool on = Mathf.Repeat(t, 0.7f) < 0.4f;
                return on ? (Mathf.Sign(Sin(150f, t)) * 0.4f + N() * 0.1f) * (0.6f + 0.4f * Sin(9f, t)) : 0f;
            });
        }

        public static AudioClip Clank()
        {
            return Make("sf_clank", 1.0f, t => (Sin(523f, t) + Sin(1347f, t) * 0.6f + Sin(2290f, t) * 0.3f + N() * Mathf.Exp(-t * 80f)) * Mathf.Exp(-t * 5f));
        }

        /// Stuttering synthetic "ha... ha... ha".
        public static AudioClip MechLaugh()
        {
            float p = 0f;
            return Make("sf_laugh", 2.0f, t =>
            {
                float syl = Mathf.Repeat(t, 0.32f);
                float env = syl < 0.18f ? Mathf.Sin(Mathf.PI * syl / 0.18f) : 0f;
                float f = 140f - t * 20f;
                p += f / Rate;
                float buzz = Mathf.Repeat(p, 1f) * 2f - 1f;
                float bitcrush = Mathf.Round(buzz * 4f) / 4f;
                return (bitcrush * 0.7f + N() * 0.3f) * env * Mathf.Clamp01((2f - t) * 2f);
            });
        }
    }
}
