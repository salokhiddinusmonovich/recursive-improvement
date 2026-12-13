using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// 3.9 Tablet (reference/FP_ANIMATION_GUIDE.md): it swings up from the lower left, L holds the bottom-left
    /// corner, R arrives 4 frames later on the right edge. Fidgets: index taps (the tablet dips 1 cm and the screen
    /// answers), a double tap, a thumb wipe, a tilt to the light. The hands follow sockets on the tablet; the tablet
    /// rides in the hands' lagged camera frame.
    ///   int oL = 0, oR = 0; yield return NBFPTablet.Up((l, r) => { oL = l; oR = r; });
    ///   yield return NBFPTablet.Fidget(oR);  ...  yield return NBFPTablet.Down(oL, oR);
    public static class NBFPTablet
    {
        static NBFPHands H => NBFPHands.Ensure();
        static void Tick(Vector3 at, float v, float pitch) { NBHuntAudio.Spatial(NBAudio.KeyClick(), at, v, pitch * Random.Range(0.95f, 1.05f)); }

        public static IEnumerator Up(System.Action<int, int> owners)
        {
            var hands = H; var L = hands.L; var R = hands.R;
            int oL = hands.Begin(L), oR = 0;
            var tab = NBTablet.Get(); NBTablet.Up = true; NBTablet.Raise = 0f;
            hands.Pose(L, NBFPHands.Fingers.TabletHold, 0.15f);
            hands.Follow(L, tab, NBTablet.SockL, NBTablet.AlongL, NBTablet.PalmL, 0.3f);
            var p = NBPlayer.Instance; if (p != null && p.foley != null) p.foley.StepNow();
            for (float t = 0; t < 1.1f; t += Time.deltaTime)
            {
                NBTablet.Raise = Mathf.SmoothStep(0f, 1f, t / 1.1f);
                if (oR == 0 && t >= 0.07f)
                {
                    oR = hands.Begin(R);
                    hands.Pose(R, NBFPHands.Fingers.OpenReach, 0.1f);
                    hands.Follow(R, tab, NBTablet.SockR, NBTablet.AlongR, NBTablet.PalmR, 0.5f);
                }
                yield return null;
            }
            NBTablet.Raise = 1f;
            hands.Pose(R, NBFPHands.Fingers.TabletHold, 0.12f);
            NBTablet.Wake();
            owners?.Invoke(oL, oR);
        }

        static int lastFidget = -1;
        public static IEnumerator Fidget(int ownerR)
        {
            var hands = H; var R = hands.R;
            if (!hands.Owns(R, ownerR) || !NBTablet.Up) yield break;
            var tab = NBTablet.Get();
            int f; do f = Random.Range(0, 4); while (f == lastFidget); lastFidget = f;
            switch (f)
            {
                case 0:
                case 1:   // the index finger taps the glass
                {
                    hands.Pose(R, NBFPHands.Fingers.Point, 0.08f);
                    Vector3 spot = new Vector3(Random.Range(-0.06f, 0.07f), Random.Range(-0.03f, 0.04f), -0.008f);   // tablet local, screen on -z
                    Vector3 al = new Vector3(0f, 0.6f, 0.8f), pa = new Vector3(0f, 0.8f, 0.6f);
                    for (int i = 0; i < (f == 1 ? 2 : 1); i++)
                    {
                        // the fingertip is ~9 cm past the palm centre: hover 2 cm off the glass, then touch
                        hands.Follow(R, tab, spot + new Vector3(0f, -0.07f, -0.075f), al, pa, 0.13f);
                        yield return NBFPHands.Wait(0.13f);
                        hands.Follow(R, tab, spot + new Vector3(0f, -0.055f, -0.058f), al, pa, 0.05f);
                        yield return NBFPHands.Wait(0.05f);
                        NBTablet.Tap(); Tick(tab.position, 0.12f, 2.6f);
                        hands.Follow(R, tab, spot + new Vector3(0f, -0.07f, -0.075f), al, pa, 0.06f);
                        yield return NBFPHands.Wait(f == 1 ? 0.09f : 0.06f);
                    }
                    hands.Follow(R, tab, NBTablet.SockR, NBTablet.AlongR, NBTablet.PalmR, 0.16f);
                    hands.Pose(R, NBFPHands.Fingers.TabletHold, 0.12f);
                    yield return NBFPHands.Wait(0.16f);
                    break;
                }
                case 2:   // the thumb wipes a smudge off the screen
                    hands.Finger(R, 4, 0f, 0.1f);
                    for (float t = 0; t < 0.8f; t += Time.deltaTime)
                    {
                        float w = Mathf.Sin(t / 0.8f * Mathf.PI * 3f) * 0.018f;
                        hands.Follow(R, tab, NBTablet.SockR + new Vector3(-0.015f, w, -0.006f), NBTablet.AlongR, NBTablet.PalmR, 0f);
                        yield return null;
                    }
                    hands.Follow(R, tab, NBTablet.SockR, NBTablet.AlongR, NBTablet.PalmR, 0.12f);
                    hands.Pose(R, NBFPHands.Fingers.TabletHold, 0.1f);
                    break;
                case 3:   // tilt it toward the light to read better, then back
                    NBTablet.Tilt = 10f;
                    yield return NBFPHands.Wait(1.2f);
                    NBTablet.Tilt = 0f;
                    yield return NBFPHands.Wait(0.3f);
                    break;
            }
        }

        public static IEnumerator Down(int ownerL, int ownerR)
        {
            var hands = H;
            if (ownerR != 0) yield return hands.End(hands.R, ownerR, 0.2f);   // R leaves first
            for (float t = 0; t < 0.7f; t += Time.deltaTime) { NBTablet.Raise = 1f - Mathf.SmoothStep(0f, 1f, t / 0.7f); yield return null; }
            NBTablet.Up = false; NBTablet.Get().gameObject.SetActive(false);
            yield return hands.End(hands.L, ownerL, 0.2f);
        }
    }

    /// The handheld diagnostic tablet prop: a dark rugged case with a lit screen that also lights the hands.
    /// While Up it rides in the hands' lagged camera frame (NBFPHands calls Pose before posing the hands).
    public static class NBTablet
    {
        static Transform tab; static Light glow; static Material scr; static float dip, dipV, tiltNow;
        public static bool Up; public static float Raise, Tilt;
        // sockets in tablet space (x right, y up, screen on -z, back on +z): grip centres just behind the edges
        public static readonly Vector3 SockL = new Vector3(-0.115f, -0.045f, 0.035f), AlongL = new Vector3(0.55f, 0.75f, 0.2f), PalmL = new Vector3(0.25f, -0.1f, -0.95f);
        public static readonly Vector3 SockR = new Vector3(0.125f, -0.01f, 0.035f), AlongR = new Vector3(-0.45f, 0.8f, 0.25f), PalmR = new Vector3(-0.3f, -0.1f, -0.95f);

        public static Transform Get()
        {
            if (tab != null) return tab;
            tab = new GameObject("FPTablet").transform;
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(tab, false); body.transform.localScale = new Vector3(0.25f, 0.17f, 0.014f);
            body.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.06f, 0.065f, 0.07f), 0.1f, 0.3f);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(tab, false); q.transform.localPosition = new Vector3(0, 0, -0.0075f); q.transform.localScale = new Vector3(0.222f, 0.142f, 1f);
            scr = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var tex = Resources.Load<Texture2D>("NBTablet_" + NBLoc.Code);
            scr.SetTexture("_BaseMap", tex); scr.SetColor("_BaseColor", new Color(0.1f, 0.1f, 0.1f));
            scr.SetTexture("_EmissionMap", tex); scr.SetColor("_EmissionColor", Color.black); scr.EnableKeyword("_EMISSION");
            scr.SetFloat("_Smoothness", 0.55f);
            q.GetComponent<Renderer>().sharedMaterial = scr;
            foreach (var r in tab.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glow = new GameObject("TabletGlow").AddComponent<Light>(); glow.transform.SetParent(tab, false);
            glow.transform.localPosition = new Vector3(0, 0, -0.06f); glow.transform.localRotation = Quaternion.Euler(0, 180f, 0);
            glow.type = LightType.Spot; glow.spotAngle = 120f; glow.range = 0.9f; glow.intensity = 0f; glow.color = new Color(0.75f, 0.9f, 1f); glow.shadows = LightShadows.None;
            tab.gameObject.SetActive(false);
            return tab;
        }

        /// Called by NBFPHands every frame before it poses the hands.
        public static void Pose(float dt)
        {
            if (!Up || tab == null) return;
            if (!tab.gameObject.activeSelf) tab.gameObject.SetActive(true);
            var hands = NBFPHands.Instance; if (hands == null) return;
            float w = 2f * Mathf.PI * 4f; int sn = Mathf.Clamp(Mathf.CeilToInt(dt / 0.004f), 1, 25); float sh = dt / sn;
            for (int si = 0; si < sn; si++) { dipV += (-w * w * dip - 2f * 0.6f * w * dipV) * sh; dip += dipV * sh; }   // substeps: stable at any fps   // the tap dip, absorbed by the left hand
            tiltNow = Mathf.MoveTowards(tiltNow, Tilt, dt * 25f);
            float k = Raise, t = Time.time;
            Vector3 drift = new Vector3(Mathf.PerlinNoise(t * 0.3f, 1f) - 0.5f, Mathf.PerlinNoise(t * 0.3f, 2f) - 0.5f, 0f) * 0.008f + Vector3.up * Mathf.Sin(t * 1.4f) * 0.002f;
            // a real person holding a phone (Mixamo "Texting While Standing"): the drift of the point between the
            // two hands over its 18 s hold, breathing, re-gripping, settling. Falls back to the noise above.
            var hc = NBFPClip.Get("tablet_hold");
            if (hc != null)
            {
                if (!holdMeanOk) { holdMean = Vector3.zero; int n = 0; for (float u = 2.4f; u < 20.4f; u += 0.25f, n++) holdMean += HoldMid(hc, u); holdMean /= Mathf.Max(1, n); holdMeanOk = true; }
                Vector3 m = HoldMid(hc, 2.4f + Mathf.Repeat(t, 18f)) - holdMean;
                drift = new Vector3(m.x, m.y, m.z * 0.5f) * 0.6f;
            }
            // held: centred slightly left, 0.4 m out, the top tipped back so the screen faces the eyes; lowered: down-left, tipped away
            Vector3 held = new Vector3(-0.04f, -0.15f, 0.40f) + drift + Vector3.up * dip;
            Vector3 low = new Vector3(-0.28f, -0.55f, 0.28f);
            Vector3 pos = Vector3.Lerp(low, held, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.03f;
            Quaternion r = Quaternion.Slerp(Quaternion.Euler(35f, 25f, 20f), Quaternion.Euler(24f - tiltNow, 0f, 0f), k);
            tab.SetPositionAndRotation(hands.CamPoint(pos), hands.LagRot * r);
        }

        static Vector3 holdMean; static bool holdMeanOk;
        static Vector3 HoldMid(NBFPClip.Clip c, float u) => (NBFPClip.Sample(c, 0, u, Vector3.zero, Quaternion.identity).grip + NBFPClip.Sample(c, 1, u, Vector3.zero, Quaternion.identity).grip) * 0.5f;

        public static void Wake() { if (scr != null) scr.SetColor("_EmissionColor", Color.white * 0.6f); if (glow != null) glow.intensity = 0.35f; }
        /// Screen flash on a tap (the hands flash with it), and a 1 cm dip.
        public static void Tap()
        {
            dipV -= 0.35f;
            if (scr != null) scr.SetColor("_EmissionColor", Color.white * 0.85f);
            if (glow != null) glow.intensity = 0.5f;
            NBFPHands.Ensure().StartCoroutine(Fade());
        }
        static IEnumerator Fade() { yield return new WaitForSeconds(0.08f); Wake(); }
    }
}
