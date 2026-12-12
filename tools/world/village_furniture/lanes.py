"""Street joinery. The outer post axes and each gate opening follow the source kit."""

import math
import random


def build(g):
    box, tube = g.box, g.tube
    iron = "metal:494a45"
    zinc = "metal:8d938c"
    timber = "wood:73533d"
    palettes = {
        "teal": ("476d67", "537d73", "4d746b", "5b8176"),
        "ash": ("827363", "968470", "91806b", "8e7863"),
        "oak": ("9f714e", "996947", "ab7a55", "936545"),
        "blue": ("517680", "658994", "638593", "5b7f89"),
        "white": ("d9d4bf", "d5d0bc", "d1cdb8", "cac7b5"),
        "brown": ("79513c", "81583f", "8e6447", "885b43"),
    }

    def board(x, base, top, w, z, depth, kind, color):
        # Clipped corners cut across the grain. A narrow bevel catches
        # grazing light along the front perimeter of each board.
        r = w * 0.5
        a = min(0.023, w * 0.21) if kind == 1 else 0.005
        crown = w * 0.45 if kind == 2 else a
        cut = r - 0.005 if kind == 2 else a
        coords = [
            (-r, base),
            (r, base),
            (r, top - crown),
            (r - cut, top),
            (-r + cut, top),
            (-r, top - crown),
        ]
        z0 = z - depth * 0.5
        z1 = z + depth * 0.5
        back = [(x + u, v, z0) for u, v in coords]
        edge = [(x + u, v, z1 - 0.003) for u, v in coords]
        front = [(x + u * 0.94, v + (0.003 if v == base else -0.003), z1) for u, v in coords]
        g.face(back, color, (0, 0, -1))
        g.face(front, color, (0, 0, 1))
        for i in range(len(coords)):
            j = (i + 1) % len(coords)
            u, v = coords[i]
            p, q = coords[j]
            g.face([back[i], back[j], edge[j], edge[i]], color, (q - v, u - p, 0))
            g.face([edge[i], edge[j], front[j], front[i]], color, (0, 0, 1))

    def nail(x, y, z):
        # Flush six-sided heads, no occluded shaft under the plank.
        g.face(
            [
                (
                    x + 0.006 * math.cos(i * math.pi / 3),
                    y + 0.006 * math.sin(i * math.pi / 3),
                    z + 0.0007,
                )
                for i in range(6)
            ],
            iron,
            (0, 0, 1),
        )

    # Name, post-to-post span, bays, highest post, stain, head cut, step,
    # crown rise (negative for scalloped runs), percentage covered.
    fences = [
        ("ArrivalFenceRight", 8.0, 4, 1.40, "teal", 1, 0.157, 0.087, 0.73),
        ("BabaiFenceBack", 8.5, 4, 1.26, "oak", 0, 0.168, 0.0, 0.89),
        ("CatalogFence", 6.2, 3, 1.42, "blue", 2, 0.154, 0.034, 0.67),
        ("ConnectiveFenceLeft", 8.6, 4, 1.34, "ash", 0, 0.186, -0.068, 0.78),
        ("ConnectiveFenceRight", 7.1, 3, 1.18, "brown", 1, 0.163, 0.0, 0.65),
        ("FapFenceSide", 6.0, 3, 1.22, "white", 1, 0.138, 0.036, 0.65),
        ("ReturnFenceRight", 8.2, 4, 1.44, "blue", 0, 0.157, 0.0, 0.91),
        ("StreetFenceLeft", 6.2, 3, 1.30, "teal", 2, 0.166, -0.069, 0.76),
        ("StreetFenceRight", 5.6, 4, 1.48, "ash", 1, 0.134, 0.076, 0.78),
    ]
    for name, length, bays, high, tint, cut, step, rise, fill in fences:
        g.group(name)
        rng = random.Random(name)
        rail = "wood:" + palettes[tint][0]
        upright = timber if tint in ("oak", "ash", "brown") else rail
        bay = length / bays
        rail_y = (0.28 * (high - 0.12), 0.70 * (high - 0.12))
        for j in range(bays + 1):
            x = -length * 0.5 + j * bay
            h = high if j in (0, bays) else high - 0.12
            box((x, (h - 0.044) * 0.5, 0), (0.164, h - 0.044, 0.163), upright, 0.007)
            box((x, h - 0.034, 0), (0.194, 0.02, 0.192), upright, 0.003)
            box((x, h - 0.012, 0), (0.247, 0.024, 0.241), zinc if tint != "oak" else timber, 0.007)
            for y in rail_y:
                tube((x, y, 0.081), (x, y, 0.087), 0.010, iron, 8)
        for j in range(bays):
            mid = -length * 0.5 + (j + 0.5) * bay
            clear = bay - 0.164
            for y in rail_y:
                box((mid, y, -0.019), (clear, 0.092, 0.064), rail, 0.004)
            count = round(clear / step)
            pitch = clear / count
            for k in range(count):
                u = (k + 0.5) / count
                x = mid + (u - 0.5) * clear
                crest = high - 0.205 + rise * math.sin(math.pi * u)
                rough = 0.022 if tint in ("ash", "brown", "oak") else 0.004
                top = crest + rng.uniform(-rough, rough)
                shade = rng.choice(palettes[tint])
                board(
                    x,
                    0.062 + rng.uniform(-0.005, 0.005),
                    top,
                    pitch * fill,
                    0.030,
                    0.034,
                    cut,
                    "wood:" + shade,
                )
                for y in rail_y:
                    nail(x, y, 0.047)
            if name in ("ReturnFenceRight", "BabaiFenceBack", "ConnectiveFenceRight"):
                box((mid, high - 0.158, 0.03), (clear, 0.037, 0.086), rail, 0.004)
                # The cap sits on a continuous stringer across uneven ends.
                box((mid, high - 0.213, -0.010), (clear, 0.074, 0.046), rail, 0.004)

    for name, axis, high, lintel, leaf, shade, cut in (
        ("BabaiGate", 1.75, 2.350, 2.03, 1.55, "oak", 1),
        ("ConnectiveGate", 1.525, 2.220, 1.90, 1.42, "teal", 2),
        ("ReturnGate", 1.70, 2.140, 2.00, 1.52, "blue", 0),
    ):
        g.group(name)
        rng = random.Random(name)
        stain = "wood:" + palettes[shade][0]
        post = "wood:654933" if shade == "oak" else stain
        for sign in (-1, 1):
            x = sign * axis
            box((x, lintel * 0.5, 0), (0.303, lintel, 0.295), post, 0.009)
            for y in (lintel - 0.156, lintel - 0.076):
                tube((x, y, 0.147), (x, y, 0.156), 0.014, iron, 8)
        roof = high - lintel
        box(
            (0, lintel + (roof - 0.043) * 0.5, 0),
            (2 * axis + 0.303, roof - 0.043, 0.225),
            post,
            0.008,
        )
        box((0, high - 0.031, 0), (2 * axis + 0.303, 0.024, 0.245), stain, 0.003)
        box((0, high - 0.0095, 0), (2 * axis + 0.303, 0.019, 0.286), zinc, 0.004)
        low = 0.266
        upper = leaf - 0.239
        inner = 0.012
        outer = axis - 0.184
        span = outer - inner
        count = round(span / 0.146)
        pitch = span / count
        for side in (-1, 1):
            mid = side * (outer + inner) * 0.5
            for i in range(count):
                x = side * (inner + pitch * (i + 0.5))
                y = leaf - (0.071 * (i / (count - 1)) ** 2 if shade == "teal" else 0)
                color = "wood:" + rng.choice(palettes[shade])
                board(x, 0.066, y, pitch - 0.006, 0.039, 0.046, cut, color)
                for level in (low, upper):
                    nail(x, level, 0.062)
            # Back rails and compression brace from lower hinge to latch.
            for level in (low, upper):
                box((mid, level, -0.017), (span, 0.113, 0.066), post, 0.004)
            rise = upper - low - 0.113
            run = span - 0.194
            width = 0.043 * math.hypot(run, rise) / rise
            lower = mid + side * run / 2
            higher = mid - side * run / 2
            quad = [
                (lower - width, low + 0.0565),
                (lower + width, low + 0.0565),
                (higher + width, upper - 0.0565),
                (higher - width, upper - 0.0565),
            ]
            front = [(u, v, 0.016) for u, v in quad]
            back = [(u, v, -0.050) for u, v in quad]
            g.face(front, post, (0, 0, 1))
            g.face(back, post, (0, 0, -1))
            for i, (u, v) in enumerate(quad):
                j = (i + 1) % 4
                p, q = quad[j]
                g.face([back[i], back[j], front[j], front[i]], post, (q - v, u - p, 0))
            pivot = side * (axis - 0.166)
            for level in (low, upper):
                # Bridge the offset from the inset boards to the post face.
                box((pivot - side * 0.231, level, 0.068), (0.464, 0.071, 0.012), iron, 0.003)
                box((pivot, level, 0.116), (0.024, 0.071, 0.094), iron, 0.003)
                box((pivot + side * 0.078, level, 0.154), (0.156, 0.097, 0.013), iron, 0.003)
                tube((pivot, level - 0.069, 0.162), (pivot, level + 0.069, 0.162), 0.019, iron, 12)
                for offset in (-0.413, -0.247, -0.081, 0.087):
                    z = 0.073 if offset < 0 else 0.160
                    ax = pivot + side * offset
                    tube((ax, level, z), (ax, level, z + 0.009), 0.010, zinc, 6)
            # Cast pull handles mounted on the two inner stiles.
            px = side * 0.16
            for y in (0.774, 0.938):
                tube((px, y, 0.062), (px, y, 0.078), 0.023, iron, 10)
                tube((px, y, 0.078), (px, y, 0.139), 0.009, iron, 10)
            tube((px, 0.762, 0.139), (px, 0.95, 0.139), 0.012, iron, 12)
        for x in (-0.084, 0.081):
            box((x, 0.686, 0.078), (0.091, 0.080, 0.032), iron, 0.003)
            box((x, 0.686, 0.104), (0.034, 0.044, 0.020), zinc, 0.002)
        tube((-0.138, 0.686, 0.118), (0.129, 0.686, 0.118), 0.012, iron, 10)
        tube((0.029, 0.686, 0.118), (0.029, 0.686, 0.191), 0.009, iron, 10)
        tube((0.029, 0.668, 0.191), (0.029, 0.704, 0.191), 0.016, iron, 10)
