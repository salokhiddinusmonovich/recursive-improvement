using UnityEngine;

namespace NightBuild
{
    /// [Q] flashlight with a draining battery. Lets you see UNIT-7 in the dark (it can't move while lit and seen),
    /// flickers when the battery is low, and the robot shields its eyes if you shine it in its face.
    public class NBFlashlight : MonoBehaviour
    {
        public static NBFlashlight Instance { get; private set; }
        public float drainPerSecond = 0.011f;   // ~90 s from full
        public float range = 18f;
        public float sightDistance = 7f;

        public bool On { get; private set; }
        /// 03:12: it won't switch on until the bolting stops.
        public static bool Jammed;
        public float Battery { get; private set; } = 0.6f;
        public Light Beam { get; private set; }
        /// Scripted moments: >= 0 multiplies the beam (0 = dead), -1 = normal.
        public float Override { get; set; } = -1f;
        public void PlayClick(float v = 1f) { NBStingers.Instance.Ui(NBRealAudio.FP("nb_fp_torch_click") ?? click, v); }   // the FP torch click, a new take each time
        public void ForceOn() { if (!On) { if (Battery < 0.3f) Battery = 0.3f; Toggle(); } }
        Transform haze; ParticleSystem dust; Material hazeMat;

        NBNightManager night;
        float baseIntensity = 4.2f, flickerT, shieldCooldown;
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
            Beam.color = new Color(1f, 0.95f, 0.86f);      // warm-neutral LED
            Beam.range = range;
            Beam.spotAngle = 45f;
            Beam.innerSpotAngle = 34f;
            Beam.cookie = Cookie();
            MakeHaze(g.transform);
            if (haze != null) haze.gameObject.SetActive(false);
            Beam.intensity = 0f;
            Beam.shadows = LightShadows.Soft;          // one shadowed spot is fine on a GTX 1060
            Beam.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Medium;
            Beam.enabled = false;
        }

