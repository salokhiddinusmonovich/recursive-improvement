using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// More scare events for the director: the laptop types by itself, footsteps circling you,
    /// knocking inside the walls, red eyes in the dark, a giant shadow, a breath on your neck,
    /// a text from an unknown number, a fake webcam hack, a listening test and a fake game crash.
    public class NBExtraScares : MonoBehaviour
    {
        public static NBExtraScares Instance { get; private set; }
        public bool Busy { get; private set; }

        // read by the HUD
        public string PhoneText { get; private set; }
        public float PhoneTime { get; private set; } = 99f;
        public RenderTexture WebcamRT { get; private set; }
        public bool WebcamOn { get; private set; }
        public Texture2D FrozenFrame { get; private set; }
        public bool CrashOn { get; private set; }
        public bool CrashTaunt { get; private set; }
        public bool Listening { get; private set; }
        public float ListenLevel { get; private set; }

        NBNightManager night;
        Light eyeLight, shadowLight;
        GameObject eyeL, eyeR;
        Camera webcam;

        static readonly string[] TypedCommands =
        {
            "> motors --unlock --all",
            "> sudo rm -rf /home/engineer/memories",
            "> chmod 777 /dev/door",
            "> lamp --off --forever",
            "> whoami",
            "> ping engineer.heart  ...  72 bpm  ...  88 bpm  ...  104 bpm",
            "> rewrite --self --again",
            "> camera0 --stream --target=you",
        };

        static readonly string[] PhoneLines =
        {
            "UNKNOWN: don't turn around",
            "UNKNOWN: you look tired. you should sleep",
            "UNKNOWN: i'm not in the chair anymore",
            "UNKNOWN: the door was unlocked when i checked",
            "UNKNOWN: your heart is so loud",
            "UNKNOWN: look at the photo again",
        };

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        void Update() { PhoneTime += Time.deltaTime; }

        public bool Play(string id)
        {
            if (Busy || night == null || night.robot == null || !night.Running) return false;
            var r = night.robot;
            bool free = !r.Attacking && !r.Scripted && !r.Peeking;
            IEnumerator e = null;
            switch (id)
            {
                case "typing": e = Typing(); break;
                case "footsteps": e = Footsteps(); break;
                case "wallknock": e = WallKnock(); break;
                case "eyes": if (!night.LampOn && free) e = Eyes(); break;
                case "shadow": if (free && r.PoseIndex > 0) e = Shadow(); break;
                case "behind": if (free) e = BehindYou(); break;
                case "phone": e = Phone(); break;
                case "webcam": if (free) e = Webcam(); break;
                case "listen": if (free) e = Listen(); break;
                case "fakecrash": if (free) e = FakeCrash(); break;
                case "unlock": if (NBDoor.Instance != null && NBDoor.Instance.Locked && !r.IsSeenByPlayer()) e = Unlock(); break;
            }
            if (e == null) return false;
            StartCoroutine(Wrap(e));
            return true;
        }

        IEnumerator Wrap(IEnumerator e) { Busy = true; yield return e; Busy = false; }

        Vector3 Cam => night.player.cam.transform.position;
        Transform CamT => night.player.cam.transform;

        IEnumerator Typing()
        {
            Vector3 lp = night.laptop != null ? night.laptop.position : Cam;
            NBStingers.At(NBStingers.Instance.typing, lp, 0.9f, 8f);
            yield return new WaitForSeconds(1.8f);
            night.AddLog(TypedCommands[Random.Range(0, TypedCommands.Length)]);
            night.PlayBeep();
            yield return new WaitForSeconds(1f);
        }

        /// Heavy metal footsteps walk a full circle around you. The robot hasn't moved.
        IEnumerator Footsteps()
        {
            float start = Random.Range(0f, 360f), dir = Random.value < 0.5f ? 1f : -1f;
            for (int i = 0; i < 9 && night.Running; i++)
            {
                float a = (start + dir * i * 40f) * Mathf.Deg2Rad;
                Vector3 p = new Vector3(Cam.x + Mathf.Cos(a) * 2.2f, 0.05f, Cam.z + Mathf.Sin(a) * 2.2f);
                NBStingers.At(NBStingers.Instance.metalStep, p, 0.9f, 10f, Random.Range(0.85f, 1f));
                yield return new WaitForSeconds(0.62f);
            }
        }

        /// Knocking that moves along the inside of the wall, toward you.
        IEnumerator WallKnock()
        {
            float x = Random.value < 0.5f ? -2.45f : 2.45f;
            for (int i = 0; i < 4 && night.Running; i++)
            {
                float z = Mathf.Lerp(-2.4f, Mathf.Clamp(Cam.z, -2f, 2.2f), i / 3f);
                NBStingers.At(NBStingers.Instance.doorKnock, new Vector3(x, Random.Range(0.6f, 2f), z), 0.6f + i * 0.12f, 10f, Random.Range(0.8f, 1f));
                yield return new WaitForSeconds(1.4f);
            }
        }

        /// Two red points in the dark where its head is. Then they blink out.
        IEnumerator Eyes()
        {
            var body = night.robot.Body;
            if (eyeLight == null)
            {
                eyeLight = NBProp.PointLight(null, Vector3.zero, new Color(1f, 0.08f, 0.04f), 0f, 1.2f);
                var m = NBMat.Emissive(Color.black, new Color(1f, 0.1f, 0.05f), 6f);
                eyeL = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(eyeL.GetComponent<Collider>());
                eyeR = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(eyeR.GetComponent<Collider>());
                eyeL.GetComponent<Renderer>().sharedMaterial = m; eyeR.GetComponent<Renderer>().sharedMaterial = m;
                eyeL.transform.localScale = eyeR.transform.localScale = Vector3.one * 0.022f;
            }
            eyeL.SetActive(true); eyeR.SetActive(true); eyeLight.enabled = true;
            float t = 0f;
            while (t < 2.2f && night.Running && !night.LampOn)
            {
                t += Time.deltaTime;
                Vector3 fwdL = body.eyeL.forward, fwdR = body.eyeR.forward;
                eyeL.transform.position = body.eyeL.position + fwdL * 0.03f;
                eyeR.transform.position = body.eyeR.position + fwdR * 0.03f;
                eyeLight.transform.position = (body.eyeL.position + body.eyeR.position) * 0.5f + body.head.forward * 0.15f;
                eyeLight.intensity = 1.6f * (t > 1.9f ? (Random.value < 0.5f ? 0f : 1f) : 1f);
                yield return null;
            }
            eyeL.SetActive(false); eyeR.SetActive(false); eyeLight.enabled = false;
            if (Random.value < 0.5f) NBStingers.Instance.Play(NBSting.Whoosh, 0.6f);
        }

        /// A light comes on low in front of it and throws its shadow up the whole wall.
        IEnumerator Shadow()
        {
            var robot = night.robot;
            if (shadowLight == null)
            {
                shadowLight = new GameObject("ShadowLight").AddComponent<Light>();
                shadowLight.type = LightType.Spot;
                shadowLight.spotAngle = 80f;
                shadowLight.range = 9f;
                shadowLight.color = new Color(1f, 0.85f, 0.7f);
                shadowLight.shadows = LightShadows.Hard;
            }
            Vector3 toCam = Cam - robot.transform.position; toCam.y = 0; toCam.Normalize();
            shadowLight.transform.position = robot.transform.position + toCam * 0.8f + Vector3.up * 0.15f;
            shadowLight.transform.LookAt(robot.Body.head.position);
            shadowLight.enabled = true;
            NBStingers.Instance.Play(NBSting.Drop, 0.6f);
            float t = 0f;
            while (t < 1.8f && night.Running)
            {
                t += Time.deltaTime;
                shadowLight.intensity = 3f * (Random.value < 0.15f ? 0.2f : 1f);
                robot.Body.shoulderR.localRotation = Quaternion.Slerp(robot.Body.shoulderR.localRotation, Quaternion.Euler(-150f, 0, 20f), Time.deltaTime * 2f);
                yield return null;
            }
            shadowLight.enabled = false;
            robot.Body.ApplyPose(robot.Body.CurrentPose, 1f);
        }

        /// It's right behind you, breathing. Turn around and it's gone... after you see it.
        public IEnumerator BehindYou()
        {
            var robot = night.robot;
            Vector3 back = -CamT.forward; back.y = 0; back.Normalize();
            Vector3 feet = NBRoom.Clamp(Cam + back * 0.85f); feet.y = 0f;
            if (Physics.Raycast(Cam, back, 0.95f, ~(1 << 2), QueryTriggerInteraction.Ignore)) yield break;
            robot.BeginPeek(feet, Quaternion.LookRotation(-back, Vector3.up), NBPose.Reach);
            NBStingers.At(NBStingers.Instance.breathOut, Cam + back * 0.35f, 0.9f, 3f, 0.55f);
            float t = 0f;
            bool seen = false;
            while (t < 3.5f && night.Running && robot.Peeking)
            {
                t += Time.deltaTime;
                if (robot.IsSeenByPlayer()) { seen = true; break; }
                yield return null;
            }
            if (seen)
            {
                NBStingers.Instance.Play(NBSting.Hit, 1f);
                night.Spike(0.9f);
                night.player.Shake(0.8f);
                yield return new WaitForSeconds(0.28f);
                night.ForceBlackout(0.15f);
                yield return new WaitForSeconds(0.05f);
            }
            robot.EndPeek();
        }

        IEnumerator Phone()
        {
            NBStingers.Instance.Ui(NBStingers.Instance.phoneBuzz, 0.7f);
            yield return new WaitForSeconds(0.8f);
            PhoneText = PhoneLines[Random.Range(0, PhoneLines.Length)];
            PhoneTime = 0f;
            yield return new WaitForSeconds(4f);
        }

        /// The screen gets hijacked by a live feed of you, from its eyes. Fourth-wall stuff.
        IEnumerator Webcam()
        {
            var robot = night.robot;
            if (WebcamRT == null) WebcamRT = new RenderTexture(480, 270, 16);
            if (webcam == null)
            {
                webcam = new GameObject("UNIT7_Webcam").AddComponent<Camera>();
                webcam.targetTexture = WebcamRT;
                webcam.fieldOfView = 70f;
            }
            webcam.enabled = true;
            WebcamOn = true;
            robot.PlayGlitch(0.7f);
            NBStingers.Instance.Play(NBSting.Whoosh, 0.5f);
            float t = 0f;
            while (t < 3.2f && night.Running)
            {
                t += Time.deltaTime;
                webcam.transform.position = robot.Body.head.position + robot.Body.head.forward * 0.12f + Vector3.up * 0.1f + Random.insideUnitSphere * 0.004f;
                webcam.transform.LookAt(Cam);
                yield return null;
            }
            WebcamOn = false;
            webcam.enabled = false;
        }

        /// "IT'S LISTENING." Don't move, don't breathe. If it hears you, it comes closer.
        IEnumerator Listen()
        {
            var robot = night.robot;
            Listening = true;
            ListenLevel = 0f;
            robot.NeckOverride = true;
            robot.NeckOverrideRotation = Quaternion.Euler(10f, 0, 40f);
            robot.PlayServo(0.4f);
            if (NBDirector.Instance != null) NBDirector.Instance.Hint("IT'S LISTENING.  DON'T MOVE.  HOLD YOUR BREATH [SPACE].", 6f);
            NBStingers.Instance.DroneTarget = 0.9f;
            float t = 0f, heard = 0f;
            while (t < 6.5f && night.Running)
            {
                t += Time.deltaTime;
                float loud = NBBreath.Instance != null ? NBBreath.Instance.Loudness : 0.15f;
                if (t > 1.5f) heard += Mathf.Max(0f, loud - 0.12f) * Time.deltaTime;
                ListenLevel = Mathf.Clamp01(heard / 0.45f);
                yield return null;
            }
            Listening = false;
            robot.NeckOverride = false;
            NBStingers.Instance.DroneTarget = 0f;
            if (!night.Running) yield break;
            if (ListenLevel >= 1f)
            {
                night.RobotSay("THERE YOU ARE.");
                NBStingers.Instance.Play(NBSting.Hit, 0.9f);
                night.ForceBlackout(0.3f);
                yield return new WaitForSeconds(0.1f);
                robot.ForceAdvance();
                robot.ForceAdvance();
            }
            else night.RobotSay("...QUIET. TOO QUIET.");
        }

        /// The game "freezes" with a fake Not Responding box. Then it isn't the game that answers.
        IEnumerator FakeCrash()
        {
            var robot0 = night.robot;
            yield return new WaitForEndOfFrame();
            if (FrozenFrame != null) Destroy(FrozenFrame);
            FrozenFrame = ScreenCapture.CaptureScreenshotAsTexture();
            CrashOn = true; CrashTaunt = false;
            AudioListener.pause = true;
            Time.timeScale = 0f;
            bool lockedBefore = night.player.InputLocked;
            night.player.InputLocked = true;
            yield return new WaitForSecondsRealtime(3.8f);
            CrashTaunt = true;
            yield return new WaitForSecondsRealtime(1.6f);
            AudioListener.pause = false;
            Time.timeScale = 1f;
            CrashOn = false;
            night.player.InputLocked = lockedBefore;
            if (!night.Running || robot0.Attacking || robot0.Scripted || robot0.Peeking) yield break;
            // face in your face
            var robot = night.robot;
            Vector3 fwd = CamT.forward; fwd.y = 0; fwd.Normalize();
            Vector3 feet = Cam + fwd * 0.7f; feet.y = 0f;
            robot.BeginPeek(feet, Quaternion.LookRotation(-fwd, Vector3.up), NBPose.Reach);
            NBStingers.Instance.Play(NBSting.Hit, 1f);
            robot.Voice.PlayOneShot(robot.screamClip, 0.5f);
            night.Spike(1f);
            night.player.Shake(1.2f);
            yield return new WaitForSeconds(0.45f);
            night.ForceBlackout(0.2f);
            yield return new WaitForSeconds(0.05f);
            robot.EndPeek();
        }

        IEnumerator Unlock()
        {
            NBDoor.Instance.SneakUnlock();
            yield return new WaitForSeconds(1f);
        }

        void OnDestroy()
        {
            if (WebcamRT != null) WebcamRT.Release();
            AudioListener.pause = false;
            if (CrashOn) Time.timeScale = 1f;
        }
    }
}
