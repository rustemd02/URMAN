"""Build the original Shurale anatomy candidate on Quaternius's CC0 UBC male.

This stage intentionally stops at a neutral, rigged Blender source and offline
matte previews. It does not make a GLB, LODs, textures, clips, or runtime files.

Run from the repository root with the pinned Blender 4.5 binary:
  .tools/blender/Blender.app/Contents/MacOS/Blender --background \
      --factory-startup --offline-mode \
      --python assets/source/blender/photoworlds/W01/shurale_v3_original.py

The source GLTF is an unmodified local copy of Quaternius Universal Base
Characters Standard, CC0 1.0 (archive SHA-256 is recorded below and in
.tools/character-source/provenance.json). All geometry edits in this file are
derived copies. Vertex groups and the 65-bone armature are retained; the edit
bone rest points receive the same coordinate warp as their weighted mesh.
"""

from __future__ import annotations

import hashlib
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector


VERSION = "shurale_v3_original_pass5"
UBC_ARCHIVE_SHA256 = "fdbf1804c90dfc1ea03e992bff7da2dfd1a79318e13270a660180f9308455f40"
SOURCE_RELATIVE = Path(".tools/character-source/ubc/Base Characters/Godot - UE/Superhero_Male_FullBody.gltf")
HEIGHT_METRES = 2.35
MPFB_HEAD_RELATIVE = Path("docs/production/tamara_mvp_2026-09-26/aged-head-study/fuller-study.blend")
MPFB_ASSETS_LICENSE_RELATIVE = Path("docs/production/tamara_mvp_2026-09-26/aged-head-study/MPFB-LICENSE.ASSETS.md")
MPFB_LICENSE_RELATIVE = Path("docs/production/tamara_mvp_2026-09-26/aged-head-study/MPFB-LICENSE.md")


def project_root() -> Path:
    return Path(__file__).resolve().parents[5]


def clamp(value: float, low: float = 0.0, high: float = 1.0) -> float:
    return max(low, min(high, value))


def smoothstep(value: float) -> float:
    value = clamp(value)
    return value * value * (3.0 - 2.0 * value)


