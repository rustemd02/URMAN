"""Bake high-poly Meshy v3 detail to its matched 30K UV remesh once.

Run with the pinned Blender 4.5.12 from this folder:
    Blender --background --python bake_meshy_v3_normal.py

The source GLBs are read-only. This script refuses to replace an existing run.
"""

from __future__ import annotations

from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
SOURCE_ROOT = ROOT.parent
HIGH_SOURCE = SOURCE_ROOT / "meshy71-original.glb"
LOW_TARGET = SOURCE_ROOT / "meshy71-remesh30k.glb"
EXPECTED_HIGH_SHA256 = "917d008e2db785f38777e1e16829a565e4262a24fabddf4bca55335ebca05343"
EXPECTED_LOW_SHA256 = "1b9ecf1005a4f835572f86b3737b4cd83136b6d7140044a45c29f055ce84e64e"
NORMAL_SIZE = 2048
RAY_DISTANCE = 0.08
CAGE_EXTRUSION = 0.02
MARGIN = 16

NORMAL_OUT = ROOT / "meshy-v3-normal-tangent-2k.png"
BLEND_OUT = ROOT / "meshy-v3-normal-material-preview.blend"
MANIFEST_OUT = ROOT / "manifest.json"
VIEWS_OUT = ROOT / "views"

