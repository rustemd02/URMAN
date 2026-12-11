"""Create one source-only, same-topology whole-form Shurale sculpt study.

This is deliberately derived from the frozen v6 blend rather than rebuilding
an MPFB human or moving the raw mesh.  The evaluated V6_Anatomy mix is copied
to one additive relative shape key, then broad anatomical planes are sculpted
in that key.  The native rig, weights, pose, IK targets, branch, and v3 baked
wood material remain source inputs; this script makes no runtime export.

Run with the pinned project Blender:
    Blender --background --factory-startup --python sculpt-shurale-v8.py
"""

from __future__ import annotations

import hashlib
import json
import math
import struct
from pathlib import Path

import bpy
from mathutils import Vector


REPO_ROOT = Path(__file__).resolve().parents[6]
OUTPUT_DIR = Path(__file__).resolve().parent
BASE_BLEND = REPO_ROOT / "assets/source/blender/photoworlds/W01/shurale_character_v6/shurale-character-look-v6.blend"
SURFACE_BLEND = REPO_ROOT / "assets/source/blender/photoworlds/W01/shurale_surface_v1/shurale-surface-v3.blend"
CONCEPT = REPO_ROOT / "assets/source/blender/photoworlds/W01/shurale-concepts/modern-horror-anatomy-v1.png"
EXPECTED_BASE_SHA256 = "8c49565c415b416ca962259da7f8f43e617835ee746a91abade95fe2d56ef9f2"
EXPECTED_SURFACE_SHA256 = "258f0cdb64d6d47f12cf25e56c4d7b781afc63110a2dd537d40a3222dcaaf335"
EXPECTED_CONCEPT_SHA256 = "edc0ea02d013c8a4f42eac20ac74461d8e5f13d079c91646f35193d4ab3e59b7"
BODY_NAME = "ShuraleCharacterBodyV6"
ROOT_NAME = "ShuraleCharacterRootV6"
RIG_NAME = "ShuraleCharacterRigV6"
V6_KEY_NAME = "V6_Anatomy"
V8_KEY_NAME = "V8_WholeForm"
MATERIAL_NAME = "Shurale | ashwood plates and readable face | surface v3"
EYE_MATERIAL_NAME = "Shurale | dark wet non-emissive eyes"


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def clamp(value: float, lower: float = 0.0, upper: float = 1.0) -> float:
    return min(upper, max(lower, value))


def smoothstep(edge0: float, edge1: float, value: float) -> float:
    if edge1 <= edge0:
        return 1.0 if value >= edge1 else 0.0
    t = clamp((value - edge0) / (edge1 - edge0))
    return t * t * (3.0 - 2.0 * t)


def bell(value: float, center: float, radius: float) -> float:
    if radius <= 0.0:
        return 0.0
    d = (value - center) / radius
    return math.exp(-0.5 * d * d)


def topology_signature(mesh: bpy.types.Mesh) -> str:
    payload = {
        "vertices": len(mesh.vertices),
        "edges": [list(edge.vertices) for edge in mesh.edges],
        "faces": [list(poly.vertices) for poly in mesh.polygons],
    }
    return hashlib.sha256(json.dumps(payload, separators=(",", ":"), sort_keys=True).encode()).hexdigest()


def weights_signature(body: bpy.types.Object) -> str:
    names = {group.index: group.name for group in body.vertex_groups}
    rows = []
    for vertex in body.data.vertices:
        rows.append(sorted((names.get(member.group, "?"), round(member.weight, 8)) for member in vertex.groups))
    return hashlib.sha256(json.dumps(rows, separators=(",", ":"), ensure_ascii=False).encode()).hexdigest()


def vertex_weights(body: bpy.types.Object) -> list[dict[str, float]]:
    names = {group.index: group.name for group in body.vertex_groups}
    return [
        {names[member.group]: member.weight for member in vertex.groups if member.group in names}
        for vertex in body.data.vertices
    ]


def weighted(weights: dict[str, float], name: str) -> float:
    return weights.get(name, 0.0)


def radial_normal(x: float, y: float, center_y: float, rx: float, ry: float) -> Vector:
    normal = Vector((x / (rx * rx), (y - center_y) / (ry * ry), 0.0))
    if normal.length < 1e-8:
        return Vector((0.0, -1.0, 0.0))
    return normal.normalized()


