using System.Collections;
using System.IO;
using UnityEngine;

namespace NightBuild
{
    /// Player-build check (only with the command-line flag -nbSnap <dir>): renders fixed views of the street into PNGs
    /// through an offscreen RenderTexture, logs renderers with missing meshes/materials/shaders, then quits.
    /// Lets a batchmode player show what the real build draws, without opening a window.
    public class NBPlayerSnap : MonoBehaviour
    {
        string dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-nbSnap")
                {
                    var go = new GameObject("NBPlayerSnap"); DontDestroyOnLoad(go);
                    go.AddComponent<NBPlayerSnap>().dir = args[i + 1];
                }
        }

        static bool Has(string a) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), a) >= 0;

        IEnumerator Start()
        {
            Directory.CreateDirectory(dir);
            // -nbViaLoad: started in a boot scene; load Street the way the main game does (LoadSceneAsync, Single or Additive)
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Street")
            {
                yield return new WaitForSecondsRealtime(1.5f);
                var mode = Has("-nbAdditive") ? UnityEngine.SceneManagement.LoadSceneMode.Additive : UnityEngine.SceneManagement.LoadSceneMode.Single;
                Debug.Log("NB snap: loading Street async, " + mode);
                var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Street", mode);
                while (op != null && !op.isDone) yield return null;
                if (mode == UnityEngine.SceneManagement.LoadSceneMode.Additive)
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(UnityEngine.SceneManagement.SceneManager.GetSceneByName("Street"));
            }
            yield return new WaitForSecondsRealtime(4f);
            int bad = 0, total = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                total++;
                var mf = r.GetComponent<MeshFilter>();
                string why = null;
                if (mf == null || mf.sharedMesh == null) why = "no mesh";
                else if (mf.sharedMesh.vertexCount == 0) why = "empty mesh";
                else if (!r.isPartOfStaticBatch && r.sharedMaterials.Length < mf.sharedMesh.subMeshCount) /* batched: combined mesh */ why = $"mats {r.sharedMaterials.Length} < submeshes {mf.sharedMesh.subMeshCount}";
                else foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) { why = "null material"; break; }
                        if (m.shader == null || !m.shader.isSupported || m.shader.name.Contains("InternalError")) { why = "bad shader " + (m.shader != null ? m.shader.name : "null"); break; }
                    }
                if (why != null) { bad++; if (bad < 60) Debug.Log($"NB snap: BAD {r.name} ({why})"); }
            }
            Debug.Log($"NB snap: renderers {total}, bad {bad}");
            var src = Camera.main;
            var camGo = new GameObject("SnapCam"); var cam = camGo.AddComponent<Camera>();
            if (src != null) { cam.CopyFrom(src); src.enabled = false; }
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
            var shots = new (string n, Vector3 p, Vector3 l)[]
            {
                ("p01_gate_inside", new Vector3(0.6f, 1.62f, -9f), new Vector3(0.4f, 1.9f, 20f)),
                ("p02_gate_out", new Vector3(-1.0f, 1.62f, 3f), new Vector3(1.2f, 1.6f, 40f)),
                ("p03_left_blocks", new Vector3(-3.0f, 1.7f, 8f), new Vector3(-13.5f, 6f, 40f)),
                ("p04_blocks", new Vector3(5.5f, 1.74f, 100f), new Vector3(-13.5f, 7f, 130f)),
                ("p05_mid_street", new Vector3(-4.8f, 1.74f, 92f), new Vector3(0f, 1.8f, 140f)),
                ("p06_gate_back", new Vector3(1.0f, 1.74f, 26f), new Vector3(0f, 3f, -5f)),
                ("p07_factory_doors", new Vector3(3.2f, 1.62f, -13.8f), new Vector3(-0.5f, 3.2f, -20.4f)),
                ("p08_skyline", new Vector3(1.2f, 1.7f, 58f), new Vector3(26f, 15f, 200f)),
                ("p09_bus_stop", new Vector3(4.6f, 1.74f, 188f), new Vector3(7.2f, 1.3f, 200f)),
                // salokh's two screenshots: the first block's end wall from the street, the admin block through the gate
                ("p10_bug_gable", new Vector3(-4.6f, 1.7f, 2.5f), new Vector3(-16f, 7f, 22f)),
                ("p12_zarya_watcher", new Vector3(-20.5f, 1.7f, 82f), new Vector3(-25.5f, 1.4f, 85.5f)),
                ("p13_zarya_creep", new Vector3(2.4f, 1.7f, 171.5f), new Vector3(3.8f, 1.2f, 176f)),
                ("p11_bug_gate_admin", new Vector3(0.5f, 3.6f, 3.5f), new Vector3(12f, 6f, -20f)),
            };
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            foreach (var s in shots)
            {
                cam.transform.SetPositionAndRotation(s.p, Quaternion.LookRotation(s.l - s.p));
                for (int k = 0; k < 4; k++) { yield return null; cam.Render(); }
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(dir, s.n + ".png"), tex.EncodeToPNG());
                if (s.n.Contains("bug"))
                {
                    // the same view with occlusion culling off: if they differ, the baked occlusion data is the culprit
                    cam.useOcclusionCulling = false;
                    for (int k = 0; k < 4; k++) { yield return null; cam.Render(); }
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, s.n + "_noOcclusion.png"), tex.EncodeToPNG());
                    cam.useOcclusionCulling = src != null ? src.useOcclusionCulling : true;
                    // diagnostics: fog off, then a strong flat ambient. Truly missing geometry stays see-through in both.
                    bool fog = RenderSettings.fog; var am = RenderSettings.ambientMode; var ac = RenderSettings.ambientLight; var pr = RenderSettings.ambientProbe;
                    RenderSettings.fog = false;
                    for (int k = 0; k < 4; k++) { yield return null; cam.Render(); }
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, s.n + "_noFog.png"), tex.EncodeToPNG());
                    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.6f, 0.6f, 0.6f);
                    var sh = new UnityEngine.Rendering.SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.6f, 0.6f, 0.6f)); RenderSettings.ambientProbe = sh;
                    for (int k = 0; k < 4; k++) { yield return null; cam.Render(); }
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, s.n + "_bright.png"), tex.EncodeToPNG());
                    RenderSettings.fog = fog; RenderSettings.ambientMode = am; RenderSettings.ambientLight = ac; RenderSettings.ambientProbe = pr;
                    Debug.Log($"NB snap diag {s.n}: ambientMode={am} probe0={pr[0,0]:F3} sky={RenderSettings.ambientSkyColor} fog={fog} dens={RenderSettings.fogDensity}");
                }
                Debug.Log("NB snap: wrote " + s.n);
            }
            Destroy(camGo);
            if (src != null) src.enabled = true;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nbSnapEnding") >= 0) yield return Ending(tex, rt);
            Application.Quit(0);
        }

        void Grab(Camera c, Texture2D tex, RenderTexture rt, string name)
        {
            if (c == null) return;
            var keep = c.targetTexture; c.targetTexture = rt; c.Render(); c.targetTexture = keep;
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        }

        /// Runs the bus ending by itself (autoplay) and films it: a frame every 1.2 s, named by the ending's stage.
        IEnumerator Ending(Texture2D tex, RenderTexture rt)
        {
            var g = NBStreetGame.Instance;
            if (g == null || g.player == null || g.busStop == null) { Debug.Log("NB snap: no game/bus stop"); yield break; }
            NBStreetEnding.AutoPlay = true;
            float w = 0f;
            while (g.State != NBStreetGame.Phase.Walk && w < 15f) { w += Time.unscaledDeltaTime; yield return null; }
            // signs up close: a camera 2 m in front of a few of them, as a player would see them (lit by the scene)
            {
                int sn = 0;
                foreach (var nm in new[] { "Sign_NII", "Sign_City", "Poster", "Sign_Ostorozhno", "HouseNumber", "Sign_Kiosk", "Sign_NoEntry", "Slogan" })
                {
                    var go = GameObject.Find(nm); if (go == null) continue;
                    var r = go.GetComponentInChildren<Renderer>(); if (r == null) continue;
                    Vector3 c = r.bounds.center;
                    Vector3 nrm = go.transform.forward;
                    float dist = nm == "Slogan" || nm == "Sign_NII" ? 9f : 2f;
                    foreach (float sg in new[] { 1f, -1f })
                    {
                        Vector3 cp = c + nrm * sg * dist; cp.y = Mathf.Max(cp.y - 0.25f, c.y - 0.6f);
                        if (Physics.Linecast(cp, c + nrm * sg * 0.15f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                        var sgo = new GameObject("SnapSign"); var sc = sgo.AddComponent<Camera>(); sc.fieldOfView = 55f; sc.nearClipPlane = 0.05f;
                        var urp = sgo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); urp.renderPostProcessing = true;
                        sgo.transform.position = cp; sgo.transform.LookAt(c); sc.enabled = false;
                        yield return null;
                        Grab(sc, tex, rt, $"s{sn++:00}_{nm}_{(sg > 0 ? "a" : "b")}"); Destroy(sgo);
                    }
                }
                Debug.Log("NB snap: sign frames " + sn);
            }
            // the courtyard hunt first: walk in past the trigger, film it stepping out and coming
            var hunter = FindFirstObjectByType<NBStreetHunter>();
            if (hunter != null && hunter.porch != null)
            {
                Vector3 hp = hunter.porch.position;
                g.player.Teleport(new Vector3(2.5f, g.player.transform.position.y, hunter.triggerZ - 2f), -35f, 0f);
                int hn = 0;
                for (float ht = 0; ht < 9f; ht += 0.6f)
                {
                    yield return new WaitForSecondsRealtime(0.6f);
                    var c0 = g.player.cam; Vector3 look = hunter.unit != null ? hunter.unit.transform.position + Vector3.up * 1.3f : hp;
                    g.player.Teleport(g.player.transform.position, Quaternion.LookRotation(look - c0.transform.position).eulerAngles.y, 3f);
                    Grab(c0, tex, rt, $"h{hn++:00}_{NBStreetHunter.Stage}");
                }
                Debug.Log("NB snap: hunt frames " + hn + ", stage " + NBStreetHunter.Stage);
            }
            g.player.Teleport(g.busStop.position + Vector3.back * 1.5f + Vector3.right * 0.9f, 0f, 0f);   // out from under the shelter roof, at the kerb
            float t = 0f, cctvAt = -1f; int n = 0; int side = 0;
            var endSeq = FindFirstObjectByType<NBStreetEnding>();
            while (t < 150f)
            {
                string st0 = NBStreetEnding.Stage;
                bool fast = st0 == "breach" || st0 == "chase" || st0 == "made_it" || st0 == "doors_slam" || st0 == "hammer" || st0 == "reflection" || st0 == "behind" || st0 == "screen";
                float step = fast ? 0.35f : 1.2f;
                yield return new WaitForSecondsRealtime(step); t += step;
                // the breach, also from 6 m off the porch (a witness view)
                if ((st0 == "breach" || st0 == "chase") && endSeq != null && endSeq.porchDoor != null && side < 12)
                {
                    var dt = endSeq.porchDoor.transform;
                    var wg = new GameObject("SnapWitness"); var wc = wg.AddComponent<Camera>(); wc.fieldOfView = 60f; wc.nearClipPlane = 0.05f;
                    var urp = wg.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); urp.renderPostProcessing = true;
                    wg.transform.position = dt.position - dt.forward * 6f + dt.right * 2.2f + Vector3.up * 1.6f;
                    wg.transform.LookAt(dt.position + Vector3.up * 1.2f);
                    wc.enabled = false; Grab(wc, tex, rt, $"w{side++:00}_{st0}"); Destroy(wg);
                }
                Camera best = null;
                foreach (var c in Camera.allCameras) if (c.enabled && c.gameObject.activeInHierarchy && (best == null || c.depth >= best.depth)) best = c;
                if (best != null)
                {
                    var keep = best.targetTexture; best.targetTexture = rt; best.Render(); best.targetTexture = keep;
                    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = null;
                    string st = string.IsNullOrEmpty(NBStreetEnding.Stage) ? g.State.ToString().ToLower() : NBStreetEnding.Stage;
                    File.WriteAllBytes(Path.Combine(dir, $"e{n++:000}_{st}.png"), tex.EncodeToPNG());
                }
                if (NBStreetEnding.Stage == "cctv" && cctvAt < 0f) cctvAt = t;
                if (cctvAt > 0f && t - cctvAt > 9f) break;
            }
            Debug.Log($"NB snap: ending frames {n}, last stage {NBStreetEnding.Stage}");
        }
    }
}
