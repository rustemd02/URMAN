"""Single source-only cleanup of the immutable TriPoSR head OBJ.

The raw OBJ remains untouched. This script keeps its +X-facing source axes,
removes only disconnected sub-100-vertex islands, applies one masked gentle
Laplacian pass and a single 20.5k-face decimation, then adds measured recessed
eye geometry. No runtime export, retopology, or body/rig integration is done.
"""

import os
import hashlib
from statistics import median

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree


ROOT = "/Users/unterlantas/Documents/GitHub/URMAN"
OUTPUT_DIR = os.path.join(
    ROOT,
    "assets/source/blender/photoworlds/W01/shurale_reconstruction_v1/refine-v1",
)
SOURCE_OBJ = os.path.join(
    ROOT,
    "assets/source/blender/photoworlds/W01/shurale_reconstruction_v1/"
    "triposr-output/head_mesh/0/mesh.obj",
)
SOURCE_SHA256 = "e770cd1dbd54a337ee2249b0720222345ffde4d119007eebd2cb0e30b8486455"

FRONT_DIRECTION = Vector((1.0, 0.0, 0.0))
EYE_SOCKET_SEEDS = (
    {"name": "L", "y": -0.16, "z": 0.15, "gaze_y": -0.154, "gaze_z": 0.148,
     "radius_y": 0.032, "radius_z": 0.024, "depth_radius": 0.028},
    {"name": "R", "y": 0.15, "z": 0.08, "gaze_y": 0.145, "gaze_z": 0.077,
     "radius_y": 0.030, "radius_z": 0.022, "depth_radius": 0.028},
)


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for collection in list(bpy.data.collections):
        if collection.name != "Collection" and collection.users == 0:
            bpy.data.collections.remove(collection)


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as handle:
        for block in iter(lambda: handle.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def read_first_obj_vertex(path):
    with open(path, "r", encoding="utf-8") as handle:
        for line in handle:
            if line.startswith("v "):
                values = line.split()
                return tuple(float(v) for v in values[1:4])
    raise RuntimeError("OBJ contains no vertex records")


def connected_components(mesh):
    parent = list(range(len(mesh.vertices)))
    sizes = [1] * len(mesh.vertices)

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    def union(first, second):
        first_root = find(first)
        second_root = find(second)
        if first_root == second_root:
            return
        if sizes[first_root] < sizes[second_root]:
            first_root, second_root = second_root, first_root
        parent[second_root] = first_root
        sizes[first_root] += sizes[second_root]

    for polygon in mesh.polygons:
        indices = polygon.vertices
        for index in indices[1:]:
            union(indices[0], index)

    groups = {}
    for index in range(len(mesh.vertices)):
        groups.setdefault(find(index), []).append(index)
    return sorted(groups.values(), key=len, reverse=True)


def remove_disconnected_chips(obj, island_limit=100):
    mesh = obj.data
    components = connected_components(mesh)
    keep = set(components[0])
    removed_components = [component for component in components[1:] if len(component) < island_limit]
    if len(removed_components) != len(components) - 1:
        raise RuntimeError("Found a disconnected component at or above the conservative island limit")

    color_attribute = mesh.attributes.get("Color")
    if color_attribute is None or color_attribute.domain != "POINT":
        raise RuntimeError("Expected raw POINT-domain Color attribute")
    color_values = [tuple(item.color) for item in color_attribute.data]
    source_vertices = [tuple(vertex.co) for vertex in mesh.vertices]
    index_remap = {}
    retained_vertices = []
    retained_colors = []
    for old_index in range(len(mesh.vertices)):
        if old_index in keep:
            index_remap[old_index] = len(retained_vertices)
            retained_vertices.append(source_vertices[old_index])
            retained_colors.append(color_values[old_index])
    retained_faces = [
        tuple(index_remap[index] for index in polygon.vertices)
        for polygon in mesh.polygons
        if all(index in index_remap for index in polygon.vertices)
    ]
    removed_faces = sum(
        1 for polygon in mesh.polygons if any(index not in keep for index in polygon.vertices)
    )

    mesh.attributes.remove(color_attribute)
    mesh.clear_geometry()
    mesh.from_pydata(retained_vertices, [], retained_faces)
    mesh.update()
    new_color = mesh.attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    for item, color in zip(new_color.data, retained_colors):
        item.color = color

    return {
        "component_count_before": len(components),
        "largest_component_vertices": len(components[0]),
        "removed_component_sizes": [len(component) for component in removed_components],
        "removed_vertices": sum(len(component) for component in removed_components),
        "removed_faces": removed_faces,
    }


def add_cleanup_group(obj):
    group = obj.vertex_groups.new(name="GentleCleanupMask")
    buckets = {}
    for vertex in obj.data.vertices:
        x, y, z = vertex.co
        eye_left = ((y + 0.16) / 0.075) ** 2 + ((z - 0.15) / 0.055) ** 2 < 1.0
        eye_right = ((y - 0.15) / 0.075) ** 2 + ((z - 0.08) / 0.050) ** 2 < 1.0
        front_face = x > 0.07 and abs(y) < 0.25 and -0.10 < z < 0.24
        primary_horn = y > 0.20 and z > 0.29
        if eye_left or eye_right:
            weight = 0.05
        elif front_face or primary_horn:
            weight = 0.16
        else:
            weight = 0.72
        buckets.setdefault(weight, []).append(vertex.index)
    for weight, indices in buckets.items():
        group.add(indices, weight, "REPLACE")
    return group


def apply_controlled_cleanup(obj):
    cleanup_group = add_cleanup_group(obj)
    laplacian = obj.modifiers.new("Gentle selective surface cleanup", "LAPLACIANSMOOTH")
    laplacian.lambda_factor = 0.12
    laplacian.lambda_border = 0.08
    laplacian.iterations = 2
    laplacian_lambda = laplacian.lambda_factor
    laplacian_iterations = laplacian.iterations
    laplacian.use_volume_preserve = True
    laplacian.use_normalized = True
    laplacian.vertex_group = cleanup_group.name
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=laplacian.name)

    target_faces = 20500
    current_faces = len(obj.data.polygons)
    decimate = obj.modifiers.new("First LOD source reduction", "DECIMATE")
    decimate.decimate_type = "COLLAPSE"
    decimate.ratio = min(1.0, target_faces / current_faces)
    decimate.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    for polygon in obj.data.polygons:
        polygon.use_smooth = True
    obj.data.update()
    return {
        "cleanup_lambda": laplacian_lambda,
        "cleanup_iterations": laplacian_iterations,
        "decimate_target_before_eye_geometry": target_faces,
        "mesh_vertices_after_cleanup": len(obj.data.vertices),
        "mesh_polygons_after_cleanup": len(obj.data.polygons),
        "color_attribute_after_cleanup": (
            obj.data.attributes.get("Color").domain,
            obj.data.attributes.get("Color").data_type,
            len(obj.data.attributes.get("Color").data),
        ) if obj.data.attributes.get("Color") else None,
    }


