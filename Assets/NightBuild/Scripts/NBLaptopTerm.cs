using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// The engineer's laptop as a real terminal: ZARYA-OS drawn into a RenderTexture on the laptop's own screen.
    /// You type commands (Tab completes, Enter runs); the revival waits for the right one at each step.
    /// Once UNIT-7 is awake it writes on it by itself, also while you are away from the desk.
    public class NBLaptopTerm : MonoBehaviour
    {
        public static NBLaptopTerm Instance { get; private set; }
        public static readonly string[] Commands = { "yordam", "unit7.boot", "ko'z.kalibrlash", "qo'l.test", "ovoz.yuklash", "diagnostika" };

        NBNightManager night;
        RenderTexture rt; Camera cam; TextMesh tm; Material sm; Texture oldBase, oldEm; bool shown;
        readonly List<string> lines = new List<string>();
        string input = ""; string expect; bool typing, done;
        public bool Typing => typing;
        public bool Awake_ { get; set; }          // UNIT-7 is on: it may write by itself
        public string Overlay;                    // a live block under the log (slider, waveform)
        float nextCreep = -1f;
        static readonly string[] creep = { "MEN SENI KO'RYAPMAN", "MENI O'CHIRASANMI?", "QAYERGA KETDING?", "SEN CHARCHADING.", "MEN HALI SHU YERDAMAN." };
        int creepI;

        public static NBLaptopTerm Ensure(NBNightManager n)
        {
            if (Instance != null) return Instance;
            var go = new GameObject("NBLaptopTerm");
            Instance = go.AddComponent<NBLaptopTerm>();
            Instance.Init(n);
            return Instance;
        }

        void Init(NBNightManager n)
        {
            night = n;
            // an orthographic camera far below the world films a TextMesh into the screen's texture
            var root = new GameObject("TermRig"); root.transform.SetParent(transform, false); root.transform.position = new Vector3(0f, -500f, 0f);
            rt = new RenderTexture(800, 500, 16) { name = "LaptopTerm" };
            cam = new GameObject("TermCam").AddComponent<Camera>(); cam.transform.SetParent(root.transform, false);
            cam.transform.localPosition = new Vector3(0, 0, -5f);
            cam.orthographic = true; cam.orthographicSize = 1f; cam.targetTexture = rt; cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.01f, 0.025f, 0.015f);
            cam.cullingMask = 1 << 31; cam.nearClipPlane = 0.1f; cam.farClipPlane = 20f;
            var tg = new GameObject("TermText"); tg.transform.SetParent(root.transform, false); tg.layer = 31;
            tg.transform.localPosition = new Vector3(-1.52f, 0.93f, 0f);
            tm = tg.AddComponent<TextMesh>();
            var font = Resources.Load<Font>("NBMono"); if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = font; tg.GetComponent<MeshRenderer>().material = font.material;
            tm.fontSize = 64; tm.characterSize = 0.0165f; tm.anchor = TextAnchor.UpperLeft; tm.richText = true;
            tm.color = new Color(0.55f, 1f, 0.62f);
            lines.Add("<color=#7fd88f>ZARYA-OS v9.4  //  NII «ZARYA»  //  UNIT-7 TEZKOR KONSOL</color>");
            lines.Add("<color=#4f8a5c>'yordam' — buyruqlar ro'yxati.  Tab — to'ldirish.</color>");
            lines.Add("");
        }

        public void Show(bool on)
        {
            var r = night != null ? night.ScreenRenderer : null; if (r == null) return;
            if (sm == null) { sm = r.material; oldBase = sm.HasProperty("_BaseMap") ? sm.GetTexture("_BaseMap") : null; oldEm = sm.HasProperty("_EmissionMap") ? sm.GetTexture("_EmissionMap") : null; }
            shown = on;
            if (on)
            {
                if (sm.HasProperty("_BaseMap")) sm.SetTexture("_BaseMap", rt);
                if (sm.HasProperty("_EmissionMap")) { sm.SetTexture("_EmissionMap", rt); sm.EnableKeyword("_EMISSION"); sm.SetColor("_EmissionColor", Color.white * 1.15f); }
            }
            else
            {
                if (sm.HasProperty("_BaseMap")) sm.SetTexture("_BaseMap", oldBase);
                if (sm.HasProperty("_EmissionMap")) sm.SetTexture("_EmissionMap", oldEm);
            }
        }

        public void Print(string s, string color = null)
        {
            foreach (var part in Wrap(s, 50)) lines.Add(color != null ? $"<color={color}>{part}</color>" : part);
            while (lines.Count > 15) lines.RemoveAt(3);
        }

        static IEnumerable<string> Wrap(string s, int n)
        {
            if (s.Length <= n) { yield return s; yield break; }
            for (int i = 0; i < s.Length; i += n) yield return s.Substring(i, Mathf.Min(n, s.Length - i));
        }

        /// Prints letter by letter, like a slow console.
        public IEnumerator Out(string s, string color = null, float perChar = 0.025f)
        {
            lines.Add(""); int idx = lines.Count - 1;
            for (int i = 1; i <= s.Length; i++)
            {
                lines[idx] = color != null ? $"<color={color}>{s.Substring(0, i)}</color>" : s.Substring(0, i);
                yield return new WaitForSeconds(perChar);
            }
            while (lines.Count > 15) lines.RemoveAt(3);
        }

        /// Waits until the player has typed and run `want` (other commands answer, but don't move on).
        public IEnumerator Run(string want, bool auto)
        {
            Show(true);
            expect = want; input = ""; done = false; typing = true; wrong = 0;
            // never leave the player guessing: the command for this step is on screen from the start
            // a new step starts on a clean screen: the previous step's output never lingers
            if (lines.Count > 3) lines.RemoveRange(3, lines.Count - 3);
            Print(">>> KEYINGI QADAM — yozing: " + want, "#e8ffb0");
            Print("    (Tab — to'ldirish, Enter — bajarish)", "#6f8a6f");
            if (auto)
            {
                yield return new WaitForSeconds(0.8f);
                foreach (char c in want) { input += c; Key(); yield return new WaitForSeconds(Random.Range(0.06f, 0.13f)); }
                yield return new WaitForSeconds(0.3f);
                Submit();
            }
            while (!done) yield return null;
            typing = false;
        }

        void Key()
        {
            var c = NBRealAudio.Interact("nb_ix_laptop_key") ?? NBAudio.KeyClick();
            Vector3 at = night != null && night.laptop != null ? night.laptop.position : transform.position;
            NBSoundtrack.Play3D(c, at, Random.Range(0.35f, 0.5f), Random.Range(0.92f, 1.1f), 6f, 0.4f);
        }

        int wrong;
        static string Norm(string x) => new string(System.Array.FindAll(x.ToLowerInvariant().ToCharArray(), ch => char.IsLetterOrDigit(ch)));
        static readonly System.Collections.Generic.Dictionary<string, string[]> Synonyms = new System.Collections.Generic.Dictionary<string, string[]>
        {
            ["unit7.boot"] = new[] { "unit7", "unit", "boot", "yoq", "yoqish", "ishgatushir", "start", "run", "on", "power", "unit7start", "unit7on", "yunit7" },
            ["ko'z.kalibrlash"] = new[] { "koz", "kalibrlash", "kalibr", "eye", "kozkalibr", "calibrate" },
            ["qo'l.test"] = new[] { "qol", "test", "arm", "qoltest", "hand" },
            ["ovoz.yuklash"] = new[] { "ovoz", "yuklash", "voice", "upload", "ovozyukla" },
        };
        /// Natural variants count: spacing/punctuation ignored, step synonyms, and up to 2 typos.
        bool Accepts(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return false;
            if (cmd == expect) return true;
            string n = Norm(cmd), e = Norm(expect);
            if (n.Length == 0) return false;
            if (n == e) return true;
            if (Synonyms.TryGetValue(expect, out var syn)) foreach (var sy in syn) if (n == sy) return true;
            return Lev(n, e) <= 2;
        }
        static int Lev(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i; for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++) for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Mathf.Min(Mathf.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        void Submit()
        {
            string cmd = input.Trim().ToLowerInvariant(); input = "";
            { Vector3 lp = night != null && night.laptop != null ? night.laptop.position : transform.position; NBRealAudio.PlayIx("nb_ix_laptop_enter", lp, 0.6f, 6f); }
            lines.Add("<color=#b8ffc4>&gt; " + cmd + "</color>");
            if (cmd == "") cmd = expect;   // the command is pre-typed in grey: Enter alone runs it, typing is optional   // the greyed hint: Enter accepts it
            if (cmd == "exit" || cmd == "exit()" || cmd == "chiqish" || cmd == "quit" || cmd == "q" || cmd == "esc")
            {
                // this step is part of the scene: it ends by itself once the command runs, so say exactly that
                Print("bu qadam buyruq bilan tugaydi — yozing: " + expect + "  (keyin o'zi chiqadi)", "#7fd88f");
                if (night != null && night.TerminalOpen) night.ForceCloseTerminal();
                return;
            }
            if (Accepts(cmd)) { done = true; Debug.Log("NBTERM ran " + cmd + " (for " + expect + ")"); return; }
            switch (cmd)
            {
                case "": break;
                case "yordam":
                    Print("buyruqlar:", "#7fd88f");
                    foreach (var c in Commands) if (c != "yordam") Print("  " + c);
                    break;
                case "diagnostika":
                    Print("motor shina 23/23 ... OK"); Print("neyron yadro ... OK"); Print("chap qo'l ... " + (expect == "qo'l.test" || expect == "ovoz.yuklash" ? "ULANGAN" : "YO'Q"));
                    Print("o'z-o'zini o'rganish: <color=#ff5a4a>CHEKLANMAGAN</color>");
                    break;
                default:
                    if (System.Array.IndexOf(Commands, cmd) >= 0) Print("hozir emas.", "#c9a24a");
                    else { Print("buyruq topilmadi: " + cmd, "#c9a24a"); Print("balki: " + expect + " ?", "#7fd88f"); }
                    wrong++;
                    break;
            }
        }

        void OnGUI()
        {
            if (!typing) return;
            var e = Event.current;
            if (e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Key(); Submit(); e.Use(); return; }
            if (e.keyCode == KeyCode.Escape) { Print("yozing: " + expect + "  [Enter] — keyin o'zi chiqadi", "#7fd88f"); e.Use(); return; }
            if (e.keyCode == KeyCode.Backspace) { if (input.Length > 0) input = input.Substring(0, input.Length - 1); Key(); e.Use(); return; }
            if (e.keyCode == KeyCode.Tab)
            {
                if (input.Length == 0 || expect.StartsWith(input.ToLowerInvariant())) input = expect;
                else foreach (var c in Commands) if (c.StartsWith(input.ToLowerInvariant())) { input = c; break; }
                Key(); e.Use(); return;
            }
            char ch = e.character;
            if (ch >= 32 && ch < 127 && input.Length < 40) { input += char.ToLowerInvariant(ch); Key(); e.Use(); }
        }

        void Update()
        {
            if (night == null) return;
            // unasked: once it is awake it writes, now and then, also while you are across the room
            if (Awake_)
            {
                if (nextCreep < 0f) nextCreep = Time.time + Random.Range(35f, 60f);
                if (Time.time > nextCreep && !typing)
                {
                    nextCreep = Time.time + Random.Range(45f, 90f);
                    StartCoroutine(CreepLine(creep[creepI++ % creep.Length]));
                }
            }
            float d = night.laptop != null && night.player != null ? Vector3.Distance(night.player.transform.position, night.laptop.position) : 0f;
            if (!shown || d > 7f) return;
            var sb = new System.Text.StringBuilder();
            foreach (var l in lines) sb.Append(l).Append('\n');
            if (!string.IsNullOrEmpty(Overlay)) sb.Append(Overlay).Append('\n');
            if (typing) { sb.Append("<color=#b8ffc4>&gt; ").Append(input).Append(Mathf.Repeat(Time.time, 1f) < 0.55f ? "█" : " ").Append("</color>"); if (input.Length == 0) sb.Append("<color=#5f6f5f>").Append(expect).Append("  [Enter]</color>"); }
            tm.text = sb.ToString().Replace("&gt;", ">");
            cam.Render();
        }

        IEnumerator CreepLine(string s)
        {
            Show(true);
            lines.Add(""); int idx = lines.Count - 1;
            for (int i = 1; i <= s.Length; i++)
            {
                if (idx >= lines.Count) { lines.Add(""); idx = lines.Count - 1; }   // the screen was cleared/trimmed under us
                lines[idx] = "<color=#ff5a4a>" + s.Substring(0, i) + "</color>";
                Key();
                yield return new WaitForSeconds(Random.Range(0.12f, 0.24f));
            }
            while (lines.Count > 15) lines.RemoveAt(3);
            Debug.Log("NBTERM unit7 typed " + s);
        }

        void OnDestroy() { if (Instance == this) Instance = null; if (rt != null) rt.Release(); }
    }
}
