"""Non-emissive fittings in local metres for the original culture hall."""

import numpy as np

bronze = "metal:ad834e"
iron = "metal:4c4641"
cord = "cloth:c9a266"
wood = "wood:704431"
edge = "wood:492c27"


def suspension(g):
    g.group("ChandelierRod")
    # Origin h-.35. The ceiling underside is h-.08. Keep the switched shade and rim separate.
    g.lathe(
        (0, 0, 0),
        [(0, 0.195), (0.023, 0.195), (0.044, 0.231), (0.095, 0.256), (0.095, 0.27), (0, 0.27)],
        bronze,
        16,
    )
    g.tube((0, -0.15, 0), (0, 0.199, 0), 0.014, iron, 10)
    g.lathe(
        (0, 0, 0),
        [
            (0, -0.15),
            (0.067, -0.15),
            (0.067, -0.127),
            (0.045, -0.104),
            (0.037, -0.085),
            (0.015, -0.085),
        ],
        bronze,
        14,
    )
    # The rear fitting has only 100 mm clearance to the foyer wall along +Z.
    for angle in np.radians([80, 180, 280]):
        radial = np.array([np.sin(angle), 0, np.cos(angle)])
        a = radial * 0.043 + [0, -0.115, 0]
        b = radial * 0.294 + [0, -0.149, 0]
        c = radial * 0.385 + [0, -0.25, 0]
        g.tube(a, b, 0.009, iron, 7)
        g.tube(b, c, 0.009, iron, 7)
        g.tube(c + np.array([0, 0.045, 0]), c, 0.018, bronze, 8)


def valance(g):
    g.group("StageValanceFringe")

    # Match the 64 bottom segments of SCurtain, including the offset of the original trim.
    def hem(i):
        u = i / 64
        return np.array(
            [
                (u - 0.5) * 8.8,
                0.01 + 0.045 * np.sin(5 * np.pi * u) ** 2,
                -0.06 + 0.085 * np.sin(10 * np.pi * u) + 0.009 * np.sin(20 * np.pi * u),
            ]
        )

    for i in range(64):
        a, b = hem(i), hem(i + 1)
        for offset, normal in [(0.005, [0, 0, 1]), (-0.005, [0, 0, -1])]:
            lo = np.array([0, -0.024, offset])
            hi = np.array([0, 0.012, offset])
            g.face([a + lo, b + lo, b + hi, a + hi], cord, normal)
        g.face(
            [
                a + [0, -0.024, -0.005],
                b + [0, -0.024, -0.005],
                b + [0, -0.024, 0.005],
                a + [0, -0.024, 0.005],
            ],
            cord,
            [0, -1, 0],
        )
        if i % 3 == 2:
            g.lathe(
                a,
                [
                    (0, -0.092),
                    (0.019, -0.092),
                    (0.008, -0.049),
                    (0.014, -0.04),
                    (0.006, -0.022),
                ],
                cord,
                4,
            )


def joinery(g):
    g.group("StageFront")
    # Recessed fields between rails, below the existing solid nosing.
    g.box((0, -0.162, -0.001), (9.5, 0.524, 0.06), wood)
    for y in (-0.394, 0.074):
        g.box((0, y, 0.041), (9.5, 0.052, 0.028), edge)
    for i in range(11):
        x = (i - 5) * 0.86
        g.box((x, -0.16, 0.037), (0.805, 0.37, 0.017), "wood:88583e", 0.006)
        g.box((x, -0.16, 0.048), (0.74, 0.313, 0.008), wood)
    for x in np.linspace(-4.73, 4.73, 12):
        g.box((x, -0.16, 0.04), (0.04, 0.416, 0.024), edge)
    g.group("ClubAisleRunner")
    g.box((0, -0.001, 0), (0.7, 0.01, 3.9), "cloth:7c3036")
    for s in (-1, 1):
        for x, w in [(0.305, 0.018), (0.274, 0.006)]:
            g.box((s * x, 0.0046, 0), (w, 0.0012, 3.9), cord)
        g.box((s * 0.344, 0.0046, 0), (0.011, 0.0012, 3.9), "cloth:552329")


def build(g):
    suspension(g)
    valance(g)
    joinery(g)
