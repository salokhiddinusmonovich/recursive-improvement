using UnityEngine;

namespace NightBuild
{
    public enum NBPose { Sit, Stand, Lean, Crouch, Reach }

    /// A spot the robot can be at. Put them in order: index 0 is the chair, the last one is right behind the player's desk.
    public class NBPosePoint : MonoBehaviour
    {
        public NBPose pose = NBPose.Stand;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.6f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.4f));
            Gizmos.DrawLine(transform.position + Vector3.up * 1.6f, transform.position + Vector3.up * 1.6f + transform.forward * 0.5f);
        }
    }
}
