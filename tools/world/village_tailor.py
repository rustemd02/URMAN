"""Cut the cast's clothing in the original kit's bind pose, in metres.

The exported node names stay stable for the game's per-character overrides.
Coat holds sleeves and jacket, CoatSkirt/Skirt the hem and underlayer, Sash
the cuff and collar trims. Timur's chapan and footwear live in village_imam.
"""
import numpy as np


# shoulder, waist, chest, hip half-widths, front depth, hem above hip,
# cuff width, trouser cut, facing, style, hand length.
PATTERNS = {
    "Mansur":      (.202,.173,.193,.186,.137,-.122,.044,"regular","443327","field",.182),
    "Gulsina":     (.161,.159,.178,.204,.140,-.133,.041,"taper","573a2f","cardigan",.156),
    "Tamara":      (.196,.182,.199,.219,.156,-.077,.042,"regular","36546b","blazer",.170),
    "PhoneGuy":    (.202,.157,.182,.178,.126,-.041,.039,"taper","343d51","zip",.182),
    "TimurHazrat": (.189,.166,.183,.190,.134,-.159,.041,"straight","293430","stand",.180),
    "Alsu":        (.165,.128,.154,.177,.111, .084,.038,"wide","522831","bomber",.150),
    "Rinat":       (.209,.150,.196,.180,.134,-.072,.043,"straight","2f3c52","overshirt",.186),
    "Resident":    (.200,.171,.189,.185,.134,-.009,.041,"regular","343d36","shirt",.179),
    "Naila":       (.150,.130,.151,.172,.118, .004,.036,"straight","946f41","knit",.151),
}


def _unit(a):
    return a / np.maximum(np.linalg.norm(a, axis=-1, keepdims=True), 1e-10)


class _Piece:
    def __init__(self, x):
        self.x = x
        self.v = []
        self.f = []
        self.joints = []
        self.weights = []
        self.uv = []
        self.seams = []

    def panel(self, rows, circular=False, invert=False):
        # The weft follows each pattern section, the warp follows its length
        # (including a horizontal sleeve). Keep the grain straight on tapers.
        if circular:
            # Put the texture join behind the leg. Duplicate it so the last
            # triangles never interpolate back across an entire repeat.
            k = len(rows[0]) // 2
            rows = [list(row[k:]) + list(row[:k + 1]) for row in rows]
        p = np.asarray([[v for v, _ in row] for row in rows], dtype=float)
        height, width = p.shape[:2]
        base = len(self.v)
        sections = np.linalg.norm(np.diff(p, axis=1), axis=2)
        u = np.r_[0., sections.mean(axis=0).cumsum()]
        u -= u[-1] * .5
        v = np.r_[0., np.linalg.norm(np.diff(p, axis=0), axis=2).mean(axis=1).cumsum()]
        for i, row in enumerate(rows):
            if circular or np.linalg.norm(p[i, 0] - p[i, -1]) < 1e-7:
                self.seams.append((len(self.v), len(self.v) + width - 1))
            for j, (pos, bones) in enumerate(row):
                self.v.append(pos)
                bones = sorted(bones.items(), key=lambda pair: -pair[1])[:4]
                bones += [(0, 0.)] * (4 - len(bones))
                self.joints.append([bone for bone, _ in bones])
                self.weights.append([weight for _, weight in bones])
                self.uv.append([u[j], v[i]])
        for i in range(height - 1):
            for j in range(width - 1):
                a = base + i * width + j
                b = a + 1
                for face in ((a, b, a + width), (b, b + width, a + width)):
                    self.f.append(face[::-1] if invert else face)

    def mesh(self, put, material):
        v = np.asarray(self.v, float)
        v[:, 0] += self.x
        f = np.array(self.f)
        a, b, c = v[f].transpose(1, 0, 2)
        n = np.zeros_like(v)
        cross = np.cross(b - a, c - a)
        valid = np.linalg.norm(cross, axis=1) > 1e-11
        f, cross = f[valid], _unit(cross[valid])
        for i in range(3):
            np.add.at(n, f[:, i], cross)
        for left, right in self.seams:
            n[left] = n[right] = n[left] + n[right]
        if len(v) > 65535:
            raise ValueError("Garment exceeds the 16-bit index budget")
        # Crevice shadow stays fixed to the cloth even when the elbow
        # turns. Work on unit-length edges so a long hem has the same
        # response as a tightly sampled seam. Average the two UV borders.
        normals = _unit(n)
        total = np.zeros(len(v))
        degree = np.zeros(len(v))
        for i in range(3):
            start,end = f[:,i],f[:,(i+1)%3]
            direction = _unit(v[end]-v[start])
            for a,ray in ((start,direction),(end,-direction)):
                np.add.at(total,a,np.einsum("ij,ij->i",ray,normals[a]))
                np.add.at(degree,a,1)
        for left,right in self.seams:
            total[left] = total[right] = total[left]+total[right]
            degree[left] = degree[right] = degree[left]+degree[right]
        valley = total/np.maximum(1,degree)
        shade = 1.-np.clip((valley+.025)*1.57,0,.47)
        weights = np.array(self.weights)
        weights /= weights.sum(axis=1, keepdims=True)
        return dict(material=material,
                    indices=put(f.astype(np.uint16).reshape(-1,1)),
                    attributes=dict(POSITION=put(v.astype(np.float32)),
                                    NORMAL=put(normals.astype(np.float32)),
                                    COLOR_0=put(np.repeat(shade[:,None],3,1).astype(np.float32)),
                                    TEXCOORD_0=put(np.array(self.uv,np.float32)),
                                    JOINTS_0=put(np.array(self.joints,np.uint8)),
                                    WEIGHTS_0=put(weights.astype(np.float32))))


def _mix(a,b,fraction):
    t = float(np.clip(fraction,0,1))
    return {a:1-t,b:t}


def _spine(y, joints):
    h = joints[1:6,1]
    i = int(np.clip(np.searchsorted(h,y)-1,0,3))
    return _mix(i+1,i+2,(y-h[i])/(h[i+1]-h[i]))


def _arms(coat, cuffs, joints, count, cuff, style):
    # Upper arm, elbow and forearm radii, length of the separate cuff,
    # and depth of compression folds. Dimensions are in the bind pose.
    upper, elbow_r, forearm, band, crease = {
        "field":     (.075, .062, .059, .050, .003),
        "cardigan":  (.067, .055, .052, .057, .003),
        "blazer":    (.072, .057, .053, .031, .002),
        "zip":       (.073, .060, .056, .032, .004),
        "suede":     (.056, .045, .042, .042, .003),
        "bomber":    (.068, .057, .054, .047, .004),
        "overshirt": (.075, .060, .057, .059, .003),
        "knit":      (.066, .053, .050, .051, .003),
        "clinic":    (.066, .054, .052, .024, .002),
    }.get(style, (.076, .061, .055, .041, .004))
    angles = np.arange(count)*2*np.pi/count
    gathered = style in ("bomber","zip","overshirt")
    for side,arm in ((1,8),(-1,32)):
        shoulder,elbow,wrist = joints[arm:arm+3]
        # Along-arm distances keep the sleeve and cuff overlapped even on
        # Tamara's long forearm. The cuff rolls inside the existing wrist.
        length = np.linalg.norm(wrist-elbow)
        end = 2-(band-.009)/length
        rows = []
        sections = [(-.40,.024),(-.28,upper*.69),(-.135,upper*.92),
                    (-.032,upper),(.07,upper*1.025),(.23,upper),
                    (.49,upper*.94),(.74,elbow_r*1.09),(.89,elbow_r*1.02),
                    (.97,elbow_r),(1.04,elbow_r+.45*crease),(1.12,forearm),
                    (1.21,forearm+.002),(1.45,forearm),
                    (end-.19,forearm*.94),(end-.094,forearm*(1.025 if gathered else .91)),
                    (end-.051,forearm*(.98 if gathered else .88)),(end,cuff*.94)]
        if count>=12:
            sections = [(f,r) for i,(f0,r0) in enumerate(sections[:-1])
                        for f1,r1 in [sections[i+1]]
                        for f,r in [(f0,r0),((f0+f1)/2,(r0+r1)/2)]] + [sections[-1]]
        for f,r in sections:
            centre = shoulder+(elbow-shoulder)*f if f<1 else elbow+(wrist-elbow)*(f-1)
            if f<.27:
                # The cap starts inside the yoke. Let the clavicle carry
                # its crown instead of pulling the entire cap down the arm.
                roll = np.clip((f+.20)/.41,0,1)
                attach = np.clip((f+.40)/.38,0,1)
                skin = {4:(1-roll)*(1-attach),arm-1:(1-roll)*attach,arm:roll}
            else:
                skin = _mix(arm,arm+1,(f-.71)/.58)
            # Sleeve head to upper arm, then a soft hollow above the
            # cuff. The inside of the elbow gathers more than the back.
            r *= np.interp(f,[-.4,.07,.45,.82,1.,1.24,1.52,end],[1.,1.,.945,.902,.958,.964,.898,1.])
            row = []
            for t in angles:
                fold = crease*np.sin(3*t+f*20)*np.exp(-((f-1.08)/.21)**2)
                fold += .0028*np.sin(5*t+f*5+side)*np.exp(-((f-.52)/.36)**2)
                fold += .0035*np.cos(2*t+f*33+side)*np.exp(-((f-1.27)/.17)**2)
                inner = .5+.5*np.sin(t)
                fold += 1.65*crease*np.cos(42*(f-1)+3*np.cos(t)+.3*side)*inner*np.exp(-((f-1)/.25)**2)
                fold += crease*np.sin(38*f-3*np.sin(t)+side)*np.exp(-((f-end+.133)/.154)**2)
                if gathered:
                    fold += crease*np.cos(5*t+side)*np.exp(-((f-end+.083)/.054)**2)
                cap = np.clip((.31-f)/.55,0,1)
                fold += .0028*np.cos(2*t+f*35)*np.exp(-((f-.91)/.25)**2)
                offset = [-.006*np.cos(t)*side*cap,(r+fold)*np.cos(t)-.041*cap,
                          (1.07*r+fold)*np.sin(t)+.012*cap]
                row.append((centre+offset,skin))
            rows.append(row)
        if count<12:
            rows = [rows[i] for i in (0,2,4,6,7,9,10,12,13,15,17)]
        coat.panel(rows,circular=True,invert=side<0)

        def wrist_ring(dx,r):
            centre = wrist + (wrist-elbow)*(dx/length)
            skin = _mix(arm+1,arm+2,(dx+.029)/.072)
            return [(centre+[0,cuff*r*np.cos(t),cuff*r*np.sin(t)],skin) for t in angles]

        # A pressed shirt cuff rolls over the outside. A knitted welt
        # contracts towards the hand and is bound on the inside edge.
        pressed = style in ("field","overshirt","blazer")
        cuff_rows = [(-band,.94),(-band+.004,1.14),(-band+.011,1.095),
                     (-.009,1.09 if pressed else .96),(.001,1.02 if pressed else .94),
                     (.005,.78),(.002,.58)]
        cuffs.panel([wrist_ring(dx,r) for dx,r in cuff_rows],circular=True,invert=side<0)
        if style in ("bomber","knit","zip","suede") and count>=12:
            rows = []
            for f,extra in ((.63,-.012),(.58,.035),(.42,.035),(.37,-.012)):
                dx = -band*f
                base = np.interp(dx,[-band+.011,-.009],[1.095,.96])
                rows.append(wrist_ring(dx,base+extra))
            coat.panel(rows,circular=True,invert=side<0)


