using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// The engineer you play (MakeHuman model, procedural animation, no clips).
    /// First person: the body follows the player, arms reach by two-bone IK for the flashlight, the laptop
    /// keyboard and a flinch guard on scares; you see your hands and, looking down, your overalls and boots.
    /// Cutscenes: Cinematic = true, then PlaceAt / LookAt / Arms drive him while the camera films him.
    public class NBEngineer : MonoBehaviour
    {
        public static NBEngineer Instance { get; private set; }
        public Transform model;
        /// Optional separate first-person arms (any rigged model). When set, its bones replace the MakeHuman arms.
        public Transform armsModel;
        public float scale = 0.965f;
        public float backOffset = 0.06f;  // first person: the (hidden) head sits just behind the camera

        public enum ArmPose { Auto, Rest, Flashlight, Type, Guard, Reach, Shield, Inspect, Desk, Tablet, Carry }
        public bool Cinematic { get; set; }
        /// Force the head visible (seen from another camera, e.g. the robot's eye feed).
        public bool ShowHead { get; set; }
        public ArmPose Arms { get; set; } = ArmPose.Auto;
        public Vector3? LookTarget { get; set; }
        public Vector3 ReachTarget { get; set; }
        public float WalkSpeed { get; set; }   // cinematic leg swing (m/s, negative = backwards)
        public float Tremble { get; set; }     // extra hand shake (scripted fear)
        public bool Tapping { get; set; }
        /// The diagnostic tablet: held in both hands in ArmPose.Tablet, otherwise lying on the desk once it has been used.
        public bool TabletOnDesk { get; set; }
        /// The simple story keeps the hands out of view (only the flashlight hand shows); the IK code stays for later.
        public bool HideHands { get; set; }
        Transform tablet; Vector3 tabletC;
        /// ArmPose.Carry: world-space hand targets set by a cutscene each frame (holding the robot's arm, turning a hex key...).
        public Vector3 CarryL, CarryR;
        /// Grip strength of the fingers in ArmPose.Carry, 0..1.
        public float CarryGrip = 1f;      // Inspect: the left hand smacks the flashlight
        public float Sit { get; set; }         // 0 standing .. 1 sitting on the stool (first person: the camera drops too)
        public float Grab { get; set; } = -1f; // >=0 overrides the right hand's curl (holding the laptop lid)

        Transform head, neck, spine3, pelvis, clavL, clavR, uaL, laL, hL, uaR, laR, hR, thL, cfL, thR, cfR;
        readonly Dictionary<Transform, Quaternion> bind = new Dictionary<Transform, Quaternion>();
        readonly List<Transform> all = new List<Transform>();
        Transform[] fingL, fingR;
        Transform[][] chainL, chainR;           // index, middle, ring, pinky, thumb; 3 bones each
        readonly float[] fcL = new float[5], fcR = new float[5], spL = new float[1], spR = new float[1];
        Vector3 pelvisBindPos, clavLBind, clavRBind;
        float l1L, l2L, l1R, l2R;
        float palmSignL = 1f, palmSignR = 1f;
        Quaternion fix = Quaternion.identity;
        Vector3 tgtL, tgtR; bool haveTgt;
        float guard, lastFear, legPhase, typeT, reachT;
        Vector3 reachPt;
        Transform torch; Light fill;
        SkinnedMeshRenderer armsSmr;
        float torchRaise, smackT, nextSmack, eyeDrop; Vector3 torchMean; bool torchMeanOk;
        NBNightManager night; NBPlayer player;
        float cineYaw; Vector3 cineFeet;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance; player = NBPlayer.Instance;
            if (model == null) { enabled = false; return; }
            model.localScale = Vector3.one * scale;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) { all.Add(t); bind[t] = t.localRotation; }
            if (armsModel != null && !SetupArms()) { armsModel.gameObject.SetActive(false); armsModel = null; }
            if (armsModel != null)
            {
                armsSmr = armsModel.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (armsSmr != null) { armsSmr.updateWhenOffscreen = false; armsSmr.allowOcclusionWhenDynamic = false; }
            }
            head = F("head"); neck = F("neck_01"); spine3 = F("spine_03"); pelvis = F("pelvis");
            clavL = F("clavicle_l"); clavR = F("clavicle_r");
            uaL = F("upperarm_l"); laL = F("lowerarm_l"); hL = F("hand_l");
            uaR = F("upperarm_r"); laR = F("lowerarm_r"); hR = F("hand_r");
            thL = F("thigh_l"); cfL = F("calf_l"); thR = F("thigh_r"); cfR = F("calf_r");
            if (head == null || uaL == null || uaR == null) { Debug.LogWarning("NB: engineer bones missing"); enabled = false; return; }
            l1L = Vector3.Distance(uaL.position, laL.position); l2L = Vector3.Distance(laL.position, hL.position);
            l1R = Vector3.Distance(uaR.position, laR.position); l2R = Vector3.Distance(laR.position, hR.position);
            fingL = Fingers("_l"); fingR = Fingers("_r");
            chainL = Chains("_l"); chainR = Chains("_r");
            if (pelvis != null) pelvisBindPos = pelvis.localPosition;
            clavLBind = clavL != null ? clavL.localPosition : Vector3.zero; clavRBind = clavR != null ? clavR.localPosition : Vector3.zero;
            // A-pose: palms face down; remember which cross-product sign that is
            palmSignL = Vector3.Dot(RawPalm(hL, fingL), Vector3.down) >= 0f ? 1f : -1f;
            palmSignR = Vector3.Dot(RawPalm(hR, fingR), Vector3.down) >= 0f ? 1f : -1f;
            // fp3: the Sketchfab arms bind with the palms facing inward, so "palm faces down" picked the wrong side and every
            // curl bent the fingers back over the knuckles. Rotation-free test: in the bind the finger tips hang toward the palm.
            if (armsModel != null) { palmSignL = TipSign(hL, chainL, palmSignL); palmSignR = TipSign(hR, chainR, palmSignR); }
            // which way does the model face? toes point forward
            var foot = F("foot_l"); var ball = F("ball_l");
            Vector3 fwd = ball != null && foot != null ? ball.position - foot.position : model.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 1e-4f) fix = Quaternion.Inverse(Quaternion.LookRotation(fwd.normalized, Vector3.up)) * model.rotation;
            fix = Quaternion.Euler(0, fix.eulerAngles.y, 0);
            MakeTorch();
            // soft fill so your own hands never go black in the dark corners
            var fillGo = new GameObject("HandFill"); fillGo.transform.SetParent(transform, false);
            fill = fillGo.AddComponent<Light>(); fill.type = LightType.Point; fill.range = 0.9f; fill.intensity = 0.22f;
            fill.color = new Color(1f, 0.85f, 0.7f); fill.shadows = LightShadows.None;
            // first person: the head's own parts would fill the view when looking down; keep only their shadows
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("eye") || n.Contains("lash") || n.Contains("brow") || n.Contains("short0") || n.Contains("hair") || n.Contains("high-poly"))
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            Debug.Log("NB: engineer ready, arm " + (l1R + l2R).ToString("0.00") + " m");
        }

        Transform F(string n) { foreach (var t in all) if (t.name == n) return t; return null; }

        // ---------- separate first-person arms ----------
        Transform mhUaL, mhUaR;

        static int Side(string n)
        {
            string l = n.ToLowerInvariant().Replace(" ", "_");
            if (System.Text.RegularExpressions.Regex.IsMatch(l, @"(^|[^a-z])(l|left)([^a-z]|$)") || l.EndsWith("left") || l.StartsWith("left")) return 0;
            if (System.Text.RegularExpressions.Regex.IsMatch(l, @"(^|[^a-z])(r|right)([^a-z]|$)") || l.EndsWith("right") || l.StartsWith("right")) return 1;
            return -1;
        }

        static int FingerOf(string n)
        {
            string l = n.ToLowerInvariant();
            if (l.Contains("thumb")) return 4;
            if (l.Contains("index") || l.Contains("point")) return 0;   // "L_point1" (Sketchfab FP arms)
            if (l.Contains("middle")) return 1;
            if (l.Contains("ring")) return 2;
            if (l.Contains("pink") || l.Contains("little") || l.Contains("small")) return 3;
            var m = System.Text.RegularExpressions.Regex.Match(l, @"finger_?([0-4])");   // 3ds Max biped: Finger0 = thumb
            if (m.Success) { int k = m.Groups[1].Value[0] - '0'; return k == 0 ? 4 : k - 1; }
            return -1;
        }

        static int Depth(Transform t) { int d = 0; while (t.parent != null) { d++; t = t.parent; } return d; }

        bool SetupArms()
        {
            string[] fn = { "index", "middle", "ring", "pinky", "thumb" };
            // 1) MakeHuman arm bones step aside (renamed) and collapse later
            mhUaL = F("upperarm_l"); mhUaR = F("upperarm_r");
            var mhLaL = F("lowerarm_l"); var mhHL = F("hand_l");
            if (mhUaL == null || mhUaR == null || mhLaL == null || mhHL == null) return false;
            float mhLen = Vector3.Distance(mhUaL.position, mhLaL.position) + Vector3.Distance(mhLaL.position, mhHL.position);
            foreach (var t in all)
            {
                string n = t.name;
                bool armBone = n.StartsWith("upperarm_") || n.StartsWith("lowerarm_") || n.StartsWith("hand_");
                foreach (var f in fn) if (n.StartsWith(f + "_0")) armBone = true;
                if (armBone) t.name = "mh_" + n;
            }
            // 2) find the finger chains in the new arms
            var bones = armsModel.GetComponentsInChildren<Transform>(true);
            var chains = new List<Transform>[2, 5];
            for (int sd = 0; sd < 2; sd++) for (int k = 0; k < 5; k++) chains[sd, k] = new List<Transform>();
            Vector3 c = armsModel.position;
            foreach (var t in bones)
            {
                int k = FingerOf(t.name); if (k < 0) continue;
                if (t.GetComponent<Renderer>() != null) continue;
                int sd = Side(t.name);
                if (sd < 0) sd = Vector3.Dot(t.position - c, armsModel.right) < 0 ? 0 : 1;
                chains[sd, k].Add(t);
            }
            var sides = new[] { "_l", "_r" };
            var handOf = new Transform[2];
            for (int sd = 0; sd < 2; sd++)
            {
                for (int k = 0; k < 5; k++)
                {
                    var l = chains[sd, k];
                    l.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
                    // keep only a parent->child chain of 3 (drop tip end bones first, then metacarpals)
                    while (l.Count > 3 && l[l.Count - 1].childCount == 0) l.RemoveAt(l.Count - 1);
                    while (l.Count > 3 && k != 4 && l[0].childCount > 0 && FingerOf(l[0].parent.name) == k) l.RemoveAt(0);
                    if (l.Count > 3) l.RemoveRange(0, l.Count - 3);
                    for (int i = 0; i < l.Count; i++) l[i].name = $"{fn[k]}_0{i + 1}{sides[sd]}";
                }
                var i1 = chains[sd, 0].Count > 0 ? chains[sd, 0][0] : null;
                var m1 = chains[sd, 1].Count > 0 ? chains[sd, 1][0] : null;
                if (i1 == null || m1 == null) { Debug.LogWarning("NB: arms model: fingers not found"); return false; }
                // the hand is the first common ancestor of the index and middle roots
                Transform h = i1.parent;
                while (h != null && !m1.IsChildOf(h)) h = h.parent;
                if (h == null || h.parent == null || h.parent.parent == null) return false;
                handOf[sd] = h;
                h.name = "hand" + sides[sd]; h.parent.name = "lowerarm" + sides[sd]; h.parent.parent.name = "upperarm" + sides[sd];
            }
            // 3) the arms join the bone list, sized to the engineer
            foreach (var t in bones) { all.Add(t); bind[t] = t.localRotation; }
            var hl = handOf[0];
            float len = Vector3.Distance(hl.parent.parent.position, hl.parent.position) + Vector3.Distance(hl.parent.position, hl.position);
            if (len > 1e-4f) armsModel.localScale *= mhLen / len;
            mhUaL.localScale = Vector3.one * 0.001f; mhUaR.localScale = Vector3.one * 0.001f;
            Debug.Log("NB: first-person arms in use, scale " + armsModel.localScale.x.ToString("0.000"));
            return true;
        }

        Transform[][] Chains(string side)
        {
            var names = new[] { "index", "middle", "ring", "pinky", "thumb" };
            var c = new Transform[5][];
            for (int k = 0; k < 5; k++) { c[k] = new Transform[3]; for (int i = 0; i < 3; i++) c[k][i] = F($"{names[k]}_0{i + 1}{side}"); }
            return c;
        }

        Transform[] Fingers(string side)
        {
            var l = new List<Transform>();
            foreach (var f in new[] { "index", "middle", "ring", "pinky" })
                for (int i = 1; i <= 3; i++) { var t = F($"{f}_0{i}{side}"); if (t != null) l.Add(t); }
            return l.ToArray();
        }

        void MakeTorch()
        {
            // a ~20 cm matte black aluminium torch: knurled grip, wider head, recessed lens (no glare toward the camera)
            torch = new GameObject("HeldFlashlight").transform;
            torch.SetParent(hR, false);
            var alu = new Material(Shader.Find("Universal Render Pipeline/Lit")); alu.SetColor("_BaseColor", new Color(0.2f, 0.2f, 0.21f)); alu.SetFloat("_Smoothness", 0.42f); alu.SetFloat("_Metallic", 0.6f);   // dark anodised grey: reads against the dark, still matte
            var knurl = new Material(Shader.Find("Universal Render Pipeline/Lit")); knurl.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.095f)); knurl.SetFloat("_Smoothness", 0.12f); knurl.SetFloat("_Metallic", 0.3f);
            void Part(string n, float dia, float len, float z, Material m)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.name = n;
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(torch, false);
                g.transform.localScale = new Vector3(dia, len * 0.5f, dia) / scale;
                g.transform.localPosition = new Vector3(0, 0, z) / scale;
                g.transform.localRotation = Quaternion.Euler(90, 0, 0);
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
                g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Part("Tail", 0.03f, 0.05f, -0.07f, alu);
            Part("Grip", 0.031f, 0.09f, -0.005f, knurl);
            for (int i = 0; i < 6; i++) Part("Ring" + i, 0.0325f, 0.004f, -0.045f + i * 0.016f, alu);
            Part("Neck", 0.034f, 0.025f, 0.05f, alu);
            Part("Head", 0.044f, 0.04f, 0.08f, alu);
            Part("Bezel", 0.047f, 0.008f, 0.1f, knurl);
            var lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(lens.GetComponent<Collider>());
            lens.transform.SetParent(torch, false);
            lens.transform.localScale = new Vector3(0.038f, 0.002f, 0.038f) / scale;
            lens.transform.localPosition = new Vector3(0, 0, 0.101f) / scale;
            lens.transform.localRotation = Quaternion.Euler(90, 0, 0);
            var lm = new Material(Shader.Find("Universal Render Pipeline/Lit")); lm.SetColor("_BaseColor", new Color(0.6f, 0.6f, 0.55f)); lm.SetFloat("_Smoothness", 0.5f); lm.EnableKeyword("_EMISSION"); lm.SetColor("_EmissionColor", new Color(1f, 0.95f, 0.8f) * 0.6f);
            lens.GetComponent<MeshRenderer>().sharedMaterial = lm;
            torch.gameObject.SetActive(false);
        }

        /// Called by the camera punch: hands come up.
        float bodyBack;
        NBSpring3 springL, springR; Quaternion prevHL, prevHR; bool haveWrist;
        public void Flinch(float k) { guard = Mathf.Max(guard, Mathf.Lerp(0.5f, 1.1f, k)); }

        public void Reach(Vector3 point) { reachT = 0.55f; reachPt = point; }

        public void PlaceAt(Vector3 feet, float yaw) { cineFeet = feet; cineYaw = yaw; }

        /// The hand's grip frame right now (palm centre, finger direction, palm normal), for NBFPHands to start from.
        public bool GripFrame(int side, out Vector3 grip, out Vector3 along, out Vector3 palm)
        {
            var h = side == 0 ? hL : hR;
            if (h == null) { grip = along = palm = Vector3.zero; return false; }
            along = Along(h); palm = Palm(h);
            grip = h.position + along * NBFPHands.PalmLen + palm * NBFPHands.PalmDepth;
            return true;
        }
        public float FingerCurl(int side, int finger) => (side == 0 ? fcL : fcR)[Mathf.Clamp(finger, 0, 4)];

        void LateUpdate()
        {
            if (player == null) player = NBPlayer.Instance;
            if (night == null) night = NBNightManager.Instance;
            if (player == null) return;
            float dt = Time.deltaTime;
            var cam = player.cam != null ? player.cam.transform : null;

            // reset to bind pose
            foreach (var kv in bind) kv.Key.localRotation = kv.Value;

            // place the body
            Vector3 fwd; float speed;
            if (Cinematic)
            {
                transform.position = cineFeet;
                transform.rotation = Quaternion.Euler(0, cineYaw, 0);
                fwd = transform.forward; speed = WalkSpeed;
            }
            else
            {
                Vector3 pf = player.transform.forward;
                float pitchDown = cam != null ? Mathf.DeltaAngle(0, cam.eulerAngles.x) : 0f;
                float backBy = backOffset + 0.04f * Mathf.Clamp01((pitchDown - 25f) / 35f);
                transform.position = player.transform.position - pf * backBy;
                transform.rotation = player.transform.rotation;
                fwd = pf; speed = player.Noise * 3.2f;
            }
            model.localRotation = fix;
            // first person you are the camera: the head collapses away (it would fill the view)
            head.localScale = ShowHead || (Cinematic && (cam == null || Vector3.Distance(cam.position, head.position) > 0.45f)) ? Vector3.one : Vector3.one * 0.0001f;   // never your own head in your eyes
            // looking steeply down (typing, reading the desk) the body slides back under you, so you never see your own collar
            float camDown = (!Cinematic && cam != null) ? Mathf.Clamp01((Mathf.DeltaAngle(0, cam.eulerAngles.x) - 15f) / 30f) : 0f;
            bodyBack = Mathf.Lerp(bodyBack, camDown * 0.34f, 1f - Mathf.Exp(-dt * 12f));
            model.localPosition = Vector3.back * bodyBack;
            // the body follows the eyes down (crouch, leaning in to the robot's face, a cutscene's low camera):
            // otherwise the shoulders stay at standing height ABOVE the camera and the arms come in from the top of
            // the frame, huge (fp2 test, eye install). Shoulders drop with the eyes and lean in a little.
            if (cam != null && !Cinematic)
            {
                float drop = Mathf.Clamp(player.transform.position.y + 1.62f - cam.position.y, 0f, 0.6f);
                eyeDrop = Mathf.Lerp(eyeDrop, drop, 1f - Mathf.Exp(-dt * 10f));
                model.localPosition += Vector3.down * eyeDrop + Vector3.forward * eyeDrop * 0.12f;
            }

            // breathing
            float br = Mathf.Sin(Time.time * 1.3f);
            if (spine3 != null) spine3.rotation = Quaternion.AngleAxis(br * 1.2f, transform.right) * spine3.rotation;

            if (pelvis != null)
            {
                pelvis.localPosition = pelvisBindPos;
                if (Sit > 0.001f) pelvis.position += Vector3.down * 0.45f * Sit + transform.forward * 0.06f * Sit;
            }
            if (Sit > 0.001f)
            {
                foreach (var (th, cf, sx) in new[] { (thL, cfL, 1f), (thR, cfR, -1f) })
                {
                    if (th == null) continue;
                    th.rotation = Quaternion.AngleAxis(-84f * Sit, transform.right) * Quaternion.AngleAxis(sx * 6f * Sit, transform.forward) * th.rotation;
                    if (cf != null) cf.rotation = Quaternion.AngleAxis(80f * Sit, transform.right) * cf.rotation;
                }
            }
            // legs. First person: the gait is locked to the camera's footfalls (NBFPCamera.StepPhase, one unit per
            // step), so when you look down the feet land exactly when the view dips and the steps sound.
            // Standing: knees soft, feet a little apart, a slow weight shift, never stiff poles.
            if (Sit < 0.05f) Legs(dt, speed);

            // head and neck look
            Vector3 lookDir;
            if (!Cinematic && cam != null)
            {
                float p = Mathf.Clamp(Mathf.DeltaAngle(0, cam.eulerAngles.x), -30f, 12f);
                lookDir = Quaternion.Euler(p, cam.eulerAngles.y, 0) * Vector3.forward;
            }
            else if (LookTarget.HasValue) lookDir = (LookTarget.Value - head.position).normalized;
            else lookDir = fwd;
            Aim(neck, lookDir, 0.35f);
            Aim(head, lookDir, 1f);

            // fear guard from the night's scare spikes
            if (night != null)
            {
                if (night.Fear > lastFear + 0.35f) Flinch(night.Fear);
                lastFear = night.Fear;
            }
            guard = Mathf.MoveTowards(guard, 0f, dt * 0.9f);

            if (fill != null && cam != null) { fill.transform.position = cam.position - cam.up * 0.15f + cam.forward * 0.05f; fill.intensity = Mathf.Lerp(0.22f, 0.1f, Sit); fill.range = Mathf.Lerp(0.9f, 0.55f, Sit); if (Sit > 0.5f) fill.transform.position = cam.position + cam.forward * 0.25f + cam.up * 0.12f; }   // seated: soft key light from above-front so the gloves read
            // reach out when using something (E)
            if (!Cinematic && cam != null && NBFPHands.Instance == null && NBInput.Pressed(NBKey.E) && (night == null || !night.TerminalOpen))
            {
                reachT = 0.55f;
                reachPt = Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, 1.6f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hit.point : cam.position + cam.forward * 0.6f;
            }
            reachT = Mathf.MoveTowards(reachT, 0f, dt);

            // arms
            ArmPose pose = Arms;
            bool torchOn = NBFlashlight.Instance != null && NBFlashlight.Instance.On;
            // the torch hand: out of the pocket on Q (0.38 s, an arc up into the lower right of the view),
            // back down when it goes off; while it travels the pose stays Flashlight so the torch is seen going away
            torchRaise = Mathf.MoveTowards(torchRaise, torchOn ? 1f : 0f, dt / (torchOn ? 0.38f : 0.3f));
            bool torchShown = torchOn || torchRaise > 0.02f;
            if (HideHands && pose != ArmPose.Flashlight && !(pose == ArmPose.Auto && torchShown)) pose = ArmPose.Rest;
            if (pose == ArmPose.Auto)
            {
                if (night != null && night.TerminalOpen) pose = ArmPose.Type;
                else pose = torchShown ? ArmPose.Flashlight : ArmPose.Rest;
            }
            Vector3 eye = cam != null && !Cinematic ? cam.position : head.position + Vector3.up * 0.08f + fwd * 0.08f;
            Vector3 vf = cam != null && !Cinematic ? cam.forward : (LookTarget.HasValue ? (LookTarget.Value - eye).normalized : fwd);
            Vector3 vr = Vector3.Cross(Vector3.up, vf).normalized; Vector3 vu = Vector3.Cross(vf, vr);
            Vector3 dL, dR;
            Rest(out Vector3 restL, out Vector3 restR);
            switch (pose)
            {
                case ArmPose.Flashlight:
                {
                    // salokh: the torch hand is SEEN, held like a person holds it. Lower right of the view (22 deg right,
                    // 23 deg down, 40 cm out), following the aim at 85 % of the pitch (look down and it rides up a little).
                    // Micro motion from the CC0 Quaternius "Idle_Torch_Loop" (mirrored to the right hand), a walking
                    // sway locked to the camera's footfalls (bigger when running), more tremble with fear or the robot near.
                    Quaternion yawQ = Quaternion.LookRotation(Vector3.ProjectOnPlane(vf, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.ProjectOnPlane(vf, Vector3.up).normalized : fwd);
                    float pitchNow = -Mathf.Asin(Mathf.Clamp(vf.y, -1f, 1f)) * Mathf.Rad2Deg;
                    Quaternion holdQ = yawQ * Quaternion.Euler(pitchNow * 0.85f, 0f, 0f);
                    Vector3 hold = new Vector3(0.17f, -0.18f, 0.40f);
                    var tc = NBFPClip.Get("torch_idle");
                    if (tc != null)
                    {
                        if (!torchMeanOk) { torchMean = Vector3.zero; int n = 0; for (float u = 0f; u < NBFPClip.Length(tc); u += 0.1f, n++) torchMean += NBFPClip.Sample(tc, 1, u, Vector3.zero, Quaternion.identity).grip; torchMean /= Mathf.Max(1, n); torchMeanOk = true; }
                        hold += (NBFPClip.Sample(tc, 1, Mathf.Repeat(Time.time, NBFPClip.Length(tc)), Vector3.zero, Quaternion.identity).grip - torchMean) * 0.8f;
                    }
                    var fpc = NBFPCamera.Instance;
                    if (fpc != null)
                    {
                        float ph = fpc.StepPhase * Mathf.PI, bw = fpc.BobWeight, run = Mathf.Clamp01((speed - 2.2f) / 2f);
                        hold += new Vector3(Mathf.Sin(ph) * 0.010f * (1f + run), -Mathf.Abs(Mathf.Cos(ph)) * 0.008f * (1f + run * 1.5f), Mathf.Sin(ph * 2f) * 0.004f * run) * bw;
                        hold += new Vector3(0.02f, -0.03f, -0.04f) * run;   // running: the arm pumps lower and closer
                    }
                    // out of / into the pocket: from below-right, an arc up
                    float rk = Mathf.SmoothStep(0f, 1f, torchRaise);
                    Vector3 pocket = new Vector3(0.24f, -0.58f, 0.12f);
                    Vector3 lp = Vector3.Lerp(pocket, hold, rk) + new Vector3(0.03f, 0.04f, 0.03f) * Mathf.Sin(rk * Mathf.PI);
                    // a flicker: now and then the left hand comes up and smacks it (dead-battery habit)
                    bool flick = torchOn && NBFlashlight.Instance != null && NBFlashlight.Instance.Battery < 0.15f;
                    if (flick && smackT <= 0f && Time.time > nextSmack) { smackT = 0.9f; nextSmack = Time.time + Random.Range(4f, 7f); }
                    smackT = Mathf.Max(0f, smackT - dt);
                    float sm = smackT > 0f ? Mathf.Sin((1f - smackT / 0.9f) * Mathf.PI) : 0f;
                    dR = eye + holdQ * lp;
                    if (sm > 0.01f)
                    {
                        float hit = Mathf.Pow(Mathf.Abs(Mathf.Sin((1f - smackT / 0.9f) * Mathf.PI * 3f)), 6f);
                        dR += -vr * 0.05f * sm + vu * 0.03f * sm;   // brought in toward the middle to look at it
                        dL = Vector3.Lerp(restL, dR - vr * (0.17f - hit * 0.06f) - vu * 0.04f - vf * 0.02f, sm);
                        dR += vr * hit * 0.008f;
                    }
                    else dL = restL;
                    break;
                }
                case ArmPose.Type:
                {
                    typeT += dt;
                    Vector3 key = night != null && night.laptop != null ? night.laptop.position + Vector3.up * 0.055f : eye + vf * 0.45f - vu * 0.4f;   // wrists just above the keycaps
                    if (Vector3.Distance(eye, key) > 0.66f) { dL = restL; dR = restR; break; }   // out of reach: hands stay down, never hang in the air
                    key = eye + (key - eye).normalized * Mathf.Min(Vector3.Distance(eye, key), Mathf.Lerp(0.42f, 0.62f, Sit));
                    if (night != null && night.laptop != null) key.y = Mathf.Max(key.y, night.laptop.position.y + 0.05f);   // never inside the laptop
                    Vector3 kr = Vector3.Cross(Vector3.up, (key - eye).normalized).normalized;
                    Vector3 kf = Vector3.Cross(kr, Vector3.up);
                    dL = key - kr * 0.135f + Vector3.up * Mathf.Abs(Mathf.Sin(typeT * 17f)) * 0.01f;
                    dR = key + kr * 0.135f + Vector3.up * Mathf.Abs(Mathf.Sin(typeT * 19f + 1.3f)) * 0.01f;
                    break;
                }
                case ArmPose.Reach:
                    dL = restL; dR = ReachTarget;
                    break;
                case ArmPose.Inspect:
                {
                    // the dead flashlight brought up in front of the face, the other hand smacking it
                    dR = eye + vf * 0.32f - vu * 0.12f + vr * 0.06f;
                    float tap = Tapping ? Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * 6.5f)), 5f) : 0f;
                    dL = dR - vr * (0.19f - tap * 0.06f) - vu * 0.05f - vf * 0.02f;   // heel of the hand smacks its side
                    break;
                }
                case ArmPose.Carry:
                    dL = CarryL; dR = CarryR;
                    break;
                case ArmPose.Tablet:
                {
                    // the diagnostic tablet held low in both hands, tilted up toward the eyes
                    Vector3 c = eye + vf * 0.42f - vu * 0.2f + vu * Mathf.Sin(Time.time * 1.1f) * 0.004f;
                    tabletC = c;
                    // hands grip the left and right edges from behind; thumbs come over onto the glass
                    dL = c - vr * 0.14f - vu * 0.025f + vf * 0.025f; dR = c + vr * 0.14f - vu * 0.025f + vf * 0.025f;
                    break;
                }
                case ArmPose.Desk:
                {
                    // both hands resting on the desk edge in front of the laptop
                    Vector3 key = night != null && night.laptop != null ? night.laptop.position : eye + vf * 0.45f - vu * 0.4f;
                    Vector3 kr = Vector3.Cross(Vector3.up, (key - eye).normalized).normalized;
                    Vector3 kf = Vector3.Cross(kr, Vector3.up);
                    Vector3 edge = key - kf * 0.12f + Vector3.up * 0.04f;   // wrists resting on the palm rest
                    if (Vector3.Distance(eye, edge) > 0.6f) { dL = restL; dR = restR; break; }   // too far from the desk: hands in the lap, out of view
                    edge = eye + (edge - eye).normalized * Mathf.Min(Vector3.Distance(eye, edge), Mathf.Lerp(0.5f, 0.55f, Sit));
                    if (night != null && night.laptop != null) edge.y = Mathf.Max(edge.y, night.laptop.position.y + 0.035f);
                    dL = edge - kr * 0.14f; dR = edge + kr * 0.14f;
                    break;
                }
                case ArmPose.Shield:
                    dL = eye - vr * 0.14f - vu * 0.08f + vf * 0.3f;
                    dR = eye + vr * 0.14f - vu * 0.1f + vf * 0.34f;
                    break;
                case ArmPose.Guard:
                    dL = eye - vr * 0.19f - vu * 0.17f + vf * 0.3f;
                    dR = eye + vr * 0.19f - vu * 0.17f + vf * 0.3f;
                    break;
                default: dL = restL; dR = restR; break;
            }
            if (guard > 0f && pose != ArmPose.Shield)
            {
                float g = Mathf.SmoothStep(0, 1, Mathf.Clamp01(guard));
                dL = Vector3.Lerp(dL, eye - vr * 0.14f - vu * 0.07f + vf * 0.27f, g);
                if (pose != ArmPose.Flashlight) dR = Vector3.Lerp(dR, eye + vr * 0.14f - vu * 0.07f + vf * 0.27f, g);
                else dR = Vector3.Lerp(dR, eye + vr * 0.1f - vu * 0.1f + vf * 0.3f, g * 0.6f);
            }
            if (reachT > 0f)
            {
                float rk = Mathf.Sin(Mathf.Clamp01(reachT / 0.55f) * Mathf.PI);
                Vector3 rp = pose == ArmPose.Flashlight ? dL : dR;
                rp = Vector3.Lerp(rp, reachPt - vf * 0.05f, rk);
                if (pose == ArmPose.Flashlight) dL = rp; else dR = rp;
            }
            bool carrying = pose == ArmPose.Carry;
            // shaking hands when scared, breathing bob
            float fear = night != null ? night.Fear : 0f;
            float near = 0f; var hun = NBHunter.Current;
            if (hun != null && hun.Active) near = Mathf.Clamp01(1f - Vector3.Distance(hun.transform.position, transform.position) / 12f);
            float tr = 0.0035f + fear * 0.012f + Tremble * 0.018f + near * 0.012f;
            dL += new Vector3(Mathf.PerlinNoise(Time.time * 9f, 1f) - 0.5f, Mathf.PerlinNoise(Time.time * 9f, 2f) - 0.5f, 0) * tr * 2f + vu * br * 0.005f;
            dR += new Vector3(Mathf.PerlinNoise(Time.time * 9f, 3f) - 0.5f, Mathf.PerlinNoise(Time.time * 9f, 4f) - 0.5f, 0) * tr * 2f + vu * br * 0.005f;
            if (!haveTgt) { tgtL = dL; tgtR = dR; haveTgt = true; springL.Reset(dL); springR.Reset(dR); }
            // hands move like hands: a little anticipation, overshoot and settle; heavier and slower when carrying,
            // snappy when flinching. Positions are relative to the camera so walking doesn't drag them.
            if (carrying) { springL.Set(2.6f, 0.9f, 0f); springR.Set(2.6f, 0.9f, 0f); }
            else if (guard > 0.3f) { springL.Set(5.5f, 0.55f, 1.4f); springR.Set(5.5f, 0.55f, 1.4f); }
            else { springL.Set(3.0f, 0.62f, 0.9f); springR.Set(2.7f, 0.64f, 0.9f); }   // slightly different, so the two hands don't move as one
            Vector3 eyeP = cam != null ? cam.position : transform.position;
            tgtL = eyeP + springL.Step(dL - eyeP, dt);
            tgtR = eyeP + springR.Step(dR - eyeP, dt);
            // authored hands (NBFPHands): the grip point drives the wrist; the spring keeps tracking underneath,
            // so handing the arm back is a smooth blend, never a pop
            var fph = NBFPHands.Instance;
            float wSL = fph != null && !Cinematic ? fph.L.Weight : 0f, wSR = fph != null && !Cinematic ? fph.R.Weight : 0f;
            if (wSL > 0f) tgtL = Vector3.Lerp(tgtL, ScriptedWrist(fph.L), wSL);
            if (wSR > 0f) tgtR = Vector3.Lerp(tgtR, ScriptedWrist(fph.R), wSR);

            if (armsModel != null && mhUaL != null)
            {
                uaL.position = mhUaL.position; uaR.position = mhUaR.position;
                // viewmodel offset during hand actions (fp6: reaching 0.5 m from shoulders beside the camera, the near
                // forearm filled 40 % of the frame). Like FPS arms, the shoulders sit a little forward and lower, so the
                // reach is shorter and the forearm starts further from the lens; the shoulder ends stay below the frame.
                float vm = Mathf.Max(wSL, wSR);
                if (vm > 0f && cam != null)
                {
                    Vector3 ff = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
                    Vector3 off = (ff * 0.14f - Vector3.up * 0.04f) * vm;
                    uaL.position += off; uaR.position += off;
                }
            }
            Vector3 down = -transform.up, back = -transform.forward;
            IK(uaL, laL, hL, tgtL, uaL.position + down * 0.4f - transform.right * 0.3f + back * 0.12f, l1L, l2L);   // pole from the shoulder: the elbow hangs down and out, never drifts up
            IK(uaR, laR, hR, tgtR, uaR.position + down * 0.4f + transform.right * 0.3f + back * 0.12f, l1R, l2R);
            // hands: straight wrists, palms facing the right way, fingers curled
            Point(hL, laL, vf, pose == ArmPose.Type);
            Point(hR, laR, vf, pose == ArmPose.Type);
            // wrists trail the forearm a touch (secondary motion)
            if (haveWrist)
            {
                float wk = 1f - Mathf.Exp(-dt * (carrying ? 10f : 16f));
                hL.rotation = Quaternion.Slerp(prevHL, hL.rotation, wk);
                hR.rotation = Quaternion.Slerp(prevHR, hR.rotation, wk);
            }
            prevHL = hL.rotation; prevHR = hR.rotation; haveWrist = true;
            bool grip = pose == ArmPose.Flashlight || pose == ArmPose.Inspect;
            Vector3 right = transform.right;
            Vector3 wantL, wantR;
            switch (pose)
            {
                case ArmPose.Type: case ArmPose.Reach: case ArmPose.Desk: wantL = wantR = Vector3.down; break;
                case ArmPose.Inspect: wantL = vr; wantR = (-vr - vu * 0.4f).normalized; break;
                case ArmPose.Carry: wantL = (Vector3.down * 0.7f + vr * 0.5f).normalized; wantR = (Vector3.down * 0.7f - vr * 0.5f).normalized; break;
                case ArmPose.Tablet: wantL = (vr + vf * 0.6f).normalized; wantR = (-vr + vf * 0.6f).normalized; break;   // palms inward, toward the tablet's edges
                case ArmPose.Guard: case ArmPose.Shield: wantL = wantR = vf; break;
                case ArmPose.Flashlight: wantL = right; wantR = (-vr - vu * 0.4f).normalized; break;
                default: wantL = right; wantR = -right; break;
            }
            if (guard > 0.4f) { wantL = vf; if (!grip) wantR = vf; }
            Roll(hL, wantL); Roll(hR, wantR);
            if (wSL > 0f) OrientScripted(hL, fph.L, wSL);
            if (wSR > 0f) OrientScripted(hR, fph.R, wSR);
            AnimateFingers(pose, grip, dt);
            if (wSL > 0f) { for (int k = 0; k < 5; k++) fcL[k] = Mathf.Lerp(fcL[k], fph.L.Curl[k], wSL); spL[0] = Mathf.Lerp(spL[0], fph.L.Spread, wSL); }
            if (wSR > 0f) { for (int k = 0; k < 5; k++) fcR[k] = Mathf.Lerp(fcR[k], fph.R.Curl[k], wSR); spR[0] = Mathf.Lerp(spR[0], fph.R.Spread, wSR); }
            Hand(hL, fingL, chainL, fcL, spL[0]);
            Hand(hR, fingR, chainR, fcR, spR[0]);
            UpdateTablet(pose, eye, vf, vr, vu);
            if (fph != null && !Cinematic) fph.PostPose(this);   // props in authored hands follow the REAL hand bones
            // fp5: the arms' renderer kept bounds at the feet (vis=False while the hands were in view), so it was culled.
            // Keep its bounds on the shoulders and hands every frame.
            if (armsSmr != null && uaR != null)
            {
                var rb = armsSmr.rootBone != null ? armsSmr.rootBone : armsSmr.transform;
                Vector3 c = (uaL.position + uaR.position + hL.position + hR.position) * 0.25f;
                float sc = Mathf.Max(1e-4f, rb.lossyScale.x);
                armsSmr.localBounds = new Bounds(rb.InverseTransformPoint(c), Vector3.one * (1.6f / sc));
            }
            if (diag && Time.unscaledTime >= diagNext) { diagNext = Time.unscaledTime + 2f; Diag(cam, fph); }
            if (torch != null)
            {
                // the right hand is busy with an authored action: the torch goes in the chest pocket for a moment,
                // its beam riding at the chest, so the light never freezes in the air
                bool pocketed = grip && wSR > 0.3f;
                torch.gameObject.SetActive(grip && !pocketed);
                if (pocketed && cam != null)
                {
                    var beam = NBFlashlight.Instance != null ? NBFlashlight.Instance.Beam : null;
                    if (beam != null) beam.transform.SetPositionAndRotation(cam.position + cam.right * 0.12f - cam.up * 0.22f + cam.forward * 0.05f, Quaternion.Slerp(beam.transform.rotation, cam.rotation, 1f - Mathf.Exp(-Time.deltaTime * 10f)));
                }
                else if (grip)
                {
                    Vector3 al = Along(hR), pn = Palm(hR);
                    torch.position = hR.position + al * 0.06f + pn * 0.03f;   // the fingers close around the grip
                    Vector3 tdir = pose == ArmPose.Inspect ? (Vector3.ProjectOnPlane(vf, Vector3.up).normalized * 0.7f - vr * 0.7f + Vector3.up * 0.1f).normalized
                        : Vector3.Slerp((vf * 0.4f + Vector3.down * 0.9f).normalized, (vf - vr * 0.04f).normalized, Mathf.SmoothStep(0f, 1f, torchRaise)).normalized;
                    torch.rotation = Quaternion.LookRotation(tdir, Vector3.up);
                    var beam = NBFlashlight.Instance != null ? NBFlashlight.Instance.Beam : null;
                    if (beam != null) beam.transform.SetPositionAndRotation(torch.position + tdir * 0.11f, Quaternion.Slerp(beam.transform.rotation, Quaternion.LookRotation(tdir, Vector3.up), 1f - Mathf.Exp(-Time.deltaTime * 14f)));   // a little lag
                }
            }
        }

        void UpdateTablet(ArmPose pose, Vector3 eye, Vector3 vf, Vector3 vr, Vector3 vu)
        {
            bool held = pose == ArmPose.Tablet;
            if (tablet == null)
            {
                if (!held && !TabletOnDesk) return;
                tablet = new GameObject("DiagTablet").transform;
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(body.GetComponent<Collider>());
                body.transform.SetParent(tablet, false); body.transform.localScale = new Vector3(0.25f, 0.17f, 0.011f);
                var bm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                bm.SetColor("_BaseColor", new Color(0.06f, 0.065f, 0.07f)); bm.SetFloat("_Smoothness", 0.35f);
                body.GetComponent<Renderer>().sharedMaterial = bm;
                var scr = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(scr.GetComponent<Collider>());
                scr.transform.SetParent(tablet, false); scr.transform.localPosition = new Vector3(0, 0, -0.0062f); scr.transform.localScale = new Vector3(0.226f, 0.15f, 1f);
                var sm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                var tex = Resources.Load<Texture2D>("NBTablet_" + NBLoc.Code);
                sm.SetTexture("_BaseMap", tex); sm.SetColor("_BaseColor", new Color(0.1f, 0.1f, 0.1f));
                sm.SetTexture("_EmissionMap", tex); sm.SetColor("_EmissionColor", Color.white * 0.55f); sm.EnableKeyword("_EMISSION");
                sm.SetFloat("_Smoothness", 0.6f);
                scr.GetComponent<Renderer>().sharedMaterial = sm;
                foreach (var rr in tablet.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (held)
            {
                Vector3 c = tabletC;
                tablet.position = c;
                tablet.rotation = Quaternion.LookRotation(c - eye, vu);   // screen (quad's -Z face) toward the eyes
                TabletOnDesk = true;
            }
            else if (TabletOnDesk && night != null && night.laptop != null)
            {
                // put down flat on the desk, to the right of the laptop, screen up
                Vector3 p = night.laptop.position + night.laptop.right * 0.33f + Vector3.up * 0.006f - night.laptop.forward * 0.02f;
                tablet.position = p;
                tablet.rotation = Quaternion.LookRotation(Vector3.down, night.laptop.forward) * Quaternion.Euler(0, 0, 8f);
            }
        }

        Vector3 ScriptedWrist(NBFPHands.Hand h)
        {
            Vector3 w = h.Grip - h.Along * NBFPHands.PalmLen - h.Palm * NBFPHands.PalmDepth;
            if (h.Tremor > 0f) w += new Vector3(Mathf.PerlinNoise(Time.time * 12f, h.side * 7f) - 0.5f, Mathf.PerlinNoise(Time.time * 12f, 3f + h.side * 7f) - 0.5f, Mathf.PerlinNoise(Time.time * 12f, 5f + h.side * 7f) - 0.5f) * h.Tremor * 2f;
            return w;
        }

        /// Turn the hand so the fingers point along h.Along and the palm faces h.Palm (blended by w).
        void OrientScripted(Transform hand, NBFPHands.Hand h, float w)
        {
            Quaternion before = hand.rotation;
            Vector3 al = Along(hand);
            if (al.sqrMagnitude > 1e-6f && h.Along.sqrMagnitude > 1e-6f) hand.rotation = Quaternion.FromToRotation(al, h.Along) * hand.rotation;
            Roll(hand, h.Palm);
            if (w < 0.999f) hand.rotation = Quaternion.Slerp(before, hand.rotation, w);
        }

        // fp4: the hands were missing from every frame. Logs where they are and whether they can render (tests only).
        static readonly bool diag = System.Array.Exists(System.Environment.GetCommandLineArgs(), x => x == "-nbFPTest" || x == "-nbStory");
        float diagNext;
        void Diag(Transform cam, NBFPHands fph)
        {
            if (cam == null) return;
            string smr = "none";
            if (armsModel != null)
            {
                var r = armsModel.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (r != null) smr = $"act={r.gameObject.activeInHierarchy} en={r.enabled} vis={r.isVisible} b={cam.InverseTransformPoint(r.bounds.center):F2} ext={r.bounds.extents.magnitude:F2} mat={(r.sharedMaterial != null ? r.sharedMaterial.shader.name : "null")} layer={r.gameObject.layer} camMask={(player.cam.cullingMask >> r.gameObject.layer) & 1} scale={armsModel.lossyScale.x:F3}";
            }
            Debug.Log($"NBENGDIAG arms={Arms} torch={torchRaise:F2} cine={Cinematic} sit={Sit:F2} hide={HideHands} hR={cam.InverseTransformPoint(hR.position):F2} hL={cam.InverseTransformPoint(hL.position):F2} uaR={cam.InverseTransformPoint(uaR.position):F2} wR={(fph != null ? fph.R.Weight : -1f):F2} body={cam.InverseTransformPoint(transform.position):F2} near={player.cam.nearClipPlane:F2} smr[{smr}]");
        }

        float TipSign(Transform hand, Transform[][] ch, float fallback)
        {
            Vector3 n = RawPalm(hand, hand == hL ? fingL : fingR); float sum = 0f, len = 0f;
            for (int k = 0; k < 4; k++)
            {
                if (ch == null || ch[k] == null || ch[k][0] == null || ch[k][2] == null) continue;
                Transform tip = ch[k][2].childCount > 0 ? ch[k][2].GetChild(0) : ch[k][2];
                Vector3 off = tip.position - ch[k][0].position, base_ = ch[k][0].position - hand.position;
                sum += Vector3.Dot(off - Vector3.Project(off, base_), n); len += off.magnitude;
            }
            if (len < 1e-5f || Mathf.Abs(sum) < 0.05f * len) return fallback;
            float sg = sum > 0f ? 1f : -1f;
            Debug.Log($"NB: arms palm sign {hand.name} {sg} (down test said {fallback})");
            return sg;
        }

        static Transform Find(Transform[] f, string prefix) { foreach (var t in f) if (t.name.StartsWith(prefix)) return t; return null; }

        static Vector3 RawPalm(Transform hand, Transform[] fing)
        {
            var i1 = Find(fing, "index_01"); var p1 = Find(fing, "pinky_01"); var m1 = Find(fing, "middle_01");
            if (i1 == null || p1 == null || m1 == null) return Vector3.down;
            return Vector3.Cross(m1.position - hand.position, i1.position - p1.position).normalized;
        }

        Vector3 Palm(Transform hand) => hand == hL ? RawPalm(hL, fingL) * palmSignL : RawPalm(hR, fingR) * palmSignR;
        Vector3 Along(Transform hand) { var m1 = Find(hand == hL ? fingL : fingR, "middle_01"); return m1 != null ? (m1.position - hand.position).normalized : hand.up; }

        /// Roll the hand about its own length so the palm faces 'want'.
        void Roll(Transform hand, Vector3 want)
        {
            Vector3 along = Along(hand);
            Vector3 cur = Vector3.ProjectOnPlane(Palm(hand), along), w = Vector3.ProjectOnPlane(want, along);
            if (cur.sqrMagnitude < 1e-6f || w.sqrMagnitude < 1e-6f) return;
            hand.rotation = Quaternion.FromToRotation(cur.normalized, w.normalized) * hand.rotation;
        }

        void Rest(out Vector3 l, out Vector3 r)
        {
            Vector3 down = -transform.up, f = transform.forward, right = transform.right;
            // at the sides and a touch behind the hips: looking down you see your legs, not a hand poking in
            var cam = player != null && player.cam != null ? player.cam.transform : null;
            float down01 = cam != null && !Cinematic ? Mathf.Clamp01((Mathf.DeltaAngle(0, cam.eulerAngles.x) - 20f) / 40f) : 0f;
            float fw = Mathf.Lerp(0.02f, -0.10f, down01);
            l = uaL.position + down * 0.53f - right * 0.11f + f * fw;
            r = uaR.position + down * 0.53f + right * 0.11f + f * fw;
        }

        float gaitW, idleT;
        void Legs(float dt, float speed)
        {
            var rig = NBFPCamera.Instance;
            Vector3 vel = Vector3.zero;
            if (!Cinematic && player != null) { var cc = player.GetComponent<CharacterController>(); if (cc != null && cc.enabled) vel = cc.velocity; }
            Vector3 vl = transform.InverseTransformDirection(new Vector3(vel.x, 0f, vel.z));
            float spd = Cinematic ? Mathf.Abs(speed) : vl.magnitude;
            float dir = Cinematic ? Mathf.Sign(speed == 0 ? 1 : speed) : (vl.z < -0.1f ? -1f : 1f);
            float ph;   // radians: 0..2pi = two steps (left + right)
            if (!Cinematic && rig != null) ph = rig.StepPhase * Mathf.PI;
            else { legPhase += dt * spd / 0.7f * Mathf.PI; ph = legPhase; }
            gaitW = Mathf.MoveTowards(gaitW, Mathf.Clamp01((spd - 0.12f) / 0.7f), dt * 4f);
            float runK = Mathf.Clamp01((spd - 2.1f) / 2f);
            float swing = Mathf.Lerp(22f, 34f, runK) * gaitW * dir;
            idleT += dt;
            float shift = Mathf.Sin(idleT * 0.45f) * (1f - gaitW);   // standing: a slow weight shift
            for (int sd = 0; sd < 2; sd++)
            {
                Transform th = sd == 0 ? thL : thR, cf = sd == 0 ? cfL : cfR;
                if (th == null) continue;
                float p = ph + (sd == 0 ? 0f : Mathf.PI);
                float s = Mathf.Sin(p);                       // +1 = this leg fully forward
                float c = Mathf.Cos(p);                       // >0 while the leg is swinging forward through the air
                float thigh = -s * swing;                    // negative = forward (matches the sit code's convention)
                float liftKnee = Mathf.Max(0f, c) * Mathf.Lerp(38f, 70f, runK) * gaitW;   // knee folds in the swing
                float stanceKnee = Mathf.Lerp(5f, 2f, gaitW) + (sd == 0 ? shift : -shift) * 3f;
                float splay = (sd == 0 ? -1f : 1f) * Mathf.Lerp(3.5f, 1.5f, gaitW);   // left foot a little to the left
                th.rotation = Quaternion.AngleAxis(thigh - liftKnee * 0.35f - stanceKnee * 0.5f, transform.right) * Quaternion.AngleAxis(splay, transform.forward) * th.rotation;
                if (cf != null) cf.rotation = Quaternion.AngleAxis(liftKnee + stanceKnee, transform.right) * cf.rotation;
            }
        }

        void Swing(Transform thigh, Transform calf, float deg)
        {
            if (thigh == null) return;
            thigh.rotation = Quaternion.AngleAxis(deg, transform.right) * thigh.rotation;
            if (calf != null && deg < 0f) calf.rotation = Quaternion.AngleAxis(-deg * 0.9f, transform.right) * calf.rotation;
        }

        void Aim(Transform b, Vector3 dir, float w)
        {
            if (b == null) return;
            // rotate the bone so the body's forward turns toward dir, limited
            Vector3 f = transform.forward;
            Quaternion q = Quaternion.FromToRotation(f, Vector3.Slerp(f, dir, 1f));
            float ang; Vector3 ax; q.ToAngleAxis(out ang, out ax);
            if (ang > 180f) ang -= 360f;
            ang = Mathf.Clamp(ang, -75f, 75f) * w;
            b.rotation = Quaternion.AngleAxis(ang, ax) * b.rotation;
        }

        static void IK(Transform a, Transform b, Transform c, Vector3 t, Vector3 pole, float l1, float l2)
        {
            Vector3 ap = a.position, d = t - ap;
            float dist = Mathf.Clamp(d.magnitude, 0.08f, (l1 + l2) * 0.995f);
            Vector3 dir = d.normalized;
            float cosA = (l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist);
            float A = Mathf.Acos(Mathf.Clamp(cosA, -1f, 1f));
            Vector3 pd = Vector3.ProjectOnPlane(pole - ap, dir);
            if (pd.sqrMagnitude < 1e-6f) pd = Vector3.ProjectOnPlane(Vector3.down, dir);
            pd.Normalize();
            Vector3 elbow = ap + (dir * Mathf.Cos(A) + pd * Mathf.Sin(A)) * l1;
            a.rotation = Quaternion.FromToRotation(b.position - ap, elbow - ap) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, ap + dir * dist - b.position) * b.rotation;
        }

        static void Point(Transform hand, Transform fore, Vector3 viewF, bool flat)
        {
            if (hand == null) return;
            // keep the wrist straight-ish: blend the hand toward the forearm direction
            Vector3 fd = (hand.position - fore.position).normalized;
            if (flat) fd = Vector3.Slerp(fd, Vector3.ProjectOnPlane(fd, Vector3.up).normalized + Vector3.down * 0.25f, 0.6f);
            var child = hand.childCount > 0 ? hand.GetChild(0) : null;
            if (child == null) return;
            Vector3 cur = (child.position - hand.position).normalized;
            hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, fd), 0.7f) * hand.rotation;
        }

        // ---------- fingers: each one moves on its own ----------
        void AnimateFingers(ArmPose pose, bool grip, float dt)
        {
            float t = Time.time;
            float fear = night != null ? night.Fear : 0f;
            bool open = pose == ArmPose.Guard || pose == ArmPose.Shield || guard > 0.4f;
            for (int side = 0; side < 2; side++)
            {
                var fc = side == 0 ? fcL : fcR; var sp = side == 0 ? spL : spR;
                bool right = side == 1;
                float spread = 0f;
                for (int k = 0; k < 5; k++)
                {
                    float seed = k * 3.17f + side * 11.3f;
                    float want;
                    if (open)
                    {
                        // hands up: fingers splayed, trembling
                        want = (k == 4 ? 6f : 5f + k * 2f) + (Mathf.PerlinNoise(t * 11f, seed) - 0.5f) * (8f + fear * 14f);
                        spread = 9f;
                        if (right && grip) want = k == 0 ? 60f : (k == 4 ? 48f : 86f);
                    }
                    else if (right && grip)
                    {
                        // around the flashlight; index on the switch, squeezing harder when scared
                        want = k == 0 ? 58f : (k == 4 ? 46f : 84f + fear * 6f);
                        want += (Mathf.PerlinNoise(t * 0.8f, seed) - 0.5f) * 5f;
                    }
                    else if (pose == ArmPose.Type)
                    {
                        // touch typing: each finger strikes on its own rhythm
                        float v = Mathf.PerlinNoise(typeT * 7.5f + seed, seed * 0.37f);
                        float strike = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.58f, 0.74f, v));
                        want = k == 4 ? 12f + strike * 18f : 24f + k * 3f + strike * 30f - (1f - strike) * 6f;
                        spread = 4f;
                    }
                    else if ((right && reachT > 0f && pose != ArmPose.Flashlight) || (!right && reachT > 0f && pose == ArmPose.Flashlight))
                    {
                        float g = 1f - reachT / 0.55f;      // open while reaching, close on the object
                        want = g < 0.45f ? 6f : 62f;
                        spread = g < 0.45f ? 7f : 0f;
                    }
                    else if (right && Grab >= 0f) want = k == 4 ? Grab * 0.6f : Grab;
                    else if (pose == ArmPose.Inspect && !right) want = 62f + k * 6f;   // a loose fist: the heel of the hand does the smacking
                    else if (pose == ArmPose.Carry)
                    {
                        want = Mathf.Lerp(12f, k == 4 ? 40f : 70f + k * 3f, CarryGrip);   // wrapped around the part
                        spread = (1f - CarryGrip) * 6f;
                    }
                    else if (pose == ArmPose.Tablet)
                    {
                        // fingers under the tablet, thumbs on its face; the right thumb taps when Tapping
                        if (k == 4) want = right && Tapping ? 8f + Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 5.2f)), 4f) * 34f : 14f;
                        else want = 48f + k * 4f + (Mathf.PerlinNoise(t * 0.7f, seed) - 0.5f) * 6f;
                    }
                    else if (pose == ArmPose.Desk)
                    {
                        // fingers drumming / pressing on the desk, nervous
                        want = 14f + k * 3f + (Mathf.PerlinNoise(t * 2.2f, seed) - 0.5f) * 18f;
                    }
                    else
                    {
                        // relaxed, with small idle twitches
                        want = 26f + k * 4f + (k == 4 ? -12f : 0f);
                        float tw = Mathf.PerlinNoise(t * 0.55f, seed);
                        want += (tw - 0.5f) * 14f + (Mathf.PerlinNoise(t * 9f, seed) - 0.5f) * fear * 10f;
                    }
                    float rate = pose == ArmPose.Type ? 30f : 12f;
                    fc[k] = Mathf.Lerp(fc[k], want, 1f - Mathf.Exp(-rate * dt));
                }
                sp[0] = Mathf.Lerp(sp[0], spread, 1f - Mathf.Exp(-8f * dt));
            }
        }

        void Hand(Transform hand, Transform[] fing, Transform[][] chains, float[] fc, float spread)
        {
            if (chains == null) return;
            Vector3 along = Along(hand), palm = Palm(hand);
            Vector3 axis = Vector3.Cross(along, palm).normalized;
            Transform mid = chains[1][0];
            for (int k = 0; k < 4; k++)
            {
                var ch = chains[k]; if (ch[0] == null) continue;
                // spread away from the middle finger
                if (k != 1 && mid != null && spread > 0.1f)
                {
                    Vector3 off = Vector3.ProjectOnPlane(ch[0].position - mid.position, palm);
                    Vector3 sAxis = Vector3.Cross(along, off).normalized;
                    ch[0].rotation = Quaternion.AngleAxis(-spread * (k == 3 ? 1.4f : 1f), sAxis) * ch[0].rotation;
                }
                float d = fc[k];
                for (int i = 0; i < 3; i++)
                    if (ch[i] != null) ch[i].rotation = Quaternion.AngleAxis(d * (i == 0 ? 0.75f : (i == 1 ? 1.05f : 0.8f)), axis) * ch[i].rotation;
            }
            var th = chains[4];
            if (th[0] != null && th[1] != null)
            {
                // the thumb folds across the palm
                Vector3 tdir = (th[1].position - th[0].position).normalized;
                Vector3 tAxis = Vector3.Cross(tdir, palm).normalized;
                th[0].rotation = Quaternion.AngleAxis(fc[4] * 0.5f, along) * th[0].rotation;
                for (int i = 1; i < 3; i++) if (th[i] != null) th[i].rotation = Quaternion.AngleAxis(fc[4] * 0.7f, tAxis) * th[i].rotation;
            }
        }

        void Curl(Transform[] fingers, Transform hand, float deg)
        {
            if (fingers == null || fingers.Length < 2) return;
            // curl axis: across the palm
            Transform i1 = null, p1 = null;
            foreach (var f in fingers) { if (f.name.StartsWith("index_01")) i1 = f; if (f.name.StartsWith("pinky_01")) p1 = f; }
            if (i1 == null || p1 == null) return;
            Vector3 along = Along(hand);
            Vector3 palm = Palm(hand);
            Vector3 axis = Vector3.Cross(along, palm).normalized;
            foreach (var f in fingers)
            {
                float a = f.name.Contains("_01") ? deg * 0.7f : deg;
                f.rotation = Quaternion.AngleAxis(a, axis) * f.rotation;
            }
        }
    }
}
