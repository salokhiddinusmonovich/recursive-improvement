using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// The city's ZARYA-UY home robots (NII "ZARYA", 2040): a slim, smooth white-grey shell, dark joints, a dark visor
    /// with one soft-glowing sensor. A different, simpler design from UNIT-7 (UNIT-7 stays locked in the factory).
    public static partial class NBStreetBuilder
    {
        static Material[] zaryaMats;
        static Material[] ZaryaMats()
        {
            if (zaryaMats != null && zaryaMats[0] != null) return zaryaMats;
            zaryaMats = new[]
            {
                NBStreetKit.MatTex("ST_ZaryaShell", null, Vector2.one, new Color(0.62f, 0.62f, 0.6f), 0.55f),
                NBStreetKit.MatTex("ST_ZaryaJoint", null, Vector2.one, new Color(0.06f, 0.06f, 0.065f), 0.35f),
                NBStreetKit.MatTex("ST_ZaryaVisor", null, Vector2.one, new Color(0.02f, 0.02f, 0.025f), 0.9f),
                NBStreetKit.MatTex("ST_ZaryaSensor", null, Vector2.one, new Color(0.5f, 0.6f, 0.65f), 0.5f, null, ZaryaGlow * 2.2f),
            };
            return zaryaMats;
        }
        static readonly Color ZaryaGlow = new Color(0.62f, 0.85f, 1f);

        /// Builds one unit. sitting: hips at bench height, thighs forward, forearms on the knees.
        /// The head is its own child ("Head", pivot at the neck) so it can turn. Origin at the feet, facing +Z.
        static GameObject ZaryaBody(string name, Transform parent, bool sitting, out Transform head, out Light eye)
        {
            var root = new GameObject(name); root.transform.SetParent(parent, false);
            var b = new NBMeshB();
            float hip = sitting ? 0.47f : 0.95f;
            const int S = 10;
            if (!sitting)
            {
                foreach (float sx in new[] { -1f, 1f })
                {
                    float x = 0.1f * sx;
                    b.BoxR(0, new Vector3(x, 0.035f, 0.04f), new Vector3(0.1f, 0.07f, 0.24f), Vector3.zero);          // foot
                    b.Tube(0, new Vector3(x, 0.07f, 0f), new Vector3(x, 0.47f, 0f), 0.045f, 0.06f, S);               // shin
                    b.Tube(1, new Vector3(x, 0.45f, 0f), new Vector3(x, 0.53f, 0f), 0.05f, 0.05f, S, 1, 1, true);    // knee
                    b.Tube(0, new Vector3(x, 0.52f, 0f), new Vector3(x * 1.1f, hip - 0.03f, 0f), 0.06f, 0.075f, S);  // thigh
                }
            }
            else
            {
                foreach (float sx in new[] { -1f, 1f })
                {
                    float x = 0.1f * sx;
                    b.Tube(0, new Vector3(x * 1.1f, hip, 0f), new Vector3(x, hip, 0.42f), 0.075f, 0.06f, S);        // thigh, forward
                    b.Tube(1, new Vector3(x, hip, 0.38f), new Vector3(x, hip, 0.46f), 0.05f, 0.05f, S, 1, 1, true);  // knee
                    b.Tube(0, new Vector3(x, hip - 0.02f, 0.44f), new Vector3(x, 0.07f, 0.47f), 0.06f, 0.045f, S);  // shin, down
                    b.BoxR(0, new Vector3(x, 0.035f, 0.51f), new Vector3(0.1f, 0.07f, 0.24f), Vector3.zero);       // foot
                }
            }
            // pelvis, waist, torso (waisted, wider at the chest), shoulders
            b.Tube(0, new Vector3(-0.15f, hip, 0f), new Vector3(0.15f, hip, 0f), 0.085f, 0.085f, S, 1, 1, true);
            b.Tube(1, new Vector3(0, hip + 0.02f, 0f), new Vector3(0, hip + 0.13f, 0f), 0.075f, 0.075f, S);
            b.Tube(0, new Vector3(0, hip + 0.11f, 0f), new Vector3(0, hip + 0.47f, 0f), 0.12f, 0.165f, 14, 1, 1, true);
            b.Tube(0, new Vector3(0, hip + 0.47f, 0f), new Vector3(0, hip + 0.5f, 0f), 0.165f, 0.12f, 14, 1, 1, true);
            b.Tube(0, new Vector3(-0.235f, hip + 0.46f, 0f), new Vector3(0.235f, hip + 0.46f, 0f), 0.055f, 0.055f, S, 1, 1, true);
            b.BoxR(1, new Vector3(0, hip + 0.33f, 0.155f), new Vector3(0.16f, 0.012f, 0.01f), Vector3.zero);   // a seam line on the chest
            // arms: straight down when standing; forearms on the knees when sitting
            foreach (float sx in new[] { -1f, 1f })
            {
                float x = 0.25f * sx;
                Vector3 sh = new Vector3(x, hip + 0.45f, 0f);
                Vector3 el = sitting ? new Vector3(x * 1.02f, hip + 0.17f, 0.06f) : new Vector3(x * 1.06f, hip + 0.15f, 0f);
                Vector3 wr = sitting ? new Vector3(x * 0.72f, hip + 0.08f, 0.36f) : new Vector3(x * 1.06f, hip - 0.13f, 0.02f);
                b.Tube(0, sh, el, 0.045f, 0.04f, S);
                b.Tube(1, el + Vector3.down * 0.02f, el + Vector3.up * 0.03f, 0.042f, 0.042f, S, 1, 1, true);
                b.Tube(0, el, wr, 0.04f, 0.033f, S);
                Vector3 dir = (wr - el).normalized;
                b.BoxR(1, wr + dir * 0.06f, new Vector3(0.05f, 0.1f, 0.03f), Quaternion.LookRotation(Vector3.forward, dir).eulerAngles);   // hand
            }
            b.Tube(1, new Vector3(0, hip + 0.5f, 0f), new Vector3(0, hip + 0.61f, 0f), 0.03f, 0.03f, 8);            // neck
            var body = NBStreetKit.Obj(name + "_Body", root.transform, b.Build(name + "_Body"), ZaryaMats(), false, false, true);

            // head: a wide rounded capsule, dark visor across the front, one soft sensor in the middle
            var hp = new GameObject("Head"); hp.transform.SetParent(root.transform, false); hp.transform.localPosition = new Vector3(0, hip + 0.6f, 0f);
            var h = new NBMeshB();
            h.Tube(0, new Vector3(-0.12f, 0.11f, 0f), new Vector3(0.12f, 0.11f, 0f), 0.105f, 0.105f, 16, 1, 1, true);
            h.Tube(0, new Vector3(0.12f, 0.11f, 0f), new Vector3(0.15f, 0.11f, 0f), 0.105f, 0.07f, 16, 1, 1, true);
            h.Tube(0, new Vector3(-0.12f, 0.11f, 0f), new Vector3(-0.15f, 0.11f, 0f), 0.105f, 0.07f, 16, 1, 1, true);
            h.Box(2, new Vector3(-0.13f, 0.075f, 0.075f), new Vector3(0.13f, 0.15f, 0.104f), 1f);                    // visor band
            h.BoxR(3, new Vector3(0f, 0.112f, 0.106f), new Vector3(0.036f, 0.022f, 0.006f), Vector3.zero);           // the sensor
            NBStreetKit.Obj(name + "_Head", hp.transform, h.Build(name + "_Head"), ZaryaMats(), false, false, true);
            var el2 = new GameObject("Sensor"); el2.transform.SetParent(hp.transform, false); el2.transform.localPosition = new Vector3(0, 0.112f, 0.16f);
            eye = el2.AddComponent<Light>(); eye.type = LightType.Point; eye.color = ZaryaGlow; eye.intensity = 0.35f; eye.range = 1.1f; eye.shadows = LightShadows.None;
            head = hp.transform;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; t.gameObject.isStatic = false; }
            return root;
        }

        /// The ZARYA-UY unit the game uses as its "robot" (car-lights moment, the bus reflection, the attack).
        static NBStreetRobot MakeZaryaRobot(string name, bool sitting)
        {
            var go = ZaryaBody(name, null, sitting, out var head, out var eye);
            var sr = go.AddComponent<NBStreetRobot>();
            sr.head = head; sr.eye = eye.transform; sr.eyeLight = eye;
            var src = go.AddComponent<AudioSource>(); src.spatialBlend = 1f; src.minDistance = 2f; src.maxDistance = 50f; src.dopplerLevel = 0f; src.playOnAwake = false;
            sr.voice = src;
            go.transform.position = new Vector3(0, -40f, -200f);
            return sr;
        }

        static NBZaryaHaunt Haunt(Transform parent, string name, NBZaryaHaunt.Mode mode, Vector3 pos, float yaw, bool sitting)
        {
            var go = ZaryaBody(name, parent, sitting, out var head, out var eye);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var h = go.AddComponent<NBZaryaHaunt>(); h.mode = mode; h.head = head; h.eyeLight = eye;
            return h;
        }

        /// The street moments: a watcher deep in the courtyard, a unit on a bench that is gone once you have read the
        /// paper, one in the dark near the end that only moves while you are not looking, and a few in lit windows.
        static void BuildZaryaMoments(Transform root, Transform props, List<GameObject> windowCandidates)
        {
            var grp = NBStreetKit.Group("ZaryaUnits", root).transform; grp.gameObject.isStatic = false;
            var steps = PickAll("Robot/nb_robot_step_asphalt_01.ogg", "Robot/nb_robot_step_asphalt_02.ogg", "Robot/nb_robot_step_asphalt_03.ogg");
            var sting = Pick("Robot/nb_robot_servo_short_01.ogg", "Robot/nb_robot_servo_01.ogg");

            // 1. the watcher: deep in the courtyard by the playground, under the mercury lamp; the head follows you
            var w = Haunt(grp, "Zarya_Watcher", NBZaryaHaunt.Mode.Watcher, new Vector3(-25.5f, 0.02f, 85.5f), 95f, false);
            w.wakeRadius = 60f; w.vanishRadius = 12f; w.goneSting = sting;
            groundProps.Add(w.transform);

            // 2. on a bench across the road from the newspaper bin; gone after you have read it
            var bench = NBStreetParts.Bench("ZaryaBench", props);
            bench.transform.position = new Vector3(WalkInR + 0.6f, 0.08f, 46f); bench.transform.rotation = Quaternion.Euler(0, 90f, 0);   // seat faces the road (-X)
            groundProps.Add(bench.transform);
            var bu = Haunt(grp, "Zarya_Bench", NBZaryaHaunt.Mode.Bench, bench.transform.position + new Vector3(0.08f, 0f, 0f), -90f, true);
            bu.wakeRadius = 40f; bu.vanishRadius = 6f;

            // 3. freeze-when-seen near the end: in the dark between the dead lamps, a few steps closer each time you look away
            var c = Haunt(grp, "Zarya_Creep", NBZaryaHaunt.Mode.Creep, new Vector3(3.8f, 0.02f, 176f), -150f, false);
            c.wakeRadius = 26f; c.vanishRadius = 6.5f; c.maxSteps = 4; c.stepLength = 2.4f; c.stepInterval = 1.4f; c.steps = steps; c.goneSting = sting;

            // 4. a few lit windows with a unit standing in them (from the epilogue's window set, but lit from the start)
            int made = 0;
            foreach (var go in windowCandidates)
            {
                if (made >= 4) break;
                Vector3 p = go.transform.position;
                if (p.z < 40f || p.z > 175f || p.y > 12f) continue;
                Vector3 front = go.transform.rotation * Vector3.back;
                if (front.x * -Mathf.Sign(p.x) < 0.7f) continue;                 // must face the street
                if (made > 0 && Mathf.Abs(p.z - lastWinZ) < 25f) continue;
                var copy = Object.Instantiate(go, grp); copy.name = "Zarya_Window"; copy.SetActive(true);
                copy.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
                var h = copy.AddComponent<NBZaryaHaunt>(); h.mode = NBZaryaHaunt.Mode.Window; h.wakeRadius = 70f; h.seenHeights = new[] { 0.9f, 0.45f };
                lastWinZ = p.z; made++;
            }
            Debug.Log($"NB street: ZARYA-UY moments: watcher, bench, creep, {made} windows");
        }
        static float lastWinZ;
    }
}
