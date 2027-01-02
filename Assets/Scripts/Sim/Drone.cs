using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The camera behind the main menu: one shot that never cuts. It opens on the main player's chest from a few metres away, backs off past
    /// the row of players and goes up. From there it flies one drone move into the next round the basket, for as long as the menu is open.
    /// </summary>
    public sealed class Drone
    {
        /// <summary>How far from the main player it starts.</summary>
        public const float Start = 3.7f;
        /// <summary>When it starts to back off and for how long, then the same for going up.</summary>
        public const float Hold = 0.7f, Back = 9.5f, Leave = 3.8f, Climb = 8;
        /// <summary>Seconds from one place in the flight to the next.</summary>
        public const float Leg = 6.5f;
        /// <summary>
        /// Where it flies and where it looks, over and over. It cuts the corners between these places, so it never quite gets to any of them.
        /// Keep it out of the trees (past 10 m to the sides, 2.5 m behind the basket, from where the backboard hides the rim), over the players and the ball, and looking near the basket.
        /// </summary>
        static readonly (Vector3 At, Vector3 To)[] Flight =
        {
            // High over half court, then a slide to its left.
            (new Vector3(1, 8.8f, 15.5f), new Vector3(0.2f, 0.8f, 4)),
            (new Vector3(8.5f, 8.2f, 12.5f), new Vector3(0, 1.2f, 3.4f)),
            // Sinks along the sideline until it is not far above the rim.
            (new Vector3(10, 6, 7), new Vector3(0, 2, 2)),
            (new Vector3(8.6f, 4.8f, 2.4f), new Vector3(0, 2.2f, 1.4f)),
            // Climbs over the top of the backboard and looks straight down past the rim at everyone.
            (new Vector3(6.2f, 7.8f, -1.6f), new Vector3(-0.4f, 2, 0.8f)),
            (new Vector3(0, 10, -2.3f), new Vector3(-1.1f, 1.4f, 2)),
            (new Vector3(-6.2f, 7.8f, -1.6f), new Vector3(0, 2, 1.2f)),
            // Drops down the other side and swings out wide.
            (new Vector3(-8.8f, 4.8f, 2.2f), new Vector3(0, 2.2f, 1.4f)),
            (new Vector3(-8.4f, 6.4f, 9.5f), new Vector3(0, 2, 2)),
            // Pushes in over the players' heads, straight at the rim, then pulls back up.
            (new Vector3(-2.5f, 7.4f, 13), new Vector3(0, 2, 1.8f)),
            (new Vector3(0, 6, 7.5f), new Vector3(0, 1.8f, 1.2f)),
            (new Vector3(0.6f, 7.4f, 11.5f), new Vector3(0, 1.4f, 2.4f)),
        };
        /// <summary>Seconds for the whole flight, before it starts over.</summary>
        public static readonly float Lap = Leg * Flight.Length;

        readonly float tall;
        float flown;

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
            // Sets off as it climbs, so the climb runs into the flight without a corner.
            flown = (flown + dt / Leg * M.Smooth((Age - Leave - 2) / Climb)) % Flight.Length;
            Place();
        }

        void Place()
        {
            float back = Smoother((Age - Hold) / Back), up = Smoother((Age - Leave) / Climb);
            Vector3 chest = Warmup.Mark + new Vector3(0, tall * 0.74f, 0), from = chest + new Vector3(0, 0, Start);
            (Vector3 at, Vector3 to) = Fly(flown);
            Vector3 flat = Vector3.Lerp(from, at, back);
            At = new Vector3(flat.X, M.Lerp(from.Y, at.Y, up), flat.Z);
            To = Vector3.Lerp(chest, to, up);
        }

        /// <summary>A smooth curve past four places at a time: no jump in speed, or in how hard it turns.</summary>
        static (Vector3, Vector3) Fly(float where)
        {
            int n = Flight.Length, i = (int)where;
            float t = where - i, a = (1 - t) * (1 - t) * (1 - t) / 6, b = (3 * t * t * t - 6 * t * t + 4) / 6, d = t * t * t / 6, c = 1 - a - b - d;
            var (p, q, r, s) = (Flight[(i + n - 1) % n], Flight[i % n], Flight[(i + 1) % n], Flight[(i + 2) % n]);
            return (p.At * a + q.At * b + r.At * c + s.At * d, p.To * a + q.To * b + r.To * c + s.To * d);
        }

        /// <summary>Like M.Smooth, with no jump in how hard it speeds up or slows down.</summary>
        static float Smoother(float t) { t = M.Clamp01(t); return t * t * t * (t * (t * 6 - 15) + 10); }
    }
}
