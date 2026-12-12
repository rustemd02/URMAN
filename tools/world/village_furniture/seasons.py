"""Seasonal tree, understory and deadwood meshes. Keep the original skeletal branch junctions."""

from math import cos, sin, tau
from random import Random

import numpy as np

Y = np.array([0.0, 1.0, 0.0])
BASE = "leaf:627646"
LIGHT = "leaf:8b994a"
SNOW = "snow:e2e7dd"
BARK = "wood:534234"


def radial(t):
    return np.array([cos(t), 0, sin(t)])


def build(g, name, tri):
    rng = Random(name.replace("Far", "").replace("Light", ""))
    u = rng.uniform
    pts = tri.reshape(-1, 3)
    lo, hi = pts.min(0), pts.max(0)
    size = hi - lo
    far = "WinterFar" in name
    mid = "WinterLight" in name
    winter = "Winter" in name

    def double(poly, c):
        g.current[c].extend([np.array(poly), np.array(poly[::-1])])

    def pod(center, r, n, col, top):
        # Chipped, flattened undersides with broken highlights along the rim.
        center = np.array(center)
        r = np.array(r)
        phase = u(0, tau)
        rings = []
        for y, s in [(-0.45, 0.81), (0.25, 1), (0.8, 0.62)]:
            ring = [
                center
                + r * (Y * (y + u(-0.1, 0.1)) + radial(phase + i * tau / n) * s * u(0.78, 1.15))
                for i in range(n)
            ]
            if rings:
                for i in range(n):
                    a, b = rings[-1][i - 1], rings[-1][i]
                    d, e = ring[i - 1], ring[i]
                    g.face(
                        [a, b, e, d],
                        top if y > 0.5 and rng.random() < 0.66 else col,
                        (a + b + d + e) / 4 - center,
                    )
            rings.append(ring)
        for i in range(n):
            g.face([rings[0][i - 1], rings[0][i], center - Y * r * 0.79], col, -Y)
            g.face([rings[-1][i - 1], rings[-1][i], center + Y * r], top, Y)

    def keep():
        g.current[BASE].extend(tri.copy())

    if "_Needles" in name or "_Tier" in name:
        tiers = (6 if far else 9 if mid else 12) if winter else (3 if "Spruce" in name else 2)
        # A fan carries a ridge and two serrated drooping tips. Sparse at distance.
        count = (5 if far else 7 if mid else 10) if winter else 10
        for j in range(tiers):
            y = j / tiers
            for i in range(count):
                d = radial(tau * i / count + j * 2.4 + u(-0.14, 0.14))
                width = np.cross(Y, d)
                h = (y + u(-0.32, 0.32) / tiers) * 3
                r = (1 - 0.84 * y) * u(0.75, 1.19)
                base = Y * h
                for piece in range(1 if far or mid else 3):
                    a = base + (d - 0.32 * Y) * r * piece * 0.24
                    q = r * (1 - 0.23 * piece)
                    tip = a + (d - Y * u(0.29, 0.55)) * q
                    ridge = a + (0.44 * d + 0.12 * Y) * q
                    for sign in (-1, 1):
                        flank = a + (0.56 * d - 0.21 * Y + sign * 0.48 * width) * q
                        color = (
                            BASE if i == 0 and piece == 0 or not winter or u(0, 1) < 0.45 else SNOW
                        )
                        g.face([a, ridge, flank], color, Y)
                        g.face([tip, ridge, flank], color, Y)
                        g.face([a, tip, flank], BASE, -Y)
        return
    if winter and name.endswith("_Trunk") and "Spruce" not in name:
        keep()
        # A thin ribbon of frost on upward bark faces, leaving the underside exposed.
        edges = tri[:, 1:] - tri[:, :1]
        normals = np.cross(edges[:, 0], edges[:, 1])
        lengths = np.linalg.norm(normals, axis=1)
        upfaces = np.where(normals[:, 1] > 0.51 * lengths)[0]
        for j in upfaces[:: 9 if far else 5]:
            t = tri[j]
            n = normals[j] / lengths[j]
            p = t.mean(0)
            q = p + n * min(0.012, lengths[j] ** 0.5 * 0.07)
            for i in range(3):
                g.current[SNOW].append(np.array([t[i - 1], t[i], q]))
        # Small forks bend down in the willow and birch, rise in the maple and linden.
        hanging = "Willow" in name or "Birch" in name
        for i in range(6 if far else 14 if mid else 34):
            d = radial(i * 2.4)
            rank = np.sum((pts - (lo + hi) / 2) / size * (d + Y * (0.3 + i % 7 * 0.25)), axis=1)
            a = pts[np.argmax(rank)]
            v = (0.026 * d + Y * (-0.066 if hanging else 0.047)) * size[1]
            b = a + 0.49 * v
            c = b + 0.53 * v + size[1] * 0.015 * radial(i)
            w = np.cross(Y, d) * (0.0029 * size[1])
            double([a - w, a + w, b + 0.63 * w, b - 0.63 * w], BASE)
            double([b - 0.63 * w, b + 0.63 * w, c], BASE)
            if not far:
                double([b - 0.51 * w, b + 0.51 * w, c + 0.28 * v + 5 * w], BASE)
        return
    if name.endswith(("_Snow", "_Berries")):
        keep()
        if far:
            return
        # Small surface accents on the existing clusters.
        for t in tri[::10]:
            p = t.mean(0)
            if name.endswith("_Berries"):
                pod(p, (0.026, 0.03, 0.026), 4, "leaf:833729", "leaf:bf5435")
            else:
                r = min(0.072, np.linalg.norm(t[1] - t[0]) * 0.42)
                if r > 0.002:
                    pod(p, (r, 0.45 * r, r), 4, BASE, SNOW)
        return
    if "Birch_" in name and "_Canopy" in name:
        keep()
        # Anchor hanging leaf sprays to the undersides of existing leaf clusters.
        for t in tri[::31]:
            a = t.mean(0)
            if a[1] > lo[1] + size[1] * 0.65:
                continue
            direction = radial(u(0, tau))
            for j in range(4):
                b = a + direction * 0.026 - Y * u(0.048, 0.089)
                wing = np.cross(Y, direction) * 0.042
                double([a, b + wing, b - Y * 0.042, b - wing], LIGHT if j % 2 else BASE)
                a = b
        return
    if "_Canopy" in name or "_Lobe" in name:
        birch = "Birch" in name
        pod([0, 0, 0], (0.76, 0.88, 0.79), 8, BASE, LIGHT)
        for i in range(16 if birch else 11):
            a = radial(2.4 * i)
            t = (i % 5) / 5
            p = a * (0.8 - 0.49 * t) + Y * (1.51 * t - 0.54)
            pod(p, (0.4, 0.51, 0.4), 5, BASE, LIGHT)
            # Hanging leaflets break up the outer contour.
            for j in range(4):
                v = radial(i + j * 2.4)
                start = p + 0.27 * v
                end = start + 0.15 * v - Y * u(0.2, 0.52)
                w = np.cross(Y, v) * 0.091
                double([start, end + w * 0.4, end - Y * 0.13, end - w], LIGHT if j % 2 else BASE)
        return
    if name.startswith(("Sedge", "Grass", "Fern")):
        stem = pts[pts[:, 1] < lo[1] + 0.05 * size[1]].mean(0)
        end = pts[pts[:, 1] > hi[1] - 0.06 * size[1]].mean(0)
        d = end - stem
        d[1] = 0
        angle = np.arctan2(d[2], d[0])
        fern = name.startswith("Fern")
        for b in range(1 if fern else 3):
            v = radial(angle + (0.17 * b * (-1) ** b))
            w = np.cross(Y, v)
            h = u(0.68, 1)
            n = 8 if fern else 3
            last = np.zeros(3)
            for i in range(1, n + 1):
                t = i / n
                tip = (t * v + Y * sin(1.74 * t)) * h
                a = w * (0.014 if fern else 0.046)
                double([last - a, last + a, tip + a * 0.68, tip - a * 0.68], BASE)
                if fern:
                    for side in (-1, 1):
                        q = tip + side * w * (0.26 - 0.2 * t) + 0.16 * v
                        double([last, tip, q, q - 0.074 * v], LIGHT if i > 5 else BASE)
                last = tip
        return
    if name.startswith("MossStone"):
        if name.endswith("Stone"):
            pod([0, 0, 0], (1, 1, 1), 9, BASE, "stone:807f6d")
        else:
            for i in range(9):
                pod(radial(i * 2.4) * 0.58, (0.46, 0.24, 0.45), 5, BASE, "leaf:798141")
        return
    if name.endswith("_Stump"):
        g.lathe(
            np.zeros(3),
            [(0, 0), (0.63, 0), (0.48, 0.27), (0.41, 0.98), (0.36, 1), (0, 1)],
            BASE,
            12,
        )
        for i in range(10):
            d = radial(i * tau / 10)
            g.tube(d * 0.41 + Y * 0.88, d * 0.74 + Y * 0.09, 0.065, BARK, 5)
        for r in [0.12, 0.22, 0.33]:
            g.lathe(Y * 1.001, [(r + 0.017, 0), (r, 0.004), (r - 0.018, 0)], "wood:c69c65", 18)
        return
    # Retain exact source branch axes, add longitudinal ribs and split bark.
    keep()
    faces = sorted(tri, key=lambda t: -np.linalg.norm(t[2] - t[0]))
    for t in faces[: 3 if far else 6]:
        a, b, c = t
        mid = t.mean(0)
        n = np.cross(b - a, c - a)
        if np.linalg.norm(n) < 1e-10:
            continue
        n = n / np.linalg.norm(n)
        depth = min(np.min(size) * 0.035, 0.012)
        for j in range(3):
            g.current[BARK].append(np.array([t[j - 1], t[j], mid + n * depth]))


