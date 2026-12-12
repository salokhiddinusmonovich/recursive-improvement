using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace NightBuild.EditorTools
{
    /// Places the procedurally generated (Blender) props from Assets/NightBuild/ThirdParty/Gen*/ and gives them
    /// URP Lit materials built from their Textures/ folder: <name>_BaseColor/_Albedo, _Normal, _MetallicSmoothness.
    public static class NBGen
    {
        public const string Root = "Assets/NightBuild/ThirdParty";
        const string MatDir = "Assets/NightBuild/Materials/Gen";

        public static bool Has(string folder, string file) => File.Exists($"{Root}/{folder}/{file}.fbx");

        /// Instantiates at real size (scale 1) unless targetHeight/targetWidth are given; bounds bottom-centre at localPos.
        public static GameObject Place(string folder, string file, Transform parent, Vector3 localPos, float yaw, float targetHeight = 0f, float targetWidth = 0f, string name = null, bool keepPivot = false, string[] keepOnly = null)
        {
            string path = $"{Root}/{folder}/{file}.fbx";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) return null;
            bool dirty = false;
            if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportStandard) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; dirty = true; }
            if (imp.materialLocation != ModelImporterMaterialLocation.InPrefab) { imp.materialLocation = ModelImporterMaterialLocation.InPrefab; dirty = true; }
            if (!imp.bakeAxisConversion) { imp.bakeAxisConversion = true; dirty = true; }
            if (dirty) imp.SaveAndReimport();
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) return null;
            var root = new GameObject(name ?? file);
            root.transform.SetParent(parent, false);
            var inst = (GameObject)Object.Instantiate(src);
            inst.name = file + "_model";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity; inst.transform.localScale = Vector3.one;
            if (keepOnly != null)
                for (int i = inst.transform.childCount - 1; i >= 0; i--)
                {
                    var c = inst.transform.GetChild(i);
                    if (System.Array.IndexOf(keepOnly, c.name) < 0) Object.DestroyImmediate(c.gameObject);
                }
            var b = NBPolyHaven.LocalBounds(root.transform, inst);
            float s = 1f;
            if (targetHeight > 0f && b.size.y > 1e-4f) s = targetHeight / b.size.y;
            else if (targetWidth > 0f) s = targetWidth / Mathf.Max(b.size.x, b.size.z, 1e-4f);
            inst.transform.localScale = Vector3.one * s;
            if (!keepPivot) inst.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z) * s;
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            FixMaterials(folder, inst);
            return root;
        }

        static readonly Dictionary<string, string[]> readme = new Dictionary<string, string[]>();
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        static void FixMaterials(string folder, GameObject inst)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/NightBuild/Materials", "Gen");
            string tdir = $"{Root}/{folder}/Textures";
            readme.Clear();
            string rp = $"{Root}/{folder}/README.md";
            if (File.Exists(rp))
                foreach (var line in File.ReadAllLines(rp))
                {
                    var t = line.Trim();
                    if (!t.StartsWith("| M_")) continue;
                    var c = t.Trim('|').Split('|').Select(x => x.Trim().Trim('`', '*')).ToArray();
                    if (c.Length >= 3 && c[1].StartsWith("T_")) readme[c[0]] = c.Skip(1).ToArray();
                }
            var texFiles = (Directory.Exists(tdir) ? Directory.GetFiles(tdir, "*.png") : new string[0])
                .Concat(Directory.GetFiles($"{Root}/{folder}", "*.png")).Select(f => f.Replace('\\', '/')).ToArray();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null) continue;
                    string key = folder + "_" + ms[i].name;
                    if (!cache.TryGetValue(key, out var m) || m == null)
                    {
                        m = Build(ms[i], key, texFiles);
                        cache[key] = m;
                    }
                    ms[i] = m;
                }
                r.sharedMaterials = ms;
                // flat wall sheets (sticky notes) must not cast: self-shadowing a few mm off the wall shows as stripes
                r.shadowCastingMode = folder == "GenNotes" ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        static Texture2D FindTex(string[] files, string stem, string[] kinds, bool normal)
        {
            string s = stem.ToLowerInvariant();
            foreach (var f in files)
            {
                string n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (!n.Contains(s)) continue;
                if (!kinds.Any(k => n.EndsWith(k) || n.Contains("_" + k))) continue;
                var ti = AssetImporter.GetAtPath(f) as TextureImporter;
                if (ti != null)
                {
                    bool d = false;
                    if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; d = true; }
                    if (!normal && kinds[0] == "metallicsmoothness" && ti.sRGBTexture) { ti.sRGBTexture = false; d = true; }
                    if (ti.maxTextureSize < 4096) { ti.maxTextureSize = 4096; d = true; }
                    if (d) ti.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(f);
            }
            return null;
        }

        static Material Build(Material src, string key, string[] files)
        {
            string path = $"{MatDir}/{key}.mat";
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key };
            Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : (src.HasProperty("_Color") ? src.color : Color.white);
            c.a = 1f;
            string stem = src.name.StartsWith("M_") ? src.name.Substring(2) : src.name;
            // the asset's README may map materials to textures: | M_Name | T_BaseColor | T_Normal | T_MS | notes |
            Texture2D albedo = null, nrm = null, msm = null, emis = null;
            if (readme.TryGetValue(src.name, out var cols))
            {
                if (cols.Length > 0) albedo = FindTex(files, cols[0], new[] { "basecolor", "albedo", "color" }, false);
                if (cols.Length > 1) nrm = FindTex(files, cols[1], new[] { "normal" }, true);
                if (cols.Length > 2) msm = FindTex(files, cols[2], new[] { "metallicsmoothness", "ms" }, false);
                emis = FindTex(files, stem, new[] { "emission" }, false);
            }
            if (albedo == null) albedo = FindTex(files, stem, new[] { "basecolor", "albedo", "diffuse", "color" }, false);
            if (nrm == null) nrm = FindTex(files, stem, new[] { "normal" }, true);
            if (msm == null) msm = FindTex(files, stem, new[] { "metallicsmoothness", "metalsmooth", "ms" }, false);
            if (emis != null) { m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", emis); m.SetColor("_EmissionColor", Color.white * 4f); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            if (albedo == null && src.HasProperty("_MainTex")) albedo = src.GetTexture("_MainTex") as Texture2D;
            if (albedo != null) { m.SetTexture("_BaseMap", albedo); m.SetColor("_BaseColor", Color.white); }
            else m.SetColor("_BaseColor", c);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            if (msm != null) { m.SetTexture("_MetallicGlossMap", msm); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f); m.SetFloat("_Metallic", 1f); }
            else { m.SetFloat("_Smoothness", src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.4f); m.SetFloat("_Metallic", src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f); }
            string ln = src.name.ToLowerInvariant();
            if (ln.Contains("hardboard") || ln.Contains("notes")) { m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON"); m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = 2450; }
            if (ln.Contains("glass"))
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.15f)); m.SetFloat("_Smoothness", 0.95f);
                m.SetOverrideTag("RenderType", "Transparent"); m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
            }
            if (ln.Contains("glow") || ln.Contains("emiss") || ln.Contains("led"))
            {
                m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", (c.maxColorComponent > 0.05f ? c : new Color(1f, 0.15f, 0.1f)) * 2.5f);
            }
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
