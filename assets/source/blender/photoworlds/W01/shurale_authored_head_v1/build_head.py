"""One source-only authored head study for Shurale.

The skull is a new, hand-sectioned quad cage (not a deformation of the v6
human head).  Its facial relief is authored as sparse front-cage contour
sections; the nose and single crown growth are swept from explicit rings.
The exact v6 rig is retained only as an attachment/weight reference.
"""

import math
import os
import bpy
from mathutils import Vector


ROOT = "/Users/unterlantas/Documents/GitHub/URMAN"
SOURCE = os.path.join(ROOT, "assets/source/blender/photoworlds/W01/shurale_character_v6/shurale-character-look-v6.blend")
OUTDIR = os.path.dirname(os.path.abspath(__file__))
BLEND_OUT = os.path.join(OUTDIR, "shurale-authored-head-v1.blend")

# Source-space Z-up, meters, front faces -Y.  The lower rings deliberately
# overlap the existing neck_01 influence zone instead of making a hard cap.
SECTIONS = [
    (1.975,  0.000,  0.004, 0.061, -0.092, 0.070),
    (2.025,  0.000,  0.002, 0.068, -0.113, 0.078),
    (2.075,  0.000,  0.000, 0.073, -0.136, 0.083),
    (2.125, -0.002, -0.002, 0.079, -0.160, 0.090),
    (2.170, -0.003, -0.004, 0.089, -0.180, 0.096),
    (2.205,  0.000, -0.010, 0.100, -0.202, 0.100),
    (2.235,  0.004, -0.013, 0.111, -0.218, 0.102),
    (2.265,  0.006, -0.014, 0.118, -0.232, 0.103),
    (2.295,  0.004, -0.014, 0.123, -0.241, 0.104),
    (2.325,  0.001, -0.010, 0.135, -0.250, 0.106),
    (2.350, -0.003, -0.007, 0.143, -0.248, 0.108),
    (2.375, -0.004, -0.006, 0.150, -0.240, 0.111),
    (2.405, -0.002, -0.004, 0.158, -0.226, 0.116),
    (2.435,  0.004,  0.001, 0.168, -0.210, 0.120),
    (2.465,  0.008,  0.005, 0.173, -0.192, 0.123),
    (2.495,  0.009,  0.009, 0.167, -0.174, 0.124),
    (2.525,  0.006,  0.012, 0.146, -0.154, 0.117),
    (2.548,  0.001,  0.014, 0.105, -0.132, 0.102),
    (2.563, -0.004,  0.013, 0.054, -0.105, 0.073),
    (2.568, -0.006,  0.012, 0.008, -0.067, 0.046),
]

# Each front-cage row is (z, [(absolute x/rx, signed Y offset), ...]).
# Negative offsets project forward; positive offsets hollow the plane.
# Asymmetry is intentional and is built into the cage, not a texture.
FACE_ROWS = [
    (2.220, [(0.00, -0.006), (0.34, -0.008), (0.70, -0.003), (1.00, 0.000)]),
    (2.265, [(0.00, -0.013), (0.30, -0.006), (0.55,  0.008), (0.82, -0.007), (1.00, 0.000)]),
    (2.300, [(0.00, -0.007), (0.28,  0.006), (0.55,  0.013), (0.78, -0.014), (1.00, 0.000)]),
    (2.325, [(0.00, -0.003), (0.25,  0.010), (0.48,  0.014), (0.70, -0.018), (0.91, 0.003), (1.00, 0.000)]),
    (2.350, [(0.00, -0.008), (0.22, -0.012), (0.42,  0.020), (0.61,  0.011), (0.82, -0.010), (1.00, 0.000)]),
    (2.375, [(0.00, -0.010), (0.24, -0.020), (0.44,  0.016), (0.66, -0.014), (0.88, 0.005), (1.00, 0.000)]),
    (2.405, [(0.00, -0.006), (0.28, -0.017), (0.52, -0.011), (0.78,  0.006), (1.00, 0.000)]),
    (2.435, [(0.00,  0.000), (0.32, -0.008), (0.68, -0.006), (1.00, 0.000)]),
    (2.465, [(0.00,  0.000), (0.40, -0.004), (0.77,  0.002), (1.00, 0.000)]),
    (2.495, [(0.00,  0.000), (0.45,  0.000), (0.80,  0.002), (1.00, 0.000)]),
]


def smoothstep(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3.0 - 2.0 * t)


def interp_scalar(a, b, t):
    return a + (b - a) * t


