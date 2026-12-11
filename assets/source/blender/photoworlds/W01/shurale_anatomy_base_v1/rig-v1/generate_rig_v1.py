#!/usr/bin/env python3
"""Fit the pinned Shurale anatomy source to the frozen v6 rig once."""

from __future__ import annotations

import hashlib
import importlib.util
import json
import math
import time
from collections import Counter
from pathlib import Path

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree


PROJECT_ROOT = Path(__file__).resolve().parents[7]
BASE_DIR = PROJECT_ROOT / "assets/source/blender/photoworlds/W01/shurale_anatomy_base_v1"
OUTPUT_DIR = BASE_DIR / "rig-v1"
VIEWS_DIR = OUTPUT_DIR / "views"
BASE_BLEND = BASE_DIR / "shurale_anatomy_base_v1.blend"
BASE_MANIFEST = BASE_DIR / "manifest.json"
V6_DIR = PROJECT_ROOT / "assets/source/blender/photoworlds/W01/shurale_character_v6/export-v1"
V6_BLEND = V6_DIR / "shurale_v1_source.blend"
V6_MANIFEST = V6_DIR / "manifest.json"
EXPORT_HELPER = PROJECT_ROOT / "assets/source/blender/photoworlds/W01/shurale_character_v4/export-package-v1.py"
BLEND_OUT = OUTPUT_DIR / "shurale_anatomy_rig_v1.blend"
MANIFEST_OUT = OUTPUT_DIR / "manifest.json"

PINNED_SHA256 = {
    "base_blend": "cc8d5827dffbd514794cc4a5c3958b595ea792f731d44fa0917e9eec510f02b8",
    "base_manifest": "1dbe075dcd03a495a3f2109d40cb139f9b1945f9edae0da70889d8ad2dfc4e34",
    "v6_blend": "5ecb9e1572f5b5f3671c1a1b5a0331cbd003f78f3a938a73df99822990559620",
    "v6_manifest": "8f879c138b2598955fd0f65e9c44147ed068f2b6161ab08e479ded4d38ff934d",
    "export_helper": "1401eb09b91127c76bfe9f2c79f1cab49f07a8f1af794a586fc1250010a68f43",
}
EXPECTED_ACTIONS = {"work", "noticed", "gesture", "speak", "yield", "step", "idle"}
EXPECTED_BODY_VERTICES = 13380
EXPECTED_BODY_POLYGONS = 13378
TARGET_LOD0_MAX_TRIANGLES = 30000
STARTED = time.monotonic()


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def require_pinned_inputs() -> dict[str, str]:
    paths = {
        "base_blend": BASE_BLEND,
        "base_manifest": BASE_MANIFEST,
        "v6_blend": V6_BLEND,
        "v6_manifest": V6_MANIFEST,
        "export_helper": EXPORT_HELPER,
    }
    hashes = {}
    for key, path in paths.items():
        if not path.is_file():
            raise RuntimeError(f"Missing pinned rig-fit input: {path}")
        actual = sha256(path)
        expected = PINNED_SHA256[key]
        if actual != expected:
            raise RuntimeError(f"Pinned {key} SHA changed: {actual} != {expected}")
        hashes[key] = actual
    return hashes


def import_export_helpers():
    spec = importlib.util.spec_from_file_location("shurale_v6_export_helpers", EXPORT_HELPER)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Cannot load existing v6 exporter helpers from {EXPORT_HELPER}")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.configure_profile("v6")
    return module


def matrix_close(a, b, tolerance=1e-7) -> bool:
    return max(abs(a[row][col] - b[row][col]) for row in range(4) for col in range(4)) <= tolerance


def matrix_values(matrix):
    return [[round(float(matrix[row][col]), 9) for col in range(4)] for row in range(4)]


def vector_values(vector):
    return [round(float(value), 6) for value in vector]


def contact_record(contact):
    return {
        "branch_point_root_local_m": vector_values(contact["branch_point"]),
        "hand_point_root_local_m": vector_values(contact["hand_point"]),
        "distance_m": round(float(contact["distance_m"]), 6),
    }


def action_signature(actions):
    result = {}
    for action in sorted(actions, key=lambda item: item.name):
        curves = []
        for curve in getattr(action, "fcurves", []):
            points = [
                [round(float(point.co.x), 6), round(float(point.co.y), 9), point.interpolation]
                for point in curve.keyframe_points
            ]
            curves.append([curve.data_path, int(curve.array_index), points])
        result[action.name] = {
            "frame_range": [round(float(value), 6) for value in action.frame_range],
            "curves": curves,
        }
    return result


def rig_signature(rig):
    return {
        bone.name: {
            "parent": bone.parent.name if bone.parent else None,
            "head": vector_values(bone.head_local),
            "tail": vector_values(bone.tail_local),
            "matrix_local": matrix_values(bone.matrix_local),
            "use_deform": bool(bone.use_deform),
        }
        for bone in rig.data.bones
    }


def object_transform_signature(obj):
    return {
        "location": vector_values(obj.location),
        "rotation_euler": vector_values(obj.rotation_euler),
        "scale": vector_values(obj.scale),
        "matrix_world": matrix_values(obj.matrix_world),
    }


