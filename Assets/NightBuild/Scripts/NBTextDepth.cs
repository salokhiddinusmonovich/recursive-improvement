using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    /// Every world TextMesh gets a depth-tested font material (NightBuild/TextDepth): no sign shows through a wall.
    /// Runs a few times after load (texts are created at runtime by several systems), then every 2 s for late ones.
    public class NBTextDepth : MonoBehaviour
    {
        static readonly Dictionary<Font, Material> mats = new Dictionary<Font, Material>();
        readonly HashSet<int> done = new HashSet<int>();
        float next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { var go = new GameObject("NBTextDepth"); DontDestroyOnLoad(go); go.AddComponent<NBTextDepth>(); }

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + (Time.timeSinceLevelLoad < 10f ? 0.5f : 2f);
            var sh = Shader.Find("NightBuild/TextDepth"); if (sh == null) return;
            int n = 0;
            foreach (var tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (tm.font == null || !done.Add(tm.GetInstanceID())) continue;
                var mr = tm.GetComponent<MeshRenderer>(); if (mr == null) continue;
                var cur = mr.sharedMaterial;   // only the stock font material (it ignores depth); a text with its own lit ink keeps it
                if (cur != null && cur.shader != null && !cur.shader.name.Contains("Text")) continue;
                if (!mats.TryGetValue(tm.font, out var m) || m == null)
                {
                    m = new Material(sh) { name = "TextDepth_" + tm.font.name, mainTexture = tm.font.material != null ? tm.font.material.mainTexture : null };
                    mats[tm.font] = m;
                }
                mr.sharedMaterial = m; n++;
            }
            if (n > 0) Debug.Log($"NBTEXTDEPTH {n} texts depth-tested");
        }
    }
}
