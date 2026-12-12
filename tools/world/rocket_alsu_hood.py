"""Soft dropped hood, drawcords and aglets for the F08 fleece."""
import numpy as np
from scipy.interpolate import CubicSpline


def braid(points):
    """Clear the fleece with the loose braid; keep the roots fixed."""
    p = points.copy()
    y = points[:, 1]
    p[:, 2] += .008*np.exp(-((y-1.332)/.119)**4)
    p[:, 1] += .014*np.exp(-((y-1.477)/.052)**2)
    p[:, 0] -= .012*np.exp(-((y-1.466)/.062)**2)
    return p


# Sections from the centre front to the centre back, in millimetres.
# Trace the outer fold, turned casing and shadowed lining in that order.
_SECTIONS = np.array([
    [[0,1374,27],[0,1371,40],[0,1380,44],[0,1390,37],[0,1396,42],
     [0,1407,39],[0,1410,34],[0,1409,28],[0,1400,15],[0,1391,11]],
    [[43,1382,21],[46,1387,34],[46,1396,37],[45,1411,29],[46,1419,33],
     [42,1429,28],[39,1432,22],[36,1431,17],[35,1415,9],[39,1404,1]],
    [[83,1413,-5],[89,1424,5],[88,1437,8],[81,1446,-1],[78,1455,1],
     [70,1462,-4],[65,1465,-10],[61,1464,-16],[59,1445,-21],[66,1432,-20]],
    [[113,1442,-62],[115,1458,-52],[104,1467,-51],[94,1465,-55],[87,1477,-57],
     [77,1484,-63],[70,1485,-65],[65,1482,-68],[61,1474,-70],[66,1461,-68]],
    [[126,1432,-118],[131,1443,-133],[123,1454,-138],[115,1460,-126],[109,1467,-129],
     [98,1476,-123],[89,1479,-118],[82,1478,-112],[72,1469,-102],[54,1463,-96]],
    [[121,1372,-135],[134,1376,-149],[131,1397,-165],[122,1408,-157],[116,1422,-163],
     [111,1438,-159],[103,1448,-150],[95,1450,-142],[75,1452,-124],[42,1470,-110]],
    [[91,1301,-133],[106,1298,-154],[115,1338,-186],[102,1355,-178],[99,1378,-190],
     [96,1398,-187],[93,1406,-181],[90,1410,-174],[61,1423,-161],[30,1472,-112]],
    [[47,1242,-123],[55,1238,-147],[69,1293,-186],[62,1314,-184],[59,1340,-202],
     [52,1358,-203],[50,1366,-197],[49,1368,-188],[39,1384,-169],[16,1473,-115]],
    [[0,1210,-116],[0,1207,-142],[0,1265,-175],[0,1302,-182],[0,1325,-199],
     [0,1343,-203],[0,1349,-197],[0,1353,-188],[0,1374,-171],[0,1473,-116]]
], dtype=float)


def _hood(s, t):
    mirror = _SECTIONS[-2::-1]*[-1., 1., 1.]
    around = CubicSpline(np.arange(17), np.vstack((_SECTIONS, mirror)), bc_type="periodic")
    p = CubicSpline(np.arange(10), around(s), axis=1, bc_type="natural")(t).transpose(1, 0, 2)
    x, y, z = p.transpose(2, 0, 1)
    s = np.where(s > 8, s-16, s)[None, :]
    t = t[:, None]
    # The plait presses the folded edge down over the right clavicle.
    y -= 13.*np.exp(-((s+3.0)/.95)**2)*np.sin(t*np.pi/9.)
    x += 5.2*np.exp(-((s+2.35)/.8)**2)
    # A shallow diagonal gather below the cord channel. Long soft folds
    # taper out at both seams and a stitched ridge follows the back panel.
    back = np.clip((abs(s)-4.)/2., 0., 1.)
    arc = np.sin(t*np.pi/9.)
    wave = np.sin(3.5*s+.5*t)+.47*np.sin(6.26*s-.45*t)
    center = (8.-abs(s))/.084
    ridge = np.exp(-center**2)
    y += arc*(3.25*wave + 4.*np.sin(s))
    z += arc*(back*(7.4*wave - 1.17*ridge) + (1.-back)*1.85*np.sin(3.*s-t))
    x += arc*2.7*np.sin(t+1.5*s)
    # Ease the lining over the shirt collar before it tucks into the seam.
    z -= back*14.*np.exp(-((t-8.68)/.44)**2)*np.minimum(1., (9.-t)*7.)
    shade = np.interp(t, np.arange(10), [.49,.75,.91,.59,.85,.96,.93,.73,.45,.32])
    shade = shade - arc*back*(.07*wave+.15*ridge)
    return p, np.repeat(shade[..., None], 3, axis=2)


def _unit(v):
    return v / np.maximum(1.e-10, np.linalg.norm(v, axis=-1, keepdims=True))