def component_groups(mesh):
    parent = list(range(len(mesh.vertices)))
    rank = [0] * len(mesh.vertices)

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    def union(left, right):
        root_left = find(left)
        root_right = find(right)
        if root_left == root_right:
            return
        if rank[root_left] < rank[root_right]:
            root_left, root_right = root_right, root_left
        parent[root_right] = root_left
        if rank[root_left] == rank[root_right]:
            rank[root_left] += 1

    for polygon in mesh.polygons:
        vertices = list(polygon.vertices)
        if len(vertices) > 1:
            first = vertices[0]
            for other in vertices[1:]:
                union(first, other)

    groups = {}
    for vertex in mesh.vertices:
        groups.setdefault(find(vertex.index), {"vertices": [], "polygons": []})["vertices"].append(vertex.index)
    for polygon in mesh.polygons:
        groups[find(polygon.vertices[0])]["polygons"].append(polygon.index)
    return sorted(groups.values(), key=lambda item: (min(item["vertices"]), -len(item["polygons"])))


def component_metrics(source_obj, components):
    material_names = [material.name if material else "<none>" for material in source_obj.data.materials]
    records = []
    for component in components:
        polygon_ids = component["polygons"]
        vertices = component["vertices"]
        materials = sorted({material_names[source_obj.data.polygons[index].material_index]
                            for index in polygon_ids})
        points = [source_obj.data.vertices[index].co for index in vertices]
        records.append({
            "vertices": len(vertices),
            "polygons": len(polygon_ids),
            "triangles": sum(max(1, len(source_obj.data.polygons[index].vertices) - 2) for index in polygon_ids),
            "materials": materials,
            "bounds_min": [round(min(point[axis] for point in points), 6) for axis in range(3)],
            "bounds_max": [round(max(point[axis] for point in points), 6) for axis in range(3)],
        })
    return records


