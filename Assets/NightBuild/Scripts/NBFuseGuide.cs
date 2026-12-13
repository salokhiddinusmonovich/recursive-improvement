using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace NightBuild
{
    /// Makes the fuse hunt readable by logic (review item 6): every fuse has a landmark (a red emergency lamp above it
    /// and a buzzing faulty panel you can follow by ear), a small glint when your torch passes over it, and there is an
    /// evacuation plan on the wall at the start with the fuse rooms marked in red.
    public class NBFuseGuide : MonoBehaviour
    {
        public static NBFuseGuide Instance;
        readonly List<Transform> fuses = new List<Transform>();
        readonly List<Light> glints = new List<Light>();
        readonly List<AudioSource> buzz = new List<AudioSource>();
        NBPlayer player;
        public static readonly string[] Hints = {
            "ofislar qanoti, 7-xona stoli (qizil chiroq)",
            "server zali, ko'k nur yonida, polda (qizil chiroq)",
            "yig'uv zali, 6-javon, 2-qavat (qizil chiroq)" };

        public void Init(IList<Transform> fuseList, NBPlayer p, Transform breaker, Vector3 startPos, Vector3 startFwd)
        {
            Instance = this; player = p;
            var buzzClip = NBSoundtrack.Clip("Ambience/nb_src_sodium_lamp_buzz");
            foreach (var f in fuseList)
            {
                fuses.Add(f);
                // landmark: a caged red emergency lamp 1.1 m above the fuse
                var lampGo = new GameObject("FuseLandmark_" + f.name);
                lampGo.transform.position = f.position + Vector3.up * 1.1f;
                var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(bulb.GetComponent<Collider>());
                bulb.transform.SetParent(lampGo.transform, false); bulb.transform.localScale = Vector3.one * 0.07f;
                var mr = bulb.GetComponent<MeshRenderer>();
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", new Color(0.3f, 0.02f, 0.02f)); mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", new Color(2.2f, 0.12f, 0.08f));
                mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var l = lampGo.AddComponent<Light>(); l.type = LightType.Point; l.color = new Color(1f, 0.16f, 0.1f); l.range = 3.2f; l.intensity = 1.6f; l.shadows = LightShadows.None;
                // the sound guide: a faulty buzz you can walk toward
                if (buzzClip != null)
                {
                    var a = lampGo.AddComponent<AudioSource>(); a.clip = buzzClip; a.loop = true; a.spatialBlend = 1f; a.volume = 0.32f;
                    a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 1.5f; a.maxDistance = 16f; a.dopplerLevel = 0f; a.Play();
                    buzz.Add(a);
                }
                else buzz.Add(null);
                // the glint: a tiny light right on the fuse that sparkles when the torch looks at it
                var g = new GameObject("FuseGlint").AddComponent<Light>(); g.transform.SetParent(f, false); g.transform.localPosition = Vector3.up * 0.05f;
                g.type = LightType.Point; g.range = 0.35f; g.intensity = 0f; g.color = new Color(1f, 0.95f, 0.8f); g.shadows = LightShadows.None;
                glints.Add(g);
            }
            BuildPlan(breaker, startPos, startFwd);
            this.breaker = breaker;
            // big painted floor numbers at the stairwell (review item 27)
            Paint(new Vector3(11.2f, 1.7f, -22f), "1\nQAVAT", new Color(0.75f, 0.68f, 0.5f));
            Paint(new Vector3(5.5f, -2.3f, -22f), "-1\nPODVAL", new Color(0.7f, 0.18f, 0.12f));
            Debug.Log($"NBFUSEGUIDE landmarks={fuses.Count} buzz={(buzzClip != null)}");
        }

        Transform breaker; Vector3 trailTo = Vector3.positiveInfinity; readonly List<GameObject> trail = new List<GameObject>(); float trailT;
        /// Light breadcrumbs: dim emergency floor lamps every ~7 m along the walkable path to the next objective.
        void UpdateTrail()
        {
            trailT -= Time.deltaTime; if (trailT > 0f) return; trailT = 2f;
            var g = NBInstGame.Instance; if (g == null) return;
            Vector3? goal = null;
            if (g.Fuses > 0 && g.Inserted + g.Fuses >= 3 && breaker != null) goal = breaker.position;
            else foreach (var f in fuses) if (f != null && f.gameObject.activeSelf) { goal = f.position; break; }
            if (goal == null) { Clear(); return; }
            if ((goal.Value - trailTo).sqrMagnitude < 0.01f) return;
            trailTo = goal.Value; Clear();
            var path = new NavMeshPath();
            if (!NavMesh.SamplePosition(player.transform.position, out var a, 3f, NavMesh.AllAreas) || !NavMesh.SamplePosition(goal.Value, out var b, 3f, NavMesh.AllAreas)) return;
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path) || path.corners.Length < 2) return;
            float acc = 3f;
            for (int i = 1; i < path.corners.Length; i++)
            {
                Vector3 p0 = path.corners[i - 1], p1 = path.corners[i]; float len = Vector3.Distance(p0, p1);
                for (float d = acc; d < len; d += 7f)
                {
                    var l = new GameObject("TrailLamp").AddComponent<Light>(); l.type = LightType.Point; l.range = 1.4f; l.intensity = 0.5f; l.color = new Color(1f, 0.25f, 0.12f); l.shadows = LightShadows.None;
                    l.transform.position = Vector3.Lerp(p0, p1, d / len) + Vector3.up * 0.12f; trail.Add(l.gameObject);
                    acc = d;
                }
                acc = Mathf.Max(0f, acc + 7f - len) % 7f;
            }
            Debug.Log($"NBFUSEGUIDE trail {trail.Count} lamps to {trailTo}");
        }
        void Clear() { foreach (var t in trail) if (t != null) Destroy(t); trail.Clear(); }

        void Paint(Vector3 at, string text, Color c)
        {
            foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                if (Physics.Raycast(at, dir, out var h, 3.5f, ~(1 << 2), QueryTriggerInteraction.Ignore) && Mathf.Abs(h.normal.y) < 0.2f)
                {
                    var tm = new GameObject("FloorNumber").AddComponent<TextMesh>();
                    tm.text = text; tm.fontSize = 96; tm.characterSize = 0.05f; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = c;
                    var f = Resources.Load<Font>("NBMono"); if (f != null) { tm.font = f; tm.GetComponent<MeshRenderer>().sharedMaterial = f.material; }
                    tm.transform.position = h.point + h.normal * 0.01f; tm.transform.rotation = Quaternion.LookRotation(-h.normal);
                    Debug.Log($"NBFUSEGUIDE floor number '{text.Replace("\n", " ")}' at {h.point}");
                    return;
                }
        }

        void Update()
        {
            if (player == null || player.cam == null) return;
            UpdateTrail();
            var cam = player.cam.transform;
            for (int i = 0; i < fuses.Count; i++)
            {
                bool live = fuses[i] != null && fuses[i].gameObject.activeSelf;
                if (buzz[i] != null) { if (!live && buzz[i].isPlaying) { buzz[i].Stop(); buzz[i].GetComponent<Light>().intensity = 0.25f; } }
                if (!live) { glints[i].intensity = 0f; continue; }
                Vector3 to = fuses[i].position - cam.position; float d = to.magnitude;
                float aim = Vector3.Dot(cam.forward, to / Mathf.Max(d, 0.01f));
                float k = d < 9f && aim > 0.94f ? Mathf.InverseLerp(0.94f, 1f, aim) * Mathf.InverseLerp(9f, 2f, d) : 0f;
                glints[i].intensity = Mathf.Lerp(glints[i].intensity, k * (1.2f + 0.8f * Mathf.PerlinNoise(Time.time * 9f, i)), Time.deltaTime * 12f);
            }
        }

        /// The evacuation plan: a top-down map of the ground floor drawn from the navmesh, fuse rooms in red, the breaker
        /// (basement) in blue, "you are here" in yellow. Hung on the nearest wall in front of the hunt start.
        void BuildPlan(Transform breaker, Vector3 start, Vector3 fwd)
        {
            var tri = NavMesh.CalculateTriangulation();
            if (tri.vertices.Length == 0) return;
            Bounds b = new Bounds(start, Vector3.zero);
            foreach (var v in tri.vertices) if (Mathf.Abs(v.y - start.y) < 1.2f) b.Encapsulate(v);
            foreach (var f in fuses) b.Encapsulate(f.position);
            b.Expand(new Vector3(3f, 0, 3f));
            int W = 512, H = Mathf.Clamp(Mathf.RoundToInt(512 * b.size.z / Mathf.Max(1f, b.size.x)), 160, 512);
            var px = new Color32[W * H];
            var paper = new Color32(214, 206, 182, 255); for (int i = 0; i < px.Length; i++) px[i] = paper;
            System.Func<Vector3, Vector2> P = v => new Vector2((v.x - b.min.x) / b.size.x * (W - 1), (v.z - b.min.z) / b.size.z * (H - 1));
            var floor = new Color32(240, 236, 220, 255);
            for (int t = 0; t + 2 < tri.indices.Length; t += 3)
            {
                Vector3 a = tri.vertices[tri.indices[t]], c = tri.vertices[tri.indices[t + 1]], d = tri.vertices[tri.indices[t + 2]];
                if (Mathf.Abs(a.y - start.y) > 1.2f) continue;
                FillTri(px, W, H, P(a), P(c), P(d), floor);
            }
            // walls = edge of the walkable area, drawn dark
            var ink = new Color32(40, 38, 36, 255); var outPx = (Color32[])px.Clone();
            for (int y = 1; y < H - 1; y++) for (int x = 1; x < W - 1; x++)
                    if (px[y * W + x].r == paper.r && px[y * W + x].g == paper.g && (px[y * W + x + 1].r == floor.r || px[y * W + x - 1].r == floor.r || px[(y + 1) * W + x].r == floor.r || px[(y - 1) * W + x].r == floor.r)) outPx[y * W + x] = ink;
            px = outPx;
            foreach (var f in fuses) Dot(px, W, H, P(f.position), 9, new Color32(200, 20, 16, 255));
            if (breaker != null) Dot(px, W, H, P(breaker.position), 8, new Color32(30, 60, 190, 255));
            Dot(px, W, H, P(start), 7, new Color32(230, 180, 0, 255));
            // the guard's keys (archive): a green dot, so the plan answers "where are the keys?" before anyone asks
            var kr = NBInstGame.Instance != null ? NBInstGame.Instance.KeyRingT : null;
            if (kr != null) Dot(px, W, H, P(kr.position), 8, new Color32(40, 170, 60, 255));
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true); tex.SetPixels32(px); tex.Apply(true); tex.filterMode = FilterMode.Trilinear; tex.anisoLevel = 4;

            // hang it: on the wall straight ahead of the start (or to the side), at eye height
            Vector3 eye = start + Vector3.up * 1.5f; RaycastHit hit = default; bool ok = false;
            foreach (var dir in new[] { fwd, Quaternion.Euler(0, 90, 0) * fwd, Quaternion.Euler(0, -90, 0) * fwd, -fwd })
                if (Physics.Raycast(eye, dir, out hit, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore) && hit.normal.y < 0.2f) { ok = true; break; }
            if (!ok) return;
            var board = GameObject.CreatePrimitive(PrimitiveType.Quad); board.name = "EvacuationPlan"; Destroy(board.GetComponent<Collider>());
            float w = 0.9f, h = w * H / W;
            board.transform.position = hit.point + hit.normal * 0.012f; board.transform.rotation = Quaternion.LookRotation(-hit.normal); board.transform.localScale = new Vector3(w, h, 1f);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.SetTexture("_BaseMap", tex); m.SetFloat("_Smoothness", 0.35f);
            board.GetComponent<MeshRenderer>().sharedMaterial = m;
            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(frame.GetComponent<Collider>());
            frame.transform.position = board.transform.position + hit.normal * -0.008f; frame.transform.rotation = board.transform.rotation; frame.transform.localScale = new Vector3(w + 0.05f, h + 0.05f, 0.012f);
            var fm = new Material(Shader.Find("Universal Render Pipeline/Lit")); fm.SetColor("_BaseColor", new Color(0.55f, 0.08f, 0.06f)); frame.GetComponent<MeshRenderer>().sharedMaterial = fm;
            var title = new GameObject("PlanTitle").AddComponent<TextMesh>();
            title.text = "EVAKUATSIYA REJASI · qizil — saqlagichlar · ko'k — shchit (podval) · sariq — siz"; title.characterSize = 0.012f; title.fontSize = 64; title.anchor = TextAnchor.LowerCenter; title.color = new Color(0.9f, 0.88f, 0.8f);
            title.transform.position = board.transform.position + Vector3.up * (h / 2f + 0.035f) + hit.normal * 0.005f; title.transform.rotation = board.transform.rotation;
            var lamp = new GameObject("PlanLight").AddComponent<Light>(); lamp.type = LightType.Spot; lamp.spotAngle = 60f; lamp.range = 2.2f; lamp.intensity = 1.4f; lamp.color = new Color(1f, 0.9f, 0.75f);
            lamp.transform.position = board.transform.position + hit.normal * 0.7f + Vector3.up * 0.5f; lamp.transform.LookAt(board.transform.position);
            Debug.Log($"NBFUSEGUIDE plan at {board.transform.position} {W}x{H}");
        }

        static void Dot(Color32[] px, int W, int H, Vector2 c, int r, Color32 col)
        {
            for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++)
                {
                    int X = (int)c.x + x, Y = (int)c.y + y; if (X < 0 || Y < 0 || X >= W || Y >= H) continue;
                    float rr = Mathf.Sqrt(x * x + y * y); if (rr <= r) px[Y * W + X] = rr > r - 2 ? new Color32(20, 20, 20, 255) : col;
                }
        }

        static void FillTri(Color32[] px, int W, int H, Vector2 a, Vector2 b, Vector2 c, Color32 col)
        {
            int x0 = Mathf.Max(0, (int)Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = Mathf.Min(W - 1, (int)Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 1);
            int y0 = Mathf.Max(0, (int)Mathf.Min(a.y, Mathf.Min(b.y, c.y))), y1 = Mathf.Min(H - 1, (int)Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + 1);
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y); if (Mathf.Abs(area) < 1e-4f) return;
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    float w0 = ((b.x - x) * (c.y - y) - (c.x - x) * (b.y - y)) / area, w1 = ((c.x - x) * (a.y - y) - (a.x - x) * (c.y - y)) / area, w2 = 1 - w0 - w1;
                    if (w0 >= -0.02f && w1 >= -0.02f && w2 >= -0.02f) px[y * W + x] = col;
                }
        }
    }
}