def build_bvh(obj):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    tree = BVHTree.FromPolygons(
        [vertex.co.copy() for vertex in mesh.vertices],
        [list(polygon.vertices) for polygon in mesh.polygons],
        all_triangles=True,
    )
    evaluated.to_mesh_clear()
    return tree


def measured_socket(tree, y, z):
    center_hit = tree.ray_cast(Vector((0.8, y, z)), Vector((-1.0, 0.0, 0.0)), 1.6)
    if center_hit[0] is None:
        raise RuntimeError(f"No center ray hit at y={y}, z={z}")
    ring_offsets = (
        (-0.025, 0.0), (0.025, 0.0), (0.0, -0.020), (0.0, 0.020),
        (-0.018, -0.014), (0.018, -0.014), (-0.018, 0.014), (0.018, 0.014),
    )
    ring_x = []
    for delta_y, delta_z in ring_offsets:
        hit = tree.ray_cast(
            Vector((0.8, y + delta_y, z + delta_z)),
            Vector((-1.0, 0.0, 0.0)),
            1.6,
        )
        if hit[0] is not None:
            ring_x.append(hit[0].x)
    if len(ring_x) < 6:
        raise RuntimeError(f"Insufficient orbital-rim hits at y={y}, z={z}")
    floor_x = center_hit[0].x
    rim_x = median(ring_x)
    depth = rim_x - floor_x
    if depth < 0.008:
        raise RuntimeError(f"Measured socket is too shallow for recessed eye placement: {depth:.5f}")
    return {
        "surface_floor_x": floor_x,
        "rim_median_x": rim_x,
        "socket_depth": depth,
        "center_normal_x": center_hit[1].x,
    }


