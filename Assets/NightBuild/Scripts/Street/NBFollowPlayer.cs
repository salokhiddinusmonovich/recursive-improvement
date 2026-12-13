using UnityEngine;

namespace NightBuild
{
    /// Keeps a particle emitter around the player (ash motes, blowing leaves).
    public class NBFollowPlayer : MonoBehaviour
    {
        public Vector3 offset;
        Transform player;
        void Start() { var p = FindFirstObjectByType<NBPlayer>(); if (p != null) player = p.transform; }
        void LateUpdate() { if (player != null) transform.position = player.position + offset; }
    }
}
