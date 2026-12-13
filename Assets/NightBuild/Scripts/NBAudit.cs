using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NightBuild
{
    /// Runtime placement audit (offscreen tests): every visible prop is checked after scripts and physics have moved it.
    /// FLOAT: its lowest point hangs 1 cm - 60 cm over the surface right under it, with nothing touching its sides.
    /// SUNK: it overlaps a wall/floor/ceiling collider by more than 1 cm.
    /// ZFIGHT: two flat faces of different renderers lie in the same plane (within 2 mm) and overlap.
    public static class NBAudit
    {
        static readonly string[] hangs = { "Lamp", "Light", "Tube", "Bulb", "Sign", "Poster", "Note", "CCTV", "Cam", "Clock", "Pipe", "Cable", "Wire", "Shelf",
            "Board", "Peg", "Hook", "Window", "Moon", "Shaft", "Ceil", "Vent", "Duct", "Tray", "Emergency", "Exit", "Photo", "Tape", "Plaque", "Text", "Screen",
            "Fx", "Fog", "Glow", "Beam", "Dust", "Rain", "Sky", "Door", "Frame", "Hinge", "Lid", "Handle", "Wall", "Pivot", "Eye", "Flare", "LED", "Lever", "Breaker", "Box", "Rad", "Hanging", "Brace", "Visor" };

        static bool Hangs(Transform t)
        {
            for (var p = t; p != null; p = p.parent) foreach (var h in hangs) if (p.name.IndexOf(h, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static bool Structural(Collider c)
        {
            var s = c.bounds.size;
            int big = (s.x > 1.4f ? 1 : 0) + (s.y > 1.4f ? 1 : 0) + (s.z > 1.4f ? 1 : 0);
            return big >= 2 && !c.isTrigger;
        }

        static string Path(Transform t) { var sb = new StringBuilder(t.name); for (var p = t.parent; p != null && sb.Length < 120; p = p.parent) sb.Insert(0, p.name + "/"); return sb.ToString(); }

        /// The item a renderer belongs to: the highest parent whose renderers together stay prop-sized (a knob is part of the oscilloscope).
        static Transform ItemRoot(Transform t, out Bounds ib)
        {
            var r0 = t.GetComponent<Renderer>(); ib = r0.bounds; Transform best = t;
            for (var p = t.parent; p != null && p.parent != null; p = p.parent)
            {
                var rs = p.GetComponentsInChildren<Renderer>(); if (rs.Length > 60) break;
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                if (b.size.x > 1.6f || b.size.z > 1.6f || b.size.y > 2.2f) break;
                best = p; ib = b;
            }
            return best;
        }

        static bool IsStructurePiece(Renderer r)
        {
            var c = r.GetComponent<Collider>(); if (c != null && Structural(c)) return true;
            string n = r.name;
            if (System.Text.RegularExpressions.Regex.IsMatch(n, @"^[A-Z]{1,3}_[A-Z0-9]+_\d+_(hi|lo)\d")) return true;   // wall/ceiling slabs of the institute
            if (n.StartsWith("Step_") || n.StartsWith("CeilMoon") || n.StartsWith("Tube")) return true;
            return n.StartsWith("MC_") || n.StartsWith("Wall") || n.Contains("Frame") || n.Contains("Sill") || n.Contains("Floor") || n.Contains("Skirting") || n.Contains("Trim");
        }

        public static int Run(string label, Vector3 near, float radius)
        {
            var seenItems = new HashSet<Transform>();
            int nf = 0, ns = 0, nz = 0, nt = 0;
            var log = new StringBuilder();
            var rends = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var flats = new List<(Renderer r, int axis, float plane, Bounds b)>();
            foreach (var r in rends)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (Vector3.Distance(b.center, near) > radius) continue;
                var sz = b.size;
                if (sz.magnitude < 0.03f || sz.x > 3f || sz.z > 3f || sz.y > 2.6f) continue;   // specks, walls, floors
                if (r.gameObject.layer == 31) continue;
                bool hang = Hangs(r.transform);
                if (IsStructurePiece(r)) continue;
                var item = ItemRoot(r.transform, out var ib);
                bool firstOfItem = seenItems.Add(item);
                // FLOAT: cast down from 5 points of the bottom face
                if (!hang && sz.y < 2.2f && firstOfItem)
                {
                    b = ib; sz = b.size;
                    float best = 99f; int hits = 0;
                    Vector3[] pts = { b.center, new Vector3(b.min.x + sz.x * 0.2f, 0, b.min.z + sz.z * 0.2f), new Vector3(b.max.x - sz.x * 0.2f, 0, b.min.z + sz.z * 0.2f),
                                      new Vector3(b.min.x + sz.x * 0.2f, 0, b.max.z - sz.z * 0.2f), new Vector3(b.max.x - sz.x * 0.2f, 0, b.max.z - sz.z * 0.2f) };
                    foreach (var p in pts)
                    {
                        var o = new Vector3(p.x, b.min.y + 0.02f, p.z);
                        foreach (var h in Physics.RaycastAll(o, Vector3.down, 0.65f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            if (h.transform.IsChildOf(item) || item.IsChildOf(h.transform)) continue;
                            hits++; best = Mathf.Min(best, h.distance - 0.02f);
                        }
                    }
                    if (hits > 0 && best > 0.01f && best < 0.6f)
                    {
                        // touching something at its sides (leaning on a wall, sitting in a rack)? then it's held
                        var touch = Physics.OverlapBox(b.center, b.extents + Vector3.one * 0.015f, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                        bool held = false;
                        foreach (var c in touch) if (!c.transform.IsChildOf(item) && !item.IsChildOf(c.transform) && c.bounds.max.y > b.min.y + 0.02f) { held = true; break; }
                        if (!held) { nf++; log.Append($"  FLOAT {best * 100f:0.0}cm {Path(item)}\n"); }
                    }
                }
                // ONTOP: furniture (taller than 0.6 m) standing on other furniture instead of the floor (a cabinet on a desk)
                if (!hang && firstOfItem && ib.size.y > 0.6f)
                {
                    var o = new Vector3(ib.center.x, ib.min.y + 0.05f, ib.center.z);
                    if (Physics.Raycast(o, Vector3.down, out var fh, 0.3f, ~0, QueryTriggerInteraction.Ignore) && !fh.transform.IsChildOf(item) && !Structural(fh.collider))
                    {
                        float fy0 = float.NegativeInfinity; foreach (var hh in Physics.RaycastAll(o, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore)) if (Structural(hh.collider)) fy0 = Mathf.Max(fy0, hh.point.y);
                        if (ib.min.y > fy0 + 0.3f) { nt++; log.Append($"  ONTOP {Path(item)} on {Path(fh.transform)} ({(ib.min.y - fy0) * 100f:0}cm up)\n"); }
                    }
                }
                b = r.bounds; sz = b.size;
                // SUNK: overlapping a wall/floor slab by > 1 cm
                var inner = b.extents - Vector3.one * 0.01f;
                if (r.name.Contains("Cable") || r.name.Contains("Pipe")) inner = -Vector3.one;   // cables and pipes run into walls on purpose
                if (inner.x > 0 && inner.y > 0 && inner.z > 0)
                    foreach (var c in Physics.OverlapBox(b.center, inner, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (!Structural(c) || c.transform.IsChildOf(r.transform) || r.transform.IsChildOf(c.transform)) continue;
                        // depth along the slab's thin axis
                        var cb = c.bounds; Vector3 cs = cb.size; int ax = cs.x < cs.y ? (cs.x < cs.z ? 0 : 2) : (cs.y < cs.z ? 1 : 2);
                        float depth = Mathf.Min(b.max[ax], cb.max[ax]) - Mathf.Max(b.min[ax], cb.min[ax]);
                        if (depth > 0.01f && depth < sz[ax] + 0.001f) { ns++; log.Append($"  SUNK {depth * 100f:0.0}cm into {c.name}: {Path(r.transform)}\n"); break; }
                    }
                // flat faces for the z-fight pass
                int thin = sz.x < 0.006f ? 0 : sz.y < 0.006f ? 1 : sz.z < 0.006f ? 2 : -1;
                if (thin >= 0) flats.Add((r, thin, b.center[thin], b));
            }
            for (int i = 0; i < flats.Count; i++)
                for (int j = i + 1; j < flats.Count; j++)
                {
                    var A = flats[i]; var B = flats[j];
                    if (A.axis != B.axis || Mathf.Abs(A.plane - B.plane) > 0.002f) continue;
                    if (A.r.transform.parent == B.r.transform.parent && A.r.transform.parent != null && A.r.transform.parent.name.StartsWith("Notes")) continue;
                    var ia = A.b; ia.Expand(-0.004f);
                    if (!ia.Intersects(B.b)) continue;
                    nz++; if (nz < 60) log.Append($"  ZFIGHT {Path(A.r.transform)} <> {Path(B.r.transform)}\n");
                }
            int nd = Doorways(log);
            // world text: every TextMesh outside a screen (laptop terminal, CCTV, phone) should be a baked sign by now
            int ntx = 0;
            foreach (var tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                string pth = Path(tm.transform);
                if (pth.Contains("CCTVScreen") || pth.Contains("Screen") || pth.Contains("Terminal") || pth.Contains("LaptopTerm")) continue;
                ntx++; if (ntx < 40) log.Append($"  TEXTMESH '{tm.text.Replace("\n", " ").Substring(0, Mathf.Min(30, tm.text.Length))}' {pth}\n");
            }
            Debug.Log($"NBAUDIT {label} float={nf} sunk={ns} zfight={nz} doorblock={nd} ontop={nt} textmesh={ntx}\n{log}");
            return nf + ns + nz + nd + nt;
        }

        /// Every framed doorway: nothing may stand in the opening below 1.2 m (a mis-placed band/prop read as a slab across the door).
        static int Doorways(System.Text.StringBuilder log)
        {
            int n = 0, doors = 0;
            foreach (var j0 in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!j0.name.EndsWith("_J0")) continue;
                var j1 = j0.parent != null ? j0.parent.Find(j0.name.Substring(0, j0.name.Length - 3) + "_J1") : null;
                if (j1 == null) continue;
                doors++;
                Vector3 a = j0.position, b = j1.position; Vector3 along = (b - a); along.y = 0f; float w = along.magnitude; if (w < 0.3f) continue; along /= w;
                Vector3 nrm = Vector3.Cross(Vector3.up, along);
                // renderer bounds, not colliders: a visual-only band across the opening is exactly what we're after
                float fy = FloorUnder(Vector3.Lerp(a, b, 0.5f));
                var box = new Bounds(Vector3.Lerp(a, b, 0.5f), Vector3.zero);
                box.center = new Vector3(box.center.x, fy + 0.7f, box.center.z);
                box.size = new Vector3(Mathf.Abs(along.x) * (w - 0.25f) + Mathf.Abs(nrm.x) * 0.8f, 0.9f, Mathf.Abs(along.z) * (w - 0.25f) + Mathf.Abs(nrm.z) * 0.8f);
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled || r.name.Contains("_J") || r.name.EndsWith("_H")) continue;
                    var rb = r.bounds; if (!rb.Intersects(box)) continue;
                    if (rb.max.y < fy + 0.2f || rb.min.y > fy + 1.2f) continue;   // floor slabs, lintels
                    if (rb.size.magnitude > 30f) continue;                         // whole-room shells
                    // how far it reaches into the clear width (a wall or rail ending flush with the jamb only grazes it)
                    var ov = rb; ov.SetMinMax(Vector3.Max(rb.min, box.min), Vector3.Min(rb.max, box.max));
                    if (Mathf.Abs(along.x) * ov.size.x + Mathf.Abs(along.z) * ov.size.z < 0.05f) continue;
                    n++; if (n < 30) log.Append($"  DOORBLOCK {Path(j0)} by {Path(r.transform)}\n");
                }
            }
            log.Append($"  doors checked: {doors}\n");
            return n;
        }
        static float FloorUnder(Vector3 p) => Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var h, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? h.point.y : p.y - 1.1f;
    }
}
