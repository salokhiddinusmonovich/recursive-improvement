using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// The run for the bus: the porch across the street (khrushchevka 2, entrance bay BreachBay) gets a breakable
    /// Soviet double door, a dark stairwell behind it, and the rigged ZARYA-UY waiting inside.
    public static partial class NBStreetBuilder
    {
        /// A darker / dirtier copy of an imported (read-only) glTF material, saved once under Gen/Mats.
        static Material TintedCopy(Material src, Color mul, string name)
        {
            string p = NBStreetKit.Root + "/Gen/Mats/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, p); }
            else m.CopyPropertiesFromMaterial(src);
            foreach (var prop in new[] { "baseColorFactor", "_BaseColor", "_Color" })
                if (m.HasProperty(prop)) m.SetColor(prop, m.GetColor(prop) * mul);
            foreach (var prop in new[] { "roughnessFactor" }) if (m.HasProperty(prop)) m.SetFloat(prop, Mathf.Max(m.GetFloat(prop), 0.8f));
            EditorUtility.SetDirty(m);
            return m;
        }
        /// Swaps materials by name on every renderer under root.
        static void Retint(GameObject root, string prefix, params (string name, Color mul)[] map)
        {
            var cache = new Dictionary<Material, Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == null) continue;
                    foreach (var (n, mul) in map)
                        if (ms[i].name == n)
                        {
                            if (!cache.TryGetValue(ms[i], out var t)) cache[ms[i]] = t = TintedCopy(ms[i], mul, prefix + "_" + n);
                            ms[i] = t; ch = true;
                        }
                }
                if (ch) r.sharedMaterials = ms;
            }
        }
        /// ZARYA-UY: a yellowed, grimy shell (the bake reads near-white under cold light) and a faint slit.
        static void DirtyZarya(GameObject inst, string prefix)
        {
            Retint(inst, prefix, ("Shell", new Color(0.58f, 0.53f, 0.44f)), ("Face", new Color(0.8f, 0.8f, 0.8f)));
            var cache = new Dictionary<Material, Material>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var ms = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < ms.Length; i++)
                    if (ms[i] != null && ms[i].name == "Sensor")
                    {
                        if (!cache.TryGetValue(ms[i], out var t))
                        {
                            t = TintedCopy(ms[i], Color.white, prefix + "_Sensor");
                            foreach (var prop in new[] { "emissiveFactor", "_EmissionColor" }) if (t.HasProperty(prop)) t.SetColor(prop, new Color(0.85f, 0.92f, 1f) * 0.9f);
                            t.EnableKeyword("_EMISSION"); cache[ms[i]] = t;
                        }
                        ms[i] = t; ch = true;
                    }
                if (ch) r.sharedMaterials = ms;
            }
        }

        /// One rigged, animated ZARYA-UY (zarya_rig.glb: Run, Shove, Hammer, Idle) with its slit light and footsteps.
        static NBStreetChaser MakeChaser(string name, Transform parent)
        {
            string rigPath = NBStreetKit.ThirdDir + "/Zarya/zarya_rig.glb";
            var srcGo = AssetDatabase.LoadAssetAtPath<GameObject>(rigPath);
            if (srcGo == null) { Debug.LogWarning("NB street chase: zarya_rig.glb missing"); return null; }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(srcGo);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = name; inst.transform.SetParent(parent, false);
            inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
            foreach (var an in inst.GetComponentsInChildren<Animation>(true)) Object.DestroyImmediate(an);
            foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);   // clips are sampled directly
            DirtyZarya(inst, "ZR");
            var ch = inst.AddComponent<NBStreetChaser>();
            ch.clips = AssetDatabase.LoadAllAssetsAtPath(rigPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
            Debug.Log("NB street chase: clips " + string.Join(", ", ch.clips.Select(c => $"{c.name} {c.length:0.00}s")));
            // the clips' curves are bound by path: find the object those paths start from
            var binds = ch.clips.Length > 0 ? AnimationUtility.GetCurveBindings(ch.clips[0]) : new EditorCurveBinding[0];
            string bp = binds.Select(b => b.path).Where(pth => pth.Contains("/")).OrderByDescending(pth => pth.Length).FirstOrDefault() ?? (binds.Length > 0 ? binds[0].path : "");
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) if (!string.IsNullOrEmpty(bp) && t.Find(bp) != null) { ch.animRoot = t; break; }
            Debug.Log($"NB street chase: curve path e.g. '{bp}' -> anim root '{(ch.animRoot != null ? ch.animRoot.name : "none")}', hierarchy: " + string.Join(" / ", inst.GetComponentsInChildren<Transform>(true).Take(6).Select(t => t.name)));
            ch.head = inst.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "head");
            // the slit, at eye height on the faceplate (bind pose: model at the origin, facing +Z)
            var sg = new GameObject("Sensor"); sg.transform.position = new Vector3(0f, 1.578f, 0.15f);
            if (ch.head != null) sg.transform.SetParent(ch.head, true); else sg.transform.SetParent(inst.transform, true);
            var sl = sg.AddComponent<Light>(); sl.type = LightType.Point; sl.color = new Color(0.85f, 0.92f, 1f); sl.intensity = 0.012f; sl.range = 0.25f; sl.shadows = LightShadows.None;
            ch.sensor = sl;
            var vs = inst.AddComponent<AudioSource>(); vs.spatialBlend = 1f; vs.minDistance = 2.5f; vs.maxDistance = 60f; vs.dopplerLevel = 0f; vs.playOnAwake = false;
            ch.voice = vs;
            ch.runSteps = PickAll("Robot/nb_robot_run_01.ogg", "Robot/nb_robot_run_02.ogg", "Robot/nb_robot_run_03.ogg", "Robot/nb_robot_run_04.ogg");
            ch.servo = Pick("Robot/nb_robot_servo_short_02.ogg");
            // bake every clip to bone poses (30 fps), sampled here in the editor where clip sampling is reliable
            {
                var root = ch.animRoot != null ? ch.animRoot.gameObject : inst;
                var bones = inst.GetComponentsInChildren<Transform>(true).Where(t => t != inst.transform).ToArray();
                var rest = bones.Select(t => (t.localPosition, t.localRotation)).ToArray();
                var list = new List<NBStreetChaser.Baked>();
                foreach (var c in ch.clips)
                {
                    int frames = Mathf.Max(2, Mathf.CeilToInt(c.length * 30f) + 1);
                    var bk = new NBStreetChaser.Baked { name = c.name, fps = 30f, length = c.length, frames = frames, pos = new Vector3[frames * bones.Length], rot = new Quaternion[frames * bones.Length] };
                    for (int f = 0; f < frames; f++)
                    {
                        c.SampleAnimation(root, Mathf.Min(f / 30f, c.length));
                        for (int k = 0; k < bones.Length; k++) { bk.pos[f * bones.Length + k] = bones[k].localPosition; bk.rot[f * bones.Length + k] = bones[k].localRotation; }
                    }
                    list.Add(bk);
                }
                for (int k = 0; k < bones.Length; k++) { bones[k].localPosition = rest[k].Item1; bones[k].localRotation = rest[k].Item2; }
                inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
                ch.bakedBones = bones; ch.baked = list.ToArray();
                Debug.Log($"NB street chase: baked {list.Count} clips over {bones.Length} bones");
            }
            foreach (var t in inst.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; t.gameObject.isStatic = false; }
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.On; if (r is SkinnedMeshRenderer sm) sm.updateWhenOffscreen = true; }
            return ch;
        }

        /// The courtyard hunt: block 1's middle-left entrance stands open and dark; a warning is painted under the
        /// window beside it; the hunter waits inside. Checkpoint ~12 m before the trigger.
        static void BuildHunter(Transform gameRoot)
        {
            if (blocks.Count < 2) return;
            var blk = blocks[1].t;
            float cx = HuntBay * NBStreetParts.BayW + NBStreetParts.BayW * 0.5f;
            var root = new GameObject("CourtyardHunt").transform; root.SetParent(gameRoot, false);
            root.position = blk.TransformPoint(new Vector3(cx, 0.3f, 0.22f)); root.rotation = blk.rotation;
            var mStair = NBStreetKit.MatTex("ST_Stairwell", null, Vector2.one, new Color(0.17f, 0.17f, 0.16f), 0.1f);
            var mWood = NBStreetKit.MatTex("ST_PorchDoorPaint", Tx("garage_door.png"), new Vector2(0.5f, 1f), new Color(0.34f, 0.24f, 0.17f), 0.25f);
            {   // the dark stairwell and one leaf standing half open
                var b = new NBMeshB();
                b.Box(0, new Vector3(-1.0f, -0.05f, 0.05f), new Vector3(1.0f, 0f, 2.6f));
                b.Box(0, new Vector3(-1.0f, 2.6f, 0.05f), new Vector3(1.0f, 2.7f, 2.6f));
                b.Box(0, new Vector3(-1.1f, 0f, 0.05f), new Vector3(-1.0f, 2.6f, 2.6f));
                b.Box(0, new Vector3(1.0f, 0f, 0.05f), new Vector3(1.1f, 2.6f, 2.6f));
                b.Box(0, new Vector3(-1.0f, 0f, 2.6f), new Vector3(1.0f, 2.6f, 2.7f));
                for (int i = 0; i < 6; i++) b.Box(0, new Vector3(-0.05f, 0f, 1.0f + i * 0.27f), new Vector3(0.95f, 0.16f * (i + 1), 1.27f + i * 0.27f));
                NBStreetKit.Obj("Stairwell", root, b.Build("HuntStairwell"), new[] { mStair }, false, false, false).transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                var leafL = GameObject.CreatePrimitive(PrimitiveType.Cube); leafL.name = "LeafShut"; leafL.transform.SetParent(root, false);
                leafL.transform.localPosition = new Vector3(-0.32f, 1.12f, 0f); leafL.transform.localScale = new Vector3(0.62f, 2.2f, 0.045f);
                leafL.GetComponent<MeshRenderer>().sharedMaterial = mWood;
                var hinge = new GameObject("LeafOpenHinge").transform; hinge.SetParent(root, false); hinge.localPosition = new Vector3(0.63f, 0f, 0f); hinge.localRotation = Quaternion.Euler(0, 70f, 0);
                var leafR = GameObject.CreatePrimitive(PrimitiveType.Cube); leafR.name = "LeafOpen"; leafR.transform.SetParent(hinge, false);
                leafR.transform.localPosition = new Vector3(-0.31f, 1.12f, 0f); leafR.transform.localScale = new Vector3(0.62f, 2.2f, 0.045f);
                leafR.GetComponent<MeshRenderer>().sharedMaterial = mWood; Object.DestroyImmediate(leafR.GetComponent<Collider>());
            }
            // the warning, brushed on the wall under the ground-floor window of the next bay (3 mm off the wall)
            {
                float wx = (HuntBay - 1) * NBStreetParts.BayW + NBStreetParts.BayW * 0.5f;
                var mW = NBStreetKit.Decal("ST_WarnWindows", Tx("warn_windows.png"), Color.white, 0.1f);
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(q.GetComponent<Collider>());
                q.name = "Warn_DerazalargaQarama"; q.transform.SetParent(root, true);
                q.transform.position = blk.TransformPoint(new Vector3(wx, 1.15f, -0.003f));
                q.transform.rotation = blk.rotation;                    // the quad's face looks along -Z: out to the street
                q.transform.localScale = new Vector3(2.5f, 1.25f, 1f);
                q.GetComponent<MeshRenderer>().sharedMaterial = mW;
                q.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            {   // the entrance is dark: its porch bulb is dead (it waits where no light reaches)
                Vector3 bw = blk.TransformPoint(new Vector3(cx, 2.6f, -0.45f));
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (l.name == "PorchBulb" && Vector3.Distance(l.transform.position, bw) < 1f) l.enabled = false;
            }
            var h = root.gameObject.AddComponent<NBStreetHunter>();
            var u = MakeChaser("ZaryaHunter", gameRoot); if (u == null) return;
            h.unit = u;
            var ins = new GameObject("HunterInside").transform; ins.SetParent(root, false); ins.localPosition = new Vector3(0f, 0f, 1.2f); ins.localRotation = Quaternion.Euler(0, 180f, 0);
            var po = new GameObject("HunterPorch").transform; po.SetParent(root, false); po.localPosition = new Vector3(0f, 0f, -1.3f); po.localRotation = Quaternion.Euler(0, 180f, 0);
            h.inside = ins; h.porch = po;
            u.transform.SetPositionAndRotation(ins.position, ins.rotation);
            float doorZ = root.position.z;
            h.triggerZ = doorZ - 6f; h.safeZ = doorZ + 44f;
            var cp = new GameObject("Checkpoint_Courtyard").transform; cp.SetParent(gameRoot, false);
            cp.position = new Vector3(WalkInR - 1.4f, 0.15f, doorZ - 20f); cp.rotation = Quaternion.identity;
            h.checkpoint = cp;
            var src = root.gameObject.AddComponent<AudioSource>(); src.spatialBlend = 1f; src.minDistance = 4f; src.maxDistance = 60f; src.dopplerLevel = 0f; src.playOnAwake = false;
            h.src = src; h.creak = Pick("Ambience/nb_os_porch_door_creak_02.ogg", "Ambience/nb_os_porch_door_creak_01.ogg");
            h.sting = Pick("Scare/nb_scare_sting_03.ogg");
            Debug.Log($"NB street hunt: porch z={doorZ:0.0} trigger={h.triggerZ:0} safe={h.safeZ:0} checkpoint={cp.position}");
        }

        /// Batch check: does sampling a clip move the bones?
        public static void DebugChaserBatch()
        {
            var ch = MakeChaser("DebugChaser", null);
            var thigh = ch.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "thigh_l");
            var r0 = thigh.localRotation;
            var run = ch.clips.First(c => c.name.Contains("Run"));
            foreach (var b in AnimationUtility.GetCurveBindings(run).Take(4)) Debug.Log($"NB dbg binding path='{b.path}' prop={b.propertyName} type={b.type}");
            Debug.Log($"NB dbg legacy={run.legacy} humanMotion={run.humanMotion} root={(ch.animRoot ? ch.animRoot.name : "null")} parentOfThigh={thigh.parent.name}");
            run.SampleAnimation(ch.animRoot != null ? ch.animRoot.gameObject : ch.gameObject, 0.15f);
            Debug.Log($"NB dbg thigh rot before {r0.eulerAngles} after {thigh.localRotation.eulerAngles}");
            run.SampleAnimation(ch.gameObject, 0.3f);
            Debug.Log($"NB dbg via root after {thigh.localRotation.eulerAngles}");
            EditorApplication.Exit(0);
        }

        static void BuildChase(NBStreetEnding e, Transform gameRoot)
        {
            BuildHunter(gameRoot);
            if (blocks.Count < 3) { Debug.LogWarning("NB street chase: block 2 missing"); return; }
            var blk = blocks[2].t;
            float cx = BreachBay * NBStreetParts.BayW + NBStreetParts.BayW * 0.5f;
            var root = new GameObject("PorchBreach").transform; root.SetParent(gameRoot, false);
            // door frame: local -Z is the street, +Z goes inside; local +X runs along the facade
            root.position = blk.TransformPoint(new Vector3(cx, 0.3f, 0.22f)); root.rotation = blk.rotation;

            var mWood = NBStreetKit.MatTex("ST_PorchDoorPaint", Tx("garage_door.png"), new Vector2(0.5f, 1f), new Color(0.34f, 0.24f, 0.17f), 0.25f);
            var mWoodRaw = NBStreetKit.MatTex("ST_PorchDoorWood", null, Vector2.one, new Color(0.42f, 0.31f, 0.2f), 0.15f);
            var mGlass = NBStreetParts.mGlassClear;
            var mStair = NBStreetKit.MatTex("ST_Stairwell", null, Vector2.one, new Color(0.17f, 0.17f, 0.16f), 0.1f);
            var mLens = NBStreetKit.MatTex("ST_PorchBulbLens", null, Vector2.one, new Color(0.9f, 0.85f, 0.75f), 0.6f, null, new Color(1f, 0.74f, 0.45f) * 2.5f);

            // ---- the stairwell behind it: dark concrete, the first flight going up, one weak bulb deep inside ----
            {
                var b = new NBMeshB();
                b.Box(0, new Vector3(-1.0f, -0.05f, 0.05f), new Vector3(1.0f, 0f, 2.6f));          // floor
                b.Box(0, new Vector3(-1.0f, 2.6f, 0.05f), new Vector3(1.0f, 2.7f, 2.6f));          // ceiling
                b.Box(0, new Vector3(-1.1f, 0f, 0.05f), new Vector3(-1.0f, 2.6f, 2.6f));          // walls
                b.Box(0, new Vector3(1.0f, 0f, 0.05f), new Vector3(1.1f, 2.6f, 2.6f));
                b.Box(0, new Vector3(-1.0f, 0f, 2.6f), new Vector3(1.0f, 2.6f, 2.7f));
                for (int i = 0; i < 6; i++) b.Box(0, new Vector3(-0.05f, 0f, 1.0f + i * 0.27f), new Vector3(0.95f, 0.16f * (i + 1), 1.27f + i * 0.27f));   // steps up
                b.Box(0, new Vector3(-0.08f, 0f, 1.0f), new Vector3(-0.04f, 1.95f, 2.6f));            // the rail wall
                var go = NBStreetKit.Obj("Stairwell", root, b.Build("PorchStairwell"), new[] { mStair }, false, false, false);
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                var bl = PointLight("StairwellBulb", root, root.TransformPoint(new Vector3(0.4f, 2.4f, 2.0f)), new Color(0.78f, 0.82f, 0.9f), 0.7f, 3.2f);
                bl.gameObject.AddComponent<NBEmissiveFlicker>().enabled = false;   // (kept steady; the porch bulb is the one that dies)
            }

            // ---- the door: two leaves on hinges at the jambs; the right one cut into planks and glass ----
            var door = root.gameObject.AddComponent<NBStreetBreachDoor>();
            const float W = 0.62f, H = 2.2f, T = 0.045f;
            Transform Hinge(string n, float x) { var t = new GameObject(n).transform; t.SetParent(root, false); t.localPosition = new Vector3(x, 0.02f, 0f); return t; }
            var hl = Hinge("LeafL", -0.63f); var hr = Hinge("LeafR", 0.63f);
            door.leafL = hl; door.leafR = hr;
            GameObject Piece(string n, Transform parent, Vector3 c, Vector3 size, Material m, bool body, float mass)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.layer = 2;
                g.transform.SetParent(parent, false); g.transform.localPosition = c; g.transform.localScale = size;
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
                if (body) { var rb = g.AddComponent<Rigidbody>(); rb.mass = mass; rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.Interpolate; }
                return g;
            }
            // left leaf: solid frame (it slams the wall whole), its two glass panes fall out on the second blow
            float s = 1f;    // left leaf grows toward +X from its hinge
            Piece("StileOut", hl, new Vector3(s * 0.04f, H / 2, 0), new Vector3(0.08f, H, T), mWood, false, 0);
            Piece("StileIn", hl, new Vector3(s * (W - 0.04f), H / 2, 0), new Vector3(0.08f, H, T), mWood, false, 0);
            Piece("RailBot", hl, new Vector3(s * W / 2, 0.06f, 0), new Vector3(W, 0.12f, T), mWood, false, 0);
            Piece("RailMid", hl, new Vector3(s * W / 2, 1.0f, 0), new Vector3(W, 0.1f, T), mWood, false, 0);
            Piece("RailTop", hl, new Vector3(s * W / 2, H - 0.06f, 0), new Vector3(W, 0.12f, T), mWood, false, 0);
            Piece("PanelLow", hl, new Vector3(s * W / 2, 0.53f, 0), new Vector3(W - 0.14f, 0.84f, T * 0.6f), mWood, false, 0);
            Piece("Handle", hl, new Vector3(s * (W - 0.1f), 1.05f, -0.04f), new Vector3(0.03f, 0.18f, 0.03f), NBStreetParts.mSteelDark, false, 0);
            var glassL = new List<Rigidbody>();
            float gy0 = 1.05f, gy1 = H - 0.12f, gx0 = 0.08f, gx1 = W - 0.08f;
            for (int i = 0; i < 2; i++)
            {
                float y0 = Mathf.Lerp(gy0, gy1, i / 2f), y1 = Mathf.Lerp(gy0, gy1, (i + 1) / 2f);
                glassL.Add(Piece("GlassL" + i, hl, new Vector3(s * (gx0 + gx1) / 2, (y0 + y1) / 2, 0), new Vector3(gx1 - gx0, y1 - y0 - 0.01f, 0.006f), mGlass, true, 0.6f).GetComponent<Rigidbody>());
            }
            door.glassL = glassL.ToArray();
            // right leaf (grows toward -X): an outer frame that tumbles out whole, and the field cut into chunks
            var frame = new GameObject("FrameR"); frame.layer = 2; frame.transform.SetParent(hr, false);
            Piece("StileOut", frame.transform, new Vector3(-0.04f, H / 2, 0), new Vector3(0.08f, H, T), mWood, false, 0);
            Piece("RailTop", frame.transform, new Vector3(-W / 2, H - 0.06f, 0), new Vector3(W, 0.12f, T), mWood, false, 0);
            var frb = frame.AddComponent<Rigidbody>(); frb.mass = 9f; frb.isKinematic = true; frb.interpolation = RigidbodyInterpolation.Interpolate;
            door.tumble = frb;
            var chunks = new List<Rigidbody>();
            var rnd = new System.Random(77);
            float fx0 = -W + 0.0f, fx1 = -0.08f, fy0 = 0f, fy1 = H - 0.12f;
            // lower half: vertical planks, each broken across at a random height; upper half: glass shards
            int planks = 5;
            for (int i = 0; i < planks; i++)
            {
                float x0 = Mathf.Lerp(fx0, fx1, i / (float)planks), x1 = Mathf.Lerp(fx0, fx1, (i + 1) / (float)planks);
                float cut1 = 0.35f + (float)rnd.NextDouble() * 0.3f, cut2 = 0.75f + (float)rnd.NextDouble() * 0.2f;
                float[] ys = { fy0, cut1, cut2, 1.05f };
                for (int k = 0; k < 3; k++)
                    chunks.Add(Piece($"Plank{i}_{k}", hr, new Vector3((x0 + x1) / 2, (ys[k] + ys[k + 1]) / 2, 0), new Vector3(x1 - x0 - 0.004f, ys[k + 1] - ys[k] - 0.004f, T * 0.9f), k == 1 ? mWoodRaw : mWood, true, 1.4f).GetComponent<Rigidbody>());
            }
            chunks.Add(Piece("RailMidR", hr, new Vector3((fx0 + fx1) / 2, 1.0f, 0.001f), new Vector3(fx1 - fx0, 0.1f, T), mWood, true, 2.2f).GetComponent<Rigidbody>());
            for (int gx = 0; gx < 3; gx++)
                for (int gy = 0; gy < 3; gy++)
                {
                    float x0 = Mathf.Lerp(fx0 + 0.05f, fx1, gx / 3f), x1 = Mathf.Lerp(fx0 + 0.05f, fx1, (gx + 1) / 3f);
                    float y0 = Mathf.Lerp(1.05f, fy1, gy / 3f), y1 = Mathf.Lerp(1.05f, fy1, (gy + 1) / 3f);
                    var g = Piece($"ShardR{gx}{gy}", hr, new Vector3((x0 + x1) / 2, (y0 + y1) / 2, 0), new Vector3(x1 - x0 - 0.006f, y1 - y0 - 0.006f, 0.006f), mGlass, true, 0.3f);
                    g.transform.localRotation = Quaternion.Euler(0, 0, (float)rnd.NextDouble() * 20f - 10f);   // jagged look
                    chunks.Add(g.GetComponent<Rigidbody>());
                }
            door.chunksR = chunks.ToArray();
            Debug.Log($"NB street chase: porch door at {root.position}, {chunks.Count} chunks + frame + {glassL.Count} glass");

            // ---- the porch bulb: the facade's PorchBulb light nearest the door, and a lens we can switch off ----
            Vector3 bulbW = blk.TransformPoint(new Vector3(cx, 2.6f, -0.45f));
            Light near = null; float nd = 1f;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (l.name == "PorchBulb") { float d = Vector3.Distance(l.transform.position, bulbW); if (d < nd) { nd = d; near = l; } }
            door.bulb = near;
            var lens = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(lens.GetComponent<Collider>());
            lens.name = "PorchBulbLens"; lens.transform.SetParent(root, true); lens.transform.position = bulbW + Vector3.up * 0.15f;
            lens.transform.rotation = root.rotation; lens.transform.localScale = new Vector3(0.19f, 0.21f, 0.19f);
            lens.GetComponent<MeshRenderer>().sharedMaterial = mLens; door.bulbLens = lens.GetComponent<MeshRenderer>();

            // ---- particles: dust, glass, splinters out of the frame; sparks from the bulb ----
            var mDust = NBStreetKit.Unlit("ST_P_Dust", Tx("mote.png"), new Color(0.55f, 0.52f, 0.48f, 0.55f), false);
            var mGlassP = NBStreetKit.Unlit("ST_P_Glass", Tx("mote.png"), new Color(0.75f, 0.85f, 0.9f, 0.8f), true);
            var mSpl = NBStreetKit.Unlit("ST_P_Splinter", Tx("mote.png"), new Color(0.3f, 0.22f, 0.14f, 0.95f), false);
            var mSpark = NBStreetKit.Unlit("ST_P_Spark", Tx("mote.png"), new Color(1f, 0.7f, 0.35f, 1f), true);
            ParticleSystem Burst(string n, Vector3 lp, Material m, float life, Vector2 size, Vector2 speed, float gravity, float cone, Color c)
            {
                var ps = Particles(n, root, root.TransformPoint(lp), m, 400, 0f, life, size, c);
                ps.transform.rotation = root.rotation * Quaternion.Euler(0, 180f, 0);      // +Z of the emitter points at the street
                var main = ps.main; main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y); main.gravityModifier = gravity; main.loop = false;
                var em = ps.emission; em.rateOverTime = 0f;
                var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = cone; sh.radius = 0.5f;
                return ps;
            }
            door.dust = Burst("BreachDust", new Vector3(0, 1.1f, -0.1f), mDust, 2.6f, new Vector2(0.35f, 0.9f), new Vector2(0.4f, 2.2f), -0.02f, 55f, new Color(0.5f, 0.48f, 0.45f, 0.5f));
            Noise(door.dust, 0.4f, 0.5f);
            door.glass = Burst("BreachGlass", new Vector3(0, 1.5f, -0.05f), mGlassP, 1.4f, new Vector2(0.015f, 0.04f), new Vector2(1.5f, 4.5f), 1.2f, 35f, new Color(0.8f, 0.88f, 0.95f, 0.9f));
            door.splinters = Burst("BreachSplinters", new Vector3(0, 0.8f, -0.05f), mSpl, 1.6f, new Vector2(0.02f, 0.06f), new Vector2(2f, 5.5f), 1.0f, 30f, new Color(0.32f, 0.23f, 0.15f, 1f));
            door.sparks = Burst("BulbSparks", root.InverseTransformPoint(bulbW), mSpark, 0.7f, new Vector2(0.02f, 0.05f), new Vector2(1.5f, 4f), 1.4f, 70f, new Color(1f, 0.75f, 0.4f, 1f));
            door.sparks.transform.rotation = Quaternion.Euler(90f, 0, 0);       // sparks spray down

            var src = root.gameObject.AddComponent<AudioSource>(); src.spatialBlend = 1f; src.minDistance = 5f; src.maxDistance = 90f; src.dopplerLevel = 0f; src.playOnAwake = false;
            door.src = src;
            door.blows = PickAll("Recorded/nb_rec_metal_impact_01.ogg", "Recorded/nb_rec_impact_scare_01.ogg", "Recorded/nb_rec_metal_impact_02.ogg");
            door.glassBreak = Pick("Ambience/nb_os_glass_shatter_far.ogg");
            door.hingeShear = Pick("Recorded/nb_rec_metal_screech_01.ogg");
            door.wallSlam = Pick("Ambience/nb_os_door_slam_far.ogg");
            door.buzz = Pick("Recorded/nb_rec_buzz_electric_01.ogg");
            door.creak = Pick("Ambience/nb_os_porch_door_creak_01.ogg");
            e.porchDoor = door;

            // ---- the chaser: the rigged ZARYA-UY, waiting just behind the door ----
            var ch = MakeChaser("ZaryaChaser", gameRoot);
            if (ch == null) return;
            var inst = ch.gameObject;
            e.chaser = ch;
            var st = new GameObject("ChaserStart").transform; st.SetParent(root, false);
            st.localPosition = new Vector3(-0.12f, 0f, 0.55f); st.localRotation = Quaternion.Euler(0, 180f, 0);
            var ex = new GameObject("ChaserExit").transform; ex.SetParent(root, false);
            ex.localPosition = new Vector3(0f, 0f, -1.35f); ex.localRotation = Quaternion.Euler(0, 180f, 0);
            e.chaserStart = st; e.chaserExit = ex;
            inst.transform.SetPositionAndRotation(st.position, st.rotation);
            e.chaseHit = Pick("Recorded/nb_rec_metal_impact_02.ogg", "Recorded/nb_rec_metal_clang_01.ogg");
            e.chaseGlass = Pick("Recorded/nb_rec_metal_clang_01.ogg");
            e.chaseMusic = Pick("Scare/nb_chase_start.ogg");
        }
    }
}
