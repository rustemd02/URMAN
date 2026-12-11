"""Build an original, rigged W01 Shurale candidate (anatomy topology study).

Run from the repository root with the pinned Blender 4.5 binary:
  <repo>/.tools/blender/Blender.app/Contents/MacOS/Blender --background \
      --python assets/source/blender/photoworlds/W01/shurale_v2.py -- \
      --source-dir assets/source/blender/photoworlds/W01

This finite asset producer writes only the named source outputs below. The GLB
is staged beside the editable source until runtime promotion is coordinated.
Camera, floor and lights are preview-only and excluded from the GLB.
"""

from __future__ import annotations

import argparse
import array
import hashlib
import json
import math
import struct
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector


ASSET_ID = "A-SHURALE"
ASSET_VERSION = "shurale_v2"
PREVIOUS_REJECTED_CANDIDATE_SHA256 = "99eedfbb186a50983c7609e347d3be2089ab7175bd8a4b5ee04d0d700c275b56"
FIRST_REJECTED_CANDIDATE_SHA256 = "8165172b5d725b6d7ad4638b220966ab9e8b0cb876cbcc5e7cca002d8a4aceb0"
RUNTIME_RELATIVE_PATH = "game/assets/photoworlds/shurale/shurale_v1.glb"
HEIGHT_METRES = 2.35
FPS = 24
ALBEDO_SIZE = 2048
MASK_SIZE = 1024
EXPECTED_CLIPS = ("work", "noticed", "gesture", "speak", "yield", "step", "idle")


def parse_args():
    tail = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-dir", type=Path, required=True)
    return parser.parse_args(tail)


def project_root() -> Path:
    return Path(__file__).resolve().parents[5]


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def srgb_to_linear(value: float) -> float:
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def hex_color(value: str):
    rgb = tuple(int(value[index:index + 2], 16) / 255.0 for index in (0, 2, 4))
    return tuple(srgb_to_linear(channel) for channel in rgb) + (1.0,)


def reset_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    for datablocks in (bpy.data.meshes, bpy.data.curves, bpy.data.materials, bpy.data.actions,
                       bpy.data.images, bpy.data.cameras, bpy.data.lights, bpy.data.armatures):
        for datablock in list(datablocks):
            if datablock.users == 0:
                datablocks.remove(datablock)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    bpy.context.preferences.filepaths.save_version = 0
    scene.render.fps = FPS
    scene.frame_start = 0
    scene.frame_end = 30
    scene.frame_set(0)
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 1100
    scene.render.resolution_y = 1300
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "AgX"
    scene.world.color = (0.03, 0.06, 0.065)


def create_atlas(source_dir: Path, size: int, mask: bool = False):
    """Create a restrained, directional project-original material map."""
    name = "Shurale_RoughnessMask_1K" if mask else "Shurale_PainterlyAlbedo_2K"
    image = bpy.data.images.new(name=name, width=size, height=size, alpha=False, float_buffer=False)
    image.colorspace_settings.name = "Non-Color" if mask else "sRGB"
    pixels = array.array("f")
    tau = math.tau
    if mask:
        for y in range(size):
            fy = y / size
            for x in range(size):
                fx = x / size
                grain = (0.045 * math.sin(tau * (fx * 39.0 + 0.15 * math.sin(fy * 8.0)))
                         + 0.026 * math.sin(tau * (fx * 111.0 - fy * 0.36))
                         + 0.018 * math.sin(tau * (fx * 19.0 + fy * 22.0)))
                value = max(0.58, min(0.97, 0.82 + grain))
                pixels.extend((value, value, value, 1.0))
        filename = "shurale_v2_mask_1k.png"
    else:
        for y in range(size):
            fy = y / size
            for x in range(size):
                fx = x / size
                # Long pigment strokes stay legible at ordinary character scale.
                broad = (0.035 * math.sin(tau * (fx * 8.0 + 0.16 * math.sin(fy * 6.0)))
                         + 0.024 * math.sin(tau * (fx * 21.0 - fy * 0.28))
                         + 0.014 * math.sin(tau * (fx * 47.0 + 0.06 * math.sin(fy * 16.0)))
                         + 0.011 * math.sin(tau * (fy * 15.0 + fx * 11.0)))
                weather = 0.018 * math.sin(tau * (fx * 3.2 + fy * 1.7))
                fine = 0.006 * math.sin(tau * (fx * 169.0 + fy * 83.0))
                green = max(0.15, min(0.34, 0.235 + broad + weather + fine))
                red = max(0.13, min(0.29, 0.192 + broad * 0.78 + weather * 0.7 + fine))
                blue = max(0.11, min(0.26, 0.166 + broad * 0.58 + weather * 0.35 + fine * 0.7))
                pixels.extend((red, green, blue, 1.0))
        filename = "shurale_v2_albedo_2k.png"
    image.pixels.foreach_set(pixels)
    image.filepath_raw = str(source_dir / filename)
    image.file_format = "PNG"
    image.save()
    image.pack()
    return image, source_dir / filename