def gauss(value: float, center: float, width: float) -> float:
    return math.exp(-((value - center) / width) ** 2)


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def import_character(source: Path):
    """Use the v2 generator's established glTF import/mesh selection pattern."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(source))
    imported = [obj for obj in bpy.data.objects if obj not in before]
    armature = next((obj for obj in imported if obj.type == "ARMATURE"), None)
    if armature is None:
        raise RuntimeError(f"UBC source has no armature: {source}")

    body = max(
        (
            obj for obj in imported
            if obj.type == "MESH"
            and obj.name not in {"Eyes", "Eyebrows"}
            and not obj.name.startswith(("Eyes", "Eyebrows"))
            and obj.name not in {"Cube", "Icosphere"}
        ),
        key=lambda obj: len(obj.data.polygons),
        default=None,
    )
    eyes = next((obj for obj in imported if obj.type == "MESH" and obj.name == "Eyes"), None)
    brows = next((obj for obj in imported if obj.type == "MESH" and obj.name == "Eyebrows"), None)
    if body is None or eyes is None or brows is None:
        raise RuntimeError(
            f"Expected UBC body/eyes/brows meshes; got {[obj.name for obj in imported]}"
        )

    # Same filtering as generate_character_kit_v2.py: keep only body, eyes,
    # brows and the source armature; importer helper meshes are not character art.
    for obj in imported:
        if obj.type == "MESH" and obj not in {body, eyes, brows}:
            bpy.data.objects.remove(obj, do_unlink=True)

    body.name = f"{VERSION}_Body"
    body.data.name = f"{VERSION}_BodyMesh"
    eyes.name = f"{VERSION}_Eyes"
    eyes.data.name = f"{VERSION}_EyesMesh"
    brows.name = f"{VERSION}_Brows"
    brows.data.name = f"{VERSION}_BrowsMesh"
    armature.name = f"{VERSION}_Rig"
    armature.data.name = f"{VERSION}_Armature"
    return armature, body, eyes, brows


def object_to_armature(armature: bpy.types.Object, obj: bpy.types.Object) -> tuple[Vector, Vector]:
    to_arm = armature.matrix_world.inverted() @ obj.matrix_world
    return to_arm, to_arm.inverted()


def set_neutral_clay(objects: list[bpy.types.Object]) -> None:
    material = bpy.data.materials.new(f"{VERSION}_NeutralClay")
    material.diffuse_color = (0.42, 0.41, 0.39, 1.0)
    material.use_nodes = True
    principled = material.node_tree.nodes.get("Principled BSDF")
    principled.inputs["Base Color"].default_value = (0.42, 0.41, 0.39, 1.0)
    principled.inputs["Roughness"].default_value = 0.96
    for obj in objects:
        obj.data.materials.clear()
        obj.data.materials.append(material)
        for polygon in obj.data.polygons:
            polygon.use_smooth = True


def head_weight(vertex, group_index: int) -> float:
    return next((item.weight for item in vertex.groups if item.group == group_index), 0.0)


def calculate_form(body: bpy.types.Object):
    head_group = body.vertex_groups.get("Head")
    if head_group is None:
        raise RuntimeError("UBC body is missing the Head deform group")
    head_vertices = [v.co.copy() for v in body.data.vertices if head_weight(v, head_group.index) > 0.5]
    if not head_vertices:
        raise RuntimeError("UBC Head deform group has no weighted vertices")
    head_min = min(v.z for v in head_vertices)
    head_max = max(v.z for v in head_vertices)
    body_min = min(v.co.z for v in body.data.vertices)
    body_max = max(v.co.z for v in body.data.vertices)
    vertical_scale = HEIGHT_METRES / (body_max - body_min)
    return head_group.index, head_min, head_max, body_min, vertical_scale


def warped_point(point: Vector, head_weight_value: float, face_bounds: tuple[float, float], body_min: float,
                 vertical_scale: float) -> Vector:
    """Large-scale anatomy pass on the existing weighted surface, in rest space."""
    x, y, z = point
    abs_x = abs(x)
    side = -1.0 if x < 0.0 else 1.0
    front = smoothstep((-y - 0.008) / 0.065)

    # Narrow the superhero torso into a gaunt cage: the waist collapses most,
    # while the upper ribs remain a distinct but depleted plane.
    torso = 1.0 - smoothstep((abs_x - 0.30) / 0.20)
    waist = gauss(z, 1.02, 0.17)
    ribs = gauss(z, 1.30, 0.25)
    x_scale = 1.0 - torso * (0.31 * waist + 0.20 * ribs)
    x_new = x * x_scale

    # One shoulder hangs; the opposite clavicle lifts and turns forward.
    shoulder_band = gauss(z, 1.46, 0.115) * smoothstep((abs_x - 0.16) / 0.09) * (1.0 - smoothstep((abs_x - 0.52) / 0.12))
    if x < 0.0:
        x_new *= 1.0 - 0.09 * shoulder_band
        shoulder_drop = -0.043
    else:
        x_new *= 1.0 + 0.035 * shoulder_band
        shoulder_drop = 0.020
    z_shift = shoulder_drop * shoulder_band

    # Keep the torso off-axis by a small amount so the silhouette is not mirrored.
    trunk_twist = gauss(z, 1.17, 0.30) * (1.0 - smoothstep((abs_x - 0.34) / 0.12))
    x_new += 0.018 * trunk_twist

    # Stretch from the elbow outward. The greater asymmetry is deliberate; the
    # same mapping is later applied to all 65 rest bones, preserving skin binds.
    arm_band = gauss(z, 1.455, 0.105) * gauss(y, 0.055, 0.15)
    if x < 0.0:
        forearm_stretch = 0.32
    else:
        forearm_stretch = 0.22
    arm_weight = smoothstep((abs_x - 0.43) / 0.11) * (1.0 - smoothstep((1.00 - abs_x) / 0.13))
    x_new += side * max(0.0, abs_x - 0.43) * forearm_stretch * arm_band * arm_weight
    finger_weight = smoothstep((abs_x - 0.77) / 0.08) * arm_band
    x_new += side * max(0.0, abs_x - 0.77) * 0.30 * finger_weight

    y_new = y
    # Understated, irregular rib planes follow the existing chest topology; no
    # repeated shelves or added primitive pieces.
    rib_front = front * torso * gauss(abs_x, 0.12, 0.15)
    for index, (center, width, amount) in enumerate(
        ((1.055, 0.040, 0.018), (1.145, 0.042, 0.023), (1.245, 0.044, 0.020), (1.345, 0.046, 0.014))
    ):
        asym = 1.0 + (0.22 if x < 0.0 and index % 2 == 0 else -0.12 if x > 0.0 and index % 2 else 0.0)
        y_new -= amount * asym * gauss(z, center, width) * rib_front
    y_new += 0.010 * gauss(z, 1.100, 0.025) * rib_front
    y_new += 0.009 * gauss(z, 1.195, 0.027) * rib_front
    y_new += 0.008 * gauss(z, 1.295, 0.027) * rib_front
    y_new -= 0.012 * gauss(x, 0.0, 0.042) * gauss(z, 1.24, 0.20) * front * torso

    # Pull in the throat and raise two narrow tendon planes into the clavicles.
    neck = gauss(z, 1.53, 0.13) * (1.0 - smoothstep((abs_x - 0.15) / 0.10))
    x_new *= 1.0 - 0.14 * neck
    for sign in (-1.0, 1.0):
        tendon_x = sign * (0.043 + 0.018 * clamp((z - 1.45) / 0.20))
        tendon = gauss(x, tendon_x, 0.022) * gauss(z, 1.53, 0.16) * front
        y_new -= 0.013 * tendon
    clavicle = gauss(z, 1.425, 0.040) * gauss(abs_x, 0.17, 0.13) * front
    y_new -= 0.010 * clavicle

    # Original craniofacial deformation: lengthened crown, hollowed orbits and
    # cheeks, a forward brow/nasal bridge, narrower jaw and a subtly lowered chin.
    head_weight_value = clamp(head_weight_value)
    h_min, h_max = face_bounds
    h = (z - h_min) / max(1e-5, h_max - h_min)
    if head_weight_value > 0.0:
        crown = gauss(h, 0.80, 0.20) * front
        x_new *= 1.0 - 0.045 * crown * head_weight_value
        z_shift += 0.025 * crown * head_weight_value

        jaw = gauss(h, 0.18, 0.13) * head_weight_value
        x_new *= 1.0 - 0.18 * jaw
        z_shift -= 0.016 * gauss(h, 0.09, 0.075) * head_weight_value
        y_new -= 0.012 * gauss(h, 0.10, 0.075) * front * head_weight_value

        cheek = gauss(h, 0.37, 0.10) * gauss(abs(x), 0.062, 0.026) * front * head_weight_value
        x_new += side * 0.010 * cheek
        y_new -= 0.014 * cheek
        hollow = gauss(h, 0.27, 0.075) * gauss(abs(x), 0.060, 0.030) * front * head_weight_value
        y_new += 0.014 * hollow

        orbit = gauss(h, 0.535, 0.072) * gauss(abs(x), 0.040, 0.028) * front * head_weight_value
        y_new += 0.025 * orbit
        brow = gauss(h, 0.605, 0.062) * gauss(abs(x), 0.043, 0.039) * front * head_weight_value
        y_new -= 0.030 * brow
        z_shift += (0.014 if x > 0 else -0.022) * brow

        nose = gauss(x, 0.0, 0.020) * gauss(h, 0.435, 0.14) * front * head_weight_value
        y_new -= 0.030 * nose
        z_shift -= 0.006 * gauss(x, 0.0, 0.018) * gauss(h, 0.395, 0.08) * front * head_weight_value
        # A mild asymmetric jaw/cheek set avoids a mirrored mask without adding
        # ungrounded folklore marks or ornamental features.
        face_asym = gauss(h, 0.30, 0.19) * gauss(abs(x), 0.072, 0.052) * front * head_weight_value
        z_shift += (0.012 if x < 0 else -0.007) * face_asym
        x_new += (0.009 if x < 0 else -0.004) * face_asym

    z_new = (z - body_min) * vertical_scale + z_shift
    return Vector((x_new, y_new, z_new))


def warp_mesh(obj: bpy.types.Object, armature: bpy.types.Object, point_warp, group_index: int | None,
              face_bounds: tuple[float, float], body_min: float, vertical_scale: float) -> None:
    to_arm, from_arm = object_to_armature(armature, obj)
    for vertex in obj.data.vertices:
        point_arm = to_arm @ vertex.co
        weight = 1.0 if group_index is None else head_weight(vertex, group_index)
        vertex.co = from_arm @ point_warp(point_arm, weight, face_bounds, body_min, vertical_scale)
    obj.data.update()


def retarget_rest_bones(armature: bpy.types.Object, point_warp, face_bounds: tuple[float, float],
                        body_min: float, vertical_scale: float) -> None:
    bpy.context.view_layer.objects.active = armature
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.select_all(action="DESELECT")
    armature.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for bone in armature.data.edit_bones:
        original_head = bone.head.copy()
        original_tail = bone.tail.copy()
        bone.head = point_warp(original_head, 1.0 if bone.name == "Head" else 0.0,
                               face_bounds, body_min, vertical_scale)
        bone.tail = point_warp(original_tail, 1.0 if bone.name == "Head" else 0.0,
                               face_bounds, body_min, vertical_scale)
    bpy.ops.object.mode_set(mode="OBJECT")
    armature.select_set(False)


def recess_eyes(eyes: bpy.types.Object, armature: bpy.types.Object, face_bounds: tuple[float, float],
                body_min: float, vertical_scale: float) -> None:
    to_arm, from_arm = object_to_armature(armature, eyes)
    original = [to_arm @ vertex.co for vertex in eyes.data.vertices]
    warped = [warped_point(point, 1.0, face_bounds, body_min, vertical_scale) for point in original]
    for side in (-1, 1):
        indices = [i for i, point in enumerate(original) if (point.x < 0.0) == (side < 0)]
        if not indices:
            continue
        center = sum((warped[i] for i in indices), Vector()) / len(indices)
        for i in indices:
            relative = warped[i] - center
            # Reduce the polished eyeball read; leave enough surface for a heavy stare.
            warped[i] = center + Vector((relative.x * 0.82, relative.y * 0.76, relative.z * 0.82))
            warped[i].y += 0.010
    for vertex, point in zip(eyes.data.vertices, warped):
        vertex.co = from_arm @ point
    eyes.data.update()


def fit_mpfb_head(root: Path, armature: bpy.types.Object) -> tuple[bpy.types.Object, dict[str, float]]:
    """Retarget the local CC0 anatomical head study onto the UBC rig."""
    source = root / MPFB_HEAD_RELATIVE
    for relative in (MPFB_ASSETS_LICENSE_RELATIVE, MPFB_LICENSE_RELATIVE):
        if not (root / relative).is_file():
            raise FileNotFoundError(f"Missing MPFB provenance evidence: {root / relative}")
    if not source.is_file():
        raise FileNotFoundError(f"Missing local MPFB derived geometry: {source}")
    with bpy.data.libraries.load(str(source), link=False) as (available, loaded):
        if "TamaraAgeStudy" not in available.objects:
            raise RuntimeError(f"MPFB head study has no TamaraAgeStudy mesh: {source}")
        loaded.objects = ["TamaraAgeStudy"]
    donor = loaded.objects[0]
    if donor is None or donor.type != "MESH":
        raise RuntimeError(f"MPFB head study did not load as a mesh: {source}")
    bpy.context.scene.collection.objects.link(donor)
    donor.name = f"{VERSION}_MPFBHead"
    donor.data.name = f"{VERSION}_MPFBHeadMesh"

    to_arm, from_arm = object_to_armature(armature, donor)
    source_points = [to_arm @ vertex.co for vertex in donor.data.vertices]
    if not source_points:
        raise RuntimeError("MPFB study contains no candidate head geometry")
    top = max(point.z for point in source_points)
    skull = [point for point in source_points if point.z > top - 0.23]
    width = max(point.x for point in skull) - min(point.x for point in skull)
    depth = max(point.y for point in skull) - min(point.y for point in skull)
    x_scale = 0.22 / width
    y_scale = 0.235 / depth
    y_shift = 0.105 - max(point.y for point in skull) * y_scale
    z_scale = 1.10
    z_shift = HEIGHT_METRES - top * z_scale
    base_z = 1.24 * z_scale + z_shift

    for vertex, source_point in zip(donor.data.vertices, source_points):
        point = Vector((source_point.x * x_scale,
                        source_point.y * y_scale + y_shift,
                        source_point.z * z_scale + z_shift))
        # The MPFB source includes shoulders. Compress that lower surface into
        # a continuous neck column instead of deleting vertices into torn fins.
        neck_compression = smoothstep((1.44 - source_point.z) / 0.20)
        point.x *= 1.0 - 0.78 * neck_compression
        point.y = -0.01 + (point.y + 0.01) * (1.0 - 0.32 * neck_compression)
        # Keep the donor's real facial planes, then add a small original,
        # asymmetric gaunt set rather than repeating the UBC face offsets.
        face = smoothstep((-point.y - 0.015) / 0.075)
        h = clamp((point.z - base_z) / (HEIGHT_METRES - base_z))
        side = -1.0 if point.x < 0.0 else 1.0
        jaw = gauss(h, 0.22, 0.12)
        point.x *= 1.0 - 0.055 * jaw
        cheek = gauss(h, 0.39, 0.075) * gauss(abs(point.x), 0.074, 0.025) * face
        hollow = gauss(h, 0.32, 0.065) * gauss(abs(point.x), 0.066, 0.026) * face
        point.y -= 0.006 * cheek
        point.y += 0.006 * hollow
        orbit = gauss(h, 0.52, 0.065) * gauss(abs(point.x), 0.050, 0.026) * face
        brow = gauss(h, 0.59, 0.055) * gauss(abs(point.x), 0.046, 0.030) * face
        point.y += 0.004 * orbit
        point.y -= 0.005 * brow
        point.z += (-0.008 if side > 0.0 else 0.004) * brow
        point.x += (0.004 if side < 0.0 else -0.002) * gauss(h, 0.31, 0.10) * face
        vertex.co = from_arm @ point

    # A clean lower neck boundary sits inside the retained UBC neck, so it is
    # occluded by actual body geometry rather than exposing a jagged cap.
    bm = bmesh.new()
    bm.from_mesh(donor.data)
    for vertex in bm.verts:
        vertex.co = to_arm @ vertex.co
    bmesh.ops.bisect_plane(
        bm,
        geom=list(bm.verts) + list(bm.edges) + list(bm.faces),
        plane_co=(0.0, 0.0, base_z),
        plane_no=(0.0, 0.0, 1.0),
        clear_inner=True,
        dist=0.00001,
    )
    for vertex in bm.verts:
        vertex.co = from_arm @ vertex.co
    bm.to_mesh(donor.data)
    bm.free()
    donor.data.update()

    # Assign only existing deform bones; the jaw transitions into the neck and
    # collar instead of being rigidly attached to the head.
    head = donor.vertex_groups.new(name="Head")
    neck = donor.vertex_groups.new(name="neck_01")
    spine = donor.vertex_groups.new(name="spine_03")
    weights = []
    for vertex in donor.data.vertices:
        point = to_arm @ vertex.co
        head_weight_value = smoothstep((point.z - 1.965) / 0.085)
        neck_weight_value = (1.0 - head_weight_value) * smoothstep((point.z - 1.875) / 0.12)
        spine_weight_value = max(0.0, 1.0 - head_weight_value - neck_weight_value)
        total = head_weight_value + neck_weight_value + spine_weight_value
        for group, value in ((head, head_weight_value), (neck, neck_weight_value), (spine, spine_weight_value)):
            if value > 1e-5:
                group.add([vertex.index], value / total, "REPLACE")
        weights.append(total)
    if min(weights, default=0.0) < 0.999:
        raise RuntimeError("MPFB head rig weights are not normalized")
    donor_world = donor.matrix_world.copy()
    donor.parent = armature
    donor.matrix_world = donor_world
    modifier = donor.modifiers.new("Armature", "ARMATURE")
    modifier.object = armature
    donor.data.update()
    return donor, {
        "source_vertices": len(source_points),
        "source_faces": len(donor.data.polygons),
        "x_scale": x_scale,
        "y_scale": y_scale,
        "z_scale": z_scale,
        "target_width_m": 0.22,
        "target_depth_m": 0.235,
        "target_top_m": HEIGHT_METRES,
        "target_base_m": base_z,
    }


def remove_original_head(body: bpy.types.Object, armature: bpy.types.Object) -> int:
    """Replace only the old UBC head and let its neck support the donor."""
    group_indices = {group.name: group.index for group in body.vertex_groups}
    if "Head" not in group_indices:
        raise RuntimeError("UBC body is missing the Head deform group")
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.verts.ensure_lookup_table()
    removed = []
    for vertex in bm.verts:
        source_vertex = body.data.vertices[vertex.index]
        head_weight_value = head_weight(source_vertex, group_indices["Head"])
        if head_weight(source_vertex, group_indices["Head"]) > 0.08:
            removed.append(vertex)
    bmesh.ops.delete(bm, geom=removed, context="VERTS")
    bm.to_mesh(body.data)
    bm.free()
    body.data.update()
    if len(body.data.vertices) == 0 or len(body.data.polygons) == 0:
        raise RuntimeError("Removing the UBC head/neck shell removed the body")
    return len(removed)


def gaunt_limbs(body: bpy.types.Object, armature: bpy.types.Object) -> dict[str, int]:
    """Reduce the UBC arm mass and make its existing finger joints readable."""
    group_indices = {group.name: group.index for group in body.vertex_groups}
    to_arm, from_arm = object_to_armature(armature, body)
    arm_groups = {}
    for side in ("l", "r"):
        for segment in ("upperarm", "lowerarm"):
            name = f"{segment}_{side}"
            if name not in group_indices:
                raise RuntimeError(f"UBC body is missing {name}")
            bone = armature.data.bones.get(name)
            if bone is None:
                raise RuntimeError(f"UBC rig is missing {name}")
            arm_groups[(segment, side)] = (group_indices[name], bone.head_local.copy(), bone.tail_local.copy())

    finger_joints = []
    for side in ("l", "r"):
        for digit in ("index", "middle", "ring", "pinky", "thumb"):
            for segment in (2, 3):
                name = f"{digit}_{segment:02d}_{side}"
                bone = armature.data.bones.get(name)
                if name not in group_indices or bone is None:
                    raise RuntimeError(f"UBC finger joint is missing {name}")
                finger_joints.append((name, group_indices[name], bone.head_local.copy(), bone.tail_local.copy()))

    transformed = 0
    for vertex in body.data.vertices:
        point = to_arm @ vertex.co
        arm_weights = {}
        for (segment, side), (group_index, _, _) in arm_groups.items():
            arm_weights[(segment, side)] = head_weight(vertex, group_index)
        side = "l" if arm_weights[("upperarm", "l")] + arm_weights[("lowerarm", "l")] >= \
                     arm_weights[("upperarm", "r")] + arm_weights[("lowerarm", "r")] else "r"
        upper_weight = arm_weights[("upperarm", side)]
        lower_weight = arm_weights[("lowerarm", side)]
        if upper_weight + lower_weight > 0.05:
            contributions = []
            for segment, weight in (("upperarm", upper_weight), ("lowerarm", lower_weight)):
                if weight <= 0.0:
                    continue
                _, head_point, tail_point = arm_groups[(segment, side)]
                axis = tail_point - head_point
                length_squared = axis.length_squared
                if length_squared <= 1e-8:
                    continue
                t = clamp((point - head_point).dot(axis) / length_squared)
                contributions.append((head_point + axis * t, weight,
                                      0.77 if segment == "upperarm" else 0.70))
            total = sum(weight for _, weight, _ in contributions)
            if total > 0.0:
                center = sum((origin * weight for origin, weight, _ in contributions), Vector()) / total
                factor = 1.0 - sum((1.0 - scale) * weight for _, weight, scale in contributions) / total
                point = center + (point - center) * factor

            elbow = armature.data.bones[f"lowerarm_{side}"].head_local
            elbow_weight = clamp(upper_weight + lower_weight)
            elbow_field = gauss((point - elbow).length, 0.0, 0.024) * elbow_weight
            if elbow_field > 1e-4:
                axis_bone = armature.data.bones[f"lowerarm_{side}"]
                axis = (axis_bone.tail_local - axis_bone.head_local).normalized()
                radial = point - (elbow + axis * (point - elbow).dot(axis))
                point += radial * (0.10 * elbow_field)
            transformed += 1

        for _, group_index, joint, tail in finger_joints:
            weight = head_weight(vertex, group_index)
            if weight < 0.12:
                continue
            axis = tail - joint
            if axis.length_squared <= 1e-8:
                continue
            axis.normalize()
            offset = point - joint
            along = offset.dot(axis)
            if abs(along) > 0.014:
                continue
            radial = offset - axis * along
            if radial.length_squared <= 1e-8:
                continue
            field = gauss(along, 0.0, 0.009) * smoothstep((radial.length - 0.001) / 0.003)
            point += radial * (0.18 * field * weight)

        vertex.co = from_arm @ point
    body.data.update()
    return {"slimmed_arm_vertices": transformed, "finger_joint_bones": len(finger_joints)}


def position_eyes_for_donor(eyes: bpy.types.Object, armature: bpy.types.Object) -> None:
    """Place the existing UBC eye surfaces behind the donor's lids."""
    to_arm, from_arm = object_to_armature(armature, eyes)
    by_side = {-1: [], 1: []}
    for vertex in eyes.data.vertices:
        point = to_arm @ vertex.co
        by_side[-1 if point.x < 0.0 else 1].append((vertex, point))
    for side, vertices in by_side.items():
        if not vertices:
            raise RuntimeError(f"UBC eye mesh has no geometry on side {side}")
        center = sum((point for _, point in vertices), Vector()) / len(vertices)
        target = Vector((side * 0.052, -0.081, 2.163))
        for vertex, point in vertices:
            relative = point - center
            fitted = target + Vector((relative.x * 0.72, relative.y * 0.52, relative.z * 0.50))
            vertex.co = from_arm @ fitted
    eyes.data.update()


