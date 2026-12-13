using UnityEngine;

namespace NightBuild
{
    /// UNIT-7's behaviour: it only moves when nobody is watching.
    [RequireComponent(typeof(NBRobotBody))]
    public class NBRobot : MonoBehaviour
    {
        [Tooltip("Places the robot can be, in order. 0 = its chair, last = right behind you.")]
        public NBPosePoint[] posePoints;

        [Header("Timing")]
        public float minMoveDelay = 14f;
        public float maxMoveDelay = 28f;
        [Tooltip("Seconds it waits behind you (unseen, at the last point) before it attacks.")]
        public float attackDelay = 3.5f;

        [Header("Sight")]
        [Tooltip("How much of the screen counts as 'looking at it' (0.5 = whole screen).")]
        public float screenMargin = 0.08f;
        [Tooltip("With the lamp off you can only see it this close (metres).")]
        public float darkSightDistance = 2.2f;

        [Header("Sounds (optional - generated if empty)")]
        public AudioClip moveClip;
        public AudioClip screamClip;
        public AudioClip glitchClip;

        public int PoseIndex { get; private set; }
        public bool Attacking { get; private set; }
        public bool AtLastPoint => posePoints != null && PoseIndex >= posePoints.Length - 1;
        public float SeenTime { get; private set; }
        /// While true, a cutscene drives the robot and its own logic pauses.
        public bool Scripted { get; set; }
        public NBRobotBody Body => body;
        /// Scare events can take over the neck (owl turn, mimicking the player).
        public bool NeckOverride { get; set; }
        public Quaternion NeckOverrideRotation { get; set; } = Quaternion.identity;
        public bool Peeking { get; private set; }
        Vector3 peekReturnPos; Quaternion peekReturnRot; NBPose peekReturnPose;
        public Transform HeadTransform => body != null ? body.head : transform;
        /// Camera flash: while above 0 the robot is frozen as if watched.
        public float FreezeTime { get; set; }
        /// Flashlight: lets the player see it this far in the dark.
        public float ExtraSightDistance { get; set; }
        /// Hiding: while true it waits at the last point instead of attacking.
        public bool HoldAttack { get; set; }

        NBRobotBody body;
        NBNightManager night;
        AudioSource voice;      // 3D source on the robot
        float moveTimer, lastPointTimer, attackTime, twitchTimer, idleT;
        Quaternion neckTarget = Quaternion.identity;
        bool wasSeen;

        void Awake()
        {
            body = GetComponent<NBRobotBody>();
            if (!body.IsBuilt) body.Build();
            voice = gameObject.AddComponent<AudioSource>();
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 0.5f;
            voice.maxDistance = 14f;
            voice.dopplerLevel = 0f;
            if (moveClip == null) moveClip = NBAudio.Servo();
            if (screamClip == null) screamClip = NBAudio.Scream();
            if (glitchClip == null) glitchClip = NBAudio.Glitch();
        }

        void Start()
        {
            if (GetComponent<NBRobotLook>() == null) gameObject.AddComponent<NBRobotLook>();
            night = NBNightManager.Instance;
            GoToPose(0, false);
            ScheduleNextMove(1.6f);
        }

        Camera Cam => Camera.main;

        public Vector3 HeadPos => body.head != null ? body.head.position + Vector3.up * 0.13f : transform.position + Vector3.up * 1.6f;

