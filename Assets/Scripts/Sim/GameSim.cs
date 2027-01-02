using System;
using System.Collections.Generic;
using System.Numerics;

namespace DH.Sim
{
    public enum Ev { Bounce, Rim, Board, Fence, Net, Score, Dunk, Poster, Block, Steal, Rebound, Ankles, Knockdown, Hot, Clear, Release, Catch, Turnover, Check, GameOver, Switch, Foul, Buzzer }
    public enum Phase { Check, Live, Dead, Over, FreeThrow }
    public enum Difficulty { Rookie, Pro, AllStar }

    public struct SimEvent
    {
        public Ev Type;
        public int Player;
        public float Power;
        public string Text;
    }

    public sealed class GameConfig
    {
        public int Seed = 1, TargetScore = 21;
        public bool MakeItTakeIt;
        /// <summary>One player, one ball, no score to reach. Leave Away empty.</summary>
        public bool Practice;
        /// <summary>In practice, nobody feeds the ball back: the player goes and gets it.</summary>
        public bool OwnBall;
        /// <summary>Full court: timed quarters, 2s and 3s, shot clock, fouls. Otherwise half court to TargetScore.</summary>
        public bool Full;
        public float QuarterSeconds = 300;
        /// <summary>There is no bench, so nobody is sent off: every foul past this adds a free throw.</summary>
        public int FoulLimit = 6;
        public Difficulty Difficulty = Difficulty.Pro;
        /// <summary>The key poses of every dribble move and dunk. Online, both sides need the same ones.</summary>
        public MoveBook Moves = MoveBook.Default;
        public Build[] Home = { Build.Create(Archetype.Slasher), Build.Create(Archetype.StretchBig) };
        public Build[] Away = { Build.Create(Archetype.Playmaker), Build.Create(Archetype.GlassCleaner) };
    }

    /// <summary>
    /// The whole half-court game with no engine dependency: rules, movement, contact, ball and CPU players.
    /// Runs on a fixed tick. Given the same seed and inputs it plays out the same way, so a server can own it later.
    /// </summary>
    public sealed partial class GameSim
    {
        public const float Dt = 1f / 60f;

        public readonly GameConfig Config;
        public readonly Player[] Players;
        public readonly Ball Ball = new Ball();
        public readonly int[] Score = new int[2];
        public readonly List<SimEvent> Events = new List<SimEvent>();
        public readonly PlayerInput?[] Human;   // set an entry to drive that player; null means CPU
        public readonly Rng Rng;

        public Phase Phase { get; private set; }
        public float PhaseTime { get; private set; }
        public float Time { get; private set; }
        public int Possession { get; private set; }
        public bool NeedsClear { get; private set; }
        public string ShotFeedback { get; private set; } = "";
        public float ShotFeedbackAt { get; private set; } = -9;
        public int Winner => Phase == Phase.Over ? (Score[0] > Score[1] ? 0 : 1) : -1;

        readonly Cpu cpu;
        readonly Chemistry[] chem = new Chemistry[2];
        bool Has(int team, Chemistry c) => (chem[team] & c) != 0;
        internal float PossessionStart;
        internal Player PendingSwap;
        internal int ScreenFor = -1, CallFor = -1;
        internal float ScreenUntil, CallUntil;
        int assistFrom = -1, assistTo = -1;
        float assistAt = -9;
        int checker = -1;
        bool checkBall;
        int nextPossession;

        public GameSim(GameConfig config)
        {
            Config = config;
            Rng = new Rng(config.Seed);
            int n = config.Home.Length, all = n + config.Away.Length;
            Players = new Player[all];
            Human = new PlayerInput?[all];
            for (int i = 0; i < all; i++)
                Players[i] = new Player { Id = i, Team = i / n, Slot = i % n, Guards = i % n, Moves = config.Moves ?? MoveBook.Default, Build = i < n ? config.Home[i] : config.Away[i - n] };
            cpu = new Cpu(this);
            for (int t = 0; t < 2; t++) chem[t] = Chem.Of(Array.ConvertAll(t == 0 ? config.Home : config.Away, b => b.Archetype));
            if (config.Full) Ball.MaxZ = Court.Length - Court.FenceBackZ;
            GameClock = config.QuarterSeconds;
            Ball.Pos = new Vector3(0, 1, 8);
            foreach (Player p in Players) { p.Pos = Spot(p, 0); p.Facing = M.Yaw(-p.Pos); }
            if (config.Practice) { Phase = Phase.Live; Players[0].Pos = new Vector3(0, 0, 6); Ball.Pos = new Vector3(0, 1, 5.6f); Give(Players[0]); }
            else StartCheck(opening = Rng.Chance(0.5f) ? 0 : 1);
        }

        public Player Holder => Ball.State == BallState.Held && Ball.Holder >= 0 ? Players[Ball.Holder] : null;

        public IEnumerable<Player> Opponents(Player p)
        {
            foreach (Player o in Players) if (o.Team != p.Team) yield return o;
        }

