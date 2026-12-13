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
        public NBStreetEyes blink;
        public NBStreetRobot robot;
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

        public Phase State { get; private set; } = Phase.Intro;

        Camera cam;
        Font font;
        Texture2D white;
        string objective = "", hint = "", endText = "";
        float objectiveA, hintA, fade = 1f, endA;
        float seenFor, unseenFor, moveCooldown, stalkStartZ, glimpseT;
        bool glimpseSeen, paused, headSnapped, musicOn;
        int lastSpot = -1;
        AudioSource stepSrc;

        static string T_Objective => "Bekatga bor";
        static string T_Wait => "Avtobusni kut";
        static string T_Hint => NBHunt.BlinkMode ? "Ko'z yumsang — u yuradi" : "Ko'zingni uzsang — u yuradi";
        static string T_End => "Davomi bor...";
        static string T_Pause => "PAUZA";
        static string T_Resume => "[Esc] davom etish";
        static string T_Menu => "[M] bosh menyu";

        void Awake()
        {
            if (player == null) player = FindFirstObjectByType<NBPlayer>();
            if (blink == null && player != null) blink = player.GetComponent<NBStreetEyes>();
            cam = player != null ? player.cam : Camera.main;
            // the baked occlusion data is older than the facades: it culled whole panel walls and left only seams/pipes (the "wireframe" houses)
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.useOcclusionCulling = false;
            // a touch more readable fill (grading notes: blacks lifted to 6-9, never murky)
            foreach (var v in FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None))
                if (v.isGlobal && v.profile != null && v.profile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var ca)) { ca.postExposure.overrideState = true; ca.postExposure.value += 0.3f; break; }
            NBStreetFinale.KillMark = killMark;
            NBStreetFinale.Player = player;
            NBStreetFinale.Attacked = false;
            var s = new GameObject("RobotStepSource"); s.transform.SetParent(transform, false);
            stepSrc = s.AddComponent<AudioSource>(); stepSrc.spatialBlend = 1f; stepSrc.minDistance = 2f; stepSrc.maxDistance = 60f; stepSrc.dopplerLevel = 0f;
        }

        void Start()
        {
            font = Resources.Load<Font>("NBMono");
            white = Texture2D.whiteTexture;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            if (robot != null) { robot.Place(hiddenSpot != null ? hiddenSpot.position : new Vector3(0, -50, 0), Vector3.zero); robot.Hide(); }
            if (blink != null) blink.OnShut += OnBlinkShut;
            StartCoroutine(Intro());
            StartCoroutine(ShadowPicker());
        }

        IEnumerator Intro()
        {
            State = Phase.Intro;
            if (player != null) player.InputLocked = true;
            if (blink != null) blink.Suppress = true;
            yield return new WaitForSeconds(0.6f);
            for (float t = 0; t < 2.5f; t += Time.deltaTime) { fade = 1f - t / 2.5f; yield return null; }
            fade = 0f;
            if (player != null) player.InputLocked = false;
            if (blink != null) blink.Suppress = false;
            State = Phase.Walk;
            objective = T_Objective;
            hint = T_Hint;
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

            bool seen = robot != null && !robot.Hidden && !(blink != null && blink.IsShut) && robot.SeenBy(cam);
            if (seen) { seenFor += dt; unseenFor = 0f; } else { unseenFor += dt; if (unseenFor > 0.4f) seenFor = 0f; }

            switch (State)
            {
                case Phase.Walk:
                    if (PZ > 4f && !musicOn && NBStreetAudio.Instance != null) { musicOn = true; NBStreetAudio.Instance.StartMusic(); }
                    if (PZ > glimpseZ) StartGlimpse();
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
                    if (!seen && unseenFor > 2.5f && moveCooldown <= 0f) StalkMove(false);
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
            if (State == Phase.Stalk && moveCooldown <= 0f) StalkMove(true);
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
            moveCooldown = duringBlink ? 3f : 4.5f;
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
            robot.Hide();
            objective = T_Wait;
            yield return new WaitForSeconds(waitAtStop * 0.5f);
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Duck(0.2f, 2.5f);
            yield return new WaitForSeconds(waitAtStop * 0.5f);
            objective = "";
            if (blink != null) blink.Suppress = true;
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

        IEnumerator Attack()
        {
            State = Phase.Attack;
            Vector3 fwd = Flat(cam.transform.forward);
            // it is right behind you
            Vector3 p = player.transform.position - fwd * 1.5f;
            if (killMark != null) { killMark.position = Ground(p); killMark.rotation = Quaternion.LookRotation(fwd, Vector3.up); }
            robot.Place(Ground(p), player.transform.position);
            if (NBStreetFinale.RaiseAttack(robot.transform)) { State = Phase.End; yield break; }

            // fallback attack: yank the camera round, lunge, hard cut
            player.InputLocked = true;
            var look = robot.head != null ? robot.head : robot.transform;
            player.ForceLook(look, 3f, 22f);
            player.Shake(0.4f);
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Play2D(NBStreetAudio.Instance.servo, 0.9f);
            yield return new WaitForSeconds(0.35f);
            robot.Lunge();
            player.Punch(1f);
            player.Shake(1.2f);
            if (NBStreetAudio.Instance != null) { NBStreetAudio.Instance.Sting(1f); NBStreetAudio.Instance.Play2D(NBStreetAudio.Instance.attack, 1f); }
            yield return new WaitForSeconds(0.55f);
            fade = 1f;                              // hard cut
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.StopAll();
            AudioListener.volume *= 1f;
            State = Phase.End;
            yield return new WaitForSeconds(2.2f);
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
            if (fade > 0.001f) { GUI.color = new Color(0, 0, 0, fade); GUI.DrawTexture(new Rect(0, 0, w, h), white); }
            if (endA > 0.001f)
            {
                GUI.color = new Color(0.8f, 0.78f, 0.74f, endA);
                GUI.Label(new Rect(0, h * 0.45f, w, 60 * k), endText, Style(Mathf.RoundToInt(38 * k), TextAnchor.MiddleCenter));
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

        void OnDestroy() { if (blink != null) blink.OnShut -= OnBlinkShut; Time.timeScale = 1f; AudioListener.pause = false; }
    }
}
