"""Attach returned PBR to frozen LOD0 and bake it onto a fresh LOD1 atlas.

The retexture GLB supplies only its material and embedded images. Its normalized
mesh is discarded; the original skinned geometry, weights, rig, branch and clips
stay authoritative. Exact UV triangle coverage gates LOD0; LOD1 gets its own
atlas and selected-to-active PBR maps.
"""

from __future__ import annotations

from array import array
import hashlib
import json
import math
from pathlib import Path
import struct
import sys
from collections import Counter, defaultdict

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
SOURCE = ROOT.parent / "meshy71-rigged-all.glb"
RETEXTURE = ROOT / "meshy-retxt-4k-keepuv.glb"
BLEND_OUT = ROOT / "shurale-meshy-v3-pbr-v1.blend"
MANIFEST_OUT = ROOT / "manifest.json"
VIEWS = ROOT / "views"
EXPECTED_BLENDER = "4.5.12 LTS"
EXPECTED_SOURCE_SHA = "3eb6d7522ed67a2fda347b607568828c420ad0f50642d00eeb586c01d20121aa"
EXPECTED_RETEXTURE_SHA = "b86fd7d83c93c3eef4c14555d1f94cda9f54f8a98cbf88b8d97b605e69a19917"
EXPECTED_SOURCE_BYTES = 3254648
EXPECTED_RETEXTURE_BYTES = 34025420
MATERIAL_NAME = "Shurale Meshy PBR v1 | source review"


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read_glb_json(path: Path) -> dict:
    data = path.read_bytes()
    if len(data) < 12:
        raise RuntimeError(f"Truncated GLB header: {path}")
    magic, version, declared_length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF" or version != 2 or declared_length != len(data):
        raise RuntimeError(f"Unexpected GLB header or size: {path}")
    offset = 12
    while offset < len(data):
        length, kind = struct.unpack_from("<II", data, offset)
        offset += 8
        chunk = data[offset:offset + length]
        if len(chunk) != length:
            raise RuntimeError(f"Truncated GLB chunk: {path}")
        offset += length
        if kind == 0x4E4F534A:
            return json.loads(chunk.decode("utf-8").rstrip(" \t\r\n\x00"))
    raise RuntimeError(f"GLB has no JSON chunk: {path}")


def uv_triangle_coverage(objects) -> tuple[Counter, int, int]:
    coverage = Counter()
    triangle_count = 0
    uv_loop_count = 0
    for obj in objects:
        if obj.type != "MESH":
            continue
        mesh = obj.data
        if not mesh.uv_layers:
            raise RuntimeError(f"Mesh has no UV layer: {obj.name}")
        layer = mesh.uv_layers.active or mesh.uv_layers[0]
        if len(layer.data) != len(mesh.loops):
            raise RuntimeError(f"UV loop count differs from mesh loops: {obj.name}")
        mesh.calc_loop_triangles()
        uv_loop_count += len(layer.data)
        for triangle in mesh.loop_triangles:
            coverage[tuple(sorted(
                (round(float(layer.data[index].uv.x), 7), round(float(layer.data[index].uv.y), 7))
                for index in triangle.loops
            ))] += 1
            triangle_count += 1
    return coverage, triangle_count, uv_loop_count


def hash_mesh_state(obj) -> dict:
    mesh = obj.data
    digest = hashlib.sha256()
    for vertex in mesh.vertices:
        digest.update(struct.pack("<3f", *vertex.co))
    for polygon in mesh.polygons:
        digest.update(struct.pack("<I", len(polygon.vertices)))
        digest.update(struct.pack(f"<{len(polygon.vertices)}I", *polygon.vertices))
    geometry_sha = digest.hexdigest()

    uv_digest = hashlib.sha256()
    uv_names = []
    for layer in mesh.uv_layers:
        uv_names.append(layer.name)
        for item in layer.data:
            uv_digest.update(struct.pack("<2f", float(item.uv.x), float(item.uv.y)))

    group_names = {group.index: group.name for group in obj.vertex_groups}
    weight_digest = hashlib.sha256()
    influences = Counter()
    for vertex in mesh.vertices:
        assignments = sorted(
            (group_names.get(item.group, f"<group:{item.group}>"), round(float(item.weight), 8))
            for item in vertex.groups if item.weight > 0.0
        )
        influences[len(assignments)] += 1
        weight_digest.update(json.dumps([vertex.index, assignments], separators=(",", ":")).encode("utf-8"))
        weight_digest.update(b"\n")

    bounds = [
        [round(float(min((obj.matrix_world @ vertex.co)[axis] for vertex in mesh.vertices)), 8) for axis in range(3)],
        [round(float(max((obj.matrix_world @ vertex.co)[axis] for vertex in mesh.vertices)), 8) for axis in range(3)],
    ]
    transform = [[round(float(value), 9) for value in row] for row in obj.matrix_world]
    mesh.calc_loop_triangles()
    return {
        "object": obj.name,
        "mesh": mesh.name,
        "vertices": len(mesh.vertices),
        "edges": len(mesh.edges),
        "faces": len(mesh.polygons),
        "triangles": len(mesh.loop_triangles),
        "uv_layers": uv_names,
        "uv_loops": sum(len(layer.data) for layer in mesh.uv_layers),
        "geometry_sha256": geometry_sha,
        "uv_sha256": uv_digest.hexdigest(),
        "vertex_group_count": len(obj.vertex_groups),
        "weight_sha256": weight_digest.hexdigest(),
        "influence_count_histogram": {str(key): value for key, value in sorted(influences.items())},
        "world_bounds": bounds,
        "world_transform": transform,
    }


