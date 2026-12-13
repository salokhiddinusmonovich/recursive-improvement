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
    /// Builds the whole Night Build scene (garage workshop, lamp, laptop, robot, pose path, post FX).
    /// Menu: Night Build > Build Scene. Batch: -executeMethod NightBuild.EditorTools.NBSceneBuilder.BuildFromCommandLine
    public static partial class NBSceneBuilder
    {
        const string Root = "Assets/NightBuild";
        const string ScenePath = Root + "/Scenes/NightBuild.unity";
        const string MatDir = Root + "/Materials";
        const string SettingsDir = Root + "/Settings";
        const string MeshDir = Root + "/Meshes";

        // room bounds (metres): x -2.5..2.5, z -3..3, height 2.7
        const float RoomW = 5f, RoomD = 6f, RoomH = 2.7f;

        static readonly Vector3 PlayerStart = new Vector3(-0.8f, 0f, 1.75f);   // the desk corner sits 1.3 m west of the east wall: depth to the right like the film
        static readonly Vector3 ChairPos = new Vector3(0.55f, 0f, 2.58f);   // the film: right beside the desk, its back to the note wall, facing out into the room   // beside the desk, in the lamp's light, facing the engineer

        // yaw that turns the Poly Haven desk's drawer side toward the room (glTF front is +Z)
        const float DeskYaw = 180f;
        static readonly Color Warm2700K = new Color(1f, 0.98f, 0.95f);   // the desk lamp: a near-white LED, neutral and cool, not orange

        static Dictionary<string, Material> mats;
        static int matCounter;

        [MenuItem("Night Build/Build Scene")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        /// Dropped-in .mp3 voice lines (ElevenLabs) win over our .wav placeholders of the same key.
        [MenuItem("NightBuild/Prefer MP3 Voices")]
        public static void PreferMp3Voices()
        {
            string root = "Assets/NightBuild/Resources/Voice";
            if (!System.IO.Directory.Exists(root)) return;
            int n = 0;
            foreach (var mp3 in System.IO.Directory.GetFiles(root, "*.mp3", System.IO.SearchOption.AllDirectories))
            {
                string wav = System.IO.Path.ChangeExtension(mp3, ".wav").Replace('\\', '/');
                if (System.IO.File.Exists(wav)) { AssetDatabase.DeleteAsset(wav); n++; }
            }
            if (n > 0) { AssetDatabase.Refresh(); Debug.Log("NB: voice mp3 replaced " + n + " wav placeholders"); }
        }

        public static void BuildFromCommandLine()
        {
            int code = 0;
            try { PreferMp3Voices(); try { NBMotionBake.Bake(); NBMotionBake.BakeMixamo(); } catch (System.Exception e) { Debug.LogException(e); } Build(); }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        // ------------------------------------------------------------------ helpers

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string name = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static Shader Lit()
        {
            var s = Shader.Find("Universal Render Pipeline/Lit");
            return s != null ? s : NBMat.LitShader();
        }

        static Material SaveMat(Material m, string name)
        {
            string path = MatDir + "/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material Mat(string name, Color c, float metallic = 0f, float smooth = 0.3f)
        {
            if (mats.TryGetValue(name, out var existing)) return existing;
            var m = new Material(Lit());
            NBMat.SetColor(m, c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            m = SaveMat(m, "NB_" + name);
            mats[name] = m;
            return m;
        }

        /// A dark green cutting mat with a printed 1 cm / 5 cm grid (generated texture, no flat colour).
        /// Old instrument paint: the base colour with grime, speckle and lighter worn patches (a generated texture).
        static Material WornPaint(string name, Color c)
        {
            if (mats.TryGetValue(name, out var ex)) return ex;
            const int N = 256; var tex = new Texture2D(N, N, TextureFormat.RGB24, true);
            var rnd = new System.Random(name.GetHashCode() & 0xffff);
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.03f, y * 0.03f) * 0.6f + Mathf.PerlinNoise(x * 0.15f + 9f, y * 0.15f) * 0.4f;
                float k = 0.82f + n * 0.25f + ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                Color col = c * k;
                if (Mathf.PerlinNoise(x * 0.06f + 40f, y * 0.06f) > 0.78f) col = Color.Lerp(col, c * 1.15f, 0.3f);   // rubbed-through patches
                if (Mathf.PerlinNoise(x * 0.02f, y * 0.02f + 70f) < 0.3f) col *= 0.85f;                                        // grime
                col.a = 1f; tex.SetPixel(x, y, col);
            }
            tex.Apply();
            string tp = "Assets/NightBuild/Materials/Gen/NB_" + name + ".png";
            System.IO.Directory.CreateDirectory("Assets/NightBuild/Materials/Gen");
            System.IO.File.WriteAllBytes(tp, tex.EncodeToPNG()); AssetDatabase.ImportAsset(tp);
            var m = new Material(Lit());
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
            NBMat.SetColor(m, Color.white); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.22f);
            m = SaveMat(m, "NB_" + name); mats[name] = m; return m;
        }

        static Material CuttingMatMat()
        {
            if (mats.TryGetValue("CuttingMat", out var ex)) return ex;
            const int N = 512; var tex = new Texture2D(N, N, TextureFormat.RGB24, true);
            var rnd = new System.Random(7);
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float v = 0.92f + (float)rnd.NextDouble() * 0.08f;
                Color c = new Color(0.09f, 0.22f, 0.15f) * v;
                bool minor = x % 16 == 0 || y % 16 == 0, major = x % 80 == 0 || y % 80 == 0;
                if (major) c = Color.Lerp(c, new Color(0.55f, 0.65f, 0.55f), 0.6f); else if (minor) c = Color.Lerp(c, new Color(0.45f, 0.55f, 0.45f), 0.25f);
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            string tp = "Assets/NightBuild/Materials/Gen/NB_CuttingMat.png";
            System.IO.Directory.CreateDirectory("Assets/NightBuild/Materials/Gen");
            System.IO.File.WriteAllBytes(tp, tex.EncodeToPNG()); AssetDatabase.ImportAsset(tp);
            var m = new Material(Lit());
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
            NBMat.SetColor(m, Color.white); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.2f);
            m = SaveMat(m, "NB_CuttingMat"); mats["CuttingMat"] = m; return m;
        }

        static Material EmissiveMat(string name, Color baseC, Color emis)
        {
            if (mats.TryGetValue(name, out var existing)) return existing;
            var m = new Material(Lit());
            NBMat.SetColor(m, baseC);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.6f);
            NBMat.SetEmission(m, emis);
            m = SaveMat(m, "NB_" + name);
            mats[name] = m;
            return m;
        }

        static GameObject Group(string name, Transform parent = null)
        {
            var g = new GameObject(name);
            if (parent != null) g.transform.SetParent(parent, false);
            return g;
        }

        static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 localPos, Vector3 scale, Material m,
            Vector3 euler = default, bool collider = true, bool isStatic = true)
        {
            var g = GameObject.CreatePrimitive(t);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localEulerAngles = euler;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
            g.isStatic = isStatic;
            return g;
        }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material m, bool collider = true, bool isStatic = true, Vector3 euler = default)
            => Prim(PrimitiveType.Cube, name, parent, pos, size, m, euler, collider, isStatic);

        /// Cylinder between two points (local space of parent), radius in metres.
        static GameObject Rod(string name, Transform parent, Vector3 a, Vector3 b, float radius, Material m, bool collider = false, bool isStatic = true)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            g.transform.SetParent(parent, false);
            Vector3 d = b - a;
            g.transform.localPosition = (a + b) * 0.5f;
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            g.transform.localScale = new Vector3(radius * 2f, d.magnitude * 0.5f, radius * 2f);
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
            g.isStatic = isStatic;
            return g;
        }

        static Light MakeLight(string name, Transform parent, LightType type, Vector3 pos, Color c, float intensity, float range, LightShadows shadows)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var l = g.AddComponent<Light>();
            l.type = type;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;
            if (shadows != LightShadows.None) { l.shadowStrength = 1f; l.shadowBias = 0.02f; l.shadowNormalBias = 0.3f; }
            l.lightmapBakeType = LightmapBakeType.Realtime;
            return l;
        }

        static float YawTo(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; d.y = 0;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        static Mesh ConeMesh(float length, float radius, int segs)
        {
            var mesh = new Mesh { name = "NB_BeamCone" };
            var v = new List<Vector3> { Vector3.zero };
            var uv = new List<Vector2> { new Vector2(0.5f, 1f) };
            for (int i = 0; i <= segs; i++)
            {
                float a = i / (float)segs * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, length));
                uv.Add(new Vector2(i / (float)segs, 0f));
            }
            var tris = new List<int>();
            for (int i = 1; i <= segs; i++) { tris.Add(0); tris.Add(i); tris.Add(i + 1); }
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ build

        public static void Build()
        {
            mats = new Dictionary<string, Material>();
            matCounter = 0;
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(MatDir);
            EnsureFolder(SettingsDir);
            EnsureFolder(MeshDir);

            if (GraphicsSettings.defaultRenderPipeline == null)
                Debug.LogWarning("NB: no URP asset assigned in Graphics settings. The scene expects URP.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------- render settings ----------
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.065f, 0.068f, 0.078f); // blue-grey floor for anything the probes miss
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;   // POLISH_GUIDE 1.5: a clear bubble, then the world fades
            RenderSettings.fogDensity = 0.026f;   // guide says 0.035; lighter so the corridor end is not a black hole (salokh)
            RenderSettings.fogColor = new Color(7f / 255f, 9f / 255f, 12f / 255f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.3f;

            string lsPath = SettingsDir + "/NB_Lighting.lighting";
            if (AssetDatabase.LoadAssetAtPath<LightingSettings>(lsPath) != null) AssetDatabase.DeleteAsset(lsPath);
            var ls = new LightingSettings { name = "NB_Lighting", bakedGI = true, realtimeGI = false, autoGenerate = false };
            ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.lightmapResolution = 20f;
            ls.directSampleCount = 16; ls.indirectSampleCount = 256; ls.environmentSampleCount = 64;
            ls.maxBounces = 3;
            AssetDatabase.CreateAsset(ls, lsPath);
            Lightmapping.lightingSettings = ls;

            // ---------- materials ----------
            var concrete = PHSurface("Concrete", "garage_floor", new Vector2(2.5f, 3f), new Color(0.5f, 0.5f, 0.5f), 0.08f)
                           ?? Mat("Concrete", new Color(0.2f, 0.2f, 0.19f), 0f, 0.18f);
            // clean light-grey painted concrete: nearly white where the lamp hits it
            var wall = ACGSurface("WallPaint", "PaintedPlaster017", new Vector2(2.5f, 1.4f), new Color(0.62f, 0.62f, 0.61f), 0.12f)
                       ?? Mat("WallPaint", new Color(0.56f, 0.56f, 0.56f), 0f, 0.12f);   // light grey painted plaster like the film (ambientCG photo texture)
            var wallLow = Mat("WallGrime", new Color(0.28f, 0.27f, 0.24f), 0f, 0.1f);
            var ceiling = Mat("Ceiling", new Color(0.25f, 0.25f, 0.24f), 0f, 0.05f);
            var doorMetal = Mat("DoorMetal", new Color(0.3f, 0.32f, 0.33f), 0.75f, 0.35f);
            var darkMetal = Mat("DarkMetal", new Color(0.08f, 0.08f, 0.09f), 0.8f, 0.45f);
            var wood = Mat("Wood", new Color(0.3f, 0.19f, 0.1f), 0f, 0.35f);
            var woodDark = Mat("WoodDark", new Color(0.17f, 0.1f, 0.06f), 0f, 0.3f);
            var cardboard = Mat("Cardboard", new Color(0.45f, 0.33f, 0.2f), 0f, 0.1f);
            var blackPlastic = Mat("BlackPlastic", new Color(0.03f, 0.03f, 0.03f), 0f, 0.55f);
            var laptopGrey = Mat("LaptopGrey", new Color(0.22f, 0.22f, 0.23f), 0.6f, 0.5f);
            var cable = Mat("Cable", new Color(0.02f, 0.02f, 0.02f), 0f, 0.4f);
            var orangeCable = Mat("CableOrange", new Color(0.9f, 0.4f, 0.05f), 0f, 0.4f);
            var lampMetal = Mat("LampMetal", new Color(0.12f, 0.12f, 0.12f), 0.85f, 0.6f);
            var paintRed = Mat("CanRed", new Color(0.45f, 0.06f, 0.05f), 0.5f, 0.4f);
            var paintBlue = Mat("CanBlue", new Color(0.08f, 0.15f, 0.35f), 0.5f, 0.4f);
            var paintGrey = Mat("CanGrey", new Color(0.5f, 0.5f, 0.5f), 0.7f, 0.5f);
            var pcbGreen = Mat("PCB", new Color(0.05f, 0.3f, 0.12f), 0.2f, 0.5f);
            var screenMat = EmissiveMat("LaptopScreen", new Color(0.02f, 0.05f, 0.03f), new Color(0.25f, 0.9f, 0.45f) * 1.1f);
            var bulbMat = EmissiveMat("LampBulb", new Color(1f, 0.9f, 0.75f), new Color(1f, 0.78f, 0.5f) * 1.1f);
            var tubeMat = EmissiveMat("FluoTube", new Color(0.12f, 0.13f, 0.13f), new Color(0.75f, 0.85f, 0.9f) * 0.08f);
            var beamMat = SaveMat(NBMat.Beam(new Color(1f, 0.75f, 0.5f, 0.04f)), "NB_LampBeam");

            // ---------- room ----------
            var room = Group("Room");
            var rt = room.transform;
            Box("Floor", rt, new Vector3(0, -0.05f, 0), new Vector3(RoomW, 0.1f, RoomD), concrete);
            Box("Ceiling", rt, new Vector3(0, RoomH + 0.05f, 0), new Vector3(RoomW, 0.1f, RoomD), ceiling);
            Box("Wall_North", rt, new Vector3(0, RoomH / 2, RoomD / 2 + 0.1f), new Vector3(RoomW + 0.4f, RoomH, 0.2f), wall);
            Box("Wall_South", rt, new Vector3(0, RoomH / 2, -RoomD / 2 - 0.1f), new Vector3(RoomW + 0.4f, RoomH, 0.2f), wall);
            Box("Wall_West", rt, new Vector3(-RoomW / 2 - 0.1f, RoomH / 2, 0), new Vector3(0.2f, RoomH, RoomD), wall);
            // east wall with the doorway (z -2.45..-1.45) out to a short dark passage
            {
                float dz0 = -2.45f, dz1 = -1.45f, dh = 2.2f, ex = RoomW / 2 + 0.1f;
                Box("Wall_East", rt, new Vector3(ex, RoomH / 2, (dz1 + RoomD / 2) / 2f), new Vector3(0.2f, RoomH, RoomD / 2 - dz1), wall);
                Box("Wall_EastS", rt, new Vector3(ex, RoomH / 2, (-RoomD / 2 + dz0) / 2f), new Vector3(0.2f, RoomH, dz0 + RoomD / 2), wall);
                Box("Wall_EastTop", rt, new Vector3(ex, (dh + RoomH) / 2f, (dz0 + dz1) / 2f), new Vector3(0.2f, RoomH - dh, dz1 - dz0), wall);
                var pass = Group("Passage", rt).transform;
                var pf = Mat("PassageFloor", new Color(0.18f, 0.18f, 0.17f), 0f, 0.15f);
                Box("PassFloor", pass, new Vector3(4.0f, -0.05f, -1.95f), new Vector3(2.6f, 0.1f, 2.2f), pf);
                Box("PassCeil", pass, new Vector3(4.0f, 2.45f, -1.95f), new Vector3(2.6f, 0.1f, 2.2f), wall, false);
                Box("PassWallN", pass, new Vector3(4.0f, 1.2f, -0.8f), new Vector3(2.6f, 2.5f, 0.1f), wall);
                Box("PassWallS", pass, new Vector3(4.0f, 1.2f, -3.1f), new Vector3(2.6f, 2.5f, 0.1f), wall);
                Box("PassEnd", pass, new Vector3(5.3f, 1.2f, -1.95f), new Vector3(0.1f, 2.5f, 2.2f), Mat("PassDoor", new Color(0.25f, 0.27f, 0.28f), 0.6f, 0.3f));
                MakeLight("PassBulb", pass, LightType.Point, new Vector3(4.6f, 2.25f, -1.95f), new Color(1f, 0.8f, 0.55f), 0.5f, 3.5f, LightShadows.None);
            }
            // grimy lower band + skirting
            Box("Grime_N", rt, new Vector3(0, 0.3f, RoomD / 2 - 0.005f), new Vector3(RoomW, 0.6f, 0.01f), wallLow, false);
            Box("Grime_S", rt, new Vector3(0, 0.3f, -RoomD / 2 + 0.005f), new Vector3(RoomW, 0.6f, 0.01f), wallLow, false);
            Box("Grime_W", rt, new Vector3(-RoomW / 2 + 0.005f, 0.3f, 0), new Vector3(0.01f, 0.6f, RoomD), wallLow, false);
            // east band stops at the doorway (z -2.45..-1.45): it used to run straight across the opening as a dark slab
            Box("Grime_E", rt, new Vector3(RoomW / 2 - 0.005f, 0.3f, (-1.45f + RoomD / 2) / 2f), new Vector3(0.01f, 0.6f, RoomD / 2 + 1.45f), wallLow, false);
            Box("Grime_ES", rt, new Vector3(RoomW / 2 - 0.005f, 0.3f, (-RoomD / 2 - 2.45f) / 2f), new Vector3(0.01f, 0.6f, RoomD / 2 - 2.45f), wallLow, false);
            // the storage corner had no key light: one caged bulb over the shelves (a practical, warm pool)
            MakeLight("ShelfBulb", rt, LightType.Point, new Vector3(-1.9f, 2.35f, 0.7f), new Color(1f, 0.78f, 0.5f), 0.9f, 3.2f, LightShadows.Soft);
            { var cage = Prim(PrimitiveType.Sphere, "ShelfBulbGlass", rt, new Vector3(-1.9f, 2.42f, 0.7f), Vector3.one * 0.07f, Mat("BulbGlow", new Color(1f, 0.85f, 0.6f), 0f, 0.6f), default, false); }
            // cinderblock mortar lines (thin dark strips)
            var mortar = Mat("Mortar", new Color(0.3f, 0.29f, 0.27f), 0f, 0.05f);
            for (float y = 0.8f; y < 0f; y += 0.2f)   // off: the film's room is plain plaster (these read as stripes/planks)
            {
                Box("Mortar_E_" + y.ToString("0.0"), rt, new Vector3(RoomW / 2 - 0.004f, y, 0), new Vector3(0.008f, 0.012f, RoomD), mortar, false);
                Box("Mortar_W_" + y.ToString("0.0"), rt, new Vector3(-RoomW / 2 + 0.004f, y, 0), new Vector3(0.008f, 0.012f, RoomD), mortar, false);
            }
            // ceiling beams and a pipe
            for (int i = 0; i < 4; i++)
                Box("CeilingBeam" + i, rt, new Vector3(0, RoomH - 0.08f, -2.2f + i * 1.5f), new Vector3(RoomW, 0.16f, 0.12f), ceiling, false);
            Rod("Pipe_E", rt, new Vector3(RoomW / 2 - 0.08f, 0.05f, -2.6f), new Vector3(RoomW / 2 - 0.08f, RoomH, -2.6f), 0.035f, darkMetal);
            Rod("Pipe_Ceiling", rt, new Vector3(RoomW / 2 - 0.08f, RoomH - 0.25f, -2.6f), new Vector3(-RoomW / 2 + 0.1f, RoomH - 0.25f, -2.6f), 0.03f, darkMetal);

            // garage door on the south wall
            var door = Group("GarageDoor", rt).transform;
            for (int i = 0; i < 0; i++)   // off: the ribbed door read as dark planks; the south wall stays plain plaster
            {
                float y = 0.25f + i * 0.46f;
                Box("Panel" + i, door, new Vector3(0, y, -RoomD / 2 + 0.06f), new Vector3(3.2f, 0.44f, 0.04f), doorMetal);
                Box("Rib" + i, door, new Vector3(0, y + 0.2f, -RoomD / 2 + 0.09f), new Vector3(3.2f, 0.03f, 0.03f), darkMetal, false);
            }
            if (false) Box("DoorFrameL", door, new Vector3(-1.66f, 1.15f, -RoomD / 2 + 0.08f), new Vector3(0.1f, 2.4f, 0.12f), darkMetal);
            if (false) Box("DoorFrameR", door, new Vector3(1.66f, 1.15f, -RoomD / 2 + 0.08f), new Vector3(0.1f, 2.4f, 0.12f), darkMetal);
            if (false) Box("DoorFrameTop", door, new Vector3(0, 2.38f, -RoomD / 2 + 0.08f), new Vector3(3.42f, 0.1f, 0.12f), darkMetal);
            if (false) Box("DoorHandle", door, new Vector3(0, 0.55f, -RoomD / 2 + 0.11f), new Vector3(0.3f, 0.04f, 0.05f), darkMetal, false);

            // ---------- desk (north wall) ----------
            var desk = Group("Desk").transform;
            desk.position = new Vector3(-0.8f, 0, 2.6f);
            var deskModel = NBPolyHaven.Place("small_wooden_table_01", desk, new Vector3(0, 0, -0.07f), DeskYaw, 0.76f) ?? NBPolyHaven.Place("WoodenTable_03", desk, new Vector3(0, 0, -0.07f), DeskYaw, 0.76f);   // a plain light-wood table with legs, like the film
            if (deskModel != null)
            {
                deskModel.transform.localPosition = new Vector3(0, 0, -0.07f);
                // the film's desk is long: stretch it along the wall to ~1.9 m (the worn wood takes it)
                var db0 = WorldBounds(deskModel);
                float len = Mathf.Max(db0.size.x, 0.01f);
                var dls = deskModel.transform.localScale;
                if (db0.size.x >= db0.size.z) dls.x *= 1.9f / len; else dls.z *= 1.9f / Mathf.Max(db0.size.z, 0.01f);
                deskModel.transform.localScale = dls;
                NBPolyHaven.AddMeshColliders(deskModel);
            }
            else
            {
                Box("Top", desk, new Vector3(0, 0.735f, 0), new Vector3(1.7f, 0.05f, 0.75f), wood);
                foreach (var p in new[] { new Vector3(-0.8f, 0, -0.32f), new Vector3(0.8f, 0, -0.32f), new Vector3(-0.8f, 0, 0.32f), new Vector3(0.8f, 0, 0.32f) })
                    Box("Leg", desk, p + new Vector3(0, 0.355f, 0), new Vector3(0.06f, 0.71f, 0.06f), woodDark);
                Box("Shelf", desk, new Vector3(0, 0.15f, 0.05f), new Vector3(1.6f, 0.03f, 0.6f), woodDark);
            }
            // the desk, dressed like the film's, left to right (ReferenceFrames/DESK_AND_LAYOUT.md); x is along the desk, +z toward the wall
            {
                var beige = WornPaint("PSUBeige", new Color(0.62f, 0.58f, 0.5f));
                var panel = Mat("PanelBlack", new Color(0.04f, 0.04f, 0.045f), 0f, 0.35f);
                var scopeGrey = WornPaint("ScopeGrey", new Color(0.4f, 0.41f, 0.41f));
                var jackRed = Mat("JackRed", new Color(0.55f, 0.06f, 0.04f), 0f, 0.4f);
                var steel = Mat("KnobSteel", new Color(0.6f, 0.6f, 0.62f), 0.8f, 0.3f);
                var lcd = EmissiveMat("ScopeScreen", new Color(0.01f, 0.02f, 0.015f), new Color(0.02f, 0.06f, 0.03f));   // dark tube, a faint green trace on it
                var red7 = EmissiveMat("PSUDigits", new Color(0.15f, 0.02f, 0.02f), new Color(1f, 0.12f, 0.05f) * 0.6f);
                var paperD = Mat("Paper", new Color(0.56f, 0.55f, 0.51f), 0f, 0.04f);
                var servoD = Mat("ServoBlack", new Color(0.05f, 0.05f, 0.055f), 0f, 0.35f);
                // 1. bench power supply, far left against the wall
                var psu = Group("PowerSupply", desk).transform; psu.localPosition = new Vector3(-0.8f, 0.76f, 0.1f); psu.localRotation = Quaternion.Euler(0, 6f, 0);
                Box("Case", psu, new Vector3(0, 0.07f, 0), new Vector3(0.24f, 0.14f, 0.22f), beige, false, false);
                Box("Front", psu, new Vector3(0, 0.07f, -0.111f), new Vector3(0.22f, 0.12f, 0.004f), panel, false, false);
                Box("DigitsV", psu, new Vector3(-0.05f, 0.1f, -0.114f), new Vector3(0.07f, 0.025f, 0.002f), red7, false, false);
                Box("DigitsA", psu, new Vector3(0.05f, 0.1f, -0.114f), new Vector3(0.07f, 0.025f, 0.002f), red7, false, false);
                // bevel trims, knobs, banana jacks, a power button, vents on the side and the top
                Box("TrimT", psu, new Vector3(0, 0.141f, -0.105f), new Vector3(0.245f, 0.006f, 0.012f), panel, false, false);
                Box("TrimB", psu, new Vector3(0, 0.0f, -0.105f), new Vector3(0.245f, 0.006f, 0.012f), panel, false, false);
                for (int i = 0; i < 2; i++) Prim(PrimitiveType.Cylinder, "Knob" + i, psu, new Vector3(-0.05f + i * 0.1f, 0.05f, -0.118f), new Vector3(0.026f, 0.007f, 0.026f), panel, new Vector3(90, 0, 0), false, false);
                for (int i = 0; i < 2; i++) Prim(PrimitiveType.Cylinder, "KnobCap" + i, psu, new Vector3(-0.05f + i * 0.1f, 0.05f, -0.125f), new Vector3(0.01f, 0.002f, 0.01f), steel, new Vector3(90, 0, 0), false, false);
                for (int i = 0; i < 3; i++) Prim(PrimitiveType.Cylinder, "Jack" + i, psu, new Vector3(-0.08f + i * 0.08f, 0.02f, -0.116f), new Vector3(0.011f, 0.004f, 0.011f), i == 1 ? panel : jackRed, new Vector3(90, 0, 0), false, false);
                Box("PowerBtn", psu, new Vector3(0.09f, 0.022f, -0.115f), new Vector3(0.018f, 0.012f, 0.006f), steel, false, false);
                for (int i = 0; i < 6; i++) Box("VentS" + i, psu, new Vector3(0.1205f, 0.035f + i * 0.015f, 0.02f), new Vector3(0.002f, 0.004f, 0.12f), panel, false, false);
                for (int i = 0; i < 7; i++) Box("VentT" + i, psu, new Vector3(-0.06f + i * 0.02f, 0.1405f, 0.04f), new Vector3(0.006f, 0.002f, 0.1f), panel, false, false);
                // 2. old oscilloscope in front of it
                var sc = Group("Oscilloscope", desk).transform; sc.localPosition = new Vector3(-0.58f, 0.76f, -0.08f); sc.localRotation = Quaternion.Euler(0, 14f, 0);
                Box("Case", sc, new Vector3(0, 0.085f, 0), new Vector3(0.3f, 0.17f, 0.26f), scopeGrey, false, false);
                Box("Bezel", sc, new Vector3(-0.04f, 0.09f, -0.131f), new Vector3(0.17f, 0.12f, 0.004f), panel, false, false);
                Box("Screen", sc, new Vector3(-0.04f, 0.095f, -0.134f), new Vector3(0.13f, 0.09f, 0.002f), lcd, false, false);
                var trace = EmissiveMat("ScopeTrace", new Color(0.05f, 0.2f, 0.08f), new Color(0.2f, 0.9f, 0.35f) * 0.6f);
                for (int i = 0; i < 12; i++)
                {
                    float x0 = -0.095f + i * 0.0095f, y0 = 0.095f + Mathf.Sin(i * 0.9f) * 0.018f, y1 = 0.095f + Mathf.Sin((i + 1) * 0.9f) * 0.018f;
                    float ang = Mathf.Atan2(y1 - y0, 0.0095f) * Mathf.Rad2Deg, len = Mathf.Sqrt(0.0095f * 0.0095f + (y1 - y0) * (y1 - y0));
                    Box("Trace" + i, sc, new Vector3(x0 + 0.00475f, (y0 + y1) * 0.5f, -0.1352f), new Vector3(len, 0.0012f, 0.0004f), trace, false, false, new Vector3(0, 0, ang));
                }
                for (int i = 0; i < 6; i++) Prim(PrimitiveType.Cylinder, "Knob" + i, sc, new Vector3(0.08f + (i % 2) * 0.04f, 0.04f + (i / 2) * 0.045f, -0.134f), new Vector3(0.018f, 0.006f, 0.018f), panel, new Vector3(90, 0, 0), false, false);
                Box("FrontPanel", sc, new Vector3(0.1f, 0.085f, -0.1305f), new Vector3(0.09f, 0.15f, 0.002f), panel, false, false);
                Box("TrimT", sc, new Vector3(0, 0.171f, -0.124f), new Vector3(0.305f, 0.008f, 0.014f), panel, false, false);
                Box("Handle", sc, new Vector3(0, 0.185f, 0.0f), new Vector3(0.22f, 0.012f, 0.02f), panel, false, false);
                for (int i = 0; i < 2; i++) Prim(PrimitiveType.Cylinder, "BNC" + i, sc, new Vector3(-0.09f + i * 0.06f, 0.018f, -0.134f), new Vector3(0.014f, 0.006f, 0.014f), steel, new Vector3(90, 0, 0), false, false);
                for (int i = 0; i < 5; i++) Box("Btn" + i, sc, new Vector3(-0.11f + i * 0.035f, 0.032f, -0.133f), new Vector3(0.018f, 0.008f, 0.004f), i == 4 ? jackRed : steel, false, false);
                for (int i = 0; i < 8; i++) Box("Vent" + i, sc, new Vector3(0.1505f, 0.04f + i * 0.014f, 0.03f), new Vector3(0.002f, 0.004f, 0.16f), panel, false, false);
                // 3. spray cans and bottles
                NBPolyHaven.Place("spray_paint_bottles", desk, new Vector3(-0.36f, 0.76f, 0.14f), 23f, 0.19f, 0f, "SprayCans");   // cans ~19 cm tall
                // 4. the yellow drill lying on its side, a roll of tape by it
                var drill = NBPolyHaven.Place("Drill_01", desk, new Vector3(-0.3f, 0.76f, -0.12f), 0f, 0f, 0.24f, "DeskDrill");
                if (drill != null)
                {
                    // lay it down: tip it over its longest horizontal axis so the handle points along the desk
                    var dbb = WorldBounds(drill);
                    Vector3 axis = dbb.size.x >= dbb.size.z ? Vector3.right : Vector3.forward;
                    drill.transform.rotation = Quaternion.Euler(0f, 62f, 0f) * Quaternion.AngleAxis(90f, axis) * drill.transform.rotation;
                    Debug.Log($"NBDRILL size before {dbb.size} after {WorldBounds(drill).size}");
                }
                NBPolyHaven.Place("measuring_tape_01", desk, new Vector3(-0.17f, 0.76f, 0.12f), 23f, 0f, 0.07f, "DeskTape");
                // 5. the green cutting mat in the middle, screwdrivers and parts on it
                Box("CuttingMat", desk, new Vector3(0.05f, 0.762f, 0.0f), new Vector3(0.6f, 0.003f, 0.45f), CuttingMatMat(), false, false, new Vector3(0, -3, 0));
                NBPolyHaven.Place("screwdrivers_02", desk, new Vector3(0.0f, 0.764f, 0.06f), 71f, 0f, 0.19f, "Screwdrivers");
                Box("MatBracket", desk, new Vector3(-0.1f, 0.768f, -0.08f), new Vector3(0.12f, 0.006f, 0.03f), Mat("ArmAlu", new Color(0.55f, 0.56f, 0.58f), 0.7f, 0.3f), false, false, new Vector3(0, 57f, 0));
                // 6. schematics at the front edge with the pliers on top
                Box("Schematic1", desk, new Vector3(0.12f, 0.765f, -0.24f), new Vector3(0.297f, 0.001f, 0.21f), paperD, false, false, new Vector3(0, 8f, 0));
                Box("Schematic2", desk, new Vector3(0.3f, 0.766f, -0.22f), new Vector3(0.297f, 0.001f, 0.21f), paperD, false, false, new Vector3(0, -11f, 0));
                PlaceTool("pliers", desk, new Vector3(0.2f, 0.767f, -0.25f), 152f, 0.17f, "DeskPliers");
                // 7. a few loose sticky notes
                var nc = new[] { new Color(0.95f, 0.88f, 0.45f), new Color(0.95f, 0.6f, 0.7f), new Color(0.6f, 0.85f, 0.95f) };
                for (int i = 0; i < 4; i++) Box("DeskNote" + i, desk, new Vector3(-0.15f + i * 0.17f, 0.7615f, -0.29f + (i % 2) * 0.03f), new Vector3(0.075f, 0.001f, 0.075f), Mat("DeskNote" + (i % 3), nc[i % 3] * 0.68f, 0f, 0.04f), false, false, new Vector3(0, i * 23f - 20f, 0));
                // 9. the mug by the wall, 11. two servos by the laptop, 10. the rocker power-switch box on the front-right corner
                if (NBGen.Place("GenProps", "Mug", desk, new Vector3(0.48f, 0.76f, 0.15f), 210f, 0.085f, 0f, "Mug") == null)
                    Prim(PrimitiveType.Cylinder, "Mug", desk, new Vector3(0.48f, 0.81f, 0.15f), new Vector3(0.08f, 0.05f, 0.08f), paintGrey, default, false, false);
                var sw = Group("SwitchBox", desk).transform; sw.localPosition = new Vector3(0.86f, 0.76f, -0.24f); sw.localRotation = Quaternion.Euler(0, -18f, 0);
                Box("Body", sw, new Vector3(0, 0.03f, 0), new Vector3(0.1f, 0.06f, 0.08f), panel, false, false);
                Box("Rocker", sw, new Vector3(0, 0.064f, 0), new Vector3(0.03f, 0.01f, 0.02f), Mat("RockerBlack", new Color(0.03f, 0.03f, 0.03f), 0f, 0.35f), false, false, new Vector3(12f, 0, 0));
                // a strip of marked masking tape on the box front (baked texture, not floating text)
                var swLbl = GameObject.CreatePrimitive(PrimitiveType.Quad); Object.DestroyImmediate(swLbl.GetComponent<Collider>()); swLbl.name = "Label_QUVVAT"; swLbl.transform.SetParent(sw, false);
                swLbl.transform.localPosition = new Vector3(0, 0.038f, -0.0408f); swLbl.transform.localScale = new Vector3(0.07f, 0.022f, 1f);
                { var lt = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/NightBuild/Resources/Signs/NB_Label_quvvat.png"); var lm = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "NB_Label_quvvat" }; if (lt != null) lm.SetTexture("_BaseMap", lt); lm.SetFloat("_Smoothness", 0.1f); swLbl.GetComponent<MeshRenderer>().sharedMaterial = SaveMat(lm, "NB_Label_quvvat"); }
            }
            // under the desk: an open shelf with a box and a yellow bin (on the floor here: the snap would lift them onto the top)
            NBPolyHaven.Place("cardboard_box_01", rt, desk.position + new Vector3(-0.5f, 0f, 0.05f), 8f, 0f, 0.4f, "UnderDeskBox");
            Box("YellowBin", rt, desk.position + new Vector3(0.1f, 0.11f, 0.05f), new Vector3(0.38f, 0.22f, 0.28f), Mat("BinYellow", new Color(0.75f, 0.6f, 0.08f), 0f, 0.3f), false, false, new Vector3(0, -6f, 0));

            if (deskModel != null) SnapOntoTable(desk, deskModel);
            // the QUVVAT switch box hung half off the table edge: keep it fully on the top, 3 cm in from every edge
            {
                var swT = desk.Find("SwitchBox");
                if (swT != null && deskModel != null)
                {
                    Bounds tb = new Bounds(deskModel.transform.position, Vector3.zero); bool any = false;
                    foreach (var r in deskModel.GetComponentsInChildren<Renderer>()) { if (!any) { tb = r.bounds; any = true; } else tb.Encapsulate(r.bounds); }
                    Bounds sb = new Bounds(swT.position, Vector3.zero); bool sAny = false;
                    foreach (var r in swT.GetComponentsInChildren<MeshRenderer>()) { if (!sAny) { sb = r.bounds; sAny = true; } else sb.Encapsulate(r.bounds); }
                    if (any && sAny)
                    {
                        Vector3 shift = Vector3.zero; const float m = 0.03f;
                        if (sb.max.x > tb.max.x - m) shift.x = tb.max.x - m - sb.max.x; if (sb.min.x < tb.min.x + m) shift.x = tb.min.x + m - sb.min.x;
                        if (sb.max.z > tb.max.z - m) shift.z = tb.max.z - m - sb.max.z; if (sb.min.z < tb.min.z + m) shift.z = tb.min.z + m - sb.min.z;
                        swT.position += shift;
                        Debug.Log($"NB: switch box kept on the desk, shift {shift}");
                    }
                }
            }
            // ---------- laptop ----------
            var laptop = Group("Laptop").transform;
            laptop.position = new Vector3(-0.08f, 0.76f, 2.5f);  // the film: at the desk's right end, by the robot
            // the modern dark laptop built in Blender (Tools: AssetJobs/laptop); falls back to the Poly Haven one
            var genLaptop = NBGen.Place("GenLaptop", "GenLaptop", laptop, new Vector3(0, 0, 0.02f), 0f, 0f, 0f, "GenLaptop");
            Renderer genScreen = null;
            if (genLaptop != null) foreach (var gr in genLaptop.GetComponentsInChildren<Renderer>(true)) if (gr.name == "Screen") genScreen = gr;
            if (genLaptop != null && genScreen == null) { Object.DestroyImmediate(genLaptop); genLaptop = null; }
            var laptopModel = genLaptop != null ? null : NBPolyHaven.Place("classic_laptop", laptop, Vector3.zero, 0f, 0f, 0.36f);
            Transform screenParent;
            Vector3 screenPos, screenNormal; Vector2 screenSize;
            if (genLaptop != null)
            {
                var sm = genScreen.GetComponent<MeshFilter>().sharedMesh;
                screenNormal = genScreen.transform.TransformDirection(sm.normals[0]).normalized;
                if (Vector3.Dot(screenNormal, Vector3.back) < 0f) screenNormal = -screenNormal;   // toward the user
                screenPos = genScreen.bounds.center;
                screenSize = new Vector2(0.3f, 0.1875f);
                screenParent = Group("ScreenPivot", laptop).transform;
                screenParent.position = screenPos;
                screenParent.rotation = Quaternion.LookRotation(-screenNormal, Vector3.up);
                laptopModel = genLaptop;
                genScreen.enabled = false;   // the game's own screen quad (below) sits on it
            }
            else if (laptopModel != null && NBPolyHaven.FindSubmesh(laptopModel, "screen", out screenPos, out screenNormal, out screenSize, out _))
            {
                // turn the model so its screen faces the player's chair side (-Z)
                float turn = Vector3.SignedAngle(new Vector3(screenNormal.x, 0, screenNormal.z), Vector3.back, Vector3.up);
                laptopModel.transform.localRotation = Quaternion.Euler(0, turn, 0);
                NBPolyHaven.FindSubmesh(laptopModel, "screen", out screenPos, out screenNormal, out screenSize, out _);
                screenParent = Group("ScreenPivot", laptop).transform;
                screenParent.position = screenPos;
                screenParent.rotation = Quaternion.LookRotation(-screenNormal, Vector3.up);
            }
            else
            {
                if (laptopModel != null) Object.DestroyImmediate(laptopModel);
                laptopModel = null;
                screenParent = null; screenSize = Vector2.zero;
            }
            GameObject screen;
            if (laptopModel == null) {
            Box("Base", laptop, new Vector3(0, 0.01f, 0), new Vector3(0.36f, 0.02f, 0.25f), laptopGrey, false, false);
            Box("Keyboard", laptop, new Vector3(0, 0.0205f, -0.02f), new Vector3(0.3f, 0.002f, 0.12f), blackPlastic, false, false);
            var hinge = Group("Hinge", laptop).transform;
            hinge.localPosition = new Vector3(0, 0.02f, 0.12f);
            hinge.localEulerAngles = new Vector3(-12f, 0, 0);
            Box("Lid", hinge, new Vector3(0, 0.125f, 0.006f), new Vector3(0.36f, 0.25f, 0.012f), laptopGrey, false, false);
            screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "LaptopScreen";
            screen.transform.SetParent(hinge, false);
            screen.transform.localPosition = new Vector3(0, 0.128f, -0.0005f);
            screen.transform.localScale = new Vector3(0.33f, 0.21f, 1f);
            screenParent = hinge; }
            else
            {
                // emissive quad just in front of the real laptop's screen (a quad's visible face is its -Z)
                screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
                screen.name = "LaptopScreen";
                screen.transform.SetParent(screenParent, false);
                screen.transform.localPosition = new Vector3(0, 0, -0.002f);
                screen.transform.localScale = genLaptop != null ? new Vector3(screenSize.x, screenSize.y, 1f) : new Vector3(screenSize.x * 0.92f, screenSize.y * 0.9f, 1f);
            }
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            var screenRenderer = screen.GetComponent<Renderer>();
            screenRenderer.sharedMaterial = screenMat;
            var screenCentre = Group("ScreenCentre", screen.transform.parent).transform;
            screenCentre.position = screen.transform.position - screen.transform.forward * 0.008f;
            var laptopLight = MakeLight("LaptopLight", laptop, LightType.Point, new Vector3(0, 0.09f, -0.16f), new Color(0.85f, 0.9f, 1f), 0.12f, 0.9f, LightShadows.None);   // low, in front of the keys: lights hands and keyboard, not the screen

            // ---------- desk lamp ----------
            var lamp = Group("DeskLamp").transform;
            lamp.position = new Vector3(0.0f, 0.76f, 2.74f);   // clamped at the desk's back-right corner, reaching toward the robot   // close to the stool: the shade looms big in the top-left like the film
            Vector3 aim = new Vector3(0.3f, 1.2f, 2.9f);   // the head faces the note wall and UNIT-7: the wall floods white, like the film   // the pool floods the note wall and the desk; UNIT-7 sits at its edge like the film   // the pool takes in the desk corner and UNIT-7 in its chair   // between the keyboard and UNIT-7: both sit in the one pool of light
            Vector3 headP = new Vector3(-0.15f, 0.55f, -0.2f);
            float bulbOffset = 0.07f, bulbSize = 0.05f;
            var lampModel = NBPolyHaven.Place("desk_lamp_arm_01", lamp, Vector3.zero, 0f, 0.74f);
            if (lampModel != null)
            {
                // a white enamelled architect lamp, not the orange one the scan came with
                var lampWhite = Mat("LampWhite", new Color(0.86f, 0.87f, 0.88f), 0.1f, 0.55f);
                lampWhite.EnableKeyword("_EMISSION"); lampWhite.SetColor("_EmissionColor", new Color(0.06f, 0.06f, 0.06f));   // the enamel shade reads near-white under its own bulb
                foreach (var lr in lampModel.GetComponentsInChildren<Renderer>(true))
                {
                    var lms = lr.sharedMaterials;
                    for (int i = 0; i < lms.Length; i++) if (lms[i] != null && !lms[i].name.ToLowerInvariant().Contains("light")) lms[i] = lampWhite;
                    lr.sharedMaterials = lms;
                }
            }
            if (lampModel != null && NBPolyHaven.FindSubmesh(lampModel, "light", out var bulbW, out _, out _, out _))
            {
                // turn the lamp so its head reaches toward the aim point, then pivot the lights at its bulb
                Vector3 reach = lamp.InverseTransformPoint(bulbW); reach.y = 0;
                Vector3 want = lamp.InverseTransformPoint(aim); want.y = 0;
                lampModel.transform.localRotation = Quaternion.Euler(0, Vector3.SignedAngle(reach, want, Vector3.up), 0);
                NBPolyHaven.FindSubmesh(lampModel, "light", out bulbW, out _, out _, out _);
                headP = lamp.InverseTransformPoint(bulbW);
                bulbOffset = 0f; bulbSize = 0.03f;
            }
            else if (lampModel != null) { Object.DestroyImmediate(lampModel); lampModel = null; }
            if (lampModel == null)
            {
                Prim(PrimitiveType.Cylinder, "Base", lamp, new Vector3(0, 0.012f, 0), new Vector3(0.16f, 0.012f, 0.16f), lampMetal, default, false, false);
                Vector3 elbowP = new Vector3(-0.05f, 0.42f, 0.05f);
                Rod("ArmLower", lamp, new Vector3(0, 0.02f, 0), elbowP, 0.008f, lampMetal, false, false);
                Rod("ArmUpper", lamp, elbowP, headP, 0.008f, lampMetal, false, false);
                Prim(PrimitiveType.Sphere, "Joint", lamp, elbowP, Vector3.one * 0.03f, lampMetal, default, false, false);
            }
            // head pivot points from the head toward the desk front / room
            var lampHead = Group("LampHead", lamp).transform;
            lampHead.localPosition = headP;
            Vector3 headWorld = lamp.TransformPoint(headP);
            lampHead.rotation = Quaternion.LookRotation((aim - headWorld).normalized, Vector3.up);
            if (lampModel == null)
            {
                Prim(PrimitiveType.Cylinder, "Shade", lampHead, new Vector3(0, 0, 0.03f), new Vector3(0.13f, 0.06f, 0.13f), lampMetal, new Vector3(90, 0, 0), false, false);
                Prim(PrimitiveType.Cylinder, "ShadeBack", lampHead, new Vector3(0, 0, -0.04f), new Vector3(0.07f, 0.03f, 0.07f), lampMetal, new Vector3(90, 0, 0), false, false);
            }
            var bulb = Prim(PrimitiveType.Sphere, "Bulb", lampHead, new Vector3(0, 0, bulbOffset), Vector3.one * bulbSize, bulbMat, default, false, false);
            var spot = MakeLight("LampSpot", lampHead, LightType.Spot, new Vector3(0, 0, bulbOffset + 0.02f), new Color(1f, 0.98f, 0.95f), 0.95f, 5.5f, LightShadows.Soft);   // THE key light, white like the film   // one key light; the pool falls off to black ~1.5 m away
            spot.spotAngle = 120f;
            spot.innerSpotAngle = 35f;   // long soft falloff, no hard-edged pool
            spot.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High;
            spot.shadowBias = 0.12f; spot.shadowNormalBias = 0.8f;   // flat painted walls showed shadow-acne stripes
            spot.transform.localRotation = Quaternion.identity;
            var bulbLight = MakeLight("LampGlow", lampHead, LightType.Point, new Vector3(0, 0, bulbOffset - 0.04f), new Color(1f, 0.97f, 0.92f), 0.18f, 1.1f, LightShadows.None);
            var beamMeshPath = MeshDir + "/NB_BeamCone.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(beamMeshPath) != null) AssetDatabase.DeleteAsset(beamMeshPath);
            var cone = ConeMesh(1.3f, 0.8f, 48);
            AssetDatabase.CreateAsset(cone, beamMeshPath);
            var beam = new GameObject("LampBeam");
            beam.transform.SetParent(lampHead, false);
            beam.transform.localPosition = new Vector3(0, 0, bulbOffset + 0.01f);
            beam.AddComponent<MeshFilter>().sharedMesh = cone;
            var beamR = beam.AddComponent<MeshRenderer>();
            beamR.sharedMaterial = beamMat;
            beamR.shadowCastingMode = ShadowCastingMode.Off;
            beamR.receiveShadows = false;
            beam.SetActive(false); // the hard-edged fake cone read as a flat sheet in play; real light only

            // ---------- robot chair (SW corner) ----------
            float chairYaw = YawTo(ChairPos, PlayerStart);
            var chair = Group("RobotChair").transform;
            chair.position = ChairPos;
            chair.rotation = Quaternion.Euler(0, chairYaw, 0);
            Box("Seat", chair, new Vector3(0, 0.45f, 0), new Vector3(0.46f, 0.04f, 0.46f), wood);
            foreach (var p in new[] { new Vector3(-0.2f, 0, -0.2f), new Vector3(0.2f, 0, -0.2f), new Vector3(-0.2f, 0, 0.2f), new Vector3(0.2f, 0, 0.2f) })
                Box("Leg", chair, p + new Vector3(0, 0.215f, 0), new Vector3(0.035f, 0.43f, 0.035f), woodDark);
            Box("BackL", chair, new Vector3(-0.2f, 0.72f, -0.21f), new Vector3(0.035f, 0.52f, 0.035f), woodDark);
            Box("BackR", chair, new Vector3(0.2f, 0.72f, -0.21f), new Vector3(0.035f, 0.52f, 0.035f), woodDark);
            Box("BackRail1", chair, new Vector3(0, 0.9f, -0.21f), new Vector3(0.44f, 0.08f, 0.025f), wood);
            Box("BackRail2", chair, new Vector3(0, 0.68f, -0.21f), new Vector3(0.44f, 0.05f, 0.025f), wood);
            // the chair and orange power cable made with UNIT-7 v3 in Blender (the cable's end meets the robot's lower back)
            if (NBGen.Place("UNIT7Props", "Props", chair, Vector3.zero, 180f, 0f, 0f, "ChairV3", true, new[] { "Chair", "OrangeCable" }) != null)
            {
                foreach (Transform c in chair) if (c.name != "ChairV3") { var cr = c.GetComponent<Renderer>(); if (cr != null) cr.enabled = false; }
                // warm worn wood like the film's chair, and a saturated orange power cable
                foreach (var cr in chair.Find("ChairV3").GetComponentsInChildren<Renderer>(true))
                    foreach (var cm in cr.sharedMaterials)
                    {
                        if (cm == null) continue;
                        string cn = cm.name.ToLowerInvariant();
                        if (cn.Contains("chair")) { cm.SetColor("_BaseColor", new Color(0.95f, 0.62f, 0.38f)); cm.SetFloat("_Smoothness", 0.35f); EditorUtility.SetDirty(cm); }
                        if (cn.Contains("cable")) { cm.SetColor("_BaseColor", new Color(1f, 0.5f, 0.12f)); cm.EnableKeyword("_EMISSION"); cm.SetColor("_EmissionColor", Color.black); EditorUtility.SetDirty(cm); }
                    }
            }

            // ---------- shelves (west wall) ----------
            var shelves = Group("Shelves").transform;
            shelves.position = new Vector3(-2.22f, 0, 0.7f);
            shelves.rotation = Quaternion.Euler(0, 90, 0); // facing +X (into room)
            var shelfModel = NBPolyHaven.Place("steel_frame_shelves_01", shelves, Vector3.zero, 0f, 2.0f);
            if (shelfModel != null) { NBPolyHaven.AddMeshColliders(shelfModel); FillModelShelves(shelfModel, shelves, cardboard, paintRed, paintBlue, paintGrey); }
            else {
            foreach (var x in new[] { -0.8f, 0.8f })
                foreach (var z in new[] { -0.2f, 0.2f })
                    Box("Post", shelves, new Vector3(x, 1f, z), new Vector3(0.04f, 2f, 0.04f), darkMetal);
            var rnd = new System.Random(5);
            for (int s = 0; s < 4; s++)
            {
                float y = 0.15f + s * 0.55f;
                Box("Board" + s, shelves, new Vector3(0, y, 0), new Vector3(1.66f, 0.03f, 0.44f), woodDark);
                float x = -0.72f;
                while (x < 0.7f)
                {
                    int kind = rnd.Next(4);
                    float w;
                    if (kind == 0)
                    {
                        w = 0.18f + (float)rnd.NextDouble() * 0.2f; float h = 0.14f + (float)rnd.NextDouble() * 0.25f;
                        Box("Box", shelves, new Vector3(x + w / 2, y + 0.015f + h / 2, (float)(rnd.NextDouble() - 0.5) * 0.08f), new Vector3(w, h, 0.3f), cardboard, true, true, new Vector3(0, (float)(rnd.NextDouble() - 0.5) * 10f, 0));
                    }
                    else if (kind == 1)
                    {
                        w = 0.16f; var m = rnd.Next(3) == 0 ? paintRed : (rnd.Next(2) == 0 ? paintBlue : paintGrey);
                        Prim(PrimitiveType.Cylinder, "PaintCan", shelves, new Vector3(x + 0.08f, y + 0.015f + 0.09f, 0), new Vector3(0.16f, 0.09f, 0.16f), m);
                    }
                    else if (kind == 2)
                    {
                        w = 0.12f;
                        Box("Board", shelves, new Vector3(x + 0.06f, y + 0.1f, -0.05f), new Vector3(0.1f, 0.18f, 0.012f), pcbGreen, false, true, new Vector3(0, 0, (float)(rnd.NextDouble() - 0.5) * 20f));
                    }
                    else w = 0.1f + (float)rnd.NextDouble() * 0.15f; // gap
                    x += w + 0.03f;
                }
            }
            }
            // spare robot parts on the floor next to the shelves
            Prim(PrimitiveType.Sphere, "SpareHead", rt, new Vector3(-2.22f, 0.11f, -0.15f), new Vector3(0.22f, 0.24f, 0.22f), Mat("RobotSkinSpare", new Color(0.32f, 0.31f, 0.29f), 0f, 0.15f), new Vector3(0, 30, 70));
            Rod("SpareArm", rt, new Vector3(-1.9f, 0.02f, -1.0f), new Vector3(-1.6f, 0.02f, -0.75f), 0.016f, darkMetal);

            // workbench / boxes near east wall
            if (false)
            {
                Collide(NBPolyHaven.Place("cardboard_box_01", rt, new Vector3(2.05f, 0f, -0.8f), 12f, 0.5f, 0f, "Crate1"));
                Collide(NBPolyHaven.Place("cardboard_box_01", rt, new Vector3(2.1f, 0.5f, -0.78f), -8f, 0.34f, 0f, "Crate2"));
                Collide(NBPolyHaven.Place("cardboard_box_01", rt, new Vector3(2.02f, 0f, -0.2f), 30f, 0.36f, 0f, "Crate3"));
            }
            else if (false)
            {
                Box("Crate1", rt, new Vector3(2.1f, 0.25f, -0.8f), new Vector3(0.5f, 0.5f, 0.5f), cardboard, true, true, new Vector3(0, 12, 0));
                Box("Crate2", rt, new Vector3(2.15f, 0.65f, -0.78f), new Vector3(0.4f, 0.3f, 0.4f), cardboard, true, true, new Vector3(0, -8, 0));
                Box("Crate3", rt, new Vector3(2.0f, 0.2f, -0.2f), new Vector3(0.45f, 0.4f, 0.55f), cardboard, true, true, new Vector3(0, 30, 0));
            }
            // (crates, tool chest and plastic crate removed: the film's room is sparse, cables and paper on bare concrete)

            // floor cables
            Rod("FloorCable1", rt, new Vector3(-0.4f, 0.01f, 2.9f), new Vector3(0.2f, 0.01f, 0.5f), 0.008f, cable);
            Rod("FloorCable2", rt, new Vector3(0.2f, 0.01f, 0.5f), new Vector3(-1.2f, 0.01f, -1.6f), 0.008f, cable);
            // Blender-built floor dressing (AssetJobs/props): coiled cables, the orange power cable to UNIT-7, paper balls, power strip
            if (NBGen.Has("GenProps", "OrangeCable"))
            {
                NBGen.Place("GenProps", "PowerStrip", rt, new Vector3(-0.3f, 0f, 2.9f), 4f, 0f, 0f, "PowerStrip");   // under the desk, against the wall
                NBGen.Place("GenProps", "CableCoil_A", rt, new Vector3(-0.55f, 0f, 1.25f), 20f, 0f, 0f, "CableCoilA");
                NBGen.Place("GenProps", "CableCoil_B", rt, new Vector3(1.3f, 0f, 0.85f), 70f, 0f, 0f, "CableCoilB");
                NBGen.Place("GenProps", "CableCoil_C", rt, new Vector3(-1.45f, 0f, 0.15f), -30f, 0f, 0f, "CableCoilC");
                NBGen.Place("GenProps", "CableCoil_A", rt, new Vector3(0.75f, 0f, 2.75f), 140f, 0f, 0f, "CableCoilD");
                NBGen.Place("GenProps", "PaperBall_A", rt, new Vector3(0.05f, 0f, 1.35f), 0f, 0f, 0f, "PaperBall1");
                NBGen.Place("GenProps", "PaperBall_B", rt, new Vector3(0.95f, 0f, 1.6f), 40f, 0f, 0f, "PaperBall2");
                NBGen.Place("GenProps", "PaperBall_C", rt, new Vector3(-0.35f, 0f, 0.85f), 80f, 0f, 0f, "PaperBall3");
                NBGen.Place("GenProps", "PaperBall_A", rt, new Vector3(1.25f, 0f, 1.95f), 150f, 0f, 0f, "PaperBall4");
                NBGen.Place("GenProps", "PaperBall_C", rt, new Vector3(-0.95f, 0.76f, 2.82f), 10f, 0f, 0f, "PaperBallDesk");
                NBGen.Place("GenProps", "CableCoil_A", rt, new Vector3(0.35f, 0f, -1.85f), 60f, 0f, 0f, "CableCoilE");
                NBGen.Place("GenProps", "CableCoil_C", rt, new Vector3(-1.6f, 0f, -1.7f), 200f, 0f, 0f, "CableCoilF");
                NBGen.Place("GenProps", "CableCoil_B", rt, new Vector3(0.5f, 0f, -0.35f), 110f, 0f, 0f, "CableCoilG");
                NBGen.Place("GenProps", "PaperBall_B", rt, new Vector3(-0.4f, 0f, -2.05f), 0f, 0f, 0f, "PaperBall5");
                NBGen.Place("GenProps", "PaperBall_A", rt, new Vector3(0.7f, 0f, -1.4f), 0f, 0f, 0f, "PaperBall6");
                // the film's floor: black cable coils everywhere in the dark half of the room
                var coilSpots = new[] { new Vector3(1.9f, 0f, 1.2f), new Vector3(2.0f, 0f, 0.3f), new Vector3(1.4f, 0f, 0.05f), new Vector3(0.9f, 0f, 0.6f), new Vector3(2.05f, 0f, -0.5f), new Vector3(1.75f, 0f, -1.6f), new Vector3(-0.9f, 0f, -0.6f), new Vector3(-1.9f, 0f, 1.1f), new Vector3(0.1f, 0f, -0.9f), new Vector3(-1.2f, 0f, 0.6f) };
                string[] coilNames = { "CableCoil_A", "CableCoil_B", "CableCoil_C" };
                // black rubber with a faint sheen, so the coils read in the dark like the film's
                var rubber = Mat("CoilRubber", new Color(0.035f, 0.035f, 0.037f), 0f, 0.3f);
                var rng = new System.Random(214);
                var coilPts = new List<Vector3>(coilSpots);
                for (int tries = 0; coilPts.Count < 30 && tries < 400; tries++)
                {
                    var p = new Vector3((float)rng.NextDouble() * 4.0f - 2.0f, 0f, (float)rng.NextDouble() * 4.6f - 2.5f);
                    if (p.z > 1.6f && p.x < 0.4f) continue;                       // the desk and the player's chair
                    if (Mathf.Abs(p.x - 1.2f) < 0.45f && Mathf.Abs(p.z + 0.75f) < 1.0f) continue;   // under the folding table
                    if (p.x > 1.7f && p.z > -2.6f && p.z < -1.2f) continue;      // the door
                    bool near = false; foreach (var q in coilPts) if ((q - p).sqrMagnitude < 0.5f * 0.5f) { near = true; break; }
                    if (!near) coilPts.Add(p);
                }
                for (int ci = 0; ci < coilPts.Count; ci++)
                {
                    var g = NBGen.Place("GenProps", coilNames[ci % 3], rt, coilPts[ci], ci * 47f + (float)rng.NextDouble() * 30f, 0f, 0f, "FloorCoil" + ci);
                    if (g != null) foreach (var rr in g.GetComponentsInChildren<Renderer>()) { var ms = rr.sharedMaterials; for (int k = 0; k < ms.Length; k++) ms[k] = rubber; rr.sharedMaterials = ms; }
                }
            }
            else
            {
                Rod("FloorCable3", rt, new Vector3(-1.2f, 0.01f, -1.6f), new Vector3(-1.85f, 0.01f, -2.1f), 0.008f, orangeCable);
                Rod("FloorCable4", rt, new Vector3(0.3f, 0.01f, 2.9f), new Vector3(0.5f, 0.01f, 0.9f), 0.01f, orangeCable);
            }
            Rod("FloorCable5", rt, new Vector3(-0.4f, 0.01f, 2.9f), new Vector3(-1.4f, 0.01f, 1.2f), 0.007f, cable);

            {
                // the film's dark right half: steel shelving with boxes and cables, just past the lamp's reach
                var sh2 = Group("ShelvesEast").transform;
                sh2.position = new Vector3(2.2f, 0, 2.15f); sh2.rotation = Quaternion.Euler(0, -90, 0);
                var m2 = NBPolyHaven.Place("steel_frame_shelves_01", sh2, Vector3.zero, 0f, 2.0f);
                if (m2 != null) { NBPolyHaven.AddMeshColliders(m2); FillModelShelves(m2, sh2, cardboard, paintRed, paintBlue, paintGrey); }
                // the rest of the room is shelving too: crammed, dark, boxes and coils that barely read
                var extra = new (string n, Vector3 p, float r)[] {
                    ("ShelvesSouthA", new Vector3(-1.3f, 0, -2.75f), 0f), ("ShelvesSouthB", new Vector3(1.15f, 0, -2.75f), 0f),   // 3 cm off the wall: the audit found the frame and a crate 1.5-2.3 cm inside it
                    ("ShelvesWestB", new Vector3(-2.22f, 0, -1.55f), 90f), ("ShelvesEastB", new Vector3(2.2f, 0, -0.1f), -90f) };
                foreach (var e in extra)
                {
                    var g = Group(e.n).transform; g.position = e.p; g.rotation = Quaternion.Euler(0, e.r, 0);
                    var m = NBPolyHaven.Place("steel_frame_shelves_01", g, Vector3.zero, 0f, 2.0f);
                    if (m != null) { NBPolyHaven.AddMeshColliders(m); FillModelShelves(m, g, cardboard, paintRed, paintBlue, paintGrey); }
                }
            }
            // ---------- workshop clutter (Poly Haven, CC0) ----------
            BuildClutter(rt);
            Declutter(rt.root);

            // ---------- sticky notes ----------
            var notes = Group("StickyNotes").transform;
            const float note = 0.076f * 0.6f;
            if (!NBGen.Has("GenNotes", "GenNotes")) AddStickyWall(notes, "Notes_BehindDesk", new Vector3(0.4f, 0.95f, RoomD / 2 - 0.005f), Vector3.back, 2.6f, 1.5f, 260, 11, note);
            AddStickyWall(notes, "Notes_ByChair", new Vector3(-RoomW / 2 + 0.005f, 1.0f, 1.9f), Vector3.right, 1.6f, 1.5f, 380, 23, note);
            if (NBGen.Has("GenNotes", "GenNotes"))
            {
                // Blender-built dense sticky-note sheets (handwritten, curled corners): behind UNIT-7 and above the desk
                NBGen.Place("GenNotes", "GenNotes", notes, new Vector3(RoomW / 2 - 0.003f, 1.3f, 2.05f), 90f, 0f, 0f, "Notes_EastWall", true);
                NBGen.Place("GenNotes", "GenNotes", notes, new Vector3(-0.55f, 1.45f, RoomD / 2 - 0.003f), 0f, 0f, 0f, "Notes_DeskWall", true);
                // the film's wall: hundreds of pastel notes, densest around the lamp
                AddStickyWall(notes, "Notes_DenseDesk", new Vector3(-0.3f, 0.95f, RoomD / 2 - 0.009f), Vector3.back, 4.4f, 2.0f, 1500, 41, note);   // the film: notes over most of the wall
                AddStickyWall(notes, "Notes_DenseLamp", new Vector3(0.25f, 0.95f, RoomD / 2 - 0.012f), Vector3.back, 1.5f, 1.5f, 260, 77, note);   // thickest right by the lamp and behind UNIT-7
                AddStickyWall(notes, "Notes_DenseEast", new Vector3(RoomW / 2 - 0.009f, 1.25f, 1.95f), Vector3.left, 1.8f, 1.7f, 520, 57, note);
            }
            else AddStickyWall(notes, "Notes_EastWall", new Vector3(RoomW / 2 - 0.005f, 1.15f, 2.1f), Vector3.left, 1.9f, 1.3f, 230, 37, note);   // behind UNIT-7

            // ---------- other lights ----------
            var lights = Group("Lights").transform;
            var tube = Group("FluoTube", lights).transform;
            tube.position = new Vector3(-1.6f, RoomH - 0.12f, 0.7f);
            Box("TubeHousing", tube, new Vector3(0, 0.03f, 0), new Vector3(0.12f, 0.04f, 1.25f), darkMetal, false, false);
            Prim(PrimitiveType.Cylinder, "Tube", tube, Vector3.zero, new Vector3(0.035f, 0.6f, 0.035f), tubeMat, new Vector3(90, 0, 0), false, false);
            var tubeLight = MakeLight("TubeLight", tube, LightType.Point, new Vector3(0, -0.45f, 0), new Color(0.75f, 0.85f, 0.95f), 0.08f, 3.2f, LightShadows.None);

            // moonlight: a small frosted window high on the east wall, a soft shadowed spot through it.
            // It never changes, so it is the only light baked into the probes (Mixed, baked indirect).
            var win = Group("MoonWindow", rt).transform;
            win.position = new Vector3(RoomW / 2 - 0.01f, 2.1f, -0.45f); // clear of the house door (z -2.46..-1.44) and the fuse box (z 0.95)
            win.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            // outside: a dark night sky gradient with a far sodium streetlight glow
            var nightTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "NB_NightOutside", wrapMode = TextureWrapMode.Clamp };
            for (int yy = 0; yy < 64; yy++)
                for (int xx = 0; xx < 64; xx++)
                {
                    float v = yy / 63f;
                    Color c = Color.Lerp(new Color(0.02f, 0.025f, 0.04f), new Color(0.09f, 0.12f, 0.2f), v);
                    float d = Vector2.Distance(new Vector2(xx / 63f, v), new Vector2(0.78f, 0.28f));
                    c += new Color(0.9f, 0.55f, 0.2f) * Mathf.Exp(-d * d * 60f) * 0.35f;
                    nightTex.SetPixel(xx, yy, c);
                }
            nightTex.Apply();
            string ntPath = MatDir + "/NB_NightOutside.asset";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(ntPath) != null) AssetDatabase.DeleteAsset(ntPath);
            AssetDatabase.CreateAsset(nightTex, ntPath);
            var outside = new Material(NBMat.UnlitShader());
            outside.SetTexture("_BaseMap", nightTex); outside.SetColor("_BaseColor", Color.white * 1.4f);
            outside = SaveMat(outside, "NB_WindowOutside");
            var sky = Prim(PrimitiveType.Quad, "Outside", win, new Vector3(0, 0, 0.0015f), new Vector3(0.72f, 0.42f, 1f), outside, new Vector3(0, 180, 0), false);
            sky.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var glass = new Material(Lit());
            glass.SetFloat("_Surface", 1f); glass.SetFloat("_Blend", 0f);
            glass.SetColor("_BaseColor", new Color(0.55f, 0.6f, 0.62f, 0.28f)); glass.SetFloat("_Smoothness", 0.55f);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); glass.SetFloat("_ZWrite", 0f);
            glass.SetOverrideTag("RenderType", "Transparent"); glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); glass.renderQueue = (int)RenderQueue.Transparent;
            glass = SaveMat(glass, "NB_WindowGlass");
            var pane = Prim(PrimitiveType.Quad, "DirtyGlass", win, new Vector3(0, 0, 0.004f), new Vector3(0.7f, 0.4f, 1f), glass, new Vector3(0, 180, 0), false);
            pane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box("MullionH", win, new Vector3(0, 0, 0.015f), new Vector3(0.7f, 0.022f, 0.03f), darkMetal, false);
            Box("Sill", win, new Vector3(0, -0.245f, 0.06f), new Vector3(0.84f, 0.03f, 0.14f), darkMetal, false);
            Box("FrameTop", win, new Vector3(0, 0.215f, 0.02f), new Vector3(0.78f, 0.035f, 0.05f), darkMetal, false);
            Box("FrameBottom", win, new Vector3(0, -0.215f, 0.03f), new Vector3(0.78f, 0.035f, 0.07f), darkMetal, false);
            Box("FrameL", win, new Vector3(-0.375f, 0, 0.02f), new Vector3(0.035f, 0.46f, 0.05f), darkMetal, false);
            Box("FrameR", win, new Vector3(0.375f, 0, 0.02f), new Vector3(0.035f, 0.46f, 0.05f), darkMetal, false);
            Box("Mullion", win, new Vector3(0, 0, 0.015f), new Vector3(0.025f, 0.4f, 0.03f), darkMetal, false);
            var moon = MakeLight("Moonlight", win, LightType.Spot, new Vector3(0, 0, 0.12f), new Color(0.74f, 0.77f, 0.84f), 0.7f, 8f, LightShadows.None);   // barely there: the desk lamp is the only real light
            moon.transform.rotation = Quaternion.LookRotation(new Vector3(-1.9f, 0.3f, -1.9f) - moon.transform.position, Vector3.up);
            moon.spotAngle = 95f; moon.innerSpotAngle = 20f;
            moon.lightmapBakeType = LightmapBakeType.Mixed;
            moon.bounceIntensity = 2.5f;
            // a faint visible shaft of moonlight through the glass
            var shaftMat = SaveMat(NBMat.Beam(new Color(0.55f, 0.65f, 0.9f, 0.025f)), "NB_MoonShaft");
            var shaft = new GameObject("MoonShaft");
            shaft.transform.SetParent(moon.transform, false);
            shaft.transform.localPosition = new Vector3(0, 0, -0.05f);
            shaft.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/NB_BeamCone.asset");
            shaft.transform.localScale = new Vector3(0.55f, 0.35f, 2.6f);
            var shaftR = shaft.AddComponent<MeshRenderer>();
            shaftR.sharedMaterial = shaftMat; shaftR.shadowCastingMode = ShadowCastingMode.Off; shaftR.receiveShadows = false;
            shaft.SetActive(false);

            // a bare bulb hanging from the middle of the ceiling: dim, warm, dies with the power
            var hang = Group("HangingBulb", lights).transform;
            hang.position = new Vector3(-0.2f, RoomH, 0.1f);
            Rod("Cord", hang, Vector3.zero, new Vector3(0, -0.62f, 0), 0.004f, cable, false, false);
            Prim(PrimitiveType.Cylinder, "Socket", hang, new Vector3(0, -0.64f, 0), new Vector3(0.035f, 0.025f, 0.035f), blackPlastic, default, false, false);
            var hbMat = EmissiveMat("HangingBulbGlass", new Color(1f, 0.85f, 0.65f), new Color(1f, 0.62f, 0.32f) * 0.05f);   // dead bulb
            Prim(PrimitiveType.Sphere, "Bulb", hang, new Vector3(0, -0.7f, 0), new Vector3(0.06f, 0.075f, 0.06f), hbMat, default, false, false);
            hang.gameObject.AddComponent<NBSway>();
            var hangLight = MakeLight("HangingBulbLight", hang, LightType.Point, new Vector3(0, -0.76f, 0), new Color(0.7f, 0.78f, 0.9f), 0.22f, 6f, LightShadows.None);   // was a warm room-filling bulb that turned everything brown; now only a faint cool fill
            // the robot must stay readable in its chair: a dim warm bounce from the lamp's side, and a faint cool rim from behind
            Vector3 chairFwdL = Quaternion.Euler(0, chairYaw, 0) * Vector3.forward;
            var bounceLight = MakeLight("LampBounce_Chair", lights, LightType.Point, ChairPos + chairFwdL * 1.0f + Vector3.right * 0.25f + Vector3.up * 1.05f, new Color(1f, 0.97f, 0.93f), 0.3f, 2.2f, LightShadows.None);
            var rimLight = MakeLight("RobotRim", lights, LightType.Spot, ChairPos - chairFwdL * 0.5f + Vector3.up * 1.75f, new Color(0.55f, 0.68f, 0.95f), 1.6f, 3f, LightShadows.None);
            rimLight.transform.rotation = Quaternion.LookRotation((ChairPos + chairFwdL * 0.1f + Vector3.up * 0.95f) - rimLight.transform.position, Vector3.up);
            rimLight.spotAngle = 70f; rimLight.innerSpotAngle = 30f;

            // ---------- post processing ----------
            var baseProfile = MakeProfile(SettingsDir + "/NB_Base.asset", p =>
            {
                var t = p.Add<Tonemapping>(false); t.mode.Override(TonemappingMode.Neutral);   // film look: ACES crushes and saturates the darks
                var ca = p.Add<ColorAdjustments>(false);
                ca.postExposure.Override(1.1f); ca.contrast.Override(12f); ca.saturation.Override(-22f);   // near-monochrome cool grey; colour survives only in small objects
                ca.colorFilter.Override(new Color(1f, 1f, 0.99f));   // neutral, no blue
                // POLISH_GUIDE 2.2 "NII_Base": faint green fluorescent sickness, teal lift, warm-ish gain, low grain, small bloom on real emissives only
                var wb = p.Add<WhiteBalance>(false); wb.temperature.Override(-6f); wb.tint.Override(3f);
                var v = p.Add<Vignette>(false); v.intensity.Override(0.24f); v.smoothness.Override(0.45f); v.color.Override(new Color(0.02f, 0.027f, 0.04f)); v.rounded.Override(false);
                var fg = p.Add<FilmGrain>(false); fg.type.Override(FilmGrainLookup.Thin1); fg.intensity.Override(0.15f); fg.response.Override(0.8f);
                var b = p.Add<Bloom>(false); b.threshold.Override(1.1f); b.intensity.Override(0.2f); b.scatter.Override(0.6f);
                var cc = p.Add<ColorCurves>(false);
                // hue vs sat: yellow / yellow-green -35 %, green -20 %, reds and oranges untouched (accents)
                var hk = new[] { new Keyframe(0f, 0.5f), new Keyframe(0.08f, 0.5f), new Keyframe(0.15f, 0.33f), new Keyframe(0.22f, 0.4f), new Keyframe(0.33f, 0.4f), new Keyframe(0.45f, 0.5f), new Keyframe(1f, 0.5f) };
                cc.hueVsSat.Override(new TextureCurve(hk, 0.5f, true, new Vector2(0f, 1f)));
                // lum vs sat: the deepest shadows go neutral, never saturated blue
                var lk = new[] { new Keyframe(0f, 0.3f), new Keyframe(0.15f, 0.5f), new Keyframe(1f, 0.5f) };
                cc.lumVsSat.Override(new TextureCurve(lk, 0.5f, false, new Vector2(0f, 1f)));
                var chr = p.Add<ChromaticAberration>(false); chr.intensity.Override(0f);   // off: no RGB fringing
                var lgg = p.Add<LiftGammaGain>(false); lgg.lift.Override(new Vector4(0.97f, 1f, 1.03f, 0.002f)); lgg.gamma.Override(new Vector4(1f, 1f, 1f, 0.1f)); lgg.gain.Override(new Vector4(1.02f, 1f, 0.98f, -0.28f));   // film: blacks ~7, the lit wall tops out ~205, not clipped   // crushed blacks // lift blacks a touch so shapes read
                var smh = p.Add<ShadowsMidtonesHighlights>(false); smh.shadows.Override(new Vector4(1f, 1f, 1f, 0f));
            });
            var fearProfile = MakeProfile(SettingsDir + "/NB_Fear.asset", p =>
            {
                var v = p.Add<Vignette>(false); v.intensity.Override(0.3f); v.color.Override(new Color(0.03f, 0.02f, 0.02f)); v.smoothness.Override(0.6f);
                var chr = p.Add<ChromaticAberration>(false); chr.intensity.Override(0f);
                var fg = p.Add<FilmGrain>(false); fg.type.Override(FilmGrainLookup.Thin1); fg.intensity.Override(0.15f);
                var ld = p.Add<LensDistortion>(false); ld.intensity.Override(0f);
                var ca = p.Add<ColorAdjustments>(false); ca.saturation.Override(-25f);
            });
            var post = Group("PostFX").transform;
            var baseVol = Group("Volume_Base", post).AddComponent<Volume>();
            baseVol.isGlobal = true; baseVol.priority = 0; baseVol.weight = 1f; baseVol.sharedProfile = baseProfile;
            var fearVol = Group("Volume_Fear", post).AddComponent<Volume>();
            fearVol.isGlobal = true; fearVol.priority = 1; fearVol.weight = 0f; fearVol.sharedProfile = fearProfile;

            // ---------- player ----------
            if (NBEngineerSetup.Available) NBEngineerSetup.Attach(null);
            var playerGo = new GameObject("Player");
            playerGo.layer = 2;
            playerGo.transform.position = PlayerStart;
            playerGo.transform.rotation = Quaternion.Euler(0, 0, 0); // facing +Z: the desk and laptop
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.25f;
            var camGo = new GameObject("PlayerCamera");
            camGo.tag = "MainCamera";
            camGo.layer = 2;
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0, 1.62f, 0);
            camGo.transform.localRotation = Quaternion.Euler(12f, 0, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            camGo.AddComponent<AudioListener>();
            var camAudio = camGo.AddComponent<AudioSource>();
            camAudio.spatialBlend = 0f; camAudio.playOnAwake = false;
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.TemporalAntiAliasing;   // calms the specular sparkle on metal edges
            camData.antialiasingQuality = AntialiasingQuality.High;
            var player = playerGo.AddComponent<NBPlayer>();
            NBFoleySetup.EnsureOnPlayer(playerGo);   // audio v2: real per-surface steps, cloth, breathing
            player.cam = cam;

            // ---------- robot + pose path ----------
            var path = Group("RobotPath").transform;
            Vector3 deskLook = PlayerStart + Vector3.up * 1.6f;
            var points = new List<NBPosePoint>();
            // 0: in the chair (hips over the back half of the seat)
            Vector3 chairFwd = Quaternion.Euler(0, chairYaw, 0) * Vector3.forward;
            points.Add(Pose(path, "Pose0_Chair", ChairPos - chairFwd * 0.13f, chairYaw, NBPose.Sit));
            points.Add(Pose(path, "Pose1_BesideChair", new Vector3(0.75f, 0, 1.55f), YawTo(new Vector3(0.75f, 0, 1.55f), PlayerStart), NBPose.Stand));
            points.Add(Pose(path, "Pose2_ShelfCrouch", new Vector3(-1.65f, 0, -0.35f), YawTo(new Vector3(-1.65f, 0, -0.35f), PlayerStart), NBPose.Crouch));
            points.Add(Pose(path, "Pose3_Middle", new Vector3(-0.3f, 0, -0.3f), YawTo(new Vector3(-0.3f, 0, -0.3f), PlayerStart), NBPose.Stand));
            points.Add(Pose(path, "Pose4_LeanByDesk", new Vector3(-2.0f, 0, 1.4f), YawTo(new Vector3(-2.0f, 0, 1.4f), PlayerStart), NBPose.Lean));
            points.Add(Pose(path, "Pose5_BehindYou", new Vector3(0.5f, 0, 1.0f), 0f, NBPose.Reach));

            var robotGo = new GameObject("UNIT-7");
            robotGo.layer = 2;
            var body = robotGo.AddComponent<NBRobotBody>();
            body.Build();
            robotGo.transform.SetPositionAndRotation(points[0].transform.position, points[0].transform.rotation);
            body.ApplyPose(NBPose.Sit, 1f);
            SaveRobotMaterials(robotGo);
            if (NBUnit7.Available) { NBUnit7.SetupImport(); NBUnit7.Attach(body); NBUnit7.MakeLooseArm(new Vector3(-0.85f, 0.905f, -RoomD / 2 + 0.42f), Vector3.left); }
            var robot = robotGo.AddComponent<NBRobot>();
            robot.posePoints = points.ToArray();

            // ---------- night manager ----------
            var nmGo = new GameObject("NightManager");
            var nm = nmGo.AddComponent<NBNightManager>();
            nmGo.AddComponent<NBGameUI>();
            nm.robot = robot;
            nm.player = player;
            nm.laptop = laptop;
            nm.laptopScreen = screenCentre;
            nm.laptopScreenRenderer = screenRenderer;
            nm.laptopLight = laptopLight;
            nm.lampLights = new[] { spot, bulbLight, bounceLight };
            nm.lampBulb = bulb.GetComponent<Renderer>();
            nm.lampBeam = null;
            nm.flickerLights = new[] { tubeLight, rimLight, hangLight };
            nm.fearVolume = fearVol;
            nm.lampHead = lampHead;

            // ---------- project settings ----------
            PlayerSettings.productName = "Recursive Improvement";
            PlayerSettings.companyName = "Usmonov Saloxiddin";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            QualitySettings.shadowDistance = 20f;

            // Vulkan first on Linux (GL as fallback)
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });

            // the floor plan, for the report (Tools/media/layout_top.py draws it)
            foreach (var n in new[] { "Desk", "DeskLamp", "Chair", "RobotChair", "UNIT7", "Workbench", "Pegboard", "FoldingTable", "Shelves", "ShelvesEast", "ShelvesSouthA", "ShelvesSouthB", "ShelvesWestB", "ShelvesEastB", "FuseBox", "Breaker", "Door", "HouseDoor", "Notes_DenseDesk", "Notes_DenseEast", "Notes_ByChair" })
            {
                var g = GameObject.Find(n);
                if (g == null || !g.activeInHierarchy) continue;
                var bb = WorldBounds(g);
                Debug.Log($"NBPLAN {n} {bb.min.x:0.00} {bb.min.z:0.00} {bb.max.x:0.00} {bb.max.z:0.00}");
            }
            Debug.Log($"NBPLAN Room {-RoomW / 2:0.00} {-RoomD / 2:0.00} {RoomW / 2:0.00} {RoomD / 2:0.00}");
            Debug.Log($"NBPLAN Start {PlayerStart.x - 0.15f:0.00} {PlayerStart.z - 0.15f:0.00} {PlayerStart.x + 0.15f:0.00} {PlayerStart.z + 0.15f:0.00}");
            {
                var ftTop = GameObject.Find("FoldingTable");
                var ftTopPart = ftTop != null ? ftTop.transform.Find("Top") : null;
                SnapLooseOnto(ftTopPart != null ? ftTopPart.gameObject : null, n => n.StartsWith("FT") || n.StartsWith("Servo") || n.StartsWith("ArmBar") || n == "RadioModel", "FoldingTable");
                var bench = GameObject.Find("Workbench");
                SnapLooseOnto(bench, n => n == "Vice" || n == "Drill" || n == "Pliers" || n == "Wrench" || n == "Tape" || n == "Handsaw" || n == "SprayCans" || n == "Cassette" || n == "RustyCan1", "Bench");
            }
            Declutter(rt.root);   // again at the end: the window, lights and desk props are built after the first pass
            try { BuildInstitute(rt); Physics.SyncTransforms(); var inst = rt.Find("Institute"); if (inst != null) { FloatCheck(inst, "Institute"); FloatCheck(inst, "Institute-pass2"); } } catch (System.Exception e) { Debug.LogException(e); }
            BakeNavMesh(rt.root);
            // ---------- save + bake indirect light into Adaptive Probe Volumes ----------
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            BakeProbes(scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("NB: scene built");
        }

        /// Static geometry and the moonlight feed baked indirect light into APV probes; every renderer
        /// (the moving robot included) is lit from the probes, so nothing needs lightmap UVs.
        /// A navmesh for the robot's hunt (radius 0.3 so it fits through doors), saved next to the scene.
        static void BakeNavMesh(Transform root)
        {
            var nso = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset")[0]);
            var st = nso.FindProperty("m_Settings");
            if (st != null && st.arraySize > 0)
            {
                var a0 = st.GetArrayElementAtIndex(0);
                a0.FindPropertyRelative("agentRadius").floatValue = 0.3f;
                a0.FindPropertyRelative("agentHeight").floatValue = 1.8f;
                a0.FindPropertyRelative("agentClimb").floatValue = 0.3f;
                nso.ApplyModifiedPropertiesWithoutUndo();
            }
            var go = new GameObject("NavMesh");
            var surf = go.AddComponent<Unity.AI.Navigation.NavMeshSurface>();
            surf.collectObjects = Unity.AI.Navigation.CollectObjects.All;
            surf.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surf.layerMask = ~(1 << 2);
            surf.BuildNavMesh();
            if (surf.navMeshData != null)
            {
                string p = Root + "/Scenes/NightBuild_NavMesh.asset";
                AssetDatabase.DeleteAsset(p);
                AssetDatabase.CreateAsset(surf.navMeshData, p);
                Debug.Log("NB: navmesh baked, bounds " + surf.navMeshData.sourceBounds);
            }
            else Debug.LogWarning("NB: navmesh bake produced nothing");
        }

        static void BakeProbes(UnityEngine.SceneManagement.Scene scene)
        {
            if (System.Environment.GetCommandLineArgs().Contains("-nbNoBake")) { Debug.Log("NB: bake skipped"); return; }
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                var so = new SerializedObject(asset);
                var prop = so.FindProperty("m_LightProbeSystem");
                // classic light probes: APV's GPU placement has no OpenGL kernels on this setup
                if (prop != null) { prop.intValue = 0; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(asset); }
            }
            AssetDatabase.SaveAssets();

            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                r.receiveGI = ReceiveGI.LightProbes;
            // a probe grid over the whole room, denser around the robot's path (low) and at head height
            var pvGo = new GameObject("LightProbes");
            var group = pvGo.AddComponent<LightProbeGroup>();
            var pts = new List<Vector3>();
            foreach (float y in new[] { 0.15f, 0.7f, 1.3f, 1.9f, 2.55f })
                for (float x = -RoomW / 2 + 0.2f; x <= RoomW / 2 - 0.19f; x += 0.6f)
                    for (float z = -RoomD / 2 + 0.2f; z <= RoomD / 2 - 0.19f; z += 0.6f)
                        pts.Add(new Vector3(x, y, z));
            group.probePositions = pts.ToArray();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            var t0 = System.DateTime.Now;
            bool ok = false;
            try { ok = Lightmapping.Bake(); }
            catch (System.Exception e) { Debug.LogException(e); }
            ok = ok && Lightmapping.lightingDataAsset != null && LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0;
            Debug.Log($"NB: probe bake {(ok ? "done" : "FAILED")} in {(System.DateTime.Now - t0).TotalSeconds:0}s, probes={(LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0)}");
            if (!ok)
            {
                // fall back: no probes, a little more neutral ambient
                Object.DestroyImmediate(pvGo);
                RenderSettings.ambientLight = new Color(0.045f, 0.047f, 0.05f);
                Lightmapping.Clear();
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        /// An ambientCG (CC0) photo material: colour, normal and roughness maps from ThirdParty/AmbientCG/<id>.
        static Material ACGSurface(string name, string id, Vector2 tiling, Color tint, float smooth)
        {
            string dir = "Assets/NightBuild/ThirdParty/AmbientCG/" + id + "/" + id + "_2K-JPG_";
            var col = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "Color.jpg");
            if (col == null) return null;
            var ni = AssetImporter.GetAtPath(dir + "NormalGL.jpg") as TextureImporter;
            if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
            var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "NormalGL.jpg");
            var m = new Material(Lit());
            m.SetTexture("_BaseMap", col); m.SetTextureScale("_BaseMap", tiling);
            NBMat.SetColor(m, tint);
            if (nor != null) { m.SetTexture("_BumpMap", nor); m.SetFloat("_BumpScale", 0.6f); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", smooth);
            m = SaveMat(m, "NB_" + name);
            mats[name] = m;
            return m;
        }

        static Material PHSurface(string name, string slug, Vector2 tiling, Color tint, float smooth)
        {
            var m = NBPolyHaven.Surface(slug, tiling, tint, smooth);
            if (m == null) return null;
            m = SaveMat(m, "NB_" + name);
            mats[name] = m;
            return m;
        }

        /// Dense workshop clutter: a workbench in the NW corner, tool cart NE, trash SE, odds and ends.
        /// Keeps the robot pose points, the desk, door (east, z -1.95), fuse box (east, z 0.95) and window clear.
        /// Like the film: one lamp, everything else dark. Unlit or removed: ceiling tube, hanging bulb, bench work lamp,
        /// the blue rim light, the folding table, most floor coils (2-3 stay near the robot).
        /// Every prop on the desk sits ON the table top, inside its edges: nothing floats or hangs off the end.
        static void SnapOntoTable(Transform desk, GameObject table)
        {
            var tb = WorldBounds(table);
            int checkedN = 0, fixedN = 0, stacked = 0;
            Physics.SyncTransforms();
            var tcols = table.GetComponentsInChildren<Collider>(true);   // the real surface (a worn top is not flat: its bounds sit ~1 cm above the middle)
            var flats = new List<Bounds>();   // flat things already placed (mat, papers, notes): later items stack on them, never coplanar
            foreach (Transform t in desk)
            {
                if (t.gameObject == table || t.GetComponentInChildren<Renderer>() == null || table.transform.IsChildOf(t)) continue;
                var b = WorldBounds(t.gameObject);
                Vector3 move = Vector3.zero;
                float m = 0.02f;
                if (b.min.x < tb.min.x + m) move.x = tb.min.x + m - b.min.x; else if (b.max.x > tb.max.x - m) move.x = tb.max.x - m - b.max.x;
                if (b.min.z < tb.min.z + m) move.z = tb.min.z + m - b.min.z; else if (b.max.z > tb.max.z - m) move.z = tb.max.z - m - b.max.z;
                move.y = tb.max.y - b.min.y;
                // resting height: on top of every flat item already placed under this footprint (+0.8 mm), not on the bare table
                {
                    var fb = b; fb.center += new Vector3(move.x, 0f, move.z);
                    float top = TopUnder(tcols, fb, tb.max.y);
                    float rest = top;
                    foreach (var f in flats)
                        if (fb.min.x < f.max.x && fb.max.x > f.min.x && fb.min.z < f.max.z && fb.max.z > f.min.z) rest = Mathf.Max(rest, f.max.y + 0.0008f);
                    if (rest > top + 0.0001f) stacked++;
                    move.y = rest - b.min.y;
                    if (b.size.y < 0.012f) { fb.center += Vector3.up * move.y; flats.Add(fb); }
                }
                checkedN++;
                if (move.sqrMagnitude > 0.003f * 0.003f) { fixedN++; Debug.Log($"NBSNAP {t.name} moved {move.x:0.000} {move.y:0.000} {move.z:0.000}"); }
                t.position += move;
            }
            Debug.Log($"NBSNAPSUM {desk.name}: checked {checkedN}, fixed {fixedN}, stacked {stacked}");
        }

        /// Highest point of the table's colliders under a footprint (5 rays); the bounds top if nothing is hit.
        static float TopUnder(Collider[] cols, Bounds fb, float fallback)
        {
            if (cols == null || cols.Length == 0) return fallback;
            float best = float.NegativeInfinity; var sz = fb.size;
            Vector3[] pts = { fb.center, new Vector3(fb.min.x + sz.x * 0.2f, 0, fb.min.z + sz.z * 0.2f), new Vector3(fb.max.x - sz.x * 0.2f, 0, fb.min.z + sz.z * 0.2f),
                              new Vector3(fb.min.x + sz.x * 0.2f, 0, fb.max.z - sz.z * 0.2f), new Vector3(fb.max.x - sz.x * 0.2f, 0, fb.max.z - sz.z * 0.2f) };
            foreach (var p in pts)
                foreach (var c in cols)
                    if (c.Raycast(new Ray(new Vector3(p.x, fallback + 0.3f, p.z), Vector3.down), out var h, 0.6f)) best = Mathf.Max(best, h.point.y);
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        /// Props lying loose in the scene on some table: put each one's bottom on the table top and keep it inside the edges.
        static void SnapLooseOnto(GameObject table, System.Func<string, bool> pick, string label)
        {
            if (table == null) return;
            var tb = WorldBounds(table); int checkedN = 0, fixedN = 0;
            Physics.SyncTransforms(); var tcols = table.GetComponentsInChildren<Collider>(true);
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!pick(t.name) || t.GetComponentInChildren<Renderer>() == null) continue;
                var b = WorldBounds(t.gameObject);
                if (b.center.x < tb.min.x || b.center.x > tb.max.x || b.center.z < tb.min.z || b.center.z > tb.max.z) continue;
                Vector3 move = Vector3.zero; float m = 0.015f;
                if (b.min.x < tb.min.x + m) move.x = tb.min.x + m - b.min.x; else if (b.max.x > tb.max.x - m) move.x = tb.max.x - m - b.max.x;
                if (b.min.z < tb.min.z + m) move.z = tb.min.z + m - b.min.z; else if (b.max.z > tb.max.z - m) move.z = tb.max.z - m - b.max.z;
                var fb = b; fb.center += new Vector3(move.x, 0f, move.z);
                move.y = TopUnder(tcols, fb, tb.max.y) - b.min.y;
                checkedN++;
                if (move.sqrMagnitude > 0.003f * 0.003f) { fixedN++; Debug.Log($"NBSNAP {t.name} moved {move.x:0.000} {move.y:0.000} {move.z:0.000}"); }
                t.position += move;
            }
            Debug.Log($"NBSNAPSUM {label}: checked {checkedN}, fixed {fixedN}");
        }

        static Bounds WorldBounds(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }

        static void Declutter(Transform root)
        {
            string[] off = { "Notes_EastWall", "Handsaw", "FluoTube", "HangingBulb", "RobotRim", "RadioModel", "DeadHangingLamp", "PaperBall5", "PaperBall6",
                             "PCB_A", "PCB_B", "Notepads", "Notebook",
                             "PaperBall1", "PaperBall2", "PaperBall3", "PaperBall4", "PaperBallDesk", "TablePaper",
                             "FloorCable1", "FloorCable2", "FloorCable3", "FloorCable4", "FloorCable5",
                             "MoonWindow", "TrashCan", "TrashBag", "Stool", "DeskStool",
                             "ShelvesSouthA" };
            var set = new System.Collections.Generic.HashSet<string>(off);
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (set.Contains(t.name)) t.gameObject.SetActive(false);
        }

        static void BuildClutter(Transform rt)
        {
            var clutter = Group("Clutter", rt).transform;
            // workbench against the north wall, west of the desk
            GameObject bench = null;
            if (NBGen.Has("GenPegboard", "GenPegboard"))
            {
                var pb = NBGen.Place("GenPegboard", "GenPegboard", clutter, new Vector3(-0.8f, 1.08f, -RoomD / 2 + 0.002f), 0f, 0f, 0f, "Pegboard", true);
                if (pb != null)
                {
                    // the FBX sits behind its pivot: pull it out of the wall so the board hangs on it, facing the room
                    var pbb = WorldBounds(pb);
                    if (pbb.size.z > pbb.size.x) { pb.transform.rotation = Quaternion.Euler(0, 90, 0) * pb.transform.rotation; pbb = WorldBounds(pb); }
                    pb.transform.position += new Vector3(-0.8f - pbb.center.x, 0f, (-RoomD / 2 + 0.006f) - pbb.min.z);
                }
                // the hooks were empty: hang real tools on them, flat against the board (each tool's underside on the board face)
                if (pb != null)
                {
                    var bb = WorldBounds(pb);
                    float fz = bb.max.z + 0.004f;
                    var hung = new (string slug, float x, float y, float roll, float len)[] {
                        ("adjustable_wrench", -0.32f, 0.15f, 90f, 0.24f), ("pliers", -0.12f, 0.2f, 85f, 0.18f),
                        ("adjustable_wrench", 0.1f, 0.12f, 95f, 0.2f), ("pliers", 0.3f, 0.22f, 92f, 0.16f) };
                    int hn = 0;
                    foreach (var tl in hung)
                    {
                        var g = PlaceTool(tl.slug, clutter, Vector3.zero, 0f, tl.len, "PegTool" + hn++);
                        if (g == null) continue;
                        g.transform.rotation = Quaternion.Euler(0f, 0f, tl.roll) * Quaternion.Euler(90f, 0f, 0f);
                        g.transform.position = new Vector3(bb.center.x + tl.x, bb.center.y + tl.y, fz);
                        var tb2 = WorldBounds(g); g.transform.position += new Vector3(0f, 0f, fz - tb2.min.z);   // back face exactly on the board
                    }
                    // a coil of wire on a hook
                    var coil = Prim(PrimitiveType.Cylinder, "PegWireCoil", clutter, new Vector3(bb.center.x - 0.05f, bb.center.y - 0.18f, fz + 0.012f), new Vector3(0.16f, 0.012f, 0.16f), Mat("WireCoil", new Color(0.55f, 0.18f, 0.08f), 0.5f, 0.45f), new Vector3(90f, 0f, 0f), false, false);
                    Debug.Log($"NB: pegboard tools hung {hn} + coil");
                }
                // the film's pegboard is white: lighten the board itself (the biggest material), keep the tools' colours
                if (pb != null)
                    foreach (var rr in pb.GetComponentsInChildren<Renderer>())
                        foreach (var m in rr.sharedMaterials)
                            if (m != null && m.name.ToLowerInvariant().Contains("hardboard"))
                            {
                                const string wtp = "Assets/NightBuild/ThirdParty/GenPegboard/Textures/GP_Hardboard_White.png";
                                AssetDatabase.ImportAsset(wtp);
                                var wt = AssetDatabase.LoadAssetAtPath<Texture2D>(wtp);
                                if (wt != null) m.SetTexture("_BaseMap", wt);
                                m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", 0.15f); m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; EditorUtility.SetDirty(m);   // the board faces the wall in the FBX: draw both sides
                            }
            }
            {
                // the film's small cool tube over the bench: one contained pool
                var wl = MakeLight("BenchWorkLight", clutter, LightType.Spot, new Vector3(-0.8f, 1.95f, -RoomD / 2 + 0.3f), new Color(0.97f, 0.98f, 1f), 7f, 3.2f, LightShadows.Soft);
                wl.spotAngle = 110f; wl.innerSpotAngle = 40f; wl.transform.rotation = Quaternion.LookRotation(Vector3.down + Vector3.forward * 0.35f, Vector3.forward);
                var tb = Group("BenchTube", clutter).transform; tb.localPosition = new Vector3(-0.8f, 1.98f, -RoomD / 2 + 0.12f);
                var tubeM = EmissiveMat("BenchTube", new Color(0.8f, 0.82f, 0.85f), new Color(0.9f, 0.95f, 1f) * 1.2f);
                Box("Housing", tb, new Vector3(0, 0.02f, 0), new Vector3(0.62f, 0.035f, 0.06f), Mat("TubeHousing", new Color(0.2f, 0.2f, 0.21f), 0f, 0.3f), false, false);
                Prim(PrimitiveType.Cylinder, "Tube", tb, Vector3.zero, new Vector3(0.022f, 0.29f, 0.022f), tubeM, new Vector3(0, 0, 90), false, false);
                bench = Collide(NBPolyHaven.Place("small_wooden_table_01", clutter, new Vector3(-0.8f, 0f, -RoomD / 2 + 0.4f), 180f, 0f, 1.25f, "Workbench"));
            }
            if (false)
            {
                // Blender-built workbench (butcher block, green cutting mat, electronics) with the tool pegboard above it
                var gb = Collide(NBGen.Place("GenPegboard", "GenWorkbench", clutter, new Vector3(-0.8f, 0f, -RoomD / 2 + 0.37f), 0f, 0f, 0f, "Workbench", true));
                NBGen.Place("GenPegboard", "GenPegboard", clutter, new Vector3(-0.8f, 1.08f, -RoomD / 2 + 0.002f), 0f, 0f, 0f, "Pegboard", true);
                var hl = NBPolyHaven.Place("hanging_industrial_lamp", clutter, Vector3.zero, 0f, 0.9f, 0f, "WorkLamp");
                if (hl != null) hl.transform.localPosition = new Vector3(-0.8f, RoomH - 0.9f, -RoomD / 2 + 0.45f);
                // a weak cool work light far back over the bench, the only other light in the room
                var wl = MakeLight("BenchWorkLight", clutter, LightType.Spot, new Vector3(-0.8f, RoomH - 1.0f, -RoomD / 2 + 0.45f), new Color(0.95f, 0.97f, 1f), 2.2f, 3.0f, LightShadows.Soft);
                wl.spotAngle = 100f; wl.innerSpotAngle = 30f; wl.transform.rotation = Quaternion.LookRotation(Vector3.down + Vector3.back * 0.25f, Vector3.forward);
            }
            else bench = Collide(NBPolyHaven.Place("WoodenTable_03", clutter, new Vector3(-1.78f, 0f, 2.62f), 0f, 0f, 1.25f, "Workbench"));
            float top = bench != null ? NBPolyHaven.LocalBounds(clutter, bench).max.y : 0f;
            if (bench != null)
            {
                var bb = NBPolyHaven.LocalBounds(clutter, bench);
                if (bb.size.z > bb.size.x) bench.transform.localRotation = Quaternion.Euler(0, 90, 0); // long side along the wall
                bb = NBPolyHaven.LocalBounds(clutter, bench);
                bench.transform.localPosition += new Vector3(-0.8f - bb.center.x, 0, 0);
                bb = NBPolyHaven.LocalBounds(clutter, bench);
                // push it back against the south wall, under the pegboard
                bench.transform.localPosition += new Vector3(0, 0, (-RoomD / 2 + 0.03f) - bb.min.z);
                bb = NBPolyHaven.LocalBounds(clutter, bench);
                top = bb.max.y;
                float zc = bb.center.z, x0 = bb.min.x, x1 = bb.max.x;
                Collide(NBPolyHaven.Place("bench_vice_01", clutter, new Vector3(x1 - 0.12f, top, bb.min.z + 0.1f), 180f, 0f, 0.18f, "Vice"));
                NBPolyHaven.Place("Drill_01", clutter, new Vector3(x0 + 0.22f, top, zc + 0.04f), 63f, 0f, 0.2f, "Drill");
                PlaceTool("pliers", clutter, new Vector3(x0 + 0.5f, top, zc - 0.08f), 140f, 0.16f, "Pliers");
                PlaceTool("adjustable_wrench", clutter, new Vector3(x0 + 0.7f, top, zc + 0.06f), 20f, 0.2f, "Wrench");
                NBPolyHaven.Place("measuring_tape_01", clutter, new Vector3(x1 - 0.35f, top, zc - 0.05f), 200f, 0f, 0.07f, "Tape");
                NBPolyHaven.Place("handsaw_wood", clutter, new Vector3(x0 + 0.45f, top, bb.max.z - 0.08f), 4f, 0f, 0.42f, "Handsaw");
                NBPolyHaven.Place("spray_paint_bottles", clutter, new Vector3(x0 + 0.1f, top, bb.min.z + 0.1f), 30f, 0.17f, 0f, "SprayCans");
                NBPolyHaven.Place("portable_cassette_player", clutter, new Vector3(x1 - 0.18f, top, bb.max.z - 0.1f), 190f, 0f, 0.15f, "Cassette");
                NBPolyHaven.Place("can_rusted", clutter, new Vector3(x0 + 0.86f, top, bb.max.z - 0.1f), 0f, 0.11f, 0f, "RustyCan1");
                Collide(NBPolyHaven.Place("metal_toolbox", clutter, new Vector3(x0 + 0.42f, 0f, zc + 0.02f), 8f, 0f, 0.45f, "FloorToolbox"));
                // dead industrial lamp hanging over the bench
                var hl = NBPolyHaven.Place("hanging_industrial_lamp", clutter, Vector3.zero, 0f, 0.9f, 0f, "DeadHangingLamp");
                if (hl != null) hl.transform.localPosition = new Vector3(bb.center.x, RoomH - 0.9f, zc - 0.05f);
            }
            Collide(NBPolyHaven.Place("metal_stool_01", clutter, new Vector3(-1.85f, 0f, 1.95f), 25f, 0.62f, 0f, "Stool"));
            // the engineer's own stool at the desk (the opening scene sits him on it); no collider, it's tucked under the desk edge
            NBPolyHaven.Place("metal_stool_01", clutter, new Vector3(-0.8f, 0f, 2.12f), 8f, 0.62f, 0f, "DeskStool");

            // tool cart in the NE corner
            GameObject cart = null;   // the green tool cart is gone
            // a long folding table in the middle of the back half: grey top, thin steel legs, odds and ends
            var ft = Group("FoldingTable", clutter).transform; ft.localPosition = new Vector3(1.2f, 0f, -0.75f);
            var ftTop = Mat("FoldTop", new Color(0.55f, 0.55f, 0.53f), 0f, 0.15f);   // the film's white folding table
            var ftLeg = Mat("FoldLeg", new Color(0.35f, 0.36f, 0.37f), 0.6f, 0.3f);
            Box("Top", ft, new Vector3(0, 0.72f, 0), new Vector3(0.7f, 0.035f, 1.8f), ftTop);
            foreach (var lz in new[] { -0.8f, 0.8f })
            {
                Rod("LegA", ft, new Vector3(-0.3f, 0f, lz), new Vector3(-0.3f, 0.71f, lz * 0.92f), 0.012f, ftLeg);
                Rod("LegB", ft, new Vector3(0.3f, 0f, lz), new Vector3(0.3f, 0.71f, lz * 0.92f), 0.012f, ftLeg);
                Rod("Brace", ft, new Vector3(-0.3f, 0.12f, lz), new Vector3(0.3f, 0.12f, lz), 0.008f, ftLeg);
            }
            var ftCol = ft.gameObject.AddComponent<BoxCollider>(); ftCol.center = new Vector3(0, 0.37f, 0); ftCol.size = new Vector3(0.7f, 0.74f, 1.8f);
            NBPolyHaven.Place("vintage_radio_transceiver", rt, new Vector3(1.2f, 0.74f, -1.25f), -100f, 0f, 0.36f, "RadioModel");
            {
                // the film's white table: robot parts, servos, wires and tools spread over it
                float ty = 0.755f; var tp = ft.position;
                var servo = Mat("ServoBlack", new Color(0.05f, 0.05f, 0.055f), 0f, 0.35f);
                var alu = Mat("ArmAlu", new Color(0.55f, 0.56f, 0.58f), 0.7f, 0.3f);
                var rnd2 = new System.Random(31);
                for (int i = 0; i < 7; i++)   // servos: small black blocks with a horn
                {
                    var sp = tp + new Vector3((float)rnd2.NextDouble() * 0.5f - 0.25f, ty + 0.02f, (float)rnd2.NextDouble() * 1.5f - 0.75f);
                    Box("Servo" + i, rt, sp, new Vector3(0.04f, 0.04f, 0.022f), servo, false, false, new Vector3(0, (float)rnd2.NextDouble() * 180f, 0));
                }
                for (int i = 0; i < 4; i++)   // arm segments: aluminium bars
                {
                    var sp = tp + new Vector3((float)rnd2.NextDouble() * 0.4f - 0.2f, ty + 0.008f, (float)rnd2.NextDouble() * 1.4f - 0.7f);
                    Box("ArmBar" + i, rt, sp, new Vector3(0.03f, 0.012f, 0.18f + (float)rnd2.NextDouble() * 0.1f), alu, false, false, new Vector3(0, (float)rnd2.NextDouble() * 180f, 0));
                }
                PlaceTool("pliers", rt, tp + new Vector3(-0.18f, ty, 0.42f), 63f, 0.17f, "FTPliers");
                PlaceTool("adjustable_wrench", rt, tp + new Vector3(0.15f, ty, -0.2f), 141f, 0.2f, "FTWrench");
                NBPolyHaven.Place("screwdrivers_02", rt, tp + new Vector3(0.1f, ty, 0.6f), 12f, 0f, 0.18f, "FTScrewdrivers");
                NBPolyHaven.Place("retro_multimeter", rt, tp + new Vector3(-0.15f, ty, -0.55f), 77f, 0.15f, 0f, "FTMultimeter");
                NBPolyHaven.Place("measuring_tape_01", rt, tp + new Vector3(0.2f, ty, 0.25f), 230f, 0f, 0.07f, "FTTape");
                NBGen.Place("GenProps", "CableCoil_B", rt, tp + new Vector3(-0.1f, ty, 0.05f), 40f, 0f, 0.3f, "FTCoil");
                var paper = Mat("Paper", new Color(0.82f, 0.81f, 0.77f), 0f, 0.1f);
                for (int i = 0; i < 3; i++)
                    Box("FTPaper" + i, rt, tp + new Vector3((float)rnd2.NextDouble() * 0.4f - 0.2f, ty + 0.001f + i * 0.0012f, (float)rnd2.NextDouble() * 1.2f - 0.6f), new Vector3(0.21f, 0.001f, 0.297f), paper, false, false, new Vector3(0, (float)rnd2.NextDouble() * 360f, 0));
                // a few loose sheets on the floor
                for (int i = 0; i < 5; i++)
                    Box("FloorPaper" + i, rt, new Vector3((float)rnd2.NextDouble() * 3.6f - 1.8f, 0.002f, (float)rnd2.NextDouble() * 3.5f - 2.4f), new Vector3(0.21f, 0.001f, 0.297f), paper, false, false, new Vector3(0, (float)rnd2.NextDouble() * 360f, 0));
            }
            NBGen.Place("GenProps", "CableCoil_B", ft, new Vector3(0.05f, 0.74f, 0.35f), 30f, 0f, 0f, "TableCoil");
            NBGen.Place("GenProps", "PaperBall_A", ft, new Vector3(-0.15f, 0.74f, -0.05f), 0f, 0f, 0f, "TablePaper");
            NBPolyHaven.Place("can_rusted", ft, new Vector3(0.18f, 0.74f, 0.7f), 0f, 0.11f, 0f, "TableCan");
            if (cart != null)
            {
                // the green paint pulled the eye: knock it down to dark grey
                var cartGrey = Mat("CartGrey", new Color(0.16f, 0.165f, 0.17f), 0.4f, 0.35f);
                foreach (var cr in cart.GetComponentsInChildren<Renderer>(true)) { var cms = cr.sharedMaterials; for (int i = 0; i < cms.Length; i++) cms[i] = cartGrey; cr.sharedMaterials = cms; }
            }
            var chest = (Transform)null;
            if (chest != null)
            {
                var cb = NBPolyHaven.LocalBounds(rt, chest.gameObject);
                NBPolyHaven.Place("vintage_radio_transceiver", rt, new Vector3(cb.center.x, cb.max.y, cb.center.z + 0.08f), -100f, 0f, 0.36f, "RadioModel");
            }
            // jerrycan between the crates and the side door
            Collide(NBPolyHaven.Place("metal_jerrycan", clutter, new Vector3(2.22f, 0f, -1.28f), -95f, 0.4f, 0f, "Jerrycan"));
            // trash corner (SE, beside the garage door)
            Collide(NBPolyHaven.Place("metal_trash_can", clutter, new Vector3(1.85f, 0f, -2.74f), 0f, 0.62f, 0f, "TrashCan"));
            Collide(NBPolyHaven.Place("trashbag", clutter, new Vector3(1.15f, 0f, -2.68f), 70f, 0.42f, 0f, "TrashBag"));
            NBPolyHaven.Place("can_rusted", clutter, new Vector3(1.75f, 0f, -2.2f), 0f, 0.11f, 0f, "RustyCan2");
            // old tyre lying flat by the shelves
            Collide(NBPolyHaven.Place("old_tyre", clutter, new Vector3(-2.08f, 0f, -0.8f), 0f, 0f, 0.6f, "Tyre"));
            // sectioned ladder leaning on the garage door
            var lad = Group("LadderLean", clutter).transform;
            lad.localPosition = new Vector3(-0.6f, 0f, -RoomD / 2 + 0.6f);
            GameObject ladder = null;   // the bench is on this wall now
            if (ladder != null)
            {
                var lb = NBPolyHaven.LocalBounds(lad, ladder);
                if (lb.size.z > lb.size.x) ladder.transform.localRotation = Quaternion.Euler(0, 90, 0); // rungs along x
                lad.localRotation = Quaternion.Euler(-14f, 0, 0); // top leans back toward the door
                Collide(ladder);
            }
        }

        /// Places a hand tool lying flat with its longest side = length (some scans stand upright).
        static GameObject PlaceTool(string slug, Transform parent, Vector3 pos, float yaw, float length, string name)
        {
            var g = NBPolyHaven.Place(slug, parent, pos, yaw, 0f, length, name);
            if (g == null || g.transform.childCount == 0) return g;
            var model = g.transform.GetChild(0);
            var b = NBPolyHaven.LocalBounds(g.transform, model.gameObject);
            if (b.size.y > Mathf.Max(b.size.x, b.size.z))
            {
                model.localScale *= length / b.size.y;
                model.localRotation = Quaternion.Euler(90f, 0f, 0f) * model.localRotation;
                model.localPosition = Vector3.zero;
                b = NBPolyHaven.LocalBounds(g.transform, model.gameObject);
                model.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            }
            return g;
        }

        static GameObject Collide(GameObject go)
        {
            if (go != null) NBPolyHaven.AddMeshColliders(go);
            return go;
        }

        /// Finds the shelf levels of a shelf model by ray casting and puts boxes and cans on them.
        static void FillModelShelves(GameObject model, Transform shelves, Material cardboard, Material red, Material blue, Material grey)
        {
            Physics.SyncTransforms();
            var b = NBPolyHaven.LocalBounds(shelves, model);
            var rnd = new System.Random(shelves.name.GetHashCode() & 0xffff);   // each unit dressed differently
            var levels = new List<float>();
            foreach (float fx in new[] { -0.2f, 0.05f, 0.25f })
            {
                Vector3 o = shelves.TransformPoint(new Vector3(b.center.x + fx * b.size.x, b.max.y + 0.5f, b.center.z));
                for (int guard = 0; guard < 20 && Physics.Raycast(o, Vector3.down, out var hit, b.size.y + 1f); guard++)
                {
                    if (hit.collider.transform.IsChildOf(model.transform)) levels.Add(shelves.InverseTransformPoint(hit.point).y);
                    o = hit.point + Vector3.down * 0.03f;
                }
            }
            {
                var fl = new GameObject("ShelfFill").AddComponent<Light>();
                fl.type = LightType.Point; fl.shadows = LightShadows.None; fl.color = new Color(1f, 0.96f, 0.9f);
                fl.range = 1.0f; fl.intensity = 0.25f;
                fl.transform.SetParent(shelves, false);
                fl.transform.localPosition = new Vector3(b.center.x, b.center.y + 0.1f, b.max.z + 0.45f);   // local +z faces the room
            }
            levels.Sort();
            Debug.Log($"NB: shelf levels {string.Join(", ", levels.Select(l => l.ToString("0.00")))} bounds {b}");
            var used = new List<float>();
            foreach (var y in levels)
                if (y > 0.05f && y < b.max.y - 0.1f && (used.Count == 0 || y - used[used.Count - 1] > 0.15f)) used.Add(y);
            for (int s = 0; s < used.Count; s++)
            {
                float y = used[s];
                for (int row = 0; row < 2; row++)
                {
                float x = b.min.x + 0.08f + row * 0.05f;
                while (x < b.max.x - 0.2f)
                {
                    // crammed like the film: mostly cardboard boxes (some stacked), rusty cans, coils of cable, a crate; few gaps
                    int kind = rnd.Next(10); float w;
                    float zj = b.center.z + (row == 0 ? -0.09f : 0.07f) + (float)(rnd.NextDouble() - 0.5) * 0.04f;   // a back row, then a front row
                    float room = (s + 1 < used.Count ? used[s + 1] : b.max.y) - y - 0.04f;
                    if (kind < 5)
                    {
                        w = 0.2f + (float)rnd.NextDouble() * 0.16f;
                        var g = NBPolyHaven.Place("cardboard_box_01", shelves, new Vector3(x + w / 2, y, zj), 90f + (float)(rnd.NextDouble() - 0.5) * 14f, 0f, w, "Box");
                        if (g == null) Box("Box", shelves, new Vector3(x + w / 2, y + w * 0.4f, zj), new Vector3(w, w * 0.8f, 0.3f), cardboard);
                        else
                        {
                            float h = NBPolyHaven.LocalBounds(shelves, g).size.y;
                            if (h > room) { float k = room / h; g.transform.localScale *= k; }
                            else if (rnd.Next(3) == 0 && 2f * h < room)
                                NBPolyHaven.Place("cardboard_box_01", shelves, new Vector3(x + w / 2 + 0.01f, y + h, zj), 90f + (float)(rnd.NextDouble() - 0.5) * 20f, 0f, w * 0.85f, "BoxTop");
                        }
                    }
                    else if (kind < 7)
                    {
                        w = 0.12f;
                        NBPolyHaven.Place("can_rusted", shelves, new Vector3(x + 0.06f, y, zj), (float)rnd.NextDouble() * 360f, Mathf.Min(0.13f, room), 0f, "RustyCan");
                    }
                    else if (kind == 7)
                    {
                        w = 0.26f;
                        var c = NBGen.Place("GenProps", rnd.Next(2) == 0 ? "CableCoil_A" : "CableCoil_B", shelves, new Vector3(x + 0.13f, y, zj), (float)rnd.NextDouble() * 360f, 0f, 0.26f, "ShelfCoil");
                        if (c == null) w = 0.06f;
                    }
                    else if (kind == 8 && s > 0)
                    {
                        w = 0.32f;
                        if (NBPolyHaven.Place("plastic_crate_01", shelves, new Vector3(x + 0.16f, y, zj), 90f, Mathf.Min(0.24f, room), 0f, "Crate") == null) w = 0.1f;
                    }
                    else w = 0.04f + (float)rnd.NextDouble() * 0.06f; // small gap
                    x += w + 0.015f;
                    if (s == 0 && rnd.Next(4) == 0) { NBPolyHaven.Place(rnd.Next(2) == 0 ? "metal_toolbox" : "metal_jerrycan", shelves, new Vector3(x + 0.15f, y, zj), 90f + (float)rnd.NextDouble() * 20f, Mathf.Min(0.28f, room), 0f, "BottomCase"); x += 0.32f; }
                }
                }
            }
        }

        static NBPosePoint Pose(Transform parent, string name, Vector3 pos, float yaw, NBPose pose)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.position = pos;
            g.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var p = g.AddComponent<NBPosePoint>();
            p.pose = pose;
            return p;
        }

        static void AddStickyWall(Transform parent, string name, Vector3 pos, Vector3 facing, float w, float h, int count, int seed, float noteSize)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.position = pos;
            g.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
            var s = g.AddComponent<NBStickyWall>();
            s.width = w; s.height = h; s.count = count; s.seed = seed; s.noteSize = noteSize;
            s.Build();
            // NBStickyWall builds runtime materials; save them so the scene keeps them
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m != null && !AssetDatabase.Contains(m))
                {
                    matCounter++;
                    SaveMat(m, "NB_Note_" + matCounter);
                }
            }
        }

        static void SaveRobotMaterials(GameObject robot)
        {
            int i = 0;
            var saved = new HashSet<Material>();
            foreach (var r in robot.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m == null || saved.Contains(m) || AssetDatabase.Contains(m)) continue;
                saved.Add(m);
                SaveMat(m, "NB_Robot_" + (i++));
            }
        }

        static VolumeProfile MakeProfile(string path, System.Action<VolumeProfile> fill)
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path) != null) AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            fill(profile);
            foreach (var c in profile.components)
            {
                c.name = c.GetType().Name;
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }
    }
}
