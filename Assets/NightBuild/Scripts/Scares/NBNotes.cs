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
            public string title, body; public bool robot; public Vector3 pos; public Vector3 euler; public int hour; public int id;
            public string Title => NBLoc.T("note_t" + id);
            public string Body => NBLoc.T("note_b" + id);
        }

        public static readonly Page[] Pages =
        {
            new Page { id = 0, hour = 0, pos = new Vector3(0.05f, 0.004f, 1.45f), euler = new Vector3(0, 23, 0) },
            new Page { id = 1, hour = 0, pos = new Vector3(-1.85f, 0.004f, 1.1f), euler = new Vector3(0, -40, 0) },
            new Page { id = 2, hour = 1, pos = new Vector3(1.6f, 0.004f, 0.8f), euler = new Vector3(0, 80, 0) },
            new Page { id = 3, hour = 2, pos = new Vector3(2.485f, 1.45f, 0.5f), euler = new Vector3(0, -90, 90) },
            new Page { id = 4, hour = 2, pos = new Vector3(-1.45f, 0.004f, -1.6f), euler = new Vector3(0, 140, 0) },
            new Page { id = 5, hour = 3, pos = new Vector3(0.6f, 0.004f, 2.32f), euler = new Vector3(0, 10, 0) },
            new Page { id = 6, hour = 4, robot = true, pos = new Vector3(1.95f, 0.004f, -2.25f), euler = new Vector3(0, -15, 0) },
            new Page { id = 7, hour = 5, pos = new Vector3(-1.75f, 0.004f, -1.95f), euler = new Vector3(0, 60, 0) },
        };

        public int Found { get; private set; }
        public int Total => Pages.Length;
        public Page? CurrentPage => current;

        NBNightManager night;
        Page? current;
        int openedFrame;
        readonly List<GameObject> spawned = new List<GameObject>();
        readonly HashSet<int> placed = new HashSet<int>();
        Material paper, robotPaper;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            paper = NBMat.Lit(new Color(0.9f, 0.88f, 0.8f), 0f, 0.2f);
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
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "Note_" + p.id;
            Destroy(g.GetComponent<Collider>());
            g.transform.position = p.pos;
            g.transform.rotation = Quaternion.Euler(p.euler);
            g.transform.localScale = new Vector3(0.15f, 0.003f, 0.2f);
            g.GetComponent<Renderer>().sharedMaterial = p.robot ? robotPaper : paper;
            var u = g.AddComponent<NBUsable>();
            u.range = 1.9f;
            u.promptFunc = () => NBLoc.T("sc_read");
            int idx = i;
            u.onUse = () => Open(idx, g);
            spawned.Add(g);
            if (night.Hour > 0 && night.Running) NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.15f);
        }

        void Open(int i, GameObject g)
        {
            current = Pages[i];
            openedFrame = Time.frameCount;
            Found++;
            NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.8f);
            if (Pages[i].robot) NBStingers.Instance.Play(NBSting.Drop, 0.7f);
            else NBStingers.Instance.Play(NBSting.Reveal, 0.35f);
            if (night.player != null) night.player.InputLocked = true;
            Destroy(g);
            if (NBThoughts.Instance != null) NBThoughts.Instance.ReadNote(Pages[i].id);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("note");
        }

        void Close()
        {
            current = null;
            if (night.player != null && night.State == NBNightManager.GameState.Playing && !night.TerminalOpen && !(night.robot != null && night.robot.Attacking))
                night.player.InputLocked = false;
            NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.4f);
            if (NBThoughts.Instance != null) NBThoughts.Instance.StopReading();
            if (Found == Total) night.Say("v_remember");
            // you looked away for a while...
            if (NBExtraScares.Instance != null && night.Awareness > 0.4f && Random.value < 0.35f)
                NBExtraScares.Instance.Play("behind");
        }
    }
}
