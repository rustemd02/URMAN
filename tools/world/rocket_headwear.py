"""Head-bound cloth for the village elders and imam.

Dimensions in the patterns are millimetres. Work from the top of the hair
and bridge the occiput and forehead instead of assuming a neck pivot.
Coordinates returned to the skin builder are metres, Y up, face towards +Z.
"""
from math import cos, exp, pi, sin, sqrt

import numpy as np


class _Fabric:
    def __init__(self, origin):
        self.origin = origin
        self.points = []
        self.colors = []
        self.triangles = []

    def panel(self, rows, closed=True, reverse=False):
        first = len(self.points)
        for i, row in enumerate(rows):
            n = len(row)
            for p, rgb in row:
                self.points.append(p)
                self.colors.append(rgb)
            if not i:
                continue
            for j in range(n if closed else n - 1):
                a = first + (i - 1) * n + j
                b = first + (i - 1) * n + (j + 1) % n
                if reverse:
                    self.triangles.extend(((a, a+n, b), (a+n, b+n, b)))
                else:
                    self.triangles.extend(((a, b, a+n), (a+n, b, b+n)))

    def close(self, count, point, rgb):
        end = len(self.points)
        self.points.append(point)
        self.colors.append(rgb)
        for i in range(count):
            self.triangles.append((end-count+i, end-count+(i+1) % count, end))

    def result(self, name):
        return (name, (np.asarray(self.points) * .001 + self.origin).astype('f'),
                np.asarray(self.triangles, dtype=np.int32), np.asarray(self.colors, dtype='f'))


def _velvet(origin, fit=None):
    # Tapered side, inset piping, then the flat turned-in top seam.
    cloth = _Fabric(origin)
    imam = fit is not None
    base = np.array([.009, .042, .027] if imam else [.024, .053, .048])
    binding = np.array([.129, .105, .055])
    gold = np.array([.349, .222, .086])
    steps = 64
    angles = np.arange(steps) * (2*pi/steps)
    rx, rz = fit if imam else (94, 108)

    def cut(t, y, r, dye):
        s, c = sin(t), cos(t)
        roll = (.46*sin(8*t) + .36*cos(11*t)) * r
        tilt = (2.6*c - .72*s if imam else 7.*c - 3.8*s) * r
        seam = max(0., cos(4*t+.35))**12 * r
        light = (1.-.16*seam) * (.97 + .046*cos(12*t)*r)
        return ((s*(rx*r+roll), y+tilt, c*(rz*r+roll)), dye*light)

    if imam:
        # A low velvet tubeteika. Leave just a finger's breadth above
        # the upper fold and seat the top panel inside its bound edge.
        pattern = [(-55, .82, base*.5), (-51, .976, base*.6), (-16, .955, base*.72),
                   (-8, .942, base), (1, .932, base), (2, .924, base*.75),
                   (3.4, .934, base*1.3), (4.8, .926, base), (5.4, .898, base*.79),
                   (5.8, .865, base*1.05), (6.4, .6, base), (7, .35, base)]
        peak = 7.3
    else:
        pattern = [(-53, .83, base*.43), (-55, .968, base*.55), (-54, 1.004, base*.88),
                   (-52, 1.009, base*1.1), (-50, 1., base), (-47, .998, binding),
                   (-46, 1.002, gold), (-45, .997, binding), (-43, .993, base),
                   (-24, .975, base*1.08), (-8, .955, base), (-6, .955, binding),
                   (-5, .96, gold*.92), (-4, .958, binding), (-2, .951, base*.8),
                   (0, .957, base*1.27), (2, .944, base), (3, .914, base*.68),
                   (4, .876, base*1.16), (7, .69, base), (9, .4, base)]
        peak = 10
    cloth.panel([[cut(t, y, r, dye) for t in angles] for y, r, dye in pattern])
    cloth.close(steps, (0, peak, 0), base)
    return cloth.result("Crown" if imam else "Tubeteika")


