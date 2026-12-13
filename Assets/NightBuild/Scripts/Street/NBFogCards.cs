using UnityEngine;

namespace NightBuild
{
    /// Turns fog cards to face the camera around Y (cheap: a few dozen transforms) and fades them when close.
    public class NBFogCards : MonoBehaviour
    {
        public float fadeNear = 4f, fadeFar = 9f;
        public bool fade = true;   // false: only turn to the camera (the alpha belongs to someone else, e.g. a lamp)
        Transform[] cards; Renderer[] rends; MaterialPropertyBlock mpb; float baseA;
        static readonly int BaseId = Shader.PropertyToID("_BaseColor");
        Color baseC;

        void Start()
        {
            int n = transform.childCount;
            cards = new Transform[n]; rends = new Renderer[n];
            for (int i = 0; i < n; i++) { cards[i] = transform.GetChild(i); rends[i] = cards[i].GetComponent<Renderer>(); }
            mpb = new MaterialPropertyBlock();
            if (n > 0 && rends[0] != null && rends[0].sharedMaterial != null) baseC = rends[0].sharedMaterial.GetColor(BaseId);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || cards == null) return;
            Vector3 cp = cam.transform.position;
            for (int i = 0; i < cards.Length; i++)
            {
                var t = cards[i];
                Vector3 d = t.position - cp; d.y = 0f;
                float dist = d.magnitude;
                if (dist > 0.01f) t.rotation = Quaternion.LookRotation(d / dist, Vector3.up);
                if (fade && rends[i] != null)
                {
                    float k = Mathf.Clamp01((dist - fadeNear) / (fadeFar - fadeNear));
                    rends[i].GetPropertyBlock(mpb);
                    var c = baseC; c.a *= k;
                    mpb.SetColor(BaseId, c);
                    rends[i].SetPropertyBlock(mpb);
                }
            }
        }
    }


}
