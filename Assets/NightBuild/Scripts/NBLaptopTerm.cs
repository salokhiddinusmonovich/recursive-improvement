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
            expect = want; input = ""; done = false; typing = true;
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
            var c = NBAudio.KeyClick();
            Vector3 at = night != null && night.laptop != null ? night.laptop.position : transform.position;
            NBSoundtrack.Play3D(c, at, Random.Range(0.35f, 0.5f), Random.Range(0.92f, 1.1f), 6f, 0.4f);
        }

        void Submit()
        {
            string cmd = input.Trim().ToLowerInvariant(); input = "";
            lines.Add("<color=#b8ffc4>&gt; " + cmd + "</color>");
            if (cmd == expect) { done = true; Debug.Log("NBTERM ran " + cmd); return; }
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
                    else Print("buyruq topilmadi: " + cmd, "#c9a24a");
                    break;
            }
        }

        void OnGUI()
        {
            if (!typing) return;
            var e = Event.current;
            if (e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Key(); Submit(); e.Use(); return; }
            if (e.keyCode == KeyCode.Backspace) { if (input.Length > 0) input = input.Substring(0, input.Length - 1); Key(); e.Use(); return; }
            if (e.keyCode == KeyCode.Tab)
            {
                foreach (var c in Commands) if (input.Length > 0 && c.StartsWith(input.ToLowerInvariant())) { input = c; break; }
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
            if (typing) sb.Append("<color=#b8ffc4>&gt; ").Append(input).Append(Mathf.Repeat(Time.time, 1f) < 0.55f ? "█" : " ").Append("</color>");
            tm.text = sb.ToString().Replace("&gt;", ">");
            cam.Render();
        }

        IEnumerator CreepLine(string s)
        {
            Show(true);
            lines.Add(""); int idx = lines.Count - 1;
            for (int i = 1; i <= s.Length; i++)
            {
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
