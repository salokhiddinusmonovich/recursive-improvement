using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// The 2040 driverless electric city bus (original, unbranded): a rounded low-floor body with a big raked windscreen,
    /// a roof battery pod, a front LED "face" bar that pulses when it speaks, "> SALOM" route displays, a faded
    /// Tashkent livery, a few cracked windows; inside: seats, yellow poles, handrails, cold ceiling lamps.
    /// Structure: DriverlessBus (moves) → Body (sways, kneels) + Wheels. Door on the right (+X), front is +Z.
    public static partial class NBStreetBuilder
    {
        static void BuildBus(Transform root, Story s)
        {
            var bus = new GameObject("DriverlessBus").transform; bus.SetParent(root, false);
            var bodyT = new GameObject("Body").transform; bodyT.SetParent(bus, false);
            float L = 12f, W = 2.55f, fl = 0.38f, win1 = 2.5f, roof = 2.95f, hw = W / 2;
            float d0 = 1.95f, d1 = 3.2f;   // door opening (local z) on the right side
            float zb = -L / 2, zf = L / 2;
            var mGlass = NBStreetParts.mGlassClear;
            var mLamp = NBStreetKit.MatTex("ST_BusLamp", null, Vector2.one, new Color(0.6f, 0.65f, 0.7f), 0.5f, null, new Color(0.85f, 0.95f, 1f) * 0.01f);
            var mLampDead = NBStreetKit.MatTex("ST_BusLampDead", null, Vector2.one, new Color(0.18f, 0.19f, 0.2f), 0.4f);
            var mDisp = NBStreetKit.MatTex("ST_BusDisplay", Tx("bus_salom.png"), Vector2.one, new Color(0.02f, 0.02f, 0.02f), 0.6f, null, Color.white * 2.2f, Tx("bus_salom.png"));
            var mHead = NBStreetKit.MatTex("ST_BusHead", null, Vector2.one, new Color(0.5f, 0.5f, 0.5f), 0.8f, null, new Color(1f, 0.95f, 0.85f) * 3f);
            var mTail = NBStreetKit.MatTex("ST_BusTail", null, Vector2.one, new Color(0.3f, 0.02f, 0.02f), 0.7f, null, new Color(1f, 0.05f, 0.03f) * 4f);
            var mTrim = NBStreetKit.MatTex("ST_BusTrim", null, Vector2.one, new Color(0.05f, 0.05f, 0.055f), 0.35f);
            var mFace = NBStreetKit.MatTex("ST_BusFace", null, Vector2.one, new Color(0.03f, 0.05f, 0.06f), 0.8f, null, new Color(0.45f, 0.8f, 1f) * 1.2f);
            var mCrack = NBStreetKit.Decal("ST_GlassCrack", Tx("glass_crack.png"), new Color(0.85f, 0.88f, 0.9f, 1f), 0.6f);

            // ---- the model (headless Blender, Tools/street/blender/bus2040.py): shell, glass, interior, wheels ----
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehDir}/bus_2040.glb");
            if (src != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = "BusModel"; inst.transform.SetParent(bodyT, false);
                // worn, unlit cabin: grimy seats and floor, dull poles
                Retint(inst, "Bus", ("Seat", new Color(0.5f, 0.48f, 0.5f)), ("Floor", new Color(0.55f, 0.52f, 0.48f)), ("Pole", new Color(0.55f, 0.5f, 0.42f)), ("Lining", new Color(0.62f, 0.6f, 0.58f)), ("Glass", Color.white));
                // the side glass mirrored the cabin's ceiling lamp as one hard white disc ("a moon"): soften the highlight
                foreach (var gr in inst.GetComponentsInChildren<Renderer>(true))
                    foreach (var gm in gr.sharedMaterials)
                        if (gm != null && gm.name.Contains("Glass")) { if (gm.HasProperty("_Smoothness")) gm.SetFloat("_Smoothness", 0.42f); if (gm.HasProperty("_SpecularHighlights")) gm.SetFloat("_SpecularHighlights", 0f); gm.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
                var mk = inst.transform.Find("Marker_DoorFront");
                if (mk != null)
                {
                    Vector3 lp = bodyT.InverseTransformPoint(mk.position);
                    if (lp.z < 0) inst.transform.localRotation = Quaternion.Euler(0, 180f, 0);
                    lp = bodyT.InverseTransformPoint(mk.position);
                    if (lp.x < 0) inst.transform.localScale = new Vector3(-1, 1, 1);
                    Debug.Log($"NB street: bus model door/front marker at {bodyT.InverseTransformPoint(mk.position)}");
                    Object.DestroyImmediate(mk.gameObject);
                }
                CoverPoles(inst);
                var wheels = inst.transform.Find("BusWheels");
                if (wheels != null) wheels.SetParent(bus, true);   // the wheels stay level while the body sways
            }
            else Debug.LogWarning("NB street: bus_2040.glb missing");

            // ---- code-side parts: headlights, tail lights, lamp strips (some dead, one failing) ----
            var b = new NBMeshB();
            b.Box(0, new Vector3(-1.0f, 0.6f, zf - 0.01f), new Vector3(-0.6f, 0.72f, zf + 0.015f), 1f);
            b.Box(0, new Vector3(0.6f, 0.6f, zf - 0.01f), new Vector3(1.0f, 0.72f, zf + 0.015f), 1f);
            b.Box(1, new Vector3(-hw + 0.3f, 0.75f, zb - 0.015f), new Vector3(-hw + 0.5f, 1.15f, zb + 0.01f), 1f);
            b.Box(1, new Vector3(hw - 0.5f, 0.75f, zb - 0.015f), new Vector3(hw - 0.3f, 1.15f, zb + 0.01f), 1f);
            b.Box(1, new Vector3(-0.6f, roof - 0.12f, zb - 0.015f), new Vector3(0.6f, roof - 0.07f, zb + 0.01f), 1f);
            NBStreetKit.Obj("BusLights", bodyT, b.Build("BusLights"), new[] { mHead, mTail }, false, false, false);
            var lampOn = new NBMeshB(); var lampDead = new NBMeshB(); var lampBad = new NBMeshB();
            int seg = 0;
            foreach (float x in new[] { -0.55f, 0.55f })
                for (float z = zb + 0.7f; z < zf - 1.0f; z += 1.25f, seg++)
                {
                    var mb = seg == 3 || seg == 9 ? lampDead : seg == 6 ? lampBad : lampOn;
                    mb.Box(0, new Vector3(x - 0.07f, 2.515f, z), new Vector3(x + 0.07f, 2.535f, z + 1.1f), 1f);
                }
            var lamps = NBStreetKit.Obj("BusLampStrips", bodyT, lampOn.Build("BusLampStrips"), new[] { mLamp }, false, false, false);
            NBStreetKit.Obj("BusLampDead", bodyT, lampDead.Build("BusLampDead"), new[] { mLampDead }, false, false, false);
            var bad = NBStreetKit.Obj("BusLampFailing", bodyT, lampBad.Build("BusLampFailing"), new[] { NBStreetKit.MatTex("ST_BusLampBad", null, Vector2.one, new Color(0.5f, 0.55f, 0.6f), 0.5f, null, new Color(0.85f, 0.95f, 1f)) }, false, false, false);
            var fk = bad.AddComponent<NBEmissiveFlicker>(); fk.kind = NBEmissiveFlicker.Kind.Blink; fk.color = new Color(0.85f, 0.95f, 1f); fk.intensity = 1.6f;
            s.busLamps = new[] { (Renderer)lamps.GetComponent<MeshRenderer>() };

            // the face: an LED bar under the windscreen with two "eye" segments (pulses when it speaks)
            var fb = new NBMeshB();
            fb.Box(0, new Vector3(-0.55f, 0.84f, zf + 0.005f), new Vector3(0.55f, 0.875f, zf + 0.025f), 1f);
            fb.Box(0, new Vector3(-0.42f, 0.89f, zf + 0.005f), new Vector3(-0.26f, 0.94f, zf + 0.025f), 1f);
            fb.Box(0, new Vector3(0.26f, 0.89f, zf + 0.005f), new Vector3(0.42f, 0.94f, zf + 0.025f), 1f);
            var face = NBStreetKit.Obj("BusFace", bodyT, fb.Build("BusFace"), new[] { mFace }, false, false, false);
            s.busFace = face.GetComponent<MeshRenderer>();

            // route displays (front behind the windscreen top, side over the door); cracked windows
            var rf = Card("RouteFront", bodyT, mDisp, 1.7f, 0.3f, Vector3.zero, 0f);
            rf.transform.localPosition = new Vector3(0, roof - 0.4f, zf - 0.34f); rf.transform.localRotation = Quaternion.Euler(-22f, 180f, 0);
            s.busDisplay = rf.GetComponent<MeshRenderer>();
            Card("RouteSide", bodyT, mDisp, 1.1f, 0.18f, Vector3.zero, 0f).transform.SetLocalPositionAndRotation(new Vector3(hw - 0.03f, 2.4f, (d0 + d1) / 2), Quaternion.Euler(0, -90f, 0));
            foreach (var (x, z, sc, yaw) in new[] { (-hw - 0.012f, -2.2f, 1.1f, 90f), (hw + 0.012f, -4.3f, 0.9f, -90f), (-hw - 0.012f, 3.4f, 0.8f, 90f) })
                Card("GlassCrack", bodyT, mCrack, sc, sc, Vector3.zero, 0f).transform.SetLocalPositionAndRotation(new Vector3(x, 1.75f, z), Quaternion.Euler(0, yaw, 0));
            foreach (var r in bus.GetComponentsInChildren<Renderer>(true)) r.gameObject.isStatic = false;
            foreach (var r in bus.GetComponentsInChildren<Renderer>(true)) if (r.name == "GlassCrack" || r.name.StartsWith("Route") || r.name.StartsWith("BusLamp") || r.name == "BusFace") r.shadowCastingMode = ShadowCastingMode.Off;

            // doors: folding glass leaves (two panels a side), hinged at the door posts, folding inwards into the step well
            var leafMesh = new NBMeshB();
            leafMesh.Box(0, new Vector3(-0.012f, 0f, 0f), new Vector3(0.012f, 0.05f, 0.3f), 1f);          // bottom rail
            leafMesh.Box(0, new Vector3(-0.012f, 1.93f, 0f), new Vector3(0.012f, 1.98f, 0.3f), 1f);      // top rail
            leafMesh.Box(0, new Vector3(-0.012f, 0f, 0f), new Vector3(0.012f, 1.98f, 0.035f), 1f);       // hinge stile
            leafMesh.Box(0, new Vector3(-0.012f, 0f, 0.265f), new Vector3(0.012f, 1.98f, 0.3f), 1f);     // far stile
            leafMesh.Box(0, new Vector3(-0.018f, 0.98f, 0.03f), new Vector3(0.018f, 1.02f, 0.27f), 1f);  // grab bar
            leafMesh.Quad(1, new Vector3(0.004f, 0.05f, 0.035f), new Vector3(0.004f, 0.05f, 0.265f), new Vector3(0.004f, 1.93f, 0.265f), new Vector3(0.004f, 1.93f, 0.035f), 0.5f);
            leafMesh.Quad(1, new Vector3(-0.004f, 0.05f, 0.265f), new Vector3(-0.004f, 0.05f, 0.035f), new Vector3(-0.004f, 1.93f, 0.035f), new Vector3(-0.004f, 1.93f, 0.265f), 0.5f);
            var leafM = NBStreetKit.Save(leafMesh.Build("BusDoorLeaf"));
            Transform Leaf(Transform parent, string n, Vector3 lp, bool flip)
            {
                var g = new GameObject(n); g.transform.SetParent(parent, false); g.transform.localPosition = lp;
                var vis = new GameObject("Panel"); vis.transform.SetParent(g.transform, false);
                if (flip) vis.transform.localRotation = Quaternion.Euler(0, 180f, 0);
                vis.AddComponent<MeshFilter>().sharedMesh = leafM; vis.AddComponent<MeshRenderer>().sharedMaterials = new[] { mTrim, mGlass };
                return g.transform;
            }
            // rear hinge at d0 (leaves reach forward, +z), front hinge at d1 (leaves reach back, -z)
            var hr = Leaf(bodyT, "DoorHingeRear", new Vector3(hw - 0.05f, fl - 0.06f, d0 + 0.01f), false);
            Leaf(hr, "Fold", new Vector3(0, 0, 0.3f), false);
            var hf = Leaf(bodyT, "DoorHingeFront", new Vector3(hw - 0.05f, fl - 0.06f, d1 - 0.01f), true);
            Leaf(hf, "Fold", new Vector3(0, 0, -0.3f), true);
            s.busDoorL = hr; s.busDoorR = hf;
            { // a crack in the door glass, shown once it has been pounded on
                var cr = new GameObject("DoorCrack"); cr.transform.SetParent(hr, false);
                for (int side = 0; side < 2; side++)
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(q.GetComponent<Collider>());
                    q.name = "Crack" + side; q.transform.SetParent(cr.transform, false);
                    q.transform.localPosition = new Vector3(side == 0 ? 0.012f : -0.012f, 1.3f, 0.16f);
                    q.transform.localRotation = Quaternion.Euler(0, side == 0 ? -90f : 90f, 0); q.transform.localScale = new Vector3(0.36f, 0.5f, 1f);
                    q.GetComponent<MeshRenderer>().sharedMaterial = mCrack;
                }
                cr.SetActive(false); s.busDoorCrack = cr;
            }
            { // a sodium lamp sweeping past the windows while it drives
                var sw = new GameObject("StreetSweep"); sw.transform.SetParent(bus, false); sw.transform.localPosition = new Vector3(2.6f, 2.6f, 7f);
                var l = sw.AddComponent<Light>(); l.type = LightType.Point; l.range = 7f; l.intensity = 0f; l.color = new Color(1f, 0.72f, 0.42f); l.shadows = LightShadows.None; l.enabled = false;
                s.busSweep = l;
            }
            // lights
            var heads = new List<Light>();
            foreach (float x in new[] { -0.8f, 0.8f })
            {
                var g = new GameObject("BusHeadlight"); g.transform.SetParent(bodyT, false); g.transform.localPosition = new Vector3(x, 0.66f, zf + 0.05f);
                g.transform.localRotation = Quaternion.Euler(3f, 0, 0);
                var l = g.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 48f; l.innerSpotAngle = 20f; l.range = 55f; l.intensity = 80f; l.color = new Color(0.9f, 0.95f, 1f); l.enabled = false;
                heads.Add(l);
            }
            { // tail glow (always on with the headlights)
                var g = new GameObject("BusTailGlow"); g.transform.SetParent(bodyT, false); g.transform.localPosition = new Vector3(0, 1.0f, zb - 0.4f);
                var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 4f; l.intensity = 2.5f; l.color = new Color(1f, 0.1f, 0.06f);
            }
            var inter = new List<Light>();
            foreach (float z in new[] { -3.2f, 0.4f, 3.6f })
            {
                var g = new GameObject("BusInterior"); g.transform.SetParent(bodyT, false); g.transform.localPosition = new Vector3(0, 2.35f, z);
                var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 6f; l.intensity = 0f; l.color = new Color(0.78f, 0.9f, 1f); l.enabled = false;
                inter.Add(l);
            }
            s.busHead = heads.ToArray(); s.busInterior = inter.ToArray();
            var rows = new List<float>();
            for (float z = zb + 0.8f; z < zf - 1.8f; z += 0.85f) rows.Add(z);

            // ---- the boarding path and the seats ----
            Transform Pt(string n, Vector3 p, float yaw) { var t = new GameObject(n).transform; t.SetParent(bodyT, false); t.localPosition = p; t.localRotation = Quaternion.Euler(0, yaw, 0); return t; }
            float seatZ = rows[rows.Count - 1] < d0 - 0.6f ? rows[rows.Count - 1] : rows.FindLast(z => z < d0 - 0.6f);
            float behindZ = seatZ - 0.85f, seatX = hw - 0.535f;
            s.busDoorOut = Pt("DoorOutside", new Vector3(hw + 0.75f, 0f, (d0 + d1) / 2), -90f);
            s.busDoorIn = Pt("DoorInside", new Vector3(hw - 0.55f, fl + 0.02f, (d0 + d1) / 2), -90f);
            s.busAisle = Pt("Aisle", new Vector3(0.2f, fl + 0.02f, seatZ + 0.6f), 180f);
            s.busSeatPoint = Pt("SeatPoint", new Vector3(seatX, fl + 0.02f, seatZ - 0.04f), 0f);
            s.busPole = Pt("DoorPoleGrip", new Vector3(hw - 0.5f, 1.45f, d0 + 0.08f), 0f);
            s.standPoint = Pt("StandPoint", new Vector3(hw - 0.5f, fl + 0.02f, seatZ + 0.6f), 0f);
            // the unit that rides with you sits right behind; its "reflection" is mirrored across the right window
            s.robotSeat = Pt("RobotSeat", new Vector3(seatX, fl + 0.03f, behindZ - 0.13f), 0f);
            s.robotMirror = Pt("RobotMirror", new Vector3(2f * hw - seatX, fl + 0.03f, behindZ - 0.13f), 0f);
            // the window beside your seat reflects the cabin behind you (a mirror camera, see NBWindowReflection)
            {
                var sh = Shader.Find("NightBuild/WindowReflection");
                string mp = NBStreetKit.Root + "/Gen/Mats/ST_BusReflection.mat";
                var rm = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (rm == null && sh != null) { rm = new Material(sh); AssetDatabase.CreateAsset(rm, mp); }
                float z0 = seatZ - 1.45f, z1 = seatZ + 0.75f, y0 = 1.05f, y1 = 2.47f, x = hw - 0.07f;
                var qb = new NBMeshB();
                qb.Quad(0, new Vector3(x, y0, z1), new Vector3(x, y0, z0), new Vector3(x, y1, z0), new Vector3(x, y1, z1), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), Vector3.left);
                var q = NBStreetKit.Obj("WindowReflection", bodyT, qb.Build("BusWindowReflection"), new[] { rm }, false, false, false);
                q.layer = 4;
                var mr = q.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.enabled = false;
                var plane = new GameObject("ReflectionPlane"); plane.transform.SetParent(bodyT, false);
                plane.transform.localPosition = new Vector3(hw - 0.05f, 1.7f, seatZ); plane.transform.localRotation = Quaternion.Euler(0, -90f, 0);   // forward = -x, into the cabin
                var wr = plane.AddComponent<NBWindowReflection>(); wr.quad = mr; wr.strength = 0.4f; wr.enabled = false;
                s.busReflection = wr;
            }
            // a tinted glass partition between the last seat and the door (common on low-floor buses): right in front of you
            {
                float pz = d0 - 0.12f, x0 = hw - 0.98f, x1 = hw - 0.1f, y0 = fl + 0.08f, y1 = 1.34f;   // waist-high: it must not fill the seated view
                var pb = new NBMeshB();
                pb.Box(0, new Vector3(x0, y0, pz - 0.015f), new Vector3(x0 + 0.03f, y1, pz + 0.015f), 1f);
                pb.Box(0, new Vector3(x1 - 0.03f, y0, pz - 0.015f), new Vector3(x1, y1, pz + 0.015f), 1f);
                pb.Box(0, new Vector3(x0, y1 - 0.03f, pz - 0.015f), new Vector3(x1, y1, pz + 0.015f), 1f);
                pb.Box(0, new Vector3(x0, y0, pz - 0.015f), new Vector3(x1, y0 + 0.05f, pz + 0.015f), 1f);
                pb.Tube(1, new Vector3(x1 - 0.015f, y1, pz), new Vector3(x1 - 0.015f, 2.54f, pz), 0.02f, 0.02f, 8);
                pb.Quad(2, new Vector3(x1, y0, pz), new Vector3(x0, y0, pz), new Vector3(x0, y1, pz), new Vector3(x1, y1, pz), 0.5f);
                pb.Quad(2, new Vector3(x0, y0, pz), new Vector3(x1, y0, pz), new Vector3(x1, y1, pz), new Vector3(x0, y1, pz), 0.5f);
                var mPoleY = NBStreetKit.MatTex("ST_BusPole", null, Vector2.one, new Color(0.55f, 0.45f, 0.08f), 0.5f);
                var mTint = NBStreetKit.MatTex("ST_BusTintGlass", null, Vector2.one, new Color(0.34f, 0.37f, 0.38f), 0.45f);   // frosted, light
                var part = NBStreetKit.Obj("BusPartition", bodyT, pb.Build("BusPartition"), new[] { mTrim, mPoleY, mTint }, false, false, true);
                var sh = Shader.Find("NightBuild/WindowReflection");
                var rm = AssetDatabase.LoadAssetAtPath<Material>(NBStreetKit.Root + "/Gen/Mats/ST_BusReflection.mat");
                var qb = new NBMeshB();
                float zq = pz - 0.02f;
                qb.Quad(0, new Vector3(x1 - 0.03f, y0 + 0.05f, zq), new Vector3(x0 + 0.03f, y0 + 0.05f, zq), new Vector3(x0 + 0.03f, y1 - 0.03f, zq), new Vector3(x1 - 0.03f, y1 - 0.03f, zq),
                    new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), Vector3.back);
                var q = NBStreetKit.Obj("PartitionReflection", bodyT, qb.Build("BusPartitionReflection"), new[] { rm }, false, false, false);
                q.layer = 4;
                var mr = q.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.enabled = false;
                var plane = new GameObject("PartitionPlane"); plane.transform.SetParent(bodyT, false);
                plane.transform.localPosition = new Vector3((x0 + x1) / 2, 1.2f, pz - 0.01f); plane.transform.localRotation = Quaternion.Euler(0, 180f, 0);   // forward = -z, toward your seat
                var wr = plane.AddComponent<NBWindowReflection>(); wr.quad = mr; wr.strength = 0.8f; wr.enabled = false;
                s.busPartition = wr;
            }
            s.busBody = bodyT;
            s.busStop = new Vector3(RoadHalf - hw - 0.35f, 0f, BusZ + BusOvershoot - (d0 + d1) / 2);   // it brakes late: its doors stop ~11 m past the shelter
            s.busStart = s.busStop + Vector3.back * 170f;
            bus.position = s.busStop;
            s.bus = bus;
        }
    
        /// The model's grab poles come out of Blender as capsules whose ends taper to a point over a sixth of their length
        /// (spears). Sleeve each one with a uniform cylinder a hair thicker, floor to ceiling, with mounting flanges.
        /// Positions are bus2040.py's (the model's own frame, so this is parented to the model).
        static void CoverPoles(GameObject inst)
        {
            const float HW = 1.275f, FL = 0.38f, ZB = -6f, ZF = 6f, D0 = 1.95f, D1 = 3.2f;
            Material pole = null;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null && m.name.Contains("Pole")) { pole = m; break; }
            if (pole == null) pole = NBStreetKit.MatTex("ST_BusPole", null, Vector2.one, new Color(0.55f, 0.45f, 0.08f), 0.5f);
            var b = new NBMeshB();
            void Pole(Vector3 a, Vector3 c, float r, bool flanges)
            {
                b.Tube(0, a, c, r, r, 14, 1f, 1f, true);
                b.Tube(0, c, a, r, r, 14, 1f, 1f, true);          // second pass only for the bottom cap; sides overlap
                if (flanges)
                {
                    Vector3 d = (c - a).normalized;
                    b.Tube(0, a, a + d * 0.035f, r * 1.9f, r * 1.9f, 14, 1f, 1f, true);
                    b.Tube(0, c, c - d * 0.035f, r * 1.9f, r * 1.9f, 14, 1f, 1f, true);
                }
            }
            foreach (float pz in new[] { -3.5f, -1.0f, 1.65f, 3.6f }) Pole(new Vector3(0.12f, FL, pz), new Vector3(0.12f, 2.54f, pz), 0.023f, true);
            for (float z = ZB + 0.8f; z < ZF - 1.8f; z += 0.85f)
                if (z < D0 - 0.6f) Pole(new Vector3(HW - 1.0f, FL, z + 0.2f), new Vector3(HW - 1.0f, 2.54f, z + 0.2f), 0.023f, true);
            foreach (float pz in new[] { D0 + 0.08f, D1 - 0.08f })
            {
                Pole(new Vector3(HW - 0.5f, FL + 0.1f, pz), new Vector3(HW - 0.5f, 2.3f, pz), 0.025f, true);
                Pole(new Vector3(HW - 0.5f, 2.3f, pz), new Vector3(HW - 0.2f, 2.42f, pz), 0.023f, false);
            }
            foreach (float x in new[] { -0.45f, 0.62f }) Pole(new Vector3(x, 2.28f, ZB + 0.5f), new Vector3(x, 2.28f, ZF - 0.8f), 0.019f, false);
            var go = NBStreetKit.Obj("BusPoles", inst.transform, b.Build("BusPoles"), new[] { pole }, false, false, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        }
}
}
