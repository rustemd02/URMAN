"""Assemble the driveable and district Nivas for URMAN in Blender 4.5.

  blender -b -P tools/blender/generate_niva.py -- --root <repo> --source <original.glb>

Download the unmodified GLB from SOURCE_URL below. The digest pins the source
and its neutral panel coordinates. The exterior, wheels and engine are adapted
from marcteuber's Lada Niva 1600, CC BY 4.0 (see CREDIT and game/content/credits.ru.txt).
The controls, winter rack and cabin are original URMAN geometry. The game adds
the fitted interior, wipers, gauges, licence lettering and wheel instances.
Godot coordinates are in metres, +Y up, -Z forward.
"""

from __future__ import annotations

import argparse
import math
import hashlib
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

CHROME = "c9cdc6"
RUBBER = "1f2320"
PLASTIC = "2a2e2b"


def G(x: float, y: float, z: float) -> Vector:
    """Godot (x, y up, -z forward) to Blender (x, y forward=-z_g, z up)."""
    return Vector((x, -z, y))


_materials: dict[str, bpy.types.Material] = {}


def material(color: str, surface: str) -> bpy.types.Material:
    name = f"{color}__{surface}"
    if name not in _materials:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        rgb = tuple(int(color[i:i + 2], 16) / 255.0 for i in (0, 2, 4))
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.35 if surface in ("chrome", "glass", "gold") else 0.3 if surface == "paint" else 0.7
        if surface == "paint":
            bsdf.inputs["Metallic"].default_value = 0.55
        if surface == "glass":
            bsdf.inputs["Alpha"].default_value = 0.3
        _materials[name] = mat
    return _materials[name]


def new_object(name: str, mesh: bpy.types.Mesh, parent: bpy.types.Object | None) -> bpy.types.Object:
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def assign(obj: bpy.types.Object, mat: bpy.types.Material) -> None:
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def apply_modifiers(obj: bpy.types.Object) -> None:
    bpy.context.view_layer.objects.active = obj
    for other in bpy.context.selected_objects:
        other.select_set(False)
    obj.select_set(True)
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def bevel(obj: bpy.types.Object, width: float, segments: int = 2, angle: float = 40.0) -> None:
    mod = obj.modifiers.new("Bevel", "BEVEL")
    mod.width = width
    mod.segments = segments
    mod.limit_method = "ANGLE"
    mod.angle_limit = math.radians(angle)
    mod.harden_normals = False


def box(name, size, center, color, surface, parent, bevel_width=0.0, segments=2, rotation=(0, 0, 0)):
    """Axis-aligned Godot box (size and center in Godot space)."""
    sx, sy, sz = size
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * sx, v.co.y * sz, v.co.z * sy))  # Blender X/Y/Z extents = Godot x/z/y
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = new_object(name, mesh, parent)
    obj.location = G(*center)
    # Godot X = Blender X, Godot Y = Blender Z, Godot Z = Blender -Y.
    obj.rotation_euler = (math.radians(rotation[0]), -math.radians(rotation[2]), math.radians(rotation[1]))
    assign(obj, material(color, surface))
    if bevel_width > 0:
        bevel(obj, bevel_width, segments, angle=30.0)
        apply_modifiers(obj)
    return obj


def beam(name, a, b, thickness, color, surface, parent, depth=None):
    """Rectangular bar between two Godot points."""
    pa, pb = G(*a), G(*b)
    axis = pb - pa
    length = axis.length
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * thickness, v.co.y * (depth or thickness), v.co.z * length))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = new_object(name, mesh, parent)
    obj.location = (pa + pb) * 0.5
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(axis.normalized())
    assign(obj, material(color, surface))
    bevel(obj, min(thickness, depth or thickness) * 0.3, 2)
    apply_modifiers(obj)
    return obj


def cylinder_x(name, radius, width, center, color, surface, parent, segments=28, bevel_width=0.0):
    """Cylinder whose axis runs along Godot X (wheels, knobs seen from the side)."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=radius, radius2=radius, depth=width)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=_rot_y90())
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = new_object(name, mesh, parent)
    obj.location = G(*center)
    assign(obj, material(color, surface))
    if bevel_width > 0:
        bevel(obj, bevel_width, 3, angle=30.0)
        apply_modifiers(obj)
    return obj


def cylinder_z(name, radius, depth, center, color, surface, parent, segments=24, bevel_width=0.0):
    """Cylinder whose axis runs along Godot Z (lamps, knobs facing the driver)."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=_rot_x90())
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = new_object(name, mesh, parent)
    obj.location = G(*center)
    assign(obj, material(color, surface))
    if bevel_width > 0:
        bevel(obj, bevel_width, 2, angle=30.0)
        apply_modifiers(obj)
    return obj


def _rot_y90():
    from mathutils import Matrix
    return Matrix.Rotation(math.radians(90), 3, "Y")


def _rot_x90():
    from mathutils import Matrix
    return Matrix.Rotation(math.radians(90), 3, "X")


def bar_snow(parent, z, index):
    """Wind leaves tapering drifts on the rack slats, with open air between."""
    vertices, faces = [], []
    for i in range(25):
        t = i / 24
        x = -.57 + .05 * math.cos(index * 3) + t * (1.07 + .05 * math.sin(index))
        wave = math.sin(13*t + index) + .52 * math.cos(31*t - index*3)
        taper = (.38 + .62 * math.sin(math.pi*t)**.5)
        height = (.014 + .005*wave) * taper
        half_width = (.021 + .003*wave) * taper
        for j in range(8):
            a = math.tau*j/8
            vertices.append(G(x, 1.741 + height * math.sin(a), z + half_width * math.cos(a)))
            if i:
                v, w = i * 8 + j, i * 8 + (j + 1) % 8
                faces.append((v-8, v, w, w-8))
    faces.extend((tuple(range(8)), tuple(reversed(range(192, 200)))))
    mesh = bpy.data.meshes.new("SnowOnRack")
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    assign(new_object("SnowOnRack", mesh, parent), material("eef2f6", "snow"))


def tube(name, points, radius, color, surface, parent, resolution=3):
    """A round tube along Godot points (rack rails, cables, lacing)."""
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions = "3D"
    curve.bevel_depth = radius
    curve.bevel_resolution = resolution
    spline = curve.splines.new("POLY")
    spline.points.add(len(points) - 1)
    for i, p in enumerate(points):
        g = G(*p)
        spline.points[i].co = (g.x, g.y, g.z, 1)
    curve.use_fill_caps = True
    obj = bpy.data.objects.new(name, curve)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = parent
    curve.materials.append(material(color, surface))
    bpy.context.view_layer.objects.active = obj
    for other in bpy.context.selected_objects:
        other.select_set(False)
    obj.select_set(True)
    bpy.ops.object.convert(target="MESH")
    return bpy.context.view_layer.objects.active


