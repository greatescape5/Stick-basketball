using System.Collections.Generic;
using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>
    /// A player drawn over the ragdoll's joints: the skinned body in Skin.cs, or simple shapes if its files are missing.
    /// </summary>
    sealed class Figure
    {
        public static readonly Color[] Team = { Kit.Hex(0x3D8BFF), Kit.Hex(0xFF8A1F) };

        struct Limb { public int A, B; public Transform T; }
        struct Knob { public int At; public Transform T; }

        readonly Player player;
        readonly Ragdoll doll = new Ragdoll();
        readonly Vector3[] was = new Vector3[J.Count], now = new Vector3[J.Count], at = new Vector3[J.Count];
        readonly System.Numerics.Vector3[] idle = new System.Numerics.Vector3[J.Count];
        readonly List<Limb> limbs = new List<Limb>();
        readonly List<Knob> knobs = new List<Knob>();
        readonly Transform root, torso, head, hair, band, ring, team;
        readonly Skin skin;
        readonly Transform[] feet = new Transform[2];
        readonly Material line;
        readonly float k;
        float yaw, yawWas, grip;
        bool posed;
        /// <summary>No team ring on the floor, for the menu.</summary>
        public bool Plain;

        public Ragdoll Doll => doll;
        public Vector3 HeadAt => at[J.Head];
        public Vector3 HipsAt => at[J.Pelvis];

        public Figure(Player p, Transform parent)
        {
            player = p;
            root = new GameObject(p.Build.Name).transform;
            root.SetParent(parent, false);
            line = Kit.Flat(Team[p.Team]);
            Build b = p.Build;
            Material me = Kit.Flat(new Color(0.85f, 0.95f, 0.24f, 0.9f));
            me.SetFloat("_Cull", 0);
            ring = Kit.Make("You", Kit.Lathe(new[] { new Vector2(0.5f, 0), new Vector2(0.42f, 0.0001f) }, 40, Vector3.one), me, root, default, false).transform;
            line.SetFloat("_Cull", 0);
            team = Kit.Make("Team", Kit.Lathe(new[] { new Vector2(0.39f, 0), new Vector2(0.345f, 0.0001f) }, 40, Vector3.one), line, root, default, false).transform;
            skin = Skin.Make(p, root);
            team.gameObject.SetActive(skin != null);
            if (skin != null) return;
            k = Mathf.Pow(b.Weight / 92f, 0.6f);
            Material flesh = Kit.Lit(Kit.Hex(b.Skin), 0.15f), top = Kit.Lit(Kit.Hex(b.Top)), shorts = Kit.Lit(Kit.Hex(b.Shorts)), shoe = Kit.Lit(Kit.Hex(b.Shoes));

            for (int s = 0; s < 2; s++)
            {
                Tube(J.ShL + s, J.ElL + s, 0.062f, 0.048f, flesh); Tube(J.ElL + s, J.HaL + s, 0.048f, 0.034f, flesh);
                Tube(J.HipL + s, J.KnL + s, 0.118f, 0.105f, shorts); Tube(J.KnL + s, J.FtL + s, 0.062f, 0.042f, flesh);
                Ball(J.ShL + s, 0.07f, top); Ball(J.ElL + s, 0.049f, flesh); Ball(J.HaL + s, 0.056f, flesh); Ball(J.KnL + s, 0.066f, flesh); Ball(J.HipL + s, 0.118f, shorts);
                Vector3 shape = new Vector3(0.058f, 0.062f, 0.155f);
                feet[s] = Part("Shoe", Kit.Ball(1, shape), Kit.Ball(1, shape, 0.015f, true), shoe);
            }
            Tube(J.Neck, J.Head, 0.062f, 0.058f, flesh);
            Vector3 skull = new Vector3(0.094f, 0.125f, 0.108f);
            head = Part("Head", Kit.Ball(1, skull), Kit.Ball(1, skull, 0.016f, true), flesh);
            hair = Part("Hair", Kit.Ball(1, new Vector3(0.098f, 0.1f, 0.112f)), null, Kit.Lit(Kit.Hex(0x17120F)));
            if (b.Headband)
                band = Part("Headband", Kit.Lathe(new[] { new Vector2(0.101f, -0.018f), new Vector2(0.101f, 0.018f) }, 18, new Vector3(1, 1, 1.13f)), null, Kit.Lit(Team[p.Team]));

            Vector2[] shirt =
            {
                new Vector2(0, -0.03f), new Vector2(0.62f, 0), new Vector2(0.74f, 0.1f), new Vector2(0.72f, 0.3f), new Vector2(0.88f, 0.6f),
                new Vector2(1.08f, 0.8f), new Vector2(1, 0.92f), new Vector2(0.5f, 1.02f), new Vector2(0, 1.05f)
            };
            torso = Part("Shirt", Kit.Lathe(shirt, 18, Vector3.one), Kit.Lathe(shirt, 18, new Vector3(1.1f, 1.02f, 1.16f), 0, true), top);
        }

        Transform Part(string name, Mesh mesh, Mesh outline, Material mat)
        {
            Transform t = Kit.Make(name, mesh, mat, root).transform;
            if (outline != null) Kit.Make("Outline", outline, line, t, default, false);
            return t;
        }

        void Tube(int a, int b, float r0, float r1, Material m) =>
            limbs.Add(new Limb { A = a, B = b, T = Part("Limb", Kit.Tube(r0 * k, r1 * k), Kit.Tube(r0 * k, r1 * k, 0.02f, true), m) });

        void Ball(int at, float r, Material m) =>
            knobs.Add(new Knob { At = at, T = Part("Joint", Kit.Ball(r * k, Vector3.one), Kit.Ball(r * k, Vector3.one, 0.02f, true), m) });

        /// <summary>Call once per simulation tick.</summary>
        public void Step(GameSim g)
        {
            bool first = now[J.Pelvis] == Vector3.zero;
            doll.Step(player, g.Ball, g.Time, GameSim.Dt, g.Turned);
            for (int i = 0; i < J.Count; i++) { was[i] = now[i]; now[i] = Kit.U(g.World(doll.Pos[i])); if (first) was[i] = now[i]; }
            grip = Body.Hold(player);
            yawWas = yaw;
            yaw = g.WorldFacing(player) * Mathf.Rad2Deg;
            if (first) yawWas = yaw;
        }

        /// <summary>Stand on the spot, for the Locker. Use instead of Step.</summary>
        public void Pose(float time)
        {
            Body.Solve(player, new Ball { State = BallState.Loose }, time, idle);
            for (int i = 0; i < J.Count; i++) was[i] = now[i] = Kit.U(idle[i]);
            yaw = yawWas = player.Facing * Mathf.Rad2Deg;
            posed = true;
        }

        /// <summary>Stand between two recorded frames, for replays. k is where this player's numbers start.</summary>
        public void Show(float[] a, float[] b, int k, float t)
        {
            Vector3 V(float[] f, int i) => new Vector3(f[i], f[i + 1], f[i + 2]);
            for (int i = 0; i < J.Count; i++) { was[i] = V(a, k + 3 + i * 3); now[i] = V(b, k + 3 + i * 3); }
            yawWas = a[k] * Mathf.Rad2Deg;
            yaw = b[k] * Mathf.Rad2Deg;
            grip = a[k + 2];
            Draw(t, false, Vector3.Lerp(new Vector3(a[0], a[1], a[2]), new Vector3(b[0], b[1], b[2]), t));
        }

        /// <summary>Back to where the game left this player.</summary>
        public void Restore(GameSim g)
        {
            for (int i = 0; i < J.Count; i++) was[i] = now[i] = Kit.U(g.World(doll.Pos[i]));
            grip = Body.Hold(player);
            yaw = yawWas = g.WorldFacing(player) * Mathf.Rad2Deg;
        }

        /// <summary>Unity does not free meshes and materials made in code along with their object.</summary>
        public void Dispose()
        {
            if (skin != null)
            {
                // The body's meshes are files, and only the copies of its materials belong to this player.
                skin.Dispose();
                foreach (Transform t in new[] { ring, team }) { Object.Destroy(t.GetComponent<MeshFilter>().sharedMesh); Object.Destroy(t.GetComponent<MeshRenderer>().sharedMaterial); }
                Object.Destroy(root.gameObject);
                return;
            }
            foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>(true)) Object.Destroy(f.sharedMesh);
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true)) Object.Destroy(r.sharedMaterial);
            Object.Destroy(root.gameObject);
        }

        /// <summary>Call once per rendered frame. t runs 0 to 1 between the last two ticks. ball is where the ball is drawn.</summary>
        public void Draw(float t, bool you, Vector3 ball)
        {
            for (int i = 0; i < J.Count; i++) at[i] = Vector3.Lerp(was[i], now[i], t);
            ring.gameObject.SetActive(you);
            ring.position = new Vector3(at[J.Pelvis].x, 0.015f, at[J.Pelvis].z);
            line.color = player.Hot && Mathf.Sin(Time.time * 14) > 0 ? new Color(1, 0.95f, 0.66f) : Team[player.Team];
            if (skin != null)
            {
                team.gameObject.SetActive(!posed && !Plain);
                team.position = ring.position - Vector3.up * 0.003f;
                skin.Draw(at, Mathf.LerpAngle(yawWas, yaw, t) * Mathf.Deg2Rad, ball, grip);
                return;
            }
            foreach (Limb l in limbs)
            {
                Vector3 d = at[l.B] - at[l.A];
                float n = Mathf.Max(d.magnitude, 1e-3f);
                l.T.position = (at[l.A] + at[l.B]) * 0.5f;
                l.T.rotation = Quaternion.FromToRotation(Vector3.up, d / n);
                l.T.localScale = new Vector3(1, n, 1);
            }
            foreach (Knob b in knobs) b.T.position = at[b.At];

            // The shirt spans the shoulders and the spine, so it folds with the ragdoll.
            Vector3 up = at[J.Neck] - at[J.Pelvis], side = at[J.ShR] - at[J.ShL];
            float h = up.magnitude, w = side.magnitude;
            Vector3 fwd = Vector3.Cross(side, up);
            if (fwd.sqrMagnitude > 1e-6f) torso.rotation = Quaternion.LookRotation(fwd.normalized, up / Mathf.Max(h, 1e-3f));
            torso.position = at[J.Pelvis];
            torso.localScale = new Vector3(w * 0.52f, h * 0.98f, w * 0.33f * k);

            Quaternion face = Quaternion.Euler(0, Mathf.LerpAngle(yawWas, yaw, t), 0);
            Quaternion tilt = Quaternion.Slerp(Quaternion.FromToRotation(Vector3.up, (at[J.Head] - at[J.Neck]).normalized), Quaternion.identity, 0.5f);
            head.SetPositionAndRotation(at[J.Head], tilt * face);
            hair.SetPositionAndRotation(at[J.Head] + head.rotation * new Vector3(0, 0.034f, -0.012f), head.rotation);
            if (band != null) band.SetPositionAndRotation(at[J.Head] + head.rotation * new Vector3(0, 0.035f, 0), head.rotation);
            for (int s = 0; s < 2; s++)
            {
                Vector3 shin = (at[J.KnL + s] - at[J.FtL + s]).normalized;
                Quaternion r = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, shin), 0.45f) * face;
                feet[s].SetPositionAndRotation(at[J.FtL + s] + r * new Vector3(0, -0.012f, 0.07f), r);
            }
        }
    }
}
