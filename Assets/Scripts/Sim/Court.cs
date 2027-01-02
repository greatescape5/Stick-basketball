using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>Half-court geometry in metres. The origin is on the floor under the rim centre, +Z runs to half court.</summary>
    public static class Court
    {
        public const float RimY = 3.05f, RimR = 0.2285f, RimTube = 0.012f;
        public const float BallR = 0.12f;
        public const float HalfWidth = 7.5f, BaselineZ = -1.575f, HalfLineZ = 12.425f;
        public const float ArcR = 6.75f, CornerX = 6.6f;
        public const float BoardZ = -0.38f, BoardHalfW = 0.9f, BoardBottom = 2.9f, BoardTop = 3.95f;

        // The Cage: the fence is in play, so there is no out of bounds on the half court.
        public const float FenceX = 8.4f, FenceBackZ = -3.0f, FenceFrontZ = 13.4f;

        /// <summary>Rim to rim on the full court.</summary>
        public const float Length = HalfLineZ * 2;
        public const float LineZ = 4.225f;   // free throw line

        /// <summary>The same spot seen from the other basket: half a turn about the middle of the full court.</summary>
        public static Vector3 Turn(Vector3 p) => new Vector3(-p.X, p.Y, Length - p.Z);
        public static Vector3 TurnDir(Vector3 d) => new Vector3(-d.X, d.Y, -d.Z);

        public static readonly Vector3 Rim = new Vector3(0, RimY, 0);

        public static float DistToRim(Vector3 p) => MathF.Sqrt(p.X * p.X + p.Z * p.Z);

        public static bool BeyondArc(Vector3 p) => DistToRim(p) > ArcR || MathF.Abs(p.X) > CornerX;

    }

    public static class M
    {
        public const float G = 9.81f;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => Clamp(v, 0, 1);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float Smooth(float t) { t = Clamp01(t); return t * t * (3 - 2 * t); }
        public static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0, v.Z);
        public static float FlatDist(Vector3 a, Vector3 b) => Flat(a - b).Length();
        public static Vector3 Norm(Vector3 v, Vector3 fallback)
        {
            float l = v.Length();
            return l > 1e-4f ? v / l : fallback;
        }
        public static Vector3 Dir(float yaw) => new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        /// <summary>The player's right-hand side for a facing (left-handed, Y up, same as Unity).</summary>
        public static Vector3 Right(float yaw) => new Vector3(MathF.Cos(yaw), 0, -MathF.Sin(yaw));
        public static float Yaw(Vector3 d) => MathF.Atan2(d.X, d.Z);
        public static float TurnTo(float from, float to, float max)
        {
            float d = to - from;
            while (d > MathF.PI) d -= 2 * MathF.PI;
            while (d < -MathF.PI) d += 2 * MathF.PI;
            return from + Clamp(d, -max, max);
        }
        /// <summary>Distance from p to segment ab on the floor plane; t is where along the segment.</summary>
        public static float SegDist(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            Vector3 ab = Flat(b - a);
            float l2 = ab.LengthSquared();
            t = l2 < 1e-6f ? 0 : Clamp01(Vector3.Dot(Flat(p - a), ab) / l2);
            return Flat(p - a - ab * t).Length();
        }

        /// <summary>How close a point comes to a segment, height included.</summary>
        public static float SegDist3(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float l2 = ab.LengthSquared();
            return (p - a - ab * (l2 < 1e-6f ? 0 : Clamp01(Vector3.Dot(p - a, ab) / l2))).Length();
        }
    }

    /// <summary>Small seeded generator, so a game can be replayed exactly from its seed and inputs.</summary>
    public sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)seed * 2654435761u + 1; if (s == 0) s = 1; for (int i = 0; i < 8; i++) Next(); }
        public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s >> 8) / 16777216f; }
        public float Range(float a, float b) => a + (b - a) * Next();
        public bool Chance(float p) => Next() < p;
        public float Gauss()
        {
            float u = MathF.Max(1e-6f, Next());
            return MathF.Sqrt(-2 * MathF.Log(u)) * MathF.Cos(2 * MathF.PI * Next());
        }
    }
}
