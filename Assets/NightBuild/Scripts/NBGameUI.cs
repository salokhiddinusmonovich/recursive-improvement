using System.Text;
using UnityEngine;

namespace NightBuild
{
    /// All on-screen UI, drawn with IMGUI so it needs no Canvas setup:
    /// title screen, small HUD, the laptop terminal, and the end screens.
    public class NBGameUI : MonoBehaviour
    {
        public static bool SubsOn = true;
        public static float SubScale = 1f;   // loaded by NBPrefs

        NBNightManager night;
        Font mono;
        GUIStyle sTitle, sBody, sSmall, sTerm, sHint, sCenter;
        Texture2D white;
        int lastW;

        void Start()
        {
            night = NBNightManager.Instance;
            // bundled DejaVu Sans Mono (Resources/NBMono.ttf); OS lookup by name fails on Linux ("Book" vs "Regular")
            mono = Resources.Load<Font>("NBMono");
            if (mono == null) mono = Font.CreateDynamicFontFromOSFont(new[] { "DejaVu Sans Mono", "Ubuntu Mono", "Liberation Mono", "Consolas", "Courier New" }, 18);
            white = Texture2D.whiteTexture;
            if (GetComponent<NBMenu>() == null) gameObject.AddComponent<NBMenu>();
            if (!NBStorySimple.On && GetComponent<NBStoryV1>() == null) gameObject.AddComponent<NBStoryV1>();
        }

