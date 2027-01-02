using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DH.Sim;

// Plain console checks, so they run with nothing but the .NET SDK:  dotnet run -c Release --project Tests
int failed = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}  {detail}");
    if (!ok) failed++;
}

static GameConfig Cfg(int seed, Difficulty d = Difficulty.Pro, int size = 2)
{
    var r = new Rng(seed * 7 + 3);
    Archetype A() => (Archetype)(int)r.Range(0, 7.99f);
    return new GameConfig { Seed = seed, Difficulty = d, Home = Enumerable.Range(0, size).Select(_ => Build.Create(A())).ToArray(), Away = Enumerable.Range(0, size).Select(_ => Build.Create(A())).ToArray() };
}

// --- clothes: every piece loads, fits every build of both bodies, and swings a little without ever running away
{
    string dir = AppContext.BaseDirectory;
    while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir, "Assets"))) dir = System.IO.Path.GetDirectoryName(dir);
    string bad = ""; int seen = 0; float shirt = 1.02f;
    foreach (string name in Wardrobe.Tops.Concat(Wardrobe.Bottoms).Concat(Wardrobe.Socks))
    {
        byte[] file = System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir!, "Assets/Resources/Clothes", Wardrobe.File(name) + ".bytes"));
        // A download without Git LFS has only pointers to the files, which is not what this is checking.
        if (file[0] == 'v') { seen++; continue; }
        var g = new Garment(file);
        for (int k = 0; k < 8; k++)
        {
            g.Fit(k > 3, k % 4 == 1 ? 1 : 0, k % 4 == 2 ? 1 : 0, k % 4 == 3 ? 1 : 0, shirt, out var p, out var n, out var t);
            bool ok = t.Length > 300 && t.All(i => i < g.Count) && p.All(v => v.Length() < 2.2f) && n.All(v => MathF.Abs(v.Length() - 1) < 0.01f);
            for (int i = 0; i < g.Count && ok; i++) { int w = 0; for (int c = 0; c < 4; c++) { w += g.WeightOf[k / 4][i * 4 + c]; ok &= g.BoneOf[k / 4][i * 4 + c] < g.Bones.Length; } ok &= w == 255; }
            if (!ok) bad += name + " ";
        }
        seen++;
    }
    Check("every piece of clothing fits every build", bad == "" && seen == 21, bad == "" ? seen + " pieces" : bad);

    // Bones of someone 1.98 m tall, only as exact as this needs.
    var rest = new Vector3[B.Count];
    for (int i = 0; i < B.Count; i++) rest[i] = new Vector3(i % 2 == 0 ? -0.1f : 0.1f, 1.05f, 0);
    rest[B.ArmL] = new Vector3(-0.19f, 1.62f, 0); rest[B.ArmR] = new Vector3(0.19f, 1.62f, 0); rest[B.ForeL] = new Vector3(-0.4f, 1.42f, 0); rest[B.ForeR] = new Vector3(0.4f, 1.42f, 0);
    rest[B.ShinL].Y = rest[B.ShinR].Y = 0.56f; rest[B.FootL].Y = rest[B.FootR].Y = 0.1f;
    var rig = new Rig(rest, 1.98f, Build.Create(Archetype.Slasher)); var cloth = new Cloth(rest, 1);
    void Put(Vector3 by) { for (int i = 0; i < B.Driven; i++) { rig.Pos[i] = rest[i] + by; rig.Turn[i] = Quaternion.Identity; } }
    Vector3 at = Vector3.Zero; float dt = 1 / 60f, most = 0;
    for (int i = 0; i < 120; i++) { Put(at); cloth.Move(rig, dt); }
    float still = cloth.Swing.Max(s => s.Length());
    for (int i = 0; i < 90; i++) { at.Z += 6.5f * dt; Put(at); cloth.Move(rig, dt); most = MathF.Max(most, cloth.Swing.Max(s => s.Length())); }
    float trail = cloth.Swing[Cloth.Body].Z, before = cloth.Swing[Cloth.Body].Z;
    cloth.Move(rig, 0); bool paused = cloth.Swing[Cloth.Body].Z == before;
    for (int i = 0; i < 3; i++) { Put(at); cloth.Move(rig, dt); }
    float stop = cloth.Swing[Cloth.Body].Z;
    for (int i = 0; i < 90; i++) { Put(at); cloth.Move(rig, dt); }
    float settled = cloth.Swing.Max(s => s.Length());
    at += new Vector3(5, 0, 0); Put(at); cloth.Move(rig, dt);
    bool cut = cloth.Swing.All(s => s == Vector3.Zero);
    Check("cloth trails a run, carries on at a stop, then settles", still < 0.001f && trail < -0.004f && stop > 0.004f && settled < 0.002f && most <= Cloth.Most, $"{trail * 100:0.0} cm behind, {stop * 100:0.0} cm past, {most * 100:0.0} cm at most, {settled * 1000:0.0} mm after a while, {still * 1000:0.0} mm standing");
    Check("cloth holds still in a pause and does not stretch across a cut", paused && cut);
    // The same swing at any frame rate.
    float After(int fps) { var c = new Cloth(rest, 1); Vector3 v = Vector3.Zero; Put(v); c.Move(rig, 1f / fps); for (int i = 0; i < fps / 2; i++) { v.Z += 5f / fps; Put(v); c.Move(rig, 1f / fps); } return c.Swing[Cloth.Body].Z; }
    Check("cloth moves the same at 30 and 144 frames a second", MathF.Abs(After(30) - After(144)) < 0.002f, $"{After(30) * 100:0.00} and {After(144) * 100:0.00} cm");
}

// --- ball physics
{
    int Drop(Vector3 aim)
    {
        var b = new Ball();
        b.Launch(BallState.Shot, new Vector3(0, 2.5f, 6), Ball.Arc(new Vector3(0, 2.5f, 6), aim, 4.8f, out _));
        int n = 0;
        for (int i = 0; i < 240; i++) if (b.Fly(GameSim.Dt, (_, __) => { })) n++;
        return n;
    }
    Check("a shot aimed at the middle of the rim drops once", Drop(Court.Rim) == 1);
    Check("a shot aimed at the front iron stays out", Drop(Court.Rim + new Vector3(0, 0, 0.3f)) == 0);
    var f = new Ball();
    f.Launch(BallState.Loose, new Vector3(0, 1, 5), new Vector3(30, 4, 0));
    bool inside = true;
    for (int i = 0; i < 600; i++) { f.Fly(GameSim.Dt, (_, __) => { }); inside &= MathF.Abs(f.Pos.X) <= Court.FenceX && f.Pos.Y >= 0.1f; }
    Check("the fence keeps the ball in play", inside);
}

// --- the ball is a real object: spin, grip, rolling, and nothing but the release decides a shot
{
    Ball Throw(float back, int ticks)
    {
        var b = new Ball(); var v = new Vector3(0, 0, 3);
        b.Launch(BallState.Loose, new Vector3(0, 1.5f, 2), v, Ball.Back(v, back));
        for (int i = 0; i < ticks; i++) b.Fly(GameSim.Dt, (_, _) => { });
        return b;
    }
    float held = Throw(25, 45).Vel.Z, ran = Throw(-25, 45).Vel.Z;
    Check("backspin checks up off the floor and topspin runs on", held < 2 && ran > 2.5f, $"{held:0.0} and {ran:0.0} m/s after the bounce");
    var roll = Throw(0, 260); float slip = (roll.Vel + Vector3.Cross(roll.Spin, new Vector3(0, -Court.BallR, 0))).Length();
    Check("a loose ball ends up rolling without sliding", roll.Pos.Y < 0.121f && roll.Vel.Length() > 0.2f && slip < 0.02f, $"{roll.Vel.Length():0.0} m/s, slipping {slip:0.00}");
    var r = new Rng(12); int gains = 0, green = 0, n = 0;
    float Energy(Ball b) => b.Vel.LengthSquared() / 2 + M.G * b.Pos.Y + b.Spin.LengthSquared() * Court.BallR * Court.BallR / 3;
    for (int k = 0; k < 300; k++)
    {
        var b = new Ball(); b.Launch(BallState.Loose, new Vector3(r.Range(-1, 1), r.Range(2.5f, 4), r.Range(0, 2)), new Vector3(r.Range(-5, 5), r.Range(-5, 5), r.Range(-8, 2)), new Vector3(r.Range(-20, 20), r.Range(-20, 20), r.Range(-20, 20)));
        float e = Energy(b);
        for (int i = 0; i < 200; i++) { b.Fly(GameSim.Dt, (_, _) => { }); float now = Energy(b); if (now > e + 0.6f) gains++; e = now; }
    }
    Check("bouncing never makes energy", gains == 0, $"{gains}");
    for (float a = -1.3f; a <= 1.3f; a += 0.1f) for (float d = 3.5f; d < 9; d += 0.5f)
    {
        var from = new Vector3(MathF.Sin(a) * d, 2.7f, MathF.Cos(a) * d); var v = Ball.Arc(from, Court.Rim, Court.RimY + 0.95f + d * 0.14f, out _); var b = new Ball();
        v += v * r.Range(-0.002f, 0.002f) + M.Right(M.Yaw(v)) * v.Length() * r.Range(-0.002f, 0.002f);
        b.Launch(BallState.Shot, from, v, Ball.Back(v, 18)); bool inn = false; for (int i = 0; i < 200; i++) inn |= b.Fly(GameSim.Dt, (_, _) => { }); n++; if (inn) green++;
    }
    Check("a green release drops from everywhere", green == n, $"{green} of {n}");
}

// --- momentum, and going after loose balls
{
    GameSim Alone()
    {
        var g = new GameSim(new GameConfig { Practice = true, Home = new[] { Build.Create(Archetype.TwoWay) }, Away = new Build[0] });
        g.Ball.Launch(BallState.Loose, new Vector3(7, 0.12f, 12), default); g.Players[0].Pos = new Vector3(0, 0, 10); return g;
    }
    float Until(GameSim g, Vector2 move, Func<Player, bool> done) { float t = 0; while (!done(g.Players[0]) && t < 3) { g.Human[0] = new PlayerInput { Move = move, Sprint = true }; g.Ball.Pos = new Vector3(7, 0.12f, 12); g.Tick(); t += GameSim.Dt; } return t; }
    var g = Alone(); var p = g.Players[0];
    float start = Until(g, -Vector2.UnitY, q => q.Vel.Z < -5.5f), from = p.Pos.Z; bool dug = false;
    float stop = Until(g, Vector2.UnitY, q => { dug |= q.Dig > 0.5f; return q.Vel.Z >= 0; }), slid = from - p.Pos.Z, back = Until(g, Vector2.UnitY, q => q.Vel.Z > 4);
    Check("a sprinter needs time to start, and plants a foot to turn back", start is > 0.3f and < 0.9f && dug && stop is > 0.1f and < 0.4f && slid > 0.3f && back > 0.15f, $"{start:0.00} s to speed, {stop:0.00} s and {slid:0.0} m to stop, {back:0.00} s back to speed");

    (bool, float, float, float, float) Fetch(Vector3 at, Vector3 vel)
    {
        var g = new GameSim(new GameConfig { Seed = 3 }); while (g.Phase != Phase.Live) g.Tick();
        for (int i = 1; i < 4; i++) g.Players[i].Pos = new Vector3(-7, 0, 1 + 3 * i);
        var p = g.Players[0]; p.Pos = new Vector3(3, 0, 6); p.Vel = default; p.Facing = 0; var doll = new Ragdoll(); float low = 9, gap = 9, tip = 0, back = 0;
        g.Ball.Launch(BallState.Loose, p.Pos + at, vel); g.Ball.Shooter = g.Ball.Passer = -1;
        for (int i = 0; i < 90 && g.Ball.State == BallState.Loose; i++)
        {
            g.Human[0] = default(PlayerInput); var was = g.Ball.Pos; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt);
            low = MathF.Min(low, doll.Pos[J.Neck].Y / p.Build.Height); tip = MathF.Max(tip, M.Flat(doll.Pos[J.Neck] - doll.Pos[J.Pelvis]).Length());
            back = MathF.Max(back, -Vector3.Dot(Vector3.Normalize(doll.Pos[J.Neck] - doll.Pos[J.Pelvis]), p.Forward));
            gap = MathF.Min((doll.Pos[J.HaL] - was).Length(), (doll.Pos[J.HaR] - was).Length()) - Court.BallR;
        }
        return (g.Holder == p, low, tip, gap, back);
    }
    var floor = Fetch(new Vector3(0.2f, 0.12f, 0.7f), default); var wide = Fetch(new Vector3(0.8f, 1.3f, 0.5f), new Vector3(0, 2, 0)); var high = Fetch(new Vector3(0, 3.6f, 0.5f), default);
    var behind = Fetch(new Vector3(0.1f, 0.12f, -0.8f), default);
    Check("players turn round for a ball behind them instead of bending backwards", behind.Item1 && behind.Item5 < 0.25f, $"leaning back {behind.Item5:0.00}");
    Check("players bend down for a ball on the floor", floor.Item1 && floor.Item2 < 0.66f && floor.Item4 < 0.2f, $"neck down to {floor.Item2:0.00} of height, hand {floor.Item4:0.00} m from it");
    Check("players lean out for a ball beside them", wide.Item1 && wide.Item3 > 0.2f && wide.Item4 < 0.2f, $"leaning {wide.Item3:0.00} m, hand {wide.Item4:0.00} m from it");
    Check("players reach up for a ball overhead", high.Item1 && high.Item2 > 0.75f && high.Item4 < 0.2f, $"hand {high.Item4:0.00} m from it");
}

// --- the jump for a rebound: load up, drive up, and bring the arms down
{
    var g = new GameSim(new GameConfig { Practice = true, Home = new[] { Build.Create(Archetype.GlassCleaner) }, Away = new Build[0] });
    var p = g.Players[0]; var doll = new Ragdoll(); p.Pos = new Vector3(0, 0, 3); p.Facing = MathF.PI;
    void Tick(bool lob) { g.Human[0] = new PlayerInput { Lob = lob }; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt); }
    Vector3 away = new Vector3(6, 0.12f, 12); g.Ball.Launch(BallState.Loose, away, default);
    for (int i = 0; i < 30; i++) Tick(false);
    float hips = doll.Pos[J.Pelvis].Y, dip = 9, back = 0, off = -1, high = 0, time = 0, top = 0;
    // A ball far overhead that nobody reaches, so only the jump moves the arms.
    g.Ball.Launch(BallState.Loose, p.Pos + new Vector3(0, 4.6f, 1.6f), default); g.Ball.Shooter = 0;
    for (int i = 0; i < 90; i++)
    {
        g.Ball.Pos = p.Pos + new Vector3(0, 4.6f, 1.6f); g.Ball.Vel = default; Tick(i == 0); time += GameSim.Dt; top = MathF.Max(top, p.Pos.Y);
        if (off < 0 && p.Airborne) off = time;
        if (off < 0) { dip = MathF.Min(dip, doll.Pos[J.Pelvis].Y); back = MathF.Max(back, -Vector3.Dot(doll.Pos[J.HaR] - doll.Pos[J.Pelvis], p.Forward)); }
        if (doll.Pos[J.HaR].Y > doll.Pos[J.Head].Y) high += GameSim.Dt;
    }
    Check("jumpers bend their knees and swing their arms back first", off is > 0.12f and < 0.32f && hips - dip > 0.08f && back > 0.1f, $"{off:0.00} s to leave the floor, hips drop {hips - dip:0.00} m, hands {back:0.00} m behind");
    Check("arms come down before the landing", top > 0.5f && high is > 0.15f and < 0.55f, $"overhead for {high:0.00} s");

    var two = new GameSim(new GameConfig { Seed = 3 }); while (two.Phase != Phase.Live) two.Tick();
    var me = two.Players[0]; for (int i = 1; i < 4; i++) two.Players[i].Pos = new Vector3(-7, 0, 1 + 3 * i);
    me.Pos = new Vector3(3, 0, 6); me.Vel = default; two.Ball.Launch(BallState.Loose, me.Pos + new Vector3(0, 3.6f, 0.3f), default); two.Ball.Shooter = 2; bool jumped = false, kept = true; int had = 0;
    // Mashing the button the whole way through.
    for (int i = 0; i < 120 && had < 20; i++) { two.Human[0] = new PlayerInput { Lob = i % 8 < 4 }; two.Tick(); jumped |= me.Act == Act.Jump; if (two.Holder == me) had++; else if (had > 0) kept = false; }
    Check("the lob button goes up for a rebound, and never throws it away", jumped && had == 20 && kept, $"held {had} ticks");
}

// --- same seed, same game
{
    string Run()
    {
        var g = new GameSim(Cfg(5));
        for (int i = 0; i < 6000; i++) g.Tick();
        return $"{g.Score[0]}-{g.Score[1]} {g.Ball.Pos} {g.Players[2].Pos}";
    }
    Check("a game replays exactly from its seed", Run() == Run());
}