# The source is a posed Sketchfab still. The neutral coordinates of its
# articulated panels are in the same centimetre frame as the main shell.
SOURCE_URL = "https://huggingface.co/datasets/allenai/objaverse/resolve/main/glbs/000-057/f6f344ba44464afcaecd6e73ac59f50b.glb"
SOURCE_HASH = "cccd87352a0d6fbbbb6d3258d2fa46b9c03a91f870bed120e0731048409fa4f9"
CREDIT = ("Lada Niva 1600 - ВАЗ-2121 «Нива» by marcteuber, CC BY 4.0, "
          "https://sketchfab.com/3d-models/lada-niva-1600-2121-f6f344ba44464afcaecd6e73ac59f50b "
          "via Objaverse / AI2. URMAN: fitted, repainted, reduced, rerigged and dressed.")


def refinish_enamel(mat):
    """Bake a neutral, weathered enamel for the two in-engine paint tints.

    Keep the source UV islands, chipped edges, oil and streaks. Reduce the
    oxidation on the panel faces; the original depicts a yellow wreck.
    """
    import numpy as np
    images = [node.image for node in mat.node_tree.nodes if node.type == "TEX_IMAGE"]
    albedo = next(image for image in images if image.colorspace_settings.name == "sRGB")
    pixels = np.empty(len(albedo.pixels), dtype=np.float32)
    albedo.pixels.foreach_get(pixels)
    rgb = pixels.reshape(-1, 4)[:, :3]
    r, g, b = rgb.copy().T
    value = np.clip(.46 + .38 * g + .16 * r, .12, .98)
    patina = np.clip((r - g - .07) * 3.2, 0, 1)
    shade = np.clip((r + g + b) * 2.4, .10, 1)
    rgb[:] = value[:, None] * shade[:, None] * (1 - patina[:, None] * np.array([.12, .29, .38]))
    albedo.pixels.foreach_set(pixels)
    albedo.update()
    albedo.pack()
    # Restrict steel to actual chips. The unpainted trim, rubber and lenses
    # retain their own roughness, normal and base-colour maps.
    orm = next(image for image in images if image.name == "Image_10")
    orm.pixels.foreach_get(pixels)
    rgba = pixels.reshape(-1, 4)
    rgba[:, 1] = .21 + .45 * rgba[:, 1]
    rgba[:, 2] *= .58
    orm.pixels.foreach_set(pixels)
    orm.update()
    orm.pack()


def fit_shell(p):
    # Axles land at -1.18 / +1.10. Retain the passenger headroom and the
    # steering-wheel datum, without enlarging the physical tyres.
    x, y, z = p
    lift = min(1, max(0, (z - 40) / 120)) * .095
    return G(-x * .00949, (z + .9) * .00911 + lift, y * (2.28 / 248.263) + .0703)


def fit_wheel(obj):
    # Retain one outward-facing wheel. The left pair is turned 180° at
    # assembly, inside the steering and spin pivots.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.x < 0], context="VERTS")
    for v in bm.verts:
        x, y, z = v.co
        x = max(-.09485, min(.09485, (x - .779) * .92))
        y = (y - 1.18) * .990
        z = (z - .3535) * .963
        # The convex contact shoulder narrows beyond 66.5 mm. Keep even
        # the outermost winter tread inside the envelope at every spin angle.
        limit = .345 - .0416 * max(0, (abs(x) - .0665) / .0285)
        k = min(1, limit / max(.001, math.hypot(y, z)))
        v.co = (x, y * k, z * k)
    bm.to_mesh(obj.data)
    bm.free()


def import_body(source, body, hood, hatch, wheel):
    if hashlib.sha256(source.read_bytes()).hexdigest() != SOURCE_HASH:
        raise ValueError(f"Expected the marcteuber CC BY 4.0 source from {SOURCE_URL}")
    bpy.ops.import_scene.gltf(filepath=str(source))
    bpy.context.view_layer.update()
    imported = list(bpy.context.selected_objects)
    empties = [obj for obj in imported if obj.type == "EMPTY"]
    palette = {"Material.001": "NivaEnamel", "Material.002": "NivaTrim",
               "Material.003": "NivaMechanical", "lights": "NivaOptics"}
    refinish_enamel(bpy.data.materials["Material.001"])
    for name, new_name in palette.items():
        bpy.data.materials[name].name = new_name
    # Decorative wipers, the prop holding the hood open, display seats,
    # wheel and dash are superseded by the game's moving controls and cabin.
    omit = {"Cube.047", "Cube.042", "Cube.021", "Cube.043", "Cube.001", "Cube.002",
            "Cube.003", "Cube.005", "Circle.002", "tire.002", "NurbsPath.024"}
    moving_hatch = {"karosse_kofferraumklappe", "gummi_ruckscheibe", "metall_ruckscheibe",
                    "ruckscheibe", "ruckscheibe_halter.001"}
    driver_door = {"schutzbleche.001", "gummi_scheibe_seite-vorne", "scheibe_seite_vorne",
                   "scheibe_seite_vorne.003", "turgriff", "metall_scheibe_seite_vorne", "auuenspiegel.002"}
    glass = {"front_scheibe", "ruckscheibe", "scheibe_seite_hinten", "scheibe_seite_vorne",
             "scheibe_seite_vorne.002", "scheibe_seite_vorne.003"}
    for obj in imported:
        if obj.type != "MESH":
            continue
        name = obj.parent.name.replace("��", "u")
        mat = obj.data.materials[0]
        if name in omit or mat.name in {"Material.004", "Material.005", "Material.006"} or name.startswith("karosse_ruckscheibe."):
            bpy.data.objects.remove(obj, do_unlink=True)
            continue
        transform = obj.matrix_world.copy()
        group = body
        if name == "karosse_motorhaube":
            group = hood
        if name in moving_hatch:
            group = hatch
        if group != body or name in driver_door:
            transform = Matrix.Rotation(-math.pi / 2, 4, "X") @ Matrix.Scale(100, 4)
        if name in {"auuenspiegel", "auuenspiegel.003"}:
            transform = (Matrix.Rotation(math.radians(33.457), 4, "Z")
                         @ Matrix.Translation((-50.978, -36.089, 0)) @ transform)
        # Bake transform into positions and split normals, including the
        # imported FBX axis change. Applying only vertex positions corrupts
        # normal maps on the doors and rings.
        obj.parent = None
        obj.matrix_world = Matrix.Identity(4)
        obj.data.transform(transform)
        obj.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
        for v in obj.data.vertices:
            v.co = fit_shell((-v.co.x, -v.co.y, v.co.z))
        obj.data.update()
        if name in {"tire", "Circle.003"}:
            group = wheel
            fit_wheel(obj)
        if name in glass:
            assign(obj, material("83988c", "glass"))
        elif mat.name == "Material.007":
            assign(obj, bpy.data.materials["NivaTrim"])
        if name == "scheinwerfer":
            lens = mat.copy()
            lens.name = "NivaHeadlamps"
            assign(obj, lens)
        if name == "schlussleuchten":
            lens = mat.copy()
            lens.name = "NivaTailLamps"
            assign(obj, lens)
        obj.parent = group
        # The shiny gutter alone is 112,640 triangles in the gallery mesh.
        # Reduce only over-tessellated strips and the smooth shell surfaces.
        if len(obj.data.polygons) > 5000:
            mod = obj.modifiers.new("Road detail", "DECIMATE")
            mod.ratio = .055 if name.startswith("design_metall") else .33
            apply_modifiers(obj)
    for obj in empties:
        bpy.data.objects.remove(obj, do_unlink=True)