        public Player Mate(Player p)
        {
            Player best = null;
            foreach (Player o in Players)
                if (o.Team == p.Team && o != p && (best == null || M.FlatDist(o.Pos, p.Pos) < M.FlatDist(best.Pos, p.Pos))) best = o;
            return best;
        }

        /// <summary>Teammates in slot order. The icon pass buttons A, B, X, Y point at them in this order.</summary>
        public Player MateAt(Player p, int index)
        {
            foreach (Player o in Players)
                if (o.Team == p.Team && o != p && index-- == 0) return o;
            return null;
        }

        /// <summary>Tallest guards tallest, and so on down.</summary>
        void MatchUp()
        {
            foreach (Player p in Players)
                foreach (Player o in Players) if (o.Team != p.Team && SizeRank(o) == SizeRank(p)) p.Guards = o.Slot;
        }

        int SizeRank(Player p)
        {
            int n = 0;
            foreach (Player o in Players) if (o.Team == p.Team && (o.Build.Height > p.Build.Height || o.Build.Height == p.Build.Height && o.Slot < p.Slot)) n++;
            return n;
        }

        /// <summary>Trade defensive assignments with the nearest teammate.</summary>
        public void SwapMatchups(Player p)
        {
            Player m = Mate(p);
            if (m == null) return;
            int g = p.Guards; p.Guards = m.Guards; m.Guards = g;
            Emit(Ev.Switch, p.Id, 1, "SWITCH");
        }

        internal void Emit(Ev e, int player = -1, float power = 1, string text = null) =>
            Events.Add(new SimEvent { Type = e, Player = player, Power = power, Text = text });

        // ---------------------------------------------------------------- tick

        /// <summary>Advance one fixed tick. Read Events after each call; they are cleared at the start of the next one.</summary>
        public void Tick()
        {
            Events.Clear();
            if (PendingSwap != null) { SwapMatchups(PendingSwap); PendingSwap = null; }
            Time += Dt;
            PhaseTime += Dt;
            if (Phase == Phase.Over) { foreach (Player p in Players) { p.In = default; Step(p); } return; }
            if (Phase == Phase.FreeThrow) LineUp();

            foreach (Player p in Players)
            {
                p.Prev = p.In;
                if (Phase == Phase.FreeThrow) { p.In = AtLine(p); if (p.Id == ftShooter && ftReady) Buttons(p); Step(p); continue; }
                if (Phase != Phase.Live) p.In = Phase == Phase.Check ? WalkToSpot(p) : HangOn(p);
                else if (p.Id == Inbounder) p.In = cpu.Inbound(p);
                else p.In = Human[p.Id] is PlayerInput h ? Local(h) : cpu.Think(p);
                // Once the play is over nobody keeps their hands up.
                if (Phase == Phase.Live) Buttons(p); else p.HandsUp = p.Stance = p.Post = p.BoxOut = false;
                Step(p);
            }
            Contacts();
            foreach (Player p in Players) Grab(p);
            StepBall();
            if (Phase == Phase.Live) { if (Config.Full) Clocks(); else Clearing(); }
            if (Config.Practice && !Config.OwnBall) Feed();
            if (Phase == Phase.Dead && PhaseTime > 1.1f) Resume();
            if (Phase == Phase.Check) CheckUp();
        }

        // ---------------------------------------------------------------- phases

        /// <summary>After a dunk the only input that still counts is holding on to the rim.</summary>
        PlayerInput HangOn(Player p)
        {
            if (p.Act != Act.Hang) return default;
            Vector2 stick = Human[p.Id].HasValue ? Human[p.Id].Value.Stick : Vector2.Zero;
            return new PlayerInput { Stick = stick };
        }

        Vector3 Spot(Player p, int offense)
        {
            float[] xs = { 0, 5.0f, -5.0f, 6.9f, -6.9f };
            int slot = p.Slot;
            if (checker >= 0 && p.Team == offense)
                slot = p.Id == checker ? 0 : (p.Slot > Players[checker].Slot ? p.Slot : p.Slot + 1);
            if (p.Team != offense)
                foreach (Player o in Players) if (o.Team == offense && o.Slot == p.Guards) { Vector3 man = Spot(o, offense); return man - M.Norm(man, Vector3.UnitZ) * 1.7f; }
            Vector3 at = new Vector3(xs[slot], 0, slot == 0 ? 8.4f : 5.6f - slot * 0.3f);
            return at;
        }

        void StartCheck(int team)
        {
            Phase = Phase.Check;
            PhaseTime = 0;
            Inbounder = -1;
            SetPossession(team);
            NeedsClear = false;
            checkBall = false;
            checker = -1;
            MatchUp();
            foreach (Player p in Players)
                if (p.Team == team && (checker < 0 || Human[p.Id].HasValue && !Human[checker].HasValue ||
                    !Human[checker].HasValue && p.Build.R.Handles > Players[checker].Build.R.Handles)) checker = p.Id;
            Emit(Ev.Check, checker);
        }

        PlayerInput WalkToSpot(Player p) => WalkTo(p, Spot(p, Possession));

