"""Conversation-distance facial surfaces for Mansur, Gulsina, Alsu and Timur.

The skin atlas and the MakeHuman animation units come from village_people.
All measurements below are in metres relative to the midpoint of the eyes.
"""
import numpy as np


def _refine(p, triangles, uv, shapes):
    # A curved midpoint on each edge. Compute the tangent planes with the
    # UV islands welded, then retain separate samples on either side of a
    # texture seam. The same edge table carries every expression delta.
    _, ids = np.unique(p, axis=0, return_inverse=True)
    ids = ids.reshape(-1)
    a, b, c = p[triangles].transpose(1, 0, 2)
    area = np.cross(b-a, c-a)
    normals = np.zeros_like(p)
    for i in range(3):
        np.add.at(normals, ids[triangles[:,i]], area)
    normals = normals[ids]
    normals /= np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-10)
    edges = np.stack([triangles, np.roll(triangles,-1,axis=1)], axis=2)
    unique, ix = np.unique(np.sort(edges.reshape(-1,2),axis=1),axis=0,return_inverse=True)
    left, right = unique.T
    ab, bc, ca = ix.reshape(-1,3).T+len(p)
    i, j, k = triangles.T
    faces = np.vstack([np.column_stack(t) for t in
                       [(i,ab,ca),(ab,j,bc),(ca,bc,k),(ab,bc,ca)]])

    def interpolate(field):
        return np.vstack((field,.5*(field[left]+field[right])))

    points = interpolate(p)
    for start, end in [(left,right),(right,left)]:
        n = normals[start]
        distance = ((p[end]-p[start])*n).sum(axis=1,keepdims=True)
        points[len(p):] -= n*np.clip(distance,-.009,.009)*.112
    return points, faces, interpolate(uv), {name:interpolate(dp) for name,dp in shapes.items()}


def close_up(who, p, centre, triangles, uv, shapes):
    points, faces, tex, expressions = _refine(p, triangles, uv, shapes)
    x,y,z = (points-centre).T.copy()
    u = np.abs(x)
    front = np.clip((z+.038)/.037,0,1)
    elder = who in ('Mansur','Gulsina')
    depth = np.zeros_like(x)
    pigment = np.ones_like(points)

    def spot(dx,dy,rx,ry):
        return np.exp(-((u-dx)/rx)**2-((y-dy)/ry)**2)*front

    def crease(offset, width, fade, amount):
        # A shallow valley with a raised, light-catching edge. The crease
        # follows the skin through speech and closing eyelids.
        line = np.exp(-(offset/width)**2)*fade*front
        depth[:] += amount*(.34*np.exp(-((offset-width*1.6)/width)**2)*fade*front-line)
        pigment[:] *= 1-line[:,None]*[.19,.24,.255]

    # Recessed lids, blood colour in the cheeks, the nose and the lips.
    orbit = spot(.031, .002, .024,.014)
    cheek = spot(.045,-.027,.023,.019)
    mouth = spot(0,-.064 if who=='Mansur' else -.059,.019,.008)
    nose = spot(.006,-.036,.016,.013)
    pigment -= (cheek+.7*nose)[:,None]*[.005,.147,.108]
    pigment -= orbit[:,None]*[.09,.135,.145]
    pigment -= mouth[:,None]*[.032,.22,.165]
    depth += cheek*(.0038 if who=='Gulsina' else .0012)
    crease(y-.009+.005*((u-.03)/.016)**2,.0016,spot(.03,.008,.017,.007),.00068)
    if elder:
        length = .044 if who=='Mansur' else .038
        nasolabial = .017-.46*(y+.032)-8*(y+.049)**2
        crease(u-nasolabial,.0025,spot(.027,-.058,.019,.026),.0025)
        crease(y+.014-.008*((u-.031)/.023)**2,.0019,spot(.032,-.012,.021,.010),.0015)
        for slope in (-.40,.05,.35):
            crease(y+.003-slope*(u-.044),.00145,spot(.053,-.004,.012,.014),.001)
        for i in range(3):
            wrinkle = .030+i*.008+.003*(x/length)**2+.0013*np.sin(130*x+.67*i)
            crease(y-wrinkle,.0018,spot(0,wrinkle,length,.01),.0012)
        crease(u-.005-.12*(y-.016),.002,spot(.005,.021,.007,.012),.00125)
        if who=='Gulsina':
            # Round out the cheek and lift the corners of her resting smile.
            points[:,0] += x*.079*spot(.047,-.044,.037,.053)
            points[:,1] += .0038*spot(.022,-.060,.013,.012)
        else:
            points[:,0] += x*.055*spot(.048,-.066,.028,.034)
    elif who=='Alsu':
        points[:,0] -= x*.052*spot(.041,-.073,.021,.024)
        depth += .0013*spot(0,-.066,.013,.004)
        pigment -= spot(.032,.005,.014,.003)[:,None]*[.16,.19,.19]
    else:
        crease(y+.013-.005*((u-.031)/.023)**2,.0018,spot(.032,-.012,.020,.010),.00065)
        pigment -= spot(.03,.004,.014,.004)[:,None]*[.12,.14,.15]
    points[:,2] += depth
    return points, faces, tex, np.clip(pigment,0,1), expressions


