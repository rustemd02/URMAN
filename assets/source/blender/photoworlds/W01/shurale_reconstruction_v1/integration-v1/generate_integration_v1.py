#!/usr/bin/env python3
"""Build one source-stage Shurale head graft on the frozen v6 workbase."""

from __future__ import annotations

import hashlib
import importlib.util
import json
import math
import sys
import time
from array import array
from pathlib import Path

import bpy
import bmesh
from mathutils import Matrix, Vector


SCRIPT_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = SCRIPT_DIR.parents[6]
W01_DIR = PROJECT_ROOT / "assets/source/blender/photoworlds/W01"
BASE_BLEND = W01_DIR / "shurale_character_v6/export-v1/shurale_v1_source.blend"
BASE_MANIFEST = W01_DIR / "shurale_character_v6/export-v1/manifest.json"
DONOR_BLEND = W01_DIR / "shurale_reconstruction_v1/refine-v3/shurale-head-refine-v3.blend"
DONOR_SHA256 = "96feac05595aa5fcf445657dc2e7ee270f0e007d80de02da1c059ebb95ba22dc"
BASE_SHA256 = "5ecb9e1572f5b5f3671c1a1b5a0331cbd003f78f3a938a73df99822990559620"
HELPER_PATH = W01_DIR / "shurale_character_v4/export-package-v1.py"
OUTPUT_DIR = SCRIPT_DIR
VIEWS_DIR = OUTPUT_DIR / "views"
BLEND_PATH = OUTPUT_DIR / "shurale_integration_v1_source.blend"
GLB_PATH = OUTPUT_DIR / "shurale_integration_v1_candidate.glb"
MANIFEST_PATH = OUTPUT_DIR / "manifest.json"

BASE_OBJECT = "ShuraleBody_LOD0"
LOD1_OBJECT = "ShuraleBody_LOD1"
ROOT_OBJECT = "ShuraleRoot"
RIG_OBJECT = "ShuraleRig"
BRANCH_OBJECT = "ShuraleWorkBranch"
DONOR_HEAD_OBJECT = "ShuraleReconstructedHeadV3"
BODY_CUT_Z = 1.460312
DONOR_CUT_Z = -0.44
TRANSITION_GAP = 0.012
TARGET_ACTOR_HEIGHT_M = 2.40
RING_FIT_FACTOR = 1.12
WEIGHT_BLEND_HEIGHT = 0.065
COLOR_ATTR = "Color"
MARKER_ATTR = "__IntegrationV1Donor"
BRIDGE_COLOR_ATTR = "Color"
START_TIME = time.monotonic()


def progress(label: str):
    print(f"[integration-v1 +{time.monotonic() - START_TIME:.1f}s] {label}", flush=True)


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def load_export_helpers():
    if str(HELPER_PATH.parent) not in sys.path:
        sys.path.insert(0, str(HELPER_PATH.parent))
    spec = importlib.util.spec_from_file_location("urman_shurale_export_helpers", HELPER_PATH)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Could not load existing Shurale export helpers: {HELPER_PATH}")
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    module.PROFILE_NAME = "v6"
    return module


def color_attr_white(mesh):
    attribute = mesh.color_attributes.get(COLOR_ATTR)
    if attribute is None:
        attribute = mesh.color_attributes.new(name=COLOR_ATTR, type="FLOAT_COLOR", domain="POINT")
    if attribute.domain != "POINT" or attribute.data_type != "FLOAT_COLOR":
        raise RuntimeError(f"{mesh.name} has an incompatible {COLOR_ATTR} attribute")
    attribute.data.foreach_set("color", [1.0] * (len(attribute.data) * 4))
    return attribute


def set_marker(mesh, value: float):
    attribute = mesh.attributes.get(MARKER_ATTR)
    if attribute is None:
        attribute = mesh.attributes.new(name=MARKER_ATTR, type="FLOAT", domain="POINT")
    attribute.data.foreach_set("value", [value] * len(attribute.data))


def clip_mesh_at_z(obj, z: float, keep_below: bool):
    """Bisect one closed mesh and keep one side while retaining mesh layers."""
    mesh = obj.data
    bm = bmesh.new()
    progress(f"loading {obj.name} into BMesh")
    bm.from_mesh(mesh)
    progress(f"loaded {obj.name} into BMesh")
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    crossing_faces = []
    fully_removed_faces = []
    crossing_vertices = set()
    crossing_edges = set()
    for face in bm.faces:
        z_values = [vertex.co.z for vertex in face.verts]
        if min(z_values) - 1e-7 <= z <= max(z_values) + 1e-7:
            crossing_faces.append(face)
            crossing_vertices.update(face.verts)
            crossing_edges.update(face.edges)
        elif keep_below and min(z_values) > z + 1e-7:
            fully_removed_faces.append(face)
        elif not keep_below and max(z_values) < z - 1e-7:
            fully_removed_faces.append(face)
    progress(f"found {len(crossing_faces)} faces crossing {obj.name}'s cut plane")
    geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
    bisect_result = bmesh.ops.bisect_plane(
        bm,
        geom=geom,
        dist=1e-7,
        plane_co=Vector((0.0, 0.0, z)),
        plane_no=Vector((0.0, 0.0, 1.0)),
        clear_inner=False,
        clear_outer=False,
    )
    progress(f"bisected {obj.name}'s local contour")
    affected_faces = set(fully_removed_faces)
    for vertex in crossing_vertices:
        if vertex.is_valid:
            affected_faces.update(vertex.link_faces)
    if keep_below:
        affected_faces = {face for face in affected_faces if face.is_valid and face.calc_center_median().z > z + 1e-7}
    else:
        affected_faces = {face for face in affected_faces if face.is_valid and face.calc_center_median().z < z - 1e-7}
    faces_to_remove = list(affected_faces)
    progress(f"selected {len(faces_to_remove)} opposite-side faces from {len(fully_removed_faces)} fully removed and cut neighbors")
    bmesh.ops.delete(bm, geom=faces_to_remove, context="FACES_ONLY")
    progress(f"deleted opposite-side faces from {obj.name}")
    loose_edges = [edge for edge in bm.edges if not edge.link_faces]
    if loose_edges:
        bmesh.ops.delete(bm, geom=loose_edges, context="EDGES")
    progress(f"removed {len(loose_edges)} loose edges from {obj.name}")
    if keep_below:
        vertices_to_remove = [vertex for vertex in bm.verts if vertex.co.z > z + 1e-6 or not vertex.link_faces]
    else:
        vertices_to_remove = [vertex for vertex in bm.verts if vertex.co.z < z - 1e-6 or not vertex.link_faces]
    if vertices_to_remove:
        bmesh.ops.delete(bm, geom=vertices_to_remove, context="VERTS")
    progress(f"removed {len(vertices_to_remove)} opposite-side vertices from {obj.name}")
    bm.normal_update()
    progress(f"updated retained normals for {obj.name}")
    bm.to_mesh(mesh)
    progress(f"wrote the retained side back to {obj.name}")
    bm.free()
    mesh.update()
    progress(f"updated {obj.name} mesh data")
    if not mesh.polygons:
        raise RuntimeError(f"The {obj.name} Z-plane cut removed the entire mesh")


def edge_face_counts(mesh):
    counts = {}
    for polygon in mesh.polygons:
        vertices = polygon.vertices
        for index, a in enumerate(vertices):
            b = vertices[(index + 1) % len(vertices)]
            key = (a, b) if a < b else (b, a)
            counts[key] = counts.get(key, 0) + 1
    return counts


