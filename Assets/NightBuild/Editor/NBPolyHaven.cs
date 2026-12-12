using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace NightBuild.EditorTools
{
    /// Places Poly Haven (CC0) models from Assets/NightBuild/ThirdParty/PolyHaven when they are present.
    /// Every method returns null when the asset is missing, so the scene builder can fall back to primitives.
    public static class NBPolyHaven
    {
        public const string Dir = "Assets/NightBuild/ThirdParty/PolyHaven";

        public static GameObject Load(string slug)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{slug}/{slug}_1k.gltf");
        }

        public static bool Has(string slug) => Load(slug) != null;

        /// Instantiates a model under parent, scaled uniformly so its height (or largest horizontal size when
        /// height <= 0) matches the target, with its bounds bottom-centre at localPos.
        public static GameObject Place(string slug, Transform parent, Vector3 localPos, float yaw, float targetHeight, float targetWidth = 0f, string name = null)
        {
            var src = Load(slug);
            if (src == null) return null;
            var root = new GameObject(name ?? slug);
            root.transform.SetParent(parent, false);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            if (inst == null) inst = Object.Instantiate(src);
            inst.name = slug + "_model";
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            var b = LocalBounds(root.transform, inst);
            if (b.size.sqrMagnitude < 1e-8f)
            {
                Debug.LogWarning($"NB: {slug} has no measurable bounds, skipped");
                Object.DestroyImmediate(root);
                return null;
            }
            float s = 1f;
            if (targetHeight > 0f && b.size.y > 1e-4f) s = targetHeight / b.size.y;
            else if (targetWidth > 0f) s = targetWidth / Mathf.Max(b.size.x, b.size.z, 1e-4f);
            inst.transform.localScale = Vector3.one * s;
            // move so bounds bottom-centre sits at the root origin
            inst.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z) * s;

            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            return root;
        }

        /// Bounds of all renderers under go, in the space of 'space'.
        public static Bounds LocalBounds(Transform space, GameObject go)
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                var m = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(c);
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any || b.size.sqrMagnitude < 1e-8f)
            {
                // some imports have no readable MeshFilter bounds yet: fall back to the renderers' world bounds
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var wb = r.bounds;
                    if (wb.size.sqrMagnitude < 1e-10f) continue;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var p = space.InverseTransformPoint(c);
                        if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                    }
                }
            }
            return b;
        }

        /// World-space centre, average normal and size (x = width, y = height in its plane) of the
        /// submesh whose material name contains 'matKey'. Returns false when not found.
        public static bool FindSubmesh(GameObject go, string matKey, out Vector3 centre, out Vector3 normal, out Vector2 size, out Renderer renderer)
        {
            centre = normal = Vector3.zero; size = Vector2.zero; renderer = null;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                var ms = r.sharedMaterials;
                for (int sm = 0; sm < mesh.subMeshCount && sm < ms.Length; sm++)
                {
                    if (ms[sm] == null || !ms[sm].name.ToLowerInvariant().Contains(matKey)) continue;
                    var verts = mesh.vertices; var norms = mesh.normals;
                    var idx = mesh.GetIndices(sm);
                    var used = new HashSet<int>(idx);
                    var l2w = mf.transform.localToWorldMatrix;
                    Vector3 n = Vector3.zero; bool any = false; var b = new Bounds();
                    foreach (int i in used)
                    {
                        var p = l2w.MultiplyPoint3x4(verts[i]);
                        if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                        if (norms != null && norms.Length > i) n += l2w.MultiplyVector(norms[i]);
                    }
                    if (!any) continue;
                    centre = b.center;
                    normal = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.forward;
                    // in-plane size: horizontal extent across the normal, and the rest
                    Vector3 side = Vector3.Cross(Vector3.up, normal).normalized;
                    if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                    Vector3 up = Vector3.Cross(normal, side).normalized;
                    float w = 0f, h = 0f;
                    foreach (int i in used)
                    {
                        var d = l2w.MultiplyPoint3x4(verts[i]) - centre;
                        w = Mathf.Max(w, Mathf.Abs(Vector3.Dot(d, side)));
                        h = Mathf.Max(h, Mathf.Abs(Vector3.Dot(d, up)));
                    }
                    size = new Vector2(w * 2f, h * 2f);
                    renderer = r;
                    return true;
                }
            }
            return false;
        }

        public static void AddMeshColliders(GameObject go)
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null)
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }

        /// A tiled URP Lit material from a Poly Haven texture set, or null when the textures are missing.
        public static Material Surface(string slug, Vector2 tiling, Color tint, float smoothness)
        {
            string d = $"{Dir}/{slug}/";
            var diff = AssetDatabase.LoadAssetAtPath<Texture2D>(d + slug + "_diff_1k.jpg");
            if (diff == null) return null;
            string norPath = d + slug + "_nor_gl_1k.jpg";
            var imp = AssetImporter.GetAtPath(norPath) as TextureImporter;
            if (imp != null && imp.textureType != TextureImporterType.NormalMap)
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.SaveAndReimport();
            }
            string aoPath = d + slug + "_ao_1k.jpg";
            var aoImp = AssetImporter.GetAtPath(aoPath) as TextureImporter;
            if (aoImp != null && aoImp.sRGBTexture) { aoImp.sRGBTexture = false; aoImp.SaveAndReimport(); }
            var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(norPath);
            var ao = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);

            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetTexture("_BaseMap", diff);
            m.SetTextureScale("_BaseMap", tiling);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (nor != null) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 1f); m.EnableKeyword("_OCCLUSIONMAP"); }
            return m;
        }
    }
}
