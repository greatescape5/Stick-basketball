using System.Collections.Generic;
using System.Globalization;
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
        readonly List<Material> made = new List<Material>();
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

        public void Dispose() { foreach (Material m in made) Object.Destroy(m); outfit?.Dispose(); }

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
            int who = 0;
            foreach (char c in b.Name) who = (who * 31 + c) & 0xFFFF;
            Material skin = Own(new Material(Resources.Load<Shader>("DHBody")));
            skin.mainTexture = Resources.Load<Texture2D>("DH_Body_" + kind + "_BaseColor");
            skin.SetTexture("_Mask", Resources.Load<Texture2D>("DH_Body_" + kind + "_TintMask"));
            skin.SetTexture("_Looks", Resources.Load<Texture2D>("DH_Body_" + kind + "_Looks"));
            skin.SetColor("_Skin", Kit.Hex(b.Skin)); skin.SetColor("_Top", Kit.Hex(b.Top)); skin.SetColor("_Shorts", Kit.Hex(b.Shorts));
            Material eyes = Own(Kit.Lit(Color.white, 0.3f));
            eyes.mainTexture = Resources.Load<Texture2D>("DH_Body_EyesMouth_BaseColor");

            Dictionary<string, float> shape = Shape(b, kind, who);
            foreach (SkinnedMeshRenderer r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Material[] m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++) m[i] = m[i] != null && m[i].name.Contains("Eyes") ? eyes : skin;
                r.sharedMaterials = m;
                // The bones travel far from where the model stands, so the saved bounds are no use.
                r.updateWhenOffscreen = true;
                for (int i = 0; i < r.sharedMesh.blendShapeCount; i++)
                {
                    string n = r.sharedMesh.GetBlendShapeName(i);
                    r.SetBlendShapeWeight(i, shape.TryGetValue(n.Substring(n.LastIndexOf('.') + 1), out float w) ? w : 0);
                }
            }

            Wear(kind, b, p.Team);
            float Weight(string n) => shape.TryGetValue(n, out float w) ? w / 100 : 0;
            outfit = new Outfit(b, body.transform, by, skin, Weight("Build_Slim"), Weight("Build_Buff"), Weight("Build_Stocky"), new Cloth(at, rig.Scale));
            body.transform.localScale = Vector3.one * rig.Scale;
            return true;
        }

        Material Own(Material m) { made.Add(m); return m; }

        /// <summary>Shoes and a headband, standing in until there are real ones. They follow one bone each.</summary>
        void Wear(string kind, Build b, int team)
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
                r.transform.SetParent(bones[head ? B.Head : r.name.StartsWith("ShoeL") ? B.FootL : B.FootR], true);
            }
            Object.Destroy(all);
        }

        /// <summary>Weight for height picks the build, and the name picks one of the face presets, so a player always looks the same.</summary>
        static Dictionary<string, float> Shape(Build b, string kind, int who)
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
            List<Dictionary<string, float>> faces = Faces(kind);
            if (faces.Count > 0) foreach (KeyValuePair<string, float> f in faces[who % faces.Count]) o[f.Key] = f.Value;
            return o;
        }

        static readonly Dictionary<string, List<Dictionary<string, float>>> faceCache = new Dictionary<string, List<Dictionary<string, float>>>();

        /// <summary>Reads DH_FacePresets.json. Its layout is fixed, so looking for the three names it uses is enough.</summary>
        static List<Dictionary<string, float>> Faces(string kind)
        {
            if (faceCache.TryGetValue(kind, out List<Dictionary<string, float>> o)) return o;
            o = faceCache[kind] = new List<Dictionary<string, float>>();
            TextAsset text = Resources.Load<TextAsset>("DH_FacePresets");
            if (text == null) return o;
            bool mine = false;
            string key = "";
            foreach (string l in text.text.Split('\n'))
            {
                string[] f = l.Split('"');
                if (f.Length < 3) continue;
                if (f[1] == "body") { mine = f[3] == kind; if (mine) o.Add(new Dictionary<string, float>()); }
                else if (f[1] == "key") key = f[3];
                else if (f[1] == "weight" && mine && float.TryParse(f[2].Trim(' ', ':', ',', '\r'), NumberStyles.Float, CultureInfo.InvariantCulture, out float w)) o[o.Count - 1][key] = w;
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
