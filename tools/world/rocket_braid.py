"""Loose shoulder plait and sunlit wisps for Alsu's F07 head.

The guide follows the nape, the right clavicle and the two jacket/shirt
silhouettes. Measurements are millimetres in the Rocketbox world bind.
"""
import numpy as np
from scipy.interpolate import CubicSpline
from scipy.ndimage import map_coordinates


def _unit(a):
    return a / np.linalg.norm(a, axis=-1, keepdims=True)


def _path(points):
    d = np.linalg.norm(np.diff(points, axis=0), axis=1)
    t = np.r_[0., np.cumsum(d)] / np.sum(d)
    return CubicSpline(t, points, bc_type='natural')


class _Hair:
    def __init__(self):
        self.v, self.f, self.c = [], [], []

    def grid(self, points, colors, closed=False):
        rows, n, _ = points.shape
        idx = np.arange(rows*n).reshape(rows, n) + len(self.v)
        self.v.extend(points.reshape(-1, 3))
        self.c.extend(colors.reshape(-1, 3))
        a = idx[:-1]
        b = np.roll(a, -1, axis=1)
        if not closed:
            a, b = a[:, :-1], b[:, :-1]
        self.f.extend(np.stack([a, b, a+n, b, b+n, a+n], axis=-1).reshape(-1, 3))

    def wisp(self, points, width, tint, axis):
        u = np.linspace(0, 1, len(points))
        r = width*(.55+.45*np.sin(np.pi*u))*(1-.98*u**3)
        delta = np.asarray(axis)*r[:, None]
        shade = .64 + .36*np.sin(2.9*u)
        self.grid(np.stack([points+delta, points-delta], 1),
                  shade[:, None, None]*np.array([.78, 1.12])[None, :, None]*tint)

    def mesh(self, name, offset):
        return (name, (np.array(self.v)*.001 + offset).astype('f'),
                np.array(self.f, dtype='i'), np.array(self.c, dtype='f'))


