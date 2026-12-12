"""Rebuild selected clinic and yard assemblies in place. Run from repository root with numpy and Pillow."""

import io
import json
import struct
from collections import defaultdict
from itertools import product
from pathlib import Path

import numpy as np
from PIL import Image

X, Y, Z = np.eye(3)


class Geometry:
    def __init__(self):
        self.parts = defaultdict(lambda: defaultdict(list))

    def group(self, name):
        self.current = self.parts[name]

    def face(self, points, color, normal):
        pts = np.asarray(points)
        if np.cross(pts[1] - pts[0], pts[2] - pts[0]) @ normal < 0:
            pts = pts[::-1]
        self.current[color].append(pts)

    def box(self, center, size, color, bevel=0, rot=(0, 0, 0)):
        a, b, c = np.radians(rot)
        ca, cb, cc = np.cos([a, b, c])
        sa, sb, sc = np.sin([a, b, c])
        R = (
            np.array([[cc, -sc, 0], [sc, cc, 0], [0, 0, 1]])
            @ np.array([[cb, 0, sb], [0, 1, 0], [-sb, 0, cb]])
            @ np.array([[1, 0, 0], [0, ca, -sa], [0, sa, ca]])
        )
        half = np.array(size) * 0.5
        assert min(half) > 0
        e = min(bevel, min(half) * 0.85)

        def corner(sign, i):
            q = half - e
            q[i] += e
            return center + R @ (q * sign)

        for i in range(3):
            j, k = (i + 1) % 3, (i + 2) % 3
            for sign in (-1, 1):
                poly = []
                for u, v in [(-1, -1), (1, -1), (1, 1), (-1, 1)]:
                    s = np.zeros(3)
                    s[i], s[j], s[k] = sign, u, v
                    poly.append(corner(s, i))
                self.face(poly, color, sign * R[:, i])
                if e:
                    for side in (-1, 1):
                        poly = []
                        for val, idx in [(-1, i), (1, i), (1, j), (-1, j)]:
                            s[i], s[j], s[k] = sign, side, val
                            poly.append(corner(s, idx))
                        self.face(poly, color, sign * R[:, i] + side * R[:, j])
        if e:
            for s in product((-1, 1), repeat=3):
                self.face([corner(s, i) for i in range(3)], color, R @ s)

    def tube(self, start, end, radius, color, n=12):
        axis = np.subtract(end, start)
        length = np.linalg.norm(axis)
        assert length > 0
        self.lathe(
            start, [(0, 0), (radius, 0), (radius, length), (0, length)], color, n, axis / length
        )

    def lathe(self, center, profile, color, n=24, axis=Y):
        axis = np.asarray(axis, dtype=float)
        u = np.cross(axis, X if abs(axis[0]) < 0.9 else Z)
        u /= np.linalg.norm(u)
        v = np.cross(axis, u)
        t = np.arange(n) * 2 * np.pi / n
        radial = np.outer(np.cos(t), u) + np.outer(np.sin(t), v)
        for i in range(len(profile) - 1):
            (r, h), (s, k) = profile[i : i + 2]
            if r == s == 0 or (r == s and h == k):
                continue
            a = center + h * axis + r * radial
            b = center + k * axis + s * radial
            for i in range(n):
                poly = [a[i - 1], a[i], b[i], b[i - 1]]
                if not r:
                    poly.pop(0)
                if not s:
                    poly.pop()
                self.current[color].append(np.array(poly))