        static PlayerInput WalkTo(Player p, Vector3 to)
        {
            Vector3 d = M.Flat(to - p.Pos);
            float l = d.Length();
            if (l < 0.25f) return default;
            Vector3 n = d / l * M.Clamp01(l);
            return new PlayerInput { Move = new Vector2(n.X, n.Z), Sprint = l > 4 };
        }

        void CheckUp()
        {
            bool ready = true;
            foreach (Player p in Players) if (!p.CanAct || M.FlatDist(p.Pos, Spot(p, Possession)) > 0.6f) ready = false;
            Player c = Players[checker];
            if (!checkBall && PhaseTime > 0.5f && c.CanAct && (M.FlatDist(c.Pos, Spot(c, Possession)) < 1.2f || PhaseTime > 4f))
            {
                checkBall = true;
                Give(c);
            }
            if (checkBall && PhaseTime > 1.4f && (ready || PhaseTime > 6f))
            {
                Phase = Phase.Live;
                PhaseTime = 0;
                PossessionStart = Time;
                foreach (Player p in Players) { p.Stamina = MathF.Min(1, p.Stamina + 0.35f); p.WaitShootUp = true; }
            }
        }

        void EndPlay(int next)
        {
            nextPossession = next;
            after = After.Default;
            Phase = Phase.Dead;
            PhaseTime = 0;
        }

        /// <summary>Stop play and check the ball to one side. The tutorial uses it to hand the ball back to the attacker.</summary>
        internal void CheckTo(int team) => StartCheck(team);

        /// <summary>Send up a shot that comes off the rim, for rebound practice.</summary>
        internal void TossMiss()
        {
            Vector3 from = new Vector3(Rng.Range(-4, 4), 2.4f, 6);
            Vector3 aim = Court.Rim + new Vector3(Rng.Chance(0.5f) ? 0.27f : -0.27f, 0, Rng.Range(0, 0.1f));
            Vector3 v = Ball.Arc(from, aim, 4.6f, out _);
            Ball.Launch(BallState.Shot, from, v, Ball.Back(v, 18));
            Ball.Target = Ball.Passer = -1;
            Ball.Shooter = 0;
            Ball.ShotLive = false;
        }

        float looseFor;

        /// <summary>In practice the ball rolls back to the player after a moment, or as soon as they press Pass.</summary>
        void Feed()
        {
            Player p = Players[0];
            looseFor = Ball.State == BallState.Loose ? looseFor + Dt : 0;
            bool ask = looseFor > 0.1f && Down(p.In.Pass, p.Prev.Pass);
            if (!ask && looseFor < 1.6f) return;
            looseFor = 0;
            float time = MathF.Max(0.35f, M.FlatDist(Ball.Pos, p.Pos) / 9f);
            Vector3 to = p.Pos + M.Flat(p.Vel) * time + new Vector3(0, p.Build.Height * 0.68f, 0);
            Ball.Launch(BallState.Loose, Ball.Pos, Ball.Timed(Ball.Pos, to, time));
        }

        /// <summary>Best line in the box score, leaning toward the winners.</summary>
        public Player Mvp()
        {
            Player best = null;
            float most = float.MinValue;
            foreach (Player p in Players)
            {
                Stats s = p.Stats;
                float v = s.Pts * 1.5f - (s.Fga - s.Fgm) * 0.5f + s.Reb * 0.6f + s.Ast + s.Stl + s.Blk - s.Tov * 0.7f + (p.Team == Winner ? 3 : 0);
                if (v > most) { most = v; best = p; }
            }
            return best;
        }

        void Clearing()
        {
            Player h = Holder;
            if (NeedsClear && h != null && Court.BeyondArc(h.Pos)) { NeedsClear = false; Emit(Ev.Clear, h.Id); }
        }

        // ---------------------------------------------------------------- possession

        void Give(Player p)
        {
            Ball.State = BallState.Held;
            Ball.Holder = p.Id;
            Ball.LastTouch = p.Id;
            Ball.Target = -1;
            Ball.ShotLive = false;
            p.DribblePhase = 0;
            p.DribblesSinceCatch = 0;
            p.HandsUp = false;
            p.FollowThrough = 0;
            p.LobAt = p.BounceAt = p.NextPassAt = -9;
            p.WaitShootUp = p.In.Shoot;
            p.WaitPostUp = p.In.Stance;   // still held from boxing out
        }

