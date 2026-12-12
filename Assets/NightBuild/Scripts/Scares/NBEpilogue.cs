using UnityEngine;

namespace NightBuild
{
    /// The cliffhanger after every ending: the laptop finishes an upload to "Site B",
    /// a message from someone called M. asks for the engineer, dozens of red eyes open in the dark,
    /// and the engineer wakes up somewhere that isn't the garage. TO BE CONTINUED.
    /// SPACE skips ahead, R restarts (handled by NBNightManager).
    public class NBEpilogue : MonoBehaviour
    {
        public static NBEpilogue Instance { get; private set; }
        public float startAfter = 10f;   // seconds of the ending text before it starts

        public bool Running { get; private set; }
        float t;
        bool servos, hit, voiced1, voiced2, buzzed;
        NBNightManager night;
        Font mono;
        Texture2D white;
        AudioSource src;
        Vector2[] eyes;

        static readonly string[] Lines = { "cl_l1", "cl_l2", "cl_l3", "cl_l4" };

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            mono = Resources.Load<Font>("NBMono");
            white = Texture2D.whiteTexture;
            src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            var rng = new System.Random(47);
            eyes = new Vector2[46];
            for (int i = 0; i < eyes.Length; i++) eyes[i] = new Vector2((float)rng.NextDouble() * 0.9f + 0.05f, (float)rng.NextDouble() * 0.6f + 0.15f);
        }

        void Update()
        {
            if (night == null) return;
            if (night.State != NBNightManager.GameState.Ending) { Running = false; t = 0f; return; }
            if (!Running)
            {
                if (night.InCutscene) return;
                if (night.EndTimer > startAfter || (night.EndTimer > 3f && NBInput.Pressed(NBKey.Space))) Running = true;
                return;
            }
            t += Time.deltaTime;
            if (NBInput.Pressed(NBKey.Space) && t > 2f && t < 22f) t = Mathf.Max(t, NextBeat(t));

            var st = NBStingers.Instance;
            if (!buzzed && t > 1.5f) { buzzed = true; st.Ui(st.phoneBuzz, 0.6f); }
            for (int i = 0; i < Lines.Length; i++)
                if (t > 2.6f + i * 1.8f && t - Time.deltaTime <= 2.6f + i * 1.8f) st.Ui(st.typing, 0.35f);
            if (!servos && t > 10.5f) { servos = true; src.PlayOneShot(NBSfx.ManyServos(), 0.9f); st.Play(NBSting.Riser, 0.5f); }
            if (!voiced1 && t > 15.5f)
            {
                voiced1 = true;
                var c = NBVoice.Load("v_compound");
                if (c != null) { src.pitch = 0.85f; src.PlayOneShot(c, 1f); }
            }
            if (!voiced2 && t > 19.5f)
            {
                voiced2 = true;
                src.pitch = 1f;
                var c = NBThoughts.Load("p_wakeup");
                if (c != null) src.PlayOneShot(c, 1f);
            }
            if (!hit && t > 24f) { hit = true; st.Play(NBSting.Hit, 1f); }
        }

        static float NextBeat(float t)
        {
            float[] beats = { 2.6f, 10.5f, 15.5f, 19.5f, 24f };
            foreach (var b in beats) if (b > t + 0.1f) return b;
            return t;
        }

