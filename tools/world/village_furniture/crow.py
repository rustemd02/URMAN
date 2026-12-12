"""Hooded crow. Local +Z points along the street after the runtime 90-degree yaw."""


import numpy as np


def build(g, k):
    hood, ash, slate, horn = (
        "WetSlate:222632",
        "feather:676963",
        "feather:394253",
        "WetSlate:141720",
    )

    def loft(rows, color, axis=2, side=1, n=8):
        # Sections in millimetres. Offset in Y gives the wing its camber and wrist bend.
        rings = []
        for pos, x, y, w, h in rows:
            ring = []
            for t in np.arange(n) * (2 * np.pi / n):
                pt = [x + w * np.cos(t), y + h * np.sin(t), pos]
                if axis == 0:
                    pt = [side * pos, pt[1], pt[0]]
                ring.append(pt)
            rings.append(np.array(ring) * 0.001)
        direction = np.eye(3)[axis] * side
        g.face(rings[0], color, -direction)
        for a, b in zip(rings[:-1], rings[1:]):
            c = (a.mean(0) + b.mean(0)) / 2
            for i in range(n):
                pts = [a[i - 1], a[i], b[i], b[i - 1]]
                g.face(pts, color, np.mean(pts, axis=0) - c)
        g.face(rings[-1], color, direction)

    g.group("BirdBody")
    loft(
        [
            (-155, 0, 9, 23, 17),
            (-83, 0, 4, 56, 45),
            (12, 0, -1, 83, 70),
            (62, 0, -6, 72, 61),
            (107, 0, 5, 39, 35),
        ],
        ash,
    )
    loft(
        [(46, 0, -18, 36, 35), (98, 0, 5, 53, 51), (142, 0, 20, 45, 43), (166, 0, 17, 29, 25)], hood
    )
    loft([(151, 0, 13, 26, 18), (195, 0, 14, 16, 13), (235, 0, 3, 2, 2)], horn, n=6)
    for s in (-1, 1):
        g.tube((s * 0.040, 0.029, 0.138), (s * 0.047, 0.029, 0.138), 0.007, horn, 6)
    for i in range(-2, 3):
        loft(
            [(-275 + abs(i) * 10, i * 27, 1 + abs(i) * 2, 14, 3), (-108, i * 12, 6, 14, 7)],
            slate if i % 2 else hood,
            n=4,
        )

    for s, suffix in [(-1, "L"), (1, "R")]:
        g.group("BirdWing" + suffix)
        # Inset shoulder stays inside the breast at both extremes of the Z flap.
        loft(
            [
                (-51, 0, -5, 51, 17),
                (25, -20, 2, 84, 24),
                (106, 12, 32, 89, 18),
                (169, 0, 23, 56, 9),
            ],
            slate,
            0,
            s,
            6,
        )
        for i, (reach, tip) in enumerate(
            [(299, 66), (321, 29), (322, -16), (302, -58), (275, -93), (241, -122), (202, -136)]
        ):
            loft([(116, 58 - i * 18, 29, 27, 9), (reach, tip, -18 - i * 3, 10, 2)], hood, 0, s, 4)
        # Joined secondary feathers form a broad trailing edge at the elbow.
        root = np.array([76 * s, 16, -44]) * 0.001
        lower = root - [0, 0.017, 0]
        edge = [
            np.array([s * x, y, z]) * 0.001
            for x, y, z in [
                (-14, 1, -50),
                (8, -7, -124),
                (39, -6, -137),
                (65, -3, -132),
                (88, 0, -141),
                (119, 1, -134),
                (143, 0, -140),
                (202, -35, -136),
                (147, 23, -25),
            ]
        ]
        for a, b in zip(edge, edge[1:] + edge[:1]):
            g.face([root, a, b], hood, [0, 1, 0])
            g.face([lower, a, b], hood, [0, -1, 0])
