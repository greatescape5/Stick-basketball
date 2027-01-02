using System;
using System.IO;
using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>The animation builder: pick a move, pick one of its poses, drag the sliders and watch it change.</summary>
    public sealed partial class Match
    {
        static readonly float[] LabSpeeds = { 1, 0.5f, 0.2f, 0.08f };
        static readonly string[] LabSpeedNames = { "Full", "Half", "Slow", "Very slow" };

        MoveBook moves = MoveBook.Default;
        MoveLab lab;
        Figure labDoll;
        float labAt;
        int labSpeed, labTab;
        bool labRolling, labSure;
        string labNote = "";

        static string MovesFile => Path.Combine(Application.persistentDataPath, "moves.txt");

        void LoadMoves()
        {
            try { if (File.Exists(MovesFile)) moves = MoveBook.Decode(File.ReadAllText(MovesFile)); }
            catch (Exception e) { Debug.LogWarning("Could not read the moves: " + e.Message); }
        }

        void OpenLab()
        {
            Build me = roster.Slots[roster.Main].ToBuild();
            lab = new MoveLab(moves, me);
            labDoll = new Figure(new Player { Build = me }, transform) { Plain = true };
            labAt = 0; labSpeed = 1; labTab = 0; labRolling = true; labSure = false; labNote = "";
            camYaw = Front; camPitch = 0.16f; camFar = 4.6f;
            players.gameObject.SetActive(false);
            Show(Screen_.Lab);
        }

        /// <summary>Leaving with changes that are not saved takes a second press.</summary>
        void CloseLab()
        {
            if (lab.Changed && !labSure) { labSure = true; labNote = "Not saved yet. Press again to leave without saving."; return; }
            labDoll.Dispose();
            labDoll = null; lab = null;
            NewGame(false);
            Show(Screen_.Menu);
        }

        void SaveMoves()
        {
            moves = lab.Keep();
            labSure = false;
            try { File.WriteAllText(MovesFile, moves.Encode()); labNote = "Saved. Every game uses it from now on."; }
            catch (Exception e) { labNote = "Could not save: " + e.Message; }
        }

        void PlayLab(float dt)
        {
            int last = lab.Film.Length - 1;
            if (labRolling) { labAt += dt * 60 * LabSpeeds[labSpeed]; if (labAt >= last) labAt = Mathf.Max(0, lab.From - 25); }
            labAt = Mathf.Clamp(labAt, 0, last - 0.01f);
            int i = (int)labAt;
            float t = labAt - i;
            float[] a = lab.Film[i], b = lab.Film[i + 1];
            labDoll.Show(a, b, Reel.Head, t);
            ball.position = Vector3.Lerp(new Vector3(a[0], a[1], a[2]), new Vector3(b[0], b[1], b[2]), t);
            Vector2 turned = Controls.Look(ui.Over);
            camYaw += turned.x; camPitch = Mathf.Clamp(camPitch + turned.y, 0.02f, 1.5f);
            camFar = Mathf.Clamp(camFar * Mathf.Exp(Controls.Zoom(dt, ui.Over)), 1.2f, 12);
            Vector3 hips = labDoll.HipsAt;
            starAt = new Vector3(hips.x, Mathf.Max(0.95f, hips.y + 0.1f), hips.z);
        }

        /// <summary>The player stands left of the middle, clear of the panel.</summary>
        void LabView(out Vector3 at, out Vector3 to)
        {
            Vector3 back = new Vector3(Mathf.Sin(camYaw) * Mathf.Cos(camPitch), Mathf.Sin(camPitch), -Mathf.Cos(camYaw) * Mathf.Cos(camPitch));
            Vector3 right = Vector3.Cross(Vector3.up, -new Vector3(back.x, 0, back.z)).normalized;
            to = starAt + right * camFar * 0.2f - Vector3.up * camFar * 0.06f;
            at = to + back * camFar;
            at.y = Mathf.Max(0.15f, at.y);
        }

        /// <summary>A view with the ball in plain sight: dribble moves from in front, dunks from the side.</summary>
        float Front => MoveBook.IsDunk(lab.Move) ? 1.9f : 0.55f;

        void PickPose(int i)
        {
            lab.Pick(i);
            labRolling = false;
            labAt = lab.FrameOf(lab.Pose);
        }

        void DrawLab(float w)
        {
            Rect side = new Rect(w - 640, 20, 620, 790), foot = new Rect(20, 830, w - 40, 230);
            ui.Over = side.Contains(ui.Pointer) || foot.Contains(ui.Pointer);
            ui.Fill(side, Ui.Panel);
            ui.Fill(foot, Ui.Panel);
            float x = side.x + 20, tall = lab.Build.Height;

            // The move, and what is being changed in the picked pose.
            ui.Text(new Rect(30, 20, 600, 60), "ANIMATION BUILDER", 40, Color.white);
            ui.Text(new Rect(30, 74, 900, 36), labNote != "" ? labNote : Controls.UsingPad ? "Right stick turns the view, triggers zoom" : "Drag to turn the view, scroll to zoom", 24, labNote != "" ? Ui.Accent : Ui.Dim);
            int step = ui.Stepper(new Rect(x, 36, 580, 62), "Move", lab.Clip.Name, 0.2f, 30);
            if (step != 0)
            {
                bool dunk = MoveBook.IsDunk(lab.Move);
                lab.Open(lab.Move + step);
                if (dunk != MoveBook.IsDunk(lab.Move)) camYaw = Front;
                labAt = 0; labRolling = true; labNote = "";
            }
            for (int i = 0; i < Ch.Groups.Length; i++)
                if (ui.Button(new Rect(x + i * 147, 110, 139, 54), Ch.Groups[i], i == labTab, 26)) labTab = i;
            ui.Text(new Rect(x, 172, 580, 40), "Pose " + (lab.Pose + 1) + " of " + lab.Clip.Keys.Count, 26, Color.white);
            float y = 214;
            foreach (int c in Ch.In[labTab])
            {
                float v = lab.Key.V[c];
                float now = ui.Slider(new Rect(x, y, 580, 56), Ch.Names[c], Ch.Show(c, v, tall), v, Ch.Min[c], Ch.Max[c], Ch.Step[c], 0.46f);
                if (now != v) { lab.Set(c, now); labRolling = false; labAt = lab.FrameOf(lab.Pose); labSure = false; labNote = ""; }
                y += 62;
            }
            y = 600;
            bool ends = lab.Pose == 0 || lab.Pose == lab.Clip.Keys.Count - 1;
            float at = Mathf.Round(lab.Key.At * 100);
            if (ends) ui.Text(new Rect(x + 16, y, 560, 56), lab.Pose == 0 ? "The first pose starts the move" : "The last pose ends the move", 24, Ui.Dim);
            else
            {
                float to = ui.Slider(new Rect(x, y, 580, 56), "When in the move", at + "%", at, 0, 100, 1, 0.46f);
                if (to != at) { lab.Retime(to / 100); labRolling = false; labAt = lab.FrameOf(lab.Pose); }
            }
            if (!MoveBook.IsDunk(lab.Move))
            {
                float s = lab.Clip.Time, d = lab.Clip.Burst;
                float s2 = ui.Slider(new Rect(x, y + 62, 580, 56), "Length of the move", s.ToString("0.00") + " s", s, 0.2f, 1.2f, 0.02f, 0.46f);
                if (s2 != s) lab.Length(s2);
                float d2 = ui.Slider(new Rect(x, y + 124, 580, 56), "Fake lasts until", Mathf.Round(d * 100) + "%", d, 0, 0.8f, 0.02f, 0.46f);
                if (d2 != d) lab.Drive(d2);
            }
            else ui.Text(new Rect(x + 16, y + 62, 560, 56), "Dunks take as long as the jump needs. They always end at the rim.", 24, Ui.Dim);

            // The timeline: every pose sits where it happens.
            float left = foot.x + 20, wide = foot.width - 40;
            int last = lab.Film.Length - 1;
            float was = Mathf.Round(labAt), go = ui.Slider(new Rect(left, 846, wide, 50), "Time", lab.When(was) * 100 < 1 ? "0%" : Mathf.RoundToInt(lab.When(was) * 100) + "%", was, 0, last, 1, 0.06f);
            if (go != was) { labAt = go; labRolling = false; }
            float bar = left + wide * 0.06f, span = wide * 0.94f - 124;
            // Two rows, one pose up and the next one down, so close ones stay wide enough to read.
            float half = 21;
            for (int i = 2; i < lab.Clip.Keys.Count; i++) half = Mathf.Min(half, span * (lab.FrameOf(i) - lab.FrameOf(i - 2)) / last * 0.5f - 1);
            half = Mathf.Max(half, 12);
            for (int i = 0; i < lab.Clip.Keys.Count; i++)
            {
                float mid = bar + span * lab.FrameOf(i) / last;
                if (ui.Button(new Rect(mid - half, i % 2 == 0 ? 899 : 931, half * 2, 30), (i + 1).ToString(), i == lab.Pose, 22)) { PickPose(i); break; }
            }
            float b = left, each = (wide - 7 * 12) / 8;
            Rect Next() { Rect r = new Rect(b, 966, each, 78); b += each + 12; return r; }
            if (ui.Button(Next(), labRolling ? "PAUSE" : "PLAY", true, 28)) labRolling = !labRolling;
            labSpeed = Wrap(labSpeed, ui.Stepper(Next(), "", LabSpeedNames[labSpeed], 0.02f, 24), LabSpeeds.Length);
            if (ui.Button(Next(), "Add pose", false, 24, "At the time above"))
            {
                bool ok = lab.Add(lab.When(labAt));
                labNote = ok ? "" : "Move the time to a spot inside the move with no pose near it.";
                if (ok) PickPose(lab.Pose);
            }
            if (ui.Button(Next(), "Remove pose", false, 24, ends ? "First and last stay" : "Pose " + (lab.Pose + 1))) { lab.Remove(); labNote = ""; labAt = lab.FrameOf(lab.Pose); }
            if (ui.Button(Next(), "Undo", false, 24, lab.CanUndo ? "Last change" : "Nothing to undo")) { lab.Undo(); labNote = ""; labSure = false; }
            if (ui.Button(Next(), "Start over", false, 24, "This move only")) { lab.Reset(); labNote = "Back to the original. Undo brings yours back."; }
            if (ui.Button(Next(), "SAVE", lab.Changed, 28)) SaveMoves();
            else if (ui.Button(Next(), labSure ? "Leave anyway" : "Done", false, 26)) CloseLab();
        }
    }
}