        public bool IsSeenByPlayer()
        {
            var cam = Cam;
            if (cam == null) return false;
            if (night != null && night.TerminalOpen) return false;
            if (night != null && night.FlickerDark) return false; // lights out for a blink: you can't see it
            Vector3[] probes =
            {
                HeadPos,
                body.torso != null ? body.torso.position + body.torso.up * 0.3f : transform.position + Vector3.up,
                body.hips != null ? body.hips.position : transform.position + Vector3.up * 0.9f,
            };
            foreach (var p in probes)
            {
                Vector3 v = cam.WorldToViewportPoint(p);
                if (v.z <= 0.05f) continue;
                if (v.x < screenMargin || v.x > 1f - screenMargin || v.y < screenMargin || v.y > 1f - screenMargin) continue;
                float dist = Vector3.Distance(cam.transform.position, p);
                if (night != null && !night.LampOn && dist > Mathf.Max(darkSightDistance, ExtraSightDistance)) continue;
                int mask = ~(1 << 2); // ignore the "Ignore Raycast" layer (robot + player)
                if (Physics.Linecast(cam.transform.position, p, mask, QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            return false;
        }

        void ScheduleNextMove(float multiplier = 1f)
        {
            moveTimer = Random.Range(minMoveDelay, maxMoveDelay) * multiplier;
        }

        void GoToPose(int index, bool playSound)
        {
            if (posePoints == null || posePoints.Length == 0) return;
            index = Mathf.Clamp(index, 0, posePoints.Length - 1);
            PoseIndex = index;
            var p = posePoints[index];
            transform.SetPositionAndRotation(p.transform.position, Quaternion.Euler(0, p.transform.eulerAngles.y, 0));
            body.ApplyPose(p.pose, 1f);
            body.neck.localRotation = Quaternion.identity;
            neckTarget = Quaternion.identity;
            lastPointTimer = 0f;
            if (playSound && moveClip != null) voice.PlayOneShot(NBRealAudio.Get("Servo") ?? moveClip, 0.9f);
        }

        /// Fake-out scare: appear somewhere for a moment, then go back.
        public void BeginPeek(Vector3 feetPos, Quaternion rot, NBPose pose)
        {
            if (Attacking || Peeking) return;
            Peeking = true;
            peekReturnPos = transform.position; peekReturnRot = transform.rotation; peekReturnPose = body.CurrentPose;
            transform.SetPositionAndRotation(feetPos, rot);
            body.ApplyPose(pose, 1f);
            body.neck.localRotation = Quaternion.identity;
            body.head.localRotation = Quaternion.Euler(-5, 0, Random.Range(-35f, 35f));
            NBRobotSkin.TryPlay(this, "Creep_LeanCorner", -1f, true);
        }

        public void EndPeek()
        {
            if (!Peeking) return;
            transform.SetPositionAndRotation(peekReturnPos, peekReturnRot);
            body.ApplyPose(peekReturnPose, 1f);
            Peeking = false;
        }

        public AudioSource Voice => voice;

        /// Teleports to a pose point without sound (cutscenes).
        public void SnapTo(int index) { GoToPose(index, false); ScheduleNextMove(); }

        public void PlayServo(float volume = 0.9f) { if (moveClip != null) voice.PlayOneShot(NBRealAudio.Get("Servo") ?? moveClip, volume); }
        public void PlayGlitch(float volume = 0.6f) { if (glitchClip != null) voice.PlayOneShot(NBRealAudio.Get("Glitch") ?? glitchClip, volume); }

        /// Visibly animates into a pose. stepped = jerky stop-motion movement.
        public System.Collections.IEnumerator AnimatePose(NBPose pose, float duration, bool stepped)
        {
            float t = 0f, stepTimer = 0f;
            while (t < duration)
            {
                float dt = Time.deltaTime;
                t += dt; stepTimer += dt;
                if (!stepped) body.ApplyPose(pose, Mathf.Clamp01(dt * 3.5f / duration * 1.6f));
                else if (stepTimer > 0.11f) { stepTimer = 0f; body.ApplyPose(pose, Random.Range(0.12f, 0.3f)); }
                yield return null;
            }
            body.ApplyPose(pose, 1f);
        }

        /// Turns the neck to face a world point over time.
        public System.Collections.IEnumerator TurnHeadTo(Vector3 worldPoint, float duration)
        {
            Vector3 local = body.neck.parent.InverseTransformPoint(worldPoint);
            var target = Quaternion.LookRotation(local.normalized, Vector3.up);
            var e = target.eulerAngles;
            target = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -35f, 35f) * 0.5f, Mathf.Clamp(Mathf.DeltaAngle(0, e.y), -85f, 85f), 0);
            var from = body.neck.localRotation;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                body.neck.localRotation = Quaternion.Slerp(from, target, Mathf.SmoothStep(0, 1, t / duration));
                yield return null;
            }
        }

        /// Moves one step closer right now (used by the story).
        public void ForceAdvance()
        {
            if (Attacking || AtLastPoint) return;
            GoToPose(PoseIndex + 1, true);
            ScheduleNextMove();
        }

        /// "RESET MOTORS" terminal command.
        public void ReturnToChair()
        {
            if (Attacking) return;
            GoToPose(0, true);
            ScheduleNextMove(1.3f);
        }

        void Update()
        {
            if (night == null) night = NBNightManager.Instance;
            if (Attacking) { UpdateAttack(); return; }
            if (Peeking) return;
            if (Scripted)
            {
                var c = Cam;
                if (c != null) { TrackPupil(body.pupilL, body.eyeL, c.transform.position); TrackPupil(body.pupilR, body.eyeR, c.transform.position); }
                return;
            }
            if (night == null || !night.Running)
            {
                IdleAnimation(true);
                return;
            }

            bool seen = IsSeenByPlayer();
            if (FreezeTime > 0f) { FreezeTime -= Time.deltaTime; seen = true; }
            SeenTime = seen ? SeenTime + Time.deltaTime : 0f;
            float a = night.Awareness;

            if (!seen)
            {
                float speed = (0.55f + a * 1.6f) * (night.LampOn ? 1f : 1.7f);
                moveTimer -= Time.deltaTime * speed;
                if (moveTimer <= 0f)
                {
                    if (!AtLastPoint)
                    {
                        GoToPose(PoseIndex + 1, true);
                        ScheduleNextMove();
                    }
                }
                if (AtLastPoint)
                {
                    if (!HoldAttack) lastPointTimer += Time.deltaTime;
                    if (lastPointTimer > attackDelay) StartAttack();
                }
            }
            else
            {
                // Being watched at the last point buys time, but it's still right there.
                lastPointTimer = Mathf.Max(0f, lastPointTimer - Time.deltaTime * 0.5f);
                if (!wasSeen && a > 0.5f && Random.value < 0.25f && glitchClip != null) voice.PlayOneShot(NBRealAudio.Get("Glitch") ?? glitchClip, 0.35f);
            }
            wasSeen = seen;

            IdleAnimation(seen);
        }

