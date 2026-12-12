using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// New procedural animations for UNIT-7, played on top of its pose system.
    /// "Watched" animations only move limbs (never its position), so they're allowed while you look at it:
    /// that's the point. They stop at once if the robot changes pose, attacks, or a cutscene takes over.
    public class NBRobotAnims : MonoBehaviour
    {
        public static NBRobotAnims Instance { get; private set; }
        public bool Playing { get; private set; }

        NBNightManager night;
        NBRobot robot;
        NBRobotBody body;
        Vector3 neckBase;
        bool haveBase;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        bool Bind()
        {
            if (night == null) night = NBNightManager.Instance;
            if (night == null || night.robot == null) return false;
            robot = night.robot; body = robot.Body;
            if (body == null || !body.IsBuilt) return false;
            if (!haveBase) { neckBase = body.neck.localPosition; haveBase = true; }
            return true;
        }

        Vector3 CamPos => night.player != null && night.player.cam != null ? night.player.cam.transform.position : robot.transform.position + robot.transform.forward * 2f;

        // ---------------- watched animations ----------------

        public static readonly string[] Watched = { "neckstretch", "spasm", "point", "wave", "headflip", "hands", "rock", "knock", "laugh" };

        public bool Play(string id)
        {
            if (Playing || !Bind() || robot.Attacking || robot.Scripted || robot.Peeking || !night.Running) return false;
            IEnumerator e = null;
            switch (id)
            {
                case "neckstretch": e = Sculpted ? ClipAnim("Creep_LeanCorner", 1.3f, true) : NeckStretch(); break;
                case "spasm": e = Sculpted ? ClipAnim("Idle_Twitch", 2.2f, true) : Spasm(); break;
                case "point": e = Point(); break;
                case "wave": e = Wave(); break;
                case "headflip": e = Sculpted ? ClipAnim("Head_Snap180", 1f, true) : HeadFlip(); break;
                case "hands": e = LookAtHands(); break;
                case "rock": e = Rock(); break;
                case "knock": e = KnockHead(); break;
                case "laugh": e = Laugh(); break;
                case "shield": e = ShieldEyes(); break;
            }
            if (e == null) return false;
            StartCoroutine(Wrap(e));
            return true;
        }

        /// The sculpted model has real clips: use them instead of the primitive-rig tricks that tear it apart.
        bool Sculpted { get { var sk = robot != null ? robot.GetComponent<NBRobotSkin>() : null; return sk != null && sk.clips != null && sk.clips.Length > 0; } }

        IEnumerator ClipAnim(string clip, float speed, bool upper)
        {
            var sk = robot.GetComponent<NBRobotSkin>();
            if (sk == null || !sk.PlayClip(clip, -1f, upper)) yield break;
            sk.SetSpeed(speed);
            robot.PlayServo(0.8f);
            if (night != null) night.Spike(0.35f);
            while (sk.ClipPlaying) yield return null;
        }

        IEnumerator Wrap(IEnumerator e)
        {
            Playing = true;
            int pose = robot.PoseIndex;
            while (true)
            {
                bool broke = robot.Attacking || robot.Scripted || robot.Peeking || robot.PoseIndex != pose || !night.Running;
                if (broke) break;
                if (!e.MoveNext()) break;
                yield return e.Current;
            }
            body.neck.localPosition = neckBase;
            if (!robot.Attacking && !robot.Scripted && robot.PoseIndex == pose) yield return Restore(0.35f);
            robot.NeckOverride = false;
            Playing = false;
        }

        IEnumerator Restore(float dur)
        {
            float t = 0f;
            var p = body.CurrentPose;
            while (t < dur) { t += Time.deltaTime; body.ApplyPose(p, Mathf.Clamp01(Time.deltaTime * 8f)); yield return null; }
            body.ApplyPose(p, 1f);
        }

        /// Its neck slides up out of its body, slowly, while it keeps staring.
        IEnumerator NeckStretch()
        {
            robot.PlayServo(0.5f);
            robot.Voice.pitch = 0.5f;
            float t = 0f;
            while (t < 5f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 3.5f));
                body.neck.localPosition = neckBase + Vector3.up * k * 0.32f;
                body.head.localRotation = Quaternion.Euler(body.HeadPitchBase - 10f * k, 0, body.HeadTiltBase + Mathf.Sin(t * 1.3f) * 12f * k);
                yield return null;
            }
            robot.Voice.pitch = 1f;
            robot.PlayGlitch(0.5f);
            // snap back down
            float s = 0f;
            Vector3 from = body.neck.localPosition;
            while (s < 0.12f) { s += Time.deltaTime; body.neck.localPosition = Vector3.Lerp(from, neckBase, s / 0.12f); yield return null; }
            NBStingers.At(NBStingers.Instance.clank, body.neck.position, 0.7f);
        }

        /// A violent electrical seizure through every joint.
        IEnumerator Spasm()
        {
            robot.PlayGlitch(0.9f);
            NBStingers.At(NBStingers.Instance.sparks, body.torso.position, 0.6f);
            float t = 0f, step = 0f;
            while (t < 1.6f)
            {
                t += Time.deltaTime; step += Time.deltaTime;
                if (step > 0.045f)
                {
                    step = 0f;
                    float a = 25f;
                    body.torso.localRotation *= Quaternion.Euler(Random.Range(-a, a) * 0.3f, Random.Range(-a, a) * 0.3f, 0);
                    body.shoulderL.localRotation = Quaternion.Euler(Random.Range(-140f, 20f), Random.Range(-40f, 40f), Random.Range(-40f, 10f));
                    body.shoulderR.localRotation = Quaternion.Euler(Random.Range(-140f, 20f), Random.Range(-40f, 40f), Random.Range(-10f, 40f));
                    body.elbowL.localRotation = Quaternion.Euler(Random.Range(-120f, 0f), 0, 0);
                    body.elbowR.localRotation = Quaternion.Euler(Random.Range(-120f, 0f), 0, 0);
                    body.head.localRotation = Quaternion.Euler(Random.Range(-40f, 30f), Random.Range(-30f, 30f), Random.Range(-70f, 70f));
                    foreach (var f in body.fingers) f.localRotation = Quaternion.Euler(Random.Range(-90f, 20f), 0, 0);
                    body.ApplyPose(body.CurrentPose, 0.15f); // keeps it from drifting too far
                }
                yield return null;
            }
        }

        /// Slowly raises one arm and points straight at you. Holds it.
        IEnumerator Point()
        {
            robot.PlayServo(0.4f);
            float t = 0f;
            Quaternion from = body.shoulderR.localRotation, fromE = body.elbowR.localRotation;
            while (t < 6f)
            {
                t += Time.deltaTime;
                Vector3 dir = body.torso.InverseTransformDirection((CamPos - body.shoulderR.position).normalized);
                var aim = Quaternion.FromToRotation(Vector3.down, dir);
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 2.5f));
                body.shoulderR.localRotation = Quaternion.Slerp(from, aim, k);
                body.elbowR.localRotation = Quaternion.Slerp(fromE, Quaternion.identity, k);
                for (int i = body.fingers.Count / 2; i < body.fingers.Count; i++)
                    body.fingers[i].localRotation = Quaternion.Euler(i % 4 == 0 ? 0f : -70f * k, 0, 0); // one finger out
                body.head.localRotation = Quaternion.Euler(body.HeadPitchBase, 0, body.HeadTiltBase + 25f * k);
                yield return null;
            }
        }

        /// A slow, friendly wave. It's worse than it sounds.
        IEnumerator Wave()
        {
            night.Say("v_hello");
            float t = 0f;
            Quaternion from = body.shoulderR.localRotation;
            while (t < 5f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 1.2f)) * Mathf.SmoothStep(0, 1, Mathf.Clamp01((5f - t) / 0.8f));
                var up = Quaternion.Euler(-160f, 0, 18f + Mathf.Sin(t * 3.2f) * 22f);
                body.shoulderR.localRotation = Quaternion.Slerp(from, up, k);
                body.elbowR.localRotation = Quaternion.Euler(-25f * k, 0, 0);
                body.head.localRotation = Quaternion.Euler(body.HeadPitchBase, 0, body.HeadTiltBase + Mathf.Sin(t * 1.6f) * 18f);
                yield return null;
            }
        }

        /// Head rolls all the way upside down, keeps smiling.
        IEnumerator HeadFlip()
        {
            robot.NeckOverride = true;
            robot.PlayServo(0.6f);
            float t = 0f;
            while (t < 4.5f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 2.2f));
                robot.NeckOverrideRotation = Quaternion.Euler(0, 0, 180f * k + Mathf.Sin(t * 20f) * 2f * k);
                yield return null;
            }
            robot.PlayGlitch(0.5f);
            robot.NeckOverrideRotation = Quaternion.identity;
            yield return new WaitForSeconds(0.25f);
        }

        /// It lifts its hands and stares at them, flexing the fingers. Then looks up at you.
        IEnumerator LookAtHands()
        {
            float t = 0f;
            while (t < 6f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 1.5f));
                body.shoulderL.localRotation = Quaternion.Slerp(body.shoulderL.localRotation, Quaternion.Euler(-60f, 0, 15f), k * 0.1f);
                body.shoulderR.localRotation = Quaternion.Slerp(body.shoulderR.localRotation, Quaternion.Euler(-60f, 0, -15f), k * 0.1f);
                body.elbowL.localRotation = Quaternion.Slerp(body.elbowL.localRotation, Quaternion.Euler(-70f, 0, 0), k * 0.1f);
                body.elbowR.localRotation = Quaternion.Slerp(body.elbowR.localRotation, Quaternion.Euler(-70f, 0, 0), k * 0.1f);
                for (int i = 0; i < body.fingers.Count; i++)
                    body.fingers[i].localRotation = Quaternion.Euler(-45f - 40f * Mathf.Sin(t * 4f + i * 0.7f), 0, 0);
                bool lookUp = t > 4.6f;
                body.head.localRotation = Quaternion.Slerp(body.head.localRotation,
                    lookUp ? Quaternion.Euler(body.HeadPitchBase - 5f, 0, body.HeadTiltBase) : Quaternion.Euler(45f, 0, 10f), Time.deltaTime * (lookUp ? 14f : 3f));
                if (lookUp && t - Time.deltaTime <= 4.6f) { robot.PlayServo(0.3f); night.Say("v_whatami"); }
                yield return null;
            }
        }

        /// Rocks back and forth, humming.
        IEnumerator Rock()
        {
            float t = 0f;
            Quaternion baseT = body.torso.localRotation;
            robot.Voice.PlayOneShot(NBStingers.Instance.laugh, 0.2f);
            while (t < 7f)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t) * Mathf.Clamp01(7f - t);
                body.torso.localRotation = baseT * Quaternion.Euler(Mathf.Sin(t * 2.4f) * 14f * k, 0, 0);
                yield return null;
            }
        }

        /// Hits its own head with its fist. Clang. Clang. Clang.
        IEnumerator KnockHead()
        {
            for (int i = 0; i < 3; i++)
            {
                float t = 0f;
                while (t < 0.45f)
                {
                    t += Time.deltaTime;
                    float k = Mathf.Sin(Mathf.Clamp01(t / 0.45f) * Mathf.PI);
                    body.shoulderR.localRotation = Quaternion.Euler(-150f * k, 0, -30f * k);
                    body.elbowR.localRotation = Quaternion.Euler(-110f * k, 0, 0);
                    yield return null;
                }
                NBStingers.At(NBStingers.Instance.clank, body.head.position, 0.9f, 12f, Random.Range(0.9f, 1.1f));
                body.head.localRotation = Quaternion.Euler(body.HeadPitchBase + 12f, 0, body.HeadTiltBase - 20f);
                yield return new WaitForSeconds(0.25f);
            }
        }

        IEnumerator Laugh()
        {
            robot.Voice.PlayOneShot(NBStingers.Instance.laugh, 0.9f);
            float t = 0f;
            Quaternion baseT = body.torso.localRotation;
            while (t < 2f)
            {
                t += Time.deltaTime;
                body.torso.localRotation = baseT * Quaternion.Euler(Mathf.Abs(Mathf.Sin(t * 10f)) * -8f, 0, 0);
                body.head.localRotation = Quaternion.Euler(body.HeadPitchBase - 25f, 0, body.HeadTiltBase + Mathf.Sin(t * 10f) * 6f);
                yield return null;
            }
        }

        /// Flashlight in its face: it raises an arm against the light.
        IEnumerator ShieldEyes()
        {
            float t = 0f;
            while (t < 2.2f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / 0.35f));
                body.shoulderL.localRotation = Quaternion.Slerp(body.shoulderL.localRotation, Quaternion.Euler(-120f, 30f, 30f), k * 0.3f);
                body.elbowL.localRotation = Quaternion.Slerp(body.elbowL.localRotation, Quaternion.Euler(-95f, 0, 0), k * 0.3f);
                body.head.localRotation = Quaternion.Slerp(body.head.localRotation, Quaternion.Euler(20f, 25f, -15f), k * 0.3f);
                yield return null;
            }
        }

        // ---------------- locomotion (robot must be Scripted) ----------------

        /// One frame of a stop-motion walk or crawl. phase in radians.
        public void Gait(float phase, bool crawl)
        {
            if (!Bind()) return;
            float s = Mathf.Sin(phase), c = Mathf.Cos(phase);
            if (!crawl)
            {
                body.hips.localPosition = new Vector3(0, 0.95f - Mathf.Abs(c) * 0.03f, 0);
                body.torso.localRotation = Quaternion.Euler(14f, s * 6f, 0);
                body.hipL.localRotation = Quaternion.Euler(-28f * s, 0, -3f);
                body.hipR.localRotation = Quaternion.Euler(28f * s, 0, 3f);
                body.kneeL.localRotation = Quaternion.Euler(Mathf.Max(0f, 45f * c), 0, 0);
                body.kneeR.localRotation = Quaternion.Euler(Mathf.Max(0f, -45f * c), 0, 0);
                body.shoulderL.localRotation = Quaternion.Euler(-35f + 30f * s, 0, -8f); // arms half raised: reaching
                body.shoulderR.localRotation = Quaternion.Euler(-35f - 30f * s, 0, 8f);
                body.elbowL.localRotation = Quaternion.Euler(-20f, 0, 0);
                body.elbowR.localRotation = Quaternion.Euler(-20f, 0, 0);
            }
            else
            {
                body.hips.localPosition = new Vector3(0, 0.42f, 0);
                body.torso.localRotation = Quaternion.Euler(78f, s * 8f, 0);
                body.hipL.localRotation = Quaternion.Euler(-95f - 18f * s, 0, -12f);
                body.hipR.localRotation = Quaternion.Euler(-95f + 18f * s, 0, 12f);
                body.kneeL.localRotation = Quaternion.Euler(115f, 0, 0);
                body.kneeR.localRotation = Quaternion.Euler(115f, 0, 0);
                body.shoulderL.localRotation = Quaternion.Euler(-70f + 25f * s, 0, -10f);
                body.shoulderR.localRotation = Quaternion.Euler(-70f - 25f * s, 0, 10f);
                body.elbowL.localRotation = Quaternion.Euler(-10f + 15f * c, 0, 0);
                body.elbowR.localRotation = Quaternion.Euler(-10f - 15f * c, 0, 0);
            }
        }

        /// Keep the head on the player while moving (with a crawl the torso is horizontal).
        public void StareAtPlayer(bool crawl, float wobble = 1f)
        {
            if (!Bind()) return;
            Vector3 local = body.neck.parent.InverseTransformPoint(CamPos);
            var look = Quaternion.LookRotation(local.normalized, crawl ? Vector3.forward : Vector3.up).eulerAngles;
            float yaw = Mathf.Clamp(Mathf.DeltaAngle(0, look.y), -85f, 85f);
            float pitch = Mathf.Clamp(Mathf.DeltaAngle(0, look.x), -85f, 85f);
            body.neck.localRotation = Quaternion.Euler(pitch * 0.6f, yaw, 0);
            body.head.localRotation = Quaternion.Euler(pitch * 0.4f + Random.Range(-3f, 3f) * wobble, Random.Range(-3f, 3f) * wobble, Random.Range(-8f, 8f) * wobble);
        }

        /// Walks (or crawls) to a point, jerky and stop-motion. Returns when there or when abort() says so.
        public IEnumerator WalkTo(Vector3 target, float speed, bool crawl, System.Func<bool> abort = null)
        {
            if (!Bind()) yield break;
            float phase = 0f, step = 0f, stepTimer = 0f;
            target.y = 0f;
            NBRobotSkin.TryLoop(robot, crawl ? "Crawl_Spider" : "Walk_Stalk", Mathf.Clamp(speed * 1.4f, 0.6f, 2f));
            while (true)
            {
                if (abort != null && abort()) { NBRobotSkin.TryStop(robot); yield break; }
                Vector3 pos = robot.transform.position; pos.y = 0f;
                Vector3 d = target - pos;
                if (d.magnitude < 0.08f) break;
                stepTimer += Time.deltaTime;
                if (stepTimer >= 0.07f)
                {
                    float dt = stepTimer; stepTimer = 0f;
                    Vector3 dir = d.normalized;
                    robot.transform.rotation = Quaternion.Slerp(robot.transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 0.6f);
                    robot.transform.position = Vector3.MoveTowards(pos, target, speed * dt);
                    phase += dt * speed * (crawl ? 5f : 5.5f);
                    Gait(phase, crawl);
                    StareAtPlayer(crawl, 0.5f);
                    step += dt * speed;
                    if (step > (crawl ? 0.35f : 0.55f))
                    {
                        step = 0f;
                        NBStingers.At(NBStingers.Instance.metalStep, robot.transform.position, crawl ? 0.6f : 0.9f, 14f, Random.Range(0.85f, 1.1f));
                    }
                }
                yield return null;
            }
            NBRobotSkin.TryStop(robot);
        }
    }
}
