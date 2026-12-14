using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightBuild
{
    /// Graphics tiers so the game runs on any laptop.
    ///   0 Juda past (Intel UHD / iGPU), 1 Past, 2 O'rta, 3 Yuqori, 4 Ultra.
    /// Works on a runtime copy of the URP asset (the project asset is never touched), so a tier change applies live.
    /// First launch picks a tier from the GPU; -quality potato|low|medium|high|ultra and -renderscale 0.5-1.0 override it.
    /// Dynamic resolution: when the 2 s average frame time is over the target, render scale steps down 0.05 (floor 0.5),
    /// and creeps back up when there is headroom. F3 toggles an FPS counter.
    public class NBPerf : MonoBehaviour
    {
        public static readonly string[] Names = { "Juda past", "Past", "O'rta", "Yuqori", "Ultra" };
        public static int Tier { get; private set; } = 2;
        public static bool ShowFps;
        public static bool DynamicRes = true;
        static readonly System.Collections.Generic.Dictionary<Bloom, bool> bloomOrig = new System.Collections.Generic.Dictionary<Bloom, bool>();
        // frame pacing: vsync off + a 60 fps cap by default (no coil whine / no 300 fps menus); vsync on follows the display
        public static bool VSync;
        public static void ApplyFrameCap()
        {
            foreach (var x in System.Environment.GetCommandLineArgs()) if (x.StartsWith("-nb")) return;   // capture/bench runs keep full speed
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : 60;
        }
        public static float Scale { get; private set; } = 1f;     // the live render scale
        public static float CctvRate => Tier <= 0 ? 0.3f : Tier == 1 ? 0.5f : Tier == 2 ? 0.7f : 1f;   // CCTV round-robin speed factor
        public static bool CctvShadows => Tier >= 3;
        public static NBPerf Instance;

        static UniversalRenderPipelineAsset rt;          // the runtime copy
        static float baseScale = 1f, scaleCap = 1f, forcedScale = -1f;
        float acc, accN, fpsShow, fpsAcc, fpsN, fpsT, cooldown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var g = new GameObject("NBPerf"); DontDestroyOnLoad(g); Instance = g.AddComponent<NBPerf>();
            sceneT = Time.realtimeSinceStartup;
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "NightBuild") Instance.StartCoroutine(Instance.PrewarmFactory());
            int tier = PlayerPrefs.HasKey("nb_tier") ? PlayerPrefs.GetInt("nb_tier") : Detect(out _);
            ShowFps = PlayerPrefs.GetInt("nb_fps", 0) == 1;
            DynamicRes = PlayerPrefs.GetInt("nb_dynres", 1) == 1;
            VSync = PlayerPrefs.GetInt("nb_vsync", 0) == 1; ApplyFrameCap();
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                string v = a[i + 1].ToLowerInvariant();
                if (a[i] == "-quality")
                    tier = v.StartsWith("pot") || v == "verylow" || v == "juda" ? 0 : v.StartsWith("low") || v == "past" ? 1 : v.StartsWith("med") || v == "orta" ? 2 : v.StartsWith("high") || v == "yuqori" ? 3 : v.StartsWith("ult") ? 4 : tier;
                if (a[i] == "-renderscale" && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s))
                    forcedScale = Mathf.Clamp(s, 0.5f, 1f);
            }
            if (!PlayerPrefs.HasKey("nb_tier")) { Detect(out var why); Debug.Log($"NBPERF auto tier {Names[tier]} ({why})"); }
            Set(tier, false);
        }

        /// Pick a tier from the GPU: integrated → Juda past, weak discrete → Past, mid → O'rta, strong → Yuqori.
        public static int Detect(out string why)
        {
            string n = (SystemInfo.graphicsDeviceName ?? "").ToLowerInvariant();
            int vram = SystemInfo.graphicsMemorySize;
            bool igpu = n.Contains("intel") || n.Contains("uhd") || n.Contains("iris") || n.Contains("llvmpipe") || n.Contains("swiftshader")
                     || ((n.Contains("radeon") || n.Contains("amd")) && (n.Contains("vega") || n.Contains("(tm) graphics") || n.EndsWith("radeon graphics")) && !n.Contains("rx"))
                     || n.Contains("adreno") || n.Contains("mali") || n.Contains("apple m");
            int px = Screen.currentResolution.width * Screen.currentResolution.height;
            int t;
            if (igpu || vram < 1800) t = 0;
            else if (vram < 3500 || n.Contains("mx1") || n.Contains("mx2") || n.Contains("mx3") || n.Contains("mx4") || n.Contains("mx5") || n.Contains("gt ") || n.Contains("1050")) t = 1;
            else if (vram < 7000 || n.Contains("1060") || n.Contains("1650") || n.Contains("1660") || n.Contains("rx 5") || n.Contains("3050")) t = 2;
            else t = 3;
            if (px > 2560 * 1440 && t > 0) t--;       // 4K-ish screens cost a tier
            why = $"{SystemInfo.graphicsDeviceName}, {vram} MB, igpu={igpu}, {Screen.currentResolution.width}x{Screen.currentResolution.height}";
            return t;
        }

        public static void Set(int tier, bool save = true)
        {
            Tier = Mathf.Clamp(tier, 0, 4);
            if (save) PlayerPrefs.SetInt("nb_tier", Tier);
            var src = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset q) src = q;
            if (src != null && rt == null) { rt = Instantiate(src); rt.name = src.name + "_NBPerf"; }
            if (rt != null)
            {
                // shadows: the flashlight (an additional light) is the one that matters; the rest scale down
                rt.shadowDistance = new[] { 10f, 15f, 25f, 40f, 60f }[Tier];
                rt.shadowCascadeCount = new[] { 1, 1, 1, 2, 4 }[Tier];
                rt.mainLightShadowmapResolution = new[] { 512, 512, 1024, 2048, 2048 }[Tier];
                rt.additionalLightsShadowmapResolution = new[] { 512, 1024, 1024, 2048, 4096 }[Tier];
                rt.maxAdditionalLightsCount = new[] { 2, 3, 4, 6, 8 }[Tier];
                rt.msaaSampleCount = Tier >= 4 ? 2 : 1;
                SetField(rt, "m_SoftShadowsSupported", Tier >= 2);
                SetField(rt, "m_AdditionalLightShadowsSupported", true);
                rt.supportsCameraOpaqueTexture = false;   // nothing samples the opaque copy: a full-screen copy for nothing
                rt.supportsHDR = Tier >= 1;               // the lowest tier grades in LDR
                SetField(rt, "m_SoftShadowQuality", Tier >= 3 ? 3 : 1);   // keep the torch shadow on every tier
                baseScale = new[] { 0.5f, 0.6f, 0.7f, 0.85f, 1f }[Tier];   // GPU time is fill-bound here (half res = half time)
                rt.upscalingFilter = Tier <= 3 ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Auto;
                scaleCap = forcedScale > 0f ? forcedScale : baseScale;
                Scale = scaleCap; rt.renderScale = Scale;
                // SSAO: off on the two low tiers
                foreach (var data in rt.rendererDataList)
                    if (data != null) foreach (var f in data.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) f.SetActive(Tier >= 3);
                QualitySettings.renderPipeline = rt;
            }
            QualitySettings.lodBias = new[] { 0.5f, 0.8f, 1.2f, 2f, 2.5f }[Tier];
            QualitySettings.globalTextureMipmapLimit = Tier <= 0 ? 1 : 0;
            QualitySettings.anisotropicFiltering = Tier >= 2 ? AnisotropicFiltering.Enable : AnisotropicFiltering.Disable;
            // the lighting thread's look tier (volumetric quality etc.), if it is in this build: 0 Low .. 3 Ultra
            var look = System.Type.GetType("NightBuild.NBLook");
            if (look != null)
            {
                int lt = new[] { 0, 0, 1, 2, 3 }[Tier];
                var fi = look.GetField("Tier", BindingFlags.Public | BindingFlags.Static); if (fi != null) fi.SetValue(null, lt);
                else { var pi = look.GetProperty("Tier", BindingFlags.Public | BindingFlags.Static); if (pi != null && pi.CanWrite) pi.SetValue(null, lt); }
            }
            ApplyCameras();
            Debug.Log($"NBPERF tier {Tier} {Names[Tier]} scale {Scale:0.00} shadows {(rt != null ? rt.shadowDistance : 0)}m ssao {(Tier >= 3)}");
        }

        static void SetField(object o, string name, object v)
        {
            var f = o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) f.SetValue(o, f.FieldType.IsEnum && !(v is System.Enum) ? System.Enum.ToObject(f.FieldType, v) : v);
        }

        /// far clip and per-camera shadows; called on tier change and when a scene loads
        public static void ApplyCameras()
        {
            // the weakest tiers: no bloom (a full-screen blur chain), no torch shadow on Juda past
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
            {
                if (v.sharedProfile == null) continue;
                var prof = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                if (prof.TryGet<Bloom>(out var bl)) { if (!bloomOrig.ContainsKey(bl)) bloomOrig[bl] = bl.active; bl.active = Tier >= 2 && bloomOrig[bl]; }
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.name == "Flashlight") { if (!origShadow.ContainsKey(l)) origShadow[l] = l.shadows; l.shadows = Tier <= 0 ? LightShadows.None : origShadow[l]; }
            var m = Camera.main;
            if (m != null && m.targetTexture == null) m.farClipPlane = Tier <= 0 ? 45f : Tier == 1 ? 60f : Tier == 2 ? 80f : Mathf.Max(m.farClipPlane, 120f);
        }

        void OnEnable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnScene; }
        void OnDisable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnScene; }
        static float sceneT, worstDt; static int hitches; int goodWindows;
        void OnApplicationQuit() { Debug.Log($"NBPERF worst frame {worstDt * 1000f:0} ms, hitches over 250 ms: {hitches}"); }
        void OnScene(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { Debug.Log($"NBPERF scene done worst frame {worstDt * 1000f:0} ms, hitches {hitches}"); worstDt = 0f; hitches = 0; sceneT = Time.realtimeSinceStartup; ApplyCameras(); if (s.name == "Street") StartCoroutine(PrewarmStreet()); else if (s.name == "NightBuild") StartCoroutine(PrewarmFactory()); }

        // first sight of a new material compiles its pipeline on the spot (a hitch mid-walk): draw the street once from a few
        // points into a tiny texture while the screen is still black after the load
        // the same for the factory, from every zone, while the menu is up (a fresh pipeline cache otherwise stalls the cold open)
        static bool factoryWarm;
        System.Collections.IEnumerator PrewarmFactory()
        {
            if (factoryWarm) yield break; factoryWarm = true;
            yield return null; yield return null;
            var main = Camera.main; if (main == null) yield break;
            var go = new GameObject("NBPrewarmCam"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.enabled = false;
            var rtw = new RenderTexture(256, 144, 24, RenderTextureFormat.DefaultHDR); c.targetTexture = rtw;
            float t0 = Time.realtimeSinceStartup; int n = 0; warming++;
            var spots = new[] { new Vector3(-0.5f, 1.6f, 1.8f), new Vector3(8f, 1.6f, -1.95f), new Vector3(15f, 1.6f, -1.9f), new Vector3(20f, 1.6f, -1.95f), new Vector3(27f, 1.6f, -6f), new Vector3(27f, 1.6f, -18f),
                                new Vector3(56f, 1.6f, -7f), new Vector3(23.5f, 1.6f, 5.5f), new Vector3(35f, 1.6f, 11.2f), new Vector3(50f, 1.6f, 8.6f), new Vector3(34.3f, 1.6f, -21f), new Vector3(30f, -2.4f, -8f) };
            foreach (var sp in spots)
                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                {
                    go.transform.SetPositionAndRotation(sp, Quaternion.Euler(8f, yaw, 0f));
                    c.Render(); n++;
                    if (n % 4 == 0) yield return null;
                }
            c.targetTexture = null; rtw.Release(); Destroy(go); warming--;
            Debug.Log($"NBPERF factory prewarm {n} views in {Time.realtimeSinceStartup - t0:0.0} s");
        }

        System.Collections.IEnumerator PrewarmStreet()
        {
            yield return null; yield return null;
            var main = Camera.main; if (main == null) yield break;
            var go = new GameObject("NBPrewarmCam"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.enabled = false;
            var rtw = new RenderTexture(256, 144, 24, RenderTextureFormat.DefaultHDR);
            c.targetTexture = rtw;
            float t0 = Time.realtimeSinceStartup; int n = 0; warming++;
            foreach (float z in new[] { 0f, 30f, 60f, 90f, 120f, 150f, 176f, 200f, 230f })
                foreach (float yaw in new[] { 0f, 90f, -90f, 180f })
                {
                    go.transform.SetPositionAndRotation(new Vector3(main.transform.position.x, 1.7f, z), Quaternion.Euler(0f, yaw, 0f));
                    c.Render(); n++;
                    if (n % 6 == 0) yield return null;
                }
            c.targetTexture = null; rtw.Release(); Destroy(go); warming--;
            Debug.Log($"NBPERF street prewarm {n} views in {Time.realtimeSinceStartup - t0:0.0} s");
        }

        // shadowed lights are the big cost (each shadowed point light renders the casters 6 times): only the nearest few keep
        // their shadow, by tier. The flashlight always keeps its own.
        static readonly System.Collections.Generic.List<Light> shadowLights = new System.Collections.Generic.List<Light>();
        static readonly System.Collections.Generic.Dictionary<Light, LightShadows> origShadow = new System.Collections.Generic.Dictionary<Light, LightShadows>();
        float shadowScan, shadowSort;
        public static int ShadowBudget => new[] { 0, 0, 1, 3, 6 }[Tier];
        void ManageShadows(float dt)
        {
            shadowScan -= dt; shadowSort -= dt;
            if (shadowScan <= 0f)
            {
                shadowScan = 3f; shadowLights.Clear();
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if (l.name == "Flashlight" && Tier <= 0 && l.shadows != LightShadows.None) { if (!origShadow.ContainsKey(l)) origShadow[l] = l.shadows; l.shadows = LightShadows.None; }
                    if (l.type == LightType.Directional || l.name == "Flashlight" || l.name == "MoonThroughWindow" || l.gameObject.scene.name != "NightBuild") continue;   // window moons and the street manage their own
                    if (!origShadow.ContainsKey(l)) origShadow[l] = l.shadows;
                    if (origShadow[l] != LightShadows.None) shadowLights.Add(l);
                }
            }
            if (shadowSort > 0f) return;
            shadowSort = 0.5f;
            var cam = Camera.main; if (cam == null) return;
            Vector3 c = cam.transform.position;
            shadowLights.RemoveAll(l => l == null);
            shadowLights.Sort((a, b) => (a.transform.position - c).sqrMagnitude.CompareTo((b.transform.position - c).sqrMagnitude));
            int budget = ShadowBudget;
            for (int i = 0; i < shadowLights.Count; i++)
            {
                var l = shadowLights[i];
                bool keep = i < budget && l.isActiveAndEnabled && (l.transform.position - c).magnitude < l.range + 4f;
                var want = keep ? (Tier >= 2 ? origShadow[l] : LightShadows.Hard) : LightShadows.None;
                if (l.shadows != want) l.shadows = want;
            }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            ManageShadows(dt);
            if (NBInput.Pressed(NBKey.F3)) { ShowFps = !ShowFps; PlayerPrefs.SetInt("nb_fps", ShowFps ? 1 : 0); }
            fpsAcc += dt; fpsN++; fpsT += dt;
            if (fpsT >= 0.5f) { fpsShow = fpsN / fpsAcc; fpsAcc = 0f; fpsN = 0; fpsT = 0f; }

            // hitch log: any frame over 0.25 s after the first 2 s of a scene, and the worst one per scene
            if (Time.realtimeSinceStartup - sceneT > 2f)
            {
                if (dt > 0.25f) { hitches++; Debug.Log($"NBPERF hitch {dt * 1000f:0} ms scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} t={Time.realtimeSinceStartup - sceneT:0.0}"); }
                if (dt > worstDt) worstDt = dt;
            }
            // dynamic resolution. Frames over 0.1 s are loads/hitches, not load on the GPU: skipped. With the 60 fps cap the game can
            // never run "faster than needed", so it steps back up after it has held the target for a while (not on spare headroom)
            if (!DynamicRes || rt == null || forcedScale > 0f) return;
            if (dt > 0.1f || Time.timeScale == 0f || Time.realtimeSinceStartup - sceneT < 4f) return;
            acc += dt; accN++; cooldown -= dt;
            if (acc < 2f) return;
            float avg = acc / accN; acc = 0f; accN = 0;
            if (cooldown > 0f) return;
            float target = Tier <= 0 ? 1f / 30f : 1f / 60f;
            float minS = Tier <= 0 ? 0.42f : Tier == 1 ? 0.5f : 0.6f;
            if (avg > target * 1.12f) { goodWindows = 0; if (Scale > minS) { Scale = Mathf.Max(minS, Scale - 0.05f); rt.renderScale = Scale; cooldown = 1f; Debug.Log($"NBPERF dynres down {Scale:0.00} ({1f / avg:0} fps)"); } }
            else if (avg < target * 1.03f) { if (++goodWindows >= 3 && Scale < scaleCap) { goodWindows = 0; Scale = Mathf.Min(scaleCap, Scale + 0.05f); rt.renderScale = Scale; cooldown = 2f; Debug.Log($"NBPERF dynres up {Scale:0.00} ({1f / avg:0} fps)"); } }
            else goodWindows = 0;
        }

        GUIStyle st;
        static int warming; GUIStyle wst;
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (warming > 0)
            {
                if (wst == null) wst = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 45), alignment = TextAnchor.LowerRight, normal = { textColor = new Color(0.85f, 0.85f, 0.8f, 0.85f) } };
                GUI.Label(new Rect(Screen.width - 420, Screen.height - 60, 400, 44), "Yuklanmoqda" + new string('.', 1 + (int)(Time.realtimeSinceStartup * 3f) % 3), wst);
            }
            if (!ShowFps) return;
            if (st == null) st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(12, Screen.height / 60), normal = { textColor = new Color(0.8f, 1f, 0.8f) } };
            GUI.Label(new Rect(10, 6, 400, 40), $"{fpsShow:0} FPS  {1000f / Mathf.Max(1f, fpsShow):0.0} ms  {Names[Tier]}  {Mathf.RoundToInt(Scale * 100)}%", st);
        }
    }
}