def _plait(collar):
    hair = _Hair()
    guide = _path([[0, 1671, -140], [-3, 1658, -152], [-15, 1612, -158],
                   [-40, 1559, -137], [-66, 1517, -95], [-84, 1489, -60],
                   [-94, 1464, -15], [-94, 1419, 24], [-87, 1363, 67],
                   [-81, 1302, 107], [-83, 1253, 116]])
    # Orient the flat side out over the back of the head, upwards at the
    # shoulder and forward on the chest. The three locks alternately pass
    # over and under each other on a figure-eight cross section.
    t = np.linspace(0, 1, 75)
    p = guide(t)
    if collar:
        # Allow for the rolled wool on the clavicle. Below the collar the
        # ends settle back onto the same line over the chest.
        ease = np.exp(-((p[:, 1]-1_408.)/66.)**2)
        p += ease[:, None]*[-10., 4., 34.]
    tangent = _unit(np.gradient(p, axis=0))
    out = CubicSpline([0., .18, .34, .44, .54, .67, .86, 1.],
                      [[0, 0, -1], [-.46, 0, -.87], [-.92, .17, -.28],
                       [-.90, .60, .1], [-.48, .9, .45], [-.15, .55, .81],
                       [0, .2, 1], [.12, 0, 1]])(t)
    width = _unit(np.cross(out, tangent))
    front = _unit(np.cross(tangent, width))
    # Gather the three locks into the same tie without shrinking the
    # shoulder portion. Roll the last few centimetres of the braid slightly.
    spread = np.interp(t, [0, .05, .26, .62, .83, .96, 1], [.14, .92, 1., 1., .91, .71, .12])
    mass = np.interp(t, [0, .055, .38, .68, .9, 1], [.78, 1., 1.13, 1., .91, .53])
    # Dye follows the existing chestnut crown, with a gentler sunlit fade
    # towards the tie. Keep shadow inside the crossing of the three locks.
    dye = np.column_stack([.033+.055*t, .014+.029*t, .008+.016*t])
    rng = np.random.default_rng(872)
    for k in range(3):
        q = (t*3.46+k/3.+.17)*2*np.pi + .23*np.sin(10*t)
        a = (14.4 + 1.4*np.sin(16*t+k))*np.sin(q)*spread
        b = 7.9*np.sin(2*q)*spread
        centre = p + a[:, None]*width + b[:, None]*front
        # Finer spacing on the visible outer half. Carry the grooves along
        # each twist rather than painting bands across a smooth tube.
        angle = np.r_[np.linspace(0, np.pi, 12), [3.71, 4.42, 5.1, 5.74]]
        theta = angle + (.32*np.sin(q)+.15*np.cos(31*t+k))[:, None]
        radial = np.cos(theta)[..., None]*width[:, None] + np.sin(theta)[..., None]*front[:, None]
        ridge = rng.uniform(-.72, .68, len(angle)) + .3*np.sin(3*theta+q[:, None]*2)
        radius = mass[:, None]*(1. + .068*np.sin(23*t[:, None]+2*k)) + ridge*.086
        cross = 11.6*np.cos(theta)[..., None]*width[:, None] + 9.2*np.sin(theta)[..., None]*front[:, None]
        points = centre[:, None] + cross*radius[..., None]
        shade = (.79+.22*np.sin(theta)+.15*np.cos(2*q[:, None]+theta))
        shade *= np.clip(.94+.59*ridge+.36*np.cos(11*angle), .27, 1.88)
        shade *= [1., .78, 1.18][k] * (.87 + .21*np.sin(2*q[:, None]))
        hair.grid(points, dye[:, None]*shade[..., None], closed=True)

        # Fine locks always follow the local surface tangent, so they read
        # as hair both across the shoulder and from a three-quarter view.
        for j in range(47):
            first = rng.integers(1, 64)
            sl = slice(first, first+10)
            col = rng.integers(0, 12)
            u = np.linspace(0, np.pi, 10)
            arc = np.sin(u)**.65
            normal = radial[sl, col]
            along = _unit(np.gradient(points[sl, col], axis=0))
            across = _unit(np.cross(normal, along))
            pos = points[sl, col]+(arc[:, None]*rng.uniform(1.38, 2.73)-1.12)*normal
            pos += across*(arc*np.sin(u*1.6+j))[:, None]*rng.uniform(.24, 1.53)
            light = rng.uniform(1.66, 3.62) if j%3 else rng.uniform(.26, .53)
            hair.wisp(pos, rng.uniform(.32, .76), dye[first]*light, across)

    # The velvet elastic covers the bases of the free ends.
    phi = np.arange(14)*2*np.pi/14
    ring = np.cos(phi)[:, None]*width[-1] + np.sin(phi)[:, None]*front[-1]
    ends = np.array([[-8, 8, .53], [-6, 11.6, 1], [-2, 11.3, .71],
                     [2, 11.5, 1], [6, 10.1, .83], [7, 7, .53]])
    tie = p[-1] + ends[:, 0, None, None]*tangent[-1]+ends[:, 1, None, None]*ring
    hair.grid(tie, np.ones_like(tie)*[.026, .019, .015]*ends[:, 2, None, None], closed=True)
    for j in range(24):
        u = np.linspace(0., 1., 6)[:, None]
        bend = np.sin(2.7*u)*rng.uniform(-7., 8.)
        direction = rng.uniform(-5., 5.) + rng.uniform(-14., 7.)*u + bend
        pos = p[-1] + u*rng.uniform(40., 72.)*tangent[-1] + direction*width[-1]
        pos += (rng.uniform(-5., 5.) - 6*u**2)*front[-1]
        hair.wisp(pos, rng.uniform(1.1, 2.4), dye[-1]*rng.uniform(.48, 1.48), width[-1])
    return hair


# Cylindrical sections measured on the F07 scalp in bind space. Heights
# run from 1710 to 1560 mm. The columns begin .25 radians from the
# forehead and end behind the ear, spaced at 1/8 radian.
_SCALP = np.array([
    [50,48,45,43,42,42,42,42,41,41,42,43,42,42,42,43,44,45,45],
    [69,66,63,60,59,57,56,56,56,56,57,57,58,59,60,60,60,62,64],
    [80,79,77,73,71,68,66,64,64,63,64,65,66,67,67,68,71,74,74],
    [87,86,83,80,75,73,72,70,69,69,69,70,71,72,74,75,77,79,80],
    [93,92,87,83,79,75,74,72,72,73,73,73,74,75,76,79,81,83,86],
    [98,95,91,85,81,78,76,75,75,76,76,76,77,78,79,81,84,86,90],
    [101,98,94,86,82,78,77,76,76,77,77,78,79,80,81,83,86,89,92],
    [103,101,97,90,84,79,78,77,77,78,78,79,81,82,83,85,88,91,94],
    [101,101,98,92,87,82,79,77,77,77,78,78,79,81,84,86,89,92,95],
    [95,97,97,93,86,83,79,77,75,76,76,76,77,79,82,85,89,93,95],
    [90,95,93,91,86,83,79,76,75,74,75,77,83,77,80,84,88,92,96],
    [94,96,95,92,87,84,78,74,73,73,73,76,81,74,77,81,86,90,94],
    [97,99,98,94,88,83,77,73,72,73,69,75,82,72,75,78,83,87,92],
    [98,98,97,94,87,82,75,71,70,72,75,76,67,70,72,75,80,84,89],
    [99,99,96,92,86,80,73,69,67,72,74,63,64,66,68,71,75,79,85],
    [97,96,94,89,83,77,71,66,63,60,58,58,60,61,63,65,69,73,78],
], dtype=float)


