"""Small school fittings. Local origins match the square interior meshes."""

import numpy as np


def soft(g, rows, color, sides=10):
    """Horizontal oval sections (height, offset x/z, two radii), in millimetres."""
    t = np.arange(sides) * (2 * np.pi / sides)
    rings = [
        np.stack((x + w * np.cos(t), np.full(sides, y), z + d * np.sin(t)), 1) * 0.001
        for y, x, z, w, d in rows
    ]
    g.face(rings[0], color, [0, -1, 0])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(sides):
            mid = t[i] - np.pi / sides
            g.face([a[i - 1], a[i], b[i], b[i - 1]], color, [np.cos(mid), 0, np.sin(mid)])
    g.face(rings[-1], color, [0, 1, 0])


def coat(g, i, color, trim, hem, lean):
    g.group("SmallCoat" + str(i))
    wool = "cloth:" + color
    binding = "cloth:" + trim
    button = "paint:302e2e"
    soft(
        g,
        [
            (hem, lean, 0, 110, 40),
            (hem + 16, lean, 0, 113, 42),
            (-10, lean * 0.6, 2, 91, 39),
            (151, 0, 0, 102, 39),
            (210, 0, 0, 89, 37),
            (253, 0, -1, 40, 29),
        ],
        wool,
        12,
    )
    # Turn-down collar and a hanging loop that reaches the metal hook.
    soft(g, [(206, 0, 7, 52, 36), (245, 0, 2, 65, 41), (268, 0, -2, 49, 32)], binding)
    for sign in (-1, 1):
        g.tube((sign * 0.025, 0.249, -0.01), (sign * 0.002, 0.307, 0.001), 0.005, wool, 6)
        shift = sign * lean
        soft(
            g,
            [
                (-151 + shift, sign * 106, 34, 27, 24),
                (-83, sign * 112, 32, 28, 26),
                (54, sign * 111, 16, 30, 30),
                (164, sign * 96, 2, 37, 35),
                (204, sign * 85, 1, 26, 26),
            ],
            wool,
            8,
        )
        soft(
            g,
            [(-161 + shift, sign * 106, 35, 26, 24), (-127 + shift, sign * 108, 34, 29, 25)],
            binding,
            8,
        )
        g.box(
            (sign * 0.052 + lean * 0.0006, -0.077, 0.033),
            (0.052, 0.015, 0.011),
            binding,
            0,
            (0, sign * 10, sign * 22),
        )
    g.box(
        (lean * 0.0004, (hem + 207) * 0.0005, 0.04),
        (0.014, (207 - hem) * 0.001, 0.009),
        binding,
        0,
        (0, 0, lean * 0.11),
    )
    for y in (0.16, 0.075, -0.01, -0.095, -0.18):
        x = (0.207 - y) * lean * 0.002
        g.tube((x, y, 0.04), (x, y, 0.049), 0.008, button, 8)


def wardrobe(g):
    iron = "metal:595352"
    g.group("HookRail")
    g.box((0, 0, -0.006), (2.6, 0.06, 0.062), "wood:865937", 0.004)
    for x in (-1.258, 0, 1.258):
        g.tube((x, 0, 0.024), (x, 0, 0.028), 0.006, iron, 8)
    g.group("Hook")
    g.box((0, 0.018, -0.012), (0.025, 0.05, 0.009), iron, 0.003)
    g.tube((0, 0.02, -0.012), (0, -0.03, 0.026), 0.007, iron, 8)
    g.tube((0, -0.03, 0.026), (0, -0.006, 0.045), 0.007, iron, 8)
    g.tube((0, -0.008, 0.043), (0, -0.002, 0.048), 0.011, iron, 8)
    for spec in [
        (1, "934438", "67302b", -241, 7),
        (2, "435a70", "293d52", -282, -6),
        (4, "6c7d73", "414e44", -194, 3),
        (6, "455773", "a79978", -215, -8),
        (7, "876246", "503f33", -279, 6),
    ]:
        coat(g, *spec)
    blue = "cloth:2b4d86"
    cuff = "cloth:193562"
    yarn = "cloth:e8d7b4"
    for name, s in [("MittenA", -1), ("MittenB", 1)]:
        g.group(name)
        soft(
            g,
            [
                (-94, 0, 0, 11, 8),
                (-84, 0, 0, 26, 15),
                (-60, 0, 0, 35, 20),
                (5, 0, 0, 36, 21),
                (49, 0, 0, 28, 16),
            ],
            blue,
            12,
        )
        soft(
            g,
            [
                (-43, s * 53, 8, 7, 7),
                (-32, s * 48, 9, 13, 12),
                (-1, s * 34, 8, 15, 14),
                (21, s * 22, 6, 12, 10),
            ],
            blue,
            8,
        )
        soft(g, [(39, 0, 0, 31, 17), (91, 0, 0, 34, 19), (96, 0, 0, 31, 17)], cuff)
        for y in (54, 67):
            soft(g, [(y, 0, 0, 34, 19), (y + 5, 0, 0, 34, 19)], yarn)
        for x in (-0.016, 0, 0.016):
            g.box(
                (x, 0.003, 0.0205 - abs(x) * 0.25), (0.008, 0.008, 0.003), yarn, 0, (0, x * 42, 45)
            )
    g.group("MittenString")
    # This pair has its own wall fitting beyond the end of the long rail.
    g.box((0, 0.161, -0.11), (0.054, 0.062, 0.025), "wood:865937", 0.005)
    g.tube((0, 0.16, -0.102), (0, 0.148, 0.004), 0.006, iron, 8)
    g.tube((0, 0.148, 0.004), (0, 0.166, 0.018), 0.006, iron, 8)
    for s, h in [(-1, 0), (1, -0.01)]:
        path = [
            (s * 0.059, 0.087 + h, 0),
            (s * 0.039, 0.107 + h * 0.5, -0.001),
            (s * 0.018, 0.137, 0),
            (s * 0.005, 0.156, 0),
            (0, 0.158, 0),
        ]
        for a, b in zip(path[:-1], path[1:]):
            g.tube(a, b, 0.003, yarn, 6)


