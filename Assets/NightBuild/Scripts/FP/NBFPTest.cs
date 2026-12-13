using System.Collections;
using System.IO;
using UnityEngine;

namespace NightBuild
{
    /// Offscreen self-test of the FP camera and hands: `-batchmode -nosound -nbFPTest <dir>`.
    /// Walks, looks down at the legs, sprints, jumps, leans, then runs every hand action on test props, and writes
    /// contact sheets (8x6 tiles, every 4th frame at 30 fps) plus a log line per segment. No window, no sound.
    [DefaultExecutionOrder(10)]
    public class NBFPTest : MonoBehaviour
    {
        string dir; int frame, tile; Texture2D sheet; RenderTexture rt; Texture2D grab; int sheetNo;
        const int TW = 480, TH = 270, COLS = 8, ROWS = 6, EVERY = 4;
        NBPlayer P; CharacterController cc; Vector3 vel; float yaw, pitch; bool driving;
        static readonly System.Reflection.FieldInfo fYaw = typeof(NBPlayer).GetField("yaw", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo fPitch = typeof(NBPlayer).GetField("pitch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (a[i] == "-nbFPTest") { var go = new GameObject("NBFPTest"); DontDestroyOnLoad(go); go.AddComponent<NBFPTest>().dir = a[i + 1]; }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(dir);
            Time.captureFramerate = 30;
            float wait = 0f;
            while (NBPlayer.Instance == null && wait < 30f) { wait += Time.deltaTime; yield return null; }
            for (int i = 0; i < 30; i++) yield return null;
            P = NBPlayer.Instance; if (P == null) { Debug.Log("NBFPT: no player"); Application.Quit(); yield break; }
            cc = P.GetComponent<CharacterController>();
            NBPlayer.ActionControls = true;
            P.InputLocked = true;   // nobody at the keys: this test drives yaw/pitch/velocity itself
            P.MoveLocked = false;
            // a lit test stage far from the level (the first run started inside the intro, facing a wall, with
            // collision off: nothing moved and the hands reached into the wall). Grey floor, a table, a shelf,
            // a soft key light and a fill, so the hands read clearly.
            Vector3 O = new Vector3(600f, 0f, 600f);
            var stage = new GameObject("FPT_Stage").transform;
            GameObject Box(string n, Vector3 pos, Vector3 size, Color c)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n; g.transform.SetParent(stage, false);
                g.transform.position = pos; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = StageMat(c, 0f, 0.35f); return g;
            }
            Box("Floor", O + Vector3.down * 0.05f, new Vector3(60f, 0.1f, 60f), new Color(0.32f, 0.32f, 0.33f));
            Box("BackWall", O + new Vector3(0f, 1.5f, 24f), new Vector3(60f, 3f, 0.2f), new Color(0.45f, 0.46f, 0.48f));
            void Lamp(Vector3 pos, float range, float inten, Color c) { var l = new GameObject("FPT_Light").AddComponent<Light>(); l.transform.SetParent(stage, false); l.transform.position = pos; l.type = LightType.Point; l.range = range; l.intensity = inten; l.color = c; l.shadows = LightShadows.Soft; }
            Lamp(O + new Vector3(0.8f, 2.6f, 1.2f), 9f, 3.2f, new Color(1f, 0.97f, 0.92f));
            Lamp(O + new Vector3(-2f, 2.2f, -1.5f), 10f, 1.2f, new Color(0.8f, 0.86f, 1f));
            // fp6: the stage read at mean luma 11-30, too dark to judge the hands. A soft key over the work area and
            // a front fill from behind the camera (point lights only: a directional light would also light the level).
            Lamp(O + new Vector3(0.3f, 2.4f, 0.4f), 6f, 6f, new Color(1f, 0.97f, 0.92f));
            Lamp(O + new Vector3(0f, 1.7f, -1.6f), 5f, 3.5f, new Color(0.95f, 0.97f, 1f));
            // fp2: the intro kept pinning the player at the desk (the teleport never stuck, the stage was never seen).
            // Stop every cinematic, take the body out of cutscene mode, then teleport and hold it for a few frames.
            // fp3: the main menu's backdrop re-teleports the player to the hero corner every frame while the game is in its Intro state
            if (NBMenu.Instance != null) NBMenu.Instance.enabled = false;
            foreach (var ci in FindObjectsByType<NBCinematics>(FindObjectsSortMode.None)) { ci.StopAllCoroutines(); ci.enabled = false; }
            P.CineShot = null; P.ClearFocus(); P.EyeOffset = 0f;
            var eng = NBEngineer.Instance;
            if (eng != null) { eng.Cinematic = false; eng.HideHands = false; eng.Arms = NBEngineer.ArmPose.Auto; eng.Sit = 0f; }
            for (int i = 0; i < 10; i++) { P.Teleport(O + Vector3.up * 0.05f, 0f, 0f); cc.enabled = true; P.SetCollision(true); yield return null; }
            if (Vector3.Distance(P.transform.position, O) > 2f) Debug.Log($"NBFPT: WARNING teleport did not stick, player at {P.transform.position}");
            yaw = 0f; pitch = 0f; driving = true;
            for (int i = 0; i < 5; i++) yield return null;
            Debug.Log($"NBFPT: stage at {P.transform.position} cc={cc.enabled} clips: pickup_high={NBFPClip.Has("pickup_high")} press={NBFPClip.Has("press")} work={NBFPClip.Has("work")}");
            StartCoroutine(Capture());
            StartCoroutine(Watchdog());

            yield return Seg("idle_look_ahead", 1.0f, 0f, 0f);
            // the torch hand (salokh 17:06): out of the pocket, held in view, walking/running sway, back in the pocket
            // fp7: NBFlashlight forces itself off unless the game state is Playing (the test runs in the Intro state)
            var nm = NBNightManager.Instance;
            if (nm != null) { typeof(NBNightManager).GetProperty("State")?.SetValue(nm, NBNightManager.GameState.Playing); nm.InCutscene = true; }
            Debug.Log($"NBFPT torch: flashlight={(NBFlashlight.Instance != null)} state={(nm != null ? nm.State.ToString() : "-")}");
            if (NBFlashlight.Instance != null)
            {
                NBFlashlight.Instance.ForceOff(); yield return new WaitForSeconds(0.4f);
                Mark("torch_out"); NBFlashlight.Instance.ForceOn(); yield return new WaitForSeconds(1.2f);
                Mark("torch_away"); NBFlashlight.Instance.ForceOff(); yield return new WaitForSeconds(0.8f);
                NBFlashlight.Instance.ForceOn(); yield return new WaitForSeconds(0.6f);   // on for the walk/sprint segments
            }
            yield return Seg("walk", 3f, 2.0f, 0f);
            yield return Seg("walk_look_down", 2.5f, 2.0f, 62f);
            yield return Seg("stand_look_down", 2f, 0f, 62f);
            yield return Seg("turn_back", 1f, 0f, 0f);
            yaw += 180f;
            yield return Seg("sprint", 1.6f, 4.4f, 0f);
            yaw += 180f;
            yield return Seg("stop_settle", 1.2f, 0f, 0f);
            // jump: a vertical kick through the controller
            Mark("jump_land");
            for (float t = 0; t < 1.4f; t += Time.deltaTime) { if (t < 0.02f) vel.y = 4.2f; yield return null; }
            // lean right then left (the rig reads the lean from NBPlayer's private leanNow; drive it directly)
            var fLean = typeof(NBPlayer).GetField("leanNow", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Mark("lean");
            for (float t = 0; t < 2.4f; t += Time.deltaTime) { fLean?.SetValue(P, Mathf.Sin(t / 2.4f * Mathf.PI * 2f)); yield return null; }
            fLean?.SetValue(P, 0f);
            Mark("shake");
            P.Shake(0.8f);
            yield return new WaitForSeconds(1.2f);

            if (NBFlashlight.Instance != null) NBFlashlight.Instance.ForceOff();   // the hand actions pocket it anyway
            // ---- hands ----
            Vector3 eye = P.cam.transform.position, f = Vector3.ProjectOnPlane(P.cam.transform.forward, Vector3.up).normalized;
            pitch = 25f; yield return new WaitForSeconds(0.5f);
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube); table.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.42f, 0.33f, 0.24f), 0f, 0.3f);   // fp4: the default primitive material is magenta under URP table.name = "FPT_Table";
            table.transform.position = P.transform.position + f * 0.75f + Vector3.up * 0.38f; table.transform.localScale = new Vector3(0.8f, 0.76f, 0.5f);
            table.transform.rotation = Quaternion.LookRotation(f);
            var item = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(item.GetComponent<Collider>()); item.name = "FPT_Fuse";
            item.transform.localScale = new Vector3(0.026f, 0.022f, 0.026f); item.transform.position = table.transform.position + Vector3.up * 0.39f - f * 0.1f;
            item.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.82f, 0.8f, 0.74f), 0f, 0.55f);
            Mark("pickup_small");
            yield return NBFPActions.Pickup(P, item.transform);
            yield return new WaitForSeconds(0.4f);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.55f, 0.45f, 0.32f), 0f, 0.2f);   // fp4: the default primitive material is magenta under URP Destroy(box.GetComponent<Collider>()); box.name = "FPT_Box";
            box.transform.localScale = new Vector3(0.14f, 0.07f, 0.1f); box.transform.position = table.transform.position + Vector3.up * 0.42f - f * 0.05f;
            Mark("pickup_big");
            yield return NBFPActions.Pickup(P, box.transform);
            Destroy(table);
            // a shelf at chest height: the Mixamo "Picking Up Object" reach (CC0 fallback if absent)
            pitch = 5f;
            var shelf = GameObject.CreatePrimitive(PrimitiveType.Cube); shelf.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.3f, 0.31f, 0.33f), 0.5f, 0.35f);   // fp4: the default primitive material is magenta under URP shelf.name = "FPT_Shelf";
            shelf.transform.position = P.transform.position + f * 0.7f + Vector3.up * 1.15f; shelf.transform.localScale = new Vector3(0.8f, 0.04f, 0.35f); shelf.transform.rotation = Quaternion.LookRotation(f);
            var can = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(can.GetComponent<Collider>()); can.name = "FPT_Can";
            can.transform.localScale = new Vector3(0.07f, 0.06f, 0.07f); can.transform.position = shelf.transform.position + Vector3.up * 0.08f - f * 0.05f;
            can.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.55f, 0.2f, 0.15f), 0.6f, 0.5f);
            yield return new WaitForSeconds(0.4f);
            Mark("pickup_shelf");
            yield return NBFPActions.Pickup(P, can.transform);
            Destroy(shelf);
            // a newspaper on a low bench: reach, open with both hands, read 2.5 s, fold, put back
            pitch = 30f;
            var bench = GameObject.CreatePrimitive(PrimitiveType.Cube); bench.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.38f, 0.36f, 0.33f), 0f, 0.3f);   // fp4: the default primitive material is magenta under URP bench.name = "FPT_Bench";
            bench.transform.position = P.transform.position + f * 0.7f + Vector3.up * 0.25f; bench.transform.localScale = new Vector3(0.9f, 0.5f, 0.4f); bench.transform.rotation = Quaternion.LookRotation(f);
            var paper = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(paper.GetComponent<Collider>()); paper.name = "FPT_Paper";
            paper.transform.localScale = new Vector3(0.36f, 0.004f, 0.27f); paper.transform.position = bench.transform.position + Vector3.up * 0.255f; paper.transform.rotation = Quaternion.LookRotation(f) * Quaternion.Euler(0, 12f, 0);
            paper.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.78f, 0.76f, 0.7f), 0f, 0.3f);
            yield return new WaitForSeconds(0.4f);
            Mark("read_paper");
            float readT = 0f;
            yield return NBFPActions.ReadPaper(P, paper.transform, () => (readT += Time.deltaTime) < 3.5f);
            Destroy(bench); Destroy(paper);
            // a wall panel ahead at chest height: fuse socket + keyhole
            pitch = 8f;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.GetComponent<Renderer>().sharedMaterial = StageMat(new Color(0.5f, 0.5f, 0.52f), 0f, 0.25f);   // fp4: the default primitive material is magenta under URP wall.name = "FPT_Wall";
            wall.transform.position = P.transform.position + f * 0.62f + Vector3.up * 1.2f; wall.transform.rotation = Quaternion.LookRotation(f); wall.transform.localScale = new Vector3(0.8f, 0.8f, 0.04f);
            var sock = new GameObject("FPT_Socket").transform; sock.position = wall.transform.position - f * 0.03f + Vector3.up * 0.05f + Vector3.Cross(Vector3.up, f) * 0.06f;
            yield return new WaitForSeconds(0.5f);
            Mark("fuse_seat");
            yield return NBFPActions.SeatFuse(P, sock, 0);
            yield return new WaitForSeconds(0.3f);
            Mark("key_turn");
            yield return NBFPActions.TurnKey(P, wall.transform.position - f * 0.025f - Vector3.up * 0.12f + Vector3.Cross(Vector3.up, f) * 0.04f, -f);
            Destroy(wall);
            yield return new WaitForSeconds(0.3f);
            // ---- tablet, with a fast turn while it is up (lag/overshoot) ----
            pitch = 12f;
            Mark("tablet");
            int oL = 0, oR = 0;
            yield return NBFPTablet.Up((l, r) => { oL = l; oR = r; });
            for (int i = 0; i < 4; i++) { yield return NBFPTablet.Fidget(oR); yield return new WaitForSeconds(0.4f); }
            Mark("tablet_turn");
            float y0 = yaw; for (float t = 0; t < 0.35f; t += Time.deltaTime) { yaw = y0 + 70f * Mathf.SmoothStep(0, 1, t / 0.35f); yield return null; }
            yield return new WaitForSeconds(0.8f);
            yield return NBFPTablet.Down(oL, oR);
            yield return new WaitForSeconds(0.8f);
            Mark("end");
            driving = false;
            yield return new WaitForSeconds(0.2f);
            Flush();
            Debug.Log($"NBFPT: done frames={frame} sheets={sheetNo}");
            Application.Quit();
        }

        // never run blind to a timeout again: a stuck action ends the test with what it has
        IEnumerator Watchdog()
        {
            for (float t = 0; t < 120f; t += Time.unscaledDeltaTime) yield return null;
            Debug.Log($"NBFPT: WATCHDOG at frame {frame}: an action never finished; quitting");
            Flush(); Application.Quit();
        }

        string seg; float segSpeed, segPitch;
        void Mark(string name) { Debug.Log($"NBFPT seg {name} frame {frame} sheet {sheetNo} tile {tile}"); }
        // fp4: Shader.Find materials rendered magenta in the player build. Clone a URP Lit material the level already uses
        // (its shader and variants are in the build for sure), strip its maps, recolour it.
        static Material litBase;
        static Material StageMat(Color c, float metallic = 0f, float smooth = 0.35f)
        {
            if (litBase == null)
                foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    var m0 = r.sharedMaterial;
                    if (m0 != null && m0.shader != null && m0.shader.name == "Universal Render Pipeline/Lit" && m0.shader.isSupported) { litBase = m0; break; }
                }
            if (litBase == null) return NBMat.Lit(c, metallic, smooth);
            var m = new Material(litBase); m.name = "FPT_Mat";
            foreach (var tp in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap", "_DetailAlbedoMap", "_DetailNormalMap" })
                if (m.HasProperty(tp)) m.SetTexture(tp, null);
            m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.DisableKeyword("_OCCLUSIONMAP"); m.DisableKeyword("_EMISSION");
            m.SetColor("_BaseColor", c); if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
            return m;
        }

        IEnumerator Seg(string name, float secs, float speed, float pitchTo)
        {
            Mark(name);
            float p0 = pitch;
            for (float t = 0; t < secs; t += Time.deltaTime)
            {
                segSpeed = speed;
                pitch = Mathf.Lerp(p0, pitchTo, Mathf.SmoothStep(0, 1, t / Mathf.Min(0.6f, secs)));
                yield return null;
            }
            segSpeed = 0f;
        }

        void Update()
        {
            if (!driving || P == null) return;
            fYaw?.SetValue(P, yaw); fPitch?.SetValue(P, pitch);
            P.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 want = P.transform.forward * segSpeed;
            vel.x = Mathf.MoveTowards(vel.x, want.x, 12f * Time.deltaTime); vel.z = Mathf.MoveTowards(vel.z, want.z, 12f * Time.deltaTime);
            if (cc.isGrounded && vel.y < 0f) vel.y = -1f; else vel.y -= 9.81f * Time.deltaTime;
            if (cc.enabled) cc.Move(vel * Time.deltaTime);
        }

        IEnumerator Capture()
        {
            while (true)
            {
                yield return new WaitForEndOfFrame();
                if (frame++ % EVERY != 0) continue;
                if (P == null || P.cam == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) continue;
                if (rt == null) { rt = new RenderTexture(TW, TH, 24); grab = new Texture2D(TW, TH, TextureFormat.RGB24, false); }
                if (sheet == null) sheet = new Texture2D(TW * COLS, TH * ROWS, TextureFormat.RGB24, false);
                var cam = P.cam; var prev = cam.targetTexture;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
                var old = RenderTexture.active; RenderTexture.active = rt;
                grab.ReadPixels(new Rect(0, 0, TW, TH), 0, 0); grab.Apply(false);
                RenderTexture.active = old;
                int cx = tile % COLS, cy = ROWS - 1 - tile / COLS;
                sheet.SetPixels(cx * TW, cy * TH, TW, TH, grab.GetPixels());
                if (++tile >= COLS * ROWS) Flush();
            }
        }

        void Flush()
        {
            if (sheet == null || tile == 0) return;
            sheet.Apply(false);
            File.WriteAllBytes(Path.Combine(dir, $"sheet_{sheetNo++:D2}.jpg"), sheet.EncodeToJPG(80));
            tile = 0;
            sheet = new Texture2D(TW * COLS, TH * ROWS, TextureFormat.RGB24, false);
        }
    }
}
