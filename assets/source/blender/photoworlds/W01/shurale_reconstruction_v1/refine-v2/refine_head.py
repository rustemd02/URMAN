"""One measured orbital/aperture cleanup study from the immutable TriPoSR OBJ.

This is a source-only DCC study. It keeps the raw +X front axis, removes only
disconnected noise islands, applies one spatially masked cleanup pass, cuts
two measured front-surface orbital openings, then fits restrained eyes behind
their rims. It does not export runtime assets or modify the raw OBJ/refine-v1.
"""

import hashlib
import math
from pathlib import Path
from statistics import median

import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree


def find_repo_root():
    for parent in Path(__file__).resolve().parents:
        if (parent / "AGENTS.md").is_file():
            return parent
    raise RuntimeError("Could not find repository root from this script")


ROOT = find_repo_root()
OUTPUT_DIR = ROOT / "assets/source/blender/photoworlds/W01/shurale_reconstruction_v1/refine-v2"
SOURCE_OBJ = ROOT / "assets/source/blender/photoworlds/W01/shurale_reconstruction_v1/triposr-output/head_mesh/0/mesh.obj"
SOURCE_SHA256 = "e770cd1dbd54a337ee2249b0720222345ffde4d119007eebd2cb0e30b8486455"
FRONT_DIRECTION = Vector((1.0, 0.0, 0.0))


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for block in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for collection in list(bpy.data.collections):
        if collection.name != "Collection" and collection.users == 0:
            bpy.data.collections.remove(collection)


def read_first_obj_vertex(path):
    with open(path, "r", encoding="utf-8") as handle:
        for line in handle:
            if line.startswith("v "):
                return tuple(float(value) for value in line.split()[1:4])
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
        first_root, second_root = find(first), find(second)
        if first_root == second_root:
            return
        if sizes[first_root] < sizes[second_root]:
            first_root, second_root = second_root, first_root
        parent[second_root] = first_root
        sizes[first_root] += sizes[second_root]

    for polygon in mesh.polygons:
        for index in polygon.vertices[1:]:
            union(polygon.vertices[0], index)

    groups = {}
    for index in range(len(mesh.vertices)):
        groups.setdefault(find(index), []).append(index)
    return sorted(groups.values(), key=len, reverse=True)


def remove_disconnected_chips(obj, island_limit=100):
    mesh = obj.data
    components = connected_components(mesh)
    keep = set(components[0])
    removed_components = [part for part in components[1:] if len(part) < island_limit]
    if len(removed_components) != len(components) - 1:
        raise RuntimeError("Found a disconnected component above the conservative island limit")

    color = mesh.attributes.get("Color")
    if color is None or color.domain != "POINT":
        raise RuntimeError("Expected source POINT-domain Color attribute")
    colors = [tuple(item.color) for item in color.data]
    coords = [tuple(vertex.co) for vertex in mesh.vertices]
    remap, kept_coords, kept_colors = {}, [], []
    for old_index, coord in enumerate(coords):
        if old_index in keep:
            remap[old_index] = len(kept_coords)
            kept_coords.append(coord)
            kept_colors.append(colors[old_index])
    faces = [tuple(remap[index] for index in poly.vertices)
             for poly in mesh.polygons if all(index in remap for index in poly.vertices)]
    removed_faces = sum(1 for poly in mesh.polygons if any(index not in keep for index in poly.vertices))

    mesh.attributes.remove(color)
    mesh.clear_geometry()
    mesh.from_pydata(kept_coords, [], faces)
    mesh.update()
    new_color = mesh.attributes.new(name="Color", type="FLOAT_COLOR", domain="POINT")
    for item, value in zip(new_color.data, kept_colors):
        item.color = value
    return {
        "components_before": len(components),
        "largest_component_vertices": len(components[0]),
        "removed_component_sizes": [len(part) for part in removed_components],
        "removed_vertices": sum(len(part) for part in removed_components),
        "removed_faces": removed_faces,
    }


def build_bvh(obj):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    try:
        return BVHTree.FromPolygons(
            [vertex.co.copy() for vertex in mesh.vertices],
            [list(poly.vertices) for poly in mesh.polygons],
            all_triangles=True,
        )
    finally:
        evaluated.to_mesh_clear()


def front_surface_x(tree, y, z, ray_x=1.2):
    hit = tree.ray_cast(Vector((ray_x, y, z)), Vector((-1.0, 0.0, 0.0)), 2.4)
    return hit[0].x if hit[0] is not None else None