        /// <summary>A live catch: rebound, steal, loose ball or pass. Works out who the ball belongs to now.</summary>
        void Secure(Player p)
        {
            bool wasShot = Ball.Shooter >= 0;
            int from = Ball.Passer;
            bool flip = p.Team != Possession;
            if (wasShot)
            {
                if (flip) p.Stats.DReb++; else p.Stats.OReb++;
                Emit(Ev.Rebound, p.Id);
            }
            else if (flip && Ball.LastTouch >= 0)
            {
                foreach (Player o in Players) if (o.Id == (from >= 0 ? from : Ball.LastTouch) && o.Team != p.Team) o.Stats.Tov++;
                p.Stats.Stl++;
                Emit(Ev.Steal, p.Id, 1, "STEAL");
            }
            else
            {
                if (from >= 0 && from != p.Id) { assistFrom = from; assistTo = p.Id; assistAt = Time; }
                Emit(Ev.Catch, p.Id);
            }
            if (flip)
            {
                SetPossession(p.Team);
                NeedsClear = !Config.Full;
                assistFrom = -1;
            }
            if (flip || wasShot) PossessionStart = Time;
            if (flip) ShotClock = ShotClockFull; else if (wasShot) ShotClock = MathF.Max(ShotClock, 14);
            // A late press of the rebound button is not a lob.
            if (from < 0) p.NoLobUntil = Time + 0.45f;
            Ball.Shooter = Ball.Passer = -1;
            if (p.Grab > 0)
            {
                // After any change of ends, so this is in today's directions. The hands bring it in from here.
                Vector3 d = Ball.Pos - p.Pos;
                p.CatchOff = new Vector3(Vector3.Dot(d, p.Forward), d.Y, Vector3.Dot(d, p.RightDir));
            }
            Give(p);
        }

        void Loose(Vector3 vel)
        {
            // Knocked out of someone's hands, it tumbles forward the way it goes.
            Ball.Launch(BallState.Loose, Ball.Pos, vel, Ball.Back(vel, -M.Flat(vel).Length() * 2));
            Ball.Target = -1;
        }

        void Basket(Player p, int value, bool dunk)
        {
            if (ftShot) { FreeThrowIn(p); return; }
            bool deep = value == Inside + 1;
            Stats s = p.Stats;
            s.Pts += value; s.Fgm++;
            if (deep) s.Twom++;
            if (dunk) s.Dunks++; else if (Ball.Layup) s.Layups++;
            Score[p.Team] += value;
            foreach (Player o in Players)
            {
                o.Stats.PlusMinus += o.Team == p.Team ? value : -value;
                if (o.Team != p.Team) { o.Hot = false; }
            }
            // Assist: the pass came within about two seconds and no more than two dribbles before the shot went up.
            if (assistFrom >= 0 && assistTo == p.Id) Players[assistFrom].Stats.Ast++;
            assistFrom = -1;
            p.Streak++;
            Emit(Ev.Score, p.Id, value, dunk ? null : deep ? "FROM DEEP" : null);
            if (p.Streak >= 3 && !p.Hot) { p.Hot = true; Emit(Ev.Hot, p.Id, 1, p.Build.Name.ToUpperInvariant() + " IS HOT"); }
            Ball.Shooter = -1; Ball.ShotLive = false;
            if (Config.Practice) return;
            if (fouler != null) { Foul(fouler, p, 1, "AND ONE"); return; }
            if (Config.Full) { EndPlay(1 - p.Team); return; }
            if (Score[p.Team] >= Config.TargetScore)
            {
                Phase = Phase.Over; PhaseTime = 0;
                Emit(Ev.GameOver, p.Id);
                foreach (Player o in Players) if (o.Team == p.Team && o.OnFeet && !o.Airborne) o.Set(Act.Cheer, 99);
                return;
            }
            EndPlay(Config.MakeItTakeIt ? p.Team : 1 - p.Team);
        }

        void Attempt(Player p, int value)
        {
            fouler = null;
            ftShot = Phase == Phase.FreeThrow;
            if (ftShot) p.Stats.Fta++;
            else { p.Stats.Fga++; if (value == Inside + 1) p.Stats.Twoa++; }
            if (assistFrom >= 0 && (assistTo != p.Id || Time - assistAt > 2.4f || p.DribblesSinceCatch > 2)) assistFrom = -1;
            Ball.Shooter = p.Id;
            Ball.Passer = -1;
            Ball.ShotValue = value;
            Ball.ShotLive = true;
            Ball.Layup = p.Act == Act.Layup;
            Ball.LastTouch = p.Id;
        }

        void Missed()
        {
            if (!Ball.ShotLive) return;
            Ball.ShotLive = false;
            assistFrom = -1;
            if (ftShot) return;
            Player s = Players[Ball.Shooter];
            if (fouler != null)
            {
                // A miss on a foul is not a shot attempt.
                s.Stats.Fga--;
                if (Ball.ShotValue == Inside + 1) s.Stats.Twoa--;
                Foul(fouler, s, Ball.ShotValue, "FOUL");
                return;
            }
            s.Streak = 0;
        }

        // ---------------------------------------------------------------- ball

