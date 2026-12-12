using UnityEngine;

namespace NightBuild
{
    /// Slow pendulum sway for hanging things (the bulb on its cord): moving light and shadows keep the room alive.
    public class NBSway : MonoBehaviour
    {
        public float degrees = 2.2f;
        public float period = 4.6f;
        Quaternion baseRot; float seed;

        void Start() { baseRot = transform.localRotation; seed = Random.value * 10f; }

        void Update()
        {
            float t = Time.time * Mathf.PI * 2f / period;
            float fear = NBNightManager.Instance != null ? NBNightManager.Instance.Fear : 0f;
            float a = degrees * (1f + fear * 0.8f);
            float x = Mathf.Sin(t + seed) * a, z = Mathf.Sin(t * 0.73f + seed * 1.7f) * a * 0.6f;
            transform.localRotation = baseRot * Quaternion.Euler(x, 0, z);
        }
    }
}