        // a real cheap torch: a soft, slightly off-centre core that rolls off smoothly, a faint reflector ring that is
        // uneven (dented, brighter on one side, broken in places: never a clean bullseye), wide dim spill, lens smudges
        float nearK = 1f;
        static Texture2D Cookie()
        {
            const int N = 256;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "NB_TorchCookie" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float cx = dx - 0.035f, cy = dy + 0.02f; float rc = Mathf.Sqrt(cx * cx + cy * cy);   // core sits a little off-axis
                    float core = 1f / (1f + Mathf.Pow(rc / 0.30f, 2.6f));                               // smooth roll-off, no hard hot dot
                    float ringR = 0.47f + 0.025f * (Mathf.PerlinNoise(Mathf.Cos(a) * 1.7f + 3f, Mathf.Sin(a) * 1.7f + 7f) - 0.5f);
                    float ringA = 0.07f * Mathf.Clamp01(0.35f + 1.1f * Mathf.PerlinNoise(Mathf.Cos(a) * 2.3f + 11f, Mathf.Sin(a) * 2.3f + 5f)) * (0.8f + 0.2f * Mathf.Cos(a - 0.9f));
                    float ring = Mathf.Exp(-Mathf.Pow((r - ringR) / 0.09f, 2f)) * ringA;
                    float spill = Mathf.SmoothStep(1f, 0f, r) * 0.22f;
                    float v = core * 0.62f + ring + spill;
                    v *= 0.93f + 0.07f * Mathf.PerlinNoise(x * 0.045f + 2f, y * 0.045f);                // smudges on the lens
                    v *= Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) / 0.22f));                     // soft outer edge
                    byte b = (byte)(Mathf.Clamp01(v) * 255f);
                    px[y * N + x] = new Color32(b, b, b, b);
                }
            t.SetPixels32(px); t.Apply(false, true);
            return t;
        }

        // faint visible cone and dust motes drifting in the light
        void MakeHaze(Transform parent)
        {
            hazeMat = NBMat.Beam(new Color(1f, 0.9f, 0.75f, 0.035f));
            var go = new GameObject("TorchHaze"); haze = go.transform;
            haze.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>(); var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = hazeMat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            const int seg = 24; float len = 3.2f, r1 = Mathf.Tan(19f * Mathf.Deg2Rad) * len;
            var v = new Vector3[seg * 2]; var c = new Color[seg * 2]; var tri = new int[seg * 6];
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                v[i] = new Vector3(Mathf.Cos(a) * 0.02f, Mathf.Sin(a) * 0.02f, 0.05f); c[i] = new Color(1, 1, 1, 1);
                v[seg + i] = new Vector3(Mathf.Cos(a) * r1, Mathf.Sin(a) * r1, len); c[seg + i] = new Color(1, 1, 1, 0);
                int n = (i + 1) % seg;
                tri[i * 6] = i; tri[i * 6 + 1] = seg + i; tri[i * 6 + 2] = seg + n;
                tri[i * 6 + 3] = i; tri[i * 6 + 4] = seg + n; tri[i * 6 + 5] = n;
            }
            var m = new Mesh { name = "TorchHaze", vertices = v, colors = c, triangles = tri }; m.RecalculateBounds();
            mf.sharedMesh = m;

            var dgo = new GameObject("TorchDust"); dgo.transform.SetParent(parent, false);
            dust = dgo.AddComponent<ParticleSystem>();
            var main = dust.main; main.loop = true; main.startLifetime = 5f; main.startSpeed = 0.02f; main.startSize = new ParticleSystem.MinMaxCurve(0.002f, 0.0045f);
            main.maxParticles = 30; main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = new Color(1f, 0.92f, 0.8f, 0.16f);
            var em = dust.emission; em.rateOverTime = 3.5f;
            var sh = dust.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 12f; sh.radius = 0.05f; sh.length = 2.2f; sh.position = new Vector3(0, 0, 0.3f);
            sh.shapeType = ParticleSystemShapeType.ConeVolume;
            var noise = dust.noise; noise.enabled = true; noise.strength = 0.03f; noise.frequency = 0.4f;
            var col = dust.colorOverLifetime; col.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = gr;
            var pr = dgo.GetComponent<ParticleSystemRenderer>(); pr.sharedMaterial = NBMat.Beam(new Color(1f, 0.95f, 0.85f, 0.6f));
            dust.Stop();
        }

        public void AddBattery(float amount) { Battery = Mathf.Clamp01(Battery + amount); }
        public void ForceOff() { if (On) Toggle(); }

        void Toggle()
        {
            if (!On && (Battery <= 0f || Jammed)) { NBStingers.Instance.Ui(click, 0.6f); return; }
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
            if (Jammed) On = false;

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
            // the robot close by: the torch stutters
            if (night.robot != null && On)
            {
                float dr = Vector3.Distance(night.robot.transform.position, night.player.transform.position);
                if (dr < 4.5f && Random.value < Mathf.Lerp(0.02f, 0.25f, 1f - dr / 4.5f)) f *= Random.Range(0.05f, 0.5f);
            }
            if (Override >= 0f) f *= Override;
            Beam.enabled = On;
            // close to a wall the spot would blow out: ease the output down under 2 m (an auto-exposure the eye does anyway)
            if (On && Physics.Raycast(Beam.transform.position, Beam.transform.forward, out var bh, 2.2f, ~0, QueryTriggerInteraction.Ignore))
                nearK = Mathf.MoveTowards(nearK, Mathf.Lerp(0.38f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 2.0f, bh.distance))), Time.deltaTime * 3f);
            else nearK = Mathf.MoveTowards(nearK, 1f, Time.deltaTime * 3f);
            Beam.intensity = On ? baseIntensity * f * nearK * (0.97f + 0.03f * Mathf.PerlinNoise(Time.time * 9f, 0f)) : 0f;
            if (haze != null)
            {
                bool lit = On && f > 0.05f;
                haze.gameObject.SetActive(false);   // the visible cone read as a fog ball looking down the beam; dust is enough
                if (dust != null) { if (lit && !dust.isPlaying) dust.Play(); else if (!lit && dust.isPlaying) dust.Stop(); }
            }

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
