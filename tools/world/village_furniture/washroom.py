"""FAP washstand. World coordinates here are local to the clinic kit."""

from math import cos, pi, sin

import numpy as np

PREFIX = "FapInteriorWashUnit_"
ORIGINS = {
    PREFIX + key: value
    for key, value in {
        "Basin": (0.19, 0, 0),
        "BasinInset": (0.19, 0, 0),
        "Body": (0.19, 0, 0),
        "Towel": (0.19, 0, 0),
        "TowelRail": (0.19, 0, 0),
        "FootFront": (5.245, 0.095, 1.20),
        "FootBack": (5.245, 0.095, 1.92),
        "FaucetStem": (5.47, 1.015, 1.56),
        "FaucetSpout": (5.39, 1.065, 1.56),
        "Splash": (5.58, 1.7, 1.56),
    }.items()
}


def build(g):
    sage, edge = "paint:8aa79b", "paint:527569"
    nickel, dark = "metal:939d9c", "metal:485353"
    white, linen = "paint:dce2d8", "cloth:dcd6bd"

    def part(key):
        g.group(PREFIX + key)

    # Continuous shell from outside bottom to the rounded lip and back to the strainer.
    part("Basin")
    last = None
    for cx, y, width, depth, corner in [
        (5.16, 0.750, 0.12, 0.22, 0.07),
        (5.19, 0.855, 0.245, 0.38, 0.07),
        (5.23, 0.855, 0.30, 0.46, 0.075),
        (5.23, 0.865, 0.31, 0.47, 0.085),
        (5.23, 0.929, 0.31, 0.47, 0.085),
        (5.23, 0.94, 0.299, 0.459, 0.074),
        (5.19, 0.94, 0.231, 0.371, 0.095),
        (5.19, 0.931, 0.22, 0.36, 0.085),
        (5.18, 0.85, 0.188, 0.31, 0.094),
        (5.16, 0.795, 0.132, 0.231, 0.095),
        (5.16, 0.78, 0.09, 0.19, 0.072),
    ]:
        ring = []
        for i in range(4):
            sx, sz = [(1, 1), (-1, 1), (-1, -1), (1, -1)][i]
            for j in range(3):
                a = (i + j * 0.5) * pi * 0.5
                ring.append(
                    [
                        cx + sx * (width - corner) + corner * cos(a),
                        y,
                        1.56 + sz * (depth - corner) + corner * sin(a),
                    ]
                )
        if last is None:
            g.face(ring, white, [0, -1, 0])
        else:
            for i in range(len(ring)):
                g.current[white].append(np.array([last[i - 1], ring[i - 1], ring[i], last[i]]))
        last = ring
    g.face(last, white, [0, 1, 0])
    part("BasinInset")
    g.lathe(
        (5.16, 0.78, 1.56),
        [(0.024, 0), (0.022, 0.004), (0.015, 0.004), (0.012, 0.001), (0, 0.001)],
        nickel,
        12,
    )
    part("Body")
    # Open cabinet under the bowl. Side panels bear on the flat underside at z=1.56±.4175.
    for sign in (-1, 1):
        z = 1.56 + sign * 0.4175
        g.box((5.235, 0.5225, z), (0.550, 0.665, 0.045), sage)
        g.box((4.948, 0.51, 1.56 + sign * 0.199), (0.026, 0.63, 0.391), sage, 0.003)
        g.box((4.934, 0.51, 1.56 + sign * 0.199), (0.005, 0.537, 0.302), edge)
        g.box((4.931, 0.51, 1.56 + sign * 0.199), (0.004, 0.529, 0.294), sage)
        pz = 1.56 + sign * 0.062
        for y in (0.60, 0.70):
            g.box((4.918, y, pz), (0.034, 0.012, 0.014), nickel)
        g.box((4.902, 0.65, pz), (0.013, 0.113, 0.015), nickel, 0.003)
    g.box((5.235, 0.206, 1.56), (0.55, 0.032, 0.79), edge)
    g.box((4.97, 0.837, 1.56), (0.045, 0.036, 0.79), edge)
    g.box((4.971, 0.507, 1.56), (0.018, 0.588, 0.028), edge)
    for label, z in [("FootFront", 1.20), ("FootBack", 1.92)]:
        part(label)
        g.box((5.245, 0.168, z), (0.46, 0.044, 0.12), dark)
        for x in (5.042, 5.448):
            g.box((x, 0.079, z), (0.043, 0.142, 0.054), dark)
            g.box((x, 0.006, z), (0.054, 0.012, 0.063), dark)
    part("FaucetStem")
    g.lathe(
        (5.47, 0.94, 1.56),
        [
            (0.033, 0),
            (0.033, 0.008),
            (0.021, 0.013),
            (0.021, 0.093),
            (0.025, 0.108),
            (0.025, 0.14),
            (0.015, 0.146),
            (0, 0.146),
        ],
        nickel,
        10,
    )
    g.box((5.445, 1.107, 1.56), (0.10, 0.012, 0.026), nickel, 0.003)
    g.tube((5.47, 1.078, 1.56), (5.47, 1.103, 1.56), 0.012, nickel, 8)
    part("FaucetSpout")
    g.tube((5.295, 1.061, 1.56), (5.47, 1.061, 1.56), 0.013, nickel, 10)
    g.lathe(
        (5.295, 1.061, 1.56),
        [
            (0.009, -0.008),
            (0.009, -0.034),
            (0.015, -0.034),
            (0.015, -0.024),
            (0.013, -0.021),
            (0.015, 0.004),
            (0.012, 0.013),
            (0, 0.013),
        ],
        nickel,
        10,
    )
    part("Splash")
    g.box((5.58, 1.70, 1.56), (0.1, 0.92, 1.24), "paint:7a989f", 0.008)
    part("TowelRail")
    g.tube((5.50, 1.565, 2.24), (5.50, 1.565, 3), 0.015, nickel, 8)
    for z in (2.26, 2.98):
        g.tube((5.50, 1.565, z), (5.66, 1.565, z), 0.014, nickel, 8)
        g.box((5.661, 1.54, z), (0.018, 0.08, 0.04), nickel, 0.003)
    part("Towel")
    # The underside of the weave actually rests on the top of the rail.
    last = None
    for i in range(13):
        z = 2.39 + i * 0.46 / 12
        ripple = sin(i * 1.83)
        profile = [
            (5.459 + 0.017 * ripple, 1.080 + 0.011 * abs(ripple)),
            (5.47 + 0.01 * ripple, 1.435),
            (5.48, 1.564),
            (5.488, 1.576),
            (5.50, 1.58),
            (5.512, 1.576),
            (5.52, 1.564),
            (5.54 - 0.014 * ripple, 1.277 - 0.007 * ripple),
        ]
        ring = np.array([[x, y, z] for x, y in profile])
        if last is not None:
            for j in range(1, len(profile)):
                q = np.array([last[j - 1], last[j], ring[j], ring[j - 1]])
                g.current[linen].extend([q, q[::-1]])
        last = ring


