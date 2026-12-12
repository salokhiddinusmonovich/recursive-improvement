using UnityEngine;

namespace NightBuild
{
    /// [Q] flashlight with a draining battery. Lets you see UNIT-7 in the dark (it can't move while lit and seen),
    /// flickers when the battery is low, and the robot shields its eyes if you shine it in its face.
    public class NBFlashlight : MonoBehaviour
    {
        public static NBFlashlight Instance { get; private set; }
        public float drainPerSecond = 0.011f;   // ~90 s from full
        public float range = 9f;
        public float sightDistance = 7f;

        public bool On { get; private set; }
        public float Battery { get; private set; } = 0.6f;
        public Light Beam { get; private set; }

        NBNightManager night;
        float baseIntensity = 2.6f, flickerT, shieldCooldown;
        AudioClip click;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            click = NBAudio.KeyClick();
        }

        void EnsureBeam()
        {
            if (Beam != null || night == null || night.player == null || night.player.cam == null) return;
            var g = new GameObject("Flashlight");
            g.transform.SetParent(night.player.cam.transform, false);
            g.transform.localPosition = new Vector3(0.18f, -0.15f, 0.1f);
            g.transform.localRotation = Quaternion.Euler(1.5f, -2f, 0);
            Beam = g.AddComponent<Light>();
            Beam.type = LightType.Spot;
            Beam.color = new Color(1f, 0.93f, 0.8f);
            Beam.range = range;
            Beam.spotAngle = 48f;
            Beam.innerSpotAngle = 18f;
            Beam.intensity = 0f;
            Beam.shadows = LightShadows.Soft;          // one shadowed spot is fine on a GTX 1060
            Beam.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Low;
            Beam.enabled = false;
        }

        public void AddBattery(float amount) { Battery = Mathf.Clamp01(Battery + amount); }
        public void ForceOff() { if (On) Toggle(); }

        void Toggle()
        {
            if (!On && Battery <= 0f) { NBStingers.Instance.Ui(click, 0.6f); return; }
            On = !On;
            NBStingers.Instance.Ui(click, 1f);
        }

        void Update()
        {
            if (night == null) return;
            EnsureBeam();
            if (Beam == null) return;

            bool playing = night.State == NBNightManager.GameState.Playing && !night.InCutscene;
            if (playing && !night.TerminalOpen && !NBNotes.Reading && NBInputX.Pressed(NBAct.Flashlight)) Toggle();
            if (!playing && night.State != NBNightManager.GameState.Playing) On = false;

            if (On)
            {
                Battery = Mathf.Max(0f, Battery - drainPerSecond * Time.deltaTime);
                if (Battery <= 0f) { On = false; NBStingers.Instance.Ui(click, 0.5f); }
            }

            // low battery: stutters, sometimes dies for a moment
            float f = 1f;
            if (Battery < 0.15f)
            {
                flickerT -= Time.deltaTime;
                if (flickerT <= 0f) flickerT = Random.Range(0.05f, Battery < 0.06f ? 0.6f : 1.6f);
                f = flickerT < 0.08f ? Random.Range(0f, 0.3f) : 0.55f + 0.45f * Battery / 0.15f;
            }
            Beam.enabled = On;
            Beam.intensity = On ? baseIntensity * f * (0.97f + 0.03f * Mathf.PerlinNoise(Time.time * 9f, 0f)) : 0f;

            var robot = night.robot;
            if (robot == null) return;
            robot.ExtraSightDistance = On && f > 0.3f ? sightDistance : 0f;

            // shine it in its face and it reacts
            shieldCooldown -= Time.deltaTime;
            if (On && shieldCooldown <= 0f && night.Running && night.Awareness > 0.35f && robot.Body != null && robot.Body.head != null)
            {
                Vector3 toHead = robot.Body.head.position - Beam.transform.position;
                if (toHead.magnitude < 5f && Vector3.Angle(Beam.transform.forward, toHead) < 7f && robot.IsSeenByPlayer())
                {
                    shieldCooldown = 25f;
                    if (NBRobotAnims.Instance != null && NBRobotAnims.Instance.Play("shield"))
                    {
                        robot.PlayServo(0.5f);
                        if (NBDirector.Instance != null) NBDirector.Instance.Note("shield");
                        if (Random.value < 0.5f) night.Say("v_toobright");
                    }
                }
            }
        }
    }
}
