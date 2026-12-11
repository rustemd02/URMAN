"""Import the pinned Meshy authorig and render actual Walking action samples."""

from collections import Counter
from datetime import datetime, timezone
from hashlib import sha256
import json
import math
from pathlib import Path
import struct

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
SOURCE = ROOT / "meshy71-rigged-all.glb"
EXPECTED_SOURCE_SHA256 = "3eb6d7522ed67a2fda347b607568828c420ad0f50642d00eeb586c01d20121aa"
BLEND_OUT = ROOT / "shurale_meshy_v3_rigged_all_source.blend"
VIEWS = ROOT / "views" / "rigged-all"
VIEWS.mkdir(parents=True, exist_ok=True)
MANIFEST_OUT = ROOT / "rigged-all-manifest.json"

# Matched full-character camera from the original v3 Blender review.
FULL_CAMERA = {
    "direction": (0.423573, -0.887486, 0.181531),
    "target": (-0.00041737, -0.00389291, 0.0003463),
    "ortho_scale": 2.093096,
    "resolution": (1100, 1500),
}
SAMPLE_PROGRESS = (0.0, 0.33, 0.67)


def file_sha256(path):
    digest = sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read_glb_json(path):
    with path.open("rb") as stream:
        header = stream.read(12)
        if len(header) != 12:
            raise RuntimeError("GLB header is truncated")
        magic, version, total_length = struct.unpack("<4sII", header)
        if magic != b"glTF" or version != 2:
            raise RuntimeError(f"Unsupported GLB header: magic={magic!r}, version={version}")
        if total_length != path.stat().st_size:
            raise RuntimeError("GLB header length differs from the pinned file size")
        while True:
            chunk_header = stream.read(8)
            if not chunk_header:
                break
            chunk_length, chunk_type = struct.unpack("<II", chunk_header)
            chunk = stream.read(chunk_length)
            if len(chunk) != chunk_length:
                raise RuntimeError("GLB chunk is truncated")
            if chunk_type == 0x4E4F534A:
                return json.loads(chunk.decode("utf-8").rstrip(" \t\r\n\x00"))
    raise RuntimeError("GLB has no JSON chunk")


def json_safe(value):
    if isinstance(value, (str, int, bool)) or value is None:
        return value
    if isinstance(value, float):
        return value if math.isfinite(value) else None
    if isinstance(value, Vector):
        return [json_safe(component) for component in value]
    if isinstance(value, (tuple, list)):
        return [json_safe(item) for item in value]
    if isinstance(value, dict):
        return {str(key): json_safe(item) for key, item in value.items()}
    return str(value)


def finite_vector(values):
    return all(math.isfinite(float(value)) for value in values)


def vec3(value):
    return [round(float(component), 8) for component in value]


def world_bounds(mesh_objects):
    points = [obj.matrix_world @ Vector(corner) for obj in mesh_objects for corner in obj.bound_box]
    if not points:
        raise RuntimeError("Imported GLB has no mesh bounds")
    minimum = Vector(min(point[index] for point in points) for index in range(3))
    maximum = Vector(max(point[index] for point in points) for index in range(3))
    return minimum, maximum, (minimum + maximum) * 0.5


def review_camera_axes():
    direction = Vector(FULL_CAMERA["direction"]).normalized()
    rotation = (-direction).to_track_quat("-Z", "Y")
    return rotation @ Vector((1.0, 0.0, 0.0)), rotation @ Vector((0.0, 1.0, 0.0))


def gltf_animation_records(gltf):
    accessors = gltf.get("accessors", [])
    nodes = gltf.get("nodes", [])
    records = []
    for animation in gltf.get("animations", []):
        input_ranges = []
        paths = Counter()
        targets = Counter()
        for sampler in animation.get("samplers", []):
            accessor = accessors[sampler["input"]]
            if accessor.get("min") and accessor.get("max"):
                input_ranges.append((float(accessor["min"][0]), float(accessor["max"][0])))
        for channel in animation.get("channels", []):
            target = channel.get("target", {})
            paths[target.get("path", "unknown")] += 1
            node_index = target.get("node")
            targets[nodes[node_index].get("name", str(node_index)) if node_index is not None else "<no-node>"] += 1
        minimum = min((item[0] for item in input_ranges), default=None)
        maximum = max((item[1] for item in input_ranges), default=None)
        records.append({
            "name": animation.get("name"),
            "sampler_count": len(animation.get("samplers", [])),
            "channel_count": len(animation.get("channels", [])),
            "duration_seconds_from_input_accessor_min_max": maximum - minimum if minimum is not None and maximum is not None else None,
            "input_time_range_seconds": [minimum, maximum] if minimum is not None and maximum is not None else None,
            "target_path_counts": dict(sorted(paths.items())),
            "target_node_counts": dict(sorted(targets.items())),
        })
    return records


