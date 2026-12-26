"""Rig Bichura v5 for the W05 cup response and export six runtime clips.

Run with the project's pinned Blender:
  .tools/blender/Blender.app/Contents/MacOS/Blender --background \
    --factory-startup --threads 2 --python \
    assets/source/blender/photoworlds/W05/bichura_meshy_v5/prepare_bichura_response.py -- \
    --source ~/.codex/local_asset_archive/URMAN-W05-concepts/bichura-meshy-v5/bichura-v5-optimized.glb \
    --output game/assets/photoworlds/W05/bichura-response-v1.glb \
    --preview-dir ~/.codex/local_asset_archive/URMAN-W05-concepts/bichura-meshy-v5/w05-response-review

Table, cup and shelf are measurement props only. The source donor stays in the
local archive; no Meshy operation is performed. Ground-space points use Blender
X/Y/Z; export_yup converts them to Godot X/Y/Z local to the W05 mount.
"""

import argparse
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree


EXPECTED_DONOR_SHA256 = "0c16bcfd4a3dae0e35937c73de5424c5269848e393317080cdeae5c8ef958fa2"
RIG_NAME = "BichuraRig"
ROOT_BONE = "BichuraRoot"
GRIP_SOCKET_L = "BichuraGripSocket_L"
GRIP_SOCKET_R = "BichuraGripSocket_R"
ARMATURE_HEIGHT = 0.75
TRIANGLE_BUDGET = 16000
LOW_REGION_CUTOFF = .54
ARM_BONE_MARKERS = (
    "Clavicle_", "UpperArm_", "Forearm_", "Hand_",
    "Thumb_", "Index_", "Middle_", "Ring_", "Little_",
)


def arguments():
    parser = argparse.ArgumentParser()
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--preview-dir", required=True, type=Path)
    return parser.parse_args(sys.argv[sys.argv.index("--") + 1:])


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def make_bone(bones, name, head, tail, parent=None, deform=True):
    bone = bones.new(name)
    bone.head = Vector(head)
    bone.tail = Vector(tail)
    bone.parent = parent
    bone.use_deform = deform
    return bone


def create_armature(collection):
    data = bpy.data.armatures.new(RIG_NAME)
    rig = bpy.data.objects.new(RIG_NAME, data)
    collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bones = data.edit_bones

    root = make_bone(bones, ROOT_BONE, (0, 0, 0), (0, 0, .10), deform=False)
    pelvis = make_bone(bones, "BichuraPelvis", (0, 0, .22), (0, 0, .32), root)
    spine = make_bone(bones, "BichuraSpine", (0, 0, .28), (0, 0, .42), pelvis)
    chest = make_bone(bones, "BichuraChest", (0, 0, .39), (0, 0, .51), spine)
    neck = make_bone(bones, "BichuraNeck", (0, 0, .50), (0, 0, .59), chest)
    make_bone(bones, "BichuraHead", (0, 0, .57), (0, 0, .70), neck)

    for side, suffix in ((-1, "R"), (1, "L")):
        hip = make_bone(
            bones, f"BichuraThigh_{suffix}", (side * .085, .015, .285),
            (side * .105, .005, .145), pelvis,
        )
        shin = make_bone(
            bones, f"BichuraShin_{suffix}", (side * .105, .005, .145),
            (side * .115, .015, .045), hip,
        )
        make_bone(
            bones, f"BichuraFoot_{suffix}", (side * .115, .015, .045),
            (side * .115, -.065, .035), shin,
        )

        shoulder = make_bone(
            bones, f"BichuraClavicle_{suffix}", (0, 0, .50),
            (side * .16, .015, .49), chest,
        )
        upper = make_bone(
            bones, f"BichuraUpperArm_{suffix}", (side * .16, .015, .49),
            (side * .215, .02, .315), shoulder,
        )
        forearm = make_bone(
            bones, f"BichuraForearm_{suffix}", (side * .215, .02, .315),
            (side * .238, .015, .185), upper,
        )
        hand = make_bone(
            bones, f"BichuraHand_{suffix}", (side * .238, .015, .185),
            (side * .238, .030, .135), forearm,
        )

        # The donor's four finger islands are separated along depth (Y), not
        # across X. These tip centroids were measured on its welded hand mesh.
        finger_tips = (
            (.225, -.007, .164),
            (.239, .010, .159),
            (.242, .032, .160),
            (.244, .060, .168),
        )
        palm_start = (side * .238, .015, .135)
        for finger, tip in zip(("Index", "Middle", "Ring", "Little"), finger_tips):
            tip = (side * abs(tip[0]), tip[1], tip[2])
            points = [
                palm_start,
                tuple(palm_start[i] * (2 / 3) + tip[i] * (1 / 3) for i in range(3)),
                tuple(palm_start[i] * (1 / 3) + tip[i] * (2 / 3) for i in range(3)),
                tip,
            ]
            parent = hand
            for segment in range(3):
                parent = make_bone(
                    bones, f"Bichura{finger}_{segment + 1:02d}_{suffix}",
                    points[segment], points[segment + 1], parent,
                )

        thumb_points = [
            (side * .205, .008, .158),
            (side * .191, .023, .153),
            (side * .181, .038, .147),
            (side * .177, .052, .141),
        ]
        parent = hand
        for segment in range(3):
            parent = make_bone(
                bones, f"BichuraThumb_{segment + 1:02d}_{suffix}",
                thumb_points[segment], thumb_points[segment + 1], parent,
            )

    bpy.ops.object.mode_set(mode="OBJECT")
    data.display_type = "STICK"
    return rig


