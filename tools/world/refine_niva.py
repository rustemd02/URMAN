"""Finish the project-authored Niva without rebaking its interactive rig.

python3 tools/world/refine_niva.py original_niva.glb game/assets/generated/urman_niva.glb
Input is the Blender export from revision 9909906 (SHA-256 below). Requires
NumPy. Work in vehicle metres, front = -Z. Repack only changed body surfaces.
"""
from pathlib import Path
import hashlib
import json
import struct
import sys

import numpy as np


SOURCE = "bbb288b79683f989d708187951bd5285c7380b619a808a73a7e8b84d748a35ca"
BLACK, PAINT, PLASTIC, RUBBER, AMBER, SEAL, STEEL, IRON, GUTTER = range(9)
CHROME, LIGHT = 11, 14


def unit(a):
    return a / np.linalg.norm(a, axis=-1, keepdims=True)


def islands(vertices, faces):
    # Blender splits UV borders, sharp normals and paint variations. Identify
    # a piece using its welded positions, then keep the original attributes.
    _, ids = np.unique(vertices.round(5), axis=0, return_inverse=True)
    ids = ids.ravel()
    parent = list(range(ids.max()+1))

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for a,b,c in ids[faces]:
        for other in (b,c):
            x,y = root(a),root(other)
            parent[max(x,y)] = min(x,y)
    labels = np.array([root(i) for i in ids[faces[:,0]]])
    for key in np.unique(labels):
        selection = labels == key
        yield selection, np.unique(faces[selection])


