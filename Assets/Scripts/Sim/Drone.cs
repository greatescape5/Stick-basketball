using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The camera behind the main menu: one shot that never cuts. It opens low on the main player, comes up to their face, pulls up and out
    /// past the row of players, and then circles the court from above the trees for as long as the menu is open.
    /// </summary>
    public sealed class Drone
    {
        /// <summary>Seconds to come up from the shoes to the face, when it starts to leave, and how long it takes to get up there.</summary>
        public const float Up = 3.2f, Leave = 4.6f, Climb = 7.5f;
        /// <summary>Seconds to go once round the court.</summary>
        public const float Lap = 55;
        /// <summary>The circle: how far out and how high. The tallest tree is 7.1 m, and the nearest wall is 19 m from the middle.</summary>
        public const float Radius = 12.5f, Height = 10.8f;
        static readonly Vector3 Middle = new Vector3(0.3f, 0, 5.2f);

        readonly float tall;
        float round;

        /// <summary>How long it has been flying.</summary>
        public float Age { get; private set; }
        public Vector3 At { get; private set; }
        public Vector3 To { get; private set; }

        public Drone(Warmup w)
        {
            tall = w.At(0).Build.Height;
            Place();
        }

        public void Step(float dt)
        {
            Age += dt;
            // Starts turning as it climbs, so the climb runs into the circle without a corner.
            round = (round + dt / Lap * 2 * MathF.PI * M.Smooth((Age - Leave) / Climb)) % (12 * MathF.PI);
            Place();
        }

        void Place()
        {
            float up = M.Smooth(Age / Up), off = Smoother((Age - Leave) / Climb);
            Vector3 mark = Warmup.Mark;
            Vector3 close = mark + new Vector3(-0.7f + 0.9f * M.Smooth(Age / Leave), M.Lerp(0.3f, tall * 0.86f, up), M.Lerp(1.35f, 3, up));
            Vector3 face = mark + new Vector3(0, M.Lerp(0.2f, tall * 0.78f, up), 0);

            // It drifts in and out and up and down a little, slowly enough to feel like hovering. No two laps in a row are the same.
            float far = Radius + 0.9f * MathF.Sin(round / 3 * 2), high = Height + 0.9f * MathF.Sin(round / 2);
            Vector3 circle = Middle + M.Dir(round) * far + new Vector3(0, high, 0);
            Vector3 court = new Vector3(0.6f * MathF.Sin(round * 0.5f), 0.9f, 4.7f);
            At = Vector3.Lerp(close, circle, off);
            To = Vector3.Lerp(face, court, off);
        }

        /// <summary>Like M.Smooth, with no jump in how hard it speeds up or slows down.</summary>
        static float Smoother(float t) { t = M.Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
    }
}
