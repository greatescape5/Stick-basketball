using System;
using System.Numerics;

namespace DH.Sim
{
    public sealed partial class GameSim
    {
        const float DoubleTap = 0.22f;

        // ---------------------------------------------------------------- buttons

        static bool Down(bool now, bool was) => now && !was;

        void Buttons(Player p)
        {
            PlayerInput i = p.In, w = p.Prev;
            bool stickHit = i.Stick.Length() > 0.6f && w.Stick.Length() <= 0.6f;
            if (!i.Shoot) p.WaitShootUp = false;
            if (!i.Stance) p.WaitPostUp = false;
            // A hand that is already up is the one they jump with.
            int had = p.HandsUp ? p.Hands : 0;
            p.HandsUp = false;
            p.Stance = false;
            p.Post = p.BoxOut = false;
            // Up is both hands. Tilted to a side, only that hand goes up, and they can still move.
            bool raise = i.Stick.Y > 0.5f;
            int hands = MathF.Abs(i.Stick.X) < 0.35f ? 2 : Vector3.Dot(new Vector3(i.StickWorld.X, 0, i.StickWorld.Y), p.RightDir) >= 0 ? 1 : -1;

            if (Ball.State == BallState.Held && Ball.Holder == p.Id) { OnBall(p, i, w, stickHit); return; }

            bool ours = Possession == p.Team && Ball.State != BallState.Loose && Ball.State != BallState.Shot;
            if (ours)
            {
                if (Down(i.Pass, w.Pass)) { CallFor = p.Id; CallUntil = Time + 1.2f; }
                return;
            }

            if (!p.CanAct) return;
            // Low on defense, or a box out while a shot is up: the same button, and stick down does it too.
            bool low = i.Stance || i.Stick.Y < -0.6f;
            if (Ball.State != BallState.Held)
            {
                // The same button as a block. Secure stops it from throwing away the ball just caught.
                if (Down(i.Lob, w.Lob)) { Jump(p, had != 0 ? had : raise ? hands : 0); return; }
                p.BoxOut = p.Stance = low && Ball.Shooter >= 0;
                // Hands stay up in front of a pass or a shot, until it is there to be rebounded.
                if (raise && Ball.State != BallState.Loose && !OffRim) { p.HandsUp = true; p.Hands = hands; }
                return;
            }
            if (Down(i.Lob, w.Lob)) { Jump(p, had != 0 ? had : raise ? hands : 0); return; }
            p.Stance = low;
            p.HandsUp = raise;
            if (raise) p.Hands = hands;
            if (Down(i.Shoot, w.Shoot) && !p.WaitShootUp && p.StealCooldown <= 0) { p.Set(Act.Steal, 0.36f); p.Released = false; p.StealCooldown = 0.75f; }
            else if (Down(i.Bounce, w.Bounce)) p.Set(Act.Charge, 0.8f);
        }

        /// <summary>A pass pressed during a dribble move is thrown when the move ends. The last press counts.</summary>
        void KeepPass(Player p, PlayerInput i, PlayerInput w)
        {
            void Keep(Player.Throw kind, Player to = null) { p.NextPass = kind; p.NextPassTo = to?.Id ?? -1; p.NextPassAt = Time; p.LobAt = p.BounceAt = p.NextAt = -9; }
            if (i.Icon)
            {
                int pick = Down(i.Pass, w.Pass) ? 0 : Down(i.Bounce, w.Bounce) ? 1 : Down(i.Shoot, w.Shoot) ? 2 : Down(i.Lob, w.Lob) ? 3 : -1;
                if (pick >= 0 && MateAt(p, pick) is Player t) Keep(Player.Throw.Chest, t);
                return;
            }
            // A single tap goes on waiting for the second one, as it does outside a move.
            if (Down(i.Lob, w.Lob) && Time > p.NoLobUntil)
            {
                if (Time - p.LobAt < DoubleTap) Keep(Player.Throw.Oop);
                else { p.LobAt = Time; p.BounceAt = p.NextPassAt = p.NextAt = -9; }
            }
            if (Down(i.Bounce, w.Bounce))
            {
                if (Time - p.BounceAt < DoubleTap) Keep(Player.Throw.Special);
                else { p.BounceAt = Time; p.LobAt = p.NextPassAt = p.NextAt = -9; }
            }
            if (Down(i.Pass, w.Pass)) Keep(Player.Throw.Chest);
        }

        void OnBall(Player p, PlayerInput i, PlayerInput w, bool stickHit)
        {
            if (Down(i.Screen, w.Screen)) { ScreenFor = p.Id; ScreenUntil = Time + 3.5f; }
            p.Going += (MathF.Min(M.FlatDist(p.Pos, p.BallAt) / Dt, 8) - p.Going) * 0.15f;
            p.BallAt = p.Pos;
            // A press that comes while a move is finishing is kept for the end of it.
            if (stickHit && (p.Act == Act.Dribble || p.CanAct && p.MoveCooldown > 0)) { p.Next = i.Stick; p.NextWorld = i.StickWorld; p.NextAt = Time; p.NextPassAt = -9; stickHit = false; }
            if (p.Act == Act.Dribble) KeepPass(p, i, w);
            if (!p.CanAct) return;
            if (p.NextPassAt > 0)
            {
                bool fresh = Time - p.NextPassAt < 0.8f;
                p.NextPassAt = -9;
                if (fresh && (p.NextPass != Player.Throw.Oop || !AlleyOop(p)))
                {
                    Player t = p.NextPassTo >= 0 ? Players[p.NextPassTo] : PassTarget(p);
                    if (t != null) WindUp(p, t, p.NextPass == Player.Throw.Oop ? Player.Throw.Lob : p.NextPass);
                }
                if (!p.CanAct) return;
            }
            if (p.NextAt > 0 && p.MoveCooldown <= 0)
            {
                if (Time - p.NextAt < 0.8f && !stickHit) { i.Stick = p.Next; i.StickWorld = p.NextWorld; stickHit = true; }
                p.NextAt = -9;
            }
            p.Post = i.Stance && !p.WaitPostUp;

            if (i.Icon)
            {
                int pick = Down(i.Pass, w.Pass) ? 0 : Down(i.Bounce, w.Bounce) ? 1 : Down(i.Shoot, w.Shoot) ? 2 : Down(i.Lob, w.Lob) ? 3 : -1;
                Player t = pick < 0 ? null : MateAt(p, pick);
                if (t != null) Pass(p, false, false, false, t);
                return;
            }

            // Lob and bounce wait a moment for a second tap, which turns them into an alley-oop or a special pass.
            if (Down(i.Lob, w.Lob) && Time > p.NoLobUntil)
            {
                if (Time - p.LobAt < DoubleTap) { p.LobAt = -9; if (!AlleyOop(p)) Pass(p, true, false, false); return; }
                p.LobAt = Time;
            }
            else if (p.LobAt > 0 && Time - p.LobAt >= DoubleTap) { p.LobAt = -9; Pass(p, true, false, false); return; }
            if (Down(i.Bounce, w.Bounce))
            {
                if (Time - p.BounceAt < DoubleTap) { p.BounceAt = -9; Pass(p, false, false, true); return; }
                p.BounceAt = Time;
            }
            else if (p.BounceAt > 0 && Time - p.BounceAt >= DoubleTap) { p.BounceAt = -9; Pass(p, false, true, false); return; }
            if (Down(i.Pass, w.Pass)) { Pass(p, false, false, false); return; }

            if (Down(i.Shoot, w.Shoot) && !p.WaitShootUp)
            {
                if (Uncleared(p)) return;
                if (Time - p.LastFakeAt < 0.4f && p.FakeSpeed > 2.5f && Court.DistToRim(p.Pos) < 5f) { Layup(p, true); return; }
                Gather(p);
                return;
            }

            // Stick straight down: a flick is a step-back, holding it is a jump shot released with the stick.
            if (p.StickDownAt >= 0)
            {
                bool still = i.Stick.Y < -0.6f;
                if (still && Time - p.StickDownAt < 0.15f) return;
                p.StickDownAt = -9;
                if (still)
                {
                    if (Uncleared(p)) return;
                    Gather(p);
                    p.StickShot = true;
                }
                else if (p.MoveCooldown <= 0) Dribble(p, -1, 0, false);
                return;
            }
            // A dunk asked for on the way in waits for the right distance, while the stick is held or for a moment after a tap.
            if (i.Sprint && i.Stick.Length() > 0.6f && (p.AskAt > 0 || AtRim(p) && (stickHit || p.Going > 2.5f && p.MoveCooldown <= 0)) && !NeedsClear && Dunker(p))
            {
                // Still holding it after a move asks as well.
                bool first = p.AskAt <= 0;
                bool big = AsksBig(p, i.Stick);
                if (!first && !stickHit || Court.DistToRim(p.Pos) < 11 && (i.Stick.Y > 0.6f || big && Big(p) && OpenLane(p))) { if (first || stickHit) p.AskFrom = Time; p.Ask = i.Stick; p.AskAt = Time; }
            }
            if (p.AskAt > 0)
            {
                bool big = p.Ask.Y < -0.4f || MathF.Abs(p.Ask.X) > 0.6f && p.Ask.Y < 0.4f;
                // Being bumped off line by a defender does not cancel it. Turning away does.
                if (!i.Sprint || p.Pos.Z < 0 || Vector3.Dot(p.Vel, -M.Flat(p.Pos)) < -0.3f || Time - p.AskAt > 1 || stickHit && p.AskAt < Time) p.AskAt = -9;
                else if (big && CanFly(p) || CanDunk(p) && AtRim(p)) { p.AskAt = -9; StartDunk(p, p.Ask); return; }
                else if (p.Going < 2.2f && Time - p.AskFrom > 0.35f && p.MoveCooldown <= 0)
                {
                    // Somebody is standing in the way: size them up instead of leaning on them.
                    p.AskAt = -9;
                    Dribble(p, p.Ask.Y, p.Ask.X, false);
                    return;
                }
                else return;
            }
            if (!stickHit) return;
            if (!i.Sprint && i.Stick.Y < -0.6f && MathF.Abs(i.Stick.X) < 0.45f) { p.StickDownAt = Time; return; }
            float d = Court.DistToRim(p.Pos);
            bool finish = d < MathF.Max(3.6f, DunkRange(p));
            if (i.Sprint && CanFly(p) && AsksBig(p, i.Stick) && !Uncleared(p)) { StartDunk(p, i.Stick); return; }
            if (finish && i.Sprint)
            {
                if (Uncleared(p)) return;
                if (CanDunk(p)) StartDunk(p, i.Stick); else if (d < 3.6f) Layup(p, false);
                return;
            }
            if (finish && i.Stick.Y > 0.6f)
            {
                if (Uncleared(p)) return;
                Layup(p, false);
                return;
            }
            if (p.MoveCooldown > 0) return;
            Vector3 s = new Vector3(i.StickWorld.X, 0, i.StickWorld.Y);
            float ahead = Vector3.Dot(s, p.Forward), side = Vector3.Dot(s, p.RightDir);
            // Straight sideways on the way to the rim is a crossover from any angle, not a spin or a hesitation.
            if (i.Sprint && MathF.Abs(i.Stick.X) > 0.6f && MathF.Abs(i.Stick.Y) < 0.4f && MathF.Abs(side) > 0.3f && AtRim(p)) { ahead = 0; side = MathF.Sign(side); }
            Dribble(p, ahead, side, i.Sprint);
        }

