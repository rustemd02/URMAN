"""Loose shoulder plait and sunlit wisps for Alsu's F07 head.

The guide follows the nape, the right clavicle and the two jacket/shirt
silhouettes. Measurements are millimetres in the Rocketbox world bind.
"""
import numpy as np
from scipy.interpolate import CubicSpline, RectBivariateSpline


def _unit(a):
    return a / np.linalg.norm(a, axis=-1, keepdims=True)


def _path(points):
    d = np.linalg.norm(np.diff(points, axis=0), axis=1)
    t = np.r_[0., np.cumsum(d)] / np.sum(d)
    return CubicSpline(t, points, bc_type='natural')


def fit_crown(points):
    """Keep the comb and its supporting locks on the same curved surface."""
    x, y, z = (points*1000.).T
    def fade(v):
        u = np.clip(v, 0., 1.)
        return u*u*(3.-2.*u)
    # F07 is 154 mm across above the ears. Retain the padding over the
    # helix while easing the bulk away from the crown and hairline.
    flank = fade((abs(x)-57.)/42.)*fade((y-1569.)/78.)*fade((z+154.)/60.)
    points[:,0] -= .0115*np.sign(x)*flank
    dome = fade((y-1686.)/52.)
    points[:,1] += .001*dome*(10.*np.exp(-((x-1.)/16.)**2)-3.-15.*fade((abs(x)-18.)/55.))


class _Hair:
    def __init__(self):
        self.v, self.f, self.c, self.uv = [], [], [], []

    def grid(self, points, colors, closed=False, band=8):
        # Normalized U crosses the bundle, V follows the hair from the
        # part towards the tips. Even U offsets identify the shader layer:
        # base, braid, opaque lock, translucent card, and individual fibre.
        if closed:
            points = np.concatenate((points, points[:, :1]), axis=1)
            colors = np.concatenate((colors, colors[:, :1]), axis=1)
        rows, n, _ = points.shape
        u, v = np.meshgrid(np.linspace(band, band+1, n), np.linspace(0, 1, rows))
        self.uv.extend(np.stack([u, v], -1).reshape(-1, 2))
        idx = np.arange(rows*n).reshape(rows, n) + len(self.v)
        self.v.extend(points.reshape(-1, 3))
        self.c.extend(colors.reshape(-1, 3))
        a, b = idx[:-1, :-1], idx[:-1, 1:]
        self.f.extend(np.stack([a, b, a+n, b, b+n, a+n], axis=-1).reshape(-1, 3))

    def wisp(self, points, width, tint, axis):
        u = np.linspace(0, 1, len(points))
        r = width*(.55+.45*np.sin(np.pi*u))*(1-.98*u**3)
        delta = np.asarray(axis)*r[:, None]
        shade = .64 + .36*np.sin(2.9*u)
        self.grid(np.stack([points+delta, points-delta], 1),
                  shade[:, None, None]*np.array([.78, 1.12])[None, :, None]*tint)

    def mesh(self, name, offset, with_uv):
        geometry = (name, (np.array(self.v)*.001 + offset).astype('f'),
                np.array(self.f, dtype='i'), np.array(self.c, dtype='f'))
        if name == "Wisps":
            # Lift the front edge, its cards and the tiny hairs together.
            # Blend back to the existing ear and comb anchors on each side.
            p = geometry[1]
            x, y, z = (p*1000).T
            brow = np.exp(-(x/62.)**4-((y-1668.)/32.)**2)
            lift = brow*np.clip((z+4)/39, 0., 1.)
            p[:,1] += (.014 + .003*np.exp(-(x/12.)**2))*lift
            p[:,2] -= .006*lift
            # Sweep the near-side curl over the helix. The two sides of
            # the part are asymmetrical and the left ear sat in shadow.
            p[:,1] += .004*np.exp(-((x+80)/16)**2-((y-1617)/16)**2-((z+44)/24)**2)
            fit_crown(p)
        return geometry + (np.array(self.uv, dtype='f'),) if with_uv else geometry


