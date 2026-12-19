"""Fit Microsoft Rocketbox faces, clothes and mocap to Urman's resident contract.

See game/assets/third_party/rocketbox/README.md. Source exports keep the FBX
bind chart. Baking it below puts vertices, IK samples and soles in metres Y-up.
"""
import argparse
import json
from pathlib import Path
import struct

import numpy as np
from scipy.spatial.transform import Rotation, Slerp

import rocket_beard
import rocket_silver
import rocket_faces
import rocket_headwear
import rocket_motion

# Linear multiplier at the lower end of the neck in portrait.gdshader.
ALSU_NECK_TINT = (.79, .76, .93)

# Game prefix, clothed body, face. The same head fits both seasonal jackets.
CAST = {
    "Alsu": ("Alsu", "F07", "F07"),
    "AlsuSummer": ("Alsu", "F08", "F07"),
    "Mansur": ("Mansur", "M03", "M03"),
    "Gulsina": ("Gulsina", "F14", "F09"),
    "TimurHazrat": ("TimurHazrat", "M15", "M02"),
    "Naila": ("Naila", "F09", "F14"),
    "Rinat": ("Rinat", "M07", "M07"),
    "Resident": ("Resident", "M05", "M05"),
    "Tamara": ("Tamara", "F15", "F15"),
    "PhoneGuy": ("PhoneGuy", "M10", "M10"),
    "Kid1": ("PhoneGuy", "Boy01", "Boy01"),
    "Kid2": ("Alsu", "Girl01", "Girl01"),
    "Kid3": ("PhoneGuy", "Boy01", "Boy01"),
}
BONES = {"Bip01": "root", "Bip01 Pelvis": "pelvis", "Bip01 Spine": "spine_01",
         "Bip01 Spine1": "spine_02", "Bip01 Spine2": "spine_03",
         "Bip01 Neck": "neck_01", "Bip01 Head": "Head"}
for side in ("L", "R"):
    for source, dest in zip(("Thigh", "Calf", "Foot", "Toe0", "Clavicle", "UpperArm", "Forearm", "Hand"),
                            ("thigh", "calf", "foot", "ball", "clavicle", "upperarm", "lowerarm", "hand")):
        BONES[f"Bip01 {side} {source}"] = dest + "_" + side.lower()

# Indices into the published facial FBX (visemes followed by ARKit poses).
EXPRESSIONS = {"Blink": (23, 24), "Open": (10,), "Smile": (58, 59), "Concern": (17,),
               "Round": (13,), "Press": (1,), "Spread": (11,), "Squint": (33, 34),
               "LookLeft": (30, 29), "LookRight": (28, 31), "LookUp": (35, 36),
               "LookDown": (25, 26)}
# Paired F07 ocular morphs measured on both corneas in the +Z bind.
# Each pair moves the pupils together in the actor's X/Y directions.
ALSU_EXPRESSIONS = {**EXPRESSIONS, "LookLeft": (28, 29),
                    "LookRight": (27, 30), "LookUp": (31, 32)}
DTYPE = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}
SIZE = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
UP = np.array([[1., 0, 0], [0, 0, 1], [0, -1, 0]])


def unit(x):
    return x / np.maximum(1e-12, np.linalg.norm(x, axis=1, keepdims=True))