def body_details(body, hatch, wheel, rack):
    # A ribbed boot mat at the old 2121's high loading lip. Leave a clear
    # patch between the two wheel housings for the interactive keepsake.
    box("BootFloor", (1.161, .12, .36), (0, .853, 1.651), "262826", "plastic", body, .028, 3)
    box("BootMat", (1.121, .018, .365), (0, .921, 1.658), "1f2320", "rubber", body, .005)
    for i in range(-16, 17):
        box("MatFlute", (.009, .004, .35), (i * .034, .931, 1.66), "141614", "rubber", body)
    for side in (-1, 1):
        box("BootLiner", (.075, .18, .32), (.538*side, .93, 1.624), "302f2b", "vinyl", body, .033, 3)
    box("HatchPull", (.21, .033, .045), (0, 1.003, 1.883), "262826", "plastic", hatch, .012)
    cylinder_z("Lock", .012, .012, (0, 1.004, 1.908), "a0a39b", "chrome", hatch, 16)
    box("Floor", (1.48, .035, 2.14), (0, .48, .402), "141614", "rubber", body)
    box("Firewall", (1.44, .57, .025), (0, .781, -.721), "262826", "plastic", body)
    for label, y, z in (("Front", .537, -1.889), ("Back", .707, 1.917)):
        box(label+"Bezel", (.538, .126, .022), (0, y, z), "141614", "rubber", body, .009)
        dz = -.013 if z < 0 else .013
        box(label+"Plate", (.520, .112, .007), (0, y, z+dz), "e6e5db", "enamel", body, .003)
        for side in (-1, 1):
            cylinder_z("PlateBolt", .004, .006, (side * .243, y, z+dz*1.35), "5b5f57", "metal", body, 8)
    # Small enamel inset and raised brightwork inside the original grille bezel.
    box("GrilleInset", (.044, .056, .005), (0, .779, -1.755), "70211d", "enamel", body, .002)
    tube("GrilleTrim", [(-.015,.775,-1.759),(-.009,.768,-1.759),(.009,.768,-1.759),
                        (.015,.775,-1.759),(0,.775,-1.759),(0,.799,-1.759),
                        (-.012,.781,-1.759),(0,.781,-1.759)], .0018, CHROME,"chrome",body,1)
    # Actual steel rim fasteners and winter tread. The top of each chevron
    # remains inside VehicleWheelGeometry's swept volume.
    for i in range(5):
        a = i * math.tau / 5
        cylinder_x("HexNut", .010, .017, (.077, .081*math.cos(a), .081*math.sin(a)), "8f948c", "metal", wheel, 6, .001)
    for i in range(52):
        a = i * math.tau / 52
        for sign in (-1, 1):
            block = box("Tread", (.060, .009, .019), (0, 0, 0), "1f2320", "rubber", wheel)
            block.matrix_world = Matrix.Rotation(a, 4, "X") @ Matrix.Translation(G(.033*sign, .341, 0)) @ Matrix.Rotation(sign*.40, 4, "Z")
    # Low, galvanised winter rack fixed to the gutter, exclusive to Babay.
    for side in (-1, 1):
        for z, h in ((.035, 1.643), (1.126, 1.625)):
            beam("Clamp", (side*.678, h-.024, z), (side*.587, 1.738, z), .026, "5b5f57", "metal", rack, .041)
            box("Gutter", (.041, .035, .08), (side*.68, h-.026, z), "1f2320", "rubber", rack, .006)
        tube("Rail", [(side*.60,1.738,-.122),(side*.60,1.738,1.293)], .011, "8f948c","metal",rack,1)
        tube("Rim", [(side*.60,1.74,-.115),(side*.60,1.78,-.08),(side*.60,1.78,1.25),(side*.60,1.74,1.28)],
             .008,"8f948c","metal",rack,1)
        for z in (.24,.90):
            beam("Support",(side*.6,1.738,z),(side*.6,1.78,z),.012,"5b5f57","metal",rack)
    for i in range(7):
        z = -.097 + i * .226
        box("Crossbar", (1.22,.013,.043), (0,1.735,z),"5b5f57","metal",rack,.004)
        bar_snow(rack, z, i)
    # A length of rope tied to the back crossbar, with the loose end tucked.
    for i in range(5):
        tube("Rope", [(.25 + .009*i, 1.735+.013*math.sin(a), 1.26+.024*math.cos(a))
                      for a in [j * math.tau / 14 for j in range(15)]], .0045, "5a5046", "cloth", rack, 1)


def set_origin(obj, xyz):
    # Keep pivot-space transforms rigid so the runtime only rotates local X.
    origin = G(*xyz)
    obj.data.transform(Matrix.Translation(-origin) @ obj.matrix_world)
    obj.matrix_world = Matrix.Translation(origin)


