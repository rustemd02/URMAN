"""Fit the pinned Meshy remesh face onto the frozen Shurale hold actor."""

from collections import Counter
from datetime import datetime, timezone
from hashlib import sha256
import json
import math
from pathlib import Path
import struct
import sys
import warnings

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree


ROOT = Path(__file__).resolve().parent
PROJECT_ROOT = next(parent for parent in ROOT.parents if (parent / "game").is_dir())
FACE_ROOT = ROOT.parent
TARGET_GLB = FACE_ROOT.parent / "runtime-motion" / "shurale_meshy_v3_motion_candidate.glb"
DONOR_GLB = FACE_ROOT / "meshy71-face-redesign-remesh-100k.glb"
DONOR_MANIFEST = FACE_ROOT / "remesh-100k" / "manifest.json"
HIGH_SOURCE_MANIFEST = FACE_ROOT / "manifest.json"
OUTPUT_GLB = ROOT / "shurale_meshy_v3_face_fit_v1.glb"
OUTPUT_BLEND = ROOT / "shurale_meshy_v3_face_fit_v1.blend"
OUTPUT_MANIFEST = ROOT / "manifest.json"
VIEW_DIR = ROOT / "views"
VIEW_DIR.mkdir(parents=True, exist_ok=True)

EXPECTED_TARGET_SHA256 = "a26f4f786484f2946e6ed47b1bef30003487cb40e0c02cc8abb8480932ea49bb"
EXPECTED_DONOR_SHA256 = "a7f3dc948440a6169d4c223201882cce6e3084b3ff1546e54fcaf3735102e162"
EXPECTED_CLIPS = ("work", "noticed", "gesture", "speak", "yield", "step", "idle")
EXPECTED_BONES = 66
GLTF_TRANSFORM_ROUNDTRIP_TOLERANCE = 2e-5
ROOT_NAME = "ShuraleRoot"
RIG_NAME = "ShuraleRig"
LOD0_NAME = "ShuraleBody_LOD0"
LOD1_NAME = "ShuraleBody_LOD1"
BRANCH_NAME = "ShuraleWorkBranch"
ARMATURE_NAME = "ShuraleRig"
DONOR_OBJECT_NAME = "output_unwrapped"
DONOR_MATERIAL_NAME = "BakedMaterial"
DONOR_SOURCE_ANCHOR = Vector((-0.00146103, 0.012988, 0.46538147))
DONOR_SOURCE_CUT_Z = 0.10
NECK_TRANSITION_M = 0.075
EXPECTED_GODOT_PIVOTS = {
    "mixamorig:Neck": Vector((-0.004590, 1.905334, 0.077068)),
    "mixamorig:Head": Vector((-0.004590, 2.074105, 0.044922)),
}
FULL_DIRECTION = Vector((-0.423573, 0.887486, 0.181531)).normalized()


def file_sha256(path):
    digest = sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def json_safe(value):
    if isinstance(value, (str, int, bool)) or value is None:
        return value
    if isinstance(value, float):
        return value if math.isfinite(value) else None
    if isinstance(value, Vector):
        return [json_safe(component) for component in value]
    if isinstance(value, Matrix):
        return [[json_safe(component) for component in row] for row in value]
    if isinstance(value, (tuple, list)):
        return [json_safe(item) for item in value]
    if isinstance(value, dict):
        return {str(key): json_safe(item) for key, item in value.items()}
    return str(value)


def vec3(value):
    return [round(float(component), 8) for component in value]


def finite_vector(value):
    return all(math.isfinite(float(component)) for component in value)


def read_glb(path):
    data = path.read_bytes()
    if len(data) < 20:
        raise RuntimeError(f"GLB is truncated: {path}")
    magic, version, declared_length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF" or version != 2 or declared_length != len(data):
        raise RuntimeError(f"GLB header/length is invalid: {path}")
    offset = 12
    document = None
    binary = b""
    while offset < len(data):
        length, chunk_type = struct.unpack_from("<II", data, offset)
        offset += 8
        chunk = data[offset:offset + length]
        if len(chunk) != length:
            raise RuntimeError(f"GLB chunk is truncated: {path}")
        offset += length
        if chunk_type == 0x4E4F534A:
            document = json.loads(chunk.rstrip(b"\x00 \t\r\n"))
        elif chunk_type == 0x004E4942:
            binary = chunk
    if document is None:
        raise RuntimeError(f"GLB has no JSON chunk: {path}")
    return document, binary


def finite_float_accessors(document, binary):
    widths = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4,
              "MAT2": 4, "MAT3": 9, "MAT4": 16}
    inspected = []
    nonfinite = []
    for accessor_index, accessor in enumerate(document.get("accessors", [])):
        if accessor.get("componentType") != 5126 or "bufferView" not in accessor:
            continue
        width = widths[accessor["type"]]
        view = document["bufferViews"][accessor["bufferView"]]
        stride = view.get("byteStride", width * 4)
        offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        bad_count = 0
        for item in range(accessor["count"]):
            values = struct.unpack_from("<" + "f" * width, binary, offset + item * stride)
            bad_count += sum(1 for value in values if not math.isfinite(value))
        inspected.append({"index": accessor_index, "type": accessor["type"], "count": accessor["count"]})
        if bad_count:
            nonfinite.append({"index": accessor_index, "bad_values": bad_count})
    if nonfinite:
        raise RuntimeError(f"GLB has non-finite float accessors: {nonfinite}")
    return {"float_accessor_count": len(inspected), "non_finite_float_values": 0}


def gltf_structure(document, binary):
    names = [node.get("name") for node in document.get("nodes", [])]
    node_by_name = {node.get("name"): node for node in document.get("nodes", [])}
    parent_by_index = {child: node.get("name") for node in document.get("nodes", [])
                       for child in node.get("children", [])}
    animation_names = [animation.get("name") for animation in document.get("animations", [])]
    skin_joint_counts = [len(skin.get("joints", [])) for skin in document.get("skins", [])]
    required = {ROOT_NAME, RIG_NAME, LOD0_NAME, LOD1_NAME, BRANCH_NAME}
    missing = sorted(required - set(names))
    if missing:
        raise RuntimeError(f"GLB misses required actor nodes: {missing}")
    if len(animation_names) != len(EXPECTED_CLIPS) or set(animation_names) != set(EXPECTED_CLIPS):
        raise RuntimeError(f"GLB clip names differ from the seven-clip contract: {animation_names}")
    if not skin_joint_counts or any(count != EXPECTED_BONES for count in skin_joint_counts):
        raise RuntimeError(f"GLB skin joint counts differ from {EXPECTED_BONES}: {skin_joint_counts}")
    if parent_by_index.get(names.index(BRANCH_NAME)) != "mixamorig:LeftHand":
        raise RuntimeError("Work branch no longer has the left-hand bone parent")
    root = node_by_name[ROOT_NAME]
    if root.get("translation", [0.0, 0.0, 0.0]) != [0.0, 0.0, 0.0]:
        raise RuntimeError(f"Actor root translation changed: {root.get('translation')}")
    if root.get("scale", [1.0, 1.0, 1.0]) != [1.0, 1.0, 1.0]:
        raise RuntimeError(f"Actor root scale changed: {root.get('scale')}")
    triangles = {}
    accessors = document.get("accessors", [])
    meshes = document.get("meshes", [])
    for mesh in meshes:
        triangles[mesh.get("name")] = sum(
            accessors[primitive["indices"]]["count"] // 3
            for primitive in mesh.get("primitives", []) if "indices" in primitive)
    triangles_by_node = {
        node["name"]: triangles.get(meshes[node["mesh"]].get("name"))
        for node in document.get("nodes", [])
        if "name" in node and "mesh" in node and node["mesh"] < len(meshes)
    }
    return {
        "node_names": names,
        "animation_names": animation_names,
        "animation_channel_counts": {animation["name"]: len(animation.get("channels", []))
                                     for animation in document.get("animations", [])},
        "skin_joint_counts": skin_joint_counts,
        "branch_parent": "mixamorig:LeftHand",
        "root_translation": root.get("translation", [0.0, 0.0, 0.0]),
        "root_scale": root.get("scale", [1.0, 1.0, 1.0]),
        "triangles_by_mesh": triangles,
        "triangles_by_node": triangles_by_node,
        "float_accessors": finite_float_accessors(document, binary),
    }


