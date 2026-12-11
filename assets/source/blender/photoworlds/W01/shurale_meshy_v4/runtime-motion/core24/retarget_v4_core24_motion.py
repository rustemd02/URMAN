"""Create a source-only 24-joint core-motion pilot for Meshy v4.

Run with repository-pinned Blender 4.5.12:
  blender --background --python-exit-code 1 --python this_file.py

The frozen canonical Shurale source provides the seven actions. Finger motion is
intentionally unmapped on this 24-joint pilot; it does not run or claim the
measured pinch-hold solver.
"""

from datetime import datetime, timezone
from hashlib import sha256
import importlib.util
import json
import math
from pathlib import Path
import struct
import sys
import warnings


SCRIPT_DIR = Path(__file__).resolve().parent
V4_DIR = SCRIPT_DIR.parent.parent
PROJECT_ROOT = next(parent for parent in SCRIPT_DIR.parents if (parent / "game").is_dir())
RIG_GLB = V4_DIR / "meshy71-wholeactor-100k-rigged.glb"
CANONICAL_GLB = PROJECT_ROOT / "game/assets/photoworlds/shurale/shurale_v1.glb"
SOURCE_RETARGET = (
    PROJECT_ROOT
    / "assets/source/blender/photoworlds/W01/shurale_meshy_v3/runtime-motion/retarget_meshy_v3_motion.py"
)
OUTPUT_GLB = SCRIPT_DIR / "shurale_meshy_v4_core24_motion_candidate_scale-preserved.glb"
OUTPUT_BLEND = SCRIPT_DIR / "shurale_meshy_v4_core24_motion_candidate_scale-preserved.blend"
OUTPUT_MANIFEST = SCRIPT_DIR / "manifest_scale_preserved.json"
VIEW_DIR = SCRIPT_DIR / "views_scale_preserved"

RIG_SHA256 = "aa2e7d9490083de2b429e1f31bad191062c93668d9e70f09a655ebaf4674559f"
CANONICAL_SHA256 = "e4476b0e636f2e984bd436bbd878fe004b61cf451c5e0dc9c55942cfa846f191"
SOURCE_RETARGET_SHA256 = "7361b8f37010da55d1858d065e2fb0331d14842e37f90d9190081592fbdce353"

EXPECTED_CLIPS = ("work", "noticed", "gesture", "speak", "yield", "step", "idle")
EXPECTED_SOURCE_BONES = 53
EXPECTED_TARGET_BONES = 24
ROOT_NAME = "ShuraleRoot"
RIG_NAME = "ShuraleRig"
LOD0_NAME = "ShuraleBody_LOD0"
LOD1_NAME = "ShuraleBody_LOD1"
BRANCH_NAME = "ShuraleWorkBranch"

CORE_MAP = {
    "pelvis": "Hips",
    "spine_01": "Spine",
    "spine_02": "Spine01",
    "spine_03": "Spine02",
    "neck_01": "neck",
    "head": "Head",
}
for side, target_side in (("l", "Left"), ("r", "Right")):
    CORE_MAP.update({
        f"clavicle_{side}": f"{target_side}Shoulder",
        f"upperarm_{side}": f"{target_side}Arm",
        f"lowerarm_{side}": f"{target_side}ForeArm",
        f"hand_{side}": f"{target_side}Hand",
        f"thigh_{side}": f"{target_side}UpLeg",
        f"calf_{side}": f"{target_side}Leg",
        f"foot_{side}": f"{target_side}Foot",
        f"ball_{side}": f"{target_side}ToeBase",
    })

EXPECTED_TARGET_JOINTS = set(CORE_MAP.values()) | {"head_end", "headfront"}
REVIEW_CLIPS = {
    "work": 15,
    "noticed": 18,
    "speak": 15,
    "gesture": 15,
    "step": 17,
    "idle": 17,
}


def file_sha256(path):
    digest = sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def load_shared_retarget():
    actual = file_sha256(SOURCE_RETARGET)
    if actual != SOURCE_RETARGET_SHA256:
        raise RuntimeError(f"Pinned shared retarget source changed: {actual}")
    spec = importlib.util.spec_from_file_location("_urman_shurale_v3_motion_core", SOURCE_RETARGET)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Could not load existing retarget definitions: {SOURCE_RETARGET}")
    sys.dont_write_bytecode = True
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module, actual


