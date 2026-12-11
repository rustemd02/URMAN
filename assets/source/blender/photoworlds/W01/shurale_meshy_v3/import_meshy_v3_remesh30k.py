"""Import the pinned Meshy remesh unchanged and render matched neutral views."""

from collections import defaultdict
from datetime import datetime, timezone
from hashlib import sha256
import json
import math
from pathlib import Path
import struct

import bpy
from mathutils import Vector
from mathutils.kdtree import KDTree


ROOT = Path(__file__).resolve().parent
SOURCE = ROOT / "meshy71-remesh30k.glb"
EXPECTED_SOURCE_SHA256 = "1b9ecf1005a4f835572f86b3737b4cd83136b6d7140044a45c29f055ce84e64e"
BLEND_OUT = ROOT / "shurale_meshy_v3_remesh30k_source.blend"
VIEWS = ROOT / "views" / "remesh30k"
VIEWS.mkdir(parents=True, exist_ok=True)
MANIFEST_OUT = ROOT / "remesh30k-manifest.json"

MATCHED_VIEWS = {
    "front-three-quarter-neutral.png": {
        "direction": (0.423573, -0.887486, 0.181531),
        "target": (-0.00041737, -0.00389291, 0.0003463),
        "ortho_scale": 2.093096,
        "resolution": (1100, 1500),
    },
    "face-neutral.png": {
        "direction": (0.0, -1.0, 0.0),
        "target": (-0.00041737, -0.00389291, 0.70438778),
        "ortho_scale": 0.761126,
        "resolution": (1200, 1000),
    },
    "hands-neutral.png": {
        "direction": (0.0, -1.0, 0.0),
        "target": (-0.00041737, -0.00389291, -0.15187889),
        "ortho_scale": 1.046548,
        "resolution": (1200, 1200),
    },
}


def file_sha256(path):
    digest = sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read_glb_json(path):
    with path.open("rb") as stream:
        header = stream.read(12)
        if len(header) != 12:
            raise RuntimeError("GLB header is truncated")
        magic, version, total_length = struct.unpack("<4sII", header)
        if magic != b"glTF" or version != 2:
            raise RuntimeError(f"Unsupported GLB header: magic={magic!r}, version={version}")
        if total_length != path.stat().st_size:
            raise RuntimeError("GLB header length differs from the pinned file size")
        while True:
            chunk_header = stream.read(8)
            if not chunk_header:
                break
            chunk_length, chunk_type = struct.unpack("<II", chunk_header)
            chunk = stream.read(chunk_length)
            if len(chunk) != chunk_length:
                raise RuntimeError("GLB chunk is truncated")
            if chunk_type == 0x4E4F534A:
                return json.loads(chunk.decode("utf-8").rstrip(" \t\r\n\x00"))
    raise RuntimeError("GLB has no JSON chunk")


def finite_vec(values):
    return all(math.isfinite(float(value)) for value in values)


def json_safe(value):
    if isinstance(value, (str, int, bool)) or value is None:
        return value
    if isinstance(value, float):
        return value if math.isfinite(value) else None
    if isinstance(value, Vector):
        return [json_safe(v) for v in value]
    if isinstance(value, (list, tuple)):
        return [json_safe(v) for v in value]
    if isinstance(value, dict):
        return {str(k): json_safe(v) for k, v in value.items()}
    return str(value)


def vec3_json(value):
    return [round(float(component), 8) for component in value]


def world_bounds(mesh_objects):
    points = [obj.matrix_world @ Vector(corner) for obj in mesh_objects for corner in obj.bound_box]
    if not points:
        raise RuntimeError("Imported GLB has no mesh bounds")
    minimum = Vector((min(point[i] for point in points) for i in range(3)))
    maximum = Vector((max(point[i] for point in points) for i in range(3)))
    return minimum, maximum, (minimum + maximum) * 0.5


