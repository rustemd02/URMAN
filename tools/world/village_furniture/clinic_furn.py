"""Village clinic fittings. Metres, room-local coordinates, positive Y up."""

from math import atan2, cos, degrees, hypot, pi, radians, sin


def build(g):
    milk = "paint:e1e2d4"
    mint = "paint:88aca3"
    iron = "metal:8d9996"
    nickel = "metal:bcc4bd"
    rubber = "rubber:393e3b"
    vinyl = "rubber:456c64"
    box, tube, lathe = g.box, g.tube, g.lathe

    # Low examination couch. Keep the existing eight-degree turn into the bay.
    g.group("FapInteriorCot")
    c, s = cos(radians(8)), sin(radians(8))

    def pos(x, y, z):
        return (-3.94 + c * x - s * z, y, -1.7 + s * x + c * z)

    def pad(x, y, z, dims, mat, radius):
        box(pos(x, y, z), dims, mat, radius, (0, -8, 0))

    for x in (-0.87, 0.87):
        for z in (-0.302, 0.302):
            tube(pos(x, 0.019, z), pos(x, 0.627, z), 0.018, milk)
            tube(pos(x, 0, z), pos(x, 0.034, z), 0.023, rubber)
            tube(pos(x, 0.559, z), pos(x, 0.622, z), 0.021, iron)
        tube(pos(x, 0.217, -0.302), pos(x, 0.217, 0.302), 0.014, milk)
        pad(x, 0.62, 0, (0.046, 0.044, 0.66), milk, 0.006)
    tube(pos(-0.87, 0.217, 0), pos(0.87, 0.217, 0), 0.014, milk)
    for z in (-0.325, 0.325):
        pad(0, 0.655, z, (2.034, 0.046, 0.039), milk, 0.006)
        for x in (-0.87, 0.87):
            tube(pos(x, 0.652, z), pos(x, 0.652, z * 1.08), 0.009, iron, 8)
    pad(0, 0.688, 0, (2.052, 0.024, 0.735), "wood:927052", 0.008)
    g.group("FapInteriorCot_Mattress")
    pad(0, 0.751, 0, (2.065, 0.104, 0.75), vinyl, 0.038)
    g.group("FapInteriorCot")
    pad(0, 0.753, 0, (2.068, 0.009, 0.753), "rubber:749888", 0.004)
    # Folded cover with narrow woven borders across the width of the bed.
    pad(0.19, 0.807, 0, (1.47, 0.009, 0.691), "cloth:d5dacc", 0.004)
    for x in (0.855, 0.873):
        pad(x, 0.812, 0, (0.008, 0.002, 0.68), "cloth:688e8b", 0.0008)
    pad(-0.76, 0.856, 0, (0.405, 0.108, 0.606), "cloth:e7e4d7", 0.048)

    # Screw-height stool, four swept legs and a continuous foot ring.
    g.group("FapInteriorStool")
    hub = (-2.15, 0, -0.42)

    def radial(r, a, h):
        return (hub[0] + r * cos(a), h, hub[2] + r * sin(a))

    lathe(
        hub,
        [
            (0, 0.195),
            (0.042, 0.195),
            (0.042, 0.338),
            (0.049, 0.34),
            (0.049, 0.36),
            (0.029, 0.36),
            (0.029, 0.45),
            (0.094, 0.466),
            (0.094, 0.48),
            (0, 0.48),
        ],
        iron,
        16,
    )
    lathe(hub, [(0, 0.478), (0.17, 0.478), (0.183, 0.486), (0.183, 0.50), (0, 0.50)], milk)
    g.group("FapInteriorStool_Seat")
    lathe(
        hub,
        [
            (0, 0.50),
            (0.183, 0.50),
            (0.191, 0.511),
            (0.191, 0.543),
            (0.18, 0.554),
            (0.148, 0.557),
            (0, 0.553),
        ],
        vinyl,
        32,
    )
    g.group("FapInteriorStool")
    for i in range(4):
        a = (i + 0.5) * pi / 2
        tube(radial(0.027, a, 0.303), radial(0.218, a, 0.018), 0.015, milk)
        tube(radial(0.218, a, 0), radial(0.218, a, 0.029), 0.022, rubber)
    for i in range(20):
        tube(
            radial(0.142, i * pi / 10, 0.134),
            radial(0.142, (i + 1) * pi / 10, 0.134),
            0.009,
            iron,
            8,
        )

    # Rail is flush with the plaster. Individual cast double hooks sit on plates.
    g.group("FapInteriorCoatHook")
    g.group("FapInteriorCoatHookRail")
    box((-3.75, 1.788, -5.599), (2.36, 0.157, 0.062), "wood:a2774d", 0.014)
    g.group("FapInteriorCoatHook")
    for i in range(6):
        x = -4.75 + 0.40 * i
        box((x, 1.787, -5.562), (0.047, 0.105, 0.015), iron, 0.006)
        for y in (1.749, 1.825):
            tube((x, y, -5.558), (x, y, -5.549), 0.005, rubber, 8)
        for y, dy, dz in ((1.774, -0.039, 0.074), (1.796, 0.088, 0.122)):
            z = -5.556 + dz
            tube((x, y, -5.559), (x, y + dy, z), 0.009, nickel, 10)
            tube((x, y + dy, z), (x, y + dy + 0.031, z + 0.006), 0.009, nickel, 10)
            tube((x, y + dy + 0.025, z + 0.005), (x, y + dy + 0.042, z + 0.008), 0.013, iron, 10)

    # Folded screen. Every cloth strip spans its actual rail, including the returns.
    g.group("FapInteriorScreen")
    ends = [(-2.51, -1.69), (-1.992, -1.87), (-1.484, -1.602), (-0.994, -1.69)]
    for x, z in ends:
        tube((x, 0.052, z), (x, 1.886, z), 0.015, milk)
        tube((x, 0.034, z - 0.14), (x, 0.034, z + 0.14), 0.014, milk)
        tube((x, 0.039, z), (x, 0.11, z), 0.018, iron)
        for side in (-0.128, 0.128):
            tube((x, 0, z + side), (x, 0.035, z + side), 0.019, rubber)
        tube((x, 1.87, z), (x, 1.895, z), 0.016, iron)
    for panel in range(len(ends) - 1):
        (x, z), (u, v) = ends[panel : panel + 2]
        yaw = -degrees(atan2(v - z, u - x))
        length = hypot(u - x, v - z)
        for y in (0.22, 1.858):
            tube((x, y, z), (u, y, v), 0.011, milk)
        mid = ((x + u) / 2, 1.039, (z + v) / 2)
        if panel == 1:
            g.group("FapInteriorScreen_PanelCenter")
        box(mid, (length - 0.046, 1.65, 0.014), "cloth:96b7b3", 0.005, (0, yaw, 0))
        g.group("FapInteriorScreen")
        for y in (0.247, 1.83):
            box(
                (mid[0], y, mid[2]),
                (length - 0.045, 0.019, 0.018),
                "cloth:749d98",
                0.003,
                (0, yaw, 0),
            )
        for i in range(1, 7):
            t = i / 7
            tube(
                (x + (u - x) * t, 0.233, z + (v - z) * t),
                (x + (u - x) * t, 1.845, z + (v - z) * t),
                0.011,
                "cloth:9ebbb6",
                8,
            )

    # Enameled trolley on rubber casters. Preserve the testable tray and handle.
    g.group("FapInteriorTrolley")
    for x in (2.99, 3.85):
        for z in (-2.03, -1.67):
            tube((x, 0.117, z), (x, 0.884, z), 0.014, iron)
            tube((x, 0.101, z), (x, 0.151, z), 0.019, milk)
            tube((x, 0.057, z - 0.018), (x, 0.057, z + 0.018), 0.057, rubber, 16)
            tube((x, 0.057, z - 0.021), (x, 0.057, z + 0.021), 0.036, iron, 16)
            for k in (-0.024, 0.024):
                tube((x, 0.057, z + k), (x, 0.118, z + k), 0.009, milk, 8)
            tube((x, 0.118, z - 0.025), (x, 0.118, z + 0.025), 0.01, milk)
    box((3.42, 0.321, -1.85), (0.886, 0.025, 0.39), mint, 0.007)
    for x in (2.945, 3.895):
        box((x, 0.917, -1.85), (0.015, 0.043, 0.466), milk, 0.005)
    for z in (-2.075, -1.625):
        box((3.42, 0.917, z), (0.95, 0.043, 0.015), milk, 0.005)
    lathe(
        (3.20, 0.896, -1.85),
        [
            (0, 0),
            (0.098, 0),
            (0.162, 0.088),
            (0.167, 0.092),
            (0.167, 0.102),
            (0.156, 0.102),
            (0.15, 0.089),
            (0.092, 0.012),
            (0, 0.012),
        ],
        nickel,
        28,
    )
    lathe(
        (3.615, 0.896, -1.85),
        [(0, 0), (0.065, 0), (0.069, 0.008), (0.069, 0.143), (0.065, 0.15), (0, 0.15)],
        milk,
        20,
    )
    lathe(
        (3.615, 1.046, -1.85),
        [(0, 0), (0.071, 0), (0.071, 0.014), (0.017, 0.014), (0.017, 0.031), (0, 0.031)],
        iron,
        20,
    )
    g.group("FapInteriorTrolley_TopTray")
    box((3.42, 0.884, -1.85), (0.97, 0.024, 0.47), milk, 0.006)
    g.group("FapInteriorTrolley_Handle")
    for z in (-2.014, -1.686):
        tube((3.847, 0.896, z), (3.847, 1.039, z), 0.012, iron)
    tube((3.847, 1.039, -2.026), (3.847, 1.039, -1.674), 0.013, iron)
