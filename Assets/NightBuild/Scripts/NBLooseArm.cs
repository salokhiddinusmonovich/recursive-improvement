using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// UNIT-7's spare left arm, lying on the workbench.
    /// It is a second copy of the robot model, but only the triangles of the ShoulderL chain are kept, baked into a
    /// RIGID mesh at the robot's own size. (It used to stay skinned with the rest of the body collapsed into the shoulder:
    /// every vertex partly weighted to the torso then stretched across the room, a grey ball sat at the shoulder and
    /// the cables became long straight lines.)
    /// The robot's own arm is hidden the same way: its arm triangles are taken out of the mesh, nothing is scaled,
    /// so the wires at its shoulder never stretch. ShowRobotArm() puts them back.
    public class NBLooseArm : MonoBehaviour
    {
        public static NBLooseArm Instance;
        public Vector3 layPoint;          // where it rests on the bench (world)
        public Vector3 layDir = Vector3.right;
        public Transform Shoulder { get; private set; }
        Transform wrist, elbow;
        readonly List<Renderer> rigid = new List<Renderer>();

        void Awake()
        {
            Instance = this;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "ShoulderL") Shoulder = t;
                else if (t.name == "WristL") wrist = t;
                else if (t.name == "ElbowL") elbow = t;
            }
            if (Shoulder == null) { enabled = false; return; }
            // the same size as the robot it belongs to
            var robotModel = GameObject.Find("UNIT7_Model");
            if (robotModel != null) transform.localScale = robotModel.transform.lossyScale;

            var chain = new HashSet<Transform>(Shoulder.GetComponentsInChildren<Transform>(true));
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var baked = new Mesh(); baked.name = smr.sharedMesh.name + "_arm";
                smr.BakeMesh(baked, true);
                if (!KeepTriangles(baked, smr.sharedMesh, smr.bones, chain, true)) { smr.enabled = false; continue; }
                var go = new GameObject(smr.name + "_RigidArm");
                go.layer = smr.gameObject.layer;
                go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = baked;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = smr.sharedMaterials;
                go.transform.SetParent(Shoulder, true);
                rigid.Add(mr);
                smr.enabled = false;
            }
            Shoulder.SetParent(transform, true);
            Shoulder.rotation = Quaternion.FromToRotation(Along, layDir) * Shoulder.rotation;
            Shoulder.position += layPoint + Vector3.up * 0.035f - Mid;
        }

        /// Keep only the triangles that belong to the arm chain (arm=true) or only the others (arm=false).
        /// Returns false when nothing is left.
        static bool KeepTriangles(Mesh target, Mesh weightsFrom, Transform[] bones, HashSet<Transform> chain, bool arm)
        {
            var bw = weightsFrom.boneWeights;
            if (bw == null || bw.Length == 0) return !arm;
            var w = new float[bw.Length];
            System.Func<int, float, float> W = (b, x) => b >= 0 && b < bones.Length && bones[b] != null && chain.Contains(bones[b]) ? x : 0f;
            for (int i = 0; i < bw.Length; i++)
                w[i] = W(bw[i].boneIndex0, bw[i].weight0) + W(bw[i].boneIndex1, bw[i].weight1) + W(bw[i].boneIndex2, bw[i].weight2) + W(bw[i].boneIndex3, bw[i].weight3);
            bool any = false;
            for (int s = 0; s < target.subMeshCount; s++)
            {
                var tri = target.GetTriangles(s);
                var keep = new List<int>(tri.Length);
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    bool isArm = w[tri[i]] > 0.5f && w[tri[i + 1]] > 0.5f && w[tri[i + 2]] > 0.5f;
                    if (isArm == arm) { keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]); }
                }
                target.SetTriangles(keep, s);
                any |= keep.Count > 0;
            }
            return any;
        }

        // ---- the robot's own left arm ----
        static readonly List<(SkinnedMeshRenderer r, Mesh orig)> hiddenOn = new List<(SkinnedMeshRenderer, Mesh)>();

        public static void HideRobotArm(Transform robotModel)
        {
            if (robotModel == null || hiddenOn.Count > 0) return;
            Transform sh = null;
            foreach (var t in robotModel.GetComponentsInChildren<Transform>(true)) if (t.name == "ShoulderL") { sh = t; break; }
            if (sh == null) return;
            var chain = new HashSet<Transform>(sh.GetComponentsInChildren<Transform>(true));
            foreach (var smr in robotModel.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var orig = smr.sharedMesh; if (orig == null) continue;
                var m = Object.Instantiate(orig); m.name = orig.name + "_noArm";
                KeepTriangles(m, orig, smr.bones, chain, false);
                smr.sharedMesh = m;
                hiddenOn.Add((smr, orig));
            }
        }

        public static void ShowRobotArm()
        {
            foreach (var (r, orig) in hiddenOn) if (r != null) r.sharedMesh = orig;
            hiddenOn.Clear();
        }

        public Vector3 Along => wrist != null ? (wrist.position - Shoulder.position).normalized : -Shoulder.up;
        public Vector3 Mid => wrist != null ? (Shoulder.position + wrist.position) * 0.5f : Shoulder.position;
        public Vector3 Upper => Shoulder.position + Along * 0.07f;     // where the right hand grabs (upper arm)
        public Vector3 Fore => elbow != null ? Vector3.Lerp(elbow.position, wrist != null ? wrist.position : elbow.position, 0.35f) : Shoulder.position + Along * 0.36f;

        /// 03:12: it lies on the desk, palm up.
        public void ShowOnDeskPalmUp(Vector3 at)
        {
            if (Shoulder == null) return;
            foreach (var r in rigid) r.enabled = true;
            Shoulder.rotation = Quaternion.FromToRotation(Along, Vector3.left) * Shoulder.rotation;
            Shoulder.rotation = Quaternion.AngleAxis(180f, Along) * Shoulder.rotation;   // palm up
            Shoulder.position += at + Vector3.up * 0.035f - Mid;
        }

        public void Show() { foreach (var r in rigid) if (r != null) r.enabled = true; }

        public void Hide() { foreach (var r in rigid) if (r != null) r.enabled = false; foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
    }
}