def make_principled(name, color, roughness, specular=0.28):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*color, 1.0)
    material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*color, 1.0)
    shader.inputs["Roughness"].default_value = roughness
    if "Specular IOR Level" in shader.inputs:
        shader.inputs["Specular IOR Level"].default_value = specular
    return material


def add_vertex_color_material():
    material = bpy.data.materials.new("TriPoSR Color attribute, original values")
    material.diffuse_color = (0.24, 0.18, 0.13, 1.0)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    shader = nodes.get("Principled BSDF")
    shader.inputs["Roughness"].default_value = 0.82
    color = nodes.new("ShaderNodeVertexColor")
    color.layer_name = "Color"
    material.node_tree.links.new(color.outputs["Color"], shader.inputs["Base Color"])
    return material


def new_eye_mesh(name, location, scale, material, collection, parent=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=1.0, location=location)
    eye = bpy.context.object
    eye.name = name
    eye.data.name = f"{name}_geometry"
    eye.scale = scale
    eye.data.materials.append(material)
    for polygon in eye.data.polygons:
        polygon.use_smooth = True
    if parent is not None:
        eye.parent = parent
        eye.matrix_parent_inverse = parent.matrix_world.inverted()
    for current in list(eye.users_collection):
        current.objects.unlink(eye)
    collection.objects.link(eye)
    return eye


def add_measured_eyes(head, clay, sclera, iris, pupil):
    scene = bpy.context.scene
    collection = bpy.data.collections.new("ShuraleEyeGeometry")
    scene.collection.children.link(collection)
    tree = build_bvh(head)
    result = []
    for seed in EYE_SOCKET_SEEDS:
        metrics = measured_socket(tree, seed["y"], seed["z"])
        depth_radius = seed["depth_radius"]
        # Keep the front cap inside the measured orbital rim rather than proud
        # of the surrounding face; the amount is derived from the real cavity.
        visible_depth = min(metrics["socket_depth"] * 0.72, metrics["socket_depth"] - 0.005)
        eye_front_x = metrics["surface_floor_x"] + visible_depth
        center_x = eye_front_x - depth_radius
        center = (center_x, seed["y"], seed["z"])
        prefix = f"ShuraleEye_{seed['name']}"
        eye = new_eye_mesh(
            f"{prefix}_Sclera",
            center,
            (depth_radius, seed["radius_y"], seed["radius_z"]),
            sclera,
            collection,
            head,
        )
        iris_depth = 0.0032
        iris_center_x = eye_front_x - 0.002
        iris_center_y = seed["gaze_y"]
        iris_center_z = seed["gaze_z"]
        new_eye_mesh(
            f"{prefix}_Iris",
            (iris_center_x, iris_center_y, iris_center_z),
            (iris_depth, 0.0105, 0.0105),
            iris,
            collection,
            head,
        )
        new_eye_mesh(
            f"{prefix}_Pupil",
            (iris_center_x + 0.0018, iris_center_y, iris_center_z),
            (0.0022, 0.0042, 0.0050),
            pupil,
            collection,
            head,
        )
        result.append({
            "name": seed["name"],
            "center": center,
            "iris_center": (iris_center_x, iris_center_y, iris_center_z),
            "visible_depth_in_socket": visible_depth,
            **metrics,
        })
    return collection, result


def configure_scene():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1200
    scene.render.resolution_y = 1400
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    world = scene.world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.18, 0.19, 0.21, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.20
    return scene