def build_fitted_mesh(source_obj, rig_matrix_world, root_matrix_world):
    source_mesh = source_obj.data
    source_components = component_groups(source_mesh)
    records = component_metrics(source_obj, source_components)
    body_component_index = max(range(len(source_components)), key=lambda i: len(source_components[i]["polygons"]))
    body_component = source_components[body_component_index]
    if len(body_component["vertices"]) != EXPECTED_BODY_VERTICES or len(body_component["polygons"]) != EXPECTED_BODY_POLYGONS:
        raise RuntimeError(
            "Pinned HM08 body component topology mismatch: "
            f"{len(body_component['vertices'])} vertices / {len(body_component['polygons'])} faces"
        )
    if min(body_component["vertices"]) != 0 or max(body_component["vertices"]) != EXPECTED_BODY_VERTICES - 1:
        raise RuntimeError("Pinned HM08 body vertices are no longer one contiguous original source group")

    material_names = [material.name if material else "<none>" for material in source_mesh.materials]
    retained_components = []
    removed_pupil_components = []
    retained_eye_components = 0
    retained_horn_components = 0
    for index, component in enumerate(source_components):
        materials = {material_names[source_mesh.polygons[poly_id].material_index] for poly_id in component["polygons"]}
        if any("pupil clay" in material.lower() for material in materials):
            removed_pupil_components.append(component)
            continue
        retained_components.append(component)
        if any("deep eye clay" in material.lower() for material in materials):
            retained_eye_components += 1
        if index != body_component_index and any("neutral clay" in material.lower() for material in materials):
            retained_horn_components += 1
    if retained_eye_components != 2 or retained_horn_components != 1 or len(removed_pupil_components) != 4:
        raise RuntimeError(
            "Expected two retained deep eye globes, one retained horn, and four optional iris/pupil islands; "
            f"got globes={retained_eye_components}, horn={retained_horn_components}, "
            f"removed={len(removed_pupil_components)}, components={records}"
        )

    retained_vertex_ids = sorted({vertex_id for component in retained_components for vertex_id in component["vertices"]})
    vertex_remap = {old: new for new, old in enumerate(retained_vertex_ids)}
    vertices_source_root = []
    root_inverse = root_matrix_world.inverted()
    yaw = rig_matrix_world.to_euler().z
    yaw_matrix = Matrix.Rotation(yaw, 4, "Z")
    world_to_rig = rig_matrix_world.inverted()
    for old_index in retained_vertex_ids:
        world_point = source_obj.matrix_world @ source_mesh.vertices[old_index].co
        source_root_point = root_inverse @ world_point
        canonical_root_point = root_matrix_world @ (yaw_matrix @ source_root_point)
        vertices_source_root.append(world_to_rig @ canonical_root_point)

    retained_polygon_ids = sorted(poly_id for component in retained_components for poly_id in component["polygons"])
    faces = []
    polygon_metadata = []
    for old_polygon_id in retained_polygon_ids:
        polygon = source_mesh.polygons[old_polygon_id]
        faces.append(tuple(vertex_remap[index] for index in polygon.vertices))
        polygon_metadata.append({
            "material_index": int(polygon.material_index),
            "use_smooth": bool(polygon.use_smooth),
        })

    fitted_mesh = bpy.data.meshes.new("Shurale anatomy rig fit v1 mesh")
    fitted_mesh.from_pydata([tuple(point) for point in vertices_source_root], [], faces)
    for material in source_mesh.materials:
        fitted_mesh.materials.append(material)
    fitted_mesh.update(calc_edges=True)
    for polygon, metadata in zip(fitted_mesh.polygons, polygon_metadata):
        polygon.material_index = metadata["material_index"]
        polygon.use_smooth = metadata["use_smooth"]

    for source_layer in source_mesh.uv_layers:
        output_layer = fitted_mesh.uv_layers.new(name=source_layer.name)
        for output_polygon, source_polygon_id in zip(fitted_mesh.polygons, retained_polygon_ids):
            source_polygon = source_mesh.polygons[source_polygon_id]
            if output_polygon.loop_total != source_polygon.loop_total:
                raise RuntimeError(f"UV loop count changed while rebuilding face {source_polygon_id}")
            for offset in range(output_polygon.loop_total):
                output_loop = output_polygon.loop_start + offset
                source_loop = source_polygon.loop_start + offset
                output_layer.data[output_loop].uv = source_layer.data[source_loop].uv

    source_edge_lookup = {
        tuple(sorted(edge.vertices)): edge.index
        for edge in source_mesh.edges
    }
    output_edge_lookup = {
        tuple(sorted((retained_vertex_ids[edge.vertices[0]], retained_vertex_ids[edge.vertices[1]]))): edge.index
        for edge in fitted_mesh.edges
    }
    for source_attribute in source_mesh.color_attributes:
        output_attribute = fitted_mesh.color_attributes.new(
            name=source_attribute.name,
            type=source_attribute.data_type,
            domain=source_attribute.domain,
        )
        if source_attribute.domain == "POINT":
            source_ids = retained_vertex_ids
        elif source_attribute.domain == "CORNER":
            source_ids = [
                source_mesh.polygons[source_poly_id].loop_start + offset
                for source_poly_id in retained_polygon_ids
                for offset in range(source_mesh.polygons[source_poly_id].loop_total)
            ]
        elif source_attribute.domain == "FACE":
            source_ids = retained_polygon_ids
        elif source_attribute.domain == "EDGE":
            source_ids = [
                source_edge_lookup[edge_key]
                for edge_key in output_edge_lookup
            ]
        else:
            raise RuntimeError(f"Unsupported source color attribute domain {source_attribute.domain!r}")
        if len(source_ids) != len(output_attribute.data):
            raise RuntimeError(f"Color attribute {source_attribute.name!r} length changed during source fit")
        for output_index, source_index in enumerate(source_ids):
            output_attribute.data[output_index].color = source_attribute.data[source_index].color

    # Confirm the original closed body surface survives byte-for-byte in face connectivity.
    original_body_faces = [tuple(source_mesh.polygons[poly_id].vertices) for poly_id in body_component["polygons"]]
    output_body_faces = [
        tuple(retained_vertex_ids[index] for index in polygon.vertices)
        for polygon, poly_id in zip(fitted_mesh.polygons, retained_polygon_ids)
        if poly_id in set(body_component["polygons"])
    ]
    if original_body_faces != output_body_faces:
        raise RuntimeError("Body topology/connectivity changed while constructing the rig-fit mesh")

    source_topology = {
        "components": records,
        "body_vertices": len(body_component["vertices"]),
        "body_polygons": len(body_component["polygons"]),
        "body_triangles": sum(max(1, len(source_mesh.polygons[index].vertices) - 2) for index in body_component["polygons"]),
        "removed_optional_iris_pupil": {
            "components": len(removed_pupil_components),
            "vertices": sum(len(component["vertices"]) for component in removed_pupil_components),
            "polygons": sum(len(component["polygons"]) for component in removed_pupil_components),
            "reason": "Keep source eye globes and reduce redundant neutral-clay iris/pupil islands within the LOD0 budget; no body surface is erased.",
        },
        "retained_eye_globe_components": retained_eye_components,
        "retained_horn_components": retained_horn_components,
        "retained_vertices": len(retained_vertex_ids),
        "retained_polygons": len(retained_polygon_ids),
        "retained_triangles": sum(max(1, len(face) - 2) for face in faces),
        "preserved_uv_layers": [layer.name for layer in source_mesh.uv_layers],
        "preserved_color_attributes": [
            {"name": attribute.name, "domain": attribute.domain, "type": attribute.data_type}
            for attribute in source_mesh.color_attributes
        ],
        "body_connectivity_preserved": True,
        "source_face_material_and_smooth_flags_preserved": True,
    }
    body_vertex_set = set(body_component["vertices"])
    rigid_head_vertex_indices = sorted({
        vertex_remap[vertex_id]
        for component in retained_components
        if not set(component["vertices"]).issubset(body_vertex_set)
        for vertex_id in component["vertices"]
    })
    return fitted_mesh, source_topology, rigid_head_vertex_indices


