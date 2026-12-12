using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Drops a point onto whatever surface is below it, so set pieces sit on the real props.
    public static class NBSurface
    {
        public static Vector3 Snap(Vector3 p, float above = 0.6f)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * above, Vector3.down, above + 1.5f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
                if (h.collider.GetComponentInParent<NBRobotBody>() == null && h.point.y > best) best = h.point.y;
            if (!float.IsNegativeInfinity(best)) p.y = best;
            return p;
        }
    }

    /// [G] throw a bolt. Where it lands makes noise: UNIT-7 turns toward it, a chasing robot goes for it,
    /// a searching robot leaves to check it, a listening robot hears it instead of you.
    public class NBThrow : MonoBehaviour
    {
        public static NBThrow Instance { get; private set; }
        public int bolts = 3;
        public float throwSpeed = 9f;
        public static Vector3 LastNoisePos { get; private set; }
        public static float LastNoiseTime { get; private set; } = -99f;
        /// True if a decoy landed in the last few seconds, at least minDist from the player.
        public static bool RecentDecoy(float seconds, float minDist = 2.2f)
        {
            var n = NBNightManager.Instance;
            if (n == null || n.player == null || Time.time - LastNoiseTime > seconds) return false;
            return Vector3.Distance(LastNoisePos, n.player.transform.position) >= minDist;
        }

        NBNightManager night;
        Material boltMat;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; boltMat = NBMat.Lit(new Color(0.55f, 0.55f, 0.52f), 0.9f, 0.5f); }

        public void AddBolts(int n) { bolts += n; }

        void Update()
        {
            if (night == null || !night.Running || night.TerminalOpen || NBNotes.Reading) return;
            if (!NBInputX.Pressed(NBAct.Throw)) return;
            if (bolts <= 0) { NBStingers.Instance.Ui(NBStingers.Instance.lockClick, 0.3f); return; }
            bolts--;
            var cam = night.player.cam.transform;
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = "ThrownBolt";
            g.layer = 2; // the robot's and player's raycasts ignore it
            g.transform.localScale = new Vector3(0.025f, 0.035f, 0.025f);
            g.transform.position = cam.position + cam.forward * 0.4f + cam.right * 0.1f;
            g.GetComponent<Renderer>().sharedMaterial = boltMat;
            var rb = g.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = cam.forward * throwSpeed + Vector3.up * 1.2f;
            rb.angularVelocity = Random.insideUnitSphere * 20f;
            g.AddComponent<NBBolt>();
            NBStingers.Instance.Play(NBSting.Whoosh, 0.15f);
            Destroy(g, 20f);
        }

        public static void MakeNoise(Vector3 pos)
        {
            LastNoisePos = pos;
            LastNoiseTime = Time.time;
            var n = NBNightManager.Instance;
            var robot = n != null ? n.robot : null;
            if (robot == null || robot.Attacking) return;
            if (NBChase.Instance != null && NBChase.Instance.Active) { NBChase.Instance.Distract(pos, 3.5f); Note("decoy"); return; }
            if (robot.Scripted || robot.Peeking) return;
            // it stops and looks toward the sound for a few seconds
            if (Vector3.Distance(pos, n.player.transform.position) > 2.2f && Vector3.Distance(pos, robot.transform.position) < 7f)
            {
                robot.FreezeTime = Mathf.Max(robot.FreezeTime, 4f);
                if (NBRobotAnims.Instance != null) NBRobotAnims.Instance.StartCoroutine(LookAt(robot, pos));
                Note("decoy");
            }
        }

        static IEnumerator LookAt(NBRobot robot, Vector3 pos)
        {
            robot.NeckOverride = true;
            float t = 0f;
            while (t < 3.5f && !robot.Attacking && !robot.Scripted)
            {
                t += Time.deltaTime;
                Vector3 local = robot.Body.neck.parent.InverseTransformPoint(pos);
                var e = Quaternion.LookRotation(local.normalized, Vector3.up).eulerAngles;
                robot.NeckOverrideRotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -35, 35), Mathf.Clamp(Mathf.DeltaAngle(0, e.y), -110, 110), 0);
                yield return null;
            }
            robot.NeckOverride = false;
        }

        static void Note(string what) { if (NBDirector.Instance != null) NBDirector.Instance.Note(what); }
    }

    public class NBBolt : MonoBehaviour
    {
        bool landed;
        void OnCollisionEnter(Collision c)
        {
            if (c.relativeVelocity.magnitude < 1f) return;
            NBStingers.At(NBStingers.Instance.clank, transform.position, landed ? 0.35f : 0.9f, 14f, Random.Range(1.3f, 1.7f));
            if (!landed) { landed = true; NBThrow.MakeNoise(transform.position); }
        }
    }

    /// A heavy crate you can push in front of the house door [hold E]. It holds the door one time,
    /// even if UNIT-7 unlocked it. Then it gets shoved back and you have to push it again.
    public class NBBarricade : MonoBehaviour
    {
        public static NBBarricade Instance { get; private set; }
        public static readonly Vector3 Home = new Vector3(1.3f, 0f, -1.75f);
        public static readonly Vector3 Blocking = new Vector3(2.08f, 0f, -1.95f);
        public bool InPlace { get; private set; }
        Transform crate;
        Vector3 target;
        NBNightManager night;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var wood = NBMat.Lit(new Color(0.42f, 0.3f, 0.18f), 0f, 0.3f);
            var dark = NBMat.Lit(new Color(0.15f, 0.1f, 0.06f), 0f, 0.3f);
            crate = new GameObject("HeavyCrate").transform;
            crate.position = Home;
            target = Home;
            NBProp.Box("Body", crate, new Vector3(0, 0.35f, 0), new Vector3(0.6f, 0.7f, 0.8f), wood);
            NBProp.Box("BandA", crate, new Vector3(0, 0.15f, 0), new Vector3(0.62f, 0.05f, 0.82f), dark, false);
            NBProp.Box("BandB", crate, new Vector3(0, 0.55f, 0), new Vector3(0.62f, 0.05f, 0.82f), dark, false);
            NBProp.Label(crate, new Vector3(-0.305f, 0.42f, 0), Quaternion.Euler(0, 90, 0), "UNIT-6\nPARTS", 0.012f, new Color(0.1f, 0.06f, 0.03f));
            var u = new GameObject("CrateHandle").AddComponent<NBUsable>();
            u.transform.SetParent(crate, false);
            u.transform.localPosition = new Vector3(0, 0.6f, 0);
            u.range = 1.7f;
            u.holdSeconds = 1.6f;
            u.canUse = () => !InPlace && Vector3.Distance(crate.position, target) < 0.05f;
            u.promptFunc = () => NBLoc.T("sc_barricade");
            u.onUse = () => { target = Blocking; NBStingers.At(NBStingers.Instance.doorCreak, crate.position, 0.6f, 10f, 0.5f); };
        }

        void Update()
        {
            if (crate == null) return;
            if (Vector3.Distance(crate.position, target) > 0.01f)
            {
                crate.position = Vector3.MoveTowards(crate.position, target, Time.deltaTime * 0.8f);
                if (Vector3.Distance(crate.position, target) <= 0.01f && target == Blocking)
                {
                    InPlace = true;
                    NBStingers.At(NBStingers.Instance.doorBang, crate.position, 0.4f, 10f, 0.7f);
                    if (NBDirector.Instance != null) NBDirector.Instance.Note("barricade");
                }
            }
        }

        /// The door event hits the crate: it holds, then it's shoved back into the room.
        public void Knocked()
        {
            InPlace = false;
            target = Blocking + new Vector3(-0.55f, 0, 0.1f);
            StartCoroutine(Home2());
        }

        IEnumerator Home2() { yield return new WaitForSeconds(1.2f); target = Home; }
    }

    /// An old radio on the toolbox [E]. Static and music cover your breathing and footsteps,
    /// but it uses power. At 3:30 it turns on by itself with a broadcast nobody should hear.
    public class NBRadio : MonoBehaviour
    {
        public static NBRadio Instance { get; private set; }
        public static Vector3 Pos = new Vector3(1.95f, 0.245f, 0.42f);
        public float powerDrain = 0.0007f;
        public bool On { get; private set; }
        public string Broadcast { get; private set; }
        public float BroadcastLeft { get; private set; }
        AudioSource src;
        NBNightManager night;
        Light dial;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var model = GameObject.Find("RadioModel"); // detailed scan placed by the scene builder
            Pos = model != null ? model.transform.position : NBSurface.Snap(Pos);
            var root = new GameObject("Radio").transform;
            root.position = Pos;
            root.rotation = Quaternion.Euler(0, -90f, 0);
            var body = NBMat.Lit(new Color(0.35f, 0.22f, 0.12f), 0f, 0.5f);
            var grille = NBMat.Lit(new Color(0.12f, 0.1f, 0.08f), 0.3f, 0.3f);
            var dialMat = NBMat.Emissive(new Color(0.9f, 0.7f, 0.3f), new Color(1f, 0.6f, 0.2f), 0.8f);
            NBProp.Box("Case", root, new Vector3(0, 0.08f, 0), new Vector3(0.26f, 0.16f, 0.1f), body, false);
            NBProp.Box("Grille", root, new Vector3(-0.05f, 0.08f, 0.051f), new Vector3(0.12f, 0.11f, 0.004f), grille, false);
            NBProp.Box("Dial", root, new Vector3(0.07f, 0.1f, 0.051f), new Vector3(0.08f, 0.03f, 0.004f), dialMat, false);
            NBProp.Cyl("Antenna", root, new Vector3(0.1f, 0.3f, -0.03f), new Vector3(0.006f, 0.15f, 0.006f), grille, new Vector3(0, 0, -15));
            dial = NBProp.PointLight(root, new Vector3(0.07f, 0.1f, 0.12f), new Color(1f, 0.6f, 0.2f), 0f, 0.8f);
            src = root.gameObject.AddComponent<AudioSource>();
            src.clip = NBSfx.RadioLoop();
            src.loop = true; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.maxDistance = 9f; src.minDistance = 0.5f; src.volume = 0.5f;
            var u = root.gameObject.AddComponent<NBUsable>();
            u.range = 1.6f;
            u.promptFunc = () => NBLoc.T(On ? "sc_radio_off" : "sc_radio_on");
            u.onUse = () => Set(!On);
            if (model != null)
                foreach (var n in new[] { "Case", "Grille", "Dial", "Antenna" })
                {
                    var t = root.Find(n);
                    var rr = t != null ? t.GetComponent<Renderer>() : null;
                    if (rr != null) rr.enabled = false; // keep colliders for use, show the scan instead
                }
        }

        public void Set(bool on)
        {
            if (on && (night.Power <= 0f || night.BreakerTripped)) { NBStingers.Instance.Ui(NBStingers.Instance.lockClick, 0.4f); return; }
            On = on;
            NBStingers.At(NBStingers.Instance.lockClick, Pos, 0.7f, 6f);
            if (on) src.Play(); else src.Stop();
        }

        void Update()
        {
            if (night == null || src == null) return;
            if (On && (night.BreakerTripped || night.Power <= 0f || night.State != NBNightManager.GameState.Playing)) Set(false);
            if (On && night.Running) night.SetPower(night.Power - powerDrain * Time.deltaTime);
            dial.intensity = On ? 0.25f : 0f;
            BroadcastLeft -= Time.deltaTime;
        }

        /// How much it hides the player's noise (0 = not at all).
        public float Masking(Vector3 player) { return On && Vector3.Distance(player, Pos) < 5f ? 0.6f : 0f; }

        /// It switches itself on, and UNIT-7's voice is on every frequency.
        public IEnumerator SelfBroadcast()
        {
            if (night.BreakerTripped) yield break;
            if (!On) { On = true; src.Play(); }
            src.volume = 0.9f;
            NBStingers.Instance.Play(NBSting.Drop, 0.6f);
            yield return new WaitForSeconds(2.5f);
            Broadcast = NBLoc.T("v_radio");
            BroadcastLeft = 7f;
            var clip = NBVoice.Load("v_radio");
            if (clip != null) NBStingers.At(clip, Pos, 1f, 12f, 0.85f);
            night.AddLog("UNIT-7: " + Broadcast);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("radio-broadcast");
            yield return new WaitForSeconds(7f);
            src.volume = 0.5f;
        }
    }

    /// The red emergency stop on UNIT-7's back. Freeze it with the flash, get behind it, hold [E].
    /// It works twice. The second time, UNIT-7 makes sure there won't be a third.
    public class NBEStop : MonoBehaviour
    {
        public static NBEStop Instance { get; private set; }
        public int usesLeft = 2;
        NBNightManager night;
        Transform button;
        NBUsable usable;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        void Build()
        {
            var robot = night.robot;
            if (robot == null || robot.Body == null || robot.Body.torso == null) return;
            var red = NBMat.Emissive(new Color(0.8f, 0.05f, 0.03f), new Color(1f, 0.05f, 0.02f), 0.5f);
            var yellow = NBMat.Lit(new Color(0.9f, 0.75f, 0.05f), 0f, 0.4f);
            button = new GameObject("EStop").transform;
            button.SetParent(robot.Body.torso, false);
            button.localPosition = new Vector3(0, 0.38f, -0.1f);
            NBProp.Cyl("Collar", button, Vector3.zero, new Vector3(0.07f, 0.008f, 0.07f), yellow, new Vector3(90, 0, 0));
            NBProp.Cyl("Button", button, new Vector3(0, 0, -0.012f), new Vector3(0.045f, 0.012f, 0.045f), red, new Vector3(90, 0, 0));
            usable = button.gameObject.AddComponent<NBUsable>();
            usable.range = 1.4f;
            usable.holdSeconds = 1.1f;
            usable.canUse = CanPress;
            usable.promptFunc = () => NBLoc.T("sc_estop");
            usable.onUse = Press;
        }

        bool CanPress()
        {
            var robot = night.robot;
            if (robot == null || robot.Attacking || usesLeft <= 0) return false;
            bool frozen = robot.FreezeTime > 0f || (NBChase.Instance != null && NBChase.Instance.Active && NBChase.Instance.Stunned);
            if (!frozen) return false;
            Vector3 toPlayer = night.player.transform.position - robot.transform.position; toPlayer.y = 0;
            return Vector3.Dot(robot.transform.forward, toPlayer.normalized) < -0.2f; // you're behind it
        }

        void Press()
        {
            usesLeft--;
            var robot = night.robot;
            NBStingers.At(NBStingers.Instance.fuseClunk, button.position, 1f, 10f);
            robot.PlayGlitch(1f);
            night.PlayPowerDown();
            night.AddAwareness(-0.05f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("estop");
            if (NBChase.Instance != null && NBChase.Instance.Active) NBChase.Instance.EndChase(false);
            else StartCoroutine(Reset(robot));
            StartCoroutine(After());
        }

        IEnumerator Reset(NBRobot robot)
        {
            night.ForceBlackout(0.6f);
            yield return new WaitForSeconds(0.15f);
            if (!robot.Scripted && !robot.Attacking) robot.SnapTo(0);
        }

        IEnumerator After()
        {
            yield return new WaitForSeconds(4f);
            if (!night.Running) yield break;
            if (usesLeft == 1) night.Say("v_estop1");
            else
            {
                night.Say("v_estop2");
                if (button != null) { NBStingers.At(NBStingers.Instance.sparks, button.position, 0.8f, 10f); Destroy(button.gameObject); }
            }
        }

        void Update()
        {
            if (night == null) return;
            if (button == null && usesLeft > 0 && night.robot != null && night.robot.Body != null && night.robot.Body.IsBuilt) Build();
        }
    }

    /// Ratchet straps by UNIT-7's chair. While it sits there and you watch it, hold [E] to strap it down:
    /// it can't move for a while. Then it snaps them.
    public class NBStraps : MonoBehaviour
    {
        public static NBStraps Instance { get; private set; }
        public int straps = 2;
        public float holdTime = 70f;
        public bool Active { get; private set; }
        static readonly Vector3 ChairPos = new Vector3(-1.9f, 0f, -2.3f);
        NBNightManager night;
        GameObject visual;
        float left;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var black = NBMat.Lit(new Color(0.05f, 0.05f, 0.06f), 0f, 0.3f);
            var orange = NBMat.Lit(new Color(0.9f, 0.4f, 0.05f), 0f, 0.4f);
            var coil = new GameObject("StrapCoil").transform;
            coil.position = ChairPos + new Vector3(0.45f, 0f, 0.3f);
            NBProp.Cyl("Coil", coil, new Vector3(0, 0.04f, 0), new Vector3(0.18f, 0.04f, 0.18f), orange);
            NBProp.Box("Ratchet", coil, new Vector3(0.05f, 0.09f, 0), new Vector3(0.08f, 0.03f, 0.05f), black, false);
            var u = coil.gameObject.AddComponent<NBUsable>();
            u.range = 2.2f;
            u.holdSeconds = 2.5f;
            u.canUse = () => !Active && straps > 0 && night.robot != null && night.robot.PoseIndex == 0 && night.robot.IsSeenByPlayer() && !night.robot.Scripted;
            u.promptFunc = () => NBLoc.T("sc_strap", straps);
            u.onUse = Strap;
        }

        void Strap()
        {
            var robot = night.robot;
            straps--;
            Active = true;
            left = holdTime * Mathf.Lerp(1f, 0.55f, night.Awareness);
            robot.FreezeTime = left;
            NBStingers.At(NBStingers.Instance.lockClick, robot.transform.position + Vector3.up, 1f, 8f, 0.7f);
            var black = NBMat.Lit(new Color(0.9f, 0.4f, 0.05f), 0f, 0.4f);
            visual = new GameObject("Straps");
            visual.transform.SetParent(robot.Body.torso, false);
            NBProp.Box("StrapChest", visual.transform, new Vector3(0, 0.3f, 0), new Vector3(0.36f, 0.04f, 0.26f), black, false);
            NBProp.Box("StrapWaist", visual.transform, new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.04f, 0.24f), black, false);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("strapped");
        }

        void Update()
        {
            if (!Active || night == null) return;
            var robot = night.robot;
            left -= Time.deltaTime;
            if (robot.PoseIndex != 0 || robot.Scripted || robot.Attacking) { Clear(false); return; }
            robot.FreezeTime = Mathf.Max(robot.FreezeTime, 0.5f);
            if (left <= 0f) StartCoroutine(Snap());
        }

        IEnumerator Snap()
        {
            Active = false;
            var robot = night.robot;
            if (NBRobotAnims.Instance != null) NBRobotAnims.Instance.Play("spasm");
            NBStingers.At(NBStingers.Instance.doorBang, robot.transform.position + Vector3.up, 0.9f, 12f, 1.4f);
            yield return new WaitForSeconds(0.8f);
            Clear(true);
            if (night.Running) night.Say("v_straps");
        }

        public void Break() { if (Active) StartCoroutine(Snap()); }

        void Clear(bool snapped)
        {
            Active = false;
            if (night.robot != null) night.robot.FreezeTime = 0f;
            if (visual != null) Destroy(visual);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("straps-broke");
        }
    }

    /// An old wall phone next to the desk. It rings twice tonight. The caller sounds exactly like you.
    public class NBPhoneCall : MonoBehaviour
    {
        public static NBPhoneCall Instance { get; private set; }
        public static readonly Vector3 Pos = new Vector3(-1.5f, 1.35f, 2.96f);
        public bool Ringing { get; private set; }
        public string Line { get; private set; }
        public float LineLeft { get; private set; }
        NBNightManager night;
        AudioSource ring, voice;
        Transform handset;
        bool answered;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var root = new GameObject("WallPhone").transform;
            root.position = Pos;
            root.rotation = Quaternion.Euler(0, 180f, 0); // faces -Z, into the room
            var beige = NBMat.Lit(new Color(0.75f, 0.7f, 0.6f), 0f, 0.5f);
            var dark = NBMat.Lit(new Color(0.15f, 0.14f, 0.12f), 0f, 0.4f);
            NBProp.Box("Base", root, new Vector3(0, 0, 0.02f), new Vector3(0.14f, 0.22f, 0.05f), beige, false);
            NBProp.Cyl("Dial", root, new Vector3(0, -0.04f, 0.047f), new Vector3(0.08f, 0.004f, 0.08f), dark, new Vector3(90, 0, 0));
            handset = new GameObject("Handset").transform;
            handset.SetParent(root, false);
            handset.localPosition = new Vector3(0, 0.05f, 0.06f);
            NBProp.Box("Grip", handset, Vector3.zero, new Vector3(0.04f, 0.2f, 0.035f), beige, false);
            NBProp.Cyl("Cord", root, new Vector3(0.05f, -0.2f, 0.04f), new Vector3(0.008f, 0.12f, 0.008f), dark);
            ring = root.gameObject.AddComponent<AudioSource>();
            ring.clip = NBSfx.PhoneRing(); ring.loop = true; ring.spatialBlend = 1f; ring.maxDistance = 16f; ring.rolloffMode = AudioRolloffMode.Linear;
            voice = new GameObject("PhoneVoice").AddComponent<AudioSource>();
            voice.spatialBlend = 0f; voice.volume = 0.9f;
            var lp = voice.gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 3200f;
            var hp = voice.gameObject.AddComponent<AudioHighPassFilter>(); hp.cutoffFrequency = 450f;
            var dist = voice.gameObject.AddComponent<AudioDistortionFilter>(); dist.distortionLevel = 0.25f;
            var u = root.gameObject.AddComponent<NBUsable>();
            u.range = 1.9f;
            u.canUse = () => Ringing;
            u.promptFunc = () => NBLoc.T("sc_phone_answer");
            u.onUse = () => answered = true;
        }

        void Update() { LineLeft -= Time.deltaTime; }

        /// call: 1 = night 46 warning, 2 = "it's next to you".
        public IEnumerator Call(int call)
        {
            if (Ringing) yield break;
            Ringing = true; answered = false;
            ring.Play();
            if (NBDirector.Instance != null) NBDirector.Instance.Note("phone-ring");
            float t = 0f;
            while (t < 16f && !answered && night.State == NBNightManager.GameState.Playing) { t += Time.deltaTime; yield return null; }
            ring.Stop();
            Ringing = false;
            if (!answered)
            {
                night.AddAwareness(0.03f);
                if (night.Running) night.Say("v_answer");
                yield break;
            }
            NBStingers.At(NBStingers.Instance.lockClick, Pos, 0.8f, 6f);
            handset.localPosition = new Vector3(0, 0.05f, 0.2f);
            string[] keys = call == 1 ? new[] { "p_call1", "p_call2", "p_call3" } : new[] { "p_call4", "p_call5" };
            foreach (var k in keys)
            {
                if (night.State != NBNightManager.GameState.Playing) break;
                var clip = NBThoughts.Load(k);
                Line = NBLoc.T(k);
                float len = clip != null ? clip.length : 1.4f + Line.Length * 0.06f;
                LineLeft = len + 0.4f;
                if (clip != null) { voice.pitch = 0.93f; voice.PlayOneShot(clip); }
                yield return new WaitForSeconds(len + 0.6f);
            }
            NBStingers.Instance.Ui(NBStingers.Instance.phoneBuzz, 0.2f); // dial tone-ish
            handset.localPosition = new Vector3(0, 0.05f, 0.06f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note(call == 1 ? "phone-call1" : "phone-call2");
            if (call == 2 && night.Running && NBExtraScares.Instance != null) { yield return new WaitForSeconds(0.6f); NBExtraScares.Instance.Play("behind"); }
        }
    }

    /// UNIT-6's head, on top of the crates. You scrapped it two years ago. It still blinks.
    /// Late in the night it turns to watch you when you look away.
    public class NBUnit6 : MonoBehaviour
    {
        public static NBUnit6 Instance { get; private set; }
        public static Vector3 Pos = new Vector3(2.1f, 0.85f, -0.8f);
        Transform head;
        Renderer eyeL, eyeR;
        Material eyeMat;
        NBNightManager night;
        float blinkT = 20f, glow;
        Quaternion baseRot;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var metal = NBMat.Lit(new Color(0.25f, 0.24f, 0.22f), 0.85f, 0.45f);
            var white = NBMat.Lit(new Color(0.85f, 0.83f, 0.78f), 0f, 0.8f);
            eyeMat = NBMat.Emissive(new Color(0.02f, 0.02f, 0.02f), new Color(1f, 0.1f, 0.05f), 0f);
            Pos = NBSurface.Snap(Pos);
            head = new GameObject("UNIT-6_Head").transform;
            head.position = Pos;
            head.rotation = Quaternion.Euler(0, -120f, 12f);
            baseRot = head.rotation;
            var skull = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(skull.GetComponent<Collider>());
            skull.transform.SetParent(head, false);
            skull.transform.localPosition = new Vector3(0, 0.1f, 0);
            skull.transform.localScale = new Vector3(0.17f, 0.2f, 0.18f);
            skull.GetComponent<Renderer>().sharedMaterial = metal;
            NBProp.Box("Jaw", head, new Vector3(0, 0.02f, 0.04f), new Vector3(0.12f, 0.04f, 0.1f), metal, false);
            foreach (float x in new[] { -0.035f, 0.035f })
            {
                var e = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(e.GetComponent<Collider>());
                e.transform.SetParent(head, false);
                e.transform.localPosition = new Vector3(x, 0.12f, 0.08f);
                e.transform.localScale = Vector3.one * 0.035f;
                e.GetComponent<Renderer>().sharedMaterial = white;
                var p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(e.transform, false);
                p.transform.localPosition = new Vector3(0, 0, 0.42f);
                p.transform.localScale = Vector3.one * 0.4f;
                var r = p.GetComponent<Renderer>(); r.sharedMaterial = eyeMat;
                if (x < 0) eyeL = r; else eyeR = r;
            }
            NBProp.Cyl("Cables", head, new Vector3(0, -0.02f, -0.02f), new Vector3(0.03f, 0.03f, 0.03f), metal);
            var u = head.gameObject.AddComponent<NBUsable>();
            u.range = 1.6f;
            u.promptFunc = () => NBLoc.T("sc_unit6");
            u.onUse = () => { if (NBDirector.Instance != null) NBDirector.Instance.Note("unit6"); NBDirector.Instance?.Hint(NBLoc.T("sc_unit6_look"), 5f); };
        }

        bool Seen()
        {
            var cam = night.player != null ? night.player.cam : null;
            if (cam == null) return false;
            Vector3 v = cam.WorldToViewportPoint(head.position);
            return v.z > 0 && v.x > 0.05f && v.x < 0.95f && v.y > 0.05f && v.y < 0.95f;
        }

        void Update()
        {
            if (night == null || head == null) return;
            bool playing = night.State == NBNightManager.GameState.Playing;
            // a blink of red, now and then (more often later), mostly when you're not quite looking
            blinkT -= Time.deltaTime * (playing ? 1f + night.Hour * 0.4f : 0.3f);
            if (blinkT <= 0f) { blinkT = Random.Range(12f, 30f); glow = 1f; if (Seen() && playing && NBDirector.Instance != null) NBDirector.Instance.Note("unit6-blink"); }
            glow = Mathf.MoveTowards(glow, 0f, Time.deltaTime * 2.5f);
            NBMat.SetEmission(eyeMat, new Color(1f, 0.1f, 0.05f) * glow * 4f);
            // from 4 AM it turns to face you whenever you look away
            if (playing && night.Hour >= 4 && !Seen())
            {
                Vector3 d = night.player.cam.transform.position - head.position; d.y = 0;
                head.rotation = Quaternion.LookRotation(d.normalized, Vector3.up) * Quaternion.Euler(0, 0, 12f);
            }
        }
    }
}