        bool Uncleared(Player p)
        {
            if (!NeedsClear) return false;
            ShotFeedback = "TAKE IT BACK";
            ShotFeedbackAt = Time;
            return true;
        }

        // ---------------------------------------------------------------- starting actions

        void Gather(Player p)
        {
            p.Set(Act.Gather, 99);
            p.Released = false;
            p.StickShot = false;
            p.Hand = p.ShotHand;
            p.MeterDur = M.Lerp(0.68f, 0.56f, ShotRating(p) / 99f);
            p.FakeSpeed = p.Speed;
            p.OffDribble = Rushed(p);
            p.GreenHalf = GreenWindow(p, Contest(p));
        }

        /// <summary>hands is which to go up with at a shooter, as in Player.Hands. 0 is the one nearer the ball.</summary>
        void Jump(Player p, int hands = 0)
        {
            if (p.Stamina < 0.05f) return;
            p.Stamina -= 0.05f;
            p.Set(Act.Jump, 9);
            p.Released = false;
            p.JumpH = p.Leap;
            p.Load = LoadTime(p);
            p.ArmsUp = 0;
            p.Blocking = !Rebounding && Ball.State != BallState.Loose;
            // Hands that were already up at the shooter stay there through the dip.
            if (p.Blocking && hands != 0) p.ArmsUp = 1;
            p.Hands = !p.Blocking ? 2 : hands != 0 ? hands : Vector3.Dot(Ball.Pos - p.Pos, p.RightDir) >= 0 ? 1 : -1;
            if (p.Blocking && !p.HandsUp) p.Aim = Ball.Pos + new Vector3(0, 0.5f, 0);
            // The foot that is further through its stride takes the last step.
            p.StepSide = p.Stride < 0.5f ? 1 : -1;
        }

        /// <summary>
        /// A block goes up off a quick dip. For a rebound there is time for a real one: a last step, knees bent and arms back,
        /// as long as it takes for the top of the jump to meet the ball.
        /// </summary>
        float LoadTime(Player p)
        {
            if (!Rebounding) return 0.1f;
            return M.Clamp(Spare(p), Human[p.Id].HasValue ? 0.1f : 0.14f, 0.27f);
        }

        /// <summary>How long until a jumper has to leave the floor to meet the ball near the top of their jump. Below zero it is too late.</summary>
        internal float Spare(Player p)
        {
            float y = Ball.Pos.Y - p.StandReach - p.Leap * 0.65f, v = Ball.Vel.Y, root = v * v + 2 * M.G * y;
            return root < 0 ? -1 : (v + MathF.Sqrt(root)) / M.G - MathF.Sqrt(2 * p.Leap / M.G) * 0.41f;
        }

        /// <summary>A miss is off the rim or a shot is loose, so a jump is for the ball and not at a shooter.</summary>
        internal bool Rebounding => Phase == Phase.Live && Ball.Shooter >= 0 && (Ball.State == BallState.Loose || Ball.State == BallState.Shot && OffRim);

        // ---------------------------------------------------------------- rebounding

        /// <summary>The shot has hit the rim or board, so everyone can see where it is going.</summary>
        bool OffRim => (Ball.Rolled & (1 << 30)) != 0;

        /// <summary>Where a miss will come down to jumping height. Before it hits the rim that is only a guess.</summary>
        internal Vector3 Landing() => Ball.State == BallState.Shot && !OffRim
            ? M.Norm(M.Flat(-Ball.Vel), Vector3.UnitZ) * -0.9f + new Vector3(0, 0, 1)
            : M.Flat(Ball.PredictAt(2.4f));

        /// <summary>A jumper drifts under the ball, to where their hands will meet it. A person gets more help than the computer, which never mistimes it.</summary>
        void Reach(Player p)
        {
            if (Phase != Phase.Live || p.Released || Ball.Shooter < 0 || Ball.State != BallState.Loose && !(Ball.State == BallState.Shot && OffRim)) return;
            float v = MathF.Sqrt(2 * M.G * p.JumpH), t0 = p.T - p.Load, best = 99;
            Vector3 go = default;
            for (float t = 0.05f; t < 0.7f; t += 0.05f)
            {
                float up = MathF.Max(0, v * (t0 + t) - 0.5f * M.G * (t0 + t) * (t0 + t)), y = Ball.Pos.Y + Ball.Vel.Y * t - 0.5f * M.G * t * t;
                if (y > up + p.StandReach || y < 0.8f) continue;
                Vector3 d = M.Flat(Ball.Pos + Ball.Vel * t - p.Pos) / t;
                if (d.Length() < best) { best = d.Length(); go = d; }
            }
            bool person = Human[p.Id].HasValue;
            if (best > (person ? 7 : 3)) return;
            float cap = person ? 4.6f : 1.6f;
            if (best > cap) go *= cap / best;
            Vector3 dv = go - M.Flat(p.Vel);
            float most = (person ? 34 : 10) * Dt, l = dv.Length();
            p.Vel = M.Flat(p.Vel) + (l > most ? dv / l * most : dv);
        }

        /// <summary>Feet: a person near a miss leans toward where it will land, and one boxing out gets between their opponent and that spot.</summary>
        Vector3 Crash(Player p, Vector3 want)
        {
            if (Phase != Phase.Live || !Human[p.Id].HasValue || Ball.Shooter < 0 || Ball.State != BallState.Loose && Ball.State != BallState.Shot) return want;
            Vector3 land = Landing();
            if (p.BoxOut)
            {
                Player man = null;
                foreach (Player o in Opponents(p)) if (o.OnFeet && (man == null || M.FlatDist(o.Pos, p.Pos) < M.FlatDist(man.Pos, p.Pos))) man = o;
                if (man == null || M.FlatDist(man.Pos, p.Pos) > 3 || want.Length() > 0.5f) return want;
                Vector3 at = man.Pos + M.Norm(M.Flat(land - man.Pos), Vector3.UnitZ) * 0.72f;
                Vector3 d = M.Flat(at - p.Pos) * 2.5f;
                return d.Length() > 1 ? Vector3.Normalize(d) : d;
            }
            if (Ball.State == BallState.Shot && !OffRim) return want;
            Vector3 to = land - M.Flat(p.Pos);
            float far = to.Length();
            // Never against the way they are pushing.
            if (far < 0.15f || far > 3.2f || Vector3.Dot(want, to) < 0) return want;
            want += to / far * MathF.Min(0.65f, far);
            return want.Length() > 1 ? Vector3.Normalize(want) : want;
        }

        void Dribble(Player p, float fwd, float side, bool sprint, bool behind = false)
        {
            p.Set(Act.Dribble, 0.4f);
            p.MoveSide = side >= 0 ? 1 : -1;
            p.FromHand = p.Hand;
            // The ball only changes hands when the move goes away from the one it is in.
            p.Keeps = p.MoveSide == p.FromHand;
            Vector3 f = p.Forward, r = p.RightDir * p.MoveSide;
            // Tired legs make for slow moves that fool nobody.
            // Straight after another move at a sprint, the ball goes behind the back.
            bool again = Time - p.MovedAt < 1.3f;
            float fresh = Fresh(p), q = M.Lerp(0.8f, 1.12f, p.Build.R.Handles / 99f) * M.Lerp(0.55f, 1, fresh);
            if (fwd < -0.35f && MathF.Abs(side) > 0.35f) { p.Move = DribbleMove.Spin; p.Go = (f * 2.6f + r * 3.6f) * q; }
            else if (fwd < -0.6f) { p.Move = DribbleMove.StepBack; p.Keeps = true; p.Go = -f * 5.2f * q; }
            else if (fwd > 0.7f) { p.Move = DribbleMove.Hesi; p.Keeps = true; p.Go = p.Vel * 0.35f; }
            else { p.Move = p.Keeps ? DribbleMove.InOut : behind || again && sprint ? DribbleMove.BehindBack : DribbleMove.Crossover; p.Go = (r * 4.9f + f * (sprint ? 2.9f : 1.3f)) * q; }
            // At a run the move bends the run instead of stopping it.
            float run = Vector3.Dot(p.Vel, f);
            p.Glide = sprint && run > 3.5f && (p.Move == DribbleMove.Crossover || p.Move == DribbleMove.BehindBack || p.Move == DribbleMove.InOut) ? run * M.Lerp(0.72f, 0.88f, p.Build.R.Handles / 99f) * M.Lerp(0.75f, 1, fresh) : 0;
            if (p.Glide > 0) p.Go = r * 3.6f * q + f * p.Glide;
            if (!p.Keeps) p.Hand = p.MoveSide;
            p.Spin = 0;
            Clip c = p.Moves.Of(p.Move);
            p.Dur = c.Time * M.Lerp(1.3f, 1, fresh);
            p.Went = false;
            // Sells the drive the other way first.
            if (c.Burst <= 0) Burst(p); else if (p.Glide <= 0) p.Vel = p.Vel * 0.55f - r * 1.1f * q;
            p.Chain = again ? Math.Min(p.Chain + 1, 3) : 0;
            p.MovedAt = Time;
            p.Stamina = MathF.Max(0, p.Stamina - MoveCost(p));
        }

