using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// Finds the usable you're looking at and handles [E] (tap or hold).
    public class NBInteraction : MonoBehaviour
    {
        public static NBInteraction Instance { get; private set; }
        public NBUsable Target { get; private set; }
        public float HoldProgress { get; private set; }
        NBNightManager night;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        void Update()
        {
            Target = null;
            if (night == null || night.player == null || night.player.cam == null) return;
            if (!night.Running || night.TerminalOpen || night.CanUseLaptop() || NBNotes.Reading) { HoldProgress = 0f; return; }
            var cam = night.player.cam.transform;
            float best = 0f;
            foreach (var u in NBUsable.All)
            {
                if (!u.CanUse) continue;
                Vector3 d = u.transform.position - cam.position;
                float dist = d.magnitude;
                if (dist > u.range) continue;
                float dot = Vector3.Dot(cam.forward, d / Mathf.Max(0.001f, dist));
                if (dot < 0.82f) continue;
                float score = dot - dist * 0.1f;
                if (score > best) { best = score; Target = u; }
            }
            if (Target == null) { HoldProgress = 0f; return; }
            if (Target.holdSeconds <= 0f)
            {
                if (NBInputX.Pressed(NBAct.Interact)) { Target.onUse?.Invoke(); }
            }
            else if (NBInputX.Held(NBAct.Interact))
            {
                HoldProgress += Time.deltaTime / Target.holdSeconds;
                if (HoldProgress >= 1f) { HoldProgress = 0f; Target.onUse?.Invoke(); }
            }
            else HoldProgress = Mathf.MoveTowards(HoldProgress, 0f, Time.deltaTime * 2f);
        }
    }
}
