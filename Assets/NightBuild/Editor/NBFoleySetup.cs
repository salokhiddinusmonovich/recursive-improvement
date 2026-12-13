// Fills NBFoley's clip arrays from Assets/NightBuild/Audio/Player/ (not a Resources folder, so the
// clips are assigned here in the editor and saved with the scene / prefab).
//   Menu:   NightBuild/Audio/Assign Player Foley
//   Code:   NBFoleySetup.Assign(foley);            // from scene builders
//           NBFoleySetup.EnsureOnPlayer(playerGo); // adds NBFoley if missing, then assigns
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace NightBuild
{
    public static class NBFoleySetup
    {
        public const string Folder = "Assets/NightBuild/Audio/Player";
        static readonly string[] SurfaceKeys = { "concrete", "tile", "metal", "wood", "asphalt", "gravel", "wet" };

        [MenuItem("NightBuild/Audio/Assign Player Foley")]
        public static void AssignMenu()
        {
            var f = Object.FindFirstObjectByType<NBFoley>(FindObjectsInactive.Include);
            if (f == null)
            {
                GameObject player = null;
                try { player = GameObject.FindWithTag("Player"); } catch (UnityException) { }
                if (player == null)
                {
                    var p = Object.FindFirstObjectByType<NBPlayer>(FindObjectsInactive.Include);
                    if (p != null) player = p.gameObject;
                }
                if (player == null)
                {
                    EditorUtility.DisplayDialog("Assign Player Foley", "No NBFoley, no object tagged Player and no NBPlayer in the open scene.", "OK");
                    return;
                }
                f = Undo.AddComponent<NBFoley>(player);
            }
            Undo.RecordObject(f, "Assign Player Foley");
            int n = Assign(f);
            Selection.activeObject = f.gameObject;
            Debug.Log("[NBFoley] assigned " + n + " clips to " + f.gameObject.name);
        }

        /// Adds NBFoley to the player if needed and assigns all clips. Returns the component.
        public static NBFoley EnsureOnPlayer(GameObject player)
        {
            if (player == null) return null;
            var f = player.GetComponent<NBFoley>();
            if (f == null) f = player.AddComponent<NBFoley>();
            Assign(f);
            return f;
        }

        /// Fills every array by file-name pattern. Returns the number of clips assigned.
        public static int Assign(NBFoley f)
        {
            if (f == null) return 0;
            var all = LoadAll();
            int count = 0;
            if (f.surfaces == null || f.surfaces.Length != NBFoley.SurfaceCount)
            {
                f.surfaces = new NBFoley.SurfaceClips[NBFoley.SurfaceCount];
            }
            for (int i = 0; i < NBFoley.SurfaceCount; i++)
            {
                if (f.surfaces[i] == null) f.surfaces[i] = new NBFoley.SurfaceClips();
                var sc = f.surfaces[i];
                sc.name = ((NBSurface)i).ToString();
                string k = SurfaceKeys[i];
                sc.walk = Series(all, "nb_pl_step_" + k + "_walk_", ref count);
                sc.run = Series(all, "nb_pl_step_" + k + "_run_", ref count);
                sc.crouch = Series(all, "nb_pl_step_" + k + "_crouch_", ref count);
            }
            f.jump = Series(all, "nb_pl_jump_", ref count);
            f.landConcrete = Series(all, "nb_pl_land_concrete_", ref count);
            f.landMetal = Series(all, "nb_pl_land_metal_", ref count);
            f.landWood = Series(all, "nb_pl_land_wood_", ref count);
            f.scuff = Series(all, "nb_pl_scuff_", ref count);
            f.clothWalk = Series(all, "nb_pl_cloth_walk_", ref count);
            f.clothRun = Series(all, "nb_pl_cloth_run_", ref count);
            f.clothTurn = Series(all, "nb_pl_cloth_turn_", ref count);
            f.breathRunIn = Series(all, "nb_pl_breath_run_in_", ref count);
            f.breathRunOut = Series(all, "nb_pl_breath_run_out_", ref count);
            f.breathExhausted = Series(all, "nb_pl_breath_exhausted_", ref count);
            f.breathScared = Series(all, "nb_pl_breath_scared_", ref count);
            f.breathCalm = Series(all, "nb_pl_breath_calm_", ref count);
            AudioClip hr;
            if (all.TryGetValue("nb_pl_breath_hold_release", out hr)) { f.breathHoldRelease = hr; count++; }

            EditorUtility.SetDirty(f);
            if (!Application.isPlaying && f.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(f.gameObject.scene);
            if (count == 0) Debug.LogWarning("[NBFoley] no clips found in " + Folder);
            return count;
        }

        static Dictionary<string, AudioClip> LoadAll()
        {
            var d = new Dictionary<string, AudioClip>();
            if (!AssetDatabase.IsValidFolder(Folder)) return d;
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) d[Path.GetFileNameWithoutExtension(path)] = clip;
            }
            return d;
        }

        /// prefix + NN (01, 02, ...) in name order.
        static AudioClip[] Series(Dictionary<string, AudioClip> all, string prefix, ref int count)
        {
            var names = new List<string>();
            foreach (var kv in all)
            {
                if (!kv.Key.StartsWith(prefix)) continue;
                string rest = kv.Key.Substring(prefix.Length);
                int num;
                if (int.TryParse(rest, out num)) names.Add(kv.Key);
            }
            names.Sort(System.StringComparer.Ordinal);
            var arr = new AudioClip[names.Count];
            for (int i = 0; i < names.Count; i++) arr[i] = all[names[i]];
            count += arr.Length;
            return arr;
        }
    }
}
