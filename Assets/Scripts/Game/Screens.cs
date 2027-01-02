using System;
using System.IO;
using DH.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DH.Game
{
    /// <summary>The placeholder menus: main menu, pause, settings, Locker and box score.</summary>
    public sealed partial class Match
    {
        static readonly string[] Levels = { "Rookie", "Pro", "All-Star" }, Bodies = { "Male", "Female" }, Tabs = { "Roster", "Build", "Look", "Progress" };

        readonly Ui ui = new Ui();
        Roster roster;
        Screen_ settingsFrom;
        float zoom = 1, high = 1;
        bool unsaved, fresh, help;
        Award award;

        // Remapping: which control is waiting for a press
        int waiting = -1;
        bool waitingPad;

        // Locker
        Figure doll;
        string dollIs = "";
        Vector3 dollAt = new Vector3(0, 0, 6);
        float turn;
        int slot, tab;
        float near, aimY = 1.02f;
        bool turning, sure;
        string typing;

        static string RosterFile => Path.Combine(Application.persistentDataPath, "roster.txt");
        bool Running => screen == Screen_.Playing || demo && screen != Screen_.Locker && screen != Screen_.Lab;

        void LoadSaved()
        {
            Controls.Load();
            zoom = Mathf.Clamp(PlayerPrefs.GetFloat("zoom", 1), 0.7f, 1.4f);
            high = Mathf.Clamp(PlayerPrefs.GetFloat("high", 1), 0.6f, 1.6f);
            string text = "";
            try { if (File.Exists(RosterFile)) text = File.ReadAllText(RosterFile); }
            catch (Exception e) { Debug.LogWarning("Could not read the roster: " + e.Message); }
            roster = Roster.Decode(text);
            size = PlayerPrefs.GetInt("size", 2);
            if (size != 3 && size != 5) size = 2;
            ui.Focus(PlayAt);
        }

        void SaveRoster()
        {
            unsaved = false;
            try { File.WriteAllText(RosterFile, roster.Encode()); }
            catch (Exception e) { Debug.LogWarning("Could not save the roster: " + e.Message); }
        }

        /// <summary>Where the Play button sits in the menu's order; bigger modes have more rows above it.</summary>
        int PlayAt => size == 5 ? 5 : size == 3 ? 4 : 3;

        void Show(Screen_ s)
        {
            screen = s;
            waiting = -1;
            help = false;
            StopTyping();
            ui.Focus(s == Screen_.Menu ? PlayAt : 0);
        }

        void MenuUpdate()
        {
            // The press that answers a question must not also press a button.
            if (waiting >= 0)
            {
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame || Controls.Listen((Do)waiting, waitingPad)) waiting = -1;
                return;
            }
            if (typing != null)
            {
                if (Keyboard.current != null && Keyboard.current.backspaceKey.wasPressedThisFrame && typing.Length > 0) typing = typing.Substring(0, typing.Length - 1);
                bool done = Controls.Confirm || Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
                if (!done && !Controls.Back) return;
                if (done && typing.Trim().Length > 0) { roster.Slots[slot].Name = PlayerSpec.CleanName(typing); unsaved = true; }
                StopTyping();
                return;
            }
            if (unsaved && !ui.Dragging) SaveRoster();
            if (screen == Screen_.Paused && Controls.PausePressed) { Show(Screen_.Playing); return; }
            if (screen == Screen_.Locker && Controls.TabStep != 0) OpenTab(Wrap(tab, Controls.TabStep, Tabs.Length));
            if (Controls.Back)
            {
                if (screen == Screen_.Settings) CloseSettings();
                else if (screen == Screen_.Locker) CloseLocker();
                else if (screen == Screen_.Paused) Show(Screen_.Playing);
                else if (screen == Screen_.Replay) CloseReplay();
                else if (screen == Screen_.Lab) CloseLab();
                else if (screen == Screen_.Over) NewGame(false);
                else if (screen == Screen_.Welcome) EndTutorial(false);
                return;
            }
            ui.Poll();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            ui.Begin();
            float w = ui.Width;
            if (screen == Screen_.Menu) DrawMenu();
            else if (screen == Screen_.Over) DrawOver(w);
            else if (screen == Screen_.Welcome) DrawWelcome(w);
            else if (screen == Screen_.Replay) DrawReplay(w);
            else if (screen == Screen_.Lab) DrawLab(w);
            else if (screen == Screen_.Settings) DrawSettings(w);
            else if (screen == Screen_.Locker) DrawLocker(w);
            else
            {
                DrawHud(w);
                if (screen == Screen_.Paused) DrawPause(w);
            }
            ui.End();
        }

        // ------------------------------------------------------------ main menu, pause, box score

        static readonly int[] Sizes = { 2, 3, 5 };

        void DrawMenu()
        {
            PlayerSpec me = roster.Slots[roster.Main];
            float y = 130;
            ui.Fill(new Rect(90, y, 620, 860), Ui.Panel);
            ui.Text(new Rect(120, y + 15, 560, 80), "STREET BALL", 60, Color.white);
            ui.Text(new Rect(120, y + 95, 560, 40), size == 5 ? "Full court, four quarters, 2s and 3s" : "Half court, first to 21 by 1s and 2s", 26, Ui.Dim);
            ui.Text(new Rect(136, y + 140, 180, 60), "Playing as", 28, Ui.Dim);
            ui.Text(new Rect(322, y + 140, 350, 60), me.Name + ", " + Build.Labels[(int)me.Archetype], 32, Color.white);
            Rect Next() { y += 72; return new Rect(120, y + 133, 560, 64); }
            float top = y;
            int turn = ui.Stepper(Next(), "Mode", size + "v" + size);
            if (turn != 0) { size = Sizes[Wrap(Array.IndexOf(Sizes, size), turn, Sizes.Length)]; PlayerPrefs.SetInt("size", size); }
            mate = Wrap(mate, ui.Stepper(Next(), size > 2 ? "Teammate 1" : "Teammate", Build.Labels[mate]), 8);
            if (size > 2) mate2 = Wrap(mate2, ui.Stepper(Next(), "Teammate 2", Build.Labels[mate2]), 8);
            if (size == 5) minutes = Mathf.Clamp(minutes + ui.Stepper(Next(), "Quarters", minutes + " minutes"), 2, 10);
            level = Wrap(level, ui.Stepper(Next(), "CPU level", Levels[level]), 3);
            y = top + 60;
            System.Collections.Generic.List<Archetype> team = new System.Collections.Generic.List<Archetype> { me.Archetype, (Archetype)mate };
            if (size > 2) team.Add((Archetype)mate2);
            string chem = Chem.Describe(team);
            ui.Text(new Rect(136, top + 497 + 60, 530, 24), "Chemistry: " + (chem == "" ? "none" : chem), 21, Ui.Dim);
            if (ui.Button(new Rect(120, y + 527, 560, 74), "PLAY", true, 40)) { NewGame(true); return; }
            if (ui.Button(new Rect(120, y + 612, 560, 56), "Shootaround")) { NewGame(true, true); return; }
            if (ui.Button(new Rect(120, y + 678, 172, 56), "Locker", false, 27)) { OpenLocker(); return; }
            if (ui.Button(new Rect(304, y + 678, 192, 56), "Animations", false, 27)) { OpenLab(); return; }
            if (ui.Button(new Rect(508, y + 678, 172, 56), "Settings", false, 27)) { OpenSettings(); return; }
            if (ui.Button(new Rect(120, y + 744, 274, 44), help ? "Hide controls" : "Controls", help, 24)) help = !help;
            if (ui.Button(new Rect(406, y + 744, 274, 44), "Quit", false, 24)) Application.Quit();
            if (help) DrawControls(750, 230); else DrawStar();
        }

        /// <summary>Shown once, the first time the game runs.</summary>
        void DrawWelcome(float w)
        {
            float x = w / 2 - 400;
            ui.Fill(new Rect(x, 310, 800, 440), Ui.Panel);
            ui.Text(new Rect(x + 40, 330, 720, 90), "NEW HERE?", 60, Color.white);
            ui.Text(new Rect(x + 40, 425, 720, 40), "The tutorial takes about five minutes. Then you make your player.", 28, Ui.Dim);
            ui.Text(new Rect(x + 40, 465, 720, 40), "You can play it later from Settings.", 28, Ui.Dim);
            if (ui.Button(new Rect(x + 40, 540, 720, 84), "START THE TUTORIAL", true, 36)) StartTutorial();
            else if (ui.Button(new Rect(x + 40, 638, 720, 70), "Skip it")) EndTutorial(false);
        }

        static int Wrap(int v, int step, int n) => (v + step + n) % n;

        void DrawPause(float w)
        {
            ui.Fill(new Rect(90, 230, 620, 480), Ui.Panel);
            ui.Text(new Rect(120, 250, 560, 90), "PAUSED", 60, Color.white);
            if (ui.Button(new Rect(120, 360, 560, 76), "RESUME", true, 34)) Show(Screen_.Playing);
            else if (ui.Button(new Rect(120, 450, 560, 70), "Settings")) OpenSettings();
            else if (ui.Button(new Rect(120, 534, 560, 70), tutorial != null ? "Leave the tutorial" : g.Config.Practice ? "Finish shooting" : "Leave game"))
            {
                if (tutorial != null) EndTutorial(false); else if (g.Config.Practice) EndGame(); else NewGame(false);
            }
            else if (tutorial == null && ui.Button(new Rect(120, 618, 560, 70), "Replay and photo")) OpenReplay(reel.Last());
            else if (tutorial != null && ui.Button(new Rect(120, 618, 560, 70), "Skip this lesson")) { tutorial.Skip(); Show(Screen_.Playing); FollowTutorial(); }
            else DrawControls(750, 230);
        }

        void DrawControls(float x, float y)
        {
            string K(Do a) => Controls.KeyName(a);
            string P(Do a) => Controls.PadName(a);
            string[,] help =
            {
                { "Action", "Keyboard", Controls.IsSony ? "PlayStation" : "Xbox pad" },
                { "Move, sprint", K(Do.Up) + K(Do.Left) + K(Do.Down) + K(Do.Right) + ", " + K(Do.Sprint), "LS, " + P(Do.Sprint) },
                { "Shoot: hold, release in green", K(Do.Shoot) + " or hold " + K(Do.StickDown), P(Do.Shoot) + " or hold RS down" },
                { "Pump fake", "Tap " + K(Do.Shoot), "Tap " + P(Do.Shoot) },
                { "Dribble moves", K(Do.StickLeft) + ", " + K(Do.StickDown) + ", " + K(Do.StickRight), "RS" },
                { "Layup near the rim", K(Do.StickUp), "RS up" },
                { "Dunk near the rim", K(Do.Sprint) + " + " + K(Do.StickUp), P(Do.Sprint) + " + RS up" },
                { "Big dunks: down, side or both", K(Do.Sprint) + " + " + K(Do.StickLeft) + "/" + K(Do.StickDown) + "/" + K(Do.StickRight), P(Do.Sprint) + " + RS" },
                { "Euro step on a drive", "Double " + K(Do.Shoot), "Double " + P(Do.Shoot) },
                { "Pass, bounce, lob", K(Do.Pass) + ", " + K(Do.Bounce) + ", " + K(Do.Lob), P(Do.Pass) + ", " + P(Do.Bounce) + ", " + P(Do.Lob) },
                { "Alley-oop", "Double " + K(Do.Lob), "Double " + P(Do.Lob) },
                { "Icon pass, screen", K(Do.Icon) + ", " + K(Do.Screen), P(Do.Icon) + ", " + P(Do.Screen) },
                { "Stay low, hands up", K(Do.StickDown) + ", " + K(Do.StickUp), P(Do.Stance) + ", RS up (tilt for one hand)" },
                { "Rebound, box out (shot in the air)", K(Do.Lob) + ", hold " + K(Do.StickDown), P(Do.Lob) + ", hold " + P(Do.Stance) },
                { "Steal, block", K(Do.Shoot) + ", " + K(Do.Lob), P(Do.Shoot) + ", " + P(Do.Lob) },
                { "Charge, switch (hold: matchup)", K(Do.Bounce) + ", " + K(Do.Pass), P(Do.Bounce) + ", " + P(Do.Pass) },
                { "Box score, camera, pause", K(Do.Box) + ", " + K(Do.Camera) + ", " + K(Do.Pause), P(Do.Box) + ", " + P(Do.Camera) + ", " + P(Do.Pause) }
            };
            ui.Fill(new Rect(x, y, 860, 650), Ui.Panel);
            for (int i = 0; i < help.GetLength(0); i++)
                for (int j = 0; j < 3; j++)
                    ui.Text(new Rect(x + (j == 0 ? 30 : j == 1 ? 390 : 620), y + 12 + i * 36.8f, j == 0 ? 350 : 215, 38), help[i, j], 24, i == 0 || j == 0 ? Ui.Dim : Color.white);
        }

        /// <summary>Pay out what was just played. Leaving a game early skips this and earns nothing.</summary>
        void EndGame()
        {
            Progress p = roster.Slots[roster.Main].Progress;
            award = g.Config.Practice ? p.Practice(g.Players[0]) : p.Finish(g, g.Players[0]);
            SaveRoster();
            Show(Screen_.Over);
        }

        void DrawOver(float w)
        {
            float x = w / 2 - 620, y = 80;
            bool alone = g.Config.Practice;
            Stats mine = g.Players[0].Stats;
            Progress p = roster.Slots[roster.Main].Progress;
            ui.Fill(new Rect(x, y, 1240, 920), Ui.Panel);
            ui.Text(new Rect(x + 40, y + 15, 490, 90), alone ? "SHOOTAROUND  " + mine.Fgm + " of " + mine.Fga : (g.Winner == 0 ? "YOU WIN " : "YOU LOSE ") + g.Score[0] + "-" + g.Score[1], 64, Color.white);
            y += 105;
            if (!alone) { DrawTable(x, y); y += 70 + g.Players.Length * RowHeight; }
            string up = award.LevelAfter > award.LevelBefore ? "   Level up: " + award.Points + " attribute points to spend in the Locker" : "";
            ui.Text(new Rect(x + 40, y, 1160, 50), "+" + award.Xp + " XP, level " + p.Level + up, 32, up == "" ? Color.white : Ui.Accent);
            DrawXp(p, new Rect(x + 40, y + 58, 1160, 14));
            y += 110;
            if (award.Badges.Count > 0) ui.Text(new Rect(x + 40, y, 1160, 44), "New badge: " + string.Join(", ", award.Badges), 28, Ui.Accent);
            if (!alone)
            {
                int n = 0;
                for (int i = 0; i < Progress.Badges.Length; i++)
                    if (Progress.Badges[i].Count(mine) > 0) { DrawBadge(p, i, new Rect(x + 40 + n % 2 * 590, y + 46 + n / 2 * 34, 560, 33)); n++; }
            }
            if (!alone && reel.Clips.Count > 0)
            {
                // Beside the score, because the tables below can fill the rest.
                for (int i = 0; i < reel.Clips.Count; i++)
                    if (ui.Button(new Rect(x + 545 + i % 3 * 222, 92 + i / 3 * 44, 214, 40), reel.Clips[i].Name, false, 19)) { OpenReplay(reel.Clips[i]); return; }
            }
            if (ui.Button(new Rect(x + 40, 914, 560, 76), alone ? "KEEP SHOOTING" : "REMATCH", true, 34)) NewGame(true, alone);
            else if (ui.Button(new Rect(x + 640, 914, 560, 76), "Main menu", false, 34)) NewGame(false);
        }

        void DrawXp(Progress p, Rect r)
        {
            bool top = p.Level >= Progress.MaxLevel;
            ui.Fill(r, new Color(0, 0, 0, 0.5f));
            ui.Fill(new Rect(r.x, r.y, r.width * (top ? 1 : p.Into / (float)Progress.Need(p.Level)), r.height), Ui.Accent);
            ui.Text(new Rect(r.x, r.yMax + 2, r.width, 32), top ? "Top level" : p.Into + " of " + Progress.Need(p.Level) + " XP to the next level", 22, Ui.Dim);
        }

        void DrawBadge(Progress p, int i, Rect r)
        {
            Badge b = Progress.Badges[i];
            int t = p.Tier(i);
            ui.Text(new Rect(r.x, r.y, r.width * 0.32f, r.height), b.Name, 24, Color.white);
            ui.Text(new Rect(r.x + r.width * 0.34f, r.y, r.width * 0.4f, r.height), p.Counts[i] + (t < b.Need.Length ? " of " + b.Need[t] : "") + " " + b.Unit, 22, Ui.Dim);
            if (t > 0) ui.Text(new Rect(r.x + r.width * 0.75f, r.y, r.width * 0.25f, r.height), Progress.Tiers[t], 22, Ui.Accent, TextAnchor.MiddleRight);
        }

        /// <summary>Ten players need shorter rows than four.</summary>
        float RowHeight => g.Players.Length > 6 ? 40 : 60;

        void DrawTable(float x, float y)
        {
            bool full = g.Config.Full;
            float h = RowHeight;
            ui.Fill(new Rect(x, y, 1240, 70 + g.Players.Length * h), Ui.Panel);
            Player mvp = g.Winner >= 0 ? g.Mvp() : null;
            string[] head = { "PTS", "FG", full ? "3PT" : "2PT", full ? "FT" : "DNK", "REB", "AST", "STL", "BLK", "TO", full ? "PF" : "", "+/-" };
            for (int j = 0; j < head.Length; j++) ui.Text(new Rect(x + 370 + j * 76, y + 10, 74, 40), head[j], 25, Ui.Dim, TextAnchor.MiddleRight);
            for (int i = 0; i < g.Players.Length; i++)
            {
                Player p = g.Players[i];
                Stats s = p.Stats;
                float at = y + 58 + i * h;
                ui.Fill(new Rect(x + 24, at + h * 0.2f, 6, h * 0.6f), Figure.Team[p.Team]);
                ui.Text(new Rect(x + 44, at, 330, h), p.Build.Name + ", " + p.Build.Label + (i == 0 ? " (you)" : "") + (p == mvp ? "  MVP" : ""), 25, Color.white);
                object[] v =
                {
                    s.Pts, s.Fgm + "/" + s.Fga, s.Twom + "/" + s.Twoa, full ? s.Ftm + "/" + s.Fta : s.Dunks.ToString(), s.Reb, s.Ast, s.Stl, s.Blk, s.Tov,
                    full ? s.Fouls.ToString() : "", s.PlusMinus
                };
                for (int j = 0; j < v.Length; j++) ui.Text(new Rect(x + 370 + j * 76, at, 74, h), v[j].ToString(), 26, Color.white, TextAnchor.MiddleRight);
            }
        }

        // ------------------------------------------------------------ settings

        void OpenSettings() { settingsFrom = screen; Show(Screen_.Settings); }

        void CloseSettings()
        {
            PlayerPrefs.SetFloat("zoom", zoom);
            PlayerPrefs.SetFloat("high", high);
            PlayerPrefs.Save();
            Show(settingsFrom);
        }

        void DrawSettings(float w)
        {
            float x = w / 2 - 700;
            ui.Fill(new Rect(x, 60, 1400, 960), Ui.Panel);
            ui.Text(new Rect(x + 40, 75, 700, 80), "SETTINGS", 56, Color.white);
            ui.Text(new Rect(x + 40, 150, 1320, 40), "Pick a control, then press the key or button you want. A control already using it swaps over.", 26, Ui.Dim);
            for (int i = 0; i < Controls.Count; i++)
            {
                float cx = x + 40 + i / 10 * 670, y = 205 + i % 10 * 56;
                Do a = (Do)i;
                ui.Text(new Rect(cx, y, 330, 48), Controls.Names[i], 25, Ui.Dim);
                if (ui.Button(new Rect(cx + 340, y, 150, 48), waiting == i && !waitingPad ? "Press" : Controls.KeyName(a), waiting == i && !waitingPad, 25)) { waiting = i; waitingPad = false; }
                if (i >= Controls.FirstOnPad && ui.Button(new Rect(cx + 500, y, 130, 48), waiting == i && waitingPad ? "Press" : Controls.PadName(a), waiting == i && waitingPad, 25)) { waiting = i; waitingPad = true; }
            }
            zoom = ui.Slider(new Rect(x + 40, 780, 650, 60), "Camera distance", Mathf.RoundToInt(zoom * 100) + "%", zoom, 0.7f, 1.4f, 0.05f);
            high = ui.Slider(new Rect(x + 710, 780, 650, 60), "Camera height", Mathf.RoundToInt(high * 100) + "%", high, 0.6f, 1.6f, 0.05f);
            if (ui.Button(new Rect(x + 40, 900, 430, 76), "DONE", true, 34)) CloseSettings();
            else if (ui.Button(new Rect(x + 485, 900, 430, 76), "Play the tutorial")) { CloseSettings(); StartTutorial(); }
            else if (ui.Button(new Rect(x + 930, 900, 430, 76), "Reset to defaults")) { Controls.Reset(); zoom = high = 1; }
        }

        // ------------------------------------------------------------ Locker

        void OpenLocker()
        {
            slot = roster.Main;
            tab = 0; turn = 0; FullBody(); turning = false;
            players.gameObject.SetActive(false);
            ball.gameObject.SetActive(false);
            Show(Screen_.Locker);
        }

        void CloseLocker()
        {
            fresh = false;
            SaveRoster();
            if (doll != null) doll.Dispose();
            doll = null; dollIs = "";
            ball.gameObject.SetActive(true);
            NewGame(false);
        }

        void OpenTab(int t) { tab = t; sure = false; ui.Focus(t); }

        void LockerView(out Vector3 at, out Vector3 to)
        {
            PlayerSpec s = roster.Slots[slot];
            string now = s.Encode();
            if (now != dollIs)
            {
                if (doll != null) doll.Dispose();
                dollIs = now;
                dollPlayer = new Player { Build = s.ToBuild(), Pos = new System.Numerics.Vector3(dollAt.x, dollAt.y, dollAt.z) };
                doll = new Figure(dollPlayer, transform);
            }
            float tall = s.HeightCm / 100f;
            HandleDoll(tall);
            if (turning) turn += Time.deltaTime * 1.4f;
            dollPlayer.Facing = 0.35f + turn;
            doll.Pose(Time.time);
            doll.Draw(1, false, Vector3.down * 9);
            at = dollAt + new Vector3(0, aimY + 0.43f - 0.37f * near, Far);
            to = dollAt + new Vector3(0.12f * (1 - 0.8f * near), aimY, 0);
        }

        Player dollPlayer;

        float Far => 4.2f - 3.3f * near;
        void FullBody() { near = 0; aimY = 1.02f; }

        /// <summary>
        /// Drag or the right stick spins the player. Scrolling zooms on the spot under the mouse, so it stays there: face,
        /// hands or shoes. The triggers zoom on the face.
        /// </summary>
        void HandleDoll(float tall)
        {
            Vector2 m = ui.Pointer;
            float w = ui.Width;
            bool panel = m.y < 90 || new Rect(30, 110, 420, 500).Contains(m) || new Rect(w - 610, 110, 580, tab == 1 || tab == 2 ? 950 : 760).Contains(m) || new Rect(w / 2 - 330, 980, 620, 60).Contains(m);
            float spin = Controls.Look(panel).x;
            if (spin != 0) { turn += spin * 1.7f; turning = false; }
            float zoomBy = Controls.Zoom(Time.deltaTime);
            if (zoomBy == 0 || panel && !Controls.UsingPad) return;
            float was = Far, up = Controls.UsingPad ? 0.25f : (1 - m.y / 540) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2);
            near = Mathf.Clamp01(near - zoomBy * 1.2f);
            aimY = Mathf.Clamp(aimY + up * (was - Far), Mathf.Lerp(1.02f, 0.08f, near), Mathf.Lerp(1.02f, tall * 0.93f, near));
        }

        void DrawLocker(float w)
        {
            ui.Fill(new Rect(0, 0, w, 90), Ui.Panel);
            for (int i = 0; i < Tabs.Length; i++) if (ui.Button(new Rect(30 + i * 200, 12, 190, 66), Tabs[i], i == tab, 32)) OpenTab(i);
            if (ui.Button(new Rect(w - 230, 12, 200, 66), "Done", false, 32)) { CloseLocker(); return; }

            ui.Fill(new Rect(30, 110, 420, 500), Ui.Panel);
            for (int i = 0; i < Roster.Size; i++)
            {
                PlayerSpec s = roster.Slots[i];
                Rect r = new Rect(46, 126 + i * 95, 388, 86);
                if (i == slot) ui.Fill(new Rect(r.x - 10, r.y, 6, r.height), Ui.Accent);
                string name = s == null ? "Empty slot" : s.Name + (i == roster.Main ? " (main)" : "");
                if (!ui.Button(r, name, false, 30, s == null ? "Create a player" : Build.Labels[(int)s.Archetype] + ", " + s.Overall + " overall, level " + s.Progress.Level)) continue;
                slot = i; sure = false;
                if (s != null) continue;
                roster.Slots[i] = PlayerSpec.New((Archetype)(i * 3 % 8));
                unsaved = true;
                tab = 0;
            }

            if (fresh)
            {
                ui.Fill(new Rect(480, 110, w - 1120, 60), Ui.Panel);
                ui.Text(new Rect(500, 110, w - 1160, 60), "Now make your player, then press Done", 30, Ui.Accent, TextAnchor.MiddleCenter);
            }
            float x = w - 610;
            ui.Fill(new Rect(x, 110, 580, tab == 1 || tab == 2 ? 950 : 760), Ui.Panel);
            PlayerSpec p = roster.Slots[slot];
            if (tab == 0) DrawRoster(p, x + 20); else if (tab == 1) DrawBuild(p, x + 20); else if (tab == 2) DrawLook(p, x + 20); else DrawProgress(p.Progress, x + 20);

            float c = w / 2 - 330;
            if (ui.Button(new Rect(c, 980, 200, 60), "Close up", near > 0.5f, 26)) { near = 0.8f; aimY = roster.Slots[slot].HeightCm / 100f * 0.9f; }
            if (ui.Button(new Rect(c + 210, 980, 200, 60), "Full body", near == 0, 26)) FullBody();
            if (ui.Button(new Rect(c + 420, 980, 200, 60), "Rotate", turning, 26)) turning = !turning;
        }

        void DrawRoster(PlayerSpec p, float x)
        {
            if (ui.Button(new Rect(x, 130, 540, 80), typing != null ? typing + "_" : p.Name, false, 36, typing != null ? "Type a name, then press Enter" : "Press to rename") && Keyboard.current != null)
            {
                typing = "";
                Keyboard.current.onTextInput += Type;
            }
            int a = ui.Stepper(new Rect(x, 225, 540, 66), "Archetype", Build.Labels[(int)p.Archetype]), b = ui.Stepper(new Rect(x, 303, 540, 66), "Body", Bodies[(int)p.Body]);
            if (a != 0 || b != 0)
            {
                roster.Slots[slot] = p.Rebuild((Archetype)Wrap((int)p.Archetype, a, 8), (BodyType)Wrap((int)p.Body, b, 2));
                unsaved = true;
            }
            ui.Text(new Rect(x, 380, 540, 40), "Changing either spends the points again. Level and badges stay.", 24, Ui.Dim);
            if (slot == roster.Main) ui.Text(new Rect(x, 440, 540, 70), "This is your main player", 28, Color.white, TextAnchor.MiddleCenter);
            else if (ui.Button(new Rect(x, 440, 540, 70), "Make main player", true)) { roster.Main = slot; unsaved = true; }
            if (roster.Count < 2 || !ui.Button(new Rect(x, 525, 540, 66), sure ? "Press again to delete" : "Delete player")) return;
            if (sure) { roster.Delete(slot); slot = roster.Main; unsaved = true; }
            sure = !sure;
        }

        void Type(char c) { if (typing != null && typing.Length < 14 && !char.IsControl(c)) typing += c; }

        void StopTyping()
        {
            if (typing != null && Keyboard.current != null) Keyboard.current.onTextInput -= Type;
            typing = null;
        }

        void DrawBuild(PlayerSpec p, float x)
        {
            ui.Text(new Rect(x, 118, 540, 46), p.Left + " points left, " + p.Overall + " overall", 32, Color.white);
            int H(string name, int row, int v, int lo, int hi, string unit) => (int)ui.Slider(new Rect(x, 168 + row * 46, 540, 42), name, v + unit, v, lo, hi, 1, 0.28f);
            int h = H("Height", 0, p.HeightCm, p.MinHeight, p.MaxHeight, " cm"), kg = H("Weight", 1, p.WeightKg, PlayerSpec.MinWeight, PlayerSpec.MaxWeight, " kg");
            int ws = H("Wingspan", 2, p.WingspanCm, p.MinWingspan, p.MaxWingspan, " cm"), sh = H("Shoulders", 3, p.Shoulders, 0, 100, "");
            if (h != p.HeightCm || kg != p.WeightKg || ws != p.WingspanCm || sh != p.Shoulders)
            {
                p.HeightCm = h; p.WeightKg = kg; p.WingspanCm = ws; p.Shoulders = sh;
                p.Fix();
                unsaved = true;
            }
            for (int i = 0; i < PlayerSpec.Attributes; i++)
            {
                Rect r = new Rect(x, 360 + i * 39, 540, 36);
                int step = ui.Stepper(r, PlayerSpec.Names[i], null, 0.36f, 23);
                if (step != 0 && p.Spend(i, step)) unsaved = true;
                Rect bar = new Rect(r.x + 240, r.center.y - 5, 200, 10);
                ui.Fill(bar, new Color(0, 0, 0, 0.5f));
                ui.Fill(new Rect(bar.x, bar.y, bar.width * p.Cap(i) / 100, 10), new Color(1, 1, 1, 0.25f));
                ui.Fill(new Rect(bar.x, bar.y, bar.width * p.Rating(i) / 100, 10), Ui.Accent);
                ui.Text(new Rect(bar.xMax + 8, r.y, 50, r.height), p.Rating(i).ToString(), 23, Color.white, TextAnchor.MiddleRight);
            }
            if (ui.Button(new Rect(x, 992, 540, 54), "Spend points for me", false, 26)) { p.AutoSpend(); unsaved = true; }
        }

        void DrawProgress(Progress p, float x)
        {
            ui.Text(new Rect(x, 120, 540, 50), "Level " + p.Level, 36, Color.white);
            DrawXp(p, new Rect(x, 176, 540, 14));
            ui.Text(new Rect(x, 240, 540, 44), "Record against the CPU", 28, Color.white);
            string[] head = { "Mode", "W-L", "PTS", "REB", "AST" };
            for (int j = 0; j < head.Length; j++) ui.Text(new Rect(x + j * 108, 284, 100, 36), head[j], 23, Ui.Dim);
            for (int m = 0; m < Progress.Modes; m++)
            {
                int at = m * Progress.RecordSize, n = p.Record[at] + p.Record[at + 1];
                string Per(int k) => n == 0 ? "-" : (p.Record[at + k] / (float)n).ToString("0.0");
                string[] v = { Progress.ModeNames[m], p.Record[at] + "-" + p.Record[at + 1], Per(2), Per(3), Per(4) };
                for (int j = 0; j < v.Length; j++) ui.Text(new Rect(x + j * 108, 318 + m * 34, 100, 33), v[j], 25, Color.white);
            }
            ui.Text(new Rect(x, 420, 540, 44), "Badges", 28, Color.white);
            for (int i = 0; i < Progress.Badges.Length; i++) DrawBadge(p, i, new Rect(x, 466 + i * 42, 540, 40));
            ui.Text(new Rect(x, 815, 540, 36), "Each tier adds 2 to its rating, even past the cap.", 22, Ui.Dim);
        }

        void DrawLook(PlayerSpec p, float x)
        {
            int Row(string name, float y, uint[] colors, int chosen)
            {
                ui.Text(new Rect(x, y, 540, 34), name, 25, Ui.Dim);
                for (int i = 0; i < colors.Length; i++)
                    if (ui.Swatch(new Rect(x + i % 8 * 67, y + 36 + i / 8 * 55, 56, 47), Kit.Hex(colors[i]), i == chosen)) { chosen = i; unsaved = true; }
                return chosen;
            }
            bool female = p.Body == BodyType.Female;
            int turn = ui.Stepper(new Rect(x, 118, 540, 56), "Face", (p.Face + 1) + " of " + Faces.Count, 0.3f, 26);
            // A new face brings its own skin tone, which can still be changed after.
            if (turn != 0) { p.Face = Wrap(p.Face, turn, Faces.Count); p.Skin = Faces.Skin(p.Face, female); unsaved = true; }
            p.Skin = Row("Skin tone", 182, PlayerSpec.Skins, p.Skin);
            p.Top = Row("Top colour", 332, PlayerSpec.Cloth, p.Top);
            p.Shorts = Row("Bottoms colour", 482, PlayerSpec.Cloth, p.Shorts);
            p.Shoes = Row("Shoes", 632, PlayerSpec.Cloth, p.Shoes);
            int Style(string name, float y, string[] names, int chosen)
            {
                int step = ui.Stepper(new Rect(x, y, 540, 56), name, names[chosen], 0.3f, 26);
                if (step != 0) unsaved = true;
                return Wrap(chosen, step, names.Length);
            }
            p.TopStyle = Style("Top", 786, Wardrobe.Tops, p.TopStyle);
            p.BottomStyle = Style("Bottoms", 848, Wardrobe.Bottoms, p.BottomStyle);
            p.SockStyle = Style("Socks", 910, Wardrobe.Socks, p.SockStyle);
            if (ui.Button(new Rect(x, 980, 265, 60), p.Lefty ? "Shoots left" : "Shoots right", false, 26)) { p.Lefty = !p.Lefty; unsaved = true; }
            if (ui.Button(new Rect(x + 275, 980, 265, 60), p.Headband ? "Headband on" : "Headband off", false, 26)) { p.Headband = !p.Headband; unsaved = true; }
        }
    }
}
