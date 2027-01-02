"""
Simple stand-ins the game needs until real clothes are made: sneakers, a headband, and a mask that tells the shorts from
the top, paints a buzz cut and darkens deep folds. Reads the finished .blend files and changes nothing in them.
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector
from PIL import Image, ImageFilter

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Art", "Characters", "Base")
OUT = os.path.join(BASE, "Resources")
SIZE = 1024
# Hairline: degrees round from the front, and height above the eyes as a share of the eye-to-crown distance.
LINE = np.array([(0, 0.60), (30, 0.60), (48, 0.52), (62, 0.30), (74, -0.02), (84, -0.08), (100, 0.06), (118, -0.30), (140, -0.52), (180, -0.62)])


def me_top(me):
    return max(v.co.z for v in me.vertices)


def cavities(me, rays=48, reach=0.035):
    """How open each vertex is, from 0 to 1. Deep folds such as nostrils, eye corners and the inside of the lips come out dark."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
    gold = math.pi * (3 - math.sqrt(5))
    dirs = []
    for i in range(rays):
        z = 1 - 2 * (i + 0.5) / rays
        dirs.append(Vector((math.sqrt(1 - z * z) * math.cos(i * gold), math.sqrt(1 - z * z) * math.sin(i * gold), z)))
    out = np.ones(len(me.vertices))
    for v in me.vertices:
        n, hit, total = v.normal, 0.0, 0.0
        at = v.co + n * 0.0006
        for d in dirs:
            k = d.dot(n)
            if k <= 0.05:
                continue
            total += k
            dist = tree.ray_cast(at, d, reach)[3]
            if dist is not None:
                hit += k * (1 - 0.5 * dist / reach)
        out[v.index] = 1 - hit / max(total, 1e-6)
    return np.clip(out * 1.35 - 0.1, 0, 1)