class Source:
    def __init__(self, path, key):
        stem = {"F": "Female_Adult_", "M": "Male_Adult_", "Boy": "Male_Child_",
                "Girl": "Female_Child_"}[key[:-2]] + key[-2:]
        raw = (path / (stem + ".glb")).read_bytes()
        length = struct.unpack_from("<I", raw, 12)[0]
        self.doc = json.loads(raw[20:20+length])
        self.blob = memoryview(raw)[28+length:]
        self.nodes = self.doc["nodes"]
        self.joints = [self.nodes[i]["name"] for i in self.doc["skins"][0]["joints"]]
        self.parts = {}
        for p in self.doc["meshes"][0]["primitives"]:
            name = self.doc["materials"][p["material"]]["name"]
            self.parts[name.split("_")[-1]] = name, p

    def read(self, index):
        a = self.doc["accessors"][index]
        count, width = a["count"], SIZE[a["type"]]
        fmt = DTYPE[a["componentType"]]

        def view(spec, n, columns, dtype):
            v = self.doc["bufferViews"][spec["bufferView"]]
            size = np.dtype(dtype).itemsize
            return np.ndarray((n, columns), dtype=dtype, buffer=self.blob,
                              offset=v.get("byteOffset", 0) + spec.get("byteOffset", 0),
                              strides=(v.get("byteStride", columns * size), size))

        data = view(a, count, width, fmt).copy() if "bufferView" in a else np.zeros((count, width), dtype=fmt)
        if "sparse" in a:
            s = a["sparse"]
            i = s["indices"]
            data[view(i, s["count"], 1, DTYPE[i["componentType"]]).ravel()] = view(s["values"], s["count"], width, fmt)
        return data

    def clips(self):
        for animation in self.doc["animations"]:
            channels = {}
            length = 0.
            for ch in animation["channels"]:
                node, prop = ch["target"]["node"], ch["target"]["path"]
                sampler = animation["samplers"][ch["sampler"]]
                time = self.read(sampler["input"]).ravel()
                values = self.read(sampler["output"])
                length = max(length, float(time[-1]))
                channels[self.nodes[node]["name"], prop] = time, values
            frames = np.linspace(0, length, round(length*30)+1)
            tracks = {}
            for key, (t, values) in channels.items():
                if len(t) == 1:
                    tracks[key] = np.tile(values, (len(frames), 1))
                elif key[1] == "rotation":
                    tracks[key] = Slerp(t, Rotation.from_quat(values))(frames.clip(t[0], t[-1])).as_quat()
                else:
                    tracks[key] = np.column_stack([np.interp(frames, t, x) for x in values.T])
            yield animation["name"], (length, tracks)


