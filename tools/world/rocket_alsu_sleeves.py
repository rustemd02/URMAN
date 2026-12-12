"""Tailored fleece torso, ribbing and articulated sleeves for the F08 outfit."""
import numpy as np


def _ease(value):
    t = np.clip(value, 0., 1.)
    return t*t*(3.-2.*t)


def fabric(xyz):
    """Expand the tee and its shoulder caps while preserving the nape join."""
    x, y, z = xyz.T
    result = xyz.copy()
    # The loose fabric clears the belt. Taper around the bust and let it
    # run out before the original neckline, where the folded hood starts.
    sides = _ease((abs(x)-.064)/.073)
    front = _ease((z+.07)/.117)
    rise = _ease((y-.928)/.054)
    cap = _ease((abs(x)-.092)/.069) * _ease((y-1.304)/.072)
    loose = (1.-_ease((y-1.15)/.222))*(1.-_ease((abs(x)-.124)/.061))*(.48+.52*rise)
    # The source tee is tucked on one side at the buckle. Drop the
    # centre front to the hip line and ease the fleece over the denim.
    waist = _ease((1.228-y)/.126)
    gather = _ease((y-.9)/.105)
    hip = (1.-_ease((y-.952)/.114))
    tuck = np.interp(x,[-.166,-.137,-.074,0.,.074,.137,.166],
                     [.018,.017,.031,.056,.055,.029,.015])
    back = np.interp(abs(x),[0.,.104,.151,.173],[.038,.036,.027,.018])
    hem = (tuck*front+back*(1.-front))*hip
    result[:, 0] += np.sign(x)*(.018*sides*loose + .007*cap
                                + (gather*.017+.006)*waist*sides)
    result[:, 1] += .006*cap - hem
    extra = .014-.006*_ease((y-1.18)/.074)
    result[:, 2] += ((2.*front-1.)*(extra*loose + .013*waist) +
                     .005*cap*np.tanh((z+.071)/.035))
    # The body chart after the four contiguous hem panels contains
    # trousers, hands and watch. Their contact vertices remain untouched.
    result[497:] = xyz[497:]
    return result


# Start at the top of each F08 sleeve and travel around the back of the arm.
# The hand rims have one extra edge. They keep the exact weights of the FBX.
_RIMS = [
    ("L", [327,329,323,322,394,396,395,320,319,325],
     [1798,1814,1795,1794,1802,1805,1807,1812,1809,1799,1797]),
    ("R", [132,134,127,128,398,400,399,124,125,130],
     [2488,2504,2484,2485,2492,2494,2497,2502,2499,2489,2487]),
]

# Arc distance from the tee rim, centre (relative to a straight sleeve)
# and fitted radii. Measurements are millimetres. Extra fullness just above
# the cuff lets the knit gather into a much narrower ribbed wrist.
_SECTIONS = [
    [0, -1, 1, 45, 50], [45, -2, -8, 50, 54], [122, 2, -19, 48, 51],
    [176, 3, -30, 47, 49], [208, 6, -37, 49, 48], [243, 8, -33, 50, 49],
    [291, 9, -26, 48, 48], [333, 8, -19, 43, 46], [374, 7, -9, 40, 43],
    [391, 6, -6, 39, 43], [402, 6, -5, 37, 42], [409, 6, -4, 29, 37],
    [412, 6, -3, 29, 37], [415, 5, -2, 30, 38], [449, 0, 5, 27, 38],
    [454, -1, 6, 27, 38], [457, -1, 6, 25, 36],
]


def _strip(faces, a, b, reverse=False):
    """Stitch two circular cross sections with different vertex counts."""
    i = j = 0
    while i < len(a) or j < len(b):
        pair = [a[i % len(a)], b[j % len(b)]]
        if (i+.5)*len(b) < (j+.5)*len(a):
            i += 1
            pair.append(a[i % len(a)])
        else:
            j += 1
            pair.append(b[j % len(b)])
        faces.append(pair[::-1] if reverse else pair)


