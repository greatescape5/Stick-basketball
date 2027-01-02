using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;

namespace DH.Sim
{
    /// <summary>What each clothing style is called, in the order that saved players use. Only ever add to the ends.</summary>
    public static class Wardrobe
    {
        public static readonly string[] Tops = { "T-shirt", "Sleeveless t-shirt", "Tank top", "Loose tank top", "Muscle tank", "Basketball jersey", "Football jersey", "Number shirt", "Number tank" };
        public static readonly string[] Bottoms = { "Basketball shorts", "Baggy shorts", "Sweatpants", "Baggy sweatpants", "Parachute pants", "Jeans", "Baggy jeans", "Cargo pants" };
        public static readonly string[] Socks = { "No-show socks", "Crew socks", "Calf socks", "Knee-high socks" };

        /// <summary>How freely each one moves, 0 to 1. Heavy and tight clothes barely do.</summary>
        static readonly float[] topFlow = { 0.7f, 0.7f, 0.3f, 1, 1, 0.9f, 0.85f, 0.65f, 0.9f }, bottomFlow = { 0.9f, 1, 0.4f, 0.85f, 0.75f, 0.35f, 0.55f, 0.5f };
        public static float TopFlow(int i) => topFlow[i];
        public static float BottomFlow(int i) => bottomFlow[i];

        /// <summary>File name in Resources/Clothes.</summary>
        public static string File(string name) => name.Replace(' ', '_');
    }

    /// <summary>
    /// A piece of clothing from Resources/Clothes, made by Tools/Clothes/build_clothes.py. It holds the shape for every build of both
    /// bodies, so Fit can make one mesh for one player. Positions are the body model's at rest, in metres, facing +Z.
    /// </summary>
    public sealed class Garment
    {
        public const int CoverSize = 512;
        const float Unit = 1e-4f;

        public readonly string[] Bones;
        /// <summary>Four bones and four weights (out of 255) for each point.</summary>
        public readonly byte[][] BoneOf = new byte[2][], WeightOf = new byte[2][];
        public readonly Vector2[] Uv;
        /// <summary>How loosely each point hangs in each of the four swinging areas, out of 255.</summary>
        public readonly byte[] Zones;
        public readonly int Count;
        /// <summary>One bit for each texel of the body's texture that is safely out of sight under this.</summary>
        public readonly byte[][] Cover = new byte[2][];
        readonly short[][][] shape = new short[2][][];
        readonly ushort[] weld, tris;
        /// <summary>For bottoms, how far each point moves to lie against the skin when a top hangs over it.</summary>
        readonly short[][] tuck = new short[2][];
        readonly bool bottom;
        readonly float[] hem = new float[2];

        public float Hem(bool female) => hem[female ? 1 : 0];

        public Garment(byte[] file)
        {
            if (file == null || file.Length < 8 || file[0] != 'D' || file[1] != 'H' || file[2] != 'C' || file[3] != '2') throw new InvalidDataException("not a clothing file");
            using BinaryReader r = new BinaryReader(new DeflateStream(new MemoryStream(file, 4, file.Length - 4), CompressionMode.Decompress));
            bottom = r.ReadByte() == 1;
            Count = r.ReadInt32();
            int corners = r.ReadInt32();
            Bones = new string[r.ReadByte()];
            for (int i = 0; i < Bones.Length; i++) Bones[i] = r.ReadString();
            weld = Shorts(r, Count); tris = Shorts(r, corners);
            ushort[] uv = Shorts(r, Count * 2);
            Uv = new Vector2[Count];
            for (int i = 0; i < Count; i++) Uv[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]) / 65535f;
            Zones = Bytes(r, Count * 4);
            for (int k = 0; k < 2; k++)
            {
                hem[k] = r.ReadSingle();
                shape[k] = new short[4][];
                for (int s = 0; s < 4; s++) { shape[k][s] = new short[Count * 3]; Buffer.BlockCopy(Bytes(r, Count * 6), 0, shape[k][s], 0, Count * 6); }
                if (bottom) { tuck[k] = new short[Count * 3]; Buffer.BlockCopy(Bytes(r, Count * 6), 0, tuck[k], 0, Count * 6); }
                BoneOf[k] = Bytes(r, Count * 4); WeightOf[k] = Bytes(r, Count * 4);
                Cover[k] = Bytes(r, CoverSize * CoverSize / 8);
            }
        }

        static byte[] Bytes(BinaryReader r, int n)
        {
            byte[] b = r.ReadBytes(n);
            return b.Length == n ? b : throw new EndOfStreamException();
        }

        static ushort[] Shorts(BinaryReader r, int n) { ushort[] o = new ushort[n]; Buffer.BlockCopy(Bytes(r, n * 2), 0, o, 0, n * 2); return o; }

        Vector3 At(int k, int s, int i) => new Vector3(shape[k][s][i * 3], shape[k][s][i * 3 + 1], shape[k][s][i * 3 + 2]) * Unit;

        /// <summary>
        /// The mesh for one body. The weights are for the same builds as the body's own shapes, 0 to 1. topHem is how low the top hangs at
        /// rest, so that whatever is under it can be pulled in and cut away.
        /// </summary>
        public void Fit(bool female, float slim, float buff, float stocky, float topHem, out Vector3[] pos, out Vector3[] normal, out int[] tri)
        {
            int k = female ? 1 : 0;
            pos = new Vector3[Count];
            for (int i = 0; i < Count; i++) pos[i] = At(k, 0, i) + At(k, 1, i) * slim + At(k, 2, i) * buff + At(k, 3, i) * stocky;
            int n = tris.Length;
            tri = new int[n];
            for (int i = 0; i < n; i++) tri[i] = tris[i];
            normal = Normals(pos, tri);
            if (!bottom || topHem <= 0) return;

            for (int i = 0; i < Count; i++)
            {
                float y = At(k, 0, i).Y, under = M.Clamp01((y - topHem + 0.045f) / 0.05f);
                pos[i] += new Vector3(tuck[k][i * 3], tuck[k][i * 3 + 1], tuck[k][i * 3 + 2]) * (Unit * under);
            }
            int kept = 0;
            for (int i = 0; i < n; i += 3)
            {
                if (At(k, 0, tri[i]).Y > topHem + 0.1f && At(k, 0, tri[i + 1]).Y > topHem + 0.1f && At(k, 0, tri[i + 2]).Y > topHem + 0.1f) continue;
                for (int c = 0; c < 3; c++) tri[kept++] = tri[i + c];
            }
            Array.Resize(ref tri, kept);
            normal = Normals(pos, tri);
        }

        /// <summary>Smooth normals that ignore the cuts in the texture layout.</summary>
        Vector3[] Normals(Vector3[] p, int[] t)
        {
            Vector3[] sum = new Vector3[Count], o = new Vector3[Count];
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(p[t[i + 1]] - p[t[i]], p[t[i + 2]] - p[t[i]]);
                for (int c = 0; c < 3; c++) sum[weld[t[i + c]]] += n;
            }
            for (int i = 0; i < Count; i++) { float l = sum[weld[i]].Length(); o[i] = l > 1e-12f ? sum[weld[i]] / l : Vector3.UnitY; }
            return o;
        }
    }
}
