"""Rebuild the courtyard loft siding and flying crow from the repository root."""

import subprocess

import numpy as np

import crow
from furniture import Geometry, Kit
from landscape import triangles

PATH = "game/assets/models/act1/urman_village_exterior_kit.glb"


def siding(g, name, points):
    """Continuous backing and shallow V joints, within the original wall envelope."""
    low, high = points.min(0), points.max(0)
    side = "_Left_Wall" in name or "_Right_Wall" in name
    outward = 1 if ("Front" in name or "_Right_Wall" in name) else -1
    gable = "Gable" in name
    # Horizontal courses under the rake. Upright boarding below.
    u, v, w = (1, 0, 2) if gable else (2, 1, 0) if side else (0, 1, 2)
    U, V, W = np.eye(3)[[u, v, w]]
    W *= outward
    back, front = min(points @ W), max(points @ W)
    start, end = low[u], high[u]

    def edge(t, d):
        inset = (t - start) / (end - start) * (high[v] - low[v]) / 2 if gable else 0
        return [t * U + y * V + d * W for y in (low[v] + inset, high[v] - inset)]

    g.group(name)

    def face(p, n):
        if np.linalg.norm(p[-1] - p[-2]) < 1e-7:
            p = p[:-1]
        if np.linalg.norm(p[0] - p[1]) < 1e-7:
            p = p[1:]
        if len(p) >= 3:
            g.face(p, "wood:735742", n)

    count = round((end - start) / 0.177)
    cuts = [(start, front)]
    for i in range(1, count):
        t = start + (end - start) * i / count
        cuts.extend([(t - 0.012, front), (t, front - 0.013), (t + 0.012, front)])
    cuts.append((end, front))
    # Traverse each strip in matching order so the bevels close at the ends.
    for (a, d), (b, e) in zip(cuts[:-1], cuts[1:]):
        p, q = edge(a, d), edge(b, e)
        r = edge(start, back)
        face(p + q[::-1], W)
        for j in (0, 1):
            face([p[j], q[j], r[j]], (2 * j - 1) * V)
    for j in (0, 1):
        face([edge(end, front)[j], edge(end, back)[j], edge(start, back)[j]], (2 * j - 1) * V)
    face(edge(start, back) + edge(end, back)[::-1], -W)
    for t, n in [(start, -U), (end, U)]:
        if not gable or t != end:
            face(edge(t, front) + edge(t, back)[::-1], n)


def main():
    k = Kit(PATH, subprocess.check_output(["git", "show", "e932552:" + PATH]))
    g = Geometry()
    crow.build(g, k)
    for node in k.d["nodes"]:
        name = node["name"]
        if name.startswith("HeroYardShed_") and ("Wall" in name or "Gable" in name):
            siding(g, name, triangles(k, node).reshape(-1, 3))
        if name not in g.parts:
            continue
        mesh = k.d["meshes"][node["mesh"]]
        assert sum(t.get("mesh") == node["mesh"] for t in k.d["nodes"]) == 1
        original = mesh["primitives"][0]["material"]
        mesh["primitives"] = [k.primitive(c, f) for c, f in g.parts[name].items()]
        if name.startswith("Hero"):
            mesh["primitives"][0]["material"] = original
    k.save(reuse_streams=True)


if __name__ == "__main__":
    main()
