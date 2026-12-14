using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Records a scripted teaser, only when started with: -nbTeaser <folder>
    /// Frames (30 fps, 1280x720 jpg, no HUD) and the game audio (AudioRenderer, offline) go to the folder, then it quits.
    public class NBTeaser : MonoBehaviour
    {
        string dir; int frame; string lastSub; bool rec; bool v2, eng, clip;
        readonly List<float> audio = new List<float>(1 << 22);
        RenderTexture rt; Texture2D tex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            foreach (var x in a) if (x.StartsWith("-nb")) { Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; } // keep recording at full speed when the window isn't focused
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbTeaser")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    go.AddComponent<NBTeaser>().dir = a[i + 1];
                }
                else if (a[i] == "-nbEngShots")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.eng = true;
                }
                else if (a[i] == "-nbClip")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.clip = true;
                }
                else if (a[i] == "-nbLook")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.look = true;
                }
                else if (a[i] == "-nbPlay")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.play = true;
                }
                else if (a[i] == "-nbStory" || a[i] == "-nbStoryLate")
                {
                    NBStorySimple.Auto = true; NBStorySimple.AutoLate = a[i] == "-nbStoryLate";
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.story = true;
                }
                else if (a[i] == "-nbHunt")
                {
                    NBHunt.Auto = true;
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.huntRun = true;
                }
                else if (a[i] == "-nbSmoke")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.smoke = true;
                }
                else if (a[i] == "-nbCamTest")
                {
                    // real webcam, no window: 25 s of tracking, the tracker logs faces and latency, then quit
                    NightBuild.NBBlink.SetEnabled(true);
                    var go = new GameObject("NBCamTest"); DontDestroyOnLoad(go);
                    go.AddComponent<NBQuitAfter>().seconds = 25f;
                }
                else if (a[i] == "-nbGoStreet")
                {
                    if (NBFinale.StreetAvailable) NBFinale.Begin();   // straight out of the gate, onto the night street (preview launch)
                }
                else if (a[i] == "-nbStreet")
                {
                    NBHunt.Auto = true;
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.streetRun = true;
                }
                else if (a[i] == "-nbTeaser2")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBTeaser>(); t.dir = a[i + 1]; t.v2 = true;
                }
        }

        NBNightManager night; NBPlayer P; NBRobot robot;

        IEnumerator Start()
        {
            if (v2) { yield return Shots(); yield break; }
            if (clip) { yield return Clip(); yield break; }
            if (look) { yield return LookAround(); yield break; }
            if (play) { yield return PlayRun(); yield break; }
            if (story) { yield return StoryRun(); yield break; }
            if (huntRun) { yield return HuntRun(); yield break; }
            if (smoke)
            {
                int n = UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings;
                for (int si = 0; si < n; si++)
                {
                    var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(si);
                    while (op != null && !op.isDone) yield return null;
                    for (int fr = 0; fr < 90; fr++) yield return null;
                    Debug.Log($"NBSMOKE scene {si} '{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}' ok roots={UnityEngine.SceneManagement.SceneManager.GetActiveScene().rootCount}");
                }
                Debug.Log("NBSMOKE done"); Application.Quit(); yield break;
            }
            if (streetRun) { Directory.CreateDirectory(dir); Time.captureFramerate = 30; yield return null; NBFinale.Begin(); yield return StreetTest(dir); yield break; }
            if (eng) { yield return EngShots(); yield break; }
            Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            NBThoughts.Muted = true;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float w = 0f;
            while (night.InCutscene && w < 60f) { w += Time.deltaTime; yield return null; }
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);
            robot.Scripted = true;
            robot.SnapTo(0);
            yield return new WaitForSeconds(0.5f);

            Vector3 rp = robot.transform.position; rp.y = 0f;
            Vector3 f = robot.transform.forward; f.y = 0f; f.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, f);

            StartCoroutine(Record());
            Debug.Log("NBTEASER: rolling");

            // 1. slow push-in on the seated robot, lamp stutters
            Vector3 a0 = NBRoom.Clamp(rp + f * 3.3f + side * 0.9f), a1 = NBRoom.Clamp(rp + f * 2.3f + side * 0.35f);
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                Aim(Vector3.Lerp(a0, a1, Mathf.SmoothStep(0, 1, t / 6f)));
                if (t > 3.4f && t - Time.deltaTime <= 3.4f) night.ForceBlackout(0.35f);
                yield return null;
            }

            // 2. the awakening cutscene
            Vector3 b = NBRoom.Clamp(rp + f * 2.1f);
            P.Teleport(b, Yaw(b, rp), 10f);
            var cine = FindFirstObjectByType<NBCinematics>();
            if (cine != null) yield return cine.Awakening();
            robot.Scripted = true;

            // 3. close on the face: head snap
            robot.SnapTo(0);
            robot.Scripted = true;
            yield return robot.AnimatePose(NBPose.Stand, 0.05f, false);
            Vector3 c = NBRoom.Clamp(rp + f * 1.35f + side * 0.2f);
            Aim(c);
            night.ForceBlackout(0.25f);
            yield return Hold(c, 0.6f);
            NBRobotSkin.TryPlay(robot, "Head_Snap180", 2.2f, true);
            robot.PlayServo(1f); night.Spike(0.6f);
            yield return Hold(c, 2.4f);

            // 4. lights die, it walks at you, then lunges
            var vo = FindFirstObjectByType<NBVoice>(); if (vo != null) vo.StopAll();
            night.ForceBlackout(0.6f);
            Vector3 d = NBRoom.Clamp(rp + f * 3.0f - side * 0.3f);
            Aim(d);
            yield return Hold(d, 0.7f);
            bool close = false;
            StartCoroutine(Walk(d, () => close = true));
            float wt = 0f, nextFlicker = 0.8f;
            while (!close && wt < 9f)
            {
                wt += Time.deltaTime; Aim(d);
                if (wt > nextFlicker) { night.ForceBlackout(Random.Range(0.08f, 0.2f)); nextFlicker += Random.Range(0.6f, 1.3f); }
                yield return null;
            }
            robot.Scripted = false;
            robot.StartAttack();
            yield return new WaitForSeconds(1.6f);
            rec = false;
            yield return null;
            WriteWav(Path.Combine(dir, "audio.wav"));
            Debug.Log($"NBTEASER: done frames={frame} audio={audio.Count}");
            Application.Quit();
        }

        // ---------------- v2: many short shots, logged as SHOT name first last ----------------

        int shotStart; string shotName;
        void Begin(string n) { shotName = n; shotStart = frame; }
        void End() { Debug.Log($"NBSHOT {shotName} {shotStart} {frame}"); }

        public bool look, play, story;
        string lastHud, lastBeat;
        /// Voice-density check: the intro, then ten minutes of normal play with the AI on and nobody at the keys.
        /// The simple story playing itself (NBStorySimple.Auto), recorded: frames, audio, and the on-screen text per frame.
        IEnumerator StoryRun()
        {
            Directory.CreateDirectory(dir);
            NBLoc.Set(NBLang.UZ);
            Time.captureFramerate = 30;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            StartCoroutine(Record());
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float t0 = Time.time;
            while (night.State != NBNightManager.GameState.Ending && Time.time - t0 < 420f) yield return null;
            yield return new WaitForSeconds(4f);
            rec = false;
            yield return null;
            WriteWav(Path.Combine(dir, "audio.wav"));
            Debug.Log($"NBSTORY: done frames={frame} state={night.State} t={Time.time - t0:0.0}");
            Application.Quit();
        }

        public bool huntRun, streetRun, smoke;
        float minCamRobot = 99f; string minCamBeat = "";
        static bool auditRun = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbAudit") >= 0;
        /// Offscreen hunt test: stare at it (it must freeze), look away (it must come), let it catch you (the kill), retry, walk out.
        IEnumerator HuntRun()
        {
            Directory.CreateDirectory(dir);
            NBLoc.Set(NBLang.UZ);
            Time.captureFramerate = 30;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            StartCoroutine(Record());
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            NBHunter h = null;
            float t0 = Time.time;
            int introF0 = frame; string lastBeat = null;
            while ((h = robot.GetComponent<NBHunter>()) == null || !h.Active)
            {
                if (NBStorySimple.Beat != lastBeat)
                {
                    lastBeat = NBStorySimple.Beat; Debug.Log($"NBHT intro beat={lastBeat} frame={frame}");
                    if (auditRun) { for (int af = 0; af < 20; af++) yield return null; NBAudit.Run("intro_" + lastBeat, new Vector3(-0.5f, 1f, 1.5f), 7f); Grab(Path.Combine(dir, $"audit_{lastBeat}.jpg")); }
                }
                if (P != null && robot != null && P.cam != null) { float dcr = Vector3.Distance(P.cam.transform.position, robot.HeadPos); if (dcr < minCamRobot) { minCamRobot = dcr; minCamBeat = lastBeat + "@" + frame; }
                    if (frame == 800 || frame == 780) { foreach (var sm in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) if (sm.enabled && !sm.forceRenderingOff && sm.gameObject.activeInHierarchy && Vector3.Distance(sm.bounds.ClosestPoint(P.cam.transform.position), P.cam.transform.position) < 2f) Debug.Log($"NBCOLDSKIN f={frame} {sm.name} layer={sm.gameObject.layer} parent={(sm.transform.parent != null ? sm.transform.parent.name : "-")} root={sm.transform.root.name}"); foreach (var vy in new[] { 0.1f, 0.2f, 0.3f, 0.55f })
                        { var ray = P.cam.ViewportPointToRay(new Vector3(0.5f, vy, 0f)); var hitN = new System.Text.StringBuilder();
                          foreach (var rr in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (rr.enabled && !rr.forceRenderingOff && rr.gameObject.activeInHierarchy && rr.bounds.IntersectRay(ray, out float dd) && dd < 4f) hitN.Append($" {rr.name}[{(rr.sharedMaterial != null ? rr.sharedMaterial.name : "-")}]@{dd:0.00}");
                          Debug.Log($"NBCOLDDIAG f={frame} vy={vy}{hitN}"); } } }
                if (Time.time - t0 > 600f) break; yield return null;
            }
            Debug.Log($"NBHT intro_frames={introF0}-{frame} minCamToRobotHead={minCamRobot:0.00}m at {minCamBeat}");
            // -nbAnimSheet: every robot animation state the hunt uses, frozen at 3 points of the clip, front + side, in the corridor and the hall
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbAnimSheet") >= 0 && h != null)
            {
                h.Active = false;
                var mp = robot.GetComponentInChildren<NBMotionPlayer>(true);
                var sk = robot.GetComponentInChildren<NBRobotSkin>();
                Debug.Log($"NBANIM motion={(mp != null)} skin={(sk != null)}");
                var aspots = new[] { ("corridor", new Vector3(20f, 0f, -1.95f), Vector3.left), ("hall", new Vector3(27f, 0f, -9.5f), Vector3.forward) };
                var astates = new[] { ("idle", "idle_zombie2"), ("walk", "walk_zombie"), ("stalk", "sneak"), ("search", "search"), ("run", "run_zombie"), ("roar", "roar"), ("pounce", "pounce") };
                foreach (var (spotN, rp, fwd) in aspots)
                {
                    Vector3 rgt = Vector3.Cross(Vector3.up, fwd);
                    foreach (var (st, cn) in astates)
                        for (int k = 0; k < 3; k++)
                        {
                            robot.transform.SetPositionAndRotation(rp, Quaternion.LookRotation(fwd));
                            if (mp == null) break;
                            mp.Frozen = false; mp.Play(cn, 1f, true); mp.servoWeight = st == "run" ? 0.6f : 0.8f;
                            double w0 = Time.realtimeSinceStartupAsDouble;
                            float want = 0.15f + k * 0.35f;
                            while (Time.realtimeSinceStartupAsDouble - w0 < want) { robot.transform.position = rp; yield return null; }
                            mp.Frozen = true;   // the freeze-pose: exactly what you see when you look at it
                            for (int f = 0; f < 3; f++) yield return null;
                            Vector3 front = rp + fwd * (spotN == "corridor" ? 5f : 4f) + rgt * 0.6f;
                            P.Teleport(front, Yaw(front + Vector3.up * 1.6f, rp + Vector3.up * 1.1f), PitchTo(front, rp + Vector3.up * 1.1f));
                            for (int f = 0; f < 3; f++) yield return null;
                            Grab(Path.Combine(dir, $"anim_{spotN}_{st}_{k}_front.jpg"));
                            Vector3 side = rp + rgt * 2.6f + fwd * 0.3f;
                            if (spotN == "corridor") side = rp + rgt * 0.85f + fwd * 2.2f;   // the corridor is narrow: a 3/4 view from near the wall
                            P.Teleport(side, Yaw(side + Vector3.up * 1.6f, rp + Vector3.up * 0.9f), PitchTo(side, rp + Vector3.up * 0.9f));
                            for (int f = 0; f < 3; f++) yield return null;
                            Grab(Path.Combine(dir, $"anim_{spotN}_{st}_{k}_side.jpg"));
                            // foot contact + wall clearance from the real skinned mesh
                            float minY = 99f; int inside = 0, tested = 0; float headY = 0f;
                            foreach (var smr in robot.GetComponentsInChildren<SkinnedMeshRenderer>())
                            {
                                if (!smr.enabled) continue;
                                var bm = new Mesh(); smr.BakeMesh(bm, true); var vs = bm.vertices; var tr = smr.transform;
                                for (int vi = 0; vi < vs.Length; vi++)
                                {
                                    Vector3 wv = tr.TransformPoint(vs[vi]);
                                    if (wv.y < minY) minY = wv.y; if (wv.y > headY) headY = wv.y;
                                    if (vi % 15 == 0 && wv.y > 0.05f) { tested++; if (Physics.CheckSphere(wv, 0.01f, ~(1 << 2), QueryTriggerInteraction.Ignore)) inside++; }
                                }
                                Destroy(bm);
                            }
                            float floorY = Physics.Raycast(rp + Vector3.up * 0.5f, Vector3.down, out var fh, 2f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? fh.point.y : 0f;
                            Debug.Log($"NBANIM {spotN} {st} {cn} k={k} t01={mp.Time01:0.00} footGap={(minY - floorY) * 100f:0.0}cm top={headY - floorY:0.00}m inWall={inside}/{tested}");
                        }
                }
                Application.Quit(); yield break;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbPoses") >= 0 && h != null)
            {
                h.Active = false;
                var sk = robot.GetComponentInChildren<NBRobotSkin>();
                Vector3 rp = new Vector3(20f, 0f, -1.95f);
                foreach (var clipName in new[] { "Walk_Stalk", "Chase_Run" })
                    for (int k = 0; k < 4; k++)
                    {
                        robot.transform.SetPositionAndRotation(rp, Quaternion.LookRotation(Vector3.left));
                        sk.PlayClip(clipName, -1f, false, 1f, true, true); sk.Speed = 1f;
                        for (int f = 0; f < 9 + k * 7; f++) yield return null;
                        sk.FreezePlanted();
                        for (int f = 0; f < 3; f++) yield return null;
                        foreach (float dist in new[] { 2f, 5f, 10f })
                        {
                            Vector3 at = rp + Vector3.left * dist;
                            P.Teleport(at, Yaw(at + Vector3.up * 1.6f, rp + Vector3.up * 1.1f), PitchTo(at, rp + Vector3.up * 1.1f));
                            for (int f = 0; f < 3; f++) yield return null;
                            Grab(Path.Combine(dir, $"pose_{clipName}_{k}_{dist:0}m.jpg"));
                        }
                        // side view at 3 m: legs, feet on the floor
                        Vector3 side = rp + Vector3.back * 0.9f + Vector3.left * 0.4f;
                        P.Teleport(side, Yaw(side + Vector3.up * 1.6f, rp + Vector3.up * 0.8f), PitchTo(side, rp + Vector3.up * 0.8f));
                        for (int f = 0; f < 3; f++) yield return null;
                        Grab(Path.Combine(dir, $"pose_{clipName}_{k}_side.jpg"));
                    }
                Application.Quit(); yield break;
            }
            if (auditRun)
            {
                for (int af = 0; af < 60; af++) yield return null;
                NBAudit.Run("hunt_start", Vector3.zero, 600f);
                Application.Quit(); yield break;
            }
            // -nbShots "name:x,y,z>lx,ly,lz;..." : player-eye stills at given feet positions looking at given points, then quit
            {
                var a = System.Environment.GetCommandLineArgs(); int si = System.Array.IndexOf(a, "-nbShots");
                if (si >= 0 && si + 1 < a.Length)
                {
                    for (int af = 0; af < 30; af++) yield return null;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    foreach (var shot in a[si + 1].Split(';'))
                    {
                        var nm = shot.Split(':'); if (nm.Length != 2) continue;
                        var pr = nm[1].Split('>'); var p0 = pr[0].Split(','); var p1 = pr[1].Split(',');
                        Vector3 at = new Vector3(float.Parse(p0[0], inv), float.Parse(p0[1], inv), float.Parse(p0[2], inv));
                        Vector3 lk = new Vector3(float.Parse(p1[0], inv), float.Parse(p1[1], inv), float.Parse(p1[2], inv));
                        P.Teleport(at, Yaw(at + Vector3.up * 1.6f, lk), PitchTo(at, lk));
                        // "name@6": UNIT-7 placed 6 m ahead toward the look point, facing you, mid-stalk and frozen; otherwise it is out of the shot
                        var hun = robot.GetComponent<NBHunter>(); if (hun != null) hun.Active = false;
                        int atI = nm[0].IndexOf('@'); var mpl = robot.GetComponentInChildren<NBMotionPlayer>(true);
                        if (atI > 0 && float.TryParse(nm[0].Substring(atI + 1), System.Globalization.NumberStyles.Float, inv, out float rd))
                        {
                            Vector3 dirF = lk - at; dirF.y = 0f; dirF.Normalize();
                            Vector3 rp = at + dirF * rd;
                            if (UnityEngine.AI.NavMesh.SamplePosition(rp, out var nh, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) rp = nh.position;
                            robot.transform.SetPositionAndRotation(rp, Quaternion.LookRotation(-dirF));
                            if (mpl != null) { mpl.Frozen = false; mpl.Play("sneak", 1f, true); }
                            double w0 = Time.realtimeSinceStartupAsDouble; while (Time.realtimeSinceStartupAsDouble - w0 < 0.6) { robot.transform.position = rp; yield return null; }
                            if (mpl != null) mpl.Frozen = true;
                        }
                        else robot.transform.position = new Vector3(0f, -100f, 0f);
                        for (int i = 0; i < 40; i++) yield return null;
                        Debug.Log($"NBHT shot {nm[0]} camToRobot={Vector3.Distance(P.cam.transform.position, robot.HeadPos):0.00}m");
                        Grab(Path.Combine(dir, "shot_" + nm[0].Replace('@', '_') + ".jpg"));
                        Debug.Log("NBHT shot " + nm[0]);
                    }
                    Application.Quit(); yield break;
                }
            }
            // -nbBench "name:x,y,z>lx,ly,lz;..." : real frame times per spot (2 s settle, 6 s measured), then quit
            {
                var a = System.Environment.GetCommandLineArgs(); int bi = System.Array.IndexOf(a, "-nbBench");
                if (bi >= 0 && bi + 1 < a.Length)
                {
                    Time.captureFramerate = 0; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    NBPerf.DynamicRes = false;   // fixed scale per tier while measuring
                    Debug.Log($"NBBENCH gpu={SystemInfo.graphicsDeviceName} vram={SystemInfo.graphicsMemorySize} api={SystemInfo.graphicsDeviceType} res={Screen.width}x{Screen.height} tier={NBPerf.Names[NBPerf.Tier]}");
                    foreach (var bspot in a[bi + 1].Split(';'))
                    {
                        var nm = bspot.Split(':'); if (nm.Length != 2) continue;
                        var pr = nm[1].Split('>'); var p0 = pr[0].Split(','); var p1 = pr[1].Split(',');
                        Vector3 at = new Vector3(float.Parse(p0[0], inv), float.Parse(p0[1], inv), float.Parse(p0[2], inv));
                        Vector3 lk = new Vector3(float.Parse(p1[0], inv), float.Parse(p1[1], inv), float.Parse(p1[2], inv));
                        P.Teleport(at, Yaw(at + Vector3.up * 1.6f, lk), PitchTo(at, lk));
                        double bt0 = Time.realtimeSinceStartupAsDouble; while (Time.realtimeSinceStartupAsDouble - bt0 < 2.0) yield return null;
                        var recs = new Dictionary<string, Unity.Profiling.ProfilerRecorder>();
                        foreach (var (cat, n) in new[] { (Unity.Profiling.ProfilerCategory.Internal, "Main Thread"), (Unity.Profiling.ProfilerCategory.Internal, "Render Thread"), (Unity.Profiling.ProfilerCategory.Render, "Batches Count"), (Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count"), (Unity.Profiling.ProfilerCategory.Render, "Triangles Count"), (Unity.Profiling.ProfilerCategory.Render, "Shadow Casters Count"), (Unity.Profiling.ProfilerCategory.Render, "Visible Lights Count") })
                            recs[n] = Unity.Profiling.ProfilerRecorder.StartNew(cat, n, 400);
                        var ft = new List<float>(); double last = Time.realtimeSinceStartupAsDouble; bt0 = last;
                        while (last - bt0 < 6.0) { yield return null; double now = Time.realtimeSinceStartupAsDouble; ft.Add((float)(now - last) * 1000f); last = now; }
                        ft.Sort(); float sum = 0f; foreach (var x in ft) sum += x;
                        float avg = sum / ft.Count, p99 = ft[Mathf.Min(ft.Count - 1, (int)(ft.Count * 0.99f))];
                        var sbr = new System.Text.StringBuilder();
                        foreach (var kv in recs) { var r = kv.Value; if (r.Valid && r.Count > 0) { double acc2 = 0; for (int k = 0; k < r.Count; k++) acc2 += r.GetSample(k).Value; acc2 /= r.Count; sbr.Append(' ').Append(kv.Key.Replace(" ", "")).Append('=').Append(kv.Key.EndsWith("Thread") ? (acc2 / 1e6).ToString("0.0") + "ms" : acc2.ToString("0")); } r.Dispose(); }
                        int nl = 0, nsh = 0; foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled) { nl++; if (l.shadows != LightShadows.None) nsh++; }
                        Debug.Log($"NBBENCHX {nm[0]}{sbr} lights={nl} shadowLights={nsh}");
                        Debug.Log($"NBBENCH {nm[0]} tier={NBPerf.Names[NBPerf.Tier]} scale={NBPerf.Scale:0.00} fps={1000f / avg:0.0} avgms={avg:0.0} p99ms={p99:0.0} 1%low={1000f / p99:0.0}");
                        // batchmode presents nothing, so the frame above is CPU only: force the player camera to render 1080p (x render scale)
                        // into a texture and wait for the GPU each frame -> real CPU+GPU frame time
                        {
                            var cam = P.cam; float sc = NBPerf.Scale;
                            var rtb = new RenderTexture(Mathf.RoundToInt(1920 * sc), Mathf.RoundToInt(1080 * sc), 24, RenderTextureFormat.DefaultHDR);
                            var oldT = cam.targetTexture;
                            var gt = new List<float>(); var rtm = new List<float>(); double l2 = Time.realtimeSinceStartupAsDouble, s2 = l2;
                            while (l2 - s2 < 6.0)
                            {
                                yield return null;
                                double rq0 = Time.realtimeSinceStartupAsDouble;
                                cam.targetTexture = rtb; cam.Render(); cam.targetTexture = oldT;
                                UnityEngine.Rendering.AsyncGPUReadback.Request(rtb, 0, TextureFormat.RGBA32).WaitForCompletion();
                                double now = Time.realtimeSinceStartupAsDouble;
                                rtm.Add((float)(now - rq0) * 1000f); gt.Add((float)(now - l2) * 1000f); l2 = now;
                            }
                            // -nbGpuAB: what the GPU time is made of, at this spot (render-only ms, 1.5 s per variant)
                            if (System.Array.IndexOf(a, "-nbGpuAB") >= 0)
                            {
                                float RenderMs(int n)
                                {
                                    float acc = 0f;
                                    for (int k = 0; k < n; k++)
                                    {
                                        double q0 = Time.realtimeSinceStartupAsDouble;
                                        cam.targetTexture = rtb; cam.Render(); cam.targetTexture = oldT;
                                        UnityEngine.Rendering.AsyncGPUReadback.Request(rtb, 0, TextureFormat.RGBA32).WaitForCompletion();
                                        acc += (float)(Time.realtimeSinceStartupAsDouble - q0) * 1000f;
                                    }
                                    return acc / n;
                                }
                                var ucd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                                var ab = new System.Text.StringBuilder(); float bse = RenderMs(40); ab.Append($" base={bse:0.0}");
                                if (ucd != null) { bool pp = ucd.renderPostProcessing; ucd.renderPostProcessing = false; ab.Append($" noPost={RenderMs(30):0.0}"); ucd.renderPostProcessing = pp;
                                                   bool sh = ucd.renderShadows; ucd.renderShadows = false; ab.Append($" noShadows={RenderMs(30):0.0}"); ucd.renderShadows = sh; }
                                var lts = new List<Light>(); foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.isActiveAndEnabled && l.type != LightType.Directional && l.name != "Flashlight") lts.Add(l);
                                foreach (var l in lts) l.enabled = false; ab.Append($" noAddLights({lts.Count})={RenderMs(30):0.0}"); foreach (var l in lts) l.enabled = true;
                                var vols = new List<Behaviour>(); foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) { var tn = mb.GetType().Name; if (mb.enabled && (tn.Contains("Haze") || tn.Contains("Volumetric") || tn.Contains("Fog"))) vols.Add(mb); }
                                foreach (var v in vols) v.enabled = false; ab.Append($" noHaze({vols.Count})={RenderMs(30):0.0}"); foreach (var v in vols) v.enabled = true;
                                bool fg = RenderSettings.fog; RenderSettings.fog = false; ab.Append($" noFog={RenderMs(30):0.0}"); RenderSettings.fog = fg;
                                var half = new RenderTexture(rtb.width / 2, rtb.height / 2, 24, RenderTextureFormat.DefaultHDR); var keep = rtb; rtb = half; ab.Append($" halfRes={RenderMs(30):0.0}"); rtb = keep; half.Release();
                                var rnds = new List<Renderer>(); foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) if (r.enabled) rnds.Add(r);
                                foreach (var r in rnds) r.enabled = false; ab.Append($" noSkinned({rnds.Count})={RenderMs(30):0.0}"); foreach (var r in rnds) r.enabled = true;
                                var tps = new List<Renderer>(); foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.enabled && r.sharedMaterial != null && r.sharedMaterial.renderQueue >= 3000) tps.Add(r);
                                foreach (var r in tps) r.enabled = false; ab.Append($" noTransparent({tps.Count})={RenderMs(30):0.0}"); foreach (var r in tps) r.enabled = true;
                                Debug.Log($"NBGPUAB {nm[0]}{ab}");
                            }
                            rtb.Release();
                            gt.Sort(); rtm.Sort(); float gs = 0f, rs = 0f; foreach (var x in gt) gs += x; foreach (var x in rtm) rs += x;
                            float gavg = gs / gt.Count, gp99 = gt[Mathf.Min(gt.Count - 1, (int)(gt.Count * 0.99f))];
                            Debug.Log($"NBBENCHGPU {nm[0]} tier={NBPerf.Names[NBPerf.Tier]} scale={sc:0.00} res={rtb.width}x{rtb.height} fps={1000f / gavg:0.0} framems={gavg:0.0} renderms={rs / rtm.Count:0.0} p99ms={gp99:0.0} 1%low={1000f / gp99:0.0}");
                        }
                    }
                    // -nbBenchBisect: switch each script type off for 1.5 s and report the ones whose absence makes frames much faster
                    if (System.Array.IndexOf(a, "-nbBenchBisect") >= 0)
                    {
                        System.Func<float, IEnumerator> dummy = null;
                        float Measure(List<float> into) { float s2 = 0f; foreach (var x in into) s2 += x; return into.Count > 0 ? s2 / into.Count : 0f; }
                        var groups = new Dictionary<System.Type, List<Behaviour>>();
                        foreach (var mb in FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
                        {
                            if (mb == null || !mb.enabled || mb == this || mb is NBPerf || mb is Camera || mb is AudioListener) continue;
                            if (!groups.TryGetValue(mb.GetType(), out var gl)) groups[mb.GetType()] = gl = new List<Behaviour>();
                            gl.Add(mb);
                        }
                        var bl = new List<float>(); double bq = Time.realtimeSinceStartupAsDouble, bs = bq;
                        while (bq - bs < 3.0) { yield return null; double n2 = Time.realtimeSinceStartupAsDouble; bl.Add((float)(n2 - bq) * 1000f); bq = n2; }
                        float baseMs = Measure(bl);
                        Debug.Log($"NBBISECT base {baseMs:0.0} ms, {groups.Count} script types");
                        foreach (var kv in groups)
                        {
                            foreach (var mb in kv.Value) if (mb != null) mb.enabled = false;
                            double w0 = Time.realtimeSinceStartupAsDouble; while (Time.realtimeSinceStartupAsDouble - w0 < 0.4) yield return null;
                            var ml = new List<float>(); double q = Time.realtimeSinceStartupAsDouble, qs = q;
                            while (q - qs < 1.5) { yield return null; double n2 = Time.realtimeSinceStartupAsDouble; ml.Add((float)(n2 - q) * 1000f); q = n2; }
                            foreach (var mb in kv.Value) if (mb != null) mb.enabled = true;
                            float m = Measure(ml);
                            Debug.Log($"NBBISECT {kv.Key.Name} x{kv.Value.Count} off: {m:0.0} ms ({baseMs - m:+0.0;-0.0} saved)");
                            double w1 = Time.realtimeSinceStartupAsDouble; while (Time.realtimeSinceStartupAsDouble - w1 < 0.3) yield return null;
                        }
                    }
                    Application.Quit(); yield break;
                }
            }
            Debug.Log($"NBHT hunt_start frame={frame}");
            Vector3 spot = new Vector3(-1.3f, 0f, -1.3f);
            float yAway = 0f;
            System.Func<float, float, IEnumerator> stare = (sec, awayYaw) => StareOrAway(sec, spot, awayYaw);
            // 1) stare 3 s: it must not move
            Vector3 r0 = robot.transform.position;
            yield return stare(3f, float.NaN);
            Debug.Log($"NBHT stare moved={Vector3.Distance(r0, robot.transform.position):0.000} frame={frame}");
            // 1b) stare, but close the (synthetic) eyes for 1.2 s: it must move
            if (NBHunt.BlinkMode)
            {
                r0 = robot.transform.position;
                NBHunt.SynthClosedUntil = Time.time + 1.0f;
                yield return stare(1.4f, float.NaN);
                Debug.Log($"NBHT blink moved={Vector3.Distance(r0, robot.transform.position):0.00} frame={frame}");
                r0 = robot.transform.position;
                yield return stare(1.5f, float.NaN);
                Debug.Log($"NBHT eyes_open moved={Vector3.Distance(r0, robot.transform.position):0.000} frame={frame}");
            }
            else Debug.Log("NBHT blink mode off");
            // 2) look away / look back until it gets you
            int round = 0;
            while (!NBHunt.Instance.Dead && round < 12)
            {
                r0 = robot.transform.position;
                yield return stare(1.2f, 160f);
                Debug.Log($"NBHT away moved={Vector3.Distance(r0, robot.transform.position):0.00} frame={frame}");
                if (NBHunt.Instance.Dead || night.InCutscene) break;
                r0 = robot.transform.position;
                yield return stare(1.5f, float.NaN);
                Debug.Log($"NBHT back moved={Vector3.Distance(r0, robot.transform.position):0.000} dist={Vector3.Distance(robot.transform.position, P.transform.position):0.00} frame={frame}");
                round++;
            }
            Debug.Log($"NBHT kill_started frame={frame}");
            // turn your back and wait (the fair rule: it only comes while unseen); give up after 60 s instead of hanging
            for (float wk = 0f; !NBHunt.Instance.Dead && wk < 60f; wk += Time.deltaTime) { P.Teleport(P.transform.position, Yaw(robot.transform.position, P.transform.position + Vector3.up * 1.6f), 0f); yield return null; }
            if (NBHunt.Instance.Dead)
            {
                Debug.Log($"NBHT dead frame={frame}");
                while (NBHunt.Instance.Dead) yield return null;
                Debug.Log($"NBHT respawned frame={frame}");
            }
            else Debug.Log($"NBHT no_kill_in_60s dist={Vector3.Distance(robot.transform.position, P.transform.position):0.0} frame={frame}");
            // 3b) the institute: tour stills, fuses, breaker, gate, out
            if (NBInstGame.Instance != null)
            {
                var g = NBInstGame.Instance;
                var hunter = robot.GetComponent<NBHunter>();
                hunter.Active = false;   // the tour is about the place, not dying
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbZones") >= 0)
                {
                    robot.transform.position = new Vector3(-2f, 0f, -2.4f);
                    yield return NBLook.Tour(dir, P);   // the lighting thread's per-zone capture (all views, flashlight on/off, each -nbLookCfg)
                    Application.Quit(); yield break;
                }
                if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOn();   // as you'd play it
                robot.transform.position = new Vector3(-2f, 0f, -2.4f);
                (Vector3 at, Vector3 look, string n)[] views =
                {
                    (new Vector3(-0.6f, 0, 1.3f), new Vector3(-0.6f, 1.45f, 3f), "photos"),
                    (new Vector3(3.6f, 0, -1.95f), new Vector3(30f, 1.4f, -1.95f), "corridor"),
                    (new Vector3(25.9f, 0, 3.5f), new Vector3(27.3f, 1.45f, 3.5f), "cctv"),
                    (new Vector3(12f, 0, 12f), new Vector3(13f, 0.9f, 14f), "office"),
                    (new Vector3(14f, 0, -7f), new Vector3(36f, 2.5f, -24f), "hall"),
                    (new Vector3(56f, 0, -7f), new Vector3(68f, 1.5f, 3f), "servers"),
                    (new Vector3(11.5f, 0, -22f), new Vector3(5f, -3f, -22f), "stairs"),
                    (new Vector3(2.5f, -4f, -36f), new Vector3(2.5f, -3f, -24f), "tunnel"),
                };
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbLightSweep") >= 0)
                {
                    (float amb, float lift)[] sets = { (0.03f, 0f), (0.06f, 0f), (0.10f, 0f), (0.06f, 0.005f), (0.06f, 0.01f), (0.10f, 0.008f) };
                    var all = new List<(Vector3, Vector3, string)>(views);
                    all.Add((new Vector3(4f, -4f, -26f), new Vector3(14f, -3.2f, -27f), "basement"));
                    foreach (var st in sets)
                    {
                        NBInstGame.SweepAmb = st.amb; NBInstGame.SweepLift = st.lift;
                        foreach (var v in all)
                        {
                            P.Teleport(v.Item1, Yaw(v.Item1 + Vector3.up * 1.6f, v.Item2), PitchTo(v.Item1, v.Item2));
                            for (int i = 0; i < 30; i++) yield return null;
                            Grab(Path.Combine(dir, $"sweep_{st.amb:0.000}_{st.lift:0.000}_{v.Item3}.jpg"));
                        }
                        Debug.Log($"NBHT sweep {st.amb} {st.lift}");
                    }
                    Application.Quit(); yield break;
                }
                foreach (var v in views)
                {
                    P.Teleport(v.at, Yaw(v.at + Vector3.up * 1.6f, v.look), PitchTo(v.at, v.look));
                    for (int i = 0; i < 40; i++) yield return null;
                    Grab(Path.Combine(dir, "inst_" + v.n + ".jpg"));
                    Debug.Log("NBHT still " + v.n);
                }
                // the brain: hide in the same locker three times; it should learn to check it first
                if (NBBrain.Instance != null)
                {
                    Transform lk = null;
                    foreach (var t in g.Lockers) if (t.name == "HideLocker_2") lk = t;
                    if (lk == null && g.Lockers.Count > 0) lk = g.Lockers[0];
                    var front = lk.Find("Front").position;
                    for (int rnd2 = 0; rnd2 < 3; rnd2++)
                    {
                        while (NBHunt.Instance.Dead) yield return null;
                        hunter.ResetTo(g.FarPoint(front, 16f));
                        hunter.Active = true;
                        P.Teleport(front, lk.eulerAngles.y + 180f, 0f);
                        for (int i = 0; i < 10; i++) yield return null;
                        Vector3 shout = front;
                        if (rnd2 == 2) { var np = front + new Vector3(10f, 0, 0); if (UnityEngine.AI.NavMesh.SamplePosition(np, out var sh, 4f, UnityEngine.AI.NavMesh.AllAreas)) shout = sh.position; }
                        g.HideIn(lk);
                        NBBrain.Hear(shout, 60f, "bot noise");
                        float tr = Time.time; bool died = false;
                        while (Time.time - tr < 40f)
                        {
                            NBInstGame.BotHoldBreath = rnd2 == 2 && Vector3.Distance(robot.transform.position, front) < 3.5f;
                            if (NBHunt.Instance.Dead) { died = true; break; }
                            yield return null;
                        }
                        NBInstGame.BotHoldBreath = false;
                        Debug.Log($"NBHT brain rnd2={rnd2} died={died} t={Time.time - tr:0.0} {NBBrain.Stats()}");
                        if (rnd2 == 2) Grab(Path.Combine(dir, "inst_terminal.jpg"));
                        if (!died) g.LeaveLocker();
                        while (NBHunt.Instance.Dead) yield return null;
                        for (int i = 0; i < 30; i++) yield return null;
                    }
                    hunter.Active = false;
                    robot.transform.position = new Vector3(-2f, 0f, -2.4f);
                    // a still of a monitor with its message
                    P.Teleport(new Vector3(25.9f, 0, 3.5f), Yaw(new Vector3(25.9f, 1.6f, 3.5f), new Vector3(27.3f, 1.45f, 3.5f)), 8f);
                    for (int i = 0; i < 20; i++) yield return null;
                    Grab(Path.Combine(dir, "inst_cctv_msg.jpg"));
                }
                foreach (var t in GameObject.Find("Institute").GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("FusePickup_"))
                    {
                        Vector3 at = t.position; at.y = 0f; float bestD = 99f;
                        foreach (var off in new[] { new Vector3(0.6f, 0, 0), new Vector3(-0.6f, 0, 0), new Vector3(0, 0, -0.9f), new Vector3(0, 0, 0.9f), new Vector3(0.6f, 0, -0.6f), new Vector3(-0.6f, 0, -0.6f) })
                            if (UnityEngine.AI.NavMesh.SamplePosition(t.position + off, out var nh, 2.5f, UnityEngine.AI.NavMesh.AllAreas))
                            {
                                float dd = Vector3.Distance(nh.position + Vector3.up * 1.62f, t.position);
                                if (dd < bestD) { bestD = dd; at = nh.position; }
                            }
                        P.Teleport(at, Yaw(at + Vector3.up * 1.6f, t.position), PitchTo(at, t.position));
                        for (int i = 0; i < 20 && t.gameObject.activeSelf; i++) yield return null;
                        Debug.Log($"NBHT fuse {t.name} taken={!t.gameObject.activeSelf}");
                        if (t.name.EndsWith("_1")) Grab(Path.Combine(dir, "inst_fuse.jpg"));
                    }
                var br = GameObject.Find("InstBreaker").transform;
                Vector3 ba = br.position + br.forward * 1.0f; ba.y = -4f;
                P.Teleport(ba, Yaw(ba + Vector3.up * 1.6f, br.position + Vector3.up * 1.4f), 5f);
                for (int i = 0; i < 90 && !g.GateOpen; i++) yield return null;
                Grab(Path.Combine(dir, "inst_breaker.jpg"));
                float tg = Time.time; while (Time.time - tg < 4f) yield return null;
                var gate = GameObject.Find("InstExitGate").transform;
                Vector3 ga = gate.position + new Vector3(0, 0, 4f);
                P.Teleport(ga, 180f, 0f);
                for (int i = 0; i < 8; i++) yield return null;
                Grab(Path.Combine(dir, "inst_gate.jpg"));
                Debug.Log($"NBHT inst fuses_in={g.Inserted} gate={g.GateOpen}");
                // the guard's keys in the archive (the robot guards them), then the dock doors
                var kr = g.KeyRing;
                // what a player has to go on: the yellow lamp; the keys must be under it, glinting, with a prompt
                var kLamp = GameObject.Find("KeysLamp");
                if (kr != null) Debug.Log($"NBQA keys signpost lamp={(kLamp != null)} lampToKeys={(kLamp != null ? Vector3.Distance(new Vector3(kLamp.transform.position.x, 0, kLamp.transform.position.z), new Vector3(kr.position.x, 0, kr.position.z)) : -1f):0.00} m" + (kLamp == null ? "  FAIL: no signpost" : ""));
                if (kr != null)
                {
                    Vector3 kp = kr.position; float kbest = 99f;
                    foreach (var off in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                        if (UnityEngine.AI.NavMesh.SamplePosition(new Vector3(kr.position.x, 0, kr.position.z) + off * 1.0f, out var knh, 1.5f, UnityEngine.AI.NavMesh.AllAreas))
                        { float dd = Vector3.Distance(new Vector3(knh.position.x, 0, knh.position.z), new Vector3(kr.position.x, 0, kr.position.z)); if (dd < kbest) { kbest = dd; kp = knh.position; } }
                    Debug.Log($"NBHT keys at {kr.position} bot {kp} d={kbest:0.00}");
                    P.Teleport(kp, Yaw(kp, kr.position), PitchTo(kp, kr.position));
                    for (int i = 0; i < 60 && !g.HasKeys; i++) yield return null;
                    Debug.Log($"NBHT inst keys={g.HasKeys}");
                }
                var ex = GameObject.Find("InstExitPoint").transform.position;
                P.Teleport(ex + new Vector3(0, 0, 1.5f), 180f, 0f);
                int cine0 = frame;
                for (int i = 0; i < 600 && !g.Done && !NBEscape.Running; i++)
                {
                    Vector3 p = Vector3.MoveTowards(P.transform.position, new Vector3(ex.x, P.transform.position.y, ex.z), Time.deltaTime * 3f);
                    P.Teleport(p, 180f, 0f); yield return null;
                }
                while (!g.Done && NBEscape.Running) yield return null;
                for (int i = 0; i < 1200 && !g.Done; i++) yield return null;
                Debug.Log($"NBHT inst done={g.Done} cinematic_frames={cine0}-{frame}");
                float t3 = Time.time;
                while (night.State != NBNightManager.GameState.Ending && Time.time - t3 < 8f) yield return null;
                Debug.Log($"NBHT end state={night.State} escaped={NBHunt.Instance.Escaped} frame={frame}");
                if (NBFinale.Instance != null) { yield return StreetTest(dir); yield break; }
                yield return new WaitForSeconds(2f);
                rec = false; yield return null;
                WriteWav(Path.Combine(dir, "audio.wav"));
                Application.Quit();
                yield break;
            }
            // 3) walk out through the doorway, glancing back at it
            Vector3[] route = { new Vector3(0.6f, 0, 0.2f), new Vector3(1.9f, 0, -1.95f), new Vector3(3.0f, 0, -1.95f), new Vector3(4.3f, 0, -1.95f) };
            foreach (var w in route)
            {
                for (int i = 0; i < 400 && Vector3.Distance(new Vector3(P.transform.position.x, 0, P.transform.position.z), w) > 0.15f && night.State == NBNightManager.GameState.Playing && !NBHunt.Instance.Dead; i++)
                {
                    Vector3 p = Vector3.MoveTowards(P.transform.position, new Vector3(w.x, P.transform.position.y, w.z), Time.deltaTime * 2f);
                    Vector3 lookAt = (i / 25) % 3 == 2 ? robot.HeadPos : new Vector3(w.x, 1.5f, w.z);
                    P.Teleport(p, Yaw(p, lookAt), PitchTo(p, lookAt));
                    yield return null;
                }
            }
            float t2 = Time.time;
            while (night.State != NBNightManager.GameState.Ending && Time.time - t2 < 8f) yield return null;
            Debug.Log($"NBHT end state={night.State} escaped={NBHunt.Instance.Escaped} frame={frame}");
            yield return new WaitForSeconds(2f);
            rec = false; yield return null;
            WriteWav(Path.Combine(dir, "audio.wav"));
            Application.Quit();
        }

        /// The street finale, played by a bot: walk to the bus stop, glance back, blink now and then; the robot attacks.

        // strict GPU frame time at a spot (forced 1080p x scale render + GPU sync each frame); used by the street bench
        IEnumerator GpuSpot(string name, Vector3 at, float yaw, float secs = 6f)
        {
            P.Teleport(at, yaw, 0f);
            double w = Time.realtimeSinceStartupAsDouble; while (Time.realtimeSinceStartupAsDouble - w < 2.0) yield return null;
            var cam = P.cam; float sc = NBPerf.Scale;
            var rtb = new RenderTexture(Mathf.RoundToInt(1920 * sc), Mathf.RoundToInt(1080 * sc), 24, RenderTextureFormat.DefaultHDR);
            var oldT = cam.targetTexture; var gt = new List<float>(); double l2 = Time.realtimeSinceStartupAsDouble, s2 = l2;
            while (l2 - s2 < secs)
            {
                yield return null;
                cam.targetTexture = rtb; cam.Render(); cam.targetTexture = oldT;
                UnityEngine.Rendering.AsyncGPUReadback.Request(rtb, 0, TextureFormat.RGBA32).WaitForCompletion();
                double now = Time.realtimeSinceStartupAsDouble; gt.Add((float)(now - l2) * 1000f); l2 = now;
            }
            rtb.Release(); gt.Sort(); float gs = 0f; foreach (var x in gt) gs += x;
            float gavg = gs / gt.Count, gp99 = gt[Mathf.Min(gt.Count - 1, (int)(gt.Count * 0.99f))];
            Debug.Log($"NBBENCHGPU {name} tier={NBPerf.Names[NBPerf.Tier].Replace(' ', '_')} scale={sc:0.00} res={rtb.width}x{rtb.height} fps={1000f / gavg:0.0} framems={gavg:0.0} p99ms={gp99:0.0} 1%low={1000f / gp99:0.0}");
        }
        IEnumerator StreetTest(string dir)
        {
            float t0 = Time.time;
            while (NBFinale.Stage != "street" && Time.time - t0 < 150f) yield return null;
            Debug.Log($"NBHT street stage={NBFinale.Stage}");
            yield return new WaitForSeconds(1.5f);
            P = FindFirstObjectByType<NBPlayer>();
            var sg = FindFirstObjectByType<NBStreetGame>();
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbStreetBench") >= 0 && P != null)
            {
                NBPerf.DynamicRes = false; Time.captureFramerate = 0; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                foreach (var (sn, sp, sy) in new[] { ("st_gate", new Vector3(1.5f, 0f, 6f), 0f), ("st_garages", new Vector3(4.8f, 0f, 104f), 8f), ("st_kiosk", new Vector3(5.2f, 0f, 176f), 15f), ("st_busstop", new Vector3(5.6f, 0f, 192f), -10f) })
                {
                    Vector3 fp = sp; if (Physics.Raycast(sp + Vector3.up * 3f, Vector3.down, out var fh2, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) fp.y = fh2.point.y;
                    yield return GpuSpot(sn, fp, sy);
                }
                Application.Quit(); yield break;
            }
            if (P == null || sg == null || sg.busStop == null) { Debug.Log("NBHT street missing player/game"); Application.Quit(); yield break; }
            double et = 0; float nextBlink = Time.time + 4f, closeUntil = -1f; int shot = 0; string lastPhase = "";
            Vector3 goal = sg.busStop.position;
            yield return new WaitForSeconds(3f);
            Grab(Path.Combine(dir, "street_0_start.jpg"));
            float walkT = Time.time;
            NBStreetEnding.AutoPlay = true;   // the bot sits, stands and boards on its own
            string lastEnd = "";
            while (!NBFinale.Done && Time.time - t0 < 360f)
            {
                if (NBStreetEnding.Stage != lastEnd) { lastEnd = NBStreetEnding.Stage; Debug.Log($"NBHT ending stage={lastEnd} t={Time.time - t0:0.0}"); Grab(Path.Combine(dir, $"ending_{lastEnd}.jpg")); }
                if (lastEnd != null && lastEnd.Length > 0 && (Time.frameCount % 15) == 0 && (lastEnd.Contains("ride") || lastEnd.Contains("cabin") || lastEnd.Contains("screen") || lastEnd.Contains("board"))) Grab(Path.Combine(dir, $"ending_{lastEnd}_{Time.frameCount}.jpg"));
                // synthetic eyes (the hunt that fed them is gone with its scene)
                et += Time.deltaTime;
                if (Time.time > nextBlink) { closeUntil = Time.time + 0.35f; nextBlink = Time.time + Random.Range(3f, 6f); }
                NBBlink.FeedSyntheticEAR(Time.time < closeUntil ? 0.08f : 0.30f, et);
                string ph = sg.State.ToString();
                if (P == null) break;
                if ((Time.frameCount % 300) == 0)
                {
                    var near = new System.Text.StringBuilder();
                    foreach (var c in Physics.OverlapSphere(P.transform.position + Vector3.up * 0.9f + Vector3.forward * 0.6f, 1.2f, ~0, QueryTriggerInteraction.Collide))
                    { var tr = c.transform; string path = tr.name; for (int k = 0; k < 3 && tr.parent != null; k++) { tr = tr.parent; path = tr.name + "/" + path; } near.Append($" [{path} {c.GetType().Name} trig={c.isTrigger}]"); }
                    Debug.Log($"NBHT street pos={P.transform.position} goal={goal} state={ph} t={Time.time - t0:0.0} near:{near}");
                }
                if (ph != lastPhase) { Debug.Log($"NBHT street phase={ph} z={P.transform.position.z:0.0} t={Time.time - t0:0.0} finale={NBFinale.Stage}"); lastPhase = ph; Grab(Path.Combine(dir, $"street_{++shot}_{ph}.jpg")); }
                if (sg.State == NBStreetGame.Phase.Walk || sg.State == NBStreetGame.Phase.Glimpse || sg.State == NBStreetGame.Phase.Stalk)
                {
                    Vector3 p = P.transform.position;
                    Vector3 to = new Vector3(goal.x, p.y, goal.z);
                    // the pavement first, then cut across to the shelter
                    // walk like a person: straight at the goal, and when something solid is in the way, try the nearest open heading
                    // (right first, as the detour sign points). Only after 6 s stuck falls back to the navmesh, and says so
                    if (Mathf.Abs(goal.z - p.z) > 6f && humanStuck < 6f)
                    {
                        Vector3 dir0 = to - p; dir0.y = 0f; dir0.Normalize(); bool found = false;
                        foreach (float ang in new[] { 0f, 25f, -25f, 50f, -50f, 75f, -75f, 100f, -100f })
                        {
                            Vector3 d = Quaternion.Euler(0f, ang, 0f) * dir0;
                            if (!Physics.CapsuleCast(p + Vector3.up * 0.45f, p + Vector3.up * 1.5f, 0.3f, d, 0.7f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                            { to = p + d * 2f; found = true; if (ang != 0f && Time.frameCount % 60 == 0) Debug.Log($"NBHT street human detour {ang:0} deg at z={p.z:0.0} x={p.x:0.0}"); break; }
                        }
                        Vector3 before = P.transform.position;
                        if (!found || (Time.frameCount % 30 == 0 && (before - lastHumanPos).sqrMagnitude < 0.09f)) humanStuck += found ? 0.5f : Time.deltaTime; else if (found) humanStuck = Mathf.Max(0f, humanStuck - Time.deltaTime);
                        if (Time.frameCount % 30 == 0) lastHumanPos = before;
                        if (humanStuck >= 6f) Debug.Log($"NBSTREETSTUCK a human walker is stuck at {p} (falling back to the navmesh route)");
                    }
                    else if (Mathf.Abs(goal.z - p.z) > 6f) { var navPath = new UnityEngine.AI.NavMeshPath(); if (UnityEngine.AI.NavMesh.SamplePosition(p, out var na, 3f, UnityEngine.AI.NavMesh.AllAreas) && UnityEngine.AI.NavMesh.SamplePosition(goal, out var nb2, 3f, UnityEngine.AI.NavMesh.AllAreas) && UnityEngine.AI.NavMesh.CalculatePath(na.position, nb2.position, UnityEngine.AI.NavMesh.AllAreas, navPath) && navPath.corners.Length > 1) { to = navPath.corners[1]; if ((to - p).sqrMagnitude < 0.04f && navPath.corners.Length > 2) to = navPath.corners[2]; to.y = p.y; } else to = new Vector3(Mathf.Lerp(p.x, goal.x, 0.02f), p.y, goal.z); }   // walk the navmesh route, like a player going round the barriers
                    p = Vector3.MoveTowards(p, to, Time.deltaTime * 3.2f);
                    if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
                    bool back = ((int)((Time.time - walkT) / 3f)) % 4 == 3;
                    P.Teleport(p, back ? 180f : 0f, 0f);
                }
                if (NBFinale.Stage == "attack" && shot < 50) { shot = 50; }
                if (NBFinale.Stage == "attack") { if ((Time.frameCount % 6) == 0 && shot < 58) Grab(Path.Combine(dir, $"street_kill_{shot++ - 50}.jpg")); }
                if (NBFinale.Stage == "tbc" && shot < 60) { shot = 60; yield return new WaitForSeconds(1.6f); Grab(Path.Combine(dir, "street_tbc.jpg")); }
                if (NBFinale.Stage == "credits" && shot < 61) { shot = 61; yield return new WaitForSeconds(4f); Grab(Path.Combine(dir, "street_credits.jpg")); }
                yield return null;
            }
            Debug.Log($"NBHT street end done={NBFinale.Done} attacked={NBStreetFinale.Attacked} stage={NBFinale.Stage} t={Time.time - t0:0.0}");
            rec = false; yield return null;
            Application.Quit();
        }

        float humanStuck; Vector3 lastHumanPos;
        IEnumerator StareOrAway(float sec, Vector3 spot, float awayYaw)
        {
            for (float t = 0; t < sec; t += Time.deltaTime)
            {
                if (NBHunt.Instance.Dead || night.InCutscene) yield break;
                Vector3 head = robot.HeadPos;
                float yaw = Yaw(spot, head), pitch = PitchTo(spot, head);
                if (!float.IsNaN(awayYaw)) { yaw += awayYaw; pitch = 5f; }
                P.Teleport(spot, yaw, pitch);
                yield return null;
            }
        }

        IEnumerator PlayRun()
        {
            Time.captureFramerate = 30;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            float t0 = Time.time;
            Debug.Log($"NBPLAY start t={t0:0.0}");
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            yield return null;
            while (night.InCutscene && Time.time - t0 < 180f) yield return null;
            Debug.Log($"NBPLAY intro_end t={Time.time:0.0}");
            float t1 = Time.time;
            while (Time.time - t1 < 600f && night.State == NBNightManager.GameState.Playing)
            {
                // drift around a little so proximity/steps happen like a real player
                float a = (Time.time - t1) * 0.05f;
                P.Teleport(NBRoom.Clamp(new Vector3(Mathf.Sin(a) * 1.2f, 0f, Mathf.Cos(a * 0.7f) * 1.5f)), (Time.time * 20f) % 360f, 5f);
                yield return null;
            }
            Debug.Log($"NBPLAY end t={Time.time:0.0} state={night.State}");
            Application.Quit();
        }
        /// Normal-play check: after the intro, stand at a few spots and look all four ways, lamp on and off.
        IEnumerator LookAround()
        {
            Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            NBThoughts.Muted = true; NBVoice.Muted = true;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            for (float t = 0; t < 2f; t += Time.deltaTime) yield return null;
            Grab(Path.Combine(dir, "menu_backdrop.jpg"));
            night.BeginFromMenu();
            float w = 0f; yield return null;
            while (night.InCutscene && w < 120f) { w += Time.deltaTime; yield return null; }
            robot.Scripted = true;
            if (NBStorySimple.On && robot.Body != null) { robot.Body.head.localRotation = Quaternion.identity; robot.Body.neck.localRotation = Quaternion.identity; }   // the stills show it awake, facing you
            for (float t = 0; t < 4f; t += Time.deltaTime) yield return null;   // let fear/grade settle like real play
            Grab(Path.Combine(dir, "seat_start.jpg"));
            {
                // film-framing candidates: lamp top-left, note wall, robot right of the desk; and the view toward the door
                Vector3 rh = robot.HeadPos;
                P.EyeOffset = -0.36f;   // seated on the stool, like the film's camera
                var cands = new[] { (new Vector3(-1.15f, 0, 1.75f), rh + new Vector3(-0.45f, -0.1f, 0.55f)), (new Vector3(-1.25f, 0, 1.6f), rh + new Vector3(-0.5f, -0.05f, 0.6f)), (new Vector3(-1.1f, 0, 1.85f), rh + new Vector3(-0.4f, -0.12f, 0.5f)) };
                for (int c = 0; c < cands.Length; c++) { for (int k = 0; k < 10; k++) { AimAt(cands[c].Item1, cands[c].Item2); yield return null; } Grab(Path.Combine(dir, $"film_start{c}.jpg")); }
                for (int k = 0; k < 10; k++) { AimAt(new Vector3(-0.6f, 0, 0.2f), new Vector3(2.5f, 1.1f, -1.95f)); yield return null; }
                Grab(Path.Combine(dir, "door_view.jpg"));
                P.EyeOffset = 0f;
                var views = new (string n, Vector3 f, Vector3 at)[] {
                    ("v_desk", new Vector3(-1.2f, 0, 1.3f), rh + new Vector3(0, -0.2f, 0)),
                    ("v_robot", new Vector3(0.2f, 0, 1.05f), rh),
                    ("v_door", new Vector3(-0.4f, 0, 0.6f), new Vector3(2.5f, 1.1f, -1.95f)),
                    ("v_bench", new Vector3(0.6f, 0, 0.3f), new Vector3(-2.2f, 1.0f, 2.4f)),
                    ("v_fuse", new Vector3(0.4f, 0, 0.2f), new Vector3(2.44f, 1.45f, 0.95f)),
                    ("v_back", new Vector3(0f, 0, 1.6f), new Vector3(0f, 1.1f, -3f)),
                    ("v_deskclose", new Vector3(-0.8f, 0, 1.85f), new Vector3(-0.75f, 0.76f, 2.5f)),
                    ("v_floor", new Vector3(-0.3f, 0, 1.5f), new Vector3(0.1f, 0f, 2.3f)),
                    ("v_west", new Vector3(0.5f, 0, 0.5f), new Vector3(-2.5f, 1.0f, 0.3f)),
                    ("v_east", new Vector3(-0.8f, 0, 0.5f), new Vector3(2.5f, 1.0f, 0.8f)),
                    ("v_south", new Vector3(0f, 0, 1.0f), new Vector3(0f, 0.9f, -3f)) };
                foreach (var v in views) { for (int k = 0; k < 10; k++) { AimAt(v.f, v.at); yield return null; } Grab(Path.Combine(dir, v.n + ".jpg")); }
                // the desk dressing: seated, and from both sides at table height (nothing may float or clip)
                P.EyeOffset = -0.4f;
                var dv = new (string n, Vector3 f, Vector3 at)[] {
                    ("desk_seated", new Vector3(-0.75f, 0, 1.95f), new Vector3(-0.7f, 0.76f, 2.6f)),
                    // the film's main framing: close to the robot, lamp and note wall top-left, robot big on the light/dark border
                    ("v_close_robot", new Vector3(rh.x - 0.55f, 0, rh.z - 1.05f), rh + new Vector3(-0.35f, -0.12f, 0f)),
                    ("v_bench_close", new Vector3(-0.8f, 0, -RoomHalfD() + 1.25f), new Vector3(-0.8f, 0.8f, -RoomHalfD() + 0.3f)),
                    ("desk_side_L", new Vector3(-1.75f, 0, 2.3f), new Vector3(-0.6f, 0.78f, 2.6f)),
                    ("desk_side_R", new Vector3(0.95f, 0, 1.75f), new Vector3(-0.8f, 0.78f, 2.6f)) };
                foreach (var v in dv) { for (int k = 0; k < 10; k++) { AimAt(v.f, v.at); yield return null; } Grab(Path.Combine(dir, v.n + ".jpg")); }
                P.EyeOffset = 0f;
                // 10 s pan across the west shelves, the desk and the east wall, for the shimmer check
                var pd = Path.Combine(dir, "pan"); Directory.CreateDirectory(pd);
                for (int k = 0; k < 10; k++) { AimAt(new Vector3(0.3f, 0, 0.4f), new Vector3(-2.5f, 1.1f, -0.6f)); yield return null; }
                for (int i = 0; i < 300; i++)
                {
                    float a2 = Mathf.Lerp(-115f, 95f, Mathf.SmoothStep(0, 1, i / 299f)) * Mathf.Deg2Rad;   // west -> north (desk) -> east
                    AimAt(new Vector3(0.3f, 0, 0.4f), new Vector3(0.3f + Mathf.Sin(a2) * 3f, 1.1f, 0.4f + Mathf.Cos(a2) * 3f));
                    yield return null;
                    Grab(Path.Combine(pd, $"f{i:0000}.jpg"));
                }
            }
            { var f0 = P.transform.position; P.Teleport(f0, P.transform.eulerAngles.y, 70f); for (int k = 0; k < 10; k++) yield return null; Grab(Path.Combine(dir, "look_down.jpg")); }
            // the seated robot close up from four sides (bug pass: clipping, stretched wires, missing arm/legs)
            {
                Vector3 rc = robot.transform.position; Vector3 rf = robot.transform.forward; rf.y = 0; rf.Normalize(); Vector3 rs = Vector3.Cross(Vector3.up, rf);
                Vector3 head = rc + Vector3.up * 1.0f;
                var views = new[] { rf * 1.4f, rf * 1.0f + rs * 1.0f, -rs * 1.3f, rs * 1.3f };
                for (int v = 0; v < views.Length; v++)
                {
                    Vector3 feet = rc + views[v]; feet.y = 0f;
                    for (int k = 0; k < 10; k++) { AimAt(feet, head - Vector3.up * 0.25f); yield return null; }
                    Grab(Path.Combine(dir, $"robot_{v}.jpg"));
                }
            }
            var spots = new[] { new Vector3(0.3f, 0, 0.6f), new Vector3(-1.2f, 0, -1.0f) };
            string[] dirs = { "N", "E", "S", "W" };
            for (int lamp = 1; lamp >= 0; lamp--)
            {
                night.SetLamp(lamp == 1);
                for (int s = 0; s < spots.Length; s++)
                    for (int d = 0; d < 4; d++)
                    {
                        P.Teleport(NBRoom.Clamp(spots[s]), d * 90f, 8f);
                        for (int k = 0; k < 20; k++) yield return null;
                        Grab(Path.Combine(dir, $"{(lamp == 1 ? "on" : "off")}_{s}_{dirs[d]}.jpg"));
                        Debug.Log($"NBLOOK fear={night.Fear:0.00} lamp={night.LampOn}");
                    }
            }
            Debug.Log("NBLOOK: done");
            Application.Quit();
        }

        IEnumerator Shots()
        {
            Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            NBThoughts.Muted = true; NBVoice.Muted = true;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            var scares = FindFirstObjectByType<NBScares>();
            StartCoroutine(Record());

            // intro cutscene: laptop boot, the slumped robot lifts its head and looks at you
            Begin("intro");
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float w = 0f;
            yield return null;
            while (night.InCutscene && w < 60f) { w += Time.deltaTime; yield return null; }
            End();
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);
            robot.Scripted = true; robot.SnapTo(0);
            yield return null;

            Vector3 rp = robot.transform.position; rp.y = 0f;
            Vector3 f = robot.transform.forward; f.y = 0f; f.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, f);

            // v3: his hands on the laptop
            Vector3 desk0 = P.transform.position;
            Vector3 lap0 = night.laptop != null ? night.laptop.position : desk0 + Vector3.forward;
            typeof(NBNightManager).GetMethod("OpenTerminal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            Begin("typing");
            for (float t = 0; t < 2.5f; t += Time.deltaTime) { AimAt(desk0, lap0); yield return null; }
            End();
            night.ForceCloseTerminal();

            // v3: lights out, trembling hands, the flashlight finds it
            night.CineLamp = 0f;
            var fl0 = NBFlashlight.Instance;
            if (fl0 != null && !fl0.On) { fl0.AddBattery(1f); typeof(NBFlashlight).GetMethod("Toggle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(fl0, null); }
            Vector3 tp = NBRoom.Clamp(rp + f * 2.2f + side * 0.4f);
            Begin("torch_robot");
            for (float t = 0; t < 3.2f; t += Time.deltaTime)
            {
                Vector3 look = Vector3.Lerp(robot.transform.position + side * 0.9f + Vector3.up * 0.6f, robot.HeadPos, Mathf.SmoothStep(0, 1, t / 1.6f));
                AimAt(tp, look);
                if (t > 0.5f) night.Spike(0.3f);
                yield return null;
            }
            End();
            if (fl0 != null && fl0.On) fl0.ForceOff();

            // v3: total dark, its eyes light up
            var eyeLight = new GameObject("TeaserEyeLight").AddComponent<Light>(); eyeLight.type = LightType.Point; eyeLight.color = new Color(1f, 0.08f, 0.04f); eyeLight.range = 1.4f; eyeLight.intensity = 0f;
            var em = new Material(Shader.Find("Universal Render Pipeline/Lit")); em.SetColor("_BaseColor", Color.black); em.EnableKeyword("_EMISSION");
            var eL = GameObject.CreatePrimitive(PrimitiveType.Sphere); var eR = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            foreach (var e0 in new[] { eL, eR }) { Destroy(e0.GetComponent<Collider>()); e0.GetComponent<Renderer>().sharedMaterial = em; e0.transform.localScale = Vector3.one * 0.02f; }
            Vector3 ep = NBRoom.Clamp(rp + f * 1.5f);
            var rb = robot.Body;
            Begin("eyes");
            for (float t = 0; t < 3.2f; t += Time.deltaTime)
            {
                AimAt(ep, robot.HeadPos);
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - 1.0f) / 0.5f));
                if (t > 2.6f && Random.value < 0.35f) k = 0f;
                eL.transform.position = rb.eyeL.position + rb.eyeL.forward * 0.03f;
                eR.transform.position = rb.eyeR.position + rb.eyeR.forward * 0.03f;
                em.SetColor("_EmissionColor", new Color(1f, 0.1f, 0.05f) * 6f * k);
                eyeLight.transform.position = (rb.eyeL.position + rb.eyeR.position) * 0.5f + rb.head.forward * 0.15f;
                eyeLight.intensity = 1.8f * k;
                yield return null;
            }
            End();
            Destroy(eL); Destroy(eR); Destroy(eyeLight.gameObject);
            night.CineLamp = -1f;

            // push-in on the seated robot
            Begin("pushin");
            Vector3 a0 = NBRoom.Clamp(rp + f * 3.2f + side * 0.9f), a1 = NBRoom.Clamp(rp + f * 2.2f + side * 0.3f);
            for (float t = 0f; t < 4f; t += Time.deltaTime) { Aim(Vector3.Lerp(a0, a1, Mathf.SmoothStep(0, 1, t / 4f))); if (t > 2.6f && t - Time.deltaTime <= 2.6f) night.ForceBlackout(0.3f); yield return null; }
            End();

            // extreme close-up, twitch
            Begin("ecu_twitch");
            Vector3 e = NBRoom.Clamp(rp + f * 0.95f + side * 0.15f);
            NBRobotSkin.TryPlay(robot, "Idle_Twitch", 2.6f, true);
            robot.PlayServo(0.8f);
            yield return Hold(e, 2.8f, -0.12f);
            End();

            // owl turn while you watch
            Begin("owl");
            Vector3 o = NBRoom.Clamp(rp + f * 1.7f - side * 0.2f);
            Aim(o); robot.Scripted = false;
            yield return null;
            bool owl = scares != null && scares.Play("owl");
            Debug.Log("NBTEASER: owl " + owl);
            yield return Hold(o, 5.5f);
            robot.Scripted = true;
            End();

            // awakening cutscene
            Begin("awaken");
            Vector3 b = NBRoom.Clamp(rp + f * 2.1f);
            P.Teleport(b, Yaw(b, rp), 10f);
            var cine = FindFirstObjectByType<NBCinematics>();
            if (cine != null) yield return cine.Awakening();
            robot.Scripted = true;
            End();

            // the chair is empty
            robot.SnapTo(Mathf.Min(2, robot.posePoints.Length - 1)); robot.Scripted = true;
            Begin("empty");
            Vector3 c0 = NBRoom.Clamp(rp + f * 2.4f);
            Vector3 chairHead = rp + Vector3.up * 1.2f;
            for (float t = 0f; t < 2.2f; t += Time.deltaTime) { AimAt(c0, chairHead); if (t > 1.2f && t - Time.deltaTime <= 1.2f) night.ForceBlackout(0.15f); yield return null; }
            End();

            // ... it's right behind you: whip pan from the laptop
            robot.SnapTo(robot.posePoints.Length - 1); robot.Scripted = true;
            yield return robot.AnimatePose(NBPose.Stand, 0.05f, false);
            Begin("behind");
            Vector3 desk = P.transform.position;
            if (night.laptopScreen != null) { desk = night.laptopScreen.position - night.laptopScreen.forward * 0.75f; desk.y = 0f; desk = NBRoom.Clamp(desk); }
            Vector3 lap = night.laptopScreen != null ? night.laptopScreen.position : desk + Vector3.forward;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime) { AimAt(desk, lap); yield return null; }
            float y0 = Yaw(desk, lap), y1 = Yaw(desk, robot.HeadPos);
            for (float t = 0f; t < 0.3f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.3f);
                P.Teleport(desk, Mathf.LerpAngle(y0, y1, k), Mathf.Lerp(12f, PitchTo(desk, robot.HeadPos), k));
                yield return null;
            }
            night.Spike(1f); robot.PlayGlitch(0.8f);
            NBRobotSkin.TryPlay(robot, "Idle_Twitch", 2f, true);
            yield return Hold(desk, 2f);
            End();

            // head snap, close
            robot.SnapTo(0); robot.Scripted = true;
            yield return robot.AnimatePose(NBPose.Stand, 0.05f, false);
            Begin("headsnap");
            Vector3 h = NBRoom.Clamp(rp + f * 1.3f + side * 0.2f);
            yield return Hold(h, 0.5f);
            NBRobotSkin.TryPlay(robot, "Head_Snap180", 2.2f, true);
            robot.PlayServo(1f); night.Spike(0.6f);
            yield return Hold(h, 2.2f);
            End();

            // lights out, flashlight: it crawls at you
            Vector3 far = NBRoom.Clamp(rp + f * 0.3f);
            robot.transform.position = far;
            Vector3 cc = NBRoom.Clamp(rp + f * 3.6f - side * 0.3f);
            night.CineLamp = 0f; night.PlayBuzz();
            var fl = NBFlashlight.Instance;
            if (fl != null && !fl.On) { fl.AddBattery(1f); typeof(NBFlashlight).GetMethod("Toggle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(fl, null); }
            Begin("crawl");
            bool close = false;
            StartCoroutine(WalkCrawl(cc, true, 1.4f, () => close = true));
            for (float t = 0f; t < 5f && !close; t += Time.deltaTime) { Aim(cc, 0f); yield return null; }
            End();
            robot.StopAllCoroutines(); NBRobotSkin.TryStop(robot);
            if (fl != null && fl.On) fl.ForceOff();
            night.CineLamp = -1f;

            // flicker: it walks at you, then the lunge
            robot.SnapTo(Mathf.Min(1, robot.posePoints.Length - 1)); robot.Scripted = true;
            yield return robot.AnimatePose(NBPose.Stand, 0.05f, false);
            Vector3 d = NBRoom.Clamp(rp + f * 3.2f - side * 0.3f);
            robot.transform.position = NBRoom.Clamp(rp + f * 0.2f);
            Begin("stalk");
            close = false;
            StartCoroutine(WalkCrawl(d, false, 1.1f, () => close = true));
            float nf = 0.5f;
            for (float t = 0f; t < 6f && !close; t += Time.deltaTime)
            {
                Aim(d);
                if (t > nf) { night.ForceBlackout(Random.Range(0.06f, 0.18f)); nf += Random.Range(0.4f, 0.9f); }
                yield return null;
            }
            End();
            Begin("lunge");
            robot.Scripted = false;
            robot.StartAttack();
            yield return new WaitForSeconds(1.6f);
            End();

            rec = false;
            yield return null;
            WriteWav(Path.Combine(dir, "audio.wav"));
            Debug.Log($"NBTEASER: done frames={frame} audio={audio.Count}");
            Application.Quit();
        }

        /// Real gameplay from the player camera, voices on: the opening scene, the flashlight dying, a noise behind.
        IEnumerator Clip()
        {
            Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            StartCoroutine(Record());
            Begin("intro");
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            yield return null;
            float w = 0f;
            while (night.InCutscene && w < 90f) { w += Time.deltaTime; yield return null; }
            End();
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);
            yield return new WaitForSeconds(4.5f);   // his spoken intro lines

            // the flashlight: robot out of its chair, lamp off
            robot.Scripted = true; robot.SnapTo(2);
            night.CineLamp = 0f;
            var fl = NBFlashlight.Instance;
            if (fl != null) { fl.AddBattery(1f); fl.ForceOn(); }
            Vector3 stand = P.transform.position;
            Begin("torch_look");
            for (float t = 0; t < 2.2f; t += Time.deltaTime) { AimAt(stand, Vector3.Lerp(robot.transform.position + Vector3.up * 0.4f + robot.transform.right * 1.2f, robot.HeadPos, t / 2.2f)); yield return null; }
            End();
            Begin("torch_short");
            yield return NBMoments.Instance.TorchShortRun(false);
            End();
            yield return new WaitForSeconds(1f);

            // noise behind
            robot.SnapTo(0); robot.Scripted = true;
            Begin("noise_behind");
            yield return NBMoments.Instance.NoiseBehindRun();
            End();
            night.CineLamp = -1f;
            yield return new WaitForSeconds(0.8f);

            rec = false;
            yield return null;
            WriteWav(Path.Combine(dir, "audio.wav"));
            Debug.Log($"NBTEASER: done frames={frame} audio={audio.Count}");
            Application.Quit();
        }

        IEnumerator EngShots()
        {
            Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            NBThoughts.Muted = true;
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float w = 0f; yield return null;
            while (night.InCutscene && w < 60f) { w += Time.deltaTime; yield return null; }
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);
            robot.Scripted = true; robot.SnapTo(0);
            var eng = NBEngineer.Instance;
            Debug.Log("NBENG: engineer " + (eng != null));
            Vector3 desk = P.transform.position;
            Vector3 lap = night.laptop != null ? night.laptop.position : desk + Vector3.forward;

            // first person: forward with the flashlight
            AimAt(desk, robot.HeadPos);
            var fl = NBFlashlight.Instance;
            if (fl != null && !fl.On) { fl.AddBattery(1f); typeof(NBFlashlight).GetMethod("Toggle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(fl, null); }
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { AimAt(desk, robot.HeadPos); yield return null; }
            Shot2("engineer_fp_flashlight");
            // looking down at himself
            for (float t = 0; t < 0.8f; t += Time.deltaTime) { P.Teleport(desk, P.transform.eulerAngles.y, 62f); yield return null; }
            Shot2("engineer_fp_down");
            if (fl != null && fl.On) fl.ForceOff();
            // typing on the laptop
            typeof(NBNightManager).GetMethod("OpenTerminal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            for (float t = 0; t < 1.2f; t += Time.deltaTime) { AimAt(desk, lap); yield return null; }
            Shot2("engineer_fp_typing");
            night.ForceCloseTerminal();
            // flinch
            for (float t = 0; t < 0.6f; t += Time.deltaTime) { AimAt(desk, robot.HeadPos); yield return null; }
            night.Spike(1f);
            for (float t = 0; t < 0.3f; t += Time.deltaTime) { AimAt(desk, robot.HeadPos); yield return null; }
            Shot2("engineer_fp_flinch");
            yield return new WaitForSeconds(1.2f);

            // reaching for the lamp
            Vector3 lampP = lap + Vector3.right * 0.35f + Vector3.up * 0.05f;
            for (float t = 0; t < 0.5f; t += Time.deltaTime) { AimAt(desk, lampP); yield return null; }
            eng.Reach(lampP);
            for (float t = 0; t < 0.27f; t += Time.deltaTime) { AimAt(desk, lampP); yield return null; }
            Shot2("engineer_fp_reach");
            // flashlight, looking at the robot from close
            if (fl != null && !fl.On) typeof(NBFlashlight).GetMethod("Toggle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(fl, null);
            night.CineLamp = 0f;
            Vector3 rp2 = robot.transform.position + robot.transform.forward * 1.6f; rp2.y = 0f;
            for (float t = 0; t < 1.0f; t += Time.deltaTime) { AimAt(rp2, robot.HeadPos); yield return null; }
            Shot2("engineer_fp_dark_flashlight");
            Debug.Log("NBENG: done");
            Application.Quit();
        }

        void Shot2(string n)
        {
            Grab(Path.Combine(dir, n + ".png"));
            Debug.Log("NBENG: shot " + n);
        }

        IEnumerator WalkCrawl(Vector3 cam, bool crawl, float speed, System.Action onClose)
        {
            yield return NBRobotAnims.Instance.WalkTo(cam, speed, crawl, () => { var r = robot.transform.position; r.y = 0; return Vector3.Distance(r, cam) < (crawl ? 1.0f : 1.25f); });
            onClose();
        }

        static float RoomHalfD() => 3f;
        void AimAt(Vector3 feet, Vector3 point) { P.Teleport(feet, Yaw(feet, point), PitchTo(feet, point)); }

        static float PitchTo(Vector3 feet, Vector3 point)
        {
            Vector3 dlt = point - (feet + Vector3.up * 1.62f);
            return -Mathf.Atan2(dlt.y, new Vector2(dlt.x, dlt.z).magnitude) * Mathf.Rad2Deg;
        }

        IEnumerator Hold(Vector3 at, float s, float drop) { for (float t = 0f; t < s; t += Time.deltaTime) { Aim(at, drop); yield return null; } }

        void Aim(Vector3 feet, float drop)
        {
            // lower the camera by 'drop' metres for low, close shots
            Vector3 head = robot.HeadPos + Vector3.up * drop;
            P.Teleport(feet, Yaw(feet, head), PitchTo(feet, head));
        }

        IEnumerator Walk(Vector3 cam, System.Action onClose)
        {
            var anims = NBRobotAnims.Instance;
            var target = cam;
            yield return anims.WalkTo(target, 1.0f, false, () => { var r = robot.transform.position; r.y = 0; return Vector3.Distance(r, cam) < 1.25f; });
            onClose();
        }

        IEnumerator Hold(Vector3 at, float s) { for (float t = 0f; t < s; t += Time.deltaTime) { Aim(at); yield return null; } }

        void Aim(Vector3 feet)
        {
            Vector3 head = robot.HeadPos;
            Vector3 eye = feet + Vector3.up * 1.62f;
            Vector3 dlt = head - eye;
            float pitch = -Mathf.Atan2(dlt.y, new Vector2(dlt.x, dlt.z).magnitude) * Mathf.Rad2Deg;
            P.Teleport(feet, Yaw(feet, head), pitch);
        }

        static float Yaw(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        IEnumerator Record()
        {
            var cla = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(cla, "-nbBench") >= 0 || System.Array.IndexOf(cla, "-nbShots") >= 0) yield break;   // stills/benchmarks: no per-frame JPG + audio capture
            rec = true;
            AudioRenderer.Start();
            while (rec)
            {
                yield return new WaitForEndOfFrame();
                int n = AudioRenderer.GetSampleCountForCaptureFrame();
                int ch = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
                if (n > 0)
                {
                    var buf = new NativeArray<float>(n * ch, Allocator.Temp);
                    AudioRenderer.Render(buf);
                    for (int i = 0; i < buf.Length; i++) audio.Add(buf[i]);
                    buf.Dispose();
                }
                // log on-screen text with its frame, so the edit can burn subtitles in (the HUD isn't captured)
                string sub = null;
                if (night != null && night.cine != null && !string.IsNullOrEmpty(night.cine.Subtitle)) sub = night.cine.Subtitle;
                else if (NBThoughts.Instance != null && NBThoughts.Instance.SubtitleAlpha > 0.5f) sub = NBThoughts.Instance.Subtitle;
                if (sub != lastSub) { Debug.Log($"NBSUB {frame} {sub}"); lastSub = sub; }
                if (frame % 600 == 0) Debug.Log($"NBREC {frame} ts={Time.timeScale} t={Time.time:0.0} rt={Time.realtimeSinceStartup:0.0} paused={NBMenu.Paused}");
                if (story && night != null && night.cine != null)
                {
                    string h = night.cine.HudDump();
                    if (h != lastHud) { Debug.Log($"NBHUD {frame} {h}"); lastHud = h; }
                    if (NBStorySimple.Beat != lastBeat) { Debug.Log($"NBBEAT {frame} {NBStorySimple.Beat}"); lastBeat = NBStorySimple.Beat; }
                }
                Grab(Path.Combine(dir, $"f{frame++:D5}.jpg"));
            }
            AudioRenderer.Stop();
        }

        void Grab(string path)
        {
            if (P == null) P = FindFirstObjectByType<NBPlayer>();
            if (P == null || P.cam == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cam = P.cam;
            if (rt == null) { rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); }
            var prev = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(path, path.EndsWith(".png") ? tex.EncodeToPNG() : tex.EncodeToJPG(92));
        }

        void WriteWav(string path)
        {
            int ch = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2, sr = AudioSettings.outputSampleRate;
            using (var bw = new BinaryWriter(File.Create(path)))
            {
                int bytes = audio.Count * 2;
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + bytes);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)ch);
                bw.Write(sr); bw.Write(sr * ch * 2); bw.Write((short)(ch * 2)); bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(bytes);
                foreach (var s in audio) bw.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32767f));
            }
        }
    }
}
