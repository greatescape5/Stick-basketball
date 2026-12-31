using System.Collections.Generic;
using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>
    /// Runs one game: steps the simulation on its own fixed tick, draws it at whatever frame rate the machine manages,
    /// and shows the menu, HUD and box score. It starts by itself in any scene, so there is nothing to wire up.
    /// </summary>
    public sealed class Match : MonoBehaviour
    {
        enum Screen_ { Menu, Playing, Paused, Over }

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
        int row;
        readonly int[] pick = { (int)Archetype.Slasher, (int)Archetype.StretchBig, (int)Difficulty.Pro };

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
            NewGame(false);
        }

        void NewGame(bool person)
        {
            demo = !person;
            int seed = System.Environment.TickCount & 0xFFFFF;
            System.Random r = new System.Random(seed);
            List<int> foes = new List<int>();
            while (foes.Count < 2) { int f = r.Next(8); if (f != pick[0] && f != pick[1] && !foes.Contains(f)) foes.Add(f); }
            g = new GameSim(new GameConfig
            {
                Seed = seed,
                Difficulty = person ? (Difficulty)pick[2] : Difficulty.Pro,
                Home = new[] { Build.Create((Archetype)pick[0]), Build.Create((Archetype)pick[1]) },
                Away = new[] { Build.Create((Archetype)foes[0]), Build.Create((Archetype)foes[1]) }
            });
            seat = new Seat(0);
            if (players != null) Destroy(players.gameObject);
            players = new GameObject("Players").transform;
            players.SetParent(transform, false);
            figures.Clear();
            foreach (Player p in g.Players) { Figure f = new Figure(p, players); f.Step(g); figures.Add(f); }
            ballWas = ballNow = Kit.U(g.Ball.Pos);
            court.Score(0, 0);
            acc = 0; overAt = -1; callAt = -9; behind = false;
            screen = person ? Screen_.Playing : Screen_.Menu;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (screen == Screen_.Playing)
            {
                if (Controls.PausePressed) screen = Screen_.Paused;
                if (Controls.CameraPressed) behind = !behind;
            }
            else if (screen == Screen_.Paused) { if (Controls.PausePressed || Controls.Confirm) screen = Screen_.Playing; }
            else MenuKeys();

            if (screen != Screen_.Paused)
            {
                PlayerInput input = demo ? default : Controls.Read(cam);
                for (acc += dt; acc >= GameSim.Dt; acc -= GameSim.Dt) Tick(input);
            }
            if (overAt >= 0 && Time.time - overAt > 2.6f)
            {
                overAt = -1;
                if (demo) NewGame(false); else screen = Screen_.Over;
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
            if (!behind)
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
            float s = 1 - Mathf.Exp(-dt * (behind ? 5 : 2.6f));
            shake *= Mathf.Exp(-dt * 7);
            cam.transform.position = Vector3.Lerp(cam.transform.position, at, s);
            look = Vector3.Lerp(look, to, s);
            cam.transform.LookAt(look + Vector3.up * (Mathf.Sin(Time.time * 58) * 0.06f * shake));
            cam.fieldOfView = 46;
        }

        // ------------------------------------------------------------ menu and HUD, in placeholder immediate-mode UI

        static readonly string[] Levels = { "Rookie", "Pro", "All-Star" };
        static readonly Color Panel = new Color(0.08f, 0.1f, 0.105f, 0.93f), Accent = new Color(0.85f, 0.95f, 0.24f), Dim = new Color(0.66f, 0.69f, 0.7f);
        GUIStyle style;

        void MenuKeys()
        {
            if (screen == Screen_.Over)
            {
                if (Controls.Confirm) NewGame(true);
                else if (Controls.PausePressed) NewGame(false);
                return;
            }
            row = Mathf.Clamp(row + Controls.MenuY, 0, 2);
            int step = Controls.MenuX, n = row == 2 ? 3 : 8;
            if (step != 0) pick[row] = (pick[row] + step + n) % n;
            if (Controls.Confirm) NewGame(true);
        }

        void OnGUI()
        {
            if (style == null) style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            float k = Screen.height / 1080f, w = Screen.width / k;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1));
            if (screen == Screen_.Menu) DrawMenu();
            else if (screen == Screen_.Over) DrawBox(w);
            else
            {
                DrawHud(w);
                if (screen == Screen_.Paused) { Text(new Rect(0, 380, w, 120), "PAUSED", 100, Color.white, TextAnchor.MiddleCenter); DrawControls(w - 760, 200); }
            }
        }

        static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(Rect r, string s, int size, Color c, TextAnchor a = TextAnchor.MiddleLeft)
        {
            style.fontSize = size; style.alignment = a; style.normal.textColor = c;
            GUI.Label(r, s, style);
        }

        void DrawMenu()
        {
            Fill(new Rect(90, 230, 620, 620), Panel);
            Text(new Rect(130, 260, 540, 90), "STREET BALL 2V2", 60, Color.white);
            Text(new Rect(130, 345, 540, 40), "Half court, first to 21 by 1s and 2s", 26, Dim);
            string[] names = { "Your build", "Teammate", "CPU level" };
            for (int i = 0; i < 3; i++)
            {
                Rect r = new Rect(120, 420 + i * 90, 560, 74);
                Fill(r, i == row ? new Color(1, 1, 1, 0.16f) : new Color(1, 1, 1, 0.05f));
                Text(new Rect(r.x + 20, r.y, 200, r.height), names[i], 28, Dim);
                Text(new Rect(r.x + 230, r.y, 260, r.height), i == 2 ? Levels[pick[2]] : Build.Labels[pick[i]], 32, Color.white, TextAnchor.MiddleCenter);
                int n = i == 2 ? 3 : 8;
                if (Button(new Rect(r.x + 180, r.y + 7, 50, 60), "<")) { row = i; pick[i] = (pick[i] + n - 1) % n; }
                if (Button(new Rect(r.x + 495, r.y + 7, 50, 60), ">")) { row = i; pick[i] = (pick[i] + 1) % n; }
            }
            Fill(new Rect(120, 710, 560, 84), Accent);
            if (Button(new Rect(120, 710, 560, 84), "PLAY", 40, new Color(0.08f, 0.1f, 0.1f))) NewGame(true);
            DrawControls(750, 230);
        }

        bool Button(Rect r, string s, int size = 36, Color? c = null)
        {
            Text(r, s, size, c ?? Accent, TextAnchor.MiddleCenter);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        static readonly string[,] Help =
        {
            { "Move, sprint", "WASD, Shift", "LS, RT" }, { "Shoot: hold, release in green", "Space", "X" }, { "Pump fake", "Tap Space", "Tap X" },
            { "Dribble moves", "Arrows", "RS" }, { "Layup near the rim", "Up", "RS up" }, { "Dunk near the rim", "Shift + Up", "RT + RS up" },
            { "Special dunk, open lane", "Shift + Down", "RT + RS down" }, { "Euro step on a drive", "Double Space", "Double X" }, { "Pass, bounce, lob", "E, R, F", "A, B, Y" },
            { "Alley-oop", "Double F", "Double Y" }, { "Call for a screen", "C", "LB" }, { "Post up, defensive stance", "Ctrl or Q", "LT" },
            { "Steal, block or rebound", "Space, F", "X, Y" }, { "Take charge, switch player", "R, E", "B, A" }, { "Camera, pause", "V, Esc", "R3, Menu" }
        };

        void DrawControls(float x, float y)
        {
            Fill(new Rect(x, y, 720, 620), Panel);
            for (int i = 0; i < Help.GetLength(0); i++)
                for (int j = 0; j < 3; j++)
                    Text(new Rect(x + 30 + (j == 0 ? 0 : j == 1 ? 370 : 540), y + 20 + i * 38.5f, 300, 38), Help[i, j], 24, j == 0 ? Dim : Color.white);
        }

        void DrawHud(float w)
        {
            Player me = g.Players[seat.Current];
            bool mine = g.Possession == me.Team, warn = mine && g.NeedsClear;
            float c = w / 2;
            Fill(new Rect(c - 460, 24, 920, 76), Panel);
            Fill(new Rect(c - 460, 24, 10, 76), Figure.Team[0]); Fill(new Rect(c + 450, 24, 10, 76), Figure.Team[1]);
            Text(new Rect(c - 430, 24, 240, 76), g.Players[0].Build.Name + " + " + g.Players[1].Build.Name, 30, Color.white);
            Text(new Rect(c + 190, 24, 240, 76), g.Players[2].Build.Name + " + " + g.Players[3].Build.Name, 30, Color.white, TextAnchor.MiddleRight);
            Text(new Rect(c - 210, 24, 90, 76), g.Score[0].ToString(), 56, Color.white, TextAnchor.MiddleCenter);
            Text(new Rect(c + 120, 24, 90, 76), g.Score[1].ToString(), 56, Color.white, TextAnchor.MiddleCenter);
            Fill(new Rect(c - 120, 24, 240, 76), warn ? Accent : new Color(0, 0, 0, 0.4f));
            Text(new Rect(c - 120, 24, 240, 76), warn ? "TAKE IT BACK" : g.Phase == Phase.Check ? "CHECK BALL" : mine ? "YOUR BALL" : "DEFENSE", 28, warn ? Color.black : Dim, TextAnchor.MiddleCenter);

            Fill(new Rect(30, 950, 360, 100), Panel);
            Text(new Rect(50, 955, 330, 60), me.Build.Name + "   " + me.Build.Label + " " + (int)me.Build.R.Overall, 30, Color.white);
            Fill(new Rect(50, 1022, 320, 10), new Color(1, 1, 1, 0.15f)); Fill(new Rect(50, 1022, 320 * me.Stamina, 10), Accent);

            float age = g.Time - g.ShotFeedbackAt;
            if (age < 1.2f) Text(new Rect(0, 112, w, 50), g.ShotFeedback, 34, new Color(1, 1, 1, Mathf.Clamp01((1.2f - age) * 3)), TextAnchor.MiddleCenter);
            float since = Time.time - callAt;
            if (since < 1.3f) Text(new Rect(0, 230, w, 130), call, 110, new Color(1, 1, 1, Mathf.Clamp01((1.3f - since) * 3)), TextAnchor.MiddleCenter);
            if (me.Meter > 0) DrawMeter(me);
        }

        void DrawMeter(Player me)
        {
            float k = Screen.height / 1080f, full = 180;
            Vector3 s = cam.WorldToScreenPoint(figures[me.Id].HeadAt);
            Rect r = new Rect(s.x / k + 60, (Screen.height - s.y) / k - 90, 24, full);
            Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, full + 6), Color.white);
            Fill(r, new Color(0.05f, 0.06f, 0.06f));
            float Y(float m) => Mathf.Clamp01(m / 1.3f) * full;
            Fill(new Rect(r.x, r.yMax - Y(me.Meter), r.width, Y(me.Meter)), new Color(0.78f, 0.78f, 0.78f));
            Fill(new Rect(r.x, r.yMax - Y(1 + me.GreenHalf), r.width, Y(1 + me.GreenHalf) - Y(1 - me.GreenHalf)), new Color(0.21f, 0.88f, 0.48f));
        }

        void DrawBox(float w)
        {
            float x = w / 2 - 620;
            Fill(new Rect(x, 260, 1240, 540), Panel);
            Text(new Rect(x + 40, 280, 1000, 90), (g.Winner == 0 ? "YOU WIN " : "YOU LOSE ") + g.Score[0] + "-" + g.Score[1], 64, Color.white);
            string[] head = { "PTS", "FG", "2PT", "REB", "AST", "STL", "BLK", "TO", "DNK", "+/-" };
            for (int j = 0; j < head.Length; j++) Text(new Rect(x + 380 + j * 82, 380, 80, 40), head[j], 26, Dim, TextAnchor.MiddleRight);
            for (int i = 0; i < g.Players.Length; i++)
            {
                Player p = g.Players[i];
                Stats s = p.Stats;
                float y = 430 + i * 60;
                Fill(new Rect(x + 24, y + 12, 6, 36), Figure.Team[p.Team]);
                Text(new Rect(x + 44, y, 360, 60), p.Build.Name + ", " + p.Build.Label + (i == 0 ? " (you)" : ""), 26, Color.white);
                object[] v = { s.Pts, s.Fgm + "/" + s.Fga, s.Twom + "/" + s.Twoa, s.Reb, s.Ast, s.Stl, s.Blk, s.Tov, s.Dunks, s.PlusMinus };
                for (int j = 0; j < v.Length; j++) Text(new Rect(x + 380 + j * 82, y, 80, 60), v[j].ToString(), 28, Color.white, TextAnchor.MiddleRight);
            }
            Fill(new Rect(x + 40, 700, 560, 76), Accent);
            if (Button(new Rect(x + 40, 700, 560, 76), "REMATCH", 34, new Color(0.08f, 0.1f, 0.1f))) NewGame(true);
            else if (Button(new Rect(x + 640, 700, 560, 76), "CHANGE BUILDS", 34)) NewGame(false);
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
