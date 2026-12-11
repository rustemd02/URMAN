"""Retarget the frozen v6 Shurale motion onto Meshy v3's 66-bone skin.

Run with the repository-pinned Blender 4.5.12 binary. Inputs are read-only;
all authored outputs stay in this directory.
"""

from collections import Counter
from datetime import datetime, timezone
from hashlib import sha256
import json
import math
from pathlib import Path
import struct
import warnings

import bmesh
import bpy
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree


SCRIPT_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = next(parent for parent in SCRIPT_DIR.parents if (parent / "game").is_dir())
V3_DIR = SCRIPT_DIR.parent
MESHY_GLB = V3_DIR / "meshy71-rigged-all.glb"
CANONICAL_GLB = PROJECT_ROOT / "game/assets/photoworlds/shurale/shurale_v1.glb"
OUTPUT_GLB = SCRIPT_DIR / "shurale_meshy_v3_motion_candidate.glb"
OUTPUT_BLEND = SCRIPT_DIR / "shurale_meshy_v3_motion_candidate.blend"
OUTPUT_MANIFEST = SCRIPT_DIR / "manifest.json"
VIEW_DIR = SCRIPT_DIR / "views"

EXPECTED_MESHY_SHA256 = "3eb6d7522ed67a2fda347b607568828c420ad0f50642d00eeb586c01d20121aa"
EXPECTED_CANONICAL_SHA256 = "e4476b0e636f2e984bd436bbd878fe004b61cf451c5e0dc9c55942cfa846f191"
EXPECTED_CLIPS = ("work", "noticed", "gesture", "speak", "yield", "step", "idle")
EXPECTED_TARGET_BONES = 66
EXPECTED_SOURCE_BONES = 53
TARGET_ARMATURE_NAME = "target_character"
TARGET_MESH_NAME = "low_poly_unwrapped"
SOURCE_ARMATURE_NAME = "ShuraleRig"
SOURCE_BRANCH_NAME = "ShuraleWorkBranch"
ROOT_NAME = "ShuraleRoot"
RIG_NAME = "ShuraleRig"
LOD0_NAME = "ShuraleBody_LOD0"
LOD1_NAME = "ShuraleBody_LOD1"
BRANCH_NAME = "ShuraleWorkBranch"
LOD1_RATIO = 0.43
FULL_DIRECTION = Vector((-0.423573, 0.887486, 0.181531)).normalized()
HAND_DIRECTION = FULL_DIRECTION.copy()
WORK_IK_TARGETS_ROOT_LOCAL_M = {
    "l": Vector((-0.3385576903820038, 0.479623407125473, 1.7210016250610352)),
    "r": Vector((0.21159856021404266, 0.49372994899749756, 1.7633212804794312)),
}
WORK_IK_POLES_ROOT_LOCAL_M = {
    "l": Vector((-0.479623407125473, 0.7053285241127014, 1.551722764968872)),
    "r": Vector((0.479623407125473, 0.7053285241127014, 1.551722764968872)),
}
WORK_CONTACT_GROUPS = {
    "left": "mixamorig:LeftHandIndex1",
    "right": "mixamorig:RightHandThumb2",
}
WORK_STROKE_FRAMES = (1, 8, 15, 22, 30)
WORK_STROKE_OFFSETS_M = (0.0, 0.012, 0.0, -0.012, 0.0)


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
    return [round(float(component), 7) for component in value]


def ensure_source_pins():
    if bpy.app.version_string != "4.5.12 LTS":
        raise RuntimeError(f"Expected pinned Blender 4.5.12 LTS, got {bpy.app.version_string}")
    for path, expected in ((MESHY_GLB, EXPECTED_MESHY_SHA256),
                           (CANONICAL_GLB, EXPECTED_CANONICAL_SHA256)):
        actual = file_sha256(path)
        if actual != expected:
            raise RuntimeError(f"Pinned input SHA mismatch for {path}: {actual}")


def import_glb(path):
    bpy.ops.import_scene.gltf(filepath=str(path))


def clear_pose(armature):
    animation_data = armature.animation_data_create()
    animation_data.use_nla = False
    animation_data.action = None
    for track in animation_data.nla_tracks:
        track.mute = True
    for pose_bone in armature.pose.bones:
        pose_bone.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()


def assign_action(armature, action):
    animation_data = armature.animation_data_create()
    animation_data.use_nla = False
    for track in animation_data.nla_tracks:
        track.mute = True
    animation_data.action = action
    slots = getattr(action, "slots", None)
    if hasattr(animation_data, "action_slot") and slots and len(slots) == 1:
        animation_data.action_slot = slots[0]


def action_bone_mapping(source_armature, target_armature):
    mapping = {
        "pelvis": "mixamorig:Hips",
        "spine_01": "mixamorig:Spine",
        "spine_02": "mixamorig:Spine1",
        "spine_03": "mixamorig:Spine2",
        "neck_01": "mixamorig:Neck",
        "head": "mixamorig:Head",
    }
    for side, target_side in (("l", "Left"), ("r", "Right")):
        mapping.update({
            f"clavicle_{side}": f"mixamorig:{target_side}Shoulder",
            f"upperarm_{side}": f"mixamorig:{target_side}Arm",
            f"lowerarm_{side}": f"mixamorig:{target_side}ForeArm",
            f"hand_{side}": f"mixamorig:{target_side}Hand",
            f"thigh_{side}": f"mixamorig:{target_side}UpLeg",
            f"calf_{side}": f"mixamorig:{target_side}Leg",
            f"foot_{side}": f"mixamorig:{target_side}Foot",
            f"ball_{side}": f"mixamorig:{target_side}ToeBase",
        })
        for source_finger, target_finger in (("thumb", "Thumb"), ("index", "Index"),
                                              ("middle", "Middle"), ("ring", "Ring"),
                                              ("pinky", "Pinky")):
            for segment in range(1, 4):
                mapping[f"{source_finger}_{segment:02d}_{side}"] = (
                    f"mixamorig:{target_side}Hand{target_finger}{segment}")

    missing_source = sorted(set(mapping) - set(source_armature.data.bones.keys()))
    missing_target = sorted(set(mapping.values()) - set(target_armature.data.bones.keys()))
    if missing_source or missing_target:
        raise RuntimeError(f"Incomplete explicit rest map: source={missing_source}, target={missing_target}")
    if len(mapping) != EXPECTED_SOURCE_BONES - 1:
        raise RuntimeError(f"Expected 52 mapped source bones (excluding non-moving Root), got {len(mapping)}")
    return mapping


def bone_depth(bone):
    depth = 0
    while bone.parent is not None:
        depth += 1
        bone = bone.parent
    return depth


def mapped_bones_by_target_depth(mapping, target_armature):
    result = {}
    for source_name, target_name in mapping.items():
        depth = bone_depth(target_armature.data.bones[target_name])
        result.setdefault(depth, []).append((source_name, target_name))
    return {depth: sorted(items, key=lambda item: item[1]) for depth, items in sorted(result.items())}


def world_rest_matrix(armature, bone_name):
    return armature.matrix_world @ armature.data.bones[bone_name].matrix_local


def rotation_only(matrix):
    rotation = matrix.to_quaternion()
    rotation.normalize()
    return rotation.to_matrix().to_4x4()


def armature_uniform_scale(armature):
    scale = armature.matrix_world.to_scale()
    values = [float(component) for component in scale]
    if max(values) - min(values) > 1e-5 or min(values) <= 0.0:
        raise RuntimeError(f"Retarget expects positive uniform armature scale, got {values}")
    return sum(values) / 3.0


def bone_basis_alignment(source_armature, target_armature, source_name, target_name,
                         source_to_target_alignment):
    """Map source bone-local animation axes into target bone-local axes."""
    source_bone = source_armature.data.bones[source_name]
    target_bone = target_armature.data.bones[target_name]
    source_parent_world = (world_rest_matrix(source_armature, source_bone.parent.name)
                           if source_bone.parent else source_armature.matrix_world)
    target_parent_world = (world_rest_matrix(target_armature, target_bone.parent.name)
                           if target_bone.parent else target_armature.matrix_world)
    source_rest_world = world_rest_matrix(source_armature, source_name)
    target_rest_world = world_rest_matrix(target_armature, target_name)

    source_parent_rotation = rotation_only(source_parent_world)
    target_parent_rotation = rotation_only(target_parent_world)
    source_local_rest_rotation = source_parent_rotation.inverted() @ rotation_only(source_rest_world)
    target_local_rest_rotation = target_parent_rotation.inverted() @ rotation_only(target_rest_world)
    parent_axes = (target_parent_rotation.inverted()
                   @ source_to_target_alignment
                   @ source_parent_rotation)
    return target_local_rest_rotation.inverted() @ parent_axes @ source_local_rest_rotation