def museum(g):
    g.group("MuseumCase")
    wood = "wood:916541"
    dark = "wood:59422f"
    oak = "wood:b28556"
    brass = "metal:bd9050"
    felt = "cloth:334c45"
    g.box((0, -0.396, 0), (1.925, 0.108, 0.62), dark)
    g.box((0, -0.015, 0), (1.968, 0.68, 0.652), wood, 0.008)
    for j in range(4):
        x = (j - 1.5) * 0.484
        g.box((x, -0.018, 0.334), (0.476, 0.646, 0.018), oak, 0.004)
        g.box((x, -0.018, 0.345), (0.409, 0.572, 0.009), wood)
        handle = x + (0.171 if j % 2 == 0 else -0.171)
        g.tube((handle, 0.175, 0.346), (handle, 0.175, 0.365), 0.009, brass, 8)
        g.tube((handle, 0.175, 0.364), (handle, 0.175, 0.375), 0.017, brass, 10)
    g.box((0, 0.367, 0), (1.97, 0.112, 0.652), dark)
    g.box((0, 0.432, 0), (2, 0.036, 0.7), oak, 0.005)
    g.box((0, 0.452, 0), (1.9, 0.004, 0.604), felt)
    for s in (-1, 1):
        for x in (-0.95, 0.95):
            g.box((x, 0.646, s * 0.30), (0.028, 0.39, 0.028), wood)
        for y in (0.462, 0.85):
            g.box((0, y, s * 0.30), (1.94, 0.027, 0.035), wood)
            g.box((s * 0.95, y, 0), (0.035, 0.027, 0.565), wood)
        g.box((0, 0.837, s * 0.309), (1.89, 0.005, 0.006), brass)
    # A pair of plain, edged pennants and brooches. Leave the right corner open.
    for sign in (-1, 1):
        x = sign * 0.527
        g.tube((x, 0.453, -0.242), (x, 0.77, -0.242), 0.005, brass, 8)
        g.tube((x - 0.093, 0.76, -0.238), (x + 0.093, 0.76, -0.238), 0.005, brass, 8)
        for z, normal in [(-0.236, -1), (-0.232, 1)]:
            p = [
                (x + u, y, z)
                for u, y in [
                    (-0.079, 0.76),
                    (-0.079, 0.62),
                    (0, 0.571),
                    (0.079, 0.62),
                    (0.079, 0.76),
                ]
            ]
            g.face(p, "cloth:883931", [0, 0, normal])
        for s in (-1, 1):
            g.tube((x, 0.571, -0.231), (x + s * 0.079, 0.62, -0.231), 0.0025, brass, 5)
        g.tube((x, 0.571, -0.231), (x, 0.55, -0.231), 0.004, brass, 6)
        for dx in (-0.027, 0.027):
            g.tube((x + dx, 0.453, 0.11), (x + dx, 0.461, 0.11), 0.017, brass, 10)
    for i in range(5):
        g.group("Medal" + str(i))
        alloy = [brass, "metal:b4aca2", "metal:ac6540"][i % 3]
        ribbon = ["cloth:963e31", "cloth:365777", "cloth:476659"][i % 3]
        g.box((0, -0.014, -0.052), (0.149, 0.024, 0.25), "cloth:692e33", 0.004)
        g.box((0, -0.001, -0.088), (0.046, 0.005, 0.145), ribbon)
        for s in (-1, 1):
            g.box((s * 0.016, 0.002, -0.088), (0.004, 0.001, 0.145), "cloth:e8d7b4")
        g.lathe(
            (0, 0, 0),
            [
                (0, -0.002),
                (0.036, -0.002),
                (0.039, 0),
                (0.039, 0.006),
                (0.036, 0.009),
                (0.033, 0.009),
                (0.032, 0.006),
                (0, 0.006),
            ],
            alloy,
            16,
        )
        g.tube((0, 0.006, 0), (0, 0.009, 0), 0.018, alloy, 12)


def build(g):
    wardrobe(g)
    museum(g)
    g.group("GeraniumPot")
    g.lathe(
        (0, 0, 0),
        [
            (0, -0.08),
            (0.072, -0.08),
            (0.085, -0.067),
            (0.085, -0.059),
            (0.059, -0.059),
            (0.079, 0.05),
            (0.086, 0.05),
            (0.086, 0.077),
            (0.078, 0.08),
            (0.072, 0.08),
            (0.072, 0.065),
            (0, 0.065),
        ],
        "paint:a25b40",
        16,
    )
    g.tube((0, 0.065, 0), (0, 0.067, 0), 0.071, "wood:392f24", 16)
