using System;
using System.Numerics;

namespace DH.Sim
{
    public static class J
    {
        public const int Pelvis = 0, Chest = 1, Neck = 2, Head = 3, ShL = 4, ShR = 5, ElL = 6, ElR = 7, HaL = 8, HaR = 9,
            HipL = 10, HipR = 11, KnL = 12, KnR = 13, FtL = 14, FtR = 15, Count = 16;

        /// <summary>Limbs to draw, as joint pairs.</summary>
        public static readonly int[,] Bones =
        {
            { Pelvis, Chest }, { Chest, Neck }, { Neck, Head }, { ShL, ShR }, { HipL, HipR },
            { ShL, ElL }, { ElL, HaL }, { ShR, ElR }, { ElR, HaR }, { HipL, KnL }, { KnL, FtL }, { HipR, KnR }, { KnR, FtR }
        };
    }

    /// <summary>
    /// Procedural stand-in for the Mixamo clips: works out where every joint should be from the player's state.
    /// The ball always leads and the hands follow it, so it never drifts out of them.
    /// </summary>
    public static class Body
    {
        const float Deg = MathF.PI / 180;

        public static bool IsDribbling(Player p, bool live) => live && (p.Act == Act.Free || p.Act == Act.Dribble);

        /// <summary>How high the middle of the ball comes up on a dribble.</summary>
        static float DribbleTop(Player p) => p.Build.Height * (p.Act == Act.Dribble ? 0.42f : p.Post ? 0.4f : M.Lerp(0.5f, 0.45f - 0.04f * p.Pressure, p.Ready * (1 - M.Clamp01(p.Speed / 2))));

        /// <summary>The dribble phase with the ball at this height and on its way up.</summary>
        internal static float Rising(Player p, float y)
        {
            float u = M.Clamp((y - p.Pos.Y - Court.BallR) / (DribbleTop(p) - Court.BallR), 0, 1);
            return 1 - MathF.Sqrt((1 - u) / 4);
        }

        /// <summary>Where the ball can be without being inside the chest, stomach or head of whoever has it: pushed out to the side it is on.</summary>
        internal static Vector3 Around(Player p, Ball ball, float time, Vector3 at, Vector3[] o)
        {
            Solve(p, ball, time, o);
            float stout = MathF.Sqrt(MathF.Max(1, p.Build.Weight / (p.Build.Height * p.Build.Height) / 24)), size = p.Build.Height / 1.95f;
            for (int n = 0; n < 2; n++)
            {
                at = Out(at, o[J.Pelvis], o[J.Neck], 0.165f * size * stout, p.Forward);
                at = Out(at, o[J.Neck], o[J.Head] + (o[J.Head] - o[J.Neck]) * 0.4f, 0.11f * size, p.Forward);
            }
            return at;
        }

        static Vector3 Out(Vector3 at, Vector3 a, Vector3 b, float thick, Vector3 fwd)
        {
            Vector3 ab = b - a, d = at - a - ab * M.Clamp01(Vector3.Dot(at - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f));
            float l = d.Length(), r = thick + Court.BallR;
            return l >= r ? at : at + (l > 0.01f ? d / l : fwd) * (r - l);
        }

        /// <summary>Metres covered by one full cycle of two steps. Longer with speed, and short when sliding or backing up.</summary>
        public static float Cycle(Player p)
        {
            float v = p.Speed;
            return M.Lerp(0.4f + 0.12f * v, 1.1f + 0.36f * v, Straight(p));
        }

        /// <summary>1 when running the way the player faces, 0 when going sideways or backwards.</summary>
        static float Straight(Player p) => M.Smooth((Vector3.Dot(M.Norm(M.Flat(p.Vel), p.Forward), p.Forward) - 0.2f) * 1.6f);

        /// <summary>The share of a cycle each foot spends on the floor.</summary>
        static float Planted(float speed) => M.Lerp(0.62f, 0.36f, speed / 6.5f);

        /// <summary>
        /// Where the ball is during a jump shot. m is the meter: down into the pocket by the shooting hip, up the shooting side to the
        /// set point above the eyes, a beat there, then out to full extension at the perfect release.
        /// </summary>
        static void ShotPath(Player p, float m, out float f, out float r, out float y)
        {
            float H = p.Build.Height, set = M.Smooth((m - 0.22f) / 0.36f), push = M.Smooth((m - 0.78f) / 0.19f);
            // Heavier players hold it further out, higher and nearer the middle, so the other arm clears the stomach.
            float belly = M.Clamp((p.Build.Weight / (H * H) - 23) * 0.04f, 0, 0.12f) * (1 - set);
            r = p.Hand * M.Lerp(H * 0.1f, H * 0.035f, set) * (1 - belly * 3);
            // Out around the chin rather than through it.
            f = M.Lerp(0.27f + belly + 0.07f * MathF.Sin(set * MathF.PI), 0.44f, push);
            y = M.Lerp(M.Lerp(H * 0.56f + belly * 0.5f, H * 1.08f, set), H * 0.81f + p.Arm * 0.86f, push);
        }

        /// <summary>
        /// How the hands hold a jump shot, for Rig.Solve. The sign is the shooting hand, 1 right and -1 left. The size is 1 with the ball
        /// in hand and up to 2 on the follow-through, when the wrist has snapped. 0 is any other time.
        /// </summary>
        public static float Grip(Player p)
        {
            if (p.Act == Act.Gather && !p.Released || p.Act == Act.PumpFake) return p.Hand;
            return Following(p) ? p.Hand * (1 + M.Smooth(p.FollowThrough / 0.38f)) : 0;
        }

        static bool Following(Player p) => p.FollowThrough > 0 && (p.Act == Act.Gather || p.Act == Act.Free);

        /// <summary>
        /// Going after a ball: how far the knees bend (as a crouch), how far the back tips in radians, and which way. A ball on the floor
        /// takes the knees and the back, one out to the side takes a lean, and one overhead is mostly arms.
        /// </summary>
        static void After(Player p, out float knees, out float tip, out Vector3 dir, out float low, out float far)
        {
            float H = p.Build.Height, w = M.Smooth(p.Grab), y = p.GrabAt.Y - p.Pos.Y;
            Vector3 d = M.Flat(p.GrabAt - p.Pos);
            dir = M.Norm(d, p.Forward);
            // Backs do not bend backwards: the lean for a ball behind goes out to the side, and fades until they have turned round.
            float ahead = Vector3.Dot(dir, p.Forward), turned = M.Smooth(1 + MathF.Min(0, ahead - 0.1f) * 1.4f);
            if (ahead < 0.1f) dir = M.Norm(dir - p.Forward * (ahead - 0.1f), p.Forward);
            low = p.Airborne ? 0 : M.Clamp01((0.62f - y / H) * 2);
            far = M.Clamp01((d.Length() - 0.35f) / 0.7f);
            float high = M.Clamp01((y / H - 0.82f) * 3);
            knees = w * low * 1.55f;
            tip = w * turned * M.Lerp(far * (0.5f - 0.2f * high), 0.95f + 0.22f * far, low);
        }

        /// <summary>How well placed the hands are for the ball they are after: 1 in front or close in, 0 well behind the back.</summary>
        public static float Facing(Player p)
        {
            Vector3 d = M.Flat(p.GrabAt - p.Pos);
            float l = d.Length();
            return MathF.Max(M.Smooth((Vector3.Dot(d / MathF.Max(l, 1e-3f), p.Forward) + 0.7f) * 1.6f), 1 - M.Smooth((l - 0.15f) / 0.25f));
        }

        /// <summary>What Rig.Solve needs to know about the hands: Grip, or while going after a loose ball, Snatch plus how far into it they are from 0 to 1.</summary>
        public static float Hold(Player p) => p.Grab > 0 && (p.Act == Act.Free || p.Act == Act.Jump) && !Following(p) ? Snatch + M.Smooth(p.Grab * 1.4f) : Grip(p);
        public const float Snatch = 4;

        /// <summary>The middle of the shoulders while going after a ball.</summary>
        public static Vector3 Shoulders(Player p)
        {
            After(p, out float knees, out float tip, out Vector3 dir, out _, out _);
            float H = p.Build.Height;
            return p.Pos + new Vector3(0, H * (0.5f - knees * 0.12f), 0) - p.Forward * knees * 0.12f + (new Vector3(0, MathF.Cos(tip), 0) + dir * MathF.Sin(tip)) * H * 0.305f;
        }

        /// <summary>How far the body still is from facing where the pass goes, round the way it is turning.</summary>
        internal static float ToPass(Player p)
        {
            float off = MathF.IEEERemainder(p.PassAim - p.Facing, 2 * MathF.PI);
            return MathF.Abs(off) > 1.8f && off * p.PassWay < 0 ? off + p.PassWay * 2 * MathF.PI : off;
        }

        /// <summary>How far round from straight ahead the ball is, to the right.</summary>
        internal static float Round(Player p, Vector3 ball) => MathF.IEEERemainder(M.Yaw(ball - p.Pos) - p.Facing, 2 * MathF.PI);

        /// <summary>From the dribble up to where a pass leaves, the ball goes round in front of the body and never through it.</summary>
        internal static Vector3 Bring(Player p, Vector3 from)
        {
            Vector3 to = BallPoint(p, false);
            float at = Round(p, from), goal = Round(p, to), far = M.Flat(from - p.Pos).Length();
            far += M.Clamp(0.42f - far, -0.1f, 0.2f);
            at += M.Clamp(goal - at, -0.6f, 0.6f);
            return p.Pos + M.Dir(p.Facing + at) * far + new Vector3(0, from.Y + M.Clamp(to.Y - from.Y, -0.2f, 0.2f), 0);
        }

