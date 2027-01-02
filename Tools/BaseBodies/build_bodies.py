"""Builds DH_Body_M and DH_Body_F from MakeHuman (MPFB) data. See README.md in this folder.

    python build_bodies.py [M] [F]
"""
import gzip
import importlib
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
from mathutils.interpolate import poly_3d_calc

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import body_config as cfg  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(REPO, "Assets", "Art", "Characters", "Base")
MPFB = os.environ.get("MPFB_MODULE", "bl_ext.user_default.mpfb")
P = "mixamorig:"
TEX = 2048

# MakeHuman vertex ranges, first and last. Everything else in its mesh is scaffolding.
BODY, TONGUE, EYE_L, EYE_R = (0, 13379), (13380, 13605), (14598, 14669), (14670, 14741)
TEETH_LOW, TEETH_UP = (14992, 15059), (15060, 15127)
KEEP = (BODY, TONGUE, EYE_L, EYE_R, TEETH_LOW, TEETH_UP)

MERGE = {"LeftBreast": "Spine2", "RightBreast": "Spine2", "LeftButtock": "LeftUpLeg", "RightButtock": "RightUpLeg",
         "LeftOrbicularisTop": "Head", "RightOrbicularisTop": "Head", "LeftOrbicularisBottom": "Head", "RightOrbicularisBottom": "Head",
         "Root": "Hips"}


def service(name, cls):
    return getattr(importlib.import_module(f"{MPFB}.services.{name}"), cls)


# ---------------------------------------------------------------- MakeHuman targets

class Targets:
    """Target files as plain offsets on MakeHuman's full mesh, in Blender axes and metres."""

    def __init__(self):
        self.ts = service("targetservice", "TargetService")
        self.root = service("locationservice", "LocationService").get_mpfb_data("targets")
        self.cache = {}

    def load(self, name):
        if name not in self.cache:
            d = np.zeros((19158, 3))
            with gzip.open(os.path.join(self.root, name + ".target.gz"), "rt") as f:
                for line in f:
                    s = line.split()
                    if len(s) == 4 and not line.startswith("#"):
                        x, y, z = map(float, s[1:])
                        d[int(s[0])] += (x * 0.1, -z * 0.1, y * 0.1)
            self.cache[name] = d
        return self.cache[name]

    def mix(self, stack):
        d = np.zeros((19158, 3))
        for name, w in stack.items():
            if name.startswith("lr:"):
                folder, file = name[3:].split("/")
                d += w * (self.load(f"{folder}/l-{file}") + self.load(f"{folder}/r-{file}"))
            else:
                d += w * self.load(name)
        return d

    def macro(self, values):
        info = dict(values, race={"asian": 1 / 3, "caucasian": 1 / 3, "african": 1 / 3})
        d = np.zeros((19158, 3))
        for name, w in self.ts.calculate_target_stack_from_macro_info_dict(info, cutoff=0.0001):
            d += w * self.load(name)
        return d


# ---------------------------------------------------------------- mesh helpers

def coords(mesh):
    a = np.zeros(len(mesh.vertices) * 3)
    mesh.vertices.foreach_get("co", a)
    return a.reshape(-1, 3)


def set_coords(mesh, co):
    mesh.vertices.foreach_set("co", co.ravel())
    mesh.update()


def activate(o):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


def neighbours(mesh):
    e = np.zeros(len(mesh.edges) * 2, "i")
    mesh.edges.foreach_get("vertices", e)
    return e.reshape(-1, 2)


def smooth(co, edges, mask, steps):
    """Laplacian smoothing, strongest where mask is 1."""
    out, ids = co.copy(), np.unique(edges[(mask[edges] > 0).any(1)])
    if not len(ids) or not np.any(co[ids]):
        return out
    edges = np.searchsorted(ids, edges[(mask[edges] > 0).any(1)])
    co, mask = co[ids], mask[ids]
    n = np.zeros(len(co))
    np.add.at(n, edges[:, 0], 1)
    np.add.at(n, edges[:, 1], 1)
    for _ in range(steps):
        s = np.zeros_like(co)
        np.add.at(s, edges[:, 0], co[edges[:, 1]])
        np.add.at(s, edges[:, 1], co[edges[:, 0]])
        co += (s / np.maximum(n, 1)[:, None] - co) * mask[:, None] * 0.7
    out[ids] = co
    return out


def loops_uv(mesh):
    uv = np.zeros(len(mesh.loops) * 2)
    mesh.uv_layers[0].data.foreach_get("uv", uv)
    vi = np.zeros(len(mesh.loops), "i")
    mesh.loops.foreach_get("vertex_index", vi)
    return uv.reshape(-1, 2), vi


def mask_image(name):
    """One of MPFB's CC0 region masks, as a 0-1 array with row 0 at the bottom."""
    root = service("locationservice", "LocationService").get_mpfb_data("textures")
    im = bpy.data.images.load(os.path.join(root, name))
    a = np.array(im.pixels[:], dtype="f").reshape(im.size[1], im.size[0], 4)[..., 0]
    bpy.data.images.remove(im)
    return a


def sample(img, uv):
    h, w = img.shape[:2]
    return img[np.clip((uv[..., 1] * h).astype(int), 0, h - 1), np.clip((uv[..., 0] * w).astype(int), 0, w - 1)]


def save_png(name, rgba):
    path = os.path.join(OUT, name + ".png")
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new(name, rgba.shape[1], rgba.shape[0], alpha=True)
    im.pixels.foreach_set(rgba.astype("f").ravel())
    im.filepath_raw, im.file_format = path, "PNG"
    im.save()
    bpy.data.images.remove(im)
    im = bpy.data.images.load(path)
    im.name = name
    return im


# ---------------------------------------------------------------- weights and skeleton

def weight_table(o, bones):
    index = {g.index: g.name for g in o.vertex_groups}
    slot = {b: i for i, b in enumerate(bones)}
    w = np.zeros((len(o.data.vertices), len(bones)))
    for v in o.data.vertices:
        for g in v.groups:
            name = index[g.group]
            if not name.startswith(P):
                continue
            name = P + MERGE.get(name[len(P):], name[len(P):])
            if name in slot:
                w[v.index, slot[name]] += g.weight
    return w


def limit(w):
    """Unity's default: four bones per vertex, adding up to 1."""
    w = w.copy()
    np.put_along_axis(w, np.argsort(w, axis=1)[:, :-4], 0, axis=1)
    w[w < 0.004] = 0
    total = w.sum(1, keepdims=True)
    assert (total > 0).all(), f"{(total == 0).sum()} vertices have no bone"
    return w / total


def free_lats(w, co, tree, edges, bones, unit, joint_x, joint_z):
    """MakeHuman ties the sides of the back to the upper arm, so raised arms drag them out into wings. Hand most of that to the chest."""
    w = w.copy()
    chest = bones.index(P + "Spine2")
    for side, s in (("Left", 1), ("Right", -1)):
        arm = bones.index(P + side + "Arm")
        x, z = co[:, 0] * s, co[:, 2]
        pit = None
        y = co[:, 1] @ w[:, arm] / w[:, arm].sum()
        for h in np.arange(joint_z, joint_z - 0.4 * unit, -0.003):  # the armpit is the highest level with a gap between ribs and arm
            side_hit = tree.ray_cast(Vector((0.02 * s, y, h)), Vector((s, 0, 0)))[0]
            arm_hit = side_hit and tree.ray_cast(side_hit + Vector((0.002 * s, 0, 0)), Vector((s, 0, 0)))[0]
            if arm_hit and abs(arm_hit.x - side_hit.x) > 0.008:
                pit = (abs(side_hit.x + arm_hit.x) / 2, h)
                break
        assert pit, "no armpit found"
        region = np.clip((pit[0] - 0.01 * unit - x) / (0.05 * unit), 0, 1) * np.clip((pit[1] + 0.09 * unit - z) / (0.09 * unit), 0, 1) * (x > 0)
        region[13380:] = 0
        give = w[:, arm] * region * 0.85
        w[:, arm] -= give
        w[:, chest] += give
        near = np.exp(-(((x - pit[0]) / (0.07 * unit)) ** 2 + ((z - pit[1]) / (0.09 * unit)) ** 2))
        near[13380:] = 0
        near[near < 0.05] = 0
        w = smooth(w, edges, near, 14)
        # The whole shoulder bends evenly, so raised arms do not crease the armpit or the back.
        ball = np.array([joint_x * s, y, joint_z - 0.03 * unit])
        near = np.clip(1.5 - np.linalg.norm(co - ball, axis=1) / (0.1 * unit), 0, 1)
        near[13380:] = 0
        w = smooth(w, edges, near, 25)
    return w


