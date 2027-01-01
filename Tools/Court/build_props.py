"""
Models the court's buildings, trees, hoop, benches and lights into Assets/Resources/Court, as one FBX each.
Units are metres. In Blender the front faces -Y, which becomes +Z in Unity. Soft shading is baked into the vertex colours.
Material names match the ones CageCourt.cs looks up.
"""
import math
import os
import sys
from concurrent.futures import ProcessPoolExecutor

import numpy as np

OUT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "Court"))

# How many metres one repeat of each texture covers.
TILE = {"Brick": 2.0, "Stone": 2.5, "Roof": 2.5, "Steel": 1.5, "Paint": 1.5, "Trim": 1.5, "Wood": 0.5, "Bark": 1.1}


class Shape:
    """Collects polygons by material, with a UV for every corner."""

    def __init__(self):
        self.v, self.f, self.uv, self.m, self.names, self.smooth, self.normal, self.tone = [], [], [], [], [], [], {}, {}

    def face(self, pts, mat, uv=None, smooth=False, normals=None, tone=None):
        if mat not in self.names:
            self.names.append(mat)
        b = len(self.v)
        self.v += [tuple(p) for p in pts]
        self.f.append(tuple(range(b, b + len(pts))))
        if uv is None:
            p = np.array(pts, float)
            n = np.cross(p[1] - p[0], p[2] - p[0])
            k = int(np.argmax(np.abs(n)))
            t = TILE.get(mat, 1.0)
            ax = [(1, 2), (0, 2), (0, 1)][k]
            uv = [(q[ax[0]] / t, q[ax[1]] / t) for q in p]
        self.uv.append(uv)
        self.m.append(self.names.index(mat))
        self.smooth.append(smooth)
        if normals is not None:
            self.normal[len(self.f) - 1] = normals
        if tone is not None:
            self.tone[len(self.f) - 1] = tone

    def quad(self, a, b, c, d, mat, **k):
        self.face((a, b, c, d), mat, **k)

    def box(self, at, size, mat, bevel=0.0, rot=0.0, skip=""):
        """A box with chamfered edges. skip drops faces nobody can see: any of 'xXyYzZ'."""
        h = np.array(size, float) / 2
        c, s = math.cos(rot), math.sin(rot)

        def put(p):
            return (at[0] + p[0] * c - p[1] * s, at[1] + p[0] * s + p[1] * c, at[2] + p[2])

        b = min(bevel, h.min() * 0.9)
        for k in range(3):
            i, j = (k + 1) % 3, (k + 2) % 3
            for sign in (-1, 1):
                if "xyz"[k].upper() in skip and sign > 0 or "xyz"[k] in skip and sign < 0:
                    continue
                ring = []
                for u, w in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    p = [0, 0, 0]
                    p[k] = sign * h[k]; p[i] = u * (h[i] - b); p[j] = w * (h[j] - b)
                    ring.append(put(p))
                self.face(ring if sign > 0 else ring[::-1], mat)
        if b <= 0:
            return
        for k in range(3):
            i, j = (k + 1) % 3, (k + 2) % 3
            for u in (-1, 1):
                for w in (-1, 1):
                    q = []
                    for e, side in ((-1, 0), (1, 0), (1, 1), (-1, 1)):
                        p = [0, 0, 0]
                        p[k] = e * (h[k] - b)
                        p[i] = u * (h[i] - (b if side else 0)); p[j] = w * (h[j] - (0 if side else b))
                        q.append(put(p))
                    self.face(q if u * w > 0 else q[::-1], mat)
        for x in (-1, 1):
            for y in (-1, 1):
                for z in (-1, 1):
                    t = [put((x * h[0], y * (h[1] - b), z * (h[2] - b))), put((x * (h[0] - b), y * h[1], z * (h[2] - b))), put((x * (h[0] - b), y * (h[1] - b), z * h[2]))]
                    self.face(t if x * y * z > 0 else t[::-1], mat)

    def tube(self, pts, radii, mat, seg=10, caps=True, wobble=0.0, rng=None):
        """A smooth tube through points."""
        P = np.array(pts, float)
        t = TILE.get(mat, 1.0)
        rings, along, side = [], 0.0, None
        for i, p in enumerate(P):
            d = P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]
            d /= np.linalg.norm(d)
            if side is None:
                side = np.cross(d, (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0))
            side = side - d * side.dot(d)
            side /= np.linalg.norm(side)
            up = np.cross(d, side)
            if i:
                along += np.linalg.norm(P[i] - P[i - 1])
            ring = []
            for s in range(seg):
                a = s / seg * 2 * math.pi
                r = radii[i] * (1 + (wobble * math.sin(a * 3 + i * 0.7) if wobble else 0))
                n = side * math.cos(a) + up * math.sin(a)
                ring.append((p + n * r, n))
            rings.append((ring, along))
        rep = max(1, round(2 * math.pi * max(radii) / t))
        for i in range(len(rings) - 1):
            (a, va), (b, vb) = rings[i], rings[i + 1]
            for s in range(seg):
                e = (s + 1) % seg
                u0, u1 = s / seg * rep, (s + 1) / seg * rep
                self.face((a[s][0], a[e][0], b[e][0], b[s][0]), mat, uv=[(u0, va / t), (u1, va / t), (u1, vb / t), (u0, vb / t)], smooth=True,
                          normals=(a[s][1], a[e][1], b[e][1], b[s][1]))
        if caps:
            self.face([q[0] for q in rings[0][0]][::-1], mat)
            self.face([q[0] for q in rings[-1][0]], mat)


