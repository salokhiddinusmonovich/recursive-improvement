using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// Autosave (review items 19-20): every checkpoint/chapter writes one JSON file in persistentDataPath.
    /// API shared with the street thread: NBSave.Checkpoint(id) / HasSave / Continue(). Street ids start with "street_".
    public static class NBSave
    {
        [System.Serializable]
        public class Data
        {
            public string scene, id;
            public float x, y, z, yaw;
            public int fuses, inserted; public bool keys, gateOpen;
            public int deaths, lockerChecks, lockerFinds, blinks;
            public float playSeconds;
            public bool prologueDone;
            public string savedAt;
        }

        static string PathFile => System.IO.Path.Combine(Application.persistentDataPath, "nb_save.json");
        static bool TestRun => System.Environment.CommandLine.Contains("-nb");   // offscreen tests never write the player's save
        public static Data Pending;   // set by Continue(); consumed by the hunt / institute game on load
        public static float SessionStart = -1f;

        public static bool HasSave => File.Exists(PathFile);
        public static Data Load() { try { return HasSave ? JsonUtility.FromJson<Data>(File.ReadAllText(PathFile)) : null; } catch { return null; } }
        public static bool PrologueDone { get { var d = Load(); return d != null && d.prologueDone; } }

        public static void Checkpoint(string id)
        {
            var d = Load() ?? new Data();
            d.scene = SceneManager.GetActiveScene().name; d.id = id;
            var p = NBPlayer.Instance;
            if (p != null) { var t = p.transform.position; d.x = t.x; d.y = t.y; d.z = t.z; d.yaw = p.Yaw; }
            var g = NBInstGame.Instance;
            if (g != null) { d.fuses = g.Fuses; d.inserted = g.Inserted; d.keys = g.HasKeys; d.gateOpen = g.GateOpen; }
            d.deaths = NBBrain.Deaths; d.lockerChecks = NBBrain.LockerChecks; d.lockerFinds = NBBrain.LockerFinds;
            d.blinks = NBBlink.TotalBlinks;
            if (SessionStart >= 0f) { d.playSeconds += Time.unscaledTime - SessionStart; SessionStart = Time.unscaledTime; }
            if (id != null && (id.StartsWith("hunt") || id.StartsWith("fuse") || id.StartsWith("street_"))) d.prologueDone = true;
            d.savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            Debug.Log($"NBSAVE checkpoint {id} scene={d.scene} fuses={d.fuses}+{d.inserted} keys={d.keys}{(TestRun ? " (test run: not written)" : "")}");
            if (TestRun) return;
            try { File.WriteAllText(PathFile, JsonUtility.ToJson(d, true)); } catch (System.Exception e) { Debug.LogWarning("NBSAVE write failed: " + e.Message); }
        }

        /// DAVOM ETISH: reload the game scene and resume from the last checkpoint (no intro, inventory restored).
        public static void Continue()
        {
            var d = Load(); if (d == null) return;
            Pending = d;
            NBHunt.NoIntro = true;
            Debug.Log($"NBSAVE continue {d.id}");
            if (d.id != null && d.id.StartsWith("street_")) { NBFinale.Begin(); return; }
            var cur = SceneManager.GetActiveScene().name;
            SceneManager.LoadScene(string.IsNullOrEmpty(d.scene) ? cur : d.scene);
        }

        /// Called by the institute game once it is set up: puts back the fuses/keys and the player.
        public static void ApplyPending(NBInstGame g, NBPlayer p)
        {
            var d = Pending; if (d == null || d.id == null || d.id.StartsWith("street_")) return;
            Pending = null;
            g.Restore(d.fuses, d.inserted, d.keys);
            if (p != null && (d.x != 0f || d.z != 0f)) p.Teleport(new Vector3(d.x, d.y, d.z), d.yaw, 0f);
            NBBrain.Deaths = d.deaths;
            Debug.Log($"NBSAVE restored {d.id}");
        }

        public static void Erase() { if (HasSave && !TestRun) File.Delete(PathFile); }
    }

    /// Player settings are read once at startup (PlayerPrefs can't be used from field initializers).
    public static class NBPrefs
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Load()
        {
            NBPlayer.FovSetting = PlayerPrefs.GetFloat("nb_fov", 0f);
            NBPlayer.ShakeOn = PlayerPrefs.GetInt("nb_shake", 1) == 1; NBPlayer.BobOn = PlayerPrefs.GetInt("nb_bob", 1) == 1; NBPlayer.InvertY = PlayerPrefs.GetInt("nb_invy", 0) == 1;
            NBGameUI.SubsOn = PlayerPrefs.GetInt("nb_subs", 1) == 1; NBGameUI.SubScale = PlayerPrefs.GetFloat("nb_subscale", 1f);
            NBSoundtrack.MusicVolume = PlayerPrefs.GetFloat("nb_music", 1f); NBSoundtrack.SfxVolume = PlayerPrefs.GetFloat("nb_sfx", 1f);
            NBScreamer.StingVolume = PlayerPrefs.GetInt("nb_scream_soft", 0) == 1 ? 0.45f : 1f;
        }
    }

    /// Screamer budget (review item 23), shared with the street thread: a full sting at most once per CooldownSeconds,
    /// otherwise only the freeze click. StingVolume follows the "Skrimerlar pastroq" option.
    public static class NBScreamer
    {
        public static float CooldownSeconds = 210f;
        static float last = -9999f;
        public static float StingVolume = 1f;   // loaded by NBPrefs
        public static bool CanSting() => Time.unscaledTime - last >= CooldownSeconds;
        public static void MarkSting() { last = Time.unscaledTime; }
        public static float SecondsSinceSting => Time.unscaledTime - last;
        public static void SetSoft(bool soft) { PlayerPrefs.SetInt("nb_scream_soft", soft ? 1 : 0); StingVolume = soft ? 0.45f : 1f; }
    }
}
