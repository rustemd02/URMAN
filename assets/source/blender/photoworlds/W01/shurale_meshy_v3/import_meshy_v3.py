"""Import the pinned Meshy GLB unchanged and render neutral source-review views."""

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
SOURCE = ROOT / "meshy71-original.glb"
EXPECTED_SOURCE_SHA256 = "917d008e2db785f38777e1e16829a565e4262a24fabddf4bca55335ebca05343"
EXPECTED_INPUT_SHA256 = "ab77f4055e112388458f2425be915714061ff272912deae29b091440f204ee41"
BLEND_OUT = ROOT / "shurale_meshy_v3_source.blend"
VIEWS = ROOT / "views"
VIEWS.mkdir(exist_ok=True)
MANIFEST_OUT = ROOT / "asset_manifest.json"
INTERNAL_PROVENANCE = "Generated privately with Meshy 7.1 Ultra2K; local source provenance retained."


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
    minimum = Vector((min(p[i] for p in points) for i in range(3)))
    maximum = Vector((max(p[i] for p in points) for i in range(3)))
    return minimum, maximum, (minimum + maximum) * 0.5


def material_record(material):
    record = {
        "name": material.name,
        "use_nodes": bool(material.use_nodes),
        "diffuse_color": [round(float(v), 6) for v in material.diffuse_color],
        "blend_method": getattr(material, "surface_render_method", None),
        "images": [],
    }
    if material.use_nodes and material.node_tree:
        images = []
        for node in material.node_tree.nodes:
            if node.type == "BSDF_PRINCIPLED":
                principled = {
                    "base_color": list(node.inputs["Base Color"].default_value),
                    "metallic": float(node.inputs["Metallic"].default_value),
                    "roughness": float(node.inputs["Roughness"].default_value),
                }
                record["principled"] = json_safe(principled)
            if node.type == "TEX_IMAGE" and node.image:
                image = node.image
                images.append({
                    "name": image.name,
                    "filepath": image.filepath,
                    "packed": bool(image.packed_file),
                    "size": list(image.size),
                    "channels": int(image.channels),
                    "source": image.source,
                })
        record["images"] = images
    return json_safe(record)


def component_record(mesh):
    count = len(mesh.vertices)
    parent = list(range(count))
    rank = [0] * count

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
        if not polygon.vertices:
            continue
        root = find(int(polygon.vertices[0]))
        triangles_per_component[root] += max(0, len(polygon.vertices) - 2)
        faces_per_component[root] += 1
    components = []
    for root, vertex_count in vertices_per_component.items():
        components.append({
            "vertices": vertex_count,
            "faces": faces_per_component[root],
            "triangles": triangles_per_component[root],
        })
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


