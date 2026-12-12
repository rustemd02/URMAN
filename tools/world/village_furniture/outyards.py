"""Oriented timber joinery for the secondary village assemblies."""

from random import Random

import numpy as np

OAK = "wood:815f43"
CUT = "wood:b58a59"
IRON = "metal:494740"
DARK = "wood:543f30"
Y = np.array([0.0, 1.0, 0.0])


def build(g, name, tri):
    rng = Random(name)
    points = np.unique(tri.reshape(-1, 3), axis=0)
    if "Slab" in name:
        # Keep the original skew of the roof. Raise a standing seam at each joint.
        a, b, c, d = points[points[:, 1].argsort()]
        if np.linalg.norm(c - a) > np.linalg.norm(d - a):
            c, d = d, c
        n = np.cross(b - a, c - a)
        n = n / np.linalg.norm(n) * np.sign(n[1])
        for i in range(12):
            u, v = i / 12, (i + 1) / 12
            out = n * 0.012
            p, q = a + u * (b - a), c + u * (d - c)
            r, s = a + v * (b - a), c + v * (d - c)
            g.face([p, r, s, q], OAK, n)
            if i:
                g.tube(p + out, q + out, 0.014, IRON, 4)
        return
    if "Gable" in name:
        a, b, c = points[points[:, 1].argsort()]
        n = np.cross(tri[0, 1] - tri[0, 0], tri[0, 2] - tri[0, 0])
        for i in range(7):
            p = a + (c - a) * i / 7
            q = b + (c - b) * i / 7
            v = (i + 1) / 7
            top = [b + (c - b) * v, a + (c - a) * v] if i < 6 else [c]
            g.face([p, q, *top], OAK if i % 3 else DARK, n)
        return
    center = points.mean(0)
    _, _, axes = np.linalg.svd(points - center, full_matrices=False)
    y = axes[np.argmax(abs(axes[:, 1]))]
    if y[1] < 0:
        y = -y
    x = next(v for v in axes if abs(v @ y) < 0.2)
    if x[np.argmax(abs(x))] < 0:
        x = -x
    basis = np.stack([x, y, np.cross(x, y)])
    w, h, d = np.ptp((points - center) @ basis.T, axis=0)
    box = g.box
    if "_Log" in name:
        radius = min(h, d) * 0.51
        # One bark strip, a thin end-grain ring and a recessed core per end.
        angles = np.arange(8) * np.pi / 4
        profile = np.column_stack([np.zeros(8), np.cos(angles), np.sin(angles)]) * radius
        profile[1:4, 2] *= 0.84
        ends = []
        for side in (-1, 1):
            end = profile + [side * w / 2, 0, 0]
            ends.append(end)
            inner = profile * 0.70 + [side * (w / 2 - 0.006), 0, 0]
            for i in range(8):
                g.face([end[i - 1], end[i], inner[i], inner[i - 1]], OAK, [side, 0, 0])
            g.face(inner, CUT, [side, 0, 0])
        a, b = ends
        for i in range(8):
            g.face([a[i - 1], a[i], b[i], b[i - 1]], OAK, profile[i])
    elif "Board" in name:
        bevel = rng.uniform(0.09, 0.21) * w
        a = w / 2
        b = h / 2
        outline = [
            (-a, -b),
            (a, -b),
            (a, b - bevel),
            (a - bevel, b),
            (-a + bevel, b),
            (-a, b - bevel),
        ]
        for s in (-1, 1):
            g.face([(u, v, s * d / 2) for u, v in outline], OAK, [0, 0, s])
        for i, (u, v) in enumerate(outline):
            q, r = outline[i - 1]
            g.face(
                [(q, r, -d / 2), (u, v, -d / 2), (u, v, d / 2), (q, r, d / 2)],
                OAK,
                [v - r, q - u, 0],
            )
    elif "Leaf" in name:
        count = round(w / 0.14)
        for i in range(count):
            ht = h * rng.uniform(0.976, 1)
            box(
                ((i + 0.5 - count / 2) * w / count, (ht - h) / 2, 0),
                (0.96 * w / count, ht, d * 0.65),
                CUT if i % 4 == 3 else OAK,
                0,
            )
        for s in (-1, 1):
            for f in (-0.32, 0.32):
                box((0, h * f, s * d * 0.375), (w, 0.066, d * 0.12), DARK, 0.003)
                box((-0.32 * w, h * f, s * d * 0.46), (0.36 * w, 0.042, d * 0.06), IRON)
            box((0.35 * w, 0, s * d * 0.395), (0.045, 0.15, 0.13 * d), IRON, 0.003)
    elif "Glass" in name:
        box((0, 0, 0), (w, h, d * 0.84), OAK)
        for s in (-1, 1):
            box((0, 0, s * 0.46 * d), (0.023, h, d * 0.08), CUT)
            box((0, h * 0.115, s * 0.46 * d), (w, 0.025, d * 0.08), CUT)
    elif "Post" in name and "Cap" not in name:
        box((0, 0, 0), (0.92 * w, h, 0.92 * d), OAK, 0.007)
        box((0, h * 0.393, 0), (w, 0.042, d), DARK)
        box((0, -h * 0.421, 0), (w, h * 0.158, d), DARK)
    elif "Body" in name:
        count = round(h / 0.19)
        for i in range(count):
            box(
                (0, (i + 0.5 - count / 2) * h / count, 0),
                (w, h / count, d),
                OAK,
                0.014,
            )
    elif "Foundation" in name or "Stone" in name or "Chimney" in name:
        count = max(1, round(h / 0.22))
        for i in range(count):
            box((0, (i + 0.5 - count / 2) * h / count, 0), (w, h / count, d), OAK, 0.021)
    elif name.endswith(("Roof", "Deck", "Back", "SideWallE", "SideWallW")):
        count = round(w / 0.2)
        for i in range(count):
            box(
                ((i + 0.5 - count / 2) * w / count, 0, 0),
                (w / count, h, d),
                DARK if i % 4 == 3 else OAK,
                0.006,
            )
    elif "PostCap" in name:
        box((0, -0.35 * h, 0), (w, 0.3 * h, d), DARK, 0.007)
        box((0, 0.15 * h, 0), (0.91 * w, 0.7 * h, 0.91 * d), CUT, 0.018)
    else:
        box((0, 0, 0), (w, h, d), OAK, 0.007)
    for faces in g.current.values():
        for i, f in enumerate(faces):
            faces[i] = f @ basis + center
