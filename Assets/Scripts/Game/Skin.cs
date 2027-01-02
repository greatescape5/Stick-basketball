using System.Collections.Generic;
using DH.Sim;
using UnityEngine;
using SV3 = System.Numerics.Vector3;

namespace DH.Game
{
    /// <summary>
    /// The modelled body on a player: picks the build, face and colours, then puts its skeleton where the ragdoll is every frame.
    /// The fitting itself is in Sim/Rig.cs. Real animation clips can replace it later, because the skeleton uses Mixamo's names.
    /// </summary>
    sealed class Skin
    {
        readonly Transform[] bones = new Transform[B.Driven];
        readonly Quaternion[] rest = new Quaternion[B.Driven];
        readonly SV3[] joints = new SV3[J.Count];
        readonly List<Object> made = new List<Object>();
        struct Finger { public Transform T; public Quaternion Rest; public Vector3 Axis; public int Hand; }
        readonly List<Finger> fingers = new List<Finger>();
        Outfit outfit;
        Rig rig;

        /// <summary>Null when the model has not been downloaded or its skeleton is not what we expect.</summary>
        public static Skin Make(Player p, Transform parent)
        {
            string name = "DH_Body_" + (p.Build.Female ? "F" : "M");
            GameObject model = Resources.Load<GameObject>(name);
            if (model == null) { Debug.LogError("Missing player model " + name + ". Run git lfs pull."); return null; }
            GameObject body = Object.Instantiate(model, Vector3.zero, Quaternion.identity);
            Skin s = new Skin();
            if (!s.Fit(body, p)) { Object.Destroy(body); return null; }
            body.transform.SetParent(parent, true);
            return s;
        }

        public void Dispose() { foreach (Object m in made) Object.Destroy(m); outfit?.Dispose(); }

        bool Fit(GameObject body, Player p)
        {
            Build b = p.Build;
            Animator a = body.GetComponent<Animator>();
            if (a != null) Object.Destroy(a);

            Dictionary<string, Transform> by = new Dictionary<string, Transform>();
            foreach (Transform t in body.GetComponentsInChildren<Transform>()) by[t.name.Substring(t.name.LastIndexOf(':') + 1)] = t;
            SV3[] at = new SV3[B.Count];
            for (int i = 0; i < B.Count; i++)
            {
                if (!by.TryGetValue(B.Names[i], out Transform t)) { Debug.LogError("The player model has no bone called " + B.Names[i]); return false; }
                at[i] = Kit.S(t.position);
                if (i < B.Driven) { bones[i] = t; rest[i] = t.rotation; }
            }
            rig = new Rig(at, b.Female ? 1.85f : 1.98f, b);

            for (int h = 0; h < 2; h++)
                foreach (string f in new[] { "Index", "Middle", "Ring", "Pinky" })
                    for (int i = 1; i < 4; i++)
                        if (by.TryGetValue((h == 0 ? "LeftHand" : "RightHand") + f + i, out Transform t))
                            fingers.Add(new Finger { T = t, Rest = t.localRotation, Axis = Quaternion.Inverse(t.parent.rotation) * Kit.U(rig.Knuckles(h)), Hand = h });

            string kind = b.Female ? "F" : "M";
            Material skin = Own(new Material(Resources.Load<Shader>("DHBody")));
            skin.mainTexture = Resources.Load<Texture2D>("DH_Body_" + kind + "_BaseColor");
            skin.SetTexture("_Mask", Resources.Load<Texture2D>("DH_Body_" + kind + "_TintMask"));
            skin.SetTexture("_Looks", Resources.Load<Texture2D>("DH_Body_" + kind + "_Looks"));
            skin.SetColor("_Skin", Kit.Hex(b.Skin)); skin.SetColor("_Top", Kit.Hex(b.Top)); skin.SetColor("_Shorts", Kit.Hex(b.Shorts));
            Heads heads = Load(kind);
            Texture2D face = Resources.Load<Texture2D>("Faces/" + Faces.File(b.Face, b.Female)), edge = Resources.Load<Texture2D>("Faces/Edge_" + kind);
            if (heads != null && face != null && edge != null) { skin.SetTexture("_Face", face); skin.SetTexture("_Edge", edge); } else heads = null;
            // Real eyes are never as white as the texture.
            Material eyes = Own(Kit.Lit(new Color(0.86f, 0.84f, 0.82f), 0.3f));
            eyes.mainTexture = Resources.Load<Texture2D>("DH_Body_EyesMouth_BaseColor");

            Dictionary<string, float> shape = Shape(b);
            foreach (SkinnedMeshRenderer r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Material[] m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++) m[i] = m[i] != null && m[i].name.Contains("Eyes") ? eyes : skin;
                r.sharedMaterials = m;
                // The bones travel far from where the model stands, so the saved bounds are no use.
                r.updateWhenOffscreen = true;
                if (heads != null) Bend(r, heads, b.Face);
                for (int i = 0; i < r.sharedMesh.blendShapeCount; i++)
                {
                    string n = r.sharedMesh.GetBlendShapeName(i);
                    r.SetBlendShapeWeight(i, shape.TryGetValue(n.Substring(n.LastIndexOf('.') + 1), out float w) ? w : 0);
                }
            }