class Actor:
    def __init__(self, prefix, source, maps):
        self.prefix = prefix
        self.maps = maps
        self.bin = bytearray()
        self.d = {k: [] for k in ("accessors", "bufferViews", "materials", "meshes", "images", "textures", "animations")}
        self.d.update(asset={"version": "2.0", "copyright": "Copyright (c) 2020 Microsoft. MIT, see LICENSE.md"},
                      extensionsUsed=["EXT_texture_webp"], extensionsRequired=["EXT_texture_webp"],
                      scene=0, scenes=[{"nodes": [0, 1]}])
        self.nodes = self.d["nodes"] = [{"name": prefix+"_Anchor"}, {"name": prefix+"_Rig", "children": []}]
        self.bones = {}
        self.axes = {}
        inverse = []

        def bone(i, parent, transform, parent_axis):
            source_node = source.nodes[i]
            name = source_node["name"]
            self.bones[name] = len(self.nodes)
            node = {"name": BONES.get(name, name.replace(" ", ""))}
            parent.setdefault("children", []).append(len(self.nodes))
            self.nodes.append(node)
            # The phone, lamp, driver look-at and conversation modifiers use
            # local +Y down the arm and local +Z forward from the head.
            axis = Rotation.identity()
            if name.endswith((" UpperArm", " Forearm", " Hand")):
                axis = Rotation.from_euler("z", -90, degrees=True)
            elif name in {"Bip01 Head", "Bip01 Neck", "Bip01 Spine2"}:
                axis = Rotation.from_matrix([[0,1,0],[0,0,1],[1,0,0]])
            self.axes[name] = (parent_axis.inv(), axis)
            local = np.eye(4)
            q = parent_axis.inv()*Rotation.from_quat(source_node.get("rotation", [0,0,0,1]))*axis
            node["rotation"] = q.as_quat().tolist()
            local[:3, :3] = q.as_matrix()
            if "translation" in source_node:
                local[:3, 3] = parent_axis.inv().apply(source_node["translation"])
                node["translation"] = local[:3, 3].tolist()
            rest = transform @ local
            inverse.append(np.linalg.inv(rest).T.ravel())
            for j in source_node.get("children", []):
                bone(j, node, rest, axis)

        bone(1, self.nodes[1], np.eye(4), Rotation.identity())
        self.d["skins"] = [{"joints": list(self.bones.values()), "skeleton": 2,
                            "inverseBindMatrices": self.put(inverse, "MAT4")}]

    def view(self, data):
        result = len(self.d["bufferViews"])
        self.d["bufferViews"].append({"buffer": 0, "byteOffset": len(self.bin), "byteLength": len(data)})
        self.bin.extend(data)
        self.bin.extend(bytes(-len(self.bin) % 4))
        return result

    def put(self, data, kind, component=5126, bounds=False):
        a = np.ascontiguousarray(data, dtype=DTYPE[component]).reshape(-1, SIZE[kind])
        assert len(a) and np.isfinite(a).all()
        desc = {"type": kind, "componentType": component, "count": len(a), "bufferView": self.view(a.tobytes())}
        if bounds:
            desc.update(min=a.min(axis=0).tolist(), max=a.max(axis=0).tolist())
        self.d["accessors"].append(desc)
        return len(self.d["accessors"])-1

    def material(self, name):
        pbr = {"roughnessFactor": .81, "metallicFactor": 0.}
        m = {"name": name, "doubleSided": True, "pbrMetallicRoughness": pbr}
        if name.endswith(("_body", "_head", "_opacity")):
            i = len(self.d["images"])
            v = self.view((self.maps / (name+".webp")).read_bytes())
            self.d["images"].append({"name": name, "bufferView": v, "mimeType": "image/webp"})
            self.d["textures"].append({"extensions": {"EXT_texture_webp": {"source": i}}})
            pbr["baseColorTexture"] = {"index": i}
        if name.endswith("_opacity"):
            m.update(alphaMode="MASK", alphaCutoff=.45)
        self.d["materials"].append(m)
        return len(self.d["materials"])-1

    def mesh(self, piece, vertices, triangles, material, shapes=None, *, coarse=None):
        if piece == "Nape" and self.prefix == "Alsu":
            # The summer shirt exposes a separate strip of the head atlas.
            vertices["COLOR_0"] *= ALSU_NECK_TINT
        indices, inverse = np.unique(triangles.ravel(), return_inverse=True)
        a = {}
        for key, data in vertices.items():
            a[key] = self.put(data[indices], "VEC"+str(data.shape[1]),
                              5123 if key=="JOINTS_0" else 5126, key=="POSITION")
        base = {"material": material, "attributes": a, "indices": self.put(inverse, "SCALAR", 5123)}
        # The far copy has no facial animation buffers. Godot builds index
        # reductions for each rigid surface on import (including the far face).
        for lod in (0, 1):
            name = f"{self.prefix}_{piece}_LOD{lod}"
            prim = dict(base)
            if coarse is not None and lod == 1:
                # The close-up subdivision retains the original point IDs.
                # Restrict the far mesh to those points, including its
                # vertex buffers, so only LOD0 pays for fine skin detail.
                used, remap = np.unique(coarse.ravel(), return_inverse=True)
                prim["indices"] = self.put(remap, "SCALAR", 5123)
                prim["attributes"] = {
                    key: self.put(data[used], "VEC"+str(data.shape[1]),
                                  5123 if key=="JOINTS_0" else 5126, key=="POSITION")
                    for key, data in vertices.items()}
            mesh = {"name": name, "primitives": [prim]}
            if lod == 0 and piece == "Silver" and self.prefix == "Alsu":
                drops = list(rocket_silver.swing(vertices["POSITION"], vertices["NORMAL"]))
                prim["targets"] = [{"POSITION": self.put(dp[indices], "VEC3", bounds=True),
                                    "NORMAL": self.put(dn[indices], "VEC3")} for _, dp, dn in drops]
                mesh["extras"] = {"targetNames": [label for label, _, _ in drops]}
                mesh["weights"] = [0.] * len(drops)
            if shapes and lod == 0:
                prim["targets"] = [{"POSITION": self.put(x[indices], "VEC3", bounds=True)} for x in shapes.values()]
                if coarse is not None:
                    xyz, n = vertices["POSITION"], vertices["NORMAL"]
                    transport = rocket_faces.skin_normals(xyz, triangles, n, vertices["COLOR_0"][:,2] > .5)
                    for target, delta in zip(prim["targets"], shapes.values()):
                        target["NORMAL"] = self.put((transport(xyz+delta)-n)[indices], "VEC3")
                mesh["extras"] = {"targetNames": list(shapes)}
                mesh["weights"] = [0.] * len(shapes)
            self.nodes[1]["children"].append(len(self.nodes))
            self.nodes.append({"name": name, "mesh": len(self.d["meshes"]), "skin": 0})
            self.d["meshes"].append(mesh)

    def cloth(self, name, bone, points, faces, rgb, uv=None):
        points, faces = np.array(points), np.array(faces, dtype=int)
        normals = np.zeros_like(points)
        a, b, c = points[faces].transpose(1, 0, 2)
        cross = np.cross(b-a, c-a)
        for corner in faces.T:
            np.add.at(normals, corner, cross)
        weights = np.zeros((len(points), 4))
        weights[:, 0] = 1
        joints = weights*(self.bones[bone]-2)
        if name in ("Braid", "HoodBraid"):
            # The crown follows head turns, the braid rests on the jacket.
            neck = smooth((points[:,1]-1.425)/.125)
            crown = smooth((points[:,1]-1.50)/.103)
            weights[:,:3] = np.column_stack((crown,neck*(1-crown),(1-neck)*(1-crown)))
            joints[:,1] = self.bones["Bip01 Neck"]-2
            joints[:,2] = self.bones["Bip01 Spine2"]-2
            joints[weights==0] = 0
        chart = {"POSITION": points, "NORMAL": unit(normals), "COLOR_0": np.clip(rgb, 0, 1),
                 "JOINTS_0": joints, "WEIGHTS_0": weights}
        if uv is not None:
            chart["TEXCOORD_0"] = uv
        elif name == "Silver" and self.prefix == "Alsu":
            # Godot generates tangents for the four animated drops.
            # Project the two faces obliquely to include the wire sides.
            x, y, z = (points-[0.,1.56,-.037]).T
            chart["TEXCOORD_0"] = np.column_stack((5*x+.93*z, 20*y+3.8*z))+.5
        if name == "Wisps":
            import rocket_braid
            chart["TEXCOORD_1"], coverage = rocket_braid.hairline(points)
            chart["COLOR_0"] = np.column_stack((chart["COLOR_0"], coverage))
        self.mesh(name, chart, faces, self.material(name+"Fabric"))

    def motions(self, clips):
        for name, (length, tracks) in clips.items():
            animation = {"name": self.prefix + "_" + name, "channels": [], "samplers": []}
            times = {}
            for (bone, prop), data in tracks.items():
                # Keep the contact samples of gait. Slow, captured upper-body
                # movements need fewer keys. Retain the seam on every channel.
                step = 1 if name=="Walk" else 2
                ix = np.unique(np.r_[np.arange(0, len(data), step), len(data)-1])
                values = data[ix]
                if prop=="rotation":
                    parent_axis, axis = self.axes[bone]
                    values = (parent_axis*Rotation.from_quat(values)*axis).as_quat()
                else:
                    values = self.axes[bone][0].apply(values)
                if np.max(np.abs(values-values[0])) < 1e-5:
                    values, ix = values[[0, -1]], ix[[0, -1]]
                if len(ix) not in times:
                    times[len(ix)] = self.put(ix*length/(len(data)-1), "SCALAR", bounds=True)
                animation["channels"].append({"target": {"node": self.bones[bone], "path": prop},
                                              "sampler": len(animation["samplers"])})
                animation["samplers"].append({"input": times[len(ix)], "output": self.put(values, "VEC"+str(values.shape[1]))})
            self.d["animations"].append(animation)

    def save(self, path):
        self.d["buffers"] = [{"byteLength": len(self.bin)}]
        js = json.dumps(self.d, separators=(",", ":"), allow_nan=False).encode()
        js += b" " * (-len(js) % 4)
        path.write_bytes(struct.pack("<4sIII4s", b"glTF", 2, len(js)+len(self.bin)+28, len(js), b"JSON")
                         + js + struct.pack("<I4s", len(self.bin), b"BIN\0") + self.bin)


