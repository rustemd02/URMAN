"""Street gate, measured council fence panels, clinic boundary. Y up, metres."""

from math import atan2, degrees, hypot, sin

IRON = "metal:454943"
ZINC = "metal:aaa58f"
OAK = "wood:78563e"
PINE = "wood:ac8257"
GREEN = "wood:536f66"
CREAM = "wood:d8cfb2"

# Runtime paths use node origins, not bounding-box centres.
ORIGINS = {
    "Gate_PostLeft": (-1.32, 0.915, 0),
    "Gate_PostRight": (1.32, 0.955, 0),
    "Gate_LatchPlate": (0.84, 0.96, 0.30),
    "FapRainAwning_DrainFoot": (1.48, 0.08, 0.98),
}


def paling(g, x, y, z, width, height, finish):
    """Clip the two shoulders of a sawn picket; leave the top end grain exposed."""
    half = width / 2
    chamfer = width * 0.27
    edge = [
        (x - half, y),
        (x + half, y),
        (x + half, y + height - chamfer),
        (x + half - chamfer, y + height),
        (x - half + chamfer, y + height),
        (x - half, y + height - chamfer),
    ]
    for sign in (-1, 1):
        g.face([(a, b, z + 0.019 * sign) for a, b in edge], finish, (0, 0, sign))
    for j, (a, b) in enumerate(edge):
        c, d = edge[(j + 1) % len(edge)]
        g.face(
            [(a, b, z - 0.019), (c, d, z - 0.019), (c, d, z + 0.019), (a, b, z + 0.019)],
            finish if j != 3 else PINE,
            (d - b, a - c, 0),
        )


def bolt(g, x, y, z):
    g.tube((x, y, z - 0.002), (x, y, z + 0.006), 0.009, IRON, 6)


def rough_fence(g):
    # Keep Council10's three cut rails, posts and stone pads exactly as imported.
    # Each new board belongs to one of the existing seven picket nodes. The
    # empty interval between groups 01 and 02 contains the annex cutting plane.
    spans = [
        (-2.445, -2.0, 2),
        (-2.0, -1.55, 2),
        (-0.91, -0.135, 4),
        (0.145, 0.53, 2),
        (0.53, 1.10, 3),
        (1.10, 1.85, 4),
        (1.85, 2.44, 3),
    ]
    for j, (left, right, count) in enumerate(spans):
        g.group(f"FenceSegment_Picket_{j:02d}")
        step = (right - left) / count
        for k in range(count):
            x = left + (k + 0.5) * step
            finish = (OAK, "wood:917250", "wood:98744e")[(k + j) % 3]
            paling(
                g,
                x,
                0.082,
                0.062,
                step - 0.031,
                1.12 + 0.043 * sin(17 * x) + 0.081 * sin(3 * x),
                finish,
            )
            for y in (0.40, 0.805):
                g.box((x, y, 0.019), (0.09, 0.08, 0.055), OAK)
                g.tube((x, y, -0.04), (x, y, 0.087), 0.009, IRON, 6)


