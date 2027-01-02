using System.Collections.Generic;
using DH.Sim;
using UnityEngine;
using SV2 = System.Numerics.Vector2;
using SV3 = System.Numerics.Vector3;

namespace DH.Game
{
    /// <summary>
    /// The top, bottoms and socks on one player. Each is fitted to the build once, follows the body's own bones, and swings a little
    /// with Sim/Cloth.cs. The shapes and textures are in Resources/Clothes and come from Tools/Clothes.
    /// </summary>
    sealed class Outfit
    {
        static readonly Dictionary<string, Garment> files = new Dictionary<string, Garment>();
        static readonly int[] swing = { Shader.PropertyToID("_Swing0"), Shader.PropertyToID("_Swing1"), Shader.PropertyToID("_Swing2"), Shader.PropertyToID("_Swing3") };
        static readonly int[] topAreas = { Cloth.Body, Cloth.SleeveL, Cloth.SleeveR }, bottomAreas = { Cloth.ThighL, Cloth.ThighR, Cloth.ShinL, Cloth.ShinR };

        readonly Cloth cloth;
        readonly List<Object> made = new List<Object>();
        readonly Material top, bottom;
        readonly float topFlow, bottomFlow;

        /// <summary>body is the model standing at rest at the origin, before it is scaled. The weights are for the same builds as its shapes.</summary>
        public Outfit(Build b, Transform body, Dictionary<string, Transform> bones, Material skin, float slim, float buff, float stocky, Cloth cloth)
        {
            this.cloth = cloth;
            topFlow = Wardrobe.TopFlow(b.TopStyle); bottomFlow = Wardrobe.BottomFlow(b.BottomStyle);
            string[] worn = { Wardrobe.Tops[b.TopStyle], Wardrobe.Bottoms[b.BottomStyle], Wardrobe.Socks[b.SockStyle] };
            uint ink = 0x23262B, white = 0xF2F2EE;
            uint Against(uint c, uint want) => Mathf.Abs(Light(c) - Light(want)) > 0.25f ? want : Light(c) > 0.5f ? ink : white;
            uint[] cloths = { b.Top, b.Shorts, white }, trims = { Against(b.Top, b.Shorts), Against(b.Shorts, b.Top), Against(white, b.Top) };
            byte[] cover = new byte[Garment.CoverSize * Garment.CoverSize / 8];
            Garment shirt = File(worn[0]);
            float hem = shirt?.Hem(b.Female) ?? 0;
            for (int i = 0; i < worn.Length; i++)
            {
                Garment g = File(worn[i]);
                if (g == null) continue;
                Material m = new Material(Resources.Load<Shader>("DHCloth")) { color = Kit.Hex(cloths[i]), mainTexture = Resources.Load<Texture2D>("Clothes/" + Wardrobe.File(worn[i]) + "_Map") };
                m.SetColor("_Trim", Kit.Hex(trims[i]));
                made.Add(m);
                if (i == 0) top = m; else if (i == 1) bottom = m;
                Put(worn[i], g, m, body, bones, b.Female, slim, buff, stocky, hem);
                byte[] c = g.Cover[b.Female ? 1 : 0];
                for (int k = 0; k < c.Length; k++) cover[k] |= c[k];
            }
            if (shirt == null) return;
            skin.SetTexture("_Cover", Mask(cover));
            // Men have nothing on under an open shirt. Women keep the fitted top, in a colour that goes with it.
            if (!b.Female) skin.SetFloat("_Bare", 1); else skin.SetColor("_Top", Kit.Hex(trims[0]));
        }

        static float Light(uint c) => Kit.Hex(c).grayscale;

        static Garment File(string name)
        {
            if (files.TryGetValue(name, out Garment g)) return g;
            TextAsset t = Resources.Load<TextAsset>("Clothes/" + Wardrobe.File(name));
            try { g = t == null ? null : new Garment(t.bytes); }
            catch (System.Exception e) when (e is System.IO.IOException || e is System.IO.InvalidDataException) { g = null; }
            if (g == null) Debug.LogError("Missing clothing file " + name + ". Run git lfs pull.");
            return files[name] = g;
        }