def orbital_score_grid(tree, bounds):
    min_y, max_y = bounds[1]
    min_z, max_z = bounds[2]
    height = max_z - min_z
    # Search the central facial band from an image-space projection of the
    # neutral mesh; the aperture centers themselves are selected by surface
    # depth, not hardcoded eye coordinates.
    step = 0.006
    y0 = max(min_y + 0.035, -0.26)
    y1 = min(max_y - 0.035, 0.26)
    z0 = min_z + height * 0.49
    z1 = min_z + height * 0.77
    ys = [y0 + i * step for i in range(int((y1 - y0) / step) + 1)]
    zs = [z0 + i * step for i in range(int((z1 - z0) / step) + 1)]
    surface = [[front_surface_x(tree, y, z) for y in ys] for z in zs]
    scores = [[None for _ in ys] for _ in zs]

    # A socket is a local inward depth valley against a surrounding orbital
    # rim. Use the median of a projected annulus to ignore isolated mesh noise.
    offsets = []
    for dz in range(-7, 8):
        for dy in range(-7, 8):
            radius = math.hypot(dy, dz)
            if 4.5 <= radius <= 7.5:
                offsets.append((dy, dz))
    for zi in range(8, len(zs) - 8):
        for yi in range(8, len(ys) - 8):
            center = surface[zi][yi]
            ring = [surface[zi + dz][yi + dy] for dy, dz in offsets
                    if surface[zi + dz][yi + dy] is not None]
            if center is not None and len(ring) >= len(offsets) * 0.70:
                scores[zi][yi] = median(ring) - center

    # Smooth only the scalar depth score for stable peak selection; source
    # vertices remain untouched here.
    smoothed = [[None for _ in ys] for _ in zs]
    for zi in range(2, len(zs) - 2):
        for yi in range(2, len(ys) - 2):
            nearby = [scores[zj][yj] for zj in range(zi - 2, zi + 3)
                      for yj in range(yi - 2, yi + 3) if scores[zj][yj] is not None]
            if nearby:
                smoothed[zi][yi] = median(nearby)

    peak_candidates = []
    for zi in range(3, len(zs) - 3):
        for yi in range(3, len(ys) - 3):
            value = smoothed[zi][yi]
            if value is None or value < 0.006:
                continue
            neighborhood = [smoothed[zj][yj] for zj in range(zi - 2, zi + 3)
                            for yj in range(yi - 2, yi + 3) if smoothed[zj][yj] is not None]
            if value >= max(neighborhood):
                local_raw = [
                    (scores[zj][yj], yj, zj)
                    for zj in range(zi - 2, zi + 3)
                    for yj in range(yi - 2, yi + 3)
                    if scores[zj][yj] is not None
                ]
                raw_score, raw_yi, raw_zi = max(local_raw, key=lambda item: item[0])
                peak_candidates.append({
                    "y": ys[raw_yi], "z": zs[raw_zi], "score": raw_score,
                    "surface_x": surface[raw_zi][raw_yi],
                })

    # Collapse the flat top of one socket to a single strongest measured
    # surface valley before pairing the two sides.
    peaks = []
    for candidate in sorted(peak_candidates, key=lambda peak: peak["score"], reverse=True):
        if all(math.hypot(candidate["y"] - prior["y"], candidate["z"] - prior["z"]) >= 0.032
               for prior in peaks):
            peaks.append(candidate)

    # Choose the strongest opposing-side pair at a shared eye-line. The
    # small alignment penalties select a bilateral orbit pair over nose/ear
    # concavities without prescribing their actual source coordinates.
    negative = [peak for peak in peaks if peak["y"] < 0]
    positive = [peak for peak in peaks if peak["y"] > 0]
    pairs = []
    for left in negative:
        for right in positive:
            separation = right["y"] - left["y"]
            z_delta = abs(right["z"] - left["z"])
            midpoint = abs((right["y"] + left["y"]) * 0.5)
            if not 0.075 <= separation <= 0.36 or z_delta > 0.065 or midpoint > 0.14:
                continue
            score = left["score"] + right["score"] - 0.08 * z_delta - 0.025 * midpoint
            pairs.append((score, left, right))
    if not pairs:
        top = sorted(peaks, key=lambda peak: peak["score"], reverse=True)[:12]
        raise RuntimeError(f"Could not identify a bilateral orbital-depth pair; candidates={top}")
    pairs.sort(key=lambda pair: pair[0], reverse=True)
    chosen = pairs[0]
    chosen_pair = [chosen[1], chosen[2]]
    for side, peak in zip(("L", "R"), chosen_pair):
        peak["side"] = side
        peak["grid_step"] = step
        peak["depth_valley_score"] = peak["score"]
    return chosen_pair, sorted(peaks, key=lambda peak: peak["score"], reverse=True)[:16]


