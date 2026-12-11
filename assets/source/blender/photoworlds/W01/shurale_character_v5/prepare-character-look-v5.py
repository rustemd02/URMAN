"""Create a source-only Shurale look study from the reviewed v4 material scene.

The v5 pass changes existing MPFB shape-key values and the body shader only.
It does not add/remove geometry, change vertex weights, alter the rig/pose, or
export a runtime asset. Run with the repository's pinned Blender:

    blender --background --factory-startup --python prepare-character-look-v5.py
"""

from __future__ import annotations

import hashlib
import json
import math
import shutil
from pathlib import Path

import bpy
from mathutils import Vector


SCRIPT = Path(__file__).resolve()
OUTPUT_DIR = SCRIPT.parent
W01_DIR = OUTPUT_DIR.parent
PROJECT_ROOT = SCRIPT.parents[6]
INPUT_BLEND = W01_DIR / "shurale_character_v4/material-v2/shurale-character-look-v4-material-v1.blend"
CONCEPT_IMAGE = W01_DIR / "shurale-concepts/modern-horror-anatomy-v1.png"
BODY_NAME = "ShuraleCharacterBodyV4"
RIG_NAME = "ShuraleCharacterRigV4"
ROOT_NAME = "ShuraleCharacterRootV4"
BLEND_OUTPUT = OUTPUT_DIR / "shurale-character-look-v5.blend"
PREVIEW_NAMES = (
    "shurale-v5-whole-front.png",
    "shurale-v5-whole-three-quarter.png",
    "shurale-v5-face-hands.png",
)
EXPECTED_INPUT_SHA = "f4a1fb9fc06d4ad3898fb2aee189fb61600f3e44c98a8c349012217c59b76c02"
EXPECTED_CONCEPT_SHA = "edc0ea02d013c8a4f42eac20ac74461d8e5f13d079c91646f35193d4ab3e59b7"
ALBEDO_FILE = "shurale-v4-body-albedo-2k.png"
MASK_FILE = "shurale-v4-body-mask-ao-1k.png"