def boundary_loops(mesh):
    counts = edge_face_counts(mesh)
    boundary = [edge for edge, count in counts.items() if count == 1]
    adjacency: dict[int, list[int]] = {}
    for a, b in boundary:
        adjacency.setdefault(a, []).append(b)
        adjacency.setdefault(b, []).append(a)
    if any(len(neighbors) != 2 for neighbors in adjacency.values()):
        bad = {index: values for index, values in adjacency.items() if len(values) != 2}
        raise RuntimeError(f"Cut produced a non-loop boundary: {bad}")
    unused = set(boundary)
    original_boundary_edge_count = len(unused)
    loops = []
    while unused:
        edge = next(iter(unused))
        start, current = edge
        if start == current:
            raise RuntimeError(f"Cut produced a self-edge boundary at vertex {start}")
        unused.discard(edge)
        loop = [start, current]
        visited = {start, current}
        previous = start
        step_count = 0
        while True:
            step_count += 1
            if step_count > original_boundary_edge_count:
                raise RuntimeError("Boundary walk exceeded the finite edge-count bound")
            candidates = [value for value in adjacency[current] if value != previous]
            if len(candidates) != 1:
                raise RuntimeError(f"Boundary walk has {len(candidates)} forward choices at vertex {current}")
            next_index = candidates[0]
            edge_key = tuple(sorted((current, next_index)))
            if edge_key not in unused:
                raise RuntimeError(f"Boundary walk reached an already-consumed edge {edge_key}")
            unused.remove(edge_key)
            previous, current = current, next_index
            if current == start:
                break
            if current in visited:
                raise RuntimeError("Boundary edges form a self-intersecting or open path")
            loop.append(current)
            visited.add(current)
        loops.append(loop)
    if unused:
        raise RuntimeError(f"Boundary walk left {len(unused)} of {original_boundary_edge_count} edges unconsumed")
    return loops


def loop_area_xy(mesh, loop):
    return 0.5 * sum(
        mesh.vertices[loop[index]].co.x * mesh.vertices[loop[(index + 1) % len(loop)]].co.y
        - mesh.vertices[loop[(index + 1) % len(loop)]].co.x * mesh.vertices[loop[index]].co.y
        for index in range(len(loop))
    )


def cap_additional_cut_contours(obj, loops, material_index: int, z: float, expected_open_loop):
    """Close non-neck contours created by clipping an originally closed donor."""
    if not loops:
        return []
    reports = []
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    for loop in loops:
        if len(loop) < 3:
            bm.free()
            raise RuntimeError(f"Cannot cap a donor cut contour with only {len(loop)} vertices")
        z_error = max(abs(obj.data.vertices[index].co.z - z) for index in loop)
        area = abs(loop_area_xy(obj.data, loop))
        perimeter, _ = loop_perimeter_and_fractions(obj.data, loop)
        if z_error > 2e-5 or area <= 1e-12:
            bm.free()
            raise RuntimeError(f"Additional donor contour is not a valid planar cut ring: z_error={z_error}, area={area}")
        face = bm.faces.new([bm.verts[index] for index in loop])
        face.material_index = material_index
        reports.append({
            "vertices": len(loop),
            "perimeter_m": float(perimeter),
            "projected_area_m2": float(area),
            "max_cut_plane_error_m": float(z_error),
        })
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    edge_counts = edge_face_counts(obj.data)
    expected_boundary = {
        tuple(sorted((expected_open_loop[index], expected_open_loop[(index + 1) % len(expected_open_loop)])))
        for index in range(len(expected_open_loop))
    }
    actual_boundary = {edge for edge, count in edge_counts.items() if count == 1}
    source_edge_set = {tuple(sorted(edge.vertices)) for edge in obj.data.edges}
    if set(edge_counts) != source_edge_set or any(count > 2 for count in edge_counts.values()) or actual_boundary != expected_boundary:
        raise RuntimeError(
            "Capping additional donor cut contours left topology outside the expected neck opening: "
            f"boundary_edges={len(actual_boundary)}, expected_neck_edges={len(expected_boundary)}, "
            f"nonmanifold_edges={sum(count > 2 for count in edge_counts.values())}"
        )
    return reports


def loop_perimeter_and_fractions(mesh, loop):
    lengths = [
        (mesh.vertices[loop[(index + 1) % len(loop)]].co - mesh.vertices[loop[index]].co).length
        for index in range(len(loop))
    ]
    total = sum(lengths)
    if total <= 1e-9:
        raise RuntimeError("A graft boundary loop has zero perimeter")
    cumulative = [0.0]
    for length in lengths:
        cumulative.append(cumulative[-1] + length)
    return total, [value / total for value in cumulative]


def tiny_boundary_evidence(mesh, loop, main_loop):
    """Describe tiny cut components so cleanup decisions use actual geometry."""
    points = [mesh.vertices[index].co.copy() for index in loop]
    main_points = [mesh.vertices[index].co for index in main_loop]
    nearest_main_distance = min((point - other).length for point in points for other in main_points)
    edge_counts = edge_face_counts(mesh)
    boundary_edges = [
        {"vertices": list(edge), "length": float((mesh.vertices[edge[0]].co - mesh.vertices[edge[1]].co).length)}
        for edge, count in edge_counts.items()
        if count == 1 and edge[0] in set(loop) and edge[1] in set(loop)
    ]
    linked_faces = []
    loop_indices = set(loop)
    for polygon in mesh.polygons:
        if loop_indices.intersection(polygon.vertices):
            linked_faces.append({
                "vertices": list(polygon.vertices),
                "area": float(polygon.area),
                "center": [float(value) for value in polygon.center],
                "coords": [[float(value) for value in mesh.vertices[index].co] for index in polygon.vertices],
            })
    return {
        "indices": list(loop),
        "coordinates": [[float(value) for value in point] for point in points],
        "perimeter": sum((points[(index + 1) % len(points)] - points[index]).length for index in range(len(points))),
        "projected_area_xy": abs(loop_area_xy(mesh, loop)),
        "nearest_other_vertex_distance": float(nearest_main_distance),
        "boundary_edges": boundary_edges,
        "linked_faces": linked_faces,
    }


def sample_loop(mesh, loop, sample_count=64):
    total, fractions = loop_perimeter_and_fractions(mesh, loop)
    points = []
    segment = 0
    for sample in range(sample_count):
        distance_fraction = sample / sample_count
        while segment + 1 < len(fractions) and fractions[segment + 1] < distance_fraction:
            segment += 1
        next_segment = (segment + 1) % len(loop)
        start_fraction = fractions[segment]
        end_fraction = fractions[segment + 1]
        mix = (distance_fraction - start_fraction) / max(end_fraction - start_fraction, 1e-9)
        a = mesh.vertices[loop[segment]].co
        b = mesh.vertices[loop[next_segment]].co
        points.append(a.lerp(b, mix))
    return points


def align_loop_start(mesh, reference, moving):
    reference_samples = sample_loop(mesh, reference)
    best_loop = None
    best_error = None
    for shift in range(len(moving)):
        candidate = moving[shift:] + moving[:shift]
        candidate_samples = sample_loop(mesh, candidate)
        error = sum((a - b).length_squared for a, b in zip(reference_samples, candidate_samples))
        if best_error is None or error < best_error:
            best_error = error
            best_loop = candidate
    return best_loop, best_error


def bridge_uv_profiles(bm, loop, uv_layer):
    """Read the retained body-side UV at each actual neck boundary edge."""
    profiles = []
    for index, start in enumerate(loop):
        end = loop[(index + 1) % len(loop)]
        edge = bm.edges.get((bm.verts[start], bm.verts[end]))
        if edge is None or len(edge.link_faces) != 1:
            raise RuntimeError(f"Body neck edge {(start, end)} must have one retained surface face")
        surface = edge.link_faces[0]
        corners = {corner.vert.index: corner for corner in surface.loops}
        if start not in corners or end not in corners:
            raise RuntimeError(f"Body neck edge {(start, end)} lost its retained UV corners")
        bottom_uvs = []
        for vertex_index in (start, end):
            boundary_corner = corners[vertex_index]
            bottom_uvs.append(boundary_corner[uv_layer].uv.copy())
        profiles.append({"bottom": bottom_uvs})
    return profiles


