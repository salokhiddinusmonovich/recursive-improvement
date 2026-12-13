using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Tension for the robot-free walk (added by NBStreetGame when RobotsEnabled is off). Nothing jumps out; the city
    /// just is not as empty as it should be:
    ///  - far crashes somewhere in the blocks (two or three over the walk),
    ///  - footsteps behind you that walk when you walk and stop a beat after you stop (once, mid street),
    ///  - a telephone ringing in a dark flat above you, muffled through the glass, cut off mid-ring,
    ///  - the cracked smart screen at the stop flips to a live CCTV feed of the spot where you are standing.
    /// Any sting goes through NBStreetHooks (the shared NBScreamer cooldown).
    public class NBStreetTension : MonoBehaviour
    {
        public NBStreetGame game;
        public float stepsFromZ = 92f, stepsToZ = 150f;
        public float phoneZ = 122f;

        float crashClock = 40f; int crashes;
        bool stepsDone, phoneDone, cctvDone;
        AudioSource stepSrc;
        AudioClip stepClip;
        CharacterController cc;

        NBPlayer P => game != null ? game.player : null;
        float PZ => P != null ? P.transform.position.z : 0f;
        bool Walking => game != null && game.State == NBStreetGame.Phase.Walk && !NBReadable.AnyOpen;

        void Start()
        {
            if (P != null)
            {
                cc = P.GetComponent<CharacterController>();
                var f = typeof(NBPlayer).GetField("stepClip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                stepClip = f != null ? f.GetValue(P) as AudioClip : null;
            }
            var g = new GameObject("TensionSteps"); g.transform.SetParent(transform, false);
            stepSrc = g.AddComponent<AudioSource>(); stepSrc.spatialBlend = 1f; stepSrc.minDistance = 2f; stepSrc.maxDistance = 30f;
            stepSrc.rolloffMode = AudioRolloffMode.Linear; stepSrc.dopplerLevel = 0f; stepSrc.playOnAwake = false;
        }

        void Update()
        {
            if (game == null || P == null) return;
            // far crashes
            if (Walking && PZ > 20f && crashes < 3)
            {
                crashClock -= Time.deltaTime;
                if (crashClock <= 0f) { crashClock = Random.Range(55f, 85f); crashes++; Crash(); }
            }
            if (!stepsDone && Walking && PZ > stepsFromZ) { stepsDone = true; StartCoroutine(Steps()); }
            if (!phoneDone && Walking && PZ > phoneZ) { phoneDone = true; StartCoroutine(FlatPhone()); }
            if (!cctvDone && game.State == NBStreetGame.Phase.Walk) TryCctv();
            Radio();
        }

        // ---- the kiosk radio: the emergency broadcast through the static, subtitled when you are near ----
        NBReadable radio; bool radioLooked; float radioNext; int radioLine;
        static readonly string[] Broadcast =
        {
            "RADIO: ...diqqat... diqqat... favqulodda xabar...",
            "RADIO: ...aholi uyda qolmasin... eng yaqin bekatga boring...",
            "RADIO: ...avtobuslar sizni olib ketadi...",
            "RADIO: ...uydagi qurilmalarga javob bermang...",
            "RADIO: ...takrorlayman... javob bermang...",
        };
        void Radio()
        {
            if (!radioLooked)
            {
                radioLooked = true;
                foreach (var r in FindObjectsByType<NBReadable>(FindObjectsSortMode.None)) if (r.loreId == "radio") { radio = r; break; }
            }
            if (radio == null || game.beats == null || NBReadable.AnyOpen) return;
            float d = Vector3.Distance(radio.transform.position, P.transform.position);
            if (d > 7f) { if (d > 14f) radioLine = 0; return; }
            if (Time.time < radioNext || radioLine >= Broadcast.Length) return;
            game.beats.Subtitle(Broadcast[radioLine], 3.4f);
            radioLine++; radioNext = Time.time + 3.8f;
        }

        void Crash()
        {
            var b = game.beats;
            AudioClip c = b != null ? b.crashClip : null;
            if (c == null || NBStreetAudio.Instance == null) return;
            NBStreetAudio.Instance.PlayFar(c, Random.Range(0.18f, 0.3f));
        }

        // ---- someone walks behind you, in step ----
        IEnumerator Steps()
        {
            if (stepClip == null) yield break;
            float t = 0f, stepT = 0f, stillFor = 0f; int stops = 0; bool lastMoving = false;
            while (t < 30f && PZ < stepsToZ && stops < 3)
            {
                t += Time.deltaTime;
                float v = cc != null && cc.enabled ? new Vector2(cc.velocity.x, cc.velocity.z).magnitude : 0f;
                bool moving = v > 0.4f;
                // the steps are 7-9 m behind, slightly to the side, never where you look
                Vector3 back = -Flat(P.cam.transform.forward);
                stepSrc.transform.position = P.transform.position + back * 8f + P.transform.right * 1.2f;
                if (moving)
                {
                    stillFor = 0f;
                    stepT += Time.deltaTime * v;
                    // half a step behind yours: an echo that is not an echo
                    if (stepT > 0.75f) { stepT = 0f; StartCoroutine(StepLater(0.18f, 0.55f)); }
                }
                else
                {
                    if (lastMoving) { stops++; StartCoroutine(StepLater(0.42f, 0.45f)); }   // one more step, then it stops too
                    stillFor += Time.deltaTime;
                    if (stillFor > 6f) break;
                }
                lastMoving = moving;
                yield return null;
            }
        }
        IEnumerator StepLater(float delay, float vol)
        {
            yield return new WaitForSeconds(delay);
            if (stepSrc == null || stepClip == null) yield break;
            stepSrc.pitch = Random.Range(0.78f, 0.9f);      // heavier than yours
            stepSrc.PlayOneShot(stepClip, vol);
        }

        // ---- a phone rings in a dark flat ----
        IEnumerator FlatPhone()
        {
            var g = new GameObject("FlatPhone");
            float side = Random.value < 0.5f ? -1f : 1f;
            g.transform.position = new Vector3(P.transform.position.x + side * 14f, 7.2f, PZ + 12f);
            var a = g.AddComponent<AudioSource>(); a.spatialBlend = 1f; a.minDistance = 3f; a.maxDistance = 40f; a.rolloffMode = AudioRolloffMode.Linear; a.dopplerLevel = 0f;
            var lp = g.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 1900f;     // through the glass
            a.clip = Bell(); a.volume = 0.42f;
            for (int i = 0; i < 4; i++)
            {
                a.Play();
                yield return new WaitForSeconds(i < 3 ? 3.4f : 0.5f);
            }
            a.Stop();                                           // picked up. By whom?
            Destroy(g, 1f);
        }

        // ---- the smart screen shows you, from behind ----
        Renderer screen;
        void TryCctv()
        {
            if (screen == null)
            {
                var go = GameObject.Find("SmartScreen");
                if (go == null) { cctvDone = true; return; }
                screen = go.GetComponent<Renderer>();
            }
            if (screen == null || P.cam == null) return;
            Vector3 d = screen.bounds.center - P.cam.transform.position;
            if (d.magnitude < 7f && Vector3.Angle(P.cam.transform.forward, d) < 22f) { cctvDone = true; StartCoroutine(Cctv()); }
        }
        IEnumerator Cctv()
        {
            var mat = screen.material;                         // the same instance the flicker drives
            Texture keepB = mat.GetTexture("_BaseMap"), keepE = mat.GetTexture("_EmissionMap");
            var rt = new RenderTexture(512, 320, 16); rt.name = "SmartScreenCctv";
            var cg = new GameObject("SmartScreenCctvCam"); var cam = cg.AddComponent<Camera>();
            cam.targetTexture = rt; cam.fieldOfView = 58f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f;
            // high on the lamp post behind you, looking down at where you stand
            Vector3 back = -Flat(P.cam.transform.forward);
            cg.transform.position = P.transform.position + back * 6.5f + Vector3.up * 4.6f + P.transform.right * 1.5f;
            cg.transform.LookAt(P.transform.position + Vector3.up * 0.9f);
            yield return new WaitForSeconds(0.6f);
            if (NBStreetAudio.Instance != null && NBStreetAudio.Instance.lampFlickers != null && NBStreetAudio.Instance.lampFlickers.Length > 0)
                AudioSource.PlayClipAtPoint(NBStreetAudio.Instance.lampFlickers[0], screen.bounds.center, 0.4f);
            for (float t = 0; t < 2.2f; t += Time.deltaTime)
            {
                bool on = !(t > 0.7f && t < 0.78f) && !(t > 1.5f && t < 1.55f);   // two short dropouts
                mat.SetTexture("_BaseMap", on ? rt : keepB); mat.SetTexture("_EmissionMap", on ? rt : keepE);
                // follow you a little, the way a tracking camera does
                cg.transform.rotation = Quaternion.Slerp(cg.transform.rotation, Quaternion.LookRotation(P.transform.position + Vector3.up * 0.9f - cg.transform.position), Time.deltaTime * 2f);
                yield return null;
            }
            mat.SetTexture("_BaseMap", keepB); mat.SetTexture("_EmissionMap", keepE);
            Destroy(cg); rt.Release(); Destroy(rt);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

        static AudioClip bell;
        /// A Soviet flat telephone: a fast electromechanical bell, one long ring.
        static AudioClip Bell()
        {
            if (bell != null) return bell;
            int sr = 22050, n = (int)(sr * 1.6f); var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr; if (t > 1.25f) continue;
                float strike = Mathf.Repeat(t, 1f / 22f) * 22f;
                float env = Mathf.Exp(-strike * 3.2f) * Mathf.Clamp01((1.25f - t) * 20f);
                d[i] = env * (Mathf.Sin(2 * Mathf.PI * 940f * t) * 0.45f + Mathf.Sin(2 * Mathf.PI * 1410f * t) * 0.3f + Mathf.Sin(2 * Mathf.PI * 2210f * t) * 0.12f) * 0.7f;
            }
            bell = AudioClip.Create("flat_phone_ring", n, 1, sr, false); bell.SetData(d, 0);
            return bell;
        }
    }
}