        /// <summary>Does this move now, whatever the situation. For the animation builder, in MoveBook order.</summary>
        internal void Perform(Player p, int move)
        {
            if (MoveBook.IsDunk(move)) { BeginDunk(p, (DunkStyle)(move - MoveBook.Dribbles)); p.Oop = false; return; }
            DribbleMove m = (DribbleMove)move;
            float away = -p.Hand;
            if (m == DribbleMove.Spin) Dribble(p, -0.7f, away * 0.7f, false);
            else if (m == DribbleMove.StepBack) Dribble(p, -1, 0, false);
            else if (m == DribbleMove.Hesi) Dribble(p, 1, 0, false);
            else Dribble(p, 0, m == DribbleMove.InOut ? p.Hand : away, m == DribbleMove.BehindBack, m == DribbleMove.BehindBack);
        }

        internal static bool Fancy(DunkStyle s) => s >= DunkStyle.Windmill && s != DunkStyle.OneHand;

        /// <summary>The fake is over and the body goes.</summary>
        void Burst(Player p)
        {
            p.Went = true;
            if (p.Glide <= 0) p.Vel = p.Go;
            Ankles(p);
        }

        /// <summary>1 with energy for a full-speed dribble move, down to 0 when spent.</summary>
        static float Fresh(Player p) => M.Clamp01(p.Stamina / 0.25f);

        /// <summary>Share of the energy bar each dribble move takes, for an average player. Good handles and stamina make it cheaper, and stringing moves together dearer.</summary>
        static float MoveCost(Player p)
        {
            float cost = p.Move == DribbleMove.Hesi ? 0.06f : p.Move == DribbleMove.Crossover || p.Move == DribbleMove.InOut ? 0.09f : p.Move == DribbleMove.BehindBack ? 0.11f : p.Move == DribbleMove.StepBack ? 0.13f : 0.15f;
            return cost * M.Lerp(1.5f, 0.75f, (p.Build.R.Handles + p.Build.R.Stamina) / 198f) * (1 + 0.25f * p.Chain);
        }

        void Ankles(Player p)
        {
            foreach (Player o in Players)
            {
                if (o.Team == p.Team || !o.CanAct || M.FlatDist(o.Pos, p.Pos) > 2.1f) continue;
                if (Vector3.Dot(M.Norm(M.Flat(o.Pos - p.Pos), p.Forward), p.Forward) < 0.2f) continue;
                float chance = 0.08f + (p.Build.R.Handles - o.Build.R.Perimeter) / 330f;
                if (Vector3.Dot(o.Vel, p.RightDir * p.MoveSide) < -1f) chance += 0.16f;
                if (o.Sprinting) chance += 0.08f;
                if (!Rng.Chance(M.Clamp(chance, 0.02f, 0.4f) * Fresh(p))) continue;
                bool fall = Rng.Chance(0.3f);
                Vector3 push = p.RightDir * -p.MoveSide * 2.2f;
                if (fall) { Knock(o, push, 1.3f); p.Stats.Highlights++; }
                else Stagger(o, push, 0.65f);
                p.Stats.Ankles++;
                Emit(Ev.Ankles, p.Id, fall ? 2 : 1, fall ? "ANKLE BREAKER" : null);
            }
        }

        void Pass(Player p, bool lob, bool bounce, bool special, Player to = null)
        {
            Player t = to ?? PassTarget(p);
            if (t != null) WindUp(p, t, special ? Player.Throw.Special : lob ? Player.Throw.Lob : bounce ? Player.Throw.Bounce : Player.Throw.Chest);
        }

        /// <summary>How far off line the body can be when a pass leaves the hands, in radians. A no-look pass leaves from further round.</summary>
        const float PassAngle = 0.7f, NoLook = 1.2f;

        /// <summary>The ball stays in the hands until the body has come round. Already facing the right way, it leaves as soon as both hands have it.</summary>
        void WindUp(Player p, Player t, Player.Throw kind)
        {
            p.Pass = kind;
            p.PassTo = t.Id;
            p.Set(Act.Pass, 0.28f);
            p.Released = false;
            CallFor = -1;
            p.PassAim = Aim(p);
            // Almost straight behind, they turn to the side the ball is on, so it does not have to come across.
            float off = MathF.IEEERemainder(p.PassAim - p.Facing, 2 * MathF.PI);
            p.PassWay = (MathF.Abs(off) > 2.7f ? Body.Round(p, Ball.Pos) : off) >= 0 ? 1 : -1;
            LetGo(p);
        }

        static float Aim(Player p, Player t) => M.Yaw(p.Pass == Player.Throw.Oop ? OopPoint(t) - p.Pos : t.Pos + M.Flat(t.Vel) * 0.3f - p.Pos);
        float Aim(Player p) => Aim(p, Players[p.PassTo]);

        /// <summary>Turn to where the pass goes, and throw it once round and with the ball up in the hands.</summary>
        void LetGo(Player p)
        {
            Player t = Players[p.PassTo];
            bool oop = p.Pass == Player.Throw.Oop, special = p.Pass == Player.Throw.Special;
            p.PassAim = Aim(p);
            float off = Body.ToPass(p), most = special ? NoLook : PassAngle;
            // A no-look pass only turns as far as it has to, and a little over, because the angle grows while they run.
            p.PassYaw = p.Facing + M.Clamp(special ? off - M.Clamp(off, -NoLook + 0.15f, NoLook - 0.15f) : off, -3, 3);
            if ((MathF.Abs(off) > most + 0.01f || (Ball.Pos - Body.BallPoint(p, false)).Length() > 0.3f) && p.T < 0.4f) return;
            p.Released = true;
            p.T = 0;
            if (oop && ThrowOop(p)) return;
            Throw(p, t, oop || p.Pass == Player.Throw.Lob, p.Pass == Player.Throw.Bounce, special);
        }

        void Throw(Player p, Player t, bool lob, bool bounce, bool special)
        {
            float dist = M.FlatDist(p.Pos, t.Pos);
            float speed = lob ? 8.5f : bounce ? 10.5f : special ? 13.5f : M.Lerp(12, 15.5f, p.Build.R.Passing / 99f);
            float time = MathF.Max(0.16f, dist / speed) + (lob ? 0.3f : 0);
            Vector3 lead = t.Pos + M.Flat(t.Vel) * time * 0.85f;
            lead.X = M.Clamp(lead.X, -Court.FenceX + 0.5f, Court.FenceX - 0.5f);
            float miss = M.Lerp(0.32f, 0.04f, p.Build.R.Passing / 99f) * (special ? 1.7f : 1) * (dist / 7f);
            lead += new Vector3(Rng.Gauss() * miss, t.Build.Height * (bounce ? 0.45f : 0.68f), Rng.Gauss() * miss);
            Vector3 from = FromHands(p.Pos + new Vector3(0, p.Build.Height * (lob ? 0.95f : 0.68f), 0) + M.Norm(M.Flat(lead - p.Pos), p.Forward) * 0.45f);
            p.PassAim = M.Yaw(lead - p.Pos);
            if (!special) p.PassYaw = p.PassAim;
            p.NoCatchUntil = Time + 0.35f;
            // A bounce pass hits the floor on the way, low enough to slip under most hands.
            Vector3 vel = bounce ? BouncePass(from, lead, ref time) : Ball.Timed(from, lead, time);
            Ball.Passer = p.Id; Ball.LastTouch = p.Id; Ball.Shooter = -1;
            Ball.Launch(BallState.Pass, from, vel, Ball.Back(vel, 9));
            Ball.Target = t.Id; Ball.PassTo = lead; Ball.PassTime = time; Ball.Lob = lob;
        }

        /// <summary>A pass leaves from near where the ball already is, so it never skips across the body.</summary>
        Vector3 FromHands(Vector3 best)
        {
            Vector3 from = Toward(Ball.Pos, best, 0.45f);
            from.Y = MathF.Max(from.Y, 0.5f);
            return from;
        }

        /// <summary>The teammate most nearly where the player is pushing, or facing when the stick is still.</summary>
        Player PassTarget(Player p)
        {
            Vector3 aim = M.Norm(new Vector3(p.In.Move.X, 0, p.In.Move.Y), p.Forward);
            Player best = null;
            float most = float.MinValue;
            foreach (Player o in Players)
            {
                if (o.Team != p.Team || o == p) continue;
                Vector3 d = M.Flat(o.Pos - p.Pos);
                float v = Vector3.Dot(M.Norm(d, aim), aim) - d.Length() * 0.03f;
                if (v > most) { most = v; best = o; }
            }
            return best;
        }

        static Vector3 BouncePass(Vector3 from, Vector3 to, ref float time)
        {
            float t1 = time * 0.62f;
            Vector3 mid = Vector3.Lerp(from, to, 0.62f);
            mid.Y = Court.BallR;
            time += 0.05f;
            return Ball.Timed(from, mid, t1);
        }

        bool AlleyOop(Player p)
        {
            Player t = OopTarget(p);
            if (t != null) WindUp(p, t, Player.Throw.Oop);
            return t != null;
        }

        static Vector3 OopPoint(Player t) => Approach(t) * 0.32f + new Vector3(0, Court.RimY + 0.3f, 0);

        /// <summary>Whoever is best placed to go and get a lob at the rim.</summary>
        Player OopTarget(Player p)
        {
            if (NeedsClear) return null;
            Player t = null;
            float d = Has(p.Team, Chemistry.LobCity) ? 7.5f : 6.5f;
            foreach (Player o in Players)
            {
                float od = Court.DistToRim(o.Pos);
                if (o.Team != p.Team || o == p || !o.CanAct || od >= d || od < 0.8f || o.Pos.Z < -0.5f || o.Build.R.Dunk < 55) continue;
                t = o; d = od;
            }
            return t;
        }

