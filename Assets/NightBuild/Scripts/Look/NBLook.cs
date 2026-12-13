using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace NightBuild
{
    /// One owner for the look of the NII scene (workshop + institute): the colour grade, ambient, fog,
    /// volumetric haze, light colours, fake bounce light and the cold light through the windows.
    /// Everything is built in code at load, so an empty saved profile can never ship again.
    /// Per-zone grades blend by player position. Values can be overridden without a rebuild:
    ///   -nbLookCfg a.json[;b.json...]   (the -nbZones tour captures every view once per file)
    /// Refs: reference/GRADING_NOTES.md, LIGHTING_SPEC*.md, POLISH_GUIDE.md. The street grade is not ours.
    public class NBLook : MonoBehaviour
    {
        // ------------------------------------------------------------------ config
        [Serializable] public class Zone
        {
            public string name = "Default";
            public float x0 = -999, z0 = -999, x1 = 999, z1 = 999, y0 = -999, y1 = 999, feather = 2.5f;
            public float exposure = 1.0f, contrast = 18f, saturation = -30f, temperature = -8f, tint = 2f;
            public float lift = 0.003f;                       // LiftGammaGain lift.w (HDR grading: ~1:1 linear): film black p5 6-9, never 0. 0.012 gave p5 ~30 (washed)
            public float gain = -0.12f;                       // highlights roll off ~200-215, never clip
            public Color shadows = new Color(0.97f, 1.0f, 1.04f, 0f);   // SMH: shadows faintly cold
            public Color highlights = new Color(1.02f, 1.0f, 0.98f, 0f);
            public float ambient = 0.034f;                    // flat ambient level (linear): uniform fill, no blobs; gaps dim grey, never black
            public Color ambientTint = new Color(0.92f, 0.97f, 1.1f);
            public Color fog = new Color(0.035f, 0.038f, 0.044f);   // grey haze, not a black hole (0.075 floored the darks at ~20)
            public float fogDensity = 0.03f;
            public float haze = 0.10f;                        // volumetric density (light shafts)
            public float hazeScatter = 0.15f;
        }
        [Serializable] public class LightRule
        {
            public string match = "";                         // name prefix (or contains when it starts with *)
            public float mul = 1f, rangeMul = 1f;
            public Color color = new Color(0, 0, 0, 0);       // a = 0: keep
            public float haze = 0f;                           // volumetric scattering for this light (0 = none)
            public float bounce = -1f;                        // -1: use cfg.bounce
        }
        [Serializable] public class Cfg
        {
            public Zone[] zones;
            public LightRule[] lights;
            public float bounce = 0.0f, bounceRange = 1.1f;   // fake first bounce: OFF, its point lights read as glowing blobs ("сияние"); ambient carries the fill
            public Color bounceTint = new Color(0.9f, 0.9f, 0.88f);
            public float moon = 45f, moonRange = 12f, moonBounce = 0.0f, moonHaze = 2.2f, moonDist = 2.6f, moonTilt = 0.62f;
            public Color moonColor = new Color(0.62f, 0.71f, 0.9f);
            public bool moonShadows = true, moonCookie = true, moonInside = true;   // inside: spot just inside the pane (the outside spot measured no light at all)
            public Color glassBase = new Color(0.035f, 0.04f, 0.05f), glassGlow = new Color(0.05f, 0.06f, 0.075f);
            public float vignette = 0.28f, grain = 0.16f, bloom = 0.0f;
            public bool volumetric = true; public int hazeSteps = 40; public float hazeDistance = 30f;
            public bool smaa = true;
            // global trims for quick sweeps (-nbLookCfg json with only these keys)
            public float exposureAdd = 0.25f, ambientMul = 1.4f, fogMul = 1f, liftAdd = 0f, satAdd = 0f, hazeMul = 1f, lightMul = 1f;
            public string label = "default";
        }

        /// Performance tier (0 Low, 1 Medium, 2 High, 3 Ultra). The grade is identical at every tier; only cost changes:
        /// window shadows (0/2/3/4 nearest), practical-light shadows (off at Low), volumetric steps (off/24/40/64), AA (FXAA/SMAA med/high/high).
        public static int Tier { get => tier; set { tier = Mathf.Clamp(value, 0, 3); if (Instance != null) Instance.ApplyTier(); } }
        static int tier = 2;
        static readonly int[] TierMoonShadows = { 0, 2, 3, 4 }, TierHazeSteps = { 0, 24, 40, 64 };
        readonly Dictionary<Light, LightShadows> baseShadows = new Dictionary<Light, LightShadows>();

        void ApplyTier()
        {
            if (haze != null) { P(haze, "enabled", tier > 0 && C.volumetric); P(haze, "maxSteps", tier > 0 ? TierHazeSteps[tier] : 8); }
            foreach (var kv in baseShadows)
                if (kv.Key != null && !kv.Key.name.StartsWith("NBLookMoon")) kv.Key.shadows = tier == 0 ? LightShadows.None : kv.Value;
            lastCam = null; shadowT = 0f;   // re-apply AA and window shadows next frame
            Debug.Log("NBLOOK tier " + tier);
        }

        public static NBLook Instance { get; private set; }
        public static bool Active => Instance != null && Instance.isActiveAndEnabled;
        public static Cfg C = Defaults();
        static List<Cfg> queue = new List<Cfg>();

        public static Cfg Defaults()
        {
            var c = new Cfg();
            c.zones = new[]
            {
                // institute default: corridors, offices, security post, archive. Neutral-cool Soviet grey.
                new Zone { name = "Default" },
                // workshop: the film-matched look (LIGHTING_SPEC.md type A/B: lamp side ~5x the dark side, R-B +5..+9)
                new Zone { name = "Workshop", x0 = -12, z0 = -12, x1 = 2.7f, z1 = 12, y0 = -1.5f, y1 = 6, feather = 1.2f,
                    exposure = 0.55f, contrast = 14f, saturation = -20f, temperature = -3f, tint = 1f, lift = 0.003f, gain = -0.32f,
                    shadows = new Color(1f, 1f, 1.02f, 0f), highlights = new Color(1.02f, 1f, 0.98f, 0f),
                    ambient = -1f, fog = new Color(0.03f, 0.03f, 0.032f), fogDensity = 0.012f, haze = 0.05f },
                // assembly hall: 8 m high, moonlight shafts from high windows, the densest grey fog
                new Zone { name = "Hall", x0 = 12, z0 = -30, x1 = 42, z1 = -5, y0 = -1.5f, y1 = 12, feather = 3f,
                    exposure = 1.1f, temperature = -12f, ambient = 0.03f, fog = new Color(0.045f, 0.05f, 0.058f), fogDensity = 0.036f, haze = 0.16f, hazeScatter = 0.2f },
                new Zone { name = "Yard", x0 = 20, z0 = -45, x1 = 34, z1 = -30, y0 = -1.5f, y1 = 15, feather = 3f,
                    exposure = 1.1f, temperature = -10f, ambient = 0.032f, fog = new Color(0.07f, 0.075f, 0.085f), fogDensity = 0.05f, haze = 0.2f },
                // server hall: cold blue LED light (film R-B -10..-38), still desaturated
                new Zone { name = "Servers", x0 = 54, z0 = -9, x1 = 72, z1 = 5, y0 = -1.5f, y1 = 8, feather = 2.5f,
                    exposure = 1.05f, contrast = 18f, saturation = -32f, temperature = -12f, tint = -1f, ambient = 0.034f, ambientTint = new Color(0.9f, 0.95f, 1.08f),
                    fog = new Color(0.025f, 0.033f, 0.048f), fogDensity = 0.03f, haze = 0.14f },
                new Zone { name = "Stairwell", x0 = 4, z0 = -23.3f, x1 = 12, z1 = -20.7f, y0 = -4.5f, y1 = 3.5f, feather = 1.5f,
                    exposure = 1.0f, saturation = -45f, temperature = -12f, ambient = 0.024f, ambientTint = new Color(0.95f, 0.98f, 1.04f), fog = new Color(0.035f, 0.036f, 0.04f), fogDensity = 0.03f, haze = 0.12f },
                // basement: warm tungsten pools in cold darkness (R-B +8..+15)
                new Zone { name = "Basement", y0 = -12f, y1 = -2.2f, feather = 1.2f,
                    exposure = 1.0f, saturation = -30f, temperature = 0f, ambient = 0.022f, ambientTint = new Color(0.95f, 0.97f, 1.05f),
                    fog = new Color(0.034f, 0.034f, 0.036f), fogDensity = 0.034f, haze = 0.14f },
            };
            c.lights = new[]
            {
                new LightRule { match = "Bounce_", mul = 0f },                                   // replaced by per-pool bounce
                new LightRule { match = "EmergencyLight", mul = 1.6f, color = new Color(0.98f, 0.86f, 0.78f), haze = 0.8f },
                new LightRule { match = "TunnelBulb", mul = 1.1f, color = new Color(1f, 0.8f, 0.6f), haze = 0.6f },
                new LightRule { match = "BreakerLight", color = new Color(1f, 0.82f, 0.62f), haze = 0.6f },
                new LightRule { match = "ServerLight", mul = 0.7f, color = new Color(0.72f, 0.82f, 1f), haze = 0.5f },
                new LightRule { match = "AisleFill", mul = 0.55f, color = new Color(0.62f, 0.72f, 0.88f) },   // soft cool fill so rack fronts read (was the wall halos at full power)
                new LightRule { match = "NestLight", haze = 0.8f },
                new LightRule { match = "MoonShaft", mul = 1.2f, color = new Color(0.62f, 0.7f, 0.9f), haze = 2.5f, bounce = 0.1f },
                new LightRule { match = "YardMoon", color = new Color(0.62f, 0.7f, 0.9f), haze = 1.5f },
                new LightRule { match = "YardLamp", color = new Color(1f, 0.7f, 0.4f), haze = 1.4f },
                new LightRule { match = "DockLamp", color = new Color(1f, 0.72f, 0.45f), haze = 1.0f },
                new LightRule { match = "YardDoorLamp", haze = 1.0f },
                new LightRule { match = "TubeLight", haze = 0.35f },
                new LightRule { match = "FlickerLight", haze = 0.35f },
                new LightRule { match = "BulbLight", haze = 0.45f },
                new LightRule { match = "HighBayLight", haze = 0.5f },
                new LightRule { match = "KeysLamp", mul = 0.4f },   // the keys cue lit a drawer hot white from nowhere
                new LightRule { match = "CCTVGlow", mul = 0.35f },   // was a white halo on the wall above the monitors
                new LightRule { match = "LampGlow", mul = 0.35f },   // point light hugging the note wall: the blown white patch
                new LightRule { match = "LampSpot", mul = 0.45f, haze = 0.25f, bounce = 0f },   // the note wall blew out white (glare): capped                  // workshop lamp: its bounce is LampBounce_Chair
                new LightRule { match = "ShelfBulb", haze = 0.3f },
            };
            return c;
        }

        // ------------------------------------------------------------------ boot
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbLookCfg")
                    foreach (var f in a[i + 1].Split(';'))
                    {
                        try { var c = Defaults(); JsonUtility.FromJsonOverwrite(File.ReadAllText(f), c); if (c.label == "default") c.label = Path.GetFileNameWithoutExtension(f); queue.Add(c); }
                        catch (Exception e) { Debug.LogWarning("NBLOOK cfg " + f + ": " + e.Message); }
                    }
            if (queue.Count > 0) C = queue[0];
            SceneManager.sceneLoaded += (s, m) => OnScene(s);
        }

        static void OnScene(Scene s)
        {
            if (s.name != "NightBuild") return;                 // the street keeps its own grade
            if (Instance != null) return;
            new GameObject("NBLook").AddComponent<NBLook>();
        }

        // ------------------------------------------------------------------ state
        VolumeProfile prof; Volume vol;
        ColorAdjustments ca; WhiteBalance wb; LiftGammaGain lgg; ShadowsMidtonesHighlights smh; Vignette vig; FilmGrain grain; Bloom bloom; Tonemapping tm;
        VolumeComponent haze;   // VolumetricFogVolumeComponent (com.cqf.urpvolumetricfog), found by reflection: optional
        readonly List<(Light src, Light b, float k)> bounces = new List<(Light, Light, float)>();
        readonly List<Light> moons = new List<Light>();
        readonly Dictionary<Light, float> baseInt = new Dictionary<Light, float>();
        readonly Dictionary<Light, Color> baseCol = new Dictionary<Light, Color>();
        readonly Dictionary<Light, float> baseRange = new Dictionary<Light, float>();
        float shadowT; Zone now = new Zone();
        public string ZoneName { get; private set; } = "";

        void Awake()
        {
            Instance = this;
            FixProbes();
            BuildProfile();
            Rig(true);
            ApplyTier();
            Debug.Log($"NBLOOK up cfg={C.label} lights={baseInt.Count} bounce={bounces.Count} moons={moons.Count} volumetric={(haze != null)}");
        }

        /// Builds skip the probe bake (-nbNoBake) but the scene still has a LightProbeGroup: renderers then sample
        /// empty (black) probes and the ambient never reaches them, so every dark area fell to the lift floor.
        /// Measured: ambient x0.7..x1.5 changed nothing. Empty probes -> use the ambient probe instead.
        void FixProbes()
        {
            var lp = LightmapSettings.lightProbes;
            float mx = 0f; int n = 0;
            if (lp != null && lp.bakedProbes != null)
            {
                var b = lp.bakedProbes; n = b.Length;
                for (int i = 0; i < b.Length; i++) mx = Mathf.Max(mx, Mathf.Abs(b[i][0, 0]), Mathf.Abs(b[i][1, 0]), Mathf.Abs(b[i][2, 0]));
            }
            bool empty = lp == null || n == 0 || mx < 1e-4f;
            int off = 0;
            if (empty)
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (r.lightProbeUsage == LightProbeUsage.BlendProbes) { r.lightProbeUsage = LightProbeUsage.Off; off++; }
            Debug.Log($"NBLOOK probes count={n} maxDC={mx:0.0000} empty={empty} -> {off} renderers on the ambient probe");
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------------ grade
        void BuildProfile()
        {
            prof = ScriptableObject.CreateInstance<VolumeProfile>();
            prof.name = "NBLook_Grade";
            tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.Neutral);   // ACES crushes and saturates the darks
            ca = prof.Add<ColorAdjustments>(true);
            wb = prof.Add<WhiteBalance>(true);
            lgg = prof.Add<LiftGammaGain>(true);
            smh = prof.Add<ShadowsMidtonesHighlights>(true);
            vig = prof.Add<Vignette>(true); vig.color.Override(new Color(0.01f, 0.012f, 0.016f)); vig.smoothness.Override(0.5f); vig.rounded.Override(false);
            grain = prof.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin1); grain.response.Override(0.8f);
            bloom = prof.Add<Bloom>(true); bloom.threshold.Override(1.3f); bloom.scatter.Override(0.5f);
            var chr = prof.Add<ChromaticAberration>(true); chr.intensity.Override(0f);
            var ld = prof.Add<LensDistortion>(true); ld.intensity.Override(0f);
            var mb = prof.Add<MotionBlur>(true); mb.intensity.Override(0f);
            var dof = prof.Add<DepthOfField>(true); dof.mode.Override(DepthOfFieldMode.Off);
            // hue vs sat: tame the yellow-green of old fluorescent paint; reds stay as accents
            var cc = prof.Add<ColorCurves>(true);
            var hk = new[] { new Keyframe(0f, 0.5f), new Keyframe(0.08f, 0.5f), new Keyframe(0.15f, 0.36f), new Keyframe(0.3f, 0.4f), new Keyframe(0.45f, 0.5f), new Keyframe(1f, 0.5f) };
            cc.hueVsSat.Override(new TextureCurve(hk, 0.5f, true, new Vector2(0f, 1f)));
            // the deepest shadows go neutral grey, never saturated blue or red
            var lk = new[] { new Keyframe(0f, 0.25f), new Keyframe(0.18f, 0.5f), new Keyframe(1f, 0.5f) };
            cc.lumVsSat.Override(new TextureCurve(lk, 0.5f, false, new Vector2(0f, 1f)));
            if (C.volumetric && FogType != null)
            {
                haze = prof.Add(FogType, true);
                P(haze, "enabled", true);
                P(haze, "distance", C.hazeDistance);
                P(haze, "baseHeight", -6f); P(haze, "maximumHeight", 12f);
                P(haze, "attenuationDistance", 45f);
                P(haze, "enableMainLightContribution", false);
                P(haze, "enableAdditionalLightsContribution", true);
                P(haze, "anisotropy", 0.35f);
                P(haze, "tint", Color.white);
                P(haze, "maxSteps", C.hazeSteps);
                P(haze, "blurIterations", 2);
            }

            // take over the scene's base volume (keeps Fear/FX/menu volumes above it working)
            Volume best = null;
            foreach (var v in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (v.name == "NBInstituteGrade") v.weight = 0f;
                if (v.isGlobal && v.name == "Volume_Base") best = v;
            }
            if (best == null) { best = new GameObject("Volume_Base").AddComponent<Volume>(); best.isGlobal = true; best.priority = 0f; }
            vol = best; vol.sharedProfile = prof; vol.weight = 1f;
            Apply(Blend(Vector3.zero), true);
        }

        Zone Blend(Vector3 p)
        {
            var zs = C.zones; Zone d = zs[0];
            float wsum = 0f; var acc = new Zone(); Zero(acc);
            for (int i = 1; i < zs.Length; i++)
            {
                var z = zs[i];
                float dx = Mathf.Max(z.x0 - p.x, 0f, p.x - z.x1), dz = Mathf.Max(z.z0 - p.z, 0f, p.z - z.z1), dy = Mathf.Max(z.y0 - p.y, 0f, p.y - z.y1);
                float w = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dz * dz + dy * dy) / Mathf.Max(0.01f, z.feather));
                w = w * w * (3f - 2f * w);
                if (w <= 0f) continue;
                w = Mathf.Min(w, 1f - wsum); if (w <= 0f) break;   // first zone listed wins overlaps
                Add(acc, z, w); wsum += w;
                if (wsum >= 0.999f) { ZoneName = z.name; break; }
            }
            if (wsum < 1f) Add(acc, d, 1f - wsum);
            if (wsum < 0.5f) ZoneName = d.name;
            return acc;
        }

        static void Zero(Zone a)
        {
            a.exposure = a.contrast = a.saturation = a.temperature = a.tint = a.lift = a.gain = a.ambient = a.fogDensity = a.haze = a.hazeScatter = 0f;
            a.shadows = a.highlights = a.ambientTint = a.fog = new Color(0, 0, 0, 0);
        }

        static void Add(Zone a, Zone z, float w)
        {
            a.exposure += z.exposure * w; a.contrast += z.contrast * w; a.saturation += z.saturation * w;
            a.temperature += z.temperature * w; a.tint += z.tint * w; a.lift += z.lift * w; a.gain += z.gain * w;
            a.shadows += z.shadows * w; a.highlights += z.highlights * w;
            // ambient -1 = the workshop's own lamp-driven fill (NBNightManager's rule)
            float amb = z.ambient >= 0f ? z.ambient : Mathf.GammaToLinearSpace(WorkshopAmbient()) / 0.6f;   // NBNightManager's values are gamma-space colours
            a.ambient += amb * w; a.ambientTint += (z.ambient >= 0f ? z.ambientTint : Color.white) * w;
            a.fog += z.fog * w; a.fogDensity += z.fogDensity * w; a.haze += z.haze * w; a.hazeScatter += z.hazeScatter * w;
        }

        static float WorkshopAmbient()
        {
            var n = NBNightManager.Instance;
            if (n == null) return 0.05f;
            if (n.AmbientOverride.HasValue) return n.AmbientOverride.Value.grayscale;
            return n.LampOn ? 0.055f : 0.036f;
        }

        void Apply(Zone z, bool snap)
        {
            ca.postExposure.Override(z.exposure + C.exposureAdd); ca.contrast.Override(z.contrast); ca.saturation.Override(Mathf.Clamp(z.saturation + C.satAdd, -100f, 100f));
            ca.colorFilter.Override(Color.white);
            wb.temperature.Override(z.temperature); wb.tint.Override(z.tint);
            lgg.lift.Override(new Vector4(1f, 1f, 1f, z.lift + C.liftAdd));
            lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0f));
            lgg.gain.Override(new Vector4(1f, 1f, 1f, z.gain));
            smh.shadows.Override(new Vector4(z.shadows.r, z.shadows.g, z.shadows.b, 0f));
            smh.highlights.Override(new Vector4(z.highlights.r, z.highlights.g, z.highlights.b, 0f));
            vig.intensity.Override(C.vignette); grain.intensity.Override(C.grain); bloom.intensity.Override(C.bloom);
            if (haze != null) { P(haze, "density", Mathf.Clamp01(z.haze * C.hazeMul)); P(haze, "scattering", z.hazeScatter); }

            if (!NBEscape.Running)
            {
                RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = snap ? z.fog : Color.Lerp(RenderSettings.fogColor, z.fog, Time.deltaTime * 2f);
                float fd = z.fogDensity * C.fogMul;
                RenderSettings.fogDensity = snap ? fd : Mathf.Lerp(RenderSettings.fogDensity, fd, Time.deltaTime * 2f);
                // zone ambient is LINEAR; RenderSettings.ambientLight is a gamma-space colour (0.031 gave a probe of 0.003:
                // the ambient was ~10x weaker than meant, which is why it never lifted the darks)
                var want = (z.ambientTint * (z.ambient * C.ambientMul)).gamma; want.a = 1f;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = snap ? want : Color.Lerp(RenderSettings.ambientLight, want, Time.deltaTime * 3f);
                // URP lights from the ambient probe, not ambientLight: rebuild it, or nothing changes at runtime
                var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(RenderSettings.ambientLight); RenderSettings.ambientProbe = sh;
            }
            now = z;
        }

        // ------------------------------------------------------------------ lights
        void Rig(bool first)
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional || l.name.StartsWith("NBLook")) continue;
                if (!baseInt.ContainsKey(l)) { baseInt[l] = l.intensity; baseCol[l] = l.color; baseRange[l] = l.range; if (l.shadows != LightShadows.None && l.name != "Flashlight") baseShadows[l] = l.shadows; }
                var r = Rule(l.name);
                if (r != null)   // lights without a rule are left alone (scripts animate many of them)
                {
                    l.intensity = baseInt[l] * r.mul * C.lightMul;
                    l.range = baseRange[l] * r.rangeMul;
                    l.color = r.color.a > 0f ? new Color(r.color.r, r.color.g, r.color.b) : baseCol[l];
                    if (r.mul <= 0f) l.enabled = false;
                }
                if (C.volumetric && r != null && r.haze > 0f) HazeLight(l, r.haze, 0.3f, 0.25f);
                if (first) MaybeBounce(l, r);
            }
            if (first) { Windows(); RackSkin(); }
        }

        static LightRule Rule(string n)
        {
            foreach (var r in C.lights)
            {
                if (string.IsNullOrEmpty(r.match)) continue;
                if (r.match[0] == '*' ? n.Contains(r.match.Substring(1)) : n.StartsWith(r.match)) return r;
            }
            return null;
        }

        /// A ceiling fixture lights a pool on the floor; the pool lights the walls and ceiling around it.
        /// Without baked GI that first bounce is a soft, shadowless point light just above the pool.
        void MaybeBounce(Light l, LightRule r)
        {
            float k = r != null && r.bounce >= 0f ? r.bounce : C.bounce;
            if (k <= 0f || l.type != LightType.Spot || l.transform.forward.y > -0.6f || l.range < 2f) return;
            if (!Physics.Raycast(l.transform.position, Vector3.down, out var hit, l.range, ~(1 << 2), QueryTriggerInteraction.Ignore)) return;
            var g = new GameObject("NBLookBounce_" + l.name);
            g.transform.SetParent(l.transform, false);
            g.transform.position = hit.point + Vector3.up * 0.45f;
            var b = g.AddComponent<Light>();
            b.type = LightType.Point; b.shadows = LightShadows.None;
            b.color = l.color * C.bounceTint;
            b.range = Mathf.Max(3f, l.range * C.bounceRange);
            b.intensity = l.intensity * k;
            b.renderMode = LightRenderMode.ForcePixel;
            bounces.Add((l, b, k));
        }

        /// Cold moon/streetlight through every window: a spot outside the pane aimed in and down, with a cookie of the
        /// frame, so the bars land on the floor and desks and show as soft shafts in the haze. Works whether or not the
        /// wall behind the glass is cut (the cookie limits the beam to the pane); with a real opening it also casts shadows.
        void Windows()
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t.name != "WinGlass") continue;
                var rend = t.GetComponent<Renderer>(); if (rend == null) continue;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                Glass(rend);
                // inner glass panes / any transparent sibling must not block the beam once its shadows are on
                var win = t.parent != null ? t.parent : t;
                foreach (var pr in win.GetComponentsInChildren<Renderer>())
                    if (pr.name.StartsWith("WinPane") || pr.name.StartsWith("WinGlass") || (pr.sharedMaterial != null && pr.sharedMaterial.renderQueue >= 2500))
                        pr.shadowCastingMode = ShadowCastingMode.Off;
                var bnd = rend.bounds;
                Vector3 n = t.forward; n.y = 0f;
                // the pane's thin axis is its normal
                var ls = t.lossyScale;
                if (Mathf.Abs(ls.x) < Mathf.Abs(ls.z)) n = t.right;
                n.y = 0f; if (n.sqrMagnitude < 0.01f) continue; n.Normalize();
                Vector3 c = bnd.center;
                bool fa = Floor(c + n * 1.6f), fb = Floor(c - n * 1.6f);
                Vector3 inward = fa && !fb ? n : (!fa && fb ? -n : (Vector3.Dot(n, -c) > 0f ? n : -n));
                float w = Mathf.Max(Mathf.Abs(Vector3.Dot(bnd.size, Vector3.Cross(Vector3.up, inward))), 0.4f);
                float h = Mathf.Max(bnd.size.y, 0.4f);
                Vector3 dir = (inward + Vector3.down * C.moonTilt).normalized;
                Vector3 pos = C.moonInside ? c + inward * 0.12f + Vector3.up * 0.05f : c - dir * C.moonDist;
                var g = new GameObject("NBLookMoon");
                g.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, Vector3.up));
                g.transform.SetParent(t, true);
                var l = g.AddComponent<Light>();
                l.type = LightType.Spot; l.color = C.moonColor; l.intensity = C.moon; l.range = C.moonRange;
                float cosT = Vector3.Dot(dir, inward);
                float half = Mathf.Max(w * 0.5f, h * 0.5f * cosT) * 1.12f;
                l.spotAngle = 2f * Mathf.Atan(half / C.moonDist) * Mathf.Rad2Deg * (C.moonInside ? 1.35f : 1f); l.innerSpotAngle = l.spotAngle * 0.9f;
                l.cookie = Cookie(w / (2f * half), h * cosT / (2f * half));
                l.shadows = LightShadows.None; l.shadowStrength = 0.9f;   // inside the pane the cookie draws the frame; real shadows off (frame parts next to the light blocked most of it) l.shadowBias = 0.02f; l.shadowNormalBias = 0.2f;
                // shadows only if the wall behind the pane is really open (else the wall would block it)
                bool open = !C.moonInside;   // the exterior card and the glass itself don't count as wall
                if (!C.moonInside) foreach (var hh in Physics.RaycastAll(pos, dir, C.moonDist - 0.12f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                    if (!hh.collider.name.StartsWith("Win")) { open = false; break; }
                if (!open) g.name = "NBLookMoon_cookieOnly";
                Debug.Log($"NBLOOK moon {(t.parent != null ? t.parent.name : "-")}/{t.name} at {c} in={inward} w={w:0.00} h={h:0.00} angle={l.spotAngle:0.0} open={open}");
                if (C.volumetric) HazeLight(l, C.moonHaze, 0.45f, 0.1f);
                moons.Add(l);
                // the moonlit patch on the floor lights the room around it, so the window wall is not a black slab
                if (C.moonBounce > 0f && Physics.Raycast(c + dir * 0.3f, dir, out var fh, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                {
                    var bg = new GameObject("NBLookBounce_Moon"); bg.transform.SetParent(g.transform, false);
                    bg.transform.position = fh.point + fh.normal * 0.4f;
                    var b = bg.AddComponent<Light>(); b.type = LightType.Point; b.shadows = LightShadows.None;
                    b.color = C.moonColor * C.bounceTint; b.range = 5f; b.intensity = C.moon * C.moonBounce;
                    bounces.Add((l, b, C.moonBounce));
                }
            }
        }

        // ------------------------------------------------------------------ optional volumetric package (MIT, CristianQiu)
        static Type fogType, fogLightType; static bool fogLooked;
        static Type FogType { get { Look(); return fogType; } }
        static void Look()
        {
            if (fogLooked) return; fogLooked = true;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (fogType == null) fogType = asm.GetType("VolumetricFogVolumeComponent");
                if (fogLightType == null) fogLightType = asm.GetType("VolumetricAdditionalLight");
            }
            Debug.Log($"NBLOOK volumetric package {(fogType != null && fogLightType != null ? "found" : "missing (plain fog only)")}");
        }

        /// Set a VolumeParameter field by name and mark it overridden.
        static void P(VolumeComponent c, string field, object value)
        {
            var f = c.GetType().GetField(field); if (f == null) return;
            if (!(f.GetValue(c) is VolumeParameter vp)) return;
            vp.overrideState = true;
            var pv = vp.GetType().GetProperty("value"); if (pv == null) return;
            var t = pv.PropertyType;
            pv.SetValue(vp, t == typeof(float) ? Convert.ToSingle(value) : t == typeof(int) ? Convert.ToInt32(value) : value);
        }

        static void HazeLight(Light l, float scattering, float anisotropy, float radius)
        {
            Look(); if (fogLightType == null || l == null) return;
            if (l.GetComponent<UniversalAdditionalLightData>() == null) l.gameObject.AddComponent<UniversalAdditionalLightData>();
            var v = l.GetComponent(fogLightType) ?? l.gameObject.AddComponent(fogLightType);
            fogLightType.GetProperty("Scattering")?.SetValue(v, scattering);
            fogLightType.GetProperty("Anisotropy")?.SetValue(v, anisotropy);
            fogLightType.GetProperty("Radius")?.SetValue(v, radius);
        }

        static bool Floor(Vector3 p) => UnityEngine.AI.NavMesh.SamplePosition(p + Vector3.down * 1.6f, out _, 0.9f, UnityEngine.AI.NavMesh.AllAreas);


        /// Server racks were bare 0.06-albedo boxes: pure black slabs. Give them a dark brushed-steel door skin with
        /// vent slots, door seams, a handle and a label plate, so the cool fill shows them as metal cabinets.
        void RackSkin()
        {
            Material skin = null; int n = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial; if (m == null) continue;
                var c = r.bounds.center;
                bool inHall = c.x > 54f && c.x < 72f && c.z > -9f && c.z < 5f && c.y > -0.5f && c.y < 3f;
                // the scene builder saves it as "NB_InstRackBody"; also catch the Rack_r_j boxes by name in the hall
                if (!(m.name.Contains("RackBody") || (inHall && r.name.StartsWith("Rack_") && r.bounds.size.y > 1.5f))) continue;
                if (skin == null)
                {
                    skin = new Material(m) { name = "NBLook_RackSkin" };
                    const int W = 128, H = 256;
                    var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "NBLook_RackDoor", anisoLevel = 4 };
                    var rnd = new System.Random(11);
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            float v = 0.30f + 0.025f * (float)rnd.NextDouble() + 0.02f * Mathf.Sin(y * 0.9f + x * 0.05f);   // brushed steel
                            if (x < 3 || x > W - 4 || y < 3 || y > H - 4) v = 0.12f;                                       // frame edge
                            else if (x == W / 2 || x == W / 2 + 1) v = 0.08f;                                               // door seam
                            else if (y > 40 && y < 216 && (x % 64) > 10 && (x % 64) < 54 && (y % 6) < 2) v = 0.07f;          // vent slots
                            if (x > W / 2 + 6 && x < W / 2 + 10 && y > 112 && y < 150) v = 0.55f;                           // handle
                            if (y > 222 && y < 236 && x > 14 && x < 50) v = 0.62f;                                          // label plate
                            tex.SetPixel(x, y, new Color(v, v, v * 1.04f, 1f));
                        }
                    tex.Apply(true);
                    if (skin.HasProperty("_BaseMap")) skin.SetTexture("_BaseMap", tex);
                    if (skin.HasProperty("_MainTex")) skin.SetTexture("_MainTex", tex);
                    if (skin.HasProperty("_BaseColor")) skin.SetColor("_BaseColor", new Color(0.62f, 0.65f, 0.7f));
                    if (skin.HasProperty("_Metallic")) skin.SetFloat("_Metallic", 0.35f);
                    if (skin.HasProperty("_Smoothness")) skin.SetFloat("_Smoothness", 0.32f);
                }
                r.sharedMaterial = skin; n++;
            }
            Debug.Log("NBLOOK racks skinned=" + n);
        }

        static Material glassMat;
        void Glass(Renderer r)
        {
            // flat saturated blue reads fake: moonlit fog outside, dim grey-blue, a little brighter at the bottom (the street glow)
            if (glassMat == null)
            {
                glassMat = new Material(r.sharedMaterial) { name = "NBLook_NightGlass" };
                var tex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "NBLook_GlassGrad" };
                var rnd = new System.Random(7);
                for (int y = 0; y < 64; y++)
                {
                    float v = Mathf.Lerp(1.25f, 0.6f, y / 63f) * (0.92f + 0.08f * (float)rnd.NextDouble());
                    for (int x = 0; x < 4; x++) tex.SetPixel(x, y, new Color(v, v, v, 1f));
                }
                tex.Apply();
                if (glassMat.HasProperty("_BaseColor")) glassMat.SetColor("_BaseColor", C.glassBase);
                if (glassMat.HasProperty("_Smoothness")) glassMat.SetFloat("_Smoothness", 0.35f);
                if (glassMat.HasProperty("_EmissionMap")) glassMat.SetTexture("_EmissionMap", tex);
                if (glassMat.HasProperty("_EmissionColor")) glassMat.SetColor("_EmissionColor", C.glassGlow);
                glassMat.EnableKeyword("_EMISSION");
            }
            if (r.sharedMaterial != null && r.sharedMaterial.name.Contains("NightGlass")) r.sharedMaterial = glassMat;
        }

        static readonly Dictionary<int, Texture2D> cookies = new Dictionary<int, Texture2D>();
        /// White pane (fw x fh of the square), a frame, a centre mullion and a transom, soft-edged.
        static Texture2D Cookie(float fw, float fh)
        {
            int key = Mathf.RoundToInt(fw * 100) * 1000 + Mathf.RoundToInt(fh * 100);
            if (cookies.TryGetValue(key, out var have)) return have;
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "NBLook_WinCookie" };
            var px = new float[N * N];
            float x0 = 0.5f - fw * 0.5f, x1 = 0.5f + fw * 0.5f, y0 = 0.5f - fh * 0.5f, y1 = 0.5f + fh * 0.5f;
            float bar = 0.045f * fw, frame = 0.05f * fw;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                    bool inPane = u > x0 + frame && u < x1 - frame && v > y0 + frame && v < y1 - frame;
                    float pu = (u - x0) / (x1 - x0), pv = (v - y0) / (y1 - y0);
                    bool mull = Mathf.Abs(pu - 0.5f) < bar * 0.5f / fw;
                    bool tran = Mathf.Abs(pv - 0.69f) < bar * 0.4f / fh;
                    px[y * N + x] = inPane && !mull && !tran ? 1f : 0f;
                }
            // soft edges: two box-blur passes (the sun is a disc, frame shadows are never razor sharp)
            var tmp = new float[N * N];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float s = 0; int c = 0; for (int k = -2; k <= 2; k++) { int xx = x + k; if (xx < 0 || xx >= N) continue; s += px[y * N + xx]; c++; } tmp[y * N + x] = s / c; }
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float s = 0; int c = 0; for (int k = -2; k <= 2; k++) { int yy = y + k; if (yy < 0 || yy >= N) continue; s += tmp[yy * N + x]; c++; } px[y * N + x] = s / c; }
            }
            var cols = new Color32[N * N];
            for (int i = 0; i < cols.Length; i++) { byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(px[i]) * 255f); cols[i] = new Color32(b, b, b, b); }
            t.SetPixels32(cols); t.Apply(false, true);
            cookies[key] = t;
            return t;
        }

        // ------------------------------------------------------------------ per frame
        void LateUpdate()
        {
            var pl = NBNightManager.Instance != null ? NBNightManager.Instance.player : NBPlayer.Instance;
            if (pl == null) return;
            Vector3 p = pl.transform.position + Vector3.up * 1.0f;
            Apply(Blend(p), false);
            CameraSetup(pl.cam);
            // bounce follows its source (flicker, power cuts, blackout)
            for (int i = 0; i < bounces.Count; i++)
            {
                var (s, b, k) = bounces[i];
                if (s == null || b == null) continue;
                bool on = s.enabled && s.isActiveAndEnabled && s.intensity > 0.001f;
                b.enabled = on; if (on) { b.intensity = s.intensity * k; b.color = s.color * C.bounceTint; }
            }
            // window shadows: only the 3 nearest open windows, faded by distance so nothing pops
            shadowT -= Time.deltaTime;
            if (shadowT <= 0f && moons.Count > 0)
            {
                shadowT = 0.25f;
                moons.Sort((a, b) => (a.transform.position - p).sqrMagnitude.CompareTo((b.transform.position - p).sqrMagnitude));
                for (int i = 0; i < moons.Count; i++)
                {
                    bool open = C.moonShadows && !moons[i].name.EndsWith("cookieOnly");
                    float d = Vector3.Distance(moons[i].transform.position, p);
                    bool sh = open && i < TierMoonShadows[tier];
                    moons[i].shadows = sh ? LightShadows.Soft : LightShadows.None;
                    if (sh) moons[i].shadowStrength = Mathf.Lerp(0.9f, 0.0f, Mathf.InverseLerp(10f, 16f, d));
                }
            }
        }

        Camera lastCam;
        void CameraSetup(Camera cam)
        {
            if (cam == null || cam == lastCam) return;
            lastCam = cam;
            var ad = cam.GetUniversalAdditionalCameraData();
            ad.renderPostProcessing = true;
            if (tier == 0) ad.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            else if (C.smaa) { ad.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; ad.antialiasingQuality = tier == 1 ? AntialiasingQuality.Medium : AntialiasingQuality.High; }
            ad.stopNaN = true;
            ad.dithering = true;   // no banding in the dark gradients and fog
            // the corridors are ~52 m long: a 50 m far plane cut their ends off (things 'vanish' as you walk)
            if (cam.farClipPlane < 120f) cam.farClipPlane = 120f;
        }

        // ------------------------------------------------------------------ test tour
        public static readonly (Vector3 at, Vector3 look, string n)[] Views =
        {
            (new Vector3(-0.6f, 0, 1.3f), new Vector3(-0.6f, 1.45f, 3f), "ws_photos"),
            (new Vector3(0.6f, 0, -1.6f), new Vector3(-2.2f, 1.1f, 1.8f), "ws_room"),
            (new Vector3(-1.5f, 0, 2.2f), new Vector3(1.5f, 1.2f, -3f), "ws_back"),
            (new Vector3(3.6f, 0, -1.95f), new Vector3(30f, 1.4f, -1.95f), "corridor"),
            (new Vector3(30f, 0, -1.95f), new Vector3(4f, 1.4f, -1.95f), "corridor_back"),
            (new Vector3(25.9f, 0, 3.5f), new Vector3(27.3f, 1.45f, 3.5f), "cctv"),
            (new Vector3(12f, 0, 12f), new Vector3(13f, 0.9f, 14f), "office"),
            (new Vector3(13f, 0, 11.2f), new Vector3(10.5f, 1.0f, 13.5f), "office_side"),
            (new Vector3(30f, 0, 9.3f), new Vector3(55f, 1.4f, 9.3f), "office_corr"),
            (new Vector3(12.6f, 0, 14.0f), new Vector3(13.2f, 0f, 10.8f), "office_moon"),   // the window light on the floor
            (new Vector3(12.0f, 0, 11.0f), new Vector3(12.0f, 1.2f, 14.6f), "office_win"),
            (new Vector3(48.5f, 0, 8.4f), new Vector3(52f, 0.3f, 10.2f), "oc_win"),
            (new Vector3(14f, 0, -7f), new Vector3(36f, 2.5f, -24f), "hall"),
            (new Vector3(38f, 0, -18f), new Vector3(20f, 1.5f, -10f), "hall_back"),
            (new Vector3(56f, 0, -7f), new Vector3(68f, 1.5f, 3f), "servers"),
            (new Vector3(11.5f, 0, -22f), new Vector3(5f, -3f, -22f), "stairs"),
            (new Vector3(2.5f, -4f, -36f), new Vector3(2.5f, -3f, -24f), "tunnel"),
            (new Vector3(4f, -4f, -26f), new Vector3(14f, -3.2f, -27f), "basement"),
            (new Vector3(16f, -4f, -33f), new Vector3(18f, -2.8f, -35.5f), "breaker"),
        };

        /// Every view, flashlight on and off, once per config; writes jpgs and an NBLOOKSTAT line per frame.
        public static IEnumerator Tour(string dir, NBPlayer P)
        {
            Directory.CreateDirectory(dir);
            var list = queue.Count > 0 ? new List<Cfg>(queue) : new List<Cfg> { C };
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            foreach (var cfg in list)
            {
                C = cfg;
                if (Instance != null) Instance.Reload();
                foreach (var v in Views)
                    for (int fl = 1; fl >= 1; fl--)   // flashlight on only (on/off measured identical in run 1)
                    {
                        if (NBFlashlight.Instance != null) { if (fl == 1) NBFlashlight.Instance.ForceOn(); else NBFlashlight.Instance.ForceOff(); }
                        Vector3 eye = v.at + Vector3.up * 1.62f, d = v.look - eye;
                        P.Teleport(v.at, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
                        for (int i = 0; i < 45; i++) yield return null;
                        var cam = P.cam; var prev = cam.targetTexture;
                        cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                        var old = RenderTexture.active; RenderTexture.active = rt;
                        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                        RenderTexture.active = old;
                        string n = $"{cfg.label}_{v.n}_{(fl == 1 ? "fl" : "nofl")}";
                        File.WriteAllBytes(Path.Combine(dir, n + ".jpg"), tex.EncodeToJPG(90));
                        Debug.Log($"NBLOOKSTAT {n} zone={(Instance != null ? Instance.ZoneName : "?")} {Stats(tex)} amb={RenderSettings.ambientLight.grayscale:0.000} fog={RenderSettings.fogDensity:0.000} lights={VisibleLights(cam)}");
                    }
            }
            // diagnostics at the office window: does ambient reach surfaces? does the moon spot light anything?
            {
                var v = Views[0]; foreach (var vv in Views) if (vv.n == "office_moon") v = vv;
                Vector3 eye = v.at + Vector3.up * 1.62f, d = v.look - eye;
                P.Teleport(v.at, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
                for (int i = 0; i < 30; i++) yield return null;
                var cam = P.cam;
                if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 30f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                {
                    var r = hit.collider.GetComponent<Renderer>() ?? hit.collider.GetComponentInParent<Renderer>();
                    if (r != null) Debug.Log($"NBLOOKDIAG hit {r.name} shader={(r.sharedMaterial != null ? r.sharedMaterial.shader.name : "-")} kw={(r.sharedMaterial != null ? string.Join(",", r.sharedMaterial.shaderKeywords) : "")} probes={r.lightProbeUsage} lmIndex={r.lightmapIndex} static={r.gameObject.isStatic}");
                }
                var sh0 = RenderSettings.ambientProbe;
                Debug.Log($"NBLOOKDIAG ambientMode={RenderSettings.ambientMode} ambientLight={RenderSettings.ambientLight} probeDC=({sh0[0, 0]:0.000},{sh0[1, 0]:0.000},{sh0[2, 0]:0.000}) lightmaps={LightmapSettings.lightmaps.Length} lightProbes={(LightmapSettings.lightProbes != null)}");
                foreach (var m in Instance != null ? Instance.moons : new List<Light>())
                    if (m != null && Vector3.Distance(m.transform.position, v.at) < 6f)
                        Debug.Log($"NBLOOKDIAG moon {m.name} enabled={m.isActiveAndEnabled} int={m.intensity} range={m.range} angle={m.spotAngle} pos={m.transform.position} fwd={m.transform.forward} shadows={m.shadows} cookie={(m.cookie != null)} renderMode={m.renderMode} cull={m.cullingMask}");
                System.Action<string> grab = name =>
                {
                    var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                    var old = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = old;
                    File.WriteAllBytes(Path.Combine(dir, name + ".jpg"), tex.EncodeToJPG(90));
                    Debug.Log($"NBLOOKSTAT {name} {Stats(tex)}");
                };
                grab("diag_0_normal");
                var keep = C.ambientMul; C.ambientMul = 15f; for (int i = 0; i < 10; i++) yield return null;
                grab("diag_1_ambient15x");
                var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.5f, 0.5f, 0.5f)); RenderSettings.ambientProbe = sh; DynamicGI.UpdateEnvironment(); RenderSettings.ambientProbe = sh;
                grab("diag_2_probe05_direct");
                C.ambientMul = keep;
                if (Instance != null) foreach (var m in Instance.moons) if (m != null) { m.intensity = 200f; m.cookie = null; m.shadows = LightShadows.None; }
                for (int i = 0; i < 10; i++) yield return null;
                grab("diag_3_moon200");
                if (Instance != null) foreach (var m in Instance.moons) if (m != null) m.intensity = C.moon;
            }
            if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOn();
            Debug.Log("NBLOOK tour done");
        }

        static string Stats(Texture2D t)
        {
            var px = t.GetPixels32(); var hist = new int[256]; double r = 0, b = 0, s = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                var c = px[i]; int L = Mathf.Clamp(Mathf.RoundToInt(0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b), 0, 255);
                hist[L]++; r += c.r; b += c.b; s += L;
            }
            int n = (px.Length + 3) / 4;
            return $"mean={s / n:0.0} p5={Pct(hist, n, 0.05f)} med={Pct(hist, n, 0.5f)} p95={Pct(hist, n, 0.95f)} RmB={(r - b) / n:+0.0;-0.0}";
        }

        static int Pct(int[] hist, int n, float q) { int acc = 0, lim = Mathf.CeilToInt(q * n); for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= lim) return i; } return 255; }

        static int VisibleLights(Camera cam)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(cam); int k = 0;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled && l.intensity > 0f && l.type != LightType.Directional && GeometryUtility.TestPlanesAABB(planes, new Bounds(l.transform.position, Vector3.one * l.range * 2f))) k++;
            return k;
        }

        /// Re-apply the current config (the tour switches configs without a rebuild).
        void Reload()
        {
            foreach (var m in moons) if (m != null) { if (!C.moonCookie) m.cookie = null; m.intensity = C.moon; m.color = C.moonColor; m.range = C.moonRange; HazeLight(m, C.moonHaze, 0.45f, 0.1f); }
            for (int i = 0; i < bounces.Count; i++)
            {
                var src = bounces[i].src; bool moon = src.name.StartsWith("NBLookMoon");
                bounces[i] = (src, bounces[i].b, moon ? C.moonBounce : Rule(src.name) is LightRule r && r.bounce >= 0f ? r.bounce : C.bounce);
                if (!moon && bounces[i].b != null) bounces[i].b.range = Mathf.Max(3f, src.range * C.bounceRange);
            }
            if (glassMat != null) { glassMat.SetColor("_BaseColor", C.glassBase); glassMat.SetColor("_EmissionColor", C.glassGlow); }
            if (haze != null) { P(haze, "maxSteps", C.hazeSteps); P(haze, "distance", C.hazeDistance); }
            Rig(false);
            Apply(Blend(NBPlayer.Instance != null ? NBPlayer.Instance.transform.position + Vector3.up : Vector3.zero), true);
            Debug.Log("NBLOOK cfg " + C.label);
        }
    }
}