class MeshBuilder:
    def __init__(self, material_names):
        self.vertices = []
        self.faces = []
        self.material_indices = []
        self.material_index = {name: index for index, name in enumerate(material_names)}

    def _face(self, indices, material):
        self.faces.append(tuple(indices))
        self.material_indices.append(self.material_index[material])

    def ellipsoid(self, center, scale, material, segments=32, rings=20, rotation_z=0.0, organic=0.0):
        # Keep the authored rounded forms within the passport's character budget.
        # Small facial details retain at least 8 x 8 samples.
        segments = max(8, int(round(segments * 0.90 / 2.0)) * 2)
        rings = max(8, int(round(rings * 0.90 / 2.0)) * 2)
        center = Vector(center)
        start = len(self.vertices)
        self.vertices.append(tuple(center + Vector((0.0, 0.0, scale[2]))))
        for ring in range(1, rings):
            phi = math.pi * ring / rings
            sp, cp = math.sin(phi), math.cos(phi)
            for segment in range(segments):
                theta = math.tau * segment / segments
                ripple = 1.0 + organic * (0.55 * math.sin(theta * 3.0 + phi * 2.0)
                                          + 0.28 * math.sin(theta * 5.0 - phi * 3.0))
                x = scale[0] * sp * math.cos(theta) * ripple
                y = scale[1] * sp * math.sin(theta) * ripple
                rz = rotation_z
                px = x * math.cos(rz) - y * math.sin(rz)
                py = x * math.sin(rz) + y * math.cos(rz)
                self.vertices.append((center.x + px, center.y + py, center.z + scale[2] * cp))
        bottom = len(self.vertices)
        self.vertices.append(tuple(center - Vector((0.0, 0.0, scale[2]))))
        first_ring = start + 1
        for segment in range(segments):
            self._face((start, first_ring + segment, first_ring + (segment + 1) % segments), material)
        for ring in range(rings - 2):
            row0 = first_ring + ring * segments
            row1 = row0 + segments
            for segment in range(segments):
                nxt = (segment + 1) % segments
                self._face((row0 + segment, row1 + segment, row1 + nxt, row0 + nxt), material)
        last_ring = first_ring + (rings - 2) * segments
        for segment in range(segments):
            self._face((last_ring + segment, bottom, last_ring + (segment + 1) % segments), material)

    @staticmethod
    def _catmull(a, b, c, d, t):
        return 0.5 * ((2.0 * b) + (-a + c) * t
                      + (2.0 * a - 5.0 * b + 4.0 * c - d) * t * t
                      + (-a + 3.0 * b - 3.0 * c + d) * t * t * t)

    def tube(self, points, radii, material, sides=12, subdivisions=4, caps=True):
        """Sweep a soft, tapered surface through authored control points."""
        sides = max(8, int(round(sides * 0.90 / 2.0)) * 2)
        subdivisions = max(3, int(round(subdivisions * 0.80)))
        points = [Vector(point) for point in points]
        radii = list(radii)
        samples = []
        sample_radii = []
        for index in range(len(points) - 1):
            p0 = points[max(0, index - 1)]
            p1, p2 = points[index], points[index + 1]
            p3 = points[min(len(points) - 1, index + 2)]
            r0 = radii[max(0, index - 1)]
            r1, r2 = radii[index], radii[index + 1]
            r3 = radii[min(len(radii) - 1, index + 2)]
            for step in range(subdivisions):
                t = step / subdivisions
                samples.append(Vector(tuple(self._catmull(p0[axis], p1[axis], p2[axis], p3[axis], t)
                                            for axis in range(3))))
                sample_radii.append(max(0.001, self._catmull(r0, r1, r2, r3, t)))
        samples.append(points[-1])
        sample_radii.append(radii[-1])
        start = len(self.vertices)
        for index, (center, radius) in enumerate(zip(samples, sample_radii)):
            if index == 0:
                tangent = (samples[1] - samples[0]).normalized()
            elif index == len(samples) - 1:
                tangent = (samples[-1] - samples[-2]).normalized()
            else:
                tangent = (samples[index + 1] - samples[index - 1]).normalized()
            reference = Vector((0.0, 1.0, 0.0))
            if abs(tangent.dot(reference)) > 0.92:
                reference = Vector((1.0, 0.0, 0.0))
            normal = tangent.cross(reference).normalized()
            binormal = tangent.cross(normal).normalized()
            for side in range(sides):
                angle = math.tau * side / sides
                offset = radius * (math.cos(angle) * normal + math.sin(angle) * binormal)
                self.vertices.append(tuple(center + offset))
        for index in range(len(samples) - 1):
            row0 = start + index * sides
            row1 = row0 + sides
            for side in range(sides):
                nxt = (side + 1) % sides
                self._face((row0 + side, row0 + nxt, row1 + nxt, row1 + side), material)
        if caps:
            for end_index, reverse in ((0, True), (len(samples) - 1, False)):
                center_index = len(self.vertices)
                self.vertices.append(tuple(samples[end_index]))
                row = start + end_index * sides
                for side in range(sides):
                    nxt = (side + 1) % sides
                    face = (center_index, row + side, row + nxt)
                    self._face(tuple(reversed(face)) if reverse else face, material)

    def loft(self, profiles, material, sides=48, subdivisions=3, organic=0.0):
        """Create a closed, softly varying vertical body form."""
        sides = max(32, int(round(sides * 0.85 / 2.0)) * 2)
        profiles = [tuple(row) for row in profiles]
        samples = []
        for index in range(len(profiles) - 1):
            p0 = profiles[max(0, index - 1)]
            p1, p2 = profiles[index], profiles[index + 1]
            p3 = profiles[min(len(profiles) - 1, index + 2)]
            for step in range(subdivisions):
                t = step / subdivisions
                samples.append(tuple(self._catmull(p0[axis], p1[axis], p2[axis], p3[axis], t)
                                     for axis in range(5)))
        samples.append(profiles[-1])
        base = len(self.vertices)
        for ring, (z, cx, cy, rx, ry) in enumerate(samples):
            for side in range(sides):
                theta = math.tau * side / sides
                ripple = 1.0 + organic * (0.5 * math.sin(theta * 3.0 + ring * 0.32)
                                          + 0.25 * math.sin(theta * 5.0 - ring * 0.19))
                self.vertices.append((cx + rx * math.cos(theta) * ripple,
                                      cy + ry * math.sin(theta) * ripple, z))
        for ring in range(len(samples) - 1):
            row0 = base + ring * sides
            row1 = row0 + sides
            for side in range(sides):
                nxt = (side + 1) % sides
                self._face((row0 + side, row0 + nxt, row1 + nxt, row1 + side), material)
        bottom = len(self.vertices)
        self.vertices.append((profiles[0][1], profiles[0][2], profiles[0][0]))
        top = len(self.vertices)
        self.vertices.append((profiles[-1][1], profiles[-1][2], profiles[-1][0]))
        for side in range(sides):
            nxt = (side + 1) % sides
            self._face((bottom, base + nxt, base + side), material)
            row = base + (len(samples) - 1) * sides
            self._face((top, row + side, row + nxt), material)


def _gaussian(value, center, radius):
    return math.exp(-0.5 * ((value - center) / radius) ** 2)


def add_anatomical_torso(builder: MeshBuilder):
    """Profile a rib cage, waist and pelvis as one authored surface, without voxel fusion."""
    profiles = [
        (0.735, 0.000, 0.006, 0.074, 0.074),
        (0.835, -0.004, 0.006, 0.132, 0.106),
        (0.955, -0.014, 0.001, 0.186, 0.128),
        (1.055, -0.017, -0.003, 0.171, 0.119),
        (1.145, -0.014, -0.006, 0.133, 0.096),
        (1.240, -0.010, -0.009, 0.158, 0.104),
        (1.345, -0.008, -0.010, 0.189, 0.126),
        (1.455, -0.004, -0.010, 0.215, 0.139),
        (1.555, 0.004, -0.008, 0.231, 0.128),
        (1.630, 0.008, -0.003, 0.210, 0.114),
        (1.690, 0.005, 0.000, 0.153, 0.096),
        (1.770, 0.001, 0.003, 0.092, 0.075),
        (1.875, -0.002, 0.006, 0.077, 0.073),
        (1.965, -0.004, 0.009, 0.068, 0.064),
    ]
    sides = 72
    subdivisions = 4
    samples = []
    for index in range(len(profiles) - 1):
        p0 = profiles[max(0, index - 1)]
        p1, p2 = profiles[index], profiles[index + 1]
        p3 = profiles[min(len(profiles) - 1, index + 2)]
        for step in range(subdivisions):
            t = step / subdivisions
            samples.append(tuple(MeshBuilder._catmull(p0[axis], p1[axis], p2[axis], p3[axis], t)
                                 for axis in range(5)))
    samples.append(profiles[-1])
    start = len(builder.vertices)
    for z, cx, cy, rx, ry in samples:
        for side in range(sides):
            theta = math.tau * side / sides
            x = cx + rx * math.cos(theta)
            y = cy + ry * math.sin(theta)
            front = max(0.0, -math.sin(theta)) ** 3
            chest = _gaussian(z, 1.485, 0.13)
            pectoral = 0.022 * chest * (0.76 + 0.24 * _gaussian(abs(x), 0.094, 0.10))
            sternum = 0.007 * _gaussian(x, 0.0, 0.019) * chest
            ribs = sum(0.006 * _gaussian(z, rib_z, 0.016) * (0.40 + 0.60 * _gaussian(abs(x), 0.115, 0.09))
                       for rib_z in (1.365, 1.410, 1.455, 1.500))
            abdomen = 0.009 * _gaussian(z, 1.265, 0.11) * _gaussian(abs(x), 0.065, 0.06)
            y -= front * (pectoral + sternum + ribs + abdomen)
            # A subtle offset through the shoulder shelf and waist breaks perfect bilateral symmetry.
            x += 0.008 * _gaussian(z, 1.645, 0.055) - 0.004 * _gaussian(z, 1.02, 0.12)
            builder.vertices.append((x, y, z))
    for ring in range(len(samples) - 1):
        row0 = start + ring * sides
        row1 = row0 + sides
        for side in range(sides):
            nxt = (side + 1) % sides
            builder._face((row0 + side, row0 + nxt, row1 + nxt, row1 + side), "bark")
    bottom = len(builder.vertices)
    builder.vertices.append((profiles[0][1], profiles[0][2], profiles[0][0]))
    top = len(builder.vertices)
    builder.vertices.append((profiles[-1][1], profiles[-1][2], profiles[-1][0]))
    for side in range(sides):
        nxt = (side + 1) % sides
        builder._face((bottom, start + nxt, start + side), "bark")
        row = start + (len(samples) - 1) * sides
        builder._face((top, row + side, row + nxt), "bark")


