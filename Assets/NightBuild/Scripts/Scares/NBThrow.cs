using System.Collections;
using UnityEngine;

namespace NightBuild
{
    /// [G] throw a bolt. Where it lands makes noise: UNIT-7 turns toward it, a chasing robot goes for it,
    /// a searching robot leaves to check it, a listening robot hears it instead of you.
    public class NBThrow : MonoBehaviour
    {
        public static NBThrow Instance { get; private set; }
        public int bolts = 3;
        public float throwSpeed = 9f;
        public static Vector3 LastNoisePos { get; private set; }
        public static float LastNoiseTime { get; private set; } = -99f;
        /// True if a decoy landed in the last few seconds, at least minDist from the player.
        public static bool RecentDecoy(float seconds, float minDist = 2.2f)
        {
            var n = NBNightManager.Instance;
            if (n == null || n.player == null || Time.time - LastNoiseTime > seconds) return false;
            return Vector3.Distance(LastNoisePos, n.player.transform.position) >= minDist;
        }

        NBNightManager night;
        Material boltMat;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; boltMat = NBMat.Lit(new Color(0.55f, 0.55f, 0.52f), 0.9f, 0.5f); }

        public void AddBolts(int n) { bolts += n; }

        void Update()
        {
            if (night == null || !night.Running || night.TerminalOpen || NBNotes.Reading) return;
            if (!NBInputX.Pressed(NBAct.Throw)) return;
            if (bolts <= 0) { NBStingers.Instance.Ui(NBStingers.Instance.lockClick, 0.3f); return; }
            bolts--;
            var cam = night.player.cam.transform;
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = "ThrownBolt";
            g.layer = 2; // the robot's and player's raycasts ignore it
            g.transform.localScale = new Vector3(0.025f, 0.035f, 0.025f);
            g.transform.position = cam.position + cam.forward * 0.4f + cam.right * 0.1f;
            g.GetComponent<Renderer>().sharedMaterial = boltMat;
            var rb = g.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = cam.forward * throwSpeed + Vector3.up * 1.2f;
            rb.angularVelocity = Random.insideUnitSphere * 20f;
            g.AddComponent<NBBolt>();
            Destroy(g, 20f);
        }

        public static void MakeNoise(Vector3 pos)
        {
            LastNoisePos = pos;
            LastNoiseTime = Time.time;
            var n = NBNightManager.Instance;
            var robot = n != null ? n.robot : null;
            if (robot == null || robot.Attacking) return;
            if (NBChase.Instance != null && NBChase.Instance.Active) { NBChase.Instance.Distract(pos, 3.5f); Note("decoy"); return; }
            if (robot.Scripted || robot.Peeking) return;
            // it stops and looks toward the sound for a few seconds
            if (Vector3.Distance(pos, n.player.transform.position) > 2.2f && Vector3.Distance(pos, robot.transform.position) < 7f)
            {
                robot.FreezeTime = Mathf.Max(robot.FreezeTime, 4f);
                if (NBRobotAnims.Instance != null) NBRobotAnims.Instance.StartCoroutine(LookAt(robot, pos));
                Note("decoy");
            }
        }

        static IEnumerator LookAt(NBRobot robot, Vector3 pos)
        {
            robot.NeckOverride = true;
            float t = 0f;
            while (t < 3.5f && !robot.Attacking && !robot.Scripted)
            {
                t += Time.deltaTime;
                Vector3 local = robot.Body.neck.parent.InverseTransformPoint(pos);
                var e = Quaternion.LookRotation(local.normalized, Vector3.up).eulerAngles;
                robot.NeckOverrideRotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, e.x), -35, 35), Mathf.Clamp(Mathf.DeltaAngle(0, e.y), -110, 110), 0);
                yield return null;
            }
            robot.NeckOverride = false;
        }

        static void Note(string what) { if (NBDirector.Instance != null) NBDirector.Instance.Note(what); }
    }
}
