using System;
using System.Collections.Generic;

namespace DH.Sim
{
    /// <summary>Fills a game with CPU players around the person's own.</summary>
    public static class Lineup
    {
        static readonly string[] Others = { "Ace", "Bo", "Dre", "Fitz", "Jet", "Mack", "Nico", "Pops", "Quin", "Tone" };

        /// <summary>Chosen teammates first, then archetypes nobody has yet. Two players never share a name.</summary>
        public static void Fill(GameConfig c, Build you, IList<Archetype> mates, int size)
        {
            Rng r = new Rng(c.Seed + 77);
            HashSet<string> names = new HashSet<string>();
            Build[][] teams = { new Build[size], new Build[size] };
            HashSet<int> all = new HashSet<int>();
            for (int t = 0; t < 2; t++)
            {
                HashSet<int> mine = new HashSet<int>();
                for (int i = 0; i < size; i++)
                {
                    if (t == 0 && i == 0) { teams[0][0] = you; mine.Add((int)you.Archetype); all.Add((int)you.Archetype); names.Add(you.Name); continue; }
                    int a = t == 0 && i <= mates.Count ? (int)mates[i - 1] : Pick(r, mine, all);
                    mine.Add(a); all.Add(a);
                    Build b = Build.Create((Archetype)a);
                    for (int n = (int)r.Range(0, Others.Length - 0.01f); !names.Add(b.Name); n++) b.Name = Others[n % Others.Length];
                    // Nor do two players of the same archetype share a face.
                    if (b.Name != Build.Create(b.Archetype).Name) b.Face = (b.Face + 4) % Faces.Count;
                    teams[t][i] = b;
                }
            }
            c.Home = teams[0]; c.Away = teams[1];
        }

        static int Pick(Rng r, HashSet<int> mine, HashSet<int> all)
        {
            List<int> best = new List<int>(), ok = new List<int>();
            for (int a = 0; a < 8; a++) { if (!mine.Contains(a)) ok.Add(a); if (!mine.Contains(a) && !all.Contains(a)) best.Add(a); }
            if (best.Count == 0) best = ok;
            return best[(int)r.Range(0, best.Count - 0.01f)];
        }
    }
}