def component_record(mesh):
    parent = list(range(len(mesh.vertices)))
    rank = [0] * len(mesh.vertices)

    def find(item):
        while parent[item] != item:
            parent[item] = parent[parent[item]]
            item = parent[item]
        return item

    def union(left, right):
        a = find(left)
        b = find(right)
        if a == b:
            return
        if rank[a] < rank[b]:
            a, b = b, a
        parent[b] = a
        if rank[a] == rank[b]:
            rank[a] += 1

    for edge in mesh.edges:
        union(int(edge.vertices[0]), int(edge.vertices[1]))

    vertices_per_component = defaultdict(int)
    for vertex in mesh.vertices:
        vertices_per_component[find(vertex.index)] += 1
    triangles_per_component = defaultdict(int)
    faces_per_component = defaultdict(int)
    for polygon in mesh.polygons:
        if polygon.vertices:
            root = find(int(polygon.vertices[0]))
            triangles_per_component[root] += max(0, len(polygon.vertices) - 2)
            faces_per_component[root] += 1
    components = [
        {
            "vertices": vertex_count,
            "faces": faces_per_component[root],
            "triangles": triangles_per_component[root],
        }
        for root, vertex_count in vertices_per_component.items()
    ]
    components.sort(key=lambda item: (item["triangles"], item["vertices"]), reverse=True)
    return {
        "count": len(components),
        "largest": components[:12],
        "isolated_vertices": sum(1 for item in components if item["vertices"] == 1 and item["faces"] == 0),
    }


def edge_boundary_record(mesh):
    edge_by_key = {tuple(sorted(int(v) for v in edge.vertices)): edge.index for edge in mesh.edges}
    face_use = [0] * len(mesh.edges)
    for polygon in mesh.polygons:
        vertices = [int(v) for v in polygon.vertices]
        for index, vertex in enumerate(vertices):
            following = vertices[(index + 1) % len(vertices)]
            edge_index = edge_by_key.get(tuple(sorted((vertex, following))))
            if edge_index is not None:
                face_use[edge_index] += 1
    return {
        "boundary_edges_one_face": sum(1 for count in face_use if count == 1),
        "wire_edges_zero_faces": sum(1 for count in face_use if count == 0),
        "nonmanifold_edges_not_two_faces": sum(1 for count in face_use if count != 2),
    }


def uv_records(mesh):
    records = []
    for layer in mesh.uv_layers:
        values = [tuple(item.uv) for item in layer.data]
        all_finite = all(finite_vec(value) for value in values)
        finite_values = [value for value in values if finite_vec(value)]
        records.append({
            "name": layer.name,
            "loop_value_count": len(values),
            "finite": all_finite,
            "minimum": [min(v[axis] for v in finite_values) for axis in range(2)] if finite_values else None,
            "maximum": [max(v[axis] for v in finite_values) for axis in range(2)] if finite_values else None,
        })
    return records


def material_record(material):
    record = {
        "name": material.name,
        "use_nodes": bool(material.use_nodes),
        "diffuse_color": [round(float(value), 6) for value in material.diffuse_color],
        "images": [],
    }
    if material.use_nodes and material.node_tree:
        for node in material.node_tree.nodes:
            if node.type == "BSDF_PRINCIPLED":
                record["principled"] = json_safe({
                    "base_color": list(node.inputs["Base Color"].default_value),
                    "metallic": float(node.inputs["Metallic"].default_value),
                    "roughness": float(node.inputs["Roughness"].default_value),
                })
            elif node.type == "TEX_IMAGE" and node.image:
                image = node.image
                record["images"].append({
                    "name": image.name,
                    "filepath": image.filepath,
                    "packed": bool(image.packed_file),
                    "size": list(image.size),
                    "channels": int(image.channels),
                    "source": image.source,
                })
    return json_safe(record)


def reflected_vertex_asymmetry(mesh_objects, axis_x):
    points = [obj.matrix_world @ vertex.co for obj in mesh_objects for vertex in obj.data.vertices]
    tree = KDTree(len(points))
    for index, point in enumerate(points):
        tree.insert(point, index)
    tree.balance()
    distances = []
    for point in points:
        _, _, distance = tree.find(Vector((2.0 * axis_x - point.x, point.y, point.z)))
        if math.isfinite(distance):
            distances.append(float(distance))
    ordered = sorted(distances)
    percentile = lambda fraction: ordered[min(len(ordered) - 1, int(round((len(ordered) - 1) * fraction)))]
    return {
        "method": "world-space vertex reflection across actor bounds center X followed by nearest source vertex; tessellation-sensitive proxy, not a surface-distance proof",
        "axis_x": round(float(axis_x), 8),
        "sample_count": len(ordered),
        "mean_distance": round(sum(ordered) / len(ordered), 8),
        "median_distance": round(percentile(0.50), 8),
        "p95_distance": round(percentile(0.95), 8),
        "max_distance": round(ordered[-1], 8),
        "within_5mm_fraction": round(sum(1 for distance in ordered if distance <= 0.005) / len(ordered), 6),
        "within_10mm_fraction": round(sum(1 for distance in ordered if distance <= 0.010) / len(ordered), 6),
    }