def validate_file_pins(module):
    if module.bpy.app.version_string != "4.5.12 LTS":
        raise RuntimeError(f"Expected pinned Blender 4.5.12 LTS, got {module.bpy.app.version_string}")
    for path, expected in ((RIG_GLB, RIG_SHA256), (CANONICAL_GLB, CANONICAL_SHA256)):
        if not path.is_file():
            raise RuntimeError(f"Missing pinned input: {path}")
        actual = file_sha256(path)
        if actual != expected:
            raise RuntimeError(f"Pinned input SHA mismatch for {path}: {actual}")


def explicit_core_mapping(source_armature, target_armature):
    source_names = set(source_armature.data.bones.keys())
    target_names = set(target_armature.data.bones.keys())
    missing_source = sorted(set(CORE_MAP) - source_names)
    missing_target = sorted(set(CORE_MAP.values()) - target_names)
    if missing_source or missing_target:
        raise RuntimeError(f"Core map mismatch: source missing={missing_source}, target missing={missing_target}")
    if len(source_names) != EXPECTED_SOURCE_BONES:
        raise RuntimeError(f"Expected {EXPECTED_SOURCE_BONES} canonical source bones, got {len(source_names)}")
    if len(target_names) != EXPECTED_TARGET_BONES or target_names != EXPECTED_TARGET_JOINTS:
        raise RuntimeError(
            f"Expected pinned 24-joint target {sorted(EXPECTED_TARGET_JOINTS)}, got {sorted(target_names)}"
        )
    unmapped_source = sorted(source_names - set(CORE_MAP) - {"Root"})
    if len(unmapped_source) != 30:
        raise RuntimeError(f"Expected 30 source finger joints to remain unmapped, got {len(unmapped_source)}")
    return dict(CORE_MAP), unmapped_source


def core_work_pose_basis(module, target_armature, mapping, source_reference,
                         basis_alignments, source_to_target_scale):
    for pose_bone in target_armature.pose.bones:
        pose_bone.rotation_mode = "QUATERNION"
        pose_bone.matrix_basis = module.Matrix.Identity(4)
    for source_name, target_name in mapping.items():
        axis_map = basis_alignments[(source_name, target_name)].to_quaternion()
        axis_map.normalize()
        source_basis = source_reference[source_name]
        source_rotation = source_basis.to_quaternion()
        source_rotation.normalize()
        pose_bone = target_armature.pose.bones[target_name]
        pose_bone.rotation_quaternion = axis_map @ source_rotation @ axis_map.inverted()
        pose_bone.location = axis_map @ (source_basis.translation * source_to_target_scale)
        pose_bone.scale = (1.0, 1.0, 1.0)
    module.bpy.context.view_layer.update()
    basis, _ = module.evaluated_pose_basis_snapshot(target_armature)
    return basis


