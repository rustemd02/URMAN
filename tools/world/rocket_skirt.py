"""Gulsina's wool skirt, fitted over F14's ankle boots and under the cardigan."""
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components


_RING = 72


def _ease(value):
    a = np.clip(value, 0, 1)
    return a*a*(3-2*a)


def _panels(actor, seated):
    # Cross sections from waist to turn-up. Front and back follow different
    # paths: on the bench the back lies on the slats up to their leading edge.
    # Each row holds half width, front Y/Z, rear Y/Z and lateral centre.
    if seated:
        sections = [
            (.149, .714, .134, .597, -.052,  .000),
            (.161, .701, .151, .543, -.061,  .000),
            (.174, .688, .172, .497, -.056,  .000),
            (.181, .679, .223, .468, -.020,  .000),
            (.185, .662, .288, .463,  .054,  .000),
            (.197, .638, .354, .463,  .161, -.006),
            (.201, .619, .422, .464,  .243, -.015),
            (.197, .589, .486, .465,  .289, -.027),
            (.185, .547, .521, .443,  .312, -.037),
            (.178, .487, .541, .398,  .314, -.043),
            (.173, .402, .559, .347,  .311, -.041),
            (.178, .315, .575, .289,  .301, -.032),
            (.188, .244, .584, .226,  .296, -.028),
            (.193, .212, .587, .208,  .302, -.024),
        ]
    else:
        sections = [
            (.150, .970, .087, .970, -.131, 0),
            (.165, .912, .095, .912, -.143, 0),
            (.180, .864, .102, .864, -.150, 0),
            (.188, .790, .108, .790, -.150, 0),
            (.196, .703, .109, .703, -.153, 0),
            (.210, .600, .114, .600, -.160, 0),
            (.224, .495, .120, .495, -.176, 0),
            (.240, .390, .128, .390, -.194, 0),
            (.256, .284, .139, .284, -.209, 0),
            (.270, .203, .151, .203, -.220, 0),
            (.271, .180, .151, .180, -.221, 0),
        ]

    n = _RING
    rows = len(sections)
    levels = np.r_[np.arange(rows-1, step=.5), rows-1.10, rows-1.04, rows-1.]
    angle, height = np.meshgrid(np.arange(n)*2*np.pi/n, levels)
    u, t = angle.ravel(), height.ravel() / (rows-1)
    rx, fy, fz, by, bz, cx = PchipInterpolator(np.arange(rows), sections)(height.ravel()).T
    s, c = np.sin(u), np.cos(u)
    # Uneven flutes, anchored at the waist, stronger on the free lower edge.
    a = u + .027*np.sin(4*u + t*1.6) + .035*t
    pleat = .64*np.sin(a*12 + .3) + .22*np.sin(a*24 - .6) + .36*np.sin(7*a + 1.7)
    warp = (.002 + .013*t)*pleat
    if seated:
        warp *= .42 + .58*_ease((t-.57)/.37)
    x = cx + (rx+warp)*s
    y = (fy+by + (fy-by)*c)*.5
    z = (fz+bz + (fz-bz)*c)*.5 + warp*c
    y += .005*t**2*np.cos(5*a) + .002*t*np.sin(3*a+.8)
    if seated:
        # Soft hollows between the knees and small gathers at the sides.
        y -= .018*np.exp(-(x/.062)**2 - ((t-.43)/.16)**2)*_ease(c)
        z += .012*np.sin(27*t+1.6*s)*s**4*np.exp(-((t-.56)/.17)**2)
    points = np.column_stack((x, y, z))
    weights = np.zeros((len(t), 4))
    joints = np.zeros((len(t), 4), dtype=int)
    pelvis = actor.bones["Bip01 Pelvis"] - 2
    if seated:
        # Inverse of the F14 pelvis skin transform at the first key of Bench.
        # The legs cross behind the cloth. Binding that lower edge to the
        # crossed shins would turn the fabric inside out.
        basis = np.array([[.992737, .108142, -.052703],
                          [-.064094, .846189, .529014],
                          [.101805, -.521794, .846975]])
        points = np.einsum("ni,ij->nj", points - [-.099112, -.152183, .565994], basis)
        joints[:, 0], weights[:, 0] = pelvis, 1.
    else:
        # Keep the waistband tucked into the cardigan. Bridge the space
        # between the thighs and share the trailing cloth across both calves.
        left = .5 + (.45 - .21*t)*s
        hip = 1 - _ease((.935-y)/.172)
        shin = _ease((.594-y)/.214)
        for i, side in enumerate(("L", "R")):
            rate = left if i == 0 else 1-left
            joints[:, i] = actor.bones[f"Bip01 {side} Thigh"] - 2
            joints[:, i+2] = np.where(hip > 0, pelvis, actor.bones[f"Bip01 {side} Calf"] - 2)
            weights[:, i] = rate*(1-hip-shin)
            weights[:, i+2] = rate*shin
        weights[:, 2] += hip
        joints[weights == 0] = 0

    # Dark mulberry wool, with a narrow doubled woven edging.
    shade = (.79 + .1*pleat + .042*np.sin(4*u + .9*t) + .08*t)
    colors = shade[:, None]*np.array([.055, .034, .047])
    colors[-3*n:-2*n] *= [1.32, 1.20, 1.13]
    colors[-n:] *= .64
    v = np.arange(len(points)-n)
    w = v + 1 - n*((v+1) % n == 0)
    faces = np.vstack((np.column_stack((v, v+n, w)), np.column_stack((w, v+n, w+n))))
    normals = np.zeros_like(points)
    a, b, c = points[faces].transpose(1, 0, 2)
    area = np.cross(b-a, c-a)
    for corner in faces.T:
        np.add.at(normals, corner, area)
    normals /= np.linalg.norm(normals, axis=1, keepdims=True)
    # Godot derives tangents on the animated pleats for both LODs.
    # Carry the pattern coordinates through the two morph targets.
    uv = np.column_stack((u / (2*np.pi), t))
    return {"POSITION": points, "NORMAL": normals, "COLOR_0": colors, "TEXCOORD_0": uv,
            "JOINTS_0": joints, "WEIGHTS_0": weights}, faces


