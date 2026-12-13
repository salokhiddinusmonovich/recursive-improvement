using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild
{
    /// The bus ending (default) and the CCTV epilogue.
    /// Bus stop: [E] sit on the bench (the camera lowers with a breath) — the world goes quiet, the lamps around die,
    /// the old payphone rings (optional: [E] at the booth, your own voice on the line). Headlights in the fog: an empty
    /// driverless bus pulls in, "> SALOM" on its route display, the doors hiss open. [E] step in, the doors close, the
    /// bus moves off. In the dark window the robot's reflection stands right behind you — turn — attack.
    /// Epilogue: a high CCTV shot of the street at 03:14, black-and-white, windows lighting up one by one with a
    /// ZARYA robot silhouette in each; "MENI O'CHIRASANMI?" types out; title; "Davomi bor...".
    public class NBStreetEnding : MonoBehaviour
    {
        [Header("Bench")]
        public Transform seat;                 // where the eye goes when sitting (position + facing)
        public float sitReach = 2.0f;
        public AudioClip sitBreath;

        [Header("Payphone")]
        public Transform phone;
        public string phoneVoiceKey = "p_call1";

        [Header("Bus")]
        public Transform bus;                  // root; drives along +Z
        public Vector3 busStartPos, busStopPos;
        public Transform doorL, doorR;         // slide along the bus's local Z
        public Light[] headLights;
        public Light[] interior;
        public Renderer[] interiorLamps;       // emissive panels
        public Transform standPoint;           // child of bus: where the player stands, facing the window
        public Transform robotSeat;            // child of bus: right behind the player
        public NBWindowReflection reflection; // the window beside the seat: a real mirror image of the cabin
        public NBWindowReflection partition;  // the tinted glass partition in front of the seat: the reveal happens in it
        public Transform robotMirror;          // child of bus: mirrored outside the dark window (reads as a reflection)
        public AudioClip busIdle, busDoor;
        public AudioClip busArrive, busDepart, busKneel, busDoorOpen, busDoorClose, busInterior, busChime;   // the bus 2040 set
        AudioSource cabinLoop;
        public float arriveTime = 11f;
        public Transform busBody;              // child of bus: sways and kneels
        public Transform seatPoint, doorOut, doorIn, aisle, pole;   // the boarding path (children of busBody)
        public Renderer face, display;         // the LED face bar (pulses when it speaks); the front route display
        public Texture2D displayNext;          // "> KEYINGI: UY" after the doors close
        [Tooltip("Announcer clips (Resources/Voice/<lang>/<key>); silent with subtitles until they exist.")]
        public string[] voiceKeys = { "bus_salom", "bus_sit", "bus_doors", "bus_next" };

        [Header("Epilogue")]
        public Camera cctvCam;
        public Volume cctvVolume;
        public GameObject[] windowRobots;      // lit windows with a robot silhouette, all off at start
        public float epilogueTime = 12f;
        /// The ZARYA-UY unit that rides the bus (sitting); it becomes the game's robot for the reflection and the attack.
        public NBStreetRobot busRider;

        [Header("Run for the bus")]
        public NBStreetChaser chaser;          // the rigged unit that smashes out of the porch across the street
        public NBStreetBreachDoor porchDoor;
        public Transform chaserStart;          // inside the stairwell, right behind the door, facing the street
        public Transform chaserExit;           // out on the porch slab
        public float chaserSpeed = 5.4f, catchRadius = 1.25f, boardRadius = 1.7f;
        public AudioClip chaseHit, chaseGlass, chaseMusic;
        public GameObject doorCrack;           // a crack decal on the bus door glass (after a few blows)
        public Light streetSweep;              // a sodium lamp sweeping past the windows while the bus drives

        NBStreetGame game;
        /// Test hook (player-build captures): skips the waits and presses [E] at each prompt.
        public static bool AutoPlay;
        /// The current step of the ending, for captures and logs.
        public static string Stage = "";
        static void SetStage(string st) { Stage = st; Debug.Log("NB ending: " + st); }
        string prompt = "", sub = "", cctvText = "", title = "";
        float subUntil, subA, titleA;
        bool cctvOn;
        Font font;
        AudioSource busSrc, phoneSrc;
        static readonly int EmId = Shader.PropertyToID("_EmissionColor");
        Texture2D white;

        void Start()
        {
            font = Resources.Load<Font>("NBMono");
            white = Texture2D.whiteTexture;
            if (bus != null)
            {
                busStartPos = busStartPos == Vector3.zero ? bus.position + Vector3.back * 90f : busStartPos;
                busStopPos = busStopPos == Vector3.zero ? bus.position : busStopPos;
                bus.gameObject.SetActive(false);
                busSrc = bus.gameObject.AddComponent<AudioSource>();
                busSrc.spatialBlend = 1f; busSrc.minDistance = 4f; busSrc.maxDistance = 90f; busSrc.loop = true; busSrc.playOnAwake = false; busSrc.dopplerLevel = 0f; busSrc.clip = busIdle;
            }
            if (phone != null)
            {
                var g = new GameObject("PhoneSrc"); g.transform.SetParent(phone, false);
                phoneSrc = g.AddComponent<AudioSource>(); phoneSrc.spatialBlend = 1f; phoneSrc.minDistance = 1f; phoneSrc.maxDistance = 18f; phoneSrc.playOnAwake = false; phoneSrc.dopplerLevel = 0f;
            }
            if (cctvCam != null) cctvCam.enabled = false;
            if (cctvVolume != null) cctvVolume.weight = 0f;
            if (windowRobots != null) foreach (var w in windowRobots) if (w != null) w.SetActive(false);
            SetInterior(0f);
        }

        string runHint = "";
        void Update() { subA = Mathf.MoveTowards(subA, Time.time < subUntil ? 1f : 0f, Time.deltaTime * 2.5f); }

        void Sub(string s, float t) { sub = s; subUntil = Time.time + t; }

        float FlatDist(Transform t) { if (t == null || game == null) return 1e9f; Vector3 d = t.position - game.player.transform.position; d.y = 0; return d.magnitude; }

        // ======================= the bus stop =======================
        public IEnumerator RunBus(NBStreetGame g)
        {
            game = g;
            var p = g.player;
            var audio = NBStreetAudio.Instance;
            g.robot.Hide();
            if (busRider != null) { g.robot = busRider; busRider.Hide(); }
            if (chaser != null) chaser.SetVisible(false);
            NBStreetGame.Checkpoint("street_busstop");
            g.ShowObjective("Avtobusni kut", "Skameykaga o'tir: [E]", 8f);
            // 1. sit (or wait it out)
            bool sitting = false;
            float waited = 0f;
            if (AutoPlay) { sitting = FlatDist(seat) < 30f; waited = 99f; }
            while (!sitting && waited < 25f)
            {
                prompt = FlatDist(seat) < sitReach ? "[E] o'tirish" : "";
                if (prompt != "" && NBReadable.PressedE() && !NBReadable.AnyOpen) sitting = true;
                waited += Time.deltaTime;
                yield return null;
            }
            prompt = "";
            if (sitting) yield return Sit(p, true);
            if (audio != null) audio.Duck(0.2f, 4f);
            yield return new WaitForSeconds(4f);

            // 2. the lamps around give up, one by one (not the one over the stop)
            var near = new List<NBStreetLamp>();
            foreach (var l in g.lamps) if (l != null && l != g.busLamp && l.mode != NBStreetLamp.Mode.Dead && FlatDist(l.transform) < 80f) near.Add(l);
            near.Sort((a, b) => FlatDist(a.transform).CompareTo(FlatDist(b.transform)));
            near.Reverse();
            foreach (var l in near) { l.Kill(0.6f, audio != null ? audio.lampPop : null); yield return new WaitForSeconds(0.7f); }
            if (g.busLamp != null) { g.busLamp.mode = NBStreetLamp.Mode.Flicker; g.busLamp.flickerRate = 1.4f; }

            // 3. the payphone rings (optional)
            if (!AutoPlay) yield return Phone(p, sitting);

            // 4. headlights in the fog: the bus
            if (bus != null) yield return BusArrives();
            else { yield return g.Attack(true); yield break; }

            // 5. the doors open, it greets you — and across the street the porch door bursts: run
            if (chaser == null || porchDoor == null)
            {
                if (sitting) yield return Sit(p, false);
                while (FlatDist(doorOut) > 3.6f && !AutoPlay) yield return null;
                yield return Board(p); yield break;
            }
            while (true)
            {
                int result = 0;
                yield return Chase(p, sitting, r => result = r);
                if (result > 0) break;
                // caught: a real death, back to the bench, the bus waiting again
                NBStreetGame.ThreatActive = false;
                yield return g.ChaseDeath(chaser.head != null ? chaser.head : chaser.transform);
                yield return Respawn(p);
                sitting = true;
                yield return new WaitForSeconds(1.2f);
                yield return Doors(true); SetStage("doors_open");
            }
            yield return Escape(p);
        }

        // ======================= the run =======================
        IEnumerator StandUpFree(NBPlayer p)
        {
            // eyes rise with the body; the mouse and the legs are yours from the first frame
            float e0 = p.EyeOffset;
            for (float t = 0; t < 0.35f; t += Time.deltaTime) { p.EyeOffset = Mathf.Lerp(e0, 0f, Mathf.SmoothStep(0f, 1f, t / 0.35f)); yield return null; }
            p.EyeOffset = 0f;
        }

        /// Where the chaser heads: straight at you, around the front of the bus if the bus is in the way.
        Vector3 ChaseTarget(Vector3 from, Vector3 to)
        {
            if (bus == null || !bus.gameObject.activeSelf) return to;
            Vector3 lf = bus.InverseTransformPoint(from), lt = bus.InverseTransformPoint(to);
            const float hw = 1.6f, hl = 6.4f;
            // the bus is a box; if the straight line passes through it, go round its nearer end on the target's side
            Vector3 d = lt - lf; bool hit = false;
            for (int i = 1; i < 12 && !hit; i++) { Vector3 q = lf + d * (i / 12f); hit = Mathf.Abs(q.x) < hw && Mathf.Abs(q.z) < hl; }
            if (!hit) return to;
            float endZ = (lf.z + lt.z) * 0.5f >= 0f ? hl + 1.2f : -hl - 1.2f;
            float side = lt.x >= 0f ? hw + 0.7f : -hw - 0.7f;
            Vector3 corner = new Vector3(Mathf.Abs(lf.x) < hw + 0.3f ? side : (lf.x > 0 ? hw + 0.7f : -hw - 0.7f), 0f, endZ);
            if (Mathf.Abs(lf.z) > hl + 0.6f) corner = new Vector3(side, 0f, endZ);
            return bus.TransformPoint(corner);
        }

        void PlaceChaser(Vector3 pos, Vector3 fwd, bool ground = true)
        {
            if (ground)
            {
                // feet follow the ground smoothly (off the porch slab, over the kerb)
                float gy = Ground(pos).y;
                pos.y = Mathf.Lerp(chaser.transform.position.y, gy, Mathf.Clamp01(Time.deltaTime * 12f));
            }
            chaser.transform.position = pos;
            fwd.y = 0f; if (fwd.sqrMagnitude > 1e-4f) chaser.transform.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
        }

        /// One try at the run. result: +1 made it to the doors, -1 caught.
        IEnumerator Chase(NBPlayer p, bool sitting, System.Action<int> result)
        {
            NBStreetGame.ThreatActive = true;
            SetStage("breach");
            StartCoroutine(Speak(0, "Salom. Siz kutgan avtobus keldi.", 3f));
            p.InputLocked = false; p.MoveLocked = false; p.SetCollision(true);
            if (sitting) StartCoroutine(StandUpFree(p));
            porchDoor.ResetDoor();
            chaser.SetVisible(true);
            PlaceChaser(chaserStart.position, chaserStart.forward, false);
            runHint = "";
            chaser.Play("Idle", 1f, 0f);
            bool glanced = false;
            var breach = StartCoroutine(porchDoor.Breach(k =>
            {
                p.Shake(NBStreetBreachDoor.ShakeAt(porchDoor.transform.position, p.transform.position, 0.9f * k));
                // the first blow turns your head a little toward it (soft, short; the mouse wins)
                if (!glanced) { glanced = true; if (!Visible(porchDoor.transform.position, p)) p.ForceLook(porchDoor.transform, 0.45f, 3.5f); }
                if (k >= 1f) StartCoroutine(BurstAudio(p));
            }));
            float t = 0f, v = 0f; bool shoving = false, running = false;
            Vector3 exitP = chaserExit.position;
            while (true)
            {
                float dt = Time.deltaTime; t += dt;
                if (AutoPlay) AutoRun(p, t);
                // the shove: forces out through the burst leaf, onto the porch, stumbles
                if (!shoving && t > 1.05f) { shoving = true; chaser.Play("Shove", 1f, 0.1f); }
                if (shoving && !running)
                {
                    float u = Mathf.Clamp01((t - 1.8f) / 0.85f);
                    Vector3 to = (p.transform.position - exitP);
                    PlaceChaser(Vector3.Lerp(chaserStart.position, exitP, u * u * (3f - 2f * u)), Vector3.Slerp(chaserStart.forward, to.normalized, Mathf.Clamp01((u - 0.6f) / 0.4f)), false);
                    if (t > 1.05f + chaser.ClipLength("Shove") - 0.05f) { running = true; chaser.Play("Run", 1.15f, 0.12f); SetStage("chase"); v = 2.2f; }
                }
                if (running)
                {
                    v = Mathf.MoveTowards(v, chaserSpeed, dt * 6f);
                    Vector3 cpos = chaser.transform.position;
                    Vector3 goal = ChaseTarget(cpos, p.transform.position);
                    Vector3 dir = goal - cpos; dir.y = 0f;
                    Vector3 fwd = Vector3.RotateTowards(chaser.transform.forward, dir.normalized, dt * 7f, 0f);
                    PlaceChaser(cpos + fwd * v * dt, fwd);
                    chaser.Play("Run", Mathf.Lerp(0.8f, 1.2f, v / chaserSpeed), 0.12f, false);
                }
                runHint = t > 0.8f ? "[SHIFT] + [W]  Yugur! Avtobusga!" : "";
                Vector3 dd = chaser.transform.position - p.transform.position; dd.y = 0f;
                if (running && dd.magnitude < catchRadius) { runHint = ""; StopCoroutine(breach); chaser.Play("Hammer", 1.4f, 0.05f); SetStage("caught"); result(-1); yield break; }
                if (FlatDist(doorOut) < boardRadius) { runHint = ""; SetStage("made_it"); result(1); yield break; }
                yield return null;
            }
        }

        bool Visible(Vector3 at, NBPlayer p)
        {
            if (p.cam == null) return true;
            Vector3 vp = p.cam.WorldToViewportPoint(at);
            return vp.z > 0f && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f;
        }

        IEnumerator BurstAudio(NBPlayer p)
        {
            var audio = NBStreetAudio.Instance;
            if (audio != null) audio.Duck(0.35f, 0.3f);
            yield return new WaitForSeconds(0.25f);
            NBStreetHooks.TrySting(0.8f);
            if (chaseMusic != null)
            {
                var g = new GameObject("ChaseMusic"); var a = g.AddComponent<AudioSource>(); a.clip = chaseMusic; a.spatialBlend = 0f; a.volume = NBStreetHooks.Loud(0.55f); a.Play();
                Destroy(g, chaseMusic.length + 0.2f);
            }
        }

        /// Capture runs: the player sits for a beat, then sprints for the doors (as a person would).
        void AutoRun(NBPlayer p, float t)
        {
            if (t < 1.3f) { if (t < 0.6f) return; p.Teleport(p.transform.position, Mathf.LerpAngle(p.Yaw, Yaw(porchDoor.transform.position - p.transform.position), Time.deltaTime * 3f), 2f); return; }
            Vector3 to = Ground(doorOut.position) - p.transform.position; to.y = 0f;
            if (t < 2.4f) { p.Teleport(p.transform.position, Mathf.LerpAngle(p.Yaw, Yaw(porchDoor.transform.position - p.transform.position), Time.deltaTime * 4f), 2f); return; }
            float step = Mathf.Min(to.magnitude, p.sprintSpeed * Time.deltaTime);
            p.Teleport(p.transform.position + to.normalized * step, Mathf.LerpAngle(p.Yaw, Yaw(to), Time.deltaTime * 5f), 4f);
        }
        static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;

        /// Back at the checkpoint: on the bench, the door repaired, the bus waiting with its doors shut.
        IEnumerator Respawn(NBPlayer p)
        {
            NBStreetGame.Checkpoint("street_busstop");
            SetStage("respawn");
            chaser.SetVisible(false);
            porchDoor.ResetDoor();
            if (doorCrack != null) doorCrack.SetActive(false);
            // doors shut, instantly
            if (doorL != null && doorR != null)
            {
                var fl = doorL.Find("Fold"); var fr = doorR.Find("Fold");
                doorL.localRotation = Quaternion.identity; doorR.localRotation = Quaternion.identity;
                if (fl != null) fl.localRotation = Quaternion.identity; if (fr != null) fr.localRotation = Quaternion.identity;
            }
            SetInterior(0.6f);
            p.InputLocked = true; p.MoveLocked = true;
            p.Teleport(new Vector3(seat.position.x, p.transform.position.y, seat.position.z), seat.eulerAngles.y, 4f);
            p.EyeOffset = -0.52f;
            yield return null;
            for (float t = 0; t < 1.4f; t += Time.deltaTime) { game.Fade = 1f - t / 1.4f; yield return null; }
            game.Fade = 0f;
            p.InputLocked = false;
        }

        /// You made it: in, turn, the doors slam in its face. It hammers on the glass; the bus pulls away.
        IEnumerator Escape(NBPlayer p)
        {
            var audio = NBStreetAudio.Instance;
            p.InputLocked = true; p.MoveLocked = true; p.SetCollision(false);
            // up the step in one go, turning back toward the doors
            Vector3 a = p.transform.position, b = doorIn.position + (bus.position - doorIn.position).normalized * 0.35f;
            b.y = doorIn.position.y;
            float yaw0 = p.Yaw, yawOut = doorOut.eulerAngles.y + 180f;
            StartCoroutine(DoorsFast());
            for (float t = 0; t < 0.6f; t += Time.deltaTime)
            {
                float k = t / 0.6f;
                Vector3 pos = Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, k)); pos.y = Mathf.Lerp(a.y, b.y, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k * 1.6f)));
                p.Teleport(pos, Mathf.LerpAngle(yaw0, yawOut, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.3f) / 0.7f))), Mathf.Lerp(p.Pitch, 17f, k));          // eyes down to the glass, where it will hit
                p.EyeOffset = -Mathf.Sin(k * Mathf.PI) * 0.1f; p.Roll = Mathf.Sin(k * Mathf.PI) * -3f;
                if (k > 0.5f && k - Time.deltaTime / 0.6f <= 0.5f) { p.ScriptStep(); p.Shake(0.15f); }
                yield return null;
            }
            p.EyeOffset = 0f; p.Roll = 0f;
            p.InputLocked = false;                 // you can look; the legs stay (you are holding the pole)
            SetInterior(0.07f);                    // nearly dark: it is a shape against the glass, the slit, the crack
            SetStage("doors_slam");
            // it reaches the doors and pounds the glass, its broken face pressed to it in the dark
            Vector3 hamPos = doorOut.position + doorOut.forward * 0.42f;
            float tt = 0f, v = chaserSpeed; bool atDoor = false; int hits = 0; float hitT = 0f;
            Vector3 start = bus.position; float dist = 0f, bv = 0f; bool moving = false, risen = false;
            while (tt < 7.5f)
            {
                float dt = Time.deltaTime; tt += dt;
                Vector3 cpos = chaser.transform.position;
                Vector3 goal = atDoor ? doorOut.position + doorOut.forward * 0.42f : ChaseTarget(cpos, hamPos);
                if (!atDoor)
                {
                    Vector3 dir = goal - cpos; dir.y = 0f;
                    if (dir.magnitude < 0.35f) { atDoor = true; chaser.Play("Hammer", 1.25f, 0.08f); hitT = 0.2f; SetStage("hammer"); }
                    else { Vector3 fwd = Vector3.RotateTowards(chaser.transform.forward, dir.normalized, dt * 8f, 0f); PlaceChaser(cpos + dir.normalized * Mathf.Min(dir.magnitude, v * dt), fwd); }
                }
                else
                {
                    // stuck to the doors; once the bus rolls it runs alongside, then falls back
                    float lag = moving ? Mathf.Max(0f, (tt - 4.6f)) * 3.5f : 0f;
                    if (lag > 0.5f && chaser.Running == false) chaser.Play("Run", 1.2f, 0.15f);
                    PlaceChaser(goal - bus.forward * lag * lag * 0.5f, lag > 0.5f ? bus.forward : doorOut.forward);
                    hitT -= dt;
                    if (lag < 0.5f && hitT <= 0f)
                    {
                        hits++; hitT = 0.36f + Random.Range(-0.05f, 0.08f);
                        Vector3 gp = (doorL.position + doorR.position) * 0.5f + Vector3.up * 1.3f;
                        if (chaseHit != null) AudioSource.PlayClipAtPoint(chaseHit, gp, NBStreetHooks.Loud(0.85f));
                        if (chaseGlass != null && hits % 3 == 0) AudioSource.PlayClipAtPoint(chaseGlass, gp, NBStreetHooks.Loud(0.5f));
                        p.Shake(0.18f);
                        if (hits == 4 && doorCrack != null) doorCrack.SetActive(true);
                    }
                }
                // the bus: up from the kneel after the doors, then away
                if (!risen && tt > 1.6f) { risen = true; StartCoroutine(Rise()); }
                if (tt > 3.2f) { moving = true; bv = Mathf.Min(7f, bv + dt * 1.6f); dist += bv * dt; bus.position = start + bus.forward * dist; if (busSrc != null) busSrc.pitch = Mathf.Lerp(0.55f, 1.2f, bv / 10f); }
                p.Teleport(b + (bus.position - start));
                if (tt > 4.4f && Stage != "pull_away") SetStage("pull_away");
                yield return null;
            }
            // it stands in the road behind, in the fog, and is gone
            chaser.Play("Idle", 1f, 0.3f);
            StartCoroutine(FadeOutChaser(6f));
            NBStreetGame.ThreatActive = false;
            if (audio != null) audio.Duck(0.15f, 2f);
            yield return Seat(p, start, dist, bv);
        }

        IEnumerator FadeOutChaser(float t) { yield return new WaitForSeconds(t); if (chaser != null) chaser.SetVisible(false); }

        IEnumerator Rise()
        {
            for (float t = 0; t < 1f; t += Time.deltaTime) { float k = 1f - Mathf.SmoothStep(0f, 1f, t); bodyDrop = 0.075f * k; bodyRoll = -1.6f * k; yield return null; }
            bodyDrop = 0f; bodyRoll = 0f;
        }

        /// The doors slam: one hard, fast close.
        IEnumerator DoorsFast()
        {
            if (busDoorClose != null) AudioSource.PlayClipAtPoint(busDoorClose, (doorL.position + doorR.position) * 0.5f, 1f);
            var foldL = doorL.Find("Fold"); var foldR = doorR.Find("Fold");
            float a0 = 82f;
            for (float t = 0; t < 0.45f; t += Time.deltaTime)
            {
                float u = t / 0.45f; float a = a0 * (1f - u * u);
                doorL.localRotation = Quaternion.Euler(0, -a, 0); doorR.localRotation = Quaternion.Euler(0, a, 0);
                if (foldL != null) foldL.localRotation = Quaternion.Euler(0, 2f * a, 0); if (foldR != null) foldR.localRotation = Quaternion.Euler(0, -2f * a, 0);
                yield return null;
            }
            doorL.localRotation = doorR.localRotation = Quaternion.identity;
            if (foldL != null) foldL.localRotation = Quaternion.identity; if (foldR != null) foldR.localRotation = Quaternion.identity;
        }

        IEnumerator Sit(NBPlayer p, bool down)
        {
            p.InputLocked = true;
            if (down)
            {
                if (sitBreath != null) AudioSource.PlayClipAtPoint(sitBreath, p.transform.position, 0.6f);
                Vector3 a = p.transform.position, b = new Vector3(seat.position.x, a.y, seat.position.z);
                float yaw0 = p.Yaw, yaw1 = seat.eulerAngles.y;
                for (float t = 0; t < 1.4f; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t / 1.4f);
                    p.Teleport(Vector3.Lerp(a, b, k), Mathf.LerpAngle(yaw0, yaw1, k), Mathf.Lerp(p.Pitch, 4f, k * 0.2f));
                    p.EyeOffset = -0.52f * k; p.Roll = Mathf.Sin(k * Mathf.PI) * 2f;
                    yield return null;
                }
                p.Roll = 0f;
                p.InputLocked = false; p.MoveLocked = true;      // look around, don't walk
            }
            else
            {
                p.MoveLocked = false; p.InputLocked = true;
                for (float t = 0; t < 0.9f; t += Time.deltaTime) { p.EyeOffset = -0.52f * (1f - Mathf.SmoothStep(0f, 1f, t / 0.9f)); yield return null; }
                p.EyeOffset = 0f; p.InputLocked = false;
            }
        }

        IEnumerator Phone(NBPlayer p, bool sitting)
        {
            if (phone == null) yield break;
            var ring = RingClip();
            bool picked = false;
            for (int n = 0; n < 5 && !picked; n++)
            {
                if (phoneSrc != null) phoneSrc.PlayOneShot(ring, 0.9f);
                for (float t = 0; t < 4f && !picked; t += Time.deltaTime)
                {
                    bool near = FlatDist(phone) < 2.4f;
                    prompt = near ? "[E] go'shakni ko'tarish" : (sitting && n == 0 && t < 2f ? "" : prompt);
                    if (near && NBReadable.PressedE() && !NBReadable.AnyOpen) picked = true;
                    if (sitting && NBReadable.PressedE() && !near && t > 0.3f) { yield return Sit(p, false); sitting = false; }
                    yield return null;
                }
            }
            prompt = "";
            if (!picked) yield break;
            if (phoneSrc != null) phoneSrc.Stop();
            p.InputLocked = true;
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Duck(0.15f, 0.5f);
            yield return new WaitForSeconds(0.8f);
            // your own voice, through a phone line
            var clip = NBVoice.Load(phoneVoiceKey);
            if (clip != null)
            {
                var g = new GameObject("PhoneVoice"); g.transform.SetParent(p.cam.transform, false); g.transform.localPosition = new Vector3(0.12f, 0f, 0.05f);
                var s = g.AddComponent<AudioSource>(); s.spatialBlend = 0.6f; s.volume = 0.9f;
                g.AddComponent<AudioHighPassFilter>().cutoffFrequency = 450f;
                g.AddComponent<AudioLowPassFilter>().cutoffFrequency = 3000f;
                g.AddComponent<AudioDistortionFilter>().distortionLevel = 0.35f;
                s.clip = clip; s.Play();
                Destroy(g, clip.length + 0.5f);
            }
            Sub("Hey. Bu menman. Sen. Go'shakni qo'yma.", 3.5f);
            yield return new WaitForSeconds(3.8f);
            Sub("(bu... mening ovozim)", 2.5f);
            yield return new WaitForSeconds(2.6f);
            p.InputLocked = false;
        }

        // ---- the bus's own motion: body sway / kneel on top of the root's travel ----
        float bodyPitch, bodyRoll, bodyDrop, faceAmp, facePulseUntil;
        Vector3 bodyBase; bool bodyInit;

        void LateUpdate()
        {
            if (interiorLevel > 0f) ApplyInterior();
            if (busBody != null)
            {
                if (!bodyInit) { bodyBase = busBody.localPosition; bodyInit = true; }
                busBody.localPosition = bodyBase + Vector3.down * bodyDrop;
                busBody.localRotation = Quaternion.Euler(bodyPitch, 0f, bodyRoll);
            }
            if (face != null)
            {
                // the face bar breathes slowly; while it speaks it flickers with the "voice"
                float k = 0.55f + 0.15f * Mathf.Sin(Time.time * 1.6f);
                if (Time.time < facePulseUntil) k = 0.5f + 1.3f * Mathf.PerlinNoise(Time.time * 14f, 0.3f) * Mathf.Abs(Mathf.Sin(Time.time * 9f));
                faceAmp = Mathf.Lerp(faceAmp, k, Time.deltaTime * 18f);
                var mpb = new MaterialPropertyBlock(); face.GetPropertyBlock(mpb);
                mpb.SetColor(EmId, new Color(0.45f, 0.8f, 1f) * 1.6f * faceAmp); face.SetPropertyBlock(mpb);
            }
        }

        /// The bus speaks: a three-note chime, then the announcer line (clip if it exists), subtitles, the face pulses.
        IEnumerator Speak(int key, string text, float minTime, bool chime = true)
        {
            var src = busSrc != null ? busSrc : null;
            if (chime)
            {
                if (bus != null) AudioSource.PlayClipAtPoint(busChime != null ? busChime : ChimeClip(), bus.position + bus.forward * 3f + Vector3.up * 2.2f, 0.6f);
                yield return new WaitForSeconds(busChime != null ? 1.3f : 0.9f);
            }
            // the bus always speaks Uzbek (ElevenLabs recordings, PA band-passed): Resources/Voice/uz/bus/<key>
            AudioClip clip = null;
            if (key >= 0 && key < voiceKeys.Length) { clip = Resources.Load<AudioClip>("Voice/uz/bus/" + voiceKeys[key]); if (clip == null) clip = NBVoice.Load(voiceKeys[key]); }
            float len = clip != null ? clip.length : minTime;
            if (clip != null && bus != null)
            {
                var g = new GameObject("BusVoice"); g.transform.SetParent(bus, false); g.transform.localPosition = new Vector3(0, 2.2f, 2.5f);
                var a = g.AddComponent<AudioSource>(); a.spatialBlend = 0.7f; a.minDistance = 3f; a.maxDistance = 40f; a.clip = clip; a.Play();
                Destroy(g, clip.length + 0.3f);
            }
            Sub("AVTOBUS: " + text, len + 0.8f);
            facePulseUntil = Time.time + len;
            yield return new WaitForSeconds(len);
        }

        IEnumerator BusArrives()
        {
            bus.position = busStartPos; bus.gameObject.SetActive(true);
            SetHeadlights(1f); SetInterior(0f); SetStage("arrive");
            if (display != null) display.enabled = true;
            if (busSrc != null && busSrc.clip != null) { busSrc.pitch = 1.2f; busSrc.volume = busArrive != null ? 0.15f : 0.6f; busSrc.Play(); }
            if (busArrive != null)
            {
                // the recording comes in from the left (the way the bus approaches the stop) and stops with a pssh
                var g = new GameObject("BusArriveSfx"); var a = g.AddComponent<AudioSource>(); a.spatialBlend = 0f; a.clip = busArrive; a.volume = 0.9f; a.Play();
                Destroy(g, busArrive.length + 0.5f);
                arriveTime = Mathf.Max(arriveTime, busArrive.length - 1.2f);
            }
            // headlights far down the street, gliding in silently, braking late; the body dips on the brakes
            float prevV = 0f, dist = Vector3.Distance(busStartPos, busStopPos);
            Vector3 fwd = (busStopPos - busStartPos).normalized;
            for (float t = 0; t < arriveTime; t += Time.deltaTime)
            {
                float u = t / arriveTime;
                float k = 1f - Mathf.Pow(1f - u, 2.6f);
                bus.position = busStartPos + fwd * dist * k;
                float v = dist * 2.6f * Mathf.Pow(1f - u, 1.6f) / arriveTime;           // m/s
                float acc = (v - prevV) / Mathf.Max(1e-4f, Time.deltaTime); prevV = v;
                bodyPitch = Mathf.Lerp(bodyPitch, Mathf.Clamp(-acc * 0.9f, -2.2f, 2.2f), Time.deltaTime * 3f);   // nose dips (positive pitch) on braking
                bodyRoll = Mathf.Sin(t * 1.3f) * 0.25f * Mathf.Clamp01(v / 8f);
                if (busSrc != null) busSrc.pitch = Mathf.Lerp(0.55f, 1.25f, Mathf.Clamp01(v / 12f));
                yield return null;
            }
            bus.position = busStopPos;
            // it settles: a damped rock back
            float p0 = bodyPitch;
            for (float t = 0; t < 1.6f; t += Time.deltaTime) { bodyPitch = p0 * Mathf.Exp(-3f * t) * Mathf.Cos(t * 7f); bodyRoll *= 0.95f; if (busSrc != null) busSrc.pitch = Mathf.Lerp(busSrc.pitch, 0.5f, Time.deltaTime * 2f); yield return null; }
            bodyPitch = 0f;
            // kneels toward the kerb with a hiss
            if (bus != null) AudioSource.PlayClipAtPoint(busKneel != null ? busKneel : HissClip(), bus.position + bus.right * 1.3f, busKneel != null ? 0.8f : 0.55f);
            for (float t = 0; t < 1.3f; t += Time.deltaTime) { float k = Mathf.SmoothStep(0f, 1f, t / 1.3f); bodyDrop = 0.075f * k; bodyRoll = -1.6f * k; yield return null; }
            yield return new WaitForSeconds(0.4f);
            SetStage("kneel");
            yield return Doors(true);
            SetStage("doors_open");
            // the interior lights stutter on
            foreach (float k in new[] { 0.3f, 0f, 0.7f, 0.1f, 0.9f, 0.5f, 1f }) { SetInterior(k); yield return new WaitForSeconds(0.05f + Random.value * 0.08f); }
        }

        IEnumerator Doors(bool open)
        {
            var dc = open ? busDoorOpen : busDoorClose;
            Vector3 dpos = doorL != null && doorR != null ? (doorL.position + doorR.position) * 0.5f + Vector3.up * 1.2f : bus.position;
            if (dc != null) AudioSource.PlayClipAtPoint(dc, dpos, 0.9f);
            else { if (busDoor != null) AudioSource.PlayClipAtPoint(busDoor, bus.position, 0.9f); AudioSource.PlayClipAtPoint(HissClip(), bus.position + bus.right * 1.3f, 0.4f); }
            if (doorL == null || doorR == null) yield break;
            var foldL = doorL.Find("Fold"); var foldR = doorR.Find("Fold");
            if (foldL != null && foldR != null)
            {
                // folding glass leaves: each side folds inwards in a zigzag (outer leaf -a, inner leaf +2a); a small overshoot
                for (float t = 0; t < 1.25f; t += Time.deltaTime)
                {
                    float u = Mathf.Clamp01(t / 1.1f);
                    float e = open ? 1f - Mathf.Pow(1f - u, 3f) : u * u * (3f - 2f * u);
                    float k = open ? e + Mathf.Sin(u * Mathf.PI) * 0.04f : 1f - e;
                    float a = 82f * k;
                    doorL.localRotation = Quaternion.Euler(0, -a, 0); foldL.localRotation = Quaternion.Euler(0, 2f * a, 0);
                    doorR.localRotation = Quaternion.Euler(0, a, 0); foldR.localRotation = Quaternion.Euler(0, -2f * a, 0);
                    yield return null;
                }
                float af = open ? 82f : 0f;
                doorL.localRotation = Quaternion.Euler(0, -af, 0); foldL.localRotation = Quaternion.Euler(0, 2f * af, 0);
                doorR.localRotation = Quaternion.Euler(0, af, 0); foldR.localRotation = Quaternion.Euler(0, -2f * af, 0);
                yield break;
            }
            // plug doors: pop out a little, then slide apart (closing: slide in, then pull in)
            Vector3 l0 = doorL.localPosition, r0 = doorR.localPosition;
            Vector3 outV = new Vector3(0.07f, 0, 0), dl = new Vector3(0, 0, -0.6f), dr = new Vector3(0, 0, 0.6f);
            for (float t = 0; t < 1.3f; t += Time.deltaTime)
            {
                float u = t / 1.3f;
                float po = open ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f)) : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.7f) / 0.3f));
                float sl = open ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.25f) / 0.75f)) : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.75f));
                Vector3 baseL = open ? l0 : l0 - dl - outV, baseR = open ? r0 : r0 - dr - outV;
                doorL.localPosition = baseL + outV * po + dl * sl; doorR.localPosition = baseR + outV * po + dr * sl;
                yield return null;
            }
        }

        /// Walks the player (camera only) from a to b with a gentle step bob.
        IEnumerator WalkCam(NBPlayer p, Vector3 b, float yawTo, float speed, float pitchTo)
        {
            Vector3 a = p.transform.position; float yaw0 = p.Yaw, pitch0 = p.Pitch;
            float dur = Mathf.Max(0.5f, Vector3.Distance(a, b) / speed);
            float stepT = 0f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                p.Teleport(Vector3.Lerp(a, b, k), Mathf.LerpAngle(yaw0, yawTo, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / (dur * 0.7f)))), Mathf.Lerp(pitch0, pitchTo, k));
                float ph = t * speed * 2.6f;
                p.EyeOffset = -Mathf.Abs(Mathf.Sin(ph)) * 0.035f; p.Roll = Mathf.Sin(ph * 0.5f) * 0.6f;
                stepT -= Time.deltaTime; if (stepT <= 0f) { p.ScriptStep(); stepT = 1f / (speed * 1.3f); }
                yield return null;
            }
            p.EyeOffset = 0f; p.Roll = 0f;
        }

        IEnumerator Board(NBPlayer p)
        {
            p.InputLocked = true; p.MoveLocked = true; p.SetCollision(false);
            var audio = NBStreetAudio.Instance;
            // to the door, looking at the step
            yield return WalkCam(p, Ground(doorOut.position), doorOut.eulerAngles.y, 1.25f, 12f);
            SetStage("board_step");
            // the step up: eyes on the pole, a dip and a lift, a tilt, a little jolt as the hand catches the pole
            p.ForceLook(pole, 1.4f, 8f);
            Vector3 a = p.transform.position, b2 = doorIn.position;
            for (float t = 0; t < 0.9f; t += Time.deltaTime)
            {
                float k = t / 0.9f;
                float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.15f) / 0.6f));
                Vector3 pos = Vector3.Lerp(a, b2, Mathf.SmoothStep(0f, 1f, k)); pos.y = Mathf.Lerp(a.y, b2.y, lift);
                p.Teleport(pos);
                p.EyeOffset = -Mathf.Sin(k * Mathf.PI) * 0.12f + (k < 0.3f ? -k * 0.15f : 0f);
                p.Roll = Mathf.Sin(k * Mathf.PI) * 3.2f;
                if (k > 0.55f && k - Time.deltaTime / 0.9f <= 0.55f) { p.ScriptStep(); p.Shake(0.12f); }
                yield return null;
            }
            p.EyeOffset = 0f; p.Roll = 0f;
            yield return new WaitForSeconds(0.25f);
            // down the aisle, turn, sit
            yield return WalkCam(p, aisle.position, aisle.eulerAngles.y + 0f, 1.0f, 6f);
            Vector3 s0 = p.transform.position, s1 = seatPoint.position; float yaw0 = p.Yaw;
            for (float t = 0; t < 1.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 1.5f);
                float drop = k < 0.75f ? Mathf.SmoothStep(0f, 1f, k / 0.75f) * 0.47f : 0.47f - Mathf.Sin((k - 0.75f) / 0.25f * Mathf.PI) * 0.025f;
                p.Teleport(Vector3.Lerp(s0, s1, k), Mathf.LerpAngle(yaw0, seatPoint.eulerAngles.y, k), Mathf.Lerp(p.Pitch, 3f, k));
                p.EyeOffset = -drop; p.Roll = Mathf.Sin(k * Mathf.PI) * -2.5f;
                yield return null;
            }
            p.Roll = 0f; p.EyeOffset = -0.45f;
            Seated(p);
            // doors close, it rises from the kneel, the display changes, it pulls away
            yield return Speak(2, "Eshiklar yopilmoqda.", 1.8f);
            yield return Doors(false);
            for (float t = 0; t < 1f; t += Time.deltaTime) { float k = 1f - Mathf.SmoothStep(0f, 1f, t); bodyDrop = 0.075f * k; bodyRoll = -1.6f * k; p.Teleport(seatPoint.position); yield return null; }
            yield return Ride(p, bus.position, 0f, 0f, false);
        }

        void Seated(NBPlayer p)
        {
            SetStage("seated");
            if (reflection != null && p.cam != null) { reflection.source = p.cam; reflection.enabled = true; }
            if (partition != null && p.cam != null) { partition.source = p.cam; partition.enabled = true; }
            if (busInterior != null && cabinLoop == null)
            {
                cabinLoop = bus.gameObject.AddComponent<AudioSource>(); cabinLoop.clip = busInterior; cabinLoop.loop = true; cabinLoop.spatialBlend = 0f; cabinLoop.volume = 0.55f; cabinLoop.Play();
            }
            if (sitBreath != null) AudioSource.PlayClipAtPoint(sitBreath, p.transform.position, 0.5f);
            p.InputLocked = false;                 // look around, seated
        }

        /// After the escape: down the moving aisle to the seat (positions in the bus's own frame, it keeps driving).
        IEnumerator Seat(NBPlayer p, Vector3 start, float dist, float v)
        {
            var drive = StartCoroutine(Drive(start, dist, v));
            p.InputLocked = true; p.MoveLocked = true;
            Transform frame = busBody != null ? busBody : bus;
            Vector3 la = frame.InverseTransformPoint(p.transform.position);
            Vector3 lb = frame.InverseTransformPoint(aisle.position), lc = frame.InverseTransformPoint(seatPoint.position);
            float yaw0 = p.Yaw;
            for (float t = 0; t < 2.2f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 2.2f);
                p.Teleport(frame.TransformPoint(Vector3.Lerp(la, lb, k)), Mathf.LerpAngle(yaw0, aisle.eulerAngles.y, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.2f))), Mathf.Lerp(p.Pitch, 6f, k));
                float ph = t * 3.2f; p.EyeOffset = -Mathf.Abs(Mathf.Sin(ph)) * 0.03f; p.Roll = Mathf.Sin(ph * 0.5f) * 1.2f + bodyRoll;
                yield return null;
            }
            float yaw1 = p.Yaw;
            for (float t = 0; t < 1.3f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 1.3f);
                float drop = k < 0.75f ? Mathf.SmoothStep(0f, 1f, k / 0.75f) * 0.47f : 0.47f - Mathf.Sin((k - 0.75f) / 0.25f * Mathf.PI) * 0.025f;
                p.Teleport(frame.TransformPoint(Vector3.Lerp(lb, lc, k)), Mathf.LerpAngle(yaw1, seatPoint.eulerAngles.y, k), Mathf.Lerp(p.Pitch, 3f, k));
                p.EyeOffset = -drop; p.Roll = Mathf.Sin(k * Mathf.PI) * -2.5f;
                yield return null;
            }
            p.Roll = 0f; p.EyeOffset = -0.45f;
            StopCoroutine(drive);
            Seated(p);
            yield return Ride(p, start, driveDist, driveV, true);
        }

        float driveDist, driveV;
        IEnumerator Drive(Vector3 start, float dist, float v)
        {
            driveDist = dist; driveV = v;
            while (true)
            {
                driveV = Mathf.Min(8f, driveV + Time.deltaTime * 0.8f); driveDist += driveV * Time.deltaTime;
                bus.position = start + bus.forward * driveDist;
                bodyRoll = Mathf.Sin(Time.time * 0.9f) * 0.45f;
                yield return null;
            }
        }

        IEnumerator Ride(NBPlayer p, Vector3 start, float dist, float v, bool escaped)
        {
            var audio = NBStreetAudio.Instance;
            if (escaped) StartCoroutine(Speak(2, "Eshiklar yopilmoqda...", 1.8f));
            if (display != null && displayNext != null)
            {
                var mpb = new MaterialPropertyBlock(); display.GetPropertyBlock(mpb);
                mpb.SetTexture("_BaseMap", displayNext); mpb.SetTexture("_EmissionMap", displayNext); display.SetPropertyBlock(mpb);
            }
            if (audio != null) audio.Duck(0.1f, 2f);
            float prevV = v;
            bool spoke = false, reflected = false;
            if (streetSweep != null) StartCoroutine(Sweeps());
            float ride = 0f;
            while (true)
            {
                float dt = Time.deltaTime; ride += dt;
                v = Mathf.Min(8f, v + dt * (ride < 3f ? 1.4f : 0.8f)); dist += v * dt;
                bus.position = start + bus.forward * dist;
                float acc = (v - prevV) / Mathf.Max(1e-4f, dt); prevV = v;
                bodyPitch = Mathf.Lerp(bodyPitch, -acc * 0.7f, dt * 3f);              // nose lifts as it pulls away
                bodyRoll = Mathf.Sin(ride * 0.9f) * 0.45f + Mathf.PerlinNoise(ride * 0.7f, 2f) * 0.4f - 0.2f;
                if (busSrc != null) busSrc.pitch = Mathf.Lerp(0.55f, 1.25f, Mathf.Clamp01(v / 12f));
                p.Teleport(seatPoint.position);
                // inertia on the passenger: pushed back on the start, swaying with the road
                p.Roll = bodyRoll * 1.6f; p.EyeOffset = -0.45f - Mathf.Clamp(acc, 0f, 2f) * 0.012f + Mathf.Sin(ride * 7f) * 0.004f * v / 8f;
                if (ride > 5f && Stage != "ride" && !reflected) SetStage("ride");
                if (!spoke && ride > (escaped ? 3.8f : 2.5f)) { spoke = true; StartCoroutine(Speak(3, "Keyingi bekat: uy.", 2.2f)); }
                if (!reflected && ride > 9f)
                {
                    reflected = true;
                    // a sodium lamp sweeps past; for half a second the glass ahead shows one of them, right behind you
                    var r = game.robot;
                    var ag = r.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null) ag.enabled = false;
                    r.transform.SetParent(busBody != null ? busBody : bus, true);
                    r.Place(robotSeat.position, robotSeat.position + robotSeat.forward);
                    r.transform.rotation = robotSeat.rotation;
                    if (r.eyeLight != null) r.eyeLight.intensity = 0.08f;
                    Transform look = r.head != null ? r.head : r.transform;
                    var mirrorRef = partition != null ? partition : reflection;
                    Transform lt = null;
                    if (mirrorRef != null)
                    {
                        lt = new GameObject("ReflectionLook").transform; lt.SetParent(busBody != null ? busBody : bus, false);
                        Vector3 n = mirrorRef.transform.forward, pp = mirrorRef.transform.position, hpos = look.position;
                        lt.position = hpos - 2f * Vector3.Dot(hpos - pp, n) * n;
                    }
                    if (lt != null && !Visible(lt.position, p)) p.ForceLook(lt, 0.6f, 2.5f);      // eyes drift to the glass
                    sweepHold = true;
                    yield return SweepOnce(0.9f, 1.6f);            // the flare washes the cabin, the glass shows it
                    SetStage("reflection");
                    float hold = 0f;
                    while (hold < 0.5f) { hold += Time.deltaTime; dist += v * Time.deltaTime; bus.position = start + bus.forward * dist; p.Teleport(seatPoint.position); yield return null; }
                    NBStreetHooks.TrySting(0.45f);
                    for (float tt = 0; tt < 0.7f; tt += Time.deltaTime) { dist += v * Time.deltaTime; bus.position = start + bus.forward * dist; p.Teleport(seatPoint.position); yield return null; }
                    // you turn; the last strip over it dies as you do
                    p.InputLocked = true;
                    p.ForceLook(r.head != null ? r.head : r.transform, 1.0f, 7f);
                    for (float tt = 0; tt < 0.55f; tt += Time.deltaTime)
                    {
                        dist += v * Time.deltaTime; bus.position = start + bus.forward * dist; p.Teleport(seatPoint.position);
                        if (tt > 0.3f && interiorLevel > 0.05f) { interiorLevel = 0.03f; if (audio != null && audio.lampPop != null) AudioSource.PlayClipAtPoint(audio.lampPop, robotSeat.position + Vector3.up * 2.2f, 0.7f); }
                        yield return null;
                    }
                    if (reflection != null) reflection.enabled = false;
                    if (partition != null) partition.enabled = false;
                    interiorLevel = 0.0001f; ApplyInterior(); sweepHold = true; if (streetSweep != null) streetSweep.enabled = false;
                    SetStage("behind");
                    break;
                }
                yield return null;
            }
            p.Roll = 0f;
            StartCoroutine(KeepDriving(start, dist, v, p));
            yield return game.Attack(false);
        }

        IEnumerator KeepDriving(Vector3 start, float dist, float v, NBPlayer p)
        {
            while (game != null && game.State == NBStreetGame.Phase.Attack)
            {
                dist += v * Time.deltaTime; bus.position = start + bus.forward * dist;
                if (p != null) p.Teleport(seatPoint.position);
                yield return null;
            }
        }

        static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }

        static AudioClip chimeClip, hissClip;
        static AudioClip ChimeClip()
        {
            if (chimeClip != null) return chimeClip;
            int sr = 22050, n = (int)(sr * 1.1f); var d = new float[n];
            float[] f = { 880f, 1108.7f, 1318.5f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr; int k = Mathf.Min(2, (int)(t / 0.22f)); float lt = t - k * 0.22f;
                float env = Mathf.Exp(-lt * 5f) * Mathf.Clamp01(lt * 200f);
                d[i] = env * (Mathf.Sin(2 * Mathf.PI * f[k] * t) * 0.4f + Mathf.Sin(2 * Mathf.PI * f[k] * 2f * t) * 0.08f);
            }
            chimeClip = AudioClip.Create("bus_chime", n, 1, sr, false); chimeClip.SetData(d, 0);
            return chimeClip;
        }
        static AudioClip HissClip()
        {
            if (hissClip != null) return hissClip;
            int sr = 22050, n = (int)(sr * 1.2f); var d = new float[n]; var rnd = new System.Random(7); float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr; float env = Mathf.Clamp01(t * 20f) * Mathf.Exp(-t * 2.2f);
                float w = (float)(rnd.NextDouble() * 2 - 1); lp += (w - lp) * 0.55f;
                d[i] = (w - lp) * env * 0.5f;
            }
            hissClip = AudioClip.Create("bus_hiss", n, 1, sr, false); hissClip.SetData(d, 0);
            return hissClip;
        }

        void SetHeadlights(float k) { if (headLights != null) foreach (var l in headLights) if (l != null) l.enabled = k > 0.01f; }

        // ---- the cabin light: most strips are dead; the one over the seats flickers irregularly (no strobe) ----
        float interiorLevel;
        void SetInterior(float k) { interiorLevel = k; ApplyInterior(); }
        void ApplyInterior()
        {
            float t = Time.time;
            // slow dips, now and then a short dropout (a bad contact), never a fast blink
            float dip = 0.62f + 0.38f * Mathf.PerlinNoise(t * 0.7f, 4.2f);
            float drop = Mathf.PerlinNoise(t * 2.3f, 8.8f) > 0.8f ? 0.08f : 1f;
            float live = interiorLevel * dip * drop;
            if (interior != null)
                for (int i = 0; i < interior.Length; i++)
                {
                    var l = interior[i]; if (l == null) continue;
                    float k = i == 1 ? live : (i == 2 ? interiorLevel * 0.2f : 0f);   // rear dead, front a dim glow
                    l.enabled = k > 0.005f; l.intensity = 2.4f * k; l.range = 5f;
                }
            if (interiorLamps != null)
            {
                var mpb = new MaterialPropertyBlock();
                for (int i = 0; i < interiorLamps.Length; i++)
                {
                    var r = interiorLamps[i]; if (r == null) continue;
                    float k = i == 0 ? live * 0.7f : 0f;
                    r.GetPropertyBlock(mpb); mpb.SetColor(EmId, new Color(0.8f, 0.9f, 1f) * 1.8f * k); r.SetPropertyBlock(mpb);
                }
            }
        }

        // ---- street lamps sweeping past the windows while it drives ----
        bool sweepHold;
        IEnumerator Sweeps()
        {
            while (streetSweep != null)
            {
                if (!sweepHold) yield return SweepOnce(Random.Range(0.6f, 1f), Random.Range(1.1f, 1.6f));
                yield return new WaitForSeconds(Random.Range(1.2f, 3.5f));
            }
        }
        IEnumerator SweepOnce(float k, float dur)
        {
            if (streetSweep == null) yield break;
            streetSweep.enabled = true;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float u = t / dur;
                streetSweep.transform.localPosition = new Vector3(2.6f, 2.6f, Mathf.Lerp(7f, -7f, u));
                streetSweep.intensity = 14f * k * Mathf.Sin(u * Mathf.PI);
                yield return null;
            }
            streetSweep.enabled = false;
        }

        // ======================= epilogue =======================
        public IEnumerator Epilogue(NBStreetGame g)
        {
            game = g;
            if (cctvCam == null) yield break;
            if (g.player != null && g.player.cam != null) g.player.cam.enabled = false;
            if (cabinLoop != null) cabinLoop.Stop();
            if (bus != null)
            {
                bus.gameObject.SetActive(true); bus.position = busStopPos + bus.forward * 2f; SetInterior(0.8f); SetHeadlights(1f);
                if (busDepart != null) { var a = bus.gameObject.AddComponent<AudioSource>(); a.clip = busDepart; a.spatialBlend = 0.7f; a.minDistance = 6f; a.maxDistance = 120f; a.Play(); }
            }
            if (g.robot != null) g.robot.Hide();
            cctvCam.enabled = true; cctvOn = true; SetStage("cctv");
            // burned-in overlay: part of the camera image (it gets the grain and the lens too)
            TextMesh Overlay(string n, Vector3 lp, TextAnchor anchor, float size)
            {
                var go = new GameObject(n); go.transform.SetParent(cctvCam.transform, false); go.transform.localPosition = lp;
                var tm = go.AddComponent<TextMesh>(); tm.anchor = anchor; tm.fontSize = 64; tm.characterSize = size; tm.color = new Color(0.92f, 0.92f, 0.9f, 0.9f);
                if (font != null) { tm.font = font; go.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
                return tm;
            }
            float hh = 0.6f * Mathf.Tan(cctvCam.fieldOfView * 0.5f * Mathf.Deg2Rad), ww = hh * cctvCam.aspect;
            var ovCam = Overlay("CctvCam", new Vector3(-ww * 0.86f, hh * 0.84f, 0.6f), TextAnchor.UpperLeft, 0.0042f);
            var ovTime = Overlay("CctvTime", new Vector3(-ww * 0.86f, hh * 0.7f, 0.6f), TextAnchor.UpperLeft, 0.0042f);
            var ovQ = Overlay("CctvQ", new Vector3(0, hh * 0.05f, 0.6f), TextAnchor.MiddleCenter, 0.0075f);
            ovCam.text = "KAM-07   \u25CF YOZUV"; ovQ.text = "";
            if (cctvVolume != null) cctvVolume.weight = 1f;
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { g.Fade = 1f - t / 1.2f; yield return null; }
            g.Fade = 0f;
            int n = windowRobots != null ? windowRobots.Length : 0;
            float tt = 0f; int lit = 0;
            string q = "MENI O'CHIRASANMI?";
            while (tt < epilogueTime)
            {
                tt += Time.deltaTime;
                if (bus != null) bus.position += bus.forward * 7f * Time.deltaTime;
                // one by one, then all at once
                float k = tt / (epilogueTime * 0.75f);
                int want = k < 0.6f ? Mathf.FloorToInt(k / 0.6f * n * 0.25f) : n;
                while (lit < Mathf.Min(want, n)) { if (windowRobots[lit] != null) windowRobots[lit].SetActive(true); lit++; }
                int chars = Mathf.Clamp(Mathf.FloorToInt((tt - epilogueTime * 0.55f) * 9f), 0, q.Length);
                cctvText = q.Substring(0, chars);
                ovTime.text = "14.03.2040   03:14:" + Mathf.FloorToInt(3 + tt).ToString("00");
                ovCam.color = new Color(0.92f, 0.92f, 0.9f, Mathf.Repeat(tt, 1f) < 0.6f ? 0.9f : 0.55f);
                ovQ.text = chars > 0 ? cctvText + (Mathf.Repeat(tt, 0.8f) < 0.4f ? "_" : " ") : "";
                yield return null;
            }
            for (float t = 0; t < 1f; t += Time.deltaTime) { g.Fade = t; yield return null; }
            g.Fade = 1f; cctvOn = false; cctvText = "";
            Destroy(ovCam.gameObject); Destroy(ovTime.gameObject); Destroy(ovQ.gameObject);
            title = "RECURSIVE IMPROVEMENT";
            for (float t = 0; t < 1.5f; t += Time.deltaTime) { titleA = t / 1.5f; yield return null; }
            yield return new WaitForSeconds(2.5f);
            for (float t = 0; t < 1f; t += Time.deltaTime) { titleA = 1f - t; yield return null; }
            titleA = 0f;
        }

        static AudioClip ringClip;
        static AudioClip RingClip()
        {
            if (ringClip != null) return ringClip;
            int sr = 22050, n = sr * 2; var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr; bool on = (t < 0.45f) || (t > 0.65f && t < 1.1f); if (!on) continue;
                float env = Mathf.Exp(-(Mathf.Repeat(t, 0.04f) / 0.04f) * 4f);
                d[i] = env * (Mathf.Sin(2 * Mathf.PI * 1180f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 1630f * t) * 0.3f) * 0.6f;
            }
            ringClip = AudioClip.Create("payphone_ring_end", n, 1, sr, false); ringClip.SetData(d, 0);
            return ringClip;
        }

        void OnGUI()
        {
            float w = Screen.width, h = Screen.height, k = h / 1080f;
            GUI.depth = -95;
            var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(28 * k), wordWrap = true };
            if (font != null) st.font = font;
            if (titleA > 0.01f)
            {
                var ts = new GUIStyle(st) { fontSize = Mathf.RoundToInt(56 * k) };
                GUI.color = new Color(0.85f, 0.83f, 0.78f, titleA);
                GUI.Label(new Rect(0, h * 0.44f, w, 80 * k), title, ts);
            }
            if (subA > 0.01f && !string.IsNullOrEmpty(sub))
            {
                GUI.color = new Color(0.9f, 0.88f, 0.82f, subA);
                GUI.Label(new Rect(w * 0.15f, h * 0.80f, w * 0.7f, 80 * k), sub, st);
            }
            if (!string.IsNullOrEmpty(runHint))
            {
                var rs = new GUIStyle(st) { fontSize = Mathf.RoundToInt(34 * k), fontStyle = FontStyle.Bold };
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 7f);
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.Label(new Rect(w * 0.2f + 2, h * 0.70f + 2, w * 0.6f, 50 * k), runHint, rs);
                GUI.color = new Color(0.95f, 0.9f, 0.82f, pulse); GUI.Label(new Rect(w * 0.2f, h * 0.70f, w * 0.6f, 50 * k), runHint, rs);
            }
            if (!string.IsNullOrEmpty(prompt))
            {
                st.fontSize = Mathf.RoundToInt(24 * k);
                GUI.color = new Color(0.85f, 0.83f, 0.78f, 0.8f);
                GUI.Label(new Rect(w * 0.3f, h * 0.62f, w * 0.4f, 40 * k), prompt, st);
            }
            GUI.color = Color.white;
        }
    }
}