// --- the skinned body keeps its shape and its hands on the ball
{
    // Where DH_Body_M's bones rest, in the order of B.Names.
    float[] n = { 0f, 1.103f, 0.004f, 0f, 1.197f, -0.031f, 0f, 1.271f, -0.020f, 0f, 1.344f, -0.028f, 0f, 1.730f, 0.011f, 0f, 1.831f, 0.049f, -0.025f, 1.654f, 0.029f, 0.025f, 1.654f, 0.029f, -0.187f, 1.623f, 0.020f, 0.187f, 1.623f, 0.020f, -0.372f, 1.407f, 0.023f, 0.372f, 1.407f, 0.023f, -0.528f, 1.255f, 0.246f, 0.528f, 1.255f, 0.246f, -0.121f, 1.096f, -0.007f, 0.121f, 1.096f, -0.007f, -0.163f, 0.599f, 0.030f, 0.163f, 0.599f, 0.030f, -0.221f, 0.094f, 0.009f, 0.221f, 0.094f, 0.009f, -0.560f, 1.211f, 0.359f, 0.560f, 1.211f, 0.359f, -0.578f, 1.197f, 0.339f, 0.578f, 1.197f, 0.339f, -0.589f, 1.177f, 0.296f, 0.589f, 1.177f, 0.296f };
    var rest = Enumerable.Range(0, B.Count).Select(i => new Vector3(n[i * 3], n[i * 3 + 1], n[i * 3 + 2])).ToArray();
    // Where DH_Body_F's do. Her legs are shorter for her height.
    float[] w = { 0f, 0.997f, 0.022f, 0f, 1.076f, -0.027f, 0f, 1.147f, -0.004f, 0f, 1.245f, 0.009f, 0f, 1.579f, 0f, 0f, 1.697f, 0.042f, -0.027f, 1.502f, 0.028f, 0.027f, 1.502f, 0.028f, -0.160f, 1.483f, 0.023f, 0.160f, 1.483f, 0.023f, -0.339f, 1.285f, 0.032f, 0.339f, 1.285f, 0.032f, -0.486f, 1.117f, 0.239f, 0.486f, 1.117f, 0.239f, -0.106f, 0.983f, 0.017f, 0.106f, 0.983f, 0.017f, -0.150f, 0.551f, 0.051f, 0.150f, 0.551f, 0.051f, -0.185f, 0.093f, 0.020f, 0.185f, 0.093f, 0.020f, -0.516f, 1.069f, 0.339f, 0.516f, 1.069f, 0.339f, -0.532f, 1.057f, 0.319f, 0.532f, 1.057f, 0.319f, -0.543f, 1.042f, 0.279f, 0.543f, 1.042f, 0.279f };
    var restF = Enumerable.Range(0, B.Count).Select(i => new Vector3(w[i * 3], w[i * 3 + 1], w[i * 3 + 2])).ToArray();
    // Standing around, as in the Locker, and then into a low stance or a jump.
    {
        float knee = 0, back = 0, lift = 0, room = 9, snap = 0, ease = 0;
        float Bent(Vector3 a, Vector3 b) => MathF.Acos(M.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1)) * 180 / MathF.PI;
        foreach (bool female in new[] { false, true })
            foreach (float tall in new[] { 1.65f, 1.85f, 2.08f })
                foreach (float load in new[] { 0, 0.1f, 0.14f, 0.2f })
                {
                    var p = new Player { Build = Build.Create(Archetype.Slasher) }; p.Build.Height = tall; p.Build.Wingspan = tall * 1.04f; p.Build.Weight = tall * tall * 24; p.Build.Female = female;
                    var at = female ? restF : rest; var r = new Rig(at, female ? 1.85f : 1.98f, p.Build); var doll = new Ragdoll(); var b = new Ball { State = BallState.Loose, Pos = new Vector3(9, 0, 9) };
                    void Step(int t) { doll.Step(p, b, t * GameSim.Dt, GameSim.Dt); r.Solve(doll.Pos, 0, b.Pos); }
                    for (int t = 0; t < 30; t++) Step(t);
                    knee = MathF.Max(knee, Bent(r.Pos[B.ShinL] - r.Pos[B.ThighL], r.Pos[B.FootL] - r.Pos[B.ShinL])); back = MathF.Max(back, Bent(r.Pos[B.Neck] - r.Pos[B.Hips], Vector3.UnitY));
                    lift = MathF.Max(lift, MathF.Abs(r.Pos[B.FootL].Y - at[B.FootL].Y * r.Scale - Rig.Sole)); room = MathF.Min(room, (r.Pos[B.ThighL].X - r.Pos[B.HandL].X) / tall);
                    if (load > 0) { p.Set(Act.Jump, 1); p.Load = load; p.JumpH = 0.7f; } else p.Stance = true;
                    for (int t = 30; t < 90 && p.T <= load * 0.72f; t++) { float was = r.Pos[B.Hips].Y; if (t == 60) p.Stance = false; Step(t); float went = MathF.Abs(was - r.Pos[B.Hips].Y); if (load > 0) { snap = MathF.Max(snap, went); p.T += GameSim.Dt; } else ease = MathF.Max(ease, went); }
                }
        Check("players stand up straight", knee < 25 && back < 3, $"knees bent {knee:0} degrees, back tipped {back:0.0}");
        Check("men and women of any height stand on the floor", lift < 0.005f, $"soles at most {100 * lift:0.0} cm off");
        Check("hanging hands stay outside the shorts", room > 0.075f, $"wrist {room:0.000} of height out from the hip joint");
        Check("nobody snaps into a jump, or in or out of a stance", snap < 0.06f && ease < 0.05f, $"hips move {100 * snap:0.0} cm a frame at most loading a jump, {100 * ease:0.0} cm for a stance");
    }
    // Gathering for a dunk, the hands come down past the knees and never through them.
    {
        int through = 0, all = 0; float deep = 9; string where = "";
        foreach (bool female in new[] { false, true })
            foreach (float tall in new[] { 1.78f, 2f })
            {
                var b = Build.Create(Archetype.Slasher); b.Height = tall; b.Wingspan = tall * 1.04f; b.Weight = tall * tall * 24; b.Female = female;
                var at = female ? restF : rest; var r = new Rig(at, female ? 1.85f : 1.98f, b); var lab = new MoveLab(MoveBook.Default, b); var j = new Vector3[J.Count];
                for (int m = 0; m < MoveBook.Size; m++)
                {
                    if (!MoveBook.IsDunk(m)) continue;
                    lab.Open(m);
                    for (int i = lab.From + 1; i < lab.To; i++)
                    {
                        if (lab.When(i) < 0.1f || lab.When(i) > 0.6f) continue;
                        float[] f = lab.Film[i]; for (int k = 0; k < J.Count; k++) j[k] = new Vector3(f[6 + k * 3], f[7 + k * 3], f[8 + k * 3]);
                        r.Solve(j, f[3], new Vector3(f[0], f[1], f[2])); float gap = 9;
                        for (int h = 0; h < 2; h++)
                        {
                            Vector3 wrist = r.Pos[B.HandL + h], tip = wrist + Vector3.Transform((at[B.MiddleL + h] - at[B.HandL + h]) * 1.35f * r.Scale, r.Turn[B.HandL + h]);
                            float Off(int x, int y, float thick) { Ragdoll.Nearest(wrist, tip, r.Pos[x], r.Pos[y], out float u, out float v); return (Vector3.Lerp(wrist, tip, u) - Vector3.Lerp(r.Pos[x], r.Pos[y], v)).Length() - thick * r.Scale; }
                            for (int l = 0; l < 2; l++) gap = MathF.Min(gap, MathF.Min(Off(B.ThighL + l, B.ShinL + l, 0.095f), Off(B.ShinL + l, B.FootL + l, 0.075f)));
                            // The forearm too, until it goes under the leg on purpose.
                            wrist = r.Pos[B.ForeL + h]; tip = r.Pos[B.HandL + h];
                            if (lab.When(i) < 0.36f && GameSim.Fancy((DunkStyle)(m - MoveBook.Dribbles))) for (int l = 0; l < 2; l++) gap = MathF.Min(gap, MathF.Min(Off(B.ThighL + l, B.ShinL + l, 0.115f), Off(B.ShinL + l, B.FootL + l, 0.095f)));
                        }
                        all++; if (gap < -0.02f) through++; if (gap < deep) { deep = gap; where = $"{lab.Clip.Name} at {lab.When(i):0.00}"; }
                    }
                }
            }
        Check("hands stay out of the legs going up for a dunk", through == 0 && all > 300, $"closest {100 * deep:0.0} cm in {all} frames ({where})");
    }
    // Arms stay arms: the upper arm never spins round as it straightens, and a forearm never goes through the chest.
    {
        float roll = 0, chest = 9; string spun = "", deep = "";
        foreach (var type in new[] { Archetype.Slasher, Archetype.HiFlyer, Archetype.GlassCleaner })
            foreach (bool lefty in new[] { false, true })
            {
                var b = Build.Create(type); b.Lefty = lefty; var r = new Rig(rest, 1.98f, b); var lab = new MoveLab(MoveBook.Default, b); var j = new Vector3[J.Count];
                for (int m = 0; m < MoveBook.Size; m++)
                {
                    if (!MoveBook.IsDunk(m)) continue;
                    lab.Open(m); var was = new Quaternion[2];
                    for (int i = lab.From - 10; i < lab.To + 25; i++)
                    {
                        float[] f = lab.Film[i]; for (int k = 0; k < J.Count; k++) j[k] = new Vector3(f[6 + k * 3], f[7 + k * 3], f[8 + k * 3]);
                        r.Solve(j, f[3], new Vector3(f[0], f[1], f[2]), f[5]);
                        for (int h = 0; h < 2; h++)
                        {
                            Quaternion now = r.Turn[B.ArmL + h], q = Quaternion.Normalize(now * Quaternion.Conjugate(was[h])); Vector3 axis = Vector3.Normalize(r.Pos[B.ForeL + h] - r.Pos[B.ArmL + h]); was[h] = now;
                            if (i < lab.From - 5) continue;
                            float turn = 2 * MathF.Atan2(Vector3.Dot(new Vector3(q.X, q.Y, q.Z), axis), q.W); turn = MathF.Abs(MathF.IEEERemainder(turn, 2 * MathF.PI)) * 180 / MathF.PI;
                            if (turn > roll) { roll = turn; spun = $"{lab.Clip.Name}, {type}"; }
                            if (i < lab.From || i >= lab.To) continue;
                            Ragdoll.Nearest(r.Pos[B.ForeL + h], r.Pos[B.HandL + h], r.Pos[B.Spine1], r.Pos[B.Neck], out float u, out float v);
                            float gap = (Vector3.Lerp(r.Pos[B.ForeL + h], r.Pos[B.HandL + h], u) - Vector3.Lerp(r.Pos[B.Spine1], r.Pos[B.Neck], v)).Length() - 0.15f * r.Scale;
                            if (gap < chest) { chest = gap; deep = $"{lab.Clip.Name} at {lab.When(i):0.00}, {type}"; }
                        }
                    }
                }
            }
        Check("upper arms never spin round in a dunk", roll < 60, $"{roll:0} degrees a frame at most ({spun})");
        Check("forearms stay out of the chest in a dunk", chest > -0.03f, $"closest {100 * chest:0.0} cm ({deep})");
    }
    // In a 5v5, nobody spins round in one frame to pass, and no arm spins round in a pass or a steal.
    {
        var c = new GameConfig { Seed = 1, Full = true, QuarterSeconds = 120 }; Lineup.Fill(c, Build.Create(Archetype.HiFlyer), new Archetype[0], 5); var g = new GameSim(c);
        var dolls = g.Players.Select(_ => new Ragdoll()).ToArray(); var rigs = g.Players.Select(p => new Rig(rest, 1.98f, p.Build)).ToArray(); var was = new Quaternion[10, 2]; var face = new float[10]; bool turned = false; float roll = 0, spin = 0, most = 0; int passes = 0;
        for (int t = 0; t < 60 * 90; t++)
        {
            g.Tick(); bool cut = t < 30 || turned != g.Turned; turned = g.Turned;
            for (int i = 0; i < 10; i++)
            {
                var p = g.Players[i]; var r = rigs[i]; dolls[i].Step(p, g.Ball, g.Time, GameSim.Dt, g.Turned); r.Solve(dolls[i].Pos, g.WorldFacing(p), g.Ball.Pos, Body.Hold(p));
                bool watch = !cut && (p.Act == Act.Pass || p.Act == Act.Steal); if (p.Act == Act.Pass && p.T < GameSim.Dt * 1.5f) passes++;
                if (!cut) most = MathF.Max(most, MathF.Abs(MathF.IEEERemainder(p.Facing - face[i], 2 * MathF.PI)) * 180 / MathF.PI);
                if (watch) spin = MathF.Max(spin, MathF.Abs(MathF.IEEERemainder(p.Facing - face[i], 2 * MathF.PI)) * 180 / MathF.PI); face[i] = p.Facing;
                for (int h = 0; h < 2; h++)
                {
                    var q = Quaternion.Normalize(r.Turn[B.ArmL + h] * Quaternion.Conjugate(was[i, h])); was[i, h] = r.Turn[B.ArmL + h]; if (!watch) continue;
                    roll = MathF.Max(roll, MathF.Abs(MathF.IEEERemainder(2 * MathF.Atan2(Vector3.Dot(new Vector3(q.X, q.Y, q.Z), Vector3.Normalize(r.Pos[B.ForeL + h] - r.Pos[B.ArmL + h])), q.W), 2 * MathF.PI)) * 180 / MathF.PI);
                }
            }
        }
        Check("nobody spins round in one frame all game", most < 25, $"{most:0} degrees at most, check-ups and stolen passes included");
        Check("nobody spins round in one frame to pass or steal", spin < 25 && roll < 90 && passes > 10, $"the body turns {spin:0} degrees a frame at most and an upper arm {roll:0}, in {passes} passes");
    }
    // Whichever way the passer faces, the body comes round first and the ball leaves from the hands, not from behind or through them.
    foreach (string kind in new[] { "chest", "lob", "bounce", "no-look", "alley-oop" })
    {
        float off = 0, gap = 0, turn = 0, path = 9; int late = 0, thrown = 0;
        for (int a = 0; a < 16; a++)
        {
            var g = new GameSim(new GameConfig { Seed = 3 + a, Practice = true, Home = new[] { Build.Create(Archetype.Playmaker), Build.Create(Archetype.HiFlyer) }, Away = new Build[0] });
            var p = g.Players[0]; var m = g.Players[1]; g.Human[0] = default(PlayerInput); g.Human[1] = default(PlayerInput);
            for (int i = 0; i < 400 && !(g.Phase == Phase.Live && g.Holder == p && p.CanAct && g.PhaseTime > 0.5f); i++) g.Tick();
            p.Pos = new Vector3(1, 0, 8); m.Pos = kind == "alley-oop" ? new Vector3(-1, 0, 4) : new Vector3(-4, 0, 6); m.Vel = p.Vel = default;
            float yaw = M.Yaw(m.Pos - p.Pos) + a * MathF.PI / 8, last = yaw; var doll = new Ragdoll(); Vector3 l = default, r = default; int press = -1;
            for (int i = 0; i < 90 && g.Ball.State == BallState.Held; i++)
            {
                if (p.CanAct) p.Facing = last = yaw; else if (press < 0) press = i;
                bool tap = i == 30 || i == 36 && kind is "no-look" or "alley-oop"; l = doll.Pos[J.HaL]; r = doll.Pos[J.HaL + 1];
                g.Human[0] = new PlayerInput { Pass = tap && kind == "chest", Lob = tap && kind is "lob" or "alley-oop", Bounce = tap && kind is "bounce" or "no-look" };
                g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt);
                if (p.Act == Act.Pass) turn = MathF.Max(turn, MathF.Abs(MathF.IEEERemainder(p.Facing - last, 2 * MathF.PI)) * 180 / MathF.PI);
                last = p.Facing; if (press >= 0 && i - press > 12) late++;
            }
            if (g.Ball.State != BallState.Pass) continue;
            thrown++;
            off = MathF.Max(off, MathF.Abs(MathF.IEEERemainder(M.Yaw(g.Ball.Vel) - p.Facing, 2 * MathF.PI)) * 180 / MathF.PI);
            var at = g.Ball.Pos - g.Ball.Vel * GameSim.Dt; gap = MathF.Max(gap, MathF.Min((at - l).Length(), (at - r).Length()) - Court.BallR);
            for (int i = 0; i < 12 && g.Ball.State == BallState.Pass; i++) { if (g.Ball.Pos.Y < p.Build.Height * 0.85f) path = MathF.Min(path, M.FlatDist(g.Ball.Pos, p.Pos)); g.Tick(); }
        }
        Check($"a {kind} pass leaves from the hands", thrown == 16 && late == 0 && turn < 25 && gap < 0.4f && path > 0.2f && off < (kind == "no-look" ? 75 : 50), $"{thrown} of 16 thrown, {off:0} degrees off line at most, {100 * gap:0} cm from a hand, no nearer than {100 * path:0} cm to the middle of the body, turning {turn:0} degrees a frame");
    }
    // From the press to the release, standing or at a sprint: the ball goes round the body, the head stays up and nobody waits for it.
    foreach (bool run in new[] { false, true }) foreach (string kind in new[] { "chest", "no-look" })
    {
        float spine = 9, nod = 0, chest = 9; int longest = 0, thrown = 0;
        for (int a = 0; a < 8; a++) for (int q = 0; q < 4; q++)
        {
            var b = Build.Create(q < 2 ? Archetype.GlassCleaner : Archetype.Playmaker); b.Lefty = q % 2 == 1;
            var g = new GameSim(new GameConfig { Seed = 3 + a, Practice = true, Home = new[] { b, Build.Create(Archetype.HiFlyer) }, Away = new Build[0] });
            var p = g.Players[0]; var m = g.Players[1]; g.Human[0] = default(PlayerInput); g.Human[1] = default(PlayerInput);
            for (int i = 0; i < 400 && !(g.Phase == Phase.Live && g.Holder == p && p.CanAct && g.PhaseTime > 0.5f); i++) g.Tick();
            p.Pos = new Vector3(0, 0, run ? 11.5f : 10); p.Vel = default; p.Facing = MathF.PI; var doll = new Ragdoll(); var r = new Rig(rest, 1.98f, b); int gone = 0, hold = 0, at = 30 + q * 4; float head = 0;
            for (int i = 0; i < 120 && gone < 14; i++)
            {
                if (p.CanAct && gone == 0) { if (!run) p.Facing = MathF.PI; m.Pos = p.Pos + M.Dir(p.Facing + a * MathF.PI / 4) * 5; }
                bool tap = i == at + 6 || i == at && kind == "no-look";
                g.Human[0] = new PlayerInput { Move = run ? new Vector2(0, -1) : default, Sprint = run, Pass = tap && kind == "chest", Bounce = tap && kind == "no-look" };
                g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt); var o = doll.Pos;
                if (p.Act == Act.Pass && gone == 0 && g.Ball.State == BallState.Held)
                {
                    hold++; nod = MathF.Max(nod, MathF.Abs(o[J.Head].Y - head));
                    foreach (var (lo, hi) in new[] { (o[J.Pelvis], o[J.Neck]), (o[J.Neck], o[J.Head]) })
                        spine = MathF.Min(spine, (g.Ball.Pos - lo - (hi - lo) * M.Clamp01(Vector3.Dot(g.Ball.Pos - lo, hi - lo) / (hi - lo).LengthSquared())).Length());
                }
                head = o[J.Head].Y; r.Solve(o, g.WorldFacing(p), g.Ball.Pos, Body.Hold(p)); if (g.Ball.State != BallState.Held) gone++; else if (p.Act != Act.Pass) continue;
                for (int h = 0; h < 2; h++)
                {
                    Ragdoll.Nearest(r.Pos[B.ForeL + h], r.Pos[B.HandL + h], r.Pos[B.Spine1], r.Pos[B.Neck], out float u, out float v);
                    chest = MathF.Min(chest, (Vector3.Lerp(r.Pos[B.ForeL + h], r.Pos[B.HandL + h], u) - Vector3.Lerp(r.Pos[B.Spine1], r.Pos[B.Neck], v)).Length() - 0.15f * r.Scale);
                }
            }
            longest = Math.Max(longest, hold); if (gone > 0) thrown++;
        }
        Check($"turning for a {kind} pass {(run ? "at a sprint" : "standing")} takes the ball round the body", thrown == 32 && spine > 0.28f && nod < 0.06f && longest <= 9 && chest > -0.05f, $"{thrown} of 32 thrown, {100 * spine:0} cm from the spine at the nearest, the head moves {100 * nod:0} cm a frame at most, {longest} frames at most, a forearm {100 * chest:0} cm from the chest");
    }
    // The last button pressed during a dribble move is the one that counts, and a pass goes to whoever the stick picked at the press.
    {
        GameSim Three(out Player p)
        {
            var g = new GameSim(new GameConfig { Seed = 5, Practice = true, Home = new[] { Build.Create(Archetype.Playmaker), Build.Create(Archetype.HiFlyer), Build.Create(Archetype.HiFlyer) }, Away = new Build[0] });
            for (int k = 0; k < 3; k++) g.Human[k] = default(PlayerInput); p = g.Players[0];
            for (int i = 0; i < 400 && !(g.Phase == Phase.Live && g.Holder == p && p.CanAct && g.PhaseTime > 0.5f); i++) g.Tick();
            p.Pos = new Vector3(0, 0, 8); p.Vel = default; return g;
        }
        string Play(string first, string then, Vector2 aim, bool mateUnder = false)
        {
            var g = Three(out var p); bool move = false;
            for (int i = 0; i < 90; i++)
            {
                g.Players[1].Pos = new Vector3(-5, 0, 7); g.Players[2].Pos = mateUnder && i > 12 ? new Vector3(0.05f, 0, 0.05f) : mateUnder ? new Vector3(1, 0, 2.5f) : new Vector3(5, 0, 7); g.Players[1].Vel = default; if (g.Players[2].Act == Act.Free) g.Players[2].Vel = default;
                var inp = new PlayerInput { Move = i < 9 ? aim : default }; if (i < 3) { inp.Stick = Vector2.UnitX; inp.StickWorld = Vector2.UnitX; }
                foreach (var (what, at) in new[] { (first, 7), (then, 11) })
                {
                    if (what == "stick" && i >= at && i < at + 3) { inp.Stick = -Vector2.UnitX; inp.StickWorld = -Vector2.UnitX; }
                    if (i == at || i == at + 4 && what == "oop") { inp.Pass |= what == "chest"; inp.Lob |= what is "lob" or "oop"; inp.Bounce |= what == "bounce"; }
                    if (what == "shot" && i >= at) inp.Shoot = true;
                }
                g.Human[0] = inp; g.Tick(); move |= i == 7 && p.Act == Act.Dribble;
                if (mateUnder && g.Players[2].Act == Act.Dunk) return float.IsNaN(g.Players[2].Pos.X + g.Ball.Pos.X + g.Ball.Vel.X) ? "nan" : "oop";
                if (g.Ball.State == BallState.Pass) return !move ? "late" : "pass " + g.Ball.Target; if (p.Act == Act.Gather) return "shot";
            }
            return "none";
        }
        string bad = "";
        void Want(string got, string want, string what) { if (got != want) bad += $" {what}: {got};"; }
        foreach (string way in new[] { "chest", "lob", "bounce" })
        {
            Want(Play(way, "", new Vector2(-0.5f, 0)), "pass 1", way + " left"); Want(Play(way, "", new Vector2(0.5f, 0)), "pass 2", way + " right");
            Want(Play(way, "stick", default), "none", way + " then stick"); Want(Play(way, "shot", default), "shot", way + " then shot");
        }
        Want(Play("shot", "", default), "shot", "shot"); Want(Play("oop", "", default, true), "oop", "alley-oop to a teammate who ran under the rim");
        Check("the last button during a dribble move counts, and the pass goes where the stick was", bad == "", bad);
    }
    // A pass pressed during a dribble move comes out as soon as the move is over, as the pass that was pressed.
    {
        string wrong = ""; int slow = 0;
        foreach (string kind in new[] { "chest", "icon", "lob", "bounce", "no-look", "alley-oop" }) foreach (var stick in new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1) }) foreach (int after in new[] { 1, 8, 16 })
        {
            var g = new GameSim(new GameConfig { Seed = 5, Practice = true, Home = new[] { Build.Create(Archetype.Playmaker), Build.Create(Archetype.HiFlyer) }, Away = new Build[0] });
            var p = g.Players[0]; var m = g.Players[1]; g.Human[0] = default(PlayerInput); g.Human[1] = default(PlayerInput);
            for (int i = 0; i < 400 && !(g.Phase == Phase.Live && g.Holder == p && p.CanAct && g.PhaseTime > 0.5f); i++) g.Tick();
            p.Pos = new Vector3(1, 0, 8); p.Vel = default; int began = -1, ended = -1, left = -1; bool pressed = false;
            for (int i = 0; i < 120 && left < 0; i++)
            {
                m.Pos = new Vector3(-1, 0, 4); m.Vel = default;
                if (began < 0 && p.Act == Act.Dribble) began = i; if (began >= 0 && ended < 0 && p.Act != Act.Dribble) ended = i;
                bool one = began >= 0 && i == began + after, two = began >= 0 && i == began + after + 5, twice = kind is "no-look" or "alley-oop", tap = one || two && twice; pressed |= one && p.Act == Act.Dribble;
                g.Human[0] = new PlayerInput { Stick = i < 4 ? stick : default, StickWorld = i < 4 ? new Vector2(stick.X, -stick.Y) : default, Icon = kind == "icon" && began >= 0, Pass = tap && kind is "chest" or "icon", Lob = tap && kind is "lob" or "alley-oop", Bounce = tap && kind is "bounce" or "no-look" };
                g.Tick(); if (g.Ball.State == BallState.Pass) left = i;
            }
            bool right = left >= 0 && pressed && g.Ball.Lob == kind is "lob" or "alley-oop" && (kind == "alley-oop") == (m.Act == Act.Dunk);
            if (!right) wrong += $" {kind} {stick} {after}"; else slow = Math.Max(slow, left - Math.Max(ended, began + after));
        }
        Check("a pass pressed during a dribble move is thrown when it ends", wrong == "" && slow < 26, $"{slow} ticks after the move and the press at most{(wrong == "" ? "" : ", missing:" + wrong)}");
    }
    // Whenever it is asked for, a big dunk grows out of the stride: no leg kicks out as it starts.
    {
        float kick = 0; string where = ""; int dunks = 0;
        foreach (var stick in new[] { new Vector2(0, -1), new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0.7f, -0.7f) })
            for (float from = 5; from < 6.8f; from += 0.15f)
            {
                var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.HiFlyer) }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
                p.Pos = new Vector3(0.3f, 0, 12); p.Vel = default; var doll = new Ragdoll(); var was = new Vector3[2]; bool up = false;
                for (int i = 0; i < 300 && !(up && p.Act != Act.Dunk); i++)
                {
                    var to = M.Norm(-M.Flat(p.Pos), default); bool on = Court.DistToRim(p.Pos) < from; g.Human[0] = new PlayerInput { Move = new Vector2(to.X, to.Z), Sprint = true, Stick = on ? stick : default, StickWorld = on ? new Vector2(stick.X, -stick.Y) : default };
                    g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt); if (p.Act == Act.Dunk && !up) { up = true; dunks++; }
                    for (int f = 0; f < 2; f++) { var at = doll.Pos[J.FtL + f] - p.Pos; float d = (at - was[f]).Length(); if (up && p.Act == Act.Dunk && p.Share < 0.34f && d > kick) { kick = d; where = $"{p.Dunk} from {from:0.0} at {p.Share:0.00}"; } was[f] = at; }
                }
            }
        Check("no leg kicks out as a big dunk starts", kick < 0.33f && dunks > 40, $"a foot moves {100 * kick:0} cm a frame at most in {dunks} dunks ({where})");
    }
    // Knocked down from every side, at every size: legs stay apart, nothing goes through the floor, and the way back up is as clean.
    {
        float legs = 9, under = 9, arms = 9, jump = 0; string where = "";
        foreach (var arch in new[] { Archetype.Playmaker, Archetype.Slasher, Archetype.GlassCleaner })
            for (int dir = 0; dir < 12; dir++)
                foreach (float hit in new[] { 1.2f, 2.2f, 3.8f })
                {
                    var g = new GameSim(new GameConfig { Practice = true, Home = new[] { Build.Create(arch) }, Away = new Build[0] });
                    var p = g.Players[0]; var doll = new Ragdoll(); var r = new Rig(rest, 1.98f, p.Build); float k = r.Scale;
                    p.Pos = new Vector3(0, 0, 8); p.Facing = 0.7f; g.Ball.Launch(BallState.Loose, new Vector3(7, 0.12f, 12), default); Vector3 was = default;
                    for (int t = 0; t < 190; t++)
                    {
                        g.Ball.Pos = new Vector3(7, 0.12f, 12); g.Human[0] = new PlayerInput { Move = t < 20 && dir % 2 == 0 ? new Vector2(0, 0.9f) : default };
                        if (t == 20) g.Knock(p, M.Dir(dir * MathF.PI / 6) * hit, 1.3f);
                        g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt); r.Solve(doll.Pos, p.Facing, g.Ball.Pos);
                        if (t < 20) { was = r.Pos[B.Hips] - p.Pos; continue; }
                        jump = MathF.Max(jump, (r.Pos[B.Hips] - p.Pos - was).Length()); was = r.Pos[B.Hips] - p.Pos;
                        if (p.Act != Act.Down && p.Act != Act.GetUp) break;
                        float Apart(int a, int b, int c, int d) { Ragdoll.Nearest(r.Pos[a], r.Pos[b], r.Pos[c], r.Pos[d], out float u, out float v); return (Vector3.Lerp(r.Pos[a], r.Pos[b], u) - Vector3.Lerp(r.Pos[c], r.Pos[d], v)).Length() / k; }
                        float now = MathF.Min(Apart(B.ShinL, B.FootL, B.ShinR, B.FootR), MathF.Min(Apart(B.ShinL, B.FootL, B.ThighR, B.ShinR), Apart(B.ShinR, B.FootR, B.ThighL, B.ShinL)));
                        if (now < legs) { legs = now; where = $"{arch} dir {dir} hit {hit} {p.Act} {p.T:0.00}"; }
                        arms = MathF.Min(arms, MathF.Min(Apart(B.ForeL, B.HandL, B.Spine, B.Spine2), Apart(B.ForeR, B.HandR, B.Spine, B.Spine2)));
                        // How thick each part is round its bone.
                        foreach (var (b, thick) in new[] { (B.Hips, 0.11f), (B.Spine2, 0.11f), (B.Head, 0.09f), (B.ShinL, 0.055f), (B.ShinR, 0.055f), (B.ForeL, 0.04f), (B.ForeR, 0.04f), (B.HandL, 0.02f), (B.HandR, 0.02f), (B.FootL, 0.05f), (B.FootR, 0.05f) }) under = MathF.Min(under, r.Pos[b].Y - thick * k);
                    }
                }
        Check("a knocked down player's legs never pass through each other", legs > 0.09f, $"closest {legs:0.00} m between the bones, {where}");
        Check("a knocked down player stays on top of the floor, arms clear of the body", under > -0.015f && arms > 0.12f, $"lowest {100 * under:0.0} cm, arms {arms:0.00} m from the spine");
        Check("falling and getting up are smooth", jump < 0.1f, $"hips move {100 * jump:0.0} cm a frame at most");
    }
    bool whole = true;
    float low = 9, toe = 9;
    int held = 0, touch = 0, near = 0, facing = 0; var caught = new List<float>(); var cocked = new List<float>();
    for (int seed = 1; seed <= 10; seed++)
    {
        var g = new GameSim(Cfg(seed));
        var dolls = g.Players.Select(_ => new Ragdoll()).ToArray();
        var rigs = g.Players.Select(p => new Rig(rest, 1.98f, p.Build)).ToArray();
        bool loose = false;
        for (int t = 0; t < 9000; t++)
        {
            g.Tick();
            bool taken = loose && g.Ball.State == BallState.Held && g.Phase == Phase.Live; loose = g.Ball.State == BallState.Loose;
            for (int i = 0; i < rigs.Length; i++)
            {
                Player p = g.Players[i];
                Rig r = rigs[i];
                dolls[i].Step(p, g.Ball, g.Time, GameSim.Dt, g.Turned);
                r.Solve(dolls[i].Pos, g.WorldFacing(p), g.Ball.Pos, Body.Hold(p));
                float palm = 9, wrist = 0;
                for (int b = 0; b < B.Driven; b++) whole &= (r.Pos[b] - r.Pos[B.Hips]).Length() < 1.7f && MathF.Abs(r.Turn[b].Length() - 1) < 0.01f;
                for (int s = 0; s < 2; s++)
                {
                    low = MathF.Min(low, r.Pos[B.FootL + s].Y);
                    if (p.OnFeet) toe = MathF.Min(toe, r.Pos[B.FootL + s].Y + Vector3.Transform(new Vector3(0, -rest[B.FootL].Y, 0.19f) * r.Scale, r.Turn[B.FootL + s]).Y);
                    Vector3 at = r.Pos[B.HandL + s] + Vector3.Transform((rest[B.MiddleL + s] - rest[B.HandL + s]) * 0.85f * r.Scale, r.Turn[B.HandL + s]);
                    float gap = (at - g.Ball.Pos).Length() - Court.BallR;
                    if (gap < palm) { palm = gap; wrist = MathF.Acos(M.Clamp(Vector3.Dot(Vector3.Normalize(at - r.Pos[B.HandL + s]), Vector3.Normalize(r.Pos[B.HandL + s] - r.Pos[B.ForeL + s])), -1, 1)) * 180 / MathF.PI; }
                    if (g.Ball.State != BallState.Held || g.Ball.Holder != p.Id || (at - g.Ball.Pos).Length() > Court.BallR + 0.06f) continue;
                    near++;
                    if (Vector3.Dot(r.Palm[s], Vector3.Normalize(g.Ball.Pos - at)) > 0.5f) facing++;
                }
                if (taken && g.Ball.Holder == p.Id) { caught.Add(palm); cocked.Add(wrist); }
                if (p.Act != Act.Gather || g.Ball.State != BallState.Held || g.Ball.Holder != p.Id) continue;
                held++;
                if (palm < 0.06f) touch++;
            }
        }
    }
    Check("player models never stretch apart or sink into the floor", whole && low > 0.04f, $"lowest ankle {low:0.00} m");
    Check("toes stay out of the floor", toe > -0.03f, $"lowest {toe:0.00} m");
    caught.Sort(); cocked.Sort();
    Check("loose balls are caught in the hand, with a straight wrist", caught.Count > 15 && caught[caught.Count * 9 / 10] < 0.2f && cocked[cocked.Count * 9 / 10] < 65, $"{caught.Count} catches, palm {caught[caught.Count / 2]:0.00} m off and wrist bent {cocked[cocked.Count / 2]:0} degrees, 9 in 10 within {caught[caught.Count * 9 / 10]:0.00} m and {cocked[cocked.Count * 9 / 10]:0}");
    Check("shooters keep a hand on the ball", held > 100 && touch > held * 0.95f, $"{100f * touch / Math.Max(1, held):0}% of {held} ticks");
    Check("the palm faces the ball, never the back of the hand", near > 1000 && facing > near * 0.98f, $"{100f * facing / Math.Max(1, near):0.0}% of {near}");

    // A straight run with the ball: planted feet stay put and the free arm pumps.
    (float, float, float) Run(float speed, bool ball)
    {
        var p = new Player { Build = Build.Create(Archetype.Slasher), Vel = new Vector3(0, 0, speed) };
        var doll = new Ragdoll();
        var r = new Rig(rest, 1.98f, p.Build);
        var b = new Ball { State = ball ? BallState.Held : BallState.Loose, Holder = 0, Pos = new Vector3(0, -9, 0) };
        float slip = 0, back = 9, front = -9, twist = 0;
        Vector3 was = default;
        for (int t = 0; t < 400; t++)
        {
            p.Pos += p.Vel * GameSim.Dt;
            p.Stride = (p.Stride + speed * GameSim.Dt / Body.Cycle(p)) % 1f;
            if (ball) { p.DribblePhase += 1.75f * GameSim.Dt + 1e-4f; b.Pos = Body.BallPoint(p, true); }
            doll.Step(p, b, t * GameSim.Dt, GameSim.Dt);
            r.Solve(doll.Pos, 0, b.Pos);
            Vector3 foot = r.Pos[B.FootL];
            if (t > 100)
            {
                // The first half of its time on the floor, before the heel peels up.
                if (p.Stride is > 0.1f and < 0.18f) slip = MathF.Max(slip, M.Flat(foot - was).Length() / GameSim.Dt / speed);
                float z = r.Pos[B.HandL].Z - r.Pos[B.Spine2].Z;
                back = MathF.Min(back, z); front = MathF.Max(front, z);
                twist = MathF.Max(twist, MathF.Abs(r.Pos[B.ArmL].Z - r.Pos[B.ArmR].Z));
            }
            was = foot;
        }
        return (slip, front - back, twist);
    }
    var (slipBall, pumpBall, twistBall) = Run(6, true);
    var (slipFree, pumpFree, twistFree) = Run(6.5f, false);
    Check("planted feet do not slide", slipBall < 0.25f && slipFree < 0.25f, $"{100 * slipBall:0}% and {100 * slipFree:0}% of running speed");
    Check("the free arm pumps and the shoulders turn, with and without the ball", pumpBall > 0.35f && pumpFree > 0.45f && twistBall > 0.08f && twistFree > twistBall, $"hand travels {pumpBall:0.00} m and {pumpFree:0.00} m, shoulders {twistBall:0.00} m and {twistFree:0.00} m");

    // The jump shot: pocket, set point, extension and follow-through, the same for either hand
    foreach (bool lefty in new[] { false, true })
    {
        var g = new GameSim(new GameConfig { Seed = 3 });
        g.Human[0] = default(PlayerInput);
        var p = g.Players[0];
        p.Build.Lefty = lefty;
        for (int i = 0; i < 6000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0 && !g.NeedsClear && p.CanAct); i++) g.Tick();
        var pose = new Vector3[J.Count];
        var rig = new Rig(rest, 1.98f, p.Build);
        int hand = lefty ? -1 : 1, sh = lefty ? J.ShL : J.ShR, arm = lefty ? B.ArmL : B.ArmR;
        float Elbow() => MathF.Acos(M.Clamp(Vector3.Dot(Vector3.Normalize(rig.Pos[arm] - rig.Pos[arm + 2]), Vector3.Normalize(rig.Pos[arm + 4] - rig.Pos[arm + 2])), -1, 1)) * 180 / MathF.PI;
        var doll = new Ragdoll();
        Vector3 wasL = default, wasR = default;
        float fast = 0, side = 0, pocket = 0, set = 0, bent = 0, knee = 180, straight = 0, after = 0;
        for (int i = 0; i < 90; i++)
        {
            g.Players[2].Pos = new Vector3(7, 0, 0); g.Players[3].Pos = new Vector3(-7, 0, 0);
            g.Human[0] = new PlayerInput { Shoot = i == 3 || p.Act == Act.Gather && p.Meter > 0 && p.Meter < 0.97f };
            g.Tick();
            Body.Solve(p, g.Ball, g.Time, pose);
            doll.Step(p, g.Ball, g.Time, GameSim.Dt, g.Turned);
            rig.Solve(doll.Pos, g.WorldFacing(p), g.Ball.Pos, Body.Hold(p));
            Vector3 nowL = rig.Pos[B.HandL] - rig.Pos[B.Hips], nowR = rig.Pos[B.HandR] - rig.Pos[B.Hips];
            if (i > 0) fast = MathF.Max(fast, MathF.Max((nowL - wasL).Length(), (nowR - wasR).Length()));
            wasL = nowL; wasR = nowR;
            rig.Solve(pose, g.WorldFacing(p), g.Ball.Pos, Body.Hold(p));
            float H = p.Build.Height, m = p.Meter;
            if (m > 0.18f && m < 0.26f) { side = Vector3.Dot(g.Ball.Pos - p.Pos, p.RightDir) * hand; pocket = g.Ball.Pos.Y / H; }
            if (m > 0 && m < 0.5f) knee = MathF.Min(knee, MathF.Acos(M.Clamp(Vector3.Dot(Vector3.Normalize(pose[J.HipR] - pose[J.KnR]), Vector3.Normalize(pose[J.FtR] - pose[J.KnR])), -1, 1)) * 180 / MathF.PI);
            if (m > 0.66f && m < 0.76f) { set = (g.Ball.Pos.Y - p.Pos.Y) / H; bent = Elbow(); }
            if (m > 0.9f) straight = Elbow();
            if (g.Ball.State == BallState.Shot && p.FollowThrough > 0.3f) after = MathF.Max(after, (pose[sh + 4].Y - pose[sh].Y) / p.Arm);
        }
        Check((lefty ? "left" : "right") + "-handed jump shot goes pocket, set point, extension, follow-through",
            side > 0.12f && pocket < 0.62f && knee > 85 && knee < 125 && set > 1.02f && bent > 50 && bent < 110 && straight > 145 && after > 0.75f && fast < 0.25f,
            $"pocket {side:0.00} m out at {pocket:0.00} of height, knees {knee:0}, set {set:0.00} of height with elbow {bent:0}, release {straight:0}, arm up {after:0.00}, fastest hand {fast:0.00} m a tick");
    }
}

