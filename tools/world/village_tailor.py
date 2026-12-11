"""Cut the cast's clothing in the original kit's bind pose, in metres.

The exported node names stay stable for the game's per-character overrides.
Coat holds sleeves and jacket, CoatSkirt/Skirt the hem and underlayer, Sash
the cuff and collar trims. The mosque's boot meshes are never substituted.
"""
import numpy as np


# shoulder, waist, chest, hip half-widths, front depth, hem above hip,
# cuff width, trouser cut, facing, style, hand length.
PATTERNS = {
    "Mansur":      (.202,.177,.196,.193,.142,-.088,.044,"regular","24453e","field",.182),
    "Gulsina":     (.161,.159,.178,.204,.140,-.163,.041,"taper","704657","cardigan",.156),
    "Tamara":      (.196,.182,.199,.219,.156,-.077,.042,"regular","36546b","blazer",.170),
    "PhoneGuy":    (.202,.157,.182,.178,.126,-.041,.039,"taper","343d51","zip",.182),
    "TimurHazrat": (.189,.166,.183,.190,.134,-.159,.041,"tucked","293430","stand",.180),
    "Alsu":        (.165,.128,.154,.177,.111, .126,.038,"wide","522831","bomber",.150),
    "Rinat":       (.209,.150,.196,.180,.134,-.072,.043,"straight","2f3c52","overshirt",.186),
    "Resident":    (.200,.171,.189,.185,.134,-.009,.041,"regular","343d36","shirt",.179),
    "Naila":       (.150,.130,.151,.172,.118, .031,.036,"straight","946f41","knit",.151),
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

    def panel(self, rows, circular=False, invert=False):
        # Each vertex carries a fitted position and up to four bone weights.
        height, width = len(rows), len(rows[0])
        base = len(self.v)
        for i,row in enumerate(rows):
            for j,(pos,bones) in enumerate(row):
                self.v.append(pos)
                bones = sorted(bones.items(), key=lambda p:-p[1])[:4]
                bones += [(0,0.)]*(4-len(bones))
                self.joints.append([b for b,w in bones])
                self.weights.append([w for b,w in bones])
                self.uv.append([pos[0] if not circular else 1.15*j/width,pos[1]])
        for i in range(height-1):
            for j in range(width if circular else width-1):
                a = base+i*width+j
                b = base+i*width+(j+1)%width
                for face in ((a,b,a+width),(b,b+width,a+width)):
                    self.f.append(face[::-1] if invert else face)

    def mesh(self, put, material):
        v = np.asarray(self.v, float)
        v[:,0] += self.x
        f = np.array(self.f)
        a,b,c = v[f].transpose(1,0,2)
        n = np.zeros_like(v)
        cross = _unit(np.cross(b-a,c-a))
        for i in range(3):
            np.add.at(n, f[:,i], cross)
        weights = np.array(self.weights)
        weights /= weights.sum(axis=1, keepdims=True)
        return dict(material=material,
                    indices=put(f.astype(np.uint16).reshape(-1,1)),
                    attributes=dict(POSITION=put(v.astype(np.float32)),
                                    NORMAL=put(_unit(n).astype(np.float32)),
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
    # Set-in sleeve, gathered at the cuff. Each side follows its own
    # clavicle, arm, elbow and wrist instead of using a mirrored pose.
    angles = np.arange(count)*2*np.pi/count
    ease = {"bomber":1.14,"overshirt":1.05,"knit":.82,"cardigan":.9}.get(style,.95)
    for side,arm in ((1,8),(-1,32)):
        shoulder,elbow,wrist = joints[arm:arm+3]
        rows = []
        for f,r in ((-.39,.031),(-.30,.047),(-.21,.060),(-.12,.071),(-.05,.076),(.02,.080),(.10,.081),
                    (.23,.079),(.50,.072),(.73,.065),(.84,.062),(.96,.062),
                    (1.02,.067),(1.085,.062),(1.16,.061),(1.24,.059),(1.51,.058),(1.74,.055),(1.85,.052),(1.90,.046)):
            centre = shoulder+(elbow-shoulder)*f if f<1 else elbow+(wrist-elbow)*(f-1)
            if f<.3:
                skin = _mix(4,arm,(f+.34)/.64)
            else:
                skin = _mix(arm,arm+1,(f-.79)/.42)
            puff = r*ease
            if f>1.82:
                puff = min(puff,cuff*1.07)
            row = []
            for t in angles:
                fold = .004*np.sin(3*t+f*20)*np.exp(-((f-1.08)/.37)**2)
                offset = [.004*np.cos(t)*side,(puff+fold)*np.cos(t),(.98*puff+fold)*np.sin(t)]
                # Give the sleeve a rounded shoulder cap and a soft
                # transition into the sloped body at the clavicle.
                if f < .35:
                    offset[1] -= .026 * (1-np.clip((f+.12)/.47,0,1))
                row.append((centre+offset,skin))
            rows.append(row)
        coat.panel(rows,circular=True,invert=side<0)
        rows = []
        for dx,r in ((-.042,.91),(-.039,1.10),(-.011,1.05),(.003,.96),(.006,.64)):
            rows.append([(wrist+[side*dx,cuff*r*np.cos(t),cuff*r*np.sin(t)],
                          _mix(arm+1,arm+2,(dx+.035)/.075)) for t in angles])
        cuffs.panel(rows,circular=True,invert=side<0)


def _legs(piece, stitch, joints, count, cut, hip_width, hem):
    # High waist and a continuous seat across both legs. The cuffs break
    # on the uppers of the shoes, with a second turn of fabric inside.
    waist = joints[1,1]
    wide = cut=="wide"
    belt = waist+(.115 if wide else .071)
    angles = np.arange(count)*2*np.pi/count
    for side,thigh in ((1,55),(-1,60)):
        hip,knee,ankle = joints[thigh:thigh+3]
        k = knee[1]
        cuff = {"wide":.092,"straight":.074,"regular":.069,"taper":.060,"tucked":.050}[cut]
        # A low trainer ends only 13 mm above the male ankle pivot. Carry
        # the denim past it so toe-off never exposes a gap to the foot.
        low = ankle[1]+(.004 if wide else -.006 if cut in ("straight","taper") else .025)
        if cut=="tucked":
            base = [(.329,.045),(.454,.061),(.493,.065)]
        else:
            base = [(low+.013,cuff*.86),(low,cuff),(low+.021,cuff*1.01),
                    (low+.042,cuff*.97),(low+.063,cuff*1.01),
                    (low+.091,cuff*.955),((low+k)*.5,cuff*.965)]
        mid = max(cuff,.072)
        rows = []
        for y,r in base+[(k-.059,mid*.97),(k-.027,mid*1.025),(k,mid),
                          (k+.036,mid*1.04),(k+.072,mid*1.02),
                          (k+.16,max(cuff,.082)),(waist-.142,.090 if wide else .088),
                          (waist-.075,.088),(waist+.022,.075)]:
            bend = np.clip((y-k+.074)/.148,0,1)
            sit = np.clip((y-waist+.14)/.16,0,1)
            close = np.clip((y-k)/(waist-k),0,1)
            x = hip[0]*(1-.30*close-.17*sit)
            z = np.interp(y,[ankle[1],k,hip[1]],[ankle[2],knee[2],hip[2]])
            skin = {thigh+1:1-bend,thigh:bend*(1-sit),1:sit}
            row = []
            for t in angles:
                fold = .0035*np.cos(3*t+y*45)*np.exp(-((y-k)/.108)**2)
                crease = .002*np.cos(4*t)*(1-close)
                row.append(((x+(r+fold)*np.sin(t),y+fold,
                             z+(r+.009+crease)*np.cos(t)),skin))
            rows.append(row)
        piece.panel(rows,circular=True)

    def pelvis(t,y,rx,rz):
        leg = 55 if np.sin(t)>0 else 60
        w = np.clip((waist-y)/.118,0,.9)*abs(np.sin(t))
        return ((rx*np.sin(t),y,-.030+rz*np.cos(t)),{1:1-w,leg:w})
    rows = []
    for y,rx,rz in ((waist-.112,.124,.076),(waist-.097,hip_width*.86,.102),
                    (waist-.056,hip_width*.965,.118),(waist-.008,hip_width,.126),(waist+.023,hip_width*.96,.123),
                    (belt-.036,hip_width*.895,.118),(belt,hip_width*.84,.111)):
        rows.append([pelvis(t,y,rx,rz) for t in angles])
    piece.panel(rows,circular=True)
    if hem>waist+.015:
        # Distinct topstitched waistband with a turned-in top.
        rows = []
        for dy,r,depth in ((-.036,.905,.122),(-.032,.918,.124),(0,.865,.116),(.004,.80,.106)):
            rows.append([pelvis(t,belt+dy,hip_width*r,depth) for t in angles])
        stitch.panel(rows,circular=True)
        # Work the zip fly, diagonal pocket edges and belt loops over the
        # actual seat section. They follow the hips during the stride.
        def seam(angle, y, lift):
            inset=np.interp(y,[waist-.097,waist-.056,waist-.008,waist+.023,belt-.036,belt],
                            [.86,.965,1.,.96,.918,.865])
            depth=np.interp(y,[waist-.097,waist-.056,waist-.008,waist+.023,belt-.036,belt],
                            [.102,.118,.126,.123,.124,.116])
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


def _shoe(upper, sole, joints, side, bottom, sneaker, count):
    # Rounded heel, broad toe box and recessed throat. The original boot
    # sole establishes the contact height for the existing IK solver.
    foot = 57 if side==1 else 62
    x,_,z = joints[foot]
    scale = np.clip((joints[foot+1,2]-z)/.14,.91,1.09)
    angles = np.arange(count)*2*np.pi/count
    def shape(piece,levels):
        rows = []
        for dy,half,heel,toe in levels:
            row = []
            for t in angles:
                c = np.cos(t)
                reach = np.sign(c)*abs(c)**.77
                along = (heel+toe)*.5 + (toe-heel)*.5*reach
                width = half*(1+.075*c)*np.sign(np.sin(t))*abs(np.sin(t))**.72
                row.append(((x+width,bottom+dy,z+along*scale),{foot:1}))
            rows.append(row)
        piece.panel(rows,circular=True)
    shape(sole,[(.001,.001,.04,.043),(.0,.052,-.066,.197),
                (.006,.057,-.070,.202),(.024,.057,-.070,.202),(.030,.054,-.067,.200)])
    shape(upper,[(.025,.055,-.068,.198),(.042,.055,-.067,.198),
                 (.055,.052,-.065,.183),(.064,.049,-.063,.136),
                 (.083,.047,-.060,.095),(.111,.046,-.057,.069),
                 (.143 if sneaker else .182,.043,-.050,.052),
                 (.144 if sneaker else .183,.034,-.041,.044)])
    if sneaker:
        for i in range(4):
            q = i*.012
            y = bottom+.065+q*.56
            zz = z+(.130-q*1.25)*scale
            sole.panel([[((x+xx,y+j*.004,zz-j*.005),{foot:1}) for xx in (-.023,.023)]
                        for j in (0,1)])


def _hands(mesh, joints, x, length, arr, put):
    # Body also contains the old portrait in LOD1. Work strictly beyond
    # the forearm, fixing the wrist in place for hand-held props.
    for p in mesh["primitives"]:
        attr = p["attributes"]
        v = arr(attr["POSITION"]).astype(float)
        for hand,side in ((10,1),(34,-1)):
            wrist = joints[hand]+[x,0,0]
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
    hem = hip+crop
    loose = style=="bomber"
    opening = {"bomber":.071,"overshirt":.053,"cardigan":.034,"blazer":.038}.get(style,0.)
    # Each ring is an actual horizontal pattern section. Front panels
    # part at the zipper; a separate fitted knit sits behind them.
    levels = [(hem,seat+.012,depth+.045),
              (hip+.115,waist+.015,depth+.006),
              (hip+.185,waist+.019,depth+.010),
              (neck-.210,chest,depth+.018),
              (neck-.152,chest+.004,depth+.018),
              (neck-.105,shoulder+.008,depth+.005),
              (neck-.060,shoulder+.003,depth-.009),
              (neck-.023,shoulder*.89,depth-.018),
              (neck+.002,.110,.093),
              (neck+.009,.077,.077)]
    if loose:
        levels = [(hem,.172,.143),(hem+.035,.194,.151),(hem+.082,.196,.152),
                  (neck-.210,.192,.154),(neck-.142,.199,.151),
                  (neck-.087,.200,.147),(neck-.041,.178,.134),
                  (neck-.012,.135,.116),(neck+.002,.102,.091),(neck+.012,.082,.084)]
    samples = np.asarray(levels)
    def point(t,y,offset=0):
        rx,rz = [np.interp(y,samples[:,0],p) for p in samples[:,1:].T]
        x,z = np.sin(t),np.cos(t)
        ease = .0024*np.cos(5*t+y*19)*np.exp(-((y-hem-.046)/.09)**2)
        centre = np.interp(y,[hip,hip+.2,neck-.16,neck],[-.029,-.012,-.018,-.044])
        drop = .027 * abs(x)**2 * np.clip((y-neck+.15)/.1,0,1) * np.clip((rx-.077)/.09,0,1)
        pos = ((rx+offset+ease)*x,y-drop,centre+(rz+offset+ease)*z)
        skin = _spine(y,joints)
        if y < hip:
            w = np.clip((hip-y)/.35,0,.4)*abs(x)
            skin = {1:1-w,55 if x>0 else 60:w}
        return pos,skin

    def gap(y):
        return np.interp(y,[hem,neck-.123,neck-.051,neck+.012],
                         [opening*1.17,opening,opening*1.07,opening*.51])
    def edge(y):
        return np.arcsin(gap(y)/np.interp(y,samples[:,0],samples[:,1]))
    def ring(y,offset=0):
        angles = np.linspace(edge(y),2*np.pi-edge(y),count+1)
        return [point(t,y,offset) for t in angles]

    # The returned edge is stitched into the same ring as the torso.
    band = .036 if style in ("zip","bomber","knit") else .016
    lower.panel([ring(hem+.006,-.013),ring(hem),ring(hem+.005,.002),
                 ring(hem+band,.001),ring(hem+band+.005)])
    coat.panel([ring(hem+band+.005)]+[ring(y) for y,_,_ in levels[1:] if y>hem+band+.006])
    if opening:
        rows = []
        angles = np.arange(count)*2*np.pi/count
        for y,rx,rz in ((hip+.028,waist*.89,depth*.79),
                        (hip+.095,waist*.94,depth*.86),
                        (hip+.156,waist*.95,depth*.88),
                        (neck-.224,chest*.94,depth*.977),
                        (neck-.158,chest*.97,depth*.989),
                        (neck-.104,shoulder*.92,depth*.88),
                        (neck-.062,.116,.085),(neck-.013,.082,.072),
                        (neck+.007,.067,.067)):
            z = np.interp(y,[hip,neck-.15,neck],[-.023,-.010,-.041])
            rows.append([((rx*np.sin(t),y,z+rz*np.cos(t)),_spine(y,joints)) for t in angles])
        inner.panel(rows,circular=True)

    def strip(t0,t1,y0,y1,offset,tilt=0):
        rows = []
        for f in np.linspace(0,1,7):
            y = y0+(y1-y0)*f
            rows.append([point(t+f*tilt,y,offset) for t in np.linspace(t0,t1,6)])
        facing.panel(rows)

    if style not in ("knit",):
        for side in (-1,1):
            rows = []
            for y in np.linspace(hem+.008,neck-.005,count):
                t = edge(y)*side
                rows.append([point(t+side*q,y,h) for q,h in
                             ((.0,-.013),(.0,.004),(.033,.006),(.068,.003))])
            facing.panel(rows,invert=side<0)
    if style in ("overshirt","field","shirt"):
        for side in (-1,1):
            if side<0 and style!="field":
                continue
            t = side*.60
            y = neck-.185
            strip(t-.219,t+.219,y-.097,y,.004)
            strip(t-.232,t+.232,y-.023,y+.005,.008)
    if style in ("bomber","zip","field","blazer","cardigan"):
        for side in (-1,1):
            t = side*.77
            strip(t-.031,t+.031,hem+.055,hem+.139,.006,side*.206)
    if style in ("knit","stand","zip","bomber","field"):
        # A shallow bound neck, with the back higher than the front.
        rise = .038 if style in ("stand","zip") else .015
        rows = []
        for y,r in ((-.019,.112),(-.003,.104),(rise,.095),(rise+.003,.080)):
            angles = np.linspace(edge(neck),2*np.pi-edge(neck),count+1)
            rows.append([((r*np.sin(t),neck+y-.02*max(0,np.cos(t))**3,
                           -.041+r*np.cos(t)),{4:.73,5:.27}) for t in angles])
        rib.panel(rows)
    elif style in ("overshirt","shirt","blazer"):
        for side in (-1,1):
            rows = []
            for f in np.linspace(0,1,8):
                row = []
                for t in np.linspace(.0,1,6):
                    y = neck-.111+f*.115+t*.037*(1-f)
                    row.append(point(side*(edge(y)+.025+t*.58),y,.011))
                rows.append(row)
            facing.panel(rows,invert=side<0)
    if style in ("shirt","field","overshirt","stand"):
        for y in np.linspace(hem+.058,neck-.135,6):
            rows = []
            for r,h in ((.007,.006),(.007,.010),(.001,.012)):
                row = []
                for t in np.arange(8)*np.pi/4:
                    xx = gap(y)+.007+r*np.cos(t)
                    row.append(point(np.arcsin(xx/np.interp(y,samples[:,0],samples[:,1])),
                                     y+r*np.sin(t),h))
                rows.append(row)
            lower.panel(rows,circular=True)


def tailor(d, arr, put):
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

            _hands(mesh("Body"),joints,x,length,arr,put)
            count = 32 if lod==0 else 18
            coat,lower,trim,rib,inner,legs,stitch = [_Piece(x) for _ in range(7)]
            # The existing mosque dress override hides Timur's Sash node.
            # Stitch his cuffs into the sleeves so his wrists stay covered.
            _arms(coat,coat if hero=="TimurHazrat" else rib,joints,count//2,cuff,style)
            _bodice(coat,lower,trim,rib,inner,joints,count,pattern)
            _legs(legs,stitch,joints,count//2+4,cut,seat,joints[1,1]+crop)
            upper = mesh("Coat")
            outer = upper["primitives"][0]["material"]
            upper["primitives"] = [coat.mesh(put,outer)]
            if trim.v:
                upper["primitives"].append(trim.mesh(put,fabric(color)))
            lower_part = mesh("Skirt" if hero in ("Tamara","Gulsina") else "CoatSkirt")
            lower_part["primitives"] = [lower.mesh(put,outer)]
            if inner.v:
                lower_part["primitives"].append(inner.mesh(put,fabric("e4dbcb")))
            mesh("Sash")["primitives"] = [rib.mesh(put,fabric(color))]
            trousers = mesh("Trousers")
            trousers["primitives"] = [legs.mesh(put,trousers["primitives"][0]["material"])]
            if stitch.v:
                trousers["primitives"].append(stitch.mesh(put,fabric("394c66")))
            if hero=="TimurHazrat":
                continue
            for side,label in ((1,"BootLeft"),(-1,"BootRight")):
                boot = mesh(label)
                sole_y = min(arr(p["attributes"]["POSITION"])[:,1].min() for p in boot["primitives"])
                sneaker = style in ("bomber","overshirt","zip")
                shoe,sole = _Piece(x),_Piece(x)
                _shoe(shoe,sole,joints,side,sole_y,sneaker,count)
                upper_color = "dfd7c7" if style=="bomber" else "31383c" if sneaker else "413531"
                boot["primitives"] = [shoe.mesh(put,fabric(upper_color)),
                                      sole.mesh(put,fabric("baac94" if sneaker else "242525"))]
