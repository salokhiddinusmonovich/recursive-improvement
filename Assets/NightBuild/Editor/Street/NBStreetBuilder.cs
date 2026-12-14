using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightBuild.EditorTools
{
    /// Builds Assets/NightBuild/Scenes/Street.unity: the v1 finale, a dead Soviet street at night.
    /// The player leaves the gate of a big research factory (NII "Zarya"), walks ~200 m past khrushchevka blocks
    /// to the bus stop. Batch:
    ///   Unity -batchmode -projectPath . -executeMethod NightBuild.EditorTools.NBStreetBuilder.BuildBatch -quit
    ///   Unity -batchmode -projectPath . -executeMethod NightBuild.EditorTools.NBStreetBuilder.StillsBatch -quit   (needs a GPU: no -nographics)
    public static partial class NBStreetBuilder
    {
        public const string ScenePath = "Assets/NightBuild/Scenes/Street.unity";
        const string AudioDir = NBStreetKit.ThirdDir + "/Audio";

        // layout (metres). Street runs along +Z, road centred on x = 0, gate at z = 0.
        public const float RoadHalf = 3.5f, CurbW = 0.2f, WalkW = 2.8f, BusZ = 200f, StreetEnd = 300f;
        public const float LeftFront = -13.5f;
        const float BusOvershoot = 11f;
        const int HuntBay = 3;                       // khrushchevka 1 (z 96): the open, dark entrance of the courtyard hunt (z 107.2)
        const int BreachBay = 15;                     // khrushchevka 2 (z 178): its entrance at z 227.6        // khrushchevka facades (left side)
        static float WalkInL => -(RoadHalf + CurbW + WalkW);   // -6.5
        static float WalkInR => RoadHalf + CurbW + WalkW;      //  6.5

        static readonly List<Transform> groundProps = new List<Transform>();
        static readonly List<(Transform t, NBStreetParts.BlockInfo info)> blocks = new List<(Transform, NBStreetParts.BlockInfo)>();
        static System.Random rng;
        static float Rf() => (float)rng.NextDouble();
        static float Rr(float a, float b) => a + (b - a) * Rf();

        [MenuItem("NightBuild/Build Street")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void BuildBatch()
        {
            int code = 0;
            try { Build(); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void Build()
        {
            var t0 = System.DateTime.Now;
            rng = new System.Random(1983);
            groundProps.Clear(); blocks.Clear();
            AssetDatabase.Refresh();
            NBStreetKit.Begin();
            NBStreetParts.MakeMaterials();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetupRender();

            var world = NBStreetKit.Group("World").transform;
            var ground = NBStreetKit.Group("Ground", world).transform;
            var props = NBStreetKit.Group("Props", world).transform;
            var buildings = NBStreetKit.Group("Buildings", world).transform;
            var trees = NBStreetKit.Group("Trees", world).transform;
            var lightsG = NBStreetKit.Group("StreetLights", world).transform;
            var fx = new GameObject("FX").transform; fx.SetParent(world, false);

            BuildGround(ground);
            var lamps = BuildStreetLights(lightsG, fx, out var spots, out var busLamp);
            BuildFactory(world);
            BuildBlocks(buildings, props, lightsG);
            BuildRightSide(buildings, props);
            BuildTrees(trees);
            BuildClutter(props);
            BuildSketchfab(props);
            BuildFog(fx);
            BuildBounds(world);
            var story = BuildStory(world, props, fx, lamps);

            // ---------- player ----------
            var player = MakePlayer(story.spawn.position, 0f);

            // ---------- robot ----------
            // UNIT-7 stays locked in the factory (salokh's choice); it is kept in the scene, disabled, for the
            // switchable escape path. The street's robot is a ZARYA-UY home robot; another one rides the bus.
            var unit7 = MakeRobot();
            var robot = MakeZaryaRobot("ZARYA_UY", false);
            var rider = MakeZaryaRobot("ZARYA_UY_Bus", true);
            BuildZaryaMoments(world, props, story.windowRobots);

            // ---------- game ----------
            var gameGo = new GameObject("StreetGame");
            var game = gameGo.AddComponent<NBStreetGame>();
            game.player = player; game.robot = robot; game.unit7 = unit7; game.zarya = robot; game.unit7EscapesLater = false;
            game.lamps = lamps.ToArray(); game.robotSpots = spots.ToArray(); game.busLamp = busLamp;
            var bs = new GameObject("BusStopPoint").transform; bs.SetParent(gameGo.transform, false); bs.position = new Vector3(6.2f, 0.15f, BusZ + 0.8f);
            game.busStop = bs;
            var km = new GameObject("KillMark").transform; km.SetParent(gameGo.transform, false); km.position = bs.position + Vector3.back * 1.5f;
            game.killMark = km;
            var hid = new GameObject("RobotHidden").transform; hid.SetParent(gameGo.transform, false); hid.position = new Vector3(0, -40f, -200f);
            game.hiddenSpot = hid;
            MakeAudio(gameGo.transform, robot);
            unit7.steps = rider.steps = robot.steps; unit7.servo = rider.servo = robot.servo;
            WireStory(story, game, gameGo.transform);
            if (game.endingSeq != null) game.endingSeq.busRider = rider;

            // ---------- check, bake, save ----------
            FixStaticBatching();
            Physics.SyncTransforms();
            ValidateGround(true);
            CheckInsideOutWalls();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            BakeNav();
            BakeReflections();
            BakeOcclusion();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            NBStreetKit.End();
            AddToBuildSettings();
            Debug.Log($"NB street: built in {(System.DateTime.Now - t0).TotalSeconds:0}s, meshes={NBStreetKit.MeshCount}");
        }

        /// Static batching broke big generated meshes in the player (walls of the panel blocks and the factory halls
        /// vanished; only seams/frames drew; the block that wasn't batching-static was fine). Keep every other static flag
        /// (occlusion, GI, navigation) but never static-batch a big or 32-bit-index mesh; URP's SRP batcher covers it.
        static void FixStaticBatching()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbKeepBatching") >= 0) { Debug.Log("NB street: static batching left as is (-nbKeepBatching)"); return; }
            int n = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var m = mf.sharedMesh; if (m == null) continue;
                var go = mf.gameObject;
                var f = GameObjectUtility.GetStaticEditorFlags(go);
                if ((f & StaticEditorFlags.BatchingStatic) == 0) continue;
                if (m.vertexCount > 16000 || m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 || m.subMeshCount > 8)
                {
                    GameObjectUtility.SetStaticEditorFlags(go, f & ~StaticEditorFlags.BatchingStatic); n++;
                }
            }
            Debug.Log($"NB street: static batching off for {n} big meshes");
        }

        // ======================= rendering, sky, post =======================
        public static readonly Color FogColor = new Color(0.075f, 0.08f, 0.088f);

        static void SetupRender()
        {
            var skyShader = Shader.Find("NightBuild/NightSky");
            if (skyShader != null)
            {
                string sp = NBStreetKit.Root + "/ST_NightSky.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(sp) != null) AssetDatabase.DeleteAsset(sp);
                var sky = new Material(skyShader);
                sky.SetColor("_Horizon", FogColor);
                AssetDatabase.CreateAsset(sky, sp);
                RenderSettings.skybox = sky;
            }
            else RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.30f, 0.33f, 0.36f);   // brighter: walls no lamp reaches must still read against the night sky
            RenderSettings.ambientEquatorColor = new Color(0.23f, 0.24f, 0.245f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.125f, 0.12f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.024f;
            RenderSettings.fogColor = FogColor;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0f;
            Lightmapping.bakedGI = false; Lightmapping.realtimeGI = false;

            // moonlight through overcast: very dim, cold, no shadows
            var moon = new GameObject("SkyLight").AddComponent<Light>();
            moon.type = LightType.Directional; moon.color = new Color(0.55f, 0.62f, 0.78f); moon.intensity = 0.28f;
            moon.shadows = LightShadows.None; moon.transform.rotation = Quaternion.Euler(38f, 140f, 0f);
            RenderSettings.sun = moon;
            // the ambient/fog are re-applied at runtime: with no baked lighting data the ambient probe is lost when the
            // main game loads Street with LoadSceneAsync (unlit walls then come out fog-coloured, i.e. "see-through")
            {
                var amb = new GameObject("StreetAmbient").AddComponent<NBStreetAmbient>();
                amb.sky = RenderSettings.ambientSkyColor; amb.equator = RenderSettings.ambientEquatorColor; amb.ground = RenderSettings.ambientGroundColor;
                amb.fog = true; amb.fogMode = RenderSettings.fogMode; amb.fogColor = RenderSettings.fogColor; amb.fogDensity = RenderSettings.fogDensity;
                amb.skybox = RenderSettings.skybox;
            }

            const string dir = NBStreetKit.Root;
            string pp = dir + "/ST_Post.asset";
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(pp) != null) AssetDatabase.DeleteAsset(pp);
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
            var ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(2.45f); ca.contrast.Override(20f); ca.saturation.Override(-8f);   // readable, not mud: colour kept, contrast up
            ca.colorFilter.Override(Color.white);
            var wb = prof.Add<WhiteBalance>(true); wb.temperature.Override(-3f); wb.tint.Override(-2f);   // cold, a touch of Pripyat green
            // cool blue-grey lift in the shadows, never pure black; sodium pools stay warm (no green cast)
            var lgg = prof.Add<LiftGammaGain>(true); lgg.lift.Override(new Vector4(0.98f, 1.0f, 1.02f, 0.04f)); lgg.gain.Override(new Vector4(1f, 1f, 1f, -0.06f));
            var smh = prof.Add<ShadowsMidtonesHighlights>(true); smh.shadows.Override(new Vector4(0.97f, 1.0f, 1.04f, 0.02f)); smh.highlights.Override(new Vector4(1.12f, 1.0f, 0.84f, 0.03f));
            var vig = prof.Add<Vignette>(true); vig.intensity.Override(0.28f); vig.smoothness.Override(0.55f);
            var fg = prof.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Thin2); fg.intensity.Override(0.16f); fg.response.Override(0.75f);
            var bl = prof.Add<Bloom>(true); bl.threshold.Override(1.8f); bl.intensity.Override(0.1f); bl.scatter.Override(0.6f); bl.tint.Override(new Color(1f, 0.78f, 0.55f));   // sodium lamps bleed warm into the fog
            // the look: warm sodium pools against cold blue-green shadows (Soviet night, Chernobyl stills)
            var st = prof.Add<SplitToning>(true); st.shadows.Override(new Color(0.44f, 0.5f, 0.52f)); st.highlights.Override(new Color(1f, 0.66f, 0.36f)); st.balance.Override(12f);   // grey-teal shadows, orange sodium
            var chr = prof.Add<ChromaticAberration>(true); chr.intensity.Override(0.05f);
            AssetDatabase.CreateAsset(prof, pp);
            foreach (var comp in prof.components) { comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(comp, prof); }   // or they are lost in the player
            AssetDatabase.SaveAssets();
            var vol = new GameObject("PostFX").AddComponent<Volume>();
            vol.isGlobal = true; vol.sharedProfile = prof;
        }

        // ======================= ground =======================
        static void BuildGround(Transform g)
        {
            var P = NBStreetParts.mAsphalt;
            float z0 = -14f, z1 = StreetEnd;
            // the road (one long slab), top at y = 0, buried 0.3
            var b = new NBMeshB();
            b.Box(0, new Vector3(-RoadHalf, -0.3f, z0), new Vector3(RoadHalf, 0f, z1), 1f);
            Obj("Road", g, b, NBStreetParts.mAsphalt);

            // curbs (whitewash-worn concrete), broken in a few places; sidewalks; lawns
            foreach (int side in new[] { -1, 1 })
            {
                var cb = new NBMeshB();
                float cx0 = side < 0 ? -RoadHalf - CurbW : RoadHalf, cx1 = cx0 + CurbW;
                for (float z = 0f; z < z1; z += 1.0f)
                {
                    if (rng.NextDouble() < 0.025) { cb.Box(0, new Vector3(cx0, -0.3f, z), new Vector3(cx1, 0.06f, z + 0.98f)); continue; } // sunk, broken piece
                    float tilt = (Rf() - 0.5f) * 0.02f;
                    cb.Box(0, new Vector3(cx0, -0.3f, z), new Vector3(cx1, 0.15f + tilt, z + 0.98f));
                }
                Obj(side < 0 ? "CurbL" : "CurbR", g, cb, NBStreetParts.mCurb);

                float w0 = side < 0 ? WalkInL : RoadHalf + CurbW, w1 = side < 0 ? -RoadHalf - CurbW : WalkInR;
                var wb = new NBMeshB();
                wb.Box(0, new Vector3(w0, -0.3f, 0f), new Vector3(w1, 0.12f, z1), 1f);
                Obj(side < 0 ? "WalkL" : "WalkR", g, wb, NBStreetParts.mPavers);
            }
            // lawns / courtyard ground on both sides (slightly lower than the walk)
            var lb = new NBMeshB();
            lb.Box(0, new Vector3(-90f, -0.4f, 0f), new Vector3(WalkInL, 0.08f, z1 + 60f), 1f);
            lb.Box(0, new Vector3(WalkInR, -0.4f, 0f), new Vector3(90f, 0.08f, z1 + 60f), 1f);
            Obj("Lawns", g, lb, NBStreetParts.mLawn);
            // road beyond the end, into the fog
            var rb = new NBMeshB(); rb.Box(0, new Vector3(-RoadHalf - 3f, -0.3f, z1), new Vector3(RoadHalf + 3f, 0.0f, z1 + 60f), 1f);
            Obj("RoadFar", g, rb, NBStreetParts.mAsphalt);
            // factory yard (concrete slabs) behind the fence
            var yb = new NBMeshB(); yb.Box(0, new Vector3(-90f, -0.3f, -120f), new Vector3(90f, 0.0f, 0f), 1f);
            Obj("FactoryYard", g, yb, NBStreetParts.mYard);

            // asphalt patches, puddles, leaf drifts along the curbs, mud on the lawns
            var pb = new NBMeshB();
            for (int i = 0; i < 26; i++)
            {
                float z = Rr(-8f, z1 - 10f), x = Rr(-RoadHalf + 0.4f, RoadHalf - 1.6f), w = Rr(0.8f, 2.6f), l = Rr(1f, 4f);
                pb.Box(0, new Vector3(x, -0.05f, z), new Vector3(Mathf.Min(x + w, RoadHalf - 0.05f), 0.006f, z + l), 1f);
            }
            Obj("AsphaltPatches", g, pb, NBStreetParts.mAsphaltPatch, false);
            var pud = new NBMeshB();
            for (int i = 0; i < 40; i++)
            {
                float z = i < 11 ? Rr(-3f, 3f) + new[] { 8f, 38f, 68f, 98f, 128f, 158f, 186f, 201.5f, 228f, 258f, 288f }[i] : Rr(-6f, z1 - 10f);   // one under every lamp, so the pools reflect
                bool edge = Rf() < 0.6f;
                float x = edge ? (Rf() < 0.5f ? -RoadHalf + Rr(0.2f, 1f) : RoadHalf - Rr(0.4f, 1.2f)) : Rr(-2.5f, 2.5f);
                float s = Rr(0.8f, 2.6f);
                float y = 0.009f;
                pud.Quad(0, new Vector3(x - s, y, z - s * 0.7f), new Vector3(x - s, y, z + s * 0.7f), new Vector3(x + s, y, z + s * 0.7f), new Vector3(x + s, y, z - s * 0.7f), 0f);
                UV01(pud);
            }
            var pudGo = Obj("Puddles", g, pud, NBStreetParts.mPuddle, false);
            pudGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var lv = new NBMeshB();
            for (int i = 0; i < 170; i++)
            {
                float z = Rr(-14f, z1 - 4f);
                int where = rng.Next(4);
                float x, y, w, l = Rr(1.5f, 5f);
                if (where == 0) { x = -RoadHalf + 0.05f; y = 0.012f; w = Rr(0.3f, 0.8f); }                 // gutter left
                else if (where == 1) { x = RoadHalf - 0.05f - 0.8f; y = 0.012f; w = Rr(0.3f, 0.8f); }        // gutter right
                else if (where == 2) { x = WalkInL + Rr(0, 1.5f); y = 0.125f; w = Rr(0.8f, 1.6f); }          // sidewalk
                else { x = Rr(LeftFront + 1f, WalkInL - 2f); y = 0.085f; w = Rr(1.5f, 4f); }                  // lawn
                lv.Quad(0, new Vector3(x, y, z), new Vector3(x, y, z + l), new Vector3(x + w, y, z + l), new Vector3(x + w, y, z), 0f);
                var n = lv.uv.Count; float u = w / 3f, vv = l / 3f;
                lv.uv[n - 4] = new Vector2(0, 0); lv.uv[n - 3] = new Vector2(0, vv); lv.uv[n - 2] = new Vector2(u, vv); lv.uv[n - 1] = new Vector2(u, 0);
            }
            var lvGo = Obj("LeafDrifts", g, lv, NBStreetParts.mLeafDecal, false);
            // litter: scraps of paper and cardboard along the gutters and walks
            var lt = new NBMeshB();
            for (int i = 0; i < 220; i++)
            {
                float z = Rr(-4f, z1 - 4f); int where = rng.Next(3);
                float x = where == 0 ? Rr(-RoadHalf + 0.05f, -RoadHalf + 0.6f) : where == 1 ? Rr(RoadHalf - 0.6f, RoadHalf - 0.05f) : (Rf() < 0.5f ? Rr(WalkInL + 0.2f, -RoadHalf - CurbW - 0.2f) : Rr(RoadHalf + CurbW + 0.2f, WalkInR - 0.2f));
                float y = where == 2 ? 0.124f : 0.013f, sx = Rr(0.08f, 0.28f), sz = Rr(0.06f, 0.22f), a = Rr(0, 360) * Mathf.Deg2Rad;
                Vector3 c = new Vector3(x, y, z), ux = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * sx, uz = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * sz;
                lt.Quad(0, c - ux - uz, c - ux + uz, c + ux + uz, c + ux - uz, 0f);
                int ln = lt.uv.Count; float u0 = Rf() * 0.8f, v0 = Rf() * 0.8f;
                lt.uv[ln - 4] = new Vector2(u0, v0); lt.uv[ln - 3] = new Vector2(u0, v0 + 0.2f); lt.uv[ln - 2] = new Vector2(u0 + 0.2f, v0 + 0.2f); lt.uv[ln - 1] = new Vector2(u0 + 0.2f, v0);
            }
            var ltGo = Obj("Litter", g, lt, NBStreetParts.mPaper, false);
            ltGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            lvGo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            // broken sidewalk: missing slabs show mud
            var md = new NBMeshB();
            for (int i = 0; i < 26; i++)
            {
                float z = Rr(2f, z1 - 4f); bool left = Rf() < 0.5f;
                float x = left ? Rr(WalkInL + 0.2f, -RoadHalf - CurbW - 1.2f) : Rr(RoadHalf + CurbW + 0.2f, WalkInR - 1.2f);
                float w = Rr(0.5f, 1.2f), l = Rr(0.5f, 1.5f);
                md.Box(0, new Vector3(x, 0.0f, z), new Vector3(x + w, 0.128f, z + l), 1f);
            }
            Obj("WalkMud", g, md, NBStreetParts.mMud, false);
            // under-tree leaf beds on the lawns
            var lb2 = new NBMeshB();
            for (int i = 0; i < 18; i++)
            {
                float z = Rr(5f, z1 - 10f), x = Rr(LeftFront + 0.5f, WalkInL - 3f), w = Rr(2f, 5f), l = Rr(3f, 9f);
                lb2.Box(0, new Vector3(x, 0.0f, z), new Vector3(x + w, 0.09f, z + l), 1f);
            }
            Obj("LeafBeds", g, lb2, NBStreetParts.mLeavesGround, false);
            // manholes
            for (int i = 0; i < 6; i++)
            {
                Vector3 p = new Vector3(Rr(-1.8f, 1.8f), 0f, 15f + i * 42f + Rr(-6, 6));
                { var dm = new NBMeshB(); dm.Disc(0, p + Vector3.up * 0.004f, 0.34f, 18); Obj("Manhole", g, dm, NBStreetParts.mSteelDark, false); }
            }
        }

        static void UV01(NBMeshB b)
        {
            int n = b.uv.Count;
            b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(0, 1); b.uv[n - 2] = new Vector2(1, 1); b.uv[n - 1] = new Vector2(1, 0);
        }

        static GameObject Obj(string name, Transform parent, NBMeshB b, Material m, bool collider = true)
        {
            var mats = new Material[Mathf.Max(1, b.SubCount)];
            for (int i = 0; i < mats.Length; i++) mats[i] = m;
            return NBStreetKit.Obj(name, parent, b.Build(name), mats, collider);
        }

        // ======================= street lights =======================
        static List<NBStreetLamp> BuildStreetLights(Transform parent, Transform fx, out List<Transform> spots, out NBStreetLamp busLamp)
        {
            var list = new List<NBStreetLamp>(); spots = new List<Transform>(); busLamp = null;
            var spotRoot = new GameObject("RobotSpots").transform; spotRoot.SetParent(parent, false);
            var gq = new NBMeshB();
            gq.Quad(0, new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0), 0f);
            { int gn = gq.uv.Count; gq.uv[gn - 4] = new Vector2(0, 0); gq.uv[gn - 3] = new Vector2(1, 0); gq.uv[gn - 2] = new Vector2(1, 1); gq.uv[gn - 1] = new Vector2(0, 1); }
            var glowMesh = NBStreetKit.Save(gq.Build("Glow"));
            var glowRoot = new GameObject("LampGlows").transform; glowRoot.SetParent(fx, false);
            var gfc = glowRoot.gameObject.AddComponent<NBFogCards>(); gfc.fadeNear = 0f; gfc.fadeFar = 0.01f; gfc.fade = false;
            // light cones: vertical cards from the head to the ground, turned to the camera around Y
            var bq = new NBMeshB();
            bq.Quad(0, new Vector3(-0.5f, -1f, 0), new Vector3(0.5f, -1f, 0), new Vector3(0.5f, 0f, 0), new Vector3(-0.5f, 0f, 0), 0f);
            { int bn = bq.uv.Count; bq.uv[bn - 4] = new Vector2(0, 0); bq.uv[bn - 3] = new Vector2(1, 0); bq.uv[bn - 2] = new Vector2(1, 1); bq.uv[bn - 1] = new Vector2(0, 1); }
            var beamMesh = NBStreetKit.Save(bq.Build("Beam"));
            var beamRoot = new GameObject("LampBeams").transform; beamRoot.SetParent(fx, false);
            var bfc = beamRoot.gameObject.AddComponent<NBFogCards>(); bfc.fade = false;
            var wireB = new NBMeshB();
            Vector3 prevTop = Vector3.zero; bool hasPrev = false;
            float[] zs = { 8f, 38f, 68f, 98f, 128f, 158f, 186f, BusZ + 1.5f, 228f, 258f, 288f };
            for (int i = 0; i < zs.Length; i++)
            {
                float z = zs[i];
                float x = RoadHalf + CurbW + 0.45f;              // on the right walk, near the curb
                var go = NBStreetParts.Lamp("Lamp_" + i, parent, new Vector3(x, 0f, z), -90f, 8.6f, 2.1f, out var lensLocal, out var lensGo);
                var lamp = go.AddComponent<NBStreetLamp>();
                Vector3 lensW = go.transform.TransformPoint(lensLocal);
                var lg = new GameObject("Light"); lg.transform.SetParent(go.transform, false);
                lg.transform.position = lensW + Vector3.down * 0.05f;
                lg.transform.rotation = Quaternion.LookRotation(Vector3.down + Vector3.left * 0.12f, Vector3.forward);
                var L = lg.AddComponent<Light>();
                L.type = LightType.Spot; L.spotAngle = 104f; L.innerSpotAngle = 38f; L.range = 17f;
                L.intensity = 240f; L.color = new Color(1f, 0.72f, 0.45f);
                var sw = lg.AddComponent<NBWindSway>(); sw.axis = Vector3.right; sw.amplitude = 1.6f; sw.period = 3.4f + i * 0.13f; sw.gust = 0.8f;   // the head rocks in the wind: pools breathe
                L.shadows = LightShadows.None; L.shadowStrength = 0.85f; L.shadowBias = 0.04f; L.shadowNormalBias = 0.5f;
                L.renderMode = LightRenderMode.ForcePixel;
                var ld = lg.AddComponent<UniversalAdditionalLightData>(); ld.usePipelineSettings = false;
                lamp.lightSrc = L;
                lamp.lens = new[] { (Renderer)lensGo.GetComponent<MeshRenderer>() };
                lamp.emission = new Color(1f, 0.55f, 0.18f) * 3f;
                // soft halo around the lens (camera-facing sprite, fades with the lamp)
                var glow = new GameObject("Glow"); glow.transform.SetParent(glowRoot, false);
                glow.transform.position = lensW + Vector3.down * 0.1f;
                glow.transform.localScale = Vector3.one * 2.8f;
                glow.AddComponent<MeshFilter>().sharedMesh = glowMesh;
                var cr = glow.AddComponent<MeshRenderer>(); cr.sharedMaterial = NBStreetParts.mGlow; cr.shadowCastingMode = ShadowCastingMode.Off; cr.receiveShadows = false;
                lamp.beam = cr;
                // wide soft halo in the fog and a faint cone down to the ground
                var halo = new GameObject("Halo"); halo.transform.SetParent(glowRoot, false);
                halo.transform.position = lensW + Vector3.down * 0.3f; halo.transform.localScale = Vector3.one * 9f;
                halo.AddComponent<MeshFilter>().sharedMesh = glowMesh;
                var hr = halo.AddComponent<MeshRenderer>(); hr.sharedMaterial = NBStreetParts.mHalo; hr.shadowCastingMode = ShadowCastingMode.Off; hr.receiveShadows = false;
                var bm = new GameObject("Beam"); bm.transform.SetParent(beamRoot, false);
                bm.transform.position = lensW + Vector3.down * 0.05f; bm.transform.localScale = new Vector3(7.5f, lensW.y, 1f);
                bm.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                var br = bm.AddComponent<MeshRenderer>(); br.sharedMaterial = NBStreetParts.mBeam; br.shadowCastingMode = ShadowCastingMode.Off; br.receiveShadows = false;
                lamp.beams = new Renderer[] { hr, br };
                // modes: two flicker, one dead
                if (i == 2 || i == 5) { lamp.mode = NBStreetLamp.Mode.Flicker; lamp.flickerRate = i == 2 ? 0.8f : 1.3f; }
                if (i == 4) lamp.mode = NBStreetLamp.Mode.Dead;
                if (Mathf.Approximately(z, BusZ + 1.5f)) busLamp = lamp;
                list.Add(lamp);
                // where the robot stands under this lamp: in the near lane, a bit back from the pole
                var sp = new GameObject("Spot_" + i).transform; sp.SetParent(spotRoot, false);
                sp.position = new Vector3(lensW.x - 0.4f, 0f, z - 0.6f);
                spots.Add(sp);
                // wires from pole to pole
                Vector3 top = new Vector3(x, 8.1f, z);
                if (hasPrev) { NBStreetParts.Wire(wireB, 0, prevTop, top, 0.55f, 0.01f, 14); NBStreetParts.Wire(wireB, 0, prevTop + Vector3.up * 0.35f, top + Vector3.up * 0.35f, 0.5f, 0.008f, 14); }
                prevTop = top; hasPrev = true;
            }
            NBStreetKit.Obj("LampWires", parent, wireB.Build("LampWires"), new[] { NBStreetParts.mWire }, false, true, false);
            return list;
        }

        /// Box-projected reflection probes along the street, baked once: wet asphalt and puddles pick up the lamps softly.
        static void BakeReflections()
        {
            var root = new GameObject("ReflectionProbes");
            string dir = "Assets/NightBuild/Scenes/Street"; Directory.CreateDirectory(dir);
            int i = 0;
            for (float z = 10f; z < StreetEnd; z += 36f, i++)
            {
                var go = new GameObject("Probe_" + i); go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(0f, 1.6f, z);
                var p = go.AddComponent<ReflectionProbe>();
                p.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked; p.boxProjection = true;
                p.size = new Vector3(26f, 14f, 38f); p.center = new Vector3(0f, 4f, 0f);
                p.resolution = 128; p.hdr = true; p.intensity = 1f; p.blendDistance = 2f;
                p.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.SolidColor; p.backgroundColor = FogColor; p.farClipPlane = 120f;
                string path = $"{dir}/ReflectionProbe-{i}.exr";
                bool ok = Lightmapping.BakeReflectionProbe(p, path);
                if (ok) { AssetDatabase.ImportAsset(path); p.customBakedTexture = AssetDatabase.LoadAssetAtPath<Texture>(path); p.mode = UnityEngine.Rendering.ReflectionProbeMode.Custom; }
                else Debug.LogWarning("NB street: reflection probe bake failed at z=" + z);
            }
            Debug.Log($"NB street: {i} reflection probes baked");
        }

        static Light PointLight(string name, Transform parent, Vector3 pos, Color c, float intensity, float range)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.position = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            return l;
        }

        // ======================= factory =======================
        static void BuildFactory(Transform world)
        {
            var f = NBStreetKit.Group("Factory", world).transform;
            // fence along z = 0, gate opening x in [-4.6, 4.6]
            bool po2 = false; // reserved for a downloaded fence model; the generated panels look right and fit exactly
            if (!po2)
            {
                NBStreetParts.Fence("Fence_L", f, new Vector3(-84f, 0f, 0.1f), new Vector3(-5.2f, 0f, 0.1f));
                NBStreetParts.Fence("Fence_R", f, new Vector3(5.2f, 0f, 0.1f), new Vector3(84f, 0f, 0.1f));
            }
            // gate pillars (brick, plastered caps)
            foreach (float x in new[] { -4.9f, 4.9f })
            {
                var b = new NBMeshB();
                b.Box(0, new Vector3(x - 0.45f, -0.3f, -0.45f), new Vector3(x + 0.45f, 3.3f, 0.55f), 1f);
                b.Box(1, new Vector3(x - 0.55f, 3.3f, -0.55f), new Vector3(x + 0.55f, 3.5f, 0.65f), 1f, true);
                var go = NBStreetKit.Obj("GatePillar", f, b.Build("GatePillar"), new[] { NBStreetParts.mBrick, NBStreetParts.mSlab }, true);
            }
            // sliding gate, rolled most of the way open behind the right fence, on a rail
            var gate = NBStreetKit.Obj("SlidingGate", f, NBStreetParts.SlidingGate(8.6f, 2.3f), new[] { NBStreetParts.mRustRed }, true);
            gate.transform.position = new Vector3(2.6f, 0f, -0.55f);
            var rail = new NBMeshB(); rail.Box(0, new Vector3(-4.4f, -0.05f, -0.62f), new Vector3(14f, 0.02f, -0.48f));
            Obj("GateRail", f, rail, NBStreetParts.mSteelDark, false);
            // sign over the gate on two steel posts
            foreach (float x in new[] { -5.9f, 5.9f })
            {
                var pb = new NBMeshB(); pb.Box(0, new Vector3(x - 0.09f, -0.3f, 0.7f), new Vector3(x + 0.09f, 6.2f, 0.88f));
                Obj("SignPost", f, pb, NBStreetParts.mSteelDark);
            }
            var sign = NBStreetParts.SignPlate("Sign_NII", f, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_nii.png"), 9.6f, 1.2f, 0.06f);
            sign.transform.position = new Vector3(0f, 5.55f, 0.76f);
            sign.transform.rotation = Quaternion.Euler(0, 180f, 0);   // reads from the street side... and from the yard it's the back
            var sign2 = NBStreetParts.SignPlate("Sign_NII_Back", f, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_nii.png"), 9.6f, 1.2f, 0.06f);
            sign2.transform.position = new Vector3(0f, 5.55f, 0.70f);
            var noEntry = NBStreetParts.SignPlate("Sign_NoEntry", f, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_noentry.png"), 1.8f, 0.28f, 0.02f);
            noEntry.transform.position = new Vector3(8.5f, 1.7f, 0.25f); noEntry.transform.rotation = Quaternion.Euler(0, 180, 0);
            // guard booth (checkpoint) inside, left of the gate, with a lit window
            var booth = NBStreetParts.Booth("GuardBooth", f, new Vector3(4.2f, 2.9f, 3.2f), NBStreetParts.mBrickWhite, NBStreetParts.mLit[1], 2, true);
            booth.transform.position = new Vector3(-6.0f, 0f, -2.2f); booth.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var cp = NBStreetParts.SignPlate("Sign_Checkpoint", f, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_checkpoint.png"), 2.2f, 0.42f, 0.03f);
            cp.transform.position = new Vector3(-6.05f + 0.02f, 3.35f, -4.3f); cp.transform.rotation = Quaternion.Euler(0, 90f, 0);
            PointLight("BoothLamp", f, new Vector3(-5.6f, 3.1f, -4.3f), new Color(1f, 0.82f, 0.55f), 5f, 9f);
            var bulb = new NBMeshB(); bulb.Box(0, new Vector3(-5.75f, 3.0f, -4.4f), new Vector3(-5.55f, 3.15f, -4.2f));
            NBStreetKit.Obj("BoothBulb", f, bulb.Build("BoothBulb"), new[] { NBStreetParts.mBulb }, false, true, false);
            // pipe bridge over the factory road
            var pipes = new NBMeshB();
            foreach (float x in new[] { -7.5f, 7.5f })
            {
                pipes.Box(1, new Vector3(x - 0.15f, -0.3f, -14.15f), new Vector3(x + 0.15f, 5.6f, -13.85f));
                pipes.Box(1, new Vector3(x - 0.6f, 5.3f, -14.5f), new Vector3(x + 0.6f, 5.45f, -13.5f));
            }
            pipes.Tube(0, new Vector3(-60f, 5.85f, -14.25f), new Vector3(60f, 5.85f, -14.25f), 0.38f, 0.38f, 12, 3f, 0.5f);
            pipes.Tube(0, new Vector3(-60f, 5.7f, -13.55f), new Vector3(60f, 5.7f, -13.55f), 0.22f, 0.22f, 10, 2f, 0.5f);
            var pipeMat = NBStreetKit.Mat("ST_PipeInsul", NBStreetKit.FindSet("rusty_painted_metal", "corrugated_iron_02"), 1.0f, new Color(0.55f, 0.53f, 0.5f), 0.25f);
            NBStreetKit.Obj("PipeBridge", f, pipes.Build("PipeBridge"), new[] { pipeMat, NBStreetParts.mSteelDark }, true);

            // main hall (big, sawtooth roof, strip glazing), admin block, chimney
            Hall(f, new Vector3(-62f, 0f, -78f), new Vector3(52f, 15f, 40f));
            Hall(f, new Vector3(16f, 0f, -92f), new Vector3(60f, 19f, 46f));
            var admin = NBStreetParts.Khrushchevka("AdminBlock", f, 8, 4, 77, NBStreetParts.mPanel3, 3, false, out _);
            admin.transform.position = new Vector3(14f, 0f, -24f); admin.transform.rotation = Quaternion.Euler(0, 0f, 0);
            var slogan = NBStreetParts.SignPlate("Slogan", f, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_slogan.png"), 14f, 1.6f, 0.08f);
            slogan.transform.position = new Vector3(-36f, 13.2f, -38.2f); slogan.transform.rotation = Quaternion.Euler(0, 180, 0);
            var ch = NBStreetKit.Obj("Chimney", f, NBStreetParts.Chimney(52f, 2.4f, 1.3f), new[] { NBStreetParts.mBrick, NBStreetParts.mConcreteDark }, true);
            ch.transform.position = new Vector3(-24f, 0f, -104f);
            // red aviation lights on the chimney (blinking)
            var av = new NBMeshB(); av.Box(0, new Vector3(-0.25f, 51.2f, -1.55f), new Vector3(0.25f, 51.7f, -1.2f));
            var avGo = NBStreetKit.Obj("AviationLight", ch.transform, av.Build("AviationLight"), new[] { NBStreetKit.MatTex("ST_AvRed", null, Vector2.one, new Color(0.3f, 0.02f, 0.02f), 0.5f, null, new Color(1f, 0.06f, 0.03f) * 6f) }, false, false, false);
            avGo.isStatic = false;
            var fl = avGo.AddComponent<NBEmissiveFlicker>(); fl.kind = NBEmissiveFlicker.Kind.Blink; fl.color = new Color(1f, 0.06f, 0.03f); fl.intensity = 6f;
            // more factory mass looming in the fog: a third hall, a water tower, a second chimney, a gantry crane
            Hall(f, new Vector3(-62f, 0f, -34f), new Vector3(26f, 14f, 13f), true);
            Hall(f, new Vector3(-90f, 0f, -66f), new Vector3(26f, 22f, 34f));
            // a closer hall right of the yard (the view back from the street needs mass behind the gate)
            Hall(f, new Vector3(20f, 0f, -48f), new Vector3(34f, 16f, 20f), true);
            // sodium lamps on poles across the yard: pools of light on the halls' walls, the shapes read in the fog
            foreach (var (lp, yaw) in new[] { (new Vector3(-22f, 0f, -16f), 180f), (new Vector3(12f, 0f, -14f), 180f), (new Vector3(-4f, 0f, -26f), 190f), (new Vector3(-40f, 0f, -20f), 160f) })
            {
                var lgo = NBStreetParts.Lamp("YardLamp", f, lp, yaw, 8.5f, 1.4f, out var lensL, out var lensGo);
                Vector3 lw = lgo.transform.TransformPoint(lensL);
                var sl = new GameObject("Light"); sl.transform.SetParent(lgo.transform, false); sl.transform.position = lw;
                sl.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                var L = sl.AddComponent<Light>(); L.type = LightType.Spot; L.spotAngle = 125f; L.range = 22f; L.intensity = 45f; L.color = new Color(1f, 0.66f, 0.36f);
            }
            {
                var wt = new NBMeshB();
                // lattice legs + a cylindrical tank with a conical roof (classic Soviet water tower)
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    Vector3 foot = new Vector3(Mathf.Cos(a) * 3.6f, -0.3f, Mathf.Sin(a) * 3.6f), head = new Vector3(Mathf.Cos(a) * 2.4f, 20f, Mathf.Sin(a) * 2.4f);
                    wt.Tube(1, foot, head, 0.22f, 0.18f, 6);
                }
                for (float y = 3f; y < 20f; y += 4.2f)
                    for (int i = 0; i < 4; i++)
                    {
                        float a0 = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f, a1 = a0 + Mathf.PI * 0.5f, rr = Mathf.Lerp(3.6f, 2.4f, y / 20f);
                        wt.Tube(1, new Vector3(Mathf.Cos(a0) * rr, y, Mathf.Sin(a0) * rr), new Vector3(Mathf.Cos(a1) * rr, y, Mathf.Sin(a1) * rr), 0.08f, 0.08f, 4);
                        wt.Tube(1, new Vector3(Mathf.Cos(a0) * rr, y, Mathf.Sin(a0) * rr), new Vector3(Mathf.Cos(a1) * rr, y + 4.2f, Mathf.Sin(a1) * rr), 0.05f, 0.05f, 4);
                    }
                wt.Tube(0, new Vector3(0, 20f, 0), new Vector3(0, 26.5f, 0), 4.4f, 4.4f, 20, 2f, 1f, true);
                wt.Tube(0, new Vector3(0, 26.5f, 0), new Vector3(0, 29f, 0), 4.5f, 0.3f, 20, 2f, 1f, true);
                wt.Tube(1, new Vector3(0, -0.3f, 0), new Vector3(0, 20f, 0), 0.35f, 0.35f, 8);
                var wtm = NBStreetKit.Mat("ST_TankRust", NBStreetKit.FindSet("rusty_metal_shutter", "rusty_painted_metal"), 2.0f, new Color(0.55f, 0.5f, 0.46f), 0.2f, 0.2f);
                var wtg = NBStreetKit.Obj("WaterTower", f, wt.Build("WaterTower"), new[] { wtm, NBStreetParts.mSteelDark }, true);
                wtg.transform.position = new Vector3(-16f, 0f, -30f);
                var ch2 = NBStreetKit.Obj("Chimney2", f, NBStreetParts.Chimney(44f, 2.0f, 1.1f), new[] { NBStreetParts.mBrick, NBStreetParts.mConcreteDark }, true);
                ch2.transform.position = new Vector3(6f, 0f, -60f);
                // gantry crane over the yard between the halls
                var gc = new NBMeshB();
                foreach (float gz in new[] { -26f, -40f })
                {
                    gc.Box(0, new Vector3(-32f, -0.3f, gz - 0.4f), new Vector3(-31.2f, 11f, gz + 0.4f));
                    gc.Box(0, new Vector3(-21f, -0.3f, gz - 0.4f), new Vector3(-20.2f, 11f, gz + 0.4f));
                    gc.Box(0, new Vector3(-32.4f, 11f, gz - 0.6f), new Vector3(-19.8f, 12.2f, gz + 0.6f));
                }
                gc.Box(0, new Vector3(-27f, 12.2f, -40.5f), new Vector3(-25.6f, 13.2f, -25.5f));
                gc.Tube(0, new Vector3(-26.3f, 12.2f, -33f), new Vector3(-26.3f, 6.5f, -33f), 0.03f, 0.03f, 4);
                NBStreetKit.Obj("GantryCrane", f, gc.Build("GantryCrane"), new[] { NBStreetParts.mRustRed }, true);
            }
            // the first view through the gate: a warm bulkhead lamp on each gate pillar, light spilling onto the threshold
            foreach (float gx in new[] { -4.9f, 4.9f })
            {
                PointLight("GatePillarLamp", f, new Vector3(gx, 3.0f, 0.75f), new Color(1f, 0.7f, 0.42f), 4f, 8f);
                var gb = new NBMeshB(); gb.Box(0, new Vector3(gx - 0.1f, 2.92f, 0.55f), new Vector3(gx + 0.1f, 3.12f, 0.7f));
                NBStreetKit.Obj("GatePillarBulb", f, gb.Build("GatePillarBulb"), new[] { NBStreetParts.mBulb }, false, true, false);
            }
            // floodlight on the hall wall lighting the yard (gives the spawn some light)
            var flood = new GameObject("YardFlood"); flood.transform.SetParent(f, false);
            flood.transform.position = new Vector3(-10f, 7.5f, -38.5f);
            flood.transform.rotation = Quaternion.LookRotation(new Vector3(8f, -7.5f, 30f));
            var fL = flood.AddComponent<Light>(); fL.type = LightType.Spot; fL.spotAngle = 70f; fL.range = 45f; fL.intensity = 30f; fL.color = new Color(0.8f, 0.85f, 0.9f);
            NBStreetKit.Place("security_light", f, new Vector3(-10f, 7.2f, -38.3f), 180f, 0.5f, 0f, "Floodlamp", false);
            // yard clutter: barrels, crates, a concrete barrier, a tyre
            Prop("Barrel_01", f, new Vector3(-9.5f, 0f, -9f), 0f, 0.88f);
            Prop("Barrel_01", f, new Vector3(-10.3f, 0f, -9.4f), 40f, 0.88f);
            Prop("barrel_03", f, new Vector3(-9.8f, 0f, -10.3f), 10f, 0.93f);
            Prop("wooden_crate_02", f, new Vector3(9f, 0f, -7f), 15f, 0.46f);
            Prop("wooden_military_crate", f, new Vector3(9.6f, 0.0f, -8.3f), 80f, 0.46f);
            Prop("concrete_road_barrier", f, new Vector3(7.2f, 0f, -11.5f), 90f, 0.84f);
            Prop("old_tyre", f, new Vector3(-8.2f, 0f, -12f), 0f, 0f, 0.9f);
            Prop("cement_bag", f, new Vector3(9.1f, 0.46f, -7.05f), 30f, 0.18f);
        }

        static void Hall(Transform f, Vector3 pos, Vector3 size, bool lit = false)
        {
            var b = new NBMeshB();
            float W = size.x, H = size.y, D = size.z;
            // walls: concrete panels with a glazing band
            b.Box(0, new Vector3(0, -0.3f, 0), new Vector3(W, H, D), 1f);
            float gy0 = H * 0.42f, gy1 = H * 0.78f;
            // glazing band on the long side facing the street (+Z)
            for (float x = 1f; x < W - 4f; x += 4.4f)
            {
                b.Quad(1, new Vector3(x, gy0, D + 0.03f), new Vector3(x + 4f, gy0, D + 0.03f), new Vector3(x + 4f, gy1, D + 0.03f), new Vector3(x, gy1, D + 0.03f), 0f);   // faces +Z (out); it faced in before
                int n = b.uv.Count; float vv = (gy1 - gy0) / 2f;
                b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(1, 0); b.uv[n - 2] = new Vector2(1, vv); b.uv[n - 1] = new Vector2(0, vv);
            }
            // sawtooth roof
            for (float x = 0; x < W - 0.1f; x += 6f)
            {
                Vector3 a = new Vector3(x, H, 0), c = new Vector3(x + 6f, H, 0), top = new Vector3(x + 6f, H + 3f, 0);
                b.Quad(2, a, a + Vector3.forward * D, top + Vector3.forward * D, top, 1f);               // slope
                b.Quad(1, c + Vector3.forward * D, c, top, top + Vector3.forward * D, 0.5f);             // vertical north glazing
                b.Quad(2, a, top, c, c, 1f);
            }
            var glaze = lit ? HallLitGlazing() : NBStreetParts.mGlazing;   // a hall still lit inside: it reads through the fog
            var go = NBStreetKit.Obj("Hall", f, b.Build("Hall"), new[] { NBStreetParts.mPanel2, glaze, NBStreetParts.mRoof }, false);
            go.transform.position = pos;
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(W / 2, H / 2, D / 2); col.size = size;
        }

        static Material HallLitGlazing()
        {
            var g = NBStreetParts.mGlazing;
            var tex = g != null ? g.GetTexture("_BaseMap") as Texture2D : null;
            return NBStreetKit.MatTex("ST_GlazingLit", tex, Vector2.one, new Color(0.25f, 0.27f, 0.22f), 0.5f, null, new Color(0.62f, 0.78f, 0.55f) * 0.9f, tex);
        }

        // ======================= khrushchevka blocks (left side) =======================
        static void BuildBlocks(Transform parent, Transform props, Transform lightsG)
        {
            // facade faces +X (the road); block local -Z = world +X means yaw -90; local +X runs along +Z
            var specs = new[] { (z: 12f, bays: 18, lit: 3, tv: false, mat: NBStreetParts.mPanel), (z: 96f, bays: 18, lit: 3, tv: true, mat: NBStreetParts.mPanel2), (z: 178f, bays: 18, lit: 4, tv: false, mat: NBStreetParts.mPanel3), (z: 262f, bays: 15, lit: 1, tv: false, mat: NBStreetParts.mPanel) };
            int idx = 0;
            foreach (var s in specs)
            {
                NBStreetParts.OpenDoorBay = idx == 2 ? BreachBay : (idx == 1 ? HuntBay : -1);     // the porch the chaser smashes out of (across from the bus)
                var go = NBStreetParts.Khrushchevka("Khrushchevka_" + idx, parent, s.bays, 5, 300 + idx * 17, s.mat, s.lit + 4, s.tv, out var info, idx == 0 ? 0.08f : 0.16f);
                NBStreetParts.OpenDoorBay = -1;
                go.transform.position = new Vector3(LeftFront, 0f, s.z);
                go.transform.rotation = Quaternion.Euler(0, -90f, 0);
                blocks.Add((go.transform, info));
                foreach (var e in info.entranceLights)
                {
                    Vector3 w = go.transform.TransformPoint(e);
                    PointLight("PorchBulb", lightsG, w + Vector3.down * 0.1f, new Color(1f, 0.74f, 0.45f), 3.5f, 9f);
                }
                int bi = 0;
                foreach (var bpos in info.benches)
                {
                    if (rng.NextDouble() < 0.35) continue;
                    var bench = NBStreetParts.Bench("PorchBench", props);
                    bench.transform.position = go.transform.TransformPoint(bpos);
                    bench.transform.rotation = go.transform.rotation * Quaternion.Euler(0, 180f, 0);
                    groundProps.Add(bench.transform);
                    if (bi++ % 2 == 0) { var u = NBStreetParts.Urn("Urn", props); u.transform.position = go.transform.TransformPoint(bpos + new Vector3(1.4f, 0, 0)); groundProps.Add(u.transform); }
                }
                foreach (var tvp in info.tvWindows)
                {
                    var r = go.GetComponent<MeshRenderer>();
                    var fl = go.AddComponent<NBEmissiveFlicker>(); fl.kind = NBEmissiveFlicker.Kind.TV; fl.materialIndex = 17; fl.color = new Color(0.35f, 0.5f, 0.95f); fl.intensity = 1.1f;
                    go.isStatic = false;   // keep its material instance working (static batching is fine either way, but be safe)
                    foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ContributeGI);
                }
                // house number + street sign at the corner nearest the road
                var hn = NBStreetParts.SignPlate("HouseNumber", go.transform, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_street.png"), 0.9f, 0.22f, 0.02f);
                hn.transform.localPosition = new Vector3(1.0f, 3.4f, -0.03f); hn.transform.localRotation = Quaternion.identity;
                idx++;
            }
            // courtyard behind block 0/1 gap: garages + playground + a courtyard lamp (mercury, greenish)
            var gar = NBStreetParts.Garages("Garages_A", parent, 8, 5);
            gar.transform.position = new Vector3(-42f, 0f, 74f); gar.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var pg = NBStreetParts.Playground("Playground", props);
            pg.transform.position = new Vector3(-24f, 0f, 82f); pg.transform.rotation = Quaternion.Euler(0, 20f, 0);
            var gar2 = NBStreetParts.Garages("Garages_B", parent, 7, 9);
            gar2.transform.position = new Vector3(-30f, 0f, 156f); gar2.transform.rotation = Quaternion.Euler(0, 0f, 0);
            foreach (var p in new[] { new Vector3(-20f, 0f, 78f), new Vector3(-22f, 0f, 165f) })
            {
                var go = NBStreetParts.Lamp("CourtLamp", lightsG, p, 90f, 6.5f, 1.2f, out var lensL, out var lensGo);
                Vector3 lw = go.transform.TransformPoint(lensL);
                var sl = new GameObject("Light"); sl.transform.SetParent(go.transform, false); sl.transform.position = lw;
                sl.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                var L = sl.AddComponent<Light>(); L.type = LightType.Spot; L.spotAngle = 120f; L.range = 17f; L.intensity = 38f; L.color = new Color(0.784f, 0.878f, 0.816f);
                lensGo.GetComponent<MeshRenderer>().sharedMaterial = NBStreetKit.MatTex("ST_LensMercury", null, Vector2.one, new Color(0.8f, 0.9f, 0.85f), 0.4f, null, new Color(0.45f, 0.75f, 0.55f) * 0.45f);
            }
            // covered cars and an old car in the courtyards / by the kerb
            // (the old procedural cars are replaced by the real wrecks placed in Build2040)
            var cc = NBStreetKit.Place("covered_car", props, new Vector3(-36f, 0.08f, 90f), 15f, 0f, 0f, "CoveredCar");
            if (cc != null) groundProps.Add(cc.transform);
            var cc2 = NBStreetKit.Place("covered_car", props, new Vector3(-27f, 0.08f, 168f), 95f, 0f, 0f, "CoveredCar");
            if (cc2 != null) groundProps.Add(cc2.transform);
            // dumpsters at the courtyard entrances
            foreach (var p in new[] { new Vector3(-10.5f, 0.08f, 84f), new Vector3(-11.2f, 0.08f, 165f) })
            {
                var d = NBStreetParts.Dumpster("Dumpster", props); d.transform.position = p; d.transform.rotation = Quaternion.Euler(0, 90f + Rr(-10, 10), 0); groundProps.Add(d.transform);
                Prop("cardboard_box_01", props, p + new Vector3(0.4f, 0f, 1.4f), Rr(0, 360), 0f, 0.45f);
                Prop("cardboard_box_01", props, p + new Vector3(-0.3f, 0f, -1.5f), Rr(0, 360), 0f, 0.5f);
            }
        }

        static void Car(Transform props, Vector3 pos, float yaw, Color paint, int seed)
        {
            GameObject go = null;
            if (seed != 2)
            {
                go = NBStreetKit.Place("hatchback_70s", props, pos, yaw, 0f, 4.0f, "OldCar", true);
                if (go != null)
                {
                    // the model is untextured: give it rusty paint, dark glass, dull trim by material name
                    var paintM = NBStreetKit.Mat("ST_CarPaint_" + ColorUtility.ToHtmlStringRGB(paint), NBStreetKit.FindSet("rusty_painted_metal"), 1.2f, paint, 0.35f);
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        var ms = r.sharedMaterials;
                        for (int i = 0; i < ms.Length; i++)
                        {
                            string n = ms[i] != null ? ms[i].name.ToLowerInvariant() : "";
                            if (n.Contains("glass") || n.Contains("window")) ms[i] = NBStreetParts.mBalcGlass;
                            else if (n.Contains("tire") || n.Contains("tyre") || n.Contains("rubber") || n.Contains("wheel") || n.Contains("black")) ms[i] = NBStreetParts.mSteelDark;
                            else if (n.Contains("chrome") || n.Contains("metal") || n.Contains("rim")) ms[i] = NBStreetParts.mSill;
                            else if (n.Contains("light") || n.Contains("lamp")) ms[i] = NBStreetParts.mFrame;
                            else ms[i] = paintM;
                        }
                        r.sharedMaterials = ms;
                        Debug.Log("NB street: car renderer " + r.name + " mats " + string.Join(",", System.Array.ConvertAll(ms, m => m.name)));
                    }
                }
            }
            if (go == null) { go = NBStreetParts.OldCar("OldCar", props, paint, seed); go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0); }
            groundProps.Add(go.transform);
        }

        // ======================= right side: fence, garages, kiosk, bus stop =======================
        static void BuildRightSide(Transform parent, Transform props)
        {
            float x0 = WalkInR + 3.2f;
            // a second concrete fence (warehouse) z 0..80
            NBStreetParts.Fence("Fence_Warehouse", parent, new Vector3(x0, 0f, 2f), new Vector3(x0, 0f, 82f), 2.5f, false);
            var wh = new NBMeshB(); wh.Box(0, new Vector3(x0 + 8f, -0.3f, 10f), new Vector3(x0 + 30f, 9f, 70f), 1f);
            NBStreetKit.Obj("Warehouse", parent, wh.Build("Warehouse"), new[] { NBStreetParts.mCorrugated }, true);
            // garages facing the street z 92..140
            var gar = NBStreetParts.Garages("Garages_Street", parent, 13, 21);
            gar.transform.position = new Vector3(x0 + 2.5f, 0f, 140f); gar.transform.rotation = Quaternion.Euler(0, 90f, 0);
            // gravel apron in front of the garages
            var ap = new NBMeshB(); ap.Box(0, new Vector3(WalkInR, -0.2f, 92f), new Vector3(x0 + 2.4f, 0.095f, 141f), 1f);
            Obj("GarageApron", parent, ap, NBStreetParts.mGravel, true);
            // empty lot z 140..190 with a transformer booth
            var tb = NBStreetParts.Booth("TransformerBooth", parent, new Vector3(3.2f, 3.4f, 3.0f), NBStreetParts.mBrick, NBStreetParts.mSteelDark, 0, true);
            tb.transform.position = new Vector3(x0 + 6f, 0f, 168f); tb.transform.rotation = Quaternion.Euler(0, 90f, 0);
            // kiosk and phone booth before the stop
            var k = NBStreetParts.Kiosk("Kiosk", props); k.transform.position = new Vector3(WalkInR + 1.6f, 0.08f, 186f); k.transform.rotation = Quaternion.Euler(0, 90f, 0); groundProps.Add(k.transform);
            var ks = NBStreetParts.SignPlate("Sign_Kiosk", k.transform, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_kiosk.png"), 2.5f, 0.3f, 0.02f);
            ks.transform.localPosition = new Vector3(0f, 2.26f, -0.30f); ks.transform.localRotation = Quaternion.identity;
            var ph = NBStreetParts.PhoneBooth("PhoneBooth", props); ph.transform.position = new Vector3(WalkInR + 0.9f, 0.08f, 192.5f); ph.transform.rotation = Quaternion.Euler(0, 90f, 0); groundProps.Add(ph.transform);
            var pss = NBStreetParts.SignPlate("Sign_Phone", ph.transform, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_phone.png"), 0.9f, 0.22f, 0.02f);
            pss.transform.localPosition = new Vector3(0, 2.22f, -0.53f); pss.transform.localRotation = Quaternion.identity;
            // bus pavilion at BusZ, opening toward the road (-X)
            var bp = NBStreetParts.BusPavilion("BusPavilion", props);
            bp.transform.position = new Vector3(WalkInR + 0.6f, 0.08f, BusZ); bp.transform.rotation = Quaternion.Euler(0, 90f, 0);
            groundProps.Add(bp.transform);
            // concrete pad from the walk to the pavilion
            var pad = new NBMeshB(); pad.Box(0, new Vector3(WalkInR - 0.1f, -0.2f, BusZ - 2.6f), new Vector3(WalkInR + 2.9f, 0.13f, BusZ + 2.6f), 1f);
            Obj("BusPad", parent, pad, NBStreetParts.mConcrete, true);
            // the stop sign on a pole, at the curb
            var pole = new NBMeshB(); pole.Tube(0, new Vector3(0, -0.4f, 0), new Vector3(0, 2.7f, 0), 0.035f, 0.035f, 8, 1, 1, true);
            var pg = NBStreetKit.Obj("BusSignPole", props, pole.Build("BusSignPole"), new[] { NBStreetParts.mSteelDark }, true);
            pg.transform.position = new Vector3(RoadHalf + CurbW + 0.4f, 0.12f, BusZ - 3.2f);
            var plate = NBStreetParts.SignPlate("BusSign", pg.transform, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_busstop.png"), 0.42f, 0.42f, 0.02f);
            plate.transform.localPosition = new Vector3(-0.04f, 2.45f, 0f); plate.transform.localRotation = Quaternion.Euler(0, 90f, 0);
            var urn = NBStreetParts.Urn("Urn", props); urn.transform.position = new Vector3(WalkInR + 0.4f, 0.08f, BusZ + 2.8f); groundProps.Add(urn.transform);
            // another block far on the right, beyond the stop, mostly lost in fog
            var far = NBStreetParts.Khrushchevka("Khrushchevka_R", parent, 15, 5, 911, NBStreetParts.mPanel2, 2, false, out _);
            far.transform.position = new Vector3(14f, 0f, 276f); far.transform.rotation = Quaternion.Euler(0, 90f, 0);
            // utility boxes and a hydrant along the walk
            Prop("concrete_road_barrier_02", props, new Vector3(WalkInR + 2.0f, 0.08f, 146f), 0f, 0f);
        }

        // ======================= trees =======================
        static void BuildTrees(Transform parent)
        {
            // a few variants each, instanced (shared meshes)
            var birches = new Mesh[6]; var poplars = new Mesh[3]; var chinars = new Mesh[4];
            for (int i = 0; i < chinars.Length; i++) chinars[i] = NBStreetKit.Save(NBStreetParts.Chinar(300 + i, Rr(11f, 14f), Rr(0.15f, 0.35f)));
            for (int i = 0; i < birches.Length; i++) birches[i] = NBStreetKit.Save(NBStreetParts.Tree(100 + i, true, Rr(10f, 14f), Rr(0.08f, 0.3f)));
            for (int i = 0; i < poplars.Length; i++) poplars[i] = NBStreetKit.Save(NBStreetParts.Tree(200 + i, false, Rr(15f, 19f), Rr(0.0f, 0.12f)));
            var bm = NBStreetParts.TreeMats(true); var pm = NBStreetParts.TreeMats(false);
            bool chinarNext = false;
            void Plant(Vector3 p, bool birch)
            {
                bool ch = chinarNext && !birch; chinarNext = false;
                var m = birch ? birches[rng.Next(birches.Length)] : (ch ? chinars[rng.Next(chinars.Length)] : poplars[rng.Next(poplars.Length)]);
                var go = new GameObject(birch ? "Birch" : (ch ? "Chinar" : "Poplar"));
                go.transform.SetParent(parent, false);
                go.transform.position = p; go.transform.rotation = Quaternion.Euler(Rf() < 0.08f ? Rr(6f, 13f) : 0f, Rr(0, 360), 0);   // a few lean
                float s = Rr(0.85f, 1.15f); go.transform.localScale = new Vector3(s, Rr(0.9f, 1.1f) * s, s);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = birch ? bm : pm;
                var cap = go.AddComponent<CapsuleCollider>(); cap.radius = 0.2f; cap.height = 4f; cap.center = new Vector3(0, 2f, 0);
                go.isStatic = true;
                groundProps.Add(go.transform);
            }
            // left lawn strip between walk and blocks: a loose row of birches, a few poplars
            for (float z = 4f; z < StreetEnd - 5f; z += Rr(3.8f, 6.5f))
            {
                float x = Rr(WalkInL - 3.8f, WalkInL - 1.2f);
                Plant(new Vector3(x, 0.08f, z), Rf() > 0.4f);
                if (Rf() < 0.45f) Plant(new Vector3(Rr(LeftFront + 1.5f, WalkInL - 3.5f), 0.08f, z + Rr(-1.5f, 1.5f)), Rf() > 0.5f);   // a second, ragged row
            }
            // right side: poplars in a row along the walk, birch clumps in the empty lot
            for (float z = 6f; z < StreetEnd - 5f; z += Rr(5f, 8.5f))
            {
                if (z > 90f && z < 142f) continue;                 // garages
                if (z > BusZ - 18f && z < BusZ + 6f) continue;     // kiosk / stop area stays open
                // the street row: Tashkent chinars standing over the aryk, now and then a birch
                bool birchHere = Rf() > 0.8f;
                if (!birchHere) chinarNext = true;
                Plant(new Vector3(WalkInR + Rr(1.35f, 2.2f), 0.08f, z), birchHere);
            }
            BuildAryk(parent);
            BuildPanjara(parent);
            for (int i = 0; i < 18; i++) Plant(new Vector3(Rr(WalkInR + 5f, WalkInR + 26f), 0.08f, Rr(143f, 178f)), Rf() > 0.3f);
            // courtyards
            for (int i = 0; i < 40; i++) Plant(new Vector3(Rr(-48f, -18f), 0.08f, Rr(10f, 250f)), Rf() > 0.3f);
            // inside the factory yard: a couple of lonely trees by the hall
            Plant(new Vector3(-16f, 0f, -30f), true); Plant(new Vector3(30f, 0f, -15f), false);
        }

        /// The aryk: a narrow concrete irrigation channel between the walk and the tree row, dark still water, leaves.
        static void BuildAryk(Transform parent)
        {
            var b = new NBMeshB();
            float x0 = WalkInR + 0.18f, x1 = WalkInR + 0.78f, wall = 0.07f, top = 0.2f, water = 0.12f;
            void Run(float z0, float z1)
            {
                // two low concrete walls (tops and faces) and the water between
                b.Box(0, new Vector3(x0, 0.0f, z0), new Vector3(x0 + wall, top, z1), 1f);
                b.Box(0, new Vector3(x1 - wall, 0.0f, z0), new Vector3(x1, top, z1), 1f);
                b.Box(0, new Vector3(x0, 0.0f, z0), new Vector3(x1, 0.06f, z1), 1f);         // the bed
                b.Quad(1, new Vector3(x0 + wall, water, z0), new Vector3(x0 + wall, water, z1), new Vector3(x1 - wall, water, z1), new Vector3(x1 - wall, water, z0), 1f);   // facing up
            }
            // gaps at the garages' drive, the stop, and every crossing path
            float z = 6f;
            while (z < StreetEnd - 8f)
            {
                float seg = Rr(9f, 16f), e = Mathf.Min(z + seg, StreetEnd - 8f);
                bool skip = (z < 142f && e > 90f) || (z < BusZ + 6f && e > BusZ - 18f);
                if (!skip) Run(z, e);
                z = e + Rr(0.9f, 1.6f);                      // a small concrete slab bridge / gap
            }
            var waterMat = NBStreetKit.MatTex("ST_ArykWater", null, Vector2.one, new Color(0.012f, 0.016f, 0.018f), 0.96f);
            var go = NBStreetKit.Obj("Aryk", parent, b.Build("Aryk"), new[] { NBStreetParts.mConcreteDark, waterMat }, true, true, true);
            go.isStatic = true;
        }

        /// Panjara: a Tashkent cast-concrete lattice screen (8-point star grille) — a park fence along the left walk.
        static void BuildPanjara(Transform parent)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/panjara.png");
            if (tex == null) return;
            var lat = NBStreetKit.MatTex("ST_Panjara", tex, Vector2.one, new Color(0.62f, 0.6f, 0.56f), 0.15f, null, null, null, true);
            foreach (var (zc, len) in new[] { (62f, 7.2f), (124f, 5.4f) })
            {
                var b = new NBMeshB();
                float x = WalkInL - 0.55f, h0 = 0.25f, h1 = 1.35f;
                int panels = Mathf.RoundToInt(len / 1.2f);
                for (int i = 0; i < panels; i++)
                {
                    float za = zc - len * 0.5f + i * 1.2f + 0.06f, zb = za + 1.08f;
                    // the lattice panel, both faces
                    b.Quad(1, new Vector3(x, h0, za), new Vector3(x, h0, zb), new Vector3(x, h1, zb), new Vector3(x, h1, za), new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), Vector3.left);
                    b.Quad(1, new Vector3(x + 0.001f, h0, zb), new Vector3(x + 0.001f, h0, za), new Vector3(x + 0.001f, h1, za), new Vector3(x + 0.001f, h1, zb), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), Vector3.right);
                }
                for (int i = 0; i <= panels; i++)
                {
                    float zp = zc - len * 0.5f + i * 1.2f;
                    b.Box(0, new Vector3(x - 0.07f, 0f, zp - 0.07f), new Vector3(x + 0.07f, h1 + 0.12f, zp + 0.07f), 1f);   // posts
                }
                b.Box(0, new Vector3(x - 0.09f, 0f, zc - len * 0.5f), new Vector3(x + 0.09f, h0, zc + len * 0.5f), 1f);      // plinth
                b.Box(0, new Vector3(x - 0.08f, h1, zc - len * 0.5f), new Vector3(x + 0.08f, h1 + 0.07f, zc + len * 0.5f), 1f); // coping
                var go = NBStreetKit.Obj("Panjara", parent, b.Build("Panjara_" + zc), new[] { NBStreetParts.mConcrete, lat }, true, true, true);
                go.isStatic = true;
            }
        }

        // ======================= clutter =======================
        /// Downloaded Soviet pieces (Sketchfab, CC BY 4.0, credited in ThirdParty/Street/CREDITS.md). They add to the street
        /// rather than replace story props (the stop, the booth and the kiosk carry scripted beats): a row of khrushchevkas
        /// filling the empty lots seen from the bus, a second Soviet shelter across the road, Zhiguli at the kerb, a garage
        /// row, a K67 kiosk, a real taksofon inside the booth. Each is scaled to a real size and sat on the ground by Place.
        static void BuildSketchfab(Transform props)
        {
            int n = 0;
            GameObject P(string key, Vector3 pos, float yaw, float h, float w = 0f, bool col = true, float pitch = 0f)
            {
                var g = NBStreetKit.Place(key, props, pos, yaw, h, w, key, col, 0f, pitch);
                if (g != null)
                {
                    n++; groundProps.Add(g.transform);
                    // sit it on whatever is really under it (kerbs, pads, lawn): nothing floats, nothing sinks
                    Physics.SyncTransforms();
                    var own = g.GetComponentsInChildren<Collider>(true); foreach (var c in own) c.enabled = false;
                    if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                        g.transform.position = new Vector3(g.transform.position.x, hit.point.y + (key == "manhole" || key == "paper_debris" ? 0.004f : 0f), g.transform.position.z);
                    foreach (var c in own) c.enabled = true;
                }
                else Debug.LogWarning("NB street: Sketchfab model missing: " + key);
                return g;
            }
            // khrushchevkas behind the right-side wall: the windows of the bus no longer look onto a flat void
            foreach (var z in new[] { 214f, 284f })
                P("khrushchevka", new Vector3(WalkInR + 17f, 0.0f, z), -90f, 15f, 0f, false);
            P("old_soviet_bus_stop", new Vector3(WalkInL + 0.7f, 0.08f, BusZ + 16f), 90f, 2.7f);
            var car1 = P("vaz-2104_free", new Vector3(-RoadHalf + 1.0f, 0.0f, 58f), 0f, 0f, 4.1f);
            var car2 = P("vaz-2104_free", new Vector3(-RoadHalf + 1.0f, 0.0f, 171f), 183f, 0f, 4.1f);
            // no number plates (they were foreign): a copy of the body texture with blank plates
            var body = AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.ThirdDir + "/Sketchfab/vaz-2104_free/vaz_body_noplates.jpg");
            if (body != null)
            {
                Material swap = null;
                foreach (var car in new[] { car1, car2 })
                {
                    if (car == null) continue;
                    foreach (var r in car.GetComponentsInChildren<Renderer>(true))
                    {
                        var ms = r.sharedMaterials;
                        for (int i = 0; i < ms.Length; i++)
                            if (ms[i] != null && ms[i].name.StartsWith("Body"))
                            {
                                if (swap == null)
                                {
                                    swap = new Material(ms[i]) { name = "SF_VazBody" };
                                    swap.SetTexture("_BaseMap", body); if (swap.HasProperty("baseColorTexture")) swap.SetTexture("baseColorTexture", body);
                                    AssetDatabase.CreateAsset(swap, NBStreetKit.Root + "/Gen/Mats/SF_VazBody.mat");
                                }
                                ms[i] = swap;
                            }
                        r.sharedMaterials = ms;
                    }
                }
            }
            P("abandoned_soviet_garages_pack_game-ready", new Vector3(WalkInR + 13f, 0.08f, 162f), -90f, 0f, 16f);
            P("kiosk_k67", new Vector3(WalkInL + 0.9f, 0.08f, 151f), 90f, 2.6f);
            // old Soviet benches along the left walk, backs to the blocks, facing the road
            foreach (var z in new[] { 34f, 112f, 236f }) P("old_soviet_bench_rework", new Vector3(WalkInL + 0.6f, 0.08f, z), 90f, 0f, 1.9f);
            // ---- second batch: the courtyard, the dead transport, the evacuation leftovers ----
            P("rusty_soviet_slide", new Vector3(-27.5f, 0.0f, 88.5f), 40f, 2.2f);
            P("seesaw_type-1", new Vector3(-20.5f, 0.0f, 87.5f), 110f, 0f, 3.4f);
            P("bench_6_ussr_game_ready", new Vector3(-22f, 0.0f, 75.5f), 200f, 0f, 1.8f);
            P("bench_6_ussr_game_ready", new Vector3(-25f, 0.0f, 149.5f), 0f, 0f, 1.8f);
            P("old_tree", new Vector3(-31f, 0.0f, 79f), 30f, 9f, 0f, false);
            P("old_tree", new Vector3(-17.5f, 0.0f, 160f), 200f, 8f, 0f, false);
            foreach (var t in new[] { new Vector3(WalkInR + 0.5f, 0.08f, 140f), new Vector3(WalkInL + 0.4f, 0.08f, 37.2f), new Vector3(WalkInL + 0.4f, 0.08f, 233.6f) })
                P("trash_can", t, 0f, 0.9f);
            P("soviet_trash_bin", new Vector3(-12.4f, 0.0f, 161.5f), 90f, 1.0f);
            P("soviet_trash_bin", new Vector3(-12.8f, 0.0f, 87.5f), 90f, 1.0f);
            // the UAZ came through an OBJ converter: its root turns it Z-up, so it stood on its tail; pitch it back
            P("uaz_001", new Vector3(-33f, 0.0f, 160f), 70f, 0f, 4.0f, true, 90f);
            P("uaz_001", new Vector3(-9.8f, 0.0f, 133f), 100f, 0f, 4.0f, true, 90f);
            // a dead LAZ and a dead trolleybus left on the lot behind the stop (seen from the stop and from the bus)
            P("laz-699_soviet_bus", new Vector3(WalkInR + 10f, 0.0f, 236f), 5f, 0f, 10.5f);
            P("trolley_ziu682g", new Vector3(WalkInR + 11f, 0.0f, 262f), -170f, 0f, 11.8f);
            P("free_lowpoly_barrels_set", new Vector3(WalkInR + 6f, 0.08f, 150f), 25f, 1.0f);
            P("tires_trash_heap_-_low_poly_from_scan", new Vector3(WalkInR + 8f, 0.08f, 172f), 60f, 0f, 3f);
            P("cc0_newspaper_stack_-_ready_to_unity_hdrp", new Vector3(WalkInR + 1.0f, 0.08f, 183.4f), 15f, 0f, 0.5f, false);
            foreach (var (pz, px) in new[] { (40f, 1.5f), (120f, -1.0f), (206f, 2.0f), (96f, 5.2f) })
                P("paper_debris", new Vector3(px, px > RoadHalf ? 0.09f : 0.012f, pz), pz * 7f, 0f, 1.4f, false);
            foreach (var (pz, px) in new[] { (70f, 0.8f), (150f, -1.2f), (248f, -1.0f) })
                P("manhole", new Vector3(px, 0.006f, pz), 0f, 0f, 0.8f, false);
            // what is left of an evacuation checkpoint: OKP barriers across the left lane, a chain-link panel closing a courtyard gap
            // two barriers angled off the left kerb (x -3.5..-1.6): the lane stays open from x -1.3 to the right kerb,
            // a warm work lamp on the barrier and a detour arrow pointing into the gap
            P("small_self-stand_fence_okp", new Vector3(-2.75f, 0.0f, 127.6f), 35f, 0f, 1.8f);
            P("small_self-stand_fence_okp", new Vector3(-2.9f, 0.0f, 130.4f), -30f, 0f, 1.8f);
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_detour.png");
                var sg = NBStreetParts.SignPlate("Sign_Detour", props, tex, 0.9f, 0.225f, 0.02f);
                sg.transform.position = new Vector3(-2.4f, 1.15f, 126.7f); sg.transform.rotation = Quaternion.identity;   // SignPlate faces -z: toward a player walking up the street
                var post = new NBMeshB(); post.Box(0, new Vector3(-2.43f, 0f, 126.74f), new Vector3(-2.37f, 1.05f, 126.8f), 1f);
                Obj("Sign_Detour_Post", props, post, NBStreetParts.mSteelDark, true);
                var wl = PointLight("WorkLight", props, new Vector3(-2.2f, 1.6f, 127.2f), new Color(1f, 0.68f, 0.38f), 2.2f, 7f);
                var bulb = new NBMeshB(); bulb.Box(0, new Vector3(-2.26f, 1.52f, 127.14f), new Vector3(-2.14f, 1.64f, 127.26f), 1f);
                Obj("WorkLightBulb", props, bulb, NBStreetParts.mBulb, false);
            }
            P("modular_chain_link_fence_set", new Vector3(-12.3f, 0.08f, 120f), 90f, 0f, 4.0f);

            // the taksofon on the booth's back wall, over the old placeholder box
            var booth = GameObject.Find("PhoneBooth");
            if (booth != null)
            {
                var ph = NBStreetKit.Place("old_soviet_payphone", booth.transform, Vector3.zero, 0f, 0.55f, 0f, "Taksofon", false);
                if (ph != null)
                {
                    ph.transform.localPosition = new Vector3(0f, 1.1f, 0.95f / 2f - 0.13f);
                    ph.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    n++;
                }
            }
            Debug.Log($"NB street: Sketchfab models placed: {n}");
        }

        static void BuildClutter(Transform props)
        {
            // benches along the left walk, trash, branches, crates, grass tufts at bases
            for (int i = 0; i < 4; i++)
            {
                var b = NBStreetParts.Bench("Bench", props);
                b.transform.position = new Vector3(WalkInL - 0.6f, 0.08f, 30f + i * 55f + Rr(-5, 5));
                b.transform.rotation = Quaternion.Euler(0, -90f, 0);   // seat faces the road (+X)
                groundProps.Add(b.transform);
            }
            for (int i = 0; i < 18; i++) Prop("dry_branches_medium_01", props, new Vector3(Rr(LeftFront + 1f, WalkInL - 0.5f), 0.08f, Rr(5f, 280f)), Rr(0, 360), 0f, 1.0f);
            for (int i = 0; i < 10; i++) Prop("can_rusted", props, new Vector3(Rr(-RoadHalf + 0.1f, -RoadHalf + 0.4f) * (Rf() < 0.5f ? 1 : -1), 0.0f, Rr(5f, 280f)), Rr(0, 360), 0.12f);
            for (int i = 0; i < 6; i++) Prop("cardboard_box_01", props, new Vector3(Rr(WalkInL + 0.2f, WalkInL + 0.8f), 0.12f, Rr(10f, 280f)), Rr(0, 360), 0f, 0.5f);
            Prop("old_tyre", props, new Vector3(WalkInR + 3f, 0.08f, 150f), 0f, 0f, 0.9f);
            Prop("rusted_wheel_rim_01", props, new Vector3(WalkInR + 4.1f, 0.08f, 152f), 30f, 0f);
            Prop("tree_stump_01", props, new Vector3(WalkInL - 2.0f, 0.08f, 117f), 0f, 0f, 0.9f);
            Prop("dead_tree_trunk_02", props, new Vector3(WalkInR + 9f, 0.08f, 158f), 70f, 0f, 3.5f);
            // grass/weed clumps at the lawn edge (picked parts of the grass kits)
            for (int i = 0; i < 40; i++)
            {
                float z = Rr(2f, 285f); bool left = Rf() < 0.6f;
                float x = left ? Rr(LeftFront + 0.5f, WalkInL - 0.3f) : Rr(WalkInR + 0.3f, WalkInR + 2.5f);
                if (!left && z > 90f && z < 142f) continue;
                PropPart(Rf() < 0.6f ? "grass_medium_01" : "grass_medium_02", props, new Vector3(x, 0.08f, z), Rr(0, 360));
            }
            for (int i = 0; i < 34; i++) PropPart("shrub_02", props, new Vector3(Rr(LeftFront + 0.6f, LeftFront + 2.2f), 0.08f, Rr(5f, 300f)), Rr(0, 360));   // overgrown at the block bases
            for (int i = 0; i < 70; i++) { float z = Rr(2f, 290f); bool left = Rf() < 0.6f; PropPart(Rf() < 0.5f ? "grass_medium_01" : "grass_medium_02", props, new Vector3(left ? Rr(LeftFront + 0.5f, WalkInL - 0.3f) : Rr(WalkInR + 0.3f, WalkInR + 2.5f), 0.08f, z), Rr(0, 360)); }
            for (int i = 0; i < 6; i++) Prop("old_tyre", props, new Vector3(Rr(WalkInR + 2.5f, WalkInR + 8f), 0.08f, Rr(142f, 180f)), Rr(0, 360), 0f, 0.85f);
            for (int i = 0; i < 5; i++) Prop("wooden_crate_02", props, new Vector3(Rr(WalkInL - 1.2f, WalkInL - 0.4f), 0.08f, Rr(20f, 250f)), Rr(0, 360), 0.46f);
            {   // a bench tipped on its back and a toppled urn by the courtyard mouth
                var tb = NBStreetParts.Bench("BenchTipped", props); tb.transform.position = new Vector3(WalkInL - 1.4f, 0.08f, 88f); tb.transform.rotation = Quaternion.Euler(-78f, -60f, 0f);
                var tu = NBStreetParts.Urn("UrnToppled", props); tu.transform.position = new Vector3(WalkInL - 0.6f, 0.3f, 91f); tu.transform.rotation = Quaternion.Euler(0f, 30f, 88f);
                var fs = NBStreetParts.SignPlate("FallenSign", props, AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/sign_busnum.png"), 0.6f, 0.6f, 0.02f);
                fs.transform.position = new Vector3(WalkInR - 0.9f, 0.14f, 74f); fs.transform.rotation = Quaternion.Euler(88f, 20f, 0f);
                var fp = new NBMeshB(); fp.Tube(0, new Vector3(0, 0, 0), new Vector3(0, 0, 2.6f), 0.035f, 0.035f, 8, 1, 1, true);
                var fpg = Obj("FallenSignPole", props, fp, NBStreetParts.mSteelDark, true); fpg.transform.position = new Vector3(WalkInR - 0.9f, 0.165f, 74.4f); fpg.transform.rotation = Quaternion.Euler(0, 20f, 0);
            }
            for (int i = 0; i < 9; i++) Prop("dry_branches_medium_01", props, new Vector3(Rr(-RoadHalf + 0.3f, RoadHalf - 0.3f), 0.0f, Rr(10f, 280f)), Rr(0, 360), 0f, 1.3f);   // branches on the road
            for (int i = 0; i < 8; i++) PropPart("nettle_plant", props, new Vector3(WalkInR + Rr(0.3f, 1.5f), 0.08f, Rr(2f, 88f)), Rr(0, 360));
        }

        static GameObject Prop(string key, Transform parent, Vector3 pos, float yaw, float height, float width = 0f)
        {
            var go = NBStreetKit.Place(key, parent, pos, yaw, height, width, key);
            if (go != null) groundProps.Add(go.transform);
            return go;
        }

        /// One randomly picked part of a multi-part kit model (grass clumps, shrubs), real scale, sat on the ground.
        static GameObject PropPart(string key, Transform parent, Vector3 pos, float yaw)
        {
            string path = NBStreetKit.ModelPath(key);
            if (path == null) return null;
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            var parts = inst.GetComponentsInChildren<MeshRenderer>(true);
            if (parts.Length == 0) { Object.DestroyImmediate(inst); return null; }
            var keep = parts[rng.Next(parts.Length)];
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var root = new GameObject(key + "_part"); root.transform.SetParent(parent, false);
            keep.transform.SetParent(root.transform, true);
            Object.DestroyImmediate(inst);
            keep.transform.localPosition = Vector3.zero; keep.transform.localRotation = Quaternion.identity;
            var b = NBPolyHaven.LocalBounds(root.transform, keep.gameObject);
            keep.transform.localPosition = -new Vector3(b.center.x, b.min.y, b.center.z);
            root.transform.position = pos; root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            float s = Rr(0.85f, 1.25f); root.transform.localScale = Vector3.one * s;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            keep.shadowCastingMode = ShadowCastingMode.Off;
            groundProps.Add(root.transform);
            return root;
        }

        // ======================= fog, drizzle, bounds =======================
        static void BuildFog(Transform fx)
        {
            var cards = new GameObject("FogCards").transform; cards.SetParent(fx, false);
            var quad = new NBMeshB();
            quad.Quad(0, new Vector3(-7f, 0f, 0f), new Vector3(7f, 0f, 0f), new Vector3(7f, 3.4f, 0f), new Vector3(-7f, 3.4f, 0f), 0f);
            int n = quad.uv.Count; quad.uv[n - 4] = new Vector2(0, 0); quad.uv[n - 3] = new Vector2(1, 0); quad.uv[n - 2] = new Vector2(1, 1); quad.uv[n - 1] = new Vector2(0, 1);
            var mesh = NBStreetKit.Save(quad.Build("FogCard"));
            for (int i = 0; i < 70; i++)
            {
                var g = new GameObject("Fog"); g.transform.SetParent(cards, false);
                g.transform.position = new Vector3(Rr(-16f, 12f), Rr(-0.6f, 0.2f), Rr(-30f, StreetEnd + 30f));
                float s = Rr(0.8f, 1.8f); g.transform.localScale = new Vector3(s, Rr(0.7f, 1.3f), 1f);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = NBStreetParts.mFog; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            }
            cards.gameObject.AddComponent<NBFogCards>();

            // drizzle around the camera
            var rain = new GameObject("Drizzle"); rain.transform.SetParent(fx, false);
            var ps = rain.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.startLifetime = 1.6f; main.startSpeed = 0f; main.startSize3D = true;
            main.startSizeX = 0.012f; main.startSizeY = 0.35f; main.startSizeZ = 0.012f; main.maxParticles = 900; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.55f, 0.56f, 0.6f, 0.22f);
            var em = ps.emission; em.rateOverTime = 500f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(22f, 1f, 22f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.6f, 0.9f); vel.y = new ParticleSystem.MinMaxCurve(-7.5f, -6.5f); vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            var pr = rain.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = 0.06f; pr.lengthScale = 1f;
            pr.sharedMaterial = NBStreetKit.Unlit("ST_Rain", AssetDatabase.LoadAssetAtPath<Texture2D>(NBStreetKit.Root + "/Tex/rain.png"), new Color(0.7f, 0.72f, 0.76f, 0.35f), false);
            rain.AddComponent<NBFollowCamera>().offset = new Vector3(0, 7f, 4f);
        }

        static void BuildBounds(Transform world)
        {
            var g = new GameObject("Bounds").transform; g.SetParent(world, false);
            void Wall(Vector3 c, Vector3 s) { var w = new GameObject("Wall"); w.transform.SetParent(g, false); w.transform.position = c; w.AddComponent<BoxCollider>().size = s; w.isStatic = true; }
            Wall(new Vector3(LeftFront + 0.3f, 2f, 140f), new Vector3(0.6f, 6f, 340f));    // left: block fronts and the gaps between them
            Wall(new Vector3(WalkInR + 3.0f, 2f, 140f), new Vector3(0.6f, 6f, 340f));       // right
            Wall(new Vector3(0f, 2f, StreetEnd - 20f), new Vector3(40f, 6f, 0.6f));          // far end (in the fog)
            Wall(new Vector3(0f, 2f, -20f), new Vector3(40f, 6f, 0.6f));                      // factory yard back
        }

        // ======================= player, robot, audio =======================
        static NBPlayer MakePlayer(Vector3 pos, float yaw)
        {
            var go = new GameObject("Player");
            go.layer = 2;
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var cc = go.AddComponent<CharacterController>(); cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.35f; cc.slopeLimit = 50f;
            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(go.transform, false); camGo.transform.localPosition = new Vector3(0, 1.62f, 0);
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 1700f; cam.fieldOfView = 62f;
            cam.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor; cam.backgroundColor = FogColor;
            var cd = camGo.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.AddComponent<AudioListener>();
            var p = go.AddComponent<NBPlayer>(); p.cam = cam; p.walkSpeed = 1.75f; p.sprintSpeed = 2.9f;
            return p;
        }

        static NBStreetRobot MakeRobot()
        {
            var go = new GameObject("UNIT7");
            go.layer = 2;
            var body = go.AddComponent<NBRobotBody>();
            body.Build();
            bool model = false;
            if (NBUnit7.Available) { NBUnit7.SetupImport(); model = NBUnit7.Attach(body); }
            if (!model) Debug.LogWarning("NB street: UNIT7 model missing, using the primitive robot body");
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            var sr = go.AddComponent<NBStreetRobot>();
            sr.head = body.head;
            var eye = new GameObject("EyeLight"); eye.transform.SetParent(body.head, false);
            eye.transform.localPosition = new Vector3(-0.04f, 0.06f, 0.14f);
            var el = eye.AddComponent<Light>(); el.type = LightType.Point; el.color = new Color(1f, 0.08f, 0.04f); el.intensity = 0.5f; el.range = 0.9f; el.shadows = LightShadows.None;
            sr.eye = eye.transform; sr.eyeLight = el;
            { var rs = go.GetComponentsInChildren<Renderer>(); if (rs.Length > 0) { var bb = rs[0].bounds; foreach (var rr in rs) bb.Encapsulate(rr.bounds); Debug.Log($"NB street: robot model={model} height={bb.size.y:0.00} m renderers={rs.Length}"); } }
            var agent = go.AddComponent<NavMeshAgent>(); agent.radius = 0.35f; agent.height = 1.9f; agent.speed = 1.6f; agent.angularSpeed = 240f; agent.enabled = false;
            var src = go.AddComponent<AudioSource>(); src.spatialBlend = 1f; src.minDistance = 2f; src.maxDistance = 50f; src.dopplerLevel = 0f;
            sr.voice = src;
            go.transform.position = new Vector3(0, -40f, -200f);
            return sr;
        }

        const string PackDir = "Assets/NightBuild/Audio";
        static AudioClip Clip(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioDir}/{file}");
        /// First clip that exists: sound-pack paths (relative to Assets/NightBuild/Audio) first, then our CC0 placeholders.
        static AudioClip Pick(params string[] files)
        {
            foreach (var f in files)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>($"{PackDir}/{f}") ?? Clip(f);
                if (c != null) return c;
            }
            return null;
        }
        static AudioClip[] PickAll(params string[] files) => files.Select(f => Pick(f)).Where(c => c != null).Distinct().ToArray();

        static void MakeAudio(Transform parent, NBStreetRobot robot)
        {
            var a = new GameObject("StreetAudio").AddComponent<NBStreetAudio>();
            a.transform.SetParent(parent, false);
            a.wind = Pick("Ambience/nb_amb_street_night.ogg", "wind_loop.ogg");
            a.windStrong = Pick("Ambience/nb_amb_street_wind_strong.ogg");
            a.gusts = PickAll("Ambience/nb_os_wind_gust_01.ogg", "Ambience/nb_os_wind_gust_02.ogg");
            a.drone = Pick("Music/nb_mus_street.ogg", "drone_music.ogg");
            a.cityBed = Pick("night_ambience_bed.ogg");
            a.cityVolume = 0.12f;
            a.dogs = PickAll("Ambience/nb_os_dog_bark_far_01.ogg", "Ambience/nb_os_dog_bark_far_02.ogg", "Ambience/nb_os_dog_bark_far_03.ogg", "Recorded/nb_rec_dog_bark_01.ogg");
            if (a.dogs.Length == 0) a.dogs = PickAll("dog_distant.ogg", "dog_distant_02.ogg");
            a.trains = PickAll("Ambience/nb_os_train_far.ogg", "Recorded/nb_rec_train_passby_01.ogg");
            if (a.trains.Length == 0) a.trains = PickAll("train_distant.ogg", "train_horn_distant.ogg");
            a.lampBuzz = Pick("Ambience/nb_src_sodium_lamp_buzz.ogg", "lamp_buzz.ogg");
            a.lampFlickers = PickAll("Ambience/nb_os_lamp_flicker_01.ogg", "Ambience/nb_os_lamp_flicker_02.ogg", "Ambience/nb_os_lamp_flicker_03.ogg");
            if (a.lampFlickers.Length == 0) a.lampFlickers = PickAll("lamp_spark_01.ogg", "lamp_spark_02.ogg");
            a.lampPop = Pick("Ambience/nb_os_lamp_pop.ogg", "lamp_spark_01.ogg");
            a.robotSteps = PickAll("Robot/nb_robot_step_asphalt_01.ogg", "Robot/nb_robot_step_asphalt_02.ogg", "Robot/nb_robot_step_asphalt_03.ogg", "Robot/nb_robot_step_asphalt_04.ogg");
            if (a.robotSteps.Length == 0) a.robotSteps = PickAll("robot_step_01.ogg", "robot_step_02.ogg", "robot_step_03.ogg", "robot_step_04.ogg");
            a.servo = Pick("Robot/nb_robot_head_snap_01.ogg", "metal_clank_01.ogg");
            a.sting = Pick("Scare/nb_scare_sting_01.ogg", "sting.ogg");
            a.attack = Pick("Scare/nb_scare_kill.ogg", "sting_02.ogg");
            robot.steps = a.robotSteps;
            robot.servo = a.servo;
            var rain = Pick("rain_drizzle_loop.ogg");
            if (rain != null)
            {
                var rs = a.gameObject.AddComponent<AudioSource>(); rs.clip = rain; rs.loop = true; rs.volume = 0.1f; rs.spatialBlend = 0f; rs.playOnAwake = true;
            }
            Debug.Log($"NB street audio: wind={a.wind?.name} music={a.drone?.name} buzz={a.lampBuzz?.name} dogs={a.dogs.Length} trains={a.trains.Length} sting={a.sting?.name} attack={a.attack?.name}");
        }

        // ======================= validation: nothing floats =======================
        /// Raycasts under every ground prop (5 points over its footprint) and snaps it down onto the ground when it floats.
        /// Returns the number of problems left.
        /// Finds big outer walls whose triangles face into their own mesh (culled from outside = see-through from the street).
        /// Heuristic: large vertical triangles lying on the mesh's bounding box faces whose normal points to the box centre.
        public static int CheckInsideOutWalls()
        {
            int bad = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var m = mf.sharedMesh; if (m == null || !m.isReadable || m.vertexCount > 200000) continue;
                var v = m.vertices; var bb = m.bounds; float inArea = 0f;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var t = m.GetTriangles(sm);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                        Vector3 cr = Vector3.Cross(b - a, c - a); float area = cr.magnitude * 0.5f;
                        if (area < 4f) continue;
                        Vector3 nrm = cr.normalized; if (Mathf.Abs(nrm.y) > 0.3f) continue;
                        Vector3 ctr = (a + b + c) / 3f;
                        bool onX = Mathf.Abs(ctr.x - bb.min.x) < 0.05f || Mathf.Abs(ctr.x - bb.max.x) < 0.05f;
                        bool onZ = Mathf.Abs(ctr.z - bb.min.z) < 0.05f || Mathf.Abs(ctr.z - bb.max.z) < 0.05f;
                        if (!onX && !onZ) continue;
                        if (Vector3.Dot(nrm, ctr - bb.center) < 0f) inArea += area;
                    }
                }
                if (inArea > 8f) { bad++; Debug.LogWarning($"NB street: inside-out outer wall on '{mf.name}' ({inArea:F0} m2 facing in)"); }
            }
            Debug.Log($"NB street: inside-out wall check, {bad} meshes flagged");
            return bad;
        }

        public static int ValidateGround(bool fix)
        {
            Physics.SyncTransforms();
            int fixedN = 0, bad = 0;
            var lines = new List<string>();
            var props = groundProps.Count > 0 ? groundProps.Where(t => t != null).ToList() : FindGroundProps();
            foreach (var t in props)
            {
                var rends = t.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;
                var bnd = rends[0].bounds; foreach (var r in rends) bnd.Encapsulate(r.bounds);
                var ownCols = t.GetComponentsInChildren<Collider>(true);
                foreach (var c in ownCols) c.enabled = false;
                Physics.SyncTransforms();
                // sample ground under the footprint (shrunk a little so we don't hit neighbours)
                float maxG = float.NegativeInfinity, minG = float.PositiveInfinity; int hits = 0;
                Vector3 ext = bnd.extents * 0.6f;
                foreach (var o in new[] { Vector3.zero, new Vector3(ext.x, 0, ext.z), new Vector3(-ext.x, 0, ext.z), new Vector3(ext.x, 0, -ext.z), new Vector3(-ext.x, 0, -ext.z) })
                {
                    Vector3 from = new Vector3(bnd.center.x + o.x, bnd.max.y + 0.5f, bnd.center.z + o.z);
                    if (Physics.Raycast(from, Vector3.down, out var hit, bnd.size.y + 6f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                    { hits++; maxG = Mathf.Max(maxG, hit.point.y); minG = Mathf.Min(minG, hit.point.y); }
                }
                foreach (var c in ownCols) c.enabled = true;
                if (hits == 0) { lines.Add($"NO GROUND under {Path(t)}"); bad++; continue; }
                float gap = bnd.min.y - maxG;        // > 0: floating above the highest ground point under it
                if (gap > 0.015f)
                {
                    if (fix) { t.position += Vector3.down * gap; fixedN++; lines.Add($"snapped {Path(t)} down {gap:0.000} m"); }
                    else { lines.Add($"FLOATING {Path(t)} {gap:0.000} m"); bad++; }
                }
                else if (gap < -0.35f && bnd.size.y < 3f)
                {
                    lines.Add($"BURIED {Path(t)} {(-gap):0.00} m"); bad++;
                }
            }
            Physics.SyncTransforms();
            string report = $"NB street ground check: {props.Count} props, snapped {fixedN}, problems {bad}\n" + string.Join("\n", lines);
            Directory.CreateDirectory("Screenshots/street");
            File.WriteAllText("Screenshots/street/ground_check.txt", report);
            Debug.Log(report);
            return bad;
        }

        static List<Transform> FindGroundProps()
        {
            var list = new List<Transform>();
            var props = GameObject.Find("World/Props"); var trees = GameObject.Find("World/Trees");
            foreach (var g in new[] { props, trees }) if (g != null) foreach (Transform c in g.transform) list.Add(c);
            return list;
        }

        static string Path(Transform t) => t.parent != null ? t.parent.name + "/" + t.name + " @" + t.position.ToString("F1") : t.name;

        [MenuItem("NightBuild/Street: Check Ground")]
        public static void ValidateMenu() { groundProps.Clear(); ValidateGround(false); }

        // ======================= nav + occlusion =======================
        static void BakeNav()
        {
            var go = new GameObject("NavMesh");
            var s = go.AddComponent<NavMeshSurface>();
            s.collectObjects = CollectObjects.All;
            s.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            s.layerMask = ~(1 << 2);
            s.BuildNavMesh();
            string p = "Assets/NightBuild/Scenes/Street/NavMesh-Street.asset";
            Directory.CreateDirectory("Assets/NightBuild/Scenes/Street");
            if (s.navMeshData != null)
            {
                if (AssetDatabase.LoadAssetAtPath<NavMeshData>(p) != null) AssetDatabase.DeleteAsset(p);
                AssetDatabase.CreateAsset(s.navMeshData, p);
            }
            // path from the far lamps to the bus stop must exist
            var path = new NavMeshPath();
            bool ok = NavMesh.SamplePosition(new Vector3(1.5f, 0f, 120f), out var a, 3f, NavMesh.AllAreas) && NavMesh.SamplePosition(new Vector3(5.5f, 0.15f, BusZ), out var b, 3f, NavMesh.AllAreas)
                      && NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
            Debug.Log($"NB street: navmesh {(s.navMeshData != null ? "built" : "FAILED")}, lamp->stop path {(ok ? "OK" : "BROKEN")}");
        }

        static void BakeOcclusion()
        {
            if (System.Environment.GetCommandLineArgs().Contains("-nbNoOcclusion")) return;
            StaticOcclusionCulling.smallestOccluder = 6f;
            StaticOcclusionCulling.smallestHole = 0.3f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            var t0 = System.DateTime.Now;
            bool ok = StaticOcclusionCulling.Compute();
            Debug.Log($"NB street: occlusion bake {(ok ? "done" : "FAILED")} in {(System.DateTime.Now - t0).TotalSeconds:0}s");
        }

        static void AddToBuildSettings()
        {
            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == ScenePath)) { list.Add(new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = list.ToArray(); }
        }

        // ======================= offscreen stills =======================
        /// Build, then render the stills in the same editor run (batchmode with a GPU, no window).
        public static void BuildAndStillsBatch()
        {
            int code = 0;
            try { Build(); Stills(); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// Smoke test: a Linux player containing only the Street scene (as the boot scene). Run it afterwards with
        /// -batchmode -nographics -nosound and read its log for "corrupted" / missing-script errors.
        /// Applies the static-batching fix to the saved scene only (no rebuild), then saves.
        public static void FixBatchingBatch()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath);
            FixStaticBatching();
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorApplication.Exit(0);
        }

        /// Like the main game: a boot scene first, then Street via LoadSceneAsync (the snap script does the loading).
        public static void SmokeBuildViaLoadBatch()
        {
            const string boot = "Assets/NightBuild/Scenes/_StreetBootTest.unity";
            var sc = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects, UnityEditor.SceneManagement.NewSceneMode.Single);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(sc, boot);
            var opts = new BuildPlayerOptions { scenes = new[] { boot, ScenePath }, locationPathName = "Builds/StreetViaLoad/street.x86_64", target = BuildTarget.StandaloneLinux64, options = BuildOptions.None };
            var rep = BuildPipeline.BuildPlayer(opts);
            AssetDatabase.DeleteAsset(boot);
            Debug.Log($"NB street smoke build (via load): {rep.summary.result} errors={rep.summary.totalErrors}");
            EditorApplication.Exit(rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        public static void SmokeBuildBatch()
        {
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/StreetSmoke/street.x86_64",
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None
            };
            var rep = BuildPipeline.BuildPlayer(opts);
            Debug.Log($"NB street smoke build: {rep.summary.result} errors={rep.summary.totalErrors} size={rep.summary.totalSize / (1024 * 1024)}MB time={rep.summary.totalTime}");
            EditorApplication.Exit(rep.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        public static void StillsBatch()
        {
            int code = 0;
            try { Stills(); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("NightBuild/Street: Render Stills")]
        public static void Stills()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            string outDir = "Screenshots/street";
            Directory.CreateDirectory(outDir);
            var player = Object.FindFirstObjectByType<NBPlayer>();
            var pc = player.cam;
            var go = new GameObject("StillCam"); var cam = go.AddComponent<Camera>(); cam.CopyFrom(pc);
            var cd = go.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var sg = Object.FindFirstObjectByType<NBStreetGame>();
            var robot = sg != null && sg.robot != null ? sg.robot : Object.FindFirstObjectByType<NBStreetRobot>();
            var game = Object.FindFirstObjectByType<NBStreetGame>();
            // lamps: show flicker lamps on, dead lamp off (the editor doesn't run Update)
            foreach (var l in Object.FindObjectsByType<NBStreetLamp>(FindObjectsSortMode.None))
            {
                bool dead = l.mode == NBStreetLamp.Mode.Dead;
                if (l.lightSrc != null) { l.lightSrc.enabled = !dead; l.lightSrc.shadows = LightShadows.None; }
                if (l.beam != null) l.beam.enabled = !dead;
                if (l.beams != null) foreach (var br in l.beams) if (br != null) br.enabled = !dead;
                if (dead && l.lens != null) foreach (var r in l.lens) { var mpb = new MaterialPropertyBlock(); mpb.SetColor("_EmissionColor", Color.black); r.SetPropertyBlock(mpb); }
            }
            // nearest lamps get shadows like in game
            void Shadows(Vector3 at)
            {
                var ls = Object.FindObjectsByType<NBStreetLamp>(FindObjectsSortMode.None).Where(l => l.mode != NBStreetLamp.Mode.Dead && l.lightSrc != null)
                    .OrderBy(l => Vector3.Distance(l.transform.position, at)).ToList();
                for (int i = 0; i < ls.Count; i++) ls[i].lightSrc.shadows = i < 3 ? LightShadows.Soft : LightShadows.None;
            }
            void RobotAt(Vector3? p, Vector3 look)
            {
                if (robot == null) return;
                if (p == null) { robot.transform.position = new Vector3(0, -40, -200); return; }
                robot.transform.position = p.Value;
                Vector3 d = look - p.Value; d.y = 0; robot.transform.rotation = Quaternion.LookRotation(d.normalized);
                var body = robot.GetComponent<NBRobotBody>(); if (body != null) body.ApplyPose(NBPose.Stand, 1f);
                var skin = robot.GetComponent<NBRobotSkin>(); if (skin != null) skin.Sync();
            }
            var shots = new List<(string name, Vector3 pos, Vector3 look, Vector3? robot)>
            {
                ("01_gate_inside", new Vector3(0.6f, 1.62f, -9f), new Vector3(0.4f, 1.9f, 20f), null),
                ("02_gate_out", new Vector3(-1.0f, 1.62f, 3f), new Vector3(1.2f, 1.6f, 40f), null),
                ("03_mid_street", new Vector3(-4.8f, 1.74f, 92f), new Vector3(0f, 1.8f, 140f), new Vector3(1.6f, 0f, 157.4f)),
                ("04_blocks", new Vector3(5.5f, 1.74f, 100f), new Vector3(-13.5f, 7f, 130f), null),
                ("05_bus_stop", new Vector3(4.6f, 1.74f, 188f), new Vector3(7.2f, 1.3f, BusZ), null),
                ("06_look_back", new Vector3(5.0f, 1.74f, 197f), new Vector3(1.5f, 1.8f, 150f), new Vector3(1.6f, 0f, 185.4f)),
                ("07_courtyard", new Vector3(-8f, 1.74f, 79f), new Vector3(-30f, 1.5f, 86f), null),
                ("08_gate_back", new Vector3(1.0f, 1.74f, 26f), new Vector3(0f, 3f, -5f), null),
                ("09_bus_stop_close", new Vector3(3.3f, 1.66f, 197.6f), new Vector3(7.4f, 1.25f, BusZ + 0.4f), null),
                ("10_robot_lamp", new Vector3(-1.6f, 1.7f, 83f), new Vector3(1.5f, 1.25f, 97.4f), new Vector3(1.5f, 0f, 97.4f)),
                ("11_factory_doors", new Vector3(3.2f, 1.62f, -13.8f), new Vector3(-0.5f, 3.2f, -20.4f), null),
                ("12_spawn_view", new Vector3(0.3f, 1.62f, -18.4f), new Vector3(0.6f, 2.2f, 10f), null),
                ("13_skyline", new Vector3(1.2f, 1.7f, 58f), new Vector3(26f, 15f, 200f), null),
                ("14_newspaper_bin", new Vector3(-5.1f, 1.62f, 32.0f), new Vector3(-6.95f, 0.55f, 33.5f), null),
                ("15_lore_screen", new Vector3(4.6f, 1.62f, 192.5f), new Vector3(6.8f, 1.5f, 195.6f), null),
            };
            var ending = Object.FindFirstObjectByType<NBStreetEnding>();
            if (ending != null && ending.bus != null) ending.bus.gameObject.SetActive(false);
            foreach (var s in shots)
            {
                RobotAt(s.robot, s.pos);
                Shadows(s.pos);
                go.transform.position = s.pos;
                go.transform.rotation = Quaternion.LookRotation(s.look - s.pos);
                // the editor doesn't run NBFogCards: turn the cards to this camera by hand
                foreach (var fc in Object.FindObjectsByType<NBFogCards>(FindObjectsSortMode.None))
                    foreach (Transform c in fc.transform) { Vector3 d = c.position - s.pos; d.y = 0; if (d.sqrMagnitude > 0.0001f) c.rotation = Quaternion.LookRotation(d.normalized, Vector3.up); }
                Render(cam, $"{outDir}/{s.name}.png");
            }
            // the bus at the stop, doors open, lights on; inside, the robot's "reflection" in the window; the CCTV epilogue
            if (ending != null && ending.bus != null)
            {
                var bus = ending.bus; bus.gameObject.SetActive(true); bus.position = ending.busStopPos;
                foreach (var l in ending.headLights) if (l != null) l.enabled = true;
                foreach (var l in ending.interior) if (l != null) { l.enabled = true; l.intensity = 6f; }
                foreach (var r in ending.interiorLamps) if (r != null) { var mpb = new MaterialPropertyBlock(); mpb.SetColor("_EmissionColor", new Color(0.85f, 0.95f, 1f) * 2.2f); r.SetPropertyBlock(mpb); }
                ending.doorL.localPosition += new Vector3(0, 0, -0.62f); ending.doorR.localPosition += new Vector3(0, 0, 0.62f);
                RobotAt(null, Vector3.zero); Shadows(bus.position);
                Vector3 p1 = new Vector3(6.2f, 1.62f, BusZ + 7.5f);
                go.transform.position = p1; go.transform.rotation = Quaternion.LookRotation(bus.position + new Vector3(0, 1.3f, -1f) - p1);
                Render(cam, $"{outDir}/16_bus_arrived.png");
                var rider = ending.busRider != null ? ending.busRider : robot;
                Transform sp = ending.seatPoint != null ? ending.seatPoint : ending.standPoint;
                Vector3 eye = sp.position + Vector3.up * (1.62f - 0.45f);
                if (rider != null)
                {
                    var robotKeep = robot; robot = rider;
                    var ag = robot.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag != null) ag.enabled = false;
                    robot.transform.position = ending.robotMirror.position; robot.transform.rotation = ending.robotMirror.rotation;
                    var body = robot.GetComponent<NBRobotBody>(); if (body != null) body.ApplyPose(NBPose.Stand, 1f);
                    var skin = robot.GetComponent<NBRobotSkin>(); if (skin != null) skin.Sync();
                    robot = robotKeep;
                }
                go.transform.position = eye;
                go.transform.rotation = Quaternion.LookRotation((rider != null ? rider.transform.position + Vector3.up * 1.0f : eye + sp.right) - eye);
                Render(cam, $"{outDir}/17_bus_window.png");
                if (rider != null) rider.transform.position = new Vector3(0, -40f, -200f);
                RobotAt(null, Vector3.zero);
                bus.position = ending.busStopPos + Vector3.forward * 25f;
            }
            if (ending != null && ending.cctvCam != null)
            {
                foreach (var w in ending.windowRobots) if (w != null) w.SetActive(true);
                if (ending.cctvVolume != null) ending.cctvVolume.weight = 1f;
                go.transform.SetPositionAndRotation(ending.cctvCam.transform.position, ending.cctvCam.transform.rotation);
                float fov = cam.fieldOfView; cam.fieldOfView = ending.cctvCam.fieldOfView;
                Render(cam, $"{outDir}/18_cctv_epilogue.png");
                cam.fieldOfView = fov;
            }
            Object.DestroyImmediate(go);
        }

        static void Render(Camera cam, string path)
        {
            const int w = 1920, h = 1080;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            cam.targetTexture = rt;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 4; i++) cam.Render();
            var ms = sw.ElapsedMilliseconds / 4f;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            Debug.Log($"NB street: wrote {path} ({ms:0.0} ms/frame CPU-side editor render)");
        }
    }
}
