using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Pacing for the simple story: fetch tasks that take you away from the robot, small wrong things that happen
    /// while you're not looking (each once), slow beats, the laptop clock for the watch phase.
    public partial class NBCinematics
    {
        // ---------------- the laptop clock (watch phase) ----------------
        string clock;
        GUIStyle sClock;

        void DrawClock(float W, float H, float k)
        {
            if (string.IsNullOrEmpty(clock)) return;
            if (sClock == null) sClock = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight };
            sClock.fontSize = Mathf.RoundToInt(26 * k);
            float m = Mathf.Max(W, H) * 0.03f;
            Shadow(new Rect(W - m - 300 * k, m, 300 * k, 36 * k), clock, sClock, new Color(0.75f, 0.95f, 0.8f, 0.85f));
        }

        // ---------------- props the story places ----------------
        static readonly Vector3 BenchTop = new Vector3(-0.8f, 0.79f, -2.62f);      // the photoscan bench under the pegboard
        static readonly Vector3 ShelfBox = new Vector3(-2.02f, 1.03f, 0.55f);      // west shelving, middle shelf
        static readonly Vector3 FoldTop = new Vector3(1.22f, 0.755f, -0.55f);      // the white folding table
        static readonly Vector3 Socket = new Vector3(0.25f, 0.95f, 2.985f);        // wall socket on the note wall just above the desk, like the film

        /// Drops a story prop so its lowest point rests on whatever is under it (the coded spots are only approximate).
        public static void SnapDown(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var hits = Physics.RaycastAll(new Vector3(b.center.x, b.max.y + 0.4f, b.center.z), Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (x, y) => x.distance.CompareTo(y.distance));
            foreach (var h in hits)
            {
                if (h.transform.IsChildOf(g.transform)) continue;
                if (h.point.y > b.min.y + 0.35f) continue;   // something above it (a shelf over it): look further down
                g.transform.position += Vector3.up * (h.point.y - b.min.y + 0.001f);
                return;
            }
        }

        /// Slides a prop out of any wall it pokes into (box of its renderers vs big static colliders), sideways only.
        public static void PushOut(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var tmp = new GameObject("PushProbe"); var bc = tmp.AddComponent<BoxCollider>(); tmp.transform.position = b.center; bc.size = b.size;
            Physics.SyncTransforms();
            Vector3 total = Vector3.zero;
            foreach (var c in Physics.OverlapBox(b.center, b.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c == bc || c.transform.IsChildOf(g.transform)) continue;
                var cs = c.bounds.size; int big = (cs.x > 1.4f ? 1 : 0) + (cs.y > 1.4f ? 1 : 0) + (cs.z > 1.4f ? 1 : 0); if (big < 2) continue;
                if (Physics.ComputePenetration(bc, tmp.transform.position, Quaternion.identity, c, c.transform.position, c.transform.rotation, out var dir, out var dist))
                {
                    if (Mathf.Abs(dir.y) > 0.7f) continue;   // floors and table tops are SnapDown's job
                    dir.y = 0f; Vector3 mv = dir.normalized * (dist + 0.004f);
                    tmp.transform.position += mv; total += mv;
                }
            }
            Destroy(tmp);
            if (total.sqrMagnitude > 0f) { g.transform.position += total; Debug.Log($"NB pushout {g.name} {total.magnitude * 100f:0.0}cm"); }
        }

        GameObject MakeCable(Vector3 at)
        {
            var root = new GameObject("PowerCable");
            root.transform.position = at;
            var black = NBMat.Lit(new Color(0.03f, 0.03f, 0.033f), 0f, 0.3f);
            for (int i = 0; i < 3; i++)
            {
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(ring.GetComponent<Collider>());
                ring.transform.SetParent(root.transform, false);
                ring.transform.localPosition = new Vector3(i * 0.012f, 0.008f + i * 0.006f, i * 0.01f);
                ring.transform.localScale = new Vector3(0.2f - i * 0.015f, 0.004f, 0.2f - i * 0.015f);
                ring.GetComponent<Renderer>().sharedMaterial = black;
            }
            var plug = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(plug.GetComponent<Collider>());
            plug.transform.SetParent(root.transform, false);
            plug.transform.localPosition = new Vector3(0.11f, 0.02f, 0.02f); plug.transform.localScale = new Vector3(0.05f, 0.03f, 0.035f);
            plug.GetComponent<Renderer>().sharedMaterial = black;
            SnapDown(root);
            return root;
        }

        GameObject MakeSocket()
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(s.GetComponent<Collider>()); s.name = "WallSocket";
            s.transform.position = Socket; s.transform.localScale = new Vector3(0.08f, 0.08f, 0.015f);
            s.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.62f, 0.61f, 0.58f), 0f, 0.25f);
            // flush on the wall: find the wall behind it
            if (Physics.Raycast(Socket - Vector3.forward * 0.4f, Vector3.forward, out var wh, 1f, ~0, QueryTriggerInteraction.Ignore)) s.transform.position = wh.point - Vector3.forward * 0.0075f;
            return s;
        }

        GameObject MakeLensBox(out GameObject lens)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = "LensBox";   // keeps its collider: the lens sits on it
            box.transform.position = ShelfBox + Vector3.up * 0.04f; box.transform.localScale = new Vector3(0.12f, 0.08f, 0.1f);
            box.transform.rotation = Quaternion.Euler(0, 17f, 0);
            box.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.42f, 0.32f, 0.2f), 0f, 0.05f);   // cardboard
            SnapDown(box);
            // masking-tape label, so you know which box: "KO'Z / UNIT-7"
            var tape = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(tape.GetComponent<Collider>()); tape.name = "LensBoxTape";
            tape.transform.SetParent(box.transform, false); tape.transform.localPosition = new Vector3(0, 0.1f, -0.505f); tape.transform.localScale = new Vector3(0.8f, 0.45f, 1f);
            tape.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.78f, 0.72f, 0.55f), 0f, 0.1f);
            var lg = new GameObject("LensBoxLabel"); lg.transform.SetParent(box.transform, false);
            lg.transform.localPosition = new Vector3(0, 0.1f, -0.51f); lg.transform.localScale = new Vector3(0.012f / 0.12f, 0.012f / 0.08f, 1f) * 0.9f;
            var ltm = lg.AddComponent<TextMesh>(); ltm.text = "KO'Z\nUNIT-7"; ltm.fontSize = 40; ltm.anchor = TextAnchor.MiddleCenter; ltm.alignment = TextAlignment.Center; ltm.color = new Color(0.12f, 0.1f, 0.08f);
            ltm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); lg.GetComponent<MeshRenderer>().sharedMaterial = ltm.font.material;
            // a small work light over that shelf
            var sl = new GameObject("LensShelfLight").AddComponent<Light>(); sl.type = LightType.Spot; sl.color = new Color(1f, 0.85f, 0.65f);
            sl.intensity = 1.6f; sl.range = 1.6f; sl.spotAngle = 70f; sl.shadows = LightShadows.None;
            sl.transform.position = box.transform.position + Vector3.up * 0.45f + Vector3.left * 0.0f; sl.transform.rotation = Quaternion.LookRotation(Vector3.down);
            float topY = box.GetComponent<Renderer>().bounds.max.y;
            lens = Prop("LensModule", PrimitiveType.Cylinder, new Vector3(box.transform.position.x, topY + 0.012f, box.transform.position.z), new Vector3(0.045f, 0.012f, 0.045f), new Color(0.08f, 0.08f, 0.09f), 0.3f, 0.6f);
            var glass = Prop("Glass", PrimitiveType.Sphere, lens.transform.position + Vector3.up * 0.012f, new Vector3(0.03f, 0.012f, 0.03f), new Color(0.02f, 0.03f, 0.05f), 0.9f);
            glass.transform.SetParent(lens.transform, true);
            return box;
        }

        /// Walk somewhere and pick something up: objective line, the E prompt, a clank.
        IEnumerator Fetch(string objKey, System.Func<Vector3> at, string actKey, GameObject hide = null, float range = 1.6f)
        {
            objective = NBLoc.T(objKey);
            yield return WaitUse(at, range, actKey, 0.8f);
            NBStingers.Instance?.Ui(NBStingers.Instance.clank, 0.3f);
            if (hide != null) hide.SetActive(false);
            yield return new WaitForSeconds(0.3f);
        }

        // ---------------- unease while you're away (each thing happens once) ----------------
        bool uneaseOn;
        readonly HashSet<string> uneaseDone = new HashSet<string>();
        AudioSource unseenTaps;

        IEnumerator Unease()
        {
            float away = 0f, since = 12f;
            while (true)
            {
                yield return null;
                if (!uneaseOn || night.InCutscene || robot == null) { away = 0f; continue; }
                float dt = Time.deltaTime; since += dt;
                bool seen = robot.IsSeenByPlayer();
                away = seen ? 0f : away + dt;
                if (unseenTaps != null && seen) { Destroy(unseenTaps.gameObject); unseenTaps = null; }   // the tapping stops the moment you look
                if (away < (NBStorySimple.Auto ? 2.5f : 4f) || since < (NBStorySimple.Auto ? 9f : 18f)) continue;
                string ev = NextUnease();
                if (ev == null) continue;
                uneaseDone.Add(ev); since = 0f;
                Debug.Log("NBUNEASE " + ev);
                switch (ev)
                {
                    case "head":
                        if (!headFollow) StartCoroutine(HeadTo(Quaternion.Euler(14f, Random.value < 0.5f ? 32f : -32f, 6f), 0.01f, false));
                        break;
                    case "typed":
                        NBRobotTyper.Type(NBLoc.T("u_where")); night.PlayBeep();
                        break;
                    case "drop":
                        StartCoroutine(DropTool());
                        break;
                    case "creak":
                        Sfx(NBAudio.Servo(), robot.transform.position + Vector3.up * 0.4f, 0.32f, 0.45f, 2f);
                        break;
                    case "lamp":
                        StartCoroutine(LampDip());
                        break;
                    case "whine":
                        Sfx(NBAudio.Servo(), player.cam.transform.position - player.cam.transform.forward * 1.4f, 1.7f, 0.18f, 2f);
                        break;
                    case "taps":
                        if (robot.Body.kneeL != null)
                        {
                            unseenTaps = new GameObject("UnseenTaps").AddComponent<AudioSource>();
                            unseenTaps.transform.position = robot.Body.kneeL.position; unseenTaps.spatialBlend = 1f;
                            unseenTaps.clip = NBAudio.FingerTaps(); unseenTaps.loop = true; unseenTaps.volume = 0.55f; unseenTaps.Play();
                        }
                        break;
                }
            }
        }

        bool armOn;
        string NextUnease()
        {
            var order = new[] { "creak", "head", "typed", "drop", "lamp", "taps", "whine" };
            foreach (var e in order)
            {
                if (uneaseDone.Contains(e)) continue;
                if (e == "head" && headFollow) { uneaseDone.Add(e); continue; }
                if (e == "taps" && !armOn) continue;
                return e;
            }
            return null;
        }

        void Sfx(AudioClip c, Vector3 at, float pitch, float vol, float life)
        {
            var a = new GameObject("Sfx").AddComponent<AudioSource>(); a.transform.position = at;
            a.clip = c; a.pitch = pitch; a.volume = vol; a.spatialBlend = 1f; a.Play(); Destroy(a.gameObject, life);
        }

        IEnumerator LampDip()
        {
            night.CineLamp = 0f; Sfx(NBAudio.Buzz(), night.laptop.position + Vector3.up * 0.5f, 1f, 0.25f, 1f);
            yield return new WaitForSeconds(0.18f);
            night.CineLamp = 1f; yield return new WaitForSeconds(0.12f);
            night.CineLamp = 0f; yield return new WaitForSeconds(0.5f);
            night.CineLamp = -1f;
        }

        IEnumerator DropTool()
        {
            var g = GameObject.Find("Screwdrivers") ?? GameObject.Find("DeskPliers");
            if (g == null) yield break;
            Vector3 p0 = g.transform.position; Quaternion r0 = g.transform.rotation;
            Vector3 p1 = p0 + new Vector3(0.05f, 0f, -0.32f); p1.y = 0.01f;
            float v = 0f, y = p0.y;
            // slides off the edge, falls, bounces once
            for (float t = 0; t < 0.25f; t += Time.deltaTime) { g.transform.position = Vector3.Lerp(p0, new Vector3(p1.x, p0.y, p0.z - 0.2f), t / 0.25f); yield return null; }
            Vector3 xz = g.transform.position;
            while (y > p1.y) { v += 9.8f * Time.deltaTime; y -= v * Time.deltaTime; g.transform.position = new Vector3(xz.x, Mathf.Max(y, p1.y), Mathf.Lerp(xz.z, p1.z, 1f - (y - p1.y) / (p0.y - p1.y))); g.transform.rotation = r0 * Quaternion.Euler(0, 0, (p0.y - y) * 160f); yield return null; }
            Click(g.transform.position, 0.9f, 1.3f);
            NBStingers.Instance?.Ui(NBStingers.Instance.clank, 0.35f);
            yield return new WaitForSeconds(0.12f);
            Click(g.transform.position, 0.4f, 1.6f);
        }

        // ---------------- slow beats ----------------
        /// After power-on: the boot. Lines crawl on the laptop, then nothing at all for a long while.
        IEnumerator Boot()
        {
            string[] lines = { "unit-7 yuklanmoqda ... ok", "motor shina: 23/23", "neyron yadro: yuklanmoqda", "neyron yadro: 41%", "neyron yadro: 100%" };
            var term = NBLaptopTerm.Ensure(night);
            foreach (var l in lines)
            {
                yield return term.Out(l);
                Click(night.laptop.position, 0.15f, 2.2f);
                yield return new WaitForSeconds(Random.Range(1.6f, 2.6f));
                if (Random.value < 0.6f) robot.PlayServo(0.12f);
            }
            Subtitle = null;
            term.Awake_ = true;
            yield return new WaitForSeconds(6f);   // silence: the fan, the lamp
        }

        /// After the eye: the laptop shows what the eye sees. It's you, from where it sits.
        IEnumerator EyeFeed(Vector3 lapView)
        {
            objective = NBLoc.T("obj_check");
            night.PlayBeep();
            yield return WaitUse(() => lapView, 1.5f, "act_check", 0.8f);
            BeginSimple();
            player.FocusOn(night.laptopScreen != null ? night.laptopScreen : night.laptop);
            yield return new WaitForSeconds(0.8f);
            { var term = NBLaptopTerm.Ensure(night); player.Zoom = 0.45f; yield return term.Run("ko'z.kalibrlash", NBStorySimple.Auto); yield return term.Out("ko'z: kalibrlash ... jonli tasvir"); player.Zoom = 0f; term.Show(false); }
            var rend = night.ScreenRenderer;
            var camGo = new GameObject("EyeFeedCam"); var cam = camGo.AddComponent<Camera>();
            var rt = new RenderTexture(320, 180, 16); cam.targetTexture = rt; cam.fieldOfView = 70f; cam.nearClipPlane = 0.05f;
            Material sm = rend != null ? rend.material : null;
            Texture oldBase = sm != null && sm.HasProperty("_BaseMap") ? sm.GetTexture("_BaseMap") : null;
            Texture oldEm = sm != null && sm.HasProperty("_EmissionMap") ? sm.GetTexture("_EmissionMap") : null;
            Click(night.laptop.position, 0.3f, 1.8f);
            for (float t = 0; t < 5.5f; t += Time.deltaTime)
            {
                camGo.transform.position = EyePos + robot.transform.forward * 0.03f;
                camGo.transform.rotation = Quaternion.LookRotation(player.cam.transform.position - EyePos, Vector3.up);
                if (sm != null) { sm.SetTexture("_BaseMap", rt); if (sm.HasProperty("_EmissionMap")) { sm.SetTexture("_EmissionMap", rt); sm.EnableKeyword("_EMISSION"); } }
                if (t > 3.4f && t - Time.deltaTime <= 3.4f) { robot.PlayGlitch(0.4f); NBRobotTyper.Type(NBLoc.T("u_watch")); }
                yield return null;
            }
            if (sm != null) { sm.SetTexture("_BaseMap", oldBase); if (sm.HasProperty("_EmissionMap")) sm.SetTexture("_EmissionMap", oldEm); }
            cam.targetTexture = null; Destroy(camGo); rt.Release();
            NBLaptopTerm.Ensure(night).Show(true);
            player.ClearFocus();
            EndSimple();
            yield return new WaitForSeconds(1f);
        }

        /// After the arm: you tap the desk, it taps back the same number of times.
        IEnumerator TapRhythm(Vector3 deskSpot)
        {
            objective = NBLoc.T("obj_tap");
            for (int round = 0; round < 2; round++)
            {
                int taps = 0; float last = -1f, t = 0f;
                prompt = null;
                while (true)
                {
                    t += Time.deltaTime;
                    Vector3 c = player.cam.transform.position, d = deskSpot - c;
                    bool near = d.magnitude < 1.6f;
                    prompt = near ? NBLoc.T("act_tap") : null;
                    bool press = NBStorySimple.Auto ? (t > 1.2f && taps < 3 + round && t - last > 0.45f) : (near && NBInputX.Pressed(NBAct.Interact));
                    if (NBStorySimple.Auto && t < 0.2f) yield return AutoUse(() => deskSpot, 1.6f, "act_tap");
                    if (press) { taps++; last = t; Click(deskSpot, 0.7f, 0.85f); player.Shake(0.02f); }
                    if (taps > 0 && t - last > 1.4f) break;
                    yield return null;
                }
                prompt = null;
                yield return new WaitForSeconds(0.9f);
                // it answers: the same count, a little slower, then (second round) one more
                int answer = round == 0 ? taps : taps + 1;
                for (int i = 0; i < answer; i++)
                {
                    Vector3 k = robot.Body.kneeL != null ? robot.Body.kneeL.position : robot.transform.position + Vector3.up * 0.5f;
                    Click(k, 0.6f, 1.05f);
                    if (robot.Body.fingers.Count > 0) StartCoroutine(FingerFlick());
                    yield return new WaitForSeconds(0.5f);
                }
                yield return new WaitForSeconds(1.5f);
            }
            prompt = null;
        }

        IEnumerator FingerFlick()
        {
            var b = robot.Body;
            for (float t = 0; t < 0.3f; t += Time.deltaTime)
            {
                float tap = Mathf.Sin(t / 0.3f * Mathf.PI) * 28f;
                for (int i = 0; i < b.fingers.Count; i += 2) b.fingers[i].localRotation = Quaternion.Euler(-(b.FingerCurl + tap), 0, 0);
                yield return null;
            }
        }

        // ---------------- the watch: 02:00 -> 04:00 on the laptop clock ----------------
        /// Minutes of play for the two hours. Terminal lines now and then, the lamp unsure, it gets bolder.
        IEnumerator WatchUntilFour()
        {
            float len = 270f, t = 0f, nextLine = 55f, nextFlick = 35f;
            int line = 0, stage = 0; float unseen = 0f, sinceStage = 0f; bool saidNotLike = false;
            string[] lines = { "w1", "w2", "w3", "w4" };
            Vector3 awayA = new Vector3(2.4f, 1.3f, -0.6f), awayB = new Vector3(-2.4f, 1.4f, 0.4f);
            if (NBStorySimple.Auto) player.InputLocked = true;
            while (t < len)
            {
                float dt = Time.deltaTime; t += dt; sinceStage += dt;
                int mins = 120 + Mathf.FloorToInt(t / len * 120f);
                clock = string.Format("{0:00}:{1:00}", mins / 60, mins % 60);
                if (NBStorySimple.Auto) { float cyc = Mathf.Repeat(t, 13f); Look(cyc < 4f ? EyePos : (stage % 2 == 0 ? awayA : awayB), 2.2f); }
                if (t > nextLine && line < lines.Length) { NBRobotTyper.Type(NBLoc.T(lines[line++])); night.PlayBeep(); nextLine = t + Random.Range(60f, 80f); }
                if (t > nextFlick) { StartCoroutine(LampDip()); nextFlick = t + Random.Range(40f, 70f); }
                bool seen = robot.IsSeenByPlayer();
                unseen = seen ? 0f : unseen + dt;
                // bolder as the night goes on: it needs less time unwatched before it moves again
                float need = Mathf.Lerp(45f, 18f, t / len);
                if (!seen && unseen > 1.2f && sinceStage > need && stage < 4)
                {
                    stage++; sinceStage = 0f;
                    ApplyStage(stage);
                    if (NBStingers.Instance != null) NBStingers.At(NBAudio.Servo(), robot.transform.position + Vector3.up * 0.8f, 0.12f, 6f, 0.7f);
                }
                if (seen && stage >= 1 && !saidNotLike) { saidNotLike = true; StartCoroutine(FreeSay("p_notlike")); }
                yield return null;
            }
            clock = "04:00";
            if (NBStorySimple.Auto) { player.ClearFocus(); player.InputLocked = false; }
        }
    }
}
