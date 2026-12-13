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
        AudioSource music;

        public static void Ensure() { if (FindFirstObjectByType<NBWindowMood>() == null) new GameObject("NBWindowMood").AddComponent<NBWindowMood>(); }

        readonly List<Vector3> outward = new List<Vector3>();
        AudioSource city; float gustT = 20f; int lastGust = -1; float prox, look;

        void Start()
        {
            // MANIFEST_ambience "Window zone": per-window 3D wind on the glass + a rattling frame (0.5-8 m, log rolloff,
            // random start, no pitch randomising); one shared 2D city drone by proximity; a music memory when you look out
            var wind = NBSoundtrack.Clip("Ambience/nb_win_wind_glass") ?? NBSoundtrack.Clip("Ambience/nb_amb_street_wind_strong");
            var rattle = NBSoundtrack.Clip("Ambience/nb_win_frame_rattle");
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "WinGlass") continue;
                panes.Add(t);
                outward.Add(AddMoon(t));
                Loop3D(t, wind, 1.0f);
                Loop3D(t, rattle, 0.8f);
            }
            music = gameObject.AddComponent<AudioSource>();
            music.clip = NBSoundtrack.Clip("Music/nb_mus_window") ?? NBSoundtrack.Clip("Music/nb_mus_menu"); music.loop = true; music.spatialBlend = 0f; music.volume = 0f;
            if (music.clip != null) { music.time = Random.Range(0f, music.clip.length * 0.8f); music.Play(); }   // runs at 0, never restarts from the top
            city = gameObject.AddComponent<AudioSource>();
            city.clip = NBSoundtrack.Clip("Ambience/nb_win_city_drone"); city.loop = true; city.spatialBlend = 0f; city.volume = 0f;
            if (city.clip != null) { city.time = Random.Range(0f, city.clip.length * 0.8f); city.Play(); }
            Debug.Log($"NBWINDOW panes={panes.Count} wind={(wind != null ? wind.name : "-")} rattle={(rattle != null)} city={(city.clip != null)} music={(music.clip != null ? music.clip.name : "-")}");
        }

        static void Loop3D(Transform t, AudioClip c, float v)
        {
            if (c == null) return;
            var a = t.gameObject.AddComponent<AudioSource>();
            a.clip = c; a.loop = true; a.spatialBlend = 1f; a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = 0.5f; a.maxDistance = 8f; a.dopplerLevel = 0f;
            a.volume = v * NBSoundtrack.SfxVolume; a.time = Random.Range(0f, c.length * 0.95f); a.Play();
        }

        /// Cold night light through the pane: a spot just outside, aimed in and down, so the frame's shadow lands on the floor.
        Vector3 AddMoon(Transform pane)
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
            return -inward;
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
                for (int i = 0; i < moon.Count; i++) moon[i].shadows = i < Mathf.Min(3, NBPerf.ShadowBudget) ? LightShadows.Soft : LightShadows.None;
            }
            var p = NBNightManager.Instance != null ? NBNightManager.Instance.player : null;
            if (p == null || p.cam == null || panes.Count == 0) return;
            var cam = p.cam.transform;
            int near = -1; float nd = 99f;
            for (int i = 0; i < panes.Count; i++) { float d = Vector3.Distance(panes[i].position, cam.position); if (d < nd) { nd = d; near = i; } }
            float proxT = Mathf.Clamp01((10f - nd) / 9f);
            Vector3 f = cam.forward; f.y = 0f; Vector3 o = outward[near]; o.y = 0f;
            float lookT = (f.sqrMagnitude > 1e-4f && o.sqrMagnitude > 1e-4f) ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.85f, Vector3.Dot(f.normalized, o.normalized))) : 0f;
            // never over a threat: a scare or chase fades the window cue out in 0.3 s
            var h = NBHunter.Current; var robot = NBNightManager.Instance.robot;
            bool threat = (h != null && h.Active && (h.State == "chase" || Vector3.Distance(h.transform.position, cam.position) < 15f))
                       || (robot != null && Vector3.Distance(robot.transform.position, cam.position) < 15f)
                       || (NBHunt.Instance != null && NBHunt.Instance.Dead);
            prox = Mathf.MoveTowards(prox, proxT, Time.deltaTime / 0.5f);
            float want = threat ? 0f : proxT * lookT;
            look = Mathf.MoveTowards(look, want, Time.deltaTime / (threat ? 0.3f : 2.5f));
            if (music != null) music.volume = look * NBSoundtrack.MusicVolume;
            if (city != null) city.volume = prox * 0.7f * NBSoundtrack.SfxVolume * (threat ? 0.5f : 1f);
            NBSoundtrack.WindowLook = look;
            // a gust hits the nearest window every 15-40 s while you're within ~8 m
            if (nd < 8f && !threat)
            {
                gustT -= Time.deltaTime;
                if (gustT <= 0f)
                {
                    gustT = Random.Range(15f, 40f);
                    int k = Random.Range(1, 3); if (lastGust >= 0 && k >= lastGust) k++; if (k > 3) k = 1; lastGust = k;
                    var c = NBSoundtrack.Clip("Ambience/nb_win_rattle_gust_0" + k);
                    if (c != null) NBSoundtrack.Play3D(c, panes[near].position, Random.Range(0.8f, 1f), Random.Range(0.95f, 1.05f), 8f, 0.5f);
                }
            }
        }
    }
}
