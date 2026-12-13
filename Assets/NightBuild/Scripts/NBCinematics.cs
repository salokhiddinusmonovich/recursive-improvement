using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// In-engine cutscenes: the intro, the moment UNIT-7 wakes up, and a short scene before each ending.
    /// Everything is driven from code (camera focus + robot joint animation), no Timeline assets needed.
    public partial class NBCinematics : MonoBehaviour
    {
        public string Subtitle { get; private set; }
        public bool Letterbox { get; private set; }
        /// Full-screen story card (black screen, centred text) and its fade.
        public string Card { get; private set; }
        public float CardAlpha { get; private set; }

        IEnumerator ShowCard(string key, float seconds)
        {
            Card = NBLoc.T(key);
            for (float t = 0f; t < seconds && !skip; t += Time.deltaTime)
            {
                if (NBInput.Pressed(NBKey.Space) || NBInput.Pressed(NBKey.Enter)) skip = true;
                CardAlpha = Mathf.Clamp01(t / 0.6f) * Mathf.Clamp01((seconds - t) / 0.5f);
                yield return null;
            }
            Card = null; CardAlpha = 0f;
        }

        NBNightManager night;
        NBPlayer player;
        NBRobot robot;
        Transform target;
        bool skip;

        void Awake()
        {
            target = new GameObject("CineTarget").transform;
        }

        void Setup()
        {
            night = NBNightManager.Instance;
            player = night.player;
            robot = night.robot;
        }

        void Begin()
        {
            Setup();
            night.InCutscene = true;
            Letterbox = true;
            skip = false;
            if (player != null) player.InputLocked = true;
            if (robot != null) robot.Scripted = true;
        }

        void End(bool giveControl)
        {
            Subtitle = null;
            Letterbox = false;
            night.CineLamp = -1f;
            if (player != null) { player.ClearFocus(); player.InputLocked = !giveControl; }
            if (robot != null) robot.Scripted = false;
            night.InCutscene = false;
        }

        IEnumerator Wait(float seconds, bool skippable = true)
        {
            float t = 0f;
            while (t < seconds && !(skippable && skip))
            {
                t += Time.deltaTime;
                if (skippable && (NBInput.Pressed(NBKey.Space) || NBInput.Pressed(NBKey.Enter))) skip = true;
                yield return null;
            }
        }

        void Look(Vector3 worldPoint, float speed)
        {
            target.position = worldPoint;
            if (player != null) player.FocusOn(target, speed);
        }

        void Look(Transform t, float speed, float upOffset = 0f) { Look(t.position + Vector3.up * upOffset, speed); }

        IEnumerator HeadTo(Quaternion to, float duration, bool stepped)
        {
            var head = robot.Body.head;
            var from = head.localRotation;
            float t = 0f, step = 0f;
            while (t < duration)
            {
                t += Time.deltaTime; step += Time.deltaTime;
                if (!stepped) head.localRotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0, 1, t / duration));
                else if (step > 0.09f) { step = 0f; head.localRotation = Quaternion.Slerp(from, to, Mathf.Clamp01(t / duration) + Random.Range(-0.05f, 0.05f)); }
                yield return null;
            }
            head.localRotation = to;
        }

        Quaternion BaseHead => Quaternion.Euler(robot.Body.HeadPitchBase, 0, robot.Body.HeadTiltBase);

        // ---------------- INTRO ----------------
        public IEnumerator Intro()
        {
            Begin();
            var body = robot.Body;
            var eng = NBEngineer.Instance;
            robot.SnapTo(0);
            body.neck.localRotation = Quaternion.identity;
            body.head.localRotation = Quaternion.Euler(48, 0, 10); // slumped, powered off
            var spare = NBLooseArm.Instance;
            Transform robotArm = null;
            if (spare != null)
            {
                var model = robot.transform.Find("UNIT7_Model") ?? FindDeep(robot.transform, "UNIT7_Model");
                if (model != null) robotArm = FindDeep(model, "ShoulderL");
                if (robotArm != null) robotArm.localScale = Vector3.one * 1e-4f;   // the left arm is off: it lies on the workbench
                else spare = null;
            }

            // sit him at the desk
            Vector3 stand = player.transform.position;
            float standYaw = player.Yaw;
            var stool = GameObject.Find("DeskStool");
            Vector3 seat = stool != null ? new Vector3(stool.transform.position.x, stand.y, stool.transform.position.z - 0.01f) : stand + player.transform.forward * 0.3f;
            Transform lapT = night.laptop;
            Vector3 lapFrom = lapT != null ? lapT.position : Vector3.zero;
            Transform screenT = night.laptopScreen != null ? night.laptopScreen : night.laptop;
            // eyes rest between the screen and the keys, so the hands on the keyboard stay in frame
            Vector3 deskView = Vector3.Lerp(screenT.position, night.laptop.position, 0.5f);
            player.SetCollision(false);
            // turned on the stool toward UNIT-7, the diagnostic tablet in his hands
            Vector3 robotFace = body.head.position - Vector3.up * 0.05f;
            Vector3 toRobot = Vector3.ProjectOnPlane(robotFace - seat, Vector3.up).normalized;
            Vector3 tabletView = seat + toRobot * 1.0f + Vector3.up * 0.74f;   // eyes ~30 degrees down: the tablet low in frame, UNIT-7 above it
            seat = new Vector3(-1.05f, stand.y, 1.9f);   // pushed back from the desk, turned toward UNIT-7: the film's framing
            Vector3 filmView = robotFace + new Vector3(-0.4f, 0.06f, 0.5f);   // the film's framing: lamp top-left, wall left, UNIT-7 big at the light edge
            player.Teleport(seat, YawTo(seat, filmView), 12f);
            player.EyeOffset = -0.36f;
            night.LampDim = 0.75f;
            if (eng != null) { eng.Sit = 1f; eng.Arms = NBEngineer.ArmPose.Tablet; eng.TabletOnDesk = false; }
            player.Lean = 0.02f;

            // fade in from black: looking down at the tablet
            Card = " ";
            Subtitle = NBLoc.T("c_night");
            Look(filmView, 3f);
            for (float t = 0; t < 1.8f && !skip; t += Time.deltaTime) { CardAlpha = 1f - t / 1.8f; SkipCheck(); yield return null; }
            Card = null; CardAlpha = 0f;
            var tension = NBTension.Get();
            yield return Wait(3.0f);   // the lamp's buzz, the fan. nothing else.
            if (!skip)
            {
                // HOOK: the night number
                yield return Speak("p_n214", 0.6f);
                Look(robotFace, 1.2f);          // it sits there, slumped, under the lamp
                yield return Wait(1.6f);
                Look(tabletView, 1.8f);
                yield return Wait(0.6f);
            }
            if (!skip)
            {
                // MYSTERY: last night's servo log
                if (eng != null) eng.Tapping = true;
                yield return TypeLine(NBLoc.T("c_armlog"), false);
                if (eng != null) eng.Tapping = false;
                yield return Wait(1.2f);
                yield return Speak("p_notme", 0.5f);
            }
            GameObject redNote = MakeRedNote(robotFace, seat + Vector3.up * 1.0f);
            if (!skip && redNote != null)
            {
                // he looks up, past it, at the wall: the room goes quiet, and there is the note
                tension.Build(5f, 0.8f);
                Look(robotFace, 1.0f);
                yield return Wait(1.4f);
                NBTension.DeadAir(3.2f);
                Look(redNote.transform.position, 0.8f);
                yield return Wait(1.5f);
                player.Zoom = 0.5f;                // the eye settles on it
                yield return Wait(1.6f);
                tension.Cut();
                yield return Speak("p_note", 0.8f);
                player.Zoom = 0f;
                Look(robotFace, 1.2f);
                yield return Wait(1.2f);
            }
            if (spare != null && robotArm != null)
            {
                if (!skip) yield return FitArm(spare, robotArm, seat, body);
                spare.Hide(); robotArm.localScale = Vector3.one;
                player.Teleport(seat); player.EyeOffset = -0.36f; if (eng != null) { eng.Sit = 1f; eng.TabletOnDesk = true; }
                player.Zoom = 0f;
            }
            // put the tablet down, turn to the laptop
            if (eng != null) { eng.Arms = NBEngineer.ArmPose.Desk; }
            Look(deskView, 1.6f);
            yield return Wait(1.0f);
            if (eng != null) eng.TabletOnDesk = true;
            player.Lean = 0.06f;   // leaning over the desk: his own chest stays out of the shot
            yield return Wait(0.3f);

            if (!skip)
            {
                yield return Wait(1.2f);   // silence: the lamp buzz, the fan
            }
            if (!skip)
            {
                // lean in and type
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Type;
                Look(deskView, 3f);
                yield return TypeLine("> boot unit-7 --core recursive_v0.1", true);
                night.PlayBeep();
                yield return Wait(1.0f);
                yield return TypeLine("> watch --until 06:00", true);
                tension.Build(9f, 0.9f);
                yield return Wait(2.5f);
            }
            if (!skip)
            {
                // the room goes dead quiet... and the terminal types by itself
                NBTension.DeadAir(4.5f);
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Desk;
                player.Lean = 0.03f;
                yield return Wait(1.6f);
                tension.Cut();
                string ty = NBLoc.T("c_thanks");
                for (int i = 1; i <= ty.Length && !skip; i++)
                {
                    Subtitle = ty.Substring(0, i) + "_";
                    if (ty[i - 1] != ' ') night.PlayClick();       // dry, deliberate clacks: nobody's hands on the keys
                    SkipCheck();
                    yield return Wait(Random.Range(0.16f, 0.3f));
                }
                Subtitle = ty;
                if (eng != null) eng.Tremble = 0.6f;
                yield return Wait(2.0f);
            }
            if (!skip)
            {
                // behind him the chair creaks once. he turns, slowly, hands lifting off the desk
                var st = NBStingers.Instance;
                if (st != null) NBStingers.At(st.doorCreak, robot.transform.position + Vector3.up * 0.5f, 0.35f, 6f, 1.7f);
                // the new hand is now resting on its knee, palm up (it was hanging when he looked away)
                StartCoroutine(HoldHandOnKnee(body, 40f));
                yield return Wait(0.9f);
                Subtitle = null;
                player.Lean = 0f;
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Guard;
                Look(body.head.position - Vector3.up * 0.2f, 0.7f);
                for (float t = 0; t < 2.6f && !skip; t += Time.deltaTime) { player.Roll = Mathf.Sin(t / 2.6f * Mathf.PI) * -2f; SkipCheck(); yield return null; }
                player.Roll = 0f;
                yield return Wait(0.6f);
                // his eyes drop to the hand on its knee
                Vector3 knee = body.kneeL != null ? body.kneeL.position + Vector3.up * 0.06f : body.head.position - Vector3.up * 0.6f;
                Look(knee, 1.0f);
                yield return Wait(1.4f);
                yield return Speak("p_turn", 0.6f);
                Look(body.head.position, 1.0f);
                yield return Wait(1.5f);
            }
            if (!skip)
            {
                // back to the laptop: it shows a camera feed. UNIT-7 EYE. the back of his own head, live.
                tension.Build(6f, 1f);
                Look(deskView, 1.3f);
                yield return Wait(1.0f);
                var feed = MakeEyeFeed(body);
                if (eng != null) eng.ShowHead = true;
                night.SetScreenFeed(feed.targetTexture);
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Desk;
                Subtitle = NBLoc.T("c_eyefeed");
                NBTension.DeadAir(6f);
                yield return Wait(1.2f);
                player.Zoom = 0.35f;
                for (int b = 0; b < 4 && !skip; b++) { night.PlayHeart(0.35f + b * 0.12f); yield return Wait(0.85f - b * 0.08f); }
                // hard cut to black
                tension.Cut();
                Card = " "; CardAlpha = 1f; Subtitle = null; player.Zoom = 0f;
                night.SetScreenFeed(null);
                if (eng != null) eng.ShowHead = false;
                Destroy(feed.targetTexture); Destroy(feed.gameObject);
                yield return Wait(0.6f, false);
                night.PlayHeart(0.8f);
                yield return Wait(1.6f, false);
            }
            if (redNote != null) Destroy(redNote, 0.1f);
            if (eng != null) eng.ShowHead = false;
            night.SetScreenFeed(null);
            tension.Release(1f);

            // stand up and take control
            if (eng != null) { eng.Tremble = 0f; eng.Arms = NBEngineer.ArmPose.Auto; eng.Grab = -1f; }
            player.Lean = 0f; player.Roll = 0f;
            Look(deskView, 2f);
            float sitFrom = eng != null ? eng.Sit : 0f, eyeFrom = player.EyeOffset;
            Vector3 seatNow = player.transform.position;
            for (float t = 0; t < 0.9f && !skip; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.9f);
                if (eng != null) eng.Sit = Mathf.Lerp(sitFrom, 0f, k);
                player.EyeOffset = Mathf.Lerp(eyeFrom, 0f, k);
                night.LampDim = Mathf.Lerp(0.75f, 1f, k);
                player.Teleport(Vector3.Lerp(seatNow, stand, k));
                yield return null;
            }
            if (eng != null) eng.Sit = 0f;
            player.EyeOffset = 0f;
            night.LampDim = 1f;
            player.Teleport(stand);
            player.SetCollision(true);
            if (CardAlpha > 0.5f) for (float t = 0; t < 1.5f; t += Time.deltaTime) { CardAlpha = 1f - t / 1.5f; yield return null; }
            Card = null; CardAlpha = 0f;
            body.head.localRotation = BaseHead;
            body.neck.localRotation = Quaternion.identity;
            if (NBStoryV1.Instance != null) NBStoryV1.Instance.OpenOffer(0);   // the hand stays on its knee, palm up: first offer
            End(true);
        }

        /// "DON'T GIVE IT THE ARM": one note in red marker on the wall behind UNIT-7, in his own hand.
        GameObject MakeRedNote(Vector3 robotHead, Vector3 viewer)
        {
            Vector3 dir = Vector3.ProjectOnPlane(robotHead - viewer, Vector3.up).normalized;
            dir = Quaternion.Euler(0, -16f, 0) * dir;   // a little to the side, so its head doesn't cover it
            Vector3 from = robotHead + Vector3.up * 0.32f + dir * 0.35f;
            if (!Physics.Raycast(from, dir, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return null;
            var root = new GameObject("RedNote");
            root.transform.position = hit.point + hit.normal * 0.014f;
            root.transform.rotation = Quaternion.LookRotation(-hit.normal, Vector3.up) * Quaternion.Euler(0, 0, 3f);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(root.transform, false); q.transform.localScale = new Vector3(0.17f, 0.17f, 1f);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(lit); m.SetColor("_BaseColor", new Color(0.95f, 0.9f, 0.45f)); m.SetFloat("_Smoothness", 0.1f);
            q.GetComponent<Renderer>().material = m;
            var tg = new GameObject("Ink"); tg.transform.SetParent(root.transform, false);
            tg.transform.localPosition = new Vector3(0f, 0f, -0.002f);
            var tm = tg.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = NBLoc.T("c_rednote"); tm.fontSize = 64; tm.characterSize = 0.0052f; tm.fontStyle = FontStyle.Bold;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = new Color(0.62f, 0.04f, 0.03f);
            tg.GetComponent<MeshRenderer>().material = tm.font.material;
            return root;
        }

        /// The new left hand lies on its knee, palm up, held there for `seconds`.
        IEnumerator HoldHandOnKnee(NBRobotBody body, float seconds)
        {
            if (body.shoulderL == null || body.elbowL == null) yield break;
            var s = Quaternion.Euler(-34f, 0f, 14f); var e = Quaternion.Euler(-62f, 0f, 0f);
            for (float t = 0; t < seconds && night.InCutscene; t += Time.deltaTime)
            {
                body.shoulderL.localRotation = s; body.elbowL.localRotation = e;
                yield return null;
            }
        }

        /// A camera in UNIT-7's eye, looking at the back of his head.
        Camera MakeEyeFeed(NBRobotBody body)
        {
            var go = new GameObject("UNIT7_EyeCam");
            Vector3 eye = body.eyeL != null ? (body.eyeL.position + body.eyeR.position) * 0.5f : body.head.position;
            go.transform.position = eye + (player.cam.transform.position - eye).normalized * 0.16f;   // just outside the head shell
            go.transform.LookAt(player.cam.transform.position - Vector3.up * 0.08f);
            var c = go.AddComponent<Camera>();
            c.fieldOfView = 48f; c.nearClipPlane = 0.05f; c.depth = -5;
            c.targetTexture = new RenderTexture(640, 400, 16);
            return c;
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        static AudioClip clickClip;
        void Click(Vector3 at, float vol = 0.7f, float pitch = 1.6f)
        {
            if (clickClip == null) clickClip = NBAudio.KeyClick();
            var go = new GameObject("Click"); go.transform.position = at;
            var a = go.AddComponent<AudioSource>(); a.clip = clickClip; a.pitch = pitch; a.volume = vol; a.spatialBlend = 0.6f; a.Play();
            Destroy(go, 1f);
        }

        /// He walks to the bench, picks up UNIT-7's left arm in both hands, carries it over and fits it to the shoulder:
        /// leans in, turns the hex key (ratchet clicks), plugs the wires in, talking to it quietly. Then back to the stool.
        IEnumerator FitArm(NBLooseArm arm, Transform robotArm, Vector3 seat, NBRobotBody body, bool sitAfter = true)
        {
            var eng = NBEngineer.Instance;
            Vector3 floorY = new Vector3(0, seat.y, 0);
            if (eng != null) { eng.Arms = NBEngineer.ArmPose.Desk; eng.TabletOnDesk = true; }
            Look(arm.Mid, 2.2f);
            yield return Wait(0.8f);

            // a dim hand light while walking over, so the walk isn't three seconds of black
            var walkFill = new GameObject("WalkFill").AddComponent<Light>();
            walkFill.type = LightType.Point; walkFill.color = new Color(1f, 0.93f, 0.85f); walkFill.intensity = 1.1f; walkFill.range = 3f; walkFill.shadows = LightShadows.None;
            walkFill.transform.SetParent(player.cam.transform, false); walkFill.transform.localPosition = new Vector3(0.1f, 0.05f, 0.35f);
            Destroy(walkFill.gameObject, 25f);
            // stand and walk to the bench
            Vector3 benchStand = new Vector3(arm.Mid.x, seat.y, arm.Mid.z + 0.62f);   // the bench is on the back wall, behind the stool
            float sit0 = eng != null ? eng.Sit : 0f, eye0 = player.EyeOffset;
            float nextStep = 0.9f;
            for (float t = 0; t < 3.6f; t += Time.deltaTime)
            {
                // stand up first (hands push off), then walk
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - 0.6f) / 3.0f));
                if (eng != null) eng.Sit = Mathf.Lerp(sit0, 0f, Mathf.SmoothStep(0, 1, t / 0.9f));
                player.EyeOffset = Mathf.Lerp(eye0, -0.08f, Mathf.SmoothStep(0, 1, t / 0.9f));
                if (t >= nextStep && k < 0.97f) { player.ScriptStep(); nextStep = t + 0.55f; }
                player.Teleport(Vector3.Lerp(seat, benchStand, k) + Vector3.up * Mathf.Abs(Mathf.Sin(Mathf.Max(0f, t - 0.6f) * 5.7f)) * 0.014f * (k > 0f && k < 1f ? 1f : 0f));
                Look(arm.Mid, 3f);
                yield return null;
            }
            player.Teleport(benchStand);
            yield return Speak("p_arm1", 0.2f);

            // hands onto the arm, then lift it (heavy: slow start)
            if (eng != null) { eng.Arms = NBEngineer.ArmPose.Carry; eng.CarryGrip = 0f; }
            for (float t = 0; t < 0.7f; t += Time.deltaTime)
            {
                if (eng != null) { eng.CarryL = arm.Fore + Vector3.up * 0.03f; eng.CarryR = arm.Upper + Vector3.up * 0.03f; eng.CarryGrip = t / 0.7f; }
                yield return null;
            }
            Vector3 p0 = arm.Shoulder.position; Quaternion r0 = arm.Shoulder.rotation;
            // a soft warm fill that travels with the arm so its servos and fingers read in the dark
            if (walkFill != null) Destroy(walkFill.gameObject);
            var armFill = new GameObject("CarryFill").AddComponent<Light>();
            armFill.type = LightType.Point; armFill.color = new Color(1f, 0.93f, 0.85f); armFill.intensity = 0.5f; armFill.range = 0.9f; armFill.shadows = LightShadows.None;
            armFill.transform.SetParent(player.cam.transform, false); armFill.transform.localPosition = new Vector3(0.05f, 0.12f, 0.1f);
            Transform cam = player.cam.transform;
            System.Func<Vector3> carryPt = () => cam.position + Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized * 0.42f - Vector3.up * 0.34f
                                                 - Vector3.Cross(Vector3.up, cam.forward).normalized * 0.18f;
            System.Func<Quaternion> carryRot = () => Quaternion.FromToRotation(arm.Along, Vector3.Cross(Vector3.up, cam.forward).normalized) * arm.Shoulder.rotation;
            float eyeLift = player.EyeOffset;
            for (float t = 0; t < 1.1f; t += Time.deltaTime)
            {
                // it's heavy: he dips into the knees as it comes off the bench, then rises with it
                player.EyeOffset = eyeLift - 0.07f * Mathf.Sin(Mathf.Clamp01(t / 0.9f) * Mathf.PI);
                float k = Mathf.SmoothStep(0, 1, t / 1.1f); k *= k;
                arm.Shoulder.position = Vector3.Lerp(p0, carryPt(), k);
                arm.Shoulder.rotation = Quaternion.Slerp(r0, carryRot(), k);
                if (eng != null) { eng.CarryL = arm.Fore; eng.CarryR = arm.Upper; }
                yield return null;
            }

            // carry it to the chair
            Vector3 sh = robotArm.position;
            Vector3 toPlayer = Vector3.ProjectOnPlane(seat - sh, Vector3.up).normalized;
            Vector3 robotLeft = Vector3.Cross(Vector3.up, toPlayer).normalized;   // its left as it faces us... either side works for the stand point
            Vector3 stand = new Vector3(sh.x, seat.y, sh.z) + toPlayer * 0.9f - robotLeft * 0.2f;
            Vector3 walk0 = player.transform.position;
            for (float t = 0; t < 3.0f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 3.0f);
                player.Teleport(Vector3.Lerp(walk0, stand, k) + Vector3.up * Mathf.Abs(Mathf.Sin(t * 5.2f)) * 0.014f);
                Look(Vector3.Lerp(arm.Mid, sh, Mathf.Clamp01(t / 1.5f)), 2.6f);
                arm.Shoulder.position = Vector3.Lerp(arm.Shoulder.position, carryPt(), 1f - Mathf.Exp(-12f * Time.deltaTime));
                arm.Shoulder.rotation = Quaternion.Slerp(arm.Shoulder.rotation, carryRot(), 1f - Mathf.Exp(-10f * Time.deltaTime));
                if (eng != null) { eng.CarryL = arm.Fore; eng.CarryR = arm.Upper; }
                yield return null;
            }
            player.Teleport(stand);
            yield return Speak("p_arm2", 0.1f);

            // lift it to the shoulder and line it up; lean in
            p0 = arm.Shoulder.position; r0 = arm.Shoulder.rotation;
            Vector3 approach = sh + toPlayer * 0.06f - Vector3.up * 0.02f;
            for (float t = 0; t < 1.8f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 1.8f);
                Vector3 pos = k < 0.75f ? Vector3.Lerp(p0, approach, k / 0.75f) : Vector3.Lerp(approach, sh, (k - 0.75f) / 0.25f);
                arm.Shoulder.position = pos;
                arm.Shoulder.rotation = Quaternion.Slerp(r0, robotArm.rotation, Mathf.SmoothStep(0, 1, k));
                player.Zoom = Mathf.Lerp(0f, 0.15f, k);
                Look(sh - Vector3.up * 0.14f, 3f);
                if (eng != null) { eng.CarryL = arm.Fore; eng.CarryR = arm.Upper; }
                yield return null;
            }
            arm.Shoulder.SetPositionAndRotation(sh, robotArm.rotation);
            Click(sh, 0.9f, 0.7f); robot.PlayServo(0.25f);
            // it's on: swap the loose copy for the robot's own arm
            arm.Hide(); robotArm.localScale = Vector3.one; NBLooseArm.ShowRobotArm();
            yield return Wait(0.4f);

            // hex key: left hand steadies the upper arm, right hand turns in small arcs, ratchet clicks
            Vector3 bolt = sh + toPlayer * 0.035f + Vector3.up * 0.012f;
            Vector3 steady = sh - Vector3.up * 0.1f + toPlayer * 0.03f;
            Vector3 ax1 = robotLeft, ax2 = Vector3.up;
            // a real ratchet rhythm: a short hard push (the shoulder goes into it), then a looser return that clicks
            float lean0 = player.Lean;
            int stroke = 0; float st = 0f, cycle = 0.46f; int clicksDone = 0;
            for (float t = 0; t < 3.0f && !skip; t += Time.deltaTime)
            {
                st += Time.deltaTime;
                if (st >= cycle) { st -= cycle; stroke++; clicksDone = 0; cycle = Random.Range(0.4f, 0.55f); }
                float push = 0.17f;
                float ang;   // arc angle of the key, 0..1
                if (st < push) { float u = st / push; ang = 1f - (1f - u) * (1f - u); }          // fast, decelerating push
                else { float u = (st - push) / (cycle - push); ang = 1f - u * u * (3f - 2f * u); } // eased return
                float effort = st < push ? Mathf.Sin(st / push * Mathf.PI) : 0f;
                if (eng != null)
                {
                    eng.CarryGrip = 0.85f + effort * 0.1f;
                    eng.CarryL = steady - toPlayer * effort * 0.006f;   // the steadying hand braces
                    float a = Mathf.Lerp(-0.6f, 0.6f, ang);
                    eng.CarryR = bolt + toPlayer * 0.06f + (ax1 * Mathf.Sin(a) - ax2 * (1f - Mathf.Cos(a))) * 0.05f;
                }
                player.Lean = lean0 + effort * 0.025f;
                // ratchet clicks spread over the return
                if (st >= push && clicksDone < 3 && st - push >= clicksDone * (cycle - push) / 3.2f)
                { Click(bolt, 0.45f + Random.Range(-0.05f, 0.05f), 1.85f + Random.Range(-0.12f, 0.12f)); clicksDone++; }
                Look(bolt - Vector3.up * 0.12f, 4f);
                SkipCheck();
                yield return null;
            }
            player.Lean = lean0;
            // the wire connector: push it into the socket at its chest
            Vector3 socket = body.torso != null ? body.torso.position + Vector3.up * 0.12f + toPlayer * 0.08f : sh - Vector3.up * 0.15f;
            for (float t = 0; t < 1.0f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                if (eng != null) { eng.CarryR = Vector3.Lerp(bolt + toPlayer * 0.06f, socket + toPlayer * 0.04f * (1f - k), k); eng.CarryL = steady; }
                Look(Vector3.Lerp(bolt, socket, k), 3f);
                yield return null;
            }
            Click(socket, 0.8f, 1.1f);
            robot.PlayGlitch(0.12f);
            yield return Wait(0.3f);
            yield return Speak("p_arm3", 0.3f);

            // step back and look at it
            if (eng != null) { eng.Arms = NBEngineer.ArmPose.Rest; eng.CarryGrip = 1f; }
            Destroy(armFill.gameObject);
            Vector3 back = stand + toPlayer * 0.45f;
            for (float t = 0; t < 1.0f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t);
                player.Teleport(Vector3.Lerp(stand, back, k));
                player.Zoom = Mathf.Lerp(0.15f, 0f, k);
                Look(body.head.position - Vector3.up * 0.25f, 2.5f);
                yield return null;
            }
            yield return Speak("p_arm4", 0.2f);
            yield return Wait(1.6f);   // nothing. it doesn't move.
            if (!sitAfter) yield break;

            // back to the stool
            Vector3 b0 = player.transform.position;
            for (float t = 0; t < 2.2f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 2.2f);
                player.Teleport(Vector3.Lerp(b0, seat, k) + Vector3.up * Mathf.Abs(Mathf.Sin(t * 5.5f)) * 0.012f * (1f - k));
                if (eng != null) eng.Sit = Mathf.Clamp01((t - 1.5f) / 0.7f);
                player.EyeOffset = Mathf.Lerp(-0.08f, -0.36f, Mathf.Clamp01((t - 1.5f) / 0.7f));
                Look(night.laptop.position, 2f);
                yield return null;
            }
        }

        static float YawTo(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        void SkipCheck() { if (NBInput.Pressed(NBKey.Space) || NBInput.Pressed(NBKey.Enter)) skip = true; }

        /// The engineer speaks: his voice, and the line as the subtitle.
        IEnumerator Speak(string key, float after = 0.15f)
        {
            float len = NBThoughts.Instance != null ? NBThoughts.Instance.SayNow(key) : 2f;
            Subtitle = NBLoc.T(key);
            yield return Wait(Mathf.Max(0.8f, len) + after);
            Subtitle = null;
        }

        /// A terminal line appears on the laptop as subtitles; typed ones come with key clicks and a lean in.
        IEnumerator TypeLine(string text, bool typed)
        {
            player.Lean = typed ? 0.09f : player.Lean;
            for (int i = 1; i <= text.Length && !skip; i++)
            {
                Subtitle = text.Substring(0, i) + "_";
                if (typed && text[i - 1] != ' ' && night.clickClip != null) night.PlayClickSoft();
                SkipCheck();
                yield return Wait(typed ? Random.Range(0.045f, 0.11f) : 0.06f);
            }
            Subtitle = text;
            yield return Wait(0.4f);
        }

        // ---------------- AWAKENING ----------------
        public IEnumerator Awakening()
        {
            Begin();
            night.ForceCloseTerminal();
            var body = robot.Body;
            robot.SnapTo(0);

            night.CineLamp = 0f;
            night.PlayPowerDown();
            yield return Wait(1.6f, false);

            Look(body.head, 2.5f, 0.1f);
            yield return Wait(1.1f, false);
            night.CineLamp = 1f;
            night.PlayBuzz();
            yield return robot.TurnHeadTo(player.cam.transform.position, 1.6f);
            yield return Wait(0.6f, false);

            robot.PlayServo(1f);
            night.Spike(0.6f);
            Subtitle = "UNIT-7:  " + NBLoc.T("v_awake1");
            night.Say("v_awake1");
            NBRobotSkin.TryPlay(robot, "StandUp_Jerky", 2.8f);
            yield return robot.AnimatePose(NBPose.Stand, 2.8f, true);
            yield return robot.TurnHeadTo(player.cam.transform.position, 0.3f);
            yield return Wait(0.8f, false);

            robot.PlayGlitch(0.8f);
            yield return HeadTo(Quaternion.Euler(-10, 0, 42), 0.15f, false);
            Subtitle = "UNIT-7:  " + NBLoc.T("v_awake2");
            night.Say("v_awake2");
            yield return Wait(1.8f, false);

            night.CineLamp = 0f;
            night.PlayBuzz();
            Subtitle = null;
            yield return Wait(0.8f, false);
            robot.SnapTo(1);
            night.CineLamp = -1f;
            End(true);
        }

        // ---------------- ENDINGS ----------------
        public IEnumerator Ending(NBNightManager.EndingKind kind)
        {
            Begin();
            var body = robot.Body;
            switch (kind)
            {
                case NBNightManager.EndingKind.JustAMachine:
                    robot.SnapTo(0);
                    Look(body.head, 2f, 0.1f);
                    Subtitle = "> shutdown unit-7 --force";
                    yield return Wait(2f, false);
                    night.PlayPowerDown();
                    yield return HeadTo(Quaternion.Euler(52, 0, 14), 2.2f, true);
                    Subtitle = null;
                    yield return Wait(1.5f, false);
                    break;

                case NBNightManager.EndingKind.AccessDenied:
                    Subtitle = "> shutdown unit-7 --force";
                    Look(night.laptopScreen != null ? night.laptopScreen : night.laptop, 3f);
                    yield return Wait(1.8f, false);
                    night.PlayBeep();
                    Subtitle = NBLoc.T("c_denied");
                    yield return Wait(1.4f, false);
                    night.CineLamp = 0f;
                    night.PlayPowerDown();
                    robot.SnapTo(robot.posePoints.Length - 1);
                    yield return Wait(1.2f, false);
                    Subtitle = null;
                    robot.PlayServo(1f);
                    Look(body.head, 4f, 0.1f);
                    yield return robot.TurnHeadTo(player.cam.transform.position, 0.4f);
                    yield return Wait(1.6f, false);
                    break;

                case NBNightManager.EndingKind.Friends:
                    robot.SnapTo(0);
                    body.ApplyPose(NBPose.Sit, 1f);
                    Look(body.head, 1.6f, 0.1f);
                    Subtitle = NBLoc.T("c_6am");
                    yield return Wait(1.8f, false);
                    yield return robot.TurnHeadTo(player.cam.transform.position, 1.8f);
                    yield return HeadTo(Quaternion.Euler(4, 0, 24), 1.4f, false);
                    Subtitle = null;
                    yield return Wait(1.8f, false);
                    break;

                case NBNightManager.EndingKind.Awake:
                    var chair = robot.posePoints[0].transform;
                    robot.gameObject.SetActive(false);
                    Subtitle = NBLoc.T("c_6am");
                    Look(chair.position + Vector3.up * 0.8f, 1.5f);
                    yield return Wait(3.2f, false);
                    Subtitle = NBLoc.T("c_empty");
                    yield return Wait(2.2f, false);
                    break;
            }
            Subtitle = null;
            Letterbox = false;
            night.InCutscene = false; // ending text fades in now (player stays locked)
        }
    }
}