def point_object(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def make_camera(scene, center, direction, distance, ortho_scale):
    data = bpy.data.cameras.new("RefineReviewCamera")
    camera = bpy.data.objects.new("RefineReviewCamera", data)
    scene.collection.objects.link(camera)
    camera.location = Vector(center) + Vector(direction).normalized() * distance
    point_object(camera, center)
    data.type = "ORTHO"
    data.ortho_scale = ortho_scale
    scene.camera = camera
    return camera


def make_light(scene, name, watts, size, color):
    data = bpy.data.lights.new(name, "AREA")
    data.energy = watts
    data.shape = "DISK"
    data.size = size
    data.color = color
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    return obj


def position_lights(camera, lights, center, scale):
    rotation = camera.rotation_euler.to_matrix()
    right = rotation @ Vector((1.0, 0.0, 0.0))
    up = rotation @ Vector((0.0, 1.0, 0.0))
    toward_camera = (camera.location - Vector(center)).normalized()
    key, fill, rim = lights
    key.location = Vector(center) + toward_camera * (1.8 * scale) - right * (0.52 * scale) + up * (0.58 * scale)
    fill.location = Vector(center) + toward_camera * (1.45 * scale) + right * (0.72 * scale) + up * (0.08 * scale)
    rim.location = Vector(center) - toward_camera * (1.0 * scale) + up * (0.48 * scale)
    for light in lights:
        point_object(light, center)


def render_views(head, eyes, color_material, clay, eye_materials):
    scene = bpy.context.scene
    center = (0.0, 0.0, 0.0)
    scale = max(head.dimensions)
    distance = scale * 3.25
    camera = make_camera(scene, center, FRONT_DIRECTION, distance, scale * 1.20)
    lights = (
        make_light(scene, "Key softbox", 42.0, scale * 1.1, (1.0, 0.97, 0.93)),
        make_light(scene, "Fill softbox", 18.0, scale * 1.35, (0.86, 0.91, 1.0)),
        make_light(scene, "Rim softbox", 26.0, scale * 0.95, (1.0, 0.98, 0.94)),
    )

    final_views = (
        ("refined-head-clay-front.png", Vector((1.0, 0.0, 0.0))),
        ("refined-head-clay-three-quarter.png", Vector((0.839, 0.515, 0.16)).normalized()),
        ("refined-head-clay-profile.png", Vector((0.0, 1.0, 0.0))),
        ("refined-head-clay-back.png", Vector((-1.0, 0.0, 0.0))),
    )
    color_materials = [head.data.materials[0]]
    color_eye_materials = [obj.data.materials[0] for obj in eyes.objects]
    head.data.materials.clear()
    head.data.materials.append(clay)
    for obj in eyes.objects:
        obj.data.materials.clear()
        obj.data.materials.append(clay)

    for filename, direction in final_views:
        camera.location = Vector(center) + direction * distance
        point_object(camera, center)
        position_lights(camera, lights, center, scale)
        scene.render.filepath = os.path.join(OUTPUT_DIR, filename)
        bpy.ops.render.render(write_still=True)

    head.data.materials.clear()
    head.data.materials.append(color_material)
    for obj, material in zip(eyes.objects, color_eye_materials):
        obj.data.materials.clear()
        obj.data.materials.append(material)
    for filename, direction in (
        ("refined-head-color-front.png", Vector((1.0, 0.0, 0.0))),
        ("refined-head-color-three-quarter.png", Vector((0.839, 0.515, 0.16)).normalized()),
        ("refined-head-color-profile.png", Vector((0.0, 1.0, 0.0))),
    ):
        camera.location = Vector(center) + direction * distance
        point_object(camera, center)
        position_lights(camera, lights, center, scale)
        scene.render.filepath = os.path.join(OUTPUT_DIR, filename)
        bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    clear_scene()
    source_digest = sha256_file(SOURCE_OBJ)
    if source_digest != SOURCE_SHA256:
        raise RuntimeError(f"Raw OBJ changed: expected {SOURCE_SHA256}, got {source_digest}")

    scene = configure_scene()
    first_raw_vertex = read_first_obj_vertex(SOURCE_OBJ)
    bpy.ops.wm.obj_import(filepath=SOURCE_OBJ, forward_axis="NEGATIVE_Y", up_axis="Z")
    meshes = [obj for obj in bpy.context.selected_objects if obj.type == "MESH"]
    if len(meshes) != 1:
        raise RuntimeError(f"Expected one raw OBJ mesh, imported {len(meshes)}")
    head = meshes[0]
    head.name = "ShuraleReconstructedHead"
    head.data.name = "ShuraleReconstructedHeadGeometry"
    head.location = (0.0, 0.0, 0.0)
    head.rotation_euler = (0.0, 0.0, 0.0)
    head.scale = (1.0, 1.0, 1.0)
    imported_first_vertex = tuple(head.data.vertices[0].co)
    if any(abs(a - b) > 1e-6 for a, b in zip(first_raw_vertex, imported_first_vertex)):
        raise RuntimeError("OBJ importer changed raw source axes or coordinates")

    imported_counts = (len(head.data.vertices), len(head.data.edges), len(head.data.polygons))
    raw_component_report = remove_disconnected_chips(head)
    cleanup_report = apply_controlled_cleanup(head)
    if cleanup_report["mesh_polygons_after_cleanup"] < 15000 or cleanup_report["mesh_polygons_after_cleanup"] > 25000:
        raise RuntimeError("Cleaned head missed the agreed 15k-25k first-LOD polygon budget")
    if cleanup_report["color_attribute_after_cleanup"] is None:
        raise RuntimeError("Color attribute was lost during the controlled cleanup")

    vertex_color_material = add_vertex_color_material()
    head_material = vertex_color_material
    head.data.materials.clear()
    head.data.materials.append(head_material)

    clay = make_principled("Neutral clay review override", (0.14, 0.15, 0.16), 0.92, 0.18)
    sclera = make_principled("Restrained warm ash sclera", (0.18, 0.15, 0.12), 0.42, 0.28)
    iris = make_principled("Dark umber iris", (0.035, 0.022, 0.013), 0.31, 0.30)
    pupil = make_principled("Near-black pupil", (0.007, 0.005, 0.004), 0.22, 0.32)
    eye_collection, eye_metrics = add_measured_eyes(head, clay, sclera, iris, pupil)
    # Restore the non-emissive eye materials after the clay pass is assigned later.

    scene["source_obj"] = os.path.relpath(SOURCE_OBJ, ROOT)
    scene["source_obj_sha256"] = source_digest
    scene["source_front_axis"] = "+X (raw TriPoSR coordinates; no axis rotation)"
    scene["input_units"] = "normalized TriPoSR source coordinates; not calibrated meters"
    scene["imported_obj_counts"] = imported_counts
    scene["raw_island_cleanup"] = str(raw_component_report)
    scene["cleanup_summary"] = str(cleanup_report)
    scene["eye_socket_measurements"] = str(eye_metrics)

    render_views(head, eye_collection, vertex_color_material, clay, [sclera, iris, pupil])
    bpy.context.view_layer.objects.active = head
    bpy.ops.object.select_all(action="DESELECT")
    head.select_set(True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUTPUT_DIR, "shurale-head-refine-v1.blend"))

    print("SOURCE_SHA256", source_digest)
    print("SOURCE_FIRST_VERTEX", first_raw_vertex)
    print("IMPORTED_RAW_COUNTS", imported_counts)
    print("REMOVED_ISLANDS", raw_component_report)
    print("CLEANED_GEOMETRY", cleanup_report)
    print("EYE_SOCKET_MEASUREMENTS", eye_metrics)
    print("FINAL_TOTAL_POLYGONS", sum(len(obj.data.polygons) for obj in [head, *eye_collection.objects]))
    print("FINAL_OBJECTS", [(obj.name, len(obj.data.vertices), len(obj.data.polygons)) for obj in [head, *eye_collection.objects]])


if __name__ == "__main__":
    main()
