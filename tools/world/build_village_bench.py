"""Generate a freestanding 1.90 m village bench. Run from the repository root.
python3 tools/world/build_village_bench.py [output.glb]  (NumPy, Pillow)
The centre of the sitting surface is (0, .46, .05), facing +Z.
"""
from io import BytesIO
import json
from pathlib import Path
import struct
import sys
import numpy as np
from PIL import Image


def wood():
    # A separate length of oiled timber for every slat, including the two
    # arm pads. The annual rings curve around the knots in longitudinal cut.
    rng = np.random.default_rng(864)
    h, w = 80, 1280
    y, x = np.indices((h, w))
    def noise(cols, rows):
        a = rng.normal(size=(rows, cols)).astype('f')
        return np.asarray(Image.fromarray(a).resize((w, h), Image.Resampling.BICUBIC))

    rows = []
    for i in range(10):
        grain = noise(9, 3) * 1.55 + noise(20, 6) * .55
        knots = np.zeros_like(grain)
        for _ in range(rng.integers(1, 4)):
            u = (x - rng.integers(50, w - 50)) / rng.uniform(10, 23)
            v = (y - rng.integers(10, h - 10)) / rng.uniform(4, 8)
            rad = np.hypot(u, v)
            grain += 7 * np.exp(-(.3*u*u+.48*v*v)) * v
            knots += np.exp(-rad**2) * (43 + 22*np.cos(10*rad))
        phase = (y + grain + .025*noise(w,h)) * rng.uniform(.78, 1.34)
        growth = np.sin(phase + .36*np.sin(.22*phase))
        fibre = 3.2*noise(31,h) + 1.8*noise(160,h) + 1.6*noise(w,h)
        abrasion = np.clip(noise(65,h) - 1.6, 0, 1) * 13
        edges = np.clip((abs(y - h/2) - 28)/9, 0, 1)
        wear = edges*(6 + noise(48,15)*3) + abrasion
        tone = (rng.uniform(-8,8) + 5*noise(5,9) + 3*noise(18,31) +
                fibre - knots - 11*np.maximum(growth,0)**5 + wear)
        rows.append(np.clip([162,107,65]+tone[:,:,None]*[1,.89,.73],0,255))
    out = BytesIO()
    Image.fromarray(np.vstack(rows).astype('uint8')).save(out, 'JPEG', quality=91)
    return out.getvalue()


X, Y, Z = np.eye(3)


