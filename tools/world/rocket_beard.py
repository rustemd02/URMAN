"""Mansur's white beard, combed along the jaw of Rocketbox Male_Adult_03.

The profiles are measured in mm around a vertical axis behind the lips.
The front of the whiskers and the tuft beneath the lower lip are separate
so that the visemes can move inside the opening.
"""
import numpy as np


# Radial samples at 1/8 radian steps from the philtrum to the sideburn.
# The shallow hollow before the corner of the mouth is deliberately bare.
_ANGLES = np.arange(13) / 8.
_TOP = [1600, 1598, 1593, 1611, 1617, 1621, 1625, 1628, 1633, 1643, 1656, 1663, 1650]
_HEM = [1542, 1543, 1545, 1548, 1553, 1558, 1563, 1569, 1575, 1583, 1590, 1597, 1615]
_DEPTH = np.array([
    [95, 94, 90, 90, 88, 84, 81, 77, 76, 77, 76, 76, 75],
    [98, 97, 94, 92, 91, 87, 84, 80, 79, 80, 79, 79, 76],
    [103, 101, 96, 93, 92, 88, 85, 82, 81, 81, 80, 80, 75],
    [109, 106, 101, 96, 92, 89, 84, 82, 80, 79, 79, 79, 74],
    [112, 109, 103, 96, 91, 86, 82, 79, 77, 77, 76, 76, 71],
    [111, 108, 101, 94, 88, 83, 79, 76, 74, 73, 72, 72, 69],
    [106, 103, 97, 90, 83, 78, 74, 71, 69, 69, 68, 68, 66],
    [95, 93, 86, 80, 74, 69, 65, 63, 62, 63, 63, 63, 63],
    [72, 70, 65, 62, 59, 56, 55, 54, 53, 56, 59, 60, 62],
    [41, 40, 39, 38, 38, 38, 39, 41, 45, 50, 54, 56, 61],
])
_LEVELS = np.array([0., .064, .16, .33, .54, .71, .84, .93, .975, 1.])


def _jaw(angle, t, lift=0.):
    # The long strands turn under the jaw. Their tips reach back towards
    # the neck, leaving a soft, rounded transition in profile.
    u = np.abs(angle)
    y = (1-t)*np.interp(u, _ANGLES, _TOP) + t*np.interp(u, _ANGLES, _HEM)
    i = np.clip(np.searchsorted(_LEVELS, t)-1, 0, len(_LEVELS)-2)
    s = (t-_LEVELS[i])/(_LEVELS[i+1]-_LEVELS[i])
    j = np.clip((8*u).astype(int), 0, len(_ANGLES)-2)
    a = np.minimum(1., 8*u-j)
    r = ((1-s)*(1-a)*_DEPTH[i,j] + (1-s)*a*_DEPTH[i,j+1]
         + s*(1-a)*_DEPTH[i+1,j] + s*a*_DEPTH[i+1,j+1])
    phase = angle*63 + 1.6*np.sin(7*angle+3*t) + 2.4*t
    r += lift + (.53*np.sin(phase)+.31*np.sin(32*angle-t*4))*np.sin(t*np.pi)
    y += 1.6*np.cos(phase)*np.cos(np.pi*t)**4
    return np.stack((r*np.sin(angle), y, 31+r*np.cos(angle)), -1)


def _lip(side, u, v, lift=0.):
    # u runs from the parting to the cheek. The upper and lower boundaries
    # follow the nostrils and upper lip instead of a straight horizontal band.
    x = .12 + 34*u + v*(.76+4*u)
    y = np.interp(u, [0, .24, .45, .68, 1], [1635, 1636, 1632, 1627, 1617])
    y -= v*(13.6 + 8.3*np.sin(u*np.pi) + 7*u)
    z = np.interp(x, [0, 8, 15, 23, 29, 34, 41], [132, 130, 126, 122, 119, 116, 113])
    z += 1.2 + 6.4*np.sin(v*2.35) + .43*np.sin(54*u+3*v) + lift
    return np.stack((side*x, y, z), -1)


