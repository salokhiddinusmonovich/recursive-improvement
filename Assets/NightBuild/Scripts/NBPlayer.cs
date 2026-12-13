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
        /// The hunt's action controls: stamina sprint, jump, crouch, lean, FOV kick, landing dip.
        public static bool ActionControls;
        public float Stamina { get; private set; } = 1f;
        public bool Crouching { get; private set; }
        public bool Sprinting { get; private set; }
        public const float BackSpeed = 1.2f; public static int StumbleCount; float stumbleT;
        public float runSpeed = 4.4f, crouchSpeed = 1.0f, actionWalk = 2.0f;
        Vector3 planarVel; float leanNow, landDip, sprintFov, wasAirTime; bool wasGrounded = true;
        AudioSource breath; AudioClip breathClip;

        CharacterController cc;
        float pitch, yaw, bobT, stepT, shake, verticalVel;
        AudioSource feet;
        AudioClip stepClip;
        Vector3 camBase;
        Transform lookTarget; float focusSpeed = 5f;
        NBSpring3 lookSpring; bool lookSpringOn; NBSpring1 eyeSpring; bool eyeInit;

        public NBFoley foley;
        NBFPCamera fpRig;
        void Awake()
        {
            foley = GetComponent<NBFoley>();
            Instance = this;
            cc = GetComponent<CharacterController>();
            fpRig = GetComponent<NBFPCamera>() ?? gameObject.AddComponent<NBFPCamera>();   // FP camera motion layer (Scripts/FP)
            if (cam == null) cam = GetComponentInChildren<Camera>();
            camBase = new Vector3(0, eyeHeight, 0);
            if (cam != null) cam.transform.localPosition = camBase;
            yaw = transform.eulerAngles.y;
            feet = gameObject.AddComponent<AudioSource>();
            feet.spatialBlend = 0f;
            feet.volume = 0.35f;
            stepClip = Resources.Load<AudioClip>("Audio/Recorded/nb_rec_step_concrete_01");   // recorded, not the old procedural click
        }

        // accessibility / comfort settings (review item 28)
        public static float FovSetting;          // 0 = scene default (loaded by NBPrefs)
        public static bool ShakeOn = true, BobOn = true, InvertY;
        public void Shake(float amount) { shake = Mathf.Max(shake, amount); if (amount >= 0.5f && foley != null) foley.Scared(4f); }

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
            fxCA = prof.Add<ChromaticAberration>(true); fxCA.intensity.Override(0f);   // no rainbow edges anywhere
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
            if (FovSetting > 1f) baseFov = FovSetting;
            EnsureFx();
            // spring back from the punch
            punch = Mathf.SmoothDamp(punch, 0f, ref punchVel, 0.35f);
            fxPulse = Mathf.MoveTowards(fxPulse, 0f, dt * 1.4f);
            float fear = NBNightManager.Instance != null ? NBNightManager.Instance.Fear : 0f;
            zoomNow = Mathf.MoveTowards(zoomNow, Zoom, dt * 2.5f);
            cam.fieldOfView = Mathf.Lerp(baseFov, 40f, Mathf.SmoothStep(0f, 1f, zoomNow)) - punch * 14f - fear * 2f + sprintFov * 6f;
            fxVol.weight = Mathf.Clamp01(fxPulse + fear * 0.08f);
            fxLD.intensity.value = -0.45f * fxPulse;
        }

        /// Heavy breathing when out of stamina (and while sprinting); quiet when crouched.
        AudioClip[] stepsConcrete; AudioClip stepMetal; int lastStep;
        void UpdateBreath(float dt)
        {
            if (breath != null) breath.volume = 0f;
            return;   // the procedural noise breath was the annoying running sound: off until the recorded foley pack lands
            if (!ActionControls) { if (breath != null) breath.volume = 0f; return; }
            if (breath == null)
            {
                breath = gameObject.AddComponent<AudioSource>(); breath.spatialBlend = 0f; breath.loop = true;
                breath.clip = NBAudio.Breathing(); breath.volume = 0f; breath.Play();
            }
            float want = Mathf.Clamp01((1f - Stamina) * 1.3f - 0.15f) * (Crouching ? 0.6f : 1f);
            breath.volume = Mathf.MoveTowards(breath.volume, want * 0.55f, dt * 0.6f);
            breath.pitch = Mathf.Lerp(0.95f, 1.25f, 1f - Stamina);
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
        public void ScriptStep() { if (foley != null) { foley.StepNow(); return; } if (feet != null && stepClip != null) { feet.pitch = Random.Range(0.85f, 1.1f); feet.PlayOneShot(stepClip, 0.3f); } }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector2 move = Vector2.zero;
            if (!InputLocked)
            {
                Vector2 look = NBInput.Look() * mouseSensitivity;
                if (InvertY) look.y = -look.y;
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

            Vector3 wish;
            if (ActionControls && !InputLocked && !MoveLocked)
            {
                // crouch (Ctrl/C), sprint on stamina (Shift), jump (Space), smooth acceleration
                Crouching = NBInput.CrouchHeld();
                bool wantRun = NBInput.Held(NBKey.Shift) && move.y > 0.1f && !Crouching;
                Sprinting = wantRun && Stamina > 0.02f && (Sprinting || Stamina > 0.15f);
                Stamina = Mathf.Clamp01(Stamina + (Sprinting ? -dt / 6.5f : dt / (move.sqrMagnitude > 0.01f ? 7f : 4.5f)));
                float sp = Crouching ? crouchSpeed : Sprinting ? runSpeed : actionWalk;
                Vector3 target = (transform.right * move.x + transform.forward * move.y) * sp;
                // walking backwards is slow (1.2 m/s) and clumsy: staring at it while backpedalling is not a safe strategy
                if (move.y < -0.1f && !Crouching)
                {
                    target = Vector3.ClampMagnitude(target, BackSpeed);
                    if (stumbleT > 0f) { stumbleT -= dt; target *= 0.15f; }
                    else if (planarVel.magnitude > 0.8f && Random.value < dt * 0.05f)   // ~1 stumble per 20 s of backpedalling
                    {
                        stumbleT = 0.7f; landDip = -0.09f; Shake(0.35f);
                        if (foley != null) foley.StepNow();
                        StumbleCount++; Debug.Log("NBPLAYER stumble backwards");
                    }
                }
                float acc = target.sqrMagnitude > planarVel.sqrMagnitude ? 10f : 14f;
                planarVel = Vector3.MoveTowards(planarVel, target, acc * dt * Mathf.Max(1f, sp));
                if (cc.enabled && cc.isGrounded && NBInput.JumpPressed() && !Crouching) { verticalVel = 4.2f; landDip = -0.03f; if (foley != null) foley.OnJump(); }
                EyeOffset = Mathf.MoveTowards(EyeOffset, Crouching ? -0.62f : 0f, dt * 3.2f);
                cc.height = Crouching ? 1.1f : 1.8f; cc.center = new Vector3(0, cc.height / 2f, 0);
                leanNow = Mathf.MoveTowards(leanNow, NBInput.LeanAxis(), dt * 4f);
                sprintFov = Mathf.MoveTowards(sprintFov, Sprinting && planarVel.magnitude > 3f ? 1f : 0f, dt * 3f);
                wish = planarVel;
            }
            else
            {
                Sprinting = false; leanNow = Mathf.MoveTowards(leanNow, 0f, dt * 4f); sprintFov = Mathf.MoveTowards(sprintFov, 0f, dt * 3f);
                float speed = NBInput.Held(NBKey.Shift) ? sprintSpeed : walkSpeed;
                wish = (transform.right * move.x + transform.forward * move.y) * speed;
                planarVel = wish;
            }
            bool grounded = cc.enabled && cc.isGrounded;
            if (grounded && verticalVel < 0f) verticalVel = -1f; else verticalVel -= 9.81f * dt;
            if (!grounded) wasAirTime += dt;
            if (grounded && !wasGrounded && wasAirTime > 0.18f)
            {
                landDip = -Mathf.Clamp(wasAirTime * 0.25f, 0.04f, 0.12f);   // landing: the camera dips and settles
                if (wasAirTime > 0.25f) NBBrain.Hear(transform.position, 7f + wasAirTime * 10f, "landing");
                if (foley != null) foley.OnLand(wasAirTime * 9.81f);
                else if (feet != null && stepClip != null) { feet.pitch = 0.7f; feet.PlayOneShot(stepClip, 0.45f); }
            }
            if (grounded) wasAirTime = 0f;
            wasGrounded = grounded;
            wish.y = verticalVel;
            if (cc.enabled) cc.Move(wish * dt);
            if (foley != null) foley.Tick(cc.enabled ? cc.velocity : Vector3.zero, cc.enabled && cc.isGrounded, ActionControls ? Sprinting : NBInput.Held(NBKey.Shift), Crouching, ActionControls ? Stamina : 1f);
            landDip = Mathf.MoveTowards(landDip, 0f, dt * 0.35f);
            UpdateBreath(dt);

            // head bob + footsteps
            float moving = cc.enabled ? new Vector2(cc.velocity.x, cc.velocity.z).magnitude : 0f;
            Noise = ActionControls ? Mathf.Clamp01(moving / runSpeed) * (Crouching ? 0.25f : 1f) : Mathf.Clamp01(moving / sprintSpeed);
            if (moving > 0.2f)
            {
                bobT += dt * (ActionControls ? Mathf.Lerp(4.5f, 2.9f, moving / runSpeed) * moving : moving * 4.2f);
                stepT += dt * moving;
                if (stepT > (ActionControls ? Mathf.Lerp(0.62f, 1.15f, moving / runSpeed) : 0.75f))
                {
                    stepT = 0f;
                    if (foley != null) goto stepped;   // NBFoley plays the real per-surface steps from Tick
                    bool metal = Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 1f) && hit.collider.name.IndexOf("Metal", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    // recorded steps (concrete / metal), a different take each time, pitch within 5 %
                    if (stepsConcrete == null)
                    {
                        stepsConcrete = new[] { Resources.Load<AudioClip>("Audio/Recorded/nb_rec_step_concrete_01"), Resources.Load<AudioClip>("Audio/Recorded/nb_rec_step_concrete_02") };
                        stepMetal = Resources.Load<AudioClip>("Audio/Recorded/nb_rec_step_metal_01");
                    }
                    AudioClip c = metal && stepMetal != null ? stepMetal : stepsConcrete[lastStep = (lastStep + 1) % stepsConcrete.Length];
                    if (c != null)
                    {
                        feet.pitch = Random.Range(0.95f, 1.05f);
                        feet.PlayOneShot(c, Crouching ? 0.12f : Sprinting ? 0.38f : 0.25f);
                    }
                    stepped:;
                }
            }
            else bobT = Mathf.Lerp(bobT, Mathf.Round(bobT / Mathf.PI) * Mathf.PI, dt * 4f);

            // breathing sway when standing still
            float breathe = Mathf.Sin(Time.time * 1.3f) * 0.006f;
            // sitting down / standing up: the eye height follows with a little dip and settle
            if (!eyeInit) { eyeSpring.Reset(EyeOffset); eyeInit = true; }
            eyeSpring.Set(1.6f, 0.55f, -0.1f);
            float eyeNow = eyeSpring.Step(EyeOffset, dt);
            float bobK = (ActionControls ? Mathf.Lerp(0.6f, 1.5f, Mathf.Clamp01(moving / runSpeed)) : 1f) * (BobOn ? 1f : 0.15f);
            Vector3 bob = new Vector3(Mathf.Cos(bobT * 0.5f) * 0.025f * bobK, Mathf.Abs(Mathf.Sin(bobT)) * 0.035f * bobK + breathe + landDip, 0) + Vector3.right * leanNow * 0.32f + Vector3.down * Mathf.Abs(leanNow) * 0.05f;
            shake = Mathf.MoveTowards(shake, 0f, dt * 2.5f);
            if (!ShakeOn) shake = Mathf.Min(shake, 0.08f);
            // smooth noise, not per-frame random jitter: reads as a camera operator, not a broken camera
            float st = Time.time * 18f;
            Vector3 sn = new Vector3(Mathf.PerlinNoise(st, 1.3f) - 0.5f, Mathf.PerlinNoise(st, 5.1f) - 0.5f, Mathf.PerlinNoise(st, 9.7f) - 0.5f) * 2f;
            Vector3 shakeOffset = sn * shake * 0.03f;

            if (forcedLook != null && Time.time < forcedUntil)
            {
                var d = forcedLook.position - cam.transform.position;
                var r = Quaternion.LookRotation(d).eulerAngles;
                yaw = Mathf.LerpAngle(yaw, r.y, dt * forcedSpeed);
                pitch = Mathf.Lerp(pitch, Mathf.DeltaAngle(0, r.x), dt * forcedSpeed);
                transform.rotation = Quaternion.Euler(0, yaw, 0);
            }
            UpdateFx(dt);
            if (cam != null && fpRig != null && fpRig.enabled && CineShot == null)
                fpRig.Apply(cam.transform, camBase + Vector3.up * eyeNow + (Quaternion.Euler(pitch, 0, 0) * Vector3.forward) * Lean, pitch, Roll, leanNow, shake, dt);
            else if (cam != null)
            {
                cam.transform.localPosition = camBase + Vector3.up * eyeNow + bob + shakeOffset + Quaternion.Euler(0, 0, 0) * (Quaternion.Euler(pitch, 0, 0) * Vector3.forward) * Lean;
                // a living head: slow breathing pitch and tiny drift, more when scared
                float fearK = NBNightManager.Instance != null ? NBNightManager.Instance.Fear : 0f;
                // steady when calm; only fear adds a slow drift
                float bp = Mathf.Sin(Time.time * 1.3f) * 0.08f + (Mathf.PerlinNoise(Time.time * 0.35f, 7f) - 0.5f) * fearK * 0.8f;
                float by = (Mathf.PerlinNoise(Time.time * 0.3f, 3f) - 0.5f) * fearK * 0.8f;
                cam.transform.localRotation = Quaternion.Euler(pitch + bp + sn.x * shake * 1.6f, by + sn.y * shake * 1.6f, Mathf.Sin(bobT * 0.5f) * 0.4f + Roll - leanNow * 12f);
                if (CineShot != null)
                    cam.transform.SetPositionAndRotation(CineShot.position + shakeOffset, CineShot.rotation * Quaternion.Euler(sn.x * shake * 1.6f, sn.y * shake * 1.6f, 0));
            }
        }
    }
}
