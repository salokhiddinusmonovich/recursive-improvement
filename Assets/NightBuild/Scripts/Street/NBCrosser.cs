using UnityEngine;

namespace NightBuild
{
    /// Something crosses far away in the fog once (a stray dog silhouette, rats under a dumpster) when the player
    /// reaches triggerZ, moving from A to B, then disappears.
    public class NBCrosser : MonoBehaviour
    {
        public Vector3 from, to;
        public float speed = 3f, triggerZ = 60f, bob = 0.04f, bobRate = 9f;
        public AudioClip sound; public float soundVolume = 0.6f;
        Transform player; bool going, done; float k;
        Renderer[] rends;

        void Start()
        {
            var p = FindFirstObjectByType<NBPlayer>(); if (p != null) player = p.transform;
            rends = GetComponentsInChildren<Renderer>(true);
            foreach (var r in rends) r.enabled = false;
        }

        void Update()
        {
            if (done || player == null) return;
            if (!going)
            {
                if (player.position.z < triggerZ) return;
                going = true; transform.position = from; transform.rotation = Quaternion.LookRotation(to - from);
                foreach (var r in rends) r.enabled = true;
                if (sound != null) AudioSource.PlayClipAtPoint(sound, from, soundVolume);
            }
            float len = Vector3.Distance(from, to);
            k += speed * Time.deltaTime / Mathf.Max(0.1f, len);
            Vector3 p = Vector3.Lerp(from, to, k);
            p.y += Mathf.Abs(Mathf.Sin(Time.time * bobRate)) * bob;
            transform.position = p;
            if (k >= 1f) { done = true; foreach (var r in rends) r.enabled = false; }
        }
    }
}
