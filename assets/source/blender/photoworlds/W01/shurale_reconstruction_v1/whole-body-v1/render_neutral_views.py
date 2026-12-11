"""Render source-only neutral views of the immutable TripoSR OBJ."""

from pathlib import Path
import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parent
OBJ = ROOT / "raw" / "0" / "mesh.obj"
VIEWS = ROOT / "views"
VIEWS.mkdir(exist_ok=True)

bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete(use_global=False)

bpy.ops.wm.obj_import(
    filepath=str(OBJ),
    forward_axis="NEGATIVE_Y",
    up_axis="Z",
)
mesh_objects = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
if len(mesh_objects) != 1:
    raise RuntimeError(f"Expected one imported mesh, found {len(mesh_objects)}")
actor = mesh_objects[0]
if len(actor.data.vertices) != 24550 or len(actor.data.polygons) != 49036:
    raise RuntimeError(
        f"Unexpected OBJ topology: {len(actor.data.vertices)} vertices, "
        f"{len(actor.data.polygons)} faces"
    )
for polygon in actor.data.polygons:
    polygon.use_smooth = True

clay = bpy.data.materials.new("Neutral clay | source review only")
clay.diffuse_color = (0.48, 0.46, 0.43, 1.0)
clay.use_nodes = True
principled = clay.node_tree.nodes.get("Principled BSDF")
principled.inputs["Base Color"].default_value = (0.48, 0.46, 0.43, 1.0)
principled.inputs["Roughness"].default_value = 0.82
actor.data.materials.clear()
actor.data.materials.append(clay)

scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE_NEXT"
scene.eevee.taa_render_samples = 32
scene.render.resolution_x = 900
scene.render.resolution_y = 1200
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.render.film_transparent = False
scene.view_settings.view_transform = "AgX"
scene.world.color = (0.075, 0.085, 0.095)

camera_data = bpy.data.cameras.new("Review camera")
camera = bpy.data.objects.new("Review camera", camera_data)
scene.collection.objects.link(camera)
scene.camera = camera
camera_data.type = "ORTHO"
camera_data.ortho_scale = 1.2

center = sum((actor.matrix_world @ Vector(corner) for corner in actor.bound_box), Vector()) / 8
camera_data.lens = 55

def add_area(name, location, energy, size):
    data = bpy.data.lights.new(name, type="AREA")
    data.energy = energy
    data.shape = "DISK"
    data.size = size
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = (center - obj.location).to_track_quat("-Z", "Y").to_euler()

add_area("Key", (2.6, -2.2, 2.3), 100, 2.2)
add_area("Fill", (-2.0, -1.0, 0.9), 55, 2.8)
add_area("Rim", (0.3, 2.3, 1.8), 80, 1.8)

scene.render.image_settings.color_depth = "8"

views = {
    "front-neutral.png": Vector((-1.0, 0.0, 0.0)),
    "front-three-quarter-neutral.png": Vector((-0.86, 0.48, 0.16)).normalized(),
    "profile-neutral.png": Vector((0.0, 1.0, 0.0)),
}
for filename, direction in views.items():
    camera.location = center + direction * 3.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = str(VIEWS / filename)
    bpy.ops.render.render(write_still=True)
    print(f"SOURCE_REVIEW_VIEW={scene.render.filepath}")

print(
    "SOURCE_REVIEW_MESH="
    f"vertices:{len(actor.data.vertices)} faces:{len(actor.data.polygons)} "
    f"dimensions:{tuple(round(value, 6) for value in actor.dimensions)} "
    f"smooth_polygons:{sum(polygon.use_smooth for polygon in actor.data.polygons)}"
)