def _turban(origin, fit):
    """Four pressed turns of cotton with one end tucked at the temple."""
    rx, rz = fit
    linen = np.array([.845, .825, .767])
    cloth = _Fabric(origin)
    angles = np.arange(72) * (2*pi/72)

    def cut(t, fraction, depth, light):
        # The lower edge follows the forehead. Take up a little more
        # slack towards the crown so the stack lies flat at the temples.
        s, c = sin(t), cos(t)
        tilt = 3.5*c - .8*s
        bias = (2.6*s + .65*sin(2*t+.45))*sin(pi*fraction)
        level = -63 + 53*fraction + tilt + bias
        dr = 3.2 - 3.6*fraction + .85*sin(pi*fraction)
        dr += depth + .23*sin(5*t+1.3*fraction) + .13*cos(9*t-2*fraction)
        return ((s*(rx+dr), level, c*(rz+dr)), linen*light)

    profile = [(0., -15., .47), (0., -2., .77)]
    for turn in range(4):
        for f, dr, value in [(.012, -.6, .76), (.108, .71, .99),
                             (.44, 1.02, 1.), (.79, .84, .956),
                             (.94, .36, .86), (.993, -.88, .635)]:
            profile.append(((turn+f)*.25, dr, value))
    profile.extend([(1., -4., .79), (.986, -13., .44)])
    cloth.panel([[cut(t, f, dr, light) for t in angles] for f, dr, light in profile])

    # The tucked end crosses only the right temple. Sink its two short
    # edges into the wrap rather than leaving a projecting loose tab.
    def tuck(u, v, dr, shade):
        t = -1.46 + 1.58*u - .086*v
        f = .911 - .809*u + .14*v
        tension = min(1., u*7, (1-u)*7)
        ease = 2.9*tension - 1.4
        return cut(t, f, dr+ease, shade)

    edge = [(-.5, -2.2, .6), (-.48, .24, .84), (-.35, .69, .99),
            (.21, .71, .99), (.44, .53, .97), (.5, .15, .81), (.49, -2., .54)]
    cloth.panel([[tuck(u, v, dr, value) for u in np.linspace(0, 1, 41)]
                 for v, dr, value in edge], closed=False)
    return cloth.result("Turban")


def _wrapped_cap(xyz, top):
    # The hair mass differs between portraits. Fit a shared ellipse to the
    # forehead and occiput above the lower rim, excluding the nose and ears.
    scalp = xyz[xyz[:, 1] > top-.065]
    mid = .5*(scalp[:, 2].min()+scalp[:, 2].max())
    z = np.clip(mid, .010, .022)
    radii = np.array([90., 109.])
    xy = scalp[:, [0, 2]] - [0., z]
    support = np.linalg.norm(xy*1000/radii, axis=1).max()
    fit = radii * np.clip(support, .98, 1.085)
    origin = np.array([0., top, z])
    return [_velvet(origin, fit), _turban(origin, fit)]