def point_color_values(mesh, color_name):
    attribute = mesh.color_attributes.get(color_name)
    if attribute is None or attribute.domain != "POINT" or attribute.data_type != "FLOAT_COLOR":
        raise RuntimeError(f"Expected donor POINT/FLOAT_COLOR attribute {color_name!r} before graft bridge creation")
    return [tuple(float(value) for value in item.color) for item in attribute.data]


def convert_color_to_corner(mesh, color_name):
    """Preserve point colors per original face corner so only bridge corners can blend."""
    point_attribute = mesh.color_attributes.get(color_name)
    if point_attribute is None or point_attribute.domain != "POINT" or point_attribute.data_type != "FLOAT_COLOR":
        raise RuntimeError(f"Expected POINT/FLOAT_COLOR attribute {color_name!r} before corner conversion")
    point_values = [tuple(float(value) for value in item.color) for item in point_attribute.data]
    mesh.color_attributes.remove(point_attribute)
    corner_attribute = mesh.color_attributes.new(name=color_name, type="FLOAT_COLOR", domain="CORNER")
    for loop_index, loop in enumerate(mesh.loops):
        corner_attribute.data[loop_index].color = point_values[loop.vertex_index]
    return point_values


def body_albedo_sampler(material, image_name):
    if material is None or not material.use_nodes:
        raise RuntimeError("The frozen v6 body surface material is unavailable for bridge color sampling")
    image_node = next(
        (node for node in material.node_tree.nodes
         if node.type == "TEX_IMAGE" and node.image and node.image.name == image_name),
        None,
    )
    if image_node is None:
        raise RuntimeError(f"The frozen v6 body material is missing its albedo image {image_name!r}")
    image = image_node.image
    width, height = int(image.size[0]), int(image.size[1])
    if width < 2 or height < 2:
        raise RuntimeError(f"The frozen v6 body albedo has invalid dimensions {width}x{height}")
    pixels = array("f", [0.0]) * (width * height * 4)
    image.pixels.foreach_get(pixels)
    repeat = image_node.extension == "REPEAT"

    def sample(uv):
        u, v = float(uv.x), float(uv.y)
        if repeat:
            u %= 1.0
            v %= 1.0
        else:
            u = max(0.0, min(1.0, u))
            v = max(0.0, min(1.0, v))
        x = u * width - 0.5
        y = v * height - 0.5
        x0, y0 = math.floor(x), math.floor(y)
        tx, ty = x - x0, y - y0

        def coordinate(value, size):
            return value % size if repeat else max(0, min(size - 1, value))

        x1, y1 = x0 + 1, y0 + 1
        indices = [
            (coordinate(x0, width), coordinate(y0, height)),
            (coordinate(x1, width), coordinate(y0, height)),
            (coordinate(x0, width), coordinate(y1, height)),
            (coordinate(x1, width), coordinate(y1, height)),
        ]
        colors = [
            tuple(pixels[(py * width + px) * 4 + channel] for channel in range(4))
            for px, py in indices
        ]
        return tuple(
            (colors[0][channel] * (1.0 - tx) + colors[1][channel] * tx) * (1.0 - ty)
            + (colors[2][channel] * (1.0 - tx) + colors[3][channel] * tx) * ty
            for channel in range(4)
        )

    return sample


def add_bridge(lod0, body_loop, head_loop, bridge_material_index, sample_body_albedo, donor_point_colors,
               uv_layer_name="UVMap"):
    mesh = lod0.data
    if loop_area_xy(mesh, body_loop) < 0.0:
        body_loop = list(reversed(body_loop))
    if loop_area_xy(mesh, head_loop) < 0.0:
        head_loop = list(reversed(head_loop))
    head_loop, alignment_error = align_loop_start(mesh, body_loop, head_loop)
    body_total, body_fractions = loop_perimeter_and_fractions(mesh, body_loop)
    head_total, head_fractions = loop_perimeter_and_fractions(mesh, head_loop)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv.get(uv_layer_name)
    if uv_layer is None:
        bm.free()
        raise RuntimeError(f"The retained body surface UV layer {uv_layer_name!r} is missing")
    color_layer = bm.loops.layers.float_color.get(BRIDGE_COLOR_ATTR)
    if color_layer is None:
        bm.free()
        raise RuntimeError(f"The converted CORNER/FLOAT_COLOR layer {BRIDGE_COLOR_ATTR!r} is missing")
    uv_profiles = bridge_uv_profiles(bm, body_loop, uv_layer)
    body_position = {vertex_index: index for index, vertex_index in enumerate(body_loop)}
    head_position = {vertex_index: index for index, vertex_index in enumerate(head_loop)}
    body_index = 0
    head_index = 0
    while body_index < len(body_loop) or head_index < len(head_loop):
        segment_index = min(body_index, len(body_loop) - 1)
        body_next = body_fractions[body_index + 1] if body_index < len(body_loop) else math.inf
        head_next = head_fractions[head_index + 1] if head_index < len(head_loop) else math.inf
        body_current = body_loop[body_index % len(body_loop)]
        head_current = head_loop[head_index % len(head_loop)]
        if abs(body_next - head_next) <= 1e-7:
            verts = [
                bm.verts[body_current],
                bm.verts[body_loop[(body_index + 1) % len(body_loop)]],
                bm.verts[head_loop[(head_index + 1) % len(head_loop)]],
                bm.verts[head_current],
            ]
            body_index += 1
            head_index += 1
        elif body_next < head_next:
            verts = [
                bm.verts[body_current],
                bm.verts[body_loop[(body_index + 1) % len(body_loop)]],
                bm.verts[head_current],
            ]
            body_index += 1
        else:
            verts = [
                bm.verts[body_current],
                bm.verts[head_loop[(head_index + 1) % len(head_loop)]],
                bm.verts[head_current],
            ]
            head_index += 1
        face = bm.faces.new(verts)
        face.material_index = bridge_material_index
        lower_start, lower_end = uv_profiles[segment_index]["bottom"]
        body_start_fraction = body_fractions[segment_index]
        body_end_fraction = body_fractions[segment_index + 1]
        body_fraction_span = body_end_fraction - body_start_fraction
        if body_fraction_span <= 1e-12:
            bm.free()
            raise RuntimeError("Body neck UV continuation encountered a zero-length contour fraction")
        for corner in face.loops:
            vertex_index = corner.vert.index
            if vertex_index in body_position:
                position = body_position[vertex_index]
                if position == segment_index:
                    corner[uv_layer].uv = lower_start
                    color = sample_body_albedo(lower_start)
                elif position == (segment_index + 1) % len(body_loop):
                    corner[uv_layer].uv = lower_end
                    color = sample_body_albedo(lower_end)
                else:
                    bm.free()
                    raise RuntimeError("Bridge face references a body vertex outside its contour segment")
            elif vertex_index in head_position:
                fraction = head_fractions[head_position[vertex_index]]
                mix = max(0.0, min(1.0, (fraction - body_start_fraction) / body_fraction_span))
                corner[uv_layer].uv = lower_start.lerp(lower_end, mix)
                color = donor_point_colors.get(vertex_index)
                if color is None:
                    bm.free()
                    raise RuntimeError(f"Donor neck vertex {vertex_index} has no preserved point Color sample")
            else:
                bm.free()
                raise RuntimeError("Bridge face references a vertex outside both neck contours")
            corner[color_layer] = color
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return alignment_error


