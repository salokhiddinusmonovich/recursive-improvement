using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// Real models for the institute in place of the old primitive stand-ins (facility-props thread).
    /// Models live in Assets/NightBuild/ThirdParty/GenFacility (Blender, made by Tools/facility/*.py) and are placed with
    /// NBGen.Place; every method returns false when its asset is missing so the caller keeps the old fallback.
    public static partial class NBSceneBuilder
    {
        const string FacDir = "GenFacility";
        static Material facExtMat, facGlassOuter, facGlassInner, facGlassCracked;
        static int facWindowN;

        /// NBGen.Place (pivot kept) for a model authored by Tools/facility/*.py. Unity's FBX import of those files
        /// maps Blender (x, y, z) to Unity (x, z, y), so a Blender +Y front faces Unity +Z (seen in the first in-game
        /// check: CRT backs to the guard, windows inside out). The scripts and every yaw/offset here were written for
        /// a +Y front facing Unity -Z, so the model is turned 180° about its pivot, which gives exactly that mapping
        /// (-x, z, -y). Robot frames cut from UNIT7.fbx are round-tripped and keep UNIT7's own orientation: not here.
        static GameObject FacPlace(string file, Transform parent, Vector3 localPos, float yaw, string name)
        {
            var g = NBGen.Place(FacDir, file, parent, localPos, yaw, 0f, 0f, name, true);
            if (g != null && g.transform.childCount > 0) g.transform.GetChild(0).localRotation = Quaternion.Euler(0f, 180f, 0f);
            return g;
        }

        // ------------------------------------------------------------------ windows
        /// A Soviet double-sash window in a real opening cut into the wall, a radiator under it and the foggy city
        /// outside. `x` is the window centre along the wall, `zf` the room-side face of a wall running along x whose
        /// room lies toward -z (the InstWindowN convention). Opening: 1.5 x 1.4 m, sill at 1.1 m.
        static bool FacWindowN(Transform p, float x, float zf)
        {
            if (!NBGen.Has(FacDir, "SovietWindow")) return false;
            const float W = 1.5f, H = 1.4f, Y0 = 1.1f, T = 0.2f;
            float zc = zf + T * 0.5f;                       // wall centre plane
            var root = FacRoot(p);
            FacCutOpening(root, new Vector3(x, Y0 + H * 0.5f, zc), new Vector3(W, H, T + 0.02f));
            var g = Group("Window_" + (++facWindowN), p).transform;
            g.position = new Vector3(x, 0f, zc);
            // the model: room side = Blender +Y = Unity -Z, so it needs no turn here
            var win = FacPlace("SovietWindow", g, new Vector3(0f, Y0, 0f), 0f, "SovietWindow");
            if (win == null) return false;
            FacGlassMats();
            bool cracked = facWindowN % 5 == 3;
            foreach (var r in win.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.name.StartsWith("Glass")) { r.shadowCastingMode = ShadowCastingMode.On; continue; }
                bool outer = r.name.Contains("_Out_");
                if (outer) { r.gameObject.SetActive(false); continue; }   // the single WinGlass quad below stands in for the 4 outer panes
                r.sharedMaterial = cracked && r.name.EndsWith("LR") ? facGlassCracked : facGlassInner;
                r.shadowCastingMode = ShadowCastingMode.Off; r.name = "WinPane_" + r.name.Substring(r.name.Length - 2);
            }
            // one outer pane over the whole opening, named WinGlass: the lighting pass (NBLook.Windows) finds every
            // window by it and puts a cold spot with a frame cookie outside; plain URP Lit transparent, never casts
            var glass = Prim(PrimitiveType.Quad, "WinGlass", g, new Vector3(0f, Y0 + H * 0.5f + 0.0175f, 0.062f), new Vector3(W - 0.12f, H - 0.165f, 1f), facGlassOuter, Vector3.zero, false);
            glass.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            // the city: an unlit parallax card 0.45 m outside, larger than the opening so oblique views never see past it
            var ext = Prim(PrimitiveType.Quad, "WinExterior", g, new Vector3(0f, Y0 + H * 0.5f, T * 0.5f + 0.45f), new Vector3(3.6f, 3.0f, 1f), FacExteriorMat(), Vector3.zero, false);
            var er = ext.GetComponent<Renderer>(); er.shadowCastingMode = ShadowCastingMode.Off; er.receiveShadows = false;
            ext.layer = 2;   // Ignore Raycast: no collider, casts nothing, and stays out of any light/raycast probe through the opening
            var mpb = new MaterialPropertyBlock(); mpb.SetFloat("_Seed", facWindowN * 1.37f); er.SetPropertyBlock(mpb);
            // cast-iron radiator under the window, back 0 at the wall's room face
            FacPlace("Radiator_MS140", g, new Vector3(0.1f, 0.09f, -T * 0.5f), 0f, "Radiator");
            return true;
        }

        // ------------------------------------------------------------------ security post CCTV monitors
        /// A steel-cased CCTV monitor standing at `basePos` (bottom centre), screen facing -x. Its curved CRT face is
        /// renamed CCTVScreen_n so NBInstGame.SetupCctv puts camera n's feed (NightBuild/CCTV shader) on it.
        static bool FacCCTVMonitor(Transform p, Vector3 basePos, int n, Material screenMat)
        {
            if (!NBGen.Has(FacDir, "CRTMonitor")) return false;
            var m = FacPlace("CRTMonitor", p, basePos, 90f, "CCTVMonitor_" + n);
            if (m == null) return false;
            foreach (var r in m.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name.StartsWith("CCTVScreen")) { r.name = "CCTVScreen_" + n; r.sharedMaterial = screenMat; r.shadowCastingMode = ShadowCastingMode.Off; }
            }
            var bc = m.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.19f, 0.07f); bc.size = new Vector3(0.44f, 0.38f, 0.46f);   // root space, before the yaw
            return true;
        }

        // ------------------------------------------------------------------ server hall cables
        /// Cable bundles in the 4 ceiling trays with drops into the racks, feed cables from rack row 3 sagging to the
        /// floor, and UNIT-7's nest of piled loops around its core (authored in institute world space, so at the origin).
        static bool FacServerCables(Transform nest)
        {
            if (!NBGen.Has(FacDir, "ServerCables")) return false;
            var c = FacPlace("ServerCables", nest, Vector3.zero, 0f, "ServerCables");
            if (c == null) return false;
            c.transform.position = Vector3.zero;   // world-space model
            foreach (var r in c.GetComponentsInChildren<MeshRenderer>(true)) r.shadowCastingMode = ShadowCastingMode.On;
            return true;
        }

        // ------------------------------------------------------------------ assembly hall
        static Material facRobotMat;
        static int facRobotN;

        /// UNIT-7's own material, so the half-built frames read as the same machine
        static void FacRobotMaterial(GameObject g)
        {
            if (facRobotMat == null) facRobotMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/NightBuild/ThirdParty/UNIT7/Materials/UNIT7_Atlas_Albedo.mat");
            if (facRobotMat == null) return;
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true)) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = facRobotMat; r.sharedMaterials = ms; }
        }

        /// 10 m belt conveyor from x0 to x1 along x at z
        static bool FacConveyor(Transform p, string name, float x0, float x1, float z)
        {
            if (!NBGen.Has(FacDir, "BeltConveyor10")) return false;
            var c = FacPlace("BeltConveyor10", p, new Vector3((x0 + x1) * 0.5f, 0f, z), 0f, name);
            if (c == null) return false;
            float len = x1 - x0;
            if (Mathf.Abs(len - 10f) > 0.05f) c.transform.localScale = new Vector3(len / 10f, 1f, 1f);
            var bc = c.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.5f, 0f); bc.size = new Vector3(10f, 1f, 0.9f);
            return true;
        }

        /// what lies on a belt: a half-built frame on its back, plus boxes and crates of parts
        static void FacBeltLoad(Transform p, float x0, float x1, float z, System.Random rnd, int line)
        {
            const float top = 0.86f;
            string frame = line % 2 == 0 ? "RobotFrame_NoShins" : "RobotFrame_Torso";
            float fx = Mathf.Lerp(x0, x1, 0.3f + 0.4f * (float)rnd.NextDouble());
            var f = NBGen.Place(FacDir, frame, p, new Vector3(fx, top, z), 0f, 0f, 0f, "BeltFrame_" + line);
            if (f != null)
            {
                FacRobotMaterial(f);
                // lay it on its back along the belt: pitch -90, head toward +x
                var m = f.transform.GetChild(0);
                m.localRotation = Quaternion.Euler(-90f, 90f, 0f) * m.localRotation;
                var b = NBPolyHaven.LocalBounds(f.transform, m.gameObject);
                m.localPosition -= new Vector3(b.center.x, b.min.y - 0.003f, b.center.z);
            }
            // small loads: cardboard boxes and plastic crates, never overlapping the frame
            float x = x0 + 0.6f;
            while (x < x1 - 0.5f)
            {
                if (Mathf.Abs(x - fx) > 1.2f && rnd.NextDouble() < 0.45)
                {
                    bool crate = rnd.NextDouble() < 0.4;
                    NBPolyHaven.Place(crate ? "plastic_crate_01" : "cardboard_box_01", p, new Vector3(x, top + 0.003f, z + (float)(rnd.NextDouble() - 0.5) * 0.2f),
                        (float)rnd.NextDouble() * 40f - 20f, crate ? 0.28f : 0.3f + (float)rnd.NextDouble() * 0.15f);
                }
                x += 0.9f + (float)rnd.NextDouble() * 0.8f;
            }
        }

        /// half-built frame hanging from an electric hoist under the nearest ceiling truss (trusses at x 13.5 + 4.5 i, bottom y 7.45)
        static bool FacHangingFrame(Transform p, float x, float z, float yaw)
        {
            if (!NBGen.Has(FacDir, "HoistBlock")) return false;
            float tx = 13.5f + Mathf.Round((x - 13.5f) / 4.5f) * 4.5f;
            const float trussBottom = 7.45f, hookY = 3.3f;
            var g = InstG("HangingFrame_" + (++facRobotN), p, new Vector3(tx, 0f, z), yaw);
            // trolley clamp on the truss, wire rope down to the block
            var hb = FacPlace("HoistBlock", g, new Vector3(0f, hookY + 0.40f, 0f), 0f, "Hoist");
            if (hb == null) return false;
            foreach (var t in hb.GetComponentsInChildren<Transform>(true))   // the rope is 1 m tall from the block's top: stretch it to the truss
                if (t.name == "HoistRope") t.localScale = new Vector3(1f, trussBottom - 0.08f - (hookY + 0.40f), 1f);
            Box("TrolleyClamp", g, new Vector3(0f, trussBottom - 0.04f, 0f), new Vector3(0.18f, 0.08f, 0.3f), instDarkMetal, false);
            string frame = facRobotN % 2 == 0 ? "RobotFrame_Headless" : "RobotFrame_OneArm";
            var f = NBGen.Place(FacDir, frame, g, Vector3.zero, 0f, 0f, 0f, "Frame");
            if (f == null) return true;
            FacRobotMaterial(f);
            float h = NBPolyHaven.LocalBounds(g, f).size.y;
            f.transform.localPosition = new Vector3(0f, hookY - 0.06f - h, 0f);   // hook through the neck ring / head loop
            var bc = f.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, h * 0.5f, 0f); bc.size = new Vector3(0.5f, h, 0.35f);
            return true;
        }

        /// assembly stand (floor jig) with a bare torso frame clamped at 1.15 m
        static bool FacStand(Transform p, Vector3 pos, float yaw)
        {
            if (!NBGen.Has(FacDir, "AssemblyStand")) return false;
            var g = InstG("AssemblyStand_" + (++facRobotN), p, pos, yaw);
            FacPlace("AssemblyStand", g, Vector3.zero, 0f, "Stand");
            var f = NBGen.Place(FacDir, "RobotFrame_Torso", g, new Vector3(0f, 1.115f, 0f), 0f, 0f, 0f, "Frame");
            if (f != null) FacRobotMaterial(f);
            var bc = g.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 1.1f, 0f); bc.size = new Vector3(0.9f, 2.2f, 0.7f);
            return true;
        }

        // ------------------------------------------------------------------ pallet racks
        static readonly float[] FacDecks = { 0.17f, 1.32f, 2.47f, 3.62f };

        /// steel pallet rack from x0 to x1 (2 m bays) centred on zc, 1 m deep, with real boxes, crates and drums;
        /// keeps a clear spot around `avoid` (the fuse on the second deck)
        static bool FacRack(Transform p, string name, float x0, float x1, float zc, System.Random rnd, Vector3 avoid)
        {
            if (!NBGen.Has(FacDir, "PalletRackBay")) return false;
            var t = Group(name, p).transform;
            int bays = Mathf.RoundToInt((x1 - x0) / 2f);
            for (int b = 0; b < bays; b++)
            {
                float bx = x0 + 2f * b;
                FacPlace("PalletRackBay", t, new Vector3(bx, 0f, zc), 180f, "Bay_" + b);
                FacCol(t, "UprightCol_" + b, new Vector3(bx, 2f, zc), new Vector3(0.1f, 4f, 1f));
                foreach (float d in FacDecks)
                {
                    FacCol(t, "DeckCol_" + b, new Vector3(bx + 1f, d - 0.06f, zc), new Vector3(1.9f, 0.12f, 1f));
                    FacFillDeck(t, bx + 0.08f, bx + 1.92f, d, zc, rnd, avoid);
                }
            }
            FacPlace("PalletRackEnd", t, new Vector3(x0 + 2f * bays, 0f, zc), 180f, "End");
            FacCol(t, "UprightCol_End", new Vector3(x0 + 2f * bays, 2f, zc), new Vector3(0.1f, 4f, 1f));
            return true;
        }

        /// Poly Haven's old_military_crate file holds TWO crates side by side (a closed one, "_a", and one with its lid
        /// flung open, "_b"); the open lid swung below the pair's bounds, which is what left every rack crate 13.6 cm up.
        /// Keep only the closed crate.
        static void FacOneCrate(GameObject m)
        {
            var kill = new List<GameObject>();
            foreach (var tr in m.GetComponentsInChildren<Transform>(true)) if (tr.name.EndsWith("_b")) kill.Add(tr.gameObject);
            foreach (var g in kill) if (g != null) Object.DestroyImmediate(g);
        }

        /// drops/raises `m` so the bottom of what is actually drawn (active, enabled renderers) is at world height y;
        /// LocalBounds also counts inactive meshes, which left some Poly Haven models hovering
        static void FacSitOnVisible(GameObject m, float y)
        {
            float lo = float.PositiveInfinity;
            foreach (var r in m.GetComponentsInChildren<MeshRenderer>(false))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!r.enabled || mf == null || mf.sharedMesh == null) continue;
                if (!mf.sharedMesh.isReadable) { lo = Mathf.Min(lo, r.bounds.min.y); continue; }
                var mx = r.transform.localToWorldMatrix; var vs = mf.sharedMesh.vertices;   // real vertices, not mesh bounds
                for (int i = 0; i < vs.Length; i++) lo = Mathf.Min(lo, mx.MultiplyPoint3x4(vs[i]).y);
            }
            if (!float.IsInfinity(lo) && Mathf.Abs(lo - y) > 0.002f) m.transform.position += new Vector3(0f, y - lo, 0f);
        }

        /// a box collider around a placed item (its own bounds), so what is stacked on it rests on something
        static void FacItemCol(GameObject m)
        {
            if (m == null || m.GetComponent<Collider>() != null) return;
            bool any = false; var b = new Bounds();
            foreach (var r in m.GetComponentsInChildren<MeshRenderer>(false))
            {
                var mf = r.GetComponent<MeshFilter>(); if (!r.enabled || mf == null || mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds; var mx = m.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var p = mx.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            if (!any) return;
            var bc = m.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size;   // only what is drawn
        }

        /// a static box collider on its own child, a sibling of the things resting on it (on the group itself every
        /// item under the group would count as resting on its own parent, and the float audit skips that)
        static void FacCol(Transform t, string n, Vector3 c, Vector3 size)
        {
            var g = new GameObject(n); g.transform.SetParent(t, false); g.transform.localPosition = c;
            g.AddComponent<BoxCollider>().size = size; g.isStatic = true;
        }

        static void FacFillDeck(Transform t, float a, float b, float top, float zc, System.Random rnd, Vector3 avoid)
        {
            float clear = top < 3f ? 1.0f : 0.55f;   // under the next beam / the top deck is reachable only by a ladder
            float x = a;
            while (x < b - 0.25f)
            {
                double r = rnd.NextDouble();
                if (r < 0.22) { x += 0.35f + (float)rnd.NextDouble() * 0.4f; continue; }   // gaps: things were taken
                string slug; float h, w = 0f;
                if (top < 0.5f && r < 0.40) { slug = "Barrel_01"; h = 0.88f; }
                else if (r < 0.6) { slug = "plastic_crate_01"; h = 0.28f; }
                else { slug = "cardboard_box_01"; h = 0.3f + (float)rnd.NextDouble() * (clear - 0.45f); }
                var m = NBPolyHaven.Place(slug, t, new Vector3(x, top + 0.003f, zc), slug == "Barrel_01" ? (float)rnd.NextDouble() * 360f : 90f + (float)(rnd.NextDouble() - 0.5) * 16f, h, w);
                if (m == null) { x += 0.5f; continue; }
                if (slug == "old_military_crate") FacOneCrate(m);
                var bb = NBPolyHaven.LocalBounds(t, m);
                bool tooTall = bb.size.y > clear, tooDeep = bb.size.z > 0.98f;
                // slide so its left edge sits at x
                m.transform.localPosition += new Vector3(x - bb.min.x, 0f, (float)(rnd.NextDouble() - 0.5) * Mathf.Max(0f, 0.95f - bb.size.z) * 0.8f);
                bb = NBPolyHaven.LocalBounds(t, m);
                FacSitOnVisible(m, t.TransformPoint(0f, top + 0.002f, 0f).y);   // rest the drawn geometry on the deck
                bool hitsFuse = Mathf.Abs(top - avoid.y + 0.017f) < 0.3f && Mathf.Abs(zc - avoid.z) < 1f && bb.max.x > avoid.x - 0.25f && bb.min.x < avoid.x + 0.25f;
                if (bb.max.x > b || tooTall || tooDeep || hitsFuse) { Object.DestroyImmediate(m); x += hitsFuse ? 0.25f : 0.2f; continue; }
                // a second plastic crate stacked now and then
                FacItemCol(m);
                if (slug == "plastic_crate_01" && rnd.NextDouble() < 0.5 && bb.size.y * 2f < clear)
                    FacItemCol(NBPolyHaven.Place(slug, t, new Vector3(bb.center.x, bb.max.y + 0.002f, bb.center.z), 90f + (float)(rnd.NextDouble() - 0.5) * 10f, h));
                x = bb.max.x + 0.04f + (float)rnd.NextDouble() * 0.12f;
            }
        }

        // ------------------------------------------------------------------ lockers, fire cabinets
        /// Soviet steel clothes locker, hollow with see-through louvers (hide spot). Called inside InstLocker's group `t`
        /// (front = +z); invisible colliders keep the old hollow shape so hiding still works.
        static bool FacLocker(Transform t)
        {
            if (!NBGen.Has(FacDir, "Locker")) return false;
            var m = FacPlace("Locker", t, Vector3.zero, 180f, "LockerModel");
            if (m == null) return false;
            void C(string n, Vector3 c, Vector3 sz) { var g = new GameObject(n); g.transform.SetParent(t, false); g.transform.localPosition = c; g.AddComponent<BoxCollider>().size = sz; g.isStatic = true; }
            C("ColBack", new Vector3(0, 0.95f, -0.23f), new Vector3(0.6f, 1.9f, 0.04f));
            C("ColSideL", new Vector3(-0.28f, 0.95f, 0), new Vector3(0.04f, 1.9f, 0.5f));
            C("ColSideR", new Vector3(0.28f, 0.95f, 0), new Vector3(0.04f, 1.9f, 0.5f));
            C("ColTop", new Vector3(0, 1.88f, 0), new Vector3(0.6f, 0.04f, 0.5f));
            C("ColBottom", new Vector3(0, 0.03f, 0), new Vector3(0.6f, 0.06f, 0.5f));
            C("ColDoor", new Vector3(0, 0.96f, 0.235f), new Vector3(0.56f, 1.8f, 0.03f));
            return true;
        }

        /// red wall fire-hose cabinet ("YONG'IN KRANI"), back on the wall face at `pos` (bottom centre), facing -z rotated by yaw
        static bool FacFireCabinet(Transform p, Vector3 pos, float yaw)
        {
            if (!NBGen.Has(FacDir, "FireCabinet")) return false;
            var m = FacPlace("FireCabinet", p, pos, yaw, "FireHoseCabinet");   // not "HoseCabinet*": FloatCheck would drop a wall cabinet to the floor
            if (m == null) return false;
            var bc = m.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 0.4f, -0.11f); bc.size = new Vector3(0.6f, 0.8f, 0.22f);
            return true;
        }

        // ------------------------------------------------------------------ corridor debris
        /// Life left behind in the corridors: trash bags, boxes, crates, rusty cans, notepads and binders, kept within
        /// 0.5 m of the walls, never in a doorway, never overlapping anything (Physics.CheckBox), each resting on the floor.
        static void FacDebris(Transform root, System.Random rnd)
        {
            if (!NBPolyHaven.Has("trashbag")) return;
            var g = Group("Debris", root).transform;
            Physics.SyncTransforms();
            // corridor: x0, x1, z of the south wall face, z of the north wall face, door spans on the south / north walls
            var corridors = new (float x0, float x1, float zs, float zn, float[] gs, float[] gn)[] {
                (3.5f, 53.5f, -3.15f, -0.75f, new[] { 16f, 18.6f, 36f, 38.6f }, new[] { 8f, 10.6f, 24.2f, 25.7f, 41.4f, 44f }),
                (8.5f, 59.5f, 8.1f, 10.5f, new[] { 8f, 10.6f, 24.2f, 25.7f, 33f, 34.5f, 41.4f, 44f, 57.4f, 60f },
                    new[] { 10.4f, 11.9f, 14.4f, 15.9f, 18.4f, 19.9f, 22.4f, 23.9f, 26.4f, 27.9f, 30.4f, 31.9f, 34.4f, 35.9f, 38.4f, 39.9f }) };
            var kinds = new (string slug, float h, float w, float weight)[] {
                ("trashbag", 0.55f, 0f, 3f), ("cardboard_box_01", 0.35f, 0f, 3f), ("plastic_crate_01", 0.28f, 0f, 1.5f), ("can_rusted", 0.12f, 0f, 2f),
                ("binder_notebook", 0f, 0.3f, 1.5f), ("russian_food_cans_01", 0.09f, 0f, 1f), ("spray_paint_bottles", 0.2f, 0f, 0.8f) };
            float total = 0f; foreach (var k in kinds) total += k.weight;
            int placed = 0, rejected = 0;
            foreach (var c in corridors)
            {
                int n = Mathf.RoundToInt((c.x1 - c.x0) / 2.2f);
                for (int i = 0; i < n; i++)
                {
                    bool south = rnd.NextDouble() < 0.5;
                    float x = c.x0 + (float)rnd.NextDouble() * (c.x1 - c.x0);
                    float[] gaps = south ? c.gs : c.gn;
                    bool inDoor = false;
                    for (int k = 0; k + 1 < gaps.Length; k += 2) if (x > gaps[k] - 0.5f && x < gaps[k + 1] + 0.5f) inDoor = true;
                    if (inDoor) { rejected++; continue; }
                    float r = (float)rnd.NextDouble() * total; var kind = kinds[0];
                    foreach (var k in kinds) { if (r < k.weight) { kind = k; break; } r -= k.weight; }
                    float h = kind.h > 0f ? kind.h * (0.85f + 0.3f * (float)rnd.NextDouble()) : 0f;
                    var m = NBPolyHaven.Place(kind.slug, g, new Vector3(x, 0.002f, 0f), (float)rnd.NextDouble() * 360f, h, kind.w);
                    if (m == null) continue;
                    var b = NBPolyHaven.LocalBounds(g, m);
                    float wallZ = south ? c.zs : c.zn;
                    float z = south ? wallZ + 0.04f + b.extents.z + (float)rnd.NextDouble() * 0.3f : wallZ - 0.04f - b.extents.z - (float)rnd.NextDouble() * 0.3f;
                    m.transform.localPosition += new Vector3(0f, 0f, z - b.center.z);
                    b = NBPolyHaven.LocalBounds(g, m);
                    var center = new Vector3(b.center.x, b.center.y + 0.015f, b.center.z);
                    var half = new Vector3(b.extents.x + 0.02f, Mathf.Max(0.005f, b.extents.y - 0.01f), b.extents.z + 0.02f);
                    if (Physics.CheckBox(center, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) { Object.DestroyImmediate(m); rejected++; continue; }
                    if (b.size.y > 0.25f) { var bc = m.AddComponent<BoxCollider>(); bc.center = m.transform.InverseTransformPoint(b.center); bc.size = b.size; }
                    Physics.SyncTransforms();
                    placed++;
                }
            }
            Debug.Log($"NBFAC debris placed={placed} rejected={rejected}");
        }

        static Transform FacRoot(Transform p)
        {
            var t = p;
            while (t.parent != null && t.name != "Institute") t = t.parent;
            return t;
        }

        static Material FacExteriorMat()
        {
            if (facExtMat != null) return facExtMat;
            var sh = Shader.Find("NightBuild/WindowExterior");
            facExtMat = new Material(sh != null ? sh : NBMat.UnlitShader());
            string td = $"{NBGen.Root}/{FacDir}/Textures/";
            foreach (var (prop, file) in new[] { ("_Far", "T_WinExt_Far"), ("_Mid", "T_WinExt_Mid"), ("_Near", "T_WinExt_Near") })
            {
                string path = td + file + ".png";
                if (AssetImporter.GetAtPath(path) is TextureImporter ti)
                {
                    bool d = false;
                    if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; d = true; }
                    if (!ti.alphaIsTransparency && prop != "_Far") { ti.alphaIsTransparency = true; d = true; }
                    if (ti.mipmapEnabled == false) { ti.mipmapEnabled = true; d = true; }
                    if (ti.maxTextureSize < 4096) { ti.maxTextureSize = 4096; d = true; }   // 4K renders: Unity's 2048 default would blur the city again
                    if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; d = true; }
                    if (d) ti.SaveAndReimport();
                }
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex != null) { facExtMat.SetTexture(prop, tex); if (prop == "_Far" && sh == null) facExtMat.SetTexture("_BaseMap", tex); }
            }
            // gloomier: darker haze, the city's few lit windows and the tower's lights kept bright through it
            // the Far layer is a lit 3D city render (Tools/facility/city2.py) with its own haze: only a light drifting fog on top
            facExtMat.SetFloat("_Exposure", 1.0f); facExtMat.SetColor("_FogCol", new Color(0.11f, 0.115f, 0.13f, 1f));
            facExtMat.SetFloat("_FogAmt", 0.22f); facExtMat.SetFloat("_LitBoost", 1.0f);
            facExtMat.SetFloat("_Wave", 0f);   // the old-glass ripple made the buildings look melted
            return facExtMat = SaveMat(facExtMat, "NB_WinExterior");
        }

        static Material FacGlass(string name, string tex, float smooth, float alphaMul)
        {
            var m = new Material(Lit());
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{NBGen.Root}/{FacDir}/Textures/{tex}.png");
            if (t != null) m.SetTexture("_BaseMap", t);
            m.SetColor("_BaseColor", new Color(0.5f, 0.52f, 0.53f, alphaMul));   // dark dirt, not a bright grey veil over the city
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent"); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
            m.SetFloat("_EnvironmentReflections", 1f); m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");   // no lamp glints (salokh: no glare)
            return SaveMat(m, name);
        }

        static void FacGlassMats()
        {
            if (facGlassOuter != null) return;
            facGlassOuter = FacGlass("NB_WinGlassOuter", "T_WinGlass_Grime", 0.8f, 0.4f);
            facGlassInner = FacGlass("NB_WinGlassInner", "T_WinGlass_Grime", 0.82f, 0.22f);
            facGlassCracked = FacGlass("NB_WinGlassCracked", "T_WinGlass_Cracked", 0.8f, 0.85f);
        }

        /// Cuts an axis-aligned box hole through every wall segment (named *_lo* / *_hi* / *_Lintel*) it overlaps:
        /// each hit segment is replaced by up to four pieces around the hole, with UVs in metres at the original
        /// texel density, so the plaster and the green dado continue around the reveal.
        static readonly Dictionary<Mesh, Vector2> facCutUv = new Dictionary<Mesh, Vector2>();
        static void FacCutOpening(Transform root, Vector3 c, Vector3 size)
        {
            var hole = new Bounds(c, size);
            // posters and plates that the wall generator happened to hang where the window now is
            var near = new Bounds(c, size + new Vector3(0.1f, 0.1f, 0.3f));
            foreach (var tm in root.GetComponentsInChildren<TextMesh>(true))
            {
                if (tm == null) continue;
                var lab = tm.transform.parent; if (lab == null) continue;
                var rs = lab.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) continue;
                var lb = rs[0].bounds; foreach (var r in rs) lb.Encapsulate(r.bounds);
                if (lb.Intersects(near)) Object.DestroyImmediate(lab.gameObject);
            }
            // baked poster cards (InstSign quads, "*_Poster*") likewise
            var cards = new List<GameObject>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.name.Contains("_Poster") && r.bounds.Intersects(near)) cards.Add(r.gameObject);
            foreach (var g in cards) Object.DestroyImmediate(g);
            var hits = new List<MeshRenderer>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.name;
                if (!(n.Contains("_lo") || n.Contains("_hi") || n.Contains("_Lintel"))) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null || (mf.sharedMesh.name != "Cube" && !facCutUv.ContainsKey(mf.sharedMesh))) continue;   // a piece already cut for a neighbouring window counts too
                if (r.transform.rotation != Quaternion.identity && Quaternion.Angle(r.transform.rotation, Quaternion.identity) > 0.1f) continue;
                if (r.bounds.Intersects(hole)) hits.Add(r);
            }
            foreach (var r in hits)
            {
                var b = r.bounds; var t = r.transform; var m = r.sharedMaterial;
                bool alongX = b.size.x >= b.size.z;
                Vector2 tiling = m != null && m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
                float lenO = alongX ? b.size.x : b.size.z, hO = b.size.y;
                Vector2 uvPerM = new Vector2(tiling.x / Mathf.Max(lenO, 0.01f), tiling.y / Mathf.Max(hO, 0.01f));
                var pmf = r.GetComponent<MeshFilter>();
                if (facCutUv.TryGetValue(pmf.sharedMesh, out var keep)) uvPerM = keep;   // keep the original wall's texel density
                float a0 = alongX ? b.min.x : b.min.z, a1 = alongX ? b.max.x : b.max.z;
                float h0 = alongX ? hole.min.x : hole.min.z, h1 = alongX ? hole.max.x : hole.max.z;
                var pieces = new List<(float a, float b, float y0, float y1)>();
                if (h0 > a0 + 0.005f) pieces.Add((a0, Mathf.Min(h0, a1), b.min.y, b.max.y));
                if (h1 < a1 - 0.005f) pieces.Add((Mathf.Max(h1, a0), a1, b.min.y, b.max.y));
                float ma = Mathf.Max(a0, h0), mb = Mathf.Min(a1, h1);
                if (mb > ma)
                {
                    if (hole.min.y > b.min.y + 0.005f) pieces.Add((ma, mb, b.min.y, Mathf.Min(hole.min.y, b.max.y)));
                    if (hole.max.y < b.max.y - 0.005f) pieces.Add((ma, mb, Mathf.Max(hole.max.y, b.min.y), b.max.y));
                }
                int k = 0;
                foreach (var pc in pieces)
                {
                    if (pc.b - pc.a < 0.004f || pc.y1 - pc.y0 < 0.004f) continue;
                    Vector3 mn = alongX ? new Vector3(pc.a, pc.y0, b.min.z) : new Vector3(b.min.x, pc.y0, pc.a);
                    Vector3 mx = alongX ? new Vector3(pc.b, pc.y1, b.max.z) : new Vector3(b.max.x, pc.y1, pc.b);
                    var go = new GameObject(r.name + "_cut" + (k++));
                    go.transform.SetParent(t.parent, false);
                    go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity; go.transform.localScale = Vector3.one;
                    var mesh = FacBoxMesh(mn - go.transform.position, mx - go.transform.position, alongX, uvPerM);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh; facCutUv[mesh] = uvPerM;
                    var nr = go.AddComponent<MeshRenderer>(); nr.sharedMaterials = r.sharedMaterials;
                    nr.shadowCastingMode = r.shadowCastingMode;
                    var bc = go.AddComponent<BoxCollider>(); bc.center = (mn + mx) * 0.5f; bc.size = mx - mn;
                    go.isStatic = true;
                }
                Object.DestroyImmediate(r.gameObject);
            }
        }

        static Mesh FacBoxMesh(Vector3 mn, Vector3 mx, bool alongX, Vector2 uvPerM)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Face(Vector3 o, Vector3 du, Vector3 dv, Vector3 nrm)
            {
                int s = v.Count;
                Vector3[] q = { o, o + du, o + du + dv, o + dv };
                foreach (var pnt in q)
                {
                    v.Add(pnt); n.Add(nrm);
                    float along = alongX ? pnt.x : pnt.z, depth = alongX ? pnt.z : pnt.x;
                    // faces along the wall use (along, y); the reveal/end faces use (depth, y); top/bottom (along, depth)
                    Vector2 w = Mathf.Abs(nrm.y) > 0.5f ? new Vector2(along, depth) : (Mathf.Abs(alongX ? nrm.z : nrm.x) > 0.5f ? new Vector2(along, pnt.y) : new Vector2(depth, pnt.y));
                    uv.Add(Vector2.Scale(w, uvPerM));
                }
                // winding so the face points along nrm
                if (Vector3.Dot(Vector3.Cross(du, dv), nrm) > 0) tri.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
                else tri.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            Vector3 d = mx - mn;
            Face(mn, new Vector3(d.x, 0, 0), new Vector3(0, d.y, 0), Vector3.back);
            Face(new Vector3(mn.x, mn.y, mx.z), new Vector3(d.x, 0, 0), new Vector3(0, d.y, 0), Vector3.forward);
            Face(mn, new Vector3(0, 0, d.z), new Vector3(0, d.y, 0), Vector3.left);
            Face(new Vector3(mx.x, mn.y, mn.z), new Vector3(0, 0, d.z), new Vector3(0, d.y, 0), Vector3.right);
            Face(mn, new Vector3(d.x, 0, 0), new Vector3(0, 0, d.z), Vector3.down);
            Face(new Vector3(mn.x, mx.y, mn.z), new Vector3(d.x, 0, 0), new Vector3(0, 0, d.z), Vector3.up);
            var mesh = new Mesh { name = "FacWallCut" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
