using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Drops a point onto whatever surface is below it, so set pieces sit on the real props.
    public static class NBSurface
    {
        public static Vector3 Snap(Vector3 p, float above = 0.6f)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * above, Vector3.down, above + 1.5f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
                if (h.collider.GetComponentInParent<NBRobotBody>() == null && h.point.y > best) best = h.point.y;
            if (!float.IsNegativeInfinity(best)) p.y = best;
            return p;
        }
    }

}
