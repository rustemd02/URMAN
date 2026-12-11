import hashlib
import json
from array import array
from pathlib import Path
import struct
import sys
from hashlib import blake2b

import bpy
from mathutils import Vector


ROOT = Path("/Users/unterlantas/Documents/GitHub/URMAN")
ASSET_DIR = ROOT / "assets/source/blender/act1/hero_house_meshy_v1"
SOURCE_GLB = ASSET_DIR / "meshy71-original.glb"
INPUT_IMAGE = ASSET_DIR / "input-hero-house-v1.png"
IMPORT_BLEND = ASSET_DIR / "meshy71-original-blender-4.5.12.blend"
RENDER_DIR = ASSET_DIR / "renders"
REPORT = ASSET_DIR / "inspection-report.txt"
TEXTURED_GLB = ASSET_DIR / "meshy71-textured-4k.glb"
TEXTURED_BLEND = ASSET_DIR / "meshy71-textured-4k-blender-4.5.12.blend"
TEXTURED_RENDER_DIR = ASSET_DIR / "renders-textured"
TEXTURED_MANIFEST = ASSET_DIR / "meshy71-textured-4k-inspection.json"
REMESH_100K_GLB = ASSET_DIR / "meshy71-textured-100k.glb"
REMESH_100K_BLEND = ASSET_DIR / "meshy71-textured-100k-blender-4.5.12.blend"
REMESH_100K_RENDER_DIR = ASSET_DIR / "renders-textured-100k"
REMESH_100K_MANIFEST = ASSET_DIR / "meshy71-textured-100k-inspection.json"


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def connected_component_metrics(mesh):
    count = len(mesh.vertices)
    parent = list(range(count))
    rank = bytearray(count)

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    for edge in mesh.edges:
        left, right = find(edge.vertices[0]), find(edge.vertices[1])
        if left == right:
            continue
        if rank[left] < rank[right]:
            left, right = right, left
        parent[right] = left
        if rank[left] == rank[right]:
            rank[left] += 1
    stats = {}
    for index, vertex in enumerate(mesh.vertices):
        root = find(index)
        item = stats.setdefault(root, {
            "vertices": 0,
            "faces": 0,
            "material_faces": {},
            "mins": [float("inf"), float("inf"), float("inf")],
            "maxs": [float("-inf"), float("-inf"), float("-inf")],
        })
        item["vertices"] += 1
        for axis in range(3):
            item["mins"][axis] = min(item["mins"][axis], vertex.co[axis])
            item["maxs"][axis] = max(item["maxs"][axis], vertex.co[axis])
    for polygon in mesh.polygons:
        root = find(polygon.vertices[0])
        item = stats[root]
        item["faces"] += 1
        material_index = polygon.material_index
        item["material_faces"][material_index] = item["material_faces"].get(material_index, 0) + 1
    return list(stats.values())


def mesh_metrics(obj):
    mesh = obj.data
    components = connected_component_metrics(mesh)
    edge_face_counts = {}
    for polygon in mesh.polygons:
        for edge in polygon.edge_keys:
            key = tuple(sorted(edge))
            edge_face_counts[key] = edge_face_counts.get(key, 0) + 1
    boundary_edges = sum(uses == 1 for uses in edge_face_counts.values())
    overused_edges = sum(uses > 2 for uses in edge_face_counts.values())
    face_sizes = {}
    for polygon in mesh.polygons:
        size = len(polygon.vertices)
        face_sizes[size] = face_sizes.get(size, 0) + 1
    assigned_material_faces = {}
    for polygon in mesh.polygons:
        assigned_material_faces[polygon.material_index] = assigned_material_faces.get(polygon.material_index, 0) + 1

    points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    mins = [min(point[axis] for point in points) for axis in range(3)]
    maxs = [max(point[axis] for point in points) for axis in range(3)]
    material_names = [slot.material.name if slot.material else "<empty>" for slot in obj.material_slots]
    lines = [
        f"  {obj.name}: vertices={len(mesh.vertices)}, edges={len(mesh.edges)}, "
        f"faces={len(mesh.polygons)}, connected-components={len(components)}, "
        f"boundary-edges={boundary_edges}, edges-used-by->2-faces={overused_edges}",
        f"    face-sizes={face_sizes}, faces-by-material-index={assigned_material_faces}",
        f"    bounds=({mins[0]:.4f},{mins[1]:.4f},{mins[2]:.4f}).."
        f"({maxs[0]:.4f},{maxs[1]:.4f},{maxs[2]:.4f})",
        f"    material-slots={len(material_names)}: {', '.join(material_names) if material_names else '<none>'}",
    ]
    for index, component in enumerate(components, start=1):
        lines.append(
            f"    component-{index}: vertices={component['vertices']}, faces={component['faces']}, "
            f"local-bounds=({component['mins'][0]:.4f},{component['mins'][1]:.4f},{component['mins'][2]:.4f}).."
            f"({component['maxs'][0]:.4f},{component['maxs'][1]:.4f},{component['maxs'][2]:.4f}), "
            f"faces-by-material-index={component['material_faces']}"
        )
    for layer in mesh.uv_layers:
        coordinates = [item.uv for item in layer.data]
        if coordinates:
            u_min, u_max = min(p.x for p in coordinates), max(p.x for p in coordinates)
            v_min, v_max = min(p.y for p in coordinates), max(p.y for p in coordinates)
            lines.append(
                f"    UV {layer.name}: loops={len(coordinates)}, "
                f"range=({u_min:.5f},{v_min:.5f})..({u_max:.5f},{v_max:.5f})"
            )
        else:
            lines.append(f"    UV {layer.name}: loops=0")
    if not mesh.uv_layers:
        lines.append("    UV layers: none")
    return lines


def vec(values):
    return Vector((values[0], values[1], values[2]))


