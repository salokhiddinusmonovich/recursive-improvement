using UnityEngine;

namespace NightBuild
{
    /// The rigged ZARYA-UY that chases you (built from Tools/street/blender/zarya_mh.py "rig" mode).
    /// Its keyed clips (Run, Shove, Hammer, Idle) are sampled straight onto the bones every frame (generic clips,
    /// no Animator needed); a short cross-fade is done by blending the bone poses. It moves kinematically: the game
    /// steers it. Its sensor slit flickers faintly; it is never lit for a close-up.
    public class NBStreetChaser : MonoBehaviour
    {
        public AnimationClip[] clips;
        public Transform head;                 // the head bone
        public Transform animRoot;             // the object the clips' curve paths are relative to
        /// The clips, baked to bone poses at build time (sampled in the editor): applied directly at runtime, so the
        /// player build never depends on how the importer's clips are compiled.
        [System.Serializable] public class Baked { public string name; public float fps = 30f, length; public int frames; public Vector3[] pos; public Quaternion[] rot; }
        public Transform[] bakedBones;
        public Baked[] baked;
        public Light sensor;
        public AudioSource voice;
        public AudioClip[] runSteps;
        public AudioClip servo;

        int cur = -1; float speed = 1f, time, fade = 1f, fadeSpeed = 8f;
        Transform[] bones; Vector3[] fromP; Quaternion[] fromR;
        float stepT, sensorBase;
        public bool Running { get; private set; }

        void Awake()
        {
            foreach (var an in GetComponentsInChildren<Animator>(true)) an.enabled = false;
            if (sensor != null) sensorBase = sensor.intensity;
            bones = GetComponentsInChildren<Transform>(true);
            fromP = new Vector3[bones.Length]; fromR = new Quaternion[bones.Length];
            Play("Idle", 1f, 0f);
        }

        int Index(string n)
        {
            if (baked != null && baked.Length > 0) { for (int i = 0; i < baked.Length; i++) if (baked[i].name.Contains(n)) return i; return -1; }
            if (clips != null) for (int i = 0; i < clips.Length; i++) if (clips[i] != null && clips[i].name.Contains(n)) return i; return -1;
        }
        string NameOf(int i) => baked != null && baked.Length > 0 ? baked[i].name : clips[i].name;
        float LenOf(int i) => baked != null && baked.Length > 0 ? baked[i].length : clips[i].length;

        void ApplyBaked(Baked b, float t)
        {
            int nb = bakedBones.Length;
            float f = Mathf.Clamp(t * b.fps, 0f, b.frames - 1.0001f);
            int f0 = Mathf.FloorToInt(f); float u = f - f0; int f1 = Mathf.Min(f0 + 1, b.frames - 1);
            for (int k = 0; k < nb; k++)
            {
                var bt = bakedBones[k]; if (bt == null) continue;
                bt.localPosition = Vector3.Lerp(b.pos[f0 * nb + k], b.pos[f1 * nb + k], u);
                bt.localRotation = Quaternion.Slerp(b.rot[f0 * nb + k], b.rot[f1 * nb + k], u);
            }
        }

        /// Switches to a clip. fade = seconds (0 = cut). restart=false keeps the clip's time if it is already playing.
        public void Play(string n, float spd = 1f, float fadeSec = 0.15f, bool restart = true)
        {
            int i = Index(n); if (i < 0) return;
            speed = spd; Running = n == "Run";
            if (i == cur && !restart) return;
            // freeze the current pose as the blend source
            for (int k = 0; k < bones.Length; k++) { fromP[k] = bones[k].localPosition; fromR[k] = bones[k].localRotation; }
            cur = i; time = 0f;
            fade = fadeSec <= 0.001f ? 1f : 0f; fadeSpeed = fadeSec <= 0.001f ? 1000f : 1f / fadeSec;
        }

        public float ClipLength(string n) { int i = Index(n); return i >= 0 ? LenOf(i) : 1f; }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (cur >= 0)
            {
                string cn = NameOf(cur); float cl = LenOf(cur);
                bool loop = !cn.Contains("Shove");
                time += dt * speed;
                float t = loop ? Mathf.Repeat(time, cl) : Mathf.Min(time, cl);
                Vector3 keepP = transform.position; Quaternion keepR = transform.rotation;
                if (baked != null && baked.Length > 0) ApplyBaked(baked[cur], t);
                else if (clips[cur] != null) clips[cur].SampleAnimation(animRoot != null ? animRoot.gameObject : gameObject, t);
                transform.SetPositionAndRotation(keepP, keepR);       // the game steers the root
                if (fade < 1f)
                {
                    fade = Mathf.Min(1f, fade + dt * fadeSpeed);
                    float w = fade * fade * (3f - 2f * fade);
                    for (int k = 1; k < bones.Length; k++)
                    {
                        bones[k].localPosition = Vector3.Lerp(fromP[k], bones[k].localPosition, w);
                        bones[k].localRotation = Quaternion.Slerp(fromR[k], bones[k].localRotation, w);
                    }
                }
            }
            // the slit: faint, with a broken flicker (slow dips and short dropouts, never a strobe)
            if (sensor != null)
            {
                float n = Mathf.PerlinNoise(Time.time * 0.9f, 3.1f);
                float drop = Mathf.PerlinNoise(Time.time * 6f, 9.7f) > 0.82f ? 0.1f : 1f;
                sensor.intensity = sensorBase * (0.55f + 0.45f * n) * drop;
            }
            if (Running && speed > 0.05f && voice != null && runSteps != null && runSteps.Length > 0)
            {
                stepT -= dt * speed;
                if (stepT <= 0f) { voice.pitch = Random.Range(0.9f, 1.08f); voice.PlayOneShot(runSteps[Random.Range(0, runSteps.Length)], 1f); stepT = 0.29f; }
            }
        }

        public bool SeenBy(Camera cam)
        {
            if (cam == null) return false;
            foreach (float h in new[] { 1.6f, 0.9f })
            {
                Vector3 p = transform.position + Vector3.up * h, vp = cam.WorldToViewportPoint(p);
                if (vp.z < 0.1f || vp.x < -0.02f || vp.x > 1.02f || vp.y < -0.05f || vp.y > 1.05f) continue;
                if (!Physics.Linecast(cam.transform.position, p, ~(1 << 2), QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        public void SetVisible(bool on)
        {
            if (!NBStreetGame.RobotsEnabled) on = false;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on;
            if (sensor != null) sensor.enabled = on;
        }
    }
}
