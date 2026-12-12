"""A narrow velvet ribbon and small drop fitted to Alsu's F07 neck."""
import numpy as np


def make(actor, data, tri, xyz):
    # A tilted section rises behind the neck to clear the jacket collar.
    # Work in millimetres, casting from inside the neck through the skin.
    p = xyz*1000.
    slope = .434
    level = 1486.5
    h = p[:, 1]+slope*(p[:, 2]+10.)-level
    faces = tri[(h[tri].min(1) < 4.) & (h[tri].max(1) > -4.)]
    a, b, c = p[faces].transpose(1, 0, 2)
    normals = np.cross(b-a, c-a)
    joints = np.unique(data["JOINTS_0"][faces])
    weights = (data["WEIGHTS_0"][..., None]*(data["JOINTS_0"][..., None] == joints)).sum(1)

    def skin(angle, height):
        ray = np.column_stack((np.sin(angle), -slope*np.cos(angle), np.cos(angle)))
        start = np.array([0., level+48.*slope+height, -58.])
        den = np.einsum("ni,fi->nf", ray, normals)
        den[np.abs(den) < 1.e-9] = np.inf
        distance = np.sum((a-start)*normals, axis=1)/den
        hit = start + ray[:, None]*distance[..., None]
        scale = np.maximum(1.e-9, np.sum(normals**2, axis=1))
        u = np.sum(np.cross(hit-a, c-a)*normals, axis=2)/scale
        v = np.sum(np.cross(b-a, hit-a)*normals, axis=2)/scale
        bary = np.stack((1.-u-v, u, v), axis=2)
        valid = (distance>0.) & (bary.min(2) >= -1.e-5)
        if not valid.any(1).all():
            raise ValueError("Choker needs the closed neck section on Alsu's F07 head")
        cell = np.where(valid, distance, np.inf).argmin(1)
        row = np.arange(len(angle))
        coeff = bary[row, cell].clip(0, 1)
        influence = np.einsum("ni,nij->nj", coeff, weights[faces[cell]])
        return hit[row, cell], influence

    pos, color, bind, triangles = [], [], [], []

    def grid(points, tint, influence, loop=False):
        rows, n, _ = points.shape
        idx = np.arange(rows*n).reshape(rows, n) + len(pos)
        pos.extend(points.reshape(-1, 3))
        color.extend(np.broadcast_to(tint, points.shape).reshape(-1, 3))
        bind.extend(np.broadcast_to(influence, (rows, n, len(joints))).reshape(-1, len(joints)))
        if loop:
            idx = np.vstack((idx, idx[:1]))
        left, right = idx[:-1], np.roll(idx[:-1], -1, axis=1)
        up, across = idx[1:], np.roll(idx[1:], -1, axis=1)
        triangles.extend(np.stack([left, right, up, up, right, across], axis=-1).reshape(-1, 3))

    # A turned edge catches the light on either side of the matte centre.
    angle = np.arange(96)*np.pi/48.
    out = np.column_stack((np.sin(angle), np.zeros_like(angle), np.cos(angle)))
    layers, tints, anchors = [], [], []
    for y, depth, shade in ((-3.52, .86, .54), (-3.38, 1.38, .9), (-2.96, 1.7, 1.65),
                            (0., 1.72, .87), (2.96, 1.7, 1.12), (3.38, 1.38, 1.82),
                            (3.52, .86, .73)):
        surface, influence = skin(angle, y)
        layers.append(surface + depth*out)
        anchors.append(influence)
        tints.append(np.array([.0085, .0065, .0105])*shade)
    grid(np.array(layers), np.array(tints)[:, None], np.array(anchors))

    # Keep the pendant rigid by sharing the central skin sample. It rests
    # against the slope of the throat a few millimetres below the ribbon.
    origin = layers[3][0] - [0., 0., .29]
    anchor = anchors[3][0]
    up = np.array([0., .944, .33])
    out = np.array([0., -.33, .944])
    silver = np.array([.77, .77, .74])
    t = np.arange(24)*np.pi/12.

    def rim(x, y, depth, gauge):
        path = origin + np.outer(x, [1., 0., 0.]) + np.outer(y, up) + depth*out
        normal = np.cross(out, np.roll(path, -1, axis=0)-np.roll(path, 1, axis=0))
        normal /= np.linalg.norm(normal, axis=1, keepdims=True)
        a = np.arange(6)*np.pi/3.
        wire = np.cos(a)[:, None]*normal[:, None] + np.sin(a)[:, None]*out
        grid(path[:, None]+gauge*wire, silver*(.8+.24*np.sin(a))[:, None], anchor, True)

    rim(1.38*np.sin(t), -4.+2.37*np.cos(t), .91, .55)
    x = 3.37*np.sin(t)*(1.-.41*np.cos(t))
    y = 5.13*np.cos(t)
    rim(x, y-11.24, .66, .52)
    # A dark green cabochon and silver bezel echo the earrings.
    stone = np.array([.026, .136, .106])
    sections, shades = [], []
    for r, d, shade in ((1., .48, .3), (.88, 1.16, .58), (.61, 2.03, 1.6), (.28, 2.35, 1.1)):
        sections.append(origin + np.outer(r*x, [1., 0., 0.]) + np.outer(r*y-11.24, up) + d*out)
        shades.append(stone*shade)
    grid(np.array(sections)[:, ::-1], np.array(shades)[:, None], anchor)
    top = len(pos)-len(t)
    triangles.extend((top, top+i, top+i+1) for i in range(1, len(t)-1))

    bind = np.array(bind)
    strongest = (-bind).argsort(1)[:, :4]
    w = np.take_along_axis(bind, strongest, axis=1)
    w /= w.sum(1, keepdims=True)
    pos = np.asarray(pos)
    triangles = np.asarray(triangles)
    a, b, c = pos[triangles].transpose(1, 0, 2)
    normals = np.zeros_like(pos)
    for indices in triangles.T:
        np.add.at(normals, indices, np.cross(b-a, c-a))
    normals /= np.linalg.norm(normals, axis=1, keepdims=True)
    actor.mesh("Choker", {"POSITION": pos*.001, "NORMAL": normals, "COLOR_0": np.array(color),
                          "JOINTS_0": joints[strongest], "WEIGHTS_0": w}, triangles,
               actor.material("Choker"))


