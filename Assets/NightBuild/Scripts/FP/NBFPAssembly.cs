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

        /// Step A: the eye. ~4.2 s. Both hands bring the lens up, line it up with the three notches (a small
        /// searching twist), push it in (resists, then the bayonet click), twist to lock (second click), the left
        /// hand steadies the mask; hands back off; silence; then the lens wakes and focuses on you.
        IEnumerator FPEyeInstall()
        {
            var hands = NBFPHands.Ensure(); var R = hands.R; var L = hands.L;
            var lensEye = LensEye(out float d);
            Vector3 socket = lensEye.position;
            Vector3 head = robot.Body.head.position;
            Vector3 fwd = Vector3.ProjectOnPlane(robot.transform.forward, Vector3.up).normalized;
            Vector3 axis = (Vector3.ProjectOnPlane(socket - head, Vector3.up).normalized * 0.4f + fwd * 0.6f).normalized;   // out of the face
            Vector3 side = Vector3.Cross(Vector3.up, axis).normalized;   // to the robot's left = our right when facing it
            SetEyes(0f);
            player.SetCollision(false);

            // lean in: eye level, a little to our right of the socket so the right hand has room
            var camLean = StartCoroutine(SmoothCam(socket + axis * 0.42f + side * 0.07f + Vector3.up * 0.03f, socket, 1.0f));
            // R brings the lens up from below the frame (as if from the pocket of the overalls)
            int oR = hands.Begin(R);
            var lens = MakeLensModule(d);
            lens.position = R.Grip; lens.rotation = Quaternion.LookRotation(axis, Vector3.up);
            float spin = 25f, depth = 0.16f, twist = 0f;
            // the lens pose follows these numbers; the right hand rides with it (fingertips on the rim)
            Quaternion LensRot() => Quaternion.AngleAxis(-(spin + twist), axis) * Quaternion.LookRotation(axis, Vector3.up);
            Vector3 LensPos() => socket + axis * depth;
            Vector3 handAlong = (-axis * 0.75f + Vector3.up * 0.35f - side * 0.2f).normalized;   // fingers toward the face
            Vector3 HandPalm() => Quaternion.AngleAxis(-(spin + twist), axis) * (-side * 0.9f + Vector3.up * 0.2f).normalized;
            Vector3 pinch = new Vector3(0f, -d * 0.5f - 0.012f, 0.072f);   // lens centre: fingertips on the right rim
            Vector3 GripFor() => LensPos() - Quaternion.LookRotation(handAlong, -HandPalm()) * pinch;
            hands.Pose(R, NBFPHands.Fingers.LensHold, 0.1f);
            hands.MoveTo(R, GripFor, () => handAlong, HandPalm, 0.6f, 0.05f);
            Quaternion inHand = Quaternion.Inverse(Quaternion.LookRotation(handAlong, -HandPalm())) * LensRot();
            hands.Attach(lens, R, oR, Vector3.zero, inHand, pinch, 0.12f);
            Click(socket, 0.15f, 2.6f);   // glass/metal tick
            yield return NBFPHands.Wait(0.6f);
            // L joins 3 frames later, fingertips under the barrel (it steadies, it doesn't mirror)
            int oL = hands.Begin(L);
            hands.Pose(L, NBFPHands.Fingers.OpenReach, 0.1f);
            Vector3 LGrip() => LensPos() - side * (d * 0.5f + 0.05f) - Vector3.up * 0.04f + axis * 0.03f;
            hands.MoveTo(L, LGrip, () => (-axis * 0.6f + Vector3.up * 0.5f + side * 0.3f).normalized, () => (side * 0.8f + Vector3.up * 0.4f).normalized, 0.35f, 0.03f);
            yield return camLean;
            // 1.2 align: 4 cm out, the lens turns to find the notches (25 -> 0, overshoot back 5)
            for (float t = 0; t < 0.3f; t += Time.deltaTime) { depth = Mathf.Lerp(0.16f, 0.04f, Mathf.SmoothStep(0, 1, t / 0.3f)); yield return null; }
            hands.Pose(L, NBFPHands.Fingers.LensHold, 0.1f);
            for (float t = 0; t < 0.3f; t += Time.deltaTime) { spin = Mathf.Lerp(25f, -5f, Mathf.SmoothStep(0, 1, t / 0.3f)); yield return null; }
            Click(socket, 0.12f, 2.2f);
            for (float t = 0; t < 0.12f; t += Time.deltaTime) { spin = Mathf.Lerp(-5f, 0f, t / 0.12f); yield return null; }
            spin = 0f;
            // L lets go of the lens and steadies the mask: fingertips on the porcelain cheek below the socket
            hands.Pose(L, NBFPHands.Fingers.FlatPush, 0.12f);
            Vector3 cheek = socket - Vector3.up * (d * 0.9f + 0.03f) - side * 0.02f + axis * 0.035f;
            hands.MoveTo(L, () => cheek, () => (Vector3.up * 0.7f - axis * 0.5f + side * 0.2f).normalized, () => -axis, 0.25f, 0.01f);
            // 1.6 push in: 1.5 cm in 0.2 s, stops 2 mm short, then the bayonet click
            for (float t = 0; t < 0.2f; t += Time.deltaTime) { depth = Mathf.Lerp(0.04f, 0.017f, Mathf.SmoothStep(0, 1, t / 0.2f)); yield return null; }
            R.Tremor = 0.001f; yield return NBFPHands.Wait(0.08f); R.Tremor = 0f;
            for (float t = 0; t < 0.04f; t += Time.deltaTime) { depth = Mathf.Lerp(0.017f, 0.012f, t / 0.04f); yield return null; }
            depth = 0.012f;
            Click(socket, 0.7f, 1.9f); robot.PlayServo(0.12f);
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(0.4f);
            // twist 20 degrees clockwise to lock: second click
            hands.Pose(R, NBFPHands.Fingers.KeyPinch, 0.08f);
            for (float t = 0; t < 0.25f; t += Time.deltaTime) { twist = Mathf.SmoothStep(0f, 20f, t / 0.25f); depth = Mathf.Lerp(0.012f, 0.006f, t / 0.25f); yield return null; }
            Click(socket, 0.8f, 1.6f);
            yield return NBFPHands.Wait(0.15f);
            // the real eye takes over exactly where the module sits (no growth, no pop)
            hands.Detach(lens);
            SetEyes(1f);
            lens.gameObject.SetActive(false);
            // 2.1 the index finger presses the ribbon home behind it
            hands.Pose(R, NBFPHands.Fingers.Point, 0.08f);
            Vector3 ribbon = socket - Vector3.up * (d * 0.45f) + side * (d * 0.35f);
            hands.MoveTo(R, () => ribbon - (-axis * 0.75f + Vector3.up * 0.2f).normalized * 0.085f + axis * 0.01f, () => (-axis * 0.75f + Vector3.up * 0.2f).normalized, () => Vector3.down, 0.2f, 0.01f);
            yield return NBFPHands.Wait(0.22f);
            Click(socket, 0.35f, 2.4f);
            yield return NBFPHands.Wait(0.12f);
            // 2.5 both hands back off ~15 cm and hover: he waits. Silence.
            hands.Pose(R, NBFPHands.Fingers.Relaxed, 0.15f); hands.Pose(L, NBFPHands.Fingers.Relaxed, 0.15f);
            hands.MoveTo(R, R.Grip + axis * 0.15f - Vector3.up * 0.05f, R.Along, R.Palm, 0.35f, 0f);
            yield return NBFPHands.Wait(0.05f);
            hands.MoveTo(L, L.Grip + axis * 0.14f - Vector3.up * 0.06f, L.Along, L.Palm, 0.35f, 0f);
            NBTension.DeadAir(1f);
            yield return NBFPHands.Wait(0.75f);
            // 3.1 the lens wakes: whirr, it focuses (two small iris pulses), a stepped servo turn toward you
            var whir = new GameObject("Whir").AddComponent<AudioSource>(); whir.transform.position = socket;
            whir.clip = NBAudio.Servo(); whir.pitch = 2.2f; whir.volume = 0.3f; whir.spatialBlend = 1f; whir.Play(); Destroy(whir.gameObject, 1.6f);
            for (int i = 0; i < 2; i++) { SetEyes(0.93f); yield return new WaitForSeconds(0.06f); SetEyes(1f); yield return new WaitForSeconds(0.14f); }
            robot.PlayServo(0.3f);
            // the hero flinches back a hair (breath catch), the hands drop out of frame
            if (NBFPCamera.Instance != null) NBFPCamera.Instance.Kick(-0.6f);
            StartCoroutine(hands.End(R, oR, 0.3f));
            yield return NBFPHands.Wait(0.06f);
            yield return hands.End(L, oL, 0.3f);
            Destroy(lens.gameObject);
        }

        // ---------------- the arm ----------------
        /// Step B: the arm. ~6 s. Both hands carry the heavy arm up to the empty shoulder (it sinks a little: weight),
        /// slide it along the socket, it stops 1 cm short, a small corrective lift, CLUNK home; L holds it while R turns
        /// the bolt with a hex key in ratchet strokes (the bolt visibly turns and sinks); hands back off; its fingers
        /// ripple once; he flinches.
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
            var camGo = StartCoroutine(SmoothCam(sh + toCam * 0.5f + side * 0.1f + Vector3.up * 0.12f, sh - Vector3.up * 0.1f, 1.0f));   // close enough that both hands reach the arm

            // the arm comes up from below the frame in both hands, already carried
            float lift = -0.35f, slide = 0.10f, tilt = 12f, sag = 0f;
            Vector3 ArmPos() => sh + sockAxis * slide + Vector3.up * (lift + sag) + toCam * 0.02f;
            Quaternion ArmRot() => Quaternion.AngleAxis(tilt, side) * seated;
            spare.Shoulder.SetPositionAndRotation(ArmPos(), ArmRot());
            spare.Show();
            if (NBStingers.Instance != null) NBStingers.Instance.Ui(NBStingers.Instance.clank, 0.35f);
            Vector3 Wrist() => 2f * spare.Mid - spare.Shoulder.position;
            Vector3 ArmDir() => (Wrist() - spare.Shoulder.position).normalized;
            Vector3 Upper() => Vector3.Lerp(spare.Shoulder.position, spare.Mid, 0.55f);
            Vector3 Fore() => Vector3.Lerp(spare.Mid, Wrist(), 0.45f);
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
            // 1.5 slide along the socket axis, stops 1 cm short (misaligned)
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.5f);
                lift = Mathf.Lerp(-0.05f, -0.012f, k); slide = Mathf.Lerp(0.10f, 0.012f, k); tilt = Mathf.Lerp(12f, 5f, k);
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