def measure_aperture(tree, center):
    cy, cz = center["y"], center["z"]
    floor_x = front_surface_x(tree, cy, cz)
    if floor_x is None:
        raise RuntimeError(f"No front surface under detected {center['side']} orbit")
    profile_step = 0.002
    score_depth = center["depth_valley_score"]
    threshold = max(0.004, min(0.014, score_depth * 0.48))

    def radius_in_direction(angle):
        direction_y, direction_z = math.cos(angle), math.sin(angle)
        for index in range(1, 26):
            delta = index * profile_step
            value = front_surface_x(tree, cy + direction_y * delta, cz + direction_z * delta)
            if value is None or value - floor_x >= threshold:
                return delta
        return 0.05

    horizontal = [radius_in_direction(math.radians(angle)) for angle in (0, 180)]
    vertical = [radius_in_direction(math.radians(angle)) for angle in (90, 270)]
    # Keep a measured portion of each socket's actual floor-to-rim extent as
    # the opening, leaving the rest of the orbital rim as visible eyelid mass.
    half_width = max(0.020, min(0.034, median(horizontal) * 0.92))
    half_height = max(0.012, min(0.023, median(vertical) * 0.88))
    rim_x = floor_x + score_depth
    depth = score_depth
    if depth < 0.006:
        raise RuntimeError(f"Detected {center['side']} orbit has insufficient measured depth: {depth:.5f}")
    return {
        **center,
        "surface_floor_x": floor_x,
        "rim_median_x": rim_x,
        "socket_depth": depth,
        "horizontal_half_radii": horizontal,
        "vertical_half_radii": vertical,
        "aperture_half_width": half_width,
        "aperture_half_height": half_height,
        "aperture_rim_x_samples": 0,
        "aperture_threshold": threshold,
    }


def add_cleanup_group(obj, orbits, bounds):
    min_x, max_x = bounds[0]
    min_y, max_y = bounds[1]
    group = obj.vertex_groups.new(name="FeatureAwareCleanupMask")
    buckets = {}
    face_mid_y = (orbits[0]["y"] + orbits[1]["y"]) * 0.5
    face_eye_z = (orbits[0]["z"] + orbits[1]["z"]) * 0.5
    for vertex in obj.data.vertices:
        x, y, z = vertex.co
        front_weight = max(0.0, min(1.0, (x - min_x) / max(0.001, max_x - min_x)))
        primary_horn = y > 0.19 and z > 0.28
        eye_region = any(
            ((y - orbit["y"]) / max(orbit["aperture_half_width"] * 2.4, 0.05)) ** 2
            + ((z - orbit["z"]) / max(orbit["aperture_half_height"] * 2.8, 0.045)) ** 2 < 1.0
            for orbit in orbits
        )
        central_face = abs(y - face_mid_y) < 0.19 and face_eye_z - 0.15 < z < face_eye_z + 0.16
        nose_jaw = abs(y - face_mid_y) < 0.052 and face_eye_z - 0.21 < z < face_eye_z + 0.02
        ear_base = abs(y) > min(abs(min_y), abs(max_y)) * 0.68 and face_eye_z - 0.15 < z < face_eye_z + 0.04
        if primary_horn or nose_jaw:
            weight = 0.05
        elif eye_region:
            weight = 0.08
        elif ear_base:
            weight = 0.24
        elif central_face:
            weight = 0.34 * front_weight + 0.20
        else:
            # Stronger cleanup is confined to noisy crown/side/back surface;
            # recognizable orbital and front-face planes stay protected.
            weight = 0.82
        buckets.setdefault(weight, []).append(vertex.index)
    for weight, indices in buckets.items():
        group.add(indices, weight, "REPLACE")
    return group