def point_segment_distance(point, start, end):
    delta = end - start
    length_squared = delta.length_squared
    if length_squared <= 1e-12:
        return (point - start).length
    fraction = max(0.0, min(1.0, (point - start).dot(delta) / length_squared))
    return (point - (start + delta * fraction)).length


def classify_low_mesh_regions(mesh_obj):
    """Classify the donor's welded low-Z edge graph into body and arms.

    At/below the shoulder seam the donor forms three disconnected anatomical
    regions. Keeping Euclidean weights inside those connected regions prevents
    a nearby hand bone from dragging the skirt or opposite arm.
    """
    vertices = mesh_obj.data.vertices
    low_indices = {vertex.index for vertex in vertices
                   if vertex.co.z <= LOW_REGION_CUTOFF}
    adjacency = {index: [] for index in low_indices}
    for edge in mesh_obj.data.edges:
        left, right = edge.vertices
        if left in low_indices and right in low_indices:
            adjacency[left].append(right)
            adjacency[right].append(left)

    regions = {}
    component_summaries = []
    unseen = set(low_indices)
    while unseen:
        seed = unseen.pop()
        component = {seed}
        stack = [seed]
        while stack:
            current = stack.pop()
            for neighbor in adjacency[current]:
                if neighbor in unseen:
                    unseen.remove(neighbor)
                    component.add(neighbor)
                    stack.append(neighbor)
        mean_x = sum(vertices[index].co.x for index in component) / len(component)
        if mean_x > .08:
            region = "L"
        elif mean_x < -.08:
            region = "R"
        else:
            region = "BODY"
        for index in component:
            regions[index] = region
        component_summaries.append({
            "region": region,
            "vertices": len(component),
            "mean_x": mean_x,
            "min_z": min(vertices[index].co.z for index in component),
            "max_z": max(vertices[index].co.z for index in component),
        })

    component_summaries.sort(key=lambda item: item["region"])
    assert len(component_summaries) == 3 and {item["region"] for item in component_summaries} == {"BODY", "L", "R"}, (
        f"Unexpected low-Z topology at cutoff {LOW_REGION_CUTOFF}: {component_summaries}"
    )
    return regions, component_summaries


def is_arm_bone(name):
    return any(marker in name for marker in ARM_BONE_MARKERS)