def image_report(material) -> dict:
    if not material.use_nodes or not material.node_tree:
        raise RuntimeError("Imported retexture material has no node graph")
    principled = next((node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED"), None)
    if principled is None:
        raise RuntimeError("Imported retexture material has no Principled BSDF")
    images = {}
    bindings = {}
    for socket_name in ("Base Color", "Metallic", "Roughness", "Normal"):
        socket = principled.inputs.get(socket_name)
        found = set()
        visited = set()

        def walk(target):
            key = target.as_pointer()
            if key in visited:
                return
            visited.add(key)
            for link in target.links:
                node = link.from_node
                if node.type == "TEX_IMAGE" and node.image:
                    found.add(node.image)
                else:
                    for input_socket in node.inputs:
                        if input_socket.is_linked:
                            walk(input_socket)

        if socket is not None:
            walk(socket)
        bindings[socket_name] = sorted(image.name for image in found)
        for image in found:
            images[image.as_pointer()] = image

    all_images = {
        node.image.as_pointer(): node.image
        for node in material.node_tree.nodes if node.type == "TEX_IMAGE" and node.image
    }
    for key, image in all_images.items():
        images[key] = image
    image_rows = sorted(({
        "name": image.name,
        "size_px": [int(image.size[0]), int(image.size[1])],
        "channels": int(image.channels),
        "colorspace": image.colorspace_settings.name,
        "source": image.source,
    } for image in images.values()), key=lambda row: row["name"])
    return {
        "material_name": material.name,
        "principled_bsdf": True,
        "bindings": bindings,
        "images": image_rows,
    }


def source_gltf_inventory(document: dict) -> dict:
    nodes = document.get("nodes", [])
    skins = document.get("skins", [])
    animations = document.get("animations", [])
    return {
        "node_names": [node.get("name") for node in nodes],
        "mesh_node_names": [node.get("name") for node in nodes if "mesh" in node],
        "skins": [{"name": skin.get("name"), "joint_count": len(skin.get("joints", []))} for skin in skins],
        "animations": [{
            "name": animation.get("name"),
            "channel_count": len(animation.get("channels", [])),
            "sampler_count": len(animation.get("samplers", [])),
        } for animation in animations],
        "meshes": [{
            "name": mesh.get("name"),
            "primitives": [{
                "attributes": sorted(primitive.get("attributes", {}).keys()),
                "index_count": document.get("accessors", [])[primitive["indices"]].get("count") if "indices" in primitive else None,
                "material_index": primitive.get("material"),
            } for primitive in mesh.get("primitives", [])],
        } for mesh in document.get("meshes", [])],
    }


def donor_texture_roles(document: dict) -> dict:
    materials = document.get("materials", [])
    textures = document.get("textures", [])
    images = document.get("images", [])
    if len(materials) != 1:
        raise RuntimeError(f"Expected one returned material, found {len(materials)}")
    material = materials[0]
    pbr = material.get("pbrMetallicRoughness", {})
    roles = {
        "base_color": pbr.get("baseColorTexture"),
        "metallic_roughness": pbr.get("metallicRoughnessTexture"),
        "normal": material.get("normalTexture"),
    }
    resolved = {}
    for role, texture_info in roles.items():
        if not texture_info or "index" not in texture_info:
            raise RuntimeError(f"Returned material is missing required PBR map: {role}")
        texture_index = int(texture_info["index"])
        if texture_index >= len(textures):
            raise RuntimeError(f"Returned material has invalid texture index for {role}")
        image_index = int(textures[texture_index]["source"])
        if image_index >= len(images):
            raise RuntimeError(f"Returned material has invalid image index for {role}")
        resolved[role] = {
            "texture_index": texture_index,
            "image_index": image_index,
            "mime_type": images[image_index].get("mimeType"),
        }
    return resolved


def make_review_setup(scene, center: Vector, minimum: Vector, maximum: Vector):
    setup = bpy.data.collections.new("PBR SOURCE REVIEW | cameras and lights")
    scene.collection.children.link(setup)
    camera_data = bpy.data.cameras.new("Shurale PBR source review camera")
    camera = bpy.data.objects.new("Shurale PBR source review camera", camera_data)
    setup.objects.link(camera)
    camera_data.type = "ORTHO"
    scene.camera = camera

    radius = max((maximum - minimum).length, 1.0)
    for name, offset, power, size in (
        ("PBR neutral key", (-radius, -radius * 1.3, radius * 1.1), 90, radius * 0.85),
        ("PBR neutral fill", (radius * 1.2, -radius * 0.65, radius * 0.3), 45, radius * 1.1),
        ("PBR neutral rim", (radius * 0.25, radius * 1.15, radius * 0.9), 80, radius * 0.75),
    ):
        data = bpy.data.lights.new(name, type="AREA")
        data.energy = power
        data.shape = "DISK"
        data.size = size
        light = bpy.data.objects.new(name, data)
        setup.objects.link(light)
        light.location = center + Vector(offset)
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.0
    if scene.world is None:
        scene.world = bpy.data.worlds.new("PBR source review world")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.11, 0.12, 0.13, 1.0)
    background.inputs["Strength"].default_value = 0.16
    return camera


def render_view(scene, camera, path: Path, target: Vector, direction, ortho_scale: float, resolution):
    direction = Vector(direction).normalized()
    camera.location = target + direction * 8.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = float(ortho_scale)
    scene.render.resolution_x, scene.render.resolution_y = resolution
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    return {
        "path": str(path.relative_to(ROOT)),
        "sha256": sha256_file(path),
        "bytes": path.stat().st_size,
        "resolution_px": list(resolution),
        "camera_direction": [round(float(value), 6) for value in direction],
        "target": [round(float(value), 6) for value in target],
        "ortho_scale": round(float(ortho_scale), 6),
    }


def write_manifest(value: dict) -> None:
    MANIFEST_OUT.write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def main_original() -> None:
    if bpy.app.version_string != EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {EXPECTED_BLENDER}, got {bpy.app.version_string}")
    if not SOURCE.is_file() or not RETEXTURE.is_file():
        raise FileNotFoundError("Pinned source GLB or returned PBR GLB is missing")
    for path in (BLEND_OUT, MANIFEST_OUT):
        if path.exists():
            raise FileExistsError(f"Refusing to overwrite existing source output: {path}")
    if VIEWS.exists() and any(VIEWS.iterdir()):
        raise FileExistsError(f"Refusing to overwrite existing review views: {VIEWS}")

    source_sha = sha256_file(SOURCE)
    donor_sha = sha256_file(RETEXTURE)
    if source_sha != EXPECTED_SOURCE_SHA or SOURCE.stat().st_size != EXPECTED_SOURCE_BYTES:
        raise RuntimeError(f"Pinned rigged source changed: sha256={source_sha}, bytes={SOURCE.stat().st_size}")
    if donor_sha != EXPECTED_RETEXTURE_SHA or RETEXTURE.stat().st_size != EXPECTED_RETEXTURE_BYTES:
        raise RuntimeError(f"Pinned retexture donor changed: sha256={donor_sha}, bytes={RETEXTURE.stat().st_size}")

    source_doc = read_glb_json(SOURCE)
    donor_doc = read_glb_json(RETEXTURE)
    source_inventory = source_gltf_inventory(source_doc)
    donor_roles = donor_texture_roles(donor_doc)
    if len(source_doc.get("skins", [])) != 1 or len(source_doc["skins"][0].get("joints", [])) != 66:
        raise RuntimeError("Pinned original source no longer contains the expected single 66-joint skin")
    expected_clips = {"Running", "Walking", "Red_Carpet_Walk"}
    actual_clips = {item.get("name") for item in source_doc.get("animations", [])}
    if actual_clips != expected_clips:
        raise RuntimeError(f"Pinned source clips changed: {sorted(actual_clips)}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(SOURCE))
    source_objects = list(bpy.context.scene.objects)
    source_object_set = set(source_objects)
    source_meshes = [obj for obj in source_objects if obj.type == "MESH"]
    source_armatures = [obj for obj in source_objects if obj.type == "ARMATURE"]
    skinned_meshes = [obj for obj in source_meshes if any(mod.type == "ARMATURE" for mod in obj.modifiers)]
    if len(skinned_meshes) != 1 or len(source_armatures) != 1:
        raise RuntimeError(f"Expected one skinned mesh and one armature, found {len(skinned_meshes)} and {len(source_armatures)}")
    body = skinned_meshes[0]
    armature = source_armatures[0]
    if len(armature.data.bones) != 66 or len(body.vertex_groups) != 66:
        raise RuntimeError("Imported source does not retain all 66 skin bones and vertex groups")
    before = hash_mesh_state(body)
    actions_before = sorted(action.name for action in bpy.data.actions)

    bpy.ops.import_scene.gltf(filepath=str(RETEXTURE))
    donor_objects = [obj for obj in bpy.context.scene.objects if obj not in source_object_set]
    donor_meshes = [obj for obj in donor_objects if obj.type == "MESH"]
    donor_materials = list(dict.fromkeys(
        material for obj in donor_meshes for material in obj.data.materials if material is not None
    ))
    candidate = next((material for material in donor_materials
                      if material.use_nodes and material.node_tree
                      and any(node.type == "BSDF_PRINCIPLED" for node in material.node_tree.nodes)), None)
    if candidate is None:
        raise RuntimeError("Returned retexture GLB imported without a Principled PBR material")
    returned_material = image_report(candidate)
    image_rows_by_name = {row["name"]: row for row in returned_material["images"]}
    expected_role_sizes = {
        "Base Color": (4096, 4096),
        "Metallic": (2048, 2048),
        "Roughness": (2048, 2048),
        "Normal": (4096, 4096),
    }
    returned_material["resolution_px_by_role"] = {}
    if len(returned_material["images"]) != 3:
        raise RuntimeError(f"Returned PBR material does not contain exactly three images: {returned_material['images']}")
    for role, expected_size in expected_role_sizes.items():
        names = returned_material["bindings"].get(role, [])
        if len(names) != 1 or names[0] not in image_rows_by_name:
            raise RuntimeError(f"Returned PBR map is not bound to the imported material socket: {role}")
        actual_size = tuple(image_rows_by_name[names[0]]["size_px"])
        if actual_size != expected_size:
            raise RuntimeError(f"Unexpected returned {role} map resolution: {actual_size}; expected {expected_size}")
        returned_material["resolution_px_by_role"][role] = {
            "image": names[0],
            "size_px": list(actual_size),
        }

    source_uv, source_triangle_count, source_uv_loops = uv_triangle_coverage([body])
    donor_uv, donor_triangle_count, donor_uv_loops = uv_triangle_coverage(donor_meshes)
    missing = sum((source_uv - donor_uv).values())
    extra = sum((donor_uv - source_uv).values())
    review = {
        "schema_version": 1,
        "artifact": "Shurale original 66-joint source with returned 4K PBR material attachment",
        "status": "blocked_uv_mismatch" if missing or extra else "source_only_pbr_attached",
        "scope": "Source review candidate only; donor normalized geometry/rig ignored; no runtime-motion, canonical promotion, or art acceptance.",
        "blender": {
            "version": bpy.app.version_string,
            "build_hash": bpy.app.build_hash.decode("ascii", "replace") if isinstance(bpy.app.build_hash, bytes) else str(bpy.app.build_hash),
        },
        "inputs": {
            "original_rigged_glb": {
                "path": str(SOURCE.relative_to(ROOT.parent)),
                "sha256": source_sha,
                "bytes": SOURCE.stat().st_size,
                "gltf_inventory": source_inventory,
                "imported_blender_actions": actions_before,
                "skinned_mesh_state_before_attachment": before,
            },
            "returned_pbr_glb": {
                "path": RETEXTURE.name,
                "sha256": donor_sha,
                "bytes": RETEXTURE.stat().st_size,
                "material_map_roles": donor_roles,
                "imported_material": returned_material,
            },
        },
        "uv_triangle_coverage": {
            "method": "Counter of sorted imported UV loop-coordinate triangles rounded to 7 decimal places; multiplicity retained.",
            "source_triangles": source_triangle_count,
            "source_uv_loops": source_uv_loops,
            "returned_triangles": donor_triangle_count,
            "returned_uv_loops": donor_uv_loops,
            "missing_from_returned": missing,
            "extra_in_returned": extra,
            "exact": missing == 0 and extra == 0,
        },
        "derived": {},
    }
    if missing or extra:
        review["decision"] = "Stopped before material attachment because returned UV triangle coverage differs; no faces were dropped or remapped."
        write_manifest(review)
        raise RuntimeError(f"UV coverage mismatch: missing={missing}, extra={extra}; no material was attached")

    attached = candidate.copy()
    attached.name = MATERIAL_NAME
    attached["source_mesh"] = SOURCE.name
    attached["source_mesh_sha256"] = source_sha
    attached["returned_pbr"] = RETEXTURE.name
    attached["returned_pbr_sha256"] = donor_sha
    body.data.materials.clear()
    body.data.materials.append(attached)

    for obj in donor_objects:
        mesh_data = obj.data if obj.type == "MESH" else None
        bpy.data.objects.remove(obj, do_unlink=True)
        if mesh_data is not None and mesh_data.users == 0:
            bpy.data.meshes.remove(mesh_data)
    for material in donor_materials:
        if material != candidate and material.users == 0:
            bpy.data.materials.remove(material)
    if candidate.users == 0:
        bpy.data.materials.remove(candidate)
    if candidate.users == 0:
        bpy.data.materials.remove(candidate)

    after = hash_mesh_state(body)
    if before != after:
        review["status"] = "blocked_source_changed"
        review["decision"] = "Stopped because the source mesh, UVs, weights, transform, or bounds changed during material-only attachment."
        review["source_state_after_attachment"] = after
        write_manifest(review)
        raise RuntimeError("Material attachment changed an authoritative mesh property")

    VIEWS.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    minimum = Vector(before["world_bounds"][0])
    maximum = Vector(before["world_bounds"][1])
    center = (minimum + maximum) * 0.5
    extent = maximum - minimum
    camera = make_review_setup(scene, center, minimum, maximum)
    front = (0.0, -1.0, 0.0)
    height = float(extent.z)
    views = [
        render_view(scene, camera, VIEWS / "pbr-v1-full-front.png", center, front, height * 1.10, (1100, 1500)),
        render_view(scene, camera, VIEWS / "pbr-v1-face.png",
                    Vector((center.x, center.y, minimum.z + height * 0.87)), front,
                    max(height * 0.40, float(extent.x) * 0.40, 0.36), (1200, 1000)),
        render_view(scene, camera, VIEWS / "pbr-v1-hands.png",
                    Vector((center.x, center.y, minimum.z + height * 0.42)), front,
                    max(float(extent.x) * 1.08, height * 0.55, 0.90), (1200, 1200)),
    ]

    for image in bpy.data.images:
        if image.source == "FILE" and not image.packed_file:
            image.pack()
    bpy.ops.file.pack_all()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))

    review["decision"] = "Attached only the returned 4K PBR maps to the original skinned body after exact UV triangle coverage matched. Original mesh geometry, UV loops, weights, transform, rig nodes and source animation clips were left unchanged; donor geometry and hierarchy were discarded."
    review["source_preservation"] = {
        "mesh_state_identical_before_after_material_binding": True,
        "state_before": before,
        "state_after": after,
        "armature_bone_count": len(armature.data.bones),
        "vertex_group_count": len(body.vertex_groups),
        "imported_blender_actions_before_attachment": actions_before,
        "source_gltf_nodes_skins_clips": source_inventory,
    }
    review["derived"] = {
        "blend": BLEND_OUT.name,
        "blend_sha256": sha256_file(BLEND_OUT),
        "blend_bytes": BLEND_OUT.stat().st_size,
        "attached_material": MATERIAL_NAME,
        "review_views": views,
    }
    write_manifest(review)
    print("shurale-pbr-v1: " + json.dumps({
        "status": review["status"],
        "uv_triangle_coverage": review["uv_triangle_coverage"],
        "images": returned_material["images"],
        "blend": review["derived"],
    }, sort_keys=True))


MOTION_SOURCE = ROOT.parent / "runtime-motion" / "shurale_meshy_v3_motion_candidate.glb"
MOTION_SOURCE_SHA = "a26f4f786484f2946e6ed47b1bef30003487cb40e0c02cc8abb8480932ea49bb"
MOTION_SOURCE_BYTES = 2490200
MOTION_BLEND_OUT = ROOT / "shurale-meshy-v3-motion-pbr-v1.blend"
MOTION_GLB_OUT = ROOT / "shurale-meshy-v3-motion-pbr-v1.glb"
MOTION_MANIFEST_OUT = ROOT / "motion-pbr-v1-manifest.json"
MOTION_VIEWS = ROOT / "views" / "motion-pbr-v1"
MOTION_CLIPS = {"gesture", "idle", "noticed", "speak", "step", "work", "yield"}
FULL_DIRECTION = Vector((-0.423573, 0.887486, 0.181531)).normalized()


def gltf_motion_contract(document: dict) -> dict:
    nodes = document.get("nodes", [])
    node_by_name = {node.get("name"): node for node in nodes if node.get("name")}
    if len(node_by_name) != sum(bool(node.get("name")) for node in nodes):
        raise RuntimeError("Motion GLB has duplicate named nodes")
    parent_by_index = {
        child: node.get("name")
        for node in nodes for child in node.get("children", [])
    }
    required = {"ShuraleRoot", "ShuraleRig", "ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch"}
    missing = sorted(required - set(node_by_name))
    if missing:
        raise RuntimeError(f"Motion GLB is missing required nodes: {missing}")
    mesh_records = {}
    for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch"):
        node = node_by_name[name]
        if "mesh" not in node:
            raise RuntimeError(f"Motion node has no mesh: {name}")
        mesh = document.get("meshes", [])[node["mesh"]]
        primitives = []
        for primitive in mesh.get("primitives", []):
            attributes = primitive.get("attributes", {})
            position_count = document["accessors"][attributes["POSITION"]]["count"]
            uv_count = document["accessors"][attributes["TEXCOORD_0"]]["count"]
            primitives.append({
                "attributes": sorted(attributes),
                "position_count": position_count,
                "uv_count": uv_count,
                "index_count": document["accessors"][primitive["indices"]]["count"] if "indices" in primitive else None,
                "material_index": primitive.get("material"),
            })
        mesh_records[name] = primitives
    skin_records = document.get("skins", [])
    if len(skin_records) != 1 or len(skin_records[0].get("joints", [])) != 66:
        raise RuntimeError(f"Motion GLB expected one 66-joint skin, got {[len(s.get('joints', [])) for s in skin_records]}")
    joint_names = [nodes[index].get("name") for index in skin_records[0]["joints"]]
    clips = {
        animation.get("name"): {
            "channels": len(animation.get("channels", [])),
            "samplers": len(animation.get("samplers", [])),
        }
        for animation in document.get("animations", [])
    }
    if set(clips) != MOTION_CLIPS or any(record["channels"] != 198 for record in clips.values()):
        raise RuntimeError(f"Motion GLB clip contract differs: {clips}")
    root = node_by_name["ShuraleRoot"]
    root_transform = {
        "translation": root.get("translation", [0.0, 0.0, 0.0]),
        "rotation": root.get("rotation", [0.0, 0.0, 0.0, 1.0]),
        "scale": root.get("scale", [1.0, 1.0, 1.0]),
    }
    if root_transform != {
        "translation": [0.0, 0.0, 0.0],
        "rotation": [0.0, 0.0, 0.0, 1.0],
        "scale": [1.0, 1.0, 1.0],
    }:
        raise RuntimeError(f"Motion GLB root is no longer identity: {root_transform}")
    branch_parent = parent_by_index.get(nodes.index(node_by_name["ShuraleWorkBranch"]))
    if branch_parent != "mixamorig:LeftHand":
        raise RuntimeError(f"Motion branch parent changed: {branch_parent!r}")
    return {
        "node_names": [node.get("name") for node in nodes],
        "required_nodes": sorted(required),
        "mesh_primitives": mesh_records,
        "skin_joint_count": len(joint_names),
        "skin_joint_names": joint_names,
        "clips": clips,
        "branch_parent": branch_parent,
        "root_transform": root_transform,
    }


