using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Windows carry the outside in: a quiet wind loop on every pane, and when you stand at one and look out
    /// for 1.5 s a soft, sad music layer fades in (music slider respected); it fades away when you turn.
    public class NBWindowMood : MonoBehaviour
    {
        readonly List<Transform> panes = new List<Transform>();
        readonly List<Light> moon = new List<Light>(); float shadowT;
        AudioSource music; float lookT, level;

        public static void Ensure() { if (FindFirstObjectByType<NBWindowMood>() == null) new GameObject("NBWindowMood").AddComponent<NBWindowMood>(); }

        void Start()
        {
            var wind = NBSoundtrack.Clip("Ambience/nb_amb_street_wind_strong");
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "WinGlass") continue;
                panes.Add(t);
                AddMoon(t);
                if (wind == null) continue;
                var a = t.gameObject.AddComponent<AudioSource>();
                a.clip = wind; a.loop = true; a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 0.8f; a.maxDistance = 6f;
                a.volume = 0.12f * NBSoundtrack.SfxVolume; a.pitch = Random.Range(0.85f, 1.05f); a.time = Random.Range(0f, wind.length * 0.9f); a.Play();
            }
            music = gameObject.AddComponent<AudioSource>();
            music.clip = NBSoundtrack.Clip("Music/nb_mus_menu"); music.loop = true; music.spatialBlend = 0f; music.volume = 0f;
            Debug.Log($"NBWINDOW panes={panes.Count}");
        }

        /// Cold night light through the pane: a spot just outside, aimed in and down, so the frame's shadow lands on the floor.
        void AddMoon(Transform pane)
        {
            Vector3 n = pane.forward; n.y = 0f; if (n.sqrMagnitude < 0.01f) n = pane.right; n.Normalize();
            // inward = the side with walkable floor
            bool inA = UnityEngine.AI.NavMesh.SamplePosition(pane.position + n * 1.5f + Vector3.down * 1.6f, out _, 0.8f, UnityEngine.AI.NavMesh.AllAreas);
            bool inB = UnityEngine.AI.NavMesh.SamplePosition(pane.position - n * 1.5f + Vector3.down * 1.6f, out _, 0.8f, UnityEngine.AI.NavMesh.AllAreas);
            Vector3 inward = inA && !inB ? n : (!inA && inB ? -n : (Vector3.Dot(n, -pane.position.normalized) > 0 ? n : -n));
            var l = new GameObject("MoonThroughWindow").AddComponent<Light>();
            l.type = LightType.Spot; l.color = new Color(0.62f, 0.72f, 0.9f); l.intensity = 1.6f; l.range = 9f; l.spotAngle = 48f; l.innerSpotAngle = 20f;
            l.shadows = LightShadows.None; l.shadowStrength = 0.85f; l.shadowBias = 0.03f;
            l.transform.position = pane.position - inward * 1.8f + Vector3.up * 1.1f;
            l.transform.rotation = Quaternion.LookRotation((inward * 1f + Vector3.down * 0.75f).normalized);
            l.transform.SetParent(pane, true);
            moon.Add(l);
        }

        void Update()
        {
            // shadows (frame and sash on the floor) only for the 3 windows nearest you: the GTX 1060 budget
            shadowT -= Time.deltaTime;
            var pc = NBNightManager.Instance != null && NBNightManager.Instance.player != null ? NBNightManager.Instance.player.transform.position : Vector3.zero;
            if (shadowT <= 0f && moon.Count > 0)
            {
                shadowT = 0.5f;
                moon.Sort((a, b) => (a.transform.position - pc).sqrMagnitude.CompareTo((b.transform.position - pc).sqrMagnitude));
                for (int i = 0; i < moon.Count; i++) moon[i].shadows = i < 3 ? LightShadows.Soft : LightShadows.None;
            }
            var p = NBNightManager.Instance != null ? NBNightManager.Instance.player : null;
            if (p == null || p.cam == null || music == null || music.clip == null) return;
            var cam = p.cam.transform;
            bool looking = false;
            foreach (var w in panes)
            {
                Vector3 d = w.position - cam.position;
                if (d.magnitude < 3f && Vector3.Dot(cam.forward, d.normalized) > 0.8f) { looking = true; break; }
            }
            var robot = NBNightManager.Instance.robot;
            if (robot != null && Vector3.Distance(robot.transform.position, cam.position) < 15f) looking = false;   // never over a threat
            lookT = looking ? lookT + Time.deltaTime : 0f;
            float target = lookT > 1.5f ? 1f : 0f;
            level = Mathf.MoveTowards(level, target, Time.deltaTime / (target > level ? 3f : 1.5f));
            music.volume = 0.18f * level * NBSoundtrack.MusicVolume;
            if (level > 0f && !music.isPlaying) music.Play();
            else if (level <= 0f && music.isPlaying) music.Pause();
        }
    }
}