def gltf_primitive_records(gltf):
    accessors = gltf.get("accessors", [])
    records = []
    for mesh_index, mesh in enumerate(gltf.get("meshes", [])):
        for primitive_index, primitive in enumerate(mesh.get("primitives", [])):
            attributes = {}
            for name, accessor_index in primitive.get("attributes", {}).items():
                accessor = accessors[accessor_index]
                attributes[name] = {
                    "accessor": accessor_index,
                    "count": accessor.get("count"),
                    "type": accessor.get("type"),
                    "componentType": accessor.get("componentType"),
                    "min": accessor.get("min"),
                    "max": accessor.get("max"),
                }
            records.append({
                "mesh_name": mesh.get("name"),
                "primitive_index": primitive_index,
                "material_index": primitive.get("material"),
                "attributes": attributes,
                "index_accessor": primitive.get("indices"),
                "morph_target_count": len(primitive.get("targets", [])),
            })
    return records


def material_record(material):
    record = {
        "name": material.name,
        "use_nodes": bool(material.use_nodes),
        "diffuse_color": [round(float(value), 6) for value in material.diffuse_color],
        "images": [],
    }
    if material.use_nodes and material.node_tree:
        for node in material.node_tree.nodes:
            if node.type == "BSDF_PRINCIPLED":
                record["principled"] = json_safe({
                    "base_color": list(node.inputs["Base Color"].default_value),
                    "metallic": float(node.inputs["Metallic"].default_value),
                    "roughness": float(node.inputs["Roughness"].default_value),
                })
            elif node.type == "TEX_IMAGE" and node.image:
                record["images"].append({
                    "name": node.image.name,
                    "filepath": node.image.filepath,
                    "packed": bool(node.image.packed_file),
                    "size": list(node.image.size),
                    "channels": int(node.image.channels),
                    "source": node.image.source,
                })
    return json_safe(record)


def mesh_uv_records(mesh):
    result = []
    for layer in mesh.uv_layers:
        values = [tuple(float(value) for value in loop.uv) for loop in layer.data]
        finite = [value for value in values if finite_vector(value)]
        result.append({
            "name": layer.name,
            "loop_values": len(values),
            "finite": len(finite) == len(values),
            "minimum": [min(value[axis] for value in finite) for axis in range(2)] if finite else None,
            "maximum": [max(value[axis] for value in finite) for axis in range(2)] if finite else None,
        })
    return result


def weight_record(mesh_object, armature):
    groups = {group.index: group.name for group in mesh_object.vertex_groups}
    bone_names = {bone.name for bone in armature.data.bones} if armature else set()
    influence_histogram = Counter()
    weight_sums = []
    max_weight = 0.0
    missing_group_assignments = 0
    for vertex in mesh_object.data.vertices:
        assignments = [(groups.get(item.group, f"<group:{item.group}>"), float(item.weight)) for item in vertex.groups if item.weight > 0.0]
        influence_histogram[len(assignments)] += 1
        total = sum(weight for _, weight in assignments)
        if assignments:
            weight_sums.append(total)
        max_weight = max(max_weight, max((weight for _, weight in assignments), default=0.0))
        if any(name not in bone_names for name, _ in assignments):
            missing_group_assignments += 1
    return {
        "vertex_group_count": len(groups),
        "vertex_count": len(mesh_object.data.vertices),
        "influence_count_histogram": {str(key): value for key, value in sorted(influence_histogram.items())},
        "vertices_without_influences": influence_histogram.get(0, 0),
        "maximum_influences_on_one_vertex": max(influence_histogram, default=0),
        "weight_sum_min": min(weight_sums) if weight_sums else None,
        "weight_sum_max": max(weight_sums) if weight_sums else None,
        "weight_sum_max_abs_error_from_one": max((abs(total - 1.0) for total in weight_sums), default=None),
        "max_single_weight": max_weight,
        "vertices_with_weights_to_non_bone_groups": missing_group_assignments,
    }


