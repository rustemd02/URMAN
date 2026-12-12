"""Rebuild the cast from the original rig, the MakeHuman CC0 base and the village atlas.

For a clothing-only revision run "python3 tools/world/village_people.py --wardrobe".
This uses the checked-in portraits, hands, motion, and inverse bind matrices.

For a new base:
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
    a=dict(bufferView=view,componentType=ct,count=len(x),type={1:'SCALAR',2:'VEC2',3:'VEC3',4:'VEC4'}[x.shape[1]])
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
        pitch = np.where(mouth, .0055, np.where(features, .0085, .017))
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

    for name in ("Mansur","Gulsina","Alsu","PhoneGuy","Naila","Rinat","Tamara"):
        # The source body carries a second generic head beside the hands.
        # Keep the hands and their rig, replacing only the visible portrait.
        head = name+("_Head" if name=="Tamara" else "_FaceBrows")
        gaze = name+"_FaceEyes"
        centre = pos(gaze+"_LOD0").mean(0)
        hair = name+"_Hair_LOD1"
        if hair in m:
            # Full exports lower only the near hair during sculpting.
            drop = pos(gaze+"_LOD1")[:,1].mean()-centre[1]
            if abs(drop) > .005:
                attr = m[hair]["primitives"][0]["attributes"]
                points = arr(attr["POSITION"])
                points[:,1] -= drop
                attr["POSITION"] = put(points)
        body = name+"_Body_LOD1"
        prim = m[body]["primitives"][0]
        tri = arr(prim["indices"]).reshape(-1,3)
        hands = tri[(abs(pos(body)[tri,0]-centre[0]) > .32).all(axis=1)]
        if not len(hands):
            raise ValueError(f"No hand geometry on {body}")
        prim["indices"] = put(hands.flatten())
        m[head+"_LOD1"]["primitives"] = [portrait(m[head+"_LOD0"]["primitives"][0],centre)]
        m[gaze+"_LOD1"]["primitives"] = [eyes(m[gaze+"_LOD0"]["primitives"][0])]


def write_kit(doc, payload):
    distant_portraits()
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
                x,z=-np.sin(a)*.087*r,-np.cos(a)*.107*r
                p.append(c+[x,y+tilt*z,z-.067])
                uv.append([.002+.496*u,v])
    sculpt(name,p,t,cap,uv)

def gaze(name,centers,skin,gray,contrast):
    p,t,col=[],[],[]
    for c in centers:
        # Concentric iris, limbus, pupil and sclera, no alpha planes.
        for theta,rgb in [(0.001,[.007,.005,.004]),(.206,[.01,.006,.003]),(.24,[.145,.066,.028]),
                          (.357,[.07,.037,.015]),(.414,[.024,.016,.009]),(.432,[.56,.489,.44]),
                          (.65,[.58,.54,.48]),(.96,[.48,.415,.38]),(1.33,[.36,.26,.23]),(1.88,[.27,.20,.18])]:
            if theta>.01: ribbon(t,len(p)-33,32)
            for u in np.linspace(0,2*np.pi,33):
                x,y=np.sin(theta)*np.cos(u),-np.sin(theta)*np.sin(u)
                p.append(c+np.array([.0149*x,.0143*y,.0157*np.cos(theta)]))
                col.append(rgb+[1])
        edge=len(p)
        for a in np.linspace(0,2*np.pi,10):
            p.append(c+[.002+.00093*np.cos(a),.0025+.00093*np.sin(a),.0156])
            col.append([.95,.91,.81,1])
        for k in range(1,8): t.append((edge,edge+k,edge+k+1))
        sign=1 if c[0]>centers[:,0].mean() else -1
        # Project onto the real forehead in bind pose. Nearest vertices alone
        # put short stretches of brow below the skin between eye socket rings.
        surface=front_surface(skin)
        start=len(p)
        for u in np.linspace(0,1,19):
            x=c[0]+sign*(u-.48)*.044
            y=c[1]+.014+.006*np.sin(u*np.pi)-.002*u
            for side in (-1,1):
                yy=y+side*(.00345-.0030*u*u)*contrast
                z=surface(x,yy)
                p.append([x,yy,z+.0013])
                col.append(([.078,.063,.049] if gray else [.031,.016,.009])+[1])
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
expr={'Blink':exp('eye-left-closure')+exp('eye-right-closure'),
      'Talk':exp('mouth-open')*.48+exp('mouth-parling')*.18,
      'Warmth':exp('mouth-corner-puller')*.53+exp('eyebrows-right-inner-up')*.21,
      'Concern':exp('eyebrows-left-inner-up')*.7+exp('eyebrows-right-inner-up')*.7+exp('mouth-depression')*.42}

# Art direction from public/assets/urman_mvp_remaining/char_{alsu,mansur,gulsina}_portrait*.
# Shape each portrait separately. Width of chin, cheekbone, cheek volume,
# upper eyelid, nose breadth, lip span, and contrast at the eyes.
profiles={
    'Mansur':(.21,.32,-.36,-.18,.09,-.03,.96),
    'Gulsina':(-.14,.28,.46,-.08,.04,.06,.94),
    'Alsu':(-.38,.26,-.04,.21,-.105,-.05,1.1),
    'Naila':(.05,.13,.28,-.09,.03,.067,.91),
    'TimurHazrat':(.13,-.05,-.18,.02,.025,.048,.96),
    'Rinat':(.32,.33,-.12,-.16,-.036,.025,.91),
    'Tamara':(-.06,.08,.54,.11,-.04,.07,.87),
    'Resident':(.18,.02,.22,.07,.10,.03,1.0),
    'PhoneGuy':(-.22,.20,-.26,.11,-.05,.08,.90)
}

def likeness(head,who):
    jaw,cheek,volume,lid,nose,mouth,_=profiles[who]
    def sculpt_target(key,w):
        head[:]+=abs(w)*morph(key+('-incr' if w>0 else '-decr'))
    sculpt_target('chin/chin-width',jaw)
    for side in ['r','l']:
        sculpt_target(f'cheek/{side}-cheek-bones',cheek)
        sculpt_target(f'cheek/{side}-cheek-volume',volume)
        sculpt_target(f'eyes/{side}-eye-height2',lid)
    origin=head[eye].mean(0)
    x=head[:,0]
    y=head[:,1]-origin[1]
    z=head[:,2]-origin[2]
    def area(h,w,dy):
        return np.exp(-((x/w)**2+((y-h)/dy)**2))*np.clip((z+.14)/.19,0,1)
    head[:,0]*=1+nose*area(-.31,.27,.25)+mouth*area(-.67,.43,.13)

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

def whiskers(name,face,c):
    # Two wings of a short grey moustache that follow the philtrum.
    surface=front_surface(face)
    p,t,col=[],[],[]
    for sign in (-1,1):
        for i,u in enumerate(np.linspace(0,1,25)):
            x=c[0]+sign*(.0001+.030*u)
            y=c[1]-.051-.011*u*u
            for j,v in enumerate(np.linspace(0,1,6)):
                yy=y-v*(.008+.004*np.sin(np.pi*u))*(1-.5*u**6)
                z=surface(x,yy)+.001+.0035*np.sin(v*np.pi)
                k=len(p)
                p.append([x,yy,z])
                tone=.11+.06*np.cos(103*u)+.05*v
                col.append([tone,tone*.94,tone*.84,1])
                if i*j: t.extend([(k-7,k-6,k),(k-7,k,k-1)])
    sculpt(name,p,t,eyes,color=col)

def kerchief(name,c):
    # A bias-cut scarf follows the ears and rolls under the chin.
    # Keep the opening clear of forehead and eyebrows.
    p,t,uv=[],[],[]
    for row,(y,rx,rz,start) in enumerate([
        (.116,.004,.006,0),(.111,.038,.045,0),(.089,.069,.083,0),
        (.065,.08,.098,0),(.053,.085,.108,.34),(.036,.087,.113,.72),
        (.005,.092,.121,.94),(-.035,.094,.122,.94),(-.070,.083,.117,.69),
        (-.096,.076,.109,.42),(-.112,.067,.102,.03),(-.125,.064,.089,0),
        (-.139,.072,.089,0),(-.15,.095,.105,0)]):
        if row: ribbon(t,len(p)-49,48)
        for u in np.linspace(0,1,49):
            a=start+u*(np.pi*2-2*start)
            r=1+.025*np.cos(a*11+row*.45)
            p.append(c+[rx*np.sin(a)*r,y,-.066+rz*np.cos(a)*r])
            uv.append([a*.093,.13-y])
    sculpt(name,p,t,m[name]['primitives'][0]['material'],uv,neck=c[1])

# Individual proportions and age. Eye anchors are measured in rig bind pose.
for who,sex,age,width,scale in [
    ('Mansur','male',.93,1.04,.101),('Gulsina','female',.84,1.03,.095),
    ('Resident','male',.38,1.00,.096),('Naila','female',.28,.97,.099),
    ('TimurHazrat','male',.47,.96,.104),('Rinat','male',.19,1.055,.10),
    ('PhoneGuy','male',.36,.98,.101),('Alsu','female',.05,.987,.096),
    ('Tamara','female',.68,1.059,.098)]:
    prefix=who+'_'
    c=pos(prefix+'FaceEyes_LOD0').mean(0).astype(float)
    # The donor neck was an exaggerated superhero silhouette. Lower all
    # head-bound pieces together so hair, lashes and cap keep the same fit.
    drop = .027 if who in ('Mansur','Naila','Alsu','Rinat') else .017
    c[1]-=drop
    for part in ('Hair','Beard','Hat'):
        k=prefix+part+'_LOD0'
        if k not in m or (part=='Hat' and who!='TimurHazrat'): continue
        if who=='Mansur' and part=='Beard': continue
        a=m[k]['primitives'][0]['attributes']
        hair=arr(a['POSITION']).copy()
        hair[:,1]-=drop
        a['POSITION']=put(hair)
    head=base.copy()
    for year,w in [('old',age),('young',1-age)]:
        head+=morph(f'macrodetails/caucasian-{sex}-{year}')*w
    likeness(head,who)
    centers=np.array([head[ids(f'joint-{side}-eye')].mean(0) for side in ('r','l')])
    s=np.array([scale*width,scale,scale])
    p=(head[vertices]-centers.mean(0))*s+c
    # Carry the last two neck rings under the moving collar. The original
    # extraction plane otherwise leaves a visible gap when the chin lifts.
    amount=np.clip((c[1]-.111-p[:,1])/.023,0,1)
    p[:,1]-=.055*amount
    p[:,0]=c[0]+(p[:,0]-c[0])*(1-.115*amount)
    p[:,2]+=.009*amount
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
    gaze(prefix+'FaceEyes_LOD0',centers,p,age>.65,profiles[who][-1])
    if who=='Gulsina':
        for lod in ('0','1'): kerchief(prefix+'Scarf_LOD'+lod,c)
    if who=='Mansur':
        for lod in ('0','1'): whiskers(prefix+'Beard_LOD'+lod,p,c)
        for lod in ('0','1'): hat(prefix+'Hat_LOD'+lod,c,.09)
    elif prefix+'Hat_LOD0' in m and who!='TimurHazrat':
        for lod in ('0','1'):
            name=prefix+'Hat_LOD'+lod
            q=(pos(name)-c)*[.64,.8,.67]+c+[0,-.021,-.021]
            m[name]['primitives'][0]['attributes']['POSITION']=put(q)

tailor(d,arr,put)
from village_motion import animate
animate(d,arr,put)
write_kit(d, out)