def mask(me, name, waist, eye):
    co = np.array([v.co for v in me.vertices])
    crown = co[:, 2].max()
    head = co[co[:, 2] > eye]
    cy = (head[:, 1].min() + head[:, 1].max()) / 2
    uv = np.array([d.uv for d in me.uv_layers.active.data])
    out = np.zeros((SIZE, SIZE, 3))
    out[..., 2] = 1
    open_ = cavities(me)
    open_[(co[:, 2] < waist) & (co[:, 2] > crown * 0.4) & (np.abs(co[:, 0]) < crown * 0.12)] = 1   # cloth spans the gap between the legs
    open_[(co[:, 2] < crown * 0.84) & (co[:, 2] > crown * 0.6) & (np.abs(co[:, 0]) < crown * 0.2)] = 1   # armpits open up when an arm is raised
    me.calc_loop_triangles()
    for t in me.loop_triangles:
        if t.material_index != 0:
            continue
        p = uv[list(t.loops)] * SIZE
        w = co[list(t.vertices)]
        lo, hi = np.floor(p.min(0)).astype(int) - 2, np.ceil(p.max(0)).astype(int) + 2
        lo, hi = np.maximum(lo, 0), np.minimum(hi, SIZE - 1)
        if (hi < lo).any():
            continue
        x, y = np.meshgrid(np.arange(lo[0], hi[0] + 1) + 0.5, np.arange(lo[1], hi[1] + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy_) = p
        det = (by - cy_) * (ax - cx) + (cx - bx) * (ay - cy_)
        if abs(det) < 1e-9:
            continue
        a = ((by - cy_) * (x - cx) + (cx - bx) * (y - cy_)) / det
        b = ((cy_ - ay) * (x - cx) + (ax - cx) * (y - cy_)) / det
        c = 1 - a - b
        # A little past the edges, so seams do not show.
        k = 1.6 / max(1.0, math.sqrt(abs(det)))
        ins = (a > -k) & (b > -k) & (c > -k)
        if not ins.any():
            continue
        q = a[ins][:, None] * w[0] + b[ins][:, None] * w[1] + c[ins][:, None] * w[2]
        px = (SIZE - 1 - np.floor(y[ins]).astype(int), np.floor(x[ins]).astype(int))
        o = open_[list(t.vertices)]
        out[px[0], px[1], 2] = np.clip(a[ins] * o[0] + b[ins] * o[1] + c[ins] * o[2], 0, 1)
        ang = np.degrees(np.abs(np.arctan2(q[:, 0], -(q[:, 1] - cy))))
        up = (q[:, 2] - eye) / (crown - eye)
        out[px[0], px[1], 0] = np.clip((waist - q[:, 2]) / 0.004 + 0.5, 0, 1)
        out[px[0], px[1], 1] = np.clip((up - np.interp(ang, LINE[:, 0], LINE[:, 1])) / 0.09 + 0.5, 0, 1) * (q[:, 2] > eye - 0.12)
    im = Image.fromarray((out * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.7))
    im.save(os.path.join(OUT, name + "_Looks.png"), optimize=True)


def new(name, verts, faces, smooth=True, mats=()):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    for m in mats:
        me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
    me.polygons.foreach_set("use_smooth", [smooth] * len(me.polygons))
    me.update()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def shoe(me, side, sole):
    """Lofts a sneaker round the foot: sections across the foot from heel to toe, then a collar round the ankle."""
    # Wide enough for the feet of every build.
    keys = me.shape_keys.key_blocks
    own = np.array([v.co for v in me.vertices])
    co = np.concatenate([np.array([v.co for v in k.data]) for k in keys if k == keys[0] or k.name.startswith("Build_")])
    foot = co[(co[:, 2] < 0.15) & (co[:, 0] * side > 0.05)]
    low = foot[foot[:, 2] < 0.075]
    y0, y1 = low[:, 1].max() + 0.014, low[:, 1].min() - 0.016   # heel, toe
    n, seg = 26, 28
    ts = np.linspace(0, 1, n)
    left, right, top = np.zeros(n), np.zeros(n), np.zeros(n)
    for i, t in enumerate(ts):
        y = y0 + (y1 - y0) * np.clip(t, 0.06, 0.93)
        s = low[np.abs(low[:, 1] - y) < 0.014]
        left[i], right[i] = s[:, 0].min() - 0.011, s[:, 0].max() + 0.011
        u = foot[np.abs(foot[:, 1] - y) < 0.014]
        top[i] = min(u[:, 2].max() + 0.01, 0.125)
    for v in (left, right, top):
        v[:] = np.convolve(np.pad(v, 3, "edge"), np.ones(7) / 7, "valid")
    top = np.maximum(top, 0.055)
    mid, half = (left + right) / 2, (right - left) / 2
    # Round the heel and the toe.
    ends = np.minimum(np.sqrt(np.clip(1 - np.clip((0.1 - ts) / 0.1, 0, 1) ** 2, 0.02, 1)), np.sqrt(np.clip(1 - np.clip((ts - 0.84) / 0.16, 0, 1) ** 2, 0.02, 1)))
    half = half * ends
    topz = top * (0.5 + 0.5 * np.minimum(1, np.sqrt(np.clip(1 - np.clip((ts - 0.8) / 0.2, 0, 1) ** 2, 0, 1)) + 0.0))
    topz = np.maximum(topz, 0.045)

    def loft(fn, mat, name, cap=True):
        v, f = [], []
        for i in range(n):
            for s in range(seg):
                v.append(fn(i, s / seg * 2 * math.pi))
        for i in range(n - 1):
            for s in range(seg):
                e = (s + 1) % seg
                f.append((i * seg + s, i * seg + e, (i + 1) * seg + e, (i + 1) * seg + s))
        f.append(tuple(range(seg - 1, -1, -1))); f.append(tuple((n - 1) * seg + s for s in range(seg)))
        return v, f

    def upper(i, a):
        c, s = math.cos(a), math.sin(a)
        p = 0.72 if s > 0 else 0.25   # the sides stay upright down to the sole, or the foot shows through
        x = math.copysign(abs(c) ** p, c) * half[i]
        z = 0.012 + (topz[i] - 0.012) * (0.42 + 0.58 * math.copysign(abs(s) ** 0.85, s) if s > 0 else 0.42 + 0.42 * s)
        x *= 1 - 0.5 * max(0, s) ** 2.2
        return (mid[i] + x, y0 + (y1 - y0) * ts[i], z)

    def under(i, a):
        c, s = math.cos(a), math.sin(a)
        x = math.copysign(abs(c) ** 0.3, c) * (half[i] + 0.006)
        rise = 0.012 * max(0, (ts[i] - 0.8) / 0.2) ** 2
        y = y0 + (y1 - y0) * (ts[i] * 1.03 - 0.015)
        return (mid[i] + x, y, -sole + rise + (sole + 0.022) * (0.5 + 0.5 * math.copysign(abs(s) ** 0.3, s)))

    parts = []
    for fn, mat, nm in ((upper, "Shoe", "u"), (under, "Sole", "s")):
        v, f = loft(fn, mat, nm)
        parts.append(new(nm, v, f, True, (mat,)))
    # Collar: rings that follow the ankle.
    v, f, ring = [], [], 26
    heights = (0.07, 0.095, 0.118, 0.134, 0.139, 0.134, 0.11)
    grow = (0.016, 0.014, 0.012, 0.011, 0.006, 0.001, -0.004)
    leg = own[(own[:, 0] * side > 0.05) & (own[:, 2] < 0.3)]
    for z, g in zip(heights, grow):
        b = leg[np.abs(leg[:, 2] - max(z, 0.115)) < 0.014]
        c = np.array((b[:, 0].mean(), (b[:, 1].min() + b[:, 1].max()) / 2))
        d = b[:, :2] - c
        a = np.arctan2(d[:, 1], d[:, 0])
        for s in range(ring):
            t = s / ring * 2 * math.pi
            diff = np.abs((a - t + math.pi) % (2 * math.pi) - math.pi)
            r = np.hypot(*d.T)[diff < 0.35].max() + g
            v.append((c[0] + math.cos(t) * r, c[1] + math.sin(t) * r, z))
    for i in range(len(heights) - 1):
        for s in range(ring):
            e = (s + 1) % ring
            f.append((i * ring + s, i * ring + e, (i + 1) * ring + e, (i + 1) * ring + s))
    parts.append(new("c", v, f, True, ("Shoe",)))
    # Laces
    for k in range(5):
        t = 0.40 + k * 0.055
        i = int(t * (n - 1))
        z = max(upper(i, math.pi / 2)[2], 0) + 0.002
        h = half[i] * 0.42
        c = (mid[i], y0 + (y1 - y0) * t)
        q = []
        for x in np.linspace(-1, 1, 7):
            for dy, dz in ((-0.005, 0), (-0.003, 0.005), (0.003, 0.005), (0.005, 0)):
                q.append((c[0] + x * h, c[1] + dy, z + dz - 0.011 * x * x))
        parts.append(new("l", q, [(j * 4 + m, j * 4 + m + 1, j * 4 + m + 5, j * 4 + m + 4) for j in range(6) for m in range(3)], True, ("Sole",)))
    return join(parts, "ShoeL" if side > 0 else "ShoeR")


def join(parts, name):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    o = parts[0]
    o.name = o.data.name = name
    return o


def headband(me, eye):
    co = np.array([v.co for v in me.vertices])
    crown = co[:, 2].max()
    head = co[co[:, 2] > eye + 0.25 * (crown - eye)]
    c = np.array((0, (head[:, 1].min() + head[:, 1].max()) / 2))
    ring, v, f = 40, [], []
    for up, g in ((0.50, 0.001), (0.505, 0.006), (0.56, 0.0075), (0.72, 0.0075), (0.775, 0.006), (0.78, 0.001)):
        for s in range(ring):
            t = s / ring * 2 * math.pi
            # Higher at the front than at the back.
            z = eye + (crown - eye) * (up - 0.07 * (1 + math.sin(t)))
            b = head[np.abs(head[:, 2] - z) < 0.01][:, :2] - c
            a = np.arctan2(b[:, 1], b[:, 0])
            diff = np.abs((a - t + math.pi) % (2 * math.pi) - math.pi)
            r = np.hypot(*b.T)[diff < 0.16].max() + g
            v.append((c[0] + math.cos(t) * r, c[1] + math.sin(t) * r, z))
    for i in range(5):
        for s in range(ring):
            e = (s + 1) % ring
            f.append((i * ring + s, i * ring + e, (i + 1) * ring + e, (i + 1) * ring + s))
    return join([new("Band", v, f, True, ("Band",))], "Band")


def main():
    os.makedirs(OUT, exist_ok=True)
    for kind in "MF":
        name = "DH_Body_" + kind
        bpy.ops.wm.open_mainfile(filepath=os.path.join(BASE, name + ".blend"))
        me, arm = bpy.data.objects[name + "_LOD0"].data, bpy.data.objects["DH_Rig"]
        eye = arm.data.bones["mixamorig:LeftEye"].head_local.z
        waist = me_top(me) * (0.575 if kind == "M" else 0.588)   # the same line build_bodies.py paints
        mask(me, name, waist, eye)
        made = [shoe(me, 1, 0.022), shoe(me, -1, 0.022), headband(me, eye)]
        bpy.ops.object.select_all(action="DESELECT")
        for o in made:
            o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "DH_Extras_" + kind + ".fbx"), use_selection=True, object_types={"MESH"},
                                 apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", bake_space_transform=True, use_mesh_modifiers=False,
                                 mesh_smooth_type="FACE", bake_anim=False, path_mode="STRIP")
        print("made extras for", kind, [len(o.data.polygons) for o in made])


main()