def automatic_weights(candidate, rig, bone_names, rigid_head_vertex_indices):
    for group in list(candidate.vertex_groups):
        candidate.vertex_groups.remove(group)
    for modifier in list(candidate.modifiers):
        candidate.modifiers.remove(modifier)

    intended_world = candidate.matrix_world.copy()
    source_coordinates = [vertex.co.copy() for vertex in candidate.data.vertices]
    candidate.parent = None
    candidate.matrix_world = intended_world
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    candidate.select_set(True)
    bpy.context.view_layer.objects.active = rig
    result = bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    if "FINISHED" not in result:
        raise RuntimeError(f"Blender armature-auto weight operation did not finish: {result}")
    bpy.context.view_layer.update()
    if candidate.parent != rig:
        raise RuntimeError("Blender armature-auto did not attach the candidate to the pinned rig")

    residual = rig.matrix_world.inverted() @ candidate.matrix_world
    if any(not math.isfinite(value) for row in residual for value in row):
        raise RuntimeError("Blender armature-auto produced a non-finite object-to-rig transform")
    if len(candidate.data.vertices) != len(source_coordinates):
        raise RuntimeError("Blender armature-auto changed source topology while assigning skin weights")
    for vertex, source_coordinate in zip(candidate.data.vertices, source_coordinates):
        vertex.co = source_coordinate
    candidate.parent = rig
    candidate.parent_type = "OBJECT"
    candidate.matrix_parent_inverse = Matrix.Identity(4)
    candidate.location = (0.0, 0.0, 0.0)
    candidate.rotation_euler = (0.0, 0.0, 0.0)
    candidate.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()
    if not matrix_close(candidate.matrix_world, rig.matrix_world):
        raise RuntimeError("Automatic weight object transform could not be normalized to canonical rig-local identity")

    head_group = candidate.vertex_groups.get("head")
    if head_group is None:
        raise RuntimeError("Blender armature-auto omitted the canonical head group")
    if rigid_head_vertex_indices:
        for group in candidate.vertex_groups:
            if group != head_group:
                try:
                    group.remove(rigid_head_vertex_indices)
                except RuntimeError:
                    pass
        head_group.add(rigid_head_vertex_indices, 1.0, "REPLACE")

    armature_modifiers = [modifier for modifier in candidate.modifiers if modifier.type == "ARMATURE"]
    for modifier in list(candidate.modifiers):
        if modifier.type != "ARMATURE":
            candidate.modifiers.remove(modifier)
    if len(armature_modifiers) != 1:
        raise RuntimeError(f"Blender armature-auto produced {len(armature_modifiers)} armature modifiers")
    skin = armature_modifiers[0]
    skin.object = rig
    skin.use_vertex_groups = True
    skin.use_bone_envelopes = False

    missing = [bone_name for bone_name in candidate.vertex_groups.keys() if bone_name not in bone_names]
    if missing:
        raise RuntimeError(f"Blender armature-auto produced non-rig vertex groups: {missing[:8]}")
    return {
        "method": "Blender's built-in ARMATURE_AUTO heat weights on the closed source anatomy mesh; detached eye-globe and horn islands are explicitly assigned to the canonical head bone; existing exporter top-four normalized pruning follows.",
        "destination_vertices": len(candidate.data.vertices),
        "destination_groups_before_prune": len(candidate.vertex_groups),
        "rigid_head_island_vertices": len(rigid_head_vertex_indices),
        "object_to_rig_residual_after_parenting": matrix_values(residual),
        "source_coordinates_preserved_after_weighting": True,
        "armature_auto_operator": "FINISHED",
    }


def mesh_world_bounds(obj, root):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh(preserve_all_data_layers=True, depsgraph=depsgraph)
    try:
        points = [root.matrix_world.inverted() @ (evaluated.matrix_world @ vertex.co) for vertex in mesh.vertices]
    finally:
        evaluated.to_mesh_clear()
    return (
        [min(point[axis] for point in points) for axis in range(3)],
        [max(point[axis] for point in points) for axis in range(3)],
    )


def surface_distance_by_bones(mesh_obj, rig, bone_names):
    mesh = mesh_obj.data
    points = [vertex.co.copy() for vertex in mesh.vertices]
    polygons = [list(polygon.vertices) for polygon in mesh.polygons]
    tree = BVHTree.FromPolygons(points, polygons, all_triangles=False)
    result = {}
    for name in bone_names:
        bone = rig.data.bones.get(name)
        if bone is None:
            continue
        for suffix, point in (("head", bone.head_local), ("tail", bone.tail_local)):
            nearest = tree.find_nearest(point)
            result[f"{name}.{suffix}"] = round(float(nearest[3]), 5) if nearest else None
    return result


def measure_hand_contact(body, branch, helpers, bone_names, side):
    hand_prefixes = ("hand_", "thumb_", "index_", "middle_", "ring_", "pinky_")
    contact_bones = {
        name for name in bone_names
        if name == f"hand_{side}" or (name.endswith(f"_{side}") and name.startswith(hand_prefixes))
    }
    group_index_to_name = {group.index: group.name for group in body.vertex_groups}
    selected = [
        vertex.index for vertex in body.data.vertices
        if any(
            group_index_to_name.get(assignment.group) in contact_bones and assignment.weight >= 0.02
            for assignment in vertex.groups
        )
    ]
    if not selected:
        raise RuntimeError(
            f"Automatic skinning assigned no vertices to the canonical {side} hand/finger bones; "
            f"groups={sorted(body.vertex_groups.keys())}; candidate_bones={sorted(contact_bones)}"
        )
    temporary_group = body.vertex_groups.new(name=f"ShuraleTemporaryHandContact_{side}")
    for vertex_index in selected:
        temporary_group.add([vertex_index], 1.0, "REPLACE")
    try:
        contact = contact_record(helpers.find_branch_hand_contact(body, branch, temporary_group.name))
    finally:
        body.vertex_groups.remove(temporary_group)
    return {"contact": contact, "selected_bone_groups": sorted(contact_bones), "selected_vertices": len(selected)}


