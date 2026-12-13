using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightBuild.EditorTools
{
    /// Round 3: the story set pieces, lore, life/motion, Tashkent 2040 landmarks and street tech, the driverless bus,
    /// the CCTV epilogue. Everything here is generated (no downloaded models), license-free.
    public static partial class NBStreetBuilder
    {
        public class Story
        {
            public Transform spawn, doorL, doorR, fingers, gate, horn, crashWindow, phone, carRobotMark, seat;
            public ParticleSystem doorDust, glassBurst;
            public GameObject windowIntact, windowBroken, windowLit, windowDark;
            public Light[] carLights; public Renderer[] carLenses;
            public Transform[] geigerSpots;
            // bus
            public Transform bus, busDoorL, busDoorR, standPoint, robotSeat, robotMirror;
            public Transform busBody, busSeatPoint, busDoorOut, busDoorIn, busAisle, busPole; public Renderer busFace, busDisplay;
            public Vector3 busStart, busStop;
            public GameObject busDoorCrack; public Light busSweep;
            public Light[] busHead, busInterior; public Renderer[] busLamps; public NBWindowReflection busReflection, busPartition;
            // epilogue
            public Camera cctv; public Volume cctvVol; public List<GameObject> windowRobots = new List<GameObject>();
        }

        static Texture2D Tx(string f) => AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/" + f);

        /// A flat card, pivot at its bottom centre, front facing local -Z, texture reading left-to-right from the front.
        static GameObject Card(string name, Transform parent, Material m, float w, float h, Vector3 pos, float yaw, bool collider = false)
        {
            var b = new NBMeshB();
            b.Quad(0, new Vector3(w / 2, 0, 0), new Vector3(-w / 2, 0, 0), new Vector3(-w / 2, h, 0), new Vector3(w / 2, h, 0),
                new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), Vector3.back);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { m }, collider, true, false);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        static GameObject Mesh1(string name, Transform parent, NBMeshB b, Material[] mats, bool collider = false, bool isStatic = true)
        {
            return NBStreetKit.Obj(name, parent, b.Build(name), mats, collider, isStatic, true);
        }

        static Material farCache;
        static Material FarMat(string name, Color c, float hazeTop, float hazeMin = 0.2f)
        {
            string p = NBStreetKit.Root + "/ST_Far_" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(p) != null) AssetDatabase.DeleteAsset(p);
            var sh = Shader.Find("NightBuild/FarSilhouette");
            var m = new Material(sh != null ? sh : Shader.Find("Universal Render Pipeline/Unlit")) { name = "ST_Far_" + name };
            m.SetColor("_Color", c); m.SetColor("_Haze", FogColor); m.SetFloat("_HazeTop", hazeTop); m.SetFloat("_HazeMin", hazeMin);
            if (sh == null) m.SetColor("_BaseColor", c);
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        static ParticleSystem Particles(string name, Transform parent, Vector3 pos, Material mat, int max, float rate, float life, Vector2 size, Color col)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.startLifetime = life; main.startSpeed = 0f; main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.maxParticles = max; main.simulationSpace = ParticleSystemSimulationSpace.World; main.startColor = col; main.playOnAwake = true;
            var em = ps.emission; em.rateOverTime = rate;
            var col2 = ps.colorOverLifetime; col2.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col2.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        static void Vel(ParticleSystem ps, Vector3 lo, Vector3 hi)
        {
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(lo.x, hi.x); v.y = new ParticleSystem.MinMaxCurve(lo.y, hi.y); v.z = new ParticleSystem.MinMaxCurve(lo.z, hi.z);
        }

        static void Noise(ParticleSystem ps, float strength, float freq)
        {
            var n = ps.noise; n.enabled = true; n.strength = strength; n.frequency = freq; n.scrollSpeed = 0.2f;
        }

        // ======================================================================================
        static Story BuildStory(Transform world, Transform props, Transform fx, List<NBStreetLamp> lamps)
        {
            var s = new Story();
            var root = NBStreetKit.Group("Story", world).transform;
            var mRust = NBStreetParts.mRustRed; var mDark = NBStreetParts.mSteelDark;
            var mMote = NBStreetKit.Unlit("ST_P_Mote", Tx("mote.png"), new Color(0.75f, 0.74f, 0.7f, 0.5f), false);
            var mMoteAdd = NBStreetKit.Unlit("ST_P_MoteAdd", Tx("mote.png"), new Color(1f, 0.75f, 0.45f, 0.6f), true);
            var mDust = NBStreetKit.Unlit("ST_P_Dust", Tx("mote.png"), new Color(0.55f, 0.52f, 0.48f, 0.55f), false);
            var mLeafP = NBStreetKit.Unlit("ST_P_Leaf", Tx("mote.png"), new Color(0.22f, 0.17f, 0.1f, 0.85f), false);
            var mGlassP = NBStreetKit.Unlit("ST_P_Glass", Tx("mote.png"), new Color(0.75f, 0.85f, 0.9f, 0.8f), true);

            // ---------------- 0. the facility hall behind the yard, its big doors, the dock ----------------
            {
                var f = NBStreetKit.Group("FacilityDoors", root).transform;
                float zf = -20.4f;     // the facade plane
                var hall = new NBMeshB();
                hall.Box(0, new Vector3(-16f, -0.3f, -40f), new Vector3(16f, 17f, zf - 0.35f), 1f);                    // body
                hall.Box(0, new Vector3(-16f, -0.3f, zf - 0.35f), new Vector3(-3.3f, 17f, zf), 1f);                     // facade left
                hall.Box(0, new Vector3(3.3f, -0.3f, zf - 0.35f), new Vector3(16f, 17f, zf), 1f);                       // facade right
                hall.Box(0, new Vector3(-3.3f, 6.5f, zf - 0.35f), new Vector3(3.3f, 17f, zf), 1f);                     // over the doors
                hall.Box(1, new Vector3(-3.6f, -0.3f, zf - 0.02f), new Vector3(-3.3f, 6.8f, zf + 0.25f), 1f);           // steel frame
                hall.Box(1, new Vector3(3.3f, -0.3f, zf - 0.02f), new Vector3(3.6f, 6.8f, zf + 0.25f), 1f);
                hall.Box(1, new Vector3(-3.6f, 6.5f, zf - 0.02f), new Vector3(3.6f, 6.8f, zf + 0.25f), 1f);
                hall.Box(2, new Vector3(-16.3f, 16.6f, zf - 0.2f), new Vector3(16.3f, 17.4f, zf + 0.2f), 1f, true);      // parapet
                // high strip windows; one (x -8.5) is the one that shatters
                for (float x = -14.5f; x < 14f; x += 3.2f)
                {
                    if (Mathf.Abs(x + 8.5f) < 0.5f) continue;
                    hall.Quad(3, new Vector3(x + 2.4f, 11f, zf + 0.01f), new Vector3(x, 11f, zf + 0.01f), new Vector3(x, 13.6f, zf + 0.01f), new Vector3(x + 2.4f, 13.6f, zf + 0.01f), 0.5f);
                }
                Mesh1("FacilityHall", f, hall, new[] { NBStreetParts.mPanel3, mDark, NBStreetParts.mSlab, NBStreetParts.mBalcGlass }, true);
                WallDecals(f, new Vector3(-16f, 0f, zf + 0.012f), 32f, 17f);

                // the doors: two riveted leaves, pivots at the hinges
                s.doorL = DoorLeaf("DoorL", f, new Vector3(-3.3f, 0f, zf + 0.12f), +1, mRust, mDark);
                s.doorR = DoorLeaf("DoorR", f, new Vector3(3.3f, 0f, zf + 0.12f), -1, mRust, mDark);
                // crowbar jammed through both handles
                var bar = new NBMeshB();
                bar.Tube(0, new Vector3(-0.85f, 1.32f, zf + 0.34f), new Vector3(0.75f, 1.2f, zf + 0.34f), 0.022f, 0.022f, 6);
                bar.Tube(0, new Vector3(0.75f, 1.2f, zf + 0.34f), new Vector3(0.86f, 1.28f, zf + 0.42f), 0.022f, 0.018f, 6);
                bar.Tube(0, new Vector3(-0.85f, 1.32f, zf + 0.34f), new Vector3(-0.93f, 1.3f, zf + 0.3f), 0.022f, 0.012f, 6);
                Mesh1("Crowbar", f, bar, new[] { NBStreetKit.MatTex("ST_CrowbarRed", null, Vector2.one, new Color(0.45f, 0.08f, 0.06f), 0.35f) }, false, false);
                // metal fingers through the gap (hidden until it pounds)
                var fg = new NBMeshB();
                for (int i = 0; i < 4; i++)
                {
                    float y = 1.62f + i * 0.055f;
                    fg.Tube(0, new Vector3(0f, y, zf + 0.05f), new Vector3(0.02f, y - 0.01f, zf + 0.3f), 0.016f, 0.012f, 5);
                    fg.Tube(0, new Vector3(0.02f, y - 0.01f, zf + 0.3f), new Vector3(0.05f, y - 0.03f, zf + 0.4f), 0.012f, 0.009f, 5);
                }
                var fgo = Mesh1("Fingers", f, fg, new[] { mDark }, false, false);
                s.fingers = fgo.transform;
                // dust falling from the lintel on each hit
                s.doorDust = Particles("DoorDust", f, new Vector3(0f, 6.55f, zf + 0.3f), mDust, 200, 0f, 2.6f, new Vector2(0.03f, 0.12f), Color.white);
                var dm = s.doorDust.main; dm.gravityModifier = 0.18f; dm.startSpeed = 0.2f;
                var dsh = s.doorDust.shape; dsh.shapeType = ParticleSystemShapeType.Box; dsh.scale = new Vector3(6.2f, 0.1f, 0.3f);
                Noise(s.doorDust, 0.2f, 0.6f);
                // a bulkhead lamp over the doors (the only light at the spawn) and a hand-written warning
                PointLight("DoorLamp", f, new Vector3(0f, 7.3f, zf + 0.6f), new Color(1f, 0.74f, 0.48f), 9f, 13f);
                var bl = new NBMeshB(); bl.Box(0, new Vector3(-0.18f, 7.15f, zf), new Vector3(0.18f, 7.4f, zf + 0.3f));
                NBStreetKit.Obj("DoorLampBulb", f, bl.Build("DoorLampBulb"), new[] { NBStreetParts.mBulb }, false, true, false);
                Card("Sign_Ostorozhno_Door", f, NBStreetKit.MatTex("ST_Sign_ostor2", Tx("sign_ostorozhno.png"), Vector2.one, new Color(0.8f, 0.8f, 0.8f), 0.2f), 1.6f, 0.5f, new Vector3(-5.2f, 2.0f, zf + 0.02f), 180f);
                // loading dock with bumpers, a ramp, a roll-up shutter
                var dock = new NBMeshB();
                dock.Box(0, new Vector3(6f, -0.3f, zf), new Vector3(13.5f, 1.2f, zf + 3.2f), 1f);
                dock.Box(1, new Vector3(7.4f, 0.35f, zf + 3.2f), new Vector3(8.0f, 1.05f, zf + 3.42f), 1f);
                dock.Box(1, new Vector3(11.4f, 0.35f, zf + 3.2f), new Vector3(12.0f, 1.05f, zf + 3.42f), 1f);
                dock.Box(2, new Vector3(6f, 1.2f, zf + 3.1f), new Vector3(13.5f, 1.26f, zf + 3.25f), 1f);
                dock.Quad(3, new Vector3(12f, 1.2f, zf + 0.02f), new Vector3(7.5f, 1.2f, zf + 0.02f), new Vector3(7.5f, 5.2f, zf + 0.02f), new Vector3(12f, 5.2f, zf + 0.02f), 0.6f);
                Mesh1("LoadingDock", f, dock, new[] { NBStreetParts.mConcrete, NBStreetKit.MatTex("ST_DockRubber", null, Vector2.one, new Color(0.03f, 0.03f, 0.03f), 0.15f), NBStreetParts.mSteelDark, NBStreetParts.mGarageDoor }, true);
                var ramp = new NBMeshB(); ramp.Box(0, new Vector3(-2.1f, -0.15f, -1.5f), new Vector3(2.1f, 0.15f, 1.5f), 1f);
                var rg = Mesh1("DockRamp", f, ramp, new[] { NBStreetParts.mConcrete }, true);
                rg.transform.position = new Vector3(15.4f, 0.55f, zf + 1.6f); rg.transform.rotation = Quaternion.Euler(0, 0, -16.5f);
                // the window that will shatter (intact until the crash), and its broken state with debris below
                s.crashWindow = new GameObject("CrashWindow").transform; s.crashWindow.SetParent(f, false); s.crashWindow.position = new Vector3(-7.3f, 12.3f, zf + 0.3f);
                var wi = new NBMeshB(); wi.Quad(0, new Vector3(-6.1f, 11f, zf + 0.01f), new Vector3(-8.5f, 11f, zf + 0.01f), new Vector3(-8.5f, 13.6f, zf + 0.01f), new Vector3(-6.1f, 13.6f, zf + 0.01f), 0.5f);
                s.windowIntact = Mesh1("WindowIntact", f, wi, new[] { NBStreetParts.mBalcGlass }, false, false);
                var wb = new NBMeshB();
                wb.Quad(0, new Vector3(-6.1f, 11f, zf + 0.01f), new Vector3(-8.5f, 11f, zf + 0.01f), new Vector3(-8.5f, 13.6f, zf + 0.01f), new Vector3(-6.1f, 13.6f, zf + 0.01f), 0.5f);
                // jagged teeth of glass left in the frame
                wb.Quad(1, new Vector3(-6.1f, 11f, zf + 0.02f), new Vector3(-6.9f, 11f, zf + 0.02f), new Vector3(-6.4f, 11.9f, zf + 0.02f), new Vector3(-6.1f, 11.5f, zf + 0.02f), 0.5f);
                wb.Quad(1, new Vector3(-8.0f, 13.6f, zf + 0.02f), new Vector3(-8.5f, 13.6f, zf + 0.02f), new Vector3(-8.5f, 12.6f, zf + 0.02f), new Vector3(-8.2f, 13.1f, zf + 0.02f), 0.5f);
                // debris below: twisted window frame, glass glitter
                for (int i = 0; i < 26; i++)
                {
                    float x = Rr(-9.5f, -5f), z = Rr(zf + 0.3f, zf + 3.5f);
                    wb.Box(2, new Vector3(x, 0.08f, z), new Vector3(x + Rr(0.04f, 0.16f), 0.095f, z + Rr(0.03f, 0.12f)), 1f);
                }
                wb.Tube(3, new Vector3(-8.2f, 0.12f, zf + 1.4f), new Vector3(-6.4f, 0.1f, zf + 2.6f), 0.03f, 0.03f, 4);
                wb.Tube(3, new Vector3(-6.4f, 0.1f, zf + 2.6f), new Vector3(-6.1f, 0.5f, zf + 2.8f), 0.03f, 0.03f, 4);
                s.windowBroken = Mesh1("WindowBroken", f, wb, new[] { NBStreetParts.mVoid, NBStreetParts.mGlassClear, NBStreetParts.mGlassClear, mDark }, false, false);
                s.glassBurst = Particles("GlassBurst", f, s.crashWindow.position, mGlassP, 160, 0f, 1.8f, new Vector2(0.03f, 0.09f), Color.white);
                var gm = s.glassBurst.main; gm.loop = false; gm.playOnAwake = false; gm.gravityModifier = 1f; gm.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
                var gb = s.glassBurst.emission; gb.rateOverTime = 0f; gb.SetBursts(new[] { new ParticleSystem.Burst(0f, 140) });
                var gsh = s.glassBurst.shape; gsh.shapeType = ParticleSystemShapeType.Cone; gsh.angle = 35f; gsh.rotation = Vector3.zero;
                // the spawn: just outside the doors, facing the yard
                s.spawn = new GameObject("StreetSpawn_FactoryDoor").transform; s.spawn.SetParent(root, false);
                s.spawn.position = new Vector3(0.3f, 0.05f, zf + 1.9f); s.spawn.rotation = Quaternion.identity;
            }

            // ---------------- 1. gate (non-static, the beats slide it open) + loudspeaker horn ----------------
            {
                var gate = GameObject.Find("SlidingGate");
                if (gate != null) { foreach (var t in gate.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false; s.gate = gate.transform; }
                var pole = new NBMeshB();
                pole.Tube(0, new Vector3(0, -0.4f, 0), new Vector3(0, 6.6f, 0), 0.09f, 0.07f, 8, 1, 1, true);
                pole.Box(0, new Vector3(-0.5f, 6.1f, -0.04f), new Vector3(0.5f, 6.18f, 0.04f));
                // two horns, one to the street, one to the yard
                pole.Tube(1, new Vector3(0.38f, 6.0f, 0.05f), new Vector3(0.38f, 5.92f, 0.7f), 0.06f, 0.32f, 12);
                pole.Tube(1, new Vector3(-0.38f, 6.0f, -0.05f), new Vector3(-0.38f, 5.92f, -0.7f), 0.06f, 0.32f, 12);
                pole.Tube(0, new Vector3(0.38f, 6.1f, 0f), new Vector3(0.38f, 6.0f, 0.05f), 0.02f, 0.02f, 4);
                var pg = Mesh1("LoudspeakerPole", root, pole, new[] { mDark, NBStreetKit.Mat("ST_HornGrey", NBStreetKit.FindSet("rusty_painted_metal"), 0.6f, new Color(0.5f, 0.52f, 0.5f), 0.25f) }, true);
                pg.transform.position = new Vector3(-6.7f, 0f, 1.3f);
                var horn = new GameObject("Horn").transform; horn.SetParent(pg.transform, false); horn.localPosition = new Vector3(0.38f, 5.95f, 0.6f);
                s.horn = horn;
                // a city sign at the gate: ТОШКЕНТ / НИИ «ЗАРЯ»
                var sp = new NBMeshB(); sp.Tube(0, new Vector3(-0.9f, -0.4f, 0), new Vector3(-0.9f, 3.0f, 0), 0.04f, 0.04f, 6, 1, 1, true); sp.Tube(0, new Vector3(0.9f, -0.4f, 0), new Vector3(0.9f, 3.0f, 0), 0.04f, 0.04f, 6, 1, 1, true);
                var spg = Mesh1("CitySignPosts", root, sp, new[] { mDark }, true); spg.transform.position = new Vector3(8.6f, 0.08f, 3.4f);
                var cs = NBStreetParts.SignPlate("Sign_City", root, Tx("sign_city.png"), 2.4f, 0.8f, 0.03f);
                cs.transform.position = new Vector3(8.6f, 2.55f, 3.38f);
            }

            // ---------------- warning signs, posters, graffiti, mosaics ----------------
            {
                var sg = NBStreetKit.Group("Signs", root).transform;
                var os = NBStreetParts.SignPlate("Sign_Ostorozhno", sg, Tx("sign_ostorozhno.png"), 1.5f, 0.47f, 0.02f, mRust);
                os.transform.position = new Vector3(11.5f, 1.65f, 0.36f); os.transform.rotation = Quaternion.Euler(0, 180f, 2f);
                var rad = NBStreetParts.SignPlate("Sign_Radiation", sg, Tx("sign_radiation.png"), 0.8f, 0.8f, 0.02f, mRust);
                rad.transform.position = new Vector3(-10.5f, 1.7f, 0.36f); rad.transform.rotation = Quaternion.Euler(0, 180f, -4f);
                var posters = new[] { "poster_a.png", "poster_b.png", "poster_c.png" };
                var pm = new Material[3];
                for (int i = 0; i < 3; i++) pm[i] = NBStreetKit.Decal("ST_Poster" + i, Tx(posters[i]), new Color(0.85f, 0.85f, 0.85f, 1f), 0.08f);
                float[] fx2 = { -14f, -19.5f, -27f, 15f, 21f, 29f };
                for (int i = 0; i < fx2.Length; i++)
                    Card("Poster", sg, pm[i % 3], 0.9f, 1.2f, new Vector3(fx2[i], 0.85f + Rr(-0.1f, 0.15f), 0.34f), 180f + Rr(-3f, 3f));
                float x0 = WalkInR + 3.2f;
                foreach (float z in new[] { 18f, 19.1f, 44f, 70f })
                    Card("Poster", sg, pm[rng.Next(3)], 0.9f, 1.2f, new Vector3(x0 - 0.16f, 0.8f, z), 90f + Rr(-3f, 3f));
                // graffiti JAVOB BERMA on the warehouse fence (readable)
                var gr = Card("Graffiti_JavobBerma", sg, NBStreetKit.Decal("ST_Graffiti", Tx("graffiti_javob.png"), Color.white, 0.1f), 4.2f, 1.05f, new Vector3(x0 - 0.16f, 0.6f, 55f), 90f);
                var rd = new GameObject("Read_Graffiti"); rd.transform.SetParent(sg, false); rd.transform.position = new Vector3(x0 - 0.2f, 1.1f, 55f);
                var rdc = rd.AddComponent<NBReadable>(); rdc.loreId = "graffiti"; rdc.reach = 4.6f;
                // Uzbek mosaic panels and the giant faded mural on the block end walls (facing the approach, -Z)
                var mos = NBStreetKit.MatTex("ST_MosaicUz", Tx("mosaic_uz.png"), Vector2.one, new Color(0.85f, 0.85f, 0.85f), 0.35f);
                var mur = NBStreetKit.Decal("ST_Mural", Tx("mural.png"), new Color(0.9f, 0.9f, 0.9f, 1f), 0.1f);
                for (int i = 0; i < blocks.Count; i++)
                {
                    var (t, info) = blocks[i];
                    float zEnd = t.position.z - 0.03f, cx = LeftFront - 5.6f;
                    if (i == 2) Card("Mural", sg, mur, 9.6f, 12f, new Vector3(cx, 1.8f, zEnd), 0f);
                    else Card("Mosaic", sg, mos, 6.4f, 9.6f, new Vector3(cx, 2.6f, zEnd), 0f);
                }
            }

            // ---------------- lore you can read ----------------
            {
                var lg = NBStreetKit.Group("Lore", root).transform;
                var mNews = NBStreetKit.Decal("ST_NewsOld", Tx("newspaper_old.png"), Color.white, 0.05f);
                var mNews2 = NBStreetKit.Decal("ST_NewsLate", Tx("newspaper_late.png"), Color.white, 0.05f);
                var mNotice = NBStreetKit.MatTex("ST_NoticeEvac", Tx("notice_evac.png"), Vector2.one, new Color(0.85f, 0.85f, 0.85f), 0.1f);
                var mNote = NBStreetKit.MatTex("ST_NoteBooth", Tx("note_booth.png"), Vector2.one, new Color(0.85f, 0.85f, 0.85f), 0.1f);
                var rustle = Pick("Recorded/nb_rec_shutter_open_01.ogg");
                // 1. a trash bin on the left walk with yesterday's newspaper sticking out — pull it out
                var urn = NBStreetParts.Urn("Urn_News", props); urn.transform.position = new Vector3(WalkInL - 0.45f, 0.08f, 33.5f); groundProps.Add(urn.transform);
                var np = Card("NewspaperInBin", lg, mNews, 0.32f, 0.44f, new Vector3(WalkInL - 0.45f, 0.62f, 33.5f), -70f);
                np.transform.rotation = Quaternion.Euler(-18f, -70f, 6f);
                AddRead(np, "news_old", true, Tx("newspaper_old.png"), "Nima bo'ldi o'zi? Hamma qayerda?", rustle, 2.4f);
                // 2. a torn later issue at the bus stop
                var np2 = Card("NewspaperAtStop", lg, mNews2, 0.4f, 0.55f, new Vector3(WalkInR + 0.4f, 0.145f, BusZ - 1.6f), 25f);
                np2.transform.rotation = Quaternion.Euler(90f, 25f, 0f);
                AddRead(np2, "news_late", true, Tx("newspaper_late.png"), null, rustle, 2.4f);
                // 3. evacuation notices: on the bus sign pole (fluttering) and on the factory fence by the gate
                var n1 = Card("Notice_Evac", lg, mNotice, 0.42f, 0.56f, new Vector3(RoadHalf + CurbW + 0.4f, 1.25f, BusZ - 3.25f), 0f);
                n1.isStatic = false; var sw = n1.AddComponent<NBWindSway>(); sw.axis = Vector3.up; sw.amplitude = 4f; sw.period = 1.3f; sw.jitter = 6f;
                AddRead(n1, "evac", false, null, null, null, 2.6f);
                var n2 = Card("Notice_Evac_Gate", lg, mNotice, 0.42f, 0.56f, new Vector3(-7.6f, 1.2f, -0.12f), 0f);
                AddRead(n2, "evac", false, null, null, null, 2.6f);
                // 4. the note in the phone booth
                var n3 = Card("Note_Booth", lg, mNote, 0.22f, 0.27f, new Vector3(WalkInR + 0.9f, 1.32f, 191.93f), 0f);
                AddRead(n3, "note_booth", false, null, null, null, 2.2f);
                // 5. the kiosk radio, still on (loop slot: radio static)
                var radio = new NBMeshB(); radio.Box(0, new Vector3(-0.16f, 0f, -0.07f), new Vector3(0.16f, 0.19f, 0.07f), 1f, true);
                radio.Tube(1, new Vector3(0.1f, 0.19f, 0f), new Vector3(0.18f, 0.5f, 0f), 0.004f, 0.003f, 3);
                var rg2 = Mesh1("KioskRadio", lg, radio, new[] { NBStreetKit.MatTex("ST_Radio", null, Vector2.one, new Color(0.18f, 0.12f, 0.08f), 0.4f), mDark });
                rg2.transform.position = new Vector3(WalkInR + 0.42f, 0.98f, 186.4f); rg2.transform.rotation = Quaternion.Euler(0, 75f, 0);
                var rr = AddRead(rg2, "radio", false, null, null, null, 2.4f); rr.loop = Pick("Recorded/nb_rec_radio_static_loop_01.ogg");
                // 6. an abandoned car's open suitcase with a ZARYA-UY unit's cracked head beside it
                var sc = new NBMeshB();
                sc.Box(0, new Vector3(-0.36f, 0f, -0.23f), new Vector3(0.36f, 0.12f, 0.23f), 1f, true);
                sc.BoxR(0, new Vector3(0f, 0.24f, 0.27f), new Vector3(0.72f, 0.46f, 0.03f), new Vector3(-12f, 0, 0), 1f);
                sc.Box(1, new Vector3(-0.32f, 0.12f, -0.2f), new Vector3(0.3f, 0.15f, 0.2f), 1f);
                var scg = Mesh1("Suitcase", props, sc, new[] { NBStreetKit.MatTex("ST_Suitcase", null, Vector2.one, new Color(0.22f, 0.12f, 0.07f), 0.3f), NBStreetParts.mTulle });
                scg.transform.position = new Vector3(-7.9f, 0.08f, 147.8f); scg.transform.rotation = Quaternion.Euler(0, 28f, 0); groundProps.Add(scg.transform);
                var head = ZaryaHead(props, new Vector3(-7.25f, 0.08f, 148.7f));
                AddRead(head, "car_tag", false, null, null, null, 2.4f);
                // 8. the cracked smart screen at the stop (2040 tech, still flickering)
                var post = new NBMeshB(); post.Tube(0, new Vector3(0, -0.3f, 0), new Vector3(0, 2.3f, 0), 0.05f, 0.05f, 8, 1, 1, true);
                post.Box(0, new Vector3(-0.62f, 1.25f, -0.06f), new Vector3(0.62f, 2.05f, 0.04f), 1f, true);
                var pgo = Mesh1("SmartScreenPost", props, post, new[] { mDark }, true);
                pgo.transform.position = new Vector3(WalkInR + 0.3f, 0.12f, BusZ - 4.4f);
                var scr = Card("SmartScreen", pgo.transform, NBStreetKit.MatTex("ST_ScreenEvac", Tx("screen_evac.png"), Vector2.one, new Color(0.05f, 0.05f, 0.06f), 0.85f, null, Color.white * 1.3f, Tx("screen_evac.png")), 1.12f, 0.7f, pgo.transform.position + new Vector3(0, 1.3f, -0.065f), 0f);
                scr.isStatic = false; var fl = scr.AddComponent<NBEmissiveFlicker>(); fl.kind = NBEmissiveFlicker.Kind.TV; fl.color = Color.white; fl.intensity = 1.3f;
                AddRead(scr, "screen", false, null, null, null, 2.6f);
            }

            // ---------------- the scare props: burned car with live headlights, the silhouette window ----------------
            {
                var car = Vehicle("sedan_burned", props, new Vector3(-2.6f, 0.08f, 168f), 180f);
                if (car == null) { car = NBStreetParts.OldCar("BurnedCar", props, new Color(0.07f, 0.06f, 0.055f), 5); car.transform.position = new Vector3(-2.6f, 0.08f, 168f); car.transform.rotation = Quaternion.Euler(0, 180f, 0); groundProps.Add(car.transform); }
                var lights = new List<Light>(); var lenses = new List<Renderer>();
                var mLensC = NBStreetKit.MatTex("ST_CarLens", null, Vector2.one, new Color(0.3f, 0.28f, 0.22f), 0.8f, null, new Color(1f, 0.85f, 0.6f) * 0.01f);
                foreach (float dx in new[] { -0.6f, 0.6f })
                {
                    Vector3 lp = new Vector3(-2.6f + dx, 0.72f, 168f - 2.42f);
                    var lgo = new GameObject("CarHeadlight"); lgo.transform.SetParent(car.transform, true); lgo.transform.position = lp;
                    lgo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -0.06f, -1f));
                    var L = lgo.AddComponent<Light>(); L.type = LightType.Spot; L.spotAngle = 48f; L.innerSpotAngle = 20f; L.range = 32f; L.color = new Color(1f, 0.88f, 0.68f); L.intensity = 0f; L.enabled = false;
                    L.shadows = LightShadows.None;
                    lights.Add(L);
                    var lb = new NBMeshB(); lb.Box(0, lp + new Vector3(-0.13f, -0.08f, -0.02f), lp + new Vector3(0.13f, 0.08f, 0.03f));
                    var lens = NBStreetKit.Obj("CarLens", car.transform, lb.Build("CarLens" + dx), new[] { mLensC }, false, false, false);
                    lenses.Add(lens.GetComponent<MeshRenderer>());
                }
                s.carLights = lights.ToArray(); s.carLenses = lenses.ToArray();
                s.carRobotMark = new GameObject("CarRobotMark").transform; s.carRobotMark.SetParent(root, false); s.carRobotMark.position = new Vector3(-1.2f, 0f, 157.5f);
                // silhouette window on block 2 (facing the street), lit; later dark
                if (blocks.Count > 2)
                {
                    var (bt, binfo) = blocks[2];
                    float lx = 2.5f * NBStreetParts.BayW + NBStreetParts.BayW * 0.5f, ly = NBStreetParts.Plinth + 2 * NBStreetParts.FloorH + 1.35f;
                    Vector3 wpos = bt.TransformPoint(new Vector3(lx, ly - 0.72f, -0.04f));
                    float yaw = bt.eulerAngles.y;
                    var litM = NBStreetKit.MatTex("ST_WinLitSil", Tx("curtain_tulle.png"), Vector2.one, new Color(0.2f, 0.18f, 0.15f), 0.4f, null, new Color(1f, 0.7f, 0.42f) * 1.6f, Tx("curtain_tulle.png"));
                    var lit = Card("WindowLit", root, litM, 1.3f, 1.42f, wpos, yaw); lit.isStatic = false;
                    var sil = Card("Silhouette", lit.transform, NBStreetKit.Decal("ST_Silhouette", Tx("silhouette.png"), new Color(0.02f, 0.02f, 0.02f, 1f), 0.05f), 0.62f, 1.25f, wpos + bt.rotation * new Vector3(0.1f, 0f, -0.01f), yaw);
                    sil.isStatic = false;
                    var dark = Card("WindowDark", root, NBStreetParts.mVoid, 1.3f, 1.42f, wpos, yaw); dark.isStatic = false;
                    s.windowLit = lit; s.windowDark = dark;
                }
                s.geigerSpots = new[] { GameObject.Find("Sign_Radiation")?.transform, car.transform };
            }

            // ---------------- the bus stop: bench seat point, phone booth ----------------
            {
                s.seat = new GameObject("BenchSeat").transform; s.seat.SetParent(root, false);
                s.seat.position = new Vector3(WalkInR + 1.65f, 0.15f, BusZ); s.seat.rotation = Quaternion.Euler(0, -90f, 0);   // facing the road
                var booth = GameObject.Find("PhoneBooth"); if (booth != null) s.phone = booth.transform;
                // timetable (blank, scratched "UNIT-7") and the route number on the stop pole, a second smaller shelter further on
                float px = RoadHalf + CurbW + 0.4f + 0.045f;
                Card("Timetable", root, NBStreetKit.MatTex("ST_Timetable", Tx("timetable.png"), Vector2.one, new Color(0.8f, 0.8f, 0.8f), 0.45f, null, null, null), 0.4f, 0.53f, new Vector3(px, 1.32f, BusZ - 3.2f), -90f);
                Card("BusNumber", root, NBStreetKit.MatTex("ST_BusNum", Tx("sign_busnum.png"), Vector2.one, new Color(0.8f, 0.8f, 0.8f), 0.3f), 0.26f, 0.26f, new Vector3(px, 1.95f, BusZ - 3.2f), -90f);
                var p2 = NBStreetParts.BusPavilion("BusPavilion_Small", props);
                p2.transform.position = new Vector3(WalkInR + 0.9f, 0.08f, 262f); p2.transform.rotation = Quaternion.Euler(0, 90f, 0); p2.transform.localScale = new Vector3(0.75f, 0.92f, 0.85f);
                groundProps.Add(p2.transform);
            }

            BuildLife(root, props, fx, lamps, mMote, mMoteAdd, mLeafP);
            Build2040(root, props);
            BuildBus(root, s);
            BuildEpilogue(root, s);
            // start states (the scripts set these too, but the scene/stills should already look right)
            if (s.fingers != null) s.fingers.gameObject.SetActive(false);
            if (s.windowBroken != null) s.windowBroken.SetActive(false);
            if (s.windowDark != null) s.windowDark.SetActive(false);
            foreach (var w in s.windowRobots) if (w != null) w.SetActive(false);
            return s;
        }

        static NBReadable AddRead(GameObject go, string id, bool pickup, Texture2D page, string after, AudioClip rustle, float reach)
        {
            go.isStatic = false;
            var r = go.AddComponent<NBReadable>(); r.loreId = id; r.pickup = pickup; r.page = page; r.afterLine = after; r.rustle = rustle; r.reach = reach;
            return r;
        }

        static void WallDecals(Transform f, Vector3 origin, float w, float h)
        {
            var b = new NBMeshB();
            b.Quad(0, origin + new Vector3(w, h - 3f, 0), origin + new Vector3(0, h - 3f, 0), origin + new Vector3(0, h, 0), origin + new Vector3(w, h, 0), new Vector2(w / 4f, 0), Vector2.zero, new Vector2(0, 1), new Vector2(w / 4f, 1), Vector3.forward);
            b.Quad(1, origin + new Vector3(w, 0, 0), origin + new Vector3(0, 0, 0), origin + new Vector3(0, 2.2f, 0), origin + new Vector3(w, 2.2f, 0), new Vector2(w / 4f, 0), Vector2.zero, new Vector2(0, 1), new Vector2(w / 4f, 1), Vector3.forward);
            NBStreetKit.Obj("FacilityGrime", f, b.Build("FacilityGrime"), new[] { NBStreetParts.mGrimeTop, NBStreetParts.mGrimeBottom }, false, true, false);
        }

        /// A tall riveted steel door leaf. side=+1: leaf extends +X from the hinge; -1: -X.
        static Transform DoorLeaf(string name, Transform parent, Vector3 hinge, int side, Material skin, Material trim)
        {
            var pivot = new GameObject(name).transform; pivot.SetParent(parent, false); pivot.position = hinge;
            var b = new NBMeshB();
            float x0 = side > 0 ? 0.02f : -3.28f, x1 = side > 0 ? 3.28f : -0.02f;
            b.Box(0, new Vector3(x0, 0.02f, -0.06f), new Vector3(x1, 6.48f, 0.06f), 0.5f);
            for (float y = 0.6f; y < 6.4f; y += 1.45f) b.Box(1, new Vector3(x0 + 0.05f, y, 0.06f), new Vector3(x1 - 0.05f, y + 0.14f, 0.1f), 1f);
            b.Box(1, new Vector3(x0 + 0.05f, 0.1f, 0.06f), new Vector3(x0 + 0.2f, 6.4f, 0.1f), 1f);
            b.Box(1, new Vector3(x1 - 0.2f, 0.1f, 0.06f), new Vector3(x1 - 0.05f, 6.4f, 0.1f), 1f);
            // rivets
            for (float y = 0.67f; y < 6.4f; y += 1.45f)
                for (float x = x0 + 0.3f; x < x1 - 0.2f; x += 0.42f) b.Box(1, new Vector3(x, y + 0.03f, 0.1f), new Vector3(x + 0.05f, y + 0.08f, 0.125f), 1f);
            // handle (vertical bar near the meeting edge)
            float hx = side > 0 ? x1 - 0.35f : x0 + 0.35f;
            b.Tube(1, new Vector3(hx, 0.95f, 0.22f), new Vector3(hx, 1.55f, 0.22f), 0.022f, 0.022f, 6);
            b.Box(1, new Vector3(hx - 0.03f, 0.92f, 0.08f), new Vector3(hx + 0.03f, 0.98f, 0.24f), 1f);
            b.Box(1, new Vector3(hx - 0.03f, 1.52f, 0.08f), new Vector3(hx + 0.03f, 1.58f, 0.24f), 1f);
            var go = NBStreetKit.Obj(name + "_Mesh", pivot, b.Build(name), new[] { skin, trim }, true, false, true);
            go.transform.localPosition = Vector3.zero;
            return pivot;
        }

        /// A ZARYA-UY home robot's head: a rounded white shell, a dark visor, one dull eye. Cracked, lying on its side.
        static GameObject ZaryaHead(Transform parent, Vector3 pos)
        {
            var b = new NBMeshB();
            b.Tube(0, new Vector3(0, 0.15f, -0.14f), new Vector3(0, 0.15f, 0.14f), 0.15f, 0.15f, 14, 1, 1, true);
            b.Tube(0, new Vector3(0, 0.15f, 0.14f), new Vector3(0, 0.15f, 0.16f), 0.15f, 0.12f, 14, 1, 1, true);
            b.Tube(0, new Vector3(0, 0.15f, -0.14f), new Vector3(0, 0.15f, -0.16f), 0.15f, 0.12f, 14, 1, 1, true);
            b.Box(1, new Vector3(-0.155f, 0.1f, -0.09f), new Vector3(-0.13f, 0.2f, 0.09f), 1f);
            b.Box(2, new Vector3(-0.162f, 0.135f, 0.02f), new Vector3(-0.15f, 0.165f, 0.05f), 1f);
            b.Box(1, new Vector3(-0.02f, 0.28f, -0.1f), new Vector3(0.02f, 0.31f, 0.06f), 1f);    // crack
            var go = NBStreetKit.Obj("ZaryaHead", parent, b.Build("ZaryaHead"), new[] {
                NBStreetKit.MatTex("ST_ZaryaShell", null, Vector2.one, new Color(0.62f, 0.62f, 0.6f), 0.55f),
                NBStreetKit.MatTex("ST_ZaryaVisor", null, Vector2.one, new Color(0.02f, 0.02f, 0.025f), 0.9f),
                NBStreetKit.MatTex("ST_ZaryaEye", null, Vector2.one, new Color(0.1f, 0.02f, 0.02f), 0.5f, null, new Color(1f, 0.1f, 0.05f) * 0.6f) }, true, false, true);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, 40f, 82f);
            groundProps.Add(go.transform);
            return go;
        }

        static void Loop3D(GameObject at, AudioClip clip, float vol, float minD, float maxD)
        {
            var a = at.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.playOnAwake = true; a.spatialBlend = 1f; a.volume = vol;
            a.minDistance = minD; a.maxDistance = maxD; a.rolloffMode = AudioRolloffMode.Linear; a.dopplerLevel = 0f;
        }

        // ======================= motion and life =======================
        static void BuildLife(Transform root, Transform props, Transform fx, List<NBStreetLamp> lamps, Material mMote, Material mMoteAdd, Material mLeafP)
        {
            var life = NBStreetKit.Group("Life", root).transform;
            var mCrow = NBStreetKit.MatTex("ST_Crow", null, Vector2.one, new Color(0.02f, 0.02f, 0.025f), 0.25f);
            AudioClip Caw(int i) => Pick($"Ambience/nb_os_crow_caw_0{i}.ogg", "Ambience/nb_os_crow_caw.ogg");
            var wingsA = Pick("Ambience/nb_os_crows_takeoff_01.ogg", "Ambience/nb_os_crow_wings.ogg"); var wingsB = Pick("Ambience/nb_os_crows_takeoff_02.ogg", "Ambience/nb_os_crow_wings.ogg");
            // crows: on the garage roofs and on the gate sign
            Flock(life, mCrow, new Vector3(12.4f, 2.62f, 108f), 7, new Vector3(0, 0, 1.0f), 9f, Caw(1), wingsA);
            Flock(life, mCrow, new Vector3(-1.5f, 6.25f, 0.76f), 5, new Vector3(0.75f, 0, 0), 10f, Caw(2), wingsB);
            Flock(life, mCrow, new Vector3(-13.6f, 15.15f, 40f), 6, new Vector3(0, 0, 1.6f), 14f, Caw(4), wingsA);
            // a swing on the lawn, creaking back and forth by itself
            {
                var fr = new NBMeshB();
                fr.Tube(0, new Vector3(-1.2f, -0.3f, -0.6f), new Vector3(-1.2f, 2.4f, 0f), 0.04f, 0.04f, 6); fr.Tube(0, new Vector3(-1.2f, -0.3f, 0.6f), new Vector3(-1.2f, 2.4f, 0f), 0.04f, 0.04f, 6);
                fr.Tube(0, new Vector3(1.2f, -0.3f, -0.6f), new Vector3(1.2f, 2.4f, 0f), 0.04f, 0.04f, 6); fr.Tube(0, new Vector3(1.2f, -0.3f, 0.6f), new Vector3(1.2f, 2.4f, 0f), 0.04f, 0.04f, 6);
                fr.Tube(0, new Vector3(-1.25f, 2.4f, 0f), new Vector3(1.25f, 2.4f, 0f), 0.045f, 0.045f, 6);
                var fg = Mesh1("SwingFrame", life, fr, new[] { NBStreetKit.MatTex("ST_PlayBlue", null, Vector2.one, new Color(0.18f, 0.3f, 0.42f), 0.3f) }, true);
                fg.transform.position = new Vector3(-10.4f, 0.08f, 80f); fg.transform.rotation = Quaternion.Euler(0, 90f, 0);
                groundProps.Add(fg.transform);
                var pivot = new GameObject("SwingSeat"); pivot.transform.SetParent(fg.transform, false); pivot.transform.localPosition = new Vector3(0, 2.38f, 0);
                var seat = new NBMeshB();
                seat.Tube(0, new Vector3(-0.25f, 0f, 0f), new Vector3(-0.25f, -1.95f, 0f), 0.008f, 0.008f, 4); seat.Tube(0, new Vector3(0.25f, 0f, 0f), new Vector3(0.25f, -1.95f, 0f), 0.008f, 0.008f, 4);
                seat.Box(1, new Vector3(-0.3f, -2.0f, -0.12f), new Vector3(0.3f, -1.95f, 0.12f), 1f);
                var sgo = NBStreetKit.Obj("SwingSeatMesh", pivot.transform, seat.Build("SwingSeat"), new[] { NBStreetParts.mSteelDark, NBStreetParts.mWood }, false, false, true);
                sgo.transform.localPosition = Vector3.zero;
                var sw = pivot.AddComponent<NBWindSway>(); sw.axis = Vector3.right; sw.amplitude = 16f; sw.period = 3.1f; sw.gust = 0.7f;
                var swingLoop = Pick("Ambience/nb_src_swing_creak.ogg");
                if (swingLoop != null) Loop3D(pivot, swingLoop, 0.5f, 2f, 22f); else { sw.creak = Pick("Robot/nb_robot_chair_creak_01.ogg"); sw.creakVolume = 0.35f; }
            }
            // laundry on a line across the courtyard mouth, billowing
            {
                var poles = new NBMeshB();
                poles.Tube(0, new Vector3(0, -0.3f, 0), new Vector3(0, 2.2f, 0), 0.035f, 0.035f, 6); poles.Tube(0, new Vector3(0, -0.3f, 7f), new Vector3(0, 2.2f, 7f), 0.035f, 0.035f, 6);
                poles.Tube(0, new Vector3(0, 2.1f, 0), new Vector3(0, 2.05f, 7f), 0.004f, 0.004f, 3);
                var pg = Mesh1("LaundryLine", life, poles, new[] { NBStreetParts.mSteelDark }, true);
                pg.transform.position = new Vector3(-17f, 0.08f, 76f); groundProps.Add(pg.transform);
                Color[] sc = { new Color(0.75f, 0.73f, 0.68f), new Color(0.5f, 0.56f, 0.64f), new Color(0.68f, 0.52f, 0.48f), new Color(0.72f, 0.72f, 0.7f) };
                for (int i = 0; i < 5; i++)
                {
                    float z = 0.7f + i * 1.25f, w = Rr(0.8f, 1.1f), h = Rr(0.9f, 1.4f);
                    var pv = new GameObject("Sheet"); pv.transform.SetParent(pg.transform, false); pv.transform.localPosition = new Vector3(0, 2.08f, z);
                    var b = new NBMeshB();
                    b.Quad(0, new Vector3(0, -h, -w / 2), new Vector3(0, -h, w / 2), new Vector3(0, 0, w / 2), new Vector3(0, 0, -w / 2), 1f);
                    b.Quad(0, new Vector3(0, -h, w / 2), new Vector3(0, -h, -w / 2), new Vector3(0, 0, -w / 2), new Vector3(0, 0, w / 2), 1f);
                    var go = NBStreetKit.Obj("SheetMesh", pv.transform, b.Build("Sheet" + i), new[] { NBStreetKit.MatTex("ST_Sheet" + i % 4, null, Vector2.one, sc[i % 4], 0.05f) }, false, false, true);
                    go.transform.localPosition = Vector3.zero;
                    var sw = pv.AddComponent<NBWindSway>(); sw.axis = Vector3.forward; sw.amplitude = 14f; sw.period = 2.3f + i * 0.2f; sw.jitter = 7f; sw.gust = 0.9f;
                }
            }
            // the transformer booth's door, slowly swinging on its hinge, a dark inside behind it
            {
                float x0 = WalkInR + 3.2f + 6f - 1.52f;
                Card("BoothDoorway", life, NBStreetParts.mVoid, 0.95f, 2.05f, new Vector3(x0 - 0.005f, 0.05f, 167.8f), 90f);
                var pv = new GameObject("BoothDoor"); pv.transform.SetParent(life, false); pv.transform.position = new Vector3(x0 - 0.02f, 0.06f, 167.32f);
                pv.transform.rotation = Quaternion.Euler(0, -42f, 0);
                var b = new NBMeshB(); b.Box(0, new Vector3(-0.025f, 0f, 0.02f), new Vector3(0.025f, 2.02f, 0.95f), 0.6f);
                var dg = NBStreetKit.Obj("BoothDoorMesh", pv.transform, b.Build("BoothDoor"), new[] { NBStreetParts.mRustRed }, false, false, true);
                dg.transform.localPosition = Vector3.zero;
                var sw = pv.AddComponent<NBWindSway>(); sw.axis = Vector3.up; sw.amplitude = 11f; sw.period = 6.5f; sw.gust = 0.8f;
                sw.creak = Pick("Ambience/nb_os_porch_door_creak_01.ogg", "Recorded/nb_rec_door_creak_01.ogg"); sw.creakVolume = 0.45f;
            }
            // a loose sheet of roofing on the street garages, flapping
            {
                var pv = new GameObject("LooseSheet"); pv.transform.SetParent(life, false); pv.transform.position = new Vector3(WalkInR + 3.2f + 2.6f, 2.72f, 124f);
                var b = new NBMeshB(); b.Box(0, new Vector3(0f, 0f, -0.6f), new Vector3(1.3f, 0.012f, 0.6f), 0.5f, true);
                var go = NBStreetKit.Obj("LooseSheetMesh", pv.transform, b.Build("LooseSheet"), new[] { NBStreetParts.mCorrugated }, false, false, true);
                go.transform.localPosition = Vector3.zero;
                var sw = pv.AddComponent<NBWindSway>(); sw.axis = Vector3.forward; sw.amplitude = 9f; sw.period = 0.9f; sw.jitter = 10f; sw.gust = 1f;
                sw.creak = Pick("Ambience/nb_os_sheet_metal_gust_01.ogg", "Ambience/nb_os_sheet_metal_flap.ogg"); sw.creakVolume = 0.5f;
                var flap = Pick("Ambience/nb_src_sheet_metal_flap.ogg");
                if (flap != null) Loop3D(pv, flap, 0.45f, 3f, 35f);
            }
            // a stray dog crossing far in the fog, rats from under a dumpster
            {
                var mDog = NBStreetKit.MatTex("ST_DogDark", null, Vector2.one, new Color(0.03f, 0.028f, 0.025f), 0.2f);
                var dog = Quadruped("StrayDog", life, mDog, 0.95f);
                var c = dog.AddComponent<NBCrosser>(); c.from = new Vector3(-14f, 0.08f, 132f); c.to = new Vector3(15f, 0.08f, 138f); c.speed = 2.4f; c.triggerZ = 84f; c.bob = 0.03f; c.bobRate = 8f;
                c.sound = Pick("Ambience/nb_os_dog_whine_far_01.ogg", "Ambience/nb_os_dog_whine.ogg");
                for (int i = 0; i < 2; i++)
                {
                    var rat = Quadruped("Rat", life, mDog, 0.22f);
                    var rc = rat.AddComponent<NBCrosser>(); rc.from = new Vector3(-10.5f + i * 0.3f, 0.08f, 84.2f); rc.to = new Vector3(-7.6f, 0.08f, 86.5f + i * 0.8f); rc.speed = 2.6f; rc.triggerZ = 78f + i; rc.bob = 0.01f; rc.bobRate = 24f;
                    rc.sound = Pick($"Ambience/nb_os_rats_scurry_0{i + 1}.ogg"); rc.soundVolume = 0.5f;
                }
            }
            // a window breaks somewhere ahead in the fog as you walk (upper floor of the second block)
            {
                var gs = Pick("Ambience/nb_os_glass_shatter_far.ogg", "Ambience/nb_os_glass_crash_far.ogg");
                if (gs != null) { var t = new GameObject("FarWindowBreak"); t.transform.SetParent(life, false); t.transform.position = new Vector3(-15f, 9f, 150f); var ts = t.AddComponent<NBTriggerSound>(); ts.clip = gs; ts.triggerZ = 112f; ts.volume = 0.75f; }
                var dog2 = Pick("Ambience/nb_os_dog_whine_far_02.ogg");
                if (dog2 != null) { var t = new GameObject("FarDogWhine"); t.transform.SetParent(life, false); t.transform.position = new Vector3(30f, 1f, 230f); var ts = t.AddComponent<NBTriggerSound>(); ts.clip = dog2; ts.triggerZ = 160f; ts.volume = 0.6f; ts.maxDistance = 140f; }
            }
            // moths around one lamp, ash motes and blowing leaves around the player
            if (lamps.Count > 3 && lamps[3].lens != null && lamps[3].lens.Length > 0)
            {
                var ps = Particles("Moths", life, lamps[3].lens[0].bounds.center + Vector3.down * 0.2f, mMoteAdd, 40, 10f, 3f, new Vector2(0.02f, 0.035f), Color.white);
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.5f;
                Noise(ps, 1.6f, 1.8f);
            }
            {
                var ash = Particles("AshMotes", life, Vector3.zero, mMote, 400, 45f, 9f, new Vector2(0.012f, 0.035f), new Color(0.85f, 0.83f, 0.8f, 0.7f));
                var sh = ash.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(26f, 7f, 26f);
                Vel(ash, new Vector3(0.1f, -0.06f, -0.05f), new Vector3(0.35f, 0.02f, 0.1f)); Noise(ash, 0.18f, 0.25f);
                ash.gameObject.AddComponent<NBFollowPlayer>().offset = new Vector3(0, 3f, 6f);
                var lv = Particles("BlowingLeaves", life, Vector3.zero, mLeafP, 120, 7f, 6f, new Vector2(0.05f, 0.11f), Color.white);
                var lsh = lv.shape; lsh.shapeType = ParticleSystemShapeType.Box; lsh.scale = new Vector3(28f, 0.25f, 28f);
                Vel(lv, new Vector3(0.8f, 0.0f, -0.3f), new Vector3(2.4f, 0.25f, 0.4f)); Noise(lv, 0.5f, 0.6f);
                var lm = lv.main; lm.gravityModifier = 0.015f;
                var rot = lv.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
                lv.gameObject.AddComponent<NBFollowPlayer>().offset = new Vector3(0, 0.15f, 4f);
            }
            // fog banks drift slowly across the street
            var cards = GameObject.Find("FogCards");
            if (cards != null) { foreach (var t in cards.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false; var d = cards.AddComponent<NBDrift>(); d.velocity = new Vector3(0.28f, 0, 0.04f); d.wrapX = 15f; }
        }

        static void Flock(Transform parent, Material m, Vector3 at, int n, Vector3 step, float radius, AudioClip caw, AudioClip wings)
        {
            var g = new GameObject("Crows"); g.transform.SetParent(parent, false); g.transform.position = at;
            var body = new NBMeshB();
            body.Tube(0, new Vector3(0, 0.1f, -0.16f), new Vector3(0, 0.12f, 0.1f), 0.05f, 0.065f, 6, 1, 1, true);
            body.Tube(0, new Vector3(0, 0.12f, 0.1f), new Vector3(0, 0.18f, 0.16f), 0.045f, 0.035f, 6, 1, 1, true);
            body.Tube(0, new Vector3(0, 0.18f, 0.16f), new Vector3(0, 0.17f, 0.22f), 0.014f, 0.003f, 4);
            body.Box(0, new Vector3(-0.03f, 0.09f, -0.3f), new Vector3(0.03f, 0.1f, -0.15f), 1f);
            body.Tube(0, new Vector3(-0.02f, 0f, 0f), new Vector3(-0.02f, 0.08f, 0f), 0.005f, 0.005f, 3); body.Tube(0, new Vector3(0.02f, 0f, 0f), new Vector3(0.02f, 0.08f, 0f), 0.005f, 0.005f, 3);
            var bm = NBStreetKit.Save(body.Build("CrowBody"));
            var wl = new NBMeshB(); wl.Box(0, new Vector3(-0.3f, -0.005f, -0.08f), new Vector3(0f, 0.005f, 0.07f), 1f);
            var wr = new NBMeshB(); wr.Box(0, new Vector3(0f, -0.005f, -0.08f), new Vector3(0.3f, 0.005f, 0.07f), 1f);
            var wlm = NBStreetKit.Save(wl.Build("CrowWingL")); var wrm = NBStreetKit.Save(wr.Build("CrowWingR"));
            for (int i = 0; i < n; i++)
            {
                var c = new GameObject("Crow"); c.transform.SetParent(g.transform, false);
                c.transform.localPosition = step * i + new Vector3(Rr(-0.08f, 0.08f), 0, Rr(-0.15f, 0.15f)); c.transform.localRotation = Quaternion.Euler(0, Rr(0, 360), 0);
                c.AddComponent<MeshFilter>().sharedMesh = bm; var r = c.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var (nm, mesh, x) in new[] { ("WingL", wlm, -0.04f), ("WingR", wrm, 0.04f) })
                {
                    var w = new GameObject(nm); w.transform.SetParent(c.transform, false); w.transform.localPosition = new Vector3(x, 0.14f, 0f);
                    w.transform.localRotation = Quaternion.Euler(0, 0, x < 0 ? -80f : 80f);   // folded
                    w.AddComponent<MeshFilter>().sharedMesh = mesh; var wr2 = w.AddComponent<MeshRenderer>(); wr2.sharedMaterial = m; wr2.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            var cr = g.AddComponent<NBCrows>(); cr.radius = radius; cr.caw = caw; cr.wings = wings;
        }

        static GameObject Quadruped(string name, Transform parent, Material m, float len)
        {
            float k = len;
            var b = new NBMeshB();
            b.Tube(0, new Vector3(0, 0.5f * k, -0.38f * k), new Vector3(0, 0.52f * k, 0.32f * k), 0.13f * k, 0.15f * k, 6, 1, 1, true);
            b.Tube(0, new Vector3(0, 0.55f * k, 0.32f * k), new Vector3(0, 0.68f * k, 0.48f * k), 0.07f * k, 0.06f * k, 6, 1, 1, true);
            b.Tube(0, new Vector3(0, 0.68f * k, 0.46f * k), new Vector3(0, 0.62f * k, 0.66f * k), 0.08f * k, 0.035f * k, 6, 1, 1, true);
            foreach (var (x, z) in new[] { (-0.07f, -0.3f), (0.07f, -0.3f), (-0.07f, 0.26f), (0.07f, 0.26f) })
                b.Tube(0, new Vector3(x * k, 0.45f * k, z * k), new Vector3(x * k, 0f, z * k + 0.02f * k), 0.03f * k, 0.022f * k, 4);
            b.Tube(0, new Vector3(0, 0.52f * k, -0.38f * k), new Vector3(0, 0.38f * k, -0.62f * k), 0.025f * k, 0.01f * k, 4);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { m }, false, false, true);
            go.transform.position = new Vector3(0, -50f, 0);
            return go;
        }

        // ======================= Tashkent 2040: landmarks and dead street tech =======================
        static void Build2040(Transform root, Transform props)
        {
            var far = NBStreetKit.Group("Skyline", root).transform;
            var mFar = FarMat("Tower", new Color(0.022f, 0.026f, 0.03f), 260f, 0.12f);
            var mFarCity = FarMat("City", new Color(0.03f, 0.034f, 0.04f), 160f, 0.18f);
            var mFarDome = FarMat("Dome", new Color(0.035f, 0.038f, 0.042f), 50f, 0.3f);
            var mRed = FarMat("AvRed", new Color(1f, 0.08f, 0.04f), 1f, 0f);
            var mWin = FarMat("CityWin", new Color(0.32f, 0.22f, 0.12f), 1f, 0.3f);
            var mLed = FarMat("Led", new Color(0.1f, 0.5f, 0.6f), 1f, 0.25f);
            // the TV tower: a tripod of legs, a tapering shaft, two pods, a mast
            {
                var b = new NBMeshB();
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f;
                    b.Tube(0, new Vector3(Mathf.Cos(a) * 34f, -2f, Mathf.Sin(a) * 34f), new Vector3(Mathf.Cos(a) * 5f, 100f, Mathf.Sin(a) * 5f), 3.2f, 2.2f, 6);
                    b.Tube(0, new Vector3(Mathf.Cos(a) * 20f, 52f, Mathf.Sin(a) * 20f), new Vector3(Mathf.Cos(a + 2.09f) * 20f, 52f, Mathf.Sin(a + 2.09f) * 20f), 0.9f, 0.9f, 4);
                }
                b.Tube(0, new Vector3(0, 0, 0), new Vector3(0, 300f, 0), 6f, 3.2f, 10);
                b.Tube(0, new Vector3(0, 96f, 0), new Vector3(0, 108f, 0), 15f, 15f, 16, 1, 1, true);
                b.Tube(0, new Vector3(0, 90f, 0), new Vector3(0, 96f, 0), 6f, 15f, 16);
                b.Tube(0, new Vector3(0, 214f, 0), new Vector3(0, 228f, 0), 11f, 11f, 16, 1, 1, true);
                b.Tube(0, new Vector3(0, 208f, 0), new Vector3(0, 214f, 0), 4f, 11f, 16);
                b.Tube(0, new Vector3(0, 300f, 0), new Vector3(0, 375f, 0), 1.6f, 0.4f, 6, 1, 1, true);
                var t = NBStreetKit.Obj("TVTower", far, b.Build("TVTower"), new[] { mFar }, false, true, false);
                t.transform.position = new Vector3(230f, 0f, 1320f);
                float[] ys = { 108f, 228f, 300f, 340f, 375f };
                for (int i = 0; i < ys.Length; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        var lb = new NBMeshB(); float rr = ys[i] < 250f ? (ys[i] < 150f ? 15.2f : 11.2f) : 2.2f; float a = j * Mathf.PI;
                        lb.Box(0, new Vector3(Mathf.Cos(a) * rr - 1.2f, ys[i] - 1.2f, Mathf.Sin(a) * rr - 1.2f), new Vector3(Mathf.Cos(a) * rr + 1.2f, ys[i] + 1.2f, Mathf.Sin(a) * rr + 1.2f));
                        var lgo = NBStreetKit.Obj("AvLight", t.transform, lb.Build("AvLight" + i + j), new[] { mRed }, false, false, false);
                        lgo.transform.localPosition = Vector3.zero;
                        var bk = lgo.AddComponent<NBBlinkColor>(); bk.period = 1.8f; bk.duty = 0.4f; bk.phase = i * 0.13f;
                        if (i == 1 && j == 1) { bk.on = bk.off; }               // a dead one
                    }
            }
            // Tashkent City: a cluster of dark glass towers beside it, one unfinished with a frozen crane, a dead LED facade
            {
                var b = new NBMeshB(); var w = new NBMeshB();
                var specs = new[] { (x: 60f, z: 1250f, w: 38f, h: 240f), (x: 110f, z: 1290f, w: 30f, h: 190f), (x: 20f, z: 1300f, w: 42f, h: 160f), (x: 150f, z: 1240f, w: 34f, h: 270f), (x: -20f, z: 1270f, w: 30f, h: 120f), (x: 95f, z: 1220f, w: 26f, h: 140f), (x: 175f, z: 1300f, w: 28f, h: 175f) };
                foreach (var sp in specs)
                {
                    b.Box(0, new Vector3(sp.x - sp.w / 2, -2f, sp.z - sp.w / 2), new Vector3(sp.x + sp.w / 2, sp.h, sp.z + sp.w / 2), 1f, true);
                    b.Box(0, new Vector3(sp.x - sp.w / 4, sp.h, sp.z - sp.w / 4), new Vector3(sp.x + sp.w / 4, sp.h + 12f, sp.z + sp.w / 4), 1f, true);
                    // a few lit windows (some floors still on emergency power)
                    for (int k = 0; k < 7; k++)
                    {
                        float y = Rr(20f, sp.h - 10f), x = Rr(sp.x - sp.w / 2 + 2f, sp.x + sp.w / 2 - 6f);
                        w.Quad(0, new Vector3(x + Rr(3f, 9f), y, sp.z - sp.w / 2 - 0.3f), new Vector3(x, y, sp.z - sp.w / 2 - 0.3f), new Vector3(x, y + 2.2f, sp.z - sp.w / 2 - 0.3f), new Vector3(x + Rr(3f, 9f), y + 2.2f, sp.z - sp.w / 2 - 0.3f), 1f);
                    }
                }
                // unfinished tower: a skeleton core + a frozen tower crane
                b.Box(0, new Vector3(225f, -2f, 1205f), new Vector3(245f, 150f, 1225f), 1f, true);
                b.Box(0, new Vector3(258f, -2f, 1213f), new Vector3(261f, 205f, 1216f), 1f);
                b.Box(0, new Vector3(205f, 200f, 1213.5f), new Vector3(292f, 203f, 1215.5f), 1f);
                b.Tube(0, new Vector3(215f, 200f, 1214.5f), new Vector3(215f, 160f, 1214.5f), 0.25f, 0.25f, 3);
                NBStreetKit.Obj("TashkentCity", far, b.Build("TashkentCity"), new[] { mFarCity }, false, true, false);
                var wg = NBStreetKit.Obj("TashkentCityWindows", far, w.Build("TashkentCityWin"), new[] { mWin }, false, false, false);
                var bk = wg.AddComponent<NBBlinkColor>(); bk.on = new Color(0.32f, 0.22f, 0.12f); bk.off = new Color(0.12f, 0.08f, 0.05f); bk.glitch = true; bk.phase = 3f;
                var led = new NBMeshB(); led.Quad(0, new Vector3(169f, 150f, 1222.7f), new Vector3(131f, 150f, 1222.7f), new Vector3(131f, 190f, 1222.7f), new Vector3(169f, 190f, 1222.7f), 1f);
                var lgo = NBStreetKit.Obj("DeadLedFacade", far, led.Build("DeadLed"), new[] { mLed }, false, false, false);
                var lb = lgo.AddComponent<NBBlinkColor>(); lb.on = new Color(0.12f, 0.55f, 0.65f); lb.off = new Color(0.02f, 0.05f, 0.06f); lb.glitch = true; lb.phase = 7f;
            }
            // a ribbed dome far to the left (bazaar-like), a curved hotel slab with a sun-screen grid
            {
                var b = new NBMeshB();
                int seg = 24, rings = 8; float R = 46f;
                for (int i = 0; i < rings; i++)
                {
                    float a0 = i * Mathf.PI * 0.5f / rings, a1 = (i + 1) * Mathf.PI * 0.5f / rings;
                    b.Tube(0, new Vector3(0, Mathf.Sin(a0) * R * 0.75f, 0), new Vector3(0, Mathf.Sin(a1) * R * 0.75f, 0), Mathf.Cos(a0) * R, Mathf.Cos(a1) * R, seg);
                }
                b.Tube(0, new Vector3(0, -2f, 0), new Vector3(0, 0f, 0), R + 3f, R, seg);
                var d = NBStreetKit.Obj("Dome", far, b.Build("Dome"), new[] { mFarDome }, false, true, false);
                d.transform.position = new Vector3(-240f, 8f, 980f);
                var h = new NBMeshB();
                for (int i = 0; i < 9; i++)
                {
                    float a0 = -0.5f + i * 0.11f, a1 = a0 + 0.11f; float Rc = 160f;
                    Vector3 p0 = new Vector3(Mathf.Sin(a0) * Rc, 0, -Mathf.Cos(a0) * Rc), p1 = new Vector3(Mathf.Sin(a1) * Rc, 0, -Mathf.Cos(a1) * Rc);
                    h.Quad(0, p1 + Vector3.down * 2f, p0 + Vector3.down * 2f, p0 + Vector3.up * 72f, p1 + Vector3.up * 72f, 1f);
                }
                var hg = NBStreetKit.Obj("Hotel", far, h.Build("Hotel"), new[] { mFarCity }, false, true, false);
                hg.transform.position = new Vector3(-360f, 0f, 1340f);
            }

            // ---- dead street tech: CCTV poles that track you, dead LED lamps, EVs, a van, a drone, scooters ----
            var tech = NBStreetKit.Group("Tech2040", root).transform;
            var mWhite = NBStreetKit.MatTex("ST_TechWhite", null, Vector2.one, new Color(0.5f, 0.5f, 0.48f), 0.4f);
            var mBlack = NBStreetKit.MatTex("ST_TechBlack", null, Vector2.one, new Color(0.03f, 0.03f, 0.035f), 0.75f);
            var mLedRed = NBStreetKit.MatTex("ST_CamLed", null, Vector2.one, new Color(0.2f, 0.01f, 0.01f), 0.5f, null, new Color(1f, 0.05f, 0.03f) * 3f);
            foreach (var p in new[] { new Vector3(WalkInL + 0.25f, 0.08f, 44f), new Vector3(WalkInR - 0.25f, 0.08f, 118f), new Vector3(WalkInL + 0.25f, 0.08f, 172f), new Vector3(1.4f, 0.05f, 4.5f) })
            {
                var b = new NBMeshB(); b.Tube(0, new Vector3(0, -0.3f, 0), new Vector3(0, 4.6f, 0), 0.07f, 0.055f, 8, 1, 1, true);
                b.Box(0, new Vector3(-0.04f, 4.4f, -0.04f), new Vector3(0.04f, 4.48f, 0.5f));
                var pg = Mesh1("CctvPole", tech, b, new[] { mDark(), }, true); pg.transform.position = p; groundProps.Add(pg.transform);
                var head = new GameObject("CctvHead"); head.transform.SetParent(pg.transform, false); head.transform.localPosition = new Vector3(0, 4.3f, 0.48f);
                var hb = new NBMeshB(); hb.Box(0, new Vector3(-0.08f, -0.07f, -0.1f), new Vector3(0.08f, 0.07f, 0.22f), 1f, true); hb.Box(1, new Vector3(-0.05f, -0.04f, 0.22f), new Vector3(0.05f, 0.04f, 0.24f), 1f);
                hb.Box(2, new Vector3(0.05f, 0.04f, 0.225f), new Vector3(0.07f, 0.06f, 0.245f), 1f);
                var hg = NBStreetKit.Obj("CctvHeadMesh", head.transform, hb.Build("CctvHead"), new[] { mWhite, mBlack, mLedRed }, false, false, true);
                hg.transform.localPosition = Vector3.zero;
                head.AddComponent<NBTrackPlayer>().speed = 1.2f;
            }
            foreach (float z in new[] { 24f, 84f, 144f, 214f })
            {
                var b = new NBMeshB(); b.Tube(0, new Vector3(0, -0.3f, 0), new Vector3(0, 7.2f, 0), 0.07f, 0.05f, 8, 1, 1, true);
                b.Box(0, new Vector3(-0.03f, 7.0f, 0f), new Vector3(0.03f, 7.08f, 1.0f)); b.Box(1, new Vector3(-0.16f, 6.9f, 0.7f), new Vector3(0.16f, 7.0f, 1.45f), 1f, true);
                var pg = Mesh1("DeadLedLamp", tech, b, new[] { mDark(), mBlack }, true);
                pg.transform.position = new Vector3(WalkInL + 0.3f, 0.08f, z); pg.transform.rotation = Quaternion.Euler(0, 90f, 0); groundProps.Add(pg.transform);
            }
            // Soviet-era wrecks along the walk (in the main views): sedan by the gate, hatch on bricks, a van in the yard,
            // a cab-over truck in the left lane, a dead bus in the empty lot
            Vehicle("sedan_rust", props, new Vector3(2.45f, 0.08f, 21f), 3f);
            Vehicle("hatch_wheelless", props, new Vector3(-9.8f, 0.08f, 60f), 182f);
            Vehicle("van_rust", props, new Vector3(-26f, 0.08f, 100f), 75f);
            Vehicle("sedan_rust", props, new Vector3(-9.6f, 0.08f, 145.5f), -2f);
            Vehicle("truck_cabover", props, new Vector3(-2.5f, 0.08f, 113f), 176f);
            Vehicle("bus_dead", props, new Vector3(21f, 0.08f, 152f), 72f);
            Ev(tech, new Vector3(2.1f, 0.08f, 52f), 8f, new Color(0.42f, 0.44f, 0.46f));
            Ev(tech, new Vector3(-2.2f, 0.08f, 232f), 186f, new Color(0.16f, 0.22f, 0.3f));
            Ev(tech, new Vector3(-9.6f, 0.08f, 102f), 92f, new Color(0.55f, 0.53f, 0.5f));
            Van(tech, new Vector3(2.35f, 0.08f, 128f), -5f);
            Drone(tech, new Vector3(-5.2f, 0.09f, 74f), 33f);
            Scooter(tech, new Vector3(5.7f, 0.09f, 61f), 70f);
            Scooter(tech, new Vector3(-6.0f, 0.09f, 171f), 200f);
        }

        static Material mDark() => NBStreetParts.mSteelDark;

        static Material DustyPaint(string name, Color c) => NBStreetKit.Mat("ST_Paint2040_" + name, NBStreetKit.FindSet("rusty_painted_metal"), 1.5f, c, 0.3f);

        /// A generic 2030s compact EV (unbranded): one smooth shell, a glass canopy, flush wheels; dusty, flat tyres.
        static void Ev(Transform parent, Vector3 pos, float yaw, Color paint)
        {
            var b = new NBMeshB();
            b.BoxR(0, new Vector3(0, 0.55f, 0), new Vector3(1.78f, 0.62f, 4.0f), Vector3.zero, 1f);
            b.BoxR(0, new Vector3(0, 0.62f, 1.75f), new Vector3(1.74f, 0.4f, 0.6f), new Vector3(14f, 0, 0), 1f);
            b.BoxR(1, new Vector3(0, 1.08f, -0.1f), new Vector3(1.6f, 0.5f, 2.3f), Vector3.zero, 1f);
            b.BoxR(1, new Vector3(0, 0.98f, 1.15f), new Vector3(1.58f, 0.36f, 0.7f), new Vector3(-28f, 0, 0), 1f);
            b.BoxR(2, new Vector3(0, 0.7f, 2.0f), new Vector3(1.5f, 0.04f, 0.02f), Vector3.zero, 1f);       // dead light bar
            b.BoxR(2, new Vector3(0, 0.78f, -2.0f), new Vector3(1.5f, 0.05f, 0.02f), Vector3.zero, 1f);
            foreach (var (x, z) in new[] { (-0.8f, 1.35f), (0.8f, 1.35f), (-0.8f, -1.3f), (0.8f, -1.3f) })
                b.Tube(3, new Vector3(x - 0.11f, 0.3f, z), new Vector3(x + 0.11f, 0.3f, z), 0.32f, 0.32f, 12, 1, 1, true);
            var go = NBStreetKit.Obj("EV2040", parent, b.Build("EV" + pos.z), new[] { DustyPaint(ColorUtility.ToHtmlStringRGB(paint), paint), NBStreetParts.mBalcGlass, NBStreetParts.mSteelDark, NBStreetKit.MatTex("ST_Tyre", null, Vector2.one, new Color(0.04f, 0.04f, 0.04f), 0.2f) }, true);
            go.transform.position = pos + Vector3.down * 0.04f; go.transform.rotation = Quaternion.Euler(0.8f, yaw, -1.5f);
            AddLeavesOn(go.transform, 1.78f, 4f, 1.32f);
            groundProps.Add(go.transform);
        }

        static void Van(Transform parent, Vector3 pos, float yaw)
        {
            var b = new NBMeshB();
            b.BoxR(0, new Vector3(0, 1.35f, -0.4f), new Vector3(2.0f, 2.2f, 4.2f), Vector3.zero, 1f);
            b.BoxR(0, new Vector3(0, 0.95f, 2.2f), new Vector3(1.96f, 1.2f, 1.2f), Vector3.zero, 1f);
            b.BoxR(1, new Vector3(0, 1.8f, 2.05f), new Vector3(1.86f, 0.75f, 0.9f), new Vector3(-25f, 0, 0), 1f);
            b.BoxR(2, new Vector3(1.005f, 1.4f, -0.6f), new Vector3(0.01f, 1.1f, 2.6f), Vector3.zero, 1f);     // a pale side panel (logo scraped off)
            foreach (var (x, z) in new[] { (-0.88f, 2.0f), (0.88f, 2.0f), (-0.88f, -1.7f), (0.88f, -1.7f) })
                b.Tube(3, new Vector3(x - 0.12f, 0.36f, z), new Vector3(x + 0.12f, 0.36f, z), 0.36f, 0.36f, 12, 1, 1, true);
            var go = NBStreetKit.Obj("DeliveryVan2040", parent, b.Build("Van"), new[] { DustyPaint("VanWhite", new Color(0.55f, 0.55f, 0.53f)), NBStreetParts.mBalcGlass, NBStreetParts.mGrimeBottom, NBStreetKit.MatTex("ST_Tyre", null, Vector2.one, new Color(0.04f, 0.04f, 0.04f), 0.2f) }, true);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            AddLeavesOn(go.transform, 2f, 4.2f, 2.46f);
            groundProps.Add(go.transform);
        }

        static void Drone(Transform parent, Vector3 pos, float yaw)
        {
            var b = new NBMeshB();
            b.BoxR(0, new Vector3(0, 0.12f, 0), new Vector3(0.42f, 0.16f, 0.6f), Vector3.zero, 1f);
            foreach (var (x, z, ok) in new[] { (-0.5f, 0.5f, true), (0.5f, 0.5f, true), (-0.5f, -0.5f, true), (0.35f, -0.3f, false) })
            {
                b.Tube(1, new Vector3(0, 0.14f, 0), new Vector3(x, ok ? 0.16f : 0.06f, z), 0.025f, 0.025f, 4);
                if (ok) b.Tube(1, new Vector3(x, 0.17f, z), new Vector3(x, 0.2f, z), 0.17f, 0.17f, 10, 1, 1, true);
            }
            b.BoxR(2, new Vector3(0, 0.03f, 0), new Vector3(0.36f, 0.06f, 0.36f), new Vector3(0, 20f, 8f), 1f);   // its parcel, split
            var go = NBStreetKit.Obj("FallenDrone", parent, b.Build("Drone"), new[] { NBStreetKit.MatTex("ST_DroneBody", null, Vector2.one, new Color(0.45f, 0.45f, 0.44f), 0.45f), NBStreetParts.mSteelDark, NBStreetParts.mPaper }, true);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(4f, yaw, 18f);
            groundProps.Add(go.transform);
        }

        static void Scooter(Transform parent, Vector3 pos, float yaw)
        {
            var b = new NBMeshB();
            b.BoxR(0, new Vector3(0, 0.09f, 0), new Vector3(0.16f, 0.05f, 0.85f), Vector3.zero, 1f);
            b.Tube(0, new Vector3(0, 0.1f, 0.46f), new Vector3(0, 1.05f, 0.56f), 0.02f, 0.02f, 6);
            b.Tube(0, new Vector3(-0.24f, 1.05f, 0.56f), new Vector3(0.24f, 1.05f, 0.56f), 0.015f, 0.015f, 6);
            b.Tube(1, new Vector3(-0.025f, 0.1f, 0.5f), new Vector3(0.025f, 0.1f, 0.5f), 0.1f, 0.1f, 10, 1, 1, true);
            b.Tube(1, new Vector3(-0.025f, 0.1f, -0.44f), new Vector3(0.025f, 0.1f, -0.44f), 0.1f, 0.1f, 10, 1, 1, true);
            var go = NBStreetKit.Obj("DeadScooter", parent, b.Build("Scooter" + pos.z), new[] { NBStreetKit.MatTex("ST_ScooterGrey", null, Vector2.one, new Color(0.3f, 0.32f, 0.3f), 0.35f), NBStreetKit.MatTex("ST_Tyre", null, Vector2.one, new Color(0.04f, 0.04f, 0.04f), 0.2f) }, true);
            // lying on its side
            go.transform.position = pos + Vector3.up * 0.0f; go.transform.rotation = Quaternion.Euler(0, yaw, 84f);
            groundProps.Add(go.transform);
        }

        static void AddLeavesOn(Transform car, float w, float l, float top)
        {
            var b = new NBMeshB();
            b.Quad(0, new Vector3(w * 0.42f, top + 0.01f, -l * 0.3f), new Vector3(-w * 0.42f, top + 0.01f, -l * 0.3f), new Vector3(-w * 0.42f, top + 0.01f, l * 0.2f), new Vector3(w * 0.42f, top + 0.01f, l * 0.2f), 0.5f);
            var go = NBStreetKit.Obj("LeavesOnRoof", car, b.Build("LeavesOnRoof" + car.GetInstanceID()), new[] { NBStreetParts.mLeafDecal }, false, true, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
        }


        // ======================= real abandoned vehicles (headless-Blender models, see Vehicles/SOURCES.md) =======================
        const string VehDir = NBStreetKit.ThirdDir + "/Vehicles";

        /// Places a vehicle model with its long axis along the given yaw, wheels (lowest point) on the ground.
        static GameObject Vehicle(string file, Transform parent, Vector3 pos, float yaw, float roll = 0f)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehDir}/{file}.glb");
            if (src == null) { Debug.LogWarning("NB street: vehicle missing " + file); return null; }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var root = new GameObject(file); root.transform.SetParent(parent, false);
            inst.transform.SetParent(root.transform, false);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
            var rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) { Object.DestroyImmediate(root); return null; }
            var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
            if (b.size.x > b.size.z) { inst.transform.localRotation = Quaternion.Euler(0, 90f, 0); b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds); }
            inst.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z);
            var col = root.AddComponent<BoxCollider>(); col.center = new Vector3(0, b.size.y * 0.5f, 0); col.size = new Vector3(Mathf.Min(b.size.x, b.size.z), b.size.y, Mathf.Max(b.size.x, b.size.z)) * 0.95f;
            root.transform.position = pos; root.transform.rotation = Quaternion.Euler(0, yaw, roll);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            foreach (var r in rends) r.shadowCastingMode = ShadowCastingMode.On;
            groundProps.Add(root.transform);
            Debug.Log($"NB street: vehicle {file} size {b.size}");
            return root;
        }

        // ======================= the driverless bus =======================
        // ======================= the CCTV epilogue =======================
        static void BuildEpilogue(Transform root, Story s)
        {
            var g = new GameObject("CctvCam"); g.transform.SetParent(root, false);
            // a street camera on a pole across the road: the left blocks' windows at an angle, the road, the bus leaving
            g.transform.position = new Vector3(1.5f, 8.5f, BusZ - 22f);
            g.transform.rotation = Quaternion.LookRotation(new Vector3(-13f, 5.5f, BusZ + 8f) - g.transform.position);
            var cam = g.AddComponent<Camera>(); cam.fieldOfView = 72f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 1700f; cam.enabled = false;
            cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor; cam.backgroundColor = FogColor;
            var cd = g.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true;
            s.cctv = cam;
            string pp = NBStreetKit.Root + "/ST_PostCctv.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(pp) != null) AssetDatabase.DeleteAsset(pp);
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var ca = prof.Add<ColorAdjustments>(true); ca.saturation.Override(-100f); ca.contrast.Override(26f); ca.postExposure.Override(2.3f);
            var ld = prof.Add<LensDistortion>(true); ld.intensity.Override(-0.42f); ld.scale.Override(0.92f);
            var fg = prof.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Large02); fg.intensity.Override(0.85f); fg.response.Override(0.5f);
            var vg = prof.Add<Vignette>(true); vg.intensity.Override(0.45f);
            var chr = prof.Add<ChromaticAberration>(true); chr.intensity.Override(0.35f);
            AssetDatabase.CreateAsset(prof, pp);
            foreach (var comp in prof.components) { comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(comp, prof); }   // or they are lost in the player
            AssetDatabase.SaveAssets();
            var vol = new GameObject("PostFX_Cctv").AddComponent<Volume>(); vol.transform.SetParent(root, false);
            vol.isGlobal = true; vol.priority = 10f; vol.weight = 0f; vol.sharedProfile = prof;
            s.cctvVol = vol;
            // a lit window with a ZARYA robot silhouette for many windows of every block (all hidden until the epilogue)
            // a dim warm-grey room with a ZARYA-UY standing at the glass, facing out (Tools/street/win_robot.py)
            var wt = Tx("win_robot.png");
            var litM = NBStreetKit.MatTex("ST_WinRobotLit", wt, Vector2.one, new Color(0.25f, 0.23f, 0.2f), 0.6f, null, Color.white * 0.42f, wt);
            var wb = new NBMeshB();
            wb.Quad(0, new Vector3(0.6f, 0, 0), new Vector3(-0.6f, 0, 0), new Vector3(-0.6f, 1.35f, 0), new Vector3(0.6f, 1.35f, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), Vector3.back);
            var wmesh = NBStreetKit.Save(wb.Build("WindowRobot"));
            var grp = NBStreetKit.Group("WindowRobots", root).transform;
            var order = new List<GameObject>();
            foreach (var (t, info) in blocks)
            {
                int bays = Mathf.RoundToInt(info.length / NBStreetParts.BayW);
                for (int bay = 0; bay < bays; bay++)
                    for (int fl = 0; fl < 5; fl++)
                    {
                        if (rng.NextDouble() > 0.42) continue;
                        float lx = (bay + 0.5f) * NBStreetParts.BayW, ly = NBStreetParts.Plinth + fl * NBStreetParts.FloorH + 0.65f;
                        var go = new GameObject("WindowRobot"); go.transform.SetParent(grp, false);
                        go.transform.position = t.TransformPoint(new Vector3(lx, ly, -0.05f)); go.transform.rotation = t.rotation;
                        go.AddComponent<MeshFilter>().sharedMesh = wmesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = new[] { litM };
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        order.Add(go);
                    }
            }
            // light up in a random order
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            s.windowRobots = order;
        }

        // ======================= wiring =======================
        static void WireStory(Story s, NBStreetGame game, Transform gameRoot)
        {
            game.storyGlimpse = true;
            game.factoryDoorSpawn = s.spawn;
            game.ending = NBStreetGame.EndingMode.Bus;
            var bg = new GameObject("StreetBeats"); bg.transform.SetParent(gameRoot, false);
            var beats = bg.AddComponent<NBStreetBeats>();
            beats.game = game;
            beats.doorL = s.doorL; beats.doorR = s.doorR; beats.fingers = s.fingers; beats.doorDust = s.doorDust;
            beats.doorHit = Pick("Recorded/nb_rec_hatch_close_01.ogg", "Ambience/nb_os_door_slam_far.ogg");
            beats.gate = s.gate; beats.gateClip = Pick("Recorded/nb_rec_shutter_open_01.ogg", "Ambience/nb_os_metal_creak_01.ogg");
            beats.horn = s.horn; beats.hornBed = Pick("Ambience/nb_os_loudspeaker_far.ogg"); beats.sirenFar = Pick("Ambience/nb_os_siren_far.ogg");
            beats.crashWindow = s.crashWindow; beats.windowIntact = s.windowIntact; beats.windowBroken = s.windowBroken; beats.glassBurst = s.glassBurst;
            beats.crashClip = Pick("Ambience/nb_os_glass_crash_far.ogg", "Ambience/nb_os_door_slam_far.ogg");
            beats.carLights = s.carLights; beats.carLenses = s.carLenses; beats.carRobotMark = s.carRobotMark;
            beats.sting = Pick("Scare/nb_scare_sting_02.ogg", "Scare/nb_scare_sting_01.ogg");
            beats.windowLit = s.windowLit; beats.windowDark = s.windowDark;
            beats.phone = s.phone; beats.servo = Pick("Recorded/nb_rec_servo_01.ogg");
            game.beats = beats;
            var eg = new GameObject("StreetEnding"); eg.transform.SetParent(gameRoot, false);
            var e = eg.AddComponent<NBStreetEnding>();
            e.seat = s.seat; e.sitBreath = Pick("Scare/nb_breath_hold_release.ogg");
            e.phone = s.phone;
            e.bus = s.bus; e.busStartPos = s.busStart; e.busStopPos = s.busStop; e.doorL = s.busDoorL; e.doorR = s.busDoorR;
            e.headLights = s.busHead; e.interior = s.busInterior; e.interiorLamps = s.busLamps;
            e.standPoint = s.standPoint; e.robotSeat = s.robotSeat; e.robotMirror = s.robotMirror; e.reflection = s.busReflection;
            e.busBody = s.busBody; e.seatPoint = s.busSeatPoint; e.doorOut = s.busDoorOut; e.doorIn = s.busDoorIn; e.aisle = s.busAisle; e.pole = s.busPole;
            e.face = s.busFace; e.display = s.busDisplay; e.displayNext = Tx("bus_next.png");
            e.busIdle = Pick("Ambience/nb_src_bus_idle.ogg"); e.busDoor = Pick("Ambience/nb_os_bus_door.ogg");
            e.busArrive = Pick("Ambience/nb_os_bus2040_arrive.ogg"); e.busDepart = Pick("Ambience/nb_os_bus2040_depart.ogg"); e.busKneel = Pick("Ambience/nb_os_bus2040_kneel.ogg");
            e.busDoorOpen = Pick("Ambience/nb_os_bus2040_door_open.ogg"); e.busDoorClose = Pick("Ambience/nb_os_bus2040_door_close.ogg");
            e.busInterior = Pick("Ambience/nb_src_bus2040_interior.ogg"); e.busChime = Pick("Ambience/nb_os_bus2040_chime.ogg");
            e.partition = s.busPartition; e.doorCrack = s.busDoorCrack; e.streetSweep = s.busSweep;
            BuildChase(e, gameRoot);
            e.cctvCam = s.cctv; e.cctvVolume = s.cctvVol; e.windowRobots = s.windowRobots.ToArray();
            // robots off: the epilogue's windows are plain warm rooms behind tulle (no figure)
            e.windowEmpty = NBStreetKit.MatTex("ST_WinEmptyLit", Tx("win_lit.png"), Vector2.one, new Color(0.3f, 0.28f, 0.25f), 0.3f, null, Color.white * 1.15f, Tx("win_lit.png"));   // frame, curtains, lamp glow: reads through CCTV grain
            game.endingSeq = e;
            var audio = Object.FindFirstObjectByType<NBStreetAudio>();
            if (audio != null) { audio.geiger = Pick("Ambience/nb_src_geiger.ogg"); audio.geigerSpots = System.Array.FindAll(s.geigerSpots, t => t != null); }
            string[] slots = { "Ambience/nb_os_crow_caw_01.ogg", "Ambience/nb_os_crows_takeoff_01.ogg", "Ambience/nb_os_dog_whine_far_01.ogg", "Ambience/nb_src_sheet_metal_flap.ogg", "Ambience/nb_os_glass_shatter_far.ogg", "Ambience/nb_os_bus2040_arrive.ogg" };
            foreach (var sl in slots) if (Pick(sl) == null) Debug.Log("NB street audio slot empty (clip missing): " + sl);
            Debug.Log($"NB street story: spawn={s.spawn.position} bus stop={s.busStop} window robots={s.windowRobots.Count}");
        }
    }
}