def lip_gap(tree, x, z0, z1):
    """Bottom and top of the slit between the lips at x, or None when they touch."""
    zs = np.arange(z0, z1, 0.0002)
    hit = [tree.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[0] for z in zs]
    y = np.array([p.y if p else 9 for p in hit])
    front = np.array([y[max(0, i - 30):i + 31].min() for i in range(len(y))])
    open_ = np.nonzero(y > front + 0.007)[0]
    return (zs[open_[0]], zs[open_[-1]] + 0.0002) if len(open_) else None


def close_lips(co, mesh, lips):
    """Bring the lips together so no teeth show at rest. The jaw bone still opens the mouth."""
    faces = [tuple(p.vertices) for p in mesh.polygons if max(p.vertices) < 13380]
    co = co.copy()
    lo, hi = co[lips].min(0), co[lips].max(0)
    for _ in range(4):
        tree = BVHTree.FromPolygons(co[:13380].tolist(), faces)
        xs = np.linspace(lo[0], hi[0], 41)
        gaps = [lip_gap(tree, x, lo[2], hi[2]) for x in xs]
        seen = [(x, *g) for x, g in zip(xs, gaps) if g]
        if not seen:
            break
        x, a, b = np.array(seen).T
        v = co[:13380]
        va, vb = np.interp(v[:, 0], x, a), np.interp(v[:, 0], x, b)
        mid, half = (va + vb) / 2, (vb - va) / 2 + 0.00025
        side = np.where(v[:, 2] > mid, -1, 1)
        far = np.maximum(np.abs(v[:, 2] - mid) - half, 0)
        beyond = np.maximum(np.maximum(x.min() - v[:, 0], v[:, 0] - x.max()), 0)
        pull = np.exp(-(far / 0.007) ** 2 - (beyond / 0.004) ** 2) * (v[:, 1] < lo[1] + 0.035)
        co[:13380, 2] += side * half * pull
    return co


def write_weights(o, w, bones):
    o.vertex_groups.clear()
    for i, b in enumerate(bones):
        g = o.vertex_groups.new(name=b)
        for v in np.nonzero(w[:, i])[0]:
            g.add([int(v)], float(w[v, i]), "REPLACE")


def joint_verts(end):
    """The MakeHuman vertices whose middle is this end of a bone."""
    if end["strategy"] == "MEAN":
        return end["vertex_indices"]
    if end["strategy"] == "VERTEX":
        return [end["vertex_index"]]
    return service("objectservice", "ObjectService").get_base_mesh_vertex_group_definition()[end["cube_name"]]


def add_sockets(arm, co, lobes):
    """Attachment points for rigid items. Unity sees each one with Y up and Z forward when the body is at rest;
    wrist sockets instead run Y down the forearm toward the hand, with Z out of the back of the wrist."""
    eb = arm.data.edit_bones
    head = eb[P + "Head"]
    skull = co[:13380]
    skull = skull[skull[:, 2] > head.head.z + 0.02]
    top = skull[np.argmax(skull[:, 2])]
    eye = {s: eb[P + s + "Eye"].head.copy() for s in ("Left", "Right")}
    front = lambda x, z, r: skull[(np.abs(skull[:, 0] - x) < r) & (np.abs(skull[:, 2] - z) < r)][:, 1].min()
    mid = skull[np.abs(skull[:, 0]) < 0.012]
    nose = mid[np.argmin(np.where(mid[:, 2] < eye["Left"].z, mid[:, 1], 9))]
    out = {"Socket_Head": ("Head", (0, (skull[:, 1].min() + skull[:, 1].max()) / 2, top[2])),
           "Socket_Eyes": ("Head", (0, front(eye["Left"].x, eye["Left"].z, 0.02), eye["Left"].z)),
           "Socket_Nose": ("Head", tuple(nose)),
           "Socket_Neck": ("Spine2", tuple(eb[P + "Neck"].head))}
    for side, s in (("Left", 1), ("Right", -1)):
        t = "L" if s > 0 else "R"
        e = eye[side]
        out["Socket_Ear_" + t] = ("Head", tuple(lobes[side]))
        bz = e.z + 0.024
        out["Socket_Brow_" + t] = ("Head", (e.x + s * 0.016, front(e.x + s * 0.016, bz, 0.01), bz))
        fore, shin, clav = eb[P + side + "ForeArm"], eb[P + side + "Leg"], eb[P + side + "Shoulder"]
        out["Socket_Wrist_" + t] = (side + "ForeArm", tuple(fore.head.lerp(fore.tail, 0.93)))
        out["Socket_Ankle_" + t] = (side + "Leg", tuple(shin.head.lerp(shin.tail, 0.95)))
        mx = (clav.head.x + clav.tail.x) / 2
        body = co[:13380]
        over = body[(np.abs(body[:, 0] - mx) < 0.02) & (np.abs(body[:, 1] - clav.tail.y) < 0.03)]
        out["Socket_Shoulder_" + t] = (side + "Shoulder", (mx, clav.tail.y, over[:, 2].max()))
    for name, (parent, at) in out.items():
        b = eb.new(name)
        b.head, b.use_deform = Vector(at), False
        y, z = Vector((0, 0, 1)), Vector((0, -1, 0))
        if "Wrist" in name:
            fore = eb[P + parent]
            y = (fore.tail - fore.head).normalized()
            z = Vector((1 if name.endswith("L") else -1, 0, 0))
        b.tail = b.head + y * 0.04
        b.align_roll(z)
        b.parent = eb[P + parent]


# ---------------------------------------------------------------- textures

def rasterize(mesh, uv, vi, co, size):  # co may carry extra columns after x, y, z
    """Where on the body each texel sits, and how many faces claim it."""
    pos = np.zeros((size, size, co.shape[1]))
    hits = np.zeros((size, size), "i")
    mesh.calc_loop_triangles()
    tri = np.zeros(len(mesh.loop_triangles) * 3, "i")
    mesh.loop_triangles.foreach_get("loops", tri)
    for t in tri.reshape(-1, 3):
        if vi[t[0]] > BODY[1]:
            continue
        a = uv[t] * size - 0.5
        lo, hi = np.maximum(np.floor(a.min(0)).astype(int), 0), np.minimum(np.ceil(a.max(0)).astype(int), size - 1)
        x, y = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
        (x0, y0), (x1, y1), (x2, y2) = a
        d = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(d) < 1e-9:
            continue
        u = ((y1 - y2) * (x - x2) + (x2 - x1) * (y - y2)) / d
        v = ((y2 - y0) * (x - x2) + (x0 - x2) * (y - y2)) / d
        w = 1 - u - v
        inside = (u > 0) & (v > 0) & (w > 0)
        hits[y[inside], x[inside]] += 1
        near = (u >= -0.02) & (v >= -0.02) & (w >= -0.02)
        c = co[vi[t]]
        pos[y[near], x[near]] = u[near][:, None] * c[0] + v[near][:, None] * c[1] + w[near][:, None] * c[2]
    return pos, hits


