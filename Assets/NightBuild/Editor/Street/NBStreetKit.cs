using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// Mesh building, materials and texture lookup for the street.
    /// UVs are in metres (times a per-material scale), so photo textures keep their real size everywhere.
    public class NBMeshB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<Color> col = new List<Color>();
        public readonly Dictionary<int, List<int>> tris = new Dictionary<int, List<int>>();
        public Matrix4x4 M = Matrix4x4.identity;
        public Color vcol = Color.white;

        List<int> T(int sub) { if (!tris.TryGetValue(sub, out var l)) tris[sub] = l = new List<int>(); return l; }

        int V(Vector3 p, Vector3 nn, Vector2 u)
        {
            v.Add(M.MultiplyPoint3x4(p)); n.Add(M.MultiplyVector(nn).normalized); uv.Add(u); col.Add(vcol);
            return v.Count - 1;
        }

        /// Quad a-b-c-d (counter-clockwise seen from the front). UV from the quad's own size in metres.
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale = 1f, Vector2 uvOff = default)
        {
            Vector3 nn = Vector3.Cross(b - a, d - a).normalized;
            float w = (b - a).magnitude, h = (d - a).magnitude;
            Quad(sub, a, b, c, d, uvOff, uvOff + new Vector2(w, 0) * uvScale, uvOff + new Vector2(w, h) * uvScale, uvOff + new Vector2(0, h) * uvScale, nn);
        }

        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 nn)
        {
            int i0 = V(a, nn, ua), i1 = V(b, nn, ub), i2 = V(c, nn, uc), i3 = V(d, nn, ud);
            var t = T(sub);
            // Unity: triangle (a,b,c) faces the side cross(b-a, c-a) points to, which is nn here
            t.Add(i0); t.Add(i1); t.Add(i2); t.Add(i0); t.Add(i2); t.Add(i3);
        }

        /// Quad with world-planar UVs (projected on the plane's dominant axes) so neighbours line up.
        public void QuadW(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale = 1f)
        {
            Vector3 nn = Vector3.Cross(b - a, d - a).normalized;
            Vector3 wn = M.MultiplyVector(nn);
            Vector2 P(Vector3 p)
            {
                Vector3 w = M.MultiplyPoint3x4(p);
                float ax = Mathf.Abs(wn.x), ay = Mathf.Abs(wn.y), az = Mathf.Abs(wn.z);
                if (ay >= ax && ay >= az) return new Vector2(w.x, w.z) * uvScale;
                if (ax >= az) return new Vector2(w.z * Mathf.Sign(wn.x), w.y) * uvScale;
                return new Vector2(-w.x * Mathf.Sign(wn.z), w.y) * uvScale;
            }
            Quad(sub, a, b, c, d, P(a), P(b), P(c), P(d), nn);
        }

        /// Axis-aligned box (in builder space), all 6 faces unless skipped. World-planar UVs.
        public void Box(int sub, Vector3 min, Vector3 max, float uvScale = 1f, bool bottom = false, bool world = true)
        {
            Vector3 a = min, b = max;
            var p = new[]
            {
                new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(a.x, b.y, a.z),
                new Vector3(a.x, a.y, b.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z)
            };
            System.Action<int, int, int, int> F = (i, j, k, l) => { if (world) QuadW(sub, p[i], p[j], p[k], p[l], uvScale); else Quad(sub, p[i], p[j], p[k], p[l], uvScale); };
            F(1, 0, 3, 2);      // -z face (front, looking +z)... normal -z
            F(4, 5, 6, 7);      // +z
            F(0, 4, 7, 3);      // -x
            F(5, 1, 2, 6);      // +x
            F(3, 7, 6, 2);      // top
            if (bottom) F(0, 1, 5, 4);
        }

        /// Box from centre/size with a rotation (yaw/pitch/roll in degrees) about its centre.
        public void BoxR(int sub, Vector3 c, Vector3 size, Vector3 euler, float uvScale = 1f, bool world = false)
        {
            var save = M;
            M = M * Matrix4x4.TRS(c, Quaternion.Euler(euler), Vector3.one);
            Box(sub, -size * 0.5f, size * 0.5f, uvScale, true, world);
            M = save;
        }

        /// Tapered tube from a to b (open ends unless capped). UV: u around (0..1 * uScale), v along in metres.
        public void Tube(int sub, Vector3 a, Vector3 b, float ra, float rb, int sides = 6, float uScale = 1f, float vScale = 1f, bool capTop = false, float vOff = 0f)
        {
            Vector3 d = b - a; float len = d.magnitude; if (len < 1e-5f) return;
            Vector3 f = d / len;
            Vector3 s = Vector3.Cross(f, Mathf.Abs(f.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 u = Vector3.Cross(s, f);
            var t = T(sub);
            int start = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float ang = i / (float)sides * Mathf.PI * 2f;
                Vector3 dir = s * Mathf.Cos(ang) + u * Mathf.Sin(ang);
                V(a + dir * ra, dir, new Vector2(i / (float)sides * uScale, vOff));
                V(b + dir * rb, dir, new Vector2(i / (float)sides * uScale, vOff + len * vScale));
            }
            for (int i = 0; i < sides; i++)
            {
                int i0 = start + i * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                t.Add(i0); t.Add(i1); t.Add(i3); t.Add(i0); t.Add(i3); t.Add(i2);
            }
            if (capTop)
            {
                int c = V(b, f, new Vector2(0.5f, 0.5f));
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i / (float)sides * Mathf.PI * 2f, a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    int p0 = V(b + (s * Mathf.Cos(a0) + u * Mathf.Sin(a0)) * rb, f, new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 0.5f + Vector2.one * 0.5f);
                    int p1 = V(b + (s * Mathf.Cos(a1) + u * Mathf.Sin(a1)) * rb, f, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 0.5f + Vector2.one * 0.5f);
                    t.Add(c); t.Add(p1); t.Add(p0);
                }
            }
        }

        /// A disc facing up (manholes, puddles).
        public void Disc(int sub, Vector3 c, float r, int sides = 16, float uvScale = 1f)
        {
            var t = T(sub);
            int ci = V(c, Vector3.up, new Vector2(c.x, c.z) * uvScale);
            int first = v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                Vector3 p = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                V(p, Vector3.up, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.5f + Vector2.one * 0.5f);
            }
            for (int i = 0; i < sides; i++) { t.Add(ci); t.Add(first + i + 1); t.Add(first + i); }
        }

        public int SubCount => tris.Count == 0 ? 0 : tris.Keys.Max() + 1;

        public Mesh Build(string name, bool recalcNormals = false)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(col);
            int subs = SubCount;
            m.subMeshCount = Mathf.Max(1, subs);
            for (int s = 0; s < subs; s++) m.SetTriangles(tris.TryGetValue(s, out var l) ? l : new List<int>(), s);
            if (recalcNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    public static class NBStreetKit
    {
        public const string Root = "Assets/NightBuild/Street";
        public const string GenDir = Root + "/Gen";
        public const string TexDir = GenDir + "/Tex";
        public const string ThirdDir = "Assets/NightBuild/ThirdParty/Street";
        public const string PHDir = ThirdDir + "/PolyHaven";
        public const string OldPHDir = "Assets/NightBuild/ThirdParty/PolyHaven";
        public const string CGDir = ThirdDir + "/AmbientCG";

        static string meshAssetPath = GenDir + "/StreetMeshes.asset";
        static Object meshContainer;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        public static int MeshCount;

        public static void Begin()
        {
            Directory.CreateDirectory(GenDir); Directory.CreateDirectory(TexDir); Directory.CreateDirectory(GenDir + "/Mats");
            if (AssetDatabase.LoadMainAssetAtPath(meshAssetPath) != null) AssetDatabase.DeleteAsset(meshAssetPath);
            foreach (var guid in AssetDatabase.FindAssets("StreetMeshes_ t:Mesh", new[] { GenDir }))
            { var ap = AssetDatabase.GUIDToAssetPath(guid); if (Path.GetFileName(ap).StartsWith("StreetMeshes_")) AssetDatabase.DeleteAsset(ap); }
            meshContainer = null; mats.Clear(); MeshCount = 0; containerIndex = 0; containerBytes = 0;
        }

        // generated meshes are split over several container assets (each well under GitHub's 100 MB file limit)
        const long ContainerBudget = 20L * 1024 * 1024;
        static int containerIndex; static long containerBytes;

        /// Stores a generated mesh as a sub-asset of one container (keeps the scene file small).
        public static Mesh Save(Mesh m)
        {
            // rough size of the text-serialized mesh: hex vertex data (~2 chars/byte) + indices
            long est = (long)m.vertexCount * 56 * 2 + (long)m.triangles.Length * 2 * 2 + 4096;
            if (meshContainer != null && containerBytes + est > ContainerBudget) meshContainer = null;
            if (meshContainer == null)
            {
                var holder = new Mesh { name = "StreetMeshes_" + containerIndex };
                AssetDatabase.CreateAsset(holder, $"{GenDir}/StreetMeshes_{containerIndex:00}.asset");
                meshContainer = holder; containerIndex++; containerBytes = 0;
            }
            containerBytes += est;
            m.name = m.name + "_" + (MeshCount++);
            AssetDatabase.AddObjectToAsset(m, meshContainer);
            return m;
        }

        public static void End() { AssetDatabase.SaveAssets(); }

        // ---------- objects ----------

        public static GameObject Obj(string name, Transform parent, Mesh mesh, Material[] m, bool collider = true, bool isStatic = true, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Save(mesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = m;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            go.isStatic = isStatic;
            return go;
        }

        public static GameObject Group(string name, Transform parent = null)
        {
            var g = new GameObject(name);
            if (parent != null) g.transform.SetParent(parent, false);
            g.isStatic = true;
            return g;
        }

        // ---------- textures ----------

        /// Finds a Poly Haven texture set whose slug contains any keyword (first keyword wins), in the street or old folder.
        public static string FindSet(params string[] keys)
        {
            foreach (var dir in new[] { PHDir, OldPHDir })
            {
                if (!Directory.Exists(dir)) continue;
                var slugs = Directory.GetDirectories(dir).Select(Path.GetFileName).OrderBy(s => s).ToArray();
                foreach (var k in keys)
                    foreach (var s in slugs)
                        if (s == k || (k.EndsWith("*") && s.StartsWith(k.TrimEnd('*'))))
                            if (File.Exists($"{dir}/{s}/{s}_diff_1k.jpg") || File.Exists($"{dir}/{s}/{s}_diff_2k.jpg")) return $"{dir}/{s}/{s}";
            }
            return null;
        }

        static Texture2D LoadTex(string path, bool normal = false, bool linear = false)
        {
            if (!File.Exists(path)) return null;
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                bool dirty = false;
                if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (linear && imp.sRGBTexture) { imp.sRGBTexture = false; dirty = true; }
                if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; dirty = true; }
                if (imp.anisoLevel < 4) { imp.anisoLevel = 4; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static string Res(string basePath, string suffix)
        {
            foreach (var r in new[] { "2k", "1k" })
            {
                string p = $"{basePath}_{suffix}_{r}.jpg";
                if (File.Exists(p)) return p;
                p = $"{basePath}_{suffix}_{r}.png";
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// A URP Lit material. setBase is a Poly Haven base path (…/slug/slug) or null for a flat colour.
        /// metersPerTile: how many metres one repeat of the texture covers (UVs are in metres).
        public static Material Mat(string name, string setBase, float metersPerTile, Color tint, float smooth, float metallic = 0f, float bump = 1f)
        {
            if (mats.TryGetValue(name, out var cached)) return cached;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_SpecularHighlights", 1f);
            m.SetFloat("_EnvironmentReflections", 0f);   // no shiny sky reflections at night
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.enableInstancing = true;
            if (setBase != null)
            {
                var diff = LoadTex(Res(setBase, "diff"));
                var nor = LoadTex(Res(setBase, "nor_gl"), normal: true);
                if (diff != null) { m.SetTexture("_BaseMap", diff); m.SetTextureScale("_BaseMap", Vector2.one / Mathf.Max(0.05f, metersPerTile)); }
                if (nor != null) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
                var ao = LoadTex(Res(setBase, "ao"), linear: true);
                if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 0.8f); m.EnableKeyword("_OCCLUSIONMAP"); }
            }
            string p = $"{GenDir}/Mats/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(p) != null) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
            mats[name] = m;
            return m;
        }

        public static Material MatTex(string name, Texture2D tex, Vector2 tiling, Color tint, float smooth, Texture2D normal = null, Color? emission = null, Texture2D emissionMap = null, bool cutout = false)
        {
            if (mats.TryGetValue(name, out var cached)) return cached;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.enableInstancing = true;
            if (tex != null) { m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", tiling); }
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); m.SetTextureScale("_BumpMap", tiling); }
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                if (emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (cutout)
            {
                m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0f); m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            string p = $"{GenDir}/Mats/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(p) != null) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; EditorUtility.SetDirty(m); }
            mats[name] = m;
            return m;
        }

        /// Lit, alpha-blended overlay (grime, drips, rust streaks, mosaic dirt): sits a few mm off a surface.
        public static Material Decal(string name, Texture2D tex, Color tint, float smooth = 0.05f)
        {
            if (mats.TryGetValue(name, out var cached)) return cached;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", tint);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 2f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent - 50;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            m.enableInstancing = true;
            string p = $"{GenDir}/Mats/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(p) != null) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
            mats[name] = m;
            return m;
        }

        /// Turns environment (reflection probe) reflections on for a wet surface.
        public static void WetReflections(Material m, float strength = 1f)
        {
            if (m == null) return;
            m.SetFloat("_EnvironmentReflections", 1f); m.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            EditorUtility.SetDirty(m);
        }

        /// Transparent unlit (fog cards, light cones). additive=true for light.
        public static Material Unlit(string name, Texture2D tex, Color c, bool additive)
        {
            if (mats.TryGetValue(name, out var cached)) return cached;
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = name };
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) m.EnableKeyword("_BLENDMODE_ADD"); else m.EnableKeyword("_BLENDMODE_ALPHA");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetColor("_BaseColor", c);
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.enableInstancing = true;
            string p = $"{GenDir}/Mats/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(p) != null) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
            mats[name] = m;
            return m;
        }

        /// Writes a generated texture as a PNG asset (compressed on import) and returns it.
        public static Texture2D SavePng(string name, Texture2D t, bool normal = false, bool alpha = false, bool linear = false, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            string p = $"{TexDir}/{name}.png";
            File.WriteAllBytes(p, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(p);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.alphaIsTransparency = alpha;
            imp.sRGBTexture = !linear && !normal;
            imp.wrapMode = wrap;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        // ---------- third-party models ----------

        /// Path of a model: Street/PolyHaven/<slug>/<slug>_1k.gltf, old PolyHaven folder, or Street/Models/<name>/(first .glb/.gltf/.fbx).
        public static string ModelPath(string key)
        {
            foreach (var dir in new[] { PHDir, OldPHDir })
            {
                string p = $"{dir}/{key}/{key}_1k.gltf";
                if (File.Exists(p)) return p;
            }
            string sf = $"{ThirdDir}/Sketchfab/{key}/{key}.glb";      // CC BY models from Sketchfab (see CREDITS.md)
            if (File.Exists(sf)) return sf;
            string md = $"{ThirdDir}/Models/{key}";
            if (Directory.Exists(md))
                foreach (var ext in new[] { "*.glb", "*.gltf", "*.fbx", "*.obj" })
                {
                    var f = Directory.GetFiles(md, ext, SearchOption.AllDirectories).OrderBy(x => x.Length).FirstOrDefault();
                    if (f != null) return f.Replace('\\', '/');
                }
            return null;
        }

        public static bool HasModel(string key) => ModelPath(key) != null && AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(key)) != null;

        /// Places a model scaled to a height (or width if height <= 0), bottom-centre at pos, buried by 'sink' metres.
        public static GameObject Place(string key, Transform parent, Vector3 pos, float yaw, float height, float width = 0f, string name = null, bool collider = true, float sink = 0f, float modelPitch = 0f)
        {
            string path = ModelPath(key);
            if (path == null) return null;
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) return null;
            var root = new GameObject(name ?? key);
            root.transform.SetParent(parent, false);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src) ?? Object.Instantiate(src);
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.Euler(modelPitch, 0f, 0f); inst.transform.localScale = Vector3.one;   // modelPitch: fix a Z-up export
            var b = NBPolyHaven.LocalBounds(root.transform, inst);
            if (b.size.sqrMagnitude < 1e-8f) { Object.DestroyImmediate(root); return null; }
            float s = 1f;
            if (height > 0f && b.size.y > 1e-4f) s = height / b.size.y;
            else if (width > 0f) s = width / Mathf.Max(b.size.x, b.size.z, 1e-4f);
            inst.transform.localScale = Vector3.one * s;
            inst.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z) * s;
            root.transform.localPosition = pos - Vector3.up * sink;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) TameMaterials(r);
            if (collider) NBPolyHaven.AddMeshColliders(root);
            return root;
        }

        /// Imported glTF materials can be glossy: cap smoothness so nothing sparkles under the lamps.
        static void TameMaterials(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", Mathf.Max(m.GetFloat("roughnessFactor"), 0.45f));
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), 0.55f));
            }
        }
    }
}