def apply_feature_aware_cleanup(obj, orbits, bounds):
    group = add_cleanup_group(obj, orbits, bounds)
    group_name = group.name
    laplacian_lambda = 0.28
    laplacian_iterations = 6
    smooth = obj.modifiers.new("Masked broad-ripple cleanup", "LAPLACIANSMOOTH")
    smooth.lambda_factor = laplacian_lambda
    smooth.lambda_border = 0.08
    smooth.iterations = laplacian_iterations
    smooth.use_volume_preserve = True
    smooth.use_normalized = True
    smooth.vertex_group = group.name
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=smooth.name)
    for polygon in obj.data.polygons:
        polygon.use_smooth = True
    obj.data.update()
    color = obj.data.attributes.get("Color")
    if color is None or color.domain != "POINT":
        raise RuntimeError("Cleanup lost the source point-color attribute")
    return {
        "laplacian_lambda": laplacian_lambda,
        "laplacian_iterations": laplacian_iterations,
        "cleanup_mask": group_name,
        "body_vertices_after_masked_smoothing": len(obj.data.vertices),
        "body_polygons_after_masked_smoothing": len(obj.data.polygons),
        "source_color_domain": color.domain,
        "source_color_type": color.data_type,
        "source_color_values": len(color.data),
    }


def reduce_source_mesh(obj, target_faces=7600):
    modifier = obj.modifiers.new("Budgeted head source reduction", "DECIMATE")
    modifier.decimate_type = "COLLAPSE"
    modifier.ratio = min(1.0, target_faces / max(1, len(obj.data.polygons)))
    modifier.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    for polygon in obj.data.polygons:
        polygon.use_smooth = True
    obj.data.update()
    return {"target_body_faces": target_faces, "body_vertices": len(obj.data.vertices),
            "body_polygons": len(obj.data.polygons)}


def cut_measured_orbital_apertures(head, orbits):
    bm = bmesh.new()
    bm.from_mesh(head.data)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    result = {}
    for orbit in orbits:
        local_region = []
        for face in bm.faces:
            if abs(face.normal.x) < 0.12:
                continue
            center = face.calc_center_median()
            normalized = (
                ((center.y - orbit["y"]) / (orbit["aperture_half_width"] * 2.6)) ** 2
                + ((center.z - orbit["z"]) / (orbit["aperture_half_height"] * 2.8)) ** 2
            )
            if normalized < 1.0 and center.x > orbit["surface_floor_x"] - orbit["socket_depth"] * 0.35:
                local_region.append(face)
        region_edges = {edge for face in local_region for edge in face.edges}
        if len(region_edges) < 8:
            bm.free()
            raise RuntimeError(f"Could not locally refine {orbit['side']} orbital rim")
        # The donor budget leaves too few triangles for an accurately cut
        # eyelid opening. Refine only the measured orbital patch before cutting.
        bmesh.ops.subdivide_edges(
            bm, edges=list(region_edges), cuts=3, smooth=0.0, use_grid_fill=False
        )
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.normal_update()
        opening_faces = []
        for face in bm.faces:
            if abs(face.normal.x) < 0.12:
                continue
            center = face.calc_center_median()
            normalized = (
                ((center.y - orbit["y"]) / orbit["aperture_half_width"]) ** 2
                + ((center.z - orbit["z"]) / orbit["aperture_half_height"]) ** 2
            )
            # Open only the outward shell above the measured socket floor;
            # retaining the recess backing prevents a see-through tunnel.
            if normalized < 1.0 and center.x > orbit["surface_floor_x"] - 0.001:
                opening_faces.append(face)
        if len(opening_faces) < 6:
            bm.free()
            raise RuntimeError(f"{orbit['side']} measured eye opening removed only {len(opening_faces)} faces")
        bmesh.ops.delete(bm, geom=opening_faces, context="FACES_ONLY")
        bm.normal_update()
        boundary = [edge for edge in bm.edges if edge.is_boundary]
        eye_boundary = []
        for edge in boundary:
            midpoint = (edge.verts[0].co + edge.verts[1].co) * 0.5
            normalized = (
                ((midpoint.y - orbit["y"]) / orbit["aperture_half_width"]) ** 2
                + ((midpoint.z - orbit["z"]) / orbit["aperture_half_height"]) ** 2
            )
            if 0.35 <= normalized <= 2.1:
                eye_boundary.append(edge)
        if len(eye_boundary) < 8:
            bm.free()
            raise RuntimeError(f"{orbit['side']} aperture boundary collapsed to {len(eye_boundary)} edges")
        result[orbit["side"]] = {
            "subdivided_region_edges": len(region_edges),
            "faces_removed": len(opening_faces),
            "measured_boundary_edges": len(eye_boundary),
        }
    loose = [edge for edge in bm.edges if not edge.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="EDGES")
    loose_verts = [vertex for vertex in bm.verts if not vertex.link_edges]
    if loose_verts:
        bmesh.ops.delete(bm, geom=loose_verts, context="VERTS")
    bm.normal_update()
    bm.to_mesh(head.data)
    bm.free()
    head.data.update()
    return result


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


