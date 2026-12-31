using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using DH.Sim;

/// <summary>Runs the same simulation as the Unity project in a browser tab, so the feel can be tested without the editor.</summary>
public static partial class Bridge
{
    static GameSim g = null!;
    static Seat seat = null!;
    static Ragdoll[] dolls = null!;
    static readonly StringBuilder log = new();

    public static void Main() { }

    [JSExport]
    internal static string Start(int seed, int you, int mate, int foe1, int foe2, int difficulty, int target)
    {
        g = new GameSim(new GameConfig
        {
            Seed = seed, TargetScore = target, Difficulty = (Difficulty)difficulty,
            Home = new[] { Build.Create((Archetype)you), Build.Create((Archetype)mate) },
            Away = new[] { Build.Create((Archetype)foe1), Build.Create((Archetype)foe2) }
        });
        seat = new Seat(0);
        dolls = new Ragdoll[g.Players.Length];
        for (int i = 0; i < dolls.Length; i++) dolls[i] = new Ragdoll();
        log.Clear();
        var s = new StringBuilder("[");
        foreach (Player p in g.Players)
        {
            Build b = p.Build;
            s.Append(p.Id > 0 ? "," : "").Append(CultureInfo.InvariantCulture,
                $"{{\"name\":\"{b.Name}\",\"label\":\"{b.Label}\",\"team\":{p.Team},\"h\":{b.Height},\"w\":{b.Weight},\"ovr\":{(int)b.R.Overall},\"skin\":{b.Skin},\"top\":{b.Top},\"shorts\":{b.Shorts},\"shoes\":{b.Shoes},\"band\":{(b.Headband ? 1 : 0)}}}");
        }
        return s.Append(']').ToString();
    }

    /// <summary>Buttons: 1 sprint, 2 stance, 4 shoot, 8 pass, 16 bounce, 32 lob, 64 screen.</summary>
    [JSExport]
    internal static void Tick(bool person, double mx, double mz, double sx, double sy, double wx, double wz, int b)
    {
        if (person) seat.Apply(g, new PlayerInput
        {
            Move = new Vector2((float)mx, (float)mz), Stick = new Vector2((float)sx, (float)sy), StickWorld = new Vector2((float)wx, (float)wz),
            Sprint = (b & 1) != 0, Stance = (b & 2) != 0, Shoot = (b & 4) != 0, Pass = (b & 8) != 0, Bounce = (b & 16) != 0, Lob = (b & 32) != 0, Screen = (b & 64) != 0
        });
        g.Tick();
        for (int i = 0; i < dolls.Length; i++) dolls[i].Step(g.Players[i], g.Ball, g.Time, GameSim.Dt);
        foreach (SimEvent e in g.Events) log.Append((int)e.Type).Append('|').Append(e.Player).Append('|').Append(e.Power.ToString("0.0", CultureInfo.InvariantCulture)).Append('|').Append(e.Text).Append('\n');
    }

    [JSExport]
    internal static string Events() { string s = log.ToString(); log.Clear(); return s; }

    /// <summary>[ball xyz, holder, phase, possession, needsClear, score0, score1, feedbackAge, controlled] then per player [facing, act, stamina, meter, green, hot, 16 joints].</summary>
    [JSExport]
    internal static double[] State()
    {
        const int head = 11, per = 6 + J.Count * 3;
        var o = new double[head + per * g.Players.Length];
        o[0] = g.Ball.Pos.X; o[1] = g.Ball.Pos.Y; o[2] = g.Ball.Pos.Z;
        o[3] = g.Holder?.Id ?? -1; o[4] = (int)g.Phase; o[5] = g.Possession; o[6] = g.NeedsClear ? 1 : 0;
        o[7] = g.Score[0]; o[8] = g.Score[1]; o[9] = g.Time - g.ShotFeedbackAt; o[10] = seat.Current;
        foreach (Player p in g.Players)
        {
            int k = head + per * p.Id;
            o[k] = p.Facing + p.Spin; o[k + 1] = (int)p.Act; o[k + 2] = p.Stamina; o[k + 3] = p.Meter; o[k + 4] = p.GreenHalf; o[k + 5] = p.Hot ? 1 : 0;
            for (int j = 0; j < J.Count; j++)
            {
                Vector3 v = dolls[p.Id].Pos[j];
                o[k + 6 + j * 3] = v.X; o[k + 7 + j * 3] = v.Y; o[k + 8 + j * 3] = v.Z;
            }
        }
        return o;
    }

    [JSExport]
    internal static string Feedback() => g.ShotFeedback;

    [JSExport]
    internal static string BoxScore()
    {
        var s = new StringBuilder("[");
        foreach (Player p in g.Players)
        {
            Stats t = p.Stats;
            s.Append(p.Id > 0 ? "," : "").Append($"[{t.Pts},{t.Fgm},{t.Fga},{t.Twom},{t.Twoa},{t.Reb},{t.Ast},{t.Stl},{t.Blk},{t.Tov},{t.Dunks},{t.PlusMinus}]");
        }
        return s.Append(']').ToString();
    }
}