def make_camera(scene, name, location, target, ortho_width, filepath):
    data = bpy.data.cameras.new(name)
    camera = bpy.data.objects.new(name, data)
    scene.collection.objects.link(camera)
    camera.location = location
    camera.rotation_euler = (vec(target) - camera.location).to_track_quat("-Z", "Y").to_euler()
    data.type = "ORTHO"
    data.ortho_scale = ortho_width
    scene.camera = camera
    scene.render.filepath = str(filepath)
    bpy.ops.render.render(write_still=True)
    scene.collection.objects.unlink(camera)
    bpy.data.objects.remove(camera)
    bpy.data.cameras.remove(data)


def imported_objects(path):
    materials_before = {material.as_pointer() for material in bpy.data.materials}
    images_before = {image.as_pointer() for image in bpy.data.images}
    bpy.ops.import_scene.gltf(filepath=str(path))
    scene = bpy.context.scene
    scene.view_layers[0].update()
    objects = [obj for obj in scene.objects if obj.type == "MESH"]
    materials = [material for material in bpy.data.materials if material.as_pointer() not in materials_before]
    images = [image for image in bpy.data.images if image.as_pointer() not in images_before]
    if not objects:
        raise RuntimeError(f"GLB import produced no mesh objects: {path.name}")
    return objects, materials, images


def object_bounds(objects):
    points = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
    mins = [min(point[axis] for point in points) for axis in range(3)]
    maxs = [max(point[axis] for point in points) for axis in range(3)]
    return mins, maxs


def upstream_image_nodes(socket, visited=None):
    if visited is None:
        visited = set()
    found = {}
    for link in socket.links:
        node = link.from_node
        key = node.as_pointer()
        if key in visited:
            continue
        visited.add(key)
        if node.type == "TEX_IMAGE" and node.image:
            found[node.image.as_pointer()] = node.image.name
        else:
            for input_socket in node.inputs:
                if input_socket.is_linked:
                    found.update(upstream_image_nodes(input_socket, visited))
    return found


def pbr_material_metrics(material):
    result = {
        "name": material.name,
        "use_nodes": material.use_nodes,
        "base_color": [round(value, 6) for value in material.diffuse_color],
        "principled": [],
        "image_nodes": [],
        "node_graph": {"nodes": [], "links": []},
    }
    if not material.use_nodes or not material.node_tree:
        return result
    for node in material.node_tree.nodes:
        node_item = {"name": node.name, "type": node.type}
        for attribute in ("operation", "blend_type", "blend_mode", "interpolation", "extension"):
            if hasattr(node, attribute):
                node_item[attribute] = str(getattr(node, attribute))
        if node.type == "TEX_IMAGE" and node.image:
            node_item["image"] = node.image.name
        result["node_graph"]["nodes"].append(node_item)
        if node.type == "TEX_IMAGE" and node.image:
            image = node.image
            result["image_nodes"].append({
                "node": node.name,
                "image": image.name,
                "size": [int(image.size[0]), int(image.size[1])],
                "channels": int(image.channels),
                "depth": int(image.depth),
                "file_format": image.file_format,
                "colorspace": image.colorspace_settings.name,
                "alpha_mode": image.alpha_mode,
                "source": image.source,
                "packed": image.packed_file is not None,
                "has_data": bool(image.has_data),
                "interpolation": node.interpolation,
                "extension": node.extension,
            })
    result["node_graph"]["links"] = [{
        "from_node": link.from_node.name,
        "from_socket": link.from_socket.name,
        "to_node": link.to_node.name,
        "to_socket": link.to_socket.name,
    } for link in material.node_tree.links]
    for node in material.node_tree.nodes:
        if node.type != "BSDF_PRINCIPLED":
            continue
        item = {
            "node": node.name,
            "values": {},
            "texture_bindings": {},
        }
        for input_name in ("Base Color", "Metallic", "Roughness", "Normal", "Alpha", "Emission Color"):
            socket = node.inputs.get(input_name)
            if socket is None:
                continue
            if hasattr(socket, "default_value"):
                value = socket.default_value
                try:
                    item["values"][input_name] = [round(component, 6) for component in value]
                except TypeError:
                    item["values"][input_name] = round(float(value), 6)
            if socket.is_linked:
                item["texture_bindings"][input_name] = sorted(upstream_image_nodes(socket).values())
        result["principled"].append(item)
    return result


