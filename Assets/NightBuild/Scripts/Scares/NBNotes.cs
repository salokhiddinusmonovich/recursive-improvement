using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Collectible notes that tell the story. More appear as the night goes on.
    /// Reading takes your eyes off UNIT-7, and it knows that.
    public class NBNotes : MonoBehaviour
    {
        public static NBNotes Instance { get; private set; }
        public static bool Reading => Instance != null && Instance.current != null;

        public struct Page
        {
            public string key; public int real; public bool robot; public Vector3 pos; public Vector3 normal; public float tilt; public int hour; public int id;
            public string Title => "";
            public string Body => NBLoc.T(key);
        }

        /// Story v1: red notes in marker on the walls. Real ones (his, left-handed) are old, faded, half under
        /// yellow notes and lean LEFT; the fakes are fresh and lean RIGHT.
        public static readonly Page[] Pages =
        {
            new Page { id = 0, key = "note_real1", real = 0, pos = new Vector3(-0.35f, 1.02f, 2.992f), normal = Vector3.back, tilt = 9f },
            new Page { id = 1, key = "note_real2", real = 1, pos = new Vector3(1.55f, 1.95f, 2.992f), normal = Vector3.back, tilt = 7f },
            new Page { id = 2, key = "note_real3", real = 2, pos = new Vector3(2.492f, 0.98f, 2.55f), normal = Vector3.left, tilt = 10f },
            new Page { id = 3, key = "note_fake3", real = -1, robot = true, pos = new Vector3(0.15f, 1.85f, 2.992f), normal = Vector3.back, tilt = -8f },
            new Page { id = 4, key = "note_fake4", real = -1, robot = true, pos = new Vector3(2.492f, 1.75f, 1.35f), normal = Vector3.left, tilt = -9f },
        };

        public int Found { get; private set; }
        public int Total => Pages.Length;
        public Page? CurrentPage => current;

        NBNightManager night;
        Page? current;
        int openedFrame;
        readonly List<GameObject> spawned = new List<GameObject>();
        readonly HashSet<int> placed = new HashSet<int>();
        Material paper, robotPaper, oldPaper, yellow;
        readonly HashSet<int> readSet = new HashSet<int>();

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            paper = NBMat.Lit(new Color(0.96f, 0.92f, 0.5f), 0f, 0.15f);
            oldPaper = NBMat.Lit(new Color(0.86f, 0.84f, 0.62f), 0f, 0.1f);
            yellow = NBMat.Lit(new Color(0.95f, 0.88f, 0.38f), 0f, 0.15f);
            robotPaper = NBMat.Emissive(new Color(0.9f, 0.88f, 0.8f), new Color(0.6f, 0.05f, 0.03f), 0.6f);
        }

        void Update()
        {
            if (night == null) return;
            // drop in the pages for this hour
            if (night.State == NBNightManager.GameState.Playing)
                for (int i = 0; i < Pages.Length; i++)
                    if (!placed.Contains(i) && Pages[i].hour <= night.Hour) Place(i);

            if (current != null)
            {
                bool close = Time.frameCount > openedFrame + 1 && (NBInputX.Pressed(NBAct.Interact) || NBInputX.Pressed(NBAct.Flashlight) || NBInputX.Pressed(NBAct.Photo) || NBInput.ClickPressed());
                if (close || night.State != NBNightManager.GameState.Playing || night.InCutscene || (night.robot != null && night.robot.Attacking)) Close();
            }
        }

        void Place(int i)
        {
            placed.Add(i);
            var p = Pages[i];
            var g = new GameObject("RedNote_" + p.key);
            g.transform.position = p.pos + p.normal * 0.012f;
            g.transform.rotation = Quaternion.LookRotation(-p.normal, Vector3.up) * Quaternion.Euler(0, 0, p.tilt);
            bool real = p.real >= 0;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(g.transform, false); q.transform.localScale = new Vector3(0.12f, 0.12f, 1f);
            q.GetComponent<Renderer>().sharedMaterial = real ? oldPaper : paper;
            var tg = new GameObject("Ink"); tg.transform.SetParent(g.transform, false); tg.transform.localPosition = new Vector3(0, 0, -0.002f);
            var tm = tg.AddComponent<TextMesh>();
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = Wrap(p.Body, 14); tm.fontSize = 48; tm.characterSize = 0.0026f; tm.fontStyle = FontStyle.Bold;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.color = real ? new Color(0.55f, 0.22f, 0.2f, 0.75f) : new Color(0.7f, 0.03f, 0.02f);
            tg.GetComponent<MeshRenderer>().material = tm.font.material;
            if (real)
            {
                // half under a newer yellow note
                var y = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(y.GetComponent<Collider>());
                y.transform.SetParent(g.transform, false); y.transform.localPosition = new Vector3(0.055f, 0.045f, -0.004f);
                y.transform.localRotation = Quaternion.Euler(0, 0, -p.tilt - 4f); y.transform.localScale = new Vector3(0.1f, 0.1f, 1f);
                y.GetComponent<Renderer>().sharedMaterial = yellow;
            }
            var col = g.AddComponent<BoxCollider>(); col.size = new Vector3(0.13f, 0.13f, 0.01f); col.isTrigger = true;
            var u = g.AddComponent<NBUsable>();
            u.range = 1.9f;
            u.promptFunc = () => NBLoc.T("sc_read");
            int idx = i;
            u.onUse = () => Open(idx, g);
            spawned.Add(g);
        }

        static string Wrap(string s, int width)
        {
            var words = s.Split(' '); var sb = new System.Text.StringBuilder(); int line = 0;
            foreach (var w in words) { if (line > 0 && line + w.Length > width) { sb.Append('\n'); line = 0; } else if (line > 0) { sb.Append(' '); line++; } sb.Append(w); line += w.Length; }
            return sb.ToString();
        }

        void Open(int i, GameObject g)
        {
            current = Pages[i];
            openedFrame = Time.frameCount;
            if (readSet.Add(i)) Found++;
            NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.8f);
            if (night.player != null) night.player.InputLocked = true;
            if (Pages[i].real >= 0 && NBStoryV1.Instance != null) NBStoryV1.Instance.realFound[Pages[i].real] = true;
            Debug.Log("NBSTORY read " + Pages[i].key);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("note");
        }

        void Close()
        {
            current = null;
            if (night.player != null && night.State == NBNightManager.GameState.Playing && !night.TerminalOpen && !(night.robot != null && night.robot.Attacking))
                night.player.InputLocked = false;
            NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.4f);
            if (NBThoughts.Instance != null) NBThoughts.Instance.StopReading();
            // you looked away for a while...
            if (NBExtraScares.Instance != null && night.Awareness > 0.4f && Random.value < 0.35f)
                NBExtraScares.Instance.Play("behind");
        }
    }
}