def validate_lod1_before_export(lod1, helper, bone_names):
    """Repair and report Blender mesh-validation changes before glTF export."""
    mesh = lod1.data
    before = {
        "vertices": len(mesh.vertices),
        "edges": len(mesh.edges),
        "polygons": len(mesh.polygons),
        "triangles": helper.triangulated_count(mesh),
    }
    changed = mesh.validate(verbose=True, clean_customdata=False)
    if changed and mesh.validate(verbose=True, clean_customdata=False):
        raise RuntimeError("LOD1 remains invalid after Blender's source-side mesh cleanup")
    mesh.update()
    after = {
        "vertices": len(mesh.vertices),
        "edges": len(mesh.edges),
        "polygons": len(mesh.polygons),
        "triangles": helper.triangulated_count(mesh),
    }
    if changed:
        progress(f"Blender Mesh.validate repaired LOD1 before export: before={before}, after={after}")
        weights = helper.prune_weights(lod1, bone_names)
        lod1["triangle_count"] = after["triangles"]
    else:
        progress(f"Blender Mesh.validate found LOD1 clean before export: {after}")
        weights = None
    if not mesh.vertices or not mesh.polygons:
        raise RuntimeError(f"LOD1 validation left an empty or increased mesh: before={before}, after={after}")
    return {"changed": bool(changed), "before": before, "after": after}, weights


def verify_float_accessors(helper, path: Path):
    """Scan every packed float accessor using the existing Shurale decoder."""
    doc, binary = helper.glb_chunks(path)
    roles = {}

    def record(index, role):
        roles.setdefault(index, []).append(role)

    for mesh_index, mesh in enumerate(doc.get("meshes", [])):
        mesh_name = mesh.get("name", f"mesh_{mesh_index}")
        for primitive_index, primitive in enumerate(mesh.get("primitives", [])):
            for attribute, accessor_index in primitive.get("attributes", {}).items():
                record(accessor_index, f"{mesh_name}.primitive[{primitive_index}].{attribute}")
            if "indices" in primitive:
                record(primitive["indices"], f"{mesh_name}.primitive[{primitive_index}].indices")
            for target_index, target in enumerate(primitive.get("targets", [])):
                for attribute, accessor_index in target.items():
                    record(accessor_index, f"{mesh_name}.primitive[{primitive_index}].target[{target_index}].{attribute}")
    for animation in doc.get("animations", []):
        animation_name = animation.get("name", "unnamed")
        for sampler_index, sampler in enumerate(animation.get("samplers", [])):
            for field in ("input", "output"):
                record(sampler[field], f"animation:{animation_name}.sampler[{sampler_index}].{field}")
    for skin_index, skin in enumerate(doc.get("skins", [])):
        if "inverseBindMatrices" in skin:
            record(skin["inverseBindMatrices"], f"skin[{skin_index}].inverseBindMatrices")

    scanned = 0
    components = 0
    maximum_absolute_component = 0.0
    maximum_component_source = None
    for accessor_index, accessor in enumerate(doc.get("accessors", [])):
        if accessor.get("componentType") != 5126:
            continue
        values = helper.glb_float_accessor_vectors(doc, binary, accessor_index)
        if len(values) != accessor.get("count"):
            raise RuntimeError(f"GLB float accessor {accessor_index} decoded an unexpected element count")
        for element_index, vector in enumerate(values):
            for component_index, value in enumerate(vector):
                if not math.isfinite(value):
                    label = ", ".join(roles.get(accessor_index, ["unreferenced float accessor"]))
                    raise RuntimeError(
                        f"GLB non-finite float accessor {accessor_index} ({label}), "
                        f"element={element_index}, component={component_index}, value={value}"
                    )
                if abs(value) > maximum_absolute_component:
                    maximum_absolute_component = abs(value)
                    maximum_component_source = {
                        "accessor": accessor_index,
                        "role": roles.get(accessor_index, ["unreferenced float accessor"])[0],
                        "element": element_index,
                        "component": component_index,
                    }
                components += 1
        for bound_name in ("min", "max"):
            if bound_name in accessor and any(not math.isfinite(value) for value in accessor[bound_name]):
                label = ", ".join(roles.get(accessor_index, ["unreferenced float accessor"]))
                raise RuntimeError(f"GLB float accessor {accessor_index} ({label}) has non-finite {bound_name}")
        scanned += 1
    return {
        "finite_float_accessors": scanned,
        "finite_float_components": components,
        "maximum_absolute_component": maximum_absolute_component,
        "maximum_component_source": maximum_component_source,
    }


def inspect_export_transform_inputs(obj, rig):
    """Report and reject non-finite inputs to the glTF exporter's matrix multiplies."""
    mesh = obj.data
    mesh.update()
    position_attribute = mesh.attributes.get("position")
    if (position_attribute is None or position_attribute.data_type != "FLOAT_VECTOR"
            or position_attribute.domain != "POINT"):
        raise RuntimeError(
            f"glTF exporter needs a POINT/FLOAT_VECTOR position attribute on {obj.name} ({mesh.name}); "
            f"got {None if position_attribute is None else (position_attribute.domain, position_attribute.data_type)}"
        )
    position_values = array("f", [0.0]) * (len(position_attribute.data) * 3)
    position_attribute.data.foreach_get("vector", position_values)
    if any(not math.isfinite(value) for value in position_values):
        raise RuntimeError(f"Non-finite POINT position attribute on {obj.name} ({mesh.name})")
    object_matrix = [float(value) for row in obj.matrix_world for value in row]
    rig_matrix = [float(value) for row in rig.matrix_world for value in row]
    object_to_rig = rig.matrix_world.inverted_safe() @ obj.matrix_world
    normal_transform = rig.matrix_world.to_3x3() @ object_to_rig.to_3x3().inverted_safe().transposed()
    normal_matrix = [float(value) for row in normal_transform for value in row]
    position_max_abs = max((abs(float(value)) for vertex in mesh.vertices for value in vertex.co), default=0.0)
    normal_max_abs = 0.0
    nonfinite_positions = 0
    nonfinite_normals = 0
    for vertex in mesh.vertices:
        nonfinite_positions += sum(not math.isfinite(float(value)) for value in vertex.co)
    for corner_normal in mesh.corner_normals:
        values = [float(value) for value in corner_normal.vector]
        nonfinite_normals += sum(not math.isfinite(value) for value in values)
        normal_max_abs = max(normal_max_abs, *(abs(value) for value in values))
    if any(not math.isfinite(value) for value in object_matrix + rig_matrix + normal_matrix):
        raise RuntimeError(f"Non-finite glTF transform input on {obj.name} ({mesh.name})")
    if nonfinite_positions or nonfinite_normals:
        raise RuntimeError(
            f"Non-finite glTF vector input on {obj.name} ({mesh.name}): "
            f"positions={nonfinite_positions}, corner_normals={nonfinite_normals}"
        )
    details = {
        "object": obj.name,
        "mesh": mesh.name,
        "object_to_rig_determinant": float(object_to_rig.to_3x3().determinant()),
        "normal_transform_determinant": float(normal_transform.determinant()),
        "position_max_abs": position_max_abs,
        "position_attribute_max_abs": max((abs(float(value)) for value in position_values), default=0.0),
        "position_attribute_matches_vertices": all(
            abs(float(position_values[index * 3 + axis]) - float(mesh.vertices[index].co[axis])) <= 1e-7
            for index in range(len(mesh.vertices)) for axis in range(3)
        ),
        "corner_normal_max_abs": normal_max_abs,
        "object_matrix_max_abs": max((abs(value) for value in object_matrix), default=0.0),
        "rig_matrix_max_abs": max((abs(value) for value in rig_matrix), default=0.0),
        "normal_matrix_max_abs": max((abs(value) for value in normal_matrix), default=0.0),
        "nonfinite_positions": nonfinite_positions,
        "nonfinite_corner_normals": nonfinite_normals,
    }
    if not math.isfinite(details["object_to_rig_determinant"]) or not math.isfinite(details["normal_transform_determinant"]):
        raise RuntimeError(f"Invalid glTF normal/skin determinant on {obj.name} ({mesh.name}): {details}")
    if not details["position_attribute_matches_vertices"]:
        raise RuntimeError(f"glTF POINT position attribute differs from mesh vertex coordinates on {obj.name} ({mesh.name})")
    progress(f"glTF matrix/vector source inspection: {details}")
    return details