Check("the shooting hand is saved", PlayerSpec.Decode(new PlayerSpec { Lefty = true, Headband = true, HeightCm = 190, WeightKg = 90, WingspanCm = 195 }.Encode()) is { Lefty: true, Headband: true });

// --- a person's shot: release on the green, and tap for a pump fake
{
    (string, Act) Shot(float hold)
    {
        var g = new GameSim(new GameConfig { Seed = 3 });
        g.Human[0] = default(PlayerInput);
        for (int i = 0; i < 6000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0 && !g.NeedsClear && g.Players[0].CanAct); i++) g.Tick();
        var p = g.Players[0];
        for (int i = 0; i < 3; i++) g.Tick();
        Act seen = Act.Free;
        g.Players[2].Pos = new Vector3(7, 0, 0); g.Players[3].Pos = new Vector3(-7, 0, 0);
        for (int i = 0; i < 90; i++)
        {
            bool held = i == 0 || p.Act == Act.Gather && !(p.Meter >= hold);
            g.Human[0] = new PlayerInput { Shoot = held };
            g.Tick();
            if (p.Act == Act.PumpFake) seen = Act.PumpFake;
            if (g.Ball.State == BallState.Shot) return (g.ShotFeedback, Act.Gather);
        }
        return ("", seen);
    }
    var good = Shot(0.959f); var early = Shot(0.6f); var tap = Shot(0.05f);
    Check("releasing at the mark is green", good.Item1.StartsWith("GREEN"), good.Item1);
    Check("releasing too soon is early", early.Item1.StartsWith("EARLY"), early.Item1);
    Check("a tap is a pump fake", tap.Item2 == Act.PumpFake);
}