        void Put(string name, Garment g, Material m, Transform body, Dictionary<string, Transform> bones, bool female, float slim, float buff, float stocky, float hem)
        {
            g.Fit(female, slim, buff, stocky, hem, out SV3[] p, out SV3[] n, out int[] tri);
            int k = female ? 1 : 0;
            Vector3[] at = new Vector3[g.Count], normal = new Vector3[g.Count];
            Vector2[] uv = new Vector2[g.Count];
            Color32[] zone = new Color32[g.Count];
            BoneWeight[] w = new BoneWeight[g.Count];
            for (int i = 0; i < g.Count; i++)
            {
                int q = i * 4;
                SV2 u = g.Uv[i];
                at[i] = Kit.U(p[i]); normal[i] = Kit.U(n[i]); uv[i] = new Vector2(u.X, u.Y);
                zone[i] = new Color32(g.Zones[q], g.Zones[q + 1], g.Zones[q + 2], g.Zones[q + 3]);
                byte[] bo = g.BoneOf[k], we = g.WeightOf[k];
                w[i] = new BoneWeight
                {
                    boneIndex0 = bo[q], boneIndex1 = bo[q + 1], boneIndex2 = bo[q + 2], boneIndex3 = bo[q + 3],
                    weight0 = we[q] / 255f, weight1 = we[q + 1] / 255f, weight2 = we[q + 2] / 255f, weight3 = we[q + 3] / 255f
                };
            }
            GameObject o = new GameObject(name);
            o.transform.SetParent(body, false);
            Transform[] on = new Transform[g.Bones.Length];
            Matrix4x4[] bind = new Matrix4x4[on.Length];
            for (int i = 0; i < on.Length; i++)
            {
                // Only the small joints could ever be missing, and nothing hangs from those.
                if (!bones.TryGetValue(g.Bones[i], out on[i])) on[i] = bones["Hips"];
                bind[i] = on[i].worldToLocalMatrix * o.transform.localToWorldMatrix;
            }
            Mesh mesh = new Mesh { name = name, vertices = at, normals = normal, uv = uv, colors32 = zone, triangles = tri, boneWeights = w, bindposes = bind };
            made.Add(mesh);
            SkinnedMeshRenderer r = o.AddComponent<SkinnedMeshRenderer>();
            r.bones = on; r.sharedMesh = mesh; r.sharedMaterial = m;
            Transform hips = bones["Hips"];
            r.rootBone = hips;
            // Big enough for any pose, so Unity does not have to work it out each frame.
            r.localBounds = new Bounds(Vector3.zero, Vector3.one * (3.4f / Mathf.Max(1e-4f, hips.lossyScale.x)));
        }

        Texture2D Mask(byte[] bits)
        {
            int n = Garment.CoverSize;
            byte[] px = new byte[n * n];
            for (int i = 0; i < px.Length; i++) px[i] = (bits[i >> 3] >> (i & 7) & 1) == 1 ? (byte)255 : (byte)0;
            Texture2D t = new Texture2D(n, n, TextureFormat.R8, false, true) { name = "Cover", wrapMode = TextureWrapMode.Clamp };
            t.LoadRawTextureData(px);
            t.Apply(false, true);
            made.Add(t);
            return t;
        }

        /// <summary>Call once per rendered frame, after the bones are placed.</summary>
        public void Move(Rig rig, float dt)
        {
            cloth.Move(rig, dt);
            for (int i = 0; i < topAreas.Length && top != null; i++) top.SetVector(swing[i], Kit.U(cloth.Swing[topAreas[i]]) * topFlow);
            for (int i = 0; i < bottomAreas.Length && bottom != null; i++) bottom.SetVector(swing[i], Kit.U(cloth.Swing[bottomAreas[i]]) * bottomFlow);
        }

        public void Dispose() { foreach (Object o in made) Object.Destroy(o); }
    }
}