def grain(kind):
    rng = np.random.default_rng(42)
    y, x = np.indices((512, 512))

    def noise(w, h):
        return np.asarray(
            Image.fromarray(rng.normal(size=(h, w)).astype("f")).resize(
                (512, 512), Image.Resampling.BICUBIC
            )
        )

    detail = noise(512, 512) * 3 + noise(24, 24) * 2
    if kind == "wood":
        curve = y + 6 * np.sin(x * 0.0123 + y * 0.023) + 2 * noise(4, 8)
        detail += noise(6, 245) * 9 + noise(4, 54) * 6 - 10 * np.cos(curve * 0.86)
    elif kind == "cloth":
        detail += 6 * np.sin(x * 2.35) + 6 * np.sin(y * 2.35)
    else:
        detail += noise(72, 72) * 2
    # Blend each edge across the repeat boundary, most visible on long rails.
    for band in (detail, detail.T):
        fade = np.linspace(0, 1, 24)[:, None]
        seam = (band[:24] + band[:-25:-1]) * 0.5
        band[:24] = seam * (1 - fade) + band[:24] * fade
        band[:-25:-1] = seam * (1 - fade) + band[:-25:-1] * fade
    stream = io.BytesIO()
    Image.fromarray(np.clip(234 + detail, 0, 255).astype("uint8")).convert("RGB").save(
        stream, "JPEG", quality=90
    )
    return stream.getvalue()


