using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// Adds the scare director, player actions and new props to the scene at runtime,
    /// so nothing in the scene builder has to change. Every piece also works if placed by hand.
    public static class NBScareBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var night = NBNightManager.Instance;
            if (night == null) return;
            var go = night.gameObject;
            Add<NBInteraction>(go);
            Add<NBStingers>(go);
            Add<NBFlashlight>(go);
            Add<NBPhotoCamera>(go);
            if (!NBStorySimple.On) Add<NBBreath>(go);
            if (!NBStorySimple.On) Add<NBHiding>(go);
            Add<NBFuseBox>(go);
            if (!NBStorySimple.On) Add<NBDoor>(go);
            if (!NBStorySimple.On) Add<NBNotes>(go);
            if (!NBStorySimple.On) Add<NBPickups>(go);
            Add<NBRobotAnims>(go);
            if (!NBStorySimple.On) Add<NBChase>(go);
            if (!NBStorySimple.On) Add<NBExtraScares>(go);
            if (!NBStorySimple.On) Add<NBThrow>(go);
            // Add<NBBarricade>(go);   // the UNIT-6 crate: removed, the film's room is sparse
            if (!NBStorySimple.On) Add<NBRadio>(go);
            if (!NBStorySimple.On) Add<NBEStop>(go);
            if (!NBStorySimple.On) Add<NBStraps>(go);
            if (!NBStorySimple.On) Add<NBPhoneCall>(go);
            if (!NBStorySimple.On) Add<NBUnit6>(go);
            if (!NBStorySimple.On) Add<NBEpilogue>(go);
            Add<NBMoments>(go);
            Add<NBDirector>(go);
            Add<NBThoughts>(go);
            Add<NBActionsUI>(go);
        }

        static T Add<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }
    }

    /// Room facts shared by the new systems (matches NBSceneBuilder: x -2.5..2.5, z -3..3).
    public static class NBRoom
    {
        public const float MinX = -2.15f, MaxX = 2.15f, MinZ = -2.6f, MaxZ = 2.2f;
        public static readonly Vector3 DeskFront = new Vector3(0.6f, 0f, 1.85f);
        public static readonly Vector3 UnderDesk = new Vector3(-0.7f, 0f, 2.5f); // centre of the desk model's knee space (x 0.11..1.09)
        public static readonly Vector3 FuseBox = new Vector3(2.44f, 1.45f, 0.95f);
        public static readonly Vector3 DoorCenter = new Vector3(2.48f, 0f, -1.95f);
        public static readonly Vector3 Outside = new Vector3(4.2f, 0f, -1.95f);
        public static Vector3 Clamp(Vector3 p)
        {
            return new Vector3(Mathf.Clamp(p.x, MinX, MaxX), p.y, Mathf.Clamp(p.z, MinZ, MaxZ));
        }
    }

    /// Extra keys for the new actions (works with both input backends).
    public enum NBAct { Interact, Flashlight, Hide, Breath, Photo, DebugNext, Throw }

    public static class NBInputX
    {
        public static bool Pressed(NBAct a)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var m = Mouse.current;
            switch (a)
            {
                case NBAct.Interact: return kb != null && kb.eKey.wasPressedThisFrame;
                case NBAct.Flashlight: return kb != null && (kb.fKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame);
                case NBAct.Hide: return kb != null && (kb.cKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame);
                case NBAct.Breath: return kb != null && kb.spaceKey.wasPressedThisFrame;
                case NBAct.Photo: return m != null && m.rightButton.wasPressedThisFrame;
                case NBAct.DebugNext: return kb != null && kb.f9Key.wasPressedThisFrame;
                case NBAct.Throw: return kb != null && kb.gKey.wasPressedThisFrame;
            }
            return false;
#else
            switch (a)
            {
                case NBAct.Interact: return Input.GetKeyDown(KeyCode.E);
                case NBAct.Flashlight: return Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Q);
                case NBAct.Hide: return Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.LeftControl);
                case NBAct.Breath: return Input.GetKeyDown(KeyCode.Space);
                case NBAct.Photo: return Input.GetMouseButtonDown(1);
                case NBAct.DebugNext: return Input.GetKeyDown(KeyCode.F9);
                case NBAct.Throw: return Input.GetKeyDown(KeyCode.G);
            }
            return false;
#endif
        }

        public static bool Held(NBAct a)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var m = Mouse.current;
            switch (a)
            {
                case NBAct.Interact: return kb != null && kb.eKey.isPressed;
                case NBAct.Breath: return kb != null && kb.spaceKey.isPressed;
                case NBAct.Photo: return m != null && m.rightButton.isPressed;
            }
            return false;