def _sleeve(actor, side, shoulder, wrist, pos, bind, shade, faces):
    from scipy.interpolate import PchipInterpolator
    s = 1 if side == "L" else -1
    upper, fore, hand = [actor.bones["Bip01 "+side+" "+k]-2 for k in ("UpperArm","Forearm","Hand")]
    axis = np.array([.731,-.645,.222])
    axis /= np.linalg.norm(axis)
    out = np.cross([0,0,1.], axis)
    out /= np.linalg.norm(out)
    back = np.cross(out, axis)
    guide = np.asarray(_SECTIONS)
    shape = PchipInterpolator(guide[:,0], guide[:,1:])
    angle = np.deg2rad(np.arange(-9,351,18))
    ring = shoulder
    for h in np.r_[np.arange(19,400,10),402,406,409,412,415,421,440,449,454,457]:
        a, b, r, d = shape(h)
        # Extend the folded cuff 8 mm past the wrist seam, so its
        # underside stays tucked in when the hand turns palm upwards.
        reach = h + 8.*np.clip((h-412.)/45.,0.,1.)
        center = np.array([194.,1350.,-72.]) + reach*axis + a*out - b*back
        # Bias the folds towards the crook of the elbow and stack shorter
        # folds above the cuff. Leave the last rows straight for the ribbing.
        u = angle + .053*np.sin(h*.019 + s)
        intensity = ((1.05 + 3.8*np.exp(-((h-208.)/57.)**2)
                      + 2.8*np.exp(-((h-370.)/32.)**2)) * (1.-_ease((h-383.)/24.)))
        fold = intensity*(.8*np.sin(h*.153+2.6*np.cos(u+.014*h)+s)
                          + .53*np.sin(h*.09+3.1*u+.05*h-s))
        dist = (.8*np.sin(h*.037+4*u) + fold) if h < 410 else .0
        xyz = center + np.outer((r+dist)*np.cos(u),out) + np.outer((d+dist)*np.sin(u),back)
        xyz[:,0] *= s
        tone = np.interp(h, [0,35,391,402,409,412,415,421,440,454,457],
                         [.78, .90,.89,.84,.59,.65,.76,.81,.81,.69,.52])
        # Blend gradually through the elbow to avoid a rigid pipe at the
        # hinge. The hand shares the end of the cuff as its wrist rotates.
        elbow = _ease((h-129.)/164.)
        wrist_weight = .43*_ease((h-392.)/68.)
        w = np.zeros(len(bind[0]))
        w[[upper,fore,hand]] = [1-elbow,elbow-wrist_weight,wrist_weight]
        new = list(range(len(pos), len(pos)+len(u)))
        _strip(faces, ring, new, s<0)
        ring = new
        pos.extend(xyz*.001)
        bind.extend([w]*len(u))
        shade.extend(np.clip(tone + .024*fold,.40,1.))
    _strip(faces, ring, wrist, s<0)


def _pocket(pos, bind, shade, faces):
    """Project the kangaroo pocket and its bound openings onto the fleece."""
    points = np.asarray(pos)
    fabric = np.asarray(faces)
    fabric = fabric[(points[fabric,2].min(1) > 0) &
                    (points[fabric,1].min(1) < 1.125) &
                    (points[fabric,1].max(1) > .966)]
    # For each stitch use the same three vertices for position and skin
    # weights. The narrow dark strip at each opening turns under the lip.
    a,b,c = points[fabric].transpose(1,0,2)
    u, v = b-a, c-a
    det = u[:,0]*v[:,1] - u[:,1]*v[:,0]
    stable = np.abs(det)>1.e-9
    det[~stable] = 1.
    weights = np.asarray(bind)
    previous = None
    for level, width, gain in [
        (968,109,.72), (971,111,.91), (981,112,.88),
        (1002,113,.83), (1016,111,.85), (1025,105,.90),
        (1040,95,.93), (1060,85,.93), (1080,80,.92),
        (1101,77,.86), (1111,76,.88), (1115,74,.68)
    ]:
        row = []
        for j in np.r_[-width, -width+3, -width+7, np.linspace(13-width,width-13,15), width-7,width-3,width]:
            x, y = j*.001, level*.001
            sx, sy = x-a[:,0], y-a[:,1]
            first = (sx*v[:,1]-sy*v[:,0])/det
            second = (sy*u[:,0]-sx*u[:,1])/det
            bary = np.column_stack((1.-first-second,first,second))
            ok = stable & (bary.min(1)>-1.e-6)
            if not ok.any():
                raise ValueError("Pocket extends beyond the front of the hoodie")
            hits = (points[fabric,2]*bary).sum(1)
            k = np.argmax(np.where(ok,hits,-np.inf))
            seam = width-abs(j)
            binding = 1020<level<1111
            arc = np.sin(np.pi*(level-968)/147.)
            loft = 2.8 + arc*(5.-2.*np.cos(x*35.))
            if binding:
                loft += np.interp(seam,[0,3,7,13],[.3,3.8,3.,0])
            dye = np.interp(seam,[0,3,7,13],[.53,1.04,.92,.99]) if binding else 1.
            row.append(len(pos))
            pos.append([x,y,hits[k]+loft*.001])
            bind.append(np.sum(weights[fabric[k]]*bary[k,:,None],axis=0))
            shade.append(min(1.,gain*dye))
        if previous is not None:
            for i in range(len(row)-1):
                faces.extend([(previous[i],previous[i+1],row[i]),
                              (row[i],previous[i+1],row[i+1])])
        previous = row


