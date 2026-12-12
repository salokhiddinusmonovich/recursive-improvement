using System.Collections;
using System.IO;
using UnityEngine;

namespace NightBuild
{
    /// Smoke test, only when the player is started with: -nbAutotest <screenshot folder>
    /// Starts the night, runs the door and chase set pieces, saves screenshots, then quits.
    public class NBAutoTest : MonoBehaviour
    {
        string outDir, recDir;
        int frame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbAutotest")
                {
                    var go = new GameObject("NBAutoTest");
                    DontDestroyOnLoad(go);
                    var t = go.AddComponent<NBAutoTest>(); t.outDir = a[i + 1];
                    for (int j = 0; j < a.Length - 1; j++) if (a[j] == "-nbRecord") t.recDir = a[j + 1];
                }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(outDir);
            yield return new WaitForSeconds(2f);
            if (!string.IsNullOrEmpty(recDir)) { Directory.CreateDirectory(recDir); Time.captureFramerate = 20; StartCoroutine(Record()); }
            var night = NBNightManager.Instance;
            Debug.Log("NBTEST: start night");
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float t = 0f;
            while (night.InCutscene && t < 40f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(2f);
            Shot("test_playing.png");

            // voices: do the clips load?
            foreach (var k in new[] { "m1_a", "v_radio", "amb0" })
                Debug.Log($"NBTEST: robot voice {NBLoc.Code}/{k} -> {(NBVoice.Load(k) != null ? "OK" : "missing")}");
            foreach (var k in new[] { "p_call1", "p_wakeup" })
                Debug.Log($"NBTEST: player voice {NBLoc.Code}/player/{k} -> {(NBThoughts.Load(k) != null ? "OK" : "missing")}");

            // UNIT-7 animations on the sculpted model, seen from 1.8 m
            if (night.robot != null && NBRobotAnims.Instance != null)
            {
                var rp = night.robot.transform.position;
                var stand = rp + night.robot.transform.forward * 1.4f; stand.y = 0f;
                night.player.Teleport(stand, Yaw(stand, rp), 18f);
                var skin = night.robot.GetComponent<NBRobotSkin>();
                if (skin != null)
                    foreach (var clip in new[] { "Idle_Twitch", "Head_Snap180", "Creep_LeanCorner", "StandUp_Jerky", "Lunge_Scare" })
                    {
                        bool ok = skin.PlayClip(clip);
                        Debug.Log($"NBTEST: clip {clip} started={ok}");
                        if (!ok) continue;
                        yield return new WaitForSeconds(0.6f); Shot($"anim_{clip}_a.png");
                        yield return new WaitForSeconds(0.6f); Shot($"anim_{clip}_b.png");
                        float cw = 0f; while (skin.ClipPlaying && cw < 6f) { cw += Time.deltaTime; yield return null; }
                    }
                foreach (var id in new[] { "neckstretch", "headflip", "spasm", "laugh", "point" })
                {
                    bool ok = NBRobotAnims.Instance.Play(id);
                    Debug.Log($"NBTEST: anim {id} started={ok}");
                    yield return new WaitForSeconds(0.9f); Shot($"anim_{id}_a.png");
                    yield return new WaitForSeconds(0.9f); Shot($"anim_{id}_b.png");
                    float w = 0f; while (NBRobotAnims.Instance.Playing && w < 8f) { w += Time.deltaTime; yield return null; }
                    yield return new WaitForSeconds(0.5f);
                }
            }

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
            if (night.robot != null)
            {
                Debug.Log("NBTEST: jumpscare");
                night.robot.StartAttack();
                for (int i = 0; i < 3; i++) { yield return new WaitForSeconds(0.4f); Shot($"scare_attack_{i}.png"); }
                yield return new WaitForSeconds(2f);
            }
            Debug.Log("NBTEST: done, state=" + night.State);
            Application.Quit();
        }

        IEnumerator Record()
        {
            while (true)
            {
                yield return new WaitForEndOfFrame();
                Grab(Path.Combine(recDir, $"f{frame++:D5}.jpg"), 960, 540, true);
            }
        }

        RenderTexture grabRT; Texture2D grabTex;
        /// Renders the player camera into a texture (works in -batchmode, no window needed).
        void Grab(string path, int w, int h, bool jpg)
        {
            var night = NBNightManager.Instance;
            var cam = night != null && night.player != null ? night.player.cam : Camera.main;
            if (cam == null) return;
            if (grabRT == null || grabRT.width != w) { grabRT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); grabTex = new Texture2D(w, h, TextureFormat.RGB24, false); }
            var prev = cam.targetTexture;
            cam.targetTexture = grabRT; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = grabRT;
            grabTex.ReadPixels(new Rect(0, 0, w, h), 0, 0); grabTex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(path, jpg ? grabTex.EncodeToJPG(88) : grabTex.EncodeToPNG());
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
            Grab(Path.Combine(outDir, name), 1280, 720, false);
            Debug.Log("NBTEST: shot " + name);
        }
    }
}
