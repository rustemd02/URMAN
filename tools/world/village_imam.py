"""Timur's wrapped cap and ankle-length chapan. Sizes are in bind metres."""
from math import asin, cos, exp, pi, sin, sqrt

import numpy as np


def _sat(t):
    return min(1., max(0., t))


def _smooth(t):
    t = _sat(t)
    return t*t*(3-2*t)


def _bell(t):
    return exp(-t*t)


class _Cloth:
    """Pass metric UVs to the kit and retain soft occlusion inside folds."""

    def __init__(self, base):
        self.base = base
        self.light = []

    def panel(self, rows, invert=False):
        self.base.panel([[(p, bones) for p, bones, _ in row] for row in rows],
                        invert=invert)
        self.light.extend(shade for row in rows for _, _, shade in row)

    def mesh(self, put, material):
        prim = self.base.mesh(put, material)
        values = np.asarray(self.light, dtype=np.float32)[:, None]
        prim['attributes']['COLOR_0'] = put(np.repeat(values, 3, axis=1))
        return prim


def _headwear(crown, cloth, head, near):
    # A shallow velvet fez inside an asymmetric cotton wrap. Only the crown
    # and its bound edge are exposed above the upper turn of the cloth.
    angles = np.linspace(-pi, pi, 73 if near else 29)
    head_joint = {6: 1.}
    def point(t, y, rx, rz, light):
        return ((rx*sin(t), head[1]+y, head[2]+.016+rz*cos(t)), head_joint, light)

    def cap(t, y, r, light):
        tilt = (.0035*cos(t)-.004*sin(t))*r
        ease = (.0006*sin(8*t)+.0004*cos(11*t)) * r
        return point(t, y+tilt, .089*r+ease, .112*r+ease, light)

    crown.panel([[cap(t, y, r, value) for t in angles] for y, r, value in [
        (.131, .77, .30), (.150, 1.00, .44), (.176, 1.00, .52),
        (.202, .96, .93), (.215, .934, .92), (.218, .919, .75),
        (.220, .931, .97), (.223, .908, 1.), (.224, .877, .73),
        (.225, .834, .91), (.226, .64, .98), (.227, .001, 1.)]])
    # The last ring is below a millimetre. Close it over the centre.
    apex = len(crown.base.v)
    first = apex-len(angles)
    crown.panel([[point(0., .227, 0., 0., 1.)]])
    crown.base.f.extend((i, i+1, apex) for i in range(first, apex-1))

    # Each crease follows a separate bias across the underlying cloth.
    # A broad last turn sweeps over the other folds and tucks in at the
    # back. The turn-under at the rim is part of the same woven surface.
    def wrap(t, f, depth, shade, outer):
        s, c = sin(t), cos(t)
        y0 = .118 + .012*c - .003*s + .002*sin(3*t-.1)
        y1 = .191 + .010*s + .004*cos(2*t+.45) + .002*sin(4*t+.3)
        if outer:
            sweep = .59+.295*sin(t+.57)+.053*cos(3*t-.17)
            f = sweep * (.015 + .978*f)
            bias = .0040*s + .0035*sin(2*t+.43) + .0023*cos(4*t)
            pin = _smooth((sweep-.245)/.34)
            offset = .0038+.0022*pin
            depth += .0005*sin(17*t+f*10)*_smooth((.47-sweep)/.21)
            if f < .051:
                offset -= .004*_smooth((.051-f)/.051)
        else:
            bias = -.013*s + .006*sin(2*t-.38) + .0013*cos(5*t)
            offset = 0.
        f = _sat(f)
        y = y0+(y1-y0)*f + bias*sin(pi*f)
        swell = sin(pi*f)
        wrinkle = .0008*sin(10*t+4*f) + .001*cos(5*t-6*f)
        # Loose at the back, pulled taut over the forehead.
        r = .097+.009*swell + offset + depth + wrinkle -.0032*f
        return point(t, y, r, r+.023+.001*cos(t), shade)

    base = [(0., -.012, .54), (.004, -.001, .81), (.042, .001, .96),
            (.23, .002, .93), (.28, .000, .74), (.322, -.002, .49),
            (.316, .001, .76), (.344, .0022, .99), (.39, .0013, .92),
            (.485, .0018, .91), (.57, -.0018, .56), (.564, .0016, .82),
            (.60, .002, 1.), (.652, .001, .91), (.702, -.0009, .74),
            (.735, -.0016, .58), (.726, .0014, .85), (.761, .0017, .95),
            (.892, .0002, .98), (.973, -.0004, .95), (1., -.003, .89),
            (.99, -.012, .65), (.93, -.016, .42)]
    top = [(0., -.024, .20), (.013, -.004, .65), (.052, .0008, .94),
           (.11, .001, .92), (.23, -.0003, .78), (.33, .0008, .89),
           (.46, .0015, .99), (.58, .001, .93), (.63, -.0004, .79),
           (.677, .0007, .91), (.72, .0012, 1.), (.83, .0008, .98),
           (.95, .0006, .93), (1., -.001, .86), (.992, -.009, .39)]
    if not near:
        base = [base[i] for i in (0, 2, 4, 5, 7, 10, 12, 15, 17, 19, 21)]
        top = [top[i] for i in (0, 2, 4, 6, 8, 10, 12, 14)]
    for outer, profile in ((False, base), (True, top)):
        cloth.panel([[wrap(t, f, dr, value, outer) for t in angles]
                     for f, dr, value in profile])


