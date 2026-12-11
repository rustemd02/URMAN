"""Build one source-only LOD1 from the welded, unchanged PBR-candidate LOD0."""

from __future__ import annotations

import bmesh
import hashlib
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
PBR_DIR = ROOT.parent
INPUT = PBR_DIR / "shurale-meshy-v3-motion-pbr-v1.glb"
OUTPUT = ROOT / "shurale-meshy-v3-motion-lod1-rebuild-v1.glb"
MANIFEST = ROOT / "manifest.json"
VIEW = ROOT / "views" / "neutral-work-15.png"
EXPECTED_INPUT_SHA = "fb972143a1f7c2a364a92fd0182001a00b6b7a3ab4016fc2aec82784045a9f10"
LOD1_NAME = "ShuraleBody_LOD1"
LOD1_RATIO = 0.43
NEUTRAL_MATERIAL = "LOD1 rebuild source review | neutral"
NEUTRAL_COLOR = (0.42, 0.45, 0.47, 1.0)

sys.path.insert(0, str(PBR_DIR))
import attach_shurale_pbr_v1 as pbr  # noqa: E402


def uv_face_signature(mesh) -> str:
    layer = mesh.uv_layers.active or (mesh.uv_layers[0] if mesh.uv_layers else None)
    if layer is None or len(layer.data) != len(mesh.loops):
        raise RuntimeError("LOD0 copy has no loop-aligned UV layer")
    rows = []
    for polygon in mesh.polygons:
        corners = []
        for loop_index in polygon.loop_indices:
            vertex_index = mesh.loops[loop_index].vertex_index
            position = tuple(round(float(value), 8) for value in mesh.vertices[vertex_index].co)
            uv = tuple(round(float(value), 8) for value in layer.data[loop_index].uv)
            corners.append((position, uv))
        rows.append(json.dumps(corners, separators=(",", ":")))
    return hashlib.sha256("\n".join(sorted(rows)).encode("utf-8")).hexdigest()


def connected_components(mesh) -> int:
    parent = list(range(len(mesh.vertices)))

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    for edge in mesh.edges:
        left, right = map(int, edge.vertices)
        left, right = find(left), find(right)
        if left != right:
            parent[right] = left
    used = {int(index) for polygon in mesh.polygons for index in polygon.vertices}
    return len({find(index) for index in used})


def weld_exact_seam_vertices(mesh_object) -> dict:
    mesh = mesh_object.data
    before_uv = uv_face_signature(mesh)
    before_vertices = len(mesh.vertices)
    before_faces = len(mesh.polygons)
    components_before = connected_components(mesh)
    group_names = {group.index: group.name for group in mesh_object.vertex_groups}
    bm = bmesh.new()
    bm.from_mesh(mesh)
    deform_layer = bm.verts.layers.deform.active
    if deform_layer is None:
        bm.free()
        raise RuntimeError("LOD0 copy has no skin deform layer")
    uv_layer = bm.loops.layers.uv.active
    if uv_layer is None:
        bm.free()
        raise RuntimeError("LOD0 copy has no loop UV layer")
    uv_by_vertex = {}
    for face in bm.faces:
        for loop in face.loops:
            uv_by_vertex.setdefault(loop.vert, set()).add(
                (round(float(loop[uv_layer].uv.x), 8), round(float(loop[uv_layer].uv.y), 8))
            )

    def named_weights(vertex):
        return {
            group_names[index]: float(weight)
            for index, weight in vertex[deform_layer].items()
            if index in group_names and weight > 0.0
        }

    first_by_position = {}
    uv_by_position = {}
    targetmap = {}
    duplicate_position_groups = set()
    merged_vertices = 0
    weight_mismatch_groups = 0
    maximum_weight_delta = 0.0
    for vertex in bm.verts:
        key = tuple(float(value) for value in vertex.co)
        uv_by_position.setdefault(key, set()).update(uv_by_vertex.get(vertex, ()))
        first = first_by_position.get(key)
        if first is None:
            first_by_position[key] = vertex
            continue
        duplicate_position_groups.add(key)
        first_weights = named_weights(first)
        current_weights = named_weights(vertex)
        delta = max((abs(first_weights.get(name, 0.0) - current_weights.get(name, 0.0))
                     for name in set(first_weights) | set(current_weights)), default=0.0)
        maximum_weight_delta = max(maximum_weight_delta, delta)
        if set(first_weights) != set(current_weights) or delta > 1e-7:
            weight_mismatch_groups += 1
            continue
        targetmap[vertex] = first
        merged_vertices += 1
    if weight_mismatch_groups:
        bm.free()
        raise RuntimeError(f"Cannot seam-weld vertices with inconsistent named weights: {weight_mismatch_groups}")

    bmesh.ops.weld_verts(bm, targetmap=targetmap)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    after_uv = uv_face_signature(mesh)
    if before_uv != after_uv or len(mesh.polygons) != before_faces:
        raise RuntimeError("Exact seam weld changed face-corner UVs or face count")
    components_after = connected_components(mesh)
    if components_after != 1:
        raise RuntimeError(f"Welded source did not become one connected topology: {components_after}")
    return {
        "vertices_before": before_vertices,
        "vertices_after": len(mesh.vertices),
        "duplicate_position_groups": len(duplicate_position_groups),
        "merged_vertices": merged_vertices,
        "duplicate_groups_with_uv_discontinuity": sum(
            len(uv_by_position[key]) > 1 for key in duplicate_position_groups
        ),
        "named_weight_mismatch_groups": weight_mismatch_groups,
        "maximum_named_weight_delta": maximum_weight_delta,
        "faces_before": before_faces,
        "faces_after": len(mesh.polygons),
        "connected_components_before": components_before,
        "connected_components_after": components_after,
        "per_face_corner_uv_signature_unchanged": before_uv == after_uv,
        "per_face_corner_uv_signature_sha256": after_uv,
    }