def _legs(piece, stitch, joints, count, cut, hip_width, hem, leggings=False):
    # High waist and a continuous seat across both legs. The cuffs break
    # on the uppers of the shoes, with a second turn of fabric inside.
    waist = joints[1,1]
    wide = cut=="wide"
    belt = waist+(.115 if wide or cut=="slim" else .071)
    def pelvis(t,y,rx,rz):
        leg = 55 if np.sin(t)>0 else 60
        # Blend each side of the seat over most of the thigh root.
        # A narrow front/back falloff keeps the central seam stationary
        # while allowing the outer panel to follow the walking leg.
        influence = min(1.,abs(np.sin(t))*2.45)
        w = np.clip((waist+.025-y)/.163,0,.88)*influence*(2-influence)
        if cut=="slim":
            tuck = np.clip((y-waist+.005)/.096,0.,1.)
            rx -= .021*tuck
            rz -= .020*tuck
        return ((rx*np.sin(t),y,-.030+rz*np.cos(t)),{1:1-w,leg:w})

    # Each trouser leg meets one half of the same high waist. Join along
    # a shared inseam from front to back, with pelvis-only weights there.
    gusset = max(2, count//6)
    arch = np.linspace(0, np.pi, count-2*gusset+1)
    for side,thigh in ((1,55),(-1,60)):
        angles = side * (np.arange(count)*2*np.pi/count-np.pi*.5)
        hip,knee,ankle = joints[thigh:thigh+3]
        k = knee[1]
        cuff = {"slim":.049,"wide":.082,"straight":.073,"regular":.070,"taper":.062,"tucked":.050}[cut]
        # A low trainer ends only 13 mm above the male ankle pivot. Carry
        # the denim past it so toe-off never exposes a gap to the foot.
        low = ankle[1]+(.004 if wide else -.006 if cut in ("straight","taper") else .025)
        if cut=="slim":
            base = [(.354,.045),(.382,.053),(.419,.052),(.441,.055),(.454,.059)]
        elif cut=="tucked":
            base = [(.329,.045),(.454,.061),(.493,.065)]
        else:
            base = [(low+.013,cuff*.86),(low,cuff),(low+.021,cuff*1.01),
                    (low+.042,cuff*.97),(low+.063,cuff*1.01),
                    (low+.091,cuff*.955),((low+k)*.5,cuff*1.06),(k-.128,max(.074,cuff*1.04))]
        mid = .057 if cut=="slim" else max(cuff,.069)
        if leggings:
            base = [(y, r * .88) for y, r in base]
            mid = .057
        rows = []
        for y,r in base+[(k-.059,mid*.97),(k-.027,mid*1.025),(k,mid),
                          (k+.036,mid*1.04),(k+.072,mid*1.02),
                          (k+.16,max(cuff,.081)),(waist-.192,.088),(waist-.140,.092)]:
            if cut=="slim":
                r=np.interp(y,[.354,.41,k-.058,k-.029,k,k+.062,k+.138,waist-.14],
                            [.045,.053,.054,.058,.057,.063,.078,.087])
            if leggings and y > k + .08:
                break
            bend = np.clip((y-k+.074)/.148,0,1)
            sit = np.clip((y-waist+.224)/.38,0,.24)
            close = np.clip((y-k)/(waist-k),0,1)
            # Keep each thigh over its own knee. Transition to the actual
            # half-seat at the crotch instead of pinching both legs together.
            x = np.interp(y,[ankle[1],k,waist-.14],[ankle[0],knee[0],side*hip_width*.49])
            z = np.interp(y,[ankle[1],k,hip[1]],[ankle[2],knee[2],hip[2]])
            row = []
            for t in angles:
                fold = .0035*np.cos(3*t+y*45)*np.exp(-((y-k)/.108)**2)
                crease = .002*np.cos(4*t)*(1-close)
                # Give each knee a small bias towards the outer seam. The
                # washed fold breaks over the shoe instead of a straight tube.
                ankle_fold = np.exp(-((y-low-.061)/.047)**2)
                fold += .0048 * np.cos(3*t+side+y*76) * ankle_fold
                fold += .0032*np.sin(t*2-y*73)*np.exp(-((y-k-.009)/.074)**2)
                calf = .009*np.exp(-((y-k+.145)/.101)**2)
                # Roll the inseam inwards and let the thigh ease into
                # the seat, continuing the pelvis weights over the fold.
                inside = max(0.,-side*np.sin(t))
                lock = sit*(1+1.50*inside**3)
                skin = {thigh+1:1-bend,thigh:bend*(1-lock),1:bend*lock}
                hip_blend = np.clip((y-waist+.242)/.105,0,1)
                z0 = z + (-.032-z)*hip_blend
                row.append(((x+(r+fold)*np.sin(t),y+fold,
                             z0-calf+(r+.009+calf+crease+fold)*np.cos(t)),skin))
            rows.append(row)
        if not leggings:
            join = [pelvis(side*t,waist-.092,hip_width*.992,.106) for t in arch]
            def bridge(t):
                return ((0.,waist-.092-.021*(1-t*t),-.030+.106*t),{1:1.})
            saddle = ([bridge(i/gusset) for i in range(gusset)] + join +
                      [bridge(-i/gusset) for i in range(gusset-1,0,-1)])
            if count>=16:
                def between(lo,hi):
                    a,skin_a=lo
                    b,skin_b=hi
                    mid=(np.array(a)+np.array(b))*.5
                    mid[2]+=.0025*np.sign(mid[2]+.031)
                    return mid,{k:.5*(skin_a.get(k,0)+skin_b.get(k,0)) for k in skin_a.keys()|skin_b.keys()}
                rows.append([between(a,b) for a,b in zip(rows[-1],saddle)])
            rows.append(saddle)
            seat = [join]
            for y,rx,rz in ((waist-.056,hip_width,.116),(waist-.008,hip_width,.123),
                            (waist+.023,hip_width*.96,.123),(belt-.036,hip_width*.895,.118),
                            (belt,hip_width*.84,.111)):
                seat.append([pelvis(side*t,y,rx,rz) for t in arch])
            upper_start=len(piece.v)
            piece.panel(seat,invert=side<0)
            lower_start=len(piece.v)+(len(rows)-1)*(count+1)
            for i in range(len(arch)):
                j=(i+gusset-count//2)%count
                piece.seams.append((upper_start+i,lower_start+j))
        piece.panel(rows,circular=True,invert=side<0)

    if leggings:
        return
    angles = np.arange(count)*2*np.pi/count
    if hem>waist+.015:
        # Distinct topstitched waistband with a turned-in top.
        rows = []
        for dy,r,depth in ((-.036,.905,.122),(-.032,.918,.124),(0,.865,.116),(.004,.80,.106)):
            rows.append([pelvis(t,belt+dy,hip_width*r,depth) for t in angles])
        stitch.panel(rows,circular=True)
        if count < 12:
            return
        # Work the zip fly, diagonal pocket edges and belt loops over the
        # actual seat section. They follow the hips during the stride.
        def seam(angle, y, lift):
            inset=np.interp(y,[waist-.097,waist-.056,waist-.008,waist+.023,belt-.036,belt],
                            [.987,1.,1.,.96,.918,.865])
            depth=np.interp(y,[waist-.097,waist-.056,waist-.008,waist+.023,belt-.036,belt],
                            [.108,.118,.123,.123,.124,.116])
            return pelvis(angle,y,hip_width*inset+lift,depth+lift)
        for side in (-1,1):
            rows=[]
            for u in np.linspace(0,1,13):
                angle=side*(.56+.71*u)
                rows.append([seam(angle+q, belt-.035-.088*u,.0032)
                             for q in (-.023,.023)])
            stitch.panel(rows)
            stitch.panel([[seam(side*.38+q,y,.0045) for q in (-.042,.042)]
                          for y in np.linspace(belt-.044,belt+.001,5)])
        stitch.panel([[seam(q,y,.003) for q in (-.022,.022)]
                      for y in np.linspace(waist-.064,belt-.034,18)])


def _day_dress(dress, border, joints, count):
    # Gulsina wears a soft day dress under her open cardigan. A generous
    # skirt carries both thighs, then bends around the knees when she sits.
    hip, knee = joints[1,1], joints[56,1]
    end = knee - .095
    angles = np.arange(count) * (2*np.pi / count)
    def row(y, inset=0):
        rise = np.clip((hip-y)/.42, 0., 1.)
        width = np.interp(y,[end, knee+.08, hip-.12, hip+.04],[.262,.240,.207,.171])
        depth = np.interp(y,[end, knee+.12, hip-.1, hip+.04],[.166,.164,.149,.124])
        thigh = np.clip((hip+.015-y)/.23,0,1)
        shin = np.clip((knee+.067-y)/.135,0,1)
        result = []
        for t in angles:
            x, z = np.sin(t), np.cos(t)
            fullness = rise*(.010*np.cos(8*t+.44) + .005*np.cos(13*t))
            offset = inset + fullness
            # Keep each side with its own leg, sharing the centre folds.
            right = np.clip(.5+1.6*x, 0, 1)
            w = {1:1-thigh}
            for leg, mix in ((55,right), (60,1-right)):
                w[leg] = thigh * mix * (1-shin)
                w[leg+1] = thigh * mix * shin
            pos = ((width+offset)*x, y+.005*rise*np.cos(5*t),
                   -.033+(depth+offset)*z)
            result.append((pos,w))
        return result

    dress.panel([row(end+.019,-.009), row(end,-.003), row(end+.003),
                 row(end+.029), row(knee-.018), row(knee+.04), row(knee+.10),
                 row(hip-.185), row(hip-.122), row(hip-.068), row(hip+.045)], circular=True)
    border.panel([row(end+.017,.002), row(end+.024,.002)], circular=True)


def _shoe(upper, sole, joints, side, bottom, sneaker, count, style=None):
    # All measurements are relative to the original sole and ankle. The two
    # roll pivots are shared with village_motion._foot, in unscaled metres.
    foot = 57 if side == 1 else 62
    x, ankle, z = joints[foot]
    scale = np.clip((joints[foot+1, 2]-z)/.14, .91, 1.09)
    near = count >= 24
    work = style in ("field", "shirt") or (style is None and not sneaker)
    width = 1.035 if work else .94 if style in ("bomber", "cardigan", "knit") else 1.
    thickness = .018 if sneaker else .023 if work else .021
    collar = ankle-bottom + (.027 if sneaker else .075 if work else .059)
    angles = np.arange(count)*2*np.pi/count

    def vertex(p):
        # The outsole follows the foot rigidly. Only the throat and shaft
        # yield to the calf, under the trouser cuff, during the toe roll.
        return p, _mix(foot, foot-1, (p[1]-ankle+.022)/(.045 if sneaker else .072))

    def contour(y, half, heel, toe, last=1., notch=0.):
        # A broader ball, flatter medial edge and a toe biased towards the
        # big toe. Fade the asymmetry out into the round ankle opening.
        row = []
        for t in angles:
            s, c = np.sin(t), np.cos(t)
            u = .5 + .5*np.sign(c)*abs(c)**(.95-.21*last)
            dz = (heel + (toe-heel)*u)*scale
            arch = np.exp(-((u-.39)/.17)**2)
            profile = 1 + last*(.095*c - (.07+.12*max(0., -side*s))*arch)
            dx = half * width * profile * np.sign(s)*abs(s)**(.98-.29*last)
            dx -= side*.008*last*u**3
            # Carry both edges of the welt around the same toe spring.
            lift = .42*max(0., dz-.19) + .16*max(0., -.054-dz)
            row.append(np.array([x+dx, bottom+y+lift-notch*s*s, z+dz]))
        return row

    def shell(piece, rows):
        piece.panel([[vertex(p) for p in row] for row in rows], circular=True)

    def close_ring(piece, first, centre, down=False):
        # A single centre closes the flat bed without a zero-radius ring.
        apex = len(piece.v)
        piece.panel([[vertex(centre)]])
        for i in range(count):
            # Circular panels duplicate their last vertex for the UV seam.
            face = (apex, first+i, first+i+1)
            piece.f.append(face[::-1] if down else face)

    tread = contour(0., .053, -.066, .198)
    edge = [tread, contour(.003, .056, -.069, .201)]
    if near:
        # A small recessed joint separates the sole from the stitched lip.
        edge += [contour(thickness-.005, .056, -.069, .201),
                 contour(thickness-.004, .055, -.068, .200)]
    edge += [contour(thickness-.002, .057, -.070, .202),
             contour(thickness, .056, -.069, .201),
             contour(thickness, .051, -.063, .193)]
    first = len(sole.v)
    shell(sole, edge if near else [edge[0],edge[-2],edge[-1]])
    close_ring(sole, first, (x, bottom, z+.061*scale), down=True)

    # Last, vamp, instep, padded quarter and turned-in lining. Build the
    # trim from this same surface so it stays seated on every shoe size.
    top = [
        contour(thickness-.002, .053, -.066, .197),
        contour(.036, .054, -.067, .198),
        contour(.049, .053, -.066, .186),
        contour(.056, .051, -.064, .163),
        contour(.064, .049, -.062, .135, .88),
        contour(.076, .048, -.061, .110, .64),
        contour(.092, .047, -.059, .088, .38),
        contour(.108, .046, -.057, .070, .15),
        contour(collar-.012, .047, -.054, .058, 0., .008),
        contour(collar, .046, -.052, .054, 0., .008),
        contour(collar+.002, .040, -.047, .049, 0., .008),
        contour(collar-.002, .035, -.041, .043, 0., .008),
        contour(collar-.031, .033, -.039, .041, 0.)]
    shell(upper, top if near else [top[i] for i in (0,1,2,4,6,9,12)])
    close_ring(upper, len(upper.v)-(count+1), (x, bottom+collar-.042, z))

    def surface(level, angle):
        # Interpolate along the exported rings, wrapping across the toe.
        i = int(level)
        j = angle*count/(2*np.pi)
        k = int(np.floor(j))
        def on_ring(row):
            a, b = row[k%count], row[(k+1)%count]
            return a + (b-a)*(j-k)
        lo, hi = on_ring(top[i]), on_ring(top[i+1])
        return lo + (hi-lo)*(level-i)

    def frame(level, angle):
        u = _unit(surface(level, angle+.025)-surface(level, angle-.025))
        v = surface(level+.04, angle)-surface(level-.04, angle)
        n = _unit(np.cross(u, v))
        return u, np.cross(n, u), n

    def fitted(level, angle, lift):
        return vertex(surface(level, angle) + frame(level, angle)[2]*lift)

    # The sole, toe spring and quarter carry the silhouette from 14 m.
    # No extra eyelets, laces or stacked layers at sub-pixel scale.
    if not near:
        return
    # The tongue is tucked under two raised facings.
    arc = np.linspace(-.46, .46, 9)
    upper.panel([[fitted(h, a, .0034-.002*(a/.46)**2) for a in arc]
                 for h in (3.15, 4., 5., 6., 7., 7.72)])
    for hand in (-1, 1):
        facing = sorted(hand*a for a in (.32, .39, .53, .62))
        upper.panel([[fitted(h, a, .004 if .36 < abs(a) < .57 else .0008)
                      for a in facing] for h in (3.25, 4., 5., 6., 7., 7.48)])
    # Counter stitched round the back of the heel.
    sole.panel([[fitted(h, a, .0013) for a in np.linspace(np.pi-1., np.pi+1., 11)]
                for h in (5.35, 5.55)])
    # Contrast toe bumper on trainers, stitched toe on boots.
    arc = np.linspace(-.92, .92, 13)
    band = (.25, 1., 2., 2.62) if sneaker else (2.49, 2.60)
    sole.panel([[fitted(h, a, .0017) for a in arc] for h in band])

    pairs = 5 if work or style == "zip" else 4
    levels = np.linspace(3.64, 7.08, pairs)
    for h in levels:
        for a in (-.46, .46):
            p = surface(h, a)
            u, v, n = frame(h, a)
            # Rolled rim, open centre and recessed inner edge.
            sole.panel([[vertex(p + n*lift + r*(u*np.cos(t)+v*np.sin(t)))
                         for t in np.arange(8)*np.pi/4]
                        for r,lift in ((.0047,.004),(.0024,.0055),(.0024,.0028))], circular=True)

    for i, h in enumerate(levels):
        # Start with a flat bridge across the lowest eyelets. Alternate the
        # height of the crossing tapes so they pass over and under each other.
        for hand in ((1,) if i == 0 else (-1, 1)):
            tape = []
            for margin in (-.0022, .0022):
                row = []
                for f in np.linspace(0., 1., 9):
                    w = f if hand > 0 else 1-f
                    level = h if i == 0 else levels[i-1]*(1-w) + h*w
                    a = .46*(2*f-1)
                    _, v, n = frame(level, a)
                    lift = .0046 + (.0028+.0012*hand)*np.sin(np.pi*f)
                    row.append(vertex(surface(level, a) + n*lift + v*margin))
                tape.append(row)
            sole.panel(tape)


def _hands(mesh, joints, x, length, arr, put):
    # Body also contains the old portrait in LOD1. Work strictly beyond
    # the forearm, fixing the wrist in place for hand-held props.
    for p in mesh["primitives"]:
        attr = p["attributes"]
        v = arr(attr["POSITION"]).astype(float)
        for hand,side in ((10,1),(34,-1)):
            wrist = joints[hand]+[x,0,0]
            # Two donors include an extra 15 cm of bare forearm. Terminate
            # it inside the cuff before it can poke through a bending sleeve.
            faces = arr(p["indices"]).reshape(-1,3)
            distance = (v[faces,0]-wrist[0])*side
            keep = (distance.min(axis=1)>-.045) | (distance.max(axis=1)<-.22)
            p["indices"] = put(faces[keep].flatten())
            m = (v[:,0]-wrist[0])*side>-.055
            fingers = v[m]-wrist
            if not len(fingers):
                continue
            ratio = np.clip(length/max(abs(fingers[:,0])),.63,.93)
            fingers *= [ratio,.77,.77]
            v[m] = fingers+wrist
        attr["POSITION"] = put(v.astype(np.float32))


def _bodice(coat, lower, facing, rib, inner, joints, count, pattern):
    shoulder,waist,chest,seat,depth,crop,_,_,_,style,_ = pattern
    hip,neck = joints[1,1],joints[5,1]
    neck_z = joints[5,2]
    hem = hip+crop
    near = count>=24
    # Fitted sections in metres. Take out the waist darts for a work shirt,
    # keep a straight field coat, and gather the bomber into its shorter welt.
    ease = {"overshirt":.035,"zip":.028,"field":.023,"blazer":.005}.get(style,.014)
    levels = [(hem,seat+.012,depth+.038),
              (hip+.036,seat+.007,depth+.021),
              (hip+.120,waist+ease,depth+.010),
              (hip+.211,waist+ease+.004,depth+.013),
              (neck-.210,chest,depth+.019),
              (neck-.152,chest+.004,depth+.018),
              (neck-.105,shoulder+.008,depth+.005),
              (neck-.060,shoulder+.018,depth-.009),
              (neck-.023,shoulder*.95,depth-.018),
              (neck+.002,.110,.093),(neck+.012,.077,.077)]
    if style=="bomber":
        levels = [(hem,.161,.132),(hem+.042,.164,.135),(hem+.077,.190,.151),
                  (neck-.210,.190,.154),(neck-.142,.196,.151),
                  (neck-.087,.196,.147),(neck-.041,.178,.134),
                  (neck-.012,.135,.116),(neck+.002,.102,.091),(neck+.012,.082,.084)]
    samples = np.asarray(levels)
    # Half of the front opening at hem, waist, chest, break, collar and nape.
    breaks = (hem, max(hip+.120,hem+.062),neck-.210,neck-.117,neck-.050,neck+.012)
    gaps = {
        "field":     (.006, .001, .002, .042, .057, .028),
        "cardigan":  (.046, .003, .016, .053, .067, .042),
        "blazer":    (.028, .002, .004, .052, .073, .045),
        "bomber":    (.054, .061, .067, .068, .059, .037),
        "overshirt": (.061, .048, .052, .066, .073, .043),
        "knit":      (.000, .000, .000, .014, .042, .038),
        "zip":       (.000, .000, .000, .000, .009, .032),
        "clinic":    (.012, .000, .000, .010, .037, .034),
    }.get(style, (0.,)*6)

    def radius(y):
        return np.interp(y,samples[:,0],samples[:,1])

    def edge(y):
        return np.arcsin(np.interp(y,breaks,gaps)/radius(y))

    def point(t,y,offset=0):
        rx,rz = radius(y),np.interp(y,samples[:,0],samples[:,2])
        x,z = np.sin(t),np.cos(t)
        centre = np.interp(y,[hip,hip+.2,neck-.16,neck],[-.029,-.012,-.018,neck_z])
        # Suppress the gathers at the opening. The flap, pockets and their
        # edge bindings use this same surface and the same skin weights.
        ease = .004*np.cos(5*t+y*19)*np.exp(-((y-hem-.055)/.105)**2)
        ease += .004*np.sin(56*y+2.7*x)*np.exp(-((y-hip-.146)/.122)**2)*x*x
        ease += .0028*np.sin(16*t+y*5)*np.exp(-((y-neck+.17)/.112)**2)
        # Oblique pull lines from the armholes converge at the fasteners.
        dart = (y-hip-.126)-.107*abs(x)-.038*x
        ease += .0054*np.sin(74*dart)*np.exp(-(dart/.131)**2)*abs(x)
        ease += .0048*np.sin(47*y+4*x+z)*np.exp(-((y-neck+.257)/.14)**2)
        rx -= (.019 if style in ("knit","cardigan","blazer","zip") else .012)*np.exp(-((y-hip-.121)/.106)**2)
        if style in ("knit","cardigan","blazer","clinic"):
            rz += (.011*z-.012)*np.exp(-((y-neck+.183)/.106)**2)
            centre += .012*np.exp(-((y-neck+.195)/.087)**2)
        else:
            rz -= .009*np.exp(-((y-hip-.185)/.168)**2)
        if style in ("zip","bomber"):
            ease += .004*np.sin(8*t)*abs(x)*np.exp(-((y-hem-.082)/.052)**2)
        rise = .038*x*x*np.clip(1-(y-hem)/.154,0,1) if style=="overshirt" else 0
        drop = .017*x*x*np.clip((y-neck+.15)/.1,0,1)*np.clip((rx-.077)/.09,0,1)
        pos = ((rx+offset+ease)*x,y+rise-drop,centre+(rz+offset+ease)*z)
        skin = _spine(y,joints)
        if y < hip:
            w = np.clip((hip-y)/.35,0,.4)*abs(x)
            skin = {1:1-w,55 if x>0 else 60:w}
        return pos,skin

    def ring(y,offset=0):
        return [point(t,y,offset) for t in np.linspace(edge(y),2*np.pi-edge(y),count+1)]

    band = {"bomber":.045,"knit":.050,"cardigan":.034,"zip":.030}.get(style,.015)
    seam = hem+band+.005
    # Use the same vertices on either side of the hem seam, even where an
    # open jacket meets a ribbed welt at a different angle on each row.
    bottom = rib if style in ("knit","bomber","cardigan") else lower
    lower.panel([ring(hem+.011,-.014),ring(hem+.006,-.013),ring(hem)])
    bottom.panel([ring(hem),ring(hem+.005,.002),ring(hem+band,.001),ring(seam)])
    heights = sorted({seam,*[y for y,_,_ in levels if y>seam+.003],
                      *[y for y in breaks[1:-1] if y>seam+.003]})
    if style == "field":
        heights = sorted(set(heights + [hip+dy for dy in (-.059, -.013, .074, .146, .178)]))
    if near:
        heights = sorted(heights + [float(y) for a,b in zip(heights,heights[1:])
                         for y in np.linspace(a,b,int(np.ceil((b-a)/.021))+1)[1:-1]])
    coat.panel([ring(y) for y in heights])
    # Turn the yoke into the shirt rather than leaving an open top behind
    # a loose collar. Its final edge is inside the inner neck ring.
    coat.panel([ring(neck+.012),ring(neck+.008,-.035)])
    if any(gaps):
        # The underlayer tucks under the trouser/dress waist even on the
        # cropped jacket. The neck turns in under the moving portrait.
        angles = np.arange(count)*2*np.pi/count
        if style=="cardigan":
            # Share the dress waist in _day_dress. Its last ring moves
            # with the pelvis, so the join survives a seated posture.
            rows = [[(((.171-inset)*np.sin(t),hip+dy,-.033+(.124-inset)*np.cos(t)),
                      {1:1.}) for t in angles] for dy,inset in ((.027,.007),(.045,0))]
        elif style=="bomber":
            # The shirt turns behind the jeans waistband, with room for
            # the coarse belt polygon as well as the near trouser seams.
            rows = [[point(t,hip+dy,inset) for t in angles]
                    for dy,inset in ((.043,-.043),(.113,-.037),(.125,-.024))]
        else:
            rows = [[point(t,min(hip+.027,hem+.018),-.021) for t in angles]]
        lining_heights = (hip+.184,neck-.210,neck-.152,neck-.105,neck-.060,neck-.023,neck+.002)
        if style != "bomber":
            lining_heights = (hip+.112,)+lining_heights
        rows += [[point(t,y,-.021) for t in angles] for y in lining_heights]
        rows.append([point(t,neck+.012,-.036) for t in angles])
        inner.panel(rows,circular=True)

    def fastener(y,t,depth,r=.008):
        if not near:
            return
        rows = []
        for size,lift in ((r*.84,depth-.003),(r,depth),(r*.79,depth+.003),(.0006,depth+.004)):
            rows.append([point(t+size*np.cos(a)/radius(y),y+size*np.sin(a),lift)
                         for a in np.arange(8)*np.pi/4])
        inner.panel(rows,circular=True)

    def pocket(side,centre,span,y,h,flap):
        # Rounded stitched bottom, room at the middle for a hand, folded
        # lip. A pocket bag uses the coat fabric, not a flat dark decal.
        steps = np.linspace(-1,1,7 if near else 5)
        rows = []
        for f,width,lift in ((0,.78,-.001),(.077,.97,.007),(.21,1,.010),
                             (.70,1,.013),(.96,1,.012),(1,1,.006)):
            rows.append([point(side*(centre+u*span*width), y+f*h+.006*u*u,
                               lift-(lift+.002)*abs(u)**4) for u in steps])
        coat.panel(rows,invert=side<0)
        rows = []
        for rise,lift in ((-.031,.017),(-.025,.021),(.005,.017),(.010,-.002)):
            rows.append([point(side*(centre+u*span*1.03),
                               y+h+rise+(.013*abs(u) if flap else .006*u*u),
                               lift-.007*u*u) for u in steps])
        facing.panel(rows,invert=side<0)
        if flap:
            fastener(y+h-.014,side*centre,.022)

    def welt(side,angle,y,h,slant):
        rows = []
        for f in np.linspace(0,1,7 if near else 4):
            t = angle+slant*f
            rows.append([point(side*(t+q),y+f*h,lift) for q,lift in
                         ((-.065,.001),(-.048,.009),(.049,.009),(.065,.001))])
        facing.panel(rows,invert=side<0)

    if style=="field":
        for side in (-1,1):
            pocket(side,.638,.313,hem+.072,.146,False)
            if side==1:
                pocket(side,.596,.219,neck-.301,.105,True)
            # Keep the side opening flush when the coat folds onto a bench.
            welt(side,1.22,hem+.039,.122,-.24)
    elif style=="clinic":
        for side in (-1,1):
            pocket(side,.64,.348,hem+.039,.122,False)
        pocket(1,.54,.265,neck-.281,.097,False)
        # A pair of pen clips caught over the top of the breast pocket.
        if near:
            for t in (.454, .580):
                inner.panel([[point(t+a,neck+dy,lift) for a in (-.021,.021)]
                             for dy,lift in ((-.230,.019),(-.227,.023),(-.170,.023),
                                             (-.167,.018),(-.172,.006))])
    elif style=="cardigan":
        for side in (-1,1):
            pocket(side,.70,.310,hem+.055,.143,False)
    elif style in ("overshirt","shirt"):
        pocket(1,.734,.264,neck-.283,.118,True)
        if style == "shirt":
            for side in (-1, 1):
                welt(side,.62,hem+.052,.123,.305)
            # Contrast workwear yoke, interrupted by the button stand.
            for side in (-1,1):
                rows = [[point(side*t,neck-.146+.032*np.sin(t)**2+dy,lift)
                         for t in np.linspace(.10,np.pi,count//2+1)]
                        for dy,lift in ((-.007,.001),(0,.006),(.016,.004),(.021,.001))]
                facing.panel(rows,invert=side<0)
    elif style in ("zip","bomber","blazer"):
        for side in (-1,1):
            if style=="blazer":
                welt(side,.382,hem+.129,.014,.61)
            else:
                welt(side,.627,hem+.063,.102,.317)

    # Roll the cut edge back to the lining. The line of the placket, the
    # zipper and the shawl lapels follows the break of the actual coat.
    for side in (-1,1):
        if style!="knit":
            ys = [hem,hem+.005,hem+band]+heights
            rows = []
            for y in ys:
                width = .021 if style in ("overshirt","field") else .014
                if style=="cardigan":
                    width += .044*np.clip((y-neck+.316)/.23,0,1)
                rows.append([point(side*(edge(y)+q*width/radius(y)),y,h)
                             for q,h in ((0,-.013),(0,.005),(.43,.012),(1,.003))])
            facing.panel(rows,invert=side<0)
            if style in ("zip","bomber"):
                # The chain is bound between the folded edges. A single
                # slider hangs on one side of the open bomber.
                rows = [[point(side*(edge(y)+q/radius(y)),y,.014) for q in (.0004,.0037)]
                        for y in ys]
                inner.panel(rows,invert=side<0)
                if side==1 and near:
                    y = hem+.055 if style=="bomber" else neck-.118
                    rows = [[point(edge(y)+x/radius(y),y+dy,lift) for x in (-w,w)]
                            for dy,w,lift in ((-.034,.006,.020),(-.029,.007,.023),
                                              (-.008,.004,.018),(.002,.006,.015))]
                    facing.panel(rows)

        if style in ("field","overshirt","blazer","knit","shirt"):
            # A separate collar leaf rolls over the open neck. Curve the
            # tailored lapel into a notch and keep its pointed tip free.
            if style=="field":
                cuts = [(-.224,.004,.014),(-.138,.029,.012),(-.095,.049,.022),
                        (-.071,.027,.014),(-.067,.056,.019)]
            elif style=="blazer":
                cuts = [(-.274,.003,.008),(-.186,.035,.017),(-.110,.067,.022),
                        (-.084,.055,.022),(-.077,.026,.015),(-.066,.062,.021)]
            else:
                cuts = [(-.111,.006,.015),(-.082,.041,.020)]
            cuts += [(-.041,.055,.017),(-.006,.030,.011),(.009,.013,.008)]
            rows = []
            for dy,width,lift in cuts:
                y = neck+dy
                rows.append([point(side*(edge(y)+u*width/radius(y)),y,lift+.006*np.sin(np.pi*u))
                             for u in np.linspace(0,1,6 if near else 4)])
            (inner if style=="knit" else facing).panel(rows,invert=side<0)

    if style in ("field","cardigan","blazer","overshirt","shirt","stand","clinic"):
        start,stop,n = {
            "cardigan":(hip+.026,neck-.252,4),"blazer":(hip+.047,neck-.226,3),
            "field":(hem+.056,neck-.196,5), "clinic":(hem+.068,neck-.133,6),
        }.get(style,(hem+.060,neck-.134,6))
        for y in np.linspace(start,stop,n):
            fastener(y,edge(y)+.010/radius(y),.014,.011 if style=="cardigan" else .008)

    if style in ("field","stand","zip","bomber","cardigan","knit"):
        # A low ribbed bomber collar, a deep folded field collar or the
        # continuous roll from the cardigan's front facings round the nape.
        height = {"field":.021,"stand":.036,"zip":.033,"bomber":.023,
                  "cardigan":.012,"knit":.017}[style]
        rows = []
        for dy,rx,rz in ((-.031,.122,.103),(-.010,.113,.108),
                         (height*.72,.106,.099),(height,.101,.092),
                         (height+.002,.082,.075),(height-.011,.072,.071)):
            opening = edge(neck)+(.29 if style=="field" else 0)
            rows.append([((rx*np.sin(t),neck+dy-height*.76*max(0,np.cos(t))**3,
                           neck_z+rz*np.cos(t)),{4:.73,5:.27})
                         for t in np.linspace(opening,2*np.pi-opening,count+1)])
        if style=="field":
            rib.panel(rows[:4])
            inner.panel(rows[3:])
        else:
            rib.panel(rows)

    if style in ("knit","zip"):
        # A sloping knitted yoke or a cut-and-sewn sports insert. Leave a
        # front opening for the shirt collar or the windbreaker's zip.
        for side in (-1,1):
            rows = []
            for dy,lift in ((-.013,.003),(-.009,.008),(.009,.008),(.012,.002)):
                row = []
                for f in np.linspace(0,1,count//2+1):
                    y = neck-.171+.075*f+dy
                    row.append(point(side*(.079+1.42*f),y,lift))
                rows.append(row)
            rib.panel(rows,invert=side<0)

    if style=="zip":
        # The hood hangs empty behind the shoulders. Its bottom is sewn
        # into the back, the turned lip rests over the raised rear collar.
        rows = []
        for dy,span,extra in ((-.252,.128,-.003),(-.225,.448,.025),
                              (-.161,.782,.051),(-.086,1.087,.076),
                              (-.047,1.35,.067),(-.028,1.40,.058),
                              (-.020,1.42,.032),(-.012,1.46,.006)):
            row = []
            for u in np.linspace(-1,1,count//2+1):
                y = neck+dy+.042*u*u*min(1,-dy/.085)
                fullness = (1-u*u)*(.48*extra+.004*np.cos(3*np.pi*u))
                row.append(point(np.pi+u*span,y,fullness))
            rows.append(row)
        coat.panel(rows[:6])
        facing.panel(rows[5:])


def _seated_coat(parts,hip):
    # The seated field coat folds up onto both thighs. The back still
    # hangs down to the seat. Move the pocket flaps, placket, hem and
    # buttons through the same fold. The Bench clip keeps this pelvis still.
    for piece in parts:
        for i,(x,y,z) in enumerate(piece.v):
            height = y-hip
            if height >= .185:
                continue
            front = np.clip((z+.095)/.143,0.,1.)
            front *= front*(3.-2.*front)
            reach = np.clip((.185-height)/.31,0.,1.)
            width = np.clip(abs(x)/.194,0.,1.)
            # Bring the front edge down onto the lap, retaining the
            # relative height of the raised welts and button faces.
            trim = np.clip(z+.029-.17*np.sqrt(1-width**2),-.013,.015)
            fall = .012*np.cos(34*x) + .025*width**5 + .042*reach
            lift = (.157-height-fall+trim)*front
            lift *= np.clip((.185-height)/.05,0.,1.)
            piece.v[i] = (x*(1+.14*reach*front), y+lift,
                          z+.095*reach*front+.006*front*np.sin(61*x+7*height))
            if height < .06:
                piece.joints[i] = [1,0,0,0]
                piece.weights[i] = [1.,0.,0.,0.]


def _apron(canvas, binding, joints, count):
    # Razilya's shop apron, fitted over Naila's knit in the bind pose.
    hip, neck = joints[1, 1], joints[5, 1]
    hem = .5 * (joints[56, 1] + joints[61, 1]) + .058
    belt, bib = hip + .135, neck - .151
    fine = count >= 24
    across = np.linspace(-1., 1., 21 if fine else 13)
    # Height, transverse radius, depth, centre Z, half sweep, fold amplitude.
    # Bridge the two legs and clear the flared lower welt of the jumper.
    cut = np.array([
        (hem,         .219, .131, -.014, 1.105, .0100),
        (hem + .019,  .219, .131, -.014, 1.105, .0096),
        (hip - .246,  .216, .135, -.016, 1.156, .0089),
        (hip - .152,  .212, .143, -.020, 1.206, .0076),
        (hip - .079,  .207, .160, -.024, 1.292, .0054),
        (hip - .010,  .202, .175, -.026, 1.383, .0036),
        (hip + .034,  .199, .179, -.025, 1.417, .0028),
        (hip + .067,  .183, .162, -.023, 1.412, .0027),
        (belt - .019, .160, .139, -.019, 1.402, .0020),
        (belt,        .158, .138, -.018, 1.371, .0010),
        (belt + .018, .159, .139, -.017, 1.249, .0016),
        (hip + .209,  .163, .145, -.014,  .956, .0028),
        (neck - .285, .164, .148, -.016,  .806, .0023),
        (neck - .216, .166, .150, -.018,  .740, .0016),
        (bib - .015,  .168, .150, -.018,  .755, .0012),
        (bib,         .168, .150, -.019,  .759, .0011),
    ])

    def cloth(u, y, lift=0.):
        rx, rz, centre, sweep, amplitude = (
            np.interp(y, cut[:, 0], column) for column in cut[:, 1:].T)
        t = u * sweep
        wave = 10.7 * u + .40 * np.sin(7 * y + 2 * u)
        fold = amplitude * (.77 * np.cos(wave) + .36 * np.sin(1.47 * wave + .35))
        x = (rx + lift + .4 * fold) * np.sin(t)
        z = centre + (rz + lift + fold) * np.cos(t)
        # Shallow scoop between the straps, slightly lifted corners at the hem.
        fall = .010 * (1 - u*u) * np.clip((y - bib + .072) / .072, 0, 1)
        turn = (.013 * u**8 + .002 * np.sin(wave)) * np.clip((hem + .075 - y) / .075, 0, 1)
        if y >= hip:
            skin = _spine(y, joints)
        else:
            # Let each side follow its own thigh. Ease through the centre
            # instead of splitting the fabric down the middle in an idle pose.
            f = np.clip((hip - y) / .175, 0, 1)
            follow = .84 * f*f * (3 - 2*f)
            left = np.clip(.5 + x / .145, 0, 1)
            skin = {1: 1 - follow, 55: follow * left, 60: follow * (1 - left)}
        return (x, y - fall + turn, z), skin

    # Cut the bib and skirt in one piece. The hem turns back under itself.
    rows = [[cloth(u, hem + .008, -.004) for u in across]]
    rows.extend([cloth(u, y) for u in across] for y in cut[:, 0])
    canvas.panel(rows)
    binding.panel([[cloth(u, bib + dy, lift) for u in across]
                   for dy, lift in ((-.014, .002), (-.011, .004), (0., .004), (.001, -.003))])

    # The waist tape closes behind the back. Its folded edges bite into
    # the apron at the front and follow the taper of the knit at the sides.
    angles = np.arange(count) * (2 * np.pi / count)
    rows = []
    for dy, lift in ((-.020, -.002), (-.019, .006), (-.014, .008),
                     (.014, .008), (.019, .006), (.020, -.002)):
        y = belt + dy
        rx, rz, centre = (np.interp(y, cut[:, 0], col) for col in cut[:, 1:4].T)
        # Behind the side seams the tape bears directly on the jumper.
        ease = lift - .012 * np.clip((.09 - np.cos(angles)) / .41, 0, 1)
        rows.append([(((rx + r) * np.sin(t), y, centre + (rz + r) * np.cos(t)),
                      _spine(y, joints)) for t, r in zip(angles, ease)])
    binding.panel(rows, circular=True)

    # A single strip from one bib corner over the shoulder, around the
    # nape and back to the other corner. Outer and inner edges are cut
    # independently so the tape lies flat as it turns across the collar.
    def strap(side):
        edge = [[cloth(side * u, bib - .006, .001) for u in (.935, .698)]]
        for outer, inner in (
            ((.110, -.133,  .095), (.084, -.133,  .110)),
            ((.118, -.091,  .072), (.093, -.091,  .090)),
            ((.127, -.053,  .042), (.103, -.050,  .062)),
            ((.135, -.027,  .010), (.110, -.019,  .023)),
            ((.137, -.012, -.022), (.111, -.001, -.016)),
            ((.136, -.010, -.053), (.110,  .005, -.053)),
            ((.128, -.016, -.087), (.101,  .006, -.087)),
            ((.103, -.021, -.120), (.084,  .005, -.116)),
            ((.064, -.021, -.149), (.054,  .005, -.139)),
            ((.032, -.021, -.158), (.027,  .005, -.148)),
        ):
            edge.append([((side * x, neck + dy, z), _spine(neck + dy, joints))
                         for x, dy, z in (outer, inner)])
        return edge
    nape = [((0., neck + dy, z), _spine(neck + dy, joints))
            for dy, z in ((-.021, -.162), (.005, -.151))]
    binding.panel(strap(-1) + [nape] + strap(1)[::-1])

    # Sink the sides and rounded bottom of each pocket into the canvas.
    # The pocket bag opens behind a turned lip along the sloping mouth.
    for side in (-1, 1):
        def pocket(q, f, lift=0.):
            u = side * (.043 + .517 * q)
            bottom = hip - .152 + .015 * (2*q - 1)**8
            mouth = hip - .023 + .021 * q - .006 * np.sin(np.pi * q) + side * .003
            sewn = min(1., 12 * q, 12 * (1 - q), 9 * f)
            bag = -.002 + sewn * (.007 + np.sin(np.pi * q) * (.009 * f + .006 * np.sin(np.pi * f)))
            return cloth(u, bottom + f * (mouth - bottom), bag + lift)
        seam = np.linspace(0., 1., 9 if fine else 6)
        canvas.panel([[pocket(q, f) for q in seam] for f in (0., .12, .48, .81, 1.)],
                     invert=side < 0)
        binding.panel([[pocket(q, f, lift) for q in seam]
                       for f, lift in ((.89, .002), (.93, .004), (1., .004), (1.01, -.002))],
                      invert=side < 0)


def _schoolbag(bag, trim, joints, count, hero):
    # The bomber has a short gathered back. The zipped jacket has a hood
    # lying on the shoulder blades. Fit the upper gusset around that volume.
    slim, near = hero == "Alsu", count >= 24
    hip, neck = joints[1, 1], joints[5, 1]
    bottom, top = hip + .054, neck - (.111 if slim else .135)
    height = top - bottom
    width, rear = (.137, .298) if slim else (.151, .316)
    back = np.array([(hip + .050, .154), (hip + .160, .158), (hip + .208, .171),
                     (neck - .210, .173), (neck - .090, .181)] if slim else
                    [(hip + .050, .167), (hip + .200, .152), (neck - .256, .162),
                     (neck - .220, .196), (neck - .156, .222), (neck - .096, .241)])
    cut = np.array([(0., .66, .53), (.018, .86, .82), (.056, .967, .96),
                    (.128, 1., 1.), (.29, .995, 1.), (.49, .985, .99),
                    (.65, .974, .98), (.75, .963, .96), (.862, .911, .90),
                    (.925, .832, .81), (.970, .690, .64), (1., .42, .34)])
    if not near:
        cut = cut[[0, 2, 3, 5, 6, 8, 10, 11]]

    def section(f):
        y = bottom + height * f
        inside = np.interp(y, back[:, 0], back[:, 1])
        rx = width * np.interp(f, cut[:, 0], cut[:, 1])
        rz = .5 * (rear - inside) * np.interp(f, cut[:, 0], cut[:, 2])
        return y, rx, rz, -.5 * (inside + rear)

    # A softly squared cross-section. Split the ring at the side seams so
    # both caps can be closed with strips, without collapsed pole triangles.
    n = 20 if near else 12
    angles = (np.arange(n) + .5) * 2 * np.pi / n - np.pi / 2
    rings = []
    for f in cut[:, 0]:
        y, rx, rz, z = section(f)
        skin = _spine(y, joints)
        ring = []
        for t in angles:
            x, d = np.sin(t), np.cos(t)
            ring.append(((rx * np.sign(x) * abs(x)**.60, y,
                          z + rz * np.sign(d) * abs(d)**.60), skin))
        rings.append(ring)
    split = 3 if near else 2
    trim.panel(rings[:split + 1], circular=True)
    bag.panel(rings[split:], circular=True)
    for piece, ring, flip in ((trim, rings[0], True), (bag, rings[-1], False)):
        piece.panel([ring[:n//2], ring[n//2:][::-1]], invert=flip)

    # The two shoulder pads and the narrower adjustment webbing form
    # continuous loops. Coordinates are (centre, half-width direction),
    # measured from the neck. The outer edge rolls around the sleeve cap.
    guide = np.array([
        (.073, top-neck-.047, -.209 if slim else -.253, -.020, .000, -.004),
        (.107, -.112, -.151 if slim else -.196, -.022, .000, -.017),
        (.138, -.054, -.141 if slim else -.159, -.022, .002, -.012),
        (.141, -.022, -.102 if slim else -.120, -.022, .006, -.003),
        (.134 if slim else .143, -.006 if slim else -.008, -.046, -.022, .008, .000),
        (.137, -.014, .012, -.022, .006, .005),
        (.133, -.032, .077 if slim else .074, -.020, .002, .012),
        (.113, -.096, .119 if slim else .113, -.020, .000, .010),
        (.108, -.153, .125 if slim else .124, -.020, .000, .010),
        (.123, -.219, .118 if slim else .106, -.018, -.002, .012),
        (.142, -.263, .111 if slim else .092, -.015, -.006, .013),
        (.165, -.301, .089 if slim else .077, -.007, -.008, .008),
        (.205 if slim else .197, -.338, .024, -.002, -.012, .006),
        (.196, -.371, -.048, .001, -.012, .003),
        (.171, -.408, -.126, .002, -.012, .003),
        (.108, bottom-neck+.053, -.202, .002, -.012, .003),
    ])
    if not near:
        guide = guide[[0, 1, 2, 3, 4, 5, 6, 8, 10, 11, 12, 14, 15]]
    guide[:, 1] += neck
    join = len(guide) - (5 if near else 4)
    for side, clavicle in ((-1, 31), (1, 7)):
        rows = []
        for i, g in enumerate(guide):
            tangent = guide[min(i + 1, len(guide) - 1), :3] - guide[max(i - 1, 0), :3]
            normal = _unit(np.cross(g[3:], tangent))
            row = []
            for q in ((-1., 0., 1.) if near else (-1., 1.)):
                p = g[:3] + q*g[3:] + .004 * (1 - q*q) * normal
                skin = _spine(p[1], joints)
                cap = .32 * np.clip((p[1] - neck + .084) / .076, 0, 1)
                if cap:
                    skin = {b: w * (1 - cap) for b, w in skin.items()}
                    skin[clavicle] = cap
                row.append(((side * p[0], p[1], p[2]), skin))
            rows.append(row)
        bag.panel(rows[:join + 1], invert=side < 0)
        trim.panel(rows[join:], invert=side < 0)

    # A folded grab loop attached through the top seam, clear of the hair.
    z = section(1.)[3]
    loop = []
    for t in np.linspace(0, np.pi, 9 if near else 5):
        row = []
        for r, dz in (((.049, -.009), (.049, .008), (.043, .008)) if near
                      else ((.049, -.009), (.043, .008))):
            y = top - .011 + r * np.sin(t)
            row.append(((-r * np.cos(t), y, z + dz), _spine(y, joints)))
        loop.append(row)
    trim.panel(loop)

    # The bellows pocket projects from the outward (-Z) face. Set the
    # edges into the shell and arch the zipper over its filled centre.
    def pocket(q, f, lift=0.):
        level = .163 + .399 * f + (.026 - .058 * f) * q**4
        y, rx, rz, z = section(level)
        u = q * (.825 - .12 * (2*f - 1)**6)
        face = z - rz * (1 - abs(u)**(1/.60))**.60
        pad = .044 * min(1., 9*f, 10*(1-f)) * (1 - abs(q)**6)
        return (rx * u, y, face + .003 - pad - lift), _spine(y, joints)

    seam = np.linspace(-1., 1., 11 if near else 7)
    levels = (0., .08, .20, .58, .87, .94, 1.) if near else (0., .15, .81, 1.)
    bag.panel([[pocket(q, f) for q in seam] for f in levels], invert=True)
    trim.panel([[pocket(q, f, .005) for q in seam] for f in (.776, .843)], invert=True)
    if near:
        # A short textile pull hangs from one end of the chain.
        trim.panel([[pocket(q + dx, f, lift) for dx in (-.052, .052)]
                    for q, f, lift in ((.57, .572, .016), (.59, .61, .020),
                                       (.64, .79, .009), (.64, .835, .004))], invert=True)


def _winter_wrap(wool, edging, joints, count, hero):
    # A tucked, double-turn knitted muffler. The lower edge rests on the
    # clavicles and the soft upper roll leans against the nape.
    neck = joints[5]
    slim = hero == "Alsu"
    angles = np.arange(count)*2*np.pi/count
    def ring(dy, radius, inset=0):
        section = []
        for angle in angles:
            x, z = np.sin(angle), np.cos(angle)
            tilt = .005*x + .004*np.sin(2*angle+.9)
            roll = .0025*np.sin(angle*5+dy*23)
            drop = (.026 if slim else .015) * max(0,z)**2
            y = neck[1]+dy+tilt-drop
            r = radius+roll+inset
            pos = (r*x, y, neck[2]+.025 + r*(1.025 if slim else 1.09)*z)
            section.append((pos, _mix(4,5,(dy+.055)/.165)))
        return section

    wool.panel([ring(y,r) for y,r in ((-.058,.101),(-.052,.137),(-.041,.149),
                (-.019,.148),(-.010,.136),(.003,.143),(.026,.139),
                (.050,.121),(.059,.088),(.050,.069),(.004,.058),(-.030,.051))], circular=True)
    for y,r in ((-.038,.150),(-.029,.150)):
        edging.panel([ring(y,r,.0015), ring(y+.003,r,.0015)], circular=True)


def _fit_tubeteika(node, mesh, arr, put):
    # Keep the original KazanCap artwork and its UV islands. This is the
    # only adjusted original mesh. Other hats are cut fresh at each export.
    extras = node.setdefault("extras", {})
    if extras.get("urman_hat_fit") == "tubeteika_crown_v1":
        return
    attr = mesh["primitives"][0]["attributes"]
    pos = arr(attr["POSITION"]).astype(float)
    base = np.array([0., 1.7056, (pos[:,2].min()+pos[:,2].max())*.5])
    scale = np.array([1.03, 1.16, 1.02])
    attr["POSITION"] = put((pos-base)*scale+base-[0.,.0015,0.])
    attr["NORMAL"] = put(_unit(arr(attr["NORMAL"])/scale))
    extras["urman_hat_fit"] = "tubeteika_crown_v1"


def _headwear(piece, hero, near, summer=False):
    # Rolled edge, vertical ribs and sloping crown. Heights and radii
    # follow the head and the hair together in the shared bind pose.
    profiles = {
        "Alsu": [
            (1.632, .100, .133, .0000), (1.636, .105, .138, .0008),
            (1.640, .106, .139, .0011), (1.663, .105, .137, .0011),
            (1.668, .107, .139, .0006), (1.672, .104, .136, .0000),
            (1.695, .100, .130, .0000), (1.717, .088, .112, .0000),
            (1.735, .065, .085, .0000), (1.750, .038, .046, .0000),
            (1.756, .006, .007, .0000),
        ],
        "PhoneGuy": [
            (1.750, .102, .114, .0000), (1.752, .106, .118, .0007),
            (1.757, .107, .119, .0013), (1.762, .106, .118, .0013),
            (1.786, .106, .118, .0013), (1.790, .108, .119, .0007),
            (1.795, .105, .116, .0000), (1.814, .100, .111, .0000),
            (1.836, .090, .100, .0000), (1.860, .069, .077, .0000),
            (1.882, .040, .045, .0000), (1.889, .006, .007, .0000),
        ],
        "Rinat": [
            (1.750, .103, .115, .0000), (1.752, .107, .119, .0008),
            (1.757, .108, .120, .0015), (1.762, .107, .119, .0015),
            (1.790, .107, .119, .0015), (1.794, .107, .119, .0006),
            (1.800, .106, .118, .0000), (1.820, .105, .116, .0000),
            (1.840, .094, .103, .0000), (1.862, .076, .085, .0000),
            (1.889, .040, .045, .0000), (1.897, .006, .007, .0000),
        ],
    }
    profile = profiles[hero]
    centre = -.007 if hero == "Alsu" else -.008
    shift = {"PhoneGuy": -.008, "Rinat": .002, "Alsu": -.019}[hero]
    if summer:
        profile = [(1.746,.092,.113,0.), (1.750,.095,.115,0.),
                   (1.760,.095,.115,0.), (1.780,.095,.114,0.),
                   (1.804,.090,.108,0.), (1.827,.079,.094,0.),
                   (1.846,.056,.067,0.), (1.855,.029,.035,0.), (1.858,.003,.004,0.)]
    elif not near:
        profile = [profile[i] for i in (0,2,4,6,-3,-2,-1)]
    count = (32 if summer else 64) if near else 20
    angles = np.arange(count)*2*np.pi/count
    rows = []
    top = profile[-1][0]
    for y, rx, rz, amp in profile:
        arc = ((y-profile[0][0])/(top-profile[0][0]))**2
        ridge = amp*np.cos(20*angles) if near else np.zeros_like(angles)
        row = []
        for a,r in zip(angles, ridge):
            x,z = np.sin(a),np.cos(a)
            # Clear Alsu's thick fringe on both temples. Lift the edge
            # over the eyebrows and let it drop towards the nape.
            brim = max(0,z) * (1-arc) if hero == "Alsu" else 0
            clearance = .011*max(0,z)**2*(1-arc) if hero == "PhoneGuy" and not summer else 0
            rise = (.018 if hero == "PhoneGuy" else .011)*max(0,z)*(1-arc) + .006*brim
            row.append((((rx+r+.015*brim)*x, y+rise,
                         centre+shift*arc+(rz+r+.012*brim+clearance)*z), {6:1.}))
        rows.append(row)
    piece.panel(rows, circular=True)
    apex = len(piece.v)
    ring = apex-count-1
    piece.panel([[((0., top+.001, centre+shift), {6:1.})]])
    piece.f.extend((ring+i,ring+i+1,apex) for i in range(count))
    if summer:
        # A low curved peak under the summer cap, including its underside.
        rows = []
        for f,drop in ((0,0),(.5,0),(.97,0),(1,.002),(1,.005),(.5,.005),(0,.005)):
            row = []
            for u in np.linspace(-1,1,17 if near else 9):
                x = u * (.082+.005*np.sin(np.pi*f)-.015*f*f)
                y = 1.774-.015*u*u-.003*f-drop
                z = .088-.053*u*u+f*(.084+.009*u*u)
                row.append(((x,y,z),{6:1.}))
            rows.append(row)
        piece.panel(rows, invert=True)


def tailor(d, arr, put, wardrobe_only=False):
    nodes = {n["name"]:n for n in d["nodes"] if "mesh" in n}
    cloth = {m["name"]:i for i,m in enumerate(d["materials"])}
    def fabric(hexcolor):
        name = hexcolor+"__cloth"
        if name not in cloth:
            rgb = [int(hexcolor[i:i+2],16)/255 for i in (0,2,4)]
            cloth[name] = len(d["materials"])
            d["materials"].append(dict(name=name,doubleSided=True,
                pbrMetallicRoughness=dict(baseColorFactor=rgb+[1.],metallicFactor=0,roughnessFactor=.84)))
        return cloth[name]

    def garment(hero, part, lod, primitives):
        # Variant layers are real skinned meshes, never a rigid accessory
        # on the character root. Their node indices survive repeat exports.
        name = f"{hero}_{part}_LOD{lod}"
        if name in nodes:
            d["meshes"][nodes[name]["mesh"]]["primitives"] = primitives
            return
        rig = next(n for n in d["nodes"] if n.get("name") == hero + "_Rig")
        anchor = nodes[f"{hero}_Coat_LOD{lod}"]
        node = dict(name=name, mesh=len(d["meshes"]), skin=anchor["skin"],
                    extras={"cloth_uv_units": "metres; rest surface"})
        rig["children"].append(len(d["nodes"]))
        d["nodes"].append(node)
        d["meshes"].append(dict(name=name, primitives=primitives))
        nodes[name] = node

    for hero,pattern in PATTERNS.items():
        _,_,_,seat,_,crop,cuff,cut,color,style,length = pattern
        skin = d["skins"][nodes[hero+"_Coat_LOD0"]["skin"]]
        bind = arr(skin["inverseBindMatrices"]).reshape(-1,4,4).transpose(0,2,1)
        joints = np.linalg.inv(bind)[:,:3,3].astype(float)
        x = joints[1,0]
        joints[:,0] -= x
        for lod in (0,1):
            def mesh(part):
                return d["meshes"][nodes[f"{hero}_{part}_LOD{lod}"]["mesh"]]

            if hero == "Mansur":
                _fit_tubeteika(nodes[f"Mansur_Hat_LOD{lod}"], mesh("Hat"), arr, put)
            elif hero in ("PhoneGuy", "Rinat", "Alsu"):
                hat = _Piece(x)
                _headwear(hat, hero, lod == 0)
                material = mesh("Hat")["primitives"][0]["material"]
                mesh("Hat")["primitives"] = [hat.mesh(put, material)]
                if hero == "PhoneGuy":
                    cap = _Piece(x)
                    _headwear(cap, hero, lod == 0, summer=True)
                    garment(hero, "Cap", lod, [cap.mesh(put, fabric("475665"))])
            if not wardrobe_only:
                _hands(mesh("Body"),joints,x,length,arr,put)
            count = 32 if lod==0 else 14
            if hero in ("Alsu", "PhoneGuy"):
                bag, binding = _Piece(x), _Piece(x)
                _schoolbag(bag, binding, joints, count, hero)
                garment(hero, "Schoolbag", lod, [bag.mesh(put, fabric("475665")),
                    binding.mesh(put, fabric("b29a6d"))])
            if hero in ("Alsu", "Rinat", "Resident", "PhoneGuy"):
                wool, edging = _Piece(x), _Piece(x)
                _winter_wrap(wool, edging, joints, count, hero)
                garment(hero, "WinterWrap", lod, [wool.mesh(put, fabric("bba589")),
                    edging.mesh(put, fabric("71534a" if hero == "Alsu" else "9aa7ad"))])
            if hero == "Alsu":
                from village_outerwear import dress_alsu
                if not wardrobe_only:
                    garment(hero,"LeadHair",lod,mesh("Hair")["primitives"])
                soles = {part:min(arr(p["attributes"]["POSITION"])[:,1].min()
                                   for p in mesh(part)["primitives"])
                         for part in ("BootLeft","BootRight")}
                dress_alsu(joints,x,lod,garment,put,fabric,soles)
            if hero == "Resident":
                # Keep the original kit for the duty desk. The work jacket
                # is a complete replacement shell only for village walkers.
                shell, trim, buttons = _Piece(x), _Piece(x), _Piece(x)
                work = (.195,.168,.188,.186,.131,-.081,cuff,cut,"3e453f",style,length)
                _arms(shell, trim, joints, count//2, cuff, style)
                _bodice(shell, shell, trim, trim, buttons, joints, count, work)
                surfaces = [shell.mesh(put, fabric("526253")), trim.mesh(put, fabric(work[8]))]
                if buttons.v:
                    surfaces.append(buttons.mesh(put, fabric("ad9e7d")))
                garment(hero, "WorkJacket", lod, surfaces)
                if wardrobe_only:
                    continue
            if hero == "Naila":
                apron, piping = _Piece(x), _Piece(x)
                _apron(apron, piping, joints, count)
                garment(hero, "Apron", lod, [apron.mesh(put, fabric("53766b")),
                    piping.mesh(put, fabric("d6bb88"))])
                # Naila wears a full, longer snap tunic at the medical post.
                # This replaces the jumper; no duplicate layers underneath.
                clinic, tape, snaps = _Piece(x), _Piece(x), _Piece(x)
                tunic = (.155,.142,.159,.172,.123,-.144,.036,"straight",
                         "407476","clinic",length)
                _arms(clinic, tape, joints, count//2, cuff, "clinic")
                _bodice(clinic, clinic, tape, tape, snaps, joints, count, tunic)
                garment(hero, "Clinic", lod, [clinic.mesh(put, fabric("bfd7ce")),
                    tape.mesh(put, fabric(tunic[8])), snaps.mesh(put, fabric("f2ede1"))])
            legs,stitch = _Piece(x),_Piece(x)
            _legs(legs,stitch,joints,20 if lod==0 else 10,cut,seat,joints[1,1]+crop,
                  leggings=hero == "Gulsina")
            trousers = mesh("Trousers")
            trousers["primitives"] = [legs.mesh(put,trousers["primitives"][0]["material"])]
            if stitch.v:
                trousers["primitives"].append(stitch.mesh(put,fabric("394c66")))
            if hero=="TimurHazrat":
                from village_imam import dress
                dress(joints,x,lod,mesh,arr,put,fabric,_Piece)
                continue
            coat,lower,trim,rib,inner = [_Piece(x) for _ in range(5)]
            _arms(coat,rib,joints,count//2,cuff,style)
            _bodice(coat,lower,trim,rib,inner,joints,count,pattern)
            if hero == "Gulsina":
                _day_dress(inner, trim, joints, count)
            upper = mesh("Coat")
            outer = upper["primitives"][0]["material"]
            upper["primitives"] = [coat.mesh(put,outer)]
            if trim.v:
                upper["primitives"].append(trim.mesh(put,fabric(color)))
            lower_part = mesh("Skirt" if hero in ("Tamara","Gulsina") else "CoatSkirt")
            lower_part["primitives"] = [lower.mesh(put,outer)]
            if inner.v:
                under = {"Mansur": "999575", "Gulsina": "435950", "Tamara": "e5d7bd", "Alsu": "e4d3b6",
                         "Rinat": "b9c9c4", "Naila": "e8dfcb"}.get(hero, "dbcdb6")
                lower_part["primitives"].append(inner.mesh(put,fabric(under)))
            mesh("Sash")["primitives"] = [rib.mesh(put,fabric(color))]
            if hero == "Mansur":
                _seated_coat((coat,trim,lower,inner),joints[1,1])
                garment(hero,"BenchCoat",lod,[coat.mesh(put,outer),trim.mesh(put,fabric(color))])
                garment(hero,"BenchCoatSkirt",lod,[lower.mesh(put,outer),inner.mesh(put,fabric(under))])
            for side,label in ((1,"BootLeft"),(-1,"BootRight")):
                boot = mesh(label)
                sole_y = min(arr(p["attributes"]["POSITION"])[:,1].min() for p in boot["primitives"])
                sneaker = style in ("bomber","overshirt","zip")
                shoe,sole = _Piece(x),_Piece(x)
                _shoe(shoe,sole,joints,side,sole_y,sneaker,count,style=style)
                upper_color = {"bomber": "ded5bf", "zip": "353e42", "overshirt": "403b32",
                               "knit": "876850", "blazer": "46322f"}.get(style, "4c392b")
                boot["primitives"] = [shoe.mesh(put,fabric(upper_color)),
                                      sole.mesh(put,fabric("baac94" if sneaker else "242525"))]