def matrix_delta(current_world, rest_world):
    return current_world @ rest_world.inverted()


def prune_mesh_weights(mesh_object, bone_names):
    """Match the existing Shurale export policy: highest four weights, normalized."""
    assignments = {}
    missing_vertices = []
    histogram = Counter()
    groups = mesh_object.vertex_groups
    for vertex in mesh_object.data.vertices:
        candidates = [(groups[item.group].name, float(item.weight))
                      for item in vertex.groups
                      if item.group < len(groups)
                      and groups[item.group].name in bone_names
                      and item.weight > 1e-7]
        candidates.sort(key=lambda item: (-item[1], item[0]))
        chosen = candidates[:4]
        total = sum(weight for _, weight in chosen)
        if total <= 1e-9:
            missing_vertices.append(vertex.index)
            continue
        histogram[len(chosen)] += 1
        for name, weight in chosen:
            assignments.setdefault(name, []).append((vertex.index, weight / total))
    if missing_vertices:
        raise RuntimeError(f"Skinned mesh has vertices without rig weights: {missing_vertices[:8]}")
    for group in list(groups):
        groups.remove(group)
    for name in sorted(assignments):
        group = groups.new(name=name)
        for vertex_index, weight in assignments[name]:
            group.add([vertex_index], weight, "REPLACE")
    max_influences = 0
    max_sum_error = 0.0
    stored_histogram = Counter()
    for vertex in mesh_object.data.vertices:
        weights = [float(item.weight) for item in vertex.groups if item.weight > 1e-7]
        stored_histogram[len(weights)] += 1
        max_influences = max(max_influences, len(weights))
        max_sum_error = max(max_sum_error, abs(sum(weights) - 1.0))
    if max_influences > 4 or max_sum_error > 1e-5:
        raise RuntimeError(f"Weight pruning failed: max influences={max_influences}, sum error={max_sum_error}")
    return {
        "policy": "highest four influences per vertex, sorted by descending weight then group name, normalized",
        "selected_top_four_histogram": {str(count): value for count, value in sorted(histogram.items())},
        "after_histogram": {str(count): value for count, value in sorted(stored_histogram.items())},
        "maximum_influences": max_influences,
        "max_weight_sum_error": max_sum_error,
        "normalized": True,
    }


def key_current_pose(armature, action, frame, mapped_targets, previous_quaternions):
    for target_name in mapped_targets:
        pose_bone = armature.pose.bones[target_name]
        rotation = pose_bone.rotation_quaternion.copy()
        rotation.normalize()
        previous = previous_quaternions.get(target_name)
        if previous is not None and rotation.dot(previous) < 0.0:
            rotation.negate()
            pose_bone.rotation_quaternion = rotation
        previous_quaternions[target_name] = rotation.copy()
        for data_path in ("location", "rotation_quaternion", "scale"):
            pose_bone.keyframe_insert(data_path=data_path, frame=frame, group=target_name)


def capture_source_action_basis(scene, source_armature, source_action, mapping, frame=None):
    clear_pose(source_armature)
    assign_action(source_armature, source_action)
    sample_frame = int(round(source_action.frame_range[0])) if frame is None else int(frame)
    scene.frame_set(sample_frame)
    bpy.context.view_layer.update()
    return {
        source_name: source_armature.pose.bones[source_name].matrix_basis.copy()
        for source_name in mapping
    }, sample_frame


def interpolate_basis_matrix(left, right, amount):
    left_location, left_rotation, left_scale = left.decompose()
    right_location, right_rotation, right_scale = right.decompose()
    rotation = left_rotation.slerp(right_rotation, amount)
    return Matrix.LocRotScale(left_location.lerp(right_location, amount), rotation,
                              left_scale.lerp(right_scale, amount))


def sample_work_pose_basis(samples, frame):
    frames = sorted(samples)
    if frame <= frames[0]:
        return samples[frames[0]]
    if frame >= frames[-1]:
        return samples[frames[-1]]
    for first, second in zip(frames, frames[1:]):
        if first <= frame <= second:
            amount = (frame - first) / (second - first)
            return {
                name: interpolate_basis_matrix(samples[first][name], samples[second][name], amount)
                for name in samples[first]
            }
    raise RuntimeError(f"No work-pose sample interval contains frame {frame}")


def retarget_action(scene, source_armature, target_armature, source_action, clip_name,
                    mapping, target_depths, source_to_target_alignment,
                    source_work_reference, target_work_basis, work_pose_samples):
    clear_pose(source_armature)
    assign_action(source_armature, source_action)
    clear_pose(target_armature)
    target_animation = target_armature.animation_data_create()
    target_animation.use_nla = False
    target_animation.action = None

    action = bpy.data.actions.new(name=clip_name)
    action.use_fake_user = True
    target_animation.action = action
    slots = getattr(action, "slots", None)
    if hasattr(target_animation, "action_slot") and slots and len(slots) == 1:
        target_animation.action_slot = slots[0]

    start = int(round(source_action.frame_range[0]))
    end = int(round(source_action.frame_range[1]))
    if end <= start:
        raise RuntimeError(f"Action {clip_name} has invalid source frame range {source_action.frame_range}")
    scene.frame_start = start
    scene.frame_end = end

    source_to_target_distance_scale = armature_uniform_scale(source_armature) / armature_uniform_scale(target_armature)
    mapped_targets = [target_name for entries in target_depths.values() for _, target_name in entries]
    previous_quaternions = {}
    root_delta_samples = []
    transition_pose_samples = []
    basis_alignments = {
        (source_name, target_name): bone_basis_alignment(
            source_armature, target_armature, source_name, target_name, source_to_target_alignment)
        for source_name, target_name in mapping.items()
    }
    source_work_hips_location = source_work_reference["pelvis"].translation.copy()

    for frame in range(start, end + 1):
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        base_basis = sample_work_pose_basis(work_pose_samples, frame) if clip_name == "work" else target_work_basis
        apply_pose_basis_snapshot(target_armature, base_basis)
        for depth, entries in target_depths.items():
            for source_name, target_name in entries:
                source_pose_bone = source_armature.pose.bones[source_name]
                target_pose_bone = target_armature.pose.bones[target_name]
                axis_map = basis_alignments[(source_name, target_name)].to_quaternion()
                axis_map.normalize()
                source_reference_rotation = source_work_reference[source_name].to_quaternion()
                source_action_rotation = source_pose_bone.matrix_basis.to_quaternion()
                source_reference_rotation.normalize()
                source_action_rotation.normalize()
                source_delta = source_reference_rotation.inverted() @ source_action_rotation
                target_base_rotation = target_pose_bone.matrix_basis.to_quaternion()
                target_base_rotation.normalize()
                target_rotation = target_base_rotation @ axis_map @ source_delta @ axis_map.inverted()
                target_rotation.normalize()
                target_pose_bone.rotation_quaternion = target_rotation
                if target_name == "mixamorig:Hips":
                    source_translation = source_pose_bone.matrix_basis.translation
                    source_delta_translation = source_translation - source_work_hips_location
                    target_pose_bone.location = (
                        target_pose_bone.matrix_basis.translation
                        + axis_map @ (source_delta_translation * source_to_target_distance_scale))
            bpy.context.view_layer.update()

        root_pose_world = source_armature.matrix_world @ source_armature.pose.bones["Root"].matrix
        root_rest_world = world_rest_matrix(source_armature, "Root")
        root_delta = matrix_delta(root_pose_world, root_rest_world)
        root_delta_samples.append({
            "frame": frame,
            "translation_m": vec3(root_delta.translation),
            "scale": vec3(root_delta.to_scale()),
        })
        if frame in (start, end):
            target_pose = target_armature.pose.bones
            max_rotation_delta = 0.0
            for _, target_name in mapping.items():
                max_rotation_delta = max(
                    max_rotation_delta,
                    (target_pose[target_name].rotation_quaternion
                     @ (target_pose_basis_rotation(base_basis[target_name]).inverted())).angle,
                )
            transition_pose_samples.append({
                "frame": frame,
                "max_mapped_rotation_delta_rad_from_work_base": max_rotation_delta,
            })
        key_current_pose(target_armature, action, frame, mapped_targets, previous_quaternions)

    for fcurve in action.fcurves:
        for point in fcurve.keyframe_points:
            point.interpolation = "LINEAR"
    return action, {
        "frame_range": [start, end],
        "root_delta_samples": root_delta_samples,
        "work_pose_transition_samples": transition_pose_samples,
        "hips_location_policy": "The baked IK work basis is retained for all mapped bones; only source Hips matrix_basis translation deltas from the work reference are transferred with the source/target armature world-scale ratio.",
        "source_to_target_distance_scale": source_to_target_distance_scale,
    }


