"""Secondary UVs for the resident portraits, on the deforming skin only.

Coordinates below are neutral-pose landmarks. The eyes, inner lips, lashes
and silhouette stay on the original UV chart throughout a blink or viseme.
"""
import numpy as np

# Mesh (half eye spacing, eye, nose base, lips, chin, skin's forward depth)
# in mm and corresponding reference landmarks in pixels, top left origin.
FIT = {
    "Alsu": ((31,1613,1568,1549,1511,76), (655,161,531,791,891,1082)),
    "Mansur": ((33,1686,1637,1613,1568,148), (323,85,867,986,1051,1175)),
    "Gulsina": ((31,1613,1564,1545,1506,78), (951,83,236,346,408,524)),
    "TimurHazrat": ((33,1686,1637,1615,1568,151), (641,161,496,724,843,1122)),
    "Rinat": ((33,1686,1641,1615,1570,149), (954,77,895,1004,1067,1183)),
    "Kid1": ((26,1331,1292,1274,1240,119), (324,73,294,383,441,545)),
    "Kid2": ((25,1326,1290,1273,1236,65), (948,71,294,388,443,543)),
    "Kid3": ((26,1331,1292,1274,1240,119), (331,74,916,1015,1077,1186)),
}


def fade(x):
    x = np.clip(x, 0., 1.)
    return x*x*(3-2*x)


def register(role, xyz, regions, data):
    if role=="AlsuSummer":
        role="Alsu"
    if role not in FIT:
        return
    (dx, eye, nose, mouth, chin, depth), (cx, rx, ey, ny, my, cy) = FIT[role]
    x,y,z = (xyz*1000).T
    skin = regions == regions[z.argmax()]
    horizontal = x*rx/dx
    vertical = np.interp(y, [chin, mouth, nose, eye, eye+80], [cy,my,ny,ey,ey-80*rx/dx])
    if role=="Alsu":
        # The corners of the reference smile sit higher than the closed lip.
        around_mouth = np.exp(-((y-mouth)/14)**2)
        vertical -= 24*fade(abs(x)/26)*around_mouth
        horizontal += (10+.06*x)*around_mouth
        # Place the inner eyebrows higher, with a shallower arch. The
        # expression should survive even with the smile at zero.
        inner = np.exp(-((abs(x)-14)/18)**2)
        vertical += (30*inner-4)*np.exp(-((y-eye-17)/12)**2)
        # Align the base of the nostrils with the alae. The neutral skin
        # chart must not include a second shadow on the bridge.
        nose_fit = np.exp(-(x/22)**2-((y-nose-7)/15)**2)
        vertical += nose_fit*(9+.9*(y-nose))
        horizontal += nose_fit*(7+.38*x)
        # Round the normals across the wing of the nose. Preserve the
        # curved silhouette, retain a small hollow under the tip.
        n = data["NORMAL"]
        soften = (skin*nose_fit*fade((z-41)/13))[:,None]
        target = np.column_stack((x/27,(y-1579)/20,np.ones_like(z)))
        # Blend the side plane into each cheek over the wing, but keep
        # the distinct shadow under the cartilaginous tip.
        wing = np.exp(-((abs(x)-15)/5.5)**2-((y-1577)/8.)**2)
        n += .81*soften*(target-n)
        n += (.82*skin*wing*fade((z-34)/14))[:,None]*(target*[.34,.4,1.]-n)
        # Diffuse highlights over the nasolabial and orbital folds.
        reach = skin*fade((z-18)/20)*fade((y-1518)/22)*fade((1659-y)/27)
        corners = np.exp(-((abs(x)-25)/13)**2-((y-1548)/13)**2)
        socket = np.exp(-((abs(x)-27)/23)**2-((y-1617)/20)**2)
        rounded = np.column_stack((x/80,(y-1593)/150,np.ones_like(z)))
        n += (reach*(.52*corners+.37*socket))[:,None]*(rounded-n)
        n /= np.maximum(1e-8,np.linalg.norm(n,axis=1,keepdims=True))
    # Fade across the temples and beneath the chin, before projecting onto
    # the ears or neck. Preserve the anatomical aperture on both eyelids.
    mix = skin*fade((z-depth+79)/42)*fade((y-chin)/21)*fade((eye+62-y)/30)
    mix *= fade((2.26*dx-abs(x))/(dx*.58))
    socket = np.hypot((abs(x)-dx)/(.53*dx),(y-eye)/(.235*dx))
    mix *= fade((socket-.65)/.59)
    if role=="TimurHazrat":
        mix = skin*fade((z-depth+99)/46)*fade((y-chin+7)/18)*fade((eye+66-y)/31)
        mix *= fade((2.35*dx-abs(x))/(dx*.58))*fade((socket-.62)/.51)
    if role=="Alsu":
        # Pick up the kohl and smoky shadow above the moving lid. Sample
        # only the surrounding skin outside the eyeball, including blinks.
        upper = fade((y-eye+3)/6)
        mix = np.maximum(mix,skin*upper*fade((z-19)/16)*fade((abs(x)-12)/6)
                         *fade((59-abs(x))/10)*fade((eye+24-y)/12))
    eyes = np.zeros_like(y)
    for i, count in enumerate(np.bincount(regions)):
        if count==73 and abs((y[regions==i]).mean()-eye)<3:
            eyes[regions==i]=1.
    data["TEXCOORD_1"] = np.clip(np.column_stack([cx+horizontal,vertical])/1254, 0., 1.)
    if role=="Alsu":
        # The globe uses a local corneal chart. Its first ring is 6 mm.
        globe = eyes>.5
        local = np.column_stack((x[globe]-np.sign(x[globe])*30.85, 1611.75-y[globe]))
        assert len(local)==146 and np.max(np.abs(local))<18.
        data["TEXCOORD_1"][globe] = .5+local/36.
        # Exclude photographic lashes and the iris down to the lower
        # tear line. Blue carries the skin mask across the moving lids.
        mix *= fade((socket-.91)/.57)
        # Reproject the tear line onto the corresponding lower lid of the
        # reference. This follows the curved border of the actual F07 mesh.
        rim = np.array([18.8,20.2,23.7,27.4,32.3,36.8,40.2,43.5,46.])
        lower = np.interp(abs(x), rim, [-2.1,-3.9,-4.9,-6.3,-6.7,-6.1,-4.9,-3.,-2.])
        lift = np.interp(abs(x), rim, [-5.4,-5.7,-5.55,-5.2,-4.7,-4.2,-3.6,-2.1,-2.])
        along = fade((abs(x)-16)/4)*fade((48-abs(x))/6)
        lower_lid = skin*along*fade((eye-y)/2)*fade((z-17)/12)*fade((y-eye+17)/8)
        line = 531-((y-eye)-lower+lift)*rx/dx
        data["TEXCOORD_1"][:,1] += lower_lid*(line/1254-data["TEXCOORD_1"][:,1])
        mix = np.maximum(mix,.63*lower_lid*fade((eye+lower-y+1.6)/2.8))
    data["COLOR_0"] = np.column_stack([mix,eyes,skin if role=="Alsu" else np.ones_like(mix)])


