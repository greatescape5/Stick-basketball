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
        enum Screen_ { Menu, Playing, Paused, Over, Settings, Locker, Welcome, Replay, Lab }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<Match>() == null) new GameObject("Street Ball").AddComponent<Match>();
        }

        readonly List<Figure> figures = new List<Figure>();
        GameSim g;
        Seat seat;
        Tutorial tutorial;
        CageCourt court;
        Sfx sfx;
        Camera cam;
        Transform ball, players;
        Vector3 ballWas, ballNow, look = new Vector3(0, 1.2f, 4.5f);
        Screen_ screen = Screen_.Menu;
        bool demo = true;
        /// <summary>0 faces the baseline, 1 follows the player and 2 watches from the corner, or the sideline in full-court games.</summary>
        int view;
        float swing;
        float acc, shake, shakeAt, overAt = -1, callAt = -9, rumbleUntil;
        string call = "";
        int size = 2, minutes = 5, mate = (int)Archetype.StretchBig, mate2 = (int)Archetype.Lockdown, level = (int)Difficulty.Pro;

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
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 220;
            cam.transform.position = new Vector3(12, 6, 13);
            court = new CageCourt(transform);
            sfx = new Sfx(gameObject);
            Material leather = Kit.Surf("Asphalt", Color.white, 0.25f, 0.5f);
            leather.mainTexture = Leather();
            ball = Kit.Make("Ball", Kit.Ball(Court.BallR, Vector3.one), leather, transform).transform;
            LoadSaved();
            LoadMoves();
            NewGame(false);
            if (PlayerPrefs.GetInt("taught", 0) == 0) Show(Screen_.Welcome);
        }

        void NewGame(bool person, bool alone = false)
        {
            if (!person) { Backdrop(); return; }
            demo = false;
            int seed = System.Environment.TickCount & 0xFFFFF;
            award = null;
            GameConfig c = new GameConfig
            {
                Seed = seed, Practice = alone, Full = !alone && size == 5, QuarterSeconds = minutes * 60,
                Difficulty = (Difficulty)level
            };
            List<Archetype> mates = new List<Archetype>();
            if (!alone) mates.Add((Archetype)mate);
            if (!alone && size > 2) mates.Add((Archetype)mate2);
            Lineup.Fill(c, roster.Slots[roster.Main].ToBuild(), mates, alone ? 1 : size);
            if (alone) c.Away = new Build[0];
            tutorial = null;
            Load(new GameSim(c));
            view = 0;
            Show(Screen_.Playing);
        }

        void Load(GameSim game)
        {
            g = game;
            foreach (Player p in g.Players) p.Moves = moves;
            if (!demo) warm = null;
            reel = new Reel();
            dolls.Clear();
            court.Full(g.Config.Full);
            seat = new Seat(0);
            foreach (Figure f in figures) f.Dispose();
            if (players != null) Destroy(players.gameObject);
            players = new GameObject("Players").transform;
            players.SetParent(transform, false);
            figures.Clear();
            foreach (Player p in g.Players) { Figure f = new Figure(p, players); f.Step(g); figures.Add(f); dolls.Add(f.Doll); }
            ballWas = ballNow = Kit.U(g.World(g.Ball.Pos));
            court.Score(0, 0);
            acc = 0; overAt = -1; callAt = -9;
            swing = g.Turned ? 1 : 0;
        }

        // ------------------------------------------------------------ tutorial

        void StartTutorial()
        {
            demo = false;
            view = 0;
            award = null;
            tutorial = new Tutorial(roster.Slots[roster.Main].ToBuild());
            Load(tutorial.Game);
            Show(Screen_.Playing);
        }

        /// <summary>Some lessons bring other players, so the figures are built again. The end leads to the first player.</summary>
        void FollowTutorial()
        {
            if (tutorial.Finished) { EndTutorial(true); return; }
            if (tutorial.Game != g) Load(tutorial.Game);
        }

        void EndTutorial(bool finished)
        {
            bool first = PlayerPrefs.GetInt("taught", 0) == 0;
            PlayerPrefs.SetInt("taught", 1);
            PlayerPrefs.Save();
            Show(Screen_.Menu);
            NewGame(false);
            if (finished && first) { OpenLocker(); fresh = true; }
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Controls.Watch();
            if (screen == Screen_.Playing)
            {
                if (Controls.PausePressed) Show(Screen_.Paused);
                if (Controls.CameraPressed) view = (view + 1) % 3;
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
                EndGame();
            }
            if (rumbleUntil > 0 && Time.time > rumbleUntil) { rumbleUntil = 0; Controls.Rumble(0, 0); }

            if (screen == Screen_.Replay) PlayReplay(dt);
            else if (screen == Screen_.Lab) PlayLab(dt);
            else
            {
                float t = acc / GameSim.Dt;
                ball.position = Vector3.Lerp(ballWas, ballNow, t);
                if (demo) DrawWarmup(t, dt);
                else for (int i = 0; i < figures.Count; i++) figures[i].Draw(t, i == seat.Current, ball.position);
                Vector3 spin = Kit.U(g.Turned ? Court.TurnDir(g.Ball.Spin) : g.Ball.Spin);
                if (Running) ball.Rotate(spin, spin.magnitude * Mathf.Rad2Deg * dt, Space.World);
            }
            court.Draw(dt);
            Aim(dt);
        }

        void OnDisable() => Controls.Rumble(0, 0);

        void Tick(PlayerInput input)
        {
            if (demo) { TickWarmup(); return; }
            seat.Apply(g, input);
            if (tutorial != null) tutorial.Before();
            g.Tick();
            if (tutorial != null) tutorial.After();
            foreach (Figure f in figures) f.Step(g);
            reel.Add(g, dolls);
            ballWas = ballNow;
            ballNow = Kit.U(g.World(g.Ball.Pos));
            foreach (SimEvent e in g.Events)
            {
                sfx.On(e);
                if (e.Type == Ev.Net) court.Swish(e.Power, g.Turned);
                if (e.Type == Ev.Score) court.Score(g.Score[0], g.Score[1]);
                if (e.Type == Ev.GameOver) overAt = Time.time;
                if (e.Type == Ev.Dunk)
                {
                    // Harder for a faster run, a big dunk, and harder still over somebody.
                    Sim.Player d = g.Players[e.Player];
                    court.Yank(110 + 22 * d.Speed, g.Turned);
                    shake = Mathf.Max(shake, Mathf.Clamp(0.45f + d.Speed * 0.09f + (d.Dunk >= DunkStyle.Windmill && d.Dunk != DunkStyle.OneHand ? 0.2f : 0), 0.6f, 1.1f));
                    Buzz(0.5f + 0.4f * Mathf.Min(shake, 1), 0.5f, 0.3f);
                }
                if (e.Type == Ev.Poster) shake = 1.35f;
                if (e.Type == Ev.Block || e.Type == Ev.Knockdown) { shake = Mathf.Max(shake, 0.4f); Buzz(0.4f, 0.4f, 0.15f); }
                if (!string.IsNullOrEmpty(e.Text)) { call = e.Text; callAt = Time.time; }
            }
            if (tutorial != null) FollowTutorial();
        }

        void Buzz(float low, float high, float time) { Controls.Rumble(low, high); rumbleUntil = Time.time + time; }

        void Aim(float dt)
        {
            bool building = screen == Screen_.Lab;
            if (demo && screen != Screen_.Locker && !building) { Fly(dt); return; }
            Vector3 b = ball.position, at, to;
            bool locker = screen == Screen_.Locker;
            bool replay = screen == Screen_.Replay || building;
            if (locker) LockerView(out at, out to);
            else if (building) LabView(out at, out to);
            else if (replay) ReplayView(out at, out to);
            else if (view == 2 && g.Config.Full)
            {
                float z = Mathf.Clamp(b.z, 2.5f, Court.Length - 2.5f);
                at = new Vector3(13.2f, 6.4f, z);
                to = new Vector3(-0.6f + b.x * 0.25f, 1, z);
            }
            else if (view == 2)
            {
                at = new Vector3(9.4f + b.x * 0.12f, 4.7f, 10.4f + b.z * 0.16f);
                to = new Vector3(b.x * 0.5f - 0.2f, 1.35f, 1.5f + b.z * 0.42f);
            }
            else if (view == 0) Baseline(g.Holder == null ? b : figures[g.Holder.Id].HipsAt, dt, out at, out to);
            else
            {
                // Behind the player, looking at the basket the offense is attacking.
                Vector3 p = Kit.U(g.World(Kit.S(figures[seat.Current].HipsAt))), d = new Vector3(p.x, 0, p.z);
                float l = Mathf.Max(d.magnitude, 0.01f), keep = 1 - 0.65f * Mathf.Min(1, 9 / l);
                d /= l;
                d.z = Mathf.Max(0.25f, d.z);
                at = Kit.U(g.World(Kit.S(new Vector3(p.x, 0, p.z) + d * 5.2f + Vector3.up * 3.1f)));
                to = Kit.U(g.World(Kit.S(new Vector3(p.x * keep, 1.7f, p.z * keep))));
            }
            if (!locker && !replay)
            {
                Vector3 off = at - to;
                at = to + new Vector3(off.x, off.y * high, off.z) * zoom;
                // Zoomed out, it still stays in front of the trees.
                if (view == 0) at.z = Mathf.Clamp(at.z, g.Config.Full ? -4.5f : 0, g.Config.Full ? Court.Length + 4.5f : 19.5f);
            }
            float s = 1 - Mathf.Exp(-dt * (replay ? 12 : locker ? 7 : view == 1 ? 5 : view == 0 ? swing > 0 && swing < 1 ? 7 : 4.5f : 2.6f));
            shake *= Mathf.Exp(-dt * 5);
            shakeAt += dt;
            cam.transform.position = Vector3.Lerp(cam.transform.position, at, s);
            look = Vector3.Lerp(look, to, s);
            cam.transform.LookAt(look);
            // A dunk jolts the picture down first, then rattles it. Turning only, so the camera never drifts off its mark.
            if (shake > 0.01f && !replay && !locker) cam.transform.rotation *= Quaternion.Euler(1.5f * shake * Mathf.Cos(shakeAt * 44), 0.8f * shake * Mathf.Sin(shakeAt * 37), 1.1f * shake * Mathf.Sin(shakeAt * 51));
            cam.fieldOfView = 46;
            if (view == 0 && !locker && !replay) court.Clear(cam.transform.position.x, cam.transform.position.z); else court.ShowAll();
        }

        /// <summary>
        /// Behind whoever has the ball, or the loose ball, looking straight at the basket being attacked. When a full-court game changes ends,
        /// the camera swings round the open side instead of cutting through the players.
        /// </summary>
        void Baseline(Vector3 b, float dt, out Vector3 at, out Vector3 to)
        {
            swing = Mathf.MoveTowards(swing, g.Turned ? 1 : 0, dt / 0.9f);
            float round = Mathf.SmoothStep(0, 1, swing);
            Vector3 far = Kit.U(Court.Turn(Kit.S(b)));
            Vector3 to0 = BaselineAim(b, out Vector3 off0), to1 = BaselineAim(far, out Vector3 off1);
            to = Vector3.Lerp(to0, Kit.U(Court.Turn(Kit.S(to1))), round);
            at = to + Quaternion.Euler(0, 180 * round, 0) * Vector3.Lerp(off0, off1, round);
        }

        Vector3 BaselineAim(Vector3 b, out Vector3 off)
        {
            // Where there is no room left to back off, it rises and looks down instead.
            bool full = g.Config.Full;
            float edge = full ? Mathf.Clamp01((b.z - 21) / 3.5f) : Mathf.Clamp01((b.z - 9) / 4);
            Vector3 to = new Vector3(b.x * 0.55f, 1.4f - 0.5f * edge, b.z < 9 ? b.z * 0.45f : b.z - 4.95f + (full ? 2.2f * edge : 0));
            off = new Vector3(b.x * 0.35f, 5.2f + 0.6f * edge, Mathf.Clamp(b.z + 7.5f, 13.5f, full ? Court.Length + 4.5f : 19.5f)) - to;
            return to;
        }

        // ------------------------------------------------------------ HUD

        string ClockText()
        {
            int t = Mathf.CeilToInt(g.GameClock);
            string left = g.Phase == Phase.FreeThrow ? "FREE THROW" : g.Phase == Phase.Check ? "CHECK" : Mathf.CeilToInt(g.ShotClock).ToString();
            return (g.Quarter > 4 ? "OT" : "Q" + g.Quarter) + "  " + t / 60 + ":" + (t % 60).ToString("00") + "   " + left;
        }

        string TeamName(int team)
        {
            if (g.Config.Full) return team == 0 ? "Home" : "Away";
            string n = "";
            foreach (Player p in g.Players) if (p.Team == team) n += (n == "" ? "" : " + ") + p.Build.Name;
            return n;
        }

        void DrawHud(float w)
        {
            Player me = g.Players[seat.Current];
            bool full = g.Config.Full, mine = g.Possession == me.Team, warn = mine && g.NeedsClear;
            float c = w / 2;
            if (tutorial != null) DrawLesson(c);
            else if (g.Config.Practice)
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
                ui.Text(new Rect(c - 120, 24, 240, 76), full ? ClockText() : warn ? "TAKE IT BACK" : g.Phase == Phase.Check ? "CHECK BALL" : mine ? "YOUR BALL" : "DEFENSE", 28, warn ? Color.black : Ui.Dim, TextAnchor.MiddleCenter);
            }

            ui.Fill(new Rect(30, 950, 360, 100), Ui.Panel);
            ui.Text(new Rect(50, 955, 330, 60), me.Build.Name + "   " + me.Build.Label + " " + (int)me.Build.R.Overall, 30, Color.white);
            ui.Fill(new Rect(50, 1022, 320, 10), new Color(1, 1, 1, 0.15f)); ui.Fill(new Rect(50, 1022, 320 * me.Stamina, 10), Ui.Accent);

            float age = g.Time - g.ShotFeedbackAt;
            if (age < 1.2f) ui.Text(new Rect(0, tutorial != null ? 200 : 112, w, 50), g.ShotFeedback, 34, new Color(1, 1, 1, Mathf.Clamp01((1.2f - age) * 3)), TextAnchor.MiddleCenter);
            float since = Time.time - callAt;
            if (since < 1.3f) ui.Text(new Rect(0, 230, w, 130), call, 110, new Color(1, 1, 1, Mathf.Clamp01((1.3f - since) * 3)), TextAnchor.MiddleCenter);
            bool shotUp = g.Phase == Phase.Live && g.Ball.Shooter >= 0 && (g.Ball.State == BallState.Shot || g.Ball.State == BallState.Loose);
            if (shotUp && tutorial == null && !g.Config.Practice)
                ui.Text(new Rect(0, 990, w - 40, 50), Controls.Label(Do.Lob) + ": rebound    Hold " + Controls.LowLabel + ": box out", 28, Color.white, TextAnchor.MiddleRight);
            if (me.Meter > 0) DrawMeter(me);
            DrawIcons(me);
            if (Controls.Held(Do.Box)) DrawTable(c - 620, 130);
        }

        void DrawLesson(float c)
        {
            Tutorial.Lesson l = tutorial.Now;
            ui.Fill(new Rect(c - 520, 24, 1040, 168), Ui.Panel);
            ui.Text(new Rect(c - 500, 30, 1000, 30), "Lesson " + (tutorial.Step + 1) + " of " + Tutorial.Lessons.Length, 22, Ui.Dim, TextAnchor.MiddleCenter);
            ui.Text(new Rect(c - 500, 58, 1000, 52), tutorial.Passed ? "NICE" : l.Title.ToUpperInvariant(), 40, Color.white, TextAnchor.MiddleCenter);
            ui.Text(new Rect(c - 500, 110, 1000, 44), Controls.Fill(l.Text), 28, Color.white, TextAnchor.MiddleCenter);
            for (int i = 0; i < l.Need; i++) ui.Fill(new Rect(c - l.Need * 30 + i * 60 + 4, 166, 52, 10), i < tutorial.Count ? Ui.Accent : new Color(1, 1, 1, 0.15f));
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
            const int h = 256;
            Texture2D t = new Texture2D(h * 2, h, TextureFormat.RGBA32, true);
            Color[] px = new Color[h * h * 2];
            Color seam = Kit.Hex(0x231A14), hide = Kit.Hex(0xC9652A);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < h * 2; x++)
                {
                    float u = (x % h) / (float)h - 0.5f, v = (y + 0.5f) / h - 0.5f;
                    float d = Mathf.Min(Mathf.Min(Mathf.Abs(v), 0.5f - Mathf.Abs(u)) * 2, Mathf.Abs(u * u / 0.0705f + v * v / 0.235f - 1) * 0.3f);
                    px[y * h * 2 + x] = Color.Lerp(seam, hide * (0.9f + 0.2f * Mathf.PerlinNoise(x * 0.35f, y * 0.35f)), Mathf.SmoothStep(0, 1, (d - 0.014f) * 90));
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }
    }
}
