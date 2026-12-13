using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightBuild
{
    /// Simple first-person controller: slow walk, mouse look, head bob, footsteps, camera shake.
    [RequireComponent(typeof(CharacterController))]
    public class NBPlayer : MonoBehaviour
    {
        public Camera cam;
        public float walkSpeed = 1.5f;
        public float sprintSpeed = 2.6f;
        public float mouseSensitivity = 2.2f;
        public float eyeHeight = 1.62f;

        public bool InputLocked { get; set; }
        /// Cutscene camera: when set, the camera films from this transform (third person shots of the engineer).
        public Transform CineShot { get; set; }
        /// Look around but don't walk (hiding under the desk).
        public bool MoveLocked { get; set; }
        /// Added to eye height (negative = crouch / under the desk).
        public float EyeOffset { get; set; }
        /// For a hard cut: jump straight to the current EyeOffset instead of easing to it.
        public void SnapEye() { eyeSpring.Reset(EyeOffset); eyeInit = true; }
        /// Scripted moments: lean toward the laptop (m, camera-forward) and a dramatic roll (deg).
        public float Lean { get; set; }
        public float Roll { get; set; }
        public float Yaw => yaw;
        public float Pitch => pitch;
        /// Footstep loudness of the last frame, 0..1 (the robot can listen for it).
        public float Noise { get; private set; }
        public static NBPlayer Instance { get; private set; }

        CharacterController cc;
        float pitch, yaw, bobT, stepT, shake, verticalVel;
        AudioSource feet;
        AudioClip stepClip;
        Vector3 camBase;
        Transform lookTarget; float focusSpeed = 5f;
        NBSpring3 lookSpring; bool lookSpringOn; NBSpring1 eyeSpring; bool eyeInit;

        void Awake()
        {
            Instance = this;
            cc = GetComponent<CharacterController>();
            if (cam == null) cam = GetComponentInChildren<Camera>();
            camBase = new Vector3(0, eyeHeight, 0);
            if (cam != null) cam.transform.localPosition = camBase;
            yaw = transform.eulerAngles.y;
            feet = gameObject.AddComponent<AudioSource>();
            feet.spatialBlend = 0f;
            feet.volume = 0.35f;
            stepClip = NBAudio.Footstep();
        }

        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }

        // ---- cinematic camera: FOV punch, lens pulses, forced looks ----
        float baseFov = -1f, punch, punchVel, fxPulse;
        Volume fxVol; ChromaticAberration fxCA; LensDistortion fxLD; MotionBlur fxMB; Vignette fxVig;
        Transform forcedLook; float forcedUntil, forcedSpeed;

        /// A hit of fear: the view zooms in a little and snaps back, the lens warps, colours split.
        float lastPunch = -10f;
        public void Punch(float k)
        {
            if (Time.time - lastPunch < 0.8f && k < 0.95f) return; // no strobing
            lastPunch = Time.time;
            punch = Mathf.Max(punch, Mathf.Clamp01(k));
            fxPulse = Mathf.Max(fxPulse, Mathf.Clamp01(k));
            Shake(0.35f * k);
        }

        /// Yank the view toward something for a moment, even against the mouse (scares, cutscenes).
        public void ForceLook(Transform t, float seconds, float speed = 10f) { forcedLook = t; forcedUntil = Time.time + seconds; forcedSpeed = speed; }

        void EnsureFx()
        {
            if (fxVol != null) return;
            var go = new GameObject("NB_CameraFX");
            go.transform.SetParent(transform, false);
            fxVol = go.AddComponent<Volume>();
            fxVol.isGlobal = true; fxVol.priority = 50f; fxVol.weight = 0f;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            fxCA = prof.Add<ChromaticAberration>(true); fxCA.intensity.Override(1f);
            fxLD = prof.Add<LensDistortion>(true); fxLD.intensity.Override(-0.35f); fxLD.scale.Override(1.0f);
            fxMB = prof.Add<MotionBlur>(true); fxMB.intensity.Override(0f); fxMB.active = false; // no smear on your own hands
            fxVig = prof.Add<Vignette>(true); fxVig.intensity.Override(0.55f); fxVig.color.Override(new Color(0.12f, 0f, 0f));
            fxVol.sharedProfile = prof;
        }

        /// 0..1: narrows the view toward the laptop screen while the terminal is open.
        public float Zoom { get; set; }
        float zoomNow;

        void UpdateFx(float dt)
        {
            if (cam == null) return;
            if (baseFov < 0f) baseFov = cam.fieldOfView;
            EnsureFx();
            // spring back from the punch
            punch = Mathf.SmoothDamp(punch, 0f, ref punchVel, 0.35f);
            fxPulse = Mathf.MoveTowards(fxPulse, 0f, dt * 1.4f);
            float fear = NBNightManager.Instance != null ? NBNightManager.Instance.Fear : 0f;
            zoomNow = Mathf.MoveTowards(zoomNow, Zoom, dt * 2.5f);
            cam.fieldOfView = Mathf.Lerp(baseFov, 40f, Mathf.SmoothStep(0f, 1f, zoomNow)) - punch * 14f - fear * 2f;
            fxVol.weight = Mathf.Clamp01(fxPulse + fear * 0.25f);
            fxLD.intensity.value = -0.45f * fxPulse;
        }

        /// Smoothly turn the view toward something (used by the laptop).
        public void FocusOn(Transform t, float speed = 5f) { lookTarget = t; focusSpeed = speed; }
        public void ClearFocus() { lookTarget = null; }

        /// Teleport (CharacterController-safe) and optionally face a direction.
        public void Teleport(Vector3 pos, float? newYaw = null, float? newPitch = null)
        {
            bool was = cc.enabled;
            cc.enabled = false;
            transform.position = pos;
            cc.enabled = was;
            if (newYaw.HasValue) { yaw = newYaw.Value; transform.rotation = Quaternion.Euler(0, yaw, 0); }
            if (newPitch.HasValue) pitch = newPitch.Value;
        }

        /// Turns collisions off while hiding in tight spots.
        public void SetCollision(bool on) { cc.enabled = on; }
        /// A footstep for scripted walks (Teleport moves don't make any).
        public void ScriptStep() { if (feet != null && stepClip != null) { feet.pitch = Random.Range(0.85f, 1.1f); feet.PlayOneShot(stepClip, 0.8f); } }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector2 move = Vector2.zero;
            if (!InputLocked)
            {
                Vector2 look = NBInput.Look() * mouseSensitivity;
                yaw += look.x;
                pitch = Mathf.Clamp(pitch - look.y, -80f, 80f);
                if (!MoveLocked) move = NBInput.Move();
            }
            else if (lookTarget != null && cam != null)
            {
                // scripted look: a damped second-order follow (leads, eases, settles) instead of a constant-speed turn
                Vector3 d = lookTarget.position - cam.transform.position;
                var r = Quaternion.LookRotation(d.normalized).eulerAngles;
                float ty = yaw + Mathf.DeltaAngle(yaw, r.y), tp = Mathf.DeltaAngle(0, r.x);
                if (!lookSpringOn) { lookSpring.Reset(new Vector3(yaw, pitch, 0)); lookSpringOn = true; }
                float f = Mathf.Clamp(focusSpeed * 0.3f, 0.5f, 2.2f);
                lookSpring.Set(f, 0.82f, 0.15f);
                var v = lookSpring.Step(new Vector3(ty, tp, 0), dt);
                yaw = v.x; pitch = v.y;
            }
            if (InputLocked == false || lookTarget == null) lookSpringOn = false;

            transform.rotation = Quaternion.Euler(0, yaw, 0);

            float speed = NBInput.Held(NBKey.Shift) ? sprintSpeed : walkSpeed;
            Vector3 wish = (transform.right * move.x + transform.forward * move.y) * speed;
            verticalVel = cc.isGrounded ? -1f : verticalVel - 9.81f * dt;
            wish.y = verticalVel;
            if (cc.enabled) cc.Move(wish * dt);

            // head bob + footsteps
            float moving = cc.enabled ? new Vector2(cc.velocity.x, cc.velocity.z).magnitude : 0f;
            Noise = Mathf.Clamp01(moving / sprintSpeed);
            if (moving > 0.2f)
            {
                bobT += dt * moving * 4.2f;
                stepT += dt * moving;
                if (stepT > 0.75f) { stepT = 0f; feet.pitch = Random.Range(0.85f, 1.1f); feet.PlayOneShot(stepClip); }
            }
            else bobT = Mathf.Lerp(bobT, Mathf.Round(bobT / Mathf.PI) * Mathf.PI, dt * 4f);

            // breathing sway when standing still
            float breathe = Mathf.Sin(Time.time * 1.3f) * 0.006f;
            // sitting down / standing up: the eye height follows with a little dip and settle
            if (!eyeInit) { eyeSpring.Reset(EyeOffset); eyeInit = true; }
            eyeSpring.Set(1.6f, 0.55f, -0.1f);
            float eyeNow = eyeSpring.Step(EyeOffset, dt);
            Vector3 bob = new Vector3(Mathf.Cos(bobT * 0.5f) * 0.025f, Mathf.Abs(Mathf.Sin(bobT)) * 0.035f + breathe, 0);
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.5f);
            Vector3 shakeOffset = Random.insideUnitSphere * shake * 0.04f;

            if (forcedLook != null && Time.time < forcedUntil)
            {
                var d = forcedLook.position - cam.transform.position;
                var r = Quaternion.LookRotation(d).eulerAngles;
                yaw = Mathf.LerpAngle(yaw, r.y, dt * forcedSpeed);
                pitch = Mathf.Lerp(pitch, Mathf.DeltaAngle(0, r.x), dt * forcedSpeed);
                transform.rotation = Quaternion.Euler(0, yaw, 0);
            }
            UpdateFx(dt);
            if (cam != null)
            {
                cam.transform.localPosition = camBase + Vector3.up * eyeNow + bob + shakeOffset + Quaternion.Euler(0, 0, 0) * (Quaternion.Euler(pitch, 0, 0) * Vector3.forward) * Lean;
                // a living head: slow breathing pitch and tiny drift, more when scared
                float fearK = NBNightManager.Instance != null ? NBNightManager.Instance.Fear : 0f;
                float bp = Mathf.Sin(Time.time * 1.3f) * 0.35f + (Mathf.PerlinNoise(Time.time * 0.35f, 7f) - 0.5f) * (0.8f + fearK * 1.5f);
                float by = (Mathf.PerlinNoise(Time.time * 0.3f, 3f) - 0.5f) * (0.9f + fearK * 1.5f);
                cam.transform.localRotation = Quaternion.Euler(pitch + bp + Random.Range(-1f, 1f) * shake * 2f, by + Random.Range(-1f, 1f) * shake * 2f, Mathf.Sin(bobT * 0.5f) * 0.4f + Roll);
                if (CineShot != null)
                    cam.transform.SetPositionAndRotation(CineShot.position + shakeOffset, CineShot.rotation * Quaternion.Euler(Random.Range(-1f, 1f) * shake * 2f, Random.Range(-1f, 1f) * shake * 2f, 0));
            }
        }
    }
}
