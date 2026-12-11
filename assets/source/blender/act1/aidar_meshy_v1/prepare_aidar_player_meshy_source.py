"""Build the isolated Aidar first-person body from the approved Meshy source."""

from __future__ import annotations

import hashlib
import json
import math
import struct
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[5]
ASSET_DIR = Path(__file__).resolve().parent
SOURCE_GLB = ASSET_DIR / "meshy71-aidar-100k.glb"
RIG_TEMPLATE_GLB = ROOT / "game/assets/generated/urman_character_kit.glb"
OUTPUT_BLEND = ASSET_DIR / "aidar-meshy-player-body-v1.blend"
OUTPUT_GLB = ASSET_DIR / "aidar-meshy-player-body-v1.glb"
PREVIEW_DIR = ASSET_DIR / "renders-aidar-meshy-player-body-v1"
MANIFEST = ASSET_DIR / "aidar-meshy-player-body-v1.manifest.json"
BODY_PREFIX = "AidarPlayer"

# These are source-space cuts at visible garment seams in the imported, 1.903 m
# Meshy scan. The model's original vertices are retained; only face ownership is
# split. The trousers' pelvic center remains divided at their visible inseam.
GROUND_Z = -0.95176
BOOT_TOP_Z = -0.665
TROUSER_TOP_Z = 0.20
COAT_HEM_LOW_Z = -0.018
COAT_HEM_HIGH_Z = 0.075
BODY_CUT_HALF_WIDTH = 0.245
TORSO_TOP_SOURCE_Z = 0.59824  # output z=1.55 m, above the downward eye ray
GEOMETRIC_ADJACENCY_TOLERANCE_M = 0.00001
TORSO_HALF_WIDTH_PROFILE = (
    (COAT_HEM_LOW_Z, 0.205),
    (0.15, 0.230),
    (0.30, 0.240),
    (0.42, 0.240),
    (0.50, 0.230),
    (0.56, 0.195),
    (TORSO_TOP_SOURCE_Z, 0.160),
)
LOD1_RATIO = 0.25

PARTS = (
    "Body",
    "CoatHem",
    "TrouserLeft",
    "TrouserRight",
    "BootLeft",
    "BootRight",
)


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def embedded_basecolor(path: Path) -> bytes:
    data = path.read_bytes()
    magic, version, _ = struct.unpack_from("<III", data, 0)
    if magic != 0x46546C67 or version != 2:
        raise RuntimeError("Approved Meshy source is not a GLB 2 file.")
    json_bytes, chunk_type = struct.unpack_from("<II", data, 12)
    if chunk_type != 0x4E4F534A:
        raise RuntimeError("Meshy GLB does not start with its JSON chunk.")
    gltf = json.loads(data[20:20 + json_bytes])
    textures = gltf.get("textures", [])
    materials = gltf.get("materials", [])
    base_texture = materials[0]["pbrMetallicRoughness"]["baseColorTexture"]["index"]
    image_index = textures[base_texture]["source"]
    image_view = gltf["bufferViews"][gltf["images"][image_index]["bufferView"]]
    bin_header = 20 + json_bytes
    bin_length, bin_type = struct.unpack_from("<II", data, bin_header)
    if bin_type != 0x004E4942:
        raise RuntimeError("Meshy GLB is missing its embedded binary chunk.")
    image_start = bin_header + 8 + image_view.get("byteOffset", 0)
    return data[image_start:image_start + image_view["byteLength"]]


def load_raw_basecolor() -> bpy.types.Image:
    image_path = ASSET_DIR / ".aidar-meshy-basecolor.png"
    image_path.write_bytes(embedded_basecolor(SOURCE_GLB))
    image = bpy.data.images.load(str(image_path), check_existing=False)
    image.colorspace_settings.name = "Non-Color"
    return image