def _slip_on(piece, joints, side, bottom, near):
    # One continuous welt and upper, including the 20 mm edge converted
    # into soft indoor footwear by Act1ConnectedWorld.MosqueClothing.
    foot = 57 if side == 1 else 62
    x, ankle, z = joints[foot]
    angles = np.arange(32 if near else 16)*2*np.pi/(32 if near else 16)
    def ring(h, width, heel, toe):
        row = []
        throat = np.clip((h-.085)/.052,0.,1.)
        for t in angles:
            s,c = np.sin(t),np.cos(t)
            f = .5+.5*np.sign(c)*abs(c)**.82
            dx = width*np.sign(s)*abs(s)**.78
            arch = (.15-.06*side*s)*np.exp(-((f-.37)/.19)**2)
            dx *= 1+(1-throat)*(.067*c-arch)
            dz = heel + f*(toe-heel)
            row.append(((x+dx,bottom+h,z+dz),{foot:1-throat*.32,foot-1:throat*.32}))
        return row
    rows = [(0.,.071,-.069,.186),(.004,.075,-.071,.188),
            (.020,.075,-.071,.188),(.024,.071,-.069,.185),
            (.041,.071,-.070,.180),(.055,.069,-.068,.158),
            (.068,.064,-.066,.120),(.094,.057,-.064,.084),
            (.118,.052,-.057,.066),(.142,.050,-.052,.055),
            (.146,.047,-.050,.051),(.146,.039,-.042,.044)]
    piece.panel([ring(*r) for r in rows],circular=True)
    centre=len(piece.v)
    piece.panel([[((x,bottom,z+.051),{foot:1.})]])
    piece.f.extend((i+1,i,centre) for i in range(len(angles)))


