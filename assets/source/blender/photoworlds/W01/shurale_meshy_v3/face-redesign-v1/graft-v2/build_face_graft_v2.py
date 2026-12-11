"""Build one closed donor head/upper-neck graft on the frozen Shurale actor."""

from collections import defaultdict
from datetime import datetime, timezone
from hashlib import sha256
import json
import math
from pathlib import Path
import importlib.util
import shutil
import sys
import warnings

import bpy
import bmesh
from mathutils import Vector


OUT = Path(__file__).resolve().parent
FACE = OUT.parent
BASE = FACE.parent
PROJECT = next(path for path in OUT.parents if (path / "game").is_dir())
TARGET = BASE / "runtime-motion" / "shurale_meshy_v3_motion_candidate.glb"
DONOR = FACE / "meshy71-face-redesign-remesh-100k.glb"
PBR_SOURCE = BASE / "pbr-v1" / "shurale-meshy-v3-motion-pbr-v1.glb"
TARGET_SHA = "a26f4f786484f2946e6ed47b1bef30003487cb40e0c02cc8abb8480932ea49bb"
DONOR_SHA = "a7f3dc948440a6169d4c223201882cce6e3084b3ff1546e54fcaf3735102e162"
PBR_SHA = "fb972143a1f7c2a364a92fd0182001a00b6b7a3ab4016fc2aec82784045a9f10"
OUT_GLB = OUT / "shurale-meshy-v3-face-graft-v2.glb"
OUT_BLEND = OUT / "shurale-meshy-v3-face-graft-v2.blend"
OUT_MANIFEST = OUT / "manifest.json"
VIEWS = OUT / "views"
VIEWS.mkdir(exist_ok=True)

ROOT_NAME = "ShuraleRoot"
RIG_NAME = "ShuraleRig"
LOD0_NAME = "ShuraleBody_LOD0"
LOD1_NAME = "ShuraleBody_LOD1"
BRANCH_NAME = "ShuraleWorkBranch"
DONOR_NAME = "output_unwrapped"
DONOR_CUT_Z = -0.10
TARGET_CUT_LOCAL_Z = None
NECK_GAP_WORLD_M = 0.012
NECK_BLEND_WORLD_M = 0.075
LOOP_TOL = 2e-5


def helper_module():
    path = FACE / "fit-v1" / "fit_shurale_face_v1.py"
    spec = importlib.util.spec_from_file_location("frozen_face_fit_helpers", path)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Could not load existing production helper module: {path}")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


H = helper_module()


def pin(path, expected):
    actual = H.file_sha256(path)
    if actual != expected:
        raise RuntimeError(f"Pinned input hash mismatch: {path}: {actual}")
    return actual


def finite_vec(vector):
    return all(math.isfinite(float(value)) for value in vector)


def smoothstep(value):
    value = min(1.0, max(0.0, float(value)))
    return value * value * (3.0 - 2.0 * value)


def cut_mesh(mesh, z, keep_below):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    bmesh.ops.bisect_plane(
        bm,
        geom=list(bm.verts) + list(bm.edges) + list(bm.faces),
        dist=1e-6,
        plane_co=Vector((0.0, 0.0, z)),
        plane_no=Vector((0.0, 0.0, 1.0)),
        clear_inner=False,
        clear_outer=False,
    )
    discard = [face for face in bm.faces
               if (sum(vertex.co.z for vertex in face.verts) / len(face.verts) > z + 1e-7)
               == keep_below]
    bmesh.ops.delete(bm, geom=discard, context="FACES_ONLY")
    loose_edges = [edge for edge in bm.edges if not edge.link_faces]
    if loose_edges:
        bmesh.ops.delete(bm, geom=loose_edges, context="EDGES")
    loose_verts = [vertex for vertex in bm.verts if not vertex.link_edges]
    if loose_verts:
        bmesh.ops.delete(bm, geom=loose_verts, context="VERTS")
    bm.normal_update()
    return bm


def weld_plane_vertices_preserving_weights(bm, z, tolerance=1e-6):
    vertices = [vertex for vertex in bm.verts if abs(vertex.co.z - z) <= LOOP_TOL]
    parent = list(range(len(vertices)))
    deform = bm.verts.layers.deform.active

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    def unite(left, right):
        left_root, right_root = find(left), find(right)
        if left_root != right_root:
            parent[right_root] = left_root

    cells = defaultdict(list)
    for index, vertex in enumerate(vertices):
        cell = tuple(math.floor(float(value) / tolerance) for value in vertex.co)
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for dz in (-1, 0, 1):
                    for other in cells[(cell[0] + dx, cell[1] + dy, cell[2] + dz)]:
                        if (vertex.co - vertices[other].co).length <= tolerance:
                            unite(index, other)
        cells[cell].append(index)
    groups = defaultdict(list)
    for index in range(len(vertices)):
        groups[find(index)].append(vertices[index])
    duplicated = [group for group in groups.values() if len(group) > 1]
    for group in duplicated:
        if deform is None:
            continue
        baseline = {int(key): float(value) for key, value in group[0][deform].items()}
        for vertex in group[1:]:
            weights = {int(key): float(value) for key, value in vertex[deform].items()}
            if set(weights) != set(baseline) or any(abs(weights[key] - baseline[key]) > 1e-6 for key in baseline):
                raise RuntimeError(
                    "Coincident target cut vertices carry different skin weights; refusing a seam weld"
                )
    if duplicated:
        bmesh.ops.remove_doubles(bm, verts=vertices, dist=tolerance)
    removed = sum(len(group) - 1 for group in duplicated)
    return {"plane_vertices_before": len(vertices), "coincident_groups": len(duplicated),
            "duplicate_vertices_welded": removed, "skin_weights_equal_within_1e-6": True}


def perimeter(vertices):
    return sum((vertices[(index + 1) % len(vertices)].co - vertex.co).length
               for index, vertex in enumerate(vertices))


def signed_area(vertices):
    return 0.5 * sum(
        vertex.co.x * vertices[(index + 1) % len(vertices)].co.y
        - vertices[(index + 1) % len(vertices)].co.x * vertex.co.y
        for index, vertex in enumerate(vertices)
    )