def source_mesh_record(mesh_object, armature):
    mesh = mesh_object.data
    mesh.calc_loop_triangles()
    object_minimum, object_maximum, _ = world_bounds([mesh_object])
    coordinates = [vertex.co[:] for vertex in mesh.vertices]
    finite_positions = all(finite_vector(coordinate) for coordinate in coordinates)
    normals = [loop.normal[:] for loop in mesh.loops]
    finite_normals = [normal for normal in normals if finite_vector(normal)]
    normal_lengths = [math.sqrt(sum(float(value) ** 2 for value in normal)) for normal in finite_normals]
    loop_triangles = []
    degenerate_count = 0
    min_area = None
    for triangle in mesh.loop_triangles:
        a, b, c = (mesh.vertices[index].co for index in triangle.vertices)
        area = 0.5 * (b - a).cross(c - a).length
        loop_triangles.append(area)
        min_area = area if min_area is None else min(min_area, area)
        if area <= 1e-12:
            degenerate_count += 1
    return {
        "object": mesh_object.name,
        "mesh": mesh.name,
        "vertex_count": len(mesh.vertices),
        "edge_count": len(mesh.edges),
        "face_count": len(mesh.polygons),
        "triangle_count": len(mesh.loop_triangles),
        "all_local_vertex_positions_finite": finite_positions,
        "all_imported_loop_normals_finite": len(finite_normals) == len(normals),
        "loop_normal_length_min": min(normal_lengths) if normal_lengths else None,
        "loop_normal_length_max": max(normal_lengths) if normal_lengths else None,
        "rest_source_degenerate_triangles_area_le_1e_minus_12_m2": degenerate_count,
        "rest_source_min_triangle_area_m2": min_area,
        "uv_layers": mesh_uv_records(mesh),
        "material_slots": [slot.material.name if slot.material else None for slot in mesh_object.material_slots],
        "vertex_weights": weight_record(mesh_object, armature),
        "armature_modifiers": [modifier.object.name if modifier.type == "ARMATURE" and modifier.object else None for modifier in mesh_object.modifiers if modifier.type == "ARMATURE"],
        "object_world_matrix": [[float(mesh_object.matrix_world[row][column]) for column in range(4)] for row in range(4)],
        "object_world_bounds_min": vec3(object_minimum),
        "object_world_bounds_max": vec3(object_maximum),
    }


def action_record(action):
    try:
        frame_range = [float(action.frame_range[0]), float(action.frame_range[1])]
    except (AttributeError, TypeError):
        frame_range = None
    try:
        curves = list(action.fcurves)
    except (AttributeError, TypeError, RuntimeError):
        curves = []
    return {
        "name": action.name,
        "frame_range": frame_range,
        "duration_frames": frame_range[1] - frame_range[0] if frame_range else None,
        "fcurve_count": len(curves),
        "keyframe_count": sum(len(curve.keyframe_points) for curve in curves),
        "users": action.users,
    }


def armature_record(armature):
    if armature is None:
        return None
    return {
        "object": armature.name,
        "armature_data": armature.data.name,
        "world_matrix": [[float(armature.matrix_world[row][column]) for column in range(4)] for row in range(4)],
        "bone_count": len(armature.data.bones),
        "bones": [
            {"name": bone.name, "parent": bone.parent.name if bone.parent else None, "deform": bool(bone.use_deform)}
            for bone in armature.data.bones
        ],
        "animation_data": {
            "active_action": armature.animation_data.action.name if armature.animation_data and armature.animation_data.action else None,
            "nla_tracks": [
                {"name": track.name, "mute": bool(track.mute), "strips": [strip.action.name if strip.action else None for strip in track.strips]}
                for track in armature.animation_data.nla_tracks
            ] if armature.animation_data else [],
        },
    }