def set_render_defaults(scene):
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    scene.render.image_settings.color_depth = "8"


def render_current(scene, output: Path, view: str, cameras):
    scene.camera = cameras[view]
    scene.render.filepath = str(output)
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True)


def save_pose(rig):
    return {
        bone.name: {
            "rotation_mode": bone.rotation_mode,
            "location": bone.location.copy(),
            "scale": bone.scale.copy(),
            "rotation_euler": bone.rotation_euler.copy(),
            "rotation_quaternion": bone.rotation_quaternion.copy(),
            "rotation_axis_angle": tuple(bone.rotation_axis_angle),
        }
        for bone in rig.pose.bones
    }


def restore_pose(rig, saved):
    for name, values in saved.items():
        bone = rig.pose.bones[name]
        bone.rotation_mode = values["rotation_mode"]
        bone.location = values["location"]
        bone.scale = values["scale"]
        bone.rotation_euler = values["rotation_euler"]
        bone.rotation_quaternion = values["rotation_quaternion"]
        bone.rotation_axis_angle = values["rotation_axis_angle"]


def snapshot_branch(branch):
    return {
        "parent": branch.parent.name if branch.parent else None,
        "parent_type": branch.parent_type,
        "parent_bone": branch.parent_bone,
        "matrix_world": branch.matrix_world.copy(),
        "matrix_basis": branch.matrix_basis.copy(),
        "matrix_parent_inverse": branch.matrix_parent_inverse.copy(),
        "location": branch.location.copy(),
        "rotation_euler": branch.rotation_euler.copy(),
        "scale": branch.scale.copy(),
    }


