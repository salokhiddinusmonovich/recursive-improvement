using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Drives a skinned model (the sculpted UNIT-7) from the primitive joint rig of NBRobotBody.
    /// The primitive rig stays the "control rig" (its renderers are hidden), so every pose, head turn
    /// and scare that rotates those joints moves the real model too:
    ///   bone.rotation = control.rotation * offset, offset captured with both rigs in their rest pose.
    [ExecuteAlways]
    [DefaultExecutionOrder(1000)]
    public class NBRobotSkin : MonoBehaviour
    {
        public Transform[] controls;
        public Transform[] bones;
        public Quaternion[] offsets;
        public Transform hipsControl, hipsBone;
        public Vector3 hipsLocalOffset;

        void LateUpdate() { Sync(); }

        public void Sync()
        {
            if (controls == null || bones == null || offsets == null) return;
            if (hipsControl != null && hipsBone != null) hipsBone.position = hipsControl.TransformPoint(hipsLocalOffset);
            for (int i = 0; i < controls.Length; i++)
                if (controls[i] != null && bones[i] != null) bones[i].rotation = controls[i].rotation * offsets[i];
        }

        /// Call with the control rig in its rest pose (all mapped joints at identity) and the model in bind pose.
        public void Bind(List<Transform> ctrl, List<Transform> bn, Transform hipsCtrl, Transform hipsBn)
        {
            controls = ctrl.ToArray();
            bones = bn.ToArray();
            offsets = new Quaternion[controls.Length];
            for (int i = 0; i < controls.Length; i++)
                offsets[i] = Quaternion.Inverse(controls[i].rotation) * bones[i].rotation;
            hipsControl = hipsCtrl; hipsBone = hipsBn;
            if (hipsCtrl != null && hipsBn != null) hipsLocalOffset = hipsCtrl.InverseTransformPoint(hipsBn.position);
        }
    }
}
