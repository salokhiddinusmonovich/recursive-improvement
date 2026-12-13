using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// The courtyard hunt, mid-street. A warning is painted on a cracked window ("DERAZALARGA QARAMA"); the porch door
    /// creaks; a ZARYA-UY steps out of the dark entrance and comes for you for up to a minute.
    /// The rule (shown on screen): it stops dead while it stands in light — a street lamp's pool, a porch bulb, your
    /// torch beam — and in the dark it keeps coming, watched or not. Get to the lit square ahead (safeZ) and it gives up.
    /// Caught: a real death, back to the checkpoint just before the section.
    public class NBStreetHunter : MonoBehaviour
    {
        public NBStreetChaser unit;
        public Transform porch;                 // where it steps out (on the porch slab, facing the street)
        public Transform inside;                // just inside the entrance, in the dark
        public Transform checkpoint;            // the respawn point (≤ 30 s back)
        public float triggerZ = 100f, safeZ = 150f, huntTime = 55f;
        public float speedDark = 2.1f, catchRadius = 1.3f;
        public AudioSource src;
        public AudioClip creak, sting;

        NBStreetGame game; bool armed = true, hunting;
        readonly List<Light> lights = new List<Light>();
        public static string Stage = "";

        void Start()
        {
            game = NBStreetGame.Instance;
            if (unit != null) unit.SetVisible(false);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if ((l.type == LightType.Point || l.type == LightType.Spot) && l.range > 2.5f && l.GetComponentInParent<NBStreetChaser>() == null
                    && (l.GetComponentInParent<NBStreetLamp>() != null || l.name == "PorchBulb" || l.GetComponentInParent<NBPlayer>() != null))
                    lights.Add(l);        // street lamps, porch bulbs, your torch — not light spilling from windows
        }

        float PZ => game != null && game.player != null ? game.player.transform.position.z : 0f;

        void Update()
        {
            if (game == null || game.player == null || unit == null) return;
            if (armed && !hunting && PZ > triggerZ - 6f && PZ < safeZ && (game.State == NBStreetGame.Phase.Walk || game.State == NBStreetGame.Phase.Stalk))
            {
                armed = false;
                StartCoroutine(Hunt());
            }
        }

        /// Is this point in light right now? (lamp pools, porch bulbs, the player's torch cone)
        public bool Lit(Vector3 p)
        {
            Vector3 c = p + Vector3.up * 1.2f;
            foreach (var l in lights)
            {
                if (l == null || !l.enabled || !l.gameObject.activeInHierarchy || l.intensity < 0.4f) continue;
                Vector3 d = c - l.transform.position;
                float reach = l.range * (l.type == LightType.Spot ? 0.8f : 0.5f) * Mathf.Clamp01(l.intensity / 3f + 0.4f);
                if (d.magnitude > reach) continue;
                if (l.type == LightType.Spot && Vector3.Angle(l.transform.forward, d) > l.spotAngle * 0.5f) continue;
                if (Physics.Linecast(l.transform.position, c, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            return false;
        }

        static Vector3 Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }

        void SetStage(string s) { Stage = s; Debug.Log("NB hunter: " + s); }

        IEnumerator Hunt()
        {
            var p = game.player;
            NBStreetGame.Checkpoint("street_courtyard");
            // the telegraph: the porch door creaks open in the dark
            SetStage("creak");
            if (src != null && creak != null) src.PlayOneShot(creak, 0.9f);
            yield return new WaitForSeconds(1.6f);
            hunting = true; NBStreetGame.ThreatActive = true;
            unit.SetVisible(true);
            unit.transform.SetPositionAndRotation(inside.position, inside.rotation);
            unit.Play("Run", 0.5f, 0.2f);
            // it steps out onto the porch
            for (float t = 0; t < 1.2f; t += Time.deltaTime)
            {
                unit.transform.position = Vector3.Lerp(inside.position, porch.position, t / 1.2f);
                yield return null;
            }
            game.ShowObjective("Yorug' joyga qoch!", "U faqat yorug'likda to'xtaydi. Qorong'ida u keladi.", 7f);
            SetStage("hunt");
            bool stung = false;
            float t0 = Time.time;
            while (true)
            {
                float dt = Time.deltaTime;
                Vector3 pos = unit.transform.position, pp = p.transform.position;
                Vector3 to = pp - pos; to.y = 0f;
                bool lit = Lit(pos);
                if (lit)
                {
                    unit.Play("Run", 0f, 0.05f, false);          // dead still, mid-stride
                    if (!stung && to.magnitude < 14f && unit.SeenBy(p.cam)) { stung = true; if (sting != null && src != null && NBStreetHooks.CanSting()) { NBStreetHooks.MarkSting(); src.PlayOneShot(sting, NBStreetHooks.StingVolume * 0.7f); } }
                }
                else
                {
                    float spd = speedDark * (to.magnitude > 25f ? 1.35f : 1f);   // it doesn't lose you
                    unit.Play("Run", 0.55f * spd / speedDark, 0.15f, false);
                    Vector3 fwd = Vector3.RotateTowards(unit.transform.forward, to.normalized, dt * 5f, 0f);
                    Vector3 np = pos + fwd * spd * dt; np.y = Mathf.Lerp(pos.y, Ground(np).y, dt * 12f);
                    unit.transform.SetPositionAndRotation(np, Quaternion.LookRotation(new Vector3(fwd.x, 0, fwd.z), Vector3.up));
                }
                if (to.magnitude < catchRadius)
                {
                    SetStage("caught");
                    hunting = false; NBStreetGame.ThreatActive = false;
                    yield return game.ChaseDeath(unit.head != null ? unit.head : unit.transform);
                    unit.SetVisible(false);
                    if (checkpoint != null) p.Teleport(checkpoint.position, checkpoint.eulerAngles.y, 0f);
                    p.InputLocked = false; p.MoveLocked = false;
                    for (float t = 0; t < 1.2f; t += Time.deltaTime) { game.Fade = 1f - t / 1.2f; yield return null; }
                    game.Fade = 0f;
                    armed = true;               // walk on and it comes again
                    yield break;
                }
                if (PZ > safeZ || Time.time - t0 > huntTime)
                {
                    // it gives up: stops, stands in the dark a moment, gone the next time you look away
                    SetStage("lost");
                    hunting = false; NBStreetGame.ThreatActive = false;
                    unit.Play("Idle", 1f, 0.3f);
                    for (float t = 0; t < 12f && unit.SeenBy(p.cam); t += Time.deltaTime) yield return null;
                    unit.SetVisible(false);
                    yield break;
                }
                yield return null;
            }
        }
    }
}
