using System;
using System.Collections.Generic;

namespace DH.Sim
{
    /// <summary>Small bonuses for having both halves of a pair on the same team.</summary>
    [Flags]
    public enum Chemistry { None = 0, LobCity = 1, CatchAndShoot = 2, Wall = 4, Spacing = 8 }

    public static class Chem
    {
        public static readonly string[] Names = { "Better alley-oops", "Bigger shot window off a pass", "Better rim protection", "More lane space when driving" };
        static readonly Archetype[,] Pairs =
        {
            { Archetype.Playmaker, Archetype.HiFlyer }, { Archetype.Playmaker, Archetype.Sharpshooter },
            { Archetype.Lockdown, Archetype.GlassCleaner }, { Archetype.Slasher, Archetype.StretchBig }
        };

        public static Chemistry Of(IList<Archetype> team)
        {
            Chemistry c = Chemistry.None;
            for (int i = 0; i < 4; i++) if (team.Contains(Pairs[i, 0]) && team.Contains(Pairs[i, 1])) c |= (Chemistry)(1 << i);
            return c;
        }

        /// <summary>What a team gets, for the menu. Empty when it has no pair.</summary>
        public static string Describe(IList<Archetype> team)
        {
            Chemistry c = Of(team);
            List<string> o = new List<string>();
            for (int i = 0; i < 4; i++) if (((int)c & 1 << i) != 0) o.Add(Names[i]);
            return string.Join(", ", o);
        }
    }
}