def _send(actor, name, grids):
    vertices, triangles, colors = [], [], []
    for p, color, closed in grids:
        rows, n = p.shape[:2]
        idx = np.arange(rows*n).reshape(rows, n) + len(vertices)
        vertices.extend(p.reshape(-1, 3))
        colors.extend(np.broadcast_to(color, p.shape).reshape(-1, 3))
        if closed:
            idx = np.vstack([idx, idx[0]])
        a, b = idx[:-1], np.roll(idx[:-1], -1, axis=1)
        c, d = idx[1:], np.roll(idx[1:], -1, axis=1)
        triangles.extend(np.stack([a, b, c, c, b, d], axis=-1).reshape(-1, 3))
    pos, tri = np.asarray(vertices), np.asarray(triangles)
    a, b, c = pos[tri].transpose(1, 0, 2)
    normals = np.zeros_like(pos)
    for indices in tri.T:
        np.add.at(normals, indices, np.cross(b-a, c-a))

    # Blended over the two thoracic joints, with just enough clavicle
    # influence to let the casing follow a lifted arm.
    x, y, z = pos.T
    rear = np.clip((-z-40.)/80., 0, 1)
    chest = np.interp(y, [1290., 1310., 1350., 1380., 1410.], [0., .1, .47, .8, 1.])
    chest += rear*(np.interp(y, [1215., 1280., 1340., 1410.], [.08,.32,.55,1.])-chest)
    shoulder = np.clip((abs(x)-55.)/180., 0., .39)*np.clip((y-1330.)/106., 0., 1.)
    w = np.column_stack(((1.-shoulder)*chest, (1.-shoulder)*(1.-chest),
                         shoulder*(x>0.), shoulder*(x<=0.)))
    ids = [actor.bones["Bip01 "+bone]-2 for bone in ("Spine2","Spine1","L Clavicle","R Clavicle")]
    attrs = {"POSITION": pos*.001, "NORMAL": _unit(normals), "COLOR_0": np.clip(colors, 0., 1.),
             "WEIGHTS_0": w, "JOINTS_0": np.broadcast_to(ids, w.shape)}
    if name == "Hood":
        # Match the fleece scale on the sleeves and torso.
        attrs["TEXCOORD_0"] = np.column_stack((x+.4*z, -y))*.001
    actor.mesh(name, attrs, tri, actor.material(name))


def make(actor, data, tri, xyz):
    # The underfold overlaps the neckline of the F08 jersey. Do not
    # generate it against a different cut or an unfinished back seam.
    if np.linalg.norm(data["POSITION"][-1]-[0., 1.4648, -.119]) > .001:
        raise ValueError("The hood requires the closed F08 collar")
    s = np.arange(96)/6.
    t = np.r_[np.linspace(0., 8.55, 20), 8.86, 9.]
    points, tone = _hood(s, t)
    _send(actor, "Hood", [(points, tone, False)])

    trim = []
    steel = np.array([.31, .315, .34])
    lace = np.array([.64, .597, .52])
    phi = np.arange(8)*np.pi/4.
    for sign in (-1, 1):
        col = sign*4
        row = 10
        across = _unit(points[row, col+1]-points[row, col-1])
        front = _unit(np.cross(across, points[row+1, col]-points[row-1, col]))
        up = np.cross(front, across)
        center = points[row, col]+front*.6
        angle = np.arange(16)*np.pi/8.
        ring = np.outer(np.cos(angle), across)+np.outer(np.sin(angle), up)
        eyelet = center + (3.77+1.05*np.cos(phi))[:, None, None]*ring
        eyelet += (1.04*np.sin(phi))[:, None, None]*front
        trim.append((eyelet, steel*(.78+.22*np.sin(phi))[:, None, None], True))

        # Arc down from the eyelet and settle along the front of the
        # fleece. One end hangs slightly lower than the other.
        path = np.array([[30,1390,47],[33,1377,48],[34,1361,57.5],[35,1342,75.6],
                         [33,1324,92.9],[30,1302,108.6],[29,1281,113.8],[31,1265,113.4],
                         [34,1248,108.9]], dtype=float)
        path[:, 0] *= sign
        if sign < 0:
            path = path[:-1]
        path = np.vstack((center-2.*front, center+5.*front, path))
        dist = np.r_[0., np.linalg.norm(np.diff(path, axis=0), axis=1).cumsum()]
        length = dist[-1]
        u = np.r_[np.linspace(0, length-12., 28), length-11., length-10., length-1., length, length+.1]
        curve = CubicSpline(dist, path, bc_type="natural")
        axis = _unit(curve(u, 1))
        side = _unit(np.cross(axis, [1., 0., 0.]))
        out = np.cross(axis, side)
        direction = np.cos(phi)[:, None]*side[:, None] + np.sin(phi)[:, None]*out[:, None]
        radius = np.full(len(u), 2.15)
        radius[-5:] = [2.26, 2.34, 2.34, 2.03, .18]
        cord = curve(u)[:, None] + radius[:, None, None]*direction
        color = np.tile(lace, (len(u), 1))
        color[-5:] = steel
        trim.append((cord, color[:, None], False))
    _send(actor, "Cord", trim)
