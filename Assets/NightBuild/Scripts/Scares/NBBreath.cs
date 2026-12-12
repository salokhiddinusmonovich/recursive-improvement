using UnityEngine;

namespace NightBuild
{
    /// [Hold SPACE] hold your breath. Your breathing is quieter, but the air runs out:
    /// let go too late and you gasp, loudly. UNIT-7 hears gasps (and footsteps) when it's listening.
    public class NBBreath : MonoBehaviour
    {
        public static NBBreath Instance { get; private set; }
        public float holdSeconds = 9f;
        public float recoverSeconds = 5f;

        public bool Holding { get; private set; }
        public float Air { get; private set; } = 1f;
        /// 0..1, how loud the player is right now (breathing + footsteps + gasps).
        public float Loudness { get; private set; }
        public float LastGaspTime { get; private set; } = -99f;
        public event System.Action OnGasp;

        NBNightManager night;
        AudioSource breathSrc;
        float breathT, gaspLock;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            breathSrc = gameObject.AddComponent<AudioSource>();
            breathSrc.spatialBlend = 0f;
        }

        void Update()
        {
            if (night == null) return;
            float dt = Time.deltaTime;
            bool can = night.Running && !night.TerminalOpen;
            gaspLock -= dt;
            bool want = can && gaspLock <= 0f && NBInputX.Held(NBAct.Breath) && Air > 0f;

            if (want && !Holding) breathSrc.PlayOneShot(NBStingers.Instance.breathIn, 0.25f);
            if (!want && Holding && Air > 0.05f) breathSrc.PlayOneShot(NBStingers.Instance.breathOut, 0.18f);
            Holding = want;

            if (Holding)
            {
                Air = Mathf.Max(0f, Air - dt / holdSeconds);
                if (Air <= 0f) Gasp();
            }
            else Air = Mathf.Min(1f, Air + dt / recoverSeconds);

            // ambient breathing gets heavier with fear; silent while holding
            breathT -= dt;
            if (!Holding && can && breathT <= 0f)
            {
                float fear = night.Fear;
                breathT = Mathf.Lerp(3.6f, 1.6f, fear);
                if (fear > 0.25f) breathSrc.PlayOneShot(NBStingers.Instance.breathOut, Mathf.Lerp(0.03f, 0.12f, fear));
            }

            float noise = night.player != null ? night.player.Noise : 0f;
            float gasp = Time.time - LastGaspTime < 1.2f ? 1f : 0f;
            Loudness = Mathf.Max(gasp, Holding ? noise * 0.6f : 0.15f + noise * 0.85f);
            if (NBRadio.Instance != null && night.player != null) Loudness *= 1f - NBRadio.Instance.Masking(night.player.transform.position);
        }

        void Gasp()
        {
            Holding = false;
            gaspLock = 1.5f;
            LastGaspTime = Time.time;
            breathSrc.PlayOneShot(NBStingers.Instance.gasp, 0.9f);
            if (night.player != null) night.player.Shake(0.25f);
            OnGasp?.Invoke();
        }
    }
}
