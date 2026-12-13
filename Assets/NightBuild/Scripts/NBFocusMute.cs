using UnityEngine;

namespace NightBuild
{
    /// No sound while the game window is not in focus (alt-tab, minimised): nothing talks in the background.
    public class NBFocusMute : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a.StartsWith("-nb")) return;   // offscreen tests run unfocused on purpose
            var go = new GameObject("NBFocusMute"); DontDestroyOnLoad(go); go.AddComponent<NBFocusMute>();
        }

        void OnApplicationFocus(bool focus) { AudioListener.pause = !focus; }
        void OnApplicationPause(bool paused) { if (paused) AudioListener.pause = true; }
    }
}