def target_pose_basis_rotation(basis_matrix):
    rotation = basis_matrix.to_quaternion()
    rotation.normalize()
    return rotation


def copy_work_branch(source_branch, source_armature, target_collection, source_to_target_alignment):
    if source_branch.parent != source_armature or source_branch.parent_type != "BONE" or source_branch.parent_bone != "hand_l":
        raise RuntimeError("Pinned source work branch is no longer parented to ShuraleRig/hand_l")
    evaluated_source_branch = source_branch.evaluated_get(bpy.context.evaluated_depsgraph_get())
    aligned_source_branch_world = source_to_target_alignment @ evaluated_source_branch.matrix_world
    branch = bpy.data.objects.new(BRANCH_NAME, source_branch.data.copy())
    target_collection.objects.link(branch)
    branch.matrix_world = aligned_source_branch_world
    bpy.context.view_layer.update()
    return branch, aligned_source_branch_world.copy()


def add_work_ik(target_armature, target_root, target_collection):
    targets = {}
    poles = {}
    constraints = []
    for side, target_side in (("l", "Left"), ("r", "Right")):
        target = bpy.data.objects.new(f"MeshyWorkIKTarget_{side}", None)
        target.empty_display_type = "SPHERE"
        target.empty_display_size = 0.025
        target_collection.objects.link(target)
        target.parent = target_root
        target.matrix_parent_inverse = Matrix.Identity(4)
        target.location = WORK_IK_TARGETS_ROOT_LOCAL_M[side]
        targets[side] = target

        pole = bpy.data.objects.new(f"MeshyWorkIKPole_{side}", None)
        pole.empty_display_type = "CIRCLE"
        pole.empty_display_size = 0.02
        target_collection.objects.link(pole)
        pole.parent = target_root
        pole.matrix_parent_inverse = Matrix.Identity(4)
        pole.location = WORK_IK_POLES_ROOT_LOCAL_M[side]
        poles[side] = pole

        constraint = target_armature.pose.bones[f"mixamorig:{target_side}ForeArm"].constraints.new("IK")
        constraint.name = f"Meshy work hold IK {side}"
        constraint.target = target
        constraint.pole_target = pole
        constraint.chain_count = 2
        constraint.iterations = 160
        constraint.use_stretch = False
        constraint.pole_angle = math.pi if side == "l" else 0.0
        constraints.append(constraint)
    bpy.context.view_layer.update()
    return targets, poles, constraints


def evaluated_pose_basis_snapshot(armature):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated_armature = armature.evaluated_get(depsgraph)
    pose_matrices = {
        bone.name: evaluated_armature.pose.bones[bone.name].matrix.copy()
        for bone in armature.data.bones
    }
    basis_matrices = {}
    for bone in armature.data.bones:
        if bone.parent:
            parent_pose = pose_matrices[bone.parent.name]
            parent_rest = bone.parent.matrix_local
        else:
            parent_pose = Matrix.Identity(4)
            parent_rest = Matrix.Identity(4)
        rest_local = parent_rest.inverted() @ bone.matrix_local
        basis_matrices[bone.name] = rest_local.inverted() @ parent_pose.inverted() @ pose_matrices[bone.name]
    return basis_matrices, pose_matrices


def apply_pose_basis_snapshot(armature, basis_matrices):
    for pose_bone in armature.pose.bones:
        pose_bone.matrix_basis = basis_matrices.get(pose_bone.name, Matrix.Identity(4))
    bpy.context.view_layer.update()


def remove_work_ik(target_armature, targets, poles, constraints):
    for pose_bone in target_armature.pose.bones:
        for constraint in list(pose_bone.constraints):
            if constraint in constraints:
                pose_bone.constraints.remove(constraint)
    for obj in [*targets.values(), *poles.values()]:
        if bpy.data.objects.get(obj.name) is obj:
            bpy.data.objects.remove(obj, do_unlink=True)
    bpy.context.view_layer.update()


def set_target_work_baseline(target_armature, mapping, source_reference, basis_alignments,
                             source_to_target_distance_scale):
    for pose_bone in target_armature.pose.bones:
        pose_bone.matrix_basis = Matrix.Identity(4)
    for source_name, target_name in mapping.items():
        axis_map = basis_alignments[(source_name, target_name)].to_quaternion()
        axis_map.normalize()
        source_rotation = source_reference[source_name].to_quaternion()
        source_rotation.normalize()
        pose_bone = target_armature.pose.bones[target_name]
        pose_bone.rotation_mode = "QUATERNION"
        pose_bone.rotation_quaternion = axis_map @ source_rotation @ axis_map.inverted()
        pose_bone.location = (0.0, 0.0, 0.0)
        if target_name == "mixamorig:Hips":
            pose_bone.location = axis_map @ (
                source_reference[source_name].translation * source_to_target_distance_scale)
        pose_bone.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()


def find_branch_hand_contact(body, branch, group_name):
    group = body.vertex_groups.get(group_name)
    if group is None:
        raise RuntimeError(f"Meshy skin is missing measured grip group {group_name!r}")
    mask_modifiers = [modifier for modifier in body.modifiers if modifier.type == "MASK"]
    mask_states = [(modifier, modifier.show_viewport) for modifier in mask_modifiers]
    for modifier in mask_modifiers:
        modifier.show_viewport = False
    evaluated_body = None
    evaluated_branch = None
    body_mesh = None
    branch_mesh = None
    try:
        bpy.context.view_layer.update()
        depsgraph = bpy.context.evaluated_depsgraph_get()
        evaluated_body = body.evaluated_get(depsgraph)
        body_mesh = evaluated_body.to_mesh(preserve_all_data_layers=True, depsgraph=depsgraph)
        evaluated_branch = branch.evaluated_get(depsgraph)
        branch_mesh = evaluated_branch.to_mesh(preserve_all_data_layers=True, depsgraph=depsgraph)
        if len(body_mesh.vertices) != len(body.data.vertices):
            raise RuntimeError(
                f"Evaluated skin topology changed while measuring {group_name}: "
                f"{len(body.data.vertices)} source vs {len(body_mesh.vertices)} evaluated vertices")
        selected = {
            vertex.index for vertex in body.data.vertices
            if any(item.group == group.index and item.weight >= 0.02 for item in vertex.groups)
        }
        polygons = [
            list(polygon.vertices) for polygon in body_mesh.polygons
            if sum(index in selected for index in polygon.vertices) >= 2
        ]
        if not polygons:
            raise RuntimeError(f"No evaluated grip surface faces matched {group_name!r}")
        body_points = [evaluated_body.matrix_world @ vertex.co for vertex in body_mesh.vertices]
        skin_tree = BVHTree.FromPolygons(body_points, polygons, all_triangles=False)
        branch_points = [evaluated_branch.matrix_world @ vertex.co for vertex in branch_mesh.vertices]
        best = None
        for point in branch_points:
            nearest = skin_tree.find_nearest(point)
            if nearest is not None and (best is None or nearest[3] < best["distance_m"]):
                best = {"branch_point": point.copy(), "hand_point": nearest[0].copy(),
                        "distance_m": float(nearest[3])}
        if best is None:
            raise RuntimeError(f"No branch/skin closest-point pair found for {group_name!r}")
        return best
    finally:
        if evaluated_body is not None and body_mesh is not None:
            evaluated_body.to_mesh_clear()
        if evaluated_branch is not None and branch_mesh is not None:
            evaluated_branch.to_mesh_clear()
        for modifier, show_viewport in mask_states:
            modifier.show_viewport = show_viewport
        bpy.context.view_layer.update()