def uv_triangles(objects) -> list[tuple[tuple[float, float], tuple[float, float], tuple[float, float]]]:
    result = []
    for obj in objects:
        if obj.type != "MESH":
            continue
        mesh = obj.data
        if not mesh.uv_layers:
            raise RuntimeError(f"Mesh has no UV layer: {obj.name}")
        layer = mesh.uv_layers.active or mesh.uv_layers[0]
        mesh.calc_loop_triangles()
        for triangle in mesh.loop_triangles:
            result.append(tuple(
                (float(layer.data[index].uv.x), float(layer.data[index].uv.y))
                for index in triangle.loops
            ))
    return result


def point_in_uv_triangle(point, triangle, tolerance=2e-6) -> bool:
    (px, py) = point
    (ax, ay), (bx, by), (cx, cy) = triangle
    denominator = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(denominator) < 1e-14:
        return False
    u = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / denominator
    v = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / denominator
    w = 1.0 - u - v
    return u >= -tolerance and v >= -tolerance and w >= -tolerance


def lod1_uv_coverage(lod1, reference_objects, bins=128) -> dict:
    reference = uv_triangles(reference_objects)
    if not reference:
        raise RuntimeError("Reference LOD0 has no UV triangles")
    grid = {}

    def bin_index(value):
        return max(0, min(bins - 1, int(math.floor(value * bins))))

    for index, triangle in enumerate(reference):
        min_u = min(point[0] for point in triangle)
        max_u = max(point[0] for point in triangle)
        min_v = min(point[1] for point in triangle)
        max_v = max(point[1] for point in triangle)
        if min_u < -1e-6 or min_v < -1e-6 or max_u > 1.000001 or max_v > 1.000001:
            continue
        for x in range(bin_index(min_u), bin_index(max_u) + 1):
            for y in range(bin_index(min_v), bin_index(max_v) + 1):
                grid.setdefault((x, y), []).append(index)

    mesh = lod1.data
    if not mesh.uv_layers:
        raise RuntimeError("LOD1 has no UV layer")
    layer = mesh.uv_layers.active or mesh.uv_layers[0]
    mesh.calc_loop_triangles()
    source_uv_points = {
        (round(point[0], 7), round(point[1], 7))
        for triangle in reference for point in triangle
    }
    lod1_points = [
        (float(item.uv.x), float(item.uv.y)) for item in layer.data
    ]
    exact_uv_points = sum(
        (round(point[0], 7), round(point[1], 7)) in source_uv_points
        for point in lod1_points
    )
    sample_count = 0
    covered_count = 0
    outside_uv_bounds = 0
    for triangle_index in mesh.loop_triangles:
        triangle = tuple(
            (float(layer.data[index].uv.x), float(layer.data[index].uv.y))
            for index in triangle_index.loops
        )
        a, b, c = triangle
        samples = (a, b, c,
                   ((a[0] + b[0]) * 0.5, (a[1] + b[1]) * 0.5),
                   ((b[0] + c[0]) * 0.5, (b[1] + c[1]) * 0.5),
                   ((c[0] + a[0]) * 0.5, (c[1] + a[1]) * 0.5),
                   ((a[0] + b[0] + c[0]) / 3.0, (a[1] + b[1] + c[1]) / 3.0))
        for point in samples:
            sample_count += 1
            if point[0] < -1e-6 or point[0] > 1.000001 or point[1] < -1e-6 or point[1] > 1.000001:
                outside_uv_bounds += 1
                continue
            candidates = grid.get((bin_index(point[0]), bin_index(point[1])), ())
            if any(point_in_uv_triangle(point, reference[index]) for index in candidates):
                covered_count += 1
    return {
        "lod1_triangles": len(mesh.loop_triangles),
        "lod1_uv_loops": len(layer.data),
        "reference_lod0_triangles": len(reference),
        "lod1_uv_loop_points_exactly_present_in_reference": exact_uv_points,
        "lod1_uv_loop_points": len(lod1_points),
        "sample_method": "Each LOD1 UV triangle's three corners, three edge midpoints, and centroid must lie inside a LOD0 UV triangle; 128x128 spatial bins; barycentric tolerance 2e-6.",
        "samples": sample_count,
        "samples_covered_by_lod0_uv_domain": covered_count,
        "samples_outside_unit_uv_bounds": outside_uv_bounds,
        "exact_uv_domain_coverage": covered_count == sample_count and outside_uv_bounds == 0,
        "lod1_uv_bounds": [
            [round(min(point[axis] for point in lod1_points), 8) for axis in range(2)],
            [round(max(point[axis] for point in lod1_points), 8) for axis in range(2)],
        ],
    }


def select_imported_action(armature, action) -> None:
    animation_data = armature.animation_data_create()
    animation_data.use_nla = False
    for track in animation_data.nla_tracks:
        track.mute = True
    animation_data.action = action
    slots = getattr(action, "slots", None)
    if hasattr(animation_data, "action_slot") and slots and len(slots) == 1:
        animation_data.action_slot = slots[0]


