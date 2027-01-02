using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>The skeleton bones that the game drives, by their Mixamo names. Parents come before children.</summary>
    public static class B
    {
        public const int Hips = 0, Spine = 1, Spine1 = 2, Spine2 = 3, Neck = 4, Head = 5, ShoulderL = 6, ShoulderR = 7, ArmL = 8, ArmR = 9,
            ForeL = 10, ForeR = 11, HandL = 12, HandR = 13, ThighL = 14, ThighR = 15, ShinL = 16, ShinR = 17, FootL = 18, FootR = 19, Driven = 20;
        // Only read at rest, to learn which way the palms and toes point.
        public const int IndexL = 20, IndexR = 21, MiddleL = 22, MiddleR = 23, PinkyL = 24, PinkyR = 25, Count = 26;

        public static readonly string[] Names =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftShoulder", "RightShoulder", "LeftArm", "RightArm",
            "LeftForeArm", "RightForeArm", "LeftHand", "RightHand", "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg", "LeftFoot", "RightFoot",
            "LeftHandIndex1", "RightHandIndex1", "LeftHandMiddle1", "RightHandMiddle1", "LeftHandPinky1", "RightHandPinky1"
        };
    }

    /// <summary>
    /// Fits a skinned character to the sixteen joints of the ragdoll. Give it where the bones are at rest, standing at the origin and
    /// facing +Z, then call Solve. Pos is where each bone goes and Turn is how far it has rotated from rest, both in the world.
    /// </summary>
    public sealed class Rig
    {
        public readonly Vector3[] Pos = new Vector3[B.Driven];
        public readonly Quaternion[] Turn = new Quaternion[B.Driven];
        /// <summary>Which way each palm faces, and how far each hand is turned from its forearm in radians.</summary>
        public readonly Vector3[] Palm = new Vector3[2];
        public readonly float[] Twist = new float[2];
        /// <summary>How far to bend each finger joint, in radians: loosely closed when empty, and spread over the ball.</summary>
        public readonly float[] Curl = new float[2];
        /// <summary>Overall size compared with the model.</summary>
        public readonly float Scale;

        readonly Vector3[] rest;
        // Which way each elbow pointed last time and the line from shoulder to wrist, both as the chest sees them, and how far round an elbow can go in one call, in radians.
        readonly Vector3[] elbows = new Vector3[2], lines = new Vector3[2];
        const float Roll = 0.4f;
        readonly float arms, wide, tall;

        public Rig(Vector3[] rest, float restHeight, Build b)
        {
            this.rest = rest;
            Scale = b.Height / restHeight;
            tall = b.Height;
            arms = M.Clamp(b.Wingspan / b.Height / 1.03f, 0.95f, 1.1f);
            wide = (b.Shoulders - 50) * 0.0006f;
        }

        /// <summary>At rest: the axis that closes this hand's fingers.</summary>
        public Vector3 Knuckles(int s)
        {
            Vector3 f = rest[B.MiddleL + s] - rest[B.HandL + s];
            return Vector3.Normalize(Vector3.Cross(f, FrontOf(s)));
        }

        /// <summary>Which way the palm faces at rest.</summary>
        Vector3 FrontOf(int s) => Vector3.Cross(rest[B.MiddleL + s] - rest[B.HandL + s], rest[B.IndexL + s] - rest[B.PinkyL + s]) * (s == 0 ? -1 : 1);

        /// <summary>ball is the centre of the ball. A hand close to it is laid on its surface. grip is from Body.Hold.</summary>
        public void Solve(Vector3[] j, float yaw, Vector3 ball, float grip = 0)
        {
            Vector3 up = Vector3.UnitY, face = M.Dir(yaw);
            float H = tall;

            // Torso: the hips follow the lower spine and the chest follows the shoulders, with the spine shared between them.
            Vector3 low = M.Norm(j[J.Chest] - j[J.Pelvis], up), high = M.Norm(j[J.Neck] - j[J.Chest], low);
            Quaternion hips = Frame(low, j[J.HipR] - j[J.HipL]), chest = Frame(high, j[J.ShR] - j[J.ShL]);
            // The ragdoll's hips sit lower than the model's.
            Put(B.Hips, j[J.Pelvis] + low * (0.045f * H), hips);
            Pos[B.Hips] -= up * Short(j, hips);
            Child(B.Spine, B.Hips, Quaternion.Slerp(hips, chest, 0.35f));
            Child(B.Spine1, B.Spine, Quaternion.Slerp(hips, chest, 0.7f));
            Child(B.Spine2, B.Spine1, chest);

            // Players keep their eyes up, unless they are going down.
            Vector3 chestUp = Vector3.Transform(up, chest);
            Quaternion level = Quaternion.CreateFromAxisAngle(up, yaw);
            Quaternion head = Quaternion.Slerp(chest, level, 0.75f * M.Smooth((chestUp.Y - 0.45f) * 2.5f));
            Child(B.Neck, B.Spine2, Quaternion.Slerp(chest, head, 0.5f));
            Child(B.Head, B.Neck, head);

            for (int s = 0; s < 2; s++) { Arm(s, j, ball, chest, face, grip); Leg(s, j, hips, yaw, H); }
        }

        void Arm(int s, Vector3[] j, Vector3 ball, Quaternion chest, Vector3 face, float grip)
        {
            int col = B.ShoulderL + s, arm = B.ArmL + s, fore = B.ForeL + s, hand = B.HandL + s;
            Vector3 up = Vector3.UnitY, sh = j[J.ShL + s], palm = j[J.HaL + s], el = j[J.ElL + s];
            Vector3 chestUp = Vector3.Transform(up, chest), chestFwd = Vector3.Transform(Vector3.UnitZ, chest), side = Vector3.Transform(Vector3.UnitX, chest) * (s == 0 ? -1 : 1);

            // The shoulder blade lifts with the arm, and slides forward and back as it swings.
            Vector3 reach = M.Norm(palm - sh, -up);
            float lift = M.Smooth(Vector3.Dot(reach, chestUp) * 0.5f + 0.35f) * 0.5f, slide = M.Clamp(Vector3.Dot(M.Norm(el - sh, -up), chestFwd), -0.7f, 0.8f) * 0.32f;
            Quaternion raise = Quaternion.CreateFromAxisAngle(chestFwd, s == 0 ? -lift : lift), swing = Quaternion.CreateFromAxisAngle(chestUp, s == 0 ? slide : -slide);
            Child(col, B.Spine2, Quaternion.Normalize(swing * raise * chest));
            Vector3 along = rest[arm] - rest[col];
            Pos[arm] = Pos[col] + Vector3.Transform(along * Scale + M.Norm(along, up) * wide, Turn[col]);

            float a = (rest[fore] - rest[arm]).Length() * Scale * arms, b = (rest[hand] - rest[fore]).Length() * Scale * arms;
            float palmLen = (rest[B.MiddleL + s] - rest[hand]).Length() * 0.85f * Scale;

            // Snatching at a loose ball: the hand goes where the pose put it, in line with the arm.
            float snatch = M.Clamp01(grip - Body.Snatch);
            if (grip >= Body.Snatch) grip = 0;
            bool shooter = grip > 0 == (s == 1);
            // How much this hand is on the ball: fully within reach of it, and still while it hovers over a dribble.
            Vector3 off = palm - ball;
            float gap = off.Length(), flat = M.Flat(off).Length();
            float hold = 1 - M.Smooth((gap - 0.2f) / (grip == 0 ? M.Lerp(0.12f, 0.45f, snatch) : 0.45f)), over = off.Y > 0 ? (1 - M.Smooth((flat - 0.16f) / 0.16f)) * (1 - M.Smooth((off.Y - 0.9f) / 0.3f)) * (1 - snatch) : 0;
            float ready = MathF.Max(hold, over);

            // The ragdoll's arms are longer than the model's. An empty hand keeps the shape of the pose, not the exact spot.
            float ratio = (a + b + palmLen) / MathF.Max(0.3f, (el - sh).Length() + (palm - el).Length());
            Vector3 empty = Pos[arm] + (palm - sh) * ratio;
            Vector3 forearm = M.Norm(palm - el, -up);

            // An empty hand carries on from the forearm with the palm turned in, or forward when the arm is out or up.
            float open = M.Clamp01(MathF.Abs(Vector3.Dot(forearm, side)) * 1.2f + MathF.Max(0, forearm.Y) * 0.8f - 0.25f);
            Vector3 fingers = forearm, normal = M.Norm(side * -(1 - open) - up * 0.25f * (1 - open) + face * open, -up);
            if (ready > 0)
            {
                Vector3 n = M.Norm(off, up), at = palm;
                // High balls are carried from underneath, low ones from on top.
                float high = M.Clamp01((ball.Y - Pos[arm].Y) * 3) * (1 - snatch);
                if (grip == 0) n = M.Norm(n - up * high * 0.9f - face * high * 0.5f, up);
                Vector3 on = ball + n * (Court.BallR + 0.025f * Scale);
                at = Vector3.Lerp(at, on, hold);
                Vector3 want = M.Norm(at - Pos[arm], face) * 0.6f + face * 0.4f + up * (high * 1.2f);
                // A shooter's wrist is cocked back under the ball, and the other hand stands up beside it.
                want = Vector3.Lerp(want, M.Norm(ball - Pos[arm], face), snatch);
                if (grip != 0) want = up - face * (shooter ? 0.5f * high : -0.3f);
                // After the push the wrist drops and the fingers follow the ball down.
                if (grip == 0) want -= up * (1 - hold) * 0.5f * (1 - high) * (1 - snatch);
                Vector3 lay = M.Norm(want + n * Vector3.Dot(want, -n) * hold, face);
                fingers = M.Norm(Vector3.Lerp(fingers, lay, ready), lay);
                normal = M.Norm(Vector3.Lerp(normal, -n, ready), -n);
                palm = Vector3.Lerp(empty, at, ready);
            }
            else
            {
                // A hand on the floor lies flat on it, where the pose put it.
                float down = 1 - M.Smooth((palm.Y - 0.05f) / 0.13f);
                palm = Vector3.Lerp(empty, palm, down);
                fingers = M.Norm(Vector3.Lerp(fingers, M.Norm(M.Flat(fingers), face), down), face);
                normal = M.Norm(Vector3.Lerp(normal, -up, down), -up);
                palm.Y = MathF.Max(palm.Y, 0.03f);
            }
            // The follow-through: the shooting wrist has snapped down, and the other hand stays up with the palm in.
            float snap = M.Clamp01(MathF.Abs(grip) - 1);
            if (snap > 0)
            {
                fingers = M.Norm(Vector3.Lerp(fingers, shooter ? face * 0.85f - up * 0.5f : up + face * 0.35f, snap), face);
                normal = M.Norm(Vector3.Lerp(normal, shooter ? -up * 0.85f - face * 0.5f : -side, snap), -up);
            }
            Vector3 wrist = palm - fingers * palmLen;
            // Grabbing a ball, the wrist gives only so far. Past that the hand turns back in line with the forearm.
            if (snatch > 0)
            {
                float most = M.Lerp(1.8f, 0.9f, snatch);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 end = wrist, line = M.Norm(wrist - Reach(Pos[arm], ref end, a, b, M.Norm(el - (sh + j[J.HaL + s]) * 0.5f, -up) + side * 0.25f - up * 0.15f), fingers);
                    float bend = MathF.Acos(M.Clamp(Vector3.Dot(fingers, line), -1, 1));
                    if (bend <= most) break;
                    fingers = M.Norm(line * MathF.Sin(bend - most) + fingers * MathF.Sin(most), line);
                    wrist = palm - fingers * palmLen;
                }
            }

            Vector3 d = wrist - Pos[arm];
            float l = d.Length(), stretch = M.Clamp(l / ((a + b) * 0.985f), 1, 1.06f);
            a *= stretch; b *= stretch;
            // A nearly straight arm says little about which way its elbow points, so the less it bends, the less it counts.
            Vector3 hint = el - (sh + j[J.HaL + s]) * 0.5f, line2 = M.Norm(wrist - Pos[arm], -up);
            hint = hint / MathF.Max(hint.Length(), 0.12f) + side * 0.25f - up * 0.15f;
            hint = M.Norm(hint - line2 * Vector3.Dot(hint, line2), side);
            // And the elbow swings round to a new side over a few frames, because shoulders cannot spin. When the whole arm swings, it goes along.
            Quaternion still = Quaternion.Conjugate(chest);
            if (elbows[s] != default)
            {
                Vector3 before = Vector3.Transform(lines[s], chest), old = Vector3.Transform(elbows[s], chest), axis2 = Vector3.Cross(before, line2);
                float bent = MathF.Atan2(axis2.Length(), Vector3.Dot(before, line2));
                if (axis2.LengthSquared() > 1e-8f) old = Vector3.Transform(old, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis2), bent));
                old = M.Norm(old - line2 * Vector3.Dot(old, line2), hint);
                float turn = MathF.Atan2(Vector3.Dot(Vector3.Cross(old, hint), line2), Vector3.Dot(old, hint));
                if (MathF.Abs(turn) > Roll) hint = Vector3.Transform(old, Quaternion.CreateFromAxisAngle(line2, MathF.Sign(turn) * Roll));
            }
            elbows[s] = Vector3.Transform(hint, still);
            lines[s] = Vector3.Transform(line2, still);
            Vector3 elbow = Reach(Pos[arm], ref wrist, a, b, hint);

            Vector3 rb = rest[fore] - (rest[arm] + rest[hand]) * 0.5f, tb = elbow - (Pos[arm] + wrist) * 0.5f;
            if (tb.LengthSquared() < 1e-5f) tb = hint;
            Put(arm, Pos[arm], Aim(rest[fore] - rest[arm], rb, elbow - Pos[arm], tb));
            Quaternion lower = Aim(rest[hand] - rest[fore], rb, wrist - elbow, tb);
            Vector3 rf = rest[B.MiddleL + s] - rest[hand], rn = FrontOf(s);
            Quaternion h = Aim(rf, rn, fingers, normal);
            // Half of the twist happens in the forearm, as it does in a real one.
            Vector3 axis = M.Norm(wrist - elbow, up);
            Quaternion rel = Quaternion.Normalize(h * Quaternion.Conjugate(lower));
            float tw = 2 * MathF.Atan2(Vector3.Dot(new Vector3(rel.X, rel.Y, rel.Z), axis), rel.W);
            while (tw > MathF.PI) tw -= 2 * MathF.PI;
            while (tw < -MathF.PI) tw += 2 * MathF.PI;
            lower = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis, M.Clamp(tw, -2, 2) * 0.55f) * lower);
            Put(fore, elbow, lower);
            Put(hand, wrist, h);
            Palm[s] = Vector3.Transform(M.Norm(rn - rf * (Vector3.Dot(rn, rf) / rf.LengthSquared()), up), h);
            Twist[s] = tw;
            Curl[s] = M.Lerp(M.Lerp(0.55f, 0.12f, open), 0.12f, ready);
        }

        /// <summary>How far the hips have to come down for these legs to reach the floor. Women's are shorter for their height.</summary>
        float Short(Vector3[] j, Quaternion hips)
        {
            float most = 0;
            for (int s = 0; s < 2; s++)
            {
                int thigh = B.ThighL + s, shin = B.ShinL + s, foot = B.FootL + s;
                Vector3 top = Pos[B.Hips] + Vector3.Transform((rest[thigh] - rest[B.Hips]) * Scale, hips), end = Ankle(s, j);
                float leg = ((rest[shin] - rest[thigh]).Length() + (rest[foot] - rest[shin]).Length()) * Scale * 0.99f, out2 = M.Flat(top - end).LengthSquared();
                float gap = top.Y - end.Y - MathF.Sqrt(MathF.Max(0, leg * leg - out2));
                // Only a foot on the floor pulls them down.
                most = MathF.Max(most, gap * (1 - M.Smooth((j[J.FtL + s].Y - 0.07f) * 12)));
            }
            return most;
        }

        // The ragdoll's foot is a ball 7 cm up. The model's is an ankle, standing on a shoe sole.
        Vector3 Ankle(int s, Vector3[] j) => j[J.FtL + s] + Vector3.UnitY * (rest[B.FootL + s].Y * Scale + Sole - 0.07f);

        void Leg(int s, Vector3[] j, Quaternion hips, float yaw, float H)
        {
            int thigh = B.ThighL + s, shin = B.ShinL + s, foot = B.FootL + s;
            Vector3 up = Vector3.UnitY, face = M.Dir(yaw), right = M.Right(yaw);
            Pos[thigh] = Pos[B.Hips] + Vector3.Transform((rest[thigh] - rest[B.Hips]) * Scale, hips);
            Vector3 ankle = Ankle(s, j);
            float a = (rest[shin] - rest[thigh]).Length() * Scale, b = (rest[foot] - rest[shin]).Length() * Scale;
            Vector3 mid = (j[J.HipL + s] + j[J.FtL + s]) * 0.5f, hint = (j[J.KnL + s] - mid) * 4 + Vector3.Transform(Vector3.UnitZ, hips) * 0.25f;
            Vector3 knee = Reach(Pos[thigh], ref ankle, a, b, hint);
            Vector3 tb = knee - (Pos[thigh] + ankle) * 0.5f;
            if (tb.LengthSquared() < 1e-4f) tb = hint;
            Put(thigh, Pos[thigh], Aim(rest[shin] - rest[thigh], Vector3.UnitZ, knee - Pos[thigh], tb));
            Put(shin, knee, Aim(rest[foot] - rest[shin], Vector3.UnitZ, ankle - knee, tb));

            // Flat on the floor when planted, and following the shin once it lifts.
            float off = M.Smooth((j[J.FtL + s].Y - 0.07f) * 7);
            Quaternion flat = Quaternion.CreateFromAxisAngle(up, yaw), loose = Quaternion.Slerp(flat, Turn[shin], 0.6f);
            Vector3 body = Vector3.Transform(up, hips);
            if (body.Y < 0.5f) off = 1;
            // Toes stop at the floor.
            Quaternion q = Quaternion.Slerp(flat, loose, off);
            for (int i = 0; i < 6 && off > 0.01f && ankle.Y + Vector3.Transform(new Vector3(0, -rest[foot].Y, 0.19f) * Scale, q).Y < 0; i++)
                q = Quaternion.Slerp(flat, loose, off *= 0.6f);
            Put(foot, ankle, q);
        }

        /// <summary>How thick the shoes are under the heel.</summary>
        public const float Sole = 0.022f;

        void Put(int b, Vector3 p, Quaternion q) { Pos[b] = p; Turn[b] = q; }

        void Child(int b, int parent, Quaternion q) =>
            Put(b, Pos[parent] + Vector3.Transform((rest[b] - rest[parent]) * Scale, Turn[parent]), q);

        static Vector3 Reach(Vector3 root, ref Vector3 end, float a, float b, Vector3 hint)
        {
            Vector3 d = end - root;
            float l = d.Length(), max = (a + b) * 0.995f, min = MathF.Abs(a - b) + 0.08f;
            Vector3 n = l > 1e-4f ? d / l : -Vector3.UnitY;
            if (l > max || l < min) { l = M.Clamp(l, min, max); end = root + n * l; }
            float x = (a * a - b * b + l * l) / (2 * l), h = MathF.Sqrt(MathF.Max(0, a * a - x * x));
            return root + n * x + M.Norm(hint - n * Vector3.Dot(hint, n), Vector3.UnitZ) * h;
        }

        /// <summary>The rotation that turns an upright body facing +Z to this up direction and right side.</summary>
        static Quaternion Frame(Vector3 up, Vector3 right) => Aim(Vector3.UnitY, Vector3.UnitX, up, M.Norm(right, Vector3.UnitX));

        /// <summary>The rotation that takes one pair of directions to another. The first of each pair is matched exactly.</summary>
        static Quaternion Aim(Vector3 from, Vector3 fromSide, Vector3 to, Vector3 toSide)
        {
            Basis(from, fromSide, out Vector3 a0, out Vector3 a1, out Vector3 a2);
            Basis(to, toSide, out Vector3 b0, out Vector3 b1, out Vector3 b2);
            // Columns of b times rows of a. System.Numerics multiplies row vectors, so it wants the transpose.
            Vector3 x = b0 * a0.X + b1 * a1.X + b2 * a2.X, y = b0 * a0.Y + b1 * a1.Y + b2 * a2.Y, z = b0 * a0.Z + b1 * a1.Z + b2 * a2.Z;
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
        }

        static void Basis(Vector3 d, Vector3 side, out Vector3 x, out Vector3 y, out Vector3 z)
        {
            x = M.Norm(d, Vector3.UnitY);
            y = side - x * Vector3.Dot(side, x);
            if (y.LengthSquared() < 1e-8f) { y = MathF.Abs(x.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ; y -= x * Vector3.Dot(y, x); }
            y = Vector3.Normalize(y);
            z = Vector3.Cross(x, y);
        }
    }
}
