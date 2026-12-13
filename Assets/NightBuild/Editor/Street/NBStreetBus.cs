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
            float L = 12f, W = 2.55f, fl = 0.38f, win0 = 1.02f, win1 = 2.5f, roof = 2.95f, hw = W / 2, ch = 0.16f;
            float d0 = 1.95f, d1 = 3.2f;   // door opening (local z) on the right side
            float zb = -L / 2, zf = L / 2;
            // faded off-white paint (the rusty texture read as red stripes on a bus); dirt comes from the livery and fog
            var mBody = NBStreetKit.MatTex("ST_BusPaint", null, Vector2.one, new Color(0.6f, 0.62f, 0.6f), 0.42f);
            var mGlass = NBStreetParts.mGlassClear;
            var mSeat = NBStreetKit.MatTex("ST_BusSeat", null, Vector2.one, new Color(0.12f, 0.16f, 0.22f), 0.25f);
            var mPole = NBStreetKit.MatTex("ST_BusPole", null, Vector2.one, new Color(0.55f, 0.45f, 0.08f), 0.5f);
            var mFloor = NBStreetKit.MatTex("ST_BusFloor", null, Vector2.one, new Color(0.15f, 0.15f, 0.15f), 0.3f);
            var mLamp = NBStreetKit.MatTex("ST_BusLamp", null, Vector2.one, new Color(0.6f, 0.65f, 0.7f), 0.5f, null, new Color(0.85f, 0.95f, 1f) * 0.01f);
            var mDisp = NBStreetKit.MatTex("ST_BusDisplay", Tx("bus_salom.png"), Vector2.one, new Color(0.02f, 0.02f, 0.02f), 0.6f, null, Color.white * 2.2f, Tx("bus_salom.png"));
            var mHead = NBStreetKit.MatTex("ST_BusHead", null, Vector2.one, new Color(0.5f, 0.5f, 0.5f), 0.8f, null, new Color(1f, 0.95f, 0.85f) * 3f);
            var mTrim = NBStreetKit.MatTex("ST_BusTrim", null, Vector2.one, new Color(0.05f, 0.05f, 0.055f), 0.35f);
            var mLivery = NBStreetKit.MatTex("ST_BusLivery", Tx("bus_side.png"), Vector2.one, new Color(0.85f, 0.85f, 0.85f), 0.3f);
            var mFace = NBStreetKit.MatTex("ST_BusFace", null, Vector2.one, new Color(0.03f, 0.05f, 0.06f), 0.8f, null, new Color(0.45f, 0.8f, 1f) * 1.2f);
            var mTyre = NBStreetKit.MatTex("ST_Tyre", null, Vector2.one, new Color(0.04f, 0.04f, 0.04f), 0.2f);
            var mCrack = NBStreetKit.Decal("ST_GlassCrack", Tx("glass_crack.png"), new Color(0.85f, 0.88f, 0.9f, 1f), 0.6f);

            var b = new NBMeshB();
            // ---- shell (0) ----
            b.Box(0, new Vector3(-hw, 0.28f, zb + 0.3f), new Vector3(hw, fl, zf - 0.3f), 1f, true);                          // underframe
            b.Box(0, new Vector3(-hw, fl, zb + ch), new Vector3(-hw + 0.06f, win0, zf - ch), 1f);                             // left lower
            b.Box(0, new Vector3(hw - 0.06f, fl, zb + ch), new Vector3(hw, win0, d0), 1f);                                    // right lower (rear of door)
            b.Box(0, new Vector3(hw - 0.06f, fl, d1), new Vector3(hw, win0, zf - ch), 1f);                                    // right lower (front of door)
            b.Box(0, new Vector3(-hw, win1, zb + ch), new Vector3(hw, roof - ch, zf - ch), 1f);                              // roof band (sides)
            b.Box(0, new Vector3(-hw + ch, roof - ch, zb + ch), new Vector3(hw - ch, roof, zf - ch), 1f);                     // roof top
            // rounded roof edges: two 45° chamfer strips along the length
            b.Quad(0, new Vector3(hw, roof - ch, zf - ch), new Vector3(hw, roof - ch, zb + ch), new Vector3(hw - ch, roof, zb + ch), new Vector3(hw - ch, roof, zf - ch), 1f);
            b.Quad(0, new Vector3(-hw, roof - ch, zb + ch), new Vector3(-hw, roof - ch, zf - ch), new Vector3(-hw + ch, roof, zf - ch), new Vector3(-hw + ch, roof, zb + ch), 1f);
            // rounded vertical corners (front and rear): chamfers
            foreach (float sz in new[] { 1f, -1f })
                foreach (float sx in new[] { 1f, -1f })
                {
                    float z = sz > 0 ? zf : zb;
                    Vector3 a = new Vector3(sx * hw, 0.3f, z - sz * ch), c = new Vector3(sx * (hw - ch), 0.3f, z);
                    Vector3 a2 = new Vector3(a.x, roof - ch, a.z), c2 = new Vector3(c.x, roof - ch, c.z);
                    if (sx * sz > 0) b.Quad(0, a, c, c2, a2, 1f); else b.Quad(0, c, a, a2, c2, 1f);
                }
            // rear wall, front lower panel (below the windscreen), roof battery pod
            b.Box(0, new Vector3(-hw + ch, 0.3f, zb), new Vector3(hw - ch, roof - ch, zb + 0.08f), 1f);
            b.Box(0, new Vector3(-hw + ch, 0.3f, zf - 0.08f), new Vector3(hw - ch, 0.98f, zf), 1f);
            b.Box(0, new Vector3(-hw + 0.35f, roof, -3.2f), new Vector3(hw - 0.35f, roof + 0.22f, 2.6f), 1f);
            b.Quad(0, new Vector3(hw - 0.35f, roof + 0.22f, 2.6f), new Vector3(-hw + 0.35f, roof + 0.22f, 2.6f), new Vector3(-hw + 0.35f, roof, 3.1f), new Vector3(hw - 0.35f, roof, 3.1f), 1f);
            // door posts, window pillars
            b.Box(0, new Vector3(hw - 0.06f, win0, d1), new Vector3(hw, win1, d1 + 0.12f), 1f);
            b.Box(0, new Vector3(hw - 0.06f, win0, d0 - 0.12f), new Vector3(hw, win1, d0), 1f);
            b.Box(0, new Vector3(hw - 0.06f, 2.32f, d0), new Vector3(hw, win1, d1), 1f);                                       // over the door
            for (float z = zb + 1.6f; z < zf - 0.8f; z += 1.6f)
            {
                b.Box(7, new Vector3(-hw - 0.005f, win0, z - 0.06f), new Vector3(-hw + 0.06f, win1, z + 0.06f), 1f);
                if (z < d0 - 0.2f || z > d1 + 0.2f) b.Box(7, new Vector3(hw - 0.06f, win0, z - 0.06f), new Vector3(hw + 0.005f, win1, z + 0.06f), 1f);
            }
            // bumpers, window rubber lines (7)
            b.Box(7, new Vector3(-hw + 0.1f, 0.3f, zf - 0.02f), new Vector3(hw - 0.1f, 0.48f, zf + 0.08f), 1f);
            b.Box(7, new Vector3(-hw + 0.1f, 0.3f, zb - 0.08f), new Vector3(hw - 0.1f, 0.48f, zb + 0.02f), 1f);
            b.Box(7, new Vector3(-hw - 0.01f, win0 - 0.03f, zb + ch), new Vector3(-hw + 0.06f, win0, zf - ch), 1f);
            b.Box(7, new Vector3(hw - 0.06f, win0 - 0.03f, zb + ch), new Vector3(hw + 0.01f, win0, d0 - 0.12f), 1f);
            b.Box(7, new Vector3(hw - 0.06f, win0 - 0.03f, d1 + 0.12f), new Vector3(hw + 0.01f, win0, zf - ch), 1f);
            // ---- livery (6): faded side bands with the city name ----
            b.Quad(6, new Vector3(-hw - 0.004f, 0.42f, zf - 0.5f), new Vector3(-hw - 0.004f, 0.42f, zb + 0.5f), new Vector3(-hw - 0.004f, 0.98f, zb + 0.5f), new Vector3(-hw - 0.004f, 0.98f, zf - 0.5f),
                new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), Vector3.left);
            b.Quad(6, new Vector3(hw + 0.004f, 0.42f, zb + 0.5f), new Vector3(hw + 0.004f, 0.42f, d0 - 0.15f), new Vector3(hw + 0.004f, 0.98f, d0 - 0.15f), new Vector3(hw + 0.004f, 0.98f, zb + 0.5f),
                new Vector2(0, 0), new Vector2(0.95f, 0), new Vector2(0.95f, 1), new Vector2(0, 1), Vector3.right);
            // ---- glazing (1): both sides, raked windscreen, rear ----
            void Glass(Vector3 a, Vector3 bb, Vector3 c, Vector3 d) { b.Quad(1, a, bb, c, d, 0.5f); b.Quad(1, bb, a, d, c, 0.5f); }
            Glass(new Vector3(-hw + 0.02f, win0, zf - ch), new Vector3(-hw + 0.02f, win0, zb + ch), new Vector3(-hw + 0.02f, win1, zb + ch), new Vector3(-hw + 0.02f, win1, zf - ch));
            Glass(new Vector3(hw - 0.02f, win0, zb + ch), new Vector3(hw - 0.02f, win0, d0 - 0.12f), new Vector3(hw - 0.02f, win1, d0 - 0.12f), new Vector3(hw - 0.02f, win1, zb + ch));
            Glass(new Vector3(hw - 0.02f, win0, d1 + 0.12f), new Vector3(hw - 0.02f, win0, zf - ch), new Vector3(hw - 0.02f, win1, zf - ch), new Vector3(hw - 0.02f, win1, d1 + 0.12f));
            Glass(new Vector3(hw - ch, 0.98f, zf - 0.02f), new Vector3(-hw + ch, 0.98f, zf - 0.02f), new Vector3(-hw + ch, roof - 0.05f, zf - 0.32f), new Vector3(hw - ch, roof - 0.05f, zf - 0.32f));
            Glass(new Vector3(-hw + ch, 1.2f, zb - 0.01f), new Vector3(hw - ch, 1.2f, zb - 0.01f), new Vector3(hw - ch, 2.4f, zb - 0.01f), new Vector3(-hw + ch, 2.4f, zb - 0.01f));
            b.Box(0, new Vector3(-hw + ch, roof - 0.05f, zf - 0.34f), new Vector3(hw - ch, roof, zf - ch), 1f);           // windscreen header
            // ---- interior: floor (2), seats (3), poles + rails (4), ceiling lamps (5) ----
            b.Box(2, new Vector3(-hw + 0.06f, fl, zb + 0.08f), new Vector3(hw - 0.06f, fl + 0.02f, zf - 0.08f), 1f);
            b.Box(2, new Vector3(hw - 0.75f, 0.26f, d0), new Vector3(hw - 0.06f, fl, d1), 1f);                              // door step well
            var rows = new List<float>();
            for (float z = zb + 0.8f; z < zf - 1.8f; z += 0.85f) rows.Add(z);
            foreach (float z in rows)
            {
                void Seat(float x0, float x1)
                {
                    b.Box(3, new Vector3(x0, fl + 0.42f, z - 0.22f), new Vector3(x1, fl + 0.5f, z + 0.22f), 1f, true);
                    b.Box(3, new Vector3(x0, fl + 0.5f, z - 0.27f), new Vector3(x1, fl + 1.2f, z - 0.2f), 1f);
                    b.Box(7, new Vector3((x0 + x1) / 2 - 0.04f, fl, z - 0.05f), new Vector3((x0 + x1) / 2 + 0.04f, fl + 0.42f, z + 0.05f), 1f);
                    b.Tube(4, new Vector3(x0 + 0.02f, fl + 1.2f, z - 0.24f), new Vector3(x1 - 0.02f, fl + 1.2f, z - 0.24f), 0.018f, 0.018f, 6);   // grab bar on the back
                }
                Seat(-hw + 0.12f, -hw + 0.95f);
                if (z < d0 - 0.6f) { Seat(hw - 0.95f, hw - 0.12f); b.Tube(4, new Vector3(hw - 1.0f, fl, z + 0.2f), new Vector3(hw - 1.0f, 2.45f, z + 0.2f), 0.02f, 0.02f, 6); }
            }
            foreach (float z in new[] { -3.5f, -1.0f, 1.65f, 3.6f }) b.Tube(4, new Vector3(0.12f, fl, z), new Vector3(0.12f, 2.45f, z), 0.02f, 0.02f, 6);
            b.Tube(4, new Vector3(hw - 0.5f, fl + 0.1f, d0 + 0.08f), new Vector3(hw - 0.5f, 2.3f, d0 + 0.08f), 0.022f, 0.022f, 6);    // the door pole you grab
            b.Tube(4, new Vector3(hw - 0.5f, fl + 0.1f, d1 - 0.08f), new Vector3(hw - 0.5f, 2.3f, d1 - 0.08f), 0.022f, 0.022f, 6);
            foreach (float x in new[] { -0.45f, 0.62f }) b.Tube(4, new Vector3(x, 2.25f, zb + 0.5f), new Vector3(x, 2.25f, zf - 0.8f), 0.016f, 0.016f, 6);
            b.Box(5, new Vector3(-0.25f, 2.43f, zb + 0.6f), new Vector3(0.25f, 2.45f, zf - 0.8f), 1f);
            b.Box(7, new Vector3(-hw + 0.06f, 2.45f, zb + 0.1f), new Vector3(hw - 0.06f, 2.5f, zf - 0.1f), 1f);           // ceiling
            // an empty driver console (there is no driver): a low dark desk with a dim screen
            b.Box(7, new Vector3(-hw + 0.15f, fl, zf - 1.3f), new Vector3(-0.1f, 1.0f, zf - 0.35f), 1f);
            // headlights (8)
            b.Box(8, new Vector3(-0.98f, 0.6f, zf - 0.01f), new Vector3(-0.58f, 0.74f, zf + 0.012f), 1f);
            b.Box(8, new Vector3(0.58f, 0.6f, zf - 0.01f), new Vector3(0.98f, 0.74f, zf + 0.012f), 1f);
            b.Box(8, new Vector3(-hw + ch, 2.62f, zb - 0.012f), new Vector3(-hw + ch + 0.3f, 2.72f, zb + 0.01f), 1f);
            b.Box(8, new Vector3(hw - ch - 0.3f, 2.62f, zb - 0.012f), new Vector3(hw - ch, 2.72f, zb + 0.01f), 1f);
            var body = NBStreetKit.Obj("BusBody", bodyT, b.Build("DriverlessBus"), new[] { mBody, mGlass, mFloor, mSeat, mPole, mLamp, mLivery, mTrim, mHead }, false, false, true);
            body.transform.localPosition = Vector3.zero;
            s.busLamps = new[] { (Renderer)body.GetComponent<MeshRenderer>() };

            // the face: an LED bar under the windscreen with two "eye" segments (pulses when it speaks)
            var fb = new NBMeshB();
            fb.Box(0, new Vector3(-0.55f, 0.84f, zf + 0.005f), new Vector3(0.55f, 0.88f, zf + 0.02f), 1f);
            fb.Box(0, new Vector3(-0.42f, 0.9f, zf + 0.005f), new Vector3(-0.26f, 0.95f, zf + 0.02f), 1f);
            fb.Box(0, new Vector3(0.26f, 0.9f, zf + 0.005f), new Vector3(0.42f, 0.95f, zf + 0.02f), 1f);
            var face = NBStreetKit.Obj("BusFace", bodyT, fb.Build("BusFace"), new[] { mFace }, false, false, false);
            s.busFace = face.GetComponent<MeshRenderer>();

            // wheels (stay level while the body sways)
            var wb = new NBMeshB();
            foreach (var (x, z) in new[] { (-1.05f, 3.7f), (1.05f, 3.7f), (-1.05f, -3.5f), (1.05f, -3.5f) })
            {
                wb.Tube(0, new Vector3(x - 0.15f, 0.48f, z), new Vector3(x + 0.15f, 0.48f, z), 0.48f, 0.48f, 16, 1, 1, true);
                wb.Tube(0, new Vector3(x + 0.15f * Mathf.Sign(x), 0.48f, z), new Vector3(x + 0.16f * Mathf.Sign(x), 0.48f, z), 0.3f, 0.3f, 12, 1, 1, true);
            }
            NBStreetKit.Obj("BusWheels", bus, wb.Build("BusWheels"), new[] { mTyre }, false, false, true);

            // route displays (front, side) and the empty console's screen; cracked windows
            var rf = Card("RouteFront", bodyT, mDisp, 1.9f, 0.34f, Vector3.zero, 0f);
            rf.transform.localPosition = new Vector3(0, roof - 0.42f, zf - 0.3f); rf.transform.localRotation = Quaternion.Euler(-24f, 180f, 0);
            s.busDisplay = rf.GetComponent<MeshRenderer>();
            Card("RouteSide", bodyT, mDisp, 1.4f, 0.25f, Vector3.zero, 0f).transform.SetLocalPositionAndRotation(new Vector3(hw + 0.012f, win1 - 0.05f, (d0 + d1) / 2), Quaternion.Euler(0, -90f, 0));
            Card("ConsoleScreen", bodyT, mDisp, 0.42f, 0.1f, Vector3.zero, 0f).transform.SetLocalPositionAndRotation(new Vector3(-0.7f, 1.01f, zf - 0.85f), Quaternion.Euler(70f, 0f, 0));
            foreach (var (x, z, sc, yaw) in new[] { (-hw - 0.03f, -2.2f, 1.1f, 90f), (hw + 0.03f, -4.3f, 0.9f, -90f), (-hw - 0.03f, 3.4f, 0.8f, 90f) })
                Card("GlassCrack", bodyT, mCrack, sc, sc, Vector3.zero, 0f).transform.SetLocalPositionAndRotation(new Vector3(x, 1.3f, z), Quaternion.Euler(0, yaw, 0));
            foreach (var r in bus.GetComponentsInChildren<Renderer>(true)) { r.gameObject.isStatic = false; }
            foreach (var r in bus.GetComponentsInChildren<Renderer>(true)) if (r.name == "GlassCrack" || r.name.StartsWith("Route") || r.name == "ConsoleScreen") r.shadowCastingMode = ShadowCastingMode.Off;

            // doors: two glass leaves that pop out and slide along Z
            var dm = new NBMeshB(); dm.Box(0, new Vector3(-0.03f, 0f, -0.31f), new Vector3(0.03f, 2.0f, 0.31f), 1f); dm.Quad(1, new Vector3(0.035f, 0.45f, -0.25f), new Vector3(0.035f, 0.45f, 0.25f), new Vector3(0.035f, 1.9f, 0.25f), new Vector3(0.035f, 1.9f, -0.25f), 0.5f);
            dm.Box(2, new Vector3(0.03f, 0.95f, -0.2f), new Vector3(0.06f, 1.0f, 0.2f), 1f);
            var dmesh = NBStreetKit.Save(dm.Build("BusDoor"));
            Transform Leaf(string n, float z)
            {
                var g = new GameObject(n); g.transform.SetParent(bodyT, false); g.transform.localPosition = new Vector3(hw - 0.03f, fl - 0.02f, z);
                g.AddComponent<MeshFilter>().sharedMesh = dmesh; g.AddComponent<MeshRenderer>().sharedMaterials = new[] { mBody, mGlass, mTrim };
                return g.transform;
            }
            s.busDoorL = Leaf("BusDoorL", d0 + 0.31f); s.busDoorR = Leaf("BusDoorR", d1 - 0.31f);
            // lights
            var heads = new List<Light>();
            foreach (float x in new[] { -0.78f, 0.78f })
            {
                var g = new GameObject("BusHeadlight"); g.transform.SetParent(bodyT, false); g.transform.localPosition = new Vector3(x, 0.67f, zf + 0.05f);
                g.transform.localRotation = Quaternion.Euler(3f, 0, 0);
                var l = g.AddComponent<Light>(); l.type = LightType.Spot; l.spotAngle = 48f; l.innerSpotAngle = 20f; l.range = 55f; l.intensity = 80f; l.color = new Color(0.9f, 0.95f, 1f); l.enabled = false;
                heads.Add(l);
            }
            var inter = new List<Light>();
            foreach (float z in new[] { -3.2f, 0.4f, 3.6f })
            {
                var g = new GameObject("BusInterior"); g.transform.SetParent(bodyT, false); g.transform.localPosition = new Vector3(0, 2.35f, z);
                var l = g.AddComponent<Light>(); l.type = LightType.Point; l.range = 6f; l.intensity = 0f; l.color = new Color(0.78f, 0.9f, 1f); l.enabled = false;
                inter.Add(l);
            }
            s.busHead = heads.ToArray(); s.busInterior = inter.ToArray();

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
            s.busBody = bodyT;
            s.busStop = new Vector3(RoadHalf - hw - 0.35f, 0f, BusZ - (d0 + d1) / 2);
            s.busStart = s.busStop + Vector3.back * 170f;
            bus.position = s.busStop;
            s.bus = bus;
        }
    }
}