# ---------------------------------------------------------------- buildings

def room(r, lit):
    """The corner of the window sheet for one room, half the time mirrored."""
    i = int(r.integers(4))
    u0, u1, v0 = i / 4 + 0.004, (i + 1) / 4 - 0.004, 0.5 if lit else 0.0
    if r.random() < 0.5:
        u0, u1 = u1, u0
    return [(u0, v0 + 0.004), (u1, v0 + 0.004), (u1, v0 + 0.496), (u0, v0 + 0.496)]


def facade(s, r, org, along, out, width, height, bays, floors, ground, style, lit):
    """One wall of windows. org is its bottom left corner seen from outside."""
    o, a, n, z = np.array(org, float), np.array(along, float), np.array(out, float), np.array((0, 0, 1.0))
    rot = math.atan2(a[1], a[0])
    P = lambda u, v, d=0.0: tuple(o + a * u + z * v + n * d)
    bay, fh = width / bays, (height - ground) / floors
    ww, wh, sill = (1.25, 1.75, 0.8) if style != 1 else (1.5, 1.6, 0.85)
    deep = 0.2
    for f in range(-1, floors):
        v0, v1 = (0, ground) if f < 0 else (ground + f * fh, ground + (f + 1) * fh)
        for b in range(bays):
            u0, u1 = b * bay, (b + 1) * bay
            if f < 0:
                x0, x1, y0, y1 = u0 + 0.35, u1 - 0.35, 0.55, ground - 0.75
                if b == bays // 2:
                    x0, x1, y0 = (u0 + u1) / 2 - 0.65, (u0 + u1) / 2 + 0.65, 0.05
            else:
                x0, x1, y0, y1 = (u0 + u1) / 2 - ww / 2, (u0 + u1) / 2 + ww / 2, v0 + sill, v0 + sill + wh
            wall = "Stone" if f < 0 else "Brick"
            for p in ((u0, x0, v0, v1), (x1, u1, v0, v1), (x0, x1, v0, y0), (x0, x1, y1, v1)):
                uv = [(c / TILE[wall], d / TILE[wall]) for c, d in ((p[0], p[2]), (p[1], p[2]), (p[1], p[3]), (p[0], p[3]))]
                s.quad(P(p[0], p[2]), P(p[1], p[2]), P(p[1], p[3]), P(p[0], p[3]), wall, uv=uv)
            for q in (((x0, y0), (x0, y1)), ((x1, y1), (x1, y0)), ((x0, y1), (x1, y1)), ((x1, y0), (x0, y0))):
                s.quad(P(*q[1]), P(*q[0]), P(*q[0], -deep), P(*q[1], -deep), wall)
            glow = r.random() < (lit if f >= 0 else 0.55)
            s.quad(P(x0, y0, -deep), P(x1, y0, -deep), P(x1, y1, -deep), P(x0, y1, -deep), "Glass", uv=room(r, glow))
            t, d = 0.07, -deep + 0.03
            cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
            bars = [(cx, y0 + t / 2, x1 - x0, t), (cx, y1 - t / 2, x1 - x0, t), (x0 + t / 2, cy, t, y1 - y0), (x1 - t / 2, cy, t, y1 - y0)]
            bars.append((cx, cy, x1 - x0, t) if f >= 0 and style != 1 else (cx, cy, t, y1 - y0))
            for bx, by, bw, bh in bars:
                s.box(P(bx, by, d), (bw, 0.06, bh), "Trim", rot=rot, skip="Y")
            if f >= 0:
                s.box(P(cx, y0 - 0.06, 0.05), (ww + 0.3, 0.2, 0.12), "Stone", 0.02, rot, "Y")
                s.box(P(cx, y1 + 0.13, 0.02), (ww + 0.34, 0.12, 0.26), "Stone", 0.02, rot, "Y")
                if style == 2:
                    s.box(P(cx, y1 + 0.17, 0.05), (0.24, 0.16, 0.38), "Stone", 0.02, rot, "Y")
                if r.random() < 0.13:
                    s.box(P(cx, y0 + 0.24, 0.12), (0.72, 0.5, 0.44), "Trim", 0.03, rot)
    return P, rot