def _plait(collar):
    hair = _Hair()
    guide = _path([[0, 1671, -140], [-3, 1658, -152], [-15, 1612, -158],
                   [-40, 1559, -137], [-64, 1517, -98], [-82, 1485, -63],
                   [-94, 1464, -15], [-94, 1419, 24], [-87, 1363, 67],
                   [-81, 1302, 107], [-83, 1253, 116]])
    # Orient the flat side out over the back of the head, upwards at the
    # shoulder and forward on the chest. The three locks alternately pass
    # over and under each other on a figure-eight cross section.
    t = np.linspace(0, 1, 145)
    p = guide(t)
    if collar:
        # Allow for the rolled wool on the clavicle. Below the collar the
        # ends settle back onto the same line over the chest.
        ease = np.exp(-((p[:, 1]-1_408.)/66.)**2)
        p += ease[:, None]*[-8., 2., 29.]
    tangent = _unit(np.gradient(p, axis=0))
    out = CubicSpline([0., .18, .34, .44, .54, .67, .86, 1.],
                      [[0, 0, -1], [-.46, 0, -.87], [-.92, .17, -.28],
                       [-.90, .60, .1], [-.48, .9, .45], [-.15, .55, .81],
                       [0, .2, 1], [.12, 0, 1]])(t)
    width = _unit(np.cross(out, tangent))
    front = _unit(np.cross(tangent, width))
    # The locks share one beat. Vary their spacing along the plait without
    # pulling the crossing strands apart. The knot tightens near the tie.
    def gather(x):
        u = np.clip(x, 0., 1.)
        return u*u*(3.-2.*u)

    spread = (.19+.81*gather(t/.068))*(1.-.26*gather((t-.69)/.29)-.62*gather((t-.947)/.053))
    mass = (.78+.22*gather(t/.072)+.087*np.sin(np.pi*t)
            -.105*gather((t-.69)/.23)-.36*gather((t-.941)/.059))
    phase = (3.14*t+.16)*2*np.pi + .19*np.sin(10*t) + .073*np.cos(17*t)
    dye = np.column_stack([.054+.102*t, .032+.067*t, .019+.039*t])
    rng = np.random.default_rng(872)
    for k in range(3):
        q = phase+2*np.pi*k/3
        a = (14.2+1.15*np.sin(15*t+k))*np.sin(q)*spread
        b = (8.2+.65*np.cos(15*t-k))*np.sin(2*q)*spread
        centre = p + a[:, None]*width + b[:, None]*front
        # A lock fans out over the exposed turn and narrows as it dives
        # beneath its neighbour. Offset the grooves around the outer arc.
        angle = np.r_[np.linspace(0, np.pi, 12), [3.74, 4.39, 5.03, 5.67]]
        theta = angle + (.29*np.sin(q)+.12*np.cos(24*t+k))[:, None]
        ridge = rng.uniform(-.72, .68, len(angle)) + .3*np.sin(3*theta+q[:, None]*2)
        x, y = np.cos(theta), np.sin(theta)
        radial = x[..., None]*width[:, None] + y[..., None]*front[:, None]
        radius = mass[:, None]*(1. + .05*np.sin(23*t[:, None]+2*k)) + ridge*.068
        reveal = np.sin(2*q[:, None])
        side = (13.55+.81*reveal)*x + .88*np.sin(q[:, None])*y
        deep = (8.69-.64*reveal)*y
        cross = side[..., None]*width[:, None] + deep[..., None]*front[:, None]
        points = centre[:, None] + cross*radius[..., None]
        # Smooth the inside of tight bends where the guide rounds the neck.
        for _ in range(2):
            points[1:-1] = .25*(points[:-2]+2*points[1:-1]+points[2:])
        shade = (.88+.12*y+.10*np.cos(2*q[:, None]+theta))
        shade *= np.clip(1.+.26*ridge+.09*np.cos(11*angle), .64, 1.36)
        shade *= [.99, .9, 1.12][k] * (.92 + .26*reveal)
        hair.grid(points, dye[:, None]*shade[..., None], closed=True, band=2)

        # Sample between neighbouring surface grooves. Some fibres cross
        # one another and rise clear of the silhouette before tucking back.
        u = np.linspace(0, 1, 12)
        arc = np.sin(np.pi*u)
        for j in range(50):
            first = rng.integers(2, len(t)-16)
            sl = slice(first, first+len(u))
            col = rng.integers(0, 11)
            f = rng.uniform(.14,.86)+rng.uniform(-.37,.37)*np.sin(5*u+j)
            surface = points[sl,col]*(1-f[:,None])+points[sl,col+1]*f[:,None]
            normal = _unit(radial[sl,col]*(1-f[:,None])+radial[sl,col+1]*f[:,None])
            along = _unit(np.gradient(surface, axis=0))
            across = _unit(np.cross(normal, along))
            rise = rng.uniform(2.4,5.1) if j%5 == 0 else rng.uniform(1.7,2.7)
            pos = surface+(rise*arc-1.08)[:,None]*normal
            pos += across*(arc*np.sin(u*5+j))[:,None]*rng.uniform(.4,2.65)
            if j < 6:
                # Shallow, cambered bundles interrupt regular gloss bands.
                delta = (.3+arc)[:,None]*across*1.65
                ribbon = np.stack([pos-delta,pos+.51*normal,pos+delta],axis=1)
                tint = dye[sl,None]*np.array([.64,1.56,1.05])[None,:,None]
                hair.grid(ribbon, tint, band=6)
            else:
                light = rng.uniform(1.45,2.38) if j%3 else rng.uniform(.34,.72)
                hair.wisp(pos, rng.uniform(.10,.31), dye[first]*light, across)

    # The velvet elastic covers the bases of the free ends.
    phi = np.arange(14)*2*np.pi/14
    ring = np.cos(phi)[:, None]*width[-1] + np.sin(phi)[:, None]*front[-1]
    ends = np.array([[-8, 8, .53], [-6, 11.6, 1], [-2, 11.3, .71],
                     [2, 11.5, 1], [6, 10.1, .83], [7, 7, .53]])
    tie = p[-1] + ends[:, 0, None, None]*tangent[-1]+ends[:, 1, None, None]*ring
    hair.grid(tie, np.ones_like(tie)*[.026, .019, .015]*ends[:, 2, None, None], closed=True)
    # Asymmetric tips leave the band in small groups. Individual hairs
    # share the same curl but end at slightly different lengths.
    u = np.linspace(0.,1.,9)[:,None]
    for j in range(8):
        splay = rng.uniform(-5.,5.)
        depth = rng.uniform(-4.,4.)
        bend = rng.uniform(-8.,4.)*u + rng.uniform(-4.,4.)*np.sin(np.pi*u)
        fall = rng.uniform(44.,69.)
        for m in range(5):
            offset = splay + bend + rng.uniform(-1.7,1.7) + u*rng.uniform(-4.,4.)
            pos = p[-1]+u*(fall+rng.uniform(-7.,6.))*tangent[-1]+offset*width[-1]
            pos += (depth+rng.uniform(-1.4,1.4)-6*u**2)*front[-1]
            radius = rng.uniform(1.4,2.1) if not m else rng.uniform(.23,.89)
            hair.wisp(pos, radius, dye[-1]*rng.uniform(.51,1.43), width[-1])
    return hair


