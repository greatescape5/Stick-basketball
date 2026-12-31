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

        public static Vector3 BallPoint(Player p, bool dribbling)
        {
            float H = p.Build.Height, f = 0.3f, r = 0, y = H * 0.6f;
            if (dribbling)
            {
                bool move = p.Act == Act.Dribble;
                float top = H * (move ? 0.36f : p.Post ? 0.4f : 0.5f), ph = p.DribblePhase % 1f;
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
                float k = M.Smooth(p.T / p.MeterDur);
                y = M.Lerp(H * 0.52f, p.StandReach * 0.97f, k);
                f = M.Lerp(0.34f, 0.2f, k);
                r = 0.1f * k;
            }
            else if (p.Act == Act.PumpFake) { y = H * M.Lerp(0.95f, 0.65f, p.T / p.Dur); }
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

        /// <summary>Fill joints with the target pose for this tick.</summary>
        public static void Solve(Player p, Ball ball, float time, Vector3[] o)
        {
            float H = p.Build.Height, yaw = p.Facing + p.Spin;
            Vector3 fwd = M.Dir(yaw), right = M.Right(yaw), up = Vector3.UnitY;
            bool has = ball.State == BallState.Held && ball.Holder == p.Id;
            bool air = p.Airborne;
            Vector3 vel = M.Flat(p.Vel);
            float speed = air ? 0 : vel.Length();
            Vector3 vdir = M.Norm(vel, fwd);

            // Crouch: 0 standing tall, 1 deep.
            float crouch = 0.12f;
            if (p.Stance) crouch = 0.62f;
            else if (p.Post) crouch = 0.5f;
            else if (p.Act == Act.Dribble) crouch = 0.6f;
            else if (p.Act == Act.Gather) crouch = M.Lerp(0.55f, 0, p.T / (p.MeterDur * 0.6f));
            else if (p.Act == Act.Jump && !p.Released) crouch = M.Lerp(0.6f, 0, p.T / 0.16f);
            else if (p.Act == Act.Steal) crouch = 0.45f;
            else if (p.Act == Act.GetUp) crouch = M.Lerp(1.1f, 0.2f, p.T / p.Dur);
            else if (p.Act == Act.Free && has) crouch = 0.3f;
            if (air) crouch = 0;
            crouch += 0.02f * MathF.Sin(time * 2.4f + p.Id * 1.7f);

            float legU = H * 0.25f, legL = H * 0.25f, hipH = H * 0.5f - crouch * H * 0.12f;
            float bob = speed > 0.5f ? MathF.Abs(MathF.Sin(p.Stride * 2.6f)) * 0.035f : 0;
            float lean = M.Clamp(Vector3.Dot(vel, fwd) * 0.035f, -0.12f, 0.26f) + crouch * 0.3f;
            if (p.Act == Act.Charge) lean = -0.15f;
            if (p.Act == Act.Hang) lean = 0.1f;
            float side = M.Clamp(Vector3.Dot(vel, right) * 0.02f, -0.1f, 0.1f);
            Vector3 spine = Vector3.Normalize(up + fwd * lean + right * side);
            Vector3 pelvis = p.Pos + up * (hipH + bob) - fwd * crouch * 0.12f;
            Vector3 chest = pelvis + spine * H * 0.22f, neck = pelvis + spine * H * 0.335f;
            o[J.Pelvis] = pelvis; o[J.Chest] = chest; o[J.Neck] = neck;
            o[J.Head] = neck + Vector3.Normalize(up + fwd * (lean * 0.4f + 0.08f)) * H * 0.095f;

            // The shoulders twist against the stride.
            float twist = speed > 1 && !has ? MathF.Sin(p.Stride * 2.6f) * 0.25f : 0;
            Vector3 shR = Vector3.Normalize(right - fwd * twist);
            float shW = H * 0.118f * (0.88f + p.Build.Shoulders * 0.0024f), hipW = H * 0.055f;
            Vector3 shC = pelvis + spine * H * 0.305f;
            o[J.ShL] = shC - shR * shW; o[J.ShR] = shC + shR * shW;
            o[J.HipL] = pelvis - right * hipW; o[J.HipR] = pelvis + right * hipW;

            Legs(p, o, speed, vdir, fwd, right, legU, legL, crouch, air, H);
            Arms(p, ball, o, has, air, speed, fwd, right, H, time);
        }

        static void Legs(Player p, Vector3[] o, float speed, Vector3 vdir, Vector3 fwd, Vector3 right, float legU, float legL, float crouch, bool air, float H)
        {
            float foot = 0.07f, wide = H * (0.06f + crouch * 0.12f);
            for (int s = -1; s <= 1; s += 2)
            {
                int hip = s < 0 ? J.HipL : J.HipR, kn = hip + 2, ft = hip + 4;
                Vector3 at;
                if (air || p.Act == Act.Hang)
                {
                    bool drive = p.Act == Act.Layup || p.Act == Act.Dunk || p.Act == Act.Hang;
                    bool lead = drive && s == -p.Hand;
                    float tuck = drive ? (lead ? 0.2f : 0.05f) : 0.03f;
                    if (p.Act == Act.Dunk && p.Dunk == DunkStyle.BetweenLegs) tuck = lead ? 0.3f : 0.02f;
                    at = o[hip] - Vector3.UnitY * (H * (0.47f - tuck)) + fwd * (lead ? 0.28f : -0.16f) + right * s * 0.03f;
                }
                else
                {
                    float ph = p.Stride * 2.6f + (s < 0 ? 0 : MathF.PI);
                    float k = M.Clamp01(speed / 1.2f), len = M.Clamp(speed * 0.085f, 0, 0.52f);
                    at = p.Pos + right * s * wide + vdir * MathF.Sin(ph) * len * k + fwd * (crouch * 0.03f * s);
                    at.Y = p.Pos.Y + foot + MathF.Max(0, MathF.Cos(ph)) * (0.05f + 0.045f * speed) * k;
                }
                o[ft] = at;
                o[kn] = Bend(o[hip], ref o[ft], legU, legL, fwd + right * s * 0.25f * crouch);
            }
        }

        static void Arms(Player p, Ball ball, Vector3[] o, bool has, bool air, float speed, Vector3 fwd, Vector3 right, float H, float time)
        {
            float arm = p.Arm;
            Vector3 up = Vector3.UnitY;
            for (int s = -1; s <= 1; s += 2)
            {
                int sh = s < 0 ? J.ShL : J.ShR, el = sh + 2, ha = sh + 4;
                float swing = MathF.Sin(p.Stride * 2.6f + (s < 0 ? MathF.PI : 0)) * M.Clamp01(speed / 4f);
                Vector3 t = o[sh] - up * arm * (0.78f - 0.2f * M.Clamp01(speed / 5f)) + fwd * (0.16f + swing * 0.34f) + right * s * 0.05f;
                bool strong = s == p.Hand;

                if (has)
                {
                    Vector3 grip = ball.Pos + right * s * 0.1f;
                    if (IsDribbling(p, true) && p.Act != Act.Gather && p.DribblePhase > 0)
                    {
                        bool active = p.Act == Act.Dribble ? Vector3.Dot(ball.Pos - p.Pos, right) * s > 0 : strong;
                        if (active)
                        {
                            // The palm rides the top of the ball and waits up high while it is on the floor.
                            float low = H * 0.36f + p.Pos.Y;
                            t = new Vector3(ball.Pos.X, MathF.Max(ball.Pos.Y + 0.1f, low), ball.Pos.Z);
                        }
                        else t = o[sh] + fwd * 0.34f + right * s * 0.2f - up * arm * 0.35f;
                    }
                    else if ((p.Act == Act.Layup && p.T > p.Dur * 0.5f || p.Act == Act.Dunk && p.Dunk != DunkStyle.TwoHand && p.T > p.Dur * 0.4f) && !strong)
                        t = o[sh] + fwd * 0.3f + right * s * 0.22f - up * arm * 0.2f;
                    else t = grip - fwd * 0.03f;
                }
                else if (p.Act == Act.Dunk) t = Vector3.Lerp(t, ball.Pos, M.Clamp01(p.T / p.Dur));
                else if (p.Act == Act.Hang) t = strong || p.Dunk == DunkStyle.TwoHand
                    ? Court.Rim + M.Norm(M.Flat(p.Pos), Vector3.UnitZ) * Court.RimR + right * s * 0.12f
                    : o[sh] - up * arm * 0.7f + right * s * 0.25f;
                else if (p.FollowThrough > 0) t = strong || p.Act != Act.Layup ? o[sh] + up * arm * 0.86f + fwd * (strong ? 0.36f : 0.22f) : t;
                else if (p.Act == Act.Pass) t = o[sh] + fwd * arm * 0.9f - up * 0.06f;
                else if (p.Act == Act.Jump && !p.Released || p.HandsUp) t = o[sh] + up * arm * 0.95f + fwd * 0.18f + right * s * 0.05f;
                else if (p.Act == Act.Steal) t = strong ? Vector3.Lerp(t, ball.Pos, MathF.Sin(M.Clamp01(p.T / p.Dur) * MathF.PI)) : t;
                else if (p.Act == Act.Charge) t = o[J.Chest] + right * s * 0.08f + fwd * 0.2f;
                else if (p.Act == Act.Cheer) t = o[sh] + up * arm * (0.8f + 0.12f * MathF.Sin(time * 9 + s + p.Id)) + right * s * 0.3f;
                else if (p.BoxOut) t = o[sh] + right * s * arm * 0.62f - fwd * 0.3f - up * arm * 0.3f;
                else if (p.Stance) t = o[sh] + right * s * arm * 0.72f + fwd * 0.28f - up * arm * 0.28f;
                o[ha] = t;
                o[el] = Bend(o[sh], ref o[ha], arm * 0.48f, arm * 0.52f, -up * 0.7f - fwd * 0.5f + right * s * 0.25f);
            }
        }

        /// <summary>Two-bone reach. Pulls the end in if it is too far away and returns the middle joint.</summary>
        static Vector3 Bend(Vector3 root, ref Vector3 end, float a, float b, Vector3 hint)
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
        float muscle = 1;

        bool turned;

        /// <summary>Pass GameSim.Turned, so the body comes along when the simulation swaps ends.</summary>
        public void Step(Player p, Ball ball, float time, float dt, bool turn = false)
        {
            if (turn != turned)
            {
                turned = turn;
                for (int i = 0; i < J.Count; i++) { Pos[i] = Court.Turn(Pos[i]); prev[i] = Court.Turn(prev[i]); }
            }
            Body.Solve(p, ball, time, target);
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
