"""Rebuild the cast from the original rig, the MakeHuman CC0 base and the village atlas.

For a clothing-only revision run "python3 tools/world/village_people.py --wardrobe".
This uses the checked-in portraits, hands, motion, and inverse bind matrices.

For a new base (Python with NumPy and Pillow, MPFB2 data including
rigs/standard/{rig,weights}.default.json):
git show 1828bec:game/assets/generated/urman_character_kit_v2.glb > $PACK/body-input.glb
python3 tools/world/village_people.py $PACK
$PACK/mpfb-data is makehumancommunity/mpfb2 at 3dd4b202ab5c2f1ac47e391d89302e0258ca3803
(3dobjs and targets under LICENSE.ASSETS.md). mh-assets-cc0.zip is
https://files2.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip
"""
import sys, zipfile
import numpy as np, struct,json
from pathlib import Path
src=Path('game/assets/generated/urman_character_kit_v2.glb')
if len(sys.argv) != 2:
    raise SystemExit("usage: village_people.py --wardrobe | SOURCE_PACK")
wardrobe = sys.argv[1] == "--wardrobe"
pack = None if wardrobe else Path(sys.argv[1])
b = (src if wardrobe else pack/'body-input.glb').read_bytes()
l,=struct.unpack_from('<I',b,12)
d=json.loads(b[20:20+l])
out=bytearray(b[28+l:])
def arr(a):
    s=d['accessors'][a]
    v=d['bufferViews'][s['bufferView']]
    # A full portrait rebuild may have just replaced this accessor. Copy
    # the slice so a later put() can safely resize the backing buffer.
    return np.frombuffer(out,dtype={5126:'f',5125:'I',5123:'H',5121:'B'}[s['componentType']],offset=v.get('byteOffset',0)+s.get('byteOffset',0),count=s['count']*{'VEC3':3,'VEC4':4,'VEC2':2,'SCALAR':1,'MAT4':16}[s['type']]).reshape(s['count'],-1).copy()
m={n['name']:d['meshes'][n['mesh']] for n in d['nodes'] if 'mesh' in n}
def pos(name):
    return arr(m[name]['primitives'][0]['attributes']['POSITION'])
def put(x):
    x=np.asarray(x)
    if x.ndim==1: x=x[:,None]
    if x.dtype==np.float64: x=x.astype('f')
    ct={'f':5126,'I':5125,'H':5123,'B':5121}[x.dtype.char]
    assert np.isfinite(x).all()
    view=len(d['bufferViews'])
    d['bufferViews'].append(dict(buffer=0,byteOffset=len(out),byteLength=x.nbytes))
    out.extend(x.tobytes())
    out.extend(bytes(-len(out)%4))
    a=dict(bufferView=view,componentType=ct,count=len(x),type={1:'SCALAR',2:'VEC2',3:'VEC3',4:'VEC4',16:'MAT4'}[x.shape[1]])
    if ct==5126 and x.shape[1]==3:
        a.update(min=x.min(0).tolist(),max=x.max(0).tolist())
    d['accessors'].append(a)
    return len(d['accessors'])-1

# Strip dead accessors from the previous geometry and clips. Share exact
# copies of embedded PNGs with the already versioned texture files.
def compact(doc,blob):
    files = {} if wardrobe else {p.read_bytes(): p.name for p in src.parent.glob(src.stem + '_*.png')}
    views,accessors,payload=[],[],bytearray()
    remapped,packed={},{}
    def view(obj):
        old=doc['bufferViews'][obj['bufferView']]
        off=old.get('byteOffset',0)
        raw=bytes(blob[off:off+old['byteLength']])
        if 'mimeType' in obj and raw in files:
            obj.pop('bufferView')
            obj['uri']=files[raw]
            return
        if raw not in packed:
            packed[raw]=len(views)
            views.append(dict(old,byteOffset=len(payload)))
            payload.extend(raw)
            payload.extend(bytes(-len(payload)%4))
        obj['bufferView']=packed[raw]
    def use(obj,key):
        if key not in obj: return
        old=obj[key]
        if old not in remapped:
            acc=doc['accessors'][old].copy()
            view(acc)
            remapped[old]=len(accessors)
            accessors.append(acc)
        obj[key]=remapped[old]
    for img in doc['images']:
        if 'bufferView' in img: view(img)
    for mesh in doc['meshes']:
        for primitive in mesh['primitives']:
            use(primitive,'indices')
            for table in [primitive['attributes']]+primitive.get('targets',[]):
                for key in table: use(table,key)
    for skin in doc['skins']: use(skin,'inverseBindMatrices')
    for animation in doc['animations']:
        for sampler in animation['samplers']:
            use(sampler,'input')
            use(sampler,'output')
    doc['bufferViews']=views
    doc['accessors']=accessors
    return payload

