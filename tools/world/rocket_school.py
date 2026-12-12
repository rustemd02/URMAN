"""School bags and turned-up wool caps for the two Rocketbox child fits.

The patterns use millimetres, measured in the standing bind pose (+Z forward).
The handle, both shoulder loops and the pocket travel with the upper torso.
"""
import numpy as np


# Canvas, piping and wool in linear RGB. Avoid printed logos on school clothes.
_COLORS = {
    'Kid1': ((.038, .103, .142), (.53, .265, .070), (.090, .192, .173)),
    'Kid2': ((.193, .051, .069), (.55, .318, .184), (.480, .223, .133)),
    'Kid3': ((.074, .114, .072), (.325, .359, .268), (.039, .077, .143)),
}


def _unit(a):
    return a / np.linalg.norm(a, axis=1, keepdims=True).clip(min=1e-8)


class _Panels:
    def __init__(self):
        self.xyz, self.colors, self.faces = [], [], []

    def tube(self, grid, dye, cap_bottom=True):
        rows, n, _ = grid.shape
        start = len(self.xyz)
        color = np.broadcast_to(dye, grid.shape)
        self.xyz.extend(grid.reshape(-1, 3))
        self.colors.extend(color.reshape(-1, 3))
        for i in range(rows - 1):
            for j in range(n):
                a = start + i*n + j
                b = start + i*n + (j+1) % n
                self.faces.extend(((a, b, a+n), (a+n, b, b+n)))
        for k in ([0, rows-1] if cap_bottom else [rows-1]):
            center = len(self.xyz)
            self.xyz.append(grid[k].mean(axis=0))
            self.colors.append(color[k].mean(axis=0))
            for j in range(n):
                a = start + k*n + j
                b = start + k*n + (j+1) % n
                self.faces.append((a, b, center) if k else (b, a, center))

    def finish(self, name, bone, offset):
        return (name, bone, ((np.array(self.xyz) + offset) * .001).astype('f'),
                np.asarray(self.faces, dtype=np.int32), np.asarray(self.colors, dtype='f'))


def _beanie(role, wool):
    hat = _Panels()
    girl = role == 'Kid2'
    n = 32
    a = np.arange(n) * (2*np.pi/n)
    front, side = np.cos(a), np.sin(a)
    # Keep the eyebrows clear. Lift the nape over the ponytail on the girl.
    bottom = 1321 + 39*np.maximum(front, 0)**2 + 3*side
    if girl:
        bottom += 38*np.maximum(-front, 0)**4
    else:
        bottom -= 8*np.maximum(-front, 0)
    length = {'Kid1': 21, 'Kid2': 13, 'Kid3': 5}[role]
    zy = -41 if girl else 15
    # Cuff rolls out, then in again. Upper rows gather towards a soft crown.
    rows = [
        (-5, 75, 88, .43), (-6, 82, 96, .72), (-2, 87, 100, 1),
        (4, 88, 101, 1.13), (31, 88, 101, 1), (35, 86, 100, 1.15),
        (36, 82, 97, .67), (39, 82, 97, .78), (52, 83, 96, .98),
    ]
    rings = [(bottom+h, x, z, shade, 0.) for h, x, z, shade in rows]
    rings.extend([
        (1418+front*6, 72, 81, 1.05, .18),
        (1436+length*.4, 55, 60, 1., .48),
        (1446+length*.9, 29, 34, .94, .82),
        (1449+length, 10, 12, .73, 1.),
    ])
    points, colors = [], []
    for i, (height, x, z, value, gather) in enumerate(rings):
        rib = (-1.)**np.arange(n)
        tuck = gather * np.sin(6*a + gather) + .36*np.sin(3*a)
        r = 1 + .007*rib + .035*tuck
        points.append(np.column_stack((x*r*side + 4*gather, height + 2*tuck,
                                       zy + z*r*front - (10 + length)*gather)))
        light = value * (1 + (.15 if i < 7 else .064)*rib + .092*tuck)
        colors.append(wool * light[:, None])
    hat.tube(np.array(points), np.array(colors), cap_bottom=False)
    return hat


def _shell(bag, rows, center, canvas, count):
    # Flatten the central faces of a soft, rounded rectangular bag.
    a = np.arange(count) * (2*np.pi/count)
    def rounded(v):
        return np.sign(v) * np.abs(v)**.58
    x, z = rounded(np.sin(a)), rounded(np.cos(a))
    rings, colors = [], []
    for h, w, depth, shade in rows:
        rings.append(np.column_stack((x*w, h - 4*x*x, center(h) + depth*z)))
        colors.append(canvas * shade * (1 - .13*x*x + .04*np.sin(5*a+h*.012))[:, None])
    bag.tube(np.array(rings), np.array(colors))


