using System;
using DH.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;
using PlayerInput = DH.Sim.PlayerInput;   // the Input System has a type of the same name

namespace DH.Game
{
    enum Do { Up, Left, Down, Right, StickUp, StickLeft, StickDown, StickRight, Sprint, Stance, Shoot, Pass, Bounce, Lob, Screen, Icon, Box, Camera, Pause }

    /// <summary>
    /// Reads the keyboard and any Xbox or PlayStation pad through a remappable table. Defaults are the build doc's.
    /// The two sticks always move and dribble; every other control can be changed, and the choice is kept between runs.
    /// </summary>
    static class Controls
    {
        public const int Count = 19, FirstOnPad = (int)Do.Sprint;
        const GamepadButton None = (GamepadButton)(-1);

        public static readonly string[] Names =
        {
            "Move up", "Move left", "Move down", "Move right", "Up: layup, rebound, hands up", "Stick left", "Down: step back, stay low, box out", "Stick right",
            "Sprint", "Post up, stay low, box out", "Shoot, steal", "Pass, switch player", "Bounce pass, take charge", "Lob, block",
            "Call for a screen", "Icon pass (hold)", "Box score (hold)", "Change camera", "Pause"
        };
        static readonly Key[] DefaultKeys =
        {
            Key.W, Key.A, Key.S, Key.D, Key.UpArrow, Key.LeftArrow, Key.DownArrow, Key.RightArrow,
            Key.LeftShift, Key.Q, Key.Space, Key.E, Key.R, Key.F, Key.C, Key.Tab, Key.Backspace, Key.V, Key.P
        };
        static readonly GamepadButton[] DefaultPad =
        {
            None, None, None, None, None, None, None, None,
            GamepadButton.RightTrigger, GamepadButton.LeftTrigger, GamepadButton.West, GamepadButton.South, GamepadButton.East, GamepadButton.North,
            GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.Select, GamepadButton.RightStick, GamepadButton.Start
        };
        static Key[] keys = (Key[])DefaultKeys.Clone();
        static GamepadButton[] pad = (GamepadButton[])DefaultPad.Clone();

        public static bool UsingPad { get; private set; }

        // ------------------------------------------------------------ playing

        public static PlayerInput Read(Camera cam)
        {
            Vector2 move = new Vector2(Key01(Do.Right) - Key01(Do.Left), Key01(Do.Up) - Key01(Do.Down));
            Vector2 stick = new Vector2(Key01(Do.StickRight) - Key01(Do.StickLeft), Key01(Do.StickUp) - Key01(Do.StickDown));
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                Vector2 ls = g.leftStick.ReadValue(), rs = g.rightStick.ReadValue();
                if (ls.magnitude > 0.15f) move = ls;
                if (rs.magnitude > 0.15f) stick = rs;
                else if (Free(GamepadButton.DpadUp) && g.dpad.up.isPressed) stick = Vector2.up;
                else if (Free(GamepadButton.DpadDown) && g.dpad.down.isPressed) stick = Vector2.down;
            }
            move = Vector2.ClampMagnitude(move, 1);
            Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized, r = Vector3.Cross(Vector3.up, f);
            Vector3 m = r * move.x + f * move.y, s = r * stick.x + f * stick.y;
            return new PlayerInput
            {
                Move = new System.Numerics.Vector2(m.x, m.z),
                Stick = new System.Numerics.Vector2(stick.x, stick.y),
                StickWorld = new System.Numerics.Vector2(s.x, s.z),
                Sprint = Held(Do.Sprint), Stance = Held(Do.Stance), Shoot = Held(Do.Shoot), Pass = Held(Do.Pass),
                Bounce = Held(Do.Bounce), Lob = Held(Do.Lob), Screen = Held(Do.Screen), Icon = Held(Do.Icon)
            };
        }

        /// <summary>The D-pad doubles as the right stick, unless the person gave that button another job.</summary>
        static bool Free(GamepadButton b) => Array.IndexOf(pad, b) < 0;