def bone_world_head(armature, bone_name):
    bone = armature.data.bones.get(bone_name)
    if bone is None:
        raise RuntimeError(f"Target rig is missing pivot bone {bone_name}")
    return armature.matrix_world @ bone.head_local


def clear_pose_for_rest(armature, scene):
    animation = armature.animation_data_create()
    animation.use_nla = False
    animation.action = None
    for track in animation.nla_tracks:
        track.mute = True
    for pose_bone in armature.pose.bones:
        pose_bone.matrix_basis = Matrix.Identity(4)
    scene.frame_set(0)
    bpy.context.view_layer.update()


def vertex_weight_map(obj, vertex):
    names = {group.index: group.name for group in obj.vertex_groups}
    return {names[item.group]: float(item.weight) for item in vertex.groups if item.group in names}


def named_weight(obj, vertex, group_name):
    group = obj.vertex_groups.get(group_name)
    if group is None:
        return 0.0
    for item in vertex.groups:
        if item.group == group.index:
            return float(item.weight)
    return 0.0


def weight_digest(obj):
    digest = sha256()
    group_names = {group.index: group.name for group in obj.vertex_groups}
    for vertex in obj.data.vertices:
        digest.update(struct.pack("<I", vertex.index))
        values = sorted((group_names[item.group], float(item.weight)) for item in vertex.groups
                        if item.group in group_names)
        for name, weight in values:
            encoded = name.encode("utf-8")
            digest.update(struct.pack("<H", len(encoded)))
            digest.update(encoded)
            digest.update(struct.pack("<f", weight))
    return digest.hexdigest()


def vertex_coordinate_digest(obj, vertex_indices):
    digest = sha256()
    for index in sorted(vertex_indices):
        vertex = obj.data.vertices[index]
        digest.update(struct.pack("<Ifff", index, *(float(value) for value in vertex.co)))
    return digest.hexdigest()


def bone_rest_digest(armature):
    digest = sha256()
    for bone in sorted(armature.data.bones, key=lambda item: item.name):
        digest.update(bone.name.encode("utf-8") + b"\0")
        digest.update((bone.parent.name if bone.parent else "").encode("utf-8") + b"\0")
        for row in bone.matrix_local:
            digest.update(struct.pack("<4f", *(float(value) for value in row)))
    return digest.hexdigest()


def action_record(armature):
    records = {}
    for action in bpy.data.actions:
        records[action.name] = {
            "frame_range": [float(action.frame_range[0]), float(action.frame_range[1])],
            "fcurve_count": len(action.fcurves) if hasattr(action, "fcurves") else None,
        }
    missing = sorted(set(EXPECTED_CLIPS) - set(records))
    if missing:
        raise RuntimeError(f"Target import lacks frozen actions: {missing}")
    return {name: records[name] for name in EXPECTED_CLIPS}


def matrix_list(matrix):
    return [[float(matrix[row][column]) for column in range(4)] for row in range(4)]


def vec_percentile(values, fraction):
    ordered = sorted(float(value) for value in values)
    if not ordered:
        return None
    return ordered[min(len(ordered) - 1, int(round((len(ordered) - 1) * fraction)))]


def smoothstep(value):
    value = max(0.0, min(1.0, float(value)))
    return value * value * (3.0 - 2.0 * value)


def barycentric(point, a, b, c):
    edge0 = b - a
    edge1 = c - a
    delta = point - a
    dot00 = edge0.dot(edge0)
    dot01 = edge0.dot(edge1)
    dot11 = edge1.dot(edge1)
    dot20 = delta.dot(edge0)
    dot21 = delta.dot(edge1)
    denominator = dot00 * dot11 - dot01 * dot01
    if abs(denominator) <= 1e-20:
        return (1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0)
    second = (dot11 * dot20 - dot01 * dot21) / denominator
    third = (dot00 * dot21 - dot01 * dot20) / denominator
    first = 1.0 - second - third
    values = [max(0.0, float(component)) for component in (first, second, third)]
    total = sum(values)
    if total <= 1e-12:
        return (1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0)
    return tuple(component / total for component in values)


def donor_uv_chart_index(donor_mesh, triangle_records, donor_uv_data, position_tolerance=1e-6,
                         uv_tolerance=1e-5):
    """Find UV-contiguous donor triangle charts across render-vertex splits."""
    parents = list(range(len(triangle_records)))

    def find(index):
        while parents[index] != index:
            parents[index] = parents[parents[index]]
            index = parents[index]
        return index

    def union(left, right):
        left_root = find(left)
        right_root = find(right)
        if left_root != right_root:
            parents[right_root] = left_root

    def position_key(vertex_index):
        co = donor_mesh.vertices[vertex_index].co
        return tuple(round(float(value) / position_tolerance) for value in co)

    edge_occurrences = {}
    for triangle_index, record in enumerate(triangle_records):
        vertex_indices = record["vertices"]
        loop_indices = record["loops"]
        for corner in range(3):
            next_corner = (corner + 1) % 3
            left_position = position_key(vertex_indices[corner])
            right_position = position_key(vertex_indices[next_corner])
            if left_position == right_position:
                continue
            endpoints = tuple(sorted((left_position, right_position)))
            uv_by_position = {
                left_position: Vector(donor_uv_data[loop_indices[corner]].uv),
                right_position: Vector(donor_uv_data[loop_indices[next_corner]].uv),
            }
            edge_occurrences.setdefault(endpoints, []).append((triangle_index, uv_by_position))

    shared_edge_pairs = 0
    continuous_edge_pairs = 0
    seam_edge_pairs = 0
    for occurrences in edge_occurrences.values():
        for left_offset in range(len(occurrences)):
            left_index, left_uvs = occurrences[left_offset]
            for right_index, right_uvs in occurrences[left_offset + 1:]:
                if left_index == right_index:
                    continue
                shared_edge_pairs += 1
                continuous = all(
                    (left_uvs[key] - right_uvs[key]).length <= uv_tolerance
                    for key in left_uvs
                )
                if continuous:
                    continuous_edge_pairs += 1
                    union(left_index, right_index)
                else:
                    seam_edge_pairs += 1

    roots = [find(index) for index in range(len(triangle_records))]
    ordered_roots = {root: index for index, root in enumerate(sorted(set(roots)))}
    chart_ids = [ordered_roots[root] for root in roots]
    return chart_ids, {
        "source_head_triangle_count": len(triangle_records),
        "source_uv_chart_count": len(set(chart_ids)),
        "welded_shared_edge_pairs": shared_edge_pairs,
        "uv_continuous_edge_pairs": continuous_edge_pairs,
        "uv_seam_edge_pairs": seam_edge_pairs,
        "position_weld_tolerance_meters": position_tolerance,
        "uv_continuity_tolerance": uv_tolerance,
    }


