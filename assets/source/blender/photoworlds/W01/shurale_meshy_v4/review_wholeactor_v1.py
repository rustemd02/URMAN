"""Render source-only whole-actor PBR and direct-slot clay review views."""

from __future__ import annotations

import json
import sys
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
SOURCE = ROOT / "meshy71-wholeactor-100k.glb"
MANIFEST = ROOT / "source-review-v1.json"
VIEWS = ROOT / "views"
EXPECTED_SOURCE_BYTES = 66732320
EXPECTED_SOURCE_SHA256 = "31c56e2988756d148c356e42b36a3f51b6a2fefb4cd2d140af440ca982a56f32"
VIEW_PATHS = (
    VIEWS / "wholeactor-100k-full-pbr.png",
    VIEWS / "wholeactor-100k-face-neck-pbr.png",
    VIEWS / "wholeactor-100k-face-neck-clay.png",
)

PBR_DIR = ROOT.parent / "shurale_meshy_v3" / "pbr-v1"
sys.path.insert(0, str(PBR_DIR))
import attach_shurale_pbr_v1 as pbr  # noqa: E402

# Reuse the established camera/render helpers while keeping receipts local to v4.
pbr.ROOT = ROOT


def world_bounds(obj):
    points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    minimum = Vector(tuple(min(point[axis] for point in points) for axis in range(3)))
    maximum = Vector(tuple(max(point[axis] for point in points) for axis in range(3)))
    return minimum, maximum


def render_record(scene, camera, path, target, ortho_scale, resolution):
    return pbr.render_view(scene, camera, path, target, (0.0, -1.0, 0.0),
                           ortho_scale, resolution)


def main():
    if bpy.app.version_string != pbr.EXPECTED_BLENDER:
        raise RuntimeError(f"Expected Blender {pbr.EXPECTED_BLENDER}, got {bpy.app.version_string}")
    if not SOURCE.is_file():
        raise FileNotFoundError(SOURCE)
    source_bytes = SOURCE.stat().st_size
    source_sha = pbr.sha256_file(SOURCE)
    if source_bytes != EXPECTED_SOURCE_BYTES or source_sha != EXPECTED_SOURCE_SHA256:
        raise RuntimeError(f"Pinned whole-actor GLB changed: bytes={source_bytes}, sha256={source_sha}")
    if MANIFEST.exists() or any(path.exists() for path in VIEW_PATHS):
        raise FileExistsError("Whole-actor source-review outputs already exist; refusing to overwrite")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(SOURCE))
    scene = bpy.context.scene
    meshes = [obj for obj in scene.objects if obj.type == "MESH"]
    if len(meshes) != 1:
        raise RuntimeError(f"Expected the pinned single whole-actor mesh, found {len(meshes)}")
    body = meshes[0]
    if len(body.data.materials) != 1 or body.data.materials[0] is None:
        raise RuntimeError(f"Expected one imported PBR material slot on {body.name}")
    source_material = body.data.materials[0]
    material_report = pbr.image_report(source_material)

    body.data.calc_loop_triangles()
    minimum, maximum = world_bounds(body)
    center = (minimum + maximum) * 0.5
    extent = maximum - minimum
    full_view = {
        "mesh_object": body.name,
        "mesh_data": body.data.name,
        "vertices": len(body.data.vertices),
        "faces": len(body.data.polygons),
        "triangles": len(body.data.loop_triangles),
        "bounds_min_m": [round(float(value), 8) for value in minimum],
        "bounds_max_m": [round(float(value), 8) for value in maximum],
        "extent_m": [round(float(value), 8) for value in extent],
        "material": material_report,
    }

    camera = pbr.make_review_setup(scene, center, minimum, maximum)
    scene.cycles.device = "CPU"
    VIEWS.mkdir(parents=True, exist_ok=True)
    full_record = render_record(scene, camera, VIEW_PATHS[0], center,
                                max(float(extent.z) * 1.10, float(extent.x) * 1.15), (1100, 1500))

    close_target = Vector((center.x, center.y, minimum.z + float(extent.z) * 0.87))
    close_scale = max(float(extent.z) * 0.40, float(extent.x) * 0.42, 0.36)
    close_record = render_record(scene, camera, VIEW_PATHS[1], close_target,
                                 close_scale, (1200, 1000))

    clay = bpy.data.materials.new("Whole actor v4 | direct-slot clay review only")
    clay.use_nodes = True
    principled = next(node for node in clay.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    principled.inputs["Base Color"].default_value = (0.42, 0.45, 0.47, 1.0)
    principled.inputs["Metallic"].default_value = 0.0
    principled.inputs["Roughness"].default_value = 0.82
    body.data.materials[0] = clay
    bpy.context.view_layer.update()
    clay_record = render_record(scene, camera, VIEW_PATHS[2], close_target,
                                 close_scale, (1200, 1000))

    manifest = {
        "schema": "urman.shurale-wholeactor-source-review.v1",
        "status": "source-only review; no rigging, canonical promotion, or art acceptance",
        "blender": {
            "version": bpy.app.version_string,
            "build_hash": bpy.app.build_hash.decode("ascii", "replace")
            if isinstance(bpy.app.build_hash, bytes) else str(bpy.app.build_hash),
        },
        "source": {
            "path": SOURCE.name,
            "bytes": source_bytes,
            "sha256": source_sha,
            "mesh": full_view,
        },
        "views": [
            {"condition": "Whole actor with imported PBR material", **full_record},
            {"condition": "Face, neck, and clavicle with imported PBR material", **close_record},
            {"condition": "Same face/neck camera; direct material-slot clay replacement in review scene only", **clay_record},
        ],
        "limitations": [
            "The clay material was assigned directly to the imported mesh material slot for review and was not exported.",
            "These source views do not establish rigging quality, motion quality, or author art acceptance.",
        ],
    }
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2, sort_keys=True) + "\n",
                        encoding="utf-8")
    print("shurale-wholeactor-source-review-v1: " + json.dumps({
        "source_sha256": source_sha,
        "mesh": {"object": body.name, "triangles": len(body.data.loop_triangles)},
        "views": [full_record, close_record, clay_record],
    }, ensure_ascii=False, sort_keys=True))


if __name__ == "__main__":
    main()