        bool ThrowOop(Player p)
        {
            Player t = OopTarget(p);
            if (t == null) return false;
            float time = M.Clamp(Court.DistToRim(t.Pos) / 5.6f + 0.35f, 0.75f, 1.35f);
            Vector3 from = FromHands(p.Pos + new Vector3(0, p.Build.Height * 0.95f, 0) + p.Forward * 0.3f);
            Vector3 to = OopPoint(t);
            p.PassYaw = p.PassAim = M.Yaw(to - p.Pos);
            p.NoCatchUntil = Time + 0.5f;
            Ball.Passer = p.Id; Ball.LastTouch = p.Id; Ball.Shooter = -1;
            Ball.Launch(BallState.Pass, from, Ball.Timed(from, to, time), Ball.Back(to - from, 9));
            Ball.Target = t.Id; Ball.PassTime = time; Ball.Lob = true;
            assistFrom = p.Id; assistTo = t.Id; assistAt = Time + time;
            BeginDunk(t, DunkStyle.Tomahawk, time);
            t.Oop = true;
            return true;
        }

        static Vector3 Approach(Player p)
        {
            Vector3 a = M.Norm(M.Flat(p.Pos), Vector3.UnitZ);
            if (a.Z < 0.25f) a = M.Norm(new Vector3(a.X, 0, 0.25f), Vector3.UnitZ);
            return a;
        }

        void Layup(Player p, bool euro)
        {
            float d = Court.DistToRim(p.Pos);
            p.Set(Act.Layup, M.Clamp(0.42f + d * 0.1f, 0.5f, 0.85f) + (euro ? 0.22f : 0));
            p.Released = false;
            p.Euro = euro;
            p.From = M.Flat(p.Pos);
            p.To = Approach(p) * 0.75f;
            Start(p);
            p.JumpH = 0.3f + p.Leap * 0.4f;
            p.MoveSide = Rng.Chance(0.5f) ? 1 : -1;
            p.Hand = p.To.X >= 0 ? -1 : 1;
            p.Stamina = MathF.Max(0, p.Stamina - 0.05f);
        }

        /// <summary>A finish grows out of the run and the dribble it starts from.</summary>
        void Start(Player p)
        {
            Vector3 d = Ball.Pos - p.Pos, way = p.To - p.From;
            p.PickUp = Holder == p ? new Vector3(Vector3.Dot(d, p.Forward), d.Y, Vector3.Dot(d, p.RightDir)) : default;
            p.Into = M.Flat(p.Vel) * p.Dur;
            float most = way.Length() * 1.9f, l = p.Into.Length();
            if (l > most) p.Into *= most / l;
        }

        /// <summary>From the speed they came in with to a stop at the rim, without a jolt at either end.</summary>
        static Vector3 Glide(Player p, float s, float end)
        {
            float a = s * s, b = a * s;
            return p.From * (2 * b - 3 * a + 1) + p.Into * (b - 2 * a + s) + p.To * (3 * a - 2 * b) + (p.To - p.From) * (end * (b - a));
        }

        /// <summary>Moving, and toward the basket.</summary>
        static bool AtRim(Player p)
        {
            Vector3 to = M.Norm(-M.Flat(p.Pos), Vector3.UnitZ), push = new Vector3(p.In.Move.X, 0, p.In.Move.Y);
            // Just setting off counts too, by where they are being told to go.
            bool told = push.Length() > 0.5f && Vector3.Dot(push, to) > push.Length() * 0.8f;
            // Still drifting sideways out of a move, they are on their way there when they are being told to go there.
            return p.Pos.Z > 0 && (p.Speed > 2.5f ? Vector3.Dot(p.Vel, to) > p.Speed * (told ? 0.5f : 0.8f) : told);
        }
        static bool Dunker(Player p) => p.Build.R.Dunk >= 40 && p.StandReach + p.Leap + 0.12f > Court.RimY && p.Stamina > 0.08f;

        /// <summary>Running at an open rim fast enough to take off from well out.</summary>
        internal bool CanFly(Player p) =>
            Big(p) && p.Stamina > 0.08f && p.Pos.Z > 0.5f && p.Speed > 4.2f && Court.DistToRim(p.Pos) < FlyRange(p) && Vector3.Dot(p.Vel, M.Norm(-M.Flat(p.Pos), Vector3.UnitZ)) > p.Speed * 0.85f && OpenLane(p);

        /// <summary>How close to the rim, in meters, a sideways stick at a sprint means a dunk. Further out it is a crossover.</summary>
        public const float SideDunkRange = 6f;

        /// <summary>Stick down asks for a big dunk from any range, and sideways only from close in.</summary>
        static bool AsksBig(Player p, Vector2 s) => s.Y < -0.4f || MathF.Abs(s.X) > 0.6f && s.Y < 0.4f && Court.DistToRim(p.Pos) < SideDunkRange;

        internal static float FlyRange(Player p) => M.Lerp(5.2f, 6.2f, (MathF.Min(p.Build.R.Dunk, p.Build.R.Vertical) - 78) / 18f);
        static bool Big(Player p) => p.Build.R.Vertical >= 80 && p.Build.R.Dunk >= 80 && p.StandReach + p.Leap + 0.12f > Court.RimY;

        void StartDunk(Player p, Vector2 stick)
        {
            Ratings r = p.Build.R;
            bool open = OpenLane(p);
            // On the run it goes up in one hand, off one foot. From close in or standing, two.
            DunkStyle power = p.Speed > 4.2f && Court.DistToRim(p.Pos) > 2 ? DunkStyle.OneHand : DunkStyle.TwoHand, s = power;
            bool aside = MathF.Abs(stick.X) > 0.4f, high = r.Vertical >= 74 && r.Dunk >= 68, show = Big(p) && p.Speed > 2.5f;
            // A spin needs a run-up, or it is just turning on the spot.
            bool room = p.Speed > 3.5f && Court.DistToRim(p.Pos) > 2.9f;
            if (stick.Y < -0.4f)
            {
                // Down is the big stuff: straight for between the legs, and to a side for the 360 windmill. Without the legs for it, the best they have.
                if (!show) s = high ? aside && room ? DunkStyle.Spin360 : DunkStyle.Windmill : MathF.Abs(p.Pos.X) > p.Pos.Z ? DunkStyle.Reverse : DunkStyle.Tomahawk;
                else if (aside) s = room ? DunkStyle.Windmill360 : DunkStyle.Windmill;
                else s = room && open && r.Vertical >= 90 && r.Dunk >= 90 && p.Speed > 4.5f && Rng.Chance(0.4f) ? DunkStyle.Legs360 : DunkStyle.BetweenLegs;
            }
            else if (aside) s = stick.Y > 0.4f ? DunkStyle.Tomahawk : !high ? DunkStyle.Tomahawk : stick.X > 0 ? DunkStyle.Windmill : DunkStyle.Cradle;
            BeginDunk(p, s);
            p.Oop = false;
        }

        static bool Turns(DunkStyle s) => s == DunkStyle.Spin360 || s == DunkStyle.Windmill360 || s == DunkStyle.Legs360;

        /// <summary>
        /// Two parts: the gather, which takes the run into the last steps and the dip, and the flight, which covers ground at one steady
        /// speed from takeoff to the rim. The speed of the run and the distance decide where the feet leave the floor.
        /// A given time is kept to, for meeting a lob.
        /// </summary>
        void BeginDunk(Player p, DunkStyle s, float time = 0)
        {
            p.Set(Act.Dunk, 1);
            p.Released = false;
            p.Dunk = s;
            p.From = M.Flat(p.Pos);
            p.To = Approach(p) * 0.5f;
            Start(p);
            Vector3 way = p.To - p.From, dir = Through(p);
            float l = way.Length(), run = MathF.Max(0, Vector3.Dot(p.Vel, dir)), gather = Turns(s) ? 0.42f : Fancy(s) ? 0.38f : 0.24f, air = Turns(s) ? 0.66f : Fancy(s) ? 0.6f : 0.42f;
            float Speed(float a, float b) => (l - a * run * 0.5f) / (a * 0.5f + b);
            if (time > 0) { gather = time * 0.34f; air = time - gather; }
            else
            {
                // Too close for the speed: a shorter gather, then a quicker jump. Too far for it: take longer over both.
                float least = run * 0.75f, dip = Fancy(s) ? 0.38f : 0.2f, most = MathF.Max(3.4f, run * 1.02f);
                for (int k = 0; k < 12 && Speed(gather, air) < least; k++) if (gather > dip) gather -= 0.02f; else if (air > (Turns(s) ? 0.61f : Fancy(s) ? 0.52f : 0.36f)) air -= 0.02f;
                // Asked for late at a sprint: a quick gather and a quick jump keep the speed, rather than floating up and stopping.
                for (int k = 0; k < 24 && Speed(gather, air) < run * 0.65f; k++) if (gather > 0.2f) gather -= 0.02f; else if (air > 0.46f) air -= 0.02f;
                for (int k = 0; k < 14 && Speed(gather, air) > most; k++) { gather += 0.015f; air += 0.02f; }
            }
            p.Lift = MathF.Round(gather / Dt) * Dt;
            p.Dur = p.Lift + MathF.Round(air / Dt) * Dt;
            air = p.Dur - p.Lift;
            p.Fly = M.Clamp(Speed(p.Lift, air), 0.3f * l / p.Dur, 0.9f * l / air);
            p.Off = p.To - dir * (p.Fly * air);
            p.Into = M.Flat(p.Vel);
            // The last step lands on the foot they jump from, so the stride is timed to get there.
            float turns = p.Lift * (run + p.Fly) * 0.5f / Body.Cycle(p), phase = p.Stride + (p.Hand > 0 ? 0 : 0.5f) + turns, miss = 0.3f - (phase - MathF.Floor(phase));
            p.Step = (miss - MathF.Round(miss)) / p.Lift;
            p.JumpH = MathF.Max(0.25f, Court.RimY + 0.1f - p.StandReach);
            // A little more hang time than real legs have, and a lot more for the big ones.
            p.Loft = M.Lerp(0.04f, 0.14f, p.Build.R.Vertical / 99f) + (Fancy(s) ? 0.22f : 0);
            // What is left of the run once they are at the rim.
            p.Carry = M.Clamp(MathF.Max(p.Fly, run * 0.7f), 2.2f, 6);
            p.Whirl = 0;
            p.Met = 0;
            p.Hand = p.ShotHand;
            p.Stamina = MathF.Max(0, p.Stamina - 0.1f);
        }