        public static Vector3 BallPoint(Player p, bool dribbling)
        {
            float H = p.Build.Height, f = 0.3f, r = 0, y = H * 0.6f;
            if (dribbling)
            {
                if (p.Act == Act.Dribble)
                {
                    Clip c = p.Moves.Of(p.Move);
                    float at = M.Clamp01(p.T / p.Dur);
                    f = c.Value(Ch.BallFwd, at) * H;
                    r = c.Value(Ch.BallOut, at) * H * p.FromHand;
                    // A spin that never changes hands keeps it on its own side.
                    if (p.Keeps && p.Move == DribbleMove.Spin) r = MathF.Abs(r) * p.FromHand;
                    y = MathF.Max(Court.BallR, c.Value(Ch.BallUp, at) * H);
                    return p.Pos + M.Dir(p.Facing + p.Spin) * f + M.Right(p.Facing + p.Spin) * r + new Vector3(0, y, 0);
                }
                float top = DribbleTop(p), ph = p.DribblePhase % 1f, run = M.Clamp01(p.Speed / 7f);
                float u = ph < 0.5f ? 1 - 4 * ph * ph : 1 - 4 * (1 - ph) * (1 - ph);
                y = Court.BallR + (top - Court.BallR) * u;
                // Beside the front foot rather than over it. With a defender close it goes back by the hip, and the body is in between.
                float guard = p.Pressure * (1 - run);
                f = M.Lerp(0.32f + run * 0.25f, 0.12f, guard * 0.8f);
                r = p.Hand * M.Lerp(M.Lerp(0.42f, 0.36f, run), 0.5f, guard);
            }
            else if (p.Act == Act.Pass)
            {
                // Up into both hands where the pass leaves from, leading the body round.
                y = H * (p.Pass == Player.Throw.Lob || p.Pass == Player.Throw.Oop ? 0.92f : 0.67f);
                return p.Pos + M.Dir(p.Facing + M.Clamp(ToPass(p), -1.2f, 1.2f)) * 0.42f + new Vector3(0, y, 0);
            }
            else if (p.Act == Act.Gather)
            {
                ShotPath(p, p.T / p.MeterDur, out f, out r, out y);
            }
            // A fake shows the ball on its way up, then brings it back to the pocket.
            else if (p.Act == Act.PumpFake) ShotPath(p, 0.28f + 0.17f * MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI), out f, out r, out y);
            else if (p.Act == Act.Layup)
            {
                // Gathered to the chest over the first steps, then up in the finishing hand.
                float s = p.T / p.Dur, k = M.Smooth((s - 0.24f) / 0.6f);
                y = M.Lerp(H * 0.66f, p.StandReach * 0.98f, k);
                f = M.Lerp(0.34f, 0.36f, k);
                r = p.Hand * M.Lerp(0.1f, 0.24f, k) + (p.Euro ? p.MoveSide * 0.4f * MathF.Sin(M.Smooth(s / 0.84f) * MathF.PI) : 0);
                Sweep(p, s / 0.34f, ref f, ref r, ref y);
            }
            else if (p.Act == Act.Dunk)
            {
                float s = p.Share, w = M.Smooth((s - 0.55f) / 0.45f);
                Clip c = p.Moves.Of(p.Dunk);
                f = c.Value(Ch.BallFwd, s) * H; r = c.Value(Ch.BallOut, s) * H * p.Hand; y = c.Value(Ch.BallUp, s) * H;
                // However tall they are and whatever the poses say, it ends over the rim.
                float[] last = c.Keys[c.Keys.Count - 1].V;
                f += ((p.Dunk == DunkStyle.Reverse ? -0.5f : 0.5f) - last[Ch.BallFwd] * H) * w;
                r -= last[Ch.BallOut] * H * p.Hand * w;
                y += (Court.RimY + 0.1f - p.JumpH - last[Ch.BallUp] * H) * w;
                Sweep(p, s / 0.26f, ref f, ref r, ref y);
                return p.Pos + M.Dir(p.Facing + p.Spin) * f + M.Right(p.Facing + p.Spin) * r + new Vector3(0, y, 0);
            }
            return p.Pos + p.Forward * f + p.RightDir * r + new Vector3(0, y, 0);
        }

        /// <summary>From wherever the dribble had the ball, up into both hands. It never starts from anywhere else.</summary>
        static void Sweep(Player p, float k, ref float f, ref float r, ref float y)
        {
            if (k >= 1 || p.PickUp == default) return;
            float w = M.Smooth(k);
            // Coming over from the other hand, it goes round in front of the legs.
            float over = MathF.Abs(r - p.PickUp.Z);
            f = M.Lerp(p.PickUp.X, f, w) + (0.1f + 0.55f * M.Clamp01(over - 0.3f)) * MathF.Sin(w * MathF.PI);
            y = M.Lerp(p.PickUp.Y, y, w);
            r = M.Lerp(p.PickUp.Z, r, w);
        }

        /// <summary>Where a contesting hand is stretched to. The same point decides a block, so the ball comes off the hand you see.</summary>
        public static Vector3 Contest(Player p, int hand)
        {
            Vector3 sh = p.Pos + new Vector3(0, p.Build.Height * 0.81f, 0) + p.RightDir * (hand * p.Build.Height * 0.11f);
            return sh + Toward(p, sh, hand) * p.Arm * 0.97f;
        }

        /// <summary>At the ball, but never behind the back, across the face or below the chin.</summary>
        static Vector3 Toward(Player p, Vector3 sh, int hand)
        {
            Vector3 d = M.Norm(p.Aim - sh, Vector3.UnitY);
            float f = M.Clamp(Vector3.Dot(d, p.Forward), 0.08f, 0.6f), r = M.Clamp(Vector3.Dot(d, p.RightDir) * hand, -0.12f, 0.45f);
            return Vector3.Normalize(Vector3.UnitY * MathF.Max(0.72f, d.Y) + p.Forward * f + p.RightDir * (r * hand));
        }

        public static bool Uses(Player p, int hand) => p.Hands == 2 || p.Hands == hand;

        // ---------------------------------------------------------------- falling over and getting up

        /// <summary>The few things that make up a pose on the floor. The elbows and knees follow from them.</summary>
        struct Key
        {
            public Vector3 Hips, Spine, Side, HandL, HandR, FootL, FootR, Knee;
            public static Key Mix(Key a, Key b, float k)
            {
                k = M.Smooth(k);
                return new Key
                {
                    Hips = Vector3.Lerp(a.Hips, b.Hips, k), Spine = M.Norm(Vector3.Lerp(a.Spine, b.Spine, k), Vector3.UnitY), Side = M.Norm(Vector3.Lerp(a.Side, b.Side, k), a.Side),
                    HandL = Vector3.Lerp(a.HandL, b.HandL, k), HandR = Vector3.Lerp(a.HandR, b.HandR, k),
                    FootL = Vector3.Lerp(a.FootL, b.FootL, k), FootR = Vector3.Lerp(a.FootR, b.FootR, k), Knee = M.Norm(Vector3.Lerp(a.Knee, b.Knee, k), Vector3.UnitY)
                };
            }
        }

        /// <summary>How far down a player is, 0 standing and 1 on the floor.</summary>
        public static float Fallen(Player p) => p.Act == Act.Down ? M.Smooth(p.T / 0.42f) : p.Act == Act.GetUp ? 1 - M.Smooth(p.T / p.Dur * 1.2f) : 0;

        /// <summary>The line on the floor that a fallen body covers.</summary>
        public static void Lying(Player p, out Vector3 head, out Vector3 feet)
        {
            float k = Fallen(p) * p.Build.Height;
            head = M.Flat(p.Pos) + p.Forward * (p.FallFront ? 0.48f : p.Flat ? -0.54f : -0.46f) * k;
            feet = M.Flat(p.Pos) + p.Forward * (p.FallFront ? -0.27f : 0.41f) * k;
        }

        /// <summary>
        /// Every pose on the way down and back up is one a body can hold: legs apart, knees the right way, hands out to break the fall.
        /// Hands, hips and feet rest on the floor at their own thickness, so nothing goes through it or through the other leg.
        /// </summary>
        static void Fall(Player p, float time, Vector3[] o)
        {
            float H = p.Build.Height, t = p.T, deep = 0.085f * H * MathF.Sqrt(MathF.Max(1, p.Build.Weight / (H * H) / 24));
            Vector3 f = p.Forward, r = p.RightDir, up = Vector3.UnitY, at = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z);
            int lead = p.FallSide;
            Vector3 L(float a, float b, float c) => at + f * (a * H) + r * (b * H) + up * c;

            Key stand = new Key
            {
                Hips = L(-0.02f, 0, 0.47f * H), Spine = Vector3.Normalize(up + f * 0.12f), Side = r, HandL = L(0.1f, -0.17f, 0.5f * H), HandR = L(0.1f, 0.17f, 0.5f * H),
                FootL = L(0, -0.075f, 0.07f), FootR = L(0, 0.075f, 0.07f), Knee = f
            };
            Key slip, floor, rise;
            if (p.FallFront)
            {
                // Pitched forward onto hands and knees.
                slip = new Key { Hips = L(0.04f, 0, 0.38f * H), Spine = Vector3.Normalize(up + f * 0.75f), Side = r, HandL = L(0.42f, -0.15f, 0.42f * H), HandR = L(0.42f, 0.15f, 0.36f * H), FootL = L(-0.1f, -0.09f, 0.08f), FootR = L(-0.02f, 0.09f, 0.07f), Knee = Vector3.Normalize(f - up * 0.3f) };
                floor = new Key { Hips = L(0.06f, 0, 0.275f * H), Spine = Vector3.Normalize(f + up * 0.2f), Side = r, HandL = L(0.4f, -0.14f, 0.05f), HandR = L(0.36f, 0.14f, 0.05f), FootL = L(-0.17f, -0.1f, 0.08f), FootR = L(-0.15f, 0.1f, 0.08f), Knee = Vector3.Normalize(f * 0.4f - up) };
                rise = new Key { Hips = L(0.02f, 0, 0.31f * H), Spine = Vector3.Normalize(up + f * 0.9f), Side = r, HandL = L(0.25f, -0.13f, 0.22f * H), HandR = L(0.25f, 0.13f, 0.22f * H), FootL = L(lead < 0 ? 0.12f : -0.16f, -0.09f, 0.07f), FootR = L(lead > 0 ? 0.12f : -0.16f, 0.09f, 0.07f), Knee = Vector3.Normalize(f - up * 0.2f) };
            }
            else
            {
                // Feet go out in front, arms go out wide, then down onto the seat with both hands behind.
                float back = p.Flat ? M.Lerp(1.45f, 0.95f, M.Smooth((t / p.Dur - 0.62f) / 0.3f)) : 0.95f;
                if (p.Act == Act.GetUp) back = 0.95f;
                Vector3 spine = up * MathF.Cos(back) - f * MathF.Sin(back), sh = at - f * (0.1f * H) + up * deep + spine * (0.305f * H);
                float flat = M.Smooth((back - 0.95f) / 0.5f);
                Vector3 Hand(int s) => Vector3.Lerp(L(-0.47f, s * 0.19f, 0.05f), M.Flat(sh) + r * (s * (p.Arm * 0.72f + 0.1f * H)) + f * 0.12f + up * 0.06f, flat);
                slip = new Key { Hips = L(-0.06f, 0, 0.3f * H), Spine = Vector3.Normalize(up - f * 0.45f), Side = Vector3.Normalize(r + up * 0.15f * lead), HandL = L(0.12f, -0.36f, (lead < 0 ? 0.36f : 0.56f) * H), HandR = L(0.12f, 0.36f, (lead > 0 ? 0.36f : 0.56f) * H), FootL = L(lead < 0 ? 0.3f : 0.18f, -0.12f, 0.1f), FootR = L(lead > 0 ? 0.3f : 0.18f, 0.12f, 0.1f), Knee = Vector3.Normalize(f + up * 0.6f) };
                floor = new Key { Hips = L(-0.1f, 0, deep), Spine = spine, Side = r, HandL = Hand(-1), HandR = Hand(1), FootL = L(lead < 0 ? 0.35f : 0.25f, -0.13f, 0.07f), FootR = L(lead > 0 ? 0.35f : 0.25f, 0.13f, 0.07f), Knee = Vector3.Normalize(up + f * 0.2f) };
                // One foot under, one hand still on the floor, chest over the knees.
                rise = new Key { Hips = L(-0.1f, 0, 0.2f * H), Spine = Vector3.Normalize(up + f * 0.55f), Side = r, HandL = lead > 0 ? L(-0.22f, -0.2f, 0.05f) : L(0.2f, -0.15f, 0.27f * H), HandR = lead < 0 ? L(-0.22f, 0.2f, 0.05f) : L(0.2f, 0.15f, 0.27f * H), FootL = L(lead < 0 ? 0.1f : 0.02f, -0.1f, 0.07f), FootR = L(lead > 0 ? 0.1f : 0.02f, 0.1f, 0.07f), Knee = Vector3.Normalize(f + up * 0.35f) };
            }