// --- the rest of the controls
{
    GameSim Mine()
    {
        var g = new GameSim(new GameConfig { Seed = 3 });
        g.Human[0] = default(PlayerInput);
        for (int i = 0; i < 6000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0 && !g.NeedsClear && g.Players[0].CanAct); i++) g.Tick();
        for (int i = 0; i < 3; i++) g.Tick();
        g.Players[2].Pos = new Vector3(7, 0, 0); g.Players[3].Pos = new Vector3(-7, 0, 0);
        return g;
    }
    var pull = new PlayerInput { Stick = -Vector2.UnitY, StickWorld = Vector2.UnitY };
    var a = Mine(); var me = a.Players[0];
    for (int i = 0; i < 120 && a.Ball.State != BallState.Shot; i++) { a.Human[0] = me.Act != Act.Gather || me.Meter < 0.959f ? pull : default; a.Tick(); }
    Check("holding the stick down shoots and letting go releases", a.Ball.State == BallState.Shot && a.ShotFeedback.StartsWith("GREEN"), a.ShotFeedback);
    var b = Mine(); var pb = b.Players[0]; bool back = false;
    for (int i = 0; i < 20; i++) { b.Human[0] = i < 4 ? pull : default; b.Tick(); back |= pb.Act == Act.Dribble && pb.Move == DribbleMove.StepBack; }
    Check("flicking the stick down is a step-back", back);
    var c = Mine(); c.Human[0] = new PlayerInput { Icon = true }; c.Tick(); c.Human[0] = new PlayerInput { Icon = true, Pass = true }; for (int i = 0; i < 15 && c.Ball.State == BallState.Held; i++) c.Tick();
    Check("icon pass goes to the chosen teammate", c.Ball.State == BallState.Pass && c.Ball.Target == 1);
    var s = new Seat(0); var d = new GameSim(new GameConfig { Seed = 3 });
    for (int i = 0; i < 20000 && !(d.Phase == Phase.Live && d.Possession == 1 && d.Holder != null && d.PhaseTime > 0.1f); i++) d.Tick();
    s.Apply(d, new PlayerInput { Pass = true }); d.Tick(); s.Apply(d, default); d.Tick();
    bool tapped = s.Current == 1;
    for (int i = 0; i < 25; i++) { s.Apply(d, new PlayerInput { Pass = true }); d.Tick(); }
    Check("tap switches player, hold trades matchups", tapped && d.Players[0].Guards == 1 && d.Players[1].Guards == 0);
}

// --- what playtesting asked for: ratings that matter, tiring dribbles, hands up, and no stiff arm
{
    // Good human timing, about 30 ms either side of perfect.
    int Made(float rating, bool run)
    {
        int made = 0; var r = new Rng(7);
        for (int k = 0; k < 300; k++)
        {
            var b = Build.Create(Archetype.Slasher); b.R.Three = b.R.Mid = rating;
            var g = new GameSim(new GameConfig { Seed = k + 1, Practice = true, Home = new[] { b }, Away = new Build[0] });
            var p = g.Players[0]; var dir = M.Dir(r.Range(-0.9f, 0.9f)); float stop = 0.959f + r.Gauss() * 0.05f; bool shot = false;
            p.Pos = dir * (run ? 9.2f : 7.3f); g.Ball.Pos = p.Pos;
            for (int i = 0; i < 240 && p.Stats.Fgm == 0; i++)
            {
                bool go = run ? Court.DistToRim(p.Pos) < 7.75f : i > 30;
                g.Human[0] = new PlayerInput { Move = !go && run ? new Vector2(-dir.X, -dir.Z) : default, Sprint = run, Shoot = go && !shot && (p.Act != Act.Gather || p.Meter < stop) };
                g.Tick(); shot |= g.Ball.State == BallState.Shot;
            }
            made += p.Stats.Fgm > 0 ? 1 : 0;
        }
        return made / 3;
    }
    int poor = Made(50, true), fair = Made(72, false), great = Made(94, false);
    Check("a slasher cannot just pull up and make threes, and a shooter can", poor < 35 && fair is > 45 and < 82 && great > 80, $"50 rating off a run {poor}%, 72 set {fair}%, 94 set {great}%");

    GameSim One(Archetype mine, Archetype theirs = Archetype.TwoWay)
    {
        var g = new GameSim(new GameConfig { Seed = 3, Home = new[] { Build.Create(mine) }, Away = new[] { Build.Create(theirs) } }); g.Human[0] = g.Human[1] = default(PlayerInput);
        while (g.Phase != Phase.Live || g.Possession != 0) { if (g.Phase == Phase.Live) g.CheckTo(0); g.Tick(); }
        return g;
    }
    float Spent(Archetype a)
    {
        var g = One(a); var p = g.Players[0]; g.Players[1].Pos = new Vector3(7, 0, 0); p.Stamina = 1; int moves = 0; var was = p.Act;
        for (int i = 0; moves < 5 && i < 400; i++) { g.Human[0] = new PlayerInput { Stick = i % 30 < 5 ? new Vector2(1, 0) : default, StickWorld = i % 30 < 5 ? p.RightDir is var v ? new Vector2(v.X, v.Z) * (i / 30 % 2 == 0 ? 1 : -1) : default : default }; g.Tick(); if (p.Act == Act.Dribble && was != Act.Dribble) moves++; was = p.Act; }
        return 1 - p.Stamina;
    }
    float guard = Spent(Archetype.Playmaker), big = Spent(Archetype.GlassCleaner);
    Check("five dribble moves in a row cost real energy, and more for a big man", guard is > 0.3f and < 0.7f && big > guard + 0.1f, $"{100 * guard:0}% for a playmaker, {100 * big:0}% for a glass cleaner");

    (float l, float r) Hands(Vector2 stick, bool pass)
    {
        var g = One(Archetype.Slasher); var p = g.Players[1]; var doll = new Ragdoll(); p.Pos = g.Players[0].Pos * 0.75f;
        for (int i = 0; i < 40; i++) { var s = p.RightDir * stick.X + p.Forward * stick.Y; g.Human[1] = new PlayerInput { Stick = stick, StickWorld = new Vector2(s.X, s.Z) }; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt); }
        return (doll.Pos[J.HaL].Y / p.Build.Height, doll.Pos[J.HaR].Y / p.Build.Height);
    }
    var both = Hands(new Vector2(0, 1), false); var right = Hands(new Vector2(0.7f, 0.7f), false); var left = Hands(new Vector2(-0.7f, 0.7f), false);
    Check("right stick up puts both hands up on defense, and to a side puts up that one", both.l > 1.1f && both.r > 1.1f && right.r > 1.1f && right.l < 0.9f && left.l > 1.1f && left.r < 0.9f, $"hands at {both.l:0.00} and {both.r:0.00} of height, one up {right.r:0.00} and down {right.l:0.00}");

    {
        var g = One(Archetype.Slasher); var p = g.Players[0]; var doll = new Ragdoll(); float high = 0, bent = 180, least = 9, most = -9; g.Players[1].Pos = new Vector3(7, 0, 0);
        for (int i = 0; i < 400; i++)
        {
            g.Players[1].Pos = new Vector3(7, 0, 0); g.Human[0] = default(PlayerInput); g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt); if (i < 90) continue;
            int off = p.Hand > 0 ? 0 : 1; Vector3 e = doll.Pos[J.ElL + off]; high = MathF.Max(high, doll.Pos[J.HaL + off].Y / p.Build.Height); float x = Vector3.Dot(doll.Pos[J.Chest] - p.Pos, p.RightDir); least = MathF.Min(least, x); most = MathF.Max(most, x);
            bent = MathF.Min(bent, MathF.Acos(M.Clamp(Vector3.Dot(Vector3.Normalize(doll.Pos[J.ShL + off] - e), Vector3.Normalize(doll.Pos[J.HaL + off] - e)), -1, 1)) * 180 / MathF.PI);
        }
        Check("the free arm hangs loose while dribbling on the spot, and the body keeps moving", high < 0.5f && bent > 105 && most - least > 0.04f, $"hand no higher than {high:0.00} of height, elbow at least {bent:0} degrees, chest sways {100 * (most - least):0} cm");
    }

    foreach (bool dunk in new[] { true, false })
    {
        float ball = 0, hips = 0, turn = 0; int n = 0;
        for (int from = -2; from <= 2; from++)
        {
            var g = One(Archetype.Slasher); var p = g.Players[0]; var doll = new Ragdoll(); p.Pos = new Vector3(from * 1.6f, 0, 8); Vector3 b0 = default, h0 = default, v0 = default; int since = -1;
            for (int i = 0; i < 300 && since < 20; i++)
            {
                g.Players[1].Pos = new Vector3(7.5f, 0, 13); var to = M.Norm(-p.Pos, default); bool go = Court.DistToRim(p.Pos) < 2.9f;
                g.Human[0] = new PlayerInput { Move = new Vector2(to.X, to.Z), Sprint = dunk, Stick = go ? Vector2.UnitY : default }; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt);
                Vector3 b = g.Ball.Pos - p.Pos, h = doll.Pos[J.Pelvis] - p.Pos, v = M.Flat(p.Vel);
                if (p.Act is Act.Dunk or Act.Layup) { since++; if (since < 12) { ball = MathF.Max(ball, (b - b0).Length()); hips = MathF.Max(hips, (h - h0).Length()); turn = MathF.Max(turn, (v - v0).Length()); } }
                b0 = b; h0 = h; v0 = v;
            }
            if (since >= 20) n++;
        }
        Check($"a {(dunk ? "dunk" : "layup")} grows out of the run and the dribble", n == 5 && ball < 0.13f && hips < 0.06f && turn < 1.3f, $"{n} of 5, at most {100 * ball:0} cm a frame for the ball, {100 * hips:0.0} for the hips, and {turn:0.0} m/s change of speed");
    }
}

// --- defenders play like who they are
{
    var row = new (float gap, float spread, float hands, float steals)[8];
    System.Threading.Tasks.Parallel.For(0, 8, a =>
    {
        float gap = 0, sq = 0, up = 0; int n = 0, tries = 0;
        for (int s = 0; s < 6; s++)
        {
            var g = new GameSim(new GameConfig { Seed = s + 1, TargetScore = 999, Home = new[] { Build.Create(Archetype.TwoWay) }, Away = new[] { Build.Create((Archetype)a) } }); g.Human[0] = default(PlayerInput); var was = Act.Free;
            for (int i = 0; i < 60 * 90; i++)
            {
                if (g.Phase == Phase.Live && (g.Possession != 0 || g.Holder == null)) g.CheckTo(0);
                // Dribbling from side to side out front.
                var me = g.Players[0]; var to = new Vector3(MathF.Sin(i * 0.012f) * 4, 0, 7) - me.Pos; g.Human[0] = new PlayerInput { Move = new Vector2(to.X, to.Z) * 0.6f }; g.Tick();
                var d = g.Players[1]; if (d.Act == Act.Steal && was != Act.Steal) tries++; was = d.Act; if (g.Phase != Phase.Live || g.PhaseTime < 1.5f || g.Holder != me) continue;
                float x = M.FlatDist(d.Pos, me.Pos); gap += x; sq += x * x; n++; if (d.HandsUp) up++;
            }
        }
        gap /= n; row[a] = (gap, MathF.Sqrt(sq / n - gap * gap), 100 * up / n, tries / (n / 3600f));
    });
    for (int a = 0; a < 8; a++) Console.WriteLine($"      {Build.Labels[a],-14} {row[a].gap:0.0} m off, give or take {row[a].spread:0.00}, hands up {row[a].hands:0}% of the time, {row[a].steals:0} reaches a minute");
    var lockd = row[(int)Archetype.Lockdown]; var glass = row[(int)Archetype.GlassCleaner]; var play = row[(int)Archetype.Playmaker];
    Check("defenders differ by build: lockdowns crowd, big men drop and wall up, playmakers reach", lockd.gap < glass.gap - 0.4f && glass.hands > lockd.hands + 5 && play.steals > glass.steals * 2 && row.All(r => r.spread > 0.15f));
}

// --- made players
{
    bool legal = true, saved = true;
    var r = new Rng(9);
    for (int i = 0; i < 400; i++)
    {
        var s = PlayerSpec.New((Archetype)(i % 8), (BodyType)(i / 8 % 2));
        s.HeightCm = (int)r.Range(100, 300); s.WeightKg = (int)r.Range(20, 300); s.WingspanCm = (int)r.Range(100, 300); s.Shoulders = (int)r.Range(-50, 200);
        for (int k = 0; k < 16; k++) s.Points[k] = (int)r.Range(-20, 60);
        s.Name = "a;b\nc" + i;
        s.Fix();
        for (int k = 0; k < 16; k++) legal &= s.Rating(k) <= s.Cap(k) && s.Rating(k) >= 20 && s.Rating(k) <= 99;
        legal &= s.Left >= 0 && s.HeightCm >= s.MinHeight && s.HeightCm <= s.MaxHeight;
        saved &= PlayerSpec.Decode(s.Encode())?.Encode() == s.Encode();
    }
    Check("an illegal player is always pulled back into the rules", legal);
    Check("players survive saving and loading", saved && Roster.Decode("junk").Count == 1 && PlayerSpec.Decode("1;x") == null);
    var tall = PlayerSpec.New(Archetype.TwoWay); var small = PlayerSpec.New(Archetype.TwoWay); tall.HeightCm += 12; small.HeightCm -= 12; tall.Fix(); small.Fix();
    Check("height trades speed for rebounding", tall.Rating(11) > small.Rating(11) && tall.Rating(12) < small.Rating(12));
    for (int a = 0; a < 8; a++) { var s = PlayerSpec.New((Archetype)a); Console.WriteLine($"      {Build.Labels[a],-14} new {s.Overall}, standard {(int)Build.Create((Archetype)a).R.Overall}, points left {s.Left}"); }
}

