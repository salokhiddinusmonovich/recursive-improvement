using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Ready-made human motion for the first-person hands: Mixamo clips (Picking Up Object, Button Pushing,
    /// Pulling Lever, Opening A Lid, Putting Down, Box Idle, Working On Device) and CC0 Quaternius UAL clips,
    /// baked by Tools/fpclips/bake.py into Resources/NB_FPClips.json.
    ///
    /// Per frame and hand: the palm-centre position relative to the actor's eyes in the actor's body frame
    /// (x right, y up, z forward; in arm lengths, so it fits any body), the finger direction, the palm normal and
    /// five finger curls (index, middle, ring, pinky, thumb; NBEngineer's degrees). Per frame: the eye offset
    /// from standing (arm lengths) and the head pitch/yaw against the body. Actions play these on NBFPHands and
    /// warp the hand onto the real prop around the contact time, keeping the actor's timing, arcs, overshoot,
    /// finger motion and small corrections: that is what makes it read as a person, not a robot arm.
    public static class NBFPClip
    {
        [System.Serializable] public class Side { public float[] p, a, n, c; }
        [System.Serializable] public class Clip { public string name; public float fps; public int frames; public bool mirror; public Side L, R; public float[] eye, pitch, yaw; }
        [System.Serializable] class Set { public Clip[] clips; }

        static Dictionary<string, Clip> clips;
        /// Arm length of the engineer (shoulder to wrist), metres.
        public static float Arm = 0.56f;

        static void Load()
        {
            if (clips != null) return;
            clips = new Dictionary<string, Clip>();
            // NB_FPClips: CC0 Quaternius (in git). NB_FPClipsMx: Mixamo (licence: never redistributed, so it is
            // gitignored and only exists on the build PC; without it every action falls back to the CC0 clips)
            foreach (var res in new[] { "NB_FPClips", "NB_FPClipsMx" })
            {
                var ta = Resources.Load<TextAsset>(res);
                if (ta == null) { Debug.Log("NBFPCLIP: no " + res); continue; }
                var set = JsonUtility.FromJson<Set>(ta.text);
                if (set?.clips != null) foreach (var c in set.clips) if (c != null && c.frames > 1) clips[c.name] = c;
            }
            Debug.Log($"NBFPCLIP loaded {clips.Count} clips: {string.Join(",", clips.Keys)}");
        }

        public static bool Has(string name) { Load(); return clips.ContainsKey(name); }
        public static float Length(string name) { Load(); return clips.TryGetValue(name, out var c) ? Length(c) : 0f; }
        public static float Length(Clip c) => c == null ? 0f : (c.frames - 1) / c.fps;
        public static Clip Get(string name) { Load(); clips.TryGetValue(name, out var c); return c; }
        /// The first clip of the list that exists (Mixamo first, then the CC0 fallback).
        public static Clip Pick(params string[] names) { Load(); foreach (var n in names) if (clips.TryGetValue(n, out var c)) return c; return null; }

        public struct Pose
        {
            public Vector3 grip, along, palm; public float c0, c1, c2, c3, c4;
            public float Curl(int i) => i == 0 ? c0 : i == 1 ? c1 : i == 2 ? c2 : i == 3 ? c3 : c4;
            public Quaternion Rot => Quaternion.LookRotation(along, -palm);
        }

        static Vector3 V(float[] a, int f, float k) { int i = f * 3, j = i + 3; return new Vector3(Mathf.Lerp(a[i], a[j], k), Mathf.Lerp(a[i + 1], a[j + 1], k), Mathf.Lerp(a[i + 2], a[j + 2], k)); }
        static float F(float[] a, int f, float k) => Mathf.Lerp(a[f], a[f + 1], k);
        static void Frame(Clip c, float t, out int f, out float k)
        {
            float x = Mathf.Clamp(t * c.fps, 0f, c.frames - 1.001f);
            f = Mathf.FloorToInt(x); k = x - f;
        }

        /// The hand at clip time t, in the world: eye = the camera position, body = the player's yaw.
        public static Pose Sample(Clip c, int side, float t, Vector3 eye, Quaternion body)
        {
            var s = side == 0 ? c.L : c.R;
            Frame(c, t, out int f, out float k);
            var po = new Pose();
            po.grip = eye + body * (V(s.p, f, k) * Arm);
            po.along = (body * V(s.a, f, k)).normalized;
            Vector3 n = body * V(s.n, f, k);
            po.palm = Vector3.ProjectOnPlane(n, po.along).normalized;
            int ci = f * 5, cj = ci + 5;
            po.c0 = Mathf.Lerp(s.c[ci], s.c[cj], k); po.c1 = Mathf.Lerp(s.c[ci + 1], s.c[cj + 1], k); po.c2 = Mathf.Lerp(s.c[ci + 2], s.c[cj + 2], k);
            po.c3 = Mathf.Lerp(s.c[ci + 3], s.c[cj + 3], k); po.c4 = Mathf.Lerp(s.c[ci + 4], s.c[cj + 4], k);
            return po;
        }

        /// The actor's head: offset from standing (body frame, metres) and pitch/yaw against the body (degrees).
        public static void Head(Clip c, float t, out Vector3 offset, out float pitch, out float yaw)
        {
            Frame(c, t, out int f, out float k);
            offset = V(c.eye, f, k) * Arm; pitch = F(c.pitch, f, k); yaw = F(c.yaw, f, k);
        }

        /// Motion warping: the clip hand is moved and turned so that at the contact time it lands exactly on the
        /// target, by weight w (0 = pure clip). residual &lt; 1 damps the actor's own motion while in contact
        /// (a hand holding a part still breathes and corrects, but does not wander off it).
        public static Pose Warp(Pose now, Pose atContact, Pose target, float w, float residual = 1f)
        {
            if (w <= 0f) return now;
            var o = now;
            Vector3 drift = now.grip - atContact.grip;
            o.grip = now.grip + (target.grip - atContact.grip) * w - drift * (1f - residual) * w;
            Quaternion d = target.Rot * Quaternion.Inverse(atContact.Rot);
            Quaternion r = Quaternion.Slerp(Quaternion.identity, d, w) * now.Rot;
            o.along = r * Vector3.forward; o.palm = -(r * Vector3.up);
            return o;
        }

        /// 0 -> 1 between a and b (smooth), 1 -> 0 between c and d.
        public static float Window(float t, float a, float b, float c, float d)
        {
            if (t <= a || t >= d) return 0f;
            if (t < b) return Mathf.SmoothStep(0f, 1f, (t - a) / Mathf.Max(1e-4f, b - a));
            if (t <= c) return 1f;
            return Mathf.SmoothStep(1f, 0f, (t - c) / Mathf.Max(1e-4f, d - c));
        }
    }
}
