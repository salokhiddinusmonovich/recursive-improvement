using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Builds the robot out of primitive parts with real joints, and poses / animates those joints.
    /// Our own design: a wiry metal frame with coloured cables, circuit boards on the chest,
    /// and a pale round head with big staring eyes and a row of teeth.
    public class NBRobotBody : MonoBehaviour
    {
        [Header("Joints (filled in by Build)")]
        public Transform hips;       // moves down when sitting
        public Transform torso;      // bends forward
        public Transform neck;       // turns toward the player
        public Transform head;
        public Transform shoulderL, shoulderR, elbowL, elbowR;
        public Transform hipL, hipR, kneeL, kneeR;
        public List<Transform> fingers = new List<Transform>();
        public Transform pupilL, pupilR;
        public Transform eyeL, eyeR;

        [Header("Look")]
        public Color metal = new Color(0.16f, 0.16f, 0.17f);
        public Color skin = new Color(0.86f, 0.84f, 0.79f);
        public Color[] wireColors =
        {
            new Color(0.95f, 0.45f, 0.05f), new Color(0.55f, 0.2f, 0.8f), new Color(0.1f, 0.7f, 0.3f),
            new Color(0.9f, 0.8f, 0.1f), new Color(0.8f, 0.1f, 0.1f), new Color(0.1f, 0.4f, 0.9f)
        };

        public bool IsBuilt => head != null;

        Material mMetal, mDark, mSkin, mEyeWhite, mPupil, mTeeth, mBoard, mGum;
        const float StandHipHeight = 0.95f;

        void Awake()
        {
            if (!IsBuilt) Build();
        }

        // ---------- building ----------

        Transform Joint(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        Transform Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            g.layer = 2; // Ignore Raycast, so the robot never blocks its own sight checks
            var t = g.transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.localEulerAngles = euler;
            t.localScale = scale;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            return t;
        }

        /// A cylinder between two local points (radius in metres).
        Transform Rod(string name, Transform parent, Vector3 a, Vector3 b, float radius, Material mat)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            var col = g.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            g.layer = 2;
            var t = g.transform;
            t.SetParent(parent, false);
            Vector3 d = b - a;
            t.localPosition = (a + b) * 0.5f;
            t.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            t.localScale = new Vector3(radius * 2f, d.magnitude * 0.5f, radius * 2f);
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return t;
        }

        [ContextMenu("Rebuild Robot")]
        public void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            fingers.Clear();

            mMetal = NBMat.Lit(metal, 0.85f, 0.55f);
            mDark = NBMat.Lit(new Color(0.05f, 0.05f, 0.05f), 0.6f, 0.4f);
            mSkin = NBMat.Lit(skin, 0f, 0.62f);
            mEyeWhite = NBMat.Lit(new Color(0.93f, 0.92f, 0.88f), 0f, 0.9f);
            mPupil = NBMat.Lit(new Color(0.01f, 0.01f, 0.01f), 0f, 0.95f);
            mTeeth = NBMat.Lit(new Color(0.92f, 0.9f, 0.82f), 0f, 0.7f);
            mGum = NBMat.Lit(new Color(0.25f, 0.06f, 0.06f), 0f, 0.6f);
            mBoard = NBMat.Lit(new Color(0.05f, 0.3f, 0.12f), 0.2f, 0.5f);

            // --- hips / pelvis ---
            hips = Joint("Hips", transform, new Vector3(0, StandHipHeight, 0));
            Part(PrimitiveType.Cube, "Pelvis", hips, Vector3.zero, new Vector3(0.3f, 0.1f, 0.16f), mMetal);
            Part(PrimitiveType.Cube, "PelvisBoard", hips, new Vector3(0, 0, 0.085f), new Vector3(0.16f, 0.07f, 0.01f), mBoard);

            // --- torso (spine, ribs, cables, boards) ---
            torso = Joint("Torso", hips, new Vector3(0, 0.05f, 0));
            Rod("Spine", torso, Vector3.zero, new Vector3(0, 0.52f, -0.02f), 0.022f, mMetal);
            for (int i = 0; i < 6; i++)
            {
                float y = 0.06f + i * 0.08f;
                Part(PrimitiveType.Cylinder, "Vertebra" + i, torso, new Vector3(0, y, -0.02f), new Vector3(0.06f, 0.015f, 0.06f), mDark);
                if (i >= 2)
                {
                    float w = 0.13f + (i - 2) * 0.025f;
                    Rod("RibL" + i, torso, new Vector3(0, y, -0.02f), new Vector3(-w, y - 0.02f, 0.05f), 0.007f, mMetal);
                    Rod("RibR" + i, torso, new Vector3(0, y, -0.02f), new Vector3(w, y - 0.02f, 0.05f), 0.007f, mMetal);
                }
            }
            Part(PrimitiveType.Cube, "ChestBoardA", torso, new Vector3(-0.05f, 0.36f, 0.07f), new Vector3(0.11f, 0.08f, 0.008f), mBoard, new Vector3(0, 0, 8));
            Part(PrimitiveType.Cube, "ChestBoardB", torso, new Vector3(0.06f, 0.27f, 0.065f), new Vector3(0.08f, 0.06f, 0.008f), mBoard, new Vector3(0, 0, -5));
            Part(PrimitiveType.Cube, "Battery", torso, new Vector3(0, 0.18f, -0.08f), new Vector3(0.12f, 0.16f, 0.06f), mDark);
            // tangled cables
            var rnd = new System.Random(31);
            for (int i = 0; i < 9; i++)
            {
                var mat = NBMat.Lit(wireColors[i % wireColors.Length], 0f, 0.5f);
                float x0 = (float)(rnd.NextDouble() - 0.5) * 0.14f;
                float x1 = (float)(rnd.NextDouble() - 0.5) * 0.2f;
                float z0 = 0.02f + (float)rnd.NextDouble() * 0.06f;
                Vector3 a = new Vector3(x0, -0.02f, z0);
                Vector3 m = new Vector3((x0 + x1) * 0.5f + (float)(rnd.NextDouble() - 0.5) * 0.08f, 0.25f, z0 + 0.03f);
                Vector3 b = new Vector3(x1, 0.5f, z0 - 0.02f);
                Rod("Cable" + i + "a", torso, a, m, 0.0045f, mat);
                Rod("Cable" + i + "b", torso, m, b, 0.0045f, mat);
            }
            // a few loose cables hanging from the hips
            for (int i = 0; i < 3; i++)
            {
                var mat = NBMat.Lit(wireColors[(i + 2) % wireColors.Length], 0f, 0.5f);
                Rod("LooseCable" + i, hips, new Vector3(-0.08f + i * 0.08f, -0.03f, 0.06f), new Vector3(-0.1f + i * 0.1f, -0.45f, 0.12f), 0.004f, mat);
            }

            // shoulders bar
            Rod("ShoulderBar", torso, new Vector3(-0.21f, 0.5f, -0.01f), new Vector3(0.21f, 0.5f, -0.01f), 0.018f, mMetal);

            // --- arms ---
            shoulderL = Joint("ShoulderL", torso, new Vector3(-0.22f, 0.5f, -0.01f));
            shoulderR = Joint("ShoulderR", torso, new Vector3(0.22f, 0.5f, -0.01f));
            BuildArm(shoulderL, -1, out elbowL);
            BuildArm(shoulderR, 1, out elbowR);

            // --- neck + head ---
            neck = Joint("Neck", torso, new Vector3(0, 0.54f, -0.01f));
            Rod("NeckRod", neck, Vector3.zero, new Vector3(0, 0.11f, 0), 0.015f, mMetal);
            Rod("NeckCableA", neck, new Vector3(0.02f, 0, 0.01f), new Vector3(0.03f, 0.11f, 0.02f), 0.004f, NBMat.Lit(wireColors[0], 0, 0.5f));
            Rod("NeckCableB", neck, new Vector3(-0.02f, 0, 0.01f), new Vector3(-0.025f, 0.11f, 0.03f), 0.004f, NBMat.Lit(wireColors[1], 0, 0.5f));
            head = Joint("Head", neck, new Vector3(0, 0.12f, 0));
            Part(PrimitiveType.Sphere, "Skull", head, new Vector3(0, 0.13f, 0), new Vector3(0.23f, 0.27f, 0.23f), mSkin);
            Part(PrimitiveType.Sphere, "Jaw", head, new Vector3(0, 0.05f, 0.02f), new Vector3(0.17f, 0.1f, 0.17f), mSkin);
            // eyes: big pale eyeballs with large black pupils
            eyeL = Joint("EyeL", head, new Vector3(-0.052f, 0.16f, 0.085f));
            eyeR = Joint("EyeR", head, new Vector3(0.052f, 0.16f, 0.085f));
            foreach (var e in new[] { eyeL, eyeR })
            {
                Part(PrimitiveType.Sphere, "Socket", e, new Vector3(0, 0, -0.006f), Vector3.one * 0.088f, mDark);
                Part(PrimitiveType.Sphere, "Eyeball", e, Vector3.zero, Vector3.one * 0.08f, mEyeWhite);
            }
            pupilL = Part(PrimitiveType.Sphere, "Pupil", eyeL, new Vector3(0, 0, 0.034f), new Vector3(0.036f, 0.036f, 0.016f), mPupil);
            pupilR = Part(PrimitiveType.Sphere, "Pupil", eyeR, new Vector3(0, 0, 0.034f), new Vector3(0.036f, 0.036f, 0.016f), mPupil);
            // mouth: dark gum strip and a row of teeth (grin)
            Part(PrimitiveType.Cube, "Gum", head, new Vector3(0, 0.055f, 0.1f), new Vector3(0.13f, 0.035f, 0.012f), mGum);
            for (int i = 0; i < 10; i++)
            {
                float x = -0.058f + i * 0.0129f;
                float z = 0.111f - Mathf.Abs(x) * 0.3f;
                Part(PrimitiveType.Cube, "ToothTop" + i, head, new Vector3(x, 0.064f, z), new Vector3(0.011f, 0.017f, 0.01f), mTeeth);
                Part(PrimitiveType.Cube, "ToothBot" + i, head, new Vector3(x, 0.045f, z - 0.002f), new Vector3(0.011f, 0.015f, 0.01f), mTeeth);
            }
            // ear bolts
            Part(PrimitiveType.Cylinder, "BoltL", head, new Vector3(-0.115f, 0.12f, 0), new Vector3(0.03f, 0.01f, 0.03f), mMetal, new Vector3(0, 0, 90));
            Part(PrimitiveType.Cylinder, "BoltR", head, new Vector3(0.115f, 0.12f, 0), new Vector3(0.03f, 0.01f, 0.03f), mMetal, new Vector3(0, 0, 90));

            // --- legs ---
            hipL = Joint("HipL", hips, new Vector3(-0.1f, -0.03f, 0));
            hipR = Joint("HipR", hips, new Vector3(0.1f, -0.03f, 0));
            BuildLeg(hipL, out kneeL);
            BuildLeg(hipR, out kneeR);

            ApplyPose(NBPose.Stand, 1f);
        }

        void BuildArm(Transform shoulder, int side, out Transform elbow)
        {
            Part(PrimitiveType.Sphere, "ShoulderBall", shoulder, Vector3.zero, Vector3.one * 0.05f, mDark);
            Rod("UpperArm", shoulder, Vector3.zero, new Vector3(0, -0.3f, 0), 0.016f, mMetal);
            Rod("UpperArmCable", shoulder, new Vector3(0.012f * side, -0.02f, 0.015f), new Vector3(0.01f * side, -0.29f, 0.02f), 0.004f, NBMat.Lit(wireColors[side > 0 ? 3 : 2], 0, 0.5f));
            elbow = Joint("Elbow", shoulder, new Vector3(0, -0.3f, 0));
            Part(PrimitiveType.Sphere, "ElbowBall", elbow, Vector3.zero, Vector3.one * 0.04f, mDark);
            Rod("ForearmA", elbow, Vector3.zero, new Vector3(0, -0.27f, 0), 0.012f, mMetal);
            Rod("ForearmB", elbow, new Vector3(0.015f, 0, 0), new Vector3(0.012f, -0.27f, 0), 0.008f, mMetal);
            var wrist = Joint("Wrist", elbow, new Vector3(0, -0.28f, 0));
            Part(PrimitiveType.Cube, "Palm", wrist, new Vector3(0, -0.03f, 0), new Vector3(0.05f, 0.06f, 0.02f), mDark);
            for (int f = 0; f < 4; f++)
            {
                var fj = Joint("Finger" + f, wrist, new Vector3(-0.018f + f * 0.012f, -0.06f, 0));
                Rod("Seg1", fj, Vector3.zero, new Vector3(0, -0.04f, 0), 0.004f, mMetal);
                var f2 = Joint("Knuckle", fj, new Vector3(0, -0.04f, 0));
                Rod("Seg2", f2, Vector3.zero, new Vector3(0, -0.035f, 0), 0.0035f, mMetal);
                fingers.Add(fj);
                fingers.Add(f2);
            }
        }

        void BuildLeg(Transform hip, out Transform knee)
        {
            Part(PrimitiveType.Sphere, "HipBall", hip, Vector3.zero, Vector3.one * 0.06f, mDark);
            Rod("Thigh", hip, Vector3.zero, new Vector3(0, -0.43f, 0), 0.02f, mMetal);
            Rod("ThighStrut", hip, new Vector3(0, -0.04f, 0.02f), new Vector3(0, -0.4f, 0.025f), 0.008f, mMetal);
            knee = Joint("Knee", hip, new Vector3(0, -0.44f, 0));
            Part(PrimitiveType.Sphere, "KneeBall", knee, Vector3.zero, Vector3.one * 0.05f, mDark);
            Rod("Shin", knee, Vector3.zero, new Vector3(0, -0.44f, 0), 0.017f, mMetal);
            Part(PrimitiveType.Cube, "Foot", knee, new Vector3(0, -0.46f, 0.04f), new Vector3(0.07f, 0.03f, 0.17f), mDark);
        }

        // ---------- posing ----------

        struct PoseData
        {
            public float hipDrop, torsoPitch, headTilt, headPitch;
            public Vector3 shoulderL, shoulderR, elbowL, elbowR, hipL, hipR, kneeL, kneeR;
            public float fingerCurl;
        }

        static PoseData Get(NBPose p)
        {
            var d = new PoseData();
            switch (p)
            {
                case NBPose.Sit:
                    d.hipDrop = 0.47f; d.torsoPitch = -4f; d.headTilt = 12f; d.headPitch = 10f;
                    // hands resting on the thighs (the v3 shoulder bar is wide, so the arms swing in)
                    d.shoulderL = new Vector3(-30, 0, 12); d.shoulderR = new Vector3(-30, 0, -12);
                    d.elbowL = new Vector3(-58, 0, 0); d.elbowR = new Vector3(-58, 0, 0);
                    d.hipL = new Vector3(-90, 0, -4); d.hipR = new Vector3(-90, 0, 4);
                    d.kneeL = new Vector3(90, 0, 0); d.kneeR = new Vector3(90, 0, 0);
                    d.fingerCurl = 35f; break;
                case NBPose.Stand:
                    d.headTilt = -6f; d.headPitch = 6f;
                    d.shoulderL = new Vector3(4, 0, -6); d.shoulderR = new Vector3(-2, 0, 6);
                    d.elbowL = new Vector3(-12, 0, 0); d.elbowR = new Vector3(-8, 0, 0);
                    d.fingerCurl = 15f; break;
                case NBPose.Lean:
                    d.torsoPitch = 28f; d.headTilt = 38f; d.headPitch = -25f;
                    d.shoulderL = new Vector3(-20, 0, -8); d.shoulderR = new Vector3(-35, 0, 10);
                    d.elbowL = new Vector3(-10, 0, 0); d.elbowR = new Vector3(-30, 0, 0);
                    d.hipL = new Vector3(-10, 0, -3); d.hipR = new Vector3(-6, 0, 3);
                    d.kneeL = new Vector3(14, 0, 0); d.kneeR = new Vector3(8, 0, 0);
                    d.hipDrop = 0.03f; d.fingerCurl = 5f; break;
                case NBPose.Crouch:
                    d.hipDrop = 0.5f; d.torsoPitch = 45f; d.headTilt = -20f; d.headPitch = -50f;
                    d.shoulderL = new Vector3(-60, 0, -10); d.shoulderR = new Vector3(-60, 0, 10);
                    d.elbowL = new Vector3(-5, 0, 0); d.elbowR = new Vector3(-5, 0, 0);
                    d.hipL = new Vector3(-115, 0, -14); d.hipR = new Vector3(-115, 0, 14);
                    d.kneeL = new Vector3(140, 0, 0); d.kneeR = new Vector3(140, 0, 0);
                    d.fingerCurl = 0f; break;
                case NBPose.Reach:
                    d.torsoPitch = 12f; d.headTilt = -22f; d.headPitch = -8f;
                    d.shoulderL = new Vector3(-80, 0, 6); d.shoulderR = new Vector3(-95, 0, -6);
                    d.elbowL = new Vector3(-12, 0, 0); d.elbowR = new Vector3(-5, 0, 0);
                    d.hipL = new Vector3(-8, 0, 0); d.hipR = new Vector3(4, 0, 0);
                    d.kneeL = new Vector3(10, 0, 0); d.kneeR = new Vector3(0, 0, 0);
                    d.fingerCurl = -10f; break;
            }
            return d;
        }

        public NBPose CurrentPose { get; private set; } = NBPose.Stand;
        public float HeadPitchBase { get; private set; }
        public float HeadTiltBase { get; private set; }
        public float FingerCurl { get; private set; }

        static Quaternion Q(Vector3 e) { return Quaternion.Euler(e); }

        /// Snaps (t = 1) or blends (t &lt; 1) the joints into a pose.
        public void ApplyPose(NBPose p, float t)
        {
            if (!IsBuilt) return;
            CurrentPose = p;
            var d = Get(p);
            hips.localPosition = Vector3.Lerp(hips.localPosition, new Vector3(0, StandHipHeight - d.hipDrop, 0), t);
            torso.localRotation = Quaternion.Slerp(torso.localRotation, Q(new Vector3(d.torsoPitch, 0, 0)), t);
            shoulderL.localRotation = Quaternion.Slerp(shoulderL.localRotation, Q(d.shoulderL), t);
            shoulderR.localRotation = Quaternion.Slerp(shoulderR.localRotation, Q(d.shoulderR), t);
            elbowL.localRotation = Quaternion.Slerp(elbowL.localRotation, Q(d.elbowL), t);
            elbowR.localRotation = Quaternion.Slerp(elbowR.localRotation, Q(d.elbowR), t);
            hipL.localRotation = Quaternion.Slerp(hipL.localRotation, Q(d.hipL), t);
            hipR.localRotation = Quaternion.Slerp(hipR.localRotation, Q(d.hipR), t);
            kneeL.localRotation = Quaternion.Slerp(kneeL.localRotation, Q(d.kneeL), t);
            kneeR.localRotation = Quaternion.Slerp(kneeR.localRotation, Q(d.kneeR), t);
            foreach (var f in fingers) f.localRotation = Quaternion.Slerp(f.localRotation, Q(new Vector3(-d.fingerCurl, 0, 0)), t);
            FingerCurl = d.fingerCurl;
            HeadPitchBase = d.headPitch;
            HeadTiltBase = d.headTilt;
            head.localRotation = Quaternion.Slerp(head.localRotation, Q(new Vector3(d.headPitch, 0, d.headTilt)), t);
        }
    }
}