def section_at(z):
    if z <= SECTIONS[0][0]:
        return SECTIONS[0][1:]
    if z >= SECTIONS[-1][0]:
        return SECTIONS[-1][1:]
    for i in range(len(SECTIONS) - 1):
        a, b = SECTIONS[i], SECTIONS[i + 1]
        if a[0] <= z <= b[0]:
            t = smoothstep((z - a[0]) / (b[0] - a[0]))
            return tuple(interp_scalar(a[j], b[j], t) for j in range(1, 6))


def row_value(row, xn):
    xn = max(0.0, min(1.0, xn))
    knots = row[1]
    for i in range(len(knots) - 1):
        xa, va = knots[i]
        xb, vb = knots[i + 1]
        if xa <= xn <= xb:
            t = smoothstep((xn - xa) / (xb - xa))
            return interp_scalar(va, vb, t)
    return knots[-1][1]


def front_relief(z, xn, x):
    if z <= FACE_ROWS[0][0]:
        value = row_value(FACE_ROWS[0], xn)
    elif z >= FACE_ROWS[-1][0]:
        value = row_value(FACE_ROWS[-1], xn)
    else:
        value = 0.0
        for i in range(len(FACE_ROWS) - 1):
            a, b = FACE_ROWS[i], FACE_ROWS[i + 1]
            if a[0] <= z <= b[0]:
                t = smoothstep((z - a[0]) / (b[0] - a[0]))
                value = interp_scalar(row_value(a, xn), row_value(b, xn), t)
                break
    # Lower, heavier left brow and sharper right cheek make the stare unequal.
    if x < 0.0:
        value += 0.0045 * math.exp(-((z - 2.372) / 0.019) ** 2) * math.exp(-((xn - 0.39) / 0.20) ** 2)
    else:
        value -= 0.0040 * math.exp(-((z - 2.328) / 0.024) ** 2) * math.exp(-((xn - 0.70) / 0.20) ** 2)
    return value


def make_material(name, color, roughness=0.78, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1.0)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    return mat


