"""Paints the court's tiling textures into Assets/Resources/Court. Everything is made from noise and shapes, so there is no source art."""
import os
import sys
from concurrent.futures import ProcessPoolExecutor

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Resources", "Court")


def noise(n, size, seed, rough=1.0):
    """Tiling noise from 0 to 1. size is the biggest blob as a share of the tile; higher rough is smoother."""
    r = np.random.default_rng(seed)
    f = np.hypot(np.fft.fftfreq(n)[:, None] * n, np.fft.fftfreq(n)[None] * n)
    low = 1 / size
    amp = np.where(f < low * 0.5, 0, 1 / np.maximum(f, low) ** (1 + rough))
    v = np.fft.ifft2(np.fft.fft2(r.standard_normal((n, n))) * amp).real
    return np.clip((v - v.mean()) / (v.std() * 5) + 0.5, 0, 1)


def smooth(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def rgb(v, c):
    return v[..., None] * np.array(c, float)


def save(name, colour, height=None, depth=4.0, alpha=None):
    a = np.clip(colour, 0, 1)
    if alpha is not None:
        a = np.dstack([a, alpha])
    Image.fromarray((a * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, name + ".png"), optimize=True)
    if height is not None:
        dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * depth
        dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * depth
        n = np.dstack([-dx, dy, np.ones_like(dx)])
        n /= np.linalg.norm(n, axis=2, keepdims=True)
        Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, name + "_N.png"), optimize=True)


def brick():
    """2 m across: 8 bricks by 20 rows. Near white, so each building can tint it."""
    n, cols, rows = 1024, 8, 20
    r = np.random.default_rng(3)
    wob = (noise(n, 0.08, 1, 0.6) - 0.5) * 5
    y, x = np.mgrid[0:n, 0:n].astype(float)
    x, y = x + wob, y + np.roll(wob, 300, 1)
    row = np.floor(y / n * rows).astype(int) % rows
    u = (x / n * cols + (row % 2) * 0.5) % cols
    col = np.floor(u).astype(int) % cols
    bw, bh = n / cols, n / rows
    fx, fy = (u % 1) * bw, (y / n * rows % 1) * bh
    edge = np.minimum(np.minimum(fx, bw - fx), np.minimum(fy, bh - fy))
    face = smooth(2, 7, edge)
    tone = r.uniform(0.74, 1.0, (rows, cols))[row, col]
    hue = r.uniform(-1, 1, (rows, cols))[row, col]
    grain, big = noise(n, 0.03, 5, 0.3), noise(n, 0.6, 6)
    c = rgb(tone * (0.84 + 0.28 * grain), (1, 1, 1))
    c[..., 0] *= 1 + 0.05 * hue
    c[..., 2] *= 1 - 0.07 * hue
    mortar = rgb(0.66 + 0.16 * grain, (1.0, 0.98, 0.95))
    c = mortar * (1 - face[..., None]) + c * face[..., None]
    c *= (0.84 + 0.3 * big)[..., None]
    save("Brick", c, face * 0.8 + grain * 0.35 + r.uniform(0, 0.3, (rows, cols))[row, col] * face, 3.0)


def crack_lines(n, seed, count):
    """Wandering cracks that wrap round the tile."""
    r = np.random.default_rng(seed)
    im = Image.new("L", (n * 3, n * 3))
    d = ImageDraw.Draw(im)
    for _ in range(count):
        p, a = r.uniform(0, n, 2), r.uniform(0, 6.28)
        pts = [tuple(p)]
        for _ in range(r.integers(12, 40)):
            a += r.normal(0, 0.45)
            p = p + np.array([np.cos(a), np.sin(a)]) * n * 0.016
            pts.append(tuple(p))
        for ox in range(3):
            for oy in range(3):
                d.line([(q[0] + ox * n, q[1] + oy * n) for q in pts], fill=255, width=2)
    v = np.asarray(im.filter(ImageFilter.GaussianBlur(0.8)), float) / 255
    return v[n:2 * n, n:2 * n]