// --- a person mashing every button: nothing may break or stall
{
    bool ok = true; string why = "";
    for (int s = 0; s < 12 && ok; s++)
    {
        var cfg = Cfg(100 + s, Difficulty.Pro, 2 + s % 2); if (s % 3 == 2) { cfg.Full = true; cfg.QuarterSeconds = 60; Lineup.Fill(cfg, cfg.Home[0], new Archetype[0], 5); }
        var g = new GameSim(cfg); var seat = new Seat(0); var r = new Rng(s); var inp = default(PlayerInput); float last = 0;
        for (int i = 0; i < 60 * 60 * 15 && g.Phase != Phase.Over; i++)
        {
            if (i % 9 == 0)
            {
                var m = new Vector2(r.Range(-1, 1), r.Range(-1.3f, 0.9f)); var st = r.Chance(0.3f) ? new Vector2(r.Range(-1, 1), r.Range(-1, 1)) : Vector2.Zero;
                inp = new PlayerInput { Move = m, Stick = st, StickWorld = st, Sprint = r.Chance(0.5f), Stance = r.Chance(0.1f), Shoot = r.Chance(0.3f), Pass = r.Chance(0.12f), Bounce = r.Chance(0.06f), Lob = r.Chance(0.12f), Screen = r.Chance(0.05f), Icon = r.Chance(0.05f) };
            }
            seat.Apply(g, inp); g.Tick();
            foreach (var e in g.Events) if (e.Type == Ev.Score) last = g.Time;
            foreach (var p in g.Players) if (float.IsNaN(p.Pos.X) || p.Pos.Y > 2.5f || p.Pos.Y < -0.01f) { ok = false; why = $"seed {s} {p.Act} {p.Pos}"; }
            if (g.Time - last > 200) { ok = false; why = $"stalled seed {s} {g.Phase} {g.Ball.State}"; break; }
        }
    }
    Check("random button mashing never breaks a game", ok, why);
}

// --- experience, badges and saving them
{
    var s = PlayerSpec.New(Archetype.Slasher);
    var g = new GameSim(Cfg(4)); while (g.Phase != Phase.Over) g.Tick();
    var a = s.Progress.Finish(g, g.Players[0]);
    Check("a game pays experience and goes on the record", a.Xp > 0 && s.Progress.Record[0] + s.Progress.Record[1] == 1 && s.Progress.Record[2] == g.Players[0].Stats.Pts, $"{a.Xp} xp");
    var up = new Progress { Xp = Progress.Need(1) + Progress.Need(2) + 5 };
    s.Progress = up; s.Fix();
    Check("levels add attribute points", up.Level == 3 && up.Into == 5 && s.Left == 2 * Progress.PointsPerLevel, $"level {up.Level}, {s.Left} points");
    float before = s.ToBuild().R.Three; up.Counts[0] = 150;
    Check("a silver badge lifts its rating", up.Tier(0) == 2 && s.ToBuild().R.Three == before + 4);
    Check("progress survives saving, and old saves still load", PlayerSpec.Decode(s.Encode()).Encode() == s.Encode()
        && PlayerSpec.Decode("1;Old;2;0;193;90;202;50;5;0;1;0;1;" + string.Join(",", s.Points))?.Name == "Old"
        && PlayerSpec.Decode("2;Old;2;0;193;90;202;50;5;0;1;0;1;" + string.Join(",", s.Points) + ";" + s.Progress.Encode()) is { TopStyle: 3, BottomStyle: 1, SockStyle: 1 }
        && PlayerSpec.Decode(new PlayerSpec { HeightCm = 190, WeightKg = 90, WingspanCm = 195, TopStyle = 6, BottomStyle = 7, SockStyle = 99 }.Encode()) is { TopStyle: 6, BottomStyle: 7, SockStyle: 3 }
        && Progress.Decode("-5/x,-1/9999999999").Xp == 0);
    var other = s.Rebuild(Archetype.StretchBig, BodyType.Male);
    Check("changing archetype keeps level and badges", other.Progress.Level == 3 && other.Progress.Counts[0] == 150 && other.Left == 0);
    var max = new PlayerSpec { Archetype = Archetype.TwoWay, HeightCm = 198, WeightKg = 98, WingspanCm = 206, Progress = new Progress { Xp = 9999999 } }; max.AutoSpend();
    Check("a top level player can reach every cap", Enumerable.Range(0, 16).All(i => max.Rating(i) == max.Cap(i)), $"level {max.Progress.Level}, {max.Left} left over");
}

// --- faces
{
    string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../Assets/Resources/Faces"));
    bool whole = true, near = true, calm = true; float most = 0;
    foreach (bool female in new[] { false, true })
    {
        var h = new Heads(System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir, "Heads_" + (female ? "F" : "M") + ".bytes")));
        for (int f = 0; f < Faces.Count; f++) whole &= System.IO.File.Exists(System.IO.Path.Combine(dir, Faces.File(f, female) + ".jpg")) && Faces.Skin(f, female) < PlayerSpec.Skins.Length;
        for (int i = 0; i < h.Points; i++)
        {
            near &= Vector3.Distance(h.At(h.Find(h.At(i) + new Vector3(0.0001f, -0.0001f, 0.0001f))), h.At(i)) < 0.0005f;
            for (int f = 0; f < Faces.Count; f++)
            {
                float m = h.Move(f, i).Length(); most = MathF.Max(most, m);
                if (h.At(i).Y < h.Lowest + 0.005f) calm &= m < 0.001f;
            }
        }
        near &= h.Find(new Vector3(0, 1, 0)) < 0;
    }
    Check("every face has its files, and bends the head a little but never the neck", whole && near && calm && most > 0.01f && most < 0.03f, $"{most * 100:0.0} cm at most");
    bool bad = false; try { new Heads(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }); } catch (System.IO.InvalidDataException) { bad = true; }
    Check("a broken faces file is turned down", bad);
    var s = PlayerSpec.New(Archetype.Slasher, BodyType.Female); s.Face = 9;
    string old = s.Encode(); old = old.Substring(0, old.LastIndexOf(','));
    Check("a face is saved, and a player from before faces gets their archetype's", PlayerSpec.Decode(s.Encode()).Face == 9 && s.ToBuild().Face == 9 && PlayerSpec.Decode(old).Face == Faces.Usual(Archetype.Slasher, true)
        && s.Rebuild(Archetype.Lockdown, BodyType.Female).Face == 9 && PlayerSpec.Decode(s.Encode() + "9").Face == Faces.Count - 1);
}

// --- shootaround
{
    var g = new GameSim(new GameConfig { Practice = true, Home = new[] { Build.Create(Archetype.Sharpshooter) }, Away = new Build[0] });
    var me = g.Players[0]; bool live = true; float idle = 0, worst = 0; var r = new Rng(2);
    for (int i = 0; i < 60 * 240; i++)
    {
        bool mine = g.Holder == me;
        g.Human[0] = new PlayerInput { Shoot = mine && (me.Act != Act.Gather ? i % 40 == 0 : me.Meter < 0.97f), Move = i % 200 < 60 ? new Vector2(MathF.Sin(i / 200), MathF.Cos(i / 200)) * 0.6f : default };
        g.Tick(); live &= g.Phase == Phase.Live; idle = mine ? 0 : idle + GameSim.Dt; worst = MathF.Max(worst, idle);
    }
    Check("shootaround never stops and the ball always comes back", live && me.Stats.Fgm > 20 && worst < 9, $"{me.Stats.Fgm}/{me.Stats.Fga}, longest wait {worst:0.0} s");
    Check("shootaround pays a little and stays off the record", new Progress().Practice(me) is { Xp: > 0 and <= 50 });
}

// --- the shootaround behind the main menu
{
    var full = new[] { Archetype.Slasher, Archetype.HiFlyer, Archetype.Sharpshooter, Archetype.GlassCleaner, Archetype.Playmaker };
    bool apart = true, busy = true, smooth = true, basket = true, clear = true, backward = true; int seen = 0, shown = 0; var taken = new int[5, 5]; float low = 99, high = 0; var spots = new HashSet<(int, int)>();
    foreach (int n in new[] { 1, 2, 5 })
    {
        var w = new Warmup(full.Take(n).Select(Build.Create).ToArray(), 7 + n); var eye = new Drone(w); var idle = new float[n]; var was = eye.At; var pace = Vector3.Zero;
        for (int k = 0; k < 60 * 180; k++)
        {
            w.Tick(); eye.Step(GameSim.Dt);
            var v = (eye.At - was) / GameSim.Dt; backward &= eye.Age > Drone.Leave || (v.Z > -0.001f && MathF.Abs(v.Y) < 0.01f); smooth &= v.Length() < 4 && (k == 0 || (v - pace).Length() < 0.1f); pace = v; was = eye.At;
            if (eye.Age > Drone.Leave + Drone.Climb + 2)
            {
                // Short of the leaves, and over the fence and the backboard.
                clear &= eye.At.X is > -10 and < 10 && eye.At.Z is > -5.1f and < 19 && eye.At.Y > 4.8f;
                low = MathF.Min(low, eye.At.Y); high = MathF.Max(high, eye.At.Y);
                // A 46 degree lens is 23 up and down from the middle, and the menu covers the left of the picture.
                var aim = Vector3.Normalize(eye.To - eye.At); var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, aim)); var top = Vector3.Cross(aim, right);
                bool In(Vector3 at) { var d = at - eye.At; float z = Vector3.Dot(d, aim), x = Vector3.Dot(d, right) / z; return z > 0 && x is > -0.27f and < 0.58f && MathF.Abs(Vector3.Dot(d, top)) < 0.42f * z; }
                basket &= In(new Vector3(0, 3.05f, 0));
                // From behind, the line to the rim has to pass over the backboard.
                if (eye.At.Z < -0.38f) basket &= M.Lerp(3.05f, eye.At.Y, 0.38f / -eye.At.Z) > 3.97f;
                for (int i = 0; i < n; i++) { seen++; if (In(w.At(i).Pos + Vector3.UnitY)) shown++; clear &= (w.Games[i].Ball.Pos - eye.At).Length() > 1.5f; }
                if (n == 5 && k % 60 == 0) spots.Add(((int)MathF.Round(eye.At.X / 4), (int)MathF.Round(eye.At.Z / 4)));
            }
            for (int i = 0; i < n; i++)
            {
                idle[i] = w.Games[i].Events.Any(e => e.Type is Ev.Release or Ev.Dunk) ? 0 : idle[i] + GameSim.Dt; busy &= idle[i] < 35;
                clear &= (w.At(i).Pos + new Vector3(0, 1, 0) - eye.At).Length() > 1;
                for (int j = 0; j < i; j++) apart &= M.FlatDist(w.At(i).Pos, w.At(j).Pos) > 0.5f || MathF.Abs(w.At(i).Pos.Y - w.At(j).Pos.Y) > 1;
            }
        }
        if (n == 5) for (int i = 0; i < n; i++) for (int s = 0; s < 5; s++) taken[i, s] = w.Taken[i, s];
    }
    int Of(int i, Warmup.Shot s) => taken[i, (int)s]; int All(int i) => Enumerable.Range(0, 5).Sum(s => taken[i, s]);
    Check("menu shootaround: slashers and leapers mostly dunk, shooters mostly shoot threes, big men score inside",
        Of(0, Warmup.Shot.Dunk) * 2 > All(0) && Of(1, Warmup.Shot.Dunk) * 4 > All(1) * 3 && Of(2, Warmup.Shot.Three) * 4 > All(2) * 3 && Of(3, Warmup.Shot.Dunk) + Of(3, Warmup.Shot.PutBack) == All(3) && All(3) > 5,
        string.Join(", ", Enumerable.Range(0, 5).Select(i => $"{full[i]} {All(i)} shots")));
    Check("menu shootaround: nobody gets stuck or stands in anyone else", busy && apart);
    Check("menu camera: one smooth shot with no cuts, clear of the players, the ball and the park", smooth && clear);
    Check("menu camera: backs off before it goes up, then flies round the basket, high and low, and never loses sight of it", backward && basket && shown > seen * 0.6f && low < 6 && high > 8 && spots.Count > 10,
        $"{low:0.0} to {high:0.0} m up, players in view {100f * shown / seen:0}% of the time");
}

// --- tutorial: a scripted learner does what each lesson asks
{
    string Learn(Build b, bool idle, out float time)
    {
        var t = new Tutorial(b); var seat = new Seat(0); var g = t.Game; var took = new float[Tutorial.Lessons.Length]; time = 0; int swaps = 0;
        for (int i = 0; !t.Finished && time < 900; i++, time += GameSim.Dt)
        {
            if (t.Game != g) { g = t.Game; seat = new Seat(0); swaps++; }
            var me = g.Players[0]; bool mine = g.Holder == me; var inp = new PlayerInput(); took[t.Step] += GameSim.Dt;
            Vector2 To(Vector3 v) { var d = v - me.Pos; d.Y = 0; return d.Length() < 0.3f ? default : new Vector2(d.X, d.Z) / MathF.Max(1, d.Length()); }
            if (!idle) switch (t.Step)
            {
                case 0: inp.Move = new Vector2(MathF.Sin(time), MathF.Cos(time)); break;
                case 1: inp.Move = new Vector2(MathF.Sin(time), MathF.Cos(time)); inp.Sprint = true; break;
                case 2: if (i % 60 < 5) { inp.Stick = new Vector2(1, 0); inp.StickWorld = new Vector2(1, 0); } break;
                case 3: inp.Move = me.Act == Act.Gather ? default : To(new Vector3(0, 0, 4.5f)); inp.Shoot = mine && (me.Act == Act.Gather ? me.Meter < 0.97f : inp.Move == default && i % 40 < 3); break;
                case 4: inp.Move = To(mine ? new Vector3(0, 0, 1) : new Vector3(0, 0, 5)); if (mine && i % 30 < 5 && me.Pos.Z < 2.6f) inp.Stick = new Vector2(0, 1); break;
                case 5: inp.Pass = mine && i % 60 < 5; break;
                case 6: var o = g.Players[1]; inp.Move = To(o.Pos * 0.85f); inp.Lob = o.Act == Act.Gather && o.Meter > 0.75f || g.Holder == null; inp.Shoot = i % 70 < 4; break;
                case 7: inp.Move = To(g.Ball.PredictAt(2.6f)); if (g.Ball.State == BallState.Loose && g.Ball.Pos.Y < 3.4f && i % 10 < 5) inp.Lob = true; break;
            }
            seat.Apply(g, inp); t.Before(); g.Tick(); t.After();
        }
        return $"{(t.Finished ? "done" : "stuck at " + t.Now.Title)}, {swaps} new games, seconds per lesson {string.Join(" ", took.Select(x => $"{x:0}"))}";
    }
    var runs = Enumerable.Range(0, 8).Select(a => (Learn(Build.Create((Archetype)a), false, out float s), s)).ToArray();
    foreach (var r in runs) Console.WriteLine("      " + r.Item1);
    Check("every archetype can finish the tutorial", runs.All(r => r.Item1.StartsWith("done")));
    Check("the tutorial waits for someone who does nothing", Learn(Build.Create(Archetype.Slasher), true, out _).StartsWith("stuck at Move"));
    var skip = new Tutorial(Build.Create(Archetype.Slasher)); for (int i = 0; i < 8; i++) skip.Skip();
    Check("every lesson can be skipped", skip.Finished);
}

// --- rebounding: the computer plays slot 0 except on misses, where a person with late, rough timing takes over
{
    int misses = 0, near = 0, got = 0, boxed = 0;
    for (int s = 0; s < 40; s++)
    {
        var g = new GameSim(Cfg(s)); var me = g.Players[0]; var r = new Rng(s + 900); bool live = false, close = false, offRim = false; float wait = 0, press = -1; int before = 0; Vector2 err = default;
        while (g.Phase != Phase.Over && g.Time < 1200)
        {
            bool air = g.Phase == Phase.Live && (g.Ball.State == BallState.Shot || g.Ball.State == BallState.Loose && g.Ball.Shooter >= 0);
            if (air && !live) { live = true; close = offRim = false; wait = 0; press = -1; before = me.Stats.Reb; err = new Vector2(r.Gauss(), r.Gauss()) * 0.7f; }
            if (!air && live) { live = false; if (g.Ball.State == BallState.Held && (g.Players.Any(p => p.Stats.Reb > 0))) { misses++; if (close) { near++; if (me.Stats.Reb > before) got++; } } }
            g.Human[0] = null;
            if (air && me.CanAct | me.Act == Act.Jump)
            {
                wait += GameSim.Dt; var to = g.Ball.State == BallState.Shot ? new Vector3(0, 0, 1.4f) : g.Ball.PredictAt(1.5f); var d = new Vector2(to.X - me.Pos.X, to.Z - me.Pos.Z) + err;
                bool loose = g.Ball.State == BallState.Loose; if (loose && d.Length() < 2.6f) close = true; offRim |= g.Events.Any(e => e.Type is Ev.Rim or Ev.Board);
                if (press < 0 && (loose || offRim) && g.Ball.Vel.Y < 0.5f && d.Length() < 2.4f) press = wait + 0.12f + MathF.Abs(r.Gauss()) * 0.1f;
                bool up = press > 0 && wait >= press && wait < press + 0.08f;
                var i = new PlayerInput { Move = wait < 0.25f || d.Length() < 0.3f ? default : d / MathF.Max(1, d.Length()), Lob = up };
                g.Human[0] = i;
            }
            g.Tick();
        }
    }
    // Boxing out: my man starts closer to the ball's side than the drop point, and I hold the button and nothing else.
    float Gap(bool box)
    {
        float sum = 0; var g = new GameSim(new GameConfig { Seed = 3, Home = new[] { Build.Create(Archetype.TwoWay) }, Away = new[] { Build.Create(Archetype.TwoWay) } });
        while (g.Phase != Phase.Live) g.Tick();
        for (int n = 0; n < 12; n++)
        {
            var me = g.Players[0]; var man = g.Players[1]; me.Pos = new Vector3(0, 0, 4); man.Pos = new Vector3(0.9f, 0, 4.6f); me.Vel = man.Vel = default; g.TossMiss(); g.Ball.Shooter = 1;
            float least = 9;
            for (int i = 0; i < 90 && g.Ball.State != BallState.Held; i++) { g.Human[0] = new PlayerInput { Stick = new Vector2(0, box ? -1 : 0) }; g.Human[1] = new PlayerInput { Move = new Vector2(man.Pos.X, man.Pos.Z) * -0.4f }; g.Tick(); least = MathF.Min(least, M.FlatDist(man.Pos, new Vector3(0, 0, 1))); }
            sum += least / 12;
        }
        return sum;
    }
    Check("boxing out keeps an opponent off the rim", Gap(true) > Gap(false) + 0.5f, $"they get within {Gap(true):0.0} m, or {Gap(false):0.0} m without it");
    Check("a person near a miss gets a fair share of the rebounds", got > near * 0.35f, $"{got} of {near} near, {misses} misses");
}

