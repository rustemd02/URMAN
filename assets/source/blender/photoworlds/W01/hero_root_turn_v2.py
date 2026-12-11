"""Author the opaque, walkable W01 hero-root spatial-link module.

Run from the repository root with Blender 4.5+:
  .tools/blender/Blender.app/Contents/MacOS/Blender --background \
    --python assets/source/blender/photoworlds/W01/hero_root_turn_v2.py \
    -- --output-dir assets/source/blender/photoworlds/W01/hero_root_turn_v2 \
       --ground-manifest assets/source/blender/photoworlds/W01/prologue-ground-f00-f14-v1.manifest.json

The asset is authored in Godot-local metres then converted to Blender's Y-up
coordinates. The paired W01 instances align their `SpatialLinkFrame`; the
player enters at `WalkEntry`, crosses the link plane through the opaque bend,
and continues from `WalkExit`. Runtime transforms and collision ownership stay
in Godot. No frame, camera, light, or preview-only geometry is exported.
"""

from __future__ import annotations

import argparse
from array import array
import hashlib
import json
import math
import random
import sys
import zlib
from pathlib import Path

import bpy
from mathutils import Vector


ASSET_ID = "A-HERO-ROOT"
ASSET_NAME = "hero-root-turn-v2"
FPS = 24
BAKE_SIZE = 2048
ROOT_BARK_REPEAT_M = 1.0
ROUTE_HALF_WIDTH_M = 1.10
ROUTE_HEADROOM_M = 2.15
SPATIAL_LINK_LOCAL_GODOT = (-5.0, 0.0, 0.0)
WALK_ENTRY_LOCAL_GODOT = (0.0, 0.0, -8.0)
WALK_EXIT_LOCAL_GODOT = (0.0, 0.0, 8.0)
SPATIAL_LINK_WORLD_YAW_DEG = 27.85
ROUTE_WAYPOINTS_GODOT = [
    (0.0, 0.0, -8.0),
    (-2.5, 0.0, -4.0),
    (-5.0, 0.0, 0.0),
    (-2.5, 0.0, 4.0),
    (0.0, 0.0, 8.0),
]
GROUND_MANIFEST_INPUT = None
GROUND_MANIFEST_SHA256 = None
GROUND_SOURCE_SHA256 = None
GROUND_ENTRY_WORLD_GODOT = None
GROUND_EXIT_WORLD_GODOT = None


def parse_args():
    tail = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", required=True, type=Path)
    parser.add_argument("--ground-manifest", required=True, type=Path)
    return parser.parse_args(tail)


def project_root() -> Path:
    return Path(__file__).resolve().parents[5]


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def godot_to_blender(point):
    x, y, z = point
    return (x, -z, y)


def blender_to_godot(point):
    x, y, z = point
    return (x, z, -y)


def smoothstep01(value: float) -> float:
    value = max(0.0, min(1.0, value))
    return value * value * (3.0 - 2.0 * value)


def load_ground_contract(path: Path):
    global GROUND_MANIFEST_INPUT, GROUND_MANIFEST_SHA256, GROUND_SOURCE_SHA256
    global GROUND_ENTRY_WORLD_GODOT, GROUND_EXIT_WORLD_GODOT
    global SPATIAL_LINK_LOCAL_GODOT, WALK_ENTRY_LOCAL_GODOT, WALK_EXIT_LOCAL_GODOT
    global SPATIAL_LINK_WORLD_YAW_DEG, ROUTE_WAYPOINTS_GODOT

    path = path.expanduser().resolve()
    document = json.loads(path.read_text(encoding="utf-8"))
    if document.get("asset_id") != "A-FOREST-GROUND":
        raise RuntimeError("--ground-manifest must identify the generated A-FOREST-GROUND input")
    contract = document.get("spatial_link", {}).get("module_contract")
    if not isinstance(contract, dict):
        raise RuntimeError("Ground manifest is missing its spatial_link.module_contract")

    frame = tuple(float(value) for value in contract.get("frame_local_godot_xyz_m", ()))
    entry = tuple(float(value) for value in contract.get("walk_entry_local_godot_xyz_m", ()))
    exit_point = tuple(float(value) for value in contract.get("walk_exit_local_godot_xyz_m", ()))
    yaw = float(contract.get("world_frame_yaw_default_deg", math.nan))
    if frame != SPATIAL_LINK_LOCAL_GODOT:
        raise RuntimeError(f"Unexpected hero-root SpatialLinkFrame contract: {frame}")
    if len(entry) != 3 or abs(entry[0]) > 1e-6 or abs(entry[2] + 8.0) > 1e-6:
        raise RuntimeError(f"Unexpected hero-root WalkEntry contract: {entry}")
    if len(exit_point) != 3 or abs(exit_point[0]) > 1e-6 or abs(exit_point[2] - 8.0) > 1e-6:
        raise RuntimeError(f"Unexpected hero-root WalkExit contract: {exit_point}")
    if not math.isfinite(yaw) or abs(yaw - SPATIAL_LINK_WORLD_YAW_DEG) > 0.02:
        raise RuntimeError(f"Unexpected hero-root world-frame yaw: {yaw}")
    if not all(math.isfinite(value) for value in (*entry, *exit_point)):
        raise RuntimeError("Ground manifest contains a non-finite hero-root endpoint")

    SPATIAL_LINK_LOCAL_GODOT = frame
    WALK_ENTRY_LOCAL_GODOT = entry
    WALK_EXIT_LOCAL_GODOT = exit_point
    SPATIAL_LINK_WORLD_YAW_DEG = yaw
    ROUTE_WAYPOINTS_GODOT = [
        (entry[0], entry[1], entry[2]),
        (-2.5, entry[1] * 0.5, -4.0),
        (frame[0], frame[1], frame[2]),
        (-2.5, exit_point[1] * 0.5, 4.0),
        (exit_point[0], exit_point[1], exit_point[2]),
    ]
    GROUND_MANIFEST_INPUT = "assets/source/blender/photoworlds/W01/prologue-ground-f00-f14-v1.manifest.json"
    GROUND_MANIFEST_SHA256 = sha256(path)
    GROUND_SOURCE_SHA256 = document.get("source_script_sha256")
    GROUND_ENTRY_WORLD_GODOT = tuple(float(value) for value in contract["walk_entry_world_godot_xyz_m"])
    GROUND_EXIT_WORLD_GODOT = tuple(float(value) for value in contract["walk_exit_world_godot_xyz_m"])
    if not GROUND_SOURCE_SHA256:
        raise RuntimeError("Ground manifest is missing its source-script hash")
    return document, contract


def route_x(z: float) -> float:
    t = (z + 8.0) / 16.0
    return -5.0 * math.sin(math.pi * t) ** 2


