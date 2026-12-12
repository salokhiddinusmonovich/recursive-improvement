using UnityEngine;

namespace NightBuild
{
    /// UNIT-7's spare left arm, lying on the workbench: a second copy of the robot model where only the ShoulderL
    /// chain stays visible (it is lifted out of the rig and the rest of the body is scaled to nothing).
    /// The opening scene picks it up and fits it to the robot (NBCinematics.FitArm).
    public class NBLooseArm : MonoBehaviour
    {
        public static NBLooseArm Instance;
        public Vector3 layPoint;          // where it rests on the bench (world)
        public Vector3 layDir = Vector3.right;
        public Transform Shoulder { get; private set; }
        Transform wrist, elbow;

        void Awake()
        {
            Instance = this;
            Transform hips = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "ShoulderL") Shoulder = t;
                else if (t.name == "WristL") wrist = t;
                else if (t.name == "ElbowL") elbow = t;
                else if (t.name == "Hips") hips = t;
            }
            if (Shoulder == null || hips == null) { enabled = false; return; }
            Shoulder.SetParent(transform, true);
            hips.localScale = Vector3.one * 1e-4f; hipsT = hips;
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;
            // lie flat on the bench, elbow slightly bent
            if (elbow != null) elbow.localRotation *= Quaternion.Euler(12f, 0, 0);
            Shoulder.rotation = Quaternion.FromToRotation(Along, layDir) * Shoulder.rotation;
            Shoulder.position += layPoint + Vector3.up * 0.035f - Mid;
        }

        public Vector3 Along => wrist != null ? (wrist.position - Shoulder.position).normalized : -Shoulder.up;
        public Vector3 Mid => wrist != null ? (Shoulder.position + wrist.position) * 0.5f : Shoulder.position;
        public Vector3 Upper => Shoulder.position + Along * 0.07f;     // where the right hand grabs (upper arm)
        public Vector3 Fore => elbow != null ? Vector3.Lerp(elbow.position, wrist != null ? wrist.position : elbow.position, 0.35f) : Shoulder.position + Along * 0.36f;

        Transform hipsT;
        void LateUpdate()
        {
            // the collapsed rest of the body sits inside the shoulder joint, so no skin triangle stretches across the room
            if (hipsT != null && Shoulder != null) hipsT.position = Shoulder.position;
        }

        /// 03:12: it lies on the desk, palm up.
        public void ShowOnDeskPalmUp(Vector3 at)
        {
            if (Shoulder == null) return;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            Shoulder.rotation = Quaternion.FromToRotation(Along, Vector3.left) * Shoulder.rotation;
            Shoulder.rotation = Quaternion.AngleAxis(180f, Along) * Shoulder.rotation;   // palm up
            Shoulder.position += at + Vector3.up * 0.035f - Mid;
        }

        public void Hide() { foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
    }
}