def imported_mesh_records(mesh_objects):
    records = []
    for obj in mesh_objects:
        mesh = obj.data
        mesh.calc_loop_triangles()
        loop_normals = [loop.normal[:] for loop in mesh.loops]
        finite_normals = [normal for normal in loop_normals if finite_vec(normal)]
        lengths = [math.sqrt(sum(float(component) ** 2 for component in normal)) for normal in finite_normals]
        attrs = [
            {"name": attr.name, "domain": attr.domain, "data_type": attr.data_type, "length": len(attr.data)}
            for attr in mesh.color_attributes
        ]
        records.append({
            "object": obj.name,
            "mesh": mesh.name,
            "vertices": len(mesh.vertices),
            "edges": len(mesh.edges),
            "faces": len(mesh.polygons),
            "triangles": len(mesh.loop_triangles),
            "components": component_record(mesh),
            "edge_boundaries": edge_boundary_record(mesh),
            "local_bounds_min": vec3_json(Vector(min(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3))) if mesh.vertices else None,
            "local_bounds_max": vec3_json(Vector(max(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3))) if mesh.vertices else None,
            "world_dimensions": vec3_json(obj.dimensions),
            "world_matrix": [[round(float(obj.matrix_world[row][column]), 8) for column in range(4)] for row in range(4)],
            "materials": [slot.material.name if slot.material else None for slot in obj.material_slots],
            "uv_layers": uv_records(mesh),
            "color_attributes": attrs,
            "shape_keys": [key.name for key in mesh.shape_keys.key_blocks] if mesh.shape_keys else [],
            "modifiers": [modifier.type for modifier in obj.modifiers],
            "normals": {
                "imported_loop_normal_count": len(loop_normals),
                "finite": len(finite_normals) == len(loop_normals),
                "length_min": round(min(lengths), 8) if lengths else None,
                "length_max": round(max(lengths), 8) if lengths else None,
                "smooth_polygon_count": sum(1 for polygon in mesh.polygons if polygon.use_smooth),
                "flat_polygon_count": sum(1 for polygon in mesh.polygons if not polygon.use_smooth),
            },
        })
    return records


def gltf_primitive_records(gltf):
    accessors = gltf.get("accessors", [])
    records = []
    for mesh_index, mesh in enumerate(gltf.get("meshes", [])):
        for primitive_index, primitive in enumerate(mesh.get("primitives", [])):
            attributes = {}
            for name, accessor_index in primitive.get("attributes", {}).items():
                accessor = accessors[accessor_index]
                attributes[name] = {
                    "accessor": accessor_index,
                    "count": accessor.get("count"),
                    "type": accessor.get("type"),
                    "componentType": accessor.get("componentType"),
                    "min": accessor.get("min"),
                    "max": accessor.get("max"),
                }
            records.append({
                "mesh_index": mesh_index,
                "mesh_name": mesh.get("name"),
                "primitive_index": primitive_index,
                "mode": primitive.get("mode", 4),
                "material_index": primitive.get("material"),
                "attributes": attributes,
                "index_count": accessors[primitive["indices"]].get("count") if "indices" in primitive else None,
                "morph_target_count": len(primitive.get("targets", [])),
            })
    return records


def make_review_setup(scene, center, minimum, maximum):
    setup = bpy.data.collections.new("SOURCE REVIEW SETUP | cameras and lights only")
    scene.collection.children.link(setup)
    camera_data = bpy.data.cameras.new("Remesh30K review camera")
    camera = bpy.data.objects.new("Remesh30K review camera", camera_data)
    setup.objects.link(camera)
    camera_data.type = "ORTHO"
    scene.camera = camera

    extent = maximum - minimum
    radius = max(extent.length, 1.0)
    for name, offset, energy, size in (
        ("Remesh30K neutral key", (-radius, -radius * 1.3, radius * 1.1), 90, radius * 0.85),
        ("Remesh30K neutral fill", (radius * 1.2, -radius * 0.65, radius * 0.3), 45, radius * 1.1),
        ("Remesh30K neutral rim", (radius * 0.25, radius * 1.15, radius * 0.9), 80, radius * 0.75),
    ):
        data = bpy.data.lights.new(name, type="AREA")
        data.energy = energy
        data.shape = "DISK"
        data.size = size
        light = bpy.data.objects.new(name, data)
        setup.objects.link(light)
        light.location = center + Vector(offset)
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()
    return camera


