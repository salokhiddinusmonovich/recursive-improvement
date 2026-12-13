using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Ratchet straps by UNIT-7's chair. While it sits there and you watch it, hold [E] to strap it down:
    /// it can't move for a while. Then it snaps them.
    public class NBStraps : MonoBehaviour
    {
        public static NBStraps Instance { get; private set; }
        public int straps = 2;
        public float holdTime = 70f;
        public bool Active { get; private set; }
        static readonly Vector3 ChairPos = new Vector3(-1.9f, 0f, -2.3f);
        NBNightManager night;
        GameObject visual;
        float left;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var black = NBMat.Lit(new Color(0.05f, 0.05f, 0.06f), 0f, 0.3f);
            var orange = NBMat.Lit(new Color(0.9f, 0.4f, 0.05f), 0f, 0.4f);
            var coil = new GameObject("StrapCoil").transform;
            coil.position = ChairPos + new Vector3(0.45f, 0f, 0.3f);
            NBProp.Cyl("Coil", coil, new Vector3(0, 0.04f, 0), new Vector3(0.18f, 0.04f, 0.18f), orange);
            NBProp.Box("Ratchet", coil, new Vector3(0.05f, 0.09f, 0), new Vector3(0.08f, 0.03f, 0.05f), black, false);
            var u = coil.gameObject.AddComponent<NBUsable>();
            u.range = 2.2f;
            u.holdSeconds = 2.5f;
            u.canUse = () => !Active && straps > 0 && night.robot != null && night.robot.PoseIndex == 0 && night.robot.IsSeenByPlayer() && !night.robot.Scripted;
            u.promptFunc = () => NBLoc.T("sc_strap", straps);
            u.onUse = Strap;
        }

        void Strap()
        {
            var robot = night.robot;
            straps--;
            Active = true;
            left = holdTime * Mathf.Lerp(1f, 0.55f, night.Awareness);
            robot.FreezeTime = left;
            NBStingers.At(NBStingers.Instance.lockClick, robot.transform.position + Vector3.up, 1f, 8f, 0.7f);
            var black = NBMat.Lit(new Color(0.9f, 0.4f, 0.05f), 0f, 0.4f);
            visual = new GameObject("Straps");
            visual.transform.SetParent(robot.Body.torso, false);
            NBProp.Box("StrapChest", visual.transform, new Vector3(0, 0.3f, 0), new Vector3(0.36f, 0.04f, 0.26f), black, false);
            NBProp.Box("StrapWaist", visual.transform, new Vector3(0, 0.05f, 0), new Vector3(0.36f, 0.04f, 0.24f), black, false);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("strapped");
        }

        void Update()
        {
            if (!Active || night == null) return;
            var robot = night.robot;
            left -= Time.deltaTime;
            if (robot.PoseIndex != 0 || robot.Scripted || robot.Attacking) { Clear(false); return; }
            robot.FreezeTime = Mathf.Max(robot.FreezeTime, 0.5f);
            if (left <= 0f) StartCoroutine(Snap());
        }

        IEnumerator Snap()
        {
            Active = false;
            var robot = night.robot;
            if (NBRobotAnims.Instance != null) NBRobotAnims.Instance.Play("spasm");
            NBStingers.At(NBStingers.Instance.doorBang, robot.transform.position + Vector3.up, 0.9f, 12f, 1.4f);
            yield return new WaitForSeconds(0.8f);
            Clear(true);
            if (night.Running) night.Say("v_straps");
        }

        public void Break() { if (Active) StartCoroutine(Snap()); }

        void Clear(bool snapped)
        {
            Active = false;
            if (night.robot != null) night.robot.FreezeTime = 0f;
            if (visual != null) Destroy(visual);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("straps-broke");
        }
    }
}
