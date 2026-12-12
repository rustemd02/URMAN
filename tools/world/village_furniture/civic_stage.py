"""Stage and practice room instruments. Coordinates relative to the contact proxies."""

import numpy as np

from furniture import X, Y, Z

WALNUT = "wood:52352b"
EDGE = "wood:331f1c"
BONE = "paint:e7dbbd"
BLACK = "paint:211e21"
BRASS = "metal:c49a5e"
STEEL = "metal:918c81"
CHARCOAL = "metal:363636"


def piano(g):
    g.group("UprightPiano")
    b = g.box
    # From the stage floor to the keybed, with toe rails and casters.
    b((0, -0.213, -0.089), (1.425, 0.626, 0.394), EDGE, 0.008)
    b((0, -0.214, 0.112), (1.33, 0.554, 0.018), WALNUT, 0.006)
    b((0, -0.519, 0.003), (1.422, 0.070, 0.386), EDGE, 0.009)
    for s in (-1, 1):
        for z in (-0.215, 0.338):
            x = s * 0.682
            g.tube((x - 0.021, -0.59, z), (x + 0.021, -0.59, z), 0.03, BRASS, 8)
            b((x, -0.554, z), (0.078, 0.039, 0.08), EDGE)
        b((s * 0.683, -0.510, 0.076), (0.106, 0.085, 0.768), WALNUT, 0.013)
        b((s * 0.685, -0.213, 0.333), (0.066, 0.551, 0.068), WALNUT, 0.008)
        for y in (-0.454, 0.031):
            b((s * 0.685, y, 0.333), (0.089, 0.053, 0.095), EDGE, 0.006)
            b((s * 0.685, y, 0.333), (0.092, 0.008, 0.098), BRASS)
        b((s * 0.692, -0.214, 0.12), (0.074, 0.58, 0.074), EDGE, 0.006)
    b((0, -0.477, 0.16), (0.30, 0.119, 0.071), WALNUT, 0.009)
    for x in (-0.069, 0.069):
        b((x, -0.538, 0.253), (0.034, 0.016, 0.166), BRASS, 0.004, (-8, 0, 0))
        b((x, -0.527, 0.327), (0.049, 0.019, 0.066), BRASS, 0.007, (-8, 0, 0))
    # Soundboard enclosure, applied panel, brass lid hinge and folding score rail.
    b((0, 0.348, -0.036), (1.466, 0.508, 0.51), WALNUT, 0.01)
    b((0, 0.431, 0.223), (1.327, 0.267, 0.021), EDGE, 0.007)
    b((0, 0.431, 0.236), (1.294, 0.232, 0.013), WALNUT, 0.004)
    b((0, 0.611, -0.023), (1.5, 0.038, 0.557), EDGE, 0.007)
    b((0, 0.584, 0.232), (1.46, 0.01, 0.015), BRASS)
    b((0, 0.286, 0.24), (1.36, 0.052, 0.059), EDGE, 0.006)
    b((0, 0.322, 0.269), (0.684, 0.02, 0.088), WALNUT, 0.004)
    b((0, 0.332, 0.309), (0.68, 0.014, 0.009), BRASS)
    for x in (-0.244, 0.244):
        b((x, 0.31, 0.285), (0.064, 0.037, 0.048), BRASS, 0.003)
    b((0, 0.098, 0.095), (1.489, 0.083, 0.763), EDGE, 0.012)
    b((0, 0.133, 0.359), (1.28, 0.034, 0.264), BLACK)
    b((0, 0.158, 0.24), (1.28, 0.061, 0.018), "cloth:782f34")
    for s in (-1, 1):
        b((s * 0.689, 0.163, 0.349), (0.10, 0.112, 0.275), WALNUT, 0.008)
    # A0–C8: the common bed hides key undersides and rear faces.
    pitch = 0.0245
    for i in range(52):
        x = (i - 25.5) * pitch
        a, bx = x - 0.0117, x + 0.0117
        g.face(
            [(a, 0.186, 0.244), (bx, 0.186, 0.244), (bx, 0.186, 0.495), (a, 0.186, 0.495)], BONE, Y
        )
        g.face(
            [(a, 0.186, 0.495), (bx, 0.186, 0.495), (bx, 0.143, 0.495), (a, 0.143, 0.495)], BONE, Z
        )
        for edge, n in ((a, -X), (bx, X)):
            g.face(
                [
                    (edge, 0.145, 0.244),
                    (edge, 0.186, 0.244),
                    (edge, 0.186, 0.495),
                    (edge, 0.145, 0.495),
                ],
                BONE,
                n,
            )
        if i < 51 and i % 7 not in (1, 4):
            b((x + pitch / 2, 0.196, 0.309), (0.014, 0.022, 0.129), BLACK)


