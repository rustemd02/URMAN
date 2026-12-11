"""Build a full-body MPFB shape study with the accepted Shurale head recipe.

This is a non-runtime, unrigged clay study. It requires an extracted MPFB
v2.0.17 source archive after ``--`` and writes only to the requested output
directory. All body and hand changes use verified MPFB target files.
"""

from __future__ import annotations

import hashlib
import importlib
import json
import sys
from pathlib import Path

import addon_utils
import bpy
from mathutils import Vector


ARCHIVE_SHA256 = "c8ccfc6269f82cf95661ef81475ddd5a8586f70810ba58940a3d26f7fc281d17"
ARCHIVE_TAG = "v2.0.17"
ARCHIVE_COMMIT = "80919fa"
TARGET_HEIGHT_METERS = 2.35

# Identical MPFB macro values and head targets to Shurale head study v4.
MACRO = {
    "gender": 1.0,
    "age": 0.90,
    "muscle": 0.12,
    "weight": 0.15,
    "proportions": 0.50,
    "height": 0.50,
    "cupsize": 0.50,
    "firmness": 0.50,
}
HEAD_DETAILS = {
    "head/head-fat-decr": 0.55,
    "head/head-age-incr": 0.40,
    "head/head-scale-vert-incr": 0.10,
    "cheek/l-cheek-volume-decr": 0.45,
    "cheek/r-cheek-volume-decr": 0.50,
    "cheek/l-cheek-bones-incr": 0.30,
    "cheek/r-cheek-bones-incr": 0.38,
    "eyes/l-eye-push1-in": 0.12,
    "eyes/r-eye-push1-in": 0.18,
    "nose/nose-hump-incr": 0.20,
    "nose/nose-scale-depth-incr": 0.10,
    "chin/chin-width-decr": 0.15,
    "chin/chin-bones-incr": 0.15,
    "eyebrows/eyebrows-angle-down": 0.18,
}