def make_neutral_material():
    material = bpy.data.materials.new(NEUTRAL_MATERIAL)
    material.use_nodes = True
    principled = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    principled.inputs["Base Color"].default_value = NEUTRAL_COLOR
    principled.inputs["Metallic"].default_value = 0.0
    principled.inputs["Roughness"].default_value = 0.82
    return material


def prune_top_four_weights(mesh_object, bone_names) -> dict:
    assignments = {}
    histogram = {}
    for vertex in mesh_object.data.vertices:
        candidates = [(mesh_object.vertex_groups[item.group].name, float(item.weight))
                      for item in vertex.groups
                      if item.group < len(mesh_object.vertex_groups)
                      and mesh_object.vertex_groups[item.group].name in bone_names
                      and item.weight > 1e-7]
        candidates.sort(key=lambda row: (-row[1], row[0]))
        chosen = candidates[:4]
        total = sum(weight for _, weight in chosen)
        if total <= 1e-9:
            raise RuntimeError(f"LOD1 vertex has no usable named rig weights: {vertex.index}")
        histogram[len(chosen)] = histogram.get(len(chosen), 0) + 1
        for name, weight in chosen:
            assignments.setdefault(name, []).append((vertex.index, weight / total))
    groups = mesh_object.vertex_groups
    for group in list(groups):
        groups.remove(group)
    for name in sorted(assignments):
        group = groups.new(name=name)
        for vertex_index, weight in assignments[name]:
            group.add([vertex_index], weight, "REPLACE")
    counts = []
    sums = []
    for vertex in mesh_object.data.vertices:
        weights = [float(item.weight) for item in vertex.groups if item.weight > 1e-7]
        counts.append(len(weights))
        sums.append(sum(weights))
    if not counts or max(counts) > 4 or min(counts) < 1 or max(abs(value - 1.0) for value in sums) > 1e-5:
        raise RuntimeError("LOD1 top-four skin weights are not normalized")
    return {"policy": "same as the frozen retarget producer: highest four named bone weights, normalized",
            "selected_influence_histogram": {str(k): v for k, v in sorted(histogram.items())},
            "stored_max_influences": max(counts),
            "stored_max_weight_sum_error": max(abs(value - 1.0) for value in sums)}


def lod_metrics(mesh_object) -> dict:
    mesh = mesh_object.data
    mesh.calc_loop_triangles()
    influence_counts = []
    weight_sums = []
    for vertex in mesh.vertices:
        weights = [float(item.weight) for item in vertex.groups if item.weight > 1e-7]
        influence_counts.append(len(weights))
        weight_sums.append(sum(weights))
    return {"object": mesh_object.name, "vertex_count": len(mesh.vertices),
            "edge_count": len(mesh.edges), "face_count": len(mesh.polygons),
            "triangle_count": len(mesh.loop_triangles),
            "all_positions_finite": all(math.isfinite(float(value)) for v in mesh.vertices for value in v.co),
            "vertices_without_influences": sum(count == 0 for count in influence_counts),
            "maximum_influences": max(influence_counts, default=0),
            "weight_sum_min": min(weight_sums, default=0.0),
            "weight_sum_max": max(weight_sums, default=0.0),
            "vertex_group_count": len(mesh_object.vertex_groups)}