def add_sculpted_head(builder: MeshBuilder):
    """Create an asymmetrical skull whose sockets, brow, cheeks, nose and jaw are surface form."""
    segments, rings = 96, 60
    start = len(builder.vertices)
    for ring in range(rings + 1):
        latitude = -math.pi / 2 + math.pi * ring / rings
        cv, sv = math.cos(latitude), math.sin(latitude)
        for segment in range(segments):
            longitude = -math.pi + math.tau * segment / segments
            facing = max(0.0, math.cos(longitude)) ** 3
            z = 2.165 + 0.185 * sv
            jaw_taper = 0.66 + 0.34 * max(0.0, min(1.0, (z - 1.985) / 0.125))
            x = 0.145 * cv * math.sin(longitude) * jaw_taper
            x += 0.006 * _gaussian(z, 2.095, 0.075) - 0.004 * _gaussian(z, 2.225, 0.06)
            # Skull plane is the base; signed displacements sculpt the face forward (-Y).
            y = 0.004 - 0.137 * cv * math.cos(longitude)
            sockets = (0.030 * _gaussian(x, -0.052, 0.034) * _gaussian(z, 2.198, 0.026)
                       + 0.034 * _gaussian(x, 0.050, 0.032) * _gaussian(z, 2.190, 0.027))
            orbital_rim = (0.010 * _gaussian(x, -0.052, 0.050) * _gaussian(z, 2.198, 0.044)
                           + 0.009 * _gaussian(x, 0.050, 0.048) * _gaussian(z, 2.190, 0.043))
            brow = (0.021 * _gaussian(x, -0.052, 0.054) * _gaussian(z, 2.238, 0.019)
                    + 0.024 * _gaussian(x, 0.050, 0.052) * _gaussian(z, 2.229, 0.020))
            cheek = (0.022 * _gaussian(x, -0.083, 0.038) * _gaussian(z, 2.112, 0.042)
                     + 0.018 * _gaussian(x, 0.077, 0.041) * _gaussian(z, 2.105, 0.044))
            bridge = 0.025 * _gaussian(x, -0.004, 0.022) * _gaussian(z, 2.156, 0.056)
            nose_tip = 0.042 * _gaussian(x, -0.004, 0.031) * _gaussian(z, 2.101, 0.024)
            nose_wings = (0.012 * _gaussian(x, -0.026, 0.014) * _gaussian(z, 2.091, 0.013)
                          + 0.010 * _gaussian(x, 0.018, 0.015) * _gaussian(z, 2.088, 0.014))
            chin = 0.017 * _gaussian(x, -0.009, 0.052) * _gaussian(z, 2.015, 0.026)
            mouth_groove = 0.006 * _gaussian(x, 0.0, 0.044) * _gaussian(z, 2.048, 0.006)
            y += facing * (sockets - orbital_rim - brow - cheek - bridge - nose_tip - nose_wings - chin + mouth_groove)
            builder.vertices.append((x, y, z))
    # Close the poles with triangles, keeping the face surface a single authored mesh.
    for ring in range(rings):
        row0 = start + ring * segments
        row1 = row0 + segments
        for segment in range(segments):
            nxt = (segment + 1) % segments
            if ring == 0:
                builder._face((row0 + segment, row1 + segment, row1 + nxt), "face")
            elif ring == rings - 1:
                builder._face((row0 + segment, row1 + segment, row0 + nxt), "face")
            else:
                builder._face((row0 + segment, row1 + segment, row1 + nxt, row0 + nxt), "face")


def add_character_geometry(body_builder: MeshBuilder, detail_builder: MeshBuilder):
    """Author anatomical masses directly; no featureless voxel remesh or attached cheek caps."""
    add_anatomical_torso(body_builder)
    add_sculpted_head(body_builder)

    # The neck meets the skull and rib cage with paired long tendons; clavicles
    # are asymmetrical structural ridges rather than spherical shoulder caps.
    for sign, zbase, shoulder_z in ((-1, 1.90, 1.635), (1, 1.91, 1.690)):
        detail_builder.tube([
            (sign * 0.078, -0.068, 1.735),
            (sign * 0.062, -0.087, 1.820),
            (sign * 0.048, -0.104, zbase),
            (sign * 0.040, -0.109, 1.990),
        ], [0.018, 0.016, 0.012, 0.007], "bark", sides=14, subdivisions=4)
        detail_builder.tube([
            (0.0, -0.132, 1.585),
            (sign * 0.075, -0.133, shoulder_z + 0.015),
            (sign * 0.162, -0.107, shoulder_z - 0.005),
        ], [0.014, 0.017, 0.009], "bark", sides=14, subdivisions=4)

    # Eye volumes sit behind the sculpted orbital rims. Their matte brown tone
    # remains readable without a glow or supernatural lamp effect.
    for x, z, offset in ((-0.052, 2.198, -0.005), (0.050, 2.190, 0.004)):
        detail_builder.ellipsoid((x, -0.116 + offset, z), (0.025, 0.020, 0.015), "eye", 20, 12)
        detail_builder.ellipsoid((x + 0.004, -0.134 + offset, z - 0.001), (0.009, 0.006, 0.011), "deep", 12, 10)
    detail_builder.ellipsoid((-0.024, -0.144, 2.087), (0.008, 0.004, 0.005), "deep", 10, 8)
    detail_builder.ellipsoid((0.015, -0.141, 2.085), (0.007, 0.004, 0.0045), "deep", 10, 8)
    detail_builder.tube([
        (-0.043, -0.132, 2.051), (-0.018, -0.137, 2.047),
        (0.012, -0.135, 2.049), (0.038, -0.126, 2.055),
    ], [0.0045, 0.0055, 0.004, 0.002], "deep", sides=8, subdivisions=4)

    # Arms transition through deltoid, elbow, forearm and narrow wrist. Hand
    # palms have real width; the finger tubes bend at three tapered knuckles.
    for sign, shoulder_z, elbow_y in ((-1, 1.635, -0.020), (1, 1.690, -0.036)):
        body_builder.tube([
            (sign * 0.145, -0.004, shoulder_z),
            (sign * 0.226, -0.010, shoulder_z - 0.038),
            (sign * 0.286, -0.013, 1.475),
            (sign * 0.337, elbow_y, 1.245),
            (sign * 0.374, -0.045, 0.985),
            (sign * 0.397, -0.057, 0.715),
            (sign * 0.405, -0.068, 0.510),
        ], [0.103, 0.127, 0.104, 0.081, 0.063, 0.050, 0.042],
           "bark", sides=20, subdivisions=4)
        palm_x = sign * 0.410
        body_builder.ellipsoid((palm_x, -0.091, 0.414), (0.066, 0.035, 0.105), "bark", 28, 20)
        offsets = (-0.046, -0.015, 0.018, 0.048)
        lengths = (0.230, 0.285, 0.260, 0.210)
        for index, (offset, length) in enumerate(zip(offsets, lengths)):
            x0 = palm_x + sign * offset
            spread = sign * (0.021 if index in (0, 3) else (0.006 if index == 1 else 0.013))
            y0 = -0.110 - (0.006 if index == 2 else 0.0)
            z0 = 0.340
            bend = (0.016, -0.009, 0.020, -0.013)[index]
            finger = [
                (x0, y0, z0),
                (x0 + spread * 0.28, y0 - 0.014, z0 - length * 0.34),
                (x0 + spread * 0.72 + bend * 0.35, y0 - 0.021, z0 - length * 0.70),
                (x0 + spread + bend, y0 - 0.006, z0 - length),
            ]
            radii = [0.023, 0.020, 0.014, 0.0085]
            body_builder.tube(finger, radii, "bark", sides=14, subdivisions=4)
        thumb = [
            (palm_x - sign * 0.048, -0.096, 0.448),
            (palm_x - sign * 0.079, -0.118, 0.421),
            (palm_x - sign * 0.105, -0.130, 0.378),
            (palm_x - sign * 0.101, -0.127, 0.335),
        ]
        body_builder.tube(thumb, [0.030, 0.026, 0.018, 0.011], "bark", sides=14, subdivisions=4)

    # Narrow waist, long thigh and calf transitions, and broad flattened feet
    # keep the silhouette humanly legible while remaining slightly unbalanced.
    for sign, knee_shift, hip_z in ((-1, -0.014, 1.020), (1, 0.018, 0.995)):
        body_builder.tube([
            (sign * 0.054, 0.005, hip_z),
            (sign * 0.090, 0.000, 0.930),
            (sign * 0.126, -0.006, 0.730),
            (sign * (0.148 + knee_shift), -0.016, 0.500),
            (sign * 0.157, -0.026, 0.255),
            (sign * 0.159, -0.032, 0.142),
        ], [0.112, 0.101, 0.083, 0.067, 0.052, 0.047], "bark", sides=18, subdivisions=4)
        body_builder.tube([
            (sign * 0.159, -0.026, 0.171),
            (sign * 0.159, -0.092, 0.142),
            (sign * 0.158, -0.190, 0.095),
            (sign * 0.156, -0.286, 0.028),
        ], [0.051, 0.067, 0.058, 0.025], "bark", sides=18, subdivisions=4)