def orient_preview_bone(armature: bpy.types.Object, bone_name: str, desired_direction: Vector) -> None:
    """Set one preview-only bone direction in armature space, keeping its head."""
    rest_bone = armature.data.bones[bone_name]
    pose_bone = armature.pose.bones[bone_name]
    rest_direction = (rest_bone.tail_local - rest_bone.head_local).normalized()
    q_delta = rest_direction.rotation_difference(desired_direction.normalized())
    q_target = q_delta @ rest_bone.matrix_local.to_quaternion()
    target_matrix = q_target.to_matrix().to_4x4()
    target_matrix.translation = Vector(pose_bone.head)
    pose_bone.matrix = target_matrix
    bpy.context.view_layer.update()


def pose_for_previews(armature: bpy.types.Object) -> None:
    """A low-key reach and a relaxed hanging hand, used only while rendering."""
    # Right arm bends forward across the lower chest; left arm stays visibly off-body.
    for name, direction in (
        ("upperarm_r", Vector((0.12, -0.43, -0.89))),
        ("lowerarm_r", Vector((0.34, -0.50, -0.80))),
        ("hand_r", Vector((0.17, -0.22, -0.96))),
        ("upperarm_l", Vector((0.48, -0.03, -0.88))),
        ("lowerarm_l", Vector((0.24, -0.11, -0.96))),
        ("hand_l", Vector((0.02, -0.12, -0.99))),
    ):
        orient_preview_bone(armature, name, direction)
    bpy.context.view_layer.update()


