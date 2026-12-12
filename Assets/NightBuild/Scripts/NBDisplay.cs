using UnityEngine;

namespace NightBuild
{
    /// Always run at the monitor's own resolution. Unity remembers the last window size between runs,
    /// so one small test window would otherwise leave the game stretched and blurry in fullscreen.
    public static class NBDisplay
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Application.isEditor || Application.isBatchMode) return;
            foreach (var a in System.Environment.GetCommandLineArgs())
                if (a == "-screen-width" || a == "-screen-height") return;   // an explicit size on the command line wins
            var r = Screen.currentResolution;
            int w = r.width, h = r.height;
            var info = Screen.mainWindowDisplayInfo;
            if (info.width > 0 && info.height > 0) { w = info.width; h = info.height; }
            if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != FullScreenMode.FullScreenWindow)
                Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
        }
    }
}
