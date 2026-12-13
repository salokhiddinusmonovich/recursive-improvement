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

        // ------------------------------------------------------------------------------------------------
        /// 3.2 Pickup: R reaches with an open hand, closes on the item (pinch or grip by size), brings it up in
        /// front of the eyes, turns it once, then pockets it. Moving the mouse puts it away early. ~1.6 s.
        public static IEnumerator Pickup(NBPlayer p, Transform item, string sound = null)
        {
            var cam = Cam; if (item == null || cam == null) yield break;
            var hands = H; var R = hands.R; var L = hands.L;
            int me = hands.Begin(R);
            Bounds b = WorldBounds(item);
            float size = b.size.magnitude;
            bool small = size < 0.12f;
            Vector3 itemC = b.center;
            Quaternion cam0 = cam.rotation;
            bool Cancel() => Quaternion.Angle(cam0, cam.rotation) > 25f || !hands.Owns(R, me);

            // where the hand meets it: the item if it is within reach, else the closest reachable point toward it
            // (the item covers the rest of the way, hidden by the closing hand)
            Vector3 sh = Shoulder(cam);
            Vector3 meet = itemC;
            if (Vector3.Distance(sh, meet) > 0.58f) meet = sh + (meet - sh).normalized * 0.58f;
            float height = itemC.y - cam.position.y;
            Vector3 fwdFlat = Vector3.ProjectOnPlane(itemC - cam.position, Vector3.up).normalized;
            if (fwdFlat.sqrMagnitude < 0.01f) fwdFlat = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            // from above for low things, from the side for things at chest height and up
            float side01 = Mathf.Clamp01((height + 0.45f) / 0.4f);
            Vector3 palm = Vector3.Slerp(Vector3.down, (fwdFlat - Vector3.Cross(Vector3.up, fwdFlat) * 0.8f).normalized, side01).normalized;
            Vector3 along = Vector3.Slerp((fwdFlat + Vector3.down * 0.5f).normalized, (fwdFlat + Vector3.up * 0.25f).normalized, side01);
            Vector3 approach = meet + Vector3.up * 0.06f * (1f - side01) - fwdFlat * 0.04f;

            hands.Pose(R, NBFPHands.Fingers.OpenReach, 0.12f);
            hands.MoveTo(R, approach - palm * 0.01f, along, palm, 0.26f, 0.03f);
            if (sound != null) Snd(sound, itemC, 0.6f);
            Vector3 i0 = item.position;
            for (float t = 0; t < 0.26f; t += Time.deltaTime)
            {
                // an out-of-reach item slides in to meet the fingers over the last part of the reach
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.26f, t));
                item.position = i0 + (meet - itemC) * k;
                yield return null;
            }
            // contact: fingers close, the item rides in the fingers from here
            hands.Pose(R, small ? NBFPHands.Fingers.FusePinch : NBFPHands.Fingers.PowerGrip, 0.08f);
            Tick(item.position, 0.35f, small ? 1.9f : 1.2f);
            Vector3 pinch = small ? new Vector3(0f, -0.03f, 0.065f) : new Vector3(0f, -0.04f, 0.035f);   // hand frame: z fingers, -y palm side
            Quaternion inHand = Quaternion.Inverse(NFRot(R)) * item.rotation;
            hands.Attach(item, R, me, Vector3.zero, inHand, pinch, 0.18f);
            yield return null;
            // lift it up in front of the eyes (lagged camera frame: it trails a turn a little)
            hands.HoldInView(R, new Vector3(0.07f, -0.11f, 0.33f), new Vector3(-0.15f, 0.55f, 0.8f), new Vector3(-0.85f, 0.35f, -0.1f), 0.32f, 0.04f);
            int meL = 0;
            bool cancelled = false;
            for (float t = 0; t < 0.32f; t += Time.deltaTime) { if (Cancel()) { cancelled = true; break; } yield return null; }
            if (cancelled) goto pocket;
            // the left hand comes in a few frames later and helps turn it (only for bigger things)
            if (!small)
            {
                yield return NBFPHands.Wait(0.06f);
                meL = hands.Begin(L);
                hands.Pose(L, NBFPHands.Fingers.OpenReach, 0.1f);
                hands.HoldInView(L, new Vector3(-0.05f, -0.13f, 0.34f), new Vector3(0.3f, 0.5f, 0.8f), new Vector3(0.9f, 0.2f, 0f), 0.25f, 0.03f);
            }
            // turn it once: wrist roll (palm swings), a slow look over it
            for (float t = 0; t < 0.85f; t += Time.deltaTime)
            {
                if (Cancel()) break;
                float a = Mathf.Sin(t / 0.85f * Mathf.PI) * 55f;
                hands.HoldInView(R, new Vector3(0.07f, -0.11f + Mathf.Sin(t * 2.2f) * 0.006f, 0.33f), new Vector3(-0.15f, 0.55f, 0.8f), Quaternion.AngleAxis(a, new Vector3(-0.15f, 0.55f, 0.8f)) * new Vector3(-0.85f, 0.35f, -0.1f), 0f);
                if (meL != 0 && t > 0.15f) hands.Pose(L, NBFPHands.Fingers.LensHold, 0.12f);
                yield return null;
            }
            pocket:
            if (meL != 0) yield return hands.End(L, meL, 0.2f);
            // into the pocket: down and out to the right, with a cloth rustle
            if (hands.Owns(R, me))
            {
                hands.HoldInView(R, new Vector3(0.3f, -0.6f, 0.15f), new Vector3(0f, -0.3f, 1f), new Vector3(-0.6f, -0.6f, 0f), 0.24f, 0.02f);
                Cloth();
                yield return NBFPHands.Wait(0.24f);
            }
            hands.Detach(item);
            if (item != null) Object.Destroy(item.gameObject);
            yield return hands.End(R, me, 0.1f);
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
            p.MoveLocked = true;
            int me = hands.Begin(R);

            var fuse = MakeFuse(index);
            fuse.rotation = Quaternion.LookRotation(Vector3.up, toCam) * Quaternion.Euler(90f, 0, 0);
            // the fuse starts in the hand, below the frame; the hand brings it up
            Vector3 handStart = R.Grip;
            fuse.position = handStart;
            Vector3 pinch = new Vector3(0f, -0.025f, 0.075f);
            Quaternion inHand = Quaternion.Inverse(Quaternion.LookRotation(inward, right)) * fuse.rotation;   // hand frame at the slot: fingers into the panel, back of the hand to the right
            hands.Pose(R, NBFPHands.Fingers.FusePinch, 0.05f);
            Cloth();
            // 0.0-0.4: up to 4 cm in front of the clip, rotating the last 15 degrees to match the slot
            Vector3 front = s + toCam * 0.04f;
            Vector3 GripFor(Vector3 fusePos) => fusePos - (Quaternion.LookRotation(inward, -(-right)) * pinch);
            hands.MoveTo(R, () => GripFor(front), () => inward, () => -right, 0.4f, 0.04f);
            hands.Attach(fuse, R, me, Vector3.zero, inHand, pinch, 0.05f);
            for (float t = 0; t < 0.4f; ) { if (Facing(cam, s)) t += Time.deltaTime; yield return null; }
            yield return NBFPHands.Wait(0.12f);
            // 0.6: push 3 cm in 0.12 s, stops 3 mm short (it resists)
            hands.MoveTo(R, () => GripFor(s + toCam * 0.004f), () => inward, () => -right, 0.12f, 0f);
            for (float t = 0; t < 0.12f; ) { if (Facing(cam, s)) t += Time.deltaTime; yield return null; }
            R.Tremor = 0.0015f;
            yield return NBFPHands.Wait(0.08f);
            R.Tremor = 0f;
            // the snap: the last 3 mm in 0.03 s, the index finger gives it an extra press
            hands.MoveTo(R, () => GripFor(s), () => inward, () => -right, 0.03f, 0f);
            hands.Finger(R, 0, 20f, 0.04f);
            yield return NBFPHands.Wait(0.04f);
            hands.Detach(fuse);
            fuse.position = s; fuse.SetParent(socket, true);
            Tick(s, 1f, 0.55f);
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.6f);
            // spark + buzz, then the lamp goes red -> amber -> green
            var spark = new GameObject("Spark").AddComponent<Light>(); spark.type = LightType.Point; spark.color = new Color(0.75f, 0.85f, 1f); spark.range = 1.2f; spark.intensity = 3f;
            spark.transform.position = s + toCam * 0.03f;
            Snd("Recorded/nb_rec_buzz_electric_01", s, 0.35f, 1.2f);
            for (float t = 0; t < 0.08f; t += Time.deltaTime) { spark.intensity = Random.Range(1f, 4f) * (1f - t / 0.08f); yield return null; }
            Object.Destroy(spark.gameObject);
            var lamp = SlotLamp(socket, s, toCam, index);
            var lm = lamp.GetComponent<Renderer>().sharedMaterial;
            lm.SetColor("_EmissionColor", new Color(1.4f, 0.8f, 0.1f));
            // the hand hovers a moment: he checks it
            hands.Pose(R, NBFPHands.Fingers.Relaxed, 0.12f);
            hands.MoveTo(R, () => GripFor(s) + toCam * 0.05f, () => inward, () => -right, 0.18f, 0f);
            yield return NBFPHands.Wait(0.4f);
            lm.SetColor("_EmissionColor", new Color(0.3f, 1.4f, 0.3f));
            yield return hands.End(R, me, 0.25f);
            p.MoveLocked = false;
            Debug.Log($"NBFPACTIONS fuse {index} seated (hands)");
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
            int me = hands.Begin(R);
            Vector3 n = doorNormal.normalized, inward = -n;
            Vector3 right = Vector3.Cross(Vector3.up, inward).normalized;
            var key = MakeKey();
            key.rotation = Quaternion.LookRotation(inward, Vector3.up);
            key.position = R.Grip;
            // bow between thumb and bent index: the key's bow sits ~6 cm in front of the palm centre
            Vector3 pinch = new Vector3(0f, -0.02f, 0.06f);
            hands.Pose(R, NBFPHands.Fingers.KeyPinch, 0.06f);
            Snd("Recorded/nb_rec_keys_jingle_01", cam.position, 0.25f);
            float angle = 0f; float depth = 0.14f; Vector3 wig = Vector3.zero;
            Vector3 Pal() => Quaternion.AngleAxis(angle, inward) * -right;
            Vector3 KeyPos() => keyhole + n * (depth + 0.012f) + wig;
            Vector3 GripFor() => KeyPos() - (Quaternion.LookRotation(inward, -Pal()) * pinch) - inward * 0.0f;
            Quaternion inHand = Quaternion.Inverse(Quaternion.LookRotation(inward, right)) * key.rotation;
            hands.MoveTo(R, GripFor, () => inward, Pal, 0.4f, 0.04f);
            hands.Attach(key, R, me, Vector3.zero, inHand, pinch, 0.05f);
            yield return NBFPHands.Wait(0.4f);
            // the tip finds the hole: two small circles
            depth = 0.03f;
            hands.MoveTo(R, GripFor, () => inward, Pal, 0.1f, 0f);
            for (float t = 0; t < 0.25f; t += Time.deltaTime) { float a = t / 0.25f * Mathf.PI * 4f; wig = (right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * 0.004f * (1f - t / 0.25f); yield return null; }
            wig = Vector3.zero; Tick(keyhole, 0.3f, 2.2f);
            // the second hand braces flat on the door next to the lock, a few frames later
            int meL = hands.Begin(L);
            hands.Pose(L, NBFPHands.Fingers.FlatPush, 0.1f);
            Vector3 brace = keyhole - right * 0.2f + Vector3.up * 0.05f + n * 0.03f;
            hands.MoveTo(L, () => brace, () => (Vector3.up * 0.8f + inward * 0.3f).normalized, () => inward, 0.3f, 0.03f);
            // slide in 2.5 cm
            for (float t = 0; t < 0.2f; t += Time.deltaTime) { depth = Mathf.Lerp(0.03f, 0f, t * t / 0.04f); yield return null; }
            depth = 0f; Tick(keyhole, 0.35f, 1.6f); Tick(keyhole, 0.25f, 1.9f);
            // turn: 0-60 over 0.18 s, sticks, 60-90 over 0.12 s
            for (float t = 0; t < 0.18f; t += Time.deltaTime) { angle = Mathf.SmoothStep(0f, 60f, t / 0.18f); KeyRot(key, inward, angle); yield return null; }
            Tick(keyhole, 0.9f, 0.8f);
            R.Tremor = 0.0012f; yield return NBFPHands.Wait(0.08f); R.Tremor = 0f;
            for (float t = 0; t < 0.12f; t += Time.deltaTime) { angle = Mathf.SmoothStep(60f, 90f, t / 0.12f); KeyRot(key, inward, angle); yield return null; }
            angle = 90f; KeyRot(key, inward, angle);
            Tick(keyhole, 0.9f, 0.5f);
            Snd("Recorded/nb_rec_hatch_close_01", keyhole, 0.45f, 1.3f);   // the latch
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.8f);
            yield return NBFPHands.Wait(0.25f);
            // back and out
            for (float t = 0; t < 0.15f; t += Time.deltaTime) { angle = Mathf.SmoothStep(90f, 0f, t / 0.15f); KeyRot(key, inward, angle); yield return null; }
            angle = 0f; Tick(keyhole, 0.3f, 1.4f);
            yield return hands.End(L, meL, 0.22f);
            for (float t = 0; t < 0.15f; t += Time.deltaTime) { depth = Mathf.Lerp(0f, 0.05f, t / 0.15f); yield return null; }
            hands.HoldInView(R, new Vector3(0.3f, -0.6f, 0.15f), new Vector3(0f, -0.3f, 1f), new Vector3(-0.6f, -0.6f, 0f), 0.25f, 0.02f);
            Cloth();
            yield return NBFPHands.Wait(0.25f);
            hands.Detach(key); Object.Destroy(key.gameObject);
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