def bleed(img, filled, steps=10):
    """Grow the painted islands so seams do not show at lower mip levels."""
    img, filled = img.copy(), filled.copy()
    for _ in range(steps):
        for ax, s in ((0, 1), (0, -1), (1, 1), (1, -1)):
            f, i = np.roll(filled, s, ax), np.roll(img, s, ax)
            take = f & ~filled
            img[take] = i[take]
            filled |= take
    return img


def ramp(x, edge, soft):
    return np.clip((x - edge) / soft + 0.5, 0, 1)


def paint(kind, name, mesh, co, arm, sleeve):
    uv, vi = loops_uv(mesh)
    pos, hits = rasterize(mesh, uv, vi, np.column_stack([co, sleeve]), TEX)
    filled = np.abs(pos).sum(2) > 0
    x, y, z = np.abs(pos[..., 0]), pos[..., 1], pos[..., 2]
    b = {k.name.replace(P, ""): k for k in arm.data.bones}
    at = lambda n: b[n].head_local
    s = cfg.BODIES[kind]["height"] / 1.98
    g = (np.arange(TEX) + 0.5) / TEX
    grid = np.stack(np.meshgrid(g, g), -1)

    # Training kit from the reference sheet: a tank top over mid-thigh shorts. Painted on, and hidden under any clothes.
    H = cfg.BODIES[kind]["height"]
    h, across = z / H, x / H
    low = 0.744 if kind == "M" else 0.743  # the armholes end just under the armpits
    trunk = ramp(np.where(h > 0.765, 2, np.where(h > 0.7, 0.3, 0.5)), pos[..., 3], 0.03) * (across < np.where(h > 0.7, 0.125, 0.16)) * (h < 0.9)
    hem, waist = (0.428, 0.575) if kind == "M" else (0.437, 0.588)
    split = at("LeftArm").y
    ridge = np.percentile(h[filled & (np.abs(across - 0.05) < 0.004) & (np.abs(y - split) < 0.015 * s) & (h > 0.8) & (h < 0.875)], 90)  # top of the shoulder

    def hole(centre, half, top, drop):
        """Distance outside a rounded opening that hangs from `top`, in body heights."""
        f = lambda a, b: (np.clip((a - centre) / half, 0, None) ** 2.3 + np.clip((top - b) / drop, 0, None) ** 2.3 + 1e-9) ** (1 / 2.3)
        a, e = across if centre == 0 else 2 * centre - across, 1e-4
        here = f(a, h)
        return (here - 1) / np.maximum(np.hypot(f(a + e, h) - here, f(a, h + e) - here) / e, 1)

    neck = np.where(y < split, hole(0, 0.048, ridge - 0.008, 0.052), hole(0, 0.048, ridge - 0.008, 0.016))
    armhole = hole(0.108, 0.042, 0.822, 0.822 - low)
    shorts = ramp(h, hem, 0.0015) * ramp(waist + 0.02, h, 0.0015) * trunk
    top = ramp(h, waist, 0.0015) * ramp(neck, 0, 0.0015) * ramp(armhole, 0, 0.0015) * trunk
    kit = np.maximum(shorts, top)
    seams = [np.abs(h - waist), np.abs(h - hem - 0.008), np.abs(neck - 0.005), np.abs(armhole - 0.005)]
    seam = np.clip(1 - np.min(seams, 0) / 0.0016, 0, 1) * kit

    # Eyebrows follow the brow slider because they are part of the skin.
    e = at("LeftEye")
    t = np.clip((x - e.x + 0.019) / 0.044, 0, 1)
    arch = e.z + (0.0205 if kind == "M" else 0.0235) + 0.006 * np.sin(t * math.pi * 0.85) - 0.003 * t
    thick = (0.0052 if kind == "M" else 0.0038) * (1 - 0.65 * t ** 2)
    brow = ramp(thick, np.abs(z - arch), 0.0028) * ramp(x, e.x - 0.017, 0.010) * ramp(e.x + 0.027, x, 0.004) * (y < e.y)

    lips = sample(mask_image("mpfb_lips.jpg"), grid) * filled
    nails = np.maximum(sample(mask_image("mpfb_fingernails.jpg"), grid), sample(mask_image("mpfb_toenails.jpg"), grid))
    skin = np.ones((TEX, TEX, 3)) * 0.93
    for mask, colour in ((lips, (0.80, 0.62, 0.60)), (nails, (1.0, 0.95, 0.93)), (brow, (0.9, 0.9, 0.9)), (kit, (0.72, 0.72, 0.72))):
        skin += (np.array(colour) - skin) * np.clip(mask, 0, 1)[..., None]
    skin *= 1 - 0.35 * seam[..., None]
    ones = np.ones((TEX, TEX, 1))
    base = save_png(name + "_BaseColor", np.concatenate([bleed(skin, filled), ones], 2))
    tint = np.stack([kit, brow, np.clip(1 - kit - brow, 0, 1)], 2)
    tint = save_png(name + "_TintMask", np.concatenate([bleed(tint, filled), ones], 2))
    tint.colorspace_settings.name = "Non-Color"
    return base, tint, float((hits > 1).sum() / max((hits > 0).sum(), 1))


def paint_eyes():
    """Shared by both bodies: eye on the left half, teeth and tongue on the right."""
    n = 512
    a = np.ones((n, n, 4))
    y, x = np.mgrid[0:n, 0:n]
    r = np.hypot((x - 128) / 128, (y - 256) / 128)
    rgb = np.ones((n, n, 3)) * (0.9, 0.89, 0.87)
    for edge, colour in ((0.41, (0.10, 0.06, 0.04)), (0.365, (0.30, 0.17, 0.09)), (0.185, (0.02, 0.02, 0.02))):
        k = ramp(edge, r, 0.03)[..., None]
        rgb = rgb * (1 - k) + np.array(colour) * k
    glint = ramp(0.07, np.hypot((x - 128) / 128 - 0.13, (y - 256) / 128 - 0.15), 0.03)[..., None]
    rgb = rgb * (1 - glint) + glint
    rgb[:256, 256:] = (0.92, 0.90, 0.85)
    rgb[256:, 256:] = (0.62, 0.30, 0.28)
    a[..., :3] = rgb
    return save_png("DH_Body_EyesMouth_BaseColor", a)


def map_eyes(mesh, co):
    """The eyes look out along -Y, so project the iris onto them from the front."""
    layer = mesh.uv_layers[0].data
    span = {}
    for r in (EYE_L, EYE_R):
        p = co[r[0]:r[1] + 1]
        span[r] = ((p.min(0) + p.max(0)) / 2, (p.max(0) - p.min(0)).max() / 2)
    for loop in mesh.loops:
        v = loop.vertex_index
        if v <= BODY[1]:
            continue
        for r, (c, rad) in span.items():
            if r[0] <= v <= r[1]:
                d = (co[v] - c) / rad
                flat = d[[0, 2]] if d[1] < 0 else d[[0, 2]] / max(np.hypot(d[0], d[2]), 1e-6)
                layer[loop.index].uv = (0.25 + flat[0] * 0.24, 0.5 + flat[1] * 0.24)
                break
        else:
            layer[loop.index].uv = (0.75, 0.75) if TONGUE[0] <= v <= TONGUE[1] else (0.75, 0.25)