#else
            switch (a)
            {
                case NBAct.Interact: return Input.GetKey(KeyCode.E);
                case NBAct.Breath: return Input.GetKey(KeyCode.Space);
                case NBAct.Photo: return Input.GetMouseButton(1);
            }
            return false;
#endif
        }

        /// F5..F8, F10..F12 for testing set pieces (editor and development builds only).
        public static int DebugKey()
        {
            if (!Debug.isDebugBuild && !Application.isEditor) return -1;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return -1;
            if (kb.f5Key.wasPressedThisFrame) return 5;
            if (kb.f6Key.wasPressedThisFrame) return 6;
            if (kb.f7Key.wasPressedThisFrame) return 7;
            if (kb.f8Key.wasPressedThisFrame) return 8;
            if (kb.f10Key.wasPressedThisFrame) return 10;
            if (kb.f11Key.wasPressedThisFrame) return 11;
            if (kb.f12Key.wasPressedThisFrame) return 12;
#else
            if (Input.GetKeyDown(KeyCode.F5)) return 5;
            if (Input.GetKeyDown(KeyCode.F6)) return 6;
            if (Input.GetKeyDown(KeyCode.F7)) return 7;
            if (Input.GetKeyDown(KeyCode.F8)) return 8;
            if (Input.GetKeyDown(KeyCode.F10)) return 10;
            if (Input.GetKeyDown(KeyCode.F11)) return 11;
            if (Input.GetKeyDown(KeyCode.F12)) return 12;
#endif
            return -1;
        }
    }

    /// Small helpers to build props out of primitives at runtime.
    public static class NBProp
    {
        public static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material m, bool collider = true)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            if (!collider) Object.Destroy(g.GetComponent<Collider>());
            return g;
        }

        public static GameObject Cyl(string name, Transform parent, Vector3 pos, Vector3 size, Material m, Vector3 euler = default(Vector3))
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            Object.Destroy(g.GetComponent<Collider>());
            return g;
        }

        public static Light PointLight(Transform parent, Vector3 pos, Color c, float intensity, float range)
        {
            var g = new GameObject("Light");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        /// A world-space text label (sticky notes, door sign...).
        public static TextMesh Label(Transform parent, Vector3 pos, Quaternion rot, string text, float size, Color c)
        {
            var g = new GameObject("Label");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = rot;
            var t = g.AddComponent<TextMesh>();
            t.text = text; t.characterSize = size; t.fontSize = 48; t.anchor = TextAnchor.MiddleCenter; t.color = c;
            return t;
        }
    }

    /// Anything the player can use with [E] (fuse box, door, notes, pickups).
    public class NBUsable : MonoBehaviour
    {
        public string prompt = "USE";
        public float range = 1.5f;
        public float holdSeconds;               // 0 = instant
        public System.Func<bool> canUse;
        public System.Func<string> promptFunc;
        public System.Action onUse;
        public string Prompt => promptFunc != null ? promptFunc() : prompt;
        public bool CanUse => isActiveAndEnabled && (canUse == null || canUse());

        public static readonly List<NBUsable> All = new List<NBUsable>();
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }
    }

    /// Finds the usable you're looking at and handles [E] (tap or hold).
    public class NBInteraction : MonoBehaviour
    {
        public static NBInteraction Instance { get; private set; }
        public NBUsable Target { get; private set; }
        public float HoldProgress { get; private set; }
        NBNightManager night;

        void Awake() { Instance = this; }
        void Start() { night = NBNightManager.Instance; }

        void Update()
        {
            Target = null;
            if (night == null || night.player == null || night.player.cam == null) return;
            if (!night.Running || night.TerminalOpen || night.CanUseLaptop() || NBNotes.Reading) { HoldProgress = 0f; return; }
            var cam = night.player.cam.transform;
            float best = 0f;
            foreach (var u in NBUsable.All)
            {
                if (!u.CanUse) continue;
                Vector3 d = u.transform.position - cam.position;
                float dist = d.magnitude;
                if (dist > u.range) continue;
                float dot = Vector3.Dot(cam.forward, d / Mathf.Max(0.001f, dist));
                if (dot < 0.82f) continue;
                float score = dot - dist * 0.1f;
                if (score > best) { best = score; Target = u; }
            }
            if (Target == null) { HoldProgress = 0f; return; }
            if (Target.holdSeconds <= 0f)
            {
                if (NBInputX.Pressed(NBAct.Interact)) { Target.onUse?.Invoke(); }
            }
            else if (NBInputX.Held(NBAct.Interact))
            {
                HoldProgress += Time.deltaTime / Target.holdSeconds;
                if (HoldProgress >= 1f) { HoldProgress = 0f; Target.onUse?.Invoke(); }
            }
            else HoldProgress = Mathf.MoveTowards(HoldProgress, 0f, Time.deltaTime * 2f);
        }
    }
}