def band(s, w, d, z, h, out, mat, bevel=0.03):
    """A strip of stone round the whole building."""
    s.box((0, 0, z + h / 2), (w + out * 2, d + out * 2, h), mat, bevel)


def fire_escape(s, x, y, ground, fh, floors):
    w, d = 3.3, 1.15
    for f in range(1, floors):
        z = ground + f * fh + 0.25
        s.box((x, y - d / 2, z), (w, d, 0.07), "Steel", 0.01)
        for h in (0.5, 1.0):
            s.box((x, y - d + 0.02, z + h), (w, 0.045, 0.045), "Steel")
            for e in (-1, 1):
                s.box((x + e * (w / 2 - 0.02), y - d / 2, z + h), (0.045, d, 0.045), "Steel")
        for i in range(9):
            s.box((x - w / 2 + 0.03 + i * (w - 0.06) / 8, y - d + 0.02, z + 0.5), (0.03, 0.03, 1.0), "Steel")
        for e in (-1, 1):
            s.tube([(x + e * (w / 2 - 0.2), y, z - 0.75), (x + e * (w / 2 - 0.2), y - d + 0.1, z - 0.02)], [0.025, 0.025], "Steel", 5)
        if f < floors - 1:
            e = 1 if f % 2 else -1
            a, b = np.array((x - e * 1.15, y - 0.75, z + 0.03)), np.array((x + e * 1.15, y - 0.75, z + fh))
            for o in (-0.28, 0.28):
                s.tube([a + (0, o, 0), b + (0, o, 0)], [0.03, 0.03], "Steel", 5)
            for i in range(1, 12):
                p = a + (b - a) * i / 12
                s.box(tuple(p), (0.22, 0.56, 0.03), "Steel")


def water_tower(s, x, y, z):
    for i in range(4):
        a = i * math.pi / 2 + 0.785
        s.tube([(x + math.cos(a) * 1.25, y + math.sin(a) * 1.25, z), (x + math.cos(a) * 1.05, y + math.sin(a) * 1.05, z + 2.4)], [0.07, 0.07], "Steel", 6)
    s.box((x, y, z + 2.4), (2.7, 2.7, 0.14), "Steel", 0.02)
    s.tube([(x, y, z + 2.45), (x, y, z + 5.1)], [1.3, 1.22], "Wood", 22)
    for h in (2.8, 3.6, 4.5):
        s.tube([(x, y, z + h), (x, y, z + h + 0.07)], [1.325 - h * 0.008] * 2, "Steel", 22)
    s.tube([(x, y, z + 5.1), (x, y, z + 6.1)], [1.42, 0.05], "Roof", 22)