        void StepBall()
        {
            Player h = Holder;
            if (h != null) { CarryBall(h); return; }

            Vector3 before = Ball.Pos;
            bool through = Ball.Fly(Dt, (e, v) =>
            {
                Emit(e, -1, v);
                if (e == Ev.Rim || e == Ev.Board) Ball.Rolled |= 1 << 30;
                if (Ball.State == BallState.Shot && (e == Ev.Bounce || e == Ev.Fence)) { Missed(); Ball.State = BallState.Loose; }
                if (Ball.State == BallState.Pass && (e == Ev.Fence || e == Ev.Rim || e == Ev.Board)) Ball.State = BallState.Loose;
            });
            if (Phase != Phase.Live && Phase != Phase.FreeThrow) return;
            if (through && Ball.ShotLive) { Basket(Players[Ball.Shooter], Ball.ShotValue, false); return; }

            if (Ball.State == BallState.Shot)
            {
                TryBlock();
                bool touched = (Ball.Rolled & (1 << 30)) != 0;
                if (Ball.State == BallState.Shot && (touched && Ball.Pos.Y < Court.RimY - 0.12f || Ball.Pos.Y < 2.2f && Ball.Vel.Y < 0))
                { Missed(); Ball.State = BallState.Loose; }
                // A miss can be fought for once it is off the rim and above everyone's normal reach.
                if (Ball.State != BallState.Loose) return;
            }
            if (Phase != Phase.Live) return;
            if (Ball.State == BallState.Pass) FlyPass(before);
            if (Ball.State != BallState.Loose) return;
            TryCatch();
            if (Ball.State == BallState.Loose) OffBodies();
        }

        /// <summary>Anyone in no position to catch a loose ball is just something for it to bounce off.</summary>
        void OffBodies()
        {
            foreach (Player p in Players)
            {
                if (CanCatch(p)) continue;
                bool down = !p.OnFeet && p.Act != Act.Stagger;
                Ball.Glance(p.Pos, down ? 0.25f : p.Build.Height * 0.85f, down ? 0.3f : 0.19f, M.Flat(p.Vel));
            }
        }

        bool CanCatch(Player p) => p.OnFeet && Time >= p.NoCatchUntil && p.Act != Act.Layup && p.Act != Act.Dunk && p.Act != Act.Hang && p.Act != Act.Gather;

        /// <summary>Stretch, lean or bend toward a ball nobody has. The hands have to get there before TryCatch counts it.</summary>
        void Grab(Player p)
        {
            if (Holder == p)
            {
                // Bring it in, and stand back up with it. Quicker if there is already something else to do.
                p.Grab = MathF.Max(0, p.Grab - Dt / (p.Act == Act.Free || p.Act == Act.Jump ? 0.25f : 0.08f));
                p.GrabAt = Ball.Pos;
                return;
            }
            bool go = false;
            if (Phase == Phase.Live && CanCatch(p) && (p.Act == Act.Free || p.Act == Act.Jump && !p.Released && p.T > p.Load - 0.03f)
                && (Ball.State == BallState.Loose || Ball.State == BallState.Shot && OffRim && Ball.Vel.Y < 0))
            {
                // Starts a moment early, so the hands meet the ball instead of chasing it, but only for one that will come within reach.
                // Going up for a ball that then goes by is what makes arms flap.
                Vector3 run = M.Flat(p.Vel);
                float tall = p.Build.Height * 0.8f, room = p.Arm + (p.BoxOut ? 0 : p.Grab > 0 ? 0.35f : 0.2f);
                for (float t = 0; t < 0.52f && !go; t += 0.1f)
                {
                    Vector3 at = Ball.Pos + Ball.Vel * t - new Vector3(0, 0.5f * M.G * t * t, 0), d = at - p.Pos - run * t;
                    at.Y = MathF.Max(at.Y, Court.BallR); d.Y = at.Y - p.Pos.Y;
                    // Bending brings the shoulders down and out to a low ball.
                    float up = d.Y - M.Clamp(d.Y + p.Build.Height * 0.25f, p.Build.Height * 0.45f, tall), flat = M.Flat(d).Length();
                    float past = MathF.Max(0, flat - 0.4f * M.Clamp01((0.62f - d.Y / p.Build.Height) * 2));
                    go = flat < 1.2f && past * past + up * up < room * room;
                }
            }
            if (go)
            {
                Vector3 at = Ball.Pos + (Ball.Vel - M.Flat(p.Vel)) * 0.04f;
                at.Y = MathF.Max(at.Y, Court.BallR);
                p.FollowThrough = 0;
                if (p.Grab <= 0) { p.GrabSide = Vector3.Dot(at - p.Pos, p.RightDir) >= 0 ? 1 : -1; p.GrabAt = at; }
                p.GrabAt += (at - p.GrabAt) * 0.5f;
            }
            // Hands wait for the body to turn round, so nobody has the ball before they have reached for it.
            if (go && p.Grab >= 0.3f && Body.Facing(p) < 0.6f) return;
            p.Grab = M.Clamp01(p.Grab + Dt / (go ? 0.15f : -0.16f));
        }

