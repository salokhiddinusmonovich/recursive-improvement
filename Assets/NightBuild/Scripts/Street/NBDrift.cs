using UnityEngine;

namespace NightBuild
{
    /// Slowly drifts its children (fog banks) across the street, wrapping around.
    public class NBDrift : MonoBehaviour
    {
        public Vector3 velocity = new Vector3(0.35f, 0f, 0.05f);
        public float wrapX = 40f;
        Transform[] kids; Vector3[] basePos;
        void Start()
        {
            kids = new Transform[transform.childCount]; basePos = new Vector3[kids.Length];
            for (int i = 0; i < kids.Length; i++) { kids[i] = transform.GetChild(i); basePos[i] = kids[i].position; }
        }
        void Update()
        {
            float t = Time.time;
            for (int i = 0; i < kids.Length; i++)
            {
                Vector3 p = basePos[i] + velocity * t * (0.7f + (i % 5) * 0.12f);
                p.x = basePos[i].x + Mathf.Repeat(p.x - basePos[i].x + wrapX, wrapX * 2f) - wrapX;
                kids[i].position = new Vector3(p.x, basePos[i].y, p.z);
            }
        }
    }
}
