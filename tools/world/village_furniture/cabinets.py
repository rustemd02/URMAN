"""Closed storage and a sectional heating radiator in FapInteriorSet, Y up."""


def build(g):
    group, box, tube, lathe = g.group, g.box, g.tube, g.lathe
    nickel = "metal:999e9b"
    dark = "metal:515655"
    brass = "metal:ae8852"
    oak, veneer = "wood:86593d", "wood:aa8057"

    # Keep the end of the case at x=-4.23 and the leaf face at z=-3.26.
    # The gameplay fixing sits 25 mm forward of that face on the right.
    group("FapInteriorTallStorage_Body")
    box((-4.870, 1.30, -3.65), (1.280, 2.38, 0.60), oak, 0.006)
    group("FapInteriorTallStorage_Base")
    box((-4.870, 0.04, -3.66), (1.229, 0.08, 0.54), "wood:65432f", 0.004)
    box((-4.870, 0.095, -3.628), (1.299, 0.030, 0.67), oak, 0.005)
    group("FapInteriorTallStorage_TopCap")
    box((-4.870, 2.508, -3.625), (1.32, 0.036, 0.69), oak, 0.005)
    box((-4.870, 2.548, -3.62), (1.37, 0.044, 0.74), veneer, 0.006)
    group("FapInteriorTallStorage_Fascia")
    box((-4.870, 1.30, -3.339), (1.274, 2.369, 0.022), "wood:563928", 0.002)
    for y in (0.16, 2.44):
        box((-4.870, y, -3.301), (1.274, 0.08, 0.054), oak, 0.003)
    for side, name in ((-1, "Left"), (1, "Right")):
        cx = -4.870 + side * 0.310
        group("FapInteriorTallStorage_Door" + name)
        box((cx, 1.30, -3.299), (0.612, 2.184, 0.058), veneer, 0.005)
        for sx in (-1, 1):
            box((cx + sx * 0.272, 1.30, -3.265), (0.068, 2.18, 0.010), oak, 0.002)
        for y, h in ((0.258, 0.096), (1.006, 0.082), (2.342, 0.096)):
            box((cx, y, -3.265), (0.476, h, 0.010), oak, 0.002)
        group("FapInteriorTallStorage_Trim" + name)
        for y, h in ((0.6355, 0.659), (1.6705, 1.247)):
            for edge in (-1, 1):
                box((cx + edge * 0.231, y, -3.266), (0.014, h, 0.008), "wood:c3996c", 0.002)
                box(
                    (cx, y + edge * (h - 0.014) * 0.5, -3.266),
                    (0.448, 0.014, 0.008),
                    "wood:c3996c",
                    0.002,
                )
        # 16 mm mounting plates support the external leaves. The lower
        # right leaf, pin and screws are supplied by BuildFapServiceCabinet.
        for y in (0.47, 2.13):
            x = -4.275 if side == 1 else -5.454
            box((x, y, -3.252), (0.13 if side == 1 else 0.108, 0.17, 0.016), dark, 0.002)
            if side == 1 and y == 0.47:
                continue
            box((x, y, -3.235), (0.13 if side == 1 else 0.108, 0.17, 0.018), nickel, 0.003)
            tube(
                (x + side * 0.015, y - 0.075, -3.221),
                (x + side * 0.015, y + 0.075, -3.221),
                0.008,
                dark,
            )
            for s in (-1, 1):
                tube(
                    (x - side * 0.036, y + s * 0.051, -3.227),
                    (x - side * 0.036, y + s * 0.051, -3.220),
                    0.005,
                    dark,
                    8,
                )
        group("FapInteriorTallStorage_Handle" + name)
        x = -4.870 + side * 0.043
        for y in (1.147, 1.303):
            tube((x, y, -3.261), (x, y, -3.253), 0.017, brass)
            tube((x, y, -3.253), (x, y, -3.21), 0.008, brass)
        tube((x, 1.138, -3.21), (x, 1.312, -3.21), 0.010, brass)
        tube((x, 1.165, -3.21), (x, 1.285, -3.21), 0.013, "wood:69442f")

    # The cabinet faces -X. Clear the high trim at 1.04 and seat the back
    # directly on the inner face of the room at x=5.63.
    group("FapInteriorCabinet_Body")
    enamel = "paint:7b8d86"
    ivory = "paint:dcdcca"
    box((5.435, 1.706, -3.20), (0.390, 1.238, 1.38), enamel, 0.009)
    group("FapInteriorCabinet_TopShelf")
    box((5.40, 2.346, -3.20), (0.46, 0.042, 1.44), ivory, 0.006)
    box((5.40, 1.071, -3.20), (0.46, 0.032, 1.44), ivory, 0.004)
    for sign, name in ((-1, "Left"), (1, "Right")):
        cz = -3.20 + sign * 0.335
        group("FapInteriorCabinet_Door" + name)
        box((5.217, 1.701, cz), (0.046, 1.19, 0.657), ivory, 0.005)
        # Keep the ray-test centre unobstructed. Recess expressed with
        # raised perimeter beads, no secondary solid covering the face.
        group("FapInteriorCabinet_Inset" + name)
        for side in (-1, 1):
            box((5.187, 1.701, cz + side * 0.252), (0.014, 1.045, 0.019), enamel, 0.003)
            box((5.187, 1.701 + side * 0.513, cz), (0.014, 0.019, 0.485), enamel, 0.003)
            y = 1.701 + side * 0.432
            z = cz + sign * 0.322
            tube((5.194, y - 0.058, z), (5.194, y + 0.058, z), 0.010, nickel, 10)
        group("FapInteriorCabinet_Handle" + name)
        z = -3.20 + sign * 0.045
        for y in (1.59, 1.736):
            tube((5.195, y, z), (5.188, y, z), 0.016, nickel)
            tube((5.188, y, z), (5.146, y, z), 0.007, nickel)
        tube((5.146, 1.582, z), (5.146, 1.744, z), 0.009, nickel)
        for j in range(4):
            box((5.193, 1.268 + 0.026 * j, cz), (0.003, 0.008, 0.21), dark, 0.001)

    # An odd number of paired columns leaves a section at the centre of
    # the visible-contact probe. Keep the valve below the window sill.
    group("FapInteriorRadiator_Body")
    steel = "paint:708584"
    x, z = -5.406, -0.70
    for i in range(-8, 9):
        cz = z + i * 0.092
        for y in (0.495, 1.015):
            box((x, y, cz), (0.175, 0.082, 0.077), steel, 0.019)
        for side in (-1, 1):
            lathe(
                (x + side * 0.050, 0.495, cz),
                [(0.034, 0.036), (0.026, 0.078), (0.026, 0.442), (0.034, 0.484)],
                steel,
                10,
            )
    for y in (0.495, 1.015):
        tube((x, y, z - 0.805), (x, y, z + 0.805), 0.029, steel, 12)
    group("FapInteriorRadiator_Brackets")
    for cz in (-1.206, -0.194):
        for y in (0.45, 0.97):
            box((-5.547, y, cz), (0.029, 0.095, 0.07), nickel, 0.004)
            box((-5.449, y - 0.01, cz), (0.168, 0.020, 0.039), nickel, 0.002)
            tube((-5.405, y, -0.014 + cz), (-5.405, y, 0.014 + cz), 0.021, dark, 10)
    for side, name in ((1, "Left"), (-1, "Right")):
        group("FapInteriorRadiator_Pipe" + name)
        y = 0.495 if side == 1 else 1.015
        end = z + side * 0.934
        tube((x, y, z + side * 0.805), (x, y, end), 0.019, steel, 12)
        tube((x, 0, end), (x, y + 0.016, end), 0.019, steel, 12)
        tube((x, 0, end), (x, 0.016, end), 0.048, nickel, 14)
        tube((x, y, z + side * 0.801), (x, y, z + side * 0.837), 0.034, brass, 6)
        tube((x, y - 0.032, end), (x, y + 0.022, end), 0.025, nickel, 10)
        if side == -1:
            cz = z - 0.877
            tube((x, y, cz - 0.035), (x, y, cz + 0.035), 0.031, brass, 8)
            tube((x, y + 0.02, cz), (x, y + 0.056, cz), 0.012, brass)
            lathe(
                (x, y + 0.05, cz),
                [(0, 0), (0.032, 0), (0.037, 0.008), (0.037, 0.029), (0.030, 0.035), (0, 0.035)],
                ivory,
                12,
            )
