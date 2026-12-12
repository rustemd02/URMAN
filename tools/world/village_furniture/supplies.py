"""Supply wall and low divider for the village clinic, metres in FapInteriorSet."""


def build(g):
    box, tube, lathe = g.box, g.tube, g.lathe
    enamel = "paint:d7d8c8"
    spruce = "paint:537a73"
    pine = "wood:a77852"
    nickel = "metal:939d9a"
    paper = "cloth:ede5cd"
    dark = "rubber:474941"

    # The rear wall ends at -5.63. Carcass on cleats, two equal bays,
    # matching shelf datums and shallow lips clear of the bottle bases.
    g.group("FapInteriorSupplyShelf")
    for y in (1.20, 2.094):
        box((1.70, y, -5.585), (2.28, 0.070, 0.090), pine, 0.004)
    box((1.70, 1.65, -5.530), (2.34, 0.998, 0.020), "paint:abbeb1", 0.003)
    for x in (0.55, 1.70, 2.85):
        box((x, 1.65, -5.354), (0.04, 0.998, 0.332), enamel, 0.003)
        box((x, 1.65, -5.184), (0.04, 0.998, 0.008), spruce, 0.002)
    for x in (1.125, 2.275):
        for y in (1.27, 1.71, 2.149):
            if x == 1.125 and y == 1.27:
                box((x, y - 0.006, -5.182), (1.11, 0.053, 0.012), spruce, 0.002)
                continue
            box((x, y - 0.018, -5.354), (1.11, 0.036, 0.332), enamel, 0.003)
            box((x, y - 0.006, -5.182), (1.11, 0.053, 0.012), spruce, 0.002)
        for y in (1.27, 1.71):
            for side in (-1, 1):
                u = x + side * 0.534
                tube((u, y, -5.210), (u, y + 0.063, -5.210), 0.005, nickel, 8)
            tube((x - 0.534, y + 0.063, -5.210), (x + 0.534, y + 0.063, -5.210), 0.005, nickel, 10)
    for x in (0.55, 1.70, 2.85):
        for y in (1.25, 1.69, 2.13):
            tube((x, y, -5.181), (x, y, -5.176), 0.006, nickel, 8)

    g.group("FapInteriorSupplyShelf_Low")
    box((1.125, 1.252, -5.354), (1.11, 0.036, 0.332), enamel, 0.003)

    # Narrow glass neck, rolled lip, screw cap and a blank paper wrap.
    # Shared vertical seams remain on the far side of the shelf.
    g.group("FapInteriorSupplyBottle")
    amber, greyblue = "paint:754126", "paint:678d94"
    for x, y, z, r, h, body, cap in (
        (0.743, 1.27, -5.340, 0.066, 0.235, amber, dark),
        (0.911, 1.27, -5.358, 0.066, 0.235, amber, dark),
        (1.083, 1.27, -5.334, 0.056, 0.193, amber, enamel),
        (1.361, 1.27, -5.367, 0.078, 0.307, enamel, spruce),
        (1.556, 1.27, -5.350, 0.069, 0.254, enamel, spruce),
        (1.902, 1.71, -5.377, 0.075, 0.297, greyblue, enamel),
        (2.095, 1.71, -5.358, 0.075, 0.297, greyblue, enamel),
        (2.403, 1.71, -5.370, 0.056, 0.181, amber, nickel),
        (2.547, 1.71, -5.338, 0.056, 0.181, amber, nickel),
        (2.703, 1.71, -5.368, 0.056, 0.181, amber, nickel),
    ):
        base = (x, y, z)
        lathe(
            base,
            [
                (r * a, h * b)
                for a, b in (
                    (0, 0),
                    (0.89, 0),
                    (0.98, 0.024),
                    (1, 0.06),
                    (1, 0.656),
                    (0.96, 0.705),
                    (0.82, 0.75),
                    (0.52, 0.795),
                    (0.438, 0.825),
                    (0.438, 0.871),
                    (0.498, 0.875),
                    (0.498, 0.898),
                    (0, 0.898),
                )
            ],
            body,
            16,
        )
        lathe(
            base,
            [
                (r * a, h * b)
                for a, b in ((0, 0.898), (0.524, 0.898), (0.524, 0.986), (0.476, 1), (0, 1))
            ],
            cap,
            16,
        )
        lathe(base, [(r + 0.0009, h * 0.16), (r + 0.0009, h * 0.56)], paper, 16)
        lathe(base, [(r + 0.0015, h * 0.207), (r + 0.0015, h * 0.235)], spruce, 16)

    # Covered enamel jars, distinct lid grips and turned-over metal rims.
    g.group("FapInteriorSupplyTin")
    for x, y, z, r, h in (
        (1.91, 1.27, -5.35, 0.105, 0.174),
        (2.17, 1.27, -5.37, 0.105, 0.174),
        (2.46, 1.27, -5.36, 0.092, 0.225),
        (2.69, 1.27, -5.351, 0.084, 0.144),
        (0.781, 1.71, -5.357, 0.106, 0.166),
        (1.05, 1.71, -5.365, 0.106, 0.166),
        (1.432, 1.71, -5.366, 0.122, 0.207),
    ):
        base = (x, y, z)
        lathe(
            base,
            [
                (0, 0),
                (r - 0.008, 0),
                (r, 0.008),
                (r, h - 0.014),
                (r + 0.003, h - 0.012),
                (r + 0.003, h),
                (r - 0.004, h + 0.005),
                (0, h + 0.005),
            ],
            enamel,
            18,
        )
        lathe(base, [(r + 0.004, h - 0.011), (r + 0.004, h - 0.004)], spruce, 18)
        for side in (-1, 1):
            tube(
                (x + side * 0.026, y + h + 0.004, z),
                (x + side * 0.026, y + h + 0.026, z),
                0.004,
                nickel,
                8,
            )
        tube((x - 0.03, y + h + 0.026, z), (x + 0.03, y + h + 0.026, z), 0.004, nickel, 8)

    # Keep clear of the hooks on the left. No invented text.
    g.group("FapInteriorNoticeBoard")
    cx = -1.52
    for side in (-1, 1):
        box((cx, 2.30 + side * 0.588, -5.595), (1.84, 0.054, 0.070), pine, 0.006)
        box((cx + side * 0.893, 2.30, -5.595), (0.054, 1.122, 0.070), pine, 0.006)
        for v in (1.774, 2.826):
            x = cx + side * 0.893
            tube((x, v, -5.56), (x, v, -5.556), 0.008, nickel, 10)
    for dx, y, w, h, ang, c in (
        (-0.57, 2.51, 0.38, 0.31, 3, paper),
        (-0.192, 2.38, 0.290, 0.467, -2, "cloth:d9e3dc"),
        (0.476, 2.46, 0.425, 0.302, 0, paper),
        (0.364, 2.024, 0.29, 0.357, 4, "cloth:e3d3af"),
        (-0.512, 2.037, 0.329, 0.407, -5, "cloth:ecebe0"),
    ):
        box((cx + dx, y, -5.582), (w, h, 0.004), c, 0, (0, 0, ang))
        tube((cx + dx, y + h * 0.42, -5.584), (cx + dx, y + h * 0.42, -5.567), 0.010, spruce, 10)

    g.group("FapInteriorNoticeBoard_Panel")
    box((cx, 2.30, -5.607), (1.74, 1.156, 0.046), "wood:b98e62", 0.006)

    # Low, fixed divider. Three opaque upper panes admit no sightlines.
    g.group("FapInteriorPartition")
    x = 4.14
    for z in (-1.62, 0.18):
        box((x, 0.009, z), (0.177, 0.018, 0.158), nickel, 0.003)
        box((x, 0.867, z), (0.104, 1.698, 0.088), spruce, 0.008)
        for side in (-1, 1):
            tube((x + side * 0.071, 0.018, z), (x + side * 0.071, 0.026, z), 0.009, dark, 8)
    for y, h in ((0.126, 0.104), (0.972, 0.094), (1.676, 0.080)):
        box((x, y, -0.72), (0.081, h, 1.712), spruce, 0.005)
    for z in (-1.005, -0.435):
        for y, h in ((0.5515, 0.747), (1.3275, 0.617)):
            box((x, y, z), (0.068, h, 0.047), spruce, 0.004)
    for z, width in ((-1.30225, 0.5475), (-0.72, 0.523), (-0.13775, 0.5475)):
        if z != -0.72:
            box((x, 0.5515, z), (0.037, 0.747, width), enamel, 0.004)
        box((x, 1.3275, z), (0.014, 0.617, width), "paint:b7cfca", 0.003)
        for side in (-1, 1):
            for y in (0.212, 0.891):
                box((x + side * 0.022, y, z), (0.009, 0.028, width - 0.03), "paint:b1bbad", 0.002)
    box((x, 1.743, -0.72), (0.149, 0.054, 1.954), pine, 0.009)
    g.group("FapInteriorPartition_Panel")
    box((x, 0.5515, -0.72), (0.037, 0.747, 0.523), enamel, 0.004)
