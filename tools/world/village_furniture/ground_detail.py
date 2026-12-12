"""Small-scale erosion. Preserve shared road edges, road paint and the one-surface apron contract."""

from random import Random

import numpy as np


def read(kit, i):
    a = kit.d["accessors"][i]
    v = kit.d["bufferViews"][a["bufferView"]]
    assert a["componentType"] == 5126 and a["type"] == "VEC3"
    return (
        np.frombuffer(
            kit.bin, "<f4", a["count"] * 3, v.get("byteOffset", 0) + a.get("byteOffset", 0)
        )
        .reshape(-1, 3)
        .astype(float)
    )


def sculpt(kit, name, prim):
    attrs = prim["attributes"]
    pts = read(kit, attrs["POSITION"])
    normals = read(kit, attrs["NORMAL"])
    idx = kit.d["accessors"][prim["indices"]]
    view = kit.d["bufferViews"][idx["bufferView"]]
    fmt = {5123: "<u2", 5125: "<u4", 5121: "u1"}[idx["componentType"]]
    faces = (
        np.frombuffer(
            kit.bin, fmt, idx["count"], view.get("byteOffset", 0) + idx.get("byteOffset", 0)
        )
        .reshape(-1, 3)
        .astype(int)
    )
    rng = Random(name)
    if "COLOR_0" in attrs:
        # Long streaks of damp soil alternate with short patches of aggregate.
        c = read(kit, attrs["COLOR_0"])
        x, _, z = pts.T
        stripe = np.sin(18 * x + 1.6 * np.sin(z * 1.3) + 0.45 * np.cos(7 * z))
        grit = np.cos(x * 33 + z * 28) * np.sin(x * 17 - z * 45)
        attrs["COLOR_0"] = kit.attr(
            np.clip(
                c * (0.97 + 0.087 * stripe + 0.082 * grit + 0.059 * np.cos(z * 2.7))[:, None], 0, 1
            )
        )
        return
    assert set(attrs) == {"POSITION", "NORMAL"}
    family = name.split("_")[0]
    depth = {
        "Apron": 0.013,
        "Grade": 0.044,
        "BabaiYard": 0.018,
        "MudStrip": 0.009,
        "Ditch": 0.052,
        "Rut": 0.008,
        "Puddle": 0.002,
    }[family]
    if "WetPocket" in name:
        depth = 0.002
    # Inset triangular shelves retain the complete original boundary. Long narrow
    # triangles make longitudinal ruts and low ridges on the banks.
    extra = []
    out = []
    for face in faces:
        tri = pts[face]
        normal = np.cross(tri[1] - tri[0], tri[2] - tri[0])
        if abs(normal[1]) < 1e-6 or (family in ("Grade", "Ditch") and rng.random() < 0.32):
            out.append(face)
            continue
        center = tri.mean(0)
        factor = rng.uniform(0.36, 0.79)
        inner = center + (tri - center) * factor
        h = depth * rng.uniform(0.3, 1)
        if family in ("Rut", "Ditch", "MudStrip") or "Bed" in name:
            h = -h
        inner[:, 1] += h * np.array([1, 0.66, rng.uniform(0.18, 0.93)])
        start = len(pts) + len(extra)
        extra.extend(inner)
        for i in range(3):
            j = (i + 1) % 3
            out.extend([(face[i], face[j], start + j), (face[i], start + j, start + i)])
        out.append((start, start + 1, start + 2))
    if not extra:
        return
    vertices = np.vstack([pts, extra])
    ids = np.asarray(out, dtype="<u2")
    assert len(vertices) < 65536
    a, b, c = vertices[ids].transpose(1, 0, 2)
    raw = np.cross(b - a, c - a)
    raw *= np.sign(raw[:, 1:2])
    ns = np.zeros_like(vertices)
    for i in range(3):
        np.add.at(ns, ids[:, i], raw)
    ns[: len(pts)] = normals
    ns /= np.maximum(1e-12, np.linalg.norm(ns, axis=1, keepdims=True))
    attrs["POSITION"] = kit.attr(vertices)
    attrs["NORMAL"] = kit.attr(ns)
    prim["indices"] = kit.add(
        "accessors",
        {
            "bufferView": kit.view(ids.tobytes()),
            "componentType": 5123,
            "count": ids.size,
            "type": "SCALAR",
        },
    )
