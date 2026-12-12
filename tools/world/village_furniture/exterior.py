"""Rebuild the secondary exterior kits, using the pre-detail meshes for branch axes and seams."""

import subprocess

import ground_detail
import numpy as np
import outyards
import seasons
import threshold
from furniture import Geometry, Kit
from landscape import triangles

BASE = "e2354c7eef089bc0d87f780a9cb8aaa7ea84e424"
FILES = [
    "game/assets/models/agent_b_act1/agentb_foliage_kit.glb",
    "game/assets/models/agent_b_act1/agentb_kara_edge_kit.glb",
    "game/assets/models/agent_b_act1/agentb_terrain_road_kit.glb",
    "game/assets/models/agent_b_act1/agentb_village_buildings_kit.glb",
    "game/assets/models/agent_b_act1/agentb_zirat_kit.glb",
]
YARDS = {
    "Fence",
    "FenceBabaiN",
    "FenceBabaiS",
    "FenceBabaiW",
    "Gate",
    "GateBabai",
    "LeanToA5",
    "LeanToBabai",
    "ShedBabai",
    "Well",
    "Woodpile",
    "WoodpileBabai",
    "WoodpileBanya",
    "Banya",
}


def build(path):
    kit = Kit(path, subprocess.check_output(["git", "show", BASE + ":" + path]))
    for key in ("textures", "images"):
        kit.d.setdefault(key, [])
    for node in kit.d["nodes"]:
        if "mesh" not in node:
            continue
        name = node["name"]
        if "village" in path and name.split("_")[0] not in YARDS:
            continue
        if "zirat" in path and not name.startswith(("Zirat_Fence", "Zirat_Gate")):
            continue
        if name == "Terrain_Main":
            continue
        mesh = kit.d["meshes"][node["mesh"]]
        original = mesh["primitives"][0]
        if "terrain" in path and not name.startswith("FordStone"):
            ground_detail.sculpt(kit, name, original)
            continue
        tri = triangles(kit, node)
        g = Geometry()
        g.group(name)
        if "terrain" in path:
            # Broad worn stepping stones with an uneven apron of broken edges.
            rng = np.random.default_rng(int(name.split("_")[-1]))
            angle = np.arange(11) * np.pi * 2 / 11
            base = np.stack([np.cos(angle), np.zeros(11), np.sin(angle)], axis=1) * rng.uniform(
                0.82, 1.08, (11, 1)
            )
            prev = None
            for y, r in [(0, 0.86), (0.26, 1), (0.78, 0.97), (1, 0.81)]:
                ring = base * r + [0, y, 0]
                if not y:
                    g.face(ring, "stone:6f7264", [0, -1, 0])
                else:
                    for i in range(11):
                        g.face(
                            [prev[i - 1], prev[i], ring[i], ring[i - 1]],
                            "stone:6f7264" if y < 1 or i % 3 else "stone:92907c",
                            base[i],
                        )
                prev = ring
            g.face(ring, "stone:6f7264", [0, 1, 0])
        else:
            module = seasons if "foliage" in path else threshold if "kara" in path else outyards
            module.build(g, name, tri)
        if name.startswith("Winter") and name.endswith("_Trunk") and "Spruce" not in name:
            seasons.winter_twigs(g, name, tri)
        pts = np.concatenate([f for faces in g.current.values() for f in faces])
        origin = pts.min(0)
        scale = np.ptp(tri, (0, 1)) / np.ptp(pts, 0)
        lo = tri.min((0, 1))
        if name.startswith("Spruce_") and "_Tier" in name:
            tier = int(name[-1])
            target = np.array([1.62 - 0.32 * tier, 0.80 - 0.06 * tier, 1.62 - 0.32 * tier])
            lo = lo + (np.ptp(tri, (0, 1)) - target) * 0.5
            scale = target / np.ptp(pts, 0)
        prim = []
        # Keep smooth indexed skeletons intact. Frost and shoots use a second
        # surface, without flattening the normals of thousands of bark triangles.
        retained = (
            "foliage" in path
            and seasons.BASE in g.current
            and len(g.current[seasons.BASE]) >= len(tri)
            and np.array_equal(g.current[seasons.BASE][: len(tri)], tri)
        )
        if retained:
            prim.append(original)
            g.current[seasons.BASE] = g.current[seasons.BASE][len(tri) :]
        for color, faces in g.current.items():
            if not faces:
                continue
            fitted = faces if retained else [(p - origin) * scale + lo for p in faces]
            p = kit.primitive(color, fitted)
            if retained and color == seasons.BASE:
                p["material"] = original["material"]
            if not prim:
                p["material"] = original["material"]
            prim.append(p)
        mesh["primitives"] = prim
    if "kara" in path:
        parts = {n["name"]: n for n in kit.d["nodes"] if n["name"].startswith("KaraGesture_")}
        for first, last in [("Stem", "Arm"), ("Arm", "Wrist")]:
            a, b = [parts["KaraGesture_" + x] for x in (first, last)]
            delta = np.array(b["translation"]) - a["translation"]
            ends = []
            for n in (a, b):
                cloud = triangles(kit, n).reshape(-1, 3)
                ends.append(
                    np.array(
                        [
                            cloud[cloud[:, 0] < cloud[:, 0].min() + 0.04].mean(0),
                            cloud[cloud[:, 0] > cloud[:, 0].max() - 0.04].mean(0),
                        ]
                    )
                )
            _, p, q = min(
                ((np.linalg.norm(p - q), p, q) for p in ends[0] for q in ends[1] + delta),
                key=lambda x: x[0],
            )
            g = Geometry()
            g.group(first)
            g.tube(p, q, 0.045 if first == "Stem" else 0.024, threshold.BARK, 7)
            mesh = kit.d["meshes"][a["mesh"]]
            joint = kit.primitive(threshold.BARK, g.current[threshold.BARK])
            joint["material"] = mesh["primitives"][0]["material"]
            mesh["primitives"].append(joint)
    kit.save()


if __name__ == "__main__":
    for f in FILES:
        print(f, flush=True)
        build(f)