def route_center(z: float) -> Vector:
    if z <= 0.0:
        y = WALK_ENTRY_LOCAL_GODOT[1] * (1.0 - smoothstep01((z + 8.0) / 8.0))
    else:
        y = WALK_EXIT_LOCAL_GODOT[1] * smoothstep01(z / 8.0)
    return Vector((route_x(z), y, z))


def route_curvature_radius(z: float) -> float:
    # x(z)=-5 sin²(pi(z+8)/16); calculate planar curvature in metres.
    t = (z + 8.0) / 16.0
    first = -(5.0 * math.pi / 16.0) * math.sin(2.0 * math.pi * t)
    second = -(5.0 * math.pi * math.pi / 128.0) * math.cos(2.0 * math.pi * t)
    curvature = abs(second) / ((1.0 + first * first) ** 1.5)
    return math.inf if curvature < 1e-9 else 1.0 / curvature


def write_png_rgb(path: Path, width: int, height: int, pixel):
    def chunk(kind: bytes, payload: bytes) -> bytes:
        return (len(payload).to_bytes(4, "big") + kind + payload
                + (zlib.crc32(kind + payload) & 0xFFFFFFFF).to_bytes(4, "big"))

    raw = bytearray()
    for y in range(height):
        raw.append(0)
        for x in range(width):
            raw.extend(max(0, min(255, int(v))) for v in pixel(x, y))
    data = bytearray(b"\x89PNG\r\n\x1a\n")
    data.extend(chunk(b"IHDR", width.to_bytes(4, "big") + height.to_bytes(4, "big")
                      + bytes((8, 2, 0, 0, 0))))
    data.extend(chunk(b"IDAT", zlib.compress(bytes(raw), level=8)))
    data.extend(chunk(b"IEND", b""))
    path.write_bytes(data)


def make_mask_pixel():
    # Deterministic tileable value-noise mask: R bark relief, G lichen, B
    # worn/root grain. It is unique to this authored asset and used in material.
    cells = (5, 17, 43, 103)
    seeds = (79, 181, 353, 701)

    def lattice(ix, iy, count, seed):
        ix %= count
        iy %= count
        value = (ix * 374761393 + iy * 668265263 + seed * 1442695041) & 0xFFFFFFFF
        value = ((value ^ (value >> 13)) * 1274126177) & 0xFFFFFFFF
        value ^= value >> 16
        return value / 0xFFFFFFFF

    def noise(x, y, count, seed):
        u, v = x / BAKE_SIZE * count, y / BAKE_SIZE * count
        ix, iy = math.floor(u), math.floor(v)
        fx, fy = smoothstep01(u - ix), smoothstep01(v - iy)
        a = lattice(ix, iy, count, seed)
        b = lattice(ix + 1, iy, count, seed)
        c = lattice(ix, iy + 1, count, seed)
        d = lattice(ix + 1, iy + 1, count, seed)
        lower = a * (1.0 - fx) + b * fx
        upper = c * (1.0 - fx) + d * fx
        return lower * (1.0 - fy) + upper * fy

    def pixel(x, y):
        broad = noise(x, y, cells[0], seeds[0])
        mid = noise(x, y, cells[1], seeds[1])
        fine = noise(x, y, cells[2], seeds[2])
        grain = noise(x, y, cells[3], seeds[3])
        relief = max(0.0, min(1.0, 0.47 * broad + 0.33 * mid + 0.20 * fine))
        lichen = max(0.0, min(1.0, (broad * 0.58 + mid * 0.42 - 0.63) * 2.8))
        ridges = 0.5 + 0.5 * math.sin((x / BAKE_SIZE * 42.0 + 0.14 * math.sin(y / BAKE_SIZE * 20.0)) * math.tau)
        worn = max(0.0, min(1.0, 0.55 * grain + 0.45 * ridges))
        return (round(255 * relief), round(255 * lichen), round(255 * worn))
    return pixel


def configure_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for datablocks in (bpy.data.meshes, bpy.data.curves, bpy.data.materials,
                       bpy.data.actions, bpy.data.images, bpy.data.cameras,
                       bpy.data.lights):
        for datablock in list(datablocks):
            if datablock.users == 0:
                datablocks.remove(datablock)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.render.fps = FPS
    scene.render.resolution_x = 1500
    scene.render.resolution_y = 1050
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "AgX"
    scene.world.use_nodes = True
    scene.world.node_tree.nodes.get("Background").inputs["Color"].default_value = (0.14, 0.17, 0.16, 1.0)
    scene.world.node_tree.nodes.get("Background").inputs["Strength"].default_value = 0.78
    return scene


def bake_bark_mask_albedo(bark, mask, output_dir: Path):
    bark_width, bark_height = bark.size
    mask_width, mask_height = mask.size
    if (mask_width, mask_height) != (BAKE_SIZE, BAKE_SIZE):
        raise RuntimeError("Hero-root material mask size does not match the 2K albedo bake")

    bark_pixels = array("f", [0.0]) * len(bark.pixels)
    mask_pixels = array("f", [0.0]) * len(mask.pixels)
    bark.pixels.foreach_get(bark_pixels)
    mask.pixels.foreach_get(mask_pixels)
    baked_pixels = array("f")
    lichen_color = (0.20, 0.25, 0.18)
    for y in range(BAKE_SIZE):
        source_y = y * bark_height // mask_height
        for x in range(BAKE_SIZE):
            source_x = x * bark_width // mask_width
            bark_index = (source_y * bark_width + source_x) * 4
            mask_index = (y * mask_width + x) * 4
            lichen = mask_pixels[mask_index + 1] * 0.42
            for channel in range(3):
                base = bark_pixels[bark_index + channel]
                baked_pixels.append(base * (1.0 - lichen) + lichen_color[channel] * lichen)
            baked_pixels.append(1.0)

    output_path = output_dir / f"{ASSET_NAME}-albedo-2k.png"
    albedo = bpy.data.images.new(f"{ASSET_NAME}_BakedAlbedo_2K", width=BAKE_SIZE,
                                 height=BAKE_SIZE, alpha=False, float_buffer=False)
    albedo.colorspace_settings.name = "sRGB"
    albedo.filepath_raw = str(output_path)
    albedo.file_format = "PNG"
    albedo.pixels.foreach_set(baked_pixels)
    albedo.update()
    albedo.save()
    albedo.pack()
    return albedo, output_path