        /// <summary>Call once a frame, so on-screen button names follow whatever the person last touched.</summary>
        public static void Watch()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) UsingPad = false;
            Gamepad g = Gamepad.current;
            if (g == null) { UsingPad = false; return; }
            if (g.leftStick.ReadValue().magnitude > 0.3f || g.rightStick.ReadValue().magnitude > 0.3f || AnyPad() != None) UsingPad = true;
        }

        public static bool Held(Do a)
        {
            ButtonControl b = PadOf(a);
            return Key01(a) > 0 || b != null && b.ReadValue() > 0.3f;
        }

        static float Key01(Do a) => Keyboard.current != null && Keyboard.current[keys[(int)a]].isPressed ? 1 : 0;
        static ButtonControl PadOf(Do a) => Gamepad.current == null || pad[(int)a] == None ? null : Gamepad.current[pad[(int)a]];
        static bool Hit(ButtonControl b) => b != null && b.wasPressedThisFrame;
        static bool Hit(Do a) => Hit(Keyboard.current?[keys[(int)a]]) || Hit(PadOf(a));

        /// <summary>Escape always works, so nobody can remap themselves out of the menu.</summary>
        public static bool PausePressed => Hit(Do.Pause) || Hit(Keyboard.current?.escapeKey);
        public static bool CameraPressed => Hit(Do.Camera);
        public static void Rumble(float low, float high) => Gamepad.current?.SetMotorSpeeds(low, high);

        // ------------------------------------------------------------ menus, which are not remappable

        static Vector2Int navWas;
        static float navNext;

        public static bool Confirm => Hit(Keyboard.current?.enterKey) || Hit(Gamepad.current?.buttonSouth);
        public static bool Back => Hit(Keyboard.current?.escapeKey) || Hit(Gamepad.current?.buttonEast);
        public static int TabStep => (Hit(Gamepad.current?.rightShoulder) ? 1 : 0) - (Hit(Gamepad.current?.leftShoulder) ? 1 : 0);

        // ------------------------------------------------------------ the replay camera

        /// <summary>How far to turn the free camera this frame, in radians: drag with the mouse, or the right stick.</summary>
        public static Vector2 Look(bool overPanel)
        {
            Vector2 v = Vector2.zero;
            Mouse m = Mouse.current;
            if (m != null && m.leftButton.wasPressedThisFrame) dragging = !overPanel;
            if (m != null && dragging && m.leftButton.isPressed) { Vector2 d = m.delta.ReadValue(); v += new Vector2(-d.x, -d.y) * 0.006f; }
            if (Gamepad.current != null) { Vector2 s = Gamepad.current.rightStick.ReadValue(); v += new Vector2(-s.x * 2, -s.y * 1.5f) * Time.deltaTime; }
            return v;
        }

        static bool dragging;

        public static Vector2 Push()
        {
            Keyboard k = Keyboard.current;
            return k == null ? Vector2.zero : new Vector2(On(k[Key.D]) - On(k[Key.A]), On(k[Key.W]) - On(k[Key.S]));
        }

        public static float Zoom(float dt)
        {
            float z = Mouse.current != null ? -Mathf.Clamp(Mouse.current.scroll.ReadValue().y, -1, 1) * 0.12f : 0;
            Gamepad g = Gamepad.current;
            return g == null ? z : z + (g[GamepadButton.LeftTrigger].ReadValue() - g[GamepadButton.RightTrigger].ReadValue()) * dt * 1.5f;
        }

        public static bool HidePressed => Hit(Keyboard.current?[Key.H]) || Hit(Gamepad.current?[GamepadButton.North]);

        /// <summary>One step in a direction, repeating while it is held. Down is positive.</summary>
        public static Vector2Int Nav()
        {
            Vector2 v = Vector2.zero;
            Keyboard k = Keyboard.current;
            if (k != null) v = new Vector2(On(k.rightArrowKey) - On(k.leftArrowKey), On(k.downArrowKey) - On(k.upArrowKey));
            Gamepad g = Gamepad.current;
            if (g != null)
            {
                Vector2 ls = g.leftStick.ReadValue();
                v += new Vector2(On(g.dpad.right) - On(g.dpad.left), On(g.dpad.down) - On(g.dpad.up));
                if (ls.magnitude > 0.6f) v += new Vector2(ls.x, -ls.y);
            }
            Vector2Int n = Vector2Int.zero;
            if (v.magnitude > 0.5f) n = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2Int(v.x > 0 ? 1 : -1, 0) : new Vector2Int(0, v.y > 0 ? 1 : -1);
            bool fresh = n != navWas;
            navWas = n;
            if (n == Vector2Int.zero || !fresh && Time.unscaledTime < navNext) return Vector2Int.zero;
            navNext = Time.unscaledTime + (fresh ? 0.35f : 0.06f);
            return n;
        }

        static float On(ButtonControl b) => b.isPressed ? 1 : 0;

        // ------------------------------------------------------------ remapping

        /// <summary>Takes the next key or button pressed. A control already using it swaps over, so nothing is ever left unbound.</summary>
        public static bool Listen(Do a, bool onPad)
        {
            if (onPad)
            {
                GamepadButton b = AnyPad();
                if (b == None) return false;
                Swap(pad, a, b);
            }
            else
            {
                if (Keyboard.current == null) return false;
                Key key = Key.None;
                foreach (KeyControl c in Keyboard.current.allKeys) if (c != null && c.wasPressedThisFrame) { key = c.keyCode; break; }
                if (key == Key.None) return false;
                Swap(keys, a, key);
            }
            Save();
            return true;
        }

        static void Swap<T>(T[] map, Do a, T value)
        {
            int other = Array.IndexOf(map, value);
            if (other >= 0) map[other] = map[(int)a];
            map[(int)a] = value;
        }

        static GamepadButton AnyPad()
        {
            if (Gamepad.current != null)
                foreach (GamepadButton b in Buttons) if (Gamepad.current[b].wasPressedThisFrame) return b;
            return None;
        }

        static readonly GamepadButton[] Buttons =
        {
            GamepadButton.South, GamepadButton.East, GamepadButton.West, GamepadButton.North, GamepadButton.LeftShoulder, GamepadButton.RightShoulder,
            GamepadButton.LeftTrigger, GamepadButton.RightTrigger, GamepadButton.Select, GamepadButton.Start, GamepadButton.LeftStick, GamepadButton.RightStick,
            GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight
        };
        static readonly string[] Xbox = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "View", "Menu", "L3", "R3", "Up", "Down", "Left", "Right" };
        static readonly string[] Sony = { "Cross", "Circle", "Square", "Triangle", "L1", "R1", "L2", "R2", "Create", "Options", "L3", "R3", "Up", "Down", "Left", "Right" };

        public static bool IsSony => Gamepad.current is DualShockGamepad;
        public static string PadName(Do a) => pad[(int)a] == None ? "" : (IsSony ? Sony : Xbox)[Array.IndexOf(Buttons, pad[(int)a])];
        /// <summary>What to call a control on the device in the person's hands.</summary>
        public static string Label(Do a) => UsingPad && pad[(int)a] != None ? PadName(a) : KeyName(a);

        public static string JumpLabel => UsingPad ? Free(GamepadButton.DpadUp) ? "D-pad up" : "RS up" : KeyName(Do.StickUp);
        public static string LowLabel => UsingPad ? PadName(Do.Stance) : KeyName(Do.StickDown);

        /// <summary>Swap the words in braces for the keys or buttons on the controller in use.</summary>
        public static string Fill(string text)
        {
            text = text.Replace("{move}", UsingPad ? "LS" : KeyName(Do.Up) + KeyName(Do.Left) + KeyName(Do.Down) + KeyName(Do.Right))
                .Replace("{moves}", UsingPad ? "RS" : KeyName(Do.StickLeft) + ", " + KeyName(Do.StickDown) + " and " + KeyName(Do.StickRight))
                .Replace("{jump}", JumpLabel).Replace("{low}", LowLabel)
                .Replace("{up}", UsingPad ? "RS up" : KeyName(Do.StickUp));
            foreach (Do a in new[] { Do.Sprint, Do.Stance, Do.Shoot, Do.Pass, Do.Bounce, Do.Lob }) text = text.Replace("{" + a.ToString().ToLowerInvariant() + "}", Label(a));
            return text;
        }

        public static string KeyName(Do a)
        {
            Key k = keys[(int)a];
            switch (k)
            {
                case Key.UpArrow: return "Up"; case Key.DownArrow: return "Down"; case Key.LeftArrow: return "Left"; case Key.RightArrow: return "Right";
                case Key.LeftShift: return "Shift"; case Key.Backspace: return "Bksp"; case Key.Space: return "Space"; case Key.Tab: return "Tab";
            }
            string shown = Keyboard.current?[k].displayName;   // follows the person's keyboard layout
            return string.IsNullOrEmpty(shown) ? k.ToString() : shown;
        }

        public static void Reset()
        {
            keys = (Key[])DefaultKeys.Clone();
            pad = (GamepadButton[])DefaultPad.Clone();
            Save();
        }

        static void Save()
        {
            PlayerPrefs.SetString("keys", string.Join(",", Array.ConvertAll(keys, k => (int)k)));
            PlayerPrefs.SetString("pad", string.Join(",", Array.ConvertAll(pad, b => (int)b)));
            PlayerPrefs.Save();
        }

        public static void Load()
        {
            int[] k = Saved("keys"), p = Saved("pad");
            // Take a saved table only when it is whole: every entry known, and nothing used twice.
            if (k != null && Array.TrueForAll(k, x => x > 0 && Enum.IsDefined(typeof(Key), x)) && Unique(k, 0)) keys = Array.ConvertAll(k, x => (Key)x);
            if (p != null && Unique(p, FirstOnPad))
            {
                bool ok = true;
                for (int i = 0; i < Count; i++) ok &= i < FirstOnPad ? p[i] == -1 : Array.IndexOf(Buttons, (GamepadButton)p[i]) >= 0;
                if (ok) pad = Array.ConvertAll(p, x => (GamepadButton)x);
            }
        }

        static int[] Saved(string name)
        {
            string[] s = PlayerPrefs.GetString(name, "").Split(',');
            int[] o = new int[Count];
            if (s.Length != Count) return null;
            for (int i = 0; i < Count; i++) if (!int.TryParse(s[i], out o[i])) return null;
            return o;
        }

        static bool Unique(int[] v, int from)
        {
            for (int i = from; i < v.Length; i++) if (Array.IndexOf(v, v[i], i + 1) >= 0) return false;
            return true;
        }
    }
}
