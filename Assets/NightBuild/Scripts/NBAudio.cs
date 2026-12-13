using UnityEngine;

namespace NightBuild
{
    /// Every method first returns a real recorded clip from Resources/Audio/Core (see NBRealAudio,
    /// random variant per call). The procedural code below is only the fallback when no file exists.
    /// Drop your own clips into NBNightManager / NBRobot fields to replace them.
    public static class NBAudio
    {
        const int Rate = 44100;
        static System.Random rng = new System.Random(7);
        static float Noise() { return (float)(rng.NextDouble() * 2.0 - 1.0); }

        static AudioClip Make(string name, float seconds, System.Func<float, int, float> f, bool normalize = true)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                data[i] = f(i / (float)Rate, i);
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            if (normalize) for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip Beep()
        {
            var real = NBRealAudio.Get("Beep"); if (real != null) return real;
            return Make("nb_beep", 0.34f, (t, i) =>
            {
                float env = (t < 0.12f) ? 1f : (t > 0.2f && t < 0.32f ? 1f : 0f);
                return Mathf.Sin(2 * Mathf.PI * 880f * t) * env * 0.5f;
            });
        }

        public static AudioClip KeyClick()
        {
            var real = NBRealAudio.Get("KeyClick"); if (real != null) return real;
            return Make("nb_click", 0.035f, (t, i) => Noise() * Mathf.Exp(-t * 180f));
        }

        public static AudioClip Servo()
        {
            var real = NBRealAudio.Get("Servo"); if (real != null) return real;
            // whiny servo motors + metal knocks
            float phase = 0f;
            return Make("nb_servo", 1.4f, (t, i) =>
            {
                float f = 260f + 520f * Mathf.PingPong(t * 1.7f, 1f) + 40f * Mathf.Sin(t * 37f);
                phase += f / Rate;
                float whine = (Mathf.Repeat(phase, 1f) * 2f - 1f) * 0.25f + Mathf.Sin(2 * Mathf.PI * phase * 2f) * 0.15f;
                float env = Mathf.Clamp01(t * 8f) * Mathf.Clamp01((1.4f - t) * 4f);
                float knock = 0f;
                float[] hits = { 0.05f, 0.42f, 0.9f, 1.22f };
                foreach (var h in hits) if (t > h) knock += Noise() * Mathf.Exp(-(t - h) * 60f) * 0.9f + Mathf.Sin(2 * Mathf.PI * 140f * (t - h)) * Mathf.Exp(-(t - h) * 25f) * 0.6f;
                return whine * env + knock;
            });
        }

