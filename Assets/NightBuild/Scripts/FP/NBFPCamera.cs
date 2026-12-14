using UnityEngine;

namespace NightBuild
{
    /// First-person camera motion layer: head bob, breathing, landing, step smoothing, lean, inertia, fear, shake.
    /// NBPlayer still owns aim (1:1 mouse), position, eye height, FOV and cutscene shots. Each frame it hands this
    /// rig the clean eye pose and the rig adds the body's motion on top (additive, frame-rate independent).
    /// Spec: reference/EYE_CAMERA_GUIDE.md part 2 + reference/FP_ANIMATION_GUIDE.md 2.4.
    ///  - aim is sacred: no smoothing or lag on the mouse, all life is additive on top
    ///  - bob phase comes from DISTANCE walked (one dip per footfall), small (walk 1.2 cm), then the view is
    ///    re-aimed at a point 15 m ahead (eye stabilisation), so the world doesn't wobble
    ///  - shake = trauma^2 with smooth Perlin noise, rotation only; very little roll anywhere
    ///  - lean never goes through walls; everything scales with the settings (0 = perfectly steady)
    [DefaultExecutionOrder(50)]
    public class NBFPCamera : MonoBehaviour
    {
        public static NBFPCamera Instance { get; private set; }

        /// Settings: camera motion (bob, sway, tilt, breathing, tremor) and screen shake, 0..1.
        /// NBPlayer.BobOn / ShakeOn still work as on/off switches on top of these.
        public static float MotionScale = 1f, ShakeScale = 1f;

        // ---- tuning (metres / degrees), guide table 2.2 ----
        public float walkV = 0.012f, walkH = 0.008f, walkR = 0.30f;
        public float runV = 0.025f, runH = 0.015f, runR = 0.70f;
        public float crouchV = 0.005f, crouchH = 0.004f, crouchR = 0.15f;
        public float leanDist = 0.40f, leanDistCrouch = 0.30f, leanRollDeg = 10f;
        public float shakeYaw = 2.5f, shakePitch = 2.5f, shakeRoll = 3f;

        /// Phase of the stride in steps (integer = a foot hits the ground). Hands and foley can sync to it.
        public float StepPhase => phase;
        /// 0..1 how much walk bob is showing.
        public float BobWeight => bobW;
        /// Camera-local position offset of the body motion this frame (the hands follow part of it).
        public Vector3 MotionOffset { get; private set; }
        /// Smoothed look rate (deg/s): x = yaw, y = pitch. The FP hands lag against it.
        public Vector2 LookRate => lookRate;
        /// Short pitch kick in degrees (effort, impacts). Rotation only, returns by itself.
        public void Kick(float pitchDeg) { kickP.Kick(pitchDeg * 18f); }

        /// Action body language (from the mocap clips and "inspect looks"): an additive head offset (camera space,
        /// metres) and a glance (pitch/yaw degrees). Purely additive on top of the player's own aim, clamped small,
        /// eased by a spring, and zeroed by the action when it ends: the camera is never locked or turned for you.
        public static Vector3 ActOffset; public static float ActPitch, ActYaw;
        Vector3 actPos, actPosV; Vector2 actRot, actRotV;
        public static void ClearAct() { ActOffset = Vector3.zero; ActPitch = ActYaw = 0f; }
        /// 0..1 how far the lean is out right now (signed).
        public float LeanNow => leanEff;

        NBPlayer player; CharacterController cc;
        float phase, bobW, lastYaw, lastPitch, stepLenNow = 0.7f; Vector2 lookRate;
        Vector3 lastFeet; bool haveLast;
        float stepOffset;
        float airTime, airVel; bool wasGrounded = true, wasCrouch;
        Damped landY, landP, kickP, weightZ, turnRoll;
        Vector3 velLocal, accLocal; float strafeTilt;
        float leanEff, leanVel;
        float clock, breathPhase, breathRate = 13f, holdT;

