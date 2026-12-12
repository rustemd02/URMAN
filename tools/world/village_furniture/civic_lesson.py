"""Desk-top still lifes. +Z points toward the seated reader, in metres."""

import numpy as np

PAPER = "cloth:e4dcc8"
SAGE = "cloth:507466"
BLUE = "paint:405476"
RED = "paint:a54436"
OCHRE = "wood:cd9455"
INK = "paint:2f353a"


def pencil(g, tail, tip, color):
    # The hexagonal barrel rests on the desk. Keep the two tapers open at the join.
    if tip[1] == tail[1]:
        tail = (tail[0], 0.0045, tail[2])
        tip = (tip[0], 0.0045, tip[2])
    axis = np.subtract(tip, tail)
    length = np.linalg.norm(axis)
    axis /= length
    g.lathe(tail, [(0, 0), (0.0045, 0), (0.0045, length - 0.018)], color, 6, axis)
    g.lathe(tail, [(0.0045, length - 0.018), (0.001, length - 0.004)], OCHRE, 6, axis)
    g.lathe(tail, [(0.001, length - 0.004), (0, length)], INK, 6, axis)


def notes(g):
    g.group("PupilNotes")
    g.box((0, 0.0007, 0.021), (0.342, 0.0014, 0.217), SAGE)
    # Each leaf rises at the fold. Ruling follows the bowed cross-section.
    for sign in (-1, 1):
        hills = [(0.000, 0.003), (0.019, 0.011), (0.050, 0.012), (0.164, 0.006)]
        for (u, y), (v, h) in zip(hills[:-1], hills[1:]):
            x, X = sign * u, sign * v

            def patch(a, b, color, lift, x=x, y=y, X=X, h=h):
                g.face(
                    [(x, y + lift, a), (X, h + lift, a), (X, h + lift, b), (x, y + lift, b)],
                    color,
                    [0, 1, 0],
                )

            patch(-0.084, 0.126, PAPER, 0)
            for z in (-0.084, 0.126):
                g.face(
                    [(x, y, z), (X, h, z), (X, 0.0014, z), (x, 0.0014, z)],
                    PAPER,
                    [0, 0, np.sign(z)],
                )
            if u:
                for z in np.arange(-0.055, 0.118, 0.012):
                    patch(z, z + 0.0008, BLUE, 0.00016)
        g.face(
            [(X, 0.0014, -0.084), (X, h, -0.084), (X, h, 0.126), (X, 0.0014, 0.126)],
            PAPER,
            [sign, 0, 0],
        )
        g.box((sign * 0.144, 0.0076, 0.021), (0.0009, 0.00028, 0.21), RED)
    pencil(g, (-0.13, 0.0039, -0.122), (0.048, 0.0039, -0.104), RED)


def pencils(g):
    g.group("PupilPencils")
    # Open wooden pencil box with a sliding lid and shallow finger pull.
    x, z = -0.075, -0.059
    g.box((x, 0.003, z), (0.218, 0.006, 0.077), OCHRE)
    for s in (-1, 1):
        g.box((x, 0.014, z + s * 0.0355), (0.218, 0.016, 0.006), OCHRE)
        g.box((x + s * 0.106, 0.012, z), (0.006, 0.012, 0.065), OCHRE)
    for i, c in enumerate((RED, BLUE, INK)):
        pencil(
            g,
            (x - 0.094, 0.0099, z - 0.02 + i * 0.019),
            (x + 0.086, 0.0099, z - 0.017 + i * 0.019),
            c,
        )
    g.box((-0.038, 0.02, z), (0.202, 0.004, 0.064), SAGE, 0.0015)
    g.box((0.042, 0.02235, z), (0.009, 0.0007, 0.042), INK)
    pencil(g, (-0.183, 0.0039, 0.024), (-0.012, 0.0039, 0.046), BLUE)
    pencil(g, (0.177, 0.0039, -0.116), (0.11, 0.0039, 0.041), RED)
    g.box((0.068, 0.007, 0.02), (0.04, 0.014, 0.023), PAPER, 0.003, (0, 17, 0))
    g.box((-0.04, 0.0018, 0.096), (0.248, 0.0036, 0.029), OCHRE)
    for i in range(23):
        length = 0.009 if i % 5 == 0 else 0.004
        a = -0.15 + i * 0.01
        g.face(
            [
                (a, 0.0038, 0.082),
                (a + 0.001, 0.0038, 0.082),
                (a + 0.001, 0.0038, 0.082 + length),
                (a, 0.0038, 0.082 + length),
            ],
            INK,
            [0, 1, 0],
        )


def teacher(g):
    g.group("TeacherBooks")
    # A shorter volume atop a cloth-bound folio. A ribbon marks a page.
    y = 0
    for x, z, w, d, t, c in [
        (-0.185, -0.01, 0.26, 0.333, 0.04, SAGE),
        (-0.169, -0.027, 0.192, 0.265, 0.027, RED),
    ]:
        for lift in (0.002, t - 0.002):
            g.box((x, y + lift, z), (w, 0.004, d), c, 0.0015)
        g.box((x + 0.002, y + t * 0.5, z), (w - 0.012, t - 0.008, d - 0.01), PAPER)
        g.box((x - w * 0.5 + 0.004, y + t * 0.5, z), (0.008, t - 0.008, d - 0.004), c)
        for a in (-1, 1):
            g.box(
                (x - w * 0.5 - 0.0003, y + t * 0.5, z + a * d * 0.36),
                (0.0006, t - 0.009, 0.005),
                OCHRE,
            )
        g.box(
            (x + 0.044, y + t * 0.5, z + d * 0.5 + 0.011),
            (0.012, 0.0009, 0.032),
            BLUE,
            rot=(0, -8, 0),
        )
        y += t
    g.box((-0.168, y + 0.0005, -0.076), (0.119, 0.001, 0.056), PAPER)
    # Plain exercise books waiting to be collected.
    for i in range(3):
        x, z = 0.098 + i * 0.009, 0.053 + i * 0.006
        y = i * 0.009
        g.box((x, y + 0.004, z), (0.165, 0.008, 0.204), PAPER)
        g.box((x, y + 0.0085, z), (0.17, 0.001, 0.209), [RED, BLUE, SAGE][i])
        g.box((x - 0.084, y + 0.004, z), (0.002, 0.008, 0.209), [RED, BLUE, SAGE][i])
    g.box((x, 0.0275, z - 0.04), (0.09, 0.001, 0.032), PAPER)
    x, z = 0.254, -0.101
    g.lathe(
        (x, 0, z),
        [
            (0, 0),
            (0.036, 0),
            (0.039, 0.008),
            (0.045, 0.103),
            (0.041, 0.103),
            (0.035, 0.008),
            (0, 0.008),
        ],
        BLUE,
        16,
    )
    g.lathe(
        (x, 0, z),
        [(0.045, 0.098), (0.046, 0.099), (0.046, 0.105), (0.041, 0.105), (0.041, 0.103)],
        PAPER,
        16,
    )
    for i, c in enumerate((RED, INK, SAGE)):
        pencil(
            g,
            (x + (i - 1) * 0.046, 0.174 - i * 0.01, z + 0.022 - i * 0.016),
            (x + (i - 1) * 0.008, 0.008, z + 0.008 - i * 0.007),
            c,
        )
    pencil(g, (0.323, 0.0039, 0.143), (0.231, 0.0039, 0.007), RED)


def build(g):
    notes(g)
    pencils(g)
    teacher(g)