def material_from_surface_v3() -> tuple[bpy.types.Material, bpy.types.Material, dict]:
    with bpy.data.libraries.load(str(SURFACE_BLEND), link=False) as (source, target):
        for required in (MATERIAL_NAME, EYE_MATERIAL_NAME):
            if required not in source.materials:
                raise RuntimeError(f"Surface v3 source is missing material {required!r}")
        target.materials = [MATERIAL_NAME, EYE_MATERIAL_NAME]

    skin, eyes = target.materials
    if skin is None or eyes is None:
        raise RuntimeError("Failed to append the accepted v3 skin/eye materials")
    image_nodes = []
    packed_images = []
    for node in skin.node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image is not None:
            image_nodes.append(node.image.name)
            if node.image.packed_file is not None:
                packed_images.append(node.image.name)
    if len(packed_images) < 3:
        raise RuntimeError(f"The v3 baked material did not retain all three packed maps: {packed_images}")
    return skin, eyes, {"imageNodes": image_nodes, "packedImages": packed_images}


def evaluate_contact_positions(body: bpy.types.Object, contact_ids: list[int]) -> list[Vector]:
    mask = next((modifier for modifier in body.modifiers if modifier.type == "MASK"), None)
    saved_mask = None
    if mask is not None:
        saved_mask = (mask.show_viewport, mask.show_render)
        mask.show_viewport = False
        mask.show_render = False
        bpy.context.view_layer.update()
    try:
        evaluated = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = evaluated.to_mesh()
        try:
            if len(mesh.vertices) != len(body.data.vertices):
                raise RuntimeError("Disabling the hide-helpers mask did not preserve source vertex order")
            return [evaluated.matrix_world @ mesh.vertices[index].co for index in contact_ids]
        finally:
            evaluated.to_mesh_clear()
    finally:
        if mask is not None and saved_mask is not None:
            mask.show_viewport, mask.show_render = saved_mask
            bpy.context.view_layer.update()


def copy_surface_v3_material(body: bpy.types.Object) -> dict:
    skin, eyes, info = material_from_surface_v3()
    if len(body.data.materials) < 2:
        raise RuntimeError("The v6 body lost the expected skin/eye material slots")
    body.data.materials[0] = skin
    body.data.materials[1] = eyes
    return info