        void Styles()
        {
            if (sTitle != null && lastW == Screen.width) return;
            lastW = Screen.width;
            float k = Screen.height / 1080f;
            sTitle = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(58 * k), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            sTitle.normal.textColor = new Color(0.85f, 0.1f, 0.08f);
            sBody = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(24 * k), alignment = TextAnchor.UpperCenter, wordWrap = true };
            sBody.normal.textColor = new Color(0.8f, 0.8f, 0.78f);
            sCenter = new GUIStyle(sBody) { alignment = TextAnchor.MiddleCenter };
            sSmall = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(20 * k) };
            sSmall.normal.textColor = new Color(0.75f, 0.75f, 0.7f, 0.85f);
            sTerm = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(21 * k), wordWrap = true, richText = true };
            sTerm.normal.textColor = new Color(0.35f, 1f, 0.5f);
            sHint = new GUIStyle(sSmall) { alignment = TextAnchor.MiddleCenter };
        }

        void Rect(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = old;
        }

        /// Hint text with a soft dark drop shadow, so it reads over bright spots (the ceiling bulb, the lamp).
        static void Shadowed(Rect r, string text, GUIStyle st)
        {
            var c = st.normal.textColor;
            st.normal.textColor = new Color(0f, 0f, 0f, 0.75f * c.a);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, st);
            st.normal.textColor = c;
            GUI.Label(r, text, st);
        }

        void OnGUI()
        {
            if (night == null) { night = NBNightManager.Instance; if (night == null) return; }
            Styles();
            float W = Screen.width, H = Screen.height, k = H / 1080f;

            if (night.InCutscene)
            {
                DrawCutscene(W, H, k);
                return;
            }

            switch (night.State)
            {
                case NBNightManager.GameState.Intro: DrawIntro(W, H, k); return;
                case NBNightManager.GameState.Caught: DrawEnd(W, H, k, true); return;
                case NBNightManager.GameState.Ending: DrawEnd(W, H, k, false); return;
            }

            // HUD: hidden by default like the film; hold TAB for clock, power and controls
            bool info = NBInput.Held(NBKey.Tab) && !night.TerminalOpen;
            if (info) {
            string power = Mathf.CeilToInt(night.Power * 100f) + "%";
            GUI.Label(new Rect(28 * k, 22 * k, 600 * k, 30 * k), night.ClockText, sSmall);
            var pc = night.Power < 0.2f ? new Color(1f, 0.3f, 0.25f) : sSmall.normal.textColor;
            var ps = new GUIStyle(sSmall); ps.normal.textColor = pc;
            GUI.Label(new Rect(28 * k, 50 * k, 700 * k, 30 * k), NBLoc.T("ui_power") + " " + power + "   " + NBLoc.T(night.LampOn ? "ui_lampon" : "ui_lampoff"), ps);
            Shadowed(new Rect(0, H * 0.88f, W, 30 * k), NBLoc.T("ui_controls"), sHint);
            }

            // crosshair dot
            Rect(new Rect(W / 2 - 1.5f * k, H / 2 - 1.5f * k, 3 * k, 3 * k), new Color(1, 1, 1, 0.2f));

            if (night.TerminalOpen) { DrawTerminal(W, H, k); return; }

            if (night.CanUseLaptop()) GUI.Label(new Rect(0, H * 0.62f, W, 30 * k), NBLoc.T("ui_laptop"), sHint);
            if (night.CanUseLamp()) GUI.Label(new Rect(0, H * 0.62f + 32 * k, W, 30 * k), NBLoc.T(night.LampOn ? "ui_lamp_off" : "ui_lamp_on"), sHint);
            if (night.HasUnread && Mathf.Repeat(Time.time, 1.2f) < 0.8f)
                Shadowed(new Rect(0, H * 0.8f, W, 30 * k), NBLoc.T("ui_newmsg"), sHint);
            if (night.Elapsed < 12f && !info)
                Shadowed(new Rect(0, H * 0.85f, W, 30 * k), NBLoc.T("ui_tabinfo"), sHint);
        }

        void DrawCutscene(float W, float H, float k)
        {
            var cine = night.cine;
            float bar = H * 0.11f;
            if (!NBStorySimple.On) { Rect(new Rect(0, 0, W, bar), Color.black); Rect(new Rect(0, H - bar, W, bar), Color.black); }
            if (cine != null && cine.Card != null)
            {
                Rect(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, cine.Card == " " ? cine.CardAlpha : 1f));
                var cs = new GUIStyle(sCenter); cs.wordWrap = true; cs.fontSize = Mathf.RoundToInt(26 * k);
                cs.normal.textColor = new Color(0.92f, 0.9f, 0.86f, cine.CardAlpha);
                GUI.Label(new Rect(W * 0.15f, H * 0.35f, W * 0.7f, H * 0.3f), cine.Card, cs);
                if (Time.timeSinceLevelLoad > 2f) GUI.Label(new Rect(0, H - 40 * k, W, 30 * k), NBLoc.T("ui_skip"), sHint);   // never on the first black
            }
            if (cine != null && !string.IsNullOrEmpty(cine.Subtitle))
            {
                var st = new GUIStyle(sCenter); st.fontSize = Mathf.RoundToInt(st.fontSize * SubScale);
                if (!SubsOn) goto noSubs;
                if (cine.Subtitle.StartsWith("UNIT-7")) st.normal.textColor = new Color(1f, 0.35f, 0.3f);
                else if (cine.Subtitle.StartsWith(">") || cine.Subtitle.StartsWith("ACCESS")) st.normal.textColor = new Color(0.35f, 1f, 0.5f);
                GUI.Label(new Rect(0, H - bar, W, bar), cine.Subtitle, st);
                noSubs:;
            }
            if (night.State == NBNightManager.GameState.Playing && night.Elapsed < 1f)
                GUI.Label(new Rect(0, 0, W, bar), NBLoc.T("ui_skip"), sHint);
        }

        void DrawIntro(float W, float H, float k)
        {
            return;   // NBMenu draws the language screen and the main menu over the room
#pragma warning disable CS0162
            Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.82f));
            GUI.Label(new Rect(0, H * 0.18f, W, 90 * k), NBCredits.GameTitle, sTitle);
            var dev = new GUIStyle(sHint); dev.normal.textColor = new Color(0.75f, 0.72f, 0.68f, 0.9f);
            GUI.Label(new Rect(0, H * 0.18f + 80 * k, W, 30 * k), NBLoc.T("ui_devby", NBCredits.Developer.ToUpperInvariant()), dev);
            GUI.Label(new Rect(0, H * 0.18f + 108 * k, W, 30 * k), NBCredits.Contact, dev);
            string body = NBLoc.T("ui_intro");
            GUI.Label(new Rect(W * 0.15f, H * 0.33f, W * 0.7f, H * 0.5f), body, sBody);
            var ls = new GUIStyle(sHint); ls.normal.textColor = new Color(1f, 0.85f, 0.5f);
            GUI.Label(new Rect(0, H * 0.78f, W, 40 * k), NBLoc.T("ui_lang") + "     ▶ " + NBLoc.LangNames[(int)NBLoc.Lang], ls);
            if (Mathf.Repeat(Time.time, 1.4f) < 1f)
                GUI.Label(new Rect(0, H * 0.85f, W, 40 * k), NBLoc.T("ui_begin"), sCenter);
        }

        void DrawEnd(float W, float H, float k, bool caught)
        {
            float t = night.EndTimer;
            float fade = caught ? Mathf.Clamp01((t - 0.1f) * 3f) : Mathf.Clamp01(t * 0.6f);
            Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, fade));
            if (t < (caught ? 0.8f : 1.5f)) return;
            var title = new GUIStyle(sTitle);
            if (!caught) title.normal.textColor = new Color(0.85f, 0.85f, 0.8f);
            if (caught) title.contentOffset = new Vector2(Random.Range(-3f, 3f) * k, Random.Range(-2f, 2f) * k);
            GUI.Label(new Rect(0, H * 0.25f, W, 90 * k), night.EndTitle, title);
            GUI.Label(new Rect(W * 0.2f, H * 0.4f, W * 0.6f, H * 0.4f), night.EndText, sBody);
            if (t > 2.5f) GUI.Label(new Rect(0, H * 0.85f, W, 40 * k), NBLoc.T("ui_again"), sCenter);
            if (t > 2.5f) GUI.Label(new Rect(0, H * 0.93f, W, 30 * k), NBLoc.T("ui_credits", NBCredits.Developer) + "  ·  " + NBCredits.Contact, sHint);
        }

        bool ScreenRectOfLaptop(float W, float H, out Rect r)
        {
            r = default;
            var cam = Camera.main; var rend = night.laptopScreenRenderer;
            if (cam == null || rend == null) return false;
            var b = rend.bounds; float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var sp = cam.WorldToScreenPoint(c);
                if (sp.z <= 0f) return false;
                float sx = sp.x / Screen.width * W, sy = (1f - sp.y / Screen.height) * H;
                x0 = Mathf.Min(x0, sx); x1 = Mathf.Max(x1, sx); y0 = Mathf.Min(y0, sy); y1 = Mathf.Max(y1, sy);
            }
            r = UnityEngine.Rect.MinMaxRect(Mathf.Max(0, x0), Mathf.Max(0, y0), Mathf.Min(W, x1), Mathf.Min(H, y1));
            return r.width > 50 && r.height > 50;
        }

        void DrawTerminal(float W, float H, float k)
        {
            float tw = Mathf.Min(W * 0.62f, 1200 * k), th = H * 0.72f;
            var r = new Rect((W - tw) / 2, (H - th) / 2, tw, th);
            // on the laptop's own screen: fit the panel to where the screen is in the view
            Rect sr;
            if (ScreenRectOfLaptop(W, H, out sr) && sr.width > W * 0.28f) r = sr;
            int baseSize = sTerm.fontSize;
            sTerm.fontSize = Mathf.Clamp(Mathf.RoundToInt(r.height / 20.5f), 10, Mathf.RoundToInt(22 * k));
            Rect(r, new Color(0.01f, 0.035f, 0.02f, 0.82f));
            Rect(new Rect(r.x, r.y, r.width, 2 * k), new Color(0.3f, 1f, 0.45f, 0.5f));
            // scanlines
            for (float y = r.y; y < r.yMax; y += 4 * k) Rect(new Rect(r.x, y, r.width, 1), new Color(0, 0, 0, 0.18f));

            float pad = 22 * k;
            var inner = new Rect(r.x + pad, r.y + pad, r.width - pad * 2, r.height - pad * 2);
            float lineH = sTerm.lineHeight + 2;

            // options block at the bottom
            var opts = new StringBuilder();
            if (night.BusyTime > 0f)
            {
                int dots = (int)(Time.time * 3f) % 4;
                opts.Append("<color=#ffd166>").Append(night.BusyLabel).Append(new string('.', dots)).Append("</color>\n");
            }
            else
            {
                if (night.Pending != null)
                {
                    opts.Append("<color=#ffffff>[1]</color> ").Append(night.Pending.answerA).Append('\n');
                    opts.Append("<color=#ffffff>[2]</color> ").Append(night.Pending.answerB).Append('\n');
                }
                opts.Append("<color=#ffffff>[3]</color> " + NBLoc.T("term_diag") + "  <color=#2f8f4f>" + NBLoc.T("term_diag_hint", Mathf.RoundToInt(night.diagnosticCost * 100)) + "</color>\n");
                opts.Append("<color=#ffffff>[4]</color> " + NBLoc.T("term_reset") + "  <color=#2f8f4f>" + NBLoc.T("term_reset_hint", Mathf.RoundToInt(night.resetMotorCost * 100)) + "</color>\n");
            }
            opts.Append("<color=#2f8f4f>" + NBLoc.T("term_close") + "</color>");
            string optText = opts.ToString();
            float optH = sTerm.CalcHeight(new GUIContent(optText), inner.width);

            // log, newest at bottom
            float logH = inner.height - optH - 18 * k;
            var sb = new StringBuilder();
            float used = 0f;
            for (int i = night.Log.Count - 1; i >= 0; i--)
            {
                string line = Format(night.Log[i]);
                float h = sTerm.CalcHeight(new GUIContent(line), inner.width);
                if (used + h > logH) break;
                used += h;
                sb.Insert(0, line + "\n");
            }
            bool cursor = Mathf.Repeat(Time.time, 1f) < 0.5f;
            GUI.Label(new Rect(inner.x, inner.y + (logH - used), inner.width, used + lineH), sb.ToString() + (cursor ? "█" : ""), sTerm);
            Rect(new Rect(inner.x, inner.yMax - optH - 9 * k, inner.width, 1), new Color(0.3f, 1f, 0.45f, 0.3f));
            GUI.Label(new Rect(inner.x, inner.yMax - optH, inner.width, optH), optText, sTerm);
            sTerm.fontSize = baseSize;
        }

        string Format(string line)
        {
            if (line.StartsWith("UNIT-7:"))
            {
                string body = line.Substring(7);
                // the higher its awareness, the more its text glitches
                if (night.Awareness > 0.55f && Random.value < 0.02f) body = Glitch(body);
                return "<color=#ff5a4e>UNIT-7:</color>" + Escape(body);
            }
            if (line.StartsWith("SYS:")) return "<color=#2f8f4f>" + Escape(line) + "</color>";
            if (line.StartsWith(">")) return "<color=#e0ffe6>" + Escape(line) + "</color>";
            return Escape(line);
        }

        static string Escape(string s) { return s.Replace("<", "‹"); }

        static string Glitch(string s)
        {
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++) if (Random.value < 0.15f) c[i] = "#@%&$!?*"[Random.Range(0, 8)];
            return new string(c);
        }
    }
}
