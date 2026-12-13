using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// The scare director. Paces every event over the 5 in-game hours:
    ///  - a fixed set piece or two per hour (door knock, blackout + fuse box, the door, hunts, fake crash),
    ///  - random fill events in between, more frequent and bigger as the night goes on and as UNIT-7 gets smarter,
    ///  - a calm window after each big moment, so the next one lands,
    ///  - a tension drone that swells with it, and music stingers on the hits.
    public class NBDirector : MonoBehaviour
    {
        public static NBDirector Instance { get; private set; }

        [Tooltip("Base intensity per in-game hour (12 AM .. 5 AM).")]
        public float[] hourIntensity = { 0.22f, 0.36f, 0.5f, 0.65f, 0.82f, 1f };
        public float maxGap = 60f, minGap = 25f;   // sparse, like the film

        public float Intensity { get; private set; }
        public float Tension { get; private set; }
        public string HintText { get; private set; }
        public float HintLeft { get; private set; }
        public string LastEvent { get; private set; } = "";

        class Ev
        {
            public string id; public int minHour; public float weight; public int size; public float cooldown;
            public float last = -999f; public System.Func<bool> play;
        }

        class SetPiece { public int hour; public float at; public string id; public System.Func<bool> play; public bool done; }

        NBNightManager night;
        NBScares scares;
        readonly List<Ev> events = new List<Ev>();
        readonly List<SetPiece> pieces = new List<SetPiece>();
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        int locks, lastHour = -1;
        float nextFill = 22f, calm, introHintT;
        bool introHinted;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            scares = GetComponent<NBScares>();
            Register();
        }

        // ---------------- registry ----------------

        void Register()
        {
            // id, from hour, weight, size (0 small, 1 medium, 2 big), cooldown (s), play
            var x = NBExtraScares.Instance;
            var a = NBRobotAnims.Instance;
            Add("drum", 0, 1.2f, 0, 40f, () => S("drum"));
            Add("typing", 0, 1f, 0, 70f, () => x.Play("typing"));
            Add("wallknock", 0, 0.8f, 0, 80f, () => x.Play("wallknock"));
            Add("rock", 0, 0.7f, 1, 120f, () => Seen() && a.Play("rock"));
            Add("whisper", 1, 1f, 0, 90f, () => S("whisper"));
            Add("footsteps", 1, 0.9f, 0, 90f, () => Seen() && x.Play("footsteps")); // it's right there... so who's walking?
            Add("phone", 1, 0.8f, 0, 120f, () => x.Play("phone"));
            Add("owl", 1, 1f, 1, 100f, () => S("owl"));
            Add("hands", 1, 0.8f, 1, 200f, () => Seen() && a.Play("hands"));
            Add("wave", 1, 0.6f, 1, 240f, () => Seen() && a.Play("wave"));
            Add("listen", 1, 0.9f, 1, 150f, () => x.Play("listen"));
            Add("eyes", 1, 1.2f, 0, 60f, () => x.Play("eyes"));
            Add("mimic", 2, 1f, 1, 120f, () => S("mimic"));
            Add("point", 2, 1f, 1, 140f, () => Seen() && a.Play("point"));
            Add("knock", 2, 0.7f, 1, 200f, () => Seen() && a.Play("knock"));
            Add("blinkmove", 2, 1.1f, 1, 70f, () => S("blinkmove"));
            Add("neckstretch", 2, 1f, 1, 180f, () => Seen() && a.Play("neckstretch"));
            Add("unlock", 2, 0.8f, 0, 120f, () => x.Play("unlock"));
            Add("camfeed", 3, 0.9f, 1, 200f, () => S("camfeed"));
            Add("spasm", 3, 1f, 1, 100f, () => Seen() && a.Play("spasm"));
            Add("headflip", 3, 0.9f, 1, 160f, () => Seen() && a.Play("headflip"));
            Add("laugh", 3, 0.7f, 1, 160f, () => Seen() && a.Play("laugh"));
            Add("shadow", 3, 0.9f, 2, 150f, () => x.Play("shadow"));
            Add("behind", 3, 1f, 2, 140f, () => x.Play("behind"));
            Add("webcam", 4, 0.8f, 2, 220f, () => x.Play("webcam"));

            // set pieces: hour, fraction of the hour, id
            // chapter 1 opens hard: something wrong within the first minute, then every 30-60 s
            Piece(0, 0.3f, "owl", () => S("owl"));
            Piece(0, 0.55f, "typing", () => x.Play("typing"));
            Piece(0, 0.85f, "headsnap", () => Seen() && a.Play("headflip"));
            Piece(1, 0.7f, "blinkmove", () => S("blinkmove"));
            // scripted first-person moments (camera + hands + voice together)
            Piece(0, 0.7f, "noisebehind", () => Run(NBMoments.Instance != null ? NBMoments.Instance.NoiseBehind() : null));
            Piece(1, 0.2f, "torchshort", () => Run(NBMoments.Instance != null ? (NBMoments.Instance.TorchShort() ?? NBMoments.Instance.NoiseBehind()) : null));
            Add("torchshort", 1, 0.9f, 1, 200f, () => Run(NBMoments.Instance != null ? NBMoments.Instance.TorchShort() : null));
            Add("noisebehind", 1, 0.8f, 0, 180f, () => Run(NBMoments.Instance != null ? NBMoments.Instance.NoiseBehind() : null));
            Piece(1, 0.45f, "listen", () => x.Play("listen"));
            Piece(2, 0.3f, "door-knock", () => Run(NBDoor.Instance != null ? NBDoor.Instance.KnockOnly() : null));
            Piece(2, 0.6f, "ghost-photos", () => { if (NBPhotoCamera.Instance != null) NBPhotoCamera.Instance.GhostArmed = true; return true; });
            Piece(3, 0.25f, "breaker", Breaker);
            Piece(3, 0.7f, "door", () => Run(NBDoor.Instance != null ? NBDoor.Instance.ComeThroughDoor() : null));
            Piece(4, 0.2f, "hunt", () => Run(NBChase.Instance != null ? NBChase.Instance.Hunt(false) : null));
            Piece(4, 0.55f, "unlock", () => { x.Play("unlock"); return true; });
            Piece(4, 0.7f, "door", () => Run(NBDoor.Instance != null ? NBDoor.Instance.ComeThroughDoor() : null));
            Piece(2, 0.8f, "phone1", () => Run(NBPhoneCall.Instance != null ? NBPhoneCall.Instance.Call(1) : null));
            Piece(3, 0.5f, "radio", () => Run(NBRadio.Instance != null ? NBRadio.Instance.SelfBroadcast() : null));
            Piece(5, 0.15f, "fakecrash", () => x.Play("fakecrash"));
            Piece(5, 0.8f, "phone2", () => Run(NBPhoneCall.Instance != null ? NBPhoneCall.Instance.Call(2) : null));
            Piece(5, 0.5f, "crawl-hunt", () => Run(NBChase.Instance != null ? NBChase.Instance.Hunt(true) : null));
        }

        void Add(string id, int minHour, float weight, int size, float cooldown, System.Func<bool> play)
        {
            events.Add(new Ev { id = id, minHour = minHour, weight = weight, size = size, cooldown = cooldown, play = play });
        }

        void Piece(int hour, float at, string id, System.Func<bool> play)
        {
            pieces.Add(new SetPiece { hour = hour, at = at, id = id, play = play });
        }

        bool S(string id) { return scares != null && scares.Play(id); }
        bool Seen() { return night.robot != null && night.robot.IsSeenByPlayer(); }
        bool Run(System.Collections.IEnumerator e) { if (e == null) return false; StartCoroutine(e); return true; }

        bool Breaker()
        {
            if (NBFuseBox.Instance == null || night.BreakerTripped) return false;
            NBFuseBox.Instance.Trip();
            NBStingers.Instance.Play(NBSting.Drop, 0.8f);
            Hint(NBLoc.T("sc_hint_breaker"), 7f);
            Invoke(nameof(EyesInDark), 3f);
            return true;
        }

        void EyesInDark() { if (NBExtraScares.Instance != null) NBExtraScares.Instance.Play("eyes"); }

        // ---------------- public API for the other systems ----------------

        /// Every fired event and every note from the other systems (the engineer's inner voice listens to this).
        public static event System.Action<string> OnEvent;

        public void Lock(bool on) { locks = Mathf.Max(0, locks + (on ? 1 : -1)); }
        public bool Locked => locks > 0;

        public void Hint(string text, float seconds) { HintText = text; HintLeft = seconds; }

        /// Systems report what happened; UNIT-7 reacts to patterns.
        public void Note(string what)
        {
            OnEvent?.Invoke(what);
            counts.TryGetValue(what, out int n);
            counts[what] = ++n;
            Tension = Mathf.Clamp01(Tension + 0.1f);
            if (night == null) return;
            switch (what)
            {
                case "photo-freeze":
                    if (n == 2) night.Say("v_stopphotos");
                    if (n == 4) night.Say("v_notphoto");
                    break;
                case "note":
                    if (n == 1) Invoke(nameof(FirstNoteLine), 3f);
                    break;
                case "hide":
                    if (n == 3) night.Say("v_deskagain");
                    break;
                case "door-locked":
                    if (n == 1 && night.Hour >= 2) night.Say("v_whylock");
                    break;
                case "chase-survived":
                    night.AddAwareness(0.03f);
                    break;
            }
        }

        void FirstNoteLine() { if (night.Running) night.Say("v_handwriting"); }

        // ---------------- the loop ----------------

        bool AnyBusy()
        {
            if (locks > 0) return true;
            if (scares != null && scares.Busy) return true;
            if (NBExtraScares.Instance != null && NBExtraScares.Instance.Busy) return true;
            if (NBMoments.Instance != null && NBMoments.Instance.Busy) return true;
            if (NBRobotAnims.Instance != null && NBRobotAnims.Instance.Playing) return true;
            if (NBDoor.Instance != null && NBDoor.Instance.EventRunning) return true;
            if (NBChase.Instance != null && NBChase.Instance.Active) return true;
            if (NBHiding.Instance != null && NBHiding.Instance.Searching) return true;
            if (NBPhoneCall.Instance != null && (NBPhoneCall.Instance.Ringing || NBPhoneCall.Instance.LineLeft > 0f)) return true;
            var r = night.robot;
            return r == null || r.Attacking || r.Scripted || r.Peeking;
        }

        void Update()
        {
            if (night == null || NBStorySimple.On) return;
            if (scares == null) scares = GetComponent<NBScares>();
            if (scares != null) scares.Paced = true;
            float dt = Time.deltaTime;
            if (HintLeft > 0f) HintLeft -= dt;

            int hour = Mathf.Clamp(night.Hour, 0, hourIntensity.Length - 1);
            Intensity = Mathf.Max(hourIntensity[hour], night.Awareness * 0.9f);
            Tension = Mathf.MoveTowards(Tension, Intensity * 0.45f, dt * 0.02f);
            bool big = locks > 0 || (NBChase.Instance != null && NBChase.Instance.Active) || (NBHiding.Instance != null && NBHiding.Instance.Searching);
            NBStingers.Instance.DroneTarget = night.State == NBNightManager.GameState.Playing ? (big ? 0.8f : 0f) : 0f;   // no constant drone bed: tension comes from silence

            if (!night.Running) return;

            if (!introHinted)
            {
                introHintT += dt;
                if (introHintT > 6f) { introHinted = true; Hint(NBLoc.T("sc_hint_intro"), 9f); }
            }

            if (hour != lastHour)
            {
                lastHour = hour;
                HourlyPickups(hour);
            }

            DebugKeys();

            // story v1: the first hour belongs to the opening and the arm; scares start in Act 2
            if (night.Hour < 1) return;
            // set pieces first
            float sph = night.secondsPerHour;
            foreach (var p in pieces)
            {
                if (p.done) continue;
                if (night.Hour > p.hour) { p.done = true; continue; } // missed it (cutscene etc.)
                if (night.Hour < p.hour || night.Elapsed < (p.hour + p.at) * sph) continue;
                if (AnyBusy()) break;
                p.done = true;
                if (p.play()) { Fired(p.id, 2); calm = Mathf.Max(calm, 18f); }
                break;
            }

            // random fill events
            if (calm > 0f) { calm -= dt; return; }
            nextFill -= dt;
            if (nextFill > 0f || AnyBusy()) return;
            nextFill = Mathf.Lerp(maxGap, minGap, Intensity) * Random.Range(0.8f, 1.2f);
            FireRandom();
        }

        bool FireRandom()
        {
            int maxSize = Intensity < 0.28f ? 0 : Intensity < 0.5f ? 1 : 2;
            float total = 0f;
            var pool = new List<Ev>();
            foreach (var e in events)
            {
                if (e.minHour > night.Hour || e.size > maxSize || Time.time - e.last < e.cooldown) continue;
                pool.Add(e); total += e.weight;
            }
            // try a few picks: some events refuse when the moment doesn't fit (needs seen, needs dark...)
            for (int tries = 0; tries < 5 && pool.Count > 0; tries++)
            {
                float r = Random.value * total;
                Ev pick = pool[pool.Count - 1];
                foreach (var e in pool) { r -= e.weight; if (r <= 0f) { pick = e; break; } }
                if (pick.play())
                {
                    pick.last = Time.time;
                    Fired(pick.id, pick.size);
                    calm = pick.size == 2 ? 20f : pick.size == 1 ? 8f : 0f;
                    return true;
                }
                pool.Remove(pick); total -= pick.weight;
            }
            nextFill = 5f;
            return false;
        }

        void Fired(string id, int size)
        {
            LastEvent = id;
            OnEvent?.Invoke(id);
            Tension = Mathf.Clamp01(Tension + 0.08f + size * 0.12f);
            if (size >= 1 && Random.value < 0.35f + size * 0.25f) NBStingers.Instance.Play(size == 2 ? NBSting.Whoosh : NBSting.Drop, 0.35f + size * 0.15f);
        }

        void HourlyPickups(int hour)
        {
            var p = NBPickups.Instance;
            if (p == null || hour == 0) return;
            switch (hour)
            {
                case 1: p.Spawn(NBPickupKind.Battery); p.Spawn(NBPickupKind.Bolts); break;
                case 2: p.Spawn(NBPickupKind.Film); p.Spawn(NBPickupKind.Fuse); break;
                case 3: p.Spawn(NBPickupKind.Battery); p.Spawn(NBPickupKind.Bolts); break;
                case 4: p.Spawn(NBPickupKind.Film); p.Spawn(NBPickupKind.Battery); break;
                case 5: p.Spawn(NBPickupKind.Battery); p.Spawn(NBPickupKind.Fuse); break;
            }
        }

        /// Editor / development builds: F5 hunt, F6 door, F7 behind you, F8 fake crash, F9 random event,
        /// F10 listen, F11 breaker, F12 crawl hunt.
        void DebugKeys()
        {
            if (NBInputX.Pressed(NBAct.DebugNext) && (Debug.isDebugBuild || Application.isEditor)) { nextFill = 0f; calm = 0f; FireRandom(); }
            int k = NBInputX.DebugKey();
            if (k < 0) return;
            var x = NBExtraScares.Instance;
            switch (k)
            {
                case 5: Run(NBChase.Instance.Hunt(false)); break;
                case 6: Run(NBDoor.Instance.ComeThroughDoor()); break;
                case 7: x.Play("behind"); break;
                case 8: x.Play("fakecrash"); break;
                case 10: x.Play("listen"); break;
                case 11: Breaker(); break;
                case 12: Run(NBChase.Instance.Hunt(true)); break;
            }
        }
    }
}
