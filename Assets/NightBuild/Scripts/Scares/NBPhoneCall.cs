using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// An old wall phone next to the desk. It rings twice tonight. The caller sounds exactly like you.
    public class NBPhoneCall : MonoBehaviour
    {
        public static NBPhoneCall Instance { get; private set; }
        public static readonly Vector3 Pos = new Vector3(-1.5f, 1.35f, 2.96f);
        public bool Ringing { get; private set; }
        public string Line { get; private set; }
        public float LineLeft { get; private set; }
        NBNightManager night;
        AudioSource ring, voice;
        Transform handset;
        bool answered;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var root = new GameObject("WallPhone").transform;
            root.position = Pos;
            root.rotation = Quaternion.Euler(0, 180f, 0); // faces -Z, into the room
            var beige = NBMat.Lit(new Color(0.75f, 0.7f, 0.6f), 0f, 0.5f);
            var dark = NBMat.Lit(new Color(0.15f, 0.14f, 0.12f), 0f, 0.4f);
            NBProp.Box("Base", root, new Vector3(0, 0, 0.02f), new Vector3(0.14f, 0.22f, 0.05f), beige, false);
            NBProp.Cyl("Dial", root, new Vector3(0, -0.04f, 0.047f), new Vector3(0.08f, 0.004f, 0.08f), dark, new Vector3(90, 0, 0));
            handset = new GameObject("Handset").transform;
            handset.SetParent(root, false);
            handset.localPosition = new Vector3(0, 0.05f, 0.06f);
            NBProp.Box("Grip", handset, Vector3.zero, new Vector3(0.04f, 0.2f, 0.035f), beige, false);
            NBProp.Cyl("Cord", root, new Vector3(0.05f, -0.2f, 0.04f), new Vector3(0.008f, 0.12f, 0.008f), dark);
            ring = root.gameObject.AddComponent<AudioSource>();
            ring.clip = NBSfx.PhoneRing(); ring.loop = true; ring.spatialBlend = 1f; ring.maxDistance = 16f; ring.rolloffMode = AudioRolloffMode.Linear;
            voice = new GameObject("PhoneVoice").AddComponent<AudioSource>();
            voice.spatialBlend = 0f; voice.volume = 0.9f;
            var lp = voice.gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 3200f;
            var hp = voice.gameObject.AddComponent<AudioHighPassFilter>(); hp.cutoffFrequency = 450f;
            var dist = voice.gameObject.AddComponent<AudioDistortionFilter>(); dist.distortionLevel = 0.25f;
            var u = root.gameObject.AddComponent<NBUsable>();
            u.range = 1.9f;
            u.canUse = () => Ringing;
            u.promptFunc = () => NBLoc.T("sc_phone_answer");
            u.onUse = () => answered = true;
        }

        void Update() { LineLeft -= Time.deltaTime; }

        /// call: 1 = night 46 warning, 2 = "it's next to you".
        public IEnumerator Call(int call)
        {
            if (Ringing) yield break;
            Ringing = true; answered = false;
            ring.Play();
            if (NBDirector.Instance != null) NBDirector.Instance.Note("phone-ring");
            float t = 0f;
            while (t < 16f && !answered && night.State == NBNightManager.GameState.Playing) { t += Time.deltaTime; yield return null; }
            ring.Stop();
            Ringing = false;
            if (!answered)
            {
                night.AddAwareness(0.03f);
                if (night.Running) night.Say("v_answer");
                yield break;
            }
            NBStingers.At(NBStingers.Instance.lockClick, Pos, 0.8f, 6f);
            handset.localPosition = new Vector3(0, 0.05f, 0.2f);
            string[] keys = call == 1 ? new[] { "p_call1", "p_call2", "p_call3" } : new[] { "p_call4", "p_call5" };
            foreach (var k in keys)
            {
                if (night.State != NBNightManager.GameState.Playing) break;
                var clip = NBThoughts.Load(k);
                Line = NBLoc.T(k);
                float len = clip != null ? clip.length : 1.4f + Line.Length * 0.06f;
                LineLeft = len + 0.4f;
                if (clip != null) { voice.pitch = 0.93f; voice.PlayOneShot(clip); }
                yield return new WaitForSeconds(len + 0.6f);
            }
            NBStingers.Instance.Ui(NBStingers.Instance.phoneBuzz, 0.2f); // dial tone-ish
            handset.localPosition = new Vector3(0, 0.05f, 0.06f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note(call == 1 ? "phone-call1" : "phone-call2");
            if (call == 2 && night.Running && NBExtraScares.Instance != null) { yield return new WaitForSeconds(0.6f); NBExtraScares.Instance.Play("behind"); }
        }
    }
}