def transferred_uv_triangle_metrics(mesh, uv_layer, donor_material_index,
                                    projected_chart_ids):
    mesh.calc_loop_triangles()
    triangles = []
    uv_edges = []
    uv_areas = []
    chart_crossings = 0
    chart_ids_per_triangle = []
    for triangle in mesh.loop_triangles:
        polygon = mesh.polygons[triangle.polygon_index]
        if polygon.material_index != donor_material_index:
            continue
        uvs = [Vector(uv_layer.data[loop_index].uv) for loop_index in triangle.loops]
        if len(uvs) != 3:
            continue
        edge_lengths = [(uvs[(index + 1) % 3] - uvs[index]).length for index in range(3)]
        twice_area = abs(
            uvs[0].x * (uvs[1].y - uvs[2].y)
            + uvs[1].x * (uvs[2].y - uvs[0].y)
            + uvs[2].x * (uvs[0].y - uvs[1].y)
        )
        charts = sorted({projected_chart_ids.get(int(vertex_index), -1)
                         for vertex_index in triangle.vertices})
        if len(charts) > 1:
            chart_crossings += 1
        chart_ids_per_triangle.append(charts)
        triangles.append({"edge_lengths": edge_lengths, "uv_area": twice_area * 0.5})
        uv_edges.extend(edge_lengths)
        uv_areas.append(twice_area * 0.5)
    if not triangles:
        return {"transferred_triangle_count": 0, "cross_chart_triangle_count": 0}
    uv_values = [Vector(uv_layer.data[loop_index].uv)
                 for triangle in mesh.loop_triangles
                 if mesh.polygons[triangle.polygon_index].material_index == donor_material_index
                 for loop_index in triangle.loops]
    return {
        "transferred_triangle_count": len(triangles),
        "cross_chart_triangle_count": chart_crossings,
        "cross_chart_triangle_fraction": chart_crossings / len(triangles),
        "uv_edge_length": {
            "maximum": max(uv_edges),
            "p95": vec_percentile(uv_edges, 0.95),
            "over_0_25_count": sum(value > 0.25 for value in uv_edges),
            "over_0_50_count": sum(value > 0.50 for value in uv_edges),
            "over_0_90_count": sum(value > 0.90 for value in uv_edges),
            "edge_count": len(uv_edges),
        },
        "uv_triangle_area": {
            "minimum": min(uv_areas),
            "median": vec_percentile(uv_areas, 0.50),
            "p95": vec_percentile(uv_areas, 0.95),
            "degenerate_below_1e-10_count": sum(value < 1e-10 for value in uv_areas),
        },
        "uv_bounds": {
            "minimum": [min(float(value[axis]) for value in uv_values) for axis in range(2)],
            "maximum": [max(float(value[axis]) for value in uv_values) for axis in range(2)],
        },
    }


def make_face_material(donor_material, uv_layer_name):
    material = donor_material.copy()
    material.name = "Shurale face redesign | donor PBR 4K"
    if not material.use_nodes or material.node_tree is None:
        raise RuntimeError("Pinned donor PBR material has no node graph")
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    uv_node = nodes.new("ShaderNodeUVMap")
    uv_node.name = "Face redesign transferred donor UV"
    uv_node.label = uv_layer_name
    uv_node.uv_map = uv_layer_name
    uv_node.location = (-700.0, 150.0)
    image_nodes = [node for node in nodes if node.type == "TEX_IMAGE" and node.image]
    if not image_nodes:
        raise RuntimeError("Pinned donor PBR material contains no image textures")
    for node in image_nodes:
        vector_input = node.inputs.get("Vector")
        if vector_input is None:
            continue
        for link in list(vector_input.links):
            links.remove(link)
        links.new(uv_node.outputs["UV"], vector_input)
    return material, len(image_nodes)


