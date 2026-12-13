using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Human motion (CC0 Quaternius Universal Animation Library) baked to bone directions, so it can drive UNIT-7's
    /// different skeleton. Segments are matched by direction, the hips/torso/head by orientation.
    public class NBMotion : ScriptableObject
    {
        public const int Segs = 10;   // spine, neck, upperArmL, lowerArmL, upperArmR, lowerArmR, thighL, calfL, thighR, calfR
        public const int Rots = 3;    // hips, torso, head (character-space rotation away from an upright, forward-facing rest)

        [System.Serializable]
        public class Clip
        {
            public string name;
            public float fps;
            public int frames;
            public Vector3[] dirs;      // frames * Segs, character space (+z forward, +y up)
            public Quaternion[] rots;   // frames * Rots
            public float[] hipY;        // hips height / standing hips height
            public float rootSpeed;     // m/s the source walked at (0 = in place): playback speed = agent speed / rootSpeed
        }

        public List<Clip> clips = new List<Clip>();

        public Clip Get(string n) { foreach (var c in clips) if (c.name == n) return c; return null; }

        static NBMotion cached;
        public static NBMotion Load()
        {
            if (cached == null)
            {
                var q = Resources.Load<NBMotion>("NB_Motion");
                var mx = Resources.Load<NBMotion>("NB_MotionMx");   // Mixamo bake: built locally, never in git
                if (q == null) return cached = mx;
                cached = Instantiate(q);
                if (mx != null) cached.clips.AddRange(mx.clips);
                Debug.Log($"NBMOTION loaded {cached.clips.Count} clips (mixamo {(mx != null ? mx.clips.Count : 0)})");
            }
            return cached;
        }
    }

    /// Plays NBMotion clips on UNIT-7's control rig with a robotic layer on top:
    /// stop-motion holds (it snaps from pose to pose), a little wrong timing per limb, servo twitches.
    public class NBMotionPlayer : MonoBehaviour
    {
        public NBRobotBody body;
        public string clipName;
        public float speed = 1f;
        public float stepFps = 11f;          // stop-motion rate: lower = jerkier
        public float twitch = 1f;
        public bool loop = true;
        public bool Frozen;                  // seen: hold the pose exactly
        public float Time01 => clip != null ? t / (clip.frames / clip.fps) : 0f;
        public bool Finished { get; private set; }

        NBMotion.Clip clip; float t, held = -1f, twitchT; Vector3 twitchV;
        Transform[] segBone, segChild; Vector3[] segRestLocalDir;   // direction of each segment in its bone's local space at rest
        Quaternion[] rotRestChar; Transform[] rotBone;
        float standHipY; bool ready;

        public void Play(string name, float spd = 1f, bool looping = true)
        {
            var m = NBMotion.Load(); if (m == null) return;
            var c = m.Get(name); if (c == null) { Debug.LogWarning("NBMotion: no clip " + name); return; }
            if (clip != c) { clip = c; t = 0f; held = -1f; }
            speed = spd; loop = looping; Finished = false; enabled = true;
        }

        public void Stop() { clip = null; enabled = false; }

        void Setup()
        {
            if (ready || body == null) return;
            var b = body;
            Transform wl = b.elbowL.Find("Wrist"), wr = b.elbowR.Find("Wrist");
            segBone = new[] { b.torso, b.neck, b.shoulderL, b.elbowL, b.shoulderR, b.elbowR, b.hipL, b.kneeL, b.hipR, b.kneeR };
            segChild = new[] { b.neck, b.head, b.elbowL, wl, b.elbowR, wr, b.kneeL, null, b.kneeR, null };
            rotBone = new[] { b.hips, b.torso, b.head };
            // rest = every control at identity (how NBUnit7 binds the skin)
            var saved = new Dictionary<Transform, Quaternion>();
            foreach (var tr in body.GetComponentsInChildren<Transform>()) if (tr != body.transform) saved[tr] = tr.localRotation;
            var savedHips = b.hips.localPosition;
            foreach (var kv in saved) kv.Key.localRotation = Quaternion.identity;
            segRestLocalDir = new Vector3[NBMotion.Segs];
            for (int i = 0; i < NBMotion.Segs; i++)
            {
                Vector3 d = segChild[i] != null ? (segChild[i].position - segBone[i].position).normalized : Vector3.down;
                segRestLocalDir[i] = Quaternion.Inverse(segBone[i].rotation) * d;
            }
            var inv = Quaternion.Inverse(body.transform.rotation);
            rotRestChar = new Quaternion[NBMotion.Rots];
            for (int i = 0; i < NBMotion.Rots; i++) rotRestChar[i] = inv * rotBone[i].rotation;
            standHipY = b.hips.localPosition.y;
            foreach (var kv in saved) kv.Key.localRotation = kv.Value;
            b.hips.localPosition = savedHips;
            ready = true;
        }

        void LateUpdate() { }   // (keeps the component's enable box)

        // ---- animatronic servo layer (ANIMATRONIC_STYLE_GUIDE 2.1): legs and hips smooth every frame (no foot slide);
        // the torso and arms are sampled at 12 Hz and driven to each sample by an underdamped spring (~10% overshoot, settles ~80 ms)
        public float servoWeight = 0.5f;      // Idle 0.6, Walk 0.5, Run 0.3
        public float servoHz = 12f, springHz = 14f, springZeta = 0.6f;
        Transform[] upper; Quaternion[] upFrom, upTo, upShown; float upTau = 1f, upStep = -1f;

        float SpringStep(float tau)
        {
            float w = 2f * Mathf.PI * springHz, z = springZeta, wd = w * Mathf.Sqrt(1f - z * z);
            return 1f - Mathf.Exp(-z * w * tau) * (Mathf.Cos(wd * tau) + z * w / wd * Mathf.Sin(wd * tau));
        }

        void Update()
        {
            if (clip == null || body == null) return;
            Setup();
            if (upper == null)
            {
                upper = new[] { body.torso, body.shoulderL, body.elbowL, body.shoulderR, body.elbowR };
                upFrom = new Quaternion[upper.Length]; upTo = new Quaternion[upper.Length]; upShown = new Quaternion[upper.Length];
                for (int i = 0; i < upper.Length; i++) upShown[i] = upFrom[i] = upTo[i] = upper[i].localRotation;
            }
            float len = clip.frames / clip.fps;
            if (Frozen)
            {
                // seen: hold the last shown pose exactly (dead still)
                if (held < 0f) { held = t; Apply(t); for (int i = 0; i < upper.Length; i++) upShown[i] = upper[i].localRotation; }
                return;
            }
            held = -1f;
            t += Time.deltaTime * speed;
            if (t >= len) { if (loop) t %= len; else { t = len - 1e-3f; Finished = true; } }
            // a new servo sample? (8%: a faulty extra hold)
            float step = Mathf.Floor(t * servoHz) / servoHz;
            if (!Mathf.Approximately(step, upStep) && Random.value > 0.08f)
            {
                upStep = step;
                Apply(step);
                for (int i = 0; i < upper.Length; i++) { upFrom[i] = upShown[i]; upTo[i] = upper[i].localRotation; }
                upTau = 0f;
            }
            Apply(t);   // smooth pose: hips and legs keep it
            upTau += Time.deltaTime;
            float k = SpringStep(upTau);
            for (int i = 0; i < upper.Length; i++)
            {
                var sprung = Quaternion.SlerpUnclamped(upFrom[i], upTo[i], k);
                upper[i].localRotation = Quaternion.Slerp(upper[i].localRotation, sprung, servoWeight);
                upShown[i] = upper[i].localRotation;
            }
            ApplyTwitch();
        }

        void ApplyTwitch()
        {
            if (Frozen || twitch <= 0f) return;
            twitchT -= Time.deltaTime;
            if (twitchT <= 0f) { twitchT = Random.Range(0.15f, 0.9f); twitchV = new Vector3(Random.Range(-5f, 5f), Random.Range(-7f, 7f), Random.Range(-9f, 9f)) * twitch; }
            body.head.localRotation *= Quaternion.Euler(twitchV * Time.deltaTime * 6f);
        }

        int Frame(float time, float lag) { int f = Mathf.FloorToInt((time - lag) * clip.fps); f %= clip.frames; if (f < 0) f += clip.frames; return f; }

        void Apply(float time)
        {
            var root = body.transform.rotation;
            var b = body;
            int f0 = Frame(time, 0f);
            // hips height + hips / torso / head orientation
            b.hips.localPosition = new Vector3(b.hips.localPosition.x, standHipY * clip.hipY[f0], b.hips.localPosition.z);
            for (int i = 0; i < NBMotion.Rots; i++)
            {
                if (i == 2) continue;   // the head is driven by its own stare
                int f = Frame(time, i == 1 ? 0.03f : 0f);
                var want = root * clip.rots[f * NBMotion.Rots + i] * rotRestChar[i];
                rotBone[i].rotation = want;
            }
            for (int i = 2; i < NBMotion.Segs; i++) segBone[i].localRotation = Quaternion.identity;   // from rest each step: no drift
            // limbs: each segment rotated so it points where the human's did (parents first)
            for (int i = 0; i < NBMotion.Segs; i++)
            {
                if (i == 1) continue;   // neck: leave to the head stare
                // slightly wrong timing: the arms trail the legs a little, the right side lags the left
                float lag = (i >= 2 && i <= 5 ? 0.05f : 0f) + (i == 4 || i == 5 || i == 8 || i == 9 ? 0.025f : 0f);
                int f = Frame(time, lag);
                Vector3 want = root * clip.dirs[f * NBMotion.Segs + i];
                Vector3 cur = segBone[i].rotation * segRestLocalDir[i];
                if (i == 0) continue;   // the spine bend comes from the torso rotation above
                segBone[i].rotation = Quaternion.FromToRotation(cur, want) * segBone[i].rotation;
            }
        }
    }
}