# Guides across one side of the crown. Each begins on the centre part
# and curves over the scalp to a different point at the low gathering.
# The hairline arches up around the brow before rounding behind the ear.
_GUIDES = np.array([
    [[0,1668,46],[12,1669,48],[31,1668,43],[50,1659,30],[64,1642,14],
     [73,1626,-10],[76,1620,-33],[81,1617,-61],[76,1599,-86],
     [65,1578,-95],[47,1561,-111],[17,1558,-125],[-3,1558,-125]],
    [[0,1679,45],[13,1684,51],[34,1681,48],[55,1672,37],[72,1656,19],
     [81,1637,-9],[86,1630,-36],[88,1626,-65],[82,1604,-91],
     [71,1585,-109],[48,1569,-127],[19,1564,-142],[-3,1569,-146]],
    [[0,1696,36],[14,1703,44],[36,1700,42],[58,1688,30],[75,1675,13],
     [87,1658,-13],[92,1645,-41],[94,1632,-69],[86,1611,-100],
     [70,1594,-124],[49,1583,-144],[21,1575,-153],[-3,1578,-155]],
    [[0,1714,15],[15,1721,25],[33,1721,26],[56,1711,17],[72,1698,0],
     [85,1680,-22],[96,1666,-46],[96,1649,-76],[88,1625,-106],
     [72,1606,-132],[49,1596,-148],[23,1590,-159],[-3,1590,-159]],
    [[0,1726,-11],[13,1736,-6],[29,1738,-4],[49,1731,-12],[66,1719,-23],
     [81,1703,-39],[91,1687,-59],[92,1668,-87],[87,1647,-110],
     [74,1627,-134],[51,1614,-151],[25,1607,-160],[-3,1605,-162]],
    [[0,1730,-45],[12,1740,-44],[26,1744,-46],[45,1740,-51],[64,1730,-60],
     [77,1713,-72],[83,1699,-88],[83,1682,-106],[75,1665,-124],
     [65,1648,-142],[47,1636,-158],[25,1626,-165],[-3,1625,-166]],
    [[0,1723,-78],[10,1735,-78],[25,1738,-84],[40,1731,-88],[54,1720,-96],
     [64,1709,-108],[70,1695,-117],[70,1682,-129],[63,1668,-141],
     [53,1659,-154],[39,1650,-162],[20,1645,-169],[-3,1645,-169]],
    [[0,1709,-103],[8,1716,-106],[18,1720,-112],[29,1716,-118],[39,1707,-124],
     [45,1699,-131],[47,1690,-140],[46,1683,-146],[43,1675,-151],
     [36,1669,-158],[28,1666,-166],[15,1661,-169],[-3,1661,-170]],
    [[0,1698,-114],[2,1700,-119],[4,1701,-125],[5,1700,-130],[6,1696,-136],
     [7,1693,-142],[8,1689,-147],[9,1685,-152],[9,1681,-156],
     [8,1678,-158],[6,1675,-160],[3,1673,-162],[-3,1671,-162]],
], dtype=float)


