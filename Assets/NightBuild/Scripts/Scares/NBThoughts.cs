using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// The engineer's inner voice: short spoken thoughts with subtitles that react to what happens,
    /// so the player always knows what's going on. Also reads notes aloud and works out the on-screen objective.
    /// Clips: Resources/Voice/<lang>/player/<key>. A missing clip just shows the subtitle.
    public class NBThoughts : MonoBehaviour
    {
        public static NBThoughts Instance { get; private set; }
        public float volume = 0.9f;
        [Tooltip("Seconds of quiet after a line before an unimportant one may play.")]
        public float gap = 3.5f;

        public string Subtitle { get; private set; }
        public float SubtitleAlpha => Mathf.Clamp01(subLeft * 2f);
        public string Objective { get; private set; }

        NBNightManager night;
        AudioSource src;
        float subLeft, quietUntil;
        int playingPriority = -1;
        bool readingNote;

        struct Pending { public string key; public int priority; public float at; }
        readonly List<Pending> queue = new List<Pending>();
        readonly Dictionary<string, float> lastSaid = new Dictionary<string, float>();

        // polled state
        bool introDone, wasCutscene, wasBreaker, saidBattLow, saidBattDead, saidAware1, saidAware2, hadPending, wasUnread;
        int lastHour, lastSeenPose, lastPose, notesHeard;
        float lastPower = 1f, introAt = -1f;

        struct React { public string key; public int prio; public float delay, cooldown; }
        static readonly Dictionary<string, React> Reactions = new Dictionary<string, React>
        {
            // director events (random and set pieces)
            ["drum"] = R("p_drum", 1, 2.6f), ["whisper"] = R("p_whisper", 1, 3.6f), ["owl"] = R("p_owl", 1, 2f),
            ["mimic"] = R("p_mimic", 1, 3f), ["blinkmove"] = R("p_blink", 1, 1.3f), ["camfeed"] = R("p_camfeed", 1, 2f),
            ["typing"] = R("p_typing", 1, 3.2f), ["footsteps"] = R("p_footsteps", 1, 5.8f), ["wallknock"] = R("p_walls", 1, 4.5f),
            ["phone"] = R("p_phone", 1, 2.2f), ["eyes"] = R("p_eyes", 1, 0.8f), ["shadow"] = R("p_shadow", 1, 1f),
            ["webcam"] = R("p_webcam", 2, 1.2f), ["listen"] = R("p_listen", 2, 0.3f), ["neckstretch"] = R("p_neck", 1, 2.5f),
            ["spasm"] = R("p_spasm", 1, 1.8f), ["point"] = R("p_point", 1, 2.6f), ["wave"] = R("p_wave", 1, 1.6f),
            ["hands"] = R("p_hands", 1, 2.5f), ["rock"] = R("p_rock", 1, 2f), ["knock"] = R("p_knock", 1, 1.6f),
            ["headflip"] = R("p_headflip", 1, 2.3f), ["laugh"] = R("p_laugh", 1, 2f), ["fakecrash"] = R("p_crash", 2, 6.8f),
            ["door-knock"] = R("p_knockwho", 2, 3.5f), ["unlock"] = R("p_unlocked", 1, 1.4f),
            // system notes
            ["door-left"] = R("p_chairempty", 1, 2.5f), ["door-knocking"] = R("p_lockdoor", 3, 0.3f), ["door-held"] = R("p_doorheld", 2, 0.5f),
            ["door-locked"] = R("p_doorlocked", 1, 0.3f, 90f), ["photo-freeze"] = R("p_froze", 1, 0.6f, 150f), ["photo-ghost"] = R("p_ghostphoto", 3, 1.3f),
            ["no-film"] = R("p_nofilm", 1, 0.2f, 60f), ["hide"] = R("p_hide", 1, 0.3f, 60f), ["search-start"] = R("p_search", 3, 0.2f),
            ["search-safe"] = R("p_searchsafe", 2, 0.8f), ["chase-start"] = R("p_chase", 3, 0f), ["chase-survived"] = R("p_chasesafe", 2, 1f),
            ["listen-heard"] = R("p_heard", 2, 0.2f), ["behind-seen"] = R("p_behindseen", 2, 0.8f), ["shield"] = R("p_shield", 1, 1f, 120f),
            ["decoy"] = R("p_decoy", 1, 1.2f, 60f), ["barricade"] = R("p_barricade", 1, 0.3f, 60f), ["estop"] = R("p_estop", 2, 0.6f),
            ["strapped"] = R("p_strapped", 1, 0.5f), ["straps-broke"] = R("p_strapsbroke", 2, 0.5f), ["phone-ring"] = R("p_phonering", 2, 1.5f),
            ["phone-call1"] = R("p_callafter", 2, 0.8f), ["radio-broadcast"] = R("p_radio", 2, 7.5f), ["unit6"] = R("p_unit6", 1, 0.3f, 90f),
            ["unit6-blink"] = R("p_unit6blink", 1, 0.6f, 200f), ["pickup-Bolts"] = R("p_bolts", 1, 0.2f, 60f),
            ["pickup-Battery"] = R("p_battery", 1, 0.2f, 30f), ["pickup-Film"] = R("p_film", 1, 0.2f, 30f), ["pickup-Fuse"] = R("p_fuse", 1, 0.2f, 30f),
        };

        static React R(string key, int prio, float delay, float cooldown = 40f)
        {
            return new React { key = key, prio = prio, delay = delay, cooldown = cooldown };
        }

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.volume = volume;
            NBDirector.OnEvent += OnEvent;
        }

        void OnDestroy() { NBDirector.OnEvent -= OnEvent; }

        void OnEvent(string id)
        {
            if (Reactions.TryGetValue(id, out var r)) Think(r.key, r.prio, r.cooldown, r.delay);
        }

        /// Queue a thought. Higher priority interrupts lower; unimportant ones are dropped when it's busy.
        float lastAnyLine = -999f;

        public bool Think(string key, int priority = 1, float cooldown = 40f, float delay = 0f)
        {
            if (night == null || !NBLoc.Has(key)) return false;
            // like the film: he talks rarely. Big scares (priority 3) always get a reaction; anything else needs
            // 45-60 s of silence since his last line, and an ordinary line is never repeated in a night.
            if (lastSaid.TryGetValue(key, out float t) && (priority < 3 || Time.time - t < cooldown)) return false;
            float sinceAny = Time.time - lastAnyLine;
            // setting "Qahramon fikrlari": 0 yoniq / 1 kamroq / 2 o'chiq. The first 3 minutes (he explains the situation) always talk.
            int mode = Mode; bool early = Time.timeSinceLevelLoad < 180f + introEnd;
            if (!early && mode == 2) return false;
            float gapNeed = early ? (priority >= 2 ? 45f : 60f) : (mode == 1 ? 150f : 75f);
            if (!early && sinceAny < gapNeed) return false;   // reactions too: at least 60 s apart
            if (early && priority < 3 && sinceAny < gapNeed) return false;
            delay = Mathf.Max(delay, NBScreamer.SecondsSinceSting < 2.5f ? 2.5f - NBScreamer.SecondsSinceSting : 0f);   // never on top of a scare
            lastSaid[key] = Time.time;
            lastAnyLine = Time.time;
            queue.Add(new Pending { key = key, priority = priority, at = Time.time + delay });
            return true;
        }

        public void ReadNote(int id)
        {
            string key = "note_b" + id;
            var clip = Load(key);
            queue.Clear();
            readingNote = clip != null;
            if (clip == null) return;
            src.Stop();
            src.clip = clip;
            src.pitch = 1f;
            src.Play();
            playingPriority = 2;
            Subtitle = null;
        }

        public void StopReading()
        {
            if (readingNote) { src.Stop(); readingNote = false; playingPriority = -1; }
            notesHeard++;
            var notes = NBNotes.Instance;
            if (notes != null && notes.Found == notes.Total) Think("p_allnotes", 2, 999f, 1.2f);
            else if (notesHeard == 1) Think("p_note1", 1, 999f, 0.8f);
        }

        /// The teaser recorder keeps the engineer silent until the real voice lines are in.
        public static bool Muted;
        public static int Mode { get => PlayerPrefs.GetInt("nb_thoughts", 0); set { PlayerPrefs.SetInt("nb_thoughts", Mathf.Clamp(value, 0, 2)); } }
        public static readonly string[] ModeNames = { "yoniq", "kamroq", "o'chiq" };
        float introEnd;

        /// Scripted moments: say it now, over anything queued. Returns how long it lasts.
        public float SayNow(string key)
        {
            queue.Clear();
            var p = new Pending { key = key, priority = 3, at = Time.time };
            Play(p);
            lastSaid[key] = Time.time;
            return subLeft - 0.6f;
        }

        public static AudioClip Load(string key) { return Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/player/" + key); }

        void Play(Pending p)
        {
            var clip = Load(p.key);
            string text = NBLoc.T(p.key);
            float len = clip != null ? clip.length : 1.2f + text.Length * 0.06f;
            src.Stop();
            if (Muted) clip = null;
            if (clip != null) { src.clip = clip; src.pitch = 1f; src.volume = NBMenu.VoiceVolume; src.Play(); Debug.Log("NB voice: engineer says " + p.key); }
            Debug.Log($"NBVLINE t={Time.time:0.0} engineer {p.key} prio={p.priority} audio={(clip != null ? "yes" : "no")}");
            Subtitle = text;
            subLeft = len + 0.6f;
            playingPriority = p.priority;
            quietUntil = Time.time + len + gap;
        }

        void Update()
        {
            if (night == null) return;
            float dt = Time.deltaTime;
            subLeft -= dt;
            bool speaking = (src.isPlaying || subLeft > 0.3f);
            if (!speaking) { playingPriority = -1; readingNote = false; }
            bool playing = night.State == NBNightManager.GameState.Playing;
            if (!playing) { if (src.isPlaying && night.State != NBNightManager.GameState.Playing) src.Stop(); queue.Clear(); Objective = null; return; }

            if (NBStorySimple.On) Objective = null;
            else { Poll(); UpdateObjective(); }

            // a sting/kill just happened or is about to: he shuts up (duck to silence, drop chatter)
            if (NBScreamer.SecondsSinceSting < 2f && src.isPlaying && playingPriority < 3) { src.Stop(); Subtitle = null; subLeft = 0f; }
            // pick the best due line
            if (night.InCutscene) return;
            int best = -1;
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue[i].at > Time.time) continue;
                if (best < 0 || queue[i].priority > queue[best].priority) best = i;
            }
            if (best < 0) return;
            var p = queue[best];
            bool canPlay = p.priority > playingPriority && (p.priority >= 2 || (!speaking && Time.time >= quietUntil));
            if (readingNote && p.priority < 3) canPlay = false;
            if (canPlay) { queue.RemoveAt(best); Play(p); }
            // stale unimportant lines are dropped so reactions don't arrive late
            for (int i = queue.Count - 1; i >= 0; i--)
                if (queue[i].priority < 2 && Time.time - queue[i].at > 6f) queue.RemoveAt(i);
        }

        void Poll()
        {
            var robot = night.robot;

            // the spoken intro, right after the opening cutscene
            if (!introDone && night.Running)
            {
                if (introAt < 0f) introAt = Time.time + 1.2f;
                if (Time.time >= introAt)
                {
                    introDone = true;
                    // p_intro1 is spoken inside the opening scene now
                    lastAnyLine = Time.time;   // the opening scene already had his lines: start with silence
                }
            }

            // a cutscene that ends mid-night is the awakening
            if (wasCutscene && !night.InCutscene && night.Elapsed > 30f) Think("p_awake", 2, 999f, 0.5f);
            wasCutscene = night.InCutscene;
            if (!night.Running) return;

            if (night.Hour != lastHour) { lastHour = night.Hour; if (night.Hour >= 1 && night.Hour <= 5) Think("p_hour" + night.Hour, 1, 10f, 1.5f); }

            // robot position
            if (robot != null && !robot.Scripted && !robot.Peeking && !robot.Attacking)
            {
                if (robot.PoseIndex != lastPose)
                {
                    if (robot.AtLastPoint && !robot.IsSeenByPlayer() && !NBHiding.Hidden) Think("p_behind", 3, 20f, 0.4f);
                    lastPose = robot.PoseIndex;
                }
                if (robot.IsSeenByPlayer() && robot.PoseIndex != lastSeenPose)
                {
                    int n = robot.posePoints != null ? robot.posePoints.Length : 6;
                    if (robot.PoseIndex == 0 && lastSeenPose > 0) Think("p_backchair", 1, 60f, 0.3f);
                    else if (robot.PoseIndex > lastSeenPose)
                    {
                        if (robot.PoseIndex >= n - 2) Think("p_close", 2, 30f, 0.3f);
                        else Think("p_moved" + Random.Range(1, 4), 1, 25f, 0.3f);
                    }
                    lastSeenPose = robot.PoseIndex;
                }
            }

            // awareness
            if (!saidAware1 && night.Awareness > 0.35f) { saidAware1 = true; Think("p_aware1", 1, 999f, 3f); }
            if (!saidAware2 && night.Awareness > 0.62f) { saidAware2 = true; Think("p_aware2", 1, 999f, 3f); }

            // laptop messages
            bool pending = night.Pending != null;
            if (night.HasUnread && !wasUnread && pending) Think("p_newmsg", 1, 70f, 0.8f);
            if (hadPending && !pending && !night.TerminalOpen && night.Elapsed - night.Hour * night.secondsPerHour < 2f) Think("p_ignored", 1, 999f, 1f);
            wasUnread = night.HasUnread; hadPending = pending;

            // power
            float pw = night.Power;
            if (lastPower > 0.3f && pw <= 0.3f) Think("p_power30", 2, 999f);
            if (lastPower > 0.1f && pw <= 0.1f) Think("p_power10", 2, 999f);
            if (lastPower > 0f && pw <= 0f) Think("p_powerout", 2, 999f, 1.5f);
            lastPower = pw;
            if (night.BreakerTripped && !wasBreaker) Think("p_breaker", 2, 30f, 1.4f);
            if (!night.BreakerTripped && wasBreaker) Think("p_lightsback", 1, 30f, 0.4f);
            wasBreaker = night.BreakerTripped;

            // flashlight
            var fl = NBFlashlight.Instance;
            if (fl != null)
            {
                if (fl.On && fl.Battery < 0.15f && !saidBattLow) { saidBattLow = true; Think("p_battlow", 1, 999f); }
                if (fl.Battery > 0.3f) { saidBattLow = false; saidBattDead = false; }
                if (fl.Battery <= 0f && !saidBattDead) { saidBattDead = true; Think("p_battdead", 1, 999f); }
            }
        }

        void UpdateObjective()
        {
            string k = "obj_survive";
            var hide = NBHiding.Instance; var ch = NBChase.Instance; var x = NBExtraScares.Instance; var door = NBDoor.Instance;
            var fuse = NBFuseBox.Instance; var fl = NBFlashlight.Instance;
            if (hide != null && hide.Searching) k = "obj_search";
            else if (ch != null && ch.Active) k = "obj_chase";
            else if (x != null && x.Listening) k = "obj_listen";
            else if (NBPhoneCall.Instance != null && NBPhoneCall.Instance.Ringing) k = "obj_phone";
            else if (door != null && door.WantsIn && !door.Locked && !(NBBarricade.Instance != null && NBBarricade.Instance.InPlace)) k = "obj_door";
            else if (night.BreakerTripped) k = "obj_breaker";
            else if (night.Power <= 0f && fuse != null && fuse.spareFuses > 0) k = "obj_nopower";
            else if (night.Power < 0.15f) k = "obj_power";
            else if (night.Pending != null) k = "obj_answer";
            else if (fl != null && fl.Battery < 0.1f && !night.LampOn) k = "obj_battery";
            Objective = NBLoc.T(k);
        }
    }
}