def main():
    INPUT_HASHES = require_pinned_inputs()
    helpers = import_export_helpers()
    bpy.ops.wm.open_mainfile(filepath=str(V6_BLEND))
    scene = bpy.context.scene
    root = bpy.data.objects.get("ShuraleRoot")
    rig = bpy.data.objects.get("ShuraleRig")
    old_lod0 = bpy.data.objects.get("ShuraleBody_LOD0")
    old_lod1 = bpy.data.objects.get("ShuraleBody_LOD1")
    branch = bpy.data.objects.get("ShuraleWorkBranch")
    if not all((root, rig, old_lod0, old_lod1, branch)):
        raise RuntimeError("Pinned v6 blend is missing root, rig, both LODs, or work branch")
    if len(rig.data.bones) != 53:
        raise RuntimeError(f"Expected canonical 53-bone rig; got {len(rig.data.bones)}")
    if {action.name for action in bpy.data.actions} != EXPECTED_ACTIONS:
        raise RuntimeError(f"Pinned v6 clip set changed: {sorted(action.name for action in bpy.data.actions)}")

    root_transform_before = object_transform_signature(root)
    rig_transform_before = object_transform_signature(rig)
    root_matrix_before = root.matrix_world.copy()
    rig_matrix_before = rig.matrix_world.copy()
    bones_before = rig_signature(rig)
    actions_before = action_signature(bpy.data.actions)
    branch_before = snapshot_branch(branch)
    action_before = rig.animation_data.action if rig.animation_data else None
    frame_before = scene.frame_current
    pose_before = save_pose(rig)

    # Rest-state v6 geometry supplies the rig-local skin field. No actions,
    # bones, transforms, branch placement, or contacts are authored here.
    rig.animation_data_create()
    rig.animation_data.action = None
    helpers.reset_pose(rig)
    scene.frame_set(1)
    bpy.context.view_layer.update()

    rig_scale = rig.matrix_world.to_scale()
    if max(rig_scale) - min(rig_scale) > 1e-5 or min(rig_scale) <= 0:
        raise RuntimeError(f"Canonical rig transform is not positive uniform scale: {tuple(rig_scale)}")
    rig_euler = rig.matrix_world.to_euler()
    if abs(rig_euler.x) > 1e-5 or abs(rig_euler.y) > 1e-5:
        raise RuntimeError(f"Canonical rig has unexpected non-yaw rotation: {tuple(rig_euler)}")
    rig_yaw = float(rig_euler.z)
    if abs(abs(rig_yaw) - math.pi) > 1e-5:
        raise RuntimeError(f"Expected preserved v6 180-degree facing yaw; got {math.degrees(rig_yaw):.6f}")

    with bpy.data.libraries.load(str(BASE_BLEND), link=False) as (data_from, data_to):
        source_name = next((name for name in data_from.objects if name.startswith("Shurale anatomy base v1 | hm08 body topology")), None)
        if source_name is None:
            raise RuntimeError(f"Pinned anatomy blend is missing the expected source mesh; objects={list(data_from.objects)}")
        data_to.objects = [source_name]
    source_obj = next((obj for obj in data_to.objects if obj), None)
    if source_obj is None:
        raise RuntimeError("Could not append the pinned anatomy source object")
    scene.collection.objects.link(source_obj)
    for modifier in list(source_obj.modifiers):
        source_obj.modifiers.remove(modifier)
    source_bounds = (
        [min(vertex.co[axis] for vertex in source_obj.data.vertices) for axis in range(3)],
        [max(vertex.co[axis] for vertex in source_obj.data.vertices) for axis in range(3)],
    )
    source_height = source_bounds[1][2] - source_bounds[0][2]
    if abs(source_bounds[0][2]) > 0.002 or not 2.30 <= source_height <= 2.38:
        raise RuntimeError(f"Pinned anatomy source feet/height changed: bounds={source_bounds}")

    fitted_mesh, topology_info, rigid_head_vertex_indices = build_fitted_mesh(source_obj, rig.matrix_world, root.matrix_world)
    fitted_obj = bpy.data.objects.new("ShuraleBody_LOD0", fitted_mesh)
    runtime_collection = bpy.data.collections.new("Shurale_Runtime_Visual")
    scene.collection.children.link(runtime_collection)
    runtime_collection.objects.link(fitted_obj)
    fitted_obj.parent = rig
    fitted_obj.parent_type = "OBJECT"
    fitted_obj.matrix_parent_inverse = Matrix.Identity(4)
    fitted_obj.location = (0.0, 0.0, 0.0)
    fitted_obj.rotation_euler = (0.0, 0.0, 0.0)
    fitted_obj.scale = (1.0, 1.0, 1.0)
    fitted_obj.hide_render = False
    fitted_obj.hide_viewport = False
    fitted_obj.hide_set(False)
    fitted_obj["candidate_stage"] = "shurale_anatomy_base_v1_rig_fit_v1"
    fitted_obj["input_anatomy_sha256"] = INPUT_HASHES["base_blend"]
    fitted_obj["input_rig_sha256"] = INPUT_HASHES["v6_blend"]
    fitted_obj["rest_coordinates"] = "Mapped to canonical v6 rig-local coordinates while preserving the HM08 source's 2.34m proportions and actor-facing yaw."

    candidate_triangles = helpers.triangulated_count(fitted_mesh)
    if candidate_triangles > TARGET_LOD0_MAX_TRIANGLES:
        raise RuntimeError(
            "Anatomy source exceeds the 30k LOD0 budget after removing only optional neutral iris/pupil islands: "
            f"{candidate_triangles} triangles"
        )
    bone_names = set(rig.data.bones.keys())
    transfer_info = automatic_weights(fitted_obj, rig, bone_names, rigid_head_vertex_indices)
    prune_info = helpers.prune_weights(fitted_obj, bone_names)
    skin_modifiers = [modifier for modifier in fitted_obj.modifiers if modifier.type == "ARMATURE"]
    if len(skin_modifiers) != 1:
        raise RuntimeError(f"Expected one automatic armature modifier, got {len(skin_modifiers)}")
    fitted_obj["triangle_count"] = candidate_triangles
    fitted_obj["lod_role"] = "rig-fit source LOD0; visible by default in this review candidate"
    transfer_info["post_prune"] = prune_info

    # The original v6 LODs are replaced only in this new output document.
    for old in (old_lod0, old_lod1):
        old_mesh = old.data if old.type == "MESH" else None
        bpy.data.objects.remove(old, do_unlink=True)
        if old_mesh and old_mesh.users == 0:
            bpy.data.meshes.remove(old_mesh)
    fitted_obj.name = helpers.LOD0_NAME
    fitted_obj.data.name = f"{helpers.LOD0_NAME}Mesh"
    source_mesh_data = source_obj.data
    bpy.data.objects.remove(source_obj, do_unlink=True)
    if source_mesh_data.users == 0:
        bpy.data.meshes.remove(source_mesh_data)

    lod1, lod1_prune = helpers.make_lod1(fitted_obj, rig, runtime_collection, bone_names)
    lod1.hide_render = True
    lod1.hide_viewport = False
    lod1.hide_set(False)
    lod1_triangles = helpers.triangulated_count(lod1.data)

    if len(fitted_obj.data.vertices) != topology_info["retained_vertices"]:
        raise RuntimeError("Saved LOD0 mesh vertex count does not match its source-fit record")
    if len(rig.data.bones) != 53 or set(action.name for action in bpy.data.actions) != EXPECTED_ACTIONS:
        raise RuntimeError("Rig or animation inventory changed while creating the fitted source candidate")
    if not matrix_close(root.matrix_world, root_matrix_before) or not matrix_close(rig.matrix_world, rig_matrix_before):
        raise RuntimeError("Canonical root or rig object transform changed during the fit")
    if rig_signature(rig) != bones_before:
        raise RuntimeError("Canonical bone hierarchy or rest transforms changed during the fit")
    if action_signature(bpy.data.actions) != actions_before:
        raise RuntimeError("Canonical action curves changed during the fit")
    if branch.parent.name != branch_before["parent"] or branch.parent_type != branch_before["parent_type"] or branch.parent_bone != branch_before["parent_bone"]:
        raise RuntimeError("Canonical branch parenting changed during the fit")
    if (not matrix_close(branch.matrix_basis, branch_before["matrix_basis"])
            or not matrix_close(branch.matrix_parent_inverse, branch_before["matrix_parent_inverse"])
            or (branch.location - branch_before["location"]).length > 1e-7
            or max(abs(float(branch.rotation_euler[index] - branch_before["rotation_euler"][index])) for index in range(3)) > 1e-7
            or (branch.scale - branch_before["scale"]).length > 1e-7):
        raise RuntimeError("Canonical branch local transform data changed during the fit")

    rest_bounds_min, rest_bounds_max = mesh_world_bounds(fitted_obj, root)
    rest_height = rest_bounds_max[2] - rest_bounds_min[2]
    if rest_bounds_min[2] < -0.002 or rest_bounds_min[2] > 0.002:
        raise RuntimeError(f"Fitted mesh feet no longer rest at root z=0: {rest_bounds_min[2]:.6f}m")
    if not 2.32 <= rest_height <= 2.48:
        raise RuntimeError(f"Fitted rig candidate height is outside the existing actor range: {rest_height:.6f}m")
    if candidate_triangles > TARGET_LOD0_MAX_TRIANGLES or lod1_triangles >= candidate_triangles:
        raise RuntimeError(f"LOD triangle validation failed: LOD0={candidate_triangles}, LOD1={lod1_triangles}")

    landmark_bones = [
        name for name in (
            "head", "neck_01", "spine_03", "clavicle_l", "clavicle_r",
            "upperarm_l", "upperarm_r", "forearm_l", "forearm_r",
            "hand_l", "hand_r", "thigh_l", "thigh_r", "calf_l", "calf_r",
            "foot_l", "foot_r", "toe_l", "toe_r",
            "index_01_l", "index_01_r", "thumb_01_l", "thumb_01_r",
        ) if rig.data.bones.get(name)
    ]
    surface_distances = surface_distance_by_bones(fitted_obj, rig, landmark_bones)

    # Evaluate the existing work action and measure its preserved branch support.
    work_action = bpy.data.actions.get("work")
    if work_action is None:
        raise RuntimeError("Pinned v6 work action is missing")
    rig.animation_data.action = work_action
    scene.frame_set(15)
    bpy.context.view_layer.update()
    work_contact = measure_hand_contact(fitted_obj, branch, helpers, bone_names, "l")

    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.view_settings.view_transform = "AgX"
    set_render_defaults(scene)
    cameras = helpers.setup_v6_review_cameras(scene)
    helpers.REVIEW_CAMERAS.clear()
    helpers.REVIEW_CAMERAS.update(cameras)
    lod1.hide_render = True
    render_records = []

    helpers.reset_pose(rig)
    rig.animation_data.action = None
    scene.frame_set(1)
    bpy.context.view_layer.update()
    rest_path = VIEWS_DIR / "rest-full.png"
    render_current(scene, rest_path, "full", cameras)
    render_records.append({"path": str(rest_path.relative_to(PROJECT_ROOT)), "view": "full rest pose"})

    for action_name, frame, filename, camera in (
        ("work", 15, "work-full.png", "full"),
        ("work", 15, "work-hands.png", "hands"),
        ("noticed", 18, "noticed-full.png", "full"),
        ("gesture", 15, "gesture-full.png", "full"),
    ):
        output = VIEWS_DIR / filename
        helpers.render_frame(scene, rig, action_name, frame, output, camera)
        render_records.append({
            "path": str(output.relative_to(PROJECT_ROOT)),
            "view": f"{action_name} frame {frame} / {camera}",
        })

    # Restore the frozen source scene's current state, then save the one review candidate.
    rig.animation_data.action = action_before
    restore_pose(rig, pose_before)
    scene.frame_set(frame_before)
    bpy.context.view_layer.update()
    if rig.animation_data.action != action_before:
        raise RuntimeError("Original active action state was not restored after review renders")
    if not matrix_close(root.matrix_world, root_matrix_before) or not matrix_close(rig.matrix_world, rig_matrix_before):
        raise RuntimeError("Root/rig transforms changed during animation review renders")
    if not matrix_close(branch.matrix_world, branch_before["matrix_world"]):
        raise RuntimeError("Branch world transform changed during animation review renders")

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    render_hashes = {record["path"]: sha256(PROJECT_ROOT / record["path"]) for record in render_records}
    body_landmarks = {
        name: {
            "head_rig_local": vector_values(rig.data.bones[name].head_local),
            "tail_rig_local": vector_values(rig.data.bones[name].tail_local),
            "surface_distance_m": {
                "head": surface_distances.get(f"{name}.head"),
                "tail": surface_distances.get(f"{name}.tail"),
            },
        }
        for name in landmark_bones
    }
    manifest = {
        "candidate": "Shurale anatomy base v1 / canonical v6 rig fit v1",
        "status": "one source-only rig-fit candidate for root review; no canonical promotion",
        "scope": "The pinned licensed HM08 anatomy base is fitted to the frozen v6 skeleton, actions, branch, and contact using transferred normalized skin weights. No anatomy, topology, rig, action, canonical asset, or runtime code was edited.",
        "inputs": {
            "anatomy_blend": {"path": str(BASE_BLEND.relative_to(PROJECT_ROOT)), "sha256": INPUT_HASHES["base_blend"]},
            "anatomy_manifest": {"path": str(BASE_MANIFEST.relative_to(PROJECT_ROOT)), "sha256": INPUT_HASHES["base_manifest"]},
            "canonical_v6_source_blend": {"path": str(V6_BLEND.relative_to(PROJECT_ROOT)), "sha256": INPUT_HASHES["v6_blend"]},
            "canonical_v6_manifest": {"path": str(V6_MANIFEST.relative_to(PROJECT_ROOT)), "sha256": INPUT_HASHES["v6_manifest"]},
            "existing_exporter_helpers": {"path": str(EXPORT_HELPER.relative_to(PROJECT_ROOT)), "sha256": INPUT_HASHES["export_helper"]},
        },
        "coordinate_fit": {
            "root_transform_before": root_transform_before,
            "rig_transform_before": rig_transform_before,
            "rig_scale_xyz": vector_values(rig_scale),
            "rig_yaw_degrees_about_z": round(math.degrees(rig_yaw), 6),
            "coordinate_method": "Source world coordinates are mapped through the actor root, rotated by the preserved rig facing yaw around the actor root, then transformed into the canonical rig-local space. Uniform rig scale and object translation are accounted for by the inverse canonical rig world matrix.",
            "source_bounds_m_before_fit": {"min": vector_values(source_bounds[0]), "max": vector_values(source_bounds[1])},
            "source_height_m_before_fit": round(source_height, 6),
            "fitted_root_bounds_m_rest": {"min": vector_values(rest_bounds_min), "max": vector_values(rest_bounds_max)},
            "fitted_height_m_rest": round(rest_height, 6),
            "rest_skeleton_landmarks_rig_local": body_landmarks,
        },
        "geometry": {
            "source_components": topology_info["components"],
            "body_source_topology": {
                "vertices": topology_info["body_vertices"],
                "polygons": topology_info["body_polygons"],
                "triangles": topology_info["body_triangles"],
                "connectivity_preserved": topology_info["body_connectivity_preserved"],
            },
            "retained_optional_geometry": {
                "eye_globe_components": topology_info["retained_eye_globe_components"],
                "horn_components": topology_info["retained_horn_components"],
                "removed_iris_pupil": topology_info["removed_optional_iris_pupil"],
            },
            "lod0": {
                "vertices": len(fitted_obj.data.vertices),
                "polygons": len(fitted_obj.data.polygons),
                "triangles": candidate_triangles,
            },
            "lod1": {
                "vertices": len(lod1.data.vertices),
                "polygons": len(lod1.data.polygons),
                "triangles": lod1_triangles,
                "decimate_ratio": 0.43,
            },
        },
        "skinning": {
            **transfer_info,
            "lod0": prune_info,
            "lod1": lod1_prune,
            "normalized": bool(prune_info["normalized"] and lod1_prune["normalized"]),
            "maximum_influences": max(prune_info["max_influences"], lod1_prune["max_influences"]),
        },
        "preservation_checks": {
            "bone_count": len(rig.data.bones),
            "bone_hierarchy_and_rest_transforms_unchanged": rig_signature(rig) == bones_before,
            "action_names": sorted(action.name for action in bpy.data.actions),
            "action_curves_unchanged": action_signature(bpy.data.actions) == actions_before,
            "root_transform_unchanged": object_transform_signature(root) == root_transform_before,
            "rig_transform_unchanged": object_transform_signature(rig) == rig_transform_before,
            "work_branch_parent": branch_before["parent"],
            "work_branch_parent_bone": branch_before["parent_bone"],
            "work_branch_transform_unchanged": matrix_close(branch.matrix_world, branch_before["matrix_world"]),
            "source_contacts": {"work_frame": 15, "left_hand_to_branch": work_contact},
        },
        "validation": {
            "root_feet_z_zero_within_2mm": abs(rest_bounds_min[2]) <= 0.002,
            "actor_height_within_2.32_2.48m": 2.32 <= rest_height <= 2.48,
            "lod0_under_30000_triangles": candidate_triangles <= TARGET_LOD0_MAX_TRIANGLES,
            "lod1_smaller_than_lod0": lod1_triangles < candidate_triangles,
            "skin_normalized_max4": bool(prune_info["normalized"] and lod1_prune["normalized"] and max(prune_info["max_influences"], lod1_prune["max_influences"]) <= 4),
            "53_bones_7_actions": len(rig.data.bones) == 53 and set(action.name for action in bpy.data.actions) == EXPECTED_ACTIONS,
            "all_source_vertices_finite": all(math.isfinite(value) for vertex in fitted_obj.data.vertices for value in vertex.co),
        },
        "views": [{**record, "sha256": render_hashes[record["path"]]} for record in render_records],
        "output": {
            "blend": str(BLEND_OUT.relative_to(PROJECT_ROOT)),
            "blend_sha256": sha256(BLEND_OUT),
            "manifest": str(MANIFEST_OUT.relative_to(PROJECT_ROOT)),
            "generator": str(Path(__file__).relative_to(PROJECT_ROOT)),
            "generator_sha256": sha256(Path(__file__).resolve()),
            "blender_version": bpy.app.version_string,
            "elapsed_seconds": round(time.monotonic() - STARTED, 3),
        },
    }
    MANIFEST_OUT.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "output_blend": str(BLEND_OUT),
        "blend_sha256": manifest["output"]["blend_sha256"],
        "lod0_triangles": candidate_triangles,
        "lod1_triangles": lod1_triangles,
        "height_m": round(rest_height, 6),
        "work_contact": work_contact,
        "view_paths": [record["path"] for record in render_records],
        "manifest": str(MANIFEST_OUT),
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