def asphalt():
    """Grey around 0.5, so it can sit over the painted court without changing its colours. 2.5 m across."""
    n = 1024
    fine, grit, big = noise(n, 0.008, 1, 0.0), noise(n, 0.02, 2, 0.1), noise(n, 0.5, 3)
    cr = crack_lines(n, 8, 5)
    v = 0.5 + (fine - 0.5) * 0.28 + (grit - 0.5) * 0.18 + (big - 0.5) * 0.09
    stones = smooth(0.66, 0.8, fine)
    v = v + stones * 0.06 - cr * 0.24
    save("Asphalt", rgb(v, (1, 1, 1)), fine * 0.5 + grit * 0.5 - cr * 0.9, 2.2)


def concrete():
    n = 1024
    fine, mid, big = noise(n, 0.012, 11, 0.2), noise(n, 0.08, 12), noise(n, 0.6, 13)
    cr = crack_lines(n, 21, 3)
    pits = smooth(0.74, 0.82, noise(n, 0.014, 15, 0.8))
    v = 0.82 + (fine - 0.5) * 0.14 + (mid - 0.5) * 0.14 + (big - 0.5) * 0.24 - cr * 0.25 - pits * 0.12
    save("Concrete", rgb(v, (1.0, 0.985, 0.96)), fine * 0.35 + mid * 0.4 - cr * 0.8 - pits * 0.6, 2.0)


def metal():
    n = 512
    fine, big = noise(n, 0.05, 31, 0.3), noise(n, 0.5, 32)
    chips = smooth(0.80, 0.83, noise(n, 0.07, 33, 0.9))
    c = rgb(0.86 + (fine - 0.5) * 0.12 + (big - 0.5) * 0.24, (1, 1, 1))
    rust = rgb(0.6 + 0.4 * fine, (1.0, 0.62, 0.42))
    c = c * (1 - chips[..., None] * 0.7) + rust * chips[..., None] * 0.7
    save("Metal", c, fine * 0.3 - chips * 0.4, 1.5)


def wood():
    """Grain runs up the texture."""
    n = 512
    r = np.random.default_rng(4)
    line = np.repeat(noise(n, 0.06, 41, 0.3)[:1], n, 0)
    warp = ((noise(n, 0.5, 42) - 0.5) * 60).astype(int)
    idx = (np.arange(n)[None] + warp) % n
    g = np.take_along_axis(line, idx, 1)
    fine = noise(n, 0.02, 43, 0.3)
    v = 0.66 + g * 0.5 - 0.1 + (fine - 0.5) * 0.12
    save("Wood", rgb(v, (1, 0.97, 0.92)), g * 0.8 + fine * 0.2, 3)


def bark():
    n = 512
    y, x = np.mgrid[0:n, 0:n] / n
    warp = noise(n, 0.35, 51) - 0.5
    ridge = np.abs(np.sin((x * 7 + warp * 1.6) * np.pi)) ** 0.7
    plates = noise(n, 0.12, 52, 0.6)
    fine = noise(n, 0.03, 53, 0.4)
    h = ridge * 0.6 + plates * 0.7 + fine * 0.2
    v = 0.36 + 0.5 * smooth(0.3, 1.3, h) + (fine - 0.5) * 0.2
    save("Bark", rgb(v, (1.0, 0.94, 0.86)), h, 5)


def grass():
    n = 1024
    r = np.random.default_rng(6)
    s = 1
    im = Image.new("RGB", (n * s, n * s), (62, 74, 44))
    d = ImageDraw.Draw(im)
    hue = noise(n, 0.3, 61)
    for i in range(26000):
        x, y = r.uniform(0, n, 2)
        a, l = r.normal(-1.57, 0.7), r.uniform(10, 26)
        t = i / 26000 * 0.5 + 0.55 + r.normal(0, 0.07)
        dry = hue[int(y), int(x)] + r.normal(0, 0.1)
        c = np.array([88, 110, 58]) * (1 - dry) + np.array([128, 122, 72]) * dry
        c = tuple(int(v) for v in np.clip(c * t, 0, 255))
        ex, ey = x + np.cos(a) * l, y + np.sin(a) * l
        for ox in (-n, 0, n):
            for oy in (-n, 0, n):
                if -30 < x + ox < n + 30 and -30 < y + oy < n + 30:
                    d.line([(x + ox, y + oy), (ex + ox, ey + oy)], fill=c, width=2)
    c = np.asarray(im, float) / 255
    save("Grass", c, c.mean(2), 5)