def trimmed_beard(face, triangles, centre, surface, near):
    """Fit the short beard to Timur's cheeks, chin and upper lip."""
    points, faces, colours = [], [], []
    origin = centre-[0,0,.062]
    a,b,c = (face[triangles]-origin).transpose(1,0,2)
    ab, ac = b-a, c-a
    def radius(angle,y):
        # Intersect the cheek along a horizontal ray. Use the outermost
        # crossing on the skin, never the cavity behind the lips.
        sn,cs = np.sin(angle), np.cos(angle)
        ax = a[:,0]*cs-a[:,2]*sn
        bx = ab[:,0]*cs-ab[:,2]*sn
        cx = ac[:,0]*cs-ac[:,2]*sn
        det = bx*ac[:,1]-cx*ab[:,1]
        det[np.abs(det)<1.e-12] = np.nan
        v = (-ax*ac[:,1]-cx*(y-a[:,1]))/det
        w = (bx*(y-a[:,1])+ax*ab[:,1])/det
        valid = (v>=0)&(w>=0)&(v+w<=1)
        p = a[valid]+v[valid,None]*ab[valid]+w[valid,None]*ac[valid]
        return (p[:,0]*sn+p[:,2]*cs).max(initial=0)

    def sample(point,tone,i,j,stride):
        k=len(points)
        points.append(point)
        colours.append([tone,tone*.78,tone*.62,1])
        if i and j:
            faces.extend([(k-stride-1,k-stride,k),(k-stride-1,k,k-1)])

    count=81 if near else 41
    for i,angle in enumerate(np.linspace(-1.43,1.43,count)):
        u=abs(angle)
        crest=np.interp(u,[0,.15,.25,.33,.41,.58,.82,1.,1.16,1.25,1.33,1.43],
                       [-.077,-.081,-.084,-.074,-.061,-.055,-.045,-.032,-.023,.008,.019,-.050])
        crest+=.00075*np.sin(134*angle)
        base=-.132+.060*np.sin(u)**2
        for j,t in enumerate([0,.045,.125,.26,.42,.6,.77,.9,.97,1]):
            y=crest+(base-crest)*t
            r=radius(angle,y)
            fullness=np.clip(min(t,1-t)*9,0,1)*np.clip((1.43-u)*9,0,1)
            r+=-.002+fullness*(.0075+.0007*np.sin(63*angle+3*t)+.006*t)
            tone=.019+.005*np.sin(119*angle+t*2)+.009*(1-t)+.003*np.cos(73*angle+7*t)
            sample(origin+[r*np.sin(angle),y,r*np.cos(angle)],tone,i,j,10)
    for side in (-1,1):
        for i,u in enumerate(np.linspace(0,1,39 if near else 19)):
            x=centre[0]+side*(.0001+.031*u)
            y=centre[1]-.050-.015*u**2
            for j,t in enumerate(np.linspace(0,1,6)):
                v=y-t*(.007+.005*np.sin(np.pi*u))
                z=surface(x,v)+.0017+.003*np.sin(np.pi*t)
                sample([x,v,z],.024+.011*np.cos(86*u+t),i,j,6)
    return points,faces,colours
