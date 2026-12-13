using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild
{
    /// Re-applies the street's ambient light and fog when the scene starts, however it was loaded.
    /// Why: walls that no lamp reaches (block end walls, back walls) live on ambient alone. The old night ambient was so dark
    /// (0.015 linear) that those walls rendered as black as the sky behind them, and only the lighter window frames and
    /// seams showed: it looked like wireframe. Keeping the ambient here also stops a previously loaded scene's ambient
    /// leaking in (Additive / LoadSceneAsync).
    [DefaultExecutionOrder(-1000)]
    public class NBStreetAmbient : MonoBehaviour
    {
        public Color sky = new Color(0.30f, 0.33f, 0.36f);
        public Color equator = new Color(0.23f, 0.24f, 0.245f);
        public Color ground = new Color(0.12f, 0.125f, 0.12f);
        public float intensity = 1f;
        public bool fog = true;
        public FogMode fogMode = FogMode.ExponentialSquared;
        public Color fogColor = new Color(0.075f, 0.08f, 0.088f);
        public float fogDensity = 0.024f;
        public Material skybox;

        void Awake() { Apply(); }
        void Start() { Apply(); }      // once more after everything else's Awake (a previous scene's scripts may have changed it)

        public void Apply()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = equator; RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientIntensity = intensity;
            // build the probe ourselves from the three colours (works with no lighting data at all)
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(equator * intensity);
            sh.AddDirectionalLight(Vector3.up, (sky - equator) * intensity * 0.9f, 1f);
            sh.AddDirectionalLight(Vector3.down, (ground - equator) * intensity * 0.9f, 1f);
            RenderSettings.ambientProbe = sh;
            RenderSettings.fog = fog; RenderSettings.fogMode = fogMode; RenderSettings.fogColor = fogColor; RenderSettings.fogDensity = fogDensity;
            if (skybox != null) RenderSettings.skybox = skybox;
            DynamicGI.UpdateEnvironment();
            RenderSettings.ambientProbe = sh;   // UpdateEnvironment may recompute it from a missing source: keep ours
        }
    }
}