def build_radio(root):
    # 1-DIN cassette radio on the centre dash at the existing label position
    # (.10, 1.008, -.367). Its face points at the driver (+Z).
    cx, cy, face = .10, .997, -.370
    box("NivaRadio_Chassis", (.182, .054, .03), (cx, cy, face - .016), "121412", "rubber", root, .004)
    box("NivaRadio_Trim", (.186, .058, .004), (cx, cy, face - .001), "8a8f88", "chrome", root, .002)
    box("NivaRadio_Face", (.178, .050, .006), (cx, cy, face + .001), "1b1e1c", "rubber", root, .003)
    box("NivaRadio_LcdWindow", (.072, .019, .003), (cx, 1.008, face + .0045), "1d2b1f", "lcd", root)
    box("NivaRadio_TapeDoor", (.078, .011, .003), (cx, .9815, face + .0045), "2c302d", "rubber", root, .001)
    box("NivaRadio_TapeSlot", (.066, .002, .002), (cx, .9815, face + .0062), "0b0c0b", "rubber", root)
    box("NivaRadio_Eject", (.012, .008, .005), (cx + .048, .9815, face + .005), "9a9f97", "chrome", root, .0015)
    for side, x in (("Volume", cx - .068), ("Tuning", cx + .068)):
        cylinder_z(f"NivaRadio_{side}KnobBase", .013, .006, (x, cy, face + .004), "2a2e2b", "rubber", root, 20)
        cylinder_z(f"NivaRadio_{side}Knob", .010, .014, (x, cy, face + .011), "3a3e3a", "rubber", root, 20, .002)
        cylinder_z(f"NivaRadio_{side}Cap", .006, .002, (x, cy, face + .0185), "a5aaa2", "chrome", root, 16)
    for i in range(5):
        box(f"NivaRadio_Preset{i}", (.0105, .0065, .004), (cx - .031 + i * .0155, .9955, face + .0048),
            "3b403c", "rubber", root, .0012)
    box("NivaRadio_BandFM", (.014, .006, .004), (cx + .048, 1.013, face + .0048), "4a4f4a", "rubber", root, .0012)
    box("NivaRadio_BandAM", (.014, .006, .004), (cx + .048, 1.003, face + .0048), "4a4f4a", "rubber", root, .0012)


def fleece(name, size, center, parent, rotation=(0, 0, 0)):
    """Sheepskin: a soft slab whose surface is broken into woolly lumps."""
    obj = box(name, size, center, "9a8562", "sheepskin", parent, min(size) * .48, 3, rotation)
    sub = obj.modifiers.new("Sub", "SUBSURF")
    sub.levels = 2
    tex = bpy.data.textures.new(name + "Wool", "CLOUDS")
    tex.noise_scale = .025
    disp = obj.modifiers.new("Wool", "DISPLACE")
    disp.texture = tex
    disp.strength = .02
    apply_modifiers(obj)
    return obj


def seat(prefix, x, parent, sheepskin=False):
    """Front bucket seat: cushion, reclined back and headrest on posts, vinyl
    bolsters around a cloth centre. Author feedback 2026-09-29: the old seat sat
    too far forward and too high, pressing into a seated driver's back and
    leaving no headroom, so the whole seat moved 7 cm back and 4 cm down and the
    back reclines further."""
    dz, dy = .02, -.04
    box(f"{prefix}_Frame", (.44, .06, .46), (x, .56, .10 + dz), "1c1e1c", "metal", parent, .01)
    for rail in (-.17, .17):
        box(f"{prefix}_Rail{rail}", (.03, .03, .60), (x + rail, .515, .05 + dz), "2c2e2b", "metal", parent, .006)
    box(f"{prefix}_Cushion", (.50, .12, .50), (x, .70 + dy, .10 + dz), "302f2b", "vinyl", parent, .045, 4)
    box(f"{prefix}_Back", (.50, .58, .11), (x, 1.00 + dy * .5, .40 + dz + .03), "302f2b", "vinyl", parent, .045, 4, rotation=(-18, 0, 0))
    for post in (-.07, .07):
        beam(f"{prefix}_HeadPost{post}", (x + post, 1.26 + dy * .5, .455 + dz + .06), (x + post, 1.34 + dy * .5, .47 + dz + .07), .012, "8f938c", "chrome", parent)
    box(f"{prefix}_Headrest", (.27, .17, .085), (x, 1.41 + dy * .5, .485 + dz + .075), "302f2b", "vinyl", parent, .035, 4, rotation=(-14, 0, 0))
    box(f"{prefix}_Recliner", (.02, .06, .06), (x + (.26 if x > 0 else -.26), .78 + dy, .32 + dz), "1c1e1c", "plastic", parent, .008)
    if sheepskin:
        # Babay drives on a sheepskin cover, as village drivers do in winter: a
        # thick tan pelt that follows the cushion and stops short of the seat's
        # top and edges, so it reads as a cover and not as a white slab.
        fleece(f"{prefix}_FleeceSeat", (.44, .05, .44), (x, .775 + dy, .09 + dz), parent)
        fleece(f"{prefix}_FleeceBack", (.40, .44, .05), (x, .98 + dy * .5, .343 + dz + .045), parent, rotation=(-18, 0, 0))
    else:
        box(f"{prefix}_ClothSeat", (.30, .012, .42), (x, .763 + dy, .09 + dz), "5a5046", "cloth", parent, .004)
        box(f"{prefix}_ClothBack", (.30, .44, .012), (x, 1.01 + dy * .5, .343 + dz + .045), "5a5046", "cloth", parent, .004, rotation=(-18, 0, 0))


def rubber_mat(name, x0, x1, z0, z1, parent, y=.506):
    """Ribbed rubber floor mat with a raised rim."""
    w, d = x1 - x0, z1 - z0
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    box(name, (w, .01, d), (cx, y, cz), "191b19", "rubber", parent, .004)
    for side in (-1, 1):
        box(f"{name}_RimX{side}", (.012, .014, d), (cx + side * (w / 2 - .006), y + .009, cz), "141614", "rubber", parent, .003)
        box(f"{name}_RimZ{side}", (w, .014, .012), (cx, y + .009, cz + side * (d / 2 - .006)), "141614", "rubber", parent, .003)
    ribs = int(d / .045)
    for i in range(1, ribs):
        box(f"{name}_Rib{i}", (w - .06, .006, .012), (cx, y + .007, z0 + i * d / ribs), "222422", "rubber", parent)


