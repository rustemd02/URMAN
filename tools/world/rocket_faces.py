"""Secondary UVs for the resident portraits, on the deforming skin only.

Coordinates below are neutral-pose landmarks. The eyes, inner lips, lashes
and silhouette stay on the original UV chart throughout a blink or viseme.
"""
import numpy as np

# Mesh (half eye spacing, eye, nose base, lips, chin, skin's forward depth)
# in mm and corresponding reference landmarks in pixels, top left origin.
FIT = {
    "Alsu": ((31,1613,1568,1549,1511,76), (639,179,550,815,961,1184)),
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
        # Registered landmarks in the unposed F07 chart. The projected
        # lip seam meets the gum boundary, including the two corners.
        around_mouth = np.exp(-((y-mouth)/17)**2)
        vertical -= 7*fade(abs(x)/22)*around_mouth
        horizontal += (9+.29*x)*around_mouth
        # Align the inner canthus and the nose base to the portrait.
        nose_fit = np.exp(-(x/22)**2-((y-nose-7)/15)**2)
        horizontal += nose_fit*(7+.36*x)
        vertical += nose_fit*4
        # The reference brow follows the arch above the mobile lid.
        vertical -= 9*np.exp(-((y-eye-17)/7)**2)*fade((abs(x)-6)/10)
        # Wrap the fine roots from the reference beneath the existing
        # hairline. Keep the eyebrows and the centre of the brow fixed.
        roots = fade((y-eye-28)/28)
        vertical -= 7*roots
        horizontal -= 13*roots
        # Wrap the lateral jaw onto clear skin within the silhouette.
        # At the outer contour a flat projection includes the braid.
        width = np.interp(vertical,[720,885,970,1040,1110,1165],[359,316,274,226,164,92])
        excess = np.maximum(0.,abs(horizontal)-width*.78)
        # Restrict the wrap to the jaw. Clamping at the temples repeats a
        # strip of skin all the way up to the edge of the hair mesh.
        horizontal -= (np.sign(horizontal)*fade((vertical-525)/145)
                       *(excess-.22*width*np.tanh(excess/(.22*width))))
        temple = fade((abs(x)-42)/15)*fade((y-eye-2)/24)
        horizontal += np.sign(x)*temple*np.where(x<0,46.,34.)
        vertical -= 48*fade((vertical-1080)/110)*fade((abs(x)-8)/22)
        # Round the normals across the wing of the nose. Preserve the
        # curved silhouette, retain a small hollow under the tip.
        n = data["NORMAL"]
        soften = (skin*nose_fit*fade((z-41)/13))[:,None]
        target = np.column_stack((x/27,(y-1579)/20,np.ones_like(z)))
        # Blend the side plane into each cheek over the wing, but keep
        # the distinct shadow under the cartilaginous tip.
        wing = np.exp(-((abs(x)-15)/5.5)**2-((y-1577)/8.)**2)
        n += .72*soften*(target-n)
        n += (.71*skin*wing*fade((z-34)/14))[:,None]*(target*[.34,.4,1.]-n)
        # Diffuse highlights over the nasolabial and orbital folds.
        reach = skin*fade((z-18)/20)*fade((y-1518)/22)*fade((1659-y)/27)
        corners = np.exp(-((abs(x)-23)/9)**2-((y-1549)/8)**2)
        socket = np.exp(-((abs(x)-27)/23)**2-((y-1617)/20)**2)
        rounded = np.column_stack((x/80,(y-1593)/150,np.ones_like(z)))
        n += (reach*(.58*corners+.26*socket))[:,None]*(rounded-n)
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
        # Carry the actual albedo to the jaw, then feather underneath.
        mix = skin*fade((z+14)/46)*fade((y-chin+7)/16)*fade((eye+86-y)/21)
        mix *= fade((2.26*dx-abs(x))/(dx*.58))*fade((socket-.65)/.59)
        # Carry the fine roots underneath the swept locks. A second edge
        # appears across the brow if the blend ends on exposed scalp.
        hairline = roots*fade((z+7)/27)*fade((71-abs(x))/14)*fade((eye+96-y)/15)
        mix = np.maximum(mix,skin*hairline)
        mix = np.maximum(mix,skin*temple*fade((z+7)/26)*fade((74-abs(x))/12))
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
        lift = np.interp(abs(x), rim, [-5.8,-6.1,-6.55,-6.95,-7.0,-6.6,-5.9,-4.8,-3.2])
        along = fade((abs(x)-16)/4)*fade((48-abs(x))/6)
        lower_lid = skin*along*fade((eye-y)/2)*fade((z-17)/12)*fade((y-eye+17)/8)
        line = ey-((y-eye)-lower+lift)*rx/dx
        data["TEXCOORD_1"][:,1] += lower_lid*(line/1254-data["TEXCOORD_1"][:,1])
        mix = np.maximum(mix,.93*lower_lid*fade((eye+lower-y+2.6)/2.8))
        # Map the actual upper lash line to the outer edge of the lid.
        # Keep the captured iris on the globe, never on a closing eyelid.
        upper_mm = [17,20.6,24.1,30.9,36.8,41.1,43.6,46,51]
        margin = np.interp(abs(x),upper_mm,[0,-.8,1.7,3.3,2.6,.2,-1.7,-2.,-1])
        brow_side = skin*fade((z-19)/16)*fade((abs(x)-12)/6)*fade((55-abs(x))/7)
        amount = brow_side*fade((y-eye-margin+1.2)/1.2)*fade((eye+14-y)/9)
        lash = np.interp(abs(x),upper_mm,[565,550,538,529,529,535,540,545,543])
        line = lash - np.maximum(0.,y-eye-margin)*rx/dx
        data["TEXCOORD_1"][:,1] += amount*(line/1254-data["TEXCOORD_1"][:,1])
        mix = np.maximum(mix,amount)
    # Blue distinguishes face, teeth and mouth. Fade the colour correction
    # across the neck to match both existing outfits at the collar.
    surface = skin*(.6+.4*fade((y-1418)/94)) if role=="Alsu" else np.ones_like(mix)
    if role=="Alsu":
        # Both corneal charts have the same winding. Store the eye side
        # explicitly below the .5 threshold used to select facial skin.
        surface[globe] = .4*(x[globe] > 0)
    data["COLOR_0"] = np.column_stack([mix,eyes,surface])


def skin_normals(points, triangles, normals, skin):
    """Transport split normals with the skin, retaining the authored shading."""
    faces = triangles[skin[triangles].all(axis=1)]

    def area_normals(p):
        a, b, c = p[faces].transpose(1, 0, 2)
        area = np.cross(b-a, c-a)
        total = np.zeros_like(p)
        for indices in faces.T:
            np.add.at(total, indices, area)
        return total / np.maximum(1e-12, np.linalg.norm(total, axis=1, keepdims=True))

    rest = area_normals(points)

    def transport(deformed):
        # Shortest rotation between the two local planes. Do not invent
        # a rotation at collapsed triangles inside the mouth or eyelids.
        current = area_normals(deformed)
        axis = np.cross(rest, current)
        dot = np.sum(rest*current, axis=1, keepdims=True)
        tilt = np.cross(axis, normals)
        # A folded eyelid can flip a triangle at full closure. Keep its
        # reference normal instead of interpolating through the skin.
        return normals + np.where(dot > .15,
            tilt + np.cross(axis, tilt)/np.maximum(1., 1+dot), 0.)

    return transport


def _split_skin(data, faces, shapes, skin):
    """Split long interior edges once. Both triangles share their new vertex."""
    p, n = data["POSITION"], data["NORMAL"]
    chart = faces[skin[faces[:, 0]]]
    edges = np.sort(np.stack((chart, np.roll(chart, -1, axis=1)), axis=-1), axis=-1)
    edges, counts = np.unique(edges.reshape(-1, 2), axis=0, return_counts=True)
    mobile = _skin_freedom(p, skin, edges[counts == 1])
    # Use small triangles around the alae, then cheeks and jaw. Leave the
    # hidden crown, back of the skull and neck near their source density.
    x, y, z = (p[edges].mean(1)*1000.).T
    reach = fade((z+62)/68)*fade((y-1460)/42)*fade((1700-y)/45)
    nose = np.exp(-(x/22)**2 - ((y-1575)/24)**2)
    spacing = 15. - 10.4*reach - 2.6*nose*reach
    lengths = np.linalg.norm(p[edges[:,1]]-p[edges[:,0]], axis=1)
    selected = (counts == 2) & (mobile[edges].max(1) > 0) & (lengths*1000 > spacing)
    edges = edges[selected]
    a, b = edges.T
    left, right = n[a], n[b]
    # Cubic Hermite midpoint, projecting each tangent onto its own plane.
    # Limit the bend at hard creases and fade to linear at pinned loops.
    chord = p[b]-p[a]
    bend = (np.sum(chord*right, axis=1)[:,None]*right
            - np.sum(chord*left, axis=1)[:,None]*left)*.125
    limit = np.minimum(.0018, .095*lengths[selected])
    gain = np.minimum(1., limit/np.maximum(np.linalg.norm(bend, axis=1), 1e-10))
    rounded = (p[a]+p[b])*.5 + bend*(gain*mobile[edges].min(1))[:,None]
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
    ids = {tuple(edge):i+len(p) for i,edge in enumerate(edges)}
    points = data["POSITION"]
    result = []
    for row in faces:
        m = [ids.get(tuple(sorted((row[j],row[(j+1)%3])))) for j in range(3)]
        count = sum(pt is not None for pt in m)
        if not count:
            result.append(row)
        elif count == 3:
            result.append(m)
            result.extend((row[i],m[i],m[i-1]) for i in range(3))
        elif count == 1:
            i = next(i for i,pt in enumerate(m) if pt is not None)
            result.extend([(row[i],m[i],row[i-1]),(m[i],row[(i+1)%3],row[i-1])])
        else:
            # One intact edge. Use the shorter diagonal of the remaining quad.
            i = m.index(None)
            u, v, w = row[i], row[(i+1)%3], row[i-1]
            left_mid, right_mid = m[i-1], m[(i+1)%3]
            result.append((left_mid,right_mid,w))
            if np.linalg.norm(points[u]-points[right_mid]) < np.linalg.norm(points[v]-points[left_mid]):
                result.extend(((u,v,right_mid),(u,right_mid,left_mid)))
            else:
                result.extend(((u,v,left_mid),(left_mid,v,right_mid)))
    return np.asarray(result), np.r_[skin, np.ones(len(edges), dtype=bool)]


def _skin_freedom(p, skin, boundary):
    """Keep cut UV edges, collar, lashes, inner lips and lid contacts fixed."""
    x, y, z = (p*1000.).T
    lid = fade((abs(x)-8)/6)*fade((62-abs(x))/7)*fade((16-abs(y-1612))/5)
    lips = fade((35-abs(x))/8)*fade((15-abs(y-1541))/7)
    mobile = skin*fade((y-1460)/42)*fade((z+85)/67)*fade((1710-y)/40)
    mobile *= 1.-np.maximum(lid,lips)*fade((z-10)/14)
    mobile[boundary] = 0.
    return mobile


def refine_chin(data, tri, shapes, groups):
    """Refine the visible head without moving seam pairs or expression anchors."""
    skin = groups == 0
    for _ in range(2):
        tri, skin = _split_skin(data, tri, shapes, skin)

    # Regularise the coarse corners along the contour without dragging
    # the albedo or changing the alar profile. Never average across a cut.
    p, normal = data["POSITION"], data["NORMAL"]
    chart = tri[skin[tri[:,0]]]
    edges = np.sort(np.stack((chart, np.roll(chart,-1,axis=1)), axis=-1), axis=-1)
    edges, counts = np.unique(edges.reshape(-1,2), axis=0, return_counts=True)
    mobile = _skin_freedom(p, skin, edges[counts == 1])
    transport = skin_normals(p, tri, normal, skin)
    a, b = np.vstack((edges, edges[:,::-1])).T
    weight = 1./np.maximum(.0005, np.linalg.norm(p[b]-p[a],axis=1))
    weight /= np.bincount(a, weights=weight)[a]
    for _ in range(2):
        mean = np.zeros_like(p)
        np.add.at(mean, a, weight[:,None]*(p[b]-p[a]))
        offset = np.sum(mean*normal, axis=1)[:,None]*normal
        p += mobile[:,None]*np.clip(.08*mean+.36*offset, -.00045, .00045)
    data["NORMAL"] = transport(p)
    return tri