def world(x):
    return x[:, [0, 2, 1]].astype(float) * [1., 1., -1.]


def smooth(t):
    t = np.clip(t, 0, 1)
    return t*t*(3-2*t)


def fit_ear(points, groups):
    """F07 in metres. Cup the helix and roll the underside around the stud."""
    x,y,z = (points*1000.).T
    r = np.abs(x)
    # All fields use the same bind coordinates on both sides of UV cuts.
    ear = (groups==0)*smooth((r-56)/15)*smooth((-z-14)/15)*smooth((z+82)/17)
    # Open the upper ear gently, rounding back at the tip. Keep the
    # attachment beneath the hair, and the tragus next to the cheek.
    helix = ear*smooth((r-65)/13)*smooth((y-1575)/26)*smooth((1643-y)/23)
    crest = np.exp(-((y-1611)/12)**2)
    points[:,0] += .001*np.sign(x)*helix*(1.05+1.83*crest)
    points[:,1] += .001*helix*(4.2+1.2*crest)
    points[:,2] += .0016*helix*crest
    # The silver loop passes through the lower lobe. Roll the attached
    # underside up and slightly in, fading out before the piercing.
    lower = ((groups==0)*smooth((r-44)/17)*smooth((-z-10)/18)
             *smooth((z+65)/21)*smooth((y-1538)/20))
    lift = lower*smooth((1571-y)/12)
    points[:,1] += .001*lift*(4.4+.9*smooth((73-r)/9))


