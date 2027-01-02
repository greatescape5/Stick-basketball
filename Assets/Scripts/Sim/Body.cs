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
        public static bool IsDribbling(Player p, bool live) => live && (p.Act == Act.Free || p.Act == Act.Dribble);

        /// <summary>How high the middle of the ball comes up on a dribble.</summary>
        static float DribbleTop(Player p) => p.Build.Height * (p.Act == Act.Dribble ? 0.36f : p.Post ? 0.4f : 0.5f);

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

        public static Vector3 BallPoint(Player p, bool dribbling)
        {
            float H = p.Build.Height, f = 0.3f, r = 0, y = H * 0.6f;
            if (dribbling)
            {
                bool move = p.Act == Act.Dribble;
                float top = DribbleTop(p), ph = p.DribblePhase % 1f;
                float u = ph < 0.5f ? 1 - 4 * ph * ph : 1 - 4 * (1 - ph) * (1 - ph);
                y = Court.BallR + (top - Court.BallR) * u;
                f = 0.3f + M.Clamp01(p.Speed / 7f) * 0.25f;
                r = p.Hand * 0.34f;
                if (move && p.Move != DribbleMove.Hesi && p.Move != DribbleMove.StepBack)
                {
                    float k = M.Smooth(p.T / p.Dur);
                    r *= 2 * k - 1;
                    if (p.Move == DribbleMove.BehindBack) f = M.Lerp(f, -0.34f, MathF.Sin(k * MathF.PI));
                }
            }
            else if (p.Act == Act.Gather)
            {
                ShotPath(p, p.T / p.MeterDur, out f, out r, out y);
            }
            // A fake shows the ball on its way up, then brings it back to the pocket.
            else if (p.Act == Act.PumpFake) ShotPath(p, 0.28f + 0.17f * MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI), out f, out r, out y);
            else if (p.Act == Act.Layup)
            {
                float k = M.Smooth(p.T / p.Dur / 0.84f);
                y = M.Lerp(H * 0.55f, p.StandReach * 0.98f, k);
                f = M.Lerp(0.3f, 0.36f, k);
                r = p.Hand * 0.24f * k + (p.Euro ? p.MoveSide * 0.4f * MathF.Sin(k * MathF.PI) : 0);
            }
            else if (p.Act == Act.Dunk)
            {
                float s = M.Clamp01(p.T / p.Dur), k = M.Smooth(s), sh = H * 0.82f;
                float endY = Court.RimY + 0.1f - p.JumpH, endF = 0.5f;
                y = M.Lerp(H * 0.55f, endY, k); f = M.Lerp(0.3f, endF, k);
                float mid = MathF.Sin(s * MathF.PI);
                switch (p.Dunk)
                {
                    case DunkStyle.TwoHand: f -= 0.35f * mid; break;
                    case DunkStyle.Tomahawk: r = 0.25f * mid; f -= 0.75f * mid; y += 0.15f * mid; break;
                    case DunkStyle.Windmill:
                    {
                        float w = M.Clamp01((s - 0.2f) / 0.7f), a = MathF.PI * (0.6f + 2f * w), out_ = MathF.Sin(w * MathF.PI);
                        y = M.Lerp(y, sh + p.Arm * 0.95f * MathF.Cos(a), out_); f = M.Lerp(f, -p.Arm * 0.95f * MathF.Sin(a), out_); r = 0.32f * out_;
                        break;
                    }
                    case DunkStyle.BetweenLegs:
                    {
                        float w = MathF.Sin(M.Clamp01((s - 0.25f) / 0.6f) * MathF.PI);
                        y = M.Lerp(y, H * 0.36f, w); f = M.Lerp(f, 0.05f, w); r = 0.3f * MathF.Sin(M.Clamp01((s - 0.25f) / 0.6f) * 2 * MathF.PI);
                        break;
                    }
                    default: f -= 0.3f * mid; r = 0.2f * mid; break;
                }
            }
            return p.Pos + p.Forward * f + p.RightDir * r + new Vector3(0, y, 0);
        }

        /// <summary>1 when standing around, 0 when moving or doing anything else.</summary>
        public static float Still(Player p) =>
            p.Act == Act.Free && !p.Airborne && !p.HandsUp && !p.Stance && !p.Post ? 1 - M.Smooth((p.Speed - 0.2f) / 2) : 0;

        /// <summary>Fill joints with the target pose for this tick. A caller that eases over time passes how upright they stand, from Still, and how low a stance has left them.</summary>
        public static void Solve(Player p, Ball ball, float time, Vector3[] o, float still = -1, float sunk = 0)
        {
            float H = p.Build.Height, yaw = p.Facing + p.Spin;
            Vector3 fwd = M.Dir(yaw), right = M.Right(yaw), up = Vector3.UnitY;
            bool has = ball.State == BallState.Held && ball.Holder == p.Id;
            bool air = p.Airborne;
            Vector3 vel = M.Flat(p.Vel);
            float speed = air ? 0 : vel.Length();
            Vector3 vdir = M.Norm(vel, fwd);

            // Crouch: 0 standing tall, 1 deep.
            // Standing around, they stand up straight. The knees give as they start to move.
            if (still < 0) still = Still(p);
            float crouch = 0.12f * (1 - still);
            if (p.Stance) crouch = 0.62f;
            else if (p.Post) crouch = 0.5f;
            else if (p.Act == Act.Dribble) crouch = 0.6f;
            else if (p.Act == Act.Gather) crouch = p.Released ? 0.1f : 0.68f * M.Smooth(p.T / p.MeterDur / 0.18f + 0.3f) * (1 - M.Smooth((p.T / p.MeterDur - 0.26f) / 0.3f));
            else if (p.Act == Act.PumpFake) crouch = 0.5f;
            else if (p.Act == Act.Jump && !p.Released)
            {
                // Sinks into it, then drives up through the floor.
                float q = p.Loading;
                crouch = M.Lerp(0.05f, M.Lerp(0.45f, 1, (p.Load - 0.1f) / 0.12f), M.Smooth(q / 0.72f)) * (1 - 0.8f * M.Smooth((q - 0.72f) / 0.28f));
            }
            else if (p.Act == Act.Steal) crouch = 0.45f;
            else if (p.Act == Act.GetUp) crouch = M.Lerp(1.1f, 0.2f, p.T / p.Dur);
            else if (p.Act == Act.Free && has) crouch = M.Lerp(0.3f, 0.03f, still);
            // From standing, sinking into anything but a shot or a jump takes a moment.
            if (p.Stance || p.Post || p.Act != Act.Free && p.Act != Act.Jump && p.Act != Act.Gather) crouch *= 1 - still;
            crouch = MathF.Max(crouch, p.Stance || p.Post ? 0 : sunk);
            crouch += p.Dig * 0.3f + 0.5f * MathF.Sin(p.Land * MathF.PI) * (p.Act == Act.Free ? 1 : 0);
            After(p, out float knees, out float tip, out Vector3 after, out _, out _);
            crouch = MathF.Max(crouch * (1 - M.Smooth(p.Grab) * 0.5f), knees);
            if (air) crouch = 0;
            crouch += 0.02f * MathF.Sin(time * 2.4f + p.Id * 1.7f);

            float legU = H * 0.25f, legL = H * 0.25f, straight = still * (1 - M.Clamp01(crouch * 4)), hipH = H * (0.5f + 0.022f * straight) - crouch * H * 0.12f;
            // The stride. swing is 1 when the left foot is furthest forward and -1 when the right one is.
            float going = M.Clamp01(speed / 1.2f), run = M.Smooth((speed - 1.5f) / 3.5f), ahead = Straight(p), plant = Planted(speed);
            float swing = MathF.Cos(p.Stride * 2 * MathF.PI) * going;
            // Lowest as a foot takes the weight, highest between steps.
            float bob = -MathF.Cos((p.Stride - plant * 0.5f) * 4 * MathF.PI) * M.Lerp(0.008f, 0.03f, run) * going - 0.035f * run;
            float lean = M.Clamp(Vector3.Dot(vel, fwd) * 0.035f, -0.12f, 0.26f) + crouch * 0.3f;
            if (p.Act == Act.Charge) lean = -0.15f;
            if (p.Act == Act.Hang) lean = 0.1f;
            float side = M.Clamp(Vector3.Dot(vel, right) * 0.02f, -0.1f, 0.1f);
            // Into the push: forward out of a start, back against a stop, and over toward the inside of a turn.
            lean += M.Clamp(Vector3.Dot(p.Push, fwd) * 0.02f, -0.28f, 0.26f);
            side += M.Clamp(Vector3.Dot(p.Push, right) * 0.032f, -0.48f, 0.48f);
            Vector3 spine = Vector3.Normalize(up + fwd * lean + right * side);
            if (p.Grab > 0) spine = Vector3.Normalize(Vector3.Lerp(spine, up * MathF.Cos(tip) + after * MathF.Sin(tip), M.Smooth(p.Grab)));
            Vector3 pelvis = p.Pos + up * (hipH + bob) - fwd * crouch * 0.12f;
            Vector3 chest = pelvis + spine * H * 0.22f, neck = pelvis + spine * H * 0.335f;
            o[J.Pelvis] = pelvis; o[J.Chest] = chest; o[J.Neck] = neck;
            bool pounding = has && IsDribbling(p, true) && p.DribblePhase > 0;
            o[J.Head] = neck + Vector3.Normalize(up + fwd * (lean * 0.4f + 0.08f)) * H * 0.095f;

            // The chest twists against the hips, led by the arm opposite the front foot.
            bool shooting = Grip(p) != 0;
            float free = has ? 0.6f : 1;
            float twist = swing * M.Lerp(0.06f, 0.36f, run) * M.Lerp(0.3f, 1, ahead) * free + (shooting ? p.Hand * 0.2f : 0), turn = swing * M.Lerp(0.05f, 0.2f, run) * ahead;
            // The shoulder over the ball dips with each push.
            float dip = pounding && p.Act == Act.Free ? p.Hand * (0.5f - M.Clamp01(ball.Pos.Y / DribbleTop(p))) * 0.14f : 0;
            Vector3 shR = Vector3.Normalize(right + fwd * twist - up * dip), hiR = Vector3.Normalize(right - fwd * turn + up * (MathF.Sin(p.Stride * 2 * MathF.PI) * 0.05f * run * ahead));
            float shW = H * 0.118f * (0.88f + p.Build.Shoulders * 0.0024f), hipW = H * 0.055f;
            Vector3 shC = pelvis + spine * H * 0.305f;
            o[J.ShL] = shC - shR * shW; o[J.ShR] = shC + shR * shW;
            o[J.HipL] = pelvis - hiR * hipW; o[J.HipR] = pelvis + hiR * hipW;

            Legs(p, o, speed, vdir, fwd, right, legU, legL, crouch, air, H, ahead, plant, straight);
            Arms(p, ball, o, has, speed, fwd, right, H, time, swing, run * M.Lerp(0.35f, 1, ahead));
        }

        static void Legs(Player p, Vector3[] o, float speed, Vector3 vdir, Vector3 fwd, Vector3 right, float legU, float legL, float crouch, bool air, float H, float ahead, float plant, float straight)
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
                    bool lead = drive && s == -p.Hand;
                    float tuck = drive ? (lead ? 0.2f : 0.05f) : 0.03f;
                    // Legs push out long off the floor, then the heels come up behind at the top.
                    float top = p.Act == Act.Jump && !p.Released ? M.Clamp01(p.Pos.Y / MathF.Max(0.1f, p.JumpH)) : 1;
                    if (p.Act == Act.Jump && !p.Released) tuck = M.Lerp(-0.015f, 0.05f, top * top) + s * p.StepSide * 0.015f * top;
                    if (p.Act == Act.Dunk && p.Dunk == DunkStyle.BetweenLegs) tuck = lead ? 0.3f : 0.02f;
                    if (p.Act == Act.Gather) at = o[hip] - Vector3.UnitY * (H * 0.485f) + fwd * (s == p.Hand ? 0.03f : -0.03f) + right * s * 0.05f;
                    else at = o[hip] - Vector3.UnitY * (H * (0.47f - tuck)) + fwd * (lead ? 0.28f : -0.13f * top * top) + right * s * 0.03f;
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
                o[kn] = Bend(o[hip], ref o[ft], legU, legL, fwd + right * s * 0.25f * crouch);
            }
        }

        static void Arms(Player p, Ball ball, Vector3[] o, bool has, float speed, Vector3 fwd, Vector3 right, float H, float time, float swing, float run)
        {
            float arm = p.Arm;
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
                    if (IsDribbling(p, true) && p.Act != Act.Gather && p.DribblePhase > 0)
                    {
                        bool active = p.Act == Act.Dribble ? Vector3.Dot(ball.Pos - p.Pos, right) * s > 0 : strong;
                        if (active)
                        {
                            // The palm rides the top of the ball and waits up high while it is on the floor.
                            float low = DribbleTop(p) - H * 0.05f + p.Pos.Y;
                            t = new Vector3(ball.Pos.X, MathF.Max(ball.Pos.Y + 0.1f, low), ball.Pos.Z);
                        }
                        else
                        {
                            // Up as a guard when slow, pumping when on the move.
                            Vector3 guard = o[sh] + fwd * (0.34f + 0.03f * MathF.Sin(time * 3 + p.Id)) + right * s * 0.2f - up * arm * 0.35f;
                            Vector3 calm = o[sh] + (loose - o[sh]) * 0.9f + fwd * 0.04f;
                            t = Vector3.Lerp(guard, calm, p.Act == Act.Dribble ? 0 : M.Smooth((speed - 2) / 2.2f));
                        }
                    }
                    else if ((p.Act == Act.Layup && p.T > p.Dur * 0.5f || p.Act == Act.Dunk && p.Dunk != DunkStyle.TwoHand && p.T > p.Dur * 0.4f) && !strong)
                        t = o[sh] + fwd * 0.3f + right * s * 0.22f - up * arm * 0.2f;
                    else t = grasp - fwd * 0.03f;
                }
                else if (p.Act == Act.Dunk) t = Vector3.Lerp(t, ball.Pos, M.Clamp01(p.T / p.Dur));
                else if (p.Act == Act.Hang) t = strong || p.Dunk == DunkStyle.TwoHand
                    ? Court.Rim + M.Norm(M.Flat(p.Pos), Vector3.UnitZ) * Court.RimR + right * s * 0.12f
                    : o[sh] - up * arm * 0.7f + right * s * 0.25f;
                else if (p.FollowThrough > 0) t = strong || p.Act != Act.Layup ? o[sh] + up * arm * 0.86f + fwd * (strong ? 0.36f : 0.22f) : t;
                else if (p.Act == Act.Pass) t = o[sh] + fwd * arm * 0.9f - up * 0.06f;
                else if (p.Act == Act.Jump && !p.Released)
                {
                    // Back behind the hips while the knees bend, then through past the chest and up. They come down in front.
                    Vector3 wind = o[sh] - fwd * arm * 0.42f - up * arm * 0.72f + right * s * 0.1f, mid = o[sh] + fwd * arm * 0.55f - up * arm * 0.15f + right * s * 0.06f;
                    Vector3 high = o[sh] + up * arm * 0.93f + fwd * 0.2f + right * s * 0.05f;
                    float u = M.Smooth(p.ArmsUp), swung = p.T < p.Load ? M.Smooth(p.Loading / 0.65f) : 0;
                    Vector3 low = Vector3.Lerp(p.T < p.Load ? loose : o[sh] + fwd * arm * 0.4f - up * arm * 0.5f + right * s * 0.14f, wind, swung);
                    t = Vector3.Lerp(Vector3.Lerp(low, mid, u), Vector3.Lerp(mid, high, u), u);
                }
                else if (p.HandsUp) t = o[sh] + up * arm * 0.95f + fwd * 0.18f + right * s * 0.05f;
                else if (p.Act == Act.Steal) t = strong ? Vector3.Lerp(t, ball.Pos, MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI)) : t;
                else if (p.Act == Act.Charge) t = o[J.Chest] + right * s * 0.08f + fwd * 0.2f;
                else if (p.Act == Act.Cheer) t = o[sh] + up * arm * (0.8f + 0.12f * MathF.Sin(time * 9 + s + p.Id)) + right * s * 0.3f;
                else if (p.BoxOut) t = o[sh] + right * s * arm * 0.62f - fwd * 0.3f - up * arm * 0.3f;
                else if (p.Stance) t = o[sh] + right * s * arm * 0.72f + fwd * 0.28f - up * arm * 0.28f;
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
            const float most = 0.095f;
            loose = p.Grab > 0 || p.Act == Act.Jump && !p.Released ? 1 : MathF.Max(0, loose - dt * 4);
            bool shot = started && (Body.Grip(p) != 0 || p.Act == Act.Free || loose > 0), spring = loose > 0 && Body.Grip(p) == 0;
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
            Ease(p, dt);
            if (!started)
            {
                started = true;
                for (int i = 0; i < J.Count; i++) Pos[i] = prev[i] = target[i];
                seen = p.ImpactSeq;
            }
            for (int i = 0; i < len.Length; i++) len[i] = (target[Links[i, 0]] - target[Links[i, 1]]).Length();

            float want = p.Act == Act.Down ? 0 : p.Act == Act.Stagger ? 0.12f : p.Act == Act.GetUp ? 0.05f + 0.3f * p.T / p.Dur : 1;
            muscle = want < muscle ? want : MathF.Min(want, muscle + dt * 2.5f);
            Vector3 kick = Vector3.Zero;
            if (p.ImpactSeq != seen) { seen = p.ImpactSeq; kick = p.Impact * dt; }

            for (int i = 0; i < J.Count; i++)
            {
                Vector3 v = (Pos[i] - prev[i]) * (p.Act == Act.Down ? 0.985f : 0.9f);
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
                for (int i = 0; i < J.Count; i++)
                {
                    if (Pos[i].Y >= Radius[i]) continue;
                    Pos[i].Y = Radius[i];
                    prev[i] = Vector3.Lerp(prev[i], Pos[i], 0.35f);
                }
            }
        }
    }
}