# Conservative thin/long-body pass. Names map to actual MPFB v2.0.17 targets;
# each is checked on disk before application. Values stay below 0.25 to avoid
# pushing the donor into a broken caricature before root reviews the shape.
BODY_DETAILS = {
    "torso/measure-shoulder-dist-decr": 0.18,
    "torso/measure-waist-circ-decr": 0.20,
    "torso/torso-muscle-dorsi-decr": 0.15,
    "torso/torso-muscle-pectoral-decr": 0.15,
    "arms/measure-upperarm-length-incr": 0.20,
    "arms/measure-lowerarm-length-incr": 0.20,
    "arms/measure-upperarm-circ-decr": 0.18,
    "arms/l-upperarm-fat-decr": 0.15,
    "arms/r-upperarm-fat-decr": 0.15,
    "arms/l-upperarm-muscle-decr": 0.15,
    "arms/r-upperarm-muscle-decr": 0.15,
    "arms/l-upperarm-shoulder-muscle-decr": 0.20,
    "arms/r-upperarm-shoulder-muscle-decr": 0.20,
    "arms/l-lowerarm-fat-decr": 0.15,
    "arms/r-lowerarm-fat-decr": 0.15,
    "arms/l-lowerarm-scale-horiz-decr": 0.15,
    "arms/r-lowerarm-scale-horiz-decr": 0.15,
    "arms/l-lowerarm-scale-depth-decr": 0.12,
    "arms/r-lowerarm-scale-depth-decr": 0.12,
    "hands/measure-wrist-circ-decr": 0.15,
    "hands/l-hand-fingers-length-incr": 0.25,
    "hands/r-hand-fingers-length-incr": 0.25,
    "hands/l-hand-fingers-diameter-decr": 0.12,
    "hands/r-hand-fingers-diameter-decr": 0.12,
    "hands/l-hand-fingers-distance-incr": 0.08,
    "hands/r-hand-fingers-distance-incr": 0.08,
    "legs/l-upperleg-fat-decr": 0.12,
    "legs/r-upperleg-fat-decr": 0.12,
    "legs/l-lowerleg-fat-decr": 0.12,
    "legs/r-lowerleg-fat-decr": 0.12,
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def aim_camera(camera: bpy.types.Object, location: Vector, target: Vector) -> None:
    camera.location = location
    camera.rotation_euler = (target - location).to_track_quat("-Z", "Y").to_euler()


def main() -> None:
    try:
        separator = sys.argv.index("--")
    except ValueError as error:
        raise SystemExit("Expected -- <mpfb-archive-root> <output-directory>") from error
    if len(sys.argv) != separator + 3:
        raise SystemExit("Expected -- <mpfb-archive-root> <output-directory>")

    archive_root = Path(sys.argv[separator + 1]).resolve()
    output_dir = Path(sys.argv[separator + 2]).resolve()
    source = archive_root / "src"
    targets_root = source / "mpfb" / "data" / "targets"
    if not (source / "mpfb" / "__init__.py").is_file():
        raise SystemExit(f"Not an extracted MPFB source root: {archive_root}")
    if not (archive_root / "LICENSE.ASSETS.md").is_file():
        raise SystemExit(f"Missing MPFB asset license under {archive_root}")
    output_dir.mkdir(parents=True, exist_ok=True)

    repository = bpy.context.preferences.extensions.repos.new(
        name="URMAN isolated MPFB body preview",
        module="urman_body_preview",
        custom_directory=str(source),
    )
    repository.enabled = True
    addon_utils.enable("bl_ext.urman_body_preview.mpfb", default_set=True)

    human_service = importlib.import_module(
        "bl_ext.urman_body_preview.mpfb.services.humanservice"
    ).HumanService
    target_service = importlib.import_module(
        "bl_ext.urman_body_preview.mpfb.services.targetservice"
    ).TargetService

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)

    macro = target_service.get_default_macro_info_dict()
    macro.update(MACRO)
    # Retain MPFB's neutral default shape-family blend; this is not a claim
    # about the character's ethnicity.
    human = human_service.create_human(macro_detail_dict=macro)

    loaded_targets = []
    for target_name, weight in {**HEAD_DETAILS, **BODY_DETAILS}.items():
        target_path = targets_root / f"{target_name}.target.gz"
        if not target_path.is_file():
            raise FileNotFoundError(f"MPFB v2.0.17 target is unavailable: {target_path}")
        target_service.load_target(human, str(target_path), weight=weight)
        loaded_targets.append({"target": target_name, "weight": weight})

    bpy.context.view_layer.update()
    mesh = bpy.data.meshes.new_from_object(
        human.evaluated_get(bpy.context.evaluated_depsgraph_get())
    )
    body = bpy.data.objects.new("ShuraleBodyStudyV4", mesh)
    bpy.context.scene.collection.objects.link(body)
    bpy.data.objects.remove(human, do_unlink=True)
    mesh.update()

    original_min = min(vertex.co.z for vertex in mesh.vertices)
    original_max = max(vertex.co.z for vertex in mesh.vertices)
    original_height = original_max - original_min
    if original_height <= 0.0:
        raise ValueError(f"Invalid body height: {original_height}")
    scale_factor = TARGET_HEIGHT_METERS / original_height
    for vertex in mesh.vertices:
        vertex.co.x *= scale_factor
        vertex.co.y *= scale_factor
        vertex.co.z = (vertex.co.z - original_min) * scale_factor
    mesh.update()
    bpy.context.view_layer.update()

    bounds = [body.matrix_world @ Vector(corner) for corner in body.bound_box]
    min_x = min(point.x for point in bounds)
    max_x = max(point.x for point in bounds)
    min_y = min(point.y for point in bounds)
    max_y = max(point.y for point in bounds)
    min_z = min(point.z for point in bounds)
    max_z = max(point.z for point in bounds)
    body_center = Vector(((min_x + max_x) / 2.0, (min_y + max_y) / 2.0, TARGET_HEIGHT_METERS / 2.0))

    mesh.materials.clear()
    clay = bpy.data.materials.new("Neutral clay | donor study only")
    clay.diffuse_color = (0.44, 0.44, 0.44, 1.0)
    mesh.materials.append(clay)
    for polygon in mesh.polygons:
        polygon.use_smooth = True

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.background_type = "WORLD"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.display.shading.cavity_type = "WORLD"
    scene.display.shading.curvature_ridge_factor = 1.1
    scene.display.shading.curvature_valley_factor = 0.8
    scene.world = bpy.data.worlds.new("ShuraleBodyStudyWorld")
    scene.world.color = (0.075, 0.075, 0.075)
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1200
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"

    camera_data = bpy.data.cameras.new("ShuraleBodyStudyCamera")
    camera = bpy.data.objects.new("ShuraleBodyStudyCamera", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type = "ORTHO"

    views = [
        ("front", Vector((0.0, -5.0, 0.0)), body_center, 2.75),
        ("three-quarter", Vector((2.0, -5.0, 0.0)), body_center, 2.75),
        ("profile", Vector((5.0, 0.0, 0.0)), body_center, 2.75),
    ]
    for name, offset, target, ortho_width in views:
        camera.data.ortho_scale = ortho_width
        aim_camera(camera, target + offset, target)
        scene.render.filepath = str(output_dir / f"body-v4-{name}.png")
        bpy.ops.render.render(write_still=True)

    head_center = Vector((body_center.x, body_center.y, TARGET_HEIGHT_METERS * 0.89))
    camera.data.ortho_scale = 0.49
    aim_camera(camera, head_center + Vector((0.0, -3.0, 0.0)), head_center)
    scene.render.filepath = str(output_dir / "body-v4-head-identity.png")
    bpy.ops.render.render(write_still=True)

    max_body_x = max(vertex.co.x for vertex in mesh.vertices)
    right_hand_vertices = [vertex.co for vertex in mesh.vertices if vertex.co.x > max_body_x - 0.24]
    if not right_hand_vertices:
        raise ValueError("Could not determine right-hand close-up bounds")
    hand_center = Vector(
        (
            sum(point.x for point in right_hand_vertices) / len(right_hand_vertices),
            sum(point.y for point in right_hand_vertices) / len(right_hand_vertices),
            sum(point.z for point in right_hand_vertices) / len(right_hand_vertices),
        )
    )
    camera.data.ortho_scale = 0.48
    aim_camera(camera, hand_center + Vector((0.0, -1.5, 0.08)), hand_center)
    scene.render.filepath = str(output_dir / "body-v4-hand-detail.png")
    bpy.ops.render.render(write_still=True)

    bpy.context.view_layer.objects.active = body
    body.select_set(True)
    metrics = {
        "candidateStatus": "unrigged body-shape donor study; not runtime or art acceptance",
        "source": {
            "name": "MPFB2",
            "tag": ARCHIVE_TAG,
            "commit": ARCHIVE_COMMIT,
            "archiveSHA256": ARCHIVE_SHA256,
            "archiveRoot": str(archive_root),
        },
        "headIdentitySource": "Shurale head study v4; identical macro and head target weights",
        "macro": macro,
        "targets": loaded_targets,
        "object": body.name,
        "topology": {"vertices": len(mesh.vertices), "faces": len(mesh.polygons)},
        "heightMeters": max_z - min_z,
        "sourceHeightMeters": original_height,
        "uniformScaleFactor": scale_factor,
        "boundsMeters": {
            "min": [min_x, min_y, min_z],
            "max": [max_x, max_y, max_z],
        },
        "rig": None,
        "clips": [],
        "runtimePromotion": False,
        "blenderVersion": bpy.app.version_string,
        "generatorSHA256": sha256(Path(__file__).resolve()),
        "outputs": [
            "body-v4-front.png",
            "body-v4-three-quarter.png",
            "body-v4-profile.png",
            "body-v4-head-identity.png",
            "body-v4-hand-detail.png",
            "shurale-body-study-v4.blend",
        ],
        "license": {
            "mpfbSourceCode": "GPL-3.0-or-later (used locally by generator)",
            "mpfbBundledBaseMeshAndTargets": "CC0 1.0 Universal",
            "outputPosition": "MPFB LICENSE.md section D states that generated graphical data and saved models are user data; retain upstream license copies/notice for provenance.",
            "sourceLicenseFiles": ["LICENSE.md", "LICENSE.CODE.md", "LICENSE.ASSETS.md"],
        },
    }
    (output_dir / "manifest.json").write_text(
        json.dumps(metrics, indent=2, sort_keys=True) + "\n", encoding="utf-8"
    )
    bpy.ops.wm.save_as_mainfile(
        filepath=str(output_dir / "shurale-body-study-v4.blend"), compress=True
    )
    print("SHURALE_BODY_STUDY_READY", json.dumps(metrics, sort_keys=True))


if __name__ == "__main__":
    main()
