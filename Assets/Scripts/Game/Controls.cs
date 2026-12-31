using DH.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace DH.Game
{
    /// <summary>Default controls from the build doc. Xbox and PlayStation pads both arrive as Gamepad.</summary>
    static class Controls
    {
        public static bool UsingPad { get; private set; }

        public static PlayerInput Read(Camera cam)
        {
            Vector2 move = Vector2.zero, stick = Vector2.zero;
            PlayerInput i = default;
            Keyboard k = Keyboard.current;
            if (k != null)
            {
                move = new Vector2(On(k.dKey) - On(k.aKey), On(k.wKey) - On(k.sKey));
                stick = new Vector2(On(k.rightArrowKey) - On(k.leftArrowKey), On(k.upArrowKey) - On(k.downArrowKey));
                i.Sprint = k.leftShiftKey.isPressed;
                i.Stance = k.leftCtrlKey.isPressed || k.qKey.isPressed;
                i.Shoot = k.spaceKey.isPressed;
                i.Pass = k.eKey.isPressed;
                i.Bounce = k.rKey.isPressed;
                i.Lob = k.fKey.isPressed;
                i.Screen = k.cKey.isPressed;
                if (k.anyKey.isPressed) UsingPad = false;
            }
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                Vector2 ls = g.leftStick.ReadValue(), rs = g.rightStick.ReadValue();
                if (ls.magnitude > 0.15f) { move = ls; UsingPad = true; }
                if (rs.magnitude > 0.15f) { stick = rs; UsingPad = true; }
                i.Sprint |= g.rightTrigger.ReadValue() > 0.3f;
                i.Stance |= g.leftTrigger.ReadValue() > 0.3f;
                i.Shoot |= g.buttonWest.isPressed;
                i.Pass |= g.buttonSouth.isPressed || g.rightShoulder.isPressed;   // one teammate in 2v2, so the icon pass is a pass
                i.Bounce |= g.buttonEast.isPressed;
                i.Lob |= g.buttonNorth.isPressed;
                i.Screen |= g.leftShoulder.isPressed;
                if (g.buttonWest.isPressed || g.buttonSouth.isPressed) UsingPad = true;
            }
            move = Vector2.ClampMagnitude(move, 1);
            Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized, r = Vector3.Cross(Vector3.up, f);
            Vector3 m = r * move.x + f * move.y, s = r * stick.x + f * stick.y;
            i.Move = new System.Numerics.Vector2(m.x, m.z);
            i.Stick = new System.Numerics.Vector2(stick.x, stick.y);
            i.StickWorld = new System.Numerics.Vector2(s.x, s.z);
            return i;
        }

        public static bool PausePressed => Hit(Keyboard.current?.escapeKey) || Hit(Gamepad.current?.startButton);
        public static bool CameraPressed => Hit(Keyboard.current?.vKey) || Hit(Gamepad.current?.rightStickButton);
        public static bool Confirm => Hit(Keyboard.current?.enterKey) || Hit(Gamepad.current?.buttonSouth);
        public static int MenuY => Step(Keyboard.current?.downArrowKey, Gamepad.current?.dpad.down) - Step(Keyboard.current?.upArrowKey, Gamepad.current?.dpad.up);
        public static int MenuX => Step(Keyboard.current?.rightArrowKey, Gamepad.current?.dpad.right) - Step(Keyboard.current?.leftArrowKey, Gamepad.current?.dpad.left);

        public static void Rumble(float low, float high) => Gamepad.current?.SetMotorSpeeds(low, high);

        static float On(ButtonControl b) => b.isPressed ? 1 : 0;
        static bool Hit(ButtonControl b) => b != null && b.wasPressedThisFrame;
        static int Step(ButtonControl a, ButtonControl b) => Hit(a) || Hit(b) ? 1 : 0;
    }
}
