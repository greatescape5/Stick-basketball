// Just enough of the Input System package's shape to compile against. Never shipped.
using UnityEngine;
namespace UnityEngine.InputSystem.Controls
{
    public class ButtonControl { public bool isPressed, wasPressedThisFrame; public float ReadValue() => 0; }
    public class KeyControl : ButtonControl { }
    public class AnyKeyControl : ButtonControl { }
    public class StickControl { public Vector2 ReadValue() => default; }
    public class DpadControl { public ButtonControl up, down, left, right; }
}
namespace UnityEngine.InputSystem
{
    using Controls;
    public class Keyboard
    {
        public static Keyboard current;
        public AnyKeyControl anyKey;
        public KeyControl wKey, aKey, sKey, dKey, qKey, eKey, rKey, fKey, cKey, vKey, spaceKey, enterKey, escapeKey, leftShiftKey, leftCtrlKey, upArrowKey, downArrowKey, leftArrowKey, rightArrowKey;
    }
    public class Gamepad
    {
        public static Gamepad current;
        public StickControl leftStick, rightStick;
        public DpadControl dpad;
        public ButtonControl buttonWest, buttonSouth, buttonEast, buttonNorth, leftShoulder, rightShoulder, leftTrigger, rightTrigger, startButton, selectButton, rightStickButton;
        public void SetMotorSpeeds(float low, float high) { }
    }
}
