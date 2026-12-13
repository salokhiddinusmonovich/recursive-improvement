using UnityEngine;

namespace NightBuild
{
    /// One of the city's ZARYA-UY home robots, standing somewhere on the street. They never chase: they are there,
    /// and then they are not. Every mode follows the same rule: nothing moves or vanishes while you are looking
    /// (a blink counts as looking away).
    ///  Window  – stands in a lit window; once you have seen it, it is gone the next time you look.
    ///  Watcher – stands deep in a courtyard and turns its head to follow you; gone if you come close and look away.
    ///  Bench   – sits on a bench; gone after you have read something nearby (or once you are close and look away).
    ///  Creep   – freeze-when-seen: while you are not looking it takes a step toward you, a few steps at most,
    ///            then it is gone when it gets close.
    public class NBZaryaHaunt : MonoBehaviour
    {
        public enum Mode { Window, Watcher, Bench, Creep }
        public Mode mode = Mode.Window;
        public Transform head;
        public Light eyeLight;
        public float wakeRadius = 45f;       // does nothing until you are this close
        public float vanishRadius = 7f;      // Watcher / Bench / Creep: gone when you are this close and look away
        public float[] seenHeights = { 1.55f, 0.9f };   // points on it that count as "seen" (above its origin)
        [Header("Creep")]
        public int maxSteps = 4;
        public float stepLength = 2.2f;
        public float stepInterval = 1.6f;
        public AudioClip[] steps;
        public AudioClip goneSting;
        public GameObject alsoHide;          // e.g. the lit window glow that goes dark with it

        Camera cam; Transform player;
        bool gone, seenOnce, readSeen;
        float seenFor, unseenFor, stepClock, blindUntil;
        int stepsTaken;
        Renderer[] rends;
        AudioSource src;
        Quaternion headRest;

        void Awake()
        {
            rends = GetComponentsInChildren<Renderer>(true);
            if (head != null) headRest = head.localRotation;
            if (steps != null && steps.Length > 0 || goneSting != null)
            {
                src = gameObject.AddComponent<AudioSource>();
                src.spatialBlend = 1f; src.minDistance = 2f; src.maxDistance = 40f; src.dopplerLevel = 0f; src.playOnAwake = false;
            }
        }

        void OnEnable() { NBStreetGame.Blinked += OnBlink; }
        void OnDisable() { NBStreetGame.Blinked -= OnBlink; }
        void OnBlink() { blindUntil = Time.time + 0.25f; }

        void Start()
        {
            var g = NBStreetGame.Instance;
            if (g != null && g.player != null) { player = g.player.transform; cam = g.player.cam; }
            if (cam == null) cam = Camera.main;
            if (player == null && cam != null) player = cam.transform;
        }

        bool Seen()
        {
            if (cam == null || Time.time < blindUntil) return false;
            Vector3 c = transform.position + Vector3.up * seenHeights[0];
            Vector3 vp = cam.WorldToViewportPoint(c);
            if (vp.z <= 0.1f || vp.z > 140f || vp.x < -0.02f || vp.x > 1.02f || vp.y < -0.05f || vp.y > 1.05f) return false;
            Vector3 o = cam.transform.position;
            foreach (float h in seenHeights)
            {
                Vector3 p = transform.position + Vector3.up * h;
                Vector3 d = p - o;
                // ignore the last 0.5 m (window glass, its own colliders are on Ignore Raycast anyway)
                if (!Physics.Raycast(o, d.normalized, d.magnitude - 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        void Update()
        {
            if (gone || player == null) return;
            float dt = Time.deltaTime;
            Vector3 toP = player.position - transform.position; toP.y = 0f;
            float dist = toP.magnitude;
            if (dist > wakeRadius) return;
            bool seen = Seen();
            if (seen) { seenFor += dt; unseenFor = 0f; if (seenFor > 0.4f) seenOnce = true; }
            else { unseenFor += dt; seenFor = 0f; }

            switch (mode)
            {
                case Mode.Window:
                    if (seenOnce && unseenFor > 0.6f) Vanish(false);
                    break;
                case Mode.Watcher:
                    if (head != null && dist > 0.5f)
                    {
                        // the head follows you (body never moves)
                        Vector3 local = transform.InverseTransformDirection(toP.normalized);
                        float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -110f, 110f);
                        var want = headRest * Quaternion.Euler(0f, yaw, 0f);
                        head.localRotation = Quaternion.RotateTowards(head.localRotation, want, 40f * dt);
                    }
                    if (dist < vanishRadius && unseenFor > 0.5f) Vanish(true);
                    break;
                case Mode.Bench:
                    if (NBReadable.AnyOpen && dist < wakeRadius) readSeen = true;
                    if (readSeen && !NBReadable.AnyOpen && unseenFor > 0.3f) Vanish(false);
                    if (dist < vanishRadius && unseenFor > 0.5f) Vanish(true);
                    break;
                case Mode.Creep:
                    stepClock -= dt;
                    if (!seen && unseenFor > 0.5f && stepClock <= 0f)
                    {
                        if (dist < vanishRadius || stepsTaken >= maxSteps) { Vanish(true); break; }
                        Step(toP / Mathf.Max(0.01f, dist), Mathf.Min(stepLength, dist - vanishRadius * 0.6f));
                    }
                    break;
            }
        }

        void Step(Vector3 dir, float len)
        {
            stepsTaken++; stepClock = stepInterval;
            Vector3 p = transform.position + dir * Mathf.Max(0.3f, len);
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) p.y = hit.point.y;
            transform.position = p;
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            if (src != null && steps != null && steps.Length > 0) { src.pitch = Random.Range(1.05f, 1.2f); src.PlayOneShot(steps[Random.Range(0, steps.Length)], 0.6f); }
        }

        void Vanish(bool sting)
        {
            gone = true;
            if (sting && src != null && goneSting != null) { src.pitch = 1f; src.PlayOneShot(goneSting, 0.5f * NBStreetHooks.StingVolume); }
            foreach (var r in rends) if (r != null) r.forceRenderingOff = true;
            if (eyeLight != null) eyeLight.enabled = false;
            if (alsoHide != null) alsoHide.SetActive(false);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        }
    }
}