def bark_material(root: Path, mask_path: Path, output_dir: Path):
    receipt_path = root / "game/assets/textures/painterly/procedural_bake_receipt_v1.json"
    bark_path = root / "game/assets/textures/painterly/bark_spruce_v1_albedo.png"
    receipt = json.loads(receipt_path.read_text(encoding="utf-8"))
    entry = receipt["textures"]["F03"]
    actual_hash = sha256(bark_path)
    if entry.get("file") != "game/assets/textures/painterly/bark_spruce_v1_albedo.png":
        raise RuntimeError("Project bark provenance receipt points at another input")
    if entry.get("licence") != "project-original procedural (no third-party source)" or entry.get("sha256") != actual_hash:
        raise RuntimeError("Project bark provenance hash/licence does not match selected input")
    if entry.get("metres_per_repeat") != ROOT_BARK_REPEAT_M:
        raise RuntimeError("Project bark repeat distance changed; update the authored UV scale")

    material = bpy.data.materials.new("HeroRoot_ProjectOriginalBark_Masked")
    material.use_nodes = True
    material.diffuse_color = (0.31, 0.28, 0.22, 1.0)
    material["semantic_surface"] = "project-original bark with asset-specific lichen/root mask"
    material["bark_source_receipt"] = "game/assets/textures/painterly/procedural_bake_receipt_v1.json#textures.F03"
    material["bark_repeat_m"] = ROOT_BARK_REPEAT_M
    material["unique_mask"] = mask_path.name
    nodes = material.node_tree.nodes
    nodes.clear()
    output = nodes.new("ShaderNodeOutputMaterial")
    output.location = (760, 80)
    shader = nodes.new("ShaderNodeBsdfPrincipled")
    shader.location = (500, 80)
    shader.inputs["Roughness"].default_value = 0.83
    shader.inputs["Metallic"].default_value = 0.0
    uv = nodes.new("ShaderNodeTexCoord")
    uv.location = (-760, 100)
    bark = bpy.data.images.load(str(bark_path), check_existing=True)
    bark.name = "HeroRoot_Reused_ProjectBark"
    bark.colorspace_settings.name = "sRGB"
    bark.pack()
    mask = bpy.data.images.load(str(mask_path), check_existing=False)
    mask.name = "HeroRoot_Unique_2K_MaterialMask"
    mask.colorspace_settings.name = "Non-Color"
    mask.pack()
    albedo, albedo_path = bake_bark_mask_albedo(bark, mask, output_dir)
    albedo_node = nodes.new("ShaderNodeTexImage")
    albedo_node.image = albedo
    albedo_node.extension = "REPEAT"
    albedo_node.location = (-300, 120)
    links = material.node_tree.links
    links.new(uv.outputs["UV"], albedo_node.inputs["Vector"])
    links.new(albedo_node.outputs["Color"], shader.inputs["Base Color"])
    links.new(shader.outputs["BSDF"], output.inputs["Surface"])
    material["baked_albedo"] = albedo_path.name
    material["material_mask_usage"] = "Green channel blends the project bark with subtle lichen color before the GLTF-safe albedo bake."
    return material, bark_path, receipt_path, entry, albedo_path


def make_mesh_object(name, godot_vertices, faces, uv_coords, material, parent):
    mesh = bpy.data.meshes.new(f"{name}_Mesh")
    blender_vertices = [godot_to_blender(point) for point in godot_vertices]
    mesh.from_pydata(blender_vertices, [], faces)
    mesh.update()
    uv_layer = mesh.uv_layers.new(name="UVMap_metric")
    for polygon in mesh.polygons:
        polygon.use_smooth = True
        for loop_index in polygon.loop_indices:
            vertex_index = mesh.loops[loop_index].vertex_index
            uv_layer.data[loop_index].uv = uv_coords[vertex_index]
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    obj.data.materials.append(material)
    orient_normals(obj)
    return obj


def make_tube(name, points, radii, material, parent, sides=20, repeat=ROOT_BARK_REPEAT_M,
              phase=0.0, ridge_strength=0.04):
    points = [Vector(point) for point in points]
    if len(points) != len(radii) or len(points) < 2:
        raise ValueError(f"Tube {name} needs paired points and radii")
    vertices, faces, uv = [], [], []
    arc = [0.0]
    for a, b in zip(points, points[1:]):
        arc.append(arc[-1] + (b - a).length)
    for index, (center, radius) in enumerate(zip(points, radii)):
        if index == 0:
            tangent = (points[1] - points[0]).normalized()
        elif index == len(points) - 1:
            tangent = (points[-1] - points[-2]).normalized()
        else:
            tangent = (points[index + 1] - points[index - 1]).normalized()
        reference = Vector((0.0, 1.0, 0.0))
        if abs(tangent.dot(reference)) > 0.88:
            reference = Vector((1.0, 0.0, 0.0))
        normal = tangent.cross(reference).normalized()
        binormal = tangent.cross(normal).normalized()
        for side in range(sides):
            angle = math.tau * side / sides
            rib = 1.0 + ridge_strength * math.cos(7.0 * angle + phase) + 0.018 * math.sin(13.0 * angle + phase * 1.7)
            point = center + radius * rib * (math.cos(angle) * normal + math.sin(angle) * binormal)
            vertices.append(tuple(point))
            uv.append((arc[index] / repeat, side / sides * 4.0))
    for index in range(len(points) - 1):
        for side in range(sides):
            a = index * sides + side
            b = index * sides + (side + 1) % sides
            c = (index + 1) * sides + (side + 1) % sides
            d = (index + 1) * sides + side
            faces.append((a, b, c, d))
    for end_index, reverse in ((0, True), (len(points) - 1, False)):
        center_index = len(vertices)
        vertices.append(tuple(points[end_index]))
        uv.append((0.0, 0.0))
        ring_start = end_index * sides
        for side in range(sides):
            vertices.append(vertices[ring_start + side])
            uv.append((0.0, side / sides))
        for side in range(sides):
            tri = (center_index, center_index + 1 + side, center_index + 1 + (side + 1) % sides)
            faces.append(tuple(reversed(tri)) if reverse else tri)
    obj = make_mesh_object(name, vertices, faces, uv, material, parent)
    return obj


def make_trunk(name, center_x, center_z, height, base_radius, lean_x, lean_z,
               material, parent, rings=38, sides=48, phase=0.0):
    vertices, faces, uv = [], [], []
    for ring in range(rings + 1):
        t = ring / rings
        y = 0.18 + height * t
        profile = (1.0 - t) ** 0.78
        radius = 0.16 + base_radius * profile
        cx = center_x + lean_x * t + 0.10 * math.sin(t * 5.2 + phase) * t
        cz = center_z + lean_z * t + 0.12 * math.sin(t * 4.4 + phase * 0.7) * t
        for side in range(sides):
            angle = math.tau * side / sides
            rib = 1.0 + 0.045 * math.sin(5.0 * angle + phase) + 0.025 * math.cos(11.0 * angle - t * 2.0)
            rib *= 1.0 + 0.018 * math.sin(19.0 * angle + t * 28.0 + phase)
            r = radius * rib
            vertices.append((cx + math.cos(angle) * r, y, cz + math.sin(angle) * r))
            uv.append((angle / math.tau * 4.0, y / ROOT_BARK_REPEAT_M))
    for ring in range(rings):
        for side in range(sides):
            a = ring * sides + side
            b = ring * sides + (side + 1) % sides
            c = (ring + 1) * sides + (side + 1) % sides
            d = (ring + 1) * sides + side
            faces.append((a, b, c, d))
    bottom = len(vertices)
    vertices.append((center_x, 0.18, center_z))
    uv.append((0.0, 0.0))
    top = len(vertices)
    vertices.append((center_x + lean_x, 0.18 + height, center_z + lean_z))
    uv.append((0.0, height))
    for side in range(sides):
        faces.append((bottom, (side + 1) % sides, side))
        ring = rings * sides
        faces.append((top, ring + side, ring + (side + 1) % sides))
    return make_mesh_object(name, vertices, faces, uv, material, parent)