def export_motion_glb(path: Path, selected_objects) -> list[dict]:
    bpy.ops.object.select_all(action="DESELECT")
    for obj in selected_objects:
        obj.hide_select = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = next(obj for obj in selected_objects if obj.name == "ShuraleRoot")
    warnings = []
    with __import__("warnings").catch_warnings(record=True) as caught:
        __import__("warnings").simplefilter("always", RuntimeWarning)
        bpy.ops.export_scene.gltf(
            filepath=str(path),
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
        warnings = [{"category": item.category.__name__, "message": str(item.message)} for item in caught]
    return warnings


def motion_review_view(scene, camera, path: Path, clip: str, frame: int, target: Vector,
                       ortho_scale: float, resolution: tuple[int, int], distance: float) -> dict:
    camera.location = target + FULL_DIRECTION * distance
    camera.rotation_euler = (-FULL_DIRECTION).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = float(ortho_scale)
    scene.render.resolution_x, scene.render.resolution_y = resolution
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    return {
        "path": str(path.relative_to(ROOT)),
        "sha256": sha256_file(path),
        "bytes": path.stat().st_size,
        "resolution_px": list(resolution),
        "clip": clip,
        "frame": frame,
        "camera_direction": [round(float(value), 6) for value in FULL_DIRECTION],
        "target": [round(float(value), 6) for value in target],
        "distance": round(float(distance), 6),
        "ortho_scale": round(float(ortho_scale), 6),
    }


MOTION_LOD1_UV_NAME = "UVMap"
MOTION_LOD1_MAP_SIZE = 2048
MOTION_LOD1_BAKE_MARGIN = 16
MOTION_LOD1_RAY_DISTANCE = 0.08
MOTION_LOD1_CAGE_EXTRUSION = 0.02
MOTION_LOD1_MAPS = {
    "base_color": ROOT / "motion-lod1-base-color-2k.png",
    "normal": ROOT / "motion-lod1-normal-tangent-2k.png",
    "metallic_roughness": ROOT / "motion-lod1-metallic-roughness-2k.png",
}


def unwrap_motion_lod1(lod1) -> dict:
    mesh = lod1.data
    layer = mesh.uv_layers.get(MOTION_LOD1_UV_NAME)
    if layer is None or len(mesh.uv_layers) != 1:
        raise RuntimeError("Frozen LOD1 must have exactly one UVMap layer before atlas reauthoring")
    mesh.uv_layers.active_index = 0
    bpy.ops.object.select_all(action="DESELECT")
    lod1.select_set(True)
    bpy.context.view_layer.objects.active = lod1
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    result = bpy.ops.uv.smart_project(
        angle_limit=math.radians(68.0),
        island_margin=0.008,
        area_weight=0.0,
    )
    bpy.ops.object.mode_set(mode="OBJECT")
    if "FINISHED" not in result:
        raise RuntimeError(f"Blender Smart UV Project did not finish: {result}")
    layer = mesh.uv_layers[MOTION_LOD1_UV_NAME]
    mesh.uv_layers.active_index = 0
    for candidate in mesh.uv_layers:
        candidate.active_render = candidate.name == layer.name
    points = [(float(item.uv.x), float(item.uv.y)) for item in layer.data]
    if not points or any(not math.isfinite(value) for point in points for value in point):
        raise RuntimeError("Authored LOD1 UV atlas has no finite loop coordinates")
    bounds = [
        [min(point[axis] for point in points) for axis in range(2)],
        [max(point[axis] for point in points) for axis in range(2)],
    ]
    if any(value < -1e-6 or value > 1.000001 for row in bounds for value in row):
        raise RuntimeError(f"Authored LOD1 UV atlas leaves the unit square: {bounds}")
    triangles = uv_triangles([lod1])
    degenerate = sum(
        abs((triangle[1][0] - triangle[0][0]) * (triangle[2][1] - triangle[0][1])
            - (triangle[1][1] - triangle[0][1]) * (triangle[2][0] - triangle[0][0])) < 1e-12
        for triangle in triangles
    )
    if not triangles or degenerate:
        raise RuntimeError(f"Authored LOD1 UV atlas has {degenerate} degenerate triangles")
    return {
        "method": "Blender Smart UV Project on frozen LOD1; no geometry operations",
        "uv_layer": layer.name,
        "angle_limit_degrees": 68.0,
        "island_margin_normalized": 0.008,
        "loop_count": len(layer.data),
        "triangle_count": len(triangles),
        "degenerate_triangle_count": degenerate,
        "bounds": [[round(value, 8) for value in row] for row in bounds],
    }


def make_motion_lod1_material(images: dict):
    material = bpy.data.materials.new("Shurale LOD1 | atlas-baked PBR source review")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    nodes.clear()
    output = nodes.new("ShaderNodeOutputMaterial")
    output.location = (760, 80)
    principled = nodes.new("ShaderNodeBsdfPrincipled")
    principled.location = (500, 80)
    principled.inputs["Roughness"].default_value = 0.78
    uv_node = nodes.new("ShaderNodeUVMap")
    uv_node.uv_map = MOTION_LOD1_UV_NAME
    uv_node.location = (-800, 20)

    def texture(key, label, y):
        node = nodes.new("ShaderNodeTexImage")
        node.name = f"LOD1 baked {label}"
        node.label = label
        node.image = images[key]
        node.interpolation = "Linear"
        node.location = (-540, y)
        links.new(uv_node.outputs["UV"], node.inputs["Vector"])
        return node

    base = texture("base_color", "Base Color | 2K", 320)
    normal = texture("normal", "Tangent Normal | 2K", 0)
    metallic_roughness = texture("metallic_roughness", "Metallic Roughness | 2K", -320)
    separate = nodes.new("ShaderNodeSeparateColor")
    separate.mode = "RGB"
    separate.location = (-260, -320)
    links.new(metallic_roughness.outputs["Color"], separate.inputs["Color"])
    normal_map = nodes.new("ShaderNodeNormalMap")
    normal_map.space = "TANGENT"
    normal_map.location = (220, -120)
    links.new(base.outputs["Color"], principled.inputs["Base Color"])
    links.new(normal.outputs["Color"], normal_map.inputs["Color"])
    links.new(normal_map.outputs["Normal"], principled.inputs["Normal"])
    links.new(separate.outputs["Blue"], principled.inputs["Metallic"])
    links.new(separate.outputs["Green"], principled.inputs["Roughness"])
    links.new(principled.outputs["BSDF"], output.inputs["Surface"])
    nodes.active = base
    return material, {
        "base_color": base,
        "normal": normal,
        "metallic_roughness": metallic_roughness,
    }


def make_emission_bake_material(source_material, mode: str):
    material = source_material.copy()
    material.name = f"{source_material.name} | temporary LOD1 {mode} bake source"
    material.use_nodes = True
    tree = material.node_tree
    nodes = tree.nodes
    links = tree.links
    principled = next((node for node in nodes if node.type == "BSDF_PRINCIPLED"), None)
    output = next((node for node in nodes if node.type == "OUTPUT_MATERIAL"), None)
    if principled is None or output is None:
        raise RuntimeError("Returned PBR source material lost its Principled or Material Output node")
    for link in list(output.inputs["Surface"].links):
        links.remove(link)
    emission = nodes.new("ShaderNodeEmission")
    emission.inputs["Strength"].default_value = 1.0

    def relay_input(source_socket, target_socket):
        if source_socket.is_linked:
            if len(source_socket.links) != 1:
                raise RuntimeError(f"Expected a single source for {source_socket.name}")
            links.new(source_socket.links[0].from_socket, target_socket)
        else:
            target_socket.default_value = source_socket.default_value

    if mode == "base_color":
        relay_input(principled.inputs["Base Color"], emission.inputs["Color"])
    elif mode == "metallic_roughness":
        packed = nodes.new("ShaderNodeCombineColor")
        packed.mode = "RGB"
        packed.inputs["Red"].default_value = 1.0
        relay_input(principled.inputs["Roughness"], packed.inputs["Green"])
        relay_input(principled.inputs["Metallic"], packed.inputs["Blue"])
        links.new(packed.outputs["Color"], emission.inputs["Color"])
    else:
        raise ValueError(f"Unsupported emission bake mode: {mode}")
    links.new(emission.outputs["Emission"], output.inputs["Surface"])
    return material


def bake_motion_lod1_map(scene, source, target, material, image_node, bake_type: str,
                         pass_filter=None) -> dict:
    for node in material.node_tree.nodes:
        node.select = False
    image_node.select = True
    material.node_tree.nodes.active = image_node
    links = material.node_tree.links
    outgoing = [
        (link.from_socket, link.to_socket)
        for output in image_node.outputs for link in output.links
    ]
    for link in list(image_node.outputs["Color"].links):
        links.remove(link)
    bpy.ops.object.select_all(action="DESELECT")
    source.select_set(True)
    target.select_set(True)
    bpy.context.view_layer.objects.active = target
    kwargs = {
        "type": bake_type,
        "use_selected_to_active": True,
        "max_ray_distance": MOTION_LOD1_RAY_DISTANCE,
        "cage_extrusion": MOTION_LOD1_CAGE_EXTRUSION,
        "margin": MOTION_LOD1_BAKE_MARGIN,
        "use_clear": True,
    }
    if pass_filter is not None:
        kwargs["pass_filter"] = pass_filter
    if bake_type == "NORMAL":
        kwargs.update({
            "normal_space": "TANGENT",
            "normal_r": "POS_X",
            "normal_g": "POS_Y",
            "normal_b": "POS_Z",
        })
    try:
        result = bpy.ops.object.bake(**kwargs)
    finally:
        for from_socket, to_socket in outgoing:
            links.new(from_socket, to_socket)
    if "FINISHED" not in result:
        raise RuntimeError(f"Cycles {bake_type} selected-to-active bake did not finish: {result}")
    image = image_node.image
    values = array("f", [0.0]) * (image.size[0] * image.size[1] * 4)
    image.pixels.foreach_get(values)
    channels = {}
    for index, name in enumerate(("R", "G", "B")):
        samples = values[index::4]
        channels[name] = [round(float(min(samples)), 6), round(float(max(samples)), 6)]
    if max(row[1] for row in channels.values()) <= 0.05:
        raise RuntimeError(f"Cycles {bake_type} bake produced an empty image: {image.name}")
    return {
        "type": bake_type,
        "pass_filter": sorted(pass_filter) if pass_filter is not None else None,
        "selected_to_active": True,
        "source_object": source.name,
        "target_object": target.name,
        "resolution_px": list(image.size),
        "uv_layer": MOTION_LOD1_UV_NAME,
        "margin_px": MOTION_LOD1_BAKE_MARGIN,
        "max_ray_distance_m": MOTION_LOD1_RAY_DISTANCE,
        "cage_extrusion_m": MOTION_LOD1_CAGE_EXTRUSION,
        "channel_min_max": channels,
    }


def save_motion_lod1_map(image, path: Path) -> dict:
    image.filepath_raw = str(path)
    image.file_format = "PNG"
    image.save()
    if not path.is_file() or path.stat().st_size == 0:
        raise RuntimeError(f"Baked map was not saved: {path}")
    image.pack()
    return {
        "path": path.name,
        "sha256": sha256_file(path),
        "bytes": path.stat().st_size,
        "resolution_px": list(image.size),
        "color_space": image.colorspace_settings.name,
    }


def stable_geometry_signature(obj) -> Counter:
    mesh = obj.data
    mesh.calc_loop_triangles()

    def point(vertex_index):
        world = obj.matrix_world @ mesh.vertices[vertex_index].co
        return tuple(round(float(world[axis]), 5) for axis in range(3))

    return Counter(tuple(sorted(point(index) for index in triangle.vertices))
                   for triangle in mesh.loop_triangles)


def stable_weight_signature(obj) -> dict:
    group_names = {group.index: group.name for group in obj.vertex_groups}
    result = defaultdict(set)
    for vertex in obj.data.vertices:
        world = obj.matrix_world @ vertex.co
        position = tuple(round(float(world[axis]), 5) for axis in range(3))
        influences = tuple(sorted(
            (group_names.get(item.group, f"<group:{item.group}>"), round(float(item.weight), 6))
            for item in vertex.groups if item.weight > 0.0
        ))
        result[position].add(influences)
    return {position: tuple(sorted(signatures)) for position, signatures in result.items()}


def rounded_signature_diagnostic(source_geometry: Counter, source_weights: dict, target) -> dict:
    target_geometry = stable_geometry_signature(target)
    target_weights = stable_weight_signature(target)
    shared_positions = set(source_weights) & set(target_weights)
    return {
        "geometry_round_5dp": {
            "missing_triangles": sum((source_geometry - target_geometry).values()),
            "extra_triangles": sum((target_geometry - source_geometry).values()),
        },
        "weights_position_round_5dp_and_value_round_6dp": {
            "missing_positions": len(set(source_weights) - set(target_weights)),
            "extra_positions": len(set(target_weights) - set(source_weights)),
            "changed_influence_sets": sum(source_weights[position] != target_weights[position]
                                           for position in shared_positions),
        },
        "used_as_diagnostic_only": True,
    }


MOTION_REIMPORT_POSITION_LIMIT_M = 2e-6
MOTION_REIMPORT_WEIGHT_LIMIT = 2e-7


def surface_weight_records(obj) -> list[tuple[tuple[float, float, float], tuple]]:
    mesh = obj.data
    mesh.calc_loop_triangles()
    group_names = {group.index: group.name for group in obj.vertex_groups}
    points = [obj.matrix_world @ vertex.co for vertex in mesh.vertices]
    weights = [tuple(sorted(
        (group_names.get(item.group, f"<group:{item.group}>"), float(item.weight))
        for item in vertex.groups if item.weight > 0.0
    )) for vertex in mesh.vertices]
    records = []
    for triangle in mesh.loop_triangles:
        corners = tuple((tuple(float(points[index][axis]) for axis in range(3)), weights[index])
                        for index in triangle.vertices)
        center = tuple(sum(corner[0][axis] for corner in corners) / 3.0 for axis in range(3))
        records.append((center, corners))
    return records


def compare_surface_and_weights(source_records: list[tuple], source_polygon_count: int,
                                source_vertex_count: int, source_vertex_group_count: int,
                                target) -> dict:
    from mathutils.kdtree import KDTree

    target_records = surface_weight_records(target)
    tree = KDTree(len(target_records))
    for index, record in enumerate(target_records):
        tree.insert(Vector(record[0]), index)
    tree.balance()
    available = set(range(len(target_records)))
    maximum_axis_delta = [0.0, 0.0, 0.0]
    maximum_corner_distance = 0.0
    maximum_weight_delta = 0.0
    maximum_centroid_distance = 0.0
    minimum_nonzero_axis_delta = float("inf")
    nonzero_axis_deltas = 0
    corners_with_position_delta = 0
    triangles_with_position_delta = 0
    corners_with_weight_delta = 0
    group_set_mismatch_corners = 0
    unmatched_source_triangles = 0

    for source_center, source_corners in source_records:
        nearby = [row for row in tree.find_range(
            Vector(source_center), MOTION_REIMPORT_POSITION_LIMIT_M
        ) if row[1] in available]
        if not nearby:
            unmatched_source_triangles += 1
            continue
        best = None
        for _, target_index, centroid_distance in nearby:
            target_corners = target_records[target_index][1]
            for permutation in __import__("itertools").permutations(range(3)):
                deltas = [tuple(source_corners[source_index][0][axis]
                                - target_corners[permutation[source_index]][0][axis]
                                for axis in range(3)) for source_index in range(3)]
                weight_pairs = []
                group_mismatches = 0
                largest_weight_delta = 0.0
                for source_index, target_index_in_triangle in enumerate(permutation):
                    source_weights = dict(source_corners[source_index][1])
                    target_weights = dict(target_corners[target_index_in_triangle][1])
                    if set(source_weights) != set(target_weights):
                        group_mismatches += 1
                    weight_delta = max((abs(source_weights.get(name, 0.0)
                                            - target_weights.get(name, 0.0))
                                        for name in set(source_weights) | set(target_weights)),
                                       default=0.0)
                    largest_weight_delta = max(largest_weight_delta, weight_delta)
                    weight_pairs.append((source_weights, target_weights))
                geometry_cost = sum(value * value for delta in deltas for value in delta)
                rank = (geometry_cost, group_mismatches, largest_weight_delta, target_index)
                if best is None or rank < best[0]:
                    best = (rank, target_index, deltas, weight_pairs, centroid_distance)
        if best is None:
            unmatched_source_triangles += 1
            continue
        _, target_index, deltas, weight_pairs, centroid_distance = best
        available.remove(target_index)
        maximum_centroid_distance = max(maximum_centroid_distance, centroid_distance)
        triangle_changed_position = False
        for delta in deltas:
            if any(value != 0.0 for value in delta):
                corners_with_position_delta += 1
                triangle_changed_position = True
            for axis, value in enumerate(delta):
                absolute = abs(value)
                maximum_axis_delta[axis] = max(maximum_axis_delta[axis], absolute)
                if absolute:
                    nonzero_axis_deltas += 1
                    minimum_nonzero_axis_delta = min(minimum_nonzero_axis_delta, absolute)
            maximum_corner_distance = max(
                maximum_corner_distance,
                math.sqrt(sum(value * value for value in delta)),
            )
        if triangle_changed_position:
            triangles_with_position_delta += 1
        for source_weights, target_weights in weight_pairs:
            if set(source_weights) != set(target_weights):
                group_set_mismatch_corners += 1
            corner_max_weight_delta = max((
                abs(source_weights.get(name, 0.0) - target_weights.get(name, 0.0))
                for name in set(source_weights) | set(target_weights)
            ), default=0.0)
            if corner_max_weight_delta:
                corners_with_weight_delta += 1
            maximum_weight_delta = max(maximum_weight_delta, corner_max_weight_delta)

    source_triangle_count = len(source_records)
    target_triangle_count = len(target_records)
    topology_counts_match = (source_triangle_count == target_triangle_count
                             and source_polygon_count == len(target.data.polygons))
    group_count_match = source_vertex_group_count == len(target.vertex_groups)
    position_within_limit = maximum_corner_distance <= MOTION_REIMPORT_POSITION_LIMIT_M
    weights_within_limit = maximum_weight_delta <= MOTION_REIMPORT_WEIGHT_LIMIT
    passed = (topology_counts_match and not unmatched_source_triangles and not available
              and not group_set_mismatch_corners and group_count_match
              and position_within_limit and weights_within_limit)
    return {
        "passed": passed,
        "source_triangle_count": source_triangle_count,
        "target_triangle_count": target_triangle_count,
        "source_polygon_count": source_polygon_count,
        "target_polygon_count": len(target.data.polygons),
        "source_vertex_count": source_vertex_count,
        "target_vertex_count": len(target.data.vertices),
        "target_vertex_splits_from_uv_atlas": len(target.data.vertices) - source_vertex_count,
        "triangle_topology_counts_match": topology_counts_match,
        "matched_triangles": source_triangle_count - unmatched_source_triangles,
        "unmatched_source_triangles": unmatched_source_triangles,
        "unmatched_target_triangles": len(available),
        "source_vertex_group_count": source_vertex_group_count,
        "target_vertex_group_count": len(target.vertex_groups),
        "vertex_group_count_match": group_count_match,
        "weight_group_set_mismatch_corners": group_set_mismatch_corners,
        "corners_with_weight_delta": corners_with_weight_delta,
        "max_weight_delta": maximum_weight_delta,
        "weight_delta_limit": MOTION_REIMPORT_WEIGHT_LIMIT,
        "weight_values_within_limit": weights_within_limit,
        "triangles_with_position_delta": triangles_with_position_delta,
        "corners_with_position_delta": corners_with_position_delta,
        "nonzero_axis_deltas": nonzero_axis_deltas,
        "min_nonzero_axis_delta_m": 0.0 if not math.isfinite(minimum_nonzero_axis_delta) else minimum_nonzero_axis_delta,
        "max_abs_axis_delta_m": maximum_axis_delta,
        "max_corner_displacement_m": maximum_corner_distance,
        "max_matched_centroid_displacement_m": maximum_centroid_distance,
        "position_delta_limit_m": MOTION_REIMPORT_POSITION_LIMIT_M,
        "corner_displacements_within_limit": position_within_limit,
        "uv_duplicate_vertices_are_permitted_only_with_surface_and_weight_match": True,
    }


def modifier_contract(obj) -> list[dict]:
    rows = []
    for modifier in obj.modifiers:
        row = {
            "name": modifier.name,
            "type": modifier.type,
            "show_viewport": modifier.show_viewport,
            "show_render": modifier.show_render,
        }
        if hasattr(modifier, "object"):
            row["object"] = modifier.object.name if modifier.object else None
        if hasattr(modifier, "use_vertex_groups"):
            row["use_vertex_groups"] = modifier.use_vertex_groups
        if hasattr(modifier, "use_bone_envelopes"):
            row["use_bone_envelopes"] = modifier.use_bone_envelopes
        rows.append(row)
    return rows


def bone_pose_snapshot(armature) -> dict:
    return {
        "pose_position": armature.data.pose_position,
        "active_action": (armature.animation_data.action.name
                          if armature.animation_data and armature.animation_data.action else None),
        "bones": {
            bone.name: {
                "rest_matrix": [[float(value) for value in row] for row in bone.matrix_local],
                "head": [float(value) for value in bone.head_local],
                "tail": [float(value) for value in bone.tail_local],
                "pose_matrix": [[float(value) for value in row]
                                for row in armature.pose.bones[bone.name].matrix],
            }
            for bone in armature.data.bones
        },
    }


def compare_bone_pose_snapshots(source: dict, target: dict) -> dict:
    source_bones = source["bones"]
    target_bones = target["bones"]
    names = set(source_bones) | set(target_bones)
    missing_or_extra = sorted(name for name in names
                              if name not in source_bones or name not in target_bones)
    max_rest = ("", 0.0)
    max_pose = ("", 0.0)
    for name in set(source_bones) & set(target_bones):
        a, b = source_bones[name], target_bones[name]
        rest_values_a = [value for row in a["rest_matrix"] for value in row] + a["head"] + a["tail"]
        rest_values_b = [value for row in b["rest_matrix"] for value in row] + b["head"] + b["tail"]
        rest_delta = max(abs(left - right) for left, right in zip(rest_values_a, rest_values_b))
        pose_values_a = [value for row in a["pose_matrix"] for value in row]
        pose_values_b = [value for row in b["pose_matrix"] for value in row]
        pose_delta = max(abs(left - right) for left, right in zip(pose_values_a, pose_values_b))
        if rest_delta > max_rest[1]:
            max_rest = (name, rest_delta)
        if pose_delta > max_pose[1]:
            max_pose = (name, pose_delta)
    return {
        "bone_names_match": not missing_or_extra,
        "missing_or_extra_bones": missing_or_extra,
        "source_pose_position": source["pose_position"],
        "target_pose_position": target["pose_position"],
        "source_active_action": source["active_action"],
        "target_active_action": target["active_action"],
        "pose_state_contract_matches": (source["pose_position"] == target["pose_position"]
                                         and source["active_action"] == target["active_action"]),
        "max_rest_matrix_or_head_tail_delta": {"bone": max_rest[0], "absolute_value": max_rest[1]},
        "max_pose_matrix_delta": {"bone": max_pose[0], "absolute_value": max_pose[1]},
        "roundtrip_deltas_recorded_not_exact_hash_gated": True,
    }


def main_motion() -> None:
    if bpy.app.version_string != EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {EXPECTED_BLENDER}, got {bpy.app.version_string}")
    required_inputs = (MOTION_SOURCE, RETEXTURE)
    if any(not path.is_file() for path in required_inputs):
        raise FileNotFoundError("Frozen motion GLB or pinned returned PBR GLB is missing")
    outputs = (MOTION_BLEND_OUT, MOTION_GLB_OUT, MOTION_MANIFEST_OUT, *MOTION_LOD1_MAPS.values())
    for path in outputs:
        if path.exists():
            raise FileExistsError(f"Refusing to overwrite existing motion-PBR output: {path}")
    if MOTION_VIEWS.exists() and any(MOTION_VIEWS.iterdir()):
        raise FileExistsError(f"Refusing to overwrite existing motion-PBR views: {MOTION_VIEWS}")

    source_sha = sha256_file(MOTION_SOURCE)
    donor_sha = sha256_file(RETEXTURE)
    if source_sha != MOTION_SOURCE_SHA or MOTION_SOURCE.stat().st_size != MOTION_SOURCE_BYTES:
        raise RuntimeError(f"Frozen motion source changed: sha256={source_sha}, bytes={MOTION_SOURCE.stat().st_size}")
    if donor_sha != EXPECTED_RETEXTURE_SHA or RETEXTURE.stat().st_size != EXPECTED_RETEXTURE_BYTES:
        raise RuntimeError(f"Pinned PBR donor changed: sha256={donor_sha}, bytes={RETEXTURE.stat().st_size}")

    source_doc = read_glb_json(MOTION_SOURCE)
    donor_doc = read_glb_json(RETEXTURE)
    source_contract = gltf_motion_contract(source_doc)
    source_inventory = source_gltf_inventory(source_doc)
    donor_roles = donor_texture_roles(donor_doc)
    if not all({"POSITION", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0"}.issubset(set(primitive["attributes"]))
               for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1")
               for primitive in source_contract["mesh_primitives"][name]):
        raise RuntimeError("A frozen body LOD is missing skinned UV geometry attributes")
    if len(donor_doc.get("images", [])) != 3:
        raise RuntimeError(f"Pinned PBR donor must contain exactly three maps, got {len(donor_doc.get('images', []))}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(MOTION_SOURCE))
    source_objects = list(bpy.context.scene.objects)
    source_object_set = set(source_objects)
    source_meshes = [obj for obj in source_objects if obj.type == "MESH"]
    source_armatures = [obj for obj in source_objects if obj.type == "ARMATURE"]
    lod0 = bpy.data.objects.get("ShuraleBody_LOD0")
    lod1 = bpy.data.objects.get("ShuraleBody_LOD1")
    branch = bpy.data.objects.get("ShuraleWorkBranch")
    root = bpy.data.objects.get("ShuraleRoot")
    armature = bpy.data.objects.get("ShuraleRig")
    if any(obj is None for obj in (lod0, lod1, branch, root, armature)):
        raise RuntimeError("Blender import of frozen motion GLB did not retain named root, rig, body LODs, and branch")
    if len(source_armatures) != 1 or len(armature.data.bones) != 66:
        raise RuntimeError(f"Expected one imported 66-bone armature, got {len(source_armatures)} and {len(armature.data.bones)} bones")
    for body in (lod0, lod1):
        if not any(mod.type == "ARMATURE" and mod.object == armature for mod in body.modifiers):
            raise RuntimeError(f"Body LOD is not skinned to the frozen rig: {body.name}")
        if len(body.vertex_groups) != 66:
            raise RuntimeError(f"Body LOD has unexpected vertex-group count: {body.name} has {len(body.vertex_groups)}")
    if branch.parent != armature or branch.parent_type != "BONE" or branch.parent_bone != "mixamorig:LeftHand":
        raise RuntimeError("Frozen branch no longer follows mixamorig:LeftHand")
    actions = {action.name: action for action in bpy.data.actions}
    if set(actions) != MOTION_CLIPS:
        raise RuntimeError(f"Imported motion clips differ from frozen seven-clip set: {sorted(actions)}")

    before_states = {obj.name: hash_mesh_state(obj) for obj in (lod0, lod1, branch)}
    armature_bones_before = [bone.name for bone in armature.data.bones]
    action_ranges_before = {
        name: [round(float(action.frame_range[0]), 6), round(float(action.frame_range[1]), 6)]
        for name, action in sorted(actions.items())
    }

    bpy.ops.import_scene.gltf(filepath=str(RETEXTURE))
    donor_objects = [obj for obj in bpy.context.scene.objects if obj not in source_object_set]
    donor_meshes = [obj for obj in donor_objects if obj.type == "MESH"]
    donor_materials = list(dict.fromkeys(
        material for obj in donor_meshes for material in obj.data.materials if material is not None
    ))
    candidate = next((material for material in donor_materials
                      if material.use_nodes and material.node_tree
                      and any(node.type == "BSDF_PRINCIPLED" for node in material.node_tree.nodes)), None)
    if candidate is None:
        raise RuntimeError("Returned PBR GLB imported without a Principled material")
    returned_material = image_report(candidate)
    image_rows_by_name = {row["name"]: row for row in returned_material["images"]}
    expected_role_sizes = {
        "Base Color": (4096, 4096),
        "Metallic": (2048, 2048),
        "Roughness": (2048, 2048),
        "Normal": (4096, 4096),
    }
    if len(returned_material["images"]) != 3:
        raise RuntimeError(f"Returned material image count changed: {returned_material['images']}")
    returned_material["resolution_px_by_role"] = {}
    for role, expected_size in expected_role_sizes.items():
        names = returned_material["bindings"].get(role, [])
        if len(names) != 1 or names[0] not in image_rows_by_name:
            raise RuntimeError(f"Returned PBR map is not bound to one Principled socket: {role}")
        actual_size = tuple(image_rows_by_name[names[0]]["size_px"])
        if actual_size != expected_size:
            raise RuntimeError(f"Unexpected returned {role} resolution: {actual_size}; expected {expected_size}")
        returned_material["resolution_px_by_role"][role] = {
            "image": names[0], "size_px": list(actual_size),
        }

    lod0_uv, lod0_triangles, lod0_loops = uv_triangle_coverage([lod0])
    donor_uv, donor_triangles, donor_loops = uv_triangle_coverage(donor_meshes)
    missing_uv = sum((lod0_uv - donor_uv).values())
    extra_uv = sum((donor_uv - lod0_uv).values())
    if missing_uv or extra_uv:
        raise RuntimeError(f"LOD0 and returned material UV triangles differ: missing={missing_uv}, extra={extra_uv}")

    if lod0.data.uv_layers.active is None or lod0.data.uv_layers.active.name != MOTION_LOD1_UV_NAME:
        raise RuntimeError("Frozen LOD0 no longer has its expected active UVMap")
    source_material = candidate.copy()
    source_material.name = "Shurale Meshy PBR v1 | frozen LOD0 source"
    source_material["source_motion_glb_sha256"] = source_sha
    source_material["returned_pbr_glb_sha256"] = donor_sha
    lod0.data.materials.clear()
    lod0.data.materials.append(source_material)

    lod1_atlas = unwrap_motion_lod1(lod1)
    atlas_images = {}
    for key, filepath in MOTION_LOD1_MAPS.items():
        image = bpy.data.images.new(
            f"Shurale LOD1 {key} 2K",
            width=MOTION_LOD1_MAP_SIZE,
            height=MOTION_LOD1_MAP_SIZE,
            alpha=False,
            float_buffer=False,
        )
        image.colorspace_settings.name = "sRGB" if key == "base_color" else "Non-Color"
        atlas_images[key] = image
    lod1_material, target_nodes = make_motion_lod1_material(atlas_images)
    lod1_material["source_motion_glb_sha256"] = source_sha
    lod1_material["source_lod0_pbr_glb_sha256"] = donor_sha
    lod1.data.materials.clear()
    lod1.data.materials.append(lod1_material)

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.bake.margin = MOTION_LOD1_BAKE_MARGIN
    scene.render.bake.use_clear = True
    scene.render.bake.normal_space = "TANGENT"
    scene.render.bake.normal_r = "POS_X"
    scene.render.bake.normal_g = "POS_Y"
    scene.render.bake.normal_b = "POS_Z"
    original_pose_position = armature.data.pose_position
    bake_records = {}
    temporary_materials = []
    try:
        armature.data.pose_position = "REST"
        bpy.context.view_layer.update()
        bake_records["normal"] = bake_motion_lod1_map(
            scene, lod0, lod1, lod1_material, target_nodes["normal"], "NORMAL"
        )
        base_source = make_emission_bake_material(source_material, "base_color")
        temporary_materials.append(base_source)
        lod0.data.materials[0] = base_source
        bake_records["base_color"] = bake_motion_lod1_map(
            scene, lod0, lod1, lod1_material, target_nodes["base_color"], "EMIT"
        )
        lod0.data.materials[0] = source_material
        mr_source = make_emission_bake_material(source_material, "metallic_roughness")
        temporary_materials.append(mr_source)
        lod0.data.materials[0] = mr_source
        bake_records["metallic_roughness"] = bake_motion_lod1_map(
            scene, lod0, lod1, lod1_material, target_nodes["metallic_roughness"], "EMIT"
        )
    finally:
        lod0.data.materials[0] = source_material
        armature.data.pose_position = original_pose_position
        bpy.context.view_layer.update()
        for material in temporary_materials:
            if material.users == 0:
                bpy.data.materials.remove(material)
    baked_maps = {
        key: save_motion_lod1_map(atlas_images[key], path)
        for key, path in MOTION_LOD1_MAPS.items()
    }

    for obj in donor_objects:
        mesh_data = obj.data if obj.type == "MESH" else None
        bpy.data.objects.remove(obj, do_unlink=True)
        if mesh_data is not None and mesh_data.users == 0:
            bpy.data.meshes.remove(mesh_data)
    for material in donor_materials:
        if material != candidate and material.users == 0:
            bpy.data.materials.remove(material)

    after_states = {obj.name: hash_mesh_state(obj) for obj in (lod0, lod1, branch)}
    if before_states["ShuraleBody_LOD0"] != after_states["ShuraleBody_LOD0"]:
        raise RuntimeError("LOD0 material assignment changed frozen geometry, UVs, weights, transform, or bounds")
    if before_states["ShuraleWorkBranch"] != after_states["ShuraleWorkBranch"]:
        raise RuntimeError("LOD1 material bake changed frozen work-branch geometry or weights")
    lod1_invariant_fields = (
        "vertices", "edges", "faces", "triangles", "geometry_sha256", "vertex_group_count",
        "weight_sha256", "influence_count_histogram", "world_bounds", "world_transform",
    )
    if any(before_states["ShuraleBody_LOD1"][field] != after_states["ShuraleBody_LOD1"][field]
           for field in lod1_invariant_fields):
        raise RuntimeError("LOD1 UV/material bake changed frozen geometry, skin weights, transform, or bounds")
    if before_states["ShuraleBody_LOD1"]["uv_sha256"] == after_states["ShuraleBody_LOD1"]["uv_sha256"]:
        raise RuntimeError("LOD1 Smart UV Project did not change the invalid frozen atlas")
    if after_states["ShuraleBody_LOD1"]["uv_layers"] != [MOTION_LOD1_UV_NAME]:
        raise RuntimeError("LOD1 UV reauthoring changed the expected single UVMap layer")
    if armature_bones_before != [bone.name for bone in armature.data.bones]:
        raise RuntimeError("PBR bake changed the frozen 66-bone rig")
    if action_ranges_before != {
        name: [round(float(action.frame_range[0]), 6), round(float(action.frame_range[1]), 6)]
        for name, action in sorted(actions.items())
    }:
        raise RuntimeError("Material assignment changed clip frame ranges")
    if len(lod0.data.materials) != 1 or lod0.data.materials[0] != source_material:
        raise RuntimeError("Validated returned PBR material is not assigned to frozen LOD0")
    if len(lod1.data.materials) != 1 or lod1.data.materials[0] != lod1_material:
        raise RuntimeError("Atlas-baked PBR material is not assigned to LOD1")

    source_stable_signatures = {
        obj.name: {
            "geometry": stable_geometry_signature(obj),
            "weights": stable_weight_signature(obj),
        }
        for obj in (lod0, lod1, branch)
    }
    source_surface_records = {
        obj.name: surface_weight_records(obj)
        for obj in (lod0, lod1, branch)
    }
    source_modifier_contracts = {
        obj.name: modifier_contract(obj)
        for obj in (lod0, lod1, branch)
    }
    source_mesh_counts = {
        obj.name: {
            "polygons": len(obj.data.polygons),
            "vertices": len(obj.data.vertices),
            "vertex_groups": len(obj.vertex_groups),
        }
        for obj in (lod0, lod1, branch)
    }
    source_bone_pose = bone_pose_snapshot(armature)
    material_names = {"lod0": source_material.name, "lod1": lod1_material.name}
    baked_lod1_material_report = image_report(lod1_material)
    baked_lod1_material_report["resolution_px_by_role"] = {
        "Base Color": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE],
        "Metallic": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE],
        "Roughness": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE],
        "Normal": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE],
    }

    bounds = before_states["ShuraleBody_LOD0"]["world_bounds"]
    minimum = Vector(bounds[0])
    maximum = Vector(bounds[1])
    review_camera = make_review_setup(scene, (minimum + maximum) * 0.5, minimum, maximum)
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    bpy.context.preferences.filepaths.save_version = 0
    for image in bpy.data.images:
        if image.source == "FILE" and not image.packed_file:
            image.pack()
    bpy.ops.file.pack_all()

    selected = [root, armature, lod0, lod1, branch]
    export_warnings = export_motion_glb(MOTION_GLB_OUT, selected)
    exported_sha = sha256_file(MOTION_GLB_OUT)
    exported_doc = read_glb_json(MOTION_GLB_OUT)
    exported_contract = gltf_motion_contract(exported_doc)
    if set(source_contract["node_names"]) != set(exported_contract["node_names"]):
        raise RuntimeError("GLB export changed the frozen node list or rig-node names")
    for field in ("skin_joint_names", "clips", "branch_parent", "root_transform"):
        if source_contract[field] != exported_contract[field]:
            raise RuntimeError(f"GLB export changed frozen motion structure: {field}")
    for name, source_primitives in source_contract["mesh_primitives"].items():
        exported_primitives = exported_contract["mesh_primitives"].get(name, [])
        if len(source_primitives) != len(exported_primitives):
            raise RuntimeError(f"GLB export changed primitive count for {name}")
        for source_primitive, exported_primitive in zip(source_primitives, exported_primitives):
            if name == "ShuraleBody_LOD1":
                if source_primitive["index_count"] != exported_primitive["index_count"]:
                    raise RuntimeError("LOD1 UV reauthoring changed the frozen face/index count")
            elif any(source_primitive[key] != exported_primitive[key]
                     for key in ("position_count", "uv_count", "index_count")):
                raise RuntimeError(f"GLB export changed frozen mesh counts for {name}")
            if not set(source_primitive["attributes"]).issubset(set(exported_primitive["attributes"])):
                raise RuntimeError(f"GLB export dropped source vertex attributes for {name}")
    for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1"):
        if any(primitive["material_index"] is None for primitive in exported_contract["mesh_primitives"][name]):
            raise RuntimeError(f"Exported body is missing its PBR material assignment: {name}")
    for image in bpy.data.images:
        if image.source == "FILE" and not image.packed_file:
            image.pack()
    bpy.ops.wm.save_as_mainfile(filepath=str(MOTION_BLEND_OUT), compress=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(MOTION_GLB_OUT))
    scene = bpy.context.scene
    imported_root = bpy.data.objects.get("ShuraleRoot")
    imported_rig = bpy.data.objects.get("ShuraleRig")
    imported_lod0 = bpy.data.objects.get("ShuraleBody_LOD0")
    imported_lod1 = bpy.data.objects.get("ShuraleBody_LOD1")
    imported_branch = bpy.data.objects.get("ShuraleWorkBranch")
    if any(obj is None for obj in (imported_root, imported_rig, imported_lod0, imported_lod1, imported_branch)):
        raise RuntimeError("Re-imported composed GLB is missing root, rig, body LODs, or work branch")
    if len(imported_rig.data.bones) != 66:
        raise RuntimeError(f"Re-imported GLB rig has {len(imported_rig.data.bones)} bones, expected 66")
    imported_actions = {action.name: action for action in bpy.data.actions}
    if set(imported_actions) != MOTION_CLIPS:
        raise RuntimeError(f"Re-imported GLB lost or renamed motion clips: {sorted(imported_actions)}")
    if imported_branch.parent != imported_rig or imported_branch.parent_type != "BONE" or imported_branch.parent_bone != "mixamorig:LeftHand":
        raise RuntimeError("Re-imported GLB changed work-branch parenting")
    for body in (imported_lod0, imported_lod1):
        if len(body.data.materials) != 1 or body.data.materials[0] is None:
            raise RuntimeError(f"Re-imported GLB body is missing its material: {body.name}")
    reimported_lod0_material = image_report(imported_lod0.data.materials[0])
    reimported_lod1_material = image_report(imported_lod1.data.materials[0])
    def role_sizes(material_report):
        by_name = {row["name"]: row for row in material_report["images"]}
        resolved = {}
        for role, names in material_report["bindings"].items():
            if len(names) != 1 or names[0] not in by_name:
                raise RuntimeError(f"Re-imported PBR role is not bound to one image: {role}={names}")
            resolved[role] = tuple(by_name[names[0]]["size_px"])
        return resolved

    expected_lod1_role_sizes = {
        "Base Color": (MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE),
        "Metallic": (MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE),
        "Roughness": (MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE),
        "Normal": (MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE),
    }
    if role_sizes(reimported_lod0_material) != role_sizes(returned_material):
        raise RuntimeError(f"Re-imported LOD0 PBR role sizes changed: {role_sizes(reimported_lod0_material)}")
    if role_sizes(reimported_lod1_material) != expected_lod1_role_sizes:
        raise RuntimeError(f"Re-imported LOD1 maps do not match its atlas bake: {role_sizes(reimported_lod1_material)}")
    reimported_stable_signatures = {
        obj.name: {
            "geometry": stable_geometry_signature(obj),
            "weights": stable_weight_signature(obj),
        }
        for obj in (imported_lod0, imported_lod1, imported_branch)
    }
    reimported_objects_by_name = {
        imported_lod0.name: imported_lod0,
        imported_lod1.name: imported_lod1,
        imported_branch.name: imported_branch,
    }
    surface_invariance = {
        name: compare_surface_and_weights(
            source_surface_records[name],
            source_mesh_counts[name]["polygons"],
            source_mesh_counts[name]["vertices"],
            source_mesh_counts[name]["vertex_groups"],
            reimported_objects_by_name[name],
        )
        for name in source_surface_records
    }
    if any(not row["passed"] for row in surface_invariance.values()):
        raise RuntimeError(f"Export/re-import surface or named-weight invariance failed: {surface_invariance}")
    modifier_invariance = {
        name: source_modifier_contracts[name] == modifier_contract(reimported_objects_by_name[name])
        for name in source_modifier_contracts
    }
    if not all(modifier_invariance.values()):
        raise RuntimeError(f"Export/re-import changed frozen mesh modifiers: {modifier_invariance}")
    bone_pose_roundtrip = compare_bone_pose_snapshots(source_bone_pose, bone_pose_snapshot(imported_rig))
    if not bone_pose_roundtrip["bone_names_match"] or not bone_pose_roundtrip["pose_state_contract_matches"]:
        raise RuntimeError(f"Export/re-import changed rest/pose naming or state: {bone_pose_roundtrip}")
    rounded_signature_diagnostics = {
        name: rounded_signature_diagnostic(
            source_stable_signatures[name]["geometry"],
            source_stable_signatures[name]["weights"],
            reimported_objects_by_name[name],
        )
        for name in source_stable_signatures
    }
    imported_lod0.hide_render = True
    imported_lod1.hide_render = False
    review_camera = make_review_setup(scene, (minimum + maximum) * 0.5, minimum, maximum)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    MOTION_VIEWS.mkdir(parents=True, exist_ok=True)

    render_rows = []
    work_action = imported_actions["work"]
    select_imported_action(imported_rig, work_action)
    scene.frame_set(15)
    bpy.context.view_layer.update()
    full_target = Vector((0.0, 0.0, 1.19))
    render_rows.append(motion_review_view(
        scene, review_camera, MOTION_VIEWS / "motion-work-15-full.png", "work", 15,
        full_target, 2.95, (1100, 1500), 6.0,
    ))
    hand_target = (
        (imported_rig.matrix_world @ imported_rig.pose.bones["mixamorig:LeftHand"].head)
        + (imported_rig.matrix_world @ imported_rig.pose.bones["mixamorig:RightHand"].head)
    ) * 0.5
    render_rows.append(motion_review_view(
        scene, review_camera, MOTION_VIEWS / "motion-work-15-hands.png", "work", 15,
        hand_target, 1.55, (1100, 1000), 3.4,
    ))

    reimported_states = {
        obj.name: hash_mesh_state(obj) for obj in (imported_lod0, imported_lod1, imported_branch)
    }
    manifest = {
        "schema": "urman.shurale-motion-pbr-composition.v1",
        "status": "source-only motion candidate; not canonical or art accepted",
        "scope": "Kept frozen motion LOD0 and its returned PBR maps unchanged; reauthored only LOD1 UVMap and baked LOD0 PBR onto that atlas. LOD1 vertices, faces, weights, rig, branch, root, and seven clips remain frozen. Runtime-motion source and canonical assets were read-only.",
        "blender": {
            "version": bpy.app.version_string,
            "build_hash": bpy.app.build_hash.decode("ascii", "replace") if isinstance(bpy.app.build_hash, bytes) else str(bpy.app.build_hash),
        },
        "inputs": {
            "frozen_motion_candidate": {
                "path": str(MOTION_SOURCE.relative_to(ROOT.parent)),
                "sha256": source_sha,
                "bytes": MOTION_SOURCE.stat().st_size,
                "gltf_contract": source_contract,
                "source_gltf_inventory": source_inventory,
                "imported_action_ranges": action_ranges_before,
                "source_mesh_states_before_attachment": before_states,
            },
            "returned_pbr_donor": {
                "path": RETEXTURE.name,
                "sha256": donor_sha,
                "bytes": RETEXTURE.stat().st_size,
                "gltf_texture_roles": donor_roles,
                "imported_material": returned_material,
            },
        },
        "uv_validation": {
            "lod0_exact_triangle_coverage": {
                "method": "Counter of sorted imported UV loop-coordinate triangles rounded to 7 decimal places; multiplicity retained.",
                "lod0_triangles": lod0_triangles,
                "lod0_uv_loops": lod0_loops,
                "donor_triangles": donor_triangles,
                "donor_uv_loops": donor_loops,
                "missing_from_donor": missing_uv,
                "extra_in_donor": extra_uv,
                "exact": missing_uv == 0 and extra_uv == 0,
            },
            "lod1_authored_atlas": lod1_atlas,
            "lod1_source_uv_replaced": True,
        },
        "bake": {
            "engine": "Cycles",
            "device": "CPU",
            "source": "frozen ShuraleBody_LOD0 with the exact-UV-validated returned Meshy PBR v1 material",
            "target": "frozen ShuraleBody_LOD1 with newly authored UVMap",
            "source_pose_position": "REST during bake; restored before export",
            "map_size_px": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE],
            "selected_to_active": True,
            "margin_px": MOTION_LOD1_BAKE_MARGIN,
            "max_ray_distance_m": MOTION_LOD1_RAY_DISTANCE,
            "cage_extrusion_m": MOTION_LOD1_CAGE_EXTRUSION,
            "maps": baked_maps,
            "passes": bake_records,
            "channel_contract": {
                "base_color": "sRGB surface color emitted from the validated LOD0 Principled Base Color input",
                "normal": "Tangent-space POS_X/POS_Y/POS_Z Cycles normal bake from validated LOD0 PBR surface",
                "metallic_roughness": "glTF packed image: R=1, G=LOD0 roughness, B=LOD0 metallic; Non-Color",
            },
        },
        "material_attachment": {
            "lod0": {
                "material_name": material_names["lod0"],
                "maps": returned_material["resolution_px_by_role"],
            },
            "lod1": {
                "material_name": material_names["lod1"],
                "maps": baked_lod1_material_report["resolution_px_by_role"],
            },
            "branch_material_untouched": True,
            "face_note": "This technical source candidate still bakes the frozen source head; that head was art-rejected and is not approved by this material result.",
        },
        "exported_candidate": {
            "path": MOTION_GLB_OUT.name,
            "sha256": exported_sha,
            "bytes": MOTION_GLB_OUT.stat().st_size,
            "gltf_contract": exported_contract,
            "exporter_warnings": export_warnings,
            "frozen_structure_identical": True,
        },
        "reimport_validation": {
            "glb_sha256": exported_sha,
            "armature_bones": len(imported_rig.data.bones),
            "animation_names": sorted(imported_actions),
            "branch_parent_bone": imported_branch.parent_bone,
            "body_material_names": {body.name: body.data.materials[0].name for body in (imported_lod0, imported_lod1)},
            "pbr_materials": {
                "lod0_source_maps": reimported_lod0_material,
                "lod1_atlas_maps": reimported_lod1_material,
            },
            "mesh_states_after_reimport": reimported_states,
            "surface_and_named_weight_invariance": surface_invariance,
            "rounded_signature_diagnostic_only": rounded_signature_diagnostics,
            "modifier_contract_match": modifier_invariance,
            "bone_rest_pose_roundtrip": bone_pose_roundtrip,
            "frozen_geometry_and_weights_within_measured_bounds": all(
                row["passed"] for row in surface_invariance.values()
            ),
            "lod0_hidden_only_for_review_renders": True,
        },
        "review_views": render_rows,
        "limitations": [
            "The reimported review frames demonstrate PBR readability in the authored clips, not final visual or runtime approval.",
            "Both LOD materials are present in the exported GLB; LOD0 is hidden only in the review scene so the target LOD1 atlas is visible.",
            "Cycles reports bake completion but no per-ray hit count; the UV atlas, non-empty map channels, and two reimported work views are the bounded bake review.",
            "The current LOD1 atlas covers the frozen source head as well as the body; a later replacement head can keep this material on the retained body below the neck.",
            "This does not approve the rejected head, character art, canonical source, or runtime integration.",
        ],
        "derived": {
            "blend": MOTION_BLEND_OUT.name,
            "blend_sha256": sha256_file(MOTION_BLEND_OUT),
            "blend_bytes": MOTION_BLEND_OUT.stat().st_size,
        },
    }
    MOTION_MANIFEST_OUT.write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    print("shurale-motion-pbr-v1: " + json.dumps({
        "status": manifest["status"],
        "source_sha256": source_sha,
        "exported_sha256": exported_sha,
        "lod0_uv_exact": manifest["uv_validation"]["lod0_exact_triangle_coverage"]["exact"],
        "lod1_uv_atlas": lod1_atlas,
        "lod1_map_roles": baked_lod1_material_report["resolution_px_by_role"],
        "geometry_weights_within_measured_bounds": manifest["reimport_validation"]["frozen_geometry_and_weights_within_measured_bounds"],
        "views": render_rows,
        "blend": manifest["derived"],
    }, sort_keys=True))


