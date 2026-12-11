"""Prepare licensed static police-post assets from an explicit downloaded folder.

Run with pinned Blender: --background --python this-file -- --source DIR --root REPO.
Sources and licences are recorded in assets/third_party/police/manifest.json.
Original UVs and material maps survive.
"""
import argparse
import hashlib
import json
import math
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Matrix, Vector

args = argparse.ArgumentParser()
args.add_argument('--source', type=Path, required=True)
args.add_argument('--root', type=Path, required=True)
cfg = args.parse_args(sys.argv[sys.argv.index('--') + 1:])
out = cfg.root / 'game/assets/third_party/police'
out.mkdir(parents=True, exist_ok=True)
stats = {}


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def meshes():
    return [o for o in bpy.context.scene.objects if o.type == 'MESH']


def flatten_world():
    for o in meshes():
        transform = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = Matrix.Identity(4)
        o.data.transform(transform)
        # Unused vertices would distort the bounds used for placement.
        bm = bmesh.new(); bm.from_mesh(o.data)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        bm.to_mesh(o.data); bm.free()
    for o in list(bpy.context.scene.objects):
        if o.type != 'MESH':
            bpy.data.objects.remove(o, do_unlink=True)


def bounds():
    points = [v.co for o in meshes() for v in o.data.vertices]
    return Vector([min(v[i] for v in points) for i in range(3)]), Vector([max(v[i] for v in points) for i in range(3)])


def export(name, source):
    lo, hi = bounds()
    count = sum(len(p.vertices) - 2 for o in meshes() for p in o.data.polygons)
    for image in bpy.data.images:
        if image.size[0] > 1024 or image.size[1] > 1024:
            factor = 1024 / max(image.size)
            image.scale(round(image.size[0] * factor), round(image.size[1] * factor))
    path = out / (name + '.glb')
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', export_animations=False,
                             export_cameras=False, export_lights=False, export_image_format='AUTO')
    stats[name] = dict(source_sha256=hashlib.sha256(source.read_bytes()).hexdigest(),
                       runtime_sha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                       runtime_bytes=path.stat().st_size, triangles=count,
                       dimensions_metres=[round((hi-lo)[i], 4) for i in (0,2,1)],
                       material_count=len(bpy.data.materials),
                       texture_sizes=[list(i.size) for i in bpy.data.images])
    print('POLICE ASSET', name, stats[name])


for name in ['metal_office_desk','painted_wooden_bench','desk_lamp_arm_01','painted_wooden_cabinet']:
    clear(); source=cfg.source/name/(name+'_1k.gltf')
    bpy.ops.import_scene.gltf(filepath=str(source)); flatten_world()
    lo,hi=bounds(); shift=Vector(((lo.x+hi.x)/2,(lo.y+hi.y)/2,lo.z))
    for o in meshes():
        for v in o.data.vertices:v.co-=shift
    for image in bpy.data.images:
        limit=1024 if name=='metal_office_desk' and 'diff' in image.name.lower() else 512
        if max(image.size)>limit:image.scale(limit,limit)
    if name=='desk_lamp_arm_01':
        # Static deployment; one small mesh, no imported animation owner.
        for o in meshes():
            if len(o.data.polygons)>1500:
                bpy.context.view_layer.objects.active=o;mod=o.modifiers.new('Static lamp detail','DECIMATE');mod.ratio=.3
                bpy.ops.object.modifier_apply(modifier=mod.name)
    export(name,source)

for name in ['chair','dining_chair']:
    clear();source=cfg.source/'OfficeSet/objfiles'/(name+'.obj')
    bpy.ops.wm.obj_import(filepath=str(source),forward_axis='NEGATIVE_Z',up_axis='Y');flatten_world()
    # Source uses inches. Preserve its UV atlas rather than a generic tint.
    lo,hi=bounds();shift=Vector(((lo.x+hi.x)/2,(lo.y+hi.y)/2,lo.z))
    mat=bpy.data.materials.new('Gamekorp '+name);mat.use_nodes=True
    bsdf=mat.node_tree.nodes.get('Principled BSDF');bsdf.inputs['Roughness'].default_value=.7
    texture=mat.node_tree.nodes.new('ShaderNodeTexImage');texture.image=bpy.data.images.load(str(cfg.source/'OfficeSet/textures'/(name+'.png')))
    texture.image.scale(512,512)
    mat.node_tree.links.new(texture.outputs['Color'],bsdf.inputs['Base Color'])
    for o in meshes():
        for v in o.data.vertices:v.co=(v.co-shift)*.0254
        o.data.materials.clear();o.data.materials.append(mat)
    export('office_'+name,source)

clear();source=cfg.source/'rotary-phone-original.glb'
bpy.ops.import_scene.gltf(filepath=str(source));flatten_world()
# This source is upright. Lay it down with the dial facing upward; scale its
# handset to 24cm, without counting the extended cable in the phone's width.
handset=next(o for o in meshes() if o.name.startswith('telephone_low_'))
factor=.24/(max(v.co.x for v in handset.data.vertices)-min(v.co.x for v in handset.data.vertices))
rotation=Matrix.Rotation(-math.pi/2,4,'X')
for o in meshes():o.data.transform(rotation)
lo,hi=bounds();shift=Vector((0,(lo.y+hi.y)/2,lo.z))
for o in meshes():
    for v in o.data.vertices:v.co=(v.co-shift)*factor
    if len(o.data.polygons)>1500:
        bpy.context.view_layer.objects.active=o;mod=o.modifiers.new('Static telephone detail','DECIMATE');mod.ratio=.12
        bpy.ops.object.modifier_apply(modifier=mod.name)
for image in bpy.data.images:
    if max(image.size)>512:image.scale(512,512)
export('rotary_phone',source)
(out/'preparation_stats.json').write_text(json.dumps(stats,indent=2)+'\n')