def render_matched_view(scene, camera, filename, spec):
    direction = Vector(spec["direction"]).normalized()
    target = Vector(spec["target"])
    camera.location = target + direction * 8.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = float(spec["ortho_scale"])
    scene.render.resolution_x, scene.render.resolution_y = spec["resolution"]
    output = VIEWS / filename
    scene.render.filepath = str(output)
    bpy.ops.render.render(write_still=True)
    return {
        "path": output.relative_to(ROOT).as_posix(),
        "sha256": file_sha256(output),
        "resolution": list(spec["resolution"]),
        "camera_direction": [round(float(value), 6) for value in direction],
        "target": [round(float(value), 8) for value in target],
        "ortho_scale": float(spec["ortho_scale"]),
        "matched_to": "same camera direction, target, ortho scale, and resolution as the corresponding original v3 source view",
    }


if not SOURCE.is_file():
    raise FileNotFoundError(SOURCE)
source_sha = file_sha256(SOURCE)
if source_sha != EXPECTED_SOURCE_SHA256:
    raise RuntimeError(f"Pinned source SHA mismatch: {source_sha}")
gltf = read_glb_json(SOURCE)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(SOURCE))
source_scene_objects = list(bpy.context.scene.objects)
mesh_objects = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
if not mesh_objects:
    raise RuntimeError("Pinned remesh GLB import produced no mesh objects")

scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 40
scene.cycles.use_denoising = True
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.render.image_settings.color_depth = "8"
scene.render.film_transparent = False
scene.view_settings.view_transform = "AgX"
scene.view_settings.look = "AgX - Medium High Contrast"
scene.view_settings.exposure = 0.0
scene.render.resolution_percentage = 100
if scene.world is None:
    scene.world = bpy.data.worlds.new("Remesh30K neutral review world")
scene.world.use_nodes = True
background = scene.world.node_tree.nodes.get("Background")
background.inputs["Color"].default_value = (0.11, 0.12, 0.13, 1.0)
background.inputs["Strength"].default_value = 0.16

review_clay = bpy.data.materials.new("REMESH30K REVIEW ONLY | neutral gray clay override")
review_clay.use_nodes = True
review_bsdf = review_clay.node_tree.nodes.get("Principled BSDF")
review_bsdf.inputs["Base Color"].default_value = (0.30, 0.31, 0.32, 1.0)
review_bsdf.inputs["Roughness"].default_value = 0.86
scene.view_layers[0].material_override = review_clay

minimum, maximum, center = world_bounds(mesh_objects)
extent = maximum - minimum
if min(extent) <= 0 or not finite_vec(extent):
    raise RuntimeError(f"Invalid imported remesh bounds: {minimum}, {maximum}")
camera = make_review_setup(scene, center, minimum, maximum)
camera.data.lens = 50
camera.data.dof.use_dof = False
views = {filename: render_matched_view(scene, camera, filename, spec) for filename, spec in MATCHED_VIEWS.items()}

mesh_records = imported_mesh_records(mesh_objects)
materials = {}
for obj in mesh_objects:
    for material in obj.data.materials:
        if material and material.name not in materials:
            materials[material.name] = material_record(material)