def distant_portraits():
    """Keep the conversation likeness at walking distance without its morphs."""
    def subset(primitive, vertices, faces, positions=None):
        attrs = {key: put(arr(accessor)[vertices]) for key, accessor in primitive["attributes"].items()
                 if positions is None or key != "POSITION"}
        if positions is not None:
            attrs["POSITION"] = put(positions)
        return dict(material=primitive["material"], attributes=attrs,
                    indices=put(np.asarray(faces, dtype=np.uint16).reshape(-1)))

    def portrait(primitive, centre):
        # Merge nearby samples on the same skin, preserving texture islands.
        # A finer grid follows the eye sockets, lips and brow ridge. Across
        # an atlas seam the vertices share a point but retain separate UVs.
        attrs = primitive["attributes"]
        xyz = arr(attrs["POSITION"])
        uv = arr(attrs["TEXCOORD_0"])
        local = xyz-centre
        features = (local[:,2] > -.021) & (np.abs(local[:,0]) < .061) & (np.abs(local[:,1]+.027)<.060)
        mouth = features & (np.abs(local[:,0]) < .033) & (np.abs(local[:,1]+.052)<.016)
        sockets = features & (np.abs(np.abs(local[:,0])-.031)<.019) & (np.abs(local[:,1])<.012)
        pitch = np.where(sockets, .003, np.where(mouth, .004, np.where(features, .0085, .017)))
        grid = np.column_stack((pitch, np.rint(local/pitch[:,None])))
        _, groups = np.unique(grid, axis=0, return_inverse=True)
        groups = groups.reshape(-1)
        means = np.zeros((groups.max()+1,3))
        np.add.at(means,groups,xyz)
        means /= np.bincount(groups)[:,None]
        # Use the nearest original shading sample, including its authored
        # UV and neck weights. Never interpolate between distant UV charts.
        distance = np.linalg.norm(xyz-means[groups],axis=1)
        order = np.argsort(distance,kind="stable")
        charts = np.column_stack((groups,np.floor(uv*8)))
        _, first, remap = np.unique(charts[order],axis=0,return_index=True,return_inverse=True)
        vertices = order[first]
        remap = remap.reshape(-1)[np.argsort(order)]
        source = arr(primitive["indices"]).reshape(-1,3)
        corners = groups[source]
        distinct = (np.diff(np.sort(corners,axis=1),axis=1)>0).all(axis=1)
        _, unique = np.unique(np.sort(corners[distinct],axis=1),axis=0,return_index=True)
        used, faces = np.unique(remap[source[distinct][unique]],return_inverse=True)
        chosen = vertices[used]
        return subset(primitive, chosen, faces, means[groups[chosen]])

    def eyes(primitive):
        # gaze() cuts ten 32-segment rings, a highlight and a tapered brow
        # per eye. Keep the iris boundary even when the head is 12 pixels high.
        faces = []
        ring_size = 33
        brow_start = 10*ring_size+10
        eye_size = brow_start+19*2
        if d["accessors"][primitive["attributes"]["POSITION"]]["count"] != 2*eye_size:
            raise ValueError("Unexpected portrait gaze layout")
        for start in (0, eye_size):
            rings = [start+ring_size*i+np.arange(0,ring_size,4) for i in (0,2,4,5,7,9)]
            for a,b in zip(rings,rings[1:]):
                for i in range(8):
                    faces.extend(((a[i],a[i+1],b[i]),(a[i+1],b[i+1],b[i])))
            for i in range(start+brow_start,start+eye_size-2,6):
                faces.extend(((i,i+1,i+6),(i+1,i+7,i+6)))
        used, index = np.unique(faces,return_inverse=True)
        return subset(primitive, used, index)

    for name in ("Mansur","Gulsina","Alsu","PhoneGuy","Naila","Rinat","Tamara","Resident","TimurHazrat"):
        # The source body carries a second generic head beside the hands.
        # Keep the hands and their rig, replacing only the visible portrait.
        head = name+("_Head" if name=="Tamara" else "_FaceBrows")
        gaze = name+"_FaceEyes"
        centre = pos(gaze+"_LOD0").mean(0)
        body = name+"_Body_LOD1"
        prim = m[body]["primitives"][0]
        tri = arr(prim["indices"]).reshape(-1,3)
        hands = tri[(abs(pos(body)[tri,0]-centre[0]) > .32).all(axis=1)]
        if not len(hands):
            raise ValueError(f"No hand geometry on {body}")
        prim["indices"] = put(hands.flatten())
        m[head+"_LOD1"]["primitives"] = [portrait(m[head+"_LOD0"]["primitives"][0],centre)]
        m[gaze+"_LOD1"]["primitives"] = [eyes(m[gaze+"_LOD0"]["primitives"][0])]
        for variant in ("Kid", "Older"):
            child = name+"_"+variant+"Face"
            if child+"Brows_LOD0" not in m:
                continue
            centre = pos(child+"Eyes_LOD0").mean(0)
            m[child+"Brows_LOD1"]["primitives"] = [portrait(m[child+"Brows_LOD0"]["primitives"][0],centre)]
            m[child+"Eyes_LOD1"]["primitives"] = [eyes(m[child+"Eyes_LOD0"]["primitives"][0])]


def write_kit(doc, payload):
    if not wardrobe:
        # Downsample the original topology. The conversation meshes then
        # get a separate curvature pass while keeping all eight expressions.
        distant_portraits()
        finish_faces()
    out=compact(doc,payload)
    doc['buffers'][0]['byteLength']=len(out)
    js=json.dumps(doc,separators=(',',':')).encode()
    js+=b' '*(-len(js)%4)
    result = (struct.pack('<4sIII4s',b'glTF',2,len(js)+len(out)+28,len(js),b'JSON')+
                    js+struct.pack('<I4s',len(out),b'BIN\0')+out)
    # A failed export must never leave a truncated resource for Studio.
    from tempfile import NamedTemporaryFile
    candidate = NamedTemporaryFile(dir=src.parent, suffix=".tmp", delete=False)
    path = Path(candidate.name)
    try:
        with candidate:
            candidate.write(result)
        path.chmod(0o644)
        path.replace(src)
    finally:
        path.unlink(missing_ok=True)