def geometry_digest(objects):
    objects_report = []
    aggregate = hashlib.sha256()
    for obj in sorted(objects, key=lambda value: value.name):
        mesh = obj.data
        coordinates = array("f", [0.0]) * (len(mesh.vertices) * 3)
        mesh.vertices.foreach_get("co", coordinates)
        loop_vertices = array("i", [0]) * len(mesh.loops)
        mesh.loops.foreach_get("vertex_index", loop_vertices)
        face_sizes = {}
        for polygon in mesh.polygons:
            count = len(polygon.vertices)
            face_sizes[count] = face_sizes.get(count, 0) + 1
        position_digest = hashlib.sha256(coordinates.tobytes()).hexdigest()
        # Quantize only for the cross-export geometric comparison: textured GLB
        # exporters may round float positions while splitting vertices at UV seams.
        quantized_positions = [
            struct.pack("<3i", *(round(coordinates[index * 3 + axis] * 100000) for axis in range(3)))
            for index in range(len(mesh.vertices))
        ]
        unique_positions = set(quantized_positions)
        unique_position_digest = hashlib.sha256(b"".join(sorted(unique_positions))).hexdigest()
        surface_sum = 0
        surface_xor = 0
        face_count = 0
        for polygon in mesh.polygons:
            face_payload = bytes((len(polygon.vertices),)) + b"".join(
                sorted(quantized_positions[index] for index in polygon.vertices)
            )
            face_value = int.from_bytes(blake2b(face_payload, digest_size=16).digest(), "little")
            surface_sum = (surface_sum + face_value) & ((1 << 128) - 1)
            surface_xor ^= face_value
            face_count += 1
        surface_digest = hashlib.sha256(
            face_count.to_bytes(8, "little")
            + surface_sum.to_bytes(16, "little")
            + surface_xor.to_bytes(16, "little")
        ).hexdigest()
        topology_hasher = hashlib.sha256()
        topology_hasher.update(loop_vertices.tobytes())
        loop_totals = array("i", (len(poly.vertices) for poly in mesh.polygons))
        topology_hasher.update(loop_totals.tobytes())
        matrix = [round(value, 9) for row in obj.matrix_world for value in row]
        matrix_bytes = struct.pack("<16d", *matrix)
        item = {
            "name": obj.name,
            "vertices": len(mesh.vertices),
            "edges": len(mesh.edges),
            "faces": len(mesh.polygons),
            "face_sizes": {str(key): value for key, value in sorted(face_sizes.items())},
            "unique_positions_quantized_1e-5": len(unique_positions),
            "unique_position_set_sha256_quantized_1e-5": unique_position_digest,
            "triangle_surface_multiset_sha256_quantized_1e-5": surface_digest,
            "uv_layers": [{
                "name": layer.name,
                "loops": len(layer.data),
                "bounds": [
                    round(min((entry.uv.x for entry in layer.data), default=0.0), 6),
                    round(min((entry.uv.y for entry in layer.data), default=0.0), 6),
                    round(max((entry.uv.x for entry in layer.data), default=0.0), 6),
                    round(max((entry.uv.y for entry in layer.data), default=0.0), 6),
                ],
            } for layer in mesh.uv_layers],
            "position_sha256": position_digest,
            "topology_sha256": topology_hasher.hexdigest(),
            "world_matrix": matrix,
            "material_slots": [slot.material.name if slot.material else None for slot in obj.material_slots],
        }
        points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
        item["world_bounds"] = [
            [round(min(point[axis] for point in points), 6) for axis in range(3)],
            [round(max(point[axis] for point in points), 6) for axis in range(3)],
        ]
        aggregate.update(obj.name.encode("utf-8"))
        aggregate.update(bytes.fromhex(position_digest))
        aggregate.update(bytes.fromhex(item["topology_sha256"]))
        aggregate.update(matrix_bytes)
        objects_report.append(item)
    return {"aggregate_sha256": aggregate.hexdigest(), "objects": objects_report}


def clear_imported_scene():
    for obj in list(bpy.context.scene.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for datablocks in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.cameras, bpy.data.lights):
        for datablock in list(datablocks):
            if datablock.users == 0:
                datablocks.remove(datablock)