def make(actor, data, tri, xyz):
    from rocket_alsu_style import _islands
    group = _islands(tri,len(xyz))
    if (group==0).sum() != 419:
        raise ValueError("The fleece pattern requires the joined F08 shirt and rear collar")
    # Keep the tee body and the lower hem facing. Remove the short-sleeve
    # turned edges and knit directly from the open armholes to both hands.
    cloth = np.isin(group[tri[:,0]],[0,3,4])
    pos = list(fabric(xyz))
    bind = np.zeros((len(xyz),len(actor.bones)))
    np.add.at(bind,(np.arange(len(xyz))[:,None],data["JOINTS_0"]),data["WEIGHTS_0"])
    # Spread the leg influence across the dropped hem to carry it with
    # the hip instead of pulling individual corners towards each thigh.
    for side in ("L","R"):
        thigh = actor.bones["Bip01 "+side+" Thigh"]-2
        shift = bind[:497,thigh]*.69
        bind[:497,thigh] -= shift
        bind[:497,actor.bones["Bip01 Pelvis"]-2] += shift
    bind = list(bind)
    faces = list(tri[cloth])
    y = xyz[:,1]
    shade = list(np.where(group!=0,.55,.72+.20*_ease((y-.954)/.042)))
    _pocket(pos,bind,shade,faces)
    for side, shoulder, wrist in _RIMS:
        for i in wrist:
            pos[i] = xyz[i]
            shade[i] = .37
        _sleeve(actor,side,shoulder,wrist,pos,bind,shade,faces)
    points, weights, faces = np.array(pos), np.array(bind), np.array(faces)
    # Ease the rolled edge left by the original short sleeves. Smooth the
    # duplicate vertices at the underarm as one, so the join cannot split.
    sleeve_edge = (abs(points[:,0])>.16) & (points[:,1]>1.30)
    for _ in range(2):
        _, ix = np.unique(points.round(6),axis=0,return_inverse=True)
        ix = ix.ravel()
        sums = np.zeros((len(points),4))
        for i in range(3):
            adjacent = points[faces[:,i-1]] + points[faces[:,(i+1)%3]]
            np.add.at(sums,ix[faces[:,i]],np.column_stack((adjacent,np.full(len(faces),2))))
        x = sleeve_edge & (sums[ix,3]>0)
        points[x] += .35*(sums[ix[x],:3]/sums[ix[x],3,None]-points[x])
    # The tee had a very abrupt skinning change under the short sleeve.
    # Spread the weight across the continuous gusset now that it is fleece.
    x,y,_ = points.T*1000.
    for side, sign in (("L",1.),("R",-1.)):
        arm = x*sign
        blend = (.85*np.clip((1430.-y)/59.,0.,1.)*np.clip((y-1240.)/60.,0.,1.)
                 *np.clip((arm-100.)/25.,0.,1.)*np.clip((226.-arm)/33.,0.,1.))
        influence = np.clip((arm-100.)/124.,0.,1.)
        weights *= 1.-blend[:,None]
        weights[:,actor.bones["Bip01 "+side+" UpperArm"]-2] += blend*influence
        weights[:,actor.bones["Bip01 "+side+" Clavicle"]-2] += .4*blend*(1.-influence)
        weights[:,actor.bones["Bip01 Spine2"]-2] += .6*blend*(1.-influence)
    joints = np.argsort(-weights,axis=1)[:,:4]
    w = np.take_along_axis(weights,joints,axis=1)
    w = np.maximum(0.,w)
    w /= w.sum(axis=1,keepdims=True)
    normals = np.zeros_like(points)
    a,b,c = points[faces].transpose(1,0,2)
    cross = np.cross(b-a,c-a)
    for indices in faces.T:
        np.add.at(normals,indices,cross)
    joined = np.zeros_like(normals)
    np.add.at(joined,ix,normals)
    normals = joined[ix]
    normals /= np.maximum(1.e-10,np.linalg.norm(normals,axis=1,keepdims=True))
    x,y,z = points.T
    ink = np.column_stack((.5+x/.30,(1.365-y)/.30))
    chart = {"POSITION":points, "NORMAL":normals, "JOINTS_0":joints, "WEIGHTS_0":w,
             "COLOR_0": np.column_stack((shade,shade,shade,z>0)),
             "TEXCOORD_0":np.column_stack((x+.4*z,-y)), "TEXCOORD_1":ink}
    actor.mesh("Hoodie",chart,faces,actor.material("Hoodie"))
