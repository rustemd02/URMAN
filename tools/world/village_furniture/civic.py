"""Generate the shared school and culture hall prop library from the repository root."""

from pathlib import Path

import numpy as np

import civic_books
import civic_costume
import civic_hall
import civic_lesson
import civic_school
import civic_stage
from furniture import Geometry, Kit

PATH = Path("game/assets/models/act1/urman_civic_props.glb")
brass = "metal:bf9149"
walnut = "wood:704431"
oak = "wood:a8744e"
trim = "wood:432d25"


def flags(g):
    # Local zero is the pole midpoint. The two sides share a continuous fabric grid.
    for sign, key, width, height, colors, bands in [
        (1, "Tatarstan", 1.08, 0.54, ("00864e", "fffdf3", "d72233"), (7, 1, 7)),
        (-1, "Russia", 0.9, 0.6, ("fffdf3", "154499", "ce2837"), (5, 5, 5)),
    ]:
        g.group(key)
        g.lathe(
            (0, 0, 0),
            [
                (0, -1.4),
                (0.195, -1.4),
                (0.195, -1.374),
                (0.145, -1.35),
                (0.065, -1.34),
                (0.04, -1.28),
                (0.023, -1.26),
                (0.023, 1.33),
                (0, 1.33),
            ],
            trim,
            16,
        )
        g.lathe(
            (0, 0, 0),
            [
                (0, 1.3),
                (0.029, 1.3),
                (0.029, 1.34),
                (0.016, 1.35),
                (0.035, 1.376),
                (0.028, 1.4),
                (0, 1.413),
            ],
            brass,
            12,
        )
        for y in [1.29, 1.31 - height]:
            g.lathe(
                (0, y, 0), [(0.023, -0.01), (0.029, -0.01), (0.029, 0.01), (0.023, 0.01)], brass, 12
            )

        def pt(i, j, sign=sign, width=width, height=height):
            u, v = i / 32, j / 15
            f = 2 * np.pi * (u * 2.35 + 0.10 * v + 0.02 * sign)
            return [
                sign * (0.019 + u * width),
                1.30 - v * height - 0.094 * u**1.5 - 0.014 * u * np.sin(f),
                (0.046 * np.sin(f) + 0.012 * np.sin(2 * f)) * (u**0.5),
            ]

        start = 0
        for color, count in zip(colors, bands):
            for i in range(32):
                cuts = (
                    [start, start + count]
                    if count == 1
                    else [start, start + count / 2, start + count]
                )
                for j, end in zip(cuts[:-1], cuts[1:]):
                    g.face(
                        [pt(i, j), pt(i + 1, j), pt(i + 1, end), pt(i, end)],
                        "cloth:" + color,
                        [0, 0, 1],
                    )
            start += count


