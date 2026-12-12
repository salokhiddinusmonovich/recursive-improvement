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
            robot.SnapTo(0);
            body.neck.localRotation = Quaternion.identity;
            body.head.localRotation = Quaternion.Euler(48, 0, 10); // slumped, powered off

            // story first: where, who, what
            foreach (var key in new[] { "c_pro1", "c_pro2", "c_pro3", "c_pro4" })
            {
                if (skip) break;
                yield return ShowCard(key, key == "c_pro2" ? 4.6f : 3.6f);
            }
            Card = null;

            Subtitle = NBLoc.T("c_night");
            Look(night.laptopScreen != null ? night.laptopScreen : night.laptop, 3f);
            yield return Wait(2.6f);

            if (!skip)
            {
                night.PlayBeep();
                Subtitle = "> boot unit-7 --core recursive_v0.1";
                yield return Wait(1.8f);
                Subtitle = null;
                Look(body.head, 1.4f, 0.12f);
                yield return Wait(2.2f);
            }
            if (!skip)
            {
                robot.PlayServo(0.8f);
                yield return HeadTo(BaseHead, 2.4f, true);
                yield return Wait(0.5f);
            }
            if (!skip)
            {
                robot.PlayGlitch(0.4f);
                yield return robot.TurnHeadTo(player.cam.transform.position, 0.35f);
                Subtitle = NBLoc.T("c_looking");
                yield return Wait(1.8f);
                Look(night.laptopScreen != null ? night.laptopScreen : night.laptop, 2.2f);
                Subtitle = null;
                yield return Wait(1.3f);
            }
            body.head.localRotation = BaseHead;
            body.neck.localRotation = Quaternion.identity;
            End(true);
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