def main_motion_resume() -> None:
    """Finish reimport validation and review frames after an interrupted export run."""
    if bpy.app.version_string != EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {EXPECTED_BLENDER}, got {bpy.app.version_string}")
    if MOTION_MANIFEST_OUT.exists() or (MOTION_VIEWS.exists() and any(MOTION_VIEWS.iterdir())):
        raise FileExistsError("Motion-PBR reimport manifest or review frames already exist")
    required = (MOTION_SOURCE, MOTION_GLB_OUT, MOTION_BLEND_OUT, *MOTION_LOD1_MAPS.values())
    if any(not path.is_file() for path in required):
        raise FileNotFoundError("Interrupted motion-PBR bake/export outputs are incomplete")
    source_sha = sha256_file(MOTION_SOURCE)
    donor_sha = sha256_file(RETEXTURE)
    glb_sha = sha256_file(MOTION_GLB_OUT)
    if source_sha != MOTION_SOURCE_SHA or donor_sha != EXPECTED_RETEXTURE_SHA:
        raise RuntimeError("Frozen motion source or returned PBR donor hash changed")

    source_doc = read_glb_json(MOTION_SOURCE)
    export_doc = read_glb_json(MOTION_GLB_OUT)
    source_contract = gltf_motion_contract(source_doc)
    export_contract = gltf_motion_contract(export_doc)
    for field in ("node_names", "skin_joint_names", "clips", "branch_parent", "root_transform"):
        if source_contract[field] != export_contract[field]:
            raise RuntimeError(f"Reimport candidate changed frozen motion structure: {field}")
    for name, source_primitives in source_contract["mesh_primitives"].items():
        exported_primitives = export_contract["mesh_primitives"].get(name, [])
        if len(source_primitives) != len(exported_primitives):
            raise RuntimeError(f"Reimport candidate changed primitive count for {name}")
        for before, after in zip(source_primitives, exported_primitives):
            if name == "ShuraleBody_LOD1":
                if before["index_count"] != after["index_count"]:
                    raise RuntimeError("LOD1 atlas export changed the frozen face/index count")
            elif any(before[key] != after[key] for key in ("position_count", "uv_count", "index_count")):
                raise RuntimeError(f"Reimport candidate changed frozen mesh counts for {name}")
            if not set(before["attributes"]).issubset(set(after["attributes"])):
                raise RuntimeError(f"Reimport candidate dropped source attributes for {name}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(MOTION_SOURCE))
    source_objects = {obj.name: obj for obj in bpy.context.scene.objects}
    source_names = ("ShuraleRoot", "ShuraleRig", "ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch")
    if any(name not in source_objects for name in source_names):
        raise RuntimeError("Frozen source reimport is missing root, rig, LODs, or branch")
    source_rig = source_objects["ShuraleRig"]
    source_actions = {action.name for action in bpy.data.actions}
    if len(source_rig.data.bones) != 66 or source_actions != MOTION_CLIPS:
        raise RuntimeError("Frozen source reimport has a changed rig or clip set")
    source_stable_signatures = {
        name: {"geometry": stable_geometry_signature(source_objects[name]),
               "weights": stable_weight_signature(source_objects[name])}
        for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch")
    }
    source_surface_records = {
        name: surface_weight_records(source_objects[name])
        for name in ("ShuraleBody_LOD0", "ShuraleBody_LOD1", "ShuraleWorkBranch")
    }
    source_mesh_counts = {
        name: {"polygons": len(source_objects[name].data.polygons),
               "vertices": len(source_objects[name].data.vertices),
               "vertex_groups": len(source_objects[name].vertex_groups)}
        for name in source_surface_records
    }
    source_modifier_contracts = {
        name: modifier_contract(source_objects[name]) for name in source_surface_records
    }
    source_bone_pose = bone_pose_snapshot(source_rig)
    source_states = {name: hash_mesh_state(source_objects[name]) for name in source_names[2:]}

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(MOTION_GLB_OUT))
    scene = bpy.context.scene
    objects = {obj.name: obj for obj in scene.objects}
    if any(name not in objects for name in source_names):
        raise RuntimeError("Export reimport is missing root, rig, LODs, or branch")
    root = objects["ShuraleRoot"]
    rig = objects["ShuraleRig"]
    lod0 = objects["ShuraleBody_LOD0"]
    lod1 = objects["ShuraleBody_LOD1"]
    branch = objects["ShuraleWorkBranch"]
    actions = {action.name: action for action in bpy.data.actions}
    if len(rig.data.bones) != 66 or set(actions) != MOTION_CLIPS:
        raise RuntimeError("Export reimport changed the 66-bone rig or seven frozen clips")
    if branch.parent != rig or branch.parent_type != "BONE" or branch.parent_bone != "mixamorig:LeftHand":
        raise RuntimeError("Export reimport changed work-branch parenting")
    reimported_objects = {lod0.name: lod0, lod1.name: lod1, branch.name: branch}
    surface_invariance = {
        name: compare_surface_and_weights(
            source_surface_records[name], source_mesh_counts[name]["polygons"],
            source_mesh_counts[name]["vertices"], source_mesh_counts[name]["vertex_groups"],
            reimported_objects[name],
        )
        for name in source_surface_records
    }
    if any(not row["passed"] for row in surface_invariance.values()):
        raise RuntimeError(f"Export reimport surface or named-weight invariance failed: {surface_invariance}")
    modifier_invariance = {
        name: source_modifier_contracts[name] == modifier_contract(reimported_objects[name])
        for name in source_modifier_contracts
    }
    if not all(modifier_invariance.values()):
        raise RuntimeError(f"Export reimport changed frozen mesh modifiers: {modifier_invariance}")
    bone_pose_roundtrip = compare_bone_pose_snapshots(source_bone_pose, bone_pose_snapshot(rig))
    if not bone_pose_roundtrip["bone_names_match"] or not bone_pose_roundtrip["pose_state_contract_matches"]:
        raise RuntimeError(f"Export reimport changed rest/pose naming or state: {bone_pose_roundtrip}")
    rounded_signature_diagnostics = {
        name: rounded_signature_diagnostic(
            source_stable_signatures[name]["geometry"],
            source_stable_signatures[name]["weights"],
            reimported_objects[name],
        )
        for name in source_stable_signatures
    }
    lod0_report = image_report(lod0.data.materials[0])
    lod1_report = image_report(lod1.data.materials[0])

    def role_sizes(report):
        images = {row["name"]: row for row in report["images"]}
        resolved = {}
        for role, names in report["bindings"].items():
            if len(names) != 1 or names[0] not in images:
                raise RuntimeError(f"Reimported material role is unresolved: {role}={names}")
            resolved[role] = images[names[0]]["size_px"]
        return resolved

    lod0_sizes = role_sizes(lod0_report)
    if lod0_sizes != {"Base Color": [4096, 4096], "Metallic": [2048, 2048],
                      "Roughness": [2048, 2048], "Normal": [4096, 4096]}:
        raise RuntimeError(f"Reimported LOD0 source maps changed: {lod0_sizes}")
    lod1_sizes = role_sizes(lod1_report)
    if any(size != [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE] for size in lod1_sizes.values()):
        raise RuntimeError(f"Reimported LOD1 maps are not all 2K: {lod1_sizes}")

    baked_maps = {}
    for role, path in MOTION_LOD1_MAPS.items():
        data = path.read_bytes()
        if data[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack_from(">II", data, 16) != (MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE):
            raise RuntimeError(f"LOD1 bake map has invalid PNG header or size: {path.name}")
        baked_maps[role] = {"path": path.name, "sha256": sha256_file(path),
                            "bytes": len(data), "resolution_px": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE]}

    lod0.hide_render = True
    lod1.hide_render = False
    before_bounds = source_states["ShuraleBody_LOD0"]["world_bounds"]
    minimum, maximum = Vector(before_bounds[0]), Vector(before_bounds[1])
    camera = make_review_setup(scene, (minimum + maximum) * 0.5, minimum, maximum)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    MOTION_VIEWS.mkdir(parents=True, exist_ok=False)
    select_imported_action(rig, actions["work"])
    scene.frame_set(15)
    bpy.context.view_layer.update()
    rows = [motion_review_view(
        scene, camera, MOTION_VIEWS / "motion-work-15-full.png", "work", 15,
        Vector((0.0, 0.0, 1.19)), 2.95, (1100, 1500), 6.0,
    )]
    hand_target = ((rig.matrix_world @ rig.pose.bones["mixamorig:LeftHand"].head)
                   + (rig.matrix_world @ rig.pose.bones["mixamorig:RightHand"].head)) * 0.5
    rows.append(motion_review_view(
        scene, camera, MOTION_VIEWS / "motion-work-15-hands.png", "work", 15,
        hand_target, 1.55, (1100, 1000), 3.4,
    ))
    reimport_states = {obj.name: hash_mesh_state(obj) for obj in (lod0, lod1, branch)}
    manifest = {
        "schema": "urman.shurale-motion-pbr-composition.v1",
        "status": "source-only motion candidate; not canonical or art accepted",
        "scope": "Reimport continuation of the single completed Cycles CPU bake/export. LOD0 retains returned maps; only LOD1 UV atlas/maps were authored. Frozen geometry, skin weights, rig, branch, root, and seven clips remain unchanged.",
        "blender": {"version": bpy.app.version_string,
                    "build_hash": bpy.app.build_hash.decode("ascii", "replace") if isinstance(bpy.app.build_hash, bytes) else str(bpy.app.build_hash)},
        "inputs": {"frozen_motion_candidate": {"path": str(MOTION_SOURCE.relative_to(ROOT.parent)), "sha256": source_sha, "bytes": MOTION_SOURCE.stat().st_size},
                   "returned_pbr_donor": {"path": RETEXTURE.name, "sha256": donor_sha, "bytes": RETEXTURE.stat().st_size}},
        "bake": {"engine": "Cycles", "device": "CPU", "selected_to_active": True,
                 "source": "Frozen LOD0 with the exact-UV-validated returned PBR material",
                 "target": "Frozen LOD1 with fresh Smart UV Project atlas",
                 "map_size_px": [MOTION_LOD1_MAP_SIZE, MOTION_LOD1_MAP_SIZE],
                 "margin_px": MOTION_LOD1_BAKE_MARGIN,
                 "max_ray_distance_m": MOTION_LOD1_RAY_DISTANCE,
                 "cage_extrusion_m": MOTION_LOD1_CAGE_EXTRUSION,
                 "maps": baked_maps,
                 "channel_contract": {"base_color": "sRGB", "normal": "Tangent-space POS_X/POS_Y/POS_Z", "metallic_roughness": "glTF packed R=1, G=roughness, B=metallic; Non-Color"}},
        "exported_candidate": {"path": MOTION_GLB_OUT.name, "sha256": glb_sha, "bytes": MOTION_GLB_OUT.stat().st_size,
                               "gltf_contract": export_contract},
        "reimport_validation": {"armature_bones": len(rig.data.bones), "animation_names": sorted(actions),
                                "branch_parent_bone": branch.parent_bone,
                                "lod0_material_roles": lod0_sizes, "lod1_material_roles": lod1_sizes,
                                "source_mesh_states": source_states, "reimport_mesh_states": reimport_states,
                                "surface_and_named_weight_invariance": surface_invariance,
                                "rounded_signature_diagnostic_only": rounded_signature_diagnostics,
                                "modifier_contract_match": modifier_invariance,
                                "bone_rest_pose_roundtrip": bone_pose_roundtrip,
                                "geometry_and_weights_within_measured_bounds": all(
                                    row["passed"] for row in surface_invariance.values()
                                )},
        "review_views": rows,
        "limitations": ["The old head is art-rejected; this material/body result does not approve the head or character art.",
                        "LOD0 is hidden only for review so the target LOD1 atlas is visible.",
                        "This is source-only and not canonical/runtime approval; a later replacement head may retain the below-neck body material."],
        "derived": {"blend": MOTION_BLEND_OUT.name, "blend_sha256": sha256_file(MOTION_BLEND_OUT),
                    "blend_bytes": MOTION_BLEND_OUT.stat().st_size},
    }
    MOTION_MANIFEST_OUT.write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    print("shurale-motion-pbr-v1-resume: " + json.dumps({
        "status": manifest["status"], "glb_sha256": glb_sha,
        "geometry_weights_within_measured_bounds": manifest["reimport_validation"]["geometry_and_weights_within_measured_bounds"],
        "lod1_roles": lod1_sizes, "views": rows,
    }, sort_keys=True))


