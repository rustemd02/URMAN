"""Fit the MakeHuman CC0 high-poly eyes, lashes and brows to HM08 heads.

The glTF uses one existing FaceEyes node per portrait. Its four surfaces share
the head joint and the same seven morph slots. No extra skeleton is needed.
"""
from functools import lru_cache
from pathlib import Path
from zipfile import ZipFile

import numpy as np


_TARGETS = ['Blink','LookLeft','LookRight','LookUp','LookDown','Warmth','Concern']


@lru_cache(maxsize=16)
def _asset(pack, path):
    with ZipFile(pack/'mh-assets-cc0.zip') as archive:
        obj = archive.read(path+'.obj').decode().splitlines()
        fit = archive.read(path+'.mhclo').decode()
    uv, triangles = [], []
    for line in obj:
        row = line.split()
        if not row:
            continue
        if row[0] == 'vt':
            uv.append([float(row[1]),1-float(row[2])])
        if row[0] == 'f':
            f = [tuple(int(i)-1 for i in token.split('/')[:2]) for token in row[1:]]
            triangles.extend([f[0],f[i],f[i+1]] for i in range(1,len(f)-1))
    # A proxy either shares an HM08 helper vertex or follows a weighted
    # triangle on the parent skin, with a small size-dependent offset.
    header, rows = fit.split('verts 0',1)
    sizes = {}
    for line in header.splitlines():
        if line.startswith(('x_scale','y_scale','z_scale')):
            axis,i,j,length = line.split()
            sizes[axis[0]] = int(i), int(j), float(length)
    links = []
    for line in rows.splitlines():
        row = line.split()
        if not row or not row[0].isdigit():
            continue
        links.append([int(row[0]),0,0,1,0,0,0,0,0] if len(row)==1 else list(map(float,row)))
    return np.array(uv), np.array(triangles), np.array(links), sizes


def _fit(head, links, sizes):
    scale = []
    for k,axis in enumerate('xyz'):
        i,j,length = sizes[axis]
        scale.append(abs(head[i,k]-head[j,k])/length)
    return _follow(head,links) + links[:,6:]*scale


def _follow(points, links):
    return (points[links[:,:3].astype(int)]*links[:,3:6,None]).sum(1)


@lru_cache(maxsize=2)
def _closure(pack):
    target = pack/'mpfb-data/src/mpfb/data/targets/expression/units/caucasian'
    # HM08 stores the eyelash helpers in vertices 14742..14991.
    data = np.zeros((14992,3))
    for side in ('left','right'):
        rows = np.loadtxt(target/f'eye-{side}-closure.target.gz')
        data[rows[:,0].astype(int)] += rows[:,1:]
    return data


def _material(d,pack,name,texture=None,alpha=False,rough=.44):
    for i,mat in enumerate(d['materials']):
        if mat.get('name') == name:
            return i
    pbr = dict(metallicFactor=0,roughnessFactor=rough)
    if texture:
        with ZipFile(pack/'mh-assets-cc0.zip') as archive:
            image = archive.read(texture+'.png')
        dest = Path('game/assets/textures/characters') / ('mh_'+Path(texture).name+'.png')
        if not dest.exists() or dest.read_bytes() != image:
            dest.write_bytes(image)
        pbr['baseColorTexture'] = dict(index=len(d['textures']))
        d['textures'].append(dict(source=len(d['images'])))
        d['images'].append(dict(uri='../textures/characters/'+dest.name))
    d['materials'].append(dict(name=name,pbrMetallicRoughness=pbr,doubleSided=True,
                               alphaMode='BLEND' if alpha else 'OPAQUE'))
    return len(d['materials'])-1


def _normal(p,t):
    a,b,c = p[t].transpose(1,0,2)
    cross = np.cross(b-a,c-a)
    n = np.zeros_like(p)
    for i in range(3):
        np.add.at(n,t[:,i],cross)
    return n/np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-12)


