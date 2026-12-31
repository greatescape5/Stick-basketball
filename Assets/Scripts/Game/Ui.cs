using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DH.Game
{
    /// <summary>
    /// Placeholder menu widgets that work with a mouse, a keyboard or a pad. Drawing goes through OnGUI; input is read from the
    /// Input System in Update, because OnGUI gets no mouse or key events when only the Input System is active.
    /// Coordinates are a 1080-line screen, whatever the window size.
    /// </summary>
    sealed class Ui
    {
        public static readonly Color Panel = new Color(0.08f, 0.1f, 0.105f, 0.93f), Accent = new Color(0.85f, 0.95f, 0.24f), Dim = new Color(0.66f, 0.69f, 0.7f);
        static readonly Color Ink = new Color(0.08f, 0.1f, 0.1f), Row = new Color(1, 1, 1, 0.07f), Lit = new Color(1, 1, 1, 0.2f);

        readonly List<Rect> spots = new List<Rect>();
        GUIStyle style;
        Vector2 mouse, mouseWas;
        Vector2Int nav;
        bool confirm, click, down, moved;
        int focus, drag = -1, n;

        public float Width { get; private set; }
        public bool Dragging => drag >= 0;
        public Vector2 Pointer => mouse;
        /// <summary>Set by a screen whose panel shares the mouse with something behind it.</summary>
        public bool Over;

        /// <summary>Put the highlight on the first thing drawn, or on a given one.</summary>
        public void Focus(int i = 0) { focus = i; drag = -1; Clear(); }
        void Clear() { confirm = click = false; nav = Vector2Int.zero; }

        /// <summary>Call from Update while a menu is showing.</summary>
        public void Poll()
        {
            confirm |= Controls.Confirm;
            Vector2Int step = Controls.Nav();
            if (step != Vector2Int.zero) nav = step;
            Mouse m = Mouse.current;
            if (m == null) return;
            Vector2 p = m.position.ReadValue();
            float k = Screen.height / 1080f;
            mouse = new Vector2(p.x / k, (Screen.height - p.y) / k);
            moved |= (mouse - mouseWas).sqrMagnitude > 4;
            click |= m.leftButton.wasPressedThisFrame;
            down = m.leftButton.isPressed;
            if (!down) drag = -1;
        }

        public void Begin()
        {
            if (style == null) style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            float k = Screen.height / 1080f;
            Width = Screen.width / k;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1));
            n = 0;
            spots.Clear();
        }

        /// <summary>Whatever no widget used moves the highlight to the nearest one in that direction.</summary>
        public void End()
        {
            if (nav != Vector2Int.zero && focus < spots.Count)
            {
                Rect a = spots[focus];
                int best = -1;
                float least = float.MaxValue;
                for (int i = 0; i < spots.Count; i++)
                {
                    Rect b = spots[i];
                    Vector2 d = b.center - a.center;
                    float along = d.x * nav.x + d.y * nav.y;
                    if (i == focus || along < 4) continue;
                    float across = nav.x != 0 ? Mathf.Max(0, Mathf.Max(b.yMin - a.yMax, a.yMin - b.yMax)) : Mathf.Max(0, Mathf.Max(b.xMin - a.xMax, a.xMin - b.xMax));
                    float cost = along + across * 3 + Mathf.Abs(nav.x != 0 ? d.y : d.x) * 0.1f;
                    if (cost < least) { least = cost; best = i; }
                }
                if (best >= 0) focus = best;
            }
            if (moved) mouseWas = mouse;
            moved = false;
            Clear();
        }

        // ------------------------------------------------------------ drawing

        public void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        /// <summary>One line of text, made smaller when it would not fit.</summary>
        public void Text(Rect r, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleLeft)
        {
            style.fontSize = size; style.alignment = a; style.normal.textColor = c;
            float w = style.CalcSize(new GUIContent(s)).x;
            if (w > r.width) style.fontSize = Mathf.Max(12, (int)(size * r.width / w));
            GUI.Label(r, s, style);
        }

        // ------------------------------------------------------------ widgets

        /// <summary>Registers a spot the highlight can land on. True when it is the highlighted one.</summary>
        bool Spot(Rect r)
        {
            spots.Add(r);
            if (moved && drag < 0 && r.Contains(mouse)) focus = n;
            return n++ == focus;
        }

        bool Clicked(Rect r) => click && r.Contains(mouse);

        public bool Button(Rect r, string s, bool main = false, int size = 30, string small = null)
        {
            bool on = Spot(r);
            Fill(r, main ? Accent : on ? Lit : Row);
            if (on) Edge(r, main ? Color.white : Accent);
            Color ink = main ? Ink : Color.white;
            if (small == null) Text(new Rect(r.x + 10, r.y, r.width - 20, r.height), s, size, ink, TextAnchor.MiddleCenter);
            else
            {
                Text(new Rect(r.x + 18, r.y + 4, r.width - 30, r.height * 0.55f), s, size, ink);
                Text(new Rect(r.x + 18, r.y + r.height * 0.52f, r.width - 30, r.height * 0.4f), small, size - 7, main ? Ink : Dim);
            }
            if (!(on && confirm) && !Clicked(r)) return false;
            Clear();
            return true;
        }

        /// <summary>A row that left and right change. Returns -1, 0 or 1.</summary>
        public int Stepper(Rect r, string name, string value, float label = 0.36f, int size = 28)
        {
            bool on = Spot(r);
            Fill(r, on ? Lit : Row);
            if (on) Edge(r, Accent);
            Text(new Rect(r.x + 16, r.y, r.width * label - 20, r.height), name, size, Dim);
            Rect a = new Rect(r.x + r.width * label, r.y, r.height, r.height), b = new Rect(r.xMax - r.height, r.y, r.height, r.height);
            Text(a, "<", size, Accent, TextAnchor.MiddleCenter);
            Text(b, ">", size, Accent, TextAnchor.MiddleCenter);
            if (value != null) Text(new Rect(a.xMax, r.y, b.x - a.xMax, r.height), value, size, Color.white, TextAnchor.MiddleCenter);
            int step = Clicked(a) ? -1 : Clicked(b) ? 1 : on ? nav.x : 0;
            if (step != 0) Clear();
            return step;
        }

        public float Slider(Rect r, string name, string value, float v, float lo, float hi, float step, float label = 0.36f)
        {
            int me = n;
            bool on = Spot(r);
            Fill(r, on ? Lit : Row);
            if (on) Edge(r, Accent);
            Text(new Rect(r.x + 16, r.y, r.width * label - 20, r.height), name, 26, Dim);
            Text(new Rect(r.xMax - 104, r.y, 92, r.height), value, 26, Color.white, TextAnchor.MiddleRight);
            Rect bar = new Rect(r.x + r.width * label, r.center.y - 5, r.width * (1 - label) - 124, 10);
            if (Clicked(new Rect(bar.x - 10, r.y, bar.width + 20, r.height))) { drag = me; Clear(); }
            if (drag == me && down) v = lo + Mathf.Round(Mathf.Clamp01((mouse.x - bar.x) / bar.width) * (hi - lo) / step) * step;
            else if (on && nav.x != 0) { v += nav.x * step; Clear(); }
            v = Mathf.Clamp(v, lo, hi);
            float t = Mathf.InverseLerp(lo, hi, v);
            Fill(bar, new Color(1, 1, 1, 0.2f));
            Fill(new Rect(bar.x, bar.y, bar.width * t, bar.height), Accent);
            Fill(new Rect(bar.x + bar.width * t - 6, bar.y - 8, 12, 26), Color.white);
            return v;
        }

        public bool Swatch(Rect r, Color c, bool chosen)
        {
            bool on = Spot(r);
            Fill(r, chosen ? Color.white : on ? Accent : new Color(1, 1, 1, 0.15f));
            Fill(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), c);
            if (chosen && on) Fill(new Rect(r.x, r.yMax + 3, r.width, 4), Accent);
            if (!(on && confirm) && !Clicked(r)) return false;
            Clear();
            return true;
        }

        void Edge(Rect r, Color c)
        {
            Fill(new Rect(r.x, r.y, r.width, 3), c); Fill(new Rect(r.x, r.yMax - 3, r.width, 3), c);
            Fill(new Rect(r.x, r.y, 3, r.height), c); Fill(new Rect(r.xMax - 3, r.y, 3, r.height), c);
        }
    }
}
