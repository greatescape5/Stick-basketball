using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The camera behind the main menu. It opens low on the first player, comes up to their face and lifts off over the court, then cuts from
    /// one player to the next with a different flying shot each time. Moves are worked out here so the checks can see what it sees.
    /// </summary>
    public sealed class Drone
    {
        public enum Move { Rise, Orbit, Crane, Rim, Track, FlyOver }
        static readonly Move[] Shooting = { Move.Orbit, Move.FlyOver, Move.Crane, Move.Rim }, Finishing = { Move.Rim, Move.Track, Move.Crane };

        /// <summary>How long a shot lasts. It waits up to Longest for a jump shot or dunk to finish.</summary>
        public const float Usual = 7.5f, Longest = 11;

        readonly Warmup w;
        float t;
        int shots, side = 1;
        bool fresh;
        Vector3 subject, rim = -Vector3.UnitZ;

        public Move Now { get; private set; }
        /// <summary>Who the shot is of.</summary>
        public int Star { get; private set; }
        /// <summary>How long this shot has been running.</summary>
        public float Age => t;
        public Vector3 At { get; private set; }
        public Vector3 To { get; private set; }

        public Drone(Warmup w)
        {
            this.w = w;
            Now = Move.Rise;
            subject = Aim();
            Place(1);
        }

        Vector3 Aim()
        {
            Player p = w.At(Star);
            return new Vector3(p.Pos.X, p.Pos.Y * 0.7f, p.Pos.Z);
        }

        public void Step(float dt)
        {
            t += dt;
            if (Now == Move.Rise ? t > Warmup.Intro + 3 : t > Longest || t > Usual && w.Idle(Star)) Cut();
            subject = Vector3.Lerp(subject, Aim(), 1 - MathF.Exp(-dt * 4));
            // Which way the basket is swings round fast for someone right under it, so there the camera keeps the angle it had.
            float far = Court.DistToRim(subject), yaw = M.Yaw(rim);
            rim = M.Dir(M.TurnTo(yaw, M.Yaw(-subject), dt * 0.5f * M.Clamp01((far - 1.5f) / 3)));
            Place(fresh ? 1 : 1 - MathF.Exp(-dt * 5));
            fresh = false;
        }

        void Cut()
        {
            shots++;
            t = 0;
            side = -side;
            Star = (Star + 1) % w.Games.Length;
            // Whoever mostly finishes at the rim gets the angles that show it.
            Archetype a = w.At(Star).Build.Archetype;
            bool inside = a == Archetype.Slasher || a == Archetype.HiFlyer || a == Archetype.GlassCleaner;
            Move[] set = inside ? Finishing : Shooting;
            Move next = set[shots % set.Length];
            Now = next == Now ? set[(shots + 1) % set.Length] : next;
            subject = Aim();
            rim = M.Norm(M.Flat(-subject), -Vector3.UnitZ);
            w.Star = Star;
            fresh = true;
        }

        void Place(float ease)
        {
            float tall = w.At(Star).Build.Height, u = M.Clamp01(t / Usual), e = M.Lerp(u, M.Smooth(u), 0.5f);
            Vector3 s = subject, chest = s + new Vector3(0, tall * 0.58f, 0), at, to = chest;
            Vector3 across = new Vector3(-rim.Z, 0, rim.X) * side;
            switch (Now)
            {
                case Move.Rise:
                {
                    // Shoes to face, hold on them, then up and away with the whole court in view.
                    float up = M.Smooth(t / 3.2f), off = M.Smooth((t - Warmup.Intro + 1) / 4);
                    Vector3 home = Warmup.Mark + new Vector3(-0.9f + 1.5f * M.Clamp01(t / Warmup.Intro), 0, 0);
                    Vector3 close = home + new Vector3(0, M.Lerp(0.3f, tall * 0.86f, up), M.Lerp(2.3f, 3, up));
                    at = Vector3.Lerp(close, new Vector3(1.5f, 6.2f, 14.5f), off);
                    Vector3 on = Warmup.Mark + new Vector3(0, M.Lerp(0.35f, tall * 0.78f, up), 0);
                    to = Vector3.Lerp(on, new Vector3(0, 1.3f, 4.5f), off);
                    break;
                }
                case Move.Orbit:
                {
                    float a = M.Yaw(-rim) + side * M.Lerp(-0.5f, 1.3f, e);
                    at = s + M.Dir(a) * 4.4f + new Vector3(0, M.Lerp(1.1f, 2.5f, e), 0);
                    break;
                }
                case Move.Crane:
                    at = s - rim * M.Lerp(3.8f, 5.6f, e) + across * M.Lerp(1.6f, 0.4f, e) + new Vector3(0, M.Lerp(0.7f, 5.2f, e), 0);
                    to = Vector3.Lerp(chest, chest + rim * 1.2f, e);
                    break;
                case Move.Rim:
                    at = new Vector3(side * M.Lerp(3.4f, 2.1f, e), M.Lerp(4.6f, 3.7f, e), -0.5f);
                    break;
                case Move.Track:
                    at = new Vector3(s.X * 0.4f + side * 5.6f, M.Lerp(0.9f, 1.9f, e), s.Z * 0.75f + M.Lerp(3.2f, 1.2f, e));
                    break;
                default:
                    at = new Vector3(s.X * 0.7f + side * M.Lerp(4.5f, -1.5f, e), M.Lerp(6.4f, 2.6f, e), s.Z + M.Lerp(7.5f, 4.2f, e));
                    break;
            }
            At = Vector3.Lerp(At, Clear(at), ease);
            To = Vector3.Lerp(To, to, MathF.Min(1, ease * 2));
        }

        /// <summary>Inside the fence, off the floor, and never in anyone's face: it lifts over people instead of going through them.</summary>
        Vector3 Clear(Vector3 at)
        {
            at.X = M.Clamp(at.X, -7.9f, 7.9f);
            at.Z = M.Clamp(at.Z, -0.6f, 17);
            // Behind the basket it keeps to one side of the pole.
            if (at.Z < 1 && MathF.Abs(at.X) < 1.9f) at.X = side * 1.9f;
            for (int i = 0; i < w.Games.Length; i++)
            {
                float d = M.FlatDist(at, w.At(i).Pos);
                at.Y = MathF.Max(at.Y, M.Lerp(w.At(i).Pos.Y + w.At(i).Build.Height + 0.9f, 0, M.Smooth((d - 0.8f) / 1.6f)));
            }
            at.Y = MathF.Max(at.Y, 0.25f);
            return at;
        }
    }
}