def _surface(put,material,p,tri,uv,tint,deltas):
    pairs, inverse = np.unique(tri.reshape(-1,2),axis=0,return_inverse=True)
    v,u = pairs.T
    t = inverse.reshape(-1,3)
    p = p[v]
    n = _normal(p,t)
    joints = np.zeros((len(p),4),'H')
    weights = np.zeros((len(p),4),'f')
    joints[:,0], weights[:,0] = 6,1
    attributes = dict(POSITION=put(p),NORMAL=put(n),TEXCOORD_0=put(uv[u]),
                      COLOR_0=put(tint[v]),JOINTS_0=put(joints),WEIGHTS_0=put(weights))
    zero = put(np.zeros_like(p))
    targets = []
    for key in _TARGETS:
        if key in deltas:
            dp = deltas[key][v]
            targets.append(dict(POSITION=put(dp),NORMAL=put(_normal(p+dp,t)-n)))
        else:
            targets.append(dict(POSITION=zero,NORMAL=zero))
    return dict(material=material,attributes=attributes,
                indices=put(t.astype('H').flatten()),targets=targets)


def _turn(points,yaw,pitch):
    x,y,z = points.T
    a,b = np.cos(yaw),np.sin(yaw)
    c,e = np.cos(pitch),np.sin(pitch)
    return np.column_stack((x*a+z*b,y*c+e*(z*a-x*b),c*(z*a-x*b)-y*e))


def _seat_brows(p,face,tri,origin):
    """Conform the brows to the projected forehead, retaining the native UV."""
    keep = (face[:,1]>origin[1]-.012)&(face[:,1]<origin[1]+.049)&(face[:,2]>origin[2]-.033)
    a,b,c = face[tri[keep[tri].all(1)]].transpose(1,0,2)
    u,v = b-a,c-a
    det = u[:,0]*v[:,1]-u[:,1]*v[:,0]
    det[np.abs(det)<1e-12] = np.nan
    for point in p:
        x,y = (point-a)[:,:2].T
        r = (x*v[:,1]-y*v[:,0])/det
        t = (y*u[:,0]-x*u[:,1])/det
        mask = (r>=0)&(t>=0)&(r+t<=1)
        if mask.any():
            point[2] = (a[:,2]+r*u[:,2]+t*v[:,2])[mask].max()
    p[:,2] += .00144


