using System;
using System.Reflection;
using UnityEngine;

namespace NightBuild
{
    /// Bridges the street to the main game's save and screamer systems (NBSave / NBScreamer live in the main project).
    /// Everything goes through reflection and falls back silently when those classes are not there, so the street
    /// scene still runs on its own.
    public static class NBStreetHooks
    {
        static Type saveT, screamT; static bool looked;
        static void Look()
        {
            if (looked) return; looked = true;
            saveT = Find("NightBuild.NBSave"); screamT = Find("NightBuild.NBScreamer");
        }
        static Type Find(string n)
        {
            var t = Type.GetType(n);
            if (t != null) return t;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { t = a.GetType(n); if (t != null) return t; }
            return null;
        }
        static object Call(Type t, string m, params object[] args)
        {
            if (t == null) return null;
            try
            {
                var mi = t.GetMethod(m, BindingFlags.Public | BindingFlags.Static);
                return mi != null ? mi.Invoke(null, mi.GetParameters().Length == 0 ? null : args) : null;
            }
            catch (Exception) { return null; }
        }

        /// Saves a street checkpoint (ids start with "street_").
        public static void Checkpoint(string id)
        {
            Look();
            Debug.Log("NB street: checkpoint " + id + (saveT != null ? "" : " (no NBSave, local only)"));
            LastCheckpoint = id;
            Call(saveT, "Checkpoint", id);
        }
        public static string LastCheckpoint { get; private set; } = "";

        // ---- stings: one shared cooldown with the main game's screamer, and its volume for streams ----
        static float localLast = -1e9f;
        public static float CooldownSeconds
        {
            get
            {
                Look();
                if (screamT != null)
                {
                    var f = screamT.GetField("CooldownSeconds", BindingFlags.Public | BindingFlags.Static);
                    if (f != null) try { return Convert.ToSingle(f.GetValue(null)); } catch (Exception) { }
                }
                return 210f;
            }
        }
        public static float StingVolume
        {
            get
            {
                Look();
                if (screamT != null)
                {
                    var f = screamT.GetField("StingVolume", BindingFlags.Public | BindingFlags.Static);
                    var p = f == null ? screamT.GetProperty("StingVolume", BindingFlags.Public | BindingFlags.Static) : null;
                    try { if (f != null) return Convert.ToSingle(f.GetValue(null)); if (p != null) return Convert.ToSingle(p.GetValue(null)); } catch (Exception) { }
                }
                return 0.7f;          // a stream-friendly level on its own
            }
        }
        public static bool CanSting()
        {
            Look();
            var r = Call(screamT, "CanSting");
            if (r is bool b) return b;
            return Time.realtimeSinceStartup - localLast >= CooldownSeconds;
        }
        public static void MarkSting()
        {
            Look();
            localLast = Time.realtimeSinceStartup;
            Call(screamT, "MarkSting");
        }
        /// Plays the street sting if the shared cooldown allows it. Returns whether it played.
        public static bool TrySting(float v = 1f)
        {
            var a = NBStreetAudio.Instance;
            if (a == null || !CanSting()) return false;
            MarkSting();
            a.Sting(v * StingVolume);
            return true;
        }
        /// A loud one-shot that is part of a scare (attack, door burst): scaled by the stream volume, never skipped.
        public static float Loud(float v) => v * Mathf.Lerp(0.75f, 1f, StingVolume);
    }
}