class Kit:
    def __init__(self, path, data=None):
        self.path = Path(path)
        if data is None:
            data = self.path.read_bytes()
        n = struct.unpack_from("<I", data, 12)[0]
        self.d = json.loads(data[20 : 20 + n])
        self.bin = bytearray(data[28 + n :])
        self.textures = {}
        self.palette = {}
        self.dead = set()

    def add(self, key, value):
        self.d[key].append(value)
        return len(self.d[key]) - 1

    def view(self, data):
        index = self.add(
            "bufferViews", {"buffer": 0, "byteOffset": len(self.bin), "byteLength": len(data)}
        )
        self.bin.extend(data)
        self.bin.extend(bytes(-len(self.bin) % 4))
        return index

    def material(self, color):
        if color in self.palette:
            return self.palette[color]
        kind, tint = color.split(":")
        key = kind if kind in ("wood", "cloth") else "finish"
        if key not in self.textures:
            image = self.add(
                "images",
                {
                    "name": self.path.stem + "_" + key,
                    "bufferView": self.view(grain(key)),
                    "mimeType": "image/jpeg",
                },
            )
            self.textures[key] = self.add("textures", {"source": image})
        rgb = np.array(list(bytes.fromhex(tint))) / 234
        pbr = {
            "baseColorFactor": [*np.minimum(1, rgb**2.2), 1],
            "baseColorTexture": {"index": self.textures[key]},
            "metallicFactor": 0.68 if kind == "metal" else 0,
            "roughnessFactor": {"metal": 0.34, "paint": 0.49, "wood": 0.71, "cloth": 0.91}.get(
                kind, 0.76
            ),
        }
        self.palette[color] = self.add(
            "materials", {"name": "Village_" + kind + "_" + tint, "pbrMetallicRoughness": pbr}
        )
        return self.palette[color]

    def attr(self, a):
        a = np.ascontiguousarray(a, dtype="<f4")
        assert np.isfinite(a).all()
        return self.add(
            "accessors",
            {
                "bufferView": self.view(a.tobytes()),
                "componentType": 5126,
                "count": len(a),
                "type": "VEC" + str(a.shape[1]),
                "min": a.min(0).tolist(),
                "max": a.max(0).tolist(),
            },
        )

    def primitive(self, color, faces):
        triangles = np.array([p[[0, i, i + 1]] for p in faces for i in range(1, len(p) - 1)])
        a, b, c = triangles.transpose(1, 0, 2)
        normals = np.cross(b - a, c - a)
        lens = np.linalg.norm(normals, axis=1)
        assert min(lens) > 1e-12
        normals = normals / lens[:, None]
        # Metric planar grain, parallel to the longer dimension on each face.
        primary = np.ptp(triangles, axis=1).argmax(1)
        secondary = 3 - primary - np.abs(normals).argmax(1)
        secondary = np.where(
            (secondary < 0) | (secondary > 2) | (secondary == primary), (primary + 1) % 3, secondary
        )
        uv = np.take_along_axis(triangles, np.stack([primary, secondary], 1)[:, None, :], axis=2)
        packed = np.column_stack(
            [triangles.reshape(-1, 3), normals.repeat(3, 0), uv.reshape(-1, 2)]
        )
        vertices, ids = np.unique(packed.astype("f"), axis=0, return_inverse=True)
        assert len(vertices) < 65536
        indices = self.add(
            "accessors",
            {
                "bufferView": self.view(ids.astype("<u2").tobytes()),
                "componentType": 5123,
                "count": ids.size,
                "type": "SCALAR",
            },
        )
        return {
            "attributes": {
                "POSITION": self.attr(vertices[:, :3]),
                "NORMAL": self.attr(vertices[:, 3:6]),
                "TEXCOORD_0": self.attr(vertices[:, 6:]),
            },
            "material": self.material(color),
            "indices": indices,
        }

    def replace(self, g, clinic, origins=None):
        origins = origins or {}
        nodes = self.d["nodes"]

        def group_root(name):
            return (
                "BabaiShed_Woodpile"
                if name.startswith("BabaiShed_Woodpile")
                else name.split("_")[0]
            )

        roots = {group_root(k) for k in g.parts} - {"FapInteriorCoatHookRail"}
        for key in ("textures", "images"):
            self.d.setdefault(key, [])
        for root in sorted(roots):
            # A separate nested assembly owns the firewood. At the council
            # annex the engine clips three original rails against the rear wall.
            prefix = "FenceSegment_Picket_" if root == "FenceSegment" else root + "_"
            old = {
                i
                for i, n in enumerate(nodes)
                if "mesh" in n
                and (
                    n["name"].startswith(prefix)
                    or root == "FapInteriorCoatHook"
                    and n["name"].startswith(root)
                )
                and not (
                    root in ("FapInteriorWashUnit", "FapInteriorExamChart")
                    and n["name"].endswith("_LOD1")
                )
                and not (root == "BabaiShed" and n["name"].startswith("BabaiShed_Woodpile_"))
            }
            (parent,) = [n for n in nodes if old.intersection(n.get("children", []))]
            assert old.issubset(parent["children"])
            parent["children"] = [i for i in parent["children"] if i not in old]
            self.dead.update(old)
            for name, colors in g.parts.items():
                if group_root(name) != root and not (
                    root == "FapInteriorCoatHook" and name == "FapInteriorCoatHookRail"
                ):
                    continue
                label = (
                    name
                    + ("_Frame" if name == root else "")
                    + (
                        "_LOD0"
                        if clinic
                        or root in ("Woodpile", "Well", "FenceSegment", "Gate", "OutbuildingShed")
                        else ""
                    )
                )
                origin = origins.get(name)
                if origin is not None:
                    colors = {
                        key: [points - np.array(origin) for points in faces]
                        for key, faces in colors.items()
                    }
                mesh = self.add(
                    "meshes",
                    {
                        "name": label,
                        "primitives": [self.primitive(c, f) for c, f in colors.items()],
                    },
                )
                node = {"name": label, "mesh": mesh}
                if origin is not None:
                    node["translation"] = origin
                parent["children"].append(self.add("nodes", node))
        if clinic:
            for node in nodes:
                if node["name"] == "FapInteriorBench_Left_LOD0":
                    node["name"] = "FapInteriorBench_Seat_LOD0"

    def save(self, *, reuse_streams=False):
        d = self.d
        remap = {
            i: j for j, i in enumerate(i for i in range(len(d["nodes"])) if i not in self.dead)
        }
        d["nodes"] = [d["nodes"][i] for i in remap]
        for n in d["nodes"]:
            if "children" in n:
                n["children"] = [remap[i] for i in n["children"]]
        for sc in d["scenes"]:
            sc["nodes"] = [remap[i] for i in sc["nodes"]]

        # Remove superseded geometry, including its accessors and binary ranges.
        def compact(key, refs):
            refs = list(refs)
            mapping = {v: i for i, v in enumerate(sorted({a[b] for a, b in refs}))}
            d[key] = [d[key][i] for i in mapping]
            for a, b in refs:
                a[b] = mapping[a[b]]

        compact("meshes", ((n, "mesh") for n in d["nodes"] if "mesh" in n))
        prim = [p for m in d["meshes"] for p in m["primitives"]]
        compact(
            "accessors",
            [(p, "indices") for p in prim]
            + [(p["attributes"], k) for p in prim for k in p["attributes"]],
        )
        compact("materials", [(p, "material") for p in prim])
        textures = [
            (v, "index")
            for m in d["materials"]
            for obj in [m, m.get("pbrMetallicRoughness", {})]
            for k, v in obj.items()
            if k.endswith("Texture")
        ]

        # Intern only byte-identical streams with identical layout and usage.
        # This preserves the scene tree and individual material overrides.
        def share(key, refs, identity):
            refs = list(refs)
            first = {}
            for item, field in refs:
                index = item[field]
                item[field] = first.setdefault(identity(d[key][index]), index)
            compact(key, refs)

        def layout(entry):
            return json.dumps(entry, sort_keys=True, separators=(",", ":"))

        def stream(view):
            start = view.get("byteOffset", 0)
            meta = {k: v for k, v in view.items() if k != "byteOffset"}
            return layout(meta), bytes(self.bin[start : start + view["byteLength"]])

        compact("textures", textures)
        compact("images", [(t, "source") for t in d["textures"]])
        if reuse_streams:
            share("bufferViews", [(a, "bufferView") for a in d["accessors"] + d["images"]], stream)
            share(
                "accessors",
                [(p, "indices") for p in prim]
                + [(p["attributes"], key) for p in prim for key in p["attributes"]],
                layout,
            )
            share("images", [(t, "source") for t in d["textures"]], layout)
            share("textures", textures, layout)
        else:
            compact("bufferViews", [(a, "bufferView") for a in d["accessors"] + d["images"]])
        old = self.bin
        self.bin = bytearray()
        for v in d["bufferViews"]:
            start = v.get("byteOffset", 0)
            v["byteOffset"] = len(self.bin)
            self.bin.extend(old[start : start + v["byteLength"]])
            self.bin.extend(bytes(-len(self.bin) % 4))
        d["buffers"][0]["byteLength"] = len(self.bin)
        data = json.dumps(d, separators=(",", ":"), allow_nan=False).encode()
        data += b" " * (-len(data) % 4)
        self.path.write_bytes(
            struct.pack("<4sIII4s", b"glTF", 2, 28 + len(data) + len(self.bin), len(data), b"JSON")
            + data
            + struct.pack("<I4s", len(self.bin), b"BIN\0")
            + self.bin
        )