def evaluated_mesh_metrics(mesh_object, scene, frame_float):
    frame = math.floor(frame_float)
    subframe = frame_float - frame
    scene.frame_set(frame, subframe=subframe)
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated_object = mesh_object.evaluated_get(depsgraph)
    evaluated_mesh = evaluated_object.to_mesh()
    try:
        evaluated_mesh.calc_loop_triangles()
        world_coordinates = [evaluated_object.matrix_world @ vertex.co for vertex in evaluated_mesh.vertices]
        finite_positions = all(finite_vector(coordinate) for coordinate in world_coordinates)
        minimum = Vector(min(point[axis] for point in world_coordinates) for axis in range(3))
        maximum = Vector(max(point[axis] for point in world_coordinates) for axis in range(3))
        extent = maximum - minimum
        right_axis, up_axis = review_camera_axes()
        projected_right = [point.dot(right_axis) for point in world_coordinates]
        projected_up = [point.dot(up_axis) for point in world_coordinates]
        degenerate_count = 0
        minimum_area = None
        for triangle in evaluated_mesh.loop_triangles:
            a, b, c = (world_coordinates[index] for index in triangle.vertices)
            area = 0.5 * (b - a).cross(c - a).length
            minimum_area = area if minimum_area is None else min(minimum_area, area)
            if area <= 1e-12:
                degenerate_count += 1
        return {
            "frame": round(float(frame_float), 6),
            "evaluated_vertices": len(evaluated_mesh.vertices),
            "evaluated_triangles": len(evaluated_mesh.loop_triangles),
            "all_positions_finite": finite_positions,
            "world_bounds_min": [round(float(value), 8) for value in minimum],
            "world_bounds_max": [round(float(value), 8) for value in maximum],
            "world_bounds_center": [round(float(value), 8) for value in (minimum + maximum) * 0.5],
            "world_dimensions": [round(float(value), 8) for value in extent],
            "review_camera_projected_horizontal_min_max": [round(min(projected_right), 8), round(max(projected_right), 8)],
            "review_camera_projected_vertical_min_max": [round(min(projected_up), 8), round(max(projected_up), 8)],
            "degenerate_triangles_area_le_1e_minus_12_m2": degenerate_count,
            "minimum_triangle_area_m2": minimum_area,
            "collapsed_bounds": min(extent) <= 1e-6,
        }
    finally:
        evaluated_object.to_mesh_clear()


def pose_bone_world_head(armature, bone_name):
    pose_bone = armature.pose.bones.get(bone_name)
    if pose_bone is None:
        return None
    return armature.matrix_world @ pose_bone.matrix @ Vector((0.0, 0.0, 0.0))


def render_frame(scene, camera, mesh_object, filename, progress, frame_float):
    direction = Vector(FULL_CAMERA["direction"]).normalized()
    target = Vector(FULL_CAMERA["target"])
    camera.location = target + direction * 8.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = FULL_CAMERA["ortho_scale"]
    scene.render.resolution_x, scene.render.resolution_y = FULL_CAMERA["resolution"]
    scene.render.filepath = str(VIEWS / filename)
    metrics = evaluated_mesh_metrics(mesh_object, scene, frame_float)
    bpy.ops.render.render(write_still=True)
    return {
        "path": (VIEWS / filename).relative_to(ROOT).as_posix(),
        "sha256": file_sha256(VIEWS / filename),
        "progress": progress,
        "frame": round(frame_float, 6),
        "camera_direction": [round(float(value), 6) for value in direction],
        "camera_target": [round(float(value), 8) for value in target],
        "ortho_scale": FULL_CAMERA["ortho_scale"],
        "resolution": list(FULL_CAMERA["resolution"]),
        "evaluated_mesh": metrics,
    }


if file_sha256(SOURCE) != EXPECTED_SOURCE_SHA256:
    raise RuntimeError("Pinned Meshy rigged GLB SHA changed")
gltf = read_glb_json(SOURCE)
gltf_animations = gltf_animation_records(gltf)
walk_meta = next((item for item in gltf_animations if (item["name"] or "").casefold() in {"walk", "walking"}), None)
if walk_meta is None:
    raise RuntimeError(f"No actual Walk/Walking animation in GLB; found {[item['name'] for item in gltf_animations]}")

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(SOURCE))
source_objects = list(bpy.context.scene.objects)
mesh_objects = [obj for obj in source_objects if obj.type == "MESH"]
armatures = [obj for obj in source_objects if obj.type == "ARMATURE"]
if not mesh_objects or not armatures:
    raise RuntimeError(f"GLB import missing mesh or armature: meshes={len(mesh_objects)}, armatures={len(armatures)}")
armature = armatures[0]
mesh_object = max(mesh_objects, key=lambda obj: len(obj.data.vertices))