def exam_chart(g):
    # Mounted on the west wall, facing +X. Keep the centre available for
    # the existing rendered-surface contact and retain the original LOD1.
    prefix = "FapInteriorExamChart_"
    for sign, vertical, horizontal in [
        (-1, "FrameRight", "FrameBottom"),
        (1, "FrameLeft", "FrameTop"),
    ]:
        g.group(prefix + vertical)
        g.box((-5.4, 2.05, 3.22 + sign * 0.77), (0.16, 1.18, 0.1), "wood:906846", 0.008)
        g.group(prefix + horizontal)
        g.box((-5.4, 2.05 + sign * 0.54, 3.22), (0.16, 0.10, 1.44), "wood:906846", 0.008)
        for side in (-1, 1):
            g.tube(
                (-5.322, 2.05 + sign * 0.54, 3.22 + side * 0.66),
                (-5.317, 2.05 + sign * 0.54, 3.22 + side * 0.66),
                0.009,
                "metal:6b6759",
                8,
            )
    g.group(prefix + "Panel")
    g.box((-5.54, 2.05, 3.22), (0.12, 1.02, 1.46), "paint:f3efdc")
    # Open rings in descending sizes. Illustrative artwork only.
    for row, (count, r, y) in enumerate(
        [(3, 0.099, 2.38), (5, 0.079, 2.16), (6, 0.061, 1.97), (8, 0.043, 1.82), (10, 0.03, 1.70)]
    ):
        for j in range(count):
            z = 3.22 + (j - (count - 1) * 0.5) * 1.21 / count
            phase = ((j * 3 + row * 5 + j * row) % 8) * pi / 4

            def point(step, radius, phase=phase, y=y, z=z):
                a = phase + 0.24 + step * (2 * pi - 0.48) / 10
                return (-5.478, y + radius * sin(a), z + radius * cos(a))

            for i in range(10):
                g.face(
                    [point(i, r), point(i + 1, r), point(i + 1, r * 0.6), point(i, r * 0.6)],
                    "paint:303934",
                    (1, 0, 0),
                )