def bind_mesh(mesh_obj, rig, low_regions):
    bone_segments = []
    groups = {}
    for bone in rig.data.bones:
        if not bone.use_deform:
            continue
        groups[bone.name] = mesh_obj.vertex_groups.new(name=bone.name)
        bone_segments.append((bone.name, bone.head_local.copy(), bone.tail_local.copy()))

    for vertex in mesh_obj.data.vertices:
        point = vertex.co
        region = low_regions.get(vertex.index)
        if region in ("L", "R"):
            eligible_bones = [
                entry for entry in bone_segments
                if is_arm_bone(entry[0]) and entry[0].endswith(f"_{region}")
            ]
        elif region == "BODY":
            eligible_bones = [entry for entry in bone_segments if not is_arm_bone(entry[0])]
        else:
            eligible_bones = bone_segments
        assert eligible_bones, f"No eligible bones for vertex {vertex.index} region={region}"
        nearest = sorted(
            (point_segment_distance(point, head, tail), name)
            for name, head, tail in eligible_bones
        )[:4]
        candidates = [(distance, name) for distance, name in nearest if distance < .14]
        if not candidates:
            candidates = [nearest[0]]
        raw_weights = [
            (name, math.exp(-(distance * distance) / (2 * .045 * .045)))
            for distance, name in candidates
        ]
        total = sum(weight for _, weight in raw_weights)
        for name, weight in raw_weights:
            groups[name].add([vertex.index], weight / total, "REPLACE")

    # Blend across welded edges at the shoulder and collar. Region labels
    # keep the hanging hand off the wrap, but a hard Z split at the armpit
    # would pull the upper body into spikes when the arm reaches for the cup.
    vertices = mesh_obj.data.vertices
    links = [[] for _ in vertices]
    for edge in mesh_obj.data.edges:
        i, j = edge.vertices
        links[i].append(j)
        links[j].append(i)
    # At the hem, diffuse only on the torso component, never the fingers.
    active = [v.index for v in vertices if links[v.index] and
              (.425 < v.co.z < .675 or
               (.110 < v.co.z < .342 and low_regions.get(v.index) == "BODY"))]
    weights = [{g.group: g.weight for g in v.groups} for v in vertices]
    for _ in range(10):
        smoothed = weights.copy()
        for i in active:
            merged = {bone: value * .36 for bone, value in weights[i].items()}
            for j in links[i]:
                for bone, value in weights[j].items():
                    merged[bone] = merged.get(bone, 0.0) + .64 * value / len(links[i])
            smoothed[i] = merged
        weights = smoothed
    for i in active:
        for index in [g.group for g in vertices[i].groups]:
            mesh_obj.vertex_groups[index].remove([i])
        strongest = sorted(weights[i].items(), key=lambda item: -item[1])[:4]
        total = sum(value for _, value in strongest)
        for index, value in strongest:
            mesh_obj.vertex_groups[index].add([i], value / total, "REPLACE")

    modifier = mesh_obj.modifiers.new("BichuraRigSkin", "ARMATURE")
    modifier.object = rig
    modifier.use_vertex_groups = True
    # glTF uses linear blend skinning, including for the final contact checks.
    modifier.use_deform_preserve_volume = False
    return groups


def add_grip_socket(rig):
    socket = bpy.data.objects.new(GRIP_SOCKET_R, None)
    bpy.context.scene.collection.objects.link(socket)
    socket.empty_display_type = "ARROWS"
    socket.empty_display_size = .025
    socket.parent = rig
    socket.parent_type = "BONE"
    socket.parent_bone = "BichuraHand_R"
    socket.matrix_parent_inverse = Matrix.Identity(4)
    socket["socket_role"] = "grip"
    socket["hand_bone"] = "BichuraHand_R"
    socket["unit"] = "metres"
    return socket


def make_material(name, colour):
    material = bpy.data.materials.new(name)
    material.diffuse_color = (*colour, 1)
    return material


