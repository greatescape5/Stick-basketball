using System;
using System.Numerics;

namespace DH.Sim
{
    public enum BallState { Held, Pass, Shot, Loose }

    /// <summary>
    /// A hollow ball with weight, spin and grip. Everything it touches pushes back along the surface and drags across it, so spin turns
    /// into speed and speed into spin: backspin dies on the rim, topspin runs on, and a loose ball ends up rolling.
    /// </summary>
    public sealed class Ball
    {
        public Vector3 Pos, Vel;
        /// <summary>Which axis it turns about and how fast, in radians a second.</summary>
        public Vector3 Spin;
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

        public void Launch(BallState s, Vector3 from, Vector3 vel, Vector3 spin = default)
        {
            State = s; Pos = from; Vel = vel; Spin = spin; Age = 0; Rolled = 0; Holder = -1;
        }

        /// <summary>Spin that runs against the way the ball is going. Negative for topspin.</summary>
        public static Vector3 Back(Vector3 vel, float rate) => Vector3.Cross(M.Norm(M.Flat(vel), Vector3.UnitZ), Vector3.UnitY) * rate;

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
            // Already lower than that: meet it a little further along its roll.
            float t = disc > 0 ? (Vel.Y + MathF.Sqrt(disc)) / M.G : 0.3f;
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
                    Spin *= 0.3f;
                    hit(Ev.Net, 1);
                }
                Rim(hit);
                Board(prev, hit);
                Walls(h, hit);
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
            Bounce(Pos - p, Court.BallR + Court.RimTube, 0.52f, 0.5f, Ev.Rim, hit);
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
            Bounce(n, Court.BallR, 0.66f, 0.4f, Ev.Board, hit);
        }

        void Walls(float h, Action<Ev, float> hit)
        {
            const float r = Court.BallR;
            if (Pos.Y < r)
            {
                Pos.Y = r;
                // Too slow to leave the floor again: it rolls, and the rough court wears it down.
                bool rolls = Vel.Y > -0.6f;
                float speed = Hit(Vector3.UnitY, rolls ? 0 : 0.75f, 0.6f);
                if (speed > 0.8f) hit(Ev.Bounce, speed);
                if (rolls)
                {
                    float v = M.Flat(Vel).Length(), k = v < 0.02f ? 0 : MathF.Max(0, 1 - 0.55f * h / v);
                    Vel *= k; Spin *= k;
                }
            }
            if (MathF.Abs(Pos.X) > Court.FenceX - r) { float s = MathF.Sign(Pos.X); Pos.X = s * (Court.FenceX - r); Fence(new Vector3(-s, 0, 0), hit); }
            if (Pos.Z < Court.FenceBackZ + r) { Pos.Z = Court.FenceBackZ + r; Fence(Vector3.UnitZ, hit); }
            if (Pos.Z > MaxZ - r) { Pos.Z = MaxZ - r; Fence(-Vector3.UnitZ, hit); }
        }

        void Fence(Vector3 n, Action<Ev, float> hit)
        {
            float speed = Hit(n, 0.45f, 0.5f);
            if (speed > 0.5f) hit(Ev.Fence, speed);
        }

        void Bounce(Vector3 n, float r, float rest, float grip, Ev e, Action<Ev, float> hit)
        {
            float d = n.Length();
            if (d >= r || d < 1e-6f) return;
            n /= d;
            Pos += n * (r - d);
            float speed = Hit(n, rest, grip);
            if (speed > 0.4f) hit(e, speed);
        }

        /// <summary>
        /// Come off a surface. n points at the ball, rest is how much speed it gives back and grip is its friction. Returns how hard it hit.
        /// </summary>
        float Hit(Vector3 n, float rest, float grip, Vector3 moving = default)
        {
            Vector3 v = Vel - moving;
            float vn = Vector3.Dot(v, n);
            if (vn >= 0) return 0;
            float push = -vn * (1 + rest);
            Vector3 arm = n * -Court.BallR, slip = v + Vector3.Cross(Spin, arm);
            slip -= n * Vector3.Dot(slip, n);
            float s = slip.Length();
            // A hollow ball stops slipping after losing 2/5 of the slip, if the surface can grip it that hard.
            Vector3 drag = s < 1e-5f ? Vector3.Zero : slip / s * -MathF.Min(0.4f * s, grip * push);
            Vel += n * push + drag;
            Spin += Vector3.Cross(arm, drag) / (2f / 3 * Court.BallR * Court.BallR);
            return -vn;
        }

        /// <summary>Knock against a body that is not catching it: an upright post, moving at its own speed.</summary>
        public bool Glance(Vector3 foot, float tall, float wide, Vector3 moving)
        {
            Vector3 n = Pos - new Vector3(foot.X, M.Clamp(Pos.Y, foot.Y, foot.Y + tall), foot.Z);
            float d = n.Length();
            if (d >= wide + Court.BallR || d < 1e-4f) return false;
            n /= d;
            Pos += n * (wide + Court.BallR - d);
            return Hit(n, 0.35f, 0.4f, moving) > 0;
        }
    }
}
