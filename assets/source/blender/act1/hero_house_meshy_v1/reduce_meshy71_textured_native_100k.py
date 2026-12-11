import hashlib
import json
from array import array
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector


ROOT = Path("/Users/unterlantas/Documents/GitHub/URMAN")
ASSET_DIR = ROOT / "assets/source/blender/act1/hero_house_meshy_v1"
SOURCE_GLB = ASSET_DIR / "meshy71-textured-4k.glb"
OUTPUT_GLB = ASSET_DIR / "blender-reduced-100k.glb"
OUTPUT_BLEND = ASSET_DIR / "blender-reduced-100k-blender-4.5.12.blend"
MANIFEST = ASSET_DIR / "blender-reduced-100k-inspection.json"
RENDER_DIR = ASSET_DIR / "renders-blender-reduced-100k"
MESHY_100K_MANIFEST = ASSET_DIR / "meshy71-textured-100k-inspection.json"
TARGET_TRIANGLES = 100_000
WELD_DISTANCE = 0.000001


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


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


def clear_scene():
    for obj in list(bpy.context.scene.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for datablocks in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.cameras, bpy.data.lights):
        for datablock in list(datablocks):
            if datablock.users == 0:
                datablocks.remove(datablock)


def uv_metrics(mesh):
    output = []
    for layer in mesh.uv_layers:
        values = array("f", [0.0]) * (len(layer.data) * 2)
        layer.data.foreach_get("uv", values)
        u_min = min((values[index] for index in range(0, len(values), 2)), default=0.0)
        v_min = min((values[index] for index in range(1, len(values), 2)), default=0.0)
        u_max = max((values[index] for index in range(0, len(values), 2)), default=0.0)
        v_max = max((values[index] for index in range(1, len(values), 2)), default=0.0)
        output.append({
            "name": layer.name,
            "loops": len(layer.data),
            "bounds": [u_min, v_min, u_max, v_max],
            "loop_sha256": hashlib.sha256(values.tobytes()).hexdigest(),
        })
    return output


def mesh_metrics(objects):
    rows = []
    for obj in sorted(objects, key=lambda value: value.name):
        mesh = obj.data
        mesh.calc_loop_triangles()
        points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
        face_sizes = {}
        for polygon in mesh.polygons:
            count = len(polygon.vertices)
            face_sizes[count] = face_sizes.get(count, 0) + 1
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
            "uv_layers": uv_metrics(mesh),
        })
    return rows