def _surface(side):
    # Non-mirrored part and silhouette. Positive V follows the comb.
    knots = np.linspace(0, 1, len(_GUIDES))
    guides = [RectBivariateSpline(knots, np.linspace(0, 1, len(row[0])), row)
              for row in _GUIDES.transpose(2, 0, 1)]

    def sample(u, v, lift=0.):
        x, y, z = [guide.ev(u, v) for guide in guides]
        arch = np.sin(np.pi*v)
        # Close the two combed halves over the old ponytail opening.
        bridge = np.clip((u-.865)/.135, 0., 1.)
        x -= bridge**2 * (1.35+9*np.sin(v*np.pi))
        x = x*side + .94 + .87*np.sin(14*u) + .5*np.cos(27*u)
        y -= np.clip((y-1690)/55.,0,1)*(4-1.6*side)
        y += 6.7*np.exp(-((v-.179)/.103)**2)*np.exp(-(u/.21)**2)
        y -= 1.8*np.exp(-((v-.067)/.062)**2)*np.exp(-(u/.205)**2)
        y += (1.25*np.sin(78*v+side)-2.1)*np.exp(-(u/.065)**2)
        x += 2.8*arch*np.cos(u*22-6*v+side)
        z -= bridge*5
        z += 5.2*np.exp(-((u-.128)/.1)**2-(v/.081)**2)
        y += 6.7*np.exp(-((u-.66)/.16)**2-(v/.143)**2)
        y += arch*(2.25*side + 2.8*np.cos(18*u+9*v+side)) + .92*np.sin(22*u+3*v)
        z += 1.28*arch*np.cos(u*29+v*5)
        normal = _unit(np.stack((x, y-1625, z+45), axis=-1))
        return np.stack((x, y, z), axis=-1) + normal*np.asarray(lift)[..., None]

    return sample