actions = list(bpy.data.actions)
walk_action_candidates = [
    action for action in actions
    if (action.name.casefold() == walk_meta["name"].casefold())
    or action.name.casefold().startswith(walk_meta["name"].casefold() + "|")
    or action.name.casefold().startswith(walk_meta["name"].casefold() + "_")
]
if not walk_action_candidates:
    walk_action_candidates = [action for action in actions if "walk" in action.name.casefold() and "carpet" not in action.name.casefold()]
if not walk_action_candidates:
    raise RuntimeError(f"GLB contains {walk_meta['name']} but Blender importer produced no matching action; actions={[action.name for action in actions]}")
walk_action = max(walk_action_candidates, key=lambda action: (len(getattr(action, "fcurves", [])), action.users))

scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.render.image_settings.color_depth = "8"
scene.render.film_transparent = False
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"
scene.view_settings.exposure = 0.0
scene.render.resolution_percentage = 100
if scene.world is None:
    scene.world = bpy.data.worlds.new("Rigged-all neutral review world")
scene.world.use_nodes = True
background = scene.world.node_tree.nodes.get("Background")
background.inputs["Color"].default_value = (0.11, 0.12, 0.13, 1.0)
background.inputs["Strength"].default_value = 0.16

review_clay = bpy.data.materials.new("RIGGED-ALL REVIEW ONLY | neutral gray clay override")
review_clay.use_nodes = True
review_clay.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (0.30, 0.31, 0.32, 1.0)
review_clay.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = 0.86
scene.view_layers[0].material_override = review_clay

animation_data = armature.animation_data_create()
animation_data.use_nla = False
animation_data.action = walk_action
if hasattr(animation_data, "action_slot") and hasattr(walk_action, "slots") and len(walk_action.slots) == 1:
    animation_data.action_slot = walk_action.slots[0]
for track in animation_data.nla_tracks:
    track.mute = True

action_frame_range = [float(walk_action.frame_range[0]), float(walk_action.frame_range[1])]
if action_frame_range[1] <= action_frame_range[0]:
    raise RuntimeError(f"Walk action has empty frame range: {action_frame_range}")
scene.frame_start = math.floor(action_frame_range[0])
scene.frame_end = math.ceil(action_frame_range[1])
start_metrics = evaluated_mesh_metrics(mesh_object, scene, action_frame_range[0])
minimum = Vector(start_metrics["world_bounds_min"])
maximum = Vector(start_metrics["world_bounds_max"])
center = (minimum + maximum) * 0.5
extent = maximum - minimum
if min(extent) <= 0 or not finite_vector(extent):
    raise RuntimeError(f"Invalid evaluated actor mesh bounds at Walk start: {minimum}, {maximum}")
framing_metrics = {0.0: start_metrics}
sample_frame_floats = {}
for progress in SAMPLE_PROGRESS:
    frame_float = action_frame_range[0] + (action_frame_range[1] - action_frame_range[0]) * progress
    sample_frame_floats[progress] = frame_float
    if progress != 0.0:
        framing_metrics[progress] = evaluated_mesh_metrics(mesh_object, scene, frame_float)
right_axis, up_axis = review_camera_axes()
horizontal_bounds = [metric["review_camera_projected_horizontal_min_max"] for metric in framing_metrics.values()]
vertical_bounds = [metric["review_camera_projected_vertical_min_max"] for metric in framing_metrics.values()]
projected_horizontal = (min(bounds[0] for bounds in horizontal_bounds), max(bounds[1] for bounds in horizontal_bounds))
projected_vertical = (min(bounds[0] for bounds in vertical_bounds), max(bounds[1] for bounds in vertical_bounds))
camera_target = center + right_axis * ((sum(projected_horizontal) * 0.5) - center.dot(right_axis))
camera_target += up_axis * ((sum(projected_vertical) * 0.5) - camera_target.dot(up_axis))
FULL_CAMERA["target"] = tuple(float(value) for value in camera_target)

setup = bpy.data.collections.new("RIGGED ALL SOURCE REVIEW | cameras and lights only")
scene.collection.children.link(setup)
camera_data = bpy.data.cameras.new("Rigged-all matched review camera")
camera = bpy.data.objects.new("Rigged-all matched review camera", camera_data)
setup.objects.link(camera)
camera_data.type = "ORTHO"
camera_data.lens = 50
camera_data.dof.use_dof = False
scene.camera = camera
scene.render.resolution_x, scene.render.resolution_y = FULL_CAMERA["resolution"]
camera_data.ortho_scale = FULL_CAMERA["ortho_scale"]
camera_frame = camera_data.view_frame(scene=scene)
camera_frame_height = max(point.y for point in camera_frame) - min(point.y for point in camera_frame)
actor_projected_height = projected_vertical[1] - projected_vertical[0]
if camera_frame_height <= 0 or actor_projected_height <= 0:
    raise RuntimeError(f"Invalid orthographic framing dimensions: frame={camera_frame_height}, actor={actor_projected_height}")