def door_card(side, parent):
    x = side * .772
    box(f"NivaCab_DoorCard{side}", (.02, .50, 1.06), (x, .83, -.08), "3a3833", "vinyl", parent, .008)
    box(f"NivaCab_DoorInsert{side}", (.006, .20, .70), (x - side * .011, .86, -.12), "4b463d", "cloth", parent, .003)
    box(f"NivaCab_Armrest{side}", (.06, .05, .30), (side * .742, .92, .06), "2f2e2a", "vinyl", parent, .02, 3)
    box(f"NivaCab_Pocket{side}", (.03, .10, .60), (side * .752, .63, -.12), "2a2926", "vinyl", parent, .01)
    # Window crank and the chrome door lever in its recess.
    cylinder_x(f"NivaCab_CrankHub{side}", .018, .02, (side * .755, .86, -.34), "8f938c", "chrome", parent, 16)
    beam(f"NivaCab_CrankArm{side}", (side * .745, .86, -.34), (side * .742, .80, -.40), .012, "8f938c", "chrome", parent)
    cylinder_x(f"NivaCab_CrankKnob{side}", .013, .045, (side * .73, .80, -.40), "1d1f1d", "plastic", parent, 12, .004)
    box(f"NivaCab_LeverRecess{side}", (.008, .05, .12), (side * .760, .99, -.47), "1a1c1a", "plastic", parent, .004)
    box(f"NivaCab_Lever{side}", (.012, .014, .10), (side * .752, .99, -.47), "a2a69e", "chrome", parent, .004)
    cylinder_z(f"NivaCab_LockKnob{side}", .007, .05, (side * .77, 1.13, .38), "1d1f1d", "plastic", parent, 10)
    # Rear quarter trim behind the B-pillar.
    box(f"NivaCab_QuarterTrim{side}", (.02, .37, .88), (side * .724, .90, 1.025), "3a3833", "vinyl", parent, .008)


def kufic_allah(prefix, parent, z, scale, cy=0.0, color="d6ae4a"):
    """The name of God in square Kufic, the geometric script of tiles and
    medallions: alif standing apart on the right, two lams, and the ha as a
    square loop closing the baseline on the left (reads right to left)."""
    s = scale
    parts = [
        ("Base", (.022 * s, .004 * s), (-.005 * s, -.012 * s)),
        ("Alif", (.004 * s, .026 * s), (.014 * s, .001 * s)),
        ("Lam1", (.004 * s, .026 * s), (.004 * s, .001 * s)),
        ("Lam2", (.004 * s, .026 * s), (-.005 * s, .001 * s)),
        ("HaTop", (.008 * s, .003 * s), (-.0125 * s, -.0035 * s)),
        ("HaSide", (.003 * s, .010 * s), (-.0165 * s, -.0075 * s)),
    ]
    for name, (w, h), (x, y) in parts:
        # The back face is read from behind: mirror it so it still reads right to left.
        box(f"{prefix}_{name}", (w, h, .0012), (x if z > 0 else -x, cy + y, z), color, "gold", parent)


def build_charm(root):
    """Shamail medallion and a tasbih hanging from the rear-view mirror; local
    origin is the hanging point, the medallion faces the driver (+Z)."""
    for side in (-1, 1):
        tube(f"NivaCharm_Cord{side}", [(side * .012, 0, 0), (side * .004, -.12, .002), (0, -.205, 0)], .0012, "8a2020", "cloth", root, 1)
    cy = -.245
    tube("NivaCharm_Rim", [(math.cos(a) * .036, cy + math.sin(a) * .036, 0)
                                 for a in [math.tau * i / 40 for i in range(41)]], .003, "d6ae4a", "gold", root, 2)
    cylinder_z("NivaCharm_Face", .034, .004, (0, cy, 0), "1f5b3a", "enamel", root, 40)
    cylinder_z("NivaCharm_Loop", .004, .003, (0, cy + .040, 0), "d6ae4a", "gold", root, 12)
    for face in (1, -1):
        kufic_allah(f"NivaCharm_Kufic{face}", root, face * .0026, 1.1, cy)
        # Dotted ring inside the rim.
        for i in range(24):
            a = math.tau * i / 24
            box(f"NivaCharm_Dot{face}_{i}", (.0018, .0018, .001), (math.cos(a) * .029, cy + math.sin(a) * .029, face * .0026),
                "d6ae4a", "gold", root)
    # Tassel under the medallion.
    cylinder_z("NivaCharm_TasselCap", .005, .008, (0, cy - .042, 0), "d6ae4a", "gold", root, 10)
    for i in range(7):
        a = math.tau * i / 7
        beam(f"NivaCharm_Thread{i}", (math.cos(a) * .002, cy - .046, math.sin(a) * .002),
             (math.cos(a) * .006, cy - .085, math.sin(a) * .006), .0014, "1f5b3a", "cloth", root)
    # Tasbih: 33 wooden beads in a loop beside the medallion, and its tassel.
    beads = 33
    for i in range(beads):
        t = i / (beads - 1)
        a = math.pi * t
        x = .022 + .018 * math.cos(a) * 0 + (t - .5) * .03
        y = -.012 - .16 * math.sin(a)
        z = -.006 + .01 * math.cos(a)
        bpy.ops.mesh.primitive_uv_sphere_add(segments=8, ring_count=5, radius=.0048, location=G(x, y, z))
        bead = bpy.context.active_object
        bead.name = f"NivaCharm_Bead{i}"
        bead.parent = root
        assign(bead, material("6b3f22", "wood_polished"))
    cylinder_z("NivaCharm_Imam", .006, .014, (.022, -.182, -.006), "6b3f22", "wood_polished", root, 12)
    for i in range(5):
        a = math.tau * i / 5
        beam(f"NivaCharm_BeadThread{i}", (.022, -.19, -.006), (.022 + math.cos(a) * .004, -.225, -.006 + math.sin(a) * .004),
             .0012, "2a2a2a", "cloth", root)


