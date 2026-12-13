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
            Sub("...hech kim yo'q. Hammasi qayerda?", 3.5f);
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

            // 5. step in
            if (sitting) yield return Sit(p, false);
            float t0 = Time.time; bool askedAgain = false;
            while (true)
            {
                Vector3 door = (doorL != null ? (doorL.position + doorR.position) * 0.5f : bus.position);
                Vector3 d = door - p.transform.position; d.y = 0;
                prompt = d.magnitude < 3.6f ? "[E] avtobusga chiqish" : "";
                if ((prompt != "" && NBReadable.PressedE()) || Time.time - t0 > 30f || (AutoPlay && Time.time - t0 > 1.2f)) break;
                if (!askedAgain && Time.time - t0 > 14f) { askedAgain = true; StartCoroutine(Speak(1, "Iltimos, o'tiring.", 1.8f)); }
                yield return null;
            }
            prompt = "";
            yield return Board(p);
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
            Sub("...chiroqlar?", 2f);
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
            yield return Speak(0, "Salom. Siz kutgan avtobus keldi.", 3f);
            yield return new WaitForSeconds(0.35f);
            yield return Speak(1, "Iltimos, o'tiring.", 1.8f, false);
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
            p.Roll = 0f; p.EyeOffset = -0.45f; SetStage("seated");
            if (reflection != null && p.cam != null) { reflection.source = p.cam; reflection.enabled = true; }
            if (partition != null && p.cam != null) { partition.source = p.cam; partition.enabled = true; }
            if (busInterior != null && cabinLoop == null)
            {
                cabinLoop = bus.gameObject.AddComponent<AudioSource>(); cabinLoop.clip = busInterior; cabinLoop.loop = true; cabinLoop.spatialBlend = 0f; cabinLoop.volume = 0.55f; cabinLoop.Play();
            }
            if (sitBreath != null) AudioSource.PlayClipAtPoint(sitBreath, p.transform.position, 0.5f);
            p.InputLocked = false;                 // look around, seated
            // doors close, it rises from the kneel, the display changes, it pulls away
            yield return Speak(2, "Eshiklar yopilmoqda.", 1.8f);
            yield return Doors(false);
            for (float t = 0; t < 1f; t += Time.deltaTime) { float k = 1f - Mathf.SmoothStep(0f, 1f, t); bodyDrop = 0.075f * k; bodyRoll = -1.6f * k; p.Teleport(seatPoint.position); yield return null; }
            if (display != null && displayNext != null)
            {
                var mpb = new MaterialPropertyBlock(); display.GetPropertyBlock(mpb);
                mpb.SetTexture("_BaseMap", displayNext); mpb.SetTexture("_EmissionMap", displayNext); display.SetPropertyBlock(mpb);
            }
            if (audio != null) audio.Duck(0.1f, 2f);
            Vector3 start = bus.position; float v = 0f, dist = 0f, prevV = 0f;
            bool spoke = false, reflected = false;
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
                if (!spoke && ride > 2.5f) { spoke = true; StartCoroutine(Speak(3, "Keyingi bekat: uy.", 2.2f)); }
                if (!reflected && ride > 9f)
                {
                    reflected = true;
                    // the light stutters; in the dark window: one of them, sitting right behind you
                    var r = game.robot;
                    var ag = r.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null) ag.enabled = false;
                    r.transform.SetParent(busBody != null ? busBody : bus, true);
                    // it sits right behind you; you only see it in the window (the mirror camera shows the real cabin)
                    r.Place(robotSeat.position, robotSeat.position + robotSeat.forward);
                    r.transform.rotation = robotSeat.rotation;
                    for (int i = 0; i < 5; i++) { SetInterior(i % 2 == 0 ? 0.25f : 1f); yield return new WaitForSeconds(0.07f); p.Teleport(seatPoint.position); }
                    SetInterior(0.55f);
                    Transform look = r.head != null ? r.head : r.transform;
                    var mirrorRef = partition != null ? partition : reflection;
                    if (mirrorRef != null)
                    {
                        // where its head appears in the glass ahead: the head mirrored across the partition plane (just over your shoulder)
                        var lt = new GameObject("ReflectionLook").transform; lt.SetParent(busBody != null ? busBody : bus, false);
                        Vector3 n = mirrorRef.transform.forward, pp = mirrorRef.transform.position, hpos = look.position;
                        lt.position = hpos - 2f * Vector3.Dot(hpos - pp, n) * n;
                        look = lt;
                    }
                    p.ForceLook(look, 2.4f, 3.2f);           // your eyes drift to the window
                    SetStage("reflection");
                    if (audio != null) audio.Sting(0.55f);
                    float hold = 0f;
                    while (hold < 2.6f) { hold += Time.deltaTime; dist += v * Time.deltaTime; bus.position = start + bus.forward * dist; p.Teleport(seatPoint.position); yield return null; }
                    // it is not a reflection: it is right behind you
                    p.InputLocked = true;
                    p.ForceLook(r.head != null ? r.head : r.transform, 1.6f, 4.2f);   // you turn
                    for (float tt = 0; tt < 1.4f; tt += Time.deltaTime) { dist += v * Time.deltaTime; bus.position = start + bus.forward * dist; p.Teleport(seatPoint.position); yield return null; }
                    if (reflection != null) reflection.enabled = false;
                    if (partition != null) partition.enabled = false;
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

        void SetInterior(float k)
        {
            if (interior != null) foreach (var l in interior) if (l != null) { l.enabled = k > 0.01f; l.intensity = 6f * k; }
            if (interiorLamps != null)
            {
                var mpb = new MaterialPropertyBlock();
                foreach (var r in interiorLamps) if (r != null) { r.GetPropertyBlock(mpb); mpb.SetColor(EmId, new Color(0.85f, 0.95f, 1f) * 2.2f * k); r.SetPropertyBlock(mpb); }
            }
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
            ovCam.text = "KAM-07   \u25CF REC"; ovQ.text = "";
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