def _crown(hair, side, rng):
    sample = _surface(side)
    u = np.linspace(0, 1, 36)[None, :]
    v = np.r_[0., .013, .034, np.linspace(.064, 1., 19)][:, None]
    flow = np.sin(28*u + 3*v + side) + .6*np.cos(53*u - 5*v)
    cap = sample(u, v, .85*flow - .9 - 3.8*np.exp(-(u/.089)**2))
    # Offset-printed dark roots and a narrow, warm parting only at the
    # centre. The hair shafts start below it and sweep away from it.
    tone = np.array([.066, .038, .023])
    light = (.87 + .11*flow) * rng.uniform(.68, 1.24, len(u[0]))
    light *= .65 + .37*np.sin(np.pi*v)**.47
    dye = light[..., None]*tone
    dye[0] = [.53, .28, .18]
    dye[1] *= .64
    hair.grid(cap[:, ::-side], dye[:, ::-side], band=0)

    # Break up the overall volume with overlapping, cambered ribbons
    # and keep the last centimetre of each buried in the underlayer.
    for i in range(14):
        begin = rng.uniform(.008, .059)
        end = rng.uniform(.76, 1.)
        s = np.linspace(0., 1., 15)[:, None]
        arch = np.sin(s*np.pi)
        v = begin + s*(end-begin)
        pos = (i+.30)/14 + rng.uniform(-.009, .009)
        centre = pos + .012*arch*np.sin(5*s+i*1.6)
        k = np.linspace(-1, 1, 4)
        width = rng.uniform(.032, .073)*(.22+.78*arch**.51)
        u = np.clip(centre + k*width, 0., 1.)
        height = rng.uniform(2.5, 6.)*arch**.66 - 1.6 - 1.4*k**2
        points = sample(u, v, height)
        highlight = rng.uniform(.84, 1.58)*(.66+.38*arch)
        dye = (highlight*rng.uniform(.71, 1.24, 4))[..., None]*tone
        hair.grid(points[:, ::-side], dye[:, ::-side], band=6)

    # Smaller tangles interrupt the silhouette, concentrated above the
    # temples. Keep each root and end below the solid layer.
    for i in range(38):
        s = np.linspace(0, 1, 11)
        v = rng.uniform(.0, .35) + s*rng.uniform(.3, .64)
        u = rng.uniform(.028, .972) + .017*np.sin(5*s+2*i)
        curve = sample(u, v, rng.uniform(4.5, 8.6)*np.sin(np.pi*s)-2.4)
        across = _unit(sample(u+.007, v)-sample(u-.007, v))
        tint = tone*rng.uniform(.7, 2.67)
        hair.wisp(curve, rng.uniform(.2, .54), tint, across*side)

    # Loosely swept fine roots interrupt the transition to the forehead.
    for i in range(56):
        s = np.linspace(0, 1, 10)
        v = rng.uniform(.0, .28) + rng.uniform(.18, .34)*s
        u = .006 + (.052+rng.uniform(-.041, .043))*s
        lift = rng.uniform(2.4, 6.3)*np.sin(np.pi*s)**.7 - 2.4
        curve = sample(u, v, lift)
        curve[:, 1] += 1.1*np.sin(s*9+i) - 1.45*np.exp(-((s-.24)/.28)**2)
        curve[:, 2] += 1.15*np.exp(-((s-.26)/.27)**2)
        across = _unit(sample(u+.007, v)-sample(u-.007, v))
        hair.wisp(curve, rng.uniform(.12, .39), tone*rng.uniform(.65, 1.86), across*side)


