using System;
using System.IO;
using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>Photo mode filters, drawn over what the camera sees.</summary>
    sealed class Grade : MonoBehaviour
    {
        public static readonly string[] Names = { "None", "Black and white", "Warm", "Vivid", "Cold" };
        static readonly float[] Sat = { 1, 0, 0.8f, 1.5f, 0.75f }, Con = { 1, 1.15f, 1, 1.15f, 1.1f };
        static readonly Color[] Tint = { Color.white, Color.white, new Color(1.1f, 1, 0.82f), Color.white, new Color(0.85f, 0.97f, 1.12f) };
        public int Pick;
        Material mat;

        void OnRenderImage(RenderTexture from, RenderTexture to)
        {
            if (mat == null) { Shader s = Resources.Load<Shader>("DHGrade"); if (s != null) mat = new Material(s); }
            if (Pick == 0 || mat == null) { Graphics.Blit(from, to); return; }
            mat.SetFloat("_Sat", Sat[Pick]); mat.SetFloat("_Con", Con[Pick]); mat.SetColor("_Tint", Tint[Pick]);
            Graphics.Blit(from, to, mat);
        }

        void OnDestroy() { if (mat != null) Destroy(mat); }
    }

    /// <summary>Watching a play again, with a free camera, filters and pictures.</summary>
    public sealed partial class Match
    {
        static readonly float[] Speeds = { 1, 0.5f, 0.2f };
        static readonly string[] SpeedNames = { "Full", "Half", "Slow motion" };

        Reel reel = new Reel();
        readonly System.Collections.Generic.List<Ragdoll> dolls = new System.Collections.Generic.List<Ragdoll>();
        Reel.Clip clip;
        Grade grade;
        Screen_ replayFrom;
        float clipAt, camYaw, camPitch, camFar;
        Vector3 camPush, starAt;
        int speed, snapping;
        bool rolling, bare;
        string photoNote = "";

        void OpenReplay(Reel.Clip c)
        {
            if (c == null || c.Frames.Length < 2) return;
            clip = c;
            replayFrom = screen;
            clipAt = 0; speed = c.Star < 0 ? 0 : 1; rolling = true; bare = false; photoNote = "";
            camYaw = 2.4f; camPitch = 0.42f; camFar = 7.5f; camPush = Vector3.zero;
            if (grade == null) grade = cam.gameObject.AddComponent<Grade>();
            grade.enabled = true; grade.Pick = 0;
            Show(Screen_.Replay);
        }

        void CloseReplay()
        {
            clip = null;
            grade.enabled = false;
            foreach (Figure f in figures) f.Restore(g);
            Show(replayFrom);
        }

        /// <summary>Put the figures and ball where they were, and move the free camera.</summary>
        void PlayReplay(float dt)
        {
            int last = clip.Frames.Length - 1;
            if (rolling) { clipAt += dt * 60 * Speeds[speed]; if (clipAt >= last) clipAt = 0; }
            int i = Mathf.Min(last - 1, (int)clipAt);
            float t = clipAt - i;
            float[] a = clip.Frames[i], b = clip.Frames[i + 1];
            for (int p = 0; p < figures.Count; p++) figures[p].Show(a, b, Reel.Head + Reel.Per * p, t);
            Vector3 At(float[] f) => new Vector3(f[0], f[1], f[2]);
            ball.position = Vector3.Lerp(At(a), At(b), t);

            Vector2 turn = Controls.Look(ui.Over), push = Controls.Push();
            camYaw += turn.x; camPitch = Mathf.Clamp(camPitch + turn.y, 0.04f, 1.5f);
            camFar = Mathf.Clamp(camFar * Mathf.Exp(Controls.Zoom(dt)), 1.5f, 18);
            Vector3 back = new Vector3(Mathf.Sin(camYaw), 0, -Mathf.Cos(camYaw)), right = new Vector3(-back.z, 0, back.x);
            camPush = Vector3.ClampMagnitude(camPush + (right * push.x - back * push.y) * dt * 5, 14);
            Vector3 star = clip.Star < 0 ? new Vector3(ball.position.x, 1.4f, ball.position.z) : figures[clip.Star].HipsAt + Vector3.up * 0.3f;
            star.y = Mathf.Max(1.2f, star.y);
            starAt = star + camPush;
            if (Controls.HidePressed) bare = !bare;
            if (snapping > 0) snapping--;
        }

        void ReplayView(out Vector3 at, out Vector3 to)
        {
            to = starAt;
            at = to + new Vector3(Mathf.Sin(camYaw) * Mathf.Cos(camPitch), Mathf.Sin(camPitch), -Mathf.Cos(camYaw) * Mathf.Cos(camPitch)) * camFar;
            at.y = Mathf.Max(0.15f, at.y);
        }

        void DrawReplay(float w)
        {
            ui.Over = false;
            if (bare || snapping > 0) return;
            float x = w / 2 - 720;
            Rect box = new Rect(x, 820, 1440, 236);
            ui.Fill(box, Ui.Panel);
            ui.Over = box.Contains(ui.Pointer);
            ui.Text(new Rect(x + 24, 828, 700, 44), clip.Name, 32, Color.white);
            ui.Text(new Rect(x + 560, 828, 856, 44), photoNote != "" ? photoNote : Controls.UsingPad ? "Right stick turns, triggers zoom, Y hides this" : "Drag to turn, scroll to zoom, WASD moves the camera, H hides this", 23, Ui.Dim, TextAnchor.MiddleRight);
            int last = clip.Frames.Length - 1;
            float was = Mathf.Round(clipAt), now = ui.Slider(new Rect(x + 24, 878, 1392, 56), "Position", (was / 60).ToString("0.0") + " s", was, 0, last, 1, 0.1f);
            if (now != was) { clipAt = Mathf.Min(now, last - 0.01f); rolling = false; }
            if (ui.Button(new Rect(x + 24, 948, 200, 88), rolling ? "PAUSE" : "PLAY", true)) rolling = !rolling;
            speed = Wrap(speed, ui.Stepper(new Rect(x + 236, 948, 380, 88), "Speed", SpeedNames[speed], 0.28f, 25), Speeds.Length);
            grade.Pick = Wrap(grade.Pick, ui.Stepper(new Rect(x + 628, 948, 420, 88), "Filter", Grade.Names[grade.Pick], 0.26f, 25), Grade.Names.Length);
            if (ui.Button(new Rect(x + 1060, 948, 190, 88), "Save picture", false, 26)) SavePicture();
            else if (ui.Button(new Rect(x + 1262, 948, 154, 88), "Done")) CloseReplay();
        }

        /// <summary>The panel stays away for a few frames, because the picture is taken at the end of this one or the next.</summary>
        void SavePicture()
        {
            string folder = Path.Combine(Application.persistentDataPath, "Pictures"), file = Path.Combine(folder, "street-ball-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            try { Directory.CreateDirectory(folder); }
            catch (Exception e) { photoNote = "Could not save the picture: " + e.Message; return; }
            snapping = 4;
            StartCoroutine(Snap(file));
            photoNote = "Saved to " + folder;
        }

        System.Collections.IEnumerator Snap(string file)
        {
            yield return null;
            ScreenCapture.CaptureScreenshot(file);
        }
    }
}
