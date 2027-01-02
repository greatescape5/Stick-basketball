using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// How loose clothing lags and settles as a player moves. Each area of cloth is one weight on a spring, hung from the bone that
    /// carries it. Swing is how far each area has moved from where the bones alone would put it, in metres. The shader spreads it out.
    /// </summary>
    public sealed class Cloth
    {
        public const int Body = 0, SleeveL = 1, SleeveR = 2, ThighL = 3, ThighR = 4, ShinL = 5, ShinR = 6, Count = 7;
        /// <summary>Never further than this, so cloth cannot leave the body.</summary>
        public const float Most = 0.045f;
        const float Damping = 0.55f, Air = 0.6f, Weight = 0.7f, Step = 1 / 120f, Give = 0.5f;
        /// <summary>How quickly each area springs back. Arms and legs whip around, so their cloth is held closer than a shirt's hem.</summary>
        static readonly float[] spring = { 16, 23, 23, 27, 27, 30, 30 };

        static readonly int[] bone = { B.Hips, B.ArmL, B.ArmR, B.ThighL, B.ThighR, B.ShinL, B.ShinR }, end = { -1, B.ForeL, B.ForeR, B.ShinL, B.ShinR, B.FootL, B.FootR };

        public readonly Vector3[] Swing = new Vector3[Count];
        readonly Vector3[] hang = new Vector3[Count], at = new Vector3[Count], vel = new Vector3[Count], was = new Vector3[Count];
        bool started;

        /// <summary>rest is where the bones are at rest, as for Rig, and scale is Rig.Scale.</summary>
        public Cloth(Vector3[] rest, float scale)
        {
            for (int i = 0; i < Count; i++)
                hang[i] = (end[i] < 0 ? new Vector3(0, -0.08f, 0) : (rest[end[i]] - rest[bone[i]]) * 0.8f) * scale;
        }

        /// <summary>Call after Rig.Solve, with the time since the last call. No time means a pause, and everything holds still.</summary>
        public void Move(Rig r, float dt)
        {
            bool jump = !started;
            Span<Vector3> now = stackalloc Vector3[Count];
            for (int i = 0; i < Count; i++)
            {
                now[i] = r.Pos[bone[i]] + Vector3.Transform(hang[i], r.Turn[bone[i]]);
                // Further than anyone can move in one frame: a cut in a replay, or a new spot on the court.
                jump |= (now[i] - was[i]).LengthSquared() > 1.2f * 1.2f;
            }
            if (jump)
            {
                started = true;
                for (int i = 0; i < Count; i++) { at[i] = was[i] = now[i]; vel[i] = Swing[i] = Vector3.Zero; }
                return;
            }
            if (dt <= 1e-5f) return;
            int steps = Math.Min(24, (int)MathF.Ceiling(dt / Step));
            float h = MathF.Min(dt, 0.1f) / steps;
            for (int i = 0; i < Count; i++)
            {
                Vector3 go = (now[i] - was[i]) / dt;
                // The modelled shape already hangs for someone standing. A raised arm or leg lets the cloth drop toward the ground instead.
                Vector3 sag = (-Vector3.UnitY - Vector3.Transform(-Vector3.UnitY, r.Turn[bone[i]])) * (M.G * Weight);
                float k = spring[i];
                for (int s = 0; s < steps; s++)
                {
                    Vector3 to = Vector3.Lerp(was[i], now[i], s / (float)steps);
                    vel[i] += ((to - at[i]) * (k * k) + (go - vel[i]) * (2 * Damping * k) - vel[i] * Air + sag) * h;
                    at[i] += vel[i] * h;
                }
                Vector3 off = (at[i] - now[i]) * Give;
                float l = off.Length();
                // Eases toward the limit instead of hitting it.
                Swing[i] = l < 1e-6f ? Vector3.Zero : off * (Most * MathF.Tanh(l / Most) / l);
                if (l > Most * 3) { at[i] = now[i] + off * (Most * 3 / l / Give); vel[i] = Vector3.Lerp(vel[i], go, 0.5f); }
                was[i] = now[i];
            }
        }
    }
}