def run_textured_inspection():
    if tuple(bpy.app.version[:3]) != (4, 5, 12):
        raise RuntimeError(f"Expected pinned Blender 4.5.12; got {bpy.app.version_string}")
    if not SOURCE_GLB.is_file() or not TEXTURED_GLB.is_file() or not INPUT_IMAGE.is_file():
        raise FileNotFoundError("Expected original/textured Meshy GLBs and owner-provided source image")

    scene = bpy.context.scene
    for old_object in list(scene.objects):
        bpy.data.objects.remove(old_object, do_unlink=True)
    original_objects, _, _ = imported_objects(SOURCE_GLB)
    original_geometry = geometry_digest(original_objects)
    original_bounds = object_bounds(original_objects)
    clear_imported_scene()

    textured_objects, imported_materials, imported_images = imported_objects(TEXTURED_GLB)
    textured_geometry = geometry_digest(textured_objects)
    textured_bounds = object_bounds(textured_objects)
    bounds_delta = max(
        abs(original_bounds[bound][axis] - textured_bounds[bound][axis])
        for bound in range(2) for axis in range(3)
    )
    mesh_signatures_equal = original_geometry["aggregate_sha256"] == textured_geometry["aggregate_sha256"]
    bpy.context.view_layer.update()
    mins, maxs = textured_bounds
    spans = [maxs[axis] - mins[axis] for axis in range(3)]
    center = [(mins[axis] + maxs[axis]) * 0.5 for axis in range(3)]
    up_axis = min(range(3), key=lambda axis: spans[axis])
    horizontal_axes = [axis for axis in range(3) if axis != up_axis]
    width_axis, front_depth_axis = 0, 1
    if width_axis not in horizontal_axes or front_depth_axis not in horizontal_axes:
        raise RuntimeError("Expected donor front width on X and facade depth on Y")
    height = spans[up_axis]
    max_horizontal = max(spans[horizontal_axes[0]], spans[horizontal_axes[1]])
    ortho_width = max(max_horizontal, height * 1.36) * 1.18
    TEXTURED_RENDER_DIR.mkdir(parents=True, exist_ok=True)

    build_hash = bpy.app.build_hash
    if isinstance(build_hash, bytes):
        build_hash = build_hash.decode(errors="replace")
    manifest = {
        "blender": {"version": bpy.app.version_string, "build_hash": build_hash},
        "source_glb": {
            "path": str(SOURCE_GLB.relative_to(ROOT)),
            "sha256": sha256(SOURCE_GLB),
            "bytes": SOURCE_GLB.stat().st_size,
        },
        "textured_glb": {
            "path": str(TEXTURED_GLB.relative_to(ROOT)),
            "sha256": sha256(TEXTURED_GLB),
            "bytes": TEXTURED_GLB.stat().st_size,
            "owner_expected_sha256": "5831a8e2b78915c6aafcc1cccf66dd26c8c198dbb86825776524581d362d63e5",
            "owner_reported_bytes": 57397424,
            "byte_count_matches_owner_report": TEXTURED_GLB.stat().st_size == 57397424,
        },
        "input_image": {
            "path": str(INPUT_IMAGE.relative_to(ROOT)),
            "sha256": sha256(INPUT_IMAGE),
            "bytes": INPUT_IMAGE.stat().st_size,
        },
        "geometry_comparison": {
            "exact_mesh_signature_equal": mesh_signatures_equal,
            "unique_position_sets_equal_at_1e-5": all(
                left["unique_position_set_sha256_quantized_1e-5"] == right["unique_position_set_sha256_quantized_1e-5"]
                for left, right in zip(original_geometry["objects"], textured_geometry["objects"])
            ),
            "triangle_surface_multisets_equal_at_1e-5": all(
                left["triangle_surface_multiset_sha256_quantized_1e-5"]
                == right["triangle_surface_multiset_sha256_quantized_1e-5"]
                for left, right in zip(original_geometry["objects"], textured_geometry["objects"])
            ),
            "position_quantization_meters": 0.00001,
            "surface_signature_method": "commutative sum/xor of per-face BLAKE2b-128 over sorted quantized vertex coordinates",
            "world_bounds_max_abs_delta": bounds_delta,
            "original": {"bounds": original_bounds, **original_geometry},
            "textured": {"bounds": textured_bounds, **textured_geometry},
        },
        "materials": [pbr_material_metrics(material) for material in imported_materials],
        "images": [{
            "name": image.name,
            "size": [int(image.size[0]), int(image.size[1])],
            "channels": int(image.channels),
            "depth": int(image.depth),
            "file_format": image.file_format,
            "colorspace": image.colorspace_settings.name,
            "alpha_mode": image.alpha_mode,
            "source": image.source,
            "packed": image.packed_file is not None,
            "has_data": bool(image.has_data),
            "users": int(image.users),
        } for image in imported_images],
        "material_assignments": [{
            "object": obj.name,
            "slots": [slot.material.name if slot.material else None for slot in obj.material_slots],
            "faces_by_material_index": {
                str(index): sum(polygon.material_index == index for polygon in obj.data.polygons)
                for index in range(len(obj.material_slots))
            },
        } for obj in textured_objects],
        "renders": [],
    }
    if manifest["textured_glb"]["sha256"] != manifest["textured_glb"]["owner_expected_sha256"]:
        raise RuntimeError("Textured GLB SHA-256 differs from owner-provided expected hash")
    # Save the faithful GLB import before adding any inspection stage objects.
    bpy.ops.file.pack_all()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(TEXTURED_BLEND))

    neutral_ground = bpy.data.materials.new("Neutral inspection ground (stage only)")
    neutral_ground.diffuse_color = (0.26, 0.27, 0.28, 1.0)
    neutral_ground.use_nodes = True
    ground_bsdf = neutral_ground.node_tree.nodes.get("Principled BSDF")
    ground_bsdf.inputs["Base Color"].default_value = (0.26, 0.27, 0.28, 1.0)
    ground_bsdf.inputs["Roughness"].default_value = 0.86
    floor_size = max_horizontal * 5.0
    floor_vertices = []
    for horizontal0, horizontal1 in [
        (-floor_size, -floor_size), (floor_size, -floor_size),
        (floor_size, floor_size), (-floor_size, floor_size),
    ]:
        values = [0.0, 0.0, 0.0]
        values[horizontal_axes[0]] = horizontal0
        values[horizontal_axes[1]] = horizontal1
        floor_vertices.append(tuple(values))
    floor_mesh = bpy.data.meshes.new("Inspection ground mesh (stage only)")
    floor_mesh.from_pydata(floor_vertices, [], [(0, 1, 2, 3)])
    floor_mesh.update()
    floor_obj = bpy.data.objects.new("Neutral inspection ground (stage only)", floor_mesh)
    scene.collection.objects.link(floor_obj)
    floor_obj.location[up_axis] = mins[up_axis] - 0.04
    floor_obj.data.materials.append(neutral_ground)

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1050
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.18, 0.19, 0.20, 1.0)
    background.inputs["Strength"].default_value = 0.32

    def add_area_light(name, offset0, offset1, height_offset, energy, size):
        data = bpy.data.lights.new(name, "AREA")
        obj = bpy.data.objects.new(name, data)
        scene.collection.objects.link(obj)
        data.energy = energy
        data.shape = "DISK"
        data.size = size
        position = list(center)
        position[horizontal_axes[0]] += offset0
        position[horizontal_axes[1]] += offset1
        position[up_axis] += height_offset
        obj.location = Vector(position)
        obj.rotation_euler = (Vector(center) - obj.location).to_track_quat("-Z", "Y").to_euler()

    add_area_light("Neutral white key (inspection stage)", -spans[width_axis] * 0.7,
                   -spans[front_depth_axis] * 0.85, height * 1.9, 720,
                   max_horizontal * 1.05)
    add_area_light("Soft neutral fill (inspection stage)", spans[width_axis] * 0.9,
                   -spans[front_depth_axis] * 0.2, height * 1.25, 180,
                   max_horizontal * 1.4)
    add_area_light("Neutral back fill (inspection stage)", 0,
                   spans[front_depth_axis] * 1.0, height * 1.65, 260,
                   max_horizontal * 1.2)

    camera_distance = max_horizontal * 2.7

    def camera_location(offset0, offset1, height_offset):
        values = list(center)
        values[horizontal_axes[0]] += offset0
        values[horizontal_axes[1]] += offset1
        values[up_axis] += height_offset
        return Vector(values)

    three_quarter = camera_location(camera_distance * 0.72, -camera_distance * 0.82, height * 0.22)
    detail_target = list(center)
    detail_target[width_axis] -= spans[width_axis] * 0.31
    detail_target[front_depth_axis] -= spans[front_depth_axis] * 0.34
    detail_target[up_axis] += height * 0.12
    detail_location = list(detail_target)
    detail_location[front_depth_axis] -= max_horizontal * 1.35
    detail_location[width_axis] -= spans[width_axis] * 0.15
    detail_location[up_axis] += height * 0.23
    view_specs = [
        ("front-three-quarter-textured.png", three_quarter, Vector(center), ortho_width),
        ("porch-window-detail-textured.png", Vector(detail_location), Vector(detail_target), max_horizontal * 0.78),
        ("backside-textured.png", camera_location(0.0, camera_distance, height * 0.18), Vector(center), ortho_width),
    ]
    for view_name, location, target, width in view_specs:
        relative_path = (TEXTURED_RENDER_DIR / view_name).relative_to(ROOT)
        make_camera(scene, view_name.removesuffix(".png"), location, target, width, ROOT / relative_path)
        manifest["renders"].append(str(relative_path))

    TEXTURED_MANIFEST.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Wrote {TEXTURED_BLEND}")
    print(f"Wrote {TEXTURED_MANIFEST}")
    print(f"Rendered {len(view_specs)} textured Cycles views in {TEXTURED_RENDER_DIR}")