def material(name, image, tint=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    n, l = m.node_tree.nodes, m.node_tree.links
    bsdf = next(x for x in n if x.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.62 if tint else 0.25
    t = n.new("ShaderNodeTexImage")
    t.image = image
    if not tint:
        l.new(t.outputs[0], bsdf.inputs["Base Color"])
        return m
    # Preview of the DH_Skin shader: texture times kit, brow and skin colours, picked by the mask.
    k = n.new("ShaderNodeTexImage")
    k.image = tint
    sep = n.new("ShaderNodeSeparateColor")
    l.new(k.outputs[0], sep.inputs[0])
    last = None
    for label, out, colour in (("Skin", None, "7F5539"), ("Kit", 0, "A9ABB3"), ("Brow", 1, "2A1D17")):
        c = n.new("ShaderNodeRGB")
        c.name = c.label = label
        c.outputs[0].default_value = [*linear(colour), 1]
        if last is None:
            last = c.outputs[0]
            continue
        mix = n.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        l.new(sep.outputs[out], mix.inputs["Factor"])
        l.new(last, mix.inputs[6])
        l.new(c.outputs[0], mix.inputs[7])
        last = mix.outputs[2]
    mul = n.new("ShaderNodeMix")
    mul.data_type, mul.blend_type = "RGBA", "MULTIPLY"
    mul.inputs["Factor"].default_value = 1
    l.new(t.outputs[0], mul.inputs[6])
    l.new(last, mul.inputs[7])
    l.new(mul.outputs[2], bsdf.inputs["Base Color"])
    return m


def linear(hexa):
    return [((int(hexa[i:i + 2], 16) / 255 + 0.055) / 1.055) ** 2.4 for i in (0, 2, 4)]


# ---------------------------------------------------------------- the build

def recentre(delta, joints, w, bones, rest):
    """Take out the part of a slider that moves the skeleton, which stays put in the game."""
    out = delta.copy()
    for i, b in enumerate(bones):
        head, tail = rest[b]
        hd, td = joints[b]
        ax = tail - head
        t = np.clip(((w["co"] - head) @ ax) / (ax @ ax), 0, 1)[:, None]
        out -= w["w"][:, i:i + 1] * (hd * (1 - t) + td * t)
    return out


def flat_front(co, seat, unit):
    """Bring the front of the shorts straight down, as cloth hangs, so there is no dark hollow under the hips."""
    co, tall, wide = co.copy(), 0.13 * unit, 0.1 * unit
    x, y, z = co[:, 0], co[:, 1], co[:, 2]
    up = (z - co[seat, 2]) / tall
    high = (np.abs(x) < 0.02 * unit) & (np.abs(up - 1) < 0.12) & (y < co[seat, 1])
    front = y[high].min()
    line = front + 0.006 * unit * np.clip(1 - up, 0, 1.3) ** 2
    k = np.clip(1 - np.abs(x) / wide, 0, 1)
    k = np.clip(k * 1.6, 0, 1)
    k = k * k * (3 - 2 * k) * np.clip((1 - up) / 0.25, 0, 1) * np.clip((up + 0.25) / 0.25, 0, 1) * np.clip((co[seat, 1] + 0.02 * unit - y) / (0.03 * unit), 0, 1)
    co[:, 1] -= k * np.maximum(y - line, 0)
    # Cloth also hangs a little lower between the legs, which closes the gap above the thighs.
    k = np.clip(1.4 - np.abs(x) / (0.045 * unit), 0, 1) * np.clip(1.5 - np.abs(up) / 0.5, 0, 1)
    co[:, 2] -= 0.035 * unit * k
    return fill_gap(co, seat, unit)


def fill_gap(co, seat, unit):
    """Bring the tops of the thighs together, so no light shows between the legs under the shorts."""
    co, x = co.copy(), co[:, 0]
    below = (co[:, 2] - co[seat, 2]) / unit
    k = np.exp(-((below + 0.035) / 0.045) ** 2) * np.clip((0.09 * unit - np.abs(x)) / (0.05 * unit), 0, 1)
    co[:, 0] = x - np.sign(x) * np.minimum(0.024 * unit * k, np.abs(x) * 0.97)
    return co


def narrow_shoulders(co, w, bones, joints, inward, drop=0):
    """Bring the shoulder joints in by `inward` metres (and down by `drop`) and lengthen the arms by as much, so the T-pose span stays the same.

    Without this the arms hang well clear of the ribs. joints: bone -> the vertices that mark its head.
    """
    at = lambda n: co[joints[P + n]].mean(0)
    move = np.zeros_like(co)
    for side, s in (("Left", 1), ("Right", -1)):
        neck, top, elbow, wrist = (at(side + n) for n in ("Shoulder", "Arm", "ForeArm", "Hand"))
        up, low = np.linalg.norm(elbow - top), np.linalg.norm(wrist - elbow)
        shift = [np.zeros(3), np.array([-s * inward, 0, -drop])]
        shift.append(shift[1] + (elbow - top) / up * inward * up / (up + low))
        shift.append(shift[2] + (wrist - elbow) / low * inward * low / (up + low))
        for i, (n, a, b) in enumerate((("Shoulder", neck, top), ("Arm", top, elbow), ("ForeArm", elbow, wrist))):
            t = np.clip(((co - a) @ (b - a)) / ((b - a) @ (b - a)), 0, 1)[:, None]
            move += w[:, [bones.index(P + side + n)]] * (shift[i] * (1 - t) + shift[i + 1] * t)
        hand = [i for i, b in enumerate(bones) if b.startswith(P + side + "Hand")]
        move += w[:, hand].sum(1, keepdims=True) * shift[3]
        for b, v in joints.items():
            n = b[len(P):]
            if n in (side + "Arm", side + "ForeArm") or n.startswith(side + "Hand"):
                move[v] = shift[1 if n == side + "Arm" else 2 if n == side + "ForeArm" else 3]
    return co + move


def outline(co, w, bones, rest, height, prof):
    """Scale cross-sections about the bones to match the reference outlines. The bones stay where they are.

    prof: "torso" [height, scale], "arm" and "leg" [0 root, 1 elbow or knee, 2 wrist or ankle, scale], and for heavy
    builds an optional "deep" [torso, thigh], extra front-to-back scale the front view cannot show, and "body" (see set_body).
    """
    move = np.zeros_like(co)
    col = lambda n: w[:, bones.index(P + n)]
    trunk = col("Hips") + col("Spine") + col("Spine1") + col("Spine2")
    z = co[:, 2] / height
    s = np.interp(z, *np.transpose(prof["torso"])) - 1
    mid = rest[P + "Spine"][0][1]
    move[:, 0] += trunk * s * co[:, 0]
    deep = prof.get("deep", (1, 1))
    low = np.clip((0.86 - z) / 0.12, 0, 1) * np.where(co[:, 1] < mid, np.clip((z - 0.53) / 0.07, 0, 1), 1)
    move[:, 1] += trunk * (s * 0.6 + (deep[0] - 1) * low) * (co[:, 1] - mid)
    for side in ("Left", "Right"):
        for part, chain in (("arm", ("Arm", "ForeArm", "Hand")), ("leg", ("UpLeg", "Leg", "Foot"))):
            for i in (0, 1):
                a, b = rest[P + side + chain[i]][0], rest[P + side + chain[i + 1]][0]
                t = ((co - a) @ (b - a)) / ((b - a) @ (b - a))
                s = np.interp(np.clip(t, 0, 1) + i, *np.transpose(prof[part])) - 1
                off = (co - a - t[:, None] * (b - a)) * (col(side + chain[i]))[:, None]
                move += off * s[:, None]
                if part == "leg":
                    move[:, 1] += off[:, 1] * (deep[1] - 1) * np.clip(2 - t - i, 0, 1)
    if "trap" in prof:
        # Muscle between the neck and the shoulders: a slope down to the shoulder instead of a dip, and a fuller upper back.
        lift, back, neck = prof["trap"]
        x, y = np.abs(co[:, 0]) / height, co[:, 1] / height
        body = trunk + col("LeftShoulder") + col("RightShoulder") + col("Neck") + 0.6 * (col("LeftArm") + col("RightArm"))
        cols = np.linspace(0.03, 0.11, 17)
        ridge = [np.argmax(np.where((np.abs(x - c) < 0.004) & (z < 0.9) & (body > 0.5), z, 0)) for c in cols]
        top, spine = np.interp(x, cols, z[ridge]), np.interp(x, cols, y[ridge])
        want = np.interp(x, (0.03, 0.045, 0.06, 0.08, 0.1, 0.12), (0.882, 0.871, 0.861, 0.849, 0.839, 0.83)) + lift * np.clip((0.12 - x) / 0.05, 0, 1)
        side = np.clip((x - 0.022) / 0.018, 0, 1) * np.clip((0.118 - x) / 0.025, 0, 1)
        move[:, 2] += height * body * np.maximum(want - top, 0) * side * np.exp(-((top - z) / 0.03) ** 2 - ((y - spine - 0.008) / 0.04) ** 2)
        hub = rest[P + "Neck"][0][1]
        k = (neck - 1) * col("Neck") * np.clip((0.91 - z) / 0.03, 0, 1)
        move[:, 0] += k * co[:, 0]
        move[:, 1] += k * np.maximum(co[:, 1] - hub, 0)
        move[:, 1] += height * body * back * np.clip((y - spine) / 0.02, 0, 1) * np.exp(-((x - 0.035) / 0.035) ** 2 - ((z - 0.845) / 0.035) ** 2)
    if "shoulders" in prof:  # wider at the top of the arm only, because every build shares one skeleton
        for side, out in (("Left", 1), ("Right", -1)):
            a, b = rest[P + side + "Arm"][0], rest[P + side + "ForeArm"][0]
            t = ((co - a) @ (b - a)) / ((b - a) @ (b - a))
            fade = np.clip((0.75 - t) / 0.55, 0, 1)
            move[:, 0] += out * prof["shoulders"] * height * (col(side + "Arm") + 0.4 * col(side + "Shoulder")) * fade * fade * (3 - 2 * fade)
    co = co + move
    if "body" in prof:
        co = set_body(co, trunk + col("LeftUpLeg") + col("RightUpLeg") + 0.5 * (col("LeftShoulder") + col("RightShoulder")), rest, height, prof)
    return co


def even_chest(co, trunk, facing, height, pecs):
    """Lay a smooth surface over the chest of a wide build, then raise the chest muscles by "pecs" (a share of height).

    The mesh is very dense around the nipples, so smoothing along its edges leaves points there. This fits a plane
    around each spot instead, which does not depend on where the vertices are.
    """
    x, y, z = (co / height).T
    u = np.abs(x)
    front = (trunk > 0.5) & facing & (u < 0.15) & (z > 0.66) & (z < 0.86)
    who = np.nonzero(front & (u < 0.11) & (z > 0.69) & (z < 0.81))[0]
    from_ = np.nonzero(front)[0]
    new = y.copy()
    for v in who:
        dx, dz = x[from_] - x[v], z[from_] - z[v]
        g = np.sqrt(np.exp(-(dx * dx + dz * dz) / 0.018 ** 2))
        a = np.stack([g, g * dx, g * dz], 1)
        new[v] = np.linalg.lstsq(a, g * y[from_], rcond=None)[0][0]
    step = lambda t: np.clip(t, 0, 1) ** 2 * (3 - 2 * np.clip(t, 0, 1))
    m = step((0.1 - u) / 0.03) * step((z - 0.69) / 0.025) * step((0.81 - z) / 0.03) * np.isin(np.arange(len(co)), who)
    y = y + (new - y) * m
    y -= pecs * (front & (z > 0.69)) * step((u - 0.001) / 0.022) * step((0.108 - u) / 0.035) * step((z - 0.708 - u * 0.1) / 0.028) * step((0.84 - z) / 0.07)
    out = co.copy()
    out[:, 1] = y * height
    return out


def set_body(co, trunk, rest, height, prof):
    """Give the torso of a wide build set measurements, because scaling alone cannot make a V shape or a round belly.

    "body" lists [height, half width, front, back], the last two from the spine. "round" is how far to pull the
    cross-section to an even oval, and how square that oval is.
    """
    x, z, mid = co[:, 0] / height, co[:, 2] / height, rest[P + "Spine"][0][1] / height
    hub = mid - 0.04  # the middle of the torso, front to back
    y = co[:, 1] / height - hub
    at, wide, front, back = np.transpose(prof["body"])
    have = []
    for h in at:
        near = (trunk > 0.5) & (np.abs(z - h) < 0.011)
        line = near & (np.abs(x) < 0.08)
        have.append((np.abs(x[near]).max(), -y[line].min() + 0.04, y[line].max() - 0.04))
    have = np.transpose(have)
    fine = np.linspace(at[0] - 0.05, at[-1] + 0.05, 200)
    blur = np.exp(-((fine[:, None] - fine) / 0.018) ** 2)
    blur /= blur.sum(1, keepdims=True)
    size = lambda v: np.interp(z, fine, blur @ np.interp(fine, at, v))  # rounded, so no corner shows in profile
    fade = lambda lo, hi: np.clip((z - lo) / (hi - lo), 0, 1)
    low = fade(0.46, 0.52)
    sx = 1 + (size(wide / have[0]) - 1) * low * (1 - fade(0.76, 0.83))
    sy = 1 + (np.where(y < 0, size((front - 0.04) / (have[1] - 0.04)), size((back + 0.04) / (have[2] + 0.04))) - 1) * low * (1 - fade(0.8, 0.87))
    nx, ny = x * sx, y * sy
    pull, square = prof["round"]
    a, b = np.abs(nx) / size(wide), np.abs(ny) / np.where(ny < 0, size(front) - 0.04, size(back) + 0.04)
    r = np.maximum((a ** square + b ** square) ** (1 / square), 0.3)
    k = 1 + pull * np.where(ny < 0, 1, 0.35) * fade(0.54, 0.59) * (1 - fade(0.68, 0.75)) * (1 / r - 1)
    nx, ny = nx * k, ny * k
    t = np.clip(trunk, 0, 1)
    out = co.copy()
    out[:, 0] += t * (nx - x) * height
    out[:, 1] += t * (ny - y) * height
    return out


def lod(src, level, ratio, deltas, w_names):
    """A lighter copy: decimate, then carry the shape keys over from the nearest point on the full mesh."""
    o = src.copy()
    o.data = src.data.copy()
    o.name = o.data.name = src.name[:-1] + str(level)
    bpy.context.collection.objects.link(o)
    o.shape_key_clear()
    if level == 2:  # teeth and tongue are never seen from this far
        import bmesh
        bm = bmesh.new()
        bm.from_mesh(o.data)
        first_eye = TONGUE[1] - TONGUE[0] + 1 + BODY[1] + 1
        last_eye = first_eye + 143
        bm.verts.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index > last_eye or BODY[1] < v.index < first_eye], context="VERTS")
        bm.to_mesh(o.data)
        bm.free()
    activate(o)
    want = ratio * tris(src)
    m = o.modifiers.new("Decimate", "DECIMATE")
    m.ratio = want / tris(o)
    m.use_symmetry, m.symmetry_axis = False, "X"
    bpy.ops.object.modifier_move_to_index(modifier=m.name, index=0)
    bpy.ops.object.modifier_apply(modifier=m.name)
    co, base = coords(o.data), coords(src.data)
    polys = [tuple(p.vertices) for p in src.data.polygons]
    tree = BVHTree.FromPolygons([Vector(c) for c in base], polys)
    who, how = [], []
    for c in co:
        at, _, f, _ = tree.find_nearest(Vector(c))
        ids = polys[f]
        who.append((list(ids) + [ids[0]] * 4)[:4])
        how.append((list(poly_3d_calc([Vector(base[i]) for i in ids], at)) + [0] * 4)[:4])
    who, how = np.array(who), np.array(how)[..., None]
    add_keys(o, co, {k: (d[who] * how).sum(1) for k, d in deltas.items()})
    write_weights(o, limit(weight_table(o, w_names)), w_names)
    return o


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def add_keys(o, co, deltas):
    o.shape_key_add(name="Basis", from_mix=False)
    for k, d in deltas.items():
        key = o.shape_key_add(name=k, from_mix=False)
        key.data.foreach_set("co", (co + d).ravel())
        key.value = 0