def align_branch_to_working_hands(body, branch, root, targets):
    groups = {"left": WORK_CONTACT_GROUPS["left"], "right": WORK_CONTACT_GROUPS["right"]}
    before = {side: find_branch_hand_contact(body, branch, group) for side, group in groups.items()}
    left = before["left"]
    right = before["right"]
    branch_translation = left["hand_point"] - left["branch_point"]
    branch.matrix_world = Matrix.Translation(branch_translation) @ branch.matrix_world
    bpy.context.view_layer.update()

    right_branch_point = right["branch_point"] + branch_translation
    right_target_world = targets["r"].matrix_world.translation.copy()
    right_thumb_offset = right["hand_point"] - right_target_world
    root_inverse = root.matrix_world.inverted()
    targets["r"].location = root_inverse @ (right_branch_point - right_thumb_offset)
    bpy.context.view_layer.update()

    correction_count = 0
    for _ in range(6):
        current = find_branch_hand_contact(body, branch, groups["right"])
        if current["distance_m"] <= 0.002:
            break
        targets["r"].location += root_inverse.to_3x3() @ (
            current["branch_point"] - current["hand_point"])
        correction_count += 1
        bpy.context.view_layer.update()
    after = {side: find_branch_hand_contact(body, branch, group) for side, group in groups.items()}
    max_gap = max(value["distance_m"] for value in after.values())
    if max_gap > 0.002:
        raise RuntimeError(
            "Measured Meshy grip solve failed: "
            f"left={after['left']['distance_m']:.6f}m, right={after['right']['distance_m']:.6f}m "
            f"after {correction_count} right-target corrections")
    axis = after["right"]["branch_point"] - after["left"]["branch_point"]
    if axis.length < 0.02:
        raise RuntimeError(f"Measured grip contacts are too close to define a safe work stroke: {axis.length:.6f}m")
    return {
        "contact_groups": groups,
        "left_gap_before_m": before["left"]["distance_m"],
        "right_gap_before_m": before["right"]["distance_m"],
        "left_gap_after_m": after["left"]["distance_m"],
        "right_gap_after_m": after["right"]["distance_m"],
        "branch_translation_world_m": vec3(branch_translation),
        "right_ik_target_solved_root_local_m": vec3(targets["r"].location),
        "right_thumb_surface_offset_before_m": vec3(right_thumb_offset),
        "right_ik_target_corrections": correction_count,
        "work_stroke_axis_world": vec3(axis.normalized()),
        "method": "Rigidly aligns the real branch mesh to the evaluated left index skin, then moves only the right IK target using measured thumb-surface offset and bounded closest-surface corrections, matching the existing v4 contact solver.",
    }


def author_work_hold(scene, source_armature, source_branch, target_armature, target_mesh,
                     target_root, target_collection, mapping, source_reference,
                     basis_alignments, source_to_target_distance_scale,
                     source_to_target_alignment):
    set_target_work_baseline(target_armature, mapping, source_reference, basis_alignments,
                             source_to_target_distance_scale)
    targets, poles, constraints = add_work_ik(target_armature, target_root, target_collection)
    branch, _ = copy_work_branch(source_branch, source_armature, target_collection,
                                 source_to_target_alignment)
    grip = align_branch_to_working_hands(target_mesh, branch, target_root, targets)
    axis_world = Vector(grip["work_stroke_axis_world"])
    root_inverse = target_root.matrix_world.inverted()
    axis_root = root_inverse.to_3x3() @ axis_world
    right_target_base = targets["r"].location.copy()
    pose_samples = {}
    pose_matrices_by_frame = {}
    for frame, offset in zip(WORK_STROKE_FRAMES, WORK_STROKE_OFFSETS_M):
        scene.frame_set(frame)
        set_target_work_baseline(target_armature, mapping, source_reference, basis_alignments,
                                 source_to_target_distance_scale)
        targets["l"].location = WORK_IK_TARGETS_ROOT_LOCAL_M["l"]
        targets["r"].location = right_target_base + axis_root * offset
        bpy.context.view_layer.update()
        pose_basis, pose_matrices = evaluated_pose_basis_snapshot(target_armature)
        pose_samples[frame] = pose_basis
        pose_matrices_by_frame[frame] = pose_matrices
    target_work_basis = pose_samples[15]
    targets["r"].location = right_target_base
    scene.frame_set(15)
    bpy.context.view_layer.update()
    remove_work_ik(target_armature, targets, poles, constraints)
    apply_pose_basis_snapshot(target_armature, target_work_basis)
    restored_basis, restored_pose = evaluated_pose_basis_snapshot(target_armature)
    max_bake_error = max(
        abs(pose_matrices_by_frame[15][bone.name][row][column]
            - restored_pose[bone.name][row][column])
        for bone in target_armature.data.bones
        for row in range(4) for column in range(4)
    )
    if max_bake_error > 0.002:
        raise RuntimeError(f"Work IK bake changed the evaluated pose by {max_bake_error:.7f}")
    parent_error = parent_branch_to_working_hand(branch, target_armature)
    contact_after_bake = {
        side: find_branch_hand_contact(target_mesh, branch, group)
        for side, group in grip["contact_groups"].items()
    }
    if max(value["distance_m"] for value in contact_after_bake.values()) > 0.002:
        raise RuntimeError(
            "Baked Meshy working pose lost measured branch contact: "
            f"left={contact_after_bake['left']['distance_m']:.6f}m, "
            f"right={contact_after_bake['right']['distance_m']:.6f}m")
    grip.update({
        "left_gap_after_ik_bake_m": contact_after_bake["left"]["distance_m"],
        "right_gap_after_ik_bake_m": contact_after_bake["right"]["distance_m"],
        "branch_parent_bone": "mixamorig:LeftHand",
        "branch_parent_matrix_error": parent_error,
        "ik_bake_max_pose_matrix_error": max_bake_error,
        "stroke_frames": list(WORK_STROKE_FRAMES),
        "stroke_offsets_m": list(WORK_STROKE_OFFSETS_M),
        "right_target_motion_axis_root_local": vec3(axis_root),
        "pose_bake_policy": "Evaluated 2-bone arm IK is snapshotted into target-local pose bases and then the constraints/helpers are removed; original Meshy joint rest offsets and segment lengths remain unchanged.",
    })
    return branch, target_work_basis, pose_samples, grip


def parent_branch_to_working_hand(branch, target_armature):
    world_matrix = branch.matrix_world.copy()
    branch.parent = target_armature
    branch.parent_type = "BONE"
    branch.parent_bone = "mixamorig:LeftHand"
    branch.matrix_parent_inverse = Matrix.Identity(4)
    branch.matrix_world = world_matrix
    bpy.context.view_layer.update()
    error = max(abs(branch.matrix_world[row][column] - world_matrix[row][column])
                for row in range(4) for column in range(4))
    if error > 1e-5:
        raise RuntimeError(f"Branch moved while parenting to left grip: matrix error={error:.7f}")
    return error


def mesh_face_corner_uv_signature(mesh):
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
    return sha256("\n".join(sorted(rows)).encode("utf-8")).hexdigest()


def mesh_connected_components(mesh):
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