class Surface:
    def __init__(self):
        self.p, self.n, self.uv, self.faces = [], [], [], []

    def strip(self, rings, closed=True):
        base = len(self.p)
        count = len(rings[0])
        for i, ring in enumerate(rings):
            for pos, norm, uv in ring:
                self.p.append(pos)
                self.n.append(norm)
                self.uv.append(uv)
            if i:
                for j in range(count if closed else count-1):
                    a = base + (i-1)*count + j
                    b = base + (i-1)*count + (j+1)%count
                    self.faces.extend([(a,b,a+count), (b,b+count,a+count)])

    def plank(self, centre, axis, broad, length, width, thickness, slot):
        # Quarter-round arrises and a separate bevel on the sawn ends.
        normal = np.cross(axis, broad)
        rings = []
        end = length/2
        for along, bevel, slope in ((-end,.003,-1),(-end,.003,-.6),(-end+.003,0,0),
                                     (end-.003,0,0),(end,.003,.6),(end,.003,1)):
            ring = []
            for sign, side, corner in [(1,1,0),(-1,1,1),(-1,-1,2),(1,-1,3)]:
                for t in np.linspace(corner,corner+1,4)*np.pi/2:
                    r=.006-bevel
                    a = sign*(width/2-.006)+r*np.cos(t)
                    b = side*(thickness/2-.006)+r*np.sin(t)
                    pos = centre + axis*along + broad*a + normal*b
                    n = (normal*np.sin(t)+broad*np.cos(t))*np.sqrt(1-slope*slope)+axis*slope
                    uv = (.5+along*.51, (slot+.5+.86*a/width)/10)
                    ring.append((pos,n,uv))
            rings.append(ring)
        for start in (0,8):
            # One independent UV span across each broad face and side.
            broad_span, edge_span = [], []
            for ring in rings[1:-1]:
                broad_span.append([ring[(start+i)%16] for i in range(8)])
                side = []
                for i in [7,8]:
                    pos,n,(u,_) = ring[(start+i)%16]
                    v = .5 + (-1 if i==7 else 1)*.19
                    side.append((pos,n,(u,(slot+v)/10)))
                edge_span.append(side)
            self.strip(broad_span,False)
            self.strip(edge_span,False)
        for ring, sign in ((rings[0],-1),(rings[-1],1)):
            start=len(self.p)
            for pos,n,uv in ring[::sign]:
                self.p.append(pos)
                self.n.append(n)
                delta=pos-centre
                self.uv.append((.07+.8*(delta@normal),uv[1]))
            self.faces.extend((start,start+i,start+i+1) for i in range(1,len(ring)-1))

    def lathe(self, centre, axis, profile, segments=12):
        # Profile moves along axis, from the mounting surface to the cap.
        u = np.cross(axis,X if abs(axis[0])<.9 else Y)
        u /= np.linalg.norm(u)
        v = np.cross(axis,u)
        radial = [u*np.cos(t)+v*np.sin(t) for t in np.arange(segments)*2*np.pi/segments]
        rings=[]
        for height,radius,slope in profile:
            ring=[]
            for d in radial:
                ring.append((centre+axis*height+d*radius,
                             axis*slope+d*np.sqrt(1-slope*slope),(0,0)))
            rings.append(ring)
        self.strip(rings)
        for ring, sign in ((rings[0],-1),(rings[-1],1)):
            start=len(self.p)
            for pos,_,uv in ring[::sign]:
                self.p.append(pos)
                self.n.append(axis*sign)
                self.uv.append(uv)
            self.faces.extend((start,start+i,start+i+1) for i in range(1,segments-1))

    def tube(self, x, points, radius, bend=.042):
        # Round bends on a continuous steel tube in the YZ plane.
        points=np.array([[x,y,z] for y,z in points])
        samples=[points[0]]
        for a,b,c in zip(points,points[1:],points[2:]):
            length=min(bend,.45*np.linalg.norm(b-a),.45*np.linalg.norm(c-b))
            p=b+(a-b)*length/np.linalg.norm(b-a)
            q=b+(c-b)*length/np.linalg.norm(c-b)
            for t in np.linspace(0,1,7):
                samples.append((1-t)**2*p+2*t*(1-t)*b+t*t*q)
        samples.append(points[-1])
        tangent=np.diff(samples,axis=0)
        tangent/=np.linalg.norm(tangent,axis=1)[:,None]
        tangents=np.vstack([tangent[0],tangent[:-1]+tangent[1:],tangent[-1]])
        rings=[]
        for p,f in zip(samples,tangents):
            v=np.cross(f/np.linalg.norm(f),X)
            ring=[]
            for t in np.arange(12)*np.pi/6:
                normal=X*np.cos(t)+v*np.sin(t)
                ring.append((p+normal*radius,normal,(0,0)))
            rings.append(ring)
        self.strip(rings)
        for values,sign in [(rings[0],-1),(rings[-1],1)]:
            start=len(self.p)
            norm=sign*tangents[0 if sign<0 else -1]
            for p,_,uv in values[::sign]:
                self.p.append(p)
                self.n.append(norm)
                self.uv.append(uv)
            self.faces.extend((start,start+i,start+i+1) for i in range(1,len(values)-1))