def retarget_core_action(module, scene, source_armature, target_armature, source_action,
                         clip_name, mapping, target_depths, source_to_target_alignment,
                         source_work_reference, target_work_basis, source_to_target_scale):
    module.clear_pose(source_armature)
    module.assign_action(source_armature, source_action)
    module.clear_pose(target_armature)
    target_animation = target_armature.animation_data_create()
    target_animation.use_nla = False
    target_animation.action = None
    action = module.bpy.data.actions.new(name=clip_name)
    action.use_fake_user = True
    target_animation.action = action

    start = int(round(source_action.frame_range[0]))
    end = int(round(source_action.frame_range[1]))
    if end <= start:
        raise RuntimeError(f"Action {clip_name} has invalid frame range {source_action.frame_range}")
    scene.frame_start, scene.frame_end = start, end
    mapped_targets = [target_name for entries in target_depths.values() for _, target_name in entries]
    previous_quaternions = {}
    root_delta_samples = []
    basis_alignments = {
        (source_name, target_name): module.bone_basis_alignment(
            source_armature, target_armature, source_name, target_name,
            source_to_target_alignment)
        for source_name, target_name in mapping.items()
    }

    for frame in range(start, end + 1):
        scene.frame_set(frame)
        module.bpy.context.view_layer.update()
        module.apply_pose_basis_snapshot(target_armature, target_work_basis)
        for entries in target_depths.values():
            for source_name, target_name in entries:
                source_pose = source_armature.pose.bones[source_name]
                target_pose = target_armature.pose.bones[target_name]
                axis_map = basis_alignments[(source_name, target_name)].to_quaternion()
                axis_map.normalize()
                source_reference = source_work_reference[source_name]
                reference_rotation = source_reference.to_quaternion()
                action_rotation = source_pose.matrix_basis.to_quaternion()
                reference_rotation.normalize()
                action_rotation.normalize()
                source_delta = reference_rotation.inverted() @ action_rotation
                base_matrix = target_work_basis[target_name]
                base_rotation = base_matrix.to_quaternion()
                base_rotation.normalize()
                target_rotation = base_rotation @ axis_map @ source_delta @ axis_map.inverted()
                target_rotation.normalize()
                target_pose.rotation_quaternion = target_rotation
                target_translation_delta = (
                    source_pose.matrix_basis.translation - source_reference.translation
                ) * source_to_target_scale
                target_pose.location = base_matrix.translation + axis_map @ target_translation_delta
                target_pose.scale = (1.0, 1.0, 1.0)
        module.bpy.context.view_layer.update()

        root_pose_world = source_armature.matrix_world @ source_armature.pose.bones["Root"].matrix
        root_rest_world = module.world_rest_matrix(source_armature, "Root")
        root_delta = module.matrix_delta(root_pose_world, root_rest_world)
        root_delta_samples.append({
            "frame": frame,
            "translation_m": module.vec3(root_delta.translation),
            "scale": module.vec3(root_delta.to_scale()),
        })
        module.key_current_pose(target_armature, action, frame, mapped_targets,
                                previous_quaternions)

    for fcurve in action.fcurves:
        for point in fcurve.keyframe_points:
            point.interpolation = "LINEAR"
    return action, {
        "frame_range": [start, end],
        "root_delta_samples": root_delta_samples,
        "mapped_core_bones": len(mapping),
        "translation_policy": "Mapped source local matrix_basis translations are transferred as deltas from the authored work reference, scaled by armature ratio; target rest offsets remain intact and target pose scale is held at unit.",
    }


def parent_branch_to_left_hand(module, branch, target_armature):
    world_matrix = branch.matrix_world.copy()
    before_location, before_rotation, before_scale = world_matrix.decompose()
    branch.parent = target_armature
    branch.parent_type = "BONE"
    branch.parent_bone = "LeftHand"
    branch.matrix_parent_inverse = module.Matrix.Identity(4)
    branch.matrix_world = world_matrix
    module.bpy.context.view_layer.update()
    after_matrix = branch.matrix_world.copy()
    after_location, after_rotation, after_scale = after_matrix.decompose()
    location_delta = (after_location - before_location).length
    rotation_delta = before_rotation.rotation_difference(after_rotation).angle
    scale_delta = max(abs(after_scale[index] - before_scale[index]) for index in range(3))
    matrix_component_delta = max(
        abs(after_matrix[row][column] - world_matrix[row][column])
        for row in range(4) for column in range(4)
    )
    if not all(math.isfinite(value) for value in
               (location_delta, rotation_delta, scale_delta, matrix_component_delta)):
        raise RuntimeError("LeftHand parenting produced a non-finite branch transform")
    return {
        "world_translation_delta_m": location_delta,
        "world_rotation_delta_rad": rotation_delta,
        "world_scale_component_delta": scale_delta,
        "maximum_matrix_component_delta": matrix_component_delta,
    }