def weld_exact_position_vertices(mesh_object):
    mesh = mesh_object.data
    uv_signature_before = mesh_face_corner_uv_signature(mesh)
    vertices_before = len(mesh.vertices)
    faces_before = len(mesh.polygons)
    components_before = mesh_connected_components(mesh)
    group_names = {group.index: group.name for group in mesh_object.vertex_groups}

    bm = bmesh.new()
    bm.from_mesh(mesh)
    deform_layer = bm.verts.layers.deform.active
    if deform_layer is None:
        bm.free()
        raise RuntimeError("LOD0 copy has no skin deform layer for seam welding")

    def named_weights(vertex):
        return {
            group_names.get(index, f"<group:{index}>"): float(weight)
            for index, weight in vertex[deform_layer].items()
            if weight > 0.0
        }

    first_by_position = {}
    targetmap = {}
    duplicate_positions = set()
    mismatched_weight_groups = 0
    maximum_weight_delta = 0.0
    for vertex in bm.verts:
        key = tuple(float(value) for value in vertex.co)
        first = first_by_position.get(key)
        if first is None:
            first_by_position[key] = vertex
            continue
        duplicate_positions.add(key)
        first_weights = named_weights(first)
        current_weights = named_weights(vertex)
        delta = max((abs(first_weights.get(name, 0.0) - current_weights.get(name, 0.0))
                     for name in set(first_weights) | set(current_weights)), default=0.0)
        maximum_weight_delta = max(maximum_weight_delta, delta)
        if set(first_weights) != set(current_weights) or delta > 1e-7:
            mismatched_weight_groups += 1
            continue
        targetmap[vertex] = first

    if mismatched_weight_groups:
        bm.free()
        raise RuntimeError(
            "LOD1 exact-position seam weld refused: duplicate vertices have inconsistent named skin weights "
            f"({mismatched_weight_groups} groups; max delta {maximum_weight_delta:.9g})")
    bmesh.ops.weld_verts(bm, targetmap=targetmap)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    uv_signature_after = mesh_face_corner_uv_signature(mesh)
    if uv_signature_before != uv_signature_after or len(mesh.polygons) != faces_before:
        raise RuntimeError("LOD1 exact-position weld changed per-face loop UVs or face count")
    components_after = mesh_connected_components(mesh)
    if components_after != 1:
        raise RuntimeError(f"LOD1 exact-position weld left disconnected topology: {components_after} components")
    return {
        "vertices_before": vertices_before,
        "vertices_after": len(mesh.vertices),
        "duplicate_position_groups": len(duplicate_positions),
        "merged_vertices": len(targetmap),
        "named_weight_mismatch_groups": mismatched_weight_groups,
        "maximum_named_weight_delta": maximum_weight_delta,
        "faces_before": faces_before,
        "faces_after": len(mesh.polygons),
        "connected_components_before": components_before,
        "connected_components_after": components_after,
        "per_face_corner_uv_signature_unchanged": uv_signature_before == uv_signature_after,
        "per_face_corner_uv_signature_sha256": uv_signature_after,
    }


def make_lod1(lod0, target_collection):
    lod1 = lod0.copy()
    lod1.data = lod0.data.copy()
    lod1.name = LOD1_NAME
    lod1.data.name = f"{LOD1_NAME}Mesh"
    target_collection.objects.link(lod1)
    lod1.matrix_world = lod0.matrix_world.copy()
    weld_metrics = weld_exact_position_vertices(lod1)
    decimate = lod1.modifiers.new("Runtime LOD1 reduction", "DECIMATE")
    decimate.ratio = LOD1_RATIO
    bpy.context.view_layer.objects.active = lod1
    lod1.select_set(True)
    while lod1.modifiers.find(decimate.name) > 0:
        bpy.ops.object.modifier_move_up(modifier=decimate.name)
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    lod1.select_set(False)
    if len(lod1.vertex_groups) != len(lod0.vertex_groups):
        raise RuntimeError("LOD1 decimation dropped skin vertex groups")
    return lod1, weld_metrics


def mesh_metrics(mesh_object):
    mesh = mesh_object.data
    mesh.calc_loop_triangles()
    groups = {group.index: group.name for group in mesh_object.vertex_groups}
    influence_counts = Counter()
    weight_sums = []
    finite_positions = all(math.isfinite(float(value)) for vertex in mesh.vertices for value in vertex.co)
    for vertex in mesh.vertices:
        assignments = [item.weight for item in vertex.groups if item.weight > 0.0]
        influence_counts[len(assignments)] += 1
        if assignments:
            weight_sums.append(sum(assignments))
    return {
        "object": mesh_object.name,
        "vertex_count": len(mesh.vertices),
        "edge_count": len(mesh.edges),
        "face_count": len(mesh.polygons),
        "triangle_count": len(mesh.loop_triangles),
        "all_positions_finite": finite_positions,
        "influence_count_histogram": {str(count): value for count, value in sorted(influence_counts.items())},
        "vertices_without_influences": influence_counts.get(0, 0),
        "maximum_influences": max(influence_counts, default=0),
        "weight_sum_min": min(weight_sums) if weight_sums else None,
        "weight_sum_max": max(weight_sums) if weight_sums else None,
        "vertex_group_count": len(groups),
    }


def glb_chunks(path):
    data = path.read_bytes()
    if len(data) < 20:
        raise RuntimeError("Candidate GLB is truncated")
    magic, version, total = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF" or version != 2 or total != len(data):
        raise RuntimeError("Candidate is not a complete glTF 2.0 binary")
    offset = 12
    document = None
    binary = b""
    while offset < total:
        length, chunk_type = struct.unpack_from("<II", data, offset)
        offset += 8
        chunk = data[offset:offset + length]
        offset += length
        if chunk_type == 0x4E4F534A:
            document = json.loads(chunk.rstrip(b"\x00 \t\r\n"))
        elif chunk_type == 0x004E4942:
            binary = chunk
    if document is None:
        raise RuntimeError("Candidate GLB has no JSON chunk")
    return document, binary


def glb_accessors_metrics(document, binary):
    type_width = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT2": 4, "MAT3": 9, "MAT4": 16}
    float_accessors = []
    non_finite_values = 0
    for index, accessor in enumerate(document.get("accessors", [])):
        if accessor.get("componentType") != 5126 or "bufferView" not in accessor:
            continue
        width = type_width[accessor["type"]]
        view = document["bufferViews"][accessor["bufferView"]]
        stride = view.get("byteStride", width * 4)
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        finite_count = 0
        for item in range(accessor["count"]):
            values = struct.unpack_from("<" + "f" * width, binary, start + item * stride)
            finite_count += sum(1 for value in values if math.isfinite(value))
        total_values = accessor["count"] * width
        non_finite_values += total_values - finite_count
        float_accessors.append({"index": index, "type": accessor["type"], "count": accessor["count"]})
    if non_finite_values:
        raise RuntimeError(f"Candidate GLB has {non_finite_values} non-finite float accessor values")
    return {"float_accessor_count": len(float_accessors), "non_finite_float_values": 0}


def verify_candidate_glb(path):
    document, binary = glb_chunks(path)
    nodes = document.get("nodes", [])
    names = {node.get("name") for node in nodes}
    required_nodes = {ROOT_NAME, RIG_NAME, LOD0_NAME, LOD1_NAME, BRANCH_NAME}
    if not required_nodes.issubset(names):
        raise RuntimeError(f"Candidate GLB misses nodes: {sorted(required_nodes - names)}")
    animation_names = [animation.get("name") for animation in document.get("animations", [])]
    if set(animation_names) != set(EXPECTED_CLIPS) or len(animation_names) != len(EXPECTED_CLIPS):
        raise RuntimeError(f"Candidate clip contract differs: {animation_names}")
    node_by_name = {node.get("name"): node for node in nodes}
    parent_by_index = {child: node.get("name") for node in nodes for child in node.get("children", [])}
    branch_index = nodes.index(node_by_name[BRANCH_NAME])
    branch_parent = parent_by_index.get(branch_index)
    if branch_parent != "mixamorig:LeftHand":
        raise RuntimeError(f"Candidate work branch parent is {branch_parent!r}, expected target left hand")
    root = node_by_name[ROOT_NAME]
    if root.get("translation", [0.0, 0.0, 0.0]) != [0.0, 0.0, 0.0]:
        raise RuntimeError(f"Candidate root is not at the feet origin: {root.get('translation')}")
    if root.get("scale", [1.0, 1.0, 1.0]) != [1.0, 1.0, 1.0]:
        raise RuntimeError(f"Candidate root scale is not identity: {root.get('scale')}")
    skin_joint_counts = [len(skin.get("joints", [])) for skin in document.get("skins", [])]
    if not skin_joint_counts or max(skin_joint_counts) != EXPECTED_TARGET_BONES:
        raise RuntimeError(f"Candidate skin does not retain 66 target bones: {skin_joint_counts}")
    accessor_metrics = glb_accessors_metrics(document, binary)
    return {
        "node_names": sorted(name for name in required_nodes if name in names),
        "animation_names": animation_names,
        "animation_channel_counts": {animation["name"]: len(animation.get("channels", []))
                                     for animation in document.get("animations", [])},
        "skin_joint_counts": skin_joint_counts,
        "branch_parent": branch_parent,
        "root_translation": root.get("translation", [0.0, 0.0, 0.0]),
        "root_scale": root.get("scale", [1.0, 1.0, 1.0]),
        "accessors": accessor_metrics,
        "triangles_by_mesh": {
            mesh.get("name"): sum(
                document["accessors"][primitive["indices"]]["count"] // 3
                for primitive in mesh.get("primitives", []) if "indices" in primitive)
            for mesh in document.get("meshes", [])
        },
    }