def quick_mesh_metrics(objects):
    rows = []
    for obj in sorted(objects, key=lambda value: value.name):
        mesh = obj.data
        mesh.calc_loop_triangles()
        face_sizes = {}
        for polygon in mesh.polygons:
            count = len(polygon.vertices)
            face_sizes[count] = face_sizes.get(count, 0) + 1
        points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
        rows.append({
            "name": obj.name,
            "vertices": len(mesh.vertices),
            "edges": len(mesh.edges),
            "faces": len(mesh.polygons),
            "triangles": len(mesh.loop_triangles),
            "face_sizes": {str(key): value for key, value in sorted(face_sizes.items())},
            "world_bounds": [
                [min(point[axis] for point in points) for axis in range(3)],
                [max(point[axis] for point in points) for axis in range(3)],
            ],
            "material_slots": [slot.material.name if slot.material else None for slot in obj.material_slots],
            "uv_layers": [{
                "name": layer.name,
                "loops": len(layer.data),
                "bounds": [
                    min((entry.uv.x for entry in layer.data), default=0.0),
                    min((entry.uv.y for entry in layer.data), default=0.0),
                    max((entry.uv.x for entry in layer.data), default=0.0),
                    max((entry.uv.y for entry in layer.data), default=0.0),
                ],
            } for layer in mesh.uv_layers],
        })
    return rows


def pbr_map_role_specs(materials):
    specs = []
    for material in materials:
        images = {item["image"]: item for item in pbr_material_metrics(material)["image_nodes"]}
        for principled in pbr_material_metrics(material)["principled"]:
            roles_by_image = {}
            for role, names in principled["texture_bindings"].items():
                for name in names:
                    roles_by_image.setdefault(name, []).append(role)
            for name, image in images.items():
                specs.append({
                    "material": material.name,
                    "image": name,
                    "roles": sorted(roles_by_image.get(name, [])),
                    "size": image["size"],
                    "colorspace": image["colorspace"],
                    "file_format": image["file_format"],
                })
    return sorted(specs, key=lambda item: (tuple(item["roles"]), item["size"], item["colorspace"], item["image"]))