from village_tailor import tailor
if wardrobe:
    tailor(d, arr, put, wardrobe_only=True)
    write_kit(d, out)
    sys.exit(0)


mh = pack/'mpfb-data/src/mpfb/data'
verts=[]; uvs=[]; groups={}
for line in (mh/'3dobjs/base.obj').read_text().splitlines():
    tok=line.split()
    if not tok: continue
    if tok[0]=='v': verts.append(list(map(float,tok[1:4])))
    elif tok[0]=='vt': uvs.append([float(tok[1]),1-float(tok[2])])
    elif tok[0]=='g': group=groups.setdefault(tok[1],[])
    elif tok[0]=='f':
        v=[tuple(int(t)-1 for t in s.split('/')[:2]) for s in tok[1:]]
        for k in range(1,len(v)-1): group.append([v[0],v[k],v[k+1]])
base=np.array(verts)
def morph(path):
    t=np.loadtxt(mh/('targets/'+path+'.target.gz'))
    out=np.zeros_like(base)
    out[t[:,0].astype(int)]=t[:,1:]
    return out
def ids(g):
    return np.unique(np.array(groups[g])[:,:,0])
eye=ids('joint-l-eye')

def material(name,uri=None,colors=None):
    pbr=dict(metallicFactor=0,roughnessFactor=.77)
    if uri:
        pbr['baseColorTexture']=dict(index=len(d['textures']))
        d['textures'].append(dict(source=len(d['images'])))
        d['images'].append(dict(uri=uri))
    if colors: pbr['baseColorFactor']=colors
    d['materials'].append(dict(name=name,pbrMetallicRoughness=pbr,doubleSided=True))
    return len(d['materials'])-1

skins={}
with zipfile.ZipFile(pack/'mh-assets-cc0.zip') as archive:
    for age in ['old','young']:
        for sex in ['female','male']:
            path=f'skins/{age}_caucasian_{sex}/{age}_lightskinned_{sex}_diffuse.png'
            file=src.parent/f'portrait_{sex}_{age}.png'
            if sex=='female' and age=='old':
                file=src.parent/'urman_character_kit_v2_old_lightskinned_female_diffuse.png'
            elif not file.exists():
                file.write_bytes(archive.read(path))
            skins[sex,age]=material(f'portrait_{sex}_{age}',file.name)
cap=material('KazanCap','../textures/painterly/village_clothes.png')
eyes=material('PortraitEyes')
def normals(p,t):
    n=np.zeros_like(p)
    a,b,c=p[t].transpose(1,0,2)
    cross=np.cross(b-a,c-a)
    for k in range(3): np.add.at(n,t[:,k],cross)
    return n/np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-12)

def sculpt(name,p,t,mat,uv=None,color=None,expressions=None,neck=None):
    p=np.asarray(p,dtype='f')
    t=np.asarray(t,dtype='H')
    joint=np.zeros((len(p),4),'H')
    weight=np.zeros((len(p),4),'f')
    joint[:,0]=6
    weight[:,0]=1
    if neck is not None:
        w=np.clip((neck-p[:,1]-.087)/.058,0,1)
        joint[:,1]=5
        weight[:,1]=w
        weight[:,0]=1-w
    normal=normals(p,t)
    attr=dict(POSITION=put(p),NORMAL=put(normal),WEIGHTS_0=put(weight),JOINTS_0=put(joint))
    if uv is not None: attr['TEXCOORD_0']=put(np.asarray(uv,'f'))
    if color is not None: attr['COLOR_0']=put(np.asarray(color,'f'))
    prim=dict(attributes=attr,material=mat,indices=put(t.flatten()))
    if expressions:
        prim['targets']=[dict(POSITION=put(dp),NORMAL=put(normals(p+dp,t)-normal)) for dp in expressions.values()]
        m[name].update(weights=[0.0]*len(expressions),extras=dict(targetNames=list(expressions)))
    m[name]['primitives']=[prim]

def ribbon(t,first,steps):
    for i in range(first,first+steps):
        j=i+steps+1
        t.extend([(i,i+1,j),(j,i+1,j+1)])

def hat(name,c,tilt):
    p,t,uv=[],[],[]
    # Sewn rim, inset edge piping, tapered side, gently domed velvet crown.
    # Four UV islands follow the circumference at the same texel density as
    # the height of the embroidery. Duplicate seams instead of crossing tiles.
    for panel in range(4):
        for y,r,v in [(.031,.93,.87),(.032,1,.864),(.035,1.012,.855),(.037,1,.837),
                      (.080,.955,.663),(.082,.96,.636),(.085,.94,.624),(.096,.72,.59),(.105,.32,.55),(.106,.001,.54)]:
            if y>.031: ribbon(t,len(p)-21,20)
            for u in np.linspace(0,1,21):
                a=(panel+u)*np.pi/2
                x,z=-np.sin(a)*.087*r,-np.cos(a)*.114*r
                p.append(c+[x,y+tilt*z,z-.072])
                uv.append([.002+.496*u,v])
    sculpt(name,p,t,cap,uv)