BONE_SPECS = {}


def define_bones():
    def add(name, head, tail, parent):
        BONE_SPECS[name] = (Vector(head), Vector(tail), parent)

    add("root", (0, 0, 0.02), (0, 0, 0.91), None)
    add("pelvis", (0, 0, 0.91), (0, 0, 1.13), "root")
    add("spine_low", (0, 0, 1.13), (0, 0, 1.42), "pelvis")
    add("spine_high", (0, 0, 1.42), (0, 0, 1.72), "spine_low")
    add("neck", (0, 0, 1.72), (0, 0, 1.94), "spine_high")
    add("head", (0, 0, 1.94), (0, 0, 2.34), "neck")
    for sign, side in ((-1, "l"), (1, "r")):
        shoulder_z = 1.635 if side == "l" else 1.690
        shoulder_x = sign * 0.205
        add(f"clavicle_{side}", (0, 0, 1.665), (shoulder_x, -0.004, shoulder_z), "spine_high")
        add(f"upperarm_{side}", (shoulder_x, -0.004, shoulder_z), (sign * 0.337, -0.020, 1.245), f"clavicle_{side}")
        add(f"forearm_{side}", (sign * 0.337, -0.030, 1.245), (sign * 0.405, -0.066, 0.510), f"upperarm_{side}")
        add(f"hand_{side}", (sign * 0.405, -0.066, 0.510), (sign * 0.420, -0.093, 0.344), f"forearm_{side}")
        # Four three-joint fingers per hand, plus an opposing thumb chain.
        palm_x = sign * 0.410
        offsets = (-0.046, -0.015, 0.018, 0.048)
        lengths = (0.230, 0.285, 0.260, 0.210)
        names = ("index", "middle", "ring", "little")
        for offset, length, finger in zip(offsets, lengths, names):
            x0 = palm_x + sign * offset
            spread = sign * (0.021 if finger in ("index", "little") else (0.006 if finger == "middle" else 0.013))
            y0 = -0.110
            z0 = 0.340
            bend = {"index": 0.016, "middle": -0.009, "ring": 0.020, "little": -0.013}[finger]
            joints = [(x0, y0, z0),
                      (x0 + spread * 0.28, y0 - 0.014, z0 - length * 0.34),
                      (x0 + spread * 0.72 + bend * 0.35, y0 - 0.021, z0 - length * 0.70),
                      (x0 + spread + bend, y0 - 0.006, z0 - length)]
            previous = "hand_" + side
            for segment in range(3):
                bone_name = f"{finger}_{side}_{segment + 1}"
                add(bone_name, joints[segment], joints[segment + 1], previous)
                previous = bone_name
        thumb = [(palm_x - sign * 0.048, -0.096, 0.448),
                 (palm_x - sign * 0.079, -0.118, 0.421),
                 (palm_x - sign * 0.105, -0.130, 0.378),
                 (palm_x - sign * 0.101, -0.127, 0.335)]
        previous = "hand_" + side
        for segment in range(3):
            bone_name = f"thumb_{side}_{segment + 1}"
            add(bone_name, thumb[segment], thumb[segment + 1], previous)
            previous = bone_name
        add(f"thigh_{side}", (sign * 0.060, 0.006, 1.005), (sign * 0.148, -0.013, 0.500), "pelvis")
        add(f"shin_{side}", (sign * 0.148, -0.013, 0.500), (sign * 0.160, -0.024, 0.145), f"thigh_{side}")
        add(f"foot_{side}", (sign * 0.160, -0.024, 0.145), (sign * 0.158, -0.275, 0.027), f"shin_{side}")


def make_armature(collection):
    data = bpy.data.armatures.new("ShuraleRigData")
    armature = bpy.data.objects.new("ShuraleRig", data)
    collection.objects.link(armature)
    bpy.context.view_layer.objects.active = armature
    armature.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    edit_bones = {}
    for name, (head, tail, parent_name) in BONE_SPECS.items():
        bone = data.edit_bones.new(name)
        bone.head = head
        bone.tail = tail
        edit_bones[name] = bone
    for name, (_, _, parent_name) in BONE_SPECS.items():
        if parent_name:
            edit_bones[name].parent = edit_bones[parent_name]
    bpy.ops.object.mode_set(mode="OBJECT")
    armature.show_in_front = True
    armature.data.display_type = "OCTAHEDRAL"
    armature["root_motion"] = "off; root bone remains static in all seven clips"
    return armature


def point_segment_distance(point: Vector, start: Vector, end: Vector):
    segment = end - start
    length_sq = segment.length_squared
    if length_sq <= 1e-10:
        return (point - start).length
    t = max(0.0, min(1.0, (point - start).dot(segment) / length_sq))
    return (point - (start + t * segment)).length


def weight_mesh(mesh_obj):
    for group in list(mesh_obj.vertex_groups):
        mesh_obj.vertex_groups.remove(group)
    groups = {name: mesh_obj.vertex_groups.new(name=name) for name in BONE_SPECS}
    bones = [(name, head, tail) for name, (head, tail, _) in BONE_SPECS.items()]
    for vertex in mesh_obj.data.vertices:
        point = vertex.co
        nearest = sorted((point_segment_distance(point, head, tail), name) for name, head, tail in bones)[:4]
        scores = [(1.0 / max(distance, 0.018) ** 4, name) for distance, name in nearest]
        total = sum(score for score, _ in scores)
        for score, name in scores:
            groups[name].add((vertex.index,), score / total, "REPLACE")


def make_materials(material_names, albedo, roughness):
    colors = {
        "bark": ("444B3F", 0.92),
        "bark_dark": ("252A24", 0.94),
        "lichen": ("535648", 0.91),
        "face": ("5C5749", 0.90),
        "warm": ("706044", 0.88),
        "deep": ("171A17", 0.86),
        "eye": ("493923", 0.58),
        "glint": ("81704C", 0.62),
    }
    result = []
    for name in material_names:
        factor, rough = colors[name]
        material = bpy.data.materials.new(f"Shurale_{name}")
        material.use_nodes = True
        material.diffuse_color = hex_color(factor)
        material["surface_role"] = name
        material["provenance"] = "project-original authored procedural material; no external art/texture source"
        material["roughness_reference"] = rough
        nodes = material.node_tree.nodes
        nodes.clear()
        output = nodes.new("ShaderNodeOutputMaterial")
        output.location = (520, 20)
        shader = nodes.new("ShaderNodeBsdfPrincipled")
        shader.location = (260, 20)
        shader.inputs["Base Color"].default_value = hex_color(factor)
        shader.inputs["Roughness"].default_value = rough
        shader.inputs["Metallic"].default_value = 0.0
        links = material.node_tree.links
        if name == "bark":
            image_node = nodes.new("ShaderNodeTexImage")
            image_node.image = albedo
            image_node.extension = "CLIP"
            image_node.location = (-420, 100)
            image_node.label = "Project-original painterly albedo atlas"
            mask_node = nodes.new("ShaderNodeTexImage")
            mask_node.image = roughness
            mask_node.extension = "CLIP"
            mask_node.location = (-420, -140)
            mask_node.label = "Project-original roughness variation mask"
            links.new(image_node.outputs["Color"], shader.inputs["Base Color"])
            links.new(mask_node.outputs["Color"], shader.inputs["Roughness"])
        links.new(shader.outputs["BSDF"], output.inputs["Surface"])
        result.append(material)
    return result


