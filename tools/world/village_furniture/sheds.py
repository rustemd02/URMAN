"""Timber-framed village sheds. All dimensions in the source kit's local metres."""

from math import atan, degrees, hypot
from random import Random

IRON = "metal:454943"
DARK = "wood:503e30"
STEEL = "metal:85877f"


def shed(g, key, w, low, top, rear, front, over, ridge, reach, door, paint, trim, tin):
    rng = Random(len(key))
    fap = key == "FapServiceShed"
    yard = key == "BabaiShed"

    def part(label):
        g.group(key + "_" + label)

    depth = front - rear
    mid = (front + rear) / 2
    h = top - low
    dx, dy, dz, dw, dh = door
    part("Foundation")
    size, anchor = (
        ((3.42, 0.3, 2.58), (0.02, 0.15, -0.04))
        if fap
        else (((3.95, 0.28, 3.1), (0, 0.14, 0)) if yard else ((3.72, 0.28, 2.54), (0, 0.16, -0.05)))
    )
    g.box(anchor, size, "paint:77736a", 0.017)
    # Exact shell planes are used by FapExploration and the Zirat fence cuts.
    part("Body" if yard or fap else "Wall")
    g.box((0, (top + low) / 2, mid), (w * 2, h, depth), DARK)
    part("Siding")
    sill = anchor[1] * 2
    for side in (-1, 1):
        z = front if side > 0 else rear
        for axis in (0, 1):
            t = 2 * w if not axis else depth
            n = round(t / (0.176 if yard else 0.159))
            pitch = t / n
            for i in range(n):
                u = (i + 0.5) * pitch - t / 2
                off = 0.014 + rng.uniform(-0.002, 0.002)
                end = top
                if axis:
                    pos = (side * (w + off), (sill + end) / 2, mid + u)
                    dims = (0.034, end - sill, pitch - 0.003)
                else:
                    pos = (u, (sill + end) / 2, z + side * off)
                    dims = (pitch - 0.003, end - sill, 0.034)
                g.box(pos, dims, rng.choice(paint))
            if axis:
                for y in (sill + 0.06, top - 0.06):
                    g.box(((w + 0.05) * side, y, mid), (0.04, 0.113, depth + 0.07), trim, 0.004)
        for x in (-w, w):
            g.box((x, (top + sill) / 2, z + side * 0.048), (0.125, top - sill, 0.074), trim, 0.005)
        g.box((0, top - 0.052, z + side * 0.045), (w * 2, 0.104, 0.052), trim, 0.004)

    # Close gables with boards cut to the underside of each rafter.
    slope = (ridge - top - 0.077) / w
    angle = degrees(atan(slope))
    for side in (-1, 1):
        part("GableFront" if side > 0 else "GableBack")
        z = front if side > 0 else rear
        n = round(w / 0.14)
        for hand in (-1, 1):
            for i in range(n):
                a = w * i / n
                b = w * (i + 1) / n - 0.001
                corners = [
                    (a, top - 0.002),
                    (b, top - 0.002),
                    (b, top + 0.012 + slope * (w - b)),
                    (a, top + 0.012 + slope * (w - a)),
                ]
                polygon = [(hand * x, y, z + side * 0.025) for x, y in corners]
                g.face(polygon, rng.choice(paint), (0, 0, side))
        # Underside behind the slats, visible at the board seams.
        g.face([(-w, top, z), (w, top, z), (0, top + slope * w, z)], DARK, (0, 0, side))
    part("Roof")
    half = w + over
    length = hypot(half, half * slope)
    crown = ridge - slope * half / 2
    for side in (-1, 1):
        rot = (0, 0, -side * angle)
        g.box((side * half / 2, crown - 0.045, mid), (length, 0.085, reach), DARK, 0, rot)
        g.box((side * half / 2, crown + 0.003, mid), (length, 0.017, reach), tin, 0.003, rot)
        # Standing seams, ridge and drip edges.
        for i in range(1, 7):
            g.box(
                (side * half / 2, crown + 0.02, mid + reach * (i / 7 - 0.5)),
                (length, 0.025, 0.014),
                tin,
                0,
                rot,
            )
        for end in (-1, 1):
            g.box(
                (side * half / 2, crown - 0.068, mid + end * (reach / 2 + 0.011)),
                (length, 0.14, 0.037),
                trim,
                0.004,
                rot,
            )
        g.box((side * half, ridge - half * slope - 0.083, mid), (0.05, 0.146, reach), trim, 0.004)
    g.tube(
        (0, ridge, mid - reach * 0.5 - 0.028), (0, ridge, mid + reach * 0.5 + 0.028), 0.054, tin, 10
    )
    # Fixed door, closed like the source kit. Keep an individual leaf as
    # the settlement registry measures this AABB to place its approach.
    part("Door_Recess")
    if not fap and not yard:
        g.box((0.42, 1.15, 1.19), (1.46, 1.96, 0.18), DARK)
    else:
        g.box((dx, dy, (front + dz - 0.047) / 2), (dw + 0.08, dh + 0.028, dz - 0.047 - front), DARK)
    part("Door" if fap else "Door_Slab" if yard else "Door_Panel")
    g.box((dx, dy, dz), (dw, dh, 0.10), DARK, 0.004)
    part("Door_Plank_Joinery")
    for i in range(7):
        x = dx + dw * ((i + 0.5) / 7 - 0.5)
        g.box((x, dy, dz + 0.061), (dw / 7 - 0.003, dh - 0.011, 0.025), trim, 0.003)
    for s in (-1, 1):
        x = dx + s * (dw / 2 + 0.059)
        g.box((x, dy, dz + 0.015), (0.113, dh + 0.023, 0.151), trim, 0.004)
        y = dy + s * (dh / 2 - 0.224)
        g.box((dx, y, dz + 0.094), (dw - 0.018, 0.112, 0.045), DARK, 0.004)
        g.box((dx - dw * 0.32, y, dz + 0.126), (dw * 0.415, 0.041, 0.019), IRON, 0.003)
        for u in (-0.46, -0.32, -0.15):
            g.tube((dx + u * dw, y, dz + 0.135), (dx + u * dw, y, dz + 0.143), 0.011, STEEL, 6)
        g.tube(
            (dx - dw * 0.51, y - 0.064, dz + 0.122),
            (dx - dw * 0.51, y + 0.064, dz + 0.122),
            0.022,
            IRON,
            10,
        )
    g.box((dx, dy + dh / 2 + 0.065, dz + 0.014), (dw + 0.265, 0.115, 0.155), trim, 0.005)
    run = dw - 0.15
    rise = dh - 0.56
    g.box(
        (dx, dy, dz + 0.094),
        (hypot(run, rise) - 0.037, 0.091, 0.041),
        DARK,
        0.003,
        (0, 0, degrees(atan(rise / run))),
    )
    part("Door_Handle")
    px = dx + 0.34 * dw
    for y in (dy - 0.075, dy + 0.075):
        g.tube((px, y, dz + 0.073), (px, y, dz + 0.143), 0.014, IRON, 8)
    g.tube((px, dy - 0.075, dz + 0.143), (px, dy + 0.075, dz + 0.143), 0.014, IRON, 8)
    if fap:
        part("Vent")
        g.box((1, 2.32, 1.22), (0.6, 0.3, 0.04), IRON, 0.007)
        for i in range(-2, 3):
            g.box((1, 2.32 + i * 0.052, 1.262), (0.54, 0.022, 0.076), trim, 0.002, (32, 0, 0))
    else:
        part("SideWindow")
        s = 1 if yard else -1
        z = -0.18 if yard else -0.34
        y = 1.77 if yard else 1.30
        g.box((s * (w + 0.05), y, z), (0.042, 0.49, 0.66), "paint:35474b")
        for d in (-1, 1):
            g.box((s * (w + 0.074), y + d * 0.276, z), (0.115, 0.073, 0.81), trim, 0.005)
            g.box((s * (w + 0.074), y, z + d * 0.365), (0.112, 0.49, 0.073), trim, 0.005)
        g.box((s * (w + 0.105), y, z), (0.074, 0.49, 0.038), trim, 0.003)
        g.box((s * (w + 0.105), y, z), (0.074, 0.038, 0.66), trim, 0.003)
    if yard:
        part("LeanTo")
        for z in (-1.32, 1.08):
            g.box((2.805, 0.61, z), (0.105, 1.22, 0.105), DARK, 0.006)
        g.box((2.805, 1.267, -0.12), (0.115, 0.094, 2.69), TIMBER, 0.004)
        g.box((1.954, 1.397, -0.12), (0.09, 0.09, 2.69), TIMBER, 0.004)
        part("LeanToRoof")
        g.box((2.447, 1.398, -0.12), (1.055, 0.065, 2.85), tin, 0.004, (0, 0, -8.5))


TIMBER = "wood:82684b"


def build(g):
    shed(
        g,
        "FapServiceShed",
        1.58,
        0.15,
        2.35,
        -1.17,
        1.17,
        0.185,
        3.15,
        2.88,
        (0.02, 1.17, 1.25, 1.02, 1.74),
        ["wood:908972", "wood:968f78", "wood:978f7e"],
        "wood:536b61",
        "metal:526461",
    )
    shed(
        g,
        "BabaiShed",
        1.875,
        0.025,
        2.175,
        -1.45,
        1.45,
        0.225,
        2.73,
        3.45,
        (0, 1.16, 1.55, 1.05, 1.76),
        ["wood:765943", "wood:806047", "wood:735742"],
        "wood:997852",
        "metal:6b6761",
    )
    shed(
        g,
        "OutbuildingShed",
        1.78,
        0.24,
        2.1,
        -1.24,
        1.18,
        0.29,
        3.12,
        2.78,
        (0.42, 1.15, 1.31, 1.16, 1.68),
        ["wood:716254", "wood:63594e", "wood:807467"],
        "wood:86624a",
        "metal:754b3b",
    )
