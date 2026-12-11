"""Read-only positional-weld topology metric for the pinned remesh import."""

from collections import Counter, defaultdict
from hashlib import sha256
import json
import math
from pathlib import Path

import bmesh
import bpy
from mathutils.kdtree import KDTree


ROOT = Path(__file__).resolve().parent
SOURCE = ROOT / "meshy71-remesh30k.glb"
EXPECTED_SOURCE_SHA256 = "1b9ecf1005a4f835572f86b3737b4cd83136b6d7140044a45c29f055ce84e64e"
BLEND = ROOT / "shurale_meshy_v3_remesh30k_source.blend"
MANIFEST = ROOT / "remesh30k-manifest.json"
EXPECTED_BLEND_SHA256 = "4166f7a8bc47ba819b6314c0c2808c23d630697f38499c52fa464a4e80cbd6ae"
EPSILON_METRES = 1.0e-6


def file_sha256(path):
    digest = sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def union_find(count):
    parent = list(range(count))
    rank = [0] * count

    def find(item):
        while parent[item] != item:
            parent[item] = parent[parent[item]]
            item = parent[item]
        return item

    def union(left, right):
        a, b = find(left), find(right)
        if a == b:
            return
        if rank[a] < rank[b]:
            a, b = b, a
        parent[b] = a
        if rank[a] == rank[b]:
            rank[a] += 1

    return parent, find, union


def position_groups(mesh, epsilon):
    tree = KDTree(len(mesh.vertices))
    for vertex in mesh.vertices:
        tree.insert(vertex.co, vertex.index)
    tree.balance()
    _, find, union = union_find(len(mesh.vertices))
    for vertex in mesh.vertices:
        for _, other_index, distance in tree.find_range(vertex.co, epsilon):
            if other_index > vertex.index and distance <= epsilon:
                union(vertex.index, other_index)
    groups = defaultdict(list)
    for vertex in mesh.vertices:
        groups[find(vertex.index)].append(vertex.index)
    return [members for members in groups.values() if len(members) > 1]


def attribute_seam_summary(mesh, duplicate_groups):
    uv_layer = mesh.uv_layers.active
    uv_by_vertex = defaultdict(set)
    normal_by_vertex = defaultdict(set)
    for loop in mesh.loops:
        if uv_layer is not None:
            uv_by_vertex[loop.vertex_index].add(tuple(round(float(value), 6) for value in uv_layer.data[loop.index].uv))
        normal_by_vertex[loop.vertex_index].add(tuple(round(float(value), 5) for value in loop.normal))

    categories = Counter()
    examples = []
    for members in duplicate_groups:
        uv_signatures = {tuple(sorted(uv_by_vertex[index])) for index in members}
        normal_signatures = {tuple(sorted(normal_by_vertex[index])) for index in members}
        uv_differs = len(uv_signatures) > 1
        normal_differs = len(normal_signatures) > 1
        if uv_differs and normal_differs:
            category = "uv_and_normal_signature_differ"
        elif uv_differs:
            category = "uv_signature_differs"
        elif normal_differs:
            category = "normal_signature_differs"
        else:
            category = "same_uv_and_normal_signatures"
        categories[category] += 1
        if len(examples) < 12:
            examples.append({
                "vertex_indices": members[:8],
                "group_size": len(members),
                "uv_signature_count": len(uv_signatures),
                "normal_signature_count": len(normal_signatures),
                "category": category,
            })
    return {
        "method": "For every coincident-position group, compare each source vertex's set of incident corner UV coordinates and loop-normal vectors; UV rounded to 1e-6 and normals to 1e-5 for signature comparison. This classifies attributes at merged locations, not the reason Meshy emitted duplicate vertices.",
        "uv_layer": uv_layer.name if uv_layer else None,
        "duplicate_position_groups_by_attribute_signature": dict(sorted(categories.items())),
        "sample_groups": examples,
    }


def bmesh_topology(mesh, epsilon):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    before_counts = {"vertices": len(bm.verts), "edges": len(bm.edges), "faces": len(bm.faces)}
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=epsilon)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    parent, find, union = union_find(len(bm.verts))
    for edge in bm.edges:
        union(edge.verts[0].index, edge.verts[1].index)
    vertices_per_component = Counter(find(vertex.index) for vertex in bm.verts)
    faces_per_component = Counter()
    triangles_per_component = Counter()
    for face in bm.faces:
        if face.verts:
            root = find(face.verts[0].index)
            faces_per_component[root] += 1
            triangles_per_component[root] += len(face.verts) - 2
    components = [
        {
            "vertices": vertex_count,
            "faces": faces_per_component[root],
            "triangles": triangles_per_component[root],
        }
        for root, vertex_count in vertices_per_component.items()
    ]
    components.sort(key=lambda item: (item["triangles"], item["vertices"]), reverse=True)
    face_use_counts = Counter(len(edge.link_faces) for edge in bm.edges)
    result = {
        "method": "In-memory BMesh copy of the imported mesh, with bmesh.ops.remove_doubles at the specified Euclidean distance. No source mesh data is written back or saved.",
        "epsilon_m": epsilon,
        "counts_before": before_counts,
        "counts_after": {"vertices": len(bm.verts), "edges": len(bm.edges), "faces": len(bm.faces)},
        "merged_vertex_count_by_count_delta": before_counts["vertices"] - len(bm.verts),
        "connected_component_count": len(components),
        "largest_components": components[:12],
        "boundary_edges_one_face": face_use_counts.get(1, 0),
        "wire_edges_zero_faces": face_use_counts.get(0, 0),
        "edges_with_more_than_two_faces": sum(count for use_count, count in face_use_counts.items() if use_count > 2),
        "face_use_histogram": {str(use_count): count for use_count, count in sorted(face_use_counts.items())},
    }
    bm.free()
    return result


if file_sha256(SOURCE) != EXPECTED_SOURCE_SHA256:
    raise RuntimeError("Pinned remesh source SHA changed")
if file_sha256(BLEND) != EXPECTED_BLEND_SHA256:
    raise RuntimeError("Pinned remesh source-review blend SHA changed")

bpy.ops.wm.open_mainfile(filepath=str(BLEND))
mesh_objects = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
if len(mesh_objects) != 1:
    raise RuntimeError(f"Expected the one pinned imported mesh, found {len(mesh_objects)}")
mesh = mesh_objects[0].data
groups = position_groups(mesh, EPSILON_METRES)
attribute_summary = attribute_seam_summary(mesh, groups)
welded = bmesh_topology(mesh, EPSILON_METRES)

manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
manifest["geometry"]["welded_position_topology_review"] = {
    "status": "read-only diagnostic on an in-memory copy; source GLB and saved source blend remain unchanged",
    "epsilon_m": EPSILON_METRES,
    "duplicate_position_group_count": len(groups),
    "vertices_in_duplicate_position_groups": sum(len(group) for group in groups),
    "extra_coincident_vertex_count": sum(len(group) - 1 for group in groups),
    "attribute_signature_review": attribute_summary,
    "welded_topology": welded,
    "interpretation": "The original index-topology boundary/component counts are not evidence of geometric holes by themselves. Coincident vertices may be duplicated for UV or normal seams. Compare post-weld components/boundaries and the attribute-signature breakdown; any remaining post-weld boundaries are geometric openings at this tolerance. The signature breakdown is descriptive and does not prove Meshy's export intent.",
}
MANIFEST.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print("MESHY_REMESH30K_WELDED=" + json.dumps(manifest["geometry"]["welded_position_topology_review"], separators=(",", ":")))
