"""Source-only eye-material study on the frozen Shurale surface-v3 blend.

This keeps the authored mesh, eye seating, rig, pose, branch and scene lights
unchanged. It replaces only the native eye material nodes in a duplicate blend
and renders the established surface-v3 face view.
"""

from __future__ import annotations

import array
import hashlib
import json
import math
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[6]
OUT_DIR = Path(__file__).resolve().parent
INPUT_BLEND = ROOT / "assets/source/blender/photoworlds/W01/shurale_surface_v1/shurale-surface-v3.blend"
EXPECTED_INPUT_SHA256 = "258f0cdb64d6d47f12cf25e56c4d7b781afc63110a2dd537d40a3222dcaaf335"
TEXTURE_PATH = OUT_DIR / "shurale-eye-gaze-v1-albedo-2k.png"
PREVIEW_PATH = OUT_DIR / "shurale-eye-gaze-v1-face.png"
BLEND_PATH = OUT_DIR / "shurale-eye-gaze-v1.blend"

IMAGE_SIZE = 2048
EYE_ATLASES = {
    # The eye groups are discrete closed MPFB sphere components. Their actual
    # forward poles were sampled from the evaluated V6 eye meshes and UVMap.
    "left": {
        "island": (0.76008, 0.78543, 0.93157, 0.95700),
        "front_cap_uv": (0.76733, 0.95105),
    },
    "right": {
        "island": (0.78798, 0.81332, 0.93157, 0.95700),
        "front_cap_uv": (0.80607, 0.95105),
    },
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def linear_from_srgb_byte(value: int) -> float:
    value = value / 255.0
    if value <= 0.04045:
        return value / 12.92
    return ((value + 0.055) / 1.055) ** 2.4


def rgba_from_srgb(hex_rgb: str) -> tuple[float, float, float, float]:
    channels = tuple(int(hex_rgb[index : index + 2], 16) for index in (1, 3, 5))
    return tuple(linear_from_srgb_byte(channel) for channel in channels) + (1.0,)


def smoothstep(edge0: float, edge1: float, value: float) -> float:
    if value <= edge0:
        return 0.0
    if value >= edge1:
        return 1.0
    t = (value - edge0) / (edge1 - edge0)
    return t * t * (3.0 - 2.0 * t)


def eye_texture() -> bpy.types.Image:
    image = bpy.data.images.new(
        "Shurale Eye Gaze V1 | muted sclera and umber iris",
        width=IMAGE_SIZE,
        height=IMAGE_SIZE,
        alpha=False,
        float_buffer=False,
    )
    image.colorspace_settings.name = "sRGB"

    # Muted warm ash sclera, desaturated umber iris, a restrained limbal ring,
    # and a deep brown pupil. The iris is small in the existing MPFB UV islands.
    background = rgba_from_srgb("#645b52")
    sclera = rgba_from_srgb("#807366")
    iris = rgba_from_srgb("#514332")
    pupil = rgba_from_srgb("#100d0a")
    limbal = rgba_from_srgb("#29231d")
    pixels = array.array("f", background) * (IMAGE_SIZE * IMAGE_SIZE)

    for eye in EYE_ATLASES.values():
        u_min, u_max, v_min, v_max = eye["island"]
        u0, v0 = eye["front_cap_uv"]
        # Extend the sclera to the whole existing sphere island. No UVs or mesh
        # positions are changed; the visible eye cap remains where authored.
        x0 = max(0, int(math.floor(u_min * IMAGE_SIZE)) - 2)
        x1 = min(IMAGE_SIZE - 1, int(math.ceil(u_max * IMAGE_SIZE)) + 2)
        y0 = max(0, int(math.floor(v_min * IMAGE_SIZE)) - 2)
        y1 = min(IMAGE_SIZE - 1, int(math.ceil(v_max * IMAGE_SIZE)) + 2)
        for y in range(y0, y1 + 1):
            row = y * IMAGE_SIZE
            for x in range(x0, x1 + 1):
                offset = (row + x) * 4
                pixels[offset : offset + 4] = array.array("f", sclera)

        # The iris center sits at the measured front cap, not the UV-island
        # center. Soft boundaries and restrained radial fibers avoid a graphic
        # ring or bright supernatural eye.
        radius_outer = 0.00525
        radius_iris = 0.00470
        radius_pupil = 0.00172
        spread_u = 0.0100
        spread_v = 0.0100
        ix0 = max(x0, int((u0 - radius_outer - 0.001) * IMAGE_SIZE))
        ix1 = min(x1, int((u0 + radius_outer + 0.001) * IMAGE_SIZE) + 1)
        iy0 = max(y0, int((v0 - radius_outer - 0.001) * IMAGE_SIZE))
        iy1 = min(y1, int((v0 + radius_outer + 0.001) * IMAGE_SIZE) + 1)
        for y in range(iy0, iy1 + 1):
            v = y / IMAGE_SIZE
            for x in range(ix0, ix1 + 1):
                u = x / IMAGE_SIZE
                du = u - u0
                dv = v - v0
                radius = math.sqrt((du / spread_u) ** 2 + (dv / spread_v) ** 2)
                color = sclera
                if radius <= radius_outer:
                    # A quiet outer iris boundary fades into sclera, then into
                    # a low-contrast brown/olive iris.
                    iris_weight = 1.0 - smoothstep(radius_iris - 0.00038, radius_iris, radius)
                    ring_weight = (
                        smoothstep(radius_iris - 0.00030, radius_iris, radius)
                        * (1.0 - smoothstep(radius_outer - 0.00032, radius_outer, radius))
                    )
                    angle = math.atan2(dv / spread_v, du / spread_u)
                    fiber = 1.0 + 0.075 * math.sin(angle * 24.0 + radius * 870.0)
                    fiber += 0.035 * math.sin(angle * 41.0 - radius * 510.0)
                    iris_color = tuple(max(0.0, min(1.0, component * fiber)) for component in iris[:3]) + (1.0,)
                    color = tuple(
                        sclera[channel] * (1.0 - iris_weight) + iris_color[channel] * iris_weight
                        for channel in range(3)
                    ) + (1.0,)
                    color = tuple(
                        color[channel] * (1.0 - ring_weight) + limbal[channel] * ring_weight
                        for channel in range(3)
                    ) + (1.0,)

                    pupil_weight = 1.0 - smoothstep(radius_pupil - 0.00020, radius_pupil, radius)
                    color = tuple(
                        color[channel] * (1.0 - pupil_weight) + pupil[channel] * pupil_weight
                        for channel in range(3)
                    ) + (1.0,)
                offset = (y * IMAGE_SIZE + x) * 4
                pixels[offset : offset + 4] = array.array("f", color)

    image.pixels = pixels
    image.filepath_raw = str(TEXTURE_PATH)
    image.file_format = "PNG"
    image.save()
    image.pack()
    return image


def geometry_snapshot(body: bpy.types.Object, rig: bpy.types.Object, branch: bpy.types.Object) -> dict:
    mesh = body.data
    digest = hashlib.sha256()
    for vertex in mesh.vertices:
        digest.update(bytes(memoryview(array.array("f", vertex.co))))
    for edge in mesh.edges:
        digest.update(bytes(memoryview(array.array("i", edge.vertices))))
    for polygon in mesh.polygons:
        digest.update(bytes(memoryview(array.array("i", polygon.vertices))))
    return {
        "bodyVertexCount": len(mesh.vertices),
        "bodyEdgeCount": len(mesh.edges),
        "bodyFaceCount": len(mesh.polygons),
        "bodyBaseTopologySHA256": digest.hexdigest(),
        "shapeKeyNames": list(mesh.shape_keys.key_blocks.keys()),
        "shapeKeyValues": {key.name: float(key.value) for key in mesh.shape_keys.key_blocks},
        "rigBoneNames": [bone.name for bone in rig.data.bones],
        "rigPosePosition": rig.data.pose_position,
        "branchWorldMatrix": [list(row) for row in branch.matrix_world],
    }


def assign_eye_material(body: bpy.types.Object, image: bpy.types.Image) -> None:
    material = next(
        material
        for material in body.data.materials
        if material and "dark wet non-emissive eyes" in material.name
    )
    material.name = "Shurale | muted living eye study v1"
    material.diffuse_color = rgba_from_srgb("#766b60")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    nodes.clear()

    coordinates = nodes.new("ShaderNodeUVMap")
    coordinates.name = "Existing MPFB eye UVMap"
    coordinates.uv_map = "UVMap"
    coordinates.location = (-620, 120)
    texture = nodes.new("ShaderNodeTexImage")
    texture.name = "Eye gaze V1 muted sclera and umber iris"
    texture.image = image
    texture.interpolation = "Linear"
    texture.extension = "EXTEND"
    texture.location = (-390, 120)
    shader = nodes.new("ShaderNodeBsdfPrincipled")
    shader.name = "Wet but restrained eye surface"
    shader.location = (-100, 120)
    shader.inputs["Roughness"].default_value = 0.21
    shader.inputs["Metallic"].default_value = 0.0
    shader.inputs["Specular IOR Level"].default_value = 0.46
    shader.inputs["Coat Weight"].default_value = 0.16
    shader.inputs["Coat Roughness"].default_value = 0.08
    shader.inputs["IOR"].default_value = 1.33
    shader.inputs["Emission Color"].default_value = (0.0, 0.0, 0.0, 1.0)
    output = nodes.new("ShaderNodeOutputMaterial")
    output.location = (180, 120)
    links.new(coordinates.outputs["UV"], texture.inputs["Vector"])
    links.new(texture.outputs["Color"], shader.inputs["Base Color"])
    links.new(shader.outputs["BSDF"], output.inputs["Surface"])


def main() -> None:
    actual_sha = sha256(INPUT_BLEND)
    if actual_sha != EXPECTED_INPUT_SHA256:
        raise RuntimeError(f"Frozen surface-v3 input SHA changed: {actual_sha}")
    bpy.ops.wm.open_mainfile(filepath=str(INPUT_BLEND))

    body = bpy.data.objects.get("ShuraleCharacterBodyV6")
    rig = bpy.data.objects.get("ShuraleCharacterRigV6")
    branch = bpy.data.objects.get("StagingOnly_Branch_ExcludeFromRuntime")
    if not body or not rig or not branch:
        raise RuntimeError("Frozen surface-v3 source is missing body, rig, or working branch")
    if body.data.uv_layers.active is None or body.data.uv_layers.active.name != "UVMap":
        raise RuntimeError("Expected the frozen native eye UVMap")
    eye_material = next(
        (material for material in body.data.materials if material and "dark wet non-emissive eyes" in material.name),
        None,
    )
    if eye_material is None:
        raise RuntimeError("Expected the native MPFB eye material slot")

    before = geometry_snapshot(body, rig, branch)
    image = eye_texture()
    assign_eye_material(body, image)
    after = geometry_snapshot(body, rig, branch)
    if before != after:
        raise RuntimeError("Eye material study unexpectedly changed body, rig, pose, shape keys, or branch")

    # Match the existing surface-v3 face preview camera, lighting, render engine,
    # output dimensions and color transform exactly.
    scene = bpy.context.scene
    camera = scene.camera
    if camera is None:
        raise RuntimeError("Frozen surface-v3 scene has no active camera")
    camera.data.ortho_scale = 1.58
    camera.location = (1.4, -5.5, 2.55)
    target = Vector((0.0, -0.38, 1.82))
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 48
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1500
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.render.filepath = str(PREVIEW_PATH)
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True)

    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_PATH), compress=True)
    manifest = {
        "study": "Shurale eye gaze v1, source-only material study",
        "inputBlend": str(INPUT_BLEND.relative_to(ROOT)),
        "inputSHA256": actual_sha,
        "outputBlend": BLEND_PATH.name,
        "outputBlendSHA256": sha256(BLEND_PATH),
        "eyeTexture": TEXTURE_PATH.name,
        "eyeTextureSHA256": sha256(TEXTURE_PATH),
        "preview": PREVIEW_PATH.name,
        "previewSHA256": sha256(PREVIEW_PATH),
        "baselinePreview": "../shurale_surface_v1/shurale-surface-v3-face.png",
        "baselinePreviewSHA256": "9554ec47410407f1f4b75f603f85e8f3c725f7f26add100a993011728ae79f20",
        "geometryRigPoseSnapshot": after,
        "eyeGeometry": {
            "source": "Native closed MPFB eye-sphere components within the body mesh; 72 vertices and 70 faces per eye before runtime LOD reduction",
            "materialOnly": True,
            "uvMap": "UVMap",
            "measuredFrontCapUV": {key: value["front_cap_uv"] for key, value in EYE_ATLASES.items()},
            "baseInputLicense": "MPFB v2.0.17 generated base mesh/targets/rig/weights: CC0 1.0 Universal; source manifest archive SHA c8ccfc6269f82cf95661ef81475ddd5a8586f70810ba58940a3d26f7fc281d17",
            "newExternalAssets": False,
            "eyeSeatingChanged": False,
            "irisMaterial": "Original muted ash sclera, desaturated umber iris, soft dark limbal ring and near-black pupil; non-emissive, no glow or painted catchlight",
        },
        "changeBoundary": "Only the existing eye material node graph and a packed UV color image changed. Body mesh/topology/shape keys, eye positions, rig/weights/pose, hands, branch, and scene lights remain unchanged.",
        "acceptance": "Candidate preview only; independent visual/art acceptance remains open. No runtime GLB or canonical source was written.",
    }
    (OUT_DIR / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"blend": str(BLEND_PATH), "preview": str(PREVIEW_PATH), "manifest": manifest}, indent=2))


if __name__ == "__main__":
    main()