def new_eye_mesh(name, location, scale, material, collection, segments, rings):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=1.0, location=location)
    eye = bpy.context.object
    eye.name = name
    eye.data.name = f"{name}_geometry"
    eye.scale = scale
    eye.data.materials.append(material)
    for polygon in eye.data.polygons:
        polygon.use_smooth = True
    for current in list(eye.users_collection):
        current.objects.unlink(eye)
    collection.objects.link(eye)
    return eye


def add_orbital_eyes(head, orbits):
    collection = bpy.data.collections.new("ShuraleMeasuredEyeGeometry")
    bpy.context.scene.collection.children.link(collection)
    mats = {
        "sclera": make_principled("Recessed ash-gray sclera", (0.105, 0.088, 0.072), 0.35, 0.34),
        "iris": make_principled("Restrained dark umber iris", (0.035, 0.020, 0.011), 0.28, 0.40),
        "pupil": make_principled("Near-black pupil", (0.006, 0.004, 0.003), 0.20, 0.44),
    }
    materials, eye_reports = [], []
    face_mid = sum(orbit["y"] for orbit in orbits) * 0.5
    for orbit in orbits:
        depth = orbit["socket_depth"]
        rx = max(0.012, min(0.024, depth * 0.62))
        ry = orbit["aperture_half_width"] * 1.05
        rz = orbit["aperture_half_height"] * 1.05
        center_x = orbit["surface_floor_x"] + depth * 0.23
        eye_front_x = center_x + rx
        prefix = f"ShuraleEye_{orbit['side']}"
        eye = new_eye_mesh(prefix + "_Sclera", (center_x, orbit["y"], orbit["z"]),
                           (rx, ry, rz), mats["sclera"], collection, 20, 10)
        materials.append(mats["sclera"])
        gaze_y = max(-ry * 0.22, min(ry * 0.22, (face_mid - orbit["y"]) * 0.15))
        gaze_z = -rz * 0.03
        normalized = (gaze_y / ry) ** 2 + (gaze_z / rz) ** 2
        iris_surface_x = center_x + rx * math.sqrt(max(0.0, 1.0 - normalized)) + 0.00025
        iris_ry = min(0.0095, ry * 0.38)
        iris_rz = min(0.0095, rz * 0.42)
        iris = new_eye_mesh(prefix + "_Iris", (iris_surface_x, orbit["y"] + gaze_y, orbit["z"] + gaze_z),
                            (0.0018, iris_ry, iris_rz), mats["iris"], collection, 16, 8)
        pupil_x = iris_surface_x + 0.0012
        pupil = new_eye_mesh(prefix + "_Pupil", (pupil_x, orbit["y"] + gaze_y, orbit["z"] + gaze_z),
                             (0.0011, min(0.0046, iris_ry * 0.52), min(0.0052, iris_rz * 0.56)),
                             mats["pupil"], collection, 12, 6)
        materials.extend((mats["iris"], mats["pupil"]))
        eye_reports.append({
            "side": orbit["side"],
            "socket_floor_x": orbit["surface_floor_x"],
            "rim_x": orbit["rim_median_x"],
            "eye_front_x": eye_front_x,
            "recess_from_rim": orbit["rim_median_x"] - eye_front_x,
            "center_yz": (orbit["y"], orbit["z"]),
            "aperture_half_width_height": (orbit["aperture_half_width"], orbit["aperture_half_height"]),
            "gaze_offset_yz": (gaze_y, gaze_z),
            "objects": (eye.name, iris.name, pupil.name),
        })
    return collection, materials, eye_reports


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
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.18, 0.19, 0.21, 1.0)
    scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.20
    return scene


