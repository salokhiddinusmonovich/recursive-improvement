using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// Anything the player can use with [E] (fuse box, door, notes, pickups).
    public class NBUsable : MonoBehaviour
    {
        public string prompt = "USE";
        public float range = 1.5f;
        public float holdSeconds;               // 0 = instant
        public System.Func<bool> canUse;
        public System.Func<string> promptFunc;
        public System.Action onUse;
        public string Prompt => promptFunc != null ? promptFunc() : prompt;
        public bool CanUse => isActiveAndEnabled && (canUse == null || canUse());

        public static readonly List<NBUsable> All = new List<NBUsable>();
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
    }
}
