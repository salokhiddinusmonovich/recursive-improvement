using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// The rules break: UNIT-7 comes for you even while you watch (slower when watched, much faster when not).
    /// Ways out: camera flash (stuns it), hide under the desk (it starts searching), reset the breaker
    /// if the chase began in a blackout, or just survive until it gives up.
    public class NBChase : MonoBehaviour
    {
        public static NBChase Instance { get; private set; }
        public float seenSpeed = 1.0f;
        public float unseenSpeed = 2.1f;
        public float crawlBonus = 0.35f;
        public float catchDistance = 0.8f;
        public float maxDuration = 38f;

        public bool Active { get; private set; }
        public bool Crawling { get; private set; }
        public float Distance { get; private set; } = 99f;
        public float Elapsed { get; private set; }

        NBNightManager night;
        float stun, stepTimer, phase, footDist;
        bool endRequested, endByPower;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        public bool Stunned => Active && stun > 0f;
        Vector3 decoyPos; float decoyLeft;
        /// A thrown bolt: it goes for the noise for a few seconds instead of you.
        public void Distract(Vector3 pos, float seconds) { decoyPos = pos; decoyLeft = seconds; }

        public void Stun(float seconds) { stun = Mathf.Max(stun, seconds); }
        public void EndChase(bool byPower) { if (Active) { endRequested = true; endByPower = byPower; } }

        public void StartChase(bool crawl, string why)
        {
            if (Active || night == null || night.robot == null || night.robot.Attacking) return;
            StartCoroutine(Run(crawl));
        }

        /// Breaker trips, darkness, then it comes. Ends when you reset the breaker.
        public IEnumerator Hunt(bool crawl)
        {
            var fuse = NBFuseBox.Instance;
            if (fuse == null || night.robot == null || night.robot.Scripted || night.robot.Attacking) yield break;
            if (NBStraps.Instance != null) NBStraps.Instance.Break();
            fuse.Trip();
            NBStingers.Instance.Play(NBSting.Drop, 0.8f);
            yield return new WaitForSeconds(2.5f);
            if (!night.Running) yield break;
            night.robot.PlayGlitch(1f);
            night.Say(crawl ? "v_fasterway" : "v_playgame");
            if (NBDirector.Instance != null) NBDirector.Instance.Hint(NBLoc.T("sc_hint_hunt"), 6f);
            yield return new WaitForSeconds(1.2f);
            StartChase(crawl, "hunt");
            while (Active) yield return null;
        }

        IEnumerator Run(bool crawl)
        {
            var robot = night.robot;
            var anims = NBRobotAnims.Instance;
            var st = NBStingers.Instance;
            Active = true; Crawling = crawl; Elapsed = 0f; endRequested = false; stun = 0f;
            robot.Scripted = true;
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);
            st.DroneTarget = 1f;
            st.Play(NBSting.Shriek, 0.8f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("chase-start");
            robot.Voice.PlayOneShot(robot.screamClip, 0.35f);

            bool caught = false, toSearch = false;
            while (night.State == NBNightManager.GameState.Playing && !night.InCutscene)
            {
                float dt = Time.deltaTime;
                Elapsed += dt;
                if (endRequested || Elapsed > maxDuration) break;
                if (NBHiding.Hidden) { toSearch = true; break; }

                Vector3 me = robot.transform.position; me.y = 0f;
                Vector3 target = night.player.transform.position; target.y = 0f;
                Distance = Vector3.Distance(me, target);
                if (decoyLeft > 0f) { decoyLeft -= dt; target = decoyPos; target.y = 0f; if (Vector3.Distance(me, target) < 0.4f) decoyLeft = 0f; }
                if (Distance < catchDistance && stun <= 0f) { caught = true; break; }

                bool seen = robot.IsSeenByPlayer();
                if (stun > 0f)
                {
                    stun -= dt;
                    NBRobotSkin.TryStop(robot);
                    // frozen and twitching
                    if (Random.value < 0.08f) anims.StareAtPlayer(crawl, 3f);
                    yield return null;
                    continue;
                }

                stepTimer += dt;
                if (stepTimer >= 0.065f)
                {
                    float sdt = stepTimer; stepTimer = 0f;
                    float speed = (seen ? seenSpeed : unseenSpeed) + (crawl ? crawlBonus : 0f);
                    speed *= Mathf.Lerp(0.85f, 1.15f, Elapsed / maxDuration);
                    Vector3 dir = Steer(me, (target - me).normalized);
                    robot.transform.rotation = Quaternion.Slerp(robot.transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 0.5f);
                    robot.transform.position = NBRoom.Clamp(me + dir * speed * sdt);
                    phase += sdt * speed * 5.5f;
                    anims.Gait(phase, crawl);
                    NBRobotSkin.TryLoop(robot, crawl ? "Crawl_Spider" : "Walk_Stalk", Mathf.Clamp(speed, 0.8f, 2.2f));
                    anims.StareAtPlayer(crawl, 0.6f);
                    footDist += speed * sdt;
                    if (footDist > (crawl ? 0.32f : 0.5f))
                    {
                        footDist = 0f;
                        NBStingers.At(st.metalStep, robot.transform.position, 1f, 16f, Random.Range(0.8f, 1.15f));
                    }
                }
                // lights stutter when it's close
                if (Distance < 1.8f) night.Spike(0.35f);
                yield return null;
            }

            Active = false;
            NBRobotSkin.TryStop(robot);
            Distance = 99f;
            st.DroneTarget = 0f;

            if (night.InCutscene)
            {
                // a cutscene took over the robot: leave it alone
            }
            else if (caught)
            {
                robot.Scripted = false;
                robot.StartAttack();
            }
            else if (toSearch && NBHiding.Instance != null && night.Running)
            {
                robot.Scripted = false; // Search() takes over
                if (NBDirector.Instance != null) NBDirector.Instance.Lock(false);
                StartCoroutine(NBHiding.Instance.Search());
                yield break;
            }
            else if (night.State == NBNightManager.GameState.Playing)
            {
                // it gives up: lights blink and it's back where it started
                if (endByPower) { robot.PlayGlitch(0.8f); night.Say("v_notfair"); }
                night.ForceBlackout(0.45f);
                yield return new WaitForSeconds(0.1f);
                robot.Scripted = false;
                robot.SnapTo(Random.Range(0, 2));
            }
            else if (!night.InCutscene) robot.Scripted = false;
            if (NBDirector.Instance != null) { NBDirector.Instance.Lock(false); NBDirector.Instance.Note(caught ? "chase-caught" : "chase-survived"); }
        }

        /// Cheap obstacle avoidance: try straight, then fan out left/right.
        static Vector3 Steer(Vector3 from, Vector3 dir)
        {
            Vector3 origin = from + Vector3.up * 0.5f;
            float[] angles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };
            foreach (var a in angles)
            {
                Vector3 d = Quaternion.Euler(0, a, 0) * dir;
                if (!Physics.SphereCast(origin, 0.22f, d, out _, 0.55f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return d;
            }
            return dir;
        }
    }
}
