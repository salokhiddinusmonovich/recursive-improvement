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
            if (clip != c) { clip = c; t = 0f; held = -1f; Profile(name); }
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
            shinLen = Mathf.Max(0.2f, (b.kneeL.position.y - body.transform.position.y + b.kneeR.position.y - body.transform.position.y) * 0.5f);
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
                upper = new[] { body.torso, body.shoulderL, body.elbowL, body.shoulderR, body.elbowR, body.head };
                upFrom = new Quaternion[upper.Length]; upTo = new Quaternion[upper.Length]; upShown = new Quaternion[upper.Length];
                for (int i = 0; i < upper.Length; i++) upShown[i] = upFrom[i] = upTo[i] = upper[i].localRotation;
            }
            float len = clip.frames / clip.fps;
            if (Frozen)
            {
                // seen: hold the last shown pose exactly (dead still)
                if (held < 0f) { held = t; Apply(t); Posture(); for (int i = 0; i < upper.Length; i++) upShown[i] = upper[i].localRotation; }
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
            Posture();
            ApplyTwitch();
        }

        // ---- machine posture (ANIMATRONIC_STYLE_GUIDE): the mocap is a floppy human/zombie; a 2 m steel machine stands narrow,
        // keeps its arms in, never folds in half and never rolls. Per-clip profile, applied on top of the take in world space.
        public float armFlexMax = 90f, maxLean = 90f, minHeadY = 0f, armAbdMax = 90f, armSwing = 1f, legWidth = 1f, kneeStraight = 0f; public bool noRoll;
        void Profile(string n)
        {
            maxLean = 90f; minHeadY = 0f; armAbdMax = 25f; armSwing = 1f; legWidth = 0.6f; kneeStraight = 0.25f; noRoll = true;
            servoHz = 10f; springZeta = 0.45f; armFlexMax = 35f;
            if (n.StartsWith("idle") || n == "roar" || n == "search") { maxLean = 15f; legWidth = 0.45f; kneeStraight = 0.6f; armSwing = 0.6f; armAbdMax = 18f; armFlexMax = 22f; }
            else if (n == "sneak") { maxLean = 25f; minHeadY = 1.45f; armSwing = 0.7f; legWidth = 0.4f; kneeStraight = 0.3f; armFlexMax = 40f; }
            else if (n.StartsWith("run")) { maxLean = 20f; armSwing = 0.5f; armAbdMax = 20f; legWidth = 0.7f; kneeStraight = 0.35f; minHeadY = 1.6f; }
            else if (n.StartsWith("walk")) { maxLean = 15f; armSwing = 0.6f; legWidth = 0.55f; kneeStraight = 0.35f; armFlexMax = 28f; }
            else if (n == "pounce" || n == "swipe") { maxLean = 30f; armAbdMax = 40f; legWidth = 0.7f; armFlexMax = 80f; }
        }
        float shinLen; public bool ground = true;
        Vector3 SegDir(int i) => segBone[i].rotation * segRestLocalDir[i];
        void Aim(int i, Vector3 want) { var cur = SegDir(i); if (want.sqrMagnitude > 1e-6f) segBone[i].rotation = Quaternion.FromToRotation(cur, want.normalized) * segBone[i].rotation; }
        void Posture()
        {
            if (!ready || body.torso == null || body.head == null) return;
            Transform r = body.transform; Vector3 up = r.up, fwd = r.forward, right = r.right;
            var t = body.torso;
            // no roll: the chest stays square to the way it faces
            if (noRoll)
            {
                Vector3 vf = Vector3.ProjectOnPlane(body.head.position - t.position, fwd);
                if (vf.sqrMagnitude > 1e-4f) t.rotation = Quaternion.AngleAxis(-Vector3.SignedAngle(up, vf, fwd), fwd) * t.rotation;
            }
            // forward lean cap at the chest
            Vector3 v = Vector3.ProjectOnPlane(body.head.position - t.position, right);
            if (v.sqrMagnitude > 1e-4f)
            {
                float lean = Vector3.SignedAngle(up, v, right);
                if (lean > maxLean) t.rotation = Quaternion.AngleAxis(maxLean - lean, right) * t.rotation;
                else if (lean < -15f) t.rotation = Quaternion.AngleAxis(-15f - lean, right) * t.rotation;
            }
            // head never below minHeadY: unfold the chest in 4 degree steps
            for (int k = 0; k < 15 && minHeadY > 0f && body.head.position.y - r.position.y < minHeadY; k++)
                t.rotation = Quaternion.AngleAxis(-4f, right) * t.rotation;
            // arms: less swing (toward hanging), abduction clamped, elbows in
            for (int side = 0; side < 2; side++)
            {
                int ua = side == 0 ? 2 : 4, fa = ua + 1; float outS = side == 0 ? -1f : 1f;
                for (int seg = 0; seg < 2; seg++)
                {
                    int i = seg == 0 ? ua : fa;
                    Vector3 d = SegDir(i);
                    d = Vector3.Slerp(-up, d, seg == 0 ? armSwing : Mathf.Lerp(1f, armSwing, 0.5f));
                    float x = Vector3.Dot(d, right) * outS, y = -Vector3.Dot(d, up);
                    float abd = Mathf.Atan2(x, Mathf.Max(1e-3f, y)) * Mathf.Rad2Deg;
                    float cap = seg == 0 ? armAbdMax : armAbdMax * 0.6f;
                    if (abd > cap) { float lat = Mathf.Tan(cap * Mathf.Deg2Rad) * Mathf.Max(0.1f, y); d = d - right * outS * (x - lat); }
                    float z = Vector3.Dot(d, fwd), y2 = -Vector3.Dot(d, up);
                    float flex = Mathf.Atan2(z, Mathf.Max(1e-3f, y2)) * Mathf.Rad2Deg, fcap = seg == 0 ? armFlexMax : armFlexMax + 25f;
                    if (flex > fcap) { float zl = Mathf.Tan(fcap * Mathf.Deg2Rad) * Mathf.Max(0.1f, y2); d = d - fwd * (z - zl); }
                    Aim(i, d);
                }
            }
            // legs: feet about hip width, knees straighter
            for (int side = 0; side < 2; side++)
            {
                int th = side == 0 ? 6 : 8, sh = th + 1;
                Vector3 d = SegDir(th); float x = Vector3.Dot(d, right);
                Aim(th, d - right * x * (1f - legWidth));
                if (kneeStraight > 0f) Aim(sh, Vector3.Slerp(SegDir(sh), SegDir(th), kneeStraight));
            }
            // planted: the lower sole sits on the floor (the posture changes above move the feet; the take's own hip height floats)
            if (ground)
            {
                float yl = body.kneeL.position.y + SegDir(7).y * shinLen, yr = body.kneeR.position.y + SegDir(9).y * shinLen;
                float gap = Mathf.Min(yl, yr) - r.position.y;
                body.hips.position -= up * Mathf.Clamp(gap - 0.035f, -0.3f, 0.6f);   // +3.5 cm: the toe dips below the ankle estimate
            }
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
