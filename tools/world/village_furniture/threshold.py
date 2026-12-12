"""Dark forest threshold. Keep trunk lean, split root silhouettes and a broken tree line."""

from math import cos, sin, tau
from random import Random

import numpy as np

Y = np.array([0.0, 1.0, 0.0])
BARK = "wood:533e31"
RIDGE = "wood:624735"
LEAF = "leaf:344c41"
TIP = "leaf:51684a"
MOSS = "leaf:68754e"
CUT = "wood:b58b5e"


def direction(t):
    return np.array([cos(t), 0.0, sin(t)])


def build(g, name, tri):
    rng = Random(name)
    u = rng.uniform
    pts = np.unique(tri.reshape(-1, 3), axis=0)
    center = pts.mean(0)
    span = np.ptp(pts, axis=0)

    def shoot(a, b, r, s, color=BARK, n=5):
        h = np.linalg.norm(b - a)
        g.lathe(a, [(0, 0), (r, 0), (s, h), (0, h)], color, n, (b - a) / h)

    def cluster(c, scale, body, cap, n=6):
        # Shift the upper ring to make the outside read in grazing light.
        phase = u(0, tau)
        skirt = []
        top = []
        for i in range(n):
            t = phase + i * tau / n
            skirt.append(c + scale * (direction(t) * u(0.81, 1.14) - Y * u(0.09, 0.46)))
            top.append(c + scale * (direction(t + 0.25) * u(0.54, 0.84) + Y * u(0.34, 0.77)))
        peak = c + scale * (Y * 0.94 + direction(phase) * 0.24)
        for i in range(n):
            a, b = skirt[i - 1], skirt[i]
            d, e = top[i - 1], top[i]
            g.face([a, b, c - Y * scale[1] * 0.83], body, -Y)
            g.face([a, b, e, d], body, a + b - c * 2)
            g.face([d, e, peak], cap, Y)

    if name.endswith("_Crown"):
        cluster(np.zeros(3), np.array([0.85, 0.88, 0.86]), LEAF, TIP)
        for i in range(7):
            v = direction(i * 2.4)
            c = v * u(0.57, 0.84) + Y * u(-0.33, 0.33)
            cluster(c, np.array([0.51, 0.59, 0.56]) * u(0.79, 1.11), LEAF, TIP, 5)
            if i % 2:
                cluster(c + v * 0.31 - Y * 0.26, np.array([0.33, 0.38, 0.32]), LEAF, TIP, 4)
        return
    if name.startswith("KaraMass"):
        # Retain the irregular outline at ground level. Seed paired spruce
        # whorls on the upper surface, including the distant ravine rim.
        for f in tri:
            g.current[LEAF].append(f)
        count = 9 if "Far" in name else 13
        tips = pts[np.argsort(-pts[:, 1])[:count]]
        for j, pt in enumerate(tips):
            base = pt * 0.82 + center * 0.18
            h = span[1] * u(0.20, 0.42)
            r = min(span[0], span[2]) * u(0.094, 0.16)
            for k in range(2):
                start = base + Y * (0.37 * k * h)
                t = j * 0.618 + k * 0.51
                rim = [
                    start
                    + direction(t + i * tau / 6) * r * (1 - 0.28 * k) * u(0.84, 1.05)
                    - Y * h * 0.105 * (i % 2)
                    for i in range(6)
                ]
                tip = start + Y * 0.64 * h + direction(t) * r * 0.17
                for i in range(6):
                    a, b = rim[i - 1], rim[i]
                    g.face([a, b, tip], TIP if k and i % 3 == 0 else LEAF, a + b - 2 * start)
                    g.face([a, b, start + Y * 0.04 * h], LEAF, -Y)
        return
    if name.startswith("KaraRoot"):
        phase = u(0, tau)
        cluster(np.zeros(3), np.array([0.61, 0.91, 0.68]), BARK, MOSS, 9)
        for i in range(7):
            v = direction(phase + i * tau / 7)
            w = np.cross(Y, v)
            a = Y * u(0.38, 0.60) + v * 0.16
            b = v * 0.64 + w * u(-0.28, 0.28) + Y * u(-0.04, 0.21)
            c = v * u(0.93, 1.28) - Y * u(0.27, 0.58)
            shoot(a, b, 0.24, 0.135)
            shoot(b, c, 0.146, 0.041)
            shoot(b, c + w * u(0.24, 0.54) + Y * 0.09, 0.078, 0.018, RIDGE)
        return
    if name.startswith("KaraStone"):
        cluster(np.zeros(3), np.array([1.0, 1.0, 1.0]), "stone:787468", MOSS, 9)
        for i in range(4):
            cluster(
                0.55 * direction(2.4 * i) + Y * 0.49, np.array([0.39, 0.15, 0.37]), MOSS, MOSS, 5
            )
        return

    # These are regular end rings with a baked lean. Recover their centres
    # rather than treating each pole as vertical.
    order = np.argsort(pts[:, span.argmax()])
    a, b = (pts[q].mean(0) for q in np.split(order, 2))
    r = np.linalg.norm(pts[order[0]] - a)
    s = np.linalg.norm(pts[order[-1]] - b)
    if s > r:
        a, b, r, s = b, a, s, r
    axis = b - a
    h = np.linalg.norm(axis)
    axis = axis / h
    first = np.cross(axis, Y if abs(axis[1]) < 0.9 else np.array([1.0, 0.0, 0.0]))
    first /= np.linalg.norm(first)
    second = np.cross(axis, first)

    def side(t):
        return cos(t) * first + sin(t) * second

    if name.startswith("FallenLog"):
        shoot(a, b, r, s, BARK, 11)
        for i in range(7):
            v = side(tau * i / 7)
            shoot(
                a + r * 0.91 * v,
                b + s * 0.91 * v,
                r * 0.136,
                s * 0.096,
                MOSS if v[1] > 0.62 else RIDGE,
            )
        for start, d, rad in [(a, -axis, r), (b, axis, s)]:
            for j, (scale, color) in enumerate(
                [(0.83, CUT), (0.59, RIDGE), (0.47, CUT), (0.16, RIDGE)]
            ):
                g.tube(start + d * 0.001 * j, start + d * 0.001 * (j + 1), rad * scale, color, 10)
        return
    if name.startswith("KaraGesture"):
        mid = (a + b) * 0.5 + first * r * 0.54
        shoot(a, mid, r, r * 0.79, BARK, 8)
        shoot(mid, b, r * 0.81, s, BARK, 8)
        shoot(mid, mid + second * r * 1.6 + axis * h * 0.18, 0.44 * r, 0.12 * r, RIDGE)
        return
    g.lathe(
        a,
        [(0, 0), (r * 1.14, 0), (r * 0.94, h * 0.077), (r * 0.73, h * 0.53), (s, h), (0, h)],
        BARK,
        8,
        axis,
    )
    for i in range(5):
        v = side(tau * i / 5)
        shoot(
            a + axis * h * 0.065 + v * r * 0.73,
            a + axis * r * 0.2 + v * r * 1.33,
            r * 0.236,
            r * 0.114,
            RIDGE,
        )
        base = a + axis * h * (0.49 + i * 0.106)
        shoot(base, base + v * r * u(1.33, 2.1) + axis * h * u(0.03, 0.065), r * 0.19, r * 0.061)