symmetry = reflected_vertex_asymmetry(mesh_objects, center.x)
total = {
    "mesh_objects": len(mesh_objects),
    "vertices": sum(item["vertices"] for item in mesh_records),
    "edges": sum(item["edges"] for item in mesh_records),
    "faces": sum(item["faces"] for item in mesh_records),
    "triangles": sum(item["triangles"] for item in mesh_records),
    "material_count": len(materials),
    "uv_layer_count": sum(len(item["uv_layers"]) for item in mesh_records),
    "connected_component_count": sum(item["components"]["count"] for item in mesh_records),
    "boundary_edge_count": sum(item["edge_boundaries"]["boundary_edges_one_face"] for item in mesh_records),
    "wire_edge_count": sum(item["edge_boundaries"]["wire_edges_zero_faces"] for item in mesh_records),
    "nonmanifold_edge_count": sum(item["edge_boundaries"]["nonmanifold_edges_not_two_faces"] for item in mesh_records),
    "world_bounds_min": vec3_json(minimum),
    "world_bounds_max": vec3_json(maximum),
    "dimensions": vec3_json(extent),
    "all_imported_loop_normals_finite": all(item["normals"]["finite"] for item in mesh_records),
}
source_scene_summary = {
    "object_type_counts": {
        kind: sum(1 for obj in source_scene_objects if obj.type == kind)
        for kind in sorted({obj.type for obj in source_scene_objects})
    },
    "armature_objects": [obj.name for obj in source_scene_objects if obj.type == "ARMATURE"],
    "action_count": len(bpy.data.actions),
    "gltf_skin_count": len(gltf.get("skins", [])),
    "gltf_animation_count": len(gltf.get("animations", [])),
}

# Keep imported source mesh/material data unchanged; only package embedded images.
for image in bpy.data.images:
    if image.source == "FILE" and image.packed_file is None:
        try:
            image.pack()
        except RuntimeError:
            pass
bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))

manifest = {
    "schema_version": 1,
    "artifact": "Shurale Meshy 7.1 remesh-30K source import review",
    "status": "source-only; pinned remesh imported unchanged for topology and movement-source review; not rigged, fitted, or accepted as final art",
    "created_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
    "source": {
        "path": SOURCE.name,
        "sha256": source_sha,
        "bytes": SOURCE.stat().st_size,
        "input_kind": "Meshy 7.1 remesh output downloaded from the already-authorized job; this task did not run Meshy or spend credits",
        "source_generation_input": "meshy71-original.glb; remesh result only",
        "modifications_to_source_glb": False,
    },
    "import": {
        "blender_version": bpy.app.version_string,
        "blender_build_hash": bpy.app.build_hash.decode("ascii") if isinstance(bpy.app.build_hash, bytes) else bpy.app.build_hash,
        "method": "Blender glTF importer; no topology, transform, material, UV, color attribute, or source normal edits. Review cameras/lights and a view-layer material override were added separately.",
        "review_material_override": {
            "name": review_clay.name,
            "scope": "Cycles view-layer override only; not assigned to imported mesh slots or used to change source material data",
            "base_color": [0.30, 0.31, 0.32, 1.0],
            "roughness": 0.86,
            "samples": scene.cycles.samples,
            "denoising": scene.cycles.use_denoising,
            "world_strength": 0.16,
            "exposure": 0.0,
        },
        "gltf_asset": gltf.get("asset", {}),
        "gltf_json_top_level_keys": sorted(gltf.keys()),
        "gltf_extras": gltf.get("extras"),
        "gltf_primitive_attributes": gltf_primitive_records(gltf),
        "source_scene_content": source_scene_summary,
        "source_blend": {
            "path": BLEND_OUT.name,
            "sha256": file_sha256(BLEND_OUT),
            "bytes": BLEND_OUT.stat().st_size,
        },
    },
    "geometry": {"totals": total, "meshes": mesh_records, "bilateral_asymmetry_estimate": symmetry},
    "materials": list(materials.values()),
    "views": views,
    "limitations": [
        "This is a source import review only; no rig, retarget, sculpt, remesh, texture edit, decimation, canonical promotion, or Meshy generation was performed.",
        "The imported GLB stays byte-identical to the pinned remesh input; gray clay affects rendering only through a view-layer override.",
        "Finger, face, and horn visibility/readability remain visual-review observations from the rendered matched views, not automated semantic checks.",
    ],
}
MANIFEST_OUT.write_text(json.dumps(json_safe(manifest), indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print("MESHY_REMESH30K_TOTAL=" + json.dumps(json_safe(total), separators=(",", ":")))
print("MESHY_REMESH30K_BLEND=" + str(BLEND_OUT))
print("MESHY_REMESH30K_MANIFEST=" + str(MANIFEST_OUT))
for name, view in views.items():
    print(f"MESHY_REMESH30K_VIEW={view['path']} sha256={view['sha256']}")
