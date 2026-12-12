"""Village yard pieces, local to the original landmark assemblies."""

from math import cos, pi, radians, sin, sqrt
from random import Random

IRON = "metal:45483f"
ZINC = "metal:939487"
TIMBER = "wood:876648"
CUT = "wood:c39965"
BARK = "wood:574237"
WATER = "paint:2e4646"


def well(g, street=False):
    def part(label):
        g.group("Well_YardLandmark_" + label if street else "BabaiWell")

    part("TimberRing")
    # Stagger the corner joints. Short beams butt against the through beams
    # at that level, reversing on the next course.
    for i in range(5):
        h = 0.07 + i * 0.14
        for sign in (-1, 1):
            g.box(
                (0, h, 0.68 * sign),
                (1.74 if i % 2 == 0 else 1.18, 0.14, 0.18),
                (BARK, TIMBER)[i % 2],
                0.009,
            )
            g.box(
                (0.68 * sign, h, 0),
                (0.18, 0.14, 1.18 if i % 2 == 0 else 1.74),
                (TIMBER, BARK)[i % 2],
                0.009,
            )
    part("WaterInset")
    g.box((0, 0.17, 0), (1.18, 0.022, 1.18), WATER)
    for sign in (-1, 1):
        part("RimBack" if sign < 0 else "RimFront")
        g.box((0, 0.744, sign * 0.679), (1.62, 0.088, 0.26), TIMBER, 0.008)
        g.box((sign * 0.68, 0.744, 0), (0.26, 0.088, 1.098), TIMBER, 0.008)
        x = sign * 0.68
        part("PostLeft" if sign < 0 else "PostRight")
        g.box((x, 1.859, 0), (0.16, 2.142, 0.16), TIMBER, 0.007)
        for z in (-0.68, 0.68):
            g.tube((x, 0.783, z), (x, 0.795, z), 0.015, IRON, 8)
        # Cheek plates sit flush against the outside faces of the uprights.
        g.box((sign * 0.767, 1.65, 0), (0.014, 0.3, 0.155), IRON, 0.003)
        for y in (1.545, 1.755):
            g.tube((sign * 0.774, y, 0), (sign * 0.787, y, 0), 0.017, ZINC, 6)
        part("Header")
        g.box((x, 2.5, 0), (0.15, 0.115, 1.44), TIMBER, 0.004)
        for z in (-1, 1):
            g.tube((x, 2.1, 0), (x, 2.49, 0.47 * z), 0.054, TIMBER, 8)
            # Pitched rafters, bearing on the tie beam and posts.
            g.box((x, 2.788, 0.392 * z), (0.112, 0.125, 0.955), TIMBER, 0.004, (z * 36, 0, 0))
    part("RoofRidge")
    g.box((0, 3.012, 0), (1.94, 0.165, 0.13), BARK, 0.006)
    for sign in (-1, 1):
        part("Roof")
        # Plank sheathing, folded metal covering and five raised standing seams.
        for i in range(6):
            along = (i + 0.5) * 0.177
            g.box(
                (0, 3.153 - along * sin(radians(36)), sign * along * cos(radians(36))),
                (1.976, 0.037, 0.176),
                TIMBER,
                0.002,
                (sign * 36, 0, 0),
            )
        g.box(
            (0, 2.869, sign * 0.448), (1.99, 0.018, 1.084), "metal:526662", 0.002, (sign * 36, 0, 0)
        )
        for x in (-0.98, -0.49, 0, 0.49, 0.98):
            g.box(
                (x, 2.884, sign * 0.459),
                (0.015, 0.026, 1.079),
                "metal:71817a",
                0.002,
                (sign * 36, 0, 0),
            )
        part("RoofEaveBack" if sign < 0 else "RoofEaveFront")
        g.box((0, 2.493, sign * 0.833), (1.995, 0.098, 0.04), "wood:624637", 0.004)
    part("RoofRidge")
    g.tube((-0.999, 3.19, 0), (0.999, 3.19, 0), 0.052, "metal:526662", 10)

    if street:
        # The arrival hook at local (.867,1.589,-.011) is fixed to this lug.
        part("PostRight")
        g.box((0.806, 1.589, -0.021), (0.096, 0.064, 0.035), IRON, 0.003)

    # Winch and journal, crank offset from the wall.
    def axle(a, b, r, c, y=1.65, z=0, n=16):
        g.tube((a, y, z), (b, y, z), r, c, n)

    part("CrankAxle")
    axle(-0.851 if street else -0.79, 0.79 if street else 0.851, 0.034, IRON)
    axle(-0.55, 0.55, 0.13, TIMBER, n=24)
    for x in (-0.52, 0.52):
        axle(x - 0.024, x + 0.024, 0.136, IRON, n=24)
    for i in range(10):
        axle(i * 0.016 - 0.08, i * 0.016 - 0.065, 0.143, "cloth:ad9069", n=20)
    part("CrankHandle")
    side = -1 if street else 1
    g.tube((side * 0.85, 1.65, 0), (side * 0.85, 1.435, 0.195), 0.022, IRON)
    axle(side * 0.84, side * 0.997, 0.026, TIMBER, 1.435, 0.195)
    axle(side * 0.988, side * 1.006, 0.028, IRON, 1.435, 0.195)
    # Bucket hung from the front tangent of the winding.
    part("Rope")
    g.tube((0.071, 1.65, 0.139), (0.071, 1.19, 0.139), 0.008, "cloth:ad9069", 8)
    part("Bucket")
    g.lathe(
        (0.071, 0.745, 0.139),
        [
            (0, 0),
            (0.111, 0),
            (0.156, 0.26),
            (0.159, 0.272),
            (0.15, 0.277),
            (0.146, 0.263),
            (0.104, 0.012),
            (0, 0.012),
        ],
        ZINC,
        20,
    )
    part("BucketHandle")
    for side in (-1, 1):
        g.tube((0.071 + side * 0.151, 1, 0.139), (0.071, 1.19, 0.139), 0.006, IRON, 8)


