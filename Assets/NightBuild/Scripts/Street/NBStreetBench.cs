using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightBuild
{
    /// Player-build frame-time bench (only with -nbPerfBench <file>): at 1920x1080 offscreen, for tiers 0, 2 and 4, holds
    /// the camera at four street spots and logs avg / 1% low frame time, batches, draw calls and live realtime lights.
    /// Uses NBPerf.Set by reflection when the game's NBPerf is in the build; otherwise applies the same numbers itself.
    public class NBStreetBench : MonoBehaviour
    {
        string file;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbPerfBench") { var go = new GameObject("NBStreetBench"); DontDestroyOnLoad(go); go.AddComponent<NBStreetBench>().file = a[i + 1]; }
        }

        static readonly (string name, Vector3 pos, float yaw)[] Spots =
        {
            ("yard_gate", new Vector3(1.5f, 1.7f, 6f), 0f),
            ("garages", new Vector3(4.8f, 1.7f, 104f), 8f),
            ("kiosk_square", new Vector3(5.2f, 1.7f, 176f), 15f),
            ("bus_stop", new Vector3(5.6f, 1.7f, 192f), -10f),
        };

        UniversalRenderPipelineAsset rpa;
        int rendered;

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; Application.runInBackground = true;
            for (int k = 0; k < 30; k++) yield return null;
            var game = FindFirstObjectByType<NBStreetGame>();
            var cam = Camera.main;
            if (cam == null) { File.WriteAllText(file, "no camera\n"); Application.Quit(); yield break; }
            // freeze everything that moves or steers the camera
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (mb is NBStreetGame || mb is NBPlayer || mb is NBStreetTension || mb is NBPlayerSnap) mb.enabled = false;
            var cc = cam.GetComponentInParent<CharacterController>(); if (cc != null) cc.enabled = false;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            RenderPipelineManager.endCameraRendering += (ctx, c) => { if (c == cam) rendered++; };
            var nbPerf = FindType("NightBuild.NBPerf");
            var set = nbPerf?.GetMethod("Set", BindingFlags.Public | BindingFlags.Static);
            var sb = new StringBuilder();
            sb.AppendLine($"street bench {System.DateTime.Now:yyyy-MM-dd HH:mm}  gpu={SystemInfo.graphicsDeviceName}  NBPerf={(set != null ? "game" : "bench fallback")}  1920x1080");
            sb.AppendLine("tier  spot           avg_ms  1%low_ms  fps   batches  draws  setpass  lights");
            using var rb = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            using var rd = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var rs = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            foreach (int tier in new[] { 0, 2, 4 })
            {
                if (set != null) set.Invoke(null, new object[] { tier, false });
                else Fallback(cam, tier);
                NBStreetPerf.ForceTier = set != null ? -1 : tier;
                foreach (var (name, pos, yaw) in Spots)
                {
                    cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(4f, yaw, 0f));
                    float warm = Time.realtimeSinceStartup + 2.5f;
                    while (Time.realtimeSinceStartup < warm) { cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(4f, yaw, 0f)); yield return null; }
                    // if the batchmode player loop does not draw cameras by itself, draw it ourselves each frame
                    int r0 = rendered; yield return null; yield return null; bool manual = rendered == r0;
                    var ft = new System.Collections.Generic.List<float>();
                    long b = 0, d = 0, s = 0; int n = 0;
                    float end = Time.realtimeSinceStartup + 5f;
                    while (Time.realtimeSinceStartup < end)
                    {
                        cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(4f + Mathf.Sin(Time.time) * 2f, yaw + Mathf.Sin(Time.time * 0.7f) * 25f, 0f));
                        if (manual) cam.Render();
                        yield return null;
                        ft.Add(Time.unscaledDeltaTime * 1000f);
                        if (rb.Valid) { b += rb.LastValue; d += rd.LastValue; s += rs.LastValue; n++; }
                    }
                    ft.Sort(); float avg = 0f; foreach (var f in ft) avg += f; avg /= Mathf.Max(1, ft.Count);
                    int c1 = Mathf.Max(1, ft.Count / 100); float low = 0f; for (int i = ft.Count - c1; i < ft.Count; i++) low += ft[i]; low /= c1;
                    string st(long v) => n > 0 ? (v / n).ToString() : "n/a";
                    sb.AppendLine($"{tier,-5} {name,-14} {avg,6:0.0}  {low,8:0.0}  {1000f / avg,4:0}  {st(b),7}  {st(d),5}  {st(s),7}  {NBStreetPerf.ActiveLights,6}{(manual ? "  (manual render)" : "")}");
                    Debug.Log("NB bench: " + sb.ToString().TrimEnd().Split('\n')[^1]);
                }
            }
            File.WriteAllText(file, sb.ToString());
            Debug.Log("NB bench: done -> " + file);
            Application.Quit();
        }

        static System.Type FindType(string n)
        {
            foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies()) { var t = a.GetType(n); if (t != null) return t; }
            return null;
        }

        /// the same numbers NBPerf.Set applies, for builds without it (bench only)
        void Fallback(Camera cam, int t)
        {
            if (rpa == null)
            {
                var src = QualitySettings.renderPipeline as UniversalRenderPipelineAsset ?? GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                if (src != null) { rpa = Instantiate(src); QualitySettings.renderPipeline = rpa; }
            }
            if (rpa != null)
            {
                rpa.shadowDistance = new[] { 12f, 20f, 35f, 50f, 70f }[t];
                rpa.shadowCascadeCount = new[] { 1, 1, 2, 4, 4 }[t];
                rpa.maxAdditionalLightsCount = new[] { 2, 4, 6, 8, 8 }[t];
                rpa.msaaSampleCount = t >= 4 ? 4 : t >= 3 ? 2 : 1;
                rpa.renderScale = new[] { 0.5f, 0.6f, 0.7f, 0.85f, 1f }[t];   // bench-only mirror of NBPerf
            }
            QualitySettings.lodBias = new[] { 0.5f, 0.8f, 1.2f, 2f, 2.5f }[t];
            cam.farClipPlane = t <= 0 ? 45f : t == 1 ? 70f : Mathf.Max(cam.farClipPlane, 120f);
        }
    }
}
