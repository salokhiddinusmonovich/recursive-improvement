using UnityEngine;

namespace NightBuild
{
    /// Plays UNIT-7's voice lines (Resources/Voice/<lang>/<key>) through the robot,
    /// with filters that make it sound mechanical and wrong. Silent if a clip is missing.
    public class NBVoice : MonoBehaviour
    {
        AudioSource src;

        void Awake()
        {
            src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0.85f;           // mostly 3D, so you hear where it is
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 1f;
            src.maxDistance = 18f;
            src.pitch = 0.9f;
            src.volume = 1f;
            var dist = gameObject.AddComponent<AudioDistortionFilter>();
            dist.distortionLevel = 0.35f;
            var chorus = gameObject.AddComponent<AudioChorusFilter>();
            chorus.dryMix = 0.7f; chorus.wetMix1 = 0.35f; chorus.wetMix2 = 0f; chorus.wetMix3 = 0f;
            chorus.delay = 12f; chorus.rate = 3.5f; chorus.depth = 0.15f;
            var rev = gameObject.AddComponent<AudioReverbFilter>();
            rev.reverbPreset = AudioReverbPreset.Room;
        }

        public static AudioClip Load(string key)
        {
            return Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/" + key);
        }

        public bool Speak(string key, float awareness)
        {
            var clip = Load(key);
            if (clip == null) return false;
            src.Stop();
            src.pitch = Mathf.Lerp(0.95f, 0.8f, awareness);   // gets deeper as it wakes up
            src.clip = clip;
            src.Play();
            return true;
        }

        public bool Speaking => src != null && src.isPlaying;
    }
}