def sculpt_whole_form(body: bpy.types.Object, v6_key: bpy.types.ShapeKey, v8_key: bpy.types.ShapeKey) -> dict:
    body_weights = vertex_weights(body)
    source = [point.co.copy() for point in v6_key.data]
    to_world = body.matrix_world.copy()
    from_world = to_world.inverted_safe()
    to_world3 = to_world.to_3x3()
    from_world3 = from_world.to_3x3()

    moved = {"whole": 0, "shoulderAndClavicle": 0, "ribcage": 0, "neck": 0, "face": 0, "pelvis": 0}
    maximum_displacement_m = 0.0
    maximum_by_region = {name: 0.0 for name in moved if name != "whole"}

    for index, (base, groups) in enumerate(zip(source, body_weights)):
        world = to_world @ base
        x, y, z = world.x, world.y, world.z
        abs_x = abs(x)
        side = 1.0 if x >= 0.0 else -1.0
        displacement = Vector((0.0, 0.0, 0.0))

        pelvis_weight = clamp(weighted(groups, "pelvis") + 0.72 * weighted(groups, "spine_01"))
        chest_weight = clamp(weighted(groups, "spine_02") + weighted(groups, "spine_03"))
        clavicle_weight = clamp(weighted(groups, "clavicle_l") + weighted(groups, "clavicle_r"))
        shoulder_weight = clamp(0.86 * weighted(groups, "spine_03") + clavicle_weight + 0.18 * (weighted(groups, "upperarm_l") + weighted(groups, "upperarm_r")))
        neck_weight = clamp(weighted(groups, "neck_01") + 0.36 * chest_weight)
        head_weight = weighted(groups, "head")

        # The rib cage is a single broad volume first: the lateral thorax is
        # pulled into a sloping, asymmetric cage rather than left as a human
        # tube. The ribs below are only the readable planes on that volume.
        thorax_edge = bell(z, 1.79, 0.24) * smoothstep(0.08, 0.16, abs_x)
        thorax_side = radial_normal(x, y, -0.018, 0.226, 0.188)
        left_right = 0.80 if x < 0.0 else 1.16
        outward_cage = 0.024 * thorax_edge * (0.38 + 0.62 * smoothstep(0.10, 0.24, abs_x)) * left_right
        inward_underarm = 0.011 * bell(z, 1.98, 0.10) * smoothstep(0.19, 0.275, abs_x)
        displacement += thorax_side * (outward_cage - inward_underarm) * chest_weight

        # Broad, non-mirrored scapular/clavicle shoulders flow into the chest.
        # These masses are attached to the existing torso/clavicle skin weights;
        # they do not add separate tubes, shells, or shoulder props.
        front_amount = smoothstep(0.08, 0.76, (-y - 0.018) / 0.19)
        clavicle_line_z = 2.045 - 0.080 * clamp(abs_x / 0.255)
        clavicle_ridge = bell(z, clavicle_line_z, 0.037) * bell(abs_x, 0.132, 0.100)
        sternum_notch = bell(x, 0.0, 0.026) * bell(z, 2.010, 0.040)
        shoulder_center_z = 2.018 if x < 0.0 else 1.982
        shoulder_cap = bell(abs_x, 0.213, 0.066) * bell(z, shoulder_center_z, 0.082)
        shoulder_strength = 0.82 if x < 0.0 else 1.20
        displacement += radial_normal(x, y, -0.018, 0.232, 0.188) * (
            (0.020 * clavicle_ridge * front_amount * shoulder_strength)
            + (0.023 * shoulder_cap * (0.35 + 0.65 * front_amount) * shoulder_strength)
            - (0.010 * sternum_notch * front_amount)
        ) * shoulder_weight
        # A broad, low sternum plane binds the paired ribs into one chest.
        sternum_plane = bell(x, 0.0, 0.044) * bell(z, 1.815, 0.205) * front_amount
        displacement += Vector((0.0, -0.010 * sternum_plane * chest_weight, 0.0))

        # Four irregular bony rib shelves sweep from sternum to lateral thorax.
        # They are continuous displacements of the chest surface, not raised
        # tubes. Their spacing and height vary across the two sides.
        theta = abs(math.atan2(x / 0.226, -((y + 0.018) / 0.188)))
        rib_wrap = 1.0 - smoothstep(1.10, 1.50, theta)
        rib_span = smoothstep(0.025, 0.090, abs_x) * (1.0 - smoothstep(0.230, 0.275, abs_x))
        rib_region = smoothstep(1.48, 1.58, z) * (1.0 - smoothstep(2.035, 2.115, z))
        side_offset = (0.010 if x > 0.0 else -0.006)
        rib_centers = (1.605, 1.720, 1.835, 1.948)
        rib_strengths = (0.90, 1.10, 0.84, 0.63)
        rib_peak = 0.0
        for rib_index, (center, strength) in enumerate(zip(rib_centers, rib_strengths)):
            slope = 0.028 * smoothstep(0.0, 1.28, theta)
            asym = side_offset * (1 if rib_index % 2 == 0 else -0.55)
            rib_peak += strength * bell(z, center + slope + asym, 0.039)
        groove = sum(bell(z, center, 0.026) for center in (1.665, 1.778, 1.891))
        rib_relief = (0.018 * rib_peak - 0.006 * groove) * rib_wrap * rib_span * rib_region * chest_weight
        displacement += radial_normal(x, y, -0.018, 0.226, 0.188) * rib_relief

        # A long, pinched neck is shaped as one tapered transition from the
        # suprasternal notch to the jaw; the paired tendon ridges are embedded
        # in the continuous skin surface and fade into the clavicle masses.
        neck_region = smoothstep(1.925, 1.985, z) * (1.0 - smoothstep(2.145, 2.205, z))
        neck_front = smoothstep(0.025, 0.115, -y)
        neck_taper = bell(z, 2.055, 0.112) * smoothstep(0.04, 0.105, abs_x)
        displacement.x += -side * 0.013 * neck_taper * neck_weight
        tendon_center_x = 0.036 + 0.040 * smoothstep(1.98, 2.15, z)
        tendon = bell(abs_x, tendon_center_x, 0.020) * neck_region * neck_front
        throat_hollow = bell(x, 0.0, 0.035) * bell(z, 2.025, 0.070) * neck_front * neck_region
        displacement += radial_normal(x, y, -0.018, 0.112, 0.105) * (
            0.014 * tendon - 0.008 * throat_hollow
        ) * neck_weight

        # The heavy gaze comes from skull planes, not a shader mask: asymmetrical
        # brow shelves, recessed orbital surfaces, cheekbone and jaw transitions.
        head_front = smoothstep(-0.02, 0.12, -y)
        head_abs_x = abs_x
        brow_z = 2.294 + (0.012 if x > 0.0 else -0.006)
        brow = bell(head_abs_x, 0.057, 0.026) * bell(z, brow_z, 0.025) * head_front
        orbit = bell(head_abs_x, 0.043, 0.024) * bell(z, 2.263, 0.026) * head_front
        cheek = bell(head_abs_x, 0.078, 0.027) * bell(z, 2.218 + (0.006 if x < 0.0 else -0.004), 0.028) * head_front
        cheek_hollow = bell(head_abs_x, 0.071, 0.029) * bell(z, 2.183, 0.030) * head_front
        bridge = bell(x, 0.0, 0.019) * bell(z, 2.235, 0.060) * head_front
        mandible = bell(head_abs_x, 0.079, 0.030) * bell(z, 2.125, 0.040) * head_front
        chin_taper = bell(x, 0.0, 0.043) * bell(z, 2.102, 0.030) * head_front
        face_delta = (
            -0.021 * brow
            + 0.014 * orbit
            - 0.016 * cheek
            + 0.009 * cheek_hollow
            - 0.012 * bridge
            - 0.010 * mandible
            + 0.006 * chin_taper
        ) * head_weight
        displacement.y += face_delta
        displacement.x += side * (0.007 * cheek + 0.010 * mandible) * head_weight
        # A small orbital asymmetry gives the face a less mask-like stare.
        if x > 0.0:
            displacement.y += 0.004 * orbit * head_weight

        # The pelvis becomes an angled bony shell: a quiet lower-abdominal
        # hollow, paired iliac shelves, and unequal side planes replace the
        # smooth hourglass without imposing another scalar waist profile.
        pelvis_front = smoothstep(0.02, 0.70, (-y + 0.018) / 0.18)
        pelvis_radial = radial_normal(x, y, -0.018, 0.225, 0.175)
        abdomen_hollow = bell(z, 1.285, 0.140) * pelvis_front
        hip_bulge_cut = bell(abs_x, 0.211, 0.057) * bell(z, 1.245, 0.205)
        iliac_curve_z = 1.385 - 1.05 * (abs_x - 0.060)
        iliac_gate = smoothstep(0.052, 0.094, abs_x) * (1.0 - smoothstep(0.228, 0.265, abs_x))
        iliac_front_side = (0.30 + 0.70 * pelvis_front) * (1.0 - smoothstep(1.45, 1.70, abs(math.atan2(x / 0.225, -((y + 0.018) / 0.175)))))
        iliac_ridge = bell(z, iliac_curve_z, 0.034) * iliac_gate * iliac_front_side
        iliac_groove = bell(z, iliac_curve_z + 0.046, 0.035) * iliac_gate * iliac_front_side
        pelvis_relief = (-0.017 * abdomen_hollow - 0.013 * hip_bulge_cut + 0.016 * iliac_ridge - 0.005 * iliac_groove) * pelvis_weight
        displacement += pelvis_radial * pelvis_relief
        displacement.z += (0.009 if x > 0.0 else -0.004) * iliac_ridge * pelvis_weight

        local_displacement = from_world3 @ displacement
        if local_displacement.length > 1e-8:
            v8_key.data[index].co = base + local_displacement
            moved["whole"] += 1
            maximum_displacement_m = max(maximum_displacement_m, displacement.length)
            if shoulder_weight > 0.0 and (clavicle_ridge > 0.02 or shoulder_cap > 0.02 or outward_cage > 0.008):
                moved["shoulderAndClavicle"] += 1
                maximum_by_region["shoulderAndClavicle"] = max(maximum_by_region["shoulderAndClavicle"], displacement.length)
            if rib_relief != 0.0 or abs(outward_cage) > 1e-6:
                moved["ribcage"] += 1
                maximum_by_region["ribcage"] = max(maximum_by_region["ribcage"], displacement.length)
            if neck_weight > 0.0 and (tendon > 0.03 or throat_hollow > 0.03 or neck_taper > 0.03):
                moved["neck"] += 1
                maximum_by_region["neck"] = max(maximum_by_region["neck"], displacement.length)
            if head_weight > 0.0 and (brow > 0.03 or orbit > 0.03 or cheek > 0.03 or bridge > 0.03):
                moved["face"] += 1
                maximum_by_region["face"] = max(maximum_by_region["face"], displacement.length)
            if pelvis_weight > 0.0 and (iliac_ridge > 0.03 or abdomen_hollow > 0.03 or hip_bulge_cut > 0.03):
                moved["pelvis"] += 1
                maximum_by_region["pelvis"] = max(maximum_by_region["pelvis"], displacement.length)
        else:
            v8_key.data[index].co = base

    body.data.update()
    bpy.context.view_layer.update()
    if maximum_displacement_m > 0.070:
        raise RuntimeError(f"The v8 sculpt exceeded the bounded 70 mm local-edit guard: {maximum_displacement_m:.4f}m")
    return {
        "operation": "one additive same-topology V8_WholeForm key sculpted over evaluated V6_Anatomy; all fields are bounded by existing native skin weights",
        "changedVertexCountsByRegion": moved,
        "maximumCombinedLocalOffsetMeters": round(maximum_displacement_m, 6),
        "maximumObservedFieldOffsetsMeters": {name: round(value, 6) for name, value in maximum_by_region.items()},
        "shapeKeyEvaluated": True,
        "method": "continuous 3D displacement fields on an additive relative key: asymmetrical shoulder/clavicle volume, broad rib-cage transition with four rib shelves, long tendon neck and skull-plane face, and an iliac/abdominal pelvic shell",
        "noSeparateFormsAdded": True,
    }