def build_steering(root):
    """Two-spoke VAZ wheel in a laced leather cover; rim in the local XY plane,
    face toward the driver (+Z). The runtime pivot tilts it onto the column."""
    r, t = .19, .0155
    ring = [(math.cos(a) * r, math.sin(a) * r, 0) for a in [math.tau * i / 64 for i in range(65)]]
    tube("NivaSteer_Rim", ring, t, "3b2a1f", "leather", root, 3)
    # Lacing stitched round the inner edge of the cover.
    lace = []
    for i in range(0, 361):
        a = math.tau * i / 360
        phi = a * 90
        rr = r - t * .95 * (1 + .25 * math.cos(phi))
        lace.append((math.cos(a) * rr, math.sin(a) * rr, t * .55 * math.sin(phi)))
    tube("NivaSteer_Lacing", lace, .0013, "1e1712", "leather", root, 0)
    for side in (-1, 1):
        beam(f"NivaSteer_Spoke{side}", (side * .045, -.012, -.012), (side * (r - .01), -.045, -.004), .014, "242624", "plastic", root, .038)
    box("NivaSteer_Hub", (.12, .085, .045), (0, -.018, -.018), "242624", "plastic", root, .02, 3)
    box("NivaSteer_HornPad", (.10, .065, .01), (0, -.018, .006), "1b1c1b", "plastic", root, .004)
    box("NivaSteer_Badge", (.026, .018, .003), (0, -.018, .012), CHROME, "chrome", root, .003)
    cylinder_z("NivaSteer_Boss", .03, .06, (0, -.012, -.06), "1b1c1b", "plastic", root, 16)


def build_interior(root):
    """Cabin of an old family Niva: black plastic dash around the live gauges
    and radio, laced wheel column, sheepskin on the driver's seat, rubber mats."""
    # Dash: padded top, driver binnacle with a visor, centre console, glovebox.
    box("NivaCab_DashTop", (1.54, .17, .28), (0, 1.02, -.565), "262826", "plastic", root, .035, 4)
    box("NivaCab_Binnacle", (.46, .20, .11), (-.44, 1.08, -.46), "222422", "plastic", root, .03, 3)
    box("NivaCab_BinnacleVisor", (.48, .035, .09), (-.44, 1.185, -.39), "222422", "plastic", root, .015, 3)
    box("NivaCab_GaugeWell", (.40, .145, .004), (-.44, 1.09, -.4065), "0f110f", "plastic", root)
    for i, colour in enumerate(("2f6b36", "8a6d24", "7a2a24", "2c4d7a", "2f6b36", "8a6d24")):
        box(f"NivaCab_Tell{i}", (.012, .009, .003), (-.555 + i * .023, 1.024, -.404), colour, "lamp", root)
    box("NivaCab_KneePanel", (.44, .13, .07), (-.44, .86, -.47), "242624", "plastic", root, .02, 3)
    box("NivaCab_Console", (.30, .31, .035), (.10, .93, -.39), "202220", "plastic", root, .012, 3)
    for i in range(3):
        box(f"NivaCab_HeaterSlot{i}", (.16, .006, .004), (.10, .905 - i * .022, -.371), "0d0e0d", "plastic", root)
        box(f"NivaCab_HeaterKnob{i}", (.014, .012, .012), (.06 + i * .04, .905 - i * .022, -.366), "a0a39b", "chrome", root, .003)
    box("NivaCab_Ashtray", (.13, .035, .01), (.10, .83, -.371), "2d2f2c", "plastic", root, .004)
    box("NivaCab_AshtrayPull", (.05, .006, .006), (.10, .84, -.364), "a0a39b", "chrome", root)
    cylinder_z("NivaCab_Lighter", .011, .012, (.19, .83, -.369), "1d1f1d", "plastic", root, 14)
    for x in (-.08, .52):
        box(f"NivaCab_Vent{x}", (.15, .06, .02), (x, 1.04, -.426), "141614", "plastic", root, .006)
        for i in range(4):
            box(f"NivaCab_VentSlat{x}_{i}", (.13, .004, .012), (x, 1.02 + i * .013, -.416), "3a3d38", "plastic", root)
    for x in (-.70, .70):
        cylinder_z(f"NivaCab_SideVent{x}", .032, .02, (x, 1.03, -.43), "141614", "plastic", root, 20, .005)
    box("NivaCab_Glovebox", (.34, .11, .012), (.50, .985, -.429), "2a2c2a", "plastic", root, .006)
    cylinder_z("NivaCab_GloveLock", .007, .006, (.50, 1.02, -.422), "a0a39b", "chrome", root, 12)
    tube("NivaCab_GrabHandle", [(.36, 1.10, -.43), (.38, 1.13, -.418), (.62, 1.13, -.418), (.64, 1.10, -.43)], .009,
         "1d1f1d", "plastic", root)
    box("NivaCab_Shelf", (.52, .02, .18), (.46, .80, -.53), "242624", "plastic", root, .006)
    box("NivaCab_ShelfLip", (.52, .04, .012), (.46, .815, -.44), "242624", "plastic", root, .004)
    # An embroidered napkin on the dash top by the windscreen.
    box("NivaCab_Doily", (.28, .004, .13), (.42, 1.106, -.60), "efe9d8", "cloth", root, .002, rotation=(0, 6, 0))
    for i in range(5):
        box(f"NivaCab_DoilyStitch{i}", (.25, .0016, .004), (.42, 1.1085, -.655 + i * .027), "b23a3a", "cloth", root,
            rotation=(0, 6, 0))

    # Steering column shroud, stalks and the key in the ignition.
    beam("NivaCab_Column", (-.40, .97, -.50), (-.40, 1.085, -.19), .07, "1d1f1d", "plastic", root, .08)
    for side, colour in ((-1, "1d1f1d"), (1, "1d1f1d")):
        beam(f"NivaCab_Stalk{side}", (-.40 + side * .03, 1.00, -.37), (-.40 + side * .15, 1.01, -.35), .009, colour, "plastic", root)
    cylinder_z("NivaCab_IgnitionRing", .013, .01, (-.34, .985, -.36), "a0a39b", "chrome", root, 14)
    box("NivaCab_Key", (.012, .035, .003), (-.34, .965, -.352), "b8b9b0", "chrome", root, .001)
    tube("NivaCab_KeyRing", [(-.34 + .012 * math.cos(a), .94 + .012 * math.sin(a), -.35) for a in
                             [math.tau * i / 16 for i in range(17)]], .0012, "b8b9b0", "chrome", root, 1)

    # Keep the clutch fixed in the cabin. The service brake and throttle are
    # separate export parts below so the runtime can animate their real hinges.
    x, pad = -.56, (.06, .075)
    beam(f"NivaCab_PedalArm{x}", (x, .80, -.60), (x, .64, -.53), .016, "2a2c2a", "metal", root)
    box(f"NivaCab_PedalPad{x}", (pad[0], pad[1], .014), (x, .62, -.52), "1b1c1b", "rubber", root, .004, rotation=(-35, 0, 0))

    # Transmission tunnel and the three fixed gear levers.
    box("NivaCab_Tunnel", (.30, .14, 1.30), (0, .56, .02), "33312d", "carpet", root, .06, 4)
    cylinder_z("NivaCab_GearBoot", .045, .03, (.015, .635, -.19), "181a18", "rubber", root, 16, .012)
    beam("NivaCab_GearLever", (.015, .63, -.19), (.02, .86, -.14), .014, "1b1c1b", "metal", root)
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=10, radius=.028, location=G(.02, .875, -.137))
    knob = bpy.context.active_object
    knob.name = "NivaCab_GearKnob"
    knob.parent = root
    assign(knob, material("151615", "plastic"))
    for name, a, b in (("Transfer", (.07, .63, -.06), (.09, .80, -.03)), ("DiffLock", (.11, .63, -.05), (.12, .73, -.035))):
        cylinder_z(f"NivaCab_{name}Boot", .025, .02, a, "181a18", "rubber", root, 12)
        beam(f"NivaCab_{name}Lever", a, b, .01, "1b1c1b", "metal", root)
        cylinder_z(f"NivaCab_{name}Knob", .016, .03, b, "151615", "plastic", root, 12, .006)

    # Floor: rubber mats front and rear.
    rubber_mat("NivaCab_MatDriver", -.64, -.18, -.66, -.04, root)
    rubber_mat("NivaCab_MatPassenger", .18, .64, -.66, -.04, root)
    rubber_mat("NivaCab_MatRearL", -.64, -.18, .55, .95, root)
    rubber_mat("NivaCab_MatRearR", .18, .64, .55, .95, root)

    # Seats: sheepskin on the driver's, cloth on the passenger's, rear bench.
    seat("NivaCab_SeatDriver", -.40, root, sheepskin=True)
    seat("NivaCab_SeatPassenger", .40, root)
    box("NivaCab_RearCushion", (1.26, .13, .44), (0, .69, 1.13), "302f2b", "vinyl", root, .045, 4)
    box("NivaCab_RearBack", (1.26, .46, .10), (0, .94, 1.40), "302f2b", "vinyl", root, .045, 4, rotation=(-10, 0, 0))
    box("NivaCab_RearCloth", (1.00, .012, .36), (0, .758, 1.12), "5a5046", "cloth", root, .004)
    # A folded wool blanket on the rear bench.
    box("NivaCab_Blanket", (.42, .07, .30), (.30, .79, 1.12), "7b3a2d", "wool", root, .03, 3, rotation=(0, 8, 0))
    for i in range(3):
        box(f"NivaCab_BlanketStripe{i}", (.425, .072, .02), (.30, .79, 1.02 + i * .1), "d9c9a3", "wool", root, .01,
            rotation=(0, 8, 0))

    # Door cards, headliner, visors, interior mirror, dome light, belts.
    for side in (-1, 1):
        door_card(side, root)
        tube(f"NivaCab_Belt{side}", [(side * .74, 1.52, .49), (side * .60, 1.20, .43), (side * .66, .70, .30)], .004,
             "2a2b28", "cloth", root, 1)
        box(f"NivaCab_BeltAnchor{side}", (.02, .05, .03), (side * .74, 1.52, .49), "3a3c38", "metal", root, .005)
    box("NivaCab_Headliner", (1.234, .012, 1.473), (0, 1.636, .569), "c9c3b3", "headliner", root, .006)
    for x in (-.36, .36):
        # Flipped up against the roof and slimmer (author feedback 2026-09-29: the
        # passenger's visor filled the view from the front seat).
        box(f"NivaCab_Visor{x}", (.30, .012, .10), (x, 1.622, -.115), "bfb9a8", "vinyl", root, .005, rotation=(-3, 0, 0))
    # A tucked card and a folded paper in the driver's visor strap.
    box("NivaCab_VisorPaper", (.12, .003, .07), (-.40, 1.613, -.110), "e8e2cf", "cloth", root, rotation=(-3, 0, 0))
    box("NivaCab_VisorStrap", (.02, .005, .09), (-.30, 1.614, -.115), "3a3833", "vinyl", root, rotation=(-3, 0, 0))
    beam("NivaCab_MirrorStem", (0, 1.63, -.154), (0, 1.60, -.188), .014, "1d1f1d", "plastic", root)
    box("NivaCab_Mirror", (.17, .05, .022), (0, 1.578, -.19), "1d1f1d", "plastic", root, .012, 3, rotation=(8, 0, 0))
    box("NivaCab_MirrorGlass", (.155, .038, .003), (0, 1.578, -.176), "9aa8a2", "glass", root, rotation=(8, 0, 0))
    box("NivaCab_DomeLight", (.12, .022, .07), (0, 1.622, .40), "d8d4c4", "plastic", root, .008)


