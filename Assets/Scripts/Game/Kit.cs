using System.Collections.Generic;
using UnityEngine;
using SV3 = System.Numerics.Vector3;

namespace DH.Game
{
    /// <summary>Meshes and materials: code-made shapes, and the modelled and painted court art in Resources/Court.</summary>
    static class Kit
    {
        static Material lit;
        static Shader flat;

        public static Vector3 U(SV3 v) => new Vector3(v.X, v.Y, v.Z);
        public static SV3 S(Vector3 v) => new SV3(v.x, v.y, v.z);
        public static Color Hex(uint c) => new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);

        /// <summary>A matte copy of the default material of whichever render pipeline is active.</summary>
        public static Material Lit(Color c, float smooth = 0.08f)
        {
            if (lit == null)
            {
                GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lit = new Material(g.GetComponent<MeshRenderer>().sharedMaterial);
                Object.Destroy(g);
            }
            Material m = new Material(lit) { color = c };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        public static Material Flat(Color c, Texture tex = null, bool twoSided = false)
        {
            if (flat == null) flat = Resources.Load<Shader>("DHFlat");
            Material m = new Material(flat) { color = c };
            if (tex != null) m.mainTexture = tex;
            if (c.a < 1 || tex != null && twoSided) { m.SetFloat("_ZWrite", 0); m.renderQueue = 3000; }
            if (twoSided) m.SetFloat("_Cull", 0);
            return m;
        }

        static Texture2D Art(string name) => Resources.Load<Texture2D>("Court/" + name);

        /// <summary>A textured court material. The names are the pictures in Resources/Court.</summary>
        public static Material Surf(string tex, Color c, float smooth = 0.1f, float bump = 1, float glow = 0)
        {
            Material m = new Material(Resources.Load<Shader>("DHSurface")) { color = c };
            m.SetFloat("_Smooth", smooth);
            m.SetFloat("_Glow", glow);
            if (tex == null) return m;
            m.mainTexture = Art(tex);
            Texture2D n = Art(tex + "_N");
            if (n != null) { m.SetTexture("_Bump", n); m.SetFloat("_BumpScale", bump); }
            return m;
        }

        /// <summary>Ground that tiles over the world, with optional paint on top and joints every few metres.</summary>
        public static Material Ground(string tex, Color c, float metres, float gain = 1, Texture paint = null, float joint = 0)
        {
            Material m = new Material(Resources.Load<Shader>("DHFloor")) { color = c };
            if (paint != null) m.mainTexture = paint;
            m.SetTexture("_Ground", Art(tex)); m.SetTexture("_Bump", Art(tex + "_N"));
            m.SetFloat("_Tile", metres); m.SetFloat("_Gain", gain); m.SetFloat("_Joint", joint);
            return m;
        }

        /// <summary>Leaves, grass and wire, which share a look: a picture with holes in it.</summary>
        public static Material Cutout(string shader, string tex, Color c) => new Material(Resources.Load<Shader>(shader)) { color = c, mainTexture = Art(tex) };

        /// <summary>A modelled prop from Resources/Court. paint gives the material for each material name in the model.</summary>
        public static Transform Prop(string name, Transform parent, Vector3 at, System.Func<string, Material> paint, float turn = 0, float size = 1, bool shadow = true)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at; t.localRotation = Quaternion.Euler(0, turn, 0); t.localScale = Vector3.one * size;
            GameObject model = Resources.Load<GameObject>("Court/" + name);
            if (model == null) { Debug.LogError("Missing court model " + name + ". Run git lfs pull."); return t; }
            Object.Instantiate(model, t, false);
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
            {
                Material[] m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++) m[i] = paint(m[i] == null ? "" : m[i].name);
                r.sharedMaterials = m;
                r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return t;
        }

