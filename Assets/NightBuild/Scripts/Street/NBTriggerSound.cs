using UnityEngine;

namespace NightBuild
{
    /// Plays a 3D one-shot here once, when the player passes a line along the street (world z), e.g. a window breaking
    /// somewhere ahead in the fog.
    public class NBTriggerSound : MonoBehaviour
    {
        public AudioClip clip;
        public float triggerZ = 100f;
        public float volume = 0.8f, minDistance = 6f, maxDistance = 90f;
        bool done;

        void Update()
        {
            if (done || clip == null) return;
            var g = NBStreetGame.Instance;
            var p = g != null ? g.player : null;
            if (p == null || p.transform.position.z < triggerZ) return;
            done = true;
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.spatialBlend = 1f; a.minDistance = minDistance; a.maxDistance = maxDistance; a.rolloffMode = AudioRolloffMode.Linear; a.volume = volume; a.Play();
        }
    }
}
