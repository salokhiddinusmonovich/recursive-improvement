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
        public float LampDim { get; set; } = 1f;   // cutscenes: dim the desk lamp when the camera is right next to it
        public EndingKind Ending { get; private set; }
        public bool TerminalOpen { get; private set; }
        /// The frame Esc closed the laptop, so the same press doesn't also open the pause menu.
        public int TerminalClosedFrame { get; private set; } = -1;
        GUIStyle termHint;
        void OnGUI()
        {
            bool term = TerminalOpen || (NBLaptopTerm.Instance != null && NBLaptopTerm.Instance.Typing);
            if (!term || NBMenu.Paused) return;
            if (termHint == null) { termHint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(Screen.height * 0.022f), richText = true }; var f = Resources.Load<Font>("NBMono"); if (f != null) termHint.font = f; }
            string txt = TerminalOpen && !(NBLaptopTerm.Instance != null && NBLaptopTerm.Instance.Typing)
                ? "[ESC] / [E] — chiqish     [1] [2] [3] [4] — tanlash"
                : "[TAB] — to'ldirish     [ENTER] — yuborish     buyruq ekranda yozilgan";
            var r = new Rect(0, Screen.height * 0.93f, Screen.width, Screen.height * 0.05f);
            GUI.color = new Color(0, 0, 0, 0.55f); GUI.DrawTexture(new Rect(Screen.width * 0.2f, r.y, Screen.width * 0.6f, r.height), Texture2D.whiteTexture);
            GUI.color = new Color(0.85f, 0.95f, 0.85f, 0.95f); GUI.Label(r, txt, termHint); GUI.color = Color.white;
        }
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
        public void SetEnd(string title, string text) { EndTitle = title; EndText = text; EndTimer = 0f; }
        public Color? AmbientOverride { get; set; }
        /// The simple story's ending card.
        public void EndStory(string title, string text)
        {
            State = GameState.Ending; EndTimer = 0f; EndTitle = title; EndText = text;
            if (player != null) player.InputLocked = true;
        }
        public float Fear { get; private set; }
        public float Flash { get; private set; }
        /// Fuse box: while tripped the lamp is dead until the breaker is reset.
        public bool BreakerTripped { get; set; }

        int nextMessage;
        float ambientTimer = 50f, flickerLeft, flickerLevel = 1f, lampBrokenTime, heartTimer;
        bool choseShutdown, choseKeep, awakeningDone, busyIsDiag;
        float[] lampBase, flickerBase;
        float laptopBase;
        AudioSource sfx, hum, room;
        /// 1 = normal room tone, 0 = dead air (NBTension.DeadAir).
        public float DuckTarget { get; set; } = 1f;
        float duck = 1f;
        Light bounce, deskSpill, wallBounce;
        readonly System.Collections.Generic.List<Light> roomFills = new System.Collections.Generic.List<Light>();
        readonly System.Collections.Generic.List<float> roomFillBase = new System.Collections.Generic.List<float>();
        void Unduck() { DuckTarget = 1f; }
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
            room = MakeLoop(roomClip, 0.035f);   // near silence: the ear should hear the room, not a noise bed

            lampBase = Bases(lampLights);
            // the film's soft fill: light from the lamp bouncing off the grey walls and the desk, so wood and shadows lift
            if (lampHead != null)
            {
                bounce = new GameObject("LampBounce").AddComponent<Light>();
                bounce.type = LightType.Point; bounce.shadows = LightShadows.None;
                bounce.color = new Color(1f, 0.92f, 0.82f); bounce.range = 4.5f; bounce.intensity = 0f;
                bounce.transform.position = lampHead.position + Vector3.down * 0.55f;
            }
            // a soft room fill so the far half of the room (shelves, bench, door) never falls to black
            foreach (var (pos, inten, range) in new[] { (new Vector3(-0.6f, 2.0f, -0.6f), 0.07f, 6.5f), (new Vector3(1.3f, 1.6f, -1.8f), 0.06f, 3.5f), (new Vector3(0.7f, 0.8f, 1.2f), 0.14f, 2.6f) })
            {
                var f = new GameObject("RoomFill").AddComponent<Light>();
                f.type = LightType.Point; f.shadows = LightShadows.None; f.color = new Color(0.86f, 0.88f, 0.92f);
                f.intensity = inten; f.range = range; f.transform.position = pos;
                if (false) { f.type = LightType.Spot; f.spotAngle = 120f; f.transform.position = pos + Vector3.up * 1.2f; f.transform.rotation = Quaternion.LookRotation(Vector3.down + Vector3.back * 0.2f); f.intensity = inten * 1.6f; }   // floor-only fill: the coils read, the walls stay dark
                roomFills.Add(f); roomFillBase.Add(inten);
            }
            {
                // the floor in the dark half: a faint downlight so the cable coils read like the film (walls stay dark)
                var fl = new GameObject("FloorFill").AddComponent<Light>();
                fl.type = LightType.Spot; fl.shadows = LightShadows.None; fl.color = new Color(0.9f, 0.9f, 0.92f);
                fl.spotAngle = 110f; fl.innerSpotAngle = 40f; fl.range = 3.2f; fl.intensity = 0.9f;
                fl.transform.position = new Vector3(0.9f, 2.4f, 1.3f); fl.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                fl.enabled = false;   // its hard-edged pool on the floor looked wrong; the lamp's soft spill is enough
            }
            if (laptop != null)
            {
                // the lamp's spill on the desk wood (the film's desk glows warm under the lamp)
                deskSpill = new GameObject("DeskSpill").AddComponent<Light>();
                deskSpill.type = LightType.Point; deskSpill.shadows = LightShadows.None; deskSpill.color = new Color(1f, 0.95f, 0.88f);
                deskSpill.range = 1.1f; deskSpill.intensity = 0.55f; deskSpill.transform.position = laptop.position + new Vector3(0.35f, 0.35f, -0.1f);
            }
            if (robot != null)
            {
                // the film's robot has thin dark mixed wires: tone down anything green that reads as a bright rod
                var seen = new System.Collections.Generic.HashSet<string>();
                foreach (var r in robot.GetComponentsInChildren<Renderer>(true))
                {
                    var ms = r.materials;
                    for (int k = 0; k < ms.Length; k++)
                    {
                        var m = ms[k]; if (m == null) continue;
                        string n = m.name;
                        if (r.name.Contains("Cable") && r.enabled)
                        {
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * 0.35f);
                            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
                            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", m.GetColor("_EmissionColor") * 0.12f);
                        }
                    }
                }
            }
            // dull the chrome: polished metal on props sparkled and blew out under the one hard lamp
            var robotRoot = robot != null ? robot.transform : null;
            var doneMats = new System.Collections.Generic.HashSet<Material>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (robotRoot != null && r.transform.IsChildOf(robotRoot)) continue;
                bool onDesk = false; for (var p = r.transform; p != null; p = p.parent) if (p.name == "Desk") { onDesk = true; break; }
                if (onDesk && r.name.IndexOf("Table", System.StringComparison.OrdinalIgnoreCase) >= 0 || onDesk && r.transform.parent != null && r.transform.parent.name.StartsWith("WoodenTable"))
                    foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);   // matte worn wood, no smeared hot spots
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !doneMats.Add(m)) continue;
                    // matte everything (the film has no glossy surfaces); screens and glass keep their shine
                    string mn = m.name.ToLowerInvariant();
                    if (m.HasProperty("_Smoothness") && !mn.Contains("screen") && !mn.Contains("glass") && !mn.Contains("eye"))
                        m.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), mn.Contains("floor") || mn.Contains("concrete") ? 0.15f : 0.3f));
                    if (m.HasProperty("_SpecularHighlights") && !mn.Contains("screen")) { }
                }
            }
            {
                // the lamp's light bouncing off the white note wall: a soft, wide fill that fades with distance,
                // so the back of the room is dim but readable (the film), never flat grey and never crushed
                var wb = new GameObject("WallBounce").AddComponent<Light>();
                wb.type = LightType.Point; wb.shadows = LightShadows.None; wb.color = new Color(1f, 0.97f, 0.92f);
                wb.range = 8f; wb.intensity = 1.6f; wb.transform.position = new Vector3(0.0f, 1.7f, 1.3f);
                wallBounce = wb;
            }
            if (player != null && player.cam != null)
            {
                // a faint fill near the face so the gloved hands read as hands, not black blobs
                var hf = new GameObject("HandFill").AddComponent<Light>();
                hf.type = LightType.Point; hf.shadows = LightShadows.None; hf.color = new Color(1f, 0.95f, 0.88f); hf.intensity = 0.18f; hf.range = 0.9f;
                hf.transform.SetParent(player.cam.transform, false); hf.transform.localPosition = new Vector3(0f, 0.1f, 0.05f);
            }
            NBEasterPhotos.Place();
            flickerBase = Bases(flickerLights);
            if (laptopLight != null) laptopBase = laptopLight.intensity;
            if (laptopScreenRenderer != null)
            {
                screenMat = laptopScreenRenderer.material;
                // a real terminal on it, dim, instead of a flat glowing panel
                var term = Resources.Load<Texture2D>("NBTerminal_" + NBLoc.Code);
                if (term != null)
                {
                    if (screenMat.HasProperty("_BaseMap")) screenMat.SetTexture("_BaseMap", term);
                    if (screenMat.HasProperty("_BaseColor")) screenMat.SetColor("_BaseColor", new Color(0.12f, 0.12f, 0.12f));
                    if (screenMat.HasProperty("_EmissionMap")) screenMat.SetTexture("_EmissionMap", term);
                    screenMat.EnableKeyword("_EMISSION");
                    // matte LCD: no specular hot spot from the lamp or the screen's own glow light
                    if (screenMat.HasProperty("_Smoothness")) screenMat.SetFloat("_Smoothness", 0f);
                    if (screenMat.HasProperty("_SpecularHighlights")) { screenMat.SetFloat("_SpecularHighlights", 0f); screenMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                    if (screenMat.HasProperty("_EnvironmentReflections")) { screenMat.SetFloat("_EnvironmentReflections", 0f); screenMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
                }
            }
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
            if (robot != null) { voice = robot.GetComponent<NBVoice>(); if (voice == null) voice = robot.gameObject.AddComponent<NBVoice>(); }
            Awareness = startAwareness;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (player != null) player.InputLocked = true;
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
            if (NBStorySimple.On) return false;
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
            if (NBStorySimple.On) return false;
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
                    // the main menu (NBMenu) starts the night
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

        public void BeginFromMenu() { if (State == GameState.Intro) StartNight(); }

        void StartNight()
        {
            State = GameState.Playing;
            sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip);
            AddLog(NBLoc.T("sys_boot1"));
            AddLog(NBLoc.T("sys_boot2"));
            if (NBHunt.On && robot != null && player != null) { NBHunt.Begin(this); return; }
            if (NBStorySimple.On && cine != null && robot != null && player != null) { StartCoroutine(cine.SimpleStory()); return; }
            if (cine != null && robot != null && player != null) StartCoroutine(cine.Intro());
            else if (player != null) player.InputLocked = false;
        }

        void TickPlaying(float dt)
        {
            if (NBStorySimple.On || NBHunt.On) { Elapsed += dt; return; }   // the simple story / the hunt drives everything itself
            Elapsed += dt;
            int newHour = Mathf.Min(6, Mathf.FloorToInt(Elapsed / secondsPerHour));
            if (newHour != Hour)
            {
                Hour = newHour;
                if (Pending != null)
                {
                    Pending = null;
                    Awareness = Mathf.Clamp01(Awareness + 0.1f);
                    Say("ign" + Random.Range(0, NBStory.IgnoredCount));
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
                Say(Pending.id + "_q");
            }

            if (Awareness > 0.4f)
            {
                ambientTimer -= dt;
                if (ambientTimer <= 0f)
                {
                    ambientTimer = Random.Range(30f, 60f) * (1.3f - Awareness);
                    Say("amb" + Random.Range(0, NBStory.AmbientCount));
                }
            }

            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (Elapsed >= queue[i].at)
                {
                    var q = queue[i];
                    queue.RemoveAt(i);
                    Say(q.line);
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
                    AddLog(NBLoc.T("sys_power"));
                }
            }

            if (BusyTime > 0f)
            {
                BusyTime -= dt;
                if (BusyTime <= 0f) FinishBusy();
            }

            // input
            if (NBInput.Pressed(NBKey.F) && !TerminalOpen && CanUseLamp()) ToggleLamp();
            // leaving the laptop: E, Tab, Esc or the right mouse button all work, and the bottom hint says so
            if (TerminalOpen && (NBInput.Pressed(NBKey.Escape) || Input.GetMouseButtonDown(1))) { CloseTerminal(); TerminalClosedFrame = Time.frameCount; }
            else if (NBInput.Pressed(NBKey.E) || (TerminalOpen && NBInput.Pressed(NBKey.Tab)))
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
        /// The ~1 s warning before a blackout: lights sag and buzz, so a dark moment is never a surprise kill.
        public void Flicker(float seconds) { flickerLeft = seconds; flickerLevel = 0.55f; sfx.PlayOneShot(buzzClip, 0.35f); }
        public void ForceBlackout(float seconds) { flickerLeft = seconds; flickerLevel = 0f; sfx.PlayOneShot(buzzClip, 0.5f); }
        public void RobotSay(string line) { AddLog("UNIT-7: " + line); Notify(); }

        /// UNIT-7 says a localized line: text in the terminal plus its voice, if recorded.
        public void Say(string key, string textOverride = null)
        {
            AddLog("UNIT-7: " + (textOverride ?? NBLoc.T(key)));
            Notify();
            if (voice != null) voice.Speak(key, Awareness);
        }

        NBVoice voice;
        public NBVoice RobotVoice => voice;
        public Renderer ScreenRenderer => laptopScreenRenderer;

        /// Show a live feed (or anything) on the laptop screen; null puts the terminal back.
        public void SetScreenFeed(Texture t)
        {
            if (screenMat == null) return;
            var tex = t != null ? t : (Texture)Resources.Load<Texture2D>("NBTerminal_" + NBLoc.Code);
            if (screenMat.HasProperty("_BaseMap")) screenMat.SetTexture("_BaseMap", tex);
            if (screenMat.HasProperty("_EmissionMap")) screenMat.SetTexture("_EmissionMap", tex);
            if (screenMat.HasProperty("_EmissionColor")) screenMat.SetColor("_EmissionColor", t != null ? new Color(0.9f, 0.9f, 0.9f) : Color.white);
        }
        public void PlayHeart(float vol) { sfx.PlayOneShot(heartClip, vol); }
        public void PlayBeep() { sfx.PlayOneShot(NBRealAudio.Get("Beep") ?? beepClip, 0.6f); }
        public void PlayBuzz() { sfx.PlayOneShot(buzzClip, 0.7f); }
        public void PlayPowerDown() { sfx.PlayOneShot(powerDownClip, 0.9f); }
        public void Spike(float amount) { Flash = Mathf.Max(Flash, amount); Fear = Mathf.Max(Fear, amount); if (player != null && amount >= 0.5f) player.Punch(amount); }
        public void ForceCloseTerminal() { if (TerminalOpen) CloseTerminal(); }
        public void SetPower(float p) { Power = Mathf.Clamp01(p); }
        public void SetLamp(bool on) { LampOn = on && Power > 0f && !BreakerTripped && lampBrokenTime <= 0f; }
        public void AddAwareness(float d) { Awareness = Mathf.Clamp01(Awareness + d); }
        public void PlayClick() { sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip); }
        public void PlayClickSoft() { sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip, Random.Range(0.25f, 0.4f)); }

        void Notify()
        {
            if (!TerminalOpen) HasUnread = true;
            sfx.PlayOneShot(NBRealAudio.Get("Beep") ?? beepClip, 0.5f);
        }

        void ToggleLamp()
        {
            if (Power <= 0f || lampBrokenTime > 0f || BreakerTripped) { sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip); return; }
            LampOn = !LampOn;
            sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip, 1f);
        }

        void OpenTerminal()
        {
            TerminalOpen = true;
            HasUnread = false;
            if (player != null) { player.InputLocked = true; player.FocusOn(laptopScreen != null ? laptopScreen : laptop); }
            if (seatRoutine != null) StopCoroutine(seatRoutine);
            seatRoutine = StartCoroutine(SitAtDesk(true));
            sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip);
        }

        // Using the laptop: sit down on the desk stool, hands on the keys, view narrowed onto the screen.
        Coroutine seatRoutine; Vector3 seatFrom; float seatYawFrom; bool seated;
        System.Collections.IEnumerator SitAtDesk(bool sit)
        {
            if (player == null || laptop == null) yield break;
            var eng = NBEngineer.Instance;
            var stool = GameObject.Find("DeskStool");
            if (sit && !seated) { seatFrom = player.transform.position; seatYawFrom = player.Yaw; }
            Vector3 seat = stool != null ? new Vector3(stool.transform.position.x, seatFrom.y, stool.transform.position.z - 0.01f) : seatFrom;
            Vector3 a = player.transform.position, b = sit ? seat : seatFrom;
            float eyeA = player.EyeOffset, eyeB = sit ? -0.36f : 0f;
            float sitA = eng != null ? eng.Sit : 0f, sitB = sit ? 1f : 0f;
            if (sit) { player.SetCollision(false); seated = true; }
            player.Zoom = sit ? 1f : 0f;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.55f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                player.Teleport(Vector3.Lerp(a, b, k));
                player.EyeOffset = Mathf.Lerp(eyeA, eyeB, k);
                if (eng != null) eng.Sit = Mathf.Lerp(sitA, sitB, k);
                yield return null;
            }
            player.Teleport(b, sit ? (float?)null : seatYawFrom);
            player.EyeOffset = eyeB;
            if (eng != null) eng.Sit = sitB;
            if (!sit) { player.SetCollision(true); seated = false; }
            seatRoutine = null;
        }

        void CloseTerminal()
        {
            TerminalOpen = false;
            if (player != null) { player.InputLocked = false; player.ClearFocus(); }
            if (seatRoutine != null) StopCoroutine(seatRoutine);
            if (seated) seatRoutine = StartCoroutine(SitAtDesk(false));
        }

        void Answer(bool a)
        {
            if (Pending == null) return;
            var m = Pending;
            Pending = null;
            AddLog("> " + (a ? m.answerA : m.answerB));
            Awareness = Mathf.Clamp01(Awareness + (a ? m.deltaA : m.deltaB));
            queue.Add(new Queued { at = Elapsed + 1.8f, line = a ? m.replyAKey : m.replyBKey, special = a ? m.specialA : m.specialB });
            sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip);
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
                    AddLog(NBLoc.T("sys_lampover"));
                    break;
            }
        }

        void RunDiagnostics()
        {
            if (Power < diagnosticCost) { AddLog(NBLoc.T("sys_nopower")); return; }
            Power -= diagnosticCost;
            BusyTime = 3f; BusyLabel = NBLoc.T("busy_diag"); busyIsDiag = true;
            AddLog("> run diagnostics --calm");
            sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip);
        }

        void ResetMotors()
        {
            if (Power < resetMotorCost) { AddLog(NBLoc.T("sys_nopower")); return; }
            Power -= resetMotorCost;
            BusyTime = 2f; BusyLabel = NBLoc.T("busy_reset"); busyIsDiag = false;
            AddLog("> motors --reset --home");
            sfx.PlayOneShot(NBRealAudio.Get("KeyClick") ?? clickClip);
        }

        void FinishBusy()
        {
            if (busyIsDiag)
            {
                Awareness = Mathf.Clamp01(Awareness - 0.08f);
                AddLog(NBLoc.T("sys_diagok"));
                if (Awareness > 0.6f) Say("v_tickles");
            }
            else
            {
                if (robot != null) robot.ReturnToChair();
                AddLog(NBLoc.T("sys_home"));
                if (Awareness > 0.55f) Say("v_why");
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
            EndTitle = NBLoc.T("end_caught_t");
            EndText = NBLoc.T("end_caught_b", ClockText);
            hum.volume = 0f; room.volume = 0.1f;
        }

        void FinishNight()
        {
            if (TerminalOpen) CloseTerminal();
            State = GameState.Ending;
            EndTimer = 0f;
            if (player != null) player.InputLocked = true;
            if (NBStoryV1.Instance != null) { EndTitle = " "; EndText = ""; NBStoryV1.Instance.StartCoroutine(NBStoryV1.Instance.RunEnding()); return; }
            bool high = Awareness >= 0.6f;
            Ending = choseShutdown ? (high ? EndingKind.AccessDenied : EndingKind.JustAMachine) : (high ? EndingKind.Awake : EndingKind.Friends);
            if (cine != null && robot != null && player != null) StartCoroutine(cine.Ending(Ending));
            if (choseShutdown && !high)
            {
                EndTitle = NBLoc.T("end_jam_t");
                EndText = NBLoc.T("end_jam_b");
            }
            else if (choseShutdown && high)
            {
                EndTitle = NBLoc.T("end_ad_t");
                EndText = NBLoc.T("end_ad_b");
            }
            else if (!high)
            {
                EndTitle = NBLoc.T("end_fr_t");
                EndText = NBLoc.T("end_fr_b");
            }
            else
            {
                EndTitle = NBLoc.T("end_aw_t");
                EndText = NBLoc.T("end_aw_b");
            }
            if (!choseShutdown && !choseKeep) EndText += NBLoc.T("end_noanswer");
        }

        // ----- lights & atmosphere -----

        void UpdateLights(float dt)
        {
            float a = Awareness;
            if (flickerLeft > 0f) flickerLeft -= dt;
            else
            {
                flickerLevel = 1f;
                // rare and soft (photosensitivity + "disco" note): a short dip, never full strobing
                float chance = (State == GameState.Playing ? 0.008f + a * 0.03f : 0.004f) * dt;
                if (Random.value < chance)
                {
                    flickerLeft = Random.Range(0.08f, 0.25f);
                    flickerLevel = Random.Range(0.35f, 0.7f);
                    if (State == GameState.Playing) sfx.PlayOneShot(buzzClip, 0.25f);
                }
            }
            if (Flash > 0f) Flash = Mathf.MoveTowards(Flash, 0f, dt * 0.8f);
            float strobe = Flash > 0f ? Mathf.Lerp(0.45f, 1.1f, Mathf.PerlinNoise(Time.time * 6f, 0.3f)) : 1f;   // no per-frame strobe (photosensitivity)
            bool lampVisible = LampOn || State == GameState.Intro || (State == GameState.Ending && !choseShutdown);
            if (State == GameState.Caught) lampVisible = false;
            if (State == GameState.Ending && Ending == EndingKind.AccessDenied) lampVisible = false;
            if (CineLamp >= 0f) lampVisible = CineLamp > 0.5f;
            float lampF = (lampVisible ? 1f : 0f) * flickerLevel * strobe * LampDim;

            for (int i = 0; i < lampBase.Length; i++) if (lampLights[i] != null) lampLights[i].intensity = lampBase[i] * lampF;
            // never pitch black: with the lamp off a cool standby fill (the window, the laptop, the standby LEDs) keeps
            // the walls and its silhouette readable, at about half the normal level
            if (bounce != null)
            {
                float lit = Mathf.Clamp01(lampF);
                bounce.intensity = Mathf.Lerp(0.18f, 0.12f, lit);
                if (deskSpill != null) deskSpill.intensity = 0.15f * lit;
                bounce.color = Color.Lerp(new Color(0.82f, 0.85f, 0.9f), new Color(1f, 0.97f, 0.93f), lit);
            }
            for (int i = 0; i < roomFills.Count; i++) roomFills[i].intensity = roomFillBase[i] * Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(lampF));
            if (wallBounce != null) wallBounce.intensity = 1.6f * Mathf.Clamp01(lampF);
            for (int i = 0; i < flickerBase.Length; i++) if (flickerLights[i] != null) flickerLights[i].intensity = flickerBase[i] * flickerLevel;
            if (bulbMat != null && bulbMat.HasProperty("_EmissionColor")) bulbMat.SetColor("_EmissionColor", bulbEmission * Mathf.Max(0.02f, lampF));
            if (lampBeam != null) lampBeam.enabled = lampF > 0.1f;

            float screen = State == GameState.Caught ? 0f : (TerminalOpen ? 1.25f : 1f) * (0.92f + 0.08f * Mathf.PerlinNoise(Time.time * 7f, 0f));
            if (HasUnread) screen *= 0.75f + 0.5f * Mathf.Abs(Mathf.Sin(Time.time * 3f));
            if (laptopLight != null) laptopLight.intensity = laptopBase * screen;
            if (screenMat != null)
            {
                var c = Color.white * 0.5f * screen * (0.97f + 0.03f * Mathf.Sin(Time.time * 60f));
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
            // the fear grade is for short scare pulses only, never a sustained tint while you sit near him
            float fw = State == GameState.Caught ? 1f : Mathf.Clamp01(Flash + target * 0.12f);
            if (fearVolume != null) fearVolume.weight = Mathf.Lerp(fearVolume.weight, fw, dt * 3f);
            // lamp off: a faint cool fill so the room and his silhouette still read
            if (!NBLook.Active) RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, AmbientOverride.HasValue ? AmbientOverride.Value : LampOn ? new Color(0.055f, 0.055f, 0.055f) : new Color(0.035f, 0.036f, 0.04f), dt * 2f);
            duck = Mathf.MoveTowards(duck, DuckTarget, dt * (DuckTarget < duck ? 6f : 0.8f));   // drops fast, creeps back
            if (hum != null && State != GameState.Caught) hum.volume = (LampOn ? 0.028f + Awareness * 0.03f : 0.008f) * duck;
            if (room != null && State != GameState.Caught) room.volume = 0.035f * duck;
            if (hum != null) hum.pitch = 1f + (flickerLeft > 0f ? -0.08f : 0f);
        }
    }
}
