using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Chapter 1 "NII" objectives on the institute the builder made (found by marker names):
    /// 3 fuses -> the basement breaker -> the yard gate opens -> out. Plus hiding lockers,
    /// the security post's CCTV monitors, flickering lights and checkpoints.
    public class NBInstGame : MonoBehaviour
    {
        public static NBInstGame Instance { get; private set; }
        public int Fuses { get; private set; }        // carried
        public int Inserted { get; private set; }     // in the breaker
        public bool GateOpen { get; private set; }
        public bool Done { get; private set; }
        public bool Hidden { get; private set; }
        public Vector3 Checkpoint { get; private set; }
        public string Prompt { get; private set; }
        public IReadOnlyList<Transform> Lockers => lockers;
        public Transform HidingIn => hidingIn;
        public bool HoldingBreath { get; private set; }
        public float Breath { get; private set; } = 1f;     // hold Space while hidden; it runs out

        /// What the player needs next: a fuse still lying somewhere, or the breaker once they carry them.
        public Transform NextObjective()
        {
            if (GateOpen) return exitPoint;
            if (Fuses > 0 && Inserted + Fuses >= 3) return breaker;
            Transform best = null; float bd = float.MaxValue;
            foreach (var f in fuses) if (f.gameObject.activeSelf) { float d = Vector3.Distance(f.position, player.transform.position); if (d < bd) { bd = d; best = f; } }
            return best ?? breaker;
        }

        // ---------------- terminals: UNIT-7 types to you on every screen ----------------
        readonly List<TextMesh> screens = new List<TextMesh>();
        string termText; float termT;
        public void Terminal(string text) { termText = "> " + text; termT = 0f; foreach (var t in screens) if (t != null) t.gameObject.SetActive(true); Debug.Log("NBINSTGAME terminal " + text); }

        void SetupTerminals(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                bool cctv = t.name.StartsWith("CCTVScreen_"), crt = t.name == "Screen" && t.parent != null && t.parent.name == "CRT";
                if (!cctv && !crt) continue;
                var go = new GameObject("TerminalText"); go.transform.SetParent(t, false);
                var tm = go.AddComponent<TextMesh>();
                tm.fontSize = 48; tm.characterSize = 0.012f; tm.anchor = TextAnchor.MiddleCenter; tm.color = new Color(0.5f, 1f, 0.55f);
                // the text sits just in front of the glass, scaled against the screen's own scale
                var ls = t.lossyScale; go.transform.localScale = new Vector3(1f / Mathf.Max(0.001f, ls.x), 1f / Mathf.Max(0.001f, ls.y), 1f / Mathf.Max(0.001f, ls.z)) * 0.02f;
                go.transform.localPosition = cctv ? new Vector3(0, 0, -0.01f) : new Vector3(0, 0, 0.6f);
                go.transform.localRotation = cctv ? Quaternion.identity : Quaternion.Euler(0, 180f, 0);
                go.SetActive(false);
                screens.Add(tm);
            }
        }

        void UpdateTerminals()
        {
            if (termText == null) return;
            termT += Time.deltaTime;
            int n = Mathf.Min(termText.Length, (int)(termT * 14f));
            string shown = termText.Substring(0, n) + ((int)(termT * 3f) % 2 == 0 ? "_" : " ");
            foreach (var t in screens) if (t != null) t.text = Wrap(shown, 18);
            if (termT > 14f) { foreach (var t in screens) if (t != null) t.gameObject.SetActive(false); termText = null; }
        }

        static string Wrap(string s, int w)
        {
            var sb = new System.Text.StringBuilder(); int col = 0;
            foreach (var word in s.Split(' ')) { if (col + word.Length > w && col > 0) { sb.Append('\n'); col = 0; } else if (col > 0) { sb.Append(' '); col++; } sb.Append(word); col += word.Length; }
            return sb.ToString();
        }

        NBPlayer player; NBHunt hunt;
        readonly List<Transform> fuses = new List<Transform>(), lockers = new List<Transform>(), checkpoints = new List<Transform>(), patrol = new List<Transform>();
        readonly List<Light> flicker = new List<Light>(); readonly List<float> flickerBase = new List<float>();
        Transform breaker, gate, gateL, gateR, exitPoint, hidingIn;
        readonly List<(Camera cam, RenderTexture rt)> cctv = new List<(Camera, RenderTexture)>();
        Transform secPost; int cctvTurn;

        public static bool Present => GameObject.Find("Institute") != null;

        public void Init(NBHunt h, NBPlayer p)
        {
            Instance = this; hunt = h; player = p;
            var root = GameObject.Find("Institute").transform;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.StartsWith("FusePickup_")) fuses.Add(t);
                else if (n.StartsWith("HideLocker_")) lockers.Add(t);
                else if (n.StartsWith("Checkpoint_")) checkpoints.Add(t);
                else if (n.StartsWith("PatrolPoint_")) patrol.Add(t);
                else if (n == "InstBreaker") breaker = t;
                else if (n == "InstExitGate") gate = t;
                else if (n == "InstExitPoint") exitPoint = t;
                else if (n == "SecurityPost") secPost = t;
                else if (n.StartsWith("FlickerLight_")) { var l = t.GetComponent<Light>(); if (l != null) { flicker.Add(l); flickerBase.Add(l.intensity); } }
            }
            if (gate != null) { gateL = gate.Find("GateLeft"); gateR = gate.Find("GateRight"); }
            Checkpoint = new Vector3(-0.6f, 0f, 1.6f);
            workshopAmbient = RenderSettings.ambientLight;
            SetupCctv(root);
            SetupTerminals(root);
            StartCoroutine(Flicker());
            Debug.Log($"NBINSTGAME fuses={fuses.Count} lockers={lockers.Count} checkpoints={checkpoints.Count} patrol={patrol.Count} cctv={cctv.Count} breaker={(breaker != null)} gate={(gate != null)} flicker={flicker.Count}");
        }

        public string Objective()
        {
            if (GateOpen) return NBLoc.T("i_obj_gate");
            if (Inserted + Fuses >= 3 && Fuses > 0) return NBLoc.T("i_obj_breaker");
            return string.Format(NBLoc.T("i_obj_fuses"), Inserted + Fuses);
        }

        /// A patrol point far from the player: where it goes back to after you die.
        public Vector3 FarPoint(Vector3 from, float min = 18f)
        {
            Transform best = null; float bd = float.MaxValue;
            foreach (var p in patrol)
            {
                float d = Vector3.Distance(p.position, from);
                if (d >= min && Mathf.Abs(p.position.y - from.y) < 2f && d < bd) { bd = d; best = p; }
            }
            return best != null ? best.position : from + Vector3.right * 10f;
        }

        public Vector3 RandomPatrol() => patrol.Count > 0 ? patrol[Random.Range(0, patrol.Count)].position : Vector3.zero;

        Color workshopAmbient;
        UnityEngine.Rendering.Volume crush;
        void UpdateAmbient(Vector3 p)
        {
            if (crush == null)
            {
                // the institute's blacks go to film level (p5 ~7): a global volume that only weighs in outside the workshop
                var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                var lgg = prof.Add<UnityEngine.Rendering.Universal.LiftGammaGain>(true);
                lgg.lift.Override(new Vector4(1f, 1f, 1f, -0.045f));
                lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0.02f));
                var go = new GameObject("NBInstituteGrade"); crush = go.AddComponent<UnityEngine.Rendering.Volume>();
                crush.isGlobal = true; crush.priority = 50f; crush.sharedProfile = prof; crush.weight = 0f;
            }
            // the workshop keeps its film-matched fill; the institute gets none: light comes from its practicals only
            bool inWorkshop = p.x < 2.7f && p.y > -2f;
            Color want = inWorkshop ? workshopAmbient : new Color(0.008f, 0.009f, 0.012f);
            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, want, Time.deltaTime * 3f);
            crush.weight = Mathf.MoveTowards(crush.weight, inWorkshop ? 0f : 1f, Time.deltaTime * 1.5f);
        }

        void Update()
        {
            if (player != null) UpdateAmbient(player.transform.position);
            if (hunt == null || hunt.Dead) { Prompt = null; return; }
            Vector3 p = player.transform.position;
            Prompt = null;

            UpdateTerminals();
            if (Hidden)
            {
                Prompt = NBLoc.T(Breath > 0.05f ? "i_leave_breath" : "i_leave");
                bool hold = (NBInput.Held(NBKey.Space) || BotHoldBreath) && Breath > 0f;
                HoldingBreath = hold;
                Breath = Mathf.Clamp01(Breath + (hold ? -Time.deltaTime / 6f : Time.deltaTime / 10f));
                if (!BotHoldBreath && NBInput.Pressed(NBKey.E)) Unhide();
                return;
            }
            HoldingBreath = false; Breath = Mathf.Clamp01(Breath + Time.deltaTime / 10f);
            // checkpoints
            foreach (var c in checkpoints) if (Vector3.Distance(p, c.position) < 2.2f && Vector3.Distance(Checkpoint, c.position) > 0.1f) { Checkpoint = c.position; Debug.Log("NBINSTGAME checkpoint " + c.name); }

            // fuses
            foreach (var f in fuses)
            {
                if (!f.gameObject.activeSelf) continue;
                if (Near(f.position, 2.1f)) { Prompt = NBLoc.T("i_take"); if (NBInput.Pressed(NBKey.E) || NBHunt.Auto) TakeFuse(f); break; }
            }
            // breaker
            if (breaker != null && Fuses > 0 && Near(breaker.position + Vector3.up * 1.4f, 2.0f))
            {
                Prompt = NBLoc.T("i_insert");
                if (NBInput.Pressed(NBKey.E) || NBHunt.Auto) StartCoroutine(Insert());
            }
            // lockers
            if (Prompt == null)
                foreach (var l in lockers)
                {
                    var front = l.Find("Front");
                    if (front != null && Vector3.Distance(p, front.position) < 1.0f) { Prompt = NBLoc.T("i_hide"); if (NBInput.Pressed(NBKey.E)) Hide(l); break; }
                }
            // the way out
            if (GateOpen && exitPoint != null && Vector3.Distance(Flat(p), Flat(exitPoint.position)) < 1.6f) Done = true;
            UpdateCctv(p);
        }

        AudioClip click;
        void Click(float v)
        {
            if (click == null) click = NBAudio.KeyClick();
            NBHuntAudio.Spatial(click, player.cam.transform.position + player.cam.transform.forward * 0.5f, v, 0.7f);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        bool Near(Vector3 pos, float r)
        {
            var cam = player.cam.transform;
            Vector3 to = pos - cam.position;
            if (to.magnitude > r) return false;
            return NBHunt.Auto || Vector3.Dot(cam.forward, to.normalized) > 0.55f;
        }

        void TakeFuse(Transform f)
        {
            f.gameObject.SetActive(false); Fuses++;
            NBBrain.Hear(f.position, 7f, "fuse");
            Click(0.8f);
            Debug.Log($"NBINSTGAME fuse {f.name} carried={Fuses}");
        }

        IEnumerator Insert()
        {
            int n = Fuses; Fuses = 0;
            NBBrain.Hear(breaker.position, 16f, "breaker");
            for (int i = 0; i < n; i++)
            {
                Inserted++;
                var sock = breaker.Find("FuseSocket_" + Inserted);
                if (sock != null)
                {
                    var m = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(m.GetComponent<Collider>());
                    m.transform.SetParent(sock, false); m.transform.localScale = new Vector3(0.05f, 0.06f, 0.05f);
                    m.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.8f, 0.7f, 0.4f), 0.8f, 0.5f);
                }
                Click(1f);
                yield return new WaitForSeconds(0.35f);
            }
            Debug.Log($"NBINSTGAME breaker inserted={Inserted}");
            if (Inserted >= 3 && !GateOpen) StartCoroutine(OpenGate());
        }

        IEnumerator OpenGate()
        {
            GateOpen = true;
            NBBrain.Hear(gate != null ? gate.position : player.transform.position, 60f, "gate");
            var night = NBNightManager.Instance;
            if (night != null) night.Spike(0.8f);
            NBSoundtrack.Play2D("Ambience/nb_os_power_on", 0.9f);
            // the whole building knows: every light stutters, the gate motor groans somewhere far up
            foreach (var l in flicker) l.intensity = 0f;
            yield return new WaitForSeconds(0.6f);
            if (gate != null) { var c = gate.GetComponent<Collider>(); if (c != null) c.enabled = false; NBHuntAudio.Spatial(NBAudio.Servo(), gate.position + Vector3.up * 2f, 1f, 0.45f, 40f); }
            for (float t = 0; t < 3f; t += Time.deltaTime)
            {
                float a = Mathf.SmoothStep(0, 1, t / 3f);
                if (gateL != null) gateL.localRotation = Quaternion.Euler(0, -100f * a, 0);
                if (gateR != null) gateR.localRotation = Quaternion.Euler(0, 100f * a, 0);
                yield return null;
            }
            Debug.Log("NBINSTGAME gate open");
        }

        public static bool BotHoldBreath;
        public void HideIn(Transform locker) { if (!Hidden) Hide(locker); }
        public void LeaveLocker() { if (Hidden) Unhide(); }
        void Hide(Transform locker)
        {
            hidingIn = locker; Hidden = true;
            var inside = locker.Find("Inside");
            player.SetCollision(false);
            player.MoveLocked = true;
            player.Teleport(inside.position - Vector3.up * player.eyeHeight, locker.eulerAngles.y, 0f);
            Click(0.6f);
            Debug.Log("NBINSTGAME hide " + locker.name);
        }

        void Unhide()
        {
            var front = hidingIn.Find("Front");
            player.Teleport(front.position, hidingIn.eulerAngles.y, 0f);
            player.SetCollision(true);
            player.MoveLocked = false;
            Hidden = false; hidingIn = null;
        }

        public void ForceUnhide() { if (Hidden) Unhide(); }

        IEnumerator Flicker()
        {
            var wait = new WaitForSeconds(0.05f);
            while (true)
            {
                for (int i = 0; i < flicker.Count; i++)
                {
                    if (flicker[i] == null) continue;
                    if (Random.value < 0.08f) flicker[i].intensity = Random.value < 0.5f ? 0f : flickerBase[i] * Random.Range(0.3f, 1.1f);
                    else if (Random.value < 0.15f) flicker[i].intensity = flickerBase[i];
                }
                yield return wait;
            }
        }

        // ---------------- CCTV ----------------
        void SetupCctv(Transform root)
        {
            for (int i = 1; i <= 8; i++)
            {
                var camT = Find(root, "CCTVCam_" + i); var scr = Find(root, "CCTVScreen_" + i);
                if (camT == null || scr == null) continue;
                var rt = new RenderTexture(256, 192, 16) { name = "CCTV_" + i };
                var cam = camT.gameObject.AddComponent<Camera>();
                cam.targetTexture = rt; cam.fieldOfView = 78f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 35f; cam.enabled = false;
                cam.cullingMask = ~0;
                var r = scr.GetComponent<Renderer>();
                var sh = Shader.Find("NightBuild/CCTV");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
                var m = new Material(sh); m.mainTexture = rt; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", rt);
                r.material = m;
                cctv.Add((cam, rt));
            }
        }

        static Transform Find(Transform root, string n) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }

        public bool WatchingCctv { get; private set; }

        void UpdateCctv(Vector3 p)
        {
            WatchingCctv = false;
            if (cctv.Count == 0 || secPost == null) return;
            bool near = Vector3.Distance(Flat(p), Flat(secPost.position)) < 6f;
            if (!near) return;
            // one camera a frame: the monitors refresh at a choppy, believable rate
            var c = cctv[cctvTurn++ % cctv.Count];
            c.cam.Render();
            var cam = player.cam.transform;
            WatchingCctv = Vector3.Dot(cam.forward, (secPost.position - cam.position).normalized) > 0.3f;
        }
    }
}