class _Cut:
    """Continuous body panels and their two matching armholes."""

    def __init__(self, joints, near):
        self.joints = joints
        self.near = near
        self.hip, self.knee, ankle, self.neck = joints[[1, 56, 57, 5], 1]
        self.hem = ankle+.078
        self.pit = self.neck-.241
        self.crest = self.neck-.022
        self.section = 24 if near else 10
        self.cap = 18 if near else 8
        self.a = np.linspace(0, pi/2, self.section+1)
        # Y, half-width, depth to front, depth to back, centre.
        h, k, n = self.hip, self.knee, self.neck
        self.profile = np.array([
            (self.hem, .268, .217, .206, -.065),
            (k-.22,    .262, .206, .196, -.050),
            (k,        .248, .190, .187, -.039),
            (h-.207,   .228, .174, .178, -.034),
            (h-.070,   .208, .171, .170, -.028),
            (h,        .201, .166, .166, -.025),
            (h+.086,   .189, .152, .148, -.020),
            (h+.14,    .179, .144, .141, -.021),
            (h+.196,   .177, .145, .141, -.024),
            (h+.258,   .177, .146, .140, -.025),
            (self.pit, .181, .151, .136, -.027),
            (n-.174,   .194, .154, .134, -.027),
            (n-.123,   .204, .150, .128, -.030),
            (n-.082,   .212, .143, .119, -.035),
            (n-.043,   .217, .132, .109, -.042),
            (self.crest,.213,.116, .100, -.044),
            (n-.009,   .181, .105, .092, -.041),
            (n+.001,   .146, .097, .084, -.036),
            (n+.009,   .105, .086, .071, -.032),
            (n+.016,   .071, .073, .060, -.025)])
        self.girth = {}
        self.lower = [self.hem, self.hem+.009, self.hem+.026, self.hem+.064,
                      k-.218, k-.137, k-.077, k, k+.068, k+.157, h-.207, h-.152,
                      h-.110, h-.070, h-.028, h]
        self.upper = [h, h+.033, h+.063, h+.086, h+.112, h+.14, h+.17, h+.196,
                      h+.219, h+.245, h+.269, h+.300, self.pit]
        if not near:
            self.lower = [self.lower[i] for i in (0, 2, 4, 5, 6, 7, 9, 10, 12, 14, 15)]
            self.upper = self.upper[::2]
        self.armhole = [self.pit+(self.crest-self.pit)*(.5-.5*cos(i*pi/self.cap))
                        for i in range(self.cap+1)]
        self.shoulder = [self.crest, n-.009, n+.001, n+.009, n+.016]
        self.body = self.upper[:-1] + self.armhole[:-1] + self.shoulder

    def section_at(self, y):
        if y not in self.girth:
            self.girth[y] = tuple(np.interp(y, self.profile[:,0], series)
                                  for series in self.profile[:,1:].T)
        return self.girth[y]

    def skin(self, y, s, side):
        # The two folds between the knees carry the full stride, leaving
        # the bound front edge narrow. Preserve the curve around the calf.
        if y < self.hip:
            leg = _smooth((self.hip-y)/.212)
            shin = _smooth((self.knee+.165-y)/.330)
            left = _sat(.5+2.35*s)
            if shin == 0:
                return {1:1-leg, 55:leg*left, 60:leg*(1-left)}
            return {55:left*(1-shin), 56:left*shin, 60:(1-left)*(1-shin), 61:(1-left)*shin}
        if y < self.pit:
            from village_tailor import _spine
            return _spine(y, self.joints)
        # Clavicle movement enters at the yoke and fades at the neck.
        lift = _smooth((y-self.pit)/.21) * (1.-_smooth((y-self.crest)/.046))
        clavicle = .38*lift*abs(s)**3
        neck = .35*_smooth((y-self.crest+.045)/.09)*(1-s*s)
        return {4:1-clavicle-neck, 7 if side>0 else 31:clavicle, 5:neck}

    def drape(self, t, y):
        # Long flutes start at unequal heights along the hip. The elbow
        # and waist creases fade into these folds instead of crossing them.
        s = sin(t)
        side = 1 if s>0 else -1
        length = _sat((self.hip+.16-y)/.88)
        a = t+.047*sin(3*t+.47)+.031*sin(4*y+2*t)+.014*cos(7*t+2*y)
        u = 10*a+.42*sin(4*t+.45)+.28*cos(3*y+t)
        deep = (.006+.021*length)*_smooth((self.hip+.20-y)/.34)
        valley = (.5+.5*cos(u))**2.5
        flutes = deep*(.37-.91*valley+.32*sin(u+1.16)+.13*sin(2*u-.4))
        flutes += (.0015+.0039*length)*sin(21*a-.64*cos(7*t)-.8*y)
        edge = _smooth((abs(s)-.082)/.255)
        tail = _sat((self.hip+.15-y)/.21)
        # Broad tension from the button stand to the arm seam, and short
        # compressed folds above the hips where a robe changes direction.
        h = y-self.hip
        rib = h-.122 + .041*s*side + .011*sin(4*t-.4)
        l = (.0036*sin(65*rib+1)+.0027*cos(93*rib-1.6))*_bell(rib/.088)
        l += .006*sin(35*h-3*abs(s)+.8*side)*_bell((h-.206)/.117)*s*s
        pull = (y-self.pit) + .086*abs(s) - .030*sin(3*t) - .111
        l += .0075*sin(49*pull+.32*side)*_bell(pull/.093)*s*s
        # Tension runs diagonally away from the closed breast toward
        # the armscye. The two sides settle differently below the ribs.
        drag = y-self.pit+.094*abs(s)+.023*sin(3*t-.4)
        l += .0068*sin(51*drag+.33*side)*_bell((drag-.021)/.134)*abs(s)
        lift = _bell((y-self.neck+.159)/.156)
        l += (.0055*sin(12*t+.62*y) + .0036*sin(17*t-6*y))*lift
        dr = edge*(flutes + l*_smooth((self.neck-y)/.086))
        occlusion = 1.-edge*(.44*tail*valley+.12*lift+.25*_sat(-dr/.018))
        return dr, occlusion

    def point(self, t, y, offset=0., tint=1.):
        s, c = sin(t), cos(t)
        side = 1 if s>0 else -1
        width, front, rear, mid = self.section_at(y)
        # The upper two sections separate into front and back at the
        # armhole. Both boundaries become the first ring of each sleeve.
        opening = _sat((y-self.pit)/(self.crest-self.pit))
        arc = 2*sqrt(max(0., opening*(1-opening)))
        if arc > 1e-6:
            # Redistribute the last quadrant toward the armhole, preserving
            # the chest section beneath it. The sleeve meets this exact curve.
            gap = asin(arc*(.078 if c>=0 else .084)/(front if c>=0 else rear))
            theta = t - side*(1 if c>=0 else -1)*gap*(abs(s)**3)
            s,c = sin(theta), cos(theta)
            t = theta
        dr, value = self.drape(t, y)
        dy = -.024*s*s*_smooth((y-self.neck+.129)/.095)*_smooth((width-.09)/.105)
        dy += _smooth((self.hem+.155-y)/.155)*(.003*sin(5*t)+.0023*cos(9*t)-.27*dr)
        # Slight flattened front and room at the outer thigh.
        z = mid + c*((front if c>=0 else rear)+offset+dr)*(1.+.129*s*s)
        distance = s*(width+offset+dr)
        # Accentuate the shadow behind the facing and under the arm.
        value *= 1.-.40*_bell((abs(s)-.084)/.038)*_smooth((c-.78)/.18)
        value *= 1.-.29*_smooth((abs(s)-.817)/.183)*_bell((y-self.pit+.094)/.193)
        return ((distance,y+dy,z),self.skin(y,s,side),max(.17,tint*value))

    def quadrant(self, side, front, y):
        # Keep the seam at t=pi/2 on *both* sides of the plane. An epsilon
        # picks the back half of the same cut without shifting the pattern.
        if front:
            return [self.point(side*t,y) for t in self.a]
        return [self.point(side*max(pi/2+1e-10,pi-t),y) for t in self.a]

    def panels(self, coat, skirt):
        for side in (-1,1):
            for front in (False,True):
                invert = (side<0)==front
                coat.panel([self.quadrant(side,front,y) for y in self.body], invert)
                rows = [self.quadrant(side,front,y) for y in self.lower]
                ts = [side*(t if front else pi-t) for t in self.a]
                lining = [[self.point(t,self.hem+dy,r,v) for t in ts]
                          for dy,r,v in ((.012,-.009,.43),(.005,-.007,.52),(.001,-.004,.69))]
                skirt.panel(lining+rows,invert)

    def arm_ring(self, side):
        # The cap starts on the shoulder seam and runs down to the
        # underarm on the front, then returns over the back panel.
        return ([self.quadrant(side,True,y)[-1] for y in self.armhole[::-1]]+
                [self.quadrant(side,False,y)[-1] for y in self.armhole[1:]])