def contours_at_plane(bm, z):
    edges = [edge for edge in bm.edges
             if len(edge.link_faces) == 1
             and abs(edge.verts[0].co.z - z) <= LOOP_TOL
             and abs(edge.verts[1].co.z - z) <= LOOP_TOL]
    adjacency = defaultdict(list)
    for edge in edges:
        for vertex in edge.verts:
            adjacency[vertex].append(edge)
    unused = set(edges)
    loops = []
    limit = len(edges) + 1
    while unused:
        edge = min(unused, key=lambda item: item.index)
        start = edge.verts[0]
        previous = start
        current = edge.other_vert(start)
        path = [start]
        unused.remove(edge)
        steps = 0
        closed = False
        while steps < limit:
            steps += 1
            if current == start:
                closed = len(path) >= 3
                break
            path.append(current)
            candidates = [candidate for candidate in adjacency[current]
                          if candidate in unused]
            if not candidates:
                break
            incoming = (current.co - previous.co).normalized()
            candidate = max(
                candidates,
                key=lambda item: incoming.dot((item.other_vert(current).co - current.co).normalized()),
            )
            unused.remove(candidate)
            following = candidate.other_vert(current)
            previous, current = current, following
        if not closed:
            path_points = [tuple(round(float(value), 7) for value in vertex.co) for vertex in path]
            raise RuntimeError(
                f"Open or over-branched cut contour at local z={z:.6f}; "
                f"walked={len(path)}, consumed_edges={len(edges) - len(unused)}, "
                f"edges={len(edges)}, remaining={len(unused)}, path={path_points}, "
                f"path_degrees={[len(adjacency[vertex]) for vertex in path]}"
            )
        if signed_area(path) < 0.0:
            path.reverse()
        loops.append(path)
    return edges, sorted(loops, key=perimeter, reverse=True)


def loop_record(vertices):
    xs = [float(vertex.co.x) for vertex in vertices]
    ys = [float(vertex.co.y) for vertex in vertices]
    zs = [float(vertex.co.z) for vertex in vertices]
    return {
        "vertices": len(vertices),
        "perimeter": perimeter(vertices),
        "center": [sum(xs) / len(xs), sum(ys) / len(ys), sum(zs) / len(zs)],
        "dimensions": [max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs)],
        "signed_xy_area": signed_area(vertices),
    }


def cap_small_contours(bm, contours, main_perimeter):
    small = [loop for loop in contours[1:] if perimeter(loop) < main_perimeter * 0.5]
    large = [loop for loop in contours[1:] if perimeter(loop) >= main_perimeter * 0.5]
    if large:
        raise RuntimeError(
            "Cut produced more than one substantial contour: "
            + str([round(perimeter(loop), 5) for loop in [contours[0]] + large])
        )
    edge_map = {frozenset(edge.verts): edge for edge in bm.edges}
    for loop in small:
        edges = [edge_map[frozenset((loop[index], loop[(index + 1) % len(loop)]))]
                 for index in range(len(loop))]
        bmesh.ops.holes_fill(bm, edges=edges, sides=0)
    return len(small)


def mesh_signature(mesh, uv_name):
    uv = mesh.uv_layers.get(uv_name)
    if uv is None:
        raise RuntimeError(f"Missing required UV layer {uv_name}")
    records = defaultdict(list)
    for polygon in mesh.polygons:
        if len(polygon.vertices) != 3:
            continue
        coords = []
        for loop_index, vertex_index in zip(polygon.loop_indices, polygon.vertices):
            vertex = mesh.vertices[vertex_index]
            uv_value = uv.data[loop_index].uv
            coords.append((tuple(round(float(v), 6) for v in vertex.co),
                           tuple(round(float(v), 6) for v in uv_value)))
        key = tuple(sorted((item[0], item[1]) for item in coords))
        records[key].append((polygon.material_index, polygon.use_smooth))
    return records


def corner_normal_map(mesh, uv_name, min_z):
    uv = mesh.uv_layers.get(uv_name)
    records = defaultdict(list)
    if uv is None:
        return records
    for polygon in mesh.polygons:
        if len(polygon.vertices) != 3:
            continue
        if sum(mesh.vertices[index].co.z for index in polygon.vertices) / 3.0 < min_z:
            continue
        by_corner = {}
        for loop_index, vertex_index in zip(polygon.loop_indices, polygon.vertices):
            vertex = mesh.vertices[vertex_index]
            key = (tuple(round(float(v), 6) for v in vertex.co),
                   tuple(round(float(v), 6) for v in uv.data[loop_index].uv))
            by_corner[key] = Vector(mesh.loops[loop_index].normal)
        key = tuple(sorted(by_corner))
        records[key].append(by_corner)
    return records


def uv_edges_for_loop(bm, loop_vertices, uv_layer):
    edge_map = {frozenset(edge.verts): edge for edge in bm.edges}
    segment_uvs = []
    lengths = []
    for index, vertex in enumerate(loop_vertices):
        following = loop_vertices[(index + 1) % len(loop_vertices)]
        edge = edge_map.get(frozenset((vertex, following)))
        if edge is None or len(edge.link_loops) != 1:
            raise RuntimeError("Donor cut ring edge lost its single adjacent surface face")
        face_loop = edge.link_loops[0]
        uv_by_vertex = {
            face_loop.vert: face_loop[uv_layer].uv.copy(),
            face_loop.link_loop_next.vert: face_loop.link_loop_next[uv_layer].uv.copy(),
        }
        segment_uvs.append((uv_by_vertex.get(vertex), uv_by_vertex.get(following)))
        lengths.append((following.co - vertex.co).length)
    if any(pair[0] is None or pair[1] is None for pair in segment_uvs):
        raise RuntimeError("Could not read donor UVs along the cut contour")
    total = sum(lengths)
    cumulative = [0.0]
    for length in lengths:
        cumulative.append(cumulative[-1] + length / total)

    def uv_at(fraction):
        fraction = fraction % 1.0
        index = min(len(lengths) - 1, max(0, next(
            (i for i in range(len(lengths)) if cumulative[i + 1] >= fraction - 1e-12),
            len(lengths) - 1,
        )))
        a, b = segment_uvs[index]
        delta = b - a
        for axis in range(2):
            if abs(delta[axis]) > 0.5:
                b[axis] -= round(delta[axis])
        t = (fraction - cumulative[index]) / max(cumulative[index + 1] - cumulative[index], 1e-12)
        return a.lerp(b, min(1.0, max(0.0, t)))

    return cumulative, uv_at