def building(seed, width, height, style, escape, tower, lit=0.42):
    s, r = Shape(), np.random.default_rng(seed)
    depth, ground = 8.0, 3.9
    floors = round((height - ground) / 3.1)
    bays, sides = round(width / 2.4), 3
    w, d = width / 2, depth / 2
    args = (height, )
    facade(s, r, (-w, -d, 0), (1, 0, 0), (0, -1, 0), width, *args, bays, floors, ground, style, lit)
    facade(s, r, (w, -d, 0), (0, 1, 0), (1, 0, 0), depth, *args, sides, floors, ground, style, lit)
    facade(s, r, (-w, d, 0), (0, -1, 0), (-1, 0, 0), depth, *args, sides, floors, ground, style, lit)
    s.quad((w, d, 0), (-w, d, 0), (-w, d, height), (w, d, height), "Brick")
    band(s, width, depth, ground - 0.3, 0.34, 0.14, "Stone", 0.04)
    band(s, width, depth, 0, 0.45, 0.08, "Stone", 0.04)
    if style == 2:
        band(s, width, depth, ground + 3.1 * (floors - 1), 0.2, 0.08, "Stone")
    # Cornice
    band(s, width, depth, height - 0.1, 0.25, 0.12, "Stone")
    band(s, width, depth, height + 0.15, 0.3, 0.34, "Stone", 0.06)
    n = int(width / 0.62)
    for i in range(n):
        x = -w + (i + 0.5) * width / n
        s.box((x, -d - 0.13, height - 0.27), (0.2, 0.26, 0.36), "Stone", 0.03)
    n = int(depth / 0.62)
    for i in range(n):
        for e in (-1, 1):
            s.box((e * (w + 0.13), -d + (i + 0.5) * depth / n, height - 0.27), (0.26, 0.2, 0.36), "Stone", 0.03)
    # Roof edge
    for at, size in (((0, -d + 0.15, 0), (width, 0.3, 0.8)), ((0, d - 0.15, 0), (width, 0.3, 0.8)), ((-w + 0.15, 0, 0), (0.3, depth, 0.8)), ((w - 0.15, 0, 0), (0.3, depth, 0.8))):
        s.box((at[0], at[1], height + 0.8), size, "Brick", 0.02)
        s.box((at[0], at[1], height + 1.24), (size[0] + 0.1, size[1] + 0.1, 0.1), "Stone", 0.02)
    s.box((w * 0.45, 0.8, height + 1.3), (2.6, 2.4, 2.4), "Brick", 0.03)
    s.box((w * 0.45, 0.8, height + 2.55), (2.8, 2.6, 0.14), "Stone", 0.03)
    s.box((-w * 0.1, -1.4, height + 1.0), (1.5, 1.1, 1.1), "Trim", 0.05)
    if tower:
        water_tower(s, -w * 0.5, 0.4, height + 0.4)
    if escape is not None:
        bay = width / bays
        fire_escape(s, -w + bay * (escape + 1), -d, ground, (height - ground) / floors, floors)
    # A drainpipe down one corner
    s.tube([(w - 0.25, -d - 0.1, 0.4), (w - 0.25, -d - 0.1, height - 0.5)], [0.06, 0.06], "Steel", 8)
    return s


# ---------------------------------------------------------------- trees