def reflected_vertex_asymmetry(mesh_objects, axis_x):
    samples = []
    for obj in mesh_objects:
        samples.extend(obj.matrix_world @ vertex.co for vertex in obj.data.vertices)
    if not samples:
        return {"method": "nearest-vertex reflection distance", "sample_count": 0}
    tree = KDTree(len(samples))
    for index, point in enumerate(samples):
        tree.insert(point, index)
    tree.balance()
    distances = []
    for point in samples:
        reflected = Vector((2.0 * axis_x - point.x, point.y, point.z))
        nearest, _, distance = tree.find(reflected)
        if nearest is not None and math.isfinite(distance):
            distances.append(float(distance))
    ordered = sorted(distances)
    percentile = lambda fraction: ordered[min(len(ordered) - 1, int(round((len(ordered) - 1) * fraction)))]
    return {
        "method": "world-space vertex reflection across actor bounds center X, then nearest source vertex; sampling/tessellation-sensitive proxy, not a surface-distance proof",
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
        loops = [loop.normal[:] for loop in mesh.loops]
        all_finite = all(finite_vec(normal) for normal in loops)
        lengths = [math.sqrt(sum(float(c) * float(c) for c in normal)) for normal in loops if finite_vec(normal)]
        uv_layers = [layer.name for layer in mesh.uv_layers]
        color_attrs = [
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
            "local_bounds_min": vec3_json(Vector((min(v.co[i] for v in mesh.vertices) for i in range(3)))) if mesh.vertices else None,
            "local_bounds_max": vec3_json(Vector((max(v.co[i] for v in mesh.vertices) for i in range(3)))) if mesh.vertices else None,
            "world_dimensions": vec3_json(obj.dimensions),
            "world_matrix": [[round(float(obj.matrix_world[r][c]), 8) for c in range(4)] for r in range(4)],
            "materials": [slot.material.name if slot.material else None for slot in obj.material_slots],
            "uv_layers": uv_layers,
            "color_attributes": color_attrs,
            "shape_keys": [key.name for key in mesh.shape_keys.key_blocks] if mesh.shape_keys else [],
            "modifiers": [modifier.type for modifier in obj.modifiers],
            "normals": {
                "imported_loop_normal_count": len(loops),
                "finite": all_finite,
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
    camera_data = bpy.data.cameras.new("Source review camera")
    camera = bpy.data.objects.new("Source review camera", camera_data)
    setup.objects.link(camera)
    camera_data.type = "ORTHO"
    scene.camera = camera

    def add_area(name, location, power, size):
        data = bpy.data.lights.new(name, type="AREA")
        data.energy = power
        data.shape = "DISK"
        data.size = size
        light = bpy.data.objects.new(name, data)
        setup.objects.link(light)
        light.location = location
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()

    extent = maximum - minimum
    radius = max(extent.length, 1.0)
    add_area("Neutral key", center + Vector((-radius, -radius * 1.3, radius * 1.1)), 90, radius * 0.85)
    add_area("Neutral fill", center + Vector((radius * 1.2, -radius * 0.65, radius * 0.3)), 45, radius * 1.1)
    add_area("Neutral rim", center + Vector((radius * 0.25, radius * 1.15, radius * 0.9)), 80, radius * 0.75)
    return camera


def render_view(scene, camera, filename, target, direction, ortho_scale, width_px, height_px):
    direction = Vector(direction).normalized()
    camera.location = target + direction * 8.0
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = float(ortho_scale)
    scene.render.resolution_x = int(width_px)
    scene.render.resolution_y = int(height_px)
    scene.render.filepath = str(VIEWS / filename)
    bpy.ops.render.render(write_still=True)
    return {
        "path": str((VIEWS / filename).relative_to(ROOT)),
        "sha256": file_sha256(VIEWS / filename),
        "resolution": [int(width_px), int(height_px)],
        "camera_direction": [round(float(v), 6) for v in direction],
        "target": vec3_json(target),
        "ortho_scale": round(float(ortho_scale), 6),
    }


if not SOURCE.is_file():
    raise FileNotFoundError(SOURCE)
source_sha = file_sha256(SOURCE)
if source_sha != EXPECTED_SOURCE_SHA256:
    raise RuntimeError(f"Pinned source SHA mismatch: {source_sha}")
gltf = read_glb_json(SOURCE)
source_input = ROOT / "input-shurale-v3.png"
input_sha = file_sha256(source_input)
if input_sha != EXPECTED_INPUT_SHA256:
    raise RuntimeError(f"Pinned Meshy input image SHA mismatch: {input_sha}")
input_provenance = ROOT / "input-shurale-v3.provenance.json"
input_provenance_sha = file_sha256(input_provenance)
input_provenance_data = json.loads(input_provenance.read_text(encoding="utf-8"))
concept_reference = Path(input_provenance_data["input_reference"])
if not concept_reference.is_absolute():
    concept_reference = ROOT.parents[5] / concept_reference
concept_reference_sha = file_sha256(concept_reference)

bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete(use_global=False)
for datablock in list(bpy.data.collections):
    if datablock.name == "Collection" and datablock.users == 0:
        bpy.data.collections.remove(datablock)

bpy.ops.import_scene.gltf(filepath=str(SOURCE))
source_scene_objects = list(bpy.context.scene.objects)
mesh_objects = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
if not mesh_objects:
    raise RuntimeError("Pinned GLB import produced no mesh objects")

scene = bpy.context.scene
scene.render.engine = "CYCLES"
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
scene.world.use_nodes = True
background = scene.world.node_tree.nodes.get("Background")
background.inputs["Color"].default_value = (0.11, 0.12, 0.13, 1.0)
background.inputs["Strength"].default_value = 0.16

# Render-only gray-clay override. This is assigned to the view layer and never
# replaces the imported material slot or edits any source mesh data.
review_clay = bpy.data.materials.new("SOURCE REVIEW ONLY | neutral gray clay override")
review_clay.use_nodes = True
review_bsdf = review_clay.node_tree.nodes.get("Principled BSDF")
review_bsdf.inputs["Base Color"].default_value = (0.30, 0.31, 0.32, 1.0)
review_bsdf.inputs["Roughness"].default_value = 0.86
scene.view_layers[0].material_override = review_clay

minimum, maximum, center = world_bounds(mesh_objects)
extent = maximum - minimum
height = float(extent.z)
width = float(extent.x)
depth = float(extent.y)
if min(width, depth, height) <= 0 or not finite_vec((width, depth, height)):
    raise RuntimeError(f"Invalid imported GLB bounds: {minimum}, {maximum}")

camera = make_review_setup(scene, center, minimum, maximum)
camera.data.lens = 50
camera.data.dof.use_dof = False
full_scale = height * 1.10
front_dir = (0.0, -1.0, 0.0)
camera_angles = {
    "front-neutral.png": front_dir,
    "front-three-quarter-neutral.png": (0.42, -0.88, 0.18),
    "profile-neutral.png": (1.0, 0.0, 0.0),
    "back-neutral.png": (0.0, 1.0, 0.0),
}
views = {}
for filename, direction in camera_angles.items():
    views[filename] = render_view(scene, camera, filename, center, direction, full_scale, 1100, 1500)

face_target = Vector((center.x, center.y, minimum.z + height * 0.87))
views["face-neutral.png"] = render_view(
    scene, camera, "face-neutral.png", face_target, front_dir,
    max(height * 0.40, width * 0.40, 0.36), 1200, 1000,
)
hands_target = Vector((center.x, center.y, minimum.z + height * 0.42))
views["hands-neutral.png"] = render_view(
    scene, camera, "hands-neutral.png", hands_target, front_dir,
    max(width * 1.08, height * 0.55, 0.90), 1200, 1200,
)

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
    "object_type_counts": {kind: sum(1 for obj in source_scene_objects if obj.type == kind) for kind in sorted({obj.type for obj in source_scene_objects})},
    "armature_objects": [obj.name for obj in source_scene_objects if obj.type == "ARMATURE"],
    "action_count": len(bpy.data.actions),
    "gltf_skin_count": len(gltf.get("skins", [])),
    "gltf_animation_count": len(gltf.get("animations", [])),
}

# Keep imported geometry/materials untouched; cameras/lights remain in a separate review collection.
for image in bpy.data.images:
    if image.source == "FILE" and image.packed_file is None:
        try:
            image.pack()
        except RuntimeError:
            pass
bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))

