"""Upper lid trim and curled lash fans bound to Alsu's F07 head."""
import numpy as np


# Anatomical rim, first skin loop, and temple. F07 uses asymmetric numbering.
_EYES = (
    (1, (1551, 1552, 1554, 1555, 1558, 1559), (1532, 1531, 1533, 1534, 1536, 1535), 1471, 1474, 1470, 1473),
    (-1, (1041, 1040, 1044, 1045, 1050, 1049), (1021, 1022, 1023, 1024, 1026, 1025), 951, 953, 952, 954),
)


def make(actor, data, tri, shapes, xyz, regions):
    """Sample the final skin, preserving its expression deltas and joint weights."""
    rows, faces = [], []
    morphs = {name: [] for name in shapes}
    rng = np.random.default_rng(216)
    brown = np.array([.012, .005, .004])

    def anchor(a, b, t):
        influences = {}
        for idx, f in ((a, 1-t), (b, t)):
            for j, w in zip(data["JOINTS_0"][idx], data["WEIGHTS_0"][idx]):
                influences[j] = influences.get(j, 0.) + f*w
        joints = sorted(influences, key=influences.get, reverse=True)[:4]
        weights = np.array([influences[j] for j in joints] + [0.]*(4-len(joints)))
        joints.extend([0]*(4-len(joints)))
        return (xyz[a]*(1-t) + xyz[b]*t, joints, weights/weights.sum(),
                {k: v[a]*(1-t) + v[b]*t for k, v in shapes.items()})

    def add(sample, mm, u, v, shade, curl=0.):
        p, joints, weights, delta = sample
        normal = np.array([p[0]*9., .12, 1.])
        rows.append((p + np.array(mm)*.001, normal/np.linalg.norm(normal),
                     (u, v), brown*shade, joints, weights))
        for name, vec in delta.items():
            morphs[name].append(vec + np.array([0., -curl, .18*curl])*.001 if name == "Blink" else vec)
        if v and u:
            i = len(rows)-4
            faces.extend(((i, i+2, i+1), (i+1, i+2, i+3)))

    for side, rim, upper, temple, corner, outer, tip in _EYES:
        # F07's vertex numbers are not portable to other head topologies.
        if (np.any(regions[list(rim + upper)] != 0) or
                not all(np.any(np.isin(tri, [a, b]).sum(1) == 2) for a, b in zip(rim, rim[1:]))):
            raise ValueError("Alsu lash anchors require the F07 eyelid topology")
        # Follow each diagonal into the temple. A shortcut across the corner
        # of the eye would disappear beneath the skin during the blink.
        sections = [(a, b, 0., t) for a, b, t in zip(rim, upper, (.03, .17, .35, .57, .81))]
        sections.extend((
            (rim[-1], upper[-2], .0, .78),
            (upper[-1], upper[-2], .12, .68),
            (upper[-1], temple, .10, .55),
            (corner, temple, .18, .57),
            (corner, outer, .23, .34),
            (tip, outer, .42, .434),
        ))
        for i, (a, b, lo, hi) in enumerate(sections):
            settle = .42 if i == 7 else .24 if i == 8 else 0.
            add(anchor(a, b, lo), (0, 0, .23), i/10, 0, 1., settle)
            add(anchor(a, b, hi), (0, 0, .25), i/10, 1, 2.4, settle)
        extent = np.abs(xyz[list(rim), 0])
        extent = (extent-extent[0])/(extent[-1]-extent[0])
        # Blend the tips toward warm brown instead of cutting an alpha map.
        # Each fan curls down with Blink while its root stays on the rim.
        for n in range(57):
            t = .068 + .90*(n+rng.uniform(.15, .85))/57
            edge = np.searchsorted(extent, t)-1
            f = (t-extent[edge])/(extent[edge+1]-extent[edge])
            root = anchor(rim[edge], rim[edge+1], f)
            length = (.41 + .59*np.sin(t*2.35))*rng.uniform(.68, 1.09)
            sweep = side*(6*t-1.6 + rng.uniform(-.6, .6))*length
            lift = (2.7 + rng.uniform(-.5, .6))*length
            width = rng.uniform(.109, .167)*length
            for u in (0., .25, .53, .78, 1.):
                x = sweep*u*(1.3-.3*u)
                y = lift*u*(1.42*u-.42)
                z = .21 + length*u*(6.9-2.55*u)
                for v in (0, 1):
                    w = (2*v-1)*width*(1-.78*u*u)
                    add(root, (x+w, y-w*sweep*.17, z), u, v,
                        1.05+u**3*9., y+1.85*length*u)
    attrs = {name: np.asarray(values) for name, values in zip(
        ("POSITION", "NORMAL", "TEXCOORD_0", "COLOR_0", "JOINTS_0", "WEIGHTS_0"), zip(*rows))}
    faces = np.array(faces)
    a, b, c = attrs["POSITION"][faces].transpose(1, 0, 2)
    back = np.cross(b-a, c-a)[:, 2] < 0
    faces[back] = faces[back, ::-1]
    actor.mesh("Hair", attrs, faces, actor.material("AlsuLashes"),
               {k: np.asarray(v) for k, v in morphs.items()})