def vertex_weight(obj, vertex_index: int, group_name: str) -> float:
    group = obj.vertex_groups.get(group_name)
    if group is None:
        return 0.0
    group_index = group.index
    for assignment in obj.data.vertices[vertex_index].groups:
        if assignment.group == group_index:
            return float(assignment.weight)
    return 0.0


def set_graft_weights(obj, body_loop, head_loop, donor_marker):
    head_group = obj.vertex_groups.get("head") or obj.vertex_groups.new(name="head")
    neck_group = obj.vertex_groups.get("neck_01") or obj.vertex_groups.new(name="neck_01")
    body_samples = [
        (obj.data.vertices[index].co.copy(), vertex_weight(obj, index, "head"), vertex_weight(obj, index, "neck_01"))
        for index in body_loop
    ]
    donor_ids = [
        vertex.index for vertex in obj.data.vertices
        if donor_marker.data[vertex.index].value > 0.5
    ]
    if not donor_ids:
        raise RuntimeError("The joined donor marker found no new vertices")
    bottom_weights = {}
    head_batches = {}
    neck_batches = {}
    for index in head_loop:
        point = obj.data.vertices[index].co
        nearest = min(body_samples, key=lambda item: (item[0].x - point.x) ** 2 + (item[0].y - point.y) ** 2)
        total = nearest[1] + nearest[2]
        if total <= 1e-6:
            baseline = (1.0, 0.0)
        else:
            baseline = (nearest[1] / total, nearest[2] / total)
        bottom_weights[index] = baseline
        head_batches.setdefault(round(baseline[0], 4), []).append(index)
        if baseline[1] > 1e-7:
            neck_batches.setdefault(round(baseline[1], 4), []).append(index)
    bottom_points = [(obj.data.vertices[index].co.copy(), values) for index, values in bottom_weights.items()]
    donor_bottom_z = min(obj.data.vertices[index].co.z for index in head_loop)
    for index in donor_ids:
        point = obj.data.vertices[index].co
        closest = min(bottom_points, key=lambda item: (item[0].x - point.x) ** 2 + (item[0].y - point.y) ** 2)
        base_head, base_neck = closest[1]
        t = max(0.0, min(1.0, (point.z - donor_bottom_z) / WEIGHT_BLEND_HEIGHT))
        t = t * t * (3.0 - 2.0 * t)
        neck = base_neck * (1.0 - t)
        head = 1.0 - neck
        head_batches.setdefault(round(head, 4), []).append(index)
        if neck > 1e-7:
            neck_batches.setdefault(round(neck, 4), []).append(index)
    for weight, indices in head_batches.items():
        head_group.add(indices, weight, "REPLACE")
    for weight, indices in neck_batches.items():
        neck_group.add(indices, weight, "REPLACE")


def hand_region_metrics(obj, group_names):
    groups = {obj.vertex_groups[name].index for name in group_names if obj.vertex_groups.get(name)}
    if not groups:
        raise RuntimeError("No hand/finger groups were found on the pinned source")
    selected = {
        vertex.index
        for vertex in obj.data.vertices
        if any(item.group in groups and item.weight >= 0.02 for item in vertex.groups)
    }
    face_count = 0
    max_face_z = -math.inf
    for poly in obj.data.polygons:
        if sum(index in selected for index in poly.vertices) < 2:
            continue
        face_count += 1
        max_face_z = max(max_face_z, *(obj.data.vertices[index].co.z for index in poly.vertices))
    return {"vertices": len(selected), "faces": face_count, "max_face_z": max_face_z}