def add_review_rig(scene):
    world = bpy.data.worlds.new("Meshy v3 motion review world")
    world.use_nodes = True
    background = world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.105, 0.112, 0.12, 1.0)
    background.inputs["Strength"].default_value = 0.25
    scene.world = world
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1100
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.render.fps = 30
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    clay = bpy.data.materials.new("REVIEW ONLY | neutral gray motion clay")
    clay.use_nodes = True
    clay.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (0.36, 0.37, 0.38, 1.0)
    clay.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = 0.88
    scene.view_layers[0].material_override = clay

    camera_data = bpy.data.cameras.new("MotionReviewCamera")
    camera_data.type = "ORTHO"
    camera = bpy.data.objects.new("MotionReviewCamera", camera_data)
    scene.collection.objects.link(camera)
    camera.location = Vector((0.0, 0.0, 1.19)) + FULL_DIRECTION * 6.0
    camera.rotation_euler = (-FULL_DIRECTION).to_track_quat("-Z", "Y").to_euler()
    camera_data.ortho_scale = 2.95
    scene.camera = camera

    for name, location, energy, size in (
        ("MotionKey", (2.8, 4.0, 4.2), 520.0, 3.3),
        ("MotionFill", (-3.4, 2.0, 2.6), 240.0, 3.7),
        ("MotionRim", (0.0, -3.5, 3.1), 300.0, 2.8),
    ):
        light_data = bpy.data.lights.new(name, "AREA")
        light_data.energy = energy
        light_data.shape = "DISK"
        light_data.size = size
        light = bpy.data.objects.new(name, light_data)
        scene.collection.objects.link(light)
        light.location = location
        light.rotation_euler = (Vector((0.0, 0.0, 1.1)) - light.location).to_track_quat("-Z", "Y").to_euler()

    scene.render.image_settings.color_mode = "RGBA"
    return camera


def select_action_on_imported_rig(armature, action):
    animation_data = armature.animation_data_create()
    animation_data.use_nla = False
    for track in animation_data.nla_tracks:
        track.mute = True
    animation_data.action = action
    slots = getattr(action, "slots", None)
    if hasattr(animation_data, "action_slot") and slots and len(slots) == 1:
        animation_data.action_slot = slots[0]


def evaluated_mesh_record(mesh_object, armature, branch, frame, mapped_target_bones):
    scene = bpy.context.scene
    scene.frame_set(frame)
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = mesh_object.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    try:
        points = [evaluated.matrix_world @ vertex.co for vertex in mesh.vertices]
        if not points:
            raise RuntimeError(f"Evaluated {mesh_object.name} has no vertices")
        minimum = Vector(min(point[axis] for point in points) for axis in range(3))
        maximum = Vector(max(point[axis] for point in points) for axis in range(3))
        mesh.calc_loop_triangles()
        evaluated_vertex_count = len(mesh.vertices)
        evaluated_triangle_count = len(mesh.loop_triangles)
        finite = all(math.isfinite(float(component)) for point in points for component in point)
        degenerate = 0
        min_area = None
        for triangle in mesh.loop_triangles:
            a, b, c = (points[index] for index in triangle.vertices)
            area = 0.5 * (b - a).cross(c - a).length
            min_area = area if min_area is None else min(min_area, area)
            if area <= 1e-12:
                degenerate += 1
        pose = armature.pose.bones
        world_point = lambda bone_name: armature.matrix_world @ pose[bone_name].head
        left_hand = world_point("mixamorig:LeftHand")
        right_hand = world_point("mixamorig:RightHand")
        pelvis = world_point("mixamorig:Hips")
        left_toe = world_point("mixamorig:LeftToe_End")
        right_toe = world_point("mixamorig:RightToe_End")
        left_foot = world_point("mixamorig:LeftFoot")
        right_foot = world_point("mixamorig:RightFoot")
        mapped_poses = [pose[name] for name in mapped_target_bones]
        mapped_nonhips = [bone for bone in mapped_poses if bone.name != "mixamorig:Hips"]
        finite_pose = all(
            math.isfinite(float(component))
            for bone in armature.pose.bones
            for row in bone.matrix
            for component in row
        )
        max_nonhips_location = max((bone.location.length for bone in mapped_nonhips), default=0.0)
        max_mapped_scale_error = max(
            (abs(float(component) - 1.0) for bone in mapped_poses for component in bone.scale),
            default=0.0,
        )
        selected_bone_segments = {}
        for bone_name in ("mixamorig:RightHandIndex2", "mixamorig:RightForeArm", "mixamorig:Hips"):
            pose_bone = pose[bone_name]
            rest_bone = armature.data.bones[bone_name]
            rest_vector = rest_bone.tail_local - rest_bone.head_local
            rest_world_length = (armature.matrix_world.to_3x3() @ rest_vector).length
            head_world = armature.matrix_world @ pose_bone.head
            tail_world = armature.matrix_world @ pose_bone.tail
            selected_bone_segments[bone_name] = {
                "rest_length_m": rest_world_length,
                "evaluated_length_m": (tail_world - head_world).length,
                "local_location": vec3(pose_bone.location),
                "local_scale": vec3(pose_bone.scale),
            }
        record = {
            "frame": frame,
            "evaluated_vertices": evaluated_vertex_count,
            "evaluated_triangles": evaluated_triangle_count,
            "all_positions_finite": finite,
            "all_pose_matrices_finite": finite_pose,
            "mapped_bone_local_transform_health": {
                "mapped_bones": len(mapped_poses),
                "max_nonhips_local_translation_m": max_nonhips_location,
                "max_mapped_scale_error_from_one": max_mapped_scale_error,
                "selected_bone_segments": selected_bone_segments,
            },
            "world_bounds_min": vec3(minimum),
            "world_bounds_max": vec3(maximum),
            "world_dimensions": vec3(maximum - minimum),
            "minimum_triangle_area_m2": min_area,
            "degenerate_triangles_area_le_1e_minus_12_m2": degenerate,
            "left_hand_world": vec3(left_hand),
            "right_hand_world": vec3(right_hand),
            "pelvis_world": vec3(pelvis),
            "left_hand_to_pelvis_m": (left_hand - pelvis).length,
            "right_hand_to_pelvis_m": (right_hand - pelvis).length,
            "left_toe_world": vec3(left_toe),
            "right_toe_world": vec3(right_toe),
            "left_foot_world": vec3(left_foot),
            "right_foot_world": vec3(right_foot),
            "mesh_ground_clearance_m": float(minimum.z),
        }
    finally:
        evaluated.to_mesh_clear()
    grip_metrics = {
        side: find_branch_hand_contact(mesh_object, branch, group_name)
        for side, group_name in WORK_CONTACT_GROUPS.items()
    }
    record["branch_world_matrix"] = json_safe(branch.matrix_world)
    record["measured_hand_branch_contact"] = {
        side: {
            "vertex_group": WORK_CONTACT_GROUPS[side],
            "distance_m": contact["distance_m"],
            "branch_point_world": vec3(contact["branch_point"]),
            "hand_surface_point_world": vec3(contact["hand_point"]),
        }
        for side, contact in grip_metrics.items()
    }
    return record


