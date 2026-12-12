"""Verge plants, wet clay ruts and culvert masonry. Crown joins stay on surveyed edges."""

from math import cos, pi, sin
from random import Random

import numpy as np

PROFILES = (
    "Surface_",
    "Uneven",
    "Puddle_",
    "PuddleGlint_",
    "WornPatch_",
    "Relief_",
    "RoadBand_",
    "WetEdge_",
    "Water_",
    "PathCore_",
    "PathFork_",
    "Mouth_",
    "DampBed_",
)
WET_NAMES = dict(
    zip(
        [
            "earth:2f3934",
            "earth:4b4d43",
            "earth:59584b",
            "earth:746b57",
            "earth:5c5549",
            "earth:52624e",
            "stone:50574c",
            "stone:737467",
            "paint:40564f",
            "paint:354943",
            "paint:33463f",
            "leaf:48553f",
            "leaf:827a65",
            "leaf:918875",
            "grass:827a65",
            "grass:918875",
            "moss:4c5a45",
            "wood:594a39",
            "wood:6d5c48",
        ],
        [
            "WetRoad_RutDark",
            "WetRoad_MutedOchre",
            "WetRoad_WornLight",
            "MuddyShoulder_ClayBreak",
            "MuddyShoulder_WetBrown",
            "Ditch_DampGreenBrown",
            "Culvert_StoneShadow",
            "Culvert_WeatheredStone",
            "Puddle_MutedGlint",
            "Puddle_ShallowBlueGreen",
            "Ditch_StillWater",
            "Shrub_BlueGreen",
            "Fern_MossGreen",
            "Fern_LeafLight",
            "Grass_SedgeMuted",
            "Grass_SedgeDryTips",
            "Moss_WetOlive",
            "Fence_DampWood",
            "Fence_CutWood",
        ],
    )
)
(
    RUT,
    ROAD,
    WORN,
    CLAY,
    MUD,
    BANK,
    SHADE,
    ROCK,
    GLINT,
    WATER,
    POOL,
    BUSH,
    FERN,
    TIP,
    SEDGE,
    DRY,
    MOSS,
    OAK,
    CUT,
) = WET_NAMES


