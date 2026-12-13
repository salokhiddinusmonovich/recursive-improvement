using System;
using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Authored first-person hand control on top of NBEngineer's arm IK ("hands only on contact").
    /// An action takes a hand (Begin), moves its GRIP point along short eased paths to world targets
    /// (usually a socket on a prop, so the hand follows the prop and never the other way round),
    /// blends finger poses, then lets the hand drop out of frame (End). NBEngineer reads Weight/Wrist/Along/Palm
    /// and the finger curls each frame. Spec: reference/FP_ANIMATION_GUIDE.md 0, 2.2, 2.3.
    [DefaultExecutionOrder(-50)]
    public class NBFPHands : MonoBehaviour
    {
        public static NBFPHands Instance { get; private set; }
        public static NBFPHands Ensure()
        {
            if (Instance != null) return Instance;
            var host = NBPlayer.Instance != null ? NBPlayer.Instance.gameObject : new GameObject("NB_FPHands");
            return host.GetComponent<NBFPHands>() ?? host.AddComponent<NBFPHands>();
        }

        // ---------------- finger poses (degrees of curl per finger: index, middle, ring, pinky, thumb; spread) ----------------
        public enum Fingers { Relaxed, OpenReach, PowerGrip, KeyPinch, FusePinch, FlatPush, Point, TabletHold, Struggle, LensHold, ToolGrip, TypeHover }
        static readonly float[][] Poses =
        {
            new float[] { 22f, 27f, 32f, 38f, 12f, 2f },    // Relaxed: a soft natural curl, pinky most
            new float[] { 6f, 5f, 7f, 10f, 4f, 9f },        // OpenReach: fingers spread, about to take something
            new float[] { 78f, 84f, 86f, 88f, 44f, 0f },    // PowerGrip: lever, handle, the robot's arm
            new float[] { 60f, 78f, 84f, 88f, 30f, 0f },    // KeyPinch: key between the thumb and the side of the bent index
            new float[] { 42f, 46f, 80f, 86f, 34f, 1f },    // FusePinch: thumb, index, middle tips; ring and pinky tucked
            new float[] { 3f, 2f, 3f, 5f, 8f, 1f },         // FlatPush: palm flat, fingers together
            new float[] { 4f, 84f, 88f, 90f, 48f, 0f },     // Point: index out (taps on the tablet glass)
            new float[] { 48f, 52f, 56f, 62f, 10f, 1f },    // TabletHold: fingers behind, thumb on the bezel
            new float[] { 14f, 14f, 18f, 22f, 10f, 10f },   // Struggle: spread, tense (tremor added)
            new float[] { 24f, 30f, 56f, 64f, 20f, 4f },    // LensHold: a small round part held in the finger tips (fp6: the old curl made a fist that hid the lens)
            new float[] { 70f, 76f, 82f, 86f, 40f, 0f },    // ToolGrip: screwdriver handle
            new float[] { 28f, 34f, 34f, 38f, 16f, 3f },    // TypeHover
        };

        public class Hand
        {
            public readonly int side;               // 0 = left, 1 = right
            public float Weight;                    // 0 = NBEngineer's own pose, 1 = this hand is scripted
            public Vector3 Grip, Along, Palm;       // world: where the palm's grip centre is, where the fingers point, where the palm faces
            public readonly float[] Curl = new float[5]; public float Spread;
            public float Tremor;                    // extra shake (struggle, fear), metres
            public int owner;                       // which action has the hand (a new Begin cancels the old)
            internal Func<Vector3> tGrip, tAlong, tPalm; internal Vector3 fGrip, fAlong, fPalm; internal float moveT = 1f, moveDur, arc;
            internal float[] fCurl = new float[6], tCurl = new float[6]; internal float curlT = 1f, curlDur = 0.1f;
            internal float wTarget, wSpeed = 6f;
            // clip drive (NBFPClip): set every frame by RunClip; entry blend from wherever the hand was
            internal bool driven; internal float entryT = 1f; internal Vector3 eG, eA, eP; internal readonly float[] eC = new float[5];
            public Hand(int s) { side = s; }
            public bool Busy => Weight > 0.01f || wTarget > 0f;
        }

        public readonly Hand L = new Hand(0), R = new Hand(1);
        public Hand Get(int side) => side == 0 ? L : R;
        int nextOwner = 1;

        /// Palm-centre to wrist distance (m) and palm thickness, MakeHuman arms at the engineer's scale.
        public const float PalmLen = 0.085f, PalmDepth = 0.022f;

        /// Lagged camera frame: hands held "in front of you" trail a turn by a few degrees, overshoot and settle.
        public Quaternion LagRot { get; private set; } = Quaternion.identity;
        public Vector3 CamPos { get; private set; }
        Quaternion lagRot; Vector3 lagVel; bool lagInit;

        void Awake() { Instance = this; for (int i = 0; i < 5; i++) { L.Curl[i] = R.Curl[i] = Poses[0][i]; } }

        Transform Cam => NBPlayer.Instance != null && NBPlayer.Instance.cam != null ? NBPlayer.Instance.cam.transform : (Camera.main != null ? Camera.main.transform : null);

        /// A point in camera space through the lagged frame: (right, up, forward) metres.
        public Vector3 CamPoint(Vector3 local) { var c = Cam; if (c == null) return local; return c.position + LagRot * local; }
        public Vector3 CamDir(Vector3 local) => (LagRot * local).normalized;

        // LateUpdate, before NBEngineer (order -50): the camera has already moved this frame, so hands held
        // in view and props in the hand sit exactly where the arm IK puts them (no one-frame lag, no jitter)
        void LateUpdate()
        {
            var c = Cam; if (c == null) return;
            float dt = Time.deltaTime;
            CamPos = c.position;
            // lag: a spring in rotation space, stiffness ~120, damping ~14 (guide 2.2), clamped to 3 degrees
            if (!lagInit) { lagRot = c.rotation; lagInit = true; }
            Quaternion delta = c.rotation * Quaternion.Inverse(lagRot);
            delta.ToAngleAxis(out float ang, out Vector3 axis); if (ang > 180f) ang -= 360f;
            if (float.IsNaN(axis.x) || Mathf.Abs(ang) > 45f) { lagRot = c.rotation; lagVel = Vector3.zero; }   // cuts
            else
            {
                Vector3 err = axis * ang * Mathf.Deg2Rad;
                lagVel += (err * 120f - lagVel * 14f) * dt;
                Vector3 step = lagVel * dt;
                if (step.sqrMagnitude > 1e-10f) lagRot = Quaternion.AngleAxis(step.magnitude * Mathf.Rad2Deg, step.normalized) * lagRot;
                float lagAng = Quaternion.Angle(lagRot, c.rotation);
                if (lagAng > 3f) lagRot = Quaternion.RotateTowards(c.rotation, lagRot, 3f);
            }
            LagRot = lagRot;
            NBTablet.Pose(dt);   // props that hands follow move first
            Tick(L, dt); Tick(R, dt);
            if (NBEngineer.Instance == null || !NBEngineer.Instance.isActiveAndEnabled) PostPose(null);
        }

        /// Props ride in the hands. Called by NBEngineer after it has posed the arm bones (so the prop sits in the
        /// actual fingers even when a target was slightly out of reach), or by this component when there is no body.
        public void PostPose(NBEngineer eng)
        {
            float dt = Time.deltaTime;
            for (int i = carried.Count - 1; i >= 0; i--)
            {
                var a = carried[i];
                if (a.prop == null || a.hand.owner != a.owner) { carried.RemoveAt(i); continue; }
                a.t += dt;
                float k = Mathf.SmoothStep(0f, 1f, a.blend <= 0f ? 1f : a.t / a.blend);
                Vector3 g = a.hand.Grip, al = a.hand.Along, pa = a.hand.Palm;
                if (eng != null && a.hand.Weight > 0.98f && eng.GripFrame(a.hand.side, out var rg, out var ra, out var rp))
                {
                    // the real hand: its position always; its orientation only while it agrees with the target
                    // (MakeHuman's palm normal is approximate, so trust the authored frame for rotation)
                    g = rg;
                    if (Vector3.Angle(ra, al) < 25f) al = Vector3.Slerp(al, ra, 0.5f).normalized;
                }
                Quaternion hr = Quaternion.LookRotation(al, -pa);
                Quaternion want = hr * a.localRot;
                Vector3 wantPos = g + hr * a.handOffset - want * a.localGrip;
                a.prop.SetPositionAndRotation(Vector3.Lerp(a.p0, wantPos, k), Quaternion.Slerp(a.r0, want, k));
            }
        }

        /// The hand's frame as a rotation: +Z along the fingers, +Y out of the BACK of the hand.
        public static Quaternion HandRot(Hand h) => Quaternion.LookRotation(h.Along, -h.Palm);

        class Carried { public Transform prop; public Hand hand; public int owner; public Vector3 localGrip, handOffset, p0; public Quaternion localRot, r0; public float blend, t; }
        readonly System.Collections.Generic.List<Carried> carried = new System.Collections.Generic.List<Carried>();

        static float Ease(float t) { t = Mathf.Clamp01(t); return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f; }   // in-out cubic

        void Tick(Hand h, float dt)
        {
            h.Weight = Mathf.MoveTowards(h.Weight, h.wTarget, dt * h.wSpeed);
            if (h.driven) return;   // RunClip sets grip, frame and curls itself
            if (h.tGrip != null)
            {
                h.moveT = h.moveDur <= 0f ? 1f : Mathf.Min(1f, h.moveT + dt / h.moveDur);
                float k = Ease(h.moveT);
                Vector3 to = h.tGrip();
                Vector3 p = Vector3.Lerp(h.fGrip, to, k);
                // a slight arc (hands don't travel on rulers): lift toward the camera's up in the middle of the move
                var c = Cam;
                if (h.arc != 0f && c != null) p += c.up * Mathf.Sin(k * Mathf.PI) * h.arc;
                h.Grip = p;
                h.Along = Vector3.Slerp(h.fAlong, h.tAlong != null ? h.tAlong() : h.fAlong, k).normalized;
                h.Palm = Vector3.Slerp(h.fPalm, h.tPalm != null ? h.tPalm() : h.fPalm, k).normalized;
            }
            h.curlT = Mathf.Min(1f, h.curlT + dt / Mathf.Max(0.01f, h.curlDur));
            float ck = Mathf.SmoothStep(0f, 1f, h.curlT);
            for (int i = 0; i < 5; i++) h.Curl[i] = Mathf.Lerp(h.fCurl[i], h.tCurl[i], ck);
            h.Spread = Mathf.Lerp(h.fCurl[5], h.tCurl[5], ck);
        }

        // ---------------- API for actions ----------------

        /// Take a hand for an action. Returns its owner token. The hand starts where NBEngineer last put it
        /// (usually below the frame), so it always enters from below and never pops.
        public int Begin(Hand h)
        {
            h.owner = nextOwner++;
            var eng = NBEngineer.Instance;
            if (h.Weight < 0.01f)
            {
                Vector3 g, a, n;
                if (eng != null && eng.GripFrame(h.side, out g, out a, out n)) { h.Grip = g; h.Along = a; h.Palm = n; }
                else { h.Grip = CamPoint(new Vector3(h.side == 0 ? -0.22f : 0.22f, -0.5f, 0.25f)); h.Along = CamDir(new Vector3(0, 0.3f, 1)); h.Palm = CamDir(new Vector3(h.side == 0 ? 1 : -1, -0.5f, 0)); }
                for (int i = 0; i < 5; i++) { h.fCurl[i] = h.tCurl[i] = h.Curl[i] = eng != null ? eng.FingerCurl(h.side, i) : Poses[0][i]; }
                h.fCurl[5] = h.tCurl[5] = h.Spread = 0f;
            }
            h.driven = false;
            h.tGrip = null; h.tAlong = null; h.tPalm = null; h.moveT = 1f;
            h.wTarget = 1f; h.wSpeed = 12f; h.Weight = 1f;   // the hand is AT its current pose, so full weight is no jump
            h.Tremor = 0f;
            return h.owner;
        }

        /// Move the grip toward a (possibly moving) target over `dur`. along/palm may be null (keep the current ones).
        public void MoveTo(Hand h, Func<Vector3> grip, Func<Vector3> along, Func<Vector3> palm, float dur, float arc = 0.02f)
        {
            Undrive(h);
            h.fGrip = h.Grip; h.fAlong = h.Along; h.fPalm = h.Palm;
            h.tGrip = grip; h.tAlong = along; h.tPalm = palm; h.moveDur = dur; h.moveT = dur <= 0f ? 1f : 0f; h.arc = arc;
        }
        public void MoveTo(Hand h, Vector3 grip, Vector3 along, Vector3 palm, float dur, float arc = 0.02f) => MoveTo(h, () => grip, () => along, () => palm, dur, arc);
        /// Follow a socket on a transform: grip = t.TransformPoint(localGrip), along/palm = local directions.
        public void Follow(Hand h, Transform t, Vector3 localGrip, Vector3 localAlong, Vector3 localPalm, float blend)
        {
            MoveTo(h, () => t != null ? t.TransformPoint(localGrip) : h.Grip, () => t != null ? t.TransformDirection(localAlong).normalized : h.Along, () => t != null ? t.TransformDirection(localPalm).normalized : h.Palm, blend, 0f);
        }
        /// Held in front of the eyes, in the lagged camera frame (right, up, forward).
        public void HoldInView(Hand h, Vector3 local, Vector3 localAlong, Vector3 localPalm, float dur, float arc = 0.02f)
        {
            MoveTo(h, () => CamPoint(local), () => CamDir(localAlong), () => CamDir(localPalm), dur, arc);
        }

        public void Pose(Hand h, Fingers f, float blend = 0.1f)
        {
            Undrive(h);
            for (int i = 0; i < 5; i++) h.fCurl[i] = h.Curl[i];
            h.fCurl[5] = h.Spread;
            var p = Poses[(int)f];
            for (int i = 0; i < 6; i++) h.tCurl[i] = p[i];
            h.curlT = 0f; h.curlDur = blend;
        }
        /// One finger only (a thumb flick, an index press), degrees.
        public void Finger(Hand h, int finger, float curl, float blend = 0.06f)
        {
            Undrive(h);
            for (int i = 0; i < 5; i++) h.fCurl[i] = h.Curl[i];
            h.fCurl[5] = h.Spread;
            for (int i = 0; i < 6; i++) h.tCurl[i] = i < 5 ? h.Curl[i] : h.Spread;
            h.tCurl[finger] = curl; h.curlT = 0f; h.curlDur = blend;
        }

        /// Let the hand go: it drops below the frame (camera-relative) over `dur`, then NBEngineer takes it back.
        public IEnumerator End(Hand h, int owner, float dur = 0.25f)
        {
            if (h.owner != owner) yield break;
            NBFPCamera.ClearAct();
            Pose(h, Fingers.Relaxed, 0.15f);
            Vector3 lp = new Vector3(h.side == 0 ? -0.26f : 0.26f, -0.55f, 0.22f);
            HoldInView(h, lp, new Vector3(0, 0.35f, 1f), new Vector3(h.side == 0 ? 1f : -1f, -0.6f, 0f), dur, -0.02f);
            for (float t = 0; t < dur; t += Time.deltaTime) { if (h.owner != owner) yield break; yield return null; }
            if (h.owner != owner) yield break;
            h.wTarget = 0f; h.wSpeed = 6f;   // fades over ~0.17 s while already out of view
            h.tGrip = null;
        }

        /// Release instantly (cancel: the player ran off). The hand springs back to NBEngineer's pose.
        public void Drop(Hand h, int owner) { if (h.owner != owner) return; Undrive(h); h.wTarget = 0f; h.wSpeed = 5f; h.tGrip = null; Pose(h, Fingers.Relaxed, 0.15f); }

        public bool Owns(Hand h, int owner) => h.owner == owner;

        /// Wait helper that keeps going while the hand is still ours.
        public static IEnumerator Wait(float s) { for (float t = 0; t < s; t += Time.deltaTime) yield return null; }

        // ---------------- ready-made clips (NBFPClip) ----------------

        /// Put the hand on a clip pose this frame (grip, finger direction, palm, curls). The first frames blend
        /// from wherever the hand was, so a clip never pops in.
        public void Drive(Hand h, NBFPClip.Pose p, float entry = 0.22f)
        {
            if (!h.driven)
            {
                h.driven = true; h.entryT = 0f; h.eG = h.Grip; h.eA = h.Along; h.eP = h.Palm;
                for (int i = 0; i < 5; i++) h.eC[i] = h.Curl[i];
                h.tGrip = null;
            }
            h.entryT = Mathf.Min(1f, h.entryT + Time.deltaTime / Mathf.Max(0.01f, entry));
            float k = Mathf.SmoothStep(0f, 1f, h.entryT);
            h.Grip = Vector3.Lerp(h.eG, p.grip, k);
            h.Along = Vector3.Slerp(h.eA, p.along, k).normalized;
            h.Palm = Vector3.Slerp(h.eP, p.palm, k).normalized;
            for (int i = 0; i < 5; i++) h.Curl[i] = Mathf.Lerp(h.eC[i], p.Curl(i), k);
        }

        /// Stop driving from a clip: the authored API (MoveTo, Pose, End) takes over from the current pose.
        public void Undrive(Hand h)
        {
            if (!h.driven) return;
            h.driven = false;
            for (int i = 0; i < 5; i++) h.fCurl[i] = h.tCurl[i] = h.Curl[i];
            h.fCurl[5] = h.tCurl[5] = h.Spread; h.curlT = 1f;
            h.fGrip = h.Grip; h.fAlong = h.Along; h.fPalm = h.Palm; h.moveT = 1f; h.tGrip = null;
        }

        /// Blend a finger pose from the library over a clip's fingers by weight w (a pinch on a fuse, a fist on a lever).
        public static NBFPClip.Pose WithFingers(NBFPClip.Pose p, Fingers f, float w)
        {
            if (w <= 0f) return p;
            var q = Poses[(int)f];
            p.c0 = Mathf.Lerp(p.c0, q[0], w); p.c1 = Mathf.Lerp(p.c1, q[1], w); p.c2 = Mathf.Lerp(p.c2, q[2], w); p.c3 = Mathf.Lerp(p.c3, q[3], w); p.c4 = Mathf.Lerp(p.c4, q[4], w);
            return p;
        }

        /// One hand's part in a clip: which hand, the target it lands on around the contact window
        /// (tIn -> tContact eases onto it, held until tRelease, eases off by tOut; clip seconds), how much of the
        /// actor's own motion survives while in contact, and the finger pose blended in during contact.
        public class Track
        {
            public Hand hand; public int owner;
            public Func<NBFPClip.Pose> target;           // null = pure clip (no warp)
            public float tIn, tContact, tRelease, tOut = -1f;
            public float residual = 1f;
            public Fingers? fingers; public float fingerW = 1f;
            public Vector3 extra;                        // world offset added on top (a push, a wiggle)
        }

        /// Play a clip on one or two hands with a shared clock. from/to in clip seconds (to &lt; 0 = end).
        /// cam: how much of the actor's head motion the camera gets (additive, small, clamped; 0 in danger).
        /// onT is called each frame with the clip time; pause(t) true = the clip clock stops (still breathing).
        /// cancel() true = stop now (the caller then ends or drops the hands).
        public IEnumerator RunClip(NBFPClip.Clip clip, float from, float to, float speed, Track a, Track b = null,
            float cam = 0.3f, Action<float> onT = null, Func<float, bool> pause = null, Func<bool> cancel = null)
        {
            if (clip == null) yield break;
            if (to < 0f) to = NBFPClip.Length(clip);
            float t = from;
            var c = Cam;
            Quaternion BodyRot() { var cc = Cam; if (cc == null) return Quaternion.identity; Vector3 f = Vector3.ProjectOnPlane(cc.forward, Vector3.up); return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f.normalized) : Quaternion.Euler(0, cc.eulerAngles.y, 0); }
            while (true)
            {
                if (cancel != null && cancel()) break;
                if ((a != null && a.hand.owner != a.owner) && (b == null || b.hand.owner != b.owner)) break;
                c = Cam; if (c == null) break;
                Quaternion body = BodyRot();
                Vector3 eye = c.position;
                // the actor's head: a share of its dip/lean and glance goes to the camera (additive only)
                NBFPClip.Head(clip, t, out Vector3 hoff, out float hp, out float hy);
                NBFPClip.Head(clip, from, out Vector3 hoff0, out float hp0, out float hy0);
                float camK = cam * (NBFPActions.Danger() ? 0f : 1f);
                NBFPCamera.ActOffset = (hoff - hoff0) * camK * 0.5f;
                NBFPCamera.ActPitch = -(hp - hp0) * camK * 0.25f;
                NBFPCamera.ActYaw = (hy - hy0) * camK * 0.2f;
                foreach (var tr in new[] { a, b })
                {
                    if (tr == null || tr.hand.owner != tr.owner) continue;
                    // the clip pose relative to the camera as it is now (the hand follows the head, like a body)
                    var now = NBFPClip.Sample(clip, tr.hand.side, t, eye, body);
                    float w = 0f;
                    if (tr.target != null)
                    {
                        float tOut = tr.tOut < 0f ? to + 1f : tr.tOut;
                        w = NBFPClip.Window(t, tr.tIn, tr.tContact, tr.tRelease, tOut);
                        if (t >= tr.tContact && t <= tr.tRelease) w = 1f;
                        if (w > 0f)
                        {
                            var atC = NBFPClip.Sample(clip, tr.hand.side, tr.tContact, eye, body);
                            now = NBFPClip.Warp(now, atC, tr.target(), w, tr.residual);
                        }
                    }
                    if (tr.fingers.HasValue)
                    {
                        float fw = tr.target != null ? w : 1f;
                        now = WithFingers(now, tr.fingers.Value, fw * tr.fingerW);
                    }
                    now.grip += tr.extra;
                    Drive(tr.hand, now);
                }
                onT?.Invoke(t);
                if (t >= to) break;
                if (pause == null || !pause(t)) t = Mathf.Min(to, t + Time.deltaTime * speed);
                yield return null;
            }
        }

        // ---------------- props in the hand ----------------
        /// The prop rides in the hand: its grip socket (localGrip, localRot in the hand frame) eases from where it is
        /// into the hand over `blend` (keeps its world pose at the grab frame, then eases: never a snap). handOffset: where in the hand frame
        /// (z = along the fingers, -y = palm side) the grip socket sits, e.g. the finger tips for a pinch.
        /// It stays until Detach or until another action takes the hand.
        public void Attach(Transform prop, Hand h, int owner, Vector3 localGrip, Quaternion localRot, Vector3 handOffset, float blend)
        {
            if (prop == null) return;
            Detach(prop);
            carried.Add(new Carried { prop = prop, hand = h, owner = owner, localGrip = localGrip, localRot = localRot, handOffset = handOffset, blend = blend, p0 = prop.position, r0 = prop.rotation });
        }
        public void Detach(Transform prop) { carried.RemoveAll(c => c.prop == prop || c.prop == null); }
    }
}