def make_bridge(bm, lower, upper, donor_uv_layer, donor_material_index):
    n, m = len(lower), len(upper)
    a_perim = [0.0]
    b_perim = [0.0]
    for loop, cumulative in ((lower, a_perim), (upper, b_perim)):
        for index, vertex in enumerate(loop):
            following = loop[(index + 1) % len(loop)]
            cumulative.append(cumulative[-1] + (following.co - vertex.co).length)
        total = cumulative[-1]
        for index in range(1, len(cumulative)):
            cumulative[index] /= total
    # Start both rings at the closest XY pair; their winding is already CCW.
    start_i, start_j = min(
        ((i, j) for i in range(n) for j in range(m)),
        key=lambda pair: (lower[pair[0]].co.xy - upper[pair[1]].co.xy).length_squared,
    )
    lower = lower[start_i:] + lower[:start_i]
    upper = upper[start_j:] + upper[:start_j]
    # Rotate normalized arc-length tables to the selected start indices.
    def rotated_cumulative(values, start, count):
        lengths = [values[i + 1] - values[i] for i in range(count)]
        order = lengths[start:] + lengths[:start]
        result = [0.0]
        for length in order:
            result.append(result[-1] + length)
        result[-1] = 1.0
        return result
    a_perim = rotated_cumulative(a_perim, start_i, n)
    b_perim = rotated_cumulative(b_perim, start_j, m)
    donor_cum, donor_uv_at = uv_edges_for_loop(bm, upper, donor_uv_layer)
    # UV sequence is recomputed on the rotated donor ring; target points sample that same perimeter.
    target_t = a_perim[:-1]
    donor_t = b_perim[:-1]
    i = j = 0
    created = 0
    steps = 0
    while i < n or j < m:
        steps += 1
        if steps > n + m + 1:
            raise RuntimeError("Neck bridge zipper exceeded its bounded n+m step count")
        ta = a_perim[i + 1] if i < n else float("inf")
        tb = b_perim[j + 1] if j < m else float("inf")
        ai = lower[i % n]
        bj = upper[j % m]
        if ta <= tb:
            an = lower[(i + 1) % n]
            face_verts = (ai, an, bj)
            i += 1
        else:
            bn = upper[(j + 1) % m]
            face_verts = (ai, bn, bj)
            j += 1
        try:
            face = bm.faces.new(face_verts)
        except ValueError as exc:
            raise RuntimeError(f"Neck bridge generated a duplicate/degenerate face: {exc}") from exc
        face.material_index = donor_material_index
        face.smooth = True
        for loop in face.loops:
            if loop.vert in lower:
                ai_index = lower.index(loop.vert)
                loop[donor_uv_layer].uv = donor_uv_at(target_t[ai_index])
            else:
                bj_index = upper.index(loop.vert)
                loop[donor_uv_layer].uv = donor_uv_at(donor_t[bj_index])
        created += 1
    return created, {"lower_vertices": n, "upper_vertices": m, "triangles": created}


def import_body_material(target_body, keep_objects):
    existing_actions = {action.as_pointer() for action in bpy.data.actions}
    bpy.ops.import_scene.gltf(filepath=str(PBR_SOURCE))
    imported = [obj for obj in bpy.context.scene.objects if obj not in keep_objects]
    source_body = next((obj for obj in imported if obj.type == "MESH"
                        and obj.name.startswith(LOD0_NAME) and obj.data.materials), None)
    if source_body is None:
        raise RuntimeError("Validated PBR source did not import a material-bearing LOD0")
    source_material = source_body.data.materials[0]
    if source_material is None:
        raise RuntimeError("Validated PBR LOD0 material slot is empty")
    material = source_material.copy()
    material.name = "Shurale validated body PBR | frozen LOD0 UV"
    images = set()
    for node in material.node_tree.nodes if material.node_tree else []:
        if node.type == "TEX_IMAGE" and node.image:
            images.add(node.image)
    for image in images:
        if image.source == "FILE" and image.packed_file is None:
            image.pack()
    for obj in imported:
        if obj.name in bpy.data.objects:
            bpy.data.objects.remove(obj, do_unlink=True)
    imported_actions = [action for action in bpy.data.actions
                        if action.as_pointer() not in existing_actions]
    for action in imported_actions:
        bpy.data.actions.remove(action)
    if target_body.data.materials:
        target_body.data.materials.clear()
    target_body.data.materials.append(material)
    for polygon in target_body.data.polygons:
        polygon.material_index = 0
    return material, len(images), len(imported_actions)


def evaluated_material_points(body, material_name):
    material_index = next((index for index, material in enumerate(body.data.materials)
                           if material and material.name == material_name), None)
    if material_index is None:
        raise RuntimeError(f"Re-imported LOD0 has no graft material slot {material_name}")
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = body.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    try:
        vertex_indices = {index for polygon in mesh.polygons
                          if polygon.material_index == material_index
                          for index in polygon.vertices}
        if not vertex_indices:
            raise RuntimeError("Re-imported graft material has no visible surface triangles")
        return [evaluated.matrix_world @ mesh.vertices[index].co for index in vertex_indices]
    finally:
        evaluated.to_mesh_clear()


