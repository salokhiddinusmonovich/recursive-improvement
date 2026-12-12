using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// In-engine cutscenes: the intro, the moment UNIT-7 wakes up, and a short scene before each ending.
    /// Everything is driven from code (camera focus + robot joint animation), no Timeline assets needed.
    public class NBCinematics : MonoBehaviour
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
            Vector3 tabletView = seat + toRobot * 1.0f + Vector3.up * 0.62f;   // eyes ~30 degrees down: the tablet low in frame, UNIT-7 above it
            player.Teleport(seat, YawTo(seat, robotFace), 28f);
            player.EyeOffset = -0.36f;
            night.LampDim = 0.75f;
            if (eng != null) { eng.Sit = 1f; eng.Arms = NBEngineer.ArmPose.Tablet; eng.TabletOnDesk = false; }
            player.Lean = 0.02f;

            // fade in from black: looking down at the tablet
            Card = " ";
            Subtitle = NBLoc.T("c_night");
            Look(tabletView, 3f);
            for (float t = 0; t < 1.8f && !skip; t += Time.deltaTime) { CardAlpha = 1f - t / 1.8f; SkipCheck(); yield return null; }
            Card = null; CardAlpha = 0f;
            yield return Wait(0.5f);
            if (!skip)
            {
                if (eng != null) eng.Tapping = true;
                yield return Speak("p_tab1", 0.4f);
                if (eng != null) eng.Tapping = false;
                // glance up at it: slumped in its chair, right there in the lamp light
                Look(robotFace, 1.6f);
                yield return Wait(1.0f);
                Look(tabletView, 2.2f);
                if (eng != null) eng.Tapping = true;
                yield return Speak("p_tab2", 0.3f);
                if (eng != null) eng.Tapping = false;
                robot.PlayServo(0.35f);
                Look(robotFace, 1.4f);
                yield return Wait(0.8f);
                yield return Speak("p_tab3", 0.5f);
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
                yield return Wait(0.8f);
            }
            if (!skip)
            {
                // glance over at it: still slumped in its chair
                player.Lean = 0f;
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Desk;
                Look(body.head.position, 2.2f);
                yield return Wait(1.3f);
                yield return Wait(1.0f);
                Look(deskView, 2.6f); player.Lean = 0.06f;
                yield return Wait(0.9f);
            }
            if (!skip)
            {
                // type again... and the screen answers by itself
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Type;
                yield return TypeLine("> watch --until 06:00", true);
                yield return Wait(0.5f);
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Desk;
                robot.PlayGlitch(0.35f);
                yield return TypeLine(NBLoc.T("c_hello"), false);
                night.PlayBeep();
                yield return Wait(0.4f);
                if (eng != null) eng.Tremble = 0.5f;
                yield return Wait(1.4f);
            }
            if (!skip)
            {
                // a servo whines behind him; slow turn, hands lifting off the desk
                robot.PlayServo(0.8f);
                player.Lean = 0f;
                StartCoroutine(HeadTo(BaseHead, 2.0f, true));
                yield return Wait(0.5f);
                if (eng != null) eng.Arms = NBEngineer.ArmPose.Guard;
                Look(body.head.position, 1.3f);
                for (float t = 0; t < 2.0f && !skip; t += Time.deltaTime) { player.Roll = Mathf.Sin(t / 2f * Mathf.PI) * -2.5f; SkipCheck(); yield return null; }
                player.Roll = 0f;
                robot.PlayGlitch(0.5f);
                yield return robot.TurnHeadTo(player.cam.transform.position, 0.3f);
                night.Spike(0.6f);
                if (eng != null) eng.Flinch(0.9f);
                Subtitle = NBLoc.T("c_looking");
                yield return Wait(1.6f);
                // ...and it drops its head again, as if nothing happened
                yield return HeadTo(Quaternion.Euler(48, 0, 10), 0.25f, false);
                Subtitle = null;
                yield return Wait(0.7f);
            }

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
            Card = null; CardAlpha = 0f;
            body.head.localRotation = BaseHead;
            body.neck.localRotation = Quaternion.identity;
            End(true);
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
