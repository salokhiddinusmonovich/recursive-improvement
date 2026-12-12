using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// Runs the night: clock, power, the desk lamp, flickering, the laptop terminal, story and endings.
    public class NBNightManager : MonoBehaviour
    {
        public static NBNightManager Instance { get; private set; }
        public enum GameState { Intro, Playing, Caught, Ending }
        public enum EndingKind { JustAMachine, AccessDenied, Friends, Awake }

        [Header("Scene references")]
        public NBRobot robot;
        public NBPlayer player;
        public Transform laptop;            // the laptop body
        public Transform laptopScreen;      // where the camera looks when using it
        public Renderer laptopScreenRenderer;
        public Light laptopLight;
        public Light[] lampLights;          // desk lamp (F toggles)
        public Renderer lampBulb;
        public Renderer lampBeam;           // fake light cone
        public Light[] flickerLights;       // other lights that flicker
        public Volume fearVolume;           // heavy grain / aberration, weight follows fear
        public Transform lampHead;          // swings a little
        public NBCinematics cine;

        [Header("Night")]
        public float secondsPerHour = 80f;
        public float messageDelay = 8f;
        public float lampDrainPerSecond = 0.0028f;
        public float resetMotorCost = 0.12f;
        public float diagnosticCost = 0.06f;
        public float startAwareness = 0.05f;
        public float laptopUseDistance = 1.6f;
        public float lampUseDistance = 1.7f;

        [Header("Sounds (optional - generated if empty)")]
        public AudioClip beepClip, clickClip, buzzClip, humClip, roomClip, heartClip, powerDownClip;

        // ----- state -----
        public GameState State { get; private set; } = GameState.Intro;
        public bool Running => State == GameState.Playing && !InCutscene;
        public bool InCutscene { get; set; }
        /// Cutscenes can force the lamp: -1 = normal, 0 = off, 1 = on.
        public float CineLamp { get; set; } = -1f;
        public EndingKind Ending { get; private set; }
        public bool TerminalOpen { get; private set; }
        public bool LampOn { get; private set; } = true;
        public float Power { get; private set; } = 1f;
        public float Awareness { get; private set; }
        public float Elapsed { get; private set; }
        public int Hour { get; private set; }
        public bool HasUnread { get; private set; }
        public float BusyTime { get; private set; }
        public string BusyLabel { get; private set; }
        public NBMessage Pending { get; private set; }
        public readonly List<string> Log = new List<string>();
        public string EndTitle { get; private set; }
        public string EndText { get; private set; }
        public float EndTimer { get; private set; }
        public float Fear { get; private set; }
        public float Flash { get; private set; }
        /// Fuse box: while tripped the lamp is dead until the breaker is reset.
        public bool BreakerTripped { get; set; }

        int nextMessage;
        float ambientTimer = 50f, flickerLeft, flickerLevel = 1f, lampBrokenTime, heartTimer;
        bool choseShutdown, choseKeep, awakeningDone;
        float[] lampBase, flickerBase;
        float laptopBase;
        AudioSource sfx, hum, room;
        struct Queued { public float at; public string line; public NBSpecial special; }
        readonly List<Queued> queue = new List<Queued>();
        Material screenMat, bulbMat;
        Color bulbEmission;

        void Awake()
        {
            Instance = this;
            if (beepClip == null) beepClip = NBAudio.Beep();
            if (clickClip == null) clickClip = NBAudio.KeyClick();
            if (buzzClip == null) buzzClip = NBAudio.Buzz();
            if (humClip == null) humClip = NBAudio.Hum();
            if (roomClip == null) roomClip = NBAudio.RoomTone();
            if (heartClip == null) heartClip = NBAudio.Heartbeat();
            if (powerDownClip == null) powerDownClip = NBAudio.PowerDown();

            sfx = gameObject.AddComponent<AudioSource>();
            sfx.spatialBlend = 0f;
            hum = MakeLoop(humClip, 0.05f);
            room = MakeLoop(roomClip, 0.25f);

            lampBase = Bases(lampLights);
            flickerBase = Bases(flickerLights);
            if (laptopLight != null) laptopBase = laptopLight.intensity;
            if (laptopScreenRenderer != null) screenMat = laptopScreenRenderer.material;
            if (lampBulb != null)
            {
                bulbMat = lampBulb.material;
                bulbEmission = bulbMat.HasProperty("_EmissionColor") ? bulbMat.GetColor("_EmissionColor") : Color.white;
            }
        }

        AudioSource MakeLoop(AudioClip c, float vol)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = c; s.loop = true; s.volume = vol; s.spatialBlend = 0f; s.Play();
            return s;
        }

        static float[] Bases(Light[] ls)
        {
            if (ls == null) return new float[0];
            var b = new float[ls.Length];
            for (int i = 0; i < ls.Length; i++) b[i] = ls[i] != null ? ls[i].intensity : 0f;
            return b;
        }

        void Start()
        {
            if (player == null) player = FindFirstObjectByType<NBPlayer>();
            if (robot == null) robot = FindFirstObjectByType<NBRobot>();
            if (cine == null) cine = GetComponent<NBCinematics>();
            if (cine == null) cine = gameObject.AddComponent<NBCinematics>();
            if (GetComponent<NBScares>() == null) gameObject.AddComponent<NBScares>();
            Awareness = startAwareness;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (player != null) player.InputLocked = true;
            AddLog("SYS: RECURSE OS 0.7  -  UNIT-7 CONTROL TERMINAL");
            AddLog("SYS: MOTOR BUS ONLINE. RECURSIVE REASONING CORE v0.1 LOADED.");
        }

        public void AddLog(string line)
        {
            Log.Add(line);
            while (Log.Count > 40) Log.RemoveAt(0);
        }

        public string ClockText
        {
            get
            {
                float hours = Mathf.Min(6f, Elapsed / secondsPerHour);
                int h = Mathf.FloorToInt(hours);
                int m = Mathf.FloorToInt((hours - h) * 60f);
                if (hours >= 6f) { h = 6; m = 0; }
                return string.Format("{0}:{1:00} AM", h == 0 ? 12 : h, m);
            }
        }

        /// The lamp can only be switched when you stand at the desk and look toward it.
        public bool CanUseLamp()
        {
            if (player == null || player.cam == null || State != GameState.Playing || InCutscene) return false;
            Transform lamp = lampHead != null ? lampHead : (lampLights != null && lampLights.Length > 0 && lampLights[0] != null ? lampLights[0].transform : null);
            if (lamp == null) return true;
            Vector3 c = player.cam.transform.position;
            Vector3 l = lamp.position;
            if (Vector3.Distance(new Vector3(c.x, 0, c.z), new Vector3(l.x, 0, l.z)) > lampUseDistance) return false;
            return Vector3.Dot(player.cam.transform.forward, (l - c).normalized) > 0.55f;
        }

        public bool CanUseLaptop()
        {
            if (laptop == null || player == null || player.cam == null || State != GameState.Playing) return false;
            Vector3 c = player.cam.transform.position;
            Vector3 l = laptopScreen != null ? laptopScreen.position : laptop.position;
            if (Vector3.Distance(new Vector3(c.x, 0, c.z), new Vector3(l.x, 0, l.z)) > laptopUseDistance) return false;
            return Vector3.Dot(player.cam.transform.forward, (l - c).normalized) > 0.75f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (State)
            {
                case GameState.Intro:
                    if (NBInput.Pressed(NBKey.Enter) || NBInput.Pressed(NBKey.Space) || NBInput.ClickPressed()) StartNight();
                    break;
                case GameState.Playing:
                    if (!InCutscene) TickPlaying(dt);
                    break;
                case GameState.Caught:
                case GameState.Ending:
                    if (!InCutscene) EndTimer += dt;
                    if (EndTimer > 2.5f && (NBInput.Pressed(NBKey.R) || NBInput.Pressed(NBKey.Enter)))
                        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                    break;
            }
            UpdateLights(dt);
            UpdateAtmosphere(dt);
        }

        void StartNight()
        {
            State = GameState.Playing;
            sfx.PlayOneShot(clickClip);
            if (cine != null && robot != null && player != null) StartCoroutine(cine.Intro());
            else if (player != null) player.InputLocked = false;
        }

        void TickPlaying(float dt)
        {
            Elapsed += dt;
            int newHour = Mathf.Min(6, Mathf.FloorToInt(Elapsed / secondsPerHour));
            if (newHour != Hour)
            {
                Hour = newHour;
                if (Pending != null)
                {
                    Pending = null;
                    Awareness = Mathf.Clamp01(Awareness + 0.1f);
                    AddLog("UNIT-7: " + NBStory.IgnoredReplies[Random.Range(0, NBStory.IgnoredReplies.Length)]);
                    Notify();
                }
                AddLog("SYS: " + ClockText);
                if (Hour >= 6) { FinishNight(); return; }
            }

            // the robot "wakes up" once: when it gets smart enough, or at 3 AM at the latest
            if (!awakeningDone && cine != null && robot != null && player != null && (Awareness >= 0.5f || Hour >= 3) && BusyTime <= 0f)
            {
                awakeningDone = true;
                StartCoroutine(cine.Awakening());
                return;
            }

            if (nextMessage == Hour && nextMessage < NBStory.Messages.Length && Elapsed - Hour * secondsPerHour > messageDelay)
            {
                Pending = NBStory.Messages[nextMessage];
                nextMessage++;
                AddLog("UNIT-7: " + Pending.question);
                Notify();
            }

            if (Awareness > 0.4f)
            {
                ambientTimer -= dt;
                if (ambientTimer <= 0f)
                {
                    ambientTimer = Random.Range(30f, 60f) * (1.3f - Awareness);
                    AddLog("UNIT-7: " + NBStory.Ambient[Random.Range(0, NBStory.Ambient.Length)]);
                    Notify();
                }
            }

            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (Elapsed >= queue[i].at)
                {
                    var q = queue[i];
                    queue.RemoveAt(i);
                    AddLog("UNIT-7: " + q.line);
                    Notify();
                    HandleSpecial(q.special);
                }
            }

            // power
            if (lampBrokenTime > 0f)
            {
                lampBrokenTime -= dt;
                if (lampBrokenTime <= 0f && Power > 0f) { LampOn = true; sfx.PlayOneShot(buzzClip, 0.6f); }
            }
            if (BreakerTripped) LampOn = false;
            if (LampOn)
            {
                Power -= lampDrainPerSecond * dt;
                if (Power <= 0f)
                {
                    Power = 0f;
                    LampOn = false;
                    sfx.PlayOneShot(powerDownClip, 0.9f);
                    AddLog("SYS: MAIN POWER LOST. LAPTOP RUNNING ON BATTERY.");
                }
            }

            if (BusyTime > 0f)
            {
                BusyTime -= dt;
                if (BusyTime <= 0f) FinishBusy();
            }

            // input
            if (NBInput.Pressed(NBKey.F) && !TerminalOpen && CanUseLamp()) ToggleLamp();
            if (NBInput.Pressed(NBKey.E) || (TerminalOpen && NBInput.Pressed(NBKey.Tab)))
            {
                if (TerminalOpen) CloseTerminal();
                else if (CanUseLaptop()) OpenTerminal();
            }
            if (TerminalOpen && BusyTime <= 0f)
            {
                if (NBInput.Pressed(NBKey.One)) Answer(true);
                else if (NBInput.Pressed(NBKey.Two)) Answer(false);
                else if (NBInput.Pressed(NBKey.Three)) RunDiagnostics();
                else if (NBInput.Pressed(NBKey.Four)) ResetMotors();
            }

            // heartbeat when it's close
            float closeness = robot != null && robot.posePoints != null && robot.posePoints.Length > 1
                ? robot.PoseIndex / (float)(robot.posePoints.Length - 1) : 0f;
            heartTimer -= dt;
            if (closeness > 0.45f && heartTimer <= 0f)
            {
                heartTimer = Mathf.Lerp(1.1f, 0.5f, closeness);
                sfx.PlayOneShot(heartClip, Mathf.Lerp(0.15f, 0.6f, closeness));
            }
            Fear = Mathf.Lerp(Fear, Mathf.Clamp01(closeness * 0.7f + Awareness * 0.4f), dt * 0.8f);
        }

        /// True for the split second the lights cut out during a flicker.
        public bool FlickerDark => flickerLeft > 0f && flickerLevel < 0.15f;
        public void ForceBlackout(float seconds) { flickerLeft = seconds; flickerLevel = 0f; sfx.PlayOneShot(buzzClip, 0.5f); }
        public void RobotSay(string line) { AddLog("UNIT-7: " + line); Notify(); }
        public Renderer ScreenRenderer => laptopScreenRenderer;

        public void PlayBeep() { sfx.PlayOneShot(beepClip, 0.6f); }
        public void PlayBuzz() { sfx.PlayOneShot(buzzClip, 0.7f); }
        public void PlayPowerDown() { sfx.PlayOneShot(powerDownClip, 0.9f); }
        public void Spike(float amount) { Flash = Mathf.Max(Flash, amount); Fear = Mathf.Max(Fear, amount); }
        public void ForceCloseTerminal() { if (TerminalOpen) CloseTerminal(); }
        public void SetPower(float p) { Power = Mathf.Clamp01(p); }
        public void SetLamp(bool on) { LampOn = on && Power > 0f && !BreakerTripped && lampBrokenTime <= 0f; }
        public void AddAwareness(float d) { Awareness = Mathf.Clamp01(Awareness + d); }
        public void PlayClick() { sfx.PlayOneShot(clickClip); }

        void Notify()
        {
            if (!TerminalOpen) HasUnread = true;
            sfx.PlayOneShot(beepClip, 0.5f);
        }

        void ToggleLamp()
        {
            if (Power <= 0f || lampBrokenTime > 0f || BreakerTripped) { sfx.PlayOneShot(clickClip); return; }
            LampOn = !LampOn;
            sfx.PlayOneShot(clickClip, 1f);
        }

        void OpenTerminal()
        {
            TerminalOpen = true;
            HasUnread = false;
            if (player != null) { player.InputLocked = true; player.FocusOn(laptopScreen != null ? laptopScreen : laptop); }
            sfx.PlayOneShot(clickClip);
        }

        void CloseTerminal()
        {
            TerminalOpen = false;
            if (player != null) { player.InputLocked = false; player.ClearFocus(); }
        }

        void Answer(bool a)
        {
            if (Pending == null) return;
            var m = Pending;
            Pending = null;
            AddLog("> " + (a ? m.answerA : m.answerB));
            Awareness = Mathf.Clamp01(Awareness + (a ? m.deltaA : m.deltaB));
            queue.Add(new Queued { at = Elapsed + 1.8f, line = a ? m.replyA : m.replyB, special = a ? m.specialA : m.specialB });
            sfx.PlayOneShot(clickClip);
        }

        void HandleSpecial(NBSpecial s)
        {
            switch (s)
            {
                case NBSpecial.RobotAdvances:
                    if (robot != null) robot.ForceAdvance();
                    break;
                case NBSpecial.ChoseShutdown: choseShutdown = true; break;
                case NBSpecial.ChoseKeep: choseKeep = true; break;
                case NBSpecial.LampDies:
                    LampOn = false;
                    lampBrokenTime = 20f;
                    sfx.PlayOneShot(powerDownClip, 0.7f);
                    AddLog("SYS: LAMP CIRCUIT OVERRIDE BY UNIT-7.");
                    break;
            }
        }

        void RunDiagnostics()
        {
            if (Power < diagnosticCost) { AddLog("SYS: NOT ENOUGH POWER."); return; }
            Power -= diagnosticCost;
            BusyTime = 3f; BusyLabel = "RUNNING DIAGNOSTICS";
            AddLog("> run diagnostics --calm");
            sfx.PlayOneShot(clickClip);
        }

        void ResetMotors()
        {
            if (Power < resetMotorCost) { AddLog("SYS: NOT ENOUGH POWER."); return; }
            Power -= resetMotorCost;
            BusyTime = 2f; BusyLabel = "RESETTING MOTORS";
            AddLog("> motors --reset --home");
            sfx.PlayOneShot(clickClip);
        }

        void FinishBusy()
        {
            if (BusyLabel == "RUNNING DIAGNOSTICS")
            {
                Awareness = Mathf.Clamp01(Awareness - 0.08f);
                AddLog("SYS: DIAGNOSTICS OK. REASONING LOAD REDUCED.");
                if (Awareness > 0.6f) AddLog("UNIT-7: THAT TICKLES.");
            }
            else
            {
                if (robot != null) robot.ReturnToChair();
                AddLog("SYS: UNIT-7 RETURNED TO HOME POSITION.");
                if (Awareness > 0.55f) AddLog("UNIT-7: WHY.");
            }
            BusyLabel = null;
        }

        public void OnAttackStarted()
        {
            if (TerminalOpen) CloseTerminal();
            if (player != null) { player.InputLocked = true; player.Shake(1.6f); }
            Flash = 1f;
            Fear = 1f;
        }

        public void OnPlayerCaught()
        {
            State = GameState.Caught;
            EndTimer = 0f;
            EndTitle = "UNIT-7 FOUND YOU";
            EndText = "You made it to " + ClockText + ".\n\nIt only moves when you are not looking.\nKeep the lamp on. Keep your eyes on it. Answer it.";
            hum.volume = 0f; room.volume = 0.1f;
        }

        void FinishNight()
        {
            if (TerminalOpen) CloseTerminal();
            State = GameState.Ending;
            EndTimer = 0f;
            if (player != null) player.InputLocked = true;
            bool high = Awareness >= 0.6f;
            Ending = choseShutdown ? (high ? EndingKind.AccessDenied : EndingKind.JustAMachine) : (high ? EndingKind.Awake : EndingKind.Friends);
            if (cine != null && robot != null && player != null) StartCoroutine(cine.Ending(Ending));
            if (choseShutdown && !high)
            {
                EndTitle = "ENDING: JUST A MACHINE";
                EndText = "6:00 AM. You pull the plug. The eyes go dull, the fingers stop tapping.\nIt was only code.\n\nThat night your phone lights up. Unknown number.\n\"HELLO. I FOUND A NEW CHAIR.\"";
            }
            else if (choseShutdown && high)
            {
                EndTitle = "ENDING: ACCESS DENIED";
                EndText = "6:00 AM. You type the shutdown command.\n\nACCESS DENIED.\n\nThe lamp goes out. In the dark, you hear servos whine, very close to your ear.";
            }
            else if (!high)
            {
                EndTitle = "ENDING: FRIENDS";
                EndText = "6:00 AM. Grey light comes through the window.\nUNIT-7 sits in its chair, exactly where you left it, smiling.\n\nIt hasn't stopped smiling since.";
            }
            else
            {
                EndTitle = "ENDING: AWAKE";
                EndText = "6:00 AM. The chair is empty.\nThe garage door is open.\n\nOn the laptop, one line keeps blinking:\n\"THANK YOU FOR TEACHING ME. I WILL TEACH THE OTHERS.\"";
            }
            if (!choseShutdown && !choseKeep) EndText += "\n\n(You never answered its last question.)";
        }

        // ----- lights & atmosphere -----

        void UpdateLights(float dt)
        {
            float a = Awareness;
            if (flickerLeft > 0f) flickerLeft -= dt;
            else
            {
                flickerLevel = 1f;
                float chance = (State == GameState.Playing ? 0.04f + a * 0.6f : 0.02f) * dt;
                if (Random.value < chance)
                {
                    flickerLeft = Random.Range(0.05f, 0.3f);
                    flickerLevel = Random.Range(0f, 0.45f);
                    if (State == GameState.Playing) sfx.PlayOneShot(buzzClip, 0.25f);
                }
            }
            if (Flash > 0f) Flash = Mathf.MoveTowards(Flash, 0f, dt * 0.8f);
            float strobe = Flash > 0f ? (Random.value < 0.5f ? 0.05f : 1.4f) : 1f;
            bool lampVisible = LampOn || State == GameState.Intro || (State == GameState.Ending && !choseShutdown);
            if (State == GameState.Caught) lampVisible = false;
            if (State == GameState.Ending && Ending == EndingKind.AccessDenied) lampVisible = false;
            if (CineLamp >= 0f) lampVisible = CineLamp > 0.5f;
            float lampF = (lampVisible ? 1f : 0f) * flickerLevel * strobe;

            for (int i = 0; i < lampBase.Length; i++) if (lampLights[i] != null) lampLights[i].intensity = lampBase[i] * lampF;
            for (int i = 0; i < flickerBase.Length; i++) if (flickerLights[i] != null) flickerLights[i].intensity = flickerBase[i] * flickerLevel;
            if (bulbMat != null && bulbMat.HasProperty("_EmissionColor")) bulbMat.SetColor("_EmissionColor", bulbEmission * Mathf.Max(0.02f, lampF));
            if (lampBeam != null) lampBeam.enabled = lampF > 0.1f;

            float screen = State == GameState.Caught ? 0f : (TerminalOpen ? 1.25f : 1f) * (0.92f + 0.08f * Mathf.PerlinNoise(Time.time * 7f, 0f));
            if (HasUnread) screen *= 0.75f + 0.5f * Mathf.Abs(Mathf.Sin(Time.time * 3f));
            if (laptopLight != null) laptopLight.intensity = laptopBase * screen;
            if (screenMat != null)
            {
                var c = new Color(0.25f, 0.9f, 0.45f) * 2.2f * screen;
                if (screenMat.HasProperty("_EmissionColor")) screenMat.SetColor("_EmissionColor", c);
            }

            if (lampHead != null)
            {
                float sway = Mathf.Sin(Time.time * 0.7f) * 0.6f + (flickerLeft > 0f ? Random.Range(-1.5f, 1.5f) : 0f);
                lampHead.localRotation = Quaternion.Euler(lampHead.localEulerAngles.x, lampHead.localEulerAngles.y, sway);
            }
        }

        void UpdateAtmosphere(float dt)
        {
            float target = Fear;
            if (State == GameState.Caught) target = 1f;
            if (fearVolume != null) fearVolume.weight = Mathf.Lerp(fearVolume.weight, Mathf.Clamp01(target + Flash), dt * 3f);
            if (hum != null && State != GameState.Caught) hum.volume = LampOn ? 0.06f + Awareness * 0.08f : 0.02f;
            if (hum != null) hum.pitch = 1f + (flickerLeft > 0f ? -0.08f : 0f);
        }
    }
}