def pile(g, name, seed):
    g.group(name)
    rng = Random(seed)
    # Two bearers keep the bottom row off the ground.
    for z in (-0.276, 0.276):
        g.box((0, 0.044, z), (1.88, 0.088, 0.095), BARK, 0.005)
        for side in (-1, 1):
            x = 0.873 * side
            g.box((x, 0.524, z), (0.076, 0.872, 0.087), TIMBER, 0.004)
            g.tube((x, 0.9, z - 0.045), (x, 0.9, z + 0.045), 0.009, IRON, 8)
    for side in (-1, 1):
        g.box((0.873 * side, 0.893, 0), (0.098, 0.07, 0.718), TIMBER, 0.003)
    # Twelve facets have vertices every 30 degrees. Adjacent rows seat
    # in the valleys between two billets at a 60-degree contact angle.
    radius = 0.1045
    rows = ((8, 7, 8, 7, 6, 5), (8, 7, 8, 7, 4, 3), (8, 7, 8, 6, 5, 2))[seed]
    for j, count in enumerate(rows):
        offset = ((8 - count) // 2) + (j % 2) * 0.5
        if j == 4 and seed == 1:
            offset = 1
        if j == 5 and seed == 1:
            offset = 1.5
        if j == 3 and seed == 2:
            offset = 0.5
        if j == 4 and seed == 2:
            offset = 1
        if j == 5 and seed == 2:
            offset = 3.5
        for i in range(count):
            x = (i + offset - 3.5) * radius * 2
            y = 0.088 + radius * (1 + j * sqrt(3))
            a, b = -rng.uniform(0.365, 0.483), rng.uniform(0.355, 0.484)
            bark = rng.choice((BARK, "wood:695144", "wood:79604b"))
            g.lathe((x, y, a), [(radius, 0), (radius, b - a)], bark, 12, (0.0, 0.0, 1.0))
            for z, side in ((a, -1), (b, 1)):
                # The cut shares a perimeter with the bark, without buried discs.
                end = rng.uniform(0.084, 0.097)
                grain = rng.choice((CUT, "wood:b4895b", "wood:dbb57c"))
                axis = (0.0, 0.0, float(side))
                g.lathe((x, y, z), [(radius, 0), (end, 0.003)], bark, 12, axis)
                g.lathe((x, y, z), [(end, 0.003), (0, 0.003)], grain, 12, axis)
                if side == 1 and rng.random() < 0.38:
                    angle = rng.random() * pi * 2
                    g.tube(
                        (x + 0.028 * cos(angle), y + 0.028 * sin(angle), z + 0.003),
                        (x + 0.086 * cos(angle), y + 0.086 * sin(angle), z + 0.003),
                        0.0025,
                        BARK,
                        5,
                    )


def barrel(g, name, open_top):
    g.group(name)
    paint = "paint:526e68" if open_top else "paint:855245"
    # Rolled rims and formed swages in sheet steel.
    p = [(0, 0), (0.342, 0), (0.353, 0.009), (0.353, 0.025), (0.343, 0.032)]
    for h in (0.245, 0.61):
        p.extend([(0.343, h - 0.025), (0.355, h - 0.012), (0.356, h + 0.009), (0.343, h + 0.025)])
    p.extend([(0.343, 0.825), (0.353, 0.837), (0.353, 0.854), (0.344, 0.863), (0.336, 0.858)])
    if open_top:
        p.extend([(0.334, 0.837), (0.338, 0.819), (0.338, 0.029), (0, 0.029)])
        g.lathe((0, 0, 0), [(0, 0.728), (0.338, 0.728), (0.338, 0.73), (0, 0.73)], WATER, 32)
    else:
        p.extend([(0.333, 0.835), (0, 0.835)])
        for x, r in ((-0.23, 0.052), (0.23, 0.032)):
            g.lathe(
                (x, 0.835, 0), [(0, 0), (r, 0), (r, 0.014), (0.77 * r, 0.02), (0, 0.02)], ZINC, 16
            )
            g.tube((x, 0.855, 0), (x, 0.868, 0), r * 0.62, IRON, 6)
    g.lathe((0, 0, 0), p, paint, 32)
    for y in (0.013, 0.846):
        g.lathe(
            (0, y, 0), [(0.351, -0.004), (0.355, -0.004), (0.355, 0.004), (0.351, 0.004)], IRON, 32
        )


def build(g):
    well(g)
    for i, name in enumerate(("BabaiWoodpile", "ConnectiveWoodpile", "ReturnWoodpile")):
        pile(g, name, i)
    barrel(g, "ArrivalBarrel", False)
    barrel(g, "ConnectiveBarrel", True)


def street_props(g):
    well(g, street=True)
    for side, name in ((-1, "Left"), (1, "Right")):
        g.group("Woodpile_Support" + name)
        g.box((side * 0.56, 0.08, 0), (0.18, 0.16, 0.92), TIMBER, 0.012)
    # Six separate solids: the spinner rests on the highest billet.
    # A 12-sided section has vertices at each 60-degree bearing point.
    radius = 0.151
    for i, (row, col) in enumerate(((0, 2), (0, 0), (0, -2), (1, 1), (1, -1), (2, 0))):
        g.group(f"Woodpile_Log_{i:02d}")
        y = 0.16 + radius * (1 + row * sqrt(3))
        z = col * radius
        a = (-0.89, -0.84, -0.86, -0.87, -0.81, -0.83)[i]
        b = (0.85, 0.89, 0.83, 0.80, 0.87, 0.82)[i]
        bark = ("wood:594138", "wood:684d3c", "wood:493b32")[i % 3]
        g.lathe((a, y, z), [(radius, 0), (radius, b - a)], bark, 12, (1.0, 0.0, 0.0))
        for side, x in [(-1, a), (1, b)]:
            # One continuous stepped end grain instead of overlapping cylinders.
            axis = (float(side), 0.0, 0.0)
            last = radius
            for j, (r, c) in enumerate(
                (
                    (0.141, bark),
                    (0.111, CUT),
                    (0.105, "wood:c08d59"),
                    (0.071, CUT),
                    (0.066, "wood:ad794a"),
                    (0.017, "wood:ce9e6d"),
                    (0, TIMBER),
                )
            ):
                g.lathe(
                    (x, y, z),
                    [(last, 0.0006 * min(j, 6)), (r, 0.0006 * min(j + 1, 6))],
                    c,
                    12,
                    axis,
                )
                last = r
            for theta in (i * 1.9, i * 0.7 + 2.6):
                g.tube(
                    (x + side * 0.004, y + 0.048 * cos(theta), z + 0.048 * sin(theta)),
                    (x + side * 0.004, y + 0.142 * cos(theta), z + 0.142 * sin(theta)),
                    0.0023,
                    BARK,
                    5,
                )
