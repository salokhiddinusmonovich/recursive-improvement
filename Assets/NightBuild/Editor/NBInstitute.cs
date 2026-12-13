using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightBuild.EditorTools
{
    /// The abandoned research institute ("NII") east of the workshop: corridors, offices, security post,
    /// assembly hall, server hall, stairwell, basement tunnels with the breaker room, and the exit gate.
    /// World metres, y up; everything sits under rt/Institute at the origin (local == world).
    public static partial class NBSceneBuilder
    {
        struct InstGap
        {
            public float a, b, h; public int leaf;   // opening a..b along the wall, height h; leaf: 0 none, +1/-1 open door leaf on that side
            public InstGap(float a, float b, float h, int leaf) { this.a = a; this.b = b; this.h = h; this.leaf = leaf; }
        }
        static InstGap InstOpen(float a, float b, float h = 3f) => new InstGap(a, b, h, 0);
        static InstGap InstDoor(float a, int leaf = 0) => new InstGap(a, a + 1.5f, 2.3f, leaf);

        const int InstLightCap = 88;
        static readonly Color InstTubeCol = new Color(0.86f, 0.95f, 1f);
        static readonly Color InstWarm = new Color(1f, 0.62f, 0.32f);
        static readonly Color InstBlue = new Color(0.35f, 0.55f, 1f);
        static readonly Color InstBounceCol = new Color(0.72f, 0.7f, 0.64f);

        static int instLights, instShadows, instLockers, instPatrol, instFlick, instTubeN, instCheckpoints, instDesks;
        static List<(string n, float x0, float z0, float x1, float z1)> instZones;
        static Material instTerrazzo, instLino, instDado, instWallHi, instHallHi, instConcFloor, instBaseLo, instBaseHi, instCeil, instBaseCeil,
            instWood, instDoorWood, instDarkWood, instMetal, instDarkMetal, instLocker, instHousing, instTubeDead, instTubeOn, instTubeFlicker,
            instBeige, instCRT, instCCTV, instPaper, instCab, instRaised, instRack, instLED, instLEDAmber, instBlueLamp,
            instCableBlack, instCableGrey, instCableRed, instYellow, instRoller, instCardboard, instRackOrange, instRobot,
            instBulbOn, instBulbFlicker, instBulbDead, instPipe, instRust, instPanel, instRed, instExitGreen, instNightGlass, instRadiator,
            instHighBayOn, instHighBayFlicker, instNestCore, instFuseBody, instFuseCap, instSodium;

        static void InstMaterials()
        {
            instTerrazzo = Mat("InstTerrazzo", new Color(0.46f, 0.42f, 0.36f), 0f, 0.45f);
            instLino = Mat("InstLino", new Color(0.36f, 0.2f, 0.14f), 0f, 0.4f);
            instDado = Mat("InstDado", new Color(0.18f, 0.32f, 0.26f), 0f, 0.4f);
            instWallHi = ACGSurface("InstPlaster", "PaintedPlaster017", new Vector2(2f, 1f), new Color(0.86f, 0.82f, 0.7f), 0.25f);
            if (instWallHi == null) instWallHi = Mat("InstPlasterFlat", new Color(0.78f, 0.74f, 0.63f), 0f, 0.18f);
            instHallHi = Mat("InstHallUpper", new Color(0.55f, 0.57f, 0.55f), 0f, 0.18f);
            instConcFloor = ACGSurface("InstConcreteFloor", "Concrete034", new Vector2(3f, 3f), new Color(0.6f, 0.6f, 0.58f), 0.25f);
            if (instConcFloor == null) instConcFloor = Mat("InstConcreteFloorFlat", new Color(0.4f, 0.4f, 0.38f), 0f, 0.1f);
            instBaseHi = ACGSurface("InstBaseConcrete", "Concrete034", new Vector2(2f, 1f), new Color(0.55f, 0.5f, 0.45f), 0.2f);
            if (instBaseHi == null) instBaseHi = Mat("InstBaseConcreteFlat", new Color(0.42f, 0.39f, 0.35f), 0f, 0.08f);
            instBaseLo = Mat("InstBaseDado", new Color(0.25f, 0.22f, 0.19f), 0f, 0.35f);
            instCeil = Mat("InstCeil", new Color(0.58f, 0.57f, 0.53f), 0f, 0.15f);
            instBaseCeil = Mat("InstBaseCeil", new Color(0.3f, 0.29f, 0.27f), 0f, 0.08f);
            instWood = Mat("InstWood", new Color(0.36f, 0.24f, 0.15f), 0f, 0.25f);
            instDoorWood = Mat("InstDoorWood", new Color(0.42f, 0.3f, 0.2f), 0f, 0.25f);
            instDarkWood = Mat("InstDarkWood", new Color(0.2f, 0.13f, 0.08f), 0f, 0.22f);
            instMetal = Mat("InstMetal", new Color(0.45f, 0.47f, 0.46f), 0.7f, 0.5f);
            instDarkMetal = Mat("InstDarkMetal", new Color(0.12f, 0.13f, 0.13f), 0.6f, 0.45f);
            instLocker = Mat("InstLocker", new Color(0.32f, 0.38f, 0.36f), 0.5f, 0.3f);
            instHousing = Mat("InstHousing", new Color(0.7f, 0.7f, 0.66f), 0.3f, 0.3f);
            instTubeDead = Mat("InstTubeDead", new Color(0.42f, 0.42f, 0.4f), 0f, 0.6f);
            instTubeOn = EmissiveMat("InstTubeOn", new Color(0.9f, 0.95f, 0.95f), new Color(0.85f, 0.95f, 1f) * 2.2f);
            instTubeFlicker = EmissiveMat("InstTubeFlicker", new Color(0.9f, 0.95f, 0.95f), new Color(0.85f, 0.95f, 1f) * 2.2f);
            instBeige = Mat("InstBeige", new Color(0.66f, 0.62f, 0.52f), 0f, 0.3f);
            instCRT = EmissiveMat("InstCRTScreen", new Color(0.04f, 0.06f, 0.05f), new Color(0.25f, 0.4f, 0.3f));
            instCCTV = EmissiveMat("InstCCTVScreen", new Color(0.03f, 0.04f, 0.05f), new Color(0.12f, 0.15f, 0.17f));
            instPaper = Mat("InstPaper", new Color(0.5f, 0.49f, 0.45f), 0f, 0.04f);   // matte, dimmer: paper, not a lit card
            instCab = Mat("InstCabinet", new Color(0.4f, 0.43f, 0.38f), 0.4f, 0.3f);
            instRaised = Mat("InstRaisedFloor", new Color(0.33f, 0.34f, 0.36f), 0.1f, 0.3f);
            instRack = Mat("InstRackBody", new Color(0.06f, 0.065f, 0.075f), 0.5f, 0.45f);
            instLED = EmissiveMat("InstLEDBlue", new Color(0.02f, 0.05f, 0.12f), new Color(0.15f, 0.45f, 1.6f) * 3f);
            instLEDAmber = EmissiveMat("InstLEDAmber", new Color(0.1f, 0.05f, 0f), new Color(1.2f, 0.5f, 0.05f));
            instBlueLamp = EmissiveMat("InstBlueLamp", new Color(0.2f, 0.3f, 0.5f), new Color(0.3f, 0.5f, 1.3f));
            instCableBlack = Mat("InstCableBlack", new Color(0.03f, 0.03f, 0.03f), 0f, 0.3f);
            instCableGrey = Mat("InstCableGrey", new Color(0.2f, 0.21f, 0.22f), 0f, 0.3f);
            instCableRed = Mat("InstCableRed", new Color(0.35f, 0.06f, 0.04f), 0f, 0.3f);
            instYellow = Mat("InstHazardYellow", new Color(0.6f, 0.48f, 0.08f), 0.2f, 0.3f);
            instRoller = Mat("InstRoller", new Color(0.5f, 0.5f, 0.5f), 0.8f, 0.5f);
            instCardboard = Mat("InstCardboard", new Color(0.48f, 0.36f, 0.22f), 0f, 0.1f);
            instRackOrange = Mat("InstRackOrange", new Color(0.55f, 0.25f, 0.06f), 0.3f, 0.3f);
            instRobot = Mat("InstRobotShell", new Color(0.55f, 0.56f, 0.55f), 0.6f, 0.45f);
            instBulbOn = EmissiveMat("InstBulbWarm", new Color(1f, 0.8f, 0.55f), new Color(1f, 0.55f, 0.2f) * 2.5f);
            instBulbFlicker = EmissiveMat("InstBulbFlicker", new Color(1f, 0.8f, 0.55f), new Color(1f, 0.55f, 0.2f) * 2.5f);
            instBulbDead = Mat("InstBulbDead", new Color(0.3f, 0.28f, 0.25f), 0f, 0.8f);
            instPipe = Mat("InstPipe", new Color(0.3f, 0.32f, 0.3f), 0.6f, 0.45f);
            instRust = Mat("InstPipeRust", new Color(0.35f, 0.18f, 0.1f), 0.3f, 0.15f);
            instPanel = Mat("InstPanelGrey", new Color(0.38f, 0.4f, 0.38f), 0.5f, 0.3f);
            instRed = Mat("InstRedPaint", new Color(0.5f, 0.07f, 0.05f), 0f, 0.3f);
            instExitGreen = EmissiveMat("InstExitSign", new Color(0.05f, 0.3f, 0.1f), new Color(0.1f, 1.2f, 0.3f));
            instNightGlass = EmissiveMat("InstNightGlass", new Color(0.02f, 0.03f, 0.05f), new Color(0.015f, 0.025f, 0.05f));
            instRadiator = Mat("InstRadiator", new Color(0.6f, 0.6f, 0.56f), 0.3f, 0.3f);
            instHighBayOn = EmissiveMat("InstHighBayOn", new Color(0.9f, 0.95f, 0.9f), new Color(0.8f, 0.95f, 0.9f) * 2.5f);
            instHighBayFlicker = EmissiveMat("InstHighBayFlicker", new Color(0.9f, 0.95f, 0.9f), new Color(0.8f, 0.95f, 0.9f) * 2.5f);
            instNestCore = EmissiveMat("InstNestGlow", new Color(0.05f, 0.1f, 0.25f), new Color(0.2f, 0.5f, 1.8f) * 2.5f);
            instFuseBody = Mat("InstFuseBody", new Color(0.85f, 0.82f, 0.72f), 0f, 0.6f);
            instFuseCap = Mat("InstFuseCap", new Color(0.75f, 0.7f, 0.5f), 0.9f, 0.7f);
            instSodium = EmissiveMat("InstSodium", new Color(1f, 0.6f, 0.25f), new Color(1f, 0.5f, 0.15f) * 2f);
        }

        // ---------------------------------------------------------------- small helpers
        static float InstR(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        static Transform InstG(string name, Transform p, Vector3 pos, float yaw)
        {
            var t = Group(name, p).transform; t.localPosition = pos; t.localEulerAngles = new Vector3(0, yaw, 0); return t;
        }

        static Light InstLight(string name, Transform p, Vector3 pos, Color c, float intensity, float range, bool shadow = false)
        {
            if (instLights >= InstLightCap) return null;
            var sh = LightShadows.None;
            if (shadow && instShadows < 4) { sh = LightShadows.Soft; instShadows++; }
            instLights++;
            // ceiling fixtures light the room below: a wide downward cone (walls and floor), not a sphere into the ceiling
            bool ceiling = name.Contains("Tube") || name.Contains("Bulb") || name.Contains("HighBay") || name.StartsWith("FlickerLight") || name.Contains("Server") || name.Contains("Nest") || name.Contains("Breaker");
            if (!ceiling) return MakeLight(name, p, LightType.Point, pos, c, intensity, Mathf.Min(range, 14f), sh);
            var l = MakeLight(name, p, LightType.Spot, pos - Vector3.up * 0.06f, c, intensity * 1.6f, Mathf.Min(range * 1.35f, 16f), sh);
            l.spotAngle = 150f; l.innerSpotAngle = 70f;
            l.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            return l;
        }

        static void InstFloor(string name, Transform p, float x0, float z0, float x1, float z1, float y, Material m, float tile)
        {
            int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / tile - 0.001f)), nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / tile - 0.001f));
            float dx = (x1 - x0) / nx, dz = (z1 - z0) / nz;
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                    Box(name + "_" + ix + "_" + iz, p, new Vector3(x0 + dx * (ix + 0.5f), y - 0.05f, z0 + dz * (iz + 0.5f)), new Vector3(dx, 0.1f, dz), m);
        }

        /// floor + ceiling ("Ceil_" + name) for a rectangle, recorded for the NBPLAN map; walls are added separately
        static Transform InstRoom(Transform parent, string name, float x0, float z0, float x1, float z1, float y0, float h, Material floor, Material ceil, float tile = 8f)
        {
            var g = Group(name, parent).transform;
            InstFloor(name + "Floor", g, x0, z0, x1, z1, y0, floor, tile);
            if (ceil != null)
                Box("Ceil_" + name, g, new Vector3((x0 + x1) * 0.5f, y0 + h + 0.05f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.1f, z1 - z0), ceil);
            instZones.Add((name, x0, z0, x1, z1));
            return g;
        }

        static GameObject InstSeg(string name, Transform p, bool alongX, float c, float a, float b, float yb, float yt, Material m)
        {
            float mid = (a + b) * 0.5f, len = b - a, ym = (yb + yt) * 0.5f, hh = yt - yb;
            return alongX ? Box(name, p, new Vector3(mid, ym, c), new Vector3(len, hh, 0.2f), m)
                          : Box(name, p, new Vector3(c, ym, mid), new Vector3(0.2f, hh, len), m);
        }

        /// solid wall piece s..e, split into ≤6 m chunks (keeps texel density), green oil-paint dado below 1.4 m
        static void InstSolid(string name, Transform p, bool alongX, float c, float s, float e, float y0, float h, Material lo, Material hi)
        {
            if (e - s < 0.01f) return;
            int n = Mathf.Max(1, Mathf.CeilToInt((e - s) / 6f - 0.001f)); float d = (e - s) / n;
            float band = Mathf.Min(1.4f, h);
            for (int i = 0; i < n; i++)
            {
                float a = s + d * i, b = a + d;
                InstSeg(name + "_lo" + i, p, alongX, c, a, b, y0, y0 + band, lo);
                // every other long segment carries a poster on one face, with a few papers on the floor under it
                if (d > 3.5f && h <= 3.6f && ((instPosterN++) % 3 == 0) && !name.StartsWith("AH") && !name.StartsWith("SH"))
                {
                    if (instPoster == null) instPoster = Mat("InstPoster", new Color(0.68f, 0.62f, 0.5f), 0f, 0.12f);
                    float sd = (instPosterN % 2 == 0) ? 1f : -1f;
                    Vector3 nrm = alongX ? new Vector3(0, 0, sd) : new Vector3(sd, 0, 0);
                    float mid = (a + b) * 0.5f;
                    Vector3 at = (alongX ? new Vector3(mid, y0 + 1.55f, c) : new Vector3(c, y0 + 1.55f, mid)) + nrm * 0.104f;
                    // a printed, worn poster: one baked texture (Tools/signs/make_signs.py), 4 mm off the wall, slight tilt
                    InstSign(p, name + "_Poster" + i, at, nrm, "NB_Sign_" + InstPosters[instPosterN % InstPosters.Length], new Vector2(0.42f, 0.578f), ((instPosterN * 37) % 5 - 2) * 0.8f);
                }
                if (h > band) InstSeg(name + "_hi" + i, p, alongX, c, a, b, y0 + band, y0 + h, hi);
            }
        }

        /// A 0.2 m wall centred on the line (x or z = c) from a0 to a1 (extended 0.1 m at each end to close corners), with openings.
        static void InstWall(string name, Transform p, bool alongX, float c, float a0, float a1, float y0, float h, Material lo, Material hi, params InstGap[] gaps)
        {
            var list = new List<InstGap>(gaps); list.Sort((u, v) => u.a.CompareTo(v.a));
            // ends reach 2 mm short of the crossing wall's face: at 0.1 the end cap lay exactly in that face and flickered
            float s = a0 - 0.098f; int k = 0;
            foreach (var g in list)
            {
                InstSolid(name + "_" + k, p, alongX, c, s, g.a, y0, h, lo, hi);
                if (g.h < h - 0.01f)
                {
                    InstSeg(name + "_Lintel" + k, p, alongX, c, g.a, g.b, y0 + g.h, y0 + h, hi);
                    if (g.h <= 2.6f) InstFrame(name + "_Frame" + k, p, alongX, c, g, y0);
                }
                if (g.leaf != 0) InstLeaf(name + "_Door" + k, p, alongX, c, g, y0);
                s = g.b; k++;
            }
            InstSolid(name + "_" + k, p, alongX, c, s, a1 + 0.098f, y0, h, lo, hi);
        }
        static void InstWX(string n, Transform p, float z, float x0, float x1, float y0, float h, Material lo, Material hi, params InstGap[] g) => InstWall(n, p, true, z, x0, x1, y0, h, lo, hi, g);
        static void InstWZ(string n, Transform p, float x, float z0, float z1, float y0, float h, Material lo, Material hi, params InstGap[] g) => InstWall(n, p, false, x, z0, z1, y0, h, lo, hi, g);

        // ---------- signage: room plates, posters, paper debris (review item 7: corridors must not read empty) ----------
        static Material instInk, instPlate, instPoster;
        static int instRoomNo = 100;
        static Font InstFont() => AssetDatabase.LoadAssetAtPath<Font>("Assets/NightBuild/Resources/NBMono.ttf");
        /// Lit text (reacts to the torch, not glowing in the dark): the font atlas used as an alpha-clipped Lit base map.
        static Material InkMat(Font f, Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "InstInk" };
            m.SetTexture("_BaseMap", f.material.mainTexture); m.SetColor("_BaseColor", c);
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Smoothness", 0.1f);
            return m;
        }
        static void InstLabel(Transform p, string name, Vector3 pos, Vector3 normal, string text, float charSize, Vector2 plate, Material plateMat, Color ink)
        {
            var f = InstFont(); if (f == null) return;
            var root = new GameObject(name).transform; root.SetParent(p, false);
            root.position = pos + normal * 0.006f; root.rotation = Quaternion.LookRotation(-normal, Vector3.up);
            if (plate.x > 0f) Box("Plate", root, new Vector3(0, 0, 0.004f), new Vector3(plate.x, plate.y, 0.008f), plateMat, false, false);
            var tg = new GameObject("Text"); tg.transform.SetParent(root, false); tg.transform.localPosition = new Vector3(0, 0, -0.002f);
            var tm = tg.AddComponent<TextMesh>(); tm.font = f; tm.text = text; tm.fontSize = 64; tm.characterSize = charSize; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = Color.white;
            if (instInk == null) instInk = InkMat(f, ink);
            var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = ink == Color.black ? instInk : InkMat(f, ink); mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        // Uzbek: Cyrillic on the Soviet-era posters, Latin on the 2040s notes; "smoke" appears once in the cycle
        static readonly string[] InstPosters = { "tb", "dept", "night", "pass", "plan", "volt", "route", "keep", "save", "smoke" };
        static readonly Dictionary<string, Material> signMats = new Dictionary<string, Material>();
        static Material SignMat(string tex)
        {
            if (signMats.TryGetValue(tex, out var m)) return m;
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/NightBuild/Textures/Signs/" + tex + ".png");
            if (t == null) { Debug.LogWarning("NBINST missing sign texture " + tex); return null; }
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = tex };
            m.SetTexture("_BaseMap", t); m.SetColor("_BaseColor", new Color(0.82f, 0.8f, 0.76f)); m.SetFloat("_Smoothness", 0.08f); m.SetFloat("_Metallic", 0f);
            m = SaveMat(m, tex); signMats[tex] = m; return m;
        }
        /// A sign as one textured card (the text is printed IN the texture, never a floating TextMesh), lifted off the wall.
        static void InstSign(Transform p, string name, Vector3 pos, Vector3 normal, string tex, Vector2 size, float tilt)
        {
            var m = SignMat(tex); if (m == null) return;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = name; q.transform.SetParent(p, false);
            // flush on the actual wall face (no gap, no yaw off the plaster), at most a 2 deg hand-hung roll
            Physics.SyncTransforms();
            Vector3 n = normal; n.y = 0f; n = n.sqrMagnitude > 1e-4f ? n.normalized : Vector3.forward;
            if (Physics.Raycast(pos + n * 0.35f, -n, out var hit, 0.8f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.2f)
            { n = hit.normal; n.y = 0f; n.Normalize(); pos = hit.point + n * 0.003f; }
            tilt = Mathf.Clamp(tilt, -2f, 2f);
            q.transform.position = pos; q.transform.rotation = Quaternion.LookRotation(-n, Vector3.up) * Quaternion.Euler(0, 0, tilt);
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            var mr = q.GetComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            q.isStatic = true;
        }
        static int instPosterN;

        /// wooden door frame: jambs tucked into the wall ends (opening stays full width), header over the top
        static void InstFrame(string name, Transform p, bool alongX, float c, InstGap g, float y0)
        {
            Vector3 S(float len, float hh) => alongX ? new Vector3(len, hh, 0.28f) : new Vector3(0.28f, hh, len);
            Vector3 P(float a, float y) => alongX ? new Vector3(a, y, c) : new Vector3(c, y, a);
            // 4 mm proud of every wall face it touches (jamb faces vs the wall ends, header bottom vs the lintel bottom were coplanar: flicker)
            Box(name + "_J0", p, P(g.a - 0.036f, y0 + g.h * 0.5f - 0.002f), S(0.08f, g.h - 0.004f), instWood, false);
            Box(name + "_J1", p, P(g.b + 0.036f, y0 + g.h * 0.5f - 0.002f), S(0.08f, g.h - 0.004f), instWood, false);
            Box(name + "_H", p, P((g.a + g.b) * 0.5f, y0 + g.h + 0.036f), S(g.b - g.a + 0.16f, 0.08f), instWood, false);
            // a room plate beside the door, both faces of the wall (Soviet enamel plate: diegetic Russian)
            if (instPlate == null) { instPlate = Mat("InstPlate", new Color(0.72f, 0.7f, 0.62f), 0.1f, 0.45f); }
            string no = (y0 < -2f ? "П-" : "") + (++instRoomNo);
            foreach (float sd in new[] { -1f, 1f })
            {
                Vector3 nrm = alongX ? new Vector3(0, 0, sd) : new Vector3(sd, 0, 0);
                Vector3 at = P(g.a - 0.32f, y0 + 1.62f) + nrm * 0.104f;
                InstSign(p, name + "_RoomPlate", at, nrm, "NB_Plate_" + no.Replace("-", "_"), new Vector2(0.2f, 0.11f), 0f);
            }
        }

        /// door leaf swung fully open, lying flat against the wall beyond the opening's far end (no collider: never blocks nav)
        static void InstLeaf(string name, Transform p, bool alongX, float c, InstGap g, float y0)
        {
            float w = g.b - g.a - 0.06f, hh = g.h - 0.05f, off = c + g.leaf * 0.135f, mid = g.b + 0.03f + w * 0.5f, y = y0 + hh * 0.5f + 0.01f;
            Vector3 pos = alongX ? new Vector3(mid, y, off) : new Vector3(off, y, mid);
            Vector3 size = alongX ? new Vector3(w, hh, 0.045f) : new Vector3(0.045f, hh, w);
            Box(name, p, pos, size, instDoorWood, false);
        }

        /// ceiling tube fixture: state 0 dead, 1 on, 2 flickering ("FlickerLight_N" light with the tube as its child)
        static void InstTube(Transform p, Vector3 pos, bool alongX, int state)
        {
            if (state > 0 && instLights >= InstLightCap) state = 0;
            int n = ++instTubeN;
            Vector3 hs = alongX ? new Vector3(1.3f, 0.06f, 0.22f) : new Vector3(0.22f, 0.06f, 1.3f);
            Vector3 ts = alongX ? new Vector3(1.2f, 0.04f, 0.07f) : new Vector3(0.07f, 0.04f, 1.2f);
            Box("TubeHousing_" + n, p, pos + Vector3.up * 0.03f, hs, instHousing, false);
            if (state == 0) { Box("TubeDead_" + n, p, pos - Vector3.up * 0.02f, ts, instTubeDead, false); return; }
            if (state == 2)
            {
                var l = InstLight("FlickerLight_" + (++instFlick), p, pos - Vector3.up * 0.12f, InstTubeCol, 3.0f, 5.5f);
                Box("Tube", l.transform, new Vector3(0, 0.1f, 0), ts, instTubeFlicker, false, false);
            }
            else
            {
                Box("Tube_" + n, p, pos - Vector3.up * 0.02f, ts, instTubeOn, false);
                InstLight("TubeLight_" + n, p, pos - Vector3.up * 0.12f, InstTubeCol, 3.2f, 5.5f);
            }
        }

        static void InstTubeLine(Transform p, Vector3 a, Vector3 b, float spacing, string pattern)
        {
            bool ax = Mathf.Abs(b.x - a.x) >= Mathf.Abs(b.z - a.z);
            int cnt = Mathf.Max(1, Mathf.FloorToInt(Vector3.Distance(a, b) / spacing) + 1);
            for (int i = 0; i < cnt; i++)
            {
                float t = cnt == 1 ? 0.5f : i / (float)(cnt - 1);
                InstTube(p, Vector3.Lerp(a, b, t), ax, pattern[i % pattern.Length] - '0');
            }
        }

        /// caged warm bulb (basement / stairwell)
        static void InstBulb(Transform p, Vector3 pos, int state)
        {
            if (state > 0 && instLights >= InstLightCap) state = 0;
            int n = ++instTubeN;
            Prim(PrimitiveType.Cylinder, "BulbBase_" + n, p, pos + Vector3.up * 0.1f, new Vector3(0.08f, 0.03f, 0.08f), instDarkMetal, default, false);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * 0.5f;
                Box("BulbCage_" + n, p, pos + new Vector3(Mathf.Cos(a) * 0.07f, 0f, Mathf.Sin(a) * 0.07f), new Vector3(0.008f, 0.18f, 0.008f), instDarkMetal, false);
            }
            Box("BulbCageRing_" + n, p, pos - Vector3.up * 0.09f, new Vector3(0.15f, 0.008f, 0.15f), instDarkMetal, false);
            if (state == 2)
            {
                var l = InstLight("FlickerLight_" + (++instFlick), p, pos, InstWarm, 2.6f, 4.5f);
                Prim(PrimitiveType.Sphere, "Bulb", l.transform, Vector3.zero, Vector3.one * 0.1f, instBulbFlicker, default, false, false);
            }
            else
            {
                Prim(PrimitiveType.Sphere, "Bulb_" + n, p, pos, Vector3.one * 0.1f, state == 1 ? instBulbOn : instBulbDead, default, false);
                if (state == 1) InstLight("BulbLight_" + n, p, pos - Vector3.up * 0.08f, InstWarm, 2.8f, 4.5f);
            }
        }

        /// assembly-hall high-bay lamp hanging from the 8 m ceiling: big dim pool
        static void InstHighBay(Transform p, float x, float z, int state, bool shadow)
        {
            if (state > 0 && instLights >= InstLightCap) state = 0;
            var col = new Color(0.85f, 0.92f, 0.88f);
            Rod("HighBayRod", p, new Vector3(x, 8f, z), new Vector3(x, 7.28f, z), 0.015f, instDarkMetal);
            Prim(PrimitiveType.Cylinder, "HighBayShade", p, new Vector3(x, 7.22f, z), new Vector3(0.75f, 0.06f, 0.75f), instDarkMetal, default, false);
            var ds = new Vector3(0.55f, 0.01f, 0.55f);
            if (state == 2)
            {
                var l = InstLight("FlickerLight_" + (++instFlick), p, new Vector3(x, 6.7f, z), col, 22f, 13f, shadow);
                Prim(PrimitiveType.Cylinder, "Lamp", l.transform, new Vector3(0, 0.45f, 0), ds, instHighBayFlicker, default, false, false);
            }
            else
            {
                Prim(PrimitiveType.Cylinder, "HighBayLamp", p, new Vector3(x, 7.15f, z), ds, state == 1 ? instHighBayOn : instTubeDead, default, false);
                if (state == 1) InstLight("HighBayLight", p, new Vector3(x, 6.7f, z), col, 26f, 13f, shadow);
            }
        }

        /// tall metal locker; front = local +z; pos = floor centre (back face 0.25 m behind pos)
        static void InstLocker(Transform p, Vector3 pos, float yaw)
        {
            var t = InstG("HideLocker_" + (++instLockers), p, pos, yaw);
            var m = instLocker;
            if (FacLocker(t))   // real steel locker (NBFacility.cs)
            {
                Group("Inside", t).transform.localPosition = new Vector3(0, 1.55f, 0);
                Group("Front", t).transform.localPosition = new Vector3(0, 0, 0.8f);
                return;
            }
            Box("Back", t, new Vector3(0, 0.95f, -0.23f), new Vector3(0.6f, 1.9f, 0.04f), m);
            Box("SideL", t, new Vector3(-0.28f, 0.95f, 0), new Vector3(0.04f, 1.9f, 0.5f), m);
            Box("SideR", t, new Vector3(0.28f, 0.95f, 0), new Vector3(0.04f, 1.9f, 0.5f), m);
            Box("Top", t, new Vector3(0, 1.88f, 0), new Vector3(0.6f, 0.04f, 0.5f), m);
            Box("Bottom", t, new Vector3(0, 0.03f, 0), new Vector3(0.6f, 0.06f, 0.5f), m);
            Box("Door", t, new Vector3(0, 0.96f, 0.235f), new Vector3(0.56f, 1.8f, 0.03f), m);
            for (int i = 0; i < 4; i++) Box("Vent" + i, t, new Vector3(0, 1.55f + i * 0.05f, 0.252f), new Vector3(0.3f, 0.015f, 0.005f), instDarkMetal, false);
            Box("Handle", t, new Vector3(0.2f, 1.05f, 0.26f), new Vector3(0.02f, 0.12f, 0.03f), instDarkMetal, false);
            Group("Inside", t).transform.localPosition = new Vector3(0, 1.55f, 0);
            Group("Front", t).transform.localPosition = new Vector3(0, 0, 0.8f);
        }

        /// Puts a real CC0 model in place of a primitive group: the boxes keep their colliders (navmesh, hiding) but stop rendering.
        static GameObject InstModel(Transform group, string slug, Vector3 localPos, float yaw, float height, float width = 0f)
        {
            var m = NBPolyHaven.Place(slug, group, localPos, yaw, height, width, slug);
            if (m == null) return null;
            foreach (var mr in group.GetComponentsInChildren<MeshRenderer>(true))
                if (!mr.transform.IsChildOf(m.transform) && mr.GetComponentInParent<TextMesh>() == null) mr.enabled = false;
            instModels++;
            return m;
        }
        static int instModels;

        static void InstPatrol(Transform p, float x, float y, float z) => Group("PatrolPoint_" + (++instPatrol), p).transform.localPosition = new Vector3(x, y, z);
        static void InstCheckpoint(Transform p, Vector3 pos, float yaw) => InstG("Checkpoint_" + (++instCheckpoints), p, pos, yaw);

        /// desk (top surface 0.75 m, open knee space to crouch under); user side = local +z
        static Transform InstDesk(Transform p, Vector3 pos, float yaw)
        {
            var t = InstG("HideDesk_" + (++instDesks), p, pos, yaw);
            Box("Top", t, new Vector3(0, 0.73f, 0), new Vector3(1.4f, 0.04f, 0.7f), instWood);
            for (int i = 0; i < 4; i++)
                Box("Leg" + i, t, new Vector3(i % 2 == 0 ? -0.65f : 0.65f, 0.355f, i < 2 ? -0.3f : 0.3f), new Vector3(0.05f, 0.71f, 0.05f), instDarkWood);
            Box("Drawer", t, new Vector3(0.45f, 0.64f, 0), new Vector3(0.4f, 0.14f, 0.6f), instWood, false);
            Group("Under", t).transform.localPosition = new Vector3(0, 0.35f, 0);
            InstModel(t, "metal_office_desk", Vector3.zero, 0f, 0.75f);
            return t;
        }

        static void InstChair(Transform p, Vector3 pos, float yaw)
        {
            var t = InstG("Chair", p, pos, yaw);
            Box("Seat", t, new Vector3(0, 0.45f, 0), new Vector3(0.44f, 0.04f, 0.42f), instWood);
            Box("Back", t, new Vector3(0, 0.75f, -0.2f), new Vector3(0.42f, 0.5f, 0.03f), instWood, false);
            for (int i = 0; i < 4; i++)
                Box("Leg" + i, t, new Vector3(i % 2 == 0 ? -0.19f : 0.19f, 0.215f, i < 2 ? -0.18f : 0.18f), new Vector3(0.03f, 0.43f, 0.03f), instDarkMetal, false);
            InstModel(t, "SchoolChair_01", Vector3.zero, 180f, 0.95f);
        }

        /// old CRT monitor + keyboard; pos = base on the surface, screen faces local +z
        static void InstCRTMonitor(Transform p, Vector3 pos, float yaw)
        {
            var t = InstG("CRT", p, pos, yaw);
            Box("Body", t, new Vector3(0, 0.19f, -0.06f), new Vector3(0.4f, 0.36f, 0.4f), instBeige);
            Box("Back", t, new Vector3(0, 0.17f, -0.31f), new Vector3(0.28f, 0.26f, 0.1f), instBeige, false);
            Box("Screen", t, new Vector3(0, 0.2f, 0.145f), new Vector3(0.3f, 0.24f, 0.01f), instCRT, false);
            Box("Keyboard", t, new Vector3(0, 0.015f, 0.28f), new Vector3(0.42f, 0.03f, 0.14f), instBeige, false);
            if (InstModel(t, "television_02", new Vector3(0, 0, -0.05f), 0f, 0.4f) != null)
            {
                // the model's own screen is dark glass: keep a faint phosphor glow and the keyboard visible
                foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true)) if (mr.name == "Keyboard") mr.enabled = true;
            }
        }

        static void InstCabinet(Transform p, Vector3 pos, float yaw)
        {
            var t = InstG("FilingCabinet", p, pos, yaw);
            Box("Body", t, new Vector3(0, 0.65f, 0), new Vector3(0.45f, 1.3f, 0.6f), instCab);
            for (int i = 0; i < 4; i++)
            {
                Box("Drawer" + i, t, new Vector3(0, 0.18f + i * 0.31f, 0.302f), new Vector3(0.4f, 0.27f, 0.01f), instMetal, false);
                Box("Pull" + i, t, new Vector3(0, 0.25f + i * 0.31f, 0.315f), new Vector3(0.12f, 0.02f, 0.02f), instDarkMetal, false);
            }
            InstModel(t, "drawer_cabinet", Vector3.zero, 0f, 1.3f);
        }

        static void InstPapers(Transform p, Vector3 c, float r, int n, System.Random rnd)
        {
            for (int i = 0; i < n; i++)
                Box("Paper", p, c + new Vector3(InstR(rnd, -r, r), 0.002f + i * 0.001f, InstR(rnd, -r, r)), new Vector3(0.21f, 0.002f, 0.297f),
                    instPaper, false, true, new Vector3(0, InstR(rnd, 0f, 360f), 0));
        }

        /// fake night window + sill + radiator on a wall whose free face is at z = zf, looking toward -z
        static void InstWindowN(Transform p, float x, float zf)
        {
            if (FacWindowN(p, x, zf)) return;   // real window model in a cut opening (NBFacility.cs); boxes below are the fallback
            Box("WinGlass", p, new Vector3(x, 1.8f, zf - 0.01f), new Vector3(1.5f, 1.3f, 0.02f), instNightGlass, false);
            Box("WinFrameT", p, new Vector3(x, 2.47f, zf - 0.04f), new Vector3(1.62f, 0.06f, 0.06f), instWood, false);
            Box("WinFrameB", p, new Vector3(x, 1.13f, zf - 0.04f), new Vector3(1.62f, 0.06f, 0.06f), instWood, false);
            Box("WinFrameL", p, new Vector3(x - 0.78f, 1.8f, zf - 0.04f), new Vector3(0.06f, 1.4f, 0.06f), instWood, false);
            Box("WinFrameR", p, new Vector3(x + 0.78f, 1.8f, zf - 0.04f), new Vector3(0.06f, 1.4f, 0.06f), instWood, false);
            Box("WinFrameM", p, new Vector3(x, 1.8f, zf - 0.04f), new Vector3(0.05f, 1.3f, 0.05f), instWood, false);
            Box("WinTransom", p, new Vector3(x, 2.05f, zf - 0.04f), new Vector3(1.5f, 0.04f, 0.05f), instWood, false);
            Box("WinSill", p, new Vector3(x, 1.08f, zf - 0.1f), new Vector3(1.75f, 0.04f, 0.2f), instHousing, false);
            for (int i = 0; i < 10; i++)
                Box("RadFin", p, new Vector3(x - 0.45f + i * 0.1f, 0.5f, zf - 0.12f), new Vector3(0.06f, 0.6f, 0.1f), instRadiator, false);
            Box("RadPipe", p, new Vector3(x, 0.83f, zf - 0.12f), new Vector3(1.2f, 0.04f, 0.04f), instRadiator, false);
        }

        static void InstFuse(Transform p, int n, Vector3 pos)
        {
            var t = Group("FusePickup_" + n, p).transform; t.localPosition = pos;
            var m = Group("FuseModel", t).transform;
            var rot = new Vector3(0, 0, 90);   // lying on its side, axis along x
            Prim(PrimitiveType.Cylinder, "Body", m, Vector3.zero, new Vector3(0.03f, 0.04f, 0.03f), instFuseBody, rot, false, false);
            Prim(PrimitiveType.Cylinder, "CapA", m, new Vector3(0.036f, 0, 0), new Vector3(0.034f, 0.006f, 0.034f), instFuseCap, rot, false, false);
            Prim(PrimitiveType.Cylinder, "CapB", m, new Vector3(-0.036f, 0, 0), new Vector3(0.034f, 0.006f, 0.034f), instFuseCap, rot, false, false);
        }

        static void InstCam(Transform p, int n, Vector3 pos, Vector3 target)
        {
            var q = Quaternion.LookRotation(target - pos);
            var cam = Group("CCTVCam_" + n, p).transform; cam.localPosition = pos; cam.localRotation = q;
            var h = Group("CCTVHousing_" + n, p).transform; h.localPosition = pos; h.localRotation = q;   // sibling, sits behind the camera point
            Box("Body", h, new Vector3(0, 0, -0.135f), new Vector3(0.12f, 0.1f, 0.19f), instBeige, false);   // short enough not to sink into the wall behind
            Box("Lens", h, new Vector3(0, 0, -0.025f), new Vector3(0.06f, 0.06f, 0.03f), instDarkMetal, false);
        }

        static void InstConveyor(Transform p, string name, float x0, float x1, float z)
        {
            if (FacConveyor(p, name, x0, x1, z)) return;   // real belt conveyor (NBFacility.cs)
            var t = Group(name, p).transform;
            float len = x1 - x0, cx = (x0 + x1) * 0.5f;
            Box("Body", t, new Vector3(cx, 0.55f, z), new Vector3(len, 0.5f, 0.9f), instDarkMetal);
            Box("RailN", t, new Vector3(cx, 0.9f, z + 0.48f), new Vector3(len, 0.2f, 0.06f), instYellow, false);
            Box("RailS", t, new Vector3(cx, 0.9f, z - 0.48f), new Vector3(len, 0.2f, 0.06f), instYellow, false);
            for (float x = x0 + 0.3f; x < x1 - 0.2f; x += 0.6f)
                Prim(PrimitiveType.Cylinder, "Roller", t, new Vector3(x, 0.86f, z), new Vector3(0.1f, 0.44f, 0.1f), instRoller, new Vector3(90, 0, 0), false);
            for (float x = x0 + 0.2f; x < x1; x += 2f)
                for (int s = -1; s <= 1; s += 2)
                    Box("Leg", t, new Vector3(x, 0.15f, z + s * 0.4f), new Vector3(0.08f, 0.3f, 0.08f), instDarkMetal, false);
        }

        /// pallet rack 4 m tall, 1 m deep along x; crates skip the spot near `avoid` (the fuse)
        static void InstRack(Transform p, string name, float x0, float x1, float zc, System.Random rnd, Vector3 avoid)
        {
            if (FacRack(p, name, x0, x1, zc, rnd, avoid)) return;   // real pallet rack with Poly Haven boxes (NBFacility.cs)
            var t = Group(name, p).transform;
            for (float x = x0; x <= x1 + 0.01f; x += 2f)
                for (int s = -1; s <= 1; s += 2)
                    Box("Upright", t, new Vector3(x, 2f, zc + s * 0.46f), new Vector3(0.08f, 4f, 0.08f), instRackOrange);
            float[] ys = { 0.15f, 1.3f, 2.45f, 3.6f };
            foreach (float y in ys)
            {
                Box("Shelf", t, new Vector3((x0 + x1) * 0.5f, y, zc), new Vector3(x1 - x0 + 0.08f, 0.04f, 1.0f), instMetal);
                for (float bx = x0 + 0.5f; bx < x1 - 0.4f; bx += InstR(rnd, 0.7f, 1.3f))
                {
                    if (rnd.NextDouble() < 0.25) continue;
                    if (Mathf.Abs(y + 0.02f - avoid.y) < 0.3f && Mathf.Abs(bx - avoid.x) < 0.9f && Mathf.Abs(zc - avoid.z) < 1f) continue;
                    float w = InstR(rnd, 0.4f, 0.7f), h = InstR(rnd, 0.25f, y > 3f ? 0.35f : 0.8f), d = InstR(rnd, 0.4f, 0.8f);
                    Box("Crate", t, new Vector3(bx, y + 0.02f + h * 0.5f, zc + InstR(rnd, -0.1f, 0.1f)), new Vector3(w, h, d), instCardboard,
                        true, true, new Vector3(0, InstR(rnd, -8f, 8f), 0));
                }
            }
        }

        /// decoy robot torso hanging on a chain from the 8 m ceiling
        static void InstTorso(Transform p, float x, float z, float yaw)
        {
            if (FacHangingFrame(p, x, z, yaw)) return;   // half-built UNIT-7 on a hoist (NBFacility.cs)
            var t = InstG("HangingTorso", p, new Vector3(x, 0, z), yaw);
            Rod("Chain", t, new Vector3(0, 8f, 0), new Vector3(0, 2.66f, 0), 0.012f, instDarkMetal);
            Prim(PrimitiveType.Sphere, "Head", t, new Vector3(0, 2.55f, 0), Vector3.one * 0.26f, instRobot, default, false);
            Box("Visor", t, new Vector3(0, 2.56f, 0.11f), new Vector3(0.16f, 0.04f, 0.06f), instDarkMetal, false);
            Box("Neck", t, new Vector3(0, 2.38f, 0), new Vector3(0.08f, 0.1f, 0.08f), instDarkMetal, false);
            Box("Torso", t, new Vector3(0, 2.05f, 0), new Vector3(0.5f, 0.6f, 0.28f), instRobot);
            Box("ArmL", t, new Vector3(-0.31f, 1.75f, 0), new Vector3(0.09f, 0.6f, 0.09f), instDarkMetal, false, true, new Vector3(0, 0, -4f));
            Box("ArmR", t, new Vector3(0.31f, 1.75f, 0), new Vector3(0.09f, 0.6f, 0.09f), instDarkMetal, false, true, new Vector3(0, 0, 4f));
            Box("Spine", t, new Vector3(0, 1.65f, 0), new Vector3(0.06f, 0.2f, 0.06f), instDarkMetal, false);
        }

        // ================================================================= the institute
        /// builds the institute, returns its root
        /// Bright practicals so every view has something bright (film p95 90-210) and pools with dark gaps:
        /// a working tube at each corridor end, moonlight through the high hall windows, emergency lamps on the stairs.
        static void InstPracticals(Transform root)
        {
            var g = Group("Practicals", root).transform;
            InstTube(g, new Vector3(53.3f, 2.85f, -1.95f), false, 1);    // main corridor, far east end
            InstTube(g, new Vector3(8.6f, 2.85f, 9.3f), false, 1);       // office corridor, west end
            InstTube(g, new Vector3(59.4f, 2.85f, 9.3f), false, 1);      // office corridor, east end
            InstTube(g, new Vector3(63.3f, 2.85f, -20f), false, 1);      // east corridor end
            // moonlight: tall windows high in the hall's east wall, cold shafts falling across the floor
            var moonGlass = EmissiveMat("InstMoonGlass", new Color(0.1f, 0.12f, 0.18f), new Color(0.35f, 0.45f, 0.75f) * 1.6f);
            foreach (float z in new[] { -9f, -15.5f, -22f, -27.5f })
            {
                Box("CeilMoonWindow", g, new Vector3(41.93f, 6.1f, z), new Vector3(0.04f, 2.2f, 1.6f), moonGlass, false);
                for (int k = 0; k < 3; k++) Box("CeilMoonMullion", g, new Vector3(41.9f, 5.2f + k * 0.9f, z), new Vector3(0.05f, 0.05f, 1.7f), instDarkMetal, false);
                var sp = MakeLight("MoonShaft", g, LightType.Spot, new Vector3(41.2f, 6.6f, z), new Color(0.55f, 0.65f, 0.95f), 45f, 18f, LightShadows.None);
                sp.spotAngle = 32f; sp.innerSpotAngle = 14f;
                sp.transform.rotation = Quaternion.LookRotation(new Vector3(-1f, -1.15f, 0.15f));
                instLights++;
            }
            // emergency lamps: small red-amber boxes, the only light on the stairs
            var emer = EmissiveMat("InstEmergency", new Color(0.4f, 0.08f, 0.04f), new Color(1.6f, 0.35f, 0.12f) * 2f);
            foreach (var p in new[] { new Vector3(11.9f, 2.4f, -22f), new Vector3(4.2f, -1.6f, -22f), new Vector3(1.2f, -1.6f, -30f) })
            {
                Box("EmergencyLamp", g, p, new Vector3(0.06f, 0.12f, 0.3f), emer, false);
                InstLight("EmergencyLight", g, p + new Vector3(p.x > 6f ? -0.3f : 0.3f, -0.1f, 0), new Color(1f, 0.32f, 0.15f), 2.2f, 4.5f);
            }
        }

        /// Real CC0 props around the institute (positions kept clear of doors and walkways).
        /// If a prop pokes into a wall (any big static collider) along x or z, slide it out so its back sits 3 mm off the face.
        static bool Unsink(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return false;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var own = new HashSet<Collider>(t.GetComponentsInChildren<Collider>());
            bool moved = false;
            foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                if (Vector3.Dot(d, -t.forward) < 0.7f) continue;   // only toward its back: the wall it hangs on / stands against
                Vector3 o = new Vector3(b.center.x, Mathf.Clamp(b.center.y, b.min.y + 0.05f, b.max.y - 0.05f), b.center.z) - d * (Vector3.Dot(b.extents, new Vector3(Mathf.Abs(d.x), 0, Mathf.Abs(d.z))) + 0.05f);   // from in front of it
                var hs = Physics.RaycastAll(o, d, 1.4f, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hs, (x, y) => x.distance.CompareTo(y.distance));
                foreach (var h in hs)
                {
                    if (own.Contains(h.collider)) continue;
                    var cs = h.collider.bounds.size; int big = (cs.x > 1.4f ? 1 : 0) + (cs.y > 1.4f ? 1 : 0) + (cs.z > 1.4f ? 1 : 0);
                    if (big < 2 || Vector3.Dot(h.normal, -d) < 0.9f) continue;

                    float plane = Vector3.Dot(h.point, d), far = Vector3.Dot(b.center, d) + Vector3.Dot(b.extents, new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z)));
                    float over = far - plane + 0.003f;
                    if (over > 0.004f && over < 0.6f) { t.position -= d * over; b.center -= d * over; moved = true; }
                    break;
                }
            }
            if (moved) Physics.SyncTransforms();
            return moved;
        }

        /// A Soviet OP-5 style extinguisher: red body, black valve and hose, on a wall bracket. No foreign text.
        static void InstExtinguisher(Transform p, Vector3 floorAt, float yaw)
        {
            var g = Group("Extinguisher", p).transform; g.position = floorAt; g.rotation = Quaternion.Euler(0, yaw, 0);
            var black = instDarkMetal;
            Prim(PrimitiveType.Cylinder, "Body", g, new Vector3(0, 0.62f, 0), new Vector3(0.15f, 0.22f, 0.15f), instRed, default, false);
            Prim(PrimitiveType.Sphere, "Dome", g, new Vector3(0, 0.84f, 0), new Vector3(0.15f, 0.06f, 0.15f), instRed, default, false);
            Prim(PrimitiveType.Cylinder, "Valve", g, new Vector3(0, 0.9f, 0), new Vector3(0.04f, 0.03f, 0.04f), black, default, false);
            Box("Handle", g, new Vector3(0, 0.935f, 0.02f), new Vector3(0.025f, 0.012f, 0.11f), black, false);
            Prim(PrimitiveType.Cylinder, "Hose", g, new Vector3(0.085f, 0.7f, 0), new Vector3(0.018f, 0.2f, 0.018f), black, default, false);
            Prim(PrimitiveType.Cylinder, "Nozzle", g, new Vector3(0.085f, 0.47f, 0), new Vector3(0.03f, 0.04f, 0.03f), black, default, false);
            Box("Band", g, new Vector3(0, 0.7f, -0.078f), new Vector3(0.12f, 0.02f, 0.004f), black, false);
            Box("Bracket", g, new Vector3(0, 0.7f, -0.09f), new Vector3(0.06f, 0.12f, 0.02f), black, false);
            var lab = Box("Label", g, new Vector3(0, 0.6f, 0.0752f), new Vector3(0.09f, 0.12f, 0.001f), Mat("InstExtLabel", new Color(0.62f, 0.58f, 0.48f), 0f, 0.1f), false);
        }

        /// Wall-mounted prop: find the wall it is meant to hang on (nearest face around it) and set its back 4 mm off it,
        /// whichever side of the model the pivot is on (the audit found boxes 4-9 cm inside the plaster).
        static void FlushToWall(GameObject m, float gap)
        {
            Physics.SyncTransforms();
            var rs = m.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return;
            var bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
            float best = 9f; Vector3 bestN = Vector3.zero, bestP = Vector3.zero;
            foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            {
                // cast from outside back toward the centre: finds the face even when the prop is already half inside the wall
                Vector3 o = bb.center - d * 1.0f;
                foreach (var h in Physics.RaycastAll(o, d, 1.6f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.transform.IsChildOf(m.transform) || Mathf.Abs(h.normal.y) > 0.2f || Vector3.Dot(h.normal, -d) < 0.9f) continue;
                    var sz = h.collider.bounds.size; if ((sz.x > 1.4f ? 1 : 0) + (sz.y > 1.4f ? 1 : 0) + (sz.z > 1.4f ? 1 : 0) < 2) continue;   // walls only
                    float dist = Mathf.Abs(Vector3.Dot(h.point - bb.center, h.normal));
                    if (dist < best) { best = dist; bestN = h.normal; bestP = h.point; }
                }
            }
            if (best > 0.6f) return;
            float ext = Mathf.Abs(Vector3.Dot(bb.extents, new Vector3(Mathf.Abs(bestN.x), Mathf.Abs(bestN.y), Mathf.Abs(bestN.z))));
            float want = ext + gap, now = Vector3.Dot(bb.center - bestP, bestN);
            m.transform.position += bestN * (want - now);
        }

        static void InstDressing(Transform root, System.Random rnd)
        {
            var g = Group("Dressing", root).transform;
            void P(string slug, Vector3 at, float yaw, float h, float w = 0f)
            {
                var m = NBPolyHaven.Place(slug, g, at, yaw, h, w);
                if (m == null) return;
                if (slug == "power_box_01")
                    foreach (var mr in m.GetComponentsInChildren<MeshRenderer>()) if (mr.name.Contains("door")) mr.transform.localRotation = Quaternion.identity;   // shut: its open door swung back into the wall
                if (slug == "wall_clock")
                {
                    // the three hands share one plane in the model: stack them 1.5 mm apart so they don't flicker
                    int k = 0;
                    foreach (var mr in m.GetComponentsInChildren<MeshRenderer>())
                        if (mr.name.Contains("hand")) mr.transform.position += m.transform.rotation * Vector3.forward * (-0.0015f * ++k) * (yaw == 180f ? 1f : 1f);
                }
                var b = NBPolyHaven.LocalBounds(m.transform, m);
                bool wall = slug.Contains("clock") || slug.Contains("alarm") || slug.Contains("extinguisher") || slug.Contains("power_box") || slug.Contains("gas_mask") || slug.Contains("caged");
                if (wall) FlushToWall(m, 0.004f);
                if (b.size.y > 0.5f && !wall)
                { var bc = m.AddComponent<BoxCollider>(); bc.center = b.center; bc.size = b.size; }   // floor props block the robot and the player
            }
            for (int i = 0; i < 8; i++)
            {
                float x0 = 10f + 4f * i;
                P("wooden_bookshelf_worn", new Vector3(x0 + 0.37f, 0, 13.87f), 90f, 1.85f);   // 1 cm off both walls
                P("wall_clock", new Vector3(x0 + 3f, 2.05f, 10.66f), 0f, 0.3f);
                if (i % 2 == 1) P("clipboard", new Vector3(x0 + 2.0f, 0.752f, 13.4f), InstR(rnd, -30, 30), 0f, 0.3f);
                if (i == 1 || i == 5) P("vintage_microscope", new Vector3(x0 + 1.9f, 0.752f, 13.75f), 160f, 0.38f);
                if (i == 5) P("bunsen_burner", new Vector3(x0 + 2.9f, 0.752f, 13.8f), 0f, 0.17f);
                if (i == 2 || i == 6) P("binder_notebook", new Vector3(x0 + 2.6f, 0.752f, 13.3f), InstR(rnd, -20, 20), 0f, 0.55f);
            }
            // corridors: clocks, alarms, extinguishers, power boxes
            foreach (float x in new[] { 14f, 30f, 46f }) { P("wall_clock", new Vector3(x, 2.1f, -0.7f), 180f, 0.32f); P("fire_alarm", new Vector3(x + 3f, 1.4f, -0.7f), 180f, 0.15f); }
            foreach (float x in new[] { 20f, 38f, 50f }) InstExtinguisher(g, new Vector3(x, 0f, -0.86f), 180f);
            foreach (float x in new[] { 12f, 28f, 52f }) P("power_box_01", new Vector3(x, 1.3f, -3.15f), 0f, 0.5f);
            P("utility_box_01", new Vector3(6f, 0f, -3.0f), 0f, 1.12f);
            // security post
            P("russian_food_cans_01", new Vector3(26.0f, 0.752f, 4.1f), 30f, 0.085f);
            P("old_gas_mask", new Vector3(22.15f, 1.0f, 6.5f), 90f, 0f, 0.3f);
            P("standing_chalkboard_01", new Vector3(23f, 0f, 1.0f), 45f, 1.5f);
            // archive
            foreach (float bx in new[] { 31.0f, 35.3f, 36.9f }) P("wooden_bookshelf_worn", new Vector3(bx, 0f, 7.6f), 180f, 2.0f);   // the door (x 33) stays clear
            P("old_military_crate", new Vector3(36.4f, 0f, 5.0f), 80f, 0f, 1.6f);
            var keys = Group("InstKeyRing", g).transform; keys.position = new Vector3(36.4f, 0.4f, 5.0f);   // snapped onto the crate at runtime
            var ringM = Mat("InstKeySteel", new Color(0.55f, 0.52f, 0.45f), 0.55f, 0.85f);
            for (int k = 0; k < 10; k++) { float a = k * 36f * Mathf.Deg2Rad; Box("Ring", keys, new Vector3(Mathf.Cos(a) * 0.035f, 0.004f, Mathf.Sin(a) * 0.035f), new Vector3(0.022f, 0.005f, 0.006f), ringM, false, false).transform.localRotation = Quaternion.Euler(0, -k * 36f + 90f, 0); }
            for (int k = 0; k < 4; k++) { var kk = Box("Key", keys, new Vector3(0.06f + k * 0.012f, 0.004f + k * 0.0025f, -0.03f + k * 0.02f), new Vector3(0.075f, 0.004f, 0.016f), ringM, false, false); kk.transform.localRotation = Quaternion.Euler(0, -25f + k * 18f, 0); }
            Box("Tag", keys, new Vector3(-0.07f, 0.004f, 0.01f), new Vector3(0.05f, 0.003f, 0.03f), instRed, false, false);
            // assembly hall: drums, crates, a hand truck, a chalkboard
            foreach (var p in new[] { new Vector3(13f, 0, -7.5f), new Vector3(13.7f, 0, -7.9f), new Vector3(13.2f, 0, -8.6f), new Vector3(40.8f, 0, -28.6f) }) P("Barrel_01", p, InstR(rnd, 0, 360), 0.88f);
            P("old_military_crate", new Vector3(40.4f, 0f, -7.2f), 90f, 0f, 1.8f);
            P("old_military_crate", new Vector3(40.4f, 0.3f, -7.2f), 84f, 0f, 1.8f);
            P("hand_truck", new Vector3(39.6f, 0f, -12.5f), -60f, 1.4f);
            P("standing_chalkboard_01", new Vector3(14f, 0f, -13f), 100f, 1.5f);
            // server hall / east corridor
            P("utility_box_01", new Vector3(55f, 0f, -8.7f), 0f, 1.12f);
            P("power_box_01", new Vector3(63.0f, 1.3f, -18.75f), 0f, 0.5f);
            // basement: pipes and valves along the tunnels, boxes at the breaker, drums by the pumps
            const float BY = -4f;
            foreach (float x in new[] { 6f, 12f, 24f, 30f }) P("modular_industrial_pipes_01", new Vector3(x, BY, -43.75f), 0f, 1.9f);
            foreach (float z in new[] { -38f, -33f, -26f }) P("modular_industrial_pipes_01", new Vector3(1.25f, BY, z), 90f, 1.9f);
            P("power_box_01", new Vector3(14.25f, BY + 1.2f, -32f), 90f, 0.5f);
            P("power_box_01", new Vector3(14.25f, BY + 1.2f, -38f), 90f, 0.5f);
            P("utility_box_01", new Vector3(21.6f, BY, -31f), -90f, 1.12f);
            P("Barrel_01", new Vector3(5f, BY, -37f), 20f, 0.88f);
            P("Barrel_01", new Vector3(5.7f, BY, -36.6f), 80f, 0.88f);
            P("caged_hanging_light", new Vector3(18f, BY + 2.3f, -35f), 0f, 0.6f);
            Debug.Log($"NBINST dressing models={g.childCount} replaced={instModels}");
        }

        static Transform BuildInstitute(Transform rt)
        {
            var old = rt.Find("Passage");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            instLights = instShadows = instLockers = instPatrol = instFlick = instTubeN = instCheckpoints = instDesks = 0;
            instZones = new List<(string n, float x0, float z0, float x1, float z1)>();
            InstMaterials();
            var root = Group("Institute", rt).transform;
            var rnd = new System.Random(1979);
            const float H = 3f, TY = 2.93f;   // corridor height, tube height
            Material D = instDado, W = instWallHi;

            // ---------- 1. main corridor: x 2.8..54, z -3.25..-0.65 ----------
            var mc = InstRoom(root, "MainCorridor", 2.8f, -3.25f, 54f, -0.65f, 0f, H, instTerrazzo, instCeil);
            // fills exactly the workshop wall thickness (x 2.5..2.8), top flush with both floors: no raised square in the doorway
            Box("DoorSill", mc, new Vector3(2.65f, -0.05f, -1.95f), new Vector3(0.3f, 0.1f, 1.0f), instWood);
            InstWZ("MC_W", mc, 2.8f, -3.25f, -0.65f, 0f, H, D, W, InstOpen(-2.45f, -1.45f, 2.2f));                   // matches the workshop doorway
            InstWX("MC_N", mc, -0.65f, 2.8f, 54f, 0f, H, D, W, InstOpen(8f, 10.6f), InstDoor(24.2f, 1), InstOpen(41.4f, 44f));
            InstWX("MC_S", mc, -3.25f, 2.8f, 54f, 0f, H, D, W, InstOpen(16f, 18.6f), InstOpen(36f, 38.6f));
            InstTubeLine(mc, new Vector3(4.6f, TY, -1.95f), new Vector3(52.6f, TY, -1.95f), 4f, "1020100120");
            foreach (float x in new[] { 12f, 28f, 46f })
            {
                Box("BenchSeat", mc, new Vector3(x, 0.45f, -2.92f), new Vector3(1.5f, 0.05f, 0.4f), instWood);
                Box("BenchLegs", mc, new Vector3(x, 0.21f, -2.92f), new Vector3(1.3f, 0.42f, 0.3f), instDarkMetal);
            }
            foreach (float x in new[] { 20f, 34f, 50f })
                if (!FacFireCabinet(mc, new Vector3(x, 0.9f, -0.75f), 0f))   // real fire-hose cabinet (NBFacility.cs)
                Box("HoseCabinet", mc, new Vector3(x, 1.3f, -0.85f), new Vector3(0.6f, 0.8f, 0.2f), instRed);
            Box("HonourBoard", mc, new Vector3(17f, 1.75f, -0.77f), new Vector3(1.8f, 1.1f, 0.04f), instRed, false);
            Box("HonourBoardFrame", mc, new Vector3(17f, 1.75f, -0.765f), new Vector3(1.9f, 1.2f, 0.03f), instWood, false);
            Prim(PrimitiveType.Cylinder, "WallClock", mc, new Vector3(27f, 2.4f, -0.77f), new Vector3(0.32f, 0.02f, 0.32f), instBeige, new Vector3(90, 0, 0), false);
            foreach (float x in new[] { 13f, 31f, 48f }) InstLocker(mc, new Vector3(x, 0, -1.0f), 180f);
            InstPapers(mc, new Vector3(21f, 0f, -2f), 0.8f, 5, rnd);
            InstCheckpoint(mc, new Vector3(4.5f, 0, -1.95f), 90f);

            // ---------- side links (loop 1: MC - WestLink - OfficeCorridor - EastLink) ----------
            var wl = InstRoom(root, "WestLink", 8f, -0.65f, 10.6f, 8f, 0f, H, instTerrazzo, instCeil);
            InstWZ("WL_W", wl, 8f, -0.65f, 10.6f, 0f, H, D, W);
            InstWZ("WL_E", wl, 10.6f, -0.65f, 8f, 0f, H, D, W);
            InstTubeLine(wl, new Vector3(9.3f, TY, 1.5f), new Vector3(9.3f, TY, 6f), 4.5f, "10");
            var el = InstRoom(root, "EastLink", 41.4f, -0.65f, 44f, 8f, 0f, H, instTerrazzo, instCeil);
            InstWZ("EL_W", el, 41.4f, -0.65f, 8f, 0f, H, D, W);
            InstWZ("EL_E", el, 44f, -0.65f, 8f, 0f, H, D, W);
            InstTubeLine(el, new Vector3(42.7f, TY, 1.5f), new Vector3(42.7f, TY, 6f), 4.5f, "02");

            // ---------- office corridor: x 8..60, z 8..10.6 ----------
            var oc = InstRoom(root, "OfficeCorridor", 8f, 8f, 60f, 10.6f, 0f, H, instTerrazzo, instCeil);
            InstWX("OC_S", oc, 8f, 8f, 60f, 0f, H, D, W, InstOpen(8f, 10.6f), InstDoor(24.2f, -1), InstDoor(33f, -1), InstOpen(41.4f, 44f), InstOpen(57.4f, 60f));
            var officeDoors = new InstGap[8];
            for (int i = 0; i < 8; i++) officeDoors[i] = InstDoor(10f + 4f * i + 0.4f, 1);
            InstWX("OC_N", oc, 10.6f, 8f, 60f, 0f, H, D, W, officeDoors);
            InstWZ("OC_E", oc, 60f, 8f, 10.6f, 0f, H, D, W);
            InstTubeLine(oc, new Vector3(10f, TY, 9.3f), new Vector3(58.5f, TY, 9.3f), 4f, "1002010200");
            foreach (float x in new[] { 47f, 51f, 55f }) InstWindowN(oc, x, 10.5f);
            InstLocker(oc, new Vector3(15f, 0, 8.35f), 0f);
            InstLocker(oc, new Vector3(47f, 0, 8.35f), 0f);

            // ---------- 2. office wing: 8 offices x 10..42, z 10.6..14.6 ----------
            var ow = Group("OfficeWing", root).transform;
            for (int i = 0; i <= 8; i++)
            {
                float x = 10f + 4f * i;
                if (x == 22f || x == 34f) InstWZ("OW_P" + i, ow, x, 10.6f, 14.6f, 0f, H, D, W, InstDoor(11.4f));   // shortcuts between offices
                else InstWZ("OW_P" + i, ow, x, 10.6f, 14.6f, 0f, H, D, W);
            }
            InstWX("OW_N", ow, 14.6f, 10f, 42f, 0f, H, D, W);
            const string officeLights = "10210201";
            for (int i = 0; i < 8; i++)
            {
                float x0 = 10f + 4f * i;
                var o = InstRoom(ow, "Office_" + (i + 1), x0, 10.6f, x0 + 4f, 14.6f, 0f, H, instLino, instCeil);
                var desk = InstDesk(o, new Vector3(x0 + 2.4f, 0, 13.55f), 180f);
                InstCRTMonitor(desk, new Vector3(0.1f, 0.75f, -0.02f), 0f);
                InstPapers(desk, new Vector3(-0.35f, 0.75f, 0.05f), 0.15f, 3, rnd);
                InstChair(o, new Vector3(x0 + 2.4f + InstR(rnd, -0.2f, 0.2f), 0, 12.85f), InstR(rnd, -25f, 25f));
                InstCabinet(o, new Vector3(x0 + 3.6f, 0, 14.05f), -90f);   // back corner: by the door it blocked the shortcut between offices
                InstPapers(o, new Vector3(x0 + 1.8f, 0f, 12f), 0.9f, 4, rnd);
                InstWindowN(o, x0 + 2f, 14.5f);
                InstTube(o, new Vector3(x0 + 2f, TY, 12.4f), true, officeLights[i] - '0');
                if (i == 0 || i == 2 || i == 5 || i == 7) InstLocker(o, new Vector3(x0 + 0.35f, 0, 12.6f), 90f);
            }
            InstFuse(ow, 1, new Vector3(35.9f, 0.767f, 13.45f));   // on the desk of office 7

            // ---------- 6. security post: x 22..28, z -0.65..8 (shortcut MC <-> OC) ----------
            var sp = InstRoom(root, "SecurityPost", 22f, -0.65f, 28f, 8f, 0f, H, instLino, instCeil);
            InstWZ("SP_W", sp, 22f, -0.65f, 8f, 0f, H, D, W);
            InstWZ("SP_E", sp, 28f, -0.65f, 8f, 0f, H, D, W);
            Box("Console", sp, new Vector3(27.55f, 0.375f, 3.5f), new Vector3(0.6f, 0.75f, 2.8f), instCab);
            Box("MonitorShelf", sp, new Vector3(27.55f, 1.22f, 3.5f), new Vector3(0.6f, 0.04f, 2.8f), instMetal);
            for (int s = -1; s <= 1; s += 2) Box("ShelfPost", sp, new Vector3(27.8f, 0.98f, 3.5f + s * 1.35f), new Vector3(0.05f, 0.5f, 0.05f), instMetal, false);
            int scr = 0;
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < 3; col++)
                {
                    float y = row == 0 ? 0.97f : 1.44f, z = 2.6f + col * 0.9f;
                    if (FacCCTVMonitor(sp, new Vector3(27.43f, y - 0.2f, z), ++scr, instCCTV)) continue;   // real CRT model (NBFacility.cs)
                    Box("CCTVMonitor", sp, new Vector3(27.5f, y, z), new Vector3(0.45f, 0.4f, 0.5f), instBeige);
                    Prim(PrimitiveType.Quad, "CCTVScreen_" + scr, sp, new Vector3(27.27f, y + 0.01f, z), new Vector3(0.42f, 0.32f, 1f), instCCTV, new Vector3(0, 90f, 0), false);
                }
            var gd = InstDesk(sp, new Vector3(26.3f, 0, 3.5f), -90f);
            InstPapers(gd, new Vector3(-0.3f, 0.75f, 0f), 0.2f, 4, rnd);
            Box("Phone", gd, new Vector3(0.45f, 0.79f, -0.1f), new Vector3(0.2f, 0.08f, 0.18f), instDarkMetal, false);
            Prim(PrimitiveType.Cylinder, "Kettle", gd, new Vector3(0.5f, 0.86f, 0.15f), new Vector3(0.14f, 0.11f, 0.14f), instMetal, default, false);
            InstChair(sp, new Vector3(25.6f, 0, 3.5f), 90f);
            InstTube(sp, new Vector3(25f, TY, 1.5f), true, 1);
            InstTube(sp, new Vector3(25f, TY, 6f), true, 0);
            InstLight("CCTVGlow", sp, new Vector3(26.9f, 1.2f, 3.5f), new Color(0.6f, 0.75f, 0.85f), 0.5f, 3.5f);
            InstLocker(sp, new Vector3(22.35f, 0, 6.5f), 90f);
            InstCheckpoint(sp, new Vector3(24.2f, 0, 1.6f), 0f);

            // ---------- archive (dead end off OC): x 30..38, z 1.5..8 ----------
            var ar = InstRoom(root, "Archive", 30f, 1.5f, 38f, 8f, 0f, H, instLino, instCeil);
            InstWZ("AR_W", ar, 30f, 1.5f, 8f, 0f, H, D, W);
            InstWZ("AR_E", ar, 38f, 1.5f, 8f, 0f, H, D, W);
            InstWX("AR_S", ar, 1.5f, 30f, 38f, 0f, H, D, W);
            for (int i = 0; i < 3; i++)
            {
                Box("ArchiveShelfW", ar, new Vector3(30.4f, 1.1f, 3f + i * 1.6f), new Vector3(0.5f, 2.2f, 1.4f), instCab);
                Box("ArchiveShelfS", ar, new Vector3(32f + i * 1.6f, 1.1f, 1.9f), new Vector3(1.4f, 2.2f, 0.5f), instCab);
            }
            InstPapers(ar, new Vector3(34f, 0f, 4f), 1.5f, 10, rnd);
            InstTube(ar, new Vector3(34f, TY, 4.5f), true, 2);
            InstLocker(ar, new Vector3(37.65f, 0, 4f), -90f);

            // ---------- north link OC -> server hall: x 57.4..60, z 5..8 ----------
            var nl = InstRoom(root, "NorthLink", 57.4f, 5f, 60f, 8f, 0f, H, instTerrazzo, instCeil);
            InstWZ("NL_W", nl, 57.4f, 5f, 8f, 0f, H, D, W);
            InstWZ("NL_E", nl, 60f, 5f, 8f, 0f, H, D, W);
            InstTube(nl, new Vector3(58.7f, TY, 6.5f), false, 0);

            // ---------- 4. server hall: x 54..72, z -9..5, 4.5 m ----------
            const float SH = 4.5f;
            var sh = InstRoom(root, "ServerHall", 54f, -9f, 72f, 5f, 0f, SH, instRaised, instCeil, 6f);
            InstWZ("SH_W", sh, 54f, -9f, 5f, 0f, SH, D, W, InstOpen(-3.25f, -0.65f));
            InstWX("SH_N", sh, 5f, 54f, 72f, 0f, SH, D, W, InstOpen(57.4f, 60f));
            InstWX("SH_S", sh, -9f, 54f, 72f, 0f, SH, D, W, InstOpen(62f, 64.6f));
            InstWZ("SH_E", sh, 72f, -9f, 5f, 0f, SH, D, W);
            float[] rows = { 58f, 61.5f, 65f, 68.5f };
            for (int r = 0; r < rows.Length; r++)
            {
                int n = r == 3 ? 8 : 12;
                for (int j = 0; j < n; j++)
                {
                    float rx = rows[r], zc = -6f + 0.3f + 0.6f * j;
                    Box("Rack_" + r + "_" + j, sh, new Vector3(rx, 1.05f, zc), new Vector3(0.9f, 2.1f, 0.58f), instRack);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Box("LED", sh, new Vector3(rx + s * 0.452f, InstR(rnd, 0.9f, 1.6f), zc - 0.18f), new Vector3(0.005f, 0.5f, 0.03f), instLED, false);
                        Box("LEDDot", sh, new Vector3(rx + s * 0.452f, InstR(rnd, 0.4f, 1.9f), zc + 0.15f), new Vector3(0.005f, 0.02f, 0.02f), rnd.NextDouble() < 0.3 ? instLEDAmber : instLED, false);
                    }
                }
                Box("CeilCableTray_" + r, sh, new Vector3(rows[r], 4.2f, -2f), new Vector3(0.4f, 0.06f, 8.5f), instDarkMetal, false);
            }
            Vector3[] blue = { new Vector3(56f, 4.3f, -6f), new Vector3(59.75f, 4.3f, -1f), new Vector3(63.25f, 4.3f, -5f), new Vector3(66.75f, 4.3f, 0f), new Vector3(70f, 4.3f, -6f), new Vector3(56f, 4.3f, 3f) };
            foreach (var bp in blue)
            {
                Box("BlueLamp", sh, bp + Vector3.up * 0.1f, new Vector3(0.25f, 0.05f, 1.2f), instBlueLamp, false);
                InstLight("ServerLight", sh, bp - Vector3.up * 0.1f, InstBlue, 13f, 8f);
            }
            // readable aisles: soft cool fills between the racks (no shadows), so the floor and rack fronts read
            foreach (var fp in new[] { new Vector3(58f, 2.6f, -3f), new Vector3(64f, 2.6f, -3f), new Vector3(70f, 2.6f, -2f), new Vector3(61f, 2.6f, 3f) })
                InstLight("AisleFill", sh, fp, new Color(0.55f, 0.65f, 0.8f), 2.2f, 9f);
            // the robot's cable nest, NE corner x 68..72, z 1..5
            var nest = Group("CableNest", sh).transform;
            var cm = new[] { instCableBlack, instCableGrey, instCableRed, instCableBlack };
            if (!FacServerCables(nest)) {   // real curved cables (NBFacility.cs); the rods below are the fallback
            for (int i = 0; i < 90; i++)
            {
                var a = new Vector3(InstR(rnd, 68.2f, 71.8f), InstR(rnd, 0.02f, 0.9f), InstR(rnd, 1.2f, 4.8f));
                var b = a + new Vector3(InstR(rnd, -1.4f, 1.4f), InstR(rnd, -0.4f, 0.6f), InstR(rnd, -1.4f, 1.4f));
                b.x = Mathf.Clamp(b.x, 67.9f, 71.85f); b.y = Mathf.Clamp(b.y, 0.02f, 2f); b.z = Mathf.Clamp(b.z, 1f, 4.85f);
                if ((b - a).sqrMagnitude < 0.04f) continue;
                Rod("Cable", nest, a, b, InstR(rnd, 0.012f, 0.04f), cm[i % 4]);
            }
            for (int i = 0; i < 24; i++)
            {
                var top = new Vector3(InstR(rnd, 68.5f, 71.5f), 4.45f, InstR(rnd, 1.5f, 4.6f));
                var bot = new Vector3(Mathf.Clamp(top.x + InstR(rnd, -0.6f, 0.6f), 68f, 71.8f), InstR(rnd, 0.1f, 1f), Mathf.Clamp(top.z + InstR(rnd, -0.6f, 0.6f), 1.1f, 4.8f));
                Rod("HangingCable", nest, top, bot, InstR(rnd, 0.01f, 0.03f), cm[i % 4]);
            }
            for (int c = 0; c < 7; c++)
            {
                var cc = new Vector3(InstR(rnd, 68.7f, 71.3f), 0f, InstR(rnd, 1.7f, 4.3f));
                float rr = InstR(rnd, 0.25f, 0.5f);
                for (int loop = 0; loop < 3; loop++)
                    for (int k = 0; k < 10; k++)
                    {
                        float a0 = k * 36f * Mathf.Deg2Rad, a1 = (k + 1) * 36f * Mathf.Deg2Rad, y = 0.03f + loop * 0.045f, r2 = rr - loop * 0.03f;
                        Rod("Coil", nest, cc + new Vector3(Mathf.Cos(a0) * r2, y, Mathf.Sin(a0) * r2), cc + new Vector3(Mathf.Cos(a1) * r2, y, Mathf.Sin(a1) * r2), 0.02f, cm[(c + loop) % 4]);
                    }
            }
            for (int i = 0; i < 6; i++)   // cables from the last full rack row over into the nest
                Rod("FeedCable", nest, new Vector3(65f, 2.1f, -0.5f + i * 0.3f), new Vector3(InstR(rnd, 68.5f, 70.5f), 0.1f, InstR(rnd, 1.5f, 3.5f)), 0.025f, cm[i % 4]);
            }
            Prim(PrimitiveType.Sphere, "NestGlow", nest, new Vector3(70.2f, 0.4f, 3.2f), Vector3.one * 0.25f, instNestCore, default, false);
            InstLight("NestLight", nest, new Vector3(70f, 1.4f, 3f), InstBlue, 7f, 6f, true);
            InstFuse(sh, 2, new Vector3(68.5f, 0.017f, 1.5f));
            InstLocker(sh, new Vector3(54.35f, 0, -7f), 90f);
            InstLocker(sh, new Vector3(54.35f, 0, -6.35f), 90f);
            InstLocker(sh, new Vector3(69f, 0, -8.65f), 0f);

            // ---------- south links MC -> assembly hall (loop 2) ----------
            var s1 = InstRoom(root, "SouthLink1", 16f, -5f, 18.6f, -3.25f, 0f, H, instTerrazzo, instCeil);
            InstWZ("S1_W", s1, 16f, -5f, -3.25f, 0f, H, D, W);
            InstWZ("S1_E", s1, 18.6f, -5f, -3.25f, 0f, H, D, W);
            InstTube(s1, new Vector3(17.3f, TY, -4.1f), true, 2);
            var s2 = InstRoom(root, "SouthLink2", 36f, -5f, 38.6f, -3.25f, 0f, H, instTerrazzo, instCeil);
            InstWZ("S2_W", s2, 36f, -5f, -3.25f, 0f, H, D, W);
            InstWZ("S2_E", s2, 38.6f, -5f, -3.25f, 0f, H, D, W);
            InstTube(s2, new Vector3(37.3f, TY, -4.1f), true, 1);

            // ---------- 3. assembly hall: x 12..42, z -30..-5, 8 m ----------
            const float HH = 8f;
            var ah = InstRoom(root, "AssemblyHall", 12f, -30f, 42f, -5f, 0f, HH, instConcFloor, instCeil, 7.5f);
            InstWX("AH_N", ah, -5f, 12f, 42f, 0f, HH, D, instHallHi, InstOpen(16f, 18.6f), InstOpen(36f, 38.6f));
            InstWX("AH_S", ah, -30f, 12f, 42f, 0f, HH, D, instHallHi, InstOpen(24.5f, 29.5f, 6f));
            InstWZ("AH_W", ah, 12f, -30f, -5f, 0f, HH, D, instHallHi, new InstGap(-23.3f, -20.7f, 2.4f, 0));
            InstWZ("AH_E", ah, 42f, -30f, -5f, 0f, HH, D, instHallHi, InstOpen(-21.3f, -18.7f));
            for (int i = 0; i < 7; i++)
                Box("CeilTruss_" + i, ah, new Vector3(13.5f + i * 4.5f, 7.7f, -17.5f), new Vector3(0.25f, 0.5f, 25f), instDarkMetal, false);
            InstConveyor(ah, "ConveyorA1", 15f, 25f, -11f);
            InstConveyor(ah, "ConveyorA2", 28f, 38f, -11f);
            InstConveyor(ah, "ConveyorB1", 15f, 25f, -15f);
            InstConveyor(ah, "ConveyorB2", 28f, 38f, -15f);
            if (NBGen.Has(FacDir, "BeltConveyor10"))
            {
                // real loads on the belts and two assembly stands in the gaps (NBFacility.cs)
                FacBeltLoad(ah, 15f, 25f, -11f, rnd, 0); FacBeltLoad(ah, 28f, 38f, -11f, rnd, 1);
                FacBeltLoad(ah, 15f, 25f, -15f, rnd, 2); FacBeltLoad(ah, 28f, 38f, -15f, rnd, 3);
                FacStand(ah, new Vector3(26.5f, 0f, -11f), 90f);
                FacStand(ah, new Vector3(40.4f, 0f, -15f), -90f);
            }
            else for (int i = 0; i < 8; i++)
            {
                bool lineA = i % 2 == 0;
                float x = i < 4 ? InstR(rnd, 16f, 24f) : InstR(rnd, 29f, 37f);
                Box("RobotPart", ah, new Vector3(x, 1.08f, lineA ? -11f : -15f), new Vector3(InstR(rnd, 0.3f, 0.6f), 0.35f, InstR(rnd, 0.3f, 0.6f)), instRobot, true, true, new Vector3(0, InstR(rnd, 0f, 90f), 0));
            }
            float[,] torsos = { { 18f, -13f }, { 23f, -17f }, { 27f, -13.2f }, { 31.5f, -17.2f }, { 35f, -13f }, { 26.5f, -8f } };
            for (int i = 0; i < torsos.GetLength(0); i++) InstTorso(ah, torsos[i, 0], torsos[i, 1], InstR(rnd, 0f, 360f));
            var fuse3 = new Vector3(34.3f, 1.337f, -26.15f);   // rack 6, second shelf (top 1.32), aisle side
            float[] rackZ = { -19.5f, -23f, -26.5f };
            int rk = 0;
            foreach (float z in rackZ)
            {
                InstRack(ah, "Rack_" + (++rk), 16f, 24f, z, rnd, fuse3);
                InstRack(ah, "Rack_" + (++rk), 30f, 38f, z, rnd, fuse3);
            }
            InstFuse(ah, 3, fuse3);
            InstHighBay(ah, 19f, -11f, 1, true);
            InstHighBay(ah, 35f, -11f, 1, false);
            InstHighBay(ah, 27f, -17.5f, 2, false);
            InstHighBay(ah, 19f, -24f, 0, false);
            InstHighBay(ah, 35f, -24f, 1, true);
            InstHighBay(ah, 27f, -27f, 0, false);
            InstHighBay(ah, 27f, -7f, 0, false);
            Box("ExitSign", ah, new Vector3(27f, 4.4f, -29.76f), new Vector3(1f, 0.3f, 0.06f), instExitGreen, false);
            InstLight("ExitSignGlow", ah, new Vector3(27f, 4.1f, -29.4f), new Color(0.3f, 1f, 0.45f), 0.6f, 5f);
            InstLocker(ah, new Vector3(22f, 0, -5.35f), 180f);
            InstLocker(ah, new Vector3(22.65f, 0, -5.35f), 180f);
            InstLocker(ah, new Vector3(30f, 0, -5.35f), 180f);
            InstLocker(ah, new Vector3(12.35f, 0, -10f), 90f);
            InstLocker(ah, new Vector3(12.35f, 0, -10.65f), 90f);
            InstCheckpoint(ah, new Vector3(13.2f, 0, -22f), 90f);

            // ---------- 7. loading dock: riveted double factory doors, 5 m x 6 m, in the hall's south wall; a foggy yard behind ----------
            var gate = InstG("InstExitGate", ah, new Vector3(27f, 0, -30f), 0f);
            var gcol = gate.gameObject.AddComponent<BoxCollider>();
            gcol.center = new Vector3(0, 3f, 0); gcol.size = new Vector3(5f, 6f, 0.4f);
            var doorMat = Mat("InstDockDoor", new Color(0.24f, 0.27f, 0.25f), 0.35f, 0.55f);
            var rivetMat = Mat("InstDockRivet", new Color(0.16f, 0.15f, 0.14f), 0.45f, 0.7f);
            for (int side = -1; side <= 1; side += 2)
            {
                // each leaf hinges on its outer edge and swings out into the yard
                var leaf = InstG(side < 0 ? "GateLeft" : "GateRight", gate, new Vector3(2.5f * side, 0, 0), 0f);
                float cx = -1.25f * side;
                Box("Panel", leaf, new Vector3(cx, 3f, 0), new Vector3(2.48f, 5.96f, 0.1f), doorMat, false, false);
                // a heavy frame and cross bracing, both faces
                foreach (float fz in new[] { -0.07f, 0.07f })
                {
                    Box("FrameT", leaf, new Vector3(cx, 5.88f, fz), new Vector3(2.48f, 0.18f, 0.04f), doorMat, false, false);
                    Box("FrameB", leaf, new Vector3(cx, 0.12f, fz), new Vector3(2.48f, 0.22f, 0.04f), doorMat, false, false);
                    Box("FrameM", leaf, new Vector3(cx, 3f, fz), new Vector3(2.48f, 0.16f, 0.04f), doorMat, false, false);
                    Box("FrameO", leaf, new Vector3(cx - 1.16f * side * -1f, 3f, fz), new Vector3(0.16f, 5.96f, 0.04f), doorMat, false, false);
                    Box("FrameI", leaf, new Vector3(cx + 1.16f * side * -1f, 3f, fz), new Vector3(0.16f, 5.96f, 0.04f), doorMat, false, false);
                    for (int k = 0; k < 2; k++)
                    {
                        var brc = Box("Brace", leaf, new Vector3(cx, 1.55f + k * 2.9f, fz), new Vector3(0.12f, 3.2f, 0.035f), doorMat, false, false);
                        brc.transform.localRotation = Quaternion.Euler(0, 0, side * 38f);
                    }
                    // rivet rows along the frame
                    for (int k = 0; k < 14; k++)
                    {
                        float yy = 0.3f + k * 0.42f;
                        Box("Rivet", leaf, new Vector3(cx - 1.16f, yy, fz * 1.5f), new Vector3(0.035f, 0.035f, 0.02f), rivetMat, false, false);
                        Box("Rivet", leaf, new Vector3(cx + 1.16f, yy, fz * 1.5f), new Vector3(0.035f, 0.035f, 0.02f), rivetMat, false, false);
                    }
                    for (int k = 0; k < 7; k++)
                    {
                        float xx = cx - 1.05f + k * 0.35f;
                        Box("Rivet", leaf, new Vector3(xx, 5.88f, fz * 1.5f), new Vector3(0.035f, 0.035f, 0.02f), rivetMat, false, false);
                        Box("Rivet", leaf, new Vector3(xx, 3f, fz * 1.5f), new Vector3(0.035f, 0.035f, 0.02f), rivetMat, false, false);
                        Box("Rivet", leaf, new Vector3(xx, 0.12f, fz * 1.5f), new Vector3(0.035f, 0.035f, 0.02f), rivetMat, false, false);
                    }
                    // hinge straps on the outer edge
                    for (int k = 0; k < 3; k++) Box("Hinge", leaf, new Vector3(cx - 0.95f * side * -1f, 0.8f + k * 2.2f, fz * 1.4f), new Vector3(0.6f, 0.12f, 0.03f), rivetMat, false, false);
                    // D-handles near the meeting edge (the bar goes through these on the yard side)
                    Box("HandleBar", leaf, new Vector3(-0.22f * side, 1.35f, fz * 2.4f), new Vector3(0.04f, 0.42f, 0.04f), rivetMat, false, false);
                    Box("HandleArmT", leaf, new Vector3(-0.22f * side, 1.54f, fz * 1.75f), new Vector3(0.04f, 0.04f, 0.1f), rivetMat, false, false);
                    Box("HandleArmB", leaf, new Vector3(-0.22f * side, 1.16f, fz * 1.75f), new Vector3(0.04f, 0.04f, 0.1f), rivetMat, false, false);
                }
                Box("Stencil", leaf, new Vector3(cx, 4.3f, -0.09f), new Vector3(1.4f, 0.32f, 0.005f), instYellow, false, false);
            }
            Box("Lock", gate, new Vector3(0, 1.45f, 0.12f), new Vector3(0.22f, 0.3f, 0.1f), instDarkMetal, false, false);
            Box("DockLintel", ah, new Vector3(27f, 6.2f, -30f), new Vector3(5.6f, 0.4f, 0.5f), instDarkMetal, false);
            Box("DockPostL", ah, new Vector3(24.3f, 3f, -30f), new Vector3(0.4f, 6f, 0.5f), instDarkMetal, false);
            Box("DockPostR", ah, new Vector3(29.7f, 3f, -30f), new Vector3(0.4f, 6f, 0.5f), instDarkMetal, false);
            // a sodium work lamp over the dock doors (inside) so the cinematic reads: doors, bar, gap
            var dockLamp = MakeLight("DockLamp", ah, LightType.Spot, new Vector3(27f, 5.6f, -28.4f), new Color(1f, 0.62f, 0.3f), 18f, 12f, LightShadows.None);
            dockLamp.spotAngle = 110f; dockLamp.innerSpotAngle = 60f; dockLamp.transform.rotation = Quaternion.LookRotation(new Vector3(0, -1f, -0.45f));
            Box("DockLampBox", ah, new Vector3(27f, 5.75f, -28.4f), new Vector3(0.5f, 0.15f, 0.35f), instSodium, false);
            Box("DockStripes", ah, new Vector3(27f, 0.005f, -29.2f), new Vector3(5f, 0.01f, 1.2f), instYellow, false);
            var yd = InstRoom(root, "Yard", 21f, -40f, 33f, -30f, 0f, 7f, instConcFloor, null);
            InstWX("YD_S", yd, -40f, 21f, 33f, 0f, 7f, instBaseLo, instBaseHi);
            InstWZ("YD_W", yd, 21f, -40f, -30f, 0f, 7f, instBaseLo, instBaseHi);
            InstWZ("YD_E", yd, 33f, -40f, -30f, 0f, 7f, instBaseLo, instBaseHi);
            Box("SodiumLamp", yd, new Vector3(27f, 5.6f, -39.7f), new Vector3(0.5f, 0.15f, 0.35f), instSodium, false);
            InstLight("YardLamp", yd, new Vector3(27f, 5.3f, -39.2f), new Color(1f, 0.6f, 0.25f), 12f, 14f);
            var yardDoor = MakeLight("YardDoorLamp", yd, LightType.Spot, new Vector3(27f, 5.8f, -31.6f), new Color(0.75f, 0.8f, 0.95f), 16f, 10f, LightShadows.None);
            yardDoor.spotAngle = 100f; yardDoor.transform.rotation = Quaternion.LookRotation(new Vector3(0, -1f, 0.3f));
            var moon = MakeLight("YardMoon", yd, LightType.Spot, new Vector3(27f, 9f, -36f), new Color(0.5f, 0.6f, 0.9f), 30f, 20f, LightShadows.None);
            moon.spotAngle = 70f; moon.transform.rotation = Quaternion.LookRotation(new Vector3(0, -1f, 0.35f));
            // a steel crowbar leaning by the doors on the yard side (the cinematic picks it up)
            var bar = InstG("InstCrowbar", yd, new Vector3(30.6f, 0f, -30.5f), 0f);
            var shaft = Box("Shaft", bar, new Vector3(0, 0.62f, 0), new Vector3(0.035f, 1.25f, 0.035f), instRust, false, false);
            shaft.transform.localRotation = Quaternion.Euler(12f, 0, 0);
            Group("InstExitPoint", yd).transform.localPosition = new Vector3(27f, 0f, -28.6f);   // in front of the doors, inside
            Group("InstDockOutside", yd).transform.localPosition = new Vector3(27f, 0f, -32f);

            // ---------- east corridor hall -> server hall (loop 4): x 42..64.6, z -21.3..-18.7; then north x 62..64.6 ----------
            var he = InstRoom(root, "EastCorridor", 42f, -21.3f, 64.6f, -18.7f, 0f, H, instTerrazzo, instCeil);
            InstWX("HE_N", he, -18.7f, 42f, 64.6f, 0f, H, D, W, InstOpen(62f, 64.6f));
            InstWX("HE_S", he, -21.3f, 42f, 64.6f, 0f, H, D, W);
            InstWZ("HE_E", he, 64.6f, -21.3f, -18.7f, 0f, H, D, W);
            InstTubeLine(he, new Vector3(44f, TY, -20f), new Vector3(62.5f, TY, -20f), 4.5f, "10201");
            InstLocker(he, new Vector3(50f, 0, -19.05f), 180f);
            InstPapers(he, new Vector3(55f, 0f, -20f), 1f, 6, rnd);
            var hn = InstRoom(root, "ServerLink", 62f, -18.7f, 64.6f, -9f, 0f, H, instTerrazzo, instCeil);
            InstWZ("HN_W", hn, 62f, -18.7f, -9f, 0f, H, D, W);
            InstWZ("HN_E", hn, 64.6f, -18.7f, -9f, 0f, H, D, W);
            InstTubeLine(hn, new Vector3(63.3f, TY, -16f), new Vector3(63.3f, TY, -11f), 5f, "02");

            // ---------- 5. stairwell: landing x 10.65..12 (y 0), 19 treads 0.2 x 0.35 down west to x 4 (y -4) ----------
            var st = Group("Stairwell", root).transform;
            instZones.Add(("Stairwell", 4f, -23.3f, 12f, -20.7f));
            Box("Landing", st, new Vector3(11.325f, -2f, -22f), new Vector3(1.35f, 4f, 2.6f), instTerrazzo);
            for (int i = 0; i < 19; i++)
            {
                float top = -0.2f * (i + 1), xb = 10.65f - 0.35f * i, xa = xb - 0.35f;
                Box("Step_" + i, st, new Vector3((xa + xb) * 0.5f, (top - 4f) * 0.5f, -22f), new Vector3(0.35f, top + 4f, 2.6f), instTerrazzo);
            }
            InstWX("ST_N", st, -20.7f, 4f, 11.9f, -4f, 7f, D, W);
            InstWX("ST_S", st, -23.3f, 4f, 11.9f, -4f, 7f, D, W);
            InstSeg("ST_WTop", st, false, 4f, -23.3f, -20.7f, -1f, 3f, W);   // above the basement opening
            Box("Ceil_Stairwell", st, new Vector3(8f, 3.05f, -22f), new Vector3(8f, 0.1f, 2.6f), instCeil);
            foreach (float z in new[] { -23.12f, -20.88f })
            {
                Rod("Handrail", st, new Vector3(11.5f, 0.9f, z), new Vector3(10.65f, 0.9f, z), 0.025f, instMetal);   // stops before the hall doorway
                Rod("Handrail", st, new Vector3(10.65f, 0.9f, z), new Vector3(4f, -3.1f, z), 0.025f, instMetal);
            }
            InstBulb(st, new Vector3(8f, 2.75f, -22f), 1);

            // ---------- basement (y -4): tunnel loop W/S/E/N, breaker room, pump room ----------
            const float BY = -4f, BCY = -1.15f;
            Material BL = instBaseLo, BW = instBaseHi;
            var bs = Group("Basement", root).transform;
            InstRoom(bs, "B1_TunnelW", 1f, -41f, 4f, -20.7f, BY, H, instConcFloor, instBaseCeil);
            InstRoom(bs, "B1_TunnelS", 1f, -44f, 34f, -41f, BY, H, instConcFloor, instBaseCeil);
            InstRoom(bs, "B1_TunnelE", 31f, -41f, 34f, -26f, BY, H, instConcFloor, instBaseCeil);
            InstRoom(bs, "B1_TunnelN", 4f, -29f, 31f, -26f, BY, H, instConcFloor, instBaseCeil);
            var br = InstRoom(bs, "B1_BreakerRoom", 14f, -41f, 22f, -29f, BY, H, instConcFloor, instBaseCeil);
            var pr = InstRoom(bs, "B1_PumpRoom", 4f, -38f, 12f, -31f, BY, H, instConcFloor, instBaseCeil);
            InstWZ("B_W1", bs, 1f, -44f, -20.7f, BY, H, BL, BW);
            InstWX("B_NEnd", bs, -20.7f, 1f, 4f, BY, H, BL, BW);
            InstWZ("B_W4", bs, 4f, -41f, -20.7f, BY, H, BL, BW, InstDoor(-35f, 1), InstOpen(-29f, -26f), InstOpen(-23.3f, -20.7f));
            InstWX("B_S44", bs, -44f, 1f, 34f, BY, H, BL, BW);
            InstWX("B_S41", bs, -41f, 4f, 31f, BY, H, BL, BW, InstDoor(17.3f, 1));
            InstWZ("B_E31", bs, 31f, -41f, -29f, BY, H, BL, BW);
            InstWZ("B_E34", bs, 34f, -44f, -26f, BY, H, BL, BW);
            InstWX("B_N26", bs, -26f, 4f, 34f, BY, H, BL, BW);
            InstWX("B_N29", bs, -29f, 4f, 31f, BY, H, BL, BW, InstDoor(17.3f, -1));
            InstWZ("B_BrW", br, 14f, -41f, -29f, BY, H, BL, BW);
            InstWZ("B_BrE", br, 22f, -41f, -29f, BY, H, BL, BW);
            InstWX("B_PrS", pr, -38f, 4f, 12f, BY, H, BL, BW);
            InstWX("B_PrN", pr, -31f, 4f, 12f, BY, H, BL, BW);
            InstWZ("B_PrE", pr, 12f, -38f, -31f, BY, H, BL, BW);
            // pipes along the tunnel walls
            void Pipes(Vector3 a, Vector3 b)
            {
                Rod("Pipe", bs, a + Vector3.up * -1.35f, b + Vector3.up * -1.35f, 0.06f, instPipe);
                Rod("PipeRust", bs, a + Vector3.up * -1.6f, b + Vector3.up * -1.6f, 0.04f, instRust);
            }
            Pipes(new Vector3(1.25f, 0, -43.75f), new Vector3(1.25f, 0, -20.9f));
            Pipes(new Vector3(1.25f, 0, -43.75f), new Vector3(33.75f, 0, -43.75f));
            Pipes(new Vector3(33.75f, 0, -43.75f), new Vector3(33.75f, 0, -26.25f));
            Pipes(new Vector3(4.1f, 0, -26.25f), new Vector3(33.75f, 0, -26.25f));
            foreach (var v in new[] { new Vector3(1.3f, -2.6f, -33f), new Vector3(20f, -2.6f, -43.7f), new Vector3(33.7f, -2.6f, -30f) })
                Prim(PrimitiveType.Cylinder, "Valve", bs, v, new Vector3(0.3f, 0.02f, 0.3f), instRed, v.x < 2f || v.x > 33f ? new Vector3(0, 0, 90) : new Vector3(90, 0, 0), false);
            (float x, float z, int s)[] bulbs = { (2.5f, -22f, 1), (2.5f, -30f, 2), (2.5f, -38f, 1), (6f, -42.5f, 1), (12f, -42.5f, 0), (18f, -42.5f, 1),
                (24f, -42.5f, 2), (30f, -42.5f, 1), (32.5f, -38f, 0), (32.5f, -31f, 1), (9f, -27.5f, 1), (15f, -27.5f, 0), (21f, -27.5f, 1), (27f, -27.5f, 2), (8f, -34.5f, 2) };
            foreach (var bb in bulbs) InstBulb(bs, new Vector3(bb.x, BCY, bb.z), bb.s);
            // breaker room: big wall panel on the east wall (x 22), facing west into the room
            Box("BreakerPanel", br, new Vector3(21.75f, -2.7f, -35f), new Vector3(0.3f, 2f, 2.4f), instPanel);
            Box("BreakerConduit", br, new Vector3(21.8f, -1.35f, -35f), new Vector3(0.15f, 0.7f, 0.3f), instDarkMetal, false);
            var brk = InstG("InstBreaker", br, new Vector3(21.59f, -2.6f, -35f), -90f);
            for (int i = 0; i < 3; i++)
            {
                var sock = Group("FuseSocket_" + (i + 1), brk).transform;
                sock.localPosition = new Vector3(-0.6f + i * 0.6f, 0f, 0.01f);
                Box("Clip", sock, new Vector3(0, 0, 0.01f), new Vector3(0.14f, 0.07f, 0.03f), instDarkMetal, false);
                Box("Label", sock, new Vector3(0, -0.1f, 0.002f), new Vector3(0.12f, 0.03f, 0.004f), instPaper, false);
            }
            Box("Lever", brk, new Vector3(0.95f, -0.2f, 0.06f), new Vector3(0.06f, 0.35f, 0.06f), instRed, false);
            Box("LeverBase", brk, new Vector3(0.95f, -0.35f, 0.02f), new Vector3(0.16f, 0.12f, 0.05f), instDarkMetal, false);
            Prim(PrimitiveType.Cylinder, "Gauge", brk, new Vector3(-0.8f, 0.6f, 0.01f), new Vector3(0.16f, 0.01f, 0.16f), instBeige, new Vector3(90, 0, 0), false);
            InstLight("BreakerLight", br, new Vector3(18f, -1.4f, -35f), InstWarm, 14f, 8f, true);
            // caged bulbs every ~7 m down the tunnels: pools on the floor, dark between, never black
            Vector3[] tb = { new Vector3(2.5f, -1.5f, -23f), new Vector3(2.5f, -1.5f, -30f), new Vector3(2.5f, -1.5f, -37f), new Vector3(6f, -1.5f, -42.5f), new Vector3(13f, -1.5f, -42.5f),
                             new Vector3(20f, -1.5f, -42.5f), new Vector3(27f, -1.5f, -42.5f), new Vector3(32.5f, -1.5f, -38f), new Vector3(32.5f, -1.5f, -31f), new Vector3(8f, -1.5f, -27.5f),
                             new Vector3(15f, -1.5f, -27.5f), new Vector3(22f, -1.5f, -27.5f), new Vector3(28f, -1.5f, -27.5f), new Vector3(8f, -1.5f, -34.5f) };
            for (int i = 0; i < tb.Length; i++) InstLight("TunnelBulb_" + i, bs, tb[i], new Color(1f, 0.72f, 0.45f), 7f, 7f);
            InstLocker(br, new Vector3(14.35f, BY, -32f), 90f);
            // pump room: tanks and a pump block
            for (int i = 0; i < 2; i++)
            {
                Prim(PrimitiveType.Cylinder, "Tank", pr, new Vector3(6.5f + i * 3f, BY + 0.8f, -36.6f), new Vector3(1.2f, 0.8f, 1.2f), instPipe);
                Rod("TankPipe", pr, new Vector3(6.5f + i * 3f, BY + 1.6f, -36.6f), new Vector3(6.5f + i * 3f, -1f, -36.6f), 0.06f, instRust);
            }
            Box("Pump", pr, new Vector3(10.5f, BY + 0.45f, -32.5f), new Vector3(1.4f, 0.9f, 0.8f), instRed);
            InstLocker(bs, new Vector3(10f, BY, -43.65f), 0f);
            InstLocker(bs, new Vector3(26f, BY, -43.65f), 0f);
            InstLocker(bs, new Vector3(33.65f, BY, -35f), -90f);
            InstCheckpoint(bs, new Vector3(2.5f, BY, -24.5f), 180f);

            // ---------- soft bounce fills so nothing reads pure black ----------
            (Vector3 p, float i)[] fills = {
                (new Vector3(12f, 2.2f, -1.95f), 0.25f), (new Vector3(36f, 2.2f, -1.95f), 0.25f), (new Vector3(50f, 2.2f, -1.95f), 0.25f),
                (new Vector3(33f, 2.2f, 9.3f), 0.25f), (new Vector3(52f, 2.2f, 9.3f), 0.25f), (new Vector3(27f, 3f, -22f), 0.35f),
                (new Vector3(14f, 3f, -28f), 0.3f), (new Vector3(56f, 2.2f, -20f), 0.25f), (new Vector3(60f, 3f, -7.5f), 0.25f),
                (new Vector3(20f, -2f, -42.5f), 0.2f), (new Vector3(32.5f, -2f, -34f), 0.2f) };
            int fb = 0;
            foreach (var f in fills) InstLight("Bounce_" + (++fb), root, f.p, InstBounceCol, f.i * 4.5f, 11f);   // a whisper of bounce: the blacks stay black
            InstPracticals(root);
            InstDressing(root, rnd);
            FacDebris(root, new System.Random(4711));   // corridor debris (NBFacility.cs)

            // ---------- CCTV cameras (empties looking where the robot walks) ----------
            var cams = Group("CCTV", root).transform;
            InstCam(cams, 1, new Vector3(29.5f, 2.7f, -0.95f), new Vector3(20f, 0.9f, -1.95f));
            InstCam(cams, 2, new Vector3(37.7f, 2.7f, 7.7f), new Vector3(36.4f, 0.3f, 5.0f));   // the archive: where the guard's keys lie
            InstCam(cams, 3, new Vector3(12.4f, 6.5f, -5.4f), new Vector3(24f, 0.9f, -15f));
            InstCam(cams, 4, new Vector3(41.6f, 6.5f, -29.6f), new Vector3(30f, 0.9f, -21f));
            InstCam(cams, 5, new Vector3(54.4f, 4.1f, 4.6f), new Vector3(68f, 0.5f, 2.5f));
            InstCam(cams, 6, new Vector3(4.4f, -1.3f, -26.4f), new Vector3(22f, -3.1f, -27.5f));

            // ---------- 10. robot patrol points ----------
            var pp = Group("PatrolPoints", root).transform;
            float[,] pts = {
                { 6f, 0f, -1.95f }, { 14f, 0f, -1.95f }, { 22f, 0f, -1.95f }, { 30f, 0f, -1.95f }, { 38f, 0f, -1.95f }, { 46f, 0f, -1.95f }, { 52f, 0f, -1.95f },
                { 9.3f, 0f, 3.5f }, { 42.7f, 0f, 3.5f },
                { 12f, 0f, 9.3f }, { 20f, 0f, 9.3f }, { 28f, 0f, 9.3f }, { 36f, 0f, 9.3f }, { 46f, 0f, 9.3f }, { 55f, 0f, 9.3f }, { 58.7f, 0f, 6.5f },
                { 15.5f, 0f, 11.8f }, { 27.5f, 0f, 11.8f }, { 39.5f, 0f, 11.8f }, { 24.5f, 0f, 2f }, { 34f, 0f, 4f },
                { 14f, 0f, -7f }, { 27f, 0f, -8f }, { 40f, 0f, -7f }, { 27f, 0f, -13f }, { 14f, 0f, -17f }, { 40f, 0f, -17f },
                { 20f, 0f, -21.3f }, { 34f, 0f, -24.7f }, { 27f, 0f, -28.5f }, { 14f, 0f, -28f }, { 40f, 0f, -28f },
                { 50f, 0f, -20f }, { 63.3f, 0f, -14f },
                { 55.5f, 0f, -5f }, { 59.75f, 0f, -2f }, { 63.25f, 0f, -4f }, { 66.75f, 0f, 0f }, { 70f, 0f, -7f }, { 66f, 0f, 3.3f },
                { 11.3f, 0f, -22f },
                { 2.5f, -4f, -32f }, { 2.5f, -4f, -40f }, { 15f, -4f, -42.5f }, { 28f, -4f, -42.5f }, { 32.5f, -4f, -34f },
                { 20f, -4f, -27.5f }, { 8f, -4f, -27.5f }, { 18f, -4f, -35f }, { 8f, -4f, -34.5f } };
            for (int i = 0; i < pts.GetLength(0); i++) InstPatrol(pp, pts[i, 0], pts[i, 1], pts[i, 2]);

            // ---------- nothing sunk into a wall ----------
            Physics.SyncTransforms();
            int unsunk = 0;
            foreach (var grp in new[] { "Dressing" })
            {
                var gt = root.Find(grp); if (gt == null) continue;
                foreach (Transform c in gt) if (Unsink(c)) { unsunk++; Debug.Log("NBINST unsink " + c.name + " at " + c.position); }
            }
            foreach (var t in root.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("HideLocker_") || t.name.StartsWith("Cabinet") || t.name.StartsWith("Extinguisher")) if (Unsink(t)) unsunk++;
            Debug.Log($"NBINST unsunk={unsunk}");

            // ---------- report ----------
            var rends = root.GetComponentsInChildren<Renderer>();
            var bounds = rends.Length > 0 ? rends[0].bounds : new Bounds();
            foreach (var r in rends) bounds.Encapsulate(r.bounds);
            Debug.Log($"NBINST built: lights={instLights} (shadowed {instShadows}, flicker {instFlick}) lockers={instLockers} patrol={instPatrol} desks={instDesks} checkpoints={instCheckpoints} bounds=min{bounds.min} max{bounds.max}");
            foreach (var z in instZones) Debug.Log($"NBPLAN {z.n} {z.x0:0.00} {z.z0:0.00} {z.x1:0.00} {z.z1:0.00}");
            return root;
        }
    }
}
