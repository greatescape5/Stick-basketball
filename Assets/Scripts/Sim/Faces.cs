using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>The faces a player can have: ten for men and ten for women, in the order that saved players use.</summary>
    public static class Faces
    {
        public const int Count = 10;
        /// <summary>The place in PlayerSpec.Skins closest to each face's picture, men first.</summary>
        static readonly int[] skins = { 4, 6, 3, 9, 8, 9, 3, 7, 6, 6, 5, 7, 3, 10, 8, 9, 7, 7, 8, 7 };
        /// <summary>What each archetype has until someone picks.</summary>
        static readonly int[] men = { 0, 3, 1, 2, 8, 6, 7, 9 }, women = { 0, 3, 1, 2, 8, 7, 6, 9 };

        public static int Usual(Archetype a, bool female) => (female ? women : men)[(int)a];
        public static int Skin(int face, bool female) => skins[face + (female ? Count : 0)];
        /// <summary>File name in Resources/Faces.</summary>
        public static string File(int face, bool female) => "Face_" + (face + 1 + (female ? Count : 0)).ToString("00");
    }

    /// <summary>
    /// How each face bends the plain head, from Resources/Faces/Heads_M and Heads_F, made by Tools/Faces/build_faces.py. It lists every point
    /// of the head's three detail levels. Unity reorders a model's points, so they are found again by where they are.
    /// Positions are the body model's at rest, in metres, facing +Z.
    /// </summary>
    public sealed class Heads
    {
        const float Unit = 1e-5f, Cell = 0.004f;
        readonly Vector3[] at;
        readonly short[][] move;
        readonly sbyte[][] turn;
        readonly Dictionary<(int, int, int), List<int>> grid = new Dictionary<(int, int, int), List<int>>();

        public int Points => at.Length;
        /// <summary>Everything lower than this stays as it is.</summary>
        public readonly float Lowest = float.MaxValue;
        public Vector3 At(int i) => at[i];

        public Heads(byte[] file)
        {
            if (file == null || file.Length < 8 || file[0] != 'D' || file[1] != 'H' || file[2] != 'F' || file[3] != '1') throw new InvalidDataException("not a faces file");
            using BinaryReader r = new BinaryReader(new DeflateStream(new MemoryStream(file, 4, file.Length - 4), CompressionMode.Decompress));
            int n = r.ReadInt32(), faces = r.ReadInt32();
            Vector3 middle = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            short[] p = Shorts(r, n * 3);
            at = new Vector3[n]; move = new short[faces][]; turn = new sbyte[faces][];
            for (int i = 0; i < n; i++)
            {
                at[i] = middle + new Vector3(p[i], p[n + i], p[2 * n + i]) * Unit;
                Lowest = MathF.Min(Lowest, at[i].Y);
                (int, int, int) c = Key(at[i]);
                if (!grid.TryGetValue(c, out List<int> l)) grid[c] = l = new List<int>(4);
                l.Add(i);
            }
            for (int f = 0; f < faces; f++) { move[f] = Shorts(r, n * 3); turn[f] = new sbyte[n * 3]; Buffer.BlockCopy(Bytes(r, n * 3), 0, turn[f], 0, n * 3); }
        }

        static byte[] Bytes(BinaryReader r, int n)
        {
            byte[] b = r.ReadBytes(n);
            if (b.Length != n) throw new EndOfStreamException("the faces file is cut short");
            return b;
        }

        static short[] Shorts(BinaryReader r, int n) { short[] o = new short[n]; Buffer.BlockCopy(Bytes(r, n * 2), 0, o, 0, n * 2); return o; }
        static (int, int, int) Key(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

        /// <summary>The head point at p, or -1 when there is none within half a millimetre.</summary>
        public int Find(Vector3 p)
        {
            int best = -1; float near = 0.0005f * 0.0005f;
            const float e = 0.0005f;
            (int x0, int y0, int z0) = Key(p - new Vector3(e)); (int x1, int y1, int z1) = Key(p + new Vector3(e));
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++)
                if (grid.TryGetValue((x, y, z), out List<int> l))
                    foreach (int i in l) { float d = Vector3.DistanceSquared(at[i], p); if (d < near) { near = d; best = i; } }
            return best;
        }

        public Vector3 Move(int face, int i) { short[] m = move[face]; int n = at.Length; return new Vector3(m[i], m[n + i], m[2 * n + i]) * Unit; }
        /// <summary>Add this to the plain head's normal.</summary>
        public Vector3 Turn(int face, int i) { sbyte[] t = turn[face]; int n = at.Length; return new Vector3(t[i], t[n + i], t[2 * n + i]) / 63f; }

        /// <summary>How something worn on the head, such as a headband, has to move at p: what the skin around it does.</summary>
        public Vector3 Around(int face, Vector3 p)
        {
            Vector3 sum = Vector3.Zero; float all = 0, reach = 0.03f * 0.03f;
            for (int i = 0; i < at.Length; i++)
            {
                float d = Vector3.DistanceSquared(at[i], p);
                if (d > reach) continue;
                float w = (1 - d / reach) / (d + 1e-5f);
                sum += Move(face, i) * w; all += w;
            }
            return all > 0 ? sum / all : sum;
        }
    }
}