            Wear(kind, b, p.Team, heads);
            float Weight(string n) => shape.TryGetValue(n, out float w) ? w / 100 : 0;
            outfit = new Outfit(b, body.transform, by, skin, Weight("Build_Slim"), Weight("Build_Buff"), Weight("Build_Stocky"), new Cloth(at, rig.Scale));
            body.transform.localScale = Vector3.one * rig.Scale;
            return true;
        }

        T Own<T>(T m) where T : Object { made.Add(m); return m; }

        /// <summary>Shoes and a headband, standing in until there are real ones. They follow one bone each.</summary>
        void Wear(string kind, Build b, int team, Heads heads)
        {
            GameObject model = Resources.Load<GameObject>("DH_Extras_" + kind);
            if (model == null) return;
            Material shoe = Own(Kit.Surf(null, Kit.Hex(b.Shoes), 0.3f)), band = Own(Kit.Surf(null, Figure.Team[team], 0.1f));
            Material sole = Own(Kit.Surf(null, Kit.Hex(b.Shoes == 0xF2F2EE || b.Shoes > 0xD0D0D0 ? 0x2A2D31u : 0xE8E6E0u), 0.2f));
            GameObject all = Object.Instantiate(model, Vector3.zero, Quaternion.identity);
            foreach (MeshRenderer r in all.GetComponentsInChildren<MeshRenderer>())
            {
                bool head = r.name.StartsWith("Band");
                if (head && !b.Headband) continue;
                Material[] m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++) m[i] = m[i] == null ? shoe : m[i].name.StartsWith("Sole") ? sole : m[i].name.StartsWith("Band") ? band : shoe;
                r.sharedMaterials = m;
                if (head && heads != null) Stretch(r.GetComponent<MeshFilter>(), heads, b.Face);
                r.transform.SetParent(bones[head ? B.Head : r.name.StartsWith("ShoeL") ? B.FootL : B.FootR], true);
            }
            Object.Destroy(all);
        }

        static readonly Dictionary<string, Heads> headFiles = new Dictionary<string, Heads>();
        /// <summary>For each of the model's meshes, which head point each of its points is, or -1. The same for everyone, so worked out once.</summary>
        static readonly Dictionary<Mesh, int[]> places = new Dictionary<Mesh, int[]>();

        static Heads Load(string kind)
        {
            if (headFiles.TryGetValue(kind, out Heads h)) return h;
            TextAsset t = Resources.Load<TextAsset>("Faces/Heads_" + kind);
            try { h = t == null ? null : new Heads(t.bytes); }
            catch (System.Exception e) when (e is System.IO.IOException || e is System.IO.InvalidDataException) { h = null; }
            if (h == null) Debug.LogError("Missing faces file Heads_" + kind + ". Run git lfs pull.");
            return headFiles[kind] = h;
        }

        /// <summary>Gives this player their own copy of the body, with the head bent into their face. Call while the model stands at rest at the origin.</summary>
        void Bend(SkinnedMeshRenderer r, Heads heads, int face)
        {
            Mesh plain = r.sharedMesh;
            if (!plain.isReadable) { Debug.LogError("The player model cannot be read, so faces are off. Reimport " + plain.name + "."); return; }
            int hang = System.Array.FindIndex(r.bones, t => t != null && t.name.EndsWith("Head"));
            if (hang < 0) { Debug.LogError("No head bone on " + plain.name); return; }
            // From the mesh's own space, whatever scale and axes it was saved with, to where it stands.
            Matrix4x4 to = r.bones[hang].localToWorldMatrix * plain.bindposes[hang], back = to.inverse;
            Vector3[] at = plain.vertices, normal = plain.normals;
            if (!places.TryGetValue(plain, out int[] place))
            {
                place = places[plain] = new int[at.Length];
                int head = 0, lost = 0;
                for (int i = 0; i < at.Length; i++)
                {
                    SV3 p = Kit.S(to.MultiplyPoint3x4(at[i]));
                    place[i] = p.Y < heads.Lowest - 0.001f ? -1 : heads.Find(p);
                    if (p.Y > heads.Lowest + 0.001f) { head++; if (place[i] < 0) lost++; }
                }
                if (head == 0 || lost * 50 > head) Debug.LogError("Faces do not match " + plain.name + ": " + lost + " of " + head + " points not found. Run Tools/Faces/build_faces.py again.");
            }
            for (int i = 0; i < at.Length; i++)
            {
                if (place[i] < 0) continue;
                at[i] += back.MultiplyVector(Kit.U(heads.Move(face, place[i])));
                normal[i] = back.MultiplyVector(to.MultiplyVector(normal[i]).normalized + Kit.U(heads.Turn(face, place[i]))).normalized;
            }
            Mesh mine = Own(Object.Instantiate(plain));
            mine.vertices = at; mine.normals = normal;
            r.sharedMesh = mine;
        }

        /// <summary>Makes a headband follow the shape of the head under it.</summary>
        void Stretch(MeshFilter f, Heads heads, int face)
        {
            if (f == null || !f.sharedMesh.isReadable) return;
            Matrix4x4 to = f.transform.localToWorldMatrix, back = to.inverse;
            Vector3[] at = f.sharedMesh.vertices;
            Dictionary<Vector3, Vector3> done = new Dictionary<Vector3, Vector3>();
            for (int i = 0; i < at.Length; i++)
            {
                if (!done.TryGetValue(at[i], out Vector3 p)) p = done[at[i]] = at[i] + back.MultiplyVector(Kit.U(heads.Around(face, Kit.S(to.MultiplyPoint3x4(at[i])))));
                at[i] = p;
            }
            Mesh mine = Own(Object.Instantiate(f.sharedMesh));
            mine.vertices = at;
            f.sharedMesh = mine;
        }

        /// <summary>Weight for height picks the build.</summary>
        static Dictionary<string, float> Shape(Build b)
        {
            Dictionary<string, float> o = new Dictionary<string, float>();
            float heavy = b.Weight / (b.Height * b.Height) - (b.Female ? 1.5f : 0);
            if (heavy < 24) o["Build_Slim"] = Mathf.Clamp01((24 - heavy) / 4) * 100;
            else
            {
                float stocky = Mathf.Clamp01((heavy - 28) / 5);
                o["Build_Buff"] = Mathf.Clamp01((heavy - 24) / 3.5f) * (1 - stocky) * 100;
                o["Build_Stocky"] = stocky * 100;
            }
            return o;
        }

        /// <summary>yaw is in radians. grip is from Body.Hold.</summary>
        public void Draw(Vector3[] at, float yaw, Vector3 ball, float grip = 0)
        {
            for (int i = 0; i < J.Count; i++) joints[i] = Kit.S(at[i]);
            rig.Solve(joints, yaw, Kit.S(ball), grip);
            for (int i = 0; i < B.Driven; i++)
            {
                System.Numerics.Quaternion q = rig.Turn[i];
                bones[i].SetPositionAndRotation(Kit.U(rig.Pos[i]), new Quaternion(q.X, q.Y, q.Z, q.W) * rest[i]);
            }
            foreach (Finger f in fingers) f.T.localRotation = Quaternion.AngleAxis(rig.Curl[f.Hand] * Mathf.Rad2Deg, f.Axis) * f.Rest;
            outfit.Move(rig, Time.deltaTime);
        }
    }
}