def microphone(g):
    g.group("MicStand")
    g.lathe(
        (0, -0.75, 0),
        [
            (0, 0),
            (0.137, 0),
            (0.138, 0.014),
            (0.109, 0.033),
            (0.043, 0.047),
            (0.026, 0.054),
            (0.023, 0.107),
            (0, 0.107),
        ],
        CHARCOAL,
        16,
    )
    g.tube((0, -0.65, 0), (0, 0.147, 0), 0.013, CHARCOAL, 8)
    g.tube((0, 0.143, 0), (0, 0.68, 0), 0.009, STEEL, 8)
    g.tube((0, 0.102, 0), (0, 0.165, 0), 0.021, BLACK, 10)
    g.tube((0, 0.145, 0), (0.04, 0.145, 0), 0.007, STEEL, 6)
    g.tube((0.04, 0.132, 0), (0.04, 0.158, 0), 0.009, BLACK, 6)
    g.tube((-0.025, 0.676, 0), (0.025, 0.676, 0), 0.019, STEEL, 10)
    g.box((0, 0.697, -0.002), (0.034, 0.048, 0.041), CHARCOAL, 0.006)
    # Acoustic end angled upward, to the back of the stage (-Z).
    axis = np.array([0, 0.342, -0.93969])
    at = np.array([0, 0.69, 0.072])
    g.lathe(
        at,
        [(0, 0), (0.012, 0), (0.017, 0.116), (0.021, 0.119), (0.021, 0.123), (0, 0.123)],
        BLACK,
        10,
        axis,
    )
    g.lathe(
        at,
        [
            (0.017, 0.122),
            (0.024, 0.135),
            (0.025, 0.151),
            (0.019, 0.164),
            (0.010, 0.171),
            (0, 0.173),
        ],
        STEEL,
        12,
        axis,
    )
    g.tube(at + axis * 0.139, at + axis * 0.144, 0.026, CHARCOAL, 12)
    path = [
        at,
        (0, 0.586, 0.107),
        (0, 0.462, 0.065),
        (0, 0.408, 0.013),
        (0, -0.656, 0.018),
        (0.047, -0.717, 0.108),
        (0.132, -0.746, 0.164),
        (0.25, -0.746, 0.16),
        (0.362, -0.746, 0.062),
        (0.438, -0.746, -0.075),
        (0.585, -0.746, -0.13),
    ]
    for p, q in zip(path[:-1], path[1:]):
        g.tube(p, q, 0.004, BLACK, 5)


def speaker(g):
    g.group("Speaker")
    b = g.box
    for s in (-1, 1):
        for t in (-1, 1):
            b((0.224 * s, -0.485, 0.17 * t), (0.066, 0.03, 0.072), BLACK)
    b((0, 0.015, -0.015), (0.598, 0.97, 0.467), EDGE, 0.018)
    b((0, 0.015, 0.218), (0.553, 0.92, 0.032), BLACK, 0.008)
    b((0, 0.015, 0.234), (0.531, 0.898, 0.01), "cloth:4f4a43")
    # Recessed port and two black driver surrounds.
    for y, r in [(-0.061, 0.193), (0.285, 0.099)]:
        g.lathe(
            (0, y, 0.239),
            [
                (r, 0),
                (r, 0.007),
                (0.91 * r, 0.011),
                (0.81 * r, 0.006),
                (0.76 * r, 0.001),
                (0, 0.001),
            ],
            BLACK,
            20,
            Z,
        )
        g.lathe(
            (0, y, 0.239),
            [(0.75 * r, 0.002), (0.38 * r, 0.0015), (0.29 * r, 0.008), (0, 0.012)],
            "cloth:302e2e",
            16,
            Z,
        )
    b((0, -0.337, 0.241), (0.377, 0.044, 0.007), BLACK)
    b((0.174, -0.403, 0.242), (0.112, 0.034, 0.006), BRASS, 0.002)
    for s in (-1, 1):
        b((s * 0.299, 0.135, -0.025), (0.007, 0.176, 0.093), BLACK, 0.002)
        b((s * 0.308, 0.135, -0.025), (0.026, 0.139, 0.032), CHARCOAL, 0.006)
        for y in (-0.41, 0.44):
            g.tube((s * 0.244, y, 0.238), (s * 0.244, y, 0.244), 0.008, BRASS, 6)