def fit_mesh_vertices(obj, armature, donor_obj, donor_transform, donor_cut_z,
                      neck_boundary_z, head_group, neck_group, fit_material,
                      minimum_face_height):
    mesh = obj.data
    donor_mesh = donor_obj.data
    donor_uv_layer = donor_mesh.uv_layers.active
    if donor_uv_layer is None:
        raise RuntimeError("Pinned donor has no active UV layer")
    donor_mesh.calc_loop_triangles()
    donor_source_world = donor_obj.matrix_world.copy()
    donor_transform_rotation = donor_transform.to_3x3().normalized()
    donor_positions = [donor_transform @ (donor_source_world @ vertex.co)
                       for vertex in donor_mesh.vertices]
    triangle_records = []
    donor_triangles = []
    for triangle in donor_mesh.loop_triangles:
        indices = tuple(int(index) for index in triangle.vertices)
        source_z = sum(float(donor_mesh.vertices[index].co.z) for index in indices) / 3.0
        if source_z < donor_cut_z:
            continue
        if len(indices) != 3:
            continue
        donor_triangles.append(indices)
        triangle_records.append({
            "vertices": indices,
            "loops": tuple(int(index) for index in triangle.loops),
            "polygon_index": int(triangle.polygon_index),
        })
    if len(donor_triangles) < 1000:
        raise RuntimeError(f"Donor head projection has only {len(donor_triangles)} source triangles")
    donor_bvh = BVHTree.FromPolygons(donor_positions, donor_triangles, all_triangles=True)
    if donor_bvh is None:
        raise RuntimeError("Could not build the donor head-surface BVH")

    donor_uvs = donor_uv_layer.data
    donor_chart_ids, donor_chart_metrics = donor_uv_chart_index(
        donor_mesh, triangle_records, donor_uvs
    )
    donor_loop_normals = [Vector(loop.normal) for loop in donor_mesh.loops]
    target_uv_layer = mesh.uv_layers.get("FaceRedesignUV")
    if target_uv_layer is None:
        target_uv_layer = mesh.uv_layers.new(name="FaceRedesignUV")
    target_uv_data = target_uv_layer.data

    original_loop_normals = [Vector(loop.normal) for loop in mesh.loops]
    target_matrix = obj.matrix_world.copy()
    target_matrix_inverse = target_matrix.inverted()
    target_normal_to_local = target_matrix.to_3x3().transposed()
    original_world = [target_matrix @ vertex.co for vertex in mesh.vertices]
    candidate_indices = []
    for vertex in mesh.vertices:
        point = original_world[vertex.index]
        head_weight = named_weight(obj, vertex, head_group)
        neck_weight = named_weight(obj, vertex, neck_group)
        if point.z >= neck_boundary_z - 1e-5 and head_weight + neck_weight >= 0.15:
            candidate_indices.append(vertex.index)
    if len(candidate_indices) < 100:
        raise RuntimeError(
            f"Upper head mask is too small ({len(candidate_indices)} vertices); "
            f"weights {head_group!r}/{neck_group!r} or pivot alignment differ"
        )

    projected_world = {}
    projected_uv = {}
    projected_normal_world = {}
    projected_chart_ids = {}
    distances = []
    changed_vertex_indices = set()
    for vertex_index in candidate_indices:
        current = original_world[vertex_index]
        nearest = donor_bvh.find_nearest(current)
        if nearest is None or nearest[0] is None or nearest[2] is None:
            raise RuntimeError(f"Donor projection failed at target vertex {vertex_index}")
        nearest_point, _, triangle_index, distance = nearest
        triangle_index = int(triangle_index)
        if triangle_index < 0 or triangle_index >= len(triangle_records):
            raise RuntimeError(f"Donor BVH returned invalid source triangle {triangle_index}")
        record = triangle_records[triangle_index]
        donor_points = [donor_positions[index] for index in record["vertices"]]
        weights = barycentric(Vector(nearest_point), *donor_points)
        uv_values = [Vector(donor_uvs[index].uv) for index in record["loops"]]
        uv = sum((uv_values[index] * weights[index] for index in range(3)), Vector((0.0, 0.0)))
        source_normals = [donor_loop_normals[index] for index in record["loops"]]
        donor_normal_local = sum((source_normals[index] * weights[index] for index in range(3)), Vector())
        donor_normal_world = donor_transform_rotation @ (donor_source_world.to_3x3() @ donor_normal_local)
        if donor_normal_world.length_squared <= 1e-18:
            donor_normal_world = donor_mesh.polygons[record["polygon_index"]].normal.copy()
            donor_normal_world = donor_transform_rotation @ (donor_source_world.to_3x3() @ donor_normal_world)
        donor_normal_world.normalize()
        alpha = smoothstep((current.z - neck_boundary_z) / NECK_TRANSITION_M)
        moved = current.lerp(Vector(nearest_point), alpha)
        projected_world[vertex_index] = moved
        projected_uv[vertex_index] = uv
        projected_normal_world[vertex_index] = donor_normal_world
        projected_chart_ids[vertex_index] = donor_chart_ids[triangle_index]
        distances.append(float(distance))
        obj.data.vertices[vertex_index].co = target_matrix_inverse @ moved
        if alpha > 0.0:
            changed_vertex_indices.add(vertex_index)

    mesh.update()
    donor_material_index = None
    if fit_material is not None:
        existing_names = [material.name if material else None for material in mesh.materials]
        donor_material_index = existing_names.index(fit_material.name) if fit_material.name in existing_names else len(mesh.materials)
        if donor_material_index == len(mesh.materials):
            mesh.materials.append(fit_material)

    donor_faces = 0
    donor_loops = set()
    transferred_loop_normals = list(original_loop_normals)
    for polygon in mesh.polygons:
        loop_indices = list(polygon.loop_indices)
        vertex_indices = [int(index) for index in polygon.vertices]
        if not vertex_indices or not all(index in projected_uv for index in vertex_indices):
            continue
        centroid_z = sum(original_world[index].z for index in vertex_indices) / len(vertex_indices)
        if centroid_z < neck_boundary_z + minimum_face_height:
            continue
        head_weight_mean = sum(named_weight(obj, mesh.vertices[index], head_group)
                               + named_weight(obj, mesh.vertices[index], neck_group)
                               for index in vertex_indices) / len(vertex_indices)
        if head_weight_mean < 0.15:
            continue
        uv_values = [projected_uv[index].copy() for index in vertex_indices]
        if uv_values:
            anchor_uv = uv_values[0]
            for index in range(1, len(uv_values)):
                for axis in range(2):
                    difference = uv_values[index][axis] - anchor_uv[axis]
                    if abs(difference) > 0.90:
                        uv_values[index][axis] -= round(difference)
        for loop_index, vertex_index, uv in zip(loop_indices, vertex_indices, uv_values):
            target_uv_data[loop_index].uv = uv
            donor_normal_local = target_normal_to_local @ projected_normal_world[vertex_index]
            if donor_normal_local.length_squared > 1e-18:
                donor_normal_local.normalize()
                transferred_loop_normals[loop_index] = donor_normal_local
            donor_loops.add(loop_index)
        polygon.material_index = donor_material_index
        polygon.use_smooth = True
        donor_faces += 1
    if donor_faces < 100:
        raise RuntimeError(f"Donor material/UV transfer affected only {donor_faces} head polygons")
    try:
        mesh.normals_split_custom_set(transferred_loop_normals)
    except (AttributeError, RuntimeError, TypeError) as exc:
        raise RuntimeError(f"Could not transfer donor head normals safely: {exc}") from exc
    mesh.update()
    uv_triangle_metrics = transferred_uv_triangle_metrics(
        mesh, target_uv_layer, donor_material_index, projected_chart_ids
    )

    return {
        "object": obj.name,
        "source_vertices": len(mesh.vertices),
        "candidate_head_neck_vertices": len(candidate_indices),
        "changed_vertices": len(changed_vertex_indices),
        "donor_material_faces": donor_faces,
        "transferred_custom_normal_loops": len(donor_loops),
        "uv_layer": target_uv_layer.name,
        "donor_material": fit_material.name if fit_material else None,
        "donor_uv_chart_metrics": donor_chart_metrics,
        "transferred_uv_triangle_metrics": uv_triangle_metrics,
        "projection_distance_meters": {
            "minimum": min(distances),
            "median": vec_percentile(distances, 0.5),
            "p95": vec_percentile(distances, 0.95),
            "maximum": max(distances),
        },
        "transition_meters": NECK_TRANSITION_M,
        "lower_neck_boundary_world_m": neck_boundary_z,
        "changed_vertices_lower_than_boundary": sum(
            1 for index in changed_vertex_indices if original_world[index].z < neck_boundary_z - 1e-5
        ),
    }


