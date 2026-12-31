using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>The Cage: a fenced park court at night. Everything is code-made greybox at real sizes.</summary>
    sealed class CageCourt
    {
        Transform root;
        readonly Transform net, far, farNet, side;
        GameObject front;
        bool kickFar;
        readonly TextMesh board;
        float kick;

        public CageCourt(Transform parent)
        {
            root = new GameObject("The Cage").transform;
            root.SetParent(parent, false);
            Material steel = Kit.Lit(Kit.Hex(0x2D3336), 0.3f), white = Kit.Lit(Kit.Hex(0xE9E7E0));
            Lights();

            Kit.Box("Grass", Kit.Lit(Kit.Hex(0x3B4A39)), root, new Vector3(0, -0.08f, 0), new Vector3(160, 0.1f, 160), false);
            int from = root.childCount;
            Kit.Box("Slab", Kit.Lit(Kit.Hex(0x5D6163)), root, new Vector3(0, -0.06f, 5.2f), new Vector3(17.4f, 0.1f, 17), false);
            Material paint = Kit.Lit(Color.white, 0.05f);
            paint.mainTexture = Floor();
            Kit.Box("Court", paint, root, new Vector3(0, -0.05f, (Court.BaselineZ + Court.HalfLineZ) / 2), new Vector3(15, 0.1f, 14), false);

            // Hoop
            Pole(steel, new Vector3(0, 1.8f, -1.95f), 0.1f, 3.6f);
            Kit.Box("Arm", steel, root, new Vector3(0, 3.35f, -1.2f), new Vector3(0.12f, 0.12f, 1.55f));
            Kit.Box("Backboard", white, root, new Vector3(0, 3.425f, Court.BoardZ - 0.025f), new Vector3(1.8f, 1.05f, 0.05f));
            Material red = Kit.Lit(Kit.Hex(0xD8442B));
            foreach (Vector4 r in new[] { new Vector4(0.62f, 0.05f, 0, 3.1f), new Vector4(0.62f, 0.05f, 0, 3.52f), new Vector4(0.05f, 0.46f, -0.29f, 3.31f), new Vector4(0.05f, 0.46f, 0.29f, 3.31f) })
                Kit.Box("Square", red, root, new Vector3(r.z, r.w, Court.BoardZ + 0.006f), new Vector3(r.x, r.y, 0.01f), false);
            Kit.Make("Rim", Kit.Ring(Court.RimR, 0.014f), Kit.Lit(Kit.Hex(0xE2561F), 0.4f), root, new Vector3(0, Court.RimY, 0));
            Kit.Box("Bracket", red, root, new Vector3(0, 3.03f, -0.3f), new Vector3(0.1f, 0.05f, 0.16f));
            net = Net();
            int to = root.childCount;

            Fence(steel);
            Park(steel);
            Kit.Box("Scoreboard", steel, root, new Vector3(4.9f, 4.9f, -3.05f), new Vector3(3.3f, 1.3f, 0.2f));
            Kit.Box("Screen", Kit.Flat(Kit.Hex(0x0B0D0E)), root, new Vector3(4.9f, 4.9f, -2.94f), new Vector3(3.1f, 1.12f, 0.01f), false);
            GameObject text = new GameObject("Score");
            text.transform.SetParent(root, false);
            text.transform.localPosition = new Vector3(4.9f, 4.9f, -2.9f);
            text.transform.localRotation = Quaternion.Euler(0, 180, 0);
            board = text.AddComponent<TextMesh>();
            board.anchor = TextAnchor.MiddleCenter;
            board.fontSize = 96; board.characterSize = 0.085f; board.fontStyle = FontStyle.Bold;
            Score(0, 0);

            // The other half, shown only for full-court games: this end turned half way round, and the left side carried on.
            far = new GameObject("Far end").transform;
            far.SetParent(root, false);
            for (int i = from; i < to; i++) Copy(root.GetChild(i));
            foreach (Transform t in ends) Copy(t);
            farNet = far.Find("Net");
            far.localRotation = Quaternion.Euler(0, 180, 0);
            far.localPosition = new Vector3(0, 0, Court.Length);
            side = new GameObject("Far side").transform;
            Transform keep = root;
            side.SetParent(root, false);
            root = side;
            Side(steel);
            root = keep;
            Full(false);
        }

        readonly System.Collections.Generic.List<Transform> ends = new System.Collections.Generic.List<Transform>();

        void Copy(Transform t)
        {
            Transform c = Object.Instantiate(t.gameObject, far).transform;
            c.name = t.name;
            c.localPosition = t.localPosition; c.localRotation = t.localRotation; c.localScale = t.localScale;
        }

        public void Full(bool on)
        {
            far.gameObject.SetActive(on);
            side.gameObject.SetActive(on);
            front.SetActive(!on);
        }

        public void Score(int a, int b) => board.text = $"<color=#5AA0FF>{a}</color> <color=#D8F23C>:</color> <color=#FF9D42>{b}</color>";
        public void Swish(float power, bool farEnd) { kick = Mathf.Max(kick, power); kickFar = farEnd; }

        public void Draw(float dt)
        {
            kick *= Mathf.Exp(-dt * 6);
            Stretch(net, kickFar ? 0 : kick);
            Stretch(farNet, kickFar ? kick : 0);
        }

        static void Stretch(Transform t, float k) => t.localScale = new Vector3(1 - k * 0.12f, 1 + k * 0.14f, 1 - k * 0.12f);

        void Lights()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Kit.Hex(0x59677A);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Kit.Hex(0x1B2A38);
            RenderSettings.fogStartDistance = 26;
            RenderSettings.fogEndDistance = 75;
            QualitySettings.shadowDistance = 45;
            // Reuse the scene's own sun if there is one, so the court is not lit twice.
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.enabled = false;
            Light("Floodlight", new Vector3(9, 16, 14), Kit.Hex(0xFFECCB), 1.05f, LightShadows.Soft);
            Light("Street glow", new Vector3(-10, 9, -6), Kit.Hex(0xFFC98A), 0.4f, LightShadows.None);
        }

        void Light(string name, Vector3 from, Color c, float power, LightShadows shadows)
        {
            Light l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0, 5) - from);
            l.type = LightType.Directional; l.color = c; l.intensity = power; l.shadows = shadows;
        }

        Transform Pole(Material m, Vector3 at, float r, float h)
        {
            Transform t = Kit.Make("Pole", Kit.Tube(r, r), m, root, at).transform;
            t.localScale = new Vector3(1, h, 1);
            return t;
        }

        void Fence(Material steel)
        {
            Texture2D wire = new Texture2D(64, 64, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
            Color32[] px = new Color32[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    int a = (x + y + 32) % 64, b = (x - y + 96) % 64;
                    px[y * 64 + x] = new Color32(185, 194, 198, (byte)(Mathf.Min(a, 64 - a) < 2 || Mathf.Min(b, 64 - b) < 2 ? 255 : 0));
                }
            wire.SetPixels32(px); wire.Apply();
            float midZ = (Court.FenceBackZ + Court.FenceFrontZ) / 2, len = Court.FenceFrontZ - Court.FenceBackZ, w = Court.FenceX * 2;
            mesh = wire;
            ends.Add(Wire(wire, new Vector3(0, 2, Court.FenceBackZ), new Vector3(w, 4, 0.005f), w, 0.5f));
            Wire(wire, new Vector3(-Court.FenceX, 2, midZ), new Vector3(0.005f, 4, len), len, 0.5f);
            // The two sides nearest the camera are almost clear so they never hide the play.
            Wire(wire, new Vector3(Court.FenceX, 2, midZ), new Vector3(0.005f, 4, len), len, 0.035f);
            front = Wire(wire, new Vector3(0, 2, Court.FenceFrontZ), new Vector3(w, 4, 0.005f), w, 0.035f).gameObject;
            for (float x = -Court.FenceX; x < Court.FenceX + 0.1f; x += 4.2f) ends.Add(Pole(steel, new Vector3(x, 2, Court.FenceBackZ), 0.04f, 4));
            for (float z = Court.FenceBackZ; z < Court.FenceFrontZ + 0.1f; z += 4.1f) Pole(steel, new Vector3(-Court.FenceX, 2, z), 0.04f, 4);
            ends.Add(Kit.Box("Rail", steel, root, new Vector3(0, 4, Court.FenceBackZ), new Vector3(w, 0.06f, 0.06f)).transform);
            Kit.Box("Rail", steel, root, new Vector3(-Court.FenceX, 4, midZ), new Vector3(0.06f, 0.06f, len));
        }

        Texture2D mesh;

        void Side(Material steel)
        {
            float z0 = Court.FenceFrontZ, z1 = Court.Length - Court.FenceBackZ, mid = (z0 + z1) / 2, len = z1 - z0;
            Wire(mesh, new Vector3(-Court.FenceX, 2, mid), new Vector3(0.005f, 4, len), len, 0.5f);
            Wire(mesh, new Vector3(Court.FenceX, 2, mid), new Vector3(0.005f, 4, len), len, 0.035f);
            Kit.Box("Rail", steel, root, new Vector3(-Court.FenceX, 4, mid), new Vector3(0.06f, 0.06f, len));
            for (float z = 17.5f; z < z1; z += 4.1f) Pole(steel, new Vector3(-Court.FenceX, 2, z), 0.04f, 4);
            System.Random r = new System.Random(12);
            foreach (Vector3 t in new[] { new Vector3(-12, 1.15f, 19), new Vector3(-13, 0.95f, 24), new Vector3(-12, 1.1f, 30), new Vector3(-5, 1, 31.5f), new Vector3(2, 1.15f, 32), new Vector3(8, 1, 31.5f) }) Tree(r, t);
            Block(r, new Vector3(-28, 20, 30), 13, 0x75503F, 90); Block(r, new Vector3(-27, 16, 44), 13, 0x6D4438, 90);
            Block(r, new Vector3(-12, 18, 45), 12, 0x8B6A52, 0); Block(r, new Vector3(2, 15, 46), 12, 0x7A4A3B, 0);
            Bench(steel, 18); Bench(steel, 22.4f);
        }

        Transform Wire(Texture2D tex, Vector3 at, Vector3 size, float len, float alpha)
        {
            Material m = Kit.Flat(new Color(1, 1, 1, alpha), tex, true);
            m.mainTextureScale = new Vector2(len * 6, 24);
            return Kit.Box("Wire", m, root, at, size, false).transform;
        }

        void Park(Material steel)
        {
            System.Random r = new System.Random(11);
            foreach (Vector3 t in new[] { new Vector3(-12, 1.1f, -5), new Vector3(-7, 0.95f, -7), new Vector3(-1.5f, 1.15f, -8), new Vector3(5, 1, -7.2f), new Vector3(10.5f, 1.2f, -6), new Vector3(-13, 1, 1.5f), new Vector3(-12.4f, 1.2f, 8), new Vector3(-13, 1, 14) }) Tree(r, t);
            Block(r, new Vector3(-15, 17, -19), 12, 0x7A4A3B, 0); Block(r, new Vector3(-1, 22, -22), 13, 0x8B6A52, 0); Block(r, new Vector3(13, 15, -20), 12, 0x6D4438, 0);
            Block(r, new Vector3(-27, 19, 0), 13, 0x75503F, 90); Block(r, new Vector3(-28, 14, 15), 13, 0x8A6350, 90);
            Material lamp = Kit.Flat(Kit.Hex(0xFFF4D6));
            foreach (Vector2 p in new[] { new Vector2(-9.6f, -3.8f), new Vector2(9.6f, -3.8f), new Vector2(-9.6f, 13) })
            {
                Pole(steel, new Vector3(p.x, 4.2f, p.y), 0.11f, 8.4f);
                Kit.Box("Lamp head", steel, root, new Vector3(p.x, 8.4f, p.y), new Vector3(1.5f, 0.5f, 0.2f));
                Kit.Box("Lamp", lamp, root, new Vector3(p.x, 8.4f, p.y + 0.11f), new Vector3(1.35f, 0.36f, 0.04f), false);
            }
            Bench(steel, 2); Bench(steel, 6.4f);
        }

        Material[] leaf;
        Material bark, wood;

        /// <summary>At x and z, with y as the size.</summary>
        void Tree(System.Random r, Vector3 t)
        {
            if (leaf == null)
            {
                leaf = new[] { Kit.Lit(Kit.Hex(0x4C6B3C)), Kit.Lit(Kit.Hex(0x5D7A41)), Kit.Lit(Kit.Hex(0x3F5B3A)) };
                bark = Kit.Lit(Kit.Hex(0x4A382C));
            }
            float s = t.y;
            Pole(bark, new Vector3(t.x, 1.2f * s, t.z), 0.18f * s, 2.4f * s);
            Kit.Box("Leaves", leaf[r.Next(3)], root, new Vector3(t.x, 3.1f * s, t.z), new Vector3(2.4f, 2, 2.3f) * s).transform.Rotate(0, r.Next(90), 0);
            Kit.Box("Leaves", leaf[r.Next(3)], root, new Vector3(t.x + 0.3f, 4.6f * s, t.z), new Vector3(1.5f, 1.3f, 1.5f) * s).transform.Rotate(0, r.Next(90), 0);
        }

        void Bench(Material steel, float z)
        {
            if (wood == null) wood = Kit.Lit(Kit.Hex(0x8A6238));
            Kit.Box("Bench", wood, root, new Vector3(-7.95f, 0.46f, z), new Vector3(0.42f, 0.07f, 1.8f));
            foreach (float d in new[] { -0.7f, 0.7f }) Kit.Box("Leg", steel, root, new Vector3(-7.95f, 0.22f, z + d), new Vector3(0.36f, 0.44f, 0.07f));
        }

        void Block(System.Random r, Vector3 at, float width, uint brick, float turn)
        {
            Texture2D t = new Texture2D(256, 256, TextureFormat.RGBA32, true);
            Color32[] px = new Color32[256 * 256];
            Color32 wall = Kit.Hex(brick);
            for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)(wall.r * 0.6f), (byte)(wall.g * 0.6f), (byte)(wall.b * 0.6f), 255);
            uint[] lit = { 0xFFD98C, 0xFFE9B8, 0xF6B667 };
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 7; j++)
                {
                    Color32 c = Kit.Hex(r.NextDouble() < 0.42 ? lit[r.Next(3)] : 0x232C35u);
                    for (int y = 0; y < 22; y++) for (int x = 0; x < 22; x++) px[(12 + j * 35 + y) * 256 + 14 + i * 40 + x] = c;
                }
            t.SetPixels32(px); t.Apply();
            GameObject b = Kit.Box("Apartments", Kit.Flat(Color.white, t), root, new Vector3(at.x, at.y / 2, at.z), new Vector3(width, at.y, 8), false);
            b.transform.localRotation = Quaternion.Euler(0, turn, 0);
        }

        Transform Net()
        {
            // Anchored at the rim so it stretches downward.
            Vector3[] pts = new Vector3[12 * 2 * 4 * 2];
            int[] idx = new int[pts.Length];
            int n = 0;
            for (int i = 0; i < 12; i++)
                for (int d = -1; d <= 1; d += 2)
                    for (int k = 0; k < 4; k++)
                        for (int e = 0; e < 2; e++)
                        {
                            int q = k + e;
                            float a = (i + d * q * 0.5f) / 12f * Mathf.PI * 2, r = Court.RimR - q * 0.022f;
                            idx[n] = n;
                            pts[n++] = new Vector3(Mathf.Cos(a) * r, -0.01f - q * 0.1f, Mathf.Sin(a) * r);
                        }
            Mesh m = new Mesh { vertices = pts };
            m.SetIndices(idx, MeshTopology.Lines, 0);
            m.RecalculateBounds();
            return Kit.Make("Net", m, Kit.Flat(Kit.Hex(0xDFE3E6)), root, new Vector3(0, Court.RimY, 0), false).transform;
        }

        /// <summary>Court paint and lines at 1 pixel per 1.5 cm, worked out from the same numbers the rules use.</summary>
        static Texture2D Floor()
        {
            const int w = 1000, h = 934;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            Color32[] px = new Color32[w * h];
            Color teal = Kit.Hex(0x5C7C74), clay = Kit.Hex(0xA35C40), key = Kit.Hex(0x74392C), white = Kit.Hex(0xF0EBDD);
            const float half = 0.03f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float px_ = (x + 0.5f) / w * 15 - 7.5f, pz = Court.BaselineZ + (y + 0.5f) / h * 14;
                    float ax = Mathf.Abs(px_), d = Mathf.Sqrt(px_ * px_ + pz * pz);
                    bool inside = ax < Court.CornerX && (pz < 1.415f || d < Court.ArcR);
                    bool lane = ax < 2.45f && pz < 4.225f;
                    Color c = lane ? key : inside ? clay : teal;
                    bool line = ax > 7.5f - half * 2 || pz < Court.BaselineZ + half * 2 || pz > Court.HalfLineZ - half * 2
                        || Mathf.Abs(ax - Court.CornerX) < half && pz < 1.415f || Mathf.Abs(d - Court.ArcR) < half && pz >= 1.415f
                        || Mathf.Abs(ax - 2.45f) < half && pz < 4.225f || Mathf.Abs(pz - 4.225f) < half && ax < 2.45f
                        || Mathf.Abs(Mathf.Sqrt(px_ * px_ + (pz - 4.225f) * (pz - 4.225f)) - 1.8f) < half
                        || Mathf.Abs(d - 1.25f) < half && pz > 0
                        || Mathf.Abs(Mathf.Sqrt(px_ * px_ + (pz - Court.HalfLineZ) * (pz - Court.HalfLineZ)) - 1.8f) < half;
                    float wear = 0.93f + 0.14f * Mathf.PerlinNoise(x * 0.06f, y * 0.06f);
                    px[y * w + x] = (line ? white : c) * wear;
                    px[y * w + x].a = 255;
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }
    }
}