def components():
    seat, back, arms, steel, fasteners = [Surface() for _ in range(5)]
    def bolt(p, axis):
        fasteners.lathe(p,axis,[(-.001,.010,0),(.001,.010,.25),(.002,.0075,.45),
                                (.004,.006,.84),(.005,.003,1)],10)

    spacing = .77
    for i in range(5):
        c = [.0,.441,-.146+.098*i]
        seat.plank(c,X,-Z,1.90,.088,.038,i)
        if i != 3:  # arm fixing plate covers this plank
            for x in [-spacing,spacing]:
                bolt(c+X*x+.019*Y,Y)

    tilt = np.deg2rad(12)
    up = Y*np.cos(tilt)-Z*np.sin(tilt)
    front = np.cross(X,up)
    start = np.array([0,.46,-.224])
    for i in range(3):
        c=start+up*(.116+.132*i)+front*.036
        back.plank(c,X,up,1.9,.116,.032,5+i)
        for x in [-spacing,spacing]:
            bolt(c+X*x+.016*front,front)
            fasteners.lathe(c+X*x-.054*front,-front,
                            [(0,.010,0),(.006,.010,0),(.007,.009,1)],6)

    # The two transverse runners support the five planks. A longitudinal
    # stretcher and short diagonal braces keep the frame square.
    steel.lathe(np.array([0,.382,.045]),X,[(-spacing,.021,0),(spacing,.021,0)])
    for side in (-1,1):
        x=side*spacing
        steel.tube(x,[(.011,-.214),(.40,-.133),(.40,.213),(.011,.269)],.022,.071)
        steel.tube(x,[(.26,-.161),(.375,-.206),(.87,-.311)],.020)
        for z in (-.214,.269):
            steel.lathe(np.array([x,0,z]),Y,[(0,.046,0),(.009,.046,.2),
                                            (.013,.039,1)],16)
            for offset in (-.032,.032):
                fasteners.lathe(np.array([x+offset,.012,z]),Y,[(0,.0078,0),
                                (.006,.0078,0),(.007,.0065,1)],6)
        # A bent lower tie and a V brace under each seat rail.
        steel.tube(x,[(.198,-.174),(.172,.033),(.198,.241)],.014)
        steel.tube(x,[(.397,-.090),(.151,.033),(.397,.162)],.012,.058)
        # A bolted strap ties the arm into both back boards across the gap.
        bracket=start+x*X+.182*up+.054*front
        steel.plank(bracket,X,up,.058,.099,.014,0)
        for offset in (-.033,.033):
            bolt(bracket+up*offset+front*.007,front)
        steel.tube(x,[(.647,-.206),(.647,.266),(.46,.157)],.017,.1)
        steel.lathe(np.array([x,.459,.157]),Y,[(0,.031,0),(.006,.031,.2),
                                               (.008,.025,1)],14)
        for offset in (-.023,.023):
            fasteners.lathe(np.array([x+offset,.466,.157]),Y,
                            [(0,.0056,0),(.004,.0056,0),(.005,.0046,1)],6)
        arms.plank(np.array([x,.674,-.006]),Z,X,.354,.068,.025,8+(side>0))
        for z in (-.132,.12):
            bolt(np.array([x,.6865,z]),Y)
    return [('Seat',seat,0),('Back',back,0),('ArmCaps',arms,0),
            ('Frame',steel,1),('Bolts',fasteners,2)]


def build(path):
    data=bytearray()
    nodes=[dict(name='VillageBench',children=[])]
    views, accessors, meshes = [],[],[]
    def view(payload):
        data.extend(bytes(-len(data)%4))
        views.append(dict(buffer=0,byteOffset=len(data),byteLength=len(payload)))
        data.extend(payload)
        return len(views)-1
    def add(a,dim,integer=False):
        a=np.array(a,dtype='<u2' if integer else '<f4').reshape(-1,dim)
        accessors.append(dict(bufferView=view(a.tobytes()),componentType=5123 if integer else 5126,
                              count=len(a),type='SCALAR' if dim==1 else f'VEC{dim}',
                              min=a.min(0).tolist(),max=a.max(0).tolist()))
        return len(accessors)-1
    for name,piece,material in components():
        assert len(piece.p)<65535
        attrs=dict(POSITION=add(piece.p,3),NORMAL=add(piece.n,3))
        if not material:
            attrs['TEXCOORD_0']=add(piece.uv,2)
        nodes[0]['children'].append(len(nodes))
        nodes.append(dict(name='VillageBench_'+name,mesh=len(meshes)))
        meshes.append(dict(name=name,primitives=[dict(attributes=attrs,material=material,
                                                       indices=add(piece.faces,1,True))]))
    materials=[
        dict(name='OiledLarch',pbrMetallicRoughness=dict(baseColorTexture=dict(index=0),
                                                        metallicFactor=0,roughnessFactor=.76)),
        dict(name='PaintedIron',pbrMetallicRoughness=dict(baseColorFactor=[.043,.061,.055,1],
                                                          metallicFactor=.26,roughnessFactor=.58)),
        dict(name='WornSteel',pbrMetallicRoughness=dict(baseColorFactor=[.191,.175,.139,1],
                                                       metallicFactor=.66,roughnessFactor=.42))]
    image=view(wood())
    data.extend(bytes(-len(data)%4))
    gltf=dict(asset=dict(version='2.0',generator='URMAN village bench'),scene=0,
              scenes=[dict(nodes=[0])],nodes=nodes,meshes=meshes,materials=materials,
              images=[dict(name='VillageBenchLarch',mimeType='image/jpeg',bufferView=image)],
              textures=[dict(source=0)],buffers=[dict(byteLength=len(data))],
              bufferViews=views,accessors=accessors)
    text=json.dumps(gltf,separators=(',',':')).encode()
    text+=b' '*(-len(text)%4)
    path.write_bytes(struct.pack('<4sIII4s',b'glTF',2,28+len(text)+len(data),len(text),b'JSON')
                     +text+struct.pack('<I4s',len(data),b'BIN\0')+data)


if __name__ == '__main__':
    build(Path(sys.argv[1] if len(sys.argv)>1 else 'game/assets/generated/village_bench.glb'))