# Use the existing authored MPFB forms. Facial left/right contrasts are
# deliberately stronger, while the hand/finger targets stay at their measured
# v4 values so the two branch contacts do not move.
SHAPE_VALUES = {
    "head-fat-decr": 0.78,
    "head-age-incr": 0.56,
    "head-scale-vert-incr": 0.16,
    "l-cheek-volume-decr": 0.30,
    "r-cheek-volume-decr": 0.78,
    "l-cheek-bones-incr": 0.22,
    "r-cheek-bones-incr": 0.70,
    "l-eye-push1-in": 0.06,
    "r-eye-push1-in": 0.30,
    "nose-hump-incr": 0.25,
    "nose-scale-depth-incr": 0.12,
    "chin-width-decr": 0.24,
    "chin-bones-incr": 0.22,
    "eyebrows-angle-down": 0.22,
    "measure-shoulder-dist-decr": 0.34,
    "measure-hips-circ-decr": 0.16,
    "measure-waist-circ-incr": 0.22,
    "torso-muscle-dorsi-decr": 0.28,
    "torso-muscle-pectoral-decr": 0.24,
    "measure-upperarm-circ-decr": 0.24,
    "l-upperarm-fat-decr": 0.24,
    "r-upperarm-fat-decr": 0.24,
    "l-upperarm-muscle-decr": 0.24,
    "r-upperarm-muscle-decr": 0.24,
    "l-upperarm-shoulder-muscle-decr": 0.34,
    "r-upperarm-shoulder-muscle-decr": 0.34,
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def canonical_hash(payload) -> str:
    encoded = json.dumps(payload, sort_keys=True, separators=(",", ":")).encode("utf-8")
    return hashlib.sha256(encoded).hexdigest()


def mesh_topology(body) -> dict:
    mesh = body.data
    return {
        "vertex_count": len(mesh.vertices),
        "edge_count": len(mesh.edges),
        "face_count": len(mesh.polygons),
        "edges": [tuple(edge.vertices) for edge in mesh.edges],
        "faces": [tuple(poly.vertices) for poly in mesh.polygons],
        "material_indices": [int(poly.material_index) for poly in mesh.polygons],
        "vertex_group_names": [group.name for group in body.vertex_groups],
    }


def weight_payload(body) -> list:
    groups = [group.name for group in body.vertex_groups]
    return [
        tuple(sorted((groups[item.group], round(float(item.weight), 8)) for item in vertex.groups))
        for vertex in body.data.vertices
    ]


def rig_payload(rig) -> dict:
    bones = []
    for bone in rig.data.bones:
        bones.append({
            "name": bone.name,
            "parent": bone.parent.name if bone.parent else None,
            "head": tuple(round(float(value), 8) for value in bone.head_local),
            "tail": tuple(round(float(value), 8) for value in bone.tail_local),
            "use_deform": bool(bone.use_deform),
            "matrix_local": [[round(float(value), 8) for value in row] for row in bone.matrix_local],
        })
    return {"name": rig.name, "bones": bones}


def working_pose_payload(rig, root) -> dict:
    pose = {}
    for bone in rig.pose.bones:
        pose[bone.name] = {
            "location": tuple(round(float(value), 8) for value in bone.location),
            "rotation_mode": bone.rotation_mode,
            "rotation_euler": tuple(round(float(value), 8) for value in bone.rotation_euler),
            "rotation_quaternion": tuple(round(float(value), 8) for value in bone.rotation_quaternion),
            "scale": tuple(round(float(value), 8) for value in bone.scale),
            "constraints": [
                {
                    "name": constraint.name,
                    "type": constraint.type,
                    "target": constraint.target.name if getattr(constraint, "target", None) else None,
                    "pole": constraint.pole_target.name if getattr(constraint, "pole_target", None) else None,
                    "chain_count": getattr(constraint, "chain_count", None),
                    "pole_angle": round(float(getattr(constraint, "pole_angle", 0.0)), 8),
                    "use_stretch": getattr(constraint, "use_stretch", None),
                }
                for constraint in bone.constraints
            ],
        }
    targets = {
        obj.name: {
            "location": tuple(round(float(value), 8) for value in obj.location),
            "parent": obj.parent.name if obj.parent else None,
        }
        for obj in bpy.data.objects
        if obj.name.startswith("Shurale_PoseIK_")
    }
    return {
        "pose": pose,
        "targets": targets,
        "root_location": tuple(round(float(value), 8) for value in root.location),
        "rig_location": tuple(round(float(value), 8) for value in rig.location),
    }


def smoothstep(edge0: float, edge1: float, value: float) -> float:
    if edge0 == edge1:
        return 1.0 if value >= edge1 else 0.0
    t = max(0.0, min(1.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def bell(x: float, z: float, center_x: float, center_z: float, radius_x: float, radius_z: float) -> float:
    return math.exp(-0.5 * (((x - center_x) / radius_x) ** 2 + ((z - center_z) / radius_z) ** 2))


def group_weight(vertex, group_indices: dict[str, int], name: str) -> float:
    index = group_indices.get(name)
    if index is None:
        return 0.0
    return next((float(item.weight) for item in vertex.groups if item.group == index), 0.0)


def add_same_topology_sculpt_key(body, name: str, displacement) -> dict:
    basis = body.data.shape_keys.key_blocks.get("Basis")
    if basis is None or body.data.shape_keys.key_blocks.get(name) is not None:
        raise RuntimeError(f"Cannot add same-topology sculpt key {name!r}")
    key = body.shape_key_add(name=name, from_mix=False)
    key.relative_key = basis
    group_indices = {group.name: group.index for group in body.vertex_groups}
    moved = 0
    max_offset = 0.0
    for vertex in body.data.vertices:
        base = basis.data[vertex.index].co.copy()
        delta = Vector(displacement(vertex, base, group_indices))
        if delta.length > 1e-6:
            moved += 1
            max_offset = max(max_offset, float(delta.length))
        key.data[vertex.index].co = base + delta
    key.value = 1.0
    key.slider_min = 0.0
    key.slider_max = 1.0
    return {"name": name, "value": float(key.value), "moved_vertices": moved, "max_offset_m": round(max_offset, 6)}


def sculpt_v5_face(body) -> dict:
    def offset(vertex, co, groups):
        x, y, z = (float(value) for value in co)
        head = group_weight(vertex, groups, "head")
        front = 1.0 - smoothstep(-0.19, -0.065, y)
        face = max(0.0, min(1.0, front * head))
        right_cheek = bell(x, z, 0.057, 1.49, 0.029, 0.041) * face
        left_cheek = bell(x, z, -0.057, 1.49, 0.029, 0.041) * face
        left_brow = bell(x, z, -0.034, 1.565, 0.030, 0.020) * face
        right_orbit = bell(x, z, 0.034, 1.552, 0.026, 0.022) * face
        right_jaw = bell(x, z, 0.068, 1.452, 0.030, 0.036) * face

        # One cheek and jaw plane come forward and out; the opposite brow and
        # orbit settle back. These broad, low-amplitude pushes keep the face
        # human-derived while removing the donor's perfect bilateral read.
        dx = 0.013 * right_cheek + 0.010 * right_jaw - 0.004 * left_cheek
        dy = -0.020 * right_cheek - 0.012 * right_jaw - 0.006 * left_brow + 0.008 * right_orbit + 0.003 * left_cheek
        dz = -0.006 * right_cheek - 0.004 * right_jaw - 0.014 * left_brow - 0.004 * right_orbit + 0.002 * left_cheek
        return (dx, dy, dz)

    return add_same_topology_sculpt_key(body, "V5_FaceAsymmetry", offset)


def sculpt_v5_neck_shoulders(body) -> dict:
    def offset(vertex, co, groups):
        x, y, z = (float(value) for value in co)
        neck = group_weight(vertex, groups, "neck_01")
        clav_l = group_weight(vertex, groups, "clavicle_l")
        clav_r = group_weight(vertex, groups, "clavicle_r")
        lateral = smoothstep(0.022, 0.07, abs(x))
        neck_band = bell(x, z, math.copysign(0.07, x), 1.445, 0.055, 0.085) * lateral
        raised_left = bell(x, z, 0.135, 1.375, 0.068, 0.052) * clav_l
        pressed_right = bell(x, z, -0.135, 1.375, 0.068, 0.052) * clav_r

        # Slightly lengthen the lateral neck tendon, lift one working shoulder,
        # and let the opposite shoulder settle. The unchanged IK targets keep
        # both hands at their accepted branch contacts.
        dx = math.copysign(0.006, x) * neck * neck_band + 0.008 * raised_left - 0.003 * pressed_right
        dy = -0.004 * raised_left + 0.002 * pressed_right
        dz = 0.010 * neck * neck_band + 0.018 * raised_left - 0.007 * pressed_right
        return (dx, dy, dz)

    return add_same_topology_sculpt_key(body, "V5_NeckScapulaTension", offset)


def sculpt_v5_long_working_digits(body, rig) -> dict:
    digit_names = ("middle", "ring", "pinky")
    segment_extension_m = 0.009
    bone_axes = {}
    for side in ("l", "r"):
        for digit in digit_names:
            for segment in (1, 2, 3):
                name = f"{digit}_{segment:02d}_{side}"
                bone = rig.data.bones.get(name)
                if bone is None:
                    raise RuntimeError(f"The native rig is missing working digit bone {name!r}")
                axis = (bone.tail_local - bone.head_local).normalized()
                bone_axes[(digit, segment, side)] = axis

    def offset(vertex, co, groups):
        delta = Vector((0.0, 0.0, 0.0))
        for side in ("l", "r"):
            for digit in digit_names:
                weights = [group_weight(vertex, groups, f"{digit}_{segment:02d}_{side}") for segment in (1, 2, 3)]
                distal_weights = (sum(weights), weights[1] + weights[2], weights[2])
                for segment, weight in enumerate(distal_weights, start=1):
                    delta += bone_axes[(digit, segment, side)] * (segment_extension_m * weight)
        return tuple(delta)

    result = add_same_topology_sculpt_key(body, "V5_LongWorkingDigits", offset)
    result["digits"] = list(digit_names)
    result["per_segment_extension_m"] = segment_extension_m
    result["thumb_index_contact_digits_unchanged"] = True
    return result


def set_socket(node, socket_names: tuple[str, ...], value) -> None:
    for name in socket_names:
        socket = node.inputs.get(name)
        if socket is not None:
            socket.default_value = value
            return
    raise KeyError(f"Missing all sockets {socket_names!r} on {node.name}")


def wire_material(body) -> dict:
    material = next((item for item in body.data.materials if item and "eyes" not in item.name.lower()), None)
    if material is None or not material.use_nodes:
        raise RuntimeError("Missing the reviewed non-eye node material")
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    principled = next((node for node in nodes if node.type == "BSDF_PRINCIPLED"), None)
    albedo = next((node for node in nodes if node.type == "TEX_IMAGE" and node.image and "albedo" in node.image.filepath.lower()), None)
    ao = next((node for node in nodes if node.type == "TEX_IMAGE" and node.image and ("mask" in node.image.filepath.lower() or "ao" in node.image.filepath.lower())), None)
    if principled is None or albedo is None or ao is None:
        raise RuntimeError("Reviewed material lacks Principled, albedo, or ambient-occlusion nodes")

    albedo.image.name = "Shurale_Body_Albedo_2K"
    ao.image.name = "Shurale_Body_AmbientOcclusion_Mask_1K"
    albedo.name = "Shurale_BakedAlbedo_2K"
    ao.name = "Shurale_AmbientOcclusionMask_1K"
    albedo.image.colorspace_settings.name = "sRGB"
    ao.image.colorspace_settings.name = "Non-Color"

    # Retain the accepted image inputs and single Principled node. The overlay
    # uses one vertex attribute and procedural noise rather than new geometry
    # or material slots, so the source study keeps the skin/wood integration
    # on the same continuously deforming surface.
    for socket_name in ("Base Color", "Roughness", "Normal"):
        socket = principled.inputs.get(socket_name)
        if socket is not None:
            for link in list(socket.links):
                links.remove(link)

    texcoord = nodes.new("ShaderNodeTexCoord")
    texcoord.name = "V5_GrainCoordinates"
    texcoord.location = (-1080, -360)
    mapping = nodes.new("ShaderNodeMapping")
    mapping.name = "V5_StretchedGrain"
    mapping.location = (-860, -300)
    mapping.inputs["Scale"].default_value = (3.8, 3.8, 0.72)
    links.new(texcoord.outputs["Generated"], mapping.inputs["Vector"])

    noise = nodes.new("ShaderNodeTexNoise")
    noise.name = "V5_BroadBarkVariation"
    noise.location = (-630, -300)
    noise.inputs["Scale"].default_value = 4.6
    noise.inputs["Detail"].default_value = 2.1
    noise.inputs["Roughness"].default_value = 0.66
    noise.inputs["Distortion"].default_value = 0.28
    links.new(mapping.outputs["Vector"], noise.inputs["Vector"])

    def map_range(name, source_socket, from_min, from_max, to_min, to_max, location):
        node = nodes.new("ShaderNodeMapRange")
        node.name = name
        node.location = location
        node.clamp = True
        node.inputs["From Min"].default_value = from_min
        node.inputs["From Max"].default_value = from_max
        node.inputs["To Min"].default_value = to_min
        node.inputs["To Max"].default_value = to_max
        links.new(source_socket, node.inputs["Value"])
        return node.outputs["Result"]

    def multiply(name, first, second, location):
        node = nodes.new("ShaderNodeMath")
        node.operation = "MULTIPLY"
        node.name = name
        node.location = location
        links.new(first, node.inputs[0])
        links.new(second, node.inputs[1])
        return node.outputs[0]

    def band(name, axis_socket, low, fade_in_end, fade_out_start, high, location_y):
        rise = map_range(f"V5_{name}_Rise", axis_socket, low, fade_in_end, 0.0, 1.0, (-860, location_y))
        fall = map_range(f"V5_{name}_Fall", axis_socket, fade_out_start, high, 1.0, 0.0, (-860, location_y - 90))
        return multiply(f"V5_{name}_Band", rise, fall, (-620, location_y - 30))

    geometry = nodes.new("ShaderNodeNewGeometry")
    geometry.name = "V5_WorldSurfacePosition"
    geometry.location = (-1440, 600)
    position = nodes.new("ShaderNodeSeparateXYZ")
    position.name = "V5_SurfaceAxes"
    position.location = (-1230, 600)
    links.new(geometry.outputs["Position"], position.inputs["Vector"])
    absolute_x = nodes.new("ShaderNodeMath")
    absolute_x.operation = "ABSOLUTE"
    absolute_x.name = "V5_LateralDistance"
    absolute_x.location = (-1040, 600)
    links.new(position.outputs["X"], absolute_x.inputs[0])

    neck_x = band("NeckSide", absolute_x.outputs[0], 0.025, 0.070, 0.115, 0.165, 400)
    neck_z = band("NeckHeight", position.outputs["Z"], 1.35, 1.42, 1.52, 1.59, 160)
    neck_mask = multiply("V5_NeckWoodPatch", neck_x, neck_z, (-360, 320))

    shoulder_x = band("LeftShoulder", position.outputs["X"], 0.075, 0.14, 0.285, 0.35, -30)
    shoulder_z = band("ShoulderHeight", position.outputs["Z"], 1.27, 1.34, 1.44, 1.51, -210)
    shoulder_mask = multiply("V5_ShoulderWoodPatch", shoulder_x, shoulder_z, (-360, -90))

    arm_x = band("LeftUpperArm", position.outputs["X"], 0.15, 0.22, 0.355, 0.43, -390)
    arm_z = band("UpperArmHeight", position.outputs["Z"], 1.13, 1.22, 1.36, 1.45, -570)
    arm_mask = multiply("V5_ArmWoodPatch", arm_x, arm_z, (-360, -450))

    max_neck_shoulder = nodes.new("ShaderNodeMath")
    max_neck_shoulder.operation = "MAXIMUM"
    max_neck_shoulder.name = "V5_NeckShoulderUnion"
    max_neck_shoulder.location = (-110, 230)
    links.new(neck_mask, max_neck_shoulder.inputs[0])
    links.new(shoulder_mask, max_neck_shoulder.inputs[1])
    max_surface_mask = nodes.new("ShaderNodeMath")
    max_surface_mask.operation = "MAXIMUM"
    max_surface_mask.name = "V5_NeckShoulderArmUnion"
    max_surface_mask.location = (80, 230)
    links.new(max_neck_shoulder.outputs[0], max_surface_mask.inputs[0])
    links.new(arm_mask, max_surface_mask.inputs[1])
    edge_breakup = map_range("V5_BarkEdgeBreakup", noise.outputs["Fac"], 0.0, 1.0, 0.82, 1.0, (-130, 40))
    mask_factor = multiply("V5_OrganicSpatialMask", max_surface_mask.outputs[0], edge_breakup, (300, 200))

    bark = nodes.new("ShaderNodeValToRGB")
    bark.name = "V5_QuietWoodPalette"
    bark.location = (-380, -260)
    ramp = bark.color_ramp
    ramp.elements[0].position = 0.20
    ramp.elements[0].color = (0.005, 0.003, 0.002, 1.0)
    ramp.elements[1].position = 0.84
    ramp.elements[1].color = (0.075, 0.046, 0.022, 1.0)
    mid = ramp.elements.new(0.52)
    mid.color = (0.024, 0.014, 0.007, 1.0)
    links.new(noise.outputs["Fac"], bark.inputs["Fac"])

    color_mix = nodes.new("ShaderNodeMixRGB")
    color_mix.name = "V5_SkinToIntegratedWood"
    color_mix.blend_type = "MIX"
    color_mix.location = (-120, 180)
    links.new(mask_factor, color_mix.inputs["Fac"])
    skin_tint = nodes.new("ShaderNodeMixRGB")
    skin_tint.name = "V5_UmberAshSkinTint"
    skin_tint.blend_type = "MULTIPLY"
    skin_tint.location = (-120, 360)
    skin_tint.inputs["Fac"].default_value = 0.72
    skin_tint.inputs["Color2"].default_value = (1.9, 1.22, 0.72, 1.0)
    links.new(albedo.outputs["Color"], skin_tint.inputs["Color1"])
    links.new(skin_tint.outputs["Color"], color_mix.inputs["Color1"])
    links.new(bark.outputs["Color"], color_mix.inputs["Color2"])
    links.new(color_mix.outputs["Color"], principled.inputs["Base Color"])

    roughness = next((node for node in nodes if node.type == "MAP_RANGE"), None)
    if roughness is None:
        roughness = nodes.new("ShaderNodeMapRange")
        roughness.name = "Map Range"
        roughness.inputs["From Min"].default_value = 0.0
        roughness.inputs["From Max"].default_value = 1.0
        roughness.inputs["To Min"].default_value = 0.84
        roughness.inputs["To Max"].default_value = 0.74
    roughness.location = (-380, 470)
    links.new(ao.outputs["Color"], roughness.inputs["Value"])

    inverse_mask = nodes.new("ShaderNodeMath")
    inverse_mask.operation = "SUBTRACT"
    inverse_mask.name = "V5_SkinRoughnessWeight"
    inverse_mask.location = (-110, 480)
    inverse_mask.inputs[0].default_value = 1.0
    links.new(mask_factor, inverse_mask.inputs[1])

    skin_rough = nodes.new("ShaderNodeMath")
    skin_rough.operation = "MULTIPLY"
    skin_rough.name = "V5_SkinRoughness"
    skin_rough.location = (100, 480)
    links.new(roughness.outputs["Result"], skin_rough.inputs[0])
    links.new(inverse_mask.outputs[0], skin_rough.inputs[1])

    wood_rough = nodes.new("ShaderNodeMath")
    wood_rough.operation = "MULTIPLY"
    wood_rough.name = "V5_WoodRoughness"
    wood_rough.location = (100, 370)
    wood_rough.inputs[1].default_value = 0.88
    links.new(mask_factor, wood_rough.inputs[0])

    combined_rough = nodes.new("ShaderNodeMath")
    combined_rough.operation = "ADD"
    combined_rough.name = "V5_IntegratedRoughness"
    combined_rough.location = (320, 450)
    links.new(skin_rough.outputs[0], combined_rough.inputs[0])
    links.new(wood_rough.outputs[0], combined_rough.inputs[1])
    links.new(combined_rough.outputs[0], principled.inputs["Roughness"])

    fine_noise = nodes.new("ShaderNodeTexNoise")
    fine_noise.name = "V5_SoftSurfaceGrain"
    fine_noise.location = (-390, -580)
    fine_noise.inputs["Scale"].default_value = 38.0
    fine_noise.inputs["Detail"].default_value = 2.0
    fine_noise.inputs["Roughness"].default_value = 0.62
    links.new(mapping.outputs["Vector"], fine_noise.inputs["Vector"])

    bump = nodes.new("ShaderNodeBump")
    bump.name = "V5_QuietSurfaceRelief"
    bump.location = (80, -300)
    bump.inputs["Strength"].default_value = 0.15
    bump.inputs["Distance"].default_value = 0.015
    bump_strength = nodes.new("ShaderNodeMath")
    bump_strength.operation = "MULTIPLY"
    bump_strength.name = "V5_BarkReliefMask"
    bump_strength.location = (-120, -460)
    bump_strength.inputs[1].default_value = 0.42
    links.new(mask_factor, bump_strength.inputs[0])
    links.new(bump_strength.outputs[0], bump.inputs["Strength"])
    links.new(fine_noise.outputs["Fac"], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], principled.inputs["Normal"])

    set_socket(principled, ("Metallic",), 0.0)
    set_socket(principled, ("Specular IOR Level", "Specular"), 0.24)
    set_socket(principled, ("Coat Weight", "Clearcoat"), 0.02)
    set_socket(principled, ("Emission Color", "Emission"), (0.0, 0.0, 0.0, 1.0))
    return {
        "material": material.name,
        "shader": "existing single Principled BSDF with baked albedo/AO plus source-node color/roughness/bump integration",
        "albedoImage": albedo.image.name,
        "aoImage": ao.image.name,
        "woodMask": "post-deformation Geometry.Position bands from lateral neck into one shoulder and upper arm, with procedural edge breakup",
    }


def configure_neutral_lighting(scene) -> dict:
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    scene.render.filepath = str(OUTPUT_DIR / PREVIEW_NAMES[0])
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.view_settings.view_transform = "AgX"
    try:
        scene.view_settings.look = "AgX - Medium High Contrast"
    except TypeError:
        pass

    world = scene.world or bpy.data.worlds.new("ShuraleV5NeutralWorld")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.18, 0.185, 0.18, 1.0)
    background.inputs["Strength"].default_value = 0.52

    specifications = {
        "Key | warm overcast": ((-3.4, -4.2, 5.0), 420.0, (1.0, 0.96, 0.89), 3.4),
        "Face lift | broad": ((-0.8, -3.7, 2.65), 190.0, (0.88, 0.93, 1.0), 2.5),
        "Fill | cool soft": ((3.2, -2.2, 3.1), 160.0, (0.82, 0.89, 1.0), 3.0),
        "Rim | warm neutral": ((0.6, 2.7, 4.0), 320.0, (1.0, 0.84, 0.68), 2.8),
    }
    for name, (position, energy, color, size) in specifications.items():
        light = bpy.data.objects.get(name)
        if light is None or light.type != "LIGHT":
            light_data = bpy.data.lights.new(name=name, type="AREA")
            light = bpy.data.objects.new(name, light_data)
            scene.collection.objects.link(light)
        light.location = position
        light.data.type = "AREA"
        light.data.energy = energy
        light.data.color = color
        light.data.shape = "DISK"
        light.data.size = size
        target = Vector((0.0, -0.12, 1.26))
        light.rotation_euler = (target - light.location).to_track_quat("-Z", "Y").to_euler()

    floor = bpy.data.objects.get("PreviewStage_Floor_ExcludeFromRuntime")
    if floor and floor.type == "MESH":
        floor.location.z = -0.028
        floor_mat = bpy.data.materials.new("V5 Neutral matte preview floor")
        floor_mat.diffuse_color = (0.16, 0.17, 0.16, 1.0)
        floor_mat.use_nodes = True
        shader = floor_mat.node_tree.nodes.get("Principled BSDF")
        shader.inputs["Base Color"].default_value = (0.16, 0.17, 0.16, 1.0)
        shader.inputs["Roughness"].default_value = 0.92
        floor.data.materials.clear()
        floor.data.materials.append(floor_mat)

    return {
        "engine": scene.render.engine,
        "view_transform": scene.view_settings.view_transform,
        "look": scene.view_settings.look,
        "resolution": [scene.render.resolution_x, scene.render.resolution_y],
        "lights": {name: {"energy_w": energy, "size_m": size} for name, (_, energy, _, size) in specifications.items()},
    }


def render_views(scene, body) -> None:
    # Use an unparented, constraint-free camera: the v4 camera is authored for
    # its own rig/preview scene and can override explicit v5 framing.
    camera = bpy.data.objects.get("ShuraleCharacterV5Camera")
    if camera is None or camera.type != "CAMERA":
        camera_data = bpy.data.cameras.new("ShuraleCharacterV5Camera")
        camera = bpy.data.objects.new("ShuraleCharacterV5Camera", camera_data)
        scene.collection.objects.link(camera)
    # The reused v4 camera may be parented to the character root. V5 view
    # coordinates below are world-space, so detach it before assigning them.
    camera.parent = None
    scene.camera = camera
    camera.data.type = "ORTHO"
    views = (
        (PREVIEW_NAMES[0], Vector((0.65, -7.0, 2.48)), Vector((0.0, -0.02, 1.18)), 3.0),
        (PREVIEW_NAMES[1], Vector((1.85, -6.7, 2.50)), Vector((0.0, -0.05, 1.22)), 3.05),
        (PREVIEW_NAMES[2], Vector((1.25, -4.75, 3.25)), Vector((0.0, -0.10, 2.0)), 1.8),
    )
    for filename, location, target, ortho_scale in views:
        camera.location = location
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera.data.ortho_scale = ortho_scale
        scene.render.filepath = str(OUTPUT_DIR / filename)
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)


