using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace NightBuild
{
    /// The street's share of the game's quality presets. The game's NBPerf (by reflection: it lives on another branch and
    /// may be missing) owns the tier, URP settings, render scale, LOD bias and the camera's far clip; its shadow manager
    /// skips the street. Here, every 0.5 s and on tier change:
    ///  - shadows: only the nearest NBPerf.ShadowBudget lights keep theirs;
    ///  - realtime lights: street lamps and porch bulbs beyond the tier's distance, or past its count, go dark as lights
    ///    and stay lit as glowing lens + halo;
    ///  - fog: full density before the far clip on the low tiers, so the clip edge never shows;
    ///  - particles and fog cards scaled down by tier.
    public class NBStreetPerf : MonoBehaviour
    {
        static PropertyInfo tierProp, budgetProp; static FieldInfo tierField; static bool looked;
        static readonly int[] MaxLights = { 2, 4, 6, 8, 8 };          // NBPerf's maxAdditionalLights
        static readonly int[] Shadows = { 0, 0, 1, 3, 6 };            // fallback for NBPerf.ShadowBudget
        static readonly float[] LightDist = { 24f, 36f, 55f, 75f, 95f };
        static readonly float[] ParticleK = { 0.3f, 0.5f, 0.75f, 1f, 1f };
        static readonly float[] FarClip = { 45f, 70f, 0f, 0f, 0f };    // NBPerf.ApplyCameras on tiers 0/1
        static readonly float[] CardDist = { 22f, 35f, 0f, 0f, 0f };   // fog cards beyond this are hidden (0 = all)

        /// the game's tier 0..4; 3 when NBPerf is not in this build
        /// the bench's override when the game's NBPerf is not in this build (-1: none)
        public static int ForceTier = -1;

        public static int Tier
        {
            get
            {
                if (ForceTier >= 0) return ForceTier;
                if (!looked)
                {
                    looked = true;
                    foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var t = a.GetType("NightBuild.NBPerf"); if (t == null) continue;
                        tierProp = t.GetProperty("Tier", BindingFlags.Public | BindingFlags.Static);
                        if (tierProp == null) tierField = t.GetField("Tier", BindingFlags.Public | BindingFlags.Static);
                        budgetProp = t.GetProperty("ShadowBudget", BindingFlags.Public | BindingFlags.Static);
                        break;
                    }
                }
                object v = tierProp != null ? tierProp.GetValue(null) : tierField != null ? tierField.GetValue(null) : null;
                return v is int i ? Mathf.Clamp(i, 0, 4) : 3;
            }
        }
        /// shadowed lights allowed: the game's NBPerf.ShadowBudget, else the same table; never any on tier 0
        public static int ShadowBudget
        {
            get
            {
                int t = Tier;
                if (t == 0) return 0;
                if (ForceTier < 0 && budgetProp != null && budgetProp.GetValue(null) is int b) return Mathf.Max(0, b);
                return Shadows[t];
            }
        }

        public static bool HasNBPerf { get { int _ = Tier; return tierProp != null || tierField != null; } }

        struct LightInfo { public Light l; public LightShadows shadows; public NBStreetLamp lamp; public bool porch; }
        readonly List<LightInfo> lights = new List<LightInfo>();
        readonly List<(ParticleSystem ps, int max, float rate)> parts = new List<(ParticleSystem, int, float)>();
        readonly List<Renderer> cards = new List<Renderer>();
        readonly List<(float d, int i)> order = new List<(float, int)>();
        int tier = -1; float next; float fogSet = -1f, fogBase;
        public static int ActiveLights { get; private set; }

        void Start()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) continue;
                if (l.GetComponentInParent<NBPlayer>() != null) continue;      // the player's own lights are never touched
                var lamp = l.GetComponentInParent<NBStreetLamp>();
                if (lamp != null && lamp.lightSrc != l) lamp = null;
                lights.Add(new LightInfo { l = l, shadows = l.shadows, lamp = lamp, porch = l.name.StartsWith("PorchBulb") && l.enabled });
            }
            foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                parts.Add((ps, ps.main.maxParticles, ps.emission.rateOverTimeMultiplier));
            var lampOwned = new HashSet<Renderer>();       // lamp halos are switched by their lamp: leave them to it
            foreach (var lp in FindObjectsByType<NBStreetLamp>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (lp.beam != null) lampOwned.Add(lp.beam);
                if (lp.beams != null) foreach (var b in lp.beams) if (b != null) lampOwned.Add(b);
            }
            foreach (var fc in FindObjectsByType<NBFogCards>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var r in fc.GetComponentsInChildren<Renderer>(true)) if (!lampOwned.Contains(r) && r.enabled) cards.Add(r);
            Debug.Log($"NB street perf: {lights.Count} lights, {parts.Count} particle systems, {cards.Count} fog cards, NBPerf {(HasNBPerf ? "found" : "missing")}");
        }

        void Update()
        {
            int t = Tier;
            if (t != tier)
            {
                tier = t; next = 0f;
                float k = ParticleK[t];
                foreach (var (ps, max, rate) in parts)
                {
                    if (ps == null) continue;
                    var m = ps.main; m.maxParticles = Mathf.Max(1, Mathf.RoundToInt(max * k));
                    var e = ps.emission; e.rateOverTimeMultiplier = rate * k;
                }
                Debug.Log($"NB street perf: tier {t}, shadows {ShadowBudget}, lights {MaxLights[t] + (t == 0 ? 0 : 2)} within {LightDist[t]} m, particles x{k}");
            }
            next -= Time.unscaledDeltaTime;
            if (next > 0f) return;
            next = 0.5f;
            var cam = Camera.main; if (cam == null) return;
            Vector3 c = cam.transform.position;
            Budget(c, t);
            Fog(cam, t);
            Cards(c, t);
        }

        void Budget(Vector3 c, int t)
        {
            order.Clear();
            for (int i = 0; i < lights.Count; i++)
                if (lights[i].l != null) order.Add(((lights[i].l.transform.position - c).sqrMagnitude, i));
            order.Sort((a, b) => a.d.CompareTo(b.d));
            int shadowLeft = ShadowBudget, lightLeft = MaxLights[t] + (t == 0 ? 0 : 2);     // the per-object cap is URP's; this is the scene's
            float maxD = LightDist[t] * LightDist[t];
            int active = 0;
            foreach (var (d, i) in order)
            {
                var li = lights[i];
                bool managed = li.lamp != null || li.porch;
                bool on = true;
                if (managed) { on = d < maxD && lightLeft > 0; if (on) lightLeft--; }
                if (li.lamp != null) { if (li.lamp.perfOff == on) { li.lamp.perfOff = !on; li.lamp.Apply(li.lamp.Level); } }
                else if (li.porch) li.l.enabled = on;
                if (li.shadows != LightShadows.None)
                {
                    bool sh = on && li.l.isActiveAndEnabled && li.l.enabled && shadowLeft > 0;
                    if (sh) shadowLeft--;
                    li.l.shadows = sh ? li.shadows : LightShadows.None;
                }
                if (li.l.isActiveAndEnabled && li.l.enabled && d < li.l.range * li.l.range * 4f + maxD) active++;
            }
            ActiveLights = active;
        }

        void Fog(Camera cam, int t)
        {
            if (!RenderSettings.fog) return;
            if (!Mathf.Approximately(RenderSettings.fogDensity, fogSet)) fogBase = RenderSettings.fogDensity;  // someone else set it
            float clip = FarClip[t] > 0f ? Mathf.Min(FarClip[t], cam.farClipPlane) : cam.farClipPlane;
            float want = fogBase;
            if (clip < 100f)
            {
                // exp2 fog leaves exp(-(d*D)^2) of the scene: 2% at D for d = 1.98 / D, reached a bit before the clip
                if (RenderSettings.fogMode == FogMode.ExponentialSquared) want = Mathf.Max(fogBase, 1.98f / (clip * 0.92f));
                else if (RenderSettings.fogMode == FogMode.Exponential) want = Mathf.Max(fogBase, 3.9f / (clip * 0.92f));
                else RenderSettings.fogEndDistance = Mathf.Min(RenderSettings.fogEndDistance, clip * 0.92f);
            }
            RenderSettings.fogDensity = want; fogSet = want;
        }

        void Cards(Vector3 c, int t)
        {
            float d = CardDist[t];
            foreach (var r in cards)
            {
                if (r == null) continue;
                bool on = d <= 0f || (r.bounds.center - c).sqrMagnitude < d * d;
                if (r.enabled != on) r.enabled = on;
            }
        }
    }
}