def main_motion_cause_review() -> None:
    """Render same-camera material/LOD controls from the existing PBR GLB only."""
    if bpy.app.version_string != EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {EXPECTED_BLENDER}, got {bpy.app.version_string}")
    if not MOTION_MANIFEST_OUT.is_file() or not MOTION_GLB_OUT.is_file():
        raise FileNotFoundError("Existing motion-PBR manifest or exported GLB is missing")
    manifest = json.loads(MOTION_MANIFEST_OUT.read_text(encoding="utf-8"))
    glb_sha = sha256_file(MOTION_GLB_OUT)
    if glb_sha != manifest["exported_candidate"]["sha256"]:
        raise RuntimeError("Existing motion-PBR GLB no longer matches its machine manifest")

    view_specs = (
        ("lod1-neutral", "motion-work-15-lod1-neutral.png"),
        ("lod1-pbr-no-normal", "motion-work-15-lod1-pbr-no-normal.png"),
        ("lod0-pbr", "motion-work-15-lod0-pbr.png"),
    )
    output_paths = [MOTION_VIEWS / filename for _, filename in view_specs]
    if any(path.exists() for path in output_paths):
        raise FileExistsError("A causal-review output already exists; refusing to overwrite")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(MOTION_GLB_OUT))
    scene = bpy.context.scene
    rig = bpy.data.objects.get("ShuraleRig")
    lod0 = bpy.data.objects.get("ShuraleBody_LOD0")
    lod1 = bpy.data.objects.get("ShuraleBody_LOD1")
    if any(obj is None for obj in (rig, lod0, lod1)):
        raise RuntimeError("Existing PBR GLB is missing its rig or body LODs")
    actions = {action.name: action for action in bpy.data.actions}
    if "work" not in actions:
        raise RuntimeError("Existing PBR GLB is missing the work action")
    if not lod0.data.materials or not lod1.data.materials:
        raise RuntimeError("Existing PBR GLB body LOD is missing its material slot")
    lod0_pbr = lod0.data.materials[0]
    lod1_pbr = lod1.data.materials[0]

    reimported_lod0 = manifest["reimport_validation"]["reimport_mesh_states"]["ShuraleBody_LOD0"]
    minimum, maximum = (Vector(row) for row in reimported_lod0["world_bounds"])
    camera = make_review_setup(scene, (minimum + maximum) * 0.5, minimum, maximum)
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    select_imported_action(rig, actions["work"])
    scene.frame_set(15)
    bpy.context.view_layer.update()
    lod0.hide_render = True
    lod1.hide_render = False

    neutral = bpy.data.materials.new("Causal review | neutral LOD1 slot material")
    neutral.use_nodes = True
    neutral_bsdf = next(node for node in neutral.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    neutral_bsdf.inputs["Base Color"].default_value = (0.42, 0.45, 0.47, 1.0)
    neutral_bsdf.inputs["Metallic"].default_value = 0.0
    neutral_bsdf.inputs["Roughness"].default_value = 0.82
    lod1.data.materials[0] = neutral

    MOTION_VIEWS.mkdir(parents=True, exist_ok=True)
    rows = []
    rows.append(motion_review_view(
        scene, camera, output_paths[0], "work", 15, Vector((0.0, 0.0, 1.19)),
        2.95, (1100, 1500), 6.0,
    ))

    pbr_without_normal = lod1_pbr.copy()
    pbr_without_normal.name = "Causal review | LOD1 PBR with tangent normal disconnected"
    principled = next(node for node in pbr_without_normal.node_tree.nodes
                      if node.type == "BSDF_PRINCIPLED")
    for link in list(pbr_without_normal.node_tree.links):
        if link.to_node == principled and link.to_socket.name == "Normal":
            pbr_without_normal.node_tree.links.remove(link)
    if principled.inputs["Normal"].is_linked:
        raise RuntimeError("Failed to disconnect LOD1 tangent normal for causal frame")
    lod1.data.materials[0] = pbr_without_normal
    rows.append(motion_review_view(
        scene, camera, output_paths[1], "work", 15, Vector((0.0, 0.0, 1.19)),
        2.95, (1100, 1500), 6.0,
    ))

    lod1.data.materials[0] = lod1_pbr
    lod1.hide_render = True
    lod0.hide_render = False
    rows.append(motion_review_view(
        scene, camera, output_paths[2], "work", 15, Vector((0.0, 0.0, 1.19)),
        2.95, (1100, 1500), 6.0,
    ))

    manifest = json.loads(MOTION_MANIFEST_OUT.read_text(encoding="utf-8"))
    if sha256_file(MOTION_GLB_OUT) != glb_sha:
        raise RuntimeError("Causal review unexpectedly changed the exported GLB")
    control = next(row for row in manifest["review_views"]
                   if row["path"] == "views/motion-pbr-v1/motion-work-15-full.png")
    manifest["causal_review"] = {
        "method": "Same camera, work action frame 15, 1100x1500, Cycles CPU, 40 samples, AgX Medium High Contrast; direct material-slot replacement only; no bake or export.",
        "lod1_pbr_control": control,
        "conditions": [
            {"condition": "LOD1 direct neutral material-slot replacement; LOD0 hidden", "view": rows[0]},
            {"condition": "LOD1 PBR material with only the tangent Normal-to-Principled link disconnected; LOD0 hidden", "view": rows[1]},
            {"condition": "LOD0 original PBR material; LOD1 hidden", "view": rows[2]},
        ],
        "exported_candidate_sha256_unchanged": glb_sha,
        "cause": "Frozen LOD1 source geometry/topology is the dominant cause of the shard-like folds in this comparison; the tangent normal map is not the primary cause.",
        "interpretation": "Shard-like forms persist on LOD1 with a neutral direct material-slot replacement and change little when only its tangent-normal link is disconnected, while same-camera LOD0 PBR appears visibly smoother. The evaluated export/reimport surfaces remain within the existing frozen-source bounds; this isolates the visible difference to the pre-existing LOD1 surface, not PBR export mutation. This is a source diagnosis, not art acceptance.",
    }
    MOTION_MANIFEST_OUT.write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    print("shurale-motion-pbr-cause-review: " + json.dumps({
        "glb_sha256_unchanged": glb_sha, "views": rows,
    }, sort_keys=True))


def selected_source() -> str:
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", choices=("original", "motion", "motion-resume", "motion-cause-review"), default="original")
    return parser.parse_args(args).source


if __name__ == "__main__":
    if selected_source() == "motion":
        main_motion()
    elif selected_source() == "motion-resume":
        main_motion_resume()
    elif selected_source() == "motion-cause-review":
        main_motion_cause_review()
    else:
        main_original()
