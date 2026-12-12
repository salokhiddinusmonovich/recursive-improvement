using UnityEngine;

namespace NightBuild
{
    /// HUD for the new actions and scares, drawn on top of NBGameUI (IMGUI, no Canvas needed).
    public class NBActionsUI : MonoBehaviour
    {
        NBNightManager night;
        Font mono;
        GUIStyle sSmall, sHint, sNoteTitle, sNoteBody, sRobotNote, sPhone, sDialog, sBig;
        Texture2D white;
        int lastH;

        void Start()
        {
            night = NBNightManager.Instance;
            mono = Resources.Load<Font>("NBMono");
            if (mono == null) mono = Font.CreateDynamicFontFromOSFont(new[] { "DejaVu Sans Mono", "Ubuntu Mono", "Liberation Mono", "Consolas" }, 18);
            white = Texture2D.whiteTexture;
        }

        void Styles()
        {
            if (sSmall != null && lastH == Screen.height) return;
            lastH = Screen.height;
            float k = Screen.height / 1080f;
            sSmall = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(18 * k) };
            sSmall.normal.textColor = new Color(0.75f, 0.75f, 0.7f, 0.85f);
            sHint = new GUIStyle(sSmall) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(20 * k) };
            sBig = new GUIStyle(sHint) { fontSize = Mathf.RoundToInt(26 * k), fontStyle = FontStyle.Bold };
            sBig.normal.textColor = new Color(0.95f, 0.85f, 0.8f);
            sNoteTitle = new GUIStyle { fontSize = Mathf.RoundToInt(30 * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            sNoteTitle.normal.textColor = new Color(0.12f, 0.1f, 0.25f);
            sNoteBody = new GUIStyle { fontSize = Mathf.RoundToInt(23 * k), wordWrap = true, alignment = TextAnchor.UpperLeft, fontStyle = FontStyle.Italic };
            sNoteBody.normal.textColor = new Color(0.12f, 0.1f, 0.25f);
            sRobotNote = new GUIStyle(sNoteBody) { font = mono, fontStyle = FontStyle.Bold };
            sRobotNote.normal.textColor = new Color(0.55f, 0.04f, 0.03f);
            sPhone = new GUIStyle { fontSize = Mathf.RoundToInt(19 * k), wordWrap = true };
            sPhone.normal.textColor = Color.white;
            sDialog = new GUIStyle { fontSize = Mathf.RoundToInt(17 * k), wordWrap = true };
            sDialog.normal.textColor = new Color(0.1f, 0.1f, 0.1f);
        }

        void Rect(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        void Bar(Rect r, float v, Color c)
        {
            Rect(r, new Color(0, 0, 0, 0.5f));
            Rect(new Rect(r.x + 1, r.y + 1, (r.width - 2) * Mathf.Clamp01(v), r.height - 2), c);
        }

        void OnGUI()
        {
            if (night == null) { night = NBNightManager.Instance; if (night == null) return; }
            GUI.depth = -10;
            Styles();
            float W = Screen.width, H = Screen.height, k = H / 1080f;

            var x = NBExtraScares.Instance;
            if (x != null && x.CrashOn) { DrawCrash(W, H, k, x); return; }

            var photo = NBPhotoCamera.Instance;
            if (photo != null && photo.FlashWhite > 0f) Rect(new Rect(0, 0, W, H), new Color(1, 1, 1, photo.FlashWhite * 0.85f));

            if (night.State != NBNightManager.GameState.Playing || night.InCutscene) return;

            if (x != null && x.WebcamOn) DrawWebcam(W, H, k, x);
            if (night.TerminalOpen) return;

            var notes = NBNotes.Instance;
            if (notes != null && notes.CurrentPage.HasValue) { DrawNote(W, H, k, notes.CurrentPage.Value); return; }

            // breath-holding vignette
            var br = NBBreath.Instance;
            if (br != null && (br.Holding || br.Air < 0.999f))
            {
                float v = br.Holding ? (1f - br.Air) * 0.55f + 0.12f : 0f;
                if (v > 0f) { Rect(new Rect(0, 0, W, H * 0.08f), new Color(0, 0, 0, v)); Rect(new Rect(0, H * 0.92f, W, H * 0.08f), new Color(0, 0, 0, v)); }
                Bar(new Rect(W / 2 - 110 * k, H * 0.78f + 30 * k, 220 * k, 10 * k), br.Air, br.Air < 0.25f ? new Color(1f, 0.3f, 0.25f) : new Color(0.6f, 0.8f, 1f, 0.9f));
                GUI.Label(new Rect(0, H * 0.78f, W, 26 * k), NBLoc.T(br.Holding ? "sc_holding" : "sc_air"), sHint);
            }

            // inventory, bottom-left: only while TAB is held
            float y = H - 128 * k;
            if (NBInput.Held(NBKey.Tab)) {
            var fl = NBFlashlight.Instance;
            if (fl != null)
            {
                GUI.Label(new Rect(28 * k, y, 300 * k, 24 * k), NBLoc.T(fl.On ? "sc_light_on" : "sc_light_off"), sSmall);
                Bar(new Rect(240 * k, y + 6 * k, 110 * k, 10 * k), fl.Battery, fl.Battery < 0.15f ? new Color(1f, 0.3f, 0.2f) : new Color(1f, 0.85f, 0.5f, 0.85f));
            }
            if (photo != null) GUI.Label(new Rect(28 * k, y + 26 * k, 400 * k, 24 * k), NBLoc.T("sc_photos", photo.film), sSmall);
            var fuse = NBFuseBox.Instance;
            if (fuse != null) GUI.Label(new Rect(28 * k, y + 52 * k, 400 * k, 24 * k), NBLoc.T("sc_fuses", fuse.spareFuses), sSmall);
            if (notes != null) GUI.Label(new Rect(28 * k, y + 78 * k, 400 * k, 24 * k), NBLoc.T("sc_notes", notes.Found, notes.Total), sSmall);
            if (NBThrow.Instance != null) GUI.Label(new Rect(28 * k, y - 26 * k, 400 * k, 24 * k), NBLoc.T("sc_bolts", NBThrow.Instance.bolts), sSmall);
            }
            if (night.BreakerTripped && Mathf.Repeat(Time.time, 1f) < 0.6f)
            {
                var red = new GUIStyle(sSmall); red.normal.textColor = new Color(1f, 0.3f, 0.25f);
                GUI.Label(new Rect(28 * k, 112 * k, 600 * k, 30 * k), NBLoc.T("sc_breaker"), red);
            }

            // objective line under the clock and power
            var th = NBThoughts.Instance;
            if (th != null && !string.IsNullOrEmpty(th.Objective) && NBInput.Held(NBKey.Tab))
            {
                var os = new GUIStyle(sSmall) { wordWrap = true }; os.normal.textColor = new Color(1f, 0.85f, 0.5f, 0.9f);
                GUI.Label(new Rect(28 * k, 80 * k, 760 * k, 30 * k), NBLoc.T("obj_label") + ":  " + th.Objective, os);
            }
            // the voice on the phone, and the radio broadcast
            var phc = NBPhoneCall.Instance; var rad = NBRadio.Instance;
            string extLine = phc != null && phc.LineLeft > 0f ? NBLoc.T("sc_phone_label") + ":  " + phc.Line : rad != null && rad.BroadcastLeft > 0f ? NBLoc.T("sc_radio_label") + ":  " + rad.Broadcast : null;
            if (extLine != null)
            {
                var es = new GUIStyle(sHint) { wordWrap = true, fontSize = Mathf.RoundToInt(23 * k) };
                es.normal.textColor = new Color(1f, 0.75f, 0.45f);
                Rect(new Rect(W * 0.15f, H * 0.78f - 4 * k, W * 0.7f, 40 * k), new Color(0, 0, 0, 0.45f));
                GUI.Label(new Rect(W * 0.15f, H * 0.78f, W * 0.7f, 32 * k), extLine, es);
            }

            // inner-voice subtitle
            if (th != null && !string.IsNullOrEmpty(th.Subtitle) && th.SubtitleAlpha > 0f)
            {
                var ss = new GUIStyle(sHint) { fontStyle = FontStyle.Italic, wordWrap = true, fontSize = Mathf.RoundToInt(23 * k) };
                ss.normal.textColor = new Color(0.8f, 0.9f, 1f, th.SubtitleAlpha);
                Rect(new Rect(W * 0.2f, H * 0.845f - 4 * k, W * 0.6f, 40 * k), new Color(0, 0, 0, 0.35f * th.SubtitleAlpha));
                GUI.Label(new Rect(W * 0.2f, H * 0.845f, W * 0.6f, 32 * k), "\u201C" + th.Subtitle + "\u201D", ss);
            }

            // prompts (below NBGameUI's)
            float py = H * 0.62f + 70 * k;
            var hide = NBHiding.Instance;
            var it = NBInteraction.Instance;
            if (hide != null && NBHiding.Hidden)
            {
                if (hide.Searching)
                {
                    GUI.Label(new Rect(0, H * 0.3f, W, 40 * k), NBLoc.T("sc_search"), sBig);
                    Bar(new Rect(W / 2 - 150 * k, H * 0.3f + 44 * k, 300 * k, 8 * k), hide.Suspicion, new Color(0.9f, 0.15f, 0.1f));
                }
                else GUI.Label(new Rect(0, py, W, 28 * k), NBLoc.T("sc_crawl_out"), sHint);
            }
            else if (hide != null && hide.CanHide()) GUI.Label(new Rect(0, py, W, 28 * k), NBLoc.T("sc_hide"), sHint);
            if (it != null && it.Target != null)
            {
                GUI.Label(new Rect(0, py + 30 * k, W, 28 * k), it.Target.Prompt, sHint);
                if (it.HoldProgress > 0f) Bar(new Rect(W / 2 - 80 * k, py + 60 * k, 160 * k, 6 * k), it.HoldProgress, new Color(1, 1, 1, 0.8f));
            }

            // listening meter
            if (x != null && x.Listening)
                Bar(new Rect(W / 2 - 150 * k, H * 0.2f + 40 * k, 300 * k, 8 * k), x.ListenLevel, new Color(0.9f, 0.2f, 0.15f));

            // chase warning
            var ch = NBChase.Instance;
            if (ch != null && ch.Active && Mathf.Repeat(Time.time, 0.5f) < 0.3f)
            {
                var r = new GUIStyle(sBig); r.normal.textColor = new Color(1f, 0.2f, 0.15f);
                GUI.Label(new Rect(0, 30 * k, W, 40 * k), NBLoc.T("sc_run"), r);
            }

            // director hint
            var d = NBDirector.Instance;
            if (d != null && d.HintLeft > 0f && !string.IsNullOrEmpty(d.HintText))
            {
                var c = sHint.normal.textColor;
                var hs = new GUIStyle(sHint); hs.normal.textColor = new Color(c.r, c.g, c.b, Mathf.Clamp01(d.HintLeft));
                GUI.Label(new Rect(0, H * 0.2f, W, 32 * k), d.HintText, hs);
            }

            // phone notification, top-right
            if (x != null && x.PhoneTime < 5f && !string.IsNullOrEmpty(x.PhoneText))
            {
                float slide = Mathf.Clamp01(x.PhoneTime * 4f) * Mathf.Clamp01((5f - x.PhoneTime) * 3f);
                var pr = new Rect(W - (380 * k + 20 * k) * slide, 30 * k, 360 * k, 80 * k);
                Rect(pr, new Color(0.12f, 0.12f, 0.14f, 0.92f));
                GUI.Label(new Rect(pr.x + 14 * k, pr.y + 8 * k, pr.width - 28 * k, 22 * k), NBLoc.T("sc_messages"), sSmall);
                GUI.Label(new Rect(pr.x + 14 * k, pr.y + 32 * k, pr.width - 28 * k, 44 * k), x.PhoneText, sPhone);
            }

            // the photo, bottom-right, like a polaroid
            if (photo != null && photo.Photo != null && photo.PhotoAge < 4.5f)
            {
                float a = photo.PhotoAge;
                float slide = Mathf.SmoothStep(0, 1, Mathf.Clamp01(a * 2.5f)) * Mathf.Clamp01((4.5f - a) * 2f);
                float pw = 300 * k, ph = 260 * k;
                var frame = new Rect(W - (pw + 30 * k) * slide, H - ph - 40 * k, pw, ph);
                Rect(frame, new Color(0.93f, 0.92f, 0.88f));
                // develops from dark to full over ~1.2 s
                float dev = Mathf.Clamp01(a / 1.2f);
                var img = new Rect(frame.x + 12 * k, frame.y + 12 * k, pw - 24 * k, ph - 64 * k);
                var o = GUI.color; GUI.color = new Color(dev, dev, dev * 0.95f, 1f);
                GUI.DrawTexture(img, photo.Photo, ScaleMode.ScaleAndCrop);
                GUI.color = o;
                var cap = new GUIStyle(sNoteBody) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(18 * k) };
                GUI.Label(new Rect(frame.x, frame.yMax - 50 * k, pw, 44 * k), photo.LastPhotoHaunted && dev >= 1f ? NBLoc.T("sc_whotook") : night.ClockText, cap);
            }
        }

        void DrawNote(float W, float H, float k, NBNotes.Page p)
        {
            Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
            float pw = Mathf.Min(720 * k, W * 0.6f), ph = H * 0.72f;
            var r = new Rect((W - pw) / 2, (H - ph) / 2, pw, ph);
            Rect(r, new Color(0.9f, 0.88f, 0.8f));
            for (float ly = r.y + 90 * k; ly < r.yMax - 20 * k; ly += 34 * k) Rect(new Rect(r.x + 20 * k, ly, r.width - 40 * k, 1), new Color(0.4f, 0.5f, 0.8f, 0.25f));
            Rect(new Rect(r.x + 60 * k, r.y, 1.5f, r.height), new Color(0.85f, 0.3f, 0.3f, 0.35f));
            var title = p.robot ? sRobotNote : sNoteTitle;
            GUI.Label(new Rect(r.x + 75 * k, r.y + 30 * k, r.width - 100 * k, 50 * k), p.Title, title);
            string body = p.robot && Random.value < 0.03f ? Garble(p.Body) : p.Body;
            GUI.Label(new Rect(r.x + 75 * k, r.y + 95 * k, r.width - 110 * k, r.height - 130 * k), body, p.robot ? sRobotNote : sNoteBody);
            GUI.Label(new Rect(0, r.yMax + 14 * k, W, 26 * k), NBLoc.T("sc_put_down"), sHint);
        }

        static string Garble(string s)
        {
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++) if (c[i] != '\n' && Random.value < 0.1f) c[i] = "#@%&$!?*"[Random.Range(0, 8)];
            return new string(c);
        }