def _rz(angle):
    c,s = cos(angle),sin(angle)
    return np.array(((c,-s,0),(s,c,0),(0,0,1.)))


def _sleeve(cut, coat, cuffs, gold, side):
    # Draft the shoulder in the lowered-arm pose, then unpose only its
    # cap. This avoids stacking a cylinder over a padded torso at the yoke.
    arm = 8 if side>0 else 32
    clavicle, shoulder, elbow, hand = cut.joints[arm-1:arm+3]
    R = _rz(-side*.108)
    U = _rz(-side*1.407)
    C = clavicle - R@clavicle
    T = R@shoulder + C - U@shoulder
    angles = np.linspace(0,2*pi,cut.cap*2+1)

    def bind(q, weights):
        basis = weights.get(4,0.)*np.eye(3) + weights.get(arm-1,0.)*R + weights.get(arm,0.)*U
        jump = weights.get(arm-1,0.)*C + weights.get(arm,0.)*T
        return np.linalg.solve(basis,q-jump)

    def radius(t, f):
        # The fabric is compressed on the inside of a bend. A shallow
        # diagonal wrinkle runs from the elbow to each inner forearm.
        s,c = sin(t),cos(t)
        roll = _bell((f-.99)/.239)
        arc = f - .079*c - .037*s + .014*sin(3*t)
        pleat = (sin(31*arc+.4*side)+.45*sin(54*arc))*roll*(.0034+.0019*s)
        pleat += (.0032*sin(5*t+1.6*f)+.0023*cos(8*t-3*f))*_bell((f-1.42)/.51)
        pleat += .0038*sin(35*f+3*t*side)*_bell((f-1.67)/.12)
        pleat *= 1.-_smooth((f-1.675)/.105)
        ease = np.interp(f,[.72,.92,1.,1.24,1.51,1.66,1.75,1.82],
                         [.070,.067,.064,.061,.061,.060,.058,.050])
        r = ease+pleat
        shade = 1.-.33*_sat(-pleat/.008)-.17*roll-.36*max(0.,-c)**2
        return r,shade

    def sleeve_at(t,f):
        r,shade = radius(t,f)
        axis = shoulder+(elbow-shoulder)*f if f<1. else elbow+(hand-elbow)*(f-1.)
        s,c = sin(t),cos(t)
        q = axis + [0., r*c+.007+.003*(1.-c), r*1.10*s + .016]
        weight = _smooth((f-.765)/.464)
        return q, {arm:1.-weight, arm+1:weight}, shade

    rim = cut.arm_ring(side)
    rows = [rim]
    for phase in np.linspace(0.,1.,10 if cut.near else 6)[1:]:
        row = []
        u = 1.-phase
        for t,(a,skin,ao) in zip(angles,rim):
            tip = .5+.5*cos(t)
            # The first ring already contains the clavicle's influence.
            # Continue from that lowered seam, not its T-pose coordinates.
            p0 = np.asarray(a)
            p0 = p0 + skin[arm-1]*(R@p0+C-p0)
            q,_,shade = sleeve_at(t,.74)
            p3 = U@q+T
            p1 = p0 + np.array([side*.040*tip, -.019-.006*tip, .004*sin(t)])
            p2 = p3 + np.array([-side*(.003+.014*tip), (p0[1]-p3[1])*.45, .004*sin(t)])
            p = u**3*p0+3*u*u*phase*p1+3*u*phase*phase*p2+phase**3*p3
            gather = .0032*sin(6*t+phase*2.7)*sin(pi*phase)**2
            p += np.array([side*cos(t),0.,sin(t)])*gather
            w = _smooth(phase)
            weights = {4:(1.-w)*skin[4], arm-1:(1.-w)*skin[arm-1],arm:w}
            row.append((bind(p,weights),weights,(1.-w)*ao+w*shade))
        rows.append(row)
    samples = [.805,.849,.881,.911,.941,.974,1.003,1.035,1.063,1.091,
               1.126,1.176,1.227,1.31,1.405,1.54,1.602,1.65,1.70,1.74,1.793,1.827]
    if not cut.near:
        samples=samples[1::2]
    rows.extend([[sleeve_at(t,f) for t in angles] for f in samples])
    coat.panel(rows,side<0)

    def cuff(t,d,r=0.,light=1.):
        w = _smooth((d+.025)/.081)
        f = 2.+d/np.linalg.norm(hand-elbow)
        centre = hand + (hand-elbow)*(f-2)
        width = .062+r+.0008*sin(5*t+side)
        p = centre + [0.,width*cos(t)+.007, width*sin(t)+.013]
        return p,{arm+1:1-w,arm+2:w},light*(1.-.27*max(0.,-cos(t))**2)

    cuff_profile = [(-.063,-.012,.42),(-.060,.004,.63),(-.056,.005,.88),
                    (-.050,.002,.96),(-.046,0.,.94),(-.009,-.001,1.),(.001,.001,.88),
                    (.005,0.,.79),(.006,-.006,.67),(.003,-.012,.54),(-.007,-.021,.39)]
    cuffs.panel([[cuff(t,*q) for t in angles] for q in cuff_profile],side<0)
    for begin,end in ((-.039,-.0365),(-.016,-.012)):
        gold.panel([[cuff(t,d,.0019) for t in angles] for d in (begin,end)],side<0)


