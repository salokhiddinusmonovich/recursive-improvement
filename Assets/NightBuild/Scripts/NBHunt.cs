using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace NightBuild
{
    /// The hunt: UNIT-7 gets up and comes for you. The one rule: it can't move while you look at it.
    /// Look away (or let the lights blink) and it runs at you. If it reaches you, it eats the camera.
    public class NBHunt : MonoBehaviour
    {
        /// The hunt replaces the seated story. Start the game with -nbOldStory to get the old one back.
        public static bool On = true;
        public static bool NoIntro = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbNoIntro") >= 0;
        public static bool Auto;          // offscreen test: the run plays itself
        public static NBHunt Instance { get; private set; }
        /// Set by the settings "Kalibrlash" row: run the camera setup again (also mid-hunt).
        public static bool RecalibRequest;

        NBNightManager night; NBPlayer player; NBRobot robot;
        NBHunter hunter; NBInstGame game; NBSoundtrack snd;
        string objective, hint; float hintAlpha;
        bool headphones; float hpAlpha; Texture2D hpIcon, black;
        public bool Dead { get; set; }
        public bool Escaped { get; private set; }
        public string DeathText { get; set; }
        GUIStyle sBig, sSmall, sObj;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Args()
        {
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-nbOldStory") On = false;
        }

        void Awake() { Instance = this; }

        public static void Begin(NBNightManager n)
        {
            var go = new GameObject("NBHunt");
            var h = go.AddComponent<NBHunt>();
            h.night = n; h.player = n.player; h.robot = n.robot;
            h.StartCoroutine(h.Run());
        }

        IEnumerator Run()
        {
            NBStorySimple.On = false;
            NBPlayer.ActionControls = true;
            night.InCutscene = true;
            player.InputLocked = true;
            robot.Scripted = true;
            robot.SnapTo(0);
            if (NBDoor.Instance != null && NBDoor.Instance.Root != null) NBDoor.Instance.Root.gameObject.SetActive(false);   // the doorway stands open

            // 1. (headphones + photosensitivity now live as one line in the menu: no black text screen before the game)
            headphones = false;
            if (false)
            for (float t = 0; t < 4.5f; t += Time.deltaTime) { hpAlpha = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((4.5f - t) / 0.5f); if (!Auto && t > 1f && (NBInput.Pressed(NBKey.Space) || NBInput.Pressed(NBKey.Enter))) break; yield return null; }
            headphones = false;

            // 2. the camera: optional, local only. Close your eyes and it moves.
            yield return CameraSetup();

            // 3. the revival: you bring it to life piece by piece (power, eye, arm, voice), then the lights die
            bool intro = !NoIntro && NBInstGame.Present && FindFirstObjectByType<NBCinematics>() != null;
            if (intro)
            {
                var cine = FindFirstObjectByType<NBCinematics>();
                NBStorySimple.On = true; NBStorySimple.IntroOnly = true; NBStorySimple.Auto = Auto || NBStorySimple.Auto;   // -nbStory set it already: keep it
                night.InCutscene = false; player.InputLocked = false;
                Debug.Log("NBHUNT intro start");
                yield return cine.SimpleStory();
                Debug.Log("NBHUNT intro done");
                NBStorySimple.On = false;
                night.InCutscene = true; player.InputLocked = true;
            }
            // 2. it wakes: the lamp stutters, it gets up and its head finds you
            var body = robot.Body;
            if (!intro) {
            Vector3 rh = robot.HeadPos;
            player.FocusOn(robot.Body.head, 3f);
            yield return new WaitForSeconds(1.2f);
            night.ForceBlackout(0.25f);
            yield return new WaitForSeconds(0.6f);
            robot.PlayServo(0.9f);
            if (!NBRobotSkin.TryPlay(robot, "StandUp_Jerky", 2.2f)) body.ApplyPose(NBPose.Stand, 1f);
            yield return new WaitForSeconds(2.3f);
            NBRobotSkin.TryStop(robot);
            body.ApplyPose(NBPose.Stand, 1f);
            player.ClearFocus();
            }

            // 3. go
            hunter = robot.gameObject.AddComponent<NBHunter>();
            hunter.Init(this, night, player, robot);
            snd = NBSoundtrack.Ensure(player, robot);
            night.InCutscene = false;
            player.InputLocked = false;
            game = NBInstGame.Present ? gameObject.AddComponent<NBInstGame>() : null;
            if (game != null) { game.Init(this, player); hunter.EnableBrain(); }
            if (NBSave.Pending != null && NBSave.Pending.id != null && NBSave.Pending.id.StartsWith("street_")) { NBSave.Pending = null; NBFinale.Begin(); }
            NBSave.SessionStart = Time.unscaledTime;
            NBSave.Checkpoint("hunt_start");
            if (intro && game != null) { body.ApplyPose(NBPose.Stand, 1f); hunter.ResetTo(game.FarPatrol(player.transform.position)); }
            // no floating first-person fist: the torch beam is the only sign of your hands
            if (NBEngineer.Instance != null) foreach (var er in NBEngineer.Instance.GetComponentsInChildren<Renderer>(true)) er.enabled = false;
            objective = game != null ? game.Objective() : NBLoc.T("h_obj_door");
            hint = NBLoc.T("h_rule"); hintAlpha = 1f;
            StartCoroutine(Blinks());
            StartCoroutine(ControlsHint());
            hunter.Active = true;

            // the way out (until the facility is built: the workshop door)
            Vector3 door = NBRoom.Outside;
            while (!Escaped)
            {
                if (game != null)
                {
                    objective = game.Objective();
                    if (game.Done) Escaped = true;
                }
                else if (!Dead && !night.InCutscene)
                {
                    Vector3 p = player.transform.position; p.y = 0;
                    if (Vector3.Distance(p, new Vector3(door.x, 0, door.z)) < 1.0f) Escaped = true;
                }
                yield return null;
            }
            hunter.Active = false;
            player.InputLocked = true;
            objective = null;
            yield return new WaitForSeconds(0.3f);
            DeathText = null;
            if (game != null && NBFinale.StreetAvailable) NBFinale.Begin();   // out of the gate, onto the night street
            else night.EndStory(NBLoc.T("h_escaped"), NBLoc.T("tbc"));
        }

        // ---------------- webcam blink mode ----------------
        int camStage;              // 0 off, 1 asking, 2 calibrating, 3 result
        string camNote; float camNoteT; string camToast; float camToastT;
        public static bool BlinkMode => NBBlink.Enabled && NBBlink.Calibrated && NBBlink.Available;

        public static bool WebcamPref { get => PlayerPrefs.GetInt("nb_webcam_v2", 0) == 1; set { PlayerPrefs.SetInt("nb_webcam_v2", value ? 1 : 0); PlayerPrefs.Save(); } }
        // skipping only counts once Enter has been released since this screen opened (a held Enter from the menu skipped calibration)
        bool skipArmed;
        bool SkipPressed() { if (Auto) return false; if (Input.GetKey(KeyCode.Escape)) return true; if (!NBInput.Held(NBKey.Enter)) skipArmed = true; return skipArmed && NBInput.SkipHold(); }
        bool camBusy;

        IEnumerator CameraSetup()
        {
            camBusy = true; skipArmed = false;
            try { var e = CameraSetupInner(); while (e.MoveNext()) yield return e.Current; }
            finally { camBusy = false; }
        }
        IEnumerator CameraSetupInner()
        {
            camStage = 1;
            int pick = 0;
            // the webcam is OFF unless switched on in settings (SOZLAMALAR -> KAMERA); no prompt every run
            if (Auto) { yield return new WaitForSeconds(1.2f); pick = 3; }   // offscreen test: synthetic eyes, no real camera
            else pick = WebcamPref ? 1 : 2;
            if (pick == 2) { camStage = 0; yield break; }
            camStage = 2;
            bool ok = false;
            if (pick == 3)
            {
                // synthetic calibration: 2.5 s of open eyes
                NBBlink.Enabled = true;   // the flag only: no tracker, no camera
                StartCoroutine(SyntheticEyes());
                yield return NBBlink.Calibrate(2f, r => ok = r);
            }
            else
            {
                NBBlink.SetEnabled(true);
                float w = 0f;
                camNote = "KAMERA ULANMOQDA…  (o'tkazib yuborish: ESC)";
                bool skip = false;
                while (!NBBlink.Available && string.IsNullOrEmpty(NBBlink.LastError) && w < 6f && !skip) { w += Time.deltaTime; skip = SkipPressed(); yield return null; }
                if (!NBBlink.Available && !skip)
                {
                    // the usual cause on Linux/Windows: Zoom/Telegram/browser already holds the camera
                    camNote = "KAMERA BOSHQA DASTUR BILAN BAND — uni yoping yoki kamerasiz o'ynang";
                    Debug.Log("NBHUNT camera busy/missing: " + NBBlink.LastError);
                    camStage = 3; NBBlink.SetEnabled(false);
                    for (float t2 = 0; t2 < 3.5f && !SkipPressed(); t2 += Time.deltaTime) yield return null;
                    camStage = 0; yield break;
                }
                // wait until the face is actually held for a second (the camera's auto-exposure needs a moment), then calibrate
                float held = 0f; w = 0f;
                while (!skip && NBBlink.Available && w < 15f && held < 1f) { w += Time.deltaTime; skip = SkipPressed(); held = NBBlink.FaceTracked ? held + Time.deltaTime : 0f; camNote = (held > 0f ? "KAMERA: ULANDI" : "KAMERA: YUZ TOPILMADI — kameraga qarang") + "   (ENTER bosib turing — kamerasiz)"; yield return null; }
                if (!skip && NBBlink.Available && held >= 1f) yield return NBBlink.Calibrate(2.5f, r => ok = r, 12f);
            }
            if (ok && pick != 3)
            {
                // prove it works before play (guide 1.5): blink 3 times with a live bar; then look at chat for 2 s
                int b0 = NBBlink.TotalBlinks, got = 0; bool glasses = false;
                for (float t3 = 0; t3 < 7f && got < 3 && !SkipPressed(); t3 += Time.deltaTime)
                {
                    if (Input.GetKeyDown(KeyCode.G)) { glasses = !glasses; NBBlink.Core.CloseFraction = glasses ? 0.55f : 0.60f; NBBlink.Core.MaxCloseSpeedSeconds = glasses ? 0.2f : 0.15f; }
                    got = NBBlink.TotalBlinks - b0;
                    int bar = Mathf.RoundToInt(NBBlink.EyeOpen01 * 20f);
                    camNote = $"3 MARTA PIRPIRATING:  {new string('●', got)}{new string('○', 3 - got)}\nko'z  [{new string('|', bar)}{new string('.', 20 - bar)}]   [G] ko'zoynak: {(glasses ? "HA" : "YO'Q")}   (ENTER bosib turing — o'tkazish)";
                    yield return null;
                }
                Debug.Log($"NBHUNT calib blinks {got}/3 glasses={glasses}");
                int b1 = NBBlink.TotalBlinks;
                for (float t4 = 0; t4 < 2.5f && !SkipPressed(); t4 += Time.deltaTime) { camNote = "Endi CHATGA / ikkinchi ekranga 2 soniya qarang…"; yield return null; }
                if (NBBlink.TotalBlinks - b1 > 0) { NBBlink.Core.CloseFraction -= 0.05f; Debug.Log("NBHUNT calib: look-away read as blink -> sensitivity down"); }
            }
            camStage = 3;
            // say WHY, never a generic "not found" when the camera is actually working
            string why = ok ? NBLoc.T("h_cam_ok")
                : skipArmed && NBInput.Held(NBKey.Enter) ? "Kalibrlash o'tkazib yuborildi — kamerasiz o'ynaymiz. (Sozlamalar → KAMERA → Kalibrlash)"
                : !NBBlink.Available ? "Kamera ulanmagan yoki band (boshqa dastur ishlatyapti). Uni yoping."
                : !NBBlink.FaceTracked ? "Kamera ishlayapti, lekin yuz ko'rinmadi — yorug'likni yoqing, kameraga qarang."
                : "Kalibrlash muvaffaqiyatsiz — yuzni 3 soniya to'g'ri tuting.";
            camNote = why;
            if (!ok) NBBlink.SetEnabled(false);
            Debug.Log($"NBHUNT camera ok={ok} err={NBBlink.LastError} avail={NBBlink.Available} face={NBBlink.FaceTracked} reason='{why}'");
            // the result is a short toast over the game (never a blocking screen); retry lives in Sozlamalar -> KAMERA -> Kalibrlash
            camStage = 0; camToast = camNote; camToastT = Time.unscaledTime + 2.5f;
        }

        /// Offscreen test eyes: open, then (when the test asks) closed for a while.
        public static float SynthClosedUntil = -1f;
        IEnumerator SyntheticEyes()
        {
            double t = 0;
            while (true)
            {
                t += Time.deltaTime;
                float ear = Time.time < SynthClosedUntil ? 0.08f : 0.30f + Random.Range(-0.01f, 0.01f);
                NBBlink.FeedSyntheticEAR(ear, t);
                yield return null;
            }
        }

        /// The lights blink now and then: for that moment you can't see it, and it moves.
        IEnumerator Blinks()
        {
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(18f, 34f));
                if (Dead || night.InCutscene) continue;
                // fair: never when it's already close (that would be a free kill), always telegraphed by ~1 s of buzz/crackle first
                if (robot != null && Vector3.Distance(robot.transform.position, player.transform.position) < 5f) continue;
                NBSoundtrack.Play2D("Ambience/nb_os_lamp_flicker_0" + Random.Range(1, 4), 0.55f);
                night.Flicker(1.0f);
                yield return new WaitForSeconds(1.0f);
                if (Dead || night.InCutscene || (robot != null && Vector3.Distance(robot.transform.position, player.transform.position) < 5f)) continue;
                float bl = Random.Range(0.18f, 0.45f);
                night.ForceBlackout(bl);
            }
        }

        IEnumerator ControlsHint()
        {
            // contextual prompts, each once, at the moment it matters (instead of one 9 s control sheet)
            yield return Hint("WASD — yurish   ·   E — olish / ishlatish", 4f);
            bool torch = false, seen = false, run = false, lean = false; float t0 = Time.time;
            while (!(torch && seen && run && lean))
            {
                if (!Dead && !night.InCutscene)
                {
                    if (!torch && Time.time - t0 > 15f) { torch = true; yield return Hint("F — fonar", 3.5f); }
                    else if (!seen && hunter != null && hunter.Seen) { seen = true; yield return Hint("Qarab tursangiz — u qotadi.  Orqaga yurish sekin, qoqilasiz", 5f); }
                    else if (!run && hunter != null && hunter.State == "chase") { run = true; yield return Hint("Shift — yugurish   ·   shkafga yashiring: E", 4f); }
                    else if (!lean && Time.time - t0 > 90f) { lean = true; yield return Hint("Z / X — burchakdan mo'ralash   ·   Ctrl — engashish", 4f); }
                }
                yield return null;
            }
        }

        IEnumerator Hint(string text, float dur)
        {
            hint = text;
            for (float t = 0; t < dur; t += Time.deltaTime) { hintAlpha = Mathf.Clamp01(t / 0.4f) * Mathf.Clamp01((dur - t) / 0.8f); yield return null; }
            hint = null;
        }

        /// After a death: back to the start, it goes back to the far corner.
        public IEnumerator Respawn()
        {
            yield return new WaitForSeconds(0.2f);
            player.ClearFocus(); player.Roll = 0f;
            if (NBBrain.Instance != null) NBBrain.Instance.OnPlayerDied();
            if (game != null)
            {
                game.ForceUnhide();
                player.Teleport(game.Checkpoint, null, 0f);
                hunter.ResetTo(game.FarPoint(game.Checkpoint));
            }
            else
            {
                hunter.ResetTo(new Vector3(-2.0f, 0f, -2.4f));   // the far back corner
                player.Teleport(new Vector3(-0.6f, 0f, 1.6f), 160f, 0f);
            }
            Dead = false; DeathText = null;
            night.InCutscene = false;
            player.InputLocked = false;
        }

        void Update()
        {
            if (Dead && DeathText != null && (NBInputX.Pressed(NBAct.Interact) || Auto && deadFor > 2.5f)) { DeathText = null; StartCoroutine(Respawn()); }
            // turned on / recalibrate from the settings: start the camera now, no restart needed
            if (RecalibRequest && !camBusy && !NBMenu.Paused) { RecalibRequest = false; if (WebcamPref) StartCoroutine(CameraSetup()); }
            deadFor = Dead ? deadFor + Time.deltaTime : 0f;
        }
        float deadFor;

        float eyeFlash;
        void OnGUI()
        {
            float W = Screen.width, H = Screen.height, k = H / 1080f;
            if (sBig == null)
            {
                sBig = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = true };
                sSmall = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                sObj = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft };
                black = new Texture2D(1, 1); black.SetPixel(0, 0, Color.black); black.Apply();
            }
            sBig.fontSize = Mathf.RoundToInt(54 * k); sSmall.fontSize = Mathf.RoundToInt(24 * k); sObj.fontSize = Mathf.RoundToInt(22 * k);
            // eye icon (guide 1.6): the player always sees that the game noticed a blink, or that the face is lost
            if (BlinkMode && camStage == 0)
            {
                if (NBBlink.EyesClosed) eyeFlash = 0.35f; else eyeFlash = Mathf.Max(0f, eyeFlash - Time.unscaledDeltaTime);
                string ic = !NBBlink.FaceTracked ? "( ? )" : eyeFlash > 0f ? "( — )" : "( ● )";
                var prev = GUI.color;
                GUI.color = !NBBlink.FaceTracked ? new Color(0.6f, 0.6f, 0.6f, 0.7f) : eyeFlash > 0f ? new Color(1f, 0.35f, 0.3f, 0.95f) : new Color(0.85f, 0.9f, 0.85f, 0.6f);
                GUI.Label(new Rect(W - 140 * k, 20 * k, 120 * k, 40 * k), ic, sSmall);
                GUI.color = prev;
            }
            if (camStage == 0 && camToast != null && Time.unscaledTime < camToastT)
            {
                float th = sSmall.CalcHeight(new GUIContent(camToast), W * 0.6f) + 16;
                GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(new Rect(W * 0.2f, H * 0.82f, W * 0.6f, th), black); GUI.color = Color.white;
                sSmall.normal.textColor = new Color(0.92f, 0.9f, 0.86f);
                GUI.Label(new Rect(W * 0.2f + 8, H * 0.82f + 8, W * 0.6f - 16, th - 16), camToast, sSmall);
            }
            if (camStage > 0)
            {
                GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, W, H), black); GUI.color = Color.white;
                sBig.normal.textColor = new Color(0.92f, 0.9f, 0.86f); sSmall.normal.textColor = new Color(0.75f, 0.75f, 0.72f);
                if (camStage == 1)
                {
                    GUI.Label(new Rect(W * 0.1f, H * 0.3f, W * 0.8f, 140 * k), NBLoc.T("h_cam_q"), sBig);
                    GUI.Label(new Rect(W * 0.15f, H * 0.5f, W * 0.7f, 40 * k), NBLoc.T("h_cam_private"), sSmall);
                    sSmall.normal.textColor = new Color(0.95f, 0.93f, 0.88f);
                    GUI.Label(new Rect(W * 0.15f, H * 0.6f, W * 0.7f, 40 * k), NBLoc.T("h_cam_keys"), sSmall);
                }
                else if (camStage == 2)
                {
                    GUI.Label(new Rect(W * 0.1f, H * 0.36f, W * 0.8f, 80 * k), NBLoc.T("h_cam_cal"), sBig);
                    // live indicator: face found (dot) and how open the eyes are (bar)
                    GUI.color = NBBlink.FaceTracked ? new Color(0.3f, 0.9f, 0.4f) : new Color(0.9f, 0.3f, 0.2f);
                    GUI.DrawTexture(new Rect(W / 2 - 160 * k, H * 0.52f, 14 * k, 14 * k), Texture2D.whiteTexture);
                    GUI.color = new Color(1, 1, 1, 0.2f); GUI.DrawTexture(new Rect(W / 2 - 130 * k, H * 0.52f + 4 * k, 290 * k, 6 * k), Texture2D.whiteTexture);
                    GUI.color = new Color(0.9f, 0.88f, 0.82f); GUI.DrawTexture(new Rect(W / 2 - 130 * k, H * 0.52f + 4 * k, 290 * k * Mathf.Clamp01(NBBlink.EyeOpen01), 6 * k), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    if (!string.IsNullOrEmpty(camNote)) GUI.Label(new Rect(W * 0.1f, H * 0.6f, W * 0.8f, sBig.CalcHeight(new GUIContent(camNote), W * 0.8f) + 8), camNote, sBig);
                    GUI.Label(new Rect(W * 0.1f, H * 0.9f, W * 0.8f, 40 * k), "ESC — kamerasiz o'ynash", sSmall);
                }
                else GUI.Label(new Rect(W * 0.1f, H * 0.4f, W * 0.8f, sBig.CalcHeight(new GUIContent(camNote ?? ""), W * 0.8f) + 8), camNote, sBig);
                return;
            }
            if (headphones)
            {
                GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, W, H), black);
                GUI.color = new Color(1, 1, 1, hpAlpha);
                if (hpIcon == null) hpIcon = HeadphoneIcon();
                float s = 180 * k; GUI.DrawTexture(new Rect(W / 2 - s / 2, H * 0.3f, s, s), hpIcon);
                sBig.normal.textColor = new Color(0.92f, 0.9f, 0.86f, hpAlpha);
                GUI.Label(new Rect(0, H * 0.3f + s + 20 * k, W, 70 * k), NBLoc.T("h_headphones"), sBig);
                sSmall.normal.textColor = new Color(0.7f, 0.7f, 0.68f, hpAlpha);
                GUI.Label(new Rect(W * 0.2f, H * 0.3f + s + 95 * k, W * 0.6f, 40 * k), NBLoc.T("h_headphones2"), sSmall);
                sSmall.normal.textColor = new Color(0.62f, 0.5f, 0.42f, hpAlpha);
                GUI.Label(new Rect(W * 0.12f, H - 90 * k, W * 0.76f, 60 * k), "Diqqat: o'yinda chiroqlar miltillaydi va qorong'i lahzalar bor. Fotosezgirlik (epilepsiya) bo'lsa, ehtiyot bo'ling.", sSmall);
                GUI.color = Color.white;
                return;
            }
            if (Dead)
            {
                GUI.color = Color.black; GUI.DrawTexture(new Rect(0, 0, W, H), black); GUI.color = Color.white;
                if (DeathText != null)
                {
                    // styled death screen: a thin red rule, the line, what you kept, one useful tip
                    float fa = Mathf.Clamp01(deadFor / 0.8f);
                    GUI.color = new Color(0.45f, 0.03f, 0.02f, 0.9f * fa); GUI.DrawTexture(new Rect(W * 0.3f, H * 0.36f, W * 0.4f, 2 * k), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(W * 0.3f, H * 0.5f, W * 0.4f, 2 * k), Texture2D.whiteTexture); GUI.color = Color.white;
                    sBig.normal.textColor = new Color(0.78f, 0.1f, 0.07f, fa);
                    GUI.Label(new Rect(0, H * 0.38f, W, 80 * k), DeathText, sBig);
                    sSmall.normal.textColor = new Color(0.62f, 0.6f, 0.56f, fa);
                    int kept = game != null ? game.Inserted + game.Fuses : 0;
                    string[] tips = { "U faqat siz qaramaganingizda yuradi.", "Orqaga yurish sekin — burilib yuguring, keyin qarang.", "Chiroq o'chishidan oldin g'uvillaydi: shu payt unga qarang.", "Shkafda R ni bosib nafasni ushlang — u eshitadi." };
                    string tip = tips[NBBrain.Deaths % tips.Length];
                    GUI.Label(new Rect(0, H * 0.53f, W, 34 * k), (game != null ? "Saqlagichlar saqlanib qoldi: " + kept + "/3   ·   " : "") + tip, sSmall);
                    sSmall.normal.textColor = new Color(0.85f, 0.84f, 0.8f, fa * (0.6f + 0.4f * Mathf.Sin(Time.time * 3f)));
                    GUI.Label(new Rect(0, H * 0.6f, W, 40 * k), NBLoc.T("h_retry"), sSmall);
                }
                return;
            }
            // your eyes close: the picture goes dark with them
            if (BlinkMode && NBBlink.EyeOpen01 < 0.95f)
            {
                GUI.color = new Color(0, 0, 0, Mathf.Clamp01((1f - NBBlink.EyeOpen01) * 1.1f)); GUI.DrawTexture(new Rect(0, 0, W, H), black); GUI.color = Color.white;
            }
            if (night == null || night.InCutscene) return;
            float m = Mathf.Max(W, H) * 0.03f;
            if (BlinkMode)
            {
                GUI.color = new Color(1, 1, 1, NBBlink.FaceTracked ? 0.5f : 0.15f);
                GUI.DrawTexture(new Rect(W - m - 18 * k, m, 18 * k, 10 * k), Texture2D.whiteTexture);   // camera on
                GUI.color = Color.white;
            }
            if (!string.IsNullOrEmpty(objective))
            {
                sObj.normal.textColor = new Color(0, 0, 0, 0.7f); GUI.Label(new Rect(m + 2, m + 2, W * 0.6f, 34 * k), "— " + objective, sObj);
                sObj.normal.textColor = new Color(0.92f, 0.9f, 0.85f, 0.9f); GUI.Label(new Rect(m, m, W * 0.6f, 34 * k), "— " + objective, sObj);
            }
            if (game != null && !string.IsNullOrEmpty(game.Prompt))
            {
                sSmall.normal.textColor = new Color(0, 0, 0, 0.7f); GUI.Label(new Rect(W * 0.3f + 2, H * 0.62f + 2, W * 0.4f, 40 * k), game.Prompt, sSmall);
                sSmall.normal.textColor = new Color(0.95f, 0.93f, 0.88f); GUI.Label(new Rect(W * 0.3f, H * 0.62f, W * 0.4f, 40 * k), game.Prompt, sSmall);
            }
            if (!string.IsNullOrEmpty(hint) && hintAlpha > 0.01f)
            {
                sSmall.normal.textColor = new Color(0, 0, 0, 0.7f * hintAlpha); GUI.Label(new Rect(W * 0.15f + 2, H * 0.78f + 2, W * 0.7f, 70 * k), hint, sSmall);
                sSmall.normal.textColor = new Color(0.95f, 0.93f, 0.88f, hintAlpha); GUI.Label(new Rect(W * 0.15f, H * 0.78f, W * 0.7f, 70 * k), hint, sSmall);
            }
            // stamina: a thin bar, only when not full
            if (player != null && player.Stamina < 0.99f)
            {
                float bw = 220 * k, bh = 4 * k;
                GUI.color = new Color(1, 1, 1, 0.15f); GUI.DrawTexture(new Rect(W / 2 - bw / 2, H - 60 * k, bw, bh), Texture2D.whiteTexture);
                GUI.color = new Color(0.9f, 0.88f, 0.82f, 0.55f); GUI.DrawTexture(new Rect(W / 2 - bw / 2, H - 60 * k, bw * player.Stamina, bh), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
        }

        /// A headphone icon drawn in code: the band and two cups.
        static Texture2D HeadphoneIcon()
        {
            const int N = 256; var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                float a = 0f;
                float r = Mathf.Sqrt(u * u + (v + 0.05f) * (v + 0.05f));
                if (v > -0.1f && Mathf.Abs(r - 0.7f) < 0.06f) a = 1f;                       // band
                foreach (float cx in new[] { -0.68f, 0.68f })
                {
                    float dx = (u - cx) / 0.2f, dy = (v + 0.35f) / 0.33f;
                    if (dx * dx + dy * dy < 1f) a = 1f;                                          // cups
                }
                byte b = (byte)(a * 235);
                px[y * N + x] = new Color32(235, 232, 225, b);
            }
            t.SetPixels32(px); t.Apply(); return t;
        }
    }

    /// UNIT-7 on the hunt. Frozen solid while you can see it; when you can't, it closes in fast, stop-motion and loud.
    public class NBHunter : MonoBehaviour
    {
        public static NBHunter Current { get; private set; }
        public bool Active { get; set; }
        public bool Seen { get; private set; }
        public bool Moving { get; private set; }
        public string State { get; private set; } = "stalk";

        NBHunt hunt; NBNightManager night; NBPlayer player; NBRobot robot; NBRobotAnims anims;
        Vector3 lastKnown; float lastKnownT = -99f, stepTimer, stepDist, phase, creakT, pathT;
        readonly List<Vector3> path = new List<Vector3>(); int pathI;
        static int kills; bool killing, skinLoco, mocap; NBMotionPlayer motion; string prevState = ""; float roarUntil, lastRoar = -99f;
        NBRobotSkin skinCache;
        public const float MaxSpeed = 4.8f;   // player sprint 4.4: threatening, but good routing escapes it
        public float runSpeed = 3.9f, walkSpeed = 1.6f, nearSpeed = 2.8f;
        float unseenFor, unseenFor0, grace; bool wasClosed;
        // "it is alive": the first-presence beat, twitches while watched, a movement log for the tests
        float telegraphT = 4f, buildingT = 25f;
        float huntT, twitchT = 3f, presenceDone, distLog, seenLogT, unseenLogT, lastMin; bool presence;
        public const float FreezeRange = 22f;   // beyond this you can't really read it: it keeps walking

        /// No limb inside a wall: if its body (a 0.35 m capsule) touches a wall where it froze, slide it out along the floor.
        void ClearWalls()
        {
            Vector3 p = robot.transform.position;
            Vector3 a = p + Vector3.up * 0.4f, b = p + Vector3.up * 1.6f;
            Vector3 push = Vector3.zero;
            foreach (var c in Physics.OverlapCapsule(a, b, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(robot.transform) || c.attachedRigidbody != null) continue;
                var cs = c.bounds.size; if (cs.x < 1.2f && cs.z < 1.2f && cs.y < 1.2f) continue;   // only walls / big furniture
                Vector3 mid = new Vector3(p.x, Mathf.Clamp(c.bounds.center.y, a.y, b.y), p.z);
                Vector3 cp = c.ClosestPoint(mid); Vector3 dv = mid - cp; dv.y = 0f;
                float dist = dv.magnitude;
                if (dist < 0.35f) push += (dist > 1e-4f ? dv / dist : (p - c.bounds.center).normalized) * (0.36f - dist);
            }
            push.y = 0f;
            if (push.sqrMagnitude < 1e-6f) return;
            Vector3 np = p + push;
            if (NavMesh.SamplePosition(np, out var nh, 0.5f, NavMesh.AllAreas)) np = nh.position;
            robot.transform.position = np;
            Debug.Log($"NBHUNT freeze clear walls {push.magnitude:0.00}");
        }

        /// Opening a locker: it stands at the door, the door creaks open a crack, it looks in... and either drags you out or leaves.
        void PeekStep(Transform locker)
        {
            var front = locker.Find("Front");
            Vector3 at = front != null ? front.position : locker.position;
            Vector3 dir = locker.position - robot.transform.position; dir.y = 0;
            if (Flat(robot.transform.position, at) > 0.3f) robot.transform.position = Vector3.MoveTowards(robot.transform.position, new Vector3(at.x, robot.transform.position.y, at.z), Time.deltaTime * 1.2f);
            if (dir.sqrMagnitude > 1e-4f) robot.transform.rotation = Quaternion.Slerp(robot.transform.rotation, Quaternion.LookRotation(dir.normalized), 0.2f);
            var door = locker.Find("Door");
            peekAnimT += Time.deltaTime;
            if (door != null) door.localRotation = Quaternion.Euler(0, -Mathf.Lerp(0f, 35f, Mathf.Clamp01(peekAnimT / 1.2f)), 0);
            if (peekAnimT < 0.05f && NBSoundtrack.Instance != null) NBSoundtrack.Play3D(NBSoundtrack.Clip("Recorded/nb_rec_hinge_metal_01"), locker.position + Vector3.up, 0.9f, 1f, 15f, 1f);
            int res = brain.PeekResult();
            if (res == 0) return;
            peekAnimT = 0f;
            if (res > 0)
            {
                NBInstGame.Instance.LeaveLocker();
                if (NBSoundtrack.Instance != null) NBSoundtrack.Instance.Screamer(0.05f);
                StartCoroutine(Kill());
            }
            else if (door != null) door.localRotation = Quaternion.identity;
        }

        /// The moment your eyes shut it is suddenly a step or two closer.
        void BlinkJump(Vector3 me, Vector3 you, float d)
        {
            if (d < 1.4f) return;
            Vector3 to = NextWaypoint(me, you);
            Vector3 dir = to - me; dir.y = 0; if (dir.sqrMagnitude < 1e-4f) return;
            float jump = Mathf.Min(Random.Range(0.9f, 1.5f), d - 1.1f);   // guide: <= 1.5 m per blink, and it stops 1.1 m short
            Vector3 np = me + dir.normalized * jump;
            if (NavMesh.SamplePosition(np, out var hit, 0.8f, NavMesh.AllAreas)) np = hit.position;
            robot.transform.position = np;
            robot.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            if (motion != null) { motion.Play("stalk"); motion.Frozen = true; }
            if (anims != null) anims.StareAtPlayer(false, 1f);
            NBHuntAudio.Spatial(NBAudio.Servo(), robot.HeadPos, 0.35f, 1.4f);
            Debug.Log($"NBHUNT blinkjump {jump:0.00} d={d:0.0}");
        }

        public void Init(NBHunt h, NBNightManager n, NBPlayer p, NBRobot r)
        {
            hunt = h; night = n; player = p; robot = r; anims = NBRobotAnims.Instance; Current = this;
            motion = gameObject.AddComponent<NBMotionPlayer>(); motion.body = r.Body; motion.stepFps = 11f;
            if (NBMotion.Load() == null) { Destroy(motion); motion = null; }
            var sk0 = r.GetComponentInChildren<NBRobotSkin>();
            skinLoco = sk0 != null && sk0.HasClip("Chase_Run") && sk0.HasClip("Walk_Stalk");   // the v4 model's own takes first
            mocap = motion != null && NBMotion.Load().Get("run_zombie") != null && NBMotion.Load().Get("walk_zombie") != null;
            if (mocap) skinLoco = false;   // the Mixamo mocap (local pack) beats the sculpted takes: heavy, human weight + the servo layer on top
            if (skinLoco && motion != null) { Destroy(motion); motion = null; }
            Debug.Log("NBHUNT locomotion " + (skinLoco ? "UNIT7 takes" : mocap ? "Mixamo mocap" : motion != null ? "Quaternius" : "procedural"));
            lastKnown = p.transform.position; lastKnownT = Time.time;
        }
        public void EnableBrain() { if (brain == null && NBInstGame.Instance != null) { brain = gameObject.AddComponent<NBBrain>(); brain.Init(player, robot); Debug.Log("NBHUNT brain on"); } }
        NBBrain brain; float peekAnimT;
        int blinkGrace; float lastLosT = -99f;

        public void ResetTo(Vector3 feet)
        {
            grace = 2.5f; huntT = 0f; presence = false;
            var tri = NavMesh.CalculateTriangulation();
            bool onMesh = NavMesh.SamplePosition(feet, out var _om, 0.5f, NavMesh.AllAreas);
            Debug.Log($"NBHUNT reset at {feet} onNavMesh={onMesh} navTris={tri.indices.Length / 3}");
            killing = false; Seen = false; Moving = false; path.Clear();
            robot.transform.position = feet;
            robot.Body.ApplyPose(NBPose.Stand, 1f);
            if (jaw != null) { Destroy(jaw.root.gameObject); jaw = null; }
            if (eyeGlow != null) Destroy(eyeGlow.gameObject);
        }

        static Vector3 Flatten(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

        /// About 25 s in: let the player know it is up and walking. If you can't see it, it slips to a spot 12-18 m behind you
        /// in line with the corridor, and you hear its steel feet and a door-like clank there.
        void FirstPresence(Vector3 me, Vector3 you)
        {
            Vector3 back = -player.transform.forward; back.y = 0f; back.Normalize();
            if (!Seen)
            {
                for (int i = 0; i < 12; i++)
                {
                    Vector3 c = you + Quaternion.Euler(0, Random.Range(-50f, 50f), 0) * back * Random.Range(12f, 18f);
                    if (!NavMesh.SamplePosition(c, out var h, 2f, NavMesh.AllAreas)) continue;
                    if (Mathf.Abs(h.position.y - you.y) > 1.5f) continue;
                    var pth = new NavMeshPath();
                    if (!NavMesh.CalculatePath(you, h.position, NavMesh.AllAreas, pth) || pth.status != NavMeshPathStatus.PathComplete) continue;
                    robot.transform.position = h.position;
                    robot.transform.rotation = Quaternion.LookRotation(Flatten(you - h.position), Vector3.up);
                    NBBrain.Hear(you, 40f, "presence");
                    Debug.Log($"NBHUNT presence ambush at {Flat(h.position, you):0.0}m behind");
                    break;
                }
            }
            Vector3 at = robot.transform.position + Vector3.up;
            if (NBStingers.Instance != null && NBStingers.Instance.metalStep != null)
            {
                NBHuntAudio.Spatial(NBStingers.Instance.metalStep, at, 1f, 0.8f, 30f);
                NBHuntAudio.Spatial(NBStingers.Instance.metalStep, at, 0.9f, 0.9f, 30f);
            }
            NBHuntAudio.Spatial(NBAudio.Servo(), at, 0.8f, 0.7f);
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }

        void Update()
        {
            if (!Active || killing || hunt.Dead || night.InCutscene) return;
            float dt = Time.deltaTime;
            if (grace > 0f) { grace -= dt; return; }
            Vector3 me = robot.transform.position, you = player.transform.position;
            float d = Flat(me, you);

            // fair rule: truly seen (line of sight) freezes it at ANY range. A blink (not a long close) does not unfreeze it:
            // the blink buys it ONE authored jump (<= 1.5 m, never into a kill), nothing else
            bool losNow = robot.IsSeenByPlayer();
            bool blinking = NBHunt.BlinkMode && NBBlink.EyesClosed;
            Seen = losNow && (!blinking || !NBBlink.EyesClosedLong);
            if (losNow && !blinking) { if (Time.time - lastLosT > 10f) { blinkGrace = 1; Debug.Log("NBHUNT encounter: 1 grace blink"); } lastLosT = Time.time; }
            huntT += dt;
            if (Seen) seenLogT += dt; else unseenLogT += dt;
            if (huntT - lastMin >= 60f)
            {
                Debug.Log($"NBHUNT minute {Mathf.RoundToInt(huntT / 60f)}: moved={distLog:0.0}m seen={seenLogT:0}s unseen={unseenLogT:0}s state={State}");
                lastMin = huntT; distLog = 0f; seenLogT = unseenLogT = 0f;
            }
            // the building itself: a groan, a pipe knock, a far thud, on random timers
            buildingT -= dt;
            if (buildingT <= 0f)
            {
                buildingT = Random.Range(35f, 80f);
                string[] kinds = { "Ambience/nb_os_building_groan_", "Ambience/nb_os_pipe_knock_", "Ambience/nb_os_distant_thud_" };
                int k = Random.Range(0, 3);
                var bc = NBSoundtrack.Pick(kinds[k], k == 0 ? 4 : 3);
                if (bc != null) NBSoundtrack.Play3D(bc, you + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(8f, 18f) + Vector3.up * 2f, 0.5f, 1f, 40f, 4f);
            }
            if (!presence && huntT > 24f) { presence = true; FirstPresence(me, you); me = robot.transform.position; d = Flat(me, you); }
            if (brain != null) brain.Sense(dt, me, you, d, Seen);
            if (NBHunt.BlinkMode && NBBlink.EyesClosed && !wasClosed)
            {
                if (blinkGrace > 0 && losNow) { blinkGrace--; NBHuntAudio.Spatial(NBAudio.Servo(), robot.HeadPos, 0.25f, 0.8f); Debug.Log("NBHUNT grace blink (no move)"); }
                else { if (brain != null) brain.OnBlink(); BlinkJump(me, you, d); }
            }
            wasClosed = NBHunt.BlinkMode && NBBlink.EyesClosed;
            if (skinCache == null) skinCache = robot.GetComponentInChildren<NBRobotSkin>();   // perf: cached, not searched every frame
            var skin = skinCache;
            if (!Seen) unseenFor0 = unseenFor + dt;
            unseenFor = Seen ? 0f : unseenFor + dt;
            if (!Seen && unseenFor < (brain != null ? brain.ReactionDelay : 0.22f)) return;   // a beat of reaction before it goes (shorter as it gets bolder)
            if (Seen)
            {
                // the rule: dead still and dead silent while you look
                if (Moving)
                {
                    Moving = false; if (skin != null) skin.FreezePlanted(); Debug.Log($"NBHUNT freeze d={d:0.0}");
                    ClearWalls();
                    var st = NBSoundtrack.Instance;
                    if (st != null)
                    {
                        st.RobotFreeze(robot.HeadPos);
                        if (d < 3.2f && unseenFor0 > 1.2f) st.Screamer(0.12f);   // you turn round and it is right there
                    }
                }
                if (NBSoundtrack.Instance != null) NBSoundtrack.Instance.RobotServo(robot.transform, false);
                if (motion != null) motion.Frozen = true;
                // watched, it is still not dead: its head keeps finding you, and now and then a servo ticks
                if (anims != null) anims.StareAtPlayer(false, 0.5f);
                twitchT -= dt;
                if (twitchT <= 0f)
                {
                    twitchT = Random.Range(3.5f, 7f);
                    var tw = NBSoundtrack.Pick("Robot/nb_robot_twitch_", 4);
                    if (tw != null) NBSoundtrack.Play3D(tw, robot.HeadPos, 0.55f, Random.Range(0.95f, 1.05f), 18f, 1f);
                    else NBHuntAudio.Spatial(NBAudio.Servo(), robot.HeadPos, 0.3f, Random.Range(1.2f, 1.6f));
                    robot.transform.rotation = Quaternion.Slerp(robot.transform.rotation, Quaternion.LookRotation(Flatten(you - me), Vector3.up), 0.12f);
                    Debug.Log($"NBHUNT watched twitch d={d:0.0}");
                }
                return;
            }

            float speed;
            bool hidden;
            if (brain != null)
            {
                brain.Think(dt, me, you, d);
                hidden = NBInstGame.Instance != null && NBInstGame.Instance.Hidden;
                lastKnown = brain.Target; State = brain.State.ToString().ToLowerInvariant(); speed = Mathf.Min(brain.Speed, MaxSpeed);
                if (brain.State == NBBrain.S.Peek && brain.PeekLocker != null) { PeekStep(brain.PeekLocker); return; }
                if (brain.Hold)
                {
                    if (Moving) { Moving = false; var sk1 = skinCache; if (sk1 != null) sk1.Speed = 0.0001f; }
                    // standing still unseen: it is never dead still - an idle with servo twitches, or it looks around when it is searching
                    if (mocap && motion != null)
                    {
                        motion.Frozen = false;
                        bool srch = State == "search" || State == "investigate";
                        string ic = srch && NBMotion.Load().Get("search") != null ? "search" : NBMotion.Load().Get("idle_zombie2") != null ? "idle_zombie2" : "idle_zombie";
                        motion.Play(ic, srch ? 0.9f : 1f);
                        motion.servoWeight = 0.85f;
                    }
                    if (NBSoundtrack.Instance != null) NBSoundtrack.Instance.RobotServo(robot.transform, false);
                    if (anims != null) anims.StareAtPlayer(false, 0.7f);
                    if (d < 0.95f && !hidden) StartCoroutine(Kill());
                    return;
                }
            }
            else
            {
                // where are you? it always knows roughly; noise and line of sight make it exact
                Vector3 head = robot.HeadPos, eye = player.cam.transform.position;
                bool los = !Physics.Linecast(head, eye, ~(1 << 2), QueryTriggerInteraction.Ignore);
                var g = NBInstGame.Instance;
                hidden = g != null && g.Hidden;
                if (hidden) los = false;
                if (!hidden && (los || player.Noise * 18f > d || d < 4f)) { lastKnown = you; lastKnownT = Time.time; }
                if (g != null)
                {
                    // a big building: lose you for long enough and it goes back to walking its rounds
                    if (Time.time - lastKnownT > 14f || Flat(me, lastKnown) < 0.8f && !los) { lastKnown = Random.value < 0.4f && !hidden ? you : g.RandomPatrol(); lastKnownT = Time.time - 4f; }
                }
                else if (Time.time - lastKnownT > 10f) { lastKnown = you + Random.insideUnitSphere * 3f; lastKnownT = Time.time; }   // it drifts toward you anyway
                State = los ? "chase" : "hunt";

                    speed = State == "chase" ? (d > 5f ? runSpeed : nearSpeed) : walkSpeed * 1.6f;
            }
            if (!Moving) { Moving = true; Debug.Log($"NBHUNT move d={d:0.0} {State}"); }
            // chase start (style guide 5.7): a 0.75 s roar, then the run; head stays on you
            if (State == "chase" && prevState != "chase" && mocap && Time.time - lastRoar > 20f && d > 4f)
            {
                lastRoar = Time.time; roarUntil = Time.time + 0.75f;
                motion.Frozen = false; motion.Play("roar", 1.0f, false); motion.servoWeight = 0.6f;
                if (robot != null) robot.PlayServo(1f);
                Debug.Log("NBHUNT roar");
            }
            prevState = State;
            if (Time.time < roarUntil) { if (anims != null) anims.StareAtPlayer(false, 0.9f); return; }
            // audio telegraphs: close and searching, you hear it breathe through its vents; now and then its arm drags along the wall
            telegraphT -= dt;
            if (telegraphT <= 0f)
            {
                telegraphT = Random.Range(3f, 6f);
                bool searching = State == "search" || State == "investigate" || State == "peek";
                if (searching && d < 7f) { var bc = NBSoundtrack.Pick("Robot/nb_robot_breath_close_", 3); if (bc != null) NBSoundtrack.Play3D(bc, robot.HeadPos, 0.6f, Random.Range(0.95f, 1.05f), 10f, 1f); }
                else if (d < 16f && Random.value < 0.35f) { var sc = NBSoundtrack.Pick("Robot/nb_robot_scrape_wall_", 3); if (sc != null) NBSoundtrack.Play3D(sc, robot.transform.position + Vector3.up, 0.5f, 1f, 22f, 2f); }
            }

            // stop-motion: it only updates every few frames, so it jumps from pose to pose
            stepTimer += dt;
            if (stepTimer < 0.06f) return;
            float sdt = stepTimer; stepTimer = 0f;
            Vector3 to = NextWaypoint(me, lastKnown);
            Vector3 dir = to - me; dir.y = 0f;
            if (dir.sqrMagnitude > 1e-4f)
            {
                dir.Normalize();
                robot.transform.rotation = Quaternion.Slerp(robot.transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 0.5f);
                float stepLen = Mathf.Min(speed * sdt, Mathf.Max(0f, d - 0.6f));
                Vector3 np = me + dir * stepLen;
                if (NavMesh.SamplePosition(np, out var hit, 0.6f, NavMesh.AllAreas)) np.y = hit.position.y; else np.y = me.y;
                robot.transform.position = np;
                phase += sdt * speed * 5.5f;
                stepDist += stepLen; distLog += stepLen;
            }
            if (skinLoco)
            {
                // stride matched to the agent's real ground speed, measured from the take's own planted foot
                var skm = skinCache;
                if (skm != null) { if (speed > 3.2f) skm.LoopMatched("Chase_Run", speed); else skm.LoopMatched("Walk_Stalk", speed); }
                else if (speed > 3.2f) NBRobotSkin.TryLoop(robot, "Chase_Run", speed / 2.25f);
                else NBRobotSkin.TryLoop(robot, "Walk_Stalk", Mathf.Clamp(speed / 0.9f, 0.8f, 2.4f));
                if (anims != null) anims.StareAtPlayer(false, 0.7f);
            }
            else if (motion != null)
            {
                motion.Frozen = false;
                if (mocap)
                {
                    // stride matched to the ground speed from the clip's own root speed (Animator speed = agent speed / clip speed)
                    string cn = speed > 3.2f ? "run_zombie" : d < 6f ? "sneak" : "walk_zombie";
                    var mc = NBMotion.Load().Get(cn) ?? NBMotion.Load().Get("walk_zombie");
                    float rs = mc.rootSpeed > 0.3f ? mc.rootSpeed : (speed > 3.2f ? 3.6f : 1.0f);
                    motion.Play(mc.name, Mathf.Clamp(speed / rs, 0.6f, 1.6f));
                    motion.servoWeight = speed > 3.2f ? 0.6f : 0.8f;
                }
                else if (speed > 3.2f) motion.Play("run", speed / 4.5f); else motion.Play("stalk", Mathf.Clamp(speed / 0.9f, 0.8f, 2.6f));
                if (anims != null) anims.StareAtPlayer(false, 0.7f);
            }
            else if (anims != null) { anims.Gait(phase, false); anims.StareAtPlayer(false, 0.7f); }
            if (stepDist > 0.6f)
            {
                stepDist = 0f;
                float near = Mathf.Clamp01(1f - d / 12f);
                if (NBSoundtrack.Instance != null) NBSoundtrack.Instance.RobotStep(robot.transform.position, speed > 3.2f, Mathf.Lerp(0.6f, 1f, near));
                else if (NBStingers.Instance != null) NBHuntAudio.Spatial(NBStingers.Instance.metalStep, robot.transform.position, Mathf.Lerp(0.55f, 1f, near), Random.Range(0.85f, 1.1f), 26f);
                if (d < 6f) player.Shake(Mathf.Lerp(0.04f, 0.22f, 1f - d / 6f));
            }
            creakT -= sdt;
            if (creakT <= 0f)
            {
                creakT = Random.Range(1.0f, 2.4f);
                if (NBSoundtrack.Instance != null) NBSoundtrack.Play3D(NBSoundtrack.Pick("Robot/nb_robot_servo_short_", 4), robot.HeadPos, 0.5f, Random.Range(0.9f, 1.1f), 30f, 2f);
                else NBHuntAudio.Spatial(NBAudio.Servo(), robot.HeadPos, 0.45f, Random.Range(0.8f, 1.3f));
            }
            if (NBSoundtrack.Instance != null) NBSoundtrack.Instance.RobotServo(robot.transform, true);
            if (d < 0.95f && !hidden) StartCoroutine(Kill());
        }

        Vector3 NextWaypoint(Vector3 from, Vector3 target)
        {
            pathT -= Time.deltaTime + 0.06f;
            if (pathT <= 0f || pathI >= path.Count)
            {
                pathT = 0.4f; path.Clear(); pathI = 0;
                var np = new NavMeshPath();
                if (NavMesh.CalculatePath(from, target, NavMesh.AllAreas, np) && np.corners.Length > 1)
                    for (int i = 1; i < np.corners.Length; i++) path.Add(np.corners[i]);
                else path.Add(NBRoom.Clamp(target));
            }
            while (pathI < path.Count - 1 && Flat(from, path[pathI]) < 0.25f) pathI++;
            return path[Mathf.Min(pathI, path.Count - 1)];
        }

        // ---------------- the kill: it grabs you and eats the lens ----------------
        class Jaw { public Transform root, hinge; public Light glow; }
        Jaw jaw; Light eyeGlow;

        /// Moves the whole robot so its real head sits `dist` in front of the camera at eye height
        /// (the attack take rears up and drops low; this keeps the face, not the skull-top, in frame).
        void HoldHead(Transform head, float dist)
        {
            if (head == null) return;
            var c = player.cam.transform;
            Vector3 f = c.forward; f.y = 0; f.Normalize();
            Vector3 want = c.position + f * dist - Vector3.up * 0.04f;
            robot.transform.position += (want - head.position) * 0.45f;
        }

        void Track(Transform head, ref float yaw, ref float pitch)
        {
            if (head == null) return;
            var e = Quaternion.LookRotation(head.position - Vector3.up * 0.05f - player.cam.transform.position).eulerAngles;
            yaw = player.Yaw + Mathf.DeltaAngle(player.Yaw, e.y); pitch = Mathf.DeltaAngle(0, e.x);
        }

        Jaw BuildJaw(Vector3 headPos, Vector3 face, Vector3 right)
        {
            var j = new Jaw();
            var steel = NBMat.Lit(new Color(0.42f, 0.42f, 0.44f), 0.85f, 0.45f);
            var dark = NBMat.Lit(new Color(0.02f, 0.015f, 0.015f), 0f, 0.1f);
            var gum = NBMat.Lit(new Color(0.12f, 0.03f, 0.03f), 0.2f, 0.4f);
            j.root = new GameObject("KillJaw").transform;
            Vector3 rc = robot.transform.position; rc.y = headPos.y - 0.2f;      // centred on the body: the head control sits off to one side
            j.root.position = rc + face * 0.13f;
            j.root.rotation = Quaternion.LookRotation(face, Vector3.up);
            j.root.SetParent(robot.Body.head, true);
            j.root.localScale = Vector3.one * 1.35f;
            Transform Box(string n, Transform p, Vector3 lp, Vector3 sc, Material m)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.name = n;
                g.transform.SetParent(p, false); g.transform.localPosition = lp; g.transform.localScale = sc;
                g.GetComponent<Renderer>().sharedMaterial = m; return g.transform;
            }
            // the throat behind the mouth, the upper teeth fixed, the lower jaw on a hinge
            Box("Throat", j.root, new Vector3(0, -0.02f, -0.05f), new Vector3(0.12f, 0.1f, 0.06f), dark);
            Box("UpperGum", j.root, new Vector3(0, 0.012f, 0.0f), new Vector3(0.14f, 0.016f, 0.09f), gum);
            for (int i = 0; i < 7; i++) Box("UTooth" + i, j.root, new Vector3(-0.06f + i * 0.02f, -0.006f, 0.035f), new Vector3(0.012f, 0.026f, 0.012f), steel);
            j.hinge = new GameObject("JawHinge").transform; j.hinge.SetParent(j.root, false); j.hinge.localPosition = new Vector3(0, 0, -0.04f);
            Box("JawPlate", j.hinge, new Vector3(0, -0.012f, 0.05f), new Vector3(0.14f, 0.02f, 0.1f), steel);
            Box("LowerGum", j.hinge, new Vector3(0, 0.002f, 0.05f), new Vector3(0.12f, 0.012f, 0.085f), gum);
            Box("JawSideL", j.hinge, new Vector3(-0.072f, -0.005f, 0.04f), new Vector3(0.008f, 0.04f, 0.1f), steel);
            Box("JawSideR", j.hinge, new Vector3(0.072f, -0.005f, 0.04f), new Vector3(0.008f, 0.04f, 0.1f), steel);
            for (int i = 0; i < 7; i++) Box("LTooth" + i, j.hinge, new Vector3(-0.06f + i * 0.02f, 0.016f, 0.085f), new Vector3(0.012f, 0.024f, 0.012f), steel);
            Box("PistonL", j.hinge, new Vector3(-0.075f, 0.01f, 0.0f), new Vector3(0.012f, 0.05f, 0.012f), steel);
            Box("PistonR", j.hinge, new Vector3(0.075f, 0.01f, 0.0f), new Vector3(0.012f, 0.05f, 0.012f), steel);
            j.glow = new GameObject("MouthGlow").AddComponent<Light>();
            j.glow.transform.SetParent(j.root, false); j.glow.transform.localPosition = new Vector3(0, -0.02f, -0.02f);
            j.glow.type = LightType.Point; j.glow.color = new Color(1f, 0.12f, 0.06f); j.glow.range = 0.6f; j.glow.intensity = 0f;
            return j;
        }

        /// The kill, built from the reference breakdown (ATTACK_AND_CORRIDOR_REFS.md), 1.5 s in all:
        /// 0.25 s of dead silence -> the camera snaps to it (0.12 s ease-out) -> its eye lens on the camera axis 0.55 m away,
        /// always at eye level -> the jaw unhinges, the arms grab, the camera is lifted ~15 cm and pulled in ->
        /// the lunge lands on the sting with a 0.15 s hard shake -> a hard cut to black, then "U SENI TUTDI".
        IEnumerator Kill()
        {
            killing = true; Active = true;
            night.InCutscene = true;
            player.InputLocked = true;
            player.ClearFocus();
            var cam = player.cam;
            float oldNear = cam.nearClipPlane; cam.nearClipPlane = 0.03f;
            Vector3 eye = cam.transform.position;
            Vector3 toR = robot.HeadPos - eye; toR.y = 0f;
            bool behind = Vector3.Angle(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up), toR) > 100f;
            Debug.Log("NBHUNT kill " + (behind ? "behind" : "front"));

            // 1) silence: everything drops out for a beat
            NBHuntAudio.Duck(0.0f, 0.05f);
            if (NBSoundtrack.Instance != null) NBSoundtrack.Instance.AfterDeath();
            Vector3 face = -toR.normalized;                               // from the robot toward the player
            var skin = robot.GetComponentInChildren<NBRobotSkin>(); if (skin != null) { skin.StopClip(); skin.Speed = 1f; }
            if (motion != null) motion.Stop();
            robot.Body.ApplyPose(NBPose.Stand, 1f);
            robot.transform.rotation = Quaternion.LookRotation(face, Vector3.up);
            Transform headT = skin != null && skin.jawBone != null ? skin.jawBone.parent : robot.Body.head;
            // the kill mark: its eye on the camera axis, 0.55 m away, at eye height
            Vector3 flatFwd = Vector3.ProjectOnPlane(-face, Vector3.up).normalized;
            void Place(float dist, Vector3 camPos)
            {
                Vector3 want = camPos + flatFwd * dist;
                Vector3 hp = headT != null ? headT.position : robot.HeadPos;
                robot.transform.position += want - hp;
            }
            Place(0.55f, eye);
            yield return new WaitForSeconds(0.25f);

            // 2) the snap: the camera whips onto its face (ease-out 0.12 s; 0.2 s if it came from behind)
            float yaw0 = player.Yaw, pitch0 = player.Pitch;
            float yaw1 = yaw0 + Mathf.DeltaAngle(yaw0, Quaternion.LookRotation(flatFwd).eulerAngles.y), pitch1 = 0f;
            float snap = behind ? 0.2f : 0.12f;
            Vector3 feet0 = player.transform.position;
            bool take = skin != null && skin.HasClip("Attack_JawOpen") && skin.PlayClip("Attack_JawOpen", 1.15f, true);
            if (skin != null) { skin.FaceTarget = eye; skin.FaceWeight = 1f; }
            jaw = null;   // review item 10: no procedural blade jaw (read as an umbrella); only the model's own jaw take
            eyeGlow = new GameObject("EyeFlare").AddComponent<Light>();
            eyeGlow.type = LightType.Point; eyeGlow.color = new Color(1f, 0.08f, 0.04f); eyeGlow.range = 0.6f; eyeGlow.intensity = 0f;
            if (headT != null) { eyeGlow.transform.SetParent(headT, false); eyeGlow.transform.localPosition = Vector3.zero; }
            NBSoundtrack.Play3D(NBSoundtrack.Clip("Robot/nb_robot_servo_short_02"), robot.HeadPos, 1f, 1.2f, 10f, 0.5f);
            var b = robot.Body;
            for (float t = 0; t < snap; t += Time.deltaTime)
            {
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / snap), 3f);
                player.Teleport(feet0, Mathf.Lerp(yaw0, yaw1, k), Mathf.Lerp(pitch0, pitch1, k));
                Place(0.55f, cam.transform.position);
                yield return null;
            }

            // 3) FNAF-style fast scare (ANIMATRONIC_STYLE_GUIDE 4): a 0.13 s lunge to 0.50 m, then a hold that never keeps still
            //    (30 Hz jitter +-0.8 cm / +-3 deg, roll swings 12-28 deg every 0.25-0.45 s, jaw chatter 3/s, eye flare),
            //    a 0.08 s strike, hard cut. First death 1.9 s; repeats a short 1 s version. Never closer than 0.40 m.
            kills++;
            float hold = kills <= 1 ? 1.67f : 0.75f;
            if (NBSoundtrack.Instance != null) { NBSoundtrack.Instance.Kill(); NBSoundtrack.Play3D(NBSoundtrack.Clip("Robot/nb_robot_jaw_open"), robot.HeadPos, 1f, 1f, 10f, 1f); }
            else NBHuntAudio.PlayKill();
            robot.PlayGlitch(0.6f); night.Spike(1f);
            float fov0 = cam.fieldOfView;
            void Arms(float a)
            {
                b.shoulderL.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -70f, a), 0, Mathf.Lerp(-3f, -38f, a));
                b.shoulderR.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -70f, a), 0, Mathf.Lerp(3f, 38f, a));
                b.elbowL.localRotation = Quaternion.Euler(Mathf.Lerp(0, -70f, a), 0, 0);
                b.elbowR.localRotation = Quaternion.Euler(Mathf.Lerp(0, -70f, a), 0, 0);
            }
            // the robot's head sits 6 cm above the camera, pitched down: the low FNAF angle
            Vector3 Up(Vector3 c) => c + Vector3.up * 0.06f;
            for (float t = 0; t < 0.13f; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / 0.13f), e = u * u;   // ease-in: it HITS the pose
                Place(Mathf.Lerp(0.95f, 0.50f, e), Up(cam.transform.position));
                Arms(e); cam.fieldOfView = Mathf.Lerp(fov0, fov0 - 6f, e);
                eyeGlow.intensity = Mathf.Lerp(1.2f, 3.5f, u);
                if (skin != null) skin.FaceTarget = cam.transform.position;
                yield return null;
            }
            player.Shake(0.7f);
            float roll = 0f, rollTo = Random.Range(12f, 28f) * (Random.value < 0.5f ? -1f : 1f), rollNext = Random.Range(0.25f, 0.45f), jit = 0f;
            Vector3 jp = Vector3.zero; Vector3 jr = Vector3.zero;
            for (float t = 0; t < hold; t += Time.deltaTime)
            {
                // roll swing: a new target every 0.25-0.45 s, reached in 0.06 s
                rollNext -= Time.deltaTime;
                if (rollNext <= 0f) { rollNext = Random.Range(0.25f, 0.45f); rollTo = Random.Range(12f, 28f) * -Mathf.Sign(rollTo); robot.PlayServo(0.6f); }
                roll = Mathf.MoveTowards(roll, rollTo, Time.deltaTime * Mathf.Abs(rollTo) / 0.06f * 2f);
                // 30 Hz sample-and-hold jitter
                jit -= Time.deltaTime;
                if (jit <= 0f) { jit = 1f / 30f; jp = Random.insideUnitSphere * 0.008f; jr = new Vector3(Random.Range(-3f, 3f), Random.Range(-3f, 3f), Random.Range(-3f, 3f)); }
                Place(0.50f, Up(cam.transform.position) + jp);
                robot.transform.rotation = Quaternion.AngleAxis(roll, flatFwd) * Quaternion.Euler(jr) * Quaternion.LookRotation(face, Vector3.up);
                Place(0.50f, Up(cam.transform.position) + jp);
                // jaw chatter: 3 snaps a second (the eye flare pulses with it)
                float chat = Mathf.Repeat(t * 3f, 1f);
                if (skin != null && skin.jawBone != null) skin.JawExtra = chat < 0.15f ? -18f : 0f;
                eyeGlow.intensity = 3.5f + (chat < 0.15f ? 1.5f : 0f);
                player.Shake(Mathf.Lerp(0.7f, 0.5f, t / hold));
                if (skin != null) skin.FaceTarget = cam.transform.position;
                yield return null;
            }
            // the strike: 0.08 s, to 0.40 m (no closer: no white blow-out), the lens narrows
            for (float t = 0; t < 0.08f; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / 0.08f);
                Place(Mathf.Lerp(0.50f, 0.40f, u), Up(cam.transform.position));
                cam.fieldOfView = Mathf.Lerp(fov0 - 6f, fov0 - 12f, u);
                eyeGlow.intensity = 4.5f;
                yield return null;
            }
            if (skin != null) skin.JawExtra = 0f;
            cam.fieldOfView = fov0;
            Debug.Log($"NBHUNT fast scare {(kills <= 1 ? "full 1.9 s" : "short 1 s")} (death {kills})");
            player.Punch(1f);

            // 5) hard cut to black, inside 0.2 s of the hit
            hunt.Dead = true;
            Debug.Log("NBHUNT kill cut");
            if (skin != null) skin.FaceTarget = null;
            cam.nearClipPlane = oldNear;
            player.Roll = 0f;
            yield return new WaitForSeconds(0.9f);
            NBHuntAudio.Unduck(1.5f);
            hunt.DeathText = NBLoc.T("h_caught");
        }
    }

    /// The big stings (made in code), 3D placement, and ducking everything else under them.
    public static class NBHuntAudio
    {
        const int Rate = 44100;
        static AudioClip kill;
        static readonly Dictionary<AudioSource, float> ducked = new Dictionary<AudioSource, float>();
        static AudioSource src;

        public static AudioSource Spatial(AudioClip c, Vector3 pos, float vol, float pitch = 1f, float maxDist = 20f)
        {
            if (c == null) return null;
            var a = new GameObject("sfx3d_" + c.name).AddComponent<AudioSource>();
            a.transform.position = pos; a.clip = c; a.volume = vol; a.pitch = pitch;
            a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = 0.7f; a.maxDistance = maxDist;
            a.dopplerLevel = 0f; a.spread = 25f; a.Play();
            Object.Destroy(a.gameObject, c.length / Mathf.Max(0.1f, pitch) + 0.1f);
            return a;
        }

        /// Everything playing drops to `level` in `seconds`: the near-silence before a hit.
        public static void Duck(float level, float seconds)
        {
            foreach (var a in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            {
                if (a == null || a == src) continue;
                if (!ducked.ContainsKey(a)) ducked[a] = a.volume;
                a.volume = ducked[a] * level;
            }
        }

        public static void Unduck(float seconds)
        {
            foreach (var kv in ducked) if (kv.Key != null) kv.Key.volume = kv.Value;
            ducked.Clear();
        }

        public static void PlayKill()
        {
            if (kill == null) kill = MakeKill();
            if (src == null) { var go = new GameObject("NBStingSrc"); Object.DontDestroyOnLoad(go); src = go.AddComponent<AudioSource>(); src.spatialBlend = 0f; src.priority = 0; src.ignoreListenerPause = true; }
            src.PlayOneShot(kill, 1f);
        }

        /// Metal screech + jaw servo + crunch + low boom, then a ringing tail. Stereo, peak -1 dBFS.
        public static AudioClip MakeKill()
        {
            float len = 2.2f; int n = (int)(len * Rate);
            var L = new float[n]; var R = new float[n];
            var rnd = new System.Random(31);
            float N() => (float)(rnd.NextDouble() * 2 - 1);
            float ph1 = 0, ph2 = 0, ph3 = 0, boomPh = 0, lpL = 0, lpR = 0, bpA = 0, bpB = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                // screech: two detuned saws sweeping down through a resonant band, heavily clipped
                float f1 = Mathf.Lerp(3200f, 900f, Mathf.Clamp01(t / 0.9f)) * (1f + 0.03f * Mathf.Sin(t * 230f));
                ph1 += f1 / Rate; ph2 += f1 * 1.013f / Rate;
                float saw = (Mathf.Repeat(ph1, 1f) * 2f - 1f) + (Mathf.Repeat(ph2, 1f) * 2f - 1f);
                float nz = N();
                bpA += (nz - bpA) * 0.5f; bpB += (bpA - bpB) * 0.08f;
                float scr = (float)System.Math.Tanh((saw * 0.7f + (bpA - bpB) * 1.4f) * 3f) * Mathf.Exp(-t * 2.2f) * Mathf.Clamp01(t * 300f);
                // jaw servo: a fast buzzing whine in the first 0.25 s
                ph3 += Mathf.Lerp(900f, 220f, Mathf.Clamp01(t / 0.25f)) / Rate;
                float servo = t < 0.3f ? Mathf.Sign(Mathf.Sin(ph3 * 6.283f)) * 0.5f * (1f - t / 0.3f) : 0f;
                // crunch: noise bursts
                float crunch = 0f;
                foreach (float h in new[] { 0.0f, 0.05f, 0.11f, 0.19f }) if (t > h) crunch += nz * Mathf.Exp(-(t - h) * 70f);
                // boom: a sine dropping 70 -> 38 Hz
                boomPh += Mathf.Lerp(70f, 38f, Mathf.Clamp01(t / 0.6f)) / Rate;
                float boom = Mathf.Sin(boomPh * 6.283f) * Mathf.Exp(-t * 2.6f) * Mathf.Clamp01(t * 200f);
                // ringing tail: inharmonic partials
                float ring = (Mathf.Sin(t * 6.283f * 1187f) * 0.5f + Mathf.Sin(t * 6.283f * 1733f) * 0.35f + Mathf.Sin(t * 6.283f * 2611f) * 0.2f) * Mathf.Exp(-t * 2.2f) * Mathf.Clamp01((t - 0.15f) * 10f);
                float mono = scr * 0.55f + servo * 0.35f + crunch * 0.6f + boom * 0.9f + ring * 0.18f;
                // width: decorrelated noise/screech on each side
                lpL += (N() - lpL) * 0.3f; lpR += (N() - lpR) * 0.3f;
                L[i] = mono + scr * 0.1f * lpL; R[i] = mono + scr * 0.1f * lpR;
            }
            float peak = 1e-5f; double sum = 0;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(L[i]), Mathf.Abs(R[i]));
            float g = 0.891f / peak;   // -1 dBFS
            var data = new float[n * 2];
            for (int i = 0; i < n; i++) { data[i * 2] = L[i] * g; data[i * 2 + 1] = R[i] * g; sum += (double)data[i * 2] * data[i * 2]; }
            int first = Mathf.Min(n, (int)(0.6f * Rate)); double s06 = 0;
            for (int i = 0; i < first; i++) s06 += (double)data[i * 2] * data[i * 2];
            Debug.Log($"NBSTING kill peak={20f * Mathf.Log10(0.891f):0.0} dBFS rms(all)={10 * System.Math.Log10(sum / n):0.0} dBFS rms(first 0.6s)={10 * System.Math.Log10(s06 / first):0.0} dBFS");
            var c = AudioClip.Create("nb_kill", n, 2, Rate, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
