// Just enough of the Input System package's shape to compile against. Never shipped.
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine.InputSystem.Controls
{
    public class ButtonControl { public bool isPressed, wasPressedThisFrame; public string displayName; public float ReadValue() => 0; }
    public class KeyControl : ButtonControl { public Key keyCode; }
    public class AnyKeyControl : ButtonControl { }
    public class StickControl { public Vector2 ReadValue() => default; }
    public class DpadControl { public ButtonControl up, down, left, right; }
}
namespace UnityEngine.InputSystem.LowLevel
{
    public enum GamepadButton { DpadUp, DpadDown, DpadLeft, DpadRight, North, East, South, West, LeftStick, RightStick, LeftShoulder, RightShoulder, Start, Select, LeftTrigger = 32, RightTrigger = 33 }
}
namespace UnityEngine.InputSystem.DualShock { public class DualShockGamepad : Gamepad { } }
namespace UnityEngine.InputSystem
{
    using Controls;
    using LowLevel;
    public enum Key { None, Space, Enter, Tab, A, C, D, E, F, H, P, Q, R, S, V, W, LeftShift, LeftArrow, RightArrow, UpArrow, DownArrow, Backspace }
    public class Keyboard
    {
        public static Keyboard current;
        public AnyKeyControl anyKey;
        public IReadOnlyList<KeyControl> allKeys;
        public KeyControl this[Key k] => null;
        public KeyControl enterKey, escapeKey, backspaceKey, upArrowKey, downArrowKey, leftArrowKey, rightArrowKey;
        public event System.Action<char> onTextInput { add { } remove { } }
    }
    public class Mouse
    {
        public static Mouse current;
        public StickControl position, delta, scroll;
        public ButtonControl leftButton;
    }
    public class Gamepad
    {
        public static Gamepad current;
        public StickControl leftStick, rightStick;
        public DpadControl dpad;
        public ButtonControl this[GamepadButton b] => null;
        public ButtonControl buttonSouth, buttonEast, leftShoulder, rightShoulder;
        public void SetMotorSpeeds(float low, float high) { }
    }
}

// Every other public name in those namespaces that a type of ours could clash with. Empty on purpose: a clash is a compile error in Unity.
namespace UnityEngine.InputSystem
{
    public class PlayerInput { } public class PlayerInputManager { } public class InputAction { } public class InputActionAsset { } public class InputActionMap { } public class InputActionReference { }
    public class InputBinding { } public class InputControl { } public class InputControlList { } public class InputControlPath { } public class InputControlScheme { } public class InputDevice { } public class InputSettings { }
    public class InputSystem { } public class InputValue { } public class Joystick { } public class Pen { } public class Pointer { } public class Sensor { } public class Touchscreen { } public class TrackedDevice { }
    public class Accelerometer { } public class Gyroscope { } public class CommonUsages { } public enum TouchPhase { } public enum PenButton { } public enum PlayerJoinBehavior { } public enum PlayerNotifications { }
    public enum InputActionPhase { } public enum InputActionType { } public enum InputActionChange { } public enum InputDeviceChange { }
}
namespace UnityEngine.InputSystem.Controls { public class AxisControl { } public class DeltaControl { } public class DoubleControl { } public class IntegerControl { } public class QuaternionControl { } public class TouchControl { } public class Vector2Control { } public class Vector3Control { } }
namespace UnityEngine.InputSystem.LowLevel { public class ActionEvent { } public class InputEvent { } public class InputState { } public class StateEvent { } public class TextEvent { } public enum MouseButton { } public class MouseState { } public class KeyboardState { } public class GamepadState { } public class TouchState { } }
