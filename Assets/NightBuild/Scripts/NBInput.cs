using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace NightBuild
{
    public enum NBKey { E, F, R, One, Two, Three, Four, Enter, Space, Shift, Tab, Escape, F3 }

    /// Small input wrapper that works with the new Input System and the old Input Manager.
    public static class NBInput
    {
        /// Skipping a scene is a deliberate HOLD of Enter (0.6 s), never Space (Space is jump only).
        static float skipHeld; static int skipFrame = -1; static bool skipFired;
        public static bool SkipHold()
        {
            if (skipFrame == Time.frameCount) return skipFired;
            skipFrame = Time.frameCount;
            if (Held(NBKey.Enter)) skipHeld += Time.unscaledDeltaTime; else skipHeld = 0f;
            skipFired = skipHeld >= 0.6f;
            return skipFired;
        }
        public static float SkipProgress => Mathf.Clamp01(skipHeld / 0.6f);
#if ENABLE_INPUT_SYSTEM
        static Key ToKey(NBKey k)
        {
            switch (k)
            {
                case NBKey.E: return Key.E;
                case NBKey.F: return Key.F;
                case NBKey.R: return Key.R;
                case NBKey.One: return Key.Digit1;
                case NBKey.Two: return Key.Digit2;
                case NBKey.Three: return Key.Digit3;
                case NBKey.Four: return Key.Digit4;
                case NBKey.Enter: return Key.Enter;
                case NBKey.Space: return Key.Space;
                case NBKey.Shift: return Key.LeftShift;
                case NBKey.Escape: return Key.Escape;
                case NBKey.F3: return Key.F3;
                default: return Key.Tab;
            }
        }
#else
        static KeyCode ToKeyCode(NBKey k)
        {
            switch (k)
            {
                case NBKey.E: return KeyCode.E;
                case NBKey.F: return KeyCode.F;
                case NBKey.R: return KeyCode.R;
                case NBKey.One: return KeyCode.Alpha1;
                case NBKey.Two: return KeyCode.Alpha2;
                case NBKey.Three: return KeyCode.Alpha3;
                case NBKey.Four: return KeyCode.Alpha4;
                case NBKey.Enter: return KeyCode.Return;
                case NBKey.Space: return KeyCode.Space;
                case NBKey.Shift: return KeyCode.LeftShift;
                case NBKey.Escape: return KeyCode.Escape;
                case NBKey.F3: return KeyCode.F3;
                default: return KeyCode.Tab;
            }
        }
#endif

        public static bool Pressed(NBKey k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return false;
            if (k == NBKey.One && kb.numpad1Key.wasPressedThisFrame) return true;
            if (k == NBKey.Two && kb.numpad2Key.wasPressedThisFrame) return true;
            if (k == NBKey.Three && kb.numpad3Key.wasPressedThisFrame) return true;
            if (k == NBKey.Four && kb.numpad4Key.wasPressedThisFrame) return true;
            return kb[ToKey(k)].wasPressedThisFrame;
#else
            return Input.GetKeyDown(ToKeyCode(k));
#endif
        }

        public static bool Held(NBKey k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb[ToKey(k)].isPressed;
#else
            return Input.GetKey(ToKeyCode(k));
#endif
        }

        /// The CCTV desk: digits 1-8 pick a camera (0-7), Left/Right step (-1 / +1). Returns -99 when nothing was pressed.
        public static int CctvKey()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return -99;
            Key[] d = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
            Key[] n = { Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8 };
            for (int i = 0; i < 8; i++) if (kb[d[i]].wasPressedThisFrame || kb[n[i]].wasPressedThisFrame) return i;
            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) return -1;
            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) return 1;
#else
            for (int i = 0; i < 8; i++) if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) return i;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) return -1;
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) return 1;
#endif
            return -99;
        }

        public static bool ClickPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        /// Hunt controls: Ctrl crouch, Space jump, Z/X lean, F torch.
        public static bool CrouchHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; return kb != null && (kb.leftCtrlKey.isPressed || kb.cKey.isPressed);
#else
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
#endif
        }
        public static bool JumpPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; return kb != null && kb.spaceKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Space);
#endif
        }
        public static float LeanAxis()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return 0f;
            return (kb.xKey.isPressed ? 1f : 0f) - (kb.zKey.isPressed ? 1f : 0f);
#else
            return (Input.GetKey(KeyCode.X) ? 1f : 0f) - (Input.GetKey(KeyCode.Z) ? 1f : 0f);
#endif
        }

        public static Vector2 Move()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return Vector2.zero;
            float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1 : 0) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1 : 0);
            float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1 : 0) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1 : 0);
            return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
#else
            return Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
#endif
        }

        /// Mouse movement this frame, in "legacy axis" units.
        public static Vector2 Look()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.delta.ReadValue() * 0.05f : Vector2.zero;
#else
            return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
#endif
        }
    }
}
