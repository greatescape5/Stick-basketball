using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DH.Sim
{
    public enum BodyType { Male, Female }

    /// <summary>A player someone made: archetype, body and where the attribute points went. Turned into a Build for a game.</summary>
    public sealed class PlayerSpec
    {
        public const int Attributes = 16, StartBelow = 12, CapAbove = 4;
        /// <summary>Points a new player can spend. Each level adds more.</summary>
        public const int StartPoints = 120;

        public static readonly string[] Names =
        {
            "Layup", "Dunk", "Mid-range", "Three", "Handles", "Passing", "Perimeter D", "Interior D",
            "Steal", "Block", "Off. rebound", "Def. rebound", "Speed", "Vertical", "Strength", "Stamina"
        };
        /// <summary>The 15 tones from the art pipeline, darkest first.</summary>
        public static readonly uint[] Skins =
        {
            0x3B2219, 0x4A2C20, 0x5C3A28, 0x6E4630, 0x7F5539, 0x8F6443, 0xA0724D, 0xB07F57, 0xBE8E66, 0xC99C74, 0xD4AA84, 0xDDB794, 0xE5C3A4, 0xEDD0B6, 0xF3DCC8
        };
        public static readonly uint[] Cloth =
            { 0xF2F2EE, 0x1C1E22, 0x8A8D93, 0x8C2F39, 0x2F4A3A, 0x2C4470, 0x5B4B8A, 0xC98A2B, 0xE9E4D4, 0x6B1F2A };

        public string Name = "Player";
        public Archetype Archetype;
        public BodyType Body;
        public int HeightCm, WeightKg, WingspanCm, Shoulders = 50;
        public int Skin = 5, Top, Shorts = 1, Shoes;
        /// <summary>Clothing styles, as places in Wardrobe.Tops, Bottoms and Socks.</summary>
        public int TopStyle, BottomStyle, SockStyle;
        /// <summary>Which of the ten faces for this body. See Faces.</summary>
        public int Face;
        public bool Headband, Lefty;
        public readonly int[] Points = new int[Attributes];

        /// <summary>Experience, badge counts and win-loss records. See Progress.cs.</summary>
        public Progress Progress = new Progress();

        public int MinHeight => Body == BodyType.Male ? 175 : 165;
        public int MaxHeight => Body == BodyType.Male ? 221 : 203;
        public const int MinWeight = 60, MaxWeight = 145;
        public int MinWingspan => HeightCm - 5;
        public int MaxWingspan => HeightCm + 22;

        public static PlayerSpec New(Archetype a, BodyType body = BodyType.Male)
        {
            Build b = Build.Create(a);
            PlayerSpec s = new PlayerSpec
            {
                Name = b.Name, Archetype = a, Body = body, HeightCm = Cm(b.Height), WeightKg = (int)b.Weight, WingspanCm = Cm(b.Wingspan), Headband = b.Headband,
                TopStyle = b.TopStyle, BottomStyle = b.BottomStyle, SockStyle = b.SockStyle, Face = Faces.Usual(a, body == BodyType.Female),
                Skin = Math.Max(0, Array.IndexOf(Skins, b.Skin))
            };
            s.AutoSpend();
            s.Fix();
            return s;
        }

        /// <summary>The same person as a different archetype or body. Points are spent again; name, look, level and badges stay.</summary>
        public PlayerSpec Rebuild(Archetype a, BodyType body)
        {
            PlayerSpec s = New(a, body);
            s.Name = Name; s.Skin = Skin; s.Top = Top; s.Shorts = Shorts; s.Shoes = Shoes; s.TopStyle = TopStyle; s.BottomStyle = BottomStyle; s.SockStyle = SockStyle; s.Headband = Headband; s.Lefty = Lefty; s.Progress = Progress;
            if (body == Body) s.Face = Face;
            s.AutoSpend();
            s.Fix();
            return s;
        }

        static int Cm(float m) => (int)MathF.Round(m * 100);

        // ---------------------------------------------------------------- ratings

        static float[] Base(Archetype a)
        {
            Ratings r = Build.Create(a).R;
            return new[] { r.Layup, r.Dunk, r.Mid, r.Three, r.Handles, r.Passing, r.Perimeter, r.Interior, r.Steal, r.Block, r.OffReb, r.DefReb, r.Speed, r.Vertical, r.Strength, r.Stamina };
        }

        /// <summary>What the body gives and takes, compared with the archetype's usual build.</summary>
        public float[] BodyEffect()
        {
            Build b = Build.Create(Archetype);
            float h = (HeightCm - Cm(b.Height)) / 10f, w = (WeightKg - b.Weight) / 10f, sh = (Shoulders - 50) / 25f;
            float ws = (WingspanCm - HeightCm - (Cm(b.Wingspan) - Cm(b.Height))) / 5f;
            float[] e = new float[Attributes];
            e[2] = e[3] = -3 * ws;                               // shooting
            e[4] = -5 * h - 2 * sh;                              // handles
            e[6] = -2 * h + 1.5f * ws;                           // perimeter defense
            e[7] = 3 * h + 2 * w;                                // interior defense
            e[8] = 3 * ws;                                       // steal
            e[9] = 4 * h + 3 * ws;                               // block
            e[10] = e[11] = 5 * h;                               // rebounding
            e[12] = -5 * h - 4 * w - 2 * sh;                     // speed
            e[14] = 5 * w + 4 * sh;                              // strength
            e[15] = -4 * w;                                      // stamina
            return e;
        }

        public int Cap(int i) => Limit(Base(Archetype)[i] + CapAbove + BodyEffect()[i]);
        public int Start(int i) => Limit(Base(Archetype)[i] - StartBelow + BodyEffect()[i]);
        public int Rating(int i) => Math.Min(Cap(i), Start(i) + Points[i]);
        static int Limit(float v) => (int)M.Clamp(MathF.Round(v), 20, 99);

        public int Spent { get { int n = 0; foreach (int p in Points) n += p; return n; } }
        public int Budget => StartPoints + (Progress.Level - 1) * Progress.PointsPerLevel;
        public int Left => Budget - Spent;
        public int Overall { get { int n = 0; for (int i = 0; i < Attributes; i++) n += Rating(i); return n / Attributes; } }

        public bool Spend(int i, int by)
        {
            int next = Points[i] + by;
            if (next < 0 || by > Left || Start(i) + next > Cap(i)) return false;
            Points[i] = next;
            return true;
        }

        public void AutoSpend()
        {
            Array.Clear(Points, 0, Attributes);
            float[] b = Base(Archetype);
            // Points go to what the archetype is already best at, a few at a time.
            for (int guard = 0; Left > 0 && guard < 999; guard++)
            {
                int best = -1; float score = -1;
                for (int i = 0; i < Attributes; i++)
                {
                    if (Start(i) + Points[i] >= Cap(i)) continue;
                    float s = b[i] - Points[i] * 5f;
                    if (best < 0 || s > score) { best = i; score = s; }
                }
                if (best < 0) return;
                Points[best]++;
            }
        }

        /// <summary>Force every value into its allowed range, so an edited save file cannot make an illegal player.</summary>
        public void Fix()
        {
            Archetype = (Archetype)Clamp((int)Archetype, 0, 7);
            Body = (BodyType)Clamp((int)Body, 0, 1);
            HeightCm = Clamp(HeightCm, MinHeight, MaxHeight);
            WeightKg = Clamp(WeightKg, MinWeight, MaxWeight);
            WingspanCm = Clamp(WingspanCm, MinWingspan, MaxWingspan);
            Shoulders = Clamp(Shoulders, 0, 100);
            Skin = Clamp(Skin, 0, Skins.Length - 1);
            Top = Clamp(Top, 0, Cloth.Length - 1); Shorts = Clamp(Shorts, 0, Cloth.Length - 1); Shoes = Clamp(Shoes, 0, Cloth.Length - 1);
            TopStyle = Clamp(TopStyle, 0, Wardrobe.Tops.Length - 1); BottomStyle = Clamp(BottomStyle, 0, Wardrobe.Bottoms.Length - 1); SockStyle = Clamp(SockStyle, 0, Wardrobe.Socks.Length - 1);
            Face = Clamp(Face, 0, Faces.Count - 1);
            Name = CleanName(Name);
            for (int i = 0; i < Attributes; i++) Points[i] = Clamp(Points[i], 0, Math.Max(0, Cap(i) - Start(i)));
            for (int i = Attributes - 1; Left < 0; i = i == 0 ? Attributes - 1 : i - 1) if (Points[i] > 0) Points[i]--;
        }

        static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;

        public static string CleanName(string s)
        {
            StringBuilder o = new StringBuilder();
            foreach (char c in s ?? "") if ((char.IsLetterOrDigit(c) || c == ' ' || c == '-') && o.Length < 14) o.Append(c);
            string n = o.ToString().Trim();
            return n.Length == 0 ? "Player" : n;
        }

        public Build ToBuild()
        {
            float[] r = new float[Attributes];
            for (int i = 0; i < Attributes; i++) r[i] = Math.Min(99, Rating(i) + Progress.Boost(i));
            return new Build
            {
                Name = Name, Archetype = Archetype, Height = HeightCm / 100f, Weight = WeightKg, Wingspan = WingspanCm / 100f, Shoulders = Shoulders,
                Skin = Skins[Skin], Top = Cloth[Top], Shorts = Cloth[Shorts], Shoes = Cloth[Shoes],
                TopStyle = TopStyle, BottomStyle = BottomStyle, SockStyle = SockStyle, Face = Face, Headband = Headband, Lefty = Lefty, Female = Body == BodyType.Female,
                R = new Ratings
                {
                    Layup = r[0], Dunk = r[1], Mid = r[2], Three = r[3], Handles = r[4], Passing = r[5], Perimeter = r[6], Interior = r[7],
                    Steal = r[8], Block = r[9], OffReb = r[10], DefReb = r[11], Speed = r[12], Vertical = r[13], Strength = r[14], Stamina = r[15]
                }
            };
        }

        // ---------------------------------------------------------------- saving

        public string Encode() => string.Join(";", "3", Name, (int)Archetype, (int)Body, HeightCm, WeightKg, WingspanCm, Shoulders, Skin, Top, Shorts, Shoes, (Headband ? 1 : 0) + (Lefty ? 2 : 0), string.Join(",", Points), Progress.Encode(), TopStyle + "," + BottomStyle + "," + SockStyle + "," + Face);

        /// <summary>Null when the text is not a saved player.</summary>
        public static PlayerSpec Decode(string s)
        {
            string[] f = (s ?? "").Trim().Split(';');
            // Version 1 had no progress on the end, and version 2 had no clothing styles. The face came later still, on the end of the styles.
            if (!(f[0] == "1" && f.Length == 14) && !(f[0] == "2" && f.Length == 15) && !(f[0] == "3" && f.Length == 16)) return null;
            int[] n = new int[11];
            for (int i = 0; i < n.Length; i++)
                if (!int.TryParse(f[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return null;
            PlayerSpec p = new PlayerSpec
            {
                Name = f[1], Archetype = (Archetype)n[0], Body = (BodyType)n[1], HeightCm = n[2], WeightKg = n[3], WingspanCm = n[4], Shoulders = n[5],
                Skin = n[6], Top = n[7], Shorts = n[8], Shoes = n[9], Headband = (n[10] & 1) == 1, Lefty = (n[10] & 2) == 2
            };
            string[] pts = f[13].Split(',');
            for (int i = 0; i < Attributes && i < pts.Length; i++) int.TryParse(pts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out p.Points[i]);
            if (f.Length >= 15) p.Progress = Progress.Decode(f[14]);
            Build usual = Build.Create((Archetype)Clamp(n[0], 0, 7));
            int[] style = { usual.TopStyle, usual.BottomStyle, usual.SockStyle, Faces.Usual(usual.Archetype, n[1] == 1) };
            string[] worn = f.Length == 16 ? f[15].Split(',') : new string[0];
            for (int i = 0; i < style.Length && i < worn.Length; i++) if (int.TryParse(worn[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int w)) style[i] = w;
            p.TopStyle = style[0]; p.BottomStyle = style[1]; p.SockStyle = style[2]; p.Face = style[3];
            p.Fix();
            return p;
        }
    }

    /// <summary>The five player slots on an account.</summary>
    public sealed class Roster
    {
        public const int Size = 5;
        public readonly PlayerSpec[] Slots = new PlayerSpec[Size];
        public int Main;

        public static Roster Default()
        {
            Roster r = new Roster();
            r.Slots[0] = PlayerSpec.New(Archetype.Slasher);
            return r;
        }

        public int Count { get { int n = 0; foreach (PlayerSpec s in Slots) if (s != null) n++; return n; } }

        /// <summary>The last player cannot be deleted, so there is always someone to play as.</summary>
        public bool Delete(int slot)
        {
            if (Slots[slot] == null || Count < 2) return false;
            Slots[slot] = null;
            while (Slots[Main] == null) Main = (Main + 1) % Size;
            return true;
        }

        public string Encode()
        {
            List<string> o = new List<string> { Main.ToString(CultureInfo.InvariantCulture) };
            foreach (PlayerSpec s in Slots) o.Add(s == null ? "-" : s.Encode());
            return string.Join("\n", o);
        }

        public static Roster Decode(string text)
        {
            string[] l = (text ?? "").Replace("\r", "").Split('\n');
            Roster r = new Roster();
            for (int i = 0; i < Size && i + 1 < l.Length; i++) r.Slots[i] = PlayerSpec.Decode(l[i + 1]);
            if (r.Count == 0) return Default();
            if (int.TryParse(l[0], out int m) && m >= 0 && m < Size) r.Main = m;
            while (r.Slots[r.Main] == null) r.Main = (r.Main + 1) % Size;
            return r;
        }
    }
}