def topology_metrics(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.verts.index_update()
    vertex_count = len(bm.verts)
    parent = list(range(vertex_count))
    rank = bytearray(vertex_count)

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    for edge in bm.edges:
        left = find(edge.verts[0].index)
        right = find(edge.verts[1].index)
        if left == right:
            continue
        if rank[left] < rank[right]:
            left, right = right, left
        parent[right] = left
        if rank[left] == rank[right]:
            rank[left] += 1

    components = len({find(index) for index in range(vertex_count)})
    boundary_edges = sum(len(edge.link_faces) == 1 for edge in bm.edges)
    wire_edges = sum(len(edge.link_faces) == 0 for edge in bm.edges)
    overused_edges = sum(len(edge.link_faces) > 2 for edge in bm.edges)
    nonmanifold_vertices = sum(not vertex.is_manifold for vertex in bm.verts)
    triangle_count = sum(max(0, len(face.verts) - 2) for face in bm.faces)
    output = {
        "vertices": vertex_count,
        "edges": len(bm.edges),
        "faces": len(bm.faces),
        "triangles": triangle_count,
        "connected_components": components,
        "boundary_edges": boundary_edges,
        "wire_edges": wire_edges,
        "edges_used_by_more_than_two_faces": overused_edges,
        "nonmanifold_vertices": nonmanifold_vertices,
    }
    bm.free()
    return output


def weld_coincident_vertices(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    before = len(bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=WELD_DISTANCE)
    bm.normal_update()
    bm.to_mesh(mesh)
    mesh.update()
    after = len(mesh.vertices)
    bm.free()
    return {"before_vertices": before, "after_vertices": after, "merged_vertex_references": before - after}


def material_metrics(materials):
    result = []
    for material in materials:
        report = {
            "name": material.name,
            "use_nodes": material.use_nodes,
            "image_nodes": [],
            "principled": [],
            "links": [],
        }
        if material.use_nodes and material.node_tree:
            for node in material.node_tree.nodes:
                if node.type == "TEX_IMAGE" and node.image:
                    image = node.image
                    report["image_nodes"].append({
                        "node": node.name,
                        "image": image.name,
                        "size": [int(image.size[0]), int(image.size[1])],
                        "channels": int(image.channels),
                        "depth": int(image.depth),
                        "file_format": image.file_format,
                        "colorspace": image.colorspace_settings.name,
                        "packed": image.packed_file is not None,
                        "has_data": bool(image.has_data),
                    })
                if node.type == "BSDF_PRINCIPLED":
                    row = {"node": node.name, "texture_bindings": {}}
                    for socket_name in ("Base Color", "Metallic", "Roughness", "Normal", "Alpha"):
                        socket = node.inputs.get(socket_name)
                        if socket is not None and socket.is_linked:
                            row["texture_bindings"][socket_name] = sorted(upstream_image_names(socket))
                    report["principled"].append(row)
            report["links"] = [{
                "from_node": link.from_node.name,
                "from_socket": link.from_socket.name,
                "to_node": link.to_node.name,
                "to_socket": link.to_socket.name,
            } for link in material.node_tree.links]
        result.append(report)
    return result


def image_metrics(images):
    return [{
        "name": image.name,
        "size": [int(image.size[0]), int(image.size[1])],
        "channels": int(image.channels),
        "depth": int(image.depth),
        "file_format": image.file_format,
        "colorspace": image.colorspace_settings.name,
        "packed": image.packed_file is not None,
        "has_data": bool(image.has_data),
    } for image in images]


def upstream_image_names(socket, visited=None):
    if visited is None:
        visited = set()
    names = set()
    for link in socket.links:
        node = link.from_node
        pointer = node.as_pointer()
        if pointer in visited:
            continue
        visited.add(pointer)
        if node.type == "TEX_IMAGE" and node.image:
            names.add(node.image.name)
        else:
            for input_socket in node.inputs:
                if input_socket.is_linked:
                    names.update(upstream_image_names(input_socket, visited))
    return names


def world_bounds(objects):
    points = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
    return (
        [min(point[axis] for point in points) for axis in range(3)],
        [max(point[axis] for point in points) for axis in range(3)],
    )


def render_pair(scene, objects, output_dir):
    mins, maxs = world_bounds(objects)
    spans = [maxs[axis] - mins[axis] for axis in range(3)]
    center = [(mins[axis] + maxs[axis]) * 0.5 for axis in range(3)]
    up_axis = min(range(3), key=lambda axis: spans[axis])
    horizontal_axes = [axis for axis in range(3) if axis != up_axis]
    width_axis, front_depth_axis = 0, 1
    height = spans[up_axis]
    max_horizontal = max(spans[axis] for axis in horizontal_axes)
    ortho_width = max(max_horizontal, height * 1.36) * 1.18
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

    ground = bpy.data.materials.new("Neutral inspection ground (stage only)")
    ground.diffuse_color = (0.26, 0.27, 0.28, 1.0)
    ground.use_nodes = True
    ground_bsdf = ground.node_tree.nodes.get("Principled BSDF")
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
    floor_obj.data.materials.append(ground)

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
        ("front-three-quarter-blender-reduced-100k.png", quarter, Vector(center), ortho_width),
        ("porch-window-detail-blender-reduced-100k.png", Vector(detail_location), Vector(detail_target), max_horizontal * 0.78),
    ]
    for name, location, target, width in views:
        camera_data = bpy.data.cameras.new(name)
        camera = bpy.data.objects.new(name, camera_data)
        scene.collection.objects.link(camera)
        camera.location = location
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera_data.type = "ORTHO"
        camera_data.ortho_scale = width
        scene.camera = camera
        scene.render.filepath = str(output_dir / name)
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(camera, do_unlink=True)
        bpy.data.cameras.remove(camera_data)
    return [str((output_dir / name).relative_to(ROOT)) for name, *_ in views]


def main():
    if tuple(bpy.app.version[:3]) != (4, 5, 12):
        raise RuntimeError(f"Expected pinned Blender 4.5.12; got {bpy.app.version_string}")
    if not SOURCE_GLB.is_file() or not MESHY_100K_MANIFEST.is_file():
        raise FileNotFoundError("Expected inspected 4K PBR source and Meshy 100K comparison receipt")
    if OUTPUT_GLB.exists() or OUTPUT_BLEND.exists() or MANIFEST.exists():
        raise FileExistsError("Refusing to overwrite an existing Blender-native reduction artifact")

    source_sha = sha256(SOURCE_GLB)
    meshy_100k = json.loads(MESHY_100K_MANIFEST.read_text(encoding="utf-8"))
    bpy.context.preferences.filepaths.save_version = 0
    clear_scene()
    source_objects, source_materials, source_images = imported_objects(SOURCE_GLB)
    raw_source_rows = mesh_metrics(source_objects)
    raw_source_topology = [topology_metrics(obj.data) for obj in source_objects]
    raw_source_materials = material_metrics(source_materials)
    raw_source_images = image_metrics(source_images)
    if len(source_objects) != 1:
        raise RuntimeError(f"Expected one high-detail donor mesh, got {len(source_objects)}")
    subject = source_objects[0]
    source_uv = uv_metrics(subject.data)

    weld = weld_coincident_vertices(subject.data)
    welded_rows = mesh_metrics(source_objects)
    welded_uv = uv_metrics(subject.data)
    welded_topology = topology_metrics(subject.data)
    high_source_triangles = sum(row["triangles"] for row in welded_rows)
    if welded_topology["connected_components"] != 3 or welded_topology["boundary_edges"]:
        raise RuntimeError(
            "Coincident-vertex weld did not restore the known closed three-component donor: "
            f"{welded_topology}"
        )
    if len(welded_uv) != len(source_uv) or any(
        before["name"] != after["name"] or before["loops"] != after["loops"]
        for before, after in zip(source_uv, welded_uv)
    ):
        raise RuntimeError("Welding changed UV-layer identity or loop count")

    bpy.ops.object.select_all(action="DESELECT")
    subject.select_set(True)
    bpy.context.view_layer.objects.active = subject
    modifier = subject.modifiers.new("Native quadric edge collapse (~100K)", "DECIMATE")
    modifier.decimate_type = "COLLAPSE"
    modifier.ratio = min(1.0, TARGET_TRIANGLES / high_source_triangles)
    modifier.use_collapse_triangulate = True
    requested_ratio = modifier.ratio
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    subject.data.update()
    reduced_rows = mesh_metrics(source_objects)
    reduced_topology = topology_metrics(subject.data)
    reduced_uv = uv_metrics(subject.data)
    reduced_triangles = sum(row["triangles"] for row in reduced_rows)
    if not (90_000 <= reduced_triangles <= 110_000):
        raise RuntimeError(f"Blender collapse landed outside the 90K–110K stop band: {reduced_triangles}")
    if reduced_topology["connected_components"] != 3 or reduced_topology["boundary_edges"]:
        raise RuntimeError(f"Blender collapse introduced a hole or changed components: {reduced_topology}")
    if reduced_topology["wire_edges"] or reduced_topology["edges_used_by_more_than_two_faces"]:
        raise RuntimeError(f"Blender collapse produced non-manifold edges: {reduced_topology}")
    if len(reduced_uv) != len(welded_uv) or any(
        before["name"] != after["name"] or after["loops"] != reduced_triangles * 3
        for before, after in zip(welded_uv, reduced_uv)
    ):
        raise RuntimeError("Reduction lost its UV layer or triangle-loop mapping")

    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(OUTPUT_BLEND))
    bpy.ops.export_scene.gltf(
        filepath=str(OUTPUT_GLB),
        export_format="GLB",
        export_apply=True,
        export_texcoords=True,
        export_normals=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
    )
    exported_sha = sha256(OUTPUT_GLB)
    exported_bytes = OUTPUT_GLB.stat().st_size

    clear_scene()
    final_objects, final_materials, final_images = imported_objects(OUTPUT_GLB)
    final_rows = mesh_metrics(final_objects)
    RENDER_DIR.mkdir(parents=True, exist_ok=True)
    render_paths = render_pair(bpy.context.scene, final_objects, RENDER_DIR)
    final_topology = []
    for obj in final_objects:
        weld_stats = weld_coincident_vertices(obj.data)
        final_topology.append({
            "export_reimport_weld": weld_stats,
            **topology_metrics(obj.data),
        })
    final_uv = [uv_metrics(obj.data) for obj in final_objects]
    final_material_reports = material_metrics(final_materials)
    final_images_report = image_metrics(final_images)
    final_triangles = sum(row["triangles"] for row in final_rows)
    if final_triangles != reduced_triangles:
        raise RuntimeError(f"GLB export/reimport changed triangle count: {reduced_triangles} -> {final_triangles}")
    if not final_material_reports or not final_images_report:
        raise RuntimeError("GLB export/reimport lost its PBR material or embedded images")
    if any(item["boundary_edges"] for item in final_topology):
        raise RuntimeError(f"Exported GLB has boundary edges after seam-weld inspection: {final_topology}")
    if any(item["connected_components"] != 3 for item in final_topology):
        raise RuntimeError(f"Exported GLB no longer has three geometry components: {final_topology}")

    ROOT_BUILD = bpy.app.build_hash.decode(errors="replace") if isinstance(bpy.app.build_hash, bytes) else bpy.app.build_hash
    manifest = {
        "blender": {"version": bpy.app.version_string, "build_hash": ROOT_BUILD},
        "method": {
            "source": str(SOURCE_GLB.relative_to(ROOT)),
            "source_sha256": source_sha,
            "target_triangles": TARGET_TRIANGLES,
            "collapse_ratio_after_uv_seam_weld": requested_ratio,
            "weld_distance_m": WELD_DISTANCE,
            "welded_uv_loops_preserved": True,
            "notes": "Blender native Decimate modifier in COLLAPSE mode; no remesh or geometry rebuild.",
        },
        "source_high_pbr": {
            "objects": raw_source_rows,
            "topology_before_weld": raw_source_topology,
            "uv_before_weld": source_uv,
            "materials": raw_source_materials,
            "images": raw_source_images,
        },
        "after_uv_seam_weld": {
            "weld": weld,
            "objects": welded_rows,
            "topology": welded_topology,
            "uv": welded_uv,
        },
        "after_collapse_before_export": {
            "objects": reduced_rows,
            "topology": reduced_topology,
            "uv": reduced_uv,
        },
        "export": {
            "path": str(OUTPUT_GLB.relative_to(ROOT)),
            "sha256": exported_sha,
            "bytes": exported_bytes,
            "reimport_objects": final_rows,
            "reimport_topology_after_uv_seam_weld": final_topology,
            "reimport_uv": final_uv,
            "reimport_materials": final_material_reports,
            "reimport_images": final_images_report,
        },
        "comparison": {
            "meshy_100k_triangles": meshy_100k["remesh_100k"]["triangles"],
            "meshy_100k_bounds": meshy_100k["remesh_100k"]["bounds"],
            "high_donor_triangles": high_source_triangles,
            "native_reduction_triangles": final_triangles,
            "triangle_retention_of_high": final_triangles / high_source_triangles,
        },
        "renders": render_paths,
    }
    MANIFEST.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Wrote {OUTPUT_GLB} ({final_triangles} triangles, SHA-256 {exported_sha})")
    print(f"Wrote {OUTPUT_BLEND}")
    print(f"Wrote {MANIFEST}")
    print(f"Rendered {len(render_paths)} neutral material Cycles views in {RENDER_DIR}")


if tuple(bpy.app.version[:3]) != (4, 5, 12):
    raise RuntimeError(f"Expected pinned Blender 4.5.12; got {bpy.app.version_string}")
main()
