using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// [C] crawl under the desk. UNIT-7 won't attack you while you hide... it comes looking instead.
    /// When it crouches down next to the desk, hold your breath until it leaves.
    public class NBHiding : MonoBehaviour
    {
        public static NBHiding Instance { get; private set; }
        public static bool Hidden => Instance != null && Instance.hidden;
        public float enterDistance = 1.35f;
        public float eyeUnderDesk = 0.55f;
        public float maxHideSeconds = 32f;

        public bool Searching { get; private set; }
        /// 0..1, how close it is to finding you during a search.
        public float Suspicion { get; private set; }
        public float HiddenTime { get; private set; }

        NBNightManager night;
        bool hidden;
        float atLastPointHidden;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        public bool CanHide()
        {
            if (night == null || night.player == null || !night.Running || night.TerminalOpen || hidden) return false;
            if (NBChase.Instance != null && NBChase.Instance.Active && NBChase.Instance.Distance < 1.6f) return false;
            Vector3 p = night.player.transform.position;
            return Vector2.Distance(new Vector2(p.x, p.z), new Vector2(NBRoom.DeskFront.x, NBRoom.DeskFront.z)) < enterDistance;
        }

        void Update()
        {
            if (night == null || night.player == null) return;
            if (hidden && (night.State != NBNightManager.GameState.Playing || night.InCutscene)) { if (!Searching) Exit(); return; }
            if (!night.Running) return;

            if (NBInputX.Pressed(NBAct.Hide))
            {
                if (hidden) { if (!Searching) Exit(); }
                else if (CanHide()) Enter();
            }
            if (!hidden) { if (night.robot != null) night.robot.HoldAttack = false; return; }

            HiddenTime += Time.deltaTime;
            var robot = night.robot;
            if (robot == null || Searching) return;
            robot.HoldAttack = true;
            atLastPointHidden = robot.AtLastPoint ? atLastPointHidden + Time.deltaTime : 0f;
            if (atLastPointHidden > 2.5f || HiddenTime > maxHideSeconds)
            {
                if (HiddenTime > maxHideSeconds) night.Say("v_hearbreath");
                StartCoroutine(Search());
            }
        }

        void Enter()
        {
            var p = night.player;
            hidden = true;
            HiddenTime = 0f;
            p.SetCollision(false);
            p.MoveLocked = true;
            p.Teleport(NBRoom.UnderDesk, 180f, 8f);
            p.EyeOffset = eyeUnderDesk - p.eyeHeight;
            NBStingers.Instance.Ui(NBStingers.Instance.paper, 0.4f);
            if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOff();
            if (NBDirector.Instance != null) NBDirector.Instance.Note("hide");
        }

        public void Exit()
        {
            if (!hidden) return;
            var p = night.player;
            hidden = false;
            p.Teleport(NBRoom.DeskFront + Vector3.up * 0.05f);
            p.SetCollision(true);
            p.MoveLocked = false;
            p.EyeOffset = 0f;
            if (night.robot != null) night.robot.HoldAttack = false;
        }

        /// It walks to the desk, crouches, and looks underneath. Breathe and it finds you.
        public IEnumerator Search()
        {
            var robot = night.robot;
            var anims = NBRobotAnims.Instance;
            var st = NBStingers.Instance;
            if (robot == null || anims == null || Searching || robot.Attacking) yield break;
            Searching = true;
            Suspicion = 0f;
            robot.Scripted = true;
            robot.HoldAttack = false;
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(true);

            // too far? it "blinks" closer first
            Vector3 stand = NBRoom.DeskFront + new Vector3(-0.15f, 0f, -0.15f);
            if (Vector3.Distance(robot.transform.position, stand) > 3.2f)
            {
                night.ForceBlackout(0.35f);
                yield return new WaitForSeconds(0.1f);
                robot.transform.position = NBRoom.Clamp(stand + new Vector3(-1.2f, 0, -1.8f));
            }
            st.DroneTarget = 1f;
            yield return anims.WalkTo(stand, 0.8f, false, () => !night.Running);
            if (!night.Running) { End(); yield break; }

            // face the desk and crouch to look under it
            robot.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            robot.PlayServo(0.7f);
            st.Play(NBSting.Riser, 0.5f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("search-start");
            yield return robot.AnimatePose(NBPose.Crouch, 1.2f, true);

            var body = robot.Body;
            float t = 0f, dur = Random.Range(6.5f, 8.5f);
            bool caught = false;
            while (t < dur && night.Running)
            {
                t += Time.deltaTime;
                // head turns sideways and dips toward the gap under the desk
                body.torso.localRotation = Quaternion.Slerp(body.torso.localRotation, Quaternion.Euler(70f, 0, 0), Time.deltaTime * 2f);
                anims.StareAtPlayer(false, 0.3f);
                body.head.localRotation *= Quaternion.Euler(0, 0, 70f * Mathf.Clamp01(t / 2f));
                var br = NBBreath.Instance;
                bool holding = br != null && br.Holding;
                bool gasped = br != null && Time.time - br.LastGaspTime < 0.5f;
                if (NBThrow.RecentDecoy(0.3f, 2.5f)) { if (NBDirector.Instance != null) NBDirector.Instance.Note("decoy"); break; }
                if (gasped) { Suspicion = 1f; }
                else Suspicion += Time.deltaTime * (holding ? 0.01f : 0.28f);
                if (Suspicion >= 1f) { caught = true; break; }
                yield return null;
            }

            if (!night.Running) { End(); yield break; }
            if (caught)
            {
                Searching = false;
                robot.Scripted = false;
                night.Say("v_foundyou");
                st.Play(NBSting.Hit, 1f);
                robot.StartAttack();
                if (NBDirector.Instance != null) NBDirector.Instance.Lock(false);
                yield break;
            }

            // it gives up
            robot.PlayServo(0.6f);
            yield return robot.AnimatePose(NBPose.Stand, 0.8f, true);
            night.Say("v_nothere");
            if (NBDirector.Instance != null) NBDirector.Instance.Note("search-safe");
            Vector3 away = NBRoom.Clamp(robot.transform.position + new Vector3(-1.5f, 0, -1.6f));
            yield return anims.WalkTo(away, 0.7f, false, () => !night.Running);
            night.ForceBlackout(0.4f);
            yield return new WaitForSeconds(0.1f);
            End();
            robot.SnapTo(Random.Range(1, 3));
            HiddenTime = 0f;
        }

        void End()
        {
            var robot = night.robot;
            Searching = false;
            Suspicion = 0f;
            if (robot != null && !night.InCutscene) robot.Scripted = false;
            if (NBDirector.Instance != null) NBDirector.Instance.Lock(false);
        }
    }
}
