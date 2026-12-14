using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Story v1 (night 214): flags that decide the ending, and the three handshake offers.
    /// The robot's new left hand rests palm-up on its knee; [E] shakes it.
    [DefaultExecutionOrder(-40)]
    public class NBStoryV1 : MonoBehaviour
    {
        public static NBStoryV1 Instance { get; private set; }

        // ending flags
        public bool shookHand, shookAt0559, pulledSpeaker;
        public bool[] realFound = new bool[3];
        public bool[] videosWatched = new bool[3];
        public int RealFoundCount { get { int n = 0; foreach (var b in realFound) if (b) n++; return n; } }

        /// Offers: game minute it opens, how long (real seconds) the hand stays out.
        static readonly float[] OfferAt = { 20f, 180f, 359f };
        const float OfferSeconds = 30f;
        int offer = -1; float offerLeft; bool[] offered = new bool[3];
        NBNightManager night; NBUsable shake;

        public float GameMinutes => night != null ? night.Elapsed / night.secondsPerHour * 60f : 0f;
        public bool HandOut => offer >= 0 && offerLeft > 0f;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            shake = new GameObject("ShakeHand").AddComponent<NBUsable>();
            shake.range = 1.6f;
            shake.promptFunc = () => NBLoc.T("act_shake");
            shake.canUse = () => HandOut && night.Running;
            shake.onUse = Shake;
            BuildProps();
        }

        // ------------------------------------------------------------ props
        Transform speaker, marker, notepad, dictaphone, cornerCam; NBUsable speakerUse, markerUse, chestUse, dictUse, archiveUse, mugsUse;
        bool speakerCarried, speakerOnRobot, markerGiven, mugsCounted, eventDone312, dictPlayed, archiveRunning, liveDone;
        Material Mat(Color c, float sm = 0.3f, float met = 0f) { return NBMat.Lit(c, met, sm); }

        void BuildProps()
        {
            var root = new GameObject("StoryV1_Props").transform;
            var metal = Mat(new Color(0.22f, 0.23f, 0.25f), 0.45f, 0.6f);
            var dark = Mat(new Color(0.06f, 0.06f, 0.07f), 0.3f);
            var wood = Mat(new Color(0.45f, 0.32f, 0.2f), 0.25f);
            var white = Mat(new Color(0.85f, 0.85f, 0.83f), 0.5f);

            // the shelf of 213 mugs, in neat rows, on the west wall (one combined mesh)
            var shelf = new GameObject("MugShelf").transform; shelf.SetParent(root, false);
            float x0 = -2.47f, z0 = -2.0f, z1 = -0.45f;
            for (int r = 0; r < 7; r++) NBProp.Box("Board" + r, shelf, new Vector3(x0 + 0.13f, 0.48f + r * 0.24f, (z0 + z1) / 2), new Vector3(0.26f, 0.02f, z1 - z0), wood, r == 0);
            NBProp.Box("SideA", shelf, new Vector3(x0 + 0.13f, 1.2f, z0 - 0.01f), new Vector3(0.26f, 1.5f, 0.02f), wood);
            NBProp.Box("SideB", shelf, new Vector3(x0 + 0.13f, 1.2f, z1 + 0.01f), new Vector3(0.26f, 1.5f, 0.02f), wood);
            var mugMesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var combine = new System.Collections.Generic.List<CombineInstance>();
            int n = 0;
            for (int r = 0; r < 7 && n < 213; r++)
                for (int d = 0; d < 2 && n < 213; d++)
                    for (int i = 0; i < 16 && n < 213; i++, n++)
                    {
                        var pos = new Vector3(x0 + 0.07f + d * 0.11f, 0.49f + r * 0.24f + 0.045f, z0 + 0.06f + i * 0.096f);
                        combine.Add(new CombineInstance { mesh = mugMesh, transform = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(0.075f, 0.045f, 0.075f)) });
                    }
            var mugs = new GameObject("Mugs213"); mugs.transform.SetParent(shelf, false);
            var mm = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mm.CombineMeshes(combine.ToArray(), true, true);
            mugs.AddComponent<MeshFilter>().sharedMesh = mm; mugs.AddComponent<MeshRenderer>().sharedMaterial = white;
            mugsUse = new GameObject("MugsUse").AddComponent<NBUsable>(); mugsUse.transform.position = new Vector3(x0 + 0.2f, 1.2f, (z0 + z1) / 2);
            mugsUse.range = 1.8f; mugsUse.promptFunc = () => NBLoc.T("act_count"); mugsUse.canUse = () => !mugsCounted && night.Running;
            mugsUse.onUse = () => { mugsCounted = true; Thought("p_mugs"); };

            // the speaker module, on the lowest shelf
            speaker = NBProp.Box("SpeakerModule", root, new Vector3(x0 + 0.13f, 0.56f, z1 + 0.15f), new Vector3(0.11f, 0.11f, 0.11f), dark, false).transform;
            NBProp.Cyl("Cone", speaker, new Vector3(0.056f, 0, 0), new Vector3(0.07f, 0.004f, 0.07f), metal, new Vector3(0, 0, 90));
            speakerUse = speaker.gameObject.AddComponent<NBUsable>(); speakerUse.range = 1.7f;
            speakerUse.promptFunc = () => NBLoc.T("act_take"); speakerUse.canUse = () => night.Hour >= 1 && !speakerCarried && !speakerOnRobot && night.Running;
            speakerUse.onUse = () => { speakerCarried = true; speaker.gameObject.SetActive(false); Typer(NBLoc.T("tab_s2")); };
            chestUse = new GameObject("RobotChest").AddComponent<NBUsable>(); chestUse.range = 1.5f;
            chestUse.promptFunc = () => speakerOnRobot ? NBLoc.T("act_pull") : NBLoc.T("act_install");
            chestUse.canUse = () => night.Running && ((speakerCarried && !speakerOnRobot) || (speakerOnRobot && !pulledSpeaker && night.Hour >= 2));
            chestUse.onUse = () => { if (!speakerOnRobot) StartCoroutine(InstallSpeaker()); else PullSpeaker(); };

            // marker on the desk, notepad on its knee
            marker = NBProp.Cyl("Marker", root, new Vector3(0.18f, 0.775f, 2.5f), new Vector3(0.016f, 0.065f, 0.016f), Mat(new Color(0.7f, 0.05f, 0.04f)), new Vector3(0, 0, 90)).transform;
            markerUse = marker.gameObject.AddComponent<NBUsable>(); markerUse.range = 1.5f;
            markerUse.promptFunc = () => NBLoc.T("act_give"); markerUse.canUse = () => night.Hour >= 2 && !markerGiven && night.Running;
            markerUse.onUse = () => StartCoroutine(GiveMarker());

            // the "Clean Slate" helmet on a hook by the door
            var helmet = new GameObject("CleanSlateHelmet").transform; helmet.SetParent(root, false); helmet.position = new Vector3(2.38f, 1.55f, -1.2f);
            var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(shell.GetComponent<Collider>()); shell.transform.SetParent(helmet, false);
            shell.transform.localScale = new Vector3(0.24f, 0.28f, 0.26f); shell.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.12f, 0.12f, 0.13f), 0.55f, 0.4f);
            NBProp.Box("Visor", helmet, new Vector3(-0.1f, -0.02f, 0), new Vector3(0.05f, 0.09f, 0.17f), Mat(new Color(0.02f, 0.03f, 0.03f), 0.9f), false);
            for (int w = 0; w < 4; w++) NBProp.Cyl("Wire" + w, helmet, new Vector3(0.05f, 0.18f + w * 0.0f, -0.05f + w * 0.03f), new Vector3(0.008f, 0.35f, 0.008f), Mat(new Color(0.1f + w * 0.2f, 0.1f, 0.12f)), new Vector3(0, 0, 8f * w));
            NBProp.Box("Hook", helmet, new Vector3(0.11f, 0.12f, 0), new Vector3(0.03f, 0.02f, 0.02f), metal, false);

            // palm scanner + intercom by the door
            NBProp.Box("PalmScanner", root, new Vector3(2.47f, 1.2f, -2.62f), new Vector3(0.04f, 0.2f, 0.15f), dark, false);
            NBProp.Box("PalmGlass", root, new Vector3(2.448f, 1.2f, -2.62f), new Vector3(0.005f, 0.16f, 0.11f), NBMat.Emissive(new Color(0.05f, 0.1f, 0.12f), new Color(0.1f, 0.5f, 0.6f), 0.6f), false);
            NBProp.Box("Intercom", root, new Vector3(2.47f, 1.48f, -2.62f), new Vector3(0.04f, 0.12f, 0.09f), metal, false);

            // the corner camera with a red LED (south-west corner, looking at the desk)
            cornerCam = new GameObject("CornerCam").transform; cornerCam.SetParent(root, false);
            cornerCam.position = new Vector3(-2.3f, 2.5f, -2.45f); cornerCam.LookAt(new Vector3(0.6f, 0.9f, 2.0f));
            NBProp.Box("Body", cornerCam, Vector3.zero, new Vector3(0.09f, 0.08f, 0.16f), Mat(new Color(0.8f, 0.8f, 0.78f), 0.4f), false);
            NBProp.Box("LED", cornerCam, new Vector3(0.03f, 0.03f, 0.081f), new Vector3(0.012f, 0.012f, 0.004f), NBMat.Emissive(Color.black, new Color(1f, 0.05f, 0.03f), 3f), false);

            // the dictaphone (appears at 03:12)
            dictaphone = NBProp.Box("Dictaphone", root, new Vector3(0.35f, 0.77f, 2.45f), new Vector3(0.045f, 0.018f, 0.11f), dark, false).transform;
            dictLed = NBProp.Box("Led", dictaphone, new Vector3(0, 0.01f, 0.04f), new Vector3(0.008f, 0.004f, 0.008f), NBMat.Emissive(Color.black, new Color(1f, 0.1f, 0.05f), 4f), false);
            dictaphone.gameObject.SetActive(false);
            dictUse = dictaphone.gameObject.AddComponent<NBUsable>(); dictUse.range = 1.5f;
            dictUse.promptFunc = () => NBLoc.T("act_listen"); dictUse.canUse = () => !dictPlayed && night.Running;
            dictUse.onUse = () => { dictPlayed = true; Thought("dict_213"); };

            // ARCHIVE on the laptop (05:00)
            archiveUse = new GameObject("ArchiveUse").AddComponent<NBUsable>();
            archiveUse.range = 1.4f; archiveUse.promptFunc = () => NBLoc.T("act_archive");
            archiveUse.canUse = () => night.Hour >= 5 && !archiveRunning && !liveDone && night.Running;
            archiveUse.onUse = () => StartCoroutine(Archive());
        }
        GameObject dictLed;

        // ------------------------------------------------------------ helpers
        void Thought(string key) { if (NBThoughts.Instance != null) NBThoughts.Instance.SayNow(key); }
        void Typer(string text) { NBRobotTyper.Type(text); }
        static AudioClip Clip(string path) { return Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/" + path); }
        static AudioSource Play3D(AudioClip c, Vector3 at, float vol = 1f, float maxDist = 10f)
        {
            if (c == null) return null;
            var g = new GameObject("v_" + c.name); g.transform.position = at;
            var a = g.AddComponent<AudioSource>(); a.clip = c; a.spatialBlend = 1f; a.minDistance = 0.6f; a.maxDistance = maxDist; a.rolloffMode = AudioRolloffMode.Linear; a.volume = vol * NBMenu.VoiceVolume; a.Play();
            Destroy(g, c.length + 0.2f); return a;
        }
        static AudioSource Play2D(AudioClip c, float vol = 1f)
        {
            if (c == null) return null;
            var g = new GameObject("v_" + c.name); var a = g.AddComponent<AudioSource>(); a.clip = c; a.spatialBlend = 0f; a.volume = vol * NBMenu.VoiceVolume; a.Play();
            Destroy(g, c.length + 0.2f); return a;
        }
        IEnumerator WaitFor(float s) { for (float t = 0; t < s; t += Time.deltaTime) yield return null; }

        // ------------------------------------------------------------ Act 2: the voice module
        IEnumerator InstallSpeaker()
        {
            speakerCarried = false; speakerOnRobot = true;
            var r = night.robot;
            r.PlayServo(0.4f);
            yield return WaitFor(2.5f);
            // the first thing it says, through the new speaker: his own voice
            var clip = Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/r_salokh1");   // salokh's recorded robot voice
            if (clip == null) clip = Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/player/p_n214");
            if (night.RobotVoice != null) night.RobotVoice.PlayRaw(clip, 1f);
            yield return WaitFor(clip != null ? clip.length + 0.6f : 2f);
            NBStingers.At(NBAudio.KeyClick(), r.HeadPos, 0.6f, 6f, 0.8f);
            yield return WaitFor(0.8f);
            night.Say("r_wrongvoice");
            yield return WaitFor(3f);
            Thought("p_myvoice");
            yield return WaitFor(25f);
            Typer(NBLoc.T("note_fake1"));
        }

        void PullSpeaker()
        {
            pulledSpeaker = true; speakerOnRobot = false;
            night.robot.PlayGlitch(0.6f);
            NBStingers.At(NBAudio.KeyClick(), night.robot.HeadPos, 0.8f, 6f, 0.6f);
            speaker.gameObject.SetActive(true);
            speaker.position = night.robot.transform.position + night.robot.transform.forward * 0.5f + Vector3.up * 0.06f;
            Debug.Log("NBSTORY pulled speaker");
        }

        // ------------------------------------------------------------ Act 3: marker + notepad
        IEnumerator GiveMarker()
        {
            markerGiven = true; marker.gameObject.SetActive(false);
            var r = night.robot; var b = r.Body;
            Typer(NBLoc.T("tab_s3"));
            var pad = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(pad.GetComponent<Collider>());
            Vector3 knee = b.kneeR != null ? b.kneeR.position : r.transform.position + Vector3.up * 0.5f;
            pad.transform.position = knee + Vector3.up * 0.05f + r.transform.forward * 0.05f;
            pad.transform.rotation = Quaternion.LookRotation(Vector3.down, r.transform.forward); pad.transform.localScale = new Vector3(0.15f, 0.2f, 1f);
            pad.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.93f, 0.92f, 0.88f), 0.1f);
            notepad = pad.transform;
            yield return WaitFor(1.5f);
            for (int i = 0; i < 6; i++) { r.PlayServo(0.12f); NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.15f); yield return WaitFor(0.5f); }
            var tg = new GameObject("Ink"); tg.transform.SetParent(pad.transform, false); tg.transform.localPosition = new Vector3(0, 0, -0.002f);
            var tm = tg.AddComponent<TextMesh>(); tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.text = "AZIZ"; tm.fontSize = 64; tm.characterSize = 0.006f; tm.anchor = TextAnchor.MiddleCenter; tm.color = new Color(0.65f, 0.04f, 0.03f);
            tm.fontStyle = FontStyle.Italic; tg.transform.localRotation = Quaternion.Euler(0, 0, 10f);
            tg.GetComponent<MeshRenderer>().material = tm.font.material;
            yield return WaitFor(2f);
            Thought("p_mywriting");
        }

        // ------------------------------------------------------------ 03:12
        IEnumerator Event0312()
        {
            eventDone312 = true;
            var r = night.robot; var b = r.Body;
            NBTension.DeadAir(2f);
            yield return WaitFor(1.2f);
            night.CineLamp = 0f; night.PlayPowerDown();
            NBFlashlight.Jammed = true;
            yield return WaitFor(1.5f);
            for (int i = 0; i < 4; i++) { NBStingers.At(NBAudio.KeyClick(), r.transform.position + Vector3.up * 1.1f, 0.9f, 8f, 0.7f); yield return WaitFor(Random.Range(0.6f, 0.9f)); }
            yield return WaitFor(1.4f);
            NBFlashlight.Jammed = false;
            // the light comes back: its arm lies on the desk, palm up, next to a blinking dictaphone
            Transform arm = FindDeep(r.transform, "ShoulderL");
            if (arm != null) arm.localScale = Vector3.one * 1e-4f;
            var loose = NBLooseArm.Instance;
            if (loose != null) loose.ShowOnDeskPalmUp(new Vector3(0.75f, 0.79f, 2.42f));
            dictaphone.gameObject.SetActive(true);
            night.CineLamp = -1f; night.PlayBuzz();
            Typer(NBLoc.T("r_helped"));
            Debug.Log("NBSTORY 03:12");
            // when you look back at it, the arm is on it again
            float t = 0f;
            while (t < 40f) { t += Time.deltaTime; if (!r.IsSeenByPlayer() && t > 4f) break; yield return null; }
            while (r.IsSeenByPlayer()) yield return null;
            if (arm != null) arm.localScale = Vector3.one;
            if (loose != null) loose.Hide();
        }

        static Transform FindDeep(Transform root, string name) { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t; return null; }

        // ------------------------------------------------------------ Act 5: the archive
        IEnumerator Archive()
        {
            archiveRunning = true;
            var cam = new GameObject("ArchiveCam").AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(cornerCam.position + cornerCam.forward * 0.1f, cornerCam.rotation);
            cam.fieldOfView = 62f; cam.depth = -5; cam.targetTexture = new RenderTexture(640, 400, 16);
            night.SetScreenFeed(cam.targetTexture);
            string[] titles = { "ARXIV  001", "ARXIV  097", "ARXIV  213  05:59" };
            for (int v = 0; v < 3; v++)
            {
                Typer(titles[v]);
                var oldAmb = RenderSettings.ambientLight;
                if (v == 0) { night.CineLamp = 1f; night.LampDim = 1.6f; }         // night 001: a bright, clean room
                yield return WaitFor(1.2f);
                if (v == 0) { var a = Play2D(Clip("rah_001"), 0.8f); yield return WaitFor(a != null ? a.clip.length + 0.5f : 4f); }
                else if (v == 1) { NBStingers.Instance.Ui(NBStingers.Instance.laugh, 0.15f); yield return WaitFor(4f); }   // he laughs with it, far away on the recording
                else { yield return WaitFor(1.5f); var a = Play2D(Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/player/p_thanks_vid"), 0.7f); yield return WaitFor(a != null ? a.clip.length + 0.8f : 3f); }
                night.LampDim = 1f; night.CineLamp = -1f;
                videosWatched[v] = true;
                yield return WaitFor(0.8f);
            }
            // NIGHT 214 - LIVE: in the corner camera, it is standing right behind you
            Typer("214  —  LIVE");
            var r = night.robot; var p = night.player;
            Vector3 home = r.transform.position; Quaternion homeR = r.transform.rotation;
            r.Scripted = true;
            r.SnapTo(2);
            Vector3 behind = p.transform.position - p.transform.forward * 0.55f; behind.y = home.y;
            r.transform.position = behind; r.transform.rotation = Quaternion.LookRotation(p.transform.forward, Vector3.up);
            NBTension.DeadAir(5f);
            for (int i = 0; i < 6; i++) { night.PlayHeart(0.3f + i * 0.08f); yield return WaitFor(0.8f); }
            // you turn around: it's in its chair, as if it never moved
            while (!(Vector3.Dot(p.cam.transform.forward, (behind - p.cam.transform.position).normalized) > 0.2f)) { yield return null; if (!night.Running) break; }
            r.transform.SetPositionAndRotation(home, homeR); r.SnapTo(0); r.Scripted = false;
            night.Spike(0.5f);
            night.SetScreenFeed(null);
            Destroy(cam.targetTexture); Destroy(cam.gameObject);
            liveDone = true; archiveRunning = false;
            yield return WaitFor(1.5f);
            Thought("p_turn2");
        }

        float lastBreaker;
        bool breakerWas, avLampDone;
        /// The intro ends with the hand on its knee: that is offer #1.
        public void OpenOffer(int i)
        {
            if (i < 0 || i >= OfferAt.Length || offered[i]) return;
            offered[i] = true; offer = i; offerLeft = OfferSeconds;
        }

        void Update()
        {
            if (night == null || night.State != NBNightManager.GameState.Playing) return;
            for (int i = 0; i < OfferAt.Length; i++)
                if (!offered[i] && GameMinutes >= OfferAt[i]) OpenOffer(i);
            if (HandOut && night.Running) offerLeft -= Time.deltaTime;
            if (!eventDone312 && GameMinutes >= 191.9f && night.Running) StartCoroutine(Event0312());
            // the blackout at the fuse box: its voice, his voice, from the dark corner behind you
            if (night.BreakerTripped && !breakerWas && !avLampDone) { avLampDone = true; StartCoroutine(AvLamp()); }
            breakerWas = night.BreakerTripped;
            if (dictLed != null && dictaphone.gameObject.activeSelf) dictLed.SetActive(!dictPlayed && Mathf.Repeat(Time.time, 1f) < 0.5f);
            if (chestUse != null && night.robot != null && night.robot.Body != null && night.robot.Body.torso != null)
                chestUse.transform.position = night.robot.Body.torso.position + Vector3.up * 0.1f + night.robot.transform.forward * 0.15f;
            if (archiveUse != null && night.laptop != null) archiveUse.transform.position = night.laptop.position + Vector3.up * 0.15f;
            int h = night.Hour;
            if (h != lastHourSeen) { lastHourSeen = h; OnHour(h); }
        }
        int lastHourSeen = -1;

        void OnHour(int h)
        {
            switch (h)
            {
                case 1: Typer(NBLoc.T("tab_s2")); break;
                case 2: Typer(NBLoc.T("tab_s3")); break;
                case 3: Typer(NBLoc.T("tab_s3b")); break;
                case 4: Typer(NBLoc.T("tab_s4")); StartCoroutine(Later(20f, () => Typer(NBLoc.T("note_fake2")))); break;
            }
        }
        IEnumerator Later(float s, System.Action a) { yield return WaitFor(s); a(); }

        IEnumerator AvLamp()
        {
            yield return WaitFor(3f);
            var p = night.player;
            Vector3 corner = new Vector3(-2.2f, 1.4f, -2.4f);
            if (p != null) corner = p.transform.position - p.transform.forward * 2.2f + Vector3.up * 1.2f;
            Play3D(Clip("av_lamp"), NBRoom.Clamp(corner), 0.9f, 9f);
        }

        void LateUpdate()
        {
            var r = night != null ? night.robot : null;
            if (r == null || r.Body == null) return;
            var b = r.Body;
            if (HandOut && !r.Attacking && r.PoseIndex == 0)
            {
                // resting on the knee, palm up
                if (b.shoulderL != null) b.shoulderL.localRotation = Quaternion.Euler(-34f, 0f, 14f);
                if (b.elbowL != null) b.elbowL.localRotation = Quaternion.Euler(-62f, 0f, 0f);
            }
            if (shake != null)
            {
                Vector3 p = b.elbowL != null ? b.elbowL.position + b.elbowL.up * -0.22f : r.transform.position + Vector3.up * 0.6f;
                shake.transform.position = p;
            }
        }

        void Shake()
        {
            shookHand = true;
            if (offer == 2) shookAt0559 = true;
            offerLeft = 0f;
            var r = night.robot;
            r.PlayServo(0.5f);
            night.Spike(0.35f);
            night.Say("r_thanks");
            night.AddLog("UNIT-7: " + NBLoc.T("r_thanks"));
            Debug.Log("NBSTORY shook hand at offer " + offer);
        }

        /// 06:00: the intercom, then one of four endings.
        public IEnumerator RunEnding()
        {
            night.InCutscene = true;
            var r = night.robot; var p = night.player;
            Vector3 door = NBRoom.DoorCenter + Vector3.up * 1.5f;
            var e = DecideEnding();
            Debug.Log("NBSTORY ending " + e + " real=" + RealFoundCount + " shook=" + shookHand + " at0559=" + shookAt0559 + " speaker=" + pulledSpeaker);
            yield return WaitFor(1.5f);
            var a = Play3D(Clip("ic_morning"), door, 1f, 12f); yield return WaitFor(a != null ? a.clip.length + 1f : 4f);
            string title, card;
            switch (e)
            {
                case EndingV1.NewOperator:
                    r.Scripted = true; r.SnapTo(2); r.PlayServo(0.8f);
                    yield return WaitFor(2f);
                    a = Play3D(Clip("ic_ok"), door, 1f, 12f); yield return WaitFor(a != null ? a.clip.length + 0.8f : 2.5f);
                    if (NBStingers.Instance != null) NBStingers.At(NBStingers.Instance.doorCreak, door, 0.6f, 12f, 0.9f);
                    yield return WaitFor(1.5f);
                    a = Play3D(Clip("grd_morning"), NBRoom.Outside + Vector3.up * 1.6f, 0.8f, 14f); yield return WaitFor(a != null ? a.clip.length + 0.5f : 2.5f);
                    night.Say("av_bye"); yield return WaitFor(3f);
                    title = "end_newop_t"; card = "end_newop_card"; break;
                case EndingV1.Morning:
                    a = Play3D(Clip("ic_ok"), door, 1f, 12f); yield return WaitFor(a != null ? a.clip.length + 0.8f : 2.5f);
                    if (NBStingers.Instance != null) NBStingers.At(NBStingers.Instance.doorCreak, door, 0.7f, 12f, 0.9f);
                    yield return WaitFor(1.5f);
                    a = Play3D(Clip("grd_morning"), NBRoom.Outside + Vector3.up * 1.6f, 0.8f, 14f); yield return WaitFor(a != null ? a.clip.length + 0.5f : 2.5f);
                    title = "end_morning_t"; card = "end_morning_card"; break;
                case EndingV1.Hand:
                    night.Say("r_213"); yield return WaitFor(6f);
                    r.PlayGlitch(0.8f); night.Spike(0.5f);
                    if (cornerCam != null) cornerCam.gameObject.SetActive(false);   // it smashes the corner camera
                    yield return WaitFor(1.5f);
                    a = Play3D(Clip("ic_two_ok"), door, 1f, 12f); yield return WaitFor(a != null ? a.clip.length + 1f : 3f);
                    title = "end_hand_t"; card = "end_hand_card"; break;
                default:
                    Thought("p_here"); yield return WaitFor(2.5f);
                    night.Say("av_here"); yield return WaitFor(2.5f);
                    a = Play3D(Clip("ic_two"), door, 1f, 12f); yield return WaitFor(a != null ? a.clip.length + 1f : 3f);
                    title = "end_loop_t"; card = "end_loop_card"; break;
            }
            night.InCutscene = false;
            night.SetEnd(NBLoc.T(title), NBLoc.T(card) + "\n\n" + NBLoc.T("tbc"));
        }

        public enum EndingV1 { Hand, NewOperator, Morning, Night215 }
        public EndingV1 DecideEnding()
        {
            bool allVideos = videosWatched[0] && videosWatched[1] && videosWatched[2];
            if (RealFoundCount == 3 && allVideos && shookAt0559) return EndingV1.Hand;
            if (shookHand) return EndingV1.NewOperator;
            if (RealFoundCount >= 2 && pulledSpeaker) return EndingV1.Morning;
            return EndingV1.Night215;
        }
    }
}