        void FlyPass(Vector3 before)
        {
            Player t = Ball.Target >= 0 ? Players[Ball.Target] : null;
            foreach (Player o in Players)
            {
                if (o.Id == Ball.Passer || o.Team == Players[Ball.Passer].Team || !o.OnFeet || (Ball.Rolled & (1 << o.Id)) != 0) continue;
                if (M.SegDist(o.Pos, before, Ball.Pos, out _) > 0.62f || Ball.Pos.Y > o.Reach) continue;
                Ball.Rolled |= 1 << o.Id;
                float p = 0.16f + o.Build.R.Steal / 99f * 0.34f + (o.HandsUp || o.Act == Act.Jump ? 0.15f : 0) - Players[Ball.Passer].Build.R.Passing / 99f * 0.16f;
                if (Ball.Age < 0.08f) p *= 0.4f;
                if (Config.Full) p *= 0.7f;   // more passes and more bodies than on the half court
                if (!Rng.Chance(p)) continue;
                if (Rng.Chance(0.6f)) { Secure(o); return; }
                Ball.LastTouch = Ball.Passer;
                Loose(Ball.Vel * 0.25f + new Vector3(Rng.Range(-2, 2), 1.5f, Rng.Range(-2, 2)));
                return;
            }
            if (t == null) { Ball.State = BallState.Loose; return; }
            if (t.Act == Act.Dunk && t.Oop) return;    // the finish is resolved by the dunk itself
            Vector3 chest = t.Pos + new Vector3(0, t.Build.Height * 0.7f, 0);
            if (Ball.Age > 0.06f && t.OnFeet && M.FlatDist(Ball.Pos, chest) < 0.75f && Ball.Pos.Y < t.Reach) { Secure(t); return; }
            if (Ball.Age > Ball.PassTime + 0.35f) Ball.State = BallState.Loose;
        }

        void TryCatch()
        {
            Player best = null;
            float score = 99;
            foreach (Player p in Players)
            {
                // The hands have to be out, and the ball within an arm's length of wherever the shoulders have leaned to.
                if (!CanCatch(p) || p.Grab < 0.9f || Body.Facing(p) < 0.6f) continue;
                float d = (Ball.Pos - Body.Shoulders(p)).Length() - p.Arm;
                // A little give for someone stooping to a ball on the floor, and more the longer it lies there, so it never stays stuck at their feet.
                float give = p.Act == Act.Jump && Human[p.Id].HasValue ? 0.06f : Ball.Pos.Y < 0.5f ? 0.05f + M.Clamp((Ball.Age - 2.5f) * 0.2f, 0, 0.6f) : 0;
                if (d > give) continue;
                float reb = p.Team == Possession ? p.Build.R.OffReb : p.Build.R.DefReb;
                float s = d - reb / 99f * 0.35f - (p.Act == Act.Jump ? 0.25f : 0) - (Human[p.Id].HasValue && p.Act == Act.Jump ? 0.2f : 0);
                if (s < score) { score = s; best = p; }
            }
            if (best == null) return;
            // Too hot to hold: it comes off the hands and drops in front of them.
            if (!Config.Practice && (Ball.Vel - best.Vel).Length() > 9.5f) { Ball.LastTouch = best.Id; Ball.Vel = Ball.Vel * 0.35f + M.Flat(best.Vel) * 0.5f; Ball.Spin *= 0.5f; return; }
            Secure(best);
        }

        void TryBlock()
        {
            if (Ball.Age > 0.45f || Ball.Shooter < 0 || ftShot || fouler != null) return;
            Player s = Players[Ball.Shooter];
            foreach (Player o in Players)
            {
                if (o.Team == s.Team || o.Act != Act.Jump || (Ball.Rolled & (1 << o.Id)) != 0) continue;
                // The ball has to come to the hand that is up, wherever the arm has got to by now.
                float near = 9;
                for (int k = -1; k <= 1; k += 2)
                    if (Body.Uses(o, k)) near = MathF.Min(near, M.SegDist3(Body.Contest(o, k), Ball.Pos - Ball.Vel * Dt, Ball.Pos));
                if (o.ArmsUp < 0.6f || near > 0.36f) continue;
                Ball.Rolled |= 1 << o.Id;
                if (Rng.Chance(0.06f + o.Build.R.Block / 99f * 0.34f)) { Blocked(o, s); return; }
                // Fingertips: it gets by, but not the way it was sent.
                if (near < 0.2f) Ball.Vel = Ball.Vel * Rng.Range(0.95f, 0.99f) + M.Right(M.Yaw(Ball.Vel)) * Rng.Range(-0.15f, 0.15f);
            }
        }

        void Blocked(Player o, Player s)
        {
            Missed();
            o.Stats.Blk++;
            bool chase = o.Speed > 3.5f;
            if (chase) o.Stats.Highlights++;
            Vector3 away = M.Norm(M.Flat(s.Pos - o.Pos), Vector3.UnitZ);
            Loose(away * Rng.Range(3, 6) + M.Right(Rng.Range(0, 6)) * 1.5f + new Vector3(0, Rng.Range(1, 3), 0));
            s.NoCatchUntil = Time + 0.5f;
            Emit(Ev.Block, o.Id, 1, chase ? "CHASE-DOWN BLOCK" : "BLOCKED");
        }

        // How far the ball still is from where a dribble move wants it, and what its carrier was doing last tick.
        Vector3 trail, trailV;
        int carry = -1, carrier = -1;
        readonly Vector3[] pose = new Vector3[J.Count];