def build(g, name, lo, hi, triangles=None):
    rng = Random(name)
    zup = name.startswith(
        (
            "CulvertStoneCrossing",
            "FernShrubBreak",
            "GrassSedgeMass",
            "MuddyShoulder",
            "RoadCrown",
            "RoadFenceBreak",
            "RoadRuts",
            "RoadsideDitch_Left",
            "RoadsideDitch_Right",
        )
    )
    up = np.eye(3)[2 if zup else 1]

    def has(*parts):
        return any(x in name for x in parts)

    if has(*PROFILES):
        # Split around an inset with a small height change. No edge vertex moves.
        wet = has("Water_", "WetEdge", "Puddle_", "PuddleGlint", "Mouth_", "DampBed")
        for tri in np.asarray(triangles, dtype=float):
            a, b, c = tri
            n = np.cross(b - a, c - a)
            norm = np.linalg.norm(n)
            if norm < 1e-11:
                continue
            center = tri.mean(axis=0)
            if wet:
                col = GLINT if has("Glint") else POOL if has("Water", "Mouth", "DampBed") else WATER
                accent = GLINT if col != GLINT else WATER
            elif has("Surface", "RoadBand", "WornPatch"):
                lane = abs(center[0]) / (hi[0] - lo[0])
                col = WORN if has("WornPatch") else RUT if 0.115 < lane < 0.19 else ROAD
                accent = WORN if col != WORN else ROAD
            else:
                col = BANK if has("Ditch") else MUD
                accent = ROAD if col == BANK else CLAY
            if abs(n @ up) < 0.5 * norm or rng.random() > 0.43:
                g.current[col].append(tri)
                continue
            mid = center + up * min(0.001 if wet else 0.006, (hi - center) @ up * 0.25)
            inner = mid + (tri - center) * rng.uniform(0.13, 0.41)
            for i in range(3):
                g.current[col].append(np.array([tri[i - 1], tri[i], inner[i], inner[i - 1]]))
            g.current[accent].append(inner)
        return

    # Canonical frame uses Y up. Rotate only the Blender-authored wet-road family.
    def p(x, y, z):
        return np.array([x, -z, y] if zup else [x, y, z])

    def rock(origin, scale, body, top, sides=8):
        angles = [2 * pi * (i + rng.uniform(-0.18, 0.18)) / sides for i in range(sides)]
        rings = []
        for y, r in [(0, 0.79), (0.34, 1), (0.85, 0.76), (1, 0.49)]:
            ring = []
            for theta in angles:
                k = r * rng.uniform(0.85, 1.08)
                ring.append(origin + p(k * cos(theta), y, k * sin(theta)) * scale)
            if rings:
                for i in range(sides):
                    q = [rings[-1][i - 1], rings[-1][i], ring[i], ring[i - 1]]
                    g.face(q, top if y == 1 else body, (ring[i] - origin) * abs(p(1, 0, 1)))
            rings.append(ring)
        g.face(rings[0], body, -up)
        g.face(rings[-1], top, up)

    zero = np.zeros(3)
    if has("FenceBreak"):
        if "MossStem" in name:
            g.tube(p(0, 0, 0), p(0.1, 0.18, 0.3), 0.015, MOSS, 6)
            for i in range(4):
                t = i / 4
                rock(p(0.1 * t, 0.18 * t, 0.3 * t), abs(p(0.045, 0.044, 0.035)), MOSS, BUSH, 5)
        elif "Rail" in name:
            g.box(zero, (0.12, 1, 0.13), OAK, 0.009, (2, 0, 0))
            for s in (-1, 1):
                g.tube(p(0.057, -0.014, s * 0.41), p(0.066, -0.014, s * 0.41), 0.012, CUT, 7)
        elif "PostCap" in name:
            g.box(zero, (0.3, 0.3, 0.11), CUT, 0.02)
            g.box(p(0, -0.069, 0), (0.27, 0.27, 0.04), OAK, 0.005)
        else:
            g.box(zero, (0.23, 0.23, 1.1), OAK, 0.014)
            for y in (0.22, 0.265):
                g.box(p(0, y, 0), (0.24, 0.24, 0.028), CUT, 0.006)
        return
    if has("_Blade", "_Grass", "_Sedge", "_Base"):
        for i in range(12 if "Base" in name else 8):
            t = i * 2.4
            d = p(cos(t), 0, sin(t))
            w = p(-sin(t), 0, cos(t)) * rng.uniform(0.024, 0.055)
            a = d * rng.uniform(0.02, 0.23)
            h = rng.uniform(0.42, 1)
            mid = a + up * h * 0.65 + d * 0.13
            tip = a + up * h + d * rng.uniform(0.23, 0.57)
            for q, col in [
                ([a - w, a + w, mid + w * 0.64, mid - w * 0.64], SEDGE),
                ([mid - w * 0.64, mid + w * 0.64, tip], DRY if i % 3 == 0 else SEDGE),
            ]:
                g.current[col].extend([np.array(q), np.array(q[::-1])])
        return
    if has("_Stem", "FallenStem", "_Leaf"):
        a = p(-0.35, 0, 0)
        b = p(0.45, 0.7, 0.34)
        g.tube(a, b, 0.016, FERN, 5)
        if "_Leaf" in name:
            for i in range(7):
                t = 0.1 + 0.12 * i
                base = a + t * (b - a)
                for side in (-1, 1):
                    end = base + p(0.14, 0.08, side * (0.29 - 0.22 * t))
                    q = np.array(
                        [base, end - p(0.05, 0.01, 0.03 * side), end, base + p(0.077, 0.058, 0)]
                    )
                    g.current[TIP if i > 4 else FERN].extend([q, q[::-1]])
        return
    if has("Shrub", "MossPocket"):
        for i in range(9):
            t = 2.4 * i
            rock(
                p(0.49 * cos(t), i * 0.044, 0.49 * sin(t)), abs(p(0.54, 0.65, 0.49)), BUSH, MOSS, 6
            )
        return
    stone = has("Stone", "Wing")
    clay = has("Clod", "MudBreak", "Contact")
    body = SHADE if stone else MUD if clay else BANK
    top = ROCK if stone else CLAY if clay else MOSS
    if "WetPocket" in name or "WaterPocket" in name:
        body, top = RUT, POOL
    rock(zero, np.ones(3), body, top)
    for i in range(3):
        t = rng.random() * pi * 2
        rock(p(0.95 * cos(t), 0, 0.95 * sin(t)), abs(p(0.26, 0.26, 0.23)), body, top, 5)