def features(role, points, shapes, groups=None):
    """Adjust the soft tissues in rest space, with the same fit on lash cards."""
    x, y, z = points.T.copy()
    if role=="Kid3":
        points[:,0] *= 1-.035*smooth((y-1.205)/.048)
        points[:,1] += .004*smooth((y-1.290)/.095)
    if role.startswith("Kid"):
        # Keep the neck seam and lip contact, round the cranium and cheeks.
        amount = {"Kid1": 1., "Kid2": .78, "Kid3": .42}[role]
        mask = smooth((y-1.208)/.05)
        points[:, 0] *= 1 + .055*amount*mask
        points[:, 1] += amount*(.008*np.exp(-((y-1.234)/.056)**2)*mask + .008*smooth((y-1.343)/.085))
        cheek = np.exp(-((abs(x)-.042)/.028)**2 - ((y-1.289)/.032)**2)
        points[:, 2] += .005*amount*cheek*smooth(z/.052)
        if shapes:
            points += .11*shapes["Smile"]+.095*shapes["Squint"]
    if role.startswith("Alsu"):
        # F07's cheeks, chin, lips and nasal tip share the same neutral
        # deformation in both outfits. Keep the rear seam and lobes fixed.
        front = smooth((z+.021)/.061)
        # At 62 mm between pupils, the reference places the nostrils
        # 46 mm below them, the lip seam 71 mm, chin 110 mm.
        # Move the oral cavity with the lower face, retaining lip contact.
        lower = smooth((1.576-y)/.036)*smooth((y-1.468)/.049)
        points[:,1] -= (.0062*lower + .003*np.exp(-((y-1.549)/.019)**2))*smooth((z+.038)/.066)
        jaw = np.exp(-((y-1.536)/.026)**2)
        points[:,0] *= 1-.043*jaw*smooth((z+.05)/.048)
        chin = np.exp(-((y-1.512)/.015)**2)*smooth((z+.012)/.035)
        points[:,1] += .0028*chin*np.exp(-((abs(x)-.027)/.014)**2)
        points[:,2] -= .0017*chin*np.exp(-(x/.022)**2)
        cheek = front*np.exp(-((y-1.581)/.027)**2-((abs(x)-.038)/.024)**2)
        points[:,2] += .0031*cheek
        points[:,0] += .0013*np.sign(x)*cheek
        malar = np.exp(-((abs(x)-.052)/.018)**2-((y-1.586)/.024)**2)*smooth((z+.021)/.041)
        points[:,0] += .002*np.sign(x)*malar
        points[:,2] += .002*malar
        # Taper the bridge into a shorter, rounded tip.
        nose = front*np.exp(-(x/.019)**2-((y-1.577)/.021)**2)
        points[:,0] *= 1-.064*nose
        points[:,2] -= .0033*nose*smooth((z-.050)/.026)
        points[:,1] -= .0012*nose
        lip_area = front*np.exp(-((y-1.549)/.013)**2)
        points[:,0] *= 1+.061*lip_area*np.exp(-(x/.036)**4)
        points[:,1] += .00075*lip_area*np.exp(-((abs(x)-.024)/.014)**2)
        points[:,2] += front*np.exp(-(x/.026)**2)*(
            .0025*np.exp(-((y-1.52)/.014)**2)+.0012*np.exp(-((y-1.535)/.008)**2))
        if groups is not None:
            fit_ear(points, groups)
            # Register the opening of the lids around the fixed cornea.
            # Carry both rims and the lash anchors equally during blinks.
            orbit = ((groups==0)*smooth((z-.018)/.018)*smooth((abs(x)-.006)/.013)
                     *smooth((.061-abs(x))/.014)*smooth((y-1.591)/.014)
                     *smooth((1.631-y)/.013))
            points[:,1] -= orbit*(.0015+.0011*np.exp(-((abs(x)-.018)/.009)**2))
            # The inferior rim just touches the iris. Carry the upper lid
            # with it at closure so the blink cannot open a new slit.
            rim = .00047*orbit*np.exp(-((abs(x)-.031)/.011)**2)
            lower_lid = smooth((1.612-y)/.004)
            points[:,1] += rim*lower_lid
            shapes["Blink"][:,1] += rim*(1.-lower_lid)
        # Relax the glabella instead of frowning in repose.
        points[:,2] -= .002*front*np.exp(-((y-1.634)/.016)**2-(x/.027)**2)
        if shapes:
            # Use a little of the captured upper lid descent at rest.
            # Leave full closure and contact with the lower rim unchanged.
            points += .038*shapes["Blink"]
            shapes["Blink"] *= .962
            points += .027*shapes["Squint"]
            # The captured smile moves the lip loops very well but hardly
            # carries the cheek. Link the cheek pad and lower lid to it.
            pad = front*np.exp(-((abs(x)-.033)/.021)**2-((y-1.583)/.020)**2)
            shapes["Smile"][:,1] += .005*pad
            shapes["Smile"][:,2] += .003*pad
            shapes["Smile"][:,1] += .0018*lip_area*np.exp(-((abs(x)-.024)/.014)**2)
            # The captured U retains the wide resting lip line. Draw
            # corners in and outwards from the teeth, leave the hinge free.
            purse = front*np.exp(-((y-1.549)/.014)**2-(x/.036)**4)
            if groups is not None:
                # The mucosa follows the lips, teeth remain rigid.
                purse *= np.isin(groups,(0,3,10))
            shapes["Round"][:,0] -= .0064*np.tanh(64*x)*purse
            shapes["Round"][:,2] += .005*purse
            shapes["Round"][:,1] += purse*(.0028*np.tanh((y-1.549)*380)
                                            - .0025*np.exp(-((abs(x)-.025)/.014)**2))
            # F07's left cheek already follows the jaw more than the right.
            shapes["Open"][:,1] -= pad*(.0021-.00155*(x<0)*smooth((y-1.566)/.014))
            shapes["Open"][:,1] -= .004*lip_area*np.exp(-((abs(x)-.025)/.013)**2)
            shapes["Open"][:,2] -= .0015*pad
            # Close the two opposing inner lip loops a fraction of a
            # millimetre in rest. Speech still separates them normally.
            lip = smooth((z-.034)/.016)*np.exp(-((y-1.549)/.0038)**2-(x/.023)**4)
            lower = smooth((-shapes["Open"][:,1]-.005)/.008)
            points[:,1] += lip*(.00125*lower-.00046)
            points[:,2] += .0013*front*np.exp(-((y-1.546)/.006)**2-(x/.018)**2)
    if role == "TimurHazrat":
        cheek = np.exp(-((y-1.636)/.046)**2)*smooth((z+.014)/.091)
        points[:,0] *= 1+.115*cheek
        cap = smooth((y-1.715)/.095)
        points[:,1] -= .012*cap
        points[:,0] *= 1-.045*cap
        points[:,2] += cheek*(.006*np.exp(-((abs(x)-.038)/.027)**2)-.005*np.exp(-(x/.017)**2))
        if shapes:
            points += .105*shapes["Smile"]+.22*shapes["Squint"]
    if role == "Gulsina":
        weight = smooth((y-1.441)/.050)
        points[:, 0] *= 1+.065*weight*np.exp(-((y-1.54)/.060)**2)
        points[:, 1] -= .004*weight*np.exp(-((y-1.550)/.042)**2)*smooth((abs(x)-.018)/.024)
        if shapes:
            points += .12*shapes["Smile"]+.13*shapes["Squint"]