def run_100k_inspection():
    if tuple(bpy.app.version[:3]) != (4, 5, 12):
        raise RuntimeError(f"Expected pinned Blender 4.5.12; got {bpy.app.version_string}")
    if not REMESH_100K_GLB.is_file() or not TEXTURED_MANIFEST.is_file():
        raise FileNotFoundError("Expected the prepared 100K remesh and inspected 4K baseline manifest")
    expected_sha = "2026e2a3999affb67904ac3546ff6b190fbfc13b2f773a96667229b53240ac9c"
    expected_bytes = 39550980
    actual_sha = sha256(REMESH_100K_GLB)
    actual_bytes = REMESH_100K_GLB.stat().st_size
    if actual_sha != expected_sha or actual_bytes != expected_bytes:
        raise RuntimeError(
            f"100K export identity mismatch: SHA={actual_sha}, bytes={actual_bytes}"
        )

    baseline = json.loads(TEXTURED_MANIFEST.read_text(encoding="utf-8"))
    baseline_meshes = baseline["geometry_comparison"]["textured"]["objects"]
    baseline_triangles = sum(
        (int(face_size) - 2) * face_count
        for row in baseline_meshes
        for face_size, face_count in row["face_sizes"].items()
    )
    baseline_materials = baseline["materials"]
    baseline_maps = []
    for material in baseline_materials:
        image_by_name = {image["image"]: image for image in material["image_nodes"]}
        for principled in material["principled"]:
            roles = {}
            for role, names in principled["texture_bindings"].items():
                for name in names:
                    roles.setdefault(name, []).append(role)
            for name, image in image_by_name.items():
                baseline_maps.append({
                    "roles": sorted(roles.get(name, [])),
                    "size": image["size"],
                    "colorspace": image["colorspace"],
                    "file_format": image["file_format"],
                })
    baseline_maps.sort(key=lambda item: (tuple(item["roles"]), item["size"], item["colorspace"], item["file_format"]))

    for old_object in list(bpy.context.scene.objects):
        bpy.data.objects.remove(old_object, do_unlink=True)
    objects, materials, images = imported_objects(REMESH_100K_GLB)
    scene = bpy.context.scene
    scene.view_layers[0].update()
    rows = quick_mesh_metrics(objects)
    mins, maxs = object_bounds(objects)
    spans = [maxs[axis] - mins[axis] for axis in range(3)]
    center = [(mins[axis] + maxs[axis]) * 0.5 for axis in range(3)]
    up_axis = min(range(3), key=lambda axis: spans[axis])
    horizontal_axes = [axis for axis in range(3) if axis != up_axis]
    width_axis, front_depth_axis = 0, 1
    if width_axis not in horizontal_axes or front_depth_axis not in horizontal_axes:
        raise RuntimeError("Expected donor facade width on X and depth on Y")
    height = spans[up_axis]
    max_horizontal = max(spans[axis] for axis in horizontal_axes)
    ortho_width = max(max_horizontal, height * 1.36) * 1.18
    baseline_bounds = baseline_meshes[0]["world_bounds"] if baseline_meshes else None
    baseline_spans = None
    bounds_delta = None
    if baseline_bounds:
        baseline_spans = [baseline_bounds[1][axis] - baseline_bounds[0][axis] for axis in range(3)]
        bounds_delta = {
            "min_delta_m": [mins[axis] - baseline_bounds[0][axis] for axis in range(3)],
            "max_delta_m": [maxs[axis] - baseline_bounds[1][axis] for axis in range(3)],
            "span_delta_m": [spans[axis] - baseline_spans[axis] for axis in range(3)],
        }
    candidate_maps = pbr_map_role_specs(materials)
    candidate_role_identity = sorted(tuple(item["roles"]) for item in candidate_maps)
    baseline_role_identity = sorted(tuple(item["roles"]) for item in baseline_maps)
    candidate_map_identity = sorted(
        (tuple(item["roles"]), tuple(item["size"]), item["colorspace"], item["file_format"])
        for item in candidate_maps
    )
    baseline_map_identity = sorted(
        (tuple(item["roles"]), tuple(item["size"]), item["colorspace"], item["file_format"])
        for item in baseline_maps
    )
    manifest = {
        "blender": {"version": bpy.app.version_string, "build_hash": bpy.app.build_hash.decode(errors="replace") if isinstance(bpy.app.build_hash, bytes) else bpy.app.build_hash},
        "source_glb": {
            "path": str(REMESH_100K_GLB.relative_to(ROOT)),
            "sha256": actual_sha,
            "bytes": actual_bytes,
        },
        "baseline_textured_4k": {
            "path": str(TEXTURED_GLB.relative_to(ROOT)),
            "sha256": baseline["textured_glb"]["sha256"],
            "triangles": baseline_triangles,
            "bounds": baseline_bounds,
            "spans": baseline_spans,
        },
        "remesh_100k": {
            "objects": rows,
            "bounds": [mins, maxs],
            "spans": spans,
            "triangles": sum(row["triangles"] for row in rows),
            "triangle_retention_vs_4k": (
                sum(row["triangles"] for row in rows) / baseline_triangles
                if baseline_triangles else None
            ),
            "bounds_delta_vs_4k": bounds_delta,
        },
        "material_map_retention": {
            "baseline_maps": baseline_maps,
            "remesh_maps": candidate_maps,
            "pbr_role_bindings_match": candidate_role_identity == baseline_role_identity,
            "map_dimensions_colorspace_and_format_match": candidate_map_identity == baseline_map_identity,
            "imported_images": [{
                "name": image.name,
                "size": [int(image.size[0]), int(image.size[1])],
                "channels": int(image.channels),
                "depth": int(image.depth),
                "file_format": image.file_format,
                "colorspace": image.colorspace_settings.name,
                "packed": image.packed_file is not None,
                "has_data": bool(image.has_data),
            } for image in images],
            "materials": [pbr_material_metrics(material) for material in materials],
        },
        "renders": [],
    }

    REMESH_100K_RENDER_DIR.mkdir(parents=True, exist_ok=True)
    bpy.ops.file.pack_all()
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(REMESH_100K_BLEND))

    ground = bpy.data.materials.new("Neutral inspection ground (stage only)")
    ground.diffuse_color = (0.26, 0.27, 0.28, 1.0)
    ground.use_nodes = True
    ground.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (0.26, 0.27, 0.28, 1.0)
    ground.node_tree.nodes.get("Principled BSDF").inputs["Roughness"].default_value = 0.86
    floor_size = max_horizontal * 5.0
    floor_vertices = []
    for horizontal0, horizontal1 in [
        (-floor_size, -floor_size), (floor_size, -floor_size),
        (floor_size, floor_size), (-floor_size, floor_size),
    ]:
        values = [0.0, 0.0, 0.0]
        values[horizontal_axes[0]] = horizontal0
        values[horizontal_axes[1]] = horizontal1
        floor_vertices.append(tuple(values))
    floor_mesh = bpy.data.meshes.new("Inspection ground mesh (stage only)")
    floor_mesh.from_pydata(floor_vertices, [], [(0, 1, 2, 3)])
    floor_mesh.update()
    floor_obj = bpy.data.objects.new("Neutral inspection ground (stage only)", floor_mesh)
    scene.collection.objects.link(floor_obj)
    floor_obj.location[up_axis] = mins[up_axis] - 0.04
    floor_obj.data.materials.append(ground)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1050
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.18, 0.19, 0.20, 1.0)
    background.inputs["Strength"].default_value = 0.32

    def add_light(name, offset0, offset1, height_offset, energy, size):
        data = bpy.data.lights.new(name, "AREA")
        obj = bpy.data.objects.new(name, data)
        scene.collection.objects.link(obj)
        data.energy = energy
        data.shape = "DISK"
        data.size = size
        position = list(center)
        position[horizontal_axes[0]] += offset0
        position[horizontal_axes[1]] += offset1
        position[up_axis] += height_offset
        obj.location = Vector(position)
        obj.rotation_euler = (Vector(center) - obj.location).to_track_quat("-Z", "Y").to_euler()

    add_light("Neutral white key (inspection stage)", -spans[width_axis] * 0.7,
              -spans[front_depth_axis] * 0.85, height * 1.9, 720, max_horizontal * 1.05)
    add_light("Soft neutral fill (inspection stage)", spans[width_axis] * 0.9,
              -spans[front_depth_axis] * 0.2, height * 1.25, 180, max_horizontal * 1.4)
    camera_distance = max_horizontal * 2.7

    def camera_location(offset0, offset1, height_offset):
        values = list(center)
        values[horizontal_axes[0]] += offset0
        values[horizontal_axes[1]] += offset1
        values[up_axis] += height_offset
        return Vector(values)

    quarter = camera_location(camera_distance * 0.72, -camera_distance * 0.82, height * 0.22)
    detail_target = list(center)
    detail_target[width_axis] -= spans[width_axis] * 0.31
    detail_target[front_depth_axis] -= spans[front_depth_axis] * 0.34
    detail_target[up_axis] += height * 0.12
    detail_location = list(detail_target)
    detail_location[front_depth_axis] -= max_horizontal * 1.35
    detail_location[width_axis] -= spans[width_axis] * 0.15
    detail_location[up_axis] += height * 0.23
    views = [
        ("front-three-quarter-100k.png", quarter, Vector(center), ortho_width),
        ("porch-window-detail-100k.png", Vector(detail_location), Vector(detail_target), max_horizontal * 0.78),
    ]
    for name, location, target, width in views:
        path = REMESH_100K_RENDER_DIR / name
        make_camera(scene, name.removesuffix(".png"), location, target, width, path)
        manifest["renders"].append(str(path.relative_to(ROOT)))
    REMESH_100K_MANIFEST.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Wrote {REMESH_100K_BLEND}")
    print(f"Wrote {REMESH_100K_MANIFEST}")
    print(f"Rendered {len(views)} textured 100K Cycles views in {REMESH_100K_RENDER_DIR}")