        internal void Stagger(Player p, Vector3 push, float dur)
        {
            if (!p.OnFeet) return;
            if (Ball.Holder == p.Id && Ball.State == BallState.Held) Fumble(p, push);
            p.Vel = p.Vel * 0.3f + push;
            p.FallDir = M.Norm(M.Flat(push), p.Forward);
            p.Set(Act.Stagger, dur);
            p.Impact = push * 1.4f; p.ImpactSeq++;
        }

        internal void Knock(Player p, Vector3 push, float dur)
        {
            if (p.Act == Act.Down) return;
            if (Ball.Holder == p.Id && Ball.State == BallState.Held) Fumble(p, push);
            p.Vel = p.Vel * 0.35f + push;
            p.FallDir = M.Norm(M.Flat(push), -p.Forward);
            p.FallFront = Vector3.Dot(p.FallDir, p.Forward) > 0.35f;
            p.Flat = !p.FallFront && push.Length() > 2.5f;
            p.FallSide = Vector3.Dot(p.FallDir, p.RightDir) >= 0 ? 1 : -1;
            p.Spin = 0;
            p.Set(Act.Down, dur);
            // Hit on the way up, they stop rising.
            p.Impact = push * 2f + new Vector3(0, p.Airborne ? -2.5f : 0.8f, 0); p.ImpactSeq++;
            Emit(Ev.Knockdown, p.Id, push.Length());
        }

        void Fumble(Player p, Vector3 push)
        {
            Ball.LastTouch = p.Id; Ball.Passer = Ball.Shooter = -1;
            p.NoCatchUntil = Time + 0.45f;
            Loose(M.Flat(push) * 0.7f + p.Vel * 0.4f + new Vector3(Rng.Range(-1.5f, 1.5f), 1.6f, Rng.Range(-1.5f, 1.5f)));
        }

        // ---------------------------------------------------------------- per-tick player step

        void Step(Player p)
        {
            p.T += Dt;
            p.StealCooldown -= Dt;
            p.MoveCooldown -= Dt;
            p.FollowThrough = MathF.Max(0, p.FollowThrough - Dt);
            p.Land = MathF.Max(0, p.Land - Dt / 0.28f);
            bool mine = Ball.State == BallState.Held && Ball.Holder == p.Id;
            Vector3 was = p.Vel;
            if (p.Act != Act.Free) p.Plant = 0;
            switch (p.Act)
            {
                case Act.Free: Run(p, mine); break;
                case Act.Gather: StepGather(p); break;
                case Act.PumpFake:
                    Slow(p, 14);
                    if (p.T > p.Dur) p.Set(Act.Free, 0);
                    break;
                case Act.Layup: StepLayup(p); break;
                case Act.Dunk: StepDunk(p); break;
                case Act.Hang:
                    SwingOff(p);
                    break;
                case Act.Dribble:
                    // Back to the defender, pivoting away from the side they are going to.
                    if (p.Move == DribbleMove.Spin) p.Spin = -p.MoveSide * 2 * MathF.PI * M.Smooth(p.T / p.Dur);
                    if (p.Glide > 0)
                    {
                        // Leans the other way first, then pushes off. Legs take a moment for both.
                        Vector3 f = p.Forward, goal = p.Went ? p.Go : f * p.Glide - p.RightDir * p.MoveSide * 0.9f, to = goal - M.Flat(p.Vel);
                        float most = 34 * Dt, l = to.Length();
                        p.Vel += l > most ? to * (most / l) : to;
                    }
                    else Slow(p, 4);
                    if (!p.Went && p.T >= p.Dur * p.Moves.Of(p.Move).Burst) Burst(p);
                    if (p.T > p.Dur) { p.Spin = 0; p.MoveCooldown = 0.05f; p.Set(Act.Free, 0); }
                    break;
                case Act.Pass:
                    // Quick, but never the whole way round in one frame.
                    p.Facing = M.TurnTo(p.Facing, p.PassYaw, 22 * Dt);
                    Slow(p, 6);
                    if (!p.Released)
                    {
                        // Lost it, or play stopped, before it was thrown.
                        if (!mine || Phase != Phase.Live) p.Set(Act.Free, 0);
                        else LetGo(p);
                    }
                    else if (p.T > p.Dur) p.Set(Act.Free, 0);
                    break;
                case Act.Steal: StepSteal(p); break;
                case Act.Jump: StepJump(p); break;
                case Act.Charge:
                    Slow(p, 20);
                    if (p.T > p.Dur) p.Set(Act.Free, 0);
                    break;
                case Act.Stagger:
                    Slow(p, 5);
                    Fall(p);
                    if (p.T > p.Dur) p.Set(Act.Free, 0);
                    break;
                case Act.Down:
                    Slow(p, 4);
                    Fall(p);
                    // They turn to land on their hands or their seat, whichever is nearer.
                    Vector3 face = p.FallFront ? p.FallDir : -p.FallDir;
                    if (Vector3.Dot(face, p.Forward) < 0.85f) p.Facing = M.TurnTo(p.Facing, M.Yaw(face), 6 * Dt);
                    if (p.T > p.Dur) p.Set(Act.GetUp, 0.75f);
                    break;
                case Act.GetUp:
                    p.Vel = Vector3.Zero;
                    if (p.T > p.Dur) p.Set(Act.Free, 0);
                    break;
                case Act.Cheer: Slow(p, 10); break;
            }
            p.Push += ((Scripted(p) || p.Airborne || !p.OnFeet ? Vector3.Zero : M.Flat(p.Vel - was) / Dt) - p.Push) * 0.2f;
            p.Dig += ((p.Plant > 0 ? 1 : 0) - p.Dig) * (p.Plant > 0 ? 0.45f : 0.16f);
            if (p.Act != Act.Layup && p.Act != Act.Dunk && p.Act != Act.Hang) p.Pos += M.Flat(p.Vel) * Dt;
            // Somebody falling takes up more space, so the fence and the pole nudge them back as they go down.
            float room = FenceRoom + (p.Act == Act.Down ? 0.45f * M.Smooth(p.T / 0.5f) : p.Act == Act.GetUp ? 0.45f : 0);
            p.Pos.X = M.Clamp(p.Pos.X, -Court.FenceX + room, Court.FenceX - room);
            if (MathF.Abs(p.Pos.X) >= Court.FenceX - room && p.Vel.X * p.Pos.X > 0) p.Vel.X = 0;
            p.Pos.Z = Config.Full ? M.Clamp(p.Pos.Z, Court.FenceBackZ + room, Court.Length - Court.FenceBackZ - room) : M.Clamp(p.Pos.Z, Court.FenceBackZ + room, Court.FenceFrontZ - room);
            if (!Config.Full && p.Pos.Z <= Court.FenceBackZ + room && p.Vel.Z < 0) p.Vel.Z = 0;
            // The padded pole behind the board.
            Vector3 pole = p.Pos - new Vector3(0, 0, p.Pos.Z > Court.Length / 2 ? Court.Length + 1.95f : -1.95f);
            float far = M.Flat(pole).Length();
            if (far < (room - 0.08f)) { Vector3 n = M.Norm(M.Flat(pole), Vector3.UnitZ); p.Pos += n * ((room - 0.08f) - far); float into = Vector3.Dot(p.Vel, n), fast = p.Speed; if (into < 0) p.Vel -= n * into;
                // Pushing at it slides them round. In front they go the way they are heading, or to the nearer side when that is straight on.
                // Beside or behind it they always come out on the court side, or they would stay in the corner between it and the fence.
                var push = new Vector3(p.In.Move.X, 0, p.In.Move.Y); float front = p.Pos.Z > Court.Length / 2 ? -1 : 1;
                if (p.Act == Act.Free && (Vector3.Dot(push, n) < -0.3f || push.X * n.X < 0 && n.Z * front < 0.5f && MathF.Abs(push.X) > 0.6f))
                {
                    Vector3 round = new Vector3(-n.Z, 0, n.X);
                    float across = MathF.Abs(push.X) > 0.04f ? push.X : n.X;
                    if (n.Z * front > 0 ? round.X * across < 0 : round.Z * front < 0) round = -round;
                    p.Vel = round * M.Clamp(fast * 0.8f, 2.5f, 4.5f);
                }
            }
            p.Stride = (p.Stride + p.Speed * Dt / Body.Cycle(p) + (p.Act == Act.Dunk && p.T < p.Lift ? p.Step * Dt : 0) + 1) % 1f;
            // Breath comes back slower with the ball, and not at all right after a dribble move.
            float rest = Time - p.MovedAt < 0.9f ? 0 : (mine ? 0.045f : 0.075f) * M.Lerp(0.7f, 1.2f, p.Build.R.Stamina / 99f);
            float drain = p.Sprinting && p.Speed > 4 ? M.Lerp(0.12f, 0.065f, p.Build.R.Stamina / 99f) : -rest;
            p.Stamina = M.Clamp01(p.Stamina - drain * Dt);
            Posture(p, mine);
        }

