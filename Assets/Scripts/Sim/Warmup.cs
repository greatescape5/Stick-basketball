using System;
using System.Collections.Generic;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The shootaround behind the main menu. Everyone in the Locker has their own ball and their own small practice game, and this drives
    /// them: get the ball, take it to a spot, and finish the way their archetype would. It keeps them out of each other's way too.
    /// </summary>
    public sealed class Warmup
    {
        public enum Shot { Three, Mid, Layup, Dunk, PutBack }

        /// <summary>How often each archetype picks each shot, in the order of Shot, then the chance of a dribble move on the way.</summary>
        static readonly float[][] Likes =
        {
            new[] { 0.4f, 0.35f, 0.25f, 0, 0, 0.9f },          // Playmaker
            new[] { 0.9f, 0.1f, 0, 0, 0, 0.15f },              // Sharpshooter
            new[] { 0, 0.05f, 0.2f, 0.75f, 0, 0.45f },         // Slasher
            new[] { 0, 0, 0.05f, 0.95f, 0, 0.2f },             // Hi-Flyer
            new[] { 0.2f, 0.45f, 0.35f, 0, 0, 0.3f },          // Lockdown
            new[] { 0, 0, 0, 0.45f, 0.55f, 0 },                // Glass Cleaner
            new[] { 0.65f, 0.35f, 0, 0, 0, 0 },                // Stretch Big
            new[] { 0.3f, 0.3f, 0.15f, 0.25f, 0, 0.35f }       // Two-Way
        };

        /// <summary>When the camera lifts off from the first player. They dribble on the spot until it is well away, then join in.</summary>
        public const float Intro = 6.5f;
        /// <summary>Where they stand for it, and where the camera is.</summary>
        public static readonly Vector3 Mark = new Vector3(0.6f, 0, 8.6f), Lens = new Vector3(0.2f, 0, 13);

        sealed class Mind
        {
            public bool Ready, Driving, Moved, Queued;
            public Shot Shot;
            public Vector3 Spot;
            public float ReleaseAt = 1, Wait, Since;
        }

        public readonly GameSim[] Games;
        public readonly int[,] Taken;      // by player and Shot, for the checks
        public float Time { get; private set; }
        /// <summary>Who the camera is on. They go first when several are waiting for the rim.</summary>
        public int Star;

        readonly Mind[] minds;
        readonly Rng rng;
        float lastShot = -9;

        /// <summary>The first build is the one the camera opens on.</summary>
        public Warmup(IList<Build> builds, int seed)
        {
            rng = new Rng(seed + 5);
            int n = builds.Count;
            Games = new GameSim[n];
            minds = new Mind[n];
            Taken = new int[n, 5];
            for (int i = 0; i < n; i++)
            {
                GameSim g = Games[i] = new GameSim(new GameConfig { Seed = seed + i * 31, Practice = true, OwnBall = true, Home = new[] { builds[i] }, Away = new Build[0] });
                minds[i] = new Mind();
                Player p = At(i);
                // The rest start spread round the arc, behind the first and out of the way of the camera.
                float a = (i % 2 == 0 ? 1 : -1) * (0.5f + 0.35f * ((i - 1) / 2));
                p.Pos = i == 0 ? Mark : new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 5.2f;
                p.Facing = M.Yaw(i == 0 ? Lens - Mark : -p.Pos);
                g.Ball.Pos = p.Pos + p.Forward * 0.4f + Vector3.UnitY;
            }
        }

        public Player At(int i) => Games[i].Players[0];

        /// <summary>On the way in to the basket, or already in the air for it.</summary>
        public bool AtRim(int i) => minds[i].Driving || At(i).Act == Act.Layup || At(i).Act == Act.Dunk || At(i).Act == Act.Hang;

        /// <summary>Nothing worth waiting for: not shooting, and no shot in the air.</summary>
        public bool Idle(int i) => !AtRim(i) && At(i).Act != Act.Gather && Games[i].Ball.State != BallState.Shot;

        public void Tick()
        {
            Time += GameSim.Dt;
            for (int i = 0; i < Games.Length; i++)
            {
                Player p = At(i);
                // Just warming up: nobody tires or catches fire.
                p.Stamina = MathF.Max(p.Stamina, 0.6f);
                p.Streak = 0;
                p.Eyes = i == 0 && Time < Intro + 2.5f ? Lens : (Vector3?)null;
                Games[i].Human[0] = Think(i);
                Games[i].Tick();
            }
            Apart();
        }

        // ---------------------------------------------------------------- what each one does

        PlayerInput Think(int i)
        {
            GameSim g = Games[i];
            Player p = At(i);
            Mind b = minds[i];
            PlayerInput o = default;
            b.Since += GameSim.Dt;
            if (p.Act == Act.Gather) { o.Shoot = !p.Released && p.Meter + 1.5f * GameSim.Dt / p.MeterDur < b.ReleaseAt; return o; }
            if (p.Act == Act.Hang) { o.Stick = p.T < 0.5f ? Vector2.UnitY : Vector2.Zero; return o; }
            if (!p.CanAct) return o;
            if (g.Holder != p)
            {
                b.Ready = b.Driving = b.Queued = false;
                Fetch(i, ref o);
                return o;
            }
            if (i == 0 && Time < Intro + 2.5f) return o;
            if (!b.Ready) Plan(i);
            bool finish = b.Shot != Shot.Three && b.Shot != Shot.Mid;
            if (b.Driving) { Finish(i, ref o); return o; }

            float far = M.FlatDist(p.Pos, b.Spot);
            if (far > 0.3f && b.Since < 7)
            {
                Go(i, b.Spot, ref o, 5);
                if (!b.Moved && far < 2.4f && p.Speed > 1.5f) { b.Moved = true; Shake(p, ref o); }
                return o;
            }
            b.Wait -= GameSim.Dt;
            b.Queued = finish && b.Wait <= 0;
            if (b.Wait > 0 || p.Speed > 0.6f) return o;
            // One at a time at the rim, and shots far enough apart that the balls do not meet there.
            if (Time - lastShot < (finish ? 0.9f : 0.7f) || finish && Busy(i) || Crowd(i) > (finish ? 0 : 1) && b.Since < 9) return o;
            lastShot = Time;
            if (finish) { b.Driving = true; b.Queued = false; b.Since = 0; return o; }
            o.Shoot = true;
            Taken[i, (int)b.Shot]++;
            return o;
        }

        void Plan(int i)
        {
            Player p = At(i);
            Mind b = minds[i];
            float[] likes = Likes[(int)p.Build.Archetype];
            float r = rng.Next();
            int s = 0;
            while (s < 4 && (r -= likes[s]) >= 0) s++;
            while (likes[s] <= 0) s = (s + 4) % 5;
            b.Shot = (Shot)s;
            // Close enough to go straight back up with a rebound, or not.
            if (b.Shot == Shot.PutBack && Court.DistToRim(p.Pos) > 3.5f) b.Shot = Shot.Dunk;
            if (b.Shot == Shot.Dunk && !CanDunk(i)) b.Shot = Shot.Layup;
            b.Ready = true;
            b.Driving = false;
            b.Since = 0;
            b.Moved = !rng.Chance(likes[5]);
            b.Wait = rng.Range(0.15f, 0.6f);
            // Mostly in the green, with enough misses to be worth rebounding.
            b.ReleaseAt = 1 + rng.Gauss() * M.Lerp(0.12f, 0.045f, (p.Build.R.Mid + p.Build.R.Three) / 198f);
            b.Spot = b.Shot == Shot.PutBack ? M.Flat(p.Pos) : Spot(i, b.Shot);
        }

        bool CanDunk(int i)
        {
            Player p = At(i);
            return p.Build.R.Dunk >= 40 && p.StandReach + p.Leap + 0.12f > Court.RimY;
        }

        /// <summary>Somewhere that suits the shot, away from where the others are and are going.</summary>
        Vector3 Spot(int i, Shot s)
        {
            Vector3 best = default;
            float most = float.MinValue;
            for (int k = 0; k < 10; k++)
            {
                float a = rng.Range(-1.25f, 1.25f), d = s == Shot.Three ? rng.Range(7.1f, 7.6f) : s == Shot.Mid ? rng.Range(4.2f, 5.6f) : rng.Range(5.8f, 7.2f);
                Vector3 at = new Vector3(MathF.Sin(a) * d, 0, MathF.Cos(a) * d);
                // The corners are closer in than the top of the arc.
                at.X = M.Clamp(at.X, -7.1f, 7.1f);
                float room = 4;
                for (int j = 0; j < Games.Length; j++)
                {
                    if (j == i) continue;
                    room = MathF.Min(room, M.FlatDist(at, At(j).Pos));
                    if (minds[j].Ready) room = MathF.Min(room, M.FlatDist(at, minds[j].Spot));
                }
                float v = room - M.FlatDist(at, At(i).Pos) * 0.15f;
                if (v > most) { most = v; best = at; }
            }
            return best;
        }

        /// <summary>Someone else is at the rim, or is in line ahead of this player.</summary>
        bool Busy(int i)
        {
            for (int j = 0; j < Games.Length; j++)
                if (j != i && i != Star && minds[j].Queued && (j == Star || minds[j].Since > minds[i].Since)) return true;
            for (int j = 0; j < Games.Length; j++)
                if (j != i && (AtRim(j) || Court.DistToRim(At(j).Pos) < 1.4f && Games[j].Ball.State != BallState.Held)) return true;
            return false;
        }

        /// <summary>How many others are already under the basket.</summary>
        int Crowd(int i)
        {
            int n = 0;
            for (int j = 0; j < Games.Length; j++) if (j != i && (minds[j].Driving || Court.DistToRim(At(j).Pos) < 2.6f)) n++;
            return n;
        }

        void Finish(int i, ref PlayerInput o)
        {
            GameSim g = Games[i];
            Player p = At(i);
            Mind b = minds[i];
            float d = Court.DistToRim(p.Pos);
            Go(i, new Vector3(0, 0, 0.6f), ref o, b.Shot == Shot.Layup ? 3.5f : 0);
            bool dunk = b.Shot != Shot.Layup && g.CanDunk(p) && d < MathF.Max(1.6f, g.DunkRange(p) - 0.5f);
            // Too tired, or the run went wrong: lay it in instead.
            if (!dunk && !(d < (b.Shot == Shot.Layup ? 3.1f : 1.5f)) || p.Prev.Stick.Length() > 0.5f) return;
            o.Sprint = dunk;
            // Stick down is a show-off dunk when the player has one.
            bool show = dunk && b.Shot == Shot.Dunk && p.Build.Archetype != Archetype.GlassCleaner && rng.Chance(p.Build.Archetype == Archetype.HiFlyer ? 0.85f : 0.45f);
            o.Stick = new Vector2(0, show ? -1 : 1);
            Taken[i, (int)(dunk ? b.Shot : Shot.Layup)]++;
            b.Driving = false;
        }

        void Shake(Player p, ref PlayerInput o)
        {
            Vector3 side = p.RightDir * (rng.Chance(0.5f) ? 1 : -1);
            o.Stick = new Vector2(1, 0);
            o.StickWorld = new Vector2(side.X, side.Z);
        }

        void Fetch(int i, ref PlayerInput o)
        {
            GameSim g = Games[i];
            Ball ball = g.Ball;
            Player p = At(i);
            if (ball.State == BallState.Shot && ball.Age < 0.45f) return;
            Vector3 to = ball.State == BallState.Shot ? new Vector3(0, 0, 1.3f) : ball.PredictAt(ball.Pos.Y > 1.9f ? 1.9f : 0.5f);
            to.Y = 0;
            if (Court.DistToRim(to) < 0.5f) to.Z = 0.5f;
            Go(i, to, ref o, p.Build.Archetype == Archetype.GlassCleaner ? 1 : 3.2f);
            // Big men and leapers go up and get a miss. The rest wait for it to come down.
            bool jumps = p.Build.R.DefReb > 60 || p.Build.R.Vertical > 80;
            if (jumps && g.Rebounding && g.Spare(p) is > 0.05f and < 0.27f && M.FlatDist(p.Pos + p.Vel * 0.3f, ball.PredictAt(p.StandReach + p.Leap * 0.65f)) < 1.2f) o.Lob = !p.Prev.Lob;
        }

        /// <summary>Walk or run there, going round anyone in the way.</summary>
        void Go(int i, Vector3 to, ref PlayerInput o, float sprintBeyond)
        {
            Player p = At(i);
            Vector3 d = M.Flat(to - p.Pos);
            float l = d.Length();
            if (l < 0.12f) return;
            d = d / l * MathF.Min(M.Clamp01(l * 2.2f), M.Clamp01(MathF.Sqrt(26 * l) / 6));
            for (int j = 0; j < Games.Length; j++)
            {
                if (j == i) continue;
                Vector3 off = M.Flat(p.Pos - At(j).Pos);
                float near = off.Length();
                if (near > 1.7f || near < 0.01f || near > l + 0.8f) continue;
                Vector3 n = off / near, side = new Vector3(-n.Z, 0, n.X);
                if (Vector3.Dot(side, d) < 0) side = -side;
                d += (n * 0.6f + side * 0.5f) * ((1.7f - near) / 1.7f) * M.Clamp01(0.3f - Vector3.Dot(n, d));
            }
            if (d.Length() > 1) d = Vector3.Normalize(d);
            o.Move = new Vector2(d.X, d.Z);
            o.Sprint = l > sprintBeyond;
        }

        // ---------------------------------------------------------------- sharing one court

        static bool Flying(Player p) => p.Act == Act.Layup || p.Act == Act.Dunk || p.Act == Act.Hang;

        /// <summary>The games do not know about each other, so bodies and balls are kept from passing through each other here.</summary>
        void Apart()
        {
            const float r = 0.72f;
            for (int i = 0; i < Games.Length; i++)
                for (int j = 0; j < Games.Length; j++)
                {
                    if (i == j) continue;
                    Player a = At(i), b = At(j);
                    Ball ball = Games[i].Ball, other = Games[j].Ball;
                    if (ball.State == BallState.Loose) ball.Glance(b.Pos, b.Build.Height * 0.9f, 0.19f, M.Flat(b.Vel));
                    if (j < i) continue;
                    Vector3 d = M.Flat(b.Pos - a.Pos);
                    float l = d.Length();
                    if (l < r && l > 1e-3f && !(Flying(a) && Flying(b)) && MathF.Abs(a.Pos.Y - b.Pos.Y) < 1.2f)
                    {
                        float mine = Flying(a) ? 0 : Flying(b) ? 1 : 0.5f;
                        Vector3 push = d / l * (r - l);
                        a.Pos -= push * mine;
                        b.Pos += push * (1 - mine);
                    }
                    if (ball.State == BallState.Held || other.State == BallState.Held) continue;
                    Vector3 n = other.Pos - ball.Pos;
                    float gap = n.Length();
                    if (gap >= Court.BallR * 2 || gap < 1e-3f) continue;
                    n /= gap;
                    float close = Vector3.Dot(ball.Vel - other.Vel, n);
                    if (close <= 0) continue;
                    ball.Vel -= n * close * 0.85f;
                    other.Vel += n * close * 0.85f;
                }
        }
    }
}
