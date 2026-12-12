using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// The door to the house, on the east wall. [E] locks / unlocks the deadbolt.
    /// UNIT-7 slips out when you aren't looking and tries to come back in through it.
    /// Locked: it bangs, gives up, and is back in its chair. Unlocked: it comes in, and the chase starts.
    public class NBDoor : MonoBehaviour
    {
        public static NBDoor Instance { get; private set; }
        public bool Locked { get; private set; }
        public bool Open => openAmount > 0.05f;
        public bool EventRunning { get; private set; }
        /// True while it's outside trying to get in (the objective says: lock the door).
        public bool WantsIn { get; private set; }
        public Transform Root { get; private set; }

        NBNightManager night;
        Transform hinge, bolt;
        float openAmount, openTarget, shake;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            Build();
        }

        void Build()
        {
            var root = new GameObject("HouseDoor").transform;
            root.position = NBRoom.DoorCenter;
            root.rotation = Quaternion.Euler(0, -90f, 0); // local +Z faces into the room (-X)
            Root = root;
            var wood = NBMat.Lit(new Color(0.32f, 0.22f, 0.15f), 0f, 0.35f);
            var frame = NBMat.Lit(new Color(0.2f, 0.15f, 0.11f), 0f, 0.3f);
            var metal = NBMat.Lit(new Color(0.6f, 0.58f, 0.5f), 0.9f, 0.6f);
            var black = NBMat.Lit(Color.black, 0f, 0f);

            NBProp.Box("Void", root, new Vector3(0, 1.0f, -0.03f), new Vector3(0.86f, 2.0f, 0.01f), black, false);
            NBProp.Box("FrameL", root, new Vector3(-0.47f, 1.03f, 0.02f), new Vector3(0.08f, 2.06f, 0.08f), frame);
            NBProp.Box("FrameR", root, new Vector3(0.47f, 1.03f, 0.02f), new Vector3(0.08f, 2.06f, 0.08f), frame);
            NBProp.Box("FrameTop", root, new Vector3(0, 2.07f, 0.02f), new Vector3(1.02f, 0.08f, 0.08f), frame);

            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(-0.43f, 0, 0.0f);
            NBProp.Box("Slab", hinge, new Vector3(0.43f, 1.0f, 0.0f), new Vector3(0.86f, 2.0f, 0.045f), wood);
            NBProp.Box("PanelTop", hinge, new Vector3(0.43f, 1.45f, 0.026f), new Vector3(0.6f, 0.7f, 0.01f), frame, false);
            NBProp.Box("PanelLow", hinge, new Vector3(0.43f, 0.5f, 0.026f), new Vector3(0.6f, 0.7f, 0.01f), frame, false);
            NBProp.Cyl("Knob", hinge, new Vector3(0.76f, 1.0f, 0.05f), new Vector3(0.055f, 0.03f, 0.055f), metal, new Vector3(90, 0, 0));
            NBProp.Box("BoltPlate", hinge, new Vector3(0.76f, 1.18f, 0.03f), new Vector3(0.06f, 0.09f, 0.012f), metal, false);
            bolt = new GameObject("BoltPivot").transform;
            bolt.SetParent(hinge, false);
            bolt.localPosition = new Vector3(0.76f, 1.18f, 0.04f);
            NBProp.Box("BoltTurn", bolt, Vector3.zero, new Vector3(0.012f, 0.05f, 0.015f), metal, false);

            var u = hinge.gameObject.AddComponent<NBUsable>();
            u.range = 1.7f;
            u.canUse = () => !Open;
            u.promptFunc = () => Locked ? NBLoc.T("sc_unlock") : NBLoc.T("sc_lock");
            u.onUse = () => SetLocked(!Locked, true);
        }

        public void SetLocked(bool v, bool byPlayer)
        {
            Locked = v;
            NBStingers.At(NBStingers.Instance.lockClick, bolt.position, 1f, byPlayer ? 6f : 14f);
            if (byPlayer && NBDirector.Instance != null) NBDirector.Instance.Note(v ? "door-locked" : "door-unlocked");
        }

        void Update()
        {
            if (hinge == null) return;
            openAmount = Mathf.MoveTowards(openAmount, openTarget, Time.deltaTime * 0.35f);
            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 4f);
            float wobble = shake > 0f ? Mathf.Sin(Time.time * 60f) * shake * 1.5f : 0f;
            hinge.localRotation = Quaternion.Euler(0, -openAmount * 95f + wobble, 0); // swings into the room
            bolt.localRotation = Quaternion.Euler(0, 0, Locked ? 90f : 0f);
        }

        static void Note(string what) { if (NBDirector.Instance != null) NBDirector.Instance.Note(what); }

        Vector3 SoundPos => Root.position + Root.forward * -0.2f + Vector3.up * 1.2f;

        /// Knocking while UNIT-7 sits right there in its chair. Who is that, then?
        public IEnumerator KnockOnly()
        {
            EventRunning = true;
            var st = NBStingers.Instance;
            NBStingers.At(st.doorKnock, SoundPos, 1f, 16f);
            shake = 0.6f;
            yield return new WaitForSeconds(3f);
            NBStingers.At(st.doorKnock, SoundPos, 0.7f, 16f, 0.9f);
            shake = 0.4f;
            yield return new WaitForSeconds(2f);
            if (night.Running) night.Say("v_heardthat");
            EventRunning = false;
        }

        /// The full door set piece. Returns with chase started if the door was unlocked.
        public IEnumerator ComeThroughDoor()
        {
            var robot = night.robot;
            if (robot == null || EventRunning || robot.Attacking || robot.Scripted) yield break;
            EventRunning = true;
            var st = NBStingers.Instance;

            // 1. it leaves when you're not looking (or the lights blink)
            float wait = 0f;
            while (robot.IsSeenByPlayer() && wait < 12f && night.Running) { wait += Time.deltaTime; yield return null; }
            if (!night.Running) { EventRunning = false; yield break; }
            if (wait >= 12f) { night.ForceBlackout(0.4f); yield return new WaitForSeconds(0.1f); }
            if (NBStraps.Instance != null && NBStraps.Instance.Active) { NBStraps.Instance.Break(); yield return new WaitForSeconds(1.5f); }
            robot.Scripted = true;
            robot.transform.position = NBRoom.Outside;
            Note("door-left");
            NBStingers.At(st.doorCreak, SoundPos, 0.35f, 16f, 1.3f);
            yield return new WaitForSeconds(4f);

            // 2. it wants back in
            NBStingers.At(st.doorKnock, SoundPos, 1f, 16f);
            shake = 0.6f;
            yield return new WaitForSeconds(1.6f);
            night.Say("v_letmein");
            WantsIn = true;
            if (!Locked && !(NBBarricade.Instance != null && NBBarricade.Instance.InPlace)) Note("door-knocking");
            NBStingers.At(st.handleRattle, SoundPos, 1f, 16f);
            shake = 0.8f;
            st.Play(NBSting.Riser, 0.6f);
            if (NBDirector.Instance != null) NBDirector.Instance.Hint(Locked ? NBLoc.T("sc_hint_door_locked") : NBLoc.T("sc_hint_door_open"), 6f);
            float t = 0f;
            while (t < 6f && night.Running) { t += Time.deltaTime; yield return null; }
            WantsIn = false;
            if (!night.Running) { if (!night.InCutscene) { robot.Scripted = false; robot.SnapTo(0); } EventRunning = false; yield break; }

            bool barricaded = NBBarricade.Instance != null && NBBarricade.Instance.InPlace;
            if (Locked || barricaded)
            {
                if (barricaded) { openTarget = Locked ? 0f : 0.08f; }
                for (int i = 0; i < 3; i++)
                {
                    NBStingers.At(st.doorBang, SoundPos, 1f, 18f, Random.Range(0.9f, 1.05f));
                    shake = 1.5f;
                    night.player.Shake(0.25f);
                    yield return new WaitForSeconds(Random.Range(0.5f, 0.9f));
                }
                if (barricaded) NBBarricade.Instance.Knocked();
                openTarget = 0f;
                yield return new WaitForSeconds(2.5f);
                night.Say("v_lockedout");
                night.AddAwareness(0.04f);
                yield return new WaitForSeconds(2f);
                // back in its chair the next time the lights blink, as if it never left
                night.ForceBlackout(0.5f);
                yield return new WaitForSeconds(0.1f);
                robot.Scripted = false;
                robot.SnapTo(0);
                if (NBDirector.Instance != null) NBDirector.Instance.Note("door-held");
            }
            else
            {
                // 3. the door opens by itself, slowly
                NBStingers.At(st.doorCreak, SoundPos, 1f, 16f, 0.85f);
                openTarget = 0.75f;
                yield return new WaitForSeconds(1.2f);
                robot.transform.SetPositionAndRotation(Root.position + Root.forward * 0.35f, Quaternion.LookRotation(Root.forward, Vector3.up));
                robot.Body.ApplyPose(NBPose.Stand, 1f);
                robot.Body.head.localRotation = Quaternion.Euler(-5f, 0, 35f);
                st.Play(NBSting.Hit, 1f);
                night.Spike(0.8f);
                yield return new WaitForSeconds(0.9f);
                robot.Scripted = false;
                if (NBChase.Instance != null) NBChase.Instance.StartChase(false, "door");
                yield return new WaitForSeconds(2f);
                openTarget = 0f;
            }
            EventRunning = false;
        }

        /// You hear the bolt turn. By itself.
        public bool SneakUnlock()
        {
            if (!Locked || EventRunning) return false;
            SetLocked(false, false);
            NBStingers.Instance.Play(NBSting.Drop, 0.5f);
            return true;
        }
    }
}