// --- offense: size it up, run something, and keep moving, for the computer and for a person's teammate
{
    (float held, float moved, float still, int used, int shots) Watch(bool person)
    {
        var held = new List<float>(); int moved = 0, used = 0, still = 0, off = 0;
        for (int s = 0; s < 16; s++)
        {
            var g = new GameSim(Cfg(700 + s)); int last = -1, moves = 0; float got = 0, mine = 0; var was = new Act[4];
            while (g.Phase != Phase.Over && g.Time < 1500)
            {
                // The person brings it to the top, waits two seconds and passes.
                var me = g.Players[0]; bool on = person && g.Holder == me && g.Phase == Phase.Live && !g.NeedsClear; mine = on ? mine + GameSim.Dt : 0;
                g.Human[0] = on ? new PlayerInput { Move = new Vector2(-me.Pos.X, 7.6f - me.Pos.Z) * 0.5f, Pass = mine > 2 && (int)(mine * 10) % 3 == 0 } : null;
                int screen = g.ScreenFor; g.Tick(); if (screen >= 0 && g.ScreenFor < 0) used++;
                var h = g.Holder; if (g.Phase != Phase.Live || h == null) { if (g.Ball.State != BallState.Pass) last = -1; for (int k = 0; k < 4; k++) was[k] = g.Players[k].Act; continue; }
                if (h.Id != last || g.NeedsClear) { last = h.Id; got = g.Time; moves = 0; }
                if (h.Act == Act.Dribble && was[h.Id] != Act.Dribble) moves++;
                if (h.Act == Act.Gather && was[h.Id] != Act.Gather && (!person || h.Id == 1)) { held.Add(g.Time - got); if (moves > 0) moved++; }
                foreach (var p in g.Players) { was[p.Id] = p.Act; if (p.Team == h.Team && p != h && !g.NeedsClear) { off++; if (p.Speed < 0.5f) still++; } }
            }
        }
        held.Sort(); return (held[held.Count / 2], moved / (float)held.Count, still / (float)off, used, held.Count);
    }
    var cpu = Watch(false); var mate = Watch(true);
    string Say((float held, float moved, float still, int used, int shots) w) => $"{w.shots} jump shots, held {w.held:0.0} s, {100 * w.moved:0}% after a dribble move, {w.used} screens used, off the ball standing {100 * w.still:0}% of the time";
    Check("the computer works for a jump shot", cpu.held > 1.8f && cpu.moved > 0.4f && cpu.used > 50 && cpu.still < 0.35f, Say(cpu));
    Check("a teammate holds or dribbles before shooting a person's pass", mate.held > 1.5f && mate.still < 0.35f, Say(mate));
}

// --- team habits taken from game film: boxing out, help on the far side, a safety, and screens away from the ball
{
    int o = 0, d = 0, safe = 0, misses = 0, body = 0, near = 0, nn = 0, fn = 0, screens = 0, posts = 0; float nearSum = 0, farSum = 0;
    for (int s = 0; s < 16; s++)
    {
        var g = new GameSim(Cfg(900 + s, Difficulty.Pro, 3)); bool was = false, post = false; var still = new int[6];
        while (g.Phase != Phase.Over && g.Time < 900)
        {
            g.Tick();
            if (g.Phase != Phase.Live) { was = false; continue; }
            bool now = g.Ball.Shooter >= 0 && g.Rebounding;
            if (now && !was) { misses++; if (g.Players.Any(p => p.Team == g.Possession && Court.DistToRim(p.Pos) > 5)) safe++; if (g.Players.Any(p => p.BoxOut)) body++; }
            was = now;
            var h = g.Holder;
            if (h == null) { post = false; continue; }
            if (h.Post && !post) posts++;
            post = h.Post;
            if (Court.DistToRim(h.Pos) < 5) continue;
            foreach (var p in g.Players)
            {
                if (p.Team == h.Team) { if (p != h) { bool on = p.Speed < 0.4f && g.Opponents(p).Any(x => x.Guards != h.Slot && x.Guards != p.Slot && M.FlatDist(x.Pos, p.Pos) < 0.95f); still[p.Id] = on ? still[p.Id] + 1 : 0; if (still[p.Id] == 12) screens++; } continue; }
                var m = g.Players.First(x => x.Team == h.Team && x.Slot == p.Guards);
                if (m == h || Court.DistToRim(m.Pos) < 5) continue;
                float gap = M.FlatDist(p.Pos, m.Pos), ball = M.FlatDist(m.Pos, h.Pos);
                if (ball < 5) { nearSum += gap; nn++; } else if (ball > 8) { farSum += gap; fn++; }
            }
        }
        foreach (var p in g.Players) { o += p.Stats.OReb; d += p.Stats.DReb; }
    }
    Check("the defense gets most of the rebounds", 100f * d / (o + d) is > 58 and < 80, $"{100f * d / (o + d):0}% of {o + d}");
    Check("computer players box out", body > misses * 0.3f, $"someone has a body on someone for {body} of {misses} misses");
    Check("someone stays back when a shot goes up", safe > misses * 0.55f, $"{safe} of {misses}");
    Check("help defenders drop off on the far side and stay close next to the ball", farSum / fn > nearSum / nn + 0.5f, $"{farSum / fn:0.0} m and {nearSum / nn:0.0} m");
    Check("they screen away from the ball and post up", screens > 32 && posts > 16, $"{screens} screens, {posts} post ups in 16 games");
}

// --- replays
{
    int clips = 0; bool whole = true, moves = true; var names = new HashSet<string>(); int winners = 0, capped = 0;
    for (int s = 0; s < 6; s++)
    {
        var g = new GameSim(Cfg(s)); var reel = new Reel(); var dolls = g.Players.Select(_ => new Ragdoll()).ToArray(); bool Same(float[] f) => f.Length == Reel.Head + Reel.Per * 4;
        while ((g.Phase != Phase.Over || g.PhaseTime < 4) && g.Time < 1500) { g.Tick(); for (int i = 0; i < 4; i++) dolls[i].Step(g.Players[i], g.Ball, g.Time, GameSim.Dt, g.Turned); reel.Add(g, dolls); }
        clips += reel.Clips.Count; capped = Math.Max(capped, reel.Clips.Count); if (reel.Clips.Last().Name.StartsWith("Game winner")) winners++;
        whole &= reel.Last().Frames.Length == Reel.Keep && reel.Clips.All(c => (c.Frames.Length == Reel.Before + Reel.After || c == reel.Clips[0] && c.Frames.Length > Reel.After) && c.Frames.All(Same));
        foreach (var c in reel.Clips) { names.Add(c.Name.Split(',')[0]); for (int i = 1; i < c.Frames.Length; i++) moves &= MathF.Abs(c.Frames[i][0] - c.Frames[i - 1][0]) < 1.2f && c.Frames[i].All(float.IsFinite); }
    }
    Check("every game ends with a clip of the winner", winners == 6, $"{clips} clips in 6 games: {string.Join(", ", names)}");
    Check("clips are whole, smooth and capped", whole && moves && capped <= Reel.MaxClips);
}
if (args.Length > 0 && args[0] == "tutorial") return failed;