def add_reference_table_and_cup(collection):
    table_material = make_material("W05_Table_Reference", (.28, .20, .12))
    shelf_material = make_material("W05_Shelf_Reference", (.33, .25, .16))
    cup_material = make_material("W05_Cup_Reference", (.34, .40, .30))

    fixture_solids = []

    def box(target_collection, name, dimensions, location, material, kind):
        bpy.ops.mesh.primitive_cube_add(size=1, location=location)
        part = bpy.context.object
        part.name = name
        part.dimensions = dimensions
        part.data.materials.append(material)
        part["fixture_kind"] = kind
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        for old_collection in tuple(part.users_collection):
            old_collection.objects.unlink(part)
        target_collection.objects.link(part)
        fixture_solids.append(part)
        return part

    # Blender Z-up conversion of the live Godot table and shelf dimensions.
    table = bpy.data.collections.new("W05TableReference")
    collection.children.link(table)
    box(table, "TableTop", (1.05, 1.15, .12), (0, 0, .46), table_material, "table")
    for x in (-.355, .355):
        for y in (-.405, .405):
            box(table, "TableLeg", (.16, .16, .40), (x, y, .20), table_material, "table")
    box(table, "TableUnderTopRail", (.80, .08, .22), (0, -.455, .27), table_material, "table")

    # This is the actual BuildTableMembers geometry, placed at Godot-local
    # (.80, 0, .80) with its top exactly .52m above the floor.
    shelf = bpy.data.collections.new("W05ShelfReference")
    collection.children.link(shelf)
    box(shelf, "ShelfTop", (.46, .50, .12), (.80, -.80, .46), shelf_material, "shelf")
    for x in (.74, .86):
        for y in (-.72, -.88):
            box(shelf, "ShelfLeg", (.16, .16, .40), (x, y, .20), shelf_material, "shelf")
    box(shelf, "ShelfUnderTopRail", (.21, .08, .22), (.80, -.93, .27), shelf_material, "shelf")

    def cup_proxy(name, origin):
        cup = bpy.data.collections.new(name)
        collection.children.link(cup)
        root = bpy.data.objects.new(f"{name}Root", None)
        cup.objects.link(root)
        root.location = origin

        def cup_part(part_name, dimensions, offset):
            part = box(cup, part_name, dimensions,
                       (origin[0] + offset[0], origin[1] + offset[1], origin[2] + offset[2]),
                       cup_material, "cup")
            part.parent = root
            part.matrix_parent_inverse = root.matrix_world.inverted()
            return part

        cup_part(f"{name}Base", (.17, .17, .018), (0, 0, .009))
        for offset in (-.077, .077):
            cup_part(f"{name}SideX", (.016, .17, .16), (offset, 0, .098))
            cup_part(f"{name}SideY", (.138, .016, .16), (0, offset, .098))
        return root

    source_cup = cup_proxy("W05CupAtTable", (-.36, .15, .52))
    shelf_cup = cup_proxy("W05CupAtShelf", (.80, -.80, .52))
    carried_cup = cup_proxy("W05CupCarried", (-.36, .15, .52))
    return source_cup, shelf_cup, carried_cup, fixture_solids


def evaluate_vertices(mesh_obj):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = mesh_obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    points = [evaluated.matrix_world @ vertex.co for vertex in mesh.vertices]
    evaluated.to_mesh_clear()
    return points


def bounds(points):
    return [
        (min(point[axis] for point in points), max(point[axis] for point in points))
        for axis in range(3)
    ]


def configure_workbench():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = 960
    scene.render.resolution_y = 640
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.studio_light = "studio.sl"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.background_type = "WORLD"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = False
    scene.display.shading.show_specular_highlight = True
    scene.world.color = (.28, .28, .28)
    scene.render.image_settings.color_mode = "RGBA"


def render_review(path, camera_offset, ortho_scale, look_at):
    scene = bpy.context.scene
    camera_data = bpy.data.cameras.new("W05RigReviewCamera")
    camera = bpy.data.objects.new("W05RigReviewCamera", camera_data)
    scene.collection.objects.link(camera)
    camera.location = Vector(look_at) + Vector(camera_offset)
    camera.rotation_euler = (
        Vector(look_at) - camera.location
    ).to_track_quat("-Z", "Y").to_euler()
    camera_data.type = "ORTHO"
    camera_data.ortho_scale = ortho_scale
    scene.camera = camera
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera, do_unlink=True)


def set_grip_socket_world(socket, location):
    basis = Matrix.Rotation(math.pi, 4, "Z")
    socket.matrix_world = Matrix.Translation(Vector(location)) @ basis
    bpy.context.view_layer.update()


def object_bounds(obj):
    corners = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    return tuple((min(point[axis] for point in corners),
                  max(point[axis] for point in corners)) for axis in range(3))


def build_fixture_bvhs(fixtures, kinds):
    trees = []
    for fixture in fixtures:
        kind = fixture["fixture_kind"]
        if kind not in kinds:
            continue
        mesh = bmesh.new()
        mesh.from_mesh(fixture.data)
        mesh.transform(fixture.matrix_world)
        trees.append((kind, fixture.name, BVHTree.FromBMesh(mesh, epsilon=0.0), mesh))
    return trees


def skin_surface_overlaps(mesh_obj, trees):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = mesh_obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    skin = bmesh.new()
    skin.from_mesh(mesh)
    skin.transform(evaluated.matrix_world)
    skin_tree = BVHTree.FromBMesh(skin, epsilon=0.0)
    evaluated.to_mesh_clear()
    overlaps = {}
    for kind, name, tree, _ in trees:
        overlaps[kind] = overlaps.get(kind, 0) + len(skin_tree.overlap(tree))
    skin.free()
    return overlaps