def mesh_from_builder(builder, mesh_name, object_name, materials, collection):
    mesh = bpy.data.meshes.new(mesh_name)
    mesh.from_pydata(builder.vertices, [], builder.faces)
    mesh.update()
    for material in materials:
        mesh.materials.append(material)
    for polygon, index in zip(mesh.polygons, builder.material_indices):
        polygon.material_index = index
        polygon.use_smooth = True
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new(object_name, mesh)
    collection.objects.link(obj)
    return obj


def make_mesh(body_builder, detail_builder, materials, collection):
    body = mesh_from_builder(body_builder, "ShuraleBodyMesh_Authored", "ShuraleBody_LOD0",
                             materials, collection)
    details = mesh_from_builder(detail_builder, "ShuraleFaceDetailsMesh",
                                "ShuraleFaceDetails", materials, collection)
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    details.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    body.name = "ShuraleBody_LOD0"
    body.data.name = "ShuraleBodyMesh_LOD0"
    body.location = (0.0, 0.0, 0.0)
    body.rotation_euler = (0.0, 0.0, 0.0)
    body.scale = (1.0, 1.0, 1.0)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(68.0), island_margin=0.008, area_weight=0.0)
    bpy.ops.object.mode_set(mode="OBJECT")
    body.select_set(False)
    return body


def bind_mesh(mesh_obj, armature):
    weight_mesh(mesh_obj)
    modifier = mesh_obj.modifiers.new("Shurale_Skin", "ARMATURE")
    modifier.object = armature
    modifier.use_vertex_groups = True
    modifier.use_bone_envelopes = False


def make_lod1(lod0, armature, collection):
    lod1 = lod0.copy()
    lod1.data = lod0.data.copy()
    lod1.name = "ShuraleBody_LOD1"
    lod1.data.name = "ShuraleBodyMesh_LOD1"
    collection.objects.link(lod1)
    lod1.parent = lod0.parent
    lod1.matrix_parent_inverse = lod0.matrix_parent_inverse.copy()
    # The copy inherits LOD0's skin modifier. Remove it before decimation so
    # the modifier operates on rest geometry and is recreated exactly once below.
    for modifier in list(lod1.modifiers):
        lod1.modifiers.remove(modifier)
    decimate = lod1.modifiers.new("Shurale_LOD1_Decimate", "DECIMATE")
    decimate.ratio = 0.43
    bpy.context.view_layer.objects.active = lod1
    lod1.select_set(True)
    bpy.ops.object.modifier_apply(modifier=decimate.name)
    lod1.select_set(False)
    # Recompute exactly four normalized influences after decimation, which can
    # otherwise blend more than four source influences onto a collapsed vertex.
    weight_mesh(lod1)
    modifier = lod1.modifiers.new("Shurale_Skin", "ARMATURE")
    modifier.object = armature
    modifier.use_vertex_groups = True
    modifier.use_bone_envelopes = False
    return lod1


def animate_clip(armature, name, poses):
    action = bpy.data.actions.new(name=name)
    armature.animation_data_create()
    armature.animation_data.action = action
    for frame, pose in poses:
        for bone in armature.pose.bones:
            bone.rotation_mode = "XYZ"
            bone.rotation_euler = (0.0, 0.0, 0.0)
            bone.location = (0.0, 0.0, 0.0)
        for bone_name, values in pose.items():
            bone = armature.pose.bones[bone_name]
            rotation = values.get("r", (0.0, 0.0, 0.0))
            bone.rotation_euler = tuple(math.radians(component) for component in rotation)
            if "p" in values:
                bone.location = values["p"]
        for bone in armature.pose.bones:
            bone.keyframe_insert(data_path="rotation_euler", frame=frame, group=bone.name)
            bone.keyframe_insert(data_path="location", frame=frame, group=bone.name)
    for fcurve in action.fcurves:
        for point in fcurve.keyframe_points:
            point.interpolation = "BEZIER"
            point.handle_left_type = "AUTO_CLAMPED"
            point.handle_right_type = "AUTO_CLAMPED"
    action.use_fake_user = True
    return action