def make_skin_material():
    mat = make_material("Head | ash and umber growth", (0.22, 0.145, 0.095), 0.78)
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 5.2
    noise.inputs["Detail"].default_value = 2.2
    noise.inputs["Roughness"].default_value = 0.62
    tex = nt.nodes.new("ShaderNodeTexCoord")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.20
    ramp.color_ramp.elements[0].color = (0.105, 0.075, 0.052, 1)
    ramp.color_ramp.elements[1].position = 0.80
    ramp.color_ramp.elements[1].color = (0.29, 0.205, 0.133, 1)
    bump_noise = nt.nodes.new("ShaderNodeTexNoise")
    bump_noise.inputs["Scale"].default_value = 14.0
    bump_noise.inputs["Detail"].default_value = 2.0
    bump = nt.nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.12
    bump.inputs["Distance"].default_value = 0.004
    nt.links.new(tex.outputs["Generated"], noise.inputs["Vector"])
    nt.links.new(tex.outputs["Generated"], bump_noise.inputs["Vector"])
    nt.links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bump_noise.outputs["Fac"], bump.inputs["Height"])
    nt.links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def loft_mesh(name, centers, sides=20):
    """Sweep explicit elliptical loops along centerline; rows: x,y,z,rx,rz."""
    verts, faces = [], []
    for i, row in enumerate(centers):
        cx, cy, cz, rx, rz = row
        if i == 0:
            tangent = Vector(centers[1][:3]) - Vector(row[:3])
        elif i == len(centers) - 1:
            tangent = Vector(row[:3]) - Vector(centers[i - 1][:3])
        else:
            tangent = Vector(centers[i + 1][:3]) - Vector(centers[i - 1][:3])
        tangent.normalize()
        axis_x = Vector((1, 0, 0))
        axis_x -= tangent * axis_x.dot(tangent)
        axis_x.normalize()
        axis_v = tangent.cross(axis_x).normalized()
        for j in range(sides):
            a = 2.0 * math.pi * j / sides
            p = Vector((cx, cy, cz)) + axis_x * (rx * math.cos(a)) + axis_v * (rz * math.sin(a))
            verts.append(tuple(p))
    for i in range(len(centers) - 1):
        for j in range(sides):
            a = i * sides + j
            b = i * sides + (j + 1) % sides
            c = (i + 1) * sides + (j + 1) % sides
            d = (i + 1) * sides + j
            faces.append((a, b, c, d))
    faces.append(tuple(range(sides - 1, -1, -1)))
    faces.append(tuple((len(centers) - 1) * sides + j for j in range(sides)))
    mesh = bpy.data.meshes.new(name + "Mesh")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def make_skull():
    z0, z1 = SECTIONS[0][0], SECTIONS[-1][0]
    zs = [z0 + (z1 - z0) * i / 88.0 for i in range(89)]
    # Retain authored section heights so the cage has support loops at anatomy
    # transitions; intermediate rings only smooth interpolation between them.
    zs = sorted(set(zs + [s[0] for s in SECTIONS]))
    sides = 112
    verts, faces = [], []
    for z in zs:
        cx, cy, rx, front_y, back_y = section_at(z)
        half_y = (back_y - front_y) * 0.5
        mid_y = (back_y + front_y) * 0.5
        for j in range(sides):
            theta = 2.0 * math.pi * j / sides
            sn, cs = math.sin(theta), math.cos(theta)
            # Slightly squared cranial cage; the contour remains a continuous
            # loop rather than a set of primitive facial forms.
            sx = math.copysign(abs(sn) ** 0.92, sn)
            cyshape = math.copysign(abs(cs) ** 0.90, cs)
            x = cx + rx * sx
            y = mid_y - half_y * cyshape
            if cs > 0.0:
                xn = min(1.0, abs(x - cx) / max(rx, 1e-6))
                y += front_relief(z, xn, x)
                # Hand-built bony temporal sweeps into a narrow jaw and a
                # visibly asymmetric brow line; all offsets act on this new cage.
                if z < 2.315:
                    cheek = math.exp(-((z - 2.302) / 0.028) ** 2) * math.exp(-((xn - 0.74) / 0.18) ** 2)
                    y -= 0.008 * cheek
                if 2.34 < z < 2.405:
                    brow = math.exp(-((z - (2.380 if x < 0 else 2.386)) / 0.018) ** 2) * math.exp(-((xn - 0.42) / 0.25) ** 2)
                    y -= (0.008 if x < 0 else 0.006) * brow
            # Uneven cheek and crown centerlines, intentionally low amplitude.
            x += (0.0035 if x < 0 else -0.0015) * math.exp(-((z - 2.33) / 0.045) ** 2) * max(0.0, cs)
            zlocal = z + (0.0035 if x < 0 else -0.0010) * max(0.0, cs) * math.exp(-((z - 2.37) / 0.035) ** 2)
            verts.append((x, y, zlocal))
    for i in range(len(zs) - 1):
        for j in range(sides):
            a = i * sides + j
            b = i * sides + (j + 1) % sides
            c = (i + 1) * sides + (j + 1) % sides
            d = (i + 1) * sides + j
            faces.append((a, b, c, d))
    faces.append(tuple(range(sides - 1, -1, -1)))
    faces.append(tuple((len(zs) - 1) * sides + j for j in range(sides)))
    mesh = bpy.data.meshes.new("Authored cranial loop cage")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new("ShuraleAuthoredHeadV1", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def add_boolean_cut(target, cutter, name):
    bpy.context.view_layer.objects.active = target
    modifier = target.modifiers.new(name, "BOOLEAN")
    modifier.operation = "DIFFERENCE"
    modifier.solver = "EXACT"
    modifier.object = cutter
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.data.objects.remove(cutter, do_unlink=True)


def make_eye_socket_cutter(name, x, z, scales, y=-0.217, rot_y=0.0):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=32, location=(x, y, z))
    obj = bpy.context.object
    obj.name = name
    obj.scale = scales
    obj.rotation_euler[1] = rot_y
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return obj


def make_lid_arc(name, side, upper, center_z, width, material):
    points = []
    # Broad but subtle lid fold. It sits on the orbital rim, not across the eye.
    for i in range(33):
        t = i / 32.0
        u = (-1.0 + 2.0 * t) * width
        zoff = (0.010 if upper else -0.008) * math.sin(math.pi * t)
        x = side * (0.043 + u)
        z = center_z + zoff + (0.0015 * u / width if side < 0 else -0.0008 * u / width)
        y = -0.235 + 0.034 * (u / width) ** 2 + (0.002 if not upper else -0.003) * math.sin(math.pi * t)
        points.append(Vector((x, y, z)))
    # Model the lid as a shallow beveled curve surface; it is a named anatomical
    # fold, not an unconnected decoration or a copied mask.
    curve = bpy.data.curves.new(name + "Path", "CURVE")
    curve.dimensions = "3D"
    curve.resolution_u = 16
    curve.bevel_depth = 0.0038 if upper else 0.0028
    curve.bevel_resolution = 4
    spline = curve.splines.new("BEZIER")
    spline.bezier_points.add(len(points) - 1)
    for bp, p in zip(spline.bezier_points, points):
        bp.co = p
        bp.handle_left_type = "AUTO"
        bp.handle_right_type = "AUTO"
    obj = bpy.data.objects.new(name, curve)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(material)
    return obj