def build_handbrake(root):
    """The existing lever pair, separated so the runtime can pivot at its base."""
    beam("NivaCab_Handbrake", (0, .63, .20), (0, .74, .44), .03, "1b1c1b", "plastic", root, .045)
    cylinder_z("NivaCab_HandbrakeButton", .008, .012, (0, .745, .45), "a0a39b", "chrome", root, 10)


def build_pedal(root, x, pad):
    """Existing accelerator/brake rest geometry in its own hinge group."""
    beam(f"NivaCab_PedalArm{x}", (x, .80, -.60), (x, .64, -.53), .016, "2a2c2a", "metal", root)
    box(f"NivaCab_PedalPad{x}", (pad[0], pad[1], .014), (x, .62, -.52),
        "1b1c1b", "rubber", root, .004, rotation=(-35, 0, 0))


def set_pedal_hinge_origin(pedal, x):
    """Put the neutral pedal at its upper hinge with an identity local basis."""
    bpy.context.scene.cursor.location = G(x, .80, -.60)
    for other in bpy.context.selected_objects:
        other.select_set(False)
    pedal.select_set(True)
    bpy.context.view_layer.objects.active = pedal
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.context.scene.cursor.location = (0, 0, 0)


def empty(name):
    obj = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def join_children(parent: bpy.types.Object, name: str) -> bpy.types.Object:
    """Merge a group into one mesh object (fewer draw calls, stable export)."""
    children = [c for c in parent.children if c.type == "MESH"]
    for other in bpy.context.selected_objects:
        other.select_set(False)
    for child in children:
        child.select_set(True)
    bpy.context.view_layer.objects.active = children[0]
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    bpy.ops.object.join()
    joined = bpy.context.view_layer.objects.active
    joined.name = name
    joined.data.name = name
    bpy.data.objects.remove(parent, do_unlink=True)
    return joined