def main() -> None:
    if bpy.app.version_string != pbr.EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {pbr.EXPECTED_BLENDER}, got {bpy.app.version_string}")
    if not INPUT.is_file():
        raise FileNotFoundError(INPUT)
    input_sha = pbr.sha256_file(INPUT)
    if input_sha != EXPECTED_INPUT_SHA:
        raise RuntimeError(f"Unexpected PBR motion candidate hash: {input_sha}")
    if OUTPUT.exists() or MANIFEST.exists() or VIEW.exists():
        raise FileExistsError("LOD1 rebuild outputs already exist; refusing to overwrite")

    input_doc = pbr.read_glb_json(INPUT)
    input_contract = pbr.gltf_motion_contract(input_doc)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(INPUT))
    objects = {obj.name: obj for obj in bpy.context.scene.objects}
    required = {"ShuraleRoot", "ShuraleRig", "ShuraleBody_LOD0", LOD1_NAME, "ShuraleWorkBranch"}
    if not required.issubset(objects):
        raise RuntimeError(f"Input candidate is missing nodes: {sorted(required - set(objects))}")
    root = objects["ShuraleRoot"]
    rig = objects["ShuraleRig"]
    lod0 = objects["ShuraleBody_LOD0"]
    old_lod1 = objects[LOD1_NAME]
    branch = objects["ShuraleWorkBranch"]
    actions = {action.name: action for action in bpy.data.actions}
    if len(rig.data.bones) != 66 or set(actions) != pbr.MOTION_CLIPS:
        raise RuntimeError("Input rig/action contract does not match the frozen motion candidate")

    lod0_before = pbr.hash_mesh_state(lod0)
    old_lod1_data_name = old_lod1.data.name
    collection = lod0.users_collection[0]
    bpy.data.objects.remove(old_lod1, do_unlink=True)
    lod1 = lod0.copy()
    lod1.data = lod0.data.copy()
    lod1.name = LOD1_NAME
    lod1.data.name = "ShuraleBody_LOD1Mesh_connected"
    collection.objects.link(lod1)
    lod1.matrix_world = lod0.matrix_world.copy()
    lod1_weld = weld_exact_seam_vertices(lod1)
    decimate = lod1.modifiers.new("Connected topology LOD1 reduction", "DECIMATE")
    decimate.ratio = LOD1_RATIO
    bpy.context.view_layer.objects.active = lod1
    bpy.ops.object.select_all(action="DESELECT")
    lod1.select_set(True)
    while lod1.modifiers.find(decimate.name) > 0:
        bpy.ops.object.modifier_move_up(modifier=decimate.name)
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    lod1.select_set(False)
    weight_pruning = prune_top_four_weights(lod1, set(rig.data.bones.keys()))
    lod1_metrics = lod_metrics(lod1)
    uv = lod1.data.uv_layers.active or (lod1.data.uv_layers[0] if lod1.data.uv_layers else None)
    if uv is None or len(uv.data) != len(lod1.data.loops):
        raise RuntimeError("Decimated connected LOD1 lost its loop-aligned UV layer")
    if any(not math.isfinite(float(value)) for item in uv.data for value in item.uv):
        raise RuntimeError("Decimated connected LOD1 contains non-finite UVs")
    lod1_uv_name = uv.name
    lod1_uv_loop_count = len(uv.data)
    lod1_post_decimate_components = connected_components(lod1.data)
    lod1.data.materials.clear()
    lod1.data.materials.append(make_neutral_material())
    lod0_after = pbr.hash_mesh_state(lod0)
    if lod0_before != lod0_after:
        raise RuntimeError("LOD0 changed while authoring the source-only LOD1 candidate")

    export_warnings = pbr.export_motion_glb(OUTPUT, [root, rig, lod0, lod1, branch])
    output_sha = pbr.sha256_file(OUTPUT)
    output_contract = pbr.gltf_motion_contract(pbr.read_glb_json(OUTPUT))
    for field in ("node_names", "skin_joint_names", "clips", "branch_parent", "root_transform"):
        if input_contract[field] != output_contract[field]:
            raise RuntimeError(f"Candidate export changed the frozen motion contract: {field}")
    for mesh_name in ("ShuraleBody_LOD0", "ShuraleWorkBranch"):
        if input_contract["mesh_primitives"][mesh_name] != output_contract["mesh_primitives"][mesh_name]:
            raise RuntimeError(f"Candidate export changed frozen geometry contract: {mesh_name}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(OUTPUT))
    scene = bpy.context.scene
    reimported = {obj.name: obj for obj in scene.objects}
    reimport_rig = reimported["ShuraleRig"]
    reimport_lod0 = reimported["ShuraleBody_LOD0"]
    reimport_lod1 = reimported[LOD1_NAME]
    reimport_branch = reimported["ShuraleWorkBranch"]
    reimport_actions = {action.name: action for action in bpy.data.actions}
    if len(reimport_rig.data.bones) != 66 or set(reimport_actions) != pbr.MOTION_CLIPS:
        raise RuntimeError("Re-imported candidate lost its frozen rig or action set")
    if (reimport_branch.parent != reimport_rig or reimport_branch.parent_type != "BONE"
            or reimport_branch.parent_bone != "mixamorig:LeftHand"):
        raise RuntimeError("Re-imported candidate changed branch parenting")
    reimport_mesh = reimport_lod1.data
    reimport_mesh.calc_loop_triangles()
    reimport_uv = reimport_mesh.uv_layers.active or reimport_mesh.uv_layers[0]
    if len(reimport_uv.data) != len(reimport_mesh.loops):
        raise RuntimeError("Re-imported connected LOD1 UV layer is not loop-aligned")

    reimport_lod0.hide_render = True
    reimport_lod1.hide_render = False
    bounds = lod0_before["world_bounds"]
    minimum, maximum = Vector(bounds[0]), Vector(bounds[1])
    camera = pbr.make_review_setup(scene, (minimum + maximum) * 0.5, minimum, maximum)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    pbr.select_imported_action(reimport_rig, reimport_actions["work"])
    scene.frame_set(15)
    bpy.context.view_layer.update()
    VIEW.parent.mkdir(parents=True, exist_ok=True)
    view = pbr.motion_review_view(
        scene, camera, VIEW, "work", 15, Vector((0.0, 0.0, 1.19)),
        2.95, (1100, 1500), 6.0,
    )

    manifest = {
        "schema": "urman.shurale-lod1-connected-rebuild.v1",
        "status": "source-only neutral review candidate; not canonical or art accepted",
        "input": {"path": str(INPUT.relative_to(PBR_DIR.parent)), "sha256": input_sha,
                  "bytes": INPUT.stat().st_size, "original_lod1_mesh_name": old_lod1_data_name},
        "cause_evidence": {
            "lod0_vertices": lod1_weld["vertices_before"],
            "exact_unique_positions": lod1_weld["vertices_after"],
            "duplicate_position_groups": lod1_weld["duplicate_position_groups"],
            "redundant_vertices": lod1_weld["merged_vertices"],
            "duplicate_groups_with_uv_discontinuity": lod1_weld["duplicate_groups_with_uv_discontinuity"],
            "duplicate_groups_with_named_weight_mismatch": lod1_weld["named_weight_mismatch_groups"],
            "maximum_duplicate_named_weight_delta": lod1_weld["maximum_named_weight_delta"],
            "components_before_weld": lod1_weld["connected_components_before"],
            "components_after_exact_position_weld": lod1_weld["connected_components_after"],
            "producer": "runtime-motion/retarget_meshy_v3_motion.py make_lod1: copies raw LOD0 mesh and applies Decimate ratio 0.43 directly without position welding",
        },
        "weld": lod1_weld,
        "decimate": {"modifier": "DECIMATE", "ratio": LOD1_RATIO,
                      "applied_before_armature": True, "weight_pruning": weight_pruning,
                      "lod1_metrics": lod1_metrics,
                      "post_decimate_components": lod1_post_decimate_components,
                      "uv_name": lod1_uv_name, "uv_loop_count": lod1_uv_loop_count},
        "frozen_source_unchanged": {"lod0_mesh_state_sha256": lod0_before["geometry_sha256"],
                                     "lod0_mesh_state_match_after": lod0_before == lod0_after,
                                     "source_rig_bones": len(reimport_rig.data.bones),
                                     "actions": sorted(reimport_actions),
                                     "branch_parent_bone": reimport_branch.parent_bone},
        "export": {"path": OUTPUT.name, "sha256": output_sha, "bytes": OUTPUT.stat().st_size,
                   "exporter_warnings": export_warnings, "motion_contract_preserved": True},
        "review": {"visible_mesh": LOD1_NAME, "lod0_hidden_for_review_only": True,
                   "material": NEUTRAL_MATERIAL, "base_color_linear_rgba": list(NEUTRAL_COLOR),
                   "pbr_bake": "not run", "view": view},
        "limitations": ["The neutral frame is for geometry review only; no PBR bake was run.",
                        "This source candidate does not replace or modify the frozen/canonical motion asset.",
                        "The replacement head and art acceptance remain separate."],
    }
    MANIFEST.write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    print("shurale-lod1-connected-rebuild-v1: " + json.dumps({
        "input_sha256": input_sha, "output_sha256": output_sha,
        "weld": lod1_weld, "lod1_triangles": lod1_metrics["triangle_count"],
        "neutral_view": view,
    }, sort_keys=True))


if __name__ == "__main__":
    main()
