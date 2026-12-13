using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// The audio pack (Resources/Audio) wired into the hunt: zone beds, music by threat, robot
    /// steps/servo/freeze on 3D sources, screamers with the silence-then-hit recipe, false alarms.
    public class NBSoundtrack : MonoBehaviour
    {
        public static NBSoundtrack Instance { get; private set; }
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        public static AudioClip Clip(string path)
        {
            if (!cache.TryGetValue(path, out var c)) { c = Resources.Load<AudioClip>("Audio/" + path); cache[path] = c; if (c == null) Debug.LogWarning("NBSOUND missing " + path); }
            return c;
        }

        /// No immediate repeats (review item 26): never the same variation twice in a row per prefix.
        static readonly Dictionary<string, int> lastPick = new Dictionary<string, int>();
        public static AudioClip Pick(string prefix, int n)
        {
            int i = Random.Range(1, n + 1);
            if (n > 1 && lastPick.TryGetValue(prefix, out var prev) && prev == i) i = i % n + 1;
            lastPick[prefix] = i;
            return Clip(prefix + i.ToString("00"));
        }
        public static float MusicVolume = 1f, SfxVolume = 1f;   // loaded by NBPrefs

        AudioSource bedA, bedB, musA, musB, servoLoop, tinnitus;
        string bedName, musName;
        float duck = 1f, duckTarget = 1f, duckSpeed = 1f;
        public float bedVol = 0.55f, musVol = 0.45f;
        NBPlayer player; NBRobot robot;
        float falseT, lastSting = -100f; int lastStingN;

        public static NBSoundtrack Ensure(NBPlayer p, NBRobot r)
        {
            if (Instance == null) { var go = new GameObject("NBSoundtrack"); Instance = go.AddComponent<NBSoundtrack>(); }
            Instance.player = p; Instance.robot = r;
            return Instance;
        }

        AudioSource Src2D(string n, bool loop)
        {
            var a = new GameObject(n).AddComponent<AudioSource>(); a.transform.SetParent(transform, false);
            a.spatialBlend = 0f; a.loop = loop; a.playOnAwake = false; a.volume = 0f; a.priority = 10;
            return a;
        }

        void Awake()
        {
            bedA = Src2D("BedA", true); bedB = Src2D("BedB", true); musA = Src2D("MusA", true); musB = Src2D("MusB", true);
            tinnitus = Src2D("Tinnitus", false);
            falseT = Random.Range(40f, 70f);
        }

        // ---------------- zones ----------------
        public static string ZoneAt(Vector3 p)
        {
            if (p.y < -2f) return (p.x > 14f && p.x < 22f && p.z > -41f && p.z < -29f) ? "nb_amb_breaker_room" : "nb_amb_lab_basement";
            if (p.x < 2.7f) return "nb_amb_lab_basement";
            if (p.x > 12f && p.x < 42f && p.z > -30f && p.z < -5f) return "nb_amb_assembly_hall";
            if (p.x > 54f && p.x < 72f && p.z > -9f && p.z < 5f) return "nb_amb_server_hall";
            if (p.x > 22f && p.x < 28f && p.z > -0.65f && p.z < 8f) return "nb_amb_cctv_post";
            return "nb_amb_corridor";
        }

        void Crossfade(ref AudioSource a, ref AudioSource b, ref string cur, string path, float target, float secs)
        {
            if (cur != path)
            {
                cur = path;
                var t = a; a = b; b = t;   // a = the new one
                a.clip = path != null ? Clip(path) : null;
                if (a.clip != null) { a.time = Random.Range(0f, a.clip.length * 0.8f); a.Play(); }
            }
            float step = Time.deltaTime / Mathf.Max(0.05f, secs);
            a.volume = Mathf.MoveTowards(a.volume, a.clip != null ? target * duck : 0f, step * Mathf.Max(target, 0.01f));
            b.volume = Mathf.MoveTowards(b.volume, 0f, step * 0.6f);
            if (b.volume <= 0f && b.isPlaying) b.Stop();
        }

        /// prox x look at the nearest window (NBWindowMood): ducks the zone bed ~3 dB and the explore music so the window cue can breathe.
        public static float WindowLook;

        void Update()
        {
            if (player == null) return;
            duck = Mathf.MoveTowards(duck, duckTarget, Time.deltaTime * duckSpeed);
            var night = NBNightManager.Instance;
            bool ending = night != null && night.State == NBNightManager.GameState.Ending;
            Crossfade(ref bedA, ref bedB, ref bedName, ending ? null : "Ambience/" + ZoneAt(player.transform.position), bedVol * SfxVolume * (1f - 0.3f * WindowLook), 2.5f);

            // music by threat
            string mus = "Music/nb_mus_facility_explore";
            var h = NBHunter.Current;
            if (ending) mus = "Music/nb_mus_tbc";
            else if (h != null && h.Active)
            {
                float d = Vector3.Distance(h.transform.position, player.transform.position);
                if (h.Moving && h.State == "chase") mus = "Music/nb_mus_chase";
                else if (d < 25f || h.Moving) mus = "Music/nb_mus_hunt";
            }
            if (NBHunt.Instance != null && NBHunt.Instance.Dead) mus = null;
            Crossfade(ref musA, ref musB, ref musName, mus, musVol * MusicVolume * (mus == "Music/nb_mus_facility_explore" ? 1f - 0.6f * WindowLook : 1f), 1.5f);

            // false alarms: something moves somewhere else in the building
            if (h != null && h.Active && !ending)
            {
                falseT -= Time.deltaTime;
                if (falseT <= 0f)
                {
                    falseT = Random.Range(40f, 80f);
                    Vector3 pos = player.transform.position + Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.forward * Random.Range(6f, 14f);
                    Play3D(Pick("Scare/nb_scare_false_", 3), pos, 0.8f, 2f, 30f);
                }
            }
        }

        // ---------------- robot ----------------
        public static string FloorFor(Vector3 p)
        {
            if (p.y < -2f || p.x < 2.7f) return "concrete";
            if (p.x > 12f && p.x < 42f && p.z > -30f && p.z < -5f) return "concrete";
            return "tile";
        }

        public void RobotStep(Vector3 pos, bool run, float vol)
        {
            var c = run ? Pick("Robot/nb_robot_run_", 4) : Pick("Robot/nb_robot_step_" + FloorFor(pos) + "_", 4);
            Play3D(c, pos, vol, Random.Range(0.92f, 1.06f), 30f, 2f);
            if (Random.value < 0.25f) Play3D(Pick("Recorded/nb_rec_robot_step_", 3), pos, vol * 0.5f, Random.Range(0.9f, 1.05f), 30f, 2f);
        }

        public void RobotFreeze(Vector3 pos) => Play3D(Clip("Robot/nb_robot_freeze_lock"), pos, 0.8f, 1f, 25f, 2f);

        public void RobotServo(Transform robotT, bool moving)
        {
            if (servoLoop == null)
            {
                servoLoop = new GameObject("RobotServoLoop").AddComponent<AudioSource>();
                servoLoop.clip = Clip("Robot/nb_robot_servo_loop"); servoLoop.loop = true; servoLoop.spatialBlend = 1f;
                servoLoop.rolloffMode = AudioRolloffMode.Logarithmic; servoLoop.minDistance = 2f; servoLoop.maxDistance = 30f; servoLoop.dopplerLevel = 0f; servoLoop.volume = 0f;
                if (servoLoop.clip != null) servoLoop.Play();
            }
            servoLoop.transform.position = robotT.position + Vector3.up * 1.3f;
            servoLoop.volume = moving ? 0.5f * duck : 0f;   // seen: cut dead, no fade
        }

        // ---------------- scares ----------------
        /// Silence, then the hit: beds and music sink to nothing, a sting at full volume with a camera
        /// punch, tinnitus, then everything comes back slowly. Never the same sting twice in a row.
        public void Screamer(float lead = 1.1f)
        {
            // review item 23: a full sting at most once per 3.5 min; otherwise only the freeze click (stream-safe)
            if (!NBScreamer.CanSting() || Time.time - lastSting < 25f)
            {
                var r = NBNightManager.Instance != null ? NBNightManager.Instance.robot : null;
                if (r != null) RobotFreeze(r.HeadPos);
                Debug.Log("NBSOUND screamer skipped (cooldown) -> freeze click");
                return;
            }
            lastSting = Time.time; NBScreamer.MarkSting();
            StartCoroutine(ScreamerCo(lead));
        }

        IEnumerator ScreamerCo(float lead)
        {
            duckTarget = 0.03f; duckSpeed = 1f / Mathf.Max(0.1f, lead);
            var sil = Src2D("Silence", false); sil.clip = Clip("Ambience/nb_amb_room_silence"); sil.volume = 0.5f; if (sil.clip != null) sil.Play();
            yield return new WaitForSeconds(lead);
            int n; do n = Random.Range(1, 4); while (n == lastStingN); lastStingN = n;
            var st = Src2D("Sting", false); st.priority = 0; st.volume = 0.7f * NBScreamer.StingVolume * SfxVolume; st.clip = Clip("Scare/nb_scare_sting_" + n.ToString("00")); if (st.clip != null) st.Play();
            if (player != null) { player.Shake(0.9f); player.Punch(1f); }
            if (NBNightManager.Instance != null) NBNightManager.Instance.Spike(1f);
            Debug.Log("NBSOUND screamer sting " + n);
            yield return new WaitForSeconds(0.25f);
            tinnitus.clip = Clip("Scare/nb_tinnitus"); tinnitus.volume = 0.4f; if (tinnitus.clip != null) tinnitus.Play();
            Destroy(sil.gameObject, 0.5f);
            duckTarget = 1f; duckSpeed = 1f / 4f;
            yield return new WaitForSeconds(6f);
            Destroy(st.gameObject);
        }

        public void Kill()
        {
            duckTarget = 0f; duckSpeed = 20f;
            NBScreamer.MarkSting();
            var st = Src2D("KillSting", false); st.priority = 0; st.volume = 0.75f * NBScreamer.StingVolume * SfxVolume; st.clip = Clip("Scare/nb_scare_kill");
            if (st.clip != null) st.Play(); else NBHuntAudio.PlayKill();
            Destroy(st.gameObject, 4f);
        }

        public void AfterDeath() { duckTarget = 1f; duckSpeed = 0.5f; }

        public static AudioSource Play3D(AudioClip c, Vector3 pos, float vol, float pitch = 1f, float maxDist = 20f, float minDist = 0.7f)
        {
            if (c == null) return null;
            var a = NBHuntAudio.Spatial(c, pos, vol, pitch, maxDist);
            if (a != null) a.minDistance = minDist;
            return a;
        }

        public static void Play2D(string path, float vol)
        {
            var c = Clip(path); if (c == null || Instance == null) return;
            var a = Instance.Src2D("os_" + c.name, false); a.clip = c; a.volume = vol; a.Play(); Destroy(a.gameObject, c.length + 0.2f);
        }
    }
}
