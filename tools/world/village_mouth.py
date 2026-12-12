"""Oral cavity, dentition and tongue for the full MakeHuman hm08 portraits.

Sources in makehuman_system_assets_cc0.zip: teeth/teeth_base and tongue/tongue01
(Data Collection AB, Joel Palmius and Jonas Hauquier, CC0). The OBJ positions
belong to a different rest shape. Fit the original faces to each character's
helper vertices via the supplied .mhclo bindings before applying jaw motion.
"""
from functools import lru_cache
from io import BytesIO, StringIO
from pathlib import Path
from zipfile import ZipFile

import numpy as np
from PIL import Image


@lru_cache(maxsize=1)
def _cavity_light():
    """Ambient occlusion in *topological* distance from the lip opening.

    The mouth lining is continuous with the lips in hm08. Keep the existing
    surface, including its expression weights. A spatial cutoff would shade
    the upper lip or the chin on some faces. Indices below are zero-based.
    """
    light = np.ones((13380, 3), dtype=np.float32)
    # The lip contact line, then the turn onto the inside of the lips.
    rim = [474,473,472,471,470,5362,469,419,418,433,3732,431,432,3707,444,437,
           475,481,487,493,7242,7236,7230,7197,7204,10375,7192,7191,10400,
           7193,7178,7179,7225,11964,7226,7227,7228,7229]
    fold = [520,521,522,514,515,5360,516,421,420,436,3731,434,435,3708,445,
            446,519,518,517,523,7264,7265,7266,7206,7205,10376,7195,7194,
            10399,7196,7180,7181,7263,11962,7262,7261,7268,7267]
    light[rim] = (.72, .57, .60)
    light[fold] = (.245, .135, .160)
    # Eleven further 38-vertex loops, including the closed rear of the mouth.
    # Each has 17 + 15 contiguous vertices and six late-inserted edge points.
    left = [5359,5350,5349,5348,5347,5358,5357,5356,5355,5366,5365]
    right = [11961,11952,11951,11950,11949,11960,11959,11958,11957,11968,11967]
    for i, value in enumerate((.105,.060,.038,.026,.018,.012,.008,.006,.005,.004,.003)):
        ring = [*range(524+17*i, 541+17*i), *range(7269+15*i, 7284+15*i),
                3709+i, 3730-i, 10377+i, 10398-i, left[i], right[i]]
        light[ring] = (value, .48*value, .60*value)
    return light


def shade_mouth(vertex_ids, colors):
    """Multiply skin RGB in place, preserving alpha and duplicate UV seams."""
    colors[:, :3] *= _cavity_light()[vertex_ids]
    return colors


def _surface(archive, path, texture):
    """Keep all original quads and sample their diffuse maps at each corner."""
    uv, quads = [], []
    for line in archive.read(path+'.obj').decode().splitlines():
        if line.startswith('vt '):
            _, u, v, *_ = line.split()
            uv.append((float(u), 1-float(v)))
        elif line.startswith('f '):
            quads.append([x.split('/')[:2] for x in line.split()[1:]])
    indices, texcoords = np.moveaxis(np.asarray(quads, dtype=np.int32)-1, -1, 0)
    triangles = indices[:, (0,1,2, 0,2,3)].reshape(-1, 3)
    # Step very slightly into each UV island to avoid its unpainted border.
    corners = np.asarray(uv)[texcoords]
    corners += .05 * (corners.mean(axis=1, keepdims=True)-corners)
    with Image.open(BytesIO(archive.read(path.rsplit('/',1)[0]+'/'+texture))) as image:
        xy = np.rint(corners * (np.asarray(image.size)-1)).astype(int)
        samples = np.asarray(image)[xy[...,1], xy[...,0], :3] / 255.
    samples = np.where(samples <= .04045, samples/12.92, ((samples+.055)/1.055)**2.4)
    # Welding by source position retains shared normals at UV seams.
    count = np.bincount(indices.ravel())
    rgb = np.zeros((len(count), 3))
    np.add.at(rgb, indices, samples)
    rgb /= count[:, None]
    header, rows = archive.read(path+'.mhclo').decode().split('verts 0', 1)
    return triangles, rgb, header, np.loadtxt(StringIO(rows))


