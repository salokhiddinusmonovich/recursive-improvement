using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Extra creepy events that get more frequent as UNIT-7 gets smarter:
    /// owl head turn, mimicking you, finger tapping behind you, whispers from the laptop,
    /// moving during a light blink, a camera feed of you on the laptop, and a fake-out when you spin around.
    public class NBScares : MonoBehaviour
    {
        NBNightManager night;
        NBRobot robot;
        NBPlayer player;
        AudioClip taps, whisper, sting;
        float nextEvent = 40f;
        bool busy;
        float lastYaw, turnAccum, turnWindow;
        float peekCooldown = 60f;
        Camera feedCam;
        RenderTexture feedRT;
        /// When the scare director runs, it picks the moments; this only plays what it asks for.
        public bool Paced { get; set; }
        public bool Busy => busy;

        void Start()
        {
            night = NBNightManager.Instance;
            taps = NBAudio.FingerTaps();
            whisper = NBAudio.Whisper();
            sting = NBAudio.Sting();
        }

        void Update()
        {
            if (night == null || NBStorySimple.On) return;
            robot = night.robot; player = night.player;
            if (robot == null || player == null || !night.Running || robot.Attacking || robot.Scripted) return;

            TrackQuickTurn();
            if (busy || Paced) return;

            float a = night.Awareness;
            nextEvent -= Time.deltaTime * (0.5f + a);
            if (nextEvent > 0f) return;
            nextEvent = Random.Range(22f, 40f);

            bool seen = robot.IsSeenByPlayer();
            // pick an event that fits the moment
            var options = new System.Collections.Generic.List<System.Func<IEnumerator>>();
            if (!seen) options.Add(Drumming);
            if (seen && a > 0.3f) options.Add(OwlTurn);
            if (seen && a > 0.4f) options.Add(Mimic);
            if (a > 0.45f) options.Add(Whisper);
            if (seen && a > 0.5f && !robot.AtLastPoint) options.Add(BlinkMove);
            if (a > 0.55f && night.ScreenRenderer != null && !night.TerminalOpen) options.Add(CameraFeed);
            if (options.Count == 0) { nextEvent = 6f; return; }
            StartCoroutine(Run(options[Random.Range(0, options.Count)]()));
        }

        /// Plays one named event now (for the director). Returns false if it can't run.
        public bool Play(string id)
        {
            if (busy || night == null || robot == null || player == null || !night.Running || robot.Attacking || robot.Scripted) return false;
            bool seen = robot.IsSeenByPlayer();
            IEnumerator e = null;
            switch (id)
            {
                case "drum": e = Drumming(); break;
                case "owl": if (seen) e = OwlTurn(); break;
                case "mimic": if (seen) e = Mimic(); break;
                case "whisper": e = Whisper(); break;
                case "blinkmove": if (!robot.AtLastPoint) e = BlinkMove(); break;
                case "camfeed": if (night.ScreenRenderer != null && !night.TerminalOpen) e = CameraFeed(); break;
            }
            if (e == null) return false;
            StartCoroutine(Run(e));
            return true;
        }

        IEnumerator Run(IEnumerator e)
        {
            busy = true;
            yield return e;
            busy = false;
        }

        // 1. The head keeps turning... past where a neck should stop.
        IEnumerator OwlTurn()
        {
            var neck = robot.Body.neck;
            float startYaw = Mathf.DeltaAngle(0, neck.localEulerAngles.y);
            float dir = Random.value < 0.5f ? -1f : 1f;
            robot.NeckOverride = true;
            robot.Voice.pitch = 0.6f;
            robot.PlayServo(0.5f);
            float t = 0f;
            while (t < 4.5f && robot.IsSeenByPlayer() && night.Running)
            {
                t += Time.deltaTime;
                float yaw = startYaw + dir * Mathf.SmoothStep(0, 1, t / 4.5f) * 200f;
                robot.NeckOverrideRotation = Quaternion.Euler(0, yaw, Mathf.Sin(t * 3f) * 4f);
                yield return null;
            }
            robot.Voice.pitch = 1f;
            yield return new WaitForSeconds(0.5f);
            // snap back, hard
            robot.NeckOverride = false;
            NBRobotSkin.TryPlay(robot, "Head_Snap180", 0.7f, true);
            robot.PlayServo(1f);
            night.Spike(0.55f);
            yield return new WaitForSeconds(0.7f);
        }

        // 2. It copies your head movement, like a mirror.
        IEnumerator Mimic()
        {
            robot.NeckOverride = true;
            float t = 0f;
            while (t < 7f && night.Running)
            {
                t += Time.deltaTime;
                var e = player.cam.transform.localEulerAngles;
                float pitch = Mathf.DeltaAngle(0, e.x);
                float yaw = Mathf.DeltaAngle(0, player.transform.eulerAngles.y - robot.transform.eulerAngles.y - 180f);
                robot.NeckOverrideRotation = Quaternion.Euler(Mathf.Clamp(pitch, -35, 35), Mathf.Clamp(-yaw, -80, 80), 0);
                yield return null;
            }
            robot.NeckOverride = false;
        }

        // 3. Metal fingers tapping, somewhere behind you.
        IEnumerator Drumming()
        {
            robot.Voice.PlayOneShot(taps, 0.9f);
            yield return new WaitForSeconds(2.6f);
        }

        // 4. A whisper from the laptop speakers, and it knows your name.
        IEnumerator Whisper()
        {
            Vector3 pos = night.laptop != null ? night.laptop.position : robot.transform.position;
            AudioSource.PlayClipAtPoint(whisper, pos, 0.8f);
            yield return new WaitForSeconds(1.2f);
            string name = System.Environment.UserName;
            if (string.IsNullOrEmpty(name) || name.Length > 20) name = "FRIEND";
            night.Say("v_name_novoice", NBLoc.T("v_name", name.ToUpperInvariant()));
            yield return new WaitForSeconds(2f);
        }

        // 5. The lights blink, and it's somewhere else.
        IEnumerator BlinkMove()
        {
            night.ForceBlackout(0.4f);
            yield return new WaitForSeconds(0.12f);
            robot.ForceAdvance();
            yield return new WaitForSeconds(1.5f);
        }

        // 6. The laptop shows a camera feed: you, from behind... from where it stands.
        IEnumerator CameraFeed()
        {
            if (feedRT == null) feedRT = new RenderTexture(640, 400, 16);
            if (feedCam == null)
            {
                feedCam = new GameObject("UNIT7_EyeCam").AddComponent<Camera>();
                feedCam.targetTexture = feedRT;
                feedCam.fieldOfView = 75f;
                feedCam.depth = -10;
            }
            feedCam.enabled = true;
            var mat = night.ScreenRenderer.material;
            Texture oldBase = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            Texture oldEm = mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", feedRT);
            if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", feedRT);
            night.Say("v_cam");
            float t = 0f;
            while (t < 5f && night.Running)
            {
                t += Time.deltaTime;
                var eye = robot.Body.head.position + Vector3.up * 0.15f;
                feedCam.transform.position = eye + Random.insideUnitSphere * 0.003f;
                feedCam.transform.LookAt(player.cam.transform.position);
                yield return null;
            }
            feedCam.enabled = false;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", oldBase);
            if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", oldEm);
        }

        // 7. Spin around fast enough and sometimes it's RIGHT there, for a split second.
        void TrackQuickTurn()
        {
            peekCooldown -= Time.deltaTime;
            float yaw = player.transform.eulerAngles.y;
            float d = Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
            lastYaw = yaw;
            turnWindow += Time.deltaTime;
            turnAccum += d;
            if (turnWindow > 0.6f) { turnWindow = 0f; turnAccum = 0f; }
            if (turnAccum > 120f && !busy && peekCooldown <= 0f && night.Awareness > 0.55f && Random.value < 0.5f && !night.TerminalOpen)
            {
                turnAccum = 0f;
                peekCooldown = Random.Range(70f, 120f);
                StartCoroutine(Run(Peek()));
            }
        }

        IEnumerator Peek()
        {
            // wait until the turn finishes
            yield return new WaitForSeconds(0.15f);
            Vector3 fwd = player.cam.transform.forward; fwd.y = 0; fwd.Normalize();
            Vector3 feet = player.transform.position + fwd * 0.95f;
            feet.y = player.transform.position.y;
            if (Physics.Raycast(player.cam.transform.position, fwd, 1.1f, ~(1 << 2), QueryTriggerInteraction.Ignore)) yield break; // a wall is in the way
            robot.BeginPeek(feet, Quaternion.LookRotation(-fwd, Vector3.up), NBPose.Reach);
            if (NBScreamer.CanSting()) { NBScreamer.MarkSting(); AudioSource.PlayClipAtPoint(sting, player.cam.transform.position + fwd * 0.5f, 0.7f * NBScreamer.StingVolume); }
            player.Shake(0.8f);
            night.Spike(0.8f);
            yield return new WaitForSeconds(0.35f);
            night.ForceBlackout(0.18f);
            yield return new WaitForSeconds(0.06f);
            robot.EndPeek();
            yield return new WaitForSeconds(1f);
        }

        void OnDestroy()
        {
            if (feedRT != null) feedRT.Release();
        }
    }
}
