using System.Collections;
using System.IO;
using UnityEngine;

namespace NightBuild
{
    /// Smoke test, only when the player is started with: -nbAutotest <screenshot folder>
    /// Starts the night, runs the door and chase set pieces, saves screenshots, then quits.
    public class NBAutoTest : MonoBehaviour
    {
        string outDir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbAutotest")
                {
                    var go = new GameObject("NBAutoTest");
                    DontDestroyOnLoad(go);
                    go.AddComponent<NBAutoTest>().outDir = a[i + 1];
                }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(outDir);
            yield return new WaitForSeconds(2f);
            var night = NBNightManager.Instance;
            Debug.Log("NBTEST: start night");
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float t = 0f;
            while (night.InCutscene && t < 40f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(2f);
            Shot("test_playing.png");

            // door set piece: face the house door
            var p = night.player;
            p.Teleport(new Vector3(0.6f, 0f, 0.6f), Yaw(new Vector3(0.6f, 0f, 0.6f), new Vector3(2.48f, 0f, -1.95f)), 2f);
            Debug.Log("NBTEST: door");
            var door = Find("NightBuild.NBDoor");
            if (door != null) StartCoroutine((IEnumerator)door.GetType().GetMethod("ComeThroughDoor").Invoke(door, null));
            for (int i = 0; i < 4; i++) { yield return new WaitForSeconds(1.5f); Shot($"scare_door_{i}.png"); }
            yield return new WaitForSeconds(6f);

            // chase: face the robot
            Debug.Log("NBTEST: chase");
            var chase = Find("NightBuild.NBChase");
            if (chase != null) StartCoroutine((IEnumerator)chase.GetType().GetMethod("Hunt").Invoke(chase, new object[] { false }));
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSeconds(1.2f);
                if (night.robot != null)
                {
                    var c = p.cam.transform.position;
                    p.Teleport(p.transform.position, Yaw(c, night.robot.transform.position), 8f);
                }
                Shot($"scare_chase_{i}.png");
            }
            yield return new WaitForSeconds(2f);
            Debug.Log("NBTEST: done, state=" + night.State);
            Application.Quit();
        }

        static Component Find(string typeName)
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (mb.GetType().FullName == typeName) return mb;
            Debug.Log("NBTEST: missing " + typeName);
            return null;
        }

        static float Yaw(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, name));
            Debug.Log("NBTEST: shot " + name);
        }
    }
}