        public static GameObject Make(string name, Mesh mesh, Material mat, Transform parent, Vector3 at = default, bool shadow = true)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return g;
        }

        public static GameObject Box(string name, Material mat, Transform parent, Vector3 at, Vector3 size, bool shadow = true)
        {
            GameObject g = Make(name, BoxMesh, mat, parent, at, shadow);
            g.transform.localScale = size;
            return g;
        }

        static Mesh box;
        static Mesh BoxMesh
        {
            get
            {
                if (box != null) return box;
                List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
                List<Vector2> uv = new List<Vector2>();
                List<int> t = new List<int>();
                Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                foreach (Vector3 d in dirs)
                {
                    Vector3 up = Mathf.Abs(d.y) > 0.5f ? Vector3.forward : Vector3.up, side = Vector3.Cross(up, d);
                    int b = v.Count;
                    for (int i = 0; i < 4; i++)
                    {
                        float x = i % 2 - 0.5f, y = i / 2 - 0.5f;
                        v.Add(d * 0.5f + side * x + up * y); n.Add(d); uv.Add(new Vector2(x + 0.5f, y + 0.5f));
                    }
                    t.AddRange(new[] { b, b + 1, b + 2, b + 2, b + 1, b + 3 });
                }
                return box = Build(v, n, uv, t, false);
            }
        }

        /// <summary>Spin a profile of (radius, height) points around Y. Grow pushes the surface out for outlines.</summary>
        public static Mesh Lathe(Vector2[] profile, int seg, Vector3 scale, float grow = 0, bool insideOut = false)
        {
            List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> t = new List<int>();
            int rows = profile.Length;
            for (int r = 0; r < rows; r++)
            {
                Vector2 a = profile[Mathf.Max(0, r - 1)], b = profile[Mathf.Min(rows - 1, r + 1)], d = b - a;
                Vector2 nn = new Vector2(d.y, -d.x).normalized;
                for (int s = 0; s <= seg; s++)
                {
                    float ang = s * Mathf.PI * 2 / seg;
                    Vector3 o = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                    Vector3 norm = Vector3.Scale(o * nn.x + Vector3.up * nn.y, new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z)).normalized;
                    v.Add(Vector3.Scale(o * profile[r].x + Vector3.up * profile[r].y, scale) + norm * grow);
                    n.Add(norm);
                    uv.Add(new Vector2(s / (float)seg, r / (float)(rows - 1)));
                    if (r == rows - 1 || s == seg) continue;
                    int i = r * (seg + 1) + s, j = i + seg + 1;
                    t.AddRange(new[] { i, j, i + 1, i + 1, j, j + 1 });
                }
            }
            return Build(v, n, uv, t, insideOut);
        }

        public static Mesh Ball(float radius, Vector3 scale, float grow = 0, bool insideOut = false)
        {
            Vector2[] p = new Vector2[13];
            for (int i = 0; i < p.Length; i++)
            {
                float a = Mathf.PI * i / (p.Length - 1);
                p[i] = new Vector2(Mathf.Sin(a) * radius, -Mathf.Cos(a) * radius);
            }
            return Lathe(p, 18, scale, grow, insideOut);
        }

        /// <summary>A tube one metre long, centred, thick at the bottom end r0 and at the top end r1.</summary>
        public static Mesh Tube(float r0, float r1, float grow = 0, bool insideOut = false) =>
            Lathe(new[] { new Vector2(r0 + grow, -0.5f), new Vector2(r1 + grow, 0.5f) }, 14, Vector3.one, 0, insideOut);

        public static Mesh Ring(float radius, float tube, int seg = 40)
        {
            Vector2[] p = new Vector2[9];
            for (int i = 0; i < p.Length; i++)
            {
                float a = i * Mathf.PI * 2 / 8;
                p[i] = new Vector2(radius + Mathf.Cos(a) * tube, Mathf.Sin(a) * tube);
            }
            return Lathe(p, seg, Vector3.one);
        }

        static Mesh Build(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, bool insideOut)
        {
            // Wind every triangle to agree with its normals, or against them for outlines.
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                bool outward = Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) >= 0;
                if (outward == insideOut) { int k = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = k; }
            }
            Mesh m = new Mesh();
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }
}
