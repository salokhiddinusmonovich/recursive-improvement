using System.Collections;
using UnityEngine;

namespace NightBuild
{
    public class NBBolt : MonoBehaviour
    {
        bool landed;
        void OnCollisionEnter(Collision c)
        {
            if (c.relativeVelocity.magnitude < 1f) return;
            NBStingers.At(NBStingers.Instance.clank, transform.position, landed ? 0.35f : 0.9f, 14f, Random.Range(1.3f, 1.7f));
            if (!landed) { landed = true; NBThrow.MakeNoise(transform.position); }
        }
    }
}