def winter_twigs(g, name, tri):
    """Grow a common crown skeleton at every distance, thinning the smallest shoots."""
    rng = Random(name.replace("Light", "").replace("Far", "") + "_crown")
    pts = tri.reshape(-1, 3)
    low = pts.min(0)
    h = np.ptp(pts[:, 1])
    center = pts[pts[:, 1] < low[1] + h * 0.04].mean(0)
    droop, reach = next(
        (
            v
            for k, v in {
                "Willow": (0.31, 0.28),
                "Birch": (0.16, 0.255),
                "Maple": (-0.075, 0.305),
                "BirdCherry": (0.05, 0.29),
                "Rowan": (-0.015, 0.225),
                "Linden": (-0.035, 0.25),
            }.items()
            if k in name
        ),
        (0.05, 0.24),
    )
    # Connect shoots to actual trunk sections instead of assuming a vertical cylinder.
    edges = np.stack((pts, tri[:, [1, 2, 0]].reshape(-1, 3)), axis=1)
    for i in range(13):
        f = 0.25 + i * 0.05
        level = low[1] + h * f
        cross = edges[(edges[:, 0, 1] <= level) & (edges[:, 1, 1] > level)]
        if not len(cross):
            continue
        d = cross[:, 1] - cross[:, 0]
        hits = cross[:, 0] + d * ((level - cross[:, 0, 1]) / d[:, 1])[:, None]
        close = hits[np.linalg.norm((hits - center)[:, [0, 2]], axis=1) < h * 0.046]
        if len(close) == 0:
            nearest = hits[np.argmin(np.linalg.norm((hits - center)[:, [0, 2]], axis=1))]
            close = hits[np.linalg.norm(hits - nearest, axis=1) < h * 0.028]
        start = close.mean(0)
        center = start
        theta = i * 2.4 + rng.uniform(-0.24, 0.24)
        v = radial(theta)
        length = h * reach * (1.12 - 0.62 * f) * rng.uniform(0.82, 1.14)
        elbow = start + length * (0.55 * v + Y * (0.22 + 0.35 * f))
        tip = elbow + length * (0.45 * v + Y * (0.24 - droop * 1.7))

        def stick(a, b, r, s):
            axis = b - a
            l = np.linalg.norm(axis)
            g.lathe(a, [(r, 0), (s, l)], BASE, 4, axis / l)

        stick(start, elbow, h * 0.006, h * 0.0035)
        stick(elbow, tip, h * 0.0036, h * 0.0016)
        for j in range(1 if "Far" in name else 2 if "Light" in name else 4):
            q = elbow + (tip - elbow) * j * 0.24
            end = q + length * (radial(theta + (-1) ** j * 0.89) * 0.32 + Y * (0.19 - droop))
            stick(q, end, h * 0.0026, h * 0.0007)
            if "Far" not in name:
                stick(
                    end,
                    end + length * (v * 0.13 + Y * (0.18 - droop * 1.5)),
                    h * 0.0011,
                    h * 0.0004,
                )
