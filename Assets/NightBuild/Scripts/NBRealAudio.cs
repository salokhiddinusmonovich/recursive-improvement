using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Real recorded clips that replace the procedural NBAudio sounds.
    /// Files live in Assets/NightBuild/Resources/Audio/Core/nb_core_<method>_NN.ogg
    /// (and Resources/Audio/Interact/<name>_NN.ogg for interaction foley).
    /// Each call returns a random variant, never the same one twice in a row.
    /// Returns null when no file exists, so callers can fall back to procedural audio.
    public static class NBRealAudio
    {
        const int MaxVariants = 32;

        class Bank
        {
            public AudioClip[] clips;
            public int last = -1;
        }

        static readonly Dictionary<string, Bank> banks = new Dictionary<string, Bank>();

        /// Random recorded variant for an NBAudio method name ("KeyClick", "Servo", "Hum", ...).
        public static AudioClip Get(string method)
        {
            if (string.IsNullOrEmpty(method)) return null;
            string m = method.ToLowerInvariant();
            return Pick("core:" + m, "Audio/Core/nb_core_" + m + "_", null);
        }

        /// Random recorded variant of an interaction sound, e.g. "nb_ix_key_turn_unlock"
        /// loads Audio/Interact/nb_ix_key_turn_unlock_01.._NN. A full name that exists
        /// as a single file ("nb_ix_door_open" or "nb_ix_door_open_02") is returned as is.
        public static AudioClip Interact(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return Pick("ix:" + name, "Audio/Interact/" + name + "_", "Audio/Interact/" + name);
        }

        /// Plays an interaction take at a point (3D); false if there is no recording (caller keeps its fallback).
        public static bool PlayIx(string name, Vector3 at, float vol = 0.9f, float maxDist = 10f)
        {
            var c = Interact(name); if (c == null) return false;
            NBSoundtrack.Play3D(c, at, vol, Random.Range(0.97f, 1.03f), maxDist, 0.6f); return true;
        }

        /// First-person contact sound (Resources/Audio/FP/nb_fp_<name>_NN.ogg, zero pre-roll: fire on the contact frame).
        public static AudioClip FP(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return Pick("fp:" + name, "Audio/FP/" + name + "_", "Audio/FP/" + name);
        }

        /// Number of recorded variants available for a method (0 = procedural fallback).
        public static int Count(string method)
        {
            if (string.IsNullOrEmpty(method)) return 0;
            string m = method.ToLowerInvariant();
            return Load("core:" + m, "Audio/Core/nb_core_" + m + "_", null).clips.Length;
        }

        /// Drop the cache (e.g. after unloading resources).
        public static void Clear() { banks.Clear(); }

        static AudioClip Pick(string key, string prefix, string exact)
        {
            var bank = Load(key, prefix, exact);
            int n = bank.clips.Length;
            if (n == 0) return null;
            if (n == 1) { bank.last = 0; return bank.clips[0]; }
            int i = Random.Range(0, n - 1);   // n-1 choices: skip the last one played
            if (bank.last >= 0 && i >= bank.last) i++;
            bank.last = i;
            return bank.clips[i];
        }

        static Bank Load(string key, string prefix, string exact)
        {
            Bank bank;
            if (banks.TryGetValue(key, out bank)) return bank;
            var list = new List<AudioClip>();
            int misses = 0;
            for (int i = 1; i <= MaxVariants && misses < 2; i++)   // tolerate one gap in the numbering
            {
                var c = Resources.Load<AudioClip>(prefix + i.ToString("00"));
                if (c != null) { list.Add(c); misses = 0; }
                else misses++;
            }
            if (list.Count == 0 && exact != null)
            {
                var c = Resources.Load<AudioClip>(exact);
                if (c != null) list.Add(c);
            }
            bank = new Bank { clips = list.ToArray() };
            banks[key] = bank;
            return bank;
        }
    }
}