def tree(seed, height=5.4, spread=1.55):
    s, r = Shape(), np.random.default_rng(seed)
    fork = height * 0.36
    bend = r.uniform(-0.12, 0.12, 2)
    trunk = [(0, 0, -0.1), (0.0, 0, 0.12), (bend[0] * 0.4, bend[1] * 0.4, fork * 0.5), (bend[0], bend[1], fork), (bend[0] * 1.6, bend[1] * 1.3, fork * 1.45)]
    s.tube(trunk, [0.33, 0.21, 0.16, 0.15, 0.1], "Bark", 12, wobble=0.07)
    for i in range(5):
        a = i * 1.257 + r.uniform(-0.3, 0.3)
        s.tube([(0, 0, 0.3), (math.cos(a) * 0.22, math.sin(a) * 0.22, 0.1), (math.cos(a) * 0.48, math.sin(a) * 0.48, -0.06)], [0.12, 0.08, 0.03], "Bark", 7)
    top = np.array(trunk[-2])
    blobs = [(np.array((0, 0, height * 0.76)), spread * 0.72)]
    n = 7
    for i in range(n):
        a = i / n * 2 * math.pi + r.uniform(-0.25, 0.25)
        d, z = spread * r.uniform(0.56, 0.74), height * r.uniform(0.5, 0.7)
        blobs.append((np.array((math.cos(a) * d, math.sin(a) * d, z)), spread * r.uniform(0.42, 0.56)))
    for i in range(3):
        a = i / 3 * 2 * math.pi + r.uniform(0, 1)
        blobs.append((np.array((math.cos(a) * spread * 0.4, math.sin(a) * spread * 0.4, height * r.uniform(0.8, 0.9))), spread * r.uniform(0.34, 0.46)))
    for c, _ in blobs[1:n + 1]:
        mid = (top + c) / 2 + (0, 0, -0.1)
        s.tube([top, mid, c], [0.085, 0.06, 0.03], "Bark", 7, caps=False)
    centre = np.array((0, 0, height * 0.62))
    low, high = height * 0.34, height
    gold = math.pi * (3 - math.sqrt(5))
    for c, rad in blobs:
        # A dark lump inside stops the sky showing through the middle.
        m = 9
        ring = lambda i, j: c + rad * 0.72 * np.array((math.sin(i / 5 * math.pi) * math.cos(j / m * 2 * math.pi), math.sin(i / 5 * math.pi) * math.sin(j / m * 2 * math.pi), math.cos(i / 5 * math.pi)))
        for i in range(5):
            for j in range(m):
                q = [ring(i, j), ring(i + 1, j), ring(i + 1, j + 1), ring(i, j + 1)]
                s.face(q, "Shade", uv=[(0, 0)] * 4, smooth=True, tone=[0.3] * 4)
        cards = int(95 * (rad / 0.8) ** 2) + 22
        for i in range(cards):
            z = 1 - 2 * (i + 0.5) / cards
            a = i * gold + r.uniform(-0.2, 0.2)
            out = np.array((math.sqrt(1 - z * z) * math.cos(a), math.sqrt(1 - z * z) * math.sin(a), z))
            p = c + out * rad * r.uniform(0.74, 1.02)
            # Skip leaves buried in another clump.
            if any(np.linalg.norm(p - c2) < r2 * 0.66 for c2, r2 in blobs if c2 is not c):
                continue
            face = out + r.normal(0, 0.55, 3)
            face /= np.linalg.norm(face)
            x = np.cross(face, r.normal(0, 1, 3))
            x /= np.linalg.norm(x)
            y = np.cross(face, x)
            h = r.uniform(0.3, 0.44)
            nrm = out * 0.75 + (p - centre) / spread * 0.45 + np.array((0, 0, 0.25))
            nrm /= np.linalg.norm(nrm)
            pts = [p - x * h - y * h, p + x * h - y * h, p + x * h + y * h, p - x * h + y * h]
            k = np.clip((p[2] - low) / (high - low), 0, 1)
            edge = np.clip(np.linalg.norm((p - centre) / (spread * 1.25, spread * 1.25, height * 0.36)), 0, 1)
            tone = (0.5 + 0.5 * k) * (0.55 + 0.45 * edge) * r.uniform(0.9, 1.1)
            s.face(pts, "Leaf", uv=[(0.01, 0.02), (0.49, 0.02), (0.49, 0.98), (0.01, 0.98)], normals=[nrm] * 4, tone=[min(1, tone)] * 4)
    return s


