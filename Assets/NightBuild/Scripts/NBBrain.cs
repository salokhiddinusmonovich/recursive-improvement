using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace NightBuild
{
    /// UNIT-7's stalker brain: a utility AI over senses (hearing along the navmesh, sight shaped by the
    /// flashlight / darkness / crouching) with states patrol, investigate, search, stalk, chase, ambush,
    /// flank and peek (open a locker). On top of it, a memory of this run that makes it feel like it
    /// learns: where you hide, which way you go, how often you blink; and a director that paces tension.
    /// The freeze-when-seen and blink rules stay in NBHunter, which only moves when the brain says so.
    public class NBBrain : MonoBehaviour
    {
        public static NBBrain Instance { get; private set; }
        public enum S { Patrol, Investigate, Search, Stalk, Chase, Ambush, Flank, Peek, Retreat }
        public S State { get; private set; } = S.Patrol;
        public Vector3 Target { get; private set; }
        public float Speed { get; private set; }
        public bool Hold { get; private set; }          // stand still (waiting in ambush, listening, peeking)
        public float Boldness { get; private set; } = 1f;
        public float Tension { get; private set; }
        public float ReactionDelay => Mathf.Lerp(0.3f, 0.08f, Mathf.InverseLerp(1f, 2f, Boldness));
        public string LastAdapt { get; private set; }

        NBPlayer player; NBRobot robot; NBInstGame game;
        float stateT, thinkT, relaxUntil, lastSeenT = -99f, lastHeardT = -99f, nearMissT = -99f;
        Vector3 lastSeenPos, lastHeardPos, lastSeenVel;
        readonly List<Vector3> searchPts = new List<Vector3>(); int searchI;
        Transform peekLocker; float peekT;
        Vector3 prevPlayer; float sampleT;

        // ---------------- memory (this run) ----------------
        public static readonly Dictionary<string, int> HideCount = new Dictionary<string, int>();
        public static readonly Dictionary<Vector2Int, float> Heat = new Dictionary<Vector2Int, float>();   // where you spend time (6 m cells)
        public static readonly List<float> Blinks = new List<float>();
        public static int Deaths, LockerChecks, LockerFinds, Adaptations;
        static readonly Dictionary<S, float> stateTime = new Dictionary<S, float>();
        public static float BlinkRatePerMin { get { float now = Time.time; int n = 0; foreach (var b in Blinks) if (now - b < 60f) n++; return n; } }

        static Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / 6f), Mathf.FloorToInt(p.z / 6f)) + (p.y < -2f ? new Vector2Int(1000, 0) : Vector2Int.zero);

        public void Init(NBPlayer p, NBRobot r) { Instance = this; player = p; robot = r; game = NBInstGame.Instance; prevPlayer = p.transform.position; Enter(S.Patrol); }

        // ---------------- hearing ----------------
        /// Something made a sound at pos (loudness ~ metres it carries in the open). It travels along the navmesh:
        /// around corners it is quieter, through walls not at all.
        public static void Hear(Vector3 pos, float loudness, string what)
        {
            var b = Instance; if (b == null || b.robot == null) return;
            float straight = Vector3.Distance(pos, b.robot.transform.position);
            if (straight > loudness * 1.2f) return;
            float pathLen = PathLength(b.robot.transform.position, pos);
            if (pathLen > loudness) return;
            b.lastHeardPos = pos; b.lastHeardT = Time.time;
            if (b.State == S.Patrol || b.State == S.Search || b.State == S.Ambush || b.State == S.Stalk && pathLen < 10f)
                b.Enter(S.Investigate);
            Debug.Log($"NBBRAIN heard {what} loud={loudness:0} path={pathLen:0.0}");
        }

        static float PathLength(Vector3 a, Vector3 b)
        {
            var np = new NavMeshPath();
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, np) || np.corners.Length < 2) return Vector3.Distance(a, b) * 2f;
            float L = 0; for (int i = 1; i < np.corners.Length; i++) L += Vector3.Distance(np.corners[i - 1], np.corners[i]);
            return L;
        }

        // ---------------- sight ----------------
        bool CanSee(Vector3 eye, Vector3 you, out float range)
        {
            range = 14f;
            var fl = NBFlashlight.Instance;
            bool beam = fl != null && fl.On;
            if (beam) range = 30f;                       // the torch gives you away from far off
            if (player.Crouching) range *= 0.6f;
            if (game != null && game.Hidden) return false;
            Vector3 to = you + Vector3.up * 1.2f - eye;
            float d = to.magnitude; if (d > range) return false;
            Vector3 fwd = robot.transform.forward; fwd.y = 0;
            float ang = Vector3.Angle(fwd, new Vector3(to.x, 0, to.z));
            // outside its view cone it only notices you if your beam is in its face
            bool facing = beam && Vector3.Dot(player.cam.transform.forward, -to.normalized) > 0.85f;
            if (ang > 60f && !facing && d > 3f) return false;
            if (Physics.Linecast(eye, you + Vector3.up * 1.2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
            // dark and still: it can lose you at range
            if (!beam && d > 7f && player.Noise < 0.15f && !player.Sprinting) return false;
            return true;
        }

        // ---------------- the think loop ----------------
        public void Sense(float dt, Vector3 me, Vector3 you, float d, bool seenByPlayer)
        {
            if (game == null) game = NBInstGame.Instance;
            // memory: where you are, how you move
            sampleT += dt;
            if (sampleT > 1f)
            {
                var c = Cell(you); Heat.TryGetValue(c, out var h); Heat[c] = h + sampleT;
                lastSeenVel = (you - prevPlayer) / sampleT; prevPlayer = you; sampleT = 0f;
            }
            if (game != null && game.Hidden && game.HidingIn != null && lastHide != game.HidingIn.name)
            {
                lastHide = game.HidingIn.name;
                HideCount.TryGetValue(lastHide, out var n); HideCount[lastHide] = n + 1;
                Hear(game.HidingIn.position, 9f, "locker door");
            }
            if (game == null || !game.Hidden) lastHide = null;
            // your own noise: footsteps scaled by speed/surface (NBPlayer.Noise), heavy breathing when spent
            float loud = player.Noise * 18f + (player.Stamina < 0.25f ? 4f : 0f);
            if (loud > 3f) { noiseT -= dt; if (noiseT <= 0f) { noiseT = 0.5f; Hear(you, loud, player.Sprinting ? "running" : "steps"); } }

            Vector3 eye = robot.HeadPos;
            if (CanSee(eye, you, out _)) { lastSeenPos = you; lastSeenT = Time.time; }
            // boldness: each fuse in the breaker, each kill, and time make it hungrier
            int fuses = game != null ? game.Inserted + game.Fuses : 0;
            Boldness = Mathf.Max(0.75f, 1f + 0.08f * fuses - 0.1f * Mathf.Min(Deaths, 3) + Mathf.Min(0.1f, Time.timeSinceLevelLoad / 2400f));   // after a death it gets WEAKER, not stronger
            // tension: close + seen raises it; the director lets it fall after a near miss
            float want = Mathf.Clamp01(1f - d / 20f) + (seenByPlayer ? 0.2f : 0f);
            Tension = Mathf.MoveTowards(Tension, want, dt * 0.25f);
            if (d < 2.2f && seenByPlayer && Time.time - nearMissT > 30f) { nearMissT = Time.time; }
            if (stateTime.ContainsKey(State)) stateTime[State] += dt; else stateTime[State] = dt;
        }
        string lastHide; float noiseT;

        public void OnPlayerDied() { Deaths++; relaxUntil = Time.time + 25f; Enter(S.Retreat); }
        public void OnBlink() { Blinks.Add(Time.time); if (Blinks.Count > 200) Blinks.RemoveAt(0); }

        public void Think(float dt, Vector3 me, Vector3 you, float d)
        {
            stateT += dt; thinkT -= dt;
            bool seeYou = Time.time - lastSeenT < 0.3f;
            bool hidden = game != null && game.Hidden;

            // the director: after a near miss or a death it backs off for a while, then comes back
            if (Time.time < relaxUntil && State != S.Retreat && State != S.Peek) Enter(S.Retreat);
            if (State == S.Retreat && Time.time >= relaxUntil) Enter(S.Patrol);
            if (Time.time - nearMissT < 0.1f && Tension > 0.85f && Random.value < 0.5f) relaxUntil = Time.time + 12f;

            if (State != S.Retreat && State != S.Peek)
            {
                if (seeYou && !hidden)
                {
                    // blinker: if you blink a lot it walks right up and waits in front of you
                    if (BlinkRatePerMin > 22f && d < 9f && NBHunt.BlinkMode) { if (State != S.Stalk) { Enter(S.Stalk); Adapt("h_ai_blink"); } }
                    else if (d > 11f && Boldness < 1.3f && State != S.Chase) Enter(S.Stalk);
                    else Enter(S.Chase);
                }
                else if (State == S.Chase && Time.time - lastSeenT > 1.5f)
                {
                    // lost you: cut you off if you were running down a corridor, else search
                    if (lastSeenVel.magnitude > 2.5f && Boldness > 1.15f && Random.value < 0.6f) Enter(S.Flank);
                    else Enter(S.Search);
                }
            }

            Hold = false;
            switch (State)
            {
                case S.Patrol:
                    Speed = 1.4f * Boldness;
                    if (thinkT <= 0f || Flat(me, Target) < 1f)
                    {
                        thinkT = Random.Range(6f, 12f);
                        // it walks where you like to be, and sometimes goes to wait by the thing you need next
                        if (game != null && Random.value < 0.25f * Boldness && NextObjective(out var obj)) { Target = obj; Enter(S.Ambush); break; }
                        Target = PatrolPoint(you);
                    }
                    break;
                case S.Investigate:
                    Speed = 2.4f * Boldness; Target = lastHeardPos;
                    if (Flat(me, Target) < 1.2f) { Hold = true; if (stateT > 3.5f) Enter(S.Search); }
                    else if (stateT > 20f) Enter(S.Patrol);
                    break;
                case S.Search:
                    Speed = 1.9f * Boldness;
                    if (searchPts.Count == 0) BuildSearch(Time.time - lastSeenT < 15f ? lastSeenPos : lastHeardPos);
                    if (searchI >= searchPts.Count) { Enter(S.Patrol); break; }
                    Target = searchPts[searchI];
                    if (Flat(me, Target) < 1.0f)
                    {
                        var lk = LockerAt(Target);
                        if (lk != null) { peekLocker = lk; Enter(S.Peek); break; }
                        searchI++;
                    }
                    if (stateT > 45f) Enter(S.Patrol);
                    break;
                case S.Stalk:
                    // keep its distance, just out of reach, and creep closer while you don't look
                    Speed = 1.6f * Boldness; Target = you;
                    float keep = BlinkRatePerMin > 22f && NBHunt.BlinkMode ? 1.8f : Mathf.Lerp(8f, 4f, Boldness - 1f);
                    if (d < keep) Hold = true;
                    if (stateT > 14f || Boldness > 1.4f && stateT > 6f) Enter(S.Chase);
                    break;
                case S.Chase:
                    Target = Time.time - lastSeenT < 2f ? you : lastSeenPos;
                    Speed = (d > 5f ? 3.6f : 2.7f) * Boldness;
                    break;
                case S.Flank:
                    // a point ahead of where you were running, reached by its own path (often the parallel corridor)
                    if (stateT < 0.05f)
                    {
                        Vector3 ahead = lastSeenPos + lastSeenVel.normalized * 12f;
                        if (NavMesh.SamplePosition(ahead, out var nh, 4f, NavMesh.AllAreas)) Target = nh.position; else Target = lastSeenPos;
                        Adapt("h_ai_route");
                    }
                    Speed = 3.2f * Boldness;
                    if (Flat(me, Target) < 1.2f || stateT > 15f) Enter(S.Search);
                    break;
                case S.Ambush:
                    Speed = 2.2f * Boldness;
                    if (Flat(me, Target) < 1.5f) { Hold = true; if (stateT > 25f) Enter(S.Patrol); }
                    break;
                case S.Retreat:
                    Speed = 1.8f;
                    if (stateT < 0.05f && game != null) Target = game.FarPoint(you, 20f);
                    break;
                case S.Peek:
                    Hold = true; Target = peekLocker != null ? peekLocker.position : me;
                    peekT += dt;
                    break;
            }
            ShowDebug(me, you, d);
        }

        /// NBHunter calls this during a peek: has it decided? (+1 found you, -1 nobody / you held your breath, 0 still looking)
        public int PeekResult()
        {
            if (State != S.Peek) return 0;
            if (peekT < 1.6f) return 0;
            bool inside = game != null && game.Hidden && game.HidingIn == peekLocker;
            LockerChecks++;
            int r;
            if (inside && !game.HoldingBreath) { LockerFinds++; r = 1; }
            else r = -1;
            Debug.Log($"NBBRAIN peek {peekLocker?.name} inside={inside} breath={(game != null && game.HoldingBreath)} -> {(r > 0 ? "FOUND" : "leaves")}");
            if (peekLocker != null) peekedAt[peekLocker] = Time.time;   // don't open the same locker again for a while (it looped on one)
            searchI++; peekLocker = null; Enter(S.Search);
            return r;
        }
        public Transform PeekLocker => peekLocker;

        void Enter(S s)
        {
            if (State == s && stateT > 0f) return;
            if (State != s) Debug.Log($"NBBRAIN {State} -> {s} bold={Boldness:0.00} tension={Tension:0.00}");
            State = s; stateT = 0f; thinkT = 0f; peekT = 0f;
            if (s == S.Search) { searchPts.Clear(); searchI = 0; }
        }

        /// The search: your favourite lockers near where it lost you first (that's the learning), then a widening spiral.
        void BuildSearch(Vector3 around)
        {
            searchPts.Clear(); searchI = 0;
            if (game != null)
            {
                var lockers = new List<Transform>(game.Lockers);
                lockers.RemoveAll(l => RecentlyPeeked(l) || Vector3.Distance(l.position, around) > 18f && !(HideCount.TryGetValue(l.name, out var c0) && c0 >= 2));
                lockers.Sort((a, b) =>
                {
                    HideCount.TryGetValue(a.name, out var ca); HideCount.TryGetValue(b.name, out var cb);
                    float sa = ca * 10f - Vector3.Distance(a.position, around), sb = cb * 10f - Vector3.Distance(b.position, around);
                    return sb.CompareTo(sa);
                });
                for (int i = 0; i < Mathf.Min(3, lockers.Count); i++)
                {
                    var f = lockers[i].Find("Front"); searchPts.Add(f != null ? f.position : lockers[i].position);
                    if (i == 0 && HideCount.TryGetValue(lockers[i].name, out var c) && c >= 2) Adapt("h_ai_hide");
                }
            }
            for (int i = 0; i < 6; i++)
            {
                float a = i * 2.4f, r = 2.5f + i * 1.6f;
                Vector3 p = around + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                if (NavMesh.SamplePosition(p, out var nh, 2f, NavMesh.AllAreas)) searchPts.Add(nh.position);
            }
        }

        readonly Dictionary<Transform, float> peekedAt = new Dictionary<Transform, float>();
        bool RecentlyPeeked(Transform l) => peekedAt.TryGetValue(l, out var t) && Time.time - t < 45f;
        Transform LockerAt(Vector3 p)
        {
            if (game == null) return null;
            foreach (var l in game.Lockers) { if (RecentlyPeeked(l)) continue; var f = l.Find("Front"); if (f != null && Flat(f.position, p) < 0.3f) return l; }
            return null;
        }

        bool NextObjective(out Vector3 at)
        {
            at = Vector3.zero;
            if (game == null) return false;
            Transform t = game.NextObjective();
            if (!game.HasKeys && game.KeyRing != null && Random.value < 0.45f) t = game.KeyRing;   // it guards the keys
            if (t == null) return false;
            Vector3 p = t.position + Random.insideUnitSphere * 3f; p.y = t.position.y;
            if (!NavMesh.SamplePosition(p, out var nh, 3f, NavMesh.AllAreas)) return false;
            at = nh.position; return true;
        }

        /// A patrol point, weighted toward the places you spend time in (it learns your routes).
        Vector3 PatrolPoint(Vector3 you)
        {
            if (game == null) return you;
            Vector3 best = game.RandomPatrol(); float bs = -1f;
            for (int i = 0; i < 6; i++)
            {
                var p = game.RandomPatrol();
                Heat.TryGetValue(Cell(p), out var h);
                float s = h + Random.Range(0f, 10f);
                if (s > bs) { bs = s; best = p; }
            }
            if (bs > 40f && Random.value < 0.3f) Adapt("h_ai_route");
            return best;
        }

        float adaptT = -99f;
        void Adapt(string key)
        {
            if (Time.time - adaptT < 40f) return;
            adaptT = Time.time; Adaptations++;
            LastAdapt = NBLoc.T(key);
            Debug.Log("NBBRAIN adapt " + key);
            if (game != null) game.Terminal(LastAdapt);
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }

        public static string Stats()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"deaths={Deaths} lockerChecks={LockerChecks} finds={LockerFinds} adapts={Adaptations} blinks/min={BlinkRatePerMin:0}");
            foreach (var kv in stateTime) sb.Append($" {kv.Key}={kv.Value:0}s");
            foreach (var kv in HideCount) sb.Append($" hide[{kv.Key}]={kv.Value}");
            return sb.ToString();
        }

        // ---------------- debug overlay (F3) ----------------
        public static bool DebugOn;
        string dbg;
        void ShowDebug(Vector3 me, Vector3 you, float d)
        {
            if (!DebugOn) return;
            dbg = $"UNIT-7  {State}  t={stateT:0.0}\nbold {Boldness:0.00}  tension {Tension:0.00}  d={d:0.0}\ntarget {Target}  speed {Speed:0.0}\nlast seen {Time.time - lastSeenT:0}s  heard {Time.time - lastHeardT:0}s\n{Stats()}";
        }

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f3Key.wasPressedThisFrame) DebugOn = !DebugOn;
#else
            if (Input.GetKeyDown(KeyCode.F3)) DebugOn = !DebugOn;
#endif
        }

        void OnGUI()
        {
            if (!DebugOn || string.IsNullOrEmpty(dbg)) return;
            GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(new Rect(8, 120, 560, 110), Texture2D.whiteTexture);
            GUI.color = new Color(0.5f, 1f, 0.6f); GUI.Label(new Rect(14, 124, 550, 104), dbg);
            GUI.color = Color.white;
        }
    }
}