def accordion(g):
    g.group("Accordion")
    lacquer = "paint:792f34"
    b = g.box
    b((0, 0, 0), (0.233, 0.239, 0.159), "cloth:854434")
    for x in np.linspace(-0.11, 0.11, 15):
        b((x, 0, 0), (0.007, 0.268, 0.185), BLACK)
        b((x, 0, 0.093), (0.004, 0.246, 0.003), BONE)
    for s in (-1, 1):
        x = 0.151 * s
        b((x, 0, 0), (0.083, 0.30, 0.204), lacquer, 0.009)
        b((s * 0.116, 0, 0), (0.009, 0.293, 0.204), BRASS)
        b((x, 0, 0.102), (0.066, 0.271, 0.006), BLACK)
        for y in (-0.11,):
            for z in (-0.06, 0.06):
                b((x, -0.147, z), (0.032, 0.009, 0.023), BLACK)
        for i in range(7):
            b((x, 0.107 - 0.035 * i, 0.105), (0.058, 0.011, 0.004), BRASS, rot=(0, 0, 12 * s))
        # Button boards face outward, black and ivory buttons staggered.
        b((s * 0.198, 0, 0.038), (0.035, 0.272, 0.106), lacquer, 0.007)
        for row in range(2):
            for j in range(9 - row):
                y = (j - 4 + row * 0.5) * 0.028
                g.tube(
                    (s * 0.215, y, 0.07 - 0.036 * row),
                    (s * 0.223, y, 0.07 - 0.036 * row),
                    0.009,
                    BONE,
                    6,
                )
        for y in (-0.091, 0.091):
            b((s * 0.203, y, -0.066), (0.035, 0.023, 0.033), BLACK)
        b((s * 0.219, 0, -0.066), (0.009, 0.197, 0.033), BLACK, 0.004)


def cases(g):
    for name, w, h, d, y, cover in [
        ("InstrumentCases", 0.57, 0.35, 1.38, -0.005, "cloth:453932"),
        ("KubyzCase", 0.39, 0.06, 1.075, 0, "cloth:746048"),
    ]:
        g.group(name)
        b = g.box
        seam = y + h * 0.15
        b((0, y - h * 0.175, 0), (w, h * 0.65, d), cover, 0.016)
        b((0, y + h * 0.325, 0), (w, h * 0.35, d), cover, 0.012)
        b((0, seam, 0), (w + 0.004, 0.007, d + 0.004), EDGE, 0.003)
        for s in (-1, 1):
            z = s * d * 0.308
            b((w / 2, seam, z), (0.008, 0.028, 0.079), BRASS)
            b((-w / 2, seam, z), (0.008, min(0.08, h * 0.66), 0.052), EDGE)
            b((-w / 2 - 0.006, seam, z), (0.01, min(0.053, h * 0.53), 0.036), BRASS, 0.003)
            b((-w / 2 - 0.013, seam, z), (0.006, 0.011, 0.024), EDGE)
            b((-w / 2 - 0.016, y, 0.084 * s), (0.041, 0.022, 0.023), BRASS, 0.003)
        b((-w / 2 - 0.037, y, 0), (0.024, 0.024, 0.188), EDGE, 0.005)
        if name == "InstrumentCases":
            for z in (-0.462, 0.462):
                b((0, y, z), (w + 0.008, h, 0.045), EDGE)
                b((-w / 2 - 0.006, y + 0.016, z), (0.014, 0.05, 0.058), BRASS)


def music_stand(g):
    g.group("MusicStand")
    g.tube((0, -1.09, 0), (0, -0.52, 0), 0.014, CHARCOAL, 8)
    g.tube((0, -0.54, 0), (0, 0, 0), 0.009, STEEL, 8)
    for y in (-0.534, -1.01):
        g.tube((0, y - 0.027, 0), (0, y + 0.021, 0), 0.023, BLACK, 8)
    for a in np.arange(3) * 2 * np.pi / 3:
        v = np.array([np.sin(a), 0, np.cos(a)])
        end = 0.239 * v - 1.137 * Y
        g.tube(-1.01 * Y, end, 0.011, CHARCOAL, 8)
        g.tube(end - 0.027 * v, end + 0.009 * v, 0.013, BLACK, 8)
        g.tube(-1.076 * Y, 0.104 * v - 1.064 * Y, 0.005, STEEL, 6)
    g.tube((-0.027, 0, 0), (0.027, 0, 0), 0.018, STEEL, 8)

    # Open metal frame tilted back by 28 degrees.
    def bar(x, y, z, w, h, d, angle=0):
        pos = (x, 0.883 * y + 0.469 * z, -0.469 * y + 0.883 * z)
        g.box(pos, (w, h, d), CHARCOAL, rot=(-28, 0, angle))

    for x in (-0.234, 0, 0.234):
        bar(x, 0, 0.018, 0.016, 0.262, 0.011)
    for y in (-0.124, 0.124):
        bar(0, y, 0.018, 0.48, 0.016, 0.012)
    for s in (-1, 1):
        bar(0.116 * s, 0, 0.019, 0.014, 0.327, 0.01, -43 * s)
    bar(0, -0.132, 0.047, 0.50, 0.012, 0.074)


def build(g):
    piano(g)
    microphone(g)
    speaker(g)
    accordion(g)
    cases(g)
    music_stand(g)
