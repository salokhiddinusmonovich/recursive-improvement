using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Records a scripted teaser, only when started with: -nbTeaser <folder>
    /// Frames (30 fps, 1280x720 jpg, no HUD) and the game audio (AudioRenderer, offline) go to the folder, then it quits.
    public class NBTeaser : MonoBehaviour
    {
        string dir; int frame; bool rec;
        readonly List<float> audio = new List<float>(1 << 22);
        RenderTexture rt; Texture2D tex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbTeaser")
                {
                    var go = new GameObject("NBTeaser"); DontDestroyOnLoad(go);
                    go.AddComponent<NBTeaser>().dir = a[i + 1];
                }
        }

        NBNightManager night; NBPlayer P; NBRobot robot;

        IEnumerator Start()
        {
            Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            NBThoughts.Muted = true;
            yield return new WaitForSeconds(1f);
            night = NBNightManager.Instance; P = night.player; robot = night.robot;
            typeof(NBNightManager).GetMethod("StartNight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(night, null);
            float w = 0f;
            while (night.InCutscene && w < 60f) { w += Time.deltaTime; yield return null; }
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);
            robot.Scripted = true;
            robot.SnapTo(0);
            yield return new WaitForSeconds(0.5f);

            Vector3 rp = robot.transform.position; rp.y = 0f;
            Vector3 f = robot.transform.forward; f.y = 0f; f.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, f);

            StartCoroutine(Record());
            Debug.Log("NBTEASER: rolling");

            // 1. slow push-in on the seated robot, lamp stutters
            Vector3 a0 = NBRoom.Clamp(rp + f * 3.3f + side * 0.9f), a1 = NBRoom.Clamp(rp + f * 2.3f + side * 0.35f);
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                Aim(Vector3.Lerp(a0, a1, Mathf.SmoothStep(0, 1, t / 6f)));
                if (t > 3.4f && t - Time.deltaTime <= 3.4f) night.ForceBlackout(0.35f);
                yield return null;
            }

            // 2. the awakening cutscene
            Vector3 b = NBRoom.Clamp(rp + f * 2.1f);
            P.Teleport(b, Yaw(b, rp), 10f);
            var cine = FindFirstObjectByType<NBCinematics>();
            if (cine != null) yield return cine.Awakening();
            robot.Scripted = true;

            // 3. close on the face: head snap
            robot.SnapTo(0);
            robot.Scripted = true;
            yield return robot.AnimatePose(NBPose.Stand, 0.05f, false);
            Vector3 c = NBRoom.Clamp(rp + f * 1.35f + side * 0.2f);
            Aim(c);
            night.ForceBlackout(0.25f);
            yield return Hold(c, 0.6f);
            NBRobotSkin.TryPlay(robot, "Head_Snap180", 2.2f, true);
            robot.PlayServo(1f); night.Spike(0.6f);
            yield return Hold(c, 2.4f);

            // 4. lights die, it walks at you, then lunges
            var vo = FindFirstObjectByType<NBVoice>(); if (vo != null) vo.StopAll();
            night.ForceBlackout(0.6f);
            Vector3 d = NBRoom.Clamp(rp + f * 3.0f - side * 0.3f);
            Aim(d);
            yield return Hold(d, 0.7f);
            bool close = false;
            StartCoroutine(Walk(d, () => close = true));
            float wt = 0f, nextFlicker = 0.8f;
            while (!close && wt < 9f)
            {
                wt += Time.deltaTime; Aim(d);
                if (wt > nextFlicker) { night.ForceBlackout(Random.Range(0.08f, 0.2f)); nextFlicker += Random.Range(0.6f, 1.3f); }
                yield return null;
            }
            robot.Scripted = false;
            robot.StartAttack();
            yield return new WaitForSeconds(1.6f);
            rec = false;
            yield return null;
            WriteWav(Path.Combine(dir, "audio.wav"));
            Debug.Log($"NBTEASER: done frames={frame} audio={audio.Count}");
            Application.Quit();
        }

        IEnumerator Walk(Vector3 cam, System.Action onClose)
        {
            var anims = NBRobotAnims.Instance;
            var target = cam;
            yield return anims.WalkTo(target, 1.0f, false, () => { var r = robot.transform.position; r.y = 0; return Vector3.Distance(r, cam) < 1.25f; });
            onClose();
        }

        IEnumerator Hold(Vector3 at, float s) { for (float t = 0f; t < s; t += Time.deltaTime) { Aim(at); yield return null; } }

        void Aim(Vector3 feet)
        {
            Vector3 head = robot.HeadPos;
            Vector3 eye = feet + Vector3.up * 1.62f;
            Vector3 dlt = head - eye;
            float pitch = -Mathf.Atan2(dlt.y, new Vector2(dlt.x, dlt.z).magnitude) * Mathf.Rad2Deg;
            P.Teleport(feet, Yaw(feet, head), pitch);
        }

        static float Yaw(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        IEnumerator Record()
        {
            rec = true;
            AudioRenderer.Start();
            while (rec)
            {
                yield return new WaitForEndOfFrame();
                int n = AudioRenderer.GetSampleCountForCaptureFrame();
                int ch = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
                if (n > 0)
                {
                    var buf = new NativeArray<float>(n * ch, Allocator.Temp);
                    AudioRenderer.Render(buf);
                    for (int i = 0; i < buf.Length; i++) audio.Add(buf[i]);
                    buf.Dispose();
                }
                Grab(Path.Combine(dir, $"f{frame++:D5}.jpg"));
            }
            AudioRenderer.Stop();
        }

        void Grab(string path)
        {
            var cam = P.cam;
            if (rt == null) { rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); }
            var prev = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            var old = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(path, tex.EncodeToJPG(92));
        }

        void WriteWav(string path)
        {
            int ch = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2, sr = AudioSettings.outputSampleRate;
            using (var bw = new BinaryWriter(File.Create(path)))
            {
                int bytes = audio.Count * 2;
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + bytes);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)ch);
                bw.Write(sr); bw.Write(sr * ch * 2); bw.Write((short)(ch * 2)); bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(bytes);
                foreach (var s in audio) bw.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32767f));
            }
        }
    }
}