        void CarryBall(Player h)
        {
            Vector3 was = Ball.Pos;
            bool dribbling = Body.IsDribbling(h, Phase == Phase.Live) && h.Grab <= 0;
            if (dribbling && h.Act == Act.Dribble)
            {
                // The key poses say when it hits the floor.
                Clip c = h.Moves.Of(h.Move);
                h.DribblePhase = 0.25f;
                if (c.Bounces((h.T - Dt) / h.Dur, h.T / h.Dur)) { h.DribblesSinceCatch++; Emit(Ev.Bounce, h.Id, 3); }
            }
            else if (dribbling)
            {
                // Out of a move, the ball carries on up from wherever the other hand picked it up.
                if (carry >= 0 && carry % 100 == (int)Act.Dribble && carrier == h.Id) h.DribblePhase = Body.Rising(h, was.Y);
                float rate = M.Lerp(1.55f, 2.3f, h.Speed / 6f);
                float p0 = h.DribblePhase;
                h.DribblePhase += rate * Dt;
                if (p0 % 1f < 0.5f && h.DribblePhase % 1f >= 0.5f) { h.DribblesSinceCatch++; Emit(Ev.Bounce, h.Id, 3); }
            }
            else h.DribblePhase = 0;
            Vector3 target = Body.BallPoint(h, dribbling);
            if (h.Grab > 0) target = Vector3.Lerp(target, h.Pos + h.Forward * h.CatchOff.X + h.RightDir * h.CatchOff.Z + new Vector3(0, h.CatchOff.Y, 0), M.Smooth(h.Grab));
            // Going into a dribble move and out of it, the ball flows from where it was. The gap dies away like a weight on a spring.
            bool move = h.Act == Act.Dribble;
            float yaw = h.Facing + h.Spin;
            if (carrier != h.Id) trail = trailV = default;
            else if (dribbling && carry != (int)h.Act + 100 * (int)h.Move && (move || carry % 100 == (int)Act.Dribble))
            {
                Vector3 gap = was + M.Flat(h.Vel) * Dt - target;
                trail = new Vector3(Vector3.Dot(gap, M.Right(yaw)), gap.Y, Vector3.Dot(gap, M.Dir(yaw)));
                trailV = default;
            }
            if (!dribbling) trail = trailV = default;
            carry = dribbling ? (int)h.Act + 100 * (int)h.Move : -1;
            carrier = h.Id;
            if (trail != default)
            {
                const float w = 24;
                float e = MathF.Exp(-w * Dt);
                Vector3 v = (trailV + trail * w) * Dt;
                trail = (trail + v) * e;
                trailV = (trailV - v * w) * e;
                target += M.Right(yaw) * trail.X + M.Dir(yaw) * trail.Z;
                target.Y = MathF.Max(Court.BallR, target.Y + trail.Y);
            }
            if (h.Act == Act.Pass) target = Body.Bring(h, was + M.Flat(h.Vel) * Dt);
            if (h.Act != Act.Gather && h.Act != Act.PumpFake) target = Body.Around(h, Ball, Time, target, pose);
            // Hands pull the ball in, so catches do not teleport it.
            Vector3 d = target - was;
            float max = (h.Act == Act.Pass ? 20f : 14f) * Dt + h.Speed * Dt;
            Ball.Pos = d.Length() > max ? was + d / d.Length() * max : target;
            Ball.Vel = (Ball.Pos - was) / Dt;
            // Fingers kill the spin, and a dribble pushed forward rolls a little.
            Ball.Spin = dribbling ? Ball.Back(h.Vel, -h.Speed * 2) : Ball.Spin * 0.7f;
        }

        // ---------------------------------------------------------------- shot quality

        /// <summary>0 wide open, 1 smothered.</summary>
        public float Contest(Player p)
        {
            float worst = 0;
            Vector3 toRim = M.Norm(M.Flat(-p.Pos), Vector3.UnitZ);
            foreach (Player o in Players)
            {
                if (o.Team == p.Team || !o.OnFeet) continue;
                Vector3 d = M.Flat(o.Pos - p.Pos);
                float dist = d.Length();
                float close = M.Clamp01(1 - (dist - 0.6f) / 1.35f);
                if (close <= 0) continue;
                float front = dist < 0.1f ? 1 : M.Lerp(0.45f, 1, Vector3.Dot(d / dist, toRim) * 0.5f + 0.6f);
                float hands = o.Act == Act.Jump ? 1 : o.HandsUp ? o.Hands == 2 ? 0.88f : 0.78f : 0.45f;
                float def = Court.DistToRim(p.Pos) < 3 ? o.Build.R.Interior : o.Build.R.Perimeter;
                float size = M.Clamp(1 + (o.StandReach - p.StandReach) * 0.5f, 0.75f, 1.25f);
                worst = MathF.Max(worst, close * front * hands * size * M.Lerp(0.75f, 1.1f, def / 99f));
            }
            return M.Clamp01(worst);
        }