def weeds():
    """Grass tufts along the back and left fence. Placed in the court's own coordinates, x mirrored because Unity is left-handed."""
    s, r = Shape(), np.random.default_rng(17)
    spots = [(r.uniform(-8.9, 8.9), -3.05 - abs(r.normal(0, 0.16))) for _ in range(75)] + [(-8.45 - abs(r.normal(0, 0.16)), r.uniform(-3, 13.4)) for _ in range(75)]
    spots += [(r.uniform(-16, 12), r.uniform(-9, -3.6)) for _ in range(160)] + [(r.uniform(-16, -9), r.uniform(-3, 15)) for _ in range(160)]
    for ux, uz in spots:
        h = r.uniform(0.14, 0.42)
        a = r.uniform(0, 3.14)
        for k in range(2):
            c, d = math.cos(a + k * 1.57) * h * 0.6, math.sin(a + k * 1.57) * h * 0.6
            x, y = -ux, -uz
            s.face([(x - c, y - d, -0.03), (x + c, y + d, -0.03), (x + c, y + d, h), (x - c, y - d, h)], "Leaf",
                   uv=[(0.51, 0.02), (0.99, 0.02), (0.99, 0.97), (0.51, 0.97)], normals=[(0, 0, 1)] * 4, tone=[0.5, 0.5, 1, 1])
    return s


# ---------------------------------------------------------------- court furniture

def arc(c, r, a0, a1, n, plane="yz"):
    out = []
    for i in range(n + 1):
        a = a0 + (a1 - a0) * i / n
        out.append((c[0], c[1] + r * math.cos(a), c[2] + r * math.sin(a)))
    return out


def hoop():
    """Everything but the rim and net. The origin is the floor under the rim; the board's face is 0.38 m behind it."""
    s = Shape()
    # Unity z becomes Blender -y, so behind the rim is +y.
    bend = arc((0, 1.45, 2.75), 0.5, 0, math.pi / 2, 7)
    s.tube([(0, 1.95, -0.05), (0, 1.95, 1.0), (0, 1.95, 2.6)] + bend + [(0, 0.62, 3.25)], [0.1] * (4 + len(bend)), "Steel", 18)
    s.tube([(0, 1.95, -0.02), (0, 1.95, 0.03)], [0.26, 0.26], "Steel", 20)
    for i in range(6):
        a = i * math.pi / 3
        s.tube([(math.cos(a) * 0.2, 1.95 + math.sin(a) * 0.2, 0.03), (math.cos(a) * 0.2, 1.95 + math.sin(a) * 0.2, 0.065)], [0.022, 0.022], "Steel", 6)
    # Padding
    s.tube([(0, 1.95, 0.25), (0, 1.95, 0.29), (0, 1.95, 1.96), (0, 1.95, 2.0)], [0.13, 0.17, 0.17, 0.13], "Pad", 22)
    # Braces to the corners of the board
    for x in (-1, 1):
        s.tube([(0, 1.35, 3.2), (x * 0.62, 0.46, 3.78)], [0.028, 0.028], "Steel", 8)
        s.tube([(0, 1.35, 3.2), (x * 0.62, 0.46, 3.08)], [0.028, 0.028], "Steel", 8)
    s.box((0, 0.52, 3.3), (0.42, 0.16, 0.5), "Steel", 0.02)
    # Board: bottom 2.9, top 3.95, 1.8 wide, front face at y 0.38
    s.box((0, 0.405, 3.425), (1.8, 0.05, 1.05), "Board", 0.012)
    for z in (2.915, 3.935):
        s.box((0, 0.45, z), (1.8, 0.05, 0.05), "Steel", 0.01)
    for x in (-0.875, 0.875):
        s.box((x, 0.45, 3.425), (0.05, 0.05, 1.05), "Steel", 0.01)
    s.box((0, 0.42, 2.9), (1.84, 0.1, 0.07), "Pad", 0.025)
    for x in (-0.895, 0.895):
        s.box((x, 0.42, 3.05), (0.07, 0.1, 0.36), "Pad", 0.025)
    for z, h in ((3.1, 0.05), (3.52, 0.05)):
        s.box((0, 0.3775, z), (0.64, 0.004, h), "Red")
    for x in (-0.295, 0.295):
        s.box((x, 0.3775, 3.31), (0.05, 0.004, 0.42), "Red")
    for z in (2.965, 3.9):
        s.box((0, 0.3775, z), (1.68, 0.004, 0.035), "Red")
    for x in (-0.84, 0.84):
        s.box((x, 0.3775, 3.4325), (0.035, 0.004, 0.97), "Red")
    # Rim mount
    s.box((0, 0.365, 3.0), (0.2, 0.03, 0.17), "Red", 0.008)
    s.box((0, 0.29, 3.035), (0.13, 0.14, 0.035), "Red", 0.008)
    for x in (-1, 1):
        s.tube([(x * 0.07, 0.36, 2.94), (x * 0.1, 0.212, 3.04)], [0.009, 0.009], "Red", 6)
    return s


