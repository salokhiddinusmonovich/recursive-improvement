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
            head = null;
            // the model: headless Blender (Tools/street/blender/zarya.py), 1.75 m, origin at the feet, facing +Z
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(NBStreetKit.ThirdDir + (sitting ? "/Zarya/zarya_sit.glb" : "/Zarya/zarya_stand.glb"));
            if (src != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "Model"; inst.transform.SetParent(root.transform, false);
                DirtyZarya(inst, sitting ? "ZSit" : "ZStand");
                inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
                var h = inst.transform.Find("Head");
                if (h != null)
                {
                    // a pivot at the neck that the game can turn; the head mesh hangs under it
                    var hp = new GameObject("Head"); hp.transform.SetParent(root.transform, false);
                    hp.transform.position = h.position; hp.transform.rotation = root.transform.rotation;
                    h.SetParent(hp.transform, true); h.name = "HeadMesh";
                    head = hp.transform;
                    // the faceplate side must face +Z: the sensor is the brightest, most forward point of the head
                    var hb = h.GetComponent<Renderer>().bounds;
                    var bb = inst.GetComponentInChildren<Renderer>().bounds;
                    foreach (var r in inst.GetComponentsInChildren<Renderer>()) bb.Encapsulate(r.bounds);
                    Debug.Log($"NB street: ZARYA model {name} size {bb.size} head at {root.transform.InverseTransformPoint(hp.transform.position)}");
                }
            }
            if (head == null)
            {
                Debug.LogWarning("NB street: zarya glb missing, using a stand-in");
                var hp = new GameObject("Head"); hp.transform.SetParent(root.transform, false); hp.transform.localPosition = new Vector3(0, sitting ? 1.15f : 1.56f, 0);
                head = hp.transform;
            }
            var el2 = new GameObject("Sensor"); el2.transform.SetParent(head, false); el2.transform.localPosition = new Vector3(0, 0.012f, 0.145f);  // just in front of the slit (v3 mask: eye line ~1 cm above the neck pivot)
            eye = el2.AddComponent<Light>(); eye.type = LightType.Point; eye.color = new Color(0.85f, 0.92f, 1f); eye.intensity = 0.012f; eye.range = 0.25f; eye.shadows = LightShadows.None;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; t.gameObject.isStatic = false; }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.On;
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
