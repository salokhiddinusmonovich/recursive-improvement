using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild
{
    /// Creates simple materials for whichever render pipeline is active (URP, HDRP or Built-in).
    public static class NBMat
    {
        public static Shader LitShader()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            string n = rp != null ? rp.GetType().Name : "";
            Shader s = null;
            if (n.Contains("Universal")) s = Shader.Find("Universal Render Pipeline/Lit");
            else if (n.Contains("HDRenderPipeline")) s = Shader.Find("HDRP/Lit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            return s;
        }

        public static Shader UnlitShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Unlit/Color");
            return s;
        }

        public static Material Lit(Color color, float metallic = 0f, float smoothness = 0.4f)
        {
            var m = new Material(LitShader());
            m.name = "NB_Lit";
            SetColor(m, color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            return m;
        }

        public static Material Emissive(Color baseColor, Color emission, float intensity)
        {
            var m = Lit(baseColor, 0f, 0.6f);
            SetEmission(m, emission * intensity);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public static void SetEmission(Material m, Color linearHdr)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", linearHdr);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", linearHdr);
        }

        /// Transparent additive-looking material used for the fake lamp light beam.
        public static Material Beam(Color c)
        {
            var s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Particles/Standard Unlit");
            if (s == null) s = UnlitShader();
            var m = new Material(s) { name = "NB_Beam" };
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);      // transparent
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);          // additive
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.One);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_BLENDMODE_ADD");
            m.renderQueue = (int)RenderQueue.Transparent;
            SetColor(m, c);
            return m;
        }
    }
}