# One material per finish where the eye cannot tell shades apart: every
# material is a separate draw call, so near-identical greys are merged.
PALETTE = {
    "rubber": ["141614", "1f2320"],
    "plastic": ["1b1d1b", "262826"],
    "metal": ["1d201d", "2e332e", "5b5f57", "8f948c"],
    "chrome": ["a0a39b", "c9cdc6"],
    "vinyl": ["302f2b", "3a3833", "bfb9a8"],
    "cloth": ["5a5046", "efe9d8", "b23a3a", "8a2020", "1f5b3a", "2a2b28"],
}


def _rgb(hex_colour):
    return tuple(int(hex_colour[i:i + 2], 16) for i in (0, 2, 4))


def consolidate_materials(obj: bpy.types.Object) -> None:
    mesh = obj.data
    unique: list[bpy.types.Material] = []
    remap = []
    for mat in mesh.materials:
        if mat.name.startswith("Niva"):
            if mat not in unique:
                unique.append(mat)
            remap.append(unique.index(mat))
            continue
        colour, surface = mat.name.split("__", 1)
        if surface in PALETTE:
            c = _rgb(colour)
            colour = min(PALETTE[surface], key=lambda p: sum((a - b) ** 2 for a, b in zip(_rgb(p), c)))
        target = material(colour, surface)
        if target not in unique:
            unique.append(target)
        remap.append(unique.index(target))
    old = [polygon.material_index for polygon in mesh.polygons]
    mesh.materials.clear()
    for mat in unique:
        mesh.materials.append(mat)
    for polygon, index in zip(mesh.polygons, old):
        polygon.material_index = remap[index]


def main() -> None:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", required=True)
    parser.add_argument("--source", type=Path, required=True)
    args = parser.parse_args(argv)
    root = Path(args.root)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = empty("NivaBody_Group")
    hood = empty("NivaHood_Group")
    hatch = empty("NivaHatch_Group")
    wheel = empty("NivaWheel_Group")
    rack = empty("NivaRack_Group")
    import_body(args.source, body, hood, hatch, wheel)
    body_details(body, hatch, wheel, rack)
    radio = empty("NivaRadio_Group")
    build_radio(radio)
    interior = empty("NivaInterior_Group")
    build_interior(interior)
    throttle_group = empty("NivaThrottlePedal_Group")
    build_pedal(throttle_group, -.31, (.045, .10))
    brake_group = empty("NivaBrakePedal_Group")
    build_pedal(brake_group, -.45, (.07, .075))
    handbrake_group = empty("NivaHandbrake_Group")
    build_handbrake(handbrake_group)
    steering = empty("NivaSteering_Group")
    build_steering(steering)
    charm = empty("NivaCharm_Group")
    build_charm(charm)
    throttle = join_children(throttle_group, "NivaThrottlePedal")
    brake = join_children(brake_group, "NivaBrakePedal")
    for pedal in (throttle, brake):
        if not pedal.data.uv_layers:
            uv_layer = pedal.data.uv_layers.new(name="UVMap")
            for loop in uv_layer.data:
                loop.uv = (0.0, 0.0)
    set_pedal_hinge_origin(throttle, -.31)
    set_pedal_hinge_origin(brake, -.45)
    handbrake = join_children(handbrake_group, "NivaHandbrake")
    # Joining these primitives into NivaInterior previously gave their
    # otherwise-unmapped faces Blender's (0,0) UV; glTF flips V to (0,1).
    # Keep that exported TEXCOORD_0 when the brake becomes its own pivot node.
    if not handbrake.data.uv_layers:
        uv_layer = handbrake.data.uv_layers.new(name="UVMap")
        for loop in uv_layer.data:
            loop.uv = (0.0, 0.0)
    # Use the existing beam's base as the node origin, while retaining its
    # authored neutral world vertices. Applying the beam's source orientation
    # leaves an identity node basis for the controller's local-X brake pivot.
    bpy.context.scene.cursor.location = G(0, .63, .20)
    for other in bpy.context.selected_objects:
        other.select_set(False)
    handbrake.select_set(True)
    bpy.context.view_layer.objects.active = handbrake
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.context.scene.cursor.location = (0, 0, 0)
    parts = [join_children(body, "NivaBody"), join_children(wheel, "NivaWheel"), join_children(radio, "NivaRadio"),
             join_children(interior, "NivaInterior"), throttle, brake, handbrake, join_children(steering, "NivaSteering"),
             join_children(charm, "NivaCharm")]
    for part in parts:
        consolidate_materials(part)
    parts.extend([join_children(hood, "NivaHood"), join_children(hatch, "NivaHatch"), join_children(rack, "NivaRack")])
    for part in parts[-3:]:
        consolidate_materials(part)
    bpy.context.view_layer.update()
    set_origin(parts[0], (0, 0, 0))
    set_origin(parts[1], (0, 0, 0))
    set_origin(parts[-3], (0, 1.015, -1.69))
    set_origin(parts[-2], (0, 1.59, 1.46))
    for part in parts:
        bpy.context.view_layer.objects.active = part
        for other in bpy.context.selected_objects:
            other.select_set(False)
        part.select_set(True)
        adapted = part.name in {"NivaBody", "NivaWheel", "NivaHood", "NivaHatch"}
        if not adapted:
            bpy.ops.object.shade_auto_smooth(angle=math.radians(35))
        part["urman_provenance"] = CREDIT if adapted else "URMAN / tools/blender/generate_niva.py"
        tris = sum(len(p.vertices) - 2 for p in part.data.polygons)
        # The runtime and the vehicle smoke compare the imported index count
        # with this authored count: no triangle may be lost on the way to Godot.
        part["urman_triangle_corners"] = tris * 3
        print(f"niva-generator: {part.name} triangles={tris} materials={len(part.data.materials)}")

    blend = root / "assets/source/blender/urman_niva.blend"
    glb = root / "game/assets/generated/urman_niva.glb"
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(blend), compress=True)
    bpy.ops.export_scene.gltf(filepath=str(glb), export_format="GLB", export_yup=True,
                              export_apply=True, export_materials="EXPORT", export_animations=False,
                              export_copyright=CREDIT, export_extras=True, export_vertex_color="ACTIVE",
                              export_active_vertex_color_when_no_material=True)
    print(f"niva-generator: wrote {blend} and {glb}")


if __name__ == "__main__":
    main()
