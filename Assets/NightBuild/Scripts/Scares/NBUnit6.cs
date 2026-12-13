using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// UNIT-6's head, on top of the crates. You scrapped it two years ago. It still blinks.
    /// Late in the night it turns to watch you when you look away.
    public class NBUnit6 : MonoBehaviour
    {
        public static NBUnit6 Instance { get; private set; }
        public static Vector3 Pos = new Vector3(2.1f, 0.85f, -0.8f);
        Transform head;
        Renderer eyeL, eyeR;
        Material eyeMat;
        NBNightManager night;
        float blinkT = 20f, glow;
        Quaternion baseRot;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var metal = NBMat.Lit(new Color(0.25f, 0.24f, 0.22f), 0.85f, 0.45f);
            var white = NBMat.Lit(new Color(0.85f, 0.83f, 0.78f), 0f, 0.8f);
            eyeMat = NBMat.Emissive(new Color(0.02f, 0.02f, 0.02f), new Color(1f, 0.1f, 0.05f), 0f);
            Pos = NBSurface.Snap(Pos);
            head = new GameObject("UNIT-6_Head").transform;
            head.position = Pos;
            head.rotation = Quaternion.Euler(0, -120f, 12f);
            baseRot = head.rotation;
            var skull = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(skull.GetComponent<Collider>());
            skull.transform.SetParent(head, false);
            skull.transform.localPosition = new Vector3(0, 0.1f, 0);
            skull.transform.localScale = new Vector3(0.17f, 0.2f, 0.18f);
            skull.GetComponent<Renderer>().sharedMaterial = metal;
            NBProp.Box("Jaw", head, new Vector3(0, 0.02f, 0.04f), new Vector3(0.12f, 0.04f, 0.1f), metal, false);
            foreach (float x in new[] { -0.035f, 0.035f })
            {
                var e = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(e.GetComponent<Collider>());
                e.transform.SetParent(head, false);
                e.transform.localPosition = new Vector3(x, 0.12f, 0.08f);
                e.transform.localScale = Vector3.one * 0.035f;
                e.GetComponent<Renderer>().sharedMaterial = white;
                var p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(e.transform, false);
                p.transform.localPosition = new Vector3(0, 0, 0.42f);
                p.transform.localScale = Vector3.one * 0.4f;
                var r = p.GetComponent<Renderer>(); r.sharedMaterial = eyeMat;
                if (x < 0) eyeL = r; else eyeR = r;
            }
            NBProp.Cyl("Cables", head, new Vector3(0, -0.02f, -0.02f), new Vector3(0.03f, 0.03f, 0.03f), metal);
            var u = head.gameObject.AddComponent<NBUsable>();
            u.range = 1.6f;
            u.promptFunc = () => NBLoc.T("sc_unit6");
            u.onUse = () => { if (NBDirector.Instance != null) NBDirector.Instance.Note("unit6"); NBDirector.Instance?.Hint(NBLoc.T("sc_unit6_look"), 5f); };
        }

        bool Seen()
        {
            var cam = night.player != null ? night.player.cam : null;
            if (cam == null) return false;
            Vector3 v = cam.WorldToViewportPoint(head.position);
            return v.z > 0 && v.x > 0.05f && v.x < 0.95f && v.y > 0.05f && v.y < 0.95f;
        }

        void Update()
        {
            if (night == null || head == null) return;
            bool playing = night.State == NBNightManager.GameState.Playing;
            // a blink of red, now and then (more often later), mostly when you're not quite looking
            blinkT -= Time.deltaTime * (playing ? 1f + night.Hour * 0.4f : 0.3f);
            if (blinkT <= 0f) { blinkT = Random.Range(12f, 30f); glow = 1f; if (Seen() && playing && NBDirector.Instance != null) NBDirector.Instance.Note("unit6-blink"); }
            glow = Mathf.MoveTowards(glow, 0f, Time.deltaTime * 2.5f);
            NBMat.SetEmission(eyeMat, new Color(1f, 0.1f, 0.05f) * glow * 4f);
            // from 4 AM it turns to face you whenever you look away
            if (playing && night.Hour >= 4 && !Seen())
            {
                Vector3 d = night.player.cam.transform.position - head.position; d.y = 0;
                head.rotation = Quaternion.LookRotation(d.normalized, Vector3.up) * Quaternion.Euler(0, 0, 12f);
            }
        }
    }
}