def lobby(g):
    g.group("ArchiveScanner")
    plastic = "paint:dad7c7"
    dark = "paint:373d40"
    g.box((0, -0.021, 0), (0.45, 0.058, 0.32), plastic, 0.011)
    g.box((0, 0.009, 0), (0.428, 0.009, 0.308), dark, 0.003)
    g.box((0, 0.031, 0.009), (0.431, 0.035, 0.28), plastic, 0.008)
    g.box((0, 0.03, 0.146), (0.104, 0.011, 0.014), dark, 0.004)
    for x in (-0.16, 0.16):
        g.box((x, 0.018, -0.142), (0.058, 0.034, 0.023), dark, 0.004)
    for i in range(3):
        g.tube(
            (0.12 + 0.026 * i, 0.002, 0.158),
            (0.12 + 0.026 * i, 0.002, 0.162),
            0.006,
            "paint:359882" if not i else dark,
            10,
        )
    g.group("EntryMat")
    g.box((0, -0.002, 0), (2.2, 0.008, 0.8), "rubber:333836", 0.003)
    g.box((0, 0.004, 0), (2.15, 0.004, 0.75), "cloth:796e5b")
    for s in (-1, 1):
        for z in (0.30, 0.32):
            g.box((0, 0.0065, s * z), (2.15, 0.001, 0.012), "cloth:403934")
    g.group("CloakCounter")
    g.box((0, -0.468, 0), (2.31, 0.104, 0.41), trim)
    g.box((0, 0.494, 0), (2.4, 0.062, 0.5), oak, 0.009)
    g.box((0, 0.02, 0), (2.34, 0.885, 0.43), walnut)
    for x in (-0.87, -0.29, 0.29, 0.87):
        for s in (-1, 1):
            g.box((x, 0.02, s * 0.219), (0.54, 0.806, 0.012), oak)
            g.box((x, 0.02, s * 0.229), (0.49, 0.752, 0.009), walnut, 0.003)
    for s in (-1, 1):
        g.tube((-1.17, 0.245, s * 0.236), (1.17, 0.245, s * 0.236), 0.012, brass, 8)
        for x in (-1.13, 0, 1.13):
            g.tube((x, 0.245, s * 0.215), (x, 0.245, s * 0.236), 0.02, brass, 8)
    g.group("Token")
    g.lathe(
        (0, -0.01, 0),
        [(0, -0.004), (0.031, -0.004), (0.034, 0), (0.031, 0.004), (0, 0.004)],
        brass,
        16,
        axis=np.array([0.0, 0.0, 1.0]),
    )
    g.box((0, -0.041, 0), (0.05, 0.008, 0.02), trim)
    g.group("CoatRack")
    for x in (-0.49, 0.49):
        g.box((x, 0, 0), (0.06, 1.9, 0.067), walnut, 0.005)
    for y in (-0.78, 0.6, 0.86):
        g.box((0, y, 0), (1.04, 0.105, 0.08), oak, 0.004)
    for x in np.linspace(-0.4, 0.4, 5):
        g.tube((x, 0.61, 0.038), (x, 0.565, 0.106), 0.011, brass, 8)
        g.tube((x, 0.565, 0.106), (x, 0.62, 0.127), 0.011, brass, 8)
    g.group("TicketBooth")
    g.box((0, -0.34, 0), (0.83, 0.92, 0.72), walnut, 0.007)
    for s in (-1, 1):
        g.box((0, -0.34, s * 0.363), (0.73, 0.79, 0.02), oak, 0.005)
        g.box((0, -0.34, s * 0.38), (0.65, 0.70, 0.018), walnut, 0.005)
        for x in (-0.38, 0.38):
            g.box((x, 0.44, s * 0.333), (0.055, 0.64, 0.055), walnut, 0.004)
    g.box((0, 0.14, 0), (0.88, 0.05, 0.80), oak, 0.008)
    g.box((0, 0.767, 0), (0.88, 0.066, 0.8), oak, 0.008)
    for x in (-0.34, -0.29, 0.29, 0.34):
        g.tube((x, 0.165, -0.336), (x, 0.734, -0.336), 0.01, brass, 8)
    for x in (-0.175, 0.175):
        g.box((x, 0.186, -0.154), (0.25, 0.042, 0.118), "cloth:c5bd98", 0.003)


def main():
    g = Geometry()
    for module in (civic_school, civic_lesson, civic_stage, civic_costume):
        module.build(g)
    flags(g)
    lobby(g)
    civic_books.build(g)
    civic_hall.build(g)
    k = Kit.__new__(Kit)
    k.path = PATH
    k.d = {
        key: []
        for key in [
            "meshes",
            "nodes",
            "materials",
            "accessors",
            "bufferViews",
            "textures",
            "images",
        ]
    }
    k.d.update(asset={"version": "2.0"}, buffers=[{}], scenes=[{"nodes": [0]}], scene=0)
    k.bin = bytearray()
    k.dead = set()
    k.palette, k.textures = {}, {}
    k.add("nodes", {"name": "CivicProps", "children": list(range(1, len(g.parts) + 1))})
    for name, palette in g.parts.items():
        prim = [k.primitive(c, f) for c, f in palette.items()]
        if name in ("Russia", "Tatarstan"):
            for p in prim[2:]:
                k.d["materials"][p["material"]]["doubleSided"] = True
        idx = k.add("meshes", {"name": name, "primitives": prim})
        k.add("nodes", {"name": name, "mesh": idx})
    k.save(reuse_streams=True)


if __name__ == "__main__":
    main()
