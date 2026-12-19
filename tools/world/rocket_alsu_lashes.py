"""Winged liner and upper and lower lash fans bound to Alsu's F07 head."""
import numpy as np


# Anatomical rim, first skin loop, and temple. F07 uses asymmetric numbering.
_EYES = (
    (1, (1551, 1552, 1554, 1555, 1558, 1559), (1532, 1531, 1533, 1534, 1536, 1535), 1471, 1474, 1470, 1473, 1364),
    (-1, (1041, 1040, 1044, 1045, 1050, 1049), (1021, 1022, 1023, 1024, 1026, 1025), 951, 953, 952, 954, 825),
)
_LOWER = {
    1: (1572, 1568, 1567, 1566, 1565, 1561, 1548),
    -1: (1062, 1060, 1057, 1054, 1055, 1052, 1036),
}


def make(actor, data, tri, shapes, xyz, regions):
    """Sample the final skin, preserving its expression deltas and joint weights."""
    rows, faces = [], []
    morphs = {name: [] for name in shapes}
    rng = np.random.default_rng(216)
    lower_rng = np.random.default_rng(1702)
    brown = np.array([.006, .003, .005])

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

    for side, rim, upper, temple, corner, outer, tip, brow in _EYES:
        # F07's vertex numbers are not portable to other head topologies.
        lower = _LOWER[side]
        if (np.any(regions[list(rim + upper + lower)] != 0) or
                not all(np.any(np.isin(tri, [a, b]).sum(1) == 2)
                        for arc in (rim, lower) for a, b in zip(arc, arc[1:]))):
            raise ValueError("Alsu lash anchors require the F07 eyelid topology")
        # Follow each diagonal into the temple. A shortcut across the corner
        # of the eye would disappear beneath the skin during the blink.
        sections = [(a, b, 0., t) for a, b, t in zip(rim, upper, (.04, .27, .49, .79, .98))]
        sections.extend((
            (rim[-1], upper[-2], .0, .96),
            (upper[-1], upper[-2], .05, .91),
            (upper[-1], temple, .06, .94),
            (corner, temple, .13, .90),
            (corner, outer, .17, .61),
            (tip, outer, .20, .64),
            (tip, brow, .06, .22),
        ))
        for i, (a, b, lo, hi) in enumerate(sections):
            settle = .42 if i == 7 else .24 if i == 8 else 0.
            clearance = .29 + .32*np.clip((i-6)/3,0.,1.)
            # The last three triangles fan out in different directions.
            # Round the lower edge through the corner and taper the top
            # towards the temple without a notch at the last diagonal.
            low, high = {8: (-.37,0.), 9: (-.74,-.98),
                         10: (-.58,-1.05), 11: (.12,.11)}.get(i,(0.,0.))
            add(anchor(a, b, lo), (0, low, clearance), i/len(sections), 0, 1., settle)
            add(anchor(a, b, hi), (0, high, clearance+.02), i/len(sections), 1, 1.65, settle)
        # A single point on the fixed temple triangle finishes the wing.
        # The tip remains clear of the mobile lid even at full closure.
        point = len(rows)
        end = 826 if side < 0 else 1367
        if not np.any(np.isin(tri, [tip, brow, end]).sum(1) == 3):
            raise ValueError("Alsu liner requires the outer F07 temple triangle")
        add(anchor(brow, end, .84), (0, 0, .61), 1., 0., 1.6)
        faces.append((point-2, point, point-1))
        extent = np.abs(xyz[list(rim), 0])
        extent = (extent-extent[0])/(extent[-1]-extent[0])
        # Blend the tips toward warm brown instead of cutting an alpha map.
        # Each fan curls down with Blink while its root stays on the rim.
        liner_end = len(rows)
        for n in range(57):
            t = .068 + .90*(n+rng.uniform(.15, .85))/57
            edge = np.searchsorted(extent, t)-1
            f = (t-extent[edge])/(extent[edge+1]-extent[edge])
            root = anchor(rim[edge], rim[edge+1], f)
            # Small mascara clusters share a direction, with single long
            # strands extending the silhouette on the outer third.
            cluster = n % 4
            length = (.35 + .65*np.sin(t*2.22))*rng.uniform(.79, 1.02)
            length *= 1.15 if cluster == 2 else .96
            sweep = side*(9.6*t-2.1 + (1.5-cluster)*.42 + rng.uniform(-.47, .47))*length
            lift = (5.82 + rng.uniform(-.74, .83))*length
            width = rng.uniform(.20, .27)*length
            for u in (0., .25, .53, .78, 1.):
                x = sweep*u*(1.3-.3*u)
                y = lift*u*(1.42*u-.42)
                z = .21 + length*u*(7.5-2.8*u)
                for v in (0, 1):
                    w = (2*v-1)*width*(1-.91*u*u)
                    add(root, (x+w, y-w*sweep*.17, z), u, v,
                        1.05+u**3*5., y+1.85*length*u)
        # Leave the tear duct bare. Shorter hairs on the lower lid angle
        # away from the globe before sweeping down and toward the temple.
        extent = np.abs(xyz[list(lower), 0])
        extent = (extent-extent[0])/(extent[-1]-extent[0])
        upper_end = len(rows)
        for n in range(35):
            t = .095 + .855*(n+lower_rng.uniform(.10, .90))/35
            edge = np.searchsorted(extent, t)-1
            f = (t-extent[edge])/(extent[edge+1]-extent[edge])
            root = anchor(lower[edge], lower[edge+1], f)
            length = (.42+.58*np.sin(2.58*t))*lower_rng.uniform(.72, 1.15)
            sweep = side*(3.25*t-.78+lower_rng.uniform(-.48,.48))*length
            width = lower_rng.uniform(.118,.161)*length
            for u in (0., .34, .70, 1.):
                x = sweep*u*(1.17-.17*u)
                y = -.42-length*u*(2.25+1.39*u)
                z = .48+length*u*(4.50-1.36*u)
                for v in (0, 1):
                    w = (2*v-1)*width*(1-.91*u*u)
                    add(root, (x+w, y+w*sweep*.29, z), u, v, 3.2+u**2*9.)
        # Keep the continuous liner separate from the two fans in UV
        # space so the shader can retire fine strands independently.
        for i in range(liner_end, len(rows)):
            p, normal, (u, v), tint, joints, weights = rows[i]
            rows[i] = p, normal, (u+(2 if i < upper_end else 4), v), tint, joints, weights
    attrs = {name: np.asarray(values) for name, values in zip(
        ("POSITION", "NORMAL", "TEXCOORD_0", "COLOR_0", "JOINTS_0", "WEIGHTS_0"), zip(*rows))}
    faces = np.array(faces)
    a, b, c = attrs["POSITION"][faces].transpose(1, 0, 2)
    back = np.cross(b-a, c-a)[:, 2] < 0
    faces[back] = faces[back, ::-1]
    actor.mesh("Hair", attrs, faces, actor.material("AlsuLashes"),
               {k: np.asarray(v) for k, v in morphs.items()})
