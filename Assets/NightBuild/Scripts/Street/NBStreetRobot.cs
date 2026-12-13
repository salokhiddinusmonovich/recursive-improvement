using UnityEngine;
using UnityEngine.AI;

namespace NightBuild
{
    /// UNIT-7 on the street. It never moves while you look at it: it is moved by NBStreetGame between
    /// spots under the lamps while you blink or look away. It can also walk on the NavMesh for the last steps.
    public class NBStreetRobot : MonoBehaviour
    {
        public Transform eye;              // the camera-lens eye (its red light lives here)
        public Light eyeLight;
        public Transform head;             // for the camera yank
        public AudioSource voice;          // steps, servo, attack
        public AudioClip[] steps;
        public AudioClip servo;

        public bool Hidden { get; private set; }
        NavMeshAgent agent;
        NBRobotSkin skin;
        NBRobotBody body;
        float eyeBase, eyeBlinkT, stepT;
        bool walking;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            skin = GetComponent<NBRobotSkin>();
            body = GetComponent<NBRobotBody>();
            if (eyeLight != null) eyeBase = eyeLight.intensity;
            if (agent != null) { agent.enabled = false; }
            if (body != null && body.IsBuilt) body.ApplyPose(NBPose.Stand, 1f);
            eyeBlinkT = Random.Range(3f, 7f);
        }

        void Start() { Idle(); }

        public void Idle()
        {
            walking = false;
            if (agent != null && agent.enabled) { agent.isStopped = true; agent.enabled = false; }
            if (skin != null && !skin.PlayClip("Idle_Twitch", -1f, false, 0.35f, true, true)) skin.StopClip();
        }

        /// Puts it somewhere at once, facing a point (it's only ever done when nobody is looking).
        public void Place(Vector3 pos, Vector3 lookAt)
        {
            Show();
            if (agent != null && agent.enabled) agent.Warp(pos); else transform.position = pos;
            Vector3 d = lookAt - pos; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            Idle();
        }

        public void Hide()
        {
            Hidden = true;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
            if (eyeLight != null) eyeLight.enabled = false;
            if (agent != null && agent.enabled) agent.enabled = false;
        }

        public void Show()
        {
            if (!NBStreetGame.RobotsEnabled) return;        // this version: no robots on the street
            Hidden = false;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false;
            if (eyeLight != null) eyeLight.enabled = true;
        }

        /// Walks toward a point on the NavMesh (used for the last approach in the dark).
        public bool WalkTo(Vector3 target, float speed)
        {
            if (agent == null) return false;
            if (!agent.enabled)
            {
                if (!NavMesh.SamplePosition(transform.position, out var hit, 2f, NavMesh.AllAreas)) return false;
                agent.enabled = true; agent.Warp(hit.position);
            }
            agent.speed = speed; agent.isStopped = false;
            agent.SetDestination(target);
            if (!walking && skin != null) skin.PlayClip("Walk_Stalk", -1f, false, 1f, true, false);
            walking = true;
            return true;
        }

        public void Lunge()
        {
            walking = false;
            if (agent != null && agent.enabled) agent.enabled = false;
            if (skin != null) skin.PlayClip("Lunge_Scare", 0.9f);
            else StartCoroutine(LungeMove());
            if (eyeLight != null) eyeLight.intensity = eyeBase * 1.3f;   // no glare: a dark shape lunging
        }

        System.Collections.IEnumerator LungeMove()
        {
            // no rig: the whole body jerks forward and the head drops toward you
            Vector3 a = transform.position, f = transform.forward;
            Quaternion h0 = head != null ? head.localRotation : Quaternion.identity;
            for (float t = 0; t < 0.3f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.3f);
                transform.position = a + f * 0.55f * k + Vector3.up * 0.12f * Mathf.Sin(k * Mathf.PI);
                if (head != null) head.localRotation = h0 * Quaternion.Euler(18f * k, 0, 8f * k);
                yield return null;
            }
        }

        public void SnapHead()
        {
            if (skin != null) skin.PlayClip("Head_Snap180", 0.6f, true);
            if (voice != null && servo != null) voice.PlayOneShot(servo, 0.8f);
        }

        /// Is any part of it on screen and not hidden behind something solid?
        public bool SeenBy(Camera cam, float maxDist = 120f)
        {
            if (Hidden || cam == null) return false;
            Vector3 c = transform.position + Vector3.up * 1.2f;
            Vector3 vp = cam.WorldToViewportPoint(c);
            if (vp.z <= 0.1f || vp.z > maxDist) return false;
            if (vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.1f || vp.y > 1.1f) return false;
            // two rays (head, waist): seen if either reaches it
            Vector3 o = cam.transform.position;
            foreach (float h in new[] { 1.7f, 0.9f })
            {
                Vector3 p = transform.position + Vector3.up * h;
                if (!Physics.Linecast(o, p, ~(1 << 2), QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        void Update()
        {
            // the lens "blinks": a short dropout now and then
            if (eyeLight != null && !Hidden)
            {
                eyeBlinkT -= Time.deltaTime;
                if (eyeBlinkT < 0f)
                {
                    eyeLight.enabled = eyeBlinkT > -0.12f ? false : true;
                    if (eyeBlinkT < -0.12f) eyeBlinkT = Random.Range(4f, 9f);
                }
            }
            if (walking && agent != null && agent.enabled)
            {
                stepT -= Time.deltaTime * Mathf.Max(0.3f, agent.velocity.magnitude);
                if (stepT <= 0f && steps != null && steps.Length > 0 && voice != null)
                {
                    voice.pitch = Random.Range(0.85f, 1.05f);
                    voice.PlayOneShot(steps[Random.Range(0, steps.Length)], 0.9f);
                    stepT = 0.75f;
                }
            }
        }
    }
}
