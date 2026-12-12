using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Short scripted first-person moments where the camera, the engineer's hands and his voice react together:
    /// the flashlight dying in your hand, a noise behind you, a glance over the shoulder while typing.
    /// The director starts them; each takes control for a few seconds and gives it back.
    public class NBMoments : MonoBehaviour
    {
        public static NBMoments Instance { get; private set; }
        public bool Busy { get; private set; }

        NBNightManager night;
        Transform look;

        void Awake() { Instance = this; look = new GameObject("MomentLook").transform; }

        bool Ready()
        {
            night = NBNightManager.Instance;
            if (night == null || Busy || !night.Running || night.InCutscene || night.TerminalOpen || NBHiding.Hidden) return false;
            if (night.robot == null || night.robot.Attacking || night.player == null || night.player.InputLocked) return false;
            return NBEngineer.Instance != null;
        }

        static float Say(string key) { return NBThoughts.Instance != null ? NBThoughts.Instance.SayNow(key) : 1.5f; }

        void Focus(Vector3 p, float speed) { look.position = p; night.player.FocusOn(look, speed); }

        IEnumerator Wait(float s) { for (float t = 0; t < s; t += Time.deltaTime) yield return null; }

        void Release(NBEngineer eng)
        {
            var p = night.player;
            p.ClearFocus(); p.InputLocked = false; p.Roll = 0f; p.Lean = 0f;
            eng.Arms = NBEngineer.ArmPose.Auto; eng.Tremble = 0f; eng.Tapping = false;
            if (NBFlashlight.Instance != null) NBFlashlight.Instance.Override = -1f;
            Busy = false;
        }

        // ---------------- the flashlight shorts out ----------------
        public IEnumerator TorchShort() { return Ready() && NBFlashlight.Instance != null && NBFlashlight.Instance.On ? TorchShortRun(false) : null; }

        public IEnumerator TorchShortRun(bool teaser)
        {
            Busy = true; night = NBNightManager.Instance;
            var fl = NBFlashlight.Instance; var eng = NBEngineer.Instance; var p = night.player; var robot = night.robot;
            var cam = p.cam.transform;
            p.InputLocked = true;
            // it stutters...
            float[] seq = { 1f, 0.1f, 0.9f, 0f, 0.6f, 0.05f, 0.3f, 0f };
            foreach (var v in seq) { fl.Override = v; if (v < 0.2f) fl.PlayClick(0.35f); yield return Wait(Random.Range(0.05f, 0.13f)); }
            fl.Override = 0f;
            NBStingers.Instance.Ui(NBStingers.Instance.sparks, 0.35f);
            night.Spike(0.3f);
            // ...look down at it, bring it up, shake it
            Vector3 flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            Vector3 down = cam.position + flat * 0.32f - Vector3.up * 0.2f;
            Focus(down, 4.5f);
            eng.Arms = NBEngineer.ArmPose.Inspect; eng.Tremble = 0.8f;
            p.Roll = 0f;
            yield return Wait(0.35f);
            float line = Say("p_torch1");
            if (NBStingers.Instance.breathIn != null) NBStingers.Instance.Ui(NBStingers.Instance.breathIn, 0.5f);
            yield return Wait(0.45f);
            eng.Tapping = true;
            // while it's dark, it moves
            bool moved = false;
            for (float t = 0; t < 2.2f; t += Time.deltaTime)
            {
                // each smack: a click and a half-second of life
                float ph = Mathf.Repeat(Time.time * 6.5f / Mathf.PI, 1f);
                if (ph < 0.08f && Random.value < 0.25f) { fl.PlayClick(0.5f); fl.Override = Random.Range(0.15f, 0.5f); }
                else if (fl.Override > 0f) fl.Override = Mathf.MoveTowards(fl.Override, 0f, Time.deltaTime * 4f);
                if (!moved && t > 0.9f)
                {
                    moved = true;
                    if (robot.PoseIndex > 0 && !robot.AtLastPoint) robot.ForceAdvance();
                    else { robot.Scripted = true; StartCoroutine(robot.TurnHeadTo(cam.position, 0.15f)); }
                    robot.PlayServo(0.35f);
                }
                yield return null;
            }
            eng.Tapping = false;
            // it catches
            fl.PlayClick(0.9f);
            fl.Override = 1f;
            eng.Arms = NBEngineer.ArmPose.Flashlight;
            yield return Wait(0.25f);
            Focus(robot.HeadPos, 3.2f);
            yield return Wait(0.9f);
            night.Spike(0.65f);
            if (eng != null) eng.Flinch(0.8f);
            Say("p_torch2");
            yield return Wait(1.6f);
            if (robot.PoseIndex == 0) robot.Scripted = false;
            Release(eng);
        }

        // ---------------- a noise behind you ----------------
        public IEnumerator NoiseBehind() { return Ready() && !night.robot.IsSeenByPlayer() ? NoiseBehindRun() : null; }

        public IEnumerator NoiseBehindRun()
        {
            Busy = true; night = NBNightManager.Instance;
            var eng = NBEngineer.Instance; var p = night.player; var cam = p.cam.transform;
            p.InputLocked = true;
            Vector3 flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            Vector3 behind = cam.position - flat * 3f + Vector3.Cross(Vector3.up, flat) * 0.8f - Vector3.up * 0.3f;
            NBStingers.At(NBStingers.Instance.clank, behind, 1f, 14f);
            night.Spike(0.35f);
            yield return Wait(0.35f);
            // freeze, breath held
            eng.Tremble = 0.6f;
            if (NBStingers.Instance.breathIn != null) NBStingers.Instance.Ui(NBStingers.Instance.breathIn, 0.6f);
            Say("p_turn");
            yield return Wait(0.6f);
            // turn, slowly, hands coming up
            eng.Arms = NBFlashlight.Instance != null && NBFlashlight.Instance.On ? NBEngineer.ArmPose.Flashlight : NBEngineer.ArmPose.Guard;
            Focus(behind, 1.25f);
            for (float t = 0; t < 2.4f; t += Time.deltaTime) { p.Roll = Mathf.Sin(t / 2.4f * Mathf.PI) * -3f; yield return null; }
            yield return Wait(0.6f);
            if (NBStingers.Instance.breathOut != null) NBStingers.Instance.Ui(NBStingers.Instance.breathOut, 0.6f);
            Say("p_turn2");
            eng.Tremble = 0.25f;
            yield return Wait(2.2f);
            Release(eng);
        }
    }
}