def vertex_solids_overlaps(points, fixture_bounds, kinds):
    counts = {kind: 0 for kind in kinds}
    for kind, bounds_box in fixture_bounds:
        if kind in counts:
            counts[kind] += sum(
                all(bounds_box[axis][0] <= point[axis] <= bounds_box[axis][1]
                    for axis in range(3))
                for point in points
            )
    return counts


def bounds_intersect(first, second, epsilon=1e-5):
    return all(
        first[axis][0] < second[axis][1] - epsilon
        and first[axis][1] > second[axis][0] + epsilon
        for axis in range(3)
    )


def hand_wall_metrics(mesh_obj, groups, points, grip):
    names = {
        f"Bichura{digit}_{segment:02d}_R"
        for digit in ("Thumb", "Index", "Middle", "Ring", "Little")
        for segment in (1, 2, 3)
    } | {"BichuraHand_R"}
    indices = {groups[name].index for name in names}
    hand = [
        points[vertex.index]
        for vertex in mesh_obj.data.vertices
        if any(item.group in indices and item.weight > .05 for item in vertex.groups)
    ]
    wall = ((grip.x - .085, grip.x - .069),
            (grip.y - .085, grip.y + .085),
            (grip.z - .080, grip.z + .080))
    distances = [
        math.sqrt(sum(
            max(wall[axis][0] - point[axis], 0.0, point[axis] - wall[axis][1]) ** 2
            for axis in range(3)
        ))
        for point in hand
    ]
    inside = sum(
        all(wall[axis][0] <= point[axis] <= wall[axis][1] for axis in range(3))
        for point in hand
    )
    return min(distances), inside, len(hand)


def set_collection_visible(root, visible):
    for collection in root.users_collection:
        # Visibility changes can invalidate Blender's all_objects iterator.
        for obj in tuple(collection.all_objects):
            obj.hide_render = not visible


def remove_non_export_objects(keep):
    for obj in list(bpy.data.objects):
        if obj not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)
    for collection in list(bpy.data.collections):
        if collection != bpy.context.scene.collection and collection.users == 0:
            bpy.data.collections.remove(collection)


def glb_json(path):
    raw = path.read_bytes()
    magic, version, total_length = struct.unpack_from("<4sII", raw, 0)
    assert magic == b"glTF" and version == 2 and total_length == len(raw)
    chunk_length, chunk_type = struct.unpack_from("<II", raw, 12)
    assert chunk_type == 0x4E4F534A
    return json.loads(raw[20:20 + chunk_length].decode("utf-8"))


def assert_glb_contract(path):
    document = glb_json(path)
    nodes = document.get("nodes", [])
    names = {node.get("name") for node in nodes}
    required = {RIG_NAME, ROOT_BONE, "BichuraHand_R", GRIP_SOCKET_R}
    assert required <= names, f"GLB node contract missing {required - names}"
    animations = document.get("animations", [])
    clip_names = {animation.get("name") for animation in animations}
    expected_clips = {"enter", "take", "carry", "place", "leave", "idle"}
    assert clip_names == expected_clips, f"GLB clips are {clip_names}"
    assert document.get("skins"), "GLB has no skin"
    parents = {}
    for parent_index, node in enumerate(nodes):
        for child_index in node.get("children", []):
            parents[child_index] = parent_index
    node_index = {node.get("name"): i for i, node in enumerate(nodes)}
    socket_parent = nodes[parents[node_index[GRIP_SOCKET_R]]].get("name")
    assert socket_parent == "BichuraHand_R", (
        f"{GRIP_SOCKET_R} parent is {socket_parent}, expected BichuraHand_R"
    )
    for animation in animations:
        channels = animation.get("channels", [])
        targets = {
            nodes[channel["target"]["node"]].get("name")
            for channel in channels
            if channel["target"].get("path") in ("translation", "rotation")
        }
        assert RIG_NAME in targets, f"{animation['name']} has no root-motion channel"
    return {
        "animations": sorted(clip_names),
        "skin_joints": len(document["skins"][0]["joints"]),
        "socket_parent": socket_parent,
        "nodes": len(nodes),
    }