def panels(xyz, tri):
    # Connected charts separate cuffs, exposed skin and hems. Colouring by
    # height alone spills dye from a long coat onto the trousers underneath.
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    edges = np.vstack((tri[:, :2], tri[:, 1:]))
    graph = coo_matrix((np.ones(len(edges)), edges.T), shape=(len(xyz), len(xyz)))
    return connected_components(graph, directed=False)[1]


def tint(role, xyz, tri):
    x, y, z = xyz.T
    arm = abs(x)
    color = np.ones_like(xyz)
    def dye(mask, rgb):
        color[:] *= 1+np.asarray(mask)[:, None]*(np.array(rgb)-1)
    # In the bind pose arms are spread. Stop at the cuffs and shirt opening.
    if role.startswith("Kid"):
        group = panels(xyz, tri)
        jumper = np.isin(group, [0,1,2,3])
        dye(jumper, {"Kid1": (.76,.74,.36), "Kid2": (.48,.60,.29), "Kid3": (.40,.47,.74)}[role])
        if role=="Kid3":
            dye(np.isin(group,[5,6,7,8]), (.45,.53,.57))

    elif role=="TimurHazrat":
        group = panels(xyz, tri)
        dye(np.isin(group,[0,5,6,7,8]), (.024,.093,.069))
        dye(np.isin(group,[17,18]), (.088,.104,.11))
        dye(group>=19, (.33,.29,.26))
    elif role in ("Alsu","Gulsina","Naila","Mansur","PhoneGuy","Resident","Tamara"):
        dyes = {"Alsu": (.88,.45,.58), "Mansur": (.70,.69,.59), "Gulsina": (.61,.32,.38),
                "Naila": (.57,.80,.85), "PhoneGuy": (.62,.72,.74), "Resident": (.65,.64,.50), "Tamara": (.92,.72,.65)}
        dye(smooth((y-.754)/.11)*smooth((.574-arm)/.064)*smooth((1.51-y)/.095), dyes[role])
    return color