FULL_CAMERA["ortho_scale"] *= actor_projected_height / camera_frame_height * 1.14
radius = max(extent.length, 1.0)
for name, offset, power, size in (
    ("Rigged-all neutral key", (-radius, -radius * 1.3, radius * 1.1), 90, radius * 0.85),
    ("Rigged-all neutral fill", (radius * 1.2, -radius * 0.65, radius * 0.3), 45, radius * 1.1),
    ("Rigged-all neutral rim", (radius * 0.25, radius * 1.15, radius * 0.9), 80, radius * 0.75),
):
    light_data = bpy.data.lights.new(name, type="AREA")
    light_data.energy = power
    light_data.shape = "DISK"
    light_data.size = size
    light = bpy.data.objects.new(name, light_data)
    setup.objects.link(light)
    light.location = center + Vector(offset)
    light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()

clips = {}
sample_frames = {}
for progress in SAMPLE_PROGRESS:
    frame_float = sample_frame_floats[progress]
    filename = f"walking-{int(round(progress * 100)):03d}-full.png"
    clips[filename] = render_frame(scene, camera, mesh_object, filename, progress, frame_float)
    sample_frames[progress] = frame_float

# Close the camera on the hand/shoulder pair that swings closest to centerline
# at 33% of Walk; the choice is based on this actual evaluated pose.
focus_progress = 0.33
focus_frame = action_frame_range[0] + (action_frame_range[1] - action_frame_range[0]) * focus_progress
scene.frame_set(math.floor(focus_frame), subframe=focus_frame - math.floor(focus_frame))
bpy.context.view_layer.update()
shoulder_hand_candidates = []
for side in ("Left", "Right"):
    shoulder = pose_bone_world_head(armature, f"mixamorig:{side}Shoulder")
    hand = pose_bone_world_head(armature, f"mixamorig:{side}Hand")
    if shoulder is not None and hand is not None:
        shoulder_hand_candidates.append((abs(hand.x - center.x), side, shoulder, hand))
if not shoulder_hand_candidates:
    for side in ("Left", "Right"):
        shoulder = pose_bone_world_head(armature, f"mixamorig:{side}Arm")
        hand = pose_bone_world_head(armature, f"mixamorig:{side}Hand")
        if shoulder is not None and hand is not None:
            shoulder_hand_candidates.append((abs(hand.x - center.x), side, shoulder, hand))
if not shoulder_hand_candidates:
    raise RuntimeError("Could not locate an imported shoulder/hand bone pair for the requested close view")
_, focus_side, shoulder_point, hand_point = min(shoulder_hand_candidates, key=lambda item: item[0])
close_target = (shoulder_point + hand_point) * 0.5
arm_span = (hand_point - shoulder_point).length
close_scale = max(1.15, arm_span * 1.45)
close_direction = Vector((0.0, -1.0, 0.0))
camera.location = close_target + close_direction * 8.0
camera.rotation_euler = (-close_direction).to_track_quat("-Z", "Y").to_euler()
camera.data.ortho_scale = close_scale
scene.render.resolution_x = 1200
scene.render.resolution_y = 1200
close_filename = f"walking-033-{focus_side.lower()}-hand-shoulder.png"
scene.render.filepath = str(VIEWS / close_filename)
close_mesh_metrics = evaluated_mesh_metrics(mesh_object, scene, focus_frame)
bpy.ops.render.render(write_still=True)
clips[close_filename] = {
    "path": (VIEWS / close_filename).relative_to(ROOT).as_posix(),
    "sha256": file_sha256(VIEWS / close_filename),
    "progress": focus_progress,
    "frame": round(focus_frame, 6),
    "focus_side": focus_side,
    "shoulder_world": [round(float(value), 8) for value in shoulder_point],
    "hand_world": [round(float(value), 8) for value in hand_point],
    "target": [round(float(value), 8) for value in close_target],
    "ortho_scale": round(close_scale, 8),
    "resolution": [1200, 1200],
    "evaluated_mesh": close_mesh_metrics,
}