def leaf_shape(d, x, y, a, l, w, c, vein):
    f, s = np.array([np.cos(a), np.sin(a)]), np.array([-np.sin(a), np.cos(a)])
    p = np.array([x, y])
    out = [(0, 0), (0.25, 0.42), (0.5, 0.5), (0.78, 0.3), (1, 0), (0.78, -0.3), (0.5, -0.5), (0.25, -0.42)]
    d.polygon([tuple(p + f * l * u + s * w * v) for u, v in out], fill=c)
    d.line([tuple(p), tuple(p + f * l * 0.9)], fill=vein, width=3)


def leaves():
    """Left half: a spray of leaves. Right half: a tuft of grass. Alpha cuts them out."""
    s, n = 2, 512
    r = np.random.default_rng(9)
    im = Image.new("RGBA", (n * s, n * s), (70, 88, 44, 0))
    d = ImageDraw.Draw(im)
    for i in range(170):
        k = i / 170
        rad = (1 - k) ** 0.8 * 0.33 + r.uniform(0, 0.05)
        ang = r.uniform(0, 6.28)
        x, y = (0.5 + np.cos(ang) * rad) * n * s, (0.5 + np.sin(ang) * rad) * n * s
        l = r.uniform(0.1, 0.155) * n * s
        t = 0.55 + 0.5 * k + r.normal(0, 0.07)
        base = np.array([150, 172, 92]) + r.normal(0, 9, 3)
        c = tuple(int(v) for v in np.clip(base * t, 0, 255)) + (255,)
        v = tuple(int(q) for q in np.clip(base * t * 0.84, 0, 255)) + (255,)
        leaf_shape(d, x, y, ang + r.normal(0, 0.6), l, l * 0.62, c, v)
    tuft = Image.new("RGBA", (n * s, n * s), (92, 100, 54, 0))
    d = ImageDraw.Draw(tuft)
    for i in range(70):
        x = (0.5 + r.normal(0, 0.1)) * n * s
        lean, l, w = r.normal(0, 0.3), r.uniform(0.4, 0.95) * n * s, r.uniform(6, 12)
        t = 0.6 + 0.5 * i / 70
        c = tuple(int(v) for v in np.clip(np.array([138, 142, 78]) * t + r.normal(0, 6, 3), 0, 255)) + (255,)
        b = n * s
        d.polygon([(x - w, b), (x + w, b), (x + lean * l * 0.45 + w * 0.6, b - l * 0.6), (x + lean * l, b - l), (x + lean * l * 0.45 - w * 0.6, b - l * 0.6)], fill=c)
    both = Image.new("RGBA", (n * 2, n))
    for i, t in enumerate((im, tuft)):
        t = t.resize((n, n), Image.LANCZOS)
        # Spread the colour out past the edges, so no dark fringe shows.
        a = np.asarray(t, float)
        col, al = a[..., :3] * (a[..., 3:] / 255), a[..., 3] / 255
        for _ in range(4):
            bl = np.dstack([np.asarray(Image.fromarray(np.clip(col[..., q], 0, 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(6)), float) for q in range(3)])
            ba = np.asarray(Image.fromarray((np.clip(al, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(6)), float) / 255
            m = al < 0.5
            col[m] = bl[m]; al = np.where(m, ba, al)
        full = col / np.maximum(al, 0.02)[..., None]
        full[al < 0.02] = (110, 124, 66)
        both.paste(Image.fromarray(np.dstack([np.clip(full, 0, 255), a[..., 3]]).astype(np.uint8), "RGBA"), (i * n, 0))
    both.save(os.path.join(OUT, "Leaves.png"), optimize=True)


def windows():
    """Four by two rooms seen through glass. Alpha is how much each pixel glows: the top row is lit, the bottom row is dark."""
    w, h = 256, 384
    r = np.random.default_rng(12)
    sheet = np.zeros((h * 2, w * 4, 4))
    y, x = np.mgrid[0:h, 0:w]
    u, v = x / w, y / h
    for i in range(8):
        lit = i < 4
        if lit:
            warm = np.array([(1.0, 0.72, 0.4), (1.0, 0.8, 0.52), (0.98, 0.66, 0.36), (0.94, 0.84, 0.66)][i])
            lx, ly = [(0.3, 0.35), (0.6, 0.22), (0.72, 0.55), (0.5, 0.12)][i]
            glow = np.exp(-((u - lx) ** 2 * 2.2 + (v - ly) ** 2 * 1.5) * 1.8)
            c = rgb(0.32 + 0.62 * glow, warm)
            im = Image.new("L", (w, h), 255)
            d = ImageDraw.Draw(im)
            if i == 0:
                d.rectangle([150, 210, 256, 384], fill=90); d.rectangle([165, 120, 225, 190], fill=150)
            if i == 1:
                d.rectangle([0, 270, 256, 384], fill=100); d.ellipse([40, 180, 120, 290], fill=120)
            if i == 2:
                d.rectangle([10, 60, 90, 384], fill=120)
                for s in range(5): d.line([(10, 110 + s * 50), (90, 110 + s * 50)], fill=70, width=5)
            c *= (np.asarray(im.filter(ImageFilter.GaussianBlur(4)), float) / 255)[..., None]
            if i == 3:
                # Blinds, half way down.
                b = (v < 0.62) * (0.8 + 0.2 * np.sin(v * 190))
                c = np.where((v < 0.62)[..., None], rgb(b * 0.85, warm), c)
            else:
                for side in (u, 1 - u):
                    edge = 0.17 + 0.05 * np.sin(v * 3 + i)
                    fold = 0.62 + 0.22 * np.sin(side * 150 + i)
                    c = np.where((side < edge)[..., None], rgb(fold, warm * np.array([0.85, 0.7, 0.62])), c)
            g = np.full((h, w), 0.85)
        else:
            c = rgb(0.07 + 0.1 * (1 - v), (0.72, 0.92, 1.15))
            sheen = smooth(0.0, 0.05, 0.16 - np.abs(u * 0.8 + v * 0.7 - 0.5 - 0.12 * (i - 5)))
            c += rgb(sheen * 0.07, (0.8, 0.95, 1.1))
            if i % 2 == 0:
                c = np.where((v < 0.34 + 0.1 * (i - 5))[..., None], rgb(0.2 + 0.03 * np.sin(v * 160), (0.95, 1, 1)), c)
            g = np.zeros((h, w))
        shade = smooth(0, 0.07, u) * smooth(0, 0.07, 1 - u) * smooth(0, 0.06, v) * 0.5 + 0.5
        row, col = (0 if lit else 1), i % 4
        sheet[row * h:(row + 1) * h, col * w:(col + 1) * w] = np.dstack([c * shade[..., None], g])
    save("Windows", sheet[..., :3], alpha=sheet[..., 3])


def wire():
    """Chain link: one diamond, with the two wires passing over and under."""
    n, s = 128, 4
    im = Image.new("RGBA", (n * s, n * s), (150, 158, 162, 0))
    d = ImageDraw.Draw(im)
    N = n * s
    w = 5 * s
    for a, b in (((0, N / 2), (N / 2, 0)), ((N / 2, N), (N, N / 2)), ((0, N / 2), (N / 2, N)), ((N / 2, 0), (N, N / 2))):
        d.line([a, b], fill=(120, 128, 132, 255), width=w)
        q = 1.3 * s
        d.line([(a[0] - q, a[1] - q), (b[0] - q, b[1] - q)], fill=(188, 196, 198, 255), width=int(1.6 * s))
    t = im.resize((n, n), Image.LANCZOS)
    a = np.asarray(t).copy()
    a[a[..., 3] < 8, :3] = (150, 158, 162)
    Image.fromarray(a).save(os.path.join(OUT, "Wire.png"), optimize=True)


ALL = [brick, asphalt, concrete, metal, wood, bark, grass, leaves, windows, wire]


def run(i):
    ALL[i]()
    return ALL[i].__name__


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    pick = [i for i, f in enumerate(ALL) if len(sys.argv) < 2 or f.__name__ in sys.argv[1:]]
    with ProcessPoolExecutor() as pool:
        for name in pool.map(run, pick):
            print("painted", name)