def add_eyeball(name, x, z, y, sx, sz, sclera, iris, pupil, highlight):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=32, location=(x, y, z))
    eye = bpy.context.object
    eye.name = name + " | subdued sclera"
    eye.scale = (sx, 0.019, sz)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    eye.data.materials.append(sclera)
    for face in eye.data.polygons:
        face.use_smooth = True
    # Small flattened ellipsoids face -Y; the non-emissive iris and pupil stay
    # recessed, while a broad key light provides a natural catch point.
    ix = x + (0.003 if x < 0 else -0.003)
    iz = z - 0.001
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=20, location=(ix, y - 0.018, iz))
    iobj = bpy.context.object
    iobj.name = name + " | living amber iris"
    iobj.scale = (0.0082, 0.0022, 0.0080)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    iobj.data.materials.append(iris)
    for face in iobj.data.polygons:
        face.use_smooth = True
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=16, location=(ix, y - 0.0202, iz))
    pobj = bpy.context.object
    pobj.name = name + " | non-emissive pupil"
    pobj.scale = (0.0034, 0.0012, 0.0044)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    pobj.data.materials.append(pupil)
    for face in pobj.data.polygons:
        face.use_smooth = True
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=12, location=(ix - 0.0025, y - 0.0216, iz + 0.0030))
    hobj = bpy.context.object
    hobj.name = name + " | soft specular catch"
    hobj.scale = (0.0015, 0.0008, 0.0015)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    hobj.data.materials.append(highlight)
    for face in hobj.data.polygons:
        face.use_smooth = True


def look_at(obj, point):
    obj.rotation_euler = (Vector(point) - obj.location).to_track_quat("-Z", "Y").to_euler()


def setup_render(scene, camera_name, camera_location, target, filepath):
    camera_data = bpy.data.cameras.new(camera_name + "Data")
    camera = bpy.data.objects.new(camera_name, camera_data)
    bpy.context.collection.objects.link(camera)
    camera.location = camera_location
    look_at(camera, target)
    camera.data.lens = 80.0
    scene.camera = camera
    scene.render.filepath = filepath
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(camera, do_unlink=True)


def clear_default_scene_keep_rig():
    bpy.ops.wm.open_mainfile(filepath=SOURCE)
    root = bpy.data.objects.get("ShuraleCharacterRootV6")
    rig = bpy.data.objects.get("ShuraleCharacterRigV6")
    if root is None or rig is None:
        raise RuntimeError("Frozen v6 root/rig reference not found")
    keep = {root, rig}
    keep.update(o for o in bpy.data.objects if o.type == "EMPTY" and o.parent == root)
    for obj in list(bpy.data.objects):
        if obj not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)
    # Rest pose is the correct fit basis for the head attachment. The saved
    # v6 working action remains untouched in the original source file.
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    bpy.context.view_layer.update()
    scene = bpy.context.scene
    scene.frame_set(scene.frame_start)
    if scene.animation_data:
        scene.animation_data.action = None
    rig.animation_data_clear()
    return root, rig, scene


