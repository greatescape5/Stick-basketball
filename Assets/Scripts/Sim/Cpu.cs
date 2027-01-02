using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>CPU players. They only produce controller input, so they play by exactly the same rules as a person.</summary>
    sealed class Cpu
    {
        /// <summary>What a ball handler means to do with this touch.</summary>
        enum Plan { Read, PickAndRoll, GiveAndGo, Iso, Post }

        sealed class Brain
        {
            // This touch: when it began, how long to hold the ball before a jump shot, and what has been tried so far.
            public float TouchAt, HeldAt = -9, Settle, Patience, GoAt;
            public int Moves;
            public Plan Plan;
            public bool Called;
            /// <summary>Where a drive bends round a screen, until the handler is past it.</summary>
            public Vector3? Via;

            public float NextThink, ReleaseAt, SpotUntil, CutUntil, JumpAt = -1, GoUpAt = -1, DriveUntil, ProbeSide = 1, NextSteal;
            public Vector3 SpotAt, Seen;
            public int JumpFor = -1;

            // On the ball: what this defender is trying right now.
            public Look Look;
            public float LookUntil;
            public int Side = 1, Hands = 2;
            public bool Deny;
            /// <summary>Running out at a catch with a hand up, and swiping at a big man from the next player over, until these times.</summary>
            public float CloseUntil, DigUntil, NextDig;

            // Off the ball: the teammate this player is screening for, or the one screening for them.
            public int PickFor = -1, PickFrom = -1;
            public float PickUntil, PickSet;

            /// <summary>This shot: what they decided to do about the rebound.</summary>
            public Board Board;
        }

        /// <summary>Watch: follow the ball. Seal: put a body on someone. Long: wait at the elbow for a long bounce. Crash: go in for it. Back: stay out as the safety.</summary>
        enum Board { None, Watch, Seal, Long, Crash, Back }

        /// <summary>
        /// Contain: in front, an arm's length off. Press: right up on them. Jab: lunge at the ball and recover. Sag: back off and dare the shot.
        /// Shade: sit on the strong hand and give up the other side.
        /// </summary>
        internal enum Look { Contain, Press, Jab, Sag, Shade }

        /// <summary>How a defender likes to play. The first five are how often they choose each Look on the ball. The rest multiply how often they do something.</summary>
        sealed class Style
        {
            public float Contain, Press, Jab, Sag, Shade;
            /// <summary>Step into the passing lane off the ball, 0 to 1.</summary>
            public float Deny;
            /// <summary>Go for the ball, jump at shots, and plant for a charge.</summary>
            public float Reach = 1, Swat = 1, Charge = 1;
            /// <summary>Stay near the rim instead of out with their own player, 0 to 1.</summary>
            public float Anchor;
            /// <summary>Play with the hands up, 0 to 1.</summary>
            public float Tall;
        }

        static readonly Style[] Styles =
        {
            // Playmaker: a pickpocket. Jabs at the ball and jumps passing lanes, and gets beaten for it sometimes.
            new Style { Contain = 2, Press = 1, Jab = 4, Sag = 1, Shade = 1, Deny = 0.6f, Reach = 1.7f, Swat = 0.6f, Charge = 0.6f },
            // Sharpshooter: saves their legs. Stays back, stays down and puts a hand up.
            new Style { Contain = 4, Press = 0.3f, Jab = 0.4f, Sag = 4, Shade = 1, Deny = 0.1f, Reach = 0.5f, Swat = 0.5f, Charge = 1.2f, Tall = 0.3f },
            // Slasher: quick feet, short memory. Presses in bursts and looks to run.
            new Style { Contain = 2, Press = 3, Jab = 3, Sag = 1, Shade = 0.5f, Deny = 0.5f, Reach = 1.2f, Swat = 1, Charge = 0.5f },
            // Hi-Flyer: gives a step to bait the shot, then goes and gets it.
            new Style { Contain = 2, Press = 0.7f, Jab = 1, Sag = 4, Shade = 0.5f, Deny = 0.3f, Reach = 0.7f, Swat = 1.45f, Charge = 0.3f, Anchor = 0.2f },
            // Lockdown: in your shirt the whole way, on your good hand.
            new Style { Contain = 1, Press = 5, Jab = 1.5f, Sag = 0.2f, Shade = 4, Deny = 0.8f, Reach = 1.3f, Swat = 1, Charge = 1 },
            // Glass Cleaner: owns the paint. Drops back, walls up with both hands, and does not reach.
            new Style { Contain = 2, Press = 0.1f, Jab = 0.2f, Sag = 5, Shade = 0.2f, Deny = 0, Reach = 0.35f, Swat = 0.85f, Charge = 1, Anchor = 0.5f, Tall = 0.7f },
            // Stretch Big: positions instead of jumping, and takes the contact.
            new Style { Contain = 4, Press = 0.4f, Jab = 0.3f, Sag = 2.5f, Shade = 0.7f, Deny = 0.1f, Reach = 0.6f, Swat = 1.15f, Charge = 2.5f, Anchor = 0.5f, Tall = 0.5f },
            // Two-Way: a bit of everything, picked to suit who they are guarding.
            new Style { Contain = 2.5f, Press = 1.5f, Jab = 1.5f, Sag = 1.5f, Shade = 1.5f, Deny = 0.4f }
        };
        static Style Of(Player p) => Styles[(int)p.Build.Archetype];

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
            timing = d == Difficulty.Rookie ? 0.14f : d == Difficulty.Pro ? 0.09f : 0.06f; // spread on shot release
            nerve = d == Difficulty.Rookie ? 0.7f : d == Difficulty.Pro ? 1 : 1.2f;           // how often it gambles
        }

        public PlayerInput Think(Player p)
        {
            Brain b = brains[p.Id];
            PlayerInput i = default;
            Ball ball = g.Ball;
            if (g.NeedsClear) clearedAt = g.Time;
            if (ball.State != BallState.Loose && ball.State != BallState.Shot) b.Board = Board.None;
            if (g.Possession != p.Team || ball.State == BallState.Held && ball.Holder == p.Id) b.PickFor = b.PickFrom = -1;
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
                b.Via = null;
                b.PickFor = b.PickFrom = -1;
                b.DigUntil = b.CloseUntil = 0;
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

        /// <summary>Shortest and longest time a player sizes things up before a jump shot, in seconds. Open catch-and-shoot looks skip it.</summary>
        const float HoldLeast = 1.3f, HoldMost = 3.0f;
        /// <summary>Seconds into a possession before a team settles for a contested shot.</summary>
        const float Hurry = 13;

        /// <summary>How far out a big man will still post up, in metres.</summary>
        const float PostRange = 5.6f;

        float clearedAt = -9;

        /// <summary>A new touch: decide how long to hold it and what to run.</summary>
        void Touch(Player p, Brain b, float clock)
        {
            Ratings r = p.Build.R;
            b.TouchAt = g.Time;
            b.Moves = 0;
            b.Called = false;
            b.Via = null;
            b.DriveUntil = 0;
            b.NextThink = g.Time + g.Rng.Range(0.25f, 0.5f);
            b.Settle = g.Rng.Range(HoldLeast, HoldMost);
            b.GoAt = g.Time + g.Rng.Range(0.9f, 2.2f);
            b.Patience = g.Rng.Range(-1.5f, 1.5f);
            // A good shooter left alone once the ball has moved may let it go in rhythm.
            if (clock > 2.5f && Court.DistToRim(p.Pos) > 4 && Open(p) > 2.3f && g.ShotRating(p) > 68 && g.Rng.Chance((g.ShotRating(p) - 45) / 90f)) b.Settle = 0.15f;

            float pick = 0.34f, give = 0.26f, iso = r.Three > r.Layup + 10 ? 0 : M.Lerp(0.05f, 0.35f, (r.Handles - 50) / 45f), x = g.Rng.Next();
            b.Plan = Court.DistToRim(p.Pos) < 4.5f ? Plan.Read : x < pick ? Plan.PickAndRoll : x < pick + give ? Plan.GiveAndGo : x < pick + give + iso ? Plan.Iso : Plan.Read;
            // Strong players who catch it on the block go to work with their back to the basket.
            if (!g.NeedsClear && Court.DistToRim(p.Pos) is > 2.8f and < PostRange && g.Rng.Chance((r.Strength - 55) / 45f))
            {
                b.Plan = Plan.Post;
                b.GoAt = g.Time + g.Rng.Range(1.1f, 2.4f);
            }
            // Caught it under the basket: go straight up.
            if (!g.NeedsClear && Court.DistToRim(p.Pos) < 3.2f && g.Contest(p) < 0.6f) b.DriveUntil = g.Time + 1.2f;
        }

        void Offense(Player p, Brain b, ref PlayerInput i)
        {
            b.JumpAt = -1;
            float clock = g.Time - MathF.Max(g.PossessionStart, clearedAt);
            if (g.Time - b.HeldAt > 0.1f) Touch(p, b, clock);
            b.HeldAt = g.Time;
            if (p.Act == Act.Gather)
            {
                i.Shoot = p.Meter + 1.5f * GameSim.Dt / p.MeterDur < b.ReleaseAt;
                return;
            }
            if (!p.CanAct) return;
            float d = Court.DistToRim(p.Pos);

            if (g.NeedsClear)
            {
                b.TouchAt = g.Time;
                b.GoAt = g.Time + 0.8f;
                Vector3 dir = M.Norm(M.Flat(p.Pos) + new Vector3(0, 0, 2.5f), Vector3.UnitZ);
                Go(p, dir * 7.7f, ref i, 0.5f);
                if (!g.Rng.Chance(0.012f)) return;
                for (int k = 0; g.MateAt(p, k) is Player m; k++)
                    if (Court.BeyondArc(m.Pos) && LaneClear(p, m)) { PassTo(p, m, ref i); break; }
                return;
            }

            if (BringUp(p, b, ref i)) { b.TouchAt = g.Time; b.GoAt = g.Time + 0.8f; return; }
            // Just brought it up the floor and the defense is not set: keep going.
            if (g.Config.Full && g.Time - b.TouchAt < 0.03f && p.Speed > 2 && b.DriveUntil < g.Time && g.OpenLane(p) && g.Rng.Chance(0.7f)) Drive(b);
            if (g.Time < b.DriveUntil) { Attack(p, b, d, ref i); return; }

            float touch = g.Time - b.TouchAt, contest = g.Contest(p);
            bool late = g.Config.Full && (g.ShotClock < 5 || g.GameClock < 4);

            if (b.Plan == Plan.Post && !late) { PostUp(p, b, d, contest, ref i); return; }
            Dribbling(p, b, touch, ref i);
            if (g.Time < b.NextThink) return;
            b.NextThink = g.Time + g.Rng.Range(0.22f, 0.45f);

            // Someone is open at the rim, or is asking for it.
            Player t = null;
            float pass = 0;
            for (int k = 0; g.MateAt(p, k) is Player m; k++)
            {
                if (!m.OnFeet || !LaneClear(p, m)) continue;
                bool under = Court.DistToRim(m.Pos) < 3 && Open(m) > 1.3f;
                if (under && g.Rng.Chance(g.Config.Full ? 0.8f : 0.45f) || g.CallFor == m.Id && g.Time < g.CallUntil && touch > 0.3f) { PassTo(p, m, ref i); return; }
                float v = ShotValue(m, Closing(m)) * 0.92f;
                if (t == null || v > pass) { t = m; pass = v; }
            }
            if (t != null && t.Build.R.Dunk >= 70 && Court.DistToRim(t.Pos) < 4.6f && Open(t) > 1.6f && d > 3.5f && g.Rng.Chance(g.Config.Full ? 0.3f : 0.12f)) { oop = p.Id; oopAt = g.Time; }
            if (oop == p.Id && g.Time - oopAt < 0.2f) { i.Lob = !p.Prev.Lob; b.NextThink = g.Time; return; }

            // Nobody between here and the rim: take it, however early it is.
            bool lane = g.OpenLane(p);
            if (touch > 0.9f && clock > 1.5f && d < 8.5f && lane && Open(p) > 1.5f && Crowd(p) < 0.2f && g.Rng.Chance(g.Config.Full ? 0.35f : 0.08f)) { Drive(b); return; }

            // A jump shot has to be earned: settled first, then open. What counts as open loosens as the possession wears on.
            float worn = M.Clamp01((clock + b.Patience - 4) / (Hurry - 4)), room = M.Lerp(2.2f, 1.25f, M.Clamp01(worn * 1.4f)) - M.Clamp01((g.ShotRating(p) - 65) / 30f) * 0.5f, need = M.Lerp(0.75f, 0.3f, worn);
            bool settled = touch >= b.Settle && clock >= 3.2f;
            float shot = ShotValue(p, Closing(p));
            if (late && (g.ShotClock < 2.5f || g.GameClock < 2 || contest < 0.5f) || settled && Open(p) >= room && shot >= need && g.Rng.Chance(b.Settle < 0.5f ? 0.9f : 0.7f))
            {
                Shoot(p, b, ref i);
                return;
            }
            if (late) { Drive(b); return; }
            if (g.Time < b.GoAt) { if (touch > 0.5f && g.Rng.Chance(0.12f)) SizeUp(p, b, ref i); return; }

            switch (b.Plan)
            {
                case Plan.PickAndRoll:
                    if (!b.Called)
                    {
                        b.Called = true;
                        i.Screen = true;
                        b.GoAt = g.Time + 0.3f;
                        return;
                    }
                    if (g.ScreenFor == p.Id && g.Time < g.ScreenUntil)
                    {
                        if (!ScreenSet(p)) return;
                        UseScreen(p, b);
                        return;
                    }
                    break;
                case Plan.GiveAndGo:
                    Player to = null;
                    for (int k = 0; g.MateAt(p, k) is Player m; k++)
                        if (m.OnFeet && LaneClear(p, m) && Court.DistToRim(m.Pos) > 4 && Open(m) > 1.2f && (to == null || Open(m) > Open(to))) to = m;
                    if (to == null) { if (touch > 3) b.Plan = Plan.Read; break; }
                    PassTo(p, to, ref i);
                    b.Plan = Plan.Read;
                    b.CutUntil = g.Time + 2.2f;
                    b.SpotUntil = b.CutUntil;
                    return;
                case Plan.Iso:
                    if (b.Moves < 2 && touch < 4) { SizeUp(p, b, ref i); return; }
                    Drive(b);
                    return;
            }

            // Nothing called, or it broke down: move it, attack, or keep working.
            b.Plan = Plan.Read;
            float drive = (lane ? g.Config.Full ? 0.5f : 0.24f : 0.08f) * M.Lerp(0.6f, 1.2f, (p.Build.R.Layup + p.Build.R.Speed + p.Build.R.Handles) / 297f) * (p.Build.R.Three > p.Build.R.Layup + 10 ? 0.5f : 1) + 0.2f * worn;
            if (t != null && pass > shot && g.Rng.Chance(0.5f)) PassTo(p, t, ref i);
            else if (g.Rng.Chance(drive)) Drive(b);
            else if (g.Rng.Chance(0.5f)) SizeUp(p, b, ref i);
            else if (t != null && touch > 2 && g.Rng.Chance(0.5f)) PassTo(p, t, ref i);
        }

        /// <summary>Back the defender down. If a second one comes, throw it to whoever they left. Otherwise turn and finish.</summary>
        void PostUp(Player p, Brain b, float d, float contest, ref PlayerInput i)
        {
            i.Stance = true;
            if (d > 2.2f) Go(p, Vector3.Zero, ref i);
            int near = 0;
            foreach (Player o in g.Opponents(p)) if (o.OnFeet && M.FlatDist(o.Pos, p.Pos) < 1.9f) near++;
            if (near > 1 && g.Time > b.NextThink)
            {
                b.NextThink = g.Time + 0.2f;
                Player free = null;
                for (int k = 0; g.MateAt(p, k) is Player m; k++) if (m.OnFeet && Open(m) > 2.2f && LaneClear(p, m) && (free == null || Open(m) > Open(free))) free = m;
                if (free != null && g.Rng.Chance(0.45f)) { i.Stance = false; PassTo(p, free, ref i); return; }
            }
            if (d > 2.4f && g.Time < b.GoAt && d < PostRange + 1) return;
            b.Plan = Plan.Read;
            Drive(b);
        }

        /// <summary>Feet while nothing is on: stand and read it first, then work along the arc.</summary>
        void Dribbling(Player p, Brain b, float touch, ref PlayerInput i)
        {
            bool waiting = b.Plan == Plan.PickAndRoll && g.ScreenFor == p.Id && g.Time < g.ScreenUntil;
            float ring = p.Build.R.Three > 65 ? 7.1f : 6.0f, d = Court.DistToRim(p.Pos);
            if (waiting || touch < b.Settle * 0.55f && d > 4.5f) return;
            float ang = MathF.Atan2(p.Pos.X, p.Pos.Z) + b.ProbeSide * 0.25f;
            if (MathF.Abs(ang) > 1.1f) b.ProbeSide = -MathF.Sign(ang);
            Go(p, new Vector3(MathF.Sin(ang), 0, MathF.Cos(ang)) * ring, ref i);
            i.Move *= 0.55f;
        }

        void Shoot(Player p, Brain b, ref PlayerInput i)
        {
            i.Shoot = !p.Prev.Shoot;
            b.ReleaseAt = 1 + g.Rng.Gauss() * timing * M.Lerp(1.45f, 0.62f, g.ShotRating(p) / 99f);
        }

        void Drive(Brain b) => b.DriveUntil = g.Time + 2.2f;

        /// <summary>A dribble move to shift the defender. It can turn into a drive.</summary>
        void SizeUp(Player p, Brain b, ref PlayerInput i)
        {
            if (p.MoveCooldown > 0 || p.Stamina < 0.3f) return;   // too tired to dance
            b.Moves++;
            b.NextThink = g.Time + 0.42f;   // look up as soon as it is done: that is when there is room to shoot
            Move(p, b, ref i);
        }

        /// <summary>Going at the rim: round the screen if there is one, then finish, kick it out, or pull it back.</summary>
        void Attack(Player p, Brain b, float d, ref PlayerInput i)
        {
            if (b.Via is Vector3 via)
            {
                if (M.FlatDist(p.Pos, via) < 0.6f || d < Court.DistToRim(via) + 0.1f) b.Via = null;
                else { Go(p, p.Pos + M.Norm(M.Flat(via - p.Pos), -p.Pos) * 3, ref i, 0.5f); return; }
            }
            Go(p, Vector3.Zero, ref i, 0.5f);
            float help = Crowd(p), contest = g.Contest(p);
            // Shaken loose by a move or a screen: a shooter pulls up instead of going all the way.
            if (b.Moves > 0 && d > 3.8f && Open(p) > 2.2f && help > 0.1f && g.Time - b.TouchAt > 1 && g.ShotRating(p) > 62 && g.Rng.Chance(0.1f))
            {
                b.DriveUntil = 0;
                Shoot(p, b, ref i);
                return;
            }
            Player mate = null;
            for (int k = 0; g.MateAt(p, k) is Player m; k++) if (m.OnFeet && LaneClear(p, m) && (mate == null || Open(m) > Open(mate))) mate = m;
            // A clear run at it: take off from further out.
            if (d > 3.4f && g.CanFly(p) && g.Rng.Chance(0.06f))
            {
                float show = g.Rng.Next();
                Stick(p, ref i, show < 0.4f ? 0.7f : show < 0.6f ? 1 : show < 0.75f ? -1 : 0, show < 0.4f ? -0.7f : show < 0.75f ? 0 : -1, -p.Forward);
                i.Sprint = true;
                b.DriveUntil = 0;
            }
            else if (d < g.DunkRange(p) * 0.92f && g.CanDunk(p) && (help < 0.55f || p.Build.R.Dunk > 78 && g.Rng.Chance(0.4f)))
            {
                // Alone at the rim, the good ones put on a show.
                bool open = g.OpenLane(p);
                float pick = open ? g.Rng.Next() : 1;
                Stick(p, ref i, pick < 0.3f ? 0.7f : pick < 0.45f ? 1 : pick < 0.6f ? -1 : 0, pick < 0.3f ? -0.7f : pick < 0.6f ? 0 : open ? -1 : 1, -p.Forward);
                b.DriveUntil = 0;
            }
            else if (d < 2.7f)
            {
                if (contest > 0.5f && mate != null && Open(mate) > 2f && g.Rng.Chance(0.6f)) PassTo(p, mate, ref i);
                else { i.Sprint = false; Stick(p, ref i, 0, 1, p.Forward); }
                b.DriveUntil = 0;
            }
            // The defense has collapsed: find whoever they left.
            else if (d < 5 && help > 0.6f && mate != null && Open(mate) > 2.4f && g.Rng.Chance(0.12f)) { PassTo(p, mate, ref i); b.DriveUntil = 0; }
            else if (help > 0.75f && g.Rng.Chance(0.03f) && p.MoveCooldown <= 0) SizeUp(p, b, ref i);
            // Walled off: back it out and start again.
            else if (d > 3.5f && contest > 0.5f && p.Speed < 2 && b.DriveUntil - g.Time < 1.2f) { b.DriveUntil = 0; b.Plan = Plan.Read; b.GoAt = g.Time + 0.7f; }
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
            // Shooters step back for room; drivers go side to side.
            if (Court.DistToRim(p.Pos) is > 4 and < 7.6f && p.Act == Act.Free && g.ShotRating(p) > 65 && Open(p) < 2 && g.Rng.Chance(0.5f)) r = 0.7f;
            if (r < 0.6f) Stick(p, ref i, -p.Hand, 0, side);
            else if (r < 0.8f) Stick(p, ref i, 0, -1, -p.Forward);
            else Stick(p, ref i, -p.Hand, -1, Vector3.Normalize(side - p.Forward));
            if (r < 0.6f && g.Rng.Chance(0.15f)) Drive(b);
            i.Sprint = false;
        }

        /// <summary>How contested a jumper will be by the time it goes: defenders close about a metre while it is going up.</summary>
        float Closing(Player p) => MathF.Max(g.Contest(p), M.Clamp01((3.1f - Open(p)) / 1.8f) * 0.65f);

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
            // Keep moving while a pass is in the air, as if it had already arrived.
            Player h = g.Holder ?? (ball.State == BallState.Pass && ball.Target >= 0 ? g.Players[ball.Target] : null);
            if (h == null || !p.CanAct) return;
            if (h.Id == g.Inbounder && p.Id == g.Outlet) { Go(p, new Vector3(p.Pos.X * 0.3f, 0, Court.Length - 3.5f), ref i, 2); return; }

            if (g.ScreenFor == h.Id && g.Time < g.ScreenUntil && Screener(h) == p)
            {
                Vector3? at = ScreenSpot(h, p);
                if (at is Vector3 spot)
                {
                    b.CutUntil = 0;
                    if (M.FlatDist(spot, p.Pos) > 0.3f) Go(p, spot, ref i, 2.5f);
                    else if (g.ScreenUntil - g.Time < 1.4f) Roll(p);
                    return;
                }
            }
            if (Picking(p, b, ref i)) return;
            if (g.Time < b.CutUntil)
            {
                Vector3 to = M.Norm(M.Flat(p.Pos), Vector3.UnitZ) * 1.4f;
                Go(p, to, ref i, 1);
                if (M.FlatDist(p.Pos, to) < 0.5f) b.CutUntil = 0;
                return;
            }
            if (g.Time > b.SpotUntil)
            {
                // Everyone stays out of the way of a player going one on one.
                bool iso = !g.Human[h.Id].HasValue && brains[h.Id].Plan == Plan.Iso;
                // An overplayed or forgotten defender is worth cutting behind.
                float cut = iso ? 0.06f : Open(p) < 1.3f || Unwatched(p) ? 0.4f : 0.22f;
                if (g.Rng.Chance(cut) && !g.NeedsClear && Court.DistToRim(p.Pos) > 3 && !MateCutting(p)) { b.CutUntil = g.Time + 1.8f; b.SpotUntil = b.CutUntil; return; }
                b.SpotUntil = g.Time + g.Rng.Range(1.3f, 2.7f);
                b.SpotAt = NextSpot(p, h, b.SpotAt);
                if (!iso) OffScreen(p, h, b);
            }
            Go(p, b.SpotAt, ref i, 4);
        }

        /// <summary>The best open place to be: spread from the ball and from everyone else, and not where they already are.</summary>
        Vector3 NextSpot(Player p, Player h, Vector3 old)
        {
            float r = p.Build.R.Three > 60 ? 7.15f : 4.6f, bestS = -99;
            Vector3 best = old;
            for (int k = -2; k <= 2; k++)
            {
                float a = k * 0.66f;
                Vector3 at = new Vector3(M.Clamp(MathF.Sin(a) * r, -7.2f, 7.2f), 0, MathF.Max(0.4f, MathF.Cos(a) * r));
                float s = MathF.Min(M.FlatDist(at, h.Pos), 6) + g.Rng.Range(0, 1.5f) - M.FlatDist(at, p.Pos) * 0.15f;
                if (M.FlatDist(at, old) < 1) s -= 1.6f;   // do not just stand there
                foreach (Player o in g.Players)   // keep off the spot another teammate has picked
                    if (o.Team == p.Team && o != p && o != h) s -= MathF.Max(0, 4.5f - M.FlatDist(brains[o.Id].SpotAt, at)) * 1.5f;
                if (s > bestS) { bestS = s; best = at; }
            }
            return best;
        }

        /// <summary>Away from the ball, a big man sometimes frees a teammate instead of moving for himself. It takes three on a side.</summary>
        void OffScreen(Player p, Player h, Brain b)
        {
            if (g.Players.Length < 6 || g.NeedsClear || g.ScreenFor == h.Id && g.Time < g.ScreenUntil || p.Pos.Z > 9) return;
            foreach (Player o in g.Players) if (o.Team == p.Team && brains[o.Id].PickFor >= 0) return;   // one at a time
            if (!g.Rng.Chance(0.15f + p.Build.R.Strength / 300f)) return;
            Player m = null;
            foreach (Player o in g.Players)
                if (o.Team == p.Team && o != p && o != h && !g.Human[o.Id].HasValue && o.OnFeet && g.Time > brains[o.Id].CutUntil && o.Build.R.Strength <= p.Build.R.Strength + 5
                    && M.FlatDist(o.Pos, p.Pos) < 7 && Court.DistToRim(o.Pos) < 8.5f && (m == null || o.Build.R.Three > m.Build.R.Three)) m = o;
            if (m == null) return;
            Brain c = brains[m.Id];
            c.SpotAt = NextSpot(m, h, c.SpotAt);
            c.PickFrom = p.Id;
            b.PickFor = m.Id;
            b.PickUntil = b.SpotUntil = c.SpotUntil = g.Time + 3;
            b.PickSet = -1;
        }

        /// <summary>Both halves of a screen away from the ball. Returns false once there is none.</summary>
        bool Picking(Player p, Brain b, ref PlayerInput i)
        {
            if (b.PickFor >= 0)
            {
                Player m = g.Players[b.PickFor], guard = null;
                foreach (Player o in g.Opponents(m)) if (o.Guards == m.Slot) guard = o;
                if (guard == null || g.Time > b.PickUntil || brains[m.Id].PickFrom != p.Id || b.PickSet > 0 && g.Time > b.PickSet + 0.8f)
                {
                    b.PickFor = -1;
                    if (brains[m.Id].PickFrom == p.Id) brains[m.Id].PickFrom = -1;
                    // Turn and open up to the ball.
                    if (b.PickSet > 0 && !MateCutting(p) && g.Rng.Chance(0.5f)) b.CutUntil = b.SpotUntil = g.Time + 1.6f;
                    return false;
                }
                if (b.PickSet > 0) return true;   // feet set: stand still
                Vector3 at = guard.Pos + M.Norm(M.Flat(brains[m.Id].SpotAt - guard.Pos), Vector3.UnitZ) * 0.85f;
                if (M.FlatDist(at, p.Pos) < 0.4f) b.PickSet = g.Time; else Go(p, at, ref i, 2);
                return true;
            }
            if (b.PickFrom < 0) return false;
            Player s = g.Players[b.PickFrom];
            Brain sb = brains[s.Id];
            if (sb.PickFor != p.Id) { b.PickFrom = -1; return false; }
            if (sb.PickSet < 0) return true;   // wait for it
            // Shoulder to shoulder past the screener, then on to the spot.
            Vector3 way = M.Norm(M.Flat(b.SpotAt - p.Pos), Vector3.UnitZ), right = M.Right(M.Yaw(way));
            Vector3 by = s.Pos + right * (Vector3.Dot(p.Pos - s.Pos, right) >= 0 ? 0.75f : -0.75f);
            bool past = Vector3.Dot(s.Pos - p.Pos, way) < 0.1f;
            Go(p, past ? b.SpotAt : p.Pos + M.Norm(M.Flat(by - p.Pos), way) * 3, ref i, 0.5f);
            return true;
        }

        int screener = -1;
        float screenKey = -1;

        /// <summary>The teammate nearest the handler when the screen was called. It stays their job until it is over.</summary>
        Player Screener(Player h)
        {
            if (screenKey != g.ScreenUntil) { screenKey = g.ScreenUntil; screener = g.Mate(h)?.Id ?? -1; }
            return screener >= 0 && g.Players[screener].Team == h.Team && screener != h.Id ? g.Players[screener] : g.Mate(h);
        }

        /// <summary>Beside the handler's defender, on whichever side the screener is coming from.</summary>
        Vector3? ScreenSpot(Player h, Player p)
        {
            Player guard = null;
            foreach (Player o in g.Opponents(h)) if (guard == null || M.FlatDist(o.Pos, h.Pos) < M.FlatDist(guard.Pos, h.Pos)) guard = o;
            if (guard == null) return null;
            Vector3 right = M.Right(M.Yaw(-h.Pos));
            return guard.Pos + right * (Vector3.Dot(p.Pos - guard.Pos, right) >= 0 ? 0.78f : -0.78f);
        }

        bool ScreenSet(Player h)
        {
            Player s = Screener(h);
            return s != null && s.Speed < 1.5f && ScreenSpot(h, s) is Vector3 at && M.FlatDist(at, s.Pos) < 0.45f;
        }

        /// <summary>Drive off the screener's outside shoulder while they roll.</summary>
        void UseScreen(Player h, Brain b)
        {
            Player s = Screener(h);
            Vector3 right = M.Right(M.Yaw(-h.Pos));
            b.Via = s.Pos + right * (Vector3.Dot(s.Pos - h.Pos, right) >= 0 ? 0.8f : -0.8f);
            b.Plan = Plan.Read;
            b.Moves++;
            Drive(b);
            Roll(s);
        }

        /// <summary>The screen is done. Big finishers roll to the rim; shooters sometimes pop out for a jumper.</summary>
        void Roll(Player p)
        {
            Brain b = brains[p.Id];
            g.ScreenFor = -1;
            if (p.Build.R.Three > 72 && g.Rng.Chance(0.5f))
            {
                b.SpotAt = M.Norm(M.Flat(p.Pos), Vector3.UnitZ) * 7.15f;
                b.SpotUntil = g.Time + 2.2f;
            }
            else b.CutUntil = b.SpotUntil = g.Time + 1.8f;
        }

        /// <summary>Their defender has drifted well off to help.</summary>
        bool Unwatched(Player p)
        {
            foreach (Player o in g.Opponents(p)) if (o.Guards == p.Slot) return M.FlatDist(o.Pos, p.Pos) > 3;
            return true;
        }

        bool MateCutting(Player p)
        {
            foreach (Player o in g.Players) if (o.Team == p.Team && o != p && brains[o.Id].CutUntil > g.Time) return true;
            return false;
        }

        void Rebound(Player p, Brain b, ref PlayerInput i)
        {
            Ball ball = g.Ball;
            // Whoever is not busy with the shooter turns to find a body right away.
            bool busy = b.JumpFor >= 0 || p.Team == g.Possession || !p.CanAct;
            bool early = ball.State == BallState.Shot && ball.Age < (busy ? react + 0.15f : react * 0.5f);
            if (early)
            {
                // Finish a contest that was already decided.
                if (b.JumpAt > 0 && g.Time >= b.JumpAt) { b.JumpAt = -1; i.Lob = !p.Prev.Lob; }
                // The hand stays up until the shot has gone by.
                if (p.Team != g.Possession && b.JumpFor >= 0 && M.FlatDist(p.Pos, g.Players[b.JumpFor].Pos) < 2.6f) Raise(p, b.Hands, ref i);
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
            if (!Position(p, b, to, chase, ref i))
            {
                if (chase) Go(p, to, ref i, 1.2f); else Go(p, to + M.Norm(M.Flat(p.Pos - to), Vector3.UnitZ) * 3.5f, ref i);
            }
            // Reads the bounce like a person would, instead of leaving the floor the instant it is catchable.
            if (!g.Rebounding) b.GoUpAt = -1;
            else if (b.GoUpAt < 0) b.GoUpAt = g.Rng.Chance(0.25f + p.Build.R.DefReb / 220f) ? g.Time + react * g.Rng.Range(0.1f, 0.9f) : 9e9f;
            // Loads up in time to meet it near the top of the jump. Too late for that, they stay down and reach.
            if (g.Rebounding && g.Time >= b.GoUpAt && p.CanAct && g.Spare(p) is > 0.05f and < 0.27f
                && M.FlatDist(p.Pos + p.Vel * 0.3f, ball.PredictAt(p.StandReach + p.Leap * 0.65f)) < 1.2f) i.Lob = !p.Prev.Lob;
        }

        /// <summary>
        /// Getting ready for a miss. Defenders find someone and put a body on them, and guards drop to the elbow for the long ones. On offense the good
        /// rebounders go in round the outside while someone stays back. Returns false when they should just go and get the ball.
        /// </summary>
        bool Position(Player p, Brain b, Vector3 land, bool chase, ref PlayerInput i)
        {
            if (g.Ball.Shooter < 0) return false;
            bool defend = p.Team != g.Possession;
            Ratings r = p.Build.R;
            float d = Court.DistToRim(p.Pos);
            Player man = null;
            foreach (Player o in g.Opponents(p)) if (o.Slot == p.Guards) man = o;
            // Switched or scrambled: whoever is nearest.
            if (defend && (man == null || M.FlatDist(man.Pos, p.Pos) > 4.5f))
                foreach (Player o in g.Opponents(p)) if (o.OnFeet && (man == null || M.FlatDist(o.Pos, p.Pos) < M.FlatDist(man.Pos, p.Pos))) man = o;
            if (b.Board == Board.None)
            {
                if (defend) b.Board = man == null || !g.Rng.Chance(M.Lerp(0.6f, 1, r.DefReb / 99f) * (0.75f + nerve * 0.25f)) ? Board.Watch : Court.DistToRim(man.Pos) < SealRange ? Board.Seal : Board.Long;
                else
                {
                    bool last = true;   // the one furthest out is the safety
                    foreach (Player o in g.Players) if (o.Team == p.Team && o != p && Court.DistToRim(o.Pos) > d) last = false;
                    b.Board = !last && d < 6.5f && g.Rng.Chance(r.OffReb / 125f) ? Board.Crash : Board.Back;
                }
            }
            bool off = g.Rebounding;
            switch (b.Board)
            {
                case Board.Seal:
                    if (!man.OnFeet || off && chase && Mine(p, man, land)) return false;
                    // Chest to back with someone close in. Anyone further out is met in the paint on their way.
                    Vector3 at = man.Pos + M.Norm(M.Flat(land - man.Pos), Vector3.UnitZ) * MathF.Max(0.72f, M.FlatDist(man.Pos, land) - 2);
                    // Already under the ball with them: nothing left to hold off.
                    if (M.FlatDist(man.Pos, land) < 0.8f) return false;
                    Go(p, at, ref i, 2);
                    i.Stance = M.FlatDist(p.Pos, man.Pos) < 1.5f;
                    return true;
                case Board.Long:
                    if (off && chase) return false;
                    Go(p, M.Norm(M.Flat(man.Pos), Vector3.UnitZ) * (g.Players.Length > 4 ? 4 : 3.2f), ref i, 3);
                    return true;
                case Board.Crash:
                    if (off && chase) return false;
                    // Round the body in the way, on the side they are already leaning.
                    Vector3 path = M.Norm(M.Flat(land - p.Pos), -Vector3.UnitZ), side = M.Right(M.Yaw(path));
                    foreach (Player o in g.Opponents(p))
                    {
                        Vector3 v = M.Flat(o.Pos - p.Pos);
                        if (!o.OnFeet || v.Length() > 1.6f || Vector3.Dot(v, path) < 0.2f || MathF.Abs(Vector3.Dot(v, side)) > 0.7f) continue;
                        path = M.Norm(path + side * (Vector3.Dot(v, side) > 0 ? -1.1f : 1.1f), path);
                        break;
                    }
                    Go(p, p.Pos + path * MathF.Min(2, M.FlatDist(land, p.Pos)), ref i, 1.5f);
                    return true;
                case Board.Back:
                    if (off && chase && M.FlatDist(p.Pos, land) < 3.5f) return false;
                    Go(p, M.Norm(M.Flat(p.Pos), Vector3.UnitZ) * MathF.Min(MathF.Max(d, 4), g.Config.Full ? 9 : 7), ref i);
                    return true;
            }
            return false;
        }

        /// <summary>A defender guarding someone closer than this boxes them out. Further out, they drop to the elbow.</summary>
        const float SealRange = 6.3f;

        /// <summary>Time to let go of the box out and get the ball: it is coming down close by, or the one being held off is well behind.</summary>
        bool Mine(Player p, Player man, Vector3 land)
        {
            float d = M.FlatDist(p.Pos, land);
            return g.Ball.Vel.Y < 0 && g.Ball.Pos.Y < 3.4f && d < 2.6f || M.FlatDist(man.Pos, land) > d + 0.35f;
        }

        // ---------------------------------------------------------------- defense

        /// <summary>How far a defender on the far side from the ball drops toward the rim, as a share of the way there.</summary>
        const float Sag = 0.46f;

        bool Press(Player p)
        {
            int behind = g.Score[1 - p.Team] - g.Score[p.Team];
            return g.Quarter >= 4 && g.GameClock < 75 && behind > 0 && behind < 13;
        }

        /// <summary>What to try next, from how they like to play and who is in front of them.</summary>
        void Choose(Player p, Player man, Brain b, Style s, bool on)
        {
            b.Deny = g.Rng.Chance(s.Deny * (0.4f + man.Build.R.Three / 140f) * nerve * 0.75f);
            if (!on) { b.Look = Look.Contain; b.LookUntil = g.Time + g.Rng.Range(1.2f, 2.6f); return; }
            Ratings m = man.Build.R;
            float d = Court.DistToRim(man.Pos), three = (m.Three - 60) / 40f, quick = (m.Speed + m.Handles - p.Build.R.Speed - p.Build.R.Perimeter) / 80f;
            bool late = b.Look == Look.Jab;   // never two lunges in a row
            // Close to a shooter, off a driver, and no lunging near the rim. Easier opponents mostly just stay in front.
            float press = s.Press * M.Clamp(1 + three - quick * 0.6f, 0.2f, 2) * (d > 4 ? 1 : 0.5f), jab = late || d < 3.5f ? 0 : s.Jab, sag = s.Sag * M.Clamp(1 - three * 1.1f + quick * 0.5f, 0.1f, 2);
            float x = g.Rng.Next() * (s.Contain / nerve + (press + jab + sag + s.Shade));
            b.Look = (x -= press) < 0 ? Look.Press : (x -= jab) < 0 ? Look.Jab : (x -= sag) < 0 ? Look.Sag : (x -= s.Shade) < 0 ? Look.Shade : Look.Contain;
            b.Side = man.Hand;
            b.LookUntil = g.Time + (b.Look == Look.Jab ? g.Rng.Range(0.22f, 0.38f) : g.Rng.Range(0.9f, 2.3f));
            if (b.Look == Look.Jab && g.Rng.Chance(0.2f * s.Reach)) b.NextSteal = g.Time + 0.12f;
        }

        /// <summary>Right stick up. 2 is both hands, and 0 the one on the side the ball is.</summary>
        void Raise(Player p, int hands, ref PlayerInput i)
        {
            // The hand nearer the ball, and it only changes when the ball is well past the middle.
            float off = Vector3.Dot(g.Ball.Pos - p.Pos, p.RightDir), side = hands == 2 ? 0 : off >= (p.HandsUp && p.Hands == 1 ? -0.25f : p.HandsUp && p.Hands == -1 ? 0.25f : 0) ? 0.7f : -0.7f;
            Stick(p, ref i, side, 0.75f, p.RightDir * side + p.Forward * 0.75f);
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
            // A pass on its way to their player: get there with it.
            bool closing = h == null && g.Ball.State == BallState.Pass && g.Ball.Target == man.Id && g.Inbounder < 0;
            if (closing) b.CloseUntil = g.Time + 0.55f;
            Player src = h ?? (g.Ball.State == BallState.Pass && g.Ball.Target >= 0 ? g.Players[g.Ball.Target] : null);
            // 0 next to the ball, 1 on the far side of the floor.
            float far = src == null || on || closing ? 0 : M.Clamp01((M.FlatDist(man.Pos, src.Pos) - 3.5f) / 6);
            Style style = Of(p);
            float gap = on || closing ? (manD > 7.8f ? 1.7f : 1.35f + (99 - man.Build.R.Three) / 110f) : M.Clamp(manD * M.Lerp(0.26f, Sag, far) * M.Lerp(1.15f, 0.75f, (man.Build.R.Three - 45) / 50f), 0.9f, 3.4f);
            bool settled = h != null && h.Id != g.Inbounder && !(g.Config.Full && b.Seen.Z > 11);
            if (g.Time > b.LookUntil) Choose(p, man, b, style, on);
            if (on && settled)
            {
                // Nobody presses a player who is already past them.
                bool ahead = Court.DistToRim(p.Pos) < manD + 0.2f;
                if (ahead) gap *= b.Look == Look.Press ? 0.66f : b.Look == Look.Jab ? 0.5f : b.Look == Look.Sag ? 1.45f : b.Look == Look.Shade ? 0.85f : 1;
                gap = MathF.Max(gap, 0.85f);
            }
            Vector3 at = b.Seen + toRim * MathF.Min(gap, manD * 0.7f);
            if (on && settled && b.Look == Look.Shade) at += man.RightDir * (b.Side * 0.38f);
            if (closing) at = M.Flat(g.Ball.PassTo) + toRim * gap;
            else if (!on && src != null)
            {
                at += M.Norm(M.Flat(src.Pos - at), Vector3.Zero) * M.Lerp(0.4f, 1.1f, far);
                // In the passing lane, or back at the rim.
                if (b.Deny && settled && manD > 3.5f && far < 0.6f) at = Vector3.Lerp(b.Seen, M.Flat(h.Pos), 0.22f) + toRim * 0.35f;
                else if (settled && style.Anchor > 0 && manD > 4) at = Vector3.Lerp(at, M.Norm(M.Flat(h.Pos + b.Seen), Vector3.UnitZ) * 2.2f, style.Anchor * (man.Build.R.Three > 68 ? 0.35f : 0.75f));
            }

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
            // Swipe down at a big man working inside, from the next player over, and get back out.
            bool dig = false;
            if (!on && !help && settled && Court.DistToRim(h.Pos) < 5 && h.Speed < 2.4f)
            {
                if (g.Time > b.NextDig)
                {
                    b.NextDig = g.Time + g.Rng.Range(0.8f, 1.6f);
                    if (M.FlatDist(p.Pos, h.Pos) < 3.6f && g.Rng.Chance(0.3f * style.Reach * nerve)) b.DigUntil = g.Time + 0.75f;
                }
                dig = g.Time < b.DigUntil;
                if (dig) at = h.Pos + M.Norm(M.Flat(p.Pos - h.Pos), Vector3.UnitZ) * 0.95f;
            }
            Go(p, at, ref i, on || closing || dig ? 1.5f : help ? 0.8f : 2.2f);
            i.Stance = on && M.FlatDist(p.Pos, man.Pos) < 3 && !i.Sprint;
            if (i.Stance && b.Look == Look.Jab) i.Sprint = true;   // a lunge, and a quick one back
            if (h == null || !p.CanAct || h.Id == g.Inbounder) return;
            float dist = M.FlatDist(p.Pos, h.Pos);

            // Contest a jump shot or meet a finish at the rim.
            // Running out at a shooter: one hand high and short steps, so a fake does not send them past.
            if (on && g.Time < b.CloseUntil && dist is > 0.9f and < 2.8f && man.Build.R.Three > 60 && Court.DistToRim(h.Pos) > 4.5f) Raise(p, 0, ref i);
            bool rising = h.Act == Act.Gather || h.Act == Act.Layup || h.Act == Act.Dunk;
            if (!rising && h.Act != Act.PumpFake) { b.JumpFor = -1; b.JumpAt = -1; }
            if (rising && b.JumpFor != h.Id && dist < (h.Act == Act.Gather ? 2.3f : 3.2f))
            {
                b.JumpFor = h.Id;
                float def = (h.Act == Act.Gather ? p.Build.R.Perimeter : p.Build.R.Interior) / 99f;
                float up = h.Act == Act.Gather ? h.MeterDur * 0.85f : h.Dur * 0.8f;
                bool go = g.Rng.Chance((0.35f + 0.45f * def) * nerve * style.Swat);
                // Long runs and quick players get one hand there. Set feet and big bodies go up with both.
                b.Hands = dist > 1.5f || p.Speed > 2.2f || g.Rng.Chance(0.55f - 0.5f * style.Tall) ? 0 : 2;
                b.JumpAt = go ? g.Time + MathF.Max(0.05f, up - h.T - 0.3f + MathF.Abs(g.Rng.Gauss()) * react * 0.6f) : -1;
            }
            if (rising && dist < 2.6f)
            {
                Raise(p, b.Hands, ref i);
                i.Stance = false;
                if (h.Act == Act.Gather && dist > 0.8f) Go(p, h.Pos + M.Norm(M.Flat(p.Pos - h.Pos), Vector3.UnitZ) * 0.95f, ref i);
            }
            if (b.JumpAt > 0 && g.Time >= b.JumpAt) { b.JumpAt = -1; i.Lob = !p.Prev.Lob; Raise(p, b.Hands, ref i); return; }

            // Big men wall up. Anyone crowding a player who has stopped gets a hand in their face.
            if ((on || help) && !rising && dist < 2 && b.Look != Look.Jab && (b.Look == Look.Sag || b.Look == Look.Contain || help) && Court.DistToRim(h.Pos) < (h.Build.R.Three > 60 ? 8 : 5.5f)
                && h.Speed < 2.5f && MathF.Sin(g.Time * 1.3f + p.Id * 2) > 1 - 1.6f * style.Tall) { Raise(p, 2, ref i); i.Stance = false; }

            // Pick a moment to reach, or plant for a charge when a driver is coming straight on.
            if ((on || help || dig) && dist < 1.25f && !rising && g.Time > b.NextSteal)
            {
                b.NextSteal = g.Time + g.Rng.Range(1.4f, 4.2f) / (nerve * style.Reach);
                if (g.Rng.Chance((0.2f + p.Build.R.Steal / 180f) * (h.Act == Act.Dribble || b.Look == Look.Jab ? 1.3f : 0.85f))) { i.Shoot = !p.Prev.Shoot; i.Stick = default; }
            }
            if (help && h.Sprinting && dist < 2.2f && dist > 1.1f && g.Rng.Chance(0.06f * nerve * style.Charge)) i.Bounce = !p.Prev.Bounce;
        }
    }
}