def aim_camera(camera: bpy.types.Object, location: Vector, target: Vector) -> None:
    camera.location = location
    camera.rotation_euler = (target - location).to_track_quat("-Z", "Y").to_euler()


def render_views(body: bpy.types.Object) -> list[str]:
    scene = bpy.context.scene
    if scene.render.engine != "BLENDER_EEVEE_NEXT":
        raise RuntimeError(f"Unexpected source preview engine: {scene.render.engine}")
    camera = bpy.data.objects.get("ShuraleCharacterV6Camera")
    if camera is None or camera.type != "CAMERA" or camera.parent is not None or len(camera.constraints):
        raise RuntimeError("The existing dedicated source-preview camera is unavailable or constrained")
    scene.camera = camera
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.eevee.taa_render_samples = 64
    target = Vector((0.0, -0.04, 1.175))
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 3.15
    aim_camera(camera, Vector((2.7, -6.3, 2.7)), target)
    full_path = OUTPUT_DIR / "shurale-v8-working-three-quarter.png"
    scene.render.filepath = str(full_path)
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True)

    camera.data.ortho_scale = 0.88
    aim_camera(camera, Vector((0.95, -3.7, 2.34)), Vector((0.0, -0.055, 2.245)))
    face_path = OUTPUT_DIR / "shurale-v8-face.png"
    scene.render.filepath = str(face_path)
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True)
    return [full_path.name, face_path.name]