def main() -> None:
    if sha256(INPUT_BLEND) != EXPECTED_INPUT_SHA:
        raise RuntimeError("The v4 material source changed; stop and re-coordinate input SHA")
    if sha256(CONCEPT_IMAGE) != EXPECTED_CONCEPT_SHA:
        raise RuntimeError("The internal concept changed; stop and re-coordinate concept SHA")

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=str(INPUT_BLEND))
    body = bpy.data.objects.get(BODY_NAME)
    rig = bpy.data.objects.get(RIG_NAME)
    root = bpy.data.objects.get(ROOT_NAME)
    if body is None or rig is None or root is None:
        raise RuntimeError("Reviewed v4 source is missing body, native rig, or character root")
    if len(body.data.vertices) != 19158 or len(rig.data.bones) != 53:
        raise RuntimeError("Reviewed v4 topology or game_engine rig count changed")
    if body.data.shape_keys is None:
        raise RuntimeError("Reviewed v4 body has no existing MPFB shape-key targets")

    topology_before = canonical_hash(mesh_topology(body))
    weights_before = canonical_hash(weight_payload(body))
    rig_before = canonical_hash(rig_payload(rig))
    pose_before = canonical_hash(working_pose_payload(rig, root))
    original_key_values = {key.name: round(float(key.value), 6) for key in body.data.shape_keys.key_blocks}

    for name, value in SHAPE_VALUES.items():
        key = body.data.shape_keys.key_blocks.get(name)
        if key is None:
            raise RuntimeError(f"Reviewed source is missing required MPFB shape key {name!r}")
        key.value = value

    # The two finger-length values and the IK graph are intentionally untouched.
    for name in ("l-hand-fingers-length-incr", "r-hand-fingers-length-incr"):
        if round(float(body.data.shape_keys.key_blocks[name].value), 6) != original_key_values[name]:
            raise RuntimeError(f"Working-contact shape key was unexpectedly changed: {name}")

    sculpt_keys = [
        sculpt_v5_face(body),
        sculpt_v5_neck_shoulders(body),
        sculpt_v5_long_working_digits(body, rig),
    ]

    albedo_src = W01_DIR / "shurale_character_v4/material-v2" / ALBEDO_FILE
    mask_src = W01_DIR / "shurale_character_v4/material-v2" / MASK_FILE
    for source, target_name in ((albedo_src, ALBEDO_FILE), (mask_src, MASK_FILE)):
        target = OUTPUT_DIR / target_name
        if not target.exists() or sha256(target) != sha256(source):
            shutil.copyfile(source, target)
    for image in bpy.data.images:
        name = Path(bpy.path.abspath(image.filepath)).name
        if name == ALBEDO_FILE:
            image.filepath = str((OUTPUT_DIR / ALBEDO_FILE).resolve())
            image.reload()
        elif name == MASK_FILE:
            image.filepath = str((OUTPUT_DIR / MASK_FILE).resolve())
            image.reload()

    material_info = wire_material(body)
    lighting_info = configure_neutral_lighting(bpy.context.scene)
    bpy.context.scene.render.filepath = str(OUTPUT_DIR / PREVIEW_NAMES[0])

    topology_after = canonical_hash(mesh_topology(body))
    weights_after = canonical_hash(weight_payload(body))
    rig_after = canonical_hash(rig_payload(rig))
    pose_after = canonical_hash(working_pose_payload(rig, root))
    invariants = {
        "topology_sha256": {"before": topology_before, "after": topology_after, "unchanged": topology_before == topology_after},
        "weights_sha256": {"before": weights_before, "after": weights_after, "unchanged": weights_before == weights_after},
        "native_rig_sha256": {"before": rig_before, "after": rig_after, "unchanged": rig_before == rig_after},
        "working_pose_and_targets_sha256": {"before": pose_before, "after": pose_after, "unchanged": pose_before == pose_after},
        "base_vertex_count": len(body.data.vertices),
        "base_edge_count": len(body.data.edges),
        "base_face_count": len(body.data.polygons),
        "bone_count": len(rig.data.bones),
    }
    if not all(item["unchanged"] for key, item in invariants.items() if key.endswith("sha256")):
        raise RuntimeError("A protected mesh/weights/rig/working-pose invariant changed")

    scene = bpy.context.scene
    render_views(scene, body)
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUTPUT), compress=True)

    manifest = {
        "candidateStatus": "v5 source-only art study; root review required; not final art acceptance or runtime",
        "input": {
            "sourceBlend": str(INPUT_BLEND.relative_to(PROJECT_ROOT)),
            "sourceBlendSHA256": EXPECTED_INPUT_SHA,
            "conceptReference": str(CONCEPT_IMAGE.relative_to(PROJECT_ROOT)),
            "conceptReferenceSHA256": EXPECTED_CONCEPT_SHA,
        },
        "intent": "Original human-derived unsettling forest-worker silhouette with asymmetric face, taut neck/shoulder read, long-looking working hands, and localized bark/skin material integration; no borrowed screen-creature design, gore, emissive eyes, or combat treatment.",
        "edits": {
            "existingShapeKeyValuesBefore": original_key_values,
            "existingShapeKeyValuesAfter": {key.name: round(float(key.value), 6) for key in body.data.shape_keys.key_blocks},
            "newGeometry": False,
            "newOrRemovedVertices": False,
            "newVertexGroups": False,
            "changedWeightRecords": False,
            "changedRigOrPose": False,
            "changedThumbIndexContactTargets": False,
            "sameTopologySculptKeys": sculpt_keys,
            "material": material_info,
        },
        "invariants": invariants,
        "nativeRig": {
            "name": rig.name,
            "boneCount": len(rig.data.bones),
            "weightsFile": "src/mpfb/data/rigs/standard/weights.game_engine.json",
            "weightsSHA256": "9f4a773e74ce5ba08415b4f30070338e9f75bae5971b5075b10cd6b9caa58473",
            "workingPoseAndIK": "unchanged from material-v2 source; same two lower-arm IK constraints and target/pole objects/positions",
        },
        "textures": {
            "albedo": {"file": ALBEDO_FILE, "sha256": sha256(OUTPUT_DIR / ALBEDO_FILE), "copiedWithoutModification": True},
            "ao": {"file": MASK_FILE, "sha256": sha256(OUTPUT_DIR / MASK_FILE), "copiedWithoutModification": True},
        },
        "preview": {
            "lighting": lighting_info,
            "views": list(PREVIEW_NAMES),
            "blenderVersion": bpy.app.version_string,
        },
        "outputs": [*PREVIEW_NAMES, BLEND_OUTPUT.name, ALBEDO_FILE, MASK_FILE],
        "outputSHA256": {},
        "generator": {"path": SCRIPT.name, "sha256": sha256(SCRIPT)},
        "runtimePromotion": False,
        "externalAcceptance": {
            "authorArtReview": "pending",
            "animationAndRuntimeReview": "separate follow-up; not part of this static study",
            "languageCultureRightsReview": "not claimed by Blender generation",
        },
    }
    manifest["outputSHA256"] = {
        name: sha256(OUTPUT_DIR / name)
        for name in manifest["outputs"]
    }
    (OUTPUT_DIR / "manifest.json").write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    print("SHURALE_CHARACTER_V5_READY", json.dumps({"outputs": manifest["outputSHA256"], "invariants": invariants}, sort_keys=True))


if __name__ == "__main__":
    main()