def create_animations(armature):
    neutral = {}
    clips = {
        "work": [
            (0, neutral),
            (6, {"spine_low": {"r": (7, 0, 0)}, "spine_high": {"r": (4, 0, 0)},
                 "neck": {"r": (-3, 0, 1)}, "head": {"r": (-5, 0, 0)},
                 "clavicle_l": {"r": (0, 0, -3)}, "upperarm_l": {"r": (3, 0, -8)},
                 "forearm_l": {"r": (10, 0, 0)}, "hand_l": {"r": (0, 0, -3)},
                 "clavicle_r": {"r": (0, 0, 6)}, "upperarm_r": {"r": (-5, 0, 20)},
                 "forearm_r": {"r": (16, 0, 0)}, "hand_r": {"r": (0, 0, 5)},
                 "middle_r_1": {"r": (0, 0, -7)}, "ring_r_1": {"r": (0, 0, -5)}}),
            (12, {"spine_low": {"r": (9, 0, 0)}, "spine_high": {"r": (5, 0, 0)},
                  "neck": {"r": (-4, 0, 1)}, "head": {"r": (-6, 1, -2)},
                  "clavicle_l": {"r": (0, 0, -4)}, "upperarm_l": {"r": (4, 0, -10)},
                  "forearm_l": {"r": (12, 0, 0)}, "hand_l": {"r": (0, 0, -4)},
                  "clavicle_r": {"r": (0, 0, 8)}, "upperarm_r": {"r": (-6, 0, 25)},
                  "forearm_r": {"r": (20, 0, 0)}, "hand_r": {"r": (0, 0, 7)},
                  "middle_r_1": {"r": (0, 0, -9)}, "ring_r_1": {"r": (0, 0, -6)}}),
            (18, {"spine_low": {"r": (6, 0, 0)}, "spine_high": {"r": (3, 0, 0)},
                  "neck": {"r": (-2, 0, 1)}, "head": {"r": (-3, 0, 0)},
                  "clavicle_l": {"r": (0, 0, -2)}, "upperarm_l": {"r": (2, 0, -5)},
                  "forearm_l": {"r": (8, 0, 0)}, "clavicle_r": {"r": (0, 0, 4)},
                  "upperarm_r": {"r": (-3, 0, 16)}, "forearm_r": {"r": (12, 0, 0)}}),
            (24, neutral), (30, neutral),
        ],
        "noticed": [
            (0, neutral),
            (5, {"head": {"r": (-4, -2, -7)}, "neck": {"r": (-2, 0, 3)},
                 "spine_high": {"r": (-2, 0, 0)}, "clavicle_l": {"r": (0, 0, -5)},
                 "clavicle_r": {"r": (0, 0, 4)}}),
            (10, {"head": {"r": (-8, 1, -12)}, "neck": {"r": (-2, 0, 5)},
                  "spine_high": {"r": (-3, 0, 0)}, "clavicle_l": {"r": (0, 0, -6)},
                  "clavicle_r": {"r": (0, 0, 5)}}),
            (16, {"head": {"r": (-7, 1, -9)}, "neck": {"r": (-1, 0, 4)},
                  "spine_high": {"r": (-2, 0, 0)}}),
            (23, {"head": {"r": (-2, 0, -2)}, "neck": {"r": (0, 0, 1)}}),
            (30, neutral),
        ],
        "gesture": [
            (0, neutral),
            (6, {"clavicle_l": {"r": (0, 0, -9)}, "upperarm_l": {"r": (-8, 0, -28)},
                 "forearm_l": {"r": (0, 0, 13)}, "hand_l": {"r": (0, 0, -5)},
                 "index_l_1": {"r": (0, 0, -8)}, "middle_l_1": {"r": (0, 0, -4)},
                 "ring_l_1": {"r": (0, 0, 4)}, "little_l_1": {"r": (0, 0, 9)},
                 "head": {"r": (-5, 0, -3)}}),
            (12, {"clavicle_l": {"r": (0, 0, -12)}, "upperarm_l": {"r": (-10, 0, -36)},
                  "forearm_l": {"r": (0, 0, 18)}, "hand_l": {"r": (0, 0, -8)},
                  "index_l_1": {"r": (0, 0, -12)}, "middle_l_1": {"r": (0, 0, -6)},
                  "ring_l_1": {"r": (0, 0, 6)}, "little_l_1": {"r": (0, 0, 13)},
                  "head": {"r": (-7, 0, -5)}}),
            (19, {"clavicle_l": {"r": (0, 0, -11)}, "upperarm_l": {"r": (-9, 0, -32)},
                  "forearm_l": {"r": (0, 0, 16)}, "hand_l": {"r": (0, 0, -6)}}),
            (25, {"clavicle_l": {"r": (0, 0, -4)}, "upperarm_l": {"r": (0, 0, -10)},
                  "forearm_l": {"r": (0, 0, 4)}}),
            (30, neutral),
        ],
        "speak": [
            (0, neutral),
            (7, {"head": {"r": (-3, 0, 2)}, "neck": {"r": (1, 0, -1)},
                 "spine_high": {"r": (-2, 0, 0)}}),
            (14, {"head": {"r": (2, 0, -2)}, "neck": {"r": (-1, 0, 1)},
                  "spine_high": {"r": (1, 0, 0)}}),
            (21, {"head": {"r": (-2, 0, 1)}, "neck": {"r": (1, 0, -1)}}),
            (30, neutral),
        ],
        "yield": [
            (0, neutral),
            (7, {"spine_low": {"r": (-3, 0, 0)}, "spine_high": {"r": (-4, 0, 0)},
                 "clavicle_l": {"r": (0, 0, -8)}, "clavicle_r": {"r": (0, 0, 8)},
                 "upperarm_l": {"r": (0, 0, -24)}, "upperarm_r": {"r": (0, 0, 24)},
                 "forearm_l": {"r": (0, 0, 6)}, "forearm_r": {"r": (0, 0, -6)},
                 "head": {"r": (-2, 0, 0)}}),
            (13, {"spine_low": {"r": (-5, 0, 0)}, "spine_high": {"r": (-6, 0, 0)},
                  "clavicle_l": {"r": (0, 0, -10)}, "clavicle_r": {"r": (0, 0, 10)},
                  "upperarm_l": {"r": (0, 0, -30)}, "upperarm_r": {"r": (0, 0, 30)},
                  "forearm_l": {"r": (0, 0, 10)}, "forearm_r": {"r": (0, 0, -10)},
                  "head": {"r": (-4, 0, 0)}}),
            (21, {"spine_low": {"r": (-3, 0, 0)}, "spine_high": {"r": (-4, 0, 0)},
                  "upperarm_l": {"r": (0, 0, -20)}, "upperarm_r": {"r": (0, 0, 20)}}),
            (30, neutral),
        ],
        "step": [
            (0, neutral),
            (6, {"pelvis": {"r": (0, 0, -2)}, "thigh_l": {"r": (-8, 0, -3)},
                 "shin_l": {"r": (12, 0, 0)}, "foot_l": {"r": (-4, 0, 0)},
                 "thigh_r": {"r": (4, 0, 2)}, "upperarm_l": {"r": (0, 0, 5)},
                 "upperarm_r": {"r": (0, 0, -5)}}),
            (12, {"pelvis": {"r": (0, 0, -3)}, "thigh_l": {"r": (-12, 0, -4)},
                  "shin_l": {"r": (17, 0, 0)}, "foot_l": {"r": (-5, 0, 0)},
                  "thigh_r": {"r": (7, 0, 3)}, "upperarm_l": {"r": (0, 0, 7)},
                  "upperarm_r": {"r": (0, 0, -7)}}),
            (18, {"pelvis": {"r": (0, 0, 1)}, "thigh_l": {"r": (-4, 0, -1)},
                  "shin_l": {"r": (5, 0, 0)}, "thigh_r": {"r": (-7, 0, 3)},
                  "shin_r": {"r": (9, 0, 0)}, "upperarm_l": {"r": (0, 0, -4)},
                  "upperarm_r": {"r": (0, 0, 4)}}),
            (24, {"thigh_r": {"r": (-3, 0, 1)}, "shin_r": {"r": (3, 0, 0)}}),
            (30, neutral),
        ],
        "idle": [
            (0, neutral),
            (8, {"spine_low": {"r": (-1.5, 0, 0)}, "spine_high": {"r": (1.0, 0, 0)},
                 "neck": {"r": (-0.5, 0, 0.5)}, "head": {"r": (0.5, 0, -0.7)}}),
            (16, neutral),
            (24, {"spine_low": {"r": (1.0, 0, 0)}, "spine_high": {"r": (-0.8, 0, 0)},
                  "neck": {"r": (0.6, 0, -0.5)}, "head": {"r": (-0.4, 0, 0.6)}}),
            (30, neutral),
        ],
    }
    for name in EXPECTED_CLIPS:
        animate_clip(armature, name, clips[name])
    armature.animation_data.action = None
    for bone in armature.pose.bones:
        bone.rotation_mode = "XYZ"
        bone.rotation_euler = (0.0, 0.0, 0.0)
        bone.location = (0.0, 0.0, 0.0)
    bpy.context.scene.frame_set(0)


def assert_deformation(mesh_obj, armature):
    scene = bpy.context.scene
    depsgraph = bpy.context.evaluated_depsgraph_get()
    scene.frame_set(0)
    bpy.context.view_layer.update()
    baseline_eval = mesh_obj.evaluated_get(depsgraph)
    baseline_mesh = baseline_eval.to_mesh()
    baseline = [(baseline_eval.matrix_world @ vertex.co).copy() for vertex in baseline_mesh.vertices]
    baseline_eval.to_mesh_clear()
    armature.pose.bones["upperarm_l"].rotation_euler[1] = math.radians(24.0)
    bpy.context.view_layer.update()
    depsgraph.update()
    moved_eval = mesh_obj.evaluated_get(depsgraph)
    moved_mesh = moved_eval.to_mesh()
    moved = [(moved_eval.matrix_world @ vertex.co).copy() for vertex in moved_mesh.vertices]
    moved_eval.to_mesh_clear()
    displacement = max((first - second).length for first, second in zip(baseline, moved))
    armature.pose.bones["upperarm_l"].rotation_euler = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()
    scene.frame_set(0)
    if displacement < 0.01:
        raise RuntimeError(f"Skinned deformation is not observable: {displacement:.6f} m")
    return displacement


def look_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def make_preview_scene(collection):
    scene = bpy.context.scene
    world = bpy.data.worlds.new("ShuralePreviewWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.018, 0.020, 0.017, 1.0)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.24
    scene.world = world
    floor_mat = bpy.data.materials.new("Preview_DeepTeal")
    floor_mat.diffuse_color = (0.018, 0.022, 0.018, 1.0)
    floor_mat.use_nodes = True
    floor_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.018, 0.022, 0.018, 1.0)
    floor_mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.92
    bpy.ops.mesh.primitive_plane_add(size=20, location=(0, 0, -0.010))
    floor = bpy.context.object
    floor.name = "ShuralePreviewFloor"
    floor.data.materials.append(floor_mat)
    collection.objects.link(floor)
    for light_name, location, color, energy, size in (
            ("Preview_Key", (-3.0, -4.5, 4.4), (0.88, 0.86, 0.78), 720, 3.4),
            ("Preview_Fill", (3.5, -2.8, 2.4), (0.67, 0.70, 0.64), 330, 3.6),
            ("Preview_Rim", (1.2, 2.6, 3.8), (0.72, 0.57, 0.40), 520, 2.6)):
        data = bpy.data.lights.new(light_name, type="AREA")
        data.energy = energy
        data.color = color
        data.shape = "DISK"
        data.size = size
        obj = bpy.data.objects.new(light_name, data)
        collection.objects.link(obj)
        obj.location = location
        look_at(obj, (0, 0, 1.19))
    cameras = []
    for name, location, target, ortho in (
            ("ShuralePreview_Full3Quarter", (2.25, -6.5, 2.10), (0, -0.01, 1.175), 3.28),
            ("ShuralePreview_FaceHands", (0.60, -4.6, 2.13), (0.02, -0.02, 1.64), 2.42),
            ("ShuralePreview_Working", (2.55, -6.5, 2.30), (0, -0.02, 1.16), 3.28)):
        data = bpy.data.cameras.new(name)
        data.type = "ORTHO"
        data.ortho_scale = ortho
        camera = bpy.data.objects.new(name, data)
        collection.objects.link(camera)
        camera.location = location
        look_at(camera, target)
        cameras.append(camera)
    scene.camera = cameras[0]
    return cameras