def _kerchief(origin):
    # The bun under the cloth sits lower than the crown and above the collar.
    # Width, front and rear reach are independent to keep the cheeks clear.
    # The opening narrows into a loose knot under the jaw.
    cloth = _Fabric(origin)
    dye = np.array([.285, .078, .060])
    hem = np.array([.55, .33, .177])
    cream = np.array([.77, .561, .296])
    # level down from the crown, width radius, front, back, opening
    rows = [(-9, 19, 27, 24, 0), (-6, 40, 56, 49, 0), (3, 56, 75, 65, 0),
            (17, 72, 91, 82, 0), (33, 82, 101, 95, 0), (51, 88, 106, 105, 0),
            (54, 89, 107, 108, .16), (58, 90, 109, 111, .36),
            (67, 93, 110, 117, .61), (82, 95, 114, 125, .79),
            (99, 97, 118, 134, .85), (119, 98, 119, 146, .87),
            (140, 99, 120, 157, .844), (165, 100, 122, 161, .81),
            (187, 105, 125, 163, .755), (205, 107, 127, 162, .664),
            (220, 111, 130, 157, .534), (233, 116, 131, 151, .36),
            (243, 120, 133, 142, .16), (251, 124, 132, 135, .03),
            (260, 121, 127, 128, 0), (272, 109, 117, 110, 0),
            (283, 88, 98, 88, 0), (291, 66, 75, 64, 0)]
    # Tight spacing at the selvedges for the rolled edge and two woven lines.
    left = [0., .0035, .007, .01, .014, .018, .021, .024, .028, .035]
    grid = left + list(np.linspace(.05, .95, 49)) + [1-u for u in reversed(left)]

    def cut(i, j, u):
        down, width, front, back, opening = rows[i]
        t = opening + u*(2*pi-2*opening)
        s, c = sin(t), cos(t)
        drop = min(1., max(0., (down-54)/184))
        edge = min(j, len(grid)-1-j)
        roll = exp(-.28*edge*edge) * min(1., opening*5)
        pinch = exp(-((down-228)/38)**2) * max(0., c)**3
        fold = sin(11*t + i*.27) + .56*sin(17*t - i*.19)
        bun = exp(-((down-123)/37)**2 - ((c+.72)/.28)**2)
        ease = (.005 + .027*drop)*fold + .038*roll + .028*pinch*cos(27*t) + .094*bun
        y = -down + (5*sin(5*t + .31*i) - 8*(1-c))*drop
        z = (front if c > 0 else back) * c * (1+ease) + 6*roll
        # The back hem lies down on the shoulders.
        z += 13*max(0., -c)*max(0., (down-243)/48)
        x = width*s*(1+ease)
        tone = dye
        if opening and edge < 9:
            tone = (hem, dye, dye, hem, cream, hem, dye, hem, dye)[edge]
        shade = 1 + .098*fold*drop - .18*pinch + .027*sin(t*16+i*.4)
        return (x, y, z), tone*shade

    cloth.panel([[cut(i, j, u) for j, u in enumerate(grid)] for i in range(len(rows)-1, -1, -1)],
                closed=False)
    # Fan across the circular top row without duplicating the seam.
    end = len(cloth.points)
    cloth.points.append((0, -rows[0][0]+1, 0))
    cloth.colors.append(dye)
    for k in range(end-len(grid), end-1):
        cloth.triangles.append((k, k+1, end))

    def knot(v, a):
        r = sqrt(1-.99*v*v)*(1+.09*cos(4*a+v*3))
        return ((24*r*sin(a)+7*v, -255+18*v, 134+18*r*cos(a)), dye*(1.02+.17*cos(4*a+v*3)))

    cloth.panel([[knot(v, a) for a in np.arange(20)*pi/10] for v in np.linspace(-1, 1, 11)])

    def tail(side, v, u):
        width = (12+15*sin(pi*v))*(1-.94*v**5)
        x = side*(11+42*v+u*width)
        y = -263-(72+side*7)*v+u*11
        z = 135+7*sin(3*v+u*4)-8*v
        tone = hem if .76 < abs(u) < .94 else dye
        return (x, y, z), tone*(.90+.13*sin(3*v+u*4))

    for side in (-1, 1):
        cloth.panel([[tail(side, v, u) for u in np.linspace(-1, 1, 13)]
                     for v in np.linspace(0, 1, 12)], closed=False, reverse=side > 0)
    return cloth.result("Kerchief")


def pieces(role, xyz):
    """Fit the head and hair in their unchanged world bind pose, before scaling."""
    if role not in ("Mansur", "TimurHazrat", "Gulsina"):
        return []
    top = float(np.max(xyz[:, 1]))
    nose = float(np.max(xyz[:, 2]))
    if role == "Gulsina":
        return [_kerchief(np.array([0., top, nose-.124]))]
    if role == "TimurHazrat":
        return _wrapped_cap(xyz, top)
    return [_velvet(np.array([0., top, nose-.131]))]