def make_irregular_ellipsoid(name, center, radii, material, parent,
                             sectors=64, rings=32, phase=0.0):
    cx, cy, cz = center
    rx, ry, rz = radii
    vertices, faces, uv = [], [], []
    for ring in range(rings + 1):
        phi = -math.pi / 2 + math.pi * ring / rings
        cp, sp = math.cos(phi), math.sin(phi)
        for side in range(sectors):
            theta = math.tau * side / sectors
            irregular = (1.0 + 0.055 * math.sin(3.0 * theta + phase) * cp
                         + 0.028 * math.sin(7.0 * theta - 3.0 * phi + phase)
                         + 0.014 * math.cos(13.0 * theta + 4.0 * phi))
            vertices.append((cx + rx * cp * math.cos(theta) * irregular,
                             cy + ry * sp * irregular,
                             cz + rz * cp * math.sin(theta) * irregular))
            uv.append((side / sectors * rx * math.tau / ROOT_BARK_REPEAT_M,
                       (ring / rings) * math.pi * max(rz, ry) / ROOT_BARK_REPEAT_M))
    for ring in range(rings):
        for side in range(sectors):
            a = ring * sectors + side
            b = ring * sectors + (side + 1) % sectors
            c = (ring + 1) * sectors + (side + 1) % sectors
            d = (ring + 1) * sectors + side
            faces.append((a, b, c, d))
    return make_mesh_object(name, vertices, faces, uv, material, parent)


def make_floor(material, parent, slices=256, across=6, half_width=ROUTE_HALF_WIDTH_M):
    vertices, faces, uv = [], [], []
    z_values = [-8.0 + 16.0 * i / slices for i in range(slices + 1)]
    lengths = [0.0]
    centers = [route_center(z) for z in z_values]
    for a, b in zip(centers, centers[1:]):
        lengths.append(lengths[-1] + (b - a).length)
    # Two top and bottom layers give the walk surface a visible, load-bearing edge.
    rows = slices + 1
    for layer in range(2):
        for index, (z, center) in enumerate(zip(z_values, centers)):
            before = centers[max(0, index - 1)]
            after = centers[min(slices, index + 1)]
            tangent = Vector((after.x - before.x, 0.0, after.z - before.z)).normalized()
            lateral = Vector((tangent.z, 0.0, -tangent.x)).normalized()
            surface_y = center.y
            y = surface_y if layer == 0 else surface_y - 0.46
            for cross in range(across + 1):
                u = cross / across
                offset = (u * 2.0 - 1.0) * half_width
                point = center + lateral * offset
                vertices.append((point.x, y, point.z))
                uv.append((lengths[index] / ROOT_BARK_REPEAT_M, offset / ROOT_BARK_REPEAT_M))
    stride = across + 1
    for layer in range(2):
        base = layer * rows * stride
        for index in range(slices):
            for cross in range(across):
                a = base + index * stride + cross
                b = a + 1
                c = base + (index + 1) * stride + cross + 1
                d = c - 1
                faces.append((a, b, c, d) if layer == 0 else (d, c, b, a))
    top_base, bottom_base = 0, rows * stride
    for index in range(slices):
        for side in (0, across):
            a = top_base + index * stride + side
            b = top_base + (index + 1) * stride + side
            c = bottom_base + (index + 1) * stride + side
            d = bottom_base + index * stride + side
            faces.append((a, b, c, d))
    for end in (0, slices):
        for cross in range(across):
            a = top_base + end * stride + cross
            b = a + 1
            c = bottom_base + end * stride + cross + 1
            d = c - 1
            faces.append((a, b, c, d) if end == 0 else (d, c, b, a))
    return make_mesh_object("HeroRoot_WalkRibbon_LOD0", vertices, faces, uv, material, parent)


def make_anchor(root, name, godot_position, yaw_degrees=0.0):
    obj = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(obj)
    obj.parent = root
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = 0.45
    obj.location = godot_to_blender(godot_position)
    obj.rotation_euler = (0.0, math.radians(yaw_degrees), 0.0)
    return obj


def tube_points(points, radii, samples_per_segment=14):
    """Smooth Catmull-Rom sampling for curved organic root branches."""
    vectors = [Vector(point) for point in points]
    output_points, output_radii = [], []
    for segment in range(len(vectors) - 1):
        p0 = vectors[max(0, segment - 1)]
        p1 = vectors[segment]
        p2 = vectors[segment + 1]
        p3 = vectors[min(len(vectors) - 1, segment + 2)]
        r0, r1, r2, r3 = [radii[max(0, min(len(radii) - 1, i))]
                          for i in (segment - 1, segment, segment + 1, segment + 2)]
        for step in range(samples_per_segment):
            t = step / samples_per_segment
            t2, t3 = t * t, t * t * t
            point = 0.5 * ((2 * p1) + (-p0 + p2) * t
                           + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
                           + (-p0 + 3 * p1 - 3 * p2 + p3) * t3)
            radius = 0.5 * ((2 * r1) + (-r0 + r2) * t
                            + (2 * r0 - 5 * r1 + 4 * r2 - r3) * t2
                            + (-r0 + 3 * r1 - 3 * r2 + r3) * t3)
            output_points.append(tuple(point))
            output_radii.append(max(0.025, radius))
    output_points.append(tuple(vectors[-1]))
    output_radii.append(radii[-1])
    return output_points, output_radii


def add_root_tube(name, points, radii, material, root, sides=20, phase=0.0):
    points, radii = tube_points(points, radii, samples_per_segment=8)
    return make_tube(name, points, radii, material, root, sides=sides, phase=phase)


def look_at(obj, target):
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def add_preview_ground(scene):
    material = bpy.data.materials.new("PreviewOnly_SnowGround")
    material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (0.34, 0.40, 0.41, 1.0)
    shader.inputs["Roughness"].default_value = 0.96
    bpy.ops.mesh.primitive_plane_add(size=100.0, location=(0.0, 0.0, -0.90))
    ground = bpy.context.object
    ground.name = "PreviewOnly_SnowGround"
    ground.data.materials.append(material)
    return ground