def refine_chin(data, tri, shapes, groups):
    """Split the lower face along shared edges with a rounded profile.

    Use a single midpoint per edge, even between a refined and a coarse
    triangle. Preserve lip contact and all authored facial displacements.
    """
    xyz, normal = data["POSITION"], data["NORMAL"]
    x, y, z = xyz.T
    region = (groups == 0) & (y < 1.554) & (y > 1.484) & (z > -.02)
    edges = np.sort(np.stack((tri, np.roll(tri, -1, axis=1)), axis=2), axis=-1)
    edges = np.unique(edges[region[edges].all(axis=2)], axis=0)
    a, b = edges.T
    left, right = normal[a], normal[b]
    correction = (np.sum((xyz[b]-xyz[a])*right, axis=1)[:,None]*right
                  + np.sum((xyz[a]-xyz[b])*left, axis=1)[:,None]*left)*.22
    # Keep the new points exactly on the lip edges and on UV seams.
    strength = fade((1.545-np.maximum(y[a],y[b]))/.012) * fade((np.minimum(z[a],z[b])+.02)/.025)
    rounded = (xyz[a]+xyz[b])*.5 + np.clip(correction,-.0014,.0014)*strength[:,None]
    joints = np.column_stack((data["JOINTS_0"][a],data["JOINTS_0"][b]))
    weights = np.column_stack((data["WEIGHTS_0"][a],data["WEIGHTS_0"][b]))*.5
    for i in range(1,8):
        same = joints[:,:i] == joints[:,i,None]
        weights[:,:i] += same * weights[:,i,None] * (same.cumsum(axis=1)==1)
        weights[same.any(axis=1),i] = 0.
    keep = np.argsort(-weights, axis=1)[:,:4]
    influences = np.take_along_axis(weights,keep,axis=1)
    values = {"POSITION":rounded,"JOINTS_0":np.take_along_axis(joints,keep,axis=1),
              "WEIGHTS_0":influences/influences.sum(axis=1,keepdims=True),
              "NORMAL":(left+right)/np.maximum(1e-8,np.linalg.norm(left+right,axis=1,keepdims=True))}
    for attrs in [data, shapes]:
        for name, vec in attrs.items():
            mid = values[name] if name in values else (vec[a]+vec[b])*.5
            attrs[name] = np.vstack((vec,mid))
    ids = {tuple(edge):i+len(xyz) for i,edge in enumerate(edges)}
    faces = []
    for row in tri:
        m = [ids.get(tuple(sorted((row[j],row[(j+1)%3])))) for j in range(3)]
        count = sum(pt is not None for pt in m)
        if not count:
            faces.append(row)
        elif count == 3:
            faces.append(m)
            faces.extend((row[i],m[i],m[i-1]) for i in range(3))
        else:
            # At the boundary, edges exist iff both endpoints are in the
            # region. A triangle with two selected vertices has one split.
            i = next(i for i,pt in enumerate(m) if pt is not None)
            faces.extend([(row[i],m[i],row[i-1]),(m[i],row[(i+1)%3],row[i-1])])
    return np.asarray(faces)
