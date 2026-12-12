"""School cabinets with bound volumes, document cases and card files in metres."""

import random

PAPER = "cloth:e0cfa6"
INK = "paint:372e29"
TRIM = "metal:b89457"


def plaque(g, x, y, z, w, h, color):
    # Applied print or binding strip. The host face carries the reverse side.
    l, r, b, t = x - w / 2, x + w / 2, y - h / 2, y + h / 2
    g.face([(l, b, z), (r, b, z), (r, t, z), (l, t, z)], color, [0, 0, 1])


def case(g, name, w, h, timber, tones, layout, seed):
    g.group(name)
    rng = random.Random(seed)
    wood = "wood:" + timber
    palette = ["cloth:" + tone for tone in tones.split()]
    # The cap, plinth and backs close the outside. Uprights divide the loaded spans.
    g.box((0, 0.03, -0.01), (w - 0.034, 0.06, 0.285), INK)
    g.box((0, 0.076, 0), (w, 0.032, 0.32), wood)
    g.box((0, h - 0.021, 0), (w, 0.042, 0.32), wood)
    g.box((0, h - 0.051, 0.139), (w - 0.022, 0.018, 0.036), wood)
    inner = h - 0.134
    g.box((0, 0.092 + inner / 2, -0.151), (w, inner, 0.018), INK)
    count = len(layout)
    span = (w - 0.032) / 3
    for i in range(4):
        g.box(((i - 1.5) * span, 0.092 + inner / 2, 0.006), (0.032, inner, 0.296), wood)
    step = (inner + 0.023) / count
    for level, row in enumerate(layout):
        y = 0.092 + step * level
        if level:
            for j in (-1, 0, 1):
                g.box((j * span, y - 0.0115, 0.006), (span - 0.032, 0.023, 0.296), wood)
        for j, kind in enumerate(row):
            cx = (j - 1) * span
            space = span - 0.054
            room = step - 0.058
            if kind in "AB":
                # Lidded archival boxes, with a folded card behind a brass pull.
                n = 2 if kind == "B" else 1
                for box in range(n):
                    x = cx + (box - (n - 1) / 2) * space / n
                    width = space / n - 0.012
                    tall = room * (0.83 if n == 1 else 0.64)
                    g.box(
                        (x, y + tall / 2, -0.002),
                        (width - 0.012, tall, 0.253),
                        palette[(j + level) % 4],
                    )
                    g.box(
                        (x, y + tall + 0.011, -0.002),
                        (width, 0.022, 0.265),
                        palette[(j + level + 1) % 4],
                    )
                    plaque(g, x, y + tall * 0.62, 0.125, 0.129, 0.054, TRIM)
                    plaque(g, x, y + tall * 0.62, 0.126, 0.115, 0.041, PAPER)
                    for s in (-1, 1):
                        g.box((x + s * 0.041, y + tall * 0.32, 0.132), (0.009, 0.013, 0.015), TRIM)
                    g.box((x, y + tall * 0.32, 0.143), (0.091, 0.012, 0.008), INK)
            elif kind == "S":
                # Horizontal workbooks and narrow albums, with visibly inset leaf blocks.
                for side in (-1, 1):
                    base = y
                    for k in range(rng.randint(3, 5)):
                        x = cx + side * space * 0.247 + rng.uniform(-0.009, 0.009)
                        width = space * rng.uniform(0.36, 0.44)
                        thick = rng.uniform(0.027, 0.051)
                        z = rng.uniform(-0.008, 0.022)
                        tint = palette[(k + level + side) % 4]
                        g.box((x, base + thick / 2, z), (width, thick, 0.22), tint)
                        plaque(
                            g, x, base + thick / 2, z + 0.111, width - 0.012, thick - 0.009, PAPER
                        )
                        base += thick
            else:
                files = kind == "F"
                x = cx - space / 2
                n = int(space / (0.079 if files else 0.057))
                if kind == "L":
                    n -= 2
                for k in range(n):
                    bw = space / int(space / (0.079 if files else 0.057)) - 0.003
                    top = y + room * (0.95 if files else rng.uniform(0.59, 0.93))
                    front = rng.uniform(0.083, 0.126)
                    color = palette[((k // 3 if files else k) + j + level) % 4]

                    # Wall-backed book: front, sides and page block, no buried bottom.
                    def panel(vertices, normal, tint=color):
                        g.face(vertices, tint, normal)

                    back = -0.122
                    panel(
                        [(x, y, front), (x + bw, y, front), (x + bw, top, front), (x, top, front)],
                        [0, 0, 1],
                    )
                    for edge, sign in ((x, -1), (x + bw, 1)):
                        panel(
                            [
                                (edge, y, back),
                                (edge, y, front),
                                (edge, top, front),
                                (edge, top, back),
                            ],
                            [sign, 0, 0],
                        )
                    panel(
                        [
                            (x, top, front),
                            (x + bw, top, front),
                            (x + bw, top, back),
                            (x, top, back),
                        ],
                        [0, 1, 0],
                        PAPER,
                    )
                    mid = x + bw / 2
                    if files:
                        plaque(g, mid, top - 0.10, front + 0.001, bw * 0.69, 0.131, PAPER)
                        plaque(g, mid, y + 0.046, front + 0.001, 0.021, 0.021, TRIM)
                        plaque(g, mid, y + 0.046, front + 0.002, 0.014, 0.014, INK)
                    else:
                        plaque(g, mid, top - 0.043, front + 0.001, bw * 0.84, 0.007, TRIM)
                        plaque(g, mid, y + 0.026, front + 0.001, bw * 0.84, 0.005, TRIM)
                        if (level + k) % 3 == 0:
                            plaque(g, mid, y + 0.065, front + 0.001, bw * 0.63, 0.024, PAPER)
                    x += bw + 0.003
                if kind == "L":
                    g.box((x, y + 0.091, 0.012), (0.007, 0.182, 0.166), INK)
                    g.box((x + 0.05, y + 0.004, 0.012), (0.094, 0.008, 0.166), INK)


def build(g):
    case(
        g,
        "StaffBooks",
        2.2,
        2,
        "936542",
        "355452 883e34 6d825c 3e5272",
        ["BAS", "FFA", "LSF", "FFL", "BSF"],
        23,
    )
    case(
        g,
        "ClassJunior",
        1.6,
        1.7,
        "ba8651",
        "b74c38 527694 d69d39 5e825b",
        ["SBL", "LSV", "VLS", "SVL"],
        31,
    )
    case(
        g,
        "ClassSenior",
        1.6,
        1.7,
        "8b6242",
        "3a5951 824338 394b66 b99251",
        ["ALB", "VVS", "LFV", "FLS"],
        47,
    )
    case(
        g,
        "MuseumBooks",
        2.1,
        1.9,
        "784f34",
        "947245 734838 706853 ab936a",
        ["ABA", "SLB", "VFS", "BLA"],
        71,
    )