def ensure_material_contract(objects):
    for obj in objects:
        for material in obj.data.materials:
            if material is None or not material.use_nodes:
                continue
            principled = next((node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED"), None)
            if principled is None:
                continue
            emission = principled.inputs.get("Emission Color") or principled.inputs.get("Emission")
            if emission is not None and not any(link.to_node == principled and link.to_socket == emission for link in material.node_tree.links):
                emission.default_value = (0.0, 0.0, 0.0, 1.0)
            strength = principled.inputs.get("Emission Strength")
            if strength is not None:
                strength.default_value = 0.0
    for obj in objects:
        for material in obj.data.materials:
            if material is None or "sclera" not in material.name.lower():
                continue
            shader = next((node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED"), None)
            if shader is None:
                raise RuntimeError("The donor sclera material is not Principled PBR")
            color = shader.inputs["Base Color"].default_value
            if max(color[:3]) > 0.18 or shader.inputs["Roughness"].default_value < 0.2:
                raise RuntimeError(f"The donor sclera no longer meets the muted non-toy material contract: {material.name}")


def make_source_review_cameras(helper, scene):
    cameras = helper.setup_v6_review_cameras(scene)
    cameras["front"] = helper.make_review_camera(
        scene, "ShuraleIntegrationReviewFront", (0.0, 2.85, 2.12), (0.0, 0.0, 2.10), 0.94
    )
    cameras["profile"] = helper.make_review_camera(
        scene, "ShuraleIntegrationReviewProfile", (2.80, 0.0, 2.12), (0.0, 0.0, 2.10), 0.94
    )
    helper.REVIEW_CAMERAS.clear()
    helper.REVIEW_CAMERAS.update(cameras)
    return cameras


def main():
    if bpy.app.version_string != "4.5.12 LTS":
        raise RuntimeError(f"Expected pinned Blender 4.5.12 LTS, got {bpy.app.version_string}")
    if sha256(BASE_BLEND) != BASE_SHA256:
        raise RuntimeError("The pinned v6 source package SHA changed")
    if sha256(DONOR_BLEND) != DONOR_SHA256:
        raise RuntimeError("The approved refine-v3 donor SHA changed")
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    VIEWS_DIR.mkdir(parents=True, exist_ok=True)

    helper = load_export_helpers()
    progress("loaded existing v6 package helpers")
    base_manifest = json.loads(BASE_MANIFEST.read_text(encoding="utf-8"))
    base_verification = base_manifest["verification"]
    bpy.ops.wm.open_mainfile(filepath=str(BASE_BLEND))
    progress("opened the pinned v6 source package")
    scene = bpy.context.scene
    root = bpy.data.objects.get(ROOT_OBJECT)
    rig = bpy.data.objects.get(RIG_OBJECT)
    lod0 = bpy.data.objects.get(BASE_OBJECT)
    old_lod1 = bpy.data.objects.get(LOD1_OBJECT)
    branch = bpy.data.objects.get(BRANCH_OBJECT)
    if not all((root, rig, lod0, old_lod1, branch)):
        raise RuntimeError("Pinned v6 package is missing a required root, rig, LOD, or branch object")
    if len(rig.data.bones) != 53:
        raise RuntimeError(f"Pinned rig should have 53 bones, got {len(rig.data.bones)}")
    expected_actions = {"work", "noticed", "gesture", "speak", "yield", "step", "idle"}
    actual_actions = {action.name for action in bpy.data.actions}
    if actual_actions != expected_actions:
        raise RuntimeError(f"Pinned v6 action set changed: {sorted(actual_actions)}")
    rig_scale = float(rig.scale.x)
    if max(abs(float(value) - rig_scale) for value in rig.scale) > 1e-7 or rig_scale <= 0.0:
        raise RuntimeError(f"Pinned rig scale is not uniform positive: {tuple(rig.scale)}")
    body_surface_material = next(
        (material for material in lod0.data.materials if material and "surface v3" in material.name.lower()),
        None,
    )
    if body_surface_material is None or lod0.data.uv_layers.get("UVMap") is None:
        raise RuntimeError("Pinned v6 body lost its surface-v3 PBR material or UVMap")

    body_hand_groups = {
        group.name for group in lod0.vertex_groups
        if group.name in {"hand_l", "hand_r"}
        or group.name.startswith(("thumb_", "index_", "middle_", "ring_", "pinky_"))
    }
    hand_metrics_before = hand_region_metrics(lod0, body_hand_groups)
    if hand_metrics_before["max_face_z"] > BODY_CUT_Z + 1e-6:
        raise RuntimeError("The specified neck cut would remove or split hand/finger geometry")
    progress(f"confirmed hand/finger geometry is below the neck cut: {hand_metrics_before}")

    color_attr_white(lod0.data)
    progress("filled existing body Color vertices with white")
    set_marker(lod0.data, 0.0)
    progress("marked original vertices before the bisect")
    progress("bisecting the v6 body")
    clip_mesh_at_z(lod0, BODY_CUT_Z, keep_below=True)
    body_loops = boundary_loops(lod0.data)
    progress(f"cut the v6 body at its neck plane; boundary loops={[len(loop) for loop in body_loops]}")
    if len(body_loops) != 1:
        raise RuntimeError(f"The v6 neck cut should produce one closed contour, got {[len(loop) for loop in body_loops]}")
    body_loop = body_loops[0]
    body_loop_z = [lod0.data.vertices[index].co.z for index in body_loop]
    if not body_loop or max(abs(value - BODY_CUT_Z) for value in body_loop_z) > 2e-5:
        raise RuntimeError(f"The v6 neck contour no longer lies on the approved local cut plane: z={body_loop_z}")
    progress(f"verified the full body neck contour on local z={BODY_CUT_Z:.6f}: vertices={len(body_loop)}, perimeter={loop_perimeter_and_fractions(lod0.data, body_loop)[0]:.6f} m")

    with bpy.data.libraries.load(str(DONOR_BLEND), link=False) as (data_from, data_to):
        data_to.objects = list(data_from.objects)
    progress("loaded the approved refine-v3 donor")
    donor_meshes = [obj for obj in data_to.objects if obj is not None and obj.type == "MESH"]
    donor_head = next((obj for obj in donor_meshes if obj.name == DONOR_HEAD_OBJECT), None)
    if donor_head is None:
        raise RuntimeError(f"Approved donor is missing {DONOR_HEAD_OBJECT}")
    for obj in donor_meshes:
        scene.collection.objects.link(obj)
        obj.hide_render = False
        obj.hide_viewport = False
        obj.hide_set(False)
    bpy.context.view_layer.update()
    progress("updated the approved donor object transforms after linking")
    if not donor_head.data.color_attributes.get(COLOR_ATTR):
        raise RuntimeError("The approved donor lost its preserved point Color attribute")
    donor_source_triangles = helper.triangulated_count(donor_head.data)
    if donor_source_triangles < 6000:
        raise RuntimeError(f"Donor head geometry is unexpectedly incomplete: {donor_source_triangles} triangles")
    donor_source_edge_counts = edge_face_counts(donor_head.data)
    donor_source_edges = {tuple(sorted(edge.vertices)) for edge in donor_head.data.edges}
    if set(donor_source_edge_counts) != donor_source_edges or any(count != 2 for count in donor_source_edge_counts.values()):
        raise RuntimeError("The pinned donor head body is not a closed two-manifold before clipping")
    ensure_material_contract(donor_meshes)
    head_material = next(
        (material for material in donor_head.data.materials if material and "vertex color" in material.name.lower()),
        None,
    )
    if head_material is None:
        raise RuntimeError("The approved donor head material is missing")

    clip_mesh_at_z(donor_head, DONOR_CUT_Z, keep_below=False)
    donor_loops = boundary_loops(donor_head.data)
    progress(f"cut the donor cap; boundary loops={[len(loop) for loop in donor_loops]}")
    if not donor_loops:
        raise RuntimeError("The donor cut produced no neck contour")
    donor_loop_raw = max(donor_loops, key=len)
    additional_cut_loops = [loop for loop in donor_loops if loop is not donor_loop_raw]
    cut_cap_metrics = cap_additional_cut_contours(
        donor_head,
        additional_cut_loops,
        donor_head.data.materials.find(head_material.name),
        DONOR_CUT_Z,
        donor_loop_raw,
    )
    if additional_cut_loops:
        progress(f"capped the donor's additional cut contours in place: {cut_cap_metrics}")
    donor_loops_after_caps = boundary_loops(donor_head.data)
    if len(donor_loops_after_caps) != 1 or set(donor_loops_after_caps[0]) != set(donor_loop_raw):
        tiny_details = [
            tiny_boundary_evidence(donor_head.data, loop, donor_loop_raw)
            for loop in donor_loops_after_caps if len(loop) <= 12 and set(loop) != set(donor_loop_raw)
        ]
        progress(f"remaining donor contour geometry: {json.dumps(tiny_details, separators=(',', ':'))}")
        raise RuntimeError(f"After capping cut contours, one original donor neck loop should remain, got {[len(loop) for loop in donor_loops_after_caps]}")
    body_bounds = [
        [min(lod0.data.vertices[index].co[axis] for index in body_loop),
         max(lod0.data.vertices[index].co[axis] for index in body_loop)]
        for axis in (0, 1)
    ]
    donor_bounds = [
        [min(donor_head.data.vertices[index].co[axis] for index in donor_loop_raw),
         max(donor_head.data.vertices[index].co[axis] for index in donor_loop_raw)]
        for axis in (0, 1)
    ]
    body_center = [(bounds[0] + bounds[1]) * 0.5 for bounds in body_bounds]
    donor_center = [(bounds[0] + bounds[1]) * 0.5 for bounds in donor_bounds]
    body_width = body_bounds[0][1] - body_bounds[0][0]
    body_depth = body_bounds[1][1] - body_bounds[1][0]
    donor_raw_x_width = donor_bounds[0][1] - donor_bounds[0][0]
    donor_raw_y_width = donor_bounds[1][1] - donor_bounds[1][0]
    sx = body_depth * RING_FIT_FACTOR / donor_raw_x_width
    sy = body_width * RING_FIT_FACTOR / donor_raw_y_width
    max_raw_z = max(
        (obj.matrix_world @ vertex.co).z
        for obj in donor_meshes
        for vertex in obj.data.vertices
    )
    target_top_local_z = TARGET_ACTOR_HEIGHT_M / rig_scale
    sz = (target_top_local_z - (BODY_CUT_Z + TRANSITION_GAP)) / (max_raw_z - DONOR_CUT_Z)
    if sz <= 0.0:
        raise RuntimeError("The approved head cannot fit the actor-height envelope")
    tx = body_center[0] - sy * donor_center[1]
    ty = body_center[1] + sx * donor_center[0]
    tz = BODY_CUT_Z + TRANSITION_GAP - sz * DONOR_CUT_Z
    raw_to_body = Matrix(((0.0, sy, 0.0, tx), (-sx, 0.0, 0.0, ty), (0.0, 0.0, sz, tz), (0.0, 0.0, 0.0, 1.0)))
    target_matrix = raw_to_body

    for obj in donor_meshes:
        if obj == donor_head:
            source_to_raw = obj.matrix_world.copy()
        else:
            source_to_raw = obj.matrix_world.copy()
        obj.data.transform(target_matrix @ source_to_raw, shape_keys=False)
        obj.matrix_world = Matrix.Identity(4)
        obj.data.update()
        color = obj.data.color_attributes.get(COLOR_ATTR)
        if color is None:
            color_attr_white(obj.data)
        set_marker(obj.data, 1.0)
        head_group = obj.vertex_groups.get("head") or obj.vertex_groups.new(name="head")
        head_group.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
        if obj != donor_head:
            neck_group = obj.vertex_groups.get("neck_01") or obj.vertex_groups.new(name="neck_01")
            neck_group.add(list(range(len(obj.data.vertices))), 0.0, "REPLACE")
        # The mesh vertices are now in LOD0-local coordinates. Keep the same
        # object frame as the active LOD0 so Blender's join conversion cancels.
        obj.matrix_world = lod0.matrix_world.copy()

    authoring_collection = bpy.data.collections.new("Shurale_IntegrationV1_SourceAuthoring")
    scene.collection.children.link(authoring_collection)
    for obj in donor_meshes:
        for collection in list(obj.users_collection):
            collection.objects.unlink(obj)
        authoring_collection.objects.link(obj)

    donor_expected_material = head_material.name
    bpy.ops.object.select_all(action="DESELECT")
    lod0.select_set(True)
    for obj in donor_meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = lod0
    bpy.ops.object.join()
    progress("joined the fitted head and restrained eyes to the retained v6 skin")
    lod0 = bpy.data.objects[BASE_OBJECT]
    marker = lod0.data.attributes.get(MARKER_ATTR)
    if marker is None:
        raise RuntimeError("Joining the approved donor did not preserve graft vertex provenance")
    joined_loops = boundary_loops(lod0.data)
    progress(f"joined head/body contours: {[len(loop) for loop in joined_loops]}")
    if len(joined_loops) != 2:
        raise RuntimeError(f"Expected body and donor neck loops after graft join, found {[len(loop) for loop in joined_loops]}")
    body_loop_joined = min(joined_loops, key=lambda loop: abs(sum(lod0.data.vertices[index].co.z for index in loop) / len(loop) - BODY_CUT_Z))
    head_loop_joined = max(joined_loops, key=lambda loop: sum(lod0.data.vertices[index].co.z for index in loop) / len(loop))
    if len(body_loop_joined) != len(body_loop) or min(lod0.data.vertices[index].co.z for index in head_loop_joined) < BODY_CUT_Z + TRANSITION_GAP - 2e-5:
        raise RuntimeError("The two real neck transition rings are not in their expected positions")
    if not all(marker.data[index].value < 0.5 for index in body_loop_joined):
        raise RuntimeError("The original body neck ring was not preserved")
    if not all(marker.data[index].value > 0.5 for index in head_loop_joined):
        raise RuntimeError("The donor neck ring was not preserved")
    set_graft_weights(lod0, body_loop_joined, head_loop_joined, marker)
    progress("assigned native head/neck weights to the graft")
    head_material_index = lod0.data.materials.find(donor_expected_material)
    if head_material_index < 0:
        raise RuntimeError(f"Donor head material was not retained after joining: {donor_expected_material}")
    body_point_colors = point_color_values(lod0.data, COLOR_ATTR)
    body_white_color_vertices = sum(
        1 for index, color in enumerate(body_point_colors)
        if marker.data[index].value < 0.5 and min(color[:3]) >= 0.999
    )
    donor_point_colors = {
        index: body_point_colors[index]
        for index in head_loop_joined
    }
    convert_color_to_corner(lod0.data, COLOR_ATTR)
    sample_body_albedo = body_albedo_sampler(body_surface_material, helper.V6_ALBEDO_NAME)
    alignment_error = add_bridge(
        lod0,
        body_loop_joined,
        head_loop_joined,
        head_material_index,
        sample_body_albedo,
        donor_point_colors,
    )
    marker = lod0.data.attributes.get(MARKER_ATTR)
    if marker is None:
        raise RuntimeError("The graft provenance marker vanished while building the transition")
    lod0.data.attributes.remove(marker)

    final_loops = boundary_loops(lod0.data)
    if final_loops:
        raise RuntimeError(f"Head graft is not watertight: boundary loops remain {[len(loop) for loop in final_loops]}")
    final_edge_counts = edge_face_counts(lod0.data)
    nonmanifold_edges = [edge for edge, count in final_edge_counts.items() if count != 2]
    if nonmanifold_edges:
        raise RuntimeError(f"Head graft produced {len(nonmanifold_edges)} boundary/nonmanifold edges")
    if lod0.data.color_attributes.get(COLOR_ATTR) is None:
        raise RuntimeError("The joined skin no longer has a point Color attribute")
    hand_metrics_after = hand_region_metrics(lod0, body_hand_groups)
    if hand_metrics_after != hand_metrics_before:
        raise RuntimeError(f"The source head crop changed the hand/finger region: before={hand_metrics_before}, after={hand_metrics_after}")

    old_lod1_mesh = old_lod1.data
    bpy.data.objects.remove(old_lod1, do_unlink=True)
    if old_lod1_mesh.users == 0:
        bpy.data.meshes.remove(old_lod1_mesh)
    runtime_collection = bpy.data.collections.new("Shurale_Runtime_Visual")
    scene.collection.children.link(runtime_collection)
    runtime_collection.objects.link(lod0)
    bone_names = set(rig.data.bones.keys())
    weight0 = helper.prune_weights(lod0, bone_names)
    progress("pruned and normalized LOD0 weights")
    lod1, weight1 = helper.make_lod1(lod0, rig, runtime_collection, bone_names)
    progress("built LOD1 from the grafted LOD0 using the existing v6 helper")
    lod1_validation, repaired_weight1 = validate_lod1_before_export(lod1, helper, bone_names)
    if repaired_weight1 is not None:
        weight1 = repaired_weight1
    lod_metrics = {
        BASE_OBJECT: helper.triangulated_count(lod0.data),
        LOD1_OBJECT: helper.triangulated_count(lod1.data),
    }
    if lod_metrics[BASE_OBJECT] > 27000 or lod_metrics[BASE_OBJECT] < 25000:
        raise RuntimeError(f"The grafted LOD0 no longer fits the accepted local triangle budget: {lod_metrics[BASE_OBJECT]}")
    weight_info = {BASE_OBJECT: weight0, LOD1_OBJECT: weight1}
    if any(info["max_influences"] > 4 or not info["normalized"] for info in weight_info.values()):
        raise RuntimeError("A grafted LOD has invalid skin influence counts or normalization")
    for name, info in weight_info.items():
        if "jaw" in info["used_bones"]:
            raise RuntimeError(f"Unexpected jaw bone weight found in {name}")
    rig.animation_data.action = bpy.data.actions["work"]
    scene.frame_set(15)
    bpy.context.view_layer.update()
    bounds = helper.matrix_bounds(lod0)
    height = bounds[1][2] - bounds[0][2]
    if bounds[0][2] < -0.002 or not 2.32 <= height <= 2.48:
        raise RuntimeError(f"The grafted actor left its accepted height/origin envelope: bounds={bounds}, height={height:.4f}")
    root["bounds_min"] = [float(value) for value in bounds[0]]
    root["bounds_max"] = [float(value) for value in bounds[1]]
    lod0["head_graft_source"] = DONOR_BLEND.relative_to(PROJECT_ROOT).as_posix()
    lod0["head_graft_cut_z_local_m"] = BODY_CUT_Z
    lod0["head_graft_transition_gap_local_m"] = TRANSITION_GAP
    lod0["head_graft_color_attribute"] = COLOR_ATTR
    lod0["head_graft_bridge_alignment_error_m2"] = float(alignment_error)

    cameras = make_source_review_cameras(helper, scene)
    lod1.hide_render = True
    lod1.hide_viewport = True
    render_specs = [
        ("work", 15, "three_quarter", "full-three-quarter.png"),
        ("work", 15, "front", "close-front.png"),
        ("work", 15, "profile", "close-profile.png"),
        ("work", 15, "full", "work-full.png"),
        ("noticed", 18, "full", "noticed-full.png"),
    ]
    for action_name, frame, camera_name, filename in render_specs:
        progress(f"rendering {filename}")
        helper.render_frame(scene, rig, action_name, frame, VIEWS_DIR / filename, camera_name)
    rig.animation_data.action = bpy.data.actions["work"]
    scene.frame_set(15)
    bpy.context.view_layer.update()

    helper.ensure_object_mode()
    bpy.ops.object.select_all(action="DESELECT")
    lod1.hide_render = False
    lod1.hide_viewport = False
    for obj in (root, rig, lod0, lod1, branch):
        obj.hide_select = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    export_input_metrics = {
        obj.name: inspect_export_transform_inputs(obj, rig)
        for obj in (lod0, lod1)
    }
    bpy.ops.export_scene.gltf(
        filepath=str(GLB_PATH),
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=False,
        export_materials="EXPORT",
        export_cameras=False,
        export_lights=False,
        export_animations=True,
        export_animation_mode="ACTIONS",
        export_nla_strips=False,
        export_skins=True,
    )
    progress("exported the source-stage GLB")
    bpy.ops.object.select_all(action="DESELECT")
    lod1.hide_render = True
    lod1.hide_viewport = True
    scene.camera = cameras["full"]
    rig.animation_data.action = bpy.data.actions["work"]
    scene.frame_set(15)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_PATH), compress=True)

    actions = {name: tuple(bpy.data.actions[name].frame_range) for name in sorted(expected_actions)}
    source_metrics = helper.verify_glb(
        GLB_PATH,
        lod_metrics,
        root,
        rig,
        actions,
        rig_scale,
        base_verification["working_pose_bake_max_matrix_error"],
        base_verification["branch_reparent_max_matrix_error"],
        base_verification["branch_working_pose"],
        weight_info,
        base_verification["working_pose_channels"],
    )
    float_accessor_metrics = verify_float_accessors(helper, GLB_PATH)
    if source_metrics["node_names"] != base_verification["node_names"]:
        raise RuntimeError("The graft changed the exported node hierarchy")
    if source_metrics["animation_names"] != sorted(expected_actions) or source_metrics["joint_count"] != 53:
        raise RuntimeError("The graft changed the frozen animation or rig contract")

    manifest = {
        "schema": "urman.asset_candidate.v1",
        "asset_id": "photoworld.w01.shurale",
        "version": "shurale_v1_source_stage_integration_v1",
        "status": "single source-stage head-graft candidate; art/native integration review remains open; do not promote to runtime",
        "source": {
            "input_blend": BASE_BLEND.relative_to(PROJECT_ROOT).as_posix(),
            "input_blend_sha256": sha256(BASE_BLEND),
            "approved_head_blend": DONOR_BLEND.relative_to(PROJECT_ROOT).as_posix(),
            "approved_head_blend_sha256": sha256(DONOR_BLEND),
            "base_manifest": BASE_MANIFEST.relative_to(PROJECT_ROOT).as_posix(),
            "base_geometry_blend": base_manifest.get("source", {}).get("base_geometry_blend"),
            "base_geometry_blend_sha256": base_manifest.get("source", {}).get("base_geometry_blend_sha256"),
            "surface_material_blend": base_manifest.get("source", {}).get("surface_material_blend"),
            "surface_material_blend_sha256": base_manifest.get("source", {}).get("surface_material_blend_sha256"),
            "authoring": "A single approved refine-v3 head and its restrained PBR eyes are fitted to the actual 50-vertex v6 neck contour. Existing body/hand geometry below the neck cut, rig, branch, actions and transforms are retained. No external villain or reference image is copied.",
            "external_rights_or_art_acceptance": "pending; this source candidate is not final art acceptance",
        },
        "runtime_contract": base_manifest["runtime_contract"],
        "geometry": {
            "lod_triangles": lod_metrics,
            "native_bone_count": len(rig.data.bones),
            "maximum_skin_influences": 4,
            "weights_normalized": True,
            "weight_histograms": {name: info["histogram"] for name, info in weight_info.items()},
            "head_color_attribute": COLOR_ATTR,
            "white_base_body_color_vertices": body_white_color_vertices,
            "donor_head_source_triangles_before_cut": donor_source_triangles,
            "donor_additional_cut_contours_capped": cut_cap_metrics,
            "body_neck_ring_vertices": len(body_loop),
            "donor_neck_ring_vertices": len(head_loop_joined),
            "bridge_material": donor_expected_material,
            "bridge_uv_layer": "UVMap",
            "bridge_color_transfer": "bridge-only CORNER Color interpolates from the exact frozen v6 albedo samples at retained body-ring UVs to the donor's preserved Color POINT samples at the donor ring; donor geometry/colors and original body UV/PBR texture/hands are unchanged",
            "body_cut_z_lod_local_m": BODY_CUT_Z,
            "transition_gap_lod_local_m": TRANSITION_GAP,
            "ring_fit_factor": RING_FIT_FACTOR,
            "vertical_scale": sz,
            "source_to_lod_local_transform": [list(row) for row in target_matrix],
            "hands_fingers_geometry_preserved": True,
        },
        "verification": {
            **source_metrics,
            "topology": {
                "remaining_boundary_loops": len(final_loops),
                "nonmanifold_edges": 0,
                "body_hand_finger_faces_preserved": hand_metrics_before["faces"],
                "donor_to_body_ring_alignment_error_m2": float(alignment_error),
            },
            "actor_height_m": height,
            "actor_bounds_m": {"min": list(bounds[0]), "max": list(bounds[1])},
            "head_to_neck_weights": "New donor vertices use only the native head and neck_01 groups; the neck contribution follows nearest original neck-ring weights and fades smoothly over the first 0.065 local metres.",
            "material_contract": "The donor's original Color samples are retained as CORNER values equivalent to source POINT values; only new bridge corners interpolate from frozen v6 albedo to donor Color under the existing non-emissive donor head material; frozen v6 body UV/PBR texture and hands remain unchanged.",
            "lod1_mesh_validation": lod1_validation,
            "glb_float_accessor_validation": float_accessor_metrics,
            "export_matrix_vector_inputs": export_input_metrics,
        },
        "source_blend": BLEND_PATH.relative_to(PROJECT_ROOT).as_posix(),
        "source_stage_glb": GLB_PATH.relative_to(PROJECT_ROOT).as_posix(),
        "offline_views": [(VIEWS_DIR / filename).relative_to(PROJECT_ROOT).as_posix() for _, _, _, filename in render_specs],
        "candidate_review": "One coherent source candidate for root visual inspection only. The existing noncombat D06 to physical bag to D07 route remains the gameplay contract; art approval and native runtime integration are separate gates.",
    }
    manifest["runtime_contract"] = dict(manifest["runtime_contract"])
    manifest["runtime_contract"]["source_stage_glb"] = GLB_PATH.relative_to(PROJECT_ROOT).as_posix()
    MANIFEST_PATH.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(json.dumps({
        "blend": str(BLEND_PATH),
        "glb": str(GLB_PATH),
        "manifest": str(MANIFEST_PATH),
        "views": [str(VIEWS_DIR / item[3]) for item in render_specs],
        "lod_triangles": lod_metrics,
        "actor_height_m": height,
        "body_ring_vertices": len(body_loop),
        "donor_ring_vertices": len(head_loop_joined),
        "hand_faces_preserved": hand_metrics_before["faces"],
        "weight_limits": {name: {"max_influences": value["max_influences"], "max_sum_error": value["max_sum_error"]} for name, value in weight_info.items()},
        "glb_sha256": source_metrics["sha256"],
    }, indent=2))


if __name__ == "__main__":
    main()
