using System;
using System.Collections.Generic;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The animation builder without its screen. It holds a copy of every move, changes one key pose at a time, and films the move by
    /// playing it in a real game with one player, so what you see here is what happens on the court.
    /// </summary>
    public sealed class MoveLab
    {
        public MoveBook Book { get; private set; }
        public readonly Build Build;
        /// <summary>Which move is open, in MoveBook order, and which of its poses is picked.</summary>
        public int Move { get; private set; }
        public int Pose { get; private set; }
        /// <summary>The move as filmed, one frame per tick in the same layout as a replay. It runs from a dribble before to a moment after.</summary>
        public float[][] Film { get; private set; }
        /// <summary>The frames where the move itself starts and ends.</summary>
        public int From { get; private set; }
        public int To { get; private set; }
        public bool Changed { get; private set; }

        readonly List<(int move, Clip clip)> undo = new List<(int, Clip)>();
        int held = -1;

        public MoveLab(MoveBook book, Build build)
        {
            Book = book.Copy();
            Build = build;
            Shoot();
        }

        public Clip Clip => Book.Clips[Move];
        public KeyPose Key => Clip.Keys[Pose];
        public bool CanUndo => undo.Count > 0;
        /// <summary>The frame on which the picked pose is reached.</summary>
        public int FrameOf(int pose)
        {
            float at = Clip.Keys[pose].At;
            return From + (int)MathF.Round(!MoveBook.IsDunk(Move) ? at * (To - From) : at < 0.34f ? at / 0.34f * Up : Up + (at - 0.34f) / 0.66f * (To - From - Up));
        }
        /// <summary>How far through the move a frame is, 0 to 1.</summary>
        public float When(float frame)
        {
            float at = frame - From, all = MathF.Max(1, To - From);
            return M.Clamp01(!MoveBook.IsDunk(Move) ? at / all : at < Up ? 0.34f * at / Up : 0.34f + 0.66f * (at - Up) / MathF.Max(1, all - Up));
        }
        float Up = 1;   // frames of gather before the feet leave the floor

        public void Open(int move)
        {
            Move = (move % MoveBook.Size + MoveBook.Size) % MoveBook.Size;
            Pose = 0;
            held = -1;
            Shoot();
        }

        public void Pick(int pose) { Pose = Math.Clamp(pose, 0, Clip.Keys.Count - 1); held = -1; }

        /// <summary>Dragging one slider is one step to undo, however many times it moves.</summary>
        void Remember(int what)
        {
            Changed = true;
            if (what >= 0 && what == held) return;
            held = what;
            undo.Add((Move, Clip.Copy()));
            if (undo.Count > 60) undo.RemoveAt(0);
        }

        public void Set(int channel, float v)
        {
            v = M.Clamp(v, Ch.Min[channel], Ch.Max[channel]);
            if (v == Key.V[channel]) return;
            Remember(channel + Pose * 100);
            Key.V[channel] = v;
            Shoot();
        }

        /// <summary>Moves the picked pose in time. It stays between its neighbours, and the first and last stay at the ends.</summary>
        public void Retime(float at)
        {
            if (Pose == 0 || Pose == Clip.Keys.Count - 1) return;
            at = M.Clamp(at, Clip.Keys[Pose - 1].At + Least, Clip.Keys[Pose + 1].At - Least);
            if (MathF.Abs(at - Key.At) < 1e-4f) return;
            Remember(50 + Pose * 100);
            Key.At = at;
            Shoot();
        }
        const float Least = 0.04f;

        public void Length(float seconds)
        {
            if (MathF.Abs(seconds - Clip.Time) < 1e-4f) return;
            Remember(90000);
            Clip.Time = M.Clamp(seconds, 0.2f, 1.2f);
            Shoot();
        }

        /// <summary>When the body drives off, as a share of the move.</summary>
        public void Drive(float at)
        {
            if (MathF.Abs(at - Clip.Burst) < 1e-4f) return;
            Remember(90001);
            Clip.Burst = M.Clamp(at, 0, 0.8f);
            Shoot();
        }

        /// <summary>A new pose at this moment, shaped like the motion already is there. False when there is no room for one.</summary>
        public bool Add(float at)
        {
            if (Clip.Keys.Count >= 12) return false;
            foreach (KeyPose k in Clip.Keys) if (MathF.Abs(k.At - at) < Least) return false;
            Remember(-1);
            KeyPose n = new KeyPose { At = at };
            Clip.Sample(at, n.V);
            int i = 0;
            while (Clip.Keys[i].At < at) i++;
            Clip.Keys.Insert(i, n);
            Pose = i;
            Shoot();
            return true;
        }

        /// <summary>Takes the picked pose out. The first and last always stay.</summary>
        public bool Remove()
        {
            if (Pose == 0 || Pose == Clip.Keys.Count - 1) return false;
            Remember(-1);
            Clip.Keys.RemoveAt(Pose);
            Pose = Math.Min(Pose, Clip.Keys.Count - 1);
            Shoot();
            return true;
        }

        /// <summary>Puts this move back to the way it came with the game.</summary>
        public void Reset()
        {
            Remember(-1);
            Book.Clips[Move] = MoveBook.Default.Clips[Move].Copy();
            Pose = Math.Min(Pose, Clip.Keys.Count - 1);
            Shoot();
        }

        public void Undo()
        {
            if (undo.Count == 0) return;
            (int move, Clip clip) = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            Book.Clips[move] = clip;
            Move = move;
            Pose = Math.Min(Pose, clip.Keys.Count - 1);
            held = -1;
            Changed = true;
            Shoot();
        }

        /// <summary>Hands over the moves for saving. Further changes do not touch them.</summary>
        public MoveBook Keep() { Changed = false; return Book.Copy(); }

        void Shoot()
        {
            GameSim g = new GameSim(new GameConfig { Seed = 1, Practice = true, OwnBall = true, Home = new[] { Build }, Away = new Build[0], Moves = Book });
            Player p = g.Players[0];
            Ragdoll[] doll = { new Ragdoll() };
            int ticks = 0;
            Reel reel = new Reel();
            bool dunk = MoveBook.IsDunk(Move);
            p.Pos = new Vector3(0, 0, dunk ? 9.5f : 6);
            g.Ball.Pos = p.Pos + new Vector3(-0.3f * p.Hand, 0.9f, -0.3f);
            void Tick()
            {
                g.Tick();
                doll[0].Step(p, g.Ball, g.Time, GameSim.Dt);
                reel.Add(g, doll);
                ticks++;
            }
            g.Human[0] = default(PlayerInput);
            for (int i = 0; i < 40; i++) Tick();
            if (dunk)
            {
                g.Human[0] = new PlayerInput { Move = new Vector2(0, -1), Sprint = true };
                float start = GameSim.Fancy((DunkStyle)(Move - MoveBook.Dribbles)) ? 5.2f : 3.1f;
                for (int i = 0; i < 160 && Court.DistToRim(p.Pos) > start; i++) Tick();
            }
            From = ticks;
            g.Perform(p, Move);
            g.Human[0] = default(PlayerInput);
            Act act = p.Act;
            Up = MathF.Max(1, MathF.Round(p.Lift / GameSim.Dt));
            int to = -1, rest = 0;
            for (int i = 0; i < 260 && rest < 45; i++)
            {
                Tick();
                if (to < 0 && p.Act != act) to = ticks - 1;
                if (p.Act == Act.Free) rest++;
            }
            Film = reel.Last().Frames;
            To = to < 0 ? Film.Length - 1 : to;
        }
    }
}
