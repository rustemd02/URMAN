"""Village clinic porch, boards and shed drainage. Metres in each kit component."""

from math import atan, degrees


def build(g):
    box, tube = g.box, g.tube
    sea = "paint:2b6070"
    blue = "paint:407c88"
    cream = "paint:e3e5d7"
    slate = "metal:527882"
    zinc = "metal:9daeb0"
    bolt = "metal:55605c"
    concrete = "paint:9f9e94"
    stone = "paint:817f74"
    oak = "wood:8b6646"

    def section(root, part):
        g.group(root + "_" + part)

    def pin(x, y, z):
        tube((x, y, z - 0.006), (x, y, z + 0.004), 0.008, bolt, 8)

    # Keep the whole deck as one continuous contact surface for both jambs
    # and the enamel cup. The service landing has a recessed concrete plinth.
    porch = "FapEntryPorch"
    section(porch, "Deck")
    box((0, 0.4, 0.34), (3.3, 0.20, 1.62), concrete, 0.005)
    section(porch, "Threshold")
    box((-0.12, 0.54, -0.03), (1.5, 0.08, 0.34), stone, 0.003)
    section(porch, "Plinth")
    box((0, 0.15, 0.34), (3.19, 0.30, 1.54), stone, 0.008)
    for i, (w, h, z) in enumerate(((2.74, 0.38, 1.2), (2.92, 0.25, 1.55), (3.10, 0.12, 1.9))):
        section(porch, f"Step_{i:02d}")
        box((-0.04, h / 2, z), (w, h, 0.46), concrete, 0.004)
        # Recessed edge trim sits on the vertical riser, clear of the tread.
        section(porch, "Nosing")
        box((-0.04, h - 0.028, z + 0.231), (w - 0.036, 0.028, 0.004), stone, 0.001)

    slope = degrees(atan(0.27 / 1.79))
    section(porch, "RainCanopy")
    box((0, 3.385, 1.125), (3.9, 0.138, 1.79), slate, 0.005, (slope, 0, 0))
    section(porch, "CanopyFascia")
    box((0, 3.25, 2.03), (4.04, 0.24, 0.18), sea, 0.009)
    section(porch, "DoorHeaderPlaque")
    box((-0.12, 3.25, 2.14), (1.28, 0.173, 0.045), cream, 0.006)
    section(porch, "Trim")
    for x in (-0.716, 0.476):
        pin(x, 3.25, 2.163)
    # Purlins span the posts. The runtime supplies eleven raised seams, a
    # fluorescent fitting centred at z=1.033 and the two sloping hand grips.
    box((0, 3.245, 0.931), (3.82, 0.18, 0.176), sea, 0.006)
    for i in (-1, 1):
        suffix = "L" if i < 0 else "R"
        x = 1.42 * i
        section(porch, "Post_" + suffix)
        box((x, 1.842, 0.94), (0.22, 2.684, 0.22), sea, 0.012)
        section(porch, "PostCap_" + suffix)
        box((x, 3.16, 0.94), (0.34, 0.103, 0.32), cream, 0.008)
        section(porch, "Brace" + ("Left" if i < 0 else "Right"))
        box((0.99 * i, 2.91, 0.94), (0.975, 0.101, 0.121), cream, 0.006, (0, 0, -36 * i))
        section(porch, "RailPost_" + suffix)
        box((1.33 * i, 0.693, 1.55), (0.072, 0.886, 0.072), sea, 0.007)
        section(porch, "Rail_" + suffix)
        tube((i * 1.33, 0.924, 1.006), (i * 1.33, 0.69, 1.55), 0.022, sea)
        tube((i * 1.33, 0.615, 1.006), (i * 1.33, 0.385, 1.55), 0.022, sea)
        section(porch, "Trim")
        box((1.33 * i, 0.264, 1.55), (0.149, 0.028, 0.146), zinc, 0.004)
        for k in (-1, 1):
            tube(
                (i * 1.33 + k * 0.054, 0.277, 1.55),
                (i * 1.33 + k * 0.054, 0.289, 1.55),
                0.009,
                bolt,
                6,
            )
        for y in (0.576, 2.695):
            pin(x, y, 1.061)
        box((1.894 * i, 3.34, 1.125), (0.108, 0.134, 1.796), cream, 0.005, (slope, 0, 0))

    # Mounted on the shed at local z=1.28. Brackets meet the shed front
    # (z=-.11 here) and the underside of the falling metal roof.
    awning = "FapRainAwning"
    section(awning, "Canopy")
    box((0, 2.72, 0.20), (3.30, 0.12, 1.65), slate, 0.004, (8, 0, 0))
    section(awning, "Fascia")
    box((0, 2.58, 1.01), (3.42, 0.18, 0.10), blue, 0.006)
    section(awning, "Seams")
    for i in range(-4, 5):
        box((i * 0.37, 2.784, 0.209), (0.017, 0.018, 1.638), zinc, 0.003, (8, 0, 0))
    for sign in (-1, 1):
        x = sign * 1.25
        section(awning, "Brace_" + ("L" if sign < 0 else "R"))
        box((x, 2.356, -0.061), (0.09, 0.68, 0.108), sea, 0.005)
        box((x, 2.60, 0.442), (0.071, 0.058, 1.095), sea, 0.005, (8, 0, 0))
        tube((x, 2.07, -0.023), (x, 2.535, 0.798), 0.033, sea)
        section(awning, "Seams")
        for y in (2.133, 2.443):
            pin(x, y, -0.007)
    section(awning, "Gutter")
    box((0, 2.508, 1.106), (3.30, 0.018, 0.105), zinc, 0.006)
    for z in (1.061, 1.15):
        box((0, 2.545, z), (3.30, 0.086, 0.013), zinc, 0.003)
    for x in (-1.644, 1.644):
        box((x, 2.545, 1.106), (0.012, 0.086, 0.104), zinc, 0.003)
    section(awning, "Downpipe")
    tube((1.48, 0.265, 0.98), (1.48, 2.405, 0.98), 0.052, zinc, 16)
    tube((1.48, 2.405, 0.98), (1.48, 2.515, 1.105), 0.052, zinc, 16)
    for y in (0.31, 1.355, 2.392):
        tube((1.48, y - 0.023, 0.98), (1.48, y + 0.023, 0.98), 0.061, bolt, 16)
    tube((1.48, 0.265, 0.98), (1.48, 0.154, 1.087), 0.052, zinc, 16)
    # Node origin is restored to (1.48,.08,.98) for terrain placement.
    section(awning, "DrainFoot")
    box((1.48, 0.08, 0.98), (0.22, 0.10, 0.22), stone, 0.008)

    for large in (True, False):
        board = "FapNoticeBoard" if large else "FapWayfindingBoard"
        span, post, y, face, low, high, roof, pitch, depth = (
            (1, 0.86, 1.62, 1.1, 1.04, 2.2, 2.3, 4, 0.62)
            if large
            else (0.91, 0.78, 1.55, 1.02, 0.98, 2.12, 2.22, 5, 0.55)
        )
        # Display face is behind the retained FapWayfindingLabel at z=.15.
        section(board, "FaceBlank")
        box((0, y, 0.077), (2 * span - 0.06, face, 0.048), oak if large else sea, 0.005)
        if large:
            section(board, "LowerFoot")
            box((0, 0.07, -0.08), (2.30, 0.14, 0.34), stone, 0.012)
        for sign in (-1, 1):
            suffix = "L" if sign < 0 else "R"
            x = post * sign
            if not large:
                section(board, "Foot_" + suffix)
                box((x, 0.06, -0.02), (0.32, 0.12, 0.50), stone, 0.009)
            base = 0.14 if large else 0.12
            section(board, "Post_" + suffix)
            box(
                (x, (high + 0.04 + base) / 2, -0.019),
                (0.148, high + 0.04 - base, 0.144),
                blue,
                0.009,
            )
            section(board, "Frame_" + suffix)
            box((span * sign, y, 0.13), (0.12, high - low - 0.14, 0.118), cream, 0.005)
            section(board, "Fixings")
            box((x, base + 0.094, -0.019), (0.163, 0.188, 0.161), slate, 0.006)
            box((x, base + 0.01, -0.019), (0.225, 0.02, 0.205), zinc, 0.004)
            for yy in (low, high):
                pin(x, yy, 0.189)
            pin(x, base + 0.135, 0.062)
        for tag, h in [("FrameTop", high), ("FrameBottom", low)]:
            section(board, tag)
            box((0, h, 0.13), (2 * span + 0.14, 0.14, 0.118), cream, 0.006)
        section(board, "TopCap")
        width = 2.34 if large else 2.22
        box((0, roof, 0), (width, 0.107, depth), slate, 0.006, (pitch, 0, 0))
        for sign in (-1, 1):
            box(
                (0, roof - 0.008 - sign * 0.021, sign * (depth / 2 - 0.012)),
                (width, 0.116, 0.021),
                slate,
                0.004,
            )
