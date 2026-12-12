"""Fit the village imam's dark green chapan to Rocketbox Male_Adult_15.

The original tunic already has an outer shell, a folded edge and a lining.
Extend all three together, then sew the braid onto their actual skin weights.
The numbered patterns below refer to the unmodified M15 body vertex order.
"""
import numpy as np


def _smooth(t):
    a = np.clip(t, 0., 1.)
    return a*a*(3.-2.*a)


def _unit(a):
    return a / np.linalg.norm(a, axis=1, keepdims=True).clip(min=1e-10)


def _lengthen(actor, data, tri, xyz, robe, trousers):
    x, y, z = xyz.T
    amount = _smooth((.936-y)/.344)*robe
    # A little spare width for the moving leg, soft vertical folds at the sides.
    theta = np.arctan2(x, z)
    wave = (.007*np.cos(8*theta+.2)+.004*np.cos(13*theta))*amount
    xyz[:, 0] += .108*x*amount + wave*np.sin(theta)
    xyz[:, 2] += .103*z*amount + wave*np.cos(theta)
    xyz[:, 1] -= .225*amount
    # Take in the concealed inseam where the leading knee passes the front
    # overlap in the walk cycle. Preserve the boot cuff and the trouser seat.
    taper = np.clip((.102-abs(x))/.066, 0, 1)*trousers
    taper *= np.clip((y-.21)/.137, 0, 1)*np.clip((.72-y)/.167, 0, 1)
    xyz[:, 0] += .019*np.sign(x)*taper
    # Transfer part of either thigh's existing influence to the same calf.
    # At centre front/back both legs still contribute to the hanging panel.
    shin = .89*_smooth((.585-y)/.243)*robe
    bones = data['JOINTS_0']
    weights = data['WEIGHTS_0']
    calf = {actor.bones['Bip01 '+s+' Thigh']-2: actor.bones['Bip01 '+s+' Calf']-2
            for s in ('L', 'R')}
    for i in np.flatnonzero(shin):
        links = []
        for bone, weight in zip(bones[i], weights[i]):
            if not weight:
                continue
            split = shin[i] if bone in calf else 0.
            links.append((weight*(1-split), bone))
            if split:
                links.append((weight*split, calf[bone]))
        links = sorted(links, reverse=True)[:4]
        total = sum(w for w, _ in links)
        bones[i], weights[i] = 0, 0
        for k, (weight, bone) in enumerate(links):
            bones[i, k], weights[i, k] = bone, weight/total
    # Recalculate only the changed folds. Keep the original shoulder smoothing.
    normals = np.zeros_like(xyz)
    a, b, c = xyz[tri].transpose((1, 0, 2))
    cross = np.cross(b-a, c-a)
    for corner in tri.T:
        np.add.at(normals, corner, cross)
    change = ((amount > 0) | (taper > 0)) & (np.linalg.norm(normals, axis=1)>1.e-10)
    data['NORMAL'][change] = _unit(normals[change])


def dress(actor, data, tri, xyz):
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components

    edges = np.vstack((tri[:, :2], tri[:, 1:]))
    graph = coo_matrix((np.ones(len(edges)), edges.T), shape=(len(xyz), len(xyz)))
    group = connected_components(graph, directed=False)[1]
    if group[217] != 0 or group[338] != 4 or abs(xyz[217, 1]-.589) > .003:
        raise ValueError('Chapan requires the M15 tunic and original chart order')
    robe = np.isin(group, [0, 7, 8])
    _lengthen(actor, data, tri, xyz, robe, np.isin(group, [17, 18]))
    dye = data['COLOR_0']
    dye[robe | np.isin(group, [5, 6])] *= [.79, .84, .79]
    dye[np.isin(group, [1, 2, 3, 4])] = [.021, .073, .052]

    # Strips share the underlying bind rather than following one rigid spine.
    # The outer thread catches more light than the inset field of the braid.
    pale = np.array([.70, .482, .215])
    ochre = np.array([.368, .202, .065])
    shade = np.array([.068, .059, .024])
    velvet = np.array([.013, .047, .031])
    pos, color, normal, source, faces = [], [], [], [], []

    def band(ids, starts, ends, out, strands):
        ids = np.asarray(ids)
        count = len(strands)
        start = len(pos)
        for i, index in enumerate(ids):
            for j, (t, rise, yarn) in enumerate(strands):
                pos.append(starts[i]*(1.-t)+ends[i]*t + out[i]*rise*.001)
                color.append(yarn)
                normal.append(out[i])
                source.append(index)
                if i and j:
                    c = start+i*count+j
                    a, b, d = c-count-1, c-count, c-1
                    forward = np.dot(np.cross(pos[b]-pos[a], pos[d]-pos[a]), out[i])>0
                    faces.extend(((a,b,c),(a,c,d)) if forward else ((a,c,b),(a,d,c)))

    # Bottom turnback, in two halves to leave the side vents open.
    for hem, fold in [
            ([220,204,201,200,218,217,454,439,442,444,456],
             [221,205,202,203,219,216,453,440,441,443,455]),
            ([207,209,210,212,214,452,449,450,446],
             [206,208,211,213,215,451,448,447,445])]:
        p = xyz[hem]
        guide = _unit(p*[1,0,1.3])
        band(hem, p, xyz[fold], guide, [(0.,1.,shade),(.18,1.4,ochre),(.48,1.7,pale),
                                       (.82,1.2,ochre),(1.,1.,shade)])

    # The raised standing collar follows the actual, slightly asymmetric seam.
    rim = [82,83,79,51,54,63,61,59,56,55,341,343,345,346,335,334,362,257,258]
    foot = [85,86,118,52,52,53,62,60,57,58,340,342,344,336,337,337,372,269,270]
    guide = _unit(xyz[rim]*[1,0,1])
    band(rim, xyz[rim], xyz[foot], guide,
         [(0.,2.,pale),(.09,3.,ochre),(.15,3.,velvet),(.24,3.,pale),
          (.34,3.,ochre),(.48,3.8,pale),(.61,3.,ochre),(.69,3.,pale),
          (.76,3.,velvet),(.89,3.,ochre),(.94,3.,pale),(1.,2.,shade)])

    # A pair of narrow woven borders flanks the front opening. The centre
    # split is deliberately dark so the two fronts stay distinct in shade.
    seam = [217,216,199,185,184,147,146,154,245,244,266,263,261,262,258]
    points = xyz[seam].copy()
    points[:,0] = 0.
    points[:,2] += .002
    width = (.009 + .011*_smooth((points[:,1]-1.13)/.35))[:,None]*[1,0,0]
    band(seam, points-width, points+width, np.tile([0.,0.,1.], (len(seam),1)),
         [(0.,1.,shade),(.06,1.3,ochre),(.14,1.6,pale),(.24,1.5,ochre),(.30,1.,velvet),
          (.46,1.3,velvet),(.50,1.,velvet*.24),(.54,1.3,velvet),(.70,1.,velvet),
          (.76,1.5,ochre),(.86,1.6,pale),(.94,1.3,ochre),(1.,1.,shade)])
    actor.mesh('ChapanBraid', {'POSITION': np.array(pos), 'NORMAL': np.array(normal),
               'COLOR_0': np.array(color), 'JOINTS_0': data['JOINTS_0'][source],
               'WEIGHTS_0': data['WEIGHTS_0'][source]}, np.asarray(faces), actor.material('WovenBraid'))
    return tri
