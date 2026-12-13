using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// Language pick (first launch), main menu over the dark hero corner, settings, credits and the Esc pause menu.
    public class NBMenu : MonoBehaviour
    {
        public static NBMenu Instance { get; private set; }
        public static bool Paused { get; private set; }
        public static float VoiceVolume = 1f;

        enum Screen_ { Lang, Main, Settings, Credits, None }
        Screen_ screen;
        bool settingsFromPause;
        NBNightManager night;
        Font mono;
        Texture2D white;
        AudioSource ui;
        AudioClip tick;
        string lastHover;

        // backdrop camera drift
        Vector3 startPos; float startYaw; bool haveStart;
        float fade;            // 0 clear .. 1 black
        float playT = -1f;     // time since Play was pressed
        float headT;           // robot glance timer
        float menuT, eye0; bool eyeSaved;

        void Awake()
        {
            Instance = this;
            VoiceVolume = PlayerPrefs.GetFloat("nb_voice", 1f);
            AudioListener.volume = PlayerPrefs.GetFloat("nb_master", 0.9f);
            screen = NBLoc.LoadSaved() ? Screen_.Main : Screen_.Lang;
            Debug.Log("NB: language " + NBLoc.Code);
            fade = 1f;
        }

        void Start()
        {
            night = NBNightManager.Instance;
            mono = Resources.Load<Font>("NBMono");
            white = Texture2D.whiteTexture;
            ui = gameObject.AddComponent<AudioSource>(); ui.spatialBlend = 0f; ui.volume = 0.25f;
            tick = NBAudio.KeyClick();
            ApplyBrightness();
            var p = night != null ? night.player : null;
            if (p != null)
            {
                p.mouseSensitivity = PlayerPrefs.GetFloat("nb_sens", p.mouseSensitivity);
                startPos = p.transform.position; startYaw = p.Yaw; haveStart = true;
            }
        }

        bool InMenu => night != null && night.State == NBNightManager.GameState.Intro;

        void Update()
        {
            if (night == null) { night = NBNightManager.Instance; if (night == null) return; }
            float dt = Time.unscaledDeltaTime;
            if (InMenu)
            {
                menuT += dt;
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                if (playT < 0f) fade = Mathf.MoveTowards(fade, 0f, dt * 0.5f);
                Backdrop(dt);
            }
            MenuExposure(InMenu ? 1f : 0f, dt);
            if (playT >= 0f)
            {
                playT += dt;
                if (playT < 1.6f) fade = Mathf.Clamp01(playT / 1.6f);
                else if (InMenu && playT >= 3.8f)
                {
                    // 2-3 s of black and silence, then into the opening
                    var p = night.player;
                    if (p != null && haveStart) { p.Teleport(startPos, startYaw, 0f); if (eyeSaved) p.EyeOffset = eye0; }
                    Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                    night.BeginFromMenu();
                }
                else if (!InMenu) { fade = Mathf.Clamp01(1f - (playT - 3.8f) / 2.5f); if (fade <= 0f) playT = -1f; }
            }
            if (night.State == NBNightManager.GameState.Playing && NBInput.Pressed(NBKey.Escape))
            {
                if (Paused) Resume();
                else if (!night.TerminalOpen && night.TerminalClosedFrame != Time.frameCount && !(NBLaptopTerm.Instance != null && NBLaptopTerm.Instance.Typing)) Pause();
            }
        }

        UnityEngine.Rendering.Volume menuVol;
        /// The menu shot sits right under the desk lamp: pull its exposure down so the robot's white head isn't blown out.
        void MenuExposure(float target, float dt)
        {
            if (menuVol == null)
            {
                var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                var ca = prof.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
                ca.postExposure.Override(-0.9f);
                menuVol = new GameObject("NBMenuExposure").AddComponent<UnityEngine.Rendering.Volume>();
                menuVol.isGlobal = true; menuVol.priority = 80f; menuVol.sharedProfile = prof; menuVol.weight = 0f;
            }
            menuVol.weight = Mathf.MoveTowards(menuVol.weight, target, dt * 1.5f);
        }

        void Backdrop(float dt)
        {
            var p = night.player; var robot = night.robot;
            if (p == null || robot == null) return;
            // a very slow drift on the hero corner: desk, lamp, UNIT-7 in its chair
            // the film's framing: lamp big in the top-left, laptop bottom-left, UNIT-7 centre-right about a metre away
            Vector3 rp = robot.transform.position;
            Vector3 eye = new Vector3(rp.x - 1.05f, 0f, rp.z - 0.45f) + new Vector3(Mathf.Sin(menuT * 0.05f) * 0.04f, 0, Mathf.Sin(menuT * 0.037f) * 0.03f);
            if (!eyeSaved) { eye0 = p.EyeOffset; eyeSaved = true; }
            p.EyeOffset = -0.42f;   // seated eye height, like the camera at the desk
            float yaw = 44f + Mathf.Sin(menuT * 0.06f) * 1.5f;   // lamp shade big and close top-left, robot centre-right
            p.Teleport(eye, yaw, 2f);
            // once in a long while its head turns a little toward you, then sinks back
            var body = robot.Body;
            if (body != null && body.head != null)
            {
                headT += dt;
                float cyc = Mathf.Repeat(headT, 22f);
                float k = cyc < 16f ? 0f : cyc < 17.5f ? Mathf.SmoothStep(0, 1, (cyc - 16f) / 1.5f) : cyc < 19.5f ? 1f : Mathf.SmoothStep(1, 0, (cyc - 19.5f) / 2f);
                body.head.localRotation = Quaternion.Slerp(Quaternion.Euler(48, 0, 10), Quaternion.Euler(28, -22, 4), k);
            }
        }

        public void Pause()
        {
            Paused = true; Time.timeScale = 0f; AudioListener.pause = true;
            if (night.player != null) night.player.InputLocked = true;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            screen = Screen_.Main;
        }

        public void Resume()
        {
            Paused = false; Time.timeScale = 1f; AudioListener.pause = false;
            if (night.player != null && !night.InCutscene) night.player.InputLocked = false;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            screen = Screen_.None;
        }

        void ApplyBrightness()
        {
            float b = PlayerPrefs.GetFloat("nb_bright", 0.5f);
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                if (v.sharedProfile != null && v.name == "Volume_Base" && v.sharedProfile.TryGet<ColorAdjustments>(out var ca))
                    ca.postExposure.value = 1.0f + (b - 0.5f) * 2f;
        }

        // ---------------- drawing ----------------
        GUIStyle sTitle, sItem, sItemHot, sSmall, sLabel;
        int lastH;

        void Styles()
        {
            if (sTitle != null && lastH == UnityEngine.Screen.height) return;
            lastH = UnityEngine.Screen.height; float k = lastH / 1080f;
            sTitle = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(54 * k), alignment = TextAnchor.MiddleLeft };
            sTitle.normal.textColor = new Color(0.9f, 0.9f, 0.88f);
            sItem = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(28 * k), alignment = TextAnchor.MiddleLeft };
            sItem.normal.textColor = new Color(0.86f, 0.85f, 0.82f);
            sItemHot = new GUIStyle(sItem); sItemHot.normal.textColor = Color.white;
            sSmall = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(17 * k), alignment = TextAnchor.LowerLeft };
            sSmall.normal.textColor = new Color(0.55f, 0.55f, 0.55f);
            sLabel = new GUIStyle(sItem) { fontSize = Mathf.RoundToInt(22 * k) };
        }

        void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        bool Item(Rect r, string text, string id)
        {
            bool hot = r.Contains(Event.current.mousePosition);
            if (hot && lastHover != id && Event.current.type == EventType.Repaint) { lastHover = id; if (tick != null) ui.PlayOneShot(NBRealAudio.Get("KeyClick") ?? tick, 0.5f); }
            GUI.Label(r, (hot ? "›  " : "   ") + text, hot ? sItemHot : sItem);
            return Event.current.type == EventType.MouseUp && hot;
        }

        void OnGUI()
        {
            if (night == null) return;
            GUI.depth = -50;
            Styles();
            float W = UnityEngine.Screen.width, H = UnityEngine.Screen.height, k = H / 1080f;
            bool menu = InMenu && playT < 0f;
            if (menu || Paused)
            {
                Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, Paused ? 0.7f : 0.35f));
                // a dark band on the left for the menu
                for (int i = 0; i < 24; i++) Fill(new Rect(i * W * 0.025f, 0, W * 0.025f, H), new Color(0, 0, 0, 0.55f * (1f - i / 24f)));
                switch (screen)
                {
                    case Screen_.Lang: DrawLang(W, H, k); break;
                    case Screen_.Main: DrawMain(W, H, k); break;
                    case Screen_.Settings: DrawSettings(W, H, k); break;
                    case Screen_.Credits: DrawCredits(W, H, k); break;
                }
                if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape && screen != Screen_.Main && screen != Screen_.Lang)
                    screen = Screen_.Main;
            }
            if (fade > 0.001f) Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, fade));
        }

        void DrawLang(float W, float H, float k)
        {
            float x = W * 0.08f, y = H * 0.36f;
            GUI.Label(new Rect(x, y - 90 * k, W, 50 * k), "Til  ·  Язык  ·  Language", sLabel);
            string[] names = { "O'zbekcha", "Русский", "English" };
            NBLang[] langs = { NBLang.UZ, NBLang.RU, NBLang.EN };
            for (int i = 0; i < 3; i++)
                if (Item(new Rect(x, y + i * 56 * k, W * 0.4f, 50 * k), names[i], "lang" + i)) { NBLoc.Set(langs[i]); screen = Screen_.Main; }
            if (Event.current.type == EventType.KeyDown)
            {
                if (Event.current.keyCode == KeyCode.Alpha1) { NBLoc.Set(NBLang.UZ); screen = Screen_.Main; }
                if (Event.current.keyCode == KeyCode.Alpha2) { NBLoc.Set(NBLang.RU); screen = Screen_.Main; }
                if (Event.current.keyCode == KeyCode.Alpha3) { NBLoc.Set(NBLang.EN); screen = Screen_.Main; }
            }
        }

        void DrawMain(float W, float H, float k)
        {
            float x = W * 0.08f, y = H * 0.3f;
            // a dark panel under the title and the items: they sit on the bright note wall otherwise
            for (int g = 0; g < 24; g++) Fill(new Rect(0, y - 150 * k, x + W * 0.36f + g * 8 * k, 54 * k * 5 + 190 * k), new Color(0, 0, 0, 0.62f / 24f * 1.6f));
            Fill(new Rect(0, y - 150 * k, x + W * 0.36f, 54 * k * 5 + 190 * k), new Color(0, 0, 0, 0.45f));
            GUI.Label(new Rect(x, y - 110 * k, W, 70 * k), NBCredits.GameTitle, sTitle);
            float row = 54 * k; int n = 0;
            if (Paused)
            {
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_resume"), "resume")) Resume();
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_settings"), "set")) { screen = Screen_.Settings; settingsFromPause = true; }
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_tomenu"), "tomenu")) { Paused = false; Time.timeScale = 1f; AudioListener.pause = false; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
            }
            else
            {
                // DAVOM ETISH (autosave) and, after the prologue has been played once, a way to skip it
                if (NBSave.HasSave && Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), "DAVOM ETISH", "cont")) { NBSave.Pending = NBSave.Load(); NBHunt.NoIntro = true; playT = 0f; if (tick != null) ui.PlayOneShot(NBRealAudio.Get("KeyClick") ?? tick, 0.8f); }
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_play"), "play")) { NBSave.Pending = null; NBHunt.NoIntro = false; playT = 0f; if (tick != null) ui.PlayOneShot(NBRealAudio.Get("KeyClick") ?? tick, 0.8f); }
                if (NBSave.PrologueDone && Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), "Prologni o'tkazib yuborish", "skipprologue")) { NBSave.Pending = null; NBHunt.NoIntro = true; playT = 0f; if (tick != null) ui.PlayOneShot(NBRealAudio.Get("KeyClick") ?? tick, 0.8f); }
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_settings"), "set")) { screen = Screen_.Settings; settingsFromPause = false; }
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_credits"), "cred")) screen = Screen_.Credits;
                if (Item(new Rect(x, y + row * n++, W * 0.4f, 48 * k), NBLoc.T("mn_quit"), "quit")) Application.Quit();
                if (Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)) playT = 0f;
            }
            DevCredit(x, H, k);
            // what used to be black text screens before the game: one quiet line in the menu
            if (!Paused) { var hs = new GUIStyle(sLabel); hs.fontSize = Mathf.RoundToInt(15 * k); hs.wordWrap = true; hs.normal.textColor = new Color(0.62f, 0.58f, 0.52f);
                GUI.Label(new Rect(x, H * 0.3f + row * 6.2f, W * 0.42f, 60 * k), "Quloqchinda o'ynang — uning qayerdaligini tovushidan bilasiz.  Diqqat: miltillovchi chiroqlar bor (fotosezgirlik).", hs); }
        }

        GUIStyle sDev;
        /// The developer line: off-white bold text with a dark shadow on a 60% black panel, so it reads on any background.
        void DevCredit(float x, float H, float k)
        {
            if (sDev == null) sDev = new GUIStyle(sSmall) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false };
            sDev.fontSize = Mathf.RoundToInt(26 * k);
            string a = NBLoc.T("ui_devby", NBCredits.Developer), b = NBCredits.Contact;
            float w = Mathf.Max(sDev.CalcSize(new GUIContent(a)).x, sDev.CalcSize(new GUIContent(b)).x) + 36 * k;
            var panel = new Rect(x - 18 * k, H - 112 * k, w, 92 * k);
            Fill(panel, new Color(0f, 0f, 0f, 0.76f));
            var off = new Color(0.91f, 0.894f, 0.855f);   // #E8E4DA
            void L(Rect r, string t)
            {
                sDev.normal.textColor = new Color(0, 0, 0, 0.9f);
                GUI.Label(new Rect(r.x + 2 * k, r.y + 2 * k, r.width, r.height), t, sDev);
                sDev.normal.textColor = off; GUI.Label(r, t, sDev);
            }
            L(new Rect(x, H - 106 * k, w, 38 * k), a);
            L(new Rect(x, H - 66 * k, w, 38 * k), b);
        }

        float Slider(float x, float y, float W, float k, string label, float v, string id)
        {
            GUI.Label(new Rect(x, y, W * 0.2f, 40 * k), label, sLabel);
            var r = new Rect(x + W * 0.2f, y + 16 * k, W * 0.18f, 8 * k);
            Fill(r, new Color(1, 1, 1, 0.15f));
            Fill(new Rect(r.x, r.y, r.width * v, r.height), new Color(1, 1, 1, 0.75f));
            var hit = new Rect(r.x - 6 * k, y, r.width + 12 * k, 40 * k);
            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && hit.Contains(e.mousePosition))
            { v = Mathf.Clamp01((e.mousePosition.x - r.x) / r.width); e.Use(); }
            GUI.Label(new Rect(r.xMax + 16 * k, y, 100 * k, 40 * k), Mathf.RoundToInt(v * 100) + "%", sLabel);
            return v;
        }

        // ---------------- settings: tabs, one grid, real units, a description line, keyboard + mouse ----------------
        int setTab, setRow, setRows; string setDesc;
        static readonly string[] SetTabs = { "OVOZ", "BOSHQARUV", "GRAFIKA", "KAMERA (KO'Z)" };
        GUIStyle sRowL, sRowV, sTab, sTabOn, sDesc;
        float gx, gy, gw, gk; int gi;

        bool RowHot(int i, Rect r) { bool h = r.Contains(Event.current.mousePosition); if (h && Event.current.type == EventType.MouseMove) setRow = i; return setRow == i; }
        Rect RowRect() => new Rect(gx, gy + gi * 52f * gk, gw, 46f * gk);
        void RowBg(Rect r, bool hot, string desc) { Fill(r, new Color(1f, 1f, 1f, hot ? 0.09f : 0.03f)); if (hot) { setDesc = desc; Fill(new Rect(r.x, r.y, 4f * gk, r.height), new Color(0.9f, 0.75f, 0.4f, 0.9f)); } }
        bool KeyNav(KeyCode c) => Event.current.type == EventType.KeyDown && Event.current.keyCode == c;

        float SRow(string label, float v01, string valueText, string desc, float step = 0.05f)
        {
            var r = RowRect(); int i = gi++; bool hot = RowHot(i, r); RowBg(r, hot, desc);
            GUI.Label(new Rect(r.x + 18 * gk, r.y, r.width * 0.45f, r.height), label, sRowL);
            var bar = new Rect(r.x + r.width * 0.5f, r.y + r.height * 0.5f - 4 * gk, r.width * 0.32f, 8 * gk);
            Fill(bar, new Color(1, 1, 1, 0.16f)); Fill(new Rect(bar.x, bar.y, bar.width * v01, bar.height), new Color(0.92f, 0.86f, 0.72f, 0.9f));
            Fill(new Rect(bar.x + bar.width * v01 - 3 * gk, bar.y - 6 * gk, 6 * gk, bar.height + 12 * gk), Color.white);
            var e = Event.current; var hit = new Rect(bar.x - 8 * gk, r.y, bar.width + 16 * gk, r.height);
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && hit.Contains(e.mousePosition)) { v01 = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width); setRow = i; e.Use(); }
            if (hot && KeyNav(KeyCode.LeftArrow)) { v01 = Mathf.Clamp01(v01 - step); e.Use(); }
            if (hot && KeyNav(KeyCode.RightArrow)) { v01 = Mathf.Clamp01(v01 + step); e.Use(); }
            GUI.Label(new Rect(bar.xMax + 14 * gk, r.y, r.width * 0.16f, r.height), valueText, sRowV);
            return v01;
        }
        bool TRow(string label, bool on, string desc)
        {
            var r = RowRect(); int i = gi++; bool hot = RowHot(i, r); RowBg(r, hot, desc);
            GUI.Label(new Rect(r.x + 18 * gk, r.y, r.width * 0.45f, r.height), label, sRowL);
            float sw = r.width * 0.32f, x0 = r.x + r.width * 0.5f;
            var a = new Rect(x0, r.y + 7 * gk, sw * 0.5f, r.height - 14 * gk); var b2 = new Rect(x0 + sw * 0.5f, a.y, sw * 0.5f, a.height);
            Fill(a, on ? new Color(0.85f, 0.75f, 0.45f, 0.9f) : new Color(1, 1, 1, 0.08f)); Fill(b2, !on ? new Color(0.6f, 0.6f, 0.6f, 0.6f) : new Color(1, 1, 1, 0.08f));
            var c = new GUIStyle(sRowV) { alignment = TextAnchor.MiddleCenter };
            c.normal.textColor = on ? Color.black : new Color(0.7f, 0.7f, 0.7f); GUI.Label(a, "YONIQ", c);
            c.normal.textColor = !on ? Color.black : new Color(0.7f, 0.7f, 0.7f); GUI.Label(b2, "O'CHIQ", c);
            var e = Event.current;
            if (e.type == EventType.MouseUp && a.Contains(e.mousePosition)) { setRow = i; Tick(); return true; }
            if (e.type == EventType.MouseUp && b2.Contains(e.mousePosition)) { setRow = i; Tick(); return false; }
            if (hot && (KeyNav(KeyCode.Return) || KeyNav(KeyCode.LeftArrow) || KeyNav(KeyCode.RightArrow))) { e.Use(); Tick(); return !on; }
            return on;
        }
        bool CRow(string label, string value, string desc)
        {
            var r = RowRect(); int i = gi++; bool hot = RowHot(i, r); RowBg(r, hot, desc);
            GUI.Label(new Rect(r.x + 18 * gk, r.y, r.width * 0.45f, r.height), label, sRowL);
            var vr = new Rect(r.x + r.width * 0.5f, r.y, r.width * 0.45f, r.height);
            GUI.Label(vr, "‹  " + value + "  ›", sRowV);
            var e = Event.current;
            if (e.type == EventType.MouseUp && r.Contains(e.mousePosition)) { setRow = i; Tick(); return true; }
            if (hot && (KeyNav(KeyCode.Return) || KeyNav(KeyCode.RightArrow))) { e.Use(); Tick(); return true; }
            return false;
        }
        void Tick() { if (tick != null) ui.PlayOneShot(NBRealAudio.Get("KeyClick") ?? tick, 0.5f); }

        void DrawSettings(float W, float H, float k)
        {
            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.8f));   // >= 70% dim: the lit scene behind must not compete
            gk = k;
            if (sRowL == null || sRowL.fontSize != Mathf.RoundToInt(22 * k))
            {
                sRowL = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(22 * k), alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip }; sRowL.normal.textColor = new Color(0.88f, 0.87f, 0.84f);
                sRowV = new GUIStyle(sRowL) { alignment = TextAnchor.MiddleLeft }; sRowV.normal.textColor = Color.white;
                sTab = new GUIStyle(sRowL) { alignment = TextAnchor.MiddleCenter }; sTab.normal.textColor = new Color(0.6f, 0.6f, 0.58f);
                sTabOn = new GUIStyle(sTab); sTabOn.normal.textColor = Color.white;
                sDesc = new GUIStyle(sRowL) { wordWrap = true, alignment = TextAnchor.UpperLeft }; sDesc.normal.textColor = new Color(0.75f, 0.72f, 0.65f);
            }
            gw = Mathf.Min(W * 0.62f, 1100f * k); gx = (W - gw) * 0.5f; float top = H * 0.14f;
            GUI.Label(new Rect(gx, top - 70 * k, gw, 60 * k), NBLoc.T("mn_settings"), sTitle);
            // tabs
            float tw = gw / SetTabs.Length;
            for (int t = 0; t < SetTabs.Length; t++)
            {
                var tr = new Rect(gx + t * tw, top, tw, 44 * k);
                Fill(tr, new Color(1, 1, 1, t == setTab ? 0.12f : 0.03f));
                if (t == setTab) Fill(new Rect(tr.x, tr.yMax - 3 * k, tr.width, 3 * k), new Color(0.9f, 0.75f, 0.4f));
                GUI.Label(tr, SetTabs[t], t == setTab ? sTabOn : sTab);
                if (Event.current.type == EventType.MouseUp && tr.Contains(Event.current.mousePosition)) { setTab = t; setRow = 0; Tick(); }
            }
            if (KeyNav(KeyCode.Tab) || KeyNav(KeyCode.PageDown)) { setTab = (setTab + 1) % SetTabs.Length; setRow = 0; Event.current.Use(); }
            if (KeyNav(KeyCode.UpArrow)) { setRow = Mathf.Max(0, setRow - 1); Event.current.Use(); }
            if (KeyNav(KeyCode.DownArrow)) { setRow = Mathf.Min(setRows - 1, setRow + 1); Event.current.Use(); }
            gy = top + 64 * k; gi = 0; setDesc = null;
            var p = night.player;
            switch (setTab)
            {
                case 0:
                {
                    float m = SRow("Umumiy ovoz", AudioListener.volume, Mathf.RoundToInt(AudioListener.volume * 100) + " %", "Hamma tovushlar balandligi.");
                    if (!Mathf.Approximately(m, AudioListener.volume)) { AudioListener.volume = m; PlayerPrefs.SetFloat("nb_master", m); }
                    float mv = SRow("Musiqa", NBSoundtrack.MusicVolume, Mathf.RoundToInt(NBSoundtrack.MusicVolume * 100) + " %", "Fon musiqasi va kuy.");
                    if (!Mathf.Approximately(mv, NBSoundtrack.MusicVolume)) { NBSoundtrack.MusicVolume = mv; PlayerPrefs.SetFloat("nb_music", mv); }
                    float sv = SRow("Effektlar", NBSoundtrack.SfxVolume, Mathf.RoundToInt(NBSoundtrack.SfxVolume * 100) + " %", "Qadamlar, eshiklar, robot tovushlari.");
                    if (!Mathf.Approximately(sv, NBSoundtrack.SfxVolume)) { NBSoundtrack.SfxVolume = sv; PlayerPrefs.SetFloat("nb_sfx", sv); }
                    float vv = SRow("Ovozlar (gaplar)", VoiceVolume, Mathf.RoundToInt(VoiceVolume * 100) + " %", "Qahramon va robotning gaplari.");
                    if (!Mathf.Approximately(vv, VoiceVolume)) { VoiceVolume = vv; PlayerPrefs.SetFloat("nb_voice", vv); }
                    bool soft = NBScreamer.StingVolume < 0.9f;
                    bool ns2 = TRow("Skrimerlar pastroq", soft, "Strim uchun: qo'rqituvchi zarbalar ovozi pasayadi.");
                    if (ns2 != soft) NBScreamer.SetSoft(ns2);
                    if (CRow("Qahramon fikrlari", NBThoughts.ModeNames[NBThoughts.Mode], "Qahramon o'zi bilan qancha gaplashadi.")) NBThoughts.Mode = (NBThoughts.Mode + 1) % 3;
                    string subs = NBGameUI.SubsOn ? Mathf.RoundToInt(NBGameUI.SubScale * 100) + " %" : "o'chiq";
                    if (CRow("Subtitrlar", subs, "Subtitrlar o'lchami yoki o'chirish."))
                    {
                        if (!NBGameUI.SubsOn) { NBGameUI.SubsOn = true; NBGameUI.SubScale = 1f; }
                        else if (NBGameUI.SubScale < 1.2f) NBGameUI.SubScale = 1.3f; else if (NBGameUI.SubScale < 1.5f) NBGameUI.SubScale = 1.6f; else NBGameUI.SubsOn = false;
                        PlayerPrefs.SetInt("nb_subs", NBGameUI.SubsOn ? 1 : 0); PlayerPrefs.SetFloat("nb_subscale", NBGameUI.SubScale);
                    }
                    break;
                }
                case 1:
                {
                    if (p != null)
                    {
                        float s = SRow("Sichqoncha sezgirligi", Mathf.InverseLerp(0.5f, 5f, p.mouseSensitivity), p.mouseSensitivity.ToString("0.0"), "Kamera sichqonchaga qanchalik tez buriladi.");
                        float ns = Mathf.Lerp(0.5f, 5f, s);
                        if (Mathf.Abs(ns - p.mouseSensitivity) > 0.001f) { p.mouseSensitivity = ns; PlayerPrefs.SetFloat("nb_sens", ns); }
                    }
                    bool iy = TRow("Sichqoncha Y teskari", NBPlayer.InvertY, "Yuqoriga — pastga qarash.");
                    if (iy != NBPlayer.InvertY) { NBPlayer.InvertY = iy; PlayerPrefs.SetInt("nb_invy", iy ? 1 : 0); }
                    bool sh = TRow("Kamera silkinishi", NBPlayer.ShakeOn, "Zarba va qo'rquvda ekran silkinadi. Ko'ngil aynisa — o'chiring.");
                    if (sh != NBPlayer.ShakeOn) { NBPlayer.ShakeOn = sh; PlayerPrefs.SetInt("nb_shake", sh ? 1 : 0); }
                    bool bo = TRow("Bosh chayqalishi", NBPlayer.BobOn, "Yurganda kamera biroz chayqaladi.");
                    if (bo != NBPlayer.BobOn) { NBPlayer.BobOn = bo; PlayerPrefs.SetInt("nb_bob", bo ? 1 : 0); }
                    var cs = new GUIStyle(sDesc); 
                    GUI.Label(new Rect(gx + 18 * k, gy + gi * 52f * k + 10 * k, gw - 36 * k, 140 * k), NBLoc.T("ui_controls"), cs);
                    break;
                }
                case 2:
                {
                    float fov = NBPlayer.FovSetting > 1f ? NBPlayer.FovSetting : 70f;
                    float fv = SRow("Ko'rish burchagi", Mathf.InverseLerp(60f, 100f, fov), Mathf.RoundToInt(fov) + "°", "Keng burchak — ko'proq ko'rinadi, lekin robot kichikroq ko'rinadi.", 1f / 40f);
                    float nf = Mathf.Round(Mathf.Lerp(60f, 100f, fv));
                    if (Mathf.Abs(nf - fov) >= 1f) { NBPlayer.FovSetting = nf; PlayerPrefs.SetFloat("nb_fov", nf); }
                    float b0 = PlayerPrefs.GetFloat("nb_bright", 0.5f);
                    float b = SRow("Yorqinlik", b0, Mathf.RoundToInt(b0 * 100) + " %", "Juda qorong'i bo'lsa — oshiring.");
                    if (!Mathf.Approximately(b, b0)) { PlayerPrefs.SetFloat("nb_bright", b); ApplyBrightness(); }
                    if (CRow("Grafika sifati", NBPerf.Names[NBPerf.Tier], "Juda past — kuchsiz noutbuk (o'rnatilgan grafika). Past — tezroq. Yuqori/Ultra — kuchli videokarta. O'yin birinchi ishga tushganda o'zi tanlaydi.")) NBPerf.Set((NBPerf.Tier + 1) % NBPerf.Names.Length);
                    bool dr = TRow("Moslashuvchan aniqlik", NBPerf.DynamicRes, "Kadr tushib ketsa, tasvir biroz yumshoqroq bo'ladi, lekin o'yin qotmaydi.");
                    if (dr != NBPerf.DynamicRes) { NBPerf.DynamicRes = dr; PlayerPrefs.SetInt("nb_dynres", dr ? 1 : 0); }
                    bool vs = TRow("Vertikal sinxronlash (VSync)", NBPerf.VSync, "Yoqilsa: ekran tezligiga moslashadi. O'chiq: 60 kadr chegarasi.");
                    if (vs != NBPerf.VSync) { NBPerf.VSync = vs; PlayerPrefs.SetInt("nb_vsync", vs ? 1 : 0); NBPerf.ApplyFrameCap(); }
                    bool fp = TRow("FPS hisoblagich (F3)", NBPerf.ShowFps, "Burchakda soniyasiga kadrlar soni.");
                    if (fp != NBPerf.ShowFps) { NBPerf.ShowFps = fp; PlayerPrefs.SetInt("nb_fps", fp ? 1 : 0); }
                    bool fs = TRow("To'liq ekran", UnityEngine.Screen.fullScreen, "Oyna yoki to'liq ekran.");
                    if (fs != UnityEngine.Screen.fullScreen) UnityEngine.Screen.fullScreen = fs;
                    var res = UnityEngine.Screen.resolutions;
                    if (res.Length > 0 && CRow("Ekran o'lchami", UnityEngine.Screen.width + " × " + UnityEngine.Screen.height, "Ekran piksellari."))
                    {
                        int idx = 0;
                        for (int i = 0; i < res.Length; i++) if (res[i].width == UnityEngine.Screen.width && res[i].height == UnityEngine.Screen.height) idx = i;
                        var nr = res[(idx + 1) % res.Length];
                        UnityEngine.Screen.SetResolution(nr.width, nr.height, UnityEngine.Screen.fullScreenMode);
                    }
                    if (!NBLoc.OnlyOneLanguage)
                    {
                        string[] names = { "English", "Русский", "O'zbekcha" };
                        if (CRow("Til", names[(int)NBLoc.Lang], "O'yin tili.")) NBLoc.Set((NBLang)(((int)NBLoc.Lang + 1) % 3));
                    }
                    break;
                }
                case 3:
                {
                    bool wc = TRow("Ko'z bilan o'ynash (veb-kamera)", NBHunt.WebcamPref, "Yoqilsa: siz ko'z yumganingizda robot yuradi. Kamera kerak, yorug' xona va yuz kameraga qarab turishi kerak.");
                    if (wc != NBHunt.WebcamPref) { NBHunt.WebcamPref = wc; if (wc) NBHunt.RecalibRequest = true; else NBBlink.SetEnabled(false); }
                    if (CRow("Kalibrlash", "boshlash", "Kamerani qayta sozlash: 3 marta pirpirating. Ov paytida ham ishlaydi.")) { NBHunt.RecalibRequest = true; Resume(); }
                    // live eye status
                    var r = RowRect(); gi++;
                    string st = !NBHunt.WebcamPref ? "Kamera o'chiq — ko'z mexanikasi ishlamaydi. Yuqorida YONIQ ni bosing."
                              : !NBBlink.Available ? "Kamera hali ulanmagan (o'yin boshlanganda yoki Kalibrlash'da ulanadi)."
                              : !NBBlink.FaceTracked ? "Yuz topilmadi — kameraga qarang, yorug'likni yoqing."
                              : "Yuz topildi.  Ko'z: [" + new string('|', Mathf.RoundToInt(NBBlink.EyeOpen01 * 20)) + new string('.', 20 - Mathf.RoundToInt(NBBlink.EyeOpen01 * 20)) + "]" + (NBBlink.EyesClosed ? "  PIRPIRADI" : "");
                    GUI.Label(new Rect(r.x + 18 * k, r.y, r.width - 36 * k, r.height * 1.6f), st, sDesc);
                    break;
                }
            }
            setRows = Mathf.Max(1, gi);
            // description of the hovered item + back
            float by = H - 150 * k;
            Fill(new Rect(gx, by, gw, 1 * k), new Color(1, 1, 1, 0.2f));
            if (!string.IsNullOrEmpty(setDesc)) GUI.Label(new Rect(gx + 18 * k, by + 10 * k, gw - 36 * k, 60 * k), setDesc, sDesc);
            var back = new Rect(gx, H - 70 * k, gw * 0.3f, 44 * k);
            if (Item(back, NBLoc.T("mn_back") + "   [ESC]", "back")) { PlayerPrefs.Save(); screen = Screen_.Main; }
            var hint = new GUIStyle(sSmall) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(gx + gw * 0.3f, H - 70 * k, gw * 0.7f, 44 * k), "[TAB] bo'lim   [↑↓] tanlash   [←→] o'zgartirish   [ENTER] yoqish", hint);
        }

        void DrawCredits(float W, float H, float k)
        {
            float x = W * 0.08f, y = H * 0.25f;
            GUI.Label(new Rect(x, y - 80 * k, W, 60 * k), NBLoc.T("mn_credits"), sTitle);
            var body = new GUIStyle(sLabel) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            body.normal.textColor = new Color(0.91f, 0.894f, 0.855f);
            Fill(new Rect(x - 24 * k, y - 100 * k, W * 0.5f + 48 * k, H * 0.5f + 120 * k), new Color(0f, 0f, 0f, 0.76f));
            body.fontSize = Mathf.RoundToInt(30 * k); body.fontStyle = FontStyle.Bold;
            GUI.Label(new Rect(x, y, W * 0.5f, 60 * k), NBCredits.GameTitle, body);
            GUI.Label(new Rect(x, y + 70 * k, W * 0.5f, 50 * k), NBLoc.T("ui_devby", NBCredits.Developer), body);
            body.fontSize = Mathf.RoundToInt(22 * k); body.fontStyle = FontStyle.Normal;
            GUI.Label(new Rect(x, y + 130 * k, W * 0.5f, 40 * k), NBCredits.Contact, body);
            body.fontSize = Mathf.RoundToInt(17 * k); body.normal.textColor = new Color(0.7f, 0.68f, 0.64f);
            GUI.Label(new Rect(x, y + 210 * k, W * 0.5f, H * 0.3f), NBCredits.ThirdParty, body);
            if (Item(new Rect(x, H * 0.8f, W * 0.4f, 44 * k), NBLoc.T("mn_back"), "back")) screen = Screen_.Main;
        }
    }
}
