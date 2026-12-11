"""Render the isolated AidarPlayer source and first-person body previews."""

from __future__ import annotations

import argparse
import math
from pathlib import Path

import bpy
from mathutils import Vector


def args_after_separator() -> argparse.Namespace:
    parser = argparse.ArgumentParser()
    parser.add_argument("--output-dir", required=True, type=Path)
    return parser.parse_args(__import__("sys").argv[__import__("sys").argv.index("--") + 1 :])


def aim(obj: bpy.types.Object, target: Vector) -> None:
    obj.rotation_euler = (target - obj.location).to_track_quat("-Z", "Y").to_euler()


def area_light(name: str, location: tuple[float, float, float], power: float,
               size: float, target: Vector) -> None:
    data = bpy.data.lights.new(name, "AREA")
    data.energy = power
    data.shape = "DISK"
    data.size = size
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    aim(obj, target)


def studio(output_dir: Path) -> None:
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.render.filepath = str(output_dir / "aidar-player-standing-3q.png")
    scene.world.color = (0.025, 0.031, 0.032)
    scene.render.image_settings.color_depth = "8"

    floor_material = bpy.data.materials.new("AidarPlayerPreviewGround")
    floor_material.diffuse_color = (0.115, 0.135, 0.13, 1.0)
    floor_material.use_nodes = True
    floor_material.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = floor_material.diffuse_color
    floor = bpy.data.objects.new("AidarPlayerPreviewGround", bpy.data.meshes.new("AidarPlayerPreviewGroundMesh"))
    bpy.context.collection.objects.link(floor)
    floor.data.from_pydata(((-20, -20, 0), (20, -20, 0), (20, 20, 0), (-20, 20, 0)), (), ((0, 1, 2, 3),))
    floor.data.materials.append(floor_material)

    for obj in bpy.context.scene.objects:
        if obj.type == "MESH" and obj.name.startswith("AidarPlayer_"):
            obj.hide_render = obj.name.endswith("_LOD1")

    center = Vector((0.0, 0.0, 0.88))
    camera = bpy.data.objects.new("AidarPlayerStandingCamera", bpy.data.cameras.new("AidarPlayerStandingCamera"))
    bpy.context.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 3.45
    camera.location = (2.55, -4.45, 1.90)
    aim(camera, center)
    scene.camera = camera

    area_light("AidarPlayerKey", (-3.0, -4.0, 5.0), 180, 4.0, center)
    area_light("AidarPlayerFill", (3.6, -1.0, 2.5), 80, 3.0, center)
    area_light("AidarPlayerRim", (0.3, 3.0, 4.0), 230, 2.5, center)


def render(output_dir: Path) -> None:
    scene = bpy.context.scene
    studio(output_dir)
    scene.render.filepath = str(output_dir / "aidar-player-standing-3q.png")
    bpy.ops.render.render(write_still=True)

    first_person_parts = {
        "AidarPlayer_Body_LOD0",
        "AidarPlayer_CoatHem_LOD0",
        "AidarPlayer_TrouserLeft_LOD0",
        "AidarPlayer_TrouserRight_LOD0",
        "AidarPlayer_BootLeft_LOD0",
        "AidarPlayer_BootRight_LOD0",
    }
    for obj in scene.objects:
        if obj.type == "MESH" and obj.name.startswith("AidarPlayer_"):
            obj.hide_render = obj.name not in first_person_parts
    rig = scene.objects.get("AidarPlayer_Rig")
    if rig is None:
        raise RuntimeError("AidarPlayer source has no player rig")
    rig.rotation_euler.z += math.pi
    bpy.context.view_layer.update()

    camera = scene.camera
    camera.data.type = "PERSP"
    camera.data.lens = 25
    camera.location = (0.05, 0.72, 1.62)
    aim(camera, Vector((0.0, 0.0, 0.58)))
    scene.render.filepath = str(output_dir / "aidar-player-lookdown.png")
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    args = args_after_separator()
    args.output_dir.mkdir(parents=True, exist_ok=True)
    render(args.output_dir.resolve())