def _front(cut, lapel, trim, gold):
    # Fold-over front with two bound edges set at the garment centre.
    # The fall has a narrow shadow down its full length. The slit opens
    # into the collar rather than ending on top of it.
    ys = cut.lower[:-1]+cut.body[:-2]
    def front(y,x,lift,shade=1.):
        width = cut.section_at(y)[0]
        p,b,_ = cut.point(x/width,y,lift)
        return p,b,shade
    lapel.panel([[front(y,x,l,v) for x,l,v in
                 [(-.021,-.006,.35),(-.020,.003,.71),(-.017,.006,.93),(-.008,.007,1.),
                  (.007,.008,.91),(.016,.006,.76),(.017,.002,.53),(.017,-.003,.43)]]
                 for y in ys])
    for edge,width in ((-.015,.0027),(.012,.0020)):
        rows=[]
        for y in ys:
            _,b,_ = front(y,edge,.009)
            rows.append([(front(y,x,.009)[0],b,1.) for x in (edge,edge+width)])
        gold.panel(rows)
    # Bound buttonholes and small domed fabric-covered buttons. Their
    # seam is kept on the same pair of spine weights as the panel.
    for y in np.linspace(cut.hip+.06,cut.neck-.106,6):
        base,weights,_ = front(y,.002,.0072)
        angles = np.linspace(-pi,pi,15 if cut.near else 9)
        def stud(t,r,d,value):
            return np.asarray(base)+[r*cos(t),r*sin(t),d],weights,value
        trim.panel([[stud(t,*level) for t in angles] for level in
                    [(.009,-.002,.35),(.008,.002,.61),(.007,.005,.87),
                     (.005,.006,.98),(.0001,.007,1.)]])
        if cut.near:
            gold.panel([[stud(t,r,d,1.) for t in angles] for r,d in
                        ((.0076,.0046),(.0066,.0057))])


