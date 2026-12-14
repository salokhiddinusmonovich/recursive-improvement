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
        public static bool BusyAtPanel;   // hands in the breaker, back to the room
        public bool GateOpen { get; private set; }     // the gate motor has power (3 fuses in)
        public bool HasKeys { get; private set; }      // the guard's key ring
        public Transform KeyRingT => keyRing;
        float keyJingleT;
        public Transform KeyRing => keyRing;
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
            if (GateOpen && HasKeys) return exitPoint;
            if (!HasKeys && keyRing != null && Inserted >= 3) return keyRing;
            if (Fuses > 0 && Inserted + Fuses >= 3) return breaker;
            Transform best = null; float bd = float.MaxValue;
            foreach (var f in fuses) if (f.gameObject.activeSelf) { float d = Vector3.Distance(f.position, player.transform.position); if (d < bd) { bd = d; best = f; } }
            return best ?? breaker;
        }

        // ---------------- terminals: UNIT-7 types to you on every screen ----------------
        readonly List<TextMesh> screens = new List<TextMesh>();
        string termText; float termT;
        public void Terminal(string text) { termText = "ZARYA-OS v9.4 // 2040\n> " + text; termT = 0f; foreach (var t in screens) if (t != null) t.gameObject.SetActive(true); Debug.Log("NBINSTGAME terminal " + text); }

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

        // Tashkent, 2040: the old institute still stands. Faded signage, and CCTV clocks that never stopped.
        readonly List<(TextMesh tm, int n)> stamps = new List<(TextMesh, int)>();
        void SetupSigns()
        {
            // enamel plaques on the wall over the dock gate and by the workshop (baked textures, Uzbek Cyrillic: Soviet-era)
            if (gate != null)
            {
                NBSign.OnWall("Plaque_Gate", "NB_Plaque_gate", gate.position + new Vector3(0, 7.05f, 0.27f), Vector3.back, new Vector2(2.4f, 0.6f), false, 0.02f);
                NBSign.OnWall("Plaque_Gate2", "NB_Plaque_gate2", gate.position + new Vector3(0, 6.5f, 0.27f), Vector3.back, new Vector2(2.0f, 0.375f), false, 0.02f);
            }
            NBSign.OnWall("Plaque_Institute", "NB_Plaque_corr", new Vector3(3.2f, 2.3f, -1.95f), Vector3.left, new Vector2(0.7f, 0.27f), false, 0.012f, new Color(0.35f, 0.26f, 0.12f));
            foreach (var t in screens)
            {
                var sc = t.transform.parent; if (sc == null || !sc.name.StartsWith("CCTVScreen_")) continue;
                int n = int.Parse(sc.name.Substring(11));
                var go = new GameObject("CctvStamp"); go.transform.SetParent(sc, false);
                go.transform.localScale = t.transform.localScale; go.transform.localRotation = Quaternion.identity; go.transform.localPosition = new Vector3(0f, -0.4f, -0.01f);
                var tm = go.AddComponent<TextMesh>(); tm.fontSize = 48; tm.characterSize = 0.006f; tm.anchor = TextAnchor.MiddleCenter; tm.color = new Color(0.9f, 0.9f, 0.85f);
                stamps.Add((tm, n));
            }
        }

        void UpdateStamps()
        {
            float secs = 3 * 3600 + 14 * 60 + Time.timeSinceLevelLoad;
            string clock = $"{(int)(secs / 3600) % 24:00}:{(int)(secs / 60) % 60:00}:{(int)secs % 60:00}";
            foreach (var (tm, n) in stamps) if (tm != null) tm.text = $"CAM {n:00}  2040-11-17  {clock}";
        }

        void UpdateTerminals()
        {
            UpdateStamps();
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
        Transform breaker, gate, gateL, gateR, exitPoint, hidingIn, keyRing, crowbar;
        readonly List<(Camera cam, RenderTexture rt)> cctv = new List<(Camera, RenderTexture)>();
        Transform secPost; int cctvTurn;

        public static bool Present => GameObject.Find("Institute") != null;

        public void Init(NBHunt h, NBPlayer p)
        {
            Instance = this; hunt = h; player = p; BusyAtPanel = false;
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
                else if (n == "InstKeyRing") keyRing = t;
                else if (n == "InstCrowbar") crowbar = t;
                else if (n == "SecurityPost") secPost = t;
                else if (n.StartsWith("FlickerLight_")) { var l = t.GetComponent<Light>(); if (l != null) { flicker.Add(l); flickerBase.Add(l.intensity); } }
            }
            fuses.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
            if (gate != null) { gateL = gate.Find("GateLeft"); gateR = gate.Find("GateRight"); }
            if (keyRing != null && Physics.Raycast(keyRing.position + Vector3.up * 0.5f, Vector3.down, out var kh, 2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) keyRing.position = kh.point + Vector3.up * 0.003f;
            Checkpoint = new Vector3(-0.6f, 0f, 1.6f);
            workshopAmbient = RenderSettings.ambientLight;
            SetupCctv(root);
            SetupTerminals(root);
            SetupSigns();
            StartCoroutine(Flicker());
            var pf = player.transform.forward; pf.y = 0f;
            NBWindowMood.Ensure();
            gameObject.AddComponent<NBFuseGuide>().Init(fuses, player, breaker, player.transform.position, pf.sqrMagnitude > 0.01f ? pf.normalized : Vector3.forward);
            // nothing poking into walls: slide dressing props, lockers and extinguishers out (exact collider penetration)
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.parent != null && (t.parent.name == "Dressing" || t.name.StartsWith("HideLocker_") || t.name == "Extinguisher" || t.name == "UNIT7_SpareArm")) NBCinematics.PushOut(t.gameObject);
            NBSave.ApplyPending(this, player);
            Debug.Log($"NBINSTGAME fuses={fuses.Count} lockers={lockers.Count} checkpoints={checkpoints.Count} patrol={patrol.Count} cctv={cctv.Count} breaker={(breaker != null)} gate={(gate != null)} flicker={flicker.Count}");
        }

        /// Continue from a save: fuses already found stay found, those in the breaker stay in.
        public void Restore(int carried, int inserted, bool keys)
        {
            int taken = carried + inserted;
            for (int i = 0; i < fuses.Count && i < taken; i++) fuses[i].gameObject.SetActive(false);
            Fuses = carried; Inserted = inserted;
            for (int i = 1; i <= inserted && breaker != null; i++) { var sock = breaker.Find("FuseSocket_" + i); if (sock != null) NBRealUse.PlaceSeated(sock, i - 1); }
            if (inserted >= 3 && !GateOpen) StartCoroutine(OpenGate());
            if (keys && keyRing != null) { HasKeys = true; keyRing.gameObject.SetActive(false); }
            Checkpoint = player.transform.position;
        }

        public string Objective()
        {
            if (GateOpen && HasKeys) return NBLoc.T("i_obj_gate");
            if (GateOpen) return NBLoc.T("i_obj_keys");
            if (Inserted + Fuses >= 3 && Fuses > 0) return NBLoc.T("i_obj_breaker");
            // name where the next one is, the way a guard's note would
            string hint = null;
            for (int i = 0; i < fuses.Count && i < NBFuseGuide.Hints.Length; i++) if (fuses[i].gameObject.activeSelf) { hint = NBFuseGuide.Hints[i]; break; }
            return string.Format(NBLoc.T("i_obj_fuses"), Inserted + Fuses) + (hint != null ? "  —  " + hint : "");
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

        /// A patrol point well away from you (25-45 m), where it starts after the blackout.
        public Vector3 FarPatrol(Vector3 from)
        {
            Vector3 best = RandomPatrol(); float bd = -1f;
            foreach (var p in patrol) { float d = Vector3.Distance(p.position, from); if (d > 18f && d < 45f && d > bd) { bd = d; best = p.position; } }
            return best;
        }

        public Vector3 RandomPatrol() => patrol.Count > 0 ? patrol[Random.Range(0, patrol.Count)].position : Vector3.zero;

        Color workshopAmbient;
        UnityEngine.Rendering.Volume crush; UnityEngine.Rendering.Universal.LiftGammaGain crushLgg;
        public static float SweepAmb = -1f, SweepLift = -1f;   // the light-sweep test overrides these
        public static float InstAmb = 0.06f, InstLift = 0.003f;
        void UpdateAmbient(Vector3 p)
        {
            if (crush == null)
            {
                // the institute's blacks go to film level (p5 ~7): a global volume that only weighs in outside the workshop
                var prof = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
                var lgg = prof.Add<UnityEngine.Rendering.Universal.LiftGammaGain>(true);
                lgg.lift.Override(new Vector4(1f, 1f, 1f, 0f));   // the darkest areas sit at film black (~6-9), never 0
                lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0f)); crushLgg = lgg;
                var go = new GameObject("NBInstituteGrade"); crush = go.AddComponent<UnityEngine.Rendering.Volume>();
                crush.isGlobal = true; crush.priority = 50f; crush.sharedProfile = prof; crush.weight = 0f;
            }
            // the workshop keeps its film-matched fill; the institute gets none: light comes from its practicals only
            bool inWorkshop = p.x < 2.7f && p.y > -2f;
            float amb = SweepAmb >= 0f ? SweepAmb : InstAmb, lift = SweepLift >= 0f ? SweepLift : InstLift;
            crushLgg.lift.Override(new Vector4(1f, 1f, 1f, lift));
            Color want = inWorkshop ? workshopAmbient : new Color(amb, amb * 1.06f, amb * 1.27f);   // gaps read dark grey, never pure black
            RenderSettings.ambientLight = SweepAmb >= 0f ? want : Color.Lerp(RenderSettings.ambientLight, want, Time.deltaTime * 3f);
            // URP lights from the ambient probe, not ambientLight: rebuild it, or nothing changes at runtime
            var shp = new UnityEngine.Rendering.SphericalHarmonicsL2(); shp.AddAmbientLight(RenderSettings.ambientLight); RenderSettings.ambientProbe = shp;
            crush.weight = Mathf.MoveTowards(crush.weight, inWorkshop ? 0f : 1f, Time.deltaTime * 1.5f);
        }

        void Update()
        {
            if (player != null && !NBLook.Active) UpdateAmbient(player.transform.position);   // NBLook owns ambient/grade when present
            if (hunt == null || hunt.Dead) { Prompt = null; return; }
            Vector3 p = player.transform.position;
            Prompt = null;

            UpdateTerminals();
            if (UpdateDesk()) { UpdateCctv(p); return; }
            if (Hidden)
            {
                Prompt = NBLoc.T(Breath > 0.05f ? "i_leave_breath" : "i_leave");
                bool hold = (NBInput.Held(NBKey.R) || BotHoldBreath) && Breath > 0f;
                if (hold != HoldingBreath && player.foley != null) player.foley.HoldBreath(hold); HoldingBreath = hold;
                Breath = Mathf.Clamp01(Breath + (hold ? -Time.deltaTime / 6f : Time.deltaTime / 10f));
                if (!BotHoldBreath && NBInput.Pressed(NBKey.E)) Unhide();
                return;
            }
            if (HoldingBreath && player.foley != null) player.foley.HoldBreath(false); HoldingBreath = false; Breath = Mathf.Clamp01(Breath + Time.deltaTime / 10f);
            // checkpoints
            foreach (var c in checkpoints) if (Vector3.Distance(p, c.position) < 2.2f && Vector3.Distance(Checkpoint, c.position) > 0.1f) { Checkpoint = c.position; Debug.Log("NBINSTGAME checkpoint " + c.name); NBSave.Checkpoint("cp_" + c.name); }

            // fuses
            foreach (var f in fuses)
            {
                if (!f.gameObject.activeSelf) continue;
                if (Near(f.position, 2.5f, 0.35f)) { Prompt = NBLoc.T("i_take"); if (NBInput.Pressed(NBKey.E) || NBHunt.Auto) TakeFuse(f); break; }
            }
            // breaker
            if (breaker != null && Fuses > 0 && Near(breaker.position + Vector3.up * 1.4f, 2.0f))
            {
                Prompt = NBLoc.T("i_insert");
                if (NBInput.Pressed(NBKey.E) || NBHunt.Auto) StartCoroutine(Insert());
            }
            // the security desk
            if (Prompt == null && !NBHunt.Auto && NearDesk(p))
            {
                Prompt = NBLoc.T("i_cctv");
                if (NBInput.Pressed(NBKey.E)) StartCoroutine(SitDesk());
            }
            // lockers
            if (Prompt == null)
                foreach (var l in lockers)
                {
                    var front = l.Find("Front");
                    if (front != null && Vector3.Distance(p, front.position) < 1.0f) { Prompt = NBLoc.T("i_hide"); if (NBInput.Pressed(NBKey.E)) Hide(l); break; }
                }
            // the guard's keys: once the power is back, a jingle and a glint when you come within 8 m
            if (GateOpen && !HasKeys && keyRing != null && keyRing.gameObject.activeSelf)
            {
                float kd = Vector3.Distance(player.transform.position, keyRing.position);
                keyJingleT -= Time.deltaTime;
                if (kd < 8f && keyJingleT <= 0f) { keyJingleT = 6f; NBSoundtrack.Play3D(NBSoundtrack.Clip("Recorded/nb_rec_metal_clang_01"), keyRing.position, 0.22f, 2.4f, 10f, 1f); }
                if (keyGlint == null) { keyGlint = new GameObject("KeyGlint").AddComponent<Light>(); keyGlint.type = LightType.Point; keyGlint.range = 1.2f; keyGlint.color = new Color(1f, 0.9f, 0.6f); keyGlint.shadows = LightShadows.None; keyGlint.transform.position = keyRing.position + Vector3.up * 0.08f; }
                var cmT = player.cam.transform; Vector3 tk = keyRing.position - cmT.position;
                // a soft pulse within 7 m, no flashlight or exact aim needed (first-timers walked past it)
                keyGlint.intensity = tk.magnitude < 7f ? 1.2f + 0.8f * Mathf.Sin(Time.time * 4f) + (Vector3.Dot(cmT.forward, tk.normalized) > 0.95f ? 1f : 0f) : 0f;
            }
            else if (keyGlint != null) Destroy(keyGlint.gameObject);
            // the guard's keys
            if ((Prompt == null || NBHunt.Auto) && !HasKeys && keyRing != null && Near(keyRing.position, 2.4f))
            {
                Prompt = NBLoc.T("i_take_keys");
                if (NBInput.Pressed(NBKey.E) || NBHunt.Auto) TakeKeys();
            }
            // the way out: the loading-dock doors
            if (Prompt == null && !escaping && exitPoint != null && Vector3.Distance(Flat(p), Flat(exitPoint.position)) < 1.8f)
            {
                if (!GateOpen) Prompt = NBLoc.T("i_gate_nopower");
                else if (!HasKeys) { Prompt = NBLoc.T("i_gate_locked"); if (NBInput.Pressed(NBKey.E)) NBRealAudio.PlayIx("nb_ix_lock_rattle_locked", exitPoint.position + Vector3.up * 1.2f, 1f); }
                else { Prompt = NBLoc.T("i_gate_open"); if (NBInput.Pressed(NBKey.E) || NBHunt.Auto) StartCoroutine(Escape()); }
            }
            UpdateCctv(p);
        }

        AudioClip click;
        void Click(float v)
        {
            if (click == null) click = NBAudio.KeyClick();
            NBHuntAudio.Spatial(click, player.cam.transform.position + player.cam.transform.forward * 0.5f, v, 0.7f);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        bool Near(Vector3 pos, float r, float cone = 0.55f)
        {
            var cam = player.cam.transform;
            Vector3 to = pos - cam.position;
            if (to.magnitude > r) return false;
            return NBHunt.Auto || Vector3.Dot(cam.forward, to.normalized) > cone;
        }

        void TakeFuse(Transform f)
        {
            // inspect only when it's safe: with the robot within 15 m the pickup is instant
            var rbt = NBNightManager.Instance != null ? NBNightManager.Instance.robot : null; bool robotNear = rbt != null && Vector3.Distance(rbt.transform.position, player.transform.position) < 15f;
            if (!NBHunt.Auto && !robotNear) { var copy = Instantiate(f.gameObject, f.position, f.rotation); StartCoroutine(NBRealUse.Inspect(player, copy.transform)); }
            f.gameObject.SetActive(false); Fuses++;
            if (Inserted + Fuses > 1) NBBrain.Hear(f.position, 7f, "fuse");   // no ambush on the first fuse
            if (!NBRealAudio.PlayIx("nb_ix_fuse_pickup", f.position)) Click(0.8f);
            Debug.Log($"NBINSTGAME fuse {f.name} carried={Fuses}");
            // a checkpoint right where you picked it up: dying never costs you the walk back
            Checkpoint = player.transform.position; NBSave.Checkpoint("fuse_" + f.name);
        }

        IEnumerator Insert()
        {
            int n = Fuses; Fuses = 0;
            NBBrain.Hear(breaker.position, 16f, "breaker");
            // your back is to the hall while your hands are in the panel: it gets its move (and you hear it behind you)
            BusyAtPanel = true;
            NBRealAudio.PlayIx("nb_ix_fusebox_open", breaker.position, 1f);
            var behind = player.transform.position - player.transform.forward * 6f + Vector3.up;
            NBSoundtrack.Play3D(NBSoundtrack.Pick("Robot/nb_robot_scrape_wall_", 3), behind, 0.6f, 1f, 20f, 2f);
            for (int i = 0; i < n; i++)
            {
                Inserted++;
                var sock = breaker.Find("FuseSocket_" + Inserted);
                if (sock != null) yield return NBRealUse.SeatFuse(player, sock, Inserted - 1);
                else { Click(1f); yield return new WaitForSeconds(0.35f); }
            }
            BusyAtPanel = false;
            NBRealAudio.PlayIx("nb_ix_fusebox_close", breaker.position, 1f);
            if (Inserted >= 3) NBRealAudio.PlayIx("nb_ix_breaker_lever", breaker.position, 1f, 14f);
            Debug.Log($"NBINSTGAME breaker inserted={Inserted}");
            Checkpoint = player.transform.position; NBSave.Checkpoint("breaker_" + Inserted);
            if (Inserted >= 3 && !GateOpen) StartCoroutine(OpenGate());
        }

        bool escaping;
        Light keyGlint;
        void TakeKeys()
        {
            var rbt = NBNightManager.Instance != null ? NBNightManager.Instance.robot : null; bool robotNear = rbt != null && Vector3.Distance(rbt.transform.position, player.transform.position) < 15f;
            if (!NBHunt.Auto && !robotNear) { var copy = Instantiate(keyRing.gameObject, keyRing.position, keyRing.rotation); StartCoroutine(NBRealUse.Inspect(player, copy.transform)); }
            HasKeys = true; keyRing.gameObject.SetActive(false);
            NBBrain.Hear(keyRing.position, 9f, "keys");
            if (!NBRealAudio.PlayIx("nb_ix_keys_pickup", keyRing.position)) Click(1f);
            Debug.Log("NBINSTGAME keys taken");
            Checkpoint = player.transform.position; NBSave.Checkpoint("keys");
        }

        IEnumerator Escape()
        {
            escaping = true; Prompt = null;
            Debug.Log("NBINSTGAME escape cinematic");
            yield return NBEscape.Run(this, player, gate, gateL, gateR, crowbar);
            Done = true;
        }

        IEnumerator OpenGate()
        {
            GateOpen = true;
            // signpost the keys: a yellow work lamp comes on over the guard's crate when the power returns
            if (keyRing != null)
            {
                var kl = new GameObject("KeysLamp").AddComponent<Light>(); kl.type = LightType.Spot; kl.spotAngle = 50f; kl.range = 3f; kl.intensity = 2.2f; kl.color = new Color(1f, 0.82f, 0.4f);
                kl.transform.position = keyRing.position + Vector3.up * 1.4f; kl.transform.rotation = Quaternion.LookRotation(Vector3.down);
                var ka = kl.gameObject.AddComponent<AudioSource>(); ka.clip = NBSoundtrack.Clip("Ambience/nb_src_sodium_lamp_buzz"); ka.loop = true; ka.spatialBlend = 1f; ka.volume = 0.3f; ka.maxDistance = 14f; ka.rolloffMode = AudioRolloffMode.Linear; if (ka.clip != null) ka.Play();
            }
            NBBrain.Hear(gate != null ? gate.position : player.transform.position, 60f, "gate");
            var night = NBNightManager.Instance;
            if (night != null) night.Spike(0.8f);
            NBSoundtrack.Play2D("Ambience/nb_os_power_on", 0.9f);
            // the whole building knows: every light stutters, the gate motor groans somewhere far up
            foreach (var l in flicker) l.intensity = 0f;
            yield return new WaitForSeconds(0.6f);
            // the dock motor wakes: a groan and a shudder from the doors far away (they stay locked: the guard has the keys)
            if (gate != null) NBHuntAudio.Spatial(NBAudio.Servo(), gate.position + Vector3.up * 2f, 1f, 0.45f, 40f);
            for (float t = 0; t < 0.8f; t += Time.deltaTime)
            {
                float a = Mathf.Sin(t * 30f) * (1f - t / 0.8f) * 1.2f;
                if (gateL != null) gateL.localRotation = Quaternion.Euler(0, a, 0);
                if (gateR != null) gateR.localRotation = Quaternion.Euler(0, -a, 0);
                yield return null;
            }
            if (gateL != null) gateL.localRotation = Quaternion.identity; if (gateR != null) gateR.localRotation = Quaternion.identity;
            Debug.Log("NBINSTGAME gate powered");
            if (!HasKeys) Terminal(NBLoc.T("h_ai_keys"));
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
                // only 3 lamps are faulty, and they misbehave rarely: a short sag-and-catch every few seconds, never a strobe
                for (int i = 0; i < flicker.Count; i++)
                {
                    if (flicker[i] == null) continue;
                    if (i >= 3) { flicker[i].intensity = flickerBase[i]; continue; }
                    if (Random.value < 0.006f) flicker[i].intensity = flickerBase[i] * Random.Range(0.15f, 0.5f);
                    else if (Random.value < 0.3f) flicker[i].intensity = Mathf.MoveTowards(flicker[i].intensity, flickerBase[i], flickerBase[i] * 0.25f);
                }
                yield return wait;
            }
        }

        // ---------------- CCTV ----------------
        // Every wall camera renders a real feed (320x240, B&W fisheye, grain, timestamp). The monitors at the security post
        // show them; at the desk [E] puts one full screen, 1-6 / arrows switch. UNIT-7 is not frozen by a feed: it only
        // freezes when YOU see it, so it keeps coming while you watch. Each camera pans slowly on a servo it can hear.
        class Feed { public Camera cam; public RenderTexture rt; public Material mat; public Transform pivot, housing, led; public Material ledMat; public string name; public Quaternion rest; public float phase, lastRender = -9f; public int lastDir; }
        readonly List<Feed> feeds = new List<Feed>();
        static readonly string[] feedNames = { "KORIDOR", "ARXIV", "SEX", "OMBOR", "SERVER", "YERTO'LA", "HOVLI", "ZINA" };
        Vector3 deskSeat, deskLook; bool deskReady;
        public bool AtDesk { get; private set; }
        int deskFeed; float deskAlpha, deskStatic, stareT = -1f; bool stareDone; Material deskMat;
        Vector3 deskFeet0; float deskYaw0, deskPitch0;

        void SetupCctv(Transform root)
        {
            var sh = Shader.Find("NightBuild/CCTV");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            Vector3 sum = Vector3.zero; int ns = 0;
            for (int i = 1; i <= 8; i++)
            {
                var camT = Find(root, "CCTVCam_" + i); var scr = Find(root, "CCTVScreen_" + i);
                if (camT == null) continue;
                var f = new Feed { name = $"KAM {i} - {feedNames[i - 1]}", phase = i * 1.7f };
                f.rt = NBPerf.Tier <= 1 ? new RenderTexture(192, 144, 16) { name = "CCTV_" + i } : new RenderTexture(320, 240, 16) { name = "CCTV_" + i };
                f.cam = camT.gameObject.AddComponent<Camera>();
                f.cam.targetTexture = f.rt; f.cam.fieldOfView = 92f; f.cam.nearClipPlane = 0.1f; f.cam.farClipPlane = 40f; f.cam.enabled = false;
                f.cam.cullingMask = ~0; f.cam.allowHDR = false; f.cam.allowMSAA = false;
                { var ad = f.cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? f.cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); ad.renderShadows = NBPerf.CctvShadows; ad.renderPostProcessing = false; }
                // a fresh render texture holds garbage until its first render (it showed up as a WHITE screen): clear it dark, then render once
                f.rt.Create(); var prevRT = RenderTexture.active; RenderTexture.active = f.rt; GL.Clear(true, true, new Color(0.02f, 0.03f, 0.03f)); RenderTexture.active = prevRT;
                f.cam.Render();
                f.mat = new Material(sh); f.mat.mainTexture = f.rt; if (f.mat.HasProperty("_BaseMap")) f.mat.SetTexture("_BaseMap", f.rt);
                if (scr != null) { scr.GetComponent<Renderer>().material = f.mat; sum += scr.position; ns++; }
                // the housing pans with the camera; a red LED on its nose blinks
                f.housing = Find(root, "CCTVHousing_" + i);
                f.pivot = camT; f.rest = camT.rotation;
                if (f.housing != null)
                {
                    var body = f.housing.Find("Body");
                    var led = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(led.GetComponent<Collider>());
                    led.name = "LED"; led.transform.SetParent(f.housing, false);
                    led.transform.localPosition = new Vector3(0.04f, 0.04f, -0.03f); led.transform.localScale = Vector3.one * 0.018f;
                    if (body != null)
                    {
                        f.ledMat = new Material(body.GetComponent<Renderer>().sharedMaterial);
                        f.ledMat.SetColor("_BaseColor", new Color(0.25f, 0.02f, 0.02f)); f.ledMat.EnableKeyword("_EMISSION");
                        led.GetComponent<Renderer>().material = f.ledMat;
                    }
                    f.led = led.transform;
                }
                feeds.Add(f);
                cctv.Add((f.cam, f.rt));
            }
            deskMat = new Material(sh);
            if (ns > 0)
            {
                // the screens face -x: sit 1.1 m in front of the middle of the bank
                deskLook = sum / ns; deskSeat = deskLook + new Vector3(-1.15f, 0f, 0f); deskReady = true;
            }
        }

        static Transform Find(Transform root, string n) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t; return null; }

        public bool WatchingCctv { get; private set; }
        float feedClock; int feedTurn;

        void UpdateCctv(Vector3 p)
        {
            WatchingCctv = false;
            if (feeds.Count == 0) return;
            float now = Time.time;
            // servo pan +-22 deg over ~16 s; a tick at each end the robot can hear; LED blinks once a second
            for (int i = 0; i < feeds.Count; i++)
            {
                var f = feeds[i];
                float a = Mathf.Sin(now * 0.39f + f.phase);
                var q = Quaternion.AngleAxis(a * 22f, Vector3.up) * f.rest;
                f.pivot.rotation = q; if (f.housing != null) f.housing.rotation = q;
                int dir = Mathf.Cos(now * 0.39f + f.phase) > 0 ? 1 : -1;
                if (dir != f.lastDir && f.lastDir != 0)
                {
                    NBSoundtrack.Play3D(NBSoundtrack.Clip("Robot/nb_robot_servo_short_02"), f.pivot.position, 0.18f, 1.9f, 9f, 0.6f);
                    NBBrain.Hear(f.pivot.position, 5f, "camera servo");
                }
                f.lastDir = dir;
                if (f.ledMat != null) f.ledMat.SetColor("_EmissionColor", (Mathf.Repeat(now + f.phase, 1f) < 0.18f ? new Color(1f, 0.05f, 0.03f) * 6f : Color.black));
            }
            bool near = secPost != null && Vector3.Distance(Flat(p), Flat(deskLook)) < 7f;
            var pc = player.cam.transform;
            bool facing = Vector3.Dot(pc.forward, (deskLook - pc.position).normalized) > 0.3f;
            WatchingCctv = AtDesk || (near && facing);
            if (!AtDesk && !(near && facing)) return;   // the monitors are off screen: nothing to draw
            // weak GPUs: each extra camera render is a whole pipeline pass (a hitch on an iGPU); walking past, the screens
            // keep their last picture and only the desk feed runs, every third frame, once you sit down
            if (NBPerf.Tier <= 1)
            {
                if (AtDesk && Time.frameCount % 3 == 0) { feeds[deskFeed].cam.Render(); feeds[deskFeed].lastRender = now; }
                return;
            }
            // the active desk feed every frame (every other frame on the low tiers); the rest round-robin at ~5 fps each
            if (AtDesk && (NBPerf.Tier >= 3 || (Time.frameCount & 1) == 0)) { feeds[deskFeed].cam.Render(); feeds[deskFeed].lastRender = now; }
            feedClock += Time.deltaTime;
            float step = 1f / (5f * NBPerf.CctvRate * feeds.Count);   // slower round-robin on the low tiers
            int guard = 0;
            while (feedClock >= step && guard++ < feeds.Count)
            {
                feedClock -= step;
                var f = feeds[feedTurn++ % feeds.Count];
                if (AtDesk && f == feeds[deskFeed]) continue;
                f.cam.Render(); f.lastRender = now;
            }
        }

        bool NearDesk(Vector3 p)
        {
            if (!deskReady) return false;
            var cam = player.cam.transform;
            return Vector3.Distance(Flat(p), Flat(deskSeat)) < 1.4f && Vector3.Dot(Flat(cam.forward).normalized, Vector3.right) > 0.5f;
        }

        /// Returns true while the desk owns the input.
        bool UpdateDesk()
        {
            if (!AtDesk) return false;
            if (night == null) night = FindFirstObjectByType<NBNightManager>();
            if (hunt.Dead || (night != null && night.InCutscene)) { AtDesk = false; deskAlpha = 0f; player.InputLocked = false; return false; }   // it got you
            Prompt = null;
            if (deskAlpha < 1f) return true;
            int k = NBInput.CctvKey();
            if (k != -99)
            {
                int to = k >= 0 ? k : (deskFeed + k + feeds.Count) % feeds.Count;
                if (to < feeds.Count && to != deskFeed) { deskFeed = to; deskStatic = 1f; Click(0.5f); Debug.Log("NBINSTGAME cctv " + feeds[deskFeed].name); }
            }
            deskStatic = Mathf.MoveTowards(deskStatic, 0f, Time.deltaTime * 5f);
            StareScare();
            if (NBInput.Pressed(NBKey.E) || NBInput.Pressed(NBKey.Escape)) StartCoroutine(LeaveDesk());
            return true;
        }
        NBNightManager night;

        IEnumerator SitDesk()
        {
            AtDesk = true; deskAlpha = 0f; player.InputLocked = true; player.ClearFocus();
            deskFeet0 = player.transform.position; deskYaw0 = player.Yaw; deskPitch0 = player.Pitch;
            Vector3 seat = new Vector3(deskSeat.x, deskFeet0.y, deskSeat.z);
            float yaw1 = deskYaw0 + Mathf.DeltaAngle(deskYaw0, 90f);   // facing +x, the screens
            Click(0.35f);
            for (float t = 0; t < 0.9f; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0, 1, t / 0.9f);
                player.Teleport(Vector3.Lerp(deskFeet0, seat, u), Mathf.Lerp(deskYaw0, yaw1, u), Mathf.Lerp(deskPitch0, 12f, u));
                if (!AtDesk) yield break;
                yield return null;
            }
            for (float t = 0; t < 0.35f; t += Time.deltaTime) { deskAlpha = t / 0.35f; if (!AtDesk) yield break; yield return null; }
            deskAlpha = 1f; deskStatic = 1f;
            Debug.Log("NBINSTGAME cctv desk " + feeds[deskFeed].name);
        }

        IEnumerator LeaveDesk()
        {
            for (float t = 0; t < 0.25f; t += Time.deltaTime) { deskAlpha = 1f - t / 0.25f; yield return null; }
            deskAlpha = 0f; AtDesk = false; player.InputLocked = false;
            Debug.Log("NBINSTGAME cctv leave");
        }

        /// Once a game: it is on the feed, it stops, turns its face up into the lens... static... and it is gone.
        void StareScare()
        {
            var hunter = NBHunter.Current; if (hunter == null) return;
            var f = feeds[deskFeed];
            var rob = hunter.GetComponent<NBRobot>(); if (rob == null) return;
            Vector3 hp = rob.HeadPos;
            if (stareT < 0f)
            {
                if (stareDone || f.lastRender < Time.time - 0.1f) return;
                Vector3 vp = f.cam.WorldToViewportPoint(hp);
                if (vp.z < 1.5f || vp.z > 11f || vp.x < 0.2f || vp.x > 0.8f || vp.y < 0.15f || vp.y > 0.9f) return;
                if (Physics.Linecast(f.cam.transform.position, hp, ~(1 << 2), QueryTriggerInteraction.Ignore) && Vector3.Distance(f.cam.transform.position, hp) > 2f)
                {
                    if (Physics.Linecast(f.cam.transform.position, hp, out var hh, ~(1 << 2), QueryTriggerInteraction.Ignore) && !hh.transform.IsChildOf(rob.transform)) return;
                }
                stareT = 0f; hunter.Active = false;
                Debug.Log("NBINSTGAME cctv stare " + f.name);
            }
            stareT += Time.deltaTime;
            var skin = rob.GetComponentInChildren<NBRobotSkin>();
            if (skin != null) { skin.Speed = 0f; skin.FaceTarget = f.cam.transform.position; skin.FaceWeight = 1f; }
            if (stareT > 2.2f && stareT - Time.deltaTime <= 2.2f) { deskStatic = 1f; NBHuntAudio.Duck(0.2f, 0.05f); }
            if (stareT > 2.35f)
            {
                // gone: it went somewhere you can't see
                Transform far = null; float fd = 0f;
                foreach (var pp in patrol) { float d = Vector3.Distance(pp.position, player.transform.position); if (d > fd && d < 45f) { fd = d; far = pp; } }
                if (skin != null) skin.FaceTarget = null;
                if (far != null) hunter.ResetTo(far.position);
                hunter.Active = true; stareT = -1f; stareDone = true; deskStatic = 1.2f;
                NBHuntAudio.Unduck(1.2f);
            }
        }

        void OnGUI()
        {
            if (deskAlpha <= 0f || feeds.Count == 0) return;
            GUI.depth = -20;
            float W = Screen.width, H = Screen.height, k = H / 1080f;
            var f = feeds[deskFeed];
            GUI.color = new Color(0, 0, 0, deskAlpha); GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); GUI.color = Color.white;
            if (Event.current.type == EventType.Repaint)
            {
                deskMat.mainTexture = f.rt; deskMat.SetFloat("_Static", Mathf.Clamp01(deskStatic) * deskAlpha + (1f - deskAlpha));
                float h = H, w = h * 4f / 3f; if (w > W) { w = W; h = w * 0.75f; }
                Graphics.DrawTexture(new Rect((W - w) / 2, (H - h) / 2, w, h), f.rt, deskMat);
            }
            if (deskStyle == null) deskStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            var font = Resources.Load<Font>("NBMono"); if (font != null) deskStyle.font = font;
            deskStyle.fontSize = Mathf.RoundToInt(30 * k);
            float sec = 12 * 60 + Time.timeSinceLevelLoad;
            string stamp = $"2040-11-17  03:{(int)(sec / 60) % 60:00}:{(int)sec % 60:00}";
            float x0 = Mathf.Max(0, (W - H * 4f / 3f) / 2) + 40 * k;
            void Txt(Rect r, string s, Color c)
            {
                deskStyle.normal.textColor = new Color(0, 0, 0, 0.8f * deskAlpha); GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), s, deskStyle);
                deskStyle.normal.textColor = new Color(c.r, c.g, c.b, deskAlpha); GUI.Label(r, s, deskStyle);
            }
            Txt(new Rect(x0, 30 * k, 900 * k, 44 * k), f.name, new Color(0.9f, 0.92f, 0.88f));
            Txt(new Rect(W - x0 - 470 * k, 30 * k, 470 * k, 44 * k), stamp, new Color(0.9f, 0.92f, 0.88f));
            if (Mathf.Repeat(Time.time, 1f) < 0.6f) Txt(new Rect(x0, 80 * k, 200 * k, 44 * k), "● REC", new Color(0.95f, 0.15f, 0.1f));
            deskStyle.fontSize = Mathf.RoundToInt(22 * k);
            Txt(new Rect(x0, H - 70 * k, 1200 * k, 40 * k), NBLoc.T("i_cctv_help"), new Color(0.75f, 0.78f, 0.74f));
            if (deskStatic > 0.6f) { deskStyle.fontSize = Mathf.RoundToInt(40 * k); Txt(new Rect(W / 2 - 160 * k, H / 2 - 25 * k, 400 * k, 60 * k), NBLoc.T("i_cctv_lost"), Color.white); }
        }
        GUIStyle deskStyle;
    }
}
