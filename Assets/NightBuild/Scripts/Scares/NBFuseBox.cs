using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// Fuse box on the east wall. UNIT-7 can trip the breaker (all lights die, lamp won't switch on);
    /// walk over in the dark and hold [E] to reset it. Spare fuses also give emergency power when the battery is empty.
    public class NBFuseBox : MonoBehaviour
    {
        public static NBFuseBox Instance { get; private set; }
        public int spareFuses = 1;
        public float emergencyPower = 0.35f;

        public Transform Box { get; private set; }
        NBNightManager night;
        Transform lever;
        Light led;
        Material ledMat;
        NBUsable usable;
        float sparkT;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            Build();
        }

        void Build()
        {
            var root = new GameObject("FuseBox").transform;
            root.position = NBRoom.FuseBox;
            root.rotation = Quaternion.Euler(0, -90f, 0); // front faces -X (into the room)
            Box = root;
            var grey = NBMat.Lit(new Color(0.42f, 0.44f, 0.42f), 0.6f, 0.35f);
            var dark = NBMat.Lit(new Color(0.05f, 0.05f, 0.05f), 0.4f, 0.4f);
            var yellow = NBMat.Lit(new Color(0.85f, 0.65f, 0.05f), 0f, 0.4f);
            ledMat = NBMat.Lit(new Color(0.1f, 0.02f, 0.02f), 0f, 0.8f);
            NBProp.Box("Cabinet", root, new Vector3(0, 0, 0.0f), new Vector3(0.36f, 0.5f, 0.11f), grey);
            NBProp.Box("Door", root, new Vector3(0, 0, 0.06f), new Vector3(0.34f, 0.48f, 0.01f), grey, false);
            NBProp.Box("Warning", root, new Vector3(0, 0.17f, 0.066f), new Vector3(0.12f, 0.06f, 0.002f), yellow, false);
            NBProp.Box("Slot", root, new Vector3(0, -0.02f, 0.066f), new Vector3(0.06f, 0.14f, 0.004f), dark, false);
            lever = new GameObject("LeverPivot").transform;
            lever.SetParent(root, false);
            lever.localPosition = new Vector3(0, -0.02f, 0.07f);
            NBProp.Box("Lever", lever, new Vector3(0, 0.05f, 0.02f), new Vector3(0.035f, 0.1f, 0.035f), dark, false);
            NBProp.Box("LED", root, new Vector3(0.12f, 0.17f, 0.068f), new Vector3(0.018f, 0.018f, 0.006f), ledMat, false).GetComponent<Renderer>();
            led = NBProp.PointLight(root, new Vector3(0.12f, 0.17f, 0.2f), new Color(1f, 0.15f, 0.1f), 0f, 1.6f);
            NBProp.Cyl("Conduit", root, new Vector3(0, 0.6f, -0.02f), new Vector3(0.04f, 0.35f, 0.04f), dark);
            NBProp.Label(root, new Vector3(0, -0.2f, 0.067f), Quaternion.identity, "MAIN", 0.006f, new Color(0.1f, 0.1f, 0.1f));

            usable = root.gameObject.AddComponent<NBUsable>();
            usable.range = 1.6f;
            usable.holdSeconds = 2.2f;
            usable.canUse = () => night.BreakerTripped || (night.Power < 0.05f && spareFuses > 0);
            usable.promptFunc = () => night.BreakerTripped ? "HOLD [E] RESET BREAKER" : "HOLD [E] PUT IN SPARE FUSE (" + spareFuses + ")";
            usable.onUse = Use;
        }

        void Update()
        {
            if (night == null || lever == null) return;
            bool alarm = night.BreakerTripped || night.Power < 0.05f;
            float blink = alarm && Mathf.Repeat(Time.time, 1f) < 0.5f ? 1f : 0f;
            led.intensity = blink * 0.6f;
            if (ledMat.HasProperty("_EmissionColor"))
            {
                ledMat.EnableKeyword("_EMISSION");
                ledMat.SetColor("_EmissionColor", new Color(1f, 0.1f, 0.05f) * (blink * 3f + 0.05f));
            }
            lever.localRotation = Quaternion.Slerp(lever.localRotation, Quaternion.Euler(night.BreakerTripped ? 150f : 0f, 0, 0), Time.deltaTime * 12f);
            if (night.BreakerTripped)
            {
                sparkT -= Time.deltaTime;
                if (sparkT <= 0f) { sparkT = Random.Range(3f, 7f); NBStingers.At(NBStingers.Instance.sparks, Box.position, 0.35f, 8f); }
            }
        }

        /// With the breaker out the ceiling tube dies too (the laptop keeps glowing on battery).
        void LateUpdate()
        {
            if (night == null || !night.BreakerTripped || night.flickerLights == null) return;
            foreach (var l in night.flickerLights) if (l != null) l.intensity = 0f;
        }

        public void AddFuse() { spareFuses++; }

        /// UNIT-7 cuts the power from the inside.
        public void Trip(bool announce = true)
        {
            if (night.BreakerTripped) return;
            night.BreakerTripped = true;
            night.SetLamp(false);
            night.PlayPowerDown();
            NBStingers.At(NBStingers.Instance.fuseClunk, Box.position, 1f, 14f);
            NBStingers.At(NBStingers.Instance.sparks, Box.position, 0.8f, 14f);
            if (announce) night.AddLog("SYS: BREAKER TRIPPED. CHECK THE FUSE BOX.");
        }

        void Use()
        {
            var st = NBStingers.Instance;
            st.Ui(st.fuseClunk, 1f);
            if (night.BreakerTripped)
            {
                night.BreakerTripped = false;
                night.SetLamp(true);
                night.PlayBuzz();
                night.AddLog("SYS: BREAKER RESET. POWER RESTORED.");
                if (NBChase.Instance != null && NBChase.Instance.Active) NBChase.Instance.EndChase(true);
                if (NBDirector.Instance != null) NBDirector.Instance.Note("breaker-reset");
                StartCoroutine(LightsOnScare());
            }
            else if (spareFuses > 0)
            {
                spareFuses--;
                night.SetPower(night.Power + emergencyPower);
                night.SetLamp(true);
                night.PlayBuzz();
                night.AddLog("SYS: EMERGENCY FUSE INSTALLED. +" + Mathf.RoundToInt(emergencyPower * 100) + "% POWER.");
            }
        }

        /// Sometimes when the lights come back it's standing right behind you.
        IEnumerator LightsOnScare()
        {
            if (night.Awareness < 0.45f || Random.value > 0.5f || NBExtraScares.Instance == null) yield break;
            yield return new WaitForSeconds(0.2f);
            NBExtraScares.Instance.Play("behind");
        }
    }
}