def _strap(bag, path, outward, widths, cloth, depth=4):
    path = np.asarray(path, dtype=float)
    tangent = _unit(np.gradient(path, axis=0))
    across = _unit(np.cross(tangent, outward))
    normal = np.cross(across, tangent)
    ribbon = across * np.broadcast_to(widths, (len(path),))[:, None]
    section = [(.0, 1), (.89, .78), (1, -.28), (.8, -1), (-.8, -1), (-1, -.28), (-.89, .78)]
    rings = np.stack([path + x*ribbon + y*normal*depth for x, y in section], axis=1)
    bag.tube(rings, np.asarray(cloth) * np.array([1.13, 1, .6, .54, .54, .6, 1])[:, None])


def _pack(girl, canvas, trim):
    bag = _Panels()
    def center(y):
        return (-144 - .13*(y-860)) if girl else -143

    _shell(bag, [(840, 88, 35, .58), (845, 108, 48, .68), (861, 122, 59, .76),
                 (894, 122, 62, .83), (898, 121, 61, 1), (980, 121, 64, .92),
                 (1088, 118, 62, 1), (1125, 112, 59, 1.02), (1150, 99, 50, 1.06),
                 (1168, 72, 36, 1.04), (1175, 41, 22, .9)], center, canvas, 16)
    _shell(bag, [(876, 73, 11, .65), (884, 88, 22, .72), (899, 94, 29, .9),
                 (990, 92, 26, 1), (997, 90, 24, .45), (1003, 92, 26, 1),
                 (1014, 87, 22, 1.1), (1021, 60, 12, 1)],
           lambda y: center(y)-57, canvas*1.14, 12)
    # A short length of reflective tape and a pull on the pocket zip.
    _strap(bag, [(x, 926, center(926)-86+4*(x/66)**2) for x in (-66,-40,0,40,66)],
           [0,0,-1], 5, trim, 2)
    _strap(bag, [(54, 1001, center(1001)-79), (52, 993, center(993)-86),
                 (47, 964, center(964)-90)], [0,0,-1], [3,5,4], trim, 2)
    _strap(bag, [(x, 1160+34*np.sqrt(1-(x/40)**2), center(1160)) for x in (-40,-35,-22,0,22,35,40)],
           [0,0,-1], 9, canvas*.72)
    # Follow shoulder and rib cage cross-sections, then turn beneath the arm.
    if girl:
        path = [(77,1132,-144),(83,1162,-116),(85,1187,-102),(86,1199,-83),
                (86,1203,-60),(86,1199,-38),(85,1186,-15),(83,1160,5),
                (81,1120,32),(80,1076,53),(79,1036,54),(82,999,44),
                (92,969,29),(104,946,3),(108,922,-31),(106,900,-71),(92,881,-114)]
    else:
        path = [(80,1132,-110),(88,1167,-68),(92,1189,-47),(94,1198,-26),
                (94,1200,-6),(94,1192,15),(91,1171,37),(88,1142,57),
                (87,1099,77),(86,1055,87),(88,1020,93),(94,992,89),
                (108,966,76),(128,944,54),(142,930,24),(145,914,-10),
                (135,898,-44),(116,882,-79),(94,878,-100)]
    for sign in (-1,1):
        normals = np.array([[0,0,-1]]*2 + [[0,1,-1],[0,1,-.4],[0,1,.2],[0,1,.8],
                           [.4,.5,1]] + [[.58,0,1]]*5 + [[1,0,.7],[1,0,.4],[1,0,0],
                           [1,0,-.4],[1,0,-.8],[.8,0,-1],[0,0,-1]])[:len(path)]
        side = np.array([sign,1,1])
        _strap(bag, np.asarray(path)*side, normals*side, [19]*11+[14]+[10]*(len(path)-12), canvas)
    return bag


def pieces(role, xyz):
    """Return torso- and head-bound parts with no material or engine dependencies."""
    canvas, trim, wool = (np.array(rgb) for rgb in _COLORS[role])
    girl = role == 'Kid2'
    offset = np.array([0., np.max(xyz[:,1])*1000 - (1431 if girl else 1434), 0.])
    return [_pack(girl, canvas, trim).finish('Satchel', 'Bip01 Spine2', offset),
            _beanie(role, wool).finish('Knit', 'Bip01 Head', offset)]
