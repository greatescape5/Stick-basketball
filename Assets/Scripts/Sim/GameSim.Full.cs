using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// Full-court rules: quarters, shot clock, inbounds, fouls and free throws.
    /// Every other rule is written as if the offense attacks the basket at the origin. When the ball changes sides here,
    /// the whole world turns half way round so that stays true, and Turned says which way it is facing.
    /// Anything outside the simulation should read positions through World.
    /// </summary>
    public sealed partial class GameSim
    {
        public const float ShotClockFull = 24;
        /// <summary>Team fouls in a quarter before every foul means free throws.</summary>
        public const int Bonus = 4;

        enum After { Default, Check, FreeThrows }

        public bool Turned { get; private set; }
        public int Quarter { get; private set; } = 1;
        public float GameClock { get; private set; }
        public float ShotClock { get; private set; } = ShotClockFull;
        public readonly int[] TeamFouls = new int[2];
        public int Inbounder { get; private set; } = -1;
        internal int Outlet = -1;
        internal float InboundAt;

        int opening;
        After after;
        Player fouler;
        bool ftShot, ftReady;
        int ftShooter = -1, ftLeft;
        float ftWait;

        /// <summary>What a basket inside the arc is worth.</summary>
        int Inside => Config.Full ? 2 : 1;
        public int Points(Vector3 at) => Court.BeyondArc(at) ? Inside + 1 : Inside;

        // ---------------------------------------------------------------- ends

        public Vector3 World(Vector3 p) => Turned ? Court.Turn(p) : p;
        public float WorldFacing(Player p) => p.Facing + p.Spin + (Turned ? MathF.PI : 0);

        PlayerInput Local(PlayerInput i)
        {
            if (Turned) { i.Move = -i.Move; i.StickWorld = -i.StickWorld; }
            return i;
        }

        void SetPossession(int team)
        {
            Possession = team;
            if (!Config.Full || Turned == (team == 1)) return;
            Turned = !Turned;
            Ball.Pos = Court.Turn(Ball.Pos); Ball.PassTo = Court.Turn(Ball.PassTo); Ball.Vel = Court.TurnDir(Ball.Vel); Ball.Spin = Court.TurnDir(Ball.Spin);
            foreach (Player p in Players)
            {
                p.Pos = Court.Turn(p.Pos); p.From = Court.Turn(p.From); p.To = Court.Turn(p.To);
                p.Vel = Court.TurnDir(p.Vel); p.Impact = Court.TurnDir(p.Impact); p.Push = Court.TurnDir(p.Push);
                p.GrabAt = Court.Turn(p.GrabAt); p.PlantFoot = Court.Turn(p.PlantFoot);
                p.Facing += p.Facing > 0 ? -MathF.PI : MathF.PI; p.PassYaw += MathF.PI; p.PassAim += MathF.PI;
                if (p.Act == Act.Hang || p.Act == Act.Dunk || p.Act == Act.Layup) Drop(p);   // that basket is behind them now
            }
            cpu.Turn();
        }

        // ---------------------------------------------------------------- clocks

        void Clocks()
        {
            if (Inbounder >= 0)
            {
                if (Holder?.Id == Inbounder) return;    // both clocks wait for the ball to come in
                Inbounder = -1;
                PossessionStart = Time;
            }
            GameClock = MathF.Max(0, GameClock - Dt);
            bool shot = Ball.State == BallState.Shot || fouler != null;
            if (GameClock <= 0 && !shot) { EndQuarter(); return; }
            if (shot) return;
            ShotClock = MathF.Max(0, ShotClock - Dt);
            if (ShotClock > 0 || Ball.State == BallState.Loose) return;
            if (Holder != null) Holder.Stats.Tov++;
            Emit(Ev.Buzzer, -1, 1, "SHOT CLOCK");
            EndPlay(1 - Possession);
        }

        void Resume()
        {
            if (!Config.Full) { StartCheck(nextPossession); return; }
            foreach (Player p in Players) if (p.Act == Act.Hang || p.Act == Act.Dunk || p.Act == Act.Layup) return;
            if (after == After.FreeThrows) StartFreeThrows();
            else if (GameClock <= 0) EndQuarter();
            else if (after == After.Check) StartCheck(nextPossession);
            else StartInbound(nextPossession);
        }

        void EndQuarter()
        {
            if (Quarter >= 4 && Score[0] != Score[1])
            {
                Phase = Phase.Over; PhaseTime = 0;
                Emit(Ev.GameOver);
                foreach (Player o in Players) if (o.Team == Winner && o.OnFeet && !o.Airborne) o.Set(Act.Cheer, 99);
                return;
            }
            Quarter++;
            GameClock = Quarter > 4 ? Config.QuarterSeconds * 0.4f : Config.QuarterSeconds;
            TeamFouls[0] = TeamFouls[1] = 0;
            Emit(Ev.Buzzer, -1, 1, Quarter > 4 ? "OVERTIME" : "QUARTER " + Quarter);
            foreach (Player p in Players) p.Stamina = 1;
            StartCheck(Quarter == 2 || Quarter == 3 ? 1 - opening : Quarter == 4 ? opening : (opening + Quarter) % 2);
        }

        // ---------------------------------------------------------------- inbounds

        internal static readonly Vector3 InboundSpot = new Vector3(1.8f, 0, Court.Length + 2.1f);

        void StartInbound(int team)
        {
            SetPossession(team);
            Phase = Phase.Live;
            PhaseTime = 0;
            NeedsClear = false;
            ShotClock = ShotClockFull;
            MatchUp();
            Player by = null, to = null;
            foreach (Player p in Players)
            {
                if (p.Team != team || Human[p.Id].HasValue) continue;
                if (by == null || M.FlatDist(p.Pos, InboundSpot) < M.FlatDist(by.Pos, InboundSpot)) by = p;
            }
            foreach (Player p in Players)
                if (p.Team == team && p != by && (to == null || Human[p.Id].HasValue || !Human[to.Id].HasValue && p.Build.R.Handles > to.Build.R.Handles)) to = p;
            Ball.Shooter = Ball.Passer = -1;
            assistFrom = -1;
            Give(by);
            Inbounder = by.Id; Outlet = to.Id; InboundAt = Time;
        }

        // ---------------------------------------------------------------- fouls

        /// <summary>A defender in the air or reaching beside a shooter may hit them. The call waits for the shot to land.</summary>
        void RollFoul(Player s)
        {
            if (!Config.Full || ftShot) return;
            foreach (Player o in Players)
            {
                if (o.Team == s.Team || o.Act != Act.Jump && o.Act != Act.Steal || M.FlatDist(o.Pos, s.Pos) > 1.0f) continue;
                if (!Rng.Chance(o.Act == Act.Steal ? 0.3f : s.Act == Act.Gather ? 0.12f : 0.24f)) continue;
                fouler = o;
                return;
            }
        }

        void Foul(Player by, Player on, int shots, string call)
        {
            fouler = null;
            by.Stats.Fouls++;
            TeamFouls[by.Team]++;
            if (shots == 0 && TeamFouls[by.Team] > Bonus) shots = 2;
            if (by.Stats.Fouls > Config.FoulLimit) shots++;
            Emit(Ev.Foul, by.Id, shots, call);
            EndPlay(on.Team);
            after = shots > 0 ? After.FreeThrows : After.Check;
            ftShooter = on.Id; ftLeft = shots;
        }

        void StartFreeThrows()
        {
            SetPossession(Players[ftShooter].Team);
            Phase = Phase.FreeThrow;
            PhaseTime = 0;
            ftReady = false;
            ftWait = 0;
        }

        /// <summary>Rebounders take the lane, defense closest to the rim. Everyone else waits behind the arc.</summary>
        Vector3 LineSpot(Player p)
        {
            Player s = Players[ftShooter];
            if (p == s) return new Vector3(0, 0, Court.LineZ + 0.12f);
            int n = 0;
            foreach (Player o in Players) if (o.Team == p.Team && o != s && o.Id < p.Id) n++;
            float side = n % 2 == 0 ? 2.75f : -2.75f;
            if (p.Team == s.Team) return n < 2 ? new Vector3(side, 0, 2.1f) : new Vector3(side * 1.5f, 0, 7.6f);
            return n < 2 ? new Vector3(side, 0, 1.0f) : n < 4 ? new Vector3(side, 0, 3.1f) : new Vector3(0, 0, 8.4f);
        }

        void LineUp()
        {
            Player s = Players[ftShooter];
            if (!ftReady)
            {
                bool set = PhaseTime > 0.8f;
                foreach (Player p in Players) if (!p.CanAct || M.FlatDist(p.Pos, LineSpot(p)) > 0.6f) set = false;
                if (!set && (PhaseTime < 7 || !s.CanAct)) return;
                s.Pos = LineSpot(s);
                ftReady = true;
                ftWait = 1;
            }
            if (Ball.State == BallState.Held && Ball.Holder == s.Id || Ball.ShotLive) return;
            ftWait += Dt;
            if (ftWait < 1 || !s.CanAct) return;
            Give(s);
            s.Pos = LineSpot(s); s.Vel = Vector3.Zero;
            s.Stamina = MathF.Max(s.Stamina, 0.6f);
            ftWait = 0; ftGiven = Time;
        }

        float ftGiven;

        PlayerInput AtLine(Player p)
        {
            if (p.Id != ftShooter || !ftReady) return WalkTo(p, LineSpot(p));
            // Someone who has put the controller down does not hold up the game.
            if (Human[p.Id].HasValue && Time - ftGiven < 10) return new PlayerInput { Shoot = Human[p.Id].Value.Shoot };
            return cpu.FreeThrow(p, Time - ftGiven);
        }

        void FreeThrowUp()
        {
            ftWait = 0;
            if (--ftLeft > 0) return;
            // The last one is live as soon as it leaves the hand, so everyone can go for the rebound.
            Phase = Phase.Live;
            PhaseTime = 0;
            ShotClock = ShotClockFull;
        }

        void FreeThrowIn(Player p)
        {
            p.Stats.Ftm++; p.Stats.Pts++;
            Score[p.Team]++;
            foreach (Player o in Players) o.Stats.PlusMinus += o.Team == p.Team ? 1 : -1;
            Emit(Ev.Score, p.Id, 1);
            Ball.ShotLive = false;
            Ball.State = BallState.Loose;
            if (Phase == Phase.FreeThrow) return;
            Ball.Shooter = -1;
            EndPlay(1 - p.Team);
        }
    }
}
