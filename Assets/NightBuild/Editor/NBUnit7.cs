using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// Puts the sculpted UNIT-7 (ThirdParty/UNIT7/UNIT7.fbx) on the robot, driven by the primitive rig.
    public static class NBUnit7
    {
        public const string Dir = "Assets/NightBuild/ThirdParty/UNIT7";
        const string FbxPath = Dir + "/UNIT7.fbx";

        public static bool Available => AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath) != null;

        public static void SetupImport()
        {
            var imp = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (imp == null) return;
            bool dirty = false;
            if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; dirty = true; }
            if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportStandard) { imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; dirty = true; }
            if (imp.materialLocation != ModelImporterMaterialLocation.External) { imp.materialLocation = ModelImporterMaterialLocation.External; dirty = true; }
            if (!imp.importAnimation) { imp.importAnimation = true; dirty = true; }
            if (!imp.isReadable) { imp.isReadable = true; dirty = true; }   // NBLooseArm splits the arm triangles out at runtime
            // v4 is 211k triangles: let Unity build mesh LODs (about 211k / 70k / 20k) for the GTX 1060
            if (!imp.generateMeshLods) { imp.generateMeshLods = true; imp.maximumMeshLod = 3; dirty = true; }
            if (dirty) imp.SaveAndReimport();
            foreach (var p in new[] { "Atlas_Albedo", "Atlas_Emission", "Atlas_MetallicSmoothness", "Atlas_Normal" })
            {
                var ti = AssetImporter.GetAtPath($"{Dir}/Textures/UNIT7_{p}.png") as TextureImporter;
                if (ti != null && (ti.maxTextureSize != 2048 || !ti.mipmapEnabled || !ti.streamingMipmaps))
                { ti.maxTextureSize = 2048; ti.mipmapEnabled = true; ti.streamingMipmaps = true; ti.SaveAndReimport(); }
            }
            foreach (var p in new[] { "Metal_Normal", "Atlas_Normal" })
            {
                var ti = AssetImporter.GetAtPath($"{Dir}/Textures/UNIT7_{p}.png") as TextureImporter;
                if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            }
            foreach (var p in new[] { "Metal_MetallicSmoothness", "PCB_MetallicSmoothness", "Atlas_MetallicSmoothness" })
            {
                var ti = AssetImporter.GetAtPath($"{Dir}/Textures/UNIT7_{p}.png") as TextureImporter;
                if (ti != null && ti.sRGBTexture) { ti.sRGBTexture = false; ti.SaveAndReimport(); }
            }
        }

        static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/Textures/UNIT7_{n}.png");

        /// Makes every imported material URP Lit with the right maps (tints kept from the FBX).
        public static void FixMaterials(GameObject inst)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var done = new HashSet<Material>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || done.Contains(m)) continue;
                    done.Add(m);
                    Color tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : (m.HasProperty("_Color") ? m.color : Color.white);
                    if (m.shader != lit) m.shader = lit;
                    string n = m.name.ToLowerInvariant();
                    m.SetColor("_BaseColor", new Color(tint.r, tint.g, tint.b, 1f));
                    if (n.Contains("atlas"))
                    {
                        // v3: one baked 4K atlas for the whole robot
                        m.SetTexture("_BaseMap", Tex("Atlas_Albedo")); m.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f));   // the porcelain mask clipped under the lamp
                        var ams = Tex("Atlas_MetallicSmoothness");
                        if (ams != null) { m.SetTexture("_MetallicGlossMap", ams); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f); m.SetFloat("_Metallic", 1f); }
                        var an = Tex("Atlas_Normal"); if (an != null) { m.SetTexture("_BumpMap", an); m.EnableKeyword("_NORMALMAP"); }
                        var ae = Tex("Atlas_Emission");
                        if (ae != null) { m.SetTexture("_EmissionMap", ae); m.SetColor("_EmissionColor", Color.white * 1f); m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
                    }
                    else if (n.Contains("cornea"))
                    {
                        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                        m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.15f));
                        m.SetFloat("_Smoothness", 0.97f); m.SetFloat("_Metallic", 0f);
                        m.SetOverrideTag("RenderType", "Transparent");
                        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                        m.SetFloat("_ZWrite", 0f);
                        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        m.renderQueue = (int)RenderQueue.Transparent;
                    }
                    else if (n.Contains("led"))
                    {
                        Color e = n.Contains("green") ? new Color(0.15f, 1f, 0.25f) : n.Contains("blue") ? new Color(0.25f, 0.45f, 1f) : new Color(1f, 0.08f, 0.05f);
                        m.SetColor("_BaseColor", e * 0.3f);
                        NBMat.SetEmission(m, e * 3f);
                    }
                    else if (n.StartsWith("m_wire"))
                    {
                        m.SetFloat("_Smoothness", 0.72f); m.SetFloat("_Metallic", 0f);   // glossy PVC insulation
                    }
                    else if (n == "m_skin")
                    {
                        m.SetFloat("_Smoothness", 0.8f); m.SetFloat("_Metallic", 0f);   // glazed ceramic shell
                    }
                    else if (n.Contains("eye") || n.Contains("iris") || n.Contains("pupil"))
                    {
                        var t = Tex("Eye_Albedo"); if (t != null && m.GetTexture("_BaseMap") == null) m.SetTexture("_BaseMap", t);
                        m.SetFloat("_Smoothness", 0.9f);
                    }
                    else if (n.Contains("pcb") || n.Contains("board") || n.Contains("circuit"))
                    {
                        if (m.GetTexture("_BaseMap") == null) m.SetTexture("_BaseMap", Tex("PCB_Albedo"));
                        var ms = Tex("PCB_MetallicSmoothness");
                        if (ms != null) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 1f); }
                    }
                    else if (n.Contains("metal") || n.Contains("steel") || n.Contains("frame") || n.Contains("chrome") || n.Contains("iron") || n.Contains("rust") || n.Contains("bolt"))
                    {
                        if (m.GetTexture("_BaseMap") == null) m.SetTexture("_BaseMap", Tex("Metal_Albedo"));
                        // readable under one lamp in a dark room: scratched anodized grey, only partly metallic
                        // (fully metallic frames reflect the black room and vanish)
                        bool dark = n.Contains("dark");
                        m.SetColor("_BaseColor", dark ? new Color(0.62f, 0.63f, 0.66f) : new Color(0.95f, 0.95f, 0.97f));
                        m.SetTexture("_MetallicGlossMap", null); m.DisableKeyword("_METALLICSPECGLOSSMAP");
                        m.SetFloat("_Metallic", dark ? 0.35f : 0.6f); m.SetFloat("_Smoothness", dark ? 0.42f : 0.55f);
                        var nm = Tex("Metal_Normal");
                        if (nm != null) { m.SetTexture("_BumpMap", nm); m.EnableKeyword("_NORMALMAP"); }
                    }
                    EditorUtility.SetDirty(m);
                }
            }
            AssetDatabase.SaveAssets();
        }

        /// A second copy of the model that shows only the left arm, lying on the bench (see NBLooseArm).
        public static GameObject MakeLooseArm(Vector3 layPoint, Vector3 layDir)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (src == null) return null;
            var inst = (GameObject)Object.Instantiate(src);
            inst.name = "UNIT7_SpareArm";
            foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
            var inv = AssetDatabase.LoadAssetAtPath<Material>("Assets/NightBuild/Materials/NB_Invisible.mat");
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) if (ms[i] != null && ms[i].name.StartsWith("M_Cable") && inv != null) ms[i] = inv;
                r.sharedMaterials = ms;
            }
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            var la = inst.AddComponent<NBLooseArm>();
            la.layPoint = layPoint; la.layDir = layDir;
            return inst;
        }

        /// Instantiates the model under the robot and binds it to the control joints. Returns false if missing.
        public static bool Attach(NBRobotBody body)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (src == null) return false;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            inst.name = "UNIT7_Model";
            inst.transform.SetParent(body.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            var anim = inst.GetComponent<Animator>();
            if (anim != null) Object.DestroyImmediate(anim);
            FixMaterials(inst);

            var boneByName = new Dictionary<string, Transform>();
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) boneByName[t.name] = t;

            // control rig to rest: remember the pose, zero the mapped joints
            var savedRot = new Dictionary<Transform, Quaternion>();
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t != body.transform && !t.IsChildOf(inst.transform)) savedRot[t] = t.localRotation;
            Vector3 savedHips = body.hips.localPosition;
            foreach (var t in savedRot.Keys) t.localRotation = Quaternion.identity;
            body.hips.localPosition = new Vector3(0, 0.95f, 0);

            var ctrl = new List<Transform>(); var bn = new List<Transform>();
            void Map(Transform c, string boneName)
            {
                if (c == null) return;
                if (boneByName.TryGetValue(boneName, out var b)) { ctrl.Add(c); bn.Add(b); }
                else Debug.LogWarning("NB: UNIT7 bone missing: " + boneName);
            }
            Map(body.hips, "Hips"); Map(body.torso, "Torso"); Map(body.neck, "Neck"); Map(body.head, "Head");
            Map(body.shoulderL, "ShoulderL"); Map(body.shoulderR, "ShoulderR");
            Map(body.elbowL, "ElbowL"); Map(body.elbowR, "ElbowR");
            Map(body.elbowL.Find("Wrist"), "WristL"); Map(body.elbowR.Find("Wrist"), "WristR");
            Map(body.hipL, "HipL"); Map(body.hipR, "HipR"); Map(body.kneeL, "KneeL"); Map(body.kneeR, "KneeR");
            foreach (var side in new[] { "L", "R" })
            {
                var wrist = (side == "L" ? body.elbowL : body.elbowR).Find("Wrist");
                for (int f = 0; f < 4 && wrist != null; f++)
                {
                    var fj = wrist.Find("Finger" + f);
                    Map(fj, "Finger" + f + side);
                    if (fj != null) Map(fj.Find("Knuckle"), "Knuckle" + f + side);
                }
            }
            var skin = body.gameObject.AddComponent<NBRobotSkin>();
            boneByName.TryGetValue("Root", out skin.rootBone);
            boneByName.TryGetValue("Jaw", out skin.jawBone);
            boneByName.TryGetValue("Hips", out var hipsBone);
            skin.Bind(ctrl, bn, body.hips, hipsBone);
            skin.model = inst;
            skin.avatar = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<Avatar>().FirstOrDefault();
            skin.clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
            Debug.Log("NB: UNIT7 clips: " + string.Join(", ", skin.clips.Select(c => c.name)));
            Debug.Log($"NB: UNIT7 attached, {ctrl.Count} bones mapped");

            // restore the pose and hide the primitive look
            foreach (var kv in savedRot) kv.Key.localRotation = kv.Value;
            body.hips.localPosition = savedHips;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
                if (!r.transform.IsChildOf(inst.transform)) r.enabled = false;
            // the loose cables are weighted to single bones and swing out of the body in poses: hide them
            const string invPath = "Assets/NightBuild/Materials/NB_Invisible.mat";
            var inv = AssetDatabase.LoadAssetAtPath<Material>(invPath);
            if (inv == null)
            {
                inv = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "NB_Invisible" };
                inv.SetFloat("_AlphaClip", 1f); inv.SetFloat("_Cutoff", 1f); inv.EnableKeyword("_ALPHATEST_ON");
                inv.SetColor("_BaseColor", new Color(0, 0, 0, 0));
                AssetDatabase.CreateAsset(inv, invPath);
            }
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool any = false, all = true;
                for (int i = 0; i < ms.Length; i++)
                {
                    bool cable = ms[i] != null && ms[i].name.StartsWith("M_Cable");
                    if (cable) { ms[i] = inv; any = true; } else all = false;
                }
                Debug.Log($"NB: UNIT7 renderer {r.name}: {ms.Length} mats, cables hidden={any}");
                if (any && all) r.enabled = false; else if (any) r.sharedMaterials = ms;
            }
            foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                r.updateWhenOffscreen = true;
                r.gameObject.layer = 2;
            }
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            if (inst.GetComponent<NBBlinkLEDs>() == null) inst.AddComponent<NBBlinkLEDs>();
            skin.Sync();
            return true;
        }
    }
}