def gaze(name,centers,skin,gray,contrast):
    p,t,col=[],[],[]
    child = '_KidFaceEyes' in name or '_OlderFaceEyes' in name
    # Aim the pupils through the lid opening without shifting the eyeball.
    pitch = -.093 if name.startswith(('Mansur_', 'TimurHazrat_')) else -.041 if gray else 0
    sn,cs = np.sin(pitch),np.cos(pitch)
    for c in centers:
        # Concentric iris, limbus, pupil and sclera, no alpha planes.
        for theta,rgb in [(0.001,[.007,.005,.004]),(.206,[.01,.006,.003]),(.24,[.145,.066,.028]),
                          (.357,[.07,.037,.015]),(.414,[.024,.016,.009]),(.432,[.56,.489,.44]),
                          (.65,[.58,.54,.48]),(.96,[.48,.415,.38]),(1.33,[.36,.26,.23]),(1.88,[.27,.20,.18])]:
            if theta<=.432:
                if child:
                    theta *= 1.16 if '_Kid' in name else 1.105
                elif name=='Alsu_FaceEyes_LOD0':
                    theta *= 1.067
            if theta>.01: ribbon(t,len(p)-33,32)
            for u in np.linspace(0,2*np.pi,33):
                x,y=np.sin(theta)*np.cos(u),-np.sin(theta)*np.sin(u)
                z=np.cos(theta)
                p.append(c+np.array([.0149*x,.0143*(cs*y+sn*z),.0157*(cs*z-sn*y)]))
                # The upper lid shades the iris. Keep a dark limbus, fine
                # radial spokes, and a small reflected light in each pupil.
                colour = np.array(rgb)
                if .22 < theta < .4:
                    colour *= (.78-.38*np.sin(u)+.14*np.cos(13*u+.8))
                if theta > .42:
                    colour *= .58*np.clip(.85-y*.70,.39,1)
                elif theta>.22:
                    colour *= .66
                col.append([*colour,1])
        edge=len(p)
        for a in np.linspace(0,2*np.pi,10):
            p.append(c+[.0018+.00094*np.cos(a),.0017+.0143*sn+.00086*np.sin(a),.0158])
            col.append([.79,.74,.66,1])
        for k in range(1,8): t.append((edge,edge+k,edge+k+1))
        sign=1 if c[0]>centers[:,0].mean() else -1
        # Project onto the real forehead in bind pose. Nearest vertices alone
        # put short stretches of brow below the skin between eye socket rings.
        surface=front_surface(skin)
        start=len(p)
        for u in np.linspace(0,1,19):
            x=c[0]+sign*(u-.465)*.045
            y=c[1]+.016+.005*np.sin(u*np.pi-.38)-.002*u
            if gray: y+=.004*(1-u)-.003*u
            if child:
                # The medial brow sits a little higher and farther
                # from the lid than on the adult donor.
                y+=.0025+.004*(1-u)+.001*np.cos(u*4)
                x-=sign*(u-.5)*.004
            thickness=(.0037-.0033*u*u)*contrast*(.28+.72*min(1,u*7))
            for side in (-1,1):
                yy=y+side*thickness*(1+.11*np.sin(u*48+side))
                z=surface(x,yy)
                p.append([x,yy,z+(.0027 if gray else .0016)])
                tint=np.array([.125,.10,.079] if gray else [.031,.016,.009])
                if child:
                    tint=np.array([.084,.041,.018] if name.startswith('PhoneGuy_Kid') else [.052,.029,.016])
                col.append([*(tint*(1+.25*np.sin(41*u)+.27*side)),1])
            i=len(p)-4
            if i>=start: t.extend([(i,i+1,i+2),(i+1,i+3,i+2)])
    sculpt(name,p,t,eyes,color=col)

faces=np.array(groups['body'])
f=base[faces[:,:,0]]
faces=faces[(f[:,:,1].min(1)>5.80)&(abs(f[:,:,0]).max(1)<1.07)]
pairs,tris=np.unique(faces.reshape(-1,2),axis=0,return_inverse=True)
vertices=pairs[:,0]
faceUV=np.asarray(uvs)[pairs[:,1]]
def exp(name):
    return morph('expression/units/caucasian/'+name)[vertices]
# Talk shapes articulate the lips. The actual opening of the mouth
# comes from the jaw joint so tongue and teeth travel with the mandible.
expr={'Blink':exp('eye-left-closure')+exp('eye-right-closure'),
      'Talk':exp('mouth-parling')*.24+exp('mouth-open')*.08,
      'Warmth':exp('mouth-corner-puller')*.60+exp('eyebrows-right-inner-up')*.13,
      'Concern':(exp('eyebrows-left-inner-up')+exp('eyebrows-right-inner-up'))*.55+
                exp('mouth-depression')*.42,
      'Round':exp('mouth-pursing')*.66+exp('mouth-protusion')*.22,
      'Press':exp('mouth-compression')*.58,
      'Wide':exp('mouth-retraction')*.5,
      'Squint':(exp('eye-right-slit')+exp('eye-left-slit'))*.49}

# Art direction from public/assets/urman_mvp_remaining/char_{alsu,mansur,gulsina}_portrait*.
# Shape each portrait separately. Width of chin, cheekbone, cheek volume,
# upper eyelid, nose breadth, lip span, and contrast at the eyes.
profiles={
    'Mansur':(.36,.44,-.13,.47,.09,-.03,1.17),
    'Gulsina':(-.10,.35,.68,.16,.04,.06,.87),
    'Alsu':(-.15,.36,.25,.10,-.10,.06,1.01),
    'Naila':(.05,.13,.28,-.09,.03,.067,.91),
    'TimurHazrat':(.18,.17,.07,.31,-.03,.01,1.00),
    'Rinat':(.32,.33,-.12,.14,-.036,.025,.85),
    'Tamara':(-.06,.08,.54,.11,-.04,.07,.87),
    'Resident':(.18,.02,.22,.07,.10,.03,1.0),
    'PhoneGuy':(-.22,.20,-.26,.28,-.05,.08,.90),
    'PhoneGuy_Kid':(-.26,.06,.74,.36,-.10,-.06,.57),
    'PhoneGuy_Older':(-.04,.10,.35,.29,-.055,.024,.65),
    'Alsu_Kid':(-.31,.04,.59,.22,-.09,-.046,.58)
}

