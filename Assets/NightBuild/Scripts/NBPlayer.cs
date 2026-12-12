using UnityEngine;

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
        /// Look around but don't walk (hiding under the desk).
        public bool MoveLocked { get; set; }
        /// Added to eye height (negative = crouch / under the desk).
        public float EyeOffset { get; set; }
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
                Vector3 d = lookTarget.position - cam.transform.position;
                var r = Quaternion.LookRotation(d.normalized).eulerAngles;
                yaw = Mathf.LerpAngle(yaw, r.y, dt * focusSpeed);
                pitch = Mathf.Lerp(pitch, Mathf.DeltaAngle(0, r.x), dt * focusSpeed);
            }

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
            Vector3 bob = new Vector3(Mathf.Cos(bobT * 0.5f) * 0.025f, Mathf.Abs(Mathf.Sin(bobT)) * 0.035f + breathe, 0);
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.5f);
            Vector3 shakeOffset = Random.insideUnitSphere * shake * 0.04f;

            if (cam != null)
            {
                cam.transform.localPosition = camBase + Vector3.up * EyeOffset + bob + shakeOffset;
                cam.transform.localRotation = Quaternion.Euler(pitch + Random.Range(-1f, 1f) * shake * 2f, Random.Range(-1f, 1f) * shake * 2f, Mathf.Sin(bobT * 0.5f) * 0.4f);
            }
        }
    }
}