        /// <summary>What the pose needs to know about the situation: whether play is on, who is close, and what a raised hand reaches for.</summary>
        void Posture(Player p, bool mine)
        {
            float ready = Phase == Phase.Live ? Config.OwnBall ? 0.3f : Config.Practice ? 0.8f : 1 : Phase == Phase.Check ? 0.5f : 0, near = 0;
            if (mine) foreach (Player o in Opponents(p)) if (o.OnFeet) near = MathF.Max(near, 1 - M.Smooth((M.FlatDist(o.Pos, p.Pos) - 1.3f) / 0.9f));
            p.Ready += M.Clamp(ready - p.Ready, -1.5f * Dt, 1.5f * Dt);
            p.Beside = false;
            if (p.Act != Act.Down && p.Act != Act.GetUp && p.Pos.Y < 0.6f)
                foreach (Player o in Players)
                    if (Body.Fallen(o) > 0.3f && M.FlatDist(o.Pos, p.Pos) < 1.7f && (!p.Beside || M.FlatDist(o.Pos, p.Pos) < M.FlatDist((p.FloorHead + p.FloorFeet) * 0.5f, p.Pos)))
                    {
                        p.Beside = true;
                        Body.Lying(o, out p.FloorHead, out p.FloorFeet);
                    }
            // Whoever is down keeps their arms clear of the feet next to them.
            if (p.Act == Act.Down || p.Act == Act.GetUp)
                foreach (Player o in Players)
                    if (o != p && o.Act != Act.Down && o.Pos.Y < 0.6f && M.FlatDist(o.Pos, p.Pos) < 1.7f && (!p.Beside || M.FlatDist(o.Pos, p.Pos) < M.FlatDist(p.FloorHead, p.Pos)))
                    {
                        p.Beside = true;
                        p.FloorHead = p.FloorFeet = M.Flat(o.Pos);
                    }
            p.Pressure += M.Clamp(near - p.Pressure, -3 * Dt, 4 * Dt);
            if (!p.HandsUp && !(p.Act == Act.Jump && p.Blocking)) { p.Aim = p.Pos + p.Forward + new Vector3(0, p.Build.Height * 1.2f, 0); return; }
            // Once the ball is knocked loose the arm finishes where it was going.
            if (p.Act == Act.Jump && Ball.State == BallState.Loose) { p.Aim += M.Flat(p.Vel) * Dt; p.Aim.Y = MathF.Max(p.Aim.Y, p.Pos.Y + p.StandReach + 0.3f); return; }
            // A little above a ball that is still on its way up.
            Player h = Holder;
            Vector3 at = Ball.Pos + new Vector3(0, h == null ? 0 : h.Act == Act.Gather || h.Act == Act.Layup || h.Act == Act.Dunk ? 0.15f : 0.9f, 0);
            p.Aim += (at - p.Aim) * 0.3f;
        }

        static void Slow(Player p, float rate)
        {
            Vector3 f = M.Flat(p.Vel);
            float l = f.Length();
            p.Vel = l < rate * Dt ? Vector3.Zero : f * (1 - rate * Dt / l);
        }

        static void Fall(Player p) => p.Pos.Y = MathF.Max(0, p.Pos.Y - 4.5f * Dt);

        void Run(Player p, bool ball)
        {
            p.Pos.Y = 0;
            Ratings r = p.Build.R;
            Vector3 want = new Vector3(p.In.Move.X, 0, p.In.Move.Y);
            if (want.LengthSquared() > 1) want = Vector3.Normalize(want);
            want = Crash(p, want);
            p.Sprinting = p.In.Sprint && p.Stamina > 0.04f && want.Length() > 0.3f;
            float max = p.Sprinting ? M.Lerp(5.3f, 7.3f, r.Speed / 99f) : M.Lerp(3.7f, 4.4f, r.Speed / 99f);
            if (p.Stance || p.Post) max = M.Lerp(3.3f, 4.6f, (r.Speed + r.Perimeter) / 198f) * (p.Sprinting ? 1.25f : 1) * (p.Post ? 0.55f : 1);
            if (p.HandsUp) max *= p.Hands == 2 ? 0.66f : 0.82f;
            if (ball) max *= M.Lerp(0.86f, 0.97f, r.Handles / 99f);
            if (p.Hot) max *= 1.04f;
            // Running out a dunk: the legs go with it instead of stopping dead. Turning back the other way cuts it short.
            p.Coast -= Dt * (Phase == Phase.Live && Vector3.Dot(want, p.Vel) < -0.3f ? 2.5f : 1);
            if (p.Coast > 0 && p.Speed > 1 && want.Length() * max < p.Speed + 0.5f) 
            {
                p.Vel *= 1 - 4.5f * Dt / p.Speed;
                // Curving away along the fence rather than into it.
                float room = 3.5f * (Config.Full ? p.Pos.Z > Court.Length / 2 ? Court.Length + 2.3f - p.Pos.Z : p.Pos.Z + 2.3f : p.Pos.Z - Court.FenceBackZ - FenceRoom), fast = p.Speed, back = p.Pos.Z > Court.Length / 2 ? 1 : -1;
                if (p.Vel.Z * back > room) p.Vel = new Vector3(MathF.Sqrt(MathF.Max(0, fast * fast - room * room)) * (MathF.Abs(p.Vel.X) > 0.1f ? MathF.Sign(p.Vel.X) : p.Hand), 0, room * back);
            }
            else Drive(p, want * max, max, M.Lerp(0.82f, 1.2f, (r.Speed - (p.Build.Weight - 90) * 0.5f) / 99f));

            float yaw = p.Facing;
            if (p.Coast > 0 && p.Speed > 1) yaw = M.Yaw(p.Vel);
            else if (p.Post) yaw = M.Yaw(p.Pos);                          // back to the basket
            else if (p.Stance || p.HandsUp || !ball && p.Team != Possession && !p.Sprinting) yaw = M.Yaw(Ball.Pos - p.Pos);
            else if (want.Length() > 0.15f) yaw = M.Yaw(want);
            else if (ball) yaw = M.Yaw((p.Eyes ?? Vector3.Zero) - p.Pos);
            else yaw = M.Yaw(Ball.Pos - p.Pos);
            // Turning to run is slower with speed behind it. Going for a loose ball, they square up to it.
            if (!ball && p.Grab > 0.1f && M.FlatDist(p.GrabAt, p.Pos) > 0.25f) yaw = M.Yaw(p.GrabAt - p.Pos);
            p.Facing = M.TurnTo(p.Facing, yaw, p.Coast > 0 && p.Speed > 1 ? 7 * Dt : M.Lerp(12, p.Grab > 0.1f ? 12 : 8, p.Speed / 7) * Dt);
        }

        /// <summary>
        /// The feet push the body toward the speed it wants. They can only push so hard: a lot from a standstill, less as they reach top
        /// speed, and only so much sideways, so runners curve. A sharp cut at speed means digging the outside foot in, killing the old speed
        /// and pushing off the new way.
        /// </summary>
        void Drive(Player p, Vector3 goal, float max, float legs)
        {
            Vector3 v = M.Flat(p.Vel);
            float speed = v.Length(), aim = goal.Length();
            Vector3 dir = speed > 0.05f ? v / speed : M.Norm(goal, p.Forward);
            p.Burst -= Dt;
            if (p.Plant <= 0 && p.Burst <= 0 && speed > 3.4f && (aim < 0.3f ? speed > 4.8f : Vector3.Dot(goal, dir) < aim * 0.35f))
            {
                p.Plant = M.Lerp(0.07f, 0.15f, (speed - 3.4f) / 4) / legs;
                Vector3 to = M.Norm(goal, -dir);
                // The foot away from the new direction lands out ahead, where the old speed is going.
                p.PlantSide = Vector3.Dot(to, p.RightDir) > 0 ? -1 : 1;
                p.PlantFoot = M.Flat(p.Pos) + dir * (0.24f + speed * 0.045f) + p.RightDir * (p.PlantSide * 0.16f);
            }
            if (p.Plant > 0)
            {
                p.Plant -= Dt;
                if (p.Plant <= 0) p.Burst = 0.22f;
                p.Vel = Toward(v, goal * 0.3f, 34 * legs * Dt);
                return;
            }
            float along = Vector3.Dot(goal, dir);
            Vector3 across = goal - dir * along;
            float low = p.Stance ? 1.4f : 1, push = along > speed ? M.Lerp(19, 7, speed / max) * (p.Burst > 0 ? 1.35f : 1) : 19;
            float now = speed + M.Clamp(along - speed, -push * low * legs * Dt, push * low * legs * Dt);
            p.Vel = dir * now + Toward(Vector3.Zero, across, 17 * low * legs * Dt);
        }

        static Vector3 Toward(Vector3 from, Vector3 to, float most)
        {
            Vector3 d = to - from;
            float l = d.Length();
            return l > most ? from + d / l * most : to;
        }

        void StepGather(Player p)
        {
            // Only feet on the floor can stop you, so whatever speed is left at takeoff carries through the jump.
            if (!p.Airborne) Slow(p, 16);
            p.Facing = M.TurnTo(p.Facing, M.Yaw(-p.Pos), 14 * Dt);
            float up = 0.55f * p.MeterDur, apex = 0.45f * p.MeterDur;
            if (p.T > up)
            {
                float t = p.T - up, v = M.G * apex;
                p.Pos.Y = MathF.Max(0, v * t - 0.5f * M.G * t * t);
                if (p.Released && p.Pos.Y <= 0) { p.Set(Act.Free, 0); p.Land = 1; return; }
            }
            if (p.Released) return;
            float contest = Contest(p);
            p.GreenHalf = GreenWindow(p, contest);
            float m = p.T / p.MeterDur;
            bool held = p.StickShot ? p.In.Stick.Length() > 0.5f : p.In.Shoot;
            if (held && m < 1.32f) return;
            if (m < 0.36f)
            {
                p.LastFakeAt = Time;
                p.Pos.Y = 0;
                p.Set(Act.PumpFake, 0.34f);
                return;
            }
            Release(p, m, contest);
        }

        void Release(Player p, float m, float contest)
        {
            p.Released = true;
            p.FollowThrough = 0.85f;
            float err = MathF.Abs(m - 1);
            bool green = err <= p.GreenHalf;
            string word = green ? "GREEN" : m < 0.9f ? "EARLY" : m < 1 ? "SLIGHTLY EARLY" : m > 1.1f ? "LATE" : "SLIGHTLY LATE";
            ShotFeedback = contest > 0.55f ? word + " / SMOTHERED" : contest > 0.25f ? word + " / CONTESTED" : word;
            ShotFeedbackAt = Time;
            Attempt(p, Phase == Phase.FreeThrow ? 1 : Points(p.Pos));
            RollFoul(p);
            float arc = 0.95f + Court.DistToRim(p.Pos) * 0.14f;
            if (green) Shoot(p, Rng.Range(-0.002f, 0.002f), Rng.Range(-0.002f, 0.002f), default, arc);
            else
            {
                // Early comes up short and late goes long. Some of a drifting body's speed goes into the ball too.
                float w = Wobble(p, contest), off = (m < 1 ? -1 : 1) * (err - p.GreenHalf) * Mistimed;
                Shoot(p, off + Rng.Gauss() * w, Rng.Gauss() * w, M.Flat(p.Vel) * M.Lerp(0.1f, 0.04f, ShotRating(p) / 99f), arc);
            }
            Emit(Ev.Release, p.Id, green ? 2 : 1);
            if (ftShot) FreeThrowUp();
        }