def render_graft_candidate(path, views_dir, donor_material_name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    scene = bpy.context.scene
    body = bpy.data.objects.get(LOD0_NAME)
    lod1 = bpy.data.objects.get(LOD1_NAME)
    armature = bpy.data.objects.get(RIG_NAME)
    branch = bpy.data.objects.get(BRANCH_NAME)
    if any(obj is None for obj in (body, lod1, armature, branch)):
        raise RuntimeError("Re-imported graft misses the frozen rig/body/LOD/branch")
    if len(armature.data.bones) != 66 or branch.parent_type != "BONE" or branch.parent_bone != "mixamorig:LeftHand":
        raise RuntimeError("Re-imported graft changed the frozen rig or branch attachment")
    lod1.hide_render = True
    lod1.hide_viewport = True
    actions = {action.name: action for action in bpy.data.actions}
    if set(actions) & {"work", "noticed", "gesture", "speak", "yield", "step", "idle"} != {
            "work", "noticed", "gesture", "speak", "yield", "step", "idle"}:
        raise RuntimeError(f"Re-imported graft lost a required action: {sorted(actions)}")
    H.clear_pose_for_rest(armature, scene)
    bpy.context.view_layer.update()
    face_points = evaluated_material_points(body, donor_material_name)
    minimum = Vector(min(point[index] for point in face_points) for index in range(3))
    maximum = Vector(max(point[index] for point in face_points) for index in range(3))
    face_pivot = armature.matrix_world @ armature.data.bones["mixamorig:Head"].head_local
    center = (minimum + maximum) * 0.5
    ortho = max(float(maximum.z - minimum.z) * 1.35,
                float(maximum.x - minimum.x) * 1.12,
                float(maximum.y - minimum.y) * 1.12, 0.46)

    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.render.resolution_percentage = 100
    scene.render.fps = 30
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = 0.0
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    H.add_review_lights(scene, Vector((0.0, 0.0, 1.15)))
    camera = H.create_camera(scene, center, (0.0, 1.0, 0.0), ortho, (1400, 1200))
    scene.render.filepath = str(views_dir / "face-pbr-close.png")
    bpy.ops.render.render(write_still=True)
    pbr_record = {
        "path": "views/face-pbr-close.png",
        "sha256": H.file_sha256(views_dir / "face-pbr-close.png"),
        "resolution": [1400, 1200],
        "camera_target_world_m": H.vec3(center),
        "ortho_scale": ortho,
        "review_material_method": "re-imported candidate PBR slots; no material override",
    }


    clay = bpy.data.materials.new("REVIEW ONLY | graft medium-gray direct-slot clay")
    clay.use_nodes = True
    clay_bsdf = clay.node_tree.nodes.get("Principled BSDF")
    clay_bsdf.inputs["Base Color"].default_value = (0.36, 0.37, 0.38, 1.0)
    clay_bsdf.inputs["Roughness"].default_value = 0.88
    for mesh_object in (obj for obj in scene.objects if obj.type == "MESH"):
        mesh_object.data.materials.clear()
        mesh_object.data.materials.append(clay)
        for polygon in mesh_object.data.polygons:
            polygon.material_index = 0
    scene.render.filepath = str(views_dir / "face-neutral-close.png")
    bpy.ops.render.render(write_still=True)
    neutral_record = {
        "path": "views/face-neutral-close.png",
        "sha256": H.file_sha256(views_dir / "face-neutral-close.png"),
        "resolution": [1400, 1200],
        "camera_target_world_m": H.vec3(center),
        "ortho_scale": ortho,
        "review_material_method": "temporary direct material-slot replacement; no scene save or GLB export",
    }

    scene.render.resolution_x, scene.render.resolution_y = (1100, 1500)
    camera.data.ortho_scale = 2.95
    full_target = Vector((0.0, 0.0, 1.19))
    camera.location = full_target + H.FULL_DIRECTION * 6.0
    camera.rotation_euler = (-H.FULL_DIRECTION).to_track_quat("-Z", "Y").to_euler()
    pose_views = {}
    for clip, frame, filename in (("noticed", 18, "noticed-full.png"),
                                  ("work", 15, "work-hold-full.png")):
        record = H.evaluated_actor_record(body, armature, branch, frame, actions[clip])
        scene.render.filepath = str(views_dir / filename)
        bpy.ops.render.render(write_still=True)
        record.update({
            "path": f"views/{filename}",
            "sha256": H.file_sha256(views_dir / filename),
            "resolution": [1100, 1500],
            "review_material_method": "temporary direct material-slot replacement; no scene save or GLB export",
        })
        pose_views[clip] = record

    return {
        "armature": armature.name,
        "bone_count": len(armature.data.bones),
        "mesh_objects": sorted(obj.name for obj in scene.objects if obj.type == "MESH"),
        "branch_parent_type": branch.parent_type,
        "branch_parent_bone": branch.parent_bone,
        "head_material_bounds_world_m": {"minimum": H.vec3(minimum), "maximum": H.vec3(maximum)},
        "head_bone_head_world_m": H.vec3(face_pivot),
        "head_bounds_center_to_pivot_m": float((center - face_pivot).length),
        "head_neutral_view": neutral_record,
        "head_pbr_view": pbr_record,
        "pose_views": pose_views,
    }


def preserve_previous_candidate():
    if not OUT_MANIFEST.is_file():
        return []
    previous = json.loads(OUT_MANIFEST.read_text(encoding="utf-8"))
    history = previous.get("history", [])
    archive = OUT / "history" / "pre-neckfit-v2"
    if archive.exists():
        return history
    if not OUT_GLB.is_file() or not OUT_BLEND.is_file() or not VIEWS.is_dir():
        return history
    archive.mkdir(parents=True)
    shutil.copy2(OUT_GLB, archive / OUT_GLB.name)
    shutil.copy2(OUT_BLEND, archive / OUT_BLEND.name)
    shutil.copy2(OUT_MANIFEST, archive / "manifest.json")
    shutil.copytree(VIEWS, archive / "views")
    old_candidate = json.loads(json.dumps(previous.get("candidate", {})))
    old_candidate["glb"]["path"] = (archive / OUT_GLB.name).relative_to(PROJECT).as_posix()
    old_candidate["blend"]["path"] = (archive / OUT_BLEND.name).relative_to(PROJECT).as_posix()
    review_views = old_candidate.get("reimported_views", {})
    for key in ("head_pbr_view", "head_neutral_view"):
        record = review_views.get(key)
        if record:
            record["path"] = (archive / "views" / Path(record["path"]).name).relative_to(PROJECT).as_posix()
    for record in review_views.get("pose_views", {}).values():
        record["path"] = (archive / "views" / Path(record["path"]).name).relative_to(PROJECT).as_posix()
    return history + [{
        "label": "graft-v2 before the single local neck-band fit",
        "candidate": old_candidate,
        "manifest_archive": (archive / "manifest.json").relative_to(PROJECT).as_posix(),
        "manifest_sha256": H.file_sha256(archive / "manifest.json"),
    }]


def copy_donor_uv_and_cut(donor_object):
    mesh = donor_object.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
    source_uv = bm.loops.layers.uv.get("UVMap")
    if source_uv is None:
        bm.free()
        raise RuntimeError("Pinned donor has no UVMap corner layer")
    face_uv = bm.loops.layers.uv.get("FaceRedesignUV") or bm.loops.layers.uv.new("FaceRedesignUV")
    for face in bm.faces:
        for loop in face.loops:
            loop[face_uv].uv = loop[source_uv].uv.copy()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    mesh.uv_layers.active = mesh.uv_layers.get("FaceRedesignUV")
    bm = cut_mesh(mesh, DONOR_CUT_Z, keep_below=False)
    return bm


def weld_donor_cut_plane(bm, z, tolerance=5e-5):
    # The pinned donor has a sub-0.05 mm dangling seam edge at this cut plane.
    # Restrict the merge to cut-plane vertices so face and neck surfaces stay untouched.
    vertices = [vertex for vertex in bm.verts if abs(vertex.co.z - z) <= LOOP_TOL]
    before = len(vertices)
    if before:
        bmesh.ops.remove_doubles(bm, verts=vertices, dist=tolerance)
    after = sum(1 for vertex in bm.verts if abs(vertex.co.z - z) <= LOOP_TOL)
    bm.normal_update()
    return {
        "cut_plane_only": True,
        "tolerance_m": tolerance,
        "vertices_before": before,
        "vertices_after": after,
        "vertices_welded": before - after,
    }


def main():
    global TARGET_CUT_LOCAL_Z
    if bpy.app.version_string != "4.5.12 LTS":
        raise RuntimeError(f"Expected Blender 4.5.12 LTS, got {bpy.app.version_string}")
    input_hashes = {
        "frozen_actor": pin(TARGET, TARGET_SHA),
        "face_donor": pin(DONOR, DONOR_SHA),
        "validated_pbr_material_source": pin(PBR_SOURCE, PBR_SHA),
    }
    candidate_history = preserve_previous_candidate()
    target_doc, target_bin = H.read_glb(TARGET)
    target_contract = H.gltf_structure(target_doc, target_bin)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(TARGET))
    scene = bpy.context.scene
    body = bpy.data.objects.get(LOD0_NAME)
    lod1 = bpy.data.objects.get(LOD1_NAME)
    armature = bpy.data.objects.get(RIG_NAME)
    root = bpy.data.objects.get(ROOT_NAME)
    branch = bpy.data.objects.get(BRANCH_NAME)
    if any(obj is None for obj in (body, lod1, armature, root, branch)):
        raise RuntimeError("Pinned actor import missed a required rig/body/branch object")
    if len(armature.data.bones) != 66 or branch.parent_type != "BONE" or branch.parent_bone != "mixamorig:LeftHand":
        raise RuntimeError("Pinned actor rig/branch contract differs from the reviewed source")
    neck_world = armature.matrix_world @ armature.data.bones["mixamorig:Neck"].head_local
    neck_body_local = body.matrix_world.inverted() @ neck_world
    TARGET_CUT_LOCAL_Z = float(neck_body_local.z)
    if not math.isfinite(TARGET_CUT_LOCAL_Z):
        raise RuntimeError(f"Frozen Neck pivot maps to a non-finite body-local cut: {neck_body_local}")
    H.clear_pose_for_rest(armature, scene)
    source_lod0 = H.mesh_snapshot(body)
    source_lod1 = H.mesh_snapshot(lod1)
    root_matrix = root.matrix_world.copy()
    armature_matrix = armature.matrix_world.copy()
    rest_bones = H.bone_rest_digest(armature)
    clips = H.action_record(armature)
    actor_objects = set(scene.objects)

    # Reuse only the previously validated LOD0 material and its exact source UV atlas.
    body_material, body_image_count, discarded_pbr_actions = import_body_material(body, actor_objects)
    if body.data.uv_layers.get("UVMap") is None:
        raise RuntimeError("Frozen LOD0 has no UVMap for the validated body PBR material")
    if body.data.uv_layers.get("FaceRedesignUV") is None:
        body.data.uv_layers.new(name="FaceRedesignUV")

    target_bm = cut_mesh(body.data, TARGET_CUT_LOCAL_Z, keep_below=True)
    target_weld = weld_plane_vertices_preserving_weights(target_bm, TARGET_CUT_LOCAL_Z)
    target_cut_edges, target_loops = contours_at_plane(target_bm, TARGET_CUT_LOCAL_Z)
    if not target_loops:
        target_bm.free()
        raise RuntimeError("Frozen LOD0 cut produced no closed target neck contour")
    target_main = target_loops[0]
    target_record = loop_record(target_main)
    target_filled = cap_small_contours(target_bm, target_loops, target_record["perimeter"])
    target_bm.to_mesh(body.data)
    target_bm.free()
    body.data.update()

    before_donor = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=str(DONOR))
    donor = bpy.data.objects.get(DONOR_NAME)
    if donor is None or donor.type != "MESH":
        raise RuntimeError("Pinned donor GLB did not import output_unwrapped")
    donor_matrix = donor.matrix_world.copy()
    if max(abs(donor_matrix[row][column] - (1.0 if row == column else 0.0))
           for row in range(4) for column in range(4)) > 1e-6:
        raise RuntimeError(f"Pinned donor matrix is not identity; do not guess a second axis transform: {donor_matrix}")
    source_bounds = [
        [min(vertex.co[axis] for vertex in donor.data.vertices),
         max(vertex.co[axis] for vertex in donor.data.vertices)] for axis in range(3)
    ]
    donor_material_source = bpy.data.materials.get("BakedMaterial")
    if donor_material_source is None:
        raise RuntimeError("Pinned donor has no BakedMaterial PBR")
    donor_material, donor_image_count = H.make_face_material(donor_material_source, "FaceRedesignUV")
    donor_material.name = "Shurale face redesign | donor PBR 4K"
    if not donor.data.materials:
        raise RuntimeError("Pinned donor mesh has no material slot")
    donor.data.materials[0] = donor_material
    donor.data.uv_layers.active = donor.data.uv_layers.get("FaceRedesignUV")

    source_uv = donor.data.uv_layers.get("UVMap")
    if source_uv is None:
        raise RuntimeError("Pinned donor has no UVMap")
    face_uv = donor.data.uv_layers.get("FaceRedesignUV") or donor.data.uv_layers.new(name="FaceRedesignUV")
    for loop_index in range(len(donor.data.loops)):
        face_uv.data[loop_index].uv = source_uv.data[loop_index].uv
    # Cut, weld only coincident GLTF render splits, and retain the source facial surface above the ring.
    source_normal_records = corner_normal_map(
        donor.data, "FaceRedesignUV", DONOR_CUT_Z + 0.025
    )
    donor_bm = copy_donor_uv_and_cut(donor)
    donor_cut_weld = weld_donor_cut_plane(donor_bm, DONOR_CUT_Z)
    donor_edges, donor_loops = contours_at_plane(donor_bm, DONOR_CUT_Z)
    if not donor_loops:
        donor_bm.free()
        raise RuntimeError("Pinned donor cut produced no closed upper-neck contour")
    donor_main = donor_loops[0]
    donor_record = loop_record(donor_main)
    if donor_record["perimeter"] <= 1e-5:
        donor_bm.free()
        raise RuntimeError("Donor neck contour has no measurable perimeter")
    donor_filled = cap_small_contours(donor_bm, donor_loops, donor_record["perimeter"])

    local_scale = target_record["perimeter"] / donor_record["perimeter"]
    if not math.isfinite(local_scale) or not 0.05 < local_scale < 1.5:
        donor_bm.free()
        raise RuntimeError(f"Neck perimeter match gives implausible local scale {local_scale}")
    target_center = Vector(target_record["center"])
    donor_center = Vector(donor_record["center"])
    body_scale = sum(body.matrix_world.to_3x3().col[index].length for index in range(3)) / 3.0
    if not math.isfinite(body_scale) or body_scale <= 1e-6:
        donor_bm.free()
        raise RuntimeError("Frozen actor body has invalid world scale")
    gap_local = NECK_GAP_WORLD_M / body_scale
    neck_band_local = NECK_BLEND_WORLD_M / body_scale
    uniform_donor_dimensions = [float(donor_record["dimensions"][axis]) * local_scale
                                for axis in range(2)]
    neck_fit_xy_scale = [
        float(target_record["dimensions"][axis]) / uniform_donor_dimensions[axis]
        for axis in range(2)
    ]
    if any(not math.isfinite(value) or not 0.5 < value < 2.0 for value in neck_fit_xy_scale):
        donor_bm.free()
        raise RuntimeError(f"Local neck-band ratios are outside the approved finite range: {neck_fit_xy_scale}")

    def transform_donor_point(source):
        point = Vector((
            target_center.x + (source.x - donor_center.x) * local_scale,
            target_center.y + (source.y - donor_center.y) * local_scale,
            TARGET_CUT_LOCAL_Z + gap_local + (source.z - DONOR_CUT_Z) * local_scale,
        ))
        depth = max(0.0, point.z - (TARGET_CUT_LOCAL_Z + gap_local))
        band_fraction = min(1.0, depth / neck_band_local)
        falloff = 1.0 - smoothstep(band_fraction)
        point.x = target_center.x + (point.x - target_center.x) * (
            1.0 + (neck_fit_xy_scale[0] - 1.0) * falloff
        )
        point.y = target_center.y + (point.y - target_center.y) * (
            1.0 + (neck_fit_xy_scale[1] - 1.0) * falloff
        )
        return point

    for vertex in donor_bm.verts:
        vertex.co = transform_donor_point(vertex.co.copy())
    donor_bm.normal_update()
    donor_bm.to_mesh(donor.data)
    donor_bm.free()
    donor.data.update()

    # Give the graft only the existing Head/Neck bones; the seam starts Neck-weighted and blends upward.
    for group in list(donor.vertex_groups):
        donor.vertex_groups.remove(group)
    head_group = donor.vertex_groups.new(name="mixamorig:Head")
    neck_group = donor.vertex_groups.new(name="mixamorig:Neck")
    blend_local = (NECK_BLEND_WORLD_M / body_scale)
    for vertex in donor.data.vertices:
        head_weight = smoothstep((vertex.co.z - TARGET_CUT_LOCAL_Z) / blend_local)
        neck_weight = 1.0 - head_weight
        if head_weight > 1e-6:
            head_group.add([vertex.index], head_weight, "REPLACE")
        if neck_weight > 1e-6:
            neck_group.add([vertex.index], neck_weight, "REPLACE")

    # Align the donor object with the body object so joining preserves the no-extra-yaw local fit.
    donor.matrix_world = body.matrix_world.copy()
    donor.parent = body.parent
    donor.parent_type = body.parent_type
    donor.parent_bone = body.parent_bone
    donor.matrix_world = body.matrix_world.copy()
    for modifier in list(donor.modifiers):
        donor.modifiers.remove(modifier)
    if donor.data.uv_layers.get("FaceRedesignUV") is None:
        raise RuntimeError("Donor cut lost the FaceRedesignUV layer")
    donor_records = mesh_signature(donor.data, "FaceRedesignUV")
    donor_normal_records = defaultdict(list)
    for options in source_normal_records.values():
        for source_corners in options:
            mapped_corners = {}
            for (source_position, uv), normal in source_corners.items():
                point = Vector(source_position)
                mapped = transform_donor_point(point)
                key = (tuple(round(float(value), 6) for value in mapped), uv)
                mapped_corners[key] = normal
            donor_normal_records[tuple(sorted(mapped_corners))].append(mapped_corners)
    donor_retained_triangles = sum(
        len(poly.vertices) - 2 for poly in donor.data.polygons
        if sum(donor.data.vertices[index].co.z for index in poly.vertices) / len(poly.vertices)
        > TARGET_CUT_LOCAL_Z + gap_local + 0.025 / body_scale
    )
    donor_source_material = donor.data.materials[0]
    if donor_source_material != donor_material:
        raise RuntimeError("Donor material was unexpectedly remapped before join")

    # Add matching corner UV layer to the old body, then join without touching LOD1 or the rig.
    if body.data.uv_layers.get("FaceRedesignUV") is None:
        body.data.uv_layers.new(name="FaceRedesignUV")
    for obj in scene.objects:
        obj.select_set(False)
    body.select_set(True)
    donor.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    if bpy.data.objects.get(LOD0_NAME) is not body:
        raise RuntimeError("Joining the donor changed the frozen LOD0 object identity")

    bm = bmesh.new()
    bm.from_mesh(body.data)
    uv_layer = bm.loops.layers.uv.get("FaceRedesignUV")
    if uv_layer is None:
        bm.free()
        raise RuntimeError("Joined LOD0 lost the donor UV layer")
    material_names = [material.name if material else None for material in body.data.materials]
    donor_material_index = material_names.index(donor_material.name)
    lower_edges, lower_loops = contours_at_plane(bm, TARGET_CUT_LOCAL_Z)
    upper_z = TARGET_CUT_LOCAL_Z + gap_local
    upper_edges, upper_loops = contours_at_plane(bm, upper_z)
    if not lower_loops or not upper_loops:
        bm.free()
        raise RuntimeError("Joined LOD0 lost one of the two neck contours before bridging")
    lower = lower_loops[0]
    upper = upper_loops[0]
    if len(lower_loops) != 1 or len(upper_loops) != 1:
        bm.free()
        raise RuntimeError(f"Small cut contours remain after cap: lower={len(lower_loops)}, upper={len(upper_loops)}")
    bridge_triangles, bridge_metrics = make_bridge(bm, lower, upper, uv_layer, donor_material_index)
    bm.normal_update()
    bm.to_mesh(body.data)
    bm.free()
    body.data.update()

    # Restore imported donor corner normals on the unchanged donor face triangles.
    mesh = body.data
    face_uv = mesh.uv_layers.get("FaceRedesignUV")
    donor_mat_index = next(index for index, material in enumerate(mesh.materials)
                           if material and material.name == donor_material.name)
    normals = [Vector(loop.normal) for loop in mesh.loops]
    matched_normals = 0
    missing_normal_faces = 0
    for polygon in mesh.polygons:
        if polygon.material_index != donor_mat_index or len(polygon.vertices) != 3:
            continue
        center_z = sum(mesh.vertices[index].co.z for index in polygon.vertices) / 3.0
        if center_z <= TARGET_CUT_LOCAL_Z + gap_local + 0.025 / body_scale:
            continue
        key_items = []
        loop_keys = []
        for loop_index, vertex_index in zip(polygon.loop_indices, polygon.vertices):
            position = tuple(round(float(value), 6) for value in mesh.vertices[vertex_index].co)
            uv = tuple(round(float(value), 6) for value in face_uv.data[loop_index].uv)
            key = (position, uv)
            key_items.append(key)
            loop_keys.append(key)
        signature = tuple(sorted(key_items))
        options = donor_normal_records.get(signature)
        if not options:
            # Bridge/cut caps intentionally have no original source-face normal record.
            missing_normal_faces += 1
            continue
        by_corner = options.pop()
        for loop_index, key in zip(polygon.loop_indices, loop_keys):
            if key in by_corner:
                normals[loop_index] = by_corner[key]
                matched_normals += 1
    try:
        mesh.normals_split_custom_set(normals)
    except (AttributeError, RuntimeError, TypeError) as exc:
        raise RuntimeError(f"Blender could not restore source donor corner normals: {exc}") from exc
    mesh.update()

    # Donor topology/UV are copied source triangles; old body keeps its validated atlas and skin below the cut.
    body_snapshot = H.mesh_snapshot(body)
    lod1_after = H.mesh_snapshot(lod1)
    if source_lod1["triangles"] != lod1_after["triangles"] or source_lod1["weights_sha256"] != lod1_after["weights_sha256"]:
        raise RuntimeError("Graft unexpectedly changed the frozen LOD1 mesh")
    if H.bone_rest_digest(armature) != rest_bones:
        raise RuntimeError("Graft changed the frozen 66-bone rest hierarchy")
    if root.matrix_world != root_matrix or armature.matrix_world != armature_matrix:
        raise RuntimeError("Graft changed frozen root or armature transforms")
    if set(clips) != {"work", "noticed", "gesture", "speak", "yield", "step", "idle"}:
        raise RuntimeError(f"Frozen action set changed: {sorted(clips)}")
    if not all(finite_vec(vertex.co) for vertex in mesh.vertices):
        raise RuntimeError("Grafted LOD0 contains a non-finite vertex")
    if not body.data.uv_layers.get("UVMap") or not face_uv:
        raise RuntimeError("Grafted LOD0 is missing one of the two required UV maps")

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.image_settings.file_format = "PNG"
    for obj in scene.objects:
        obj.select_set(False)
    export_objects = [root, armature, body, lod1, branch]
    for obj in export_objects:
        obj.hide_select = False
        obj.hide_render = False
        obj.hide_viewport = False
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    export_warnings = []
    with warnings.catch_warnings(record=True) as captured:
        warnings.simplefilter("always", RuntimeWarning)
        bpy.ops.export_scene.gltf(
            filepath=str(OUT_GLB), export_format="GLB", use_selection=True,
            export_yup=True, export_apply=False, export_materials="EXPORT",
            export_cameras=False, export_lights=False, export_animations=True,
            export_animation_mode="ACTIONS", export_nla_strips=False, export_skins=True,
        )
    export_warnings = [{"category": item.category.__name__, "message": str(item.message),
                        "file": item.filename, "line": item.lineno, "source_line": item.line}
                       for item in captured]
    bpy.context.preferences.filepaths.save_version = 0
    for image in bpy.data.images:
        if image.source == "FILE" and image.packed_file is None:
            try:
                image.pack()
            except RuntimeError:
                pass
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT_BLEND), compress=True)

    output_doc, output_bin = H.read_glb(OUT_GLB)
    output_contract = H.gltf_structure(output_doc, output_bin)
    transform_compare = H.compare_rig_transforms(target_doc, output_doc)
    if output_contract["animation_channel_counts"] != target_contract["animation_channel_counts"]:
        raise RuntimeError("GLB export changed the frozen seven action channel counts")
    if max(transform_compare["max_absolute_delta_by_transform"].values()) > 2e-5:
        raise RuntimeError(f"GLB export changed frozen root/rig/branch node transforms: {transform_compare}")
    if output_contract["triangles_by_node"].get(LOD1_NAME) != target_contract["triangles_by_node"].get(LOD1_NAME):
        raise RuntimeError("GLB export changed the frozen LOD1 triangle count")
    views = render_graft_candidate(OUT_GLB, VIEWS, donor_material.name)
    manifest = {
        "schema": "urman.shurale-face-graft-candidate.v2",
        "status": "one source-only closed donor head/upper-neck graft for root review; not canonical or final-art approved",
        "created_at_utc": datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "authoring": {
            "blender": bpy.app.version_string,
            "script": Path(__file__).name,
            "script_sha256": H.file_sha256(Path(__file__)),
            "method": "Cut frozen LOD0 at the frozen Neck rest-pivot Z transformed through the inverse body matrix; position-weld donor GLTF render splits at 1e-6 m; cut donor bust at Blender Z=-0.10 (the source Y-up -0.10 neck plane); at the donor seam only, weld cut-plane vertices within 5e-5 m; uniformly match measured cut perimeters in actor-local rest space; bridge the two main contours and cap only smaller cut-plane contours. No old face remains above the target cut.",
            "donor_orientation": "Identity local yaw; donor and actor fronts both use local -Y. Actor root yaw/scale are inherited by the joined LOD0 once.",
            "neck_weighting": "Only existing mixamorig:Neck and mixamorig:Head groups on donor vertices; smoothstep Neck-to-Head over the first 0.075 m above the seam.",
            "bridge_uv": "Donor cut-edge FaceRedesignUV values are interpolated by perimeter fraction onto the short bridge; no nearest-surface UV transfer.",
            "body_material": "Copied from the separately validated PBR candidate and applied against the frozen LOD0 UVMap; donor 4K PBR is isolated on FaceRedesignUV.",
            "unrelated_actions_discarded_with_pbr_import": discarded_pbr_actions,
            "source_donor_surface_triangles_retained_above_seam": donor_retained_triangles,
            "source_donor_corner_normal_loops_restored": matched_normals,
            "source_donor_faces_without_matching_normal_signature": missing_normal_faces,
        },
        "inputs": {
            "frozen_hold_actor": {"path": TARGET.relative_to(PROJECT).as_posix(), "sha256": input_hashes["frozen_actor"], "read_only": True, "lod0": source_lod0, "lod1": source_lod1},
            "face_redesign_100k_remesh": {"path": DONOR.relative_to(PROJECT).as_posix(), "sha256": input_hashes["face_donor"], "read_only": True, "local_bounds": source_bounds, "triangles": 103716, "uv_layer": "UVMap", "material": "BakedMaterial"},
            "validated_body_pbr": {"path": PBR_SOURCE.relative_to(PROJECT).as_posix(), "sha256": input_hashes["validated_pbr_material_source"], "read_only": True, "image_count": body_image_count},
        },
        "graft": {
            "target_cut_local_z": TARGET_CUT_LOCAL_Z,
            "target_cut_derivation": {
                "landmark": "mixamorig:Neck head in frozen rest pose",
                "neck_pivot_world_m": [float(value) for value in neck_world],
                "neck_pivot_body_local": [float(value) for value in neck_body_local],
                "method": "armature.matrix_world @ Neck.head_local, then body.matrix_world.inverted(); cut LOD0 at the resulting body-local Z plane",
            },
            "donor_cut_local_z": DONOR_CUT_Z,
            "neck_gap_world_m": NECK_GAP_WORLD_M,
            "actor_body_world_scale_mean": body_scale,
            "target_ring_before_transform": target_record,
            "target_cut_plane_weld": target_weld,
            "target_small_cut_loops_capped": target_filled,
            "donor_ring_before_transform": donor_record,
            "donor_cut_plane_weld": donor_cut_weld,
            "donor_small_cut_loops_capped": donor_filled,
            "uniform_actor_local_donor_scale": local_scale,
            "local_neck_band_fit": {
                "band_height_world_m": NECK_BLEND_WORLD_M,
                "band_height_body_local_m": neck_band_local,
                "falloff": "1 - smoothstep(depth / band_height)",
                "target_cut_xy_dimensions_m": [float(value) for value in target_record["dimensions"][:2]],
                "uniform_donor_cut_xy_dimensions_m": uniform_donor_dimensions,
                "local_xy_scale_at_cut": neck_fit_xy_scale,
                "scale_at_band_top": [1.0, 1.0],
                "facial_surface_above_band_kept_at_uniform_fit": True,
            },
            "bridge": bridge_metrics,
            "triangles_after_graft": body_snapshot["triangles"],
            "vertex_count_after_graft": body_snapshot["vertices"],
            "uv_layers_after_graft": body_snapshot["uv_layers"],
            "materials_after_graft": body_snapshot["material_slots"],
            "donor_original_triangle_signature_count": sum(len(items) for items in donor_records.values()),
        },
        "preserved_contract": {
            "bones": 66,
            "bone_rest_sha256": rest_bones,
            "action_names": sorted(clips),
            "action_channel_counts": output_contract["animation_channel_counts"],
            "branch_parent": output_contract["branch_parent"],
            "root_branch_transform_deltas": transform_compare,
            "lod1_before_after": {"before": source_lod1, "after": lod1_after},
            "exporter_runtime_warnings": export_warnings,
            "finite_float_accessors": output_contract["float_accessors"],
        },
        "candidate": {
            "glb": {"path": OUT_GLB.relative_to(PROJECT).as_posix(), "sha256": H.file_sha256(OUT_GLB), "bytes": OUT_GLB.stat().st_size, "contract": output_contract},
            "blend": {"path": OUT_BLEND.relative_to(PROJECT).as_posix(), "sha256": H.file_sha256(OUT_BLEND), "bytes": OUT_BLEND.stat().st_size},
            "reimported_views": views,
        },
        "history": candidate_history,
        "limitations": [
            "This is a source candidate for parent visual review, not canonical promotion or completed horror art.",
            "The unchanged LOD1 still contains the previous head; its separately owned rebuild is not included in this graft review.",
            "The donor mesh retains service-generated surface detail and may need art-direction changes after this first graft review.",
        ],
    }
    OUT_MANIFEST.write_text(json.dumps(H.json_safe(manifest), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({
        "glb": str(OUT_GLB), "blend": str(OUT_BLEND), "manifest": str(OUT_MANIFEST),
        "target_ring": target_record, "donor_ring": donor_record,
        "local_scale": local_scale, "bridge": bridge_metrics,
        "triangles_after_graft": body_snapshot["triangles"], "views": views,
        "exporter_warnings": export_warnings,
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
