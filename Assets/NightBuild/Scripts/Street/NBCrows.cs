using UnityEngine;

namespace NightBuild
{
    /// Crows perched on a wire or roof: they take off in a flock when the player comes close, flap away and vanish.
    public class NBCrows : MonoBehaviour
    {
        public float radius = 11f;
        public AudioClip caw, wings;
        Transform player; bool flying; float t;
        Transform[] birds; Vector3[] dir; Transform[][] wingT;
        AudioSource src;

        void Start()
        {
            var p = FindFirstObjectByType<NBPlayer>(); if (p != null) player = p.transform;
            int n = transform.childCount;
            birds = new Transform[n]; dir = new Vector3[n]; wingT = new Transform[n][];
            for (int i = 0; i < n; i++)
            {
                birds[i] = transform.GetChild(i);
                dir[i] = (new Vector3(Random.Range(-1f, 1f), Random.Range(0.5f, 0.9f), Random.Range(0.3f, 1.2f))).normalized;
                wingT[i] = new[] { birds[i].Find("WingL"), birds[i].Find("WingR") };
            }
            src = gameObject.AddComponent<AudioSource>(); src.spatialBlend = 1f; src.minDistance = 3f; src.maxDistance = 60f; src.playOnAwake = false; src.dopplerLevel = 0f;
        }

        void Update()
        {
            if (player == null || birds == null) return;
            if (!flying)
            {
                // idle: a head bob now and then
                for (int i = 0; i < birds.Length; i++) if (Random.value < 0.004f) birds[i].localRotation *= Quaternion.Euler(0, Random.Range(-40f, 40f), 0);
                Vector3 d = player.position - transform.position; d.y = 0;
                if (d.magnitude < radius) { flying = true; if (caw != null) src.PlayOneShot(caw, 0.8f); if (wings != null) src.PlayOneShot(wings, 0.7f); }
                return;
            }
            t += Time.deltaTime;
            for (int i = 0; i < birds.Length; i++)
            {
                var b = birds[i]; if (b == null) continue;
                float delay = i * 0.12f; if (t < delay) continue;
                float sp = Mathf.Min(9f, (t - delay) * 6f);
                b.position += dir[i] * sp * Time.deltaTime;
                b.rotation = Quaternion.Slerp(b.rotation, Quaternion.LookRotation(new Vector3(dir[i].x, 0.2f, dir[i].z)), Time.deltaTime * 4f);
                float f = Mathf.Sin((t - delay) * 22f + i) * 55f;
                if (wingT[i][0] != null) wingT[i][0].localRotation = Quaternion.Euler(0, 0, f);
                if (wingT[i][1] != null) wingT[i][1].localRotation = Quaternion.Euler(0, 0, -f);
            }
            if (t > 8f) gameObject.SetActive(false);
        }
    }
}