def likeness(head,who):
    # Work in the model's parametric space. Keep the unmodified orbital
    # loops, mandible and lips seated together as age and build change.
    jaw,cheek,volume,lid,nose,mouth,_=profiles[who]
    def target(key,w):
        head[:]+=abs(w)*morph(key+('-incr' if w>0 else '-decr'))
    target('chin/chin-width',jaw*.80)
    target('nose/nose-nostrils-width',nose)
    if who=='Mansur':
        head+=.20*morph('head/head-square')
        target('head/head-age',.21)
        target('nose/nose-point-width',.24)
    elif who=='Gulsina':
        head+=.29*morph('head/head-round')
        target('head/head-fat',.31)
        target('nose/nose-scale-depth',-.12)
    elif who=='Alsu':
        head+=.23*morph('head/head-oval')
        target('nose/nose-scale-depth',-.20)
        target('chin/chin-height',-.20)
        target('chin/chin-prominent',-.15)
        target('mouth/mouth-cupidsbow',.25)
        target('mouth/mouth-lowerlip-volume',.38)
        target('mouth/mouth-upperlip-volume',.33)
        target('mouth/mouth-upperlip-height',.20)
        target('mouth/mouth-lowerlip-height',.16)
    elif who=='TimurHazrat':
        head+=.16*morph('head/head-oval')
        target('nose/nose-scale-depth',-.08)
    for side in ['r','l']:
        target(f'cheek/{side}-cheek-bones',cheek*.65)
        target(f'cheek/{side}-cheek-volume',volume*.72)
        target(f'eyes/{side}-eye-height2',lid*.38)
        if who=='Alsu':
            head+=.36*morph(f'eyes/{side}-eye-corner2-up')
            head+=.17*morph(f'eyes/{side}-eye-scale-incr')
    target('mouth/mouth-scale-horiz',mouth)
    smile={'Gulsina':.23,'Alsu':.155,'TimurHazrat':.085,
           'Alsu_Kid':.14,'PhoneGuy_Kid':.096,'PhoneGuy_Older':.055}.get(who,.035)
    head+=smile*morph('expression/units/caucasian/mouth-corner-puller')
    # The source mesh rests with a roughly 1.5 mm gap between the lips.
    # Close it with the original jaw field, including the dental helpers.
    school = who.endswith(('_Kid','_Older'))
    head-=morph('expression/units/caucasian/mouth-open')*(.052 if school else .041)
    if school:
        head+=.095*morph('expression/units/caucasian/mouth-compression')


def neck_fit(points,anchor,child=False):
    # Limit the adjustment to the actual neck. The tip and underside of
    # the chin also descend below 6.22 on HM08, well ahead of the neck.
    neck=base[vertices]
    amount=np.clip((6.22-neck[:,1])/.35,0,1)*np.clip((1.-neck[:,2])/.22,0,1)
    points[:,1]-=(.063 if child else .055)*amount
    points[:,0]+=(anchor[0]-points[:,0])*(.30 if child else .115)*amount
    points[:,2]+=.009*amount