def mesh_snapshot(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    return {
        "object": obj.name,
        "vertices": len(mesh.vertices),
        "edges": len(mesh.edges),
        "faces": len(mesh.polygons),
        "triangles": len(mesh.loop_triangles),
        "vertex_groups": len(obj.vertex_groups),
        "weights_sha256": weight_digest(obj),
        "material_slots": [material.name if material else None for material in mesh.materials],
        "uv_layers": [layer.name for layer in mesh.uv_layers],
        "all_vertex_positions_finite": all(finite_vector(vertex.co) for vertex in mesh.vertices),
    }


def add_review_lights(scene, target):
    world = bpy.data.worlds.new("Shurale face-fit review world")
    world.use_nodes = True
    world.node_tree.nodes.get("Background").inputs["Color"].default_value = (0.105, 0.112, 0.12, 1.0)
    world.node_tree.nodes.get("Background").inputs["Strength"].default_value = 0.25
    scene.world = world
    records = [
        ("FaceFitKey", target + Vector((2.8, 4.0, 3.0)), 520.0, 3.3),
        ("FaceFitFill", target + Vector((-3.4, 2.0, 1.4)), 240.0, 3.7),
        ("FaceFitRim", target + Vector((0.0, -3.5, 1.9)), 300.0, 2.8),
    ]
    for name, location, energy, size in records:
        data = bpy.data.lights.new(name, "AREA")
        data.energy = energy
        data.shape = "DISK"
        data.size = size
        light = bpy.data.objects.new(name, data)
        scene.collection.objects.link(light)
        light.location = location
        light.rotation_euler = (target - location).to_track_quat("-Z", "Y").to_euler()
    return records


def create_camera(scene, target, direction, ortho, resolution):
    data = bpy.data.cameras.new("FaceFitReviewCamera")
    data.type = "ORTHO"
    data.ortho_scale = float(ortho)
    camera = bpy.data.objects.new("FaceFitReviewCamera", data)
    scene.collection.objects.link(camera)
    direction = Vector(direction).normalized()
    camera.location = target + direction * 5.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    scene.camera = camera
    scene.render.resolution_x, scene.render.resolution_y = resolution
    scene.render.resolution_percentage = 100
    return camera


def select_action(armature, action):
    animation = armature.animation_data_create()
    animation.use_nla = False
    for track in animation.nla_tracks:
        track.mute = True
    animation.action = action
    slots = getattr(action, "slots", None)
    if hasattr(animation, "action_slot") and slots and len(slots) == 1:
        animation.action_slot = slots[0]


def evaluated_actor_record(body, armature, branch, frame, action):
    scene = bpy.context.scene
    select_action(armature, action)
    scene.frame_set(frame)
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = body.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    try:
        points = [evaluated.matrix_world @ vertex.co for vertex in mesh.vertices]
    finally:
        evaluated.to_mesh_clear()
    if not points:
        raise RuntimeError(f"Evaluated actor has no vertices at frame {frame}")
    minimum = Vector(min(point[index] for point in points) for index in range(3))
    maximum = Vector(max(point[index] for point in points) for index in range(3))
    pose = armature.pose.bones
    head_position = armature.matrix_world @ pose["mixamorig:Head"].head
    neck_position = armature.matrix_world @ pose["mixamorig:Neck"].head
    return {
        "clip": action.name,
        "frame": frame,
        "bounds_min": vec3(minimum),
        "bounds_max": vec3(maximum),
        "dimensions": vec3(maximum - minimum),
        "mesh_ground_clearance_m": float(minimum.z),
        "neck_bone_head_world_m": vec3(neck_position),
        "head_bone_head_world_m": vec3(head_position),
        "head_neck_pivot_distance_m": float((head_position - neck_position).length),
        "branch_world_matrix": json_safe(branch.matrix_world),
    }


def gltf_node_transforms(document):
    records = {}
    for node in document.get("nodes", []):
        if "name" not in node:
            continue
        records[node["name"]] = {
            "translation": node.get("translation", [0.0, 0.0, 0.0]),
            "rotation": node.get("rotation", [0.0, 0.0, 0.0, 1.0]),
            "scale": node.get("scale", [1.0, 1.0, 1.0]),
        }
    return records


def compare_rig_transforms(before_document, after_document):
    before = gltf_node_transforms(before_document)
    after = gltf_node_transforms(after_document)
    names = set(before) & set(after)
    required = {ROOT_NAME, RIG_NAME, "mixamorig:Neck", "mixamorig:Head", BRANCH_NAME}
    if not required.issubset(names):
        raise RuntimeError(f"Transform comparison misses required rig nodes: {sorted(required - names)}")
    maxima = {kind: 0.0 for kind in ("translation", "rotation", "scale")}
    maxima_nodes = {kind: None for kind in maxima}
    for name in names:
        for kind in maxima:
            left = before[name][kind]
            right = after[name][kind]
            delta = max(abs(float(a) - float(b)) for a, b in zip(left, right))
            if delta > maxima[kind]:
                maxima[kind] = delta
                maxima_nodes[kind] = name
    return {
        "shared_named_nodes": len(names),
        "max_absolute_delta_by_transform": maxima,
        "node_with_maximum_delta_by_transform": maxima_nodes,
        "roundtrip_tolerance": GLTF_TRANSFORM_ROUNDTRIP_TOLERANCE,
    }


def render_reimported_candidate(path, views_dir, clay_only=False):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    scene = bpy.context.scene
    armature = next((obj for obj in scene.objects if obj.type == "ARMATURE"
                     and len(obj.data.bones) == EXPECTED_BONES), None)
    body = bpy.data.objects.get(LOD0_NAME)
    lod1 = bpy.data.objects.get(LOD1_NAME)
    branch = bpy.data.objects.get(BRANCH_NAME)
    if armature is None or body is None or lod1 is None or branch is None:
        raise RuntimeError("Re-imported face-fit candidate is missing rig/body/LOD/branch")
    lod1.hide_render = True
    actions = {action.name: action for action in bpy.data.actions}
    if set(EXPECTED_CLIPS) - set(actions):
        raise RuntimeError(f"Re-imported face-fit candidate lost clips: {sorted(set(EXPECTED_CLIPS) - set(actions))}")

    face_target = armature.matrix_world @ armature.data.bones["mixamorig:Head"].head_local
    body_matrix = body.matrix_world.copy()
    body_vertices = [body_matrix @ vertex.co for vertex in body.data.vertices]
    head_vertices = [point for point in body_vertices if point.z > face_target.z - 0.20]
    if not head_vertices:
        raise RuntimeError("Re-imported head has no visible vertices near the Head pivot")
    head_min = Vector(min(point[index] for point in head_vertices) for index in range(3))
    head_max = Vector(max(point[index] for point in head_vertices) for index in range(3))
    close_target = Vector((face_target.x, face_target.y, (head_min.z + head_max.z) * 0.5))
    close_ortho = max(float(head_max.z - head_min.z) * 1.35, float(head_max.x - head_min.x) * 1.12, 0.46)

    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.0
    scene.render.fps = 30
    scene.render.resolution_percentage = 100
    add_review_lights(scene, Vector((0.0, 0.0, 1.15)))

    camera = create_camera(scene, close_target, (0.0, 1.0, 0.0), close_ortho, (1400, 1200))
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.view_layers[0].material_override = None
    clear_pose_for_rest(armature, scene)
    pbr_record = None
    if not clay_only:
        scene.render.filepath = str(views_dir / "face-pbr-close.png")
        bpy.ops.render.render(write_still=True)
        pbr_record = {
            "path": "views/face-pbr-close.png",
            "sha256": file_sha256(views_dir / "face-pbr-close.png"),
            "resolution": [1400, 1200],
            "camera_target_world_m": vec3(close_target),
            "ortho_scale": close_ortho,
            "material_override": None,
        }

    clay = bpy.data.materials.new("REVIEW ONLY | face-fit neutral gray clay")
    clay.use_nodes = True
    clay_bsdf = clay.node_tree.nodes.get("Principled BSDF")
    clay_bsdf.inputs["Base Color"].default_value = (0.36, 0.37, 0.38, 1.0)
    clay_bsdf.inputs["Roughness"].default_value = 0.88
    for mesh_object in (obj for obj in scene.objects if obj.type == "MESH"):
        mesh_object.data.materials.clear()
        mesh_object.data.materials.append(clay)
        for polygon in mesh_object.data.polygons:
            polygon.material_index = 0
    scene.view_layers[0].material_override = None
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = (1400, 1200)
    close_filename = "head-neutral-close-slot-clay.png" if clay_only else "head-neutral-close.png"
    scene.render.filepath = str(views_dir / close_filename)
    bpy.ops.render.render(write_still=True)
    neutral_record = {
        "path": f"views/{close_filename}",
        "sha256": file_sha256(views_dir / close_filename),
        "resolution": [1400, 1200],
        "camera_target_world_m": vec3(close_target),
        "ortho_scale": close_ortho,
        "review_material_method": "temporary direct material-slot replacement; no scene save or GLB export",
    }

    scene.render.resolution_x, scene.render.resolution_y = (1100, 1500)
    camera.data.ortho_scale = 2.95
    full_target = Vector((0.0, 0.0, 1.19))
    camera.location = full_target + FULL_DIRECTION * 6.0
    camera.rotation_euler = (-FULL_DIRECTION).to_track_quat("-Z", "Y").to_euler()
    frame_records = {}
    suffix = "-slot-clay" if clay_only else ""
    for clip, frame, base_filename in (("noticed", 18, "noticed-full"),
                                       ("work", 15, "work-hold-full")):
        filename = f"{base_filename}{suffix}.png"
        record = evaluated_actor_record(body, armature, branch, frame, actions[clip])
        scene.render.filepath = str(views_dir / filename)
        bpy.ops.render.render(write_still=True)
        record.update({
            "path": f"views/{filename}",
            "sha256": file_sha256(views_dir / filename),
            "resolution": [1100, 1500],
            "review_material_method": "temporary direct material-slot replacement; no scene save or GLB export",
        })
        frame_records[clip] = record

    return {
        "armature": armature.name,
        "bone_count": len(armature.data.bones),
        "mesh_objects": sorted(obj.name for obj in scene.objects if obj.type == "MESH"),
        "branch_parent_type": branch.parent_type,
        "branch_parent_bone": branch.parent_bone,
        "head_neutral_view": neutral_record,
        "head_pbr_view": pbr_record,
        "pose_views": frame_records,
        "head_bounds_rest_world_m": {"minimum": vec3(head_min), "maximum": vec3(head_max)},
    }


def main():
    if bpy.app.version_string != "4.5.12 LTS":
        raise RuntimeError(f"Expected pinned Blender 4.5.12 LTS, got {bpy.app.version_string}")
    for path, expected in ((TARGET_GLB, EXPECTED_TARGET_SHA256), (DONOR_GLB, EXPECTED_DONOR_SHA256)):
        actual = file_sha256(path)
        if actual != expected:
            raise RuntimeError(f"Pinned input SHA mismatch for {path}: {actual}")
    target_document, target_binary = read_glb(TARGET_GLB)
    target_structure_before = gltf_structure(target_document, target_binary)
    donor_manifest = json.loads(DONOR_MANIFEST.read_text(encoding="utf-8"))
    high_source_manifest = json.loads(HIGH_SOURCE_MANIFEST.read_text(encoding="utf-8"))

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(TARGET_GLB))
    scene = bpy.context.scene
    target_armature = bpy.data.objects.get(ARMATURE_NAME)
    target_body = bpy.data.objects.get(LOD0_NAME)
    target_lod1 = bpy.data.objects.get(LOD1_NAME)
    target_branch = bpy.data.objects.get(BRANCH_NAME)
    target_root = bpy.data.objects.get(ROOT_NAME)
    if target_armature is None or target_armature.type != "ARMATURE" or len(target_armature.data.bones) != EXPECTED_BONES:
        raise RuntimeError("Pinned actor input does not contain the frozen 66-bone Shurale rig")
    if any(obj is None or obj.type != "MESH" for obj in (target_body, target_lod1, target_branch)) or target_root is None:
        raise RuntimeError("Pinned actor input is missing required root, LOD0, LOD1, or branch objects")
    if target_branch.parent_type != "BONE" or target_branch.parent_bone != "mixamorig:LeftHand":
        raise RuntimeError("Pinned actor work branch attachment changed")
    clip_actions_before = action_record(target_armature)
    target_root_matrix_before = target_root.matrix_world.copy()
    target_armature_matrix_before = target_armature.matrix_world.copy()
    bone_hash_before = bone_rest_digest(target_armature)
    lod0_before = mesh_snapshot(target_body)
    lod1_before = mesh_snapshot(target_lod1)
    clear_pose_for_rest(target_armature, scene)
    bpy.context.view_layer.update()
    branch_matrix_before = target_branch.matrix_world.copy()

    actual_pivots = {name: bone_world_head(target_armature, name) for name in EXPECTED_GODOT_PIVOTS}
    blender_expected_pivots = {
        name: Vector((godot.x, -godot.z, godot.y))
        for name, godot in EXPECTED_GODOT_PIVOTS.items()
    }
    pivot_delta = {name: (actual_pivots[name] - blender_expected_pivots[name]).length
                   for name in actual_pivots}
    if max(pivot_delta.values()) > 0.02:
        raise RuntimeError(
            "Frozen actor pivots do not match the stated Godot-to-Blender conversion within 2 cm: "
            f"actual={{{', '.join(f'{name}: {vec3(value)}' for name, value in actual_pivots.items())}}}, "
            f"expected={{{', '.join(f'{name}: {vec3(value)}' for name, value in blender_expected_pivots.items())}}}"
        )

    donor_hash = file_sha256(DONOR_GLB)
    bpy.ops.import_scene.gltf(filepath=str(DONOR_GLB))
    donor_object = bpy.data.objects.get(DONOR_OBJECT_NAME)
    if donor_object is None or donor_object.type != "MESH":
        raise RuntimeError("Pinned donor GLB did not import the expected output_unwrapped mesh")
    donor_material = bpy.data.materials.get(DONOR_MATERIAL_NAME)
    if donor_material is None:
        raise RuntimeError("Pinned donor GLB is missing its BakedMaterial PBR material")
    donor_mesh = donor_object.data
    donor_mesh.calc_loop_triangles()
    source_top_z = max(float(vertex.co.z) for vertex in donor_mesh.vertices)
    source_anchor = DONOR_SOURCE_ANCHOR.copy()
    head_pivot = actual_pivots["mixamorig:Head"]
    neck_pivot = actual_pivots["mixamorig:Neck"]
    armature_matrix = target_armature.matrix_world.copy()

    donor_rotation = Matrix.Rotation(math.pi, 4, "Z")
    donor_rotation3 = donor_rotation.to_3x3()
    target_head_top_z = None
    target_head_candidates = []
    target_matrix_body = target_body.matrix_world.copy()
    for vertex in target_body.data.vertices:
        position = target_matrix_body @ vertex.co
        head_weight = named_weight(target_body, vertex, "mixamorig:Head")
        neck_weight = named_weight(target_body, vertex, "mixamorig:Neck")
        if position.z >= neck_pivot.z - 1e-5 and head_weight + neck_weight >= 0.15:
            target_head_candidates.append(vertex.index)
    if len(target_head_candidates) < 100:
        raise RuntimeError(f"LOD0 upper-head/neck region is unexpectedly small: {len(target_head_candidates)} vertices")
    target_head_top_z = max(
        (target_matrix_body @ target_body.data.vertices[index].co).z for index in target_head_candidates
    )
    if target_head_top_z <= head_pivot.z + 0.05 or source_top_z <= source_anchor.z + 0.05:
        raise RuntimeError("Head-pivot-to-crown source/target height is too small for a stable fit")
    uniform_scale = (target_head_top_z - head_pivot.z) / (source_top_z - source_anchor.z)
    if not math.isfinite(uniform_scale) or uniform_scale <= 0.05 or uniform_scale >= 2.0:
        raise RuntimeError(f"Donor-to-actor face scale is outside the bounded fit range: {uniform_scale}")
    donor_transform = Matrix.Translation(head_pivot) @ donor_rotation @ Matrix.Scale(uniform_scale, 4) \
        @ Matrix.Translation(-source_anchor)

    uv_layer_name = "FaceRedesignUV"
    fit_material, image_node_count = make_face_material(donor_material, uv_layer_name)
    fit_metrics = {}
    protected_hashes = {}
    for body in (target_body, target_lod1):
        matrix_before = body.matrix_world.copy()
        rest_world = [matrix_before @ vertex.co for vertex in body.data.vertices]
        mask = set()
        for vertex in body.data.vertices:
            point = rest_world[vertex.index]
            if (point.z >= neck_pivot.z - 1e-5
                    and named_weight(body, vertex, "mixamorig:Head")
                    + named_weight(body, vertex, "mixamorig:Neck") >= 0.15):
                mask.add(vertex.index)
        outside = set(range(len(body.data.vertices))) - mask
        protected_hashes[body.name] = {
            "outside_upper_neck_vertex_count": len(outside),
            "outside_coordinates_sha256_before": vertex_coordinate_digest(body, outside),
            "weights_sha256_before": weight_digest(body),
            "matrix_world_before": matrix_list(body.matrix_world),
        }
        fit_metrics[body.name] = fit_mesh_vertices(
            body, target_armature, donor_object, donor_transform,
            DONOR_SOURCE_CUT_Z, neck_pivot.z,
            "mixamorig:Head", "mixamorig:Neck", fit_material,
            minimum_face_height=0.025,
        )
        protected_hashes[body.name].update({
            "outside_coordinates_sha256_after": vertex_coordinate_digest(body, outside),
            "weights_sha256_after": weight_digest(body),
            "matrix_world_after": matrix_list(body.matrix_world),
            "outside_coordinates_unchanged": protected_hashes[body.name]["outside_coordinates_sha256_before"]
                == vertex_coordinate_digest(body, outside),
            "weights_unchanged": protected_hashes[body.name]["weights_sha256_before"] == weight_digest(body),
            "object_transform_unchanged": protected_hashes[body.name]["matrix_world_before"]
                == matrix_list(body.matrix_world),
        })
        if not protected_hashes[body.name]["outside_coordinates_unchanged"]:
            raise RuntimeError(f"Fit changed {body.name} coordinates outside the upper-neck mask")
        if not protected_hashes[body.name]["weights_unchanged"]:
            raise RuntimeError(f"Fit changed skin weights on {body.name}")
        if not protected_hashes[body.name]["object_transform_unchanged"]:
            raise RuntimeError(f"Fit changed object transform on {body.name}")

    bpy.data.objects.remove(donor_object, do_unlink=True)
    if target_armature.matrix_world != target_armature_matrix_before or target_root.matrix_world != target_root_matrix_before:
        raise RuntimeError("Fit changed the frozen rig/root transforms")
    if target_branch.matrix_world != branch_matrix_before:
        raise RuntimeError("Fit changed the attached work branch transform")
    if bone_rest_digest(target_armature) != bone_hash_before:
        raise RuntimeError("Fit changed the frozen 66-bone rest hierarchy")

    fit_meshes_after = {LOD0_NAME: mesh_snapshot(target_body), LOD1_NAME: mesh_snapshot(target_lod1)}
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.0
    scene.frame_set(15)
    select_action(target_armature, bpy.data.actions["work"])
    bpy.context.view_layer.update()
    for image in bpy.data.images:
        if image.source == "FILE" and image.packed_file is None:
            try:
                image.pack()
            except RuntimeError:
                pass

    for obj in bpy.context.scene.objects:
        obj.select_set(False)
    export_objects = [target_root, target_armature, target_body, target_lod1, target_branch]
    export_objects += [obj for obj in scene.objects if obj.type == "MESH" and obj not in export_objects]
    for obj in export_objects:
        obj.hide_select = False
        obj.hide_render = False
        obj.hide_viewport = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = target_root
    warnings_records = []
    with warnings.catch_warnings(record=True) as exporter_warnings:
        warnings.simplefilter("always", RuntimeWarning)
        bpy.ops.export_scene.gltf(
            filepath=str(OUTPUT_GLB),
            export_format="GLB",
            use_selection=True,
            export_yup=True,
            export_apply=False,
            export_materials="EXPORT",
            export_cameras=False,
            export_lights=False,
            export_animations=True,
            export_animation_mode="ACTIONS",
            export_nla_strips=False,
            export_skins=True,
        )
    warnings_records = [{
        "category": warning.category.__name__,
        "message": str(warning.message),
        "file": warning.filename,
        "line": warning.lineno,
        "source_line": warning.line,
    } for warning in exporter_warnings]
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT_BLEND), compress=True)

    output_document, output_binary = read_glb(OUTPUT_GLB)
    output_structure = gltf_structure(output_document, output_binary)
    rig_transform_delta = compare_rig_transforms(target_document, output_document)
    input_channels = target_structure_before["animation_channel_counts"]
    output_channels = output_structure["animation_channel_counts"]
    if input_channels != output_channels:
        raise RuntimeError(f"Export changed animation channel counts: input={input_channels}, output={output_channels}")
    if max(rig_transform_delta["max_absolute_delta_by_transform"].values()) > GLTF_TRANSFORM_ROUNDTRIP_TOLERANCE:
        raise RuntimeError(f"Export changed named rig/root/branch node transforms: {rig_transform_delta}")
    for name in (LOD0_NAME, LOD1_NAME):
        expected_triangles = target_structure_before["triangles_by_node"].get(name)
        if expected_triangles is None:
            raise RuntimeError(f"Input GLB has no triangle count for actor mesh node {name}")
        if fit_meshes_after[name]["triangles"] != expected_triangles:
            raise RuntimeError(
                f"Fit changed topology count of {name}: Blender={fit_meshes_after[name]['triangles']}, "
                f"input GLB={expected_triangles}"
            )

    render_result = render_reimported_candidate(OUTPUT_GLB, VIEW_DIR)
    output_manifest = {
        "schema": "urman.shurale-face-fit-candidate.v1",
        "status": "one source-only local head fit for review; not canonical and not final art approved",
        "created_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "authoring": {
            "blender_version": bpy.app.version_string,
            "script": Path(__file__).name,
            "script_sha256": file_sha256(Path(__file__)),
            "source_to_target_method": "Rest-space nearest-surface projection of only existing LOD0/LOD1 vertices weighted to Head/Neck above the fixed Neck pivot. Original vertex counts, indices, skin weights, bone hierarchy, branch, and lower-neck/whole-body geometry are retained. Donor PBR uses a separate transferred UV layer sampled from closest donor triangles; no donor vertices are added.",
            "face_material_texture_nodes_connected_to_uv_layer": uv_layer_name,
            "donor_texture_image_node_count": image_node_count,
        },
        "inputs": {
            "frozen_hold_actor_glb": {
                "path": TARGET_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(TARGET_GLB),
                "bytes": TARGET_GLB.stat().st_size,
                "structure_before": target_structure_before,
                "read_only": True,
            },
            "face_redesign_100k_remesh_glb": {
                "path": DONOR_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": donor_hash,
                "bytes": DONOR_GLB.stat().st_size,
                "manifest_sha256": file_sha256(DONOR_MANIFEST),
                "triangles": donor_manifest["geometry"]["totals"]["triangles"],
                "read_only": True,
            },
            "face_redesign_high_source_glb": {
                "path": high_source_manifest["source"]["path"],
                "sha256": high_source_manifest["source"]["sha256"],
                "manifest_sha256": file_sha256(HIGH_SOURCE_MANIFEST),
                "read_only": True,
            },
        },
        "coordinate_fit": {
            "godot_to_blender_conversion": "(x, y, z)_Godot -> (x, -z, y)_Blender",
            "godot_pivots": {name: vec3(value) for name, value in EXPECTED_GODOT_PIVOTS.items()},
            "expected_blender_pivots": {name: vec3(value) for name, value in blender_expected_pivots.items()},
            "actual_blender_pivots": {name: vec3(value) for name, value in actual_pivots.items()},
            "pivot_delta_meters": pivot_delta,
            "source_face_anchor": vec3(source_anchor),
            "source_head_top_z": source_top_z,
            "source_projection_cut_z": DONOR_SOURCE_CUT_Z,
            "target_head_top_z_before_fit": target_head_top_z,
            "target_neck_boundary_z": neck_pivot.z,
            "target_head_pivot_z": head_pivot.z,
            "uniform_donor_scale": uniform_scale,
            "donor_yaw_degrees": 180.0,
            "donor_transform_world": matrix_list(donor_transform),
        },
        "mesh_fit": {
            "per_lod": fit_metrics,
            "protected_geometry_and_weights": protected_hashes,
            "before": {LOD0_NAME: lod0_before, LOD1_NAME: lod1_before},
            "after": fit_meshes_after,
        },
        "preserved_rig": {
            "bone_count": EXPECTED_BONES,
            "bone_rest_sha256_before_after": bone_hash_before,
            "root_transform_before_after": matrix_list(target_root_matrix_before),
            "armature_transform_before_after": matrix_list(target_armature_matrix_before),
            "branch_parent_type": target_branch.parent_type,
            "branch_parent_bone": target_branch.parent_bone,
            "branch_world_matrix_before_after": matrix_list(branch_matrix_before),
            "clips_before": clip_actions_before,
            "clips_after": output_structure["animation_names"],
            "output_animation_channel_counts": output_channels,
            "root_branch_bone_transform_delta": rig_transform_delta,
        },
        "candidate": {
            "glb": {
                "path": OUTPUT_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(OUTPUT_GLB),
                "bytes": OUTPUT_GLB.stat().st_size,
                "structure_after": output_structure,
                "exporter_runtime_warnings": warnings_records,
            },
            "blend": {
                "path": OUTPUT_BLEND.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(OUTPUT_BLEND),
                "bytes": OUTPUT_BLEND.stat().st_size,
            },
            "reimported_review": render_result,
            "views": {
                "face-pbr-close.png": render_result["head_pbr_view"],
                "head-neutral-close.png": render_result["head_neutral_view"],
                "noticed-full.png": render_result["pose_views"]["noticed"],
                "work-hold-full.png": render_result["pose_views"]["work"],
            },
        },
        "limitations": [
            "This is a head-fit source candidate only; the face, full-actor look, motion, and product art remain subject to root review.",
            "The donor projection preserves the target actor topology and existing weights; it does not create a new facial topology or facial rig.",
            "The donor source contains root-like surface detail; closest-point deformation may retain bark strands around the face and neck and must be judged in the actual reimport frames.",
            "No canonical game asset, shared runtime, JSON backlog, paid service, or input source was changed.",
        ],
    }
    OUTPUT_MANIFEST.write_text(json.dumps(json_safe(output_manifest), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "candidate_glb": str(OUTPUT_GLB),
        "blend": str(OUTPUT_BLEND),
        "manifest": str(OUTPUT_MANIFEST),
        "donor_scale": uniform_scale,
        "fit": fit_metrics,
        "preservation": protected_hashes,
        "views": render_result,
        "exporter_warnings": warnings_records,
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    if "--review-existing-clay" in sys.argv:
        if bpy.app.version_string != "4.5.12 LTS":
            raise RuntimeError(f"Expected pinned Blender 4.5.12 LTS, got {bpy.app.version_string}")
        review = render_reimported_candidate(OUTPUT_GLB, VIEW_DIR, clay_only=True)
        print(json.dumps({"review_only_existing_glb": str(OUTPUT_GLB), "views": review}, indent=2))
    else:
        main()