        void Rect(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        void OnGUI()
        {
            if (!Running) return;
            GUI.depth = -20;
            float W = Screen.width, H = Screen.height, k = H / 1080f;
            Rect(new Rect(0, 0, W, H), new Color(0, 0, 0, Mathf.Clamp01(t)));
            if (t < 1.2f) return;

            var term = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(26 * k), richText = false, wordWrap = true };
            term.normal.textColor = new Color(0.35f, 1f, 0.5f);

            // 1. the laptop keeps working after you've gone
            if (t < 10.5f)
            {
                var clock = new GUIStyle(term); clock.normal.textColor = new Color(0.8f, 0.8f, 0.78f);
                GUI.Label(new Rect(80 * k, 70 * k, W, 40 * k), NBLoc.T("cl_time"), clock);
                for (int i = 0; i < Lines.Length; i++)
                {
                    float lt = t - (2.6f + i * 1.8f);
                    if (lt < 0f) break;
                    string s = NBLoc.T(Lines[i]);
                    int n = Mathf.Clamp((int)(lt * 40f), 0, s.Length);
                    var ls = new GUIStyle(term);
                    if (i == Lines.Length - 1) ls.normal.textColor = new Color(1f, 0.4f, 0.35f);
                    GUI.Label(new Rect(80 * k, H * 0.35f + i * 52 * k, W - 160 * k, 50 * k), s.Substring(0, n) + (n < s.Length && Mathf.Repeat(Time.time, 0.5f) < 0.25f ? "█" : ""), ls);
                }
                return;
            }

            // 2. somewhere else, they open their eyes
            if (t < 19f)
            {
                float et = t - 10.5f;
                int open = Mathf.Clamp((int)(et * 9f), 0, eyes.Length);
                for (int i = 0; i < open; i++)
                {
                    float blink = Mathf.Repeat(Time.time * 0.3f + i * 0.37f, 1f) < 0.03f ? 0f : 1f;
                    float sz = (3f + (i % 4)) * k;
                    float gap = sz * 3.2f;
                    var c = new Color(1f, 0.12f, 0.06f, 0.85f * blink);
                    Rect(new Rect(eyes[i].x * W - gap / 2, eyes[i].y * H, sz, sz), c);
                    Rect(new Rect(eyes[i].x * W + gap / 2, eyes[i].y * H, sz, sz), c);
                }
                if (et > 3.5f)
                {
                    var cap = new GUIStyle(term) { alignment = TextAnchor.MiddleCenter };
                    cap.normal.textColor = new Color(0.85f, 0.85f, 0.82f, Mathf.Clamp01(et - 3.5f));
                    GUI.Label(new Rect(0, H * 0.82f, W, 40 * k), NBLoc.T("cl_site"), cap);
                }
                if (et > 5f) // one pair, much closer
                {
                    float a = Mathf.Clamp01((et - 5f) * 2f);
                    float sz = 26f * k, gap = 110f * k;
                    Rect(new Rect(W / 2 - gap / 2 - sz, H * 0.45f, sz, sz * 0.7f), new Color(1f, 0.1f, 0.05f, a));
                    Rect(new Rect(W / 2 + gap / 2, H * 0.45f, sz, sz * 0.7f), new Color(1f, 0.1f, 0.05f, a));
                    var say = new GUIStyle(term) { alignment = TextAnchor.MiddleCenter };
                    say.normal.textColor = new Color(1f, 0.35f, 0.3f, a);
                    GUI.Label(new Rect(0, H * 0.6f, W, 40 * k), NBLoc.T("v_compound"), say);
                }
                return;
            }

            // 3. you wake up. not in the garage.
            if (t < 24f)
            {
                var v = new GUIStyle(term) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic, font = null, fontSize = Mathf.RoundToInt(30 * k) };
                v.normal.textColor = new Color(0.8f, 0.9f, 1f, Mathf.Clamp01(t - 19.5f));
                GUI.Label(new Rect(0, H * 0.45f, W, 50 * k), "“" + NBLoc.T("p_wakeup") + "”", v);
                return;
            }

            // 4. the card
            var title = new GUIStyle { font = mono, fontSize = Mathf.RoundToInt(64 * k), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            float ta = Mathf.Clamp01((t - 24f) * 0.8f);
            title.normal.textColor = new Color(0.85f, 0.1f, 0.08f, ta);
            if (t - 24f < 0.4f) title.contentOffset = new Vector2(Random.Range(-6f, 6f) * k, Random.Range(-3f, 3f) * k);
            GUI.Label(new Rect(0, H * 0.36f, W, 90 * k), NBLoc.T("cl_tbc"), title);
            var sub = new GUIStyle(title) { fontSize = Mathf.RoundToInt(28 * k), fontStyle = FontStyle.Normal };
            sub.normal.textColor = new Color(0.8f, 0.8f, 0.78f, Mathf.Clamp01((t - 25.5f) * 0.8f));
            sub.contentOffset = Vector2.zero;
            GUI.Label(new Rect(0, H * 0.5f, W, 50 * k), NBLoc.T("cl_ch2"), sub);
            var notes = NBNotes.Instance;
            if (notes != null && t > 27f)
            {
                var hint = new GUIStyle(sub) { fontSize = Mathf.RoundToInt(20 * k) };
                hint.normal.textColor = new Color(0.6f, 0.6f, 0.58f, Mathf.Clamp01(t - 27f));
                GUI.Label(new Rect(0, H * 0.58f, W, 40 * k), NBLoc.T("cl_notes", notes.Found, notes.Total), hint);
            }
            if (t > 28f && Mathf.Repeat(Time.time, 1.4f) < 1f)
                GUI.Label(new Rect(0, H * 0.85f, W, 40 * k), NBLoc.T("cl_again"), sub);
        }
    }
}