def finish_faces():
    from village_face_rig import PortraitRig,refine
    from village_mouth import shade_mouth,build_mouth
    from village_eyes import add_eyes
    rig=PortraitRig(pack,vertices)
    enamel=material('PortraitTeeth')
    for stem,(head,scale,c,centres,p,shapes,head_name,mat) in portraits.items():
        who=stem.split('_')[0]
        child=stem!=who
        if not child:
            rig.attach(d,who,(head-head[13606:13622].mean(0))*scale+c,ids,arr,put)
        eye_name=stem+('FaceEyes_LOD0' if child else '_FaceEyes_LOD0')
        add_eyes(d,arr,put,eye_name,head,scale,c,centres,p,shapes,pack)
        tint=shade_mouth(vertices,np.ones_like(p))
        x,y,z=(p-c).T
        forward=np.clip((z+.031)/.031,0,1)
        def ellipse(dx,dy,rx,ry):
            return forward*np.exp(-((abs(x)-dx)/rx)**2-((y-dy)/ry)**2)
        tint*=1-ellipse(.041,-.028,.024,.021)[:,None]*([.01,.22,.15] if child else [.01,.136,.092])
        socket=ellipse(.030,.003,.022,.011)[:,None]
        if child:
            # The adult diffuse has a warm, dark line around the lower lid.
            tint*=1+socket*[.07,.23,.26]
        else:
            tint*=1-socket*[.15,.17,.18]
        tint*=1-ellipse(0,-.061,.021,.009)[:,None]*([.03,.30,.21] if who=='Alsu' and not child else [.02,.14,.12])
        if stem=='Alsu':
            # Rose lips, warm cheek colour and a narrow lash line which
            # follows the upper eyelid, including a full blink.
            tint*=1-ellipse(.046,-.032,.024,.021)[:,None]*[0,.122,.058]
            tint*=1-ellipse(0,-.061,.020,.008)[:,None]*[.11,.41,.25]
            lash=.005-.0045*((abs(x)-.03)/.015)**2+.13*(abs(x)-.03)
            edge=np.exp(-((y-lash)/.002)**2-((abs(x)-.032)/.014)**6)*forward
            tint*=1-edge[:,None]*[.64,.72,.68]
        primary=stem in ('Mansur','Gulsina','TimurHazrat','Alsu')
        face,t,uv,color,shapes,weights=refine(p,tris.reshape(-1,3),faceUV,tint,shapes,rig.weights,vertices,primary)
        sculpt(head_name,face,t,mat,uv,color,shapes,c[1])
        surfaces=m[head_name]['primitives']
        rig.bind(who,surfaces[0],weights,put)
        # One extra surface on the same close mesh. Far LODs have no
        # articulated mouth and carry neither enamel nor the tongue.
        if primary or child:
            origin=np.array([head[ids(f'joint-{side}-eye')].mean(0) for side in ('r','l')])
            v,col,tri,w=build_mouth(head,scale,c,origin,pack)
            joints=np.zeros((len(w),4),'H')
            joints[:,0]=6
            joints[:,1]=rig.jaw(who)
            wt=np.zeros_like(joints,dtype='f')
            wt[:,0]=1-w
            wt[:,1]=w
            # Even a vertex-coloured morph surface needs UVs when the
            # Godot importer generates per-shape tangents.
            dental_uv=(v[:,[0,1]]-c[[0,1]])*10+[.5,1.]
            attrs=dict(POSITION=put(v),NORMAL=put(normals(v,tri)),COLOR_0=put(col),TEXCOORD_0=put(dental_uv),
                       JOINTS_0=put(joints),WEIGHTS_0=put(wt))
            zero=put(np.zeros_like(v))
            surfaces.append(dict(attributes=attrs,material=enamel,indices=put(tri.flatten()),
                                 targets=[dict(POSITION=zero,NORMAL=zero) for _ in shapes]))
        if who=='TimurHazrat':
            for lod in (0,1):
                beard=m[f'TimurHazrat_Beard_LOD{lod}']['primitives'][0]
                a=beard['attributes']
                x,y,z=(arr(a['POSITION'])-c).T
                # Fade from the lower lip and chin to the fixed sideburn.
                blend=np.clip((-y-.061)/.031,0,1)*np.clip((.077-abs(x))/.028,0,1)
                from village_portrait import MOUSTACHE_VERTICES
                blend[-MOUSTACHE_VERTICES[lod]:]=0
                j=arr(a['JOINTS_0'])
                w=arr(a['WEIGHTS_0'])
                j[:,1]=rig.jaw(who)
                w[:,0]=1-blend
                w[:,1]=blend
                a.update(JOINTS_0=put(j),WEIGHTS_0=put(w))


def front_surface(skin):
    a,b,dv=skin[tris.reshape(-1,3)].transpose(1,0,2)
    ab,ac=b-a,dv-a
    det=ab[:,0]*ac[:,1]-ab[:,1]*ac[:,0]
    det[abs(det)<1e-12]=np.nan
    def at(x,y):
        dx=x-a[:,0]
        dy=y-a[:,1]
        v=(dx*ac[:,1]-dy*ac[:,0])/det
        w=(dy*ab[:,0]-dx*ab[:,1])/det
        visible=(v>=0)&(w>=0)&(v+w<=1)
        return np.max((a[:,2]+v*ab[:,2]+w*ac[:,2])[visible])
    return at