class _Groom:
    def __init__(self):
        self.grids = []
        self.rng = np.random.default_rng(4307)

    def panel(self, p, grey, reverse=False):
        rows, cols, _ = p.shape
        idx = np.arange(rows*cols).reshape(rows, cols)[:-1, :-1].ravel()
        tri = (idx[:, None] + [0, 1, cols, cols, 1, cols+1]).reshape(-1, 3)
        if reverse:
            tri = tri[:, ::-1]
        self.grids.append((p.reshape(-1, 3), tri, grey.reshape(-1)))

    def locks(self, path, width, grey, across):
        # Front-facing, tapered cards. The random cant gives a few flyaway
        # wisps a silhouette at grazing view angles as well.
        step = np.linspace(0., 1., path.shape[1])[None, :]
        thickness = width*(.55+.45*np.sin(step*np.pi))*(1-.98*step**2)
        delta = across*thickness[:, :, None]
        shade = grey*(.63+.37*np.sin(step*2.37))
        strips = np.stack((path-delta, path+delta), 2)
        idx = np.arange(strips[..., 0].size).reshape(strips.shape[:-1])[:, :-1, 0]
        tri = (idx.ravel()[:, None] + [0, 2, 1, 1, 2, 3]).reshape(-1, 3)
        tones = (shade[..., None]*[.91, 1.03]).reshape(-1)
        self.grids.append((strips.reshape(-1, 3), tri, tones))

    def result(self, name, offset):
        vertices, indices, light = zip(*self.grids)
        n = np.cumsum([0]+[len(v) for v in vertices[:-1]])
        p = np.vstack(vertices) * .001 + offset
        faces = np.vstack([tri+start for tri, start in zip(indices, n)])
        color = np.clip(np.concatenate(light), .047, .94)[:, None]*[1., .974, .899]
        return name, p.astype('f'), faces.astype('i'), color.astype('f')


def _beard():
    groom = _Groom()
    rng = groom.rng
    angle, t = np.meshgrid(np.linspace(-1.5, 1.5, 109), _LEVELS)
    shade = np.interp(t, _LEVELS, [.21, .29, .385, .46, .51, .47, .39, .31, .226, .12])
    shade *= 1+.17*np.sin(angle*73+3*t)+.112*np.sin(angle*119-3*t)
    shade *= 1-.39*np.exp(-(angle/.23)**2 - (t/.33)**2)
    groom.panel(_jaw(angle, t), shade, reverse=True)

    for count, steps, width, tone, layer in [(156, 5, 1.56, .64, 'cover'),
                                              (151, 4, .58, .81, 'tip'),
                                              (122, 3, .68, .56, 'root')]:
        u = np.linspace(0., 1., steps)[None, :]
        start = rng.uniform(-1.446, 1.446, (count, 1))
        if layer == 'root':
            f = rng.uniform(-.11, .04, (count, 1))
            end = f+rng.uniform(.076, .21, (count, 1))
        elif layer == 'tip':
            f = rng.uniform(.26, .695, (count, 1))
            end = np.minimum(.938, f+rng.uniform(.17, .45, (count, 1)))
        else:
            f = rng.uniform(.012, .36, (count, 1))
            end = np.minimum(.848, f+rng.uniform(.24, .67, (count, 1)))
        s = f+(end-f)*u
        bend = np.sin(u*np.pi)
        a = start - .11*np.sin(start*1.9)*s + .019*np.sin(23*start+2*s)
        a += rng.normal(0, .017, (count, 1))*bend
        lift = rng.uniform(1.0, 3.1, (count, 1))*bend + .85*u - 1.13*(1-u)
        if layer == 'root':
            lift = 2.8*bend + .43
        path = _jaw(a, s, lift)
        drop = rng.uniform(1., 7.6, (count, 1))*u**2 if layer != 'root' else 0.
        path[..., 1] -= drop
        side = a+rng.normal(0, .23, (count, 1))
        across = np.stack((np.cos(side), .1*np.sin(side), -np.sin(side)), -1)
        values = rng.normal(tone, .14, (count, 1))
        groom.locks(path, width*rng.uniform(.58, 1.26, (count, 1)), values, across)
    return groom


def _moustache():
    groom = _Groom()
    rng = groom.rng
    for side in (-1, 1):
        u, v = np.meshgrid(np.linspace(0, 1, 19), np.linspace(0, 1, 7))
        relief = -2.4*np.abs(2*v-1)**6 - 1.8*np.abs(2*u-1)**6
        shade = (.21+.28*np.sin(v*np.pi))*(1+.18*np.sin(u*48+v*3))
        groom.panel(_lip(side, u, v, relief), shade, reverse=side > 0)

        n = 57
        s = np.linspace(0., 1., 5)[None, :]
        start = rng.uniform(-.012, .89, (n, 1))
        u = start + rng.uniform(.04, .224, (n, 1))*np.sin(s*1.78)
        v = rng.uniform(-.07, .27, (n, 1)) + s*rng.uniform(.54, .99, (n, 1))
        lift = rng.uniform(1., 2.66, (n, 1))*np.sin(s*2.77)-1.21*(1-s)**3
        path = _lip(side, u, v, lift)
        across = np.stack((np.ones_like(v), .39*side*np.ones_like(v), -.34*side*u), -1)
        groom.locks(path, rng.uniform(.28, .96, (n, 1)), rng.normal(.67, .18, (n, 1)), across)
    return groom


def pieces(xyz):
    """Fit the unmorphed, world-space head surface of the family elder."""
    nose = xyz[np.argmax(xyz[:, 2])]
    offset = nose - [0., 1.6459, .1484]
    return [_beard().result("Beard", offset), _moustache().result("Moustache", offset)]
