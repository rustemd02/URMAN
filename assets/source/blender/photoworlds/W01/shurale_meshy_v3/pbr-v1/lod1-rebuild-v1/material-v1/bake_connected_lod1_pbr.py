"""Bake unchanged LOD0 PBR onto a fresh atlas for the connected LOD1 candidate."""

from __future__ import annotations

import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
REBUILD = ROOT.parent
PBR_DIR = REBUILD.parent
INPUT = REBUILD / "shurale-meshy-v3-motion-lod1-rebuild-v1.glb"
OUTPUT = ROOT / "shurale-meshy-v3-motion-lod1-rebuild-material-v1.glb"
MANIFEST = ROOT / "manifest.json"
VIEWS = ROOT / "views"
EXPECTED_INPUT_SHA = "2f3124614effc58a583916762aaa26b05ea769f726e27b586e178fb24c2d2437"
MAPS = {
    "base_color": ROOT / "lod1-connected-base-color-2k.png",
    "normal": ROOT / "lod1-connected-normal-tangent-2k.png",
    "metallic_roughness": ROOT / "lod1-connected-metallic-roughness-2k.png",
}
VIEW_SPECS = (
    ("lod1-pbr", "work-15-connected-lod1-pbr.png"),
    ("lod0-neutral", "work-15-lod0-neutral-control.png"),
)

sys.path.insert(0, str(PBR_DIR))
import attach_shurale_pbr_v1 as pbr  # noqa: E402


def role_sizes(material) -> dict:
    report = pbr.image_report(material)
    images = {row["name"]: row for row in report["images"]}
    result = {}
    for role in ("Base Color", "Metallic", "Roughness", "Normal"):
        names = report["bindings"].get(role, [])
        if len(names) != 1 or names[0] not in images:
            raise RuntimeError(f"PBR role does not resolve to one image: {role}={names}")
        result[role] = images[names[0]]["size_px"]
    return result


def neutral_material():
    material = bpy.data.materials.new("Review control | direct neutral LOD0 slot")
    material.use_nodes = True
    principled = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    principled.inputs["Base Color"].default_value = (0.42, 0.45, 0.47, 1.0)
    principled.inputs["Metallic"].default_value = 0.0
    principled.inputs["Roughness"].default_value = 0.82
    return material