def add_eyes(d, arr, put, name, head, scale, anchor, centres, skin, expressions, pack):
    """Call on full HM08 points and world-space bind centres after making LOD1."""
    mesh = next(d['meshes'][n['mesh']] for n in d['nodes'] if n['name']==name)
    who = name.split('_')[0]
    child = '_Kid' in name or '_Older' in name
    elder = who in ('Mansur','Gulsina','Tamara')
    # HM08 joint-l-eye and joint-r-eye each consist of eight cube vertices.
    origin = head[13606:13622].mean(0)
    def world(p):
        return (p-origin)*scale+anchor

    uv,tri,links,sizes = _asset(pack,'eyes/high-poly/high-poly')
    raw = _fit(head,links,sizes)
    centre = centres[(raw[:,0]>origin[0]).astype(int)]
    eye = world(raw)-centre
    # Slight dilation in diffuse light using the two existing iris charts.
    # Preserve the white of the eye and the edge of the limbus.
    uv = uv.copy()
    for centre_uv in ([.293,.703],[.705,.303]):
        delta = uv-centre_uv
        radius = np.linalg.norm(delta,axis=1,keepdims=True)
        dilation = .25 if child else .19
        limbus = .061 if child else .045 if who=='Alsu' else .022
        uv -= delta*(dilation*np.exp(-(radius/.077)**4)+limbus*np.exp(-(radius/.168)**4))
    pitch = -.068 if who in ('TimurHazrat','Mansur') else -.033 if elder else 0
    eye = _turn(eye,0,pitch)
    gaze = {key:_turn(eye,yaw,up)-eye for key,yaw,up in [
        ('LookLeft',.245,0),('LookRight',-.245,0),('LookUp',0,.175),('LookDown',0,-.21)]}
    p = centre+eye
    # The outer sheet of each high-poly eye is a clear cornea. Its UVs lie
    # in the transparent disc at the bottom right of the original texture.
    outer = (tri[:,0,0]%532)<256
    light = who in ('Alsu','Rinat','Gulsina','Resident','Naila')
    iris = _material(d,pack,'PortraitIrisBrown',
                     'eyes/materials/brownlight_eye',rough=.32)
    tint = np.ones((len(p),4))
    radius = np.linalg.norm(eye[:,:2],axis=1,keepdims=True)
    pupil = np.clip((.0085-radius)/.0026,0,1)
    dye = np.array([.36,.27,.25] if light else [.173,.111,.117])
    tint[:,:3] *= np.clip(.72-eye[:,1:2]*40,.23,.90)*(1+pupil*(dye-1))
    surfaces = [_surface(put,iris,p,tri[~outer],uv,tint,gaze)]
    cornea = _material(d,pack,'PortraitCornea',alpha=True,rough=.16)
    tint = np.ones((len(p),4))
    x,y,z = eye.T
    shade = -.00045 if who in ('Mansur','TimurHazrat') else .00066 if elder else .00125
    tint[:,3] = .005+.96*np.exp(-((x-.0016)/.00099)**2-((y-shade)/.00092)**2)
    surfaces.append(_surface(put,cornea,p,tri[outer],uv,tint,gaze))

    path = 'eyelashes/eyelashes01/eyelashes01'
    uv,tri,links,sizes = _asset(pack,path)
    p = world(_fit(head,links,sizes))
    tint = np.ones((len(p),4))
    top = .89 if who=='Alsu' and not child else .58 if child or elder else .72
    # Lower lid and tapered ends need only a fraction of the root opacity.
    y = (p[:,1]-anchor[1])/.004
    tint[:,3] = top*(.32+.68*np.clip(y+.9,0,1))
    lashes = _material(d,pack,'PortraitLashes',path,True,.85)
    closure = _closure(pack)
    # Use the same amplitude as the applied eyelid closure. The first
    # 13380 HM08 vertices are skin, excluding the longer eyelash tips.
    weight = expressions['Blink'][:,1].min()/(scale[1]*closure[:13380,1].min())
    blink = _follow(closure,links)*scale*weight
    surfaces.append(_surface(put,lashes,p,tri,uv,tint,{'Blink':blink}))

    style = 8 if child else {'Alsu':2,'Gulsina':8,'Tamara':1,'Naila':3,
        'Mansur':9,'TimurHazrat':1,'Rinat':4,'PhoneGuy':1,'Resident':1}[who]
    path = f'eyebrows/eyebrow{style:03d}/eyebrow{style:03d}'
    uv,tri,links,sizes = _asset(pack,path)
    p = world(_fit(head,links,sizes))
    # The same HM08 brow lies a little higher in the middle on relaxed faces.
    inner = np.clip((.034-np.abs(p[:,0]-anchor[0]))/.019,0,1)
    if who in ('TimurHazrat','Resident','PhoneGuy','Rinat') and not child:
        p[:,1] += (.005 if who=='Rinat' else .002)*inner - .001
    else:
        p[:,1] += .0028*inner - (.0005 if child else .0017)
    if child:
        p[:,1] += .0013*inner
    elif who=='Alsu':
        p[:,1] += .0031*np.exp(-((abs(p[:,0]-anchor[0])-.042)/.014)**2)+.001
    face_name = name.replace('FaceEyes','Head' if who=='Tamara' else 'FaceBrows')
    face = next(d['meshes'][n['mesh']] for n in d['nodes'] if n['name']==face_name)
    base = face['primitives'][0]
    _seat_brows(p,arr(base['attributes']['POSITION']),arr(base['indices']).reshape(-1,3),anchor)
    # Transfer the exact facial expression deltas through the brow binding.
    # Matching the proxy's source points also handles split UV seams.
    ids = np.unique(links[:,:3].astype(int))
    source = world(head[ids])
    region = np.flatnonzero((skin[:,1]>anchor[1]-.02)&(skin[:,2]>anchor[2]-.034))
    nearest = np.sum((source[:,None]-skin[region])**2,axis=2).argmin(1)
    mapping = np.zeros(len(head),int)
    mapping[ids] = region[nearest]
    shapes = {k:_follow(expressions[k][mapping],links) for k in ('Warmth','Concern')}
    tint = np.ones((len(p),4))
    tint[:,3] = .72 if elder else .75 if child else .84 if who in ('PhoneGuy','Resident') else 1.
    brows = _material(d,pack,f'PortraitBrow{style:03d}',path,True,.86)
    surfaces.append(_surface(put,brows,p,tri,uv,tint,shapes))
    mesh.update(primitives=surfaces,weights=[0.]*len(_TARGETS),extras=dict(targetNames=_TARGETS))
