"""Small forest assemblies. Coordinates use the source nodes' local axes."""

from math import cos, sin, tau
from random import Random

import numpy as np

BARK = "wood:664b39"
PALE = "wood:d3cdb3"
CUT = "wood:b18b57"
SOIL = "earth:675440"
STONE = "rock:737369"
MOSS = "leaf:798249"
LEAF = "leaf:617540"
PINE = "leaf:365744"
SHADE = "leaf:283f37"
TIP = "leaf:527053"
UP = np.array([0.0, 1.0, 0.0])


def direction(t):
    return np.array([cos(t), 0.0, sin(t)])


def build(g, name, lo, hi):
    key, level = name.rsplit("_LOD", 1)
    near = level == "0"
    rand = Random(key)
    rnd = rand.uniform

    def limb(a, b, r, s, color=BARK):
        v = np.subtract(b, a)
        h = np.linalg.norm(v)
        g.lathe(np.asarray(a), [(0, 0), (r, 0), (s, h), (0, h)], color, 6 if near else 4, v / h)

    def mass(center, size, color, cap=None):
        # Offset the upper and lower rings to break up parallel facet edges.
        n = 7 if near else 5
        a = np.array(center)
        r = np.array(size)
        phase = rnd(0, tau)
        rings = []
        for y, w in [(-0.54, 0.87), (0.35, 0.99)] if near else [(0, 1)]:
            rings.append(
                [
                    a
                    + r
                    * (
                        direction(phase + i * tau / n + y * 0.38) * w * rnd(0.79, 1.19)
                        + UP * (y + rnd(-0.19, 0.19))
                    )
                    for i in range(n)
                ]
            )
        bottom = a - UP * r
        top = a + UP * r + direction(phase) * r * 0.23
        for i in range(n):
            g.face([bottom, rings[0][i - 1], rings[0][i]], color, -UP)
            g.face([top, rings[-1][i], rings[-1][i - 1]], cap or color, UP)
            if near:
                b, t = rings
                normal = b[i] + t[i - 1] - 2 * a
                g.face([b[i - 1], b[i], t[i]], color, normal)
                g.face([b[i - 1], t[i], t[i - 1]], cap if cap and i % 3 == 0 else color, normal)

    def tree(x, z, h, birch=False):
        root = np.array([x, 0, z])
        axis = UP * h + direction(rnd(0, tau)) * h * 0.072
        limb(root, root + axis, h * 0.019, h * 0.004, PALE if birch else BARK)
        if birch:
            if near:
                for j in range(10):
                    f = 0.05 + j * 0.052
                    g.tube(
                        root + axis * f,
                        root + axis * (f + 0.005),
                        h * (0.0196 - 0.015 * f),
                        BARK,
                        6,
                    )
            for i in range(10 if near else 6):
                f = 0.4 + i * (0.047 if near else 0.08)
                a = root + axis * f
                b = a + (direction(i * 2.4) * rnd(0.095, 0.17) + UP * 0.17) * h
                limb(a, b, h * 0.009, 0.019)
                mass(b, np.array([0.135, 0.16, 0.12]) * h, LEAF, MOSS)
                if near:
                    mass(
                        b + UP * h * 0.065 + direction(i * 2.4) * h * 0.075,
                        np.array([0.085, 0.106, 0.08]) * h,
                        LEAF,
                        MOSS,
                    )
            return
        phase = rnd(0, tau)
        for i in range(28 if near else 13):
            f = 0.29 + 0.7 * i / (28 if near else 13)
            a = root + axis * f
            u = direction(phase + 2.4 * i)
            v = np.cross(UP, u)
            length = (1.15 - f) * rnd(0.17, 0.24) * h
            b = a + (u - UP * 0.31) * length
            if near:
                limb(a, b, 0.042, 0.013)
            # Swept fans with a high central rib and paired pendant tips.
            for j in range(3 if near else 1):
                q = a + (b - a) * j * 0.26
                w = length * (0.34 if near else 0.73) * (1 - j * 0.16)
                end = q + (u * 0.73 - UP * 0.33) * length
                peak = q + UP * w * 0.96
                ring = [
                    q - u * w * 0.54,
                    q + v * w + u * w * 0.8 - UP * w * 0.62,
                    end - v * w * 0.12,
                    q - v * w + u * w * 0.58 - UP * w * 0.51,
                ]
                for k in range(4):
                    g.face(
                        [peak, ring[k - 1], ring[k]], TIP if f > 0.75 or i % 6 == 0 else PINE, UP
                    )
                    g.face([q - UP * w * 0.6, ring[k - 1], ring[k]], SHADE, -UP)
        mass(root + axis, (0.32, 0.66, 0.29), PINE, TIP)

    if key.startswith(("Pine", "Birch", "ForestOccluder")):
        for i in range(3):
            mixed = key.startswith("ForestOccluder")
            x, z = (
                ((i - 1) * 1.95, rnd(-0.69, 0.69)) if mixed else (rnd(-0.61, 0.61), (i - 1) * 1.45)
            )
            tree(
                x,
                z,
                rnd(5.2, 8.3),
                key.startswith("Birch") or (mixed and i == (0 if "Left" in key else 2)),
            )
            if near:
                for j in range(4):
                    mass(
                        [x + rnd(-0.6, 0.6), 0.33, z + rnd(-0.6, 0.6)],
                        (0.56, 0.51, 0.49),
                        LEAF,
                        MOSS,
                    )
    elif key.startswith("Distant"):
        for i in range(18):
            a = np.array([i * 0.94, 0, rnd(-0.42, 0.42)])
            h = rnd(3.3, 6.6)
            c = PINE if i % 3 == 0 else SHADE
            if i % 4 == 1:
                mass(a + UP * h * 0.48, (1.6, h * 0.5, 1.28), c)
            else:
                for j in range(3 if near else 1):
                    r = 1.31 - j * 0.21
                    g.lathe(
                        a,
                        [(0, 0), (r, h * j * 0.24), (0, h * (0.58 + j * 0.23 if near else 1))],
                        c,
                        6,
                    )
    elif key.startswith(("ForestBank", "Understory")):
        side = 1 if "Right" in key else -1
        for i in range(9):
            z = i * 1.1
            h = rnd(0.86, 1.35)
            mass((side, 0.23, z), (0.78, h, 1.4), SOIL, MOSS)
            if near or "Understory" in key:
                a = np.array([side * 0.87, h * 0.86, z])
                b = np.array([side * 0.43, h * 0.52, z + 0.25])
                limb(a, b, 0.132, 0.087)
                for k in (-1, 1):
                    limb(b, (side * 0.19, 0.01, z + k * 0.44), 0.09, 0.022)
                if "Understory" in key:
                    mass((side * 0.67, h + 0.15, z), (0.55, rnd(0.34, 0.79), 0.74), LEAF, MOSS)
    elif key.startswith("Mossy"):
        for i in range(11 if near else 5):
            r = rnd(0.56, 0.94) if i < 3 else rnd(0.18, 0.42)
            mass(
                (i - 1 if i < 3 else rnd(-1.6, 1.6), 0.18, rnd(-0.58, 0.58)),
                (r, r * 0.83, r * 0.82),
                STONE,
                MOSS,
            )
    elif key.startswith("Fallen"):
        # Original log parent rotates +Z up and +Y along the ground.
        for i in range(3):
            a = np.array([i * 0.69, rnd(-2.6, -1.7), 0.28])
            b = np.array([i * 0.68 + rnd(-0.27, 0.31), rnd(1.37, 3.1), 0.29])
            r = 0.31 - i * 0.045
            limb(a, b, r, r * 0.79)
            for p, s, d in [(a, r, -1), (b, r * 0.79, 1)]:
                limb(p, p + UP * d * 0.026, s * 0.87, s * 0.86, CUT)
            for j in range(6 if near else 2):
                q = a + (b - a) * rnd(0.12, 0.86)
                mass(q + [0, 0, r * 0.76], (0.18, 0.44, 0.095), MOSS)
                if j % 2 == 0:
                    limb(q, q + [0.35, 0.17, 0.43], 0.081, 0.039)
    elif key.startswith("Crooked"):
        limb((0, 0, 0), (0.09, 1, 0), 0.52, 0.38)
        limb((0.09, 1, 0), (0.09, 1.032, 0), 0.34, 0.34, CUT)
        limb((0.18, 0.54, 0), (0.85, 1.38, 0.14), 0.19, 0.124)
        limb((0.85, 1.38, 0.14), (1.14, 1.58, 0.27), 0.127, 0.074)
        for j in range(7):
            u = direction(j * tau / 7)
            limb(UP * 0.45 + u * 0.24, u * 0.79, 0.165, 0.058)
            if near:
                mass(u * 0.38 + UP * 0.19, (0.24, 0.23, 0.25), MOSS)
    elif key.startswith("Branch"):
        points = [
            (0, 0, 0),
            (0.09, 1.42, 0.41),
            (0.2, 2.52, 1.48),
            (0.26, 3.29, 1.14),
            (0.22, 3.18, 0.78),
        ]
        for i in range(4):
            limb(points[i], points[i + 1], 0.097 - 0.018 * i, 0.081 - 0.018 * i)
        for i in range(5):
            q = np.array(points[2 + i % 2])
            p = q + direction(i * 2.4) * 0.36 + UP * 0.39
            limb(q, p, 0.034, 0.014)
            mass(p, (0.17, 0.23, 0.22), LEAF, MOSS)
    elif key.startswith("SideGate"):
        for s in (-1, 1):
            g.box((0, 1.14, s * 0.94), (0.22, 2.28, 0.22), BARK, 0.018)
            g.box((0, 2.31, s * 0.94), (0.29, 0.089, 0.29), CUT, 0.012)
            for i in range(3):
                mass((rnd(-0.34, 0.34), 0.14, s * rnd(0.81, 1.12)), (0.39, 0.28, 0.31), STONE, MOSS)
        g.box((0, 2.18, 0), (0.18, 0.16, 2.05), BARK, 0.012)
        for z in (-0.58, 0.58):
            g.tube((0, 1.94, z), (0, 2.13, z), 0.023, BARK, 6)
        g.box((0, 1.85, 0), (0.09, 0.24, 1.47), CUT, 0.012)
        for z in (-0.61, 0.61):
            g.tube((-0.055, 1.85, z), (0.055, 1.85, z), 0.024, "metal:56524b", 6)
    else:
        raise ValueError(name)