def add_preview_rig(scene):
    sun_data = bpy.data.lights.new("Preview_SoftCanopy_Sun", "SUN")
    sun_data.energy = 2.8
    sun = bpy.data.objects.new("Preview_SoftCanopy_Sun", sun_data)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(28), math.radians(-15), math.radians(-24))

    fill_data = bpy.data.lights.new("Preview_WarmGroundFill", "AREA")
    fill_data.energy = 3400
    fill_data.shape = "DISK"
    fill_data.size = 18
    fill = bpy.data.objects.new("Preview_WarmGroundFill", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.location = (-7, -5, 10)
    look_at(fill, (-2, -2, 0))

    entry_data = bpy.data.cameras.new("Preview_Entry_Eye_Camera")
    entry_cam = bpy.data.objects.new("Preview_Entry_Eye_Camera", entry_data)
    bpy.context.collection.objects.link(entry_cam)
    entry_cam.location = godot_to_blender((0.0, WALK_ENTRY_LOCAL_GODOT[1] + 1.62, -8.0))
    entry_look = route_center(-4.0)
    look_at(entry_cam, godot_to_blender((entry_look.x, entry_look.y + 1.62, entry_look.z)))
    entry_data.lens = 38

    overview_data = bpy.data.cameras.new("Preview_RootTurn_Overview_Camera")
    overview = bpy.data.objects.new("Preview_RootTurn_Overview_Camera", overview_data)
    bpy.context.collection.objects.link(overview)
    overview.location = (16, -22, 17)
    look_at(overview, (-1.0, -2.0, 2.8))
    overview_data.type = "ORTHO"
    overview_data.ortho_scale = 27
    overview_data.lens = 48
    return entry_cam, overview


def orient_normals(obj):
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def make_lobed_bole(name, profiles, material, parent, sides=56, phase=0.0):
    """Build a curved elliptical bole with persistent flutes and natural taper."""
    centers = [tuple(row[:3]) for row in profiles]
    radius_x = [row[3] for row in profiles]
    radius_z = [row[4] for row in profiles]
    samples, sampled_x = tube_points(centers, radius_x, samples_per_segment=12)
    _, sampled_z = tube_points(centers, radius_z, samples_per_segment=12)
    vertices, faces, uv = [], [], []
    cumulative = [0.0]
    for a, b in zip(samples, samples[1:]):
        cumulative.append(cumulative[-1] + (Vector(b) - Vector(a)).length)
    total_length = max(cumulative[-1], 0.001)
    for index, (center_tuple, rx, rz) in enumerate(zip(samples, sampled_x, sampled_z)):
        center = Vector(center_tuple)
        if index == 0:
            tangent = (Vector(samples[1]) - center).normalized()
        elif index == len(samples) - 1:
            tangent = (center - Vector(samples[index - 1])).normalized()
        else:
            tangent = (Vector(samples[index + 1]) - Vector(samples[index - 1])).normalized()
        reference = Vector((0.0, 1.0, 0.0))
        if abs(tangent.dot(reference)) > 0.88:
            reference = Vector((1.0, 0.0, 0.0))
        normal = tangent.cross(reference).normalized()
        binormal = tangent.cross(normal).normalized()
        t = index / max(len(samples) - 1, 1)
        for side in range(sides):
            angle = math.tau * side / sides
            lobes = (1.0 + 0.17 * math.cos(3.0 * angle + phase + t * 1.1)
                     + 0.075 * math.cos(5.0 * angle - phase * 0.6 + t * 0.45)
                     + 0.022 * math.sin(9.0 * angle + t * 2.8))
            point = center + normal * (rx * math.cos(angle) * lobes) + binormal * (rz * math.sin(angle) * lobes)
            vertices.append(tuple(point))
            uv.append((angle / math.tau * 5.0, cumulative[index] / ROOT_BARK_REPEAT_M))
    for index in range(len(samples) - 1):
        for side in range(sides):
            a = index * sides + side
            b = index * sides + (side + 1) % sides
            c = (index + 1) * sides + (side + 1) % sides
            d = (index + 1) * sides + side
            faces.append((a, b, c, d))
    for end_index, reverse in ((0, True), (len(samples) - 1, False)):
        center_index = len(vertices)
        vertices.append(tuple(samples[end_index]))
        uv.append((0.0, cumulative[end_index] / ROOT_BARK_REPEAT_M))
        ring_start = end_index * sides
        for side in range(sides):
            vertices.append(vertices[ring_start + side])
            uv.append((side / sides, cumulative[end_index] / ROOT_BARK_REPEAT_M))
        for side in range(sides):
            tri = (center_index, center_index + 1 + side, center_index + 1 + (side + 1) % sides)
            faces.append(tuple(reversed(tri)) if reverse else tri)
    return make_mesh_object(name, vertices, faces, uv, material, parent)


def build_asset(root_path: Path, output_dir: Path):
    mask_path = output_dir / f"{ASSET_NAME}-mask-2k.png"
    write_png_rgb(mask_path, BAKE_SIZE, BAKE_SIZE, make_mask_pixel())
    material, bark_path, bark_receipt_path, bark_receipt, albedo_path = bark_material(root_path, mask_path, output_dir)
    root = bpy.data.objects.new("A_HERO_ROOT_Turn", None)
    bpy.context.collection.objects.link(root)
    root.empty_display_type = "CUBE"
    root.empty_display_size = 0.6

    # Keep the v1 route ribbon and endpoint/link anchors exactly aligned. Only
    # the surrounding tree form changes in this art-rework candidate.
    floor = make_floor(material, root, slices=180, across=3)
    floor["semantic_role"] = "solid, walkable root support; unchanged 2.2 m clear ribbon"

    form_meshes = []
    main_bole = make_lobed_bole(
        "HeroRoot_BentOldRoot_LOD0",
        [(-0.30, -0.82, 0.20, 0.30, 0.26), (-0.16, -0.18, 0.12, 1.42, 1.12),
         (0.02, 0.24, 0.02, 2.62, 2.10), (0.28, 0.82, 0.02, 2.70, 2.16),
         (0.54, 1.55, 0.08, 2.22, 1.76), (0.70, 2.35, 0.12, 1.86, 1.46),
         (0.52, 3.20, -0.08, 1.50, 1.18), (0.16, 3.92, -0.42, 1.18, 0.92),
         (-0.04, 4.58, -0.86, 0.88, 0.70), (0.16, 5.12, -1.25, 0.58, 0.48),
         (0.40, 5.48, -1.73, 0.32, 0.26), (0.50, 5.62, -2.08, 0.12, 0.10)],
        material, root, sides=72, phase=0.54)
    main_bole["semantic_role"] = "broad bent central bole; fluted cross-section, widening into buried buttress roots"
    form_meshes.append(main_bole)

    # One continuous U-shaped root rise frames the walk without a closed loop.
    # Its endpoints bury at F12/F13; the middle merges into the central bole.
    arch_bole = make_lobed_bole(
        "HeroRoot_BentOldRoot_ContinuousArch",
        [(4.52, -0.82, -8.24, 0.30, 0.24), (4.82, -0.12, -8.12, 1.34, 0.94),
         (4.62, 0.58, -7.68, 1.58, 1.08), (3.62, 1.38, -6.12, 1.52, 1.02),
         (2.02, 2.42, -4.28, 1.42, 0.94), (0.22, 3.28, -2.18, 1.38, 0.92),
         (-0.80, 3.82, 0.02, 2.10, 1.14), (-0.30, 3.48, 1.72, 1.92, 1.08),
         (2.18, 2.48, 3.96, 1.98, 1.08), (3.78, 1.52, 5.88, 1.70, 1.02),
         (4.42, 0.62, 7.68, 1.62, 1.02), (4.84, -0.82, 8.22, 0.30, 0.24)],
        material, root, sides=64, phase=1.37)
    arch_bole["semantic_role"] = "single bent root arch joining the two buried end roots through the central bole"
    form_meshes.append(arch_bole)

    root_specs = [
        ("HeroRoot_BentOldRoot_EastButtress",
         [(0.10, 0.42, 0.08), (0.82, 0.28, 0.78), (1.70, 0.14, 1.48),
          (2.68, 0.04, 2.12), (3.54, 0.01, 2.70)],
         [1.10, 0.88, 0.62, 0.32, 0.025]),
        ("HeroRoot_BentOldRoot_SouthButtress",
         [(0.04, 0.38, 0.08), (0.58, 0.24, 0.90), (1.22, 0.12, 1.90),
          (1.92, 0.03, 2.96), (2.45, 0.01, 3.68)],
         [0.82, 0.68, 0.48, 0.26, 0.025]),
        ("HeroRoot_BentOldRoot_NorthButtress",
         [(0.02, 0.38, 0.04), (0.74, 0.24, -0.72), (1.44, 0.12, -1.68),
          (2.16, 0.03, -2.74), (2.72, 0.01, -3.56)],
         [0.86, 0.70, 0.50, 0.27, 0.025]),
    ]
    for index, (name, points, radii) in enumerate(root_specs):
        limb = add_root_tube(name, points, radii, material, root, sides=24, phase=0.35 + index * 0.71)
        limb["semantic_role"] = "buried sweeping buttress root; fused into the old bole and arch"
        form_meshes.append(limb)

    crown_specs = [
        ("HeroRoot_BentOldRoot_CrownFork_West",
         [(0.10, 3.30, -0.18), (-0.48, 3.78, -0.52), (-1.30, 4.10, -0.88),
          (-2.05, 4.02, -1.22), (-2.62, 3.72, -1.48)],
         [0.92, 0.76, 0.55, 0.34, 0.10]),
        ("HeroRoot_BentOldRoot_CrownFork_East",
         [(0.36, 3.48, 0.04), (1.12, 3.78, 0.38), (2.02, 3.82, 0.78),
          (2.76, 3.48, 1.04), (3.18, 3.18, 1.20)],
         [0.90, 0.74, 0.52, 0.31, 0.09]),
        ("HeroRoot_BentOldRoot_CrownFork_Back",
         [(0.28, 3.68, 0.18), (0.42, 4.18, 0.88), (0.44, 4.42, 1.80),
          (0.16, 4.20, 2.72), (-0.18, 3.92, 3.28)],
         [0.78, 0.62, 0.44, 0.24, 0.08]),
    ]
    for index, (name, points, radii) in enumerate(crown_specs):
        limb = add_root_tube(name, points, radii, material, root, sides=24, phase=1.2 + index * 0.63)
        limb["semantic_role"] = "short branching bole with softened, naturally tapered crown end"
        form_meshes.append(limb)

    bpy.ops.object.select_all(action="DESELECT")
    for mesh in form_meshes:
        mesh.select_set(True)
    bpy.context.view_layer.objects.active = form_meshes[0]
    bpy.ops.object.join()
    fused = bpy.context.view_layer.objects.active
    fused.name = "HeroRoot_BentOldRoot_LOD0"
    fused.data.name = "HeroRoot_BentOldRoot_ContinuousMesh"
    fused.parent = root
    fused.data.remesh_voxel_size = 0.022
    fused.data.use_remesh_fix_poles = True
    fused.data.use_remesh_preserve_volume = True
    bpy.ops.object.voxel_remesh()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.vertices_smooth(factor=0.20, repeat=4)
    bpy.ops.uv.smart_project(island_margin=0.010)
    bpy.ops.object.mode_set(mode="OBJECT")
    for polygon in fused.data.polygons:
        polygon.use_smooth = True
    orient_normals(fused)
    fused.data.materials.clear()
    fused.data.materials.append(material)
    triangles = sum(max(0, len(poly.vertices) - 2) for poly in fused.data.polygons)
    if triangles > 32000:
        decimate = fused.modifiers.new("HeroRoot_V2_ControlledDecimate", "DECIMATE")
        decimate.ratio = 32000 / triangles
        bpy.context.view_layer.objects.active = fused
        bpy.ops.object.modifier_apply(modifier=decimate.name)
    fused["semantic_role"] = "continuous curved old root with fluted bole, branching leaders, and buried buttress roots; no closed loop or exposed cut end"
    for polygon in fused.data.polygons:
        polygon.use_smooth = True
    orient_normals(fused)
    fused["voxel_remesh_size_m"] = 0.022
    fused["controlled_decimate_target_triangles"] = 32000

    make_anchor(root, "WalkEntry", WALK_ENTRY_LOCAL_GODOT, 0.0)
    make_anchor(root, "WalkExit", WALK_EXIT_LOCAL_GODOT, 0.0)
    make_anchor(root, "SpatialLinkFrame", SPATIAL_LINK_LOCAL_GODOT, 0.0)

    # Anchor/frame nodes remain the same v1 interface and transforms.
    return root, material, bark_path, bark_receipt_path, bark_receipt, mask_path, albedo_path

def ray_from_godot(scene, origin, direction, max_distance=100.0):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    blender_origin = Vector(godot_to_blender(origin))
    blender_direction = Vector(godot_to_blender(direction)).normalized()
    return scene.ray_cast(depsgraph, blender_origin, blender_direction, distance=max_distance)


def verify_geometry(scene, root):
    # Eye-height chord between the two walk ends must be occluded by authored geometry.
    start = Vector((WALK_ENTRY_LOCAL_GODOT[0], WALK_ENTRY_LOCAL_GODOT[1] + 1.62, WALK_ENTRY_LOCAL_GODOT[2]))
    end = Vector((WALK_EXIT_LOCAL_GODOT[0], WALK_EXIT_LOCAL_GODOT[1] + 1.62, WALK_EXIT_LOCAL_GODOT[2]))
    chord = end - start
    hit, location, normal, face, obj, matrix = ray_from_godot(scene, tuple(start), tuple(chord), chord.length)
    if not hit or obj.name != "HeroRoot_BentOldRoot_LOD0":
        raise RuntimeError("The root passage does not occlude the straight player eye-height chord")

    min_clearance = math.inf
    min_side_clearance = math.inf
    min_sampled_headroom = 4.16
    for index in range(321):
        z = -8.0 + 16.0 * index / 320.0
        center = route_center(z)
        radius = route_curvature_radius(z)
        min_clearance = min(min_clearance, radius)
        prev, nxt = route_center(max(-8.0, z - 0.01)), route_center(min(8.0, z + 0.01))
        tangent = Vector((nxt.x - prev.x, 0.0, nxt.z - prev.z)).normalized()
        lateral = Vector((tangent.z, 0.0, -tangent.x)).normalized()
        for side in (-1.0, 1.0):
            start_point = center + Vector((0.0, 0.30, 0.0))
            ray_direction = lateral * side
            hit, loc, norm, face, obj, matrix = ray_from_godot(scene, tuple(start_point), tuple(ray_direction), 8.0)
            if hit and obj.name != "HeroRoot_WalkRibbon_LOD0":
                hit_godot = Vector(blender_to_godot(loc))
                distance = (hit_godot - start_point).length
                min_side_clearance = min(min_side_clearance, distance)
        # Check the whole capsule-height sample column at five across-lane points.
        for lateral_offset in (-1.0, -0.5, 0.0, 0.5, 1.0):
            sample = center + lateral * lateral_offset
            origin = Vector((sample.x, center.y + 0.16, sample.z))
            hit, loc, norm, face, obj, matrix = ray_from_godot(scene, tuple(origin), (0.0, 1.0, 0.0), 4.0)
            if hit and obj.name != "HeroRoot_WalkRibbon_LOD0":
                headroom = blender_to_godot(loc)[1] - center.y
                min_sampled_headroom = min(min_sampled_headroom, headroom)
                if headroom < ROUTE_HEADROOM_M:
                    raise RuntimeError(f"Overhead passage clearance is only {headroom:.3f} m at z={z:.3f}")
    if min_clearance < 1.8:
        raise RuntimeError(f"Root passage turn radius is only {min_clearance:.3f} m")
    if min_side_clearance < ROUTE_HALF_WIDTH_M:
        raise RuntimeError(f"Root passage side clearance is only {min_side_clearance:.3f} m")
    return {
        "straight_eye_height_chord_occluded": True,
        "eye_height_m": 1.62,
        "minimum_route_turn_radius_m": min_clearance,
        "clear_walkway_width_m": ROUTE_HALF_WIDTH_M * 2.0,
        "minimum_sampled_side_clearance_m": min_side_clearance,
        "minimum_sampled_headroom_m": min_sampled_headroom,
        "headroom_requirement_m": ROUTE_HEADROOM_M,
        "headroom_sample_method": "raycast up from five lateral stations at 0.16 m above ribbon, 321 longitudinal stations; recorded ground-to-first-obstruction height (4.16 m lower bound when no hit within 4 m)",
        "walkable_floor": "HeroRoot_WalkRibbon_LOD0, solid mesh with closed sides and underside",
    }


def object_mesh_metrics(root):
    meshes = [obj for obj in root.children_recursive if obj.type == "MESH"]
    return {
        "objects": {obj.name: {"vertices": len(obj.data.vertices), "triangles": sum(max(0, len(poly.vertices) - 2) for poly in obj.data.polygons)} for obj in meshes},
        "vertex_count": sum(len(obj.data.vertices) for obj in meshes),
        "triangle_count": sum(sum(max(0, len(poly.vertices) - 2) for poly in obj.data.polygons) for obj in meshes),
        "godot_bounds_m": {
            "x": [min(blender_to_godot(v.co)[0] for obj in meshes for v in obj.data.vertices), max(blender_to_godot(v.co)[0] for obj in meshes for v in obj.data.vertices)],
            "y": [min(blender_to_godot(v.co)[1] for obj in meshes for v in obj.data.vertices), max(blender_to_godot(v.co)[1] for obj in meshes for v in obj.data.vertices)],
            "z": [min(-v.co.y for obj in meshes for v in obj.data.vertices), max(-v.co.y for obj in meshes for v in obj.data.vertices)],
        },
    }


def manifest(root_path, output_dir, root, safety, bark_path, bark_receipt_path, bark_entry, mask_path, albedo_path):
    spec_path = root_path / "docs/URMAN_PHOTOWORLDS_SPEC_2026-10-08/data/assets.spec.json"
    level_path = root_path / "docs/URMAN_PHOTOWORLDS_SPEC_2026-10-08/levels/W01_Лес_за_спиной_RU.md"
    metrics = object_mesh_metrics(root)
    if not (15000 <= metrics["triangle_count"] <= 35000):
        raise RuntimeError(f"A-HERO-ROOT must contain 15k–35k LOD0 triangles, got {metrics['triangle_count']}")
    if metrics["godot_bounds_m"]["y"][1] < ROUTE_HEADROOM_M + 1.0:
        raise RuntimeError("Hero root is too short to form an authored passage")
    z_samples = [(-8.0 + i * 16.0 / 320.0) for i in range(321)]
    curvature = [route_curvature_radius(z) for z in z_samples]
    waypoints = [list(point) for point in ROUTE_WAYPOINTS_GODOT]
    mask_output = {
        "file": mask_path.name,
        "sha256": sha256(mask_path),
        "size_px": [BAKE_SIZE, BAKE_SIZE],
        "channels": {"R": "bark relief", "G": "asset-specific lichen blend", "B": "worn root grain"},
        "provenance": "project-original deterministic tileable multiscale value-noise mask; no third-party source",
    }
    albedo_output = {
        "file": albedo_path.name,
        "sha256": sha256(albedo_path),
        "size_px": [BAKE_SIZE, BAKE_SIZE],
        "provenance": "GLTF-compatible linear-space blend of project-original bark albedo and the authored mask Green channel; packed into the Blender source",
        "runtime_embedded": True,
    }
    return {
        "asset_id": ASSET_ID,
        "asset": ASSET_NAME,
        "consumer": "W01 F12↔F13 spatial passage; paired copies share one local SpatialLinkFrame",
        "stage_only": True,
        "runtime_promoted": False,
        "scene_ready": False,
        "native_or_godot_import_verified": False,
        "collision_surface_generated_or_verified": False,
        "source_script": str(Path(__file__).resolve()),
        "source_script_sha256": sha256(Path(__file__).resolve()),
        "input_specs": {
            "asset_spec": str(spec_path.relative_to(root_path)),
            "asset_spec_sha256": sha256(spec_path),
            "level_passport": str(level_path.relative_to(root_path)),
            "level_passport_sha256": sha256(level_path),
            "bark_texture": str(bark_path.relative_to(root_path)),
            "bark_texture_sha256": sha256(bark_path),
            "bark_receipt": str(bark_receipt_path.relative_to(root_path)),
            "bark_receipt_sha256": sha256(bark_receipt_path),
            "bark_receipt_entry": bark_entry,
            "ground_manifest": GROUND_MANIFEST_INPUT,
            "ground_manifest_sha256": GROUND_MANIFEST_SHA256,
            "ground_source_sha256": GROUND_SOURCE_SHA256,
        },
        "coordinate_contract": {
            "source_local": "Godot X/Y/Z in metres; Blender source maps (X,-Z,Y)",
            "root_node": "A_HERO_ROOT_Turn",
            "imported_scale": 1.0,
            "godot_forward": "+Z",
            "walk_surface_y_m": "sampled from generated ground endpoint heights; zero at SpatialLinkFrame",
            "world_frame_yaw_default_deg": SPATIAL_LINK_WORLD_YAW_DEG,
            "world_frame_yaw_basis": "mean of F11→F12 and F13→F14 horizontal passport tangents",
        },
        "mesh": {
            "file_blend": f"{ASSET_NAME}.blend",
            "file_glb": f"{ASSET_NAME}.glb",
            "root_node": "A_HERO_ROOT_Turn",
            "vertex_count": metrics["vertex_count"],
            "triangle_count": metrics["triangle_count"],
            "mesh_objects": metrics["objects"],
            "godot_bounds_m": metrics["godot_bounds_m"],
            "unique_mask": mask_output,
            "baked_albedo": albedo_output,
            "reused_bark": {
                "file": str(bark_path.relative_to(root_path)),
                "sha256": sha256(bark_path),
                "repeat_m": ROOT_BARK_REPEAT_M,
                "source": str(bark_receipt_path.relative_to(root_path)) + "#textures.F03",
                "provenance": bark_entry["licence"],
            },
        },
        "spatial_link": {
            "frame_node": "SpatialLinkFrame",
            "frame_local_godot_xyz_m": list(SPATIAL_LINK_LOCAL_GODOT),
            "frame_local_yaw_deg": 0.0,
            "player_entry_node": "WalkEntry",
            "player_entry_local_godot_xyz_m": list(WALK_ENTRY_LOCAL_GODOT),
            "player_exit_node": "WalkExit",
            "player_exit_local_godot_xyz_m": list(WALK_EXIT_LOCAL_GODOT),
            "route_waypoints_godot_local_m": waypoints,
            "centerline_function": "x=-5*sin(pi*(z+8)/16)^2; y smoothly joins generated WalkEntry/WalkExit ground deltas to y=0 at SpatialLinkFrame; z in [-8,+8]",
            "minimum_sampled_turn_radius_m": min(curvature),
            "route_half_width_m": ROUTE_HALF_WIDTH_M,
            "route_headroom_m": ROUTE_HEADROOM_M,
            "pairing": "rootTransform = worldSpatialLinkFrame * inverse(local SpatialLinkFrame); apply reciprocal transform at the same local plane; retain local relative yaw and horizontal velocity",
            "walk_endpoint_world_positions_from_ground_manifest": {
                "WalkEntry": list(GROUND_ENTRY_WORLD_GODOT),
                "WalkExit": list(GROUND_EXIT_WORLD_GODOT),
            },
            "ground_manifest_input": GROUND_MANIFEST_INPUT,
            "ground_manifest_sha256": GROUND_MANIFEST_SHA256,
        },
        "geometry_safety": safety,
        "coverage_scope": "one opaque, physically walkable curved root passage module; not a complete W01 forest or encounter",
        "offline_previews": ["hero-root-turn-v2-entry.png", "hero-root-turn-v2-overview.png"],
        "verification_scope": {
            "source_generated": True,
            "node_names_checked_in_blender_scene": True,
            "mesh_metrics_checked": True,
            "sightline_and_clearance_sampled": True,
            "blender_rendered_entry_and_overview": True,
            "godot_import": "not run",
            "in_game_frame_mapping_and_physics": "not run",
            "art_author_review": "pending",
        },
    }


def main():
    args = parse_args()
    output_dir = args.output_dir.expanduser().resolve()
    root_path = project_root()
    runtime_root = (root_path / "game/assets/photoworlds").resolve()
    if output_dir == runtime_root or runtime_root in output_dir.parents:
        raise RuntimeError(f"Refusing source-stage output inside runtime assets: {output_dir}")
    if output_dir.exists():
        raise RuntimeError(f"Refusing to overwrite existing staging directory: {output_dir}")
    output_dir.mkdir(parents=True, exist_ok=False)
    _, ground_contract = load_ground_contract(args.ground_manifest)
    scene = configure_scene()
    root, material, bark_path, bark_receipt_path, bark_entry, mask_path, albedo_path = build_asset(root_path, output_dir)
    safety = verify_geometry(scene, root)
    entry_cam, overview_cam = add_preview_rig(scene)
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.image_settings.file_format = "PNG"
    add_preview_ground(scene)
    scene.render.filepath = str(output_dir / "hero-root-turn-v2-entry.png")
    scene.camera = entry_cam
    bpy.ops.render.render(write_still=True)
    scene.render.filepath = str(output_dir / "hero-root-turn-v2-overview.png")
    scene.camera = overview_cam
    bpy.ops.render.render(write_still=True)

    blend_path = output_dir / f"{ASSET_NAME}.blend"
    glb_path = output_dir / f"{ASSET_NAME}.glb"
    manifest_path = output_dir / f"{ASSET_NAME}.manifest.json"
    root.select_set(True)
    bpy.context.view_layer.objects.active = root
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    bpy.context.view_layer.objects.active = root
    scene.camera = overview_cam
    scene.render.filepath = "//"
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path), check_existing=False)
    bpy.ops.export_scene.gltf(
        filepath=str(glb_path), export_format="GLB", use_selection=True,
        export_yup=True, export_apply=True, export_texcoords=True,
        export_normals=True, export_tangents=True, export_materials="EXPORT",
        export_cameras=False, export_lights=False,
    )
    if not all(path.is_file() for path in (blend_path, glb_path, mask_path, albedo_path)):
        raise RuntimeError("Hero-root source export missed a required binary output")
    document = manifest(root_path, output_dir, root, safety, bark_path,
                        bark_receipt_path, bark_entry, mask_path, albedo_path)
    document["mesh"].update({
        "file_blend_sha256": sha256(blend_path),
        "file_glb_sha256": sha256(glb_path),
        "file_blend_bytes": blend_path.stat().st_size,
        "file_glb_bytes": glb_path.stat().st_size,
    })
    document["offline_preview_receipts"] = {
        name: {"sha256": sha256(output_dir / name), "bytes": (output_dir / name).stat().st_size}
        for name in document["offline_previews"]
    }
    manifest_path.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "output_dir": str(output_dir),
        "blend": str(blend_path),
        "glb": str(glb_path),
        "manifest": str(manifest_path),
        "mask": str(mask_path),
        "safety": safety,
        "mesh": document["mesh"],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
