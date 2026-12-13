using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace NightBuild
{
    /// Drives a skinned model (the sculpted UNIT-7) from the primitive joint rig of NBRobotBody.
    /// The primitive rig stays the "control rig" (its renderers are hidden), so every pose, head turn
    /// and scare that rotates those joints moves the real model too:
    ///   bone.rotation = control.rotation * offset, offset captured with both rigs in their rest pose.
    [ExecuteAlways]
    [DefaultExecutionOrder(1000)]
    public class NBRobotSkin : MonoBehaviour
    {
        public Transform[] controls;
        public Transform[] bones;
        public Quaternion[] offsets;
        public Transform hipsControl, hipsBone;
        public Vector3 hipsLocalOffset;
        public Transform neckControl, neckBone;   // the neck also follows position (neck-stretch scares)
        public Vector3 neckLocalOffset;

        // ---- sculpted clips from UNIT7.fbx (StandUp_Jerky, Lunge_Scare, Head_Snap180, Idle_Twitch, Creep_LeanCorner) ----
        public AnimationClip[] clips;
        public GameObject model;
        public Avatar avatar;
        PlayableGraph graph; AnimationPlayableOutput graphOut; AnimationClipPlayable clipPlayable; Animator clipAnimator;

        void EnsureGraph()
        {
            if (graph.IsValid()) return;
            clipAnimator = model.GetComponent<Animator>();
            if (clipAnimator == null) clipAnimator = model.AddComponent<Animator>();
            if (avatar != null) clipAnimator.avatar = avatar;
            clipAnimator.applyRootMotion = false;
            clipAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("UNIT7_Clips");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            graphOut = AnimationPlayableOutput.Create(graph, "out", clipAnimator);
        }

        /// Editor check: pose the model at time t of a clip (no blending).
        public bool DebugSample(string name, float t)
        {
            if (clips == null) return false;
            foreach (var c in clips) if (c != null && c.name.EndsWith(name)) { Sync(); SampleClip(c, t * c.length); return true; }
            return false;
        }

        void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }

        void SampleClip(AnimationClip c, float t)
        {
            EnsureGraph();
            if (!clipPlayable.IsValid() || clipPlayable.GetAnimationClip() != c)
            {
                if (clipPlayable.IsValid()) clipPlayable.Destroy();
                clipPlayable = AnimationClipPlayable.Create(graph, c);
                clipPlayable.SetApplyFootIK(false);
                graphOut.SetSourcePlayable(clipPlayable);
            }
            clipPlayable.SetTime(t);
            graph.Evaluate(0f);
        }
        public Transform rootBone, jawBone;
        /// When set, the head turns its face to this point after everything else (the kill: it keeps its eyes on yours).
        public Vector3? FaceTarget; public float FaceWeight = 1f;
        Transform headBoneT; Vector3 headFwdLocal;   // v4: Root carries the takes' root motion (the AI moves the robot itself), Jaw opens
        Vector3 rootRestPos; Quaternion rootRestRot; bool rootRestSet;
        public bool HasClip(string n) { if (clips == null) return false; foreach (var c in clips) if (c != null && c.name.EndsWith(n)) return true; return false; }
        AnimationClip curClip;
        float clipT, clipLen, clipSpeed = 1f, clipWeight = 1f;
        bool clipUpper, clipLoop, clipHipsRig;
        float stopT = -1f;
        float twitchTimer = 12f;
        static readonly string[] LowerBones = { "Hips", "HipL", "HipR", "KneeL", "KneeR", "AnkleL", "AnkleR", "Root" };
        Quaternion[] ctrlRot;
        Vector3 ctrlHips;

        public bool ClipPlaying => curClip != null;

        /// Plays a sculpted clip over the control rig. duration > 0 time-stretches it; upperOnly leaves hips and legs to the rig.
        public bool PlayClip(string name, float duration = -1f, bool upperOnly = false, float weight = 1f, bool loop = false, bool hipsFromRig = false)
        {
            if (clips == null || model == null) return false;
            foreach (var c in clips)
                if (c != null && c.name.EndsWith(name))
                {
                    if (loop && curClip == c && clipLoop) { stopT = -1f; return true; }
                    if (curClip != null && curClip != c && lastOut != null && Application.isPlaying) { snap = (Quaternion[])lastOut.Clone(); snapHips = lastHips; xfade = 0f; }   // inertial blend from the pose we were in
                    curClip = c; clipT = 0f; clipLen = c.length; clipUpper = upperOnly; clipWeight = weight;
                    clipLoop = loop; clipHipsRig = hipsFromRig; stopT = -1f;
                    clipSpeed = duration > 0f && c.length > 0f ? c.length / duration : 1f;
                    Debug.Log("NB anim: UNIT-7 plays " + c.name);
                    return true;
                }
            return false;
        }

        Quaternion[] lastOut, snap; Vector3 lastHips, snapHips; float xfade = 9f;
        const float XFade = 0.25f;
        /// Clip-to-clip changes ease out of the previous final pose over 0.25 s (no snapping between takes).
        void Inertialize()
        {
            if (lastOut == null || lastOut.Length != bones.Length) lastOut = new Quaternion[bones.Length];
            if (snap != null && xfade < XFade)
            {
                xfade += Time.deltaTime;
                float k = Mathf.Clamp01(xfade / XFade); k = k * k * (3f - 2f * k);
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && i < snap.Length) bones[i].localRotation = Quaternion.Slerp(snap[i], bones[i].localRotation, k);
                if (hipsBone != null) hipsBone.localPosition = Vector3.Lerp(snapHips, hipsBone.localPosition, k);
            }
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) lastOut[i] = bones[i].localRotation;
            if (hipsBone != null) lastHips = hipsBone.localPosition;
        }

        public void SetSpeed(float k) { clipSpeed *= k; }
        /// Freeze the clip in place (0) or run it at a rate; never exactly 0 (the blend divides by it).
        public float Speed { get => clipSpeed; set => clipSpeed = Mathf.Max(0.0001f, value); }

        /// Fade the current clip out over 0.2 s.
        public void StopClip() { if (curClip != null && stopT < 0f) stopT = 0.2f; }

        public static void TryStop(Component on)
        {
            var sk = on != null ? on.GetComponentInParent<NBRobotSkin>() : null;
            if (sk == null) sk = on != null ? on.GetComponentInChildren<NBRobotSkin>() : null;
            if (sk != null) sk.StopClip();
        }

        public static bool TryLoop(Component on, string name, float speed = 1f)
        {
            var sk = on != null ? on.GetComponentInParent<NBRobotSkin>() : null;
            if (sk == null) sk = on != null ? on.GetComponentInChildren<NBRobotSkin>() : null;
            if (sk == null) return false;
            bool ok = sk.PlayClip(name, -1f, false, 1f, true, true);
            if (ok) sk.clipSpeed = speed;
            return ok;
        }

        public static bool TryPlay(Component on, string name, float duration = -1f, bool upperOnly = false)
        {
            var sk = on != null ? on.GetComponentInParent<NBRobotSkin>() : null;
            if (sk == null) sk = on != null ? on.GetComponentInChildren<NBRobotSkin>() : null;
            return sk != null && sk.PlayClip(name, duration, upperOnly);
        }

        void LateUpdate()
        {
            Sync();
            if (!Application.isPlaying) return;
            if (curClip == null)
            {
                // seated and idle: an occasional nervous twitch of the upper body
                var robot = GetComponent<NBRobot>();
                twitchTimer -= Time.deltaTime;
                if (twitchTimer <= 0f)
                {
                    twitchTimer = Random.Range(9f, 18f);
                    if (robot != null && !robot.Attacking && !robot.Scripted && !robot.Peeking && robot.PoseIndex == 0)
                        PlayClip("Idle_Twitch", -1f, true, 0.7f);
                    return;
                }
                // otherwise a slow living seated loop under everything (breathing, settling), head stays with the rig
                if (robot != null && !robot.Attacking && !robot.Peeking && !robot.Scripted && robot.PoseIndex == 0)
                    PlayClip("Sit_Idle", -1f, true, 0.55f, true, true);
                return;
            }
            if (curClip != null && curClip.name.EndsWith("Sit_Idle") && stopT < 0f)
            {
                var rb = GetComponent<NBRobot>();
                if (rb != null && (rb.Attacking || rb.Peeking || rb.Scripted || rb.PoseIndex != 0)) StopClip();
            }
            clipT += Time.deltaTime * clipSpeed;
            float w;
            if (clipLoop)
            {
                if (clipT >= clipLen) clipT %= clipLen;
                w = clipWeight * Mathf.Clamp01(clipT / clipSpeed / 0.2f + (clipT > 0.2f * clipSpeed ? 1f : 0f));
            }
            else
            {
                if (clipT >= clipLen) { curClip = null; return; }
                // blend in/out over 0.15 s of real time
                float realLeft = (clipLen - clipT) / clipSpeed, realIn = clipT / clipSpeed;
                w = clipWeight * Mathf.Clamp01(Mathf.Min(realIn, realLeft) / 0.15f);
            }
            if (stopT >= 0f)
            {
                stopT -= Time.deltaTime;
                if (stopT <= 0f) { curClip = null; stopT = -1f; return; }
                w *= stopT / 0.2f;
            }
            if (ctrlRot == null || ctrlRot.Length != bones.Length) ctrlRot = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) ctrlRot[i] = bones[i].localRotation;
            if (hipsBone != null) ctrlHips = hipsBone.localPosition;
            if (rootBone != null && !rootRestSet) { rootRestPos = rootBone.localPosition; rootRestRot = rootBone.localRotation; rootRestSet = true; }
            SampleClip(curClip, clipT);
            if (rootBone != null) { rootBone.localPosition = rootRestPos; rootBone.localRotation = rootRestRot; }
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                if (b == null) continue;
                bool lower = System.Array.IndexOf(LowerBones, b.name) >= 0;
                if (clipUpper && lower) { b.localRotation = ctrlRot[i]; continue; }
                if (clipHipsRig && (b.name == "Neck" || b.name == "Head")) { b.localRotation = ctrlRot[i]; continue; } // keep the stare
                b.localRotation = Quaternion.Slerp(ctrlRot[i], b.localRotation, w);
            }
            ApplyFace();
            if (hipsBone != null)
            {
                if (clipUpper) hipsBone.localPosition = ctrlHips;
                else if (clipHipsRig) hipsBone.localPosition = new Vector3(ctrlHips.x, Mathf.Lerp(ctrlHips.y, hipsBone.localPosition.y, w), ctrlHips.z);
                else hipsBone.localPosition = Vector3.Lerp(ctrlHips, hipsBone.localPosition, w);
            }
            Inertialize();
        }

        void ApplyFace()
        {
            if (FaceTarget == null || headBoneT == null) return;
            Vector3 cur = headBoneT.rotation * headFwdLocal;
            Vector3 want = (FaceTarget.Value - headBoneT.position).normalized;
            headBoneT.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, want), FaceWeight) * headBoneT.rotation;
        }

        public void Sync()
        {
            if (controls == null || bones == null || offsets == null) return;
            if (hipsControl != null && hipsBone != null) hipsBone.position = hipsControl.TransformPoint(hipsLocalOffset);
            for (int i = 0; i < controls.Length; i++)
                if (controls[i] != null && bones[i] != null) bones[i].rotation = controls[i].rotation * offsets[i];
        }

        /// Call with the control rig in its rest pose (all mapped joints at identity) and the model in bind pose.
        public void Bind(List<Transform> ctrl, List<Transform> bn, Transform hipsCtrl, Transform hipsBn)
        {
            controls = ctrl.ToArray();
            bones = bn.ToArray();
            offsets = new Quaternion[controls.Length];
            for (int i = 0; i < controls.Length; i++)
                offsets[i] = Quaternion.Inverse(controls[i].rotation) * bones[i].rotation;
            hipsControl = hipsCtrl; hipsBone = hipsBn;
            if (hipsCtrl != null && hipsBn != null) hipsLocalOffset = hipsCtrl.InverseTransformPoint(hipsBn.position);
            headBoneT = null;
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].name == "Head") headBoneT = bones[i];
            if (headBoneT != null) headFwdLocal = Quaternion.Inverse(headBoneT.rotation) * transform.forward;
            neckControl = neckBone = null;
            for (int i = 0; i < controls.Length; i++)
                if (bones[i] != null && bones[i].name == "Neck") { neckControl = controls[i]; neckBone = bones[i]; }
            if (neckControl != null) neckLocalOffset = neckControl.InverseTransformPoint(neckBone.position);
        }
    }
}