VIEWS = {
    "full-front-normal-material.png": {
        "direction": (0.0, -1.0, 0.0),
        "target": (-0.00041737, -0.00389291, 0.00034630),
        "ortho_scale": 2.093096,
        "resolution": (1100, 1500),
    },
    "face-normal-material.png": {
        "direction": (0.0, -1.0, 0.0),
        "target": (-0.00041737, -0.00389291, 0.70438778),
        "ortho_scale": 0.761126,
        "resolution": (1200, 1000),
    },
    "hands-normal-material.png": {
        "direction": (0.0, -1.0, 0.0),
        "target": (-0.00041737, -0.00389291, -0.15187889),
        "ortho_scale": 1.046548,
        "resolution": (1200, 1200),
    },
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def vec3(value: Vector) -> list[float]:
    return [round(float(component), 8) for component in value]


def mesh_objects(objects):
    return [obj for obj in objects if obj.type == "MESH"]


def import_glb(path: Path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(path))
    return [obj for obj in bpy.data.objects if obj not in before]


def world_bounds(obj: bpy.types.Object):
    points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    minimum = Vector(tuple(min(point[axis] for point in points) for axis in range(3)))
    maximum = Vector(tuple(max(point[axis] for point in points) for axis in range(3)))
    return minimum, maximum


def make_preview_material(image: bpy.types.Image) -> bpy.types.Material:
    material = bpy.data.materials.new("Meshy v3 | baked tangent normal review only")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    nodes.clear()
    output = nodes.new("ShaderNodeOutputMaterial")
    output.location = (540, 40)
    principled = nodes.new("ShaderNodeBsdfPrincipled")
    principled.location = (280, 40)
    principled.inputs["Base Color"].default_value = (0.30, 0.31, 0.32, 1.0)
    principled.inputs["Roughness"].default_value = 0.86
    normal_map = nodes.new("ShaderNodeNormalMap")
    normal_map.location = (40, -120)
    normal_map.space = "TANGENT"
    texture = nodes.new("ShaderNodeTexImage")
    texture.location = (-220, -120)
    texture.image = image
    texture.interpolation = "Linear"
    image.colorspace_settings.name = "Non-Color"
    material.node_tree.links.new(texture.outputs["Color"], normal_map.inputs["Color"])
    material.node_tree.links.new(normal_map.outputs["Normal"], principled.inputs["Normal"])
    material.node_tree.links.new(principled.outputs["BSDF"], output.inputs["Surface"])
    nodes.active = texture
    return material


def make_review_rig(scene, center: Vector, minimum: Vector, maximum: Vector):
    setup = bpy.data.collections.new("NORMAL BAKE REVIEW | camera and neutral lights")
    scene.collection.children.link(setup)
    camera_data = bpy.data.cameras.new("Normal bake review camera")
    camera = bpy.data.objects.new("Normal bake review camera", camera_data)
    setup.objects.link(camera)
    camera_data.type = "ORTHO"
    scene.camera = camera

    radius = max((maximum - minimum).length, 1.0)
    for name, offset, power, size in (
        ("Neutral key", (-radius, -radius * 1.3, radius * 1.1), 90, radius * 0.85),
        ("Neutral fill", (radius * 1.2, -radius * 0.65, radius * 0.3), 45, radius * 1.1),
        ("Neutral rim", (radius * 0.25, radius * 1.15, radius * 0.9), 80, radius * 0.75),
    ):
        data = bpy.data.lights.new(name, type="AREA")
        data.energy = power
        data.shape = "DISK"
        data.size = size
        light = bpy.data.objects.new(name, data)
        setup.objects.link(light)
        light.location = center + Vector(offset)
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()
    return camera


def render_view(scene, camera, filename: str, spec: dict):
    direction = Vector(spec["direction"]).normalized()
    target = Vector(spec["target"])
    camera.location = target + direction * 8.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = float(spec["ortho_scale"])
    scene.render.resolution_x, scene.render.resolution_y = spec["resolution"]
    output = VIEWS_OUT / filename
    scene.render.filepath = str(output)
    bpy.ops.render.render(write_still=True)
    return {
        "path": output.relative_to(ROOT).as_posix(),
        "sha256": sha256(output),
        "resolution": list(spec["resolution"]),
        "camera_direction": vec3(direction),
        "target": [round(float(value), 8) for value in target],
        "ortho_scale": float(spec["ortho_scale"]),
        "matched_to": "Meshy v3 original neutral review camera; Cycles gray material with this baked tangent normal",
    }


def main():
    if bpy.app.version_string != "4.5.12 LTS":
        raise RuntimeError(f"Expected pinned Blender 4.5.12 LTS, found {bpy.app.version_string}")
    if MANIFEST_OUT.exists() or NORMAL_OUT.exists() or BLEND_OUT.exists():
        raise RuntimeError("This normal-bake folder already contains an output; refusing to replace the one-pass result.")
    if not HIGH_SOURCE.is_file() or not LOW_TARGET.is_file():
        raise FileNotFoundError("Pinned high source or low target GLB is missing.")
    high_hash = sha256(HIGH_SOURCE)
    low_hash = sha256(LOW_TARGET)
    if high_hash != EXPECTED_HIGH_SHA256 or low_hash != EXPECTED_LOW_SHA256:
        raise RuntimeError(f"Pinned source hash mismatch: high={high_hash}, low={low_hash}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 1
    scene.cycles.use_denoising = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.0
    scene.world = bpy.data.worlds.new("Normal bake neutral review world")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.11, 0.12, 0.13, 1.0)
    scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.16
    scene.render.bake.margin = MARGIN
    scene.render.bake.use_clear = True
    scene.render.bake.normal_space = "TANGENT"
    scene.render.bake.normal_r = "POS_X"
    scene.render.bake.normal_g = "POS_Y"
    scene.render.bake.normal_b = "POS_Z"

    low_imported = import_glb(LOW_TARGET)
    high_imported = import_glb(HIGH_SOURCE)
    low_meshes = mesh_objects(low_imported)
    high_meshes = mesh_objects(high_imported)
    if len(low_meshes) != 1 or len(high_meshes) != 1:
        raise RuntimeError(f"Expected one low and one high mesh; got low={len(low_meshes)}, high={len(high_meshes)}")
    low = low_meshes[0]
    high = high_meshes[0]
    low.name = "Meshy v3 remesh 30K | bake target"
    high.name = "Meshy v3 original 1.83M tris | bake source"
    bpy.context.view_layer.update()
    if low.data.uv_layers.active is None or low.data.uv_layers.active.name != "UVMap":
        raise RuntimeError("Pinned remesh no longer has the expected active UVMap.")
    if low.data.materials:
        raise RuntimeError("Pinned remesh unexpectedly has material slots; refusing to replace them.")

    low_min, low_max = world_bounds(low)
    high_min, high_max = world_bounds(high)
    low_center = (low_min + low_max) * 0.5
    high_center = (high_min + high_max) * 0.5
    low_extent = low_max - low_min
    high_extent = high_max - high_min
    if (low_center - high_center).length > 0.002 or (low_extent - high_extent).length > 0.002:
        raise RuntimeError(
            "High/low world-space bounds are no longer aligned closely enough for this one-pass bake: "
            f"center_delta={(low_center - high_center).length:.6f}m, "
            f"extent_delta={(low_extent - high_extent).length:.6f}m"
        )
    high_triangles = sum(len(polygon.vertices) - 2 for polygon in high.data.polygons)
    high_matrix = [[round(float(high.matrix_world[row][column]), 8) for column in range(4)] for row in range(4)]
    low_matrix = [[round(float(low.matrix_world[row][column]), 8) for column in range(4)] for row in range(4)]
    low_vertices = len(low.data.vertices)
    low_faces = len(low.data.polygons)
    low_uv_layer = low.data.uv_layers.active.name

    image = bpy.data.images.new(
        "Meshy v3 baked tangent normal 2K",
        width=NORMAL_SIZE,
        height=NORMAL_SIZE,
        alpha=False,
        float_buffer=False,
    )
    image.colorspace_settings.name = "Non-Color"
    material = make_preview_material(image)
    low.data.materials.append(material)
    texture_node = next(node for node in material.node_tree.nodes if node.type == "TEX_IMAGE")
    material.node_tree.nodes.active = texture_node

    bpy.ops.object.select_all(action="DESELECT")
    low.select_set(True)
    high.select_set(True)
    bpy.context.view_layer.objects.active = low
    result = bpy.ops.object.bake(
        type="NORMAL",
        use_selected_to_active=True,
        max_ray_distance=RAY_DISTANCE,
        cage_extrusion=CAGE_EXTRUSION,
        normal_space="TANGENT",
        normal_r="POS_X",
        normal_g="POS_Y",
        normal_b="POS_Z",
        margin=MARGIN,
        use_clear=True,
    )
    if "FINISHED" not in result:
        raise RuntimeError(f"Cycles normal bake did not finish: {result}")
    image.filepath_raw = str(NORMAL_OUT)
    image.file_format = "PNG"
    image.save()

    # The saved review scene is low-poly only; its source GLB remains the
    # immutable input recorded by hash and reloaded by this script on a fresh run.
    for obj in high_imported:
        if obj.name in bpy.data.objects:
            bpy.data.objects.remove(obj, do_unlink=True)
    for obj in low_imported:
        if obj.type != "MESH" and obj.name in bpy.data.objects:
            bpy.data.objects.remove(obj, do_unlink=True)

    center = low_center
    camera = make_review_rig(scene, center, low_min, low_max)
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.render.film_transparent = False
    scene.render.resolution_percentage = 100
    VIEWS_OUT.mkdir(parents=True, exist_ok=True)
    view_records = {filename: render_view(scene, camera, filename, spec) for filename, spec in VIEWS.items()}
    image.pack()
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT), compress=True)

    manifest = {
        "schema_version": 1,
        "artifact": "Meshy v3 high-to-low tangent normal bake source candidate",
        "status": "single source-only bake and neutral Cycles review; not final character art or runtime-ready asset",
        "created_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "blender": {
            "version": bpy.app.version_string,
            "build_hash": bpy.app.build_hash.decode("utf-8") if isinstance(bpy.app.build_hash, bytes) else str(bpy.app.build_hash),
            "platform": sys.platform,
        },
        "inputs": {
            "high_source": {
                "path": "../meshy71-original.glb",
                "sha256": high_hash,
                "bytes": HIGH_SOURCE.stat().st_size,
                "triangles": high_triangles,
                "world_bounds_min": vec3(high_min),
                "world_bounds_max": vec3(high_max),
                "world_matrix": high_matrix,
            },
            "low_target": {
                "path": "../meshy71-remesh30k.glb",
                "sha256": low_hash,
                "bytes": LOW_TARGET.stat().st_size,
                "vertices": low_vertices,
                "faces": low_faces,
                "uv_layer": low_uv_layer,
                "world_bounds_min": vec3(low_min),
                "world_bounds_max": vec3(low_max),
                "world_matrix": low_matrix,
                "geometry_edited": False,
            },
            "rest_alignment": {
                "method": "Imported unchanged GLBs; compared world-space bounds before bake",
                "center_delta_m": round(float((low_center - high_center).length), 8),
                "extent_delta_m": round(float((low_extent - high_extent).length), 8),
            },
        },
        "bake": {
            "engine": "Cycles",
            "device": "CPU",
            "type": "NORMAL",
            "normal_space": "TANGENT",
            "channel_orientation": ["POS_X", "POS_Y", "POS_Z"],
            "selected_to_active": True,
            "source": "../meshy71-original.glb",
            "target": "../meshy71-remesh30k.glb",
            "uv_layer": "UVMap",
            "resolution_px": [NORMAL_SIZE, NORMAL_SIZE],
            "max_ray_distance_m": RAY_DISTANCE,
            "cage_extrusion_m": CAGE_EXTRUSION,
            "margin_px": MARGIN,
            "bake_samples": 1,
            "clear_image_before_bake": True,
        },
        "outputs": {
            "normal_map": {
                "path": NORMAL_OUT.name,
                "sha256": sha256(NORMAL_OUT),
                "bytes": NORMAL_OUT.stat().st_size,
                "resolution_px": [NORMAL_SIZE, NORMAL_SIZE],
                "color_space": "Non-Color",
                "preview_node": "Tangent-space Normal Map, strength 1.0",
            },
            "preview_blend": {
                "path": BLEND_OUT.name,
                "sha256": sha256(BLEND_OUT),
                "bytes": BLEND_OUT.stat().st_size,
            },
            "views": view_records,
        },
        "preview_render": {
            "engine": "Cycles",
            "device": "CPU",
            "samples": 40,
            "denoising": True,
            "material": "neutral gray base (0.30, 0.31, 0.32), roughness 0.86, baked normal only",
            "world_strength": 0.16,
            "area_lights_watts": {"key": 90, "fill": 45, "rim": 80},
            "view_transform": "AgX",
        },
        "known_limits": [
            "The normal map preserves surface orientation detail only; it does not repair the remesh silhouette, topology, rig, or deformation.",
            "The low target remains the unchanged 30K remesh, including its recorded disconnected components and open boundaries.",
            "Blender reports bake completion but no per-ray hit count; missed-ray and seam acceptance is limited to visual review of the saved map and matched previews.",
            "The preview is a source candidate for human review, not canon or artistic acceptance.",
        ],
        "authoring_script": {
            "path": "bake_meshy_v3_normal.py",
            "sha256": sha256(Path(__file__).resolve()),
            "bytes": Path(__file__).resolve().stat().st_size,
        },
    }
    MANIFEST_OUT.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"normal-bake-complete: map={NORMAL_OUT} sha256={manifest['outputs']['normal_map']['sha256']}")
    print(f"normal-bake-manifest: {MANIFEST_OUT}")


main()