frame_metrics = []
for progress, frame_float in sample_frames.items():
    frame = math.floor(frame_float)
    scene.frame_set(frame, subframe=frame_float - frame)
    bpy.context.view_layer.update()
    hips = armature.pose.bones.get("mixamorig:Hips")
    frame_metrics.append({
        "progress": progress,
        "frame": round(frame_float, 6),
        "hips_world_position": [round(float(value), 8) for value in (armature.matrix_world @ hips.matrix).translation] if hips else None,
        "evaluated_mesh": clips[f"walking-{int(round(progress * 100)):03d}-full.png"]["evaluated_mesh"],
    })

mesh_records = [source_mesh_record(obj, armature) for obj in mesh_objects]
non_actor_mesh_records = []
for obj in mesh_objects:
    if obj == mesh_object:
        continue
    obj.data.calc_loop_triangles()
    object_minimum, object_maximum, _ = world_bounds([obj])
    non_actor_mesh_records.append({
        "object": obj.name,
        "mesh": obj.data.name,
        "role": "separate imported mesh; excluded from skinned actor bounds and full-body camera framing",
        "render_visible": not obj.hide_render,
        "viewport_visible": obj.visible_get(),
        "parent": obj.parent.name if obj.parent else None,
        "world_bounds_min": vec3(object_minimum),
        "world_bounds_max": vec3(object_maximum),
        "world_dimensions": vec3(object_maximum - object_minimum),
        "vertex_count": len(obj.data.vertices),
        "triangle_count": len(obj.data.loop_triangles),
        "vertex_group_count": len(obj.vertex_groups),
        "armature_modifiers": [modifier.object.name if modifier.type == "ARMATURE" and modifier.object else None for modifier in obj.modifiers if modifier.type == "ARMATURE"],
    })
gltf_node_records = [
    {"index": index, "name": node.get("name"), "mesh_index": node.get("mesh"), "skin_index": node.get("skin"), "children": node.get("children", [])}
    for index, node in enumerate(gltf.get("nodes", []))
]
source_summary = {
    "object_type_counts": {kind: sum(1 for obj in source_objects if obj.type == kind) for kind in sorted({obj.type for obj in source_objects})},
    "mesh_objects": [obj.name for obj in mesh_objects],
    "skinned_actor_mesh": mesh_object.name,
    "separate_imported_meshes": non_actor_mesh_records,
    "armature_objects": [obj.name for obj in armatures],
    "action_names": [action.name for action in actions],
}
action_records = [action_record(action) for action in actions]
armature_info = armature_record(armature)

# Leave the source review file at the first Walk sample with imported action data intact.
start_frame = math.floor(action_frame_range[0])
scene.frame_set(start_frame, subframe=action_frame_range[0] - start_frame)
bpy.context.view_layer.update()
for image in bpy.data.images:
    if image.source == "FILE" and image.packed_file is None:
        try:
            image.pack()
        except RuntimeError:
            pass
bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))