manifest = {
    "schema_version": 1,
    "artifact": "Shurale Meshy 7.1 Ultra2K private source import for fit review",
    "status": "source-only; one unmodified paid-plan Meshy output imported for review; not rigged or accepted as final art",
    "created_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
    "source": {
        "path": SOURCE.name,
        "sha256": source_sha,
        "bytes": SOURCE.stat().st_size,
        "service_display_name": None,
        "service_display_name_note": "No display name was present in the downloaded GLB metadata; no account UI was accessed.",
        "service": "Meshy",
        "model": "Meshy 7.1",
        "generation_mode": "Ultra2K",
        "generation_plan": "Premium (root-confirmed paid generation)",
        "privacy": "Private; root confirms the output was generated privately and was not published to Meshy Community.",
        "generation_method": "One image-to-3D generation from the own generated v3 input; texture, pose, multiview, split, and input image enhancement all off.",
        "credit_accounting": {
            "credits_spent": 25,
            "authorized_cap": 3000,
            "cap_remaining_after_this_generation": 2975,
            "observed_ui_counter_before_after": [4100, 4125],
            "note": "The observed +25 UI counter change was not treated as free credits; the generation was charged conservatively against the authorized 3000-credit cap. The source of any UI counter difference is unverified."
        },
        "generation_prompt": None,
        "generation_history": {
            "status": "partial root-observed session notes; exact text prompt, task ID, seed, and full export history unavailable",
            "text_prompt": None,
            "task_id": None,
            "seed": None,
            "root_observed_session_notes": [
                "One private Meshy 7.1 Ultra2K image-to-3D generation using the own v3 input image.",
                "Texture, pose, multiview, split, and input image enhancement were off.",
                "The generation cost 25 credits on the paid Premium plan."
            ],
            "export_metadata": "The GLB contains no prompt, task ID, seed, or generation-plan metadata; no account session was accessed."
        },
        "modifications_to_source_glb": False,
        "attribution": INTERNAL_PROVENANCE,
        "license": "Paid-plan private ownership per Meshy terms, subject to applicable law and input rights; not treated as CC BY 4.0 output.",
        "attribution_requirement": "No CC BY 4.0 attribution requirement is recorded for this paid private output; Meshy is retained here for internal provenance.",
        "official_meshy_terms": "https://www.meshy.ai/terms-of-use",
        "official_paid_plan_ownership_help": "https://help.meshy.ai/en/articles/10137554-what-is-the-ownership-of-the-generated-models",
        "license_basis": "The current Meshy Terms of Service §3.2 (last updated 2026-09-19) says paid-plan customers can opt to keep User Content private and own Customer Output to the extent possible under applicable law. Meshy's paid-plan ownership help article (dated 2026-08-27) describes private ownership when the model is not published to Meshy Community and its inputs do not violate others' copyrights. Root confirms this was generated privately while the paid Premium plan was active; the linked own generated input provenance is retained locally.",
        "mesh_generation_input": {
            "path": "input-shurale-v3.png",
            "sha256": input_sha,
            "provenance_path": input_provenance.name,
            "provenance_sha256": input_provenance_sha,
            "concept_reference": {
                "path": input_provenance_data["input_reference"],
                "sha256": concept_reference_sha,
            },
        },
    },
    "import": {
        "blender_version": bpy.app.version_string,
        "blender_build_hash": bpy.app.build_hash.decode("ascii") if isinstance(bpy.app.build_hash, bytes) else bpy.app.build_hash,
        "method": "Blender glTF importer; source mesh topology, object transforms, material graphs, UV/color attributes, and imported normals were not modified. Review cameras and lights are in a separate collection.",
        "review_material_override": {
            "name": review_clay.name,
            "scope": "Cycles view-layer material override only; not assigned to the imported mesh or saved as a source material slot",
            "base_color": [0.30, 0.31, 0.32, 1.0],
            "roughness": 0.86,
            "cycles_samples": scene.cycles.samples,
            "denoising": scene.cycles.use_denoising,
            "light_energy_watts": {"key": 90, "fill": 45, "rim": 80},
            "world_strength": 0.16,
            "exposure": 0.0,
        },
        "authoring_script": {"path": Path(__file__).name, "sha256": file_sha256(Path(__file__)), "bytes": Path(__file__).stat().st_size},
        "gltf_asset": gltf.get("asset", {}),
        "gltf_json_top_level_keys": sorted(gltf.keys()),
        "gltf_extras": gltf.get("extras"),
        "gltf_primitive_attributes": gltf_primitive_records(gltf),
        "source_scene_content": source_scene_summary,
        "source_blend": {"path": BLEND_OUT.name, "sha256": file_sha256(BLEND_OUT), "bytes": BLEND_OUT.stat().st_size},
    },
    "geometry": {"totals": total, "meshes": mesh_records, "bilateral_asymmetry_estimate": symmetry},
    "materials": list(materials.values()),
    "views": views,
    "limitations": [
        "A source review import only; no rig, retargeting, sculpting, remeshing, texture edits, or canonical promotion.",
        f"The imported Meshy output remains its original {total['triangles']:,}-triangle high-poly source; it is not a runtime candidate and has not been decimated.",
        "The paid private output is local source-review material only and is not published by this import. Meshy provenance and paid-plan terms are recorded; no CC BY 4.0 basis is assumed.",
        "Exact text prompt, task ID, seed, and full generation/export history are not embedded in the downloaded GLB; only root-observed session settings and the immutable input/provenance file hashes are recorded.",
    ],
}
MANIFEST_OUT.write_text(json.dumps(json_safe(manifest), indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print("MESHY_SOURCE_IMPORT=" + json.dumps(json_safe(total), separators=(",", ":")))
print("MESHY_SOURCE_BLEND=" + str(BLEND_OUT))
print("MESHY_SOURCE_MANIFEST=" + str(MANIFEST_OUT))
for name, view in views.items():
    print(f"MESHY_SOURCE_VIEW={view['path']} sha256={view['sha256']}")