def kerchief(name,c):
    # A folded square over the ears, drawn forward under the chin. The front
    # edge follows the temples and cheekbones. The nape falls onto the coat.
    p,t,uv=[],[],[]
    near=name.endswith('LOD0')
    steps=56 if near else 32
    # height, half-width, depth, opening angle and forward fold at the hem
    sections=[
        (.117,.002,.003,0,0),(.114,.032,.039,0,0),(.104,.052,.066,0,0),
        (.092,.066,.086,0,0),(.080,.076,.098,0,0),(.073,.080,.103,.15,0),
        (.062,.084,.109,.46,0),(.045,.089,.115,.77,0),(.021,.094,.120,.943,0),
        (-.008,.096,.125,.99,.003),(-.035,.096,.128,.955,.006),
        (-.052,.095,.129,.908,.009),(-.070,.094,.131,.845,.009),
        (-.089,.100,.137,.692,.006),(-.105,.112,.144,.437,.005),
        (-.118,.128,.151,.154,.003),(-.129,.134,.155,.018,0),(-.140,.137,.15,0,0),
        (-.154,.139,.135,0,0),(-.165,.115,.109,0,0),(-.171,.071,.084,0,0)]
    for row,(y,rx,rz,start,tuck) in enumerate(sections):
        if row: ribbon(t,len(p)-steps-1,steps)
        for u in np.linspace(0,1,steps+1):
            a=start+u*(np.pi*2-2*start)
            sn,cs=np.sin(a),np.cos(a)
            drape=np.clip((-y+.024)/.14,0,1)
            roll=np.exp(-(min(u,1-u)*steps)**2)*min(1,start*4)
            r=1+(.011+.031*drape)*np.sin(a*11+row*.48)+.043*roll
            yy=y+(.009*np.sin(a*5+row*.38)-.028*(1-cs)*.5)*drape
            # Fold the lower back edge inwards under the cardigan, keeping
            # the full cut over the crown and the ears.
            fold = np.clip((-y-.036)/.092,0,1)*max(0.,-cs)
            yy += .024*fold
            p.append(c+[rx*sn*r,yy,-.072+rz*cs*r+tuck+.004*roll+.049*fold])
            uv.append([a*.103,.13-y])

    # The front knot and its two short flaring tails share the scarf print.
    for j,v in enumerate(np.linspace(-1,1,13)):
        if j: ribbon(t,len(p)-21,20)
        for a in np.linspace(0,2*np.pi,21):
            r=np.sqrt(1-.99*v*v)*(1+.09*np.cos(4*a+v*3))
            p.append(c+[.023*r*np.sin(a)+.008*v,-.134+.018*v,.077+.017*r*np.cos(a)])
            uv.append([a*.02,v*.018])
    for side in (-1,1):
        for j,v in enumerate(np.linspace(0,1,13)):
            if j: ribbon(t,len(p)-9,8)
            for u in np.linspace(-1,1,9):
                width=(.012+.014*np.sin(np.pi*v))*(1-.94*v**5)
                p.append(c+[side*(.014+.047*v+u*width),-.14-.073*v+u*.012,
                            .074+.008*np.sin(3*v+u*4)-.009*v])
                uv.append([u*.021,v*.086])
    sculpt(name,p,t,m[name]['primitives'][0]['material'],uv,neck=c[1])
    cloth=m[name]['primitives'][0]

    # Grey centre part. Sweep locks behind the rolled edge rather than
    # painting the forehead or attaching hair to the outside of the fabric.
    p,t,col=[],[],[]
    for side in (-1,1):
        for i,u in enumerate(np.linspace(0,1,35)):
            if i: ribbon(t,len(p)-11,10)
            for j,v in enumerate(np.linspace(0,1,11)):
                a=(u+.015*v)*1.15
                x=.078*np.sin(a)
                y=.062-.048*u**2+.023*v+.003*np.sin(np.pi*u)
                z=-.068+(.094-.014*v)*np.cos(a)+.0015*np.sin(v*24+u*4)
                p.append(c+[side*x,y,z])
                grey=.25+.068*np.cos(28*v+2*u)+.04*np.sin(18*u+11*v)
                col.append([grey,grey*.93,grey*.80,1])
    sculpt(name,p,t,eyes,color=col)
    m[name]['primitives'].insert(0,cloth)

portraits={}
# Individual proportions and age. Eye anchors are measured in rig bind pose.
for who,sex,age,width,scale in [
    ('Mansur','male',.93,1.04,.101),('Gulsina','female',.84,1.03,.095),
    ('Resident','male',.38,1.00,.096),('Naila','female',.28,.97,.099),
    ('TimurHazrat','male',.47,.96,.104),('Rinat','male',.19,1.055,.10),
    ('PhoneGuy','male',.36,.98,.101),('Alsu','female',.05,1.012,.097),
    ('Tamara','female',.68,1.059,.098)]:
    prefix=who+'_'
    c=pos(prefix+'FaceEyes_LOD0').mean(0).astype(float)
    # The donor neck was an exaggerated superhero silhouette. Lower all
    # head-bound pieces together so hair, lashes and cap keep the same fit.
    drop = .027 if who in ('Mansur','Naila','Alsu','Rinat') else .017
    if who == 'Tamara':
        drop = .037
    c[1]-=drop
    for lod in (0,1):
        for part in ('Hair','Beard','Hat'):
            k=prefix+part+'_LOD'+str(lod)
            if k not in m or (part=='Hat' and who!='TimurHazrat'): continue
            if part=='Beard': continue
            a=m[k]['primitives'][0]['attributes']
            hair=arr(a['POSITION'])
            hair[:,1]-=drop
            if who=='Tamara':
                hair[:,0]=c[0]+(hair[:,0]-c[0])*.92
                hair[:,2]+=.016
            if who=='Mansur':
                # Sparse grey crown, including the bareheaded driving scene.
                hair[:,2]+=.011*np.clip((hair[:,1]-c[1]+.016)/.036,0,1)
                hair[:,1]+=.004*np.clip((hair[:,1]-c[1])/.085,0,1)
            a['POSITION']=put(hair)
    if who=='Alsu':
        c[1]-=.013
    head=base.copy()
    for year,w in [('old',age),('young',1-age)]:
        mix={'Mansur':.38,'Gulsina':.40,'Alsu':.37,'TimurHazrat':.31,
             'Naila':.45,'Rinat':.21,'Tamara':.06}.get(who,.15)
        head+=w*((1-mix)*morph(f'macrodetails/caucasian-{sex}-{year}')+
                 mix*morph(f'macrodetails/asian-{sex}-{year}'))
    likeness(head,who)
    centers=np.array([head[ids(f'joint-{side}-eye')].mean(0) for side in ('r','l')])
    s=np.array([scale*width,scale,scale])
    p=(head[vertices]-centers.mean(0))*s+c
    neck_fit(p,c)
    centers=(centers-centers.mean(0))*s+c
    body=prefix+'Body_LOD0'
    prim=m[body]['primitives'][0]
    idx=arr(prim['indices']).reshape(-1,3)
    hands=idx[(abs(pos(body)[idx,0]-c[0])>.32).all(1)]
    if len(hands):
        prim['indices']=put(hands.flatten())
    headMesh=prefix+('Head_LOD0' if who=='Tamara' else 'FaceBrows_LOD0')
    sculpt(headMesh,p,tris.reshape(-1,3),skins[sex,'old' if age>.56 else 'young'],faceUV,
           expressions={k:v*s for k,v in expr.items()},neck=c[1])
    portraits[who]=(head,s,c,centers,p,{k:v*s for k,v in expr.items()},
                    headMesh,m[headMesh]['primitives'][0]['material'])
    gaze(prefix+'FaceEyes_LOD0',centers,p,age>.65,profiles[who][-1])
    if who=='Gulsina':
        for lod in ('0','1'): kerchief(prefix+'Scarf_LOD'+lod,c)
    if who in ('TimurHazrat','Mansur'):
        from village_portrait import trimmed_beard,whiskers
        cut=trimmed_beard if who=='TimurHazrat' else whiskers
        front=front_surface(p)
        for lod in ('0','1'):
            points,faces,tones=cut(p,tris.reshape(-1,3),c,front,lod=='0')
            sculpt(prefix+'Beard_LOD'+lod,points,faces,eyes,color=tones)
    if who=='Mansur':
        for lod in ('0','1'): hat(prefix+'Hat_LOD'+lod,c,.09)
    elif prefix+'Hat_LOD0' in m and who!='TimurHazrat':
        for lod in ('0','1'):
            name=prefix+'Hat_LOD'+lod
            q=(pos(name)-c)*[.64,.8,.67]+c+[0,-.021,-.021]
            m[name]['primitives'][0]['attributes']['POSITION']=put(q)