def build(kind, targets):
    spec, name = cfg.BODIES[kind], "DH_Body_" + kind
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.preferences.addon_enable(module=MPFB)
    human = service("objectservice", "ObjectService").load_base_mesh(scale_factor=0.1, load_vertex_groups=True)
    mesh = human.data
    raw = coords(mesh)
    full = raw + targets.macro(spec["macro"]) + targets.mix(spec["targets"])
    lo, hi = full[:13380, 2].min(), full[:13380, 2].max()
    k = spec["height"] / (hi - lo)
    lift = np.array([0, 0, -lo * k])
    full = full * k + lift

    # Soften small anatomical detail, which would only read as noise through clothing.
    uv, vi = loops_uv(mesh)
    m = np.zeros(len(full))
    np.maximum.at(m, vi, sample(mask_image("mpfb_aureolae.jpg"), uv))
    spots = np.nonzero(m[:13380] > 0.5)[0]
    edges = neighbours(mesh)
    unit = spec["height"] / 1.98
    m[:] = 0
    skin = full[:13380]
    low = skin[(np.abs(skin[:, 0]) < 0.004) & (skin[:, 2] > spec["height"] * 0.4)]
    centres = [(full[spots[full[spots, 0] * side > 0]].mean(0), (0.055 if kind == "M" else 0.088) * unit) for side in (1, -1)]
    centres.append((low[np.argmin(low[:, 2])] + (0, -0.03 * unit, 0.03 * unit), 0.06 * unit))
    for c, reach in centres:
        m[:13380] = np.maximum(m[:13380], np.clip(1 - np.linalg.norm(skin - c, axis=1) / reach, 0, 1) ** 0.7)
    full = smooth(full, edges, m, 400)
    chest = np.where(full[:, 2] > spec["height"] * 0.62, m, 0)
    full = smooth(full, edges, chest, 300)
    # A rounder skull for hats and hair to sit on.
    dome = np.zeros(len(full))
    dome[:13380] = np.clip((full[:13380, 2] - spec["height"] + 0.115) / 0.03, 0, 1)
    full = smooth(full, edges, dome, 6)
    full[:, 2] *= spec["height"] / full[:13380, 2].max()
    lip = np.zeros(len(full))
    np.maximum.at(lip, vi, sample(mask_image("mpfb_lips.jpg"), uv))
    full = close_lips(full, mesh, np.nonzero(lip[:13380] > 0.5)[0])
    data = os.path.join(service("locationservice", "LocationService").get_mpfb_data("rigs"), "standard")
    with open(os.path.join(data, "rig.mixamo_unity.json")) as f:
        rig = json.load(f)
    rig = rig.get("bones", rig)
    with open(os.path.join(data, "weights.mixamo_unity.json")) as f:
        given = json.load(f)["weights"]
    table = np.zeros((len(full), len(given)))
    for i, pairs in enumerate(given.values()):
        for v, x in pairs:
            table[v, i] += x
    table /= np.maximum(table.sum(1, keepdims=True), 1e-9)
    marks = {b: joint_verts(rig[b]["head"]) for b in rig}
    for b in rig:  # finger tips are only marked by tails
        if "Hand" in b:
            marks[b + "."] = joint_verts(rig[b]["tail"])
    full = narrow_shoulders(full, table, list(given), marks, spec["inward"] * spec["height"], spec["drop"] * spec["height"])
    set_coords(mesh, full)

    # Skeleton: MPFB's Mixamo rig fitted to this body, minus the bones Mixamo does not have.
    arm = service("humanservice", "HumanService").add_builtin_rig(human, "mixamo_unity")
    arm.name = arm.data.name = "DH_Rig"
    activate(arm)
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm.data.edit_bones
    for b in eb:
        b.use_connect = False
    for b in MERGE:
        eb.remove(eb[P + b])
    bones = [b.name for b in eb]
    rest = {b.name: (np.array(b.head), np.array(b.tail)) for b in eb}
    lobes = {}
    for side, t in (("Left", "l"), ("Right", "r")):
        moved = np.linalg.norm(targets.load(f"ears/{t}-ear-lobe-incr"), axis=1)
        lobes[side] = full[moved > moved.max() * 0.7].mean(0)
    add_sockets(arm, full, lobes)
    bpy.ops.object.mode_set(mode="OBJECT")

    keep = np.concatenate([np.arange(a, b + 1) for a, b in KEEP])
    skin = BVHTree.FromPolygons(full[:13380].tolist(), [tuple(p.vertices) for p in mesh.polygons if max(p.vertices) < 13380])
    w = free_lats(weight_table(human, bones), full, skin, edges, bones, unit, rest[P + "LeftArm"][0][0], rest[P + "LeftArm"][0][2])
    for r, bone in ((EYE_L, "LeftEye"), (EYE_R, "RightEye"), (TEETH_LOW, "Jaw"), (TONGUE, "Jaw"), (TEETH_UP, "Head")):
        w[r[0]:r[1] + 1] = 0
        w[r[0]:r[1] + 1, bones.index(P + bone)] = 1
    near = np.clip(1.4 - np.linalg.norm(full - (low[np.argmin(low[:, 2])] + (0, 0, 0.02 * unit)), axis=1) / (0.09 * unit), 0, 1)
    near[13380:] = 0
    seat = np.argmin(np.where((np.abs(full[:13380, 0]) < 0.004) & (full[:13380, 2] > spec["height"] * 0.4), full[:13380, 2], 9))
    w = smooth(w, edges, near, 40)  # lets the shorts stretch evenly between the legs in a low stance
    w_all = w
    w = limit(w[keep])
    plump = lambda co, b: outline(co, w, bones, rest, spec["height"], cfg.OUTLINES[kind][b])
    before = full[keep]
    full[keep] = plump(before, "Regular")
    full[:13380] = flat_front(full[:13380], seat, unit)
    full = smooth(full, edges, near * (full[:, 1] < full[seat, 1]), 6)
    # Takes the sharp creases out of the chest, which hard light picks up.
    ease = np.zeros(len(full))
    ease[:13380] = np.clip(1.35 - np.hypot(full[:13380, 0] / (0.1 * spec["height"]), (full[:13380, 2] / spec["height"] - 0.745) / 0.07), 0, 0.35) / 0.35 * (full[:13380, 1] < rest[P + "LeftArm"][0][1])
    slope = np.zeros(len(full))  # from the neck to the shoulders
    at = np.abs(full[:13380]) / spec["height"]
    slope[:13380] = np.clip((at[:, 0] - 0.015) / 0.015, 0, 1) * np.clip((0.105 - at[:, 0]) / 0.03, 0, 1) * np.clip((at[:, 2] - 0.815) / 0.02, 0, 1) * np.clip((0.91 - at[:, 2]) / 0.02, 0, 1)
    slope *= "trap" in cfg.OUTLINES[kind]["Regular"]
    calm = lambda d: smooth(smooth(smooth(d, edges, ease, 12), edges, chest, 400), edges, slope, 14)
    full = calm(full)
    set_coords(mesh, full)

    # Shape keys, as offsets from this body. Joints are read from MakeHuman's joint markers via the rig definition.
    joint = lambda d, end: d[joint_verts(end)].mean(0)
    wide = {"w": w, "co": before}
    deltas = {}

    limbs = np.zeros(len(full))  # everything but the head, hands and feet
    limbs[:13380] = 1 - np.clip(w_all[:13380][:, [i for i, b in enumerate(bones) if any(n in b for n in ("Head", "Jaw", "Eye", "Hand", "Foot", "Toe"))]].sum(1) * 2, 0, 1)

    def key(label, d, fix, even=0):
        """even smooths out the lumps that come from adding many targets together."""
        d = smooth(smooth(d * k, edges, m, 200), edges, chest, 400)
        if even:
            d = smooth(d, edges, limbs, even)
        if fix:
            joints = {b: (joint(d, rig[b]["head"]), joint(d, rig[b]["tail"])) for b in bones}
            d = recentre(d[keep], joints, wide, bones, rest)
        else:
            d = d[keep]
        if label.startswith("Build_"):
            whole_d = np.zeros_like(full)
            whole_d[keep] = plump(before + d, label[6:]) - full[keep]
            whole_d = smooth(whole_d, edges, near, 300)
            sag = whole_d[seat, 2]
            whole_d[:, 2] -= near * min(sag, 0)
            whole_d = calm(whole_d)
            if label == "Build_Stocky":
                whole_d[:13380] = fill_gap((full + whole_d)[:13380], seat, unit) - full[:13380]
            if "body" in cfg.OUTLINES[kind][label[6:]]:
                shape = (full + whole_d)[keep]
                facing = full[keep][:, 1] < rest[P + "Spine"][0][1] - 0.025 * spec["height"]
                trunk = sum(w[:, bones.index(P + b)] for b in ("Hips", "Spine", "Spine1", "Spine2", "LeftShoulder", "RightShoulder"))
                whole_d[keep] = even_chest(shape, trunk, facing, spec["height"], cfg.OUTLINES[kind][label[6:]].get("pecs", 0)) - full[keep]
            d = whole_d[keep]
        d[np.abs(d) < 1e-6] = 0
        deltas[label] = d

    plain = targets.macro(spec["macro"])
    for label, t in cfg.BODY_KEYS.items():
        key("Body_" + label, (targets.macro({**spec["macro"], **t["macro"]}) - plain if "macro" in t else 0) + targets.mix({n: v for n, v in t.items() if n != "macro"}), True)
    whole = plain + targets.mix(spec["targets"])
    for label, b in cfg.BUILDS[kind].items():
        key("Build_" + label, targets.macro(b["macro"]) + targets.mix({**b["targets"], **cfg.FACE_SHAPE[kind]}) - whole, True, 3 if label == "Buff" else 20)
    for label, (up, down) in cfg.FACE_KEYS.items():
        key(f"Face_{label}_Up", targets.mix(up), False)
        key(f"Face_{label}_Down", targets.mix(down), False)

    # Drop MakeHuman's scaffolding. Vertex order is kept, so both bodies match vertex for vertex.
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(mesh)
    good = set(keep.tolist())
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.index not in good], context="VERTS")
    bm.to_mesh(mesh)
    bm.free()
    co = coords(mesh)
    assert np.allclose(co, full[keep], atol=1e-5)
    # After this the parts sit in one run: body, tongue, left eye, right eye, lower teeth, upper teeth.
    renum = {}
    at = 0
    for r in KEEP:
        renum[r] = (at, at + r[1] - r[0])
        at += r[1] - r[0] + 1
    globals().update(EYE_L=renum[KEEP[2]], EYE_R=renum[KEEP[3]], TEETH_LOW=renum[KEEP[4]], TEETH_UP=renum[KEEP[5]])
    base, tint, overlap = paint(kind, name, mesh, co, arm, sum(w[:, bones.index(P + a + b)] for a in ("Left", "Right") for b in ("Arm", "ForeArm", "Hand")))
    map_eyes(mesh, co)
    mesh.uv_layers[0].name = "UVMap"
    mesh.materials.clear()
    mesh.materials.append(material("DH_Skin", base, tint))
    mesh.materials.append(material("DH_EyesMouth", paint_eyes()))
    for p in mesh.polygons:
        p.material_index = 0 if p.vertices[0] <= BODY[1] else 1
        p.use_smooth = True

    for md in [m for m in human.modifiers if m.type != "ARMATURE"]:
        human.modifiers.remove(md)
    human.name = mesh.name = name + "_LOD0"
    write_weights(human, w, bones)
    add_keys(human, co, deltas)
    for o in (human, arm):
        for key_ in list(o.keys()):
            del o[key_]
    lods = [human, lod(human, 1, 0.5, deltas, bones), lod(human, 2, 0.25, deltas, bones)]
    for o in lods:
        armpit_normals(o, arm, bones, spec["height"])

    globals().update(EYE_L=KEEP[2], EYE_R=KEEP[3], TEETH_LOW=KEEP[4], TEETH_UP=KEEP[5])
    poses(arm)
    report = {"height": round(float(co[:13380, 2].max() - co[:13380, 2].min()), 3), "triangles": [tris(o) for o in lods],
              "vertices": [len(o.data.vertices) for o in lods], "bones": len(arm.data.bones), "shape_keys": len(deltas), "uv_overlap": round(overlap, 5)}
    j = {b.name.replace(P, ""): b.head_local for b in arm.data.bones}
    span = 2 * (abs(j["LeftArm"].x) + (j["LeftForeArm"] - j["LeftArm"]).length + (j["LeftHand"] - j["LeftForeArm"]).length
                + max((Vector(c) - j["LeftHand"]).length for c in co[:13380] if c[0] > j["LeftHand"].x))
    foot = co[(co[:, 2] < 0.12) & (co[:, 0] > 0)]
    report.update(wingspan=round(span, 3), inseam=round(j["LeftUpLeg"].z, 3), foot=round(float(np.ptp(foot[:, 1])), 3))
    for s in ("Left", "Right"):
        assert w[:, bones.index(P + s + "Hand")].any()
    export(name, arm, lods)
    print("REPORT", name, json.dumps(report))
    return report