class Body:
    def __init__(self, source):
        data = Path(source).read_bytes()
        if hashlib.sha256(data).hexdigest() != SOURCE:
            raise ValueError("Expected the original project Niva Blender export")
        header, = struct.unpack_from("<I", data, 12)
        self.doc = json.loads(data[20:20+header])
        self.original = data[28+header:]
        self.node = next(n for n in self.doc["nodes"] if n["name"] == "NivaBody")
        self.pivot = np.array(self.node["translation"])
        self.slots = self.doc["meshes"][self.node["mesh"]]["primitives"]
        self.parts = {}
        self.modified = {}

    def array(self, index):
        a = self.doc["accessors"][index]
        view = self.doc["bufferViews"][a["bufferView"]]
        dtype = {5123:"<u2",5126:"<f4"}[a["componentType"]]
        return np.frombuffer(self.original, dtype, offset=view["byteOffset"],
            count=view["byteLength"]//np.dtype(dtype).itemsize).reshape(a["count"], -1)

    def cut(self, slot):
        p = self.slots[slot]
        v,n,uv,col = [self.array(p["attributes"][k]) for k in ("POSITION","NORMAL","TEXCOORD_0","COLOR_0")]
        v = v + self.pivot
        f = self.array(p["indices"]).reshape(-1,3)
        keep = np.ones(len(f),bool)
        for group,idx in islands(v,f):
            x,y,z = v[idx].mean(axis=0)
            # Preserve the continuous Blender coach loft, cowl, roof-rack
            # mountings, lights and service parts. Retire only old overlays.
            if slot == PAINT and len(idx) < 3000:
                keep[group] = False
            elif slot == SEAL and (abs(x) > .79 and y < 1.01 or z < -.72):
                keep[group] = False
            elif slot == PLASTIC and z < -1.99 and abs(x) < .01:
                keep[group] = False
            elif slot == BLACK and z < -1.95 and .8 < y < 1.1:
                keep[group] = False
            elif slot == AMBER and z < -1.9:
                v[idx,1] += .182
                v[idx,2] -= .014
            elif slot in (LIGHT,CHROME) and z < -1.95:
                v[idx,1] -= .093
                v[idx,2] -= .012
        f = f[keep]
        used, order = np.unique(f.ravel(), return_inverse=True)
        self.parts[slot] = [(v[used],n[used],uv[used],col[used],order.reshape(-1,3))]

    def emit(self, slot, v, n, f):
        if slot not in self.parts:
            self.cut(slot)
        v,n = np.reshape(v,(-1,3)), np.reshape(n,(-1,3))
        # Same soft earth shading as the original vertex-colour pass.
        earth = np.clip((.78-v[:,1])/.49, 0, 1)[:,None]
        color = (65535*(1-earth*np.array([.38,.42,.49,0]))).round()
        self.parts[slot].append((v,n,v[:,[0,2]],color,np.asarray(f).reshape(-1,3)))

    def skin(self, slot, grid, loop=False, reverse=False, caps=False):
        # Loft a set of rings. Derivative normals keep the long flat panels
        # independent of triangle diagonals and the short edge radii.
        p = np.asarray(grid)
        du = np.gradient(p,axis=0)
        dv = (unit(np.roll(p,-1,axis=1)-p)+unit(p-np.roll(p,1,axis=1))
              if loop else np.gradient(p,axis=1))
        n = unit(np.cross(du,dv))
        rows,cols = p.shape[:2]
        ids = np.arange(rows*cols).reshape(rows,cols)
        a,b = ids[:-1],ids[1:]
        c,d = np.roll(b,-1,1),np.roll(a,-1,1)
        faces = np.stack((a,b,c,a,c,d),axis=-1)
        if not loop:
            faces = faces[:,:-1]
        faces = faces.reshape(-1,3)
        self.emit(slot,p,-n if reverse else n,faces[:,::-1] if reverse else faces)
        if caps:
            for end in (0,-1):
                edge = p[end]
                centre = edge.mean(axis=0)
                v = np.vstack((edge,centre))
                q = np.arange(cols)
                f = np.column_stack((q,(q+1)%cols,np.full(cols,cols)))
                normal = unit(np.cross(edge-centre,np.roll(edge,-1,axis=0)-centre).sum(axis=0))
                if normal @ (centre-p[-1-end].mean(axis=0)) < 0:
                    normal, f = -normal,f[:,::-1]
                self.emit(slot,v,np.tile(normal,(cols+1,1)),f)

    def rail(self, slot, points, radius, sides=8):
        line = np.array(points,float)
        tangents = unit(np.gradient(line,axis=0))
        ref = np.eye(3)[np.argmin(np.max(abs(tangents),axis=0))]
        right = unit(np.cross(tangents,ref))
        out = np.cross(right,tangents)
        theta = np.arange(sides)*2*np.pi/sides
        ring = right[:,None,:]*np.cos(theta)[:,None]+out[:,None,:]*np.sin(theta)[:,None]
        self.skin(slot,line[:,None,:]+ring*radius,loop=True,caps=True)

    def write(self, destination):
        for slot,parts in self.parts.items():
            pos,norm,uv,col,faces = zip(*parts)
            base = np.cumsum([0]+[len(v) for v in pos[:-1]])
            f = np.vstack([rows+offset for rows,offset in zip(faces,base)])
            v = np.vstack(pos)-self.pivot
            n = np.vstack(norm)
            # The export had coincident triangles at the lens poles and
            # under the plates. Do not retain zero-area faces on import.
            a,b,c = v.astype(np.float32)[f].transpose(1,0,2)
            f = f[np.linalg.norm(np.cross(b-a,c-a),axis=1)>1e-10]
            if len(v)>65535 or not np.isfinite(n).all():
                raise ValueError(f"Invalid surface {slot}")
            p = self.slots[slot]
            for k,values in zip(("POSITION","NORMAL","TEXCOORD_0","COLOR_0"),(v,n,np.vstack(uv),np.vstack(col))):
                self.modified[p["attributes"][k]] = values
            self.modified[p["indices"]] = f.reshape(-1,1)
        binary = bytearray()
        for i,accessor in enumerate(self.doc["accessors"]):
            view = self.doc["bufferViews"][accessor["bufferView"]]
            original = self.array(i)
            values = np.asarray(self.modified.get(i,original),dtype=original.dtype)
            view.update(byteOffset=len(binary),byteLength=values.nbytes)
            accessor["count"] = len(values)
            if "min" in accessor:
                accessor.update(min=values.min(axis=0).tolist(),max=values.max(axis=0).tolist())
            binary.extend(values.tobytes())
            binary.extend(bytes(-len(binary)%4))
        corners = sum(self.doc["accessors"][s["indices"]]["count"] for s in self.slots)
        self.node["extras"].update(urman_triangle_corners=corners,
            urman_body_finish="tools/world/refine_niva.py")
        self.doc["buffers"][0]["byteLength"] = len(binary)
        js = json.dumps(self.doc,separators=(",",":")).encode()
        js += b" "*(-len(js)%4)
        blob = struct.pack("<4sIII4s",b"glTF",2,28+len(js)+len(binary),len(js),b"JSON")
        Path(destination).write_bytes(blob+js+struct.pack("<I4s",len(binary),b"BIN\0")+binary)


def rounded(xlo,xhi,zlo,zhi,r,steps=4):
    # Four corner arcs and long flats. Radius is constrained independently
    # of sampling so seams cannot double back at the narrow end of a pillar.
    r = min(r,.48*(xhi-xlo),.48*(zhi-zlo))
    result = []
    for i,(x,z) in enumerate(((xhi-r,zhi-r),(xlo+r,zhi-r),(xlo+r,zlo+r),(xhi-r,zlo+r))):
        for angle in np.linspace(i*np.pi/2,(i+1)*np.pi/2,steps+1):
            result.append((x+r*np.cos(angle),z+r*np.sin(angle)))
    return np.array(result)


def pressing(body, slot, rings, mirror=1):
    grid = []
    for y,xlo,xhi,zlo,zhi,r in rings:
        edge = rounded(xlo,xhi,zlo,zhi,r)
        grid.append(np.column_stack((mirror*edge[:,0],np.full(len(edge),y),edge[:,1])))
    body.skin(slot,grid,loop=True,caps=True,reverse=mirror<0)


def arch(body, side, axle):
    # Rolled flange. Return inside the wheel well and bury the outer edge
    # inside the original wing. Both ends turn down into the rocker panel.
    section = [(.798,.474),(.811,.468),(.816,.455),(.829,.439),(.846,.426),
               (.854,.416),(.855,.409),(.852,.402),(.841,.396),(.807,.392),(.778,.388)]
    angles = np.linspace(.265,np.pi-.265,41)
    grid = []
    for t in angles:
        grid.append([(side*x,.345+r*np.sin(t),axle+r*np.cos(t)) for x,r in section])
    # At the crown du points towards -Z, dv towards -Y, outside is side X.
    body.skin(PAINT,grid,reverse=side>0)
    # A dark inner fold stops before the physical tyre (radius 345 mm).
    inner = [[(side*x,.345+r*np.sin(t),axle+r*np.cos(t))
              for x,r in ((.832,.391),(.798,.383),(.740,.381),(.630,.382))] for t in angles]
    body.skin(RUBBER,inner,reverse=side>0)
    for end in (0,-1):
        p = np.array(grid[end])
        # Each flange folds back into the arch, tapering to a flush edge.
        inset = p.copy()
        inset[:,0] = side*(.775+.16*(abs(inset[:,0])-.775))
        inset[:,1] = .491 + .28*(inset[:,1]-.453)
        body.skin(PAINT,[p,inset],reverse=(end==0)!=(side>0))


def dress_shell(body):
    # Crown the bonnet and increase the plan radius of the two stamped
    # corners, smoothly going to zero at the headlamps and window cowl.
    # This preserves the source shell topology and all of its hard edges.
    body.cut(PAINT)
    v,n,uv,col,f = body.parts[PAINT][0]

    def shape(points):
        x,y,z = points.T
        corner = np.clip((abs(x)-.64)/.178,0,1)**2
        fore = np.clip((-z-1.715)/.27,0,1)**2
        aft = np.clip((z-1.65)/.212,0,1)**2
        crown = np.maximum(0,1-(x/.755)**2)**2
        rise = np.maximum(0,1-((z+1.35)/.59)**2)**2
        lift = .016*crown*rise*np.clip((y-.925)/.11,0,1)
        return np.column_stack((x,y+lift,z+corner*(.053*fore-.036*aft)))

    # Inverse transpose of the local deformation keeps the highlights
    # aligned to the new stamped surface, including split normal islands.
    eps = np.eye(3)*.0001
    jac = np.stack([(shape(v+d)-shape(v-d))/.0002 for d in eps],axis=1)
    normals = unit(np.linalg.solve(jac,n[:,:,None])[:,:,0])
    body.parts[PAINT][0] = (shape(v),normals,uv,col,f)


def greenhouse(body):
    # A rolled roof lip covers the headliner, weather strips and pillar
    # ends. The original pressed snow and roof rack still sit on the crown.
    pressing(body,PAINT,[
        (1.640,-.701,.701,-.286,1.519,.057),
        (1.618,-.716,.716,-.310,1.540,.062),
        (1.615,-.725,.725,-.318,1.547,.067),
        (1.621,-.750,.750,-.331,1.559,.073),
        (1.640,-.761,.761,-.338,1.565,.080),
        (1.658,-.759,.759,-.336,1.561,.083),
        (1.674,-.748,.748,-.323,1.548,.085),
        (1.687,-.720,.720,-.295,1.520,.090),
        (1.693,-.661,.661,-.235,1.460,.093)])
    pressing(body,PAINT,[(1.074,-.751,.751,-.747,-.65,.032),
                         (1.11,-.787,.787,-.725,-.641,.03),
                         (1.131,-.777,.777,-.707,-.65,.023)])
    pressing(body,PAINT,[(1.075,-.755,.755,1.768,1.838,.031),
                         (1.109,-.782,.782,1.758,1.835,.034),
                         (1.133,-.76,.76,1.774,1.818,.022)])
    for side in (-1,1):
        pressing(body,PAINT,[
            (1.074,.710,.787,-.716,1.804,.035),
            (1.090,.719,.799,-.709,1.813,.033),
            (1.112,.730,.795,-.700,1.813,.028),
            (1.120,.740,.786,-.687,1.803,.020)],side)
        pressing(body,PAINT,[
            (1.075,.716,.790,-.746,-.585,.028),
            (1.108,.717,.807,-.739,-.604,.026),
            (1.171,.717,.799,-.692,-.579,.023),
            (1.566,.687,.764,-.394,-.293,.022),
            (1.613,.680,.759,-.360,-.244,.024),
            (1.649,.682,.751,-.323,-.212,.027)],side)
        pressing(body,PAINT,[
            (1.090,.721,.794,.450,.561,.020),
            (1.134,.725,.802,.465,.550,.015),
            (1.577,.681,.763,.466,.549,.015),
            (1.646,.670,.750,.441,.575,.020)],side)
        pressing(body,PAINT,[
            (1.077,.696,.783,1.322,1.820,.036),
            (1.117,.701,.801,1.316,1.830,.038),
            (1.165,.703,.798,1.324,1.806,.041),
            (1.562,.660,.763,1.291,1.598,.044),
            (1.622,.659,.758,1.272,1.567,.043),
            (1.649,.659,.750,1.25,1.543,.042)],side)
        # Rear cabin pressure relief louvers, with rake following the hatch.
        for j in range(5):
            y = 1.32+.031*j
            x = side*(.786-.088*(y-1.32))
            body.rail(BLACK,[(x,y,1.392),(x,y,1.589-.016*j)],.009)
        body.rail(SEAL,[(side*.800,1.114,-.645),(side*.800,1.114,1.344)],.008)
        body.rail(GUTTER,[(side*.755,1.637,-.267),(side*.764,1.643,-.204),
                          (side*.764,1.643,1.46),(side*.750,1.634,1.521)],.010)

def bezel(body, slot, x, y, z, width, height, radius, depth):
    # Radiused inset with a rolled edge. Negative depth faces forwards.
    grid = []
    for amount,inset in ((0.,0.),(.64,0.),(.91,.17),(1.,.4)):
        w,h = width/2-inset*radius,height/2-inset*radius
        xy = rounded(x-w,x+w,y-h,y+h,radius*(1-inset),3)
        grid.append(np.column_stack((xy,np.full(len(xy),z+depth*amount))))
    body.skin(slot,grid,loop=True,caps=True,reverse=depth>0)


def front(body):
    # Move the signal lamps above the round optics. The grille has a
    # recessed field, eight longitudinal bars and a metal surround.
    bezel(body,BLACK,0,.832,-1.972,1.444,.224,.036,-.035)
    for y in (.728,.936):
        body.rail(STEEL,[(-.687,y,-2.008),(.687,y,-2.008)],.006)
    for y in np.linspace(.749,.915,8):
        body.rail(STEEL,[(-.443,y,-2.011),(.443,y,-2.011)],.006)
    for x in (-.38,-.24,-.1,.1,.24,.38):
        body.rail(PLASTIC,[(x,.74,-2.009),(x,.924,-2.009)],.005)
    bezel(body,BLACK,0,.832,-2.012,.094,.069,.012,-.012)
    for side in (-1,1):
        cx = .56*side
        bezel(body,SEAL,cx,.972,-1.976,.151,.060,.012,-.029)
        # Three concentric rolled rings around the original glass and lens.
        for slot,radius,z,thickness in (
            (RUBBER,.098,-2.008,.009),
            (CHROME,.089,-2.025,.0045),
            (IRON,.080,-2.027,.0026)):
            grid = []
            for t in np.linspace(0,2*np.pi,41):
                ring = []
                for angle in np.arange(8)*np.pi/4:
                    r = radius+thickness*np.cos(angle)
                    ring.append((cx+r*np.cos(t),.832+r*np.sin(t),z+thickness*np.sin(angle)))
                grid.append(ring)
            body.skin(slot,grid,loop=True)
        for x in (.035,.059):
            for sign in (-1,1):
                h = np.sqrt(.072**2-x*x)
                body.rail(CHROME,[(cx+sign*x,.832-h,-2.033),(cx+sign*x,.832+h,-2.033)],.00125,6)
        # Bumper rub strip and the pressed aluminium return.
        body.rail(STEEL,[(side*.275,.635,-2.08),(side*.751,.635,-2.08),
                          (side*.782,.635,-2.07),(side*.796,.635,-2.058)],.009)
        body.rail(STEEL,[(side*.02,.640,1.979),(side*.741,.640,1.979),
                          (side*.783,.640,1.965)],.009)


def shut_lines(body):
    # Sample the original outer panels. Unlike a straight bar this keeps
    # the reveal visible around the top crease and door sill.
    body_mesh,_,_,_,faces = body.parts[PAINT][0]
    tri = body_mesh[faces]

    def project(p,axis):
        u,v = [i for i in range(3) if i!=axis]
        a,b,c = tri[:,0],tri[:,1],tri[:,2]
        du,dv = p[u]-a[:,u],p[v]-a[:,v]
        bu,bv = b[:,u]-a[:,u],b[:,v]-a[:,v]
        cu,cv = c[:,u]-a[:,u],c[:,v]-a[:,v]
        det = bu*cv-bv*cu
        det[abs(det)<1e-12] = np.nan
        s,t = (du*cv-dv*cu)/det,(bu*dv-bv*du)/det
        ok = (s>=-1e-6)&(t>=-1e-6)&(s+t<=1+1e-6)
        if not ok.any():
            raise ValueError(f"No original body under {p}")
        result = a[:,axis]+s*(b[:,axis]-a[:,axis])+t*(c[:,axis]-a[:,axis])
        p[axis] = result[ok].max()+.001
        return p

    for side in (-1,1):
        edge = []
        for y in (.515,.53,.61,.8,.904,.950,.975,.995,1.012,1.052,1.082,1.095):
            x = project([0,y,.49],0)[0]
            edge.append((x*side,y))
        for z in (-.645,.49):
            body.rail(SEAL,[(x,y,z) for x,y in edge],.0048)
        body.rail(SEAL,[(side*.804,.518,-.645),(side*.804,.518,.49)],.004)
        # Door and quarter-panel protection, interrupted at the door seam.
        for start,end in ((-.682,-.661),(-.628,.475),(.506,.615)):
            body.rail(PLASTIC,[(side*.813,.669,start),(side*.813,.669,end)],.012)
        for axle in (-1.18,1.1):
            arch(body,side,axle)
    hood = [(-.692,-.754),(-.692,-1.84),(-.686,-1.894),(-.672,-1.918),
            (-.640,-1.93),(-.55,-1.93),(-.28,-1.93),(0,-1.93)]
    hood += [(-x,z) for x,z in hood[-2::-1]]
    body.rail(SEAL,[project([x,0,z],1) for x,z in hood],.0035)
    # Two pressed swages running back towards the ventilation slots.
    for side in (-1,1):
        points = [project([side*x,0,z],1) for x,z in
                  ((.505,-1.872),(.513,-1.838),(.53,-1.55),(.565,-.946),(.565,-.85))]
        body.rail(PAINT,points,.0065)
        body.rail(SEAL,[(side*.539,.691,1.865),(side*.548,.738,1.864),
                         (side*.548,1.034,1.858),(side*.573,1.085,1.837)],.004)


if __name__ == "__main__":
    car = Body(sys.argv[1])
    for slot in (AMBER, LIGHT, 15):
        car.cut(slot)
    dress_shell(car)
    greenhouse(car)
    front(car)
    shut_lines(car)
    car.write(sys.argv[2])

