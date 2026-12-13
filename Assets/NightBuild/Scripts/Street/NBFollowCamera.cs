using UnityEngine;

namespace NightBuild
{
    /// Keeps a drizzle particle box around the camera.
    public class NBFollowCamera : MonoBehaviour
    {
        public Vector3 offset = new Vector3(0, 6f, 0);
        void LateUpdate() { var c = Camera.main; if (c != null) transform.position = c.transform.position + offset; }
    }
}