            Key k;
            if (p.Act == Act.Down)
            {
                k = t < 0.2f ? Key.Mix(stand, slip, t / 0.2f * 0.8f + 0.1f) : Key.Mix(slip, floor, (t - 0.2f) / 0.24f);
                // The landing gives a little, and then they breathe.
                float land = t - 0.42f;
                if (land > 0) k.Spine = M.Norm(k.Spine + up * (0.16f * MathF.Exp(-land * 7) * MathF.Sin(land * 16) + 0.015f * MathF.Sin(time * 5)), up);
            }
            else
            {
                float q = p.T / p.Dur;
                k = q < 0.5f ? Key.Mix(floor, rise, q / 0.5f) : Key.Mix(rise, stand, (q - 0.5f) / 0.5f);
                // Feet are picked up and put down, one after the other.
                float a = MathF.Sin(M.Clamp01(q / 0.5f) * MathF.PI) * 0.07f, b = MathF.Sin(M.Clamp01((q - 0.5f) / 0.45f) * MathF.PI) * 0.05f;
                k.FootL.Y += lead > 0 ? a : b; k.FootR.Y += lead > 0 ? b : a;
            }
            Build(p, k, H, o);
        }

        static void Build(Player p, Key k, float H, Vector3[] o)
        {
            Vector3 up = Vector3.UnitY, side = M.Norm(k.Side - k.Spine * Vector3.Dot(k.Side, k.Spine), p.RightDir), front = Vector3.Cross(side, k.Spine);
            if (Vector3.Dot(front, p.Forward) < 0 && MathF.Abs(k.Spine.Y) > 0.3f) front = -front;
            float shW = H * 0.118f * (0.88f + p.Build.Shoulders * 0.0024f), hipW = H * 0.055f;
            o[J.Pelvis] = k.Hips; o[J.Chest] = k.Hips + k.Spine * H * 0.22f; o[J.Neck] = k.Hips + k.Spine * H * 0.335f;
            // Chin up off the floor.
            o[J.Head] = o[J.Neck] + Vector3.Normalize(k.Spine + up * 0.55f + front * 0.1f) * H * 0.095f;
            Vector3 sh = k.Hips + k.Spine * H * 0.305f;
            o[J.ShL] = sh - side * shW; o[J.ShR] = sh + side * shW; o[J.HipL] = k.Hips - side * hipW; o[J.HipR] = k.Hips + side * hipW;
            for (int s = -1; s <= 1; s += 2)
            {
                int i = s < 0 ? 0 : 1;
                o[J.FtL + i] = s < 0 ? k.FootL : k.FootR;
                o[J.KnL + i] = Bend(o[J.HipL + i], ref o[J.FtL + i], H * 0.25f, H * 0.25f, k.Knee + side * (s * 0.3f));
                o[J.HaL + i] = s < 0 ? k.HandL : k.HandR;
                o[J.ElL + i] = Bend(o[J.ShL + i], ref o[J.HaL + i], p.Arm * 0.48f, p.Arm * 0.52f, side * (s * 0.7f) - front * 0.5f + up * 0.25f);
                o[J.ElL + i].Y = MathF.Max(o[J.ElL + i].Y, 0.06f); o[J.KnL + i].Y = MathF.Max(o[J.KnL + i].Y, 0.07f);
            }
        }

        /// <summary>1 when standing around, 0 when moving or doing anything else.</summary>
        public static float Still(Player p) =>
            p.Act == Act.Free && !p.Airborne && !p.HandsUp && !p.Stance && !p.Post ? 1 - M.Smooth((p.Speed - 0.2f) / 2) : 0;

        /// <summary>Fill joints with the target pose for this tick. A caller that eases over time passes how upright they stand, from Still, and how low a stance has left them.</summary>
        public static void Solve(Player p, Ball ball, float time, Vector3[] o, float still = -1, float sunk = 0)
        {
            if (p.Act == Act.Down || p.Act == Act.GetUp) { Fall(p, time, o); return; }
            float H = p.Build.Height, yaw = p.Facing + p.Spin;
            Vector3 fwd = M.Dir(yaw), right = M.Right(yaw), up = Vector3.UnitY;
            bool has = ball.State == BallState.Held && ball.Holder == p.Id;
            bool air = p.Airborne;
            Vector3 vel = M.Flat(p.Vel);
            float speed = air ? 0 : vel.Length();
            Vector3 vdir = M.Norm(vel, fwd);

            Clip clip = p.Moves.Now(p);
            float when = clip == null ? 0 : p.Share;
            int from = p.Act == Act.Dunk ? p.Hand : p.FromHand;

            // Crouch: 0 standing tall, 1 deep.
            // Standing around, they stand up straight. The knees give as they start to move.
            if (still < 0) still = Still(p);
            float crouch = M.Lerp(0.12f, 0.11f * p.Ready, still);
            if (p.Stance) crouch = 0.62f;
            else if (p.Post) crouch = 0.5f;
            else if (clip != null) crouch = clip.Value(Ch.Crouch, when);
            else if (p.Act == Act.Gather) crouch = p.Released ? 0.1f : 0.68f * M.Smooth(p.T / p.MeterDur / 0.18f + 0.3f) * (1 - M.Smooth((p.T / p.MeterDur - 0.26f) / 0.3f));
            else if (p.Act == Act.PumpFake) crouch = 0.5f;
            else if (p.Act == Act.Jump && !p.Released)
            {
                // Sinks into it, then drives up through the floor.
                float q = p.Loading;
                crouch = M.Lerp(0.05f, M.Lerp(0.45f, 1, (p.Load - 0.1f) / 0.12f), M.Smooth(q / 0.72f)) * (1 - 0.8f * M.Smooth((q - 0.72f) / 0.28f));
            }
            else if (p.Act == Act.Steal) crouch = 0.45f;
            else if (p.Act == Act.Stagger) crouch = 0.5f;
            // Sinks on the last step, then drives up off it.
            else if (p.Act == Act.Layup) { float q = M.Clamp01(p.T / p.Dur / 0.36f); crouch = 0.2f + 0.4f * MathF.Sin(q * q * MathF.PI * 0.85f); }
            else if (p.Act == Act.Free && has) crouch = M.Lerp(0.3f, M.Lerp(0.03f, 0.24f + 0.14f * p.Pressure, p.Ready), still);
            // From standing, sinking into anything but a shot or a jump takes a moment.
            if (p.Stance || p.Post || p.Act != Act.Free && p.Act != Act.Jump && p.Act != Act.Gather) crouch *= 1 - still;
            crouch = MathF.Max(crouch, p.Stance || p.Post ? 0 : sunk);
            crouch += p.Dig * 0.3f + 0.5f * MathF.Sin(p.Land * MathF.PI) * (p.Act == Act.Free ? 1 : 0);
            After(p, out float knees, out float tip, out Vector3 after, out _, out _);
            crouch = MathF.Max(crouch * (1 - M.Smooth(p.Grab) * 0.5f), knees);
            if (air) crouch = 0;
            crouch += M.Lerp(0.02f, 0.012f, still) * MathF.Sin(time * 2.4f + p.Id * 1.7f);
            // Nobody just stands there: the weight rolls from foot to foot, knees and shoulders with it, and a dribbler rides the bounce.
            float alive = still * (air || p.Grab > 0 ? 0 : 1), beat = time * (1.5f + 0.9f * p.Ready) + p.Id * 2.1f;
            float roll = (MathF.Sin(beat) + 0.35f * MathF.Sin(beat * 1.9f + 1)) * alive, nod = MathF.Sin(beat * 0.73f + 2) * alive;
            crouch += alive * p.Ready * 0.035f * MathF.Sin(beat * 2);
            if (has && p.DribblePhase > 0) crouch += alive * 0.05f * MathF.Cos(p.DribblePhase * 2 * MathF.PI + MathF.PI);

            float legU = H * 0.25f, legL = H * 0.25f, straight = still * (1 - M.Clamp01(crouch * 4)), hipH = H * (0.5f + 0.022f * straight) - crouch * H * 0.12f;
            // The stride. swing is 1 when the left foot is furthest forward and -1 when the right one is.
            float going = M.Clamp01(speed / 1.2f), run = M.Smooth((speed - 1.5f) / 3.5f), ahead = Straight(p), plant = Planted(speed);
            float swing = MathF.Cos(p.Stride * 2 * MathF.PI) * going;
            // Lowest as a foot takes the weight, highest between steps.
            float bob = -MathF.Cos((p.Stride - plant * 0.5f) * 4 * MathF.PI) * M.Lerp(0.008f, 0.03f, run) * going - 0.035f * run;
            float lean = M.Clamp(Vector3.Dot(vel, fwd) * 0.035f, -0.12f, 0.26f) + crouch * 0.3f;
            if (p.Act == Act.Charge) lean = -0.15f;
            float side = M.Clamp(Vector3.Dot(vel, right) * 0.02f, -0.1f, 0.1f);
            // Into the push: forward out of a start, back against a stop, and over toward the inside of a turn.
            lean += M.Clamp(Vector3.Dot(p.Push, fwd) * 0.02f, -0.28f, 0.26f);
            side += M.Clamp(Vector3.Dot(p.Push, right) * 0.032f, -0.48f, 0.48f);
            // A stagger goes the way of the hit, and is fought back upright.
            if (p.Act == Act.Stagger)
            {
                float off = 0.5f * MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI);
                lean += Vector3.Dot(p.FallDir, fwd) * off; side += Vector3.Dot(p.FallDir, right) * off;
            }
            if (clip != null)
            {
                lean = MathF.Tan(clip.Value(Ch.Lean, when) * Deg);
                side = MathF.Tan(clip.Value(Ch.Tilt, when) * Deg) * from;
            }
            if (p.Act == Act.Hang)
            {
                // Hands on the rim, hips swinging under it.
                Vector3 to = M.Flat(p.Hold - p.Pos) / (Court.RimY - p.Pos.Y - H * 0.5f);
                lean = Vector3.Dot(to, fwd); side = Vector3.Dot(to, right);
            }
            // Stretching up at a shot.
            if (p.HandsUp) lean += 0.1f;
            lean += 0.02f * nod;
            side -= 0.03f * roll;
            Vector3 spine = Vector3.Normalize(up + fwd * lean + right * side);
            if (p.Grab > 0) spine = Vector3.Normalize(Vector3.Lerp(spine, up * MathF.Cos(tip) + after * MathF.Sin(tip), M.Smooth(p.Grab)));
            Vector3 pelvis = p.Pos + up * (hipH + bob) - fwd * (crouch * 0.12f + (clip != null && !air ? MathF.Max(0, lean) * 0.12f : 0)) + right * (roll * H * M.Lerp(0.005f, 0.018f, p.Ready));
            Vector3 chest = pelvis + spine * H * 0.22f, neck = pelvis + spine * H * 0.335f;
            o[J.Pelvis] = pelvis; o[J.Chest] = chest; o[J.Neck] = neck;
            bool pounding = has && IsDribbling(p, true) && p.DribblePhase > 0;
            o[J.Head] = neck + Vector3.Normalize(up + fwd * (lean * 0.4f + 0.08f)) * H * 0.095f;

            // The chest twists against the hips, led by the arm opposite the front foot.
            bool shooting = Grip(p) != 0;
            float free = has ? 0.6f : 1;
            float twist = swing * M.Lerp(0.06f, 0.36f, run) * M.Lerp(0.3f, 1, ahead) * free + (shooting ? p.Hand * 0.2f : 0), turn = swing * M.Lerp(0.05f, 0.2f, run) * ahead;
            if (clip != null) { twist = twist * 0.4f - MathF.Tan(clip.Value(Ch.Turn, when) * Deg) * from; turn -= MathF.Tan(clip.Value(Ch.Turn, when) * Deg * 0.35f) * from; }
            twist += 0.07f * nod * (0.4f + 0.6f * p.Ready);
            // The shoulder over the ball dips with each push.
            float dip = pounding && p.Act == Act.Free ? p.Hand * (0.5f - M.Clamp01(ball.Pos.Y / DribbleTop(p))) * 0.14f : 0;
            Vector3 shR = Vector3.Normalize(right + fwd * twist - up * dip), hiR = Vector3.Normalize(right - fwd * turn + up * (MathF.Sin(p.Stride * 2 * MathF.PI) * 0.05f * run * ahead));
            float shW = H * 0.118f * (0.88f + p.Build.Shoulders * 0.0024f), hipW = H * 0.055f;
            Vector3 shC = pelvis + spine * H * 0.305f;
            o[J.ShL] = shC - shR * shW; o[J.ShR] = shC + shR * shW;
            o[J.HipL] = pelvis - hiR * hipW; o[J.HipR] = pelvis + hiR * hipW;

            Legs(p, o, speed, vdir, fwd, right, legU, legL, crouch, air, H, ahead, plant, straight, alive * p.Ready, time);
            Arms(p, ball, o, has, speed, fwd, right, H, time, swing, run * M.Lerp(0.35f, 1, ahead), roll, alive);
        }

        static void Legs(Player p, Vector3[] o, float speed, Vector3 vdir, Vector3 fwd, Vector3 right, float legU, float legL, float crouch, bool air, float H, float ahead, float plant, float straight, float alive, float time)
        {
            float foot = 0.07f, wide = H * (0.06f - 0.008f * straight + crouch * 0.12f);
            // Sliding feet stand wide enough that they never cross.
            if (!air) wide = MathF.Max(wide, MathF.Min(0.45f, Cycle(p) * plant * 0.55f + 0.05f) * (1 - ahead) * M.Clamp01(speed / 1.2f) * MathF.Abs(Vector3.Dot(vdir, right)));
            for (int s = -1; s <= 1; s += 2)
            {
                int hip = s < 0 ? J.HipL : J.HipR, kn = hip + 2, ft = hip + 4;
                Vector3 at;
                if (air || p.Act == Act.Hang)
                {
                    bool drive = p.Act == Act.Layup || p.Act == Act.Dunk || p.Act == Act.Hang;
                    bool lead = drive && s == p.Hand;   // off the other foot, as a right-hander goes up off the left
                    float tuck = drive ? (lead ? 0.2f : 0.05f) : 0.03f;
                    // Legs push out long off the floor, then the heels come up behind at the top.
                    float top = p.Act == Act.Jump && !p.Released ? M.Clamp01(p.Pos.Y / MathF.Max(0.1f, p.JumpH)) : 1;
                    if (p.Act == Act.Jump && !p.Released) tuck = M.Lerp(-0.015f, 0.05f, top * top) + s * p.StepSide * 0.015f * top;
                    if (p.Act == Act.Gather) at = o[hip] - Vector3.UnitY * (H * 0.485f) + fwd * (s == p.Hand ? 0.03f : -0.03f) + right * s * 0.05f;
                    else at = o[hip] - Vector3.UnitY * (H * (0.47f - tuck)) + fwd * (lead ? 0.28f : -0.13f * top * top) + right * s * 0.03f;
                    // Legs swing ahead of the hips under the rim, then reach out for the floor.
                    if (p.Act == Act.Hang) at += M.Flat(p.Pos - p.Hold) * 0.3f;
                    else if (p.Act == Act.Jump && p.Released)
                    {
                        // Coming down from a dunk they keep the shape of the jump, then both feet reach for the floor.
                        float high = M.Smooth((p.Pos.Y - 0.12f) / 0.45f);
                        Vector3 flying = o[hip] - Vector3.UnitY * (H * (s == p.Hand ? 0.3f : 0.4f)) + fwd * (s == p.Hand ? 0.24f : -0.16f) + right * s * 0.06f;
                        at = Vector3.Lerp(at + M.Flat(p.Vel) * 0.05f + right * s * 0.05f, flying, high);
                    }
                }
                else
                {
                    // Where this foot is in its cycle: on the floor first, then swinging through.
                    float ph = p.Stride + (s < 0 ? 0 : 0.5f), k = M.Clamp01(speed / 1.2f);
                    ph -= MathF.Floor(ph);
                    float half = Cycle(p) * plant * 0.5f, x, y;
                    if (ph < plant)
                    {
                        // Carried straight back at the speed the body moves forward, so it stays put on the floor.
                        float q = ph / plant;
                        x = half * (1 - 2 * q);
                        y = 0.09f * M.Smooth((q - 0.6f) / 0.4f) * M.Clamp01(speed / 4) * ahead;
                    }
                    else
                    {
                        // Heel up behind, then the knee drives through.
                        float q = (ph - plant) / (1 - plant), w = 1 - q, v = M.Clamp01(speed / 7);
                        float off = 0.09f * M.Clamp01(speed / 4) * ahead, kick = M.Lerp(0.05f, 0.18f + 0.62f * v, ahead), knee = M.Lerp(0.05f, 0.1f + 0.3f * v, ahead);
                        float back = half * M.Lerp(0.9f, 1.25f, ahead), front = half * M.Lerp(0.9f, 1.3f, ahead);
                        x = -half * w * w * w - back * 3 * w * w * q + front * 3 * w * q * q + half * q * q * q;
                        y = off * w * w * w + kick * 3 * w * w * q + knee * 3 * w * q * q;
                    }
                    // Runners land closer to the middle than they stand.
                    at = p.Pos + right * s * M.Lerp(wide, H * 0.045f, k * ahead * M.Clamp01(speed / 4)) + vdir * (x - 0.05f * ahead) * k + fwd * (crouch * 0.03f * s);
                    at.Y = p.Pos.Y + foot + y * k;
                    if (p.Act == Act.Stagger) at += right * s * 0.1f + p.FallDir * (s * Vector3.Dot(p.FallDir, right) > 0 ? 0.22f : -0.04f) * MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI);
                    // Small resets of the feet, one at a time, so they are never nailed down.
                    if (alive > 0)
                    {
                        float beat = time / 1.9f + p.Id * 0.37f + (s < 0 ? 0 : 0.5f), n = MathF.Floor(beat), step = M.Clamp01((beat - n) / 0.13f);
                        float Spot(float i, float q) { float h = MathF.Sin(i * 12.99f + q + p.Id * 7.1f + s) * 437.5f; return h - MathF.Floor(h) - 0.5f; }
                        Vector3 from = fwd * Spot(n - 1, 0) + right * 0.5f * Spot(n - 1, 5), to = fwd * Spot(n, 0) + right * 0.5f * Spot(n, 5);
                        at += (Vector3.Lerp(from, to, M.Smooth(step)) * 0.13f + Vector3.UnitY * 0.045f * MathF.Sin(step * MathF.PI)) * alive;
                    }
                }
                Clip clip = p.Moves.Now(p);
                if (clip != null)
                {
                    // Where the key poses put it. Running in for a dunk, the stride carries on until they leave the floor.
                    float when = p.Share, w = p.Act == Act.Dunk ? M.Smooth((when - 0.2f) / 0.18f) : 1;
                    int c = s == (p.Act == Act.Dunk ? p.Hand : p.FromHand) ? Ch.NearFwd : Ch.FarFwd;
                    Vector3 set = p.Pos + fwd * (clip.Value(c, when) * H) + right * (s * clip.Value(c + 1, when) * H);
                    set.Y = p.Pos.Y + foot + clip.Value(c + 2, when) * H;
                    at = Vector3.Lerp(at, set, w);
                }
                float load = p.Loading;
                if (!air && load > 0)
                {
                    // The gather: one foot steps to where the jump will leave from, and the other comes up beside it.
                    bool first = s == p.StepSide;
                    float q = M.Clamp01(first ? load / 0.5f : (load - 0.3f) / 0.5f), heel = M.Smooth((load - 0.8f) / 0.2f) * 0.05f;
                    Vector3 spot = p.Pos + M.Flat(p.Vel) * MathF.Max(0, p.Load - p.T) + right * s * H * 0.085f + fwd * (first ? 0.1f : -0.06f);
                    spot.Y = p.Pos.Y + foot + heel;
                    at = Vector3.Lerp(at, spot, M.Smooth(q)) + Vector3.UnitY * 0.1f * MathF.Sin(q * MathF.PI);
                }
                if (!air && p.Act == Act.Free)
                {
                    // A cut stands on the outside foot, which stays where it landed.
                    if (p.Dig > 0.02f && s == p.PlantSide) at = Vector3.Lerp(at, new Vector3(p.PlantFoot.X, p.Pos.Y + foot, p.PlantFoot.Z), M.Smooth(p.Dig));
                    // The other one is already on its way, so they never end up side by side.
                    else if (p.Dig > 0.02f) at += right * s * 0.16f * M.Smooth(p.Dig);
                    // Slow or standing, a step toward the ball with the near foot and the other left behind to balance.
                    if (p.Grab > 0)
                    {
                        After(p, out _, out _, out Vector3 dir, out float low, out float far);
                        at += dir * ((s == p.GrabSide ? 0.34f : -0.26f) * MathF.Max(low * 0.7f, far) * M.Smooth(p.Grab) * (1 - M.Clamp01(speed / 3)));
                        // Beside a ball on the floor, never through it.
                        Vector3 off = M.Flat(at - p.GrabAt);
                        if (p.GrabAt.Y - p.Pos.Y < 0.35f && off.Length() < 0.26f) at += (M.Norm(off, right * s) * 0.26f - off) * M.Smooth(p.Grab);
                    }
                }
                o[ft] = at;
                o[kn] = Bend(o[hip], ref o[ft], legU, legL, fwd + right * s * (0.25f * crouch + 0.22f * alive));
            }
        }

        static void Arms(Player p, Ball ball, Vector3[] o, bool has, float speed, Vector3 fwd, Vector3 right, float H, float time, float swing, float run, float roll, float alive)
        {
            // While a pass is brought round, the hand on the far side waits in front until the ball gets there. It does not reach through the chest for it.
            Vector3 Free(int s) => (fwd * 0.5f - Vector3.UnitY * 0.45f) * p.Arm + right * s * 0.1f;
            float Joins(int s) => M.Smooth((Round(p, ball.Pos) * s + 0.75f) / 0.45f);
            float arm = p.Arm;
            Clip clip = p.Moves.Now(p);
            float girth = M.Clamp01((p.Build.Weight / (H * H) - 27) / 6) * 0.1f;   // heavy players hold their arms clear of their hips
            Vector3 up = Vector3.UnitY;
            for (int s = -1; s <= 1; s += 2)
            {
                int sh = s < 0 ? J.ShL : J.ShR, el = sh + 2, ha = sh + 4;
                // Swings from the shoulder, opposite the legs: hip pocket to chest height, with the elbow bending more in front.
                float w = swing * s, lift = -0.12f * run + w * M.Lerp(0.3f, 0.85f, run), bend = M.Lerp(0.2f, 1.5f, run) + w * 0.35f * run;
                Vector3 inward = right * -s * run * (0.1f + 0.14f * MathF.Max(0, w));
                Vector3 uArm = Vector3.Normalize(-up * MathF.Cos(lift) + fwd * MathF.Sin(lift) + right * s * (0.19f + girth + 0.05f * run));
                Vector3 lArm = Vector3.Normalize(-up * MathF.Cos(lift + bend) + fwd * MathF.Sin(lift + bend) + right * s * (girth * 0.6f + 0.16f * (1 - run)) + inward);
                Vector3 loose = o[sh] + (uArm * 0.48f + lArm * 0.52f) * arm, t = loose;
                // Loose at the sides in the Locker. In a game the elbows stay bent and the hands ready.
                if (alive > 0) t = loose = Vector3.Lerp(loose, o[sh] - up * arm * 0.8f + fwd * (0.25f + 0.03f * s * roll) + right * s * (0.1f + girth), alive * p.Ready) + (fwd * 0.018f * s + right * 0.012f) * roll;
                bool strong = s == p.Hand, shot = false;
                float grip = MathF.Abs(Grip(p));

                if (has && grip > 0)
                {
                    // The shooting hand is behind and under the ball, and the other only steadies the side of it.
                    shot = true;
                    float m = p.Act == Act.Gather ? p.T / p.MeterDur : 0.3f, set = M.Smooth((m - 0.22f) / 0.36f), push = M.Smooth((m - 0.78f) / 0.19f);
                    Vector3 from = strong
                        ? -fwd * M.Lerp(M.Lerp(0.6f, 0.62f, set), 0.8f, push) - up * M.Lerp(M.Lerp(0.5f, 0.78f, set), 0.6f, push) + right * s * M.Lerp(0.6f, 0.05f, set)
                        : right * s - fwd * 0.25f - up * 0.1f;
                    t = ball.Pos + Vector3.Normalize(from) * (Court.BallR + 0.025f);
                }
                else if (grip > 0)
                {
                    // Held high with the wrist down until the arms drop.
                    shot = true;
                    Vector3 high = strong ? up * 0.87f + fwd * 0.49f - right * s * 0.06f : up * 0.72f + fwd * 0.42f - right * s * 0.02f;
                    t = Vector3.Lerp(loose, o[sh] + high * arm, grip - 1);
                }
                else if (has)
                {
                    Vector3 grasp = ball.Pos + right * s * 0.1f;
                    if (p.Act == Act.Pass) grasp = Vector3.Lerp(o[sh] + Free(s) + fwd * 0.03f, grasp, Joins(s));
                    if (clip != null)
                    {
                        float when = p.Share;
                        Vector3 away = o[sh] + (fwd * clip.Value(Ch.ArmFwd, when) + right * (s * clip.Value(Ch.ArmOut, when)) + up * clip.Value(Ch.ArmUp, when)) * arm;
                        if (p.Act == Act.Dunk) t = strong || clip.Value(Ch.Both, when) > 0.5f ? grasp - fwd * 0.03f : away;
                        else if (clip.Value(Ch.Both, when) > 0.5f) t = grasp;
                        else
                        {
                            // One hand lets go as it heads for the floor, and the other is already waiting where it will come up.
                            float floor = clip.FloorAt;
                            int side = when < floor || p.Keeps ? p.FromHand : p.Hand;
                            Vector3 on = new Vector3(ball.Pos.X, MathF.Max(ball.Pos.Y + 0.1f, p.Pos.Y + H * 0.2f), ball.Pos.Z) + right * (s * 0.05f);
                            if (s == side) t = on;
                            else if (s == p.Hand && !p.Keeps)
                            {
                                float next = MathF.Min(1, floor + 0.16f);
                                Vector3 wait = p.Pos + fwd * (clip.Value(Ch.BallFwd, next) * H) + right * (s * MathF.Abs(clip.Value(Ch.BallOut, next)) * H) + up * (H * 0.26f);
                                t = Vector3.Lerp(away, wait, M.Smooth((when - floor + 0.25f) / 0.25f));
                            }
                            else t = away;
                        }
                    }
                    else if (IsDribbling(p, true) && p.Act != Act.Gather && p.DribblePhase > 0)
                    {
                        if (strong)
                        {
                            // The palm rides the top of the ball and waits up high while it is on the floor.
                            float low = DribbleTop(p) - H * 0.05f + p.Pos.Y;
                            t = new Vector3(ball.Pos.X, MathF.Max(ball.Pos.Y + 0.1f, low), ball.Pos.Z);
                        }
                        else
                        {
                            // Up as a guard when slow, pumping when on the move.
                            // With nobody near, it hangs in front of the hip with the elbow in, and sways with the dribble.
                            float shield = p.Pressure, sway = MathF.Cos(p.DribblePhase * 2 * MathF.PI);
                            Vector3 easy = o[sh] - up * arm * (0.82f + 0.02f * sway) + fwd * (0.2f + 0.035f * sway) + right * s * (0.09f + girth);
                            Vector3 guard = o[sh] - up * arm * 0.5f + fwd * (0.5f + 0.03f * sway) + right * s * 0.04f;
                            Vector3 calm = o[sh] + (loose - o[sh]) * 0.9f + fwd * 0.04f;
                            t = Vector3.Lerp(Vector3.Lerp(easy, guard, shield), calm, M.Smooth((speed - 2) / 2.2f));
                        }
                    }
                    else if (p.Act == Act.Layup && p.T > p.Dur * 0.5f && !strong)
                        t = o[sh] + fwd * 0.3f + right * s * 0.22f - up * arm * 0.2f;
                    else t = grasp - fwd * 0.03f;
                }
                else if (p.Act == Act.Dunk) t = Vector3.Lerp(t, ball.Pos, p.Share);
                else if (p.Act == Act.Hang) t = strong || p.Dunk == DunkStyle.TwoHand
                    ? new Vector3(p.Hold.X, Court.RimY, p.Hold.Z) + right * s * 0.12f
                    : o[sh] - up * arm * 0.7f + right * s * 0.25f;
                else if (p.FollowThrough > 0) t = strong || p.Act != Act.Layup ? o[sh] + up * arm * 0.86f + fwd * (strong ? 0.36f : 0.22f) : t;
                // The arms follow the ball out.
                else if (p.Act == Act.Pass)
                {
                    // The far arm of a pass out to the side goes ahead, not across the chest.
                    Vector3 way = M.Dir(p.Facing + s * M.Clamp(s * ToPass(p), -0.35f, 1.2f)), on = ball.Pos + right * s * 0.1f - o[sh];
                    if (on.Length() > arm * 0.9f) on *= arm * 0.9f / on.Length();
                    t = o[sh] + Vector3.Lerp(Vector3.Lerp(Free(s), on, Joins(s)), way * arm * 0.9f - up * 0.06f, M.Smooth(p.T / 0.1f));
                }
                // Arms out for balance on the way down.
                else if (p.Act == Act.Jump && p.Released) t = o[sh] + (right * (s * M.Lerp(0.26f, 0.62f, M.Smooth(p.Pos.Y / 0.5f))) + fwd * 0.3f - up * M.Lerp(0.72f, 0.1f, M.Smooth(p.Pos.Y / 0.5f))) * arm;
                else if (p.Act == Act.Jump && !p.Released)
                {
                    // Back behind the hips while the knees bend, then through past the chest and up. They come down in front.
                    Vector3 wind = o[sh] - fwd * arm * 0.42f - up * arm * 0.72f + right * s * 0.1f, mid = o[sh] + fwd * arm * 0.55f - up * arm * 0.15f + right * s * 0.06f;
                    Vector3 high = o[sh] + up * arm * 0.93f + fwd * 0.2f + right * s * 0.05f;
                    // At a shooter: the hand goes at the ball. The other arm drops out to the side to balance it.
                    if (p.Blocking) high = Uses(p, s) ? o[sh] + Toward(p, o[sh], s) * arm * 0.97f : o[sh] + right * s * arm * 0.5f - up * arm * 0.45f + fwd * 0.22f;
                    float u = M.Smooth(p.ArmsUp), swung = p.T < p.Load ? M.Smooth(p.Loading / 0.65f) : 0;
                    Vector3 low = Vector3.Lerp(p.T < p.Load ? loose : o[sh] + fwd * arm * 0.4f - up * arm * 0.5f + right * s * 0.14f, wind, swung);
                    t = Vector3.Lerp(Vector3.Lerp(low, mid, u), Vector3.Lerp(mid, high, u), u);
                }
                else if (p.Act == Act.Stagger) t = o[sh] + right * s * arm * 0.66f + up * arm * (0.12f * MathF.Sin(time * 13 + s * 2)) + fwd * 0.2f - up * 0.1f;
                else if (p.HandsUp)
                {
                    // Hands follow the ball, and never hold still.
                    Vector3 wave = right * 0.035f * MathF.Sin(time * 9 + s) + up * 0.02f * MathF.Sin(time * 7 + s * 2);
                    t = Uses(p, s) ? o[sh] + Toward(p, o[sh], s) * arm * 0.95f + wave : o[sh] + right * s * arm * 0.6f - up * arm * 0.3f + fwd * 0.26f + wave;
                }
                else if (p.Act == Act.Steal) t = strong ? Vector3.Lerp(t, ball.Pos, MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI)) : t;
                else if (p.Act == Act.Charge) t = o[J.Chest] + right * s * 0.08f + fwd * 0.2f;
                else if (p.Act == Act.Cheer) t = o[sh] + up * arm * (0.8f + 0.12f * MathF.Sin(time * 9 + s + p.Id)) + right * s * 0.3f;
                else if (p.BoxOut) t = o[sh] + right * s * arm * 0.62f - fwd * 0.3f - up * arm * 0.3f;
                else if (p.Stance)
                {
                    // Active hands: the one nearer the ball digs down at it, the other stays wide in the passing lane.
                    Vector3 to = ball.Pos - o[sh];
                    bool close = ball.State == BallState.Held && M.Flat(to).Length() < 2.2f, near = close && Vector3.Dot(ball.Pos - p.Pos, right) * s >= 0;
                    float beat = MathF.Sin(time * 6.5f + s * 1.3f + p.Id), dig = near ? 0.55f + 0.45f * MathF.Sin(time * 4.1f + p.Id) : 0;
                    t = o[sh] + right * s * arm * 0.68f + fwd * 0.3f - up * arm * (near ? 0.42f : 0.16f) + up * 0.035f * beat;
                    // Up to the ball and no further, so it never goes into the player behind it.
                    t = Vector3.Lerp(t, o[sh] + M.Norm(to, fwd) * MathF.Min(arm * 0.9f, MathF.Max(0.3f, to.Length() - 0.3f)), dig * 0.7f);
                }
                if (p.Grab > 0 && !shot)
                {
                    // Hands come up in front first, elbows bent, and only stretch out once the ball is about to be in reach.
                    // Both go for a close ball. The further out it is, the more the second hand stays in front of the chest.
                    After(p, out _, out _, out _, out _, out float far);
                    // Aimed slightly ahead of a moving ball, since hands take a moment to get there.
                    Vector3 aim = has ? ball.Pos : ball.Pos + (ball.Vel - M.Flat(p.Vel)) * 0.05f, off = aim - o[sh], line = M.Norm(off, fwd);
                    float near = has ? 0 : MathF.Min(off.Length(), (off + (ball.Vel - M.Flat(p.Vel)) * 0.1f).Length());
                    float arrive = 1 - M.Smooth((near - arm - 0.1f) / 0.55f), wide = M.Smooth((far - 0.3f) / 0.5f), share = s == p.GrabSide ? 1 : 1 - wide;
                    // For a high ball they wait by the chin, not overhead.
                    Vector3 set = o[sh] + M.Norm(line - up * MathF.Max(0, line.Y) * 0.75f + fwd * 0.6f, fwd) * arm * 0.52f - up * arm * 0.12f - right * s * 0.04f;
                    // Beside the ball rather than straight behind it, so the wrist stays in line with the arm.
                    Vector3 round = right * s * (1 - 0.3f * wide) + up * 0.7f * wide;
                    round = M.Norm(round - line * Vector3.Dot(round, line), up);
                    Vector3 to = Vector3.Lerp(set, aim + Vector3.Normalize(round - line * 0.45f) * (Court.BallR + 0.025f), arrive * share);
                    t = Vector3.Lerp(t, to, M.Smooth(p.Grab * 1.4f) * (has ? 1 : Facing(p)));
                }
                o[ha] = t;
                Vector3 hint = -up * 0.7f - fwd * 0.5f + right * s * 0.25f;
                // The shooting elbow swings from behind the pocket to under the ball, in line with the rim. The other points out.
                if (shot) hint = Vector3.Lerp(hint, strong ? fwd - up * 0.55f + right * s * 0.1f : fwd * 0.35f - up * 0.6f + right * s * 0.8f, strong ? M.Smooth((t.Y - o[sh].Y + 0.3f) * 2) : 1);
                o[el] = Bend(o[sh], ref o[ha], arm * 0.48f, arm * 0.52f, hint);
            }
        }

        /// <summary>Two-bone reach. Pulls the end in if it is too far away and returns the middle joint.</summary>
        internal static Vector3 Bend(Vector3 root, ref Vector3 end, float a, float b, Vector3 hint)
        {
            Vector3 d = end - root;
            float l = d.Length();
            Vector3 n = l > 1e-4f ? d / l : -Vector3.UnitY;
            float max = (a + b) * 0.999f, min = MathF.Abs(a - b) + 0.05f;
            if (l > max || l < min) { l = M.Clamp(l, min, max); end = root + n * l; }
            float x = (a * a - b * b + l * l) / (2 * l), h = MathF.Sqrt(MathF.Max(0, a * a - x * x));
            Vector3 side = M.Norm(hint - n * Vector3.Dot(hint, n), Vector3.UnitZ);
            return root + n * x + side * h;
        }
    }

    /// <summary>
    /// Active ragdoll. Sixteen linked points are pulled toward the animated pose by muscle strength, which drops
    /// on contact and goes slack in a fall. It only affects how a player looks, never the result of a play.
    /// </summary>
    public sealed class Ragdoll
    {
        public readonly Vector3[] Pos = new Vector3[J.Count];
        readonly Vector3[] prev = new Vector3[J.Count], target = new Vector3[J.Count];
        static readonly int[,] Links =
        {
            { J.Pelvis, J.Chest }, { J.Chest, J.Neck }, { J.Neck, J.Head }, { J.Pelvis, J.Neck }, { J.Chest, J.Head },
            { J.Chest, J.ShL }, { J.Chest, J.ShR }, { J.ShL, J.ShR }, { J.Neck, J.ShL }, { J.Neck, J.ShR }, { J.Pelvis, J.ShL }, { J.Pelvis, J.ShR },
            { J.Pelvis, J.HipL }, { J.Pelvis, J.HipR }, { J.HipL, J.HipR }, { J.Chest, J.HipL }, { J.Chest, J.HipR },
            { J.ShL, J.ElL }, { J.ElL, J.HaL }, { J.ShR, J.ElR }, { J.ElR, J.HaR },
            { J.HipL, J.KnL }, { J.KnL, J.FtL }, { J.HipR, J.KnR }, { J.KnR, J.FtR }
        };
        static readonly float[] Radius = { 0.13f, 0.15f, 0.09f, 0.13f, 0.09f, 0.09f, 0.05f, 0.05f, 0.05f, 0.05f, 0.1f, 0.1f, 0.07f, 0.07f, 0.06f, 0.06f };
        readonly float[] len = new float[25];
        bool started;
        int seen;
        float muscle = 1, still, sunk;

        bool turned;
        readonly Vector3[] hands = new Vector3[2];

        readonly Vector3[] drift = new Vector3[2];
        float loose;

        /// <summary>
        /// Hands travel to and from a jump shot or a loose ball instead of jumping there. hands is where each was last tick, from the
        /// shoulder and as the player faces, and drift is how fast it was going. Going after a ball they speed up and slow down like a
        /// weight on a spring, so an arm never snaps straight or changes its mind in one frame.
        /// </summary>
        void Ease(Player p, float dt)
        {
            bool finish = p.Act == Act.Layup || p.Act == Act.Dunk;
            float most = p.Act == Act.Dunk ? 0.24f : finish ? 0.14f : 0.095f;
            loose = p.Grab > 0 || p.HandsUp || p.Act == Act.Jump && !p.Released ? 1 : MathF.Max(0, loose - dt * 4);
            bool shot = started && (Body.Grip(p) != 0 || p.Act == Act.Free || finish || p.Act == Act.Dribble || p.Act == Act.Hang || p.Act == Act.Jump || loose > 0), spring = loose > 0 && Body.Grip(p) == 0;
            Quaternion q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Facing + p.Spin), back = Quaternion.Conjugate(q);
            for (int s = 0; s < 2; s++)
            {
                Vector3 sh = target[J.ShL + s], at = Vector3.Transform(target[J.HaL + s] - sh, back), d = at - hands[s], was = hands[s];
                bool held = shot && d.Length() > most;
                if (shot && spring)
                {
                    // Critically damped: quick, with no wobble. Stiffer as it eases out, so it hands back to the normal pose.
                    float w = M.Lerp(60, Pull, loose), e = MathF.Exp(-w * dt);
                    Vector3 off = was - at, k = (drift[s] + off * w) * dt;
                    Vector3 go = at + (off + k) * e - was;
                    drift[s] = (drift[s] - k * w) * e;
                    // However far there is to go, no faster than a real hand.
                    float step = go.Length();
                    if (step > Quickest * dt) { go *= Quickest * dt / step; drift[s] = go / dt; }
                    at = was + go;
                    held = true;
                }
                else if (held) at = was + d / d.Length() * most;
                if (held)
                {
                    Vector3 end = sh + Vector3.Transform(at, q), mid = (sh + target[J.HaL + s]) * 0.5f;
                    target[J.ElL + s] = Body.Bend(sh, ref end, p.Arm * 0.48f, p.Arm * 0.52f, target[J.ElL + s] - mid);
                    target[J.HaL + s] = end;
                    at = Vector3.Transform(end - sh, back);
                }
                if (!spring) drift[s] = started ? (at - was) / dt : Vector3.Zero;
                hands[s] = at;
            }
        }
        const float Pull = 42, Quickest = 12;

        // What is left of the last pose after the player starts doing something else, and how fast it is going.
        readonly Vector3[] left = new Vector3[J.Count], leftV = new Vector3[J.Count];
        Act act;
        bool air;

        /// <summary>
        /// One action flows into the next. When a player starts something new, the distance between where the body is and where the new
        /// pose wants it is kept, and dies away like a weight on a spring. So a dunk starts from the stride they were in, not from a fresh pose.
        /// </summary>
        void Carry(Player p, float dt)
        {
            if (!started) { act = p.Act; air = p.Airborne; return; }
            Quaternion q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Facing + p.Spin), back = Quaternion.Conjugate(q);
            // A shot and a rebound already blend from standing, and the meter must not lag.
            bool fresh = p.Act != act && !(p.Act == Act.Jump && !p.Released) && p.Act != Act.Gather || p.Airborne != air && p.Act != Act.Gather;
            act = p.Act; air = p.Airborne;
            Vector3 moved = M.Flat(p.Vel) * dt;
            float w = p.Act == Act.Down || p.Act == Act.Stagger ? 26 : 17, e = MathF.Exp(-w * dt);
            for (int i = 0; i < J.Count; i++)
            {
                if (i >= J.ElL && i <= J.HaR || i == J.KnL || i == J.KnR) continue;
                if (fresh)
                {
                    left[i] = Vector3.Transform(Pos[i] + moved - target[i], back);
                    float l = left[i].Length();
                    if (l > 0.6f) left[i] *= 0.6f / l;
                    leftV[i] = default;
                }
                Vector3 k = (leftV[i] + left[i] * w) * dt;
                left[i] = (left[i] + k) * e;
                leftV[i] = (leftV[i] - k * w) * e;
                target[i] += Vector3.Transform(left[i], q);
            }
            for (int s = 0; s < 2; s++)
            {
                float H = p.Build.Height;
                target[J.FtL + s].Y = MathF.Max(target[J.FtL + s].Y, 0.07f);
                Vector3 knee = target[J.KnL + s] - (target[J.HipL + s] - Vector3.Transform(left[J.HipL + s], q) + target[J.FtL + s] - Vector3.Transform(left[J.FtL + s], q)) * 0.5f;
                target[J.KnL + s] = Body.Bend(target[J.HipL + s], ref target[J.FtL + s], H * 0.25f, H * 0.25f, knee + p.Forward * 0.02f);
                Vector3 sh = target[J.ShL + s], elbow = target[J.ElL + s] - (sh - Vector3.Transform(left[J.ShL + s], q) + target[J.HaL + s]) * 0.5f;
                target[J.ElL + s] = Body.Bend(sh, ref target[J.HaL + s], p.Arm * 0.48f, p.Arm * 0.52f, elbow);
            }
        }

        // Limbs that must not pass through each other while the body is loose, each a pair of joints, and how thick they are.
        static readonly int[,] Parts = { { J.HipL, J.KnL }, { J.KnL, J.FtL }, { J.HipR, J.KnR }, { J.KnR, J.FtR }, { J.ElL, J.HaL }, { J.ElR, J.HaR }, { J.Pelvis, J.Neck } };
        static readonly float[] Thick = { 0.082f, 0.062f, 0.082f, 0.062f, 0.045f, 0.045f, 0.13f };
        static readonly int[,] Meet = { { 0, 2 }, { 0, 3 }, { 1, 2 }, { 1, 3 }, { 4, 6 }, { 5, 6 }, { 1, 6 }, { 3, 6 }, { 4, 0 }, { 4, 1 }, { 5, 2 }, { 5, 3 }, { 4, 5 } };

        void Apart(float size)
        {
            for (int m = 0; m < Meet.GetLength(0); m++)
            {
                int a = Meet[m, 0], b = Meet[m, 1], a0 = Parts[a, 0], a1 = Parts[a, 1], b0 = Parts[b, 0], b1 = Parts[b, 1];
                Nearest(Pos[a0], Pos[a1], Pos[b0], Pos[b1], out float s, out float t);
                Vector3 d = Vector3.Lerp(Pos[b0], Pos[b1], t) - Vector3.Lerp(Pos[a0], Pos[a1], s);
                float l = d.Length(), r = (Thick[a] + Thick[b]) * size;
                // Thighs meet at the hips, so only the far ends are kept apart.
                if (a == 0 && b == 2) r *= M.Clamp01(MathF.Max(s, t) * 1.3f);
                if (l >= r || l < 1e-4f) continue;
                d *= (r - l) / l * 0.5f;
                Pos[a0] -= d * (1 - s); Pos[a1] -= d * s; Pos[b0] += d * (1 - t); Pos[b1] += d * t;
            }
        }

        /// <summary>The closest points of two segments, each as a share of its length.</summary>
        internal static void Nearest(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, out float s, out float t)
        {
            Vector3 u = a1 - a0, v = b1 - b0, w = a0 - b0;
            float a = Vector3.Dot(u, u), b = Vector3.Dot(u, v), c = Vector3.Dot(v, v), d = Vector3.Dot(u, w), e = Vector3.Dot(v, w), q = a * c - b * b;
            s = q > 1e-6f ? M.Clamp01((b * e - c * d) / q) : 0.5f;
            t = M.Clamp01((b * s + e) / MathF.Max(c, 1e-6f));
            s = M.Clamp01((b * t - d) / MathF.Max(a, 1e-6f));
        }

        // In a dribble move, how far each foot is held from where the pose wants it, and whether it is on the floor.
        readonly Vector3[] slip = new Vector3[2], step = new Vector3[2];
        readonly bool[] down = new bool[2], swing = new bool[2];
        readonly float[] high = new float[2], rest = new float[2];
        int since = 99;   // ticks since the last dribble move

        /// <summary>A planted foot stays where it landed while the body goes past it. Left too far behind, it steps through instead of dragging.</summary>
        void Steady(Player p)
        {
            since = p.Act == Act.Dribble ? 0 : since + 1;
            for (int s = 0; s < 2; s++)
            {
                Vector3 at = target[J.FtL + s];
                if (!started || p.Act != Act.Dribble || p.Airborne)
                {
                    slip[s] *= 0.74f;
                    if (slip[s].LengthSquared() < 1e-5f) slip[s] = default;
                    // On the way back into the stride it is off the floor.
                    else if (p.OnFeet && !p.Airborne) at.Y = MathF.Max(at.Y, p.Pos.Y + 0.07f + M.Clamp(slip[s].Length() * 0.5f - 0.03f, 0, 0.12f));
                    down[s] = swing[s] = false;
                }
                else if (swing[s])
                {
                    // Comes down a little ahead of where the pose has it, so the body has something to go past.
                    Vector3 lead = M.Flat(p.Vel) * 0.045f, left = slip[s] - lead;
                    slip[s] = lead + left * 0.77f;
                    at.Y = MathF.Max(at.Y, p.Pos.Y + 0.07f + MathF.Min(0.14f, left.Length() * 0.5f));
                    down[s] = false;
                    if (left.Length() < 0.06f) swing[s] = false;
                }
                else
                {
                    bool now = at.Y - p.Pos.Y < 0.085f;
                    if (now && down[s]) slip[s] = M.Flat(step[s] - at);
                    else if (!now) slip[s] *= 0.8f;
                    down[s] = now;
                    float l = slip[s].Length(), most = 0.3f * p.Build.Height;
                    if (l > most) { slip[s] *= most / l; swing[s] = true; }
                    // One foot never goes across in front of the other.
                    Vector3 side = M.Right(p.Facing + p.Spin) * (s == 0 ? -1 : 1);
                    float over = 0.045f * p.Build.Height - Vector3.Dot(at + slip[s] - p.Pos, side);
                    if (over > 0) { if (now && over > 0.03f) swing[s] = true; else slip[s] += side * over; }
                }
                // A foot on the move is picked up, however low the pose has it.
                float quick = started && since < 24 && p.OnFeet && !p.Airborne ? M.Clamp((M.FlatDist(at + slip[s], step[s]) - 0.05f) * 1.4f, 0, 0.09f) : 0;
                high[s] += (quick - high[s]) * 0.6f;
                if (high[s] > 0.004f) at.Y = MathF.Max(at.Y, p.Pos.Y + 0.07f + high[s]);
                // One that has stopped just off the floor after a move settles on it.
                float soft = started && since > 0 && since < 24 && p.OnFeet && !p.Airborne && at.Y - p.Pos.Y < 0.14f && M.FlatDist(at + slip[s], step[s]) < 0.05f ? 1 : 0;
                rest[s] += (soft - rest[s]) * 0.4f;
                if (rest[s] > 0.01f) at.Y = M.Lerp(at.Y, MathF.Min(at.Y, p.Pos.Y + 0.07f), rest[s]);
                if (slip[s] != default || high[s] > 0.004f || rest[s] > 0.01f)
                {
                    target[J.FtL + s] = at + slip[s];
                    float H = p.Build.Height;
                    Vector3 mid = (target[J.HipL + s] + at) * 0.5f;
                    target[J.KnL + s] = Body.Bend(target[J.HipL + s], ref target[J.FtL + s], H * 0.25f, H * 0.25f, target[J.KnL + s] - mid + p.Forward * 0.02f);
                }
                step[s] = target[J.FtL + s];
            }
        }

        /// <summary>Nobody has a ball inside them: legs, chest and head give way to it.</summary>
        void Dodge(Player p, Ball ball)
        {
            float H = p.Build.Height, size = H / 1.95f, stout = MathF.Sqrt(MathF.Max(1, p.Build.Weight / (H * H) / 24));
            Vector3 b = ball.Pos;
            if (p.Beside) Skirt(p, H);
            if (p.Act != Act.Dunk) Array.Clear(give, 0, give.Length);
            if ((b - target[J.Pelvis]).Length() > H * 0.75f) return;
            if (p.Act == Act.Dunk) Reach(p, target, b, false);
            else Yield(p, target, b, Court.BallR, size, stout);
            for (int n = 0; n < 2; n++)
            {
                Vector3 d = Gap(b, target[J.Pelvis], target[J.Neck], out float u);
                float l = d.Length(), r = Court.BallR + 0.155f * size * stout;
                if (l < r && l > 1e-4f) Bow(-d / l * (r - l) / MathF.Max(0.4f, u));
                d = Gap(b, target[J.Neck], target[J.Head] + (target[J.Head] - target[J.Neck]) * 0.5f, out u);
                l = d.Length(); r = Court.BallR + 0.11f * size;
                if (l < r && l > 1e-4f) Bow(-d / l * (r - l));
            }
        }

        // How far each knee and foot has given way to the arms so far.
        readonly Vector3[] give = new Vector3[4];

        /// <summary>
        /// Going up for a dunk the hands are round the ball and low, so the legs give way to them and to the forearms as well.
        /// They do it over a few frames: a leg never jumps because an arm happened to be next to it. At the end it is only a small correction.
        /// </summary>
        void Reach(Player p, Vector3[] at, Vector3 ball, bool last)
        {
            float H = p.Build.Height, size = H / 1.95f, stout = MathF.Sqrt(MathF.Max(1, p.Build.Weight / (H * H) / 24));
            if (!last) Yield(p, at, ball, Court.BallR, size, stout);
            Vector3 k0 = at[J.KnL], k1 = at[J.KnR], f0 = at[J.FtL], f1 = at[J.FtR];
            Yield(p, at, ball, Court.BallR + 0.035f * size, size, stout);
            // A knee on its way up stays under the forearms. Later on the arm goes under the leg on purpose.
            if (p.Share < 0.38f)
                for (int s = 0; s < 2; s++)
                    for (int h = 0; h < 2; h++)
                    {
                        Vector3 knee = at[J.KnL + s], d = Gap(new Vector3(knee.X, 0, knee.Z), M.Flat(at[J.HaL + h]), M.Flat(at[J.ElL + h]), out float u);
                        float over = knee.Y - (M.Lerp(at[J.HaL + h].Y + 0.1f * size, at[J.ElL + h].Y, u) - 0.15f * size), near = 1 - M.Smooth((d.Length() / size - 0.12f) / 0.12f);
                        if (over * near <= 0) continue;
                        Vector3 foot = at[J.FtL + s];
                        knee.Y -= over * near;
                        foot.Y = MathF.Max(MathF.Min(foot.Y, p.Pos.Y + 0.07f), foot.Y - over * near);
                        at[J.FtL + s] = foot;
                        at[J.KnL + s] = Body.Bend(at[J.HipL + s], ref at[J.FtL + s], H * 0.25f, H * 0.25f, (knee - (at[J.HipL + s] + foot) * 0.5f) * 4);
                    }
            for (int n = 0; n < 2; n++)
                for (int h = 0; h < 2; h++)
                {
                    // Once for the wrist, a hand's length back along the arm and above, and once for the palm.
                    Vector3 hand = at[J.HaL + h], arm = at[J.ElL + h] - hand, wrist = hand + (M.Norm(arm, Vector3.UnitY) * 0.1f + new Vector3(0, 0.06f, 0)) * size;
                    Yield(p, at, wrist, 0.085f * size, size, stout);
                    Yield(p, at, hand, 0.085f * size, size, stout);
                }
            float ease = M.Smooth(p.Share / 0.08f), most = (last ? 0.06f : GameSim.Fancy(p.Dunk) ? 0.055f : 0.13f) * size;
            for (int s = 0; s < 2; s++)
            {
                Vector3 knee = s == 0 ? k0 : k1, foot = s == 0 ? f0 : f1, dk = (at[J.KnL + s] - knee) * ease, df = (at[J.FtL + s] - foot) * ease;
                if (last) { dk = Within(dk, most); df = Within(df, most); }
                else { dk = give[s] += Within(dk - give[s], most); df = give[s + 2] += Within(df - give[s + 2], most); }
                at[J.FtL + s] = foot + df;
                at[J.KnL + s] = Body.Bend(at[J.HipL + s], ref at[J.FtL + s], H * 0.25f, H * 0.25f, (knee + dk - (at[J.HipL + s] + foot + df) * 0.5f) * 4);
            }
        }

        static Vector3 Within(Vector3 v, float most) { float l = v.Length(); return l > most ? v * (most / l) : v; }

        /// <summary>The legs move off something round, at b and this thick.</summary>
        void Yield(Player p, Vector3[] at, Vector3 b, float thick, float size, float stout)
        {
            float H = p.Build.Height;
            for (int s = 0; s < 2; s++)
                for (int n = 0; n < 4; n++)
                {
                    int hip = J.HipL + s, kn = J.KnL + s, ft = J.FtL + s;
                    Vector3 foot = at[ft], knee = at[kn], d = Gap(b, at[hip], knee, out float u);
                    bool moved = false;
                    float l = d.Length(), r = thick + M.Lerp(0.125f, 0.09f, u) * size * stout;
                    if (l < r && l > 1e-4f)
                    {
                        // The thigh swings off it, and the foot comes some of the way.
                        Vector3 go = d / l * ((r - l) / MathF.Max(0.35f, u));
                        knee -= go; foot -= M.Flat(go) * 0.6f;
                        moved = true;
                    }
                    d = Gap(b, knee, foot, out u); l = d.Length(); r = thick + 0.07f * size;
                    if (l < r && l > 1e-4f) { Vector3 go = M.Flat(d) / l * (r - l); knee -= go * (1 - u * 0.6f) * 1.2f; foot -= go * u; moved = true; }
                    // The toes stick out in front of the ankle.
                    d = Gap(b, foot, foot + p.Forward * 0.1f * size, out u); l = d.Length(); r = thick + 0.055f * size;
                    if (l < r && l > 1e-4f) { foot -= M.Flat(d) / l * (r - l); moved = true; }
                    if (!moved) break;
                    at[ft] = foot;
                    at[kn] = Body.Bend(at[hip], ref at[ft], H * 0.25f, H * 0.25f, (knee - (at[hip] + foot) * 0.5f) * 4);
                }
        }

        /// <summary>The rim and the board are solid: hands and arms land on them, bend round them and slide off.</summary>
        void Iron(Player p)
        {
            bool end = p.Pos.Z > Court.Length / 2;
            Vector3 rim = end ? new Vector3(0, Court.RimY, Court.Length) : Court.Rim;
            float back = end ? -1 : 1, size = p.Build.Height / 1.95f;
            if (M.FlatDist(p.Pos, rim) > 2) return;
            for (int s = 0; s < 2; s++)
            {
                Vector3 sh = target[J.ShL + s], el = target[J.ElL + s], hand = target[J.HaL + s], was = hand, lift = el;
                if (hand.Y < Court.BoardBottom - 0.3f) continue;
                for (int n = 0; n < 6; n++)
                {
                    // The deepest spot on the forearm and palm.
                    Vector3 tip = hand + M.Norm(hand - el, Vector3.UnitY) * 0.08f * size, push = default;
                    float deep = 0, at = 0;
                    for (int k = 0; k <= 10; k++)
                    {
                        Vector3 q = Vector3.Lerp(el, tip, k / 10f), d = q - rim, near = M.Norm(M.Flat(d), Vector3.UnitZ * back) * Court.RimR, off = d - near;
                        float l = off.Length(), r = Court.RimTube + M.Lerp(0.05f, 0.035f, k / 10f) * size;
                        if (r - l > deep && l > 1e-4f) { deep = r - l; push = off / l * deep; at = k / 10f; }
                    }
                    if (deep > 0) { hand += push * MathF.Min(1, 0.4f + at); lift += push * (1 - at); }
                    // Past the front of the board an arm stays in front of it while the shoulder is, and drops under it after.
                    float z = (hand.Z - rim.Z) * back, mine = (sh.Z - rim.Z) * back;
                    if (MathF.Abs(hand.X - rim.X) < Court.BoardHalfW + 0.04f && hand.Y > Court.BoardBottom - 0.05f && hand.Y < Court.BoardTop && z < Court.BoardZ + 0.07f)
                        if (mine > Court.BoardZ) hand.Z = rim.Z + (Court.BoardZ + 0.07f) * back; else hand.Y = Court.BoardBottom - 0.05f;
                    if (hand == was && lift == el) break;
                    el = Body.Bend(sh, ref hand, p.Arm * 0.48f, p.Arm * 0.52f, lift - (sh + was) * 0.5f);
                    lift = el;
                }
                target[J.HaL + s] = hand; target[J.ElL + s] = el;
            }
        }

        /// <summary>Hands and feet stay on this side of the fence, and off the pole behind the basket.</summary>
        void Fend(Player p)
        {
            bool far = p.Pos.Z > Court.Length / 2;
            float back = far ? Court.Length + 3 : Court.FenceBackZ, H = p.Build.Height;
            Vector3 pole = new Vector3(0, 0, far ? Court.Length + 1.95f : -1.95f), own = M.Norm(M.Flat(p.Pos) - pole, Vector3.UnitZ);
            bool fence = MathF.Abs(p.Pos.X) > Court.FenceX - 1.5f || MathF.Abs(p.Pos.Z - back) < 1.5f, post = M.FlatDist(p.Pos, pole) < 1.6f;
            if (!fence && !post) return;
            Vector3 Keep(Vector3 at)
            {
                if (post && at.Y < 2.1f)
                {
                    // Straight back toward the side the body is on.
                    Vector3 d = M.Flat(at) - pole;
                    float along = Vector3.Dot(d, own), wide = (d - own * along).Length(), r = 0.29f;
                    if (wide < r) at += own * MathF.Max(0, MathF.Sqrt(r * r - wide * wide) - along);
                }
                at.X = M.Clamp(at.X, 0.12f - Court.FenceX, Court.FenceX - 0.12f);
                at.Z = far ? MathF.Min(at.Z, back - 0.12f) : MathF.Max(at.Z, back + 0.12f);
                return at;
            }
            for (int s = 0; s < 2; s++)
            {
                Vector3 sh = target[J.ShL + s], hand = target[J.HaL + s], to = Keep(hand), hip = target[J.HipL + s], foot = target[J.FtL + s], on = Keep(foot);
                if (to != hand) { Vector3 bend = target[J.ElL + s] - (sh + hand) * 0.5f; target[J.ElL + s] = Body.Bend(sh, ref to, p.Arm * 0.48f, p.Arm * 0.52f, bend); target[J.HaL + s] = to; }
                target[J.ElL + s] = Keep(Keep(target[J.ElL + s]));
                if (on != foot) { Vector3 bend = target[J.KnL + s] - (hip + foot) * 0.5f; target[J.KnL + s] = Body.Bend(hip, ref on, H * 0.25f, H * 0.25f, bend + p.Forward * 0.02f); target[J.FtL + s] = on; }
            }
        }

        /// <summary>Legs stay on their own side of somebody lying on the floor.</summary>
        void Skirt(Player p, float H)
        {
            Vector3 Off(Vector3 at)
            {
                if (at.Y > 0.62f) return default;
                M.SegDist(at, p.FloorHead, p.FloorFeet, out float u);
                Vector3 mid = Vector3.Lerp(p.FloorHead, p.FloorFeet, u), d = M.Flat(at - mid), own = M.Norm(M.Flat(p.Pos - mid), p.Forward);
                // Measured toward the side the player is on, so a step that would land across the body comes back.
                float l = Vector3.Dot(d, own) >= 0 ? d.Length() : -d.Length();
                return l >= 0.3f ? default : own * (0.3f - l);
            }
            if (p.Act == Act.Down || p.Act == Act.GetUp)
            {
                for (int s = 0; s < 2; s++)
                {
                    Vector3 sh = target[J.ShL + s], hand = target[J.HaL + s], d = M.Flat(hand - p.FloorHead);
                    if (d.Length() > 0.5f) continue;
                    // Drawn in toward the body until there is room.
                    hand = Vector3.Lerp(M.Flat(Vector3.Lerp(sh, target[J.Pelvis], 0.5f)) + Vector3.UnitY * (target[J.Chest].Y + 0.12f), hand, M.Smooth((d.Length() - 0.2f) / 0.3f));
                    target[J.ElL + s] = Body.Bend(sh, ref hand, p.Arm * 0.48f, p.Arm * 0.52f, Vector3.UnitY + (target[J.ElL + s] - sh) * 0.3f);
                    target[J.HaL + s] = hand;
                }
                return;
            }
            for (int s = 0; s < 2; s++)
            {
                Vector3 foot = Off(target[J.FtL + s]), knee = Off(target[J.KnL + s]);
                if (foot == default && knee == default) continue;
                Vector3 hip = target[J.HipL + s], k = target[J.KnL + s] + knee;
                target[J.FtL + s] += foot;
                target[J.KnL + s] = Body.Bend(hip, ref target[J.FtL + s], H * 0.25f, H * 0.25f, (k - (hip + target[J.FtL + s]) * 0.5f) * 4);
            }
        }

        /// <summary>The upper body leans this way, from the hips.</summary>
        void Bow(Vector3 by)
        {
            target[J.Chest] += by * 0.6f;
            for (int i = J.Neck; i <= J.ShR; i++) target[i] += by;
            for (int i = J.ElL; i <= J.ElR; i++) target[i] += by * 0.5f;
        }

        static Vector3 Gap(Vector3 p, Vector3 a, Vector3 b, out float u)
        {
            Vector3 ab = b - a;
            u = M.Clamp01(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f));
            return p - a - ab * u;
        }

        /// <summary>Pass GameSim.Turned, so the body comes along when the simulation swaps ends.</summary>
        public void Step(Player p, Ball ball, float time, float dt, bool turn = false)
        {
            if (turn != turned)
            {
                turned = turn;
                for (int i = 0; i < J.Count; i++) { Pos[i] = Court.Turn(Pos[i]); prev[i] = Court.Turn(prev[i]); }
            }
            // Nobody drops out of standing tall, or back into it, in one frame.
            float calm = Body.Still(p);
            still = started ? still + M.Clamp(calm - still, -7 * dt, 5 * dt) : calm;
            // They come up out of a stance over a moment too.
            sunk = p.Stance ? 0.62f : p.Post ? 0.5f : MathF.Max(0, sunk - 4 * dt);
            Body.Solve(p, ball, time, target, still, sunk);
            Carry(p, dt);
            Steady(p);
            Ease(p, dt);
            Dodge(p, ball);
            Fend(p);
            Iron(p);
            if (!started)
            {
                started = true;
                for (int i = 0; i < J.Count; i++) Pos[i] = prev[i] = target[i];
                seen = p.ImpactSeq;
            }
            for (int i = 0; i < len.Length; i++) len[i] = (target[Links[i, 0]] - target[Links[i, 1]]).Length();

            // Loose enough for the hit to show, and firm enough that legs never tangle.
            float want = p.Act == Act.Down ? M.Lerp(0.42f, 0.62f, p.T / 0.5f) : p.Act == Act.Stagger ? 0.55f : p.Act == Act.GetUp ? 0.7f : 1;
            muscle = want < muscle ? want : MathF.Min(want, muscle + dt * 2.5f);
            Vector3 kick = Vector3.Zero;
            if (p.ImpactSeq != seen) { seen = p.ImpactSeq; kick = p.Impact * dt * (p.Act == Act.Down ? 0.45f : 1); }

            for (int i = 0; i < J.Count; i++)
            {
                Vector3 v = (Pos[i] - prev[i]) * 0.9f;
                // Hits land hardest up top, so bodies fold over instead of sliding.
                if (kick != Vector3.Zero) v += kick * (i <= J.HaR && i != J.Pelvis ? 1.1f : i >= J.KnL ? 0.1f : 0.55f);
                prev[i] = Pos[i];
                Pos[i] += v - new Vector3(0, M.G * dt * dt * (1 - muscle), 0);
                Pos[i] = Vector3.Lerp(Pos[i], target[i], muscle * muscle * 0.85f);
            }
            // The body stays with its gameplay position while it is loose.
            if (muscle < 1)
            {
                Vector3 pull = M.Flat(p.Pos - Pos[J.Pelvis]) * 0.06f;
                for (int i = 0; i < J.Count; i++) { Pos[i] += pull; prev[i] += pull * 0.8f; }
            }
            Vector3 pole = new Vector3(0, 0, p.Pos.Z > Court.Length / 2 ? Court.Length + 1.95f : -1.95f);
            bool post = M.FlatDist(p.Pos, pole) < 2.2f;
            for (int it = 0; it < 6; it++)
            {
                for (int i = 0; i < len.Length; i++)
                {
                    int a = Links[i, 0], b = Links[i, 1];
                    Vector3 d = Pos[b] - Pos[a];
                    float l = d.Length();
                    if (l < 1e-5f) continue;
                    d *= 0.5f * (l - len[i]) / l;
                    Pos[a] += d; Pos[b] -= d;
                }
                // Nothing ends up inside the pole behind the basket, standing or falling.
                if (post)
                    for (int i = 0; i < J.Count; i++)
                    {
                        Vector3 d = M.Flat(Pos[i]) - pole;
                        float l = d.Length(), r = i == J.Head || i == J.Neck ? 0.3f : 0.24f;
                        if (Pos[i].Y > 2.2f || l >= r) continue;
                        Pos[i] += (l > 1e-3f ? d / l : Vector3.UnitZ) * (r - l);
                    }
                if (muscle < 0.95f) Apart(p.Build.Height / 1.95f);
                for (int i = 0; i < J.Count; i++)
                {
                    if (Pos[i].Y >= Radius[i]) continue;
                    Pos[i].Y = Radius[i];
                    prev[i] = Vector3.Lerp(prev[i], Pos[i], 0.35f);
                }
            }
            // The body trails its pose a little, so once more where it really is.
            if (p.Act == Act.Dunk && muscle >= 1) Reach(p, Pos, ball.Pos, true);
        }
    }
}
