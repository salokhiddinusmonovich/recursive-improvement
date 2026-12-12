using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    public enum NBPickupKind { Battery, Film, Fuse, Bolts }

    /// Batteries (flashlight), film (camera) and spare fuses (fuse box), scattered around the garage.
    /// The director drops a new one every in-game hour, often somewhere you'd rather not walk to.
    public class NBPickups : MonoBehaviour
    {
        public static NBPickups Instance { get; private set; }

        static readonly Vector3[] Spots =
        {
            new Vector3(-0.25f, 0.775f, 2.45f),   // desk, left corner
            new Vector3(1.75f, 0.02f, -1.55f),  // floor by the crates
            new Vector3(1.5f, 0.02f, 0.05f),     // floor by the toolbox
            new Vector3(-1.95f, 0.02f, 0.2f),    // floor by the shelves
            new Vector3(-1.5f, 0.02f, -2.55f),   // by UNIT-7's chair
            new Vector3(1.4f, 0.02f, -2.55f),    // by the garage door
            new Vector3(2.2f, 0.02f, 1.3f),      // under the sticky notes
            new Vector3(-0.6f, 0.02f, 0.5f),     // middle of the floor
        };

        NBNightManager night;
        readonly Dictionary<int, GameObject> taken = new Dictionary<int, GameObject>();
        Material battMat, copper, filmMat, fuseMat;

        void Awake() { Instance = this; }

        void Start()
        {
            night = NBNightManager.Instance;
            battMat = NBMat.Lit(new Color(0.75f, 0.45f, 0.05f), 0.2f, 0.5f);
            copper = NBMat.Lit(new Color(0.7f, 0.45f, 0.25f), 1f, 0.7f);
            filmMat = NBMat.Lit(new Color(0.06f, 0.06f, 0.06f), 0.1f, 0.6f);
            fuseMat = NBMat.Emissive(new Color(0.8f, 0.85f, 0.9f), new Color(0.4f, 0.6f, 1f), 0.25f);
            Spawn(NBPickupKind.Battery, 0);
            Spawn(NBPickupKind.Film, 6);
        }

        /// Spawns at a given spot (or a random free one with spot = -1). Prefers spots far from the player.
        public bool Spawn(NBPickupKind kind, int spot = -1)
        {
            if (spot < 0)
            {
                float best = -1f;
                for (int i = 0; i < Spots.Length; i++)
                {
                    if (taken.ContainsKey(i) && taken[i] != null) continue;
                    float d = night != null && night.player != null ? Vector3.Distance(Spots[i], night.player.transform.position) : 0f;
                    d += Random.Range(0f, 1.5f);
                    if (d > best) { best = d; spot = i; }
                }
                if (spot < 0) return false;
            }
            else if (taken.ContainsKey(spot) && taken[spot] != null) return false;

            var root = new GameObject("Pickup_" + kind).transform;
            root.position = Spots[spot];
            root.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            switch (kind)
            {
                case NBPickupKind.Battery:
                    NBProp.Cyl("Cell", root, new Vector3(0, 0.03f, 0), new Vector3(0.033f, 0.03f, 0.033f), battMat, new Vector3(0, 0, 90));
                    NBProp.Cyl("Tip", root, new Vector3(0.033f, 0.03f, 0), new Vector3(0.012f, 0.004f, 0.012f), copper, new Vector3(0, 0, 90));
                    break;
                case NBPickupKind.Film:
                    NBProp.Box("Pack", root, new Vector3(0, 0.012f, 0), new Vector3(0.1f, 0.024f, 0.09f), filmMat, false);
                    NBProp.Box("Stripe", root, new Vector3(0, 0.025f, 0), new Vector3(0.1f, 0.002f, 0.02f), battMat, false);
                    break;
                case NBPickupKind.Bolts:
                    for (int b = 0; b < 3; b++) NBProp.Cyl("Bolt", root, new Vector3(b * 0.03f - 0.03f, 0.01f, 0), new Vector3(0.02f, 0.025f, 0.02f), copper, new Vector3(0, 0, 90));
                    break;
                case NBPickupKind.Fuse:
                    NBProp.Cyl("Glass", root, new Vector3(0, 0.012f, 0), new Vector3(0.022f, 0.032f, 0.022f), fuseMat, new Vector3(0, 0, 90));
                    NBProp.Cyl("CapA", root, new Vector3(0.032f, 0.012f, 0), new Vector3(0.024f, 0.006f, 0.024f), copper, new Vector3(0, 0, 90));
                    NBProp.Cyl("CapB", root, new Vector3(-0.032f, 0.012f, 0), new Vector3(0.024f, 0.006f, 0.024f), copper, new Vector3(0, 0, 90));
                    break;
            }
            var u = root.gameObject.AddComponent<NBUsable>();
            u.range = 1.8f;
            u.prompt = null;
            u.promptFunc = () => NBLoc.T(kind == NBPickupKind.Battery ? "sc_take_battery" : kind == NBPickupKind.Film ? "sc_take_film" : kind == NBPickupKind.Bolts ? "sc_take_bolts" : "sc_take_fuse");
            var go = root.gameObject;
            u.onUse = () => Take(kind, go);
            taken[spot] = go;
            return true;
        }

        void Take(NBPickupKind kind, GameObject go)
        {
            switch (kind)
            {
                case NBPickupKind.Battery: if (NBFlashlight.Instance != null) NBFlashlight.Instance.AddBattery(0.5f); break;
                case NBPickupKind.Film: if (NBPhotoCamera.Instance != null) NBPhotoCamera.Instance.AddFilm(2); break;
                case NBPickupKind.Fuse: if (NBFuseBox.Instance != null) NBFuseBox.Instance.AddFuse(); break;
                case NBPickupKind.Bolts: if (NBThrow.Instance != null) NBThrow.Instance.AddBolts(3); break;
            }
            NBStingers.Instance.Ui(NBStingers.Instance.lockClick, 0.5f);
            if (NBDirector.Instance != null) NBDirector.Instance.Note("pickup-" + kind);
            Destroy(go);
        }
    }
}
