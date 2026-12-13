using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// An old radio on the toolbox [E]. Static and music cover your breathing and footsteps,
    /// but it uses power. At 3:30 it turns on by itself with a broadcast nobody should hear.
    public class NBRadio : MonoBehaviour
    {
        public static NBRadio Instance { get; private set; }
        public static Vector3 Pos = new Vector3(1.95f, 0.245f, 0.42f);
        public float powerDrain = 0.0007f;
        public bool On { get; private set; }
        public string Broadcast { get; private set; }
        public float BroadcastLeft { get; private set; }
        AudioSource src;
        NBNightManager night;
        Light dial;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var model = GameObject.Find("RadioModel"); // detailed scan placed by the scene builder
            Pos = model != null ? model.transform.position : NBSurface.Snap(Pos);
            var root = new GameObject("Radio").transform;
            root.position = Pos;
            root.rotation = Quaternion.Euler(0, -90f, 0);
            var body = NBMat.Lit(new Color(0.35f, 0.22f, 0.12f), 0f, 0.5f);
            var grille = NBMat.Lit(new Color(0.12f, 0.1f, 0.08f), 0.3f, 0.3f);
            var dialMat = NBMat.Emissive(new Color(0.9f, 0.7f, 0.3f), new Color(1f, 0.6f, 0.2f), 0.8f);
            NBProp.Box("Case", root, new Vector3(0, 0.08f, 0), new Vector3(0.26f, 0.16f, 0.1f), body, false);
            NBProp.Box("Grille", root, new Vector3(-0.05f, 0.08f, 0.051f), new Vector3(0.12f, 0.11f, 0.004f), grille, false);
            NBProp.Box("Dial", root, new Vector3(0.07f, 0.1f, 0.051f), new Vector3(0.08f, 0.03f, 0.004f), dialMat, false);
            NBProp.Cyl("Antenna", root, new Vector3(0.1f, 0.3f, -0.03f), new Vector3(0.006f, 0.15f, 0.006f), grille, new Vector3(0, 0, -15));
            dial = NBProp.PointLight(root, new Vector3(0.07f, 0.1f, 0.12f), new Color(1f, 0.6f, 0.2f), 0f, 0.8f);
            src = root.gameObject.AddComponent<AudioSource>();
            src.clip = NBSfx.RadioLoop();
            src.loop = true; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.maxDistance = 9f; src.minDistance = 0.5f; src.volume = 0.5f;
            var u = root.gameObject.AddComponent<NBUsable>();
            u.range = 1.6f;
            u.promptFunc = () => NBLoc.T(On ? "sc_radio_off" : "sc_radio_on");
            u.onUse = () => Set(!On);
            if (model != null)
                foreach (var n in new[] { "Case", "Grille", "Dial", "Antenna" })
                {
                    var t = root.Find(n);
                    var rr = t != null ? t.GetComponent<Renderer>() : null;
                    if (rr != null) rr.enabled = false; // keep colliders for use, show the scan instead
                }
        }

        public void Set(bool on)
        {
            if (on && (night.Power <= 0f || night.BreakerTripped)) { NBStingers.Instance.Ui(NBStingers.Instance.lockClick, 0.4f); return; }
            On = on;
            NBStingers.At(NBStingers.Instance.lockClick, Pos, 0.7f, 6f);
            if (on) src.Play(); else src.Stop();
        }

        void Update()
        {
            if (night == null || src == null) return;
            if (On && (night.BreakerTripped || night.Power <= 0f || night.State != NBNightManager.GameState.Playing)) Set(false);
            if (On && night.Running) night.SetPower(night.Power - powerDrain * Time.deltaTime);
            dial.intensity = On ? 0.25f : 0f;
            BroadcastLeft -= Time.deltaTime;
        }

        /// How much it hides the player's noise (0 = not at all).
        public float Masking(Vector3 player) { return On && Vector3.Distance(player, Pos) < 5f ? 0.6f : 0f; }

        /// It switches itself on, and UNIT-7's voice is on every frequency.
        public IEnumerator SelfBroadcast()
        {
            if (night.BreakerTripped) yield break;
            if (!On) { On = true; src.Play(); }
            src.volume = 0.9f;
            NBStingers.Instance.Play(NBSting.Drop, 0.6f);
            yield return new WaitForSeconds(2.5f);
            Broadcast = NBLoc.T("v_radio");
            BroadcastLeft = 7f;
            var clip = NBVoice.Load("v_radio");
            if (clip != null) NBStingers.At(clip, Pos, 1f, 12f, 0.85f);
            night.AddLog("UNIT-7: " + Broadcast);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("radio-broadcast");
            yield return new WaitForSeconds(7f);
            src.volume = 0.5f;
        }
    }
}
