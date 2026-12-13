using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// Story beats on the walk from the factory doors to the bus stop (Uzbek subtitles only). Final order:
    /// 0. outside the jammed factory doors: UNIT-7 pounds from inside, the doors shudder, dust falls, metal fingers poke
    ///    through the gap; the pounding fades, then silence. Heavy breathing on the camera.
    /// 1. relief: fog, a far dog, a far siren; the gate slides open; the loudspeaker horn crackles with your own voice.
    /// 2. a distant crash: a window high on the factory shatters, glass rains down. It got out another way. Stalk begins.
    /// 3. stalking (NBStreetGame), with two mid scares: an abandoned car's headlights flick on and light it far too close;
    ///    a silhouette in a lit window that is dark when you look again.
    /// 4. the bus stop: the payphone rings, [E] reaches for it, and it is right behind you (NBStreetGame.Attack).
    public class NBStreetBeats : MonoBehaviour
    {
        public NBStreetGame game;

        [Header("0. Factory doors")]
        public Transform doorL, doorR;          // the two leaves (non-static), pivot at the hinge side
        public Transform fingers;               // metal fingers poking through the gap (hidden until a hit)
        public ParticleSystem doorDust;
        public AudioClip doorHit;               // heavy metal thud
        public int doorHits = 4;

        [Header("1. Gate + loudspeaker")]
        public Transform gate;                  // the sliding gate (non-static), open position as built
        public Vector3 gateClosedOffset = new Vector3(-7f, 0f, 0f);
        public float gateOpenTime = 5f, gateTriggerZ = -8f;
        public AudioClip gateClip;
        public Transform horn;
        public AudioClip hornBed;               // chime + echo (sound pack)
        public string hornVoiceKey = "p_call4"; // the hero's own line ("U ayni yoningda turibdi."), through the horn
        public AudioClip sirenFar;

        [Header("2. The window crash")]
        public float crashZ = 26f;
        public Transform crashWindow;           // where the glass bursts out, high on the factory
        public GameObject windowIntact, windowBroken;
        public ParticleSystem glassBurst;
        public AudioClip crashClip;

        [Header("3. Mid scares")]
        public Light[] carLights;
        public Renderer[] carLenses;
        public Transform carRobotMark;
        public float carTriggerZ = 146f;
        public AudioClip sting;
        public GameObject windowLit, windowDark;
        public float windowFromZ = 118f;

        [Header("4. Payphone")]
        public Transform phone;
        public float phoneReach = 2.4f;
        public AudioClip servo;

        public bool DoorsStarted { get; private set; }

        void OnEnable()
        {
            // robots off: the lit window stays a plain lit window (no figure behind the tulle)
            if (!NBStreetGame.RobotsEnabled && windowLit != null) { var sil = windowLit.transform.Find("Silhouette"); if (sil != null) sil.gameObject.SetActive(false); }
        }

        string sub = ""; float subUntil, subA; string prompt = "";
        Font font;
        AudioSource doorSrc, hornSrc, phoneSrc, carSrc, crashSrc;
        bool crashDone, carDone, windowDone, ringing;
        float windowSeen, breathe;
        static readonly int EmId = Shader.PropertyToID("_EmissionColor");

        float PZ => game != null && game.player != null ? game.player.transform.position.z : 0f;

        void Start()
        {
            if (game == null) game = FindFirstObjectByType<NBStreetGame>();
            font = Resources.Load<Font>("NBMono");
            doorSrc = MakeSource(doorL, 4f, 60f, 1f);
            hornSrc = MakeSource(horn, 3f, 70f, 0.9f);
            phoneSrc = MakeSource(phone, 1f, 16f, 0.85f);
            carSrc = MakeSource(carRobotMark, 2f, 40f, 1f);
            crashSrc = MakeSource(crashWindow, 20f, 260f, 1f);
            if (hornSrc != null)
            {
                hornSrc.gameObject.AddComponent<AudioHighPassFilter>().cutoffFrequency = 700f;
                hornSrc.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 2600f;
                hornSrc.gameObject.AddComponent<AudioDistortionFilter>().distortionLevel = 0.55f;
                var ec = hornSrc.gameObject.AddComponent<AudioEchoFilter>(); ec.delay = 420f; ec.decayRatio = 0.45f; ec.wetMix = 0.55f;
            }
            SetCarLights(0f);
            if (windowLit != null) windowLit.SetActive(true);
            if (windowDark != null) windowDark.SetActive(false);
            if (windowIntact != null) windowIntact.SetActive(true);
            if (windowBroken != null) windowBroken.SetActive(false);
            if (fingers != null) fingers.gameObject.SetActive(false);
            if (gate != null) StartCoroutine(Gate());
        }

        AudioSource MakeSource(Transform at, float min, float max, float vol)
        {
            if (at == null) return null;
            var g = new GameObject("BeatSource"); g.transform.SetParent(at, false);
            var s = g.AddComponent<AudioSource>();
            s.spatialBlend = 1f; s.minDistance = min; s.maxDistance = max; s.rolloffMode = AudioRolloffMode.Linear; s.dopplerLevel = 0f; s.playOnAwake = false; s.volume = vol;
            return s;
        }

        // ---------------- 0 ----------------
        public void StartDoors() { if (DoorsStarted) return; DoorsStarted = true; StartCoroutine(Doors()); }

        IEnumerator Doors()
        {
            breathe = 1f;
            Quaternion l0 = doorL != null ? doorL.localRotation : Quaternion.identity, r0 = doorR != null ? doorR.localRotation : Quaternion.identity;
            yield return new WaitForSeconds(0.8f);
            for (int i = 0; i < doorHits; i++)
            {
                float k = 1f - i / (float)(doorHits + 1);              // fading
                if (doorSrc != null && doorHit != null) { doorSrc.pitch = Random.Range(0.85f, 1f); doorSrc.PlayOneShot(doorHit, k); }
                if (doorDust != null) doorDust.Emit(Mathf.RoundToInt(40 * k));
                if (game.player != null) game.player.Shake(0.25f * k);
                if (fingers != null && i == 1) fingers.gameObject.SetActive(true);
                for (float t = 0; t < 0.35f; t += Time.deltaTime)
                {
                    float b = Mathf.Sin(t / 0.35f * Mathf.PI) * 2.2f * k;   // the leaves bulge outward a little
                    if (doorL != null) doorL.localRotation = l0 * Quaternion.Euler(0, -b, 0);
                    if (doorR != null) doorR.localRotation = r0 * Quaternion.Euler(0, b, 0);
                    yield return null;
                }
                if (fingers != null && i == 2) fingers.gameObject.SetActive(false);
                yield return new WaitForSeconds(Random.Range(0.9f, 1.6f) + i * 0.4f);
            }
            if (fingers != null) fingers.gameObject.SetActive(false);
            // silence. Then breath settles
            Subtitle("...", 2f);
            for (float t = 0; t < 6f; t += Time.deltaTime) { breathe = Mathf.Lerp(1f, 0.25f, t / 6f); yield return null; }
            yield return new WaitForSeconds(4f);
            if (sirenFar != null && NBStreetAudio.Instance != null) NBStreetAudio.Instance.PlayFar(sirenFar, 0.3f);
        }

        void LateUpdate()
        {
            // heavy breathing right after the doors: the head rises and falls and rolls a little (no hands)
            if (game != null && game.player != null)
            {
                float t = Time.time;
                game.player.EyeOffset = Mathf.Sin(t * 2.1f) * 0.025f * breathe;
                game.player.Roll = Mathf.Sin(t * 1.05f) * 1.1f * breathe;
            }
        }

        // ---------------- 1 ----------------
        IEnumerator Gate()
        {
            Vector3 open = gate.position, closed = open + gateClosedOffset;
            gate.position = closed;
            while (PZ < gateTriggerZ) yield return null;
            if (gateClip != null) AudioSource.PlayClipAtPoint(gateClip, open, 0.8f);
            for (float t = 0; t < gateOpenTime; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / gateOpenTime);
                gate.position = Vector3.Lerp(closed, open, k) + Vector3.up * (Mathf.PerlinNoise(t * 9f, 0.3f) - 0.5f) * 0.006f;
                yield return null;
            }
            gate.position = open;
            while (PZ < 1f) yield return null;
            yield return new WaitForSeconds(1.8f);
            if (hornSrc != null)
            {
                if (hornBed != null) hornSrc.PlayOneShot(hornBed, 0.7f);
                yield return new WaitForSeconds(2.2f);
                var voice = NBVoice.Load(hornVoiceKey);
                if (voice != null) { hornSrc.pitch = 0.93f; hornSrc.PlayOneShot(voice, 1f); }
            }
            Subtitle("...u ayni...", 1.4f);
            yield return new WaitForSeconds(1.5f);
            Subtitle("...yoningda... turibdi...", 2.6f);
        }

        // ---------------- per frame ----------------
        /// The middle of the street: the stalk (escape path) or the plain walk (UNIT-7 locked in).
        bool Roaming => game.State == NBStreetGame.Phase.Stalk || (!game.unit7EscapesLater && game.State == NBStreetGame.Phase.Walk);

        void Update()
        {
            if (game == null) return;
            subA = Mathf.MoveTowards(subA, Time.time < subUntil ? 1f : 0f, Time.deltaTime * 2.5f);
            prompt = "";

            if (!crashDone && game.unit7EscapesLater && PZ > crashZ && game.State == NBStreetGame.Phase.Walk) { crashDone = true; StartCoroutine(Crash()); }
            if (!carDone && Roaming && PZ > carTriggerZ) { carDone = true; StartCoroutine(CarLights()); }
            if (!windowDone && windowLit != null && PZ > windowFromZ && Roaming && NBStreetGame.RobotsEnabled)
            {
                if (InView(windowLit.transform.position)) windowSeen += Time.deltaTime;
                else if (windowSeen > 1.2f) { windowDone = true; windowLit.SetActive(false); if (windowDark != null) windowDark.SetActive(true); }
            }
            if (ringing && phone != null && game.player != null)
            {
                Vector3 d = game.player.transform.position - phone.position; d.y = 0f;
                if (d.magnitude < phoneReach)
                {
                    prompt = "[E] go'shakni ko'tarish";
                    if (NBReadable.PressedE()) { ringing = false; if (phoneSrc != null) phoneSrc.Stop(); game.PhoneReached(); }
                }
            }
        }

        bool InView(Vector3 p)
        {
            var cam = game.player != null ? game.player.cam : Camera.main;
            if (cam == null) return false;
            Vector3 v = cam.WorldToViewportPoint(p);
            return v.z > 0f && v.x > 0.1f && v.x < 0.9f && v.y > 0.1f && v.y < 0.9f;
        }

        // ---------------- 2 ----------------
        IEnumerator Crash()
        {
            if (crashSrc != null && crashClip != null) crashSrc.PlayOneShot(crashClip, 1f);
            if (windowIntact != null) windowIntact.SetActive(false);
            if (windowBroken != null) windowBroken.SetActive(true);
            if (glassBurst != null) glassBurst.Play();
            if (game.player != null) game.player.Shake(0.15f);
            yield return new WaitForSeconds(1.2f);
            game.BeginStalkFromBehind();
        }

        // ---------------- 3 ----------------
        IEnumerator CarLights()
        {
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Duck(0.12f, 3.5f);
            yield return new WaitForSeconds(1.6f);
            var robot = game.robot;
            Vector3 keepPos = robot != null ? robot.transform.position : Vector3.zero;
            Quaternion keepRot = robot != null ? robot.transform.rotation : Quaternion.identity;
            bool keepHidden = robot == null || robot.Hidden;
            if (NBStreetGame.RobotsEnabled && robot != null && carRobotMark != null && game.player != null) { robot.Place(carRobotMark.position, game.player.transform.position); robot.Show(); }
            float[] seq = { 1f, 0f, 1f, 0.3f, 1f };
            foreach (float k in seq) { SetCarLights(k); yield return new WaitForSeconds(0.07f + Random.value * 0.06f); }
            if (sting != null && carSrc != null && NBStreetHooks.CanSting()) { NBStreetHooks.MarkSting(); carSrc.PlayOneShot(sting, NBStreetHooks.StingVolume); }
            if (game.player != null) game.player.Shake(0.35f);
            for (float t = 0; t < 1.5f; t += Time.deltaTime) { SetCarLights(0.85f + Mathf.PerlinNoise(t * 20f, 1f) * 0.15f); yield return null; }
            SetCarLights(0.2f); yield return new WaitForSeconds(0.06f); SetCarLights(0f);
            yield return new WaitForSeconds(0.25f);
            if (NBStreetGame.RobotsEnabled && robot != null) { robot.transform.SetPositionAndRotation(keepPos, keepRot); if (keepHidden) robot.Hide(); }
            if (NBStreetAudio.Instance != null) NBStreetAudio.Instance.Duck(1f, 4f);
        }

        void SetCarLights(float k)
        {
            if (carLights != null) foreach (var l in carLights) if (l != null) { l.enabled = k > 0.01f; l.intensity = 60f * k; }
            if (carLenses != null)
            {
                var mpb = new MaterialPropertyBlock();
                foreach (var r in carLenses) if (r != null) { r.GetPropertyBlock(mpb); mpb.SetColor(EmId, new Color(1f, 0.85f, 0.6f) * 4f * k); r.SetPropertyBlock(mpb); }
            }
        }

        // ---------------- 4 ----------------
        public void RingFinal() { if (!ringing) StartCoroutine(Ring()); }

        IEnumerator Ring()
        {
            ringing = true;
            var ring = RingClip();
            while (ringing)
            {
                if (phoneSrc != null) phoneSrc.PlayOneShot(ring, 0.9f);
                for (float t = 0; t < 4f && ringing; t += Time.deltaTime) yield return null;
            }
        }

        public void Subtitle(string text, float seconds) { sub = text; subUntil = Time.time + seconds; }

        static AudioClip ringClip;
        /// Old payphone bell: two short bursts of a hammered bell (synthesised, no files).
        static AudioClip RingClip()
        {
            if (ringClip != null) return ringClip;
            int sr = 22050, n = sr * 2;
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                bool on = (t < 0.45f) || (t > 0.65f && t < 1.1f);
                if (!on) continue;
                float strike = Mathf.Repeat(t, 0.04f) / 0.04f;
                float env = Mathf.Exp(-strike * 4f);
                d[i] = env * (Mathf.Sin(2 * Mathf.PI * 1180f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 1630f * t) * 0.3f + Mathf.Sin(2 * Mathf.PI * 2350f * t) * 0.15f) * 0.6f;
            }
            ringClip = AudioClip.Create("payphone_ring", n, 1, sr, false); ringClip.SetData(d, 0);
            return ringClip;
        }

        void OnGUI()
        {
            float w = Screen.width, h = Screen.height, k = h / 1080f;
            GUI.depth = -90;
            var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(30 * k), wordWrap = true };
            if (font != null) st.font = font;
            if (subA > 0.01f && !string.IsNullOrEmpty(sub))
            {
                GUI.color = new Color(0f, 0f, 0f, subA * 0.6f);
                GUI.Label(new Rect(w * 0.15f + 2 * k, h * 0.80f + 2 * k, w * 0.7f, 80 * k), sub, st);
                GUI.color = new Color(0.9f, 0.88f, 0.82f, subA);
                GUI.Label(new Rect(w * 0.15f, h * 0.80f, w * 0.7f, 80 * k), sub, st);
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
