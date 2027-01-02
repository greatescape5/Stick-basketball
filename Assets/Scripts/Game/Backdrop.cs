using System.Collections.Generic;
using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>
    /// What plays behind the menus: the players in the Locker shooting around, filmed by a drone in one unbroken shot. Who does what is in Sim/Warmup.cs and the
    /// camera path is in Sim/Drone.cs.
    /// </summary>
    public sealed partial class Match
    {
        Warmup warm;
        Drone drone;
        readonly List<Transform> balls = new List<Transform>();
        readonly List<Vector3> ballsWas = new List<Vector3>(), ballsNow = new List<Vector3>();
        System.Numerics.Vector3 eyeWas, eyeNow, aimWas, aimNow;
        float lean;

        /// <summary>Your main player first, then the rest of the Locker in slot order.</summary>
        void Backdrop()
        {
            demo = true;
            award = null;
            tutorial = null;
            List<Build> who = new List<Build>();
            for (int i = 0; i < Roster.Size; i++)
            {
                PlayerSpec s = roster.Slots[(roster.Main + i) % Roster.Size];
                if (s != null) who.Add(s.ToBuild());
            }
            warm = new Warmup(who, System.Environment.TickCount & 0xFFFFF);
            drone = new Drone(warm);
            Load(warm.Games[0]);
            balls.Clear(); ballsWas.Clear(); ballsNow.Clear();
            for (int i = 0; i < warm.Games.Length; i++)
            {
                GameSim own = warm.Games[i];
                if (i > 0)
                {
                    Figure f = new Figure(own.Players[0], players);
                    f.Step(own);
                    figures.Add(f);
                }
                figures[i].Plain = true;
                // The extra balls share the first one's mesh and leather, and go when the players do.
                balls.Add(i == 0 ? ball : Instantiate(ball.gameObject, players).transform);
                ballsWas.Add(Kit.U(own.Ball.Pos));
                ballsNow.Add(ballsWas[i]);
            }
            eyeWas = eyeNow = drone.At;
            aimWas = aimNow = drone.To;
            if (screen != Screen_.Settings && screen != Screen_.Menu && screen != Screen_.Welcome) Show(Screen_.Menu);
        }

        void TickWarmup()
        {
            warm.Tick();
            for (int i = 0; i < figures.Count; i++)
            {
                GameSim own = warm.Games[i];
                figures[i].Step(own);
                ballsWas[i] = ballsNow[i];
                ballsNow[i] = Kit.U(own.Ball.Pos);
                foreach (SimEvent e in own.Events) if (e.Type == Ev.Net) court.Swish(e.Power, false);
            }
            drone.Step(GameSim.Dt);
            eyeWas = eyeNow; aimWas = aimNow;
            eyeNow = drone.At; aimNow = drone.To;
        }

        void DrawWarmup(float t, float dt)
        {
            for (int i = 0; i < figures.Count; i++)
            {
                balls[i].position = Vector3.Lerp(ballsWas[i], ballsNow[i], t);
                figures[i].Draw(t, false, balls[i].position);
                Vector3 spin = Kit.U(warm.Games[i].Ball.Spin);
                if (i > 0 && Running) balls[i].Rotate(spin, spin.magnitude * Mathf.Rad2Deg * dt, Space.World);
            }
        }

        void Fly(float dt)
        {
            float t = acc / GameSim.Dt;
            cam.transform.position = Vector3.Lerp(Kit.U(eyeWas), Kit.U(eyeNow), t);
            look = Vector3.Lerp(Kit.U(aimWas), Kit.U(aimNow), t);
            cam.transform.LookAt(look);
            cam.fieldOfView = 46;
            // The main menu covers the left of the screen, so the view is centred on the middle of what is left.
            lean = Mathf.MoveTowards(lean, screen == Screen_.Menu ? 1 : 0, dt * 2);
            float right = Mathf.Tan(23 * Mathf.Deg2Rad) * Mathf.Max(0, cam.aspect - 1080f / 1920) * 0.27f;
            cam.transform.Rotate(0, -Mathf.Atan(right * Mathf.SmoothStep(0, 1, lean)) * Mathf.Rad2Deg, 0, Space.World);
            // It flies over the scoreboard and then has its back in the way. By then the scoreboard is out of the picture, so nobody sees it go.
            court.Clear(cam.transform.position.x, cam.transform.position.z, cam.transform.position.z > -2);
        }

        /// <summary>Your main player's name, while the camera is still on them.</summary>
        void DrawStar()
        {
            if (warm == null) return;
            float fade = Mathf.Clamp01(Mathf.Min(drone.Age * 2.5f, (Drone.Leave + 1.5f - drone.Age) * 1.5f)), w = ui.Width;
            if (fade <= 0) return;
            Build b = warm.At(0).Build;
            // Under their feet, which Fly puts in the middle of what the menu leaves free.
            float x = w * (0.5f + 0.5f * 0.27f * Mathf.Max(0, 1 - 1080f / 1920 / cam.aspect) * lean) - 190;
            ui.Fill(new Rect(x, 940, 380, 112), new Color(Ui.Panel.r, Ui.Panel.g, Ui.Panel.b, Ui.Panel.a * 0.8f * fade));
            ui.Text(new Rect(x + 20, 946, 340, 64), b.Name, 54, new Color(1, 1, 1, fade), TextAnchor.MiddleCenter);
            ui.Text(new Rect(x + 20, 1002, 340, 40), b.Label, 28, new Color(0.85f, 0.95f, 0.24f, fade), TextAnchor.MiddleCenter);
        }
    }
}
