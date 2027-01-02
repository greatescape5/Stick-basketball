using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>The Cage: a fenced park court at night. The models and textures are made by Tools/Court and placed here at real sizes.</summary>
    sealed class CageCourt
    {
        Transform root;
        readonly Transform net, far, farNet, side;
        GameObject front;
        readonly Transform near;
        bool kickFar;
        readonly TextMesh board;
        readonly Material steel, ink;
        float kick;

        public CageCourt(Transform parent)
        {
            root = new GameObject("The Cage").transform;
            root.SetParent(parent, false);
            steel = Kit.Surf("Metal", Kit.Hex(0x3A4145), 0.35f);
            Lights();

            Kit.Box("Grass", Kit.Ground("Grass", Kit.Hex(0xC4C8B0), 2.5f), root, new Vector3(0, -0.08f, 0), new Vector3(220, 0.1f, 220), false);
            Material path = Kit.Ground("Concrete", Kit.Hex(0x8C8C88), 2.5f, 1, null, 1.5f);
            Kit.Box("Path", path, root, new Vector3(0, -0.07f, -12.6f), new Vector3(90, 0.1f, 2.4f), false);
            Kit.Box("Path", path, root, new Vector3(-19.4f, -0.071f, 20), new Vector3(2.4f, 0.1f, 90), false);
            int from = root.childCount;
            Kit.Box("Slab", Kit.Ground("Concrete", Kit.Hex(0x8A8E8E), 2.5f, 1, null, 2.9f), root, new Vector3(0, -0.06f, 5.2f), new Vector3(17.4f, 0.1f, 17), false);
            // The asphalt averages middle grey, so it is brightened back up to leave the paint its own colour.
            Material paint = Kit.Ground("Asphalt", Color.white, 2.5f, 4.4f, Floor());
            paint.SetFloat("_Smooth", 0.16f);
            Kit.Box("Court", paint, root, new Vector3(0, -0.05f, (Court.BaselineZ + Court.HalfLineZ) / 2), new Vector3(15, 0.1f, 14), false);

            // Hoop
            Prop("Hoop", Vector3.zero);
            rim = Kit.Make("Rim", Kit.Ring(Court.RimR, 0.014f), Kit.Surf(null, Kit.Hex(0xE2561F), 0.45f), root, new Vector3(0, Court.RimY, 0)).transform;
            net = Net();
            int to = root.childCount;

            Fence();
            Park();
            int sign = root.childCount;
            Prop("Scoreboard", new Vector3(4.9f, 4.9f, -2.96f));
            Kit.Box("Screen", Kit.Flat(Kit.Hex(0x0B0D0E)), root, new Vector3(4.9f, 4.9f, -2.94f), new Vector3(3.1f, 1.12f, 0.01f), false);
            GameObject text = new GameObject("Score");
            text.transform.SetParent(root, false);
            text.transform.localPosition = new Vector3(4.9f, 4.9f, -2.9f);
            text.transform.localRotation = Quaternion.Euler(0, 180, 0);
            board = text.AddComponent<TextMesh>();
            board.anchor = TextAnchor.MiddleCenter;
            board.fontSize = 96; board.characterSize = 0.085f; board.fontStyle = FontStyle.Bold;
            // Unity's own text material draws over everything, so the score would show through players and the backboard.
            MeshRenderer lit = text.GetComponent<MeshRenderer>();
            if (board.font == null) board.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            lit.sharedMaterial = ink = new Material(Resources.Load<Shader>("DHText"));
            int signEnd = root.childCount;
            Score(0, 0);

            // The other half, shown only for full-court games: this end turned half way round, and the left side carried on.
            far = new GameObject("Far end").transform;
            far.SetParent(root, false);
            for (int i = from; i < to; i++) Copy(root.GetChild(i));
            foreach (Transform t in ends) Copy(t);
            farNet = far.Find("Net");
            farRim = far.Find("Rim");
            // The first two at each end are the slab and the painted court, which always stay.
            for (int i = 2; i < far.childCount; i++) (i < to - from ? hoop1 : end1).Add(far.GetChild(i).gameObject);
            for (int i = from + 2; i < to; i++) hoop0.Add(root.GetChild(i).gameObject);
            foreach (Transform t in ends) end0.Add(t.gameObject);
            for (int i = sign; i < signEnd; i++) end0.Add(root.GetChild(i).gameObject);
            far.localRotation = Quaternion.Euler(0, 180, 0);
            far.localPosition = new Vector3(0, 0, Court.Length);
            side = new GameObject("Far side").transform;
            Transform keep = root;
            side.SetParent(root, false);
            root = side;
            Side();
            root = keep;
            // The street behind the camera at half court. The far end takes its place in full-court games.
            near = new GameObject("Near end").transform;
            near.SetParent(root, false);
            root = near;
            System.Random r = new System.Random(14);
            foreach (Vector3 t in new[] { new Vector3(-9, 1.1f, 21.5f), new Vector3(-3.5f, 1, 23), new Vector3(3, 1.2f, 22), new Vector3(9, 1, 23.5f), new Vector3(15, 1.1f, 21.5f) }) Tree(r, t);
            Block("BlockD", new Vector2(-14, 35), 0xB48A6A, 180); Block("BlockA", new Vector2(0, 36), 0x94543F, 180); Block("BlockB", new Vector2(14, 35), 0xA87860, 180);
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

        bool full;
        readonly System.Collections.Generic.List<GameObject> hoop0 = new System.Collections.Generic.List<GameObject>(), hoop1 = new System.Collections.Generic.List<GameObject>(), end0 = new System.Collections.Generic.List<GameObject>(), end1 = new System.Collections.Generic.List<GameObject>();

        /// <summary>Takes away whatever stands between a camera here and the play: the half-court fence, or the basket at the near end of a full court.</summary>
        public void Clear(float x, float z)
        {
            // A hoop is only in the way from right behind it, and the fence from outside it.
            bool behind = Mathf.Abs(x) < 4.5f;
            Show(front, !full && z < Court.FenceFrontZ);
            foreach (GameObject o in hoop0) Show(o, !full || !behind || z > 1);
            foreach (GameObject o in end0) Show(o, !full || z > Court.FenceBackZ + 0.3f);
            foreach (GameObject o in hoop1) Show(o, !behind || z < Court.Length - 1);
            foreach (GameObject o in end1) Show(o, z < Court.Length - Court.FenceBackZ - 0.3f);
        }

        public void ShowAll() => Clear(0, full ? Court.Length / 2 : 0);

        static void Show(GameObject o, bool on) { if (o.activeSelf != on) o.SetActive(on); }

        public void Full(bool on)
        {
            far.gameObject.SetActive(on);
            side.gameObject.SetActive(on);
            full = on;
            ShowAll();
            near.gameObject.SetActive(!on);
        }

        public void Score(int a, int b) => board.text = $"<color=#5AA0FF>{a}</color> <color=#D8F23C>:</color> <color=#FF9D42>{b}</color>";
        public void Swish(float power, bool farEnd) { kick = Mathf.Max(kick, power); kickFar = farEnd; }

        /// <summary>Hands on the iron pull it down. It springs back and shivers for a moment.</summary>
        public void Yank(float force, bool farEnd) { sagV += force; kickFar = farEnd; }

        public void Draw(float dt)
        {
            for (float left = Mathf.Min(dt, 0.1f); left > 0; left -= 0.005f)
            {
                float step = Mathf.Min(left, 0.005f);
                sagV += (-900 * sag - 9 * sagV) * step;
                sag += sagV * step;
            }
            Hinge(rim, net, kickFar ? 0 : sag);
            Hinge(farRim, farNet, kickFar ? sag : 0);
            kick *= Mathf.Exp(-dt * 6);
            // Unity can swap the letters' texture for a bigger one as menus use more of them.
            ink.mainTexture = board.font.material.mainTexture;
            Stretch(net, kickFar ? 0 : kick);
            Stretch(farNet, kickFar ? kick : 0);
        }

        float sag, sagV;
        Transform rim, farRim;

        /// <summary>Tips the ring and the net about where they meet the board.</summary>
        static void Hinge(Transform ring, Transform mesh, float degrees)
        {
            Quaternion q = Quaternion.Euler(degrees, 0, 0);
            Vector3 hinge = new Vector3(0, Court.RimY, Court.BoardZ), at = hinge + q * new Vector3(0, 0, -Court.BoardZ);
            ring.localRotation = q; ring.localPosition = at;
            mesh.localRotation = q; mesh.localPosition = at;
        }

        static void Stretch(Transform t, float k) => t.localScale = new Vector3(1 - k * 0.12f, 1 + k * 0.14f, 1 - k * 0.12f);

        void Lights()
        {
            Material sky = new Material(Resources.Load<Shader>("DHSky"));
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Kit.Hex(0x74859E);
            RenderSettings.ambientEquatorColor = Kit.Hex(0x67666A);
            RenderSettings.ambientGroundColor = Kit.Hex(0x45423C);
            RenderSettings.reflectionIntensity = 0.5f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Kit.Hex(0x6B6268);
            RenderSettings.fogStartDistance = 28;
            RenderSettings.fogEndDistance = 120;
            QualitySettings.shadowDistance = 42;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.antiAliasing = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            // Reuse the scene's own sun if there is one, so the court is not lit twice.
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.enabled = false;
            Light("Floodlight", new Vector3(9, 16, 14), Kit.Hex(0xFFECCB), 1.05f, LightShadows.Soft);
            Light("Street glow", new Vector3(-10, 9, -6), Kit.Hex(0xFFC98A), 0.4f, LightShadows.None);
            DynamicGI.UpdateEnvironment();
        }

        void Light(string name, Vector3 from, Color c, float power, LightShadows shadows)
        {
            Light l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0, 5) - from);
            l.type = LightType.Directional; l.color = c; l.intensity = power; l.shadows = shadows;
            l.shadowBias = 0.03f; l.shadowNormalBias = 0.2f;
        }

        Transform Pole(Material m, Vector3 at, float r, float h)
        {
            Transform t = Kit.Make("Pole", Kit.Tube(r, r), m, root, at).transform;
            t.localScale = new Vector3(1, h, 1);
            return t;
        }

        void Fence()
        {
            float midZ = (Court.FenceBackZ + Court.FenceFrontZ) / 2, len = Court.FenceFrontZ - Court.FenceBackZ, w = Court.FenceX * 2;
            ends.Add(Wire(new Vector3(0, 2, Court.FenceBackZ), new Vector3(w, 4, 0.005f), w, 0.85f));
            Wire(new Vector3(-Court.FenceX, 2, midZ), new Vector3(0.005f, 4, len), len, 0.85f);
            // The two sides nearest the camera are almost clear so they never hide the play.
            Wire(new Vector3(Court.FenceX, 2, midZ), new Vector3(0.005f, 4, len), len, 0.035f);
            front = Wire(new Vector3(0, 2, Court.FenceFrontZ), new Vector3(w, 4, 0.005f), w, 0.035f).gameObject;
            for (float x = -Court.FenceX; x < Court.FenceX + 0.1f; x += 4.2f) ends.Add(Pole(steel, new Vector3(x, 2, Court.FenceBackZ), 0.04f, 4));
            for (float z = Court.FenceBackZ; z < Court.FenceFrontZ + 0.1f; z += 4.1f) Pole(steel, new Vector3(-Court.FenceX, 2, z), 0.04f, 4);
            ends.Add(Kit.Box("Rail", steel, root, new Vector3(0, 4, Court.FenceBackZ), new Vector3(w, 0.06f, 0.06f)).transform);
            Kit.Box("Rail", steel, root, new Vector3(-Court.FenceX, 4, midZ), new Vector3(0.06f, 0.06f, len));
        }

        void Side()
        {
            float z0 = Court.FenceFrontZ, z1 = Court.Length - Court.FenceBackZ, mid = (z0 + z1) / 2, len = z1 - z0;
            Wire(new Vector3(-Court.FenceX, 2, mid), new Vector3(0.005f, 4, len), len, 0.85f);
            Wire(new Vector3(Court.FenceX, 2, mid), new Vector3(0.005f, 4, len), len, 0.035f);
            Kit.Box("Rail", steel, root, new Vector3(-Court.FenceX, 4, mid), new Vector3(0.06f, 0.06f, len));
            for (float z = 17.5f; z < z1; z += 4.1f) Pole(steel, new Vector3(-Court.FenceX, 2, z), 0.04f, 4);
            System.Random r = new System.Random(12);
            foreach (Vector3 t in new[] { new Vector3(-12, 1.15f, 19), new Vector3(-13, 0.95f, 24), new Vector3(-12, 1.1f, 30), new Vector3(-5, 1, 31.5f), new Vector3(2, 1.15f, 32), new Vector3(8, 1, 31.5f) }) Tree(r, t);
            Block("BlockB", new Vector2(-28, 30), 0xA87860, 90); Block("BlockA", new Vector2(-27, 44), 0x94543F, 90);
            Block("BlockD", new Vector2(-12, 45), 0xB48A6A, 180); Block("BlockC", new Vector2(2, 46), 0xA8604C, 180);
            Bench(18); Bench(22.4f);
        }

        Transform Wire(Vector3 at, Vector3 size, float len, float alpha)
        {
            Material m = Kit.Cutout("DHWire", "Wire", new Color(1, 1, 1, alpha));
            m.mainTextureScale = new Vector2(len * 6, 24);
            return Kit.Box("Wire", m, root, at, size, false).transform;
        }

        void Park()
        {
            System.Random r = new System.Random(11);
            foreach (Vector3 t in new[] { new Vector3(-12, 1.1f, -5), new Vector3(-7, 0.95f, -7), new Vector3(-1.5f, 1.15f, -8), new Vector3(5, 1, -7.2f), new Vector3(10.5f, 1.2f, -6), new Vector3(-13, 1, 1.5f), new Vector3(-12.4f, 1.2f, 8), new Vector3(-13, 1, 14) }) Tree(r, t);
            Prop("Weeds", Vector3.zero, 0, 1, false);
            Block("BlockA", new Vector2(-15, -19), 0xA8604C, 0); Block("BlockB", new Vector2(-1, -22), 0xB48A6A, 0); Block("BlockC", new Vector2(13, -20), 0x94543F, 0);
            Block("BlockD", new Vector2(-27, 0), 0x9C6C56, 90); Block("BlockC", new Vector2(-28, 15), 0xA87860, 90);
            // The rest of the city, fading into the haze.
            Block("BlockD", new Vector2(-32, -24), 0x8F6A58, 30, 1.25f); Block("BlockB", new Vector2(-9, -42), 0x8A5A4A, 0, 1.6f); Block("BlockA", new Vector2(8, -46), 0x9A7A64, 0, 1.9f);
            Block("BlockD", new Vector2(28, -30), 0xA07260, -15, 1.1f); Block("BlockB", new Vector2(-52, 8), 0x84604F, 90, 1.7f); Block("BlockA", new Vector2(-50, 26), 0x96705C, 90, 1.6f);
            // Across the court from the benches, far enough back to stay behind every camera.
            foreach (Vector3 t in new[] { new Vector3(22.5f, 1.1f, -5), new Vector3(23.5f, 1, 1.5f), new Vector3(22.5f, 1.2f, 8), new Vector3(23.5f, 1, 14.5f), new Vector3(22.5f, 1.1f, 21), new Vector3(23.5f, 1, 28) }) Tree(r, t);
            Block("BlockC", new Vector2(31, -6), 0xA8604C, -90); Block("BlockD", new Vector2(31, 8), 0x9C6C56, -90); Block("BlockA", new Vector2(31, 22), 0xB48A6A, -90); Block("BlockB", new Vector2(31, 36), 0x94543F, -90);
            foreach (Vector3 p in new[] { new Vector3(-9.6f, -3.8f, 0), new Vector3(9.6f, -3.8f, 0), new Vector3(-9.6f, 13, 90) }) Prop("Lamp", new Vector3(p.x, 0, p.y), p.z);
            Bench(2); Bench(6.4f);
            Prop("Bin", new Vector3(-7.95f, 0, 4.2f));
        }

        readonly System.Collections.Generic.Dictionary<string, Material> made = new System.Collections.Generic.Dictionary<string, Material>();

        /// <summary>The court's shared materials, by the names used in the models. Each is made once.</summary>
        Material Paint(string name)
        {
            if (made.TryGetValue(name, out Material m)) return m;
            switch (name)
            {
                case "Steel": m = steel; break;
                case "Stone": m = Kit.Surf("Concrete", Kit.Hex(0xA79C8C)); break;
                case "Roof": m = Kit.Surf("Concrete", Kit.Hex(0x3A3C40)); break;
                case "Trim": m = Kit.Surf("Metal", Kit.Hex(0x343A40), 0.25f); break;
                case "Paint": m = Kit.Surf("Metal", Kit.Hex(0x35543F), 0.35f); break;
                case "Glass": m = Kit.Surf("Windows", Color.white, 0.7f, 0, 1.5f); break;
                case "Lamp": m = Kit.Surf(null, Kit.Hex(0xFFF4D6), 0.1f, 0, 3); break;
                case "Pad": m = Kit.Surf(null, Kit.Hex(0x24356B), 0.3f); break;
                case "Board": m = Kit.Surf(null, Kit.Hex(0xE4E2DB), 0.3f); break;
                case "Red": m = Kit.Surf(null, Kit.Hex(0xD8442B), 0.25f); break;
                case "Wood": m = Kit.Surf("Wood", Kit.Hex(0xA87848), 0.2f); break;
                case "Bark": m = Kit.Surf("Bark", Kit.Hex(0x7D6452), 0.05f); break;
                case "Shade": m = Kit.Surf(null, Kit.Hex(0x3C4A2C), 0); break;
                case "Leaf": m = Kit.Cutout("DHLeaf", "Leaves", Kit.Hex(0xB8BC90)); break;
                default: Debug.LogWarning("No court material called " + name); m = steel; break;
            }
            return made[name] = m;
        }

        Transform Prop(string name, Vector3 at, float turn = 0, float size = 1, bool shadow = true) => Kit.Prop(name, root, at, Paint, turn, size, shadow);

        Material[] leaf;

        /// <summary>At x and z, with y as the size.</summary>
        void Tree(System.Random r, Vector3 t)
        {
            if (leaf == null) leaf = new[] { Kit.Cutout("DHLeaf", "Leaves", Kit.Hex(0xB4C890)), Kit.Cutout("DHLeaf", "Leaves", Kit.Hex(0xD0CE8C)), Kit.Cutout("DHLeaf", "Leaves", Kit.Hex(0x9CB888)) };
            Material mine = leaf[r.Next(3)];
            Kit.Prop(new[] { "TreeA", "TreeB", "TreeC" }[r.Next(3)], root, new Vector3(t.x, 0, t.z), n => n == "Leaf" ? mine : Paint(n), r.Next(360), t.y);
        }

        void Bench(float z) => Prop("Bench", new Vector3(-7.95f, 0, z), 90);

        readonly System.Collections.Generic.Dictionary<uint, Material> bricks = new System.Collections.Generic.Dictionary<uint, Material>();

        void Block(string model, Vector2 at, uint brick, float turn, float size = 1)
        {
            if (!bricks.TryGetValue(brick, out Material wall)) wall = bricks[brick] = Kit.Surf("Brick", Kit.Hex(brick), 0.06f);
            Kit.Prop(model, root, new Vector3(at.x, 0, at.y), n => n == "Brick" ? wall : Paint(n), turn, size, false);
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
            Color teal = Kit.Hex(0x5C7C74), clay = Kit.Hex(0xA35C40), key = Kit.Hex(0x74392C), white = Kit.Hex(0xE6E1D3), bare = Kit.Hex(0x6E7070);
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
                    // Foot traffic rubs the paint thin under the rim and round the arc, down to the grey asphalt.
                    float wear = 0.93f + 0.14f * Mathf.PerlinNoise(x * 0.06f, y * 0.06f);
                    float busy = Mathf.Exp(-d * d / 5) * 0.5f + Mathf.Exp(-(d - Court.ArcR) * (d - Court.ArcR) * 2) * 0.22f + 0.1f;
                    float chip = Mathf.PerlinNoise(x * 0.021f + 40, y * 0.021f) * 0.5f + Mathf.PerlinNoise(x * 0.11f, y * 0.11f + 9) * 0.3f + Mathf.PerlinNoise(x * 0.43f + 5, y * 0.43f) * 0.2f;
                    float bare_ = Mathf.SmoothStep(0, 1, (chip - (1.02f - busy * 0.75f)) * 9 + 0.5f) * 0.75f;
                    px[y * w + x] = Color.Lerp(line ? white : c, bare, bare_) * wear;
                    px[y * w + x].a = 255;
                }
            t.SetPixels32(px); t.Apply();
            return t;
        }
    }
}
