using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// UNIT-7 writing on the laptop: its lines appear letter by letter at the bottom of the screen,
    /// slowly, with a dry key click from the laptop for each letter. No voice.
    public class NBRobotTyper : MonoBehaviour
    {
        static NBRobotTyper inst;
        readonly Queue<string> queue = new Queue<string>();
        string cur; int shown; float t, hold;
        AudioClip click; GUIStyle st;

        public static void Type(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (inst == null) inst = new GameObject("NBRobotTyper").AddComponent<NBRobotTyper>();
            inst.queue.Enqueue(line);
        }
        public static string Shown => inst != null && inst.cur != null ? "> " + inst.cur.Substring(0, inst.shown) : null;
        public static bool Busy => inst != null && (inst.cur != null || inst.queue.Count > 0);

        void Update()
        {
            if (cur == null)
            {
                if (queue.Count == 0) return;
                cur = queue.Dequeue(); shown = 0; t = 0.6f; hold = 0f;
            }
            if (shown < cur.Length)
            {
                t -= Time.deltaTime;
                if (t <= 0f)
                {
                    shown++;
                    char c = cur[shown - 1];
                    t = c == ' ' ? 0.12f : c == '.' || c == ',' ? 0.35f : Random.Range(0.07f, 0.13f);
                    if (c != ' ') Click();
                }
            }
            else
            {
                hold += Time.deltaTime;
                if (hold > 3.2f + cur.Length * 0.03f) cur = null;
            }
        }

        void Click()
        {
            var n = NBNightManager.Instance;
            if (click == null) click = NBAudio.KeyClick();
            Vector3 at = n != null && n.laptop != null ? n.laptop.position : Vector3.zero;
            NBStingers.At(click, at, Random.Range(0.35f, 0.5f), 7f, Random.Range(1.5f, 1.75f));
        }

        void OnGUI()
        {
            if (cur == null) return;
            float k = Screen.height / 1080f;
            if (st == null) { st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true }; }
            st.fontSize = Mathf.RoundToInt(30 * k);
            var font = Resources.Load<Font>("NBMono"); if (font != null) st.font = font;
            float a = shown < cur.Length ? 1f : Mathf.Clamp01(1f - (hold - (3.2f + cur.Length * 0.03f) + 0.6f) / 0.6f);
            string s = "> " + cur.Substring(0, shown) + (shown < cur.Length || Mathf.Repeat(Time.time, 1f) < 0.5f ? "_" : " ");
            var r = new Rect(Screen.width * 0.12f, Screen.height * 0.8f, Screen.width * 0.76f, 90 * k);
            st.normal.textColor = new Color(0f, 0f, 0f, 0.7f * a); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), s, st);
            st.normal.textColor = new Color(0.4f, 1f, 0.55f, a); GUI.Label(r, s, st);
        }
    }
}