        /// <summary>
        /// Let go of the ball on the line that drops through the middle, changed by what this release got wrong: push is too hard or too
        /// soft, aim is off to the side, both as a share of its speed, and carry is speed picked up from the body. From here it is a ball in
        /// the air, and the rim, the board and its backspin decide whether it goes in.
        /// </summary>
        void Shoot(Player p, float push, float aim, Vector3 carry, float arc)
        {
            Vector3 from = Ball.Pos, v = Ball.Arc(from, Court.Rim, MathF.Max(Court.RimY, from.Y) + arc, out _);
            v += v * push + M.Right(M.Yaw(v)) * (v.Length() * aim) + carry;
            Ball.Launch(BallState.Shot, from, v, Ball.Back(v, p.Act == Act.Layup ? 6 : 18));
            p.NoCatchUntil = Time + 0.45f;
        }

        void StepLayup(Player p)
        {
            float s = p.T / p.Dur;
            float ground = M.Clamp01(s);
            Vector3 along = Glide(p, ground, 0.3f);
            if (p.Euro) along += M.Right(M.Yaw(p.To - p.From)) * p.MoveSide * 0.95f * MathF.Sin(ground * MathF.PI);
            Vector3 was = p.Pos;
            float a = M.Clamp01((s - 0.38f) / 0.95f);
            p.Pos = along + new Vector3(0, 4 * p.JumpH * a * (1 - a), 0);
            p.Vel = M.Flat(p.Pos - was) / Dt;
            // Shoved by another body, that is not how fast they are going.
            if (p.Vel.Length() > 7) p.Vel *= 7 / p.Vel.Length();
            p.Facing = M.TurnTo(p.Facing, M.Yaw(-p.Pos), 12 * Dt);
            if (!p.Released && (Ball.State != BallState.Held || Ball.Holder != p.Id)) p.Released = true;   // stripped on the way up
            if (!p.Released && s >= 0.84f)
            {
                float contest = Contest(p);
                p.Released = true;
                p.FollowThrough = 0.4f;
                Attempt(p, Inside);
                RollFoul(p);
                float w = Touch(p, contest);
                Shoot(p, Rng.Gauss() * w, Rng.Gauss() * w, default, 0.42f);
                Emit(Ev.Release, p.Id);
            }
            if (s >= 1.33f) { p.Pos.Y = 0; p.Vel *= 0.7f; p.Coast = 0.45f; p.FollowThrough = 0; p.Land = 1; p.Set(Act.Free, 0); }
        }

        /// <summary>
        /// The hands stop at the rim and the body does not: it swings under like a pendulum, lets go, and flies on at whatever speed is left.
        /// Pushing the stick again after the dunk hangs on.
        /// </summary>
        void SwingOff(Player p)
        {
            const float arm = 2;
            bool push = p.In.Stick.Length() > 0.6f;
            if (push && p.Prev.Stick.Length() <= 0.6f) p.Grip = true;
            if (!push) p.Grip = false;
            bool two = p.Dunk == DunkStyle.TwoHand || p.Dunk == DunkStyle.Reverse;
            // Without much of a run they have time to hold the rim and stop themselves on it.
            bool easy = !p.Oop && p.Into.Length() < 3;
            if (p.T > (easy ? 0.28f : two ? 0.14f : 0.05f) && !(p.Grip && p.T < 1.2f))
            {
                if (easy && !p.Grip) p.Vel = Through(p) * 1.5f;
                p.Vel = PastPole(p);
                p.Coast = 0.8f;
                p.JumpH = p.Load = 0;
                p.Set(Act.Jump, 9);
                p.Released = true;
                return;
            }
            p.Facing += p.Whirl * Dt;
            p.Whirl *= MathF.Exp(-(p.Grip ? 14 : 5) * Dt);
            Vector3 off = M.Flat(p.Pos - p.Hold), was = off;
            p.Vel = M.Flat(p.Vel) - off * (M.G / arm * Dt);
            if (p.Grip) p.Vel *= 0.985f; 
            else if (easy)
            {
                // Hanging in front of the net while the ball drops through.
                Vector3 go = Through(p);
                float room = MathF.Max(0, Vector3.Dot(-M.Flat(p.Pos), go) - 0.34f) * 9, fast = Vector3.Dot(p.Vel, go);
                if (fast > room) p.Vel = go * room;
            }
            off += p.Vel * Dt;
            float l = off.Length();
            if (l > 0.9f) { off *= 0.9f / l; p.Vel *= 0.8f; }
            p.Pos.X = p.Hold.X + off.X; p.Pos.Z = p.Hold.Z + off.Z;
            float Lift(Vector3 o) => arm - MathF.Sqrt(arm * arm - MathF.Min(0.9f, o.LengthSquared()));
            p.Pos.Y += Lift(off) - Lift(was);
        }

        /// <summary>The way they are already going, bent to one side if the pole behind the basket is in the way.</summary>
        static Vector3 PastPole(Player p)
        {
            Vector3 v = M.Flat(p.Vel);
            if (v.Z > -0.8f) return v;
            float to = -1.95f - p.Pos.Z, x = p.Pos.X + v.X / v.Z * to;
            if (MathF.Abs(x) > 0.95f) return v;
            x = MathF.Abs(x) > 0.1f ? 0.95f * MathF.Sign(x) : 0.95f * p.Hand;
            return M.Norm(new Vector3(x - p.Pos.X, 0, to), v) * v.Length();
        }

        /// <summary>How close to the fence the middle of a body gets, which keeps the shoulders and arms on this side of it.</summary>
        const float FenceRoom = 0.7f;

        static Vector3 Through(Player p) => M.Norm(p.To - p.From, -Approach(p));

        /// <summary>A defender in the air with a hand on the ball can stop it. What decides it is who is higher, who is stronger, and how much speed is behind it.</summary>
        void MetAtRim(Player p)
        {
            foreach (Player o in Players)
            {
                if (o.Team == p.Team || o.Act != Act.Jump || o.Released || o.Pos.Y < 0.06f || o.ArmsUp < 0.6f || (p.Met & (1 << o.Id)) != 0) continue;
                float near = 9;
                for (int k = -1; k <= 1; k += 2) if (Body.Uses(o, k)) near = MathF.Min(near, M.SegDist3(Ball.Pos, Body.Contest(o, k), o.Pos + new Vector3(0, o.Build.Height * 0.9f, 0)));
                if (near > 0.3f) continue;
                p.Met |= 1 << o.Id;
                Ratings a = p.Build.R, b = o.Build.R;
                float stop = 0.42f + (b.Interior + b.Block - a.Dunk - a.Strength) / 240f - (p.Carry * p.Mass / o.Mass - 3.7f) * 0.08f + (o.Pos.Y - p.Pos.Y) * 0.2f
                    + (Fancy(p.Dunk) ? 0.12f : 0) + (Has(o.Team, Chemistry.Wall) ? 0.05f : 0);
                if (Rng.Chance(M.Clamp(stop, 0.06f, 0.75f)))
                {
                    Attempt(p, Inside);
                    RollFoul(p);
                    // Both keep the speed they have left.
                    Vector3 go = Through(p) * p.Carry;
                    if (fouler == null) Blocked(o, p);
                    else { Missed(); if (Ball.State == BallState.Held) Loose(go * 0.5f); }
                    Drop(p);
                    p.Vel = go * 0.45f;
                    p.Whirl *= 0.4f;
                    o.Vel += go * (0.35f * p.Mass / o.Mass);
                    return;
                }
                // Went through the hand: the defender takes the bump and the dunk loses a little.
                o.Vel += Through(p) * (p.Carry * 0.5f * p.Mass / o.Mass);
                p.Carry *= 0.8f;
            }
        }

