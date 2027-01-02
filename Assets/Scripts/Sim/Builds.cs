namespace DH.Sim
{
    public enum Archetype { Playmaker, Sharpshooter, Slasher, HiFlyer, Lockdown, GlassCleaner, StretchBig, TwoWay }

    /// <summary>Attributes from the build doc, 0 to 99.</summary>
    public struct Ratings
    {
        public float Layup, Dunk, Mid, Three, Handles, Passing, Perimeter, Interior, Steal, Block, OffReb, DefReb, Speed, Vertical, Strength, Stamina;

        public float Overall =>
            (Layup + Dunk + Mid + Three + Handles + Passing + Perimeter + Interior + Steal + Block + OffReb + DefReb + Speed + Vertical + Strength + Stamina) / 16f;
    }

    public sealed class Build
    {
        public string Name;
        public Archetype Archetype;
        public float Height, Weight, Wingspan, Shoulders = 50;
        public Ratings R;
        public uint Skin, Top, Shorts, Shoes;
        /// <summary>Clothing styles, as places in Wardrobe.Tops, Bottoms and Socks.</summary>
        public int TopStyle, BottomStyle, SockStyle;
        /// <summary>Which of the ten faces for this body. See Faces.</summary>
        public int Face;
        public bool Headband, Female, Lefty;

        public static readonly string[] Labels =
            { "Playmaker", "Sharpshooter", "Slasher", "Hi-Flyer", "Lockdown", "Glass Cleaner", "Stretch Big", "Two-Way" };

        /// <summary>What each archetype wears until someone picks: top, bottom, socks.</summary>
        static readonly int[][] outfit =
            { new[] { 5, 0, 1 }, new[] { 0, 0, 2 }, new[] { 3, 1, 1 }, new[] { 5, 0, 3 }, new[] { 1, 2, 1 }, new[] { 4, 1, 1 }, new[] { 7, 0, 2 }, new[] { 8, 1, 1 } };

        public string Label => Labels[(int)Archetype];

        public static Build Create(Archetype a)
        {
            switch (a)
            {
                case Archetype.Playmaker:
                    return Make(a, "Dex", 1.90f, 84, 2.00f, 0x6E4630, 0xF2F2EE, 0x23262B, 0xE8E8E8, true,
                        86, 48, 80, 78, 92, 93, 78, 48, 80, 38, 38, 54, 90, 70, 56, 88);
                case Archetype.Sharpshooter:
                    return Make(a, "Cole", 1.93f, 88, 1.98f, 0xDDB794, 0x2F4A3A, 0x1C1E22, 0xFFFFFF, false,
                        66, 48, 91, 94, 74, 70, 60, 40, 52, 34, 32, 46, 76, 62, 46, 78);
                case Archetype.Slasher:
                    return Make(a, "Rico", 1.93f, 90, 2.02f, 0x8F6443, 0x8C2F39, 0x202226, 0x202226, true,
                        92, 84, 70, 55, 84, 68, 68, 46, 60, 42, 44, 50, 88, 82, 62, 84);
                case Archetype.HiFlyer:
                    return Make(a, "Sky", 1.98f, 92, 2.09f, 0x4A2C20, 0xE9E4D4, 0x6B1F2A, 0xF4F4F4, false,
                        84, 96, 64, 52, 70, 58, 65, 48, 58, 64, 60, 62, 88, 96, 56, 82);
                case Archetype.Lockdown:
                    return Make(a, "Trey", 1.96f, 95, 2.10f, 0x5C3A28, 0x3B3F46, 0x101214, 0xD8D8D8, true,
                        64, 60, 58, 54, 66, 60, 94, 72, 92, 66, 46, 60, 84, 76, 70, 90);
                case Archetype.GlassCleaner:
                    return Make(a, "Moose", 2.08f, 116, 2.19f, 0x3B2219, 0x5B4B8A, 0x17181B, 0x17181B, false,
                        66, 80, 42, 28, 38, 46, 48, 90, 40, 90, 93, 95, 58, 76, 93, 74);
                case Archetype.StretchBig:
                    return Make(a, "Lars", 2.10f, 110, 2.17f, 0xEDD0B6, 0x2C4470, 0x2A2D33, 0xFFFFFF, false,
                        70, 62, 74, 75, 44, 58, 42, 66, 38, 64, 60, 72, 56, 60, 82, 72);
                default:
                    return Make(a, "Jay", 1.98f, 98, 2.06f, 0xA0724D, 0x2B2D31, 0x8A8D93, 0xECECEC, true,
                        74, 72, 73, 71, 72, 70, 76, 68, 70, 62, 58, 68, 78, 74, 70, 82);
            }
        }

        static Build Make(Archetype a, string name, float h, float w, float ws, uint skin, uint top, uint shorts, uint shoes, bool band,
            float layup, float dunk, float mid, float three, float handles, float passing, float per, float inter,
            float steal, float block, float oreb, float dreb, float speed, float vert, float str, float stam) => new Build
            {
                Archetype = a, Name = name, Height = h, Weight = w, Wingspan = ws, Skin = skin, Top = top, Shorts = shorts, Shoes = shoes, Headband = band,
                TopStyle = outfit[(int)a][0], BottomStyle = outfit[(int)a][1], SockStyle = outfit[(int)a][2], Face = Faces.Usual(a, false),
                R = new Ratings
                {
                    Layup = layup, Dunk = dunk, Mid = mid, Three = three, Handles = handles, Passing = passing, Perimeter = per, Interior = inter,
                    Steal = steal, Block = block, OffReb = oreb, DefReb = dreb, Speed = speed, Vertical = vert, Strength = str, Stamina = stam
                }
            };
    }
}
