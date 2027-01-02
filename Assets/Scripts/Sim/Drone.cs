using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The camera behind the main menu: one shot that never cuts. It opens on the main player's chest from a few metres away, backs off past
    /// the row of players, goes up, and then drifts to its left round the court from just above the trees for as long as the menu is open.
    /// </summary>
    public sealed class Drone
    {
        /// <summary>How far from the main player it starts.</summary>
        public const float Start = 3.7f;
        /// <summary>When it starts to back off and for how long, then the same for going up.</summary>
        public const float Hold = 0.7f, Back = 9.5f, Leave = 3.8f, Climb = 8;
        /// <summary>Seconds to go once round the court.</summary>
        public const float Lap = 70;
        /// <summary>The circle: how far out and how high. The tallest tree is 7.1 m, and no leaves come closer than this to the middle.</summary>
        public const float Radius = 10, Height = 8.1f;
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
            round = (round + dt / Lap * 2 * MathF.PI * M.Smooth((Age - Leave - 2) / Climb)) % (4 * MathF.PI);
            Place();
        }

        void Place()
        {
            float back = Smoother((Age - Hold) / Back), up = Smoother((Age - Leave) / Climb);
            Vector3 chest = Warmup.Mark + new Vector3(0, tall * 0.74f, 0), from = chest + new Vector3(0, 0, Start);
            // It rises and sinks a little, slowly enough to feel like hovering.
            Vector3 circle = Middle + M.Dir(round) * Radius;
            Vector3 flat = Vector3.Lerp(from, circle, back);
            At = new Vector3(flat.X, M.Lerp(from.Y, Height + 0.3f * MathF.Sin(round * 1.5f), up), flat.Z);
            To = Vector3.Lerp(chest, new Vector3(0.3f, 0.6f, 4.3f), up);
        }

        /// <summary>Like M.Smooth, with no jump in how hard it speeds up or slows down.</summary>
        static float Smoother(float t) { t = M.Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
    }
}