        void StepDunk(Player p)
        {
            bool there = p.T > p.Dur - Dt * 0.5f;
            float s = there ? 1 : p.Share, air = p.Dur - p.Lift, a = M.Clamp01((s - 0.34f) / 0.66f), u = M.Clamp01(p.T / p.Lift);
            Vector3 was = p.Pos, dir = Through(p), at;
            if (a <= 0)
            {
                // The gather, from the speed they had to the speed they leave the floor with.
                float b = u * u, c = b * u;
                at = p.From * (2 * c - 3 * b + 1) + p.Into * (p.Lift * (c - 2 * b + u)) + p.Off * (3 * b - 2 * c) + dir * (p.Fly * p.Lift * (c - b));
            }
            else at = p.Off + dir * (p.Fly * air * a);
            p.Pos = at + new Vector3(0, p.JumpH * MathF.Sin(a * MathF.PI * 0.5f) + p.Loft * MathF.Sin(a * MathF.PI), 0);
            p.Vel = M.Flat(p.Pos - was) / Dt;
            p.Facing = M.TurnTo(p.Facing, M.Yaw(-p.Pos), 14 * Dt);
            if (Turns(p.Dunk))
            {
                // Coils the other way in the gather, whips round into the jump, and nothing in the air slows it down.
                const float off = 0.6f;
                float rate = (2 * MathF.PI - off) / air, w = rate * p.Lift;
                p.Spin = p.Hand * (a <= 0 ? off * (3 * u * u - 2 * u * u * u) + w * (u * u * u - u * u) : off + rate * air * a);
                p.Whirl = p.Hand * rate;
            }
            else p.Spin = p.Dunk == DunkStyle.Reverse ? MathF.PI * M.Smooth(a) : 0;
            if (s < 1)
            {
                if (s > 0.45f && !p.Oop && Phase == Phase.Live && Ball.State == BallState.Held && Ball.Holder == p.Id) MetAtRim(p);
                return;
            }

            p.Vel = Through(p) * p.Carry;
            bool have = Ball.State == BallState.Held && Ball.Holder == p.Id;
            if (!have && p.Oop && Ball.State == BallState.Pass && Ball.Target == p.Id && (Ball.Pos - Court.Rim).Length() < 1.1f) have = true;
            if (!have) { Drop(p); return; }
            if (p.Oop) Give(p);
            Player d = null;
            foreach (Player o in Players)
                if (o.Team != p.Team && o.OnFeet && M.FlatDist(o.Pos, p.Pos) < 1.35f && (d == null || o.Pos.Y > d.Pos.Y)) d = o;
            Attempt(p, Inside);
            RollFoul(p);
            Ratings r = p.Build.R;
            // The big ones go wrong more often, and most of all for players who are not great dunkers.
            if (Rng.Chance(!p.Oop ? Fancy(p.Dunk) ? 0.09f + MathF.Max(0, 92 - r.Dunk) / 160f : 0.035f : Has(p.Team, Chemistry.LobCity) ? 0.03f : 0.1f))
            {
                Ball.Pos = Court.Rim + Approach(p) * 0.3f + new Vector3(0, 0.15f, 0);
                Missed();
                Loose(Approach(p) * 4 + new Vector3(Rng.Range(-1, 1), 3, 0));
                Emit(Ev.Rim, p.Id, 6);
                Drop(p);
                // Stuffed by the iron: most of the run stops there.
                p.Vel *= 0.3f;
                p.Whirl *= 0.3f;
                return;
            }
            // Who gets put on the floor depends on how hard the dunker came in and how big each of them is.
            float force = p.Mass * p.Carry / (d == null ? 1 : d.Mass * 3.7f);
            bool poster = d != null && (d.Act == Act.Jump && Rng.Chance(M.Clamp(0.55f * force, 0.15f, 0.9f)) || M.FlatDist(d.Pos, p.Pos) < 0.75f && Rng.Chance(M.Clamp(0.33f * force, 0.05f, 0.6f)));
            if (poster)
            {
                Knock(d, M.Norm(M.Flat(d.Pos - p.From), Vector3.UnitZ) * M.Clamp(2.6f * force, 1.6f, 4f), 1.4f);
                p.Stats.Highlights++;
                Emit(Ev.Poster, p.Id, 1, "POSTERIZED");
            }
            Emit(Ev.Dunk, p.Id, r.Strength / 99f, poster ? null : p.Oop ? "ALLEY-OOP" : p.Dunk == DunkStyle.Windmill ? "WINDMILL" : p.Dunk == DunkStyle.Spin360 ? "THREE-SIXTY" : p.Dunk == DunkStyle.BetweenLegs ? "BETWEEN THE LEGS" : p.Dunk == DunkStyle.Windmill360 ? "360 WINDMILL" : p.Dunk == DunkStyle.Legs360 ? "360 BETWEEN THE LEGS" : p.Dunk == DunkStyle.Cradle ? "ROCK THE CRADLE" : "SLAM");
            Ball.Launch(BallState.Loose, new Vector3(0, Court.RimY - 0.1f, 0), new Vector3(0, -4.5f, 0));
            Emit(Ev.Net, p.Id, 2);
            p.Released = true;
            // A reverse ends facing away from the basket.
            p.Facing += p.Spin;
            p.Spin = 0;
            // The hand on the iron takes some of the turn out.
            p.Whirl *= 0.5f;
            p.Hold = Approach(p) * 0.2f;
            p.Grip = false;
            p.Set(Act.Hang, 0);
            Basket(p, Inside, true);
        }

        /// <summary>Come down from wherever the jump ended.</summary>
        static void Drop(Player p) { p.JumpH = p.Load = 0; p.Released = true; p.Facing += p.Spin; p.Spin = 0; p.Set(Act.Jump, 9); }

        void StepJump(Player p)
        {
            // Released marks a fall from a height (after a dunk); otherwise this is a normal two-foot jump.
            Slow(p, 1.5f);
            if (p.Released && p.Whirl != 0) { p.Facing += p.Whirl * Dt; p.Whirl *= MathF.Exp(-3.5f * Dt); } else Reach(p);
            if (p.Released) p.Pos.Y = MathF.Max(0, p.Pos.Y - M.G * p.T * Dt);
            else
            {
                float t = p.T - p.Load, v = MathF.Sqrt(2 * M.G * p.JumpH);
                // Arms drive up with the legs, and come down once the ball is gone or the body is falling.
                bool gone = Ball.State == BallState.Held && Players[Ball.Holder].Team == p.Team || Ball.State == BallState.Held && !Players[Ball.Holder].Airborne && Players[Ball.Holder].Act != Act.Gather && !p.Blocking;
                // No use reaching for a rebound that has dropped past them.
                gone |= Rebounding && (Ball.Pos.Y < p.Pos.Y + p.Build.Height * 0.85f || M.FlatDist(Ball.Pos, p.Pos) > 2.2f);
                bool up = t > -0.05f && t < v / M.G + 0.04f && !gone;
                if (t >= 0 || p.ArmsUp < 1 || !p.Blocking || gone) p.ArmsUp = M.Clamp01(p.ArmsUp + Dt / (up ? 0.17f : -0.22f));
                if (t < 0) return;
                p.Pos.Y = v * t - 0.5f * M.G * t * t;
            }
            if (p.Pos.Y > 0 || p.T < p.Load + 0.03f) return;
            p.Pos.Y = 0;
            p.Land = 1;
            p.Set(Act.Free, 0);
        }

        void StepSteal(Player p)
        {
            Slow(p, 7);
            if (!p.Released && p.T > 0.12f)
            {
                p.Released = true;
                Player h = Holder;
                if (h != null && h.Team != p.Team && h.Id != Inbounder && !h.Airborne && M.FlatDist(p.Pos + p.Forward * 0.4f, Ball.Pos) < 0.85f)
                {
                    float chance = 0.10f + (p.Build.R.Steal - h.Build.R.Handles) / 380f;
                    if (h.Act == Act.Dribble) chance += 0.08f;
                    if (h.Act == Act.Gather) chance -= 0.05f;
                    if (h.Sprinting) chance += 0.05f;
                    if (h.Post) chance -= 0.08f;
                    if (Rng.Chance(M.Clamp(chance, 0.02f, 0.4f)))
                    {
                        if (h.Act == Act.Gather) h.Set(Act.Free, 0);
                        Fumble(h, M.Norm(M.Flat(p.Pos - h.Pos), Vector3.UnitZ) * 3);
                    }
                    else if (Config.Full && Rng.Chance(0.1f)) Foul(p, h, 0, "REACH-IN");
                }
            }
            if (p.T > p.Dur) p.Set(Act.Free, 0);
        }

        // ---------------------------------------------------------------- body contact

        void Contacts()
        {
            for (int i = 0; i < Players.Length; i++)
                for (int j = i + 1; j < Players.Length; j++) Contact(Players[i], Players[j]);
        }

        void Contact(Player a, Player b)
        {
            const float r = 0.68f;
            if (a.Id == Inbounder || b.Id == Inbounder) return;
            if (MathF.Abs(a.Pos.Y - b.Pos.Y) > 1.2f) return;
            bool low = a.Act == Act.Down || a.Act == Act.GetUp;
            if (low || b.Act == Act.Down || b.Act == Act.GetUp) { Around(low ? a : b, low ? b : a); return; }
            Vector3 d = M.Flat(b.Pos - a.Pos);
            float l = d.Length();
            if (l >= r) return;
            Vector3 n = l > 1e-3f ? d / l : Vector3.UnitX;
            float ma = Hold(a), mb = Hold(b), sum = ma + mb;
            a.Pos -= n * (r - l) * (mb / sum);
            b.Pos += n * (r - l) * (ma / sum);
            float close = Vector3.Dot(a.Vel - b.Vel, n);
            if (close <= 0) return;
            float imp = close * 1.05f / sum;
            if (!Scripted(a)) a.Vel -= n * imp * mb;
            if (!Scripted(b)) b.Vel += n * imp * ma;
            if (Phase != Phase.Live || a.Team == b.Team || close < 3f) return;

            Player h = Holder;
            Player runner = h == a ? a : h == b ? b : null, other = runner == a ? b : a;
            Vector3 away = runner == a ? n : -n;
            if (runner != null && other.Act == Act.Charge && !Scripted(runner))
            {
                Knock(other, away * MathF.Min(close, 5) * 0.6f, 1.2f);
                runner.Stats.Tov++;
                if (Config.Full) runner.Stats.Fouls++;
                other.Stats.Highlights++;
                Ball.Shooter = Ball.Passer = -1;
                Emit(Ev.Turnover, other.Id, 1, "CHARGE");
                runner.NoCatchUntil = Time + 0.5f;
                Loose(new Vector3(0, 1, 0));
                EndPlay(other.Team);
                return;
            }
            if (close < 5.8f) return;
            Player light = ma < mb ? a : b;
            if (Scripted(light)) light = light == a ? b : a;
            if (Scripted(light) || !light.OnFeet) return;
            Vector3 push = (light == a ? -n : n) * close * 0.4f;
            if (close > 9.6f) Knock(light, push, 1.1f); else if (Rng.Chance(0.35f)) Stagger(light, push, 0.4f);
        }

        /// <summary>Someone on the floor takes up as much of it as their body does. Everyone else steps round them, never through.</summary>
        void Around(Player down, Player o)
        {
            if (Scripted(o) || o.Pos.Y > 0.5f) return;
            const float room = 0.7f;
            Body.Lying(down, out Vector3 head, out Vector3 feet);
            Vector3 from;
            if (o.Act == Act.Down || o.Act == Act.GetUp)
            {
                // Two in a heap roll off each other.
                Body.Lying(o, out Vector3 h2, out Vector3 f2);
                Ragdoll.Nearest(head, feet, h2, f2, out float s, out float t);
                from = Vector3.Lerp(h2, f2, t) - Vector3.Lerp(head, feet, s);
            }
            else
            {
                M.SegDist(o.Pos, head, feet, out float s);
                from = M.Flat(o.Pos) - Vector3.Lerp(head, feet, s);
            }
            float l = from.Length();
            if (l >= room) return;
            Vector3 n = l > 0.02f ? from / l : M.Norm(M.Flat(o.Pos - down.Pos), down.RightDir);
            o.Pos += n * MathF.Min(room - l, 5 * Dt);
            float into = Vector3.Dot(o.Vel, n);
            if (into < 0) o.Vel -= n * into;
        }

        static bool Scripted(Player p) => p.Act == Act.Layup || p.Act == Act.Dunk || p.Act == Act.Hang;
        static float Hold(Player p) =>
            Scripted(p) ? p.Mass * 6 : p.Mass * (1 + p.Build.R.Strength / 150f) * (p.BoxOut ? 2.6f : p.Stance || p.Post || p.Act == Act.Charge ? 1.6f : 1);
    }
}
