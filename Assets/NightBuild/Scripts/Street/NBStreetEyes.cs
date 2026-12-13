using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    /// The player's eyes. They dry out and blink on their own; B (or the right mouse button) blinks on purpose.
    /// While the eyelids are shut the robot is free to move. Drawn as two soft eyelids over the screen.
    public class NBStreetEyes : MonoBehaviour
    {
        public float dryTime = 9f;           // seconds of open eyes before a forced blink
        public float closeTime = 0.09f, shutTime = 0.12f, openTime = 0.16f;
        public bool allowManual = false;   // B/RMB off: RMB is the camera flash; real blinks come from the webcam (NBBlink)

        /// 0 open .. 1 fully shut
        public float Closed { get; private set; }
        /// True while the eyes are (mostly) closed: the robot may move now.
        public bool IsShut => Closed > 0.7f;
        /// 0 fresh .. 1 must blink
        public float Dryness => Mathf.Clamp01(openFor / Mathf.Max(0.5f, dryTime));
        public System.Action OnShut;         // fired once per blink, at the moment the lids meet
        public int BlinkCount { get; private set; }

        /// Scripted control: hold the eyes shut (e.g. the cut to black), or block blinking.
        public bool HoldShut { get; set; }
        public bool Suppress { get; set; }

        float openFor, phaseT = -1f, nextDry; bool webShut;
        Texture2D lid, black;

        void Awake()
        {
            nextDry = dryTime * Random.Range(0.8f, 1.15f);
            lid = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(y / 40f)); // soft lash edge at the bottom of the texture
                lid.SetPixel(0, y, new Color(0, 0, 0, a));
            }
            lid.Apply();
            black = new Texture2D(1, 1); black.SetPixel(0, 0, Color.black); black.Apply();
        }

        public void Blink() { if (phaseT < 0f && !Suppress) phaseT = 0f; }

        bool ManualPressed()
        {
            if (!allowManual) return false;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var ms = Mouse.current;
            return (kb != null && kb.bKey.wasPressedThisFrame) || (ms != null && ms.rightButton.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.B) || Input.GetMouseButtonDown(1);
#endif
        }

        void Update()
        {
            if (Time.timeScale <= 0f) return;
            float dt = Time.deltaTime;
            if (HoldShut) { Closed = Mathf.MoveTowards(Closed, 1f, dt / closeTime); openFor = 0f; return; }

            // webcam blink mode (same as the NII hunt): the player's real eyelids drive these
            if (NBHunt.BlinkMode && !Suppress)
            {
                bool shut = NBBlink.EyesClosed;
                if (shut && !webShut) { BlinkCount++; OnShut?.Invoke(); NBStreetGame.NotifyBlink(); }
                webShut = shut; phaseT = -1f; openFor = 0f;
                Closed = Mathf.MoveTowards(Closed, shut ? 1f : 0f, dt / (shut ? closeTime : openTime));
                return;
            }

            if (phaseT < 0f)
            {
                openFor += dt;
                if (!Suppress && (openFor >= nextDry || ManualPressed())) phaseT = 0f;
                Closed = Mathf.MoveTowards(Closed, 0f, dt / openTime);
                return;
            }

            float before = phaseT;
            phaseT += dt;
            float total = closeTime + shutTime + openTime;
            if (phaseT < closeTime) Closed = phaseT / closeTime;
            else if (phaseT < closeTime + shutTime)
            {
                Closed = 1f;
                if (before < closeTime) { BlinkCount++; OnShut?.Invoke(); }
            }
            else if (phaseT < total) Closed = 1f - (phaseT - closeTime - shutTime) / openTime;
            else
            {
                Closed = 0f; phaseT = -1f; openFor = 0f;
                nextDry = dryTime * Random.Range(0.75f, 1.2f);
            }
        }

        void OnGUI()
        {
            if (lid == null) return;
            float w = Screen.width, h = Screen.height;
            GUI.depth = -50;
            // dry eyes: the edges creep in a little before a forced blink
            float creep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, Dryness)) * 0.06f;
            float c = Mathf.Max(Closed, creep);
            if (c <= 0.001f) return;
            float half = h * 0.5f;
            float lidH = half * c * 1.25f + 2f;
            // top lid: texture fades out at its bottom edge
            GUI.DrawTexture(new Rect(0, -(half * 1.25f - lidH), w, half * 1.25f), lid, ScaleMode.StretchToFill, true, 0, Color.white, 0, 0);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(180f, new Vector2(w * 0.5f, h * 0.5f));
            GUI.DrawTexture(new Rect(0, 0 - (half * 1.25f - lidH), w, half * 1.25f), lid, ScaleMode.StretchToFill, true, 0, Color.white, 0, 0);
            GUI.matrix = m;
            if (Closed > 0.98f) GUI.DrawTexture(new Rect(0, 0, w, h), black);
        }
    }
}