def _fringe():
    hair = _Hair()
    rng = np.random.default_rng(708)
    for side in (-1, 1):
        for swept in (False, True):
            # Both ends of every sweep return beneath the hairline, and
            # the lower cheek lock turns back into the temple by the ear.
            v = np.linspace(0., 1., 17)[:, None]
            inner = np.sin(np.pi*v)
            if swept:
                a = .30+1.86*v
                y = 1704-70*v-10*np.sin(v*np.pi)
            else:
                a = .36+.974*v**.86 + .063*np.sin(v*6.7)
                y = 1705-123*v+3*np.sin(4*v)
            envelope = inner**.72
            length = .35+5.4*envelope
            def sweep(k, lift):
                bend = k*length
                h = y + bend * (1 if swept else .34)
                h += side*1.3*np.sin(4*v)+1.4*inner*np.sin(6*v+2*k)
                angle = a + bend * (.004 if swept else .015)
                angle += .024*inner*np.cos(9*v+k+side)
                radius = map_coordinates(_SCALP, [(1710-h)/10, (angle-.25)*8], mode='nearest')
                radius += lift + 1.84*envelope - 4.6*(2*v-1)**8 - 1.7*v**4
                x = side*radius*np.sin(angle)
                z = radius*np.cos(angle)-45
                return np.stack((x,h,z), axis=-1)

            # A continuous underlayer prevents the daylight between fine
            # strands that made the previous bangs look disconnected.
            k = np.linspace(-1., 1., 9)
            base = sweep(k, .56-1.6*k**2)
            tone = np.array([.046,.021,.011]) if swept else np.array([.114,.059,.028])
            light = (.52+.58*envelope)*rng.uniform(.54, 1.55, len(k))
            if (side > 0) != swept:
                base = base[:, ::-1]
            hair.grid(base, light[..., None]*tone)
            if not swept:
                # The dark roots flow into the brushed-back temple hair.
                inward = np.linspace(0., 1., 8)
                bed = sweep(1.+inward*3., .18-2.8*inward**2)
                tint = (.55+.48*envelope)*rng.uniform(.56, 1.37, len(inward))
                hair.grid(bed[:, ::side], tint[..., None]*[.045,.019,.009])
            for i in range(15):
                f = rng.uniform(-1.25, 1.5)
                radius = rng.uniform(.1, .95) + envelope*rng.uniform(.3, 1.1)
                curve = sweep(f, radius)[:, 0]
                across = [0., 1., .19] if swept else _unit(np.column_stack(
                    [side*np.cos(a), .27*np.ones_like(a), -np.sin(a)]))
                value = rng.uniform(1.08, 2.21) if i%4 else rng.uniform(.29, .68)
                hair.wisp(curve, rng.uniform(.26, .78), tone*value, across)
            if not swept:
                for j in range(4):
                    curve = sweep(-1.21-j*.096, 1.+envelope*.34)[:, 0]
                    u = v[:, 0]
                    curve[:, 1] -= (17+7*j+4*side)*u**3
                    curve[:, 2] += (17+3*j)*u**3+1.4*np.sin(j+12*u)*u
                    curve[:, 0] -= side*(11*u**3+1.8*np.cos(8*u+j)*u)
                    hair.wisp(curve, .39+j*.048, tone*(1.64+.26*j), across)
    return hair


def pieces(xyz, collar=False):
    """The main plait spans neck and torso. Temple strands follow the head."""
    offset = np.array([0., float(xyz[:, 1].max()) - 1.722, 0.])
    return [_plait(collar).mesh("Braid", offset), _fringe().mesh("Wisps", offset)]