if "--100k" in sys.argv:
    run_100k_inspection()
    raise SystemExit(0)
if "--textured" in sys.argv:
    run_textured_inspection()
    raise SystemExit(0)


if tuple(bpy.app.version[:3]) != (4, 5, 12):
    raise RuntimeError(f"Expected pinned Blender 4.5.12; got {bpy.app.version_string}")
if not SOURCE_GLB.is_file() or not INPUT_IMAGE.is_file():
    raise FileNotFoundError("Expected Meshy source GLB and owner-provided input image")

RENDER_DIR.mkdir(parents=True, exist_ok=True)
for old_object in list(bpy.context.scene.objects):
    bpy.data.objects.remove(old_object, do_unlink=True)
for old_material in list(bpy.data.materials):
    if old_material.users == 0:
        bpy.data.materials.remove(old_material)
materials_before_import = {material.as_pointer() for material in bpy.data.materials}
images_before_import = {image.as_pointer() for image in bpy.data.images}
bpy.ops.import_scene.gltf(filepath=str(SOURCE_GLB))
scene = bpy.context.scene
scene.view_layers[0].update()
source_objects = [obj for obj in scene.objects if obj.type == "MESH"]
imported_materials = [material for material in bpy.data.materials if material.as_pointer() not in materials_before_import]
imported_images = [image for image in bpy.data.images if image.as_pointer() not in images_before_import]
if not source_objects:
    raise RuntimeError("GLB import produced no mesh objects")

source_points = [
    obj.matrix_world @ Vector(corner)
    for obj in source_objects
    for corner in obj.bound_box
]
mins = [min(point[axis] for point in source_points) for axis in range(3)]
maxs = [max(point[axis] for point in source_points) for axis in range(3)]
spans = [maxs[axis] - mins[axis] for axis in range(3)]
center = [(mins[axis] + maxs[axis]) * 0.5 for axis in range(3)]
up_axis = min(range(3), key=lambda axis: spans[axis])
horizontal_axes = [axis for axis in range(3) if axis != up_axis]
# Blender import views identify the three-window porch facade along -Y; the
# two-window side is along X. Facade direction must not be inferred from bbox size.
front_depth_axis = 1
width_axis = 0
if front_depth_axis not in horizontal_axes or width_axis not in horizontal_axes:
    raise RuntimeError("Expected Blender GLB import with Y-depth and X-width facade axes")
max_horizontal = max(spans[horizontal_axes[0]], spans[horizontal_axes[1]])
height = spans[up_axis]
ortho_width = max(max_horizontal, height * 1.36) * 1.18

build_hash = bpy.app.build_hash
if isinstance(build_hash, bytes):
    build_hash = build_hash.decode(errors="replace")
report_lines = [
    "Private Meshy 7.1 Standard donor — immutable original import inspection",
    f"Blender version: {bpy.app.version_string}; build hash: {build_hash}",
    f"Source GLB: {SOURCE_GLB.relative_to(ROOT)}",
    f"Source GLB bytes: {SOURCE_GLB.stat().st_size}",
    f"Source GLB SHA-256: {sha256(SOURCE_GLB)}",
    f"Owner-provided image (read-only): {INPUT_IMAGE.relative_to(ROOT)}",
    f"Input image SHA-256: {sha256(INPUT_IMAGE)}",
    "Meshy credits: 25 prior + 20 current = 45 spent; 2,955 remaining (owner-provided accounting).",
    f"Imported mesh objects: {len(source_objects)}",
    f"Imported materials: {len(imported_materials)}; imported images: {len(imported_images)}",
    f"Imported world bounds: ({mins[0]:.4f},{mins[1]:.4f},{mins[2]:.4f}).."
    f"({maxs[0]:.4f},{maxs[1]:.4f},{maxs[2]:.4f})",
    f"Axis spans: X={spans[0]:.4f}, Y={spans[1]:.4f}, Z={spans[2]:.4f}; "
    f"inferred up axis={'XYZ'[up_axis]}, render-inspected front normal axis={'XYZ'[front_depth_axis]} "
    f"(negative side shows porch, door, 3 windows), facade width axis={'XYZ'[width_axis]}, "
    f"side depth axis={'XYZ'[front_depth_axis]}.",
    "Per-object topology and UVs:",
]
for obj in source_objects:
    report_lines.extend(mesh_metrics(obj))

