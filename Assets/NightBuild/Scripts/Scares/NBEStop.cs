using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// The red emergency stop on UNIT-7's back. Freeze it with the flash, get behind it, hold [E].
    /// It works twice. The second time, UNIT-7 makes sure there won't be a third.
    public class NBEStop : MonoBehaviour
    {
        public static NBEStop Instance { get; private set; }
        public int usesLeft = 2;
        NBNightManager night;
        Transform button;
        NBUsable usable;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        void Build()
        {
            var robot = night.robot;
            if (robot == null || robot.Body == null || robot.Body.torso == null) return;
            var red = NBMat.Emissive(new Color(0.8f, 0.05f, 0.03f), new Color(1f, 0.05f, 0.02f), 0.5f);
            var yellow = NBMat.Lit(new Color(0.9f, 0.75f, 0.05f), 0f, 0.4f);
            button = new GameObject("EStop").transform;
            button.SetParent(robot.Body.torso, false);
            button.localPosition = new Vector3(0, 0.38f, -0.1f);
            NBProp.Cyl("Collar", button, Vector3.zero, new Vector3(0.07f, 0.008f, 0.07f), yellow, new Vector3(90, 0, 0));
            NBProp.Cyl("Button", button, new Vector3(0, 0, -0.012f), new Vector3(0.045f, 0.012f, 0.045f), red, new Vector3(90, 0, 0));
            usable = button.gameObject.AddComponent<NBUsable>();
            usable.range = 1.4f;
            usable.holdSeconds = 1.1f;
            usable.canUse = CanPress;
            usable.promptFunc = () => NBLoc.T("sc_estop");
            usable.onUse = Press;
        }

        bool CanPress()
        {
            var robot = night.robot;
            if (robot == null || robot.Attacking || usesLeft <= 0) return false;
            bool frozen = robot.FreezeTime > 0f || (NBChase.Instance != null && NBChase.Instance.Active && NBChase.Instance.Stunned);
            if (!frozen) return false;
            Vector3 toPlayer = night.player.transform.position - robot.transform.position; toPlayer.y = 0;
            return Vector3.Dot(robot.transform.forward, toPlayer.normalized) < -0.2f; // you're behind it
        }

        void Press()
        {
            usesLeft--;
            var robot = night.robot;
            NBStingers.At(NBStingers.Instance.fuseClunk, button.position, 1f, 10f);
            robot.PlayGlitch(1f);
            night.PlayPowerDown();
            night.AddAwareness(-0.05f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("estop");
            if (NBChase.Instance != null && NBChase.Instance.Active) NBChase.Instance.EndChase(false);
            else StartCoroutine(Reset(robot));
            StartCoroutine(After());
        }

        IEnumerator Reset(NBRobot robot)
        {
            night.ForceBlackout(0.6f);
            yield return new WaitForSeconds(0.15f);
            if (!robot.Scripted && !robot.Attacking) robot.SnapTo(0);
        }

        IEnumerator After()
        {
            yield return new WaitForSeconds(4f);
            if (!night.Running) yield break;
            if (usesLeft == 1) night.Say("v_estop1");
            else
            {
                night.Say("v_estop2");
                if (button != null) { NBStingers.At(NBStingers.Instance.sparks, button.position, 0.8f, 10f); Destroy(button.gameObject); }
            }
        }

        void Update()
        {
            if (night == null) return;
            if (button == null && usesLeft > 0 && night.robot != null && night.robot.Body != null && night.robot.Body.IsBuilt) Build();
        }
    }
}
