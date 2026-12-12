"""Rebuild forest and roadside visuals from the repository root."""

import subprocess

import forest_edge
import kara_edge
import numpy as np
import roadside
from furniture import Geometry, Kit

# The original road triangulation defines the joins between sections.
SOURCE = "1daf61cd17df95aebacd3562e324763f89b20aba"
KITS = [
    "game/assets/generated/urman_forest_edge_kit.glb",
    "game/assets/models/act1/urman_kara_forest_edge_kit.glb",
    "game/assets/models/act1/urman_wet_village_road_kit.glb",
    "game/assets/models/act1/urman_zirat_roadside_kit.glb",
    "game/assets/models/act1/urman_fap_clinic_kit.glb",
]


def triangles(k, node):
    def data(i):
        a = k.d["accessors"][i]
        v = k.d["bufferViews"][a["bufferView"]]
        fmt = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]]
        n = 3 if a["type"] == "VEC3" else 1
        assert "byteStride" not in v
        return np.frombuffer(
            k.bin, fmt, a["count"] * n, v.get("byteOffset", 0) + a.get("byteOffset", 0)
        )

    return np.concatenate(
        [
            data(p["attributes"]["POSITION"]).reshape(-1, 3)[data(p["indices"])].reshape(-1, 3, 3)
            for p in k.d["meshes"][node["mesh"]]["primitives"]
        ]
    ).astype(float)


def crowns(node, source, original):
    # Reuse the foliage surface so the summer material override never paints leaves as bark.
    name = node["name"]
    if not name.endswith(("_OrganicCrown_00", "_Tall_DeepCanopy_00")):
        return
    prefix = name.rsplit("_", 2)[0]
    for trunk, n in original.items():
        if not trunk.startswith(prefix) or "Trunk" not in trunk or "Spruce" in trunk:
            continue
        pts = triangles(source, n).reshape(-1, 3)
        tip = pts[pts[:, 1] > np.percentile(pts[:, 1], 90) - 1e-5].mean(0)
        size = min(1.7, np.ptp(pts[:, 1]) * 0.21)
        offset = tip - np.array(node.get("translation", [0, 0, 0])) - [0, size * 0.48, 0]
        leaves = Geometry()
        leaves.group(name)
        kara_edge.build(leaves, trunk + "_Crown", None, None)
        for faces in leaves.current.values():
            for f in faces:
                yield f * size + offset


def rebuild(path):
    kit = Kit(path)
    for k in ("images", "textures"):
        kit.d.setdefault(k, [])
    source = Kit(path, subprocess.check_output(["git", "show", SOURCE + ":" + path]))
    original = {n["name"]: n for n in source.d["nodes"] if "mesh" in n}
    for node in kit.d["nodes"]:
        name = node["name"]
        if "mesh" not in node or name.startswith("Zirat"):
            continue
        if "clinic" in path and not name.startswith(
            ("FapBirchShrubMass_", "FapPathPuddleCluster_")
        ):
            continue
        tri = triangles(source, original[name])
        lo, hi = tri.min((0, 1)), tri.max((0, 1))
        g = Geometry()
        g.group(name)
        if "generated/" in path:
            forest_edge.build(g, name, lo, hi)
        elif "kara_" in path or name.startswith("FapBirch"):
            kara_edge.build(g, name, lo, hi)
        else:
            roadside.build(g, name, lo, hi, tri)
        points = np.concatenate([p for faces in g.current.values() for p in faces])
        origin = points.min(0)
        scale = (hi - lo) / np.ptp(points, axis=0)
        prim = []
        extra = list(crowns(node, source, original)) if "kara_" in path else []
        for color, faces in g.current.items():
            fitted = [(p - origin) * scale + lo for p in faces]
            if ("road" in path or name.startswith("FapPath")) and any(
                tag in name for tag in roadside.PROFILES
            ):
                fitted = list(faces)
            if not prim:
                fitted.extend(extra)
            prim.append(kit.primitive(color if ":" in color else "matte:" + color, fitted))
        # The runtime selects a palette by the first surface in Kara and the clinic.
        if "generated/" not in path:
            src = source.d["meshes"][original[name]["mesh"]]["primitives"]
            palette = {m["name"]: i for i, m in enumerate(kit.d["materials"])}
            for i, (color, p) in enumerate(zip(g.current, prim)):
                if "wet_village" in path:
                    key = roadside.WET_NAMES.get(color)
                elif i == 0:
                    key = source.d["materials"][src[0]["material"]]["name"]
                else:
                    continue
                if key is not None:
                    if key not in palette:
                        material = next(m for m in source.d["materials"] if m["name"] == key)
                        palette[key] = kit.add("materials", material)
                    p["material"] = palette[key]
        node["mesh"] = kit.add("meshes", {"name": name, "primitives": prim})
    kit.save()


if __name__ == "__main__":
    for path in KITS:
        print(path, flush=True)
        rebuild(path)