def _face_locks(hair, side, rng):
    # Two sweeps fan back from the parting at different depths above the ear.
    front = _path([[2,1680,43],[13,1683,49],[28,1681,47],[46,1673,38],
                   [60,1662,29],[69,1651,16],[75,1644,3],[79,1638,-13],
                   [78,1628,-26],[73,1616,-36]])
    back = _path([[2,1684,39],[28,1689,48],[49,1683,45],[69,1669,28],
                  [84,1661,3],[91,1652,-31],[91,1650,-63],[84,1648,-92],
                  [69,1638,-113],[51,1623,-135]])
    for swept, path in enumerate([front, back]):
        def curve(v, offset, rise):
            p = path(v)
            arch = np.sin(np.pi*v)
            p[..., 0] *= side
            p[..., 0] += 1.65 + arch*(side*1.25*np.sin(10*v)+1.4)
            p[..., 1] += side*arch*4.6
            p[..., 0] += 2.1*arch*np.sin(10*v+side)
            p[..., 2] += arch*(2.5*np.sin(8*v+side)-2.5)
            along = path(v, 1)
            along[..., 0] *= side
            normal = _unit((p-[0., 1614., -48.])*[1., .4, 1.])
            across = _unit(np.cross(along, normal))
            return p + across*offset[..., None] + normal*rise[..., None], across

        base = np.array([.077,.046,.026]) if swept else np.array([.096,.059,.039])
        for i in range(5):
            s = np.linspace(0, 1, 19)[:, None]
            envelope = np.sin(np.pi*s)**.7
            v = s*(rng.uniform(.83, 1.) if swept else rng.uniform(.61, .85))
            k = np.array([-1., -.36, .34, 1.])
            width = (3.65 if i == 0 else rng.uniform(1.4, 3.5))*envelope*(1-.66*s) + .075
            if not swept:
                width *= .26
            shift = 0. if i == 0 else rng.uniform(-4.3, 4.3) + 2.2*np.cos(7*s+i)
            lift = (i*.72-1.6)*envelope - .61*k*k
            points, _ = curve(v, shift*envelope*(.94+.34*s)+k*width, lift)
            points[...,0] += s**2*rng.uniform(-2.2,2.2)
            light = (.11 + .89*envelope)*rng.uniform(.66, 1.23, 4)
            hair.grid(points, light[..., None]*base, band=4 if swept and i == 0 else 6)
        for i in range(17):
            s = np.linspace(0, 1, 16)
            v = s*rng.uniform(.66, .991)*(1. if swept else .9)
            envelope = np.sin(np.pi*s)**.55
            offset = rng.uniform(-6.2, 6.2)*envelope + 2.4*np.sin(11*s+i)*s
            rise = rng.uniform(1.3, 5.)*envelope
            points, across = curve(v, offset, rise)
            hair.wisp(points, rng.uniform(.065, .18), base*rng.uniform(.64, 2.1), -across)


def _roots(hair, side):
    # Stagger the short hairs that leave the part and follow the scalp.
    # A separate stream keeps all the longer guides deterministic.
    rng = np.random.default_rng(815+side)
    sample = _surface(side)
    t = np.linspace(0., 1., 14)
    arc = np.sin(np.pi*t)
    for i in range(140):
        begin = rng.uniform(.0,.32)
        v = begin + rng.uniform(.13,.31)*t
        u = rng.uniform(.0,.04) + rng.uniform(.01,.06)*t
        delta = rng.uniform(1.,4.7)*arc**.6
        p = sample(u, v, delta-.75)
        p[:,1] -= arc*rng.uniform(1.8,6.) + .42*np.sin(11*t+i)
        p[:,2] += delta*.8
        across = _unit(sample(u+.007,v)-sample(u-.007,v))
        hair.wisp(p, rng.uniform(.06,.18), np.array([.093,.052,.044])*rng.uniform(.8,2.), across*side)


def _temple(hair, side):
    # The short hairs below the comb sweep back over the front of the
    # helix. The tapered ends rest against the side of the cheek.
    rng = np.random.default_rng(739+side)
    path = _path([[59.,1659.,22.], [64.,1643.,12.], [68.,1630.,3.],
                  [72.,1621.,-11.], [73.,1611.,-21.], [70.,1599.,-21.],
                  [67.,1587.,-17.]])
    s = np.linspace(0.,1.,14)
    root = np.array([.066,.037,.026])
    for i in range(58):
        t = rng.uniform(.0,.32) + rng.uniform(.44,.67)*s
        p = path(t)
        front = _unit(np.stack((np.ones_like(t),.1*t,.74-.64*t),1))
        across = _unit(np.cross(path(t,1),front))
        offset = rng.uniform(-5.,6.) + rng.uniform(-3.,3.)*np.sin(5*s+i)
        p += offset[:,None]*across
        p += front*(rng.uniform(1.,4.)*np.sin(np.pi*s)**.7 - 1.4)[:,None]
        p[:,0] *= side
        across[:,0] *= side
        tint = root*rng.uniform(.7,1.94)
        hair.wisp(p, rng.uniform(.09,.28), tint, across)


