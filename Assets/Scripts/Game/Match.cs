using System.Collections.Generic;
using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>
    /// Runs one game: steps the simulation on its own fixed tick, draws it at whatever frame rate the machine manages,
    /// and shows the HUD. The menus are in Screens.cs. It starts by itself in any scene, so there is nothing to wire up.
    /// </summary>
    public sealed partial class Match : MonoBehaviour
    {
        enum Screen_ { Menu, Playing, Paused, Over, Settings, Locker }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<Match>() == null) new GameObject("Street Ball").AddComponent<Match>();
        }

        readonly List<Figure> figures = new List<Figure>();
        GameSim g;
        Seat seat;
        CageCourt court;
        Sfx sfx;
        Camera cam;
        Transform ball, players;
        Vector3 ballWas, ballNow, look = new Vector3(0, 1.2f, 4.5f);
        Screen_ screen = Screen_.Menu;
        bool demo = true, behind;
        float acc, shake, overAt = -1, callAt = -9, rumbleUntil;
        string call = "";
        int size = 2, mate = (int)Archetype.StretchBig, mate2 = (int)Archetype.Lockdown, level = (int)Difficulty.Pro;

        void Awake()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 1;
            cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Camera").AddComponent<Camera>();
                cam.gameObject.AddComponent<AudioListener>();
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Kit.Hex(0x1B2A38);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 160;
            cam.transform.position = new Vector3(12, 6, 13);
            court = new CageCourt(transform);
            sfx = new Sfx(gameObject);
            Material leather = Kit.Lit(Color.white, 0.25f);
            leather.mainTexture = Leather();
            ball = Kit.Make("Ball", Kit.Ball(Court.BallR, Vector3.one), leather, transform).transform;
            LoadSaved();
            NewGame(false);
        }

        void NewGame(bool person, bool alone = false)
        {
            demo = !person;
            int seed = System.Environment.TickCount & 0xFFFFF;
            System.Random r = new System.Random(seed);
            List<Build> home = new List<Build> { roster.Slots[roster.Main].ToBuild() }, away = new List<Build>();
            if (!alone)
            {
                home.Add(Build.Create((Archetype)mate));
                if (size == 3) home.Add(Build.Create((Archetype)mate2));
                List<int> left = new List<int>();
                for (int a = 0; a < 8; a++) if (!home.Exists(b => (int)b.Archetype == a)) left.Add(a);
                while (away.Count < size) { int k = r.Next(left.Count); away.Add(Build.Create((Archetype)left[k])); left.RemoveAt(k); }
            }
            award = null;
            g = new GameSim(new GameConfig
            {
                Seed = seed,
                Practice = alone,
                Difficulty = person ? (Difficulty)level : Difficulty.Pro,
                Home = home.ToArray(),
                Away = away.ToArray()
            });
            seat = new Seat(0);
            foreach (Figure f in figures) f.Dispose();
            if (players != null) Destroy(players.gameObject);
            players = new GameObject("Players").transform;
            players.SetParent(transform, false);
            figures.Clear();
            foreach (Player p in g.Players) { Figure f = new Figure(p, players); f.Step(g); figures.Add(f); }
            ballWas = ballNow = Kit.U(g.Ball.Pos);
            court.Score(0, 0);
            acc = 0; overAt = -1; callAt = -9; behind = false;
            // The demo behind the menus restarts by itself, which must not close what is open.
            if (person) Show(Screen_.Playing);
            else if (screen != Screen_.Settings && screen != Screen_.Menu) Show(Screen_.Menu);
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Controls.Watch();
            if (screen == Screen_.Playing)
            {
                if (Controls.PausePressed) Show(Screen_.Paused);
                if (Controls.CameraPressed) behind = !behind;
            }
            else MenuUpdate();

            if (Running)
            {
                PlayerInput input = demo ? default : Controls.Read(cam);
                for (acc += dt; acc >= GameSim.Dt; acc -= GameSim.Dt) Tick(input);
            }
            if (Running && overAt >= 0 && Time.time - overAt > 2.6f)
            {
                overAt = -1;
                if (demo) NewGame(false); else EndGame();
            }
            if (rumbleUntil > 0 && Time.time > rumbleUntil) { rumbleUntil = 0; Controls.Rumble(0, 0); }

            float t = acc / GameSim.Dt;
            for (int i = 0; i < figures.Count; i++) figures[i].Draw(t, !demo && i == seat.Current);
            Vector3 roll = ballNow - ballWas;
            ball.position = Vector3.Lerp(ballWas, ballNow, t);
            ball.Rotate(new Vector3(roll.z, 0, -roll.x) * 340 * dt * 60 / Mathf.PI, Space.World);
            court.Draw(dt);
            Aim(dt);
        }

        void OnDisable() => Controls.Rumble(0, 0);

        void Tick(PlayerInput input)
        {
            if (!demo) seat.Apply(g, input);
            g.Tick();
            foreach (Figure f in figures) f.Step(g);
            ballWas = ballNow;
            ballNow = Kit.U(g.Ball.Pos);
            foreach (SimEvent e in g.Events)
            {
                if (!demo) sfx.On(e);
                if (e.Type == Ev.Net) court.Swish(e.Power);
                if (e.Type == Ev.Score) court.Score(g.Score[0], g.Score[1]);
                if (e.Type == Ev.GameOver) overAt = Time.time;
                if (demo) continue;
                if (e.Type == Ev.Dunk) { shake = 1; Buzz(0.8f, 0.5f, 0.3f); }
                if (e.Type == Ev.Block || e.Type == Ev.Knockdown) { shake = Mathf.Max(shake, 0.4f); Buzz(0.4f, 0.4f, 0.15f); }
                if (!string.IsNullOrEmpty(e.Text)) { call = e.Text; callAt = Time.time; }
            }
        }

        void Buzz(float low, float high, float time) { Controls.Rumble(low, high); rumbleUntil = Time.time + time; }

        void Aim(float dt)
        {
            Vector3 b = ball.position, at, to;
            bool locker = screen == Screen_.Locker;
            if (locker) LockerView(out at, out to);
            else if (!behind)
            {
                at = new Vector3(9.4f + b.x * 0.12f, 4.7f, 10.4f + b.z * 0.16f);
                to = new Vector3(b.x * 0.5f - 0.2f, 1.35f, 1.5f + b.z * 0.42f);
            }
            else
            {
                Vector3 p = figures[seat.Current].HipsAt, d = new Vector3(p.x, 0, p.z);
                d = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
                d.z = Mathf.Max(0.25f, d.z);
                at = new Vector3(p.x, 0, p.z) + d * 5.2f + Vector3.up * 3.1f;
                to = new Vector3(p.x * 0.35f, 1.7f, p.z * 0.35f);
            }
            if (!locker)
            {
                Vector3 off = at - to;
                at = to + new Vector3(off.x, off.y * high, off.z) * zoom;
            }
            float s = 1 - Mathf.Exp(-dt * (locker ? 7 : behind ? 5 : 2.6f));
            shake *= Mathf.Exp(-dt * 7);
            cam.transform.position = Vector3.Lerp(cam.transform.position, at, s);
            look = Vector3.Lerp(look, to, s);
            cam.transform.LookAt(look + Vector3.up * (Mathf.Sin(Time.time * 58) * 0.06f * shake));
            cam.fieldOfView = 46;
        }

        // ------------------------------------------------------------ HUD

        string TeamName(int team)
        {
            string n = "";
            foreach (Player p in g.Players) if (p.Team == team) n += (n == "" ? "" : " + ") + p.Build.Name;
            return n;
        }

        void DrawHud(float w)
        {
            Player me = g.Players[seat.Current];
            bool mine = g.Possession == me.Team, warn = mine && g.NeedsClear;
            float c = w / 2;
            if (g.Config.Practice)
            {
                ui.Fill(new Rect(c - 260, 24, 520, 76), Ui.Panel);
                ui.Text(new Rect(c - 240, 24, 480, 76), "SHOOTAROUND   " + me.Stats.Fgm + " of " + me.Stats.Fga, 34, Color.white, TextAnchor.MiddleCenter);
                if (g.Holder == null) ui.Text(new Rect(0, 990, w - 40, 50), Controls.Label(Do.Pass) + ": get the ball back", 28, Color.white, TextAnchor.MiddleRight);
            }
            else
            {
                ui.Fill(new Rect(c - 460, 24, 920, 76), Ui.Panel);
                ui.Fill(new Rect(c - 460, 24, 10, 76), Figure.Team[0]); ui.Fill(new Rect(c + 450, 24, 10, 76), Figure.Team[1]);
                ui.Text(new Rect(c - 430, 24, 240, 76), TeamName(0), 30, Color.white);
                ui.Text(new Rect(c + 190, 24, 240, 76), TeamName(1), 30, Color.white, TextAnchor.MiddleRight);
                ui.Text(new Rect(c - 210, 24, 90, 76), g.Score[0].ToString(), 56, Color.white, TextAnchor.MiddleCenter);
                ui.Text(new Rect(c + 120, 24, 90, 76), g.Score[1].ToString(), 56, Color.white, TextAnchor.MiddleCenter);
                ui.Fill(new Rect(c - 120, 24, 240, 76), warn ? Ui.Accent : new Color(0, 0, 0, 0.4f));
                ui.Text(new Rect(c - 120, 24, 240, 76), warn ? "TAKE IT BACK" : g.Phase == Phase.Check ? "CHECK BALL" : mine ? "YOUR BALL" : "DEFENSE", 28, warn ? Color.black : Ui.Dim, TextAnchor.MiddleCenter);
            }

            ui.Fill(new Rect(30, 950, 360, 100), Ui.Panel);
            ui.Text(new Rect(50, 955, 330, 60), me.Build.Name + "   " + me.Build.Label + " " + (int)me.Build.R.Overall, 30, Color.white);
            ui.Fill(new Rect(50, 1022, 320, 10), new Color(1, 1, 1, 0.15f)); ui.Fill(new Rect(50, 1022, 320 * me.Stamina, 10), Ui.Accent);

            float age = g.Time - g.ShotFeedbackAt;
            if (age < 1.2f) ui.Text(new Rect(0, 112, w, 50), g.ShotFeedback, 34, new Color(1, 1, 1, Mathf.Clamp01((1.2f - age) * 3)), TextAnchor.MiddleCenter);
            float since = Time.time - callAt;
            if (since < 1.3f) ui.Text(new Rect(0, 230, w, 130), call, 110, new Color(1, 1, 1, Mathf.Clamp01((1.3f - since) * 3)), TextAnchor.MiddleCenter);
            if (me.Meter > 0) DrawMeter(me);
            DrawIcons(me);
            if (Controls.Held(Do.Box)) DrawTable(c - 620, 130);
        }

        void DrawMeter(Player me)
        {
            float k = Screen.height / 1080f, full = 180;
            Vector3 s = cam.WorldToScreenPoint(figures[me.Id].HeadAt);
            Rect r = new Rect(s.x / k + 60, (Screen.height - s.y) / k - 90, 24, full);
            ui.Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, full + 6), Color.white);
            ui.Fill(r, new Color(0.05f, 0.06f, 0.06f));
            float Y(float m) => Mathf.Clamp01(m / 1.3f) * full;
            ui.Fill(new Rect(r.x, r.yMax - Y(me.Meter), r.width, Y(me.Meter)), new Color(0.78f, 0.78f, 0.78f));
            ui.Fill(new Rect(r.x, r.yMax - Y(1 + me.GreenHalf), r.width, Y(1 + me.GreenHalf) - Y(1 - me.GreenHalf)), new Color(0.21f, 0.88f, 0.48f));
        }

        /// <summary>While icon pass is held, each teammate wears the button that throws to them.</summary>
        void DrawIcons(Player me)
        {
            if (g.Holder != me || !Controls.Held(Do.Icon)) return;
            Do[] by = { Do.Pass, Do.Bounce, Do.Shoot, Do.Lob };
            float k = Screen.height / 1080f;
            for (int i = 0; i < by.Length; i++)
            {
                Player p = g.MateAt(me, i);
                if (p == null) return;
                Vector3 s = cam.WorldToScreenPoint(figures[p.Id].HeadAt + Vector3.up * 0.45f);
                if (s.z < 0) continue;
                string name = Controls.Label(by[i]);
                float w = Mathf.Max(56, name.Length * 20 + 20);
                Rect r = new Rect(s.x / k - w / 2, (Screen.height - s.y) / k - 28, w, 56);
                ui.Fill(r, Ui.Accent);
                ui.Text(r, name, 30, Color.black, TextAnchor.MiddleCenter);
            }
        }

        static Texture2D Leather()
        {
            Texture2D t = new Texture2D(128, 64, TextureFormat.RGBA32, true);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 128; x++)
                {
                    float u = (x % 64) / 64f - 0.5f, v = y / 64f - 0.5f;
                    bool seam = y == 31 || y == 32 || x % 64 < 1 || x % 64 > 62 || Mathf.Abs(u * u / 0.0705f + v * v / 0.235f - 1) < 0.09f;
                    t.SetPixel(x, y, seam ? Kit.Hex(0x231A14) : Kit.Hex(0xD9742C));
                }
            t.Apply();
            return t;
        }
    }
}
