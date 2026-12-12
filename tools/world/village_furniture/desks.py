"""FAP records station and freestanding reception counter, metres above room floor."""


def build(g):
    box, tube = g.box, g.tube
    walnut = "wood:784b35"
    edge = "wood:a87651"
    shadow = "wood:4b3027"
    drawer = "wood:89583c"
    pine = "wood:c39869"
    green = "paint:709186"
    dark_green = "paint:49695f"
    ivory = "paint:ded9c6"
    brass = "metal:b49964"
    paper = "cloth:ebe4d0"
    card = "cloth:c8b68e"
    covers = ("cloth:486867", "cloth:975442", card, "cloth:486867", card)

    def pull(x, y, z):
        for side in (-0.061, 0.061):
            tube((x + side, y, z), (x + side, y, z + 0.024), 0.007, brass, 6)
        tube((x - 0.068, y, z + 0.024), (x + 0.068, y, z + 0.024), 0.008, brass, 8)

    def binders(left, base, face, count):
        for i in range(count):
            x = left + 0.033 + i * 0.069
            h = (0.282, 0.297, 0.281, 0.303, 0.294)[i % 5]
            box((x, base + h / 2, face - 0.113), (0.066, h, 0.226), covers[i % 5], 0.004)
            # Printed labels and finger holes are flush against the file spines.
            front = face + 0.001
            g.face(
                [
                    (x + dx, base + h + dy, front)
                    for dx, dy in [
                        (-0.0215, -0.1175),
                        (0.0215, -0.1175),
                        (0.0215, -0.0365),
                        (-0.0215, -0.0365),
                    ]
                ],
                paper,
                (0, 0, 1),
            )
            g.face(
                [
                    (x + dx, base + 0.044 + dy, front)
                    for dx, dy in [
                        (0.011, 0),
                        (0.008, 0.008),
                        (0, 0.011),
                        (-0.008, 0.008),
                        (-0.011, 0),
                        (-0.008, -0.008),
                        (0, -0.011),
                        (0.008, -0.008),
                    ]
                ],
                shadow,
                (0, 0, 1),
            )

    # The interaction ray targets PaperStack, the separate repaired lamp is
    # placed by Exploration at (1.17, top, -4.15) with a 180 mm radius foot.
    desk = "FapInteriorRecordsDesk"
    g.group(desk + "_Top")
    box((0, 0.909, -4.12), (3.52, 0.062, 1.12), walnut, 0.011)
    g.group(desk)
    box((0, 0.883, -4.12), (3.532, 0.018, 1.126), edge, 0.005)
    for x in (-1.245, 1.245):
        box((x, 0.047, -4.12), (0.75, 0.094, 0.871), shadow, 0.008)
        box((x, 0.48, -4.12), (0.825, 0.788, 0.947), walnut, 0.012)
        box((x, 0.106, -4.12), (0.84, 0.043, 0.958), edge, 0.006)
        for y in (0.22, 0.396, 0.572, 0.748):
            box((x, y, -3.629), (0.762, 0.166, 0.037), drawer, 0.006)
            box((x, y, -3.608), (0.702, 0.118, 0.008), walnut, 0.003)
            pull(x, y, -3.604)
            box((x - 0.239, y, -3.603), (0.115, 0.049, 0.004), brass)
            box((x - 0.239, y, -3.60), (0.103, 0.037, 0.002), card)
    box((0, 0.562, -4.514), (1.682, 0.634, 0.044), walnut, 0.006)
    box((0, 0.248, -4.511), (1.687, 0.046, 0.069), edge, 0.006)
    box((0, 0.792, -4.095), (1.675, 0.168, 0.922), shadow, 0.007)
    for x in (-0.411, 0.411):
        box((x, 0.791, -3.622), (0.812, 0.151, 0.034), drawer, 0.007)
        pull(x, 0.79, -3.605)

    # Three filing bays on the desk. Bottom rows face the clerk, with
    # unmatched cloth bindings and empty label holders rather than fake text.
    box((-1.038, 1.348, -4.639), (1.326, 0.816, 0.027), walnut, 0.004)
    for x in (-1.688, -1.249, -0.825, -0.388):
        box((x, 1.348, -4.462), (0.026, 0.816, 0.33), drawer, 0.004)
    for x in (-1.4685, -1.037, -0.6065):
        w = 0.398 if x == -1.037 else 0.413
        box((x, 1.305, -4.462), (w, 0.026, 0.33), edge, 0.004)
    box((-1.038, 1.772, -4.455), (1.357, 0.032, 0.381), edge, 0.006)
    binders(-1.658, 0.94, -4.331, 5)
    binders(-1.217, 0.94, -4.315, 4)
    binders(-0.79, 1.318, -4.312, 5)
    for x, y in [(-0.615, 0.94), (-1.47, 1.318), (-1.04, 1.318)]:
        for i in range(3):
            box(
                (x + 0.005 * (i % 2), y + 0.033 + i * 0.066, -4.432),
                (0.338, 0.066, 0.247),
                covers[(i + 2) % 5],
                0.004,
            )
            box((x, y + 0.033 + i * 0.066, -4.307), (0.202, 0.034, 0.004), card)

    # Notched file tray with a stack underneath the lip.
    box((-0.803, 0.951, -3.926), (0.664, 0.022, 0.438), shadow, 0.004)
    for x in (-1.124, -0.482):
        box((x, 0.998, -3.926), (0.022, 0.072, 0.438), drawer, 0.004)
    box((-0.803, 0.998, -4.134), (0.62, 0.072, 0.022), drawer, 0.004)
    for x in (-1.005, -0.601):
        box((x, 0.983, -3.717), (0.216, 0.042, 0.02), drawer, 0.004)
    box((-0.802, 0.981, -3.922), (0.568, 0.038, 0.349), card, 0.003)
    # The original stack centre and top height remain unchanged. Reducing
    # depth to 310 mm leaves the desk centre clear for its surface probe.
    g.group(desk + "_PaperStack")
    box((0.20, 0.95, -3.94), (0.60, 0.020, 0.31), card, 0.002)
    box((0.20, 0.967, -3.94), (0.589, 0.014, 0.305), paper, 0.001)
    box((0.20, 0.976, -3.94), (0.598, 0.004, 0.308), covers[3], 0.001)
    box((0.20, 0.998, -3.94), (0.591, 0.04, 0.30), paper, 0.002)
    box((0.20, 1.019, -3.94), (0.589, 0.002, 0.305), card)
    box((0.20, 1.0225, -3.94), (0.57, 0.005, 0.292), paper, 0.001)

    counter = "FapInteriorReceptionCounter"
    g.group(counter + "_Top")
    box((2.95, 0.932, 0.70), (2.02, 0.056, 0.82), pine, 0.01)
    g.group(counter)
    box((2.95, 0.902, 0.70), (2.018, 0.016, 0.818), walnut, 0.004)
    box((2.95, 0.05, 0.70), (1.702, 0.10, 0.565), dark_green, 0.006)
    box((2.95, 0.496, 0.70), (1.802, 0.796, 0.656), green, 0.008)
    for side in (-1, 1):
        x = 2.95 + side * 0.88
        box((x, 0.496, 0.70), (0.066, 0.796, 0.715), dark_green, 0.007)
        for z in (0.353, 1.048):
            box((2.95 + side * 0.444, 0.478, z), (0.824, 0.612, 0.048), ivory, 0.005)
            box(
                (2.95 + side * 0.444, 0.478, z + (0.024 if z > 1 else -0.024)),
                (0.772, 0.55, 0.013),
                green,
                0.004,
            )
        box((2.95 + side * 0.444, 0.837, 1.047), (0.825, 0.10, 0.043), dark_green, 0.004)
        pull(2.95 + side * 0.444, 0.837, 1.068)
    for z in (0.346, 1.053):
        box((2.95, 0.478, z), (0.061, 0.612, 0.052), dark_green, 0.004)
        box((2.95, 0.144, z), (1.83, 0.061, 0.061), walnut, 0.008)
    # Register book and a little enamel pencil cup stay clear of the centre.
    box((2.36, 0.965, 0.68), (0.34, 0.01, 0.26), covers[1], 0.003)
    box((2.36, 0.984, 0.68), (0.322, 0.028, 0.242), paper, 0.003)
    box((2.36, 1.003, 0.68), (0.34, 0.01, 0.26), covers[1], 0.003)
    box((2.197, 0.984, 0.68), (0.019, 0.046, 0.26), walnut, 0.004)
    g.lathe(
        (3.639, 0.96, 0.522),
        [
            (0, 0),
            (0.043, 0),
            (0.048, 0.011),
            (0.048, 0.111),
            (0.051, 0.114),
            (0.051, 0.12),
            (0.043, 0.12),
            (0.043, 0.012),
            (0, 0.012),
        ],
        ivory,
        16,
    )
    for i, dx in enumerate((-0.031, 0.021, 0.054)):
        tube(
            (3.633 + 0.011 * i, 0.973, 0.522),
            (3.639 + dx, 1.153 - 0.013 * i, 0.522 + 0.021 * (i - 1)),
            0.005,
            (edge, dark_green, walnut)[i],
            6,
        )
