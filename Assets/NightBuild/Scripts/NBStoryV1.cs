using UnityEngine;

namespace NightBuild
{
    /// Story v1 (night 214): flags that decide the ending, and the three handshake offers.
    /// The robot's new left hand rests palm-up on its knee; [E] shakes it.
    [DefaultExecutionOrder(-40)]
    public class NBStoryV1 : MonoBehaviour
    {
        public static NBStoryV1 Instance { get; private set; }

        // ending flags
        public bool shookHand, shookAt0559, pulledSpeaker;
        public bool[] realFound = new bool[3];
        public bool[] videosWatched = new bool[3];
        public int RealFoundCount { get { int n = 0; foreach (var b in realFound) if (b) n++; return n; } }

        /// Offers: game minute it opens, how long (real seconds) the hand stays out.
        static readonly float[] OfferAt = { 20f, 180f, 359f };
        const float OfferSeconds = 30f;
        int offer = -1; float offerLeft; bool[] offered = new bool[3];
        NBNightManager night; NBUsable shake;

        public float GameMinutes => night != null ? night.Elapsed / night.secondsPerHour * 60f : 0f;
        public bool HandOut => offer >= 0 && offerLeft > 0f;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            shake = new GameObject("ShakeHand").AddComponent<NBUsable>();
            shake.range = 1.6f;
            shake.promptFunc = () => NBLoc.T("act_shake");
            shake.canUse = () => HandOut && night.Running;
            shake.onUse = Shake;
        }

        /// The intro ends with the hand on its knee: that is offer #1.
        public void OpenOffer(int i)
        {
            if (i < 0 || i >= OfferAt.Length || offered[i]) return;
            offered[i] = true; offer = i; offerLeft = OfferSeconds;
        }

        void Update()
        {
            if (night == null || night.State != NBNightManager.GameState.Playing) return;
            for (int i = 0; i < OfferAt.Length; i++)
                if (!offered[i] && GameMinutes >= OfferAt[i]) OpenOffer(i);
            if (HandOut && night.Running) offerLeft -= Time.deltaTime;
        }

        void LateUpdate()
        {
            var r = night != null ? night.robot : null;
            if (r == null || r.Body == null) return;
            var b = r.Body;
            if (HandOut && !r.Attacking && r.PoseIndex == 0)
            {
                // resting on the knee, palm up
                if (b.shoulderL != null) b.shoulderL.localRotation = Quaternion.Euler(-34f, 0f, 14f);
                if (b.elbowL != null) b.elbowL.localRotation = Quaternion.Euler(-62f, 0f, 0f);
            }
            if (shake != null)
            {
                Vector3 p = b.elbowL != null ? b.elbowL.position + b.elbowL.up * -0.22f : r.transform.position + Vector3.up * 0.6f;
                shake.transform.position = p;
            }
        }

        void Shake()
        {
            shookHand = true;
            if (offer == 2) shookAt0559 = true;
            offerLeft = 0f;
            var r = night.robot;
            r.PlayServo(0.5f);
            night.Spike(0.35f);
            night.Say("r_thanks");
            night.AddLog("UNIT-7: " + NBLoc.T("r_thanks"));
            Debug.Log("NBSTORY shook hand at offer " + offer);
        }

        public enum EndingV1 { Hand, NewOperator, Morning, Night215 }
        public EndingV1 DecideEnding()
        {
            bool allVideos = videosWatched[0] && videosWatched[1] && videosWatched[2];
            if (RealFoundCount == 3 && allVideos && shookAt0559) return EndingV1.Hand;
            if (shookHand) return EndingV1.NewOperator;
            if (RealFoundCount >= 2 && pulledSpeaker) return EndingV1.Morning;
            return EndingV1.Night215;
        }
    }
}