def render_previews(source_dir: Path, cameras, lod1):
    scene = bpy.context.scene
    lod1.hide_render = True
    scene.render.resolution_x = 1100
    scene.render.resolution_y = 1300
    scene.render.resolution_percentage = 100
    scene.camera = cameras[0]
    scene.render.filepath = str(source_dir / "shurale_v2_preview_full.png")
    bpy.ops.render.render(write_still=True)
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 1200
    scene.camera = cameras[1]
    armature = bpy.data.objects.get("ShuraleRig")
    armature.animation_data.action = bpy.data.actions.get("work")
    scene.frame_set(12)
    scene.render.filepath = str(source_dir / "shurale_v2_preview_head-torso-hand.png")
    bpy.ops.render.render(write_still=True)
    scene.render.resolution_x = 1100
    scene.render.resolution_y = 1300
    scene.camera = cameras[2]
    scene.render.filepath = str(source_dir / "shurale_v2_preview_working.png")
    bpy.ops.render.render(write_still=True)
    armature.animation_data.action = None
    scene.frame_set(0)
    lod1.hide_render = False
    scene.camera = cameras[0]


def create_root(collection):
    root = bpy.data.objects.new("ShuraleRoot", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.12
    root["runtime_scale"] = 1.0
    root["ground_origin"] = "feet rest on local z=0"
    root["facing"] = "Blender front -Y; GLB Y-up export maps front to Godot -Z"
    root["collision_owner"] = "W01 runtime; no collision meshes in this visual asset"
    collection.objects.link(root)
    return root


def glb_json(path: Path):
    with path.open("rb") as source:
        magic, version, total_length = struct.unpack("<4sII", source.read(12))
        if magic != b"glTF" or version != 2:
            raise RuntimeError("The staged output is not a GLB 2.0 file")
        doc = None
        while source.tell() < total_length:
            length, chunk_type = struct.unpack("<II", source.read(8))
            chunk = source.read(length)
            if chunk_type == 0x4E4F534A:
                doc = json.loads(chunk.rstrip(b"\x00 \t\r\n"))
                break
        if doc is None:
            raise RuntimeError("The staged GLB has no JSON chunk")
        return doc


def verify_glb(path: Path, displacement: float, source_dir: Path):
    doc = glb_json(path)
    node_names = {node.get("name") for node in doc.get("nodes", [])}
    animation_names = {animation.get("name") for animation in doc.get("animations", [])}
    required_nodes = {"ShuraleRoot", "ShuraleRig", "ShuraleBody_LOD0", "ShuraleBody_LOD1"}
    if missing := required_nodes - node_names:
        raise RuntimeError(f"GLB is missing required nodes: {sorted(missing)}")
    if missing := set(EXPECTED_CLIPS) - animation_names:
        raise RuntimeError(f"GLB is missing semantic clips: {sorted(missing)}; exported={sorted(animation_names)}")
    meshes_with_skins = [node.get("name") for node in doc.get("nodes", [])
                         if node.get("name") in {"ShuraleBody_LOD0", "ShuraleBody_LOD1"} and "skin" in node]
    if set(meshes_with_skins) != {"ShuraleBody_LOD0", "ShuraleBody_LOD1"}:
        raise RuntimeError(f"Both visual LODs must be skinned; found {meshes_with_skins}")
    return {
        "glb_sha256": sha256(path),
        "glb_bytes": path.stat().st_size,
        "nodes": sorted(node_names),
        "clips": sorted(animation_names),
        "skins": len(doc.get("skins", [])),
        "images": len(doc.get("images", [])),
        "materials": len(doc.get("materials", [])),
        "deformation_check": {"bone": "upperarm_l", "max_vertex_displacement_m": round(displacement, 6)},
        "lod_runtime_selection": "Both LOD mesh nodes are in the GLB. Runtime MUST set ShuraleBody_LOD1.visible=false and ShuraleBody_LOD0.visible=true before showing the instance, then switch visibility so exactly one LOD is rendered at a time.",
        "runtime_path": RUNTIME_RELATIVE_PATH,
        "staged_path": path.relative_to(project_root()).as_posix(),
        "albedo_sha256": sha256(source_dir / "shurale_v2_albedo_2k.png"),
        "mask_sha256": sha256(source_dir / "shurale_v2_mask_1k.png"),
    }


def write_manifest(source_dir: Path, metrics, lod0_triangles, lod1_triangles, bone_names):
    manifest = {
        "schema": "urman.asset_candidate.v1",
        "asset_id": ASSET_ID,
        "version": ASSET_VERSION,
        "status": "iteration_3_source_candidate_not_accepted; engine import/runtime integration and external review remain pending",
        "candidate_history": {
            "iteration": 3,
            "supersedes": {
                "state": "iteration_2_rejected_after_offline_art_review; not promoted to runtime",
                "glb_sha256": PREVIOUS_REJECTED_CANDIDATE_SHA256,
                "reason": "featureless rubbery loft silhouette, absent readable neck/clavicle/elbow/knee anatomy, weak face landmarks, and collapsed working pose",
            },
            "earlier_rejected_candidate": {
                "state": "iteration_1_rejected_after_offline_art_review; not promoted to runtime",
                "glb_sha256": FIRST_REJECTED_CANDIDATE_SHA256,
                "reason": "segmented toy/mannequin construction, cheek and shoulder/hip caps, generic crown shape, and mint-colored uniform surface",
            },
            "this_iteration_changes": [
                "direct authored profile topology for rib cage, waist, pelvis, neck tendons and asymmetric clavicles; no voxel remesh",
                "skull surface with carved orbital recesses, projecting brow/cheek/nose/jaw forms and offset eye volumes",
                "broad palm and three-joint tapered fingers; work pose re-authored for a legible branch-handling silhouette",
                "project-original material palette and no copied monster or invented folklore iconography",
            ],
            "acceptance": "not_claimed; root visual review required before runtime promotion",
        },
        "authoring": {
            "method": "original authored anatomical profile and sculpted-head Blender topology with project-original procedural material maps; no voxel remesh, external model, or texture source",
            "generator": "assets/source/blender/photoworlds/W01/shurale_v2.py",
            "deterministic": "fixed geometry control points and fixed trigonometric map fields; no stochastic placement",
            "blender": bpy.app.version_string,
            "model_reference": "Internal working concept assets/source/blender/photoworlds/W01/shurale-concepts/modern-horror-anatomy-v1.png used for large-form composition only; not copied, canonical, or author-accepted.",
            "textual_context": "FOL02, Tatarica / F. I. Urmancheev, used only for forest-spirit context and variant plurality; it does not prescribe this model or make all Shurale safe.",
            "style_references_viewed": [
                "REF-AMINOV (source ART02), Su Anasy 1978: broad painted color/woodland context only",
                "REF-FATKHUTDINOV (source ART02), Su Anasy 1995–1997: broad framed painted-field context only",
                "REF-KARAMYSHEV (source ART02), Su Anasy 1985: broad flowing painted-form context only",
                "REF-P1 user-selected painterly image: broad lighting/color context only",
            ],
            "rights": "No external image was copied or used as a texture/model source. External rights and author/cultural art acceptance remain pending.",
        },
        "runtime_contract": {
            "glb": RUNTIME_RELATIVE_PATH,
            "staged_glb": metrics["staged_path"],
            "root_node": "ShuraleRoot",
            "rig_node": "ShuraleRig",
            "lod_nodes": ["ShuraleBody_LOD0", "ShuraleBody_LOD1"],
            "scale": 1.0,
            "height_m": HEIGHT_METRES,
            "origin": "feet at local z=0; neutral standing pose; unscaled metres",
            "facing": "Blender -Y front; glTF Y-up export maps facing to Godot -Z",
            "root_motion": "off; root bone remains static in all clips",
            "collision": "none in GLB; W01 runtime owns interaction and any physical proxy",
            "animation_player": "Godot importer creates the animation player; integration should find it recursively under ShuraleRoot",
            "lod_visibility": metrics["lod_runtime_selection"],
            "clips": [
                {"name": "work", "intent": "small forward attention and coordinated hand work; loop candidate"},
                {"name": "noticed", "intent": "turn head and shoulders toward the arriving player"},
                {"name": "gesture", "intent": "one open, non-threatening hand indicates the snagged strap"},
                {"name": "speak", "intent": "subtle head and chest cadence; no lip-sync dependency"},
                {"name": "yield", "intent": "open both hands and give the player room"},
                {"name": "step", "intent": "a short in-place settling step; no root translation"},
                {"name": "idle", "intent": "quiet restrained breathing and slight head movement; loop candidate"},
            ],
            "bones": bone_names,
        },
        "geometry": {
            "lod0_triangles": lod0_triangles,
            "lod1_triangles": lod1_triangles,
            "lod0_budget_triangles": [25000, 45000],
            "topology": "Direct profile surfaces for torso and limbs plus a sculpted skull surface; intersecting anatomical forms are authored into a single rigged render mesh; no voxel remesh",
            "uv": "one packed, non-overlapping smart-UV atlas across both LOD meshes; bark slot uses the 2K albedo atlas and 1K roughness mask, secondary pigment slots use authored material factors",
            "materials": ["Shurale_bark", "Shurale_bark_dark", "Shurale_lichen", "Shurale_face", "Shurale_warm", "Shurale_deep", "Shurale_eye", "Shurale_glint"],
            "textures": {
                "albedo": {"file": "assets/source/blender/photoworlds/W01/shurale_v2_albedo_2k.png", "size": [2048, 2048], "sha256": metrics["albedo_sha256"]},
                "roughness_mask": {"file": "assets/source/blender/photoworlds/W01/shurale_v2_mask_1k.png", "size": [1024, 1024], "sha256": metrics["mask_sha256"]},
            },
        },
        "verification": metrics,
        "offline_views": [
            "assets/source/blender/photoworlds/W01/shurale_v2_preview_full.png",
            "assets/source/blender/photoworlds/W01/shurale_v2_preview_head-torso-hand.png",
            "assets/source/blender/photoworlds/W01/shurale_v2_preview_working.png",
        ],
    }
    output = source_dir / "shurale_v2.manifest.json"
    output.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main():
    args = parse_args()
    root = project_root()
    source_dir = args.source_dir if args.source_dir.is_absolute() else root / args.source_dir
    source_dir = source_dir.resolve()
    owned_source = (root / "assets/source/blender/photoworlds/W01").resolve()
    if source_dir != owned_source:
        raise RuntimeError(f"Refusing to write outside owned source directory: {source_dir}")
    source_dir.mkdir(parents=True, exist_ok=True)
    reset_scene()

    albedo, albedo_path = create_atlas(source_dir, ALBEDO_SIZE, mask=False)
    roughness, mask_path = create_atlas(source_dir, MASK_SIZE, mask=True)
    material_names = ("bark", "bark_dark", "lichen", "face", "warm", "deep", "eye", "glint")
    materials = make_materials(material_names, albedo, roughness)
    body_builder = MeshBuilder(material_names)
    detail_builder = MeshBuilder(material_names)
    add_character_geometry(body_builder, detail_builder)

    runtime_collection = bpy.data.collections.new("SHURALE_RUNTIME")
    bpy.context.scene.collection.children.link(runtime_collection)
    root_node = create_root(runtime_collection)
    define_bones()
    armature = make_armature(runtime_collection)
    armature.parent = root_node
    armature.matrix_parent_inverse = Matrix.Identity(4)
    armature.location = (0.0, 0.0, 0.0)
    armature.rotation_euler = (0.0, 0.0, 0.0)
    armature.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()
    mesh_lod0 = make_mesh(body_builder, detail_builder, materials, runtime_collection)
    mesh_lod0.parent = armature
    mesh_lod0.matrix_parent_inverse = Matrix.Identity(4)
    mesh_lod0.location = (0.0, 0.0, 0.0)
    mesh_lod0.rotation_euler = (0.0, 0.0, 0.0)
    mesh_lod0.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()
    bind_mesh(mesh_lod0, armature)
    mesh_lod1 = make_lod1(mesh_lod0, armature, runtime_collection)
    for obj in (root_node, armature, mesh_lod0, mesh_lod1):
        if any(not math.isfinite(component) or component <= 0.0 for component in obj.scale):
            raise RuntimeError(f"Non-finite or non-positive object scale on {obj.name}: {tuple(obj.scale)}")
    bpy.context.view_layer.update()
    for obj in (root_node, armature, mesh_lod0, mesh_lod1):
        if any(not math.isfinite(component) for row in obj.matrix_world for component in row):
            raise RuntimeError(f"Non-finite world transform on {obj.name}")
    max_z = max(vertex.co.z for vertex in mesh_lod0.data.vertices)
    min_z = min(vertex.co.z for vertex in mesh_lod0.data.vertices)
    if abs((max_z - min_z) - HEIGHT_METRES) > 0.035 or min_z < -0.01:
        raise RuntimeError(f"Authored neutral extent is {min_z:.3f}..{max_z:.3f} m, expected 0..{HEIGHT_METRES:.2f} m")
    lod0_triangles = sum(len(poly.vertices) - 2 for poly in mesh_lod0.data.polygons)
    lod1_triangles = sum(len(poly.vertices) - 2 for poly in mesh_lod1.data.polygons)
    if not 25000 <= lod0_triangles <= 45000:
        raise RuntimeError(f"LOD0 triangle budget outside A-SHURALE starting range: {lod0_triangles}")
    if lod1_triangles >= lod0_triangles:
        raise RuntimeError("LOD1 did not reduce triangle count")
    create_animations(armature)

    preview_collection = bpy.data.collections.new("SHURALE_PREVIEW_ONLY")
    bpy.context.scene.collection.children.link(preview_collection)
    cameras = make_preview_scene(preview_collection)
    for obj in list(bpy.context.scene.objects):
        if obj.name.startswith("ShuralePreview") or obj.name == "ShuralePreviewFloor":
            for collection in list(obj.users_collection):
                collection.objects.unlink(obj)
            preview_collection.objects.link(obj)
    displacement = assert_deformation(mesh_lod0, armature)
    render_previews(source_dir, cameras, mesh_lod1)

    scene = bpy.context.scene
    scene.frame_set(0)
    armature.animation_data.action = None
    bpy.context.view_layer.update()
    stage_glb = source_dir / "shurale_v2_candidate.glb"
    bpy.ops.object.select_all(action="DESELECT")
    for obj in (root_node, armature, mesh_lod0, mesh_lod1):
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root_node
    bpy.ops.export_scene.gltf(
        filepath=str(stage_glb),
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
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    mesh_lod1.hide_render = True
    mesh_lod1.hide_viewport = True
    for obj in list(bpy.context.scene.objects):
        if preview_collection in obj.users_collection:
            obj.hide_viewport = True
            obj.hide_render = True
    scene.camera = cameras[0]
    blend_path = source_dir / "shurale_v2.blend"
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path), compress=True)

    metrics = verify_glb(stage_glb, displacement, source_dir)
    write_manifest(source_dir, metrics, lod0_triangles, lod1_triangles, sorted(BONE_SPECS))
    print(json.dumps({
        "asset": ASSET_ID,
        "source": str(blend_path),
        "staged_glb": str(stage_glb),
        "lod0_triangles": lod0_triangles,
        "lod1_triangles": lod1_triangles,
        "bones": len(BONE_SPECS),
        "clips": list(EXPECTED_CLIPS),
        "deformation_m": displacement,
        "glb_nodes": metrics["nodes"],
        "glb_animations": metrics["clips"],
        "glb_skins": metrics["skins"],
        "glb_images": metrics["images"],
    }, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