def dress(actor, data, tri, xyz):
    """Return the retained body triangles. Exactly one skirt is visible per placement."""
    edges = np.vstack((tri[:, :2], tri[:, 1:]))
    graph = coo_matrix((np.ones(len(edges)), edges.T), shape=(len(xyz), len(xyz)))
    islands = connected_components(graph, directed=False)[1]
    # Only the two leg panels span both hip and knee. Keep the exposed
    # stockings inside the boot tops, out of the sole sampling surfaces.
    legs = np.isin(islands, np.intersect1d(islands[xyz[:, 1]<.35], islands[xyz[:, 1]>.8]))
    data["COLOR_0"][legs] = [.20, .17, .18]
    keep = ~legs[tri[:, 0]] | (xyz[tri, 1].min(axis=1)<.29)
    wool = actor.material("MulberryWool")
    for piece in ("Skirt", "BenchSkirt"):
        vertices, faces = _panels(actor, piece == "BenchSkirt")
        shapes = None
        if piece == "Skirt":
            # The shins separate more than the static opening during a full
            # step. Release front and back pleats independently below the hips.
            p = vertices["POSITION"]
            side = np.cos(np.arange(len(p)) * (2*np.pi/_RING))
            fall = np.clip((.78-p[:, 1])/.55, 0, 1)**1.14
            shapes = {
                "FrontFold": (np.maximum(0, side)**.65 * fall)[:, None] * [0, .056, .234],
                "BackFold": (np.maximum(0, -side)**.65 * fall)[:, None] * [0, -.072, -.262],
            }
        actor.mesh(piece, vertices, faces, wool, shapes)
        if shapes:
            # Unlike the facial shapes these corrections must survive the
            # distance switch. Share their two buffers across both LODs.
            near, far = actor.d["meshes"][-2:]
            far["weights"] = near["weights"]
            far["extras"] = near["extras"]
            far["primitives"][0]["targets"] = near["primitives"][0]["targets"]
    return tri[keep]


def sweep(actor):
    """Key the opening against heel contact. Reset both pleats when stopping."""
    nodes = [i for i, n in enumerate(actor.nodes) if n["name"].startswith(actor.prefix+"_Skirt_LOD")]
    # One step, heel strike to heel strike. The trailing edge catches up
    # a fraction later than the cloth over the advancing knee.
    half = np.array([[1., 1.], [.83, .93], [.62, .80], [.37, .58], [.19, .30],
                     [.25, .20], [.50, .40], [.82, .76], [1., .98]])
    walk = np.vstack((half, half, half[:1]))
    for animation in actor.d["animations"]:
        samples = walk if animation["name"].endswith("_Walk") else np.zeros((2, 2))
        clock = animation["samplers"][0]["input"]
        duration = actor.d["accessors"][clock]["max"][0]
        time = np.linspace(0, duration, len(samples))
        sampler = len(animation["samplers"])
        animation["samplers"].append({"input": actor.put(time, "SCALAR", bounds=True),
                                      "output": actor.put(samples.ravel(), "SCALAR")})
        for node in nodes:
            animation["channels"].append({"sampler": sampler, "target": {"node": node, "path": "weights"}})
