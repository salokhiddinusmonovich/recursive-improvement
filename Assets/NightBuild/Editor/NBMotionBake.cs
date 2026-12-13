using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace NightBuild.EditorTools
{
    /// Samples the CC0 Quaternius Universal Animation Library clips and stores them as NBMotion
    /// (segment directions + hips/torso/head orientation in character space) for UNIT-7.
    public static class NBMotionBake
    {
        const string Out = "Assets/NightBuild/Resources/NB_Motion.asset";
        static readonly (string fbx, string clip, string name)[] Wanted =
        {
            ("UAL2", "Zombie_Walk_Fwd_Loop", "stalk"),
            ("UAL1", "Walk_Loop", "walk"),
            ("UAL1", "Jog_Fwd_Loop", "jog"),
            ("UAL1", "Sprint_Loop", "run"),
            ("UAL1", "Crouch_Fwd_Loop", "crawl"),
            ("UAL1", "Idle_Loop", "idle"),
            ("UAL2", "Zombie_Idle_Loop", "idle_zombie"),
            ("UAL2", "Zombie_Scratch", "attack"),
            ("UAL1", "Punch_Cross", "lunge"),
            ("UAL1", "Sitting_Exit", "standup_chair"),
            ("UAL2", "LayToIdle", "standup_floor"),
            ("UAL1", "Hit_Chest", "hit"),
        };

        public static void Bake()
        {
            var set = ScriptableObject.CreateInstance<NBMotion>();
            foreach (var w in Wanted)
            {
                string path = $"Assets/NightBuild/ThirdParty/Quaternius/{w.fbx}/{w.fbx}_Standard.fbx";
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (src == null) { Debug.LogWarning("NBMOTION missing " + path); continue; }
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => (c.name == "Armature|" + w.clip || c.name == w.clip));
                if (clip == null) { Debug.LogWarning("NBMOTION no clip " + w.clip); continue; }
                var go = (GameObject)Object.Instantiate(src);
                var anim = go.GetComponent<Animator>(); if (anim != null) Object.DestroyImmediate(anim);
                var bones = new Dictionary<string, Transform>();
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
                Transform B(string n) => bones.TryGetValue(n, out var t) ? t : null;
                var segA = new[] { "pelvis", "neck_01", "upperarm_l", "lowerarm_l", "upperarm_r", "lowerarm_r", "thigh_l", "calf_l", "thigh_r", "calf_r" };
                var segB = new[] { "neck_01", "Head", "lowerarm_l", "hand_l", "lowerarm_r", "hand_r", "calf_l", "foot_l", "calf_r", "foot_r" };
                if (segA.Concat(segB).Any(n => B(n) == null)) { Debug.LogWarning("NBMOTION bones missing in " + path); Object.DestroyImmediate(go); continue; }

                // the rest pose (frame 0 of A_TPose) gives the standing hips height and the head's rest orientation
                var tpose = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => c.name.EndsWith("A_TPose"));
                if (tpose != null) tpose.SampleAnimation(go, 0f);
                Quaternion charRest = CharFrame(B);
                float standY = (Quaternion.Inverse(charRest) * (B("pelvis").position - go.transform.position)).y;
                Quaternion headRest = Quaternion.Inverse(charRest) * B("Head").rotation;

                float fps = 30f; int frames = Mathf.Max(2, Mathf.RoundToInt(clip.length * fps));
                var c2 = new NBMotion.Clip { name = w.name, fps = fps, frames = frames, dirs = new Vector3[frames * NBMotion.Segs], rots = new Quaternion[frames * NBMotion.Rots], hipY = new float[frames] };
                for (int f = 0; f < frames; f++)
                {
                    clip.SampleAnimation(go, f / fps);
                    // character space from the first frame's facing, so the motion keeps its own turns/leans
                    var inv = Quaternion.Inverse(charRest);
                    for (int s = 0; s < NBMotion.Segs; s++)
                        c2.dirs[f * NBMotion.Segs + s] = (inv * (B(segB[s]).position - B(segA[s]).position)).normalized;
                    // hips: up = pelvis->spine_03, right = thigh_l->thigh_r ; torso: up = spine_01->neck, right = upperarm_l->upperarm_r
                    c2.rots[f * NBMotion.Rots + 0] = Basis(inv * (B("spine_03").position - B("pelvis").position), inv * (B("thigh_r").position - B("thigh_l").position));
                    c2.rots[f * NBMotion.Rots + 1] = Basis(inv * (B("neck_01").position - B("spine_01").position), inv * (B("upperarm_r").position - B("upperarm_l").position));
                    c2.rots[f * NBMotion.Rots + 2] = (inv * B("Head").rotation) * Quaternion.Inverse(headRest);
                    c2.hipY[f] = standY > 0.01f ? (inv * (B("pelvis").position - go.transform.position)).y / standY : 1f;
                }
                set.clips.Add(c2);
                Debug.Log($"NBMOTION baked {w.name} <- {w.fbx}/{clip.name} frames={frames}");
                Object.DestroyImmediate(go);
            }
            System.IO.Directory.CreateDirectory("Assets/NightBuild/Resources");
            AssetDatabase.DeleteAsset(Out);
            AssetDatabase.CreateAsset(set, Out);
            AssetDatabase.SaveAssets();
            Debug.Log($"NBMOTION saved {set.clips.Count} clips");
        }

        // facing from the hips: right = thigh_l -> thigh_r, up = world up
        static Quaternion CharFrame(System.Func<string, Transform> B)
        {
            Vector3 right = B("thigh_r").position - B("thigh_l").position; right.y = 0; right.Normalize();
            Vector3 fwd = Vector3.Cross(right, Vector3.up);
            return Quaternion.LookRotation(fwd, Vector3.up);
        }

        // rotation taking (up=+y, right=+x) to the given up/right
        static Quaternion Basis(Vector3 up, Vector3 right)
        {
            up.Normalize();
            Vector3 fwd = Vector3.Cross(right.normalized, up).normalized;
            return Quaternion.LookRotation(fwd, up);
        }
    }
}