// --- dribble moves, dunks and the animation builder
{
    // How far the ball is from the middle of each part of the body, less how thick both are. Below zero they overlap.
    float Room(float[] f, Build b)
    {
        Vector3 At(int j) => new Vector3(f[Reel.Head + 3 + j * 3], f[Reel.Head + 4 + j * 3], f[Reel.Head + 5 + j * 3]); var ball = new Vector3(f[0], f[1], f[2]); float least = 9, size = b.Height / 1.95f;
        void Part(int a, int c, float thick) => least = MathF.Min(least, M.SegDist3(ball, At(a), At(c)) - thick * size - Court.BallR);
        Part(J.Pelvis, J.Neck, 0.13f); Part(J.Neck, J.Head, 0.09f);
        for (int k = 0; k < 2; k++) { Part(J.HipL + k, J.KnL + k, 0.08f); Part(J.KnL + k, J.FtL + k, 0.055f); }
        return least;
    }
    foreach (bool dunks in new[] { false, true })
    {
        float room = 9, jump = 0, reach = 0, rim = 0; string tight = "", far = "", quick = "";
        foreach (var type in new[] { Archetype.Playmaker, Archetype.Slasher, Archetype.GlassCleaner })
            foreach (bool lefty in new[] { false, true })
            {
                var build = Build.Create(type); build.Lefty = lefty; var lab = new MoveLab(MoveBook.Default, build);
                for (int m = 0; m < MoveBook.Size; m++)
                {
                    if (MoveBook.IsDunk(m) != dunks) continue;
                    lab.Open(m); var clip = lab.Clip;
                    for (int i = lab.From - 20; i < (dunks ? lab.To : lab.To + 30); i++)
                    {
                        float[] f = lab.Film[i], w = lab.Film[i - 1]; var ball = new Vector3(f[0], f[1], f[2]); float r = Room(f, build); if (r < room) { room = r; tight = $"{clip.Name}, {type}"; }
                        float step = (ball - new Vector3(w[0], w[1], w[2])).Length(); if (step > jump) { jump = step; quick = clip.Name; }
                        // Somebody has hold of it, except while a dribble is on its way to the floor and back.
                        float hand = 9; for (int h = 0; h < 2; h++) hand = MathF.Min(hand, (new Vector3(f[6 + (J.HaL + h) * 3], f[7 + (J.HaL + h) * 3], f[8 + (J.HaL + h) * 3]) - ball).Length());
                        if (i > lab.From + 8 && i < lab.To - 1 && (dunks || lab.When(i) < clip.FloorAt - 0.15f) && hand > reach) { reach = hand; far = clip.Name; }
                    }
                    if (dunks) { float[] e = lab.Film[lab.To - 1]; rim = MathF.Max(rim, (new Vector3(e[0], e[1], e[2]) - Court.Rim).Length()); }
                }
            }
        string what = dunks ? "dunks" : "dribble moves";
        Check($"{what}: the ball never goes into the body", room > -0.03f, $"closest {100 * room:0.0} cm ({tight})");
        Check($"{what}: the ball moves smoothly and stays in the hand", jump < 0.34f && reach < 0.33f, $"at most {100 * jump:0} cm a frame ({quick}), hand within {100 * reach:0} cm of its middle ({far})");
        if (dunks)
        {
            float snap = 0; var lab = new MoveLab(MoveBook.Default, Build.Create(Archetype.Slasher)); lab.Open(MoveBook.Dribbles);
            Vector3 Arm(int i, int h) { float[] f = lab.Film[i]; Vector3 At(int j) => new Vector3(f[6 + j * 3], f[7 + j * 3], f[8 + j * 3]); return At(J.HaL + h) - At(J.ShL + h); }
            for (int i = lab.To + 1; i < lab.To + 36; i++) for (int h = 0; h < 2; h++) snap = MathF.Max(snap, (Arm(i, h) - Arm(i - 1, h)).Length());
            Check("arms come down from the rim smoothly", snap < 0.16f, $"at most {100 * snap:0} cm a frame");
        }
        if (dunks) Check("every dunk ends at the rim, whatever the build and hand", rim < 0.35f, $"{100 * rim:0} cm from the middle");
    }

    // The run carries them through the rim, and a hand in the way can stop it.
    {
        var past = new List<float>(); var land = new List<float>(); var outs = new List<float>(); var slow = new List<float>(); int hitch = 0; float fence = -9, pole = 9; float rear = 9, held = 0, board = 9, hop = 0; int dunks = 0, met = 0, posters = 0; var styles = new SortedDictionary<string, int>();
        for (int q = 0; q < 16; q++)
        {
            var g = new GameSim(Cfg(q)); var from = new Vector3[4]; var did = new Act[4]; var late = new float[4]; var stop = new float[4]; var far = new float[4]; var pace = new float[4]; var quick = new float[4]; var was = new Vector3[4]; var dolls = g.Players.Select(_ => new Ragdoll()).ToArray();
            while (g.Phase != Phase.Over && g.Time < 400)
            {
                g.Tick();
                for (int i = 0; i < 4; i++)
                {
                    var p = g.Players[i]; dolls[i].Step(p, g.Ball, g.Time, GameSim.Dt);
                    if (p.Act == Act.Dunk && did[i] != Act.Dunk) { dunks++; styles[p.Dunk.ToString()] = styles.GetValueOrDefault(p.Dunk.ToString()) + 1; from[i] = M.Flat(p.Pos); quick[i] = p.Speed; }
                    if (did[i] == Act.Dunk && p.Act != Act.Dunk && p.Act != Act.Hang) met++;
                    if (did[i] == Act.Dunk && p.Act == Act.Hang) late[i] = g.Time;
                    if (p.Act == Act.Hang) held = MathF.Max(held, g.Time - late[i]);
                    if (did[i] is Act.Dunk or Act.Hang or Act.Jump && p.Act is Act.Dunk or Act.Hang or Act.Jump && late[i] > 0) hop = MathF.Max(hop, M.FlatDist(p.Pos, was[i]));
                    if (late[i] > 0 && p.Act == Act.Free && p.Pos.Y <= 0) { var way = M.Norm(-from[i], default); past.Add(Vector3.Dot(M.Flat(p.Pos), way)); land.Add(M.Flat(p.Vel).Length()); far[i] = 0; stop[i] = g.Time + 0.7f; late[i] = 0; }
                    if (p.Act is Act.Hang) foreach (int j in new[] { J.Head, J.Chest }) if (MathF.Abs(dolls[i].Pos[j].X) < Court.BoardHalfW && dolls[i].Pos[j].Y + 0.1f > Court.BoardBottom) board = MathF.Min(board, MathF.Abs(dolls[i].Pos[j].Z - Court.BoardZ));
                    if (stop[i] > 0 && g.Time > stop[i]) { stop[i] = 0; if (quick[i] > 4) outs.Add(far[i]); else if (quick[i] < 2.5f) slow.Add(far[i]); } if (stop[i] > 0) far[i] = MathF.Max(far[i], p.Pos.Length()); float v1 = M.FlatDist(p.Pos, was[i]) / GameSim.Dt; if (did[i] == Act.Dunk && p.Act == Act.Hang && v1 < pace[i] * 0.6f) hitch++; pace[i] = v1;
                    foreach (int j in new[] { J.HaL, J.HaR, J.ElL, J.ElR, J.ShL, J.ShR, J.Head, J.FtL, J.FtR }) { var at = dolls[i].Pos[j]; if (g.Phase == Phase.Live || g.Phase == Phase.Dead) fence = MathF.Max(fence, MathF.Max(Court.FenceBackZ - at.Z, MathF.Abs(at.X) - Court.FenceX)); if (at.Y < 2.1f) pole = MathF.Min(pole, M.FlatDist(at, new Vector3(0, 0, -1.95f))); }
                    rear = MathF.Min(rear, p.Pos.Z); did[i] = p.Act; was[i] = p.Pos;
                    foreach (var e in g.Events) if (i == 0 && e.Type == Ev.Poster) posters++;
                }
            }
        }
        past.Sort(); outs.Sort(); slow.Sort(); land.Sort(); Console.WriteLine($"      {dunks} dunks, {string.Join(", ", styles.Select(s => $"{s.Key} {s.Value}"))}, stopped {met}, posters {posters}, behind {rear:0.0}, board {board:0.00}, hop {hop:0.00}, hitches {hitch}, fence {fence:0.00}, pole {pole:0.00}");
        Check("the run carries a dunker on past the rim", past.Count > 60 && past[past.Count / 2] > 0.4f && outs[outs.Count / 2] > 1.5f && outs[outs.Count / 2] > slow[slow.Count / 2] + 0.4f && land[land.Count / 2] > 1 && held < 1.3f && hop < 0.2f && hitch == 0 && fence < -0.02f && pole > 0.19f, $"half land over {past[past.Count / 2]:0.0} m beyond the middle and run on to {outs[outs.Count / 2]:0.0} m ({slow[slow.Count / 2]:0.0} m from a slow start), landing at {land[land.Count / 2]:0.0} m/s, hanging {held:0.0} s at most");
    }

    // Which dunk each stick direction asks for, and a defender going up with them.
    {
        DunkStyle? Go(Archetype type, float x, float y, int seed, bool wall, out bool good, out bool swat)
        {
            var g = new GameSim(new GameConfig { Seed = seed, Home = new[] { Build.Create(type) }, Away = new[] { Build.Create(Archetype.GlassCleaner) } }); g.Human[0] = g.Human[1] = default(PlayerInput); var p = g.Players[0]; var o = g.Players[1]; DunkStyle? got = null; good = swat = false;
            for (int i = 0; i < 20000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0); i++) { if (g.Phase == Phase.Live) g.CheckTo(0); g.Tick(); }
            p.Pos = new Vector3(0.4f, 0, 7.5f); int since = -1;
            for (int i = 0; i < 400 && since < 90; i++)
            {
                var to = M.Norm(-p.Pos, default); bool near = Court.DistToRim(p.Pos) < (y < 0 && type == Archetype.HiFlyer ? 4.8f : 3f); if (since < 0 && !wall) o.Pos = new Vector3(7, 0, 12); if (since < 0 && wall) { o.Pos = new Vector3(0, 0, 0.9f); o.Vel = default; }
                g.Human[0] = since >= 0 ? default : new PlayerInput { Move = new Vector2(to.X, to.Z), Sprint = true, Stick = near ? new Vector2(x, y) : default };
                g.Human[1] = new PlayerInput { Stick = wall ? Vector2.UnitY : default, StickWorld = new Vector2(0, 1), Lob = wall && since >= 9 };
                g.Tick(); if (p.Act == Act.Dunk && since < 0) { since = 0; got = p.Dunk; } else if (since >= 0) since++;
                foreach (var e in g.Events) good |= e.Type == Ev.Dunk; swat |= o.Stats.Blk > 0;
            }
            return got;
        }
        string Ask(Archetype a, float x, float y) => Go(a, x, y, 3, false, out _, out _).ToString();
        string asked = $"{Ask(Archetype.HiFlyer, 0, 1)} {Ask(Archetype.HiFlyer, 1, 0)} {Ask(Archetype.HiFlyer, -1, 0)} {Ask(Archetype.HiFlyer, 0.7f, 0.7f)} {Ask(Archetype.HiFlyer, 0.7f, -0.7f)} {Ask(Archetype.GlassCleaner, 0.7f, -0.7f)}", straight = Ask(Archetype.HiFlyer, 0, -1);
        Check("the stick picks the dunk, and only the best leapers get the biggest", asked == "OneHand Windmill Cradle Tomahawk Windmill360 Spin360" && straight is "BetweenLegs" or "Legs360", $"{asked} {straight}");
        int downed = 0, stopped = 0, n = 40; for (int q = 0; q < n; q++) { Go(Archetype.Slasher, 0, 1, q, true, out bool good, out bool swat); if (good) downed++; if (swat) stopped++; }
        Check("a big man going up at the rim stops some dunks and gets dunked on by others", stopped > n / 8 && downed > n / 8, $"{stopped} blocked and {downed} made of {n}");
    }

    // The big ones: a steady flight from well out, a turn that does not stop at the rim, and arms that never go through the iron.
    {
        float near = 9, slow = 9, fast = 0, after = 9, iron = 9; string bad = "";
        foreach (float side in new[] { -3f, 0.3f, 3f })
        {
            var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.HiFlyer) }, Away = new Build[0] }); var p = g.Players[0]; var doll = new Ragdoll(); g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
            p.Pos = new Vector3(side, 0, 9); bool up = false; var was = p.Pos; float face = 0, turned = 0; int since2 = -1;
            for (int i = 0; i < 300 && since2 < 25; i++)
            {
                var to = M.Norm(-p.Pos, default); bool go = Court.DistToRim(p.Pos) < 5.2f && p.Act == Act.Free && since2 < 0;
                g.Human[0] = since2 >= 0 || p.Act == Act.Dunk ? default : new PlayerInput { Move = new Vector2(to.X, to.Z), Sprint = true, Stick = go ? new Vector2(0.7f, -0.7f) : default }; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt);
                float v = M.FlatDist(p.Pos, was) / GameSim.Dt, yaw = p.Facing + p.Spin;
                if (p.Act == Act.Dunk && p.Dunk != DunkStyle.Windmill360) bad = p.Dunk.ToString();
                if (p.Act == Act.Dunk && p.Pos.Y > 0) { if (!up) near = MathF.Min(near, Court.DistToRim(was)); else { slow = MathF.Min(slow, v); fast = MathF.Max(fast, v); } up = true; }
                if (up && p.Act != Act.Dunk) { if (++since2 > 0 && since2 < 18) turned += yaw - face; if (since2 == 18) after = MathF.Min(after, MathF.Abs(turned)); }
                if (up) for (int h = 0; h < 2; h++) for (int k = 0; k <= 8; k++) { var q = Vector3.Lerp(doll.Pos[J.ElL + h], doll.Pos[J.HaL + h], k / 8f); iron = MathF.Min(iron, (q - Court.Rim - M.Norm(M.Flat(q), Vector3.UnitZ) * Court.RimR).Length()); }
                was = p.Pos; face = yaw;
            }
            if (!up) bad = "no dunk";
        }
        Check("a 360 takes off from well out, flies at one speed and keeps turning past the rim", bad == "" && near > 3 && slow > 3.5f && fast - slow < 0.4f && after > 0.35f, $"{bad} off the floor {near:0.0} m out, {slow:0.0} to {fast:0.0} m/s in the air, {after * 57.3f:0} degrees more after the rim");
        // Pressed from 8 m out and held, or tapped a little early, it still goes up, with the whole gather, for a Slasher too.
        string early = ""; float dip = 9;
        foreach (var type in new[] { Archetype.Slasher, Archetype.HiFlyer }) foreach (float y in new[] { 1f, -1f }) foreach (bool tap in new[] { false, true })
        {
            var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(type) }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
            p.Pos = new Vector3(0.3f, 0, 11); bool went = false; float floor = 0; int asked = 0;
            for (int i = 0; i < 300 && !(went && p.Act != Act.Dunk); i++)
            {
                bool ask = Court.DistToRim(p.Pos) < 8.2f; if (ask) asked++;
                g.Human[0] = new PlayerInput { Move = new Vector2(0, -1), Sprint = true, Stick = ask && (!tap || asked < 6) ? new Vector2(0, y) : default }; g.Tick();
                if (p.Act == Act.Dunk) { went = true; if (p.Pos.Y <= 0) floor += GameSim.Dt; }
            }
            if (!went) early += $" {type} {(y > 0 ? "up" : "down")} {(tap ? "tap" : "hold")}"; else if (y < 0) dip = MathF.Min(dip, floor);
        }
        // Late at a sprint, and from a standing start well out.
        float holds = 9; string dead = "";
        foreach (var type in new[] { Archetype.Slasher, Archetype.HiFlyer }) foreach (float y in new[] { 1f, -1f }) foreach (bool stand in new[] { false, true })
        {
            var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(type) }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
            p.Pos = new Vector3(0.3f, 0, 9.5f); p.Vel = default; bool went = false; float run = 0, air = 9; var was = p.Pos;
            for (int i = 0; i < 300 && !(went && p.Act != Act.Dunk); i++)
            {
                if (p.Act == Act.Free) run = p.Speed;
                g.Human[0] = new PlayerInput { Move = new Vector2(0, -1), Sprint = true, Stick = i > 3 && (stand || Court.DistToRim(p.Pos) < 3.1f) ? new Vector2(0, y) : default }; was = p.Pos; g.Tick();
                if (p.Act == Act.Dunk) { went = true; if (p.Pos.Y > 0.1f) air = MathF.Min(air, M.FlatDist(p.Pos, was) / GameSim.Dt); }
            }
            if (!went) dead += $" {type} {y} {stand}"; else if (!stand) holds = MathF.Min(holds, air / run);
        }
        Check("a late press keeps most of the run, and an early one from standing still dunks", dead == "" && holds > 0.5f, $"{dead} {100 * holds:0}% of the speed kept in the air");
        // Held with somebody planted in the way, something still comes out.
        int idle2 = 0;
        for (int q = 0; q < 8; q++)
        {
            float way = q % 2 * 0.2f, start = 6.5f + q / 2;
            var g = new GameSim(new GameConfig { Seed = 3 + q, Home = new[] { Build.Create(Archetype.Slasher) }, Away = new[] { Build.Create(Archetype.Lockdown) } }); g.Human[0] = g.Human[1] = default(PlayerInput); var p = g.Players[0]; bool any = false;
            for (int i = 0; i < 20000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0); i++) { if (g.Phase == Phase.Live) g.CheckTo(0); g.Tick(); }
            p.Pos = new Vector3(way, 0, start); p.Vel = default;
            for (int i = 0; i < 180 && !any; i++) { g.Players[1].Pos = new Vector3(0, 0, 4.5f); g.Players[1].Vel = default; bool ask = Court.DistToRim(p.Pos) < 7; g.Human[0] = new PlayerInput { Move = new Vector2(0, -1), Sprint = true, Stick = ask ? Vector2.UnitY : default, StickWorld = ask ? -Vector2.UnitY : default }; g.Tick(); any = p.Act is Act.Dunk or Act.Dribble or Act.Stagger; }
            if (!any) idle2++;
        }
        Check("asking for a dunk with the way blocked still gets a move", idle2 == 0, $"nothing came out {idle2} times in 8");
        // Sideways at a sprint is a crossover out on the floor and a dunk near the rim. Down keeps the long range.
        string sides = "";
        foreach (var (x, y, from, dunk) in new[] { (1f, 0f, 7.5f, false), (-1f, 0f, 7.5f, false), (1f, 0f, 6.3f, false), (1f, 0f, 5.6f, true), (-1f, 0f, 5.6f, true), (0f, -1f, 7.5f, true) })
        {
            var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.Slasher) }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
            p.Pos = new Vector3(0.3f, 0, 11.5f); p.Vel = default; bool on = false;
            for (int i = 0; i < 300 && p.Act == Act.Free; i++) { on |= Court.DistToRim(p.Pos) < from; g.Human[0] = new PlayerInput { Move = new Vector2(0, -1), Sprint = true, Stick = on ? new Vector2(x, y) : default, StickWorld = on ? new Vector2(x, -y) : default }; g.Tick(); }
            if (p.Act != (dunk ? Act.Dunk : Act.Dribble)) sides += $" {x},{y} at {from} m: {p.Act}";
        }
        Check("sideways at a sprint crosses over outside 6 m and dunks inside it", sides == "", sides);
        // A sprinting crossover is a real one from any angle, keeps the run, and turns into a dunk when held or pressed again.
        // Sent after something on the other side of the pole, they get round it.
        int wedged = 0;
        foreach (float side in new[] { -1f, 1f })
            foreach (float z in new[] { -2.3f, -1.95f, -1.6f })
            foreach (bool sprint in new[] { false, true })
            {
                var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.Lockdown) }, Away = new Build[0] }); var p = g.Players[0]; for (int i = 0; i < 30; i++) g.Tick();
                p.Pos = new Vector3(side * 1.2f, 0, z); var goal = new Vector3(-side * 1.8f, 0, -2.3f);
                for (int i = 0; i < 240 && M.FlatDist(p.Pos, goal) > 0.4f; i++) { var to = M.Norm(goal - p.Pos, default); g.Human[0] = new PlayerInput { Move = sprint ? new Vector2(-side, 0) : new Vector2(to.X, to.Z), Sprint = sprint }; g.Tick(); if (sprint && p.Pos.X * side < -1.5f) goal = p.Pos; }
                if (M.FlatDist(p.Pos, goal) > 0.4f) wedged++;
            }
        // Running at the front of it, they go round or stop, and never rock from side to side.
        int rocks = 0, corner = 0;
        foreach (float x in new[] { -0.5f, -0.3f, 0, 0.05f, 0.2f, 0.4f })
            foreach (float deg in new[] { -40f, -10f, 0f, 5f, 25f, 45f })
            {
                bool sprint = deg > 0; var aim = new Vector2(MathF.Sin(deg * MathF.PI / 180), -MathF.Cos(deg * MathF.PI / 180));
                var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.Lockdown) }, Away = new Build[0] }); var p = g.Players[0]; for (int i = 0; i < 30; i++) g.Tick();
                p.Pos = new Vector3(x - aim.X * 1.5f, 0, -1.2f - aim.Y * 1.5f); p.Vel = default; float last = 0; int turns = 0;
                for (int i = 0; i < 240; i++) { float was = p.Pos.X; g.Human[0] = new PlayerInput { Move = aim, Sprint = sprint }; g.Tick(); float go = p.Pos.X - was; if (MathF.Abs(go) > 0.002f) { if (go * last < 0) turns++; last = go; } }
                if (turns > 2) rocks++;
                if (deg != 0 && MathF.Abs(p.Pos.X) < 1) corner++;
            }
        Check("nobody gets stuck behind the pole or rocks in front of it", wedged == 0 && rocks == 0 && corner == 0, $"{wedged} of 12 stuck, {rocks} rocking and {corner} in the corner of 36");
        // Out of a move at a sprint: feet step instead of skidding, the ball stays off the legs, and a second press still dunks.
        float skid = 0, off = 9; int lost = 0;
        foreach (bool lefty in new[] { false, true })
            foreach (float s in new[] { -1f, 1f })
                foreach (float from in new[] { 6.5f, 7.5f, 8f, 8.9f, 9.6f })
                {
                    var b = Build.Create(Archetype.Slasher); b.Lefty = lefty; b.R.Handles = 99; b.R.Dunk = b.R.Vertical = 92; b.R.Speed = 70;
                    var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { b }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
                    p.Pos = new Vector3(5 * s, 0, 12); p.Vel = default; int one = 0, two = 0; var doll = new Ragdoll(); var was = new Vector3[2]; var slid = new float[2];
                    for (int i = 0; i < 300 && p.Act != Act.Dunk; i++)
                    {
                        float d = Court.DistToRim(p.Pos); bool on = d < 5.9f && one > 5 ? two++ < 5 : d < from && one++ < 5; var to = M.Norm(-M.Flat(p.Pos), default); var stick = on ? new Vector2(s, 0) : default;
                        g.Human[0] = new PlayerInput { Move = new Vector2(to.X, to.Z), Sprint = true, Stick = stick, StickWorld = stick }; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt);
                        for (int f = 0; f < 2; f++)
                        {
                            var at = doll.Pos[J.FtL + f]; slid[f] = at.Y < 0.085f && was[f].Y < 0.085f ? slid[f] + M.FlatDist(at, was[f]) : 0; was[f] = at;
                            if (p.Act == Act.Free && p.MovedAt > 0 && g.Time - p.MovedAt < 0.9f) skid = MathF.Max(skid, slid[f]);
                            if (p.Act == Act.Dribble) { skid = MathF.Max(skid, slid[f]); off = MathF.Min(off, MathF.Min(M.SegDist3(g.Ball.Pos, doll.Pos[J.KnL + f], at) - 0.06f, M.SegDist3(g.Ball.Pos, at, at + p.Forward * 0.18f) - 0.05f) - Court.BallR); }
                        }
                    }
                    if (p.Act != Act.Dunk) lost++;
                }
        Check("feet step through a move at a sprint, clear of the ball, and a second press dunks", skid < 0.25f && off > 0 && lost == 0, $"a planted foot slides {100 * skid:0} cm at most, the ball is {100 * off:0.0} cm clear, {lost} presses lost of 20");
        string wrong = "";
        for (int m = 0; m < MoveBook.Dribbles; m++)
        {
            var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.Slasher) }, Away = new Build[0] }); for (int i = 0; i < 30; i++) g.Tick();
            g.Perform(g.Players[0], m); if (g.Players[0].Move != (DribbleMove)m) wrong += $" {(DribbleMove)m} gave {g.Players[0].Move}";
        }
        Check("the animation builder plays the dribble move that was picked", wrong == "", wrong);
        string cross = ""; float left = 9, jolt = 0;
        foreach (float x0 in new[] { 0f, 5f, -5f })
            foreach (bool again in new[] { false, true })
            {
                var g = new GameSim(new GameConfig { Seed = 3, Practice = true, Home = new[] { Build.Create(Archetype.Slasher) }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
                p.Pos = new Vector3(x0, 0, 11); p.Vel = default; int on = 0; bool right = false; float run = 0; var was = p.Vel;
                for (int i = 0; i < 300 && p.Act != Act.Dunk; i++)
                {
                    if (Court.DistToRim(p.Pos) < 7.2f) on++;
                    var to = M.Norm(-M.Flat(p.Pos), default); var stick = on > 0 && (!again || on < 6 || on > 15 && on < 21) ? new Vector2(1, 0) : default;
                    was = p.Vel; if (on == 0) run = p.Speed;
                    g.Human[0] = new PlayerInput { Move = new Vector2(to.X, to.Z), Sprint = true, Stick = stick, StickWorld = stick }; g.Tick();
                    if (p.Act == Act.Dribble && p.MovedAt > 0) { right |= p.Move == DribbleMove.Crossover; left = MathF.Min(left, p.Speed / run); jolt = MathF.Max(jolt, (p.Vel - was).Length()); }
                }
                if (!right || p.Act != Act.Dunk) cross += $" from {x0} {(again ? "pressed twice" : "held")}: {(right ? p.Act.ToString() : p.Move.ToString())}";
            }
        Check("a sprinting crossover keeps the run and goes into a dunk", cross == "" && left > 0.8f && jolt < 1, $"{cross} {100 * left:0}% of the speed left, {jolt:0.0} m/s at most in a frame");
        Check("a dunk asked for early goes up once it is in range, with the whole gather", early == "" && dip > 0.33f, $"{early} big dunks gather for {dip:0.00} s at least");
        Check("arms land on the rim and never go through it", iron > Court.RimTube + 0.01f, $"the middle of an arm no closer than {100 * iron:0.0} cm to the middle of the iron");
    }

    // The ball changes hands only when the move goes the other way.
    var hands = new List<string>();
    foreach (int dir in new[] { 1, -1 })
    {
        var g = new GameSim(new GameConfig { Seed = 1, Practice = true, Home = new[] { Build.Create(Archetype.Playmaker) }, Away = new Build[0] }); var p = g.Players[0]; g.Human[0] = default(PlayerInput); for (int i = 0; i < 30; i++) g.Tick();
        int from = p.Hand; var to = p.RightDir * (dir * from); g.Human[0] = new PlayerInput { Stick = new Vector2(1, 0), StickWorld = new Vector2(to.X, to.Z) }; g.Tick(); g.Human[0] = default(PlayerInput); var move = p.Move; int floor = 0;
        for (int i = 0; i < 60 && p.Act == Act.Dribble; i++) { g.Tick(); foreach (var e in g.Events) if (e.Type == Ev.Bounce && p.Act == Act.Dribble) floor++; }
        hands.Add($"{move} {(p.Hand == from ? "same hand" : "other hand")} {floor}");
    }
    Check("a move away from the ball crosses over, and one toward it goes in and out", hands[0] == "InOut same hand 1" && hands[1] == "Crossover other hand 1", string.Join(", ", hands));

    string text = MoveBook.Default.Encode();
    Check("moves survive saving, and a broken file falls back to the originals", MoveBook.Decode(text).Encode() == text && MoveBook.Decode("Crossover | x | 2\n 0: 1 2 3\nSpin | 0.5 | 0\n  0: nope").Encode() == text && MoveBook.Decode(null).Encode() == text);

    var b1 = new MoveLab(MoveBook.Default, Build.Create(Archetype.Slasher)); float Off(float[][] x, float[][] y) { float most = 0; for (int i = 0; i < Math.Min(x.Length, y.Length); i++) for (int k = 0; k < x[i].Length; k++) most = MathF.Max(most, MathF.Abs(x[i][k] - y[i][k])); return most; }
    var film = b1.Film; b1.Pick(2); b1.Set(Ch.BallOut, 0.4f); b1.Set(Ch.BallOut, 0.42f); float changed = Off(film, b1.Film); bool kept = MoveBook.Default.Encode() == text && b1.Changed;
    string saved = b1.Keep().Encode(); b1.Undo(); float back = Off(film, b1.Film); bool once = !b1.CanUndo;
    int poses = b1.Clip.Keys.Count; bool added = b1.Add(0.7f) && !b1.Add(0.7f) && b1.Clip.Keys.Count == poses + 1 && b1.Clip.Keys[b1.Pose].At == 0.7f; float same = Off(film, b1.Film); bool gone = b1.Remove() && b1.Clip.Keys.Count == poses; b1.Pick(0); gone &= !b1.Remove(); b1.Retime(0.5f); gone &= b1.Key.At == 0; b1.Pick(1); b1.Retime(0.9f); gone &= b1.Key.At < b1.Clip.Keys[2].At;
    b1.Reset(); bool reset = b1.Keep().Encode() == text;
    Check("the animation builder changes a pose, films it, undoes it and leaves the originals alone", changed > 0.1f && kept && saved != text && back == 0 && once && added && same < 0.12f && gone && reset, $"moved {100 * changed:0} cm, a new pose alone moves {100 * same:0} cm");

    // A raised hand stays up through the dip before a block.
    {
        var g = new GameSim(new GameConfig { Seed = 4, Home = new[] { Build.Create(Archetype.Slasher) }, Away = new[] { Build.Create(Archetype.TwoWay) } }); g.Human[0] = g.Human[1] = default(PlayerInput); var p = g.Players[1]; var doll = new Ragdoll(); float low = 9; int jumped = -1;
        for (int i = 0; i < 20000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0); i++) { if (g.Phase == Phase.Live) g.CheckTo(0); g.Tick(); }
        for (int i = 0; i < 90 && (jumped < 0 || i < jumped + 20); i++)
        {
            g.Players[0].Pos = new Vector3(0, 0, 6); if (i == 0) p.Pos = new Vector3(0, 0, 4.8f); g.Human[1] = new PlayerInput { Stick = Vector2.UnitY, StickWorld = Vector2.UnitY, Lob = i >= 45 }; g.Tick(); doll.Step(p, g.Ball, g.Time, GameSim.Dt);
            if (p.Act == Act.Jump && jumped < 0) jumped = i; if (i > 35) low = MathF.Min(low, MathF.Max(doll.Pos[J.HaL].Y, doll.Pos[J.HaR].Y) - doll.Pos[J.Head].Y);
        }
        Check("a hand in the shooter's face stays up going into the jump", jumped > 0 && low > 0.05f, $"never lower than {100 * low:0} cm over the middle of the head");
        int drops = 0, ups = 0;
        for (int q = 0; q < 10; q++)
        {
            var k = new GameSim(Cfg(q)); var bodies = k.Players.Select(_ => new Ragdoll()).ToArray(); var from = new float[4]; var was = new float[4]; var raised = new bool[4]; var did = new Act[4];
            float Top(int i) => MathF.Max(bodies[i].Pos[J.HaL].Y, bodies[i].Pos[J.HaR].Y) - bodies[i].Pos[J.Neck].Y;
            while (k.Phase != Phase.Over && k.Time < 400)
            {
                for (int i = 0; i < 4; i++) was[i] = Top(i);
                k.Tick();
                for (int i = 0; i < 4; i++)
                {
                    var o = k.Players[i]; bodies[i].Step(o, k.Ball, k.Time, GameSim.Dt);
                    if (o.Act == Act.Jump && did[i] != Act.Jump && o.Blocking && raised[i] && was[i] > 0.1f) { ups++; from[i] = was[i]; }
                    if (o.Act != Act.Jump || k.Ball.State == BallState.Loose || k.Holder == o) from[i] = 0; else if (from[i] > 0 && o.T < 0.3f && Top(i) < from[i] - 0.15f) { drops++; from[i] = 0; }
                    did[i] = o.Act; raised[i] = o.HandsUp;
                }
            }
        }
        Check("computer defenders keep the raised hand up too", ups > 60 && drops * 50 <= ups, $"it dropped in {drops} of {ups} jumps");
    }

    // Walking straight at somebody on the floor goes round them.
    {
        float near = 9; int through = 0, n = 0;
        for (int k = -2; k <= 2; k++)
        {
            var g = new GameSim(new GameConfig { Seed = 4, Home = new[] { Build.Create(Archetype.Slasher) }, Away = new[] { Build.Create(Archetype.TwoWay) } }); g.Human[0] = g.Human[1] = default(PlayerInput); var me = g.Players[0]; var floored = g.Players[1]; var dolls = new[] { new Ragdoll(), new Ragdoll() };
            for (int i = 0; i < 20000 && !(g.Phase == Phase.Live && g.Holder?.Id == 0); i++) { if (g.Phase == Phase.Live) g.CheckTo(0); g.Tick(); }
            me.Pos = new Vector3(0.15f * k, 0, 7.5f); floored.Pos = new Vector3(0, 0, 5.2f); floored.Vel = default;
            for (int i = 0; i < 110; i++)
            {
                if (i == 3) g.Knock(floored, new Vector3(0, 0, -1), 2f); g.Human[0] = i > 25 ? new PlayerInput { Move = new Vector2(0, -1) } : default; g.Tick(); for (int q = 0; q < 2; q++) dolls[q].Step(g.Players[q], g.Ball, g.Time, GameSim.Dt);
                if (floored.Act != Act.Down || i < 40) continue;
                float gap = 9; for (int l = 0; l < 2; l++) for (int u = 0; u <= 6; u++) foreach (var (a, b) in new[] { (J.Pelvis, J.Neck), (J.HipL, J.KnL), (J.HipR, J.KnR), (J.KnL, J.FtL), (J.KnR, J.FtR) }) gap = MathF.Min(gap, M.SegDist3(Vector3.Lerp(dolls[0].Pos[J.KnL + l], dolls[0].Pos[J.FtL + l], u / 6f), dolls[1].Pos[a], dolls[1].Pos[b]));
                n++; near = MathF.Min(near, gap); if (gap < 0.09f) through++;
            }
        }
        Check("nobody walks through a player on the floor", through == 0 && n > 100, $"shins no closer than {100 * near:0} cm to the middle of a limb");
    }
}
if (args.Length > 0 && args[0] == "moves") return failed;

