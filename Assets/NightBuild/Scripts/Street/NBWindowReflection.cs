using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace NightBuild
{
    /// A real reflection in a bus window: a camera mirrored across the window plane (near plane clipped to the glass)
    /// renders the cabin behind the viewer; the window quad shows it in screen space, flipped, over the dark street.
    /// The quad sits on layer 4 so the mirror camera doesn't see it.
    public class NBWindowReflection : MonoBehaviour
    {
        public Camera source;
        public Renderer quad;
        [Range(0, 1)] public float strength = 0.55f;
        Camera mirror; RenderTexture rt; MaterialPropertyBlock mpb;
        static readonly int ReflId = Shader.PropertyToID("_ReflTex"), StrId = Shader.PropertyToID("_Strength");

        void OnEnable()
        {
            if (!NBStreetGame.RobotsEnabled) { enabled = false; return; }   // the mirror only matters for the robot reveal
            if (quad == null) quad = GetComponent<Renderer>();
            if (quad != null) quad.enabled = true;
        }

        void OnDisable()
        {
            if (quad != null) quad.enabled = false;
            if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
            if (mirror != null) Destroy(mirror.gameObject);
        }

        void LateUpdate()
        {
            if (source == null || quad == null) return;
            int w = Mathf.Max(64, source.pixelWidth / 2), h = Mathf.Max(64, source.pixelHeight / 2);
            if (rt == null || rt.width != w || rt.height != h)
            {
                if (rt != null) { rt.Release(); Destroy(rt); }
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "NB_BusReflection" };
            }
            if (mirror == null)
            {
                var g = new GameObject("BusMirrorCam"); g.hideFlags = HideFlags.DontSave;
                mirror = g.AddComponent<Camera>(); mirror.enabled = false;
                var d = g.AddComponent<UniversalAdditionalCameraData>(); d.renderPostProcessing = false; d.renderShadows = false;
            }
            // plane: through this transform, normal = its forward (pointing into the cabin)
            Vector3 n = transform.forward, p = transform.position;
            Vector3 camPos = source.transform.position;
            Vector3 mPos = camPos - 2f * Vector3.Dot(camPos - p, n) * n;
            Vector3 f = Vector3.Reflect(source.transform.forward, n), u = Vector3.Reflect(source.transform.up, n);
            mirror.CopyFrom(source);
            mirror.enabled = false;
            mirror.cullingMask = source.cullingMask & ~(1 << 4);
            mirror.targetTexture = rt;
            mirror.transform.SetPositionAndRotation(mPos, Quaternion.LookRotation(f, u));
            mirror.ResetProjectionMatrix();
            // oblique near plane on the glass: only the cabin side is drawn
            Matrix4x4 w2c = mirror.worldToCameraMatrix;
            Vector3 cp = w2c.MultiplyPoint(p + n * 0.01f), cn = w2c.MultiplyVector(n).normalized;
            mirror.projectionMatrix = mirror.CalculateObliqueMatrix(new Vector4(cn.x, cn.y, cn.z, -Vector3.Dot(cp, cn)));
            mirror.Render();
            if (mpb == null) mpb = new MaterialPropertyBlock();
            quad.GetPropertyBlock(mpb); mpb.SetTexture(ReflId, rt); mpb.SetFloat(StrId, strength); quad.SetPropertyBlock(mpb);
        }
    }
}
