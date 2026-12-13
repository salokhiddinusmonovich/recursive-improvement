using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NightBuild.EditorTools
{
    /// Procedural street parts: khrushchevka panel blocks, birches and poplars, cobra-head lamps on concrete poles,
    /// the diamond-relief factory fence, sliding gate, guard booth, bus pavilion, kiosk, phone booth, garages,
    /// playground frames, light cones and wires. Everything is built standing on y = 0 (bases buried a little).
    public static class NBStreetParts
    {
        // ======================= materials (shared) =======================
        public static Material mPanel, mPanel2, mPanel3, mSeam, mFrame, mGlass, mGlassStair, mSill, mSlab, mBalcMetal, mBalcGlass,
            mDoor, mPlinth, mRoof, mConcrete, mConcreteDark, mRust, mRustRed, mSteelDark, mBrick, mBrickWhite, mWood, mBark, mBarkPoplar,
            mWhitewash, mTwig, mLeaf, mLens, mBulb, mFence, mGarageDoor, mCorrugated, mAsphalt, mAsphaltPatch, mPavers, mCurb, mLawn,
            mLeavesGround, mMud, mYard, mGravel, mPuddle, mLeafDecal, mCone, mFog, mWire, mPaper, mGlazing, mPaintBlue, mPaintRed, mPaintCream,
            mGlow, mTvGlass, mDrip, mRustStreak, mGrimeTop, mGrimeBottom, mDamp, mMosaic, mKioskGoods, mGlassClear,
            mTulle, mDrape, mPaperWin, mDumpster, mHalo, mBeam, mBoarded, mVoid, mLaundry, mLitD, mLitE, mBalcLit;
        public static Material[] mLit;   // warm curtains (emissive)
        public static Material mCurtainDim;

        static Texture2D T(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{NBStreetKit.Root}/Tex/{file}");

        static Texture2D TN(string file)
        {
            string p = $"{NBStreetKit.Root}/Tex/{file}";
            var imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp != null && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static Texture2D TA(string file)
        {
            string p = $"{NBStreetKit.Root}/Tex/{file}";
            var imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp != null && (!imp.alphaIsTransparency || imp.wrapMode != TextureWrapMode.Clamp))
            { imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static Texture2D TAW(string file)
        {
            string p = $"{NBStreetKit.Root}/Tex/{file}";
            var imp = AssetImporter.GetAtPath(p) as TextureImporter;
            if (imp != null && (!imp.alphaIsTransparency || imp.wrapMode != TextureWrapMode.Repeat))
            { imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Repeat; imp.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        /// A decal quad on a wall facing -Z (in the given builder space): x0..x1, y0..y1 at z, UV 0..uMax x 0..1.
        static void WallDecal(NBMeshB b, int sub, float x0, float x1, float y0, float y1, float z, float uMax = 1f)
        {
            b.Quad(sub, new Vector3(x1, y0, z), new Vector3(x0, y0, z), new Vector3(x0, y1, z), new Vector3(x1, y1, z), 0f);
            int n = b.uv.Count;
            b.uv[n - 4] = new Vector2(uMax, 0); b.uv[n - 3] = new Vector2(0, 0); b.uv[n - 2] = new Vector2(0, 1); b.uv[n - 1] = new Vector2(uMax, 1);
        }

        public static void MakeMaterials()
        {
            var K = typeof(NBStreetKit);
            string S(params string[] k) => NBStreetKit.FindSet(k);
            mPanel = NBStreetKit.Mat("ST_Panel", S("precast_concrete_wall", "concrete_slab_wall", "dirty_concrete"), 3.0f, new Color(0.78f, 0.77f, 0.74f), 0.12f);
            mPanel2 = NBStreetKit.Mat("ST_Panel2", S("concrete_slab_wall", "precast_concrete_wall"), 3.0f, new Color(0.74f, 0.73f, 0.72f), 0.12f);
            mPanel3 = NBStreetKit.Mat("ST_Panel3", S("concrete_wall_008", "precast_concrete_wall"), 2.6f, new Color(0.80f, 0.76f, 0.70f), 0.12f);
            mSeam = NBStreetKit.Mat("ST_Seam", null, 1, new Color(0.11f, 0.105f, 0.10f), 0.1f);
            mFrame = NBStreetKit.MatTex("ST_Frame", T("frame_paint.png"), Vector2.one, new Color(0.62f, 0.6f, 0.55f), 0.2f);
            mGlass = NBStreetKit.Mat("ST_Glass", null, 1, new Color(0.02f, 0.023f, 0.027f), 0.82f);
            mGlassStair = NBStreetKit.MatTex("ST_GlassStair", null, Vector2.one, new Color(0.05f, 0.05f, 0.045f), 0.6f, null, new Color(0.10f, 0.11f, 0.09f));
            mSill = NBStreetKit.Mat("ST_Sill", S("rusty_painted_metal", "corrugated_iron_02"), 1.0f, new Color(0.45f, 0.45f, 0.44f), 0.3f);
            mSlab = NBStreetKit.Mat("ST_Slab", S("concrete_wall_008", "cracked_concrete", "dirty_concrete"), 2.0f, new Color(0.7f, 0.69f, 0.66f), 0.1f);
            mBalcMetal = NBStreetKit.Mat("ST_BalcMetal", S("corrugated_iron_02", "rusty_corrugated_iron"), 1.2f, new Color(0.62f, 0.6f, 0.56f), 0.25f);
            mBalcGlass = NBStreetKit.Mat("ST_BalcGlass", null, 1, new Color(0.03f, 0.035f, 0.04f), 0.75f);
            mDoor = NBStreetKit.Mat("ST_Door", S("rusty_painted_metal", "weathered_planks"), 1.2f, new Color(0.36f, 0.24f, 0.18f), 0.25f);
            mPlinth = NBStreetKit.Mat("ST_Plinth", S("cracked_concrete", "concrete_wall_008", "dirty_concrete"), 2.0f, new Color(0.52f, 0.5f, 0.47f), 0.1f);
            mRoof = NBStreetKit.Mat("ST_Roof", S("bitumen", "tarred_gravel"), 3f, new Color(0.4f, 0.4f, 0.4f), 0.15f);
            mConcrete = NBStreetKit.Mat("ST_Concrete", S("concrete_wall_008", "cracked_concrete", "dirty_concrete"), 2.0f, new Color(0.72f, 0.7f, 0.66f), 0.1f);
            mConcreteDark = NBStreetKit.Mat("ST_ConcreteDark", S("cracked_concrete", "concrete_wall_008"), 2.0f, new Color(0.48f, 0.47f, 0.45f), 0.1f);
            mRust = NBStreetKit.Mat("ST_Rust", S("rusty_metal_shutter", "rusty_corrugated_iron", "rusty_painted_metal"), 1.5f, new Color(0.75f, 0.72f, 0.7f), 0.25f, 0.2f);
            mRustRed = NBStreetKit.Mat("ST_RustRed", S("rusty_painted_metal"), 1.2f, new Color(0.62f, 0.32f, 0.26f), 0.25f, 0.1f);
            mSteelDark = NBStreetKit.Mat("ST_SteelDark", S("rusty_painted_metal"), 1.0f, new Color(0.22f, 0.22f, 0.22f), 0.3f, 0.3f);
            mBrick = NBStreetKit.Mat("ST_Brick", S("factory_brick", "broken_brick_wall"), 2.2f, new Color(0.7f, 0.62f, 0.58f), 0.1f);
            mBrickWhite = NBStreetKit.Mat("ST_BrickWhite", S("white_bricks", "factory_brick"), 2.2f, new Color(0.72f, 0.7f, 0.66f), 0.1f);
            mWood = NBStreetKit.Mat("ST_Wood", S("weathered_planks"), 1.5f, new Color(0.6f, 0.55f, 0.48f), 0.15f);
            mBark = NBStreetKit.MatTex("ST_BirchBark", T("birch_bark.png"), new Vector2(1f, 0.25f), new Color(0.8f, 0.8f, 0.78f), 0.1f, TN("birch_bark_nor.png"));
            string bark = S("tree_bark_03", "bark_bluegum");
            mBarkPoplar = NBStreetKit.Mat("ST_PoplarBark", bark, 1.2f, new Color(0.55f, 0.53f, 0.5f), 0.08f, 0f, 1.4f);
            mWhitewash = NBStreetKit.Mat("ST_Whitewash", S("worn_plaster_wall", "painted_plaster_wall"), 1.0f, new Color(0.8f, 0.8f, 0.77f), 0.08f);
            mTwig = NBStreetKit.Mat("ST_Twig", bark, 0.8f, new Color(0.28f, 0.25f, 0.23f), 0.05f);
            mLeaf = NBStreetKit.MatTex("ST_LeafCard", TA("leaf_cluster.png"), Vector2.one, new Color(0.75f, 0.7f, 0.62f), 0.15f, null, null, null, true);
            mLens = NBStreetKit.MatTex("ST_Lens", null, Vector2.one, new Color(0.9f, 0.75f, 0.5f), 0.4f, null, new Color(1f, 0.55f, 0.18f) * 3f);
            mBulb = NBStreetKit.MatTex("ST_Bulb", null, Vector2.one, new Color(0.9f, 0.8f, 0.6f), 0.4f, null, new Color(1f, 0.72f, 0.4f) * 2.5f);
            mFence = NBStreetKit.MatTex("ST_FencePanel", T("fence_panel.png"), Vector2.one, new Color(0.82f, 0.8f, 0.76f), 0.08f, TN("fence_panel_nor.png"));
            mGarageDoor = NBStreetKit.MatTex("ST_GarageDoor", T("garage_door.png"), Vector2.one, Color.white, 0.25f);
            mCorrugated = NBStreetKit.Mat("ST_Corrugated", S("rusty_corrugated_iron", "corrugated_iron_02"), 2.0f, new Color(0.7f, 0.68f, 0.66f), 0.25f, 0.2f);
            mAsphalt = NBStreetKit.Mat("ST_Asphalt", S("road_damaged", "asphalt_02", "asphalt_04"), 5.0f, new Color(0.62f, 0.66f, 0.72f), 0.58f, 0f, 1.2f);
            NBStreetKit.WetReflections(mAsphalt);
            mAsphaltPatch = NBStreetKit.Mat("ST_AsphaltPatch", S("asphalt_04", "tarred_gravel", "asphalt_02"), 2.5f, new Color(0.42f, 0.42f, 0.42f), 0.38f);
            mPavers = NBStreetKit.Mat("ST_Pavers", S("square_concrete_pavers", "concrete_pavement", "checkered_pavement_tiles"), 2.0f, new Color(0.5f, 0.53f, 0.57f), 0.3f);
            mCurb = NBStreetKit.Mat("ST_Curb", S("concrete_wall_008", "cracked_concrete"), 1.0f, new Color(0.78f, 0.77f, 0.74f), 0.1f);
            mLawn = NBStreetKit.Mat("ST_Lawn", S("withered_grass", "brown_mud"), 3.0f, new Color(0.58f, 0.56f, 0.5f), 0.08f);
            mLeavesGround = NBStreetKit.Mat("ST_LeavesGround", S("dry_decay_leaves", "forest_leaves_02"), 2.5f, new Color(0.6f, 0.56f, 0.5f), 0.1f);
            mMud = NBStreetKit.Mat("ST_Mud", S("brown_mud", "gravel_road"), 2.5f, new Color(0.5f, 0.47f, 0.43f), 0.35f);
            mYard = NBStreetKit.Mat("ST_Yard", S("concrete_pavement", "cracked_concrete"), 4.0f, new Color(0.6f, 0.59f, 0.56f), 0.15f);
            mGravel = NBStreetKit.Mat("ST_Gravel", S("gravel_road", "brown_mud"), 3.0f, new Color(0.55f, 0.53f, 0.5f), 0.12f);
            mPuddle = NBStreetKit.Decal("ST_Puddle", TA("puddle.png"), new Color(2.2f, 2.1f, 2.0f, 0.9f), 0.96f);
            NBStreetKit.WetReflections(mPuddle);
            mLeafDecal = NBStreetKit.MatTex("ST_LeafDecal", TA("leaf_scatter.png"), Vector2.one, new Color(0.85f, 0.8f, 0.72f), 0.2f, null, null, null, true);
            mCone = NBStreetKit.Unlit("ST_LightCone", null, new Color(1f, 0.6f, 0.28f, 0.012f), true);
            mFog = NBStreetKit.Unlit("ST_FogCard", TA("fog_card.png"), new Color(0.36f, 0.36f, 0.37f, 0.10f), false);
            mGlow = NBStreetKit.Unlit("ST_Glow", TA("glow.png"), new Color(1f, 0.68f, 0.42f, 0.28f), true);
            mWire = NBStreetKit.Mat("ST_Wire", null, 1, new Color(0.05f, 0.05f, 0.05f), 0.2f);
            mPaper = NBStreetKit.MatTex("ST_Notices", TA("notices.png"), Vector2.one, new Color(0.85f, 0.83f, 0.78f), 0.05f, null, null, null, true);
            mGlazing = NBStreetKit.MatTex("ST_Glazing", T("glazing.png"), Vector2.one, Color.white, 0.5f, null, new Color(1f, 0.75f, 0.45f) * 0.9f, T("glazing_em.png"));
            mPaintBlue = NBStreetKit.Mat("ST_PaintBlue", S("rusty_painted_metal"), 1.2f, new Color(0.32f, 0.45f, 0.55f), 0.25f);
            mPaintRed = NBStreetKit.Mat("ST_PaintRed", S("rusty_painted_metal"), 1.2f, new Color(0.62f, 0.25f, 0.2f), 0.25f);
            mPaintCream = NBStreetKit.Mat("ST_PaintCream", S("painted_plaster_wall", "worn_plaster_wall"), 1.2f, new Color(0.78f, 0.74f, 0.62f), 0.15f);
            mLit = new[]
            {
                NBStreetKit.MatTex("ST_LitA", T("curtain_warm_a.png"), Vector2.one, new Color(0.3f, 0.2f, 0.12f), 0.5f, null, Color.white * 1.3f, T("curtain_warm_a.png")),
                NBStreetKit.MatTex("ST_LitB", T("curtain_warm_b.png"), Vector2.one, new Color(0.3f, 0.25f, 0.18f), 0.5f, null, Color.white * 1.1f, T("curtain_warm_b.png")),
                NBStreetKit.MatTex("ST_LitC", T("curtain_orange.png"), Vector2.one, new Color(0.3f, 0.18f, 0.1f), 0.5f, null, Color.white * 1.2f, T("curtain_orange.png")),
            };
            mCurtainDim = NBStreetKit.MatTex("ST_CurtainDim", T("curtain_dim.png"), Vector2.one, new Color(0.18f, 0.17f, 0.16f), 0.5f);
            mDrip = NBStreetKit.Decal("ST_DripSill", TA("drip_sill.png"), Color.white);
            mRustStreak = NBStreetKit.Decal("ST_RustStreak", TA("rust_streak.png"), Color.white);
            mGrimeTop = NBStreetKit.Decal("ST_GrimeTop", TAW("grime_top.png"), Color.white);
            mGrimeBottom = NBStreetKit.Decal("ST_GrimeBottom", TAW("grime_bottom.png"), Color.white);
            mDamp = NBStreetKit.Decal("ST_Damp", TAW("damp_stains.png"), Color.white);
            mMosaic = NBStreetKit.MatTex("ST_Mosaic", T("mosaic.png"), Vector2.one, new Color(0.9f, 0.9f, 0.88f), 0.35f);
            mKioskGoods = NBStreetKit.MatTex("ST_KioskGoods", T("kiosk_goods.png"), Vector2.one, new Color(0.8f, 0.8f, 0.8f), 0.2f);
            mGlassClear = NBStreetKit.Decal("ST_GlassClear", null, new Color(0.06f, 0.07f, 0.075f, 0.38f), 0.92f);
            mTulle = NBStreetKit.MatTex("ST_Tulle", T("curtain_tulle.png"), Vector2.one, new Color(0.22f, 0.21f, 0.2f), 0.5f);
            mDrape = NBStreetKit.MatTex("ST_Drape", T("curtain_drape.png"), Vector2.one, new Color(0.25f, 0.23f, 0.2f), 0.4f);
            mPaperWin = NBStreetKit.MatTex("ST_PaperWindow", T("window_paper.png"), Vector2.one, new Color(0.4f, 0.38f, 0.34f), 0.2f);
            mDumpster = NBStreetKit.Mat("ST_DumpsterGreen", S("rusty_painted_metal"), 1.2f, new Color(0.30f, 0.40f, 0.30f), 0.3f, 0.15f);
            mHalo = NBStreetKit.Unlit("ST_Halo", TA("halo.png"), new Color(1f, 0.66f, 0.42f, 0.085f), true);
            mBeam = NBStreetKit.Unlit("ST_Beam", TA("beam.png"), new Color(1f, 0.66f, 0.42f, 0.06f), true);
            mBoarded = NBStreetKit.Mat("ST_Boarded", S("weathered_planks"), 0.8f, new Color(0.5f, 0.45f, 0.38f), 0.1f);
            mVoid = NBStreetKit.MatTex("ST_VoidWindow", null, Vector2.one, new Color(0.006f, 0.006f, 0.007f), 0.05f);
            mLaundry = NBStreetKit.MatTex("ST_Laundry", TAW("laundry.png"), Vector2.one, new Color(0.8f, 0.8f, 0.78f), 0.05f, null, null, null, true);
            mLitD = NBStreetKit.MatTex("ST_LitD", T("curtain_warm_b.png"), Vector2.one, new Color(0.15f, 0.2f, 0.12f), 0.5f, null, new Color(0.55f, 0.75f, 0.45f) * 1.1f, T("curtain_warm_b.png"));
            mLitE = NBStreetKit.MatTex("ST_LitE", T("curtain_tulle.png"), Vector2.one, new Color(0.2f, 0.2f, 0.22f), 0.5f, null, new Color(0.85f, 0.88f, 1f) * 1.6f, T("curtain_tulle.png"));
            mBalcLit = NBStreetKit.MatTex("ST_BalcLit", null, Vector2.one, new Color(0.05f, 0.04f, 0.03f), 0.7f, null, new Color(1f, 0.62f, 0.3f) * 0.35f);
            mTvGlass = NBStreetKit.MatTex("ST_TV", null, Vector2.one, new Color(0.05f, 0.07f, 0.1f), 0.6f, null, new Color(0.35f, 0.5f, 0.9f) * 0.9f);
        }

        // ======================= khrushchevka =======================
        public const float FloorH = 2.7f, Plinth = 0.9f, BayW = 3.2f;
        // submesh ids
        const int SWall = 0, SSeam = 1, SFrame = 2, SGlass = 3, SSill = 4, SSlab = 5, SBalc = 6, SBalcGlass = 7, SDoor = 8, SPlinth = 9, SRoof = 10, SStair = 11, SLit0 = 12, SCurtain = 15, SBulb = 16, STv = 17,
            SDrip = 18, SGrimeTop = 19, SGrimeBot = 20, SDamp = 21, STulle = 22, SDrape = 23, SPaperW = 24, SRustS = 25, SPipe = 26, SLitD = 27, SLitE = 28, SBalcLit = 29, SBoard = 30, SVoid = 31, SLaundry = 32;

        public class BlockInfo
        {
            public List<Vector3> entranceLights = new List<Vector3>();   // local positions of the porch bulbs
            public List<Vector3> benches = new List<Vector3>();           // local spots for benches by the porches
            public List<Vector3> tvWindows = new List<Vector3>();
            public List<Rect> litWindowRects = new List<Rect>();      // front lit windows (local x/y), for story props
            public float length, top;
        }

        /// A 5-storey 1-464-style panel block. Local space: facade from x=0..L along +X, front at z=0 facing -Z, depth D along +Z.
        /// Set before building one block: that entrance bay gets no baked door (a breakable one goes in its place).
        public static int OpenDoorBay = -1;
        public static GameObject Khrushchevka(string name, Transform parent, int bays, int floors, int seed, Material wall, int litWindows, bool tv, out BlockInfo info, float abandon = 0f)
        {
            var r = new System.Random(seed);
            info = new BlockInfo();
            float L = bays * BayW, D = 11.2f;
            float top = Plinth + floors * FloorH;
            var b = new NBMeshB();
            int sections = Mathf.Max(1, bays / 5);
            var entranceBays = new HashSet<int>();
            for (int s = 0; s < sections; s++) entranceBays.Add(Mathf.Clamp(s * bays / sections + bays / sections / 2, 0, bays - 1));

            // lit windows: chosen at random over the front
            var lit = new Dictionary<(int, int), int>();
            for (int i = 0; i < litWindows * 4 && lit.Count < litWindows; i++)
            {
                int bay = r.Next(bays), fl = r.Next(floors);
                if (entranceBays.Contains(bay)) continue;
                int lk = r.Next(5); lit[(bay, fl)] = lk < 3 ? SLit0 + lk : (lk == 3 ? SLitD : SLitE);
            }
            (int, int) tvWin = (-1, -1);
            if (tv) for (int i = 0; i < 20; i++) { int bay = r.Next(bays), fl = 1 + r.Next(floors - 1); if (!entranceBays.Contains(bay) && !lit.ContainsKey((bay, fl))) { tvWin = (bay, fl); break; } }

            // balconies: two bays per section, floors 1..n-1
            var balc = new HashSet<int>();
            for (int bay = 0; bay < bays; bay++) if (!entranceBays.Contains(bay) && (bay % 5 == 1 || bay % 5 == 3)) balc.Add(bay);

            // --- front facade ---
            for (int bay = 0; bay < bays; bay++)
            {
                float x0 = bay * BayW, x1 = x0 + BayW, cx = (x0 + x1) * 0.5f;
                var holes = new List<Rect>();
                bool ent = entranceBays.Contains(bay);
                if (ent)
                {
                    holes.Add(new Rect(cx - 0.65f, 0.3f, 1.3f, 2.25f));                         // door
                    for (int f = 0; f < floors - 1; f++) holes.Add(new Rect(cx - 0.6f, Plinth + (f + 0.5f) * FloorH + 0.75f, 1.2f, 1.15f)); // stair windows, half a floor up
                }
                else
                {
                    for (int f = 0; f < floors; f++)
                    {
                        float ww = balc.Contains(bay) && f > 0 ? 1.4f : 1.5f;
                        holes.Add(new Rect(cx - ww * 0.5f, Plinth + f * FloorH + 0.85f, ww, 1.42f));
                    }
                }
                WallWithHoles(b, SWall, x0, x1, Plinth, top, holes, 0f, -1f);
                // plinth band (no holes) below the first floor, except the door
                if (ent)
                {
                    PlinthPiece(b, x0, cx - 0.65f, -0.3f, Plinth, 0f);
                    PlinthPiece(b, cx + 0.65f, x1, -0.3f, Plinth, 0f);
                    PlinthPiece(b, cx - 0.65f, cx + 0.65f, -0.3f, 0.3f, 0f);
                }
                else PlinthPiece(b, x0, x1, -0.3f, Plinth, 0f);
                if (!ent) WallDecal(b, SGrimeBot, x0, x1, 0.0f, 1.55f, -0.018f, BayW / 4f);
                else { WallDecal(b, SGrimeBot, x0, cx - 0.66f, 0.3f, 1.4f, -0.018f, 0.4f); WallDecal(b, SGrimeBot, cx + 0.66f, x1, 0.3f, 1.4f, -0.018f, 0.4f); }

                for (int hI = 0; hI < holes.Count; hI++)
                {
                    var h = holes[hI];
                    bool isDoor = ent && hI == 0;
                    if (isDoor)
                    {
                        Reveal(b, h, 0f, 0.25f, SPlinth);
                        if (bay != OpenDoorBay)
                        {
                            b.QuadW(SDoor, new Vector3(h.xMax, h.yMin, 0.25f), new Vector3(h.xMin, h.yMin, 0.25f), new Vector3(h.xMin, h.yMax, 0.25f), new Vector3(h.xMax, h.yMax, 0.25f));
                            // door split + handle
                            b.Box(SFrame, new Vector3(h.center.x - 0.02f, h.yMin, 0.22f), new Vector3(h.center.x + 0.02f, h.yMax, 0.25f));
                            b.Box(SSill, new Vector3(h.center.x + 0.08f, 1.25f, 0.2f), new Vector3(h.center.x + 0.22f, 1.29f, 0.25f));
                        }
                        // porch slab, steps, canopy
                        b.Box(SSlab, new Vector3(h.xMin - 0.6f, -0.3f, -1.6f), new Vector3(h.xMax + 0.6f, 0.3f, 0f));
                        b.Box(SSlab, new Vector3(h.xMin - 0.3f, -0.3f, -2.0f), new Vector3(h.xMax + 0.3f, 0.15f, -1.6f));
                        b.Box(SSlab, new Vector3(h.xMin - 0.55f, 2.85f, -1.5f), new Vector3(h.xMax + 0.55f, 3.0f, 0f));
                        b.Tube(SBalc, new Vector3(h.xMin - 0.45f, 0.3f, -1.4f), new Vector3(h.xMin - 0.45f, 2.85f, -1.4f), 0.035f, 0.035f, 6);
                        b.Tube(SBalc, new Vector3(h.xMax + 0.45f, 0.3f, -1.4f), new Vector3(h.xMax + 0.45f, 2.85f, -1.4f), 0.035f, 0.035f, 6);
                        // the bulb under the canopy
                        b.Box(SBulb, new Vector3(h.center.x - 0.08f, 2.66f, -0.5f), new Vector3(h.center.x + 0.08f, 2.85f, -0.34f));
                        info.entranceLights.Add(new Vector3(h.center.x, 2.6f, -0.45f));
                        info.benches.Add(new Vector3(h.xMax + 1.9f, 0f, -2.6f));
                        continue;
                    }
                    int fl = ent ? -1 : hI;
                    Reveal(b, h, 0f, 0.2f, SSeam);
                    int glass = SGlass;
                    if (ent) glass = SStair;
                    else if (lit.TryGetValue((bay, fl), out int ls)) { glass = ls; info.litWindowRects.Add(h); }
                    else if ((bay, fl) == tvWin) { glass = STv; info.tvWindows.Add(new Vector3(h.center.x, h.center.y, 0.1f)); }
                    else
                    {
                        double cv = r.NextDouble();
                        double ab = r.NextDouble();
                        if (ab < abandon * 0.5) glass = SVoid; else if (ab < abandon) glass = SBoard;
                        else if (cv < 0.14) glass = SCurtain; else if (cv < 0.27) glass = STulle; else if (cv < 0.35) glass = SDrape; else if (cv < 0.375) glass = SPaperW;
                    }
                    WindowFill(b, h, 0.14f, glass, r);
                    // dirty water runs down from the sill
                    if (r.NextDouble() < 0.75) WallDecal(b, SDrip, h.xMin - 0.08f, h.xMax + 0.08f, h.yMin - 0.05f - (0.9f + (float)r.NextDouble() * 0.9f), h.yMin - 0.04f, -0.016f);
                    // galvanised sill
                    b.Box(SSill, new Vector3(h.xMin - 0.04f, h.yMin - 0.04f, -0.12f), new Vector3(h.xMax + 0.04f, h.yMin, 0.14f));
                    // balcony
                    if (!ent && balc.Contains(bay) && fl > 0)
                    {
                        Balcony(b, h, cx, Plinth + fl * FloorH, r, lit.ContainsKey((bay, fl)));
                        float sy = Plinth + fl * FloorH - 0.21f;
                        WallDecal(b, SRustS, cx - 1.35f, cx - 0.2f, sy - 1.3f, sy, -0.017f);
                        WallDecal(b, SRustS, cx + 0.2f, cx + 1.35f, sy - 1.1f, sy, -0.017f);
                    }
                }
            }
            // horizontal + vertical panel seams on the front
            for (int f = 0; f <= floors; f++)
            {
                float y = Plinth + f * FloorH;
                b.Box(SSeam, new Vector3(0, y - 0.02f, -0.012f), new Vector3(L, y + 0.02f, 0.0f));
            }
            for (int bay = 0; bay <= bays; bay++)
            {
                float x = bay * BayW;
                b.Box(SSeam, new Vector3(x - 0.03f, Plinth, -0.02f), new Vector3(x + 0.03f, top, 0.0f));
            }
            // soot and wet streaks hanging from the parapet
            WallDecal(b, SGrimeTop, 0f, L, top - 0.42f, top, -0.019f, L / 4f);
            // drainpipes (galvanised, rusty joints): at both ends and between sections, with a funnel and an outlet elbow
            {
                var pipeX = new List<float> { 0.35f, L - 0.35f };
                for (int s2 = 1; s2 < sections; s2++) pipeX.Add(s2 * L / sections + 0.12f);
                foreach (float px in pipeX)
                {
                    const float pz = -0.16f, pr = 0.06f;
                    b.Box(SPipe, new Vector3(px - 0.16f, top + 0.05f, pz - 0.14f), new Vector3(px + 0.16f, top + 0.32f, pz + 0.14f));   // funnel at the gutter
                    b.Tube(SPipe, new Vector3(px, top + 0.05f, pz), new Vector3(px, 0.45f, pz), pr, pr, 8);
                    for (float jy = top - 1.2f; jy > 1f; jy -= 1.5f) b.Tube(SPipe, new Vector3(px, jy, pz), new Vector3(px, jy + 0.1f, pz), pr + 0.012f, pr + 0.012f, 8);
                    for (float jy = top - 0.6f; jy > 1f; jy -= 2.7f) b.Box(SSill, new Vector3(px - 0.012f, jy, pz), new Vector3(px + 0.012f, jy + 0.03f, 0f));   // wall brackets
                    b.Tube(SPipe, new Vector3(px, 0.45f, pz), new Vector3(px, 0.18f, pz - 0.3f), pr, pr * 1.1f, 8);              // outlet elbow
                    WallDecal(b, SRustS, px - 0.35f, px + 0.35f, 0.2f, 1.6f, -0.02f);
                }
            }

            // --- back facade (simple: windows, no balconies), facing +Z at z = D ---
            {
                var save = b.M;
                b.M = save * Matrix4x4.TRS(new Vector3(L, 0, D), Quaternion.Euler(0, 180, 0), Vector3.one);
                for (int bay = 0; bay < bays; bay++)
                {
                    float x0 = bay * BayW, x1 = x0 + BayW, cx = (x0 + x1) * 0.5f;
                    var holes = new List<Rect>();
                    for (int f = 0; f < floors; f++) holes.Add(new Rect(cx - 0.75f, Plinth + f * FloorH + 0.85f, 1.5f, 1.42f));
                    WallWithHoles(b, SWall, x0, x1, Plinth, top, holes, 0f, -1f);
                    PlinthPiece(b, x0, x1, -0.3f, Plinth, 0f);
                    foreach (var h in holes)
                    {
                        Reveal(b, h, 0f, 0.2f, SSeam);
                        { double cv = r.NextDouble(); WindowFill(b, h, 0.14f, cv < 0.05 ? SLit0 + r.Next(3) : cv < 0.2 ? SCurtain : cv < 0.32 ? STulle : cv < 0.38 ? SDrape : SGlass, r); }
                        b.Box(SSill, new Vector3(h.xMin - 0.04f, h.yMin - 0.04f, -0.12f), new Vector3(h.xMax + 0.04f, h.yMin, 0.14f));
                    }
                }
                for (int f = 0; f <= floors; f++) { float y = Plinth + f * FloorH; b.Box(SSeam, new Vector3(0, y - 0.02f, -0.012f), new Vector3(L, y + 0.02f, 0f)); }
                for (int bay = 0; bay <= bays; bay++) { float x = bay * BayW; b.Box(SSeam, new Vector3(x - 0.02f, Plinth, -0.012f), new Vector3(x + 0.02f, top, 0f)); }
                b.M = save;
            }
            // --- end walls (blank panels with seams) ---
            foreach (bool left in new[] { true, false })
            {
                float x = left ? 0f : L;
                Vector3 a0 = new Vector3(x, Plinth, left ? 0 : D), a1 = new Vector3(x, Plinth, left ? D : 0);   // winding: normal points out (-x on the left end, +x on the right); it used to point in, and the end walls were culled from outside ("wireframe" blocks)
                b.QuadW(SWall, a0, a1, a1 + Vector3.up * (top - Plinth), a0 + Vector3.up * (top - Plinth), 1f);
                Vector3 p0 = new Vector3(x, -0.3f, left ? 0 : D), p1 = new Vector3(x, -0.3f, left ? D : 0);
                b.QuadW(SPlinth, p0, p1, p1 + Vector3.up * (Plinth + 0.3f), p0 + Vector3.up * (Plinth + 0.3f), 1f);
                float o = left ? -0.012f : 0.012f;
                for (int f = 0; f <= floors; f++) { float y = Plinth + f * FloorH; b.Box(SSeam, new Vector3(Mathf.Min(x, x + o), y - 0.02f, 0), new Vector3(Mathf.Max(x, x + o), y + 0.02f, D)); }
                for (float z = 2.8f; z < D; z += 2.8f) b.Box(SSeam, new Vector3(Mathf.Min(x, x + o), Plinth, z - 0.03f), new Vector3(Mathf.Max(x, x + o), top, z + 0.03f));
                float od = left ? -0.02f : 0.02f;
                Vector3 e0 = new Vector3(x + od, 0f, left ? 0 : D), e1 = new Vector3(x + od, 0f, left ? D : 0);
                // big damp patches, soot from the roof and splash grime near the ground
                b.Quad(SDamp, e0 + Vector3.up * Plinth, e1 + Vector3.up * Plinth, e1 + Vector3.up * top, e0 + Vector3.up * top, 0f);
                { int n = b.uv.Count; float u0 = (float)r.NextDouble(); b.uv[n - 4] = new Vector2(u0, 0); b.uv[n - 3] = new Vector2(u0 + D / 7f, 0); b.uv[n - 2] = new Vector2(u0 + D / 7f, (top - Plinth) / 7f); b.uv[n - 1] = new Vector2(u0, (top - Plinth) / 7f); }
                b.Quad(SGrimeTop, e0 + Vector3.up * (top - 1.6f), e1 + Vector3.up * (top - 1.6f), e1 + Vector3.up * top, e0 + Vector3.up * top, 0f);
                { int n = b.uv.Count; b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(D / 4f, 0); b.uv[n - 2] = new Vector2(D / 4f, 1); b.uv[n - 1] = new Vector2(0, 1); }
                b.Quad(SGrimeBot, e0, e1, e1 + Vector3.up * 1.6f, e0 + Vector3.up * 1.6f, 0f);
                { int n = b.uv.Count; b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(D / 4f, 0); b.uv[n - 2] = new Vector2(D / 4f, 1); b.uv[n - 1] = new Vector2(0, 1); }
            }
            // --- roof: slab, parapet cap, a few vent stacks and antennas ---
            b.Box(SRoof, new Vector3(0.0f, top, 0.0f), new Vector3(L, top + 0.15f, D));
            b.Box(SSlab, new Vector3(-0.06f, top, -0.06f), new Vector3(L + 0.06f, top + 0.55f, 0.18f));
            b.Box(SSlab, new Vector3(-0.06f, top, D - 0.18f), new Vector3(L + 0.06f, top + 0.55f, D + 0.06f));
            b.Box(SSlab, new Vector3(-0.06f, top, 0), new Vector3(0.18f, top + 0.55f, D));
            b.Box(SSlab, new Vector3(L - 0.18f, top, 0), new Vector3(L + 0.06f, top + 0.55f, D));
            for (int s = 0; s < sections; s++)
            {
                float x = (s + 0.5f) * L / sections;
                b.Box(SPlinth, new Vector3(x - 1.2f, top, D * 0.45f), new Vector3(x + 1.2f, top + 1.9f, D * 0.45f + 2.4f));   // stair head-house
                for (int a = 0; a < 2; a++)
                {
                    float ax = x + (a == 0 ? -3.5f : 4.2f) + (float)r.NextDouble();
                    b.Tube(SBalc, new Vector3(ax, top + 0.1f, D * 0.3f), new Vector3(ax, top + 3.2f + (float)r.NextDouble(), D * 0.3f), 0.025f, 0.02f, 5);
                    float ay = top + 2.6f + (float)r.NextDouble() * 0.6f;
                    b.Tube(SBalc, new Vector3(ax - 0.7f, ay, D * 0.3f), new Vector3(ax + 0.7f, ay, D * 0.3f), 0.012f, 0.012f, 4);
                    b.Tube(SBalc, new Vector3(ax - 0.5f, ay + 0.35f, D * 0.3f), new Vector3(ax + 0.5f, ay + 0.35f, D * 0.3f), 0.012f, 0.012f, 4);
                }
            }

            var mats = new Material[33];
            mats[SLitD] = mLitD; mats[SLitE] = mLitE; mats[SBalcLit] = mBalcLit; mats[SBoard] = mBoarded; mats[SVoid] = mVoid; mats[SLaundry] = mLaundry;
            mats[SDrip] = mDrip; mats[SGrimeTop] = mGrimeTop; mats[SGrimeBot] = mGrimeBottom; mats[SDamp] = mDamp; mats[STulle] = mTulle; mats[SDrape] = mDrape;
            mats[SPaperW] = mPaperWin; mats[SRustS] = mRustStreak; mats[SPipe] = mSill;
            mats[SWall] = wall; mats[SSeam] = mSeam; mats[SFrame] = mFrame; mats[SGlass] = mGlass; mats[SSill] = mSill; mats[SSlab] = mSlab;
            mats[SBalc] = mBalcMetal; mats[SBalcGlass] = mBalcGlass; mats[SDoor] = mDoor; mats[SPlinth] = mPlinth; mats[SRoof] = mRoof; mats[SStair] = mGlassStair;
            mats[SLit0] = mLit[0]; mats[SLit0 + 1] = mLit[1]; mats[SLit0 + 2] = mLit[2]; mats[SCurtain] = mCurtainDim; mats[SBulb] = mBulb; mats[STv] = mTvGlass;
            info.length = L; info.top = top;
            var go = NBStreetKit.Obj(name, parent, b.Build(name), mats, false);
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(L * 0.5f, top * 0.5f, D * 0.5f); col.size = new Vector3(L, top + 0.6f, D);
            // porches are walkable: thin box colliders
            foreach (var e in info.entranceLights)
            {
                var pc = go.AddComponent<BoxCollider>();
                pc.center = new Vector3(e.x, 0.0f, -0.8f); pc.size = new Vector3(2.5f, 0.6f, 1.6f);
            }
            return go;
        }

        /// Wall at z = zf (normal -Z) from x0..x1, y0..y1 with rectangular holes. Grid split so every hole is clean.
        static void WallWithHoles(NBMeshB b, int sub, float x0, float x1, float y0, float y1, List<Rect> holes, float zf, float nz)
        {
            var xs = new SortedSet<float> { x0, x1 }; var ys = new SortedSet<float> { y0, y1 };
            foreach (var h in holes) { xs.Add(Mathf.Clamp(h.xMin, x0, x1)); xs.Add(Mathf.Clamp(h.xMax, x0, x1)); ys.Add(Mathf.Clamp(h.yMin, y0, y1)); ys.Add(Mathf.Clamp(h.yMax, y0, y1)); }
            var xa = new List<float>(xs); var ya = new List<float>(ys);
            for (int i = 0; i < xa.Count - 1; i++)
                for (int j = 0; j < ya.Count - 1; j++)
                {
                    float cx = (xa[i] + xa[i + 1]) * 0.5f, cy = (ya[j] + ya[j + 1]) * 0.5f;
                    bool inHole = false;
                    foreach (var h in holes) if (h.Contains(new Vector2(cx, cy))) { inHole = true; break; }
                    if (inHole) continue;
                    b.QuadW(sub, new Vector3(xa[i + 1], ya[j], zf), new Vector3(xa[i], ya[j], zf), new Vector3(xa[i], ya[j + 1], zf), new Vector3(xa[i + 1], ya[j + 1], zf));
                }
        }

        static void PlinthPiece(NBMeshB b, float x0, float x1, float y0, float y1, float zf)
        {
            if (x1 - x0 < 0.001f) return;
            b.QuadW(SPlinth, new Vector3(x1, y0, zf - 0.04f), new Vector3(x0, y0, zf - 0.04f), new Vector3(x0, y1, zf - 0.04f), new Vector3(x1, y1, zf - 0.04f));
            b.QuadW(SPlinth, new Vector3(x0, y1, zf - 0.04f), new Vector3(x0, y1, zf), new Vector3(x1, y1, zf), new Vector3(x1, y1, zf - 0.04f)); // tiny ledge
        }

        /// The four inner faces of an opening, from the facade (z0) back to depth z1.
        static void Reveal(NBMeshB b, Rect h, float z0, float z1, int sub)
        {
            Vector3 A(float x, float y, float z) => new Vector3(x, y, z);
            b.QuadW(sub, A(h.xMin, h.yMin, z0), A(h.xMin, h.yMin, z1), A(h.xMin, h.yMax, z1), A(h.xMin, h.yMax, z0)); // left side, faces +x
            b.QuadW(sub, A(h.xMax, h.yMin, z1), A(h.xMax, h.yMin, z0), A(h.xMax, h.yMax, z0), A(h.xMax, h.yMax, z1)); // right, faces -x
            b.QuadW(sub, A(h.xMax, h.yMin, z1), A(h.xMin, h.yMin, z1), A(h.xMin, h.yMin, z0), A(h.xMax, h.yMin, z0)); // bottom, faces +y
            b.QuadW(sub, A(h.xMin, h.yMax, z1), A(h.xMax, h.yMax, z1), A(h.xMax, h.yMax, z0), A(h.xMin, h.yMax, z0)); // top, faces -y
        }

        /// Soviet double window: outer frame, a middle mullion, a transom with the small "fortochka", glass behind.
        static void WindowFill(NBMeshB b, Rect h, float z, int glassSub, System.Random r)
        {
            float gz = z + 0.03f;
            b.Quad(glassSub, new Vector3(h.xMax, h.yMin, gz), new Vector3(h.xMin, h.yMin, gz), new Vector3(h.xMin, h.yMax, gz), new Vector3(h.xMax, h.yMax, gz), 0f);
            // fix UVs for emissive windows: 0..1 across the glass
            int n = b.uv.Count;
            b.uv[n - 4] = new Vector2(1, 0); b.uv[n - 3] = new Vector2(0, 0); b.uv[n - 2] = new Vector2(0, 1); b.uv[n - 1] = new Vector2(1, 1);
            float f = 0.06f, d0 = z - 0.02f, d1 = z + 0.03f;
            b.Box(SFrame, new Vector3(h.xMin, h.yMin, d0), new Vector3(h.xMax, h.yMin + f, d1));
            b.Box(SFrame, new Vector3(h.xMin, h.yMax - f, d0), new Vector3(h.xMax, h.yMax, d1));
            b.Box(SFrame, new Vector3(h.xMin, h.yMin, d0), new Vector3(h.xMin + f, h.yMax, d1));
            b.Box(SFrame, new Vector3(h.xMax - f, h.yMin, d0), new Vector3(h.xMax, h.yMax, d1));
            float mx = h.xMin + h.width * (r.NextDouble() < 0.5 ? 0.5f : 0.36f);
            b.Box(SFrame, new Vector3(mx - 0.035f, h.yMin, d0), new Vector3(mx + 0.035f, h.yMax, d1));
            float ty = h.yMax - h.height * 0.3f;
            b.Box(SFrame, new Vector3(h.xMin, ty - 0.03f, d0), new Vector3(mx, ty + 0.03f, d1));
            // sometimes an open fortochka or a sash a little ajar: just a frame offset
            if (r.NextDouble() < 0.12) b.Box(SFrame, new Vector3(h.xMin + 0.05f, ty, d0 - 0.08f), new Vector3(mx - 0.05f, ty + 0.04f, d0 - 0.02f));
        }

        static void Balcony(NBMeshB b, Rect h, float cx, float floorY, System.Random r, bool litRoom = false)
        {
            float w = 2.7f, dep = 1.05f, y = floorY - 0.05f;
            float x0 = cx - w * 0.5f, x1 = cx + w * 0.5f;
            b.Box(SSlab, new Vector3(x0, y - 0.16f, -dep), new Vector3(x1, y, 0f), 1f, true);
            float py = y + 1.0f;
            bool glazed = r.NextDouble() < 0.45;
            bool brick = !glazed && r.NextDouble() < 0.3;
            // front + sides parapet (corrugated sheet on a steel frame)
            int ps = brick ? SPlinth : SBalc;
            b.Box(ps, new Vector3(x0, y, -dep), new Vector3(x1, py, -dep + 0.04f), 1f, true);
            b.Box(ps, new Vector3(x0, y, -dep), new Vector3(x0 + 0.04f, py, -0.02f), 1f, true);
            b.Box(ps, new Vector3(x1 - 0.04f, y, -dep), new Vector3(x1, py, -0.02f), 1f, true);
            b.Box(SBalc, new Vector3(x0 - 0.02f, py, -dep - 0.03f), new Vector3(x1 + 0.02f, py + 0.05f, -dep + 0.06f), 1f, true); // rail
            if (glazed)
            {
                float gTop = floorY + FloorH - 0.2f;
                b.Quad(litRoom || r.NextDouble() < 0.12 ? SBalcLit : SBalcGlass, new Vector3(x1, py, -dep + 0.02f), new Vector3(x0, py, -dep + 0.02f), new Vector3(x0, gTop, -dep + 0.02f), new Vector3(x1, gTop, -dep + 0.02f));
                b.Quad(SBalcGlass, new Vector3(x0 + 0.02f, py, -dep), new Vector3(x0 + 0.02f, py, 0f), new Vector3(x0 + 0.02f, gTop, 0f), new Vector3(x0 + 0.02f, gTop, -dep));
                b.Quad(SBalcGlass, new Vector3(x1 - 0.02f, py, 0f), new Vector3(x1 - 0.02f, py, -dep), new Vector3(x1 - 0.02f, gTop, -dep), new Vector3(x1 - 0.02f, gTop, 0f));
                int panes = 4 + r.Next(2);
                for (int i = 0; i <= panes; i++)
                {
                    float x = Mathf.Lerp(x0, x1, i / (float)panes);
                    b.Box(SFrame, new Vector3(x - 0.03f, py, -dep - 0.01f), new Vector3(x + 0.03f, gTop, -dep + 0.05f));
                }
                b.Box(SFrame, new Vector3(x0, gTop - 0.05f, -dep - 0.01f), new Vector3(x1, gTop, 0f));
                b.Box(SSlab, new Vector3(x0, gTop, -dep - 0.05f), new Vector3(x1, gTop + 0.06f, 0f), 1f, true);   // the little roof
                // clutter inside: boxes, jars, skis leaning
                int items = 2 + r.Next(4);
                for (int i = 0; i < items; i++)
                {
                    float ix = Mathf.Lerp(x0 + 0.3f, x1 - 0.5f, (float)r.NextDouble());
                    float iw = 0.25f + (float)r.NextDouble() * 0.4f, ih = 0.3f + (float)r.NextDouble() * 0.9f;
                    b.Box(r.NextDouble() < 0.5 ? SPlinth : SDoor, new Vector3(ix, y, -0.55f), new Vector3(ix + iw, y + ih, -0.15f), 1f, false);
                }
                if (r.NextDouble() < 0.5) b.BoxR(SDoor, new Vector3(x1 - 0.3f, y + 0.9f, -0.2f), new Vector3(0.08f, 1.8f, 0.03f), new Vector3(0, 0, 8f));
            }
            else
            {
                // open balcony: a clothes line, a stored tyre or box
                b.Tube(SBalc, new Vector3(x0 + 0.1f, py + 0.75f, -dep + 0.3f), new Vector3(x1 - 0.1f, py + 0.75f, -dep + 0.3f), 0.006f, 0.006f, 3);
                if (r.NextDouble() < 0.6)
                {
                    // laundry hanging from the line (double-sided cut-out strip)
                    float lx0 = x0 + 0.15f, lx1 = x1 - 0.15f, ly = py + 0.75f, lz = -dep + 0.3f, lh = 0.55f + (float)r.NextDouble() * 0.2f;
                    float u0 = (float)r.NextDouble();
                    b.Quad(SLaundry, new Vector3(lx1, ly - lh, lz), new Vector3(lx0, ly - lh, lz), new Vector3(lx0, ly, lz), new Vector3(lx1, ly, lz), 0f);
                    int n2 = b.uv.Count; float uw = (lx1 - lx0) / 2.4f;
                    b.uv[n2 - 4] = new Vector2(u0 + uw, 0); b.uv[n2 - 3] = new Vector2(u0, 0); b.uv[n2 - 2] = new Vector2(u0, 1); b.uv[n2 - 1] = new Vector2(u0 + uw, 1);
                }
                if (r.NextDouble() < 0.6) b.Box(SDoor, new Vector3(x0 + 0.3f, y, -0.5f), new Vector3(x0 + 0.85f, y + 0.5f, -0.1f), 1f, false);
            }
        }

        // ======================= trees =======================
        /// Bare (late autumn) deciduous tree. birch = white trunk, drooping twigs; else poplar = columnar, grey.
        /// A Tashkent chinar (plane tree): a thick trunk, a wide, low, spreading crown of long heavy limbs.
        public static Mesh Chinar(int seed, float height, float leafAmount)
        {
            Wide = true;
            try { var m = Tree(seed, false, height, leafAmount); m.name = "Chinar_" + seed; return m; }
            finally { Wide = false; }
        }
        static bool Wide;

        public static Mesh Tree(int seed, bool birch, float height, float leafAmount)
        {
            var r = new System.Random(seed);
            float Rf() => (float)r.NextDouble();
            var b = new NBMeshB();
            const int SBark = 0, STwig = 1, SLeaf = 2, SWash = 3;
            float trunkR = birch ? 0.11f + Rf() * 0.07f : (Wide ? 0.27f + Rf() * 0.08f : 0.17f + Rf() * 0.08f);
            Vector3 lean = new Vector3(Rf() - 0.5f, 0, Rf() - 0.5f) * (birch ? 0.25f : 0.08f);
            // trunk as a bent polyline
            var pts = new List<Vector3>(); int segs = 9;
            Vector3 p = Vector3.down * 0.3f;
            pts.Add(p);
            for (int i = 1; i <= segs; i++)
            {
                float t = i / (float)segs;
                p = new Vector3(0, -0.3f + t * (height + 0.3f), 0) + lean * t * t * height * 0.3f + new Vector3(Mathf.Sin(seed + t * 5f), 0, Mathf.Cos(seed * 1.3f + t * 4f)) * 0.15f * t;
                pts.Add(p);
            }
            float vacc = 0f;
            for (int i = 0; i < segs; i++)
            {
                float t0 = i / (float)segs, t1 = (i + 1) / (float)segs;
                float r0 = trunkR * Mathf.Lerp(1.15f, 0.12f, t0), r1 = trunkR * Mathf.Lerp(1.15f, 0.12f, t1);
                // whitewashed bottom metre on street trees
                int sub = SBark;
                b.Tube(sub, pts[i], pts[i + 1], r0, r1, 8, 1f, 1f / 4f, false, vacc);
                vacc += (pts[i + 1] - pts[i]).magnitude / 4f;
            }
            // whitewash sleeve
            b.Tube(SWash, new Vector3(0, -0.3f, 0), new Vector3(0, 1.0f, 0) + lean * 0.01f, trunkR * 1.2f + 0.008f, trunkR * 1.12f + 0.008f, 8, 1f, 1f);

            // branches
            int prim = birch ? 22 + r.Next(10) : (Wide ? 18 + r.Next(6) : 30 + r.Next(10));
            float start = birch ? 0.3f : (Wide ? 0.34f : 0.18f);
            var tips = new List<(Vector3 pos, Vector3 dir)>();
            for (int i = 0; i < prim; i++)
            {
                float t = Mathf.Lerp(start, 0.96f, Mathf.Pow(i / (float)prim, 0.85f));
                int si = Mathf.Clamp((int)(t * segs), 0, segs - 1);
                Vector3 basePt = Vector3.Lerp(pts[si], pts[si + 1], t * segs - si);
                float az = i * 2.39996f + Rf() * 0.6f;
                float up = birch ? Mathf.Lerp(35f, 70f, t) : (Wide ? Mathf.Lerp(24f, 52f, t) : Mathf.Lerp(65f, 82f, t));
                Vector3 dir = Quaternion.Euler(-up, az * Mathf.Rad2Deg, 0) * Vector3.forward;
                float len = (birch ? Mathf.Lerp(3.2f, 1.2f, t) : (Wide ? Mathf.Lerp(5.6f, 2.2f, t) : Mathf.Lerp(3.5f, 1.4f, t))) * (0.7f + Rf() * 0.6f) * height / 12f;
                float br = trunkR * Mathf.Lerp(0.45f, 0.2f, t);
                Branch(b, r, basePt, dir, len, br, 0, birch, tips);
            }
            // drooping twig curtains (birch) / short upright twigs (poplar)
            foreach (var tip in tips)
            {
                int n = birch ? 3 : 2;
                for (int k = 0; k < n; k++)
                {
                    Vector3 a = tip.pos;
                    if (birch)
                    {
                        Vector3 m = a + tip.dir * 0.35f + new Vector3(Rf() - 0.5f, 0.05f, Rf() - 0.5f) * 0.5f;
                        Vector3 e = m + Vector3.down * (0.8f + Rf() * 1.4f) + new Vector3(Rf() - 0.5f, 0, Rf() - 0.5f) * 0.4f;
                        b.Tube(STwig, a, m, 0.008f, 0.006f, 3);
                        b.Tube(STwig, m, e, 0.006f, 0.003f, 3);
                    }
                    else
                    {
                        Vector3 e = a + (tip.dir + Vector3.up * 1.2f + new Vector3(Rf() - 0.5f, 0, Rf() - 0.5f) * 0.6f).normalized * (0.6f + Rf() * 0.6f);
                        b.Tube(STwig, a, e, 0.01f, 0.004f, 3);
                    }
                }
            }
            // the last leaves, as crossed cutout cards near the tips
            int cards = Mathf.RoundToInt(tips.Count * leafAmount);
            for (int i = 0; i < cards; i++)
            {
                var tip = tips[r.Next(tips.Count)];
                Vector3 c = tip.pos + new Vector3(Rf() - 0.5f, -Rf() * (birch ? 0.8f : 0.2f), Rf() - 0.5f) * 0.6f;
                float s = 0.35f + Rf() * 0.35f;
                float ang = Rf() * 180f;
                for (int k = 0; k < 2; k++)
                {
                    Vector3 rt = Quaternion.Euler(0, ang + k * 90f, 0) * Vector3.right * s, upv = Vector3.up * s;
                    b.Quad(SLeaf, c - rt - upv, c + rt - upv, c + rt + upv, c - rt + upv, 0f);
                    int n = b.uv.Count;
                    b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(1, 0); b.uv[n - 2] = new Vector2(1, 1); b.uv[n - 1] = new Vector2(0, 1);
                }
            }
            return b.Build((birch ? "Birch_" : "Poplar_") + seed);
        }

        static void Branch(NBMeshB b, System.Random r, Vector3 p, Vector3 dir, float len, float rad, int depth, bool birch, List<(Vector3, Vector3)> tips)
        {
            int segs = depth == 0 ? 4 : 3;
            Vector3 cur = p; Vector3 d = dir;
            float segLen = len / segs;
            for (int i = 0; i < segs; i++)
            {
                // birch branches arch out and their ends droop; poplar branches keep climbing
                d = (d + new Vector3((float)r.NextDouble() - 0.5f, 0, (float)r.NextDouble() - 0.5f) * 0.35f + (birch ? Vector3.down * 0.12f * (i + depth) : Vector3.up * (Wide ? 0.04f : 0.15f))).normalized;
                Vector3 nxt = cur + d * segLen;
                float r0 = rad * (1f - i / (float)segs * 0.7f), r1 = rad * (1f - (i + 1) / (float)segs * 0.7f);
                b.Tube(depth == 0 ? 0 : 1, cur, nxt, Mathf.Max(r0, 0.006f), Mathf.Max(r1, 0.005f), depth == 0 ? 5 : 4);
                if (depth < 2 && i >= 1)
                {
                    int kids = depth == 0 ? 2 : 1;
                    for (int k = 0; k < kids; k++)
                    {
                        Vector3 side = Vector3.Cross(d, Vector3.up).normalized * ((k + i) % 2 == 0 ? 1 : -1);
                        Vector3 kd = (d + side * 0.9f + Vector3.up * (birch ? 0.1f : 0.5f)).normalized;
                        Branch(b, r, nxt, kd, len * 0.45f, r1 * 0.7f, depth + 1, birch, tips);
                    }
                }
                cur = nxt;
            }
            tips.Add((cur, d));
        }

        public static Material[] TreeMats(bool birch) => new[] { birch ? mBark : mBarkPoplar, mTwig, mLeaf, mWhitewash };

        // ======================= street lamp =======================
        /// Concrete pole with a steel bracket and a cobra-head luminaire. Returns the root; lensPos = world point of the lens.
        public static GameObject Lamp(string name, Transform parent, Vector3 pos, float yaw, float height, float arm, out Vector3 lensLocal, out GameObject lensGo, bool mercury = false)
        {
            var b = new NBMeshB();
            const int SPole = 0, SArm = 1, SBody = 2;
            // octagonal tapered concrete pole, buried 0.5 m
            b.Tube(SPole, new Vector3(0, -0.5f, 0), new Vector3(0, height, 0), 0.15f, 0.085f, 8, 1f, 0.5f, true);
            // foot collar and a little access hatch
            b.Box(SBody, new Vector3(-0.09f, 0.9f, -0.16f), new Vector3(0.09f, 1.25f, -0.12f));
            // bracket: up and out over the road (+Z in local space), with a brace
            Vector3 a0 = new Vector3(0, height - 0.4f, 0);
            Vector3 a1 = new Vector3(0, height + 0.35f, arm * 0.3f);
            Vector3 a2 = new Vector3(0, height + 0.45f, arm);
            b.Tube(SArm, a0, a1, 0.04f, 0.038f, 6);
            b.Tube(SArm, a1, a2, 0.038f, 0.035f, 6);
            b.Tube(SArm, new Vector3(0, height - 1.0f, 0), new Vector3(0, height + 0.38f, arm * 0.55f), 0.025f, 0.025f, 5);
            b.Box(SArm, new Vector3(-0.07f, height - 1.1f, -0.1f), new Vector3(0.07f, height - 0.3f, 0.12f)); // clamp band
            // luminaire: a long tilted shell (cobra head)
            var save = b.M;
            b.M = save * Matrix4x4.TRS(a2 + new Vector3(0, -0.02f, 0.32f), Quaternion.Euler(-8f, 0, 0), Vector3.one);
            b.Box(SBody, new Vector3(-0.17f, -0.05f, -0.35f), new Vector3(0.17f, 0.11f, 0.38f), 1f, true);
            b.BoxR(SBody, new Vector3(0, 0.12f, 0.0f), new Vector3(0.26f, 0.05f, 0.62f), Vector3.zero);
            b.M = save;
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mConcrete, mSteelDark, mSteelDark }, false);
            go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.16f; col.height = height; col.center = new Vector3(0, height * 0.5f, 0);
            // lens: separate small object so it can glow on its own
            var lb = new NBMeshB();
            lb.M = Matrix4x4.TRS(a2 + new Vector3(0, -0.02f, 0.32f), Quaternion.Euler(-8f, 0, 0), Vector3.one);
            lb.Quad(0, new Vector3(-0.14f, -0.055f, -0.3f), new Vector3(0.14f, -0.055f, -0.3f), new Vector3(0.14f, -0.055f, 0.34f), new Vector3(-0.14f, -0.055f, 0.34f), 1f);
            lb.Box(0, new Vector3(-0.12f, -0.09f, -0.25f), new Vector3(0.12f, -0.05f, 0.3f), 1f, true);  // the bowl
            lensGo = NBStreetKit.Obj(name + "_Lens", go.transform, lb.Build(name + "_Lens"), new[] { mLens }, false, true, false);
            lensLocal = a2 + new Vector3(0, -0.12f, 0.32f);
            return go;
        }

        /// A cone of light under a lamp (additive, faded with vertex alpha toward the ground).
        public static Mesh LightCone(float top, float bottom, float h, int sides = 20)
        {
            var b = new NBMeshB();
            for (int i = 0; i < sides; i++)
            {
                float a0 = i / (float)sides * Mathf.PI * 2f, a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                int bi = b.v.Count;
                b.vcol = new Color(1, 1, 1, 1); b.v.Add(d0 * top); b.n.Add(d0); b.uv.Add(Vector2.zero); b.col.Add(b.vcol);
                b.v.Add(d1 * top); b.n.Add(d1); b.uv.Add(Vector2.zero); b.col.Add(b.vcol);
                b.vcol = new Color(1, 1, 1, 0); b.v.Add(d1 * bottom + Vector3.down * h); b.n.Add(d1); b.uv.Add(Vector2.zero); b.col.Add(b.vcol);
                b.v.Add(d0 * bottom + Vector3.down * h); b.n.Add(d0); b.uv.Add(Vector2.zero); b.col.Add(b.vcol);
                if (!b.tris.ContainsKey(0)) b.tris[0] = new List<int>();
                var t = b.tris[0]; t.Add(bi); t.Add(bi + 1); t.Add(bi + 2); t.Add(bi); t.Add(bi + 2); t.Add(bi + 3);
            }
            return b.Build("LightCone");
        }

        /// A sagging wire between two points (catenary-ish parabola).
        public static void Wire(NBMeshB b, int sub, Vector3 a, Vector3 c, float sag, float radius = 0.008f, int segs = 12)
        {
            Vector3 prev = a;
            for (int i = 1; i <= segs; i++)
            {
                float t = i / (float)segs;
                Vector3 p = Vector3.Lerp(a, c, t) + Vector3.down * sag * 4f * t * (1 - t);
                b.Tube(sub, prev, p, radius, radius, 3);
                prev = p;
            }
        }

        // ======================= factory fence =======================
        /// Run of diamond-relief panels (4 m) on posts from a to b with barbed wire on top. Built in world/parent space.
        public static GameObject Fence(string name, Transform parent, Vector3 a, Vector3 c, float h = 2.5f, bool wire = true)
        {
            var b = new NBMeshB();
            Vector3 dir = (c - a); float len = dir.magnitude; dir /= len;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 4f));
            float pw = len / n;
            for (int i = 0; i < n; i++)
            {
                Vector3 p0 = a + dir * (i * pw), p1 = p0 + dir * pw;
                float t = 0.08f;
                Vector3 o = side * t;
                // two faces of the panel (UV 0..1 so the relief texture maps once per panel)
                Vector3 y0 = Vector3.up * 0.15f, y1 = Vector3.up * (h);
                b.Quad(0, p1 + o + y0, p0 + o + y0, p0 + o + y1, p1 + o + y1, 0f);   // faces +side (out); both faces used to point in
                SetUV01(b);
                b.Quad(0, p0 - o + y0, p1 - o + y0, p1 - o + y1, p0 - o + y1, 0f);   // faces -side
                SetUV01(b);
                b.Quad(1, p0 + o + y1, p0 - o + y1, p1 - o + y1, p1 + o + y1, 1f); // top edge, faces up
                // concrete footing (buried) and post
                b.Box(1, new Vector3(Mathf.Min(p0.x, p1.x), -0.3f, Mathf.Min(p0.z, p1.z)) - side * 0.1f * 0f + new Vector3(0, 0, 0), new Vector3(Mathf.Max(p0.x, p1.x), 0.15f, Mathf.Max(p0.z, p1.z)), 1f);
                Vector3 postC = p0;
                b.BoxR(1, postC + Vector3.up * (h * 0.5f + 0.05f), new Vector3(0.24f, h + 0.7f, 0.24f), new Vector3(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0), 1f, true);
                if (wire)
                {
                    // angled bracket outward/up and 4 strands
                    Vector3 top = postC + Vector3.up * (h + 0.35f);
                    Vector3 tip = top + Vector3.up * 0.45f + side * 0.35f;
                    b.Tube(2, top, tip, 0.015f, 0.015f, 4);
                    Vector3 top2 = p1 + Vector3.up * (h + 0.35f);
                    Vector3 tip2 = top2 + Vector3.up * 0.45f + side * 0.35f;
                    for (int k = 0; k < 4; k++)
                    {
                        float tt = k / 3f;
                        Wire(b, 3, Vector3.Lerp(top, tip, tt), Vector3.Lerp(top2, tip2, tt), 0.05f + k * 0.01f, 0.006f, 6);
                    }
                    // a coil of razor wire, slack
                    int turns = 14, per = 8;
                    Vector3 coilA = top + side * 0.05f + Vector3.up * 0.3f, coilB = top2 + side * 0.05f + Vector3.up * 0.3f;
                    Vector3 prev = coilA;
                    for (int s = 1; s <= turns * per; s++)
                    {
                        float tt = s / (float)(turns * per);
                        float ang = tt * turns * Mathf.PI * 2f;
                        Vector3 axisP = Vector3.Lerp(coilA, coilB, tt) + Vector3.down * 0.12f * 4f * tt * (1 - tt);
                        Vector3 pp = axisP + (Vector3.up * Mathf.Cos(ang) + side * Mathf.Sin(ang)) * 0.25f;
                        b.Tube(3, prev, pp, 0.005f, 0.005f, 3);
                        prev = pp;
                    }
                }
            }
            // last post
            b.BoxR(1, c + Vector3.up * (h * 0.5f + 0.05f), new Vector3(0.24f, h + 0.7f, 0.24f), new Vector3(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0), 1f, true);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mFence, mConcrete, mSteelDark, mWire }, false);
            var col = go.AddComponent<BoxCollider>();
            Vector3 mid = (a + c) * 0.5f;
            col.center = mid + Vector3.up * (h * 0.5f);
            col.size = new Vector3(Mathf.Abs(c.x - a.x) + 0.3f, h + 1f, Mathf.Abs(c.z - a.z) + 0.3f);
            return go;
        }

        static void SetUV01(NBMeshB b)
        {
            int n = b.uv.Count;
            b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(1, 0); b.uv[n - 2] = new Vector2(1, 1); b.uv[n - 1] = new Vector2(0, 1);
        }

        // ======================= simple buildings / props =======================

        /// Sliding gate leaf: rusty frame with vertical bars. Local: from x=0..w along +X, standing on y = 0.
        public static Mesh SlidingGate(float w, float h)
        {
            var b = new NBMeshB();
            float t = 0.08f;
            b.Box(0, new Vector3(0, 0.12f, -t / 2), new Vector3(w, 0.12f + t, t / 2));
            b.Box(0, new Vector3(0, h - t, -t / 2), new Vector3(w, h, t / 2));
            b.Box(0, new Vector3(0, h * 0.5f - t / 2, -t / 2), new Vector3(w, h * 0.5f + t / 2, t / 2));
            b.Box(0, new Vector3(0, 0.12f, -t / 2), new Vector3(t, h, t / 2));
            b.Box(0, new Vector3(w - t, 0.12f, -t / 2), new Vector3(w, h, t / 2));
            for (float x = 0.15f; x < w - 0.1f; x += 0.14f) b.Box(0, new Vector3(x - 0.012f, 0.12f, -0.012f), new Vector3(x + 0.012f, h, 0.012f));
            // diagonal braces
            b.BoxR(0, new Vector3(w * 0.25f, h * 0.27f, 0), new Vector3(0.05f, Mathf.Sqrt(w * w * 0.25f + h * h * 0.25f) * 0.95f, 0.05f), new Vector3(0, 0, -Mathf.Atan2(w * 0.5f, h * 0.5f) * Mathf.Rad2Deg));
            b.BoxR(0, new Vector3(w * 0.75f, h * 0.27f, 0), new Vector3(0.05f, Mathf.Sqrt(w * w * 0.25f + h * h * 0.25f) * 0.95f, 0.05f), new Vector3(0, 0, Mathf.Atan2(w * 0.5f, h * 0.5f) * Mathf.Rad2Deg));
            // rollers on the ground rail
            b.Tube(0, new Vector3(0.4f, 0.06f, -0.06f), new Vector3(0.4f, 0.06f, 0.06f), 0.07f, 0.07f, 8, 1, 1, true);
            b.Tube(0, new Vector3(w - 0.4f, 0.06f, -0.06f), new Vector3(w - 0.4f, 0.06f, 0.06f), 0.07f, 0.07f, 8, 1, 1, true);
            return b.Build("SlidingGate");
        }

        /// Box building with walls, a flat roof with overhang, window holes on its front (local -Z) and a door.
        public static GameObject Booth(string name, Transform parent, Vector3 size, Material wall, Material glass, int frontWindows, bool door)
        {
            var b = new NBMeshB();
            float W = size.x, H = size.y, D = size.z;
            var holes = new List<Rect>();
            float slot = W / (frontWindows + (door ? 1 : 0));
            for (int i = 0; i < frontWindows; i++) holes.Add(new Rect(slot * i + slot * 0.15f, 1.0f, slot * 0.7f, 1.1f));
            if (door) holes.Add(new Rect(slot * frontWindows + slot * 0.2f, 0.0f, Mathf.Min(0.95f, slot * 0.6f), 2.1f));
            WallWithHoles(b, 0, 0, W, -0.3f, H, holes, 0f, -1f);
            foreach (var h in holes)
            {
                bool isDoor = h.yMin <= 0.01f;
                Reveal(b, h, 0, 0.18f, 0);
                if (isDoor) { b.QuadW(3, new Vector3(h.xMax, h.yMin, 0.18f), new Vector3(h.xMin, h.yMin, 0.18f), new Vector3(h.xMin, h.yMax, 0.18f), new Vector3(h.xMax, h.yMax, 0.18f)); }
                else
                {
                    b.Quad(1, new Vector3(h.xMax, h.yMin, 0.12f), new Vector3(h.xMin, h.yMin, 0.12f), new Vector3(h.xMin, h.yMax, 0.12f), new Vector3(h.xMax, h.yMax, 0.12f), 0f);
                    SetUV01(b);
                    b.Box(2, new Vector3(h.xMin, h.yMin, 0.06f), new Vector3(h.xMax, h.yMin + 0.05f, 0.14f));
                    b.Box(2, new Vector3(h.xMin, h.yMax - 0.05f, 0.06f), new Vector3(h.xMax, h.yMax, 0.14f));
                    b.Box(2, new Vector3(h.center.x - 0.03f, h.yMin, 0.06f), new Vector3(h.center.x + 0.03f, h.yMax, 0.14f));
                }
            }
            // other three walls
            b.QuadW(0, new Vector3(0, -0.3f, D), new Vector3(0, -0.3f, 0), new Vector3(0, H, 0), new Vector3(0, H, D));
            b.QuadW(0, new Vector3(W, -0.3f, 0), new Vector3(W, -0.3f, D), new Vector3(W, H, D), new Vector3(W, H, 0));
            b.QuadW(0, new Vector3(W, -0.3f, D), new Vector3(0, -0.3f, D), new Vector3(0, H, D), new Vector3(W, H, D));
            // inner back face behind windows (so you don't see through): a dark box inside
            b.Box(4, new Vector3(0.2f, 0f, 0.2f), new Vector3(W - 0.2f, H - 0.1f, D - 0.2f));
            b.Box(5, new Vector3(-0.25f, H, -0.35f), new Vector3(W + 0.25f, H + 0.2f, D + 0.25f), 1f, true);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { wall, glass, mFrame, mDoor, mConcreteDark, mSlab }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(W / 2, H / 2, D / 2); col.size = new Vector3(W, H, D);
            return go;
        }

        /// Soviet concrete bus pavilion: thick slab walls on a plinth, tiled mosaic inside the back wall, a cantilevered roof slab
        /// with a fascia, a bench with a missing slat, torn notices, rust and soot streaks. Local: opening faces -Z, centred on x = 0.
        public static GameObject BusPavilion(string name, Transform parent)
        {
            var b = new NBMeshB();
            float W = 4.6f, D = 2.0f, H = 2.6f, t = 0.3f;
            const int SC = 0, SSlab2 = 1, SSteel = 2, SWood = 3, SPaper = 4, SMos = 5, SRst = 6, SGt = 7, SGb = 8, SFrm = 9;
            // back wall with a 6 cm mosaic bed proud of the inner face, framed by a concrete border
            b.Box(SC, new Vector3(-W / 2, -0.3f, D - t), new Vector3(W / 2, H, D));
            b.Quad(SMos, new Vector3(W / 2 - t - 0.1f, 0.35f, D - t - 0.012f), new Vector3(-W / 2 + t + 0.1f, 0.35f, D - t - 0.012f), new Vector3(-W / 2 + t + 0.1f, H - 0.12f, D - t - 0.012f), new Vector3(W / 2 - t - 0.1f, H - 0.12f, D - t - 0.012f), 0f);
            SetUV01(b);
            b.Box(SFrm, new Vector3(-W / 2 + t, 0.28f, D - t - 0.04f), new Vector3(W / 2 - t, 0.36f, D - t));
            b.Box(SFrm, new Vector3(-W / 2 + t, H - 0.12f, D - t - 0.04f), new Vector3(W / 2 - t, H - 0.04f, D - t));
            // side walls: trapezoid slabs (wider at the top) with a round "window" hole cut as a frame of boxes
            foreach (int sd in new[] { -1, 1 })
            {
                float x0 = sd < 0 ? -W / 2 : W / 2 - t, x1 = x0 + t;
                b.Box(SC, new Vector3(x0, -0.3f, 0.55f), new Vector3(x1, 0.9f, D));            // lower
                b.Box(SC, new Vector3(x0, 1.75f, 0.1f), new Vector3(x1, H, D));               // upper, sticks out further
                b.Box(SC, new Vector3(x0, 0.9f, 0.55f), new Vector3(x1, 1.75f, 0.85f));        // post between the opening
                b.Box(SC, new Vector3(x0, 0.9f, D - 0.35f), new Vector3(x1, 1.75f, D));
                // outer face soot/rust streaks from the roof
                float ox = sd < 0 ? x0 - 0.01f : x1 + 0.01f;
                Vector3 a0 = new Vector3(ox, H - 1.5f, sd < 0 ? D : 0.1f), a1 = new Vector3(ox, H - 1.5f, sd < 0 ? 0.1f : D);
                b.Quad(SRst, a0, a1, a1 + Vector3.up * 1.5f, a0 + Vector3.up * 1.5f, 0f);
                { int n = b.uv.Count; b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(1.4f, 0); b.uv[n - 2] = new Vector2(1.4f, 1); b.uv[n - 1] = new Vector2(0, 1); }
                Vector3 g0 = new Vector3(ox, 0f, sd < 0 ? D : 0.55f), g1 = new Vector3(ox, 0f, sd < 0 ? 0.55f : D);
                b.Quad(SGb, g0, g1, g1 + Vector3.up * 0.9f, g0 + Vector3.up * 0.9f, 0f);
                { int n = b.uv.Count; b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(0.4f, 0); b.uv[n - 2] = new Vector2(0.4f, 1); b.uv[n - 1] = new Vector2(0, 1); }
            }
            // roof: a thick slab cantilevered forward, a fascia band, drip edge
            b.Box(SSlab2, new Vector3(-W / 2 - 0.4f, H, -0.7f), new Vector3(W / 2 + 0.4f, H + 0.34f, D + 0.25f), 1f, true);      // thick roof slab
            b.Box(SSlab2, new Vector3(-W / 2 - 0.42f, H - 0.14f, -0.76f), new Vector3(W / 2 + 0.42f, H + 0.4f, -0.64f), 1f, true);   // fascia / drip edge
            b.Box(SSlab2, new Vector3(-W / 2 - 0.42f, H - 0.14f, D + 0.19f), new Vector3(W / 2 + 0.42f, H + 0.4f, D + 0.31f), 1f, true);
            WallDecal(b, SRst, -W / 2 - 0.42f, W / 2 + 0.42f, H - 0.15f, H + 0.4f, -0.77f, 2.4f);
            // soot band hanging from the roof on the back wall outside (+Z face) and on the inside above the mosaic
            b.Quad(SGt, new Vector3(-W / 2, H - 1.2f, D + 0.01f), new Vector3(W / 2, H - 1.2f, D + 0.01f), new Vector3(W / 2, H, D + 0.01f), new Vector3(-W / 2, H, D + 0.01f), 0f);
            { int n = b.uv.Count; b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(1.1f, 0); b.uv[n - 2] = new Vector2(1.1f, 1); b.uv[n - 1] = new Vector2(0, 1); }
            WallDecal(b, SGt, -W / 2 + t, W / 2 - t, H - 0.9f, H - 0.04f, D - t - 0.02f, 1.1f);
            WallDecal(b, SGb, -W / 2 + t, W / 2 - t, 0.14f, 0.9f, D - t - 0.02f, 1.1f);
            // floor slab (buried) and a kerb step
            b.Box(SSlab2, new Vector3(-W / 2 - 0.15f, -0.3f, -0.7f), new Vector3(W / 2 + 0.15f, 0.14f, D + 0.12f), 1f);
            // bench: steel frame + wooden slats, one slat missing, one cracked
            for (int i = 0; i < 3; i++)
            {
                float x = -1.5f + i * 1.5f;
                b.Box(SSteel, new Vector3(x - 0.03f, 0.14f, D - 0.64f), new Vector3(x + 0.03f, 0.46f, D - 0.6f));
                b.Box(SSteel, new Vector3(x - 0.03f, 0.14f, D - t - 0.08f), new Vector3(x + 0.03f, 0.46f, D - t - 0.04f));
                b.Box(SSteel, new Vector3(x - 0.03f, 0.43f, D - 0.64f), new Vector3(x + 0.03f, 0.46f, D - t));
                b.Box(SSteel, new Vector3(x - 0.03f, 0.46f, D - t - 0.06f), new Vector3(x + 0.03f, 0.95f, D - t - 0.02f));
            }
            for (int s2 = 0; s2 < 4; s2++)
            {
                if (s2 == 2) { b.Box(SWood, new Vector3(-1.75f, 0.46f, D - 0.64f + s2 * 0.115f), new Vector3(-0.2f, 0.5f, D - 0.64f + s2 * 0.115f + 0.08f)); continue; }  // half a slat left
                b.Box(SWood, new Vector3(-1.75f, 0.46f, D - 0.64f + s2 * 0.115f), new Vector3(1.75f, 0.5f, D - 0.64f + s2 * 0.115f + 0.08f));
            }
            b.BoxR(SWood, new Vector3(0.9f, 0.16f, D - 0.4f), new Vector3(0.7f, 0.03f, 0.08f), new Vector3(0, 25f, 4f));   // the broken slat on the floor
            for (int s2 = 0; s2 < 2; s2++) b.Box(SWood, new Vector3(-1.75f, 0.62f + s2 * 0.16f, D - t - 0.1f), new Vector3(1.75f, 0.72f + s2 * 0.16f, D - t - 0.06f));
            // torn notices over the mosaic and on the outside of a side wall, a timetable frame
            b.Quad(SPaper, new Vector3(-0.9f, 1.05f, D - t - 0.02f), new Vector3(-1.75f, 1.05f, D - t - 0.02f), new Vector3(-1.75f, 1.75f, D - t - 0.02f), new Vector3(-0.9f, 1.75f, D - t - 0.02f), 0f);
            SetUV01(b);
            b.Quad(SPaper, new Vector3(-W / 2 - 0.012f, 1.0f, 0.95f), new Vector3(-W / 2 - 0.012f, 1.0f, 1.55f), new Vector3(-W / 2 - 0.012f, 1.6f, 1.55f), new Vector3(-W / 2 - 0.012f, 1.6f, 0.95f), 0f);
            SetUV01(b);
            b.Box(SSteel, new Vector3(1.0f, 1.2f, D - t - 0.035f), new Vector3(1.75f, 1.85f, D - t));
            b.Quad(SPaper, new Vector3(1.72f, 1.23f, D - t - 0.04f), new Vector3(1.03f, 1.23f, D - t - 0.04f), new Vector3(1.03f, 1.82f, D - t - 0.04f), new Vector3(1.72f, 1.82f, D - t - 0.04f), 0f);
            SetUV01(b);
            var frame = NBStreetKit.Mat("ST_MosaicBorder", NBStreetKit.FindSet("concrete_wall_008", "cracked_concrete"), 1.0f, new Color(0.62f, 0.6f, 0.56f), 0.12f);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mPanel3, mSlab, mSteelDark, mWood, mPaper, mMosaic, mRustStreak, mGrimeTop, mGrimeBottom, frame }, false);
            go.AddComponent<BoxCollider>().center = new Vector3(0, H / 2, D - t / 2); go.GetComponent<BoxCollider>().size = new Vector3(W, H, t);
            var c1 = go.AddComponent<BoxCollider>(); c1.center = new Vector3(-W / 2 + t / 2, H / 2, D / 2 + 0.3f); c1.size = new Vector3(t, H, D - 0.55f);
            var c2 = go.AddComponent<BoxCollider>(); c2.center = new Vector3(W / 2 - t / 2, H / 2, D / 2 + 0.3f); c2.size = new Vector3(t, H, D - 0.55f);
            var c3 = go.AddComponent<BoxCollider>(); c3.center = new Vector3(0, 0.0f, D / 2); c3.size = new Vector3(W, 0.28f, D + 1.4f);
            var c4 = go.AddComponent<BoxCollider>(); c4.center = new Vector3(0, 0.48f, D - 0.42f); c4.size = new Vector3(3.5f, 0.08f, 0.45f);
            var c5 = go.AddComponent<BoxCollider>(); c5.center = new Vector3(0, H + 0.17f, D / 2 - 0.2f); c5.size = new Vector3(W + 0.8f, 0.34f, D + 0.95f);
            return go;
        }

        /// A sign plate (quad with a texture, both sides) of given size, local centre at origin, facing -Z.
        public static GameObject SignPlate(string name, Transform parent, Texture2D tex, float w, float h, float thick = 0.03f, Material back = null)
        {
            var b = new NBMeshB();
            b.Quad(0, new Vector3(w / 2, -h / 2, -thick / 2 - 0.002f), new Vector3(-w / 2, -h / 2, -thick / 2 - 0.002f), new Vector3(-w / 2, h / 2, -thick / 2 - 0.002f), new Vector3(w / 2, h / 2, -thick / 2 - 0.002f), 0f);
            int n = b.uv.Count; b.uv[n - 4] = new Vector2(1, 0); b.uv[n - 3] = new Vector2(0, 0); b.uv[n - 2] = new Vector2(0, 1); b.uv[n - 1] = new Vector2(1, 1);
            // keep the text reading left-to-right from the front: front face looks -Z, so flip U
            b.Box(1, new Vector3(-w / 2, -h / 2, -thick / 2), new Vector3(w / 2, h / 2, thick / 2), 1f, true);
            var m = NBStreetKit.MatTex("ST_Sign_" + tex.name, tex, Vector2.one, new Color(0.85f, 0.85f, 0.85f), 0.2f);
            return NBStreetKit.Obj(name, parent, b.Build(name), new[] { m, back ?? mSteelDark }, false);
        }

        /// A row of brick garages with steel double doors, local along +X, doors facing -Z.
        public static GameObject Garages(string name, Transform parent, int count, int seed)
        {
            var r = new System.Random(seed);
            var b = new NBMeshB();
            float W = 3.4f, D = 6.2f, H = 2.6f;
            float L = W * count;
            var holes = new List<Rect>();
            for (int i = 0; i < count; i++) holes.Add(new Rect(i * W + 0.45f, 0f, W - 0.9f, 2.15f));
            WallWithHoles(b, 0, 0, L, -0.3f, H, holes, 0, -1);
            for (int i = 0; i < count; i++)
            {
                var h = holes[i];
                Reveal(b, h, 0, 0.1f, 0);
                int sub = 1 + r.Next(3);
                b.Quad(sub, new Vector3(h.xMax, h.yMin, 0.1f), new Vector3(h.xMin, h.yMin, 0.1f), new Vector3(h.xMin, h.yMax, 0.1f), new Vector3(h.xMax, h.yMax, 0.1f), 0f);
                SetUV01(b);
                if (r.NextDouble() < 0.6) b.Box(4, new Vector3(h.xMin + 0.2f, 1.0f, 0.05f), new Vector3(h.xMin + 0.4f, 1.12f, 0.1f)); // padlock hasp
                // partition piers between garages
                b.Box(0, new Vector3(i * W - 0.12f, -0.3f, -0.12f), new Vector3(i * W + 0.12f, H, 0.0f));
            }
            b.Box(0, new Vector3(L - 0.12f, -0.3f, -0.12f), new Vector3(L + 0.12f, H, 0f));
            b.QuadW(0, new Vector3(0, -0.3f, D), new Vector3(0, -0.3f, 0), new Vector3(0, H, 0), new Vector3(0, H, D));
            b.QuadW(0, new Vector3(L, -0.3f, 0), new Vector3(L, -0.3f, D), new Vector3(L, H, D), new Vector3(L, H, 0));
            b.QuadW(0, new Vector3(L, -0.3f, D), new Vector3(0, -0.3f, D), new Vector3(0, H, D), new Vector3(L, H, D));
            b.Box(5, new Vector3(-0.3f, H, -0.45f), new Vector3(L + 0.3f, H + 0.18f, D + 0.2f), 1f, true);  // roof slab with tar
            b.Box(6, new Vector3(-0.3f, H - 0.04f, -0.46f), new Vector3(L + 0.3f, H + 0.2f, -0.44f));        // drip edge
            var dRed = NBStreetKit.MatTex("ST_GarageRed", AssetDatabase.LoadAssetAtPath<Texture2D>($"{NBStreetKit.Root}/Tex/garage_door.png"), Vector2.one, new Color(0.6f, 0.32f, 0.26f), 0.25f);
            var dGreen = NBStreetKit.MatTex("ST_GarageGreen", AssetDatabase.LoadAssetAtPath<Texture2D>($"{NBStreetKit.Root}/Tex/garage_door.png"), Vector2.one, new Color(0.35f, 0.45f, 0.36f), 0.25f);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mBrickWhite, mGarageDoor, dRed, dGreen, mSteelDark, mRoof, mSteelDark }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(L / 2, H / 2, D / 2); col.size = new Vector3(L, H, D);
            return go;
        }

        /// Rusty playground: a ladder arch and a swing frame. Local at origin.
        public static GameObject Playground(string name, Transform parent)
        {
            var b = new NBMeshB();
            // ladder arch: two semicircle rails with rungs
            float R = 1.6f; int seg = 14;
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? -0.5f : 0.5f;
                Vector3 prev = new Vector3(-R, -0.3f, z);
                for (int i = 0; i <= seg; i++)
                {
                    float a = Mathf.PI * (1 - i / (float)seg);
                    Vector3 p = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R * 1.2f, z);
                    if (i == 0) p.y = 0f;
                    b.Tube(0, prev, p, 0.03f, 0.03f, 6);
                    prev = p;
                }
                b.Tube(0, prev, new Vector3(R, -0.3f, z), 0.03f, 0.03f, 6);
            }
            for (int i = 1; i < seg; i++)
            {
                float a = Mathf.PI * (1 - i / (float)seg);
                Vector3 p = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R * 1.2f, 0);
                b.Tube(0, p + Vector3.back * 0.5f, p + Vector3.forward * 0.5f, 0.018f, 0.018f, 5);
            }
            // swing A-frames
            float sx = 4.5f;
            foreach (float z in new[] { -1.1f, 1.1f })
            {
                b.Tube(0, new Vector3(sx - 0.9f, -0.3f, z), new Vector3(sx, 2.4f, z), 0.04f, 0.04f, 6);
                b.Tube(0, new Vector3(sx + 0.9f, -0.3f, z), new Vector3(sx, 2.4f, z), 0.04f, 0.04f, 6);
            }
            b.Tube(0, new Vector3(sx, 2.4f, -1.2f), new Vector3(sx, 2.4f, 1.2f), 0.045f, 0.045f, 6);
            // one swing seat hanging still, the second seat gone (only a broken chain)
            b.Tube(1, new Vector3(sx, 2.38f, -0.25f), new Vector3(sx, 0.55f, -0.25f), 0.008f, 0.008f, 3);
            b.Tube(1, new Vector3(sx, 2.38f, 0.25f), new Vector3(sx, 0.55f, 0.25f), 0.008f, 0.008f, 3);
            b.Box(2, new Vector3(sx - 0.2f, 0.5f, -0.3f), new Vector3(sx + 0.2f, 0.55f, 0.3f));
            b.Tube(1, new Vector3(sx, 2.38f, 0.75f), new Vector3(sx + 0.05f, 1.4f, 0.75f), 0.008f, 0.008f, 3);
            // sandbox frame
            b.Box(2, new Vector3(-2.0f, -0.3f, 2.0f), new Vector3(1.0f, 0.25f, 2.12f));
            b.Box(2, new Vector3(-2.0f, -0.3f, 4.0f), new Vector3(1.0f, 0.25f, 4.12f));
            b.Box(2, new Vector3(-2.0f, -0.3f, 2.0f), new Vector3(-1.88f, 0.25f, 4.12f));
            b.Box(2, new Vector3(0.88f, -0.3f, 2.0f), new Vector3(1.0f, 0.25f, 4.12f));
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mRustRed, mSteelDark, mWood }, true);
            return go;
        }

        /// Kiosk: steel box on a plinth, three framed glass panes with goods on shelves behind, a steel grille, one pane behind a
        /// rolled-down shutter, a sign band, rust streaks and splash grime. Local: front faces -Z, standing on y = 0, centred.
        public static GameObject Kiosk(string name, Transform parent)
        {
            var b = new NBMeshB();
            float W = 2.8f, D = 2.2f, H = 2.45f, gy0 = 0.98f, gy1 = H - 0.38f;
            const int SBody = 0, SGl = 1, SSt = 2, SSl = 3, SIn = 4, SGoods = 5, SShut = 6, SRst = 7, SGb = 8;
            b.Box(SBody, new Vector3(-W / 2, -0.2f, 0), new Vector3(W / 2, gy0, D));                                // lower body
            b.Box(SBody, new Vector3(-W / 2, gy0, 0.05f), new Vector3(-W / 2 + 0.1f, H, D));
            b.Box(SBody, new Vector3(W / 2 - 0.1f, gy0, 0.05f), new Vector3(W / 2, H, D));
            b.Box(SBody, new Vector3(-W / 2, gy0, D - 0.1f), new Vector3(W / 2, H, D));
            b.Box(SIn, new Vector3(-W / 2 + 0.1f, gy0, 0.62f), new Vector3(W / 2 - 0.1f, H - 0.05f, D - 0.1f));       // dark inside
            // shelves of goods seen through the glass
            b.Quad(SGoods, new Vector3(W / 2 - 0.12f, gy0, 0.615f), new Vector3(-W / 2 + 0.12f, gy0, 0.615f), new Vector3(-W / 2 + 0.12f, gy1, 0.615f), new Vector3(W / 2 - 0.12f, gy1, 0.615f), 0f);
            SetUV01(b);
            b.Box(SSl, new Vector3(-W / 2 + 0.1f, gy0, 0.2f), new Vector3(W / 2 - 0.1f, gy0 + 0.03f, 0.62f));        // inner counter
            // three panes: frames, glass, a small serving hatch
            float pw = (W - 0.2f) / 3f;
            for (int p = 0; p < 3; p++)
            {
                float x0 = -W / 2 + 0.1f + p * pw, x1 = x0 + pw;
                b.Box(SSt, new Vector3(x0, gy0, 0.12f), new Vector3(x0 + 0.05f, gy1, 0.2f));
                if (p == 2)
                {
                    // rolled-down corrugated shutter over the right pane
                    b.Quad(SShut, new Vector3(x1, gy0, 0.1f), new Vector3(x0 + 0.05f, gy0, 0.1f), new Vector3(x0 + 0.05f, gy1, 0.1f), new Vector3(x1, gy1, 0.1f), 0f);
                    SetUV01(b);
                    b.Box(SSt, new Vector3(x0, gy1 - 0.02f, 0.05f), new Vector3(x1, gy1 + 0.12f, 0.2f));                 // shutter box
                    continue;
                }
                b.Quad(SGl, new Vector3(x1, gy0, 0.16f), new Vector3(x0 + 0.05f, gy0, 0.16f), new Vector3(x0 + 0.05f, gy1, 0.16f), new Vector3(x1, gy1, 0.16f), 0f);
                b.Box(SSt, new Vector3(x0, 1.62f, 0.12f), new Vector3(x1, 1.66f, 0.2f));                                  // transom
            }
            b.Box(SSt, new Vector3(W / 2 - 0.15f, gy0, 0.12f), new Vector3(W / 2 - 0.1f, gy1, 0.2f));
            b.Box(SSt, new Vector3(-W / 2 + 0.1f, gy1 - 0.04f, 0.12f), new Vector3(W / 2 - 0.1f, gy1, 0.2f));
            b.Box(SSt, new Vector3(-W / 2 + 0.1f, gy0, 0.12f), new Vector3(W / 2 - 0.1f, gy0 + 0.04f, 0.2f));
            b.Box(SSt, new Vector3(-0.42f, gy0 + 0.04f, 0.1f), new Vector3(0.08f, gy0 + 0.34f, 0.17f));                     // hatch frame
            // grille over the two glass panes: verticals + two rails
            for (float x = -W / 2 + 0.2f; x < -W / 2 + 0.1f + pw * 2f; x += 0.15f) b.Box(SSt, new Vector3(x - 0.008f, gy0, 0.04f), new Vector3(x + 0.008f, gy1, 0.06f));
            foreach (float y in new[] { gy0 + 0.2f, 1.64f, gy1 - 0.1f }) b.Box(SSt, new Vector3(-W / 2 + 0.1f, y - 0.012f, 0.03f), new Vector3(-W / 2 + 0.1f + pw * 2f, y + 0.012f, 0.06f));
            // roof / sign band and the little counter shelf
            b.Box(SBody, new Vector3(-W / 2 - 0.15f, H - 0.38f, -0.28f), new Vector3(W / 2 + 0.15f, H, D + 0.1f), 1f, true);
            b.Box(SSl, new Vector3(-W / 2 + 0.1f, gy0 - 0.04f, -0.22f), new Vector3(W / 2 - 0.1f, gy0, 0.12f));
            // rust from the roof edge, splash grime at the bottom (front and sides)
            WallDecal(b, SRst, -W / 2, W / 2, gy0 - 0.8f, gy0 - 0.02f, -0.012f, 1.2f);
            WallDecal(b, SGb, -W / 2, W / 2, -0.05f, 0.7f, -0.014f, 0.7f);
            foreach (int sd in new[] { -1, 1 })
            {
                float ox = sd * (W / 2 + 0.012f);
                Vector3 a0 = new Vector3(ox, 0.9f, sd < 0 ? D : 0f), a1 = new Vector3(ox, 0.9f, sd < 0 ? 0f : D);
                b.Quad(SRst, a0, a1, a1 + Vector3.up * (H - 0.4f - 0.9f), a0 + Vector3.up * (H - 0.4f - 0.9f), 0f);
                { int n = b.uv.Count; b.uv[n - 4] = new Vector2(0, 0); b.uv[n - 3] = new Vector2(1f, 0); b.uv[n - 2] = new Vector2(1f, 1); b.uv[n - 1] = new Vector2(0, 1); }
            }
            var shutter = NBStreetKit.MatTex("ST_KioskShutter", T("garage_door.png"), new Vector2(1f, 3f), new Color(0.75f, 0.75f, 0.75f), 0.25f);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mPaintBlue, mGlassClear, mSteelDark, mSill, mConcreteDark, mKioskGoods, shutter, mRustStreak, mGrimeBottom }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, H / 2, D / 2); col.size = new Vector3(W, H, D);
            return go;
        }

        /// Phone booth: steel frame, small glass panes, a roof with a sign. Local: door faces -Z.
        public static GameObject PhoneBooth(string name, Transform parent)
        {
            var b = new NBMeshB();
            float W = 0.95f, H = 2.3f;
            foreach (var c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                b.Box(0, new Vector3(c.x * W / 2 - 0.04f, -0.2f, c.y * W / 2 - 0.04f), new Vector3(c.x * W / 2 + 0.04f, H, c.y * W / 2 + 0.04f));
            // panes on 3 sides + door, with horizontal bars
            System.Action<Vector3, Vector3, Vector3> face = (o, right, nrm) =>
            {
                Vector3 up = Vector3.up;
                b.Quad(1, o + right * W / 2 + up * 0.15f, o - right * W / 2 + up * 0.15f, o - right * W / 2 + up * 2.05f, o + right * W / 2 + up * 2.05f, 0f);
                for (float y = 0.15f; y <= 2.06f; y += 0.38f) b.BoxR(0, o + up * y, new Vector3(W, 0.035f, 0.035f), new Vector3(0, Mathf.Atan2(right.z, right.x) * -Mathf.Rad2Deg, 0));
            };
            face(new Vector3(0, 0, -W / 2), Vector3.right, Vector3.back);
            face(new Vector3(0, 0, W / 2), Vector3.left, Vector3.forward);
            face(new Vector3(-W / 2, 0, 0), Vector3.back, Vector3.left);
            face(new Vector3(W / 2, 0, 0), Vector3.forward, Vector3.right);
            b.Box(0, new Vector3(-W / 2 - 0.06f, 2.05f, -W / 2 - 0.06f), new Vector3(W / 2 + 0.06f, H + 0.05f, W / 2 + 0.06f), 1f, true);
            b.Box(2, new Vector3(-W / 2, -0.2f, -W / 2), new Vector3(W / 2, 0.15f, W / 2));
            // the phone on the back wall
            b.Box(3, new Vector3(-0.12f, 1.3f, W / 2 - 0.16f), new Vector3(0.12f, 1.6f, W / 2 - 0.04f));
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mPaintRed, mGlassClear, mConcreteDark, mSteelDark }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, H / 2, 0); col.size = new Vector3(W, H, W);
            return go;
        }

        /// Boxy 1970s sedan (generic, no badges), slightly rusty. Local: nose toward +Z, on y = 0.
        public static GameObject OldCar(string name, Transform parent, Color paint, int seed)
        {
            var b = new NBMeshB();
            var r = new System.Random(seed);
            float L = 4.1f, W = 1.62f;
            // lower body
            b.Box(0, new Vector3(-W / 2, 0.32f, -L / 2), new Vector3(W / 2, 0.82f, L / 2), 1f, true);
            // bonnet & boot slopes
            b.Box(0, new Vector3(-W / 2 + 0.02f, 0.82f, L / 2 - 1.15f), new Vector3(W / 2 - 0.02f, 0.88f, L / 2 - 0.05f), 1f);
            b.Box(0, new Vector3(-W / 2 + 0.02f, 0.82f, -L / 2 + 0.05f), new Vector3(W / 2 - 0.02f, 0.9f, -L / 2 + 0.95f), 1f);
            // cabin: glass box with pillars and roof
            float c0 = -L / 2 + 0.95f, c1 = L / 2 - 1.15f;
            b.Box(1, new Vector3(-W / 2 + 0.08f, 0.85f, c0 + 0.15f), new Vector3(W / 2 - 0.08f, 1.3f, c1 - 0.2f), 1f);
            b.Box(0, new Vector3(-W / 2 + 0.1f, 1.3f, c0 + 0.3f), new Vector3(W / 2 - 0.1f, 1.38f, c1 - 0.35f), 1f);
            foreach (float z in new[] { c0 + 0.2f, (c0 + c1) * 0.5f, c1 - 0.25f })
                foreach (float x in new[] { -W / 2 + 0.06f, W / 2 - 0.12f })
                    b.Box(0, new Vector3(x, 0.85f, z - 0.04f), new Vector3(x + 0.06f, 1.34f, z + 0.04f));
            // bumpers (chrome gone dull), lights, grille
            b.Box(2, new Vector3(-W / 2 - 0.02f, 0.38f, L / 2), new Vector3(W / 2 + 0.02f, 0.5f, L / 2 + 0.08f));
            b.Box(2, new Vector3(-W / 2 - 0.02f, 0.38f, -L / 2 - 0.08f), new Vector3(W / 2 + 0.02f, 0.5f, -L / 2));
            b.Box(3, new Vector3(-0.45f, 0.56f, L / 2 - 0.01f), new Vector3(0.45f, 0.76f, L / 2 + 0.01f));
            foreach (float x in new[] { -0.62f, 0.62f })
            {
                b.Tube(2, new Vector3(x, 0.66f, L / 2 - 0.02f), new Vector3(x, 0.66f, L / 2 + 0.015f), 0.085f, 0.085f, 10, 1, 1, true);
                b.Box(4, new Vector3(x - 0.15f, 0.6f, -L / 2 - 0.01f), new Vector3(x + 0.15f, 0.74f, -L / 2 + 0.01f));
            }
            // wheels (dark), slightly sunk into the ground so they sit firmly
            foreach (float z in new[] { -L / 2 + 0.75f, L / 2 - 0.8f })
                foreach (float x in new[] { -W / 2 + 0.05f, W / 2 - 0.05f })
                {
                    b.Tube(3, new Vector3(x - 0.1f, 0.3f, z), new Vector3(x + 0.1f, 0.3f, z), 0.31f, 0.31f, 14, 1, 1, true);
                    b.Tube(3, new Vector3(x + 0.1f, 0.3f, z), new Vector3(x - 0.1f, 0.3f, z), 0.31f, 0.31f, 14, 1, 1, true);
                    b.Tube(2, new Vector3(x + (x > 0 ? 0.1f : -0.1f), 0.3f, z), new Vector3(x + (x > 0 ? 0.105f : -0.105f), 0.3f, z), 0.16f, 0.16f, 10, 1, 1, true);
                }
            var paintM = NBStreetKit.Mat("ST_CarPaint_" + ColorUtility.ToHtmlStringRGB(paint), NBStreetKit.FindSet("rusty_painted_metal"), 1.2f, paint, 0.35f);
            var redL = NBStreetKit.MatTex("ST_CarTail", null, Vector2.one, new Color(0.25f, 0.03f, 0.02f), 0.6f);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { paintM, mBalcGlass, mSill, mSteelDark, redL }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.75f, 0); col.size = new Vector3(W, 1.1f, L + 0.15f);
            return go;
        }

        /// Wooden park bench on concrete legs (Soviet style). Local: seat faces -Z.
        public static GameObject Bench(string name, Transform parent)
        {
            var b = new NBMeshB();
            foreach (float x in new[] { -0.75f, 0.75f })
            {
                b.Box(0, new Vector3(x - 0.06f, -0.2f, -0.25f), new Vector3(x + 0.06f, 0.42f, 0.2f));
                b.Box(0, new Vector3(x - 0.05f, 0.42f, 0.12f), new Vector3(x + 0.05f, 0.85f, 0.2f));
            }
            for (int i = 0; i < 4; i++) b.Box(1, new Vector3(-1.0f, 0.42f, -0.25f + i * 0.1f), new Vector3(1.0f, 0.46f, -0.25f + i * 0.1f + 0.075f));
            for (int i = 0; i < 2; i++) b.Box(1, new Vector3(-1.0f, 0.55f + i * 0.14f, 0.2f), new Vector3(1.0f, 0.65f + i * 0.14f, 0.24f));
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mConcrete, mWood }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.4f, 0); col.size = new Vector3(2f, 0.8f, 0.5f);
            return go;
        }

        /// Concrete "urna" trash bin.
        public static GameObject Urn(string name, Transform parent)
        {
            var b = new NBMeshB();
            b.Tube(0, new Vector3(0, -0.1f, 0), new Vector3(0, 0.15f, 0), 0.2f, 0.2f, 10, 1, 1, true);
            b.Tube(0, new Vector3(0, 0.15f, 0), new Vector3(0, 0.7f, 0), 0.24f, 0.3f, 10, 1, 1);
            b.Tube(0, new Vector3(0, 0.7f, 0), new Vector3(0, 0.15f, 0), 0.25f, 0.21f, 10, 1, 1);   // inner wall
            b.Disc(1, new Vector3(0, 0.55f, 0), 0.24f, 10);                                          // rubbish inside
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mConcrete, mMud }, false);
            var col = go.AddComponent<CapsuleCollider>(); col.radius = 0.3f; col.height = 0.8f; col.center = Vector3.up * 0.35f;
            return go;
        }

        /// Steel waste container (dumpster): ribbed walls, trunnions, a lid half propped open, rust and grime. Local front -Z.
        public static GameObject Dumpster(string name, Transform parent)
        {
            var b = new NBMeshB();
            float W = 1.9f, D = 1.2f, H = 1.25f;
            // body: slightly tapered (wider at the top) built from the box + ribs
            b.Box(0, new Vector3(-W / 2, 0.15f, -D / 2), new Vector3(W / 2, H, D / 2), 1f, true);
            b.Box(1, new Vector3(-W / 2 + 0.05f, H - 0.03f, -D / 2 + 0.05f), new Vector3(W / 2 - 0.05f, H + 0.005f, D / 2 - 0.05f));   // dark inside top
            for (float x = -W / 2 + 0.25f; x < W / 2 - 0.1f; x += 0.36f)
            {
                b.Box(0, new Vector3(x - 0.035f, 0.18f, -D / 2 - 0.04f), new Vector3(x + 0.035f, H - 0.06f, -D / 2));
                b.Box(0, new Vector3(x - 0.035f, 0.18f, D / 2), new Vector3(x + 0.035f, H - 0.06f, D / 2 + 0.04f));
            }
            b.Box(0, new Vector3(-W / 2 - 0.04f, H - 0.08f, -D / 2 - 0.05f), new Vector3(W / 2 + 0.04f, H, D / 2 + 0.05f));              // top rim
            b.Box(0, new Vector3(-W / 2 - 0.02f, 0.15f, -D / 2 - 0.03f), new Vector3(W / 2 + 0.02f, 0.25f, D / 2 + 0.03f));             // bottom rim
            // lid: left half closed and dented, right half propped up against the wall behind
            b.BoxR(0, new Vector3(-W / 4, H + 0.03f, 0f), new Vector3(W / 2 - 0.02f, 0.04f, D + 0.08f), new Vector3(0, 0, 1.5f));
            b.BoxR(0, new Vector3(W / 4, H + 0.38f, D / 2 + 0.12f), new Vector3(W / 2 - 0.02f, 0.04f, D * 0.8f), new Vector3(-62f, 0, 0));
            // trunnions for the lift and castors
            foreach (float sx in new[] { -1f, 1f })
                b.Tube(2, new Vector3(sx * W / 2, 0.85f, 0f), new Vector3(sx * (W / 2 + 0.1f), 0.85f, 0f), 0.05f, 0.05f, 8, 1, 1, true);
            foreach (float x in new[] { -W / 2 + 0.2f, W / 2 - 0.2f }) foreach (float z in new[] { -D / 2 + 0.15f, D / 2 - 0.15f })
                    b.Tube(2, new Vector3(x - 0.04f, 0.075f, z), new Vector3(x + 0.04f, 0.075f, z), 0.075f, 0.075f, 8, 1, 1, true);
            // a garbage bag spilling over the closed half, rust streaks on the front, grime at the bottom
            b.BoxR(3, new Vector3(-0.4f, H + 0.22f, -0.05f), new Vector3(0.5f, 0.35f, 0.45f), new Vector3(10f, 20f, 8f));
            WallDecal(b, 4, -W / 2, W / 2, 0.3f, H - 0.08f, -D / 2 - 0.045f, 1.3f);
            WallDecal(b, 5, -W / 2, W / 2, 0.15f, 0.6f, -D / 2 - 0.046f, 0.5f);
            var bag = NBStreetKit.Mat("ST_TrashBag", null, 1f, new Color(0.03f, 0.03f, 0.035f), 0.55f);
            var go = NBStreetKit.Obj(name, parent, b.Build(name), new[] { mDumpster, mConcreteDark, mSteelDark, bag, mRustStreak, mGrimeBottom }, false);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, H / 2, 0); col.size = new Vector3(W, H, D);
            return go;
        }

        /// Tall brick chimney with a few dark bands.
        public static Mesh Chimney(float h, float r0, float r1)
        {
            var b = new NBMeshB();
            b.Tube(0, new Vector3(0, -0.5f, 0), new Vector3(0, h, 0), r0, r1, 16, 3f * r0 * 2f, 0.45f, true);
            for (int i = 1; i <= 4; i++)
            {
                float y = h * i / 5f, rr = Mathf.Lerp(r0, r1, y / h) + 0.05f;
                b.Tube(1, new Vector3(0, y, 0), new Vector3(0, y + 0.6f, 0), rr, rr, 16, 1, 1, true);
            }
            return b.Build("Chimney");
        }
    }
}