// --- 3v3
{
    int done = 0, shots = 0, makes = 0, catches = 0, helpers = 0, n = 0; float time = 0; var used = new int[3]; string bad = "";
    int many = args.Length > 1 ? int.Parse(args[1]) : 24;
    for (int s = 0; s < many; s++)
    {
        var g = new GameSim(Cfg(500 + s, Difficulty.Pro, 3)); float last = 0;
        // Good defense can go two or three minutes without a basket. Five would be a game that is stuck.
        while (g.Phase != Phase.Over && g.Time - last < 300)
        {
            g.Tick();
            foreach (var e in g.Events) { if (e.Type == Ev.Score) last = g.Time; if (e.Type == Ev.Catch) catches++; }
            if (g.Phase == Phase.Live && g.Holder != null) { n++; foreach (var a in g.Players) foreach (var b in g.Players) if (a.Id < b.Id && a.Team == b.Team && a.Team == g.Possession && M.FlatDist(a.Pos, b.Pos) < 1.5f) helpers++; }
        }
        if (g.Phase == Phase.Over) done++; else bad += $" {500 + s}:{g.Phase}/{g.Ball.State}";
        time += g.Time / 60;
        foreach (var p in g.Players) { shots += p.Stats.Fga; makes += p.Stats.Fgm; used[p.Slot] += p.Stats.Fga; }
    }
    Check("every 3v3 game reaches 21", done == many, $"{done}/{many}{bad}, {time / many:0.0} min each");
    Check("3v3 shooting is believable", 100f * makes / shots is > 40 and < 62, $"{100f * makes / shots:0.0}%, catches {catches / (float)many:0.0} per game, shots by slot {string.Join("/", used)}, teammates bunched {100f * helpers / n:0}% of the time");
}

// --- balance: run with "balance N" for a table of how often each archetype's team wins
if (args.Length > 0 && args[0] == "balance")
{
    int each = args.Length > 1 ? int.Parse(args[1]) : 300;
    foreach (int size in new[] { 2, 3, 5 })
    {
        var win = new int[8]; var had = new int[8]; var pair = new int[4]; var pairHad = new int[4]; int steals = 0, total = 0; object gate = new object();
        System.Threading.Tasks.Parallel.For(0, size == 5 ? each / 4 : each, s =>
        {
            var r = new Rng(s * 31 + size); var bag = Enumerable.Range(0, 8).OrderBy(_ => r.Next()).ToArray(); var bag2 = Enumerable.Range(0, 8).OrderBy(_ => r.Next()).ToArray();
            var g = new GameSim(new GameConfig { Seed = s, Full = size == 5, QuarterSeconds = 120, Home = bag.Take(size).Select(a => Build.Create((Archetype)a)).ToArray(), Away = bag2.Take(size).Select(a => Build.Create((Archetype)a)).ToArray() });
            while (g.Phase != Phase.Over && g.Time < 4000) g.Tick();
            lock (gate)
            {
                total++; steals += g.Players.Sum(p => p.Stats.Stl);
                foreach (var p in g.Players) { had[(int)p.Build.Archetype]++; if (p.Team == g.Winner) win[(int)p.Build.Archetype]++; }
                for (int k = 0; k < 2; k++) { int c = (int)Chem.Of(g.Players.Where(p => p.Team == k).Select(p => p.Build.Archetype).ToArray()); for (int i = 0; i < 4; i++) if ((c & 1 << i) != 0) { pairHad[i]++; if (g.Winner == k) pair[i]++; } }
            }
        });
        Console.WriteLine($"{size}v{size}  " + string.Join("  ", Enumerable.Range(0, 8).Select(i => $"{Build.Labels[i]} {100f * win[i] / had[i]:0}%")) + $"  | pairs {string.Join(" ", Enumerable.Range(0, 4).Select(i => $"{100f * pair[i] / Math.Max(1, pairHad[i]):0}%({pairHad[i]})"))} | steals {steals / (float)total:0.0}");
    }
    return 0;
}

// --- chemistry
{
    var pairs = Chem.Of(new[] { Archetype.Playmaker, Archetype.HiFlyer, Archetype.Sharpshooter });
    Check("chemistry pairs are found, and only on one team", pairs == (Chemistry.LobCity | Chemistry.CatchAndShoot) && Chem.Of(new[] { Archetype.Slasher, Archetype.Lockdown }) == Chemistry.None);
}

// --- 5v5
{
    GameSim Five(int s) { var c = new GameConfig { Seed = s, Full = true, QuarterSeconds = 120 }; Lineup.Fill(c, Build.Create((Archetype)(s % 8)), new Archetype[0], 5); return new GameSim(c); }
    int many = args.Length > 2 ? int.Parse(args[2]) : 16, done = 0, ot = 0, clocks = 0, fouls = 0, jumps = 0, breaks = 0; string bad = ""; float real = 0; var t = new Stats(); int pts = 0; bool sums = true, names = true;
    for (int s = 0; s < many; s++)
    {
        var g = Five(s); float last = 0; var was = g.World(g.Ball.Pos); var at = g.Players.Select(p => g.World(p.Pos)).ToArray(); int inb = 0; float got = -9;
        names &= g.Players.Select(p => p.Build.Name).Distinct().Count() == 10;
        // Two minutes without a basket happens, four would be a game that is stuck.
        while (g.Phase != Phase.Over && g.Time - last < 250 && g.Time < 3600)
        {
            g.Tick();
            foreach (var e in g.Events) { if (e.Type == Ev.Score) { last = g.Time; if (g.Time - got < 6 && e.Power > 1) breaks++; } if (e.Text == "SHOT CLOCK") clocks++; if (e.Type == Ev.Foul) fouls++; if (e.Type == Ev.Steal || e.Type == Ev.Rebound) got = g.Time; }
            // swapping ends must not be visible from outside
            var b = g.World(g.Ball.Pos); if ((b - was).Length() > 2.5f) jumps++; was = b;
            foreach (var p in g.Players) { var w = g.World(p.Pos); if ((w - at[p.Id]).Length() > 0.6f && g.Phase != Phase.FreeThrow) jumps++; at[p.Id] = w; if (float.IsNaN(w.X)) bad += " nan"; }
            if (g.Inbounder >= 0) inb++;
        }
        if (g.Phase == Phase.Over) done++; else bad += $" {s}:{g.Phase}/{g.Ball.State}/q{g.Quarter}/{g.GameClock:0}";
        if (g.Quarter > 4) ot++;
        real += g.Time / 60; pts += g.Score[0] + g.Score[1];
        for (int k = 0; k < 2; k++) sums &= g.Players.Where(p => p.Team == k).Sum(p => p.Stats.Pts) == g.Score[k];
        foreach (var p in g.Players) { var x = p.Stats; sums &= x.Pts == 2 * x.Fgm + x.Twom + x.Ftm && x.Fgm <= x.Fga && x.Ftm <= x.Fta; t.Fga += x.Fga; t.Fgm += x.Fgm; t.Twoa += x.Twoa; t.Twom += x.Twom; t.Fta += x.Fta; t.Ftm += x.Ftm; t.Tov += x.Tov; t.Ast += x.Ast; t.Stl += x.Stl; t.Dunks += x.Dunks; t.OReb += x.OReb; t.DReb += x.DReb; }
    }
    float M_(int v) => v / (float)many;
    Console.WriteLine($"      5v5, 2 minute quarters: {M_(pts) / 2:0} points a team, {real / many:0.0} real minutes, fg {100f * t.Fgm / t.Fga:0}% of {M_(t.Fga):0}, threes {100f * t.Twom / t.Twoa:0}% of {M_(t.Twoa):0}, free throws {100f * t.Ftm / Math.Max(1, t.Fta):0}% of {M_(t.Fta):0}, fouls {M_(fouls):0.0}, turnovers {M_(t.Tov):0}, steals {M_(t.Stl):0}, assists {M_(t.Ast):0}, dunks {M_(t.Dunks):0}, boards {M_(t.OReb):0}+{M_(t.DReb):0}, quick scores {M_(breaks):0.0}, shot clocks {M_(clocks):0.0}, overtimes {ot}");
    Check("every 5v5 game finishes", done == many && bad == "", $"{done}/{many}{bad}");
    Check("5v5 points add up", sums);
    Check("swapping ends never makes anything jump", jumps == 0, $"{jumps}");
    Check("no two players share a name", names);
    Check("5v5 shooting is believable", 100f * t.Fgm / t.Fga is > 38 and < 65 && t.Fta > 0);
}

// --- whole games between CPU teams
int games = args.Length > 0 ? int.Parse(args[0]) : 60;
var tot = new Stats[8];
for (int i = 0; i < 8; i++) tot[i] = new Stats();
var count = new int[8];
int finished = 0, stuck = 0, oops = 0, ank = 0, down = 0, charge = 0, hot = 0, pass = 0, layupish = 0;
float mins = 0, worstLimb = 0; bool nan = false, clearRule = true;
var feedback = new Dictionary<string, int>();
for (int s = 0; s < games; s++)
{
    var g = new GameSim(Cfg(s));
    var dolls = g.Players.Select(_ => new Ragdoll()).ToArray();
    int ticks = 0; float lastScore = 0;
    while (g.Phase != Phase.Over && ticks < 60 * 60 * 40)
    {
        g.Tick(); ticks++;
        for (int k = 0; k < 4 && s < 8; k++)
        {
            dolls[k].Step(g.Players[k], g.Ball, g.Time, GameSim.Dt);
            foreach (var v in dolls[k].Pos) nan |= float.IsNaN(v.X + v.Y + v.Z);
            worstLimb = MathF.Max(worstLimb, (dolls[k].Pos[J.Head] - g.Players[k].Pos).Length());
        }
        foreach (var e in g.Events)
        {
            if (e.Type == Ev.Score) lastScore = g.Time;
            if (e.Type == Ev.Release && g.NeedsClear && g.Players[e.Player].Team == g.Possession) clearRule = false;
            if (e.Text == "ALLEY-OOP") oops++;
            if (e.Type == Ev.Ankles) ank++;
            if (e.Type == Ev.Knockdown) down++;
            if (e.Text == "CHARGE") charge++;
            if (e.Type == Ev.Hot) hot++;
            if (e.Type == Ev.Catch) pass++;
            if (e.Type == Ev.Release) { if (e.Power == 1 && g.Players[e.Player].Act == Act.Layup) layupish++; else feedback[g.ShotFeedback] = feedback.GetValueOrDefault(g.ShotFeedback) + 1; }
        }
        if (g.Time - lastScore > 250) { stuck++; Console.WriteLine($"stuck seed {s} t={g.Time:0} phase={g.Phase} ball={g.Ball.State} {g.Ball.Pos} holder={g.Ball.Holder} acts={string.Join(",", g.Players.Select(p => p.Act))}"); break; }
    }
    if (g.Phase == Phase.Over) finished++;
    mins += g.Time / 60;
    foreach (var p in g.Players)
    {
        var a = tot[(int)p.Build.Archetype]; var b = p.Stats; count[(int)p.Build.Archetype]++;
        a.Pts += b.Pts; a.Fgm += b.Fgm; a.Fga += b.Fga; a.Twom += b.Twom; a.Twoa += b.Twoa; a.OReb += b.OReb; a.DReb += b.DReb; a.Ast += b.Ast; a.Stl += b.Stl; a.Blk += b.Blk; a.Tov += b.Tov; a.Dunks += b.Dunks;
    }
    if (g.Players.Where(p => p.Team == 0).Sum(p => p.Stats.Pts) != g.Score[0]) Check("points add up", false, $"seed {s}");
}
Console.WriteLine($"\n{games} games, {mins / games:0.0} min each");
Console.WriteLine("build          pts  fg%   2pt% 2pa  reb  ast  stl  blk  tov  dunk");
for (int i = 0; i < 8; i++)
{
    var t = tot[i]; float n = Math.Max(1, count[i]);
    Console.WriteLine($"{Build.Labels[i],-14}{t.Pts / n,4:0.0} {100f * t.Fgm / Math.Max(1, t.Fga),4:0}% {100f * t.Twom / Math.Max(1, t.Twoa),4:0}% {t.Twoa / n,4:0.0} {t.Reb / n,4:0.0} {t.Ast / n,4:0.0} {t.Stl / n,4:0.0} {t.Blk / n,4:0.0} {t.Tov / n,4:0.0} {t.Dunks / n,4:0.0}");
}
float fg = 100f * tot.Sum(t => t.Fgm) / tot.Sum(t => t.Fga);
Console.WriteLine($"per game: catches {pass / (float)games:0.0}, layups {layupish / (float)games:0.0}, oops {oops / (float)games:0.0}, ankles {ank / (float)games:0.0}, knockdowns {down / (float)games:0.0}, charges {charge / (float)games:0.0}, hot {hot / (float)games:0.0}, overall fg {fg:0}%");
Console.WriteLine(string.Join("  ", feedback.OrderByDescending(k => k.Value).Select(k => $"{k.Key}:{k.Value}")));
Check("every game reaches 21", finished == games, $"{finished}/{games}, stuck {stuck}");
Check("nobody shoots before clearing the ball", clearRule);
Check("overall shooting is believable (40 to 62%)", fg > 40 && fg < 62, $"{fg:0.0}%");
Check("ragdolls stay finite and attached", !nan && worstLimb < 3.6f, $"furthest head {worstLimb:0.00} m");
return failed == 0 ? 0 : 1;