def render_imported_candidate(path, mapped_target_bones):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    import_glb(path)
    scene = bpy.context.scene
    armature = next((obj for obj in scene.objects if obj.type == "ARMATURE" and len(obj.data.bones) == EXPECTED_TARGET_BONES), None)
    if armature is None:
        raise RuntimeError("Re-imported candidate does not contain its 66-bone skin armature")
    body = next((obj for obj in scene.objects if obj.type == "MESH" and obj.name == LOD0_NAME), None)
    if body is None:
        raise RuntimeError("Re-imported candidate is missing ShuraleBody_LOD0")
    lod1 = next((obj for obj in scene.objects if obj.type == "MESH" and obj.name == LOD1_NAME), None)
    branch = next((obj for obj in scene.objects if obj.type == "MESH" and obj.name == BRANCH_NAME), None)
    if lod1 is None or branch is None:
        raise RuntimeError("Re-imported candidate is missing its second LOD or work branch")
    lod1.hide_render = True
    camera = add_review_rig(scene)
    animations = {action.name: action for action in bpy.data.actions}
    missing = sorted(set(EXPECTED_CLIPS) - set(animations))
    if missing:
        raise RuntimeError(f"Re-imported candidate is missing action names: {missing}")

    review_frames = {
        "work": 15,
        "noticed": 18,
        "gesture": 15,
        "step": 17,
        "idle": 17,
    }
    frame_metrics = {}
    render_records = {}
    for clip, frame in review_frames.items():
        action = animations[clip]
        select_action_on_imported_rig(armature, action)
        frame = max(int(round(action.frame_range[0])), min(frame, int(round(action.frame_range[1]))))
        frame_metrics[clip] = evaluated_mesh_record(body, armature, branch, frame, mapped_target_bones)
        scene.render.filepath = str(VIEW_DIR / f"{clip}-full.png")
        bpy.ops.render.render(write_still=True)
        render_records[f"{clip}-full.png"] = {
            "path": (VIEW_DIR / f"{clip}-full.png").relative_to(SCRIPT_DIR).as_posix(),
            "sha256": file_sha256(VIEW_DIR / f"{clip}-full.png"),
            "clip": clip,
            "frame": frame,
            "evaluated_mesh": frame_metrics[clip],
        }

    work_action = animations["work"]
    select_action_on_imported_rig(armature, work_action)
    work_frame = 15
    work_grip_frames = {}
    for frame in WORK_STROKE_FRAMES:
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        work_grip_frames[str(frame)] = evaluated_mesh_record(
            body, armature, branch, frame, mapped_target_bones)
    scene.frame_set(work_frame)
    bpy.context.view_layer.update()
    hand_target = (armature.matrix_world @ armature.pose.bones["mixamorig:LeftHand"].head
                   + armature.matrix_world @ armature.pose.bones["mixamorig:RightHand"].head) * 0.5
    camera.data.ortho_scale = 1.55
    camera.location = hand_target + HAND_DIRECTION * 3.4
    camera.rotation_euler = (hand_target - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.resolution_x = 1100
    scene.render.resolution_y = 1000
    scene.render.filepath = str(VIEW_DIR / "work-hands.png")
    bpy.ops.render.render(write_still=True)
    render_records["work-hands.png"] = {
        "path": (VIEW_DIR / "work-hands.png").relative_to(SCRIPT_DIR).as_posix(),
        "sha256": file_sha256(VIEW_DIR / "work-hands.png"),
        "clip": "work",
        "frame": work_frame,
        "target": "both hands, pelvis, and attached work branch",
    }
    return {
        "frame_metrics": frame_metrics,
        "work_stroke_frame_metrics": work_grip_frames,
        "rendered_views": render_records,
        "rendered_actor": {
            "armature": armature.name,
            "bone_count": len(armature.data.bones),
            "mesh_objects": sorted(obj.name for obj in scene.objects if obj.type == "MESH"),
            "branch_parent_type": branch.parent_type,
            "branch_parent_bone": branch.parent_bone,
        },
    }


def main():
    VIEW_DIR.mkdir(parents=True, exist_ok=True)
    ensure_source_pins()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    import_glb(MESHY_GLB)
    target_armature = bpy.data.objects.get(TARGET_ARMATURE_NAME)
    target_mesh = bpy.data.objects.get(TARGET_MESH_NAME)
    if target_armature is None or target_armature.type != "ARMATURE" or target_mesh is None or target_mesh.type != "MESH":
        raise RuntimeError("Pinned Meshy GLB import does not match target_character/low_poly_unwrapped structure")
    if len(target_armature.data.bones) != EXPECTED_TARGET_BONES:
        raise RuntimeError(f"Pinned Meshy armature has {len(target_armature.data.bones)} bones, expected 66")
    if target_mesh.parent != target_armature:
        raise RuntimeError("Pinned Meshy skinned mesh is no longer parented to its armature")

    target_actions = {action.name: action for action in bpy.data.actions}
    scene = bpy.context.scene
    import_glb(CANONICAL_GLB)
    source_armature = bpy.data.objects.get(SOURCE_ARMATURE_NAME)
    source_branch = bpy.data.objects.get(SOURCE_BRANCH_NAME)
    source_root = bpy.data.objects.get(ROOT_NAME)
    if source_armature is None or source_armature.type != "ARMATURE" or len(source_armature.data.bones) != EXPECTED_SOURCE_BONES:
        raise RuntimeError("Pinned canonical source does not contain its 53-bone ShuraleRig")
    if source_branch is None or source_root is None:
        raise RuntimeError("Pinned canonical source is missing its root or left-hand work branch")
    source_root.name = "RETARGET_SOURCE_ROOT"
    source_armature.name = "RETARGET_SOURCE_RIG"
    for source_name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", SOURCE_BRANCH_NAME):
        source_object = bpy.data.objects.get(source_name)
        if source_object is not None:
            source_object.name = f"RETARGET_SOURCE_{source_name}"
    source_actions = {}
    for clip in EXPECTED_CLIPS:
        action = bpy.data.actions.get(clip)
        if action is None:
            raise RuntimeError(f"Pinned canonical source is missing action {clip}")
        action.name = f"RETARGET_SOURCE_{clip}"
        source_actions[clip] = action

    target_collection = target_mesh.users_collection[0]
    raw_target_mesh_metrics = mesh_metrics(target_mesh)
    weight_prune_metrics = prune_mesh_weights(target_mesh, set(target_armature.data.bones.keys()))
    target_mesh_metrics = mesh_metrics(target_mesh)
    target_armature.name = RIG_NAME
    target_armature.data.name = "Meshy v3 SmartRig 66-bone skin"
    target_mesh.name = LOD0_NAME
    target_mesh.data.name = f"{LOD0_NAME}Mesh"
    target_root = bpy.data.objects.new(ROOT_NAME, None)
    target_root.empty_display_type = "PLAIN_AXES"
    target_collection.objects.link(target_root)
    target_armature.parent = target_root
    target_armature.matrix_parent_inverse = Matrix.Identity(4)
    target_armature.location = Vector((0.0, 0.0, 0.0))
    target_armature.rotation_mode = "XYZ"
    target_armature.rotation_euler = (0.0, 0.0, math.pi)
    target_armature.scale = Vector((1.0, 1.0, 1.0))
    target_root.location = Vector((0.0, 0.0, 0.0))
    target_root.rotation_euler = (0.0, 0.0, 0.0)
    target_root.scale = Vector((1.0, 1.0, 1.0))
    bpy.context.view_layer.update()

    source_rotation = source_armature.matrix_world.to_quaternion()
    target_rotation = target_armature.matrix_world.to_quaternion()
    source_to_target_rotation = target_rotation @ source_rotation.inverted()
    source_to_target_alignment = source_to_target_rotation.to_matrix().to_4x4()

    target_animation = target_armature.animation_data_create()
    target_animation.use_nla = False
    target_animation.action = None
    for track in list(target_animation.nla_tracks):
        target_animation.nla_tracks.remove(track)
    for action in target_actions.values():
        if action.users == 0:
            bpy.data.actions.remove(action)
    for pose_bone in target_armature.pose.bones:
        pose_bone.rotation_mode = "QUATERNION"
        pose_bone.matrix_basis = Matrix.Identity(4)
    clear_pose(source_armature)
    bpy.context.view_layer.update()

    mapping = action_bone_mapping(source_armature, target_armature)
    target_depths = mapped_bones_by_target_depth(mapping, target_armature)
    basis_alignments = {
        (source_name, target_name): bone_basis_alignment(
            source_armature, target_armature, source_name, target_name, source_to_target_alignment)
        for source_name, target_name in mapping.items()
    }
    source_work_reference, source_work_reference_frame = capture_source_action_basis(
        scene, source_armature, source_actions["work"], mapping)
    source_to_target_distance_scale = (
        armature_uniform_scale(source_armature) / armature_uniform_scale(target_armature))
    lod1, lod1_position_weld_metrics = make_lod1(target_mesh, target_collection)
    lod1_weight_prune_metrics = prune_mesh_weights(lod1, set(target_armature.data.bones.keys()))
    branch, target_work_basis, work_pose_samples, work_pose_authoring = author_work_hold(
        scene, source_armature, source_branch, target_armature, target_mesh,
        target_root, target_collection, mapping, source_work_reference,
        basis_alignments, source_to_target_distance_scale,
        source_to_target_alignment)
    branch_relative = (
        target_armature.matrix_world
        @ target_armature.pose.bones["mixamorig:LeftHand"].matrix
    ).inverted() @ branch.matrix_world

    retargeted_actions = {}
    retarget_metrics = {}
    for clip in EXPECTED_CLIPS:
        action, metrics = retarget_action(
            scene, source_armature, target_armature, source_actions[clip], clip, mapping,
            target_depths, source_to_target_alignment, source_work_reference,
            target_work_basis, work_pose_samples)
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
            bpy.data.objects.remove(obj, do_unlink=True)
    for action in list(bpy.data.actions):
        if action not in retargeted_actions.values():
            bpy.data.actions.remove(action)

    source_root_transform = {
        "root_translation": vec3(target_root.location),
        "rig_scale": vec3(target_armature.scale),
        "rig_yaw_degrees": round(math.degrees(target_armature.rotation_euler.z), 5),
    }
    lod0_metrics = mesh_metrics(target_mesh)
    lod1_metrics = mesh_metrics(lod1)
    target_animation.action = retargeted_actions["work"]
    scene.frame_set(int(round(retargeted_actions["work"].frame_range[0])))
    bpy.context.view_layer.update()

    selection = [target_root, target_armature, target_mesh, lod1, branch]
    bpy.ops.object.select_all(action="DESELECT")
    for obj in selection:
        obj.hide_select = False
        obj.select_set(True)
        obj.hide_render = False
        obj.hide_viewport = False
    bpy.context.view_layer.objects.active = target_root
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
    exporter_warning_records = [{
        "category": warning.category.__name__,
        "message": str(warning.message),
        "file": warning.filename,
        "line": warning.lineno,
        "source_line": warning.line,
    } for warning in exporter_warnings]

    scene.frame_set(15)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT_BLEND), compress=True)
    glb_metrics = verify_candidate_glb(OUTPUT_GLB)
    unmapped_target_bones = sorted(set(target_armature.data.bones.keys()) - set(mapping.values()))
    render_metrics = render_imported_candidate(OUTPUT_GLB, set(mapping.values()))

    manifest = {
        "schema": "urman.shurale-meshy-motion-candidate.v1",
        "status": "source-only animation retarget candidate for motion review; not canonical, not finished art",
        "created_at_utc": datetime.now(timezone.utc).isoformat(),
        "authoring_environment": {
            "blender_version": bpy.app.version_string,
            "script": "retarget_meshy_v3_motion.py",
            "method": "The existing v4 measured-contact path aligns the source work branch to the evaluated Meshy left-index skin, solves the right forearm IK target from actual thumb-surface gaps, and bakes the two-arm hold into Meshy-local pose bases. The branch is parented to mixamorig:LeftHand with matrix_world preserved. Work samples add a restrained right-hand stroke along the measured line between both contact points. The seven frozen clips apply hierarchical local-rotation deltas from the sampled source work reference onto this target hold, retaining Meshy rest offsets and unit scales; only explicit Hips translation deltas transfer. Source Root remains excluded.",
            "source_to_target_rotation_degrees": round(source_to_target_rotation.angle * 180.0 / math.pi, 5),
        },
        "inputs": {
            "meshy_rigged_glb": {
                "path": MESHY_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(MESHY_GLB),
                "bytes": MESHY_GLB.stat().st_size,
                "read_only": True,
                "source_skin": {"armature": TARGET_ARMATURE_NAME, "bones": EXPECTED_TARGET_BONES,
                                "mesh": TARGET_MESH_NAME,
                                "raw_source_metrics": raw_target_mesh_metrics,
                                "weight_pruning": weight_prune_metrics,
                                **target_mesh_metrics},
            },
            "canonical_motion_glb": {
                "path": CANONICAL_GLB.relative_to(PROJECT_ROOT).as_posix(),
                "sha256": file_sha256(CANONICAL_GLB),
                "bytes": CANONICAL_GLB.stat().st_size,
                "read_only": True,
                "current_rig": {"armature": SOURCE_ARMATURE_NAME, "bones": EXPECTED_SOURCE_BONES},
                "clips": list(EXPECTED_CLIPS),
            },
        },
        "retarget": {
            "mapped_source_bones": len(mapping),
            "unmapped_source_bones": ["Root"],
            "unmapped_target_bones": unmapped_target_bones,
            "bone_map_source_to_target": mapping,
            "local_transform_policy": {
                "rotation": "Hierarchical local rotations mapped through per-bone source/target rest-frame axes.",
                "translation": "The work hold retains evaluated two-bone IK bake translations; other clip deltas keep those target work-basis translations and transfer only source Hips translation deltas.",
                "scale": "Meshy rest scales remain unit for mapped bone channels.",
                "joint_rest_offsets": "Preserved from the original Meshy rig.",
            },
            "coordinate_alignment": source_root_transform,
            "work_pose_authoring": {
                "source_work_reference_frame": source_work_reference_frame,
                "measured_contact_solve": work_pose_authoring,
                "stroke_frames": list(WORK_STROKE_FRAMES),
                "right_hand_stroke_offsets_m_along_measured_contact_axis": list(WORK_STROKE_OFFSETS_M),
                "left_hand_role": "fixed branch support; branch follows evaluated LeftHand matrix",
                "right_hand_role": "opposed thumb/index support with a small stroke along the branch contact axis",
                "transition_basis": "noticed, gesture, speak, yield, step, and idle start from the same authored work-hold basis, then receive their matching source clip local-rotation/explicit-Hips deltas; distinct action names remain available to the existing runtime transition path.",
            },
            "work_branch_attachment": {
                "copied_geometry_from": SOURCE_BRANCH_NAME,
                "source_parent_bone": "hand_l",
                "target_parent_bone": "mixamorig:LeftHand",
                "target_relative_transform": json_safe(branch_relative),
            },
            "clips": retarget_metrics,
            "root_motion": "No actor-root transform animation; source Root is excluded. Target ShuraleRoot remains identity and target rig has unit scale.",
        },
        "candidate": {
            "glb": {"path": OUTPUT_GLB.relative_to(PROJECT_ROOT).as_posix(),
                    "sha256": file_sha256(OUTPUT_GLB), "bytes": OUTPUT_GLB.stat().st_size,
                    "verification": glb_metrics},
            "blend": {"path": OUTPUT_BLEND.relative_to(PROJECT_ROOT).as_posix(),
                      "sha256": file_sha256(OUTPUT_BLEND), "bytes": OUTPUT_BLEND.stat().st_size},
            "mesh_lods": {"LOD0": lod0_metrics, "LOD1": lod1_metrics,
                           "LOD1_decimate_ratio": LOD1_RATIO,
                           "LOD1_exact_position_weld": lod1_position_weld_metrics,
                           "LOD1_weight_pruning": lod1_weight_prune_metrics},
            "exporter_runtime_warnings": exporter_warning_records,
            "rendered_candidate_review": render_metrics,
            "limitations": [
                "The output is a source candidate only; it has not been installed into the game or reviewed in the native runtime.",
                "The Meshy model's face, surface, proportions, material fit, and overall horror art remain unaccepted.",
                "The target skeleton retains all 66 Meshy bones; 52 canonical bones are explicitly mapped, while its 14 extra helper/end-segment bones remain on their own rest transforms.",
                "Both hand-surface contacts are measured against the imported Meshy LOD0 skin and branch mesh; root visual review is still required for grip readability, stroke, and clip transitions.",
            ],
        },
    }
    OUTPUT_MANIFEST.write_text(json.dumps(json_safe(manifest), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "candidate": str(OUTPUT_GLB),
        "blend": str(OUTPUT_BLEND),
        "manifest": str(OUTPUT_MANIFEST),
        "bone_map_count": len(mapping),
        "clips": list(EXPECTED_CLIPS),
        "glb_sha256": file_sha256(OUTPUT_GLB),
        "rendered_views": render_metrics["rendered_views"],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