        public float ShotRating(Player p)
        {
            if (Phase == Phase.FreeThrow) return M.Lerp(50, 95, (p.Build.R.Mid + p.Build.R.Three) / 198f);
            float r = Court.BeyondArc(p.Pos) ? p.Build.R.Three : p.Build.R.Mid;
            return M.Clamp(r + (p.Hot ? 12 : 0), 0, 99);
        }

        public float GreenWindow(Player p, float contest)
        {
            float far = M.Clamp01((Court.DistToRim(p.Pos) - 7.4f) / 3f);
            float window = Phase == Phase.FreeThrow ? M.Lerp(0.03f, 0.092f, ShotRating(p) / 99f) : M.Lerp(0.016f, 0.098f, M.Smooth((ShotRating(p) - 48) / 48f)) * (1 - Rush(p));
            return MathF.Max(OneTick, window * (1 - 0.6f * contest) * (0.65f + 0.35f * p.Stamina) * (1 - 0.6f * far) * (Court.BeyondArc(p.Pos) ? 0.88f : 1)
                * (Has(p.Team, Chemistry.CatchAndShoot) && assistTo == p.Id && assistFrom >= 0 && p.DribblesSinceCatch < 2 ? 1.2f : 1));
        }

        /// <summary>A perfect release is always green, for anyone from anywhere. For a poor shooter that is the one tick nearest the mark.</summary>
        const float OneTick = 0.015f;

        /// <summary>The rating for this spot, with 25 as no shooter at all. What separates shooters is that the bottom half of the scale is a long way down.</summary>
        float Skill(Player p) => M.Clamp01((ShotRating(p) - 25) / 74f);

        /// <summary>How much of a run is being pulled up out of, from 0 to 1. A fresh dribble move counts too.</summary>
        float Rushed(Player p) => MathF.Max(M.Clamp01((p.Speed - 1) / 4), Time - p.MovedAt < 0.6f ? 0.45f : 0);

        /// <summary>What shooting off the dribble costs. Real shooters are bothered by it far less.</summary>
        float Rush(Player p) => (p.Act == Act.Gather ? p.OffDribble : Holder == p ? Rushed(p) : 0) * M.Lerp(0.8f, 0.25f, Skill(p));

        /// <summary>
        /// How much a jump shot varies in speed and in direction, as a share of its speed. 0.01 is one part in a hundred, or about half a degree.
        /// Nothing here decides whether it goes in: that is up to the rim.
        /// </summary>
        public float Wobble(Player p, float contest)
        {
            if (Phase == Phase.FreeThrow) return M.Lerp(0.017f, 0.008f, (ShotRating(p) - 50) / 45f);
            return M.Lerp(0.027f, 0.008f, MathF.Pow(Skill(p), 0.7f)) * (1 + 0.6f * contest) * (1.3f - 0.3f * p.Stamina) * (1 + 0.8f * Rush(p));
        }

        /// <summary>Releasing this far outside the green, as a share of the meter, makes the shot that much short or long.</summary>
        internal const float Mistimed = 0.1f;

        /// <summary>An estimate for the computer of how often the rim will be kind to a shot outside the green window. The shot itself never uses it.</summary>
        public float MakeChance(Player p, float contest, float err)
        {
            // Fitted to shots thrown at the real rim: the error it forgives shrinks with distance.
            float room = 0.067f / MathF.Max(1, Court.DistToRim(p.Pos) - 0.4f), w = Wobble(p, contest), off = err * Mistimed;
            return (1 - MathF.Exp(-room * room / (2 * w * w))) * MathF.Exp(-off * off / (2 * (w * w + room * room)));
        }

        /// <summary>Wobble for a layup, which is softer and closer.</summary>
        float Touch(Player p, float contest) =>
            M.Lerp(0.125f, 0.062f, (p.Build.R.Layup + (p.Hot ? 8 : 0)) / 99f) * (1 + (p.Euro ? 0.6f : 0.9f) * contest * (Has(p.Team, Chemistry.Spacing) ? 0.85f : 1))
            * (contest > 0.2f && Has(1 - p.Team, Chemistry.Wall) ? 1.08f : 1);

        /// <summary>How far out a dunk can start. A faster run covers more of it in the air.</summary>
        public float DunkRange(Player p) => M.Lerp(1.9f, 4.1f, (p.Build.R.Dunk + p.Build.R.Vertical) / 198f) + 0.2f * M.Clamp(p.Speed - 4, 0, 3);

        public bool CanDunk(Player p) =>
            p.Build.R.Dunk >= 40 && p.StandReach + p.Leap + 0.12f > Court.RimY && Court.DistToRim(p.Pos) < DunkRange(p) && p.Pos.Z > -0.9f && p.Stamina > 0.08f;

        /// <summary>No defender between the player and the rim.</summary>
        public bool OpenLane(Player p)
        {
            foreach (Player o in Players)
                if (o.Team != p.Team && o.OnFeet && M.SegDist(o.Pos, p.Pos, Vector3.Zero, out float t) < 0.95f && t > 0.05f) return false;
            return true;
        }
    }
}
