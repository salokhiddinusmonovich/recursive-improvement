using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// v1 finale: out of the factory gate, down the dead street to the bus stop.
    /// UNIT-7 shows up under a far lamp, then follows: it only moves while you blink or look away,
    /// and the lamps behind it die one by one. At the bus stop the last lamp goes out and it attacks.
    public class NBStreetGame : MonoBehaviour
    {
        public enum Phase { Intro, Walk, Glimpse, Stalk, BusStop, Attack, End }

        [Header("Scene (filled by NBStreetBuilder)")]
        public NBPlayer player;
        public static NBStreetGame Instance { get; private set; }
        /// Raised whenever the player blinks (fed by the main game's webcam blink through NotifyBlink).
        public static event System.Action Blinked;
        /// Call this from the blink system (e.g. the webcam) at the moment the eyes close: UNIT-7 gets a step,
        /// exactly like when you look away. Safe to call any time, from any scene; it does nothing off the street.
        public static void NotifyBlink()
        {
            Blinked?.Invoke();
            if (Instance != null) Instance.pendingBlink = true;
        }
        bool pendingBlink; float blindUntil;
        /// The robot the street uses for the stalk moments, the bus reflection and the attack. With unit7EscapesLater off
        /// (salokh's choice: UNIT-7 stays locked in the factory) it is a ZARYA-UY home robot; the escape path is kept
        /// switchable for later.
        public NBStreetRobot robot;
        public NBStreetRobot unit7, zarya;
        /// Off in this version (salokh): the street is a calm walk to the bus. Every robot (the ZARYA-UY units in windows,
        /// on benches and in the bus, the porch breach chase, the courtyard hunter, the stalk) stays in the code and the
        /// scene but never spawns, shows or triggers, and no objective mentions it. Flip on for the later version.
        public static bool RobotsEnabled = false;
        [Tooltip("Off (final): UNIT-7 stays locked in the factory; the city's ZARYA-UY robots are the threat. On: the old escape – the factory window shatters and UNIT-7 stalks you down the street.")]
        public bool unit7EscapesLater = false;
        public NBStreetLamp[] lamps;          // the street lights, ordered from the gate to the far end
        public Transform[] robotSpots;        // one per lamp: where it stands under that lamp
        public Transform busStop;             // centre of the pavilion
        public NBStreetLamp busLamp;          // the lamp right over the stop
        public Transform killMark;
        public Transform hiddenSpot;          // far away, out of sight

        [Header("Tuning")]
        public float glimpseZ = 32f;
        public float busRadius = 4f;
        public float waitAtStop = 5f;
        public int shadowLamps = 3;
        [Tooltip("The payphone beat (NBStreetBeats) starts the glimpse; the z trigger is only a fallback further on.")]
        public bool storyGlimpse = true;

        /// Shows UNIT-7 under a far lamp (legacy beat; the final order starts the stalk from behind instead).
        public void BeginGlimpse() { if (State == Phase.Walk && RobotsEnabled) StartGlimpse(); }

        public NBStreetBeats beats;
        public enum EndingMode { Bus, Windows }
        /// Bus (default, chosen by salokh): sit at the stop, a driverless bus comes, the robot is aboard.
        /// Windows: the payphone rings, reaching for it is the attack. Both end with the CCTV epilogue if it exists.
        public EndingMode ending = EndingMode.Bus;
        public NBStreetEnding endingSeq;
        public Transform factoryDoorSpawn;     // "StreetSpawn_FactoryDoor"
        public float lampTimer = 17f;           // after the crash, a lamp behind you dies this often anyway
        float lampClock;

        /// Entry from the facility's door cinematic (additive load): puts the player outside the jammed doors and runs
        /// the street from beat 0 (pounding, silence, the yard). Safe to call once the Street scene is loaded.
        public static void BeginFromFactoryDoors()
        {
            var g = Instance != null ? Instance : FindFirstObjectByType<NBStreetGame>();
            if (g == null) return;
            if (g.player != null && g.factoryDoorSpawn != null)
            {
                g.player.Teleport(g.factoryDoorSpawn.position, g.factoryDoorSpawn.eulerAngles.y, 0f);
            }
            g.skipFade = true;
            if (g.beats != null) g.beats.StartDoors();
        }
        bool skipFade;

        /// It got out another way: from now on it follows from behind (freeze-when-seen), lamps dying behind you.
        public void BeginStalkFromBehind()
        {
            if (State != Phase.Walk && State != Phase.Glimpse) return;
            if (!RobotsEnabled) return;
            State = Phase.Stalk;
            stalkStartZ = PZ;
            moveCooldown = 3f; unseenFor = 0f; lampClock = lampTimer;
            if (robot != null) { robot.Hide(); }
        }

        /// A short objective + hint (what to do right now), then back to the standing objective.
        public void ShowObjective(string obj, string h, float seconds) { StopCoroutine(nameof(ObjRoutine)); StartCoroutine(ObjRoutine(obj, h, seconds)); }
        IEnumerator ObjRoutine(string obj, string h, float seconds)
        {
            string keep = objective; objective = obj; hint = h;
            yield return new WaitForSeconds(seconds);
            if (objective == obj) objective = keep; if (hint == h) hint = "";
        }

        /// Street checkpoint stub (ids "street_..."): logs, and saves through the main game's NBSave when it is there.
        public static void Checkpoint(string id) { NBStreetHooks.Checkpoint(id); }

        /// Called by the payphone at the bus stop: the player reaches for the receiver and it is right behind.
        public void PhoneReached() { phoneReached = true; }
        bool phoneReached;

        public Phase State { get; private set; } = Phase.Intro;
        /// Something is hunting you right now: no locks, no long reads, no hero lines.
        public static bool ThreatActive;

        Camera cam;
        Font font;
        Texture2D white;
        string objective = "", hint = "", endText = "";
        float objectiveA, hintA, fade = 1f, endA;
        public float Fade { get => fade; set => fade = value; }
        float seenFor, unseenFor, moveCooldown, stalkStartZ, glimpseT;
        bool glimpseSeen, paused, headSnapped, musicOn;
        int lastSpot = -1;
        AudioSource stepSrc;

        static string T_Objective => "Bekatga bor";
        static string T_Wait => "Avtobusni kut";
        static string T_Hint => "[W A S D] yurish   [SHIFT] yugurish   [E] o'qish";
        static string T_End => "Davomi bor...";
        static string T_Pause => "PAUZA";
        static string T_Resume => "[Esc] davom etish";
        static string T_Menu => "[M] bosh menyu";

        void Awake()
        {
            if (player == null) player = FindFirstObjectByType<NBPlayer>();
            Instance = this;
            ThreatActive = false;
            if (unit7 != null || zarya != null)
            {
                robot = unit7EscapesLater ? (unit7 != null ? unit7 : zarya) : (zarya != null ? zarya : unit7);
                var other = robot == unit7 ? zarya : unit7;
                if (other != null) other.gameObject.SetActive(false);
            }
            if (!RobotsEnabled) DisableRobots();
            cam = player != null ? player.cam : Camera.main;
            NBStreetFinale.KillMark = killMark;
            NBStreetFinale.Player = player;
            NBStreetFinale.Attacked = false;
            var s = new GameObject("RobotStepSource"); s.transform.SetParent(transform, false);
            stepSrc = s.AddComponent<AudioSource>(); stepSrc.spatialBlend = 1f; stepSrc.minDistance = 2f; stepSrc.maxDistance = 60f; stepSrc.dopplerLevel = 0f;
        }

        /// RobotsEnabled off: park every robot object (kept, inactive). References stay valid; nothing renders or runs.
        void DisableRobots()
        {
            foreach (var r in FindObjectsByType<NBStreetRobot>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { r.Hide(); r.gameObject.SetActive(false); }
            foreach (var h in FindObjectsByType<NBZaryaHaunt>(FindObjectsInactive.Include, FindObjectsSortMode.None)) h.gameObject.SetActive(false);
            foreach (var c in FindObjectsByType<NBStreetChaser>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.gameObject.SetActive(false);
            foreach (var h in FindObjectsByType<NBStreetHunter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) h.enabled = false;
            Debug.Log("NB street: robots off (calm walk)");
        }

        void Start()
        {
            if (!RobotsEnabled) gameObject.AddComponent<NBStreetTension>().game = this;
            if (GetComponent<NBStreetPerf>() == null) gameObject.AddComponent<NBStreetPerf>();
            font = Resources.Load<Font>("NBMono");
            white = Texture2D.whiteTexture;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            if (robot != null) { robot.Place(hiddenSpot != null ? hiddenSpot.position : new Vector3(0, -50, 0), Vector3.zero); robot.Hide(); }
            StartCoroutine(Intro());
            StartCoroutine(ShadowPicker());
        }

        IEnumerator Intro()
        {
            State = Phase.Intro;
            if (player != null) player.InputLocked = true;
            yield return new WaitForSeconds(0.6f);
            if (!skipFade) for (float t = 0; t < 2.5f; t += Time.deltaTime) { fade = 1f - t / 2.5f; yield return null; }
            fade = 0f;
            if (player != null) player.InputLocked = false;
            State = Phase.Walk;
            objective = T_Objective;
            hint = T_Hint;
            if (beats != null && !beats.DoorsStarted) beats.StartDoors();
            yield return new WaitForSeconds(9f);
            hint = "";
        }

        float PZ => player != null ? player.transform.position.z : 0f;

        void Update()
        {
            HandlePause();
            if (paused) return;
            float dt = Time.deltaTime;
            objectiveA = Mathf.MoveTowards(objectiveA, string.IsNullOrEmpty(objective) ? 0f : 1f, dt * 0.8f);
            hintA = Mathf.MoveTowards(hintA, string.IsNullOrEmpty(hint) ? 0f : 0.8f, dt * 0.8f);
            moveCooldown -= dt;

            if (pendingBlink)
            {
                pendingBlink = false;
                blindUntil = Time.time + 0.25f;            // the eyes are shut for a moment: nothing is seen
                OnBlinkShut();
            }
            bool seen = robot != null && !robot.Hidden && Time.time >= blindUntil && robot.SeenBy(cam);
            if (seen) { seenFor += dt; unseenFor = 0f; } else { unseenFor += dt; if (unseenFor > 0.4f) seenFor = 0f; }

            switch (State)
            {
                case Phase.Walk:
                    if (PZ > 4f && !musicOn && NBStreetAudio.Instance != null) { musicOn = true; NBStreetAudio.Instance.StartMusic(); }
                    if (!storyGlimpse && PZ > glimpseZ && RobotsEnabled) StartGlimpse();
                    if (unit7EscapesLater && RobotsEnabled)
                    {
                        if (storyGlimpse && PZ > 70f) BeginStalkFromBehind();      // fallback if the window crash beat never fired
                    }
                    else
                    {
                        // no chase: the lamps behind you still give up one by one, and the stop ends it
                        if (PZ > 30f) { lampClock -= dt; if (lampClock <= 0f) { lampClock = lampTimer; KillLampBehind(22f); } }
                        if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.SetStrongWind(Mathf.InverseLerp(BusZ - 60f, BusZ, PZ));
                        if (BusStopReached()) StartCoroutine(BusStopRoutine());
                    }
                    break;
                case Phase.Glimpse:
                    glimpseT += dt;
                    if (seen && seenFor > 0.35f) glimpseSeen = true;
                    // once you have seen it, it is gone the moment you look away (or after 25 s anyway)
                    if ((glimpseSeen && unseenFor > 1.2f) || glimpseT > 25f) EndGlimpse();
                    if (PZ > BusZ - 30f) EndGlimpse();
                    break;
                case Phase.Stalk:
                    if (seen && seenFor > 4f && !headSnapped && Dist(robot.transform) < 30f) { headSnapped = true; robot.SnapHead(); }
                    bool reading = NBReadable.AnyOpen && PZ < 120f;                 // early on, reading is safe; later it is not
                    bool nearEnd = PZ > BusZ - 45f;                                 // it breaks into a run near the stop
                    if (!reading && !seen && unseenFor > (nearEnd ? 1.2f : 2.5f) && moveCooldown <= 0f) StalkMove(false);
                    lampClock -= dt;
                    if (lampClock <= 0f) { lampClock = lampTimer; KillLampBehind(22f); }
                    if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.SetStrongWind(Mathf.InverseLerp(BusZ - 60f, BusZ, PZ));
                    if (BusStopReached()) StartCoroutine(BusStopRoutine());
                    break;
            }
        }

        float BusZ => busStop != null ? busStop.position.z : 200f;
        float Dist(Transform t) => player != null ? Vector3.Distance(t.position, player.transform.position) : 999f;

        bool BusStopReached()
        {
            if (busStop == null || player == null) return false;
            Vector3 d = player.transform.position - busStop.position; d.y = 0;
            return d.magnitude < busRadius;
        }

        void OnBlinkShut()
        {
            if (State == Phase.Glimpse && glimpseSeen) { EndGlimpse(); return; }
            if (State == Phase.Stalk && moveCooldown <= 0f && !(NBReadable.AnyOpen && PZ < 120f)) StalkMove(true);
        }

        // ---------- the glimpse: it stands under a far lamp, in the middle of the road ----------
        void StartGlimpse()
        {
            State = Phase.Glimpse; glimpseT = 0f; glimpseSeen = false;
            int best = -1; float bestScore = 1e9f;
            for (int i = 0; i < SpotCount; i++)
            {
                float dz = robotSpots[i].position.z - PZ;
                if (dz < 45f || lamps[i].mode == NBStreetLamp.Mode.Dead) continue;
                float score = Mathf.Abs(dz - 70f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) { EndGlimpse(); return; }
            Vector3 p = robotSpots[best].position; p.x = Mathf.Lerp(p.x, 0f, 0.7f); // out in the road
            robot.Place(Ground(p), player.transform.position);
            lastSpot = best;
            Debug.Log($"NB street: glimpse at lamp {best} z={p.z:0}");
        }

        void EndGlimpse()
        {
            if (State != Phase.Glimpse) return;
            robot.Hide();
            State = Phase.Stalk;
            stalkStartZ = PZ;
            moveCooldown = 6f;
            unseenFor = 0f;
        }

        int SpotCount => Mathf.Min(robotSpots != null ? robotSpots.Length : 0, lamps != null ? lamps.Length : 0);

        // ---------- the stalk: it is always behind you, a bit closer each time ----------
        void StalkMove(bool duringBlink)
        {
            float progress = Mathf.InverseLerp(stalkStartZ, BusZ - busRadius, PZ);
            float want = Mathf.Lerp(46f, 13f, progress);
            int best = -1; float bestScore = 1e9f;
            for (int i = 0; i < SpotCount; i++)
            {
                if (lamps[i].mode == NBStreetLamp.Mode.Dead && lamps[i].IsDead) continue;
                Vector3 p = robotSpots[i].position;
                float behind = PZ - p.z;
                if (behind < 6f) continue;                         // never ahead of you during the stalk
                if (i == lastSpot) continue;
                float d = Vector3.Distance(p, player.transform.position);
                // don't pop into view with open eyes
                if (!duringBlink && InView(p)) continue;
                float score = Mathf.Abs(d - want) + (lastSpot >= 0 && p.z < robotSpots[lastSpot].position.z ? 20f : 0f); // prefer closing in
                if (score < bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) return;
            Vector3 pos = robotSpots[best].position;
            pos.x += Random.Range(-0.6f, 0.6f);
            robot.Place(Ground(pos), player.transform.position);
            lastSpot = best;
            moveCooldown = (duringBlink ? 3f : 4.5f) * (PZ > BusZ - 45f ? 0.45f : 1f);
            seenFor = 0f;
            if (robot.steps != null && robot.steps.Length > 0)
            {
                stepSrc.transform.position = pos;
                stepSrc.PlayOneShot(robot.steps[Random.Range(0, robot.steps.Length)], 0.7f);
            }
            // the lamps behind it give up, one at a time (the nearest one behind it first)
            NBStreetLamp kill = null; float kz = -1e9f;
            for (int i = 0; i < lamps.Length; i++)
            {
                var l = lamps[i];
                if (l == null || l == busLamp || l.mode == NBStreetLamp.Mode.Dead) continue;
                float lz = l.transform.position.z;
                if (lz < pos.z - 6f && lz > kz) { kz = lz; kill = l; }
            }
            if (kill != null) kill.Kill(Random.Range(0.8f, 1.6f), NBStreetAudio.Instance != null ? NBStreetAudio.Instance.lampPop : null);
            Debug.Log($"NB street: robot -> lamp {best} d={Vector3.Distance(pos, player.transform.position):0.0} blink={duringBlink}");
        }

        void KillLampBehind(float minBehind)
        {
            NBStreetLamp kill = null; float kz = -1e9f;
            foreach (var l in lamps)
            {
                if (l == null || l == busLamp || l.mode == NBStreetLamp.Mode.Dead) continue;
                float lz = l.transform.position.z;
                if (lz < PZ - minBehind && lz > kz) { kz = lz; kill = l; }
            }
            if (kill != null) kill.Kill(Random.Range(0.8f, 1.6f), NBStreetAudio.Instance != null ? NBStreetAudio.Instance.lampPop : null);
        }

        bool InView(Vector3 p)
        {
            if (cam == null) return false;
            Vector3 vp = cam.WorldToViewportPoint(p + Vector3.up * 1.2f);
            return vp.z > 0f && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.2f && vp.y < 1.2f;
        }

        static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 10f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }

        // ---------- the bus stop ----------
        IEnumerator BusStopRoutine()
        {
            State = Phase.BusStop;
            if (robot != null) robot.Hide();
            if (ending == EndingMode.Bus && endingSeq != null) { yield return endingSeq.RunBus(this); yield break; }
            objective = T_Wait;
            phoneReached = false;
            if (beats != null) beats.RingFinal();
            yield return new WaitForSeconds(waitAtStop * 0.5f);
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Duck(0.2f, 2.5f);
            // the payphone keeps ringing; reaching for it (E) is the end. Waiting too long ends it as well.
            for (float t = 0; t < 14f && !phoneReached; t += Time.deltaTime) yield return null;
            objective = "";
            if (phoneReached)
            {
                if (busLamp != null) busLamp.Kill(0.25f, NBStreetAudio.Instance != null ? NBStreetAudio.Instance.lampPop : null);
                yield return new WaitForSeconds(0.45f);
                yield return Attack();
                yield break;
            }
            // the lamp above starts to fail
            if (busLamp != null)
            {
                busLamp.mode = NBStreetLamp.Mode.Flicker; busLamp.flickerRate = 2.2f;
                yield return new WaitForSeconds(2.6f);
                busLamp.Kill(0.9f, NBStreetAudio.Instance != null ? NBStreetAudio.Instance.lampPop : null);
            }
            yield return new WaitForSeconds(1.0f);
            // and the rest nearby, one by one, out into the dark
            var near = new List<NBStreetLamp>();
            foreach (var l in lamps) if (l != null && l != busLamp && l.mode != NBStreetLamp.Mode.Dead && Dist(l.transform) < 70f) near.Add(l);
            near.Sort((a, b) => Dist(a.transform).CompareTo(Dist(b.transform)));
            foreach (var l in near) { l.Kill(0.5f, NBStreetAudio.Instance != null ? NBStreetAudio.Instance.lampPop : null); yield return new WaitForSeconds(0.55f); }
            yield return new WaitForSeconds(1.6f);
            // steps behind you
            Vector3 back = player.transform.position - Flat(cam.transform.forward) * 9f;
            for (int i = 0; i < 4; i++)
            {
                stepSrc.transform.position = Vector3.Lerp(back, player.transform.position, i / 5f);
                if (robot.steps != null && robot.steps.Length > 0) stepSrc.PlayOneShot(robot.steps[i % robot.steps.Length], 0.9f);
                yield return new WaitForSeconds(0.55f - i * 0.08f);
            }
            yield return Attack();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        /// Caught during a run (the bus chase, the courtyard): yanked round, the lunge, a hard cut to black.
        /// Not the end of the game: the caller puts you back at the checkpoint.
        public IEnumerator ChaseDeath(Transform attacker)
        {
            var prev = State; State = Phase.Attack;
            player.InputLocked = true; player.MoveLocked = true;
            if (attacker != null) player.ForceLook(attacker, 0.9f, 24f);
            player.Shake(0.5f);
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Play2D(NBStreetAudio.Instance.servo, 0.8f);
            yield return new WaitForSeconds(0.22f);
            player.Shake(1.4f);
            StartCoroutine(MonoGlitch(0.4f));
            NBStreetHooks.TrySting(1f);
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Play2D(NBStreetAudio.Instance.attack, NBStreetHooks.Loud(0.85f));
            yield return new WaitForSeconds(0.42f);
            fade = 1f;
            yield return new WaitForSeconds(1.3f);
            player.MoveLocked = false;
            State = prev == Phase.Attack ? Phase.BusStop : prev;
        }

        IEnumerator Attack() { return Attack(true); }

        /// The robot-free ending: black, the CCTV epilogue (windows lighting up), the title, "Davomi bor...", credits.
        public IEnumerator EndQuiet()
        {
            State = Phase.End;
            fade = 1f;
            if (player != null) { player.InputLocked = true; player.MoveLocked = true; }
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.StopAll();
            yield return new WaitForSeconds(1.6f);
            if (endingSeq != null) { yield return endingSeq.Epilogue(this); fade = 1f; }
            endText = T_End;
            for (float t = 0; t < 1.5f; t += Time.deltaTime) { endA = t / 1.5f; yield return null; }
            endA = 1f;
            yield return new WaitForSeconds(3f);
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { endA = 1f - t / 1.2f; yield return null; }
            endA = 0f;
            // credits: a slow roll
            creditsOn = true; creditsT = 0f;
            while (creditsT < CreditsLength) { creditsT += Time.deltaTime; yield return null; }
            creditsOn = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            NBStreetFinale.ReturnToMenu();
        }

        bool creditsOn; float creditsT;
        const float CreditsLength = 26f;
        static readonly string[] Credits =
        {
            "RECURSIVE IMPROVEMENT", "",
            "G'oya va rejissyor", "salokh", "",
            "Shahar: Toshkent, 2040", "",
            "Ovozlar", "ElevenLabs (o'zbek tilida)", "",
            "Modellar va teksturalar", "Poly Haven (CC0) · MakeHuman / MPFB (CC0)",
            "Sketchfab (CC BY 4.0): quizzes · GameDev Nick · sMoKi", "olegolegperepelica · Cnodax · Richard Speight · MrUnity",
            "Nikita Filimonov · Unka II · Nathan Powell · hawol · spacelynxcanfly", "gildermanvladimir089 · FrodoUndead · Gamefruit · boat_dfk · Sousinho",
            "shtran · targa · karlwirbelwind · DJMaesen · evolveduk · Aleksey Kozhemyakin", "",
            "Shriftlar", "URW Nimbus Sans Narrow · DejaVu Serif · URW Z003", "",
            "Tovushlar", "CREDITS.md faylida", "",
            "O'ynaganingiz uchun rahmat."
        };

        /// The attack. placeBehind=false when the robot is already where it should be (inside the bus).
        public IEnumerator Attack(bool placeBehind)
        {
            State = Phase.Attack;
            Vector3 fwd = Flat(cam.transform.forward);
            // it is right behind you
            Vector3 p = player.transform.position - fwd * 1.5f;
            if (placeBehind)
            {
                if (killMark != null) { killMark.position = Ground(p); killMark.rotation = Quaternion.LookRotation(fwd, Vector3.up); }
                robot.Place(Ground(p), player.transform.position);
            }
            else if (killMark != null) killMark.SetPositionAndRotation(robot.transform.position, robot.transform.rotation);
            if (NBStreetFinale.RaiseAttack(robot.transform)) { State = Phase.End; yield break; }

            // fallback attack: yank the camera round, lunge, hard cut
            player.InputLocked = true;
            var look = robot.head != null ? robot.head : robot.transform;
            if (placeBehind) player.ForceLook(look, 3f, 22f);      // otherwise the scene already turned you to it, at eye level
            player.Shake(0.4f);
            if (placeBehind && NBStreetAudio.Instance != null) NBStreetAudio.Instance.Play2D(NBStreetAudio.Instance.servo, 0.9f);
            yield return new WaitForSeconds(placeBehind ? 0.35f : 0.06f);
            robot.Lunge();
            player.Shake(1.4f);
            StartCoroutine(MonoGlitch(0.5f));       // a short black-and-white tear, no colour split
            NBStreetHooks.TrySting(1f);
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Play2D(NBStreetAudio.Instance.attack, NBStreetHooks.Loud(0.85f));
            yield return new WaitForSeconds(placeBehind ? 0.55f : 0.3f);
            fade = 1f;                              // hard cut
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.StopAll();
            AudioListener.volume *= 1f;
            State = Phase.End;
            yield return new WaitForSeconds(2.2f);
            if (endingSeq != null) { yield return endingSeq.Epilogue(this); fade = 1f; }
            endText = T_End;
            for (float t = 0; t < 1.5f; t += Time.deltaTime) { endA = t / 1.5f; yield return null; }
            endA = 1f;
            yield return new WaitForSeconds(3.5f);
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { endA = 1f - t / 1.2f; yield return null; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            NBStreetFinale.ReturnToMenu();
        }

        // ---------- shadows only on the few nearest live lamps ----------
        IEnumerator ShadowPicker()
        {
            var tmp = new List<NBStreetLamp>();
            while (true)
            {
                if (player != null && lamps != null)
                {
                    tmp.Clear();
                    foreach (var l in lamps) if (l != null && l.lightSrc != null) tmp.Add(l);
                    tmp.Sort((a, b) => Dist(a.transform).CompareTo(Dist(b.transform)));
                    int on = 0;
                    foreach (var l in tmp)
                    {
                        bool want = on < shadowLamps && l.shadowCandidate && l.mode != NBStreetLamp.Mode.Dead && Dist(l.transform) < 45f;
                        if (want) on++;
                        var s = want ? LightShadows.Soft : LightShadows.None;
                        if (l.lightSrc.shadows != s) l.lightSrc.shadows = s;
                    }
                }
                yield return new WaitForSeconds(0.4f);
            }
        }

        // ---------- pause ----------
        void HandlePause()
        {
            if (State == Phase.Attack || State == Phase.End) return;
            bool esc = false, menu = false;
            if (NBReadable.AnyOpen || NBReadable.EscFrame == Time.frameCount) return;     // Esc closes the page first
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) { esc = kb.escapeKey.wasPressedThisFrame; menu = kb.mKey.wasPressedThisFrame; }
#else
            esc = Input.GetKeyDown(KeyCode.Escape); menu = Input.GetKeyDown(KeyCode.M);
#endif
            if (esc)
            {
                paused = !paused;
                Time.timeScale = paused ? 0f : 1f;
                AudioListener.pause = paused;
                Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = paused;
            }
            if (paused && menu)
            {
                paused = false; Time.timeScale = 1f; AudioListener.pause = false;
                NBStreetFinale.ReturnToMenu();
            }
        }

        // ---------- HUD ----------
        GUIStyle Style(int size, TextAnchor a)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = a, wordWrap = true };
            if (font != null) s.font = font;
            return s;
        }

        // ---- the attack glitch: the picture drops to monochrome and tears in horizontal bands for a moment ----
        float glitchUntil; Rect[] glitchBars = new Rect[0]; float[] glitchShade = new float[0];
        IEnumerator MonoGlitch(float dur)
        {
            var go = new GameObject("NB_AttackGlitch");
            var vol = go.AddComponent<UnityEngine.Rendering.Volume>(); vol.isGlobal = true; vol.priority = 80f;
            var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            var ca = prof.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true); ca.saturation.Override(-100f); ca.contrast.Override(45f); ca.postExposure.Override(0.4f);
            vol.sharedProfile = prof;
            glitchUntil = Time.time + dur;
            while (Time.time < glitchUntil)
            {
                vol.weight = Random.value < 0.75f ? 1f : 0.3f;
                int n = Random.Range(2, 6); glitchBars = new Rect[n]; glitchShade = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float y = Random.value * Screen.height, hh = Random.Range(4f, Screen.height * 0.07f);
                    glitchBars[i] = new Rect(Random.Range(-40f, 40f), y, Screen.width, hh); glitchShade[i] = Random.value < 0.6f ? 0f : 0.85f;
                }
                yield return new WaitForSeconds(Random.Range(0.03f, 0.07f));
            }
            glitchBars = new Rect[0];
            Destroy(prof); Destroy(go);
        }

        void OnGUI()
        {
            float w = Screen.width, h = Screen.height, k = h / 1080f;
            GUI.depth = -100;
            if (objectiveA > 0.01f)
            {
                GUI.color = new Color(0.85f, 0.83f, 0.78f, objectiveA * 0.85f);
                GUI.Label(new Rect(40 * k, 34 * k, w * 0.5f, 40 * k), objective, Style(Mathf.RoundToInt(26 * k), TextAnchor.UpperLeft));
            }
            if (hintA > 0.01f)
            {
                GUI.color = new Color(0.7f, 0.7f, 0.68f, hintA * 0.7f);
                GUI.Label(new Rect(40 * k, 72 * k, w * 0.5f, 34 * k), hint, Style(Mathf.RoundToInt(18 * k), TextAnchor.UpperLeft));
            }
            for (int i = 0; i < glitchBars.Length; i++) { float c = glitchShade[i]; GUI.color = new Color(c, c, c, 0.55f); GUI.DrawTexture(glitchBars[i], white); }
            if (fade > 0.001f) { GUI.color = new Color(0, 0, 0, fade); GUI.DrawTexture(new Rect(0, 0, w, h), white); }
            if (endA > 0.001f)
            {
                GUI.color = new Color(0.8f, 0.78f, 0.74f, endA);
                GUI.Label(new Rect(0, h * 0.45f, w, 60 * k), endText, Style(Mathf.RoundToInt(38 * k), TextAnchor.MiddleCenter));
            }
            if (creditsOn)
            {
                float lh = 46f * k, y0 = h + 20f * k - creditsT * (h + Credits.Length * lh) / (CreditsLength - 2f);
                for (int i = 0; i < Credits.Length; i++)
                {
                    float y = y0 + i * lh; if (y < -lh || y > h) continue;
                    bool head = i == 0 || (i > 0 && Credits[i - 1] == "" && i + 1 < Credits.Length && Credits[i + 1] != "");
                    GUI.color = head ? new Color(0.62f, 0.6f, 0.56f, 1f) : new Color(0.88f, 0.86f, 0.8f, 1f);
                    GUI.Label(new Rect(0, y, w, lh), Credits[i], Style(Mathf.RoundToInt((i == 0 ? 40 : head ? 22 : 28) * k), TextAnchor.MiddleCenter));
                }
            }
            if (paused)
            {
                GUI.color = new Color(0, 0, 0, 0.7f); GUI.DrawTexture(new Rect(0, 0, w, h), white);
                GUI.color = new Color(0.85f, 0.83f, 0.78f, 1f);
                GUI.Label(new Rect(0, h * 0.38f, w, 60 * k), T_Pause, Style(Mathf.RoundToInt(44 * k), TextAnchor.MiddleCenter));
                GUI.Label(new Rect(0, h * 0.48f, w, 40 * k), T_Resume, Style(Mathf.RoundToInt(24 * k), TextAnchor.MiddleCenter));
                GUI.Label(new Rect(0, h * 0.53f, w, 40 * k), T_Menu, Style(Mathf.RoundToInt(24 * k), TextAnchor.MiddleCenter));
            }
            GUI.color = Color.white;
        }

        void OnDestroy() { if (Instance == this) Instance = null; Time.timeScale = 1f; AudioListener.pause = false; }
    }
}