def main():
    args = arguments()
    assert args.source.is_file(), f"Missing donor {args.source}"
    donor_hash = sha256(args.source)
    assert donor_hash == EXPECTED_DONOR_SHA256, f"Unexpected donor SHA-256 {donor_hash}"
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.preview_dir.mkdir(parents=True, exist_ok=True)
    args.output.unlink(missing_ok=True)

    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    bpy.ops.import_scene.gltf(filepath=str(args.source))
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    assert len(meshes) == 1, f"Expected one donor mesh, got {len(meshes)}"
    mesh_obj = meshes[0]
    mesh_obj.name = "BichuraV5_SkinnedMesh"

    weld = bmesh.new()
    weld.from_mesh(mesh_obj.data)
    assert weld.loops.layers.uv.get("UVMap") is not None, "Donor UVMap is missing"
    source_vertex_count = len(weld.verts)
    bmesh.ops.remove_doubles(weld, verts=weld.verts, dist=1e-6)
    welded_vertices = source_vertex_count - len(weld.verts)
    weld.to_mesh(mesh_obj.data)
    weld.free()
    mesh_obj.data.update()
    assert mesh_obj.data.uv_layers, "Exact seam weld removed UV coordinates"
    triangles = sum(len(poly.vertices) - 2 for poly in mesh_obj.data.polygons)
    assert triangles == TRIANGLE_BUDGET, f"Donor triangle count changed: {triangles}"

    low_regions, regions = classify_low_mesh_regions(mesh_obj)
    rig = create_armature(bpy.context.scene.collection)
    original_mesh_matrix = mesh_obj.matrix_world.copy()
    mesh_obj.parent = rig
    mesh_obj.matrix_parent_inverse = rig.matrix_world.inverted()
    mesh_obj.matrix_world = original_mesh_matrix
    groups = bind_mesh(mesh_obj, rig, low_regions)
    socket = add_grip_socket(rig)
    source_cup, shelf_cup, carried_cup, fixture_solids = add_reference_table_and_cup(
        bpy.context.scene.collection
    )
    bpy.ops.mesh.primitive_cube_add(size=1, location=(-.25, -.38, -.012))
    floor = bpy.context.object
    floor.name = "W05GroundReference"
    floor.dimensions = (3.8, 2.8, .024)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    floor.data.materials.append(make_material("W05_Floor_Reference", (.22, .21, .19)))

    route_points = {
        "entry_root": Vector((-1.55, .15, 0)),
        "pickup_root": Vector((-.84, .15, 0)),
        "corridor_root": Vector((-.84, -.93, 0)),
        "place_root": Vector((.28, -.79, 0)),
        "exit_root": Vector((-1.55, -.93, 0)),
        "source_grip": Vector((-.36, .15, .618)),
        "source_wrist": Vector((-.479, .18, .640)),
        "destination_grip": Vector((.80, -.80, .618)),
        "destination_wrist": Vector((.681, -.77, .640)),
        "lifted_destination_grip": Vector((.80, -.80, .658)),
    }
    right_hand_target = bpy.data.objects.new("BichuraRightHandTarget", None)
    bpy.context.scene.collection.objects.link(right_hand_target)
    right_hand_target.empty_display_type = "SPHERE"
    right_hand_target.empty_display_size = .02
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    from bichura_response_actions import build_response_actions

    bpy.context.view_layer.update()
    actions = build_response_actions(
        bpy, rig, socket, right_hand_target, route_points, args.preview_dir
    )
    assert set(actions) == {"enter", "take", "carry", "place", "leave", "idle"}
    for name, duration in (("enter", 72), ("take", 36), ("carry", 96),
                           ("place", 36), ("leave", 72), ("idle", 48)):
        action, start, end = actions[name]
        assert end - start == duration, f"{name} duration is {end - start} frames"

    scene = bpy.context.scene
    take_action, take_start, take_end = actions["take"]
    rig.animation_data.action = take_action
    scene.frame_set(take_end)
    bpy.context.view_layer.update()
    set_grip_socket_world(socket, route_points["source_grip"])
    take_socket = socket.matrix_world.copy()
    take_error = (take_socket.translation - route_points["source_grip"]).length
    take_up = (take_socket.to_3x3() @ Vector((0, 0, 1))).normalized().dot(Vector((0, 0, 1)))

    carried_cup.parent = socket
    carried_cup.matrix_parent_inverse = socket.matrix_world.inverted()
    bpy.context.view_layer.update()

    support_solids = [obj for obj in fixture_solids if obj["fixture_kind"] in ("table", "shelf")]
    support_bounds = [(obj["fixture_kind"], object_bounds(obj)) for obj in support_solids]
    support_named_bounds = [
        (obj["fixture_kind"], obj.name, object_bounds(obj)) for obj in support_solids
    ]
    carried_cup_parts = [
        obj for obj in bpy.context.scene.objects
        if obj.type == "MESH" and obj.parent == carried_cup
    ]
    assert len(carried_cup_parts) == 5, f"Expected 5 carried cup solids, got {len(carried_cup_parts)}"
    support_trees = build_fixture_bvhs(support_solids, {"table", "shelf"})
    source_cup_trees = build_fixture_bvhs(
        [obj for obj in fixture_solids if obj.name.startswith("W05CupAtTable")], {"cup"}
    )
    shelf_cup_trees = build_fixture_bvhs(
        [obj for obj in fixture_solids if obj.name.startswith("W05CupAtShelf")], {"cup"}
    )

    route_samples = []
    bad_routes = []
    carry_bottoms = []
    cup_route_samples = []
    bad_cup_routes = []
    for name, (action, start, end) in actions.items():
        for frame in range(start, end + 1):
            rig.animation_data.action = action
            scene.frame_set(frame)
            bpy.context.view_layer.update()
            points = evaluate_vertices(mesh_obj)
            inside = vertex_solids_overlaps(points, support_bounds, {"table", "shelf"})
            surface = skin_surface_overlaps(mesh_obj, support_trees)
            sample = (name, frame, inside, surface)
            route_samples.append(sample)
            if inside["table"] or inside["shelf"] or surface.get("table", 0) or surface.get("shelf", 0):
                bad_routes.append(sample)
            if name == "carry":
                carry_bottoms.append(socket.matrix_world.translation.z - .098)
            if name in ("carry", "place"):
                cup_points = [
                    point for cup_part in carried_cup_parts
                    for point in evaluate_vertices(cup_part)
                ]
                cup_bounds = bounds(cup_points)
                collisions = [
                    (kind, part_name)
                    for kind, part_name, fixture_box in support_named_bounds
                    if bounds_intersect(cup_bounds, fixture_box)
                ]
                cup_route_samples.append((name, frame, cup_bounds, collisions))
                if collisions:
                    bad_cup_routes.append(cup_route_samples[-1])
    assert not bad_routes, f"Skinned actor intersects real table/shelf: {bad_routes[:5]}"
    assert not bad_cup_routes, f"Carried cup intersects real table/shelf: {bad_cup_routes[:5]}"
    assert min(carry_bottoms) >= .52 - .001, f"Carried cup dips into the tabletop: {min(carry_bottoms):.4f}m"

    rig.animation_data.action = take_action
    scene.frame_set(take_end)
    bpy.context.view_layer.update()
    source_points = evaluate_vertices(mesh_obj)
    take_gap, take_vertices_inside, hand_vertex_count = hand_wall_metrics(
        mesh_obj, groups, source_points, route_points["source_grip"]
    )
    take_cup_surface = skin_surface_overlaps(mesh_obj, source_cup_trees)

    place_action, place_start, place_end = actions["place"]
    rig.animation_data.action = place_action
    scene.frame_set(place_end)
    bpy.context.view_layer.update()
    place_socket = socket.matrix_world.copy()
    place_error = (place_socket.translation - route_points["destination_grip"]).length
    place_bottom_gap = abs(place_socket.translation.z - .098 - .52)
    place_up = (place_socket.to_3x3() @ Vector((0, 0, 1))).normalized().dot(Vector((0, 0, 1)))
    place_points = evaluate_vertices(mesh_obj)
    place_gap, place_vertices_inside, _ = hand_wall_metrics(
        mesh_obj, groups, place_points, route_points["destination_grip"]
    )
    place_cup_surface = skin_surface_overlaps(mesh_obj, shelf_cup_trees)

    assert take_error <= .03, f"Take socket misses source grip by {take_error:.4f}m"
    assert place_error <= .03, f"Place socket misses shelf grip by {place_error:.4f}m"
    assert place_bottom_gap <= .03, f"Placed cup bottom misses shelf by {place_bottom_gap:.4f}m"
    assert take_up >= math.cos(math.radians(8)), f"Take socket tilt exceeds 8 degrees: {take_up:.4f}"
    assert place_up >= math.cos(math.radians(8)), f"Place socket tilt exceeds 8 degrees: {place_up:.4f}"
    assert hand_vertex_count and take_gap <= .005 and take_vertices_inside == 0, (
        f"Take hand contact gap={take_gap:.4f}m, inside vertices={take_vertices_inside}"
    )
    assert place_gap <= .005 and place_vertices_inside == 0, (
        f"Place hand contact gap={place_gap:.4f}m, inside vertices={place_vertices_inside}"
    )
    assert take_cup_surface.get("cup", 0) == 0, f"Skinned mesh intersects source cup: {take_cup_surface}"
    assert place_cup_surface.get("cup", 0) == 0, f"Skinned mesh intersects shelf cup: {place_cup_surface}"

    configure_workbench()
    set_collection_visible(source_cup, False)
    set_collection_visible(shelf_cup, False)
    set_collection_visible(carried_cup, False)
    render_jobs = (
        ("01-enter.png", "enter", actions["enter"][1] + 36, source_cup,
         (1.8, -3.4, 1.35), 2.8, (-.9, -.05, .58)),
        ("02-take-contact.png", "take", take_end, source_cup,
         (1.0, 2.0, .66), 1.38, (-.66, .15, .43)),
        ("03-carry-route.png", "carry", actions["carry"][1] + 60, carried_cup,
         (1.7, -3.2, 1.35), 2.15, (-.27, -.77, .44)),
        ("04-place-contact.png", "place", place_end, carried_cup,
         (1.7, -2.5, 1.1), 1.55, (.52, -.80, .43)),
        ("05-leave-idle.png", "idle", actions["idle"][2], shelf_cup,
         (2.2, -3.0, 1.35), 3.1, (-.20, -.55, .58)),
    )
    for filename, clip, frame, cup, offset, scale, look_at in render_jobs:
        action = actions[clip][0]
        rig.animation_data.action = action
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        set_collection_visible(source_cup, cup == source_cup)
        set_collection_visible(shelf_cup, cup == shelf_cup)
        set_collection_visible(carried_cup, cup == carried_cup)
        render_review(args.preview_dir / filename, offset, scale, look_at)

    for _, _, _, mesh in support_trees + source_cup_trees + shelf_cup_trees:
        mesh.free()
    remove_non_export_objects({rig, mesh_obj, socket})
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    mesh_obj.select_set(True)
    socket.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.gltf(
        filepath=str(args.output),
        export_format="GLB",
        use_selection=True,
        export_skins=True,
        export_animations=True,
        export_animation_mode="ACTIONS",
        export_nla_strips=False,
        export_force_sampling=True,
        export_yup=True,
    )
    glb_contract = assert_glb_contract(args.output)
    print("DONOR", "sha256", donor_hash, "vertices", len(mesh_obj.data.vertices),
          "triangles", triangles, "welded_vertices", welded_vertices,
          "low_regions", regions, flush=True)
    print("W05_CONTACT", "source_grip_blender", tuple(route_points["source_grip"]),
          "source_socket_error_m", round(take_error, 5), "source_wall_gap_m", round(take_gap, 5),
          "source_skin_cup_pairs", take_cup_surface.get("cup", 0),
          "place_grip_blender", tuple(route_points["destination_grip"]),
          "place_socket_error_m", round(place_error, 5), "place_wall_gap_m", round(place_gap, 5),
          "place_bottom_gap_m", round(place_bottom_gap, 5), "place_skin_cup_pairs", place_cup_surface.get("cup", 0),
          "up_dot", (round(take_up, 6), round(place_up, 6)),
          "carried_bottom_min_m", round(min(carry_bottoms), 5), flush=True)
    print("ROUTE", "samples", len(route_samples), "bad", len(bad_routes),
          "cup_samples", len(cup_route_samples), "cup_bad", len(bad_cup_routes),
          "actions", {name: end - start for name, (_, start, end) in actions.items()}, flush=True)
    print("OUTPUT", str(args.output), "bytes", args.output.stat().st_size,
          "sha256", sha256(args.output), "contract", glb_contract, flush=True)


if __name__ == "__main__":
    main()
