"""Alsu's two fitted outfits on the F07 and F08 Rocketbox charts.

Tints multiply the original linear albedo. Separate the garment panels before
dyeing them so neither the neckline nor the cuffs tint the exposed skin.
"""
import numpy as np
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components


def _islands(tri, count):
    edges = np.vstack((tri[:, :2], tri[:, 1:]))
    graph = coo_matrix((np.ones(len(edges)), edges.T), shape=(count, count))
    return connected_components(graph, directed=False)[1]


def _jacket(dye, uv, group):
    # F07. The two jeans panels stop at the tops of the boots.
    dye[group <= 1] = (.118, .103, .119)
    dye[(group >= 2) & (group <= 27)] = (.57, .54, .61)
    dye[group >= 57] = (.57, .54, .61)
    dye[(group >= 28) & (group <= 39)] = (1., .32, .76)
    # A darker folded facing, cuffs and binding on the cherry leather.
    dye[np.isin(group, [29, 30, 31, 35, 36, 38])] = (.73, .25, .58)
    # Dark leather at the belt and neutral highlights on the brass buckle.
    u, v = uv.T
    belt = (group == 28) & (v > .644) & (v < .679)
    dye[belt] = (.46, .225, .33)
    dye[belt & (abs(u - .5) < .036)] = (.86, .72, .62)
    # The insert on the original coat is bright magenta. Register just
    # this panel on a clean, dark woven swatch of the same cloth atlas.
    lining = group == 40
    uv[lining] = [.15, .775] + (uv[lining] - [.5, .57]) * [.72, .58]
    dye[lining] = (.068, .135, .148)


def _summer(actor, data, tri, group):
    dye, uv = data["COLOR_0"], data["TEXCOORD_0"]
    dye[group <= 4] = (.032, .171, .187)
    dye[np.isin(group, [1, 2, 3, 4])] = (.016, .086, .10)
    # Keep the wash and stitching of the denim and the leather belt.
    jeans = (group >= 5) & (group <= 8)
    belt = np.clip((.642 - uv[:, 1]) / .029, 0, 1)
    dye[jeans] = np.array([.33, .36, .51]) + belt[jeans, None] * [.42, .20, .09]
    dye[(group >= 9) & (group <= 16)] = (.19, .22, .29)
    dye[group >= 21] = (.57, .68, .69)

    # Reuse the plain jersey on the back of the shirt. Split the UV seam
    # just below the stitched collar so no triangle crosses the print.
    center = uv[tri].mean(axis=1)
    front = (group[tri[:, 0]] == 0) & (center[:, 1] > .465)
    panel = data.copy()
    plain = panel["TEXCOORD_0"] = uv.copy()
    plain[:, 0] = .5 + (uv[:, 0] - .5) * .84
    plain[:, 1] = .263 - (uv[:, 1] - .465) * .785
    fabric = next(i for i, mat in enumerate(actor.d["materials"]) if mat["name"] == "f008_body")
    x, y, z = panel["POSITION"].T
    panel["TEXCOORD_1"] = np.column_stack((.5+x/.30,(1.365-y)/.30))
    panel["COLOR_0"] = np.column_stack((dye,z>0))
    actor.mesh("Top", panel, tri[front], fabric)
    # F08 left a hole behind the neck underneath the original long
    # hair, with its shadow painted on the shoulder blades. Continue
    # the jersey up to a narrow folded seam at the actual nape.
    back = (group == 0) & (uv[:,1] < .405)
    uv[back,1] *= .66
    n = len(uv)
    src = [59,60,136,180]
    for key, arr in data.items():
        data[key] = np.vstack((arr,arr[src]))
    data["POSITION"][n:] = [[0,1.451,-.132],[0,1.467,-.124],
                            [0,1.4676,-.1214],[0,1.4648,-.119]]
    data["NORMAL"][n:] = [[0,.414,-.91],[0,.707,-.707],[0,.99,-.141],[0,.09,.996]]
    data["TEXCOORD_0"][n:,0] = .5
    data["COLOR_0"][[60,136,180,264,332,369,n+1,n+2,n+3]] *= .72
    strips = []
    center = [29,n,n+1,n+2,n+3]
    for left, side in ((True,[26,59,60,136,180]),(False,[231,261,264,332,369])):
        for j in range(len(side)-1):
            a,b,c,d = side[j], center[j], side[j+1], center[j+1]
            strips.extend([(b,a,c),(b,c,d)] if left else [(a,b,c),(c,b,d)])
    # Keep one pair of hands, jeans and footwear for both silhouettes.
    # Split the covered forearms and the watch off the shared body.
    import rocket_alsu_hood
    import rocket_alsu_sleeves
    joined = np.vstack((tri,strips))
    rocket_alsu_sleeves.make(actor, data, joined, data["POSITION"])
    rocket_alsu_hood.make(actor, data, joined, data["POSITION"])
    ids = group[tri[:,0]]
    actor.mesh("Tee", data, np.vstack((tri[(ids<=4) & ~front],strips)), fabric)
    bare = np.isin(ids,[17,19,21,22,23,24])
    actor.mesh("Forearms", data, tri[bare], fabric)
    return tri[(ids>4) & ~bare]


def dress(role, actor, data, tri, xyz):
    group = _islands(tri, len(xyz))
    data["COLOR_0"].fill(1.)
    if role == "Alsu":
        if group.max() != 68 or (group == 40).sum() != 32:
            raise ValueError("Alsu's winter palette requires the F07 clothing charts")
        _jacket(data["COLOR_0"], data["TEXCOORD_0"], group)
        return tri
    if role == "AlsuSummer":
        if group.max() != 24 or (group == 0).sum() != 415:
            raise ValueError("Alsu's summer palette requires the F08 clothing charts")
        return _summer(actor, data, tri, group)
    raise ValueError(role)