        /// Head follows the player while unseen (so it's always staring when you look back),
        /// pupils always track you, plus twitches and finger tapping.
        void IdleAnimation(bool seen)
        {
            var cam = Cam;
            idleT += Time.deltaTime;
            float a = night != null ? night.Awareness : 0f;

            if (cam != null && body.neck != null)
            {
                if (!seen && a > 0.2f)
                {
                    Vector3 local = body.neck.parent.InverseTransformPoint(cam.transform.position);
                    local.y -= 0.2f;
                    var look = Quaternion.LookRotation(local.normalized, Vector3.up);
                    Vector3 e = look.eulerAngles;
                    float yaw = Mathf.Clamp(Mathf.DeltaAngle(0, e.y), -80f, 80f);
                    float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -35f, 35f);
                    neckTarget = Quaternion.Euler(pitch * 0.5f, yaw, 0);
                }
                if (NeckOverride) body.neck.localRotation = Quaternion.Slerp(body.neck.localRotation, NeckOverrideRotation, Time.deltaTime * 6f);
                else if (!seen) body.neck.localRotation = Quaternion.Slerp(body.neck.localRotation, neckTarget, Time.deltaTime * 1.2f);
            }

            // pupils
            if (cam != null)
            {
                TrackPupil(body.pupilL, body.eyeL, cam.transform.position);
                TrackPupil(body.pupilR, body.eyeR, cam.transform.position);
            }

            // twitches
            twitchTimer -= Time.deltaTime;
            if (twitchTimer <= 0f && body.head != null)
            {
                twitchTimer = Random.Range(1.5f, 6f) / (0.4f + a);
                if (seen && a > 0.35f || !seen)
                {
                    float tilt = body.HeadTiltBase + Random.Range(-25f, 25f) * (0.3f + a);
                    body.head.localRotation = Quaternion.Euler(body.HeadPitchBase + Random.Range(-8f, 8f), Random.Range(-6f, 6f), tilt);
                }
            }

            // finger tapping
            for (int i = 0; i < body.fingers.Count; i += 2)
            {
                float tap = Mathf.Max(0f, Mathf.Sin(idleT * 9f - i * 0.8f)) * 18f * (0.3f + a);
                body.fingers[i].localRotation = Quaternion.Euler(-(body.FingerCurl + tap), 0, 0);
            }
        }

        static void TrackPupil(Transform pupil, Transform eye, Vector3 target)
        {
            if (pupil == null || eye == null) return;
            Vector3 dir = eye.InverseTransformDirection((target - eye.position).normalized);
            dir.z = Mathf.Max(dir.z, 0.3f);
            dir = dir.normalized;
            Vector2 off = Vector2.ClampMagnitude(new Vector2(dir.x, dir.y) * 0.03f, 0.016f);
            pupil.localPosition = new Vector3(off.x, off.y, Mathf.Sqrt(Mathf.Max(0f, 0.034f * 0.034f - off.sqrMagnitude)));
            pupil.localRotation = Quaternion.LookRotation(pupil.localPosition.normalized, Vector3.up);
        }

        // ---------- the jumpscare ----------

        public void StartAttack()
        {
            if (Attacking) return;
            Attacking = true;
            attackTime = 0f;
            body.ApplyPose(NBPose.Reach, 1f);
            NBRobotSkin.TryPlay(this, "Lunge_Scare", -1f, true);
            var pl = NBPlayer.Instance; if (pl != null) { pl.Punch(1f); pl.ForceLook(body.head, 1.2f, 18f); }
            if (night != null) night.OnAttackStarted();
            var src = Cam != null ? Cam.GetComponent<AudioSource>() : null;
            if (src != null) src.PlayOneShot(screamClip, 1f);
            else AudioSource.PlayClipAtPoint(screamClip, transform.position, 1f);
        }

        void UpdateAttack()
        {
            attackTime += Time.deltaTime;
            var cam = Cam;
            if (cam == null) return;
            Vector3 fwd = cam.transform.forward; fwd.y = 0; fwd.Normalize();
            if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
            float lunge = Mathf.Lerp(0.95f, 0.42f, Mathf.Clamp01(attackTime * 5f));
            Vector3 headOffset = HeadPos - transform.position;
            Vector3 target = cam.transform.position + fwd * lunge - headOffset;
            target += Random.insideUnitSphere * 0.015f; // violent shaking
            transform.position = target;
            transform.rotation = Quaternion.LookRotation(-fwd, Vector3.up);
            body.neck.localRotation = Quaternion.Euler(Random.Range(-6f, 6f), Random.Range(-6f, 6f), 0);
            body.head.localRotation = Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(-8f, 8f), Random.Range(-30f, 30f));
            if (attackTime > 1.7f && night != null && night.State == NBNightManager.GameState.Playing) night.OnPlayerCaught();
        }
    }
}