def armpit_normals(o, arm, bones, height):
    """Shade the armpits for a raised arm. They are hidden when the arms hang.

    Unity turns the normals of this pose with the bones, which leaves dark creases once an arm goes overhead. So take
    the normals the skin has with the arms up, smooth them, and turn them back to this pose.
    """
    me, n = o.data, len(o.data.vertices)
    co, w = coords(me), weight_table(o, bones)
    head = {b: np.array(arm.data.bones[P + b].head_local) for b in ("LeftShoulder", "LeftArm", "LeftForeArm", "RightShoulder", "RightArm", "RightForeArm")}
    turn, shift = np.tile(np.eye(3), (len(bones), 1, 1)), np.zeros((len(bones), 3))
    for side, out in (("Left", 1), ("Right", -1)):
        up = np.array(Matrix.Rotation(math.radians(-22 * out), 3, "Y"))
        hub, root = head[side + "Shoulder"], head[side + "Arm"]
        now = Vector(head[side + "ForeArm"] - root).normalized()
        high = np.array(now.rotation_difference(Vector((0.3 * out, -0.25, 1)).normalized()).to_matrix())
        for i, b in enumerate(bones):
            if b == P + side + "Shoulder":
                turn[i], shift[i] = up, hub - up @ hub
            elif b.startswith(P + side) and any(t in b for t in ("Arm", "ForeArm", "Hand")):
                turn[i], shift[i] = high, hub + up @ (root - hub) - high @ root
    m = np.einsum("vb,bij->vij", w, turn)
    posed = me.copy()
    set_coords(posed, np.einsum("vij,vj->vi", m, co) + w @ shift)
    want = np.array([v.normal for v in posed.vertices])
    bpy.data.meshes.remove(posed)
    near = np.zeros(n)
    for side in ("Left", "Right"):
        pit = head[side + "Arm"] * (1.0, 1.0, 1.0) + np.array([0.012 * (1 if side == "Left" else -1), 0.01, -0.05]) * height
        t = np.clip((0.085 - np.linalg.norm(co - pit, axis=1) / height) / 0.04, 0, 1)
        near = np.maximum(near, t * t * (3 - 2 * t))
    edges = neighbours(me)
    want = smooth(want, edges, near, 12)
    back = np.linalg.solve(np.einsum("vji,vjk->vik", m, m) + 0.03 * np.eye(3), np.einsum("vji,vj->vi", m, want)[..., None])[..., 0]
    back /= np.linalg.norm(back, axis=1, keepdims=True) + 1e-9
    have = np.array([v.normal for v in me.vertices])
    mix = have + (back - have) * near[:, None]
    mix /= np.linalg.norm(mix, axis=1, keepdims=True) + 1e-9
    me.normals_split_custom_set_from_vertices(mix.tolist())


