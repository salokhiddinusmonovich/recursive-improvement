using UnityEngine;

namespace NightBuild
{
    /// Plays UNIT-7's voice lines (Resources/Voice/<lang>/<key>) through the robot,
    /// with filters that make it sound mechanical and wrong. Silent if a clip is missing.
    public class NBVoice : MonoBehaviour
    {
        /// The teaser recorder lays the voice lines in itself.
        public static bool Muted;
        public void StopAll() { if (src != null) src.Stop(); }
        AudioSource src;
        static float lastSpoken = -999f;

        void Awake()
        {
            src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0.85f;           // mostly 3D, so you hear where it is
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 1f;
            src.maxDistance = 18f;
            src.pitch = 1f; // clips are already processed (pitch, ring-mod, metal room)
            src.volume = 1f;
            var dist = gameObject.AddComponent<AudioDistortionFilter>();
            dist.distortionLevel = 0.08f;
            var chorus = gameObject.AddComponent<AudioChorusFilter>();
            chorus.dryMix = 0.9f; chorus.wetMix1 = 0.12f; chorus.wetMix2 = 0f; chorus.wetMix3 = 0f;
            chorus.delay = 12f; chorus.rate = 3.5f; chorus.depth = 0.15f;
            var rev = gameObject.AddComponent<AudioReverbFilter>();
            rev.reverbPreset = AudioReverbPreset.Room;
        }

        public static AudioClip Load(string key)
        {
            return Resources.Load<AudioClip>("Voice/" + NBLoc.Code + "/" + key);
        }

        /// Like the film, UNIT-7 speaks out loud only at a few key moments; everything else it types on the laptop.
        static readonly System.Collections.Generic.HashSet<string> SpokenKeys = new System.Collections.Generic.HashSet<string>
            { "r_wrongvoice", "m5_q", "m1_q", "m3_q", "r_213", "v_awake1", "v_awake2" };
        public static bool IsSpoken(string key) { return SpokenKeys.Contains(key) || key.StartsWith("av_"); }

        public bool Speak(string key, float awareness)
        {
            if (!IsSpoken(key)) { NBRobotTyper.Type(NBLoc.T(key)); return false; }
            var clip = Load(key);
            if (Muted) clip = null;
            if (clip == null) { Debug.Log("NB voice: no clip for " + NBLoc.Code + "/" + key); if (!Muted) NBRobotTyper.Type(NBLoc.T(key)); return false; }
            // like the film: after the opening it speaks rarely, at most one spoken line every 90 s
            var nm = NBNightManager.Instance;
            if (false && nm != null && !nm.InCutscene && Time.time - lastSpoken < 90f) { Debug.Log("NB voice: held back " + key); return false; }
            lastSpoken = Time.time;
            Debug.Log("NB voice: UNIT-7 says " + NBLoc.Code + "/" + key + " (" + clip.length.ToString("0.0") + "s)");
            Debug.Log($"NBVLINE t={Time.time:0.0} robot {key}");
            src.Stop();
            src.pitch = Mathf.Lerp(1f, 0.93f, awareness);   // gets a little deeper as it wakes up
            src.clip = clip; src.volume = NBMenu.VoiceVolume;
            src.Play();
            return true;
        }

        /// Any clip through the robot's speaker (filters on), e.g. his own voice coming out of it.
        public void PlayRaw(AudioClip c, float pitch = 1f) { if (c == null || Muted) return; src.Stop(); src.pitch = pitch; src.clip = c; src.volume = NBMenu.VoiceVolume; src.Play(); }

        public bool Speaking => src != null && src.isPlaying;
    }
}
