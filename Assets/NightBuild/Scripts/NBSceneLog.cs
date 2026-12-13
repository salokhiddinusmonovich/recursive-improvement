using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// Logs the ambient state after every scene load (a scene loaded from another one can arrive with a zero ambient probe).
    public static class NBSceneLog
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot() { SceneManager.sceneLoaded += (s, m) => Log("loaded " + s.name); }

        public static void Log(string what)
        {
            var sh = RenderSettings.ambientProbe;
            Color dc = new Color(sh[0, 0], sh[1, 0], sh[2, 0]);   // the probe's DC term
            Debug.Log($"NBSCENE {what}: ambientMode={RenderSettings.ambientMode} ambientLight={RenderSettings.ambientLight} probeDC={dc} fog={RenderSettings.fog} {RenderSettings.fogMode} {RenderSettings.fogDensity:0.000} {RenderSettings.fogColor}");
        }
    }
}