def main() -> None:
    expected_outputs = (
        "shurale-character-look-v8.blend",
        "shurale-v8-working-three-quarter.png",
        "shurale-v8-face.png",
        "manifest.json",
    )
    existing = [name for name in expected_outputs if (OUTPUT_DIR / name).exists()]
    if existing:
        raise SystemExit(f"Refusing to overwrite existing v8 candidate outputs: {existing}")
    for path, expected in (
        (BASE_BLEND, EXPECTED_BASE_SHA256),
        (SURFACE_BLEND, EXPECTED_SURFACE_SHA256),
        (CONCEPT, EXPECTED_CONCEPT_SHA256),
    ):
        if not path.is_file() or sha256(path) != expected:
            raise SystemExit(f"Input missing or SHA differs from the reviewed source: {path}")

    bpy.ops.wm.open_mainfile(filepath=str(BASE_BLEND))
    body = bpy.data.objects.get(BODY_NAME)
    rig = bpy.data.objects.get(RIG_NAME)
    root = bpy.data.objects.get(ROOT_NAME)
    if body is None or rig is None or root is None:
        raise RuntimeError("Frozen v6 is missing the canonical body, native rig, or root")
    if body.type != "MESH" or rig.type != "ARMATURE" or len(rig.data.bones) != 53:
        raise RuntimeError("Frozen v6 source no longer matches the reviewed 53-bone mesh/rig contract")
    if body.data.shape_keys is None or V6_KEY_NAME not in body.data.shape_keys.key_blocks:
        raise RuntimeError("Frozen v6 source has no evaluated V6_Anatomy key")
    key_blocks = body.data.shape_keys.key_blocks
    if abs(key_blocks[V6_KEY_NAME].value - 1.0) > 1e-8:
        raise RuntimeError("The frozen v6 anatomy key is not the active source shape")
    active_other_keys = [key.name for key in key_blocks if key.name != V6_KEY_NAME and abs(key.value) > 1e-8]
    if active_other_keys:
        raise RuntimeError(f"Unexpected active source shape keys: {active_other_keys}")
    for side in ("l", "r"):
        if rig.pose.bones.get(f"lowerarm_{side}") is None or rig.pose.bones[f"lowerarm_{side}"].constraints.get(f"Working pose IK {side} arm") is None:
            raise RuntimeError(f"Frozen v6 work pose lost its {side} IK support")

    mesh = body.data
    topology_before = topology_signature(mesh)
    weight_before = weights_signature(body)
    vertex_count_before = len(mesh.vertices)
    face_count_before = len(mesh.polygons)
    v6_key = key_blocks[V6_KEY_NAME]
    v6_key_hash_before = hashlib.sha256(b"".join(struct.pack("<3f", *point.co) for point in v6_key.data)).hexdigest()

    contact_group_names = {
        f"{digit}_{segment:02d}_{side}"
        for side in ("l", "r")
        for digit in ("thumb", "index", "middle", "ring", "pinky")
        for segment in (1, 2, 3)
    } | {"hand_l", "hand_r"}
    contact_ids = []
    for vertex in mesh.vertices:
        if any(
            body.vertex_groups[member.group].name in contact_group_names and member.weight >= 0.10
            for member in vertex.groups
        ):
            contact_ids.append(vertex.index)
    if not contact_ids:
        raise RuntimeError("No native hand/finger weighted vertices were found for the contact guard")
    contact_before = evaluate_contact_positions(body, contact_ids)

    v8_key = body.shape_key_add(name=V8_KEY_NAME, from_mix=True)
    v8_key.relative_key = v6_key
    # Relative keys contribute (V8 - V6) atop the active V6 key. Keeping both
    # at one reconstructs the captured evaluated v6 mix plus only the v8 delta.
    v8_key.value = 1.0
    sculpt_info = sculpt_whole_form(body, v6_key, v8_key)
    material_info = copy_surface_v3_material(body)

    if len(mesh.vertices) != vertex_count_before or len(mesh.polygons) != face_count_before:
        raise RuntimeError("The v8 pass changed the source topology")
    topology_after = topology_signature(mesh)
    weight_after = weights_signature(body)
    if topology_before != topology_after:
        raise RuntimeError("The v8 same-topology key changed mesh connectivity")
    if weight_before != weight_after:
        raise RuntimeError("The v8 pass changed native vertex-group weights")
    v6_key_hash_after = hashlib.sha256(b"".join(struct.pack("<3f", *point.co) for point in v6_key.data)).hexdigest()
    if v6_key_hash_before != v6_key_hash_after:
        raise RuntimeError("The v8 pass changed the original V6_Anatomy key")
    if abs(v8_key.value - 1.0) > 1e-8 or abs(v6_key.value - 1.0) > 1e-8:
        raise RuntimeError("The v8 sculpt is not the active additive shape over the preserved v6 key")

    contact_after = evaluate_contact_positions(body, contact_ids)
    if len(contact_before) != len(contact_after):
        raise RuntimeError("The evaluated contact vertex set changed")
    max_hand_delta = max((a - b).length for a, b in zip(contact_before, contact_after))
    if max_hand_delta > 0.0001:
        raise RuntimeError(f"The sculpt moved evaluated hand/finger skin by {max_hand_delta:.6f}m")

    bpy.context.view_layer.update()
    evaluated = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
    evaluated_mesh = evaluated.to_mesh()
    try:
        if len(evaluated_mesh.vertices) != 13524:
            raise RuntimeError(f"Unexpected visible evaluated vertex count: {len(evaluated_mesh.vertices)}")
        bounds = [evaluated.matrix_world @ Vector(corner) for corner in body.bound_box]
        body_min = [min(point[axis] for point in bounds) for axis in range(3)]
        body_max = [max(point[axis] for point in bounds) for axis in range(3)]
        height = body_max[2] - body_min[2]
    finally:
        evaluated.to_mesh_clear()

    output_images = render_views(body)
    blend_path = OUTPUT_DIR / "shurale-character-look-v8.blend"
    # Keep the last rendered face framing in the saved source; the full-body
    # three-quarter view remains available as the first named preview image.
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path))

    output_integrity = {
        name: {"sha256": sha256(OUTPUT_DIR / name), "bytes": (OUTPUT_DIR / name).stat().st_size}
        for name in output_images + [blend_path.name]
    }
    manifest = {
        "candidateStatus": "v8 source-only whole-form sculpt study; review required; not final art acceptance or runtime",
        "sourceBlend": {"path": str(BASE_BLEND.relative_to(REPO_ROOT)), "sha256": EXPECTED_BASE_SHA256},
        "surfaceMaterialSource": {"path": str(SURFACE_BLEND.relative_to(REPO_ROOT)), "sha256": EXPECTED_SURFACE_SHA256, **material_info},
        "concept": {"path": str(CONCEPT.relative_to(REPO_ROOT)), "sha256": EXPECTED_CONCEPT_SHA256, "use": "form guide only; not copied"},
        "artIntent": "original adult psychologically unsettling forest worker with asymmetrical woody shoulder/clavicle masses, visible continuous ribcage, sinewy neck, heavy gaunt face, and a bony pelvis; noncombat; no borrowed creature or folklore design",
        "preview": {"engine": bpy.context.scene.render.engine, "viewTransform": bpy.context.scene.view_settings.view_transform, "look": bpy.context.scene.view_settings.look, "images": output_images},
        "generator": {"path": Path(__file__).name, "sha256": sha256(Path(__file__).resolve())},
        "outputIntegrity": output_integrity,
        "meshIntegrity": {
            "vertices": len(mesh.vertices),
            "faces": len(mesh.polygons),
            "topologyBeforeSHA256": topology_before,
            "topologyAfterSHA256": topology_after,
            "topologyUnchanged": topology_before == topology_after,
            "weightsBeforeSHA256": weight_before,
            "weightsAfterSHA256": weight_after,
            "weightsUnchanged": weight_before == weight_after,
            "v6AnatomyKeySHA256Preserved": v6_key_hash_before,
            "v8ActiveRelativeKey": V8_KEY_NAME,
            "relativeKey": V6_KEY_NAME,
            "sculpt": sculpt_info,
        },
        "rigAndContact": {
            "rigName": RIG_NAME,
            "bones": len(rig.data.bones),
            "workIKTargetsPreserved": True,
            "workingPoseAndBranchPreserved": True,
            "contactGuard": "evaluated posed hand/finger skin positions before/after sculpt; no geometry edits are permitted to hand/finger weighted vertices",
            "handFingerVertexCount": len(contact_ids),
            "maximumEvaluatedHandFingerDisplacementMeters": round(max_hand_delta, 8),
            "noRuntimeExport": True,
        },
        "visibleBoundsMeters": {"min": [round(value, 5) for value in body_min], "max": [round(value, 5) for value in body_max], "height": round(height, 5)},
        "outputs": output_images + [blend_path.name],
    }
    manifest_path = OUTPUT_DIR / "manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({"outputs": output_images + [blend_path.name, manifest_path.name], "topologyUnchanged": topology_before == topology_after, "weightsUnchanged": weight_before == weight_after, "handDeltaMeters": max_hand_delta, "sculpt": sculpt_info}, indent=2))


if __name__ == "__main__":
    main()
