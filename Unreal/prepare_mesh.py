"""Stage the village house and pine for the UE OBJ importer. Requires numpy."""
from pathlib import Path
import json
import shutil
import struct

import numpy as np

HERE = Path(__file__).resolve().parent
SRC = HERE.parent / "game/assets/models/act1"
OUT = HERE / "Staging"


def stage(name, source, suffix, include, pitch=1.):
    with (SRC / (source + ".glb")).open("rb") as f:
        assert f.read(4) == b"glTF"
        f.seek(12)
        length, kind = struct.unpack("<I4s", f.read(8))
        assert kind == b"JSON"
        doc = json.loads(f.read(length))
        length, kind = struct.unpack("<I4s", f.read(8))
        assert kind == b"BIN\0"
        data = f.read(length)

    def access(i):
        a = doc["accessors"][i]
        view = doc["bufferViews"][a["bufferView"]]
        dtype = np.dtype({5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]])
        width = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]]
        return np.ndarray((a["count"], width), dtype, data,
                          view.get("byteOffset", 0) + a.get("byteOffset", 0),
                          (view.get("byteStride", width * dtype.itemsize), dtype.itemsize))

    positions, normals, coords, faces = [], [], [], []
    count = 0

    def visit(index, parent):
        nonlocal count
        node = doc["nodes"][index]
        local = np.eye(4)
        if "matrix" in node:
            local = np.array(node["matrix"]).reshape(4, 4).T
        else:
            x, y, z, w = node.get("rotation", [0, 0, 0, 1])
            cross = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
            local[:3, :3] = (np.eye(3) + 2 * (cross @ cross + w * cross)) * node.get("scale", [1]*3)
            local[:3, 3] = node.get("translation", [0]*3)
        world = parent @ local
        for child in node.get("children", []):
            visit(child, world)
        if "mesh" not in node or not include(node["name"]):
            return
        transform = world[[2, 1, 0], :3]
        for p in doc["meshes"][node["mesh"]]["primitives"]:
            assert p.get("mode", 4) == 4
            attr = p["attributes"]
            pos = np.einsum("ni,ji->nj", access(attr["POSITION"]), transform) + world[[2, 1, 0], 3]
            normal = np.einsum("ni,ij->nj", access(attr["NORMAL"]), np.linalg.inv(transform))
            normal /= np.linalg.norm(normal, axis=1, keepdims=True)
            if pitch != 1.:
                roof=pos[:,1]>2.85
                pos[roof,1]=2.85+(pos[roof,1]-2.85)*pitch
                normal[roof,1]/=pitch
                normal/=np.linalg.norm(normal,axis=1,keepdims=True)
            uv = access(attr["TEXCOORD_0"]).copy()
            uv[:, 1] = 1 - uv[:, 1]
            tri = access(p["indices"]).reshape(-1, 3).astype(np.int64)
            assert tri.max() < len(pos) and len(pos) == len(normal) == len(uv)
            if np.linalg.det(transform) < 0:
                tri = tri[:, ::-1]
            faces.append(tri + count + 1)
            positions.append(pos)
            normals.append(normal)
            coords.append(uv)
            count += len(pos)

    for index in doc["scenes"][doc.get("scene", 0)]["nodes"]:
        visit(index, np.eye(4))
    xyz, uv, norm, tri = map(np.vstack, (positions, coords, normals, faces))
    assert all(np.isfinite(a).all() for a in (xyz, uv, norm))
    with (OUT / (name + ".obj")).open("w") as f:
        f.write("o " + name + "\n")
        np.savetxt(f, xyz, "v %.8g %.8g %.8g")
        np.savetxt(f, uv, "vt %.8g %.8g")
        np.savetxt(f, norm, "vn %.8g %.8g %.8g")
        np.savetxt(f, np.repeat(tri, 3, axis=1), "f %d/%d/%d %d/%d/%d %d/%d/%d")
    texture = SRC / (source + suffix)
    if pitch == 1.: shutil.copyfile(texture, OUT / (name + texture.suffix))
    print(name, len(xyz), "vertices,", len(tri), "triangles; bounds (m)", xyz.min(0), xyz.max(0))


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    stage("House", "neighbor-house-a-pbr-v2", "_0.jpg", lambda n: "Snow" not in n and "LOD1" not in n)
    stage("Pine", "urman_winter_pine_meshy_v1", "_texture_0.png", lambda n: n == "WinterPine_LOD1")
    for variant, pitch in (("Steep",1.33),("Low",.64)):
        stage(variant,"neighbor-house-a-pbr-v2","_0.jpg",lambda n:"Snow" not in n and "LOD1" not in n,pitch)
    from prepare_lamp import lantern
    lantern()