def bench():
    s = Shape()
    for i in range(4):
        s.box((-0.165 + i * 0.11, 0, 0.46), (0.095, 1.9, 0.045), "Wood", 0.012)
    for i in range(3):
        s.box((-0.255 - i * 0.018, 0, 0.62 + i * 0.125), (0.04, 1.9, 0.1), "Wood", 0.012)
    for y in (-0.72, 0.72):
        s.tube([(0.17, y, 0.0), (0.16, y, 0.4), (0.12, y, 0.425), (-0.18, y, 0.425), (-0.235, y, 0.5), (-0.29, y, 0.95)], [0.024] * 6, "Steel", 8)
        s.tube([(-0.25, y, 0.0), (-0.17, y, 0.425)], [0.024] * 2, "Steel", 8)
        s.box((-0.04, y, 0.02), (0.5, 0.07, 0.04), "Steel", 0.01)
    return s


def lamp():
    s = Shape()
    s.tube([(0, 0, -0.05), (0, 0, 0.1), (0, 0, 0.12), (0, 0, 8.3)], [0.24, 0.24, 0.13, 0.075], "Steel", 16)
    s.box((0, 0, 8.3), (1.7, 0.1, 0.1), "Steel", 0.02)
    for x in (-0.48, 0.48):
        s.box((x, -0.16, 8.42), (0.74, 0.24, 0.46), "Steel", 0.05)
        s.box((x, -0.29, 8.42), (0.64, 0.03, 0.36), "Lamp", 0.01)
        for i in range(5):
            s.box((x - 0.26 + i * 0.13, -0.02, 8.42), (0.03, 0.08, 0.38), "Steel")
        s.box((x, -0.36, 8.66), (0.74, 0.2, 0.025), "Steel")
    return s


def bin_():
    s = Shape()
    for i in range(18):
        a = i / 18 * 2 * math.pi
        s.box((math.cos(a) * 0.27, math.sin(a) * 0.27, 0.45), (0.014, 0.055, 0.78), "Paint", 0.004, a)
    for z in (0.08, 0.45, 0.83):
        s.tube([(0, 0, z - 0.02), (0, 0, z + 0.02)], [0.285, 0.285], "Paint", 24, caps=z < 0.1)
    s.tube([(0, 0, 0.07), (0, 0, 0.8)], [0.235, 0.25], "Steel", 20)
    return s


