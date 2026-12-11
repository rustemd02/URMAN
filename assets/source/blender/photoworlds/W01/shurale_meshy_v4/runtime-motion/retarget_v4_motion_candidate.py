"""Run the frozen v3 retarget implementation against the pinned v4 rig.

Invoke from the repository-pinned Blender 4.5.12 binary with
``--python this_file.py -- --input-sha256 <sha256>``. The shared implementation
is loaded from its pinned source without executing its v3 entry point or
writing any v3 outputs.
"""

import argparse
import importlib.util
from hashlib import sha256
import json
from pathlib import Path
import re
import sys


SCRIPT_DIR = Path(__file__).resolve().parent
V4_DIR = SCRIPT_DIR.parent
PROJECT_ROOT = next(parent for parent in SCRIPT_DIR.parents if (parent / "game").is_dir())
INPUT_GLB = V4_DIR / "web-rig" / "meshy71-wholeactor-web-mixamo-walking.glb"
CANONICAL_GLB = PROJECT_ROOT / "game/assets/photoworlds/shurale/shurale_v1.glb"
REUSED_SCRIPT = (
    PROJECT_ROOT
    / "assets/source/blender/photoworlds/W01/shurale_meshy_v3/runtime-motion/retarget_meshy_v3_motion.py"
)
REUSED_SCRIPT_SHA256 = "7361b8f37010da55d1858d065e2fb0331d14842e37f90d9190081592fbdce353"
CANONICAL_SHA256 = "e4476b0e636f2e984bd436bbd878fe004b61cf451c5e0dc9c55942cfa846f191"
OUTPUT_GLB = SCRIPT_DIR / "shurale_meshy_v4_web_mixamo_motion_candidate.glb"
OUTPUT_BLEND = SCRIPT_DIR / "shurale_meshy_v4_web_mixamo_motion_candidate.blend"
OUTPUT_MANIFEST = SCRIPT_DIR / "manifest_web_mixamo.json"
VIEW_DIR = SCRIPT_DIR / "views_web_mixamo"
RAW_WALK_VIEW_DIR = SCRIPT_DIR / "web_mixamo_walk_review"
RAW_WALK_FRAMES = {
    1: ([-0.46355, -0.40168, -0.00293], [0.44297, 0.27808, 2.38090]),
    13: ([-0.46448, -0.40313, 0.02846], [0.42717, 0.21952, 2.37011]),
    25: ([-0.46638, -0.40500, -0.00850], [0.45765, 0.29556, 2.37187]),
}


def sha256_file(path):
    digest = sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def input_sha256_from_blender_args():
    try:
        separator = sys.argv.index("--")
    except ValueError as exc:
        raise SystemExit("Pass --input-sha256 after Blender's -- separator") from exc
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input-sha256", required=True)
    args = parser.parse_args(sys.argv[separator + 1 :])
    if not re.fullmatch(r"[0-9a-f]{64}", args.input_sha256):
        raise SystemExit("--input-sha256 must be 64 lowercase hexadecimal characters")
    return args.input_sha256


