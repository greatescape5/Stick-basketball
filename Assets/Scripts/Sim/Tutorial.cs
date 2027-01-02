using System;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// The first session: eight short lessons, each played in a small game of its own kind. The host calls Before and After
    /// around each GameSim.Tick, and rebuilds its figures whenever Game is a different object.
    /// Words in braces are controls; the host swaps in the key or button the person has.
    /// </summary>
    public sealed class Tutorial
    {
        public sealed class Lesson
        {
            public string Title, Text;
            public int Need;
        }

        enum Id { Move, Sprint, Dribble, Shoot, Finish, Pass, Defend, Rebound }

        public static readonly Lesson[] Lessons =
        {
            new Lesson { Title = "Move", Need = 3, Text = "Use {move} to move around." },
            new Lesson { Title = "Sprint", Need = 2, Text = "Hold {sprint} while you move. Sprinting uses up the bar at the bottom left." },
            new Lesson { Title = "Dribble moves", Need = 3, Text = "Use {moves} to cross over and step back." },
            new Lesson { Title = "Jump shot", Need = 2, Text = "Hold {shoot} and let go in the green. Make two from away from the rim." },
            new Lesson { Title = "Layup or dunk", Need = 2, Text = "Drive at the rim and press {up} for a layup. Hold {sprint} as well to dunk, if your player can." },
            new Lesson { Title = "Pass", Need = 3, Text = "Press {pass} to pass. {bounce} is a bounce pass and {lob} is a lob." },
            new Lesson { Title = "Defense", Need = 2, Text = "Stay in front, holding {low} to keep low or {up} to put your hands up. {shoot} steals and {lob} jumps to block. A miss counts too." },
            new Lesson { Title = "Rebound", Need = 2, Text = "Press {lob} as the miss comes down. In games, hold {low} while a shot is up to box out." }
        };

        readonly Build you;
        int seed = 5, before;
        float wait = -1, mateHeld, ballIdle, run;
        bool bounced;
        Act was;

        public GameSim Game { get; private set; }
        public int Step { get; private set; }
        public int Count { get; private set; }
        public bool Finished => Step >= Lessons.Length;
        public Lesson Now => Lessons[Math.Min(Step, Lessons.Length - 1)];
        /// <summary>True for a moment between lessons.</summary>
        public bool Passed => !Finished && Count >= Now.Need;

        public Tutorial(Build you) { this.you = you; Setup(); }

        bool Is(Id id) => Step == (int)id;
        Player Me => Game.Players[0];

        /// <summary>Go to the next lesson without finishing this one.</summary>
        public void Skip()
        {
            if (Finished) return;
            Step++;
            if (!Finished) Setup();
        }

        void Setup()
        {
            Count = 0; wait = -1; mateHeld = ballIdle = run = 0;
            bool solo = Step <= (int)Id.Finish;
            // The first five lessons carry on in the same game.
            if (Game == null || !solo)
            {
                GameConfig c = new GameConfig { Seed = seed++, Practice = !Is(Id.Defend), MakeItTakeIt = true, TargetScore = int.MaxValue, Difficulty = Difficulty.Rookie };
                c.Home = Is(Id.Pass) ? new[] { you, Build.Create(Archetype.Sharpshooter) } : new[] { you };
                c.Away = Is(Id.Defend) ? new[] { Beginner() } : new Build[0];
                Game = new GameSim(c);
            }
            if (Is(Id.Defend)) Game.CheckTo(1);
            if (Is(Id.Rebound)) { Game.TossMiss(); bounced = false; }
            before = Tally();
            was = Me.Act;
        }

        /// <summary>An opponent who misses a lot, so the defense lesson does not drag.</summary>
        static Build Beginner()
        {
            Build b = Build.Create(Archetype.TwoWay);
            b.R.Layup = b.R.Mid = b.R.Three = b.R.Dunk = 10;
            b.R.Handles = b.R.Speed = b.R.Strength = 45;
            return b;
        }

        /// <summary>What the current lesson counts, for the ones that read the box score.</summary>
        int Tally()
        {
            Stats s = Me.Stats;
            return Is(Id.Shoot) ? s.Fgm - s.Layups - s.Dunks : Is(Id.Finish) ? s.Layups + s.Dunks : Is(Id.Defend) ? s.Stl + Misses(Game.Players[1].Stats) : 0;
        }

        /// <summary>A blocked shot is a miss too.</summary>
        int Misses(Stats s) => s.Fga - s.Fgm - (Game.Ball.ShotLive ? 1 : 0);

        public void Before()
        {
            if (!Is(Id.Pass)) return;
            // The teammate catches, waits a moment and throws it back.
            Player m = Game.Players[1];
            mateHeld = Game.Holder == m ? mateHeld + GameSim.Dt : 0;
            Game.Human[1] = new PlayerInput { Pass = mateHeld > 0.6f && mateHeld % 0.5f < 0.1f };
        }

        public void After()
        {
            if (Finished) return;
            if (wait >= 0)
            {
                wait += GameSim.Dt;
                if (wait < 1.4f) return;
                wait = -1;
                if (Passed) { Skip(); return; }
                if (Is(Id.Defend)) Game.CheckTo(1);
                if (Is(Id.Rebound)) { Game.TossMiss(); bounced = false; }
                before = Tally();
                return;
            }

            int had = Count;
            switch ((Id)Step)
            {
                case Id.Move: Run(Me.Speed, 1.5f); break;
                case Id.Sprint: Run(Me.Sprinting ? Me.Speed : 0, 4); break;
                case Id.Dribble: if (Me.Act == Act.Dribble && was != Act.Dribble) Count++; break;
                case Id.Pass:
                    foreach (SimEvent e in Game.Events) if (e.Type == Ev.Catch && e.Player == 1) Count++;
                    break;
                case Id.Rebound:
                    foreach (SimEvent e in Game.Events)
                    {
                        if (e.Type == Ev.Bounce && Game.Holder == null) bounced = true;
                        if (e.Type != Ev.Rebound) continue;
                        if (!bounced) Count++;
                        wait = 0;
                    }
                    ballIdle = Game.Holder == null ? ballIdle + GameSim.Dt : 0;
                    if (wait < 0 && (bounced || ballIdle > 5)) { wait = 0; ballIdle = 0; }
                    break;
                default:
                    int now = Tally();
                    if (now > before) { Count++; before = now; if (Is(Id.Defend)) wait = 0; }
                    break;
            }
            was = Me.Act;
            if (Count > had && Passed) wait = 0;
        }

        /// <summary>One step of the lesson for every few metres covered, in any direction.</summary>
        void Run(float speed, float metres)
        {
            run += speed * GameSim.Dt;
            if (run < metres) return;
            run = 0;
            Count++;
        }
    }
}