def school_portrait(hero, variant, sex, maturity, size):
    """Keep the locomotion rig. Fit the skull and every expression at school age."""
    rig = next(n for n in d['nodes'] if n['name']==hero+'_Rig')
    donor = next(n for n in d['nodes'] if n['name']==hero+'_FaceEyes_LOD0')
    stem = hero+'_'+variant
    for part in ('FaceBrows','FaceEyes'):
        for lod in (0,1):
            name = f'{stem}{part}_LOD{lod}'
            rig['children'].append(len(d['nodes']))
            d['nodes'].append(dict(name=name,skin=donor['skin'],mesh=len(d['meshes'])))
            m[name] = dict(name=name,primitives=[])
            d['meshes'].append(m[name])

    head = base.copy()
    for stage,weight in [('child',1-maturity),('young',maturity)]:
        mix={'PhoneGuy_Kid':.38,'Alsu_Kid':.44,'PhoneGuy_Older':.27}[stem]
        head += weight*((1-mix)*morph(f'macrodetails/caucasian-{sex}-{stage}')+
                        mix*morph(f'macrodetails/asian-{sex}-{stage}'))
    likeness(head,stem)
    if variant=='Kid':
        head+=(.24 if sex=='male' else .15)*morph('head/head-round')
        head+=.12*morph('chin/chin-height-decr')
        for side in ('r','l'):
            head+=.095*morph(f'eyes/{side}-eye-scale-incr')
    else:
        head+=.13*morph('head/head-square')
    centres = np.array([head[ids(f'joint-{side}-eye')].mean(0) for side in ('r','l')])
    # The eye mesh starts with a pupil vertex on each side. Use the actual
    # eye axis, without the bias introduced by the brows and catchlights.
    eyes = pos(hero+'_FaceEyes_LOD0')
    anchor = eyes[[0,len(eyes)//2]].mean(0) - [0.,.006,.0157]
    scale = np.array(size)
    p = (head[vertices]-centres.mean(0))*scale+anchor
    centres = (centres-centres.mean(0))*scale+anchor
    neck_fit(p,anchor,True)
    shapes={k:v*scale*(1.075 if k=='Blink' else .86) for k,v in expr.items()}
    head_name=stem+'FaceBrows_LOD0'
    mat=skins['female','young']
    sculpt(head_name,p,tris.reshape(-1,3),mat,faceUV,expressions=shapes,neck=anchor[1])
    portraits[stem]=(head,scale,anchor,centres,p,shapes,head_name,mat)
    gaze(stem+'FaceEyes_LOD0',centres,p,False,profiles[stem][-1])


school_portrait('PhoneGuy','Kid','male',.02,(.115,.106,.114))
school_portrait('Alsu','Kid','female',.06,(.118,.109,.112))
school_portrait('PhoneGuy','Older','male',.26,(.110,.105,.109))

# Give the two boys and the caller a cropped hairline below both the
# summer visor and the winter knit cap. The donor shares the same head joint.
rig = next(n for n in d['nodes'] if n['name']=='PhoneGuy_Rig')
skin = next(n['skin'] for n in d['nodes'] if n['name']=='PhoneGuy_FaceEyes_LOD0')
for lod in (0,1):
    name = f'PhoneGuy_Hair_LOD{lod}'
    source = f'Resident_Hair_LOD{lod}'
    hair = m[source]['primitives'][0]
    points = (pos(source)-[8.4,1.674,-.021])*[1.024,.82,.955]+[3.6,1.725,-.014]
    rig['children'].append(len(d['nodes']))
    d['nodes'].append(dict(name=name,skin=skin,mesh=len(d['meshes'])))
    m[name] = dict(name=name, primitives=[])
    d['meshes'].append(m[name])
    sculpt(name,points,arr(hair['indices']).reshape(-1,3),hair['material'],arr(hair['attributes']['TEXCOORD_0']))

tailor(d,arr,put)
from village_hair import refine_hair
refine_hair(d,arr,put)
from village_groom import groom
from village_school_hair import school_hair
groom(d,arr,put)
school_hair(d,arr,put)
from village_motion import animate
animate(d,arr,put)
write_kit(d, out)