def export(name, arm, lods):
    for o in lods[1:]:
        o.hide_set(True)
        o.hide_render = True
    for im in bpy.data.images:
        if im.filepath:
            im.filepath = "//" + os.path.basename(im.filepath)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, name + ".blend"), compress=True, relative_remap=False)
    # Blender is Z-up and Unity is Y-up. Turn the data one way and the object the other,
    # so the exporter's own turn lands on rotation 0, scale 1 in Unity.
    for o in lods:
        o.hide_set(False)
    arm.animation_data_clear()
    for b in arm.pose.bones:
        b.matrix_basis = Matrix()
    turn = Matrix.Rotation(math.radians(-90), 4, "X")
    arm.data.transform(turn)
    for o in lods:
        o.parent, o.matrix_world = None, Matrix()
        o.data.transform(turn, shape_keys=True)
        o.parent, o.matrix_parent_inverse, o.matrix_basis = arm, Matrix(), Matrix()
    arm.matrix_world = turn.inverted()
    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    for o in (arm, *lods):
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"ARMATURE", "MESH"},
                             apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", use_mesh_modifiers=False,
                             add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")


# ---------------------------------------------------------------- test poses

# Which way each bone points, for the left side as (out, back, up). Right side is mirrored unless given.
POSES = {
    "TPose": {"Arm": (1, 0, -0.08), "ForeArm": (1, 0, 0), "Hand": (1, 0, 0), "UpLeg": (0.075, 0, -1), "Leg": (0.05, 0, -1)},
    "Dribble": {"Hips": (0, -0.35, 1), "Spine": (0, -0.5, 1), "Spine1": (0, -0.6, 1), "Spine2": (0, -0.6, 1), "Neck": (0, -0.35, 1), "Head": (0, -0.05, 1),
                "UpLeg": (0.55, -0.8, -1), "Leg": (0.22, 0.45, -1), "Foot": (0.2, -1, -0.45),
                "LeftArm": (0.5, -0.1, -1), "LeftForeArm": (0.15, -1, -0.35), "LeftHand": (0, -1, -0.25),
                "RightArm": (0.8, -0.5, -0.7), "RightForeArm": (0.1, -1, 0.1), "RightHand": (0, -1, 0.1)},
    "JumpShot": {"UpLeg": (0.1, -0.12, -1), "Leg": (0.02, 0.25, -1), "Foot": (0.1, -0.5, -1), "Head": (0, -0.1, 1),
                 "RightShoulder": (1, 0, 0.45), "RightArm": (0.2, -0.45, 1), "RightForeArm": (-0.1, -0.15, 1), "RightHand": (0, -1, 0.35),
                 "LeftShoulder": (1, 0, 0.35), "LeftArm": (0.4, -0.8, 0.8), "LeftForeArm": (-0.4, -0.2, 1), "LeftHand": (-0.2, -0.1, 1)},
    "Layup": {"Spine1": (0, 0.12, 1), "Spine2": (0, 0.15, 1), "RightShoulder": (1, 0, 0.6), "RightArm": (0.25, -0.1, 1), "RightForeArm": (0.05, -0.25, 1),
             "RightHand": (0, -0.8, 0.7), "LeftArm": (1, 0.1, -0.35), "LeftForeArm": (0.8, -0.7, 0.1), "LeftHand": (0.7, -0.7, 0),
             "LeftUpLeg": (0.15, -1, -0.35), "LeftLeg": (0.05, 0.6, -1), "RightUpLeg": (0.12, 0.15, -1), "RightLeg": (0.02, 0.8, -1), "Foot": (0.1, -0.5, -1)},
    "DefensiveSlide": {"Hips": (0, -0.4, 1), "Spine": (0, -0.5, 1), "Spine1": (0, -0.5, 1), "Spine2": (0, -0.45, 1), "Neck": (0, -0.1, 1), "Head": (0, 0.05, 1),
                        "UpLeg": (0.95, -0.75, -0.6), "Leg": (0.28, 0.42, -1), "Foot": (0.5, -1, -0.5),
                        "Arm": (1, -0.45, -0.6), "ForeArm": (0.75, -0.75, 0.3), "Hand": (0.15, -0.3, 1)},
}


