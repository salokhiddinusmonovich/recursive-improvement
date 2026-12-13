using UnityEditor;
using UnityEngine;

namespace NightBuild.EditorTools
{
    /// Puts the engineer (ThirdParty/Engineer/Engineer.fbx, MakeHuman CC0) into the scene with URP materials.
    public static class NBEngineerSetup
    {
        const string Dir = "Assets/NightBuild/ThirdParty/Engineer";
        const string Fbx = Dir + "/Engineer.fbx";
        public static bool Available => AssetDatabase.LoadAssetAtPath<GameObject>(Fbx) != null;

        // ---------- optional first-person arms (any rigged FBX/GLB dropped into ThirdParty/FPArms) ----------
        const string ArmsDir = "Assets/NightBuild/ThirdParty/FPArms";

        static Transform AttachArms(Transform parent)
        {
            if (!AssetDatabase.IsValidFolder(ArmsDir)) return null;
            string path = null;
            foreach (var g in AssetDatabase.FindAssets("t:GameObject", new[] { ArmsDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                string l = p.ToLowerInvariant();
                if (l.EndsWith(".fbx") || l.EndsWith(".glb") || l.EndsWith(".gltf") || l.EndsWith(".blend")) { path = p; break; }
            }
            if (path == null) return null;
            if (AssetImporter.GetAtPath(path) is ModelImporter imp)
            {
                bool dirty = false;
                if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; dirty = true; }
                if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.name = "FPArms";
            inst.transform.SetParent(parent, false);
            // drop any animation component: NBEngineer drives the bones
            foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
            foreach (var an in inst.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(an);
            foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.updateWhenOffscreen = true;
                // the film look: URP Lit, a little sheen on the gloves, never pure black
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].shader != null && !mats[i].shader.name.Contains("Universal"))
                    {
                        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        if (mats[i].HasProperty("_MainTex")) m.SetTexture("_BaseMap", mats[i].GetTexture("_MainTex"));
                        if (mats[i].HasProperty("_Color")) m.SetColor("_BaseColor", mats[i].GetColor("_Color"));
                        string mp = $"{ArmsDir}/NB_Arms_{i}_{r.name}.mat";
                        AssetDatabase.CreateAsset(m, mp); mats[i] = m;
                    }
                r.sharedMaterials = mats;
                var own = ArmsMaterial();
                if (own != null) { mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = own; r.sharedMaterials = mats; }
            }
            Debug.Log("NB: first-person arms attached from " + path);
            return inst.transform;
        }

        // the Sketchfab arms ship their texture paths pointing at the author's disk: build the material from the folder's own maps
        static Material ArmsMaterial()
        {
            Texture2D T(string n, bool normal)
            {
                foreach (var ext in new[] { ".jpg", ".png" })
                {
                    string p = $"{ArmsDir}/{n}{ext}";
                    if (AssetImporter.GetAtPath(p) is TextureImporter ti)
                    {
                        var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                        bool lin = n.Contains("AO") || n.Contains("Smooth");
                        if (ti.textureType != want || (lin && ti.sRGBTexture)) { ti.textureType = want; if (lin) ti.sRGBTexture = false; ti.SaveAndReimport(); }
                        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    }
                }
                return null;
            }
            var col = T("armColor", false);
            if (col == null) return null;
            string mp = $"{ArmsDir}/NB_FPArms.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, mp); }
            m.SetTexture("_BaseMap", col); m.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.92f));
            var nrm = T("armNormal", true);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            var ao = T("armAO", false);
            if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 0.8f); m.EnableKeyword("_OCCLUSIONMAP"); }
            var ms = T("armMetalSmooth", false);
            if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.55f);   // matte: leather sheen only, no glare
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/Textures/{n}.png");

        public static void SetupImport()
        {
            var imp = AssetImporter.GetAtPath(Fbx) as ModelImporter;
            if (imp == null) return;
            bool dirty = false;
            if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; dirty = true; }
            if (imp.materialImportMode != ModelImporterMaterialImportMode.None) { imp.materialImportMode = ModelImporterMaterialImportMode.None; dirty = true; }
            if (imp.importAnimation) { imp.importAnimation = false; dirty = true; }
            if (dirty) imp.SaveAndReimport();
            foreach (var nn in new[] { "male_worksuit01_normal", "engineer_gloves_normal" })
            {
                var ni = AssetImporter.GetAtPath($"{Dir}/Textures/{nn}.png") as TextureImporter;
                if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
            }
            foreach (var n in new[] { "eyebrow006", "eyelashes02", "short02_diffuse" })
            {
                var ti = AssetImporter.GetAtPath($"{Dir}/Textures/{n}.png") as TextureImporter;
                if (ti != null && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.SaveAndReimport(); }
            }
        }

        static Material Mat(string name, Texture2D tex, Color tint, float smooth, bool cutout = false, Texture2D normal = null)
        {
            string path = $"{Dir}/NB_Eng_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 1f); }
            if (cutout)
            {
                m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0f); m.renderQueue = 2450;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        public static NBEngineer Attach(Transform parent)
        {
            SetupImport();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);
            var root = new GameObject("Engineer");
            root.transform.SetParent(parent, false);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            inst.transform.SetParent(root.transform, false);
            inst.name = "EngineerModel";
            foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                Material m;
                if (n.Contains("worksuit")) m = Mat("Overalls", Tex("male_worksuit01_diffuse"), new Color(0.58f, 0.6f, 0.65f), 0.12f, false, Tex("male_worksuit01_normal"));
                else if (n.Contains("shoes")) m = Mat("Boots", Tex("shoes06_diffuse"), new Color(0.35f, 0.3f, 0.27f), 0.25f);
                else if (n.Contains("short02") || n.Contains("hair")) m = Mat("Hair", Tex("short02_diffuse"), new Color(0.22f, 0.17f, 0.13f), 0.25f, true);
                else if (n.Contains("eyebrow")) m = Mat("Brows", Tex("eyebrow006"), new Color(0.2f, 0.15f, 0.12f), 0.1f, true);
                else if (n.Contains("eyelash")) m = Mat("Lashes", Tex("eyelashes02"), new Color(0.1f, 0.08f, 0.07f), 0.1f, true);
                else if (n.Contains("high-poly") || n.Contains("eye")) m = Mat("Eyes", Tex("brown_eye"), Color.white, 0.85f);
                else if (Tex("engineer_gloves") != null)
                {
                    // dark worn sleeves + leather fingerless gloves; smoothness in albedo alpha
                    m = Mat("Skin", Tex("engineer_gloves"), new Color(0.97f, 0.9f, 0.84f), 1f, false, Tex("engineer_gloves_normal"));
                    m.SetFloat("_SmoothnessTextureChannel", 1f); m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
                    m.SetFloat("_BumpScale", 0.5f);
                }
                else m = Mat("Skin", Tex("skin_sleeves") ?? Tex("young_lightskinned_male_diffuse3"), new Color(0.93f, 0.84f, 0.76f), 0.32f);
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
                r.updateWhenOffscreen = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var eng = root.AddComponent<NBEngineer>();
            eng.model = inst.transform;
            eng.armsModel = AttachArms(root.transform);
            Debug.Log("NB: engineer attached");
            return eng;
        }
    }
}
