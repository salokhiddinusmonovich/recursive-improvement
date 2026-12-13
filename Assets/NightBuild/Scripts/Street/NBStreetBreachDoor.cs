using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// A porch double door that gets smashed open from inside: three heavy blows (the leaves bulge, dust puffs out of
    /// the frame, glass cracks and falls), then the right leaf bursts into its pre-cut chunks and the left one shears
    /// off its top hinge and slams into the wall. The porch bulb shorts out in sparks. All staged, then physics for the
    /// chunks (they go to sleep after 3 s). Reset() puts it back together for a retry.
    public class NBStreetBreachDoor : MonoBehaviour
    {
        public Transform leafL, leafR;          // hinge pivots; leaves open outwards (toward local -Z = the street)
        public Rigidbody[] chunksR;             // the right leaf, cut into planks and glass
        public Rigidbody[] glassL;              // the glass pieces of the left leaf (fall out on blow 2)
        public Rigidbody tumble;                // the right leaf's frame: tumbles out whole
        public ParticleSystem dust, glass, sparks, splinters;
        public Light bulb;                      // the porch bulb over the door
        public Renderer bulbLens;
        public AudioSource src;
        public AudioClip[] blows;               // heavy impacts from inside
        public AudioClip glassBreak, hingeShear, wallSlam, buzz, creak;

        struct Pose { public Transform t; public Transform parent; public Vector3 p; public Quaternion r; }
        readonly List<Pose> poses = new List<Pose>();
        float bulbBase; bool saved;

        void Awake() { Save(); if (bulb != null) bulbBase = bulb.intensity; }

        void Save()
        {
            if (saved) return; saved = true;
            void Add(Rigidbody rb) { if (rb == null) return; poses.Add(new Pose { t = rb.transform, parent = rb.transform.parent, p = rb.transform.localPosition, r = rb.transform.localRotation }); rb.isKinematic = true; }
            if (chunksR != null) foreach (var c in chunksR) Add(c);
            if (glassL != null) foreach (var c in glassL) Add(c);
            Add(tumble);
            foreach (var t in new[] { leafL, leafR }) if (t != null) poses.Add(new Pose { t = t, parent = t.parent, p = t.localPosition, r = t.localRotation });
        }

        public void ResetDoor()
        {
            Save();
            StopAllCoroutines();
            foreach (var ps in poses)
            {
                var rb = ps.t.GetComponent<Rigidbody>();
                if (rb != null) { if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } rb.isKinematic = true; }
                ps.t.SetParent(ps.parent, false); ps.t.localPosition = ps.p; ps.t.localRotation = ps.r;
            }
            if (bulb != null) { bulb.enabled = true; bulb.intensity = bulbBase; }
            SetLens(1f);
        }

        void SetLens(float k)
        {
            if (bulbLens == null) return;
            var mpb = new MaterialPropertyBlock(); bulbLens.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissionColor", new Color(1f, 0.74f, 0.45f) * 2.5f * k); bulbLens.SetPropertyBlock(mpb);
        }

        void Play(AudioClip c, float v, float pitch = 1f) { if (src != null && c != null) { src.pitch = pitch; src.PlayOneShot(c, NBStreetHooks.Loud(v)); } }

        void Burst(ParticleSystem ps, int n) { if (ps != null) ps.Emit(n); }

        /// Releases a piece into physics with a push out of the door (local -Z) and some spin.
        void Release(Rigidbody rb, float push, Vector3 extra)
        {
            if (rb == null) return;
            rb.transform.SetParent(transform, true);
            rb.isKinematic = false;
            Vector3 outW = -transform.forward;
            rb.AddForce((outW * push + extra + Random.insideUnitSphere * push * 0.35f) * rb.mass, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * push * 0.6f * rb.mass, ForceMode.Impulse);
            StartCoroutine(SleepLater(rb, 3f));
        }

        IEnumerator SleepLater(Rigidbody rb, float t)
        {
            yield return new WaitForSeconds(t);
            if (rb == null) yield break;
            // let it finish settling, then freeze it in place (no jitter, no cost)
            for (float w = 0; w < 1.5f && rb.linearVelocity.sqrMagnitude > 0.04f; w += Time.deltaTime) yield return null;
            rb.isKinematic = true;
        }

        /// Shakes the player's view, scaled by how far they are from the door.
        public static float ShakeAt(Vector3 at, Vector3 player, float strength)
        {
            float d = Vector3.Distance(at, player);
            return strength * Mathf.Clamp01(1.3f - d / 32f);
        }

        /// The staged breach. onBlow(k) is called on each blow with its strength (0..1) so the game can shake the camera.
        /// Total about 2.3 s; the opening is free from ~1.6 s.
        public IEnumerator Breach(System.Action<float> onBlow)
        {
            Save();
            // blow 1: a thud, the leaves bulge out and spring back, dust out of the frame
            Play(creak, 0.5f, 0.8f);
            yield return Blow(0, 3.5f, 0.55f, onBlow, 0.45f);
            yield return new WaitForSeconds(0.35f);
            // blow 2: harder; the glass of the left leaf cracks out, the bulb stutters
            yield return Blow(1, 8f, 0.8f, onBlow, 0.7f);
            if (glassL != null) foreach (var g in glassL) Release(g, 1.6f, Vector3.down * 0.5f);
            Play(glassBreak, 0.8f, 1.1f); Burst(glass, 40);
            StartCoroutine(BulbStutter(0.55f));
            yield return new WaitForSeconds(0.3f);
            // blow 3: through. The right leaf bursts, the left one shears off and slams the wall
            Play(blows != null && blows.Length > 2 ? blows[2] : null, 1f, 0.85f);
            Play(hingeShear, 0.75f);
            onBlow?.Invoke(1f);
            Burst(dust, 120); Burst(splinters, 60); Burst(glass, 30);
            if (chunksR != null) foreach (var c in chunksR) Release(c, Random.Range(3f, 6.5f), Vector3.up * Random.Range(0.5f, 2f));
            if (tumble != null) Release(tumble, 3.2f, Vector3.up * 1.2f + transform.right * 0.6f);
            StartCoroutine(SlamLeft());
            yield return new WaitForSeconds(0.65f);
        }

        IEnumerator Blow(int i, float deg, float k, System.Action<float> onBlow, float dur)
        {
            Play(blows != null && blows.Length > 0 ? blows[Mathf.Min(i, blows.Length - 1)] : null, 0.8f + 0.2f * k, Random.Range(0.85f, 0.95f));
            onBlow?.Invoke(k);
            Burst(dust, Mathf.RoundToInt(30 + 50 * k)); Burst(splinters, Mathf.RoundToInt(6 * k));
            Quaternion l0 = leafL != null ? leafL.localRotation : Quaternion.identity, r0 = leafR != null ? leafR.localRotation : Quaternion.identity;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                // a sharp kick out, then a damped spring back
                float a = deg * Mathf.Exp(-t * 9f) * Mathf.Cos(t * 34f) * Mathf.Clamp01(t * 60f);
                if (leafL != null) leafL.localRotation = l0 * Quaternion.Euler(0, a, 0);
                if (leafR != null) leafR.localRotation = r0 * Quaternion.Euler(0, -a * 1.2f, 0);
                yield return null;
            }
            if (leafL != null) leafL.localRotation = l0; if (leafR != null) leafR.localRotation = r0;
        }

        IEnumerator SlamLeft()
        {
            if (leafL == null) yield break;
            Quaternion r0 = leafL.localRotation;
            // it swings out hard, hanging from the bottom hinge only (a tilt), and hits the wall
            for (float t = 0; t < 0.28f; t += Time.deltaTime)
            {
                float u = t / 0.28f; float e = u * u;
                leafL.localRotation = r0 * Quaternion.Euler(0, 172f * e, -9f * e);
                yield return null;
            }
            Play(wallSlam, 0.9f); Burst(dust, 40);
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                float b = 14f * Mathf.Exp(-t * 7f) * Mathf.Abs(Mathf.Sin(t * 18f));
                leafL.localRotation = r0 * Quaternion.Euler(0, 172f - b, -9f);
                yield return null;
            }
        }

        IEnumerator BulbStutter(float t1)
        {
            if (bulb == null) yield break;
            for (float t = 0; t < t1; t += Time.deltaTime)
            {
                float k = Mathf.PerlinNoise(t * 9f, 1.3f) > 0.45f ? 1f : 0.15f;
                bulb.intensity = bulbBase * k; SetLens(k);
                yield return null;
            }
            // the short: one bright pop, then dead
            bulb.intensity = bulbBase * 2.6f; SetLens(2f); Burst(sparks, 70); Play(buzz, 0.7f);
            yield return new WaitForSeconds(0.06f);
            bulb.enabled = false; SetLens(0f);
        }
    }
}
