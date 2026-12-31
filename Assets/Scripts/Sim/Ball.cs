using System;
using System.Numerics;

namespace DH.Sim
{
    public enum BallState { Held, Pass, Shot, Loose }

    public sealed class Ball
    {
        public Vector3 Pos, Vel;
        public BallState State;
        public int Holder = -1, Target = -1, LastTouch = -1, Passer = -1, Shooter = -1;
        public float Age;
        public int ShotValue;
        public bool ShotLive, Layup;
        internal float MaxZ = Court.FenceFrontZ;
        internal bool Lob;
        internal int Rolled;           // bit per player: already had a chance to deflect this flight
        internal Vector3 PassTo;
        internal float PassTime;

        public void Launch(BallState s, Vector3 from, Vector3 vel)
        {
            State = s; Pos = from; Vel = vel; Age = 0; Rolled = 0; Holder = -1;
        }

        /// <summary>Velocity for a parabola from a to b that peaks at apexY.</summary>
        public static Vector3 Arc(Vector3 a, Vector3 b, float apexY, out float time)
        {
            apexY = MathF.Max(apexY, MathF.Max(a.Y, b.Y) + 0.05f);
            float up = MathF.Sqrt(2 * M.G * (apexY - a.Y));
            time = up / M.G + MathF.Sqrt(2 * (apexY - b.Y) / M.G);
            Vector3 d = M.Flat(b - a) / time;
            return new Vector3(d.X, up, d.Z);
        }

        /// <summary>Velocity to reach b after a set time.</summary>
        public static Vector3 Timed(Vector3 a, Vector3 b, float t) => (b - a) / t + new Vector3(0, 0.5f * M.G * t, 0);

        /// <summary>Where the ball will be when it falls to height y (rough, ignores bounces).</summary>
        public Vector3 PredictAt(float y)
        {
            float disc = Vel.Y * Vel.Y + 2 * M.G * (Pos.Y - y);
            float t = disc > 0 ? (Vel.Y + MathF.Sqrt(disc)) / M.G : 0;
            Vector3 p = Pos + Vel * t;
            return new Vector3(M.Clamp(p.X, -Court.FenceX, Court.FenceX), y, M.Clamp(p.Z, Court.FenceBackZ, MaxZ));
        }

        /// <summary>One flight step. Returns true when the ball drops through the rim.</summary>
        public bool Fly(float dt, Action<Ev, float> hit)
        {
            const int sub = 6;
            float h = dt / sub;
            bool scored = false;
            for (int i = 0; i < sub; i++)
            {
                Vector3 prev = Pos;
                Pos += Vel * h - new Vector3(0, 0.5f * M.G * h * h, 0);
                Vel.Y -= M.G * h;

                float d = Court.DistToRim(Pos);
                if (prev.Y >= Court.RimY && Pos.Y < Court.RimY && d < Court.RimR - 0.03f)
                {
                    scored = true;
                    Vel = new Vector3(Vel.X * 0.25f, MathF.Max(Vel.Y, -3.2f), Vel.Z * 0.25f);
                    hit(Ev.Net, 1);
                }
                Rim(hit);
                Board(prev, hit);
                Walls(hit);
            }
            Age += dt;
            return scored;
        }

        void Rim(Action<Ev, float> hit)
        {
            Vector3 flat = M.Flat(Pos);
            float d = flat.Length();
            if (d < 1e-4f || MathF.Abs(Pos.Y - Court.RimY) > 0.2f) return;
            Vector3 p = flat / d * Court.RimR + new Vector3(0, Court.RimY, 0);
            Bounce(Pos - p, Court.BallR + Court.RimTube, 0.52f, Ev.Rim, hit);
        }

        void Board(Vector3 prev, Action<Ev, float> hit)
        {
            const float half = 0.025f;
            float cz = Court.BoardZ - half;
            Vector3 c = new Vector3(
                M.Clamp(Pos.X, -Court.BoardHalfW, Court.BoardHalfW),
                M.Clamp(Pos.Y, Court.BoardBottom, Court.BoardTop),
                M.Clamp(Pos.Z, cz - half, cz + half));
            Vector3 n = Pos - c;
            if (n.LengthSquared() < 1e-8f) n = new Vector3(0, 0, prev.Z >= cz ? 1e-3f : -1e-3f);
            Bounce(n, Court.BallR, 0.62f, Ev.Board, hit);
        }

        void Walls(Action<Ev, float> hit)
        {
            const float r = Court.BallR;
            if (Pos.Y < r)
            {
                Pos.Y = r;
                float speed = -Vel.Y;
                Vel.Y = speed > 0.6f ? speed * 0.74f : 0;
                float grip = speed > 0.6f ? 0.93f : 0.995f;
                Vel.X *= grip; Vel.Z *= grip;
                if (speed > 0.8f) hit(Ev.Bounce, speed);
            }
            if (MathF.Abs(Pos.X) > Court.FenceX - r) Fence(ref Pos.X, ref Vel.X, MathF.Sign(Pos.X) * (Court.FenceX - r), hit);
            if (Pos.Z < Court.FenceBackZ + r) Fence(ref Pos.Z, ref Vel.Z, Court.FenceBackZ + r, hit);
            if (Pos.Z > MaxZ - r) Fence(ref Pos.Z, ref Vel.Z, MaxZ - r, hit);
        }

        static void Fence(ref float p, ref float v, float at, Action<Ev, float> hit)
        {
            p = at;
            if (MathF.Abs(v) > 0.5f) hit(Ev.Fence, MathF.Abs(v));
            v *= -0.45f;
        }

        void Bounce(Vector3 n, float r, float rest, Ev e, Action<Ev, float> hit)
        {
            float d = n.Length();
            if (d >= r || d < 1e-6f) return;
            n /= d;
            Pos += n * (r - d);
            float vn = Vector3.Dot(Vel, n);
            if (vn >= 0) return;
            Vel -= n * vn * (1 + rest);
            if (vn < -0.4f) hit(e, -vn);
        }
    }
}
