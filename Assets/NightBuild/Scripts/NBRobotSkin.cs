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
            TameArms();
            PlantFeet();
            MeasureSlide();
        }

        // ---------------- locomotion quality: arms, stride matching, foot-slide measurement ----------------
        Transform shL, shR;
        /// The run take swings one arm straight out sideways (it reads as "flying"): keep both upper arms within 48 degrees
        /// of hanging, measured sideways from the body, so the run stays a run.
        void TameArms()
        {
            if (curClip == null || !curClip.name.EndsWith("Chase_Run") || model == null) return;
            if (shL == null) foreach (var t in model.GetComponentsInChildren<Transform>(true)) { if (t.name == "ShoulderL") shL = t; else if (t.name == "ShoulderR") shR = t; }
            foreach (var sh in new[] { shL, shR })
            {
                if (sh == null || sh.childCount == 0) continue;
                Vector3 dir = (sh.GetChild(0).position - sh.position).normalized;
                Vector3 side = transform.right * (sh == shL ? -1f : 1f);
                float lateral = Vector3.Dot(dir, side), down = -Vector3.Dot(dir, Vector3.up);
                float ang = Mathf.Atan2(lateral, Mathf.Max(0.01f, down)) * Mathf.Rad2Deg;
                if (ang > 48f) sh.rotation = Quaternion.AngleAxis((ang - 48f) * (sh == shL ? 1f : -1f), transform.forward) * sh.rotation;
            }
        }

        readonly Dictionary<string, float> natural = new Dictionary<string, float>();
        /// How fast the ground moves under the planted foot in a loop at 1x (m/s): the stride's own speed.
        public float NaturalSpeed(string name)
        {
            if (natural.TryGetValue(name, out var v)) return v;
            AnimationClip c = null; foreach (var k in clips) if (k != null && k.name.EndsWith(name)) c = k;
            FindAnkles();
            if (c == null || ankleL == null || ankleR == null) return natural[name] = name.Contains("Run") ? 2.25f : 0.9f;
            const int N = 60; float dist = 0f, time = 0f;
            Vector3 pl = Vector3.zero, pr = Vector3.zero; bool first = true;
            for (int i = 0; i <= N; i++)
            {
                SampleClip(c, c.length * i / N);
                Vector3 l = transform.InverseTransformPoint(ankleL.position), r = transform.InverseTransformPoint(ankleR.position);
                if (!first)
                {
                    bool leftDown = l.y < r.y;
                    float dz = leftDown ? l.z - pl.z : r.z - pr.z;   // the stance foot slides backward in model space
                    if (dz < 0f) { dist += -dz; }
                    time += c.length / N;
                }
                pl = l; pr = r; first = false;
            }
            SampleClip(curClip != null ? curClip : c, clipT);
            v = time > 0f ? Mathf.Clamp(dist / time, 0.3f, 6f) : 1f;
            Debug.Log($"NB anim: natural speed {name} = {v:0.00} m/s");
            return natural[name] = v;
        }

        /// Loop a locomotion take with its stride matched to the agent's ground speed (no foot sliding).
        public bool LoopMatched(string name, float groundSpeed, float min = 0.35f, float max = 2.6f)
        {
            if (!PlayClip(name, -1f, false, 1f, true, true) && (curClip == null || !curClip.name.EndsWith(name))) return false;
            clipSpeed = Mathf.Clamp(groundSpeed / NaturalSpeed(name), min, max);
            return true;
        }

        // foot slide: world speed of the planted foot while the robot walks (target < 0.05 m/s)
        readonly List<float> slide = new List<float>(); float slideLog = 10f; Vector3 lastFootL, lastFootR; bool footInit;
        public static string LastSlideReport;
        void MeasureSlide()
        {
            if (ankleL == null || ankleR == null || curClip == null || !clipLoop || clipSpeed < 0.05f) { footInit = false; return; }
            Vector3 l = ankleL.position, r = ankleR.position;
            if (footInit && Time.deltaTime > 0f)
            {
                bool leftDown = l.y < r.y;
                Vector3 d = leftDown ? l - lastFootL : r - lastFootR; d.y = 0f;
                float lowY = Mathf.Min(l.y, r.y) - transform.position.y;
                if (lowY < ankleRest + 0.03f) slide.Add(d.magnitude / Time.deltaTime);
            }
            lastFootL = l; lastFootR = r; footInit = true;
            slideLog -= Time.deltaTime;
            if (slideLog <= 0f && slide.Count > 20)
            {
                slide.Sort();
                LastSlideReport = $"{curClip.name.Split('|')[^1]} x{clipSpeed:0.00} planted p50={slide[slide.Count / 2]:0.000} p95={slide[(int)(slide.Count * 0.95f)]:0.000} m/s n={slide.Count}";
                Debug.Log("NB anim slide " + LastSlideReport);
                slide.Clear(); slideLog = 10f;
            }
        }

        // ---------------- planted freezes and feet on the floor ----------------
        Transform ankleL, ankleR; float ankleRest = -1f; Vector3 modelBase; bool modelBaseSet; float plantOff;
        readonly Dictionary<AnimationClip, float[]> plantTimes = new Dictionary<AnimationClip, float[]>();

        void FindAnkles()
        {
            if (ankleL != null || bones == null) return;
            if (model == null) return;
            Transform kL = null, kR = null;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "AnkleL" || t.name == "FootL") ankleL = ankleL ?? t;
                else if (t.name == "AnkleR" || t.name == "FootR") ankleR = ankleR ?? t;
                else if (t.name == "KneeL") kL = t; else if (t.name == "KneeR") kR = t;
            }
            // no ankle bones: the deepest joint under each knee is the foot
            Transform Deepest(Transform k) { if (k == null) return null; Transform d = k; int dd = 0; foreach (var t in k.GetComponentsInChildren<Transform>(true)) { int n = 0; for (var p = t; p != k; p = p.parent) n++; if (n > dd) { dd = n; d = t; } } return d; }
            if (ankleL == null) ankleL = Deepest(kL);
            if (ankleR == null) ankleR = Deepest(kR);
            Debug.Log($"NB anim: feet {ankleL?.name} / {ankleR?.name}");
        }

        /// Keeps the lowest foot on the floor: the whole model slides up/down (never more than 25 cm), so no hovering, no sinking.
        void PlantFeet()
        {
            FindAnkles();
            if (ankleL == null || ankleR == null || model == null || curClip == null || clipUpper) { if (modelBaseSet && model != null) { plantOff = Mathf.MoveTowards(plantOff, 0f, Time.deltaTime); model.transform.localPosition = modelBase + Vector3.up * plantOff; } return; }
            if (!modelBaseSet) { modelBase = model.transform.localPosition; modelBaseSet = true; }
            if (ankleRest < 0f) ankleRest = 0.085f;
            float floorY = transform.position.y;
            float low = Mathf.Min(ankleL.position.y, ankleR.position.y) - plantOff;
            float want = Mathf.Clamp(floorY + ankleRest - low, -0.25f, 0.25f);
            plantOff = Mathf.Lerp(plantOff, want, 1f - Mathf.Exp(-Time.deltaTime * 20f));
            model.transform.localPosition = modelBase + Vector3.up * plantOff;
        }

        /// The moments of a loop where the feet are down (one planted, the other close to the floor): freezes land only on those.
        float[] PlantTimes(AnimationClip c)
        {
            if (plantTimes.TryGetValue(c, out var pt)) return pt;
            FindAnkles();
            if (ankleL == null || ankleR == null) return plantTimes[c] = new float[0];
            const int N = 48; var score = new float[N];
            for (int i = 0; i < N; i++)
            {
                SampleClip(c, c.length * i / N);
                float l = ankleL.position.y - transform.position.y, rr = ankleR.position.y - transform.position.y;
                score[i] = Mathf.Max(l, rr) + Mathf.Abs(l - rr) * 0.3f;
            }
            var idx = new List<int>(); for (int i = 0; i < N; i++) idx.Add(i);
            idx.Sort((a, b) => score[a].CompareTo(score[b]));
            var pick = new List<float>();
            foreach (int i in idx) { float t = c.length * i / N; bool far = true; foreach (var p in pick) if (Mathf.Abs(Mathf.DeltaAngle(p / c.length * 360f, t / c.length * 360f)) < 50f) far = false; if (far) pick.Add(t); if (pick.Count >= 4) break; }
            SampleClip(c, clipT);
            Debug.Log($"NB anim: plant times {c.name} = {string.Join(",", pick.ConvertAll(x => x.ToString("0.00")))}");
            return plantTimes[c] = pick.ToArray();
        }

        /// Freeze on the nearest planted frame of the current loop (a real frame of the take, feet down).
        public void FreezePlanted()
        {
            if (curClip == null || !clipLoop) { clipSpeed = 0.0001f; return; }
            // the run take flings an arm straight out: frozen it reads as "flying". Freeze in a stalking stride instead (snap, no blend while watched)
            if (curClip.name.EndsWith("Chase_Run") && HasClip("Walk_Stalk")) { PlayClip("Walk_Stalk", -1f, false, 1f, true, true); xfade = XFade; snap = null; }
            var pt = PlantTimes(curClip);
            float best = clipT, bd = 9f;
            foreach (var t in pt) { float d = Mathf.Abs(Mathf.DeltaAngle(t / clipLen * 360f, clipT / clipLen * 360f)); if (d < bd) { bd = d; best = t; } }
            clipT = best; clipSpeed = 0.0001f;
        }

        public float JawExtra;   // degrees added on top of the take (fast-scare jaw chatter)
        void ApplyFace()
        {
            if (jawBone != null && JawExtra != 0f) jawBone.localRotation *= Quaternion.Euler(JawExtra, 0f, 0f);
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
