using UnityEngine;

namespace NightBuild
{
    /// Second-order motion (frequency f in Hz, damping z, response r): gives scripted moves
    /// anticipation (r < 0), overshoot and settle (z < 1) and weight (low f) instead of linear easing.
    public struct NBSpring3
    {
        Vector3 xp, y, yd; float k1, k2, k3; bool init;
        public void Set(float f, float z, float r)
        {
            float w = 2f * Mathf.PI * f;
            k1 = z / (Mathf.PI * f); k2 = 1f / (w * w); k3 = r * z / w;
        }
        public Vector3 Value => y;
        public void Reset(Vector3 x) { xp = x; y = x; yd = Vector3.zero; init = true; }
        public Vector3 Step(Vector3 x, float dt)
        {
            if (!init) Reset(x);
            if (dt <= 0f) return y;
            Vector3 xd = (x - xp) / dt; xp = x;
            float k2s = Mathf.Max(k2, Mathf.Max(dt * dt / 2f + dt * k1 / 2f, dt * k1));   // stable for any frame time
            y += dt * yd;
            yd += dt * (x + k3 * xd - y - k1 * yd) / k2s;
            return y;
        }
    }

    public struct NBSpring1
    {
        NBSpring3 s;
        public void Set(float f, float z, float r) { s.Set(f, z, r); }
        public void Reset(float x) { s.Reset(new Vector3(x, 0, 0)); }
        public float Step(float x, float dt) { return s.Step(new Vector3(x, 0, 0), dt).x; }
    }
}