def verify_core_candidate(module):
    document, binary = module.glb_chunks(OUTPUT_GLB)
    nodes = document.get("nodes", [])
    node_names = {node.get("name") for node in nodes}
    required_nodes = {ROOT_NAME, RIG_NAME, LOD0_NAME, LOD1_NAME, BRANCH_NAME}
    if not required_nodes.issubset(node_names):
        raise RuntimeError(f"Candidate misses nodes: {sorted(required_nodes - node_names)}")
    animation_names = [animation.get("name") for animation in document.get("animations", [])]
    if len(animation_names) != len(EXPECTED_CLIPS) or set(animation_names) != set(EXPECTED_CLIPS):
        raise RuntimeError(f"Candidate clip contract differs: {animation_names}")
    node_by_name = {node.get("name"): node for node in nodes}
    parent_by_index = {child: node.get("name") for node in nodes
                       for child in node.get("children", [])}
    branch_parent = parent_by_index.get(nodes.index(node_by_name[BRANCH_NAME]))
    if branch_parent != "LeftHand":
        raise RuntimeError(f"Candidate branch parent is {branch_parent!r}, expected LeftHand")
    root = node_by_name[ROOT_NAME]
    if root.get("translation", [0.0, 0.0, 0.0]) != [0.0, 0.0, 0.0]:
        raise RuntimeError(f"Candidate root translation is not zero: {root.get('translation')}")
    if root.get("scale", [1.0, 1.0, 1.0]) != [1.0, 1.0, 1.0]:
        raise RuntimeError(f"Candidate root scale is not unit: {root.get('scale')}")
    skin_joint_counts = [len(skin.get("joints", [])) for skin in document.get("skins", [])]
    if not skin_joint_counts or any(count != EXPECTED_TARGET_BONES for count in skin_joint_counts):
        raise RuntimeError(f"Candidate skin joint counts differ from pinned 24-joint target: {skin_joint_counts}")
    accessor_metrics = module.glb_accessors_metrics(document, binary)
    pbr_roles = {
        "materials": len(document.get("materials", [])),
        "images": len(document.get("images", [])),
        "base_color_textures": sum(
            1 for material in document.get("materials", [])
            if material.get("pbrMetallicRoughness", {}).get("baseColorTexture")
        ),
        "normal_textures": sum(1 for material in document.get("materials", [])
                               if material.get("normalTexture")),
        "metallic_roughness_textures": sum(
            1 for material in document.get("materials", [])
            if material.get("pbrMetallicRoughness", {}).get("metallicRoughnessTexture")
        ),
    }
    if not pbr_roles["base_color_textures"] or not pbr_roles["images"]:
        raise RuntimeError(f"Candidate lost source PBR image/base-color material: {pbr_roles}")
    return {
        "node_names": sorted(required_nodes),
        "animation_names": animation_names,
        "skin_joint_counts": skin_joint_counts,
        "branch_parent": branch_parent,
        "root_translation": root.get("translation", [0.0, 0.0, 0.0]),
        "root_scale": root.get("scale", [1.0, 1.0, 1.0]),
        "pbr_material_roles": pbr_roles,
        "accessors": accessor_metrics,
    }


