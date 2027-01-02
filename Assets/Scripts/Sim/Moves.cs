using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace DH.Sim
{
    /// <summary>
    /// What a key pose is made of. Distances are shares of the player's height, so one move fits every build. Out is toward the side the ball
    /// starts on, so one move works for both hands.
    /// </summary>
    public static class Ch
    {
        public const int BallFwd = 0, BallOut = 1, BallUp = 2, Crouch = 3, Lean = 4, Tilt = 5, Turn = 6, NearFwd = 7, NearOut = 8, NearUp = 9,
            FarFwd = 10, FarOut = 11, FarUp = 12, ArmFwd = 13, ArmOut = 14, ArmUp = 15, Both = 16, Count = 17;

        public static readonly string[] Names =
        {
            "Ball forward", "Ball out to the side", "Ball height", "Knee bend", "Lean forward", "Lean to the ball side", "Turn shoulders to the ball",
            "Ball-side foot forward", "Ball-side foot out", "Ball-side foot lift", "Other foot forward", "Other foot out", "Other foot lift",
            "Free hand forward", "Free hand out", "Free hand height", "Both hands on the ball"
        };
        public static readonly float[] Min = { -0.45f, -0.45f, 0, 0, -30, -35, -60, -0.45f, -0.2f, 0, -0.45f, -0.2f, 0, -0.9f, -0.3f, -0.95f, 0 };
        public static readonly float[] Max = { 0.45f, 0.45f, 1.3f, 1.4f, 60, 35, 60, 0.45f, 0.45f, 0.45f, 0.45f, 0.45f, 0.45f, 0.9f, 0.9f, 0.95f, 1 };
        public static readonly float[] Step = { 0.01f, 0.01f, 0.01f, 0.05f, 1, 1, 1, 0.01f, 0.01f, 0.01f, 0.01f, 0.01f, 0.01f, 0.05f, 0.05f, 0.05f, 1 };
        /// <summary>Which ones belong together on the builder's tabs: ball, body, feet, hands.</summary>
        public static readonly string[] Groups = { "Ball", "Body", "Feet", "Arms" };
        public static readonly int[][] In = { new[] { BallFwd, BallOut, BallUp, Both }, new[] { Crouch, Lean, Tilt, Turn }, new[] { NearFwd, NearOut, NearUp, FarFwd, FarOut, FarUp }, new[] { ArmFwd, ArmOut, ArmUp } };

        /// <summary>A value as the builder shows it, in centimetres for a player this tall.</summary>
        public static string Show(int c, float v, float height)
        {
            if (c == Both) return v > 0.5f ? "Yes" : "No";
            if (c == Crouch) return (int)MathF.Round(v * 100) + "%";
            if (c >= Lean && c <= Turn) return (int)MathF.Round(v) + " deg";
            if (c == BallUp && v <= 0) return "Floor";
            return (int)MathF.Round(v * height * (c >= ArmFwd ? 45 : 100)) + " cm";
        }
    }

    /// <summary>One pose in a move, and when it is reached: 0 as the move starts, 1 as it ends.</summary>
    public sealed class KeyPose
    {
        public float At;
        public readonly float[] V = new float[Ch.Count];
        public KeyPose Copy() { KeyPose k = new KeyPose { At = At }; Array.Copy(V, k.V, Ch.Count); return k; }
    }

    /// <summary>A dribble move or a dunk, as a few key poses with smooth motion between them.</summary>
    public sealed class Clip
    {
        public string Name;
        /// <summary>Seconds from start to end. Dunks stretch to the distance from the rim, so theirs is not used.</summary>
        public float Time = 0.5f;
        /// <summary>When the feet drive the body the new way, as a share of the move. Before that it is a fake.</summary>
        public float Burst;
        public readonly List<KeyPose> Keys = new List<KeyPose>();

        public Clip Copy()
        {
            Clip c = new Clip { Name = Name, Time = Time, Burst = Burst };
            foreach (KeyPose k in Keys) c.Keys.Add(k.Copy());
            return c;
        }

        /// <summary>When the ball first hits the floor, or 2 when it never does.</summary>
        public float FloorAt { get { foreach (KeyPose k in Keys) if (k.V[Ch.BallUp] <= 0) return k.At; return 2; } }

        public void Sample(float s, float[] o) { for (int c = 0; c < Ch.Count; c++) o[c] = Value(c, s); }

        /// <summary>Passes through every key without overshooting any. The ball meets the floor at full speed and leaves it the same way.</summary>
        public float Value(int c, float s)
        {
            int n = Keys.Count;
            if (s <= Keys[0].At) return Keys[0].V[c];
            if (s >= Keys[n - 1].At) return Keys[n - 1].V[c];
            int i = 0;
            while (Keys[i + 1].At < s) i++;
            float a = Keys[i].V[c], b = Keys[i + 1].V[c], w = Keys[i + 1].At - Keys[i].At, q = (s - Keys[i].At) / MathF.Max(w, 1e-4f);
            if (c == Ch.Both) return q < 0.5f ? a : b;
            if (c == Ch.BallUp)
            {
                if (b <= 0 && a > 0) return a * (1 - q * q);
                if (a <= 0 && b > 0) return b * (1 - (1 - q) * (1 - q));
            }
            float m0 = Slope(c, i) * w, m1 = Slope(c, i + 1) * w, q2 = q * q, q3 = q2 * q;
            return (2 * q3 - 3 * q2 + 1) * a + (q3 - 2 * q2 + q) * m0 + (3 * q2 - 2 * q3) * b + (q3 - q2) * m1;
        }

        float Slope(int c, int i)
        {
            if (i == 0 || i == Keys.Count - 1) return 0;
            float a = (Keys[i].V[c] - Keys[i - 1].V[c]) / MathF.Max(Keys[i].At - Keys[i - 1].At, 1e-4f), b = (Keys[i + 1].V[c] - Keys[i].V[c]) / MathF.Max(Keys[i + 1].At - Keys[i].At, 1e-4f);
            return a * b <= 0 ? 0 : 2 * a * b / (a + b);
        }

        /// <summary>True when the ball touches the floor between these two moments.</summary>
        public bool Bounces(float from, float to)
        {
            foreach (KeyPose k in Keys) if (k.V[Ch.BallUp] <= 0 && k.At > from && k.At <= to) return true;
            return false;
        }

        /// <summary>Keys in order, the first at 0 and the last at 1, and every number in range.</summary>
        internal bool Fix()
        {
            if (Keys.Count < 2) return false;
            Keys.Sort((a, b) => a.At.CompareTo(b.At));
            Time = M.Clamp(Time, 0.2f, 1.2f); Burst = M.Clamp(Burst, 0, 0.8f);
            foreach (KeyPose k in Keys)
            {
                k.At = M.Clamp01(k.At);
                for (int c = 0; c < Ch.Count; c++) k.V[c] = M.Clamp(k.V[c], Ch.Min[c], Ch.Max[c]);
            }
            Keys[0].At = 0; Keys[Keys.Count - 1].At = 1;
            return true;
        }
    }

    /// <summary>Every dribble move and dunk in the game. The starting ones were shaped from NBA game film, and the animation builder changes them.</summary>
    public sealed class MoveBook
    {
        public static readonly int Dribbles = Enum.GetValues(typeof(DribbleMove)).Length, Dunks = Enum.GetValues(typeof(DunkStyle)).Length;
        public static readonly int Size = Dribbles + Dunks;
        static readonly string[] names = { "Crossover", "Behind the back", "Spin", "Step back", "Hesitation", "In and out", "Two-hand dunk", "Tomahawk", "Reverse dunk", "Windmill", "360", "Between the legs", "One-hand dunk", "360 windmill", "360 between the legs", "Cradle" };

        public readonly Clip[] Clips = new Clip[Size];
        /// <summary>The moves as they ship. Never change it; change a Copy.</summary>
        public static readonly MoveBook Default = Parse(Defaults, null);

        public Clip Of(DribbleMove m) => Clips[(int)m];
        public Clip Of(DunkStyle d) => Clips[Dribbles + (int)d];
        public static bool IsDunk(int i) => i >= Dribbles;

        /// <summary>The move this player is in the middle of, or null.</summary>
        internal Clip Now(Player p) => p.Act == Act.Dribble ? Of(p.Move) : p.Act == Act.Dunk ? Of(p.Dunk) : null;

        public MoveBook Copy()
        {
            MoveBook b = new MoveBook();
            for (int i = 0; i < Size; i++) b.Clips[i] = Clips[i].Copy();
            return b;
        }

        /// <summary>Plain text that can be read, edited and sent to somebody: the move, then a line for each pose.</summary>
        public string Encode()
        {
            StringBuilder s = new StringBuilder();
            foreach (Clip c in Clips)
            {
                s.Append(c.Name).Append(" | ").Append(N(c.Time)).Append(" | ").Append(N(c.Burst)).Append('\n');
                foreach (KeyPose k in c.Keys)
                {
                    s.Append("  ").Append(N(k.At)).Append(':');
                    foreach (float v in k.V) s.Append(' ').Append(N(v));
                    s.Append('\n');
                }
            }
            return s.ToString();
        }

        static string N(float v) => MathF.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>Moves that are missing or broken come from the ones that ship, so a bad file never stops the game.</summary>
        public static MoveBook Decode(string text) => Parse(text, Default);

        static MoveBook Parse(string text, MoveBook spare)
        {
            MoveBook b = new MoveBook();
            Clip c = null;
            foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string[] head = line.Split('|');
                if (head.Length == 3)
                {
                    int i = Array.IndexOf(names, head[0].Trim());
                    c = i >= 0 && F(head[1], out float time) && F(head[2], out float burst) ? b.Clips[i] = new Clip { Name = names[i], Time = time, Burst = burst } : null;
                    continue;
                }
                string[] f = line.Split(new[] { ' ', ':' }, StringSplitOptions.RemoveEmptyEntries);
                if (c == null || f.Length != Ch.Count + 1) continue;
                KeyPose k = new KeyPose();
                bool ok = F(f[0], out k.At);
                for (int i = 0; i < Ch.Count; i++) ok &= F(f[i + 1], out k.V[i]);
                if (ok) c.Keys.Add(k);
            }
            for (int i = 0; i < Size; i++) if (b.Clips[i] == null || !b.Clips[i].Fix()) b.Clips[i] = spare?.Clips[i].Copy();
            return b;
        }

        static bool F(string s, out float v) => float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        // Name | seconds | when the body goes. Then for each pose, the moment and:
        // ball fwd out up, knees, lean, tilt, turn, ball-side foot fwd out up, other foot fwd out up, free hand fwd out up, both hands
        const string Defaults = @"
Crossover | 0.5 | 0.34
  0:    0.13 0.22 0.42  0.7 20 4 8     0.03 0.12 0.03 0.03 0.1 0      0.5 0.15 -0.5   0
  0.14: 0.06 0.24 0.42  0.9 28 9 15    0.02 0.2 0.05  0.05 0.1 0      0.5 0.25 -0.4   0
  0.28: 0.01 0.25 0.40  1.1 36 13 22   0.0 0.26 0     0.06 0.1 0      0.5 0.35 -0.25  0
  0.37: 0.13 0.22 0.33  1.15 41 8 14   0.0 0.26 0     0.06 0.12 0.03  0.5 0.35 -0.25  0
  0.46: 0.25 0.13 0.22  1.2 44 2 4     0.0 0.26 0     0.07 0.18 0.05  0.5 0.35 -0.25  0
  0.6:  0.27 -0.05 0    1.2 44 -10 -12 -0.02 0.26 0   0.08 0.28 0     0.4 0.25 -0.45  0
  0.78: 0.25 -0.24 0.16 1.1 38 -12 -16 -0.02 0.2 0.06 0.06 0.24 0     0.5 0.25 -0.35  0
  0.9:  0.21 -0.26 0.23 1.0 32 -9 -12  0.04 0.14 0    0.04 0.2 0.04   0.5 0.2 -0.4    0
  1:    0.16 -0.27 0.29 0.8 26 -6 -8   0.05 0.13 0    0.0 0.18 0      0.5 0.15 -0.5   0
Behind the back | 0.5 | 0.3
  0:    0.1 0.23 0.42   0.6 18 4 8     0.03 0.1 0     0.03 0.1 0      0.4 0.2 -0.5    0
  0.28: -0.1 0.25 0.40  0.8 24 6 24    0.05 0.16 0    0.0 0.12 0      0.45 0.3 -0.3   0
  0.46: -0.23 0.1 0.34  0.9 28 0 20    0.02 0.18 0    0.08 0.16 0.05  0.3 0.4 -0.3    0
  0.6:  -0.2 -0.12 0    0.9 28 -6 0    -0.06 0.16 0.04 0.12 0.2 0     -0.1 0.35 -0.6  0
  0.8:  0.02 -0.27 0.2  0.8 26 -8 -12  0.05 0.14 0.05 0.04 0.18 0     0.4 0.25 -0.4   0
  1:    0.14 -0.25 0.32 0.6 20 -4 -6   0.06 0.12 0    -0.04 0.13 0    0.45 0.15 -0.5  0
Spin | 0.52 | 0.12
  0:    0.14 0.2 0.42   0.7 16 0 0     0.0 0.13 0     0.06 0.12 0.02  0.4 0.3 -0.3    0
  0.15: 0.16 0.21 0.42  0.85 18 0 -6   0.0 0.15 0     0.1 0.12 0.05   0.3 0.45 -0.2   0
  0.3:  0.17 0.2 0.40   0.9 18 0 -10   0.0 0.16 0.05  0.06 0.14 0     0.3 0.5 -0.2    0
  0.52: 0.23 0.15 0.38  0.9 20 0 -10   0.06 0.16 0    0.02 0.14 0.06  0.3 0.5 -0.2    0
  0.7:  0.25 -0.08 0    0.9 24 -4 0    0.0 0.16 0.05  0.06 0.2 0      0.3 0.3 -0.4    0
  0.86: 0.2 -0.24 0.18  0.85 24 -6 -8  0.02 0.14 0    0.02 0.2 0.05   0.45 0.2 -0.4   0
  1:    0.16 -0.25 0.3  0.7 20 -4 -6   0.06 0.12 0.04 0.0 0.16 0      0.45 0.15 -0.5  0
Step back | 0.44 | 0.06
  0:    0.16 0.2 0.38   0.9 26 4 6     0.16 0.11 0    -0.04 0.11 0.05 0.5 0.15 -0.4   0
  0.14: 0.18 0.23 0.24  0.95 24 2 4    0.2 0.11 0     -0.16 0.12 0.06 0.5 0.2 -0.35   0
  0.28: 0.2 0.25 0      0.9 18 0 0     0.18 0.11 0.02 -0.2 0.12 0     0.5 0.25 -0.3   0
  0.45: 0.18 0.23 0.2   0.75 10 0 0    -0.02 0.11 0.07 -0.06 0.12 0   0.45 0.2 -0.35  0
  0.62: 0.15 0.2 0.3    0.65 5 0 0     -0.1 0.1 0     0.0 0.12 0.04   0.4 0.2 -0.4    0
  0.82: 0.16 0.18 0.39  0.6 6 0 0      0.02 0.1 0.03  -0.08 0.11 0    0.4 0.15 -0.4   0
  1:    0.17 0.16 0.44  0.6 8 0 0      0.02 0.1 0     0.0 0.1 0.02    0.4 0.1 -0.45   0
Hesitation | 0.36 | 0
  0:    0.16 0.2 0.40   0.7 20 0 0     0.04 0.11 0.03 0.0 0.11 0      0.4 0.15 -0.5   0
  0.45: 0.2 0.18 0.54   0.15 2 0 -4    0.08 0.1 0     -0.06 0.1 0.03  0.5 0.05 -0.1   0
  0.75: 0.18 0.2 0.49   0.5 14 2 2     0.06 0.11 0.03 -0.04 0.11 0    0.5 0.12 -0.3   0
  1:    0.16 0.21 0.42  0.9 28 4 8     0.1 0.12 0     -0.08 0.12 0.03 0.45 0.2 -0.45  0
In and out | 0.48 | 0.4
  0:    0.18 0.21 0.42  0.7 20 0 0     0.03 0.1 0     0.03 0.12 0.04  0.5 0.15 -0.5   0
  0.3:  0.29 0.07 0.34  1.0 32 -12 -14 0.04 0.12 0    0.02 0.22 0     0.5 0.3 -0.35   0
  0.5:  0.24 0.18 0.2   1.0 34 0 0     0.04 0.17 0.05 0.0 0.24 0      0.5 0.3 -0.35   0
  0.64: 0.2 0.37 0      1.0 34 10 10   0.03 0.22 0    -0.02 0.22 0.03 0.5 0.25 -0.4   0
  0.82: 0.17 0.34 0.18  0.9 30 8 12    0.02 0.19 0    0.02 0.15 0.05  0.5 0.2 -0.4    0
  1:    0.15 0.25 0.32  0.7 24 4 8     0.0 0.14 0     0.05 0.12 0     0.5 0.15 -0.5   0
Two-hand dunk | 0.7 | 0
  0:    0.18 0.16 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.22: 0.24 0.12 0.47  0.8 30 4 8     0.06 0.1 0     -0.06 0.1 0     0.4 0.1 -0.4    1
  0.38: 0.23 0.08 0.56  0.5 14 0 0     0.04 0.09 0.02 -0.06 0.09 0.02 0.4 0.1 -0.2    1
  0.6:  0.25 0.03 0.98  0.2 -4 0 0     -0.06 0.08 0.1 -0.1 0.08 0.1   0.4 0.1 0.4     1
  0.8:  0.08 0 1.2      0.1 -14 0 0    -0.16 0.08 0.16 -0.16 0.08 0.14 0.3 0.1 0.8    1
  1:    0.26 0 1.27     0.1 14 0 0     0.1 0.08 0.1   0.06 0.08 0.08  0.4 0.1 0.8     1
Tomahawk | 0.7 | 0
  0:    0.16 0.18 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.22: 0.14 0.21 0.42  0.8 28 6 12    0.06 0.1 0     -0.06 0.1 0     0.4 0.1 -0.4    1
  0.38: 0.14 0.25 0.55  0.5 12 4 14    0.12 0.08 0.1  -0.08 0.06 0    0.5 0.3 -0.2    0
  0.6:  0.08 0.3 0.95   0.2 -8 4 24    0.18 0.08 0.2  -0.16 0.06 0.06 0.55 0.35 0.3   0
  0.8:  -0.18 0.16 1.12 0.1 -20 0 28   0.1 0.08 0.18  -0.22 0.06 0.14 0.5 0.4 0.3     0
  1:    0.26 0 1.27     0.1 18 0 -12   0.1 0.08 0.1   0.0 0.06 0.06   0.2 0.45 -0.4   0
Reverse dunk | 0.7 | 0
  0:    0.18 0.16 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.22: 0.24 0.12 0.47  0.8 28 4 8     0.06 0.1 0     -0.06 0.1 0     0.4 0.1 -0.4    1
  0.38: 0.23 0.08 0.52  0.5 14 0 0     0.06 0.09 0.05 -0.06 0.09 0.0  0.4 0.1 -0.2    1
  0.62: 0.24 0.03 0.98  0.2 0 0 0      0.06 0.08 0.14 -0.1 0.08 0.1   0.4 0.1 0.4     1
  0.82: 0.12 0 1.2      0.1 -10 0 0    -0.1 0.08 0.16 -0.14 0.08 0.14 0.3 0.1 0.8     1
  1:    -0.26 0 1.27    0.1 -20 0 0    -0.12 0.08 0.1 -0.1 0.08 0.1   -0.3 0.1 0.8    1
Windmill | 0.8 | 0
  0:    0.16 0.18 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.1:  0.27 0.06 0.46  0.55 26 -3 -8  0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.23: 0.2 0.22 0.43   1.0 34 7 16    0.08 0.11 0    -0.1 0.11 0     0.3 0.15 -0.5   1
  0.36: 0.26 0.16 0.62  0.5 10 0 0     0.1 0.08 0.08  -0.08 0.06 0    0.5 0.3 -0.2    1
  0.48: 0.16 0.29 0.45  0.3 6 4 14     0.16 0.08 0.18 -0.14 0.06 0.05 0.5 0.4 0       0
  0.6:  -0.18 0.3 0.47  0.2 4 4 26     0.18 0.08 0.2  -0.2 0.06 0.1   0.5 0.45 0.2    0
  0.72: -0.35 0.29 0.82 0.15 -4 2 32   0.14 0.08 0.2  -0.24 0.06 0.14 0.45 0.45 0.3   0
  0.85: -0.16 0.2 1.16  0.1 -12 0 22   0.1 0.08 0.18  -0.2 0.06 0.14  0.4 0.45 0.1    0
  1:    0.26 0 1.27     0.1 16 0 -10   0.1 0.08 0.1   0.0 0.06 0.08   0.2 0.45 -0.4   0
360 | 0.8 | 0
  0:    0.18 0.16 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.1:  0.27 0.06 0.46  0.55 26 -3 -8  0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.23: 0.2 0.22 0.43   1.0 34 7 16    0.08 0.11 0    -0.1 0.11 0     0.3 0.15 -0.5   1
  0.38: 0.2 0.1 0.52    0.5 10 0 0     0.06 0.08 0.05 -0.06 0.08 0    0.4 0.1 -0.2    1
  0.62: 0.2 0.14 0.62   0.2 4 0 10     0.06 0.07 0.16 -0.1 0.07 0.1   0.4 0.1 -0.1    1
  0.74: 0.25 0.16 0.86  0.15 0 0 10    0.04 0.08 0.16  -0.12 0.07 0.11 0.42 0.2 0      1
  0.84: 0.22 0.15 1.1   0.1 -6 0 10    0.0 0.08 0.16  -0.14 0.07 0.12 0.45 0.35 0.2   0
  1:    0.26 0 1.27     0.1 14 0 -8    0.1 0.08 0.1   0.0 0.07 0.08   0.2 0.45 -0.4   0
Between the legs | 0.8 | 0
  0:    0.18 0.1 0.42   0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.1:  0.2 0.25 0.5    0.55 26 4 10   0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.23: 0.27 0.06 0.41  1.0 34 0 0     0.08 0.11 0    -0.1 0.11 0     0.4 0.1 -0.5    1
  0.38: 0.22 -0.1 0.5   0.5 18 0 0     0.16 0.08 0.14 -0.06 0.06 0    0.4 0.1 -0.3    1
  0.5:  0.17 -0.02 0.36 0.2 26 0 0     0.28 0.1 0.33  -0.12 0.06 0.02 0.2 0.1 -0.6    1
  0.6:  0.1 0.13 0.33   0.2 28 4 6     0.3 0.12 0.35  -0.14 0.06 0.04 0.3 0.2 -0.6    0
  0.7:  0.12 0.32 0.5   0.15 18 4 12   0.28 0.1 0.28  -0.14 0.06 0.08 0.4 0.35 -0.3   0
  0.86: 0.06 0.24 1.08  0.1 -4 0 14    0.14 0.08 0.18 -0.16 0.06 0.12 0.45 0.4 0.1    0
  1:    0.26 0 1.27     0.1 16 0 -10   0.1 0.08 0.1   0.0 0.06 0.08   0.2 0.45 -0.4   0
One-hand dunk | 0.7 | 0
  0:    0.14 0.2 0.42   0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.22: 0.1 0.23 0.42   0.9 32 6 14    0.08 0.1 0     -0.06 0.1 0     0.4 0.1 -0.4    1
  0.38: 0.1 0.26 0.52   0.5 16 6 16    0.12 0.08 0.1  -0.08 0.06 0    0.3 0.4 -0.4    0
  0.58: 0.1 0.36 0.84   0.25 2 6 14    0.24 0.12 0.2  -0.18 0.06 0.05 0.5 0.45 0      0
  0.78: 0.0 0.26 1.13   0.1 -8 2 16    0.2 0.12 0.16  -0.24 0.06 0.12 0.45 0.5 0.1    0
  1:    0.26 0 1.27     0.1 16 0 -12   0.12 0.1 0.08  -0.06 0.06 0.06 0.1 0.5 -0.4    0
360 windmill | 1 | 0
  0:    0.16 0.18 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.1:  0.27 0.06 0.46  0.55 26 -3 -8  0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.23: 0.2 0.22 0.43   1.0 34 7 16    0.08 0.11 0    -0.1 0.11 0     0.3 0.15 -0.5   1
  0.36: 0.26 0.16 0.62  0.5 10 0 0     0.1 0.08 0.08  -0.08 0.06 0    0.5 0.3 -0.2    1
  0.48: 0.16 0.29 0.45  0.3 6 4 14     0.16 0.08 0.18 -0.14 0.06 0.05 0.5 0.4 0       0
  0.6:  -0.18 0.3 0.47  0.2 4 4 26     0.18 0.08 0.2  -0.2 0.06 0.1   0.5 0.45 0.2    0
  0.72: -0.35 0.29 0.82 0.15 -4 2 32   0.14 0.08 0.2  -0.24 0.06 0.14 0.45 0.45 0.3   0
  0.85: -0.16 0.2 1.16  0.1 -12 0 22   0.1 0.08 0.18  -0.2 0.06 0.14  0.4 0.45 0.1    0
  1:    0.26 0 1.27     0.1 16 0 -10   0.1 0.08 0.1   0.0 0.06 0.08   0.2 0.45 -0.4   0
360 between the legs | 1 | 0
  0:    0.18 0.1 0.42   0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.1:  0.2 0.25 0.5    0.55 26 4 10   0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.23: 0.27 0.06 0.41  1.0 34 0 0     0.08 0.11 0    -0.1 0.11 0     0.4 0.1 -0.5    1
  0.38: 0.22 -0.1 0.5   0.5 18 0 0     0.16 0.08 0.14 -0.06 0.06 0    0.4 0.1 -0.3    1
  0.5:  0.17 -0.02 0.36 0.2 26 0 0     0.28 0.1 0.33  -0.12 0.06 0.02 0.2 0.1 -0.6    1
  0.6:  0.1 0.13 0.33   0.2 28 4 6     0.3 0.12 0.35  -0.14 0.06 0.04 0.3 0.2 -0.6    0
  0.7:  0.12 0.32 0.5   0.15 18 4 12   0.28 0.1 0.28  -0.14 0.06 0.08 0.4 0.35 -0.3   0
  0.86: 0.06 0.24 1.08  0.1 -4 0 14    0.14 0.08 0.18 -0.16 0.06 0.12 0.45 0.4 0.1    0
  1:    0.26 0 1.27     0.1 16 0 -10   0.1 0.08 0.1   0.0 0.06 0.08   0.2 0.45 -0.4   0
Cradle | 0.8 | 0
  0:    0.16 0.18 0.42  0.4 20 0 0     0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.1:  0.27 0.06 0.46  0.55 26 -3 -8  0 0.1 0        0 0.1 0         0.4 0.1 -0.4    1
  0.23: 0.2 0.22 0.43   1.0 34 7 16    0.08 0.11 0    -0.1 0.11 0     0.3 0.15 -0.5   1
  0.38: 0.22 0.2 0.64   0.5 8 4 10     0.1 0.08 0.08  -0.08 0.06 0    0.5 0.25 -0.1   1
  0.5:  0.26 0.08 0.72  0.3 4 0 -6     0.16 0.08 0.18 -0.14 0.06 0.05 0.5 0.4 0       0
  0.59: 0.32 -0.12 0.6  0.2 10 -4 -18  0.12 0.08 0.14 -0.2 0.06 0.1   0.35 0.5 0.1    0
  0.69: 0.33 0.12 0.56  0.2 10 2 4     0.08 0.1 0.12 -0.22 0.06 0.14 0.45 0.45 0.2   0
  0.81: 0.16 0.32 0.8   0.15 -4 4 20   0.12 0.08 0.18 -0.22 0.06 0.14 0.45 0.45 0.2   0
  0.91: 0.04 0.2 1.14   0.1 -8 0 12    0.1 0.08 0.14  -0.14 0.06 0.1  0.35 0.45 0     0
  1:    0.26 0 1.27     0.1 16 0 -10   0.1 0.08 0.1   0.0 0.06 0.08   0.2 0.45 -0.4   0
";
    }
}