def reset_preview_pose(armature: bpy.types.Object) -> None:
    for pose_bone in armature.pose.bones:
        pose_bone.rotation_mode = "QUATERNION"
        pose_bone.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pose_bone.location = (0.0, 0.0, 0.0)
        pose_bone.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()


def material_and_scene(root: Path, armature: bpy.types.Object, body: bpy.types.Object,
                       eyes: bpy.types.Object, brows: bpy.types.Object, donor: bpy.types.Object,
                       donor_fit: dict[str, float], removed_head_vertices: int,
                       limb_stats: dict[str, int]) -> None:
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 1100
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.world.color = (0.035, 0.035, 0.035)
    scene.display.shading.light = "STUDIO"
    scene.display.shading.studio_light = "paint.sl"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.background_type = "WORLD"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.display.shading.cavity_type = "WORLD"
    scene.display.shading.cavity_ridge_factor = 1.2
    scene.display.shading.cavity_valley_factor = 1.5
    scene.frame_set(1)
    set_neutral_clay([body, eyes, brows, donor])
    brows.hide_render = True
    scene["source_eyebrows_hidden_for_anatomy_preview"] = True

    # Store the source grant on the derived scene, not on any upstream object/file.
    scene["candidate_version"] = VERSION
    scene["candidate_status"] = "derived anatomy study; no runtime export, LODs, clips, or materials"
    scene["source_asset"] = str(SOURCE_RELATIVE)
    scene["source_license"] = "CC0-1.0; Quaternius Universal Base Characters Standard"
    scene["source_archive_sha256"] = UBC_ARCHIVE_SHA256
    scene["source_license_evidence"] = "assets/source/blender/characters/Quaternius_CC0_License.txt"
    scene["head_source"] = str(MPFB_HEAD_RELATIVE)
    scene["head_source_sha256"] = sha256(root / MPFB_HEAD_RELATIVE)
    scene["head_source_license"] = "MPFB generated geometry; CC0; local evidence in aged-head-study/MPFB-LICENSE*.md"
    scene["head_source_assets_license_sha256"] = sha256(root / MPFB_ASSETS_LICENSE_RELATIVE)
    scene["head_source_code_license_sha256"] = sha256(root / MPFB_LICENSE_RELATIVE)
    scene["head_transfer"] = "derived MPFB face/neck retargeted to existing Head/neck_01/spine_03 weights"
    scene["head_fit"] = str(donor_fit)
    scene["original_head_vertices_removed"] = removed_head_vertices
    scene["gaunt_limb_adjustment"] = str(limb_stats)
    scene["runtime_exported"] = False
    scene["clips_created"] = False
    scene["vertex_weights_preserved"] = True
    scene["retargeted_rest_bones"] = len(armature.data.bones)

    for obj in list(scene.objects):
        if obj.type in {"CAMERA", "LIGHT"}:
            bpy.data.objects.remove(obj, do_unlink=True)

    cam_data = bpy.data.cameras.new(f"{VERSION}_Camera")
    camera = bpy.data.objects.new(f"{VERSION}_Camera", cam_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = "ORTHO"

    source_dir = Path(__file__).resolve().parent
    pose_for_previews(armature)
    preview_jobs = (
        ("wholebody", Vector((0.02, 0.00, 1.175)), Vector((0.16, -5.0, 0.05)), 3.34, 4 / 3),
        ("face", Vector((0.00, 0.00, 2.10)), Vector((0.42, -2.6, 0.10)), 0.88, 4 / 3),
        ("hand", armature.matrix_world @ ((Vector(armature.pose.bones["middle_02_l"].head)
                                             + Vector(armature.pose.bones["middle_02_l"].tail)) * 0.5),
         Vector((0.72, -1.45, 0.26)), 0.56, 4 / 3),
    )
    for name, target, offset, scale, aspect in preview_jobs:
        camera.location = target + offset
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera.data.ortho_scale = scale
        scene.render.resolution_x = 1440
        scene.render.resolution_y = int(1440 / aspect)
        scene.render.filepath = str(source_dir / f"{VERSION}_{name}.png")
        bpy.ops.render.render(write_still=True)

    # Keep the .blend as an unposed source mesh/rig; the preview reach is not a clip.
    reset_preview_pose(armature)
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 1100
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.ops.wm.save_as_mainfile(filepath=str(source_dir / f"{VERSION}.blend"))


def main() -> None:
    root = project_root()
    source = root / SOURCE_RELATIVE
    license_file = root / "assets/source/blender/characters/Quaternius_CC0_License.txt"
    if not source.is_file():
        raise FileNotFoundError(
            f"Missing local licensed source: {source}. No network fetch is performed by this producer."
        )
    if not license_file.is_file():
        raise FileNotFoundError(f"Missing local CC0 evidence: {license_file}")
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for datablocks in (bpy.data.meshes, bpy.data.curves, bpy.data.materials, bpy.data.actions,
                       bpy.data.images, bpy.data.armatures):
        for datablock in list(datablocks):
            if datablock.users == 0:
                datablocks.remove(datablock)

    armature, body, eyes, brows = import_character(source)
    if any(min(obj.scale) <= 0.0 for obj in (armature, body, eyes, brows)):
        raise RuntimeError("Imported UBC objects must have finite positive scales")
    arm_world = armature.matrix_world.copy()
    for obj in (body, eyes, brows):
        if (arm_world.inverted() @ obj.matrix_world).to_scale().x <= 0.0:
            raise RuntimeError(f"Unexpected object transform on {obj.name}")

    group_index, head_min, head_max, body_min, vertical_scale = calculate_form(body)
    face_bounds = (head_min, head_max)
    group_names = tuple(group.name for group in body.vertex_groups)
    counts = {
        "body_vertices": len(body.data.vertices),
        "body_triangles": sum(len(poly.vertices) - 2 for poly in body.data.polygons),
        "eye_vertices": len(eyes.data.vertices),
        "brow_vertices": len(brows.data.vertices),
        "bones": len(armature.data.bones),
    }
    expected_fingers = {
        f"{digit}_{segment:02d}_{side}"
        for side in ("l", "r")
        for digit in ("index", "middle", "ring", "pinky", "thumb")
        for segment in (1, 2, 3)
    }
    missing_fingers = expected_fingers - set(armature.data.bones.keys())
    if missing_fingers:
        raise RuntimeError(f"UBC finger joint set incomplete: {sorted(missing_fingers)}")

    def point_warp(point: Vector, head_weight_value: float = 0.0,
                   _face_bounds=face_bounds, _body_min=body_min, _vertical_scale=vertical_scale):
        return warped_point(point, head_weight_value, _face_bounds, _body_min, _vertical_scale)

    # Apply the same deterministic map to weighted geometry and the rest rig.
    warp_mesh(body, armature, point_warp, group_index, face_bounds, body_min, vertical_scale)
    warp_mesh(brows, armature, point_warp, None, face_bounds, body_min, vertical_scale)
    recess_eyes(eyes, armature, face_bounds, body_min, vertical_scale)
    retarget_rest_bones(armature, point_warp, face_bounds, body_min, vertical_scale)
    limb_stats = gaunt_limbs(body, armature)
    donor, donor_fit = fit_mpfb_head(root, armature)
    removed_head_vertices = remove_original_head(body, armature)
    position_eyes_for_donor(eyes, armature)

    if tuple(group.name for group in body.vertex_groups) != group_names:
        raise RuntimeError("Body vertex groups changed during geometry deformation")
    if (len(body.data.vertices) != counts["body_vertices"] - removed_head_vertices
            or len(body.data.polygons) == 0 or len(donor.data.polygons) == 0):
        raise RuntimeError("Head transfer changed more UBC body topology than its selected cut")
    if len(armature.data.bones) != counts["bones"]:
        raise RuntimeError("Retarget unexpectedly changed the UBC skeleton")
    for obj in (armature, body, eyes, brows, donor):
        if any(not math.isfinite(value) for value in obj.scale) or min(obj.scale) <= 0.0:
            raise RuntimeError(f"Non-finite or non-positive object scale on {obj.name}")

    scene = bpy.context.scene
    scene["source_model_sha256"] = sha256(source)
    scene["source_license_text_sha256"] = sha256(license_file)
    scene["body_vertices_before_head_cut"] = counts["body_vertices"]
    scene["body_vertices_after_head_cut"] = len(body.data.vertices)
    scene["body_triangles_after_head_cut"] = sum(len(poly.vertices) - 2 for poly in body.data.polygons)
    scene["head_weight_group"] = "Head"
    scene["head_transfer_vertex_weights"] = "normalized across existing Head/neck_01/spine_03 groups"
    material_and_scene(root, armature, body, eyes, brows, donor, donor_fit,
                       removed_head_vertices, limb_stats)
    print(
        f"{VERSION}: source={source} license=CC0-1.0 archive_sha256={UBC_ARCHIVE_SHA256} "
        f"body={counts['body_vertices']}v/{counts['body_triangles']}t eyes={counts['eye_vertices']}v "
        f"brows={counts['brow_vertices']}v bones={counts['bones']} "
        f"head={len(donor.data.vertices)}v/{len(donor.data.polygons)}f "
        f"removed_original_head={removed_head_vertices}v body_after={len(body.data.vertices)}v "
        f"head_fit={donor_fit} limb={limb_stats} height={HEIGHT_METRES:.2f}m "
        "weights=retargeted rest_bones=warped outputs=blend+wholebody/face/hand_matte_previews only"
    )


if __name__ == "__main__":
    main()
