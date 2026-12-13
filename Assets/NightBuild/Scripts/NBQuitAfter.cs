using UnityEngine;

namespace NightBuild
{
    /// Test helper: quits the player after a number of real seconds.
    public class NBQuitAfter : MonoBehaviour
    {
        public float seconds = 20f;
        void Update()
        {
            if (Time.realtimeSinceStartup < seconds) return;
            Debug.Log($"NBCAMTEST done available={NBBlink.Available} face={NBBlink.FaceTracked} err={NBBlink.LastError}");
            Application.Quit();
        }
    }
}
