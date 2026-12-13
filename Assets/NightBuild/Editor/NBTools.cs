using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace NightBuild.EditorTools
{
    /// Build + preview helpers. Batch:
    ///   -executeMethod NightBuild.EditorTools.NBTools.BuildLinux
    ///   -executeMethod NightBuild.EditorTools.NBTools.Screenshots
    public static class NBTools
    {
        const string ScenePath = "Assets/NightBuild/Scenes/NightBuild.unity";

        [MenuItem("Night Build/Build Linux Player")]
        public static void BuildLinuxMenu() => DoBuildLinux();

        public static void BuildLinux()
        {
            bool ok = DoBuildLinux();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool DoBuildLinux()
        {
            var opts = new BuildPlayerOptions
            {
                scenes = File.Exists("Assets/NightBuild/Scenes/Street.unity") ? new[] { ScenePath, "Assets/NightBuild/Scenes/Street.unity" } : new[] { ScenePath },
                locationPathName = OutDir() + "/RecursiveImprovement.x86_64",
                target = BuildTarget.StandaloneLinux64,
                options = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbClean") >= 0 ? BuildOptions.CleanBuildCache : BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log($"NB: build {s.result} size={s.totalSize} errors={s.totalErrors} time={s.totalTime}");
            return s.result == BuildResult.Succeeded;
        }

        /// Windows 64-bit player (Mono) into Build_Win, or the folder after -nbOut.
        public static void BuildWindows()
        {
            var a = System.Environment.GetCommandLineArgs();
            string dir = "Build_Win";
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-nbOut") dir = a[i + 1];
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            var opts = new BuildPlayerOptions
            {
                scenes = File.Exists("Assets/NightBuild/Scenes/Street.unity") ? new[] { ScenePath, "Assets/NightBuild/Scenes/Street.unity" } : new[] { ScenePath },
                locationPathName = dir + "/RecursiveImprovement.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.CompressWithLz4HC
            };
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log($"NB: windows build {s.result} size={s.totalSize} errors={s.totalErrors} time={s.totalTime}");
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// Output folder: "Build", or the value after -nbOut on the command line.
        static string OutDir()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-nbOut") return a[i + 1];
            return "Build";
        }

        static string ShotName()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-nbShot") return a[i + 1];
            return "intro_view";
        }

        [MenuItem("Night Build/Render Preview Screenshots")]
        public static void ScreenshotsMenu() => DoScreenshots();

        public static void ClipCheck()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Screenshots");
            var body = Object.FindFirstObjectByType<NBRobotBody>();
            var skin = body.GetComponent<NBRobotSkin>();
            var go = new GameObject("NB_ClipCam"); var cam = go.AddComponent<Camera>();
            cam.CopyFrom(GameObject.Find("PlayerCamera").GetComponent<Camera>()); cam.fieldOfView = 45f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            Vector3 fwd = body.transform.forward; fwd.y = 0; fwd.Normalize();
            go.transform.position = body.transform.position + fwd * 2.3f + Vector3.up * 1.1f;
            go.transform.rotation = Quaternion.LookRotation(body.transform.position + Vector3.up * 0.8f - go.transform.position);
            foreach (var c in skin.clips)
            {
                string n = c.name.Substring(c.name.LastIndexOf('|') + 1);
                foreach (var f in new[] { 0.3f, 0.7f })
                {
                    var h0 = skin.bones[0] != null ? skin.bones[0].localRotation : Quaternion.identity;
                    bool ok = skin.DebugSample(n, f);
                    Debug.Log($"NB: clip {c.name} len={c.length:0.00} t={f} ok={ok}");
                    Render(cam, $"Screenshots/anim_{n}_{(int)(f * 100)}.png");
                }
            }
            skin.Sync();
            EditorApplication.Exit(0);
        }

        public static void Screenshots()
        {
            int code = 0;
            try { DoScreenshots(); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        static void DoScreenshots()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Screenshots");

            var playerCam = GameObject.Find("PlayerCamera").GetComponent<Camera>();
            var body = Object.FindFirstObjectByType<NBRobotBody>();
            var skin = body.GetComponent<NBRobotSkin>(); if (skin != null) skin.Sync();

            // shot 2: the player's start view, with the real player camera
            Render(playerCam, "Screenshots/room.png");

            // shot 1: close-up of UNIT-7 from ~1.2 m in front, at head height
            var go = new GameObject("NB_TempShotCam");
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(playerCam);
            cam.fieldOfView = 40f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            Vector3 headPos = body.head.position + Vector3.up * 0.1f;
            Vector3 fwd = body.transform.forward; fwd.y = 0; fwd.Normalize();
            Vector3 aim = headPos - Vector3.up * 0.2f;               // frame head + chest
            go.transform.position = headPos + fwd * 1.2f;
            go.transform.rotation = Quaternion.LookRotation(aim - go.transform.position, Vector3.up);
            Render(cam, "Screenshots/robot_closeup.png");

            // shot 3: the whole robot in its chair from ~2 m
            Vector3 mid = body.transform.position + Vector3.up * 0.7f;
            go.transform.position = body.transform.position + fwd * 2f + Vector3.up * 1.15f;
            go.transform.rotation = Quaternion.LookRotation(mid - go.transform.position, Vector3.up);
            cam.fieldOfView = 45f;
            Render(cam, "Screenshots/robot_full.png");

            // shot 4: the intro view: from the player's eyes, turned toward the robot in its chair
            go.transform.position = playerCam.transform.position;
            go.transform.rotation = Quaternion.LookRotation(body.head.position - go.transform.position, Vector3.up);
            cam.fieldOfView = playerCam.fieldOfView;
            Render(cam, "Screenshots/" + ShotName() + ".png");
            // gameplay views from the player's eye height, same camera settings as the player
            string tag = ShotName() == "intro_view" ? "" : "_" + ShotName();
            var views = new (Vector3 pos, float yaw, float pitch)[]
            {
                (playerCam.transform.position, 0f, 12f),                 // 1 spawn, facing the desk
                (playerCam.transform.position, 180f, 6f),                // 2 spawn, turned around
                (new Vector3(0f, 1.62f, 0f), 90f, 4f),                   // 3 middle, facing the window wall
                (new Vector3(0.4f, 1.62f, 0.7f), -90f, 6f),              // 4 facing the shelves
                (new Vector3(-0.2f, 1.62f, -0.4f), 125f, 6f),            // 5 facing the door / east wall
                (new Vector3(-0.4f, 1.62f, 0.9f), -50f, 22f),            // 6 workbench corner (NW)
                (new Vector3(0.2f, 1.62f, -0.6f), 140f, 20f),            // 7 trash corner / side door (SE)
            };
            cam.fieldOfView = playerCam.fieldOfView;
            for (int i = 0; i < views.Length; i++)
            {
                go.transform.position = views[i].pos;
                go.transform.rotation = Quaternion.Euler(views[i].pitch, views[i].yaw, 0);
                Render(cam, $"Screenshots/play_{i + 1}{tag}.png");
            }
            // lamp off
            foreach (var n in new[] { "LampSpot", "LampGlow", "LampBounce_Chair", "LampBeam", "Bulb" })
            {
                var o = GameObject.Find(n);
                if (o == null) continue;
                var l = o.GetComponent<Light>(); if (l != null) l.enabled = false;
                var r = o.GetComponent<Renderer>(); if (r != null && o.transform.parent != null && o.transform.parent.name == "LampHead") r.enabled = false;
                if (n == "LampBeam" && r != null) r.enabled = false;
            }
            go.transform.position = views[1].pos;
            go.transform.rotation = Quaternion.Euler(views[1].pitch, views[1].yaw, 0);
            Render(cam, $"Screenshots/play_lampoff{tag}.png");
            Object.DestroyImmediate(go);
            Debug.Log("NB: screenshots done");
        }

        static void Render(Camera cam, string path)
        {
            const int w = 1920, h = 1080;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            // render a few frames so temporal effects settle
            for (int i = 0; i < 3; i++) cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = prev;
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            Debug.Log("NB: wrote " + path);
        }
    }

    /// Opens the NightBuild scene when the editor starts on an empty/untitled scene.
    [InitializeOnLoad]
    static class NBOpenSceneOnStartup
    {
        static NBOpenSceneOnStartup()
        {
            if (Application.isBatchMode || SessionState.GetBool("NB_SceneOpened", false)) return;
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool("NB_SceneOpened", true);
                var active = EditorSceneManager.GetActiveScene();
                if (string.IsNullOrEmpty(active.path) && File.Exists(ScenePathFull))
                    EditorSceneManager.OpenScene("Assets/NightBuild/Scenes/NightBuild.unity");
            };
        }
        static string ScenePathFull => Path.GetFullPath("Assets/NightBuild/Scenes/NightBuild.unity");
    }
}