        void DrawWebcam(float W, float H, float k, NBExtraScares x)
        {
            if (x.WebcamRT == null) return;
            float jitter = Random.value < 0.1f ? Random.Range(-8f, 8f) * k : 0f;
            var r = new Rect(W * 0.1f + jitter, H * 0.1f, W * 0.8f, H * 0.8f);
            Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            var o = GUI.color; GUI.color = new Color(0.75f, 0.85f, 0.75f);
            GUI.DrawTexture(r, x.WebcamRT, ScaleMode.ScaleAndCrop);
            GUI.color = o;
            for (float ly = r.y; ly < r.yMax; ly += 3 * k) Rect(new Rect(r.x, ly, r.width, 1), new Color(0, 0, 0, 0.25f));
            var red = new GUIStyle(sBig) { alignment = TextAnchor.UpperLeft }; red.normal.textColor = new Color(1f, 0.15f, 0.1f);
            GUI.Label(new Rect(r.x + 24 * k, r.y + 18 * k, 600 * k, 40 * k), (Mathf.Repeat(Time.time, 1f) < 0.6f ? "● " : "  ") + NBLoc.T("sc_rec"), red);
            string who = System.Environment.UserName;
            if (string.IsNullOrEmpty(who) || who.Length > 20) who = NBLoc.T("sc_you");
            GUI.Label(new Rect(r.x + 24 * k, r.yMax - 50 * k, 900 * k, 40 * k), NBLoc.T("sc_subject", who.ToUpperInvariant(), 95 + (int)(Time.time * 7f) % 40), red);
        }