def main() -> None:
    if bpy.app.version_string != pbr.EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {pbr.EXPECTED_BLENDER}, got {bpy.app.version_string}")
    if not INPUT.is_file():
        raise FileNotFoundError(INPUT)
    input_sha = pbr.sha256_file(INPUT)
    if input_sha != EXPECTED_INPUT_SHA:
        raise RuntimeError(f"Connected LOD1 input hash changed: {input_sha}")
    output_paths = [OUTPUT, MANIFEST, *MAPS.values(), *(VIEWS / name for _, name in VIEW_SPECS)]
    if any(path.exists() for path in output_paths):
        raise FileExistsError("Connected LOD1 material-v1 output already exists; refusing to overwrite")

    input_doc = pbr.read_glb_json(INPUT)
    input_contract = pbr.gltf_motion_contract(input_doc)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(INPUT))
    objects = {obj.name: obj for obj in bpy.context.scene.objects}
    required = {"ShuraleRoot", "ShuraleRig", "ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch"}
    if not required.issubset(objects):
        raise RuntimeError(f"Input candidate is missing objects: {sorted(required - set(objects))}")
    root = objects["ShuraleRoot"]
    rig = objects["ShuraleRig"]
    lod0 = objects["ShuraleBody_LOD0"]
    lod1 = objects["ShuraleBody_LOD1"]
    branch = objects["ShuraleWorkBranch"]
    actions = {action.name: action for action in bpy.data.actions}
    if len(rig.data.bones) != 66 or set(actions) != pbr.MOTION_CLIPS:
        raise RuntimeError("Connected candidate lost the frozen 66-bone/seven-clip contract")
    if (branch.parent != rig or branch.parent_type != "BONE"
            or branch.parent_bone != "mixamorig:LeftHand"):
        raise RuntimeError("Connected candidate work branch is no longer parented to the left hand")
    if len(lod0.data.materials) != 1 or lod0.data.materials[0] is None:
        raise RuntimeError("Connected candidate LOD0 has no source PBR material")
    source_material = lod0.data.materials[0]
    lod0_roles_before = role_sizes(source_material)
    lod0_before = pbr.hash_mesh_state(lod0)
    lod1_before = pbr.hash_mesh_state(lod1)
    branch_before = pbr.hash_mesh_state(branch)
    armature_bones_before = [bone.name for bone in rig.data.bones]
    action_ranges_before = {
        name: [round(float(action.frame_range[0]), 6), round(float(action.frame_range[1]), 6)]
        for name, action in sorted(actions.items())
    }

    atlas = pbr.unwrap_motion_lod1(lod1)
    pbr.MOTION_LOD1_MAP_SIZE = 2048
    pbr.MOTION_LOD1_MAPS = MAPS
    images = {}
    for key in MAPS:
        image = bpy.data.images.new(f"Connected LOD1 {key} 2K", width=2048, height=2048,
                                    alpha=False, float_buffer=False)
        image.colorspace_settings.name = "sRGB" if key == "base_color" else "Non-Color"
        images[key] = image
    lod1_material, target_nodes = pbr.make_motion_lod1_material(images)
    lod1.data.materials.clear()
    lod1.data.materials.append(lod1_material)

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.bake.margin = pbr.MOTION_LOD1_BAKE_MARGIN
    scene.render.bake.use_clear = True
    scene.render.bake.normal_space = "TANGENT"
    scene.render.bake.normal_r = "POS_X"
    scene.render.bake.normal_g = "POS_Y"
    scene.render.bake.normal_b = "POS_Z"
    original_pose_position = rig.data.pose_position
    bake_records = {}
    temporary_materials = []
    try:
        rig.data.pose_position = "REST"
        bpy.context.view_layer.update()
        bake_records["normal"] = pbr.bake_motion_lod1_map(
            scene, lod0, lod1, lod1_material, target_nodes["normal"], "NORMAL"
        )
        base_source = pbr.make_emission_bake_material(source_material, "base_color")
        temporary_materials.append(base_source)
        lod0.data.materials[0] = base_source
        bake_records["base_color"] = pbr.bake_motion_lod1_map(
            scene, lod0, lod1, lod1_material, target_nodes["base_color"], "EMIT"
        )
        lod0.data.materials[0] = source_material
        mr_source = pbr.make_emission_bake_material(source_material, "metallic_roughness")
        temporary_materials.append(mr_source)
        lod0.data.materials[0] = mr_source
        bake_records["metallic_roughness"] = pbr.bake_motion_lod1_map(
            scene, lod0, lod1, lod1_material, target_nodes["metallic_roughness"], "EMIT"
        )
    finally:
        lod0.data.materials[0] = source_material
        rig.data.pose_position = original_pose_position
        bpy.context.view_layer.update()
        for material in temporary_materials:
            if material.users == 0:
                bpy.data.materials.remove(material)
    baked_maps = {key: pbr.save_motion_lod1_map(images[key], path) for key, path in MAPS.items()}

    lod0_after = pbr.hash_mesh_state(lod0)
    lod1_after = pbr.hash_mesh_state(lod1)
    branch_after = pbr.hash_mesh_state(branch)
    lod1_invariant_fields = (
        "vertices", "edges", "faces", "triangles", "geometry_sha256", "vertex_group_count",
        "weight_sha256", "influence_count_histogram", "world_bounds", "world_transform",
    )
    if lod0_before != lod0_after or branch_before != branch_after:
        raise RuntimeError("LOD0 or work branch mesh state changed during the LOD1 material stage")
    if any(lod1_before[field] != lod1_after[field] for field in lod1_invariant_fields):
        raise RuntimeError("Connected LOD1 geometry, weights, transform, or bounds changed during atlas bake")
    if lod1_before["uv_sha256"] == lod1_after["uv_sha256"]:
        raise RuntimeError("Fresh Smart UV Project atlas did not change connected LOD1 UVs")
    if role_sizes(source_material) != lod0_roles_before:
        raise RuntimeError("LOD0 PBR role sizes changed during the LOD1 material stage")

    for image in bpy.data.images:
        if image.source == "FILE" and not image.packed_file:
            image.pack()
    bpy.ops.file.pack_all()
    export_warnings = pbr.export_motion_glb(OUTPUT, [root, rig, lod0, lod1, branch])
    output_sha = pbr.sha256_file(OUTPUT)
    output_contract = pbr.gltf_motion_contract(pbr.read_glb_json(OUTPUT))
    for field in ("node_names", "skin_joint_names", "clips", "branch_parent", "root_transform"):
        if input_contract[field] != output_contract[field]:
            raise RuntimeError(f"Material export changed the frozen motion contract: {field}")
    for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch"):
        before_primitives = input_contract["mesh_primitives"][name]
        after_primitives = output_contract["mesh_primitives"][name]
        if len(before_primitives) != len(after_primitives):
            raise RuntimeError(f"Material export changed primitive count: {name}")
        for before, after in zip(before_primitives, after_primitives):
            invariant_counts = ("index_count",) if name == "ShuraleBody_LOD1" else (
                "position_count", "uv_count", "index_count")
            if any(before[key] != after[key] for key in invariant_counts):
                raise RuntimeError(f"Material export changed frozen geometry counts: {name}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(OUTPUT))
    scene = bpy.context.scene
    imported = {obj.name: obj for obj in scene.objects}
    imported_rig = imported["ShuraleRig"]
    imported_lod0 = imported["ShuraleBody_LOD0"]
    imported_lod1 = imported["ShuraleBody_LOD1"]
    imported_branch = imported["ShuraleWorkBranch"]
    imported_actions = {action.name: action for action in bpy.data.actions}
    if len(imported_rig.data.bones) != 66 or set(imported_actions) != pbr.MOTION_CLIPS:
        raise RuntimeError("Reimported candidate lost the frozen rig or seven clips")
    if (imported_branch.parent != imported_rig or imported_branch.parent_type != "BONE"
            or imported_branch.parent_bone != "mixamorig:LeftHand"):
        raise RuntimeError("Reimported candidate changed work branch parenting")
    lod0_roles_after = role_sizes(imported_lod0.data.materials[0])
    lod1_roles_after = role_sizes(imported_lod1.data.materials[0])
    if lod0_roles_after != lod0_roles_before:
        raise RuntimeError(f"Reimport changed LOD0's source PBR role sizes: {lod0_roles_after}")
    if any(tuple(size) != (2048, 2048) for size in lod1_roles_after.values()):
        raise RuntimeError(f"Reimported connected LOD1 does not have three 2K map roles: {lod1_roles_after}")

    VIEWS.mkdir(parents=True, exist_ok=True)
    bounds = lod0_before["world_bounds"]
    minimum, maximum = Vector(bounds[0]), Vector(bounds[1])
    camera = pbr.make_review_setup(scene, (minimum + maximum) * 0.5, minimum, maximum)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    pbr.select_imported_action(imported_rig, imported_actions["work"])
    scene.frame_set(15)
    bpy.context.view_layer.update()

    views = []
    imported_lod0.hide_render = True
    imported_lod1.hide_render = False
    views.append(pbr.motion_review_view(
        scene, camera, VIEWS / VIEW_SPECS[0][1], "work", 15,
        Vector((0.0, 0.0, 1.19)), 2.95, (1100, 1500), 6.0,
    ))
    imported_lod1.hide_render = True
    imported_lod0.hide_render = False
    imported_lod0.data.materials[0] = neutral_material()
    views.append(pbr.motion_review_view(
        scene, camera, VIEWS / VIEW_SPECS[1][1], "work", 15,
        Vector((0.0, 0.0, 1.19)), 2.95, (1100, 1500), 6.0,
    ))

    manifest = {
        "schema": "urman.shurale-connected-lod1-pbr-material.v1",
        "status": "source-only material review candidate; not canonical or art accepted",
        "blender": {"version": bpy.app.version_string,
                    "build_hash": bpy.app.build_hash.decode("ascii", "replace")
                    if isinstance(bpy.app.build_hash, bytes) else str(bpy.app.build_hash)},
        "input": {"path": str(INPUT.relative_to(PBR_DIR.parent)), "sha256": input_sha,
                  "bytes": INPUT.stat().st_size,
                  "lod0_mesh_state": lod0_before, "connected_lod1_mesh_state_before_atlas": lod1_before},
        "bake": {
            "method": "Existing attach_shurale_pbr_v1 selected-to-active Cycles CPU bake helpers",
            "source": "unchanged ShuraleBody_LOD0 with its original PBR material",
            "target": "connected ShuraleBody_LOD1 with freshly authored Smart UV Project atlas",
            "source_pose_position": "REST during bake; restored before export",
            "atlas": atlas,
            "map_size_px": [2048, 2048],
            "selected_to_active": True,
            "margin_px": pbr.MOTION_LOD1_BAKE_MARGIN,
            "max_ray_distance_m": pbr.MOTION_LOD1_RAY_DISTANCE,
            "cage_extrusion_m": pbr.MOTION_LOD1_CAGE_EXTRUSION,
            "passes": bake_records,
            "maps": baked_maps,
            "channel_contract": {
                "base_color": "LOD0 Principled Base Color emitted to sRGB atlas",
                "normal": "Tangent-space POS_X/POS_Y/POS_Z Cycles bake",
                "metallic_roughness": "Packed RGB: R=1, G=LOD0 roughness, B=LOD0 metallic; Non-Color",
            },
        },
        "preservation": {
            "lod0_mesh_state_identical_through_bake": lod0_before == lod0_after,
            "branch_mesh_state_identical_through_bake": branch_before == branch_after,
            "connected_lod1_geometry_weights_transform_bounds_identical_through_bake": all(
                lod1_before[key] == lod1_after[key] for key in lod1_invariant_fields
            ),
            "lod1_uv_changed_to_fresh_atlas": lod1_before["uv_sha256"] != lod1_after["uv_sha256"],
            "rig_bones": len(imported_rig.data.bones),
            "clips": sorted(imported_actions),
            "branch_parent_bone": imported_branch.parent_bone,
        },
        "export": {"path": OUTPUT.name, "sha256": output_sha, "bytes": OUTPUT.stat().st_size,
                   "contract_preserved": True, "warnings": export_warnings,
                   "mesh_accessor_counts": {
                       name: {"input": input_contract["mesh_primitives"][name],
                              "output": output_contract["mesh_primitives"][name]}
                       for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch")
                   }},
        "reimport": {"lod0_pbr_role_sizes_before": lod0_roles_before,
                     "lod0_pbr_role_sizes_after": lod0_roles_after,
                     "connected_lod1_pbr_role_sizes": lod1_roles_after,
                     "rig_bones": len(imported_rig.data.bones),
                     "clips": sorted(imported_actions),
                     "branch_parent_bone": imported_branch.parent_bone,
                     "action_ranges_before": action_ranges_before},
        "review_views": [
            {"condition": "Connected LOD1 with baked PBR; LOD0 hidden for review only", **views[0]},
            {"condition": "Unchanged LOD0 geometry, direct neutral material-slot replacement; LOD1 hidden for review only; not exported", **views[1]},
        ],
        "limitations": [
            "This material stage does not decide whether remaining bark plates are acceptable art.",
            "The existing head is art-rejected; the candidate does not approve the head or character art.",
            "The new LOD1 atlas bakes the current source head and may need rebaking after head replacement.",
            "This source candidate does not modify the frozen runtime-motion or canonical assets.",
        ],
    }
    MANIFEST.write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    print("shurale-connected-lod1-pbr-material-v1: " + json.dumps({
        "input_sha256": input_sha, "output_sha256": output_sha,
        "lod1_maps": lod1_roles_after, "views": views,
    }, sort_keys=True))


if __name__ == "__main__":
    main()