        struct Damped
        {
            public float x, v;
            public void Kick(float dv) { v += dv; }
            public float Step(float target, float dt, float freq, float zeta)
            {
                float w = 2f * Mathf.PI * freq;
                int n = Mathf.Clamp(Mathf.CeilToInt(dt / 0.004f), 1, 20);   // substeps: stable at any fps
                float h = dt / n;
                for (int i = 0; i < n; i++) { v += (-w * w * (x - target) - 2f * zeta * w * v) * h; x += v * h; }
                return x;
            }
            public void Reset() { x = v = 0f; }
        }

        /// Critically damped spring, solved exactly: stable at any frame rate (fp3: the explicit 5 Hz lean spring blew up to NaN at 30 fps).
        public static void Crit(ref float x, ref float v, float target, float w, float dt)
        {
            if (float.IsNaN(x) || float.IsNaN(v) || float.IsInfinity(x) || float.IsInfinity(v)) { x = target; v = 0f; return; }
            float c1 = x - target, c2 = v + w * c1, e = Mathf.Exp(-w * dt);
            x = target + (c1 + c2 * dt) * e;
            v = (c2 - w * (c1 + c2 * dt)) * e;
        }
        static bool Finite(Vector3 a) => !(float.IsNaN(a.x) || float.IsNaN(a.y) || float.IsNaN(a.z) || float.IsInfinity(a.x) || float.IsInfinity(a.y) || float.IsInfinity(a.z));

        static float Damp(float a, float b, float halfLife, float dt) => b + (a - b) * Mathf.Pow(2f, -dt / Mathf.Max(1e-4f, halfLife));
        static float Noise(float t, float seed) => (Mathf.PerlinNoise(t, seed) - 0.5f) * 2f;
        static float Layered(float t, float seed) => Noise(t * 0.3f, seed) * 0.5f + Noise(t * 1.2f, seed + 17f) * 0.33f + Noise(t * 3.5f, seed + 41f) * 0.17f;

        void Awake()
        {
            Instance = this;
            player = GetComponent<NBPlayer>();
            cc = GetComponent<CharacterController>();
            if (GetComponent<NBFPHands>() == null) gameObject.AddComponent<NBFPHands>();   // authored FP hands live on the player too
        }

        /// Forget all motion history (teleports, hard cuts).
        public void ResetMotion()
        {
            leanEff = leanVel = 0f; actPos = actPosV = Vector3.zero; actRot = actRotV = Vector2.zero;
            stepOffset = 0f; landY.Reset(); landP.Reset(); kickP.Reset(); weightZ.Reset(); turnRoll.Reset();
            bobW = 0f; haveLast = false; velLocal = accLocal = Vector3.zero; lookRate = Vector2.zero;
            airTime = 0f; wasGrounded = true; strafeTilt = 0f;
        }