manifest = {
    "schema_version": 1,
    "artifact": "Shurale Meshy v3 rigged GLB source import and Walk motion evidence",
    "status": "source-only review of pinned authorig GLB; no canonical promotion, retargeting, sculpt, or source mesh repair",
    "created_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
    "source": {
        "path": SOURCE.name,
        "sha256": file_sha256(SOURCE),
        "bytes": SOURCE.stat().st_size,
        "blender_glb_generator": gltf.get("asset", {}).get("generator"),
        "modifications_to_source_glb": False,
        "task_note": "This import/render task did not invoke Meshy or spend credits. Root observed the upstream UI animation additions; this report lists the actual names and channels present in the downloaded GLB.",
    },
    "import": {
        "blender_version": bpy.app.version_string,
        "blender_build_hash": bpy.app.build_hash.decode("ascii") if isinstance(bpy.app.build_hash, bytes) else bpy.app.build_hash,
        "method": "Blender glTF importer; source geometry/material/UV/weights/actions are read from the imported GLB. Only a view-layer clay override and review camera/lights were added to the source review scene.",
        "review_material_override": {
            "name": review_clay.name,
            "scope": "Cycles view-layer material override only; not assigned to source mesh slots",
            "base_color": [0.30, 0.31, 0.32, 1.0],
            "roughness": 0.86,
            "cycles_samples": scene.cycles.samples,
            "denoising": scene.cycles.use_denoising,
        },
        "gltf_json_top_level_keys": sorted(gltf.keys()),
        "source_scene_content": source_summary,
        "gltf_nodes": gltf_node_records,
        "gltf_mesh_names": [mesh.get("name") for mesh in gltf.get("meshes", [])],
        "gltf_primitive_attributes": gltf_primitive_records(gltf),
        "gltf_skins": [{"name": skin.get("name"), "joint_count": len(skin.get("joints", [])), "skeleton_node": skin.get("skeleton")} for skin in gltf.get("skins", [])],
        "blender_armature": armature_info,
        "blender_actions": action_records,
        "source_blend": {"path": BLEND_OUT.name, "sha256": file_sha256(BLEND_OUT), "bytes": BLEND_OUT.stat().st_size},
    },
    "animation_review": {
        "gltf_clips": gltf_animations,
        "selected_gltf_clip": walk_meta,
        "selected_blender_action": action_record(walk_action),
        "sample_progress": list(SAMPLE_PROGRESS),
        "action_frame_range": action_frame_range,
        "selected_blender_action_slot": getattr(animation_data, "action_slot", None).identifier if getattr(animation_data, "action_slot", None) else None,
        "nla_tracks_muted_for_isolated_action_sampling": [track.name for track in animation_data.nla_tracks if track.mute],
        "frame_metrics": frame_metrics,
        "rendered_views": clips,
        "web_viewport_note": "Root separately reported viewing two moving phases and orbit in the Web viewer. These Blender renders independently sample imported GLB animation data; they do not claim a Godot/runtime integration test.",
    },
    "geometry": {
        "actor_bounds_scope": "evaluated skinned low_poly_unwrapped mesh only at first Walking action sample; separate imported meshes are reported individually and excluded from actor height/framing",
        "meshes": mesh_records,
        "actor_rest_world_bounds_min": [round(float(value), 8) for value in minimum],
        "actor_rest_world_bounds_max": [round(float(value), 8) for value in maximum],
        "actor_rest_world_dimensions": [round(float(value), 8) for value in extent],
        "actor_rest_height_m": float(extent.z),
        "first_walk_sample_actor_metrics": start_metrics,
        "review_camera_fit": {
            "method": "preserve the original v3 three-quarter direction and resolution; center the union of actual evaluated actor projections at Walk 0/33/67 percent, then set orthographic scale to that projected height with 14 percent margin using Blender camera view_frame dimensions",
            "sample_progress": list(SAMPLE_PROGRESS),
            "projected_horizontal_min_max": [round(projected_horizontal[0], 8), round(projected_horizontal[1], 8)],
            "projected_vertical_min_max": [round(projected_vertical[0], 8), round(projected_vertical[1], 8)],
            "camera_frame_height_before_fit_m": camera_frame_height,
            "actor_projected_height_m": actor_projected_height,
            "final_camera_target": [round(float(value), 8) for value in FULL_CAMERA["target"]],
            "final_ortho_scale": FULL_CAMERA["ortho_scale"],
        },
        "finite_and_collapse_thresholds": {
            "position_finite": "all imported local coordinates and evaluated world coordinates finite",
            "degenerate_triangle_area_threshold_m2": 1e-12,
            "collapsed_bounds_threshold_m": 1e-6,
        },
    },
    "limitations": [
        "The rig is the Meshy all-added auto-rig as exported; no remapping to the frozen Shurale 53-bone rig was performed.",
        "Rendered movement frames are offline Blender evaluations of the imported Walking action, not a Godot runtime or gameplay validation.",
        "The source GLB's actual animation names are recorded verbatim; UI display labels may differ.",
    ],
}
MANIFEST_OUT.write_text(json.dumps(json_safe(manifest), indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print("MESHY_RIGGED_SOURCE=" + json.dumps({"sha256": manifest["source"]["sha256"], "bytes": manifest["source"]["bytes"], "gltf_clips": [item["name"] for item in gltf_animations], "selected_action": walk_action.name}, separators=(",", ":")))
print("MESHY_RIGGED_SCENE=" + json.dumps(source_summary, separators=(",", ":")))
print("MESHY_RIGGED_BLEND=" + str(BLEND_OUT))
print("MESHY_RIGGED_MANIFEST=" + str(MANIFEST_OUT))
for name, record in clips.items():
    print(f"MESHY_RIGGED_VIEW={record['path']} sha256={record['sha256']}")
