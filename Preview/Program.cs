using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using DH.Sim;

/// <summary>Runs the same simulation as the Unity project in a browser tab, so the feel can be tested without the editor.</summary>
public static partial class Bridge
{
    static GameSim g = null!;
    static Seat seat = null!;
    static Tutorial? tutorial;
    static Reel reel = new();
    static Ragdoll[] dolls = null!;
    static readonly StringBuilder log = new();

    public static void Main() { }

    [JSExport]
    internal static string Start(int seed, string you, int size, string mates, int difficulty, int quarter)
    {
        PlayerSpec me = PlayerSpec.Decode(you) ?? PlayerSpec.New(Archetype.Slasher);
        var c = new GameConfig { Seed = seed, Difficulty = (Difficulty)difficulty, Practice = size == 1, Full = size == 5, QuarterSeconds = quarter };
        Lineup.Fill(c, me.ToBuild(), mates.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(a => (Archetype)int.Parse(a)).ToArray(), size);
        if (c.Practice) c.Away = Array.Empty<Build>();
        tutorial = null; log.Clear();
        return Load(new GameSim(c));
    }

    static string Load(GameSim game)
    {
        g = game;
        reel = new Reel();
        seat = new Seat(0);
        dolls = new Ragdoll[g.Players.Length];
        for (int i = 0; i < dolls.Length; i++) dolls[i] = new Ragdoll();
        return Players();
    }

    [JSExport]
    internal static string Players()
    {
        var s = new StringBuilder("[");
        foreach (Player p in g.Players)
        {
            if (p.Id > 0) s.Append(',');
            Look(s, p.Build, p.Team);
        }
        return s.Append(']').ToString();
    }

    [JSExport]
    internal static string Teach(string you)
    {
        tutorial = new Tutorial(PlayerSpec.Decode(you)!.ToBuild());
        return Load(tutorial.Game);
    }

    [JSExport]
    internal static void SkipLesson() { tutorial!.Skip(); Follow(); }

    /// <summary>[step, count, passed, players in this lesson's game changed]. Step equals the number of lessons once it is over.</summary>
    [JSExport]
    internal static double[] Lesson()
    {
        bool changed = swapped; swapped = false;
        return new double[] { tutorial!.Step, tutorial.Count, tutorial.Passed ? 1 : 0, changed ? 1 : 0 };
    }