def build(path, output, role):
    prefix, suit, portrait = CAST[role]
    body = Source(path/"source", suit)
    head = body if suit==portrait else Source(path/"source", portrait)
    actor = Actor(prefix, body, path/"maps")
    heads = []
    for part in ("body", "head", "opacity"):
        src = body if part=="body" else head
        # Under the wrapped cap use the cropped hair on the head texture.
        # The source actor also has a separate long, swept-back hairstyle.
        if part=="opacity" and (role=="TimurHazrat" or role.startswith("Alsu")):
            continue
        if part not in src.parts:
            continue
        name, prim = src.parts[part]
        material = actor.material(name)
        data = {k: src.read(i) for k,i in prim["attributes"].items() if k not in ("TANGENT","COLOR_0")}
        xyz = data["POSITION"] = world(data["POSITION"])
        data["NORMAL"] = unit(world(data["NORMAL"]))
        weights = data["WEIGHTS_0"].astype(float)
        data["WEIGHTS_0"] = weights / weights.sum(1,keepdims=True)
        remap = np.array([actor.bones[n]-2 for n in src.joints])
        data["JOINTS_0"] = np.where(weights>0, remap[data["JOINTS_0"]], 0)
        tri = src.read(prim["indices"]).reshape(-1,3)
        if part == "body":
            if role=="Mansur":
                # Keep the hand targets, trouser seat and neck seam fixed.
                x,y,z = xyz.T.copy()
                amount = smooth((y-.79)/.32)*smooth((1.62-y)/.27)*smooth((.59-abs(x))/.28)
                xyz[:,0] += .034*np.tanh(7*x)*amount
                xyz[:,2] += (.14*z+.009)*amount
            if role.startswith("Alsu"):
                import rocket_alsu_fit
                rocket_alsu_fit.fit(role, xyz, tri, data)
            body_points = xyz
            data["COLOR_0"] = tint(role, xyz, tri)
            if role.startswith("Alsu"):
                import rocket_alsu_style
                tri = rocket_alsu_style.dress(role, actor, data, tri, xyz)
                if role == "Alsu":
                    # The F07 neckline is split between the portrait and
                    # jacket materials. Match the exposed chest to the neck
                    # tint in portrait.gdshader without dyeing the lapels.
                    dye = data["COLOR_0"]
                    chest = ((abs(xyz[:,0]) < .096) & (xyz[:,1] > 1.26)
                             & (xyz[:,2] > -.04) & (dye[:,1] > .99))
                    dye[chest] *= ALSU_NECK_TINT
            if role == "Gulsina":
                import rocket_skirt
                tri = rocket_skirt.dress(actor, data, tri, xyz)
            body_data = data
            # Derive two fully weighted boot surfaces for the terrain sampler.
            # The imam's sock has to preserve the last 15 mm below the cuff.
            if role == "TimurHazrat":
                import rocket_chapan
                tri = rocket_chapan.dress(actor, data, tri, xyz)
                y = xyz[:,1]
                y += .012 * np.exp(-((y-.126)/.044)**2)
            sole = data["POSITION"][tri,1].max(axis=1)<.153
            left = data["POSITION"][tri,0].mean(axis=1)>0
            actor.mesh("BootLeft", data, tri[sole & left], material)
            actor.mesh("BootRight", data, tri[sole & ~left], material)
            actor.mesh("Body", data, tri[~sole], material)
            continue
        shapes = {}
        expressions = ALSU_EXPRESSIONS if role.startswith("Alsu") else EXPRESSIONS
        for expression, indices in expressions.items():
            shapes[expression] = sum(world(src.read(prim["targets"][i]["POSITION"])) for i in indices)
        if role.startswith("Alsu") and part == "head":
            # Couple the central and outer brow actions, letting the
            # conversational arch lead on her left, without pulling the lids.
            for index, gain in ((18,.86),(19,.38)):
                shapes["Concern"] += gain*world(src.read(prim["targets"][index]["POSITION"]))
        if part=="head":
            groups = panels(xyz, tri)
            rocket_faces.register(role, xyz, groups, data)
            if role.startswith("Alsu"):
                tri = tri[~np.isin(groups[tri[:,0]], [1,2])]  # replace the ponytail
                transport = rocket_faces.skin_normals(xyz, tri, data["NORMAL"], groups == 0)
        features(role, xyz, shapes, groups if part=="head" else None)
        heads.append(xyz)
        coarse = None
        if role.startswith("Alsu") and part == "head":
            # Keep facial tissue motion off the eyeballs. Match the angular
            # excursions of the two F07 globes for a conjugate gaze.
            globes = data["COLOR_0"][:,1] > .5
            for name, delta in shapes.items():
                if not name.startswith("Look"):
                    delta[globes] = 0.
            for name, left, right in (("LookRight",.84,1.12),("LookUp",1.026,.976),("LookDown",.94,1.06)):
                shapes[name][globes] *= np.where(xyz[globes,0:1]<0,left,right)
            data["NORMAL"] = transport(xyz)
            # Round carries the inner corners with the lip seam. The
            # tongue rests behind the teeth, with a slight domed centre.
            tongue = np.isin(groups, (7,8,11))
            xyz[tongue,1] += .0018*np.exp(-(xyz[tongue,0]/.011)**2)
            xyz[tongue,2] -= .0021*np.exp(-(xyz[tongue,0]/.013)**2)
            # Round the inner cheek contact at the back teeth.
            inner = np.isin(groups, (3,5,7,8,10,11))
            data["COLOR_0"][inner,2] = .25
            data["NORMAL"][inner] = unit(data["NORMAL"][inner]+[0,.12,.65])
            import rocket_alsu_choker
            rocket_alsu_choker.make(actor, data, tri, xyz)
            if role == "AlsuSummer":
                rocket_alsu_choker.nape(actor, data, tri, xyz, body_data)
            import rocket_alsu_lashes
            rocket_alsu_lashes.make(actor, data, tri, shapes, xyz, groups)
            coarse = tri
            tri = rocket_faces.refine_chin(data, tri, shapes, groups)
        actor.mesh("FaceEyes" if part=="head" else "Hair", data, tri, material,
                   shapes if part=="head" or np.max(np.abs(shapes["Blink"]))>.0001 else None,
                   coarse=coarse)

    if role=="Mansur":
        for name, pos, tri, rgb in rocket_beard.pieces(heads[0]):
            actor.cloth(name, "Bip01 Head", pos, tri, rgb)
    if role.startswith("Alsu"):
        import rocket_braid
        import rocket_alsu_comb
        clasp, *gold = rocket_alsu_comb.piece(heads[0])
        rocket_braid.fit_crown(gold[0])
        actor.cloth(clasp, "Bip01 Head", *gold)
        jewelry, *silver = rocket_silver.pieces()
        # Oxidised silver behind the lit rim and stone.
        silver[2] *= [.43, .445, .49]
        actor.cloth(jewelry, "Bip01 Head", *silver)
        for name, *ribbons in rocket_braid.pieces(heads[0], collar=False, with_uv=True):
            actor.cloth(name, "Bip01 Head", *ribbons)
            if role == "AlsuSummer" and name == "Braid":
                import rocket_alsu_hood
                braid = rocket_alsu_hood.braid(ribbons[0].copy())
                actor.cloth("HoodBraid", "Bip01 Head", braid, *ribbons[1:])
    for name, pos, tri, rgb in rocket_headwear.pieces(role, np.vstack(heads)):
        actor.cloth("Hat" if name=="Turban" else name, "Bip01 Head", pos, tri, rgb)
    if role.startswith("Kid"):
        import rocket_school
        for item in rocket_school.pieces(role, np.vstack([body_points]+heads)):
            if item[0]=="Knit" and role=="Kid3":
                item[2][:,1] += .008
            actor.cloth(*item)
    motions = rocket_motion.adapt(prefix if role=="AlsuSummer" else role, dict(body.clips()))
    if role.startswith("Alsu"):
        # The captured eye rotations would add a second gaze on top of
        # VillageExpression. Keep the two seasonal outfits on a single aim.
        for clip, (_, tracks) in motions.items():
            tracks.pop(("Bip01 MJaw", "rotation"), None)
            for side in ("L", "R"):
                for part in ("Eye", "Upperlip", "MouthBottom", "MouthCorner"):
                    tracks.pop(("Bip01 " + side + part, "rotation"), None)
            if clip == "Idle":
                rocket_motion._turn(tracks, "Head", 0, -7)
                rocket_motion._turn(tracks, "Head", 2, -3)
            if clip == "Talk":
                rocket_motion._turn(tracks, "Head", 1, -4.5)
        import rocket_alsu_motion
        rocket_alsu_motion.refine(motions)
    actor.motions(motions)
    if role == "Gulsina":
        rocket_skirt.sweep(actor)
    actor.save(output/(role+".glb"))
    print(role, len(actor.bin), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("work", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("roles", nargs="*")
    args = parser.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    for role in args.roles or CAST:
        build(args.work, args.output, role)
