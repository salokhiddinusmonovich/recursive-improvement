using UnityEngine;

namespace NightBuild
{
    /// Test runs must be silent: with -nosound, -smoketest or -nbSnap on the command line the listener is muted and
    /// paused before the first scene loads, and kept that way (scripts that touch AudioListener later are overridden).
    public class NBSilentRun : MonoBehaviour
    {
        public static bool Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == "-nosound" || a == "-smoketest" || a == "-nbSnap") Active = true;
            if (!Active) return;
            AudioListener.volume = 0f; AudioListener.pause = true;
            var go = new GameObject("NBSilentRun"); DontDestroyOnLoad(go); go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<NBSilentRun>();
            Debug.Log("NB: silent run (audio muted)");
        }

        void LateUpdate() { if (AudioListener.volume != 0f) AudioListener.volume = 0f; if (!AudioListener.pause) AudioListener.pause = true; }
    }
}