def poses(arm):
    """One action per test pose, marked as pose assets' cheap cousin: a single key on frame 1."""
    order = [b for b in arm.pose.bones if b.name.startswith(P)]
    order.sort(key=lambda b: len(b.parent_recursive))
    arm.animation_data_create()
    for name, want in POSES.items():
        act = bpy.data.actions.new("DH_Test_" + name)
        act.use_fake_user = True
        arm.animation_data.action = act
        for b in arm.pose.bones:
            b.matrix_basis = Matrix()
        bpy.context.view_layer.update()
        for b in order:
            short = b.name[len(P):]
            side = "Left" if short.startswith("Left") else "Right" if short.startswith("Right") else ""
            d = want.get(short) or want.get(short[len(side):])
            if d is not None:
                d = Vector((d[0] * (-1 if side == "Right" else 1), d[1], d[2])).normalized()
                m = b.matrix
                turn = m.to_3x3().col[1].normalized().rotation_difference(d)
                at = m.translation.copy()
                b.matrix = Matrix.Translation(at) @ turn.to_matrix().to_4x4() @ m.to_3x3().to_4x4()
                bpy.context.view_layer.update()
        # Stand on the floor, except in the air.
        toes = min(b.tail.z for b in arm.pose.bones if "Foot" in b.name or "Toe" in b.name)
        rest = min(b.tail_local.z for b in arm.data.bones if "Foot" in b.name or "Toe" in b.name)
        hips = arm.pose.bones[P + "Hips"]
        m = hips.matrix.copy()
        m.translation.z += rest - toes + {"JumpShot": 0.35, "Layup": 0.75}.get(name, 0)
        hips.matrix = m
        bpy.context.view_layer.update()
        for b in order:
            b.rotation_mode = "QUATERNION"
            b.rotation_quaternion = b.matrix_basis.to_quaternion()
            b.keyframe_insert("rotation_quaternion", frame=1)
        hips.keyframe_insert("location", frame=1)
    arm.animation_data.action = None
    for b in arm.pose.bones:
        b.matrix_basis = Matrix()


def main():
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.preferences.addon_enable(module=MPFB)
    targets = Targets()
    kinds = [a for a in sys.argv[1:] if a in cfg.BODIES] or list(cfg.BODIES)
    for kind in kinds:
        build(kind, targets)
    names = [f"Face_{n}" for n in cfg.FACE_ORDER]
    presets = [{"body": b, "name": n, "keys": [{"key": f"{k}_{'Up' if v > 0 else 'Down'}", "weight": abs(v)} for k, v in zip(names, vals) if v]}
               for b, rows in cfg.FACE_PRESETS.items() for n, vals in rows]
    with open(os.path.join(OUT, "DH_FacePresets.json"), "w", newline="\n") as f:
        json.dump({"presets": presets}, f, indent=1)
        f.write("\n")


if __name__ == "__main__":
    main()
