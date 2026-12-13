using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// First-person hand actions for gameplay beats (reference/FP_ANIMATION_GUIDE.md 3.2, 3.4, 3.7, 3.9).
    /// Rules: the camera is never locked or turned; the hand enters from below the frame and leaves below it;
    /// a prop never snaps (it eases into the fingers); one leading hand, the other 2-4 frames later (no twinning);
    /// every contact = a sound + a visible change. NBRealUse calls these when NBFPActions.On.
    public static class NBFPActions
    {
        public static bool On = true;
        static NBFPHands H => NBFPHands.Ensure();
        static Transform Cam => NBPlayer.Instance != null && NBPlayer.Instance.cam != null ? NBPlayer.Instance.cam.transform : null;

        static void Snd(string clip, Vector3 at, float v, float pitch = 1f)
        {
            var c = NBSoundtrack.Clip(clip); if (c != null) NBSoundtrack.Play3D(c, at, v, pitch * Random.Range(0.96f, 1.04f), 12f, 0.5f);
        }
        static void Tick(Vector3 at, float v, float pitch) { NBHuntAudio.Spatial(NBAudio.KeyClick(), at, v, pitch * Random.Range(0.95f, 1.05f)); }
        static void Cloth() { var p = NBPlayer.Instance; if (p != null && p.foley != null) p.foley.StepNow(); }

        static Bounds WorldBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 0.05f);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        /// Right shoulder, roughly (camera space), for the reach limit.
        static Vector3 Shoulder(Transform cam) => cam.position + Vector3.down * 0.2f + Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized * 0.18f - Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 0.06f;

        /// The robot can move and is close: actions go fast, no head motion, no inspect (never trap the player).
        public static bool Danger()
        {
            var h = NBHunter.Current; var p = NBPlayer.Instance;
            return h != null && h.Active && p != null && Vector3.Distance(h.transform.position, p.transform.position) < 15f;
        }

        static Quaternion BodyYaw(Transform cam) { Vector3 f = Vector3.ProjectOnPlane(cam.forward, Vector3.up); return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f.normalized) : Quaternion.identity; }

        /// When the clip's hand is furthest from where it started (in the first 75 %): the reach/contact moment.
        public static float ContactTime(NBFPClip.Clip c, int side)
        {
            if (c == null) return 0f;
            var sd = side == 0 ? c.L : c.R; int n = Mathf.Max(2, Mathf.RoundToInt(c.frames * 0.75f)); float best = -1f; int bi = 0;
            Vector3 p0 = new Vector3(sd.p[0], sd.p[1], sd.p[2]);
            for (int f = 0; f < n; f++) { float d = (new Vector3(sd.p[f * 3], sd.p[f * 3 + 1], sd.p[f * 3 + 2]) - p0).sqrMagnitude; if (d > best) { best = d; bi = f; } }
            return bi / c.fps;
        }

        /// A warp target: land the grip on `grip`, keep the clip's own hand orientation at the contact frame
        /// (optionally turned toward along/palm by `turn`).
        static System.Func<NBFPClip.Pose> Target(NBFPClip.Clip c, int side, float tC, System.Func<Vector3> grip, System.Func<Vector3> along = null, System.Func<Vector3> palm = null, float turn = 1f)
        {
            return () =>
            {
                var cam = Cam;
                var at = cam != null ? NBFPClip.Sample(c, side, tC, cam.position, BodyYaw(cam)) : default;
                at.grip = grip();
                if (along != null && palm != null && turn > 0f)
                {
                    Quaternion want = Quaternion.LookRotation(along(), -palm());
                    Quaternion r = Quaternion.Slerp(at.Rot, want, turn);
                    at.along = r * Vector3.forward; at.palm = -(r * Vector3.up);
                }
                return at;
            };
        }

        // ------------------------------------------------------------------------------------------------
        /// 3.2 Pickup on mocap: the reach is a real person's (CC0 UAL "PickUp_Table" for low things, Mixamo
        /// "Picking Up Object" for things at chest height), warped so the fingers close exactly on the item.
        /// Then an inspect look: it comes up in front of you, the head glances down at it, the wrist turns it once.
        /// Moving the mouse cuts the inspect short; with the robot near it is a quick grab and straight to the pocket.
        public static IEnumerator Pickup(NBPlayer p, Transform item, string sound = null)
        {
            var cam = Cam; if (item == null || cam == null) yield break;
            var hands = H; var R = hands.R; var L = hands.L;
            int me = hands.Begin(R);
            Bounds b = WorldBounds(item);
            bool small = b.size.magnitude < 0.12f;
            Vector3 itemC = b.center;
            bool danger = Danger();
            float height = itemC.y - cam.position.y;
            var clip = height < -0.55f ? NBFPClip.Pick("pickup_low") : NBFPClip.Pick("pickup_high", "pickup_low");
            Quaternion cam0 = cam.rotation;
            bool Cancel() => Quaternion.Angle(cam0, cam.rotation) > 25f || !hands.Owns(R, me);

            // within reach: the item; else the closest reachable point (the item covers the rest, hidden by the fingers)
            Vector3 sh = Shoulder(cam);
            Vector3 meet = itemC;
            if (Vector3.Distance(sh, meet) > 0.6f) meet = sh + (meet - sh).normalized * 0.6f;
            Vector3 pinch = small ? new Vector3(0f, -0.03f, 0.065f) : new Vector3(0f, -0.04f, 0.035f);   // hand frame: z fingers, -y palm side
            if (sound != null) Snd(sound, itemC, 0.6f);

            if (clip != null)
            {
                float tC = ContactTime(clip, 1);
                float spd = danger ? 1.9f : 1.15f;
                var tr = new NBFPHands.Track { hand = R, owner = me, tIn = tC * 0.25f, tContact = tC, tRelease = tC, tOut = tC + 0.35f, residual = 0.6f,
                    fingers = small ? NBFPHands.Fingers.FusePinch : NBFPHands.Fingers.PowerGrip, fingerW = 0f };
                Vector3 grabAt = meet;
                tr.target = Target(clip, 1, tC, () => grabAt - (R.Along * pinch.z - R.Palm * pinch.y) * 0.6f);
                Vector3 i0 = item.position; bool attached = false;
                yield return hands.RunClip(clip, 0f, Mathf.Min(NBFPClip.Length(clip), tC + 0.35f), spd, tr, null, danger ? 0f : 0.35f, t =>
                {
                    // an out-of-reach item slides the last bit to the fingers while they close
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tC * 0.6f, tC, t));
                    if (!attached) item.position = i0 + (meet - itemC) * k;
                    tr.fingerW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tC - 0.12f, tC, t));
                    if (!attached && t >= tC)
                    {
                        attached = true;
                        Tick(item.position, 0.35f, small ? 1.9f : 1.2f);
                        hands.Attach(item, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * item.rotation, pinch, 0.14f);
                    }
                });
                if (!attached) { hands.Attach(item, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * item.rotation, pinch, 0.1f); }
                hands.Pose(R, small ? NBFPHands.Fingers.FusePinch : NBFPHands.Fingers.PowerGrip, 0.05f);
            }
            else
            {
                hands.Pose(R, NBFPHands.Fingers.OpenReach, 0.12f);
                hands.MoveTo(R, meet, (Vector3.ProjectOnPlane(itemC - cam.position, Vector3.up).normalized + Vector3.down * 0.4f).normalized, Vector3.down, 0.3f, 0.03f);
                yield return NBFPHands.Wait(0.3f);
                hands.Pose(R, small ? NBFPHands.Fingers.FusePinch : NBFPHands.Fingers.PowerGrip, 0.08f);
                hands.Attach(item, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * item.rotation, pinch, 0.16f);
                Tick(item.position, 0.35f, small ? 1.9f : 1.2f);
            }

            int meL = 0;
            if (!danger && hands.Owns(R, me))
            {
                // inspect look: up in front of the eyes, the head dips to it, the wrist turns it, the left hand helps with big things
                hands.HoldInView(R, new Vector3(0.07f, -0.12f, 0.34f), new Vector3(-0.15f, 0.55f, 0.8f), new Vector3(-0.85f, 0.35f, -0.1f), 0.34f, 0.04f);
                yield return Inspect(R, me, new Vector3(0.07f, -0.12f, 0.34f), small ? 0.9f : 1.2f, Cancel, () =>
                {
                    if (!small && meL == 0)
                    {
                        meL = hands.Begin(L);
                        hands.Pose(L, NBFPHands.Fingers.OpenReach, 0.1f);
                        hands.HoldInView(L, new Vector3(-0.05f, -0.14f, 0.35f), new Vector3(0.3f, 0.5f, 0.8f), new Vector3(0.9f, 0.2f, 0f), 0.25f, 0.03f);
                    }
                });
            }
            NBFPCamera.ClearAct();
            if (meL != 0) yield return hands.End(L, meL, 0.2f);
            // into the pocket: down and out to the right, with a cloth rustle
            if (hands.Owns(R, me))
            {
                hands.HoldInView(R, new Vector3(0.3f, -0.6f, 0.15f), new Vector3(0f, -0.3f, 1f), new Vector3(-0.6f, -0.6f, 0f), danger ? 0.16f : 0.24f, 0.02f);
                Cloth();
                yield return NBFPHands.Wait(danger ? 0.16f : 0.24f);
            }
            hands.Detach(item);
            if (item != null) Object.Destroy(item.gameObject);
            yield return hands.End(R, me, 0.1f);
        }

        /// "Inspect look" (salokh): the held thing is looked over. The head glances down at it (additive, the camera
        /// is still yours), the wrist turns it one way and back, a small settle. midway() runs once at 15 %.
        /// local = where it is held in the lagged camera frame (right, up, forward).
        public static IEnumerator Inspect(NBFPHands.Hand h, int owner, Vector3 local, float secs, System.Func<bool> cancel, System.Action midway = null)
        {
            var hands = H; bool mid = false;
            Vector3 al = new Vector3(-0.15f, 0.55f, 0.8f), pa = new Vector3(-0.85f, 0.35f, -0.1f);
            float glanceP = Mathf.Atan2(-local.y, local.z) * Mathf.Rad2Deg * 0.45f, glanceY = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg * 0.4f;
            for (float t = 0; t < secs; t += Time.deltaTime)
            {
                if (cancel != null && cancel()) break;
                if (!hands.Owns(h, owner)) break;
                float u = t / secs;
                float look = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u * 4f)) * Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((u - 0.8f) * 5f));
                NBFPCamera.ActPitch = glanceP * look; NBFPCamera.ActYaw = glanceY * look;
                // turn it one way, a beat, then back a little: a real look, not a spin
                float a = Mathf.Sin(Mathf.Clamp01(u * 1.15f) * Mathf.PI) * 50f - Mathf.Sin(Mathf.Clamp01((u - 0.6f) * 2.5f) * Mathf.PI) * 15f;
                float tilt = Mathf.Sin(u * Mathf.PI * 2f) * 12f;
                Vector3 alR = Quaternion.AngleAxis(tilt, Vector3.right) * al;
                hands.HoldInView(h, local + new Vector3(0f, Mathf.Sin(t * 2.2f) * 0.005f, 0f), alR, Quaternion.AngleAxis(a, alR) * pa, 0f);
                if (!mid && u > 0.15f) { mid = true; midway?.Invoke(); }
                yield return null;
            }
            NBFPCamera.ActPitch = 0f; NBFPCamera.ActYaw = 0f;
        }

        /// Newspaper / leaflet (street, salokh 16:47): reach for it on real mocap (low: from a bin or the bench,
        /// high: from a board or a shelf), the right hand brings it up, the left hand comes in and they open it
        /// in front of you (a rustle, it unfolds), it is read while held with a person's drift (Mixamo "Texting While
        /// Standing" between the two hands), the head glances down the page; then it folds and goes back where it was.
        /// keepOpen() false = close (E/Esc, a look away, moving, a threat: the caller decides). opened() fires once the
        /// page is up and readable (show the close-up text from then). Never locks the camera. With the robot near: no reading.
        public static IEnumerator ReadPaper(NBPlayer p, Transform paper, System.Func<bool> keepOpen, System.Action opened = null, AudioClip rustle = null)
        {
            var cam = Cam; if (paper == null || cam == null) yield break;
            var hands = H; var R = hands.R; var L = hands.L;
            if (Danger()) yield break;
            Vector3 home = paper.position; Quaternion homeRot = paper.rotation; Vector3 homeScale = paper.localScale; Transform homeParent = paper.parent;
            Bounds b = WorldBounds(paper);
            float width = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z), 0.18f, 0.6f);
            int me = hands.Begin(R), meL = 0;
            void Rustle(float v) { if (rustle != null) AudioSource.PlayClipAtPoint(rustle, paper != null ? paper.position : cam.position, v); else Cloth(); }
            try
            {
                // 1) reach and take it by one edge
                var clip = b.center.y - cam.position.y < -0.55f ? NBFPClip.Pick("pickup_low") : NBFPClip.Pick("pickup_high", "pickup_low");
                Vector3 edge = b.center + Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized * width * 0.3f;
                Vector3 sh = Shoulder(cam); if (Vector3.Distance(sh, edge) > 0.62f) edge = sh + (edge - sh).normalized * 0.62f;
                Vector3 pinch = new Vector3(0f, -0.02f, 0.07f);
                Rustle(0.35f);
                if (clip != null)
                {
                    float tC = ContactTime(clip, 1);
                    var tr = new NBFPHands.Track { hand = R, owner = me, tIn = tC * 0.25f, tContact = tC, tRelease = tC, tOut = tC + 0.3f, residual = 0.6f, fingers = NBFPHands.Fingers.KeyPinch, fingerW = 0f };
                    tr.target = Target(clip, 1, tC, () => edge);
                    bool got = false;
                    yield return hands.RunClip(clip, 0f, Mathf.Min(NBFPClip.Length(clip), tC + 0.3f), 1.2f, tr, null, 0.35f, t =>
                    {
                        tr.fingerW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tC - 0.12f, tC, t));
                        if (!got && t >= tC) { got = true; Tick(edge, 0.2f, 2.4f); paper.SetParent(null, true); hands.Attach(paper, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * paper.rotation, pinch, 0.16f); }
                    }, null, () => keepOpen != null && !keepOpen());
                    if (!got) { paper.SetParent(null, true); hands.Attach(paper, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * paper.rotation, pinch, 0.1f); }
                }
                else { paper.SetParent(null, true); hands.Attach(paper, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * paper.rotation, pinch, 0.2f); }
                if (keepOpen != null && !keepOpen()) goto putBack;

                // 2) up in front of the eyes; the left hand takes the other edge a few frames later; it opens
                Vector3 hold = new Vector3(0f, -0.1f, 0.42f);
                float half = width * 0.5f;
                // the page faces the eyes, top tipped back 20 degrees; hands at its side edges, thumbs in front
                Quaternion pageRot() => hands.LagRot * Quaternion.Euler(20f, 180f, 0f);
                hands.Detach(paper);
                Vector3 p0 = paper.position; Quaternion r0 = paper.rotation;
                hands.Pose(R, NBFPHands.Fingers.KeyPinch, 0.1f);
                hands.HoldInView(R, hold + new Vector3(half * 0.9f, 0f, 0f), new Vector3(-0.25f, 0.85f, 0.3f), new Vector3(-0.95f, 0f, 0.2f), 0.35f, 0.04f);
                yield return NBFPHands.Wait(0.08f);
                meL = hands.Begin(L);
                hands.Pose(L, NBFPHands.Fingers.KeyPinch, 0.12f);
                hands.HoldInView(L, hold + new Vector3(-half * 0.9f, 0f, 0f), new Vector3(0.25f, 0.85f, 0.3f), new Vector3(0.95f, 0f, 0.2f), 0.3f, 0.03f);
                Rustle(0.5f);
                var holdClip = NBFPClip.Get("tablet_hold");
                Vector3 mean = Vector3.zero;
                if (holdClip != null) { int n = 0; for (float u = 2.4f; u < 20.4f; u += 0.5f, n++) mean += (NBFPClip.Sample(holdClip, 0, u, Vector3.zero, Quaternion.identity).grip + NBFPClip.Sample(holdClip, 1, u, Vector3.zero, Quaternion.identity).grip) * 0.5f; mean /= Mathf.Max(1, n); }
                bool told = false; float tt = 0f;
                while (true)
                {
                    tt += Time.deltaTime;
                    float open = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((tt - 0.15f) / 0.3f));   // unfolds once both hands have it
                    Vector3 drift = Vector3.zero;
                    if (holdClip != null)
                    {
                        float u = 2.4f + Mathf.Repeat(tt, 18f);
                        drift = ((NBFPClip.Sample(holdClip, 0, u, Vector3.zero, Quaternion.identity).grip + NBFPClip.Sample(holdClip, 1, u, Vector3.zero, Quaternion.identity).grip) * 0.5f - mean) * 0.5f;
                    }
                    Vector3 c = hold + drift;
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(tt / 0.35f));
                    paper.SetPositionAndRotation(Vector3.Lerp(p0, hands.CamPoint(c), k), Quaternion.Slerp(r0, pageRot(), k));
                    paper.localScale = new Vector3(homeScale.x * Mathf.Lerp(0.55f, 1f, open), homeScale.y, homeScale.z);
                    hands.HoldInView(R, c + new Vector3(half * Mathf.Lerp(0.55f, 0.95f, open), 0f, -0.01f), new Vector3(-0.25f, 0.85f, 0.3f), new Vector3(-0.95f, 0f, 0.2f), 0f);
                    if (tt > 0.12f) hands.HoldInView(L, c + new Vector3(-half * Mathf.Lerp(0.55f, 0.95f, open), 0f, -0.01f), new Vector3(0.25f, 0.85f, 0.3f), new Vector3(0.95f, 0f, 0.2f), 0f);
                    // reading: the eyes go down the page slowly, then back up (additive glance)
                    NBFPCamera.ActPitch = -3f * open + Mathf.Sin(tt * 0.35f) * 1.5f * open;
                    if (!told && open >= 1f) { told = true; opened?.Invoke(); }
                    if (Danger() || (keepOpen != null && !keepOpen() && tt > 0.3f)) break;
                    yield return null;
                }
                NBFPCamera.ClearAct();
                // fold it
                Rustle(0.4f);
                for (float t = 0; t < 0.18f; t += Time.deltaTime) { paper.localScale = new Vector3(homeScale.x * Mathf.Lerp(1f, 0.55f, t / 0.18f), homeScale.y, homeScale.z); yield return null; }
                if (meL != 0) { hands.StartCoroutine(hands.End(L, meL, 0.2f)); meL = 0; }
                hands.Attach(paper, R, me, Vector3.zero, Quaternion.Inverse(NFRot(R)) * paper.rotation, pinch, 0.05f);
            putBack:
                // 3) back where it was: the hand lowers it to its spot and lets go
                if (hands.Owns(R, me))
                {
                    bool quick = Danger();
                    float dur = quick ? 0.15f : 0.4f;
                    Vector3 from = paper.position; Quaternion fromR = paper.rotation;
                    hands.Detach(paper);
                    for (float t = 0; t < dur; t += Time.deltaTime)
                    {
                        float k = Mathf.SmoothStep(0f, 1f, t / dur);
                        Vector3 pos = Vector3.Lerp(from, home, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.05f;
                        paper.SetPositionAndRotation(pos, Quaternion.Slerp(fromR, homeRot, k));
                        paper.localScale = Vector3.Lerp(paper.localScale, homeScale, k);
                        Vector3 gp = pos + (cam.position - pos).normalized * 0.06f; hands.MoveTo(R, () => gp, null, null, 0f);
                        yield return null;
                    }
                    Tick(home, 0.15f, 2.0f);
                }
            }
            finally
            {
                if (paper != null) { hands.Detach(paper); paper.SetParent(homeParent, true); paper.SetPositionAndRotation(home, homeRot); paper.localScale = homeScale; }
                NBFPCamera.ClearAct();
            }
            if (meL != 0) hands.StartCoroutine(hands.End(L, meL, 0.2f));
            yield return hands.End(R, me, 0.2f);
        }

        static Quaternion NFRot(NBFPHands.Hand h) => NBFPHands.HandRot(h);

        // ------------------------------------------------------------------------------------------------
        /// 3.7 Seat one fuse: R rises with the ceramic fuse pinched, lines it up 4 cm out, pushes, it stops just
        /// short, then snaps home with an index press; a spark, a buzz, the slot lamp. Your feet are held while
        /// your hands are in the panel; looking away pauses it. ~1.9 s.
        public static IEnumerator SeatFuse(NBPlayer p, Transform socket, int index)
        {
            var cam = Cam; if (socket == null || cam == null) yield break;
            var hands = H; var R = hands.R;
            Vector3 s = socket.position;
            Vector3 toCam = cam.position - s; toCam.y = 0f; toCam = toCam.sqrMagnitude > 1e-4f ? toCam.normalized : Vector3.back;
            Vector3 inward = -toCam, right = Vector3.Cross(Vector3.up, inward).normalized;
            bool danger = Danger();
            p.MoveLocked = true;
            int me = hands.Begin(R);
            try
            {
                var fuse = MakeFuse(index);
                fuse.rotation = Quaternion.LookRotation(Vector3.up, toCam) * Quaternion.Euler(90f, 0, 0);
                fuse.position = R.Grip;
                Vector3 pinch = new Vector3(0f, -0.025f, 0.075f);
                Quaternion inHand = Quaternion.Inverse(Quaternion.LookRotation(inward, right)) * fuse.rotation;   // fingers into the panel, back of the hand to the right
                Cloth();
                Vector3 GripFor(Vector3 fusePos) => fusePos - (Quaternion.LookRotation(inward, right) * pinch);
                float depth = 0.04f;   // how far out of the clip the fuse is
                hands.Attach(fuse, R, me, Vector3.zero, inHand, pinch, 0.05f);

                var clip = NBFPClip.Pick("press", "interact");
                if (clip != null)
                {
                    // a real button press (Mixamo "Button Pushing" / CC0 UAL "Interact"): its reach, its little
                    // hesitation at the panel, its retreat; the push and the snap are ours, at the contact frame
                    float tC = ContactTime(clip, 1), len = NBFPClip.Length(clip);
                    var tr = new NBFPHands.Track { hand = R, owner = me, tIn = tC * 0.3f, tContact = tC, tRelease = tC + 0.05f, tOut = Mathf.Min(len, tC + 0.6f), residual = 0.2f, fingers = NBFPHands.Fingers.FusePinch };
                    tr.target = Target(clip, 1, tC, () => GripFor(s + toCam * depth), () => inward, () => -right, 0.85f);
                    bool held = false, done = false;
                    yield return hands.RunClip(clip, 0f, len, danger ? 1.8f : 1.25f, tr, null, danger ? 0f : 0.25f, null, t =>
                    {
                        if (t < tC || done) return false;
                        if (!held) { held = true; hands.StartCoroutine(Push()); }
                        return true;
                    });
                    IEnumerator Push()
                    {
                        // push 3.6 cm in 0.12 s, it stops 3 mm short (resists, a tremor), then the snap
                        for (float t = 0; t < 0.12f; t += Time.deltaTime) { depth = Mathf.Lerp(0.04f, 0.003f, Mathf.SmoothStep(0, 1, t / 0.12f)); yield return null; }
                        R.Tremor = 0.0015f; yield return NBFPHands.Wait(danger ? 0.03f : 0.09f); R.Tremor = 0f;
                        depth = 0f; Seat();
                        yield return NBFPHands.Wait(danger ? 0.05f : 0.3f);   // he checks it a beat
                        depth = 0.05f; done = true;
                    }
                }
                else
                {
                    hands.Pose(R, NBFPHands.Fingers.FusePinch, 0.05f);
                    hands.MoveTo(R, () => GripFor(s + toCam * 0.04f), () => inward, () => -right, 0.4f, 0.04f);
                    yield return NBFPHands.Wait(0.45f);
                    hands.MoveTo(R, () => GripFor(s), () => inward, () => -right, 0.12f, 0f);
                    yield return NBFPHands.Wait(0.14f);
                    Seat();
                    yield return NBFPHands.Wait(0.3f);
                }

                void Seat()
                {
                    if (fuse == null || fuse.parent == socket) return;
                    hands.Detach(fuse);
                    fuse.position = s; fuse.SetParent(socket, true);
                    Tick(s, 1f, 0.55f);
                    if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.6f);
                    hands.StartCoroutine(Spark(socket, s, toCam, index));
                }
                Seat();
                yield return hands.End(R, me, 0.25f);
            }
            finally { p.MoveLocked = false; NBFPCamera.ClearAct(); }
            Debug.Log($"NBFPACTIONS fuse {index} seated (mocap hands)");
        }

        static IEnumerator Spark(Transform socket, Vector3 s, Vector3 toCam, int index)
        {
            var spark = new GameObject("Spark").AddComponent<Light>(); spark.type = LightType.Point; spark.color = new Color(0.75f, 0.85f, 1f); spark.range = 1.2f; spark.intensity = 3f;
            spark.transform.position = s + toCam * 0.03f;
            Snd("Recorded/nb_rec_buzz_electric_01", s, 0.35f, 1.2f);
            for (float t = 0; t < 0.08f; t += Time.deltaTime) { spark.intensity = Random.Range(1f, 4f) * (1f - t / 0.08f); yield return null; }
            Object.Destroy(spark.gameObject);
            var lamp = SlotLamp(socket, s, toCam, index);
            var lm = lamp.GetComponent<Renderer>().sharedMaterial;
            lm.SetColor("_EmissionColor", new Color(1.4f, 0.8f, 0.1f));
            yield return new WaitForSeconds(0.4f);
            if (lm != null) lm.SetColor("_EmissionColor", new Color(0.3f, 1.4f, 0.3f));
        }

        static bool Facing(Transform cam, Vector3 s) => Vector3.Dot(cam.forward, (s - cam.position).normalized) > 0.5f;

        public static Transform MakeFuse(int index)
        {
            var fuse = new GameObject("CeramicFuse_" + index).transform;
            var white = NBMat.Lit(new Color(0.82f, 0.8f, 0.74f), 0f, 0.55f);
            var brass = NBMat.Lit(new Color(0.62f, 0.5f, 0.28f), 0.9f, 0.55f);
            void Part(PrimitiveType t, Vector3 lp, Vector3 sc, Material m)
            {
                var g = GameObject.CreatePrimitive(t); Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(fuse, false); g.transform.localPosition = lp; g.transform.localScale = sc; g.GetComponent<Renderer>().sharedMaterial = m;
            }
            Part(PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.026f, 0.022f, 0.026f), white);
            Part(PrimitiveType.Cylinder, new Vector3(0, 0.026f, 0), new Vector3(0.022f, 0.005f, 0.022f), brass);
            Part(PrimitiveType.Cylinder, new Vector3(0, -0.026f, 0), new Vector3(0.022f, 0.005f, 0.022f), brass);
            return fuse;
        }

        static GameObject SlotLamp(Transform socket, Vector3 s, Vector3 toCam, int index)
        {
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(lamp.GetComponent<Collider>()); lamp.name = "FuseLamp_" + index;
            lamp.transform.position = s + Vector3.up * 0.07f + toCam * 0.01f; lamp.transform.localScale = Vector3.one * 0.014f; lamp.transform.SetParent(socket, true);
            var lm = new Material(NBMat.Lit(new Color(0.2f, 0.6f, 0.2f), 0f, 0.8f)); lm.EnableKeyword("_EMISSION"); lm.SetColor("_EmissionColor", new Color(1.2f, 0.15f, 0.1f));
            lamp.GetComponent<Renderer>().sharedMaterial = lm;
            return lamp;
        }

        // ------------------------------------------------------------------------------------------------
        /// 3.4 Key into a lock: R brings the key up, a small searching wiggle, slides it in, turns it 90 degrees in
        /// two steps (resists, then gives), back, out, pocket. The camera stays free. ~2.4 s.
        public static IEnumerator TurnKey(NBPlayer p, Vector3 keyhole, Vector3 doorNormal)
        {
            var cam = Cam; if (cam == null) yield break;
            var hands = H; var R = hands.R; var L = hands.L;
            bool danger = Danger();
            int me = hands.Begin(R), meL = 0;
            Vector3 n = doorNormal.normalized, inward = -n;
            Vector3 right = Vector3.Cross(Vector3.up, inward).normalized;
            var key = MakeKey();
            key.rotation = Quaternion.LookRotation(inward, Vector3.up);
            key.position = R.Grip;
            Vector3 pinch = new Vector3(0f, -0.02f, 0.06f);   // the bow between thumb and bent index
            Snd("Recorded/nb_rec_keys_jingle_01", cam.position, 0.25f);
            float angle = 0f, depth = 0.05f; Vector3 wig = Vector3.zero;
            Vector3 Pal() => Quaternion.AngleAxis(angle, inward) * -right;
            Vector3 GripFor() => keyhole + n * (depth + 0.012f) + wig - (Quaternion.LookRotation(inward, -Pal()) * pinch);
            Quaternion inHand = Quaternion.Inverse(Quaternion.LookRotation(inward, right)) * key.rotation;
            hands.Attach(key, R, me, Vector3.zero, inHand, pinch, 0.05f);
            var clip = NBFPClip.Pick("press", "interact");
            try
            {
                if (clip != null)
                {
                    float tC = ContactTime(clip, 1), len = NBFPClip.Length(clip);
                    var tr = new NBFPHands.Track { hand = R, owner = me, tIn = tC * 0.3f, tContact = tC, tRelease = tC + 0.05f, tOut = Mathf.Min(len, tC + 0.6f), residual = 0.15f, fingers = NBFPHands.Fingers.KeyPinch };
                    tr.target = Target(clip, 1, tC, GripFor, () => inward, Pal, 0.9f);
                    bool started = false, done = false;
                    yield return hands.RunClip(clip, 0f, len, danger ? 1.8f : 1.25f, tr, null, danger ? 0f : 0.25f, null, t =>
                    {
                        if (t < tC || done) return false;
                        if (!started) { started = true; hands.StartCoroutine(Turn()); }
                        return true;
                    });
                    IEnumerator Turn()
                    {
                        // the tip finds the hole (two small circles), slides in, turns 0-60, sticks, 60-90, the latch, back, out
                        depth = 0.03f;
                        if (!danger) for (float t = 0; t < 0.25f; t += Time.deltaTime) { float a2 = t / 0.25f * Mathf.PI * 4f; wig = (right * Mathf.Cos(a2) + Vector3.up * Mathf.Sin(a2)) * 0.004f * (1f - t / 0.25f); yield return null; }
                        wig = Vector3.zero; Tick(keyhole, 0.3f, 2.2f);
                        if (!danger)
                        {
                            meL = hands.Begin(L);
                            hands.Pose(L, NBFPHands.Fingers.FlatPush, 0.1f);
                            Vector3 brace = keyhole - right * 0.2f + Vector3.up * 0.05f + n * 0.03f;
                            hands.MoveTo(L, () => brace, () => (Vector3.up * 0.8f + inward * 0.3f).normalized, () => inward, 0.3f, 0.03f);
                        }
                        for (float t = 0; t < 0.2f; t += Time.deltaTime) { depth = Mathf.Lerp(0.03f, 0f, t * t / 0.04f); yield return null; }
                        depth = 0f; Tick(keyhole, 0.35f, 1.6f); Tick(keyhole, 0.25f, 1.9f);
                        for (float t = 0; t < 0.18f; t += Time.deltaTime) { angle = Mathf.SmoothStep(0f, 60f, t / 0.18f); yield return null; }
                        Tick(keyhole, 0.9f, 0.8f);
                        R.Tremor = 0.0012f; yield return NBFPHands.Wait(danger ? 0.03f : 0.08f); R.Tremor = 0f;
                        for (float t = 0; t < 0.12f; t += Time.deltaTime) { angle = Mathf.SmoothStep(60f, 90f, t / 0.12f); yield return null; }
                        angle = 90f; Tick(keyhole, 0.9f, 0.5f);
                        Snd("Recorded/nb_rec_hatch_close_01", keyhole, 0.45f, 1.3f);   // the latch
                        if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.8f);
                        yield return NBFPHands.Wait(danger ? 0.08f : 0.25f);
                        for (float t = 0; t < 0.15f; t += Time.deltaTime) { angle = Mathf.SmoothStep(90f, 0f, t / 0.15f); yield return null; }
                        angle = 0f; Tick(keyhole, 0.3f, 1.4f);
                        if (meL != 0) hands.StartCoroutine(hands.End(L, meL, 0.22f));
                        for (float t = 0; t < 0.15f; t += Time.deltaTime) { depth = Mathf.Lerp(0f, 0.06f, t / 0.15f); yield return null; }
                        done = true;
                    }
                }
                else
                {
                    hands.Pose(R, NBFPHands.Fingers.KeyPinch, 0.06f);
                    hands.MoveTo(R, GripFor, () => inward, Pal, 0.4f, 0.04f);
                    yield return NBFPHands.Wait(0.4f);
                    depth = 0f; yield return NBFPHands.Wait(0.2f);
                    for (float t = 0; t < 0.3f; t += Time.deltaTime) { angle = Mathf.SmoothStep(0f, 90f, t / 0.3f); yield return null; }
                    Tick(keyhole, 0.9f, 0.5f);
                    Snd("Recorded/nb_rec_hatch_close_01", keyhole, 0.45f, 1.3f);
                    yield return NBFPHands.Wait(0.25f);
                }
                // into the pocket
                if (hands.Owns(R, me))
                {
                    hands.HoldInView(R, new Vector3(0.3f, -0.6f, 0.15f), new Vector3(0f, -0.3f, 1f), new Vector3(-0.6f, -0.6f, 0f), 0.25f, 0.02f);
                    Cloth();
                    yield return NBFPHands.Wait(0.25f);
                }
            }
            finally
            {
                hands.Detach(key); if (key != null) Object.Destroy(key.gameObject);
                NBFPCamera.ClearAct();
            }
            yield return hands.End(R, me, 0.1f);
        }

        static void KeyRot(Transform key, Vector3 inward, float angle) { /* the key turns with the hand: it rides in the fingers */ }

        public static Transform MakeKey()
        {
            var key = new GameObject("FPKey").transform;
            var steel = NBMat.Lit(new Color(0.55f, 0.53f, 0.48f), 0.85f, 0.6f);
            void Part(Vector3 lp, Vector3 sc)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(key, false); g.transform.localPosition = lp; g.transform.localScale = sc; g.GetComponent<Renderer>().sharedMaterial = steel;
            }
            Part(new Vector3(0, 0, 0.035f), new Vector3(0.006f, 0.012f, 0.05f));      // shank (tip at +z)
            Part(new Vector3(0, -0.008f, 0.05f), new Vector3(0.004f, 0.01f, 0.012f)); // bit
            Part(new Vector3(0, 0, -0.005f), new Vector3(0.006f, 0.032f, 0.026f));    // bow (held)
            return key;
        }
    }
}