    [JSExport]
    internal static string Lessons() => $"[{string.Join(",", Tutorial.Lessons.Select(l => $"{{\"title\":\"{l.Title}\",\"text\":\"{l.Text}\",\"need\":{l.Need}}}"))}]";

    static bool swapped;

    /// <summary>Some lessons start a game of their own.</summary>
    static void Follow()
    {
        if (tutorial == null || tutorial.Game == g) return;
        Load(tutorial.Game);
        swapped = true;
    }

    /// <summary>Adds the finished game, or the shootaround, to the player and returns the new save text with what changed.</summary>
    [JSExport]
    internal static string Finish(string you)
    {
        PlayerSpec s = PlayerSpec.Decode(you)!;
        Progress p = s.Progress;
        Award a = g.Config.Practice ? p.Practice(g.Players[0]) : p.Finish(g, g.Players[0]);
        string near = string.Join(",", Enumerable.Range(0, Progress.Badges.Length).Where(i => Progress.Badges[i].Count(g.Players[0].Stats) > 0).Select(i => BadgeJson(p, i)));
        return $"{{\"spec\":\"{s.Encode()}\",\"xp\":{a.Xp},\"from\":{a.LevelBefore},\"level\":{a.LevelAfter},\"points\":{a.Points},\"into\":{p.Into},\"need\":{Need(p)},\"won\":[{string.Join(",", a.Badges.Select(b => $"\"{b}\""))}],\"badges\":[{near}],\"mvp\":{g.Mvp().Id}}}";
    }

    /// <summary>0 at the top level, where there is nothing left to earn.</summary>
    static int Need(Progress p) => p.Level >= Progress.MaxLevel ? 0 : Progress.Need(p.Level);

    static string BadgeJson(Progress p, int i)
    {
        Badge b = Progress.Badges[i]; int t = p.Tier(i);
        return $"{{\"name\":\"{b.Name}\",\"unit\":\"{b.Unit}\",\"tier\":{t},\"tierName\":\"{Progress.Tiers[t]}\",\"have\":{p.Counts[i]},\"next\":{(t < b.Need.Length ? b.Need[t] : 0)}}}";
    }

    static void Look(StringBuilder s, Build b, int team) => s.Append(CultureInfo.InvariantCulture,
        $"{{\"name\":\"{b.Name}\",\"label\":\"{b.Label}\",\"team\":{team},\"h\":{b.Height},\"w\":{b.Weight},\"ovr\":{(int)b.R.Overall},\"skin\":{b.Skin},\"top\":{b.Top},\"shorts\":{b.Shorts},\"shoes\":{b.Shoes},\"band\":{(b.Headband ? 1 : 0)}}}");

    [JSExport] internal static string Chemistry(string team) => Chem.Describe(team.Split(',').Select(a => (Archetype)int.Parse(a)).ToArray());

    // ---- Locker

    [JSExport] internal static string LoadRoster(string text) => Roster.Decode(text).Encode();
    [JSExport] internal static string NewPlayer(int archetype, int body) => PlayerSpec.New((Archetype)archetype, (BodyType)body).Encode();
    [JSExport] internal static string Rebuild(string spec, int archetype, int body) => PlayerSpec.Decode(spec)!.Rebuild((Archetype)archetype, (BodyType)body).Encode();
    [JSExport] internal static string Fix(string spec) => PlayerSpec.Decode(spec)?.Encode() ?? "";
    [JSExport] internal static string Spend(string spec, int attribute, int by) { PlayerSpec s = PlayerSpec.Decode(spec)!; s.Spend(attribute, by); return s.Encode(); }
    [JSExport] internal static string AutoSpend(string spec) { PlayerSpec s = PlayerSpec.Decode(spec)!; s.AutoSpend(); return s.Encode(); }
    [JSExport] internal static string Lists() => $"{{\"names\":[\"{string.Join("\",\"", PlayerSpec.Names)}\"],\"skins\":[{string.Join(",", PlayerSpec.Skins)}],\"cloth\":[{string.Join(",", PlayerSpec.Cloth)}]}}";

    [JSExport]
    internal static string Describe(string spec)
    {
        PlayerSpec p = PlayerSpec.Decode(spec)!;
        var s = new StringBuilder("{\"look\":");
        Look(s, p.ToBuild(), 0);
        s.Append($",\"left\":{p.Left},\"overall\":{p.Overall},\"height\":[{p.MinHeight},{p.MaxHeight}],\"weight\":[{PlayerSpec.MinWeight},{PlayerSpec.MaxWeight}],\"wingspan\":[{p.MinWingspan},{p.MaxWingspan}],\"attributes\":[");
        for (int i = 0; i < PlayerSpec.Attributes; i++) s.Append(i > 0 ? "," : "").Append($"[{p.Start(i)},{p.Rating(i)},{p.Cap(i)}]");
        Progress g = p.Progress;
        s.Append($"],\"level\":{g.Level},\"into\":{g.Into},\"need\":{Need(g)},\"record\":[{string.Join(",", g.Record)}],\"badges\":[{string.Join(",", Enumerable.Range(0, Progress.Badges.Length).Select(i => BadgeJson(g, i)))}]");
        return s.Append('}').ToString();
    }

    /// <summary>A standing pose for the Locker, in the same layout as one player in State.</summary>
    [JSExport]
    internal static double[] Pose(string spec, double x, double z, double facing, double time)
    {
        var p = new Player { Build = PlayerSpec.Decode(spec)!.ToBuild(), Pos = new Vector3((float)x, 0, (float)z), Facing = (float)facing };
        var j = new Vector3[J.Count];
        Body.Solve(p, new Ball { State = BallState.Loose }, (float)time, j);
        var o = new double[6 + J.Count * 3];
        o[0] = facing;
        for (int i = 0; i < J.Count; i++) { o[6 + i * 3] = j[i].X; o[7 + i * 3] = j[i].Y; o[8 + i * 3] = j[i].Z; }
        return o;
    }

    /// <summary>Buttons: 1 sprint, 2 stance, 4 shoot, 8 pass, 16 bounce, 32 lob, 64 screen, 128 icon pass.</summary>
    [JSExport]
    internal static void Tick(bool person, double mx, double mz, double sx, double sy, double wx, double wz, int b)
    {
        if (person) seat.Apply(g, new PlayerInput
        {
            Move = new Vector2((float)mx, (float)mz), Stick = new Vector2((float)sx, (float)sy), StickWorld = new Vector2((float)wx, (float)wz),
            Sprint = (b & 1) != 0, Stance = (b & 2) != 0, Shoot = (b & 4) != 0, Pass = (b & 8) != 0, Bounce = (b & 16) != 0, Lob = (b & 32) != 0, Screen = (b & 64) != 0, Icon = (b & 128) != 0
        });
        tutorial?.Before();
        g.Tick();
        tutorial?.After();
        for (int i = 0; i < dolls.Length; i++) dolls[i].Step(g.Players[i], g.Ball, g.Time, GameSim.Dt, g.Turned);
        if (person) reel.Add(g, dolls);
        foreach (SimEvent e in g.Events) log.Append((int)e.Type).Append('|').Append(e.Player).Append('|').Append(e.Power.ToString("0.0", CultureInfo.InvariantCulture)).Append('|').Append(e.Text).Append('\n');
        Follow();
    }

    [JSExport]
    internal static string Events() { string s = log.ToString(); log.Clear(); return s; }

    /// <summary>[ball xyz, holder, phase, possession, needsClear, score0, score1, feedbackAge, controlled, turned, quarter, clock, shot clock, fouls0, fouls1, shot in the air] then per player [facing, act, stamina, meter, green, hot, 16 joints].</summary>
    [JSExport]
    internal static double[] State()
    {
        const int head = 18, per = 6 + J.Count * 3;
        var o = new double[head + per * g.Players.Length];
        Vector3 ball = g.World(g.Ball.Pos);
        o[0] = ball.X; o[1] = ball.Y; o[2] = ball.Z;
        o[11] = g.Turned ? 1 : 0; o[12] = g.Quarter; o[13] = g.GameClock; o[14] = g.ShotClock; o[15] = g.TeamFouls[0]; o[16] = g.TeamFouls[1]; o[17] = g.Ball.Shooter >= 0 && g.Ball.State is (BallState.Shot or BallState.Loose) ? 1 : 0;
        o[3] = g.Holder?.Id ?? -1; o[4] = (int)g.Phase; o[5] = g.Possession; o[6] = g.NeedsClear ? 1 : 0;
        o[7] = g.Score[0]; o[8] = g.Score[1]; o[9] = g.Time - g.ShotFeedbackAt; o[10] = seat.Current;
        foreach (Player p in g.Players)
        {
            int k = head + per * p.Id;
            o[k] = g.WorldFacing(p); o[k + 1] = (int)p.Act; o[k + 2] = p.Stamina; o[k + 3] = p.Meter; o[k + 4] = p.GreenHalf; o[k + 5] = p.Hot ? 1 : 0;
            for (int j = 0; j < J.Count; j++)
            {
                Vector3 v = g.World(dolls[p.Id].Pos[j]);
                o[k + 6 + j * 3] = v.X; o[k + 7 + j * 3] = v.Y; o[k + 8 + j * 3] = v.Z;
            }
        }
        return o;
    }

    /// <summary>[name, player to watch] for each highlight so far.</summary>
    [JSExport]
    internal static string Clips() => $"[{string.Join(",", reel.Clips.Select(c => $"[\"{c.Name}\",{c.Star}]"))}]";

    /// <summary>Every frame of a clip end to end, or of the last few seconds for -1.</summary>
    [JSExport]
    internal static double[] Clip(int i) => ((i < 0 ? reel.Last() : reel.Clips[i])?.Frames ?? Array.Empty<float[]>()).SelectMany(f => f.Select(x => (double)x)).ToArray();

    [JSExport]
    internal static string Feedback() => g.ShotFeedback;

    [JSExport]
    internal static string BoxScore()
    {
        var s = new StringBuilder("[");
        foreach (Player p in g.Players)
        {
            Stats t = p.Stats;
            s.Append(p.Id > 0 ? "," : "").Append($"[{t.Pts},{t.Fgm},{t.Fga},{t.Twom},{t.Twoa},{t.Reb},{t.Ast},{t.Stl},{t.Blk},{t.Tov},{t.Dunks},{t.PlusMinus},{t.Ftm},{t.Fta},{t.Fouls}]");
        }
        return s.Append(']').ToString();
    }
}
