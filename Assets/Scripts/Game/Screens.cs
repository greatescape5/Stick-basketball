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
        static readonly string[] Levels = { "Rookie", "Pro", "All-Star" }, Bodies = { "Male", "Female" }, Tabs = { "Roster", "Build", "Look" };

        readonly Ui ui = new Ui();
        Roster roster;
        Screen_ settingsFrom;
        float zoom = 1, high = 1;
        bool unsaved;

        // Remapping: which control is waiting for a press
        int waiting = -1;
        bool waitingPad;

        // Locker
        Figure doll;
        string dollIs = "";
        Vector3 dollAt = new Vector3(0, 0, 6);
        float turn;
        int slot, tab;
        bool closeUp, turning, sure;
        string typing;

        static string RosterFile => Path.Combine(Application.persistentDataPath, "roster.txt");
        bool Running => screen == Screen_.Playing || demo && screen != Screen_.Locker;

        void LoadSaved()
        {
            Controls.Load();
            zoom = Mathf.Clamp(PlayerPrefs.GetFloat("zoom", 1), 0.7f, 1.4f);
            high = Mathf.Clamp(PlayerPrefs.GetFloat("high", 1), 0.6f, 1.6f);
            string text = "";
            try { if (File.Exists(RosterFile)) text = File.ReadAllText(RosterFile); }
            catch (Exception e) { Debug.LogWarning("Could not read the roster: " + e.Message); }
            roster = Roster.Decode(text);
            ui.Focus(2);
        }

        void SaveRoster()
        {
            unsaved = false;
            try { File.WriteAllText(RosterFile, roster.Encode()); }
            catch (Exception e) { Debug.LogWarning("Could not save the roster: " + e.Message); }
        }

        void Show(Screen_ s)
        {
            screen = s;
            waiting = -1;
            StopTyping();
            ui.Focus(s == Screen_.Menu ? 2 : 0);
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
            if (screen == Screen_.Locker && Controls.TabStep != 0) OpenTab((tab + Controls.TabStep + 3) % 3);
            if (Controls.Back)
            {
                if (screen == Screen_.Settings) CloseSettings();
                else if (screen == Screen_.Locker) CloseLocker();
                else if (screen == Screen_.Paused) Show(Screen_.Playing);
                else if (screen == Screen_.Over) NewGame(false);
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

        void DrawMenu()
        {
            PlayerSpec me = roster.Slots[roster.Main];
            ui.Fill(new Rect(90, 230, 620, 650), Ui.Panel);
            ui.Text(new Rect(120, 250, 560, 90), "STREET BALL 2V2", 60, Color.white);
            ui.Text(new Rect(120, 335, 560, 40), "Half court, first to 21 by 1s and 2s", 26, Ui.Dim);
            ui.Text(new Rect(136, 390, 180, 60), "Playing as", 28, Ui.Dim);
            ui.Text(new Rect(322, 390, 350, 60), me.Name + ", " + Build.Labels[(int)me.Archetype], 32, Color.white);
            mate = Wrap(mate, ui.Stepper(new Rect(120, 460, 560, 70), "Teammate", Build.Labels[mate]), 8);
            level = Wrap(level, ui.Stepper(new Rect(120, 542, 560, 70), "CPU level", Levels[level]), 3);
            if (ui.Button(new Rect(120, 630, 560, 84), "PLAY", true, 40)) { NewGame(true); return; }
            if (ui.Button(new Rect(120, 730, 274, 60), "Locker")) { OpenLocker(); return; }
            if (ui.Button(new Rect(406, 730, 274, 60), "Settings")) { OpenSettings(); return; }
            if (ui.Button(new Rect(120, 802, 560, 52), "Quit", false, 26)) Application.Quit();
            DrawControls(750, 230);
        }

        static int Wrap(int v, int step, int n) => (v + step + n) % n;

        void DrawPause(float w)
        {
            ui.Fill(new Rect(90, 230, 620, 420), Ui.Panel);
            ui.Text(new Rect(120, 250, 560, 90), "PAUSED", 60, Color.white);
            if (ui.Button(new Rect(120, 360, 560, 76), "RESUME", true, 34)) Show(Screen_.Playing);
            else if (ui.Button(new Rect(120, 450, 560, 70), "Settings")) OpenSettings();
            else if (ui.Button(new Rect(120, 534, 560, 70), "Leave game")) NewGame(false);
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
                { "Special dunk, open lane", K(Do.Sprint) + " + " + K(Do.StickDown), P(Do.Sprint) + " + RS down" },
                { "Euro step on a drive", "Double " + K(Do.Shoot), "Double " + P(Do.Shoot) },
                { "Pass, bounce, lob", K(Do.Pass) + ", " + K(Do.Bounce) + ", " + K(Do.Lob), P(Do.Pass) + ", " + P(Do.Bounce) + ", " + P(Do.Lob) },
                { "Alley-oop", "Double " + K(Do.Lob), "Double " + P(Do.Lob) },
                { "Icon pass, screen", K(Do.Icon) + ", " + K(Do.Screen), P(Do.Icon) + ", " + P(Do.Screen) },
                { "Stance, hands up", K(Do.Stance) + ", " + K(Do.StickUp), P(Do.Stance) + ", RS up" },
                { "Steal, block or rebound", K(Do.Shoot) + ", " + K(Do.Lob), P(Do.Shoot) + ", " + P(Do.Lob) },
                { "Charge, switch (hold: matchup)", K(Do.Bounce) + ", " + K(Do.Pass), P(Do.Bounce) + ", " + P(Do.Pass) },
                { "Box score, camera, pause", K(Do.Box) + ", " + K(Do.Camera) + ", " + K(Do.Pause), P(Do.Box) + ", " + P(Do.Camera) + ", " + P(Do.Pause) }
            };
            ui.Fill(new Rect(x, y, 860, 650), Ui.Panel);
            for (int i = 0; i < help.GetLength(0); i++)
                for (int j = 0; j < 3; j++)
                    ui.Text(new Rect(x + (j == 0 ? 30 : j == 1 ? 390 : 620), y + 14 + i * 38.8f, j == 0 ? 350 : 215, 38), help[i, j], 24, i == 0 || j == 0 ? Ui.Dim : Color.white);
        }

        void DrawOver(float w)
        {
            float x = w / 2 - 620;
            ui.Fill(new Rect(x, 260, 1240, 540), Ui.Panel);
            ui.Text(new Rect(x + 40, 280, 1000, 90), (g.Winner == 0 ? "YOU WIN " : "YOU LOSE ") + g.Score[0] + "-" + g.Score[1], 64, Color.white);
            DrawTable(x, 370);
            if (ui.Button(new Rect(x + 40, 700, 560, 76), "REMATCH", true, 34)) NewGame(true);
            else if (ui.Button(new Rect(x + 640, 700, 560, 76), "Main menu", false, 34)) NewGame(false);
        }

        void DrawTable(float x, float y)
        {
            ui.Fill(new Rect(x, y, 1240, 310), Ui.Panel);
            string[] head = { "PTS", "FG", "2PT", "REB", "AST", "STL", "BLK", "TO", "DNK", "+/-" };
            for (int j = 0; j < head.Length; j++) ui.Text(new Rect(x + 380 + j * 82, y + 10, 80, 40), head[j], 26, Ui.Dim, TextAnchor.MiddleRight);
            for (int i = 0; i < g.Players.Length; i++)
            {
                Player p = g.Players[i];
                Stats s = p.Stats;
                float at = y + 58 + i * 60;
                ui.Fill(new Rect(x + 24, at + 12, 6, 36), Figure.Team[p.Team]);
                ui.Text(new Rect(x + 44, at, 350, 60), p.Build.Name + ", " + p.Build.Label + (i == 0 ? " (you)" : ""), 26, Color.white);
                object[] v = { s.Pts, s.Fgm + "/" + s.Fga, s.Twom + "/" + s.Twoa, s.Reb, s.Ast, s.Stl, s.Blk, s.Tov, s.Dunks, s.PlusMinus };
                for (int j = 0; j < v.Length; j++) ui.Text(new Rect(x + 380 + j * 82, at, 80, 60), v[j].ToString(), 28, Color.white, TextAnchor.MiddleRight);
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
            if (ui.Button(new Rect(x + 40, 900, 650, 76), "DONE", true, 34)) CloseSettings();
            else if (ui.Button(new Rect(x + 710, 900, 650, 76), "Reset to defaults")) { Controls.Reset(); zoom = high = 1; }
        }

        // ------------------------------------------------------------ Locker

        void OpenLocker()
        {
            slot = roster.Main;
            tab = 0; turn = 0; closeUp = turning = false;
            players.gameObject.SetActive(false);
            ball.gameObject.SetActive(false);
            Show(Screen_.Locker);
        }

        void CloseLocker()
        {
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
            if (turning) turn += Time.deltaTime * 1.4f;
            dollPlayer.Facing = 0.35f + turn;
            doll.Pose(Time.time);
            doll.Draw(1, false);
            float tall = s.HeightCm / 100f;
            at = dollAt + (closeUp ? new Vector3(0, tall * 0.95f, 1.5f) : new Vector3(0, 1.45f, 4.2f));
            to = dollAt + (closeUp ? new Vector3(0.04f, tall * 0.88f, 0) : new Vector3(0.12f, 1.02f, 0));
        }

        Player dollPlayer;

        void DrawLocker(float w)
        {
            ui.Fill(new Rect(0, 0, w, 90), Ui.Panel);
            for (int i = 0; i < 3; i++) if (ui.Button(new Rect(30 + i * 200, 12, 190, 66), Tabs[i], i == tab, 32)) OpenTab(i);
            if (ui.Button(new Rect(w - 230, 12, 200, 66), "Done", false, 32)) { CloseLocker(); return; }

            ui.Fill(new Rect(30, 110, 420, 500), Ui.Panel);
            for (int i = 0; i < Roster.Size; i++)
            {
                PlayerSpec s = roster.Slots[i];
                Rect r = new Rect(46, 126 + i * 95, 388, 86);
                if (i == slot) ui.Fill(new Rect(r.x - 10, r.y, 6, r.height), Ui.Accent);
                string name = s == null ? "Empty slot" : s.Name + (i == roster.Main ? " (main)" : "");
                if (!ui.Button(r, name, false, 30, s == null ? "Create a player" : Build.Labels[(int)s.Archetype] + ", " + s.Overall + " overall")) continue;
                slot = i; sure = false;
                if (s != null) continue;
                roster.Slots[i] = PlayerSpec.New((Archetype)(i * 3 % 8));
                unsaved = true;
                tab = 0;
            }

            float x = w - 610;
            ui.Fill(new Rect(x, 110, 580, tab == 1 ? 950 : 760), Ui.Panel);
            PlayerSpec p = roster.Slots[slot];
            if (tab == 0) DrawRoster(p, x + 20); else if (tab == 1) DrawBuild(p, x + 20); else DrawLook(p, x + 20);

            float c = w / 2 - 330;
            if (ui.Button(new Rect(c, 980, 200, 60), "Close up", closeUp, 26)) closeUp = true;
            if (ui.Button(new Rect(c + 210, 980, 200, 60), "Full body", !closeUp, 26)) closeUp = false;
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
                PlayerSpec next = PlayerSpec.New((Archetype)Wrap((int)p.Archetype, a, 8), (BodyType)Wrap((int)p.Body, b, 2));
                next.Name = p.Name; next.Skin = p.Skin; next.Top = p.Top; next.Shorts = p.Shorts; next.Shoes = p.Shoes; next.Headband = p.Headband;
                roster.Slots[slot] = next;
                unsaved = true;
            }
            ui.Text(new Rect(x, 380, 540, 40), "Changing either starts this player's build again.", 24, Ui.Dim);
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

        void DrawLook(PlayerSpec p, float x)
        {
            int Row(string name, float y, uint[] colors, int chosen)
            {
                ui.Text(new Rect(x, y, 540, 40), name, 26, Ui.Dim);
                for (int i = 0; i < colors.Length; i++)
                    if (ui.Swatch(new Rect(x + i % 8 * 67, y + 42 + i / 8 * 62, 56, 52), Kit.Hex(colors[i]), i == chosen)) { chosen = i; unsaved = true; }
                return chosen;
            }
            p.Skin = Row("Skin tone", 120, PlayerSpec.Skins, p.Skin);
            p.Top = Row("Top", 288, PlayerSpec.Cloth, p.Top);
            p.Shorts = Row("Shorts", 456, PlayerSpec.Cloth, p.Shorts);
            p.Shoes = Row("Shoes", 624, PlayerSpec.Cloth, p.Shoes);
            if (ui.Button(new Rect(x, 796, 540, 60), p.Headband ? "Take off headband" : "Wear headband")) { p.Headband = !p.Headband; unsaved = true; }
        }
    }
}
