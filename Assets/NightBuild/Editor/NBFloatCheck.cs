using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace NightBuild.EditorTools
{
    /// Zero-floating rule: every free-standing prop must rest on something. For each prop group
    /// under the root: cast down from the bottom of its bounds; a gap over 1.5 cm is snapped down
    /// onto the hit, and anything that sinks more than 2 cm into the floor is lifted. Logs counts.
    public static partial class NBSceneBuilder
    {
        static void FloatCheck(Transform root, string label)
        {
            int checkedN = 0, snapped = 0, lifted = 0, unsupported = 0;
            string[] props = { "Chair", "CRT", "FilingCabinet", "HideDesk_", "HideLocker_", "Paper", "Crate", "Rack_", "Pump", "HoseCabinet", "RobotPart", "Phone", "FusePickup_", "Barrel", "Bucket", "Toolbox", "Box_", "Cart", "Bench", "Table", "Stool", "Bin", "wooden_bookshelf", "clipboard", "vintage_microscope", "bunsen", "binder", "old_military_crate", "hand_truck", "standing_chalkboard", "utility_box", "russian_food", "SchoolChair", "television", "drawer_cabinet", "metal_office_desk" };
            var list = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                foreach (var pn in props) if (t.name.StartsWith(pn)) { list.Add(t); break; }
            foreach (var t in list)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                if (b.size.y > 3.5f || b.size.x > 6f || b.size.z > 6f) continue;   // structure, not a prop
                checkedN++;
                // ignore the prop's own colliders while probing
                var own = t.GetComponentsInChildren<Collider>();
                foreach (var c in own) c.enabled = false;
                Vector3 c0 = new Vector3(b.center.x, b.min.y + 0.05f, b.center.z);
                float gap = float.MaxValue; float hitY = 0;
                Vector3[] probes = { c0, c0 + new Vector3(b.extents.x * 0.7f, 0, 0), c0 - new Vector3(b.extents.x * 0.7f, 0, 0), c0 + new Vector3(0, 0, b.extents.z * 0.7f), c0 - new Vector3(0, 0, b.extents.z * 0.7f) };
                foreach (var p in probes)
                    if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        float g = b.min.y - hit.point.y;
                        if (Mathf.Abs(g) < Mathf.Abs(gap)) { gap = g; hitY = hit.point.y; }
                    }
                foreach (var c in own) c.enabled = true;
                if (gap == float.MaxValue) { unsupported++; Debug.LogWarning($"NBFLOAT {label} nothing under {t.name} at {b.center}"); continue; }
                if (gap > 0.015f) { t.position -= Vector3.up * gap; snapped++; Debug.Log($"NBFLOAT {label} snap {t.name} {gap * 100:0.0}cm"); }
                else if (gap < -0.02f && gap > -0.4f) { t.position -= Vector3.up * gap; lifted++; Debug.Log($"NBFLOAT {label} lift {t.name} {-gap * 100:0.0}cm"); }
            }
            Physics.SyncTransforms();
            Debug.Log($"NBFLOATSUM {label} checked={checkedN} snapped={snapped} lifted={lifted} unsupported={unsupported}");
        }
    }
}