def street_gate(g):
    # The moving leaf at MainStreetEastNeighborGate consists of six named
    # panels plus both braces and the handle. The keeper stays at the post.
    for sign, side in [(-1, "Left"), (1, "Right")]:
        x = sign * 1.32
        g.group("Gate_Post" + side)
        g.box((x, 1.046, 0), (0.248, 2.092, 0.244), OAK, 0.009)
        g.group("Gate_PostCap" + side)
        g.box((x, 2.214, 0), (0.35, 0.052, 0.334), PINE, 0.006)
        g.box((x, 2.249, 0), (0.31, 0.022, 0.292), IRON, 0.003)
        g.group("Gate_PostFoot" + side)
        g.box((x, 0.097, 0), (0.292, 0.194, 0.284), "metal:5a594f", 0.009)
        for y in (0.052, 0.154):
            bolt(g, x, y, 0.142)
    g.group("Gate_Header_Crooked")
    g.box((0, 2.14, 0), (2.98, 0.096, 0.247), OAK, 0.006)
    g.box((0, 2.2, 0), (2.27, 0.024, 0.274), PINE, 0.005)
    for i in range(6):
        g.group(f"Gate_Picket_{i:02d}")
        for j in range(2):
            x = (2 * i + j - 5.5) * 0.184
            paling(
                g,
                x,
                0.19,
                0.124,
                0.173,
                1.32 + 0.105 * (1 - (x / 1.1) ** 2),
                GREEN if i % 2 else "wood:627c6d",
            )
            for y in (0.39, 1.31):
                bolt(g, x, y, 0.143)
    g.group("Gate_BackBrace")
    for y in (0.39, 1.31):
        g.box((0, y, 0.072), (2.212, 0.128, 0.066), OAK, 0.004)
        # Strap and short knuckle travel with the gate.
        g.box((-0.963, y, 0.152), (0.40, 0.062, 0.018), IRON, 0.004)
        for x in (-1.075, -0.96, -0.82):
            bolt(g, x, y, 0.161)
    g.group("Gate_CrossBrace")
    angle = degrees(atan2(0.79, 2.036))
    g.box((0, 0.85, 0.072), (hypot(0.79, 2.036) - 0.045, 0.102, 0.062), PINE, 0.004, (0, 0, angle))
    g.group("Gate_HingeLeft")
    for y in (0.39, 1.31):
        g.box((-1.247, y, 0.137), (0.185, 0.147, 0.034), IRON, 0.004)
        g.tube((-1.168, y - 0.088, 0.151), (-1.168, y + 0.088, 0.151), 0.021, ZINC)
        bolt(g, -1.265, y, 0.154)
    g.group("Gate_LatchPlate")
    g.box((1.257, 0.96, 0.142), (0.172, 0.168, 0.044), IRON, 0.005)
    g.box((1.201, 0.96, 0.211), (0.056, 0.067, 0.11), IRON, 0.004)
    g.box((1.021, 0.96, 0.264), (0.406, 0.065, 0.028), IRON, 0.005)
    g.tube((0.84, 0.96, 0.274), (0.84, 0.96, 0.31), 0.019, ZINC)
    bolt(g, 1.29, 0.911, 0.164)
    bolt(g, 1.29, 1.009, 0.164)
    g.group("Gate_Handle")
    for y in (0.72, 0.874):
        g.tube((0.913, y, 0.14), (0.913, y, 0.224), 0.014, IRON)
        g.tube((0.913, y, 0.142), (0.913, y, 0.149), 0.033, IRON)
    g.tube((0.913, 0.711, 0.224), (0.913, 0.883, 0.224), 0.017, ZINC)


def clinic_boundary(g):
    # The front path stays 3.92 m wide. Preserve the short return on the east.
    g.group("FapFenceRun")
    for side in (-1, 1):
        for i in range(5):
            x = side * (2.05 + i * 1.1125)
            g.box((x, 0.55, 0), (0.18, 1.10, 0.18), GREEN, 0.006)
            g.box((x, 1.121, 0), (0.21, 0.042, 0.212), CREAM, 0.005)
        for y in (0.29, 0.801):
            g.box((4.275 * side, y, 0.067), (4.45, 0.09, 0.046), GREEN, 0.004)
        for i in range(24):
            if i % 6 == 0:
                continue
            x = side * (2.05 + i * 4.45 / 24)
            paling(g, x, 0.083, 0.109, 0.112, 0.933 - 0.083 * sin(i * 3.14159 / 6) ** 2, CREAM)
    g.box((6.5, 0.55, -1.42), (0.18, 1.10, 0.18), GREEN, 0.006)
    g.box((6.5, 1.121, -1.42), (0.21, 0.042, 0.212), CREAM, 0.005)
    for y in (0.29, 0.801):
        g.box((6.5, y, -0.71), (0.066, 0.09, 1.24), GREEN, 0.004)
    for j in range(1, 8):
        g.box((6.553, 0.532, -j * 0.1775), (0.04, 0.90, 0.113), CREAM, 0.006)
    g.group("FapGate")
    for sign in (-1, 1):
        x = 1.18 * sign
        g.box((x, 0.81, 0), (0.24, 1.62, 0.24), GREEN, 0.009)
        g.box((x, 1.644, 0), (0.30, 0.048, 0.30), CREAM, 0.004)
        g.box((x, 1.68, 0), (0.28, 0.025, 0.28), IRON, 0.004)
        for y in (0.32, 1.05):
            g.box((sign * 0.535, y, 0), (1.006, 0.115, 0.068), GREEN, 0.004)
            g.box((sign * 1.065, y, 0.132), (0.304, 0.063, 0.024), IRON, 0.004)
            g.tube((sign * 1.054, y - 0.074, 0.128), (sign * 1.054, y + 0.074, 0.128), 0.022, ZINC)
        for j in range(7):
            px = sign * (0.103 + j * 0.144)
            paling(g, px, 0.106, 0.053, 0.122, 1.15 + 0.105 * sin(j * 0.524), CREAM)
            for y in (0.32, 1.05):
                bolt(g, px, y, 0.072)
        g.box((sign * 0.535, 0.685, 0), (1.056, 0.082, 0.063), GREEN, 0.003, (0, 0, -sign * 34))
    g.box((0, 0.84, 0.088), (0.408, 0.068, 0.032), IRON, 0.004)
    for x in (-0.16, 0.16):
        bolt(g, x, 0.84, 0.104)
