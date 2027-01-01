using System.Collections.Generic;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>
    /// Remembers where everyone was, so a play can be watched again from any angle. Keeps the last ten seconds,
    /// and a clip of each highlight. Call Add after every tick with the figures as they were drawn.
    /// </summary>
    public sealed class Reel
    {
        public const int Keep = 600, Before = 270, After = 100, MaxClips = 6;
        /// <summary>Numbers per frame: the ball, then facing, hot, the shooting grip and the joints for each player.</summary>
        public const int Head = 3, Per = 3 + J.Count * 3;

        public sealed class Clip
        {
            public string Name;
            /// <summary>Who to watch, or -1 for the ball.</summary>
            public int Star;
            public float[][] Frames;
        }

        public readonly List<Clip> Clips = new List<Clip>();
        readonly Queue<float[]> film = new Queue<float[]>();
        string name;
        int star, left = -1;

        /// <summary>What to call this moment, or null when it is not a highlight.</summary>
        public static string Highlight(SimEvent e) =>
            e.Type == Ev.Poster ? "Poster" :
            e.Type == Ev.Ankles && e.Power > 1.5f ? "Ankle breaker" :
            e.Type == Ev.Block && e.Text == "CHASE-DOWN BLOCK" ? "Chase-down block" :
            e.Type == Ev.GameOver && e.Player >= 0 ? "Game winner" : null;

        public void Add(GameSim g, IReadOnlyList<Ragdoll> dolls)
        {
            // Nothing worth keeping happens once the celebration has started.
            if (g.Phase == Phase.Over && g.PhaseTime > 2.2f) return;
            float[] f = new float[Head + Per * g.Players.Length];
            Put(f, 0, g.World(g.Ball.Pos));
            for (int i = 0; i < g.Players.Length; i++)
            {
                int k = Head + Per * i;
                f[k] = g.WorldFacing(g.Players[i]);
                f[k + 1] = g.Players[i].Hot ? 1 : 0;
                f[k + 2] = Body.Grip(g.Players[i]);
                for (int j = 0; j < J.Count; j++) Put(f, k + 3 + j * 3, g.World(dolls[i].Pos[j]));
            }
            film.Enqueue(f);
            if (film.Count > Keep) film.Dequeue();

            foreach (SimEvent e in g.Events)
            {
                string s = Highlight(e);
                if (s == null) continue;
                // Two in one play make one clip, named after the later one.
                name = s + ", " + g.Players[e.Player].Build.Name;
                star = e.Player;
                left = After;
            }
            if (left < 0 || left-- > 0) return;
            if (Clips.Count == MaxClips) Clips.RemoveAt(0);
            Clips.Add(new Clip { Name = name, Star = star, Frames = Tail(Before + After) });
        }

        /// <summary>The last few seconds, or null before anything has been recorded.</summary>
        public Clip Last() => film.Count == 0 ? null : new Clip { Name = "Last play", Star = -1, Frames = Tail(Keep) };

        float[][] Tail(int n)
        {
            float[][] all = film.ToArray();
            if (all.Length <= n) return all;
            float[][] o = new float[n][];
            System.Array.Copy(all, all.Length - n, o, 0, n);
            return o;
        }

        static void Put(float[] f, int at, Vector3 v) { f[at] = v.X; f[at + 1] = v.Y; f[at + 2] = v.Z; }
    }
}
