using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Robot assembly beats with real first-person hands (reference/FP_ANIMATION_GUIDE.md 3.10).
    /// Replaces the old "eye grows in from nothing" and the fade-to-black arm cuts: every part TRAVELS into its
    /// socket in the hands, every seat has two stages (resists, then gives) with a click, and the robot reacts
    /// after each step. The camera eases in close (the robot is scripted here, so no danger), never orbits.
    public partial class NBCinematics
    {
        public static bool FPAssembly = true;
        /// The arm-fit step with FP hands. false: the eye keeps its hands, the arm uses the old cut (ArmOneCut/ArmCuts).
        /// Launch flag -nbNoArmHands forces false.
        public static bool FPArmHands = System.Array.Exists(System.Environment.GetCommandLineArgs(), x => x == "-nbArmHands");   // shipped: the arm step uses the old cut (ArmOneCut); -nbArmHands to test the FP arm

        // ---------------- the lens eye ----------------
        /// The robot's camera-lens eye in the model (the one with the biggest renderer), and its world size.
        Transform LensEye(out float diameter)
        {
            diameter = 0.06f;
            var model = robot.transform.Find("UNIT7_Model") ?? FindDeep(robot.transform, "UNIT7_Model");
            Transform best = null; float bestSize = 0f;
            if (model != null)
                foreach (var t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name != "EyeL" && t.name != "EyeR") continue;
                    float s = 0f;
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true)) s = Mathf.Max(s, r.localBounds.size.magnitude * t.lossyScale.magnitude);
                    if (best == null || s > bestSize) { best = t; bestSize = s; }
                }
            if (best == null) best = robot.Body.eyeR != null ? robot.Body.eyeR : robot.Body.head;
            if (bestSize > 0.01f) diameter = Mathf.Clamp(bestSize * 0.6f, 0.035f, 0.09f);
            return best;
        }

        /// A lens module that looks like the real eye: dark housing, glass, the (dead) red ring, three locating notches.
        Transform MakeLensModule(float d)
        {
            var root = new GameObject("FPLensModule").transform;
            var housing = NBMat.Lit(new Color(0.07f, 0.07f, 0.075f), 0.6f, 0.45f);
            var glass = NBMat.Lit(new Color(0.02f, 0.025f, 0.035f), 0.2f, 0.92f);
            var ring = new Material(NBMat.Lit(new Color(0.35f, 0.08f, 0.07f), 0f, 0.5f)); ring.EnableKeyword("_EMISSION"); ring.SetColor("_EmissionColor", Color.black);
            var steel = NBMat.Lit(new Color(0.55f, 0.55f, 0.57f), 0.9f, 0.5f);
            GameObject Part(PrimitiveType t, Vector3 lp, Vector3 sc, Material m, Vector3 euler)
            {
                var g = GameObject.CreatePrimitive(t); Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root, false); g.transform.localPosition = lp; g.transform.localScale = sc; g.transform.localEulerAngles = euler;
                g.GetComponent<Renderer>().sharedMaterial = m; return g;
            }
            // +z = out of the face (the glass), -z = into the socket
            Part(PrimitiveType.Cylinder, new Vector3(0, 0, -0.012f), new Vector3(d * 0.92f, 0.014f, d * 0.92f), housing, new Vector3(90, 0, 0));       // barrel
            Part(PrimitiveType.Cylinder, new Vector3(0, 0, 0.002f), new Vector3(d, 0.004f, d), ring, new Vector3(90, 0, 0)).name = "Ring";        // LED ring
            Part(PrimitiveType.Cylinder, new Vector3(0, 0, 0.0045f), new Vector3(d * 0.72f, 0.003f, d * 0.72f), housing, new Vector3(90, 0, 0));  // bezel
            Part(PrimitiveType.Sphere, new Vector3(0, 0, 0.004f), new Vector3(d * 0.6f, d * 0.6f, d * 0.22f), glass, Vector3.zero);                // glass dome
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                Part(PrimitiveType.Cube, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * d * 0.47f + Vector3.forward * -0.016f, new Vector3(0.006f, 0.006f, 0.008f), steel, new Vector3(0, 0, i * 120f));   // bayonet lugs
            }
            Part(PrimitiveType.Cube, new Vector3(0, -d * 0.2f, -0.026f), new Vector3(0.012f, 0.003f, 0.02f), NBMat.Lit(new Color(0.75f, 0.55f, 0.15f), 0.3f, 0.5f), Vector3.zero);   // ribbon tail
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        /// Step A: the eye, on real mocap (Mixamo "Working On Device", CC0 UAL "Fixing_Kneeling" fallback).
        /// The hands keep the actor's timing, small corrections and finger work; they are warped onto the lens and
        /// the porcelain cheek, and the story beats ride on the clip clock: up with the lens (he glances at it),
        /// line up the three notches (a searching twist), push (resists), bayonet click, twist to lock (second click),
        /// the index presses the ribbon home, hands hover back, silence, the lens wakes and focuses on you, a flinch.
        IEnumerator FPEyeInstall()
        {
            var hands = NBFPHands.Ensure(); var R = hands.R; var L = hands.L;
            var lensEye = LensEye(out float d);
            Vector3 socket = lensEye.position;
            Vector3 head = robot.Body.head.position;
            Vector3 fwd = Vector3.ProjectOnPlane(robot.transform.forward, Vector3.up).normalized;
            Vector3 axis = (Vector3.ProjectOnPlane(socket - head, Vector3.up).normalized * 0.4f + fwd * 0.6f).normalized;   // out of the face
            Vector3 side = Vector3.Cross(Vector3.up, axis).normalized;
            SetEyes(0f);
            player.SetCollision(false);
            // a little above and back from the socket, looking down at the work (fp2: at 42 cm, eye level, the forearm filled 60 % of the frame)
            var camLean = StartCoroutine(SmoothCam(socket + axis * 0.58f + side * 0.1f + Vector3.up * 0.15f, socket - side * 0.04f, 1.0f));
            int oR = hands.Begin(R), oL = hands.Begin(L);
            var lens = MakeLensModule(d);
            lens.position = R.Grip; lens.rotation = Quaternion.LookRotation(axis, Vector3.up);
            float spin = 25f, depth = 0.16f, twist = 0f; bool lensIn = false;
            Quaternion LensRot() => Quaternion.AngleAxis(-(spin + twist), axis) * Quaternion.LookRotation(axis, Vector3.up);
            Vector3 LensPos() => socket + axis * depth;
            // fp3 (salokh: "the hand comes out over the hand"): the hand came from the screen centre straight along the
            // view line and covered the socket. Now the wrist sits low-right (camera right is -side), the fingers reach
            // up-left to the lens and pinch it at the tips, palm toward the face: the socket stays in view.
            // fp5 log: with the old angle the wrist sat dead centre, 44 cm out: it hid the socket. The camera now looks from
            // a little to the left (+side) and the hand comes in from the right, almost sideways, fingers first.
            Vector3 handAlong = (-axis * 0.25f + Vector3.up * 0.38f + side * 0.89f).normalized;
            Vector3 HandPalm() => Quaternion.AngleAxis(-(spin + twist) * 0.6f, handAlong) * Vector3.ProjectOnPlane(-axis + Vector3.up * 0.15f, handAlong).normalized;
            Vector3 pinch = new Vector3(0f, -d * 0.5f - 0.012f, 0.072f);
            Vector3 lensGrip() => LensPos() - Quaternion.LookRotation(handAlong, -HandPalm()) * pinch;
            Vector3 ribbon = socket - Vector3.up * (d * 0.45f) + side * (d * 0.35f);
            Vector3 ribAlong = (-axis * 0.5f + Vector3.up * 0.35f + side * 0.45f).normalized;   // index from the lower right too
            Vector3 ribbonGrip() => ribbon - ribAlong * 0.085f + axis * 0.01f;
            // the left hand steadies the mask from its side (screen left), never over the face
            Vector3 cheek = head + side * 0.095f - Vector3.up * 0.02f + axis * 0.015f;
            float rib = 0f, hover = 0f;   // 0..1 blends: lens -> ribbon press, hands backing off
            Vector3 RGrip() => Vector3.Lerp(lensGrip(), ribbonGrip(), rib) + axis * hover * 0.3f - Vector3.up * hover * 0.6f - side * hover * 0.12f;   // job done: down toward the body and out of frame (fp6: it rested on the robot's chest)
            Vector3 RAlong() => Vector3.Slerp(handAlong, ribAlong, rib).normalized;
            Vector3 RPalm() => Vector3.Slerp(HandPalm(), Vector3.down, rib).normalized;
            Vector3 LGrip() => cheek + axis * hover * 0.3f - Vector3.up * hover * 0.6f + side * hover * 0.1f;
            Quaternion inHand = Quaternion.Inverse(Quaternion.LookRotation(handAlong, -HandPalm())) * LensRot();
            hands.Attach(lens, R, oR, Vector3.zero, inHand, pinch, 0.12f);
            Click(socket, 0.15f, 2.6f);

            var clip = NBFPClip.Pick("work", "fix_kneel");
            if (clip == null) { Debug.LogWarning("NBFPASSEMBLY: no work clip"); }
            float tR = clip != null ? Mathf.Max(0.35f, NBFPActions.ContactTime(clip, 1) * 0.5f) : 0.6f;   // R lands on its working pose
            float tL = tR + 0.25f;                                                                          // L a beat later (no twinning)
            // timeline on the clip clock (seconds)
            const float tAlign = 1.0f, tSpin = 1.35f, tPush = 1.75f, tClick = 2.05f, tTwist = 2.15f, tLock = 2.45f, tRib = 2.6f, tRibClick = 2.95f, tHover = 3.1f, tWake = 3.9f, tEnd = 4.6f;
            var trR = new NBFPHands.Track { hand = R, owner = oR, tIn = 0.05f, tContact = tR, tRelease = tEnd, tOut = tEnd + 0.4f, residual = 0.3f, fingers = NBFPHands.Fingers.LensHold };
            trR.target = () => { var at = NBFPClip.Sample(clip, 1, tR, player.cam.transform.position, Quaternion.Euler(0, player.cam.transform.eulerAngles.y, 0)); at.grip = RGrip(); Quaternion q = Quaternion.LookRotation(RAlong(), -RPalm()); at.along = q * Vector3.forward; at.palm = -(q * Vector3.up); return at; };
            var trL = new NBFPHands.Track { hand = L, owner = oL, tIn = 0.2f, tContact = tL, tRelease = tEnd, tOut = tEnd + 0.4f, residual = 0.25f, fingers = NBFPHands.Fingers.FlatPush };
            Vector3 lAlong = (Vector3.up * 0.8f - axis * 0.35f - side * 0.2f).normalized;
            Vector3 lPalm = Vector3.ProjectOnPlane(-side, lAlong).normalized;   // palm on the side of the mask
            trL.target = () => { var at = NBFPClip.Sample(clip, 0, tL, player.cam.transform.position, Quaternion.Euler(0, player.cam.transform.eulerAngles.y, 0)); at.grip = LGrip(); Quaternion q = Quaternion.LookRotation(lAlong, -lPalm); at.along = q * Vector3.forward; at.palm = -(q * Vector3.up); return at; };
            bool clicked = false, locked = false, swapped = false, ribbed = false, woke = false, flinched = false;
            System.Action<float> beats = t =>
            {
                // he looks at the lens on the way up (inspect glance), then at the socket
                NBFPCamera.ActPitch = -6f * NBFPClip.Window(t, 0.1f, 0.45f, 0.7f, 1.0f);
                if (t > tR && t < tAlign) depth = Mathf.Lerp(0.16f, 0.04f, Mathf.SmoothStep(0, 1, (t - tR) / (tAlign - tR)));
                if (t >= tAlign && t < tSpin) spin = Mathf.Lerp(25f, -5f, Mathf.SmoothStep(0, 1, (t - tAlign) / (tSpin - tAlign)));
                if (t >= tSpin && t < tPush) { if (spin < -4.5f) Click(socket, 0.12f, 2.2f); spin = Mathf.Lerp(-5f, 0f, (t - tSpin) / 0.12f); depth = 0.04f; }
                if (t >= tPush && t < tClick) { spin = 0f; depth = Mathf.Lerp(0.04f, 0.017f, Mathf.SmoothStep(0, 1, (t - tPush) / 0.2f)); R.Tremor = t > tPush + 0.2f ? 0.001f : 0f; }
                if (t >= tClick && !clicked) { clicked = true; R.Tremor = 0f; depth = 0.012f; Click(socket, 0.7f, 1.9f); robot.PlayServo(0.12f); if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.4f); }   // fingers stay in the tip pinch (KeyPinch read as a fist here)
                if (t >= tTwist && t < tLock) { twist = Mathf.SmoothStep(0f, 20f, (t - tTwist) / (tLock - tTwist)); depth = Mathf.Lerp(0.012f, 0.006f, (t - tTwist) / (tLock - tTwist)); }
                if (t >= tLock && !locked) { locked = true; twist = 20f; Click(socket, 0.8f, 1.6f); }
                if (t >= tLock + 0.12f && !swapped) { swapped = true; hands.Detach(lens); SetEyes(1f); lens.gameObject.SetActive(false); lensIn = true; trR.fingers = NBFPHands.Fingers.Point; }
                if (t >= tRib && t < tRibClick) rib = Mathf.SmoothStep(0f, 1f, (t - tRib) / (tRibClick - tRib));
                if (t >= tRibClick && !ribbed) { ribbed = true; rib = 1f; Click(socket, 0.35f, 2.4f); }
                if (t >= tHover) { hover = Mathf.SmoothStep(0f, 1f, (t - tHover) / 0.5f); trR.fingers = NBFPHands.Fingers.Relaxed; trL.fingers = NBFPHands.Fingers.Relaxed; }
                if (t >= tHover + 0.05f && hover < 0.2f) NBTension.DeadAir(1f);
                if (t >= tWake && !woke) { woke = true; StartCoroutine(Wake()); }
                if (t >= tEnd - 0.15f && !flinched) { flinched = true; if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(-0.6f); }
            };
            if (clip != null)
            {
                var run = StartCoroutine(hands.RunClip(clip, 0f, tEnd, 1f, trR, trL, 0f, beats));
                yield return camLean;
                yield return run;
            }
            else
            {
                yield return camLean;
                for (float t = 0; t < tEnd; t += Time.deltaTime) { beats(t); hands.MoveTo(R, RGrip, RAlong, RPalm, 0f); hands.MoveTo(L, LGrip, () => lAlong, () => lPalm, 0f); yield return null; }
            }
            if (!swapped) { hands.Detach(lens); SetEyes(1f); }
            NBFPCamera.ClearAct();
            StartCoroutine(hands.End(R, oR, 0.3f));
            yield return NBFPHands.Wait(0.06f);
            yield return hands.End(L, oL, 0.3f);
            Destroy(lens.gameObject);

            IEnumerator Wake()
            {
                // the lens wakes: whirr, it focuses (two small iris pulses), a stepped servo turn toward you
                var whir = new GameObject("Whir").AddComponent<AudioSource>(); whir.transform.position = socket;
                whir.clip = NBAudio.Servo(); whir.pitch = 2.2f; whir.volume = 0.3f; whir.spatialBlend = 1f; whir.Play(); Destroy(whir.gameObject, 1.6f);
                for (int i = 0; i < 2; i++) { SetEyes(0.93f); yield return new WaitForSeconds(0.06f); SetEyes(1f); yield return new WaitForSeconds(0.14f); }
                robot.PlayServo(0.3f);
            }
        }

        // ---------------- the arm ----------------
        /// Step B: the arm. ~6 s. Both hands carry the heavy arm up to the empty shoulder (it sinks a little: weight),
        /// slide it along the socket, it stops 1 cm short, a small corrective lift, CLUNK home; L holds it while R turns
        /// the bolt with a hex key in ratchet strokes (the bolt visibly turns and sinks); hands back off; its fingers
        /// ripple once; he flinches.
        // ---------------- carrying the spare arm to the robot (salokh 12-14: "the arm flies, the arm disappears") ----------------
        // It used to stay on the bench after you took it, then vanish when you fitted it. Now both hands carry it low
        // across the view (R under the upper arm, L under the forearm) until the fit's cut goes black.
        bool armCarry; Coroutine armCarryCo; NBLooseArm carried; int carryOR = -1, carryOL = -1;

        void StartCarryArm(NBLooseArm spare)
        {
            if (!FPAssembly || spare == null || spare.Shoulder == null || player == null || player.cam == null) return;
            if (armCarryCo != null) StopCoroutine(armCarryCo);
            armCarry = true; carried = spare;
            armCarryCo = StartCoroutine(CarryArm(spare));
        }

        /// instant: the screen is black, so the hands just let go (no drop animation needed).
        IEnumerator StopCarryArm(bool instant)
        {
            if (!armCarry && armCarryCo == null) yield break;
            armCarry = false;
            if (armCarryCo != null) { StopCoroutine(armCarryCo); armCarryCo = null; }
            var hands = NBFPHands.Instance;
            if (hands != null)
            {
                if (carryOR >= 0) StartCoroutine(hands.End(hands.R, carryOR, instant ? 0.02f : 0.25f));
                if (carryOL >= 0) yield return hands.End(hands.L, carryOL, instant ? 0.02f : 0.25f);
            }
            carryOR = carryOL = -1;
        }

        IEnumerator CarryArm(NBLooseArm spare)
        {
            var hands = NBFPHands.Ensure(); var R = hands.R; var L = hands.L;
            carryOR = hands.Begin(R); carryOL = hands.Begin(L);
            hands.Pose(R, NBFPHands.Fingers.PowerGrip, 0.2f); hands.Pose(L, NBFPHands.Fingers.PowerGrip, 0.2f);
            Transform sh = spare.Shoulder;
            Vector3 p0 = sh.position; Quaternion r0 = sh.rotation;
            // the carry pose, in the (lagged) camera frame: low, across the view, shoulder end on the right
            Vector3 CarryMid() { float t = Time.time; return hands.CamPoint(new Vector3(0.03f + Mathf.Sin(t * 1.3f) * 0.006f, -0.31f + Mathf.Sin(t * 2.1f) * 0.005f, 0.47f)); }
            Vector3 CarryAlong() => hands.CamDir(new Vector3(-0.95f, 0.06f, 0.3f));
            hands.MoveTo(R, () => spare.Upper - hands.CamDir(Vector3.up) * 0.035f, () => hands.CamDir(new Vector3(-0.15f, 0.2f, 1f)), () => hands.CamDir(Vector3.up), 0.45f);
            hands.MoveTo(L, () => spare.Fore - hands.CamDir(Vector3.up) * 0.035f, () => hands.CamDir(new Vector3(0.15f, 0.2f, 1f)), () => hands.CamDir(Vector3.up), 0.55f);
            NBStingers.Instance?.Ui(NBStingers.Instance.clank, 0.25f);
            float lift = 0f;
            while (armCarry && sh != null)
            {
                if (NBHunter.Current != null && NBHunter.Current.Active) { armCarry = false; break; }   // safety: never carry into the hunt
                lift = Mathf.MoveTowards(lift, 1f, Time.deltaTime / 0.55f);
                float k = Mathf.SmoothStep(0f, 1f, lift);
                // target rotation: turn the arm so its length runs across the view
                Quaternion want = Quaternion.FromToRotation(spare.Along, CarryAlong()) * sh.rotation;
                Quaternion rot = Quaternion.Slerp(r0, want, k);
                if (k >= 1f) rot = want;
                sh.rotation = rot;
                Vector3 target = sh.position + (CarryMid() - spare.Mid);   // shoulder position that puts Mid on the carry point
                sh.position = Vector3.Lerp(p0, target, k);
                yield return null;
            }
        }

        IEnumerator FPArmAttach(NBLooseArm spare, Transform robotArm)
        {
            var hands = NBFPHands.Ensure(); var R = hands.R; var L = hands.L;
            Vector3 sh = robotArm.position;
            Vector3 toCam = Vector3.ProjectOnPlane(player.transform.position - sh, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, toCam).normalized;
            Quaternion seated = robotArm.rotation;
            Vector3 sockAxis = (-Vector3.ProjectOnPlane(robot.transform.right, Vector3.up).normalized);   // the arm slides in from outside the shoulder
            if (robot.Body.torso != null && Vector3.Dot(sockAxis, sh - robot.Body.torso.position) < 0f) sockAxis = -sockAxis;
            player.SetCollision(false);
            var camGo = StartCoroutine(SmoothCam(sh + toCam * 0.66f + side * 0.2f + Vector3.up * 0.2f, sh + Vector3.up * 0.04f, 1.0f));   // fp7: the head was still cut off; aim between head and shoulder   // fp6: at 0.55 m the head was cut off and the forearm filled the frame; back, up and a little left, looking down at the work

            // the arm comes up from below the frame in both hands, already carried
            float lift = -0.35f, slide = 0.10f, tilt = 12f, sag = 0f;
            // the carried arm moves like something a person holds (Mixamo "Box Idle": the drift between the two hands)
            var carry = NBFPClip.Pick("hold_box", "carry_walk"); Vector3 carryMean = Vector3.zero; float carryAmt = 1f;
            Vector3 CarryMid(float u) => carry == null ? Vector3.zero : (NBFPClip.Sample(carry, 0, u, Vector3.zero, Quaternion.identity).grip + NBFPClip.Sample(carry, 1, u, Vector3.zero, Quaternion.identity).grip) * 0.5f;
            if (carry != null) { int n = 0; for (float u = 0f; u < NBFPClip.Length(carry); u += 0.2f, n++) carryMean += CarryMid(u); carryMean /= Mathf.Max(1, n); }
            float carryT0 = Time.time;
            Vector3 Drift() { if (carry == null) return Vector3.zero; Vector3 m = CarryMid(Mathf.Repeat(Time.time - carryT0, NBFPClip.Length(carry))) - carryMean; return Quaternion.Euler(0, player.cam.transform.eulerAngles.y, 0) * (m * 0.5f * carryAmt); }
            Vector3 ArmPos() => sh + sockAxis * slide + Vector3.up * (lift + sag) + toCam * 0.02f + Drift();
            Quaternion ArmRot() => Quaternion.AngleAxis(tilt, side) * seated;
            spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot());
            spare.Show();
            if (NBStingers.Instance != null) NBStingers.Instance.Ui(NBStingers.Instance.clank, 0.35f);
            Vector3 Wrist() => 2f * spare.Mid - spare.Shoulder.position;
            Vector3 ArmDir() => (Wrist() - spare.Shoulder.position).normalized;
            // fp7: R gripped right at the robot's shoulder, so the forearm ran up the middle of the frame and read as a
            // punch. Both hands now carry the part low: R just above the elbow, L under the forearm.
            Vector3 Upper() => Vector3.Lerp(spare.Shoulder.position, spare.Mid, 0.85f);
            Vector3 Fore() => Vector3.Lerp(spare.Mid, Wrist(), 0.6f);
            // grips: R wraps the upper arm from above-front, L cradles the forearm from below
            Vector3 PalmR() => Vector3.ProjectOnPlane((Upper() - player.cam.transform.position).normalized + Vector3.down * 0.6f, ArmDir()).normalized;
            Vector3 AlongR() => Vector3.Cross(ArmDir(), PalmR()) * (Vector3.Dot(Vector3.Cross(ArmDir(), PalmR()), Vector3.down) > 0 ? 1f : -1f);
            Vector3 PalmL() => Vector3.ProjectOnPlane(Vector3.up, ArmDir()).normalized;
            Vector3 AlongL() => Vector3.ProjectOnPlane(-toCam, ArmDir()).normalized;
            int oR = hands.Begin(R), oL = hands.Begin(L);
            hands.Pose(R, NBFPHands.Fingers.PowerGrip, 0.1f); hands.Pose(L, NBFPHands.Fingers.PowerGrip, 0.1f);
            hands.MoveTo(R, () => Upper() - PalmR() * 0.035f - AlongR() * 0.02f, AlongR, PalmR, 0f);
            hands.MoveTo(L, () => Fore() - PalmL() * 0.04f, AlongL, PalmL, 0f);
            Vector3 breathEffort = Vector3.zero;
            // 0.0-0.8 lift into view; the weight sinks it 2 cm at the top
            for (float t = 0; t < 0.8f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.8f);
                lift = Mathf.Lerp(-0.35f, -0.05f, k); sag = -Mathf.Sin(k * Mathf.PI) * 0.02f;
                spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot());
                yield return null;
            }
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(1.5f);
            yield return camGo;
            // inspect look (salokh): he looks the arm over before fitting it. The head glances along it to the
            // elbow and back, the hands turn it a little (roll about its own axis, a tilt), a breath; then the fit.
            {
                Vector3 armAxis0 = ArmDir();
                float roll = 0f; float t0 = 0f, dur = Short ? 0.9f : 1.4f;
                for (; t0 < dur; t0 += Time.deltaTime)
                {
                    float u = t0 / dur;
                    float look = NBFPClip.Window(u, 0f, 0.25f, 0.7f, 1f);
                    NBFPCamera.ActPitch = -5f * look; NBFPCamera.ActYaw = 7f * Mathf.Sin(u * Mathf.PI) * Mathf.Sign(Vector3.Dot(armAxis0, player.cam.transform.right));
                    roll = Mathf.Sin(u * Mathf.PI * 2f) * 11f; tilt = 12f + Mathf.Sin(u * Mathf.PI) * 6f;
                    sag = -0.02f + Mathf.Sin(t0 * 2.4f) * 0.004f;   // the weight: he re-takes it once
                    spare.Shoulder.SetPositionAndRotation(ArmPos(), Quaternion.AngleAxis(roll, armAxis0) * ArmRot());
                    yield return null;
                }
                NBFPCamera.ClearAct(); tilt = 12f; sag = 0f;
                spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot());
            }
            // 1.5 slide along the socket axis, stops 1 cm short (misaligned)
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.5f);
                lift = Mathf.Lerp(-0.05f, -0.012f, k); slide = Mathf.Lerp(0.10f, 0.012f, k); tilt = Mathf.Lerp(12f, 5f, k); carryAmt = 1f - k;
                spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot());
                yield return null;
            }
            Click(sh, 0.3f, 1.3f);
            R.Tremor = L.Tremor = 0.0015f;
            yield return NBFPHands.Wait(0.15f);
            // a small corrective lift and turn
            for (float t = 0; t < 0.25f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.25f);
                lift = Mathf.Lerp(-0.012f, 0f, k); tilt = Mathf.Lerp(5f, 0f, k);
                spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot());
                yield return null;
            }
            R.Tremor = L.Tremor = 0f;
            // 2.3 push home: the last centimetre in 0.08 s, CLUNK
            for (float t = 0; t < 0.08f; t += Time.deltaTime) { slide = Mathf.Lerp(0.012f, 0f, t / 0.08f); spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot()); yield return null; }
            slide = 0f; spare.Shoulder.SetPositionAndRotation(sh, seated);
            Click(sh, 1f, 0.7f); player.Shake(0.3f);
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(1.5f);
            robot.PlayServo(0.2f);
            yield return NBFPHands.Wait(0.2f);

            // 2.5 L keeps holding; R lets go, dips out of frame and comes back with the hex key
            Vector3 boltAxis = (toCam * 0.8f + Vector3.up * 0.2f).normalized;
            Vector3 bolt = sh + boltAxis * 0.045f + Vector3.up * 0.02f - sockAxis * 0.01f;
            var boltGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(boltGo.GetComponent<Collider>()); boltGo.name = "ShoulderBolt";
            boltGo.transform.localScale = new Vector3(0.016f, 0.004f, 0.016f);
            boltGo.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.5f, 0.5f, 0.52f), 0.9f, 0.45f);
            float boltOut = 0.012f, boltTurn = 0f;
            void PlaceBolt() { boltGo.transform.SetPositionAndRotation(bolt + boltAxis * boltOut, Quaternion.AngleAxis(boltTurn, boltAxis) * Quaternion.FromToRotation(Vector3.up, boltAxis)); }
            PlaceBolt(); boltGo.transform.SetParent(robotArm, true);
            hands.HoldInView(R, new Vector3(0.28f, -0.55f, 0.2f), new Vector3(0f, 0.3f, 1f), new Vector3(-0.7f, -0.5f, 0f), 0.25f, 0f);
            hands.Pose(R, NBFPHands.Fingers.Relaxed, 0.1f);
            yield return NBFPHands.Wait(0.3f);
            var key = MakeHexKey();
            float wrist = 0f;
            Vector3 boltSide = Vector3.Cross(boltAxis, Vector3.up).normalized;
            Vector3 KeyTip() => bolt + boltAxis * (boltOut + 0.004f);
            Vector3 PalmK() => Quaternion.AngleAxis(wrist, boltAxis) * Vector3.down;
            Vector3 AlongK() => Quaternion.AngleAxis(wrist, boltAxis) * boltSide;
            // the key's long arm goes into the bolt along its axis; the short arm is in the fist
            Vector3 KeyGrip() => KeyTip() + boltAxis * 0.07f;
            Vector3 GripK() => KeyGrip() - PalmK() * 0.005f - AlongK() * 0.03f;
            key.SetPositionAndRotation(R.Grip, Quaternion.LookRotation(-boltAxis, -PalmK()));
            hands.Pose(R, NBFPHands.Fingers.ToolGrip, 0.08f);
            hands.Attach(key, R, oR, Vector3.zero, Quaternion.Inverse(Quaternion.LookRotation(AlongK(), -PalmK())) * Quaternion.LookRotation(-boltAxis, -PalmK()), new Vector3(0.0f, -0.005f, 0.03f), 0.15f);
            hands.MoveTo(R, () => GripK() + boltAxis * 0.06f, AlongK, PalmK, 0.35f, 0.03f);
            Click(sh, 0.2f, 2.8f);   // tool pickup tick
            yield return NBFPHands.Wait(0.35f);
            // seat the tip in the bolt head: a small wiggle
            hands.MoveTo(R, GripK, AlongK, PalmK, 0.12f, 0f);
            for (float t = 0; t < 0.12f; t += Time.deltaTime) { wrist = Mathf.Sin(t / 0.12f * Mathf.PI * 2f) * 6f; yield return null; }
            wrist = 0f; Click(sh, 0.3f, 2.2f);
            // ratchet strokes: 140 degrees forward with the bolt, back without it (click)
            int strokes = Short ? 3 : 5;
            for (int i = 0; i < strokes; i++)
            {
                bool last = i == strokes - 1;
                float dur = last ? 0.45f : 0.35f;
                float b0 = boltTurn;
                for (float t = 0; t < dur; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0, 1, t / dur);
                    wrist = Mathf.Lerp(-70f, 70f, k); boltTurn = b0 + 140f * k; boltOut = Mathf.Max(0f, 0.012f * (1f - (i + k) / strokes));
                    PlaceBolt();
                    yield return null;
                }
                if (last) { Click(sh, 0.6f, 0.9f); if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.5f); }
                for (float t = 0; t < 0.14f; t += Time.deltaTime) { wrist = Mathf.Lerp(70f, -70f, t / 0.14f); yield return null; }
                Click(sh, 0.45f, 1.85f + Random.Range(-0.1f, 0.1f));   // the ratchet
            }
            wrist = 0f;
            // pull the key out, both hands back off and drop away
            hands.MoveTo(R, () => GripK() + boltAxis * 0.08f, AlongK, PalmK, 0.15f, 0f);
            yield return NBFPHands.Wait(0.15f);
            spare.Hide(); NBLooseArm.ShowRobotArm();
            hands.Pose(L, NBFPHands.Fingers.Relaxed, 0.12f);
            hands.MoveTo(L, L.Grip + toCam * 0.15f - Vector3.up * 0.04f, L.Along, L.Palm, 0.3f, 0f);
            yield return NBFPHands.Wait(0.3f);
            // its fingers ripple once (each 0.05 s after the last)
            var fingers = robot.Body.fingers;
            for (float t = 0; t < 0.8f; t += Time.deltaTime)
            {
                for (int i = 0; i < fingers.Count; i++)
                {
                    float local = Mathf.Clamp01((t - i * 0.05f) / 0.3f);
                    fingers[i].localRotation = Quaternion.Euler(-(robot.Body.FingerCurl + Mathf.Sin(local * Mathf.PI) * 35f), 0, 0);
                }
                yield return null;
            }
            // he flinches: a small yaw back, the breath catches; hands out of frame
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(-1f);
            StartCoroutine(hands.End(R, oR, 0.25f));
            yield return NBFPHands.Wait(0.07f);
            yield return hands.End(L, oL, 0.25f);
            hands.Detach(key); Destroy(key.gameObject);
            player.SetCollision(true);
        }

        Transform MakeHexKey()
        {
            var k = new GameObject("FPHexKey").transform;
            var m = NBMat.Lit(new Color(0.08f, 0.08f, 0.09f), 0.7f, 0.45f);
            void Part(Vector3 lp, Vector3 sc)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(k, false); g.transform.localPosition = lp; g.transform.localScale = sc; g.GetComponent<Renderer>().sharedMaterial = m;
            }
            Part(new Vector3(0, 0, 0.035f), new Vector3(0.005f, 0.005f, 0.07f));     // long arm (into the bolt, toward +z)
            Part(new Vector3(0, -0.012f, -0.001f), new Vector3(0.005f, 0.028f, 0.005f));   // short arm (in the fist)
            return k;
        }
    }
}
