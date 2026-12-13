using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// A heavy crate you can push in front of the house door [hold E]. It holds the door one time,
    /// even if UNIT-7 unlocked it. Then it gets shoved back and you have to push it again.
    public class NBBarricade : MonoBehaviour
    {
        public static NBBarricade Instance { get; private set; }
        public static readonly Vector3 Home = new Vector3(1.3f, 0f, -1.75f);
        public static readonly Vector3 Blocking = new Vector3(2.08f, 0f, -1.95f);
        public bool InPlace { get; private set; }
        Transform crate;
        Vector3 target;
        NBNightManager night;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            var wood = NBMat.Lit(new Color(0.42f, 0.3f, 0.18f), 0f, 0.3f);
            var dark = NBMat.Lit(new Color(0.15f, 0.1f, 0.06f), 0f, 0.3f);
            crate = new GameObject("HeavyCrate").transform;
            crate.position = Home;
            target = Home;
            NBProp.Box("Body", crate, new Vector3(0, 0.35f, 0), new Vector3(0.6f, 0.7f, 0.8f), wood);
            NBProp.Box("BandA", crate, new Vector3(0, 0.15f, 0), new Vector3(0.62f, 0.05f, 0.82f), dark, false);
            NBProp.Box("BandB", crate, new Vector3(0, 0.55f, 0), new Vector3(0.62f, 0.05f, 0.82f), dark, false);
            NBProp.Label(crate, new Vector3(-0.305f, 0.42f, 0), Quaternion.Euler(0, 90, 0), "UNIT-6\nPARTS", 0.012f, new Color(0.1f, 0.06f, 0.03f));
            var u = new GameObject("CrateHandle").AddComponent<NBUsable>();
            u.transform.SetParent(crate, false);
            u.transform.localPosition = new Vector3(0, 0.6f, 0);
            u.range = 1.7f;
            u.holdSeconds = 1.6f;
            u.canUse = () => !InPlace && Vector3.Distance(crate.position, target) < 0.05f;
            u.promptFunc = () => NBLoc.T("sc_barricade");
            u.onUse = () => { target = Blocking; NBStingers.At(NBStingers.Instance.doorCreak, crate.position, 0.6f, 10f, 0.5f); };
        }

        void Update()
        {
            if (crate == null) return;
            if (Vector3.Distance(crate.position, target) > 0.01f)
            {
                crate.position = Vector3.MoveTowards(crate.position, target, Time.deltaTime * 0.8f);
                if (Vector3.Distance(crate.position, target) <= 0.01f && target == Blocking)
                {
                    InPlace = true;
                    NBStingers.At(NBStingers.Instance.doorBang, crate.position, 0.4f, 10f, 0.7f);
                    if (NBDirector.Instance != null) NBDirector.Instance.Note("barricade");
                }
            }
        }

        /// The door event hits the crate: it holds, then it's shoved back into the room.
        public void Knocked()
        {
            InPlace = false;
            target = Blocking + new Vector3(-0.55f, 0, 0.1f);
            StartCoroutine(Home2());
        }

        IEnumerator Home2() { yield return new WaitForSeconds(1.2f); target = Home; }
    }
}
