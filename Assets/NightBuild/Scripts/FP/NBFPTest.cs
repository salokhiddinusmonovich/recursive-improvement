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
            yaw = P.Yaw; pitch = 0f;
            // walk toward the most open direction
            float best = 0f; float bestYaw = yaw;
            for (int k = 0; k < 8; k++)
            {
                float y = k * 45f; Vector3 d = Quaternion.Euler(0, y, 0) * Vector3.forward;
                float free = Physics.Raycast(P.transform.position + Vector3.up, d, out var h, 20f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? h.distance : 20f;
                if (free > best) { best = free; bestYaw = y; }
            }
            yaw = bestYaw; driving = true;
            Debug.Log($"NBFPT: start at {P.transform.position} yaw {yaw} free {best:0.0} m");
            StartCoroutine(Capture());

            yield return Seg("idle_look_ahead", 1.5f, 0f, 0f);
            yield return Seg("walk", 3f, 2.0f, 0f);
            yield return Seg("walk_look_down", 2.5f, 2.0f, 62f);
            yield return Seg("stand_look_down", 2f, 0f, 62f);
            yield return Seg("turn_back", 1f, 0f, 0f);
            yaw += 180f;
            yield return Seg("sprint", 2f, 4.4f, 0f);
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

            // ---- hands ----
            Vector3 eye = P.cam.transform.position, f = Vector3.ProjectOnPlane(P.cam.transform.forward, Vector3.up).normalized;
            pitch = 25f; yield return new WaitForSeconds(0.5f);
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube); table.name = "FPT_Table";
            table.transform.position = P.transform.position + f * 0.75f + Vector3.up * 0.38f; table.transform.localScale = new Vector3(0.8f, 0.76f, 0.5f);
            table.transform.rotation = Quaternion.LookRotation(f);
            var item = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(item.GetComponent<Collider>()); item.name = "FPT_Fuse";
            item.transform.localScale = new Vector3(0.026f, 0.022f, 0.026f); item.transform.position = table.transform.position + Vector3.up * 0.39f - f * 0.1f;
            item.GetComponent<Renderer>().sharedMaterial = NBMat.Lit(new Color(0.82f, 0.8f, 0.74f), 0f, 0.55f);
            Mark("pickup_small");
            yield return NBFPActions.Pickup(P, item.transform);
            yield return new WaitForSeconds(0.4f);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(box.GetComponent<Collider>()); box.name = "FPT_Box";
            box.transform.localScale = new Vector3(0.14f, 0.07f, 0.1f); box.transform.position = table.transform.position + Vector3.up * 0.42f - f * 0.05f;
            Mark("pickup_big");
            yield return NBFPActions.Pickup(P, box.transform);
            Destroy(table);
            // a wall panel ahead at chest height: fuse socket + keyhole
            pitch = 8f;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "FPT_Wall";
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

        string seg; float segSpeed, segPitch;
        void Mark(string name) { Debug.Log($"NBFPT seg {name} frame {frame} sheet {sheetNo} tile {tile}"); }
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