report_lines.append("Imported material nodes:")
for material in imported_materials:
    image_nodes = []
    base_color = "n/a"
    roughness = "n/a"
    metallic = "n/a"
    if material.use_nodes and material.node_tree:
        image_nodes = [
            node.image.name for node in material.node_tree.nodes
            if node.type == "TEX_IMAGE" and node.image
        ]
        principled_node = next(
            (node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED"), None
        )
        if principled_node:
            base_color = tuple(round(value, 4) for value in principled_node.inputs["Base Color"].default_value)
            roughness = round(principled_node.inputs["Roughness"].default_value, 4)
            metallic = round(principled_node.inputs["Metallic"].default_value, 4)
    report_lines.append(
        f"  {material.name}: nodes={'yes' if material.use_nodes else 'no'}, "
        f"base-color={base_color}, roughness={roughness}, metallic={metallic}, "
        f"images={', '.join(image_nodes) if image_nodes else '<none>'}"
    )
report_lines.append("Imported image datablocks:")
for image in imported_images:
    report_lines.append(
        f"  {image.name}: source={image.source}, packed={'yes' if image.packed_file else 'no'}, "
        f"size={image.size[0]}x{image.size[1]}, users={image.users}"
    )

front_width = spans[width_axis]
side_depth = spans[front_depth_axis]
report_lines.extend([
    "Visual assessment from neutral-gray Cycles views (not runtime collision acceptance):",
    "  Negative-Y gable facade has one visibly closed door leaf, three inset front windows, and a left-side porch with a lower shed roof, posts, railing, and steps.",
    "  Positive-X side has two inset windows; the opposite gable is mostly blank with two low shelf-like protrusions. The shell uses horizontal log courses, rounded interlocking corner ends, scalloped eave trim, a ribbed roof, and a chimney.",
    "  Door opening is visibly blocked by the door slab; window interiors show opaque inset surfaces rather than a clear view through to a hollow room. The single mesh is closed (0 boundary edges) and split into 3 connected components.",
    f"  Render-inspected front width={front_width:.4f} and side depth={side_depth:.4f}; ratio={front_width / side_depth:.4f}. HERO_HOUSE_CONTRACT is 8.4 x 7.4, so separate axis mappings need front scale={8.4 / front_width:.4f} and side scale={7.4 / side_depth:.4f}; this changes the plan proportion and needs a deliberate shell/opening rebuild.",
    "  One mesh object and no UV layers prevent clean material/part reuse; this is a high-poly visual donor, not a drop-in walkable shell.",
])

# This saved source snapshot contains the imported asset only. Render materials,
# floor, camera and lights are added later in memory and never saved over it.
bpy.ops.file.pack_all()
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(IMPORT_BLEND))

neutral = bpy.data.materials.new("Inspection Neutral Gray (render override)")
neutral.diffuse_color = (0.24, 0.25, 0.26, 1.0)
neutral.use_nodes = True
principled = neutral.node_tree.nodes.get("Principled BSDF")
principled.inputs["Base Color"].default_value = (0.24, 0.25, 0.26, 1.0)
principled.inputs["Roughness"].default_value = 0.78
scene.view_layers[0].material_override = neutral

scene.render.engine = "CYCLES"
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.render.resolution_x = 1200
scene.render.resolution_y = 900
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.film_transparent = False
scene.view_settings.view_transform = "AgX"
scene.world.use_nodes = True
background = scene.world.node_tree.nodes.get("Background")
background.inputs["Color"].default_value = (0.16, 0.17, 0.18, 1.0)
background.inputs["Strength"].default_value = 0.3

floor_size = max_horizontal * 5.0
floor_vertices = []
for horizontal0, horizontal1 in [
    (-floor_size, -floor_size), (floor_size, -floor_size),
    (floor_size, floor_size), (-floor_size, floor_size)
]:
    values = [0.0, 0.0, 0.0]
    values[horizontal_axes[0]] = horizontal0
    values[horizontal_axes[1]] = horizontal1
    floor_vertices.append(tuple(values))
floor_mesh = bpy.data.meshes.new("Inspection Ground Mesh")
floor_mesh.from_pydata(floor_vertices, [], [(0, 1, 2, 3)])
floor_mesh.update()
floor_obj = bpy.data.objects.new("Inspection Ground (not part of source)", floor_mesh)
scene.collection.objects.link(floor_obj)
floor_obj.location[up_axis] = mins[up_axis] - 0.04
floor_obj.data.materials.append(neutral)

light_data = bpy.data.lights.new("Inspection Key", "AREA")
light = bpy.data.objects.new("Inspection Key", light_data)
scene.collection.objects.link(light)
light_data.energy = 480
light_data.shape = "DISK"
light_data.size = max_horizontal * 1.2
light_location = list(center)
light_location[horizontal_axes[0]] -= spans[horizontal_axes[0]] * 0.8
light_location[horizontal_axes[1]] -= spans[horizontal_axes[1]] * 1.0
light_location[up_axis] += height * 1.8
light.location = vec(light_location)
light.rotation_euler = (vec(center) - light.location).to_track_quat("-Z", "Y").to_euler()

camera_distance = max_horizontal * 2.7

def camera_location(offset0, offset1, height_offset):
    values = list(center)
    values[horizontal_axes[0]] += offset0
    values[horizontal_axes[1]] += offset1
    values[up_axis] += height_offset
    return vec(values)


front_negative = camera_location(0.0, -camera_distance, height * 0.18)
front_positive = camera_location(0.0, camera_distance, height * 0.18)
right_side = camera_location(camera_distance, 0.0, height * 0.18)
front_three_quarter = camera_location(camera_distance * 0.72, -camera_distance * 0.82, height * 0.22)
views = [
    ("front-facade-three-windows.png", front_negative, vec(center), ortho_width),
    ("front-three-quarter.png", front_three_quarter, vec(center), ortho_width),
    ("right-side.png", right_side, vec(center), ortho_width),
    ("rear-gable.png", front_positive, vec(center), ortho_width),
]

detail_target = list(center)
detail_target[width_axis] -= spans[width_axis] * 0.31
detail_target[front_depth_axis] -= spans[front_depth_axis] * 0.34
detail_target[up_axis] += height * 0.12
detail_location = list(detail_target)
detail_location[front_depth_axis] -= max_horizontal * 1.35
detail_location[width_axis] -= spans[width_axis] * 0.15
detail_location[up_axis] += height * 0.23
views.append((
    "porch-window-detail.png",
    vec(detail_location),
    vec(detail_target),
    max_horizontal * 0.78,
))

for view_name, location, target, width in views:
    filepath = RENDER_DIR / view_name
    make_camera(scene, view_name.removesuffix(".png"), location, target, width, filepath)
    report_lines.append(f"Rendered neutral Cycles view: {filepath.relative_to(ROOT)}")

REPORT.write_text("\n".join(report_lines) + "\n", encoding="utf-8")
print(f"Wrote {IMPORT_BLEND}")
print(f"Wrote {REPORT}")
print(f"Rendered {len(views)} neutral Cycles views in {RENDER_DIR}")

