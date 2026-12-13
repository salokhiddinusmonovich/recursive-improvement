using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// A thing on the street you can read: look at it within reach, [E] opens a close-up page, [E]/[Esc] closes it.
    /// Text comes from NBStreetLore by id. While open the player can't move; NBStreetGame decides whether the robot may
    /// advance meanwhile (early on it may not, late in the walk it may).
    public class NBReadable : MonoBehaviour
    {
        public string loreId;
        public float reach = 2.2f;
        public AudioClip loop;                  // e.g. the radio broadcast slot (may be empty)
        public bool pickup;                     // bend down / reach, the page rises into view (newspapers, leaflets)
        public Texture2D page;                  // the real page texture shown held in front of the camera (optional)
        public string afterLine;                // the hero's thought after reading (subtitle)
        public AudioClip rustle;

        public static bool AnyOpen => open != null;
        static NBReadable open, focused;
        static Font font;
        static Texture2D paper;
        float openedAt, anim, closing = -1f, afterUntil;
        AudioSource src;

        void Start()
        {
            if (font == null) font = Resources.Load<Font>("NBMono");
            if (loop != null) { src = gameObject.AddComponent<AudioSource>(); src.clip = loop; src.loop = true; src.spatialBlend = 1f; src.minDistance = 1f; src.maxDistance = 12f; src.rolloffMode = AudioRolloffMode.Linear; src.dopplerLevel = 0f; src.Play(); }
        }

        public static bool PressedE()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame) return true;
            if (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame) return true;
            return false;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }

        static bool PressedClose()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) return true;
            if (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame) return true;
            return false;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        void Update()
        {
            var p = NBPlayer.Instance; if (p == null || p.cam == null) return;
            if (open == this)
            {
                // never a lock: the camera stays yours. The page drops the moment you look away, move, or press E/Esc.
                float dur = pickup ? 0.55f : 0.2f;
                if (fpMode)
                {
                    // the first-person hands do the reach and the unfold; the page shows once it is readable
                    anim = fpOpened ? Mathf.MoveTowards(anim, closing < 0f ? 1f : 0f, Time.deltaTime * 6f) : 0f;
                    if (closing < 0f)
                    {
                        lookAcc += NBInput.Look().magnitude;
                        bool movedF = NBInput.Move().sqrMagnitude > 0.04f;
                        bool escF = PressedClose(); if (escF) EscFrame = Time.frameCount;
                        if ((Time.time - openedAt > 0.15f && (PressedE() || escF)) || (fpOpened && lookAcc > 6f) || movedF || NBStreetGame.ThreatActive) closing = Time.time;
                    }
                    return;
                }
                if (closing < 0f)
                {
                    anim = Mathf.Clamp01((Time.time - openedAt) / dur);
                    if (pickup)
                    {
                        float bend = anim < 0.5f ? Mathf.SmoothStep(0f, 1f, anim / 0.5f) : 1f - Mathf.SmoothStep(0f, 1f, (anim - 0.5f) / 0.5f);
                        p.EyeOffset = -0.3f * bend; p.Roll = bend * 2f;
                    }
                    lookAcc += NBInput.Look().magnitude;
                    bool moved = NBInput.Move().sqrMagnitude > 0.04f;
                    bool esc = PressedClose(); if (esc) EscFrame = Time.frameCount;
                    if ((Time.time - openedAt > 0.15f && (PressedE() || esc)) || lookAcc > 4f || moved || NBStreetGame.ThreatActive)
                    {
                        closing = Time.time; if (rustle != null) AudioSource.PlayClipAtPoint(rustle, transform.position, 0.4f);
                    }
                }
                else
                {
                    anim = 1f - Mathf.Clamp01((Time.time - closing) / 0.12f);
                    if (anim <= 0f)
                    {
                        open = null; closing = -1f; p.EyeOffset = 0f; p.Roll = 0f;
                        if (!string.IsNullOrEmpty(afterLine) && !NBStreetGame.ThreatActive) afterUntil = Time.time + 4f;
                    }
                }
                return;
            }
            if (open != null || p.InputLocked) { if (focused == this) focused = null; return; }
            Vector3 c = p.cam.transform.position, d = transform.position - c;
            bool look = d.magnitude < reach && Vector3.Angle(p.cam.transform.forward, d) < 22f;
            if (look) focused = this; else if (focused == this) focused = null;
            if (focused == this && PressedE() && !NBStreetGame.ThreatActive)
            {
                open = this; openedAt = Time.time; closing = -1f; anim = 0f; lookAcc = 0f;
                fpMode = pickup && FPAvailable();
                if (fpMode) { fpOpened = false; StartCoroutine(FPRead(p)); }
                else if (rustle != null) AudioSource.PlayClipAtPoint(rustle, transform.position, 0.5f);
            }
        }

        // ---- the facility's first-person read (NBFPActions.ReadPaper), found by reflection; our own page is the fallback ----
        bool fpMode, fpOpened;
        static System.Reflection.MethodInfo fpRead; static System.Type fpType; static bool fpLooked;
        static bool FPAvailable()
        {
            if (!fpLooked)
            {
                fpLooked = true;
                foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                {
                    fpType = asm.GetType("NightBuild.NBFPActions"); if (fpType == null) continue;
                    foreach (var m in fpType.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                        if (m.Name == "ReadPaper" && m.GetParameters().Length == 5) { fpRead = m; break; }
                    break;
                }
            }
            if (fpType == null || fpRead == null) return false;
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
            var fi = fpType.GetField("On", F); if (fi != null) return fi.GetValue(null) is bool b && b;
            var pi = fpType.GetProperty("On", F); if (pi != null) return pi.GetValue(null) is bool b2 && b2;
            return false;
        }
        System.Collections.IEnumerator FPRead(NBPlayer p)
        {
            System.Collections.IEnumerator inner = null;
            try
            {
                System.Func<bool> keep = () => open == this && closing < 0f;
                System.Action opened = () => fpOpened = true;
                inner = fpRead.Invoke(null, new object[] { p, transform, keep, opened, rustle }) as System.Collections.IEnumerator;
            }
            catch (System.Exception e) { Debug.LogWarning("NB read: ReadPaper failed, own page instead: " + e.Message); }
            if (inner != null) yield return inner;
            if (!fpOpened && open == this && closing < 0f)
            {
                // it refused at once (danger / no camera): fall back to our own page
                fpMode = false; openedAt = Time.time; anim = 0f;
                if (rustle != null) AudioSource.PlayClipAtPoint(rustle, transform.position, 0.5f);
                yield break;
            }
            fpMode = false;
            if (open == this) { open = null; closing = -1f; anim = 0f; if (!string.IsNullOrEmpty(afterLine) && !NBStreetGame.ThreatActive) afterUntil = Time.time + 4f; }
        }

        /// The frame Esc closed a page (so the pause menu does not open on the same press).
        public static int EscFrame = -1;
        float lookAcc;

        void OnDisable() { if (open == this) open = null; if (focused == this) focused = null; }

        void OnGUI()
        {
            float w = Screen.width, h = Screen.height, k = h / 1080f;
            if (focused == this && open == null)
            {
                var ps = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(24 * k) };
                if (font != null) ps.font = font;
                GUI.color = new Color(0.85f, 0.83f, 0.78f, 0.8f);
                GUI.Label(new Rect(w * 0.3f, h * 0.62f, w * 0.4f, 40 * k), "[E] o'qish", ps);
                GUI.color = Color.white;
            }
            if (afterUntil > Time.time && open == null)
            {
                var asx = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(28 * k), wordWrap = true };
                if (font != null) asx.font = font;
                GUI.color = new Color(0.9f, 0.88f, 0.82f, Mathf.Clamp01(afterUntil - Time.time));
                GUI.Label(new Rect(w * 0.15f, h * 0.80f, w * 0.7f, 80 * k), afterLine, asx);
                GUI.color = Color.white;
            }
            if (open != this) return;
            GUI.depth = -100;
            // the page rises from below and sways a little in the hands
            float rise = pickup ? Mathf.Clamp01((anim - 0.5f) / 0.5f) : anim;
            rise = Mathf.SmoothStep(0f, 1f, rise);
            if (rise <= 0.001f) return;
            float sway = Mathf.Sin(Time.time * 1.3f) * 6f * k, bob = Mathf.Sin(Time.time * 2.1f) * 4f * k;
            float yOff = (1f - rise) * h * 0.9f + bob;
            var mtx = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Sin(Time.time * 0.9f) * 1.2f + (1f - rise) * 8f, new Vector2(w * 0.5f, h * 0.5f + yOff));
            var e = NBStreetLore.Get(loreId);
            if (paper == null) { paper = new Texture2D(1, 1); paper.SetPixel(0, 0, Color.white); paper.Apply(); }
            GUI.matrix = mtx;
            GUI.color = new Color(0, 0, 0, 0.6f * rise); GUI.DrawTexture(new Rect(0, 0, w, h), paper);
            GUIUtility.RotateAroundPivot(Mathf.Sin(Time.time * 0.9f) * 1.2f + (1f - rise) * 8f, new Vector2(w * 0.5f, h * 0.5f + yOff));
            if (page != null)
            {
                // the real page, held in front of you; the key lines repeat as a subtitle below
                float ph = h * 0.86f, pw = ph * page.width / page.height;
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(w * 0.5f - pw * 0.5f + sway, h * 0.07f + yOff, pw, ph), page);
                GUI.matrix = mtx;
                var ss = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, fontSize = Mathf.RoundToInt(24 * k), wordWrap = true };
                if (font != null) ss.font = font;
                var e2 = NBStreetLore.Get(loreId);
                float bx = w * 0.5f + pw * 0.5f + 30 * k;
                GUI.color = new Color(0.9f, 0.88f, 0.82f, rise);
                GUI.Label(new Rect(bx, h * 0.2f, w - bx - 30 * k, h * 0.6f), e2.title + "\n\n" + e2.body, ss);
                GUI.Label(new Rect(bx, h * 0.86f, w - bx - 30 * k, 40 * k), "[E] / sichqoncha — tushirish", ss);
                GUI.color = Color.white;
                return;
            }
            Color bg, fg;
            switch (e.kind)
            {
                case NBStreetLore.Kind.Graffiti: bg = new Color(0.32f, 0.31f, 0.29f); fg = new Color(0.75f, 0.12f, 0.1f); break;
                case NBStreetLore.Kind.Radio: bg = new Color(0.06f, 0.07f, 0.065f); fg = new Color(0.6f, 0.85f, 0.6f); break;
                case NBStreetLore.Kind.Note: bg = new Color(0.86f, 0.84f, 0.76f); fg = new Color(0.12f, 0.14f, 0.3f); break;
                default: bg = new Color(0.8f, 0.77f, 0.68f); fg = new Color(0.1f, 0.09f, 0.08f); break;
            }
            Rect r = new Rect(w * 0.5f - 380 * k + sway, h * 0.5f - 300 * k + yOff, 760 * k, 600 * k);
            GUI.color = bg; GUI.DrawTexture(r, paper);
            var ts = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(30 * k), fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.UpperCenter };
            var bs = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(e.kind == NBStreetLore.Kind.Graffiti ? 64 * k : 25 * k), wordWrap = true, alignment = e.kind == NBStreetLore.Kind.Graffiti ? TextAnchor.MiddleCenter : TextAnchor.UpperLeft };
            if (font != null) { ts.font = font; bs.font = font; }
            ts.normal.textColor = fg; bs.normal.textColor = fg;
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 40 * k, r.y + 30 * k, r.width - 80 * k, 50 * k), e.title, ts);
            GUI.Label(new Rect(r.x + 50 * k, r.y + 100 * k, r.width - 100 * k, r.height - 150 * k), e.body, bs);
            var cs = new GUIStyle(bs) { fontSize = Mathf.RoundToInt(20 * k), alignment = TextAnchor.LowerRight };
            cs.normal.textColor = new Color(fg.r, fg.g, fg.b, 0.6f);
            GUI.Label(new Rect(r.x, r.y, r.width - 30 * k, r.height - 20 * k), "[E] / sichqoncha — yopish", cs);
            GUI.matrix = mtx;
        }
    }
}
