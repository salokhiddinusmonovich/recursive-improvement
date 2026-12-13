using UnityEngine;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// Hook for the v1 finale on the night street.
    /// The attack sequence (owned by the main build) subscribes to OnAttack; when nothing is subscribed,
    /// NBStreetGame plays its own fallback (camera yank, lunge, cut to black, "Davomi bor...").
    public static class NBStreetFinale
    {
        public const string SceneName = "Street";

        /// Raised once, when the lamp over the bus stop has died and the robot attacks. Argument: the robot root.
        public static System.Action<Transform> OnAttack;

        /// Where the robot stands for the kill (in front of the player at the bus stop). Set by NBStreetGame.
        public static Transform KillMark;

        /// The player at the moment of the attack (camera is a child).
        public static NBPlayer Player;

        /// True once the attack has fired (so a subscriber can tell it came too late).
        public static bool Attacked { get; internal set; }

        /// Loads the street scene (call this at the end of the garage night).
        public static void LoadStreet() { SceneManager.LoadScene(SceneName); }

        /// Back to the first scene in the build (the menu).
        public static void ReturnToMenu() { SceneManager.LoadScene(0); }

        internal static bool RaiseAttack(Transform robot)
        {
            Attacked = true;
            if (OnAttack == null) return false;
            try { OnAttack(robot); return true; }
            catch (System.Exception e) { Debug.LogException(e); return false; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Attacked = false; KillMark = null; Player = null; }
    }
}