def scoreboard():
    """Centred on the screen, which is 3.1 by 1.12 m."""
    s = Shape()
    s.box((0, 0.1, 0), (3.3, 0.2, 1.3), "Steel", 0.03)
    for z in (-0.62, 0.62):
        s.box((0, -0.03, z), (3.36, 0.12, 0.1), "Steel", 0.025)
    for x in (-1.63, 1.63):
        s.box((x, -0.03, 0), (0.1, 0.12, 1.3), "Steel", 0.025)
    s.box((0, -0.12, 0.72), (3.3, 0.34, 0.04), "Steel", 0.01)
    for x in (-1.2, 1.2):
        s.tube([(x, 0.28, -4.95), (x, 0.28, 0.4)], [0.07, 0.07], "Steel", 12)
        s.box((x, 0.22, -0.2), (0.2, 0.1, 0.9), "Steel", 0.01)
    return s


PROPS = {
    "BlockA": lambda: building(1, 12, 17, 0, 1, False),
    "BlockB": lambda: building(2, 13, 22, 1, None, True),
    "BlockC": lambda: building(3, 12, 15, 2, 2, False),
    "BlockD": lambda: building(4, 13, 19, 2, 3, True),
    "TreeA": lambda: tree(5),
    "TreeB": lambda: tree(8, 5.9, 1.45),
    "TreeC": lambda: tree(13, 4.9, 1.7),
    "Weeds": weeds, "Hoop": hoop, "Bench": bench, "Lamp": lamp, "Bin": bin_, "Scoreboard": scoreboard,
}


def occlusion(me, r, rays=20, reach=1.3):
    """How open each corner is, from 0 to 1, by casting rays into its own mesh and the ground."""
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    tree_ = BVHTree.FromPolygons([v.co for v in me.vertices], [p.vertices for p in me.polygons])
    dirs = r.normal(0, 1, (rays, 3))
    dirs /= np.linalg.norm(dirs, axis=1, keepdims=True)
    dirs = [Vector(d) for d in dirs]
    done, out = {}, np.ones(len(me.loops))
    for p in me.polygons:
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            at = co.lerp(p.center, 0.03) + p.normal * 0.02
            key = (round(at.x, 2), round(at.y, 2), round(at.z, 2), round(p.normal.x, 1), round(p.normal.y, 1))
            if key not in done:
                hit = 0.0
                for d in dirs:
                    d = d if d.dot(p.normal) > 0 else -d
                    dist = tree_.ray_cast(at, d, reach)[3]
                    if dist is None and d.z < 0 and at.z > 0 and at.z / -d.z < reach:
                        dist = at.z / -d.z
                    if dist is not None:
                        hit += 1 - 0.6 * dist / reach
                done[key] = 1 - 0.72 * hit / rays
            out[li] = done[key]
    return out


def make(name):
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = PROPS[name]()
    me = bpy.data.meshes.new(name)
    me.from_pydata(s.v, [], s.f)
    for n in s.names:
        me.materials.append(bpy.data.materials.new(n))
    me.polygons.foreach_set("material_index", s.m)
    me.polygons.foreach_set("use_smooth", s.smooth)
    uv = me.uv_layers.new(name="UVMap")
    uv.data.foreach_set("uv", np.array([c for f in s.uv for q in f for c in q], "f"))
    me.update()
    cut = np.ones(len(me.loops))
    if not s.tone or "Bark" in s.names:
        cut = occlusion(me, np.random.default_rng(1))
    for f, t in s.tone.items():
        cut[list(me.polygons[f].loop_indices)] = t
    col = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    col.data.foreach_set("color", np.column_stack([cut, cut, cut, np.ones_like(cut)]).ravel().astype("f"))
    normals = [tuple(n) for n in np.array([c.vector for c in me.corner_normals])]
    for f, ns in s.normal.items():
        for li, n in zip(me.polygons[f].loop_indices, ns):
            normals[li] = tuple(n)
    me.normals_split_custom_set(normals)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_UNITS",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True, use_mesh_modifiers=False, mesh_smooth_type="OFF", bake_anim=False,
                             path_mode="STRIP", colors_type="LINEAR")
    return name, sum(len(f) - 2 for f in s.f)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    with ProcessPoolExecutor(4) as pool:
        for name, tris in pool.map(make, [n for n in PROPS if len(sys.argv) < 2 or n in sys.argv[1:]]):
            print("built", name, tris, "triangles")