if __name__ == "__main__":
    import cabinets
    import clinic_furn
    import clinic_out
    import desks
    import gates
    import lanes
    import sheds
    import supplies
    import washroom
    import yard

    buildings = Geometry()
    sheds.build(buildings)
    for path, builders, clinic, shed in [
        (
            "game/assets/models/act1/urman_fap_clinic_kit.glb",
            [
                clinic_furn.build,
                washroom.build,
                washroom.exam_chart,
                supplies.build,
                desks.build,
                cabinets.build,
                clinic_out.build,
                gates.clinic_boundary,
            ],
            True,
            "FapServiceShed",
        ),
        (
            "game/assets/generated/urman_act1_village_landmark_kit.glb",
            [yard.build, lanes.build],
            False,
            "BabaiShed",
        ),
        (
            "game/assets/models/act1/urman_village_exterior_kit.glb",
            [yard.street_props, gates.street_gate, gates.rough_fence],
            False,
            "OutbuildingShed",
        ),
    ]:
        geom = Geometry()
        for build in builders:
            build(geom)
        kit = Kit(path)
        geom.parts.update(
            {
                name: colors
                for name, colors in buildings.parts.items()
                if name.startswith(shed + "_")
            }
        )
        if shed == "BabaiShed":
            yard.pile(geom, "BabaiShed_Woodpile", 1)
        kit.replace(geom, clinic, {**gates.ORIGINS, **washroom.ORIGINS})
        if shed == "BabaiShed":
            # Align the split stack with the long axis under the lean-to.
            node = next(n for n in kit.d["nodes"] if n["name"] == "BabaiShed_Woodpile_Assembly")
            node.update(
                translation=[2.39, 0, -0.12],
                rotation=[0, 2**-0.5, 0, 2**-0.5],
                scale=[0.98, 0.9, 0.76],
            )
        kit.save(reuse_streams=True)