def pixels_for_faces(mesh: bpy.types.Mesh, image: bpy.types.Image) -> np.ndarray:
    uv_layer = mesh.uv_layers.active
    if uv_layer is None:
        raise RuntimeError("Meshy source lost its UV map.")
    width, height = image.size
    pixels = np.asarray(image.pixels[:], dtype=np.float32).reshape(height, width, 4)
    uv = np.asarray([tuple(item.uv) for item in uv_layer.data], dtype=np.float32)
    face_rgb = np.empty((len(mesh.polygons), 3), dtype=np.float32)
    for polygon in mesh.polygons:
        loops = np.asarray(polygon.loop_indices, dtype=np.int32)
        coords = uv[loops]
        px = np.clip(np.rint(coords[:, 0] * (width - 1)).astype(np.int32), 0, width - 1)
        py = np.clip(np.rint(coords[:, 1] * (height - 1)).astype(np.int32), 0, height - 1)
        face_rgb[polygon.index] = np.median(pixels[py, px, :3], axis=0)
    return face_rgb


def smoothstep(edge0: float, edge1: float, value: float) -> float:
    t = max(0.0, min(1.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def geometric_face_components(
    mesh: bpy.types.Mesh,
    matrix: object,
    tolerance: float,
    selected_faces: np.ndarray | None = None,
) -> tuple[np.ndarray, dict[str, int]]:
    """Classify adjacency by geometric positions without welding output data."""
    face_count = len(mesh.polygons)
    parent = list(range(face_count))
    rank = [0] * face_count
    tolerance_squared = tolerance * tolerance
    spatial: dict[tuple[int, int, int], list[tuple[tuple[float, float, float], int]]] = {}

    def find(face: int) -> int:
        while parent[face] != face:
            parent[face] = parent[parent[face]]
            face = parent[face]
        return face

    def union(left: int, right: int) -> None:
        left_root = find(left)
        right_root = find(right)
        if left_root == right_root:
            return
        if rank[left_root] < rank[right_root]:
            left_root, right_root = right_root, left_root
        parent[right_root] = left_root
        if rank[left_root] == rank[right_root]:
            rank[left_root] += 1

    neighbor_offsets = tuple(
        (dx, dy, dz)
        for dx in (-1, 0, 1)
        for dy in (-1, 0, 1)
        for dz in (-1, 0, 1)
    )
    world_points = [matrix @ vertex.co for vertex in mesh.vertices]
    for polygon in mesh.polygons:
        face_index = polygon.index
        if selected_faces is not None and not selected_faces[face_index]:
            continue
        for vertex_index in polygon.vertices:
            point = world_points[vertex_index]
            coordinates = (point.x, point.y, point.z)
            cell = tuple(math.floor(value / tolerance) for value in coordinates)
            matching = False
            for dx, dy, dz in neighbor_offsets:
                key = (cell[0] + dx, cell[1] + dy, cell[2] + dz)
                for existing, other_face in spatial.get(key, ()):
                    distance_squared = sum((coordinates[i] - existing[i]) ** 2 for i in range(3))
                    if distance_squared <= tolerance_squared:
                        union(face_index, other_face)
                        matching = True
            if not matching:
                spatial.setdefault(cell, []).append((coordinates, face_index))

    roots = [find(index) for index in range(face_count)
             if selected_faces is None or selected_faces[index]]
    component_sizes: dict[int, int] = {}
    for root in roots:
        component_sizes[root] = component_sizes.get(root, 0) + 1
    component_ids = np.asarray([find(index) for index in range(face_count)], dtype=np.int32)
    return component_ids, {
        "components": len(component_sizes),
        "largest_component_faces": max(component_sizes.values(), default=0),
        "smallest_component_faces": min(component_sizes.values(), default=0),
    }


def torso_half_width(z_values: np.ndarray) -> np.ndarray:
    profile_z = np.asarray([item[0] for item in TORSO_HALF_WIDTH_PROFILE], dtype=np.float32)
    profile_width = np.asarray([item[1] for item in TORSO_HALF_WIDTH_PROFILE], dtype=np.float32)
    return np.interp(z_values, profile_z, profile_width)


def make_piece(
    source: bpy.types.Object,
    selected_faces: list[int],
    name: str,
    bone_weights: dict[str, float],
    armature: bpy.types.Object,
) -> bpy.types.Object:
    source_mesh = source.data
    piece_mesh = bpy.data.meshes.new(f"{name}Mesh")
    piece_mesh.materials.clear()
    for material in source_mesh.materials:
        piece_mesh.materials.append(material)

    vertex_map: dict[int, int] = {}
    vertices: list[tuple[float, float, float]] = []
    faces: list[list[int]] = []
    source_loops: list[int] = []
    source_face_indices: list[int] = []
    for face_index in selected_faces:
        polygon = source_mesh.polygons[face_index]
        indices = []
        for vertex_index in polygon.vertices:
            if vertex_index not in vertex_map:
                point = source.matrix_world @ source_mesh.vertices[vertex_index].co
                vertex_map[vertex_index] = len(vertices)
                vertices.append((point.x, point.y, point.z - GROUND_Z))
            indices.append(vertex_map[vertex_index])
        faces.append(indices)
        source_loops.extend(polygon.loop_indices)
        source_face_indices.append(face_index)

    if not faces:
        raise RuntimeError(f"Semantic source split produced an empty part: {name}")
    piece_mesh.from_pydata(vertices, [], faces)
    piece_mesh.update()

    original_uv = source_mesh.uv_layers.active
    output_uv = piece_mesh.uv_layers.new(name=original_uv.name)
    for output_loop, source_loop in zip(output_uv.data, source_loops, strict=True):
        output_loop.uv = original_uv.data[source_loop].uv

    source_normals = [source_mesh.loops[index].normal for index in source_loops]
    try:
        piece_mesh.normals_split_custom_set(source_normals)
    except (AttributeError, RuntimeError, ValueError) as error:
        raise RuntimeError(f"Could not preserve imported split normals for {name}.") from error

    for output_polygon, source_index in zip(piece_mesh.polygons, source_face_indices, strict=True):
        source_polygon = source_mesh.polygons[source_index]
        output_polygon.use_smooth = source_polygon.use_smooth
        output_polygon.material_index = source_polygon.material_index

    obj = bpy.data.objects.new(name, piece_mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent = armature
    if name.endswith(("TrouserLeft", "TrouserRight")):
        side = "Left" if name.endswith("TrouserLeft") else "Right"
        side_bone = "Leg.L" if side == "Left" else "Leg.R"
        spine_group = obj.vertex_groups.new(name="Spine")
        leg_group = obj.vertex_groups.new(name=side_bone)
        for output_index, point in enumerate(vertices):
            # The source crotch/waist sits beside the existing 0.82 m hip joint.
            # The data is reweighted with the native runtime knee/ankle binds.
            spine = 1.0 - smoothstep(0.69, 0.88, point[2])
            leg = 1.0 - spine
            if spine > 0.0001:
                spine_group.add([output_index], spine, "REPLACE")
            if leg > 0.0001:
                leg_group.add([output_index], leg, "REPLACE")
    else:
        for bone_name, weight in bone_weights.items():
            group = obj.vertex_groups.new(name=bone_name)
            group.add(list(range(len(vertices))), weight, "REPLACE")

    modifier = obj.modifiers.new("AidarPlayerSourceRig", "ARMATURE")
    modifier.object = armature
    modifier.use_vertex_groups = True
    modifier.use_bone_envelopes = False
    obj["source_geometry_policy"] = "original Meshy faces, UV loops and split normals; semantic face split only"
    return obj


def duplicate_lod1(source: bpy.types.Object) -> bpy.types.Object:
    obj = source.copy()
    obj.data = source.data.copy()
    obj.name = source.name.replace("_LOD0", "_LOD1")
    bpy.context.scene.collection.objects.link(obj)
    armature_modifier = next(mod for mod in obj.modifiers if mod.type == "ARMATURE")
    modifier = obj.modifiers.new("AidarPlayerLOD1Decimation", "DECIMATE")
    modifier.ratio = LOD1_RATIO
    obj.modifiers.move(len(obj.modifiers) - 1, 0)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    obj.select_set(False)
    if not any(mod.type == "ARMATURE" for mod in obj.modifiers):
        raise RuntimeError(f"LOD1 lost its source armature binding: {obj.name}")
    obj["lod_source"] = source.name
    obj["lod_ratio"] = LOD1_RATIO
    return obj


def create_stage() -> None:
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1700
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.world = bpy.data.worlds.new("AidarMeshyPreviewWorld")
    scene.world.color = (0.035, 0.043, 0.05)

    material = bpy.data.materials.new("AidarMeshyPreviewGround")
    material.diffuse_color = (0.055, 0.063, 0.066, 1.0)
    material.use_nodes = True
    material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = material.diffuse_color
    material.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = 0.88
    floor = bpy.data.objects.new("AidarMeshyPreviewGround", bpy.data.meshes.new("AidarMeshyPreviewGroundMesh"))
    scene.collection.objects.link(floor)
    floor.data.from_pydata(((-20, -20, 0), (20, -20, 0), (20, 20, 0), (-20, 20, 0)), (), ((0, 1, 2, 3),))
    floor.data.materials.append(material)


def aim(obj: bpy.types.Object, target: Vector) -> None:
    obj.rotation_euler = (target - obj.location).to_track_quat("-Z", "Y").to_euler()


def area_light(name: str, location: tuple[float, float, float], power: float,
               size: float, target: Vector) -> None:
    data = bpy.data.lights.new(name, "AREA")
    data.energy = power
    data.shape = "DISK"
    data.size = size
    light = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(light)
    light.location = location
    aim(light, target)


def render_previews(body_meshes: list[bpy.types.Object]) -> dict[str, str]:
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    mesh0 = [obj for obj in body_meshes if obj.name.endswith("_LOD0")]
    for obj in scene.objects:
        if obj.type == "MESH" and obj.name.startswith(BODY_PREFIX + "_"):
            obj.hide_render = obj.name.endswith("_LOD1")
    points = [obj.matrix_world @ Vector(corner) for obj in mesh0 for corner in obj.bound_box]
    low = Vector(tuple(min(point[axis] for point in points) for axis in range(3)))
    high = Vector(tuple(max(point[axis] for point in points) for axis in range(3)))
    center = (low + high) * 0.5
    height = high.z - low.z
    stage = next(obj for obj in scene.objects if obj.name == "AidarMeshyPreviewGround")
    stage.location.z = 0
    area_light("AidarPlayerKey", (-3.2, -4.2, 4.5), 520, 3.6, center)
    area_light("AidarPlayerFill", (3.8, -2.0, 2.6), 240, 3.2, center)
    area_light("AidarPlayerRim", (0.2, 3.0, 3.9), 430, 2.7, center)

    outputs = {}
    external_view = PREVIEW_DIR / "aidar-body-external-view.png"
    if external_view.is_file():
        outputs[external_view.name] = sha256(external_view)
    cam_data = bpy.data.cameras.new("AidarMeshyPreviewCamera")
    cam = bpy.data.objects.new("AidarMeshyPreviewCamera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    cam_data.type = "ORTHO"
    cam_data.ortho_scale = max(1.9, height * 1.10)
    cam.location = (center.x + 2.4, center.y - 4.0, center.z + 0.28)
    aim(cam, center)
    path = PREVIEW_DIR / "aidar-standing-three-quarter.png"
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    outputs[path.name] = sha256(path)

    cam_data.type = "PERSP"
    cam_data.sensor_fit = "VERTICAL"
    cam_data.sensor_height = 24.0
    cam_data.clip_start = 0.05
    cam_data.lens = cam_data.sensor_height / (2.0 * math.tan(math.radians(75.0) / 2.0))
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    cam.location = (0.0, -0.24, 1.70)
    look_direction = Vector((0.0, -0.1391731, -0.9902681))
    aim(cam, cam.location + look_direction * 2.0)
    path = PREVIEW_DIR / "aidar-first-person-lookdown.png"
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    outputs[path.name] = sha256(path)

    scene.render.resolution_x = 1500
    scene.render.resolution_y = 1100
    path = PREVIEW_DIR / "aidar-boots-close.png"
    if path.is_file():
        outputs[path.name] = sha256(path)
    return outputs


def run() -> None:
    if bpy.app.version[:3] != (4, 5, 12):
        raise RuntimeError("Use the repository-pinned Blender 4.5.12 producer.")
    if not SOURCE_GLB.is_file() or not RIG_TEMPLATE_GLB.is_file():
        raise FileNotFoundError("Meshy source and existing character-kit rig template are required.")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(SOURCE_GLB))
    source = next((obj for obj in bpy.context.scene.objects
                   if obj.type == "MESH" and obj.name.startswith("output_unwrapped")), None)
    if source is None:
        raise RuntimeError("Meshy GLB import did not produce output_unwrapped.")
    if len(source.data.polygons) < 90_000 or not source.data.uv_layers:
        raise RuntimeError("Unexpected Meshy source geometry or missing clothing UVs.")

    source.data.calc_loop_triangles()
    source_vertex_count = len(source.data.vertices)
    source_triangle_count = sum(len(poly.vertices) - 2 for poly in source.data.polygons)
    source_world = source.matrix_world.copy()
    geometric_component_ids, geometric_adjacency = geometric_face_components(
        source.data, source_world, GEOMETRIC_ADJACENCY_TOLERANCE_M
    )
    source_centers = []
    for polygon in source.data.polygons:
        center = sum((source_world @ source.data.vertices[index].co for index in polygon.vertices), Vector()) / len(polygon.vertices)
        source_centers.append(center)
    source_centers_np = np.asarray([tuple(point) for point in source_centers], dtype=np.float32)

    image = load_raw_basecolor()
    face_rgb = pixels_for_faces(source.data, image)
    # The base-color atlas distinguishes earth-brown trousers from the
    # blue-gray jacket while leaving all source texture images untouched.
    r, g, b = face_rgb.T
    skin = (r > 0.48) & (g > 0.28) & ((r - g) > 0.055) & (g > (b - 0.035))
    pants_color = (r > 0.16) & (r < 0.56) & (g > b + 0.012) & (r > g + 0.012)
    z = source_centers_np[:, 2]
    x = source_centers_np[:, 0]
    y = source_centers_np[:, 1]
    trouser_region = pants_color & (z <= TROUSER_TOP_Z)
    trunk_half_width = torso_half_width(z)

    # Retain original jacket faces to the natural shoulder/neck cutoff. The
    # source-space profile removes head and arm geometry; no texture mask,
    # synthetic torso surface, UV projection, or component-size cutoff is used.
    removed = skin & (z < 0.16) & (np.abs(x) > 0.20)
    torso_region = (np.abs(x) < trunk_half_width) & (z <= TORSO_TOP_SOURCE_Z)
    body = torso_region & (z > COAT_HEM_HIGH_Z) & ~trouser_region
    hem = torso_region & ~trouser_region & (z >= COAT_HEM_LOW_Z) & (z <= COAT_HEM_HIGH_Z)
    trouser = (~removed) & trouser_region & (z > BOOT_TOP_Z)
    # The material mask misses a few dark seam triangles; keep the source cloth
    # continuous by assigning the remaining lower-leg surface by its real height.
    lower_fallback = (~removed) & (z > BOOT_TOP_Z) & (z < COAT_HEM_LOW_Z) & (np.abs(x) < 0.245) & ~body & ~hem
    trouser |= lower_fallback
    boots = (~removed) & (z <= BOOT_TOP_Z)

    # Dark hand triangles can pass the trouser colour mask. Remove only their
    # small disconnected outboard islands, never original inboard cloth seams.
    trouser_component_ids, _ = geometric_face_components(
        source.data, source_world, GEOMETRIC_ADJACENCY_TOLERANCE_M, trouser
    )
    discarded_islands = []
    for component in np.unique(trouser_component_ids[trouser]):
        faces = np.flatnonzero(trouser & (trouser_component_ids == component))
        if len(faces) > 32 or np.min(np.abs(x[faces])) <= 0.30:
            continue
        trouser[faces] = False
        discarded_islands.append({
            "faces": len(faces),
            "source_face_indices": faces.tolist(),
            "source_centroid_bounds_m": {
                "min": source_centers_np[faces].min(axis=0).tolist(),
                "max": source_centers_np[faces].max(axis=0).tolist(),
            },
        })

    assignments: dict[str, list[int]] = {
        "Body": np.flatnonzero(body).tolist(),
        "CoatHem": np.flatnonzero(hem).tolist(),
        "TrouserLeft": np.flatnonzero(trouser & (x <= 0)).tolist(),
        "TrouserRight": np.flatnonzero(trouser & (x > 0)).tolist(),
        "BootLeft": np.flatnonzero(boots & (x <= 0)).tolist(),
        "BootRight": np.flatnonzero(boots & (x > 0)).tolist(),
    }
    if any(not assignments[name] for name in PARTS):
        raise RuntimeError(f"The semantic split did not produce all six player meshes: { {k: len(v) for k,v in assignments.items()} }")
    if sum(len(value) for value in assignments.values()) > source_triangle_count:
        raise RuntimeError("Semantic split duplicated source faces across player parts.")

    bpy.ops.import_scene.gltf(filepath=str(RIG_TEMPLATE_GLB))
    template = bpy.data.objects.get("CouncilWitness_Rig")
    if template is None or template.type != "ARMATURE":
        raise RuntimeError("Current player gait rig template CouncilWitness_Rig was not found.")
    armature = template.copy()
    armature.data = template.data.copy()
    armature.name = f"{BODY_PREFIX}_Rig"
    armature.data.name = f"{BODY_PREFIX}_RigData"
    armature.location = (0, 0, 0)
    armature.rotation_euler = (0, 0, 0)
    armature.scale = (1, 1, 1)
    if armature.animation_data:
        armature.animation_data_clear()
    bpy.context.scene.collection.objects.link(armature)

    anchor = bpy.data.objects.new(f"{BODY_PREFIX}_Anchor", None)
    anchor.empty_display_type = "PLAIN_AXES"
    bpy.context.scene.collection.objects.link(anchor)

    # Keep only the imported source mesh, duplicated rig template, and anchor.
    for obj in list(bpy.context.scene.objects):
        if obj in (source, armature, anchor):
            continue
        if obj.name == "CouncilWitness_Rig" or obj.name == "CouncilWitness_Anchor" or obj.name == "output_unwrapped":
            continue
        if obj.type in {"MESH", "ARMATURE", "EMPTY", "LIGHT", "CAMERA"}:
            bpy.data.objects.remove(obj, do_unlink=True)
    # The NPC source rig's meshes are removed; its armature itself remains as a
    # local template but only the AidarPlayer copy is exported.
    original_armature = bpy.data.objects.get("CouncilWitness_Rig")
    if original_armature is not None:
        bpy.data.objects.remove(original_armature, do_unlink=True)
    original_anchor = bpy.data.objects.get("CouncilWitness_Anchor")
    if original_anchor is not None:
        bpy.data.objects.remove(original_anchor, do_unlink=True)

    source_objects: list[bpy.types.Object] = []
    for part in PARTS:
        bone_weights = {"Spine": 1.0} if part in {"Body", "CoatHem"} else {
            "Leg.L" if part.endswith("Left") else "Leg.R": 1.0
        }
        lod0 = make_piece(source, assignments[part], f"{BODY_PREFIX}_{part}_LOD0", bone_weights, armature)
        source_objects.append(lod0)
        source_objects.append(duplicate_lod1(lod0))

    # Remove the raw single mesh once its semantic meshes own the original UVs.
    bpy.data.objects.remove(source, do_unlink=True)
    if bpy.data.images.get(image.name) is not None:
        bpy.data.images.remove(image, do_unlink=True)
    sidecar = ASSET_DIR / ".aidar-meshy-basecolor.png"
    sidecar.unlink(missing_ok=True)

    create_stage()
    previews = render_previews(source_objects)
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    rig_bones = sorted(bone.name for bone in armature.data.bones)
    required_bones = {"Root", "Spine", "Leg.L", "Leg.R"}
    if not required_bones.issubset(rig_bones):
        raise RuntimeError(f"Template rig is missing required player bones: {sorted(required_bones - set(rig_bones))}")

    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT_BLEND))
    bpy.ops.object.select_all(action="DESELECT")
    for obj in source_objects:
        obj.select_set(True)
    armature.select_set(True)
    anchor.select_set(True)
    bpy.context.view_layer.objects.active = armature
    bpy.ops.export_scene.gltf(
        filepath=str(OUTPUT_GLB),
        export_format="GLB",
        use_selection=True,
        export_animations=False,
        export_skins=True,
        export_morph=False,
        export_apply=False,
        export_yup=True,
    )

    part_metrics = {}
    for obj in source_objects:
        if not obj.name.endswith("_LOD0"):
            continue
        part = obj.name.removeprefix(f"{BODY_PREFIX}_").removesuffix("_LOD0")
        source_faces = assignments[part]
        part_metrics[obj.name] = {
            "vertices": len(obj.data.vertices),
            "triangles": sum(len(poly.vertices) - 2 for poly in obj.data.polygons),
            "weighted_bones": sorted(group.name for group in obj.vertex_groups),
            "original_source_faces": len(source_faces),
            "source_geometric_components": int(np.unique(geometric_component_ids[source_faces]).size),
        }
    manifest = {
        "asset_id": "ACT1-AIDAR-MESHY-PLAYER-BODY-V1",
        "status": "root_approved_bounded_runtime_candidate; not_gameplay_or_final_art_accepted",
        "source_art_review": {
            "state": "root_approved_runtime_candidate_with_final_art_and_motion_open",
            "previous_candidate": "Rejected barrel/topcap reconstruction and nearest-face UV transfer; neither is present in this source candidate.",
            "current_geometry": "Body and CoatHem use complementary original Meshy torso/jacket faces, preserving per-corner UVs, split normals and source materials. Geometry outside the source-space trunk profile and above the natural shoulder/neck bound is omitted.",
            "next_step": "Verify the prepared 2K runtime sibling with native Godot import and the existing player gait/motion path; foot contact, controller feel and final author art acceptance remain open.",
            "runtime_use": "Root approved this original-torso candidate for runtime integration on 19 October; final art and gameplay acceptance remain open.",
        },
        "source": {
            "glb": SOURCE_GLB.name,
            "sha256": sha256(SOURCE_GLB),
            "mesh": "output_unwrapped",
            "original_vertices": source_vertex_count,
            "original_triangles": source_triangle_count,
            "height_m": 1.902683,
            "approved_reference": "input-aidar-v1.png",
            "approved_reference_sha256": "683528302b607c69ee80b3ff9775e98edc92672053461c57d0bb9ac3896d1715",
        },
        "rig_template": {
            "glb": str(RIG_TEMPLATE_GLB.relative_to(ROOT)),
            "source_prefix": "CouncilWitness",
            "export_prefix": BODY_PREFIX,
            "bones": rig_bones,
            "required_player_bones": sorted(required_bones),
            "root_to_ground_m": 0.0,
        },
        "source_geometry": {
            "method": "Original Meshy source faces split into semantic meshes. Body uses original jacket/torso faces above the hem through source z<=0.59824m (output z<=1.55m); CoatHem uses adjoining original faces at source z[-0.018,0.075]m. Both retain source UV corner values, split normals and material slots. Trouser/boot assignment logic is unchanged.",
            "discarded": "Original faces above the natural shoulder/neck bound or outside the interpolated anatomical trunk width profile; no synthetic torso surface, topcap, or UV projection is created.",
            "cuts_source_space_m": {
                "boot_top_z": BOOT_TOP_Z,
                "trouser_top_z": TROUSER_TOP_Z,
                "coat_hem_low_z": COAT_HEM_LOW_Z,
                "coat_hem_high_z": COAT_HEM_HIGH_Z,
                "torso_top_z": TORSO_TOP_SOURCE_Z,
                "torso_half_width_profile_z_x": [[z_value, width] for z_value, width in TORSO_HALF_WIDTH_PROFILE],
                "trouser_boot_half_width_x": BODY_CUT_HALF_WIDTH,
            },
            "geometric_adjacency": {
                "classification_tolerance_m": GEOMETRIC_ADJACENCY_TOLERANCE_M,
                **geometric_adjacency,
                "use": "Source-face connectivity classification only; no vertex welding or corner-attribute rewrite. Original garment faces are retained except disconnected trouser-mask islands of at most 32 faces entirely beyond |x|=0.30m, which are outboard hand fragments.",
            },
            "lod1_ratio": LOD1_RATIO,
            "discarded_outboard_hand_islands": discarded_islands,
            "discarded_outboard_hand_island_faces": sum(item["faces"] for item in discarded_islands),
            "parts_lod0": part_metrics,
            "semantic_source_faces_before_body_crop": sum(len(value) for value in assignments.values()),
            "output_lod0_triangles_after_crop": sum(item["triangles"] for item in part_metrics.values()),
        },
        "previews": previews,
        "preview_camera": {
            "reference_scene": "game/scenes/player/first_person_player.tscn",
            "reference_controller": "game/scripts/FirstPersonController.cs",
            "eye_height_m": 1.70,
            "forward_offset_from_body_m": 0.24,
            "downward_pitch_deg": -82.0,
            "godot_camera_forward_after_pitch": [0.0, -0.9902681, -0.1391731],
            "body_rotation_inverse_y_deg": 180.0,
            "body_local_forward_after_inverse": [0.0, -0.9902681, 0.1391731],
            "blender_axis_conversion": "Body/Godot (x,y,z) -> Blender (x,z,-y)",
            "blender_camera_aim_direction": [0.0, -0.1391731, -0.9902681],
            "vertical_fov_deg": 75.0,
            "horizontal_fov_deg": math.degrees(2.0 * math.atan((1600.0 / 900.0) * math.tan(math.radians(75.0) / 2.0))),
            "sensor_fit": "VERTICAL",
            "sensor_height_mm": 24.0,
            "lens_mm": 24.0 / (2.0 * math.tan(math.radians(75.0) / 2.0)),
            "near_clip_m": 0.05,
            "render_aspect": "16:9",
            "external_view_renamed": "aidar-body-external-view.png",
        },
        "output_glb": {"file": OUTPUT_GLB.name, "sha256": sha256(OUTPUT_GLB), "bytes": OUTPUT_GLB.stat().st_size},
        "output_blend": {"file": OUTPUT_BLEND.name, "sha256": sha256(OUTPUT_BLEND), "bytes": OUTPUT_BLEND.stat().st_size},
        "limits": [
            "Root approved a bounded runtime candidate; final author art and moving gameplay acceptance remain open.",
            "The upper torso boundary is an anatomical source-face cutoff near the shoulder/neck; judge its visible edge in the standing and actual-eye frames.",
            "No runtime prefix/path wiring or C# changes are included in this source producer.",
            "The existing rig with four required player bones Root/Spine/Leg.L/Leg.R is retained (the actual template has nine bones); runtime still owns knee/ankle creation, source trouser skinning and sole alignment.",
            "Blender previews verify the source silhouette/materials only; they do not verify the Godot import, moving walk cycle, foot contact, controller feel, or performance.",
            "The single source mesh is split by texture and source-space garment seams; the inseam and boot-top seam must be checked again under runtime gait before acceptance.",
            "The static Blender standing/lookdown previews show geometry and materials only; the in-engine gait and foot-contact review remains open.",
        ],
    }
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps({"output_glb": str(OUTPUT_GLB), "preview_dir": str(PREVIEW_DIR), "parts": part_metrics}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    run()
