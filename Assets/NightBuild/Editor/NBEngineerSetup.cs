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
            var ni = AssetImporter.GetAtPath($"{Dir}/Textures/male_worksuit01_normal.png") as TextureImporter;
            if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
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
                else m = Mat("Skin", Tex("skin_sleeves") ?? Tex("young_lightskinned_male_diffuse3"), new Color(0.93f, 0.84f, 0.76f), 0.32f);
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
                r.updateWhenOffscreen = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var eng = root.AddComponent<NBEngineer>();
            eng.model = inst.transform;
            Debug.Log("NB: engineer attached");
            return eng;
        }
    }
}