        /// Called by NBPlayer once per frame after it has worked out the clean eye pose.
        /// basePos: camera local position without motion; pitch/roll: degrees; lean: -1..1 (Q/E); shake: 0..1 trauma.
        public void Apply(Transform cam, Vector3 basePos, float pitch, float roll, float lean, float shake, float dt)
        {
            if (cam == null) return;
            // salokh 12-14: "the cover shakes on launch". The main menu films the hero corner through the player camera,
            // so this whole motion layer (breath, tremor, landing kicks from the per-frame backdrop teleports, trauma)
            // ran on the title screen. Before Play the shot is steady; NBMenu keeps only its slow drift.
            var nmMenu = NBNightManager.Instance;
            if (nmMenu != null && nmMenu.State == NBNightManager.GameState.Intro && !nmMenu.InCutscene)
            {
                ResetMotion(); haveLast = false;
                cam.localPosition = basePos;
                cam.localRotation = Quaternion.Euler(pitch, 0f, roll);
                return;
            }
            dt = Mathf.Clamp(dt, 1e-4f, 0.1f);
            clock += dt;
            if (player == null) player = GetComponent<NBPlayer>();
            if (cc == null) cc = GetComponent<CharacterController>();
            bool ccOn = cc != null && cc.enabled;
            bool grounded = ccOn && cc.isGrounded;
            bool crouch = player != null && player.Crouching;
            Vector3 feet = transform.position;
            float motion = (NBPlayer.BobOn ? 1f : 0f) * Mathf.Clamp01(MotionScale);
            float fear = NBNightManager.Instance != null ? NBNightManager.Instance.Fear : 0f;

            if (haveLast && (feet - lastFeet).sqrMagnitude > 1.0f) ResetMotion();   // teleport / cut: snap

            // ---- body-space velocity and smoothed acceleration ----
            Vector3 v = ccOn ? cc.velocity : Vector3.zero;
            Vector3 vl = transform.InverseTransformDirection(new Vector3(v.x, 0f, v.z));
            Vector3 acc = (vl - velLocal) / dt; velLocal = vl;
            accLocal = Vector3.Lerp(accLocal, Vector3.ClampMagnitude(acc, 15f), 1f - Mathf.Exp(-dt * 8f));
            float speed = vl.magnitude;
            float runK = Mathf.Clamp01((speed - 2.1f) / 2.0f);

            // ---- stairs: the controller pops up a step in one frame; the eye glides instead ----
            if (haveLast && grounded && wasGrounded)
            {
                float dy = feet.y - lastFeet.y;
                if (Mathf.Abs(dy) > 0.015f && Mathf.Abs(dy) < 0.5f) stepOffset -= dy;
            }
            stepOffset = Mathf.Clamp(Damp(stepOffset, 0f, 0.06f, dt), -0.45f, 0.45f);
            lastFeet = feet; haveLast = true;

            // ---- jump and landing (guide 2.4) ----
            if (!grounded) { airTime += dt; airVel = Mathf.Min(airVel, v.y); }
            float fallDip = 0f;
            if (grounded && !wasGrounded && airTime > 0.12f)
            {
                float fall = Mathf.Clamp(-airVel, 0f, 14f);
                float dip = Mathf.Clamp(fall * 0.012f, 0.01f, 0.10f);
                landY.Kick(-dip * 26f);                                    // peak ~= dip for f 3 Hz, z 0.7
                landP.Kick(Mathf.Clamp(fall * 0.4f, 0.5f, 3f) * 26f);
                fallDip = fall;
            }
            if (fallDip > 4f && player != null) player.Shake(Mathf.Clamp01(0.1f + (fallDip - 4f) * 0.04f));
            if (grounded) { airTime = 0f; airVel = 0f; }
            if (!grounded && wasGrounded && v.y > 1.5f) landY.Kick(0.25f);     // take-off: a small lift
            if (wasCrouch != crouch && ccOn) landP.Kick(crouch ? 10f : -6f);     // crouch: one small nod
            wasCrouch = crouch;
            wasGrounded = grounded || !ccOn;
            float ly = landY.Step(0f, dt, 3f, 0.7f), lp = landP.Step(0f, dt, 3f, 0.7f), kp = kickP.Step(0f, dt, 4f, 0.75f);

            // ---- walk bob: phase from distance, one dip per footfall ----
            float stepLen = crouch ? 0.50f : Mathf.Lerp(0.70f, 0.95f, runK);
            if (fear > 0.6f && Mathf.Repeat(phase, 1f) < 0.02f) stepLenNow = stepLen * Random.Range(0.92f, 1.08f);   // scared: irregular
            else if (fear <= 0.6f) stepLenNow = stepLen;
            if (grounded) phase += speed * dt / Mathf.Max(0.3f, stepLenNow);
            float wantW = grounded ? Mathf.Clamp01((speed - 0.15f) / 0.8f) : 0f;
            bobW = Damp(bobW, wantW, wantW > bobW ? 0.07f : 0.08f, dt);
            float scared = Mathf.Clamp01((fear - 0.6f) / 0.4f);
            float aV = (crouch ? crouchV : Mathf.Lerp(walkV, runV, runK)) * (1f + scared * 0.25f);
            float aH = (crouch ? crouchH : Mathf.Lerp(walkH, runH, runK)) * (1f + scared * 0.25f);
            float aR = (crouch ? crouchR : Mathf.Lerp(walkR, runR, runK)) * (1f + scared * 0.3f);
            float k = bobW * motion;
            float vert = -aV * Mathf.Pow(1f - Mathf.Abs(Mathf.Cos(Mathf.PI * phase)), 0.8f);
            float lat = aH * Mathf.Sin(Mathf.PI * phase);
            float bobRoll = aR * Mathf.Sin(Mathf.PI * phase) * k;
            Vector3 bob = new Vector3(lat, vert + aV * 0.5f, 0f) * k;      // centred so standing still = no offset

            // ---- inertia / weight (secondary motion only, never on aim) ----
            float yaw = player != null ? player.Yaw : 0f;
            Vector2 rate = new Vector2(Mathf.DeltaAngle(lastYaw, yaw), Mathf.DeltaAngle(lastPitch, pitch)) / dt;
            if (Mathf.Abs(rate.x) > 1500f || Mathf.Abs(rate.y) > 1500f) rate = Vector2.zero;   // a cut, not a flick
            lookRate = Vector2.Lerp(lookRate, rate, 1f - Mathf.Exp(-dt * 12f));
            lastYaw = yaw; lastPitch = pitch;
            float tr = turnRoll.Step(Mathf.Clamp(-lookRate.x * 0.004f, -1.2f, 1.2f) * (1f + scared * 0.3f), dt, 3f, 0.8f);
            float strafeMax = Mathf.Lerp(0.8f, 1.5f, runK);
            strafeTilt = Damp(strafeTilt, Mathf.Clamp(-vl.x / Mathf.Max(1f, speed), -1f, 1f) * strafeMax * Mathf.Clamp01(Mathf.Abs(vl.x) / 1.2f), 0.10f, dt);
            float wz = weightZ.Step(Mathf.Clamp(-accLocal.z * 0.004f, -0.025f, 0.025f), dt, 2.5f, 0.55f);
            float lookLagX = Mathf.Clamp(-lookRate.x * 0.00005f, -0.01f, 0.01f);
            float stopNod = Mathf.Clamp(-accLocal.z * 0.06f, -0.6f, 0.6f);

            // ---- breathing (guide 2.3): calm 13/min, tense 22/min, after sprint 36 -> 14 ----
            float stam = player != null ? player.Stamina : 1f;
            float wantRate = Mathf.Lerp(13f, 22f, fear) + (1f - stam) * 22f;
            breathRate = wantRate > breathRate ? Damp(breathRate, wantRate, 0.5f, dt) : Damp(breathRate, wantRate, 3.5f, dt);
            bool holding = NBInstGame.Instance != null && NBInstGame.Instance.HoldingBreath;
            holdT = holding ? holdT + dt : 0f;
            if (!holding) breathPhase += dt * breathRate / 60f;
            float ph = Mathf.Repeat(breathPhase, 1f);
            float br = ph < 0.4f ? -Mathf.Cos(ph / 0.4f * Mathf.PI) : Mathf.Cos((ph - 0.4f) / 0.6f * Mathf.PI);   // inhale 40 %, exhale 60 %
            float exertion = Mathf.Clamp01((1f - stam) * 1.4f);
            float brY = br * Mathf.Lerp(Mathf.Lerp(0.003f, 0.005f, fear), 0.010f, exertion) * (holding ? 0f : 1f);
            float brP = br * Mathf.Lerp(Mathf.Lerp(0.10f, 0.18f, fear), 0.40f, exertion) * (holding ? 0f : 1f);

            // ---- fear: handheld tremor 0.03 -> 0.35 deg, plus a held breath that starts to shake after 4 s ----
            float tremor = Mathf.Lerp(0.03f, 0.35f, fear) + (holding ? Mathf.Clamp01((holdT - 4f) / 4f) * 0.25f : 0f);
            float tremF = holding && holdT > 4f ? 7f : 1f;
            float tP = Layered(clock * tremF, 3.1f) * tremor, tY = Layered(clock * tremF, 9.7f) * tremor;
            float driftY = Noise(clock * 0.2f, 5.5f) * 0.3f * fear;

            // ---- lean / peek (guide 2.5): spherecast so the eye never goes into a wall ----
            float maxLean = crouch ? leanDistCrouch : leanDist;
            float want = Mathf.Clamp(lean, -1f, 1f);
            if (Mathf.Abs(want) > 0.01f)
            {
                Vector3 origin = transform.TransformPoint(basePos);
                Vector3 side = transform.right * Mathf.Sign(want);
                if (Physics.SphereCast(origin, 0.2f, side, out RaycastHit hit, maxLean * Mathf.Abs(want) + 0.05f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                    want = Mathf.Sign(want) * Mathf.Clamp01((hit.distance - 0.05f) / maxLean);
            }
            // spring f 5 Hz, z 1 (critically damped): eases in ~0.2 s, out ~0.18 s
            Crit(ref leanEff, ref leanVel, want, 2f * Mathf.PI * 5f, dt);
            float leanPosK = leanEff * maxLean;
            Vector3 leanPos = Vector3.right * leanPosK + Vector3.down * Mathf.Abs(leanEff) * 0.05f;

            // ---- trauma shake: shake^2, Perlin, rotation only ----
            float s = Mathf.Clamp01(shake) * Mathf.Clamp01(ShakeScale) * (NBPlayer.ShakeOn ? 1f : 0.3f);
            float s2 = s * s;
            float nt = clock * 14f;
            Vector3 shakeRot = new Vector3(Noise(nt, 11.3f) * shakePitch, Noise(nt, 23.9f) * shakeYaw, Noise(nt, 37.1f) * shakeRoll) * s2;

            // ---- action body language (clamped, spring 3 Hz critically damped) ----
            {
                Vector3 wantP = Vector3.ClampMagnitude(ActOffset, 0.18f);
                Vector2 wantR = new Vector2(Mathf.Clamp(ActPitch, -14f, 14f), Mathf.Clamp(ActYaw, -10f, 10f));
                float w = 2f * Mathf.PI * 3f;
                Crit(ref actPos.x, ref actPosV.x, wantP.x, w, dt); Crit(ref actPos.y, ref actPosV.y, wantP.y, w, dt); Crit(ref actPos.z, ref actPosV.z, wantP.z, w, dt);
                Crit(ref actRot.x, ref actRotV.x, wantR.x, w, dt); Crit(ref actRot.y, ref actRotV.y, wantR.y, w, dt);
            }

            // ---- compose ----
            Vector3 motionOff = (bob + new Vector3(lookLagX, brY, wz) * motion) + new Vector3(0f, ly, 0f);
            MotionOffset = motionOff;
            Vector3 pos = basePos + Vector3.up * stepOffset + motionOff + leanPos + actPos;
            if (!Finite(pos)) { ResetMotion(); pos = basePos; }   // never leave the camera at NaN (it renders nothing but the clear colour)
            cam.localPosition = pos;

            Quaternion aim = Quaternion.Euler(pitch, 0f, 0f);
            // eye stabilisation: re-aim at the point 15 m down the clean line of sight
            Vector3 focus = basePos + aim * Vector3.forward * 15f;
            Vector3 toFocus = focus - (basePos + Vector3.up * stepOffset + motionOff);
            Quaternion stab = Quaternion.LookRotation(toFocus.normalized, aim * Vector3.up);
            float rollAll = Mathf.Clamp(roll + (bobRoll + strafeTilt + tr) * motion - leanEff * leanRollDeg + shakeRot.z, -25f, 25f);
            float pitchAdd = (lp + kp) + (brP + stopNod + tP) * motion + shakeRot.x + actRot.x;
            float yawAdd = (tY + driftY) * motion + shakeRot.y + actRot.y;
            cam.localRotation = stab * Quaternion.Euler(pitchAdd, yawAdd, rollAll);
        }
    }
}
