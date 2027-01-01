using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>CPU players. They only produce controller input, so they play by exactly the same rules as a person.</summary>
    sealed class Cpu
    {
        sealed class Brain
        {
            public float NextThink, ReleaseAt, SpotUntil, CutUntil, JumpAt = -1, GoUpAt = -1, DriveUntil, ProbeSide = 1, NextSteal;
            public Vector3 SpotAt, Seen;
            public int JumpFor = -1;
        }

        readonly GameSim g;
        readonly Brain[] brains;
        readonly float react, timing, nerve;

        public Cpu(GameSim sim)
        {
            g = sim;
            brains = new Brain[sim.Players.Length];
            for (int i = 0; i < brains.Length; i++) brains[i] = new Brain();
            Difficulty d = sim.Config.Difficulty;
            react = d == Difficulty.Rookie ? 0.38f : d == Difficulty.Pro ? 0.24f : 0.14f;   // seconds behind the play
            timing = d == Difficulty.Rookie ? 0.17f : d == Difficulty.Pro ? 0.13f : 0.095f; // spread on shot release
            nerve = d == Difficulty.Rookie ? 0.7f : d == Difficulty.Pro ? 1 : 1.2f;           // how often it gambles
        }

        public PlayerInput Think(Player p)
        {
            Brain b = brains[p.Id];
            PlayerInput i = default;
            Ball ball = g.Ball;
            if (ball.State == BallState.Held && ball.Holder == p.Id) Offense(p, b, ref i);
            else if (ball.State == BallState.Loose || ball.State == BallState.Shot) Rebound(p, b, ref i);
            else if (g.Possession == p.Team) OffBall(p, b, ref i);
            else Defend(p, b, ref i);
            return i;
        }

        static void Go(Player p, Vector3 to, ref PlayerInput i, float sprintBeyond = 99)
        {
            Vector3 d = M.Flat(to - p.Pos);
            float l = d.Length();
            if (l < 0.12f) return;
            // Ease off early enough to stop there.
            d = d / l * MathF.Min(M.Clamp01(l * 2.2f), M.Clamp01(MathF.Sqrt(26 * l) / 6));
            i.Move = new Vector2(d.X, d.Z);
            i.Sprint = l > sprintBeyond;
        }

        static void Stick(Player p, ref PlayerInput i, float x, float y, Vector3 world)
        {
            i.Stick = new Vector2(x, y);
            i.StickWorld = new Vector2(world.X, world.Z);
        }

        /// <summary>The simulation swapped ends: remembered spots move with it and old plans are dropped.</summary>
        public void Turn()
        {
            foreach (Brain b in brains)
            {
                b.SpotAt = Court.Turn(b.SpotAt); b.Seen = Court.Turn(b.Seen);
                b.SpotUntil = b.CutUntil = b.DriveUntil = 0;
            }
        }

        public PlayerInput Inbound(Player p)
        {
            PlayerInput i = default;
            Go(p, GameSim.InboundSpot, ref i, 2);
            float wait = g.Time - g.InboundAt;
            if (wait < 0.9f || M.FlatDist(p.Pos, GameSim.InboundSpot) > 0.6f && wait < 5 || !p.CanAct) return i;
            Player best = null;
            float most = -99;
            for (int k = 0; g.MateAt(p, k) is Player m; k++)
            {
                float v = MathF.Min(Open(m), 3) - M.FlatDist(m.Pos, p.Pos) * 0.15f + (m.Id == g.Outlet ? 2 : 0) - (LaneClear(p, m) ? 0 : 3);
                if (m.OnFeet && v > most) { most = v; best = m; }
            }
            if (best != null && (most > 1 || wait > 3.5f)) PassTo(p, best, ref i);
            return i;
        }

        public PlayerInput FreeThrow(Player p, float held)
        {
            Brain b = brains[p.Id];
            if (p.Act == Act.Gather) return new PlayerInput { Shoot = p.Meter + 1.5f * GameSim.Dt / p.MeterDur < b.ReleaseAt };
            if (held < 0.9f || p.Prev.Shoot || !p.CanAct) return default;
            b.ReleaseAt = 1 + g.Rng.Gauss() * timing * 1.1f;
            return new PlayerInput { Shoot = true };
        }

        /// <summary>Bringing the ball up. Returns false once it is time to run the offense.</summary>
        bool BringUp(Player p, Brain b, ref PlayerInput i)
        {
            if (!g.Config.Full || p.Pos.Z < 10.5f || g.Time < b.DriveUntil) return false;
            g.PossessionStart = g.Time;
            int back = 0;
            foreach (Player o in g.Opponents(p)) if (o.Pos.Z < p.Pos.Z + 0.5f && o.OnFeet) back++;
            if (back == 0) { b.DriveUntil = g.Time + 5; return false; }   // nobody home
            Go(p, new Vector3(p.Pos.X * 0.7f, 0, 7.4f), ref i, 0.5f);
            if (g.Time < b.NextThink) return true;
            b.NextThink = g.Time + 0.35f;
            for (int k = 0; g.MateAt(p, k) is Player m; k++)
            {
                float ahead = p.Pos.Z - m.Pos.Z;
                if (ahead < 5 || M.FlatDist(m.Pos, p.Pos) > 15 || Open(m) < 2.5f || !LaneClear(p, m) || !g.Rng.Chance(0.5f)) continue;
                PassTo(p, m, ref i);
                return true;
            }
            if (Open(p) < 1.6f && p.MoveCooldown <= 0 && g.Rng.Chance(0.4f)) Move(p, b, ref i);
            return true;
        }

        // ---------------------------------------------------------------- with the ball

        float ShotValue(Player p, float contest)
        {
            float green = g.GreenWindow(p, contest);
            float pGreen = M.Clamp01(green / timing * 0.8f);
            return (pGreen + (1 - pGreen) * g.MakeChance(p, contest, timing * 0.6f)) * g.Points(p.Pos) / (g.Config.Full ? 2f : 1f);
        }

        void Offense(Player p, Brain b, ref PlayerInput i)
        {
            b.JumpAt = -1;
            if (p.Act == Act.Gather)
            {
                i.Shoot = p.Meter + 1.5f * GameSim.Dt / p.MeterDur < b.ReleaseAt;
                return;
            }
            if (!p.CanAct) return;
            float d = Court.DistToRim(p.Pos), clock = g.Time - g.PossessionStart;

            if (g.NeedsClear)
            {
                Vector3 dir = M.Norm(M.Flat(p.Pos) + new Vector3(0, 0, 2.5f), Vector3.UnitZ);
                Go(p, dir * 7.7f, ref i, 0.5f);
                if (!g.Rng.Chance(0.012f)) return;
                for (int k = 0; g.MateAt(p, k) is Player m; k++)
                    if (Court.BeyondArc(m.Pos) && LaneClear(p, m)) { PassTo(p, m, ref i); break; }
                return;
            }

            if (BringUp(p, b, ref i)) return;
            float contest = g.Contest(p);
            bool driving = g.Time < b.DriveUntil;
            if (driving)
            {
                Go(p, Vector3.Zero, ref i, 0.5f);
                float help = Crowd(p);
                Player mate = null;
                for (int k = 0; g.MateAt(p, k) is Player m; k++) if (LaneClear(p, m) && (mate == null || Open(m) > Open(mate))) mate = m;
                if (d < g.DunkRange(p) * 0.92f && g.CanDunk(p) && (help < 0.55f || p.Build.R.Dunk > 78 && g.Rng.Chance(0.4f)))
                {
                    Stick(p, ref i, 0, g.OpenLane(p) ? -1 : 1, -p.Forward);
                    b.DriveUntil = 0;
                }
                else if (d < 2.7f)
                {
                    if (contest > 0.6f && mate != null && Open(mate) > 2.2f && g.Rng.Chance(0.5f)) PassTo(p, mate, ref i);
                    else { i.Sprint = false; Stick(p, ref i, 0, 1, p.Forward); }
                    b.DriveUntil = 0;
                }
                else if (help > 0.75f && g.Rng.Chance(0.03f) && p.MoveCooldown <= 0) Move(p, b, ref i);
                return;
            }

            // Probe around the arc and keep the dribble alive.
            float ang = MathF.Atan2(p.Pos.X, p.Pos.Z) + b.ProbeSide * 0.25f;
            if (MathF.Abs(ang) > 1.1f) b.ProbeSide = -MathF.Sign(ang);
            float ring = p.Build.R.Three > 65 ? 7.1f : 6.0f;
            Go(p, new Vector3(MathF.Sin(ang), 0, MathF.Cos(ang)) * ring, ref i);
            i.Move *= 0.55f;

            if (g.Time < b.NextThink || clock < 0.6f) return;
            b.NextThink = g.Time + g.Rng.Range(0.22f, 0.45f);
            float need = M.Lerp(1.02f, 0.45f, (clock - 2) / 11f);
            if (g.Config.Full && g.ShotClock < 4 || g.Config.Full && g.GameClock < 3) need = 0.15f;

            float shot = ShotValue(p, contest);
            Player t = null;
            float pass = 0;
            for (int k = 0; g.MateAt(p, k) is Player m; k++)
            {
                float v = !m.OnFeet || !LaneClear(p, m) ? 0 : ShotValue(m, g.Contest(m)) * 0.92f;
                if (Court.DistToRim(m.Pos) < 2.6f && Open(m) > 1.4f) v = 1.05f;
                if (g.CallFor >= 0 && g.Time < g.CallUntil && m.Id == g.CallFor) v += 0.7f;
                if (t == null || v > pass) { t = m; pass = v; }
            }
            float lane = g.OpenLane(p) ? 1 : 0.35f;
            float drive = (0.62f + 0.55f * lane) * M.Lerp(0.65f, 1.12f, (p.Build.R.Layup + p.Build.R.Speed + p.Build.R.Handles) / 297f);

            if (t != null && t.Build.R.Dunk >= 70 && Court.DistToRim(t.Pos) < 4.6f && Open(t) > 1.6f && d > 3.5f && g.Rng.Chance(0.35f)) { oop = p.Id; oopAt = g.Time; }
            if (oop == p.Id && g.Time - oopAt < 0.2f) { i.Lob = !p.Prev.Lob; b.NextThink = g.Time; return; }

            if (shot >= need && shot >= drive * 0.9f && shot >= pass)
            {
                i.Shoot = !p.Prev.Shoot;
                b.ReleaseAt = 1 + g.Rng.Gauss() * timing * M.Lerp(1.25f, 0.8f, g.ShotRating(p) / 99f);
            }
            else if (pass >= need * 0.85f && pass > drive) PassTo(p, t, ref i);
            else if (drive >= need * 0.8f || clock > 9) { b.DriveUntil = g.Time + 2.2f; }
            else if (g.Rng.Chance(0.35f)) Move(p, b, ref i);
            else if (g.Rng.Chance(0.25f)) i.Screen = true;
            else if (t != null && g.Rng.Chance(0.5f) && LaneClear(p, t)) PassTo(p, t, ref i);
        }

        /// <summary>An icon pass, the same way a person picks a receiver.</summary>
        void PassTo(Player p, Player t, ref PlayerInput i)
        {
            int k = 0;
            while (g.MateAt(p, k) != t) k++;
            i.Icon = true;
            if (k == 0) i.Pass = !p.Prev.Pass;
            else if (k == 1) i.Bounce = !p.Prev.Bounce;
            else if (k == 2) i.Shoot = !p.Prev.Shoot;
            else i.Lob = !p.Prev.Lob;
        }

        int oop = -1;
        float oopAt = -9;

        void Move(Player p, Brain b, ref PlayerInput i)
        {
            float r = g.Rng.Next();
            b.ProbeSide = -b.ProbeSide;
            Vector3 side = p.RightDir * -p.Hand;
            if (r < 0.6f) Stick(p, ref i, -p.Hand, 0, side);
            else if (r < 0.8f) Stick(p, ref i, 0, -1, -p.Forward);
            else Stick(p, ref i, -p.Hand, -1, Vector3.Normalize(side - p.Forward));
            if (r < 0.6f && g.Rng.Chance(0.55f)) b.DriveUntil = g.Time + 2.2f;
            i.Sprint = false;
        }

        float Open(Player p)
        {
            float best = 99;
            foreach (Player o in g.Players) if (o.Team != p.Team && o.OnFeet) best = MathF.Min(best, M.FlatDist(o.Pos, p.Pos));
            return best;
        }

        /// <summary>How many bodies are between the player and the rim, weighted by how close they are.</summary>
        float Crowd(Player p)
        {
            float c = 0;
            foreach (Player o in g.Players)
            {
                if (o.Team == p.Team || !o.OnFeet) continue;
                float d = M.SegDist(o.Pos, p.Pos, Vector3.Zero, out float t);
                if (t > 0.05f) c = MathF.Max(c, M.Clamp01(1.3f - d));
            }
            return c;
        }

        bool LaneClear(Player a, Player t)
        {
            foreach (Player o in g.Players)
                if (o.Team != a.Team && o.OnFeet && M.SegDist(o.Pos, a.Pos, t.Pos, out float s) < 0.75f && s > 0.08f && s < 0.97f) return false;
            return true;
        }

        // ---------------------------------------------------------------- without the ball

        void OffBall(Player p, Brain b, ref PlayerInput i)
        {
            Ball ball = g.Ball;
            if (ball.State == BallState.Pass && ball.Target == p.Id) { if (ball.Age > 0.12f) Go(p, ball.PassTo, ref i, 2); return; }
            Player h = g.Holder;
            if (h == null || !p.CanAct) return;
            if (h.Id == g.Inbounder && p.Id == g.Outlet) { Go(p, new Vector3(p.Pos.X * 0.3f, 0, Court.Length - 3.5f), ref i, 2); return; }

            if (g.ScreenFor == h.Id && g.Time < g.ScreenUntil && g.Mate(h) == p)
            {
                Player guard = null;
                foreach (Player o in g.Players)
                    if (o.Team != p.Team && (guard == null || M.FlatDist(o.Pos, h.Pos) < M.FlatDist(guard.Pos, h.Pos))) guard = o;
                if (guard != null)
                {
                    Vector3 side = M.Right(M.Yaw(-h.Pos)) * (Vector3.Dot(p.Pos - guard.Pos, M.Right(M.Yaw(-h.Pos))) >= 0 ? 1 : -1);
                    Vector3 at = guard.Pos + side * 0.78f;
                    if (M.FlatDist(at, p.Pos) > 0.3f) Go(p, at, ref i, 2.5f);
                    else if (g.ScreenUntil - g.Time < 1.4f) { b.CutUntil = g.Time + 1.5f; g.ScreenFor = -1; }
                    return;
                }
            }
            if (g.Time < b.CutUntil)
            {
                Vector3 to = M.Norm(M.Flat(p.Pos), Vector3.UnitZ) * 1.4f;
                Go(p, to, ref i, 1);
                if (M.FlatDist(p.Pos, to) < 0.5f) b.CutUntil = 0;
                return;
            }
            if (g.Time > b.SpotUntil)
            {
                if (g.Rng.Chance(0.28f) && !g.NeedsClear && Court.DistToRim(p.Pos) > 3 && !MateCutting(p)) { b.CutUntil = g.Time + 1.6f; b.SpotUntil = b.CutUntil; return; }
                b.SpotUntil = g.Time + g.Rng.Range(1.8f, 3.4f);
                float r = p.Build.R.Three > 60 ? 7.15f : 4.6f, bestS = -99;
                for (int k = -2; k <= 2; k++)
                {
                    float a = k * 0.66f;
                    Vector3 at = new Vector3(M.Clamp(MathF.Sin(a) * r, -7.2f, 7.2f), 0, MathF.Max(0.4f, MathF.Cos(a) * r));
                    float s = MathF.Min(M.FlatDist(at, h.Pos), 6) + g.Rng.Range(0, 1.5f) - M.FlatDist(at, p.Pos) * 0.15f;
                    foreach (Player o in g.Players)   // keep off the spot another teammate has picked
                        if (o.Team == p.Team && o != p && o != h) s -= MathF.Max(0, 4.5f - M.FlatDist(brains[o.Id].SpotAt, at)) * 1.5f;
                    if (s > bestS) { bestS = s; b.SpotAt = at; }
                }
            }
            Go(p, b.SpotAt, ref i, 4);
        }

        bool MateCutting(Player p)
        {
            foreach (Player o in g.Players) if (o.Team == p.Team && o != p && brains[o.Id].CutUntil > g.Time) return true;
            return false;
        }

        void Rebound(Player p, Brain b, ref PlayerInput i)
        {
            Ball ball = g.Ball;
            bool early = ball.State == BallState.Shot && ball.Age < react + 0.15f;
            if (early)
            {
                // Finish a contest that was already decided.
                if (b.JumpAt > 0 && g.Time >= b.JumpAt) { b.JumpAt = -1; i.Lob = !p.Prev.Lob; }
                return;
            }
            b.JumpAt = -1;
            Vector3 to = ball.State == BallState.Shot
                ? M.Norm(M.Flat(-ball.Vel), Vector3.UnitZ) * -0.9f + new Vector3(p.Team * 0.5f - 0.25f, 0, 1.0f)
                : ball.PredictAt(1.9f);
            // One player chases the ball down; the others hold a spot unless it is close.
            float mine = M.FlatDist(p.Pos, to);
            bool chase = true;
            foreach (Player o in g.Players) if (o.Team == p.Team && o != p && mine > M.FlatDist(o.Pos, to) + 0.5f) chase = false;
            chase |= mine < (g.Players.Length > 4 ? 2.4f : 3.5f);
            if (chase) Go(p, to, ref i, 1.2f); else Go(p, to + M.Norm(M.Flat(p.Pos - to), Vector3.UnitZ) * 3.5f, ref i);
            // Reads the bounce like a person would, instead of leaving the floor the instant it is catchable.
            if (!g.Rebounding) b.GoUpAt = -1;
            else if (b.GoUpAt < 0) b.GoUpAt = g.Rng.Chance(0.25f + p.Build.R.DefReb / 220f) ? g.Time + react * g.Rng.Range(0.1f, 0.9f) : 9e9f;
            // Loads up in time to meet it near the top of the jump. Too late for that, they stay down and reach.
            if (g.Rebounding && g.Time >= b.GoUpAt && p.CanAct && g.Spare(p) is > 0.05f and < 0.27f
                && M.FlatDist(p.Pos + p.Vel * 0.3f, ball.PredictAt(p.StandReach + p.Leap * 0.65f)) < 1.2f) i.Lob = !p.Prev.Lob;
        }

        // ---------------------------------------------------------------- defense

        bool Press(Player p)
        {
            int behind = g.Score[1 - p.Team] - g.Score[p.Team];
            return g.Quarter >= 4 && g.GameClock < 75 && behind > 0 && behind < 13;
        }

        void Defend(Player p, Brain b, ref PlayerInput i)
        {
            Player man = null;
            foreach (Player o in g.Opponents(p)) if (o.Slot == p.Guards) man = o;
            if (man == null) return;
            Player h = g.Holder;
            b.Seen += (man.Pos + man.Vel * 0.18f - b.Seen) * M.Clamp01(GameSim.Dt / react * 1.6f);
            if (M.FlatDist(b.Seen, man.Pos) > 4) b.Seen = man.Pos;

            float manD = Court.DistToRim(b.Seen);
            Vector3 toRim = M.Norm(M.Flat(-b.Seen), -Vector3.UnitZ);
            bool on = h == man;
            float gap = on ? (manD > 7.8f ? 1.7f : 1.35f + (99 - man.Build.R.Three) / 110f) : M.Clamp(manD * 0.32f, 0.9f, 2.4f);
            Vector3 at = b.Seen + toRim * MathF.Min(gap, manD * 0.7f);
            if (!on && h != null) at += M.Norm(M.Flat(h.Pos - at), Vector3.Zero) * 0.5f;

            // Fall back and pick the ball up near half court, unless the game is slipping away.
            if (g.Config.Full && b.Seen.Z > 11 && !Press(p)) at = new Vector3(b.Seen.X * 0.6f, 0, on ? 8.5f : 4.5f);

            // Help: the ball handler has beaten their own defender.
            bool help = false;
            if (!on && h != null && Court.DistToRim(h.Pos) < (g.Config.Full ? 7.5f : 5.5f))
            {
                Player first = null;
                foreach (Player o in g.Players) if (o.Team == p.Team && o.Guards == h.Slot) first = o;
                bool nearest = true;   // one helper is enough; everyone else stays home
                foreach (Player o in g.Players)
                    if (o.Team == p.Team && o != p && o != first && o.OnFeet && Court.DistToRim(o.Pos) < Court.DistToRim(p.Pos)) nearest = false;
                if (nearest && (g.Config.Full && h.Speed > 3 && g.OpenLane(h) || first == null || !first.OnFeet || Court.DistToRim(first.Pos) > Court.DistToRim(h.Pos) + 0.2f))
                {
                    help = true;
                    at = M.Norm(M.Flat(h.Pos), Vector3.UnitZ) * 1.15f;
                }
            }
            Go(p, at, ref i, on ? 1.5f : help ? 0.8f : 2.2f);
            i.Stance = on && M.FlatDist(p.Pos, man.Pos) < 3 && !i.Sprint;
            if (h == null || !p.CanAct || h.Id == g.Inbounder) return;
            float dist = M.FlatDist(p.Pos, h.Pos);

            // Contest a jump shot or meet a finish at the rim.
            bool rising = h.Act == Act.Gather || h.Act == Act.Layup || h.Act == Act.Dunk;
            if (!rising && h.Act != Act.PumpFake) { b.JumpFor = -1; b.JumpAt = -1; }
            if (rising && b.JumpFor != h.Id && dist < (h.Act == Act.Gather ? 2.3f : 3.2f))
            {
                b.JumpFor = h.Id;
                float def = (h.Act == Act.Gather ? p.Build.R.Perimeter : p.Build.R.Interior) / 99f;
                float up = h.Act == Act.Gather ? h.MeterDur * 0.85f : h.Dur * 0.8f;
                bool go = g.Rng.Chance((0.35f + 0.45f * def) * nerve);
                b.JumpAt = go ? g.Time + MathF.Max(0.05f, up - h.T - 0.3f + MathF.Abs(g.Rng.Gauss()) * react * 0.6f) : -1;
            }
            if (rising && dist < 2.6f)
            {
                i.Stick = new Vector2(0, 1);
                if (h.Act == Act.Gather && dist > 0.8f) Go(p, h.Pos + M.Norm(M.Flat(p.Pos - h.Pos), Vector3.UnitZ) * 0.95f, ref i);
            }
            if (b.JumpAt > 0 && g.Time >= b.JumpAt) { b.JumpAt = -1; i.Lob = !p.Prev.Lob; return; }

            // Pick a moment to reach, or plant for a charge when a driver is coming straight on.
            if ((on || help) && dist < 1.25f && !rising && g.Time > b.NextSteal)
            {
                b.NextSteal = g.Time + g.Rng.Range(0.9f, 2.6f) / nerve;
                if (g.Rng.Chance(0.25f + p.Build.R.Steal / 200f)) i.Shoot = !p.Prev.Shoot;
            }
            if (help && h.Sprinting && dist < 2.2f && dist > 1.1f && g.Rng.Chance(0.06f * nerve)) i.Bounce = !p.Prev.Bounce;
        }
    }
}
