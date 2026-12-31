using System;
using System.Collections.Generic;
using System.Globalization;

namespace DH.Sim
{
    public sealed class Badge
    {
        public string Name, Unit;
        public int[] Need;        // Bronze, Silver, Gold, Hall of Fame
        public int[] Lifts;       // attributes it raises, by index in PlayerSpec.Names
        public Func<Stats, int> Count;
    }

    /// <summary>What one game added to a player, for the post-game screen.</summary>
    public sealed class Award
    {
        public int Xp, LevelBefore, LevelAfter;
        public readonly List<string> Badges = new List<string>();
        public int Points => (LevelAfter - LevelBefore) * Progress.PointsPerLevel;
    }

    /// <summary>
    /// Experience, badges and records for one made player. Every number here is a first guess to tune once people have played.
    /// The game keeps it on the PC for now, so it can be edited there; the server has to do this sum itself before online play counts.
    /// </summary>
    public sealed class Progress
    {
        public const int MaxLevel = 35, PointsPerLevel = 4, BoostPerTier = 2, Modes = 3, RecordSize = 5;
        const int PracticeCap = 50;

        public static readonly string[] Tiers = { "None", "Bronze", "Silver", "Gold", "Hall of Fame" };
        public static readonly string[] ModeNames = { "2v2", "3v3", "5v5" };
        public static readonly Badge[] Badges =
        {
            new Badge { Name = "Deep Range", Unit = "threes", Need = new[] { 50, 150, 400, 1000 }, Lifts = new[] { 3 }, Count = s => s.Twom },
            new Badge { Name = "Rim Rocker", Unit = "dunks", Need = new[] { 40, 120, 320, 800 }, Lifts = new[] { 1 }, Count = s => s.Dunks },
            new Badge { Name = "Soft Touch", Unit = "layups", Need = new[] { 40, 120, 320, 800 }, Lifts = new[] { 0 }, Count = s => s.Layups },
            new Badge { Name = "Ankle Taker", Unit = "ankles taken", Need = new[] { 25, 75, 200, 500 }, Lifts = new[] { 4 }, Count = s => s.Ankles },
            new Badge { Name = "Dime Dropper", Unit = "assists", Need = new[] { 40, 120, 320, 800 }, Lifts = new[] { 5 }, Count = s => s.Ast },
            new Badge { Name = "Glass Eater", Unit = "rebounds", Need = new[] { 75, 225, 600, 1500 }, Lifts = new[] { 10, 11 }, Count = s => s.Reb },
            new Badge { Name = "Pickpocket", Unit = "steals", Need = new[] { 25, 75, 200, 500 }, Lifts = new[] { 8 }, Count = s => s.Stl },
            new Badge { Name = "Swatter", Unit = "blocks", Need = new[] { 25, 75, 200, 500 }, Lifts = new[] { 9 }, Count = s => s.Blk }
        };

        public int Xp;
        public readonly int[] Counts = new int[Badges.Length];
        /// <summary>Per mode: wins, losses, points, rebounds, assists. CPU games only until online play exists.</summary>
        public readonly int[] Record = new int[Modes * RecordSize];

        // ---------------------------------------------------------------- levels

        /// <summary>Experience to get from this level to the next.</summary>
        public static int Need(int level) => 300 + 40 * (level - 1);

        public int Level { get { Where(out int l, out _); return l; } }
        /// <summary>Experience earned inside the current level.</summary>
        public int Into { get { Where(out _, out int x); return x; } }

        void Where(out int level, out int into)
        {
            level = 1; into = Xp;
            while (level < MaxLevel && into >= Need(level)) into -= Need(level++);
        }

        // ---------------------------------------------------------------- badges

        public int Tier(int badge)
        {
            int t = 0;
            foreach (int n in Badges[badge].Need) if (Counts[badge] >= n) t++;
            return t;
        }

        /// <summary>What badges add to an attribute, on top of its cap.</summary>
        public int Boost(int attribute)
        {
            int b = 0;
            for (int i = 0; i < Badges.Length; i++) if (Array.IndexOf(Badges[i].Lifts, attribute) >= 0) b += Tier(i) * BoostPerTier;
            return b;
        }

        // ---------------------------------------------------------------- after a game

        /// <summary>Count a finished game. Call once. CPU games pay less than online ones will, and less again on easier levels.</summary>
        public Award Finish(GameSim g, Player p)
        {
            Stats s = p.Stats;
            bool won = g.Winner == p.Team;
            float raw = (won ? 150 : 50) + s.Pts * (g.Config.Full ? 8 : 15) + s.Ast * 20 + (s.Stl + s.Blk) * 18 + s.Reb * 8 + s.Highlights * 25;
            float share = g.Config.Difficulty == Difficulty.Rookie ? 0.4f : g.Config.Difficulty == Difficulty.Pro ? 0.6f : 0.75f;
            int size = g.Config.Home.Length, at = (size == 2 ? 0 : size == 3 ? 1 : 2) * RecordSize;
            Record[at + (won ? 0 : 1)]++;
            Record[at + 2] += s.Pts; Record[at + 3] += s.Reb; Record[at + 4] += s.Ast;
            Award a = new Award();
            for (int i = 0; i < Badges.Length; i++)
            {
                int was = Tier(i);
                Counts[i] += Badges[i].Count(s);
                if (Tier(i) > was) a.Badges.Add(Badges[i].Name + ": " + Tiers[Tier(i)]);
            }
            return Earn(a, (int)raw * share);
        }

        /// <summary>Shootaround pays a little for makes, up to a limit, and never counts toward badges or records.</summary>
        public Award Practice(Player p) => Earn(new Award(), Math.Min(PracticeCap, p.Stats.Fgm * 2));

        Award Earn(Award a, float xp)
        {
            a.LevelBefore = Level;
            a.Xp = (int)MathF.Round(xp);
            Xp += a.Xp;
            a.LevelAfter = Level;
            return a;
        }

        // ---------------------------------------------------------------- saving

        public string Encode() => Xp + "/" + string.Join(",", Counts) + "/" + string.Join(",", Record);

        public static Progress Decode(string s)
        {
            Progress p = new Progress();
            string[] f = (s ?? "").Split('/');
            if (f.Length != 3) return p;
            int.TryParse(f[0], NumberStyles.None, CultureInfo.InvariantCulture, out p.Xp);
            p.Xp = Math.Min(p.Xp, 10000000);
            Read(f[1], p.Counts);
            Read(f[2], p.Record);
            return p;
        }

        // Whole positive numbers only; anything else reads as zero.
        static void Read(string s, int[] into)
        {
            string[] v = s.Split(',');
            for (int i = 0; i < into.Length && i < v.Length; i++) { int.TryParse(v[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n); into[i] = Math.Min(n, 10000000); }
        }
    }
}