def nape(actor, data, tri, xyz, body_data):
    """Bridge the open F07 neck to the inner F08 summer collar."""
    # Both sides of the rear UV seam use the same position but different
    # skin swatches. The centre of the ribbing is the last new F08 vertex.
    halves = (
        ([712, 713, 711, 710, 708, 709, 722, 682, 696, 689, 684],
         [-1, 369, 368, 383, 384, 385, 386, 387, 388, 389]),
        ([751, 752, 750, 749, 747, 746, 760, 725, 738, 733, 728],
         [-1, 180, 181, 196, 197, 198, 199, 200, 201, 202]),
    )
    if np.linalg.norm(body_data["POSITION"][-1]-[0., 1.4648, -.119]) > .001:
        raise ValueError("Nape needs the centre rear seam of the Alsu summer top")
    patches, triangles = [], []
    for side, (skin, collar) in enumerate(halves):
        # Copy skin and shirt weights at every stitch so the bridge stays
        # attached while the clavicles and neck turn in opposite directions.
        # At the clavicle the two rims meet within 3 mm. Weld the
        # shared corner to avoid inverting a sliver as the arms swing.
        for key in ("POSITION", "JOINTS_0", "WEIGHTS_0"):
            data[key][skin[-1]] = body_data[key][collar[-1]]
        patch = {key: np.vstack([data[key][skin], body_data[key][collar[:-1]]])
                 for key in ("POSITION", "JOINTS_0", "WEIGHTS_0")}
        uv = np.array([[.886, .59], [.828, .594], [.785, .612], [.77, .63], [.724, .648],
                       [.70, .662], [.682, .679], [.67, .694], [.653, .714]])
        if side:
            uv[:, 0] = 1.-uv[:, 0]
        patch["TEXCOORD_0"] = np.vstack([data["TEXCOORD_0"][skin], uv])
        patch["COLOR_0"] = np.ones_like(patch["POSITION"])
        # The first two neck edges meet a single edge at the centre back.
        strip = [(0, 1, 11), (1, 12, 11), (1, 2, 12)]
        for i in range(2, 9):
            strip.extend(((i, i+1, i+10), (i+10, i+1, i+11)))
        strip.append((9, 10, 19))
        f = np.array(strip)
        if side:
            f = f[:, ::-1]
        a, b, c = patch["POSITION"][f].transpose(1, 0, 2)
        normals = np.zeros_like(patch["POSITION"])
        for corner in f.T:
            np.add.at(normals, corner, np.cross(b-a, c-a))
        normals[:len(skin)] = data["NORMAL"][skin]
        patch["NORMAL"] = normals / np.linalg.norm(normals, axis=1, keepdims=True)
        triangles.extend(f + side*len(normals))
        patches.append(patch)
    material = next(i for i, mat in enumerate(actor.d["materials"]) if mat["name"] == "f007_head")
    actor.mesh("Nape", {key: np.vstack([p[key] for p in patches]) for key in patches[0]},
               np.asarray(triangles), material)