def _fringe():
    hair = _Hair()
    rng = np.random.default_rng(708)
    # Tuck the part under a diagonal sweep at the occiput. A second,
    # crossing lock gathers the roots into the first braid turnover.
    for i, guide in enumerate([
        [[-51,1712,-89],[-36,1703,-137],[-7,1685,-155],[17,1668,-168],[34,1641,-156],[39,1622,-133]],
        [[38,1708,-108],[32,1695,-143],[9,1676,-160],[-14,1659,-172],[-36,1643,-158],[-53,1629,-121]]
    ]):
        t = np.linspace(0, 1, 21)
        k = np.linspace(-1, 1, 9)
        p = _path(guide)(t)
        axis = _unit(np.cross(np.gradient(p, axis=0), [0., 0., -1.]))
        normal = _unit(p-[0.,1612.,-50.])
        width = 21*np.sin(np.pi*t)**.6 + 1.4
        cap = p[:,None] + axis[:,None]*(width[:,None]*k)[...,None]
        cap += normal[:,None]*(3.-8*k*k)[None,:,None]
        light = (rng.uniform(.73,1.29,len(k))*(1.-.4*k**2))
        tint = np.ones_like(cap)*[.068,.037,.019]*light[None,:,None]
        hair.grid(cap, tint, band=4)
    # Fine crossing roots bridge the start of the parting without
    # closing the lighter strip along the crown.
    for i in range(12):
        side = 1. if i%2 else -1.
        u = np.linspace(0.,1.,9)
        x = side*(-rng.uniform(1.,7.) + rng.uniform(19.,34.)*u)
        y = 1674.5+3.4*np.sin(np.pi*u)+u*rng.uniform(.5,7.)+rng.uniform(-2.,1.)
        z = 44.6+4.1*np.sin(np.pi*u)-.007*x*x
        hair.wisp(np.stack([x,y,z], 1), rng.uniform(.26,.64),
                  np.array([.073,.04,.019])*rng.uniform(.63,1.31), [0.,side,.2*side])
    for side in (-1, 1):
        _crown(hair, side, rng)
        _face_locks(hair, side, rng)
        _roots(hair, side)
        _temple(hair, side)
    return hair


def hairline(points):
    """Unwrap the front of the crown into the F07 portrait's hair swatch."""
    x,y,z = (points*1000.).T
    # The centre part curves back from the brow and is offset from the
    # midpoint of the irises. Continue its coordinates across the cards.
    mid = 1.45 + .62*np.sin(.092*(y-1679))
    lateral = x-mid
    u = 623 + 5.55*lateral + 4*np.tanh(lateral/3)
    radius = np.abs(lateral)
    span = [0,8,18,28,38,48,56,63,71,85]
    root = np.interp(radius,span,[1679,1680,1684,1684,1680,1665,1650,1638,1626,1610])
    start = np.interp(radius,span,[132,135,141,148,174,223,267,322,414,516])
    v = start - 5.5*(y-root)
    # Retire the transfer at the sides and beyond the crown where the
    # reference ends. Keep the underlying fibre response on the back.
    coverage = np.clip((z+44)/52,0,1)*np.clip((87-radius)/18,0,1)
    return np.column_stack((u,v))/1254, coverage


def pieces(xyz, collar=False, with_uv=False):
    """The main plait spans neck and torso. Temple strands follow the head."""
    offset = np.array([0., float(xyz[:, 1].max()) - 1.722, 0.])
    return [_plait(collar).mesh("Braid", offset, with_uv), _fringe().mesh("Wisps", offset, with_uv)]