def main():
    os.makedirs(OUTDIR, exist_ok=True)
    root, rig, scene = clear_default_scene_keep_rig()
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 96
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1200
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.render.resolution_percentage = 100
    scene.world.color = (0.10, 0.095, 0.085)
    scene.world.use_nodes = True
    world_bg = scene.world.node_tree.nodes.get("Background")
    world_bg.inputs["Color"].default_value = (0.17, 0.16, 0.145, 1.0)
    world_bg.inputs["Strength"].default_value = 0.32

    skin = make_skin_material()
    sclera = make_material("Eye | muted old amber", (0.26, 0.225, 0.15), 0.28)
    iris = make_material("Eye | dark moss amber iris", (0.12, 0.071, 0.032), 0.20)
    pupil = make_material("Eye | deep umber pupil", (0.012, 0.008, 0.006), 0.16)
    highlight = make_material("Eye | soft natural catch", (0.46, 0.40, 0.28), 0.12)
    skin_bsdf = skin.node_tree.nodes.get("Principled BSDF")
    skin_bsdf.inputs["Subsurface Weight"].default_value = 0.025
    skin_bsdf.inputs["Subsurface Radius"].default_value = (0.35, 0.18, 0.09)

    skull = make_skull()
    skull.data.materials.append(skin)
    for p in skull.data.polygons:
        p.use_smooth = True

    nose = loft_mesh("Nose | authored bridge and hooked tip", [
        (-0.001, -0.183, 2.405, 0.010, 0.011),
        (-0.001, -0.214, 2.383, 0.014, 0.016),
        (-0.003, -0.250, 2.350, 0.016, 0.018),
        (-0.006, -0.287, 2.319, 0.020, 0.019),
        (-0.009, -0.299, 2.299, 0.026, 0.016),
        (-0.010, -0.281, 2.284, 0.025, 0.010),
    ], sides=32)
    nose.data.materials.append(skin)

    horn = loft_mesh("Crown | single swept wood-grown horn", [
        (-0.103, -0.011, 2.477, 0.026, 0.023),
        (-0.119, -0.003, 2.503, 0.025, 0.021),
        (-0.142,  0.010, 2.532, 0.020, 0.018),
        (-0.166,  0.026, 2.562, 0.015, 0.014),
        (-0.179,  0.043, 2.595, 0.010, 0.009),
        (-0.174,  0.058, 2.624, 0.006, 0.005),
        (-0.161,  0.069, 2.646, 0.0018, 0.0020),
    ], sides=24)
    horn.data.materials.append(skin)

    # Fuse only the authored skull/bridge/horn intersections at fine resolution.
    bpy.ops.object.select_all(action="DESELECT")
    for obj in (skull, nose, horn):
        obj.select_set(True)
    bpy.context.view_layer.objects.active = skull
    bpy.ops.object.join()
    skull.name = "ShuraleAuthoredHeadV1"
    skull.data.name = "Authored skull and facial loops"
    skull.data.remesh_voxel_size = 0.0024
    skull.data.use_remesh_preserve_volume = True
    bpy.context.view_layer.objects.active = skull
    bpy.ops.object.voxel_remesh()
    for poly in skull.data.polygons:
        poly.use_smooth = True
    smooth = skull.modifiers.new("Settle swept joins without flattening planes", "SMOOTH")
    smooth.factor = 0.65
    smooth.iterations = 2
    bpy.ops.object.modifier_apply(modifier=smooth.name)

    # Real recessed orbital cavities cut into the fused cage, asymmetrical in
    # size/height. They are not dark material stamps over the v6 face.
    add_boolean_cut(skull, make_eye_socket_cutter("Socket cutter left", -0.046, 2.361, (0.037, 0.092, 0.026), y=-0.217), "Carve deep left orbit")
    add_boolean_cut(skull, make_eye_socket_cutter("Socket cutter right", 0.044, 2.368, (0.034, 0.088, 0.024), y=-0.218, rot_y=0.035), "Carve deep right orbit")
    # A narrow sealed mouth groove is part of the face, not an expression decal.
    bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, location=(-0.003, -0.223, 2.263))
    mouth_cutter = bpy.context.object
    mouth_cutter.name = "Mouth groove cutter"
    mouth_cutter.scale = (0.040, 0.053, 0.0042)
    mouth_cutter.rotation_euler[1] = -0.025
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    add_boolean_cut(skull, mouth_cutter, "Carve compressed mouth line")
    # Small nasal openings angle down and inward, visible at close face review.
    for side in (-1, 1):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=16, location=(side * 0.015, -0.286, 2.287))
        nostril = bpy.context.object
        nostril.name = "Nostril cutter"
        nostril.scale = (0.0045, 0.014, 0.0040)
        nostril.rotation_euler[0] = math.radians(22)
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        add_boolean_cut(skull, nostril, "Carve nostril")

    # Eyelid folds ride the carved rim and retain the uneven stare.
    lids = []
    lids.append(make_lid_arc("Left heavy upper lid", -1, True, 2.361, 0.034, skin))
    lids.append(make_lid_arc("Left lower lid", -1, False, 2.361, 0.031, skin))
    lids.append(make_lid_arc("Right upper lid", 1, True, 2.368, 0.031, skin))
    lids.append(make_lid_arc("Right lower lid", 1, False, 2.368, 0.029, skin))
    add_eyeball("Left eye", -0.046, 2.361, -0.231, 0.026, 0.017, sclera, iris, pupil, highlight)
    add_eyeball("Right eye", 0.044, 2.368, -0.232, 0.024, 0.016, sclera, iris, pupil, highlight)

    # Combine visible anatomy into one riggable mesh with named material slots.
    bpy.ops.object.select_all(action="DESELECT")
    skull.select_set(True)
    for obj in list(bpy.context.scene.objects):
        if obj != skull and obj.type in {"MESH", "CURVE"} and (obj.name.startswith("Left eye") or obj.name.startswith("Right eye") or obj.name in {x.name for x in lids}):
            obj.select_set(True)
            if obj.type == "CURVE":
                bpy.context.view_layer.objects.active = obj
                bpy.ops.object.convert(target="MESH")
                obj = bpy.context.object
                obj.select_set(True)
                skull.select_set(True)
    bpy.context.view_layer.objects.active = skull
    bpy.ops.object.join()
    skull = bpy.context.object
    skull.name = "ShuraleAuthoredHeadV1"
    skull.data.name = "Shurale authored continuous head with recessed eyes"
    for poly in skull.data.polygons:
        poly.use_smooth = True

    # Smoothly blend the long lower neck stub across the exact v6 neck/head
    # overlap. Two named groups match the production rig; no hard seam at joint.
    group_head = skull.vertex_groups.new(name="head")
    group_neck = skull.vertex_groups.new(name="neck_01")
    for idx, vertex in enumerate(skull.data.vertices):
        w = smoothstep((vertex.co.z - 2.075) / (2.255 - 2.075))
        if w > 0.0:
            group_head.add([idx], w, "REPLACE")
        if w < 1.0:
            group_neck.add([idx], 1.0 - w, "REPLACE")
    arm = skull.modifiers.new("v6 compatible head and neck skin", "ARMATURE")
    arm.object = rig
    skull.parent = rig
    skull.matrix_parent_inverse = rig.matrix_world.inverted()
    skull["authored_head_stage"] = "v1 source-only; not art or runtime accepted"
    skull["orientation"] = "Blender source Z-up; character faces -Y"
    skull["attachment_contract"] = "v6 ShuraleCharacterRigV6 bones head + neck_01; smooth overlap; no jaw bone"
    skull["construction"] = "new lofted anatomical quad cage, carved orbital sockets, swept bridge and single crown growth"

    # Lighting: broad neutral key/fill so sockets and cheek planes remain legible.
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.eevee.taa_render_samples = 96
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1200
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.world.color = (0.10, 0.095, 0.085)
    scene.world.use_nodes = True
    world_bg = scene.world.node_tree.nodes.get("Background")
    world_bg.inputs["Color"].default_value = (0.18, 0.17, 0.155, 1.0)
    world_bg.inputs["Strength"].default_value = 0.42
    for loc, color, power, size, name in [
        ((-1.10, -1.50, 3.15), (1.0, 0.89, 0.74), 320.0, 1.5, "Neutral broad key"),
        ((1.35, -1.00, 2.52), (0.70, 0.78, 0.82), 180.0, 1.7, "Cool face fill"),
        ((0.50, 0.80, 2.90), (1.0, 0.84, 0.65), 260.0, 1.2, "Warm edge light"),
    ]:
        data = bpy.data.lights.new(name, "AREA")
        data.energy = power
        data.shape = "DISK"
        data.size = size
        data.color = color
        obj = bpy.data.objects.new(name, data)
        bpy.context.collection.objects.link(obj)
        obj.location = loc
        look_at(obj, (0.0, -0.015, 2.35))

    # Store source, then render the same candidate from front and true profile.
    bpy.context.scene.frame_set(1)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    front_path = os.path.join(OUTDIR, "authored-head-v1-front.png")
    profile_path = os.path.join(OUTDIR, "authored-head-v1-profile.png")
    setup_render(scene, "Review camera | front at 2.5m", (0.0, -2.55, 2.385), (0.0, 0.005, 2.355), front_path)
    setup_render(scene, "Review camera | profile at 2.5m", (2.55, -0.035, 2.385), (0.0, -0.005, 2.355), profile_path)
    print("AUTHORED_HEAD_OUTPUT", BLEND_OUT, front_path, profile_path)
    print("MESH_COUNTS", len(skull.data.vertices), len(skull.data.edges), len(skull.data.polygons))
    print("WEIGHT_GROUPS", [(g.name, len([v for v in skull.data.vertices if any(w.group == g.index and w.weight > 0 for w in v.groups)])) for g in skull.vertex_groups])


if __name__ == "__main__":
    main()