def point_object(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def make_camera(scene, center, direction, distance, ortho_scale):
    data = bpy.data.cameras.new("RefineV2ReviewCamera")
    camera = bpy.data.objects.new("RefineV2ReviewCamera", data)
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


def render_views(head, eye_collection, body_color, clay):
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
    views = (
        ("refined-v2-head-clay-front.png", Vector((1.0, 0.0, 0.0))),
        ("refined-v2-head-clay-three-quarter.png", Vector((0.839, 0.515, 0.16)).normalized()),
        ("refined-v2-head-clay-profile.png", Vector((0.0, 1.0, 0.0))),
        ("refined-v2-head-clay-back.png", Vector((-1.0, 0.0, 0.0))),
    )
    saved_body = list(head.data.materials)
    saved_eye = {obj.name: list(obj.data.materials) for obj in eye_collection.objects}
    head.data.materials.clear()
    head.data.materials.append(clay)
    for obj in eye_collection.objects:
        obj.data.materials.clear()
        obj.data.materials.append(clay)
    for filename, direction in views:
        camera.location = Vector(center) + direction * distance
        point_object(camera, center)
        position_lights(camera, lights, center, scale)
        scene.render.filepath = str(OUTPUT_DIR / filename)
        bpy.ops.render.render(write_still=True)

    head.data.materials.clear()
    for material in saved_body:
        head.data.materials.append(material)
    for obj in eye_collection.objects:
        obj.data.materials.clear()
        for material in saved_eye[obj.name]:
            obj.data.materials.append(material)
    for filename, direction in (
        ("refined-v2-head-color-front.png", Vector((1.0, 0.0, 0.0))),
        ("refined-v2-head-color-three-quarter.png", Vector((0.839, 0.515, 0.16)).normalized()),
        ("refined-v2-head-color-profile.png", Vector((0.0, 1.0, 0.0))),
    ):
        camera.location = Vector(center) + direction * distance
        point_object(camera, center)
        position_lights(camera, lights, center, scale)
        scene.render.filepath = str(OUTPUT_DIR / filename)
        bpy.ops.render.render(write_still=True)


def main():
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    clear_scene()
    source_digest = sha256_file(SOURCE_OBJ)
    if source_digest != SOURCE_SHA256:
        raise RuntimeError(f"Raw OBJ changed: expected {SOURCE_SHA256}, got {source_digest}")
    scene = configure_scene()
    first_raw_vertex = read_first_obj_vertex(SOURCE_OBJ)
    bpy.ops.wm.obj_import(filepath=str(SOURCE_OBJ), forward_axis="NEGATIVE_Y", up_axis="Z")
    meshes = [obj for obj in bpy.context.selected_objects if obj.type == "MESH"]
    if len(meshes) != 1:
        raise RuntimeError(f"Expected one raw OBJ mesh, imported {len(meshes)}")
    head = meshes[0]
    head.name = "ShuraleReconstructedHeadV2"
    head.data.name = "ShuraleReconstructedHeadV2Geometry"
    head.location = (0.0, 0.0, 0.0)
    head.rotation_euler = (0.0, 0.0, 0.0)
    head.scale = (1.0, 1.0, 1.0)
    if any(abs(a - b) > 1e-6 for a, b in zip(first_raw_vertex, head.data.vertices[0].co)):
        raise RuntimeError("OBJ importer changed source coordinates or +X front axis")
    imported_counts = (len(head.data.vertices), len(head.data.edges), len(head.data.polygons))
    bounds = tuple((min(vertex.co[axis] for vertex in head.data.vertices),
                    max(vertex.co[axis] for vertex in head.data.vertices)) for axis in range(3))

    # First locate the two actual front-surface valleys on the neutral source;
    # their depth profiles, not guessed coordinates, define the apertures.
    raw_tree = build_bvh(head)
    raw_orbits, raw_peak_report = orbital_score_grid(raw_tree, bounds)
    raw_orbits = [measure_aperture(raw_tree, orbit) for orbit in raw_orbits]
    islands = remove_disconnected_chips(head)

    # Rebuild bounds after chip removal and apply a region-aware smoothing pass.
    bounds_after_islands = tuple((min(vertex.co[axis] for vertex in head.data.vertices),
                                  max(vertex.co[axis] for vertex in head.data.vertices)) for axis in range(3))
    cleanup_report = apply_feature_aware_cleanup(head, raw_orbits, bounds_after_islands)

    # Re-measure the cleaned high-resolution mesh; eye centers stay tied to
    # actual depth valleys and may move only by the source cleanup deformation.
    cleaned_tree = build_bvh(head)
    cleaned_orbits, cleaned_peak_report = orbital_score_grid(cleaned_tree, bounds_after_islands)
    cleaned_orbits = [measure_aperture(cleaned_tree, orbit) for orbit in cleaned_orbits]
    for source, cleaned in zip(raw_orbits, cleaned_orbits):
        drift = math.hypot(source["y"] - cleaned["y"], source["z"] - cleaned["z"])
        cleaned["raw_center_yz"] = (source["y"], source["z"])
        cleaned["center_drift_after_cleanup"] = drift
        if drift > 0.035:
            raise RuntimeError(f"Cleanup moved {cleaned['side']} orbit center by {drift:.4f} source units")

    reduction_report = reduce_source_mesh(head, target_faces=7600)
    budget_tree = build_bvh(head)
    for orbit in cleaned_orbits:
        reduced_floor = front_surface_x(budget_tree, orbit["y"], orbit["z"])
        if reduced_floor is None:
            raise RuntimeError(f"Reduced head lost the {orbit['side']} orbital center surface")
        floor_shift = abs(reduced_floor - orbit["surface_floor_x"])
        orbit["floor_x_shift_from_budget_reduction"] = floor_shift
        if floor_shift > 0.025:
            raise RuntimeError(f"Budget reduction shifted {orbit['side']} socket floor by {floor_shift:.4f}")
        orbit["surface_floor_x"] = reduced_floor
        orbit["rim_median_x"] = reduced_floor + orbit["socket_depth"]

    # Material/color data are preserved through island removal and cleanup.
    body_color = add_vertex_color_material()
    head.data.materials.clear()
    head.data.materials.append(body_color)
    removed_aperture_faces = cut_measured_orbital_apertures(head, cleaned_orbits)
    eye_collection, eye_materials, eye_report = add_orbital_eyes(head, cleaned_orbits)
    clay = make_principled("Neutral clay review override", (0.14, 0.15, 0.16), 0.92, 0.18)

    scene["source_obj"] = str(SOURCE_OBJ.relative_to(ROOT))
    scene["source_obj_sha256"] = source_digest
    scene["source_front_axis"] = "+X (raw TriPoSR coordinates; no axis rotation)"
    scene["input_units"] = "normalized TriPoSR source coordinates; not calibrated meters"
    scene["imported_obj_counts"] = imported_counts
    scene["removed_island_report"] = str(islands)
    scene["raw_orbital_peaks"] = str(raw_peak_report)
    scene["cleaned_orbital_peaks"] = str(cleaned_peak_report)
    scene["measured_orbit_apertures"] = str(cleaned_orbits)
    scene["removed_aperture_faces"] = str(removed_aperture_faces)
    scene["cleanup_summary"] = str(cleanup_report)
    scene["budget_reduction_summary"] = str(reduction_report)
    scene["eye_fit_report"] = str(eye_report)
    scene["eye_geometry_total_polygons"] = sum(len(obj.data.polygons) for obj in eye_collection.objects)
    total_triangles = sum(max(0, len(poly.vertices) - 2) for obj in [head, *eye_collection.objects]
                          for poly in obj.data.polygons)
    if total_triangles < 7000 or total_triangles > 10000:
        raise RuntimeError(f"Head plus eye geometry is outside the 7k-10k triangle donor budget: {total_triangles}")
    scene["head_plus_eyes_triangles"] = total_triangles

    render_views(head, eye_collection, body_color, clay)
    bpy.context.view_layer.objects.active = head
    bpy.ops.object.select_all(action="DESELECT")
    head.select_set(True)
    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT_DIR / "shurale-head-refine-v2.blend"))

    print("SOURCE_SHA256", source_digest)
    print("SOURCE_FIRST_VERTEX", first_raw_vertex)
    print("IMPORTED_RAW_COUNTS", imported_counts)
    print("BOUNDS_XYZ", bounds)
    print("REMOVED_ISLANDS", islands)
    print("RAW_ORBITAL_PEAKS", raw_peak_report)
    print("RAW_MEASURED_ORBITS", raw_orbits)
    print("CLEANED_ORBITAL_PEAKS", cleaned_peak_report)
    print("CLEANED_MEASURED_ORBITS", cleaned_orbits)
    print("CLEANUP", cleanup_report)
    print("BUDGET_REDUCTION", reduction_report)
    print("APERTURE_FACES_REMOVED", removed_aperture_faces)
    print("EYE_FIT", eye_report)
    print("TOTAL_TRIANGLES", total_triangles)


if __name__ == "__main__":
    main()