        public static AudioClip Buzz()
        {
            var real = NBRealAudio.Get("Buzz"); if (real != null) return real;
            return Make("nb_buzz", 0.35f, (t, i) =>
            {
                float s = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 100f * t)) * 0.5f + Noise() * 0.3f;
                return s * Mathf.Clamp01((0.35f - t) * 10f) * (0.6f + 0.4f * Mathf.PerlinNoise(t * 60f, 0.3f));
            });
        }

        public static AudioClip Hum()
        {
            var real = NBRealAudio.Get("Hum"); if (real != null) return real;
            // loopable electrical room hum (4 s, whole number of cycles)
            float lp = 0f;
            return Make("nb_hum", 4f, (t, i) =>
            {
                lp = lp * 0.995f + Noise() * 0.005f;
                return Mathf.Sin(2 * Mathf.PI * 50f * t) * 0.4f + Mathf.Sin(2 * Mathf.PI * 100f * t) * 0.25f + Mathf.Sin(2 * Mathf.PI * 150f * t) * 0.08f + lp * 6f;
            });
        }

        public static AudioClip RoomTone()
        {
            var real = NBRealAudio.Get("RoomTone"); if (real != null) return real;
            float b = 0f;
            return Make("nb_room", 6f, (t, i) =>
            {
                b = Mathf.Clamp(b + Noise() * 0.02f, -1f, 1f) * 0.998f;
                // fade loop seam
                float seam = Mathf.Clamp01(t * 4f) * Mathf.Clamp01((6f - t) * 4f);
                return b * seam;
            });
        }

        public static AudioClip Heartbeat()
        {
            var real = NBRealAudio.Get("Heartbeat"); if (real != null) return real;
            return Make("nb_heart", 0.85f, (t, i) =>
            {
                float a = t < 0.25f ? Mathf.Sin(2 * Mathf.PI * 55f * t) * Mathf.Exp(-t * 22f) : 0f;
                float t2 = t - 0.24f;
                float b = t2 > 0f ? Mathf.Sin(2 * Mathf.PI * 48f * t2) * Mathf.Exp(-t2 * 20f) * 0.75f : 0f;
                return a + b;
            });
        }

        public static AudioClip Footstep()
        {
            var real = NBRealAudio.Get("Footstep"); if (real != null) return real;
            return Make("nb_step", 0.18f, (t, i) => (Noise() * 0.5f + Mathf.Sin(2 * Mathf.PI * 80f * t)) * Mathf.Exp(-t * 35f));
        }

        public static AudioClip PowerDown()
        {
            var real = NBRealAudio.Get("PowerDown"); if (real != null) return real;
            float phase = 0f;
            return Make("nb_powerdown", 1.8f, (t, i) =>
            {
                float f = Mathf.Lerp(420f, 30f, t / 1.8f);
                phase += f / Rate;
                return Mathf.Sin(2 * Mathf.PI * phase) * (1f - t / 1.8f) + Noise() * 0.05f;
            });
        }

        public static AudioClip Scream()
        {
            var real = NBRealAudio.Get("Scream"); if (real != null) return real;
            float p1 = 0f, p2 = 0f;
            return Make("nb_scream", 1.8f, (t, i) =>
            {
                float f1 = Mathf.Lerp(1400f, 300f, t / 1.8f) * (1f + 0.08f * Mathf.Sin(t * 70f));
                float f2 = f1 * 1.49f;
                p1 += f1 / Rate; p2 += f2 / Rate;
                float saw = (Mathf.Repeat(p1, 1f) * 2f - 1f) + (Mathf.Repeat(p2, 1f) * 2f - 1f) * 0.7f;
                float s = saw * 0.6f + Noise() * 0.8f;
                s = (float)System.Math.Tanh(s * 3f);
                float env = Mathf.Clamp01(t * 40f) * Mathf.Clamp01((1.8f - t) * 2f);
                return s * env;
            });
        }

        public static AudioClip Glitch()
        {
            var real = NBRealAudio.Get("Glitch"); if (real != null) return real;
            return Make("nb_glitch", 0.5f, (t, i) =>
            {
                float step = Mathf.Floor(t * 40f);
                float f = 200f + Mathf.Repeat(step * 733f, 1500f);
                return Mathf.Sign(Mathf.Sin(2 * Mathf.PI * f * t)) * 0.4f * (Mathf.Repeat(step, 3f) < 2f ? 1f : 0f);
            });
        }
    
        public static AudioClip FingerTaps()
        {
            var real = NBRealAudio.Get("FingerTaps"); if (real != null) return real;
            float[] hits = { 0f, 0.12f, 0.24f, 0.36f, 0.9f, 1.02f, 1.14f, 1.26f, 1.8f, 1.92f, 2.04f, 2.16f };
            return Make("nb_taps", 2.4f, (t, i) =>
            {
                float v = 0f;
                foreach (var h in hits) if (t > h) { float d = t - h; v += (Noise() * 0.6f + Mathf.Sin(2 * Mathf.PI * 2400f * d) * 0.5f) * Mathf.Exp(-d * 260f); }
                return v;
            });
        }

        /// Breathy whisper-like noise (no words, the brain fills them in).
        public static AudioClip Whisper()
        {
            var real = NBRealAudio.Get("Whisper"); if (real != null) return real;
            float lp = 0f, lp2 = 0f;
            return Make("nb_whisper", 2.2f, (t, i) =>
            {
                float n = Noise();
                lp += (n - lp) * 0.35f;           // low-pass
                lp2 += (lp - lp2) * 0.04f;        // remove lows -> band
                float band = lp - lp2;
                float syll = Mathf.Max(0f, Mathf.Sin(t * 2f * Mathf.PI * 3.1f + Mathf.Sin(t * 5f) * 1.5f));
                float formant = 0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * (500f + 300f * Mathf.Sin(t * 7f)) * t);
                float env = Mathf.Clamp01(t * 3f) * Mathf.Clamp01((2.2f - t) * 3f);
                return band * syll * formant * env;
            });
        }

        public static AudioClip Sting()
        {
            var real = NBRealAudio.Get("Sting"); if (real != null) return real;
            float p = 0f;
            return Make("nb_sting", 0.9f, (t, i) =>
            {
                float f = 90f + 1800f * Mathf.Exp(-t * 6f);
                p += f / Rate;
                float s = (Mathf.Repeat(p, 1f) * 2f - 1f) * 0.6f + Noise() * 0.7f * Mathf.Exp(-t * 4f);
                return (float)System.Math.Tanh(s * 4f) * Mathf.Clamp01((0.9f - t) * 3f);
            });
        }
    
        /// Loop of ragged breathing: in (noisy, rising), out (lower, longer).
        public static AudioClip Breathing()
        {
            var real = NBRealAudio.Get("Breathing"); if (real != null) return real;
            float lp = 0f, lp2 = 0f;
            return Make("nb_breath", 1.6f, (t, i) =>
            {
                float n = Noise(); lp += (n - lp) * 0.25f; lp2 += (lp - lp2) * 0.02f;
                float band = lp - lp2;
                float inh = t < 0.55f ? Mathf.Sin(t / 0.55f * Mathf.PI) : 0f;
                float exh = t > 0.65f && t < 1.5f ? Mathf.Sin((t - 0.65f) / 0.85f * Mathf.PI) * 0.8f : 0f;
                return band * (inh * (1f + 0.3f * Mathf.Sin(t * 90f)) + exh);
            });
        }
    }
}