def render_core_review(module):
    module.bpy.ops.wm.read_factory_settings(use_empty=True)
    module.import_glb(OUTPUT_GLB)
    scene = module.bpy.context.scene
    armatures = [obj for obj in scene.objects if obj.type == "ARMATURE"]
    if len(armatures) != 1 or len(armatures[0].data.bones) != EXPECTED_TARGET_BONES:
        raise RuntimeError("Re-imported core candidate does not contain the pinned 24-joint armature")
    armature = armatures[0]
    body = next((obj for obj in scene.objects if obj.type == "MESH" and obj.name == LOD0_NAME), None)
    lod1 = next((obj for obj in scene.objects if obj.type == "MESH" and obj.name == LOD1_NAME), None)
    branch = next((obj for obj in scene.objects if obj.type == "MESH" and obj.name == BRANCH_NAME), None)
    if body is None or lod1 is None or branch is None:
        raise RuntimeError("Re-imported candidate is missing LOD0, LOD1, or work branch")
    if branch.parent_type != "BONE" or branch.parent_bone != "LeftHand":
        raise RuntimeError(f"Re-imported branch parent is {branch.parent_type}/{branch.parent_bone}")
    lod1.hide_render = True
    camera = module.add_review_rig(scene)
    scene.view_layers[0].material_override = None
    scene.render.resolution_x = 1100
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    actions = {action.name: action for action in module.bpy.data.actions}
    missing = sorted(set(EXPECTED_CLIPS) - set(actions))
    if missing:
        raise RuntimeError(f"Re-imported core candidate misses actions: {missing}")

    frame_records = {}
    render_records = {}
    for clip, requested_frame in REVIEW_CLIPS.items():
        action = actions[clip]
        module.select_action_on_imported_rig(armature, action)
        start, end = (int(round(value)) for value in action.frame_range)
        frame = max(start, min(requested_frame, end))
        scene.frame_set(frame)
        module.bpy.context.view_layer.update()
        depsgraph = module.bpy.context.evaluated_depsgraph_get()
        evaluated = body.evaluated_get(depsgraph)
        evaluated_mesh = evaluated.to_mesh()
        try:
            points = [evaluated.matrix_world @ vertex.co for vertex in evaluated_mesh.vertices]
            minimum = module.Vector(min(point[axis] for point in points) for axis in range(3))
            maximum = module.Vector(max(point[axis] for point in points) for axis in range(3))
            finite_positions = all(math.isfinite(float(value)) for point in points for value in point)
            evaluated_mesh.calc_loop_triangles()
            triangles = len(evaluated_mesh.loop_triangles)
        finally:
            evaluated.to_mesh_clear()

        pose = armature.pose.bones
        world_point = lambda name, end_point=False: armature.matrix_world @ (
            pose[name].tail if end_point else pose[name].head)
        foot_points = {
            name: {"head": module.vec3(world_point(name)), "tail": module.vec3(world_point(name, True))}
            for name in ("LeftFoot", "LeftToeBase", "RightFoot", "RightToeBase")
        }
        mapped = [pose[name] for name in CORE_MAP.values()]
        scale_error = max(abs(float(component) - 1.0)
                          for bone in mapped for component in bone.scale)
        local_translation_max = max(float(bone.location.length) for bone in mapped)
        frame_records[clip] = {
            "frame": frame,
            "range": [start, end],
            "bounds_min": module.vec3(minimum),
            "bounds_max": module.vec3(maximum),
            "body_vertices": len(points),
            "body_triangles": triangles,
            "all_positions_finite": finite_positions,
            "head_world": module.vec3(world_point("Head")),
            "hips_world": module.vec3(world_point("Hips")),
            "feet_world": foot_points,
            "minimum_body_z_m": float(minimum.z),
            "mapped_core_max_local_translation_m": local_translation_max,
            "mapped_core_max_scale_error_from_unit": scale_error,
            "branch_world": module.json_safe(branch.matrix_world),
        }

        scene.render.filepath = str(VIEW_DIR / f"{clip}-full-pbr.png")
        module.bpy.ops.render.render(write_still=True)
        image_path = VIEW_DIR / f"{clip}-full-pbr.png"
        render_records[image_path.name] = {
            "path": image_path.relative_to(SCRIPT_DIR).as_posix(),
            "sha256": file_sha256(image_path),
            "clip": clip,
            "frame": frame,
            "pbr": True,
        }

    # A close view makes retention of the authored face, eyes, and forehead material inspectable.
    action = actions["noticed"]
    module.select_action_on_imported_rig(armature, action)
    noticed_frame = frame_records["noticed"]["frame"]
    scene.frame_set(noticed_frame)
    module.bpy.context.view_layer.update()
    head_target = armature.matrix_world @ armature.pose.bones["Head"].head
    direction = module.FULL_DIRECTION.normalized()
    camera.data.ortho_scale = 0.68
    camera.location = head_target + direction * 1.8
    camera.rotation_euler = (head_target - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1000
    scene.render.filepath = str(VIEW_DIR / "noticed-face-pbr.png")
    module.bpy.ops.render.render(write_still=True)
    face_path = VIEW_DIR / "noticed-face-pbr.png"
    render_records[face_path.name] = {
        "path": face_path.relative_to(SCRIPT_DIR).as_posix(),
        "sha256": file_sha256(face_path),
        "clip": "noticed",
        "frame": noticed_frame,
        "pbr": True,
        "target": "head, eyes, forehead",
    }
    return {"frames": frame_records, "rendered_views": render_records}


def main():
    if OUTPUT_GLB.exists() or OUTPUT_BLEND.exists() or OUTPUT_MANIFEST.exists():
        raise SystemExit("Refusing to overwrite a prior core24 pilot artifact")
    if VIEW_DIR.exists() and any(VIEW_DIR.iterdir()):
        raise SystemExit(f"Refusing to overwrite prior review images: {VIEW_DIR}")
    VIEW_DIR.mkdir(parents=True, exist_ok=True)

    module, source_script_sha256 = load_shared_retarget()
    validate_file_pins(module)
    module.bpy.ops.wm.read_factory_settings(use_empty=True)
    module.import_glb(RIG_GLB)
    target_armatures = [obj for obj in module.bpy.context.scene.objects if obj.type == "ARMATURE"]
    if len(target_armatures) != 1:
        raise RuntimeError(f"Expected one imported target armature, got {[obj.name for obj in target_armatures]}")
    target_armature = target_armatures[0]
    target_meshes = [obj for obj in module.bpy.context.scene.objects
                     if obj.type == "MESH" and obj.parent == target_armature]
    if len(target_meshes) != 1:
        raise RuntimeError(f"Expected one skinned target mesh, got {[obj.name for obj in target_meshes]}")
    target_mesh = target_meshes[0]
    target_armature_object_name = target_armature.name
    target_armature_object_scale = tuple(float(value) for value in target_armature.scale)
    target_mesh_object_name = target_mesh.name
    if len(target_armature.data.bones) != EXPECTED_TARGET_BONES:
        raise RuntimeError(f"Expected {EXPECTED_TARGET_BONES} target joints, got {len(target_armature.data.bones)}")
    if target_mesh.parent != target_armature:
        raise RuntimeError("Target mesh is not parented to the imported armature")
    target_actions = {action.name: action for action in module.bpy.data.actions}

    scene = module.bpy.context.scene
    module.import_glb(CANONICAL_GLB)
    source_armature = module.bpy.data.objects.get(module.SOURCE_ARMATURE_NAME)
    source_branch = module.bpy.data.objects.get(module.SOURCE_BRANCH_NAME)
    source_root = module.bpy.data.objects.get(module.ROOT_NAME)
    if source_armature is None or source_armature.type != "ARMATURE":
        raise RuntimeError("Canonical motion source is missing ShuraleRig")
    if source_branch is None or source_root is None:
        raise RuntimeError("Canonical motion source is missing ShuraleRoot or ShuraleWorkBranch")
    mapping, unmapped_source = explicit_core_mapping(source_armature, target_armature)
    source_root.name = "RETARGET_SOURCE_ROOT"
    source_armature.name = "RETARGET_SOURCE_RIG"
    for source_name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", module.SOURCE_BRANCH_NAME):
        source_object = module.bpy.data.objects.get(source_name)
        if source_object is not None:
            source_object.name = f"RETARGET_SOURCE_{source_name}"
    source_actions = {}
    for clip in EXPECTED_CLIPS:
        action = module.bpy.data.actions.get(clip)
        if action is None:
            raise RuntimeError(f"Canonical motion source misses {clip}")
        action.name = f"RETARGET_SOURCE_{clip}"
        source_actions[clip] = action

    target_collection = target_mesh.users_collection[0]
    target_raw_metrics = module.mesh_metrics(target_mesh)
    target_armature.name = RIG_NAME
    target_armature.data.name = "Meshy v4 core24 24-joint armature"
    target_mesh.name = LOD0_NAME
    target_mesh.data.name = f"{LOD0_NAME}Mesh"
    target_root = module.bpy.data.objects.new(ROOT_NAME, None)
    target_root.empty_display_type = "PLAIN_AXES"
    target_collection.objects.link(target_root)
    target_armature.parent = target_root
    target_armature.matrix_parent_inverse = module.Matrix.Identity(4)
    target_armature.location = module.Vector((0.0, 0.0, 0.0))
    target_armature.rotation_mode = "XYZ"
    target_armature.rotation_euler = (0.0, 0.0, math.pi)
    target_armature.scale = module.Vector(target_armature_object_scale)
    target_root.location = module.Vector((0.0, 0.0, 0.0))
    target_root.rotation_euler = (0.0, 0.0, 0.0)
    target_root.scale = module.Vector((1.0, 1.0, 1.0))
    module.bpy.context.view_layer.update()

    source_to_target_rotation = (
        target_armature.matrix_world.to_quaternion()
        @ source_armature.matrix_world.to_quaternion().inverted()
    )
    source_to_target_alignment = source_to_target_rotation.to_matrix().to_4x4()
    target_animation = target_armature.animation_data_create()
    target_animation.use_nla = False
    target_animation.action = None
    for track in list(target_animation.nla_tracks):
        target_animation.nla_tracks.remove(track)
    for action in target_actions.values():
        if action.users == 0:
            module.bpy.data.actions.remove(action)
    for pose_bone in target_armature.pose.bones:
        pose_bone.rotation_mode = "QUATERNION"
        pose_bone.matrix_basis = module.Matrix.Identity(4)
    module.clear_pose(source_armature)
    module.bpy.context.view_layer.update()

    target_depths = module.mapped_bones_by_target_depth(mapping, target_armature)
    basis_alignments = {
        (source_name, target_name): module.bone_basis_alignment(
            source_armature, target_armature, source_name, target_name,
            source_to_target_alignment)
        for source_name, target_name in mapping.items()
    }
    source_work_reference, source_work_frame = module.capture_source_action_basis(
        scene, source_armature, source_actions["work"], mapping, frame=15)
    source_to_target_distance_scale = (
        module.armature_uniform_scale(source_armature)
        / module.armature_uniform_scale(target_armature)
    )
    target_work_basis = core_work_pose_basis(
        module, target_armature, mapping, source_work_reference,
        basis_alignments, source_to_target_distance_scale)
    lod1, lod1_weld_metrics = module.make_lod1(target_mesh, target_collection)

    # Carry the authored source branch onto the target hand. No skin pinch solver runs here.
    branch, _ = module.copy_work_branch(
        source_branch, source_armature, target_collection, source_to_target_alignment)
    branch.name = BRANCH_NAME
    branch_relative = (
        target_armature.matrix_world
        @ target_armature.pose.bones["LeftHand"].matrix
    ).inverted() @ branch.matrix_world
    branch_parent_error = parent_branch_to_left_hand(module, branch, target_armature)

    retargeted_actions = {}
    retarget_metrics = {}
    for clip in EXPECTED_CLIPS:
        action, metrics = retarget_core_action(
            module, scene, source_armature, target_armature, source_actions[clip],
            clip, mapping, target_depths, source_to_target_alignment,
            source_work_reference, target_work_basis, source_to_target_distance_scale)
        retargeted_actions[clip] = action
        retarget_metrics[clip] = metrics

    target_animation = target_armature.animation_data
    target_animation.action = retargeted_actions["work"]
    slots = getattr(retargeted_actions["work"], "slots", None)
    if hasattr(target_animation, "action_slot") and slots and len(slots) == 1:
        target_animation.action_slot = slots[0]

    preserved_objects = {target_root, target_armature, target_mesh, lod1, branch}
    for obj in list(scene.objects):
        if obj not in preserved_objects:
            module.bpy.data.objects.remove(obj, do_unlink=True)
    for action in list(module.bpy.data.actions):
        if action not in retargeted_actions.values():
            module.bpy.data.actions.remove(action)

    target_animation.action = retargeted_actions["work"]
    scene.frame_set(int(round(retargeted_actions["work"].frame_range[0])))
    module.bpy.context.view_layer.update()
    selection = [target_root, target_armature, target_mesh, lod1, branch]
    module.bpy.ops.object.select_all(action="DESELECT")
    for obj in selection:
        obj.hide_select = False
        obj.select_set(True)
        obj.hide_render = False
        obj.hide_viewport = False
    module.bpy.context.view_layer.objects.active = target_root
    branch_parent_type = branch.parent_type
    branch_parent_bone = branch.parent_bone
    lod1_mesh_metrics = module.mesh_metrics(lod1)
    with warnings.catch_warnings(record=True) as exporter_warnings:
        warnings.simplefilter("always", RuntimeWarning)
        module.bpy.ops.export_scene.gltf(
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
    exporter_warning_records = [{
        "category": warning.category.__name__,
        "message": str(warning.message),
        "file": warning.filename,
        "line": warning.lineno,
        "source_line": warning.line,
    } for warning in exporter_warnings]
    module.bpy.context.preferences.filepaths.save_version = 0
    module.bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT_BLEND), compress=True)
    glb_metrics = verify_core_candidate(module)
    review_metrics = render_core_review(module)

    manifest = {
        "schema": "urman.shurale-meshy-v4-core24-motion-candidate.v1",
        "status": "source-only core-motion pilot; not canonical, not final art, no credible pinch-hold claim",
        "created_at_utc": datetime.now(timezone.utc).isoformat(),
        "authoring_environment": {
            "blender_version": module.bpy.app.version_string,
            "retarget_implementation": SOURCE_RETARGET.relative_to(PROJECT_ROOT).as_posix(),
            "retarget_implementation_sha256": source_script_sha256,
        },
        "inputs": {
            "rigged_whole_actor": {
                "path": RIG_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(RIG_GLB),
                "bytes": RIG_GLB.stat().st_size,
                "source_skin_joints": EXPECTED_TARGET_BONES,
                "source_armature_object": target_armature_object_name,
                "source_mesh_object": target_mesh_object_name,
                "mesh_metrics": target_raw_metrics,
            },
            "canonical_motion": {
                "path": CANONICAL_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(CANONICAL_GLB),
                "bytes": CANONICAL_GLB.stat().st_size,
                "source_bones": EXPECTED_SOURCE_BONES,
                "clips": list(EXPECTED_CLIPS),
            },
        },
        "mapping": {
            "mapped_source_core_bones": mapping,
            "mapped_count": len(mapping),
            "unmapped_source_root_and_fingers": ["Root", *unmapped_source],
            "unmapped_target_helpers": sorted(EXPECTED_TARGET_JOINTS - set(mapping.values())),
            "joint_translation_policy": "Transfer mapped source local matrix_basis translations relative to the authored work reference, scaled by source/target armature ratio; keep the imported target rest offsets intact.",
            "target_armature_object_scale": list(target_armature_object_scale),
            "scale_policy": "Mapped target pose scales are explicitly unit for all frames; preserve the imported uniform 0.01 target armature object scale so the 235-unit source mesh evaluates to its authored 2.35 m world height.",
        },
        "clips": retarget_metrics,
        "branch": {
            "parent_type": branch_parent_type,
            "parent_bone": branch_parent_bone,
            "relative_to_left_hand": module.json_safe(branch_relative),
            "parent_matrix_error": branch_parent_error,
            "measured_pinch_hold_solver": "not run",
            "credible_work_hold": "not claimed; 24-joint rig has no independently weighted digit controls",
        },
        "lod1": {
            "decimate_ratio": module.LOD1_RATIO,
            "position_weld": lod1_weld_metrics,
            "mesh_metrics": lod1_mesh_metrics,
        },
        "candidate": {
            "glb": {
                "path": OUTPUT_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(OUTPUT_GLB),
                "bytes": OUTPUT_GLB.stat().st_size,
                "verification": glb_metrics,
            },
            "blend": {
                "path": OUTPUT_BLEND.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(OUTPUT_BLEND),
                "bytes": OUTPUT_BLEND.stat().st_size,
            },
            "rendered_review": review_metrics,
            "exporter_warnings": exporter_warning_records,
            "limitations": [
                "The candidate preserves the seven named core-motion clips but deliberately omits 30 finger channels and the measured two-finger work-hold solver.",
                "The branch follows LeftHand as an authored source object; contact, grasp readability, and final motion/art acceptance remain open.",
                "Source art and PBR are reviewed in exported views only; this is not installed into the game or promoted to canonical.",
            ],
        },
    }
    OUTPUT_MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
                               encoding="utf-8")
    print(json.dumps({
        "candidate": str(OUTPUT_GLB),
        "manifest": str(OUTPUT_MANIFEST),
        "mapped_core_bones": len(mapping),
        "unmapped_finger_bones": len(unmapped_source),
        "clips": list(EXPECTED_CLIPS),
        "glb_sha256": file_sha256(OUTPUT_GLB),
        "views": review_metrics["rendered_views"],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