        void DrawCrash(float W, float H, float k, NBExtraScares x)
        {
            if (x.FrozenFrame != null) GUI.DrawTexture(new Rect(0, 0, W, H), x.FrozenFrame);
            Rect(new Rect(0, 0, W, H), new Color(1, 1, 1, 0.12f)); // the "not responding" wash
            float dw = 520 * k, dh = 190 * k;
            var r = new Rect((W - dw) / 2, (H - dh) / 2, dw, dh);
            Rect(new Rect(r.x + 4 * k, r.y + 4 * k, dw, dh), new Color(0, 0, 0, 0.35f));
            Rect(r, new Color(0.94f, 0.94f, 0.94f));
            Rect(new Rect(r.x, r.y, dw, 34 * k), new Color(0.24f, 0.24f, 0.26f));
            var t = new GUIStyle(sDialog); t.normal.textColor = Color.white;
            GUI.Label(new Rect(r.x + 12 * k, r.y + 8 * k, dw, 24 * k), x.CrashTaunt ? "UNIT-7" : "Recursive Improvement", t);
            string msg = NBLoc.T(x.CrashTaunt ? "sc_crash_taunt" : "sc_crash_msg");
            var body = new GUIStyle(sDialog);
            if (x.CrashTaunt) body.normal.textColor = new Color(0.7f, 0.05f, 0.05f);
            GUI.Label(new Rect(r.x + 20 * k, r.y + 48 * k, dw - 40 * k, 90 * k), msg, body);
            Rect(new Rect(r.xMax - 240 * k, r.yMax - 48 * k, 100 * k, 32 * k), new Color(0.85f, 0.85f, 0.85f));
            Rect(new Rect(r.xMax - 125 * k, r.yMax - 48 * k, 110 * k, 32 * k), new Color(0.85f, 0.85f, 0.85f));
            var b = new GUIStyle(sDialog) { alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(r.xMax - 240 * k, r.yMax - 48 * k, 100 * k, 32 * k), NBLoc.T("sc_wait"), b);
            GUI.Label(new Rect(r.xMax - 125 * k, r.yMax - 48 * k, 110 * k, 32 * k), NBLoc.T("sc_quit"), b);
        }
    }
}
