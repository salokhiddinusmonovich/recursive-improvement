using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Windows carry the outside in: a quiet wind loop on every pane, and when you stand at one and look out
    /// for 1.5 s a soft, sad music layer fades in (music slider respected); it fades away when you turn.
    public class NBWindowMood : MonoBehaviour
    {
        readonly List<Transform> panes = new List<Transform>();
        AudioSource music; float lookT, level;

        public static void Ensure() { if (FindFirstObjectByType<NBWindowMood>() == null) new GameObject("NBWindowMood").AddComponent<NBWindowMood>(); }

        void Start()
        {
            var wind = NBSoundtrack.Clip("Ambience/nb_amb_street_wind_strong");
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "WinGlass") continue;
                panes.Add(t);   // the light through the pane is NBLook's (cookie + haze)
                if (wind == null) continue;
                var a = t.gameObject.AddComponent<AudioSource>();
                a.clip = wind; a.loop = true; a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 0.8f; a.maxDistance = 6f;
                a.volume = 0.12f * NBSoundtrack.SfxVolume; a.pitch = Random.Range(0.85f, 1.05f); a.time = Random.Range(0f, wind.length * 0.9f); a.Play();
            }
            music = gameObject.AddComponent<AudioSource>();
            music.clip = NBSoundtrack.Clip("Music/nb_mus_menu"); music.loop = true; music.spatialBlend = 0f; music.volume = 0f;
            Debug.Log($"NBWINDOW panes={panes.Count}");
        }

        void Update()
        {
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
