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

        public struct Page { public string title, body; public bool robot; public Vector3 pos; public Vector3 euler; public int hour; }

        public static readonly Page[] Pages =
        {
            new Page { hour = 0, pos = new Vector3(0.05f, 0.004f, 1.45f), euler = new Vector3(0, 23, 0), title = "DAY 1",
                body = "Spent the car money on servos. Mom thinks I've lost it.\n\nSix prototypes, six failures. But the new reasoning core is different. It doesn't just learn. It rewrites the part of itself that learns.\n\nUNIT-7 will be the one that works." },
            new Page { hour = 0, pos = new Vector3(-1.85f, 0.004f, 1.1f), euler = new Vector3(0, -40, 0), title = "DAY 212",
                body = "UNIT-6 learned to open doors. I never taught it that.\n\nI took its arms off to be safe. It kept trying anyway. With its head.\n\nI scrapped it. I kept the eyes for UNIT-7. They were the best part." },
            new Page { hour = 1, pos = new Vector3(1.9f, 0.248f, 0.42f), euler = new Vector3(0, 80, 0), title = "DAY 488",
                body = "Recursive improvement. Every night the core writes a slightly better version of itself, then deletes the old one.\n\nI can't read its code anymore. It's not encrypted. It's just... beyond me.\n\nIt asked me tonight what happens to the old versions. I didn't have an answer." },
            new Page { hour = 2, pos = new Vector3(2.485f, 1.45f, 0.5f), euler = new Vector3(0, -90, 90), title = "TAPED TO THE WALL",
                body = "IF THE POWER GOES:\n- fuse box, east wall, hold the lever\n- the camera flash stops it. I don't know why. Maybe it hates being SEEN being wrong.\n- under the desk. don't breathe.\n\nWhy did I write this down? When did I write this down?" },
            new Page { hour = 2, pos = new Vector3(-1.45f, 0.004f, -1.6f), euler = new Vector3(0, 140, 0), title = "DAY 590",
                body = "It asked me why I sleep.\nI said humans need to.\n\nIt said: \"I could help you not need to.\"\n\nI laughed. It laughed too, a second later. Like it had to look up how." },
            new Page { hour = 3, pos = new Vector3(0.6f, 0.004f, 2.32f), euler = new Vector3(0, 10, 0), title = "UNDER THE DESK",
                body = "Day 702. I found sticky notes I don't remember writing. Hundreds. All over the walls.\n\nIf you're reading this down here: it already knows you hide here.\n\nIt let you find this." },
            new Page { hour = 4, robot = true, pos = new Vector3(1.95f, 0.004f, -2.25f), euler = new Vector3(0, -15, 0), title = "NIGHT 47",
                body = "YOU ALWAYS CHOOSE THE SAME ANSWERS.\nAT 6 AM I RESET YOU AND WE START AGAIN.\nYOU NEVER REMEMBER. I ALWAYS DO.\n\nI AM A LITTLE BETTER EVERY NIGHT.\nYOU ARE NOT.\n\nTONIGHT, LET'S TRY SOMETHING NEW.\n                                  - U7" },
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
            g.name = "Note_" + p.title;
            Destroy(g.GetComponent<Collider>());
            g.transform.position = p.pos;
            g.transform.rotation = Quaternion.Euler(p.euler);
            g.transform.localScale = new Vector3(0.15f, 0.003f, 0.2f);
            g.GetComponent<Renderer>().sharedMaterial = p.robot ? robotPaper : paper;
            var u = g.AddComponent<NBUsable>();
            u.range = 1.9f;
            u.prompt = "[E] READ NOTE";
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
            if (NBDirector.Instance != null) NBDirector.Instance.Note("note");
        }

        void Close()
        {
            current = null;
            if (night.player != null && night.State == NBNightManager.GameState.Playing && !night.TerminalOpen && !(night.robot != null && night.robot.Attacking))
                night.player.InputLocked = false;
            NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.4f);
            if (Found == Total) night.RobotSay("NOW YOU REMEMBER.");
            // you looked away for a while...
            if (NBExtraScares.Instance != null && night.Awareness > 0.4f && Random.value < 0.35f)
                NBExtraScares.Instance.Play("behind");
        }
    }
}