def load_reused_implementation(expected_rig_sha256):
    actual_script_sha256 = sha256_file(REUSED_SCRIPT)
    if actual_script_sha256 != REUSED_SCRIPT_SHA256:
        raise RuntimeError(
            f"Pinned retarget source changed: {actual_script_sha256} != {REUSED_SCRIPT_SHA256}"
        )

    spec = importlib.util.spec_from_file_location("_urman_shurale_v3_retarget_reuse", REUSED_SCRIPT)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Could not load pinned retarget source: {REUSED_SCRIPT}")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    module.SCRIPT_DIR = SCRIPT_DIR
    module.PROJECT_ROOT = PROJECT_ROOT
    module.V3_DIR = V4_DIR
    module.MESHY_GLB = INPUT_GLB
    module.TARGET_ARMATURE_NAME = "target_character"
    module.TARGET_MESH_NAME = "output_unwrapped"
    module.CANONICAL_GLB = CANONICAL_GLB
    module.OUTPUT_GLB = OUTPUT_GLB
    module.OUTPUT_BLEND = OUTPUT_BLEND
    module.OUTPUT_MANIFEST = OUTPUT_MANIFEST
    module.VIEW_DIR = VIEW_DIR
    module.EXPECTED_MESHY_SHA256 = expected_rig_sha256

    # Keep the existing v3 review camera/lights and render path, but retain the
    # source PBR materials in this v4 candidate review instead of the default clay override.
    add_review_rig = module.add_review_rig

    def add_pbr_review_rig(scene):
        camera = add_review_rig(scene)
        scene.view_layers[0].material_override = None
        return camera

    module.add_review_rig = add_pbr_review_rig
    render_imported_candidate = module.render_imported_candidate

    def render_pbr_candidate_with_face(path, mapped_target_bones):
        review = render_imported_candidate(path, mapped_target_bones)
        scene = module.bpy.context.scene
        armature = next(
            obj for obj in scene.objects
            if obj.type == "ARMATURE" and len(obj.data.bones) == module.EXPECTED_TARGET_BONES
        )
        camera = scene.camera
        action = module.bpy.data.actions["noticed"]
        module.select_action_on_imported_rig(armature, action)
        frame = max(int(round(action.frame_range[0])), min(18, int(round(action.frame_range[1]))))
        scene.frame_set(frame)
        module.bpy.context.view_layer.update()
        head_target = armature.matrix_world @ armature.pose.bones["mixamorig:Head"].head
        direction = module.FULL_DIRECTION.normalized()
        camera.data.ortho_scale = 0.68
        camera.location = head_target + direction * 1.8
        camera.rotation_euler = (head_target - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.resolution_x = 1200
        scene.render.resolution_y = 1000
        face_path = VIEW_DIR / "noticed-face-pbr.png"
        scene.render.filepath = str(face_path)
        module.bpy.ops.render.render(write_still=True)
        review["rendered_views"][face_path.name] = {
            "path": face_path.relative_to(SCRIPT_DIR).as_posix(),
            "sha256": sha256_file(face_path),
            "clip": "noticed",
            "frame": frame,
            "pbr": True,
            "target": "head, face, eyes, and forehead",
        }
        return review

    module.render_imported_candidate = render_pbr_candidate_with_face
    return module, actual_script_sha256


def main():
    if not INPUT_GLB.is_file():
        raise SystemExit(f"Pinned rigged input is not present: {INPUT_GLB}")
    expected_rig_sha256 = input_sha256_from_blender_args()
    actual_rig_sha256 = sha256_file(INPUT_GLB)
    if actual_rig_sha256 != expected_rig_sha256:
        raise SystemExit(f"Rigged input SHA mismatch: {actual_rig_sha256}")
    actual_canonical_sha256 = sha256_file(CANONICAL_GLB)
    if actual_canonical_sha256 != CANONICAL_SHA256:
        raise SystemExit(f"Canonical source SHA mismatch: {actual_canonical_sha256}")

    for path in (OUTPUT_GLB, OUTPUT_BLEND, OUTPUT_MANIFEST):
        if path.exists():
            raise SystemExit(f"Refusing to overwrite existing output: {path}")
    if VIEW_DIR.exists() and any(VIEW_DIR.iterdir()):
        raise SystemExit(f"Refusing to overwrite existing review views: {VIEW_DIR}")

    implementation, reused_script_sha256 = load_reused_implementation(expected_rig_sha256)
    implementation.main()

    manifest = json.loads(OUTPUT_MANIFEST.read_text(encoding="utf-8"))
    raw_walk_images = []
    for frame, (bounds_min, bounds_max) in RAW_WALK_FRAMES.items():
        image_path = RAW_WALK_VIEW_DIR / f"walking-raw-frame{frame:02d}-pbr.png"
        if not image_path.is_file():
            raise RuntimeError(f"Raw Walking review image is missing: {image_path}")
        raw_walk_images.append({
            "frame": frame,
            "bounds_min_m": bounds_min,
            "bounds_max_m": bounds_max,
            "path": image_path.relative_to(PROJECT_ROOT).as_posix(),
            "sha256": sha256_file(image_path),
        })
    manifest["retarget_implementation_reuse"] = {
        "source_path": REUSED_SCRIPT.relative_to(PROJECT_ROOT).as_posix(),
        "source_sha256": reused_script_sha256,
        "input_sha256_pin": expected_rig_sha256,
        "adaptation": "Imported the pinned v3 implementation without invoking its entry point, redirected input/output paths, and reused its retarget, LOD, branch, and review steps. The v4 review keeps source PBR materials and adds a noticed close-face render.",
    }
    manifest["incoming_walk_preflight"] = {
        "input_sha256": expected_rig_sha256,
        "animations": {"Walking": [0, 25], "Running": [0, 16]},
        "inspected_walking_frames": raw_walk_images,
        "visual_finding": "The raw 66-joint rig shows ordinary weight transfer and limb articulation across the inspected walk phases without gross skin collapse. The raw review camera sees its back; the existing retarget alignment rotates the target rig 180 degrees to match the canonical actor orientation.",
    }
    manifest["candidate"]["rendered_candidate_review"]["material_mode"] = "Source PBR materials retained; no clay override."
    OUTPUT_MANIFEST.write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )


if __name__ == "__main__":
    main()
