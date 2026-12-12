"""Kara woodland details. Keep individual sockets for the existing placed branches."""

import random
import re
from math import cos, sin, tau

import numpy as np

PINE = ("leaf:2e4539", "leaf:425f48", "leaf:607953")
BIRCH = ("leaf:51683c", "leaf:758843", "leaf:99a957")
FAR = ("leaf:364a43", "leaf:465e52", "leaf:536f5d")
MOSS = ("leaf:514f33", "leaf:657043", "leaf:879052")
SOIL = ("soil:40372d", "soil:584631", "soil:68603a")
BARK = ("wood:503929", "wood:694b36")
WHITE = ("wood:494137", "wood:d9cfb0")
CUT = ("wood:8e623b", "wood:c39863", "wood:d9b778")
Y = np.array([0.0, 1.0, 0.0])


def build(g, name, lo, hi):
    rng = random.Random(name)
    u = rng.uniform

    def has(*tags):
        return any(t in name for t in tags)

    side = -1 if "Right" in name else 1
    match = re.search(r"_(\d+)", name)
    idx = int(match[1]) if match else 0
    far = has("Distant")
    birch = has("Birch") and not has("Spruce")
    palette = FAR if far else BIRCH if birch or has("MixedTreeCluster_Right") else PINE

    def radial(a):
        return np.array([cos(a), 0, sin(a)])

    def lump(c, size, pal, n=6, point=0.36):
        # Uneven cross sections with a consistent sheltered underside.
        c = np.array(c)
        size = np.array(size)
        phase = u(0, tau)
        last = None
        for j, (y, r) in enumerate([(-0.72, 0.47), (-0.13, 1), (0.62, point)]):
            ring = []
            for i in range(n):
                v = radial(phase + tau * i / n + u(-0.12, 0.12)) * r * u(0.77, 1.21)
                ring.append(c + size * (v + Y * (y + u(-0.12, 0.12))))
            for i in range(n):
                a, b = ring[i - 1], ring[i]
                if not j:
                    g.face([a, b, c - Y * size], pal[0], -Y)
                else:
                    d, e = last[i - 1], last[i]
                    outward = (a + b + d + e) / 4 - c
                    col = pal[min(j, len(pal) - 1)] if rng.random() > 0.3 else pal[j - 1]
                    g.face([a, b, d], col, outward)
                    g.face([b, e, d], col, outward)
                if j == 2:
                    g.face([a, b, c + size * (Y + 0.12 * radial(phase))], pal[-1], Y)
            last = ring

    def stem(a, b, r, s, col, n=6):
        a, b = np.array(a), np.array(b)
        v = b - a
        length = np.linalg.norm(v)
        g.lathe(a, [(0, 0), (r, 0), (s, length), (0, length)], col, n, v / length)

    if has("NeedleTier"):
        for i in range(8):
            v = radial(i * tau / 8 + u(-0.15, 0.15))
            w = np.cross(v, Y)
            base = Y * u(0.37, 0.6)
            tip = v * u(0.78, 1.17) - Y * u(0.21, 0.41)
            left, right = 0.52 * v - 0.31 * w, 0.52 * v + 0.31 * w
            spine = 0.49 * v + 0.29 * Y
            for wing in [left, right]:
                g.face([wing, tip, spine], PINE[1], Y)
                g.face([wing, base, spine], PINE[2], Y)
                g.face([wing, base, tip], PINE[0], -Y)
    elif has(
        "Horizon",
        "Profile",
        "DeepCanopy",
        "Crown",
        "Spray",
        "MidCanopy",
        "CanopyFork",
        "Understory",
    ) and not has("Moss"):
        light = has("CrownLight")
        if light:
            palette = ("leaf:758843", "leaf:99a957", "leaf:afba69")
        if has("Understory") and not far:
            palette = BIRCH
        count = 4 if far else 7
        pointed = has("Pine", "Tall")
        lump((0, 0, 0), (0.66, 0.93, 0.68), palette, 7, 0.2 if pointed else 0.56)
        for i in range(count):
            angle = tau * i / count
            scale = u(0.39, 0.66)
            c = radial(angle) * u(0.41, 0.69) + Y * u(-0.33, 0.32)
            lump(
                c,
                (scale, scale * (1.55 if pointed else 0.91), scale),
                palette,
                4 if far else 5,
                0.16 if pointed else 0.6,
            )
            if birch and not far:
                lump(c + 0.25 * radial(angle) - Y * 0.33, (0.23, 0.41, 0.19), palette, 4, 0.65)
    elif has("Stone_"):
        lump((0, 0, 0), (1, 1, 1), ("rock:4a4941", "rock:696659", "rock:817d69"), 8, 0.67)
        for i in range(4):
            lump(0.44 * radial(i * 1.6) + Y * u(0.58, 0.68), (0.42, 0.18, 0.38), MOSS[1:], 5)
    elif has("RootFlare"):
        for i in range(7):
            v = radial(tau * i / 7)
            mid = 0.46 * v + Y * u(0.06, 0.18)
            stem(0.29 * Y, mid, 0.18, 0.104, BARK[0])
            stem(mid, v * u(0.83, 1.23), 0.114, 0.029, BARK[1])
    elif has("RootFork", "RootTangle", "ExposedRoot", "RootFinger"):
        p = np.array([-side, 0.14, -0.38])
        for i in range(4):
            q = np.array([side * (-0.55 + 0.5 * i), u(0.09, 0.29) if i < 3 else 0, u(-0.16, 0.22)])
            stem(p, q, 0.17 - i * 0.031, 0.13 - i * 0.031, BARK[i % 2])
            stem(q, q + (0.27 * side, -0.11, 0.57 * (-1) ** i), 0.079, 0.012, BARK[0], 5)
            p = q
    elif has("Main_Bark"):
        g.lathe(
            np.zeros(3), [(0, 0), (0.76, 0), (0.63, 0.28), (0.56, 1.12), (0, 1.12)], BARK[1], 12
        )
        for i in range(12):
            v = radial(i * tau / 12)
            stem(v * 0.655, v * 0.525 + Y * u(0.81, 1.18), 0.103, 0.054, BARK[i % 2], 5)
    elif has("CutTop", "CutEnd"):
        axis = (
            Y
            if has("CutTop")
            else np.array([(1, 0.1, -0.2), (0.8, 0.1, -0.6), (0.5, 0.05, 0.9)][idx])
        )
        axis = axis / np.linalg.norm(axis)
        if has("CutEnd") and not has("_Far"):
            axis = -axis
        for i, r in enumerate([1, 0.84, 0.72, 0.52, 0.45, 0.27, 0.21]):
            g.lathe(
                axis * i * 0.008,
                [(0, 0), (r, 0), (r, 0.145), (0, 0.145)],
                CUT[i % 2 if i < 2 else 1 + i % 2],
                13,
                axis,
            )
    elif has("BarkLog"):
        axis = np.array([(1, 0.09, -0.24), (0.8, 0.11, -0.61), (0.51, 0.04, 0.89)][idx])
        stem(-axis, axis, 0.19, 0.133, BARK[1], 12)
        for i in range(8):
            v = Y * cos(i * tau / 8) + np.cross(axis, Y) * sin(i * tau / 8)
            stem(0.174 * v - 0.98 * axis, 0.127 * v + 0.98 * axis, 0.025, 0.014, BARK[0], 4)
    elif has("Trunk", "BarkSegment", "Branch", "Bough", "Brace", "Limb", "Deadwood", "BarkMark"):
        v = Y
        r = 0.064
        if has("PaleTrunk"):
            v = [(-0.06, 1, 0.02), (-0.02, 1, 0.1), (-0.1, 1, -0.1), (0.1, 1, 0.1)][idx]
        elif has("BarkSegment"):
            v = [
                (0.2, 1, -0.1),
                (0.3, 1, 0.1),
                (0.5, 0.8, 0.3),
                (-0.7, 0.6, 0.4),
                (0.9, 0.3, -0.4),
            ][idx]
            r = [0.12, 0.095, 0.075, 0.065, 0.057][idx]
        elif has("Bough", "FineBranch", "BrokenBranch"):
            v = (side, 0.8, -0.17 if idx == 2 else 0.5)
            if has("SideBough"):
                v = (-1 if idx == 0 else 1, 0.4, 0.11 if idx == 2 else 0.74)
            elif has("FineBranch"):
                v = ((-1) ** idx, 0.88, 0.4)
        elif has("Mixed") and has("Trunk") and not has("Spruce"):
            v = (
                [(-0.03, 1, -0.08), (0.1, 1, 0.1), (-0.2, 1, 0.2)]
                if side == 1
                else [(-0.1, 1, -0.1), (0.1, 1, -0.2), (0.1, 1, 0.1)]
            )[idx]
        elif has("Fap") and has("Branch"):
            v = (1, 0, 0)
        elif has("FarTrunk"):
            v = (0.063 * (-1) ** idx, 1, 0)
        v = np.asarray(v)
        pal = WHITE if birch else BARK
        if has("BarkMark"):
            pal = (WHITE[0], WHITE[0])
        if has("Trunk") and birch:
            g.lathe(
                np.zeros(3),
                [(0, 0), (0.078, 0), (0.069, 0.17), (0.04, 1), (0, 1)],
                pal[1],
                9,
                v / np.linalg.norm(v),
            )
            for i in range(9):
                t = 0.05 + 0.096 * i
                d = radial(i * 2.4)
                p = t * v / np.linalg.norm(v) + (0.074 - 0.034 * t) * d
                stem(p, p + 0.036 * np.cross(Y, d), 0.009, 0.003, pal[0], 4)
        else:
            mid = 0.48 * v + 0.018 * radial(u(0, tau))
            stem(np.zeros(3), mid, r, r * 0.79, pal[1])
            stem(mid, v, r * 0.81, r * 0.49, pal[1])
    else:
        moss = has("Moss", "ContactLobe")
        pal = MOSS if moss else SOIL
        lump((0, 0, 0), (1, 0.58, 0.97), pal, 8, 0.52)
        for i in range(5):
            c = 0.69 * radial(i * tau / 5) + Y * u(-0.09, 0.21)
            lump(c, (0.41, u(0.19, 0.37), 0.39), pal, 5, 0.65)
        if not moss:
            for i in range(12):
                v = radial(i * 2.4)
                p = 0.7 * v + 0.24 * Y
                w = np.cross(Y, v) * 0.042
                tri = [p + w, p - w, p + 0.28 * Y + v * u(0.1, 0.24)]
                g.face(tri, MOSS[1], v)
                g.face(tri, MOSS[1], -v)
