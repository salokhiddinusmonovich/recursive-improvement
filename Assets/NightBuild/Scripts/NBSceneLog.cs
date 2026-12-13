using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// Logs the ambient state after every scene load (a scene loaded from another one can arrive with a zero ambient probe).
    public static class NBSceneLog
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() { SceneManager.sceneLoaded += (s, m) => { Log("loaded " + s.name); KillChroma(); }; }

        /// No chromatic aberration / rainbow edges anywhere (review item 10), whatever a scene's profiles say.
        public static void KillChroma()
        {
            int n = 0;
            foreach (var v in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var p = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                if (p != null && p.TryGet<UnityEngine.Rendering.Universal.ChromaticAberration>(out var ca) && ca.intensity.value > 0f) { ca.intensity.Override(0f); n++; }
            }
            if (n > 0) Debug.Log("NBSCENE chroma off on " + n + " volumes");
        }

        public static void Log(string what)
        {
            var sh = RenderSettings.ambientProbe;
            Color dc = new Color(sh[0, 0], sh[1, 0], sh[2, 0]);   // the probe's DC term
            Debug.Log($"NBSCENE {what}: ambientMode={RenderSettings.ambientMode} ambientLight={RenderSettings.ambientLight} probeDC={dc} fog={RenderSettings.fog} {RenderSettings.fogMode} {RenderSettings.fogDensity:0.000} {RenderSettings.fogColor}");
        }
    }
}
