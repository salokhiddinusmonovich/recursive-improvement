using UnityEngine;

namespace NightBuild
{
    /// A CCTV camera head that turns to follow the player (yaw, a little pitch), its red LED steady.
    public class NBTrackPlayer : MonoBehaviour
    {
        public float speed = 1.5f, range = 30f;
        Transform player; Quaternion rest;
        void Start() { var p = FindFirstObjectByType<NBPlayer>(); if (p != null) player = p.transform; rest = transform.rotation; }
        void Update()
        {
            if (player == null) return;
            Vector3 d = player.position + Vector3.up * 1.4f - transform.position;
            Quaternion want = d.magnitude < range ? Quaternion.LookRotation(d) : rest;
            transform.rotation = Quaternion.Slerp(transform.rotation, want, Time.deltaTime * speed);
        }
    }
}