@lru_cache(maxsize=1)
def _bindings(pack):
    with ZipFile(pack/'mh-assets-cc0.zip') as archive:
        faces, color, header, bind = _surface(archive, 'teeth/teeth_base/teeth_base', 'teeth.png')
        web, muscle, _, tongue = _surface(archive, 'tongue/tongue01/tongue01', 'tongue01_diffuse.png')
    axes = {s[0]: s[1:] for s in map(str.split, header.splitlines()) if s and s[0].endswith('_scale')}
    spans = np.array([axes[k+'_scale'] for k in 'xyz'], dtype=float)
    refs = bind[:, :3].astype(int)
    weights = bind[:, 3:6]
    weights /= weights.sum(axis=1, keepdims=True)
    # Both arches overlap in height. Classify them by helper assignment,
    # never by a Y threshold that would bend the incisors during a smile.
    lower = (refs[:, 0] < 15060).astype(float)
    if not (np.all((14992 <= refs) & (refs < 15128)) and
            np.all((refs < 15060) == lower[:, None])):
        raise ValueError('Expected the hm08 upper/lower teeth helpers')
    # The gingiva joins behind the molars. Blend across that bridge only.
    # Each of the 32 separate teeth retains a rigid weight of 0 or 1.
    edges = np.vstack((faces[:, (0,1)], faces[:, (1,2)], faces[:, (2,0)]))
    i, j = np.concatenate((edges, edges[:, ::-1])).T
    for _ in range(3):
        lower = .5*lower + .5*np.bincount(i, lower[j])/np.bincount(i)
    triangles = np.vstack((faces, web+len(refs))).astype(np.uint16)
    return refs, weights, bind[:, 6:9], spans, tongue.astype(int), color, muscle, triangles, lower


def build_mouth(head, scale, anchor, centres, pack):
    """Return rest positions, linear RGBA, triangle indices and jaw weights.

    head is the complete morphed hm08 in source order, before expressions.
    centres holds both eye centres in hm08 space. anchor and scale transfer
    the result into the same bind space as the face. pack is the source dir.
    """
    refs, weights, offsets, spans, tongue, color, muscle, triangles, lower = _bindings(Path(pack))
    axis = np.arange(3)
    a, b = spans[:, :2].astype(int).T
    ratios = np.abs(head[a, axis] - head[b, axis]) / spans[:, 2]
    teeth = np.einsum('ij,ijk->ik', weights, head[refs]) + offsets*ratios
    soft = head[tongue]
    # Fade enamel into shadow towards the molars. Use the character's own
    # dental arch as a ruler so the same profile also fits shorter faces.
    back = head[14992:15128, 2].min()
    front = teeth[:, 2].max()
    reach = np.clip((teeth[:, 2]-back)/(front-back), 0, 1)
    exposure = (.018 + .86*reach**3) * (1-.18*lower)
    enamel = color * exposure[:, None] * [1., .96, .88]
    tip = np.clip((soft[:, 2]-soft[:, 2].min()) / np.ptp(soft[:, 2]), 0, 1)
    tongue_color = muscle * (.009+.135*tip[:, None]**3) * [1., .58, .62]
    rgb = np.vstack((enamel, tongue_color))
    rgba = np.column_stack((rgb, np.ones(len(rgb)))).astype(np.float32)
    # The root of the tongue stays near the pharynx as the mandible drops.
    jaw = np.concatenate((lower, .22+.73*tip)).astype(np.float32)
    points = (np.vstack((teeth, soft))-np.mean(centres, axis=0))*scale + anchor
    return points.astype(np.float32), rgba, triangles, jaw