def _collar(cut,trim,gold):
    # Narrow upright band, turned back into the neck. Lower the front
    # corner and leave the chin clear between the ends.
    n = cut.neck
    steps=72 if cut.near else 28
    def point(t,f,dr=0.,value=1.):
        c = cos(t)
        rx = .098-.012*f+dr
        rz = .104-.020*f+dr
        y = n-.017+.066*f - .020*max(c,0.)**3
        z = -.024 + rz*c
        return (rx*sin(t),y,z),{4:.55,5:.45},value
    def angle(t,f):
        edge=.012+.084*_smooth((f-.36)/.72)
        return edge+t*(2*pi-2*edge)
    def row(f,lift,value):
        return [point(angle(t,f),f,lift,value) for t in np.linspace(0.,1.,steps+1)]
    trim.panel([row(*q) for q in [(-.02,-.025,.5),(.17,-.014,.77),(.35,.002,.92),
                                  (.75,.002,.91),(.91,.001,.91),(1.,0.,1.),(1.026,-.004,.86),
                                  (1.,-.011,.64),(.73,-.021,.43),(.25,-.028,.24)]])
    for a,b in ((.422,.452),(.824,.882)):
        gold.panel([row(a,.0036,1.),row(b,.0036,1.)])
    if cut.near:
        for i in range(52):
            gold.panel([[point(angle((i+t)/52.,v),v+.051*t,.0038)
                         for t in (.15,.77)] for v in (.605,.646)])


def dress(joints,x,lod,mesh,arr,put,fabric,Piece):
    """Fit the headwear and the chapan on both levels of detail."""
    near = lod == 0
    cut = _Cut(joints, near)
    coat,skirt,cuffs,trim,gold,lapel,crown,cloth = [_Cloth(Piece(x)) for _ in range(8)]
    _headwear(crown,cloth,joints[6],near)
    cut.panels(coat,skirt)
    for side in (-1,1):
        _sleeve(cut,coat,cuffs,gold,side)
    _front(cut,lapel,trim,gold)
    _collar(cut,trim,gold)

    def put_pieces(name,pieces):
        mesh(name)['primitives']=[piece.mesh(put,fabric(color)) for piece,color in pieces]
    put_pieces('Hat',[(cloth,'f5eddb'),(crown,'133e30')])
    put_pieces('Coat',[(coat,'164637'),(trim,'103a2d')])
    put_pieces('CoatSkirt',[(skirt,'164637'),(lapel,'113b2e')])
    put_pieces('Sash',[(cuffs,'103a2d'),(gold,'c6a262')])
    for side, label in ((1,'BootLeft'),(-1,'BootRight')):
        boot = mesh(label)
        source = boot['primitives'][0]
        bottom = arr(source['attributes']['POSITION'])[:,1].min()
        shoe = Piece(x)
        _slip_on(shoe, joints, side, bottom, near)
        boot['primitives'] = [shoe.mesh(put,source['material'])]
